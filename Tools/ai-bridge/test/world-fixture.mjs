// world-fixture.mjs — builds a valid body.world_facts v3 side value from a fixture report (for tests only).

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
  const stations = [];
  for (const line of Array.isArray(rep.smelt_stations) ? rep.smelt_stations : []) {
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
  const rawRecent = Array.isArray(rep.experience?.recent) ? rep.experience.recent : [];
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
  const pots = String(rep.cook?.pots || '');
  const hasOutput = /출력 (?!빈 칸)[^ ,]/.test(pots);
  const hunger = Number.isInteger(rep.me?.hunger) ? rep.me.hunger : 100;
  const fm = rep.farm && typeof rep.farm === 'object' ? rep.farm : {};
  const hasFarmWork = typeof rep.can_do?.farm === 'boolean'
    ? rep.can_do.farm
    : (fm.ripe > 0 || fm.dry > 0 || (fm.empty > 0 && typeof fm.seeds === 'string' && fm.seeds.trim() !== '' && fm.seeds !== '없음'));
  const base = {
    v: 3,
    smelt: {
      has_alert: !!(rep.smelt_alert && String(rep.smelt_alert).trim()),
      has_overlap: !!(rep.smelt_overlap && String(rep.smelt_overlap).trim()),
      has_deferred: !!(rep.smelt_deferred && String(rep.smelt_deferred).trim()),
      stations,
    },
    cook: { has_output: hasOutput },
    food: { hunger },
    farm: { has_work: hasFarmWork },
    experience: { recent },
  };
  if (!overrides || typeof overrides !== 'object') return base;
  return {
    ...base,
    ...overrides,
    smelt: overrides.smelt ? { ...base.smelt, ...overrides.smelt } : base.smelt,
    cook: overrides.cook ? { ...base.cook, ...overrides.cook } : base.cook,
    food: overrides.food ? { ...base.food, ...overrides.food } : base.food,
    farm: overrides.farm ? { ...base.farm, ...overrides.farm } : base.farm,
    experience: overrides.experience ? { ...base.experience, ...overrides.experience } : base.experience,
  };
}
