// fixture.mjs — made-up scenes for the prompt-compare tests and the fake run: the bridge code of this checkout copied to a
// tree, its plan.mjs run with a fake chat (no CLI, no LLM) over a world made from the live fixture of 2026-11-11 (reports
// r12-r14, their events), the scene record on. Two scenes carry a made-up report_old: claude r14 with me.gear and hp_note in
// another form (G), gpt r14 with a time word changed only (that field in body.same_moment_false).
//   node cli.mjs fixture --out <dir>   (KG_DATA: the game graph)
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL, fileURLToPath } from 'node:url';
import { makeTree, bridgeDir } from './scene.mjs';
import { goalFrom } from '../ai-bridge/test/goal-fixture.mjs';
import { eventsFrom } from '../ai-bridge/test/events-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const REPO = path.resolve(HERE, '..', '..');
export const KG = process.env.KG_DATA || path.join(REPO, 'Tools', 'knowledge', 'data');
export const W = 'd'.repeat(32), NOW = 1794320000, PLAY = 9000;
export const G = ['state.body.me.gear', 'state.body.hp_note'];
const LIVE_DIR = path.join(REPO, 'Tools', 'ai-bridge', 'test', 'fixtures');
// gpt's records: a join that ended with one host instruction open, then the join now (lastjoin.mjs gives its block)
export const OPEN_ORDER = '@ChatGPT 구리 광석 10개 캐 와';
const JOIN_END = [
  { id: 1, sess: 'j0', t: NOW - 7200, play: 100, kind: 'session_start', d: { goal_runs: 0, play: 100 } },
  { id: 2, sess: 'j0', t: NOW - 7000, play: 300, kind: 'order', ents: ['player:Luminous'], d: { text: OPEN_ORDER, was: '따름', now: '접속끝', why: '접속이 끝남', report: 3, trigger: 'session_end', host: 'Luminous', id: 1, note: '', ago_s: 120, last_report: 4 } },
  { id: 3, sess: 'j0', t: NOW - 7000, play: 301, kind: 'session_end', d: { reason: 'left the hosted game', last_report: 4, closed: 1, orders: [1] } },
  { id: 4, sess: 'j1', t: NOW - 600, play: 302, kind: 'session_start', d: { goal_runs: 0, play: 302 } },
];

function makeWorld(root, game) {
  const id = (n) => +game.byName.get(n).slice(2);
  for (const m of ['claude', 'gpt']) {
    const dir = path.join(root, W, m);
    fs.mkdirSync(dir, { recursive: true });
    if (m === 'claude') fs.copyFileSync(path.join(LIVE_DIR, 'select-live-20261111-events.jsonl'), path.join(dir, 'events.jsonl'));
    else fs.writeFileSync(path.join(dir, 'events.jsonl'), JOIN_END.map((e) => JSON.stringify({ world: W, char: 'gpt', src: 'game', run: null, ents: [], ...e })).join('\n') + '\n');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: PLAY }));
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: ['CopperWorkbench', 'Furnace', 'WoodenWorkBench', 'CopperOre', 'Wood', 'CopperBar', 'InventoryChest'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] }));
    fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify({ baseSet: true, baseXY: [-44, 12] }));
  }
  fs.writeFileSync(path.join(root, W, 'bases.json'), JSON.stringify({ version: 1, main: { x: -44, y: 12 }, outposts: [] }));
}

