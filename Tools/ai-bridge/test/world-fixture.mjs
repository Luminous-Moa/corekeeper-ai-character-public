// world-fixture.mjs — builds a valid body.world_facts v5 side value from a 4-zone fixture report (for tests only).
import { WORLD_FACTS_V } from '../worldfacts.mjs';

function agoSecOf(line) {
  const t = String(line || '');
  if (t.startsWith('방금')) return 0;
  const m = t.match(/^(\d+(?:\.\d+)?)(초|분|시간) 전/);
  if (!m) return -1;
  const mult = m[2] === '초' ? 1 : m[2] === '분' ? 60 : 3600;
  return Math.max(0, Math.round(+m[1] * mult));
}

export function worldFrom(r = {}, overrides = {}) {
  const rep = r && typeof r === 'object' ? r : {};
  const world = rep.state?.world && typeof rep.state.world === 'object' ? rep.state.world : {};
  const body = rep.state?.body && typeof rep.state.body === 'object' ? rep.state.body : {};
  const tl = Array.isArray(rep.timeline) ? rep.timeline : [];
  const recentObj = rep.recent && typeof rep.recent === 'object' ? rep.recent : {};

  const stations = [];
  for (const line of Array.isArray(world.smelt_stations) ? world.smelt_stations : []) {
    const t = String(line || '');
    const km = /^(station:[^:\s]+):/.exec(t);
    if (!km) continue;
    const pm = /입력 [A-Za-z0-9_]+ \d+개\(([A-Za-z0-9_]+) (\d+)개분\)/.exec(t);
    const om = /출력 ([A-Za-z0-9_]+) (\d+)개/.exec(t);
    const tm = /예상 남은 약 (\d+)초/.exec(t);
    const doneEst = /예상상 다 됨/.test(t);
    const stalled = /출력이 막혀 멈춤|타이머가 보이지 않음/.test(t);
    const pending = pm ? +pm[2] : 0;
    stations.push({
      key: km[1],
      pending_item: pending > 0 ? pm[1] : '',
      pending,
      out_item: om ? om[1] : '',
      out_now: om ? +om[2] : 0,
      left_s: pending === 0 || stalled ? -1 : doneEst ? 0 : tm ? +tm[1] : -1,
      done_est: pending > 0 && !stalled && doneEst,
      stalled: pending > 0 && stalled,
    });
  }
  const recent = [];
  const rawRecent = Array.isArray(recentObj.experience?.recent) ? recentObj.experience.recent : [];
  for (let i = 0; i < rawRecent.length; i++) {
    const line = String(rawRecent[i] || '');
    const m = line.match(/(\w+):([A-Za-z0-9]+)(?:×(\d+))?/);
    if (!m) continue;
    recent.push({
      i,
      kind: m[1],
      item: m[2],
      count: m[3] ? +m[3] : 0,
      ago_s: agoSecOf(line),
      done: /→ 완료(?:$|[^가-힣])/.test(line),
    });
  }
  const pots = String(world.cook?.pots || '');
  const hasOutput = /출력 (?!빈 칸)[^ ,]/.test(pots);
  const hunger = Number.isInteger(body.me?.hunger) ? body.me.hunger : 100;
  const fm = world.farm && typeof world.farm === 'object' ? world.farm : {};
  const hasFarmWork = typeof world.can_do?.farm === 'boolean'
    ? world.can_do.farm
    : (fm.ripe > 0 || fm.dry > 0 || (fm.empty > 0 && typeof fm.seeds === 'string' && fm.seeds.trim() !== '' && fm.seeds !== '없음'));
  const usable = {};
  for (const s of stations) {
    if (s.unknown) continue;
    if (s.out_item && s.out_now > 0) {
      usable[s.out_item] = usable[s.out_item] || [0, 0];
      usable[s.out_item][0] += s.out_now;
    }
    if (s.pending_item && s.pending > 0) {
      usable[s.pending_item] = usable[s.pending_item] || [0, 0];
      usable[s.pending_item][1] += s.pending;
    }
  }
  const base = {
    v: WORLD_FACTS_V,
    smelt: {
      has_alert: tl.some((ev) => ev?.kind === 'smelt_alert' && typeof ev.text === 'string' && ev.text.trim()),
      has_overlap: tl.some((ev) => ev?.kind === 'smelt_overlap' && typeof ev.text === 'string' && ev.text.trim()),
      has_deferred: !!(world.smelt_deferred && String(world.smelt_deferred).trim()),
      stations,
      usable,
    },
    cook: { has_output: hasOutput },
    food: { hunger },
    farm: { has_work: hasFarmWork },
    experience: { recent },
  };
  if (!overrides || typeof overrides !== 'object') return base;
  const smeltMerged = overrides.smelt ? { ...base.smelt, ...overrides.smelt } : base.smelt;
  if (overrides.smelt && 'stations' in overrides.smelt && !('usable' in overrides.smelt) && Array.isArray(smeltMerged.stations)) {
    const autoUsable = {};
    for (const s of smeltMerged.stations) {
      if (!s || typeof s !== 'object' || s.unknown) continue;
      if (s.out_item && Number.isInteger(s.out_now) && s.out_now > 0) {
        autoUsable[s.out_item] = autoUsable[s.out_item] || [0, 0];
        autoUsable[s.out_item][0] += s.out_now;
      }
      if (s.pending_item && Number.isInteger(s.pending) && s.pending > 0) {
        autoUsable[s.pending_item] = autoUsable[s.pending_item] || [0, 0];
        autoUsable[s.pending_item][1] += s.pending;
      }
    }
    smeltMerged.usable = autoUsable;
  }
  return {
    ...base,
    ...overrides,
    smelt: smeltMerged,
    cook: overrides.cook ? { ...base.cook, ...overrides.cook } : base.cook,
    food: overrides.food ? { ...base.food, ...overrides.food } : base.food,
    farm: overrides.farm ? { ...base.farm, ...overrides.farm } : base.farm,
    experience: overrides.experience ? { ...base.experience, ...overrides.experience } : base.experience,
  };
}