// the same report, one string's time word changed, and that field named as not of the same moment (body.same_moment_false)
function timeOnly(r) {
  const o = structuredClone(r);
  if (o.state?.body) {
    const rec = o.recent?.experience?.recent;
    const i = Array.isArray(rec) ? rec.findIndex((s) => /^(방금|\d+분 전)/.test(s)) : -1;
    if (i < 0) { o.state.body.hp_note = `${o.state.body.hp_note || ''} (3분 전)`; return { report_old: o, same_moment_false: ['state.body.hp_note'] }; }
    rec[i] = rec[i].replace(/^(방금|\d+분 전)/, (m) => (m === '방금' ? '2분 전' : '방금'));
    return { report_old: o, same_moment_false: [`recent.experience.recent[${i}]`] };
  }
  const i = (o.experience?.recent || []).findIndex((s) => /^(방금|\d+분 전)/.test(s));
  if (i < 0) { o.hp_note = `${o.hp_note || ''} (3분 전)`; return { report_old: o, same_moment_false: ['hp_note'] }; }
  o.experience.recent[i] = o.experience.recent[i].replace(/^(방금|\d+분 전)/, (m) => (m === '방금' ? '2분 전' : '방금'));
  return { report_old: o, same_moment_false: [`experience.recent[${i}]`] };
}
function otherForm(r) {
  const o = structuredClone(r);
  if (o.state?.body?.me) {
    o.state.body.me.gear = String(o.state.body.me.gear).replace(/쓸 수 있는 것 (\d+)자루/, '성한 곡괭이 $1자루').replace(/부서짐\(내구도 (\d+)\/최대 (\d+)\)/g, '내구 $1/$2(부서짐)');
    o.state.body.hp_note = `체력 ${o.state.body.me.hp}`;
    return o;
  }
  o.me.gear = String(o.me.gear).replace(/쓸 수 있는 것 (\d+)자루/, '성한 곡괭이 $1자루').replace(/부서짐\(내구도 (\d+)\/최대 (\d+)\)/g, '내구 $1/$2(부서짐)');
  o.hp_note = `체력 ${o.me.hp}`;
  return o;
}

// The bridge of fromDir copied to out/src-tree, its plan.mjs with a fake chat and the scene record on (the bridge info
// without git: the tree hash of the copy, what a check of that tree accepts). memRead: the database read switch (null: off).
async function recorder(out, { kg, fromDir, memRead = null }) {
  const tree = path.join(out, 'src-tree');
  makeTree({ dest: tree, fromDir });
  const B = bridgeDir(tree), imp = (f) => import(pathToFileURL(path.join(B, f)).href);
  const [{ createPlan }, { createSelector }, { createSceneRecord }, ms, mq] = await Promise.all(['plan.mjs', 'select.mjs', 'scene-record.mjs', 'memstore.mjs', 'memquery.mjs'].map(imp));
  const game = ms.loadGame(kg);
  if (!game) throw new Error(`no game graph in ${kg} (KG_DATA)`);
  const aiplayers = path.join(out, 'AIPlayers'), logs = path.join(out, 'logs');
  fs.mkdirSync(logs, { recursive: true });
  const tpl = fs.readFileSync(path.join(B, 'brief.md'), 'utf8');
  const briefRaw = mq.withTimeHelp(tpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, ''), '- when ago_min:');
  const LIVE = JSON.parse(fs.readFileSync(path.join(LIVE_DIR, 'select-live-20261111.json'), 'utf8'));
  const rec = createSceneRecord({ logsDir: logs, cfg: { sceneRecord: true }, here: B, gameDir: kg, game, gitCmd: path.join(out, 'no-git'), warn: () => {} });
  let n = 0;
  const answer = () => (++n % 3 === 1 ? { decision: 'set', goal: { do: 'craft', item: 'CopperMiningPick', count: 1 }, prefetch: [{ q: 'near', place: 'here' }] } : { decision: 'keep' });
  const refs = new Map();
  const fake = async member => ({ ok: true, text: JSON.stringify({ ...answer(), for: refs.get(member) }), ms: 5, detail: '', usage: { input: 1, output: 1 } });
  const plan = createPlan({ MEMBERS: { claude: { cli: 'claude', name: 'Claude' }, gpt: { cli: 'codex', name: 'ChatGPT' } }, cfg: { prefetchTtlMin: 1e9, aiPlayers: aiplayers, memoryIndex: true, recall: true, recallBudget: {} }, SEATS: {}, VIA_CLI: {},
    call: fake, FAKE_CHAT: fake, adapters: null, game, briefFor: () => 'BRIEF', busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: () => {}, recallLog: () => {}, lat: { claude: [], gpt: [] }, p90Sec: () => 10, DEADLINE_SEC: 1e9,
    selector: createSelector({ game, briefRaw, cfg: {}, logsDir: logs }), memTime: true, lastJoin: { on: () => true, maxGapHours: () => 1e6 }, memRead: memRead && memRead(logs), sceneRecord: rec });
  const writes = [];
  const origWrite = rec.write; rec.write = (o) => { const p = origWrite(o); writes.push(p); return p; };
  const go = (member, rid, extra = {}, world = W) => {
    refs.set(member, { report: extra.report_id ?? rid, goal_rev: extra.goal_rev ?? 22 });
    const rep = structuredClone(LIVE[`r${rid}`].report);
    const me = rep.state?.body?.me || rep.me || {};
    const worldObj = rep.state?.world || rep;
    const tl = Array.isArray(rep.timeline) ? rep.timeline : [];
    const tile = String(me.tile || '').split(',').map(Number);
    const hp = String(me.hp || '100/100').split('/').map(Number);
    const vf = { v: 1, unix: NOW, hp: { now: hp[0] || 100, max: hp[1] || 100, tile: tile.length === 2 && Number.isFinite(tile[0]) && Number.isFinite(tile[1]) ? tile : null }, can_recover_grave: worldObj.can_do?.recover_grave === true, fights: [], last_fight_downs: 0, downs: [], losses: [], open_requests: [] };
    const fm = worldObj.farm && typeof worldObj.farm === 'object' ? worldObj.farm : {};
    const hasFarmWork = fm.ripe > 0 || fm.dry > 0 || (fm.empty > 0 && typeof fm.seeds === 'string' && fm.seeds.trim() !== '' && fm.seeds !== '없음');
    const wf = { v: 5, smelt: { has_alert: Boolean(rep.smelt_alert || tl.some((x) => x?.kind === 'smelt_alert')), has_overlap: Boolean(rep.smelt_overlap || tl.some((x) => x?.kind === 'smelt_overlap')), has_deferred: Boolean(worldObj.smelt_deferred), stations: [], usable: {} }, cook: { has_output: false }, food: { hunger: Number.isInteger(me.hunger) ? me.hunger : -1 }, farm: { has_work: hasFarmWork }, experience: { recent: [] } };
    return plan({ member, world, report_id: rid, goal_rev: 22, report: rep, goal_facts: goalFrom(rep), events_facts: eventsFrom(rep), stock: { v: 2, scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 0, items: {}, unseen: [], noway: [] } }, outside_lines: [], stations: [], chests: [] }, vitals_facts: vf, world_facts: wf, ...extra }, NOW * 1000);
  };
  const done = async () => { await Promise.all(writes); return { tree, aiplayers, scenes: rec.dir, logs, count: fs.readdirSync(rec.dir).length, kg }; };
  return { game, aiplayers, LIVE, go, done };
}

// out: the folder for the tree, the world and the logs; fromDir: the repository root whose bridge records (default this
// checkout). Returns {tree, aiplayers, scenes, logs, count, kg}
export async function makeScenes(out, { kg = KG, fromDir = REPO } = {}) {
  const R = await recorder(out, { kg, fromDir });
  makeWorld(R.aiplayers, R.game);
  await R.go('claude', 12); await R.go('claude', 13);
  await R.go('claude', 14, { report_old: otherForm(R.LIVE.r14.report) });
  await R.go('gpt', 12);
  await R.go('gpt', 14, timeOnly(R.LIVE.r14.report));
  await R.go('gpt', 13, {}, 'not-a-world');
  return R.done();
}

// The database path (memSqlRead on): the made-up world of the bridge's memdb tests replayed into its memory.sqlite, two
// decisions of claude on it (the database answers them).
export const DB_WORLD = 'e'.repeat(32);
export async function makeDbScenes(out, { kg = KG } = {}) {
  const R = await recorder(out, { kg, fromDir: REPO, memRead: (logs) => ({ mode: () => 'on', compare: () => false, logsDir: logs, state: new Map() }) });
  const { makeWorld: dbWorld, replayWorld } = await import(pathToFileURL(path.join(REPO, 'Tools', 'ai-bridge', 'test', 'memdb-equal.mjs')).href);
  dbWorld(R.aiplayers, DB_WORLD, R.game, { clean: true });
  const log = replayWorld(path.join(R.aiplayers, DB_WORLD), path.join(R.aiplayers, DB_WORLD, 'memory.sqlite'));
  if (!/REPLAY OK/.test(log)) throw new Error(`memdb replay: ${log.slice(-300)}`);
  await R.go('claude', 12, {}, DB_WORLD); await R.go('claude', 14, {}, DB_WORLD);
  return R.done();
}

// Stage 5 dedicated 6 scenes (normal hp, low_hp still >= 60s, short fight_end < 2s / < 50% hp,
// back_up 3 downs + grave + ground leftover, open_requests, corrupted vitals_facts).
export async function makeStage5Scenes(out, { kg = KG, fromDir = REPO } = {}) {
  const R = await recorder(out, { kg, fromDir });
  makeWorld(R.aiplayers, R.game);
  const baseReport = (trigger, patch) => {
    const r = structuredClone(R.LIVE.r12.report);
    r.trigger = trigger;
    r.me = { ...(r.me || {}), ...(patch.me || {}) };
    return { ...r, ...patch, me: r.me };
  };
  const baseVitals = (patch = {}) => ({
    v: 1,
    unix: NOW,
    hp: { now: 120, max: 120, tile: [12, -8], has_regen_cd: false, regen_delay_s: 0, regen_pct_5s: 0, steady_regen: 0, still_s: 0, heal_foods: [] },
    can_recover_grave: false,
    fights: [],
    fights_more: 0,
    last_fight_downs: 0,
    downs: [],
    downs_more: 0,
    losses: [],
    open_requests: [],
    ...patch,
  });

  // 1. periodic normal 120/120
  const r1 = baseReport('periodic', { me: { hp: '120/120', tile: '12,-8' }, hp_note: '체력은 저절로 차지 않음. 가방의 회복 음식: 없음.' });
  await R.go('claude', 12, { report_id: 51, report: r1, report_old: { ...structuredClone(r1), hp_note: `지금 120/120. ${r1.hp_note}` }, vitals_facts: baseVitals() });

  // 2. low_hp 35/120, 0 heal foods, still_s: 125
  const r2 = baseReport('low_hp', { me: { hp: '35/120', tile: '12,-8' }, hp_note: '체력은 저절로 차지 않음. 가방의 회복 음식: 없음. 지금 체력은 2분째 35에서 그대로.' });
  await R.go('claude', 12, {
    report_id: 52,
    report: r2,
    report_old: { ...structuredClone(r2), hp_note: `지금 35/120. ${r2.hp_note}` },
    vitals_facts: baseVitals({ hp: { now: 35, max: 120, tile: [12, -8], has_regen_cd: false, regen_delay_s: 0, regen_pct_5s: 0, steady_regen: 0, still_s: 125, heal_foods: [] } }),
  });

  // 3. fight_end 1.4s short fight, end hp 48/120 (< 50%), MushroomBrute
  const r3 = baseReport('fight_end', {
    me: { hp: '48/120', tile: '12,-8' },
    hp_note: '체력은 저절로 차지 않음. 가방의 회복 음식: 없음.',
    recent_fights: ['2초 전 1초: MushroomBrute 1마리(피해 72, 끝 체력 48/120)'],
  });
  await R.go('claude', 12, {
    report_id: 53,
    report: r3,
    vitals_facts: baseVitals({
      hp: { now: 48, max: 120, tile: [12, -8], has_regen_cd: false, regen_delay_s: 0, regen_pct_5s: 0, steady_regen: 0, still_s: 0, heal_foods: [] },
      fights: [{ unix: NOW - 2, ago_s: 2, secs: 1.4, top_enemy: 'MushroomBrute', enemies: { MushroomBrute: 1 }, fell: {}, downs: 0, damage: 72, end_hp: 48, max_hp: 120 }],
    }),
  });

  // 4. back_up 3 downs within 6 tiles / 24h, grave + ground leftover
  const r4 = baseReport('back_up', {
    me: { hp: '120/120', tile: '-60,20' },
    hp_note: '체력은 저절로 차지 않음. 가방의 회복 음식: 없음.',
    recent_downs: [
      '2026-12-06 00:01:00 (-61.0,20.0) 적 SlimeBoss의 공격',
      '2026-12-06 00:06:00 (-61.5,20.2) 적 SlimeBoss의 공격',
      '2026-12-06 00:11:40 (-61.2,20.4) 적 SlimeBoss의 공격',
    ],
    lost_on_down: [{ down: 3, ago_s: 30, fell_at: 'tile:-61,20', missing_on_ground_near: 'tile:-62,11', grave: { state: '남아 있음(마지막으로 본 때 기준)', at: 'tile:-62,11' } }],
  });
  const r4Old = structuredClone(r4);
  r4Old.lost_on_down[0].pick_up_with = 'recover_grave(where tile:-62,11): 무덤이 없어도 그 칸에 가서 서서 자동 줍기로 주움(가방에 자리가 있어야 함; 코드는 스스로 다시 가지 않음)';
  await R.go('claude', 12, {
    report_id: 54,
    report: r4,
    report_old: r4Old,
    vitals_facts: baseVitals({
      hp: { now: 120, max: 120, tile: [-60, 20], has_regen_cd: false, regen_delay_s: 0, regen_pct_5s: 0, steady_regen: 0, still_s: 0, heal_foods: [] },
      can_recover_grave: true,
      downs: [
        { unix: NOW - 640, wall: '2026-12-06 00:01:00', spot: [-61.0, 20.0], killer: 'SlimeBoss', enemies: ['SlimeBoss'] },
        { unix: NOW - 340, wall: '2026-12-06 00:06:00', spot: [-61.5, 20.2], killer: 'SlimeBoss', enemies: ['SlimeBoss'] },
        { unix: NOW - 30, wall: '2026-12-06 00:11:40', spot: [-61.2, 20.4], killer: 'SlimeBoss', enemies: ['SlimeBoss'] },
      ],
      losses: [{ down: 3, ago_s: 30, fell: [-61, 20], items_count: 3, grave: { found: true, gone: false, state: '남아 있음(마지막으로 본 때 기준)', at: [-62, 11], recover_downs: 0 }, ground_left: true, ground_near: 'tile:-62,11' }],
    }),
  });

  // 5. periodic open_requests 1 item (heard: true)
  const r5 = baseReport('periodic', {
    me: { hp: '120/120', tile: '12,-8' },
    hp_note: '체력은 저절로 차지 않음. 가방의 회복 음식: 없음.',
    open_requests: [{ grave: 'tile:-62,11', times: 1, downs: 3, heard: true, reply: '곧 도와줄게' }],
  });
  await R.go('claude', 12, {
    report_id: 55,
    report: r5,
    vitals_facts: baseVitals({
      can_recover_grave: true,
      open_requests: [{ grave: 'tile:-62,11', asked_unix: NOW - 120, times: 1, downs: 3, heard: true }],
    }),
  });

  // 6. periodic corrupted vitals_facts (valid hp, invalid losses type)
  const r6 = baseReport('periodic', { me: { hp: '90/120', tile: '12,-8' }, hp_note: '체력은 저절로 차지 않음. 가방의 회복 음식: 없음.' });
  await R.go('claude', 12, {
    report_id: 56,
    report: r6,
    vitals_facts: { v: 1, unix: NOW, hp: { now: 90, max: 120, tile: [12, -8] }, can_recover_grave: false, fights: [], downs: [], losses: {}, open_requests: [] },
  });

  return R.done();
}
