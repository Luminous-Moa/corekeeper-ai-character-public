// Offline tests of memgraph.mjs (design 7.1-1, -2, -4): a hand-made event set with known answers, the leak cases,
// rotation and a half-written line, and a 100-hour synthetic log for size and speed.
// Run: node test/memgraph.test.mjs [--kg <Tools/knowledge/data>] (the game graph is needed for names; default: this
// checkout's Tools/knowledge/data, read only). Writes only under the OS temp folder.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { performance } from 'node:perf_hooks';
import { spawnSync } from "node:child_process";
import * as M from '../memgraph.mjs';
import { liveBaseChestLine } from '../memrender.mjs';
import { MemIndex } from '../memstore.mjs';
import { DbIndex } from '../memstore-db.mjs';
import { GOES_ON } from '../memquery.mjs';
import { readStock, baseChestKeysOf } from '../stock.mjs';
import { ruleKeys } from '../../knowledge/kg.mjs';
// memall (review-merge 중-2): the links are off by default and follow the front's new path (plan.mjs linksFollow);
// these checks are about the links, so all on here unless AI_MEMGRAPH_LINKS fixed them (SW3 / SW4 check the defaults)
M.linksFollow(true);

const arg = (k, d) => { const i = process.argv.indexOf(`--${k}`); return i > 0 ? process.argv[i + 1] : d; };
const KG = arg('kg', process.env.KG_DATA || M.DEFAULT_KG);
const game = M.loadGame(KG);
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const has = (text, s, what) => ok(text.includes(s), what, text.includes(s) ? '' : `missing '${s}' in:\n${text.slice(0, 700)}`);
const hasNot = (text, s, what) => ok(!text.includes(s), what, text.includes(s) ? `found '${s}' in:\n${text.slice(0, 700)}` : '');

const ROOT = fs.mkdtempSync(path.join(os.tmpdir(), 'memgraph-test-'));
const W = 'a'.repeat(32);
function charDir(member) { const d = path.join(ROOT, W, member); fs.mkdirSync(d, { recursive: true }); return d; }
// the world's shared field (AIPlayers/<world>/farm-plots.json, the mod's AIFarmPlotBook): plots [[x, y, since]]; removed after the scene that uses it
function farmFile(plots) { fs.mkdirSync(path.join(ROOT, W), { recursive: true }); fs.writeFileSync(path.join(ROOT, W, 'farm-plots.json'), JSON.stringify({ v: 1, plots })); }
function farmGone() { fs.rmSync(path.join(ROOT, W, 'farm-plots.json'), { force: true }); }
const C = (o = {}) => ({ hp: 100, hand: '', tool: 'WoodMiningPick', tlv: 1, wpn: 'WoodSword', wlv: 1, alv: 0, area: 'Slime', cell: '0,0', core: 10, mates: 0, hunger: 50, seen: 100, st: 2, ore: -1, ...o });
let nid = 0;
const E = (kind, play, o = {}) => ({ id: ++nid, sess: 's1', t: 1793770000 + play, play, world: W, char: 'claude', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });

console.log(`game graph: ${game ? `${Object.keys(game.nodes).length} nodes` : 'NONE'} (${KG})`);
if (!game) { console.log('the tests need the game graph'); process.exit(1); }

// ---------------------------------------------------------------- 1. hand-made set
console.log('1. hand-made events');
const d1 = charDir('claude');
const ev = [
  E('session_start', 0),
  E('goal_start', 100, { run: 's1.2', ents: ['item:CopperOre', 'cell:0,0', 'area:Slime'], src: 'llm', d: { key: 'gather:CopperOre', count: 5, source: 'llm:claude#1', c: C() } }),
  E('fight', 160, { run: 's1.2', ents: ['enemy:Caveling', 'player:Luminous'], d: { secs: 12, enemies: { Caveling: 2 }, with: ['Luminous(호스트)'], together: true, downs: 1, boss: '' } }),   // old fight: no cell, no c
  E('down', 170, { run: 's1.2', ents: ['enemy:Caveling', 'enemy:MushroomBrute', 'cell:-5,7', 'area:Slime'], d: { cause: '2026-11-04 15:18:04 (-73.5,127.1) 적 근처(Caveling 1.4)', enemies: ['Caveling', 'MushroomBrute'], c: C({ cell: '-5,7', core: 140 }) } }),
  E('goal_end', 300, { run: 's1.2', ents: ['item:CopperOre', 'cell:-5,7', 'area:Slime'], d: { run: 's1.2', key: 'gather:CopperOre', item: 'CopperOre', count: 5, outcome: 'blocked', cls: 'tool_weak', cause: '도구 부족', got: 0, secs: 200, downs: 1, down_by: ['Caveling'], area: 'Slime', source: 'llm', c0: C(), c1: C({ cell: '-5,7' }), play0: 100, play1: 300 } }),
  E('area_enter', 400, { ents: ['area:Larva', 'cell:-9,3'], d: { area: 'Larva', from: 'Slime', first: true, with: [], c: C({ area: 'Larva', cell: '-9,3' }) } }),
  E('fight', 500, { ents: ['enemy:Larva', 'cell:-9,3', 'area:Larva'], d: { secs: 8, enemies: { Larva: 3 }, with: [], together: false, downs: 0, boss: '', c: C({ wlv: 2, area: 'Larva', cell: '-9,3' }) } }),
  E('item_first', 510, { ents: ['item:Slime'], d: { item: 'Slime', count: 2 } }),
  E('plan_result', 600, { run: null, src: 'llm', d: { result: 'accepted', report: 3, trigger: 'goal_done', decision: 'set', goal: 'gather CopperOre 5', why: '동굴인 근처 구리는 피하고 서쪽으로 간다', say: '가요', reason: '', secs: 5 } }),
  E('plan_result', 650, { src: 'game', d: { result: 'dropped', report: 4, trigger: 'goal_done', decision: 'set', goal: 'gather TinOre 3', why: '동굴인 피해서 주석', say: '', reason: 'can_do 밖', secs: 4 } }),
  E('base_set', 700, { ents: ['cell:-2,2', 'area:Slime'], src: 'host', d: { tile: [-32, 32], by: '호스트', with: [], c: C({ wlv: 2 }) } }),
  E('boss_seen', 800, { run: null, ents: ['enemy:SlimeBoss'], d: { boss: 'SlimeBoss', first: true, hp: 6000, max: 6000, c: C({ wlv: 2, cell: '-5,-2' }) } }),
];
fs.writeFileSync(path.join(d1, 'events.jsonl'), ev.map((e) => JSON.stringify(e)).join('\n') + '\n');
fs.writeFileSync(path.join(d1, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 900 }));
fs.writeFileSync(path.join(d1, 'known.json'), JSON.stringify({
  version: 1,
  seenId: [3050, 3020, 1500, 4004], seenAt: [],
  heldId: [10], heldAt: [],
  foughtId: [3050], foughtAt: [],
  patterns: ['3050:melee'], patternsAt: [],
  variants: [], variantsAt: [],
  tiles: [], tilesAt: [], dropSrc: [], dropItem: [],
}));
fs.writeFileSync(path.join(d1, 'memory.json'), JSON.stringify({ baseSet: 1, baseXY: [-32, 32], oreXY: [-70, 120, -72, 118, 200, 200], oreId: [1500, 1500, 1505], stationId: [4004], stationXY: [-30, 30] }));
let ctx = M.context({ root: ROOT, world: W, member: 'claude', game, tile: [-70, 122] });
ok(ctx.idx.ev.length === ev.length, `index has ${ev.length} events (got ${ctx.idx.ev.length})`);
ok(ctx.play === 900, 'now = exp_state play (900)');
ok(ctx.cond && ctx.cond.w === 2, 'now conditions = latest event with conditions (weapon Lv2)');

const idxText = M.memoryIndex(ctx);
console.log(idxText.split('\n').map((l) => '    | ' + l).join('\n'));
has(idxText, '전체 항목(점수순): 적', 'index header describes complete entries in relevance order');
has(idxText, 'o:3050 동굴인', 'enemy row keyed o:3050 with the Korean name');
has(idxText, 'tile:-74,127', 'down spot keyed by the cause tile (R3-나)');
has(idxText, 'p:Luminous (호스트)', 'teammate keyed p:<name>, the role outside the key (R3-다, review 5)');
const mateKey = (idxText.match(/\n (p:\S+)/) || [])[1];
ok(mateKey === 'p:Luminous' && M.runQuery(ctx, { q: 'about', target: mateKey }).text.includes('함께 싸움 1'), `the index's teammate key as is finds the fights (${mateKey})`);
has(M.runQuery(ctx, { q: 'about', target: 'p:Luminous(호스트)' }).text, '함께 싸움 1', 'a key with the role glued on still resolves');
has(idxText, '싸움 1(그중 장소 추정 1)', 'biome fights count the estimated ones, marked (review 7)');
has(idxText, '게임 지식', 'game knowledge line');
// R3-나: near on the index's tile key finds that down
const nearKey = M.runQuery(ctx, { q: 'near', place: 'tile:-74,127' });
has(nearKey.text, '쓰러짐', 'near tile:<index key> finds the down there');

const about = M.runQuery(ctx, { q: 'about', target: 'o:3050' });
console.log(about.text.split('\n').map((l) => '    | ' + l).join('\n'));
has(about.text, '가장 가까운 적 1', 'about: nearest-enemy downs counted apart from near ones');
has(about.text, '(장소 추정)', 'old fight without a place is marked estimated');
has(about.text, '그때 조건 모름', 'old fight without conditions says unknown (R3-라)');
has(about.text, '그때 무기 Lv1(지금 2)', 'down line shows then vs now');
const aboutBrute = M.runQuery(ctx, { q: 'about', target: 'o:3180' });
has(aboutBrute.text, '가장 가까운 적 0', 'MushroomBrute was near, not nearest');

const goal = M.runQuery(ctx, { q: 'goal', key: 'g:gather:CopperOre' });
has(goal.text, '막힘(도구 부족)', 'goal: the blocked run with its cause');
has(goal.text, '그때 캐는 도구 Lv1', 'goal: tool level then');
has(M.runQuery(ctx, { q: 'goal', key: 'gather:TinOre' }).text, '기록 없음', 'goal without runs: no record');
// 검색 결과 보강 (2026-11-12): what happened inside the attempt, under its line
has(goal.text, '\n  · 시작 [e:2] ', 'goal: the attempt shows its start event');
has(goal.text, '\n  · [e:4] ', 'goal: the attempt shows its down');
has(goal.text, '\n  · 싸움 1번({"q":"follow","id":"r:s1.2","rel":"fight"})', 'goal: the fights of the attempt are counted with the follow query');
ok(goal.text.indexOf('[r:s1.2]') < goal.text.indexOf('· 시작 [e:2]'), 'goal: the inside comes under the attempt line');
{ const w = M.runQuery(ctx, { q: 'when', ago_min: [12, 6] }).text;   // play 180..540: the attempt started at 100 and ended at 300
  has(w, '(이 구간 앞에 시작해 이어지던 목표) [e:2] ', 'when: the start of the attempt going on as the window began');
  ok(w.split('\n')[1].startsWith('(이 구간 앞에'), 'when: that line comes first, before the events'); }
hasNot(M.runQuery(ctx, { q: 'when', ago_min: [12, 6], kind: 'down' }).text, '이 구간 앞에', 'when with a kind filter: no such line');
hasNot(M.runQuery(ctx, { q: 'when', ago_min: [14, 6] }).text, '이 구간 앞에', 'when whose window holds the start: no such line');
hasNot(M.runQuery(ctx, { q: 'when', ago_min: [9, 6] }).text, '이 구간 앞에', 'when after the attempt ended: no such line');
const emp = M.runQuery(ctx, { q: 'about', target: 'Slime' }).text;
ok(/area:Slime [^:]*: /.test(emp) && emp.includes('o:1630 슬라임'), 'an empty result keeps the key and the name (review 4)', emp);
has(M.runQuery(ctx, { q: 'about', target: 'o:4004' }).text, 'o:4004 용광로', 'open but not met: key and name with 기록 없음');

const near = M.runQuery(ctx, { q: 'near', place: 'here', radius: 32 });
has(near.text, '쓰러짐', 'near here: the down 5 tiles away');
has(near.text, '기억한 광석: 구리 광석(CopperOre) 2곳', 'near here: remembered ores inside the radius only');
const nearBase = M.runQuery(ctx, { q: 'near', place: 'base' });
has(nearBase.text, '기지를 정함', 'near base: the base event');
has(nearBase.text, '용광로', 'near base: the remembered furnace');
// I6 (2026-11-12): a bare coordinate is read as tile:x,y, and the reading is said (was: the usage line)
has(M.runQuery(ctx, { q: 'near', place: '-74,127' }).text, '(칸 이름을 고쳐 읽음: place 좌표→tile:x,y)\n타일 -74,127 둘레', 'near with a bare coordinate: read as tile:x,y, said so');
has(M.runQuery(ctx, { q: 'near', place: 'somewhere' }).text, 'place는', 'near with a place it cannot read: usage');

const when = M.runQuery(ctx, { q: 'when', ago_min: [14, 6] });   // play 60..540
has(when.text, '쓰러짐', 'when [14,6] min ago includes the down at play 170');
hasNot(when.text, '기지를 정함', 'when [14,6] leaves out the base at play 700');
has(M.runQuery(ctx, { q: 'when', ago_min: '−90' }).text, '숫자 둘', 'when with a bad ago_min: usage');

const fol = M.runQuery(ctx, { q: 'follow', id: 'e:4' });
has(fol.text, 'r:s1.2', 'follow e:4 (the down) leads to its run');
const folRun = M.runQuery(ctx, { q: 'follow', id: 'r:s1.2', rel: 'down' });
has(folRun.text, '쓰러짐', 'follow r:s1.2 rel down');
has(M.runQuery(ctx, { q: 'follow', id: 'e:999' }).text, '사건 번호', 'follow a missing id: the id range');

const fnd = M.runQuery(ctx, { q: 'find', text: '동굴인' });
has(fnd.text, '관찰 아님', 'find: an LLM line is marked not an observation');
ok(/관찰 \d+, 전에 한 말 2/.test(fnd.text), `find: a dropped answer's why counts as said, not observed (review 6): ${fnd.text.split('\n')[0]}`);
ok(fnd.text.indexOf('관찰 아님') > fnd.text.indexOf('쓰러짐'), 'find: observations first, the LLM line after');

// names: Slime is a biome and an item; Larva a biome and an enemy (both shown)
const sl = M.resolveTarget(ctx, 'Slime');
ok(sl.keys.includes('area:Slime') && sl.keys.includes('o:1630'), `Slime -> biome and item (${sl.keys.join(', ')})`);
const la = M.resolveTarget(ctx, 'Larva');
ok(la.keys.includes('area:Larva') && la.keys.includes('o:3001'), `Larva -> biome and enemy (${la.keys.join(', ')})`);
ok(M.resolveTarget(ctx, '잠긴 바다').keys[0] === 'area:Sea', 'a biome by its Korean name');
ok(M.resolveTarget(ctx, 'tile:-1.5,3').err, 'a non-integer tile key is refused');

const gm = M.runQuery(ctx, { q: 'game', op: 'how', target: '구리 광석' });
has(gm.text, 'o:1500', 'game how on an open item');
has(M.runQuery(ctx, { q: 'game', op: 'bad', target: 'x' }).text, 'op는', 'game with a bad op: usage');
// game rules (rules.json): open to every character, also with an empty known view
const gr = M.runQuery(ctx, { q: 'game', op: 'rule', target: '스폰 바닥 없애기' });
has(gr.text, 'r:floor-remove-tool', 'game rule: words find the rule (spawn floor removal)');
has(gr.text, '[사용자+게임 데이터]', 'game rule: each line says how it is known');
ok(gr.hits > 0, 'game rule: hits counted');
has(M.runQuery(ctx, { q: 'game', op: 'rule' }).text, `규칙 ${ruleKeys(game, ctx.view).length}개`, 'game rule without target: the list of rules (those open to a character)');
has(M.runQuery(ctx, { q: 'game', op: 'rule', target: '없는낱말xyz' }).text, "'없는낱말xyz' 0건", 'game rule with no hit: identifies the unsuccessful search');
has(M.runQuery(ctx, { q: 'game', op: 'rule', target: 'core-no-place' }).text, '놓을 수 없는', 'game rule by id');
has(idxText, `게임 규칙 ${ruleKeys(game, ctx.view).length}개`, 'memory index tells the rule query exists');
// game facts: staged experience opening (claude fought 3050 with melee, only saw 3020, never saw 3061).
if (game.sources.facts) {
  const gf = M.runQuery(ctx, { q: 'game', op: 'uses', target: 'o:3050' });
  has(gf.text, '공격(근접): 피해 102(보통 난이도; 어려움 2배·캐주얼 절반), 예고 0.35초', 'game uses of a fought+melee monster: the attack line (kind, damage, tell)');
  has(gf.text, '쿨다운 1~3초, 사거리 1.5칸', 'game uses of a fought+melee monster: cooldown and range');
  has(gf.text, '쫓는 속도 5칸/초, 쫓기 시작 거리 8칸', 'game uses of a fought monster: chase speed and start distance');
  has(gf.text, '몬스터: 체력 510', 'game uses of a fought monster: the hp line is open too');
  hasNot(gf.text, '원본 키', 'no developer-only raw keys in the answer');
  hasNot(gf.text, '드롭 표', 'no drop table in the answer');
  ok(gf.hits > 3, 'fact lines are counted as hits');
  has(M.runQuery(ctx, { q: 'game', op: 'how', target: '동굴인' }).text, '공격(근접): 피해 102', 'game how by name of a fought+melee monster carries the attack line');
  // seen-only boss (3020): boss_seen HP hidden in about and game uses hides boss patterns/HP.
  const seenBossAbout = M.runQuery(ctx, { q: 'about', target: 'o:3020' }).text;
  hasNot(seenBossAbout, '체력 6000', 'seen-only boss_seen event hides boss HP until fought');
  const seenBossUses = M.runQuery(ctx, { q: 'game', op: 'uses', target: 'o:3020' }).text;
  hasNot(seenBossUses, '보스 점프:', 'seen-only boss hides unexperienced boss jump');
  has(M.runQuery(ctx, { q: 'game', op: 'uses', target: 'o:3061' }).text, '열리지 않음', 'game uses of an unseen monster: not open');
  hasNot(M.runQuery(ctx, { q: 'game', op: 'uses', target: 'o:3061' }).text, '피해 48', 'no attack value of the unseen monster');
  has(M.runQuery(ctx, { q: 'game', op: 'rule', target: '회피' }).text, 'r:f-damage-R03', 'game rule finds a rule read from the game code');
  hasNot(M.runQuery(ctx, { q: 'game', op: 'rule', target: 'f-damage-U01' }).text, '미확인', 'an unverified extracted rule is not given to a character');
  hasNot(M.runQuery(ctx, { q: 'game', op: 'rule', target: 'f-base-boss-spawn' }).text, 'BossSpawnSystem', 'an extracted rule about boss spawning is not given to a character');
  hasNot(M.runQuery(ctx, { q: 'game', op: 'rule', target: '회피' }).text, '참고:', 'an extracted rule comes without the extraction notes');
  hasNot(gf.text, '이동 속도 50', 'the raw speed number is replaced by tiles per second');
  ok(ruleKeys(game, ctx.view).length < ruleKeys(game).length, 'the character sees fewer rules than the developer (extracted rules are closed unless listed)');
} else console.log('  (this graph has no facts: the game-fact checks are skipped — build with --facts)');
has(M.runQuery(ctx, { q: 'nope' }).text, '모르는 q', 'unknown q: the list');

const noGame = M.context({ root: ROOT, world: W, member: 'claude', game: null, tile: [-70, 122] });
has(M.memoryIndex(noGame), '게임 자료 없음', 'no game graph: the index head says so (review 8)');
// ---------------------------------------------------------------- 2. leaks
console.log('2. leaks');
const never = M.resolveTarget(ctx, 'OctarineOre');
ok(!never.keys.length, 'a never-seen object name does not resolve');
hasNot(never.err || '', '1522', 'its id is not shown');
const sug = M.resolveTarget(ctx, '구리');
ok(sug.keys.length === 1 || /비슷한 것/.test(sug.err || ''), 'a partial name resolves inside the allowed set');
const wrong = M.resolveTarget(ctx, 'Octarin');
hasNot(wrong.err || '', '팔색석', 'suggestions come only from open/own objects');
has(M.runQuery(ctx, { q: 'game', op: 'how', target: 'o:1522' }).text, '열리지 않음', 'game how on a closed o: key: not open, no name');
hasNot(M.runQuery(ctx, { q: 'game', op: 'how', target: 'o:1522' }).text, '팔색석', 'no name of the closed object');
hasNot(M.runQuery(ctx, { q: 'about', target: 'o:1522' }).text, '팔색석', 'about on a closed key does not leak');
const fo = M.runQuery(ctx, { q: 'follow', id: 'o:1500' });
hasNot(fo.text, '드롭 표', 'follow o: shows memory relations only');
// known.json missing: an empty view (never the developer's full view)
const d2 = charDir('gemini');
fs.writeFileSync(path.join(d2, 'events.jsonl'), ev.slice(0, 4).map((e) => JSON.stringify({ ...e, char: 'gemini' })).join('\n') + '\n');
const c2 = M.context({ root: ROOT, world: W, member: 'gemini', game });
ok(c2.view && c2.view.stations.size === 0 && !c2.view.open.has('o:3050'), `known.json missing -> empty view: no station, nothing seen (open ${c2.view?.open.size}: the hand recipes only)`);
has(M.runQuery(c2, { q: 'game', op: 'how', target: 'o:4004' }).text, '열리지 않음', 'empty view: furnace not open');
has(M.runQuery(c2, { q: 'game', op: 'rule', target: '빛 스폰' }).text, 'r:spawn-light', 'empty view: rules still open');
// known.json unreadable after a good read: the last view stays
fs.writeFileSync(path.join(d2, 'known.json'), JSON.stringify({ seenId: [4004], heldId: [] }));
const c3 = M.context({ root: ROOT, world: W, member: 'gemini', game });
fs.writeFileSync(path.join(d2, 'known.json'), '{"seenId":[40');   // being rewritten
const c4 = M.context({ root: ROOT, world: W, member: 'gemini', game, index: c3.idx });
ok(c4.view === c3.view && c4.view.open.has('o:4004'), 'known.json half-written -> the last view');
// another character's memory is not in this one's
hasNot(M.runQuery(c2, { q: 'find', text: '서쪽' }).text, '서쪽으로', "gemini does not see claude's records");

// ---------------------------------------------------------------- rotation and a half-written line
console.log('3. rotation, appends, half-written line');
const d3 = charDir('grok');
const mk = (i) => JSON.stringify(E('fight', 1000 + i, { ents: ['enemy:Caveling', 'cell:1,1'], d: { secs: 3, enemies: { Caveling: 1 }, with: [], downs: 0, c: C() } }));
fs.writeFileSync(path.join(d3, 'events.jsonl'), [mk(1), mk(2)].join('\n') + '\n' + mk(3).slice(0, 40));
const g3 = M.context({ root: ROOT, world: W, member: 'grok', game });
ok(g3.idx.ev.length === 2, `half-written last line waits (2 events, got ${g3.idx.ev.length})`);
fs.appendFileSync(path.join(d3, 'events.jsonl'), mk(3).slice(40) + '\n' + mk(4) + '\n');
M.context({ root: ROOT, world: W, member: 'grok', game, index: g3.idx });
ok(g3.idx.ev.length === 4, `appended lines are read from the last offset (4, got ${g3.idx.ev.length})`);
const rb = g3.idx.rebuilds;
fs.renameSync(path.join(d3, 'events.jsonl'), path.join(d3, 'events-20261104-1.jsonl'));   // rotation: events.jsonl gone for a moment
M.context({ root: ROOT, world: W, member: 'grok', game, index: g3.idx });
ok(g3.idx.ev.length === 4 && g3.idx.rebuilds === rb + 1, `rotation rebuilds once, nothing lost (${g3.idx.ev.length})`);
fs.writeFileSync(path.join(d3, 'events.jsonl'), mk(5) + '\n');
M.context({ root: ROOT, world: W, member: 'grok', game, index: g3.idx });
ok(g3.idx.ev.length === 5, `new events.jsonl after the rotation (5, got ${g3.idx.ev.length})`);

// ---------------------------------------------------------------- 4. 100 hours synthetic
console.log('4. 100-hour synthetic (size, speed)');
const d4 = charDir('big');
const enemies = ['Caveling', 'MushroomBrute', 'Larva', 'CavelingShaman', 'SlimeBlob', 'MushroomEnemy', 'CavelingSpearman', 'CavelingSkirmisher'];
const areas = ['Slime', 'Larva', 'Stone', 'Nature', 'Sea', 'Desert'];
const lines = [];
let id = 0, run = '';
const N = 21000;
for (let i = 0; i < N; i++) {
  const play = Math.round((i / N) * 100 * 3600);
  const cx = Math.floor(Math.sin(i / 300) * 40), cy = Math.floor(Math.cos(i / 300) * 40), area = areas[Math.floor(i / 3500) % areas.length];
  const c = C({ wlv: 1 + Math.floor(i / 3500), alv: Math.floor(i / 4000), hp: 100 + Math.floor(i / 300), cell: `${cx},${cy}`, area });
  const r = i % 20;
  let e;
  if (r === 0) { run = `s.${id + 1}`; e = { kind: 'goal_start', run, ents: [`item:CopperOre`, `cell:${cx},${cy}`, `area:${area}`], d: { key: 'gather:CopperOre', count: 5, source: 'llm', c } }; }
  else if (r === 19) e = { kind: 'goal_end', run, ents: [`cell:${cx},${cy}`], d: { run, key: ['gather:CopperOre', 'gather:TinOre', 'explore', 'craft:CopperBar'][i % 4], item: 'CopperOre', count: 5, outcome: i % 3 ? 'completed' : 'blocked', cls: i % 3 ? '' : 'no_source', cause: '', got: 3, secs: 300, downs: 0, down_by: [], area, source: 'llm', c0: c, c1: c, play0: play - 300, play1: play } };
  else if (r === 7) e = { kind: 'down', run, ents: [`enemy:${enemies[i % 8]}`, `cell:${cx},${cy}`, `area:${area}`], d: { cause: `x (${cx * 16 + 3}.5,${cy * 16 + 4}.1) y`, enemies: [enemies[i % 8]], c } };
  else if (r % 3 === 0) e = { kind: 'fight', run, ents: [`enemy:${enemies[i % 8]}`, `enemy:${enemies[(i + 3) % 8]}`, `cell:${cx},${cy}`, `area:${area}`, 'player:Luminous'], d: { secs: 10, enemies: { [enemies[i % 8]]: 2 }, with: ['Luminous(호스트)'], downs: 0, boss: '', c } };
  else if (r % 5 === 1) e = { kind: 'plan_result', run, ents: [], src: 'llm', d: { result: 'accepted', report: i, trigger: 'goal_done', decision: 'set', goal: 'gather CopperOre 5', why: '구리를 더 모은다', say: '', reason: '', secs: 5 } };
  else e = { kind: 'item_first', run, ents: [`item:${['Wood', 'Slime', 'CopperOre', 'TinOre'][i % 4]}`], d: { item: 'Wood', count: 1 } };
  lines.push(JSON.stringify({ id: ++id, sess: 's', t: 1793770000 + play, play, world: W, char: 'big', src: 'game', ...e }));
}
fs.writeFileSync(path.join(d4, 'events.jsonl'), lines.join('\n') + '\n');
fs.writeFileSync(path.join(d4, 'exp_state.json'), JSON.stringify({ play: 100 * 3600 }));
const mb = fs.statSync(path.join(d4, 'events.jsonl')).size / 1e6;
global.gc?.(); const heap0 = process.memoryUsage().heapUsed;
let t = performance.now();
const big = M.context({ root: ROOT, world: W, member: 'big', game, tile: [10, 10] });
const build = performance.now() - t;
global.gc?.(); const heap = (process.memoryUsage().heapUsed - heap0) / 1e6;
t = performance.now();
fs.appendFileSync(path.join(d4, 'events.jsonl'), JSON.stringify({ id: ++id, sess: 's', t: 1, play: 360000, world: W, char: 'big', kind: 'fight', run: null, ents: ['enemy:Caveling'], src: 'game', d: { secs: 3, enemies: { Caveling: 1 }, with: [], downs: 0 } }) + '\n');
M.context({ root: ROOT, world: W, member: 'big', game, index: big.idx, tile: [10, 10] });
const append = performance.now() - t;
const qs = [{ q: 'about', target: 'o:3050' }, { q: 'goal', key: 'g:gather:CopperOre' }, { q: 'near', place: 'here' }, { q: 'when', ago_min: [120, 60] }, { q: 'follow', id: 'o:3050', rel: 'down' }, { q: 'find', text: '구리' }, { q: 'game', op: 'uses', target: 'o:1500' }];
const times = [];
for (let k = 0; k < 20; k++) for (const q of qs) { t = performance.now(); M.runQuery(big, q); times.push(performance.now() - t); }
times.sort((a, b) => a - b);
t = performance.now();
const bigIdx = M.memoryIndex(big);
const idxMs = performance.now() - t;
const sizes = qs.map((q) => M.runQueries(big, [q]).text.length);
console.log(`    events ${N + 1} (${mb.toFixed(1)} MB): build ${build.toFixed(0)} ms, heap +${heap.toFixed(0)} MB, append ${append.toFixed(1)} ms, query p50 ${times[times.length >> 1].toFixed(2)} ms p95 ${times[Math.floor(times.length * 0.95)].toFixed(2)} ms max ${times.at(-1).toFixed(1)} ms, index ${idxMs.toFixed(1)} ms ${bigIdx.length} chars, one-query results ${Math.min(...sizes)}-${Math.max(...sizes)} chars`);
ok(build < 1500, 'build under 1.5 s');
ok(times[Math.floor(times.length * 0.95)] < 100, 'query p95 under 100 ms');
const four = M.runQueries(big, qs.slice(0, 4));
ok(four.log.length === 4 && four.items.every((x) => x.sent), `4 queries -> 4 run, ${four.text.length} chars`);

// ---------------------------------------------------------------- fight details, problem and order events (자연어 명령 검수 반영)
console.log('4b. fight details, problem and order events');
{
  const d5 = charDir('nl');
  const ev5 = [
    { ...E('fight', 100, { ents: ['enemy:MushroomBrute'], d: { secs: 21, enemies: { MushroomBrute: 1 }, with: [], downs: 0, boss: '', end_hp: 42, max_hp: 100, damage: 58, fell: { MushroomBrute: 1 }, c: C() } }), char: 'nl' },
    { ...E('problem', 110, { src: 'llm', d: { text: '버섯 야수에게 계속 짐', say: '무기부터 바꿀게요', report: 3, trigger: 'fight_end' } }), char: 'nl' },
    { ...E('order', 120, { src: 'llm', d: { text: '@Claude 구리 캐 와', was: '받음', now: '미룸', why: '체력이 낮아 먼저 회복', report: 4, trigger: 'host_said' } }), char: 'nl' },
  ];
  fs.writeFileSync(path.join(d5, 'events.jsonl'), ev5.map((e) => JSON.stringify(e)).join(String.fromCharCode(10)) + String.fromCharCode(10));
  fs.writeFileSync(path.join(d5, 'exp_state.json'), JSON.stringify({ play: 200 }));
  const c5 = M.context({ root: ROOT, world: W, member: 'nl', game, tile: [0, 0] });
  const w5 = M.runQuery(c5, { q: 'when', ago_min: [10, 0] }).text;
  has(w5, '받은 피해 58, 끝 체력 42/100', 'a fight line carries damage taken and end health');
  has(w5, '쓰러진 적 MushroomBrute×1(누가 쳤는지 모름)', 'a fight line carries the enemies that fell in view');
  has(w5, '문제 보고: "버섯 야수에게 계속 짐" (전에 nl가 한 말, 관찰 아님)', 'a problem report reads as something said, not seen');
  has(w5, '호스트의 지시 "@Claude 구리 캐 와"(호스트가 실제로 한 말) 받음→미룸 · nl의 해석: "체력이 낮아 먼저 회복" (관찰 아님)', 'a host instruction change is in the record: the words as said, the reading as not seen');
}

// ---------------------------------------------------------------- prefetch freezing (R2-2)
console.log('5. prefetch freezing');
const fz = M.freezeQueries([{ q: 'near', place: 'here' }, { q: 'when', ago_min: [30, 0] }, { q: 'about', target: 'o:3050' }, { q: 'x' }], { tile: [5, 6], play: 7200 });
ok(fz.length === 4 && fz[0].place === 'tile:5,6' && fz[1].play[0] === 5400 && fz[1].play[1] === 7200 && !fz[1].ago_min, 'here -> the tile then; ago_min -> absolute play range; every query kept');
const later = { ...ctx, play: 99999 };
has(M.runQuery(later, fz[1]).text, '사건 0개', 'a frozen when keeps its range when run later');

// Information limits: actual query and index entry points must retain all evidence.
{
  const dir = charDir('unlimited');
  const many = Array.from({length: 20}, (_, i) => E('order', 10 + i, {
    ents: ['enemy:ObservedEnemy' + i, 'cell:0,0'],
    src: 'host', d: {text: 'RETENTION_' + i + '_' + 'evidence'.repeat(100), was: '', now: 'follow', why: 'retain'}
  }));
  fs.writeFileSync(path.join(dir, 'events.jsonl'), many.map(e => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({play: 100}));
  fs.writeFileSync(path.join(dir, 'known.json'), '{}');
  const full = M.context({root: ROOT, world: W, member: 'unlimited', game, tile: [0,0]});
  const q = M.runQueries(full, [{q:'find',text:'RETENTION_'}], {limit: 20});
  ok(q.text.length > 2500 && q.text.includes('RETENTION_0_') && q.text.includes('RETENTION_19_'), 'query result retains long first and last evidence beyond old 2500/1200/160 limits');
  ok(!q.text.includes('잘림'), 'information is not marked or silently truncated even with a legacy text limit');
  const additional = Array.from({length:8}, (_,i) => E('fight', 50+i, {ents:['enemy:ExtraEnemy'+i,'area:ExtraArea'+i,'cell:'+i+',0'],d:{enemies:{['ExtraEnemy'+i]:1},with:['Mate'+i+'(AI)'],secs:1,c:C({area:'ExtraArea'+i,cell:i+',0'})}}));
  fs.appendFileSync(path.join(dir,'events.jsonl'), additional.map(e=>JSON.stringify(e)).join('\n')+'\n');
  const indexed = M.context({root:ROOT,world:W,member:'unlimited',game,tile:[0,0]});
  const index = M.memoryIndex(indexed, 20);
  ok(index.length > 1000 && index.includes('ExtraEnemy7') && index.includes('ExtraArea7') && index.includes('Mate7'), 'index retains more than four enemies/places and three mates beyond old text ceiling');
  const longNear = M.runQuery(ctx, {q:'near',place:'here',radius:300});
  has(longNear.text, '300', 'near accepts the requested radius beyond the old 16/32/48 choices');
}
// ---------------------------------------------------------------- 6. what this character did with the host (호스트-기억)
console.log('6. things done with the host');
{
  const dir = charDir('hm');
  let id = 0;
  const H = (kind, play, o = {}) => ({ id: ++id, sess: o.sess || 'h1', t: 1, play, world: W, char: 'hm', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
  const evh = [
    // an old log: the host is only known from a fight's "(호스트)"; orders and goals carry no name
    H('fight', 10, { ents: ['enemy:Caveling', 'player:Luminous'], d: { secs: 5, enemies: { Caveling: 1 }, with: ['Luminous(호스트)'], downs: 0, c: C() } }),
    H('order', 20, { src: 'llm', d: { text: '@Hm 나무 투구 하나 줘', was: '받음', now: '따름', why: '호스트가 투구를 원함', report: 2, trigger: 'host_said' } }),
    H('plan_result', 21, { run: 'h1.22', src: 'llm', d: { result: 'accepted', report: 2, trigger: 'host_said', decision: 'set', goal: 'gather Wood 3 → give WoodHelm 1 Luminous', why: '나무 모아 투구 만들어 건넴', say: '응, 줄게!' } }),
    H('goal_start', 21, { run: 'h1.22', d: { key: 'gather:Wood', count: 3, source: 'llm:hm#2' } }),
    H('goal_end', 60, { run: 'h1.22', d: { run: 'h1.22', key: 'gather:Wood', item: 'Wood', count: 3, start: 0, outcome: 'completed', got: 3, secs: 40, source: 'llm', source_raw: 'llm:hm#2', play0: 21, play1: 60 } }),
    H('goal_start', 60, { run: 'h1.30', d: { key: 'give:WoodHelm', count: 1, source: 'llm:hm#2' } }),
    H('goal_end', 80, { run: 'h1.30', d: { run: 'h1.30', key: 'give:WoodHelm', item: 'WoodHelm', count: 1, outcome: 'completed', secs: 20, source: 'llm', source_raw: 'llm:hm#2', play0: 60, play1: 80 } }),
    H('order', 81, { src: 'llm', d: { text: '@Hm 나무 투구 하나 줘', was: '따름', now: '끝남', why: 'goal done', report: 3, trigger: 'goal_done' } }),
    H('base_set', 90, { src: 'host', ents: ['cell:0,0'], d: { tile: [3, 3], by: '호스트', with: [] } }),
    H('area_enter', 100, { ents: ['area:Larva', 'cell:-3,3'], d: { area: 'Larva', first: true, with: ['Luminous'] } }),
    H('goal_end', 130, { run: 'h1.40', d: { run: 'h1.40', key: 'follow', count: 0, outcome: 'completed', secs: 30, source: 'llm', source_raw: 'llm:hm#4', play0: 100, play1: 130 } }),
    // three fights close together: one episode; one much later: another
    ...[600, 660, 720].map((p) => H('fight', p, { ents: ['enemy:MushroomBrute', 'player:Luminous', 'cell:1,1'], d: { secs: 10, enemies: { MushroomBrute: 1 }, with: ['Luminous(호스트)'], downs: 0, c: C({ cell: '1,1' }) } })),
    H('fight', 2000, { ents: ['enemy:Caveling', 'player:Luminous', 'cell:2,2'], d: { secs: 4, enemies: { Caveling: 1 }, with: ['Luminous(호스트)', 'Gemini(AI)'], downs: 0, c: C({ cell: '2,2' }) } }),
    // a newer log: talk with the host's name, the say linked to the host, a give with its recipient recorded
    H('chat', 2100, { sess: 'h2', src: 'host', ents: ['player:Luminous'], d: { from: 'Luminous', role: 'host', to: ['Hm'], text: '@Hm 나랑 뭐 했지?' } }),
    H('chat', 2110, { sess: 'h2', src: 'llm', ents: ['player:Luminous'], d: { from: 'Hm', role: 'me', host: 'Luminous', text: '같이 버섯 야수 잡았잖아, Luminous!', trigger: 'host_said' } }),
    H('goal_end', 2200, { sess: 'h2', run: 'h2.5', ents: ['item:CopperBar', 'player:Luminous'], d: { run: 'h2.5', key: 'give:CopperBar', item: 'CopperBar', count: 2, outcome: 'completed', secs: 9, source: 'llm', source_raw: 'llm:hm#1', to: 'Luminous', play0: 2190, play1: 2200 } }),
  ];
  fs.writeFileSync(path.join(dir, 'events.jsonl'), evh.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 2300 }));
  fs.writeFileSync(path.join(dir, 'known.json'), '{}');
  const hc = M.context({ root: ROOT, world: W, member: 'hm', game, tile: [0, 0] });
  ok(hc.idx.hostName() === 'Luminous', 'the host name comes from the records (fights, talk)');
  const a = M.runQuery(hc, { q: 'about', target: 'Luminous' }).text;
  console.log(a.split('\n').map((l) => '    | ' + l).join('\n'));
  has(a, 'p:Luminous Luminous(호스트): 부탁받은 일 1 · 주고받은 것 2 · 함께 한 일 3 · 나눈 말 2 · 함께 싸움 5(묶음 3)', 'about <host name>: one count per relation');
  has(a, '"@Hm 나무 투구 하나 줘"(Luminous가 실제로 한 말) · 받음→따름→끝남 · hm의 해석: "호스트가 투구를 원함" (관찰 아님) · 세운 목표: gather Wood 3 → give WoodHelm 1 Luminous · 결과: [r:h1.22] gather:Wood×3 → 완료', 'a request reads: the words, the reading, the plan, the results');
  has(a, 'Luminous에게 건넴: [r:h1.30] give:WoodHelm', 'an old give without a recipient is linked through the answer that set it');
  has(a, 'Luminous에게 건넴: [r:h2.5] give:CopperBar', 'a give with its recipient recorded');
  has(a, 'Luminous가 기지를 정해 줌', 'the base the host set is a thing done together');
  has(a, 'Luminous를 따라다님', 'following the host is a thing done together');
  has(a, '지역 들어감', 'an area entered with the host is a thing done together');
  has(a, 'Luminous가 한 말: "@Hm 나랑 뭐 했지?" (Hm에게) (실제로 한 말)', "the host's words are what was said");
  has(a, 'hm가 한 말: "같이 버섯 야수 잡았잖아, Luminous!" (내가 한 말, 관찰 아님)', "the character's own say is its words, not an observation");
  has(a, '싸움 묶음 3번', 'fights close together are one episode');
  has(a, '사건 e:12,e:13,e:14', 'the episode names its events for follow');
  ok(a.indexOf('[부탁받은 일') < a.indexOf('[주고받은 것') && a.indexOf('[주고받은 것') < a.indexOf('[함께 한 일') && a.indexOf('[함께 한 일') < a.indexOf('[나눈 말') && a.indexOf('[나눈 말') < a.indexOf('[함께 싸움'), 'sections in order');
  { const gs = a.slice(a.indexOf('[주고받은 것')); ok(gs.indexOf('give:CopperBar') < gs.indexOf('give:WoodHelm'), 'newest first inside a section'); }
  has(M.runQuery(hc, { q: 'follow', id: 'e:13' }).text, '[e:13]', 'an event of an episode is reachable by follow');
  const hi = M.memoryIndex(hc);
  has(hi, 'p:Luminous (호스트) · 부탁받은 일 1·주고받은 것 2·함께 한 일 3·나눈 말 2·함께 싸움 5(묶음 3)', 'the index teammate row counts each relation');
  const g = M.runQuery(hc, { q: 'about', target: 'p:Gemini' }).text;
  has(g, '함께 싸움 1(묶음 1)', 'another teammate: the fights with it');
  has(g, '부탁받은 일 0', 'another teammate is not the host: no requests');
  // 검색 결과 보강 (2026-11-12): a goal attempt shows the instruction and the answer it came from (orderLinker's links)
  const gw = M.runQuery(hc, { q: 'goal', key: 'g:gather:Wood' }).text;
  has(gw, '\n  · 지시 [e:2] ', 'goal: the instruction the attempt came from');
  has(gw, '"@Hm 나무 투구 하나 줘"(Luminous가 실제로 한 말)', 'goal: the instruction in its own words');
  has(gw, '\n  · 판단 [e:3] ', 'goal: the answer that set the attempt');
  hasNot(M.runQuery(hc, { q: 'goal', key: 'g:follow' }).text, '· 지시', 'goal: an attempt with no instruction behind it shows none');
}
// ---------------------------------------------------------------- 7. review fixes (2-독립검수 F2, S1, S3, S5)
console.log('7. host memory review fixes');
{
  const dir = charDir('hr');
  let id = 0;
  const H = (kind, play, o = {}) => ({ id: ++id, sess: 'r1', t: 1, play, world: W, char: 'hr', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
  const evr = [
    H('chat', 5, { src: 'host', ents: ['player:Mira'], d: { from: 'Mira', role: 'host', to: ['Hr'], text: '@Hr 투구 줘' } }),
    H('order', 6, { src: 'llm', ents: ['player:Mira'], d: { text: '@Hr 투구 줘', was: '받음', now: '따름', why: '투구를 건넴', report: 1, host: 'Mira' } }),
    // gives written as the LLM named the recipient: "host", a different case
    H('goal_end', 20, { run: 'r1.10', d: { run: 'r1.10', key: 'give:WoodHelm', item: 'WoodHelm', count: 1, outcome: 'completed', source: 'llm', source_raw: 'llm:hr#1', to: 'host', play0: 10, play1: 20 } }),
    H('goal_end', 30, { run: 'r1.21', d: { run: 'r1.21', key: 'give:Wood', item: 'Wood', count: 1, outcome: 'completed', source: 'llm', source_raw: 'llm:hr#2', to: 'mira', play0: 21, play1: 30 } }),
    // a /ai goal: the host's goal run and the order line the program wrote for it
    H('goal_end', 100, { run: 'r1.40', d: { run: 'r1.40', key: 'gather:Wood', item: 'Wood', count: 1, outcome: 'completed', got: 1, source: 'host', source_raw: 'host', play0: 60, play1: 100 } }),
    H('order', 100, { src: 'llm', d: { text: '/ai goal 나무(Wood) 1개 모으기', was: '따름', now: '끝남', why: 'goal done', report: 3, host: 'Mira' } }),
    ...[200, 230].map((p) => H('fight', p, { ents: ['enemy:Caveling', 'player:Mira'], d: { secs: 3, enemies: { Caveling: 1 }, with: ['Mira(호스트)'], downs: 0 } })),
  ];
  fs.writeFileSync(path.join(dir, 'events.jsonl'), evr.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 300 }));
  fs.writeFileSync(path.join(dir, 'known.json'), '{}');
  const rc = M.context({ root: ROOT, world: W, member: 'hr', game, tile: [0, 0] });
  const a = M.runQuery(rc, { q: 'about', target: 'Mira' }).text;
  console.log(a.split('\n').map((l) => '    | ' + l).join('\n'));
  has(a, '주고받은 것 2', 'F2: gives to "host" and to "mira" are gives to the host Mira');
  hasNot(M.runQuery(rc, { q: 'about', target: 'p:host' }).text, '주고받은 것 1', 'F2: no separate person "host"');
  has(a, 'Mira가 명령으로 건 목표 "나무(Wood) 1개 모으기"', 'S1: a /ai goal line is a command, not words said');
  hasNot(a, '"/ai goal', 'S1: the command text is not quoted as said');
  hasNot(a, '해석: "goal done"', "S1: the program's state note is not the character's reading");
  ok(!a.includes('직접 건 목표'), 'S1: the /ai goal run is shown once, on its instruction line');
  has(a, '[r:r1.40] gather:Wood×1 → 완료', 'S1: the instruction line has its result');
  has(a, '[함께 싸움 2(묶음 1)]', 'S3: the fight section title counts fights and episodes like the head line');
  hasNot(a, '[e:7~', 'S3: the episode head is not an id');
  has(a, '나눈 말 0', 'S5: the host words that were an instruction are shown once (under requests)');
}
// ---------------------------------------------------------------- 8. re-review (2-독립검수 재검수 R1, R2, R4)
console.log('8. host memory re-review fixes');
{
  const dir = charDir('rr');
  let id = 0;
  const H = (kind, play, o = {}) => ({ id: ++id, sess: o.sess || 's', t: 1, play, world: W, char: 'rr', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
  const run = (rid, key, item, count, outcome, play0, play1, sess = 's') => H('goal_end', play1, { sess, run: rid, d: { run: rid, key, item, count, outcome, got: outcome === 'completed' ? count : 1, source: 'host', source_raw: 'host', play0, play1 } });
  const long = '@Rr ' + '긴 부탁 '.repeat(40);
  const evq = [
    H('fight', 1, { ents: ['player:Mira'], d: { secs: 1, enemies: {}, with: ['Mira(호스트)'] } }),
    // R1, the reviewer's case: wood, then copper set while the wood still ran (orders written 받음→따름)
    H('order', 10, { src: 'llm', d: { text: '/ai goal 나무(Wood) 3개 모으기', was: '받음', now: '따름', why: '', host: 'Mira' } }),
    run('s.2', 'gather:Wood', 'Wood', 3, 'replaced', 10, 50),
    H('order', 50, { src: 'llm', d: { text: '/ai goal 나무(Wood) 3개 모으기', was: '따름', now: '멈춤', why: 'host /ai goal', host: 'Mira' } }),
    H('order', 50, { src: 'llm', d: { text: '/ai goal 구리 광석(CopperOre) 2개 모으기', was: '받음', now: '따름', why: '', host: 'Mira' } }),
    run('s.5', 'gather:CopperOre', 'CopperOre', 2, 'completed', 50, 90),
    H('order', 90, { src: 'llm', d: { text: '/ai goal 구리 광석(CopperOre) 2개 모으기', was: '따름', now: '끝남', why: 'goal done', host: 'Mira' } }),
    // R1, orders made as 따름 (no 따름 event): their runs end when their state changes; same item, back to back
    run('t.2', 'gather:Wood', 'Wood', 2, 'replaced', 0, 30, 't'),
    H('order', 30, { sess: 't', src: 'llm', d: { text: '/ai goal 나무(Wood) 2개 모으기', was: '따름', now: '멈춤', why: 'host /ai goal', host: 'Mira' } }),
    run('t.4', 'gather:Wood', 'Wood', 5, 'completed', 30, 70, 't'),
    H('order', 70, { sess: 't', src: 'llm', d: { text: '/ai goal 나무(Wood) 5개 모으기', was: '따름', now: '끝남', why: 'goal done', host: 'Mira' } }),
    // R2: a key that differs from the host's only in case
    H('goal_end', 120, { run: 's.9', ents: ['item:Wood', 'player:mira'], d: { run: 's.9', key: 'give:Wood', item: 'Wood', count: 1, outcome: 'completed', source: 'llm', source_raw: 'llm:rr#3', to: 'mira', play0: 110, play1: 120 } }),
    // R4: a long instruction whose old order record was cut at 160 characters
    H('chat', 130, { src: 'host', ents: ['player:Mira'], d: { from: 'Mira', role: 'host', to: ['Rr'], text: long } }),
    H('order', 131, { src: 'llm', d: { text: long.slice(0, 160), was: '받음', now: '따름', why: '길게 부탁함', report: 4, host: 'Mira' } }),
  ];
  fs.writeFileSync(path.join(dir, 'events.jsonl'), evq.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 200 }));
  fs.writeFileSync(path.join(dir, 'known.json'), '{}');
  const qc = M.context({ root: ROOT, world: W, member: 'rr', game, tile: [0, 0] });
  const a = M.runQuery(qc, { q: 'about', target: 'Mira' }).text;
  const line = (s) => a.split('\n').find((l) => l.includes(s)) || '';
  const wood3 = line('"나무(Wood) 3개 모으기"'), cu2 = line('"구리 광석(CopperOre) 2개 모으기"'), wood2 = line('"나무(Wood) 2개 모으기"'), wood5 = line('"나무(Wood) 5개 모으기"');
  ok(wood3.includes('[r:s.2]') && !wood3.includes('[r:s.5]'), 'R1: the replaced wood goal has only its own run', wood3);
  ok(cu2.includes('[r:s.5]') && !cu2.includes('[r:s.2]'), 'R1: the copper goal set over it has only its own run', cu2);
  ok(wood2.includes('[r:t.2]') && !wood2.includes('[r:t.4]') && wood5.includes('[r:t.4]') && !wood5.includes('[r:t.2]'), 'R1: orders made as 따름: each has the run that ended at its change', `${wood2}\n${wood5}`);
  ok((a.match(/^p:Mira /gm) || []).length === 1 && !a.includes('p:mira'), 'R2: one block for the host whatever the case');
  has(M.runQuery(qc, { q: 'about', target: 'p:mira' }).text, 'p:Mira Mira(호스트)', 'R2: a lower-case key is the host');
  has(a, '주고받은 것 1', 'R2: the give under the lower-case key is the host\'s');
  has(a, '나눈 말 0', 'R4: a long instruction is not shown again under talk');
}
// ---------------------------------------------------------------- talk with a place and "about" keys (2026-11-11 기억 연결)
console.log('talk events: the recorded place and the about keys of the answer');
{
  const dir = charDir('ab');
  const P = { ents: ['player:Luminous', 'cell:6,-3', 'area:Larva'] };   // tile 100,-40 is in cell 6,-3
  const evs = [
    E('session_start', 0),
    E('fight', 50, { ents: ['enemy:Caveling', 'cell:0,0', 'area:Slime'], d: { secs: 5, enemies: { Caveling: 1 }, with: [], downs: 0, boss: '', c: C() } }),
    // as the mod writes them from now on: cell / area in ents, the exact tile in d
    E('chat', 100, { ...P, src: 'host', d: { from: 'Luminous', role: 'host', to: ['Claude'], all: false, text: '@Claude 풀세트 맞춰 보자', tile: [100, -40] } }),
    E('chat', 110, { ...P, src: 'llm', d: { from: 'Claude', role: 'me', host: 'Luminous', text: '좋아, 광석부터 캘게', trigger: 'host_said', tile: [100, -40], about: ['n:CopperOre', 'area:Slime'] } }),
    E('order', 110, { ...P, src: 'llm', d: { text: '@Claude 풀세트 맞춰 보자', was: '받음', now: '따름', why: '갑옷 재료부터', report: 1, trigger: 'host_said', host: 'Luminous', tile: [100, -40], about: ['n:CopperOre', 'area:Slime'] } }),
    E('plan_result', 110, { ents: ['cell:6,-3', 'area:Larva'], src: 'llm', d: { result: 'accepted', report: 1, trigger: 'host_said', decision: 'set', goal: 'gather CopperOre 20', why: '갑옷 재료부터', say: '좋아, 광석부터 캘게', reason: '', secs: 4, tile: [100, -40], about: ['n:CopperOre', 'area:지하', 'p:Luminous', 'tile:1,2', 7, 'o:3050'] } }),
    // older talk: no place, no about
    E('chat', 200, { ents: ['player:Luminous'], src: 'host', d: { from: 'Luminous', role: 'host', to: ['Claude'], all: false, text: '@Claude 잘 돼 가?' } }),
    E('plan_result', 210, { src: 'llm', d: { result: 'accepted', report: 2, trigger: 'host_said', decision: 'keep', goal: '', why: '그대로 캔다', say: '응', reason: '', secs: 3 } }),
    // a say on a periodic look that only marks the host as its subject (not said to the host): about, never 나눈 말
    E('chat', 220, { ents: ['cell:6,-3', 'area:Larva'], src: 'llm', d: { from: 'Claude', role: 'me', host: '', text: '선물로 줄 것을 좀 더 모아 두자', trigger: 'periodic', tile: [100, -40], about: ['p:luminous'] } }),
    // older talk inside a goal run, without a place; the run's end has one (near must not lend it to them)
    E('goal_start', 230, { run: 's1.90', ents: ['item:Wood', 'cell:20,20', 'area:Slime'], src: 'llm', d: { key: 'gather:Wood', count: 2, source: 'llm:ab#3', c: C({ cell: '20,20' }) } }),
    E('order', 240, { run: 's1.90', ents: ['player:Luminous'], src: 'llm', d: { text: '@Claude 나무 좀 더', was: '받음', now: '따름', why: '나무를 더 모음', report: 3, trigger: 'host_said', host: 'Luminous' } }),
    E('chat', 241, { run: 's1.90', ents: ['player:Luminous'], src: 'llm', d: { from: 'Claude', role: 'me', host: 'Luminous', text: '나무 더 가져올게', trigger: 'host_said' } }),
    E('plan_result', 242, { run: 's1.90', src: 'llm', d: { result: 'accepted', report: 3, trigger: 'host_said', decision: 'set', goal: 'gather Wood 2', why: '나무를 더 모음', say: '나무 더 가져올게', reason: '', secs: 3 } }),
    E('goal_end', 260, { run: 's1.90', ents: ['item:Wood', 'cell:20,20', 'area:Slime'], d: { run: 's1.90', key: 'gather:Wood', item: 'Wood', count: 2, outcome: 'completed', cls: '', cause: '', got: 2, secs: 30, downs: 0, down_by: [], area: 'Slime', source: 'llm:ab#3', sess: 's1', play0: 230, play1: 260, c0: C({ cell: '20,20' }), c1: C({ cell: '20,20' }) } }),
  ];
  fs.writeFileSync(path.join(dir, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 300 }));
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: [3050], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const qc = M.context({ root: ROOT, world: W, member: 'ab', game, tile: [100, -40] });
  const by = (kind, play) => qc.idx.ev.find((r) => r.kind === kind && r.play === play);
  const cu = game.byName.get('CopperOre');
  const said = by('chat', 110), ord = by('order', 110), plan = by('plan_result', 110);
  ok(!!cu && said.about.includes(cu) && ord.about.includes(cu) && plan.about.includes(cu), `d.about n:CopperOre is the key of the object (${cu}) on the say, the order and the plan_result`);
  ok(said.about.includes('area:Slime') && plan.about.includes('area:Slime'), 'd.about area: is an about key (a Korean biome name becomes the one of the game)', JSON.stringify(plan.about));
  ok(plan.about.includes('p:Luminous') && plan.about.includes('o:3050') && !plan.about.some((k) => k.startsWith('tile:') || k === '7'), 'd.about p: / o: are about keys; other shapes are left out', JSON.stringify(plan.about));
  ok(!plan.keys.includes('p:Luminous') && !plan.keys.includes(cu) && !said.keys.some((k) => k.startsWith('area:')), 'about keys stay apart from the keys of the event (r.keys: what the ents gave, without the area of talk)', JSON.stringify([plan.keys, said.keys]));
  ok(said.area === 'Larva' && ord.area === 'Larva' && plan.area === 'Larva' && String(plan.cell) === '6,-3' && String(plan.tile) === '100,-40', 'd.about never changes where the event happened (area Larva, cell 6,-3, tile 100,-40)', JSON.stringify([said.area, ord.area, plan.area, plan.cell, plan.tile]));
  ok(!by('chat', 100).keys.some((k) => k.startsWith('o:')) && String(by('chat', 100).tile) === '100,-40', 'the line the host said has the place and no about keys');
  const ab = M.runQuery(qc, { q: 'about', target: cu }).text;
  has(ab, '좋아, 광석부터 캘게', 'about <CopperOre> shows the say the answer marked');
  has(ab, '풀세트 맞춰 보자', 'about <CopperOre> shows the host instruction the answer took (its words never name copper)');
  has(ab, '판단 accepted: set gather CopperOre 20', 'about <CopperOre> shows the plan answer');
  const nr = M.runQuery(qc, { q: 'near', place: 'tile:100,-40', radius: 3 });
  has(nr.text, 'chat 3', 'near the exact tile: the three lines of talk recorded there');
  has(nr.text, 'order 1', 'near the exact tile: the order recorded there');
  hasNot(nr.text, '장소 추정', 'near: recorded places are not marked as guessed');
  hasNot(nr.text, '잘 돼 가?', 'near: talk without a recorded place stays out');
  hasNot(nr.text, '그대로 캔다', 'near: a plan answer without a recorded place stays out');
  const far = M.runQuery(qc, { q: 'near', place: 'tile:0,0', radius: 16 }).text;
  ok(!far.includes('풀세트') && !far.includes('chat') && far.includes('fight 1'), 'near another place: the talk is not there, the fight is', far.slice(0, 300));
  const la = M.runQuery(qc, { q: 'near', place: 'area:Larva' }).text;
  has(la, 'chat 3', 'near area:Larva (where it was said) has the talk');
  ok(!M.runQuery(qc, { q: 'near', place: 'area:Slime' }).text.includes('chat'), 'near area:Slime (what it was about) does not');
  // older talk in a goal run, without a place: never placed by the other events of its run
  const wood = M.runQuery(qc, { q: 'near', place: 'tile:328,328', radius: 16 }).text;
  has(wood, 'goal_end 1', 'near the end of the wood run: the run is there');
  ok(!wood.includes('order') && !wood.includes('chat') && !wood.includes('나무 좀 더') && !wood.includes('나무 더 가져올게') && !wood.includes('장소 추정'), 'near: an order and a say of that run without a recorded place stay out (no place lent by the run)', wood.slice(0, 400));
  // where it was said is not a search key: about area / find give what they gave before, plus what an answer marked
  const aLarva = M.runQuery(qc, { q: 'about', target: 'area:Larva' }).text;
  ok(!aLarva.includes('풀세트') && !aLarva.includes('광석부터') && !aLarva.includes('선물') && !aLarva.includes('판단 accepted'), 'about area:Larva: talk said there is not listed (the area of talk is its place only)', aLarva.slice(0, 400));
  const aSlime = M.runQuery(qc, { q: 'about', target: 'area:Slime' }).text;
  has(aSlime, '좋아, 광석부터 캘게', 'about area:Slime: the say an answer marked as about it');
  has(aSlime, '판단 accepted: set gather CopperOre 20', 'about area:Slime: the plan answer marked as about it');
  hasNot(aSlime, '선물로 줄 것', 'about area:Slime: talk not marked as about it stays out');
  const fLarva = M.runQuery(qc, { q: 'find', text: '애벌레' }).text;
  ok(!fLarva.includes('풀세트') && !fLarva.includes('광석부터') && !fLarva.includes('선물'), 'find <the biome it was said in>: the talk is not hit by its place', fLarva.slice(0, 400));
  has(M.runQuery(qc, { q: 'find', text: '지하' }).text, '좋아, 광석부터 캘게', 'find <the biome an answer marked>: the marked say is hit');
  // about p:<name>: marked records in their own block; 나눈 말 counts real talk only
  const rel = M.playerRelations(qc, 'Luminous');
  ok(rel.talk.length === 3 && !rel.talk.some((t) => t.r.play === 220), '나눈 말: the say to the host, the host line and the later say (3) — not the say that only marks the host', JSON.stringify(rel.talk.map((t) => t.r.play)));
  ok(rel.marked.length === 2 && rel.marked.some((t) => t.r.kind === 'plan_result' && t.r.play === 110) && rel.marked.some((t) => t.r.kind === 'chat' && t.r.play === 220), 'about p: marks the plan answer and the periodic say, whatever their kind', JSON.stringify(rel.marked.map((t) => [t.r.kind, t.r.play])));
  const ap = M.runQuery(qc, { q: 'about', target: 'p:Luminous' }).text;
  has(ap, '나눈 말 3 ·', 'about p:Luminous: the summary still counts 3 lines of talk');
  has(ap, '이 사람을 다룬 기록 2', 'about p:Luminous: the summary names the 2 marked records');
  has(ap, '[이 사람을 다룬 기록 2]', 'about p:Luminous: the marked records are one block');
  ok(ap.indexOf('선물로 줄 것') > ap.indexOf('[이 사람을 다룬 기록 2]') && ap.indexOf('판단 accepted: set gather CopperOre 20') > ap.indexOf('[이 사람을 다룬 기록 2]'), 'about p:Luminous: both marked records are under that block', ap.slice(-500));
  has(M.memoryIndex(qc), '나눈 말 3', 'the index counts 3 lines of talk with the host (about adds none)');
  has(M.runQuery(qc, { q: 'follow', id: `e:${plan.id}` }).text, `다룬 것: ${cu}`, 'follow e:<id> names what the answer marked');
}
// ---------------------------------------------------------------- a target written as n:<name> (the form of the about keys)
// 2026-11-11 실기: the upper LLM wrote about as n:CopperOre / n:TinOre, and {"q":"about","target":"n:CopperOre"} said
// "기록 없음" while CopperOre / 구리 광석 / o:1500 found the records (the index keeps a game object under its o: key).
if (game) {
  console.log('n: targets');
  const dn = charDir('nq');
  let id = 0;
  const H = (kind, play, o = {}) => ({ id: ++id, sess: 'n1', t: 1, play, world: W, char: 'nq', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
  fs.writeFileSync(path.join(dn, 'events.jsonl'), [
    H('goal_start', 10, { run: 'n1.1', ents: ['item:CopperOre', 'cell:0,0', 'area:Slime'], src: 'llm', d: { key: 'gather:CopperOre', count: 5, source: 'llm:nq#1' } }),
    H('goal_end', 60, { run: 'n1.1', ents: ['item:CopperOre', 'cell:0,0', 'area:Slime'], d: { run: 'n1.1', key: 'gather:CopperOre', item: 'CopperOre', count: 5, outcome: 'completed', got: 5, secs: 50, source: 'llm', source_raw: 'llm:nq#1', play0: 10, play1: 60 } }),
    H('chat', 80, { ents: ['player:Luminous', 'cell:0,0', 'area:Slime'], src: 'llm', d: { from: 'nq', role: 'me', host: 'Luminous', text: '@Luminous 주석도 곧 캐 올게!', trigger: 'host_said', tile: [3, 4], about: ['n:TinOre'] } }),
    H('item_first', 90, { ents: ['item:HomemadeThing'], d: { item: 'HomemadeThing', count: 1 } }),
  ].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dn, 'known.json'), JSON.stringify({ version: 1, seenId: [1500, 1505], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const nc = M.context({ root: ROOT, world: W, member: 'nq', game, tile: [0, 0] });
  const tx = (q) => M.runQuery(nc, q).text;
  const byKey = tx({ q: 'about', target: 'o:1500' });
  has(byKey, 'gather:CopperOre', 'about o:1500 finds the copper goal (the reference)');
  ok(JSON.stringify(M.resolveTarget(nc, 'n:CopperOre').keys) === '["o:1500"]', 'n:<game name> resolves to the object\'s o: key', JSON.stringify(M.resolveTarget(nc, 'n:CopperOre')));
  ok(tx({ q: 'about', target: 'n:CopperOre' }) === byKey && tx({ q: 'about', target: 'CopperOre' }) === byKey, 'about n:CopperOre = about CopperOre = about o:1500');
  ok(tx({ q: 'about', target: 'n:구리 광석' }) === byKey && tx({ q: 'about', target: 'n:copperore' }) === byKey && tx({ q: 'about', target: 'n: CopperOre' }) === byKey, 'about n:<Korean name> / another case / a blank after n: give the same');
  const tin = tx({ q: 'about', target: 'n:TinOre' });
  has(tin, '주석도 곧 캐 올게', 'about n:TinOre finds the say an answer marked with about n:TinOre');
  ok(tin === tx({ q: 'about', target: 'o:1505' }), 'about n:TinOre = about o:1505');
  ok(tx({ q: 'follow', id: 'n:CopperOre' }) === tx({ q: 'follow', id: 'o:1500' }).replace('"id":"o:1500"', '"id":"n:CopperOre"'), 'follow n:CopperOre = follow o:1500');
  ok(tx({ q: 'game', op: 'how', target: 'n:CopperOre' }) === tx({ q: 'game', op: 'how', target: 'CopperOre' }), 'game how n:CopperOre = game how CopperOre');
  ok(tx({ q: 'game', op: 'uses', target: 'n:CopperOre, n:TinOre' }) === tx({ q: 'game', op: 'uses', target: 'CopperOre, TinOre' }), 'game uses with several n: targets = the bare names');
  ok(tx({ q: 'goal', key: 'g:gather:n:CopperOre' }) === tx({ q: 'goal', key: 'g:gather:CopperOre' }), 'goal g:gather:n:CopperOre = goal g:gather:CopperOre');
  // a name that is not in the game data stays its own n: key, as before
  ok(JSON.stringify(M.resolveTarget(nc, 'n:HomemadeThing').keys) === '["n:HomemadeThing"]', 'an n: name kept in memory (not a game object) stays that key');
  has(tx({ q: 'about', target: 'n:HomemadeThing' }), '처음 손에 넣음', 'about n:HomemadeThing finds its record');
  ok(JSON.stringify(M.resolveTarget(nc, 'n:NoSuchThing').keys) === '["n:NoSuchThing"]', 'an n: name that is nowhere stays that key');
  has(tx({ q: 'about', target: 'n:NoSuchThing' }), '기록 없음', 'about n:NoSuchThing: no record, as before');
  // the view is not widened: an object this character has not seen is not found through n:
  ok(JSON.stringify(M.resolveTarget(nc, 'n:OctarineOre').keys) === '["n:OctarineOre"]', 'n:<a never-seen game object> does not become its o: key');
  const oct = tx({ q: 'about', target: 'n:OctarineOre' });
  ok(!oct.includes('팔색석') && !oct.includes('o:1522') && !oct.includes('체력'), 'about n:<never-seen object>: no key, no Korean name, no game data', oct.slice(0, 200));
  const octG = tx({ q: 'game', op: 'how', target: 'n:OctarineOre' });
  ok(!octG.includes('팔색석') && !octG.includes('o:1522'), 'game how n:<never-seen object> shows nothing of it', octG.slice(0, 200));
}
// ---------------------------------------------------------------- 쓰러진 원인 (2026-11-11): a down with its causes (d.by)
// Live play 2026-11-11: an exploding 테르밋 벽 (WallNaturalExplosiveBlock o:362) was written "적 근처" for red slimes 10
// tiles away. A down with d.by counts for the enemies among its causes only; an older down reads as before.
console.log('down causes (d.by)');
{
  const dd = charDir('dc'); let id = 0;
  const H = (kind, play, o = {}) => ({ id: ++id, sess: 'd1', t: 1, play, world: W, char: 'dc', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
  const blast = { by: [{ kind: 'explosion', name: 'WallNaturalExplosiveBlock', dmg: 128, n: 1, src: 'mined' }], tile: [6, 48] };
  const lines = [
    H('fight', 50, { ents: ['enemy:AggressiveSlimeBlob', 'cell:0,3', 'area:Slime'], d: { secs: 5, enemies: { AggressiveSlimeBlob: 1 }, with: [], downs: 0, boss: '', c: C({ cell: '0,3' }) } }),
    // an old down (no d.by): the nearest enemy seen is "가장 가까움", as before
    H('down', 100, { ents: ['enemy:MushroomEnemy', 'enemy:AggressiveSlimeBlob', 'cell:3,3', 'area:Slime'], d: { cause: '2026-11-10 10:00:00 (50.5,50.1) 적 근처(마지막으로 본 적: MushroomEnemy 1.0 hp105)', enemies: ['MushroomEnemy', 'AggressiveSlimeBlob'], c: C({ cell: '3,3' }) } }),
    // live down 3: the wall blew; the slimes and the shrooman were only in view
    H('down', 200, { ents: ['enemy:AggressiveSlimeBlob', 'enemy:MushroomEnemy', 'item:WallNaturalExplosiveBlock', 'cell:0,3', 'area:Slime'],
      d: { cause: '2026-11-11 23:24:04 (5.8,48.0) 폭발: 방금 내가 캔 폭발성 벽 WallNaturalExplosiveBlock 0.8칸 — 한 번에 피해 128(체력 128 → 0) / 쓰러질 때 보이던 적(원인이라는 뜻 아님): AggressiveSlimeBlob 10.2 hp150', enemies: ['AggressiveSlimeBlob', 'MushroomEnemy'], ...blast, c: C({ cell: '0,3' }) } }),
    // an enemy that did it, with a condition's ticks before; another enemy only in view
    H('down', 300, { ents: ['enemy:Caveling', 'enemy:CavelingBrute', 'cell:5,5', 'area:Slime'],
      d: { cause: '2026-11-11 23:30:00 (85.0,85.0) 적 CavelingBrute의 공격(나를 노림, 1.2칸) — 마지막 피해 40(체력 40 → 0)', enemies: ['Caveling', 'CavelingBrute'],
        by: [{ kind: 'enemy', name: 'CavelingBrute', dmg: 80, n: 2, src: 'targets_me' }, { kind: 'dot', name: 'Poisoned', dmg: 6, n: 2, src: 'condition' }], tile: [85, 85], c: C({ cell: '5,5' }) } }),
    // nothing explained it: one unknown cause, the Goat only in view
    H('down', 400, { ents: ['enemy:Goat', 'cell:7,7', 'area:Slime'], d: { cause: '2026-11-11 23:40:00 (115.0,115.0) 원인 모름(…) — 한 번에 피해 30(체력 30 → 0)', enemies: ['Goat'], by: [{ kind: 'unknown', name: '원인 모름', dmg: 30, n: 1, src: 'none' }], tile: [115, 115], c: C({ cell: '7,7' }) } }),
  ];
  fs.writeFileSync(path.join(dd, 'events.jsonl'), lines.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dd, 'exp_state.json'), JSON.stringify({ v: 1, next: id + 1, play: 500 }));
  fs.writeFileSync(path.join(dd, 'known.json'), JSON.stringify({ version: 1, seenId: [362, 3008, 3009, 3055, 3050, 1302], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const dc = M.context({ root: ROOT, world: W, member: 'dc', game, tile: [6, 48] });
  const tx = (q) => M.runQuery(dc, q).text;
  const line = (text, eid) => text.split('\n').find((l) => l.startsWith(`[e:${eid}]`)) || '';
  const near = tx({ q: 'near', place: 'here', radius: 200 });
  // the lines
  has(line(near, 3), '쓰러짐(원인: 폭발 테르밋 벽(WallNaturalExplosiveBlock) o:362 피해 128; 그때 보이던 적 빨강 슬라임(AggressiveSlimeBlob)·버섯인간(MushroomEnemy))', 'a down with d.by says its cause; the enemies in view come after as "보이던 적"');
  hasNot(line(near, 3), '가장 가까움', 'that line names no "가장 가까움" enemy');
  has(line(near, 3), '타일 6,48 Slime', 'its place is d.tile');
  has(line(near, 2), '쓰러짐(가장 가까움: 버섯인간(MushroomEnemy) o:3009, 근처 빨강 슬라임(AggressiveSlimeBlob))', 'an old down (no d.by) reads as before');
  has(line(near, 4), '쓰러짐(원인: 동굴인 야수(CavelingBrute) o:3055 피해 80(2번), 지속 피해 상태 Poisoned 피해 6(2번); 그때 보이던 적 동굴인(Caveling)·동굴인 야수(CavelingBrute))', 'an enemy cause with its sum, then the condition');
  has(line(near, 5), '쓰러짐(원인: 모름 피해 30; 그때 보이던 적 뱀벅(Goat))', 'an unexplained down says "모름"; the Goat is only in view');
  // the index: a down with d.by counts for the enemies among its causes only
  const it = M.memoryIndex(dc);
  const row = (k) => it.split('\n').find((l) => l.startsWith(` ${k} `)) || '';
  has(row('o:3008'), '싸움 1·쓰러질 때 근처 1(가장 가까움 0)', 'red slime: only the old down counts (not the blast it stood 10 tiles from)');
  has(row('o:3009'), '쓰러질 때 근처 1(가장 가까움 1)', 'shrooman: the old down only');
  has(row('o:3055'), '쓰러질 때 근처 1(가장 가까움 1)', 'caveling brute: the down it caused, as the first cause');
  ok(row('o:3050') === '' && row('o:1302') === '', 'the caveling and the goat that were only in view get no enemy row', `${row('o:3050')} | ${row('o:1302')}`);
  has(it, 'tile:6,48 · 쓰러짐 1(원인 폭발 테르밋 벽(WallNaturalExplosiveBlock) o:362 피해 128)', 'the place row says the cause of its latest down');
  has(it, 'tile:50,50 · 쓰러짐 1(가장 가까움 버섯인간(MushroomEnemy))', 'an old down\'s place row reads as before');
  // about: the down is listed with the enemy seen, counted only where the enemy is a cause
  const slime = tx({ q: 'about', target: 'o:3008' });
  has(slime, '쓰러질 때 근처 1, 가장 가까운 적 0', 'about red slime: 1 down near (the old one)');
  has(slime, '[e:3]', 'about red slime still lists the blast down (it was in view)');
  const brute = tx({ q: 'about', target: 'o:3055' });
  has(brute, '쓰러질 때 근처 1, 가장 가까운 적 1', 'about caveling brute: the down it caused');
  const cav = tx({ q: 'about', target: 'o:3050' });
  has(cav, '쓰러질 때 근처 0, 가장 가까운 적 0', 'about caveling (only in view at that down): 0');
  const wall = tx({ q: 'about', target: 'WallNaturalExplosiveBlock' });
  has(wall, '쓰러질 때 근처 0, 가장 가까운 적 0 · 이것의 폭발로 쓰러짐 1', 'about the explosive wall: the down its explosion caused (found through the item: ent)');
  has(wall, '[e:3]', 'about the explosive wall lists that down');
  ok(tx({ q: 'find', text: '폭발' }).includes('[e:3]'), 'find 폭발 finds the down by its cause sentence');

  // 검수 1 (2026-11-12): d.near — nothing explained the down, one enemy kind stood within reach; a damaged d.by
  const dv = charDir('dv'); let vid = 0;
  const V = (kind, play, o = {}) => ({ id: ++vid, sess: 'v1', t: 1, play, world: W, char: 'dv', kind, run: null, ents: o.ents || [], src: 'game', d: o.d || {} });
  const unk = [{ kind: 'unknown', name: '원인 모름', dmg: 40, n: 1, src: 'none' }];
  fs.writeFileSync(path.join(dv, 'events.jsonl'), [
    // 1: near = the caveling brute (the goat is only in view)
    V('down', 100, { ents: ['enemy:CavelingBrute', 'enemy:Goat', 'cell:1,1', 'area:Slime'], d: { cause: '2026-11-12 00:10:00 (20.0,20.0) 원인 모름(…) / 가까이 있던 적(때렸는지는 모름): CavelingBrute 1.2칸', enemies: ['CavelingBrute', 'Goat'], by: unk, near: 'CavelingBrute', tile: [20, 20], c: C({ cell: '1,1' }) } }),
    // 2: a near next to a known cause is not read (the mod writes none)
    V('down', 200, { ents: ['enemy:Caveling', 'item:WallNaturalExplosiveBlock', 'cell:3,3', 'area:Slime'], d: { cause: '2026-11-12 00:20:00 (50.0,50.0) 폭발', enemies: ['Caveling'], by: [{ kind: 'explosion', name: 'WallNaturalExplosiveBlock', dmg: 91, n: 1, src: 'mined' }], near: 'Caveling', tile: [50, 50], c: C({ cell: '3,3' }) } }),
    // 3-6: damaged d.by — empty, a non-object in it, an enemy without a name, not an array: read as an older down
    V('down', 300, { ents: ['enemy:MushroomEnemy', 'cell:5,5', 'area:Slime'], d: { cause: '2026-11-12 00:30:00 (85.0,85.0) x', enemies: ['MushroomEnemy'], by: [], c: C({ cell: '5,5' }) } }),
    V('down', 310, { ents: ['enemy:MushroomEnemy', 'cell:5,5', 'area:Slime'], d: { cause: '2026-11-12 00:31:00 (85.0,85.0) x', enemies: ['MushroomEnemy'], by: [null, 'x'], c: C({ cell: '5,5' }) } }),
    V('down', 320, { ents: ['enemy:MushroomEnemy', 'cell:5,5', 'area:Slime'], d: { cause: '2026-11-12 00:32:00 (85.0,85.0) x', enemies: ['MushroomEnemy'], by: [{ kind: 'enemy', dmg: 5, n: 1 }], c: C({ cell: '5,5' }) } }),
    V('down', 330, { ents: ['enemy:MushroomEnemy', 'cell:5,5', 'area:Slime'], d: { cause: '2026-11-12 00:33:00 (85.0,85.0) x', enemies: ['MushroomEnemy'], by: 'explosion', c: C({ cell: '5,5' }) } }),
    // 7: an explosion without a name is still a cause
    V('down', 400, { ents: ['enemy:Goat', 'cell:7,7', 'area:Slime'], d: { cause: '2026-11-12 00:40:00 (115.0,115.0) y', enemies: ['Goat'], by: [{ kind: 'explosion', dmg: 60, n: 1 }], tile: [115, 115], c: C({ cell: '7,7' }) } }),
  ].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dv, 'exp_state.json'), JSON.stringify({ v: 1, next: vid + 1, play: 500 }));
  fs.writeFileSync(path.join(dv, 'known.json'), JSON.stringify({ version: 1, seenId: [362, 3009, 3055, 3050, 1302], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  let vc = null, vErr = '';
  try { vc = M.context({ root: ROOT, world: W, member: 'dv', game, tile: [20, 20] }); } catch (e) { vErr = String(e.stack || e); }
  ok(vc && vc.idx.ev.length === 7, 'a record with damaged d.by values is indexed without an exception', vErr);
  if (vc) {
    const vx = (q) => { try { return M.runQuery(vc, q).text; } catch (e) { return `EXCEPTION ${e.stack || e}`; } };
    const vnear = vx({ q: 'near', place: 'here', radius: 300 });
    hasNot(vnear, 'EXCEPTION', 'near over those downs raises nothing');
    has(line(vnear, 1), '쓰러짐(원인: 모름 피해 40; 가까이 있던 적(때렸는지는 모름) 동굴인 야수(CavelingBrute) o:3055; 그때 보이던 적 동굴인 야수(CavelingBrute)·뱀벅(Goat))', 'the near enemy is said apart from the cause and from the enemies in view');
    hasNot(line(vnear, 2), '가까이 있던 적', 'a near next to a known cause is not read');
    for (const eid of [3, 4, 5, 6]) has(line(vnear, eid), '쓰러짐(가장 가까움: 버섯인간(MushroomEnemy) o:3009)', `a damaged d.by (e:${eid}) reads as an older down`);
    has(line(vnear, 7), '쓰러짐(원인: 폭발 피해 60; 그때 보이던 적 뱀벅(Goat))', 'an explosion without a name is said as an explosion');
    let vit = ''; try { vit = M.memoryIndex(vc); } catch (e) { vit = `EXCEPTION ${e.stack || e}`; }
    hasNot(vit, 'EXCEPTION', 'the index over those downs raises nothing');
    const vrow = (k) => vit.split('\n').find((l) => l.startsWith(` ${k} `)) || '';
    has(vrow('o:3055'), '쓰러질 때 근처 1(가장 가까움 0)', 'the near enemy: the down is counted for it as near, never as nearest');
    has(vrow('o:3009'), '쓰러질 때 근처 4(가장 가까움 4)', 'the four downs with a damaged d.by count as older downs do');
    ok(vrow('o:1302') === '' && vrow('o:3050') === '', 'the goat and the caveling only in view get no row', `${vrow('o:1302')} | ${vrow('o:3050')}`);
    has(vx({ q: 'about', target: 'o:3055' }), '쓰러질 때 근처 1, 가장 가까운 적 0', 'about the near enemy: 1 down near');
    has(vx({ q: 'about', target: 'o:1302' }), '쓰러질 때 근처 0, 가장 가까운 적 0', 'about the goat (only in view): 0');
    has(vx({ q: 'about', target: 'o:3050' }), '쓰러질 때 근처 0, 가장 가까운 적 0', 'about the caveling (a near that was not read): 0');
  }
}
// ---------------------------------------------------------------- 검색 결과 보강 (2026-11-12): many attempts of one goal
console.log('검색 결과 보강: many attempts');
{
  const dg = charDir('ga');
  let gid = 0;
  const G = (kind, play, o = {}) => ({ id: ++gid, sess: 'g1', t: 1, play, world: W, char: 'ga', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
  const evg = [];
  for (let i = 0; i < 6; i++) {
    const run = `g1.${i}`, p0 = 100 + i * 100;
    evg.push(G('goal_start', p0, { run, d: { key: 'gather:CopperOre', count: 5, source: 'llm', c: C() } }));
    // the second attempt (i = 1) falls five times; one of the old middle ones (i = 2) once
    const nd = i === 1 ? 5 : i === 2 ? 1 : 0;
    for (let k = 0; k < nd; k++) evg.push(G('down', p0 + 10 + k, { run, ents: ['enemy:Caveling', 'cell:0,0', 'area:Slime'], d: { cause: 'x', enemies: ['Caveling'], c: C() } }));
    evg.push(G('goal_end', p0 + 50, { run, d: { run, key: 'gather:CopperOre', item: 'CopperOre', count: 5, outcome: 'completed', got: 5, secs: 50, downs: nd, source: 'llm', play0: p0, play1: p0 + 50 } }));
  }
  fs.writeFileSync(path.join(dg, 'events.jsonl'), evg.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dg, 'exp_state.json'), JSON.stringify({ play: 1000 }));
  fs.writeFileSync(path.join(dg, 'known.json'), '{}');
  const gc = M.context({ root: ROOT, world: W, member: 'ga', game, tile: [0, 0] });
  const gt = M.runQuery(gc, { q: 'goal', key: 'g:gather:CopperOre' }).text;
  console.log(gt.split('\n').map((l) => '    | ' + l).join('\n'));
  const startOf = (i) => evg.find((e) => e.kind === 'goal_start' && e.run === `g1.${i}`).id;
  has(gt, '시도 6(완료 6), 최신 먼저\n', 'goal: the summary');
  // I3 검수 1-5: finished attempts done again are separate pieces of work — no group
  hasNot(gt, '묶음:', 'I3: completed attempts one after another are not one group');
  for (const i of [5, 4, 3, 2, 1, 0]) has(gt, `· 시작 [e:${startOf(i)}] `, `goal: attempt ${i} shows its start`);
  ok(gt.split('\n').filter((l) => l.startsWith('- ')).length === 6, 'goal: still one line per attempt');
  // attempts end at play 150, 250, ..., 650; now 1000
  const g5 = evg.filter((e) => e.kind === 'down' && e.run === 'g1.1');
  const gall = M.runQuery(gc, { q: 'goal', key: 'g:gather:CopperOre', before: 7 }).text;   // play1 <= 580: attempts 0..4
  has(gall, `[e:${g5[0].id}] `, 'goal: a middle attempt (1) writes its downs too');
  const g1only = M.runQuery(gc, { q: 'goal', key: 'g:gather:CopperOre', before: 12 }).text;   // play1 <= 280: attempts 0, 1
  for (const d of g5.slice(0, 3)) has(g1only, `  · [e:${d.id}] `, `goal: down e:${d.id} of the attempt is written out`);
}
// ---------------------------------------------------------------- 검색 결과 보강 검수 1 (R1, S1, S2)
console.log('검색 결과 보강 검수 1: links and the goal going on');
{
  const mk = (member, now, list) => {
    const dir = charDir(member);
    let i = 0;
    const evs = list.map(([kind, play, o = {}]) => ({ id: ++i, sess: 's', t: 1, play, world: W, char: member, kind, run: o.run ?? null, ents: [], src: o.src || 'game', d: o.d || {} }));
    fs.writeFileSync(path.join(dir, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: now }));
    fs.writeFileSync(path.join(dir, 'known.json'), '{}');
    return M.context({ root: ROOT, world: W, member, game, tile: [0, 0] });
  };
  const run = (rid, key, item, p0, p1, raw) => [['goal_start', p0, { run: rid, d: { key, count: 3, source: raw } }],
    ['goal_end', p1, { run: rid, d: { run: rid, key, item, count: 3, start: 0, outcome: 'completed', got: 3, secs: p1 - p0, source: 'llm', source_raw: raw, play0: p0, play1: p1 } }]];
  // R1 (가): two instructions became 따름 in the same report — the attempt gets neither
  const ca = mk('la', 1000, [
    ['order', 100, { src: 'llm', d: { text: '@X 철 캐 와', was: '받음', now: '미룸', why: '체력이 낮아 미룸', report: 3 } }],
    ['order', 200, { src: 'llm', d: { text: '@X 나무 4개 줘', was: '받음', now: '따름', why: '나무 줌', report: 5 } }],
    ['order', 200, { src: 'llm', d: { text: '@X 철 캐 와', was: '미룸', now: '따름', why: '이제 감', report: 5 } }],
    ['plan_result', 200, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'give Wood 3 H', report: 5 } }],
    ...run('s.9', 'give:Wood', 'Wood', 201, 220, 'llm:la#5'),
  ]);
  const ga = M.runQuery(ca, { q: 'goal', key: 'g:give:Wood' }).text;
  hasNot(ga, '· 지시', 'R1 (가): two instructions followed in one report — no instruction line');
  hasNot(ga, '철 캐 와', 'R1 (가): the other instruction is not shown');
  has(ga, '· 판단 [e:4] ', 'R1 (가): the answer that set it is still shown');
  // R1 (나): put off first, followed later — the 따름 event of the report that set it
  const cb = mk('lb', 1000, [
    ['order', 100, { src: 'llm', d: { text: '@X 철 캐 와', was: '받음', now: '미룸', why: '체력이 낮아 나중에', report: 3 } }],
    ['plan_result', 100, { src: 'llm', d: { result: 'accepted', decision: 'hold', goal: '', report: 3 } }],
    ['order', 900, { src: 'llm', d: { text: '@X 철 캐 와', was: '미룸', now: '따름', why: '이제 감', report: 7 } }],
    ['plan_result', 900, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather IronOre 3', report: 7 } }],
    ...run('s.20', 'gather:IronOre', 'IronOre', 901, 950, 'llm:lb#7'),
  ]);
  const gb = M.runQuery(cb, { q: 'goal', key: 'g:gather:IronOre' }).text;
  has(gb, '· 지시 [e:3] ', 'R1 (나): the 따름 event of the report that set the attempt');
  hasNot(gb, '체력이 낮아 나중에', 'R1 (나): not the earlier 미룸 event of the same words');
  has(gb, '· 판단 [e:4] ', 'R1 (나): the answer of that report');
  // S2 M7: the answer is linked by the report number, not by time (a nearer accepted answer of another report)
  const cc = mk('lc', 1000, [
    ['plan_result', 150, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather Wood 3', why: '나무 먼저', report: 5 } }],
    ['plan_result', 199, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather Stone 2', why: '돌도 필요', report: 6 } }],
    ...run('s.30', 'gather:Wood', 'Wood', 201, 260, 'llm:lc#5'),
  ]);
  const gc2 = M.runQuery(cc, { q: 'goal', key: 'g:gather:Wood' }).text;
  has(gc2, '· 판단 [e:1] ', 'M7: the answer of the same report (earlier in time)');
  hasNot(gc2, '돌도 필요', 'M7: not the nearer answer of another report');
  // S1: an older start without an end is not 'going on' past a later attempt that ended
  const cd = mk('ld', 2000, [
    ['goal_start', 100, { run: 's.1', d: { key: 'gather:IronOre', count: 3, source: 'llm' } }],
    ...run('s.3', 'gather:Wood', 'Wood', 200, 300, 'llm:x#1'),
  ]);
  hasNot(M.runQuery(cd, { q: 'when', play: [1400, 1700] }).text, '이 구간 앞에', 'S1: no goal going on after the latest attempt ended');
  // S2 M5: the latest start, not the earliest (an ended attempt and one going on before the window)
  const ce = mk('le', 2000, [...run('s.1', 'gather:IronOre', 'IronOre', 100, 150, 'llm:x#1'), ...run('s.2', 'gather:Wood', 'Wood', 200, 400, 'llm:x#2')]);
  const we = M.runQuery(ce, { q: 'when', play: [300, 350] }).text;
  has(we, '(이 구간 앞에 시작해 이어지던 목표) [e:3] ', 'M5: the attempt going on as the window began (the latest start)');
  hasNot(we, '[e:1]', 'M5: not the earlier attempt that had ended');
  // 반영 확인: a /ai goal attempt (no report number) keeps orderLinker's link — the instruction's 따름 event
  const cg = mk('lg', 1000, [
    ['order', 100, { src: 'host', d: { text: '/ai goal gather 나무(Wood) 3개', was: '받음', now: '따름', why: 'goal set' } }],
    ['goal_start', 101, { run: 's.40', d: { key: 'gather:Wood', count: 3, source: 'host' } }],
    ['goal_end', 150, { run: 's.40', d: { run: 's.40', key: 'gather:Wood', item: 'Wood', count: 3, outcome: 'completed', got: 3, secs: 49, source: 'host', source_raw: 'host', play0: 101, play1: 150 } }],
  ]);
  has(M.runQuery(cg, { q: 'goal', key: 'g:gather:Wood' }).text, '· 지시 [e:1] ', '/ai goal: the command is the instruction line of the attempt it started');
  // an attempt with no end yet that started before the window: still going on
  const cf = mk('lf', 2000, [['goal_start', 100, { run: 's.1', d: { key: 'gather:IronOre', count: 3, source: 'llm' } }]]);
  has(M.runQuery(cf, { q: 'when', play: [500, 600] }).text, '(이 구간 앞에 시작해 이어지던 목표) [e:1] ', 'an attempt without an end that began before the window is going on');
}
// ---------------------------------------------------------------- 기억 정비 1 (2026-11-12): index fixes I1 I2 I4 I5 I6, names
console.log('기억 정비 1: instruction chains, answered-only words, names in talk, downs without a goal, field names');
{
  const oid = (n) => +String(game.byName.get(n) || 'o:0').slice(2);
  const mk = (member, now, list, seen = []) => {
    const dir = charDir(member);
    let i = 0;
    const evs = list.map(([kind, play, o = {}]) => ({ id: ++i, sess: 's', t: 1, play, world: W, char: member, kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} }));
    fs.writeFileSync(path.join(dir, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: now }));
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: seen, seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
    return M.context({ root: ROOT, world: W, member, game, tile: [0, 0] });
  };
  const run = (rid, key, item, p0, p1, raw, outcome = 'completed', orders = []) => [['goal_start', p0, { run: rid, d: { key, count: 3, source: raw } }],
    ['goal_end', p1, { run: rid, d: { run: rid, key, item, count: 3, start: 0, orders_set: orders, orders_end: orders, outcome, got: 3, secs: p1 - p0, source: 'llm', source_raw: raw, play0: p0, play1: p1 } }]];
  const host = ['fight', 5, { ents: ['player:Host'], d: { secs: 3, enemies: {}, with: ['Host(호스트)'] } }];
  // I1: an instruction followed from report 1 to its end; the attempts set by the next answers (plan_done) are its too
  const c1 = mk('i1', 2000, [
    host,
    ['order', 100, { src: 'llm', d: { id: 7, text: '@X 구리 풀세트 만들어줘', was: '받음', now: '따름', why: '나무부터', report: 1, host: 'Host' } }],
    ['plan_result', 100, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather Wood 3', report: 1 } }],
    ...run('s.10', 'gather:Wood', 'Wood', 101, 150, 'llm:i1#1', 'completed', [7]),
    ['plan_result', 151, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'craft CopperHelm 3', report: 2 } }],
    ...run('s.20', 'craft:CopperHelm', 'CopperHelm', 152, 200, 'llm:i1#2', 'completed', [7]),
    ['plan_result', 200, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather CopperOre 3', report: 3 } }],
    ...run('s.30', 'gather:CopperOre', 'CopperOre', 201, 300, 'llm:i1#3', 'replaced', [7]),
    ['order', 400, { src: 'llm', d: { id: 7, text: '@X 구리 풀세트 만들어줘', was: '따름', now: '끝남', why: '다 건넴', report: 4, host: 'Host' } }],
    ...run('s.50', 'gather:TinOre', 'TinOre', 410, 500, 'llm:i1#5'),
  ]);
  const a1 = M.runQuery(c1, { q: 'about', target: 'p:Host' }).text;
  has(a1, '(따르는 동안 이어 세운 목표 2개 포함) 시도 3(', 'I1: the attempts set while the instruction was followed are its results');
  has(a1, 'craft:CopperHelm 완료 3/3', 'I1: the summary names each goal with its last result');
  hasNot(a1, 'gather:TinOre', 'I1: an attempt after the instruction ended is not its');
  has(M.runQuery(c1, { q: 'goal', key: 'g:craft:CopperHelm' }).text, '· 지시(따르던 중 이어 세운 목표) [e:2] ', 'I1: the goal shows the instruction it was set under');
  has(M.runQuery(c1, { q: 'goal', key: 'g:gather:Wood' }).text, '· 지시 [e:2] ', 'I1: the first answer\'s attempt keeps its plain instruction line');
  hasNot(M.runQuery(c1, { q: 'goal', key: 'g:gather:TinOre' }).text, '· 지시', 'I1: no instruction line after it ended');
  // I1: two instructions followed at once (each set a goal of its own) — an attempt begun while both were open gets neither
  const c2 = mk('i1b', 2000, [
    host,
    ['order', 100, { src: 'llm', d: { id: 7, text: '@X 나무 모아', was: '받음', now: '따름', report: 1, host: 'Host' } }],
    ['plan_result', 100, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather Wood 3', report: 1 } }],
    ...run('s.5', 'gather:Wood', 'Wood', 101, 110, 'llm:i1b#1', 'completed', [7]),
    ['order', 120, { src: 'llm', d: { id: 8, text: '@X 돌도 모아', was: '받음', now: '따름', report: 2, host: 'Host' } }],
    ['plan_result', 120, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather Stone 3', report: 2 } }],
    ...run('s.6', 'gather:Stone', 'Stone', 121, 125, 'llm:i1b#2', 'completed', [7, 8]),
    ['plan_result', 129, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather CopperOre 3', report: 3 } }],
    ...run('s.10', 'gather:CopperOre', 'CopperOre', 130, 150, 'llm:i1b#3', 'completed', [7, 8]),
    ['order', 160, { src: 'llm', d: { id: 8, text: '@X 돌도 모아', was: '따름', now: '끝남', report: 4, host: 'Host' } }],
    ['plan_result', 169, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather TinOre 3', report: 5 } }],
    ...run('s.20', 'gather:TinOre', 'TinOre', 170, 190, 'llm:i1b#5', 'completed', [7]),
    ['order', 200, { src: 'llm', d: { id: 7, text: '@X 나무 모아', was: '따름', now: '끝남', report: 6, host: 'Host' } }],
    ['plan_result', 200, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather IronOre 3', report: 6 } }],
    ...run('s.30', 'gather:IronOre', 'IronOre', 200, 210, 'llm:i1b#6'),
  ]);
  hasNot(M.runQuery(c2, { q: 'goal', key: 'g:gather:CopperOre' }).text, '· 지시', 'I1: two instructions open — the attempt gets no instruction');
  has(M.runQuery(c2, { q: 'goal', key: 'g:gather:TinOre' }).text, '· 지시(따르던 중 이어 세운 목표) [e:2] ', 'I1: after one ended, the one still open takes the next attempt');
  hasNot(M.runQuery(c2, { q: 'goal', key: 'g:gather:IronOre' }).text, '· 지시', 'I1 검수 1-1: an attempt begun as the instruction ended is not its (the end is not inside)');
  // I1 검수 1-1: words followed without a goal of their own ("@X") do not take the attempts after them
  const c2b = mk('i1c', 2000, [host,
    ['order', 100, { src: 'llm', d: { text: '@X', was: '받음', now: '따름', report: 1, host: 'Host' } }],
    ['plan_result', 100, { src: 'llm', d: { result: 'accepted', decision: 'hold', goal: '', report: 1 } }],
    ...run('s.10', 'gather:Wood', 'Wood', 130, 150, 'llm:x#3')]);
  hasNot(M.runQuery(c2b, { q: 'goal', key: 'g:gather:Wood' }).text, '· 지시', 'I1 검수 1-1: an instruction that set no goal opens no chain');
  hasNot(M.runQuery(c2b, { q: 'about', target: 'p:Host' }).text, '이어 세운 목표', 'I1 검수 1-1: and its row has no chained attempts');
  // I2: words only answered (a question) are talk, not a request
  const c3 = mk('i2', 2000, [
    host,
    ['chat', 100, { src: 'host', d: { from: 'Host', role: 'host', text: '@X 너 디게 똑똑하네', to: ['X'] } }],
    ['order', 100, { src: 'llm', d: { text: '@X 너 디게 똑똑하네', was: '받음', now: '답함', why: '칭찬에 답함', report: 1, host: 'Host' } }],
    ['chat', 200, { src: 'host', d: { from: 'Host', role: 'host', text: '@X 나무 3개 모아 줘', to: ['X'] } }],
    ['order', 200, { src: 'llm', d: { text: '@X 나무 3개 모아 줘', was: '받음', now: '따름', report: 2, host: 'Host' } }],
  ]);
  const a3 = M.runQuery(c3, { q: 'about', target: 'p:Host' }).text;
  has(a3, '부탁받은 일 1 ·', 'I2: an answered-only instruction is not counted as a request');
  has(a3, '너 디게 똑똑하네', 'I2: its words are under the talk');
  ok(a3.indexOf('너 디게 똑똑하네') > a3.indexOf('[나눈 말'), 'I2: shown under 나눈 말', a3.slice(0, 600));
  // I4: game names in the host's words — found by the object, within what the character may see
  const iron = oid('IronOre');
  const c4 = mk('i4', 2000, [host, ['chat', 100, { src: 'host', d: { from: 'Host', role: 'host', text: '@X 아까 내가 철광석 찾았어', to: ['X'] } }],
    ['order', 110, { src: 'llm', d: { text: '@X 구리검 하나 만들어 줘', was: '받음', now: '따름', report: 1, host: 'Host' } }]], [iron, oid('CopperSword')]);
  const a4 = M.runQuery(c4, { q: 'about', target: 'n:IronOre' }).text;
  has(a4, '철광석 찾았어', 'I4: about the object finds the host\'s words that named it');
  hasNot(a4, '기록 없음', 'I4: no longer "no record" for a named object');
  has(M.runQuery(c4, { q: 'about', target: '구리 검' }).text, '구리검 하나 만들어 줘', 'I4: an instruction naming it (written without the space) is found too');
  has(M.runQuery(c4, { q: 'follow', id: 'e:2' }).text, `말에 나온 것: o:${iron} `, 'I4: follow shows the names in the words');
  const c4b = mk('i4b', 2000, [host, ['chat', 100, { src: 'host', d: { from: 'Host', role: 'host', text: '@X 아까 내가 철광석 찾았어', to: ['X'] } }]], []);
  ok(!M.runQuery(c4b, { q: 'about', target: `o:${iron}` }).text.includes('철광석 찾았어'), 'I4: an object the character has not seen is not opened by the host naming it');
  hasNot(M.runQuery(c4b, { q: 'follow', id: 'e:2' }).text, '말에 나온 것', 'I4: follow does not name an object the character has not seen');
  { const tn = M.talkNames(game, '구리 모루 근처에 나무 있어'); ok(tn.length === 2 && tn[0] === game.byName.get('CopperAnvil') && tn.includes(game.byName.get('Wood')), 'I4: talkNames takes the longest names, no part of one again', JSON.stringify(tn)); }
  // I5: a down outside any attempt says no goal; the mod's d.goal / d.doing are shown
  const c5 = mk('i5', 2000, [
    ['down', 100, { ents: ['cell:-3,2', 'area:Slime'], d: { cause: 'x (-33.0,32.0) 폭발', by: [{ kind: 'explosion', name: 'WallNaturalExplosiveBlock', dmg: 108 }] } }],
    ['down', 200, { ents: ['cell:-3,2', 'area:Slime'], d: { cause: 'x (-33.0,32.0) 폭발', by: [{ kind: 'explosion', name: 'WallNaturalExplosiveBlock', dmg: 108 }], goal: '없음', doing: '캐기 mine:-32,32', last: '캐기 mine:-32,32' } }],
    ['down', 300, { ents: ['cell:-3,2', 'area:Slime'], d: { cause: 'x (-33.0,32.0) 적', by: [{ kind: 'enemy', name: 'Caveling', dmg: 98 }], goal: 'gather CopperOre 25', doing: '없음', last: '공격 Caveling' } }],
  ]);
  const w5 = M.runQuery(c5, { q: 'when', play: [0, 400], kind: 'down' }).text;
  has(w5, 'Slime · 목표 없음 · ', 'I5: a down outside a goal attempt says 목표 없음');
  has(w5, '· 목표 없음 · 하던 일 캐기 mine:-32,32 · ', 'I5: d.goal 없음 = no goal; d.doing shown; d.last same as doing not repeated');
  has(w5, '· 그때 목표 gather CopperOre 25 · 마지막 선택 공격 Caveling · ', 'I5: d.goal shown; d.doing 없음 not shown; d.last shown');
  // I6: fields under other names are read as the right ones, and that is said
  const g6 = M.runQuery(c1, { q: 'goal', target: 'g:craft:CopperHelm' });
  has(g6.text, '(칸 이름을 고쳐 읽음: target→key)\ng:craft:CopperHelm: 시도 1', 'I6: goal with target is read as key');
  has(M.runQuery(c1, { q: 'follow', target: 'e:2' }).text, '(칸 이름을 고쳐 읽음: target→id)', 'I6: follow with target is read as id');
  has(M.runQuery(c1, { q: 'follow', id: 2 }).text, '[e:2]', 'I6: follow with a bare number is e:<number>');
  has(M.runQuery(c1, { q: 'find', target: '풀세트' }).text, "'풀세트': 관찰", 'I6: find with target is read as text');
  hasNot(M.runQuery(c1, { q: 'goal', key: 'g:craft:CopperHelm' }).text, '고쳐 읽음', 'I6: a right query says nothing');
  // names: "이름(Name)" and "o:키 이름" as targets; spaces in names; closed names; station lists; the same thing twice
  const anvil = game.byName.get('CopperAnvil'), sword = game.byName.get('CopperSword'), bench = game.byName.get('CopperWorkbench') || game.byName.get('CopperWorkBench');
  const c7 = mk('i7', 2000, [host], [+anvil.slice(2), +sword.slice(2), ...(bench ? [+bench.slice(2)] : []), oid('AggressiveSlimeBlob')]);
  const anvilKo = game.nodes[anvil].ko;
  ok(M.resolveTarget(c7, `${anvilKo}(CopperAnvil)`).keys[0] === anvil, `name form: '${anvilKo}(CopperAnvil)' resolves`);
  ok(M.resolveTarget(c7, `${anvil} ${anvilKo}`).keys[0] === anvil, 'name form: "o:key name" resolves to the key');
  has(M.runQuery(c7, { q: 'game', op: 'station', target: `${anvilKo}(CopperAnvil)` }).text, `${anvil} `, 'game: a station named with its other name');
  has(M.runQuery(c7, { q: 'game', op: 'how', target: '구리검' }).text, `${sword} `, 'game: a name without its space');
  if (bench) {
    const st = M.runQuery(c7, { q: 'game', op: 'station', target: `${game.nodes[bench].ko}, ${anvilKo}` }).text;
    ok(st.includes(`${bench} `) && st.includes(`${anvil} `), 'game: station with two stations answers both', st.slice(0, 300));
  }
  const dup = M.runQuery(c7, { q: 'game', op: 'uses', target: `${game.nodes[`o:${oid('AggressiveSlimeBlob')}`].ko},AggressiveSlimeBlob` }).text;
  ok(dup.split('(uses, 이 캐릭터가 본 범위)').length === 2, 'game: the same thing named twice is answered once', dup.slice(0, 300));
  has(M.runQuery(c7, { q: 'game', op: 'how', target: '철광석' }).text, '이 캐릭터의 열린 게임 지식에 없음', 'game: a thing not seen says not known yet');
  // find: spaces do not matter
  has(M.runQuery(c4, { q: 'find', text: '구리 검' }).text, '구리검 하나 만들어 줘', 'find: "구리 검" finds "구리검"');
}
// ---------------------------------------------------------------- 기억 정비 2 (2026-11-12): I3 I7 I8 I9
console.log('기억 정비 2: goal groups and the goal going on, wide results, spatial memory, talk during an attempt');
{
  const mk = (member, now, list, mem = null) => {
    const dir = charDir(member);
    let i = 0;
    const evs = list.map(([kind, play, o = {}]) => ({ id: ++i, sess: 's', t: 1, play, world: W, char: member, kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} }));
    fs.writeFileSync(path.join(dir, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: now }));
    fs.writeFileSync(path.join(dir, 'known.json'), '{}');
    if (mem) fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify(mem));
    return M.context({ root: ROOT, world: W, member, game, tile: [0, 0] });
  };
  const run = (rid, key, item, p0, p1, outcome = 'completed', got = 3, ents = []) => [['goal_start', p0, { run: rid, d: { key, count: 3, source: 'llm' } }],
    ['goal_end', p1, { run: rid, ents, d: { run: rid, key, item, count: 3, outcome, got, secs: p1 - p0, source: 'llm', source_raw: 'llm:x#1', play0: p0, play1: p1 } }]];
  // I3: ore attempts cut by a short pickaxe craft = one group; a long gap = another; the attempt going on now shown
  const c1 = mk('j3', 5000, [
    ...run('s.1', 'gather:CopperOre', 'CopperOre', 100, 200, 'replaced', -1),
    ...run('s.2', 'craft:WoodMiningPick', 'WoodMiningPick', 201, 230),
    ...run('s.3', 'gather:CopperOre', 'CopperOre', 231, 400, 'replaced', -1),
    ...run('s.4', 'gather:CopperOre', 'CopperOre', 2000, 2100, 'completed', 5),
    ['goal_start', 4000, { run: 's.5', d: { key: 'gather:CopperOre', count: 25, source: 'llm' } }],
  ]);
  const g1 = M.runQuery(c1, { q: 'goal', key: 'g:gather:CopperOre' }).text;
  has(g1, '시도 3+진행 중 1(', 'I3: the summary counts the attempt going on');
  has(g1, '- 진행 중 [r:s.5] gather:CopperOre×25 · 시작 17분 전', 'I3: the attempt going on is shown');
  has(g1, '묶음: 이어서 한 시도 2번(', 'I3: the attempts cut by a short craft are one group');
  has(g1, '사이에 끼어든 일 craft:WoodMiningPick) r:s.1,r:s.3', 'I3: the group names what came in between');
  ok((g1.match(/묶음:/g) || []).length === 1, 'I3: the attempt after a long gap is not in the group');
  hasNot(M.runQuery(c1, { q: 'goal', key: 'g:craft:WoodMiningPick' }).text, '진행 중', 'I3: no going-on line for another goal');
  // I7: a long window without a kind keeps the main lines and counts the rest
  const many = [];
  for (let i = 0; i < 40; i++) many.push(['fight', 100 + i * 10, { ents: ['enemy:Caveling', 'cell:0,0', 'area:Slime'], d: { secs: 3, enemies: { Caveling: 1 }, with: [] } }]);
  many.push(['down', 300, { ents: ['enemy:Caveling', 'cell:0,0', 'area:Slime'], d: { cause: 'x (3.0,4.0) 적', enemies: ['Caveling'] } }]);
  for (let i = 0; i < 10; i++) many.push(['plan_result', 110 + i * 30, { src: 'llm', d: { result: 'accepted', decision: 'hold', goal: '', why: `판단 ${i}` } }]);
  const c2 = mk('j7', 1000, many, { stationId: [+game.byName.get('Furnace').slice(2)], stationXY: [5, 5], oreId: [1500, 1500], oreXY: [2, 3, 4, 6], chestId: [], chestXY: [] });
  const w2 = M.runQuery(c2, { q: 'when', play: [0, 1000] }).text;
  has(w2, '쓰러짐(', 'I7: the down stays as a line');
  has(w2, '"판단 9"', 'I7: the plan answers stay as lines (what memory questions need)');
  ok(M.runQuery(c2, { q: 'when', play: [0, 1000], kind: 'fight' }).text.split('\n').length === 41, 'I7: with a kind every line is shown');
  const a2 = M.runQuery(c2, { q: 'about', target: 'area:Slime' }).text;
  // I8: the remembered things around a down; a placing attempt names where the thing is remembered
  // I8 검수 1-3: memory.json is the memory as it is now — never put on past events (downs, fights), exact tile or not
  hasNot(w2, '둘레', 'I8: a down does not name what is remembered around it now');
  hasNot(M.runQuery(c2, { q: 'follow', id: 'e:1' }).text, '둘레', 'I8: nor a fight followed');
  // the boss statues have no Korean / English name: never their internal name
  const c2s = mk('j7s', 1000, [many[40]], { stationId: [4101], stationXY: [3, 4] });
  const ns = M.runQuery(c2s, { q: 'near', place: 'tile:3,4', radius: 8 }).text;
  ok(!ns.includes('LarvaBossStatue') && !ns.includes('o:4101'), 'I8: a remembered statue (no Korean / English name) is not listed as a station, nor by its internal name', ns.slice(0, 300));
  const lots = [['order', 50, { src: 'llm', d: { text: '@X 구리 풀세트 만들어줘', was: '받음', now: '따름', report: 1 } }], ['chat', 51, { src: 'host', d: { from: 'Host', role: 'host', text: '@X 고마워' } }],
    ['goal_start', 52, { run: 's.1', d: { key: 'gather:Wood', count: 3, source: 'llm' } }],
    ['goal_end', 55, { run: 's.1', d: { run: 's.1', key: 'gather:Wood', item: 'Wood', count: 3, outcome: 'completed', got: 3, secs: 3, source: 'llm', play0: 52, play1: 55 } }]];
  for (let i = 0; i < 130; i++) lots.push(['plan_result', 60 + i, { src: 'llm', d: { result: 'accepted', decision: 'hold', goal: '', why: `답 ${i}` } }]);
  const c2l = mk('j7l', 1000, lots);
  const wl = M.runQuery(c2l, { q: 'when', play: [0, 1000] }).text;
  has(wl, '구리 풀세트 만들어줘', 'I7: a new instruction stays a line when the kept lines are trimmed');
  has(wl, '@X 고마워', "I7: the host's words stay a line too");
  const c2g = mk('j7g', 1000, [...lots, ['goal_start', 900, { run: 's.9', d: { key: 'gather:TinOre', count: 3, source: 'llm' } }]]);
  has(M.runQuery(c2g, { q: 'when', play: [0, 1000] }).text, '목표 시작 gather:TinOre', 'I7: the start of the attempt going on (no end yet) stays a line');
  const c3 = mk('j8', 1000, [...run('s.1', 'place:Furnace', 'Furnace', 100, 120, 'completed', 1, ['cell:0,0', 'area:Slime'])], { stationId: [+game.byName.get('Furnace').slice(2)], stationXY: [6, 7] });
  has(M.runQuery(c3, { q: 'goal', key: 'g:place:Furnace' }).text, '· 놓은 자리(기억한 용광로) 타일 6,7', 'I8: a placing attempt names where the placed thing is remembered');
  // I9: the talk bound to an attempt is shown apart
  const c4 = mk('j9', 1000, [['goal_start', 100, { run: 's.1', d: { key: 'gather:Wood', count: 3, source: 'llm' } }],
    ['chat', 110, { run: 's.1', src: 'llm', d: { from: 'X', role: 'me', text: '나무 캐는 중' } }],
    ['fight', 120, { run: 's.1', ents: ['enemy:Caveling'], d: { secs: 3, enemies: { Caveling: 1 } } }],
    ['goal_end', 150, { run: 's.1', d: { run: 's.1', key: 'gather:Wood', item: 'Wood', count: 3, outcome: 'completed', got: 3, secs: 50, source: 'llm', play0: 100, play1: 150 } }]]);
  const f4 = M.runQuery(c4, { q: 'follow', id: 'r:s.1' }).text;
  has(f4, '\n[그 시도 중에 한 말·판단 1 — 그 시도에 관한 말이라는 뜻은 아님]\n', 'I9: the talk during the attempt is a section of its own');
  ok(f4.indexOf('나무 캐는 중') > f4.indexOf('[그 시도 중에'), 'I9: the talk comes under that section');
  hasNot(M.runQuery(c4, { q: 'follow', id: 'r:s.1', rel: 'chat' }).text, '[그 시도 중에', 'I9: with rel the list is as asked');
}
// ---------------------------------------------------------------- 기억 정비 검수 1 (2026-11-12): I4 words, I5, I2, I9, closed names
console.log('기억 정비 검수 1: names are words, a down inside an attempt, answered words in old records, the answer that set it, closed names');
{
  const mk = (member, now, list, seen = []) => {
    const dir = charDir(member);
    let i = 0;
    const evs = list.map(([kind, play, o = {}]) => ({ id: ++i, sess: 's', t: 1, play, world: W, char: member, kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} }));
    fs.writeFileSync(path.join(dir, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: now }));
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: seen, seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
    return M.context({ root: ROOT, world: W, member, game, tile: [0, 0] });
  };
  // I4: a name is a word of the talk, not a piece of one (검수 1-4 cases), and every place of a name is taken
  for (const t of ['나무 갑옷 만들어', '일반 슬라임과 다른가', '곡괭이 고치자', '철로 만든 거', '드릴게', '그림자 봤어', 'trail clever', '이그림 봐', '슬라임 잡자'])
    ok(M.talkNames(game, t).length === 0, `I4: no name in "${t}"`, JSON.stringify(M.talkNames(game, t)));
  for (const [t, n] of [['나무를 캐 와', 'Wood'], ['나무 3개 모아 줘', 'Wood'], ['아까 철광석 찾았어', 'IronOre'], ['구리검 하나', 'CopperSword'], ['Wood please', 'Wood'], ['나무 두 개만 모아 줘', 'Wood'], ['그냥 상자에 넣어', 'InventoryChest'], ['저 나무 베어', 'Wood'], ['도도 잡자', 'Dodo']])
    ok(M.talkNames(game, t).includes(game.byName.get(n)), `I4: "${t}" names ${n}`, JSON.stringify(M.talkNames(game, t)));
  { const tn = M.talkNames(game, '구리 모루, 구리 모루 옆에 모루'); ok(tn.length === 1 && tn[0] === game.byName.get('CopperAnvil'), 'I4: a name found twice takes both places (no shorter name inside the second)', JSON.stringify(tn)); }
  { const tn = M.talkNames(game, 'WoodMiningPick(WoodMiningPick)'); ok(tn.length === 1 && tn[0] === game.byName.get('WoodMiningPick'), 'I4: an internal name written twice is one key, nothing inside it', JSON.stringify(tn)); }
  { const tn = M.talkNames(game, 'Wood Pickaxe(Wood Pickaxe)'); ok(tn.length === 1 && tn[0] === game.byName.get('WoodMiningPick'), 'I4: both places of a name are taken — not "Wood" in the second', JSON.stringify(tn)); }
  { const tn = M.talkNames(game, '나무 곡괭이(나무곡괭이) 줘'); ok(tn.length === 1 && tn[0] === game.byName.get('WoodMiningPick'), 'I4: the second place of a name (without its space) is taken too — not 나무 there', JSON.stringify(tn)); }
  // I5: a down inside an attempt says the attempt, never '목표 없음'
  const c5 = mk('k5', 1000, [['goal_start', 100, { run: 's.1', d: { key: 'gather:Wood', count: 3, source: 'llm' } }],
    ['down', 120, { run: 's.1', ents: ['cell:0,0', 'area:Slime'], d: { cause: 'x (1.0,2.0)', enemies: [] } }],
    ['goal_end', 150, { run: 's.1', d: { run: 's.1', key: 'gather:Wood', item: 'Wood', count: 3, outcome: 'blocked', got: 0, secs: 50, source: 'llm', play0: 100, play1: 150 } }]]);
  const d5 = M.runQuery(c5, { q: 'when', play: [0, 1000], kind: 'down' }).text;
  has(d5, '· gather:Wood 중', 'I5: a down inside an attempt names it');
  hasNot(d5, '목표 없음', 'I5: and does not say 목표 없음');
  // I2: an older record has no host chat lines — the answered-only order line is kept under 나눈 말
  const c2 = mk('k2', 1000, [['fight', 5, { ents: ['player:Host'], d: { secs: 3, enemies: {}, with: ['Host(호스트)'] } }],
    ['order', 100, { src: 'llm', d: { text: '@X 채팅 글꼴 시험', was: '받음', now: '답함', why: '답함', report: 1, host: 'Host' } }]]);
  const a2 = M.runQuery(c2, { q: 'about', target: 'p:Host' }).text;
  has(a2, '나눈 말 1 ·', 'I2: the answered-only words without a chat line count as talk');
  ok(a2.indexOf('채팅 글꼴 시험') > a2.indexOf('[나눈 말'), 'I2: the order line is under 나눈 말', a2.slice(0, 500));
  // I9: the answer that set the attempt is shown first, marked
  const c9 = mk('k9', 1000, [['plan_result', 90, { src: 'llm', d: { result: 'accepted', decision: 'set', goal: 'gather Wood 3', report: 7, why: '나무가 필요' } }],
    ['goal_start', 100, { run: 's.1', d: { key: 'gather:Wood', count: 3, source: 'llm:k9#7' } }],
    ['plan_result', 110, { run: 's.1', src: 'llm', d: { result: 'accepted', decision: 'hold', goal: '', report: 8, why: '계속' } }],
    ['goal_end', 150, { run: 's.1', d: { run: 's.1', key: 'gather:Wood', item: 'Wood', count: 3, outcome: 'completed', got: 3, secs: 50, source: 'llm', source_raw: 'llm:k9#7', play0: 100, play1: 150 } }]]);
  const f9 = M.runQuery(c9, { q: 'follow', id: 'r:s.1' }).text;
  ok(f9.startsWith('(이 시도를 세운 판단) [e:1] '), 'I9: the answer that set it comes first, marked', f9.slice(0, 200));
  ok(f9.indexOf('"계속"') > f9.indexOf('[그 시도 중에'), 'I9: an answer during it stays under the talk');
  // closed names answer alike, whatever form the name has
  const cc = mk('kc', 1000, [], [+game.byName.get('Wood').slice(2)]);
  const iron = game.byName.get('IronOre');
  for (const t of ['IronOre', '철광석', iron, iron.slice(2), 'IronMiningPick'])
    has(M.runQuery(cc, { q: 'game', op: 'how', target: t }).text, '이 캐릭터의 열린 게임 지식에 없음', `closed: "${t}" says not known yet`);
}
// ---------------------------------------------------------------- 먹은음식-기억 (2026-11-12): eat events, what known.json saw
// The mod writes every eat at once (HEAD decision after review 1); meals are made when read (mealsOf).
console.log('먹은음식-기억: one eat per event, one meal per line (eats within 30 s), found by about / find / when / near; the index row; seen without events');
{
  const oid = (n) => +String(game.byName.get(n) || 'o:0').slice(2);
  const MUSH = `o:${oid('Mushroom')}`, PEPPER = `o:${oid('BombPepper')}`, GIANT = oid('GiantMushroom');
  const T0 = 1794478845;   // the session's unix start; t = T0 + play for every event (one session)
  const dir = charDir('foodmem');
  let i = 0;
  const ev = (kind, play, o = {}) => ({ id: ++i, sess: 's', t: T0 + Math.round(play), play, world: W, char: 'foodmem', kind, run: o.run ?? null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
  const eat = (play, item, add, hunger, tile, run = null) => ev('eat', play, { run, ents: [`item:${item}`], d: { item, n: 1, add, hunger, ...(tile ? { tile } : {}) } });
  const evs = [
    ev('session_start', 0),
    ev('goal_start', 1500, { run: 's.2', ents: ['item:Mushroom'], src: 'llm', d: { key: 'gather:Mushroom', count: 6, source: 'llm:x#1' } }),
    // Claude's burst of 11-12: Mushroom, BombPepper, Mushroom within 5 s — three events, one meal
    eat(1577.7, 'Mushroom', 9, 40, [-20, 60], 's.2'),
    eat(1579.9, 'BombPepper', 5, 49, [-20, 61], 's.2'),
    eat(1582.8, 'Mushroom', 9, 67, [-21, 61], 's.2'),
    ev('down', 1590, { run: 's.2', ents: ['cell:-2,3', 'area:Slime'], d: { cause: 'x (-21.0,61.0)', enemies: [] } }),
    ev('goal_end', 1700, { run: 's.2', ents: ['item:Mushroom'], d: { run: 's.2', key: 'gather:Mushroom', item: 'Mushroom', count: 6, outcome: 'completed', got: 6, secs: 200, source: 'llm', play0: 1500, play1: 1700 } }),
    eat(1920.0, 'FoodRation', 12, 81, [3, -1]),
    ev('chat', 2083, { src: 'host', ents: ['player:Luminous'], d: { from: 'Luminous', role: 'host', to: ['X'], text: '@모두 나 거대 버섯을 주워왔어. 이거 본 사람 없어?' } }),
  ];
  fs.writeFileSync(path.join(dir, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 2974 }));
  // GiantMushroom seen at play 1785 (live 11-12: seenAt 1794480630, log t=1926, 2.6 min before the host asked), never held
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: [oid('Mushroom'), GIANT, oid('BombPepper'), oid('FoodRation')], seenAt: [T0 + 100, T0 + 1785, T0 + 1500, T0 + 1], heldId: [oid('Mushroom'), oid('BombPepper'), oid('FoodRation')], heldAt: [T0 + 300, T0 + 1570, T0 + 1], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const c = M.context({ root: ROOT, world: W, member: 'foodmem', game, tile: [0, 0] });
  const ms = M.mealsOf(c.idx).list;
  ok(ms.length === 2 && ms[0].evs.length === 3 && ms[0].n === 3 && ms[0].foods.length === 2 && ms[0].foods[0].key === MUSH && ms[0].foods[0].n === 2 && ms[0].hunger === 67 && ms[1].n === 1,
    'FOOD1: four eat events read as two meals (the burst of 3, the lone FoodRation)', JSON.stringify(ms.map((m) => [m.evs.map((r) => r.id), m.n])));
  ok(c.idx.ev.find((r) => r.kind === 'eat').id < c.idx.ev.find((r) => r.kind === 'down').id, 'FOOD1: written at once, the eats come before the down that followed them');
  const aM = M.runQuery(c, { q: 'about', target: 'n:Mushroom' }).text;
  has(aM, '먹음 1번(2개)', 'FOOD2: about n:Mushroom counts the meal once and this food\'s count');
  has(aM, '[e:3~5] ', 'FOOD2: the meal line names its eat events');
  has(aM, `먹음 버섯(Mushroom) ${MUSH}×2(하나에 배고픔 +9), 폭탄 후추(BombPepper) ${PEPPER}×1(하나에 배고픔 +5)`, 'FOOD2: the meal line names each food, the count and the hunger each gives', aM);
  ok((aM.match(/먹음 버섯/g) || []).length === 1, 'FOOD2: one line for the meal, not one per eat');
  has(aM, '처음 약 ', 'FOOD2: about also says when known.json first saw it');
  has(M.runQuery(c, { q: 'about', target: PEPPER }).text, '먹음 1번(1개)', 'FOOD3: the food eaten second in the meal finds the same meal');
  const fd = M.runQuery(c, { q: 'find', text: '먹' });
  ok(fd.hits === 2 && fd.text.includes('관찰 2'), 'FOOD4: find "먹" gives the two meals', fd.text.slice(0, 300));
  ok(M.runQuery(c, { q: 'find', text: 'FoodRation' }).hits === 1, 'FOOD4: find by a food\'s name reaches its meal');
  const wh = M.runQuery(c, { q: 'when', play: [1579, 1600] }).text;
  has(wh, '먹음 버섯(Mushroom)', 'FOOD5: a window holding only the 2nd and 3rd eat still shows the meal');
  ok(wh.indexOf('먹음') >= 0 && wh.indexOf('먹음') < wh.indexOf('쓰러짐'), 'FOOD5: in time order, the meal before the down (review 1 F2)', wh);
  ok(M.runQuery(c, { q: 'when', play: [1570, 1600], kind: 'eat' }).hits === 1, 'FOOD5: kind eat: one meal');
  has(M.runQuery(c, { q: 'near', place: 'tile:-20,60', radius: 4 }).text, 'eat 3', 'FOOD6: near the meal\'s tile lists each bite where it was');
  const idx = M.memoryIndex(c);
  has(idx, `\n먹은 것\n ${MUSH} 버섯(Mushroom) 2개`, 'FOOD7: the index has a 먹은 것 row, most eaten first', idx);
  has(idx, '먹은 때 2번(30초 안에 이어 먹은 것은 한 번) · 마지막 18분 전', 'FOOD7: the row counts meals and the latest one (play 1920 of 2974)');
  ok(idx.indexOf('\n먹은 것\n') < idx.lastIndexOf('\n게임 지식\n'), 'FOOD7: 게임 지식 stays the last section');
  hasNot(M.memoryIndex(ctx), '먹은 것', 'FOOD7: a record without eat events has no such row (the hand-made set)');
  // eats 31 s apart are two meals; a run of eats 25 s apart is cut at 120 s from its first
  {
    const d3 = charDir('foodmem3'); let j = 0;
    const e3 = (play) => ({ id: ++j, sess: 's', t: T0 + play, play, world: W, char: 'foodmem3', kind: 'eat', run: null, ents: ['item:Mushroom'], src: 'game', d: { item: 'Mushroom', n: 1, add: 9, hunger: 50 } });
    fs.writeFileSync(path.join(d3, 'events.jsonl'), [e3(100), e3(131), ...[0, 1, 2, 3, 4, 5, 6].map((x) => e3(500 + x * 25))].map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(d3, 'exp_state.json'), JSON.stringify({ play: 1000 }));
    const m3 = M.mealsOf(M.context({ root: ROOT, world: W, member: 'foodmem3', game }).idx).list.map((m) => m.n);
    ok(JSON.stringify(m3) === '[1,1,5,2]', 'FOOD7b: 31 s apart → two meals; every 25 s → a new meal past 120 s (5 then 2)', JSON.stringify(m3));
  }
  // 반영 확인 R1: eats 5 s apart in play but in two sessions (quit, rejoin) are two meals
  {
    const d4 = charDir('foodmem4'); let j = 0;
    const e4 = (play, sess, item) => ({ id: ++j, sess, t: T0 + play + (sess === 'B' ? 3600 : 0), play, world: W, char: 'foodmem4', kind: 'eat', run: null, ents: [`item:${item}`], src: 'game', d: { item, n: 1, add: 9, hunger: 50 } });
    fs.writeFileSync(path.join(d4, 'events.jsonl'), [e4(100, 'A', 'Mushroom'), e4(105, 'B', 'BombPepper')].map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(d4, 'exp_state.json'), JSON.stringify({ play: 1000 }));
    const m4 = M.mealsOf(M.context({ root: ROOT, world: W, member: 'foodmem4', game }).idx).list.map((m) => m.evs.map((r) => r.sess).join(''));
    ok(JSON.stringify(m4) === '["A","B"]', 'FOOD7c: a new session opens a new meal even 5 s of play later', JSON.stringify(m4));
  }
  // 반영 확인 R3: follow on a food shows the meal once (the 2nd Mushroom eat of the burst is not a line of its own)
  {
    const fo = M.runQuery(c, { q: 'follow', id: 'n:Mushroom' }).text;
    ok((fo.match(/먹음 버섯/g) || []).length === 1 && fo.includes('[e:3~5] ') && fo.includes('(이어 먹은 3번을 한 끼로)'), 'FOOD7d: follow n:Mushroom: one line for the meal of eats e:3~5', fo);
  has(M.runQuery(c, { q: 'follow', id: 'e:4' }).text, '[e:4] ', 'FOOD7d: follow e:4 (the BombPepper eat) shows that bite');
  }
  // the 11-12 question: GiantMushroom seen, never held, no event of its own
  const aG = M.runQuery(c, { q: 'about', target: 'n:GiantMushroom' }).text;
  has(aG, `o:${GIANT} 거대 버섯(GiantMushroom)`, 'FOOD8: about n:GiantMushroom resolves to the seen object');
  has(aG, '거대 버섯을 주워왔어', 'FOOD8: and the host\'s words that named it');
  has(M.runQuery(c, { q: 'about', target: 'o:5501' }).text, '직접 본 적 있음', 'FOOD8: the o: key alike');
  // an object only seen, no event at all: 사건 기록 없음 + seen; one neither seen nor held stays as before (not opened)
  fs.writeFileSync(path.join(dir, 'events.jsonl'), evs.filter((e) => e.kind !== 'chat').map((e) => JSON.stringify(e)).join('\n') + '\n');
  const c1 = M.context({ root: ROOT, world: W, member: 'foodmem', game, tile: [0, 0] });
  has(M.runQuery(c1, { q: 'about', target: `o:${GIANT}` }).text, `o:${GIANT} 거대 버섯(GiantMushroom) (희귀): 사건 기록 없음 · 직접 본 적 있음(처음 약 20분 전)`, 'FOOD9: seen only: 사건 기록 없음 and seen (not the bare 기록 없음)');
  ok(M.runQuery(c1, { q: 'about', target: 'o:3050' }).err === 'target', 'FOOD9: a thing neither seen nor held is still not opened');
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: [GIANT], seenAt: [], heldId: [], heldAt: [] }));
  has(M.runQuery(M.context({ root: ROOT, world: W, member: 'foodmem', game }), { q: 'about', target: `o:${GIANT}` }).text, '직접 본 적 있음(때 모름)', 'FOOD9: no seenAt: 때 모름');
  // review 1 F6: an event of the first mod version (1ddfaee4: one closed meal, d.foods, d.play0, written later) is still
  // read at its first eat, and the seen time skips it (its t is the writing time): written at t=T0+1000 with play0 100,
  // seen at T0+1500 is play 1500 (from session_start), not 600 (from that event)
  {
    const d2 = charDir('foodmem2');
    let j = 0;
    const e2 = (kind, play, t, o = {}) => ({ id: ++j, sess: 's', t: T0 + t, play, world: W, char: 'foodmem2', kind, run: null, ents: o.ents || [], src: 'game', d: o.d || {} });
    const CAVE = oid('Caveling');
    fs.writeFileSync(path.join(d2, 'events.jsonl'), [
      e2('session_start', 0, 0),
      e2('eat', 1000, 1000, { ents: ['item:Mushroom'], d: { foods: [{ item: 'Mushroom', n: 5, add: 9 }], n: 5, hunger: 90, play0: 100, secs: 0 } }),
      e2('fight', 2000, 2000, { ents: ['enemy:Caveling'], d: { secs: 5, enemies: { Caveling: 1 }, with: [], downs: 0, tile: [40, 8] } }),
    ].map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(d2, 'exp_state.json'), JSON.stringify({ play: 3000 }));
    fs.writeFileSync(path.join(d2, 'known.json'), JSON.stringify({ version: 1, seenId: [GIANT, CAVE], seenAt: [T0 + 1500, T0 + 1500], heldId: [], heldAt: [] }));
    const c2 = M.context({ root: ROOT, world: W, member: 'foodmem2', game, tile: [0, 0] });
    has(M.runQuery(c2, { q: 'find', text: '먹' }).text, '48분 전 먹음 버섯(Mushroom)', 'FOOD10: a 1ddfaee4 meal event is read at its first eat (play0 100)');
    const g2 = M.runQuery(c2, { q: 'about', target: `o:${GIANT}` }).text;
    has(g2, '직접 본 적 있음(처음 약 25분 전)', 'FOOD10: the seen time skips that event (1500 → 25분 전, not 600 → 40분 전)', g2);
    // review 1 F3: a creature gets the seen part only — its fight line below has the place
    const a2 = M.runQuery(c2, { q: 'about', target: `o:${CAVE}` }).text;
    has(a2, '· 직접 본 적 있음(처음 약 25분 전)', 'FOOD11: a creature: seen, with when', a2);
    hasNot(a2, '가방에 든 적', 'FOOD11: a creature: no bag part');
    hasNot(a2, '어디서 봤는지는 남지 않음', 'FOOD11: a creature: no "where not kept" (its fight line has a tile)');
    has(a2, '타일 40,8', 'FOOD11: and its fight line does give the tile');
  }
}
// 제작쪽 실기결함 2 (2026-11-13): the world's bases — near base is the world's main base once bases.json is written (main null:
// the core); a base_set record says what it changed (which), an older one '기지를 정함'
{
  const d = charDir('basebot');
  fs.writeFileSync(path.join(d, 'events.jsonl'), [E('session_start', 0),
    E('base_set', 50, { ents: ['cell:2,-1'], src: 'host', d: { tile: [40, -12], which: 'main', by: '호스트', with: [] } }),
    E('base_set', 60, { ents: ['cell:2,-1'], src: 'host', d: { tile: [42, -12], which: 'outpost', by: '호스트', with: [] } }),
    E('base_set', 70, { ents: ['cell:2,-1'], src: 'host', d: { tile: [42, -12], which: 'outpost_removed', by: '호스트', with: [] } }),
    E('base_set', 80, { ents: ['cell:2,-1'], src: 'host', d: { tile: [41, -12], by: '호스트', with: [] } })].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 100 }));
  fs.writeFileSync(path.join(d, 'memory.json'), JSON.stringify({ baseSet: 1, baseXY: [7, 7] }));
  const bp = path.join(ROOT, W, 'bases.json');
  fs.writeFileSync(bp, JSON.stringify({ version: 1, main: { x: 40, y: -12, set: 1, by: '호스트' }, outposts: [{ x: 90, y: 5, set: 2, by: '호스트' }] }));
  const t = M.runQuery(M.context({ root: ROOT, world: W, member: 'basebot', game, tile: [40, -12] }), { q: 'near', place: 'base' }).text;
  has(t, '본 기지 타일 40,-12', 'BASE1: near base is the world main base of bases.json (not the member memory.json 7,7)', t);
  has(t, '본 기지를 정함', 'BASE2: base_set which main', t);
  has(t, '전초기지를 더함', 'BASE2: base_set which outpost', t);
  has(t, '전초기지를 뺌', 'BASE2: base_set which outpost_removed', t);
  has(t, '기지를 정함(호스트) 타일 41,-12', 'BASE2: an older base_set (no which) as before', t);
  fs.writeFileSync(bp, JSON.stringify({ version: 1, main: null, outposts: [] }));
  has(M.runQuery(M.context({ root: ROOT, world: W, member: 'basebot', game, tile: [0, 0] }), { q: 'near', place: 'base' }).text, '본 기지(코어) 타일 0,0', 'BASE1: no main base set: the core');
  fs.unlinkSync(bp);
  has(M.runQuery(M.context({ root: ROOT, world: W, member: 'basebot', game, tile: [7, 7] }), { q: 'near', place: 'base' }).text, '기지 타일 7,7', 'BASE1: a world without bases.json yet: the member record as before');
}

// ---------------------------------------------------------------- 9. B1a: the spatial memory linked (2026-11-15)
// After review-B1 (2026-11-15): the new lines are sections after all the old lines ("[지금 기억 · …]" + "- " entries).
console.log('9. spatial memory (B1a: water, farm, chest contents, placed things, seen times, seen cells, blocked ways, avoid zones)');
// the B1 shape: the old result, then only section headers and "- " entries; with the links off, exactly the old result
const b1Split = (t) => { const L = t.split('\n'), i = L.findIndex((l) => M.B1_HEAD.test(l)); return i < 0 ? { old: t, b1: [] } : { old: L.slice(0, i).join('\n'), b1: L.slice(i) }; };
const b1Shape = (t) => b1Split(t).b1.every((l) => M.B1_HEAD.test(l) || l.startsWith('- '));
const secOf = (t, head) => { const L = t.split('\n'), i = L.findIndex((l) => M.B1_HEAD.test(l) && l.includes(head)); if (i < 0) return null; const e = []; for (let j = i + 1; j < L.length && L[j].startsWith('- '); j++) e.push(L[j].slice(2)); return { head: L[i], e }; };
{
  const d = charDir('spbot'), T = (play) => 1793770000 + play;   // E's t = 1793770000 + play
  fs.writeFileSync(path.join(d, 'events.jsonl'), [E('session_start', 0), E('down', 200, { ents: ['enemy:Caveling', 'cell:0,0', 'area:Slime'], d: { cause: '(5,5)', enemies: ['Caveling'] } }),
    E('area_enter', 3000, { ents: ['area:Slime', 'cell:0,0'], d: { area: 'Slime', first: false, with: [] } })].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 3600 }));
  // a big pool (30x20 = 600 tiles at x 100..129, y 0..19) and a small one of 3 tiles touching only at corners (one body by
  // 8 ways, three by 4), its tiles seen at different times; 10 chests: #0 opened (copper bars), #1 placed and never
  // opened; a placed workbench; a placed cooking pot (in stationId and potId both, as the mod writes it); a field
  const wxy = [], wsn = [];
  for (let x = 100; x < 130; x++) for (let y = 0; y < 20; y++) { wxy.push(x, y); wsn.push(T(1800)); }
  wxy.push(-10, 2, -11, 3, -12, 4); wsn.push(T(1200), T(3000), T(1800));
  const cid = [], cxy = [], cseen = [], cpl = [], cop = [], csl = [];
  for (let i = 0; i < 10; i++) { cid.push(100); cxy.push(i + 1, -1); cseen.push(T(3500)); cpl.push(i === 1 ? 1 : 0); cop.push(i === 0 ? T(2400) : 0); csl.push(i === 0 ? 18 : 0, i === 0 ? 15 : 0); }
  fs.writeFileSync(path.join(d, 'memory.json'), JSON.stringify({ baseSet: 0, baseXY: [0, 0],
    oreXY: [20, 20, 22, 20], oreId: [1500, 1500], oreSeen: [T(1200), T(3000)], oreTs: [0, 0],
    stationId: [4003, 4101, 4013], stationXY: [3, 3, 8, 8, 3, 4], stationSeen: [T(3500), T(3500), T(3000)], stationPlaced: [1, 0, 1],
    potId: [4013], potXY: [3, 4], potSeen: [T(3500)],
    chestId: cid, chestXY: cxy, chestSeen: cseen, chestPlaced: cpl, chestOpened: cop, chestSlots: csl, chestItems: [0, 1001, 7, 0, 300, 40, 0, 1500, 2],
    waterXY: wxy, waterSeen: wsn }));
  farmFile([[-2, -1, T(600)], [-2, -2, T(600)]]);
  fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ version: 1, seenId: [1001, 1500, 4003, 4013, 300], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const exits = [['g:-4,0:N', '막다른 길(통로 끝 또는 막힘)', 1, 5], ['g:6,2:S', '고른 출구가 막힘', 2, 9], ['g:5,5:E', '공간 3로 이어짐', 4, 7], ['g:2,2:W', '갈래에서 멈춤', 1, 8],
    ['g:-90,-60:W', '고른 출구가 막힘', 1, 12], ['g:9,-3:E', '이동 실패로 멈춤', 1, 3], ['g:1,9:N', '고른 쪽 끝이 막힘', 1, 2], ['g:-3,8:S', '막다른 길(통로 끝 또는 막힘)', 1, 1], ['g:7,7:N', '막다른 길(통로 끝 또는 막힘)', 1, 4], ['g:-6,-6:E', '막다른 길(통로 끝 또는 막힘)', 3, 6],
    ['g:7,0:E', '고른 출구가 사라짐', 1, 13], ['g:3,-5:S', '고른 출구가 막힘', 1, 14], ['g:-5,3:W', '고른 출구가 막힘', 1, 15], ['g:0,10:N', '고른 출구가 막힘', 1, 16], ['g:20,20:N', '통로를 확인하지 못해 멈춤', 1, 17]];
  fs.writeFileSync(path.join(d, 'travel-memory.json'), JSON.stringify({ version: 5, xy: [0, 0, 1, 0, -1, 0, 0, -1, 121, 121], walk: [true, true, true, false, true], exitKeys: exits.map((e) => e[0]), exitOutcomes: exits.map((e) => e[1]), exitVisits: exits.map((e) => e[2]), exitSeq: exits.map((e) => e[3]), exitSteps: exits.map(() => 1) }));
  fs.writeFileSync(path.join(d, 'avoid-zones.json'), JSON.stringify({ version: 1, zones: [{ at: 'tile:4,4', x: 4, y: 4, r: 6, why: '동굴인 무리에게 쓰러진 곳', set: T(2400) }, { at: 'tile:300,300', x: 300, y: 300, r: 10, why: '글러치 보스', set: T(1200) },
    { at: 'tile:36,0', x: 36, y: 0, r: 6, why: '둘레 끝에 걸친 곳', set: T(2400) }, { at: 'tile:0,-6', x: 0, y: -6, r: 6, why: '경계에 선 곳', set: T(2400) }, { at: 'tile:8,0', x: 8, y: 0, r: 6, why: '바로 밖', set: T(2400) }] }));
  const ctx = M.context({ root: ROOT, world: W, member: 'spbot', game, tile: [0, 0] });
  const near = M.runQuery(ctx, { q: 'near', place: 'here', radius: 32 }).text;
  console.log(near.split('\n').map((l) => '    | ' + l).join('\n'));
  { const L = near.split('\n'), kinds = L.findIndex((l) => /^\[(?!지금 기억|e:|h:|r:)/.test(l)), now = L.findLastIndex((l) => l.startsWith('[지금 기억 · '));
    ok(now > 0 && kinds > now, 'SEC1: near gives the memory as it is now before the events'); }
  has(b1Split(near).old, '기억한 광석: 구리 광석(CopperOre) 2곳\n', 'SEC1: the old ores line is as before (nothing added to it)');
  has(near, '[지금 기억 · 광석을 마지막으로 본 때 1종]\n- 구리 광석 10분 전(둘레 2곳)', 'SP1 (L3): the latest seen time of each ore kind (play 3000 -> 10 min ago), its own section');
  hasNot(near, '내가 놓은 제작대', 'SP2 (L4): no section of the stations the character placed (every station is shared; the old line lists them all)');
  hasNot(near, 'tile:8,8', 'SP2: a boss statue (no name) is not listed as placed or remembered');
  const chests = secOf(near, '상자 10개');
  ok(chests && chests.e[0] === 'tile:1,-1 상자(거리 1, 18칸 중 빈 칸 15, 안을 본 때 20분 전: 진흙 블록×40, 구리 주괴×7, 구리 광석×2) · 마지막으로 본 때 2분 전', 'SP3 (L2): the opened chest (not placed by it): what was in it, when looked into', chests && chests.e[0]);
  ok(chests && chests.e[1] === 'tile:2,-1 상자(거리 2, 안을 본 적 없음) · 마지막으로 본 때 2분 전', 'SP3 (L4): the placed chest it never opened (not opened: chestOpened; every chest is shared, so who placed it is not said)', chests && chests.e[1]);
  has(near, '[지금 기억 · 밭 2칸]\n- 가장 가까운 tile:-2,-1(거리 2) · 일군 때 50분 전', 'SP4 (L4): the field with when it was tilled');
  has(near, '[지금 기억 · 물 3칸(물가 1곳, 가까운 순)]\n- tile:-10,2(거리 10, 이 물가 3칸, 마지막으로 본 때 10분 전)', 'SP5 (L1): tiles touching at corners are one body (8 ways), seen when its latest tile was');
  hasNot(near, '이 물가 600칸', 'SP5: a pool outside the circle is not in near');
  const bl = secOf(near, '막힌 길');
  const de = secOf(near, '막다른 길');
  for (const s of ['공간 3로 이어짐', '갈래에서 멈춤', '통로를 확인하지 못해 멈춤', 'tile:-90,-60', 'tile:-4,0에서']) hasNot(near, s, `SP6: not a blocked way in the circle: ${s}`);
  // memall (review-B1 반영 확인 4): a near of radius 8 or less lists the dead ends by the core / a base too
  const de8 = secOf(M.runQuery(ctx, { q: 'near', place: 'here', radius: 8 }).text, '막다른 길');
  ok(de8 && de8.e.some((x) => x.startsWith('tile:-4,0에서 북쪽(막다른 길')) && !de8.head.includes('셈만'), 'SP6b (memall): near radius 8 lists the dead end by the core (else only counted)', de8 && `${de8.head} ${de8.e.join(' | ')}`);
  // review-B2 (낮음): a find no longer sorts the cached exits in place — near gives the same before and after it
  { const cx = M.context({ root: ROOT, world: W, member: 'spbot', game, tile: [0, 0] }); const n1 = M.runQuery(cx, { q: 'near', place: 'here', radius: 64 }).text; M.runQuery(cx, { q: 'find', text: '막힘' }); M.runQuery(cx, { q: 'find', text: '피할 곳' });
    ok(M.runQuery(cx, { q: 'near', place: 'here', radius: 64 }).text === n1, 'SP6c (memall, review-B2): a find does not change the order a later near gives'); }
  const zs = secOf(near, '피할 곳');
  ok(zs && zs.e.some((x) => x.startsWith('tile:4,4 반경 6(동굴인 무리에게 쓰러진 곳, 정한 때 20분 전, 이 자리가 그 안)')), 'SP7 (L8): an avoid zone with why and when, and that the place is inside', zs && zs.e.join(' | '));
  ok(zs && zs.e.some((x) => x.startsWith('tile:36,0 반경 6(둘레 끝에 걸친 곳') && !x.includes('그 안')), 'SP7: a zone whose centre is outside the circle but its edge inside is shown (radius + r)');
  ok(zs && zs.e.some((x) => x === 'tile:0,-6 반경 6(경계에 선 곳, 정한 때 20분 전, 이 자리가 그 안)'), 'SP7: standing exactly on the zone edge is inside');
  ok(zs && zs.e.some((x) => x === 'tile:8,0 반경 6(바로 밖, 정한 때 20분 전)'), 'SP7: two tiles past the edge is not inside');
  hasNot(near, '글러치 보스', 'SP7: a zone far away is not in near');
  has(M.runQuery(ctx, { q: 'near', place: 'tile:-200,-200', radius: 8 }).text, '- 이 자리 본 적 없음 · 둘레 칸 가운데 본 0', 'SP8: a tile never seen');
  // a big pool stays one entry (the cap of the water output)
  const nearPool = M.runQuery(ctx, { q: 'near', place: 'tile:115,10', radius: 64 }).text, wp = secOf(nearPool, '물 600칸');
  ok(wp && wp.e.length === 1 && wp.e[0].startsWith('tile:115,10(거리 0, 이 물가 600칸, 마지막으로 본 때 30분 전)'), 'SP5: 600 water tiles in the circle: one entry, one tile named', wp && wp.e.join(' | '));
  ok(nearPool.length < 1500, `SP5: the whole near result stays small (${nearPool.length} chars)`);
  // about
  const ab = M.runQuery(ctx, { q: 'about', target: 'o:1001' }).text;
  ok(b1Shape(ab), 'SEC1: about = the old result, then only B1 sections');
  has(ab, '[지금 기억 · o:1001 구리 주괴 — 이것이 든 상자 1곳(합 7개, 안을 본 때의 내용, 지금 위치에서 가까운 순)]\n- tile:1,-1 상자에 7개(거리 1, 안을 본 때 20분 전)', 'SP9 (L2): about an item names the chest it was in, though no event has it', ab);
  ok(b1Split(ab).old.endsWith('기록 없음') || b1Split(ab).old.includes('사건 기록 없음'), 'SP9: and still says no event has it (the old line, before the sections)');
  const abOre = M.runQuery(ctx, { q: 'about', target: 'o:1500' }).text;
  has(abOre, '[지금 기억 · o:1500 구리 광석 기억한 자리 2곳(지금 위치에서 가까운 순)]\n- tile:20,20(거리 28, 마지막으로 본 때 40분 전)\n- tile:22,20(거리 30, 마지막으로 본 때 10분 전)', 'SP10 (L3): about an ore: where it is remembered, when seen', abOre);
  has(abOre, '이것이 든 상자 1곳(합 2개', 'SP10: and the chest it was put in');
  const pot = M.runQuery(ctx, { q: 'about', target: 'o:4013' }).text;
  has(pot, '기억한 자리 1곳', 'SP11 (검수 중-1): a pot in stationId and potId is one thing', pot);
  has(M.runQuery(ctx, { q: 'find', text: '요리 솥' }).text, '요리 솥(CookingPot) o:4013 1곳', 'SP11: find counts the pot once');
  // find
  const fw = M.runQuery(ctx, { q: 'find', text: '물' }).text;
  has(fw, "'물': 관찰 0, 전에 한 말 0\n[지금 기억 · 물 603칸(물가 2곳, 지금 위치에서 가까운 순)]\n- tile:-10,2(거리 10, 이 물가 3칸, 마지막으로 본 때 10분 전)\n- tile:100,0(거리 100, 이 물가 600칸, 마지막으로 본 때 30분 전)", 'SP12 (L1): find 물 gives the nearest water bodies, one entry each', fw);
  has(M.runQuery(ctx, { q: 'find', text: '물이' }).text, '물 603칸', 'SP12: a particle after the word');
  hasNot(M.runQuery(ctx, { q: 'find', text: '물건' }).text, '지금 기억 · 물', 'SP12: "물건" is not water');
  has(M.runQuery(ctx, { q: 'find', text: '물 어디 있어' }).text, '물 603칸', 'SP12: one word of the question is the word');
  hasNot(M.runQuery(ctx, { q: 'find', text: '물건 어디' }).text, '지금 기억 · 물', 'SP12: "물건 어디" is not water');
  const fb = M.runQuery(ctx, { q: 'find', text: '막혔던 곳' }).text, fbl = secOf(fb, '막힌 길'), fde = secOf(fb, '막다른 길');
  ok(fb.indexOf('막힌 길') < fb.indexOf('막다른 길'), 'SP13: the blocked ways lead');
  has(M.runQuery(ctx, { q: 'find', text: '고른 쪽 끝' }).text, '- tile:1,9에서 북쪽(고른 쪽 끝이 막힘', 'SP13: find by the outcome words');
  has(M.runQuery(ctx, { q: 'find', text: '피할 곳' }).text, '[지금 기억 · 피할 곳 5곳(위쪽 판단이 정한 것)]', 'SP14 (L8): find 피할 곳: every zone');
  has(M.runQuery(ctx, { q: 'find', text: '글러치' }).text, '[지금 기억 · 피할 곳 1곳(위쪽 판단이 정한 것)]\n- tile:300,300 반경 10(글러치 보스', 'SP14: find by the zone reason');
  has(M.runQuery(ctx, { q: 'find', text: '밭' }).text, '[지금 기억 · 밭 2칸]', 'SP15 (L4): find 밭');
  const fc = M.runQuery(ctx, { q: 'find', text: '구리 주괴' }).text;
  has(fc, '[지금 기억 · 상자 안 1곳(안을 본 때의 내용, 지금 위치에서 가까운 순)]\n- tile:1,-1 상자에 구리 주괴 o:1001×7(거리 1, 안을 본 때 20분 전)', 'SP16 (L2): find an item: the chest it was in', fc);
  for (const w of ['구리 주괴 어디', '구리 주괴 몇 개 있어', '구리 주괴는 어디 뒀어']) has(M.runQuery(ctx, { q: 'find', text: w }).text, '- tile:1,-1 상자에 구리 주괴 o:1001×7', `SP16 (검수 중-4): a question about an item reaches the chest: "${w}"`);
  has(M.runQuery(ctx, { q: 'find', text: '작업대' }).text, '[지금 기억 · 기억한 기본 작업대(WoodenWorkBench) o:4003 1곳', 'SP17: find a remembered station by its name');
  ok(M.runQuery(ctx, { q: 'find', text: '막힘' }).hits >= 11, 'SP13: memory entries count as hits');
  // the switch: off = the old result, which is the on result up to the first section
  M.LINKS.spatial = false;
  const ctxOff = M.context({ root: ROOT, world: W, member: 'spbot', game, tile: [0, 0] });
  for (const q of [{ q: 'near', place: 'here', radius: 32 }, { q: 'find', text: '물' }, { q: 'find', text: '구리 주괴' }, { q: 'about', target: 'o:1001' }, { q: 'about', target: 'o:4013' }]) {
    const off = M.runQuery(ctxOff, q).text, on = M.runQuery(ctx, q).text;
    ok(!b1Split(off).b1.length && on.startsWith(off) && (b1Split(on).old === off || b1Split(on).old === off.replace(/\n$/, '')), `SW1: ${JSON.stringify(q)}: off has no section and is the on result before its first section`, `${off}\n----\n${on}`);
  }
  M.LINKS.spatial = true;
  // a member without any of these files: nothing new (old worlds) — the world has no farm-plots.json either
  farmGone();
  const d2 = charDir('spnone');
  fs.writeFileSync(path.join(d2, 'events.jsonl'), JSON.stringify(E('down', 10, { ents: ['enemy:Caveling', 'cell:0,0'], d: { cause: '(1,1)', enemies: ['Caveling'] } })) + '\n');
  const n2 = M.runQuery(M.context({ root: ROOT, world: W, member: 'spnone', game, tile: [0, 0] }), { q: 'near', place: 'here' }).text;
  // 검수 하-7: travel / avoid files without memory.json still reach near (as they do find)
  const d3 = charDir('spnomem');
  fs.writeFileSync(path.join(d3, 'events.jsonl'), JSON.stringify(E('down', 10, { ents: ['enemy:Caveling', 'cell:0,0'], d: { cause: '(1,1)', enemies: ['Caveling'] } })) + '\n');
  fs.writeFileSync(path.join(d3, 'avoid-zones.json'), JSON.stringify({ version: 1, zones: [{ x: 2, y: 2, r: 4, why: '여기', set: 0 }] }));
  has(M.runQuery(M.context({ root: ROOT, world: W, member: 'spnomem', game, tile: [0, 0] }), { q: 'near', place: 'here' }).text, '- tile:2,2 반경 4(여기, 정한 때 때 모름, 이 자리가 그 안)', 'SP19 (검수 하-7): near without memory.json shows the avoid zones');
  // 막힘 말 (memsmallfix 2026-11-23): the words C# ExpBlocked.Outcomes counts as blocked since 11-16 (the side chosen: no
  // corridor / more than one; the loop) are blocked ways; RelostHalt (the analysis changed) is not
  const dNw = charDir('spnewwords');
  fs.writeFileSync(path.join(dNw, 'events.jsonl'), JSON.stringify(E('session_start', 0)) + '\n');
  const exNw = [['g:3,0:E', '고른 쪽 끝에 이어지는 통로 없음', 1, 1], ['g:0,4:N', '고른 쪽 끝에서 통로가 여럿', 1, 2], ['g:-5,0:W', '이미 지나온 통로로 되돌아오는 순환', 1, 3], ['g:0,-6:S', '지도가 바뀌어 고른 출구를 다시 못 찾음', 2, 4]];
  fs.writeFileSync(path.join(dNw, 'travel-memory.json'), JSON.stringify({ version: 4, xy: [], walk: [], exitKeys: exNw.map((e) => e[0]), exitOutcomes: exNw.map((e) => e[1]), exitVisits: exNw.map((e) => e[2]), exitSeq: exNw.map((e) => e[3]), exitSteps: exNw.map(() => 1) }));
  const cNw = M.context({ root: ROOT, world: W, member: 'spnewwords', game, tile: [0, 0] });
  const nNw = secOf(M.runQuery(cNw, { q: 'near', place: 'here', radius: 16, show: ['blocked'] }).text, '막힌 길'), fNw = secOf(M.runQuery(cNw, { q: 'find', text: '막혔던 곳' }).text, '막힌 길');
  ok(fNw && fNw.e.length === 3 && !fNw.e.some((x) => x.includes('다시 못 찾음')), 'SP22: find 막혔던 곳 has the three, not RelostHalt', fNw && fNw.e.join(' | '));
  // playAt at a time two events share (the later of them in the log is the one at or before it)
  const d4 = charDir('sptie'), T0 = 1793780000;
  fs.writeFileSync(path.join(d4, 'events.jsonl'), [{ id: 1, sess: 's', t: T0, play: 0, kind: 'session_start', ents: [], d: {} }, { id: 2, sess: 's', t: T0 + 10, play: 100, kind: 'back_up', ents: [], d: {} },
    { id: 3, sess: 's', t: T0 + 10, play: 1300, kind: 'back_up', ents: [], d: {} }].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d4, 'exp_state.json'), JSON.stringify({ v: 1, next: 4, play: 1900 }));
  fs.writeFileSync(path.join(d4, 'memory.json'), JSON.stringify({}));
  farmFile([[0, 0, T0 + 10]]);
  has(M.runQuery(M.context({ root: ROOT, world: W, member: 'sptie', game, tile: [0, 0] }), { q: 'near', place: 'here' }).text, '일군 때 10분 전', 'SP20: a time equal to two events\' time is read from the later one (play 1300 -> 10 min, not 32)');
  // 검수 하-1: a body of water past what a spread takes (130k tiles) does not break the queries
  const d5 = charDir('spbig'), big = [], bigT = [];
  for (let x = 0; x < 361; x++) for (let y = 0; y < 361; y++) { big.push(x + 1000, y); bigT.push(T0); }
  fs.writeFileSync(path.join(d5, 'events.jsonl'), JSON.stringify({ id: 1, sess: 's', t: T0, play: 0, kind: 'session_start', ents: [], d: {} }) + '\n');
  fs.writeFileSync(path.join(d5, 'memory.json'), JSON.stringify({ waterXY: big, waterSeen: bigT }));
  farmFile(Array.from({ length: 130000 }, (_, i) => [big[2 * i], big[2 * i + 1], bigT[i]]));
  const cb = M.context({ root: ROOT, world: W, member: 'spbig', game, tile: [0, 0] });
  const fbig = M.runQuery(cb, { q: 'find', text: '물' });
  ok(!fbig.err && fbig.text.includes('물 130321칸(물가 1곳'), 'SP21 (검수 하-1): 130321 water tiles in one body: find 물 works', fbig.text.slice(0, 300));
  ok(!M.runQuery(cb, { q: 'find', text: '밭' }).err, 'SP21: 130000 field tiles: find 밭 works');
  farmGone();
}
// AI_MEMGRAPH_LINKS as the bridge reads it (a process of its own: LINKS is read when the module loads)
{
  const probe = path.join(ROOT, 'links-probe.mjs');
  fs.writeFileSync(probe, `const M = await import(${JSON.stringify(new URL('../memgraph.mjs', import.meta.url).href)}); const a = JSON.stringify(M.LINKS); M.linksFollow(true); console.log(a + ' ' + JSON.stringify(M.LINKS));`);
  const run = (v) => { const env = { ...process.env }; if (v == null) delete env.AI_MEMGRAPH_LINKS; else env.AI_MEMGRAPH_LINKS = v; return spawnSync(process.execPath, [probe], { env, encoding: 'utf8' }).stdout.trim(); };
  const ALL = '{"spatial":true,"text":true,"heard":true}', NONE = '{"spatial":false,"text":false,"heard":false}';
  ok(run(null) === `${NONE} ${ALL}` && run('') === `${NONE} ${ALL}`, 'SW3 (memall, review-merge 중-2): unset or empty: all OFF, and they follow linksFollow (the front new path)', run(null));
  ok(run('off') === `${NONE} ${NONE}` && run('spatial') === '{"spatial":true,"text":false,"heard":false} {"spatial":true,"text":false,"heard":false}' && run('text') === '{"spatial":false,"text":true,"heard":false} {"spatial":false,"text":true,"heard":false}' && run('heard') === '{"spatial":false,"text":false,"heard":true} {"spatial":false,"text":false,"heard":true}' && run('spatial,text,heard') === `${ALL} ${ALL}`, 'SW3: set: off / one of them / all, and linksFollow does not change them');
}
// ---------------------------------------------------------------- 10. review4 B1 / t0 (2026-11-15 review-c9446940 L6)
// The run's own session and its start time are memgraph's (select-review checks what select-retrieve does with them);
// these keep a regression in memgraph.mjs from passing memgraph.test.
console.log('10. a run keeps its own session and start time (review4 B1, t0)');
{
  const d = charDir('runsess');
  fs.writeFileSync(path.join(d, 'events.jsonl'), [
    { id: 1, sess: 's2', t: 1793770100, play: 100, kind: 'goal_end', run: 's1.7', ents: [], d: { run: 's1.7', key: 'gather:Wood', item: 'Wood', outcome: 'completed', sess: 's1', t0: 1793769990, t1: 1793770100, play0: 50, play1: 100 } },
    { id: 2, sess: 's2', t: 1793770200, play: 200, kind: 'goal_end', run: 's1.8', ents: [], d: { run: 's1.8', key: 'gather:Wood', item: 'Wood', outcome: 'completed', play0: 150, play1: 200 } },
    { id: 3, sess: 's3', t: 1793770300, play: 300, kind: 'goal_end', run: null, ents: [], d: { run: '', key: 'gather:Wood', item: 'Wood', outcome: 'completed', play1: 300 } }].map((e) => JSON.stringify(e)).join('\n') + '\n');
  const ix = M.context({ root: ROOT, world: W, member: 'runsess', game }).idx;
  ok(ix.runs.get('s1.7').sess === 's1', 'RS1: a run ended in the next session keeps the session it ran in (d.sess, not the event sess)');
  ok(ix.runs.get('s1.8').sess === 's1', 'RS2: without d.sess, the run id\'s session part (not the event sess)');
  ok(ix.runs.get('').sess === 's3', 'RS3: neither: the event sess');
  ok(ix.runs.get('s1.7').t0 === 1793769990 && ix.runs.get('s1.8').t0 === 0, 'RS4: the run start time t0 is indexed (0 when not written)');
}

// ---------------------------------------------------------------- 11. B1b: text linked (2026-11-15)
// After review-B1: the "내 말 · …" and "계획 · …" sections after all the old lines.
console.log('11. text (B1b: names in its own words / decisions / problem reports, goal keys of the plan text)');
{
  ok(JSON.stringify(M.planGoalKeys('gather Wood 4 → craft WoodMiningPick 1 → goto tile:-80,40 → explore → maintain BronzeHelm station:SalvageAndRepairStation@0,-3 slot=51 mode=repair → cook pot:CookingPot@3,0 → store 3 → gather Wood 2'))
    === JSON.stringify(['gather:Wood', 'craft:WoodMiningPick', 'goto', 'explore', 'maintain:BronzeHelm', 'cook', 'store']), 'TX1 (L11): plan steps -> goal keys as goal_end writes them, each once');
  ok(M.planGoalKeys('').length === 0 && M.planGoalKeys('구리 캐기').length === 0, 'TX1: no plan text, or words that are not steps: none');
  const d = charDir('txbot');
  const evs = [E('session_start', 0),
    E('chat', 100, { src: 'llm', ents: ['player:Luminous'], d: { from: 'Claude', role: 'me', text: '구리 광석 캐러 갈게', host: 'Luminous' } }),
    E('plan_result', 110, { src: 'llm', d: { result: 'accepted', report: 1, decision: 'set', goal: 'gather CopperOre 5 → smelt CopperBar 5 → craft CopperMiningPick 1', why: '구리 곡괭이가 있어야 주석을 캔다', say: '' } }),
    E('goal_start', 120, { run: 's1.9', src: 'llm', d: { key: 'gather:CopperOre', count: 5, source: 'llm:txbot#1' } }),
    E('goal_end', 300, { run: 's1.9', d: { run: 's1.9', key: 'gather:CopperOre', item: 'CopperOre', count: 5, outcome: 'completed', got: 5, secs: 180, source: 'llm', source_raw: 'llm:txbot#1', play0: 120, play1: 300 } }),
    E('problem', 400, { src: 'llm', d: { text: '용광로가 보이지 않아 구리 주괴를 못 만듦', say: '횃불이 필요해', report: 2 } }),
    E('plan_result', 500, { src: 'llm', d: { result: 'dropped', report: 3, decision: 'set', goal: 'craft CopperMiningPick 1 → explore', why: '', say: '', reason: 'can_do 밖' } }),
    // why ending in a word, say beginning with a name: read apart, the name is found (joined, talkNames' word-before rule drops it)
    E('plan_result', 520, { src: 'llm', d: { result: 'accepted', report: 4, decision: 'keep', goal: '', why: '용광로를 먼저 놓고 구리 주괴를 만듦', say: '횃불이 필요해' } }),
    // a name of a thing it may not see (not in known.json, no event): not listed by follow
    E('chat', 530, { src: 'llm', d: { from: 'Claude', role: 'me', text: '태양석 주괴 찾으러 갈게' } })];
  fs.writeFileSync(path.join(d, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 600 }));
  fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ version: 1, seenId: [1500, 1001, 4004, 110, 3], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const ctx = M.context({ root: ROOT, world: W, member: 'txbot', game });
  const [, chatE, plan1, , , probE, plan2, plan3, ironE] = evs;
  const ab = M.runQuery(ctx, { q: 'about', target: 'o:1001' }).text;   // 구리 주괴: in the problem report and plan3's why
  ok(b1Shape(ab), 'SEC2: about = the old result, then only B1 sections');
  has(ab, `[내 말 · o:1001 구리 주괴 — 이것이 나온 내가 한 말·판단·문제 보고 2(관찰 아님, 최근 것부터)]\n- [e:${plan3.id}]`, 'TX2 (L10): a name in its own words reaches about as a section, latest first', ab);
  has(ab, `\n- [e:${probE.id}]`, 'TX2: the problem report too');
  hasNot(ab, '싸움 0(쓰러짐 있던 싸움 0)', 'TX2: an object only named is not counted as met (no event summary)');
  ok(!ctx.idx.byEnt.has('o:1001') && !ctx.idx.byNamed.has('o:1001'), 'TX2: kept apart from byEnt and the host names (byNamed)');
  has(M.runQuery(ctx, { q: 'about', target: 'o:110' }).text, `- [e:${probE.id}]`, 'TX2: the problem report\'s say is read too (횃불)');
  ok(ctx.idx.ev.find((r) => r.id === plan3.id).selfNamed.includes('o:110'), 'TX2: a decision\'s why and say are read apart (횃불 at the start of the say after "…만듦")');
  const ore = M.runQuery(ctx, { q: 'about', target: 'o:1500' }).text;
  has(ore, `- [e:${chatE.id}]`, 'TX3 (L10): its own chat line naming the ore');
  hasNot(ore, `[e:${plan1.id}]`, 'TX3: a decision whose words do not name it is not there');
  const fl = M.runQuery(ctx, { q: 'follow', id: `e:${plan1.id}` }).text;
  ok(b1Shape(fl), 'SEC2: follow = the old result, then only B1 sections');
  has(fl, '[계획 · 이 판단의 계획에 든 목표 3]\n- g:gather:CopperOre\n- g:smelt:CopperBar\n- g:craft:CopperMiningPick', 'TX4 (L11): follow a decision: the goal keys of its plan', fl);
  has(M.runQuery(ctx, { q: 'follow', id: `e:${chatE.id}` }).text, '[내 말 · 이 말에 나온 것 1]\n- o:1500 구리 광석(CopperOre)', 'TX4 (L10): follow its own line: the names in it');
  has(M.runQuery(ctx, { q: 'follow', id: `e:${plan3.id}` }).text, '- o:110 횃불(Torch)', 'TX4: follow the decision: the name in its say');
  ok(ctx.idx.ev.find((r) => r.id === ironE.id).selfNamed.includes('o:1008'), 'TX4: (the name is indexed)');
  hasNot(M.runQuery(ctx, { q: 'follow', id: `e:${ironE.id}` }).text, 'o:1008', 'TX4: follow lists only names it may see (태양석 주괴: not seen, not open, no event)');
  const gp = M.runQuery(ctx, { q: 'goal', key: 'g:craft:CopperMiningPick' });
  ok(gp.text.startsWith('g:craft:CopperMiningPick: 기록 없음\n[계획 · g:craft:CopperMiningPick — 이 목표가 계획에 든 판단 2(받지 않은 판단도 결과와 함께, 최근 것부터)]'), 'TX5 (L11): a goal planned but never tried: the old first line, then the decisions that planned it', gp.text);
  has(gp.text, `판단 2(받지 않은 판단도 결과와 함께, 최근 것부터)]\n- [e:${plan2.id}]`, 'TX5: latest first');
  ok(gp.hits === 2, 'TX5: they count as hits');
  const gb = M.runQuery(ctx, { q: 'goal', key: 'g:craft:CopperMiningPick', before: 3 }).text;   // before play 420: plan1 (110) only
  ok(gb.includes('이 목표가 계획에 든 판단 1(') && gb.includes(`- [e:${plan1.id}]`) && !gb.includes(`[e:${plan2.id}]`), 'TX5: goal with before: only the decisions made before then', gb);
  const gs = M.runQuery(ctx, { q: 'goal', key: 'g:smelt:n:CopperBar' }).text;
  has(gs, '이 목표가 계획에 든 판단 1(', 'TX5: g:do:n:Name reaches a planned-only key too', gs);
  const gi = M.runQuery(ctx, { q: 'goal', key: 'g:smelt:IronBar' }).text;
  has(gi, 'g:smelt:IronBar: 기록 없음\n[계획 · 계획에만 있고 시도는 없는 smelt 목표 키 1]\n- g:smelt:CopperBar(판단 1번)', 'TX9 (검수 하-6): a goal with no record lists the keys of its kind that were only planned', gi);
  const gc = M.runQuery(ctx, { q: 'goal', key: 'g:gather:CopperOre' }).text;
  has(gc, `  · 판단 [e:${plan1.id}]`, 'TX6: the decision that set the attempt stays under it');
  hasNot(gc, '이 목표가 계획에 든 판단', 'TX6: and is not shown twice');
  // many decisions: the latest GOAL_PLANS, the rest counted
  const d2 = charDir('txmany');
  fs.writeFileSync(path.join(d2, 'events.jsonl'), Array.from({ length: 12 }, (_, i) => JSON.stringify(E('plan_result', 10 + i, { src: 'llm', d: { result: 'accepted', report: i, decision: 'set', goal: 'explore', why: `탐험 ${i}`, say: '' } }))).join('\n') + '\n');
  const gm = M.runQuery(M.context({ root: ROOT, world: W, member: 'txmany', game }), { q: 'goal', key: 'g:explore' }).text;
  // many own lines naming one thing: the latest SELF_SHOW, the rest counted
  const d3 = charDir('txself');
  fs.writeFileSync(path.join(d3, 'events.jsonl'), Array.from({ length: 7 }, (_, i) => JSON.stringify(E('chat', 10 + i, { src: 'llm', d: { from: 'Claude', role: 'me', text: `구리 광석 ${i}개 캤어` } }))).join('\n') + '\n');
  fs.writeFileSync(path.join(d3, 'known.json'), JSON.stringify({ version: 1, seenId: [1500], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const sm = M.runQuery(M.context({ root: ROOT, world: W, member: 'txself', game }), { q: 'about', target: 'o:1500' }).text;
  // the switch off: nothing of it
  M.LINKS.text = false;
  const off = M.context({ root: ROOT, world: W, member: 'txbot', game, index: new M.MemIndex(d, game) });
  ok(off.idx.bySelfNamed.size > 0 && off.idx.byPlanKey.size > 0, 'SW2 (memall): LINKS.text off: the index still holds the links (the switch follows the front per decision, the index is kept) — the results below show none');
  for (const q of [{ q: 'about', target: 'o:1001' }, { q: 'goal', key: 'g:craft:CopperMiningPick' }, { q: 'follow', id: `e:${plan1.id}` }, { q: 'goal', key: 'g:smelt:IronBar' }]) {
    const o = M.runQuery(off, q).text;
    M.LINKS.text = true; const n = M.runQuery(ctx, q).text; M.LINKS.text = false;
    ok(!b1Split(o).b1.length && b1Split(n).old === o, `SW2: ${JSON.stringify(q)}: off has no section and is the on result before its first section`, `${o}\n----\n${n}`);
  }
  M.LINKS.text = true;
}

// ---------------------------------------------------------------- 12. B4: the world talk file (2026-11-15)
// AIPlayers/<world>/chat.jsonl (M2, impl-M2.md v1) read as what one member heard. Its own world (the file is per world).
console.log('12. heard (B4: the world talk file chat.jsonl — other members\' words, the host\'s words to others)');
{
  const W2 = 'b'.repeat(32), dir = path.join(ROOT, W2, 'gemini'), T0 = 1793770000;
  fs.mkdirSync(dir, { recursive: true });
  let id = 0;
  const G = (kind, play, o = {}) => ({ id: ++id, sess: 'g1', t: T0 + play, play, world: W2, char: 'gemini', kind, run: null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
  const gev = [G('session_start', 0),
    G('chat', 100, { src: 'llm', ents: ['player:Luminous'], d: { from: 'Gemini', role: 'me', host: 'Luminous', text: '나무 모으러 갈게' } }),
    G('chat', 120, { src: 'host', ents: ['player:Luminous'], d: { from: 'Luminous', role: 'host', to: ['Gemini', 'ChatGPT'], all: true, text: '@모두 기지를 강화하자' } }),
    G('fight', 200, { ents: ['enemy:Caveling', 'cell:0,0', 'area:Slime'], d: { secs: 5, enemies: { Caveling: 1 }, with: [], downs: 0, c: C() } }),
    G('chat', 300, { src: 'host', ents: ['player:Luminous'], d: { from: 'Luminous', role: 'host', to: ['Gemini'], all: false, text: '@Gemini 구리 캐 와' } }),
    G('order', 301, { src: 'llm', ents: ['player:Luminous'], d: { text: '@Gemini 구리 캐 와', was: '받음', now: '따름', why: '구리를 캔다', report: 1, host: 'Luminous' } })];
  fs.writeFileSync(path.join(dir, 'events.jsonl'), gev.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ v: 1, next: id + 1, play: 600 }));
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ version: 1, seenId: [1500, 3050], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const iso = (t) => new Date((t + 9 * 3600) * 1000).toISOString().replace('Z', '+09:00');
  let seq = 0;
  const L = (dt, o) => ({ v: 1, id: `c0ffee01.${++seq}`, sess: 'c0ffee01', seq, t: T0 + dt, clock: iso(T0 + dt), play: -1, play_of: '', plays: {}, world: W2, from_id: 'host', from: 'Luminous', role: 'host', to: [], to_names: [], to_all: false, text: '', tile: null, ...o });
  const NM = { gemini: 'Gemini', gpt: 'ChatGPT', grok: 'Grok' };
  const host = (dt, to, text, o = {}) => L(dt, { to, to_names: to.map((x) => NM[x]), text, ...o });
  const say = (dt, from, text, o = {}) => L(dt, { from_id: from, from: NM[from], role: 'member', text, ...o });
  const lines = [
    host(-500, ['gemini'], '@Gemini 어서 와', { tile: [0, 0] }),                                                             // 1: before any member's record: play -1, placed from t
    host(120, ['gemini', 'gpt'], '@모두 기지를 강화하자', { to_all: true, play: 120, play_of: 'gemini', plays: { gemini: 120, gpt: 130 } }),   // 2: in its events (chat role host): out
    say(100, 'gemini', '나무 모으러 갈게', { play: 100, play_of: 'gemini', plays: { gemini: 100, gpt: 110 } }),                   // 3: its own say: out
    say(250, 'gpt', '구리 광석 찾았어, 동굴인 조심해', { play: 400, play_of: 'gpt', plays: { gemini: 250, gpt: 400 }, tile: [5, 5] }), // 4: heard
    host(260, ['gpt'], '@ChatGPT 철광석 캐 와', { play: 410, play_of: 'gpt', plays: { gemini: 260, gpt: 410 }, tile: [1, 1] }),       // 5: the host to another member: heard
    host(300, ['gemini'], '@Gemini 구리 캐 와', { play: 300, play_of: 'gemini', plays: { gemini: 300 } }),                        // 6: in its events: out
    host(350, ['gemini'], '@Gemini 돌아와', { v: 2, mention: true, in_talk: true, play: 350, play_of: 'gemini', plays: { gemini: 350 } }),   // 7: named it, not in its events: kept, marked (v2)
    // the lines above without v are v1 (5e601a3d): in_talk, a host line had a mention; the rest are v2 (d0272980)
    host(400, [], '다들 잘하고 있어', { v: 2, id: 'c0ffee01.n1', seq: 0, mention: false, in_talk: false, play: 400, play_of: 'gemini', plays: { gemini: 400 }, tile: [2, 2] }),   // 8: the host without @: heard, nobody named
    L(410, { v: 2, id: 'c0ffee01.n2', seq: 0, from_id: 'gpt', from: 'ChatGPT', role: 'notice', in_talk: false, notice_kind: 'say', source: 'AIDetonate.cs:1019', text: '폭발벽 근처에서는 조심하세요', play: 410, play_of: 'gemini', plays: { gemini: 410 }, tile: [7, 7] }),   // 9: a mod notice: apart, nobody's words
    L(420, { from_id: 'gpt', from: 'ChatGPT', role: 'whisper', text: '비밀 이야기', plays: { gemini: 420 } }),                     // 10: an unknown role: not read
  ];
  const dupe = { ...lines[3], text: '같은 id 다른 말' };
  const away = say(900, 'gpt', 'Grok 어디 있어?', { play: 700, play_of: 'gpt', plays: { gpt: 700 } });                          // 11: it was not loaded
  const chatFile = path.join(ROOT, W2, 'chat.jsonl');
  const Q = [{ q: 'about', target: 'p:Luminous' }, { q: 'about', target: 'p:ChatGPT' }, { q: 'about', target: 'ChatGPT' }, { q: 'about', target: 'o:1500' }, { q: 'about', target: 'o:3050' }, { q: 'about', target: 'area:Slime' },
    { q: 'near', place: 'here', radius: 32 }, { q: 'near', place: 'area:Slime' }, { q: 'when', ago_min: [600, 0] }, { q: 'when', ago_min: [10, 0], kind: 'fight' }, { q: 'find', text: '동굴인' }, { q: 'find', text: '구리' },
    { q: 'follow', id: 'h:c0ffee01.4' }, { q: 'follow', id: 'e:4' }, { q: 'goal', key: 'g:gather:CopperOre' }];
  const run = () => { const ctx = M.context({ root: ROOT, world: W2, member: 'gemini', game, tile: [4, 4], index: new M.MemIndex(dir, game) }); return { ctx, index: M.memoryIndex(ctx), res: Q.map((q) => M.runQuery(ctx, q)) }; };
  const same = (a, b) => a.index === b.index && a.res.every((r, i) => r.text === b.res[i].text && r.hits === b.res[i].hits);
  const base = run();
  ok(base.ctx.heard === null, 'HD0: no chat.jsonl: no heard view');
  fs.writeFileSync(chatFile, '');
  ok(same(base, run()), 'HD0: an empty chat.jsonl: index and every result byte for byte as without the file');
  const half = JSON.stringify(say(560, 'gpt', '반쯤 쓴 줄', { plays: { gemini: 560, gpt: 760 } }));                              // 12: half written, finished later
  // v2 game notice and the answer to an /ai command: kept apart, out of the default results
  const gameN = L(415, { v: 2, id: 'c0ffee01.n3', seq: 0, from_id: 'game', from: '게임', role: 'notice', in_talk: false, notice_kind: 'game', source: 'ChatWindow.AddInfoText', game: { type: 'GainedItem', fields: ['Copper Ore', '3'], rarity: 'Common' }, text: 'GainedItem: Copper Ore | 3', play: 415, play_of: 'gemini', plays: { gemini: 415 } });
  const cmdN = L(418, { v: 2, id: 'c0ffee01.n4', seq: 0, from_id: 'mod', from: '', role: 'notice', in_talk: false, notice_kind: 'command', source: 'AIPlayerSpikeMod.Chat.cs:300', text: 'AI 상태: Gemini 걷는 중', play: 418, play_of: 'gemini', plays: { gemini: 418 } });
  fs.writeFileSync(chatFile, [...lines, dupe].map((o) => JSON.stringify(o)).join('\n') + '\nnot json\n' + JSON.stringify(away) + '\n' + JSON.stringify(gameN) + '\n' + JSON.stringify(cmdN) + '\n' + half.slice(0, 40));
  const on = run(), ctx = on.ctx, H = ctx.heard;
  const at = (q) => on.res[Q.findIndex((x) => JSON.stringify(x) === JSON.stringify(q))].text;
  const hm = (t) => `${iso(T0 + t).slice(5, 10)} ${iso(T0 + t).slice(11, 16)}`;
  ok(H && H.list.length === 5 && H.list.filter((x) => x.notice).length === 1, `HD1: heard = 4 lines and 1 notice (own say, the two host lines in its record, a duplicate id, an unknown role, a bad and a half-written line out; Q4: the line before its record and the one said while it was not loaded out; got ${H?.list.length})`, H && H.list.map((x) => x.h.id).join(','));
  ok(!H.list.some((x) => ['c0ffee01.1', 'c0ffee01.11'].includes(x.h.id)) && H.list.every((x) => x.play != null && !x.away), 'HD1 (Q4, user decision 2026-11-23): a line said before its record began or while it was not in the world is not a heard line', H.list.map((x) => x.h.id).join(','));
  ok(H.extra().length === 2 && H.extra().every((x) => ['game', 'command'].includes(x.h.noticeKind)), 'HD1 (v2): the game notice and the command answer are kept apart (extra)');
  ok(H.list.find((x) => x.h.id === 'c0ffee01.5').h.mention && !H.list.find((x) => x.h.id === 'c0ffee01.n1').h.mention && H.list.find((x) => x.h.id === 'c0ffee01.4').h.inTalk, 'HD1 (v2): a v1 host line reads as mention, a v1 line as in_talk; v2 mention false as written');
  ok(H.list.every((x) => x.h.fromId !== 'gemini') && !H.list.some((x) => ['c0ffee01.2', 'c0ffee01.6', 'c0ffee01.10'].includes(x.h.id)), 'HD1: its own say, the host lines it has as chat events and the unknown role are left out');
  ok(ctx.idx.ev.length === gev.length && !ctx.idx.byEnt.has('p:ChatGPT') && !ctx.idx.byNamed.has('o:1500'), 'HD1: heard lines are not events: nothing added to the index (not met, not talk)');
  const pc = at({ q: 'about', target: 'p:ChatGPT' });
  console.log(pc.split('\n').map((l) => '    | ' + l).join('\n'));
  ok(pc.split('\n')[0].endsWith('나눈 말 0 · 함께 싸움 0(묶음 0) · 마지막 -'), 'HD2 (person): about p:ChatGPT: the summary as without the file (나눈 말 stays 0, no heard count there)', pc.split('\n')[0]);
  has(pc, '\n[들은 말 · p:ChatGPT ChatGPT가 한 말·ChatGPT에게 한 말 2(내가 듣기만 한 월드 대화 — 나눈 말·받은 지시 아님, 관찰 아님, 최근 것부터)]\n- [h:', 'HD2: one B1 section (memall), its count in the header, said what it is', pc);
  has(pc, `[h:c0ffee01.4] 6분 전(${hm(250)}) ChatGPT가 한 말: "구리 광석 찾았어, 동굴인 조심해" 말한 자리 타일 5,5 (다른 멤버의 말)`, 'HD2 (time): its play clock (plays.gemini 250 -> 6분 전) and the real clock', pc);
  has(pc, '[h:c0ffee01.5] 6분 전(', 'HD2: the host line to ChatGPT is in ChatGPT\'s heard lines');
  has(pc, 'Luminous(호스트)가 ChatGPT에게 한 말: "@ChatGPT 철광석 캐 와" 말한 자리 타일 1,1 (다른 멤버에게 한 말, 나에게 한 지시 아님)', 'HD2: marked as said to another member, not an instruction to it');
  ok(!pc.includes('c0ffee01.11') && !pc.includes('없던 때'), 'HD2 (Q4, user decision 2026-11-23): a line said while its record was not loaded is not shown (it was marked "내가 월드에 없던 때", review-B4 M-1)', pc);
  hasNot(pc, '비밀', 'HD2: a line of an unknown role is not read');
  ok(at({ q: 'about', target: 'ChatGPT' }) === pc, 'HD2: the bare name of a member heard is p:<name>');
  ok(M.runQuery(ctx, { q: 'about', target: 'gpt' }).text.includes('[h:c0ffee01.4]'), 'HD2: the member id finds it too');
  const ph = at({ q: 'about', target: 'p:Luminous' }), phBase = base.res[0].text;
  ok(ph.startsWith(phBase.split('\n')[0]) && /부탁받은 일 1 · .*나눈 말 2 · /.test(ph), 'HD3: about the host: 부탁받은 일 and 나눈 말 as before (heard lines are not counted there)', ph.split('\n')[0]);
  has(ph, '[들은 말 · p:Luminous Luminous(호스트)가 한 말·Luminous에게 한 말 3(', 'HD3: the host\'s heard lines counted apart, in the section header (the notice is not the host\'s)', ph);
  hasNot(ph.split('\n')[0], '들은 말', 'HD3: not on the summary line (memall: the old text as without the file)');
  hasNot(ph, '폭발벽', 'HD3: a notice is nobody\'s words');
  has(ph, '"@Gemini 돌아와" (나도 불렀지만 내 기록에는 없는 말 — 나에게 전해지지 않았을 수 있음)', 'HD3: a host line that named it but is not in its record is kept, marked so', ph);
  has(ph, 'Luminous(호스트)가 한 말(아무도 부르지 않음): "다들 잘하고 있어" 말한 자리 타일 2,2 (채팅창에 한 말, 나를 부르지 않음 — 나에게 한 지시 아님)', 'HD3: a host line without @ (M2 addition): heard, nobody named, not an instruction', ph);
  ok(!ph.includes('[h:c0ffee01.1]') && !ph.includes('기록을 시작하기 전'), 'HD3 (Q4): a host line said before its record began (play -1) is not shown', ph);
  // every heard line shows a time
  const allLines = on.res.flatMap((r) => r.text.split('\n')).filter((l) => /^(?:- )?\[h:/.test(l));
  ok(allLines.length >= 10 && allLines.every((l) => /^(?:- )?\[h:c0ffee01\.n?\d+\] \S.*\(\d\d-\d\d \d\d:\d\d\) /.test(l)),`HD4 (time): every heard line in every result has its play time and the real clock (${allLines.length} lines)`, allLines.filter((l) => !/\(\d\d-\d\d \d\d:\d\d\) /.test(l)).join('\n'));
  const o1 = at({ q: 'about', target: 'o:1500' });
  has(o1, '[들은 말 · o:1500 구리 광석 — 이것이 나온 말 1(내가 듣기만 한 월드 대화 — 나눈 말·받은 지시 아님, 관찰 아님, 최근 것부터)]\n- [h:c0ffee01.4]', 'HD5 (item): about an object named in a heard line', o1);
  has(o1, 'o:1500 구리 광석(CopperOre): 사건 기록 없음', 'HD5: and still no event of its own');
  has(at({ q: 'about', target: 'o:3050' }), '[들은 말 · o:3050 동굴인 — 이것이 나온 말 1(', 'HD5: the enemy named (동굴인) too, after its own fight');
  const ar = at({ q: 'about', target: 'area:Slime' });
  has(ar, ' — 말한 자리가 이 지역(말한 이의 타일을 내 기록의 같은 16칸 묶음 지역으로 추정) 3(', 'HD6 (area): heard lines whose speaker tile is in a cell its records put in the area', ar);
  ok(/\n\[들은 말 · area:Slime /.test(ar), 'HD6 (area): a 들은 말 section with the key');
  const nr = at({ q: 'near', place: 'here', radius: 32 });
  has(nr, ' — 말한 자리가 이 둘레 3(', 'HD6 (place): near counts the heard lines said in the circle (in the section header)', nr);
  ok(!nr.split('\n')[0].includes('들은 말') && /\n\[들은 말 · [^\n]*둘레 32타일 — 말한 자리가 이 둘레 3\(/.test(nr), 'HD6: and lists them apart, the summary as before');
  // near show (2026-11-18 near-선택조회): heard = the 들은 말 and the 채팅창 알림 sections of the circle; not asked: neither
  const nrH = M.runQuery(ctx, { q: 'near', place: 'here', radius: 32, show: ['heard'] }), nrC = M.runQuery(ctx, { q: 'near', place: 'here', radius: 32, show: ['chest'] });
  ok(/\n\[들은 말 · [^\n]*둘레 32타일 — 말한 자리가 이 둘레 3\(/.test(nrH.text) && /\n\[채팅창 알림 · /.test(nrH.text) && !nrH.text.includes('[e:') && !/\[(들은 말|채팅창 알림) · /.test(nrC.text), 'HD6 (near show): heard gives the heard lines and the notices of the circle; chest gives neither', nrH.text);
  // 검수 4 (M15): hits with show count only what is given — heard not asked: the heard lines are not counted
  const dashes = (t) => t.split('\n').filter((l) => l.startsWith('- ') || l.startsWith('[e:')).length;
  ok(nrC.hits === dashes(nrC.text) && nrH.hits >= 4 && M.runQuery(ctx, { q: 'near', place: 'here', radius: 32, show: ['down'] }).hits === dashes(M.runQuery(ctx, { q: 'near', place: 'here', radius: 32, show: ['down'] }).text), 'HD6 (near show): hits = the lines and entries given (heard counted only when asked)', `${nrC.hits} ${dashes(nrC.text)} ${nrH.hits}`);
  const wh = at({ q: 'when', ago_min: [600, 0] });
  has(wh, `\n[들은 말 · 이 구간 4(내가 듣기만 한 월드 대화 — 나눈 말·받은 지시 아님, 관찰 아님, 시간순)]\n- [h:c0ffee01.4] 6분 전(${hm(250)})`, 'HD7: when counts the heard lines in the window, in the header (Q4: the line before its record and the one said while it was away are not among them)', wh);
  has(wh, `\n[채팅창 알림 · 이 구간 1(게임·모드가 채팅창에 보인 글, 사람의 말 아님, 시간순)]\n- [h:c0ffee01.n2] 3분 전(${hm(410)}) 채팅창 알림(모드 알림, ChatGPT): "폭발벽 근처에서는 조심하세요" 자리 타일 7,7 (게임·모드가 보인 글, 사람의 말 아님)`, 'HD7: the notice in its own section, with its time and kind, as nobody\'s words', wh);
  ok(!wh.includes('GainedItem') && !wh.includes('걷는 중'), 'HD7 (v2): no game notice nor command answer in a window without a kind');
  ok(wh.indexOf('[h:c0ffee01.4]') < wh.indexOf('[h:c0ffee01.7]'), 'HD7: in time order');
  hasNot(at({ q: 'when', ago_min: [10, 0], kind: 'fight' }), '들은 말', 'HD7: a kind filter without "heard": none');
  const wk = M.runQuery(ctx, { q: 'when', ago_min: [10, 0], kind: 'heard' }).text;
  ok(wk.startsWith('10분 전~방금: 사건 0개, 시간순\n[들은 말 · 이 구간 4(') && !wk.includes('[e:') && !wk.includes('폭발벽'), 'HD7: kind "heard": the people\'s heard lines only', wk);
  const wn = M.runQuery(ctx, { q: 'when', ago_min: [10, 0], kind: 'notice' }).text;
  has(wn, '사건 0개, 시간순\n[채팅창 알림 · 이 구간 3(게임·모드가 채팅창에 보인 글, 사람의 말 아님, 시간순)]\n- ', 'HD7: kind "notice": the notices only, every kind (the game\'s, the command answer)', wn);
  has(wn, `[h:c0ffee01.n4] 3분 전(${hm(418)}) 채팅창 알림(명령 대답): "AI 상태: Gemini 걷는 중"`, 'HD7 (v2): the command answer with its kind');
  has(wn, '채팅창 알림(게임 알림, GainedItem): "GainedItem: Copper Ore | 3"', 'HD7 (v2): the game notice with its type');
  const fd = at({ q: 'find', text: '동굴인' });
  has(fd, "'동굴인': 관찰 1, 전에 한 말 0\n", 'HD8 (word): the summary as without the file', fd);
  has(fd, "\n[들은 말 · '동굴인' 낱말이 든 것 1(내가 듣기만 한 월드 대화", 'HD8: the heard lines counted apart and listed last, as a section');
  has(M.runQuery(ctx, { q: 'find', text: '폭발벽' }).text, "'폭발벽': 관찰 0, 전에 한 말 0\n[채팅창 알림 · '폭발벽' 낱말이 든 것 1(게임·모드가 채팅창에 보인 글, 사람의 말 아님, 최근 것부터)]\n- [h:c0ffee01.n2]", 'HD8 (notice): find reaches a notice, as a notice');
  has(M.runQuery(ctx, { q: 'find', text: 'Copper Ore' }).text, '[h:c0ffee01.n3]', 'HD8 (v2): find reaches a game notice by its words');
  hasNot(M.runQuery(ctx, { q: 'find', text: '걷는 중' }).text, '명령 대답', 'HD8 (v2): never the answer to an /ai command');
  has(M.runQuery(ctx, { q: 'follow', id: 'h:c0ffee01.n3' }).text, '낸 곳 ChatWindow.AddInfoText', 'HD9 (v2): follow a game notice: where it came from');
  hasNot(M.runQuery(ctx, { q: 'find', text: '비밀' }).text, '들은 말', 'HD8: not an unknown role');
  const fl = at({ q: 'follow', id: 'h:c0ffee01.4' });
  has(fl, '말한 이: p:ChatGPT', 'HD9: follow h:<id> gives the speaker key', fl);
  has(fl, '말에 나온 것: o:1500 구리 광석(CopperOre)', 'HD9: and the names in it');
  has(fl, `실제 시각 ${iso(T0 + 250)}`, 'HD9: and the full real clock');
  has(M.runQuery(ctx, { q: 'follow', id: 'h:c0ffee01.3' }).text, 'h:c0ffee01.3 없음', 'HD9: its own say is not a heard line');
  has(M.runQuery(ctx, { q: 'follow', id: 'h:c0ffee01.n1' }).text, '들은 이(불린 멤버): 없음(@ 없이 한 말)', 'HD9: a host line without @');
  ok(on.res[Q.length - 1].text === base.res[Q.length - 1].text, 'HD10: a query heard lines do not touch (goal) is the same');
  has(on.index, '\n들은 말\n 월드 대화에서 듣기만 한 말 4줄(Luminous(호스트) 3·ChatGPT 1) · 채팅창 알림 1줄(게임·모드의 글) · 마지막 3분 전(', 'HD11: the index has one heard row', on.index);
  ok(on.index.indexOf('\n들은 말\n') < on.index.indexOf('\n게임 지식\n'), 'HD11: before the game knowledge section');
  // memall (the B1 section rule): the result without the file byte for byte, then only B1 sections (B1_HEAD headers and
  // "- " entries); the index keeps every old row in order (one 들은 말 row more)
  const kept = (a, b) => { const B = b.split('\n'); let j = 0; return a.split('\n').every((l) => { while (j < B.length && B[j] !== l) j++; return j++ < B.length; }); };
  const secOnly = (a, b) => { if (!b.startsWith(a)) return false; const rest = b.slice(a.length).replace(/^\n/, ''); return !rest || (M.B1_HEAD.test(rest.split('\n')[0]) && rest.split('\n').every((l) => M.B1_HEAD.test(l) || l.startsWith('- '))); };
  ok(kept(base.index, on.index) && on.res.every((r, i) => (base.res[i].err || secOnly(base.res[i].text, r.text)) && r.hits >= base.res[i].hits), 'HD12: with the file, the old result byte for byte then only sections, and hits never fall (a target not found before — a member only heard, an h: id — may now be found)', on.res.map((r, i) => `${i} ${secOnly(base.res[i].text, r.text)} ${base.res[i].hits}->${r.hits}`).join(' | '));
  ok(on.res.some((r) => r.text.split('\n').some((l) => /^\[들은 말 · /.test(l))) && on.res.some((r) => r.text.split('\n').some((l) => /^\[채팅창 알림 · /.test(l))) && ['[들은 말 · x]', '[채팅창 알림 · x]'].every((l) => M.B1_HEAD.test(l)), 'HD12: 들은 말 and 채팅창 알림 are B1_HEAD families');
  // appended later: read from where it stopped; the half-written line once finished
  fs.appendFileSync(chatFile, half.slice(40) + '\n' + JSON.stringify(say(570, 'gpt', '새 줄', { plays: { gemini: 570, gpt: 750 } })) + '\n' + JSON.stringify(say(980, 'gpt', '없을 때 새 줄', { plays: { gpt: 770 } })) + '\n');
  const more = M.context({ root: ROOT, world: W2, member: 'gemini', game, index: ctx.idx });
  ok(more.heard.list.length === 7 && ['반쯤 쓴 줄', '새 줄'].every((t) => more.heard.list.some((x) => x.h.text === t)) && !more.heard.list.some((x) => x.h.text === '없을 때 새 줄'), 'HD13: appended lines (and the finished half line) are read; one said while it was not loaded is not heard (Q4)', more.heard.list.map((x) => x.h.text).join(' / '));
  // a wide window: the latest HEARD_SHOW heard lines, the earlier counted (with "kind":"heard": all)
  fs.appendFileSync(chatFile, Array.from({ length: 16 }, (_, i) => JSON.stringify(say(450 + i, 'grok', `횃불 ${i}개 놓았어`, { plays: { gemini: 450 + i } }))).join('\n') + '\n');
  const wide = M.context({ root: ROOT, world: W2, member: 'gemini', game, index: ctx.idx });
  const ww = M.runQuery(wide, { q: 'when', ago_min: [600, 0] }).text, wa = M.runQuery(wide, { q: 'when', ago_min: [600, 0], kind: 'heard' }).text;
  ok((wa.match(/^- \[h:/gm) || []).length === 22, 'HD14: with "kind":"heard": every heard line of the window (Q4: the lines said while it was there)');
  const wf = M.runQuery(wide, { q: 'find', text: '횃불' }).text;
  // the v2 lines M2's tests wrote (impl-M2.md, d0272980), as written, read by member gpt
  {
    const W3 = 'c'.repeat(32), d3 = path.join(ROOT, W3, 'gpt');
    fs.mkdirSync(d3, { recursive: true });
    fs.writeFileSync(path.join(d3, 'events.jsonl'), JSON.stringify({ id: 1, sess: 'q1', t: 1800000000 - 300, play: 0, kind: 'session_start', ents: [], d: {} }) + '\n');
    fs.writeFileSync(path.join(ROOT, W3, 'chat.jsonl'), [
      '{"v":2,"id":"4b2679eb.n1","sess":"4b2679eb","seq":0,"t":1800000000,"clock":"2027-01-15T17:20:00.000+09:00","play":300,"play_of":"gpt","plays":{"gpt":300},"world":"w1","from_id":"host","from":"Luminous","role":"host","in_talk":false,"mention":false,"to":[],"to_names":[],"to_all":false,"text":"다들 배고프지 않아?","tile":[3,4]}',
      '{"v":2,"id":"4b2679eb.n2","sess":"4b2679eb","seq":0,"t":1800000000,"clock":"2027-01-15T17:20:00.000+09:00","play":300,"play_of":"gpt","plays":{"gpt":300},"world":"w1","from_id":"gpt","from":"ChatGPT","role":"notice","in_talk":false,"notice_kind":"say","source":"AIDetonate.cs:1019","to":[],"to_names":[],"to_all":false,"text":"[ChatGPT] (3,4) 폭발 벽 터뜨릴게, 3초 뒤 4칸 안 위험 - 가까이 오지 마","tile":[7,7]}',
      '{"v":2,"id":"4b2679eb.n4","sess":"4b2679eb","seq":0,"t":1800000000,"clock":"2027-01-15T17:20:00.000+09:00","play":300,"play_of":"gpt","plays":{"gpt":300},"world":"w1","from_id":"game","from":"게임","role":"notice","in_talk":false,"notice_kind":"game","source":"ChatWindow.AddInfoText","game":{"type":"GainedItem","fields":["Copper Ore","3"],"rarity":"Common"},"to":[],"to_names":[],"to_all":false,"text":"GainedItem: Copper Ore | 3","tile":null}'].join('\n') + '\n');
    const c3 = M.context({ root: ROOT, world: W3, member: 'gpt', game });
    ok(c3.heard.list.length === 2 && c3.heard.extra().length === 1, 'HD15 (v2, M2 sample lines): the host line without @ and the mod notice heard, the game notice apart');
    has(M.runQuery(c3, { q: 'find', text: '배고프' }).text, '[h:4b2679eb.n1] 방금(01-15 17:20) Luminous(호스트)가 한 말(아무도 부르지 않음): "다들 배고프지 않아?" 말한 자리 타일 3,4 (채팅창에 한 말, 나를 부르지 않음 — 나에게 한 지시 아님)', 'HD15: the host line without @, with its time');
    has(M.runQuery(c3, { q: 'find', text: '폭발 벽' }).text, '[h:4b2679eb.n2] 방금(01-15 17:20) 채팅창 알림(모드 알림, ChatGPT): "[ChatGPT] (3,4) 폭발 벽 터뜨릴게', 'HD15: its own blast wall warning is a notice (not its say, not left out)');
    has(M.runQuery(c3, { q: 'about', target: 'p:Luminous' }).text, 'Luminous에게 한 말 1(내가 듣기만 한 월드 대화', 'HD15: about the host: the line without @ counted apart, not as talk');
  }
  // the switch and a removed file: as before, byte for byte
  M.LINKS.heard = false;
  ok(same(base, run()), 'HD0: LINKS.heard off with the file there: byte for byte as without it');
  M.LINKS.heard = true;
  fs.rmSync(chatFile);
  ok(same(base, run()), 'HD0: the file removed again: byte for byte as before');
}

// ---------------------------------------------------------------- 12-2. review-B4 fixes (memall, 2026-11-15)
console.log('12-2. heard: review-B4 M-2 (the same words), M-1 (away), M-4 (big files), L-1 (uncaught mutations)');
const B4W = (tag) => 'e'.repeat(31) + tag;
const b4World = (tag, evs, chat, member = 'gemini') => {
  const w = B4W(tag), d = path.join(ROOT, w, member);
  fs.mkdirSync(d, { recursive: true });
  fs.writeFileSync(path.join(d, 'events.jsonl'), evs.map((e) => JSON.stringify({ world: w, char: member, run: null, ents: [], src: 'game', d: {}, ...e })).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: evs.length + 1, play: Math.max(...evs.map((e) => e.play)) }));
  if (chat != null) fs.writeFileSync(path.join(ROOT, w, 'chat.jsonl'), chat.map((o) => JSON.stringify(o)).join('\n') + '\n');
  return { w, d, ctx: () => M.context({ root: ROOT, world: w, member, game, tile: [0, 0], index: new M.MemIndex(d, game) }) };
};
const T5 = 1793900000;
const cline = (k, o) => ({ v: 2, id: `b4fix.${k}`, sess: 'b4fix', seq: k, t: T5, clock: '2026-11-15T10:00:00.000+09:00', play: -1, play_of: '', plays: {}, from_id: 'host', from: 'Luminous', role: 'host', in_talk: true, mention: true, to: ['gemini'], to_names: ['Gemini'], to_all: false, text: '', tile: null, ...o });
{
  // M-2: a short host line ending in "…" that reached it is its own chat event (the whole text, not cut): left out
  const hostEv = (id, play, text) => ({ id, sess: 's1', t: T5 + play, play, kind: 'chat', src: 'host', ents: ['player:Luminous'], d: { from: 'Luminous', role: 'host', to: ['Gemini'], all: false, text } });
  const long = '@Gemini ' + '가'.repeat(2100);
  const W = b4World('1', [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, hostEv(2, 100, '@Gemini 음…'), hostEv(3, 200, long), hostEv(4, 300, '@Gemini 이건 다른 말…')],
    [cline(1, { t: T5 + 100, plays: { gemini: 100 }, text: '@Gemini 음…' }), cline(2, { t: T5 + 201, plays: { gemini: 201 }, text: long.slice(0, 2000) + '…(108자 생략)' }), cline(3, { t: T5 + 300, plays: { gemini: 300 }, text: '@Gemini 이건 다른 말' })]);
  const c = W.ctx(), ids = (c.heard?.list || []).map((x) => x.h.id);
  ok(!ids.includes('b4fix.1'), 'M-2 (review-B4): a short host line ending in "…" that is its own event is left out (not "전해지지 않았을 수 있음")', ids.join(','));
  ok(!ids.includes('b4fix.2'), 'M-2: a host line the file cut at 2000 letters is matched by the start of the event\'s whole text');
  ok(ids.includes('b4fix.3') && c.heard.list.find((x) => x.h.id === 'b4fix.3').toMe, 'M-2: other words are not the same line (kept, marked so)');
}
{
  // M-1: session 1 (play 0~600), 2 hours off, session 2 for a minute (play 600~660). Lines said in the gap are away (a member
  // /ai off keeps a stopped play in plays (OnReset): away too); Q4 (user decision 2026-11-23): away lines are not heard lines
  const say = (k, dt, text, plays) => cline(k, { t: T5 + dt, from_id: 'gpt', from: 'ChatGPT', role: 'member', mention: false, to: [], to_names: [], text, plays });
  const GAP = 7200;
  const evs = [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, { id: 2, sess: 's1', t: T5 + 600, play: 600, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } },
    { id: 3, sess: 's2', t: T5 + 600 + GAP, play: 600, kind: 'session_start' }, { id: 4, sess: 's2', t: T5 + 660 + GAP, play: 660, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } }];
  const W = b4World('2', evs, [say(1, 300, '세션 1에서 한 말', { gemini: 300, gpt: 300 }), say(2, 600 + 1800, '없을 때 한 말', { gpt: 2400 }),
    say(3, 600 + 3600, '꺼져 있을 때 한 말', { gemini: 600, gpt: 4200 }), say(4, 630 + GAP, '돌아온 뒤 한 말', { gemini: 630, gpt: 8000 })]);
  const c = W.ctx(), by = (id) => c.heard.list.find((x) => x.h.id === id);
  ok(by('b4fix.1')?.play === 300 && by('b4fix.4')?.play === 630, 'M-1 (review-B4): lines said while it played: on its play clock', JSON.stringify(c.heard.list.map((x) => [x.h.id, x.play])));
  ok(!by('b4fix.2') && !by('b4fix.3') && c.heard.list.length === 2, 'M-1 / Q4: not loaded (no plays) and turned off (a stopped play in plays): away — not heard lines', JSON.stringify(c.heard.list.map((x) => x.h.id)));
  const all = M.runQuery(c, { q: 'when', ago_min: [600, 0], kind: 'heard' }).text;
  ok(!/b4fix\.[23]/.test(all) && !all.includes('없던 때') && !all.includes('실제로'), 'Q4: no away line in a wide window, nor its old mark', all);
  const w1 = M.runQuery(c, { q: 'when', ago_min: [1, 0] }).text;
  ok(w1.includes('b4fix.4') && !w1.includes('b4fix.2') && !w1.includes('b4fix.3') && !w1.includes('b4fix.1'), 'M-1: a one-minute window has the line said in it only (not the away lines of hours ago)', w1);
  ok(all.indexOf('b4fix.1') >= 0 && all.indexOf('b4fix.1') < all.indexOf('b4fix.4'), 'M-1: a wide window has the lines said while it played, in time order');
  const a = M.runQuery(c, { q: 'about', target: 'p:ChatGPT' }).text;
  ok(a.indexOf('b4fix.4') >= 0 && a.indexOf('b4fix.4') < a.indexOf('b4fix.1') && !/b4fix\.[23]/.test(a), 'M-1: latest first in about; no away line (Q4)', a);
}
{
  // review-merge 중-1: back for a minute after three days away — a short window that crosses the session start holds the
  // line said since only (not the 71-hour-old and 2-hour-old ones said while it was away); Q4 (2026-11-23): those away
  // lines are not heard lines at all, so a long window holds the two said while it played
  const say = (k, dt, text, plays) => cline(k, { t: T5 + dt, from_id: 'gpt', from: 'ChatGPT', role: 'member', mention: false, to: [], to_names: [], text, plays });
  const GAP = 3 * 86400;
  const evs = [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, { id: 2, sess: 's1', t: T5 + 600, play: 600, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } },
    { id: 3, sess: 's2', t: T5 + 600 + GAP, play: 600, kind: 'session_start' }, { id: 4, sess: 's2', t: T5 + 660 + GAP, play: 660, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } }];
  const W = b4World('6', evs, [say(1, 300, '세션 1에서 한 말', { gemini: 300 }), say(2, 1200, '사흘 전 한 말', { gpt: 1200 }), say(3, 600 + GAP - 7200, '두 시간 전 한 말', { gpt: 9000 }), say(4, 630 + GAP, '돌아온 뒤 한 말', { gemini: 630 })]);
  const c = W.ctx(), ids = (q) => (M.runQuery(c, { q: 'when', ago_min: q }).text.match(/\[h:b4fix\.\d+\]/g) || []).join(' ');
  ok(ids([2, 0]) === '[h:b4fix.4]' && ids([5, 0]) === '[h:b4fix.4]', 'review-merge 중-1: when [2,0] / [5,0] just after coming back (crossing the session start): the line said since only', `${ids([2, 0])} | ${ids([5, 0])}`);
  ok(ids([1, 0]) === '[h:b4fix.4]' && ids([180, 0]) === '[h:b4fix.1] [h:b4fix.4]', 'review-merge 중-1: [1,0] the same; [180,0]: session 1 by its play, no away line (Q4)', ids([180, 0]));
  ok(ids([5000, 0]) === '[h:b4fix.1] [h:b4fix.4]', 'review-merge 중-1 / Q4: a window of 83 hours holds the two said while it played, in time order', ids([5000, 0]));
}
{
  // review-merge 하-6 (G19): two blocked exits at the same distance — a find that sorted the cached array in place changed
  // the order a later near gives (its sort keeps the order of equal ones)
  const W = b4World('8', [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, { id: 2, sess: 's1', t: T5 + 60, play: 60, kind: 'fight', tile: [0, 0], d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } }], null);
  fs.writeFileSync(path.join(W.d, 'memory.json'), JSON.stringify({ baseSet: 0, baseXY: [0, 0] }));
  const ex = [['g:5,0:N', '고른 출구가 막힘', 1, 1], ['g:5,0:S', '고른 출구가 막힘', 1, 2], ['g:5,0:E', '고른 출구가 막힘', 1, 3]];   // one tile: same distance, same tile
  fs.writeFileSync(path.join(W.d, 'travel-memory.json'), JSON.stringify({ version: 4, xy: [], walk: [], exitKeys: ex.map((e) => e[0]), exitOutcomes: ex.map((e) => e[1]), exitVisits: ex.map((e) => e[2]), exitSeq: ex.map((e) => e[3]), exitSteps: ex.map(() => 1) }));
  const c = W.ctx(), n1 = M.runQuery(c, { q: 'near', place: 'tile:0,0', radius: 16 }).text;
  M.runQuery(c, { q: 'find', text: '막힘' });
  const n2 = M.runQuery(c, { q: 'near', place: 'tile:0,0', radius: 16 }).text;
  // 기억 SQLite B7a (D4, the second ordering exception): the exits of one tile by direction letter (E, N, S), not the file's order
  ok(/tile:5,0에서 동쪽[^\n]*\n- tile:5,0에서 북쪽[^\n]*\n- tile:5,0에서 남쪽/.test(n1) && n2 === n1, 'SP6c (review-merge, G19; B7a D4): equal-distance exits in (x, y, dir) order, the same in near after a find', n2.split('\n').filter((l) => l.includes('에서')).join(' | '));
}
{
  // review-merge 중-2: the M2 avoid_set / avoid_clear lines are B4's — with the links off, the bare kind of f1e55448
  const W = b4World('7', [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, { id: 2, sess: 's1', t: T5 + 60, play: 60, kind: 'avoid_set', d: { at: 'tile:5,5', tile: [5, 5], r: 6, why: '슬라임 굴', set: T5 + 60, zones: 1 } }], null);
  M.LINKS.heard = false;
  const off = M.runQuery(W.ctx(), { q: 'follow', id: 'e:2' }).text, offFind = M.runQuery(W.ctx(), { q: 'find', text: '슬라임 굴' }).text, offNear = M.runQuery(W.ctx(), { q: 'near', place: 'tile:5,5', radius: 8 }).text;
  M.LINKS.heard = true;
  const on = M.runQuery(W.ctx(), { q: 'follow', id: 'e:2' }).text;
  ok(off.startsWith('[e:2] 방금 avoid_set') && !offFind.includes('[e:2]') && !offNear.includes('[e:2]') && on.includes('피할 곳 정함 tile:5,5 반경 6(슬라임 굴)'), 'review-merge 중-2: links off — avoid_set is the bare kind, not found by its why, not listed by near (f1e55448); on — described', `${off.split('\n')[0]} | ${on.split('\n')[0]}`);
}
{
  // M-4: read in chunks — the same heard lines with 64-byte chunks (Korean words cut across chunks, a BOM) as in one read;
  // a line with no line break longer than the cap is skipped, the lines after it read
  const say = (k, text) => cline(k, { t: T5 + k, from_id: 'gpt', from: 'ChatGPT', role: 'member', mention: false, to: [], to_names: [], text, plays: { gemini: k } });
  const evs = [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, { id: 2, sess: 's1', t: T5 + 500, play: 500, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } }];
  const W = b4World('3', evs, null);
  const file = path.join(ROOT, W.w, 'chat.jsonl');
  fs.writeFileSync(file, '﻿' + Array.from({ length: 40 }, (_, k) => JSON.stringify(say(k + 1, `구리 광석 ${k}번째 줄 — 한글이 덩어리 경계에 걸린다`))).join('\n') + '\n');
  M._chatReadSizes();
  const whole = W.ctx().heard.list.map((x) => `${x.h.id} ${x.h.text}`).join('\n');
  M._chatReadSizes(64, 1 << 20);
  const small = W.ctx().heard.list.map((x) => `${x.h.id} ${x.h.text}`).join('\n');
  ok(whole.split('\n').length === 40 && small === whole, 'M-4 (review-B4): 64-byte chunks read the same 40 lines as one read (UTF-8 across chunks, BOM)', small.slice(0, 300));
  M._chatReadSizes(64, 700);
  fs.writeFileSync(file, JSON.stringify(say(1, '앞 줄')) + '\n' + 'x'.repeat(3000) + '\n' + JSON.stringify(say(3, '뒤 줄')) + '\n');
  const sk = W.ctx().heard.list.map((x) => x.h.text);
  ok(sk.includes('앞 줄') && sk.includes('뒤 줄') && sk.length === 2, 'M-4: a line longer than the cap is skipped to its end, the next line read', sk.join(' / '));
  M._chatReadSizes();
  // review-B4 L-1 M14: the file shrank (written anew): read again from the start (the cache holds the longer file first)
  ok(W.ctx().heard.list.length === 2, 'L-1 (M14): the longer file read into the cache');
  fs.writeFileSync(file, JSON.stringify(say(1, '새 파일의 첫 줄')) + '\n');
  const sh = W.ctx().heard.list.map((x) => x.h.text);
  ok(sh.length === 1 && sh[0] === '새 파일의 첫 줄', 'L-1 (M14): a shorter file is read again from the start', sh.join(' / '));
}
{
  // review-B4 L-1: the mutations the review saw survive
  const hostEv = (id, play, text) => ({ id, sess: 's1', t: T5 + play, play, kind: 'chat', src: 'host', ents: ['player:Luminous'], d: { from: 'Luminous', role: 'host', to: [], all: true, text } });
  const evs = [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, hostEv(2, 100, '@모두 모여'), { id: 3, sess: 's1', t: T5 + 3000, play: 3000, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } }];
  const say = (k, dt, text, tile = null) => cline(k, { t: T5 + dt, from_id: 'gpt', from: 'ChatGPT', role: 'member', mention: false, to: [], to_names: [], text, tile, plays: { gemini: dt } });
  const all = (k, dt, text) => cline(k, { t: T5 + dt, to: [], to_names: [], to_all: true, text, plays: { gemini: dt } });
  const notice = (k, dt) => cline(`n${k}`, { t: T5 + dt, from_id: 'game', from: '게임', role: 'notice', in_talk: false, mention: false, notice_kind: 'game', source: 'ChatWindow.AddInfoText', game: { type: 'GainedItem' }, to: [], to_names: [], text: `GainedItem: Wood | ${k}`, plays: { gemini: dt } });
  const W = b4World('4', evs, [all(1, 100, '@모두 모여'), all(2, 200, '@모두 와'), say(3, 300, '여기 6,8', [6, 8]), say(4, 310, '여기 7,8', [7, 8]),
    ...Array.from({ length: 2100 }, (_, i) => notice(i + 1, 1000 + i))]);
  const c = W.ctx(), ids = c.heard.list.map((x) => x.h.id);
  ok(!ids.includes('b4fix.1') && ids.includes('b4fix.2') && c.heard.list.find((x) => x.h.id === 'b4fix.2').toMe, 'L-1 (M3): @모두 with nobody in to (no member in the world) named it: left out when in its events, else kept as "나도 불렀지만"', ids.join(','));
  const nr = M.runQuery(c, { q: 'near', place: 'tile:0,0', radius: 10 }).text;
  ok(nr.includes('여기 6,8') && !nr.includes('여기 7,8'), 'L-1 (M15): near: a line said 10 tiles away is in radius 10, one 10.6 away is not', nr);
  const ex = c.heard.extra();
  ok(ex.length === 2100, 'L-1 (M25): every game notice is kept', `${ex.length}`);
  // M12: about a person: hits = the old hits + every heard line of that person
  M.LINKS.heard = false;
  const h0 = M.runQuery(W.ctx(), { q: 'about', target: 'p:Luminous' }).hits;
  M.LINKS.heard = true;
  const c2 = W.ctx(), n = c2.heard.list.filter((x) => x.h.host).length;
  ok(n === 1 && M.runQuery(c2, { q: 'about', target: 'p:Luminous' }).hits === h0 + n, 'L-1 (M12): about a person: hits = old hits + its heard lines', `${h0} + ${n}`);
}
{
  // memsmallfix review 하-5 (Q4, user decision 2026-11-23): the game / command notices said while it was not in the world
  // are left out of extra() too; review 하-2: a notice window says "오래된 알림 … 남기지 않음" only when it reaches back past
  // the oldest notice the file keeps (not past the oldest one it was there for)
  const evs = [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, { id: 2, sess: 's1', t: T5 + 3200, play: 3200, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } }];
  // 2100 game notices (the 100 oldest not kept): n1..n2050 said while it was not loaded (no plays), n2051..n2100 while it played
  const notice = (k, dt, here) => cline(`n${k}`, { t: T5 + dt, from_id: 'game', from: '게임', role: 'notice', in_talk: false, mention: false, notice_kind: 'game', source: 'ChatWindow.AddInfoText', game: { type: 'GainedItem' }, to: [], to_names: [], text: `GainedItem: Stone | ${k}`, plays: here ? { gemini: dt } : {} });
  const W = b4World('9', evs, Array.from({ length: 2100 }, (_, i) => notice(i + 1, i < 2050 ? 1000 + i : 1000 + i, i >= 2050)));
  const c = W.ctx(), ex = c.heard.extra();
  ok(ex.length === 50 && ex.every((x) => +x.h.id.split('.n')[1] > 2050) && c.heard.list.length === 0, 'Q4 (review 하-5): game notices said while it was not in the world are not in extra()', `${ex.length} ${ex.at(-1)?.h.id}`);
  const nw = M.runQuery(c, { q: 'when', ago_min: [10000, 0], kind: 'notice' }).text;
  ok((nw.match(/^- \[h:/gm) || []).length === 50 && !/b4fix\.n(1|2050)\]/.test(nw), 'Q4: a notice window lists only the 50 it was there for', nw.split('\n').filter((l) => l.startsWith('[')).join('\n'));
}
{
  // review 하-5: everything said while it was not in the world — only people's lines: no heard view (as without the file);
  // with a notice too: a view with no line, and the index has no 들은 말 row
  const evs = [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, { id: 2, sess: 's1', t: T5 + 600, play: 600, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } }];
  const say = (k, dt) => cline(k, { t: T5 + dt, from_id: 'gpt', from: 'ChatGPT', role: 'member', mention: false, to: [], to_names: [], text: `없을 때 ${k}`, plays: { gpt: dt } });
  const W1 = b4World('a', evs, [say(1, 5000), say(2, 5100)]);
  const c1 = W1.ctx();
  ok(c1.heard === null || (c1.heard.list.length === 0 && !c1.heard.extra().length), 'Q4 (review 하-5): only lines said while it was away: nothing heard', JSON.stringify(c1.heard?.list?.map((x) => x.h.id)));
  ok(!M.memoryIndex(c1).includes('\n들은 말\n'), 'Q4: and no 들은 말 row in the index');
  const W2 = b4World('b', evs, [say(1, 5000), cline('n1', { t: T5 + 5200, from_id: 'game', from: '게임', role: 'notice', in_talk: false, mention: false, notice_kind: 'game', source: 'ChatWindow.AddInfoText', game: { type: 'GainedItem' }, to: [], to_names: [], text: 'GainedItem: Wood | 1', plays: {} })]);
  const c2 = W2.ctx();
  ok(c2.heard && c2.heard.list.length === 0 && !M.memoryIndex(c2).includes('\n들은 말\n') && !c2.heard.extra().length && !M.runQuery(c2, { q: 'find', text: 'Wood' }).text.includes('채팅창 알림'), 'Q4: a game notice said while it was away (a view with no line) is not shown either; the index has no 들은 말 row', JSON.stringify(c2.heard?.list?.map((x) => x.h.id)));
}

{
  // memall (review-B1 반영 확인 2): a sentence find names the most complete thing — "버섯 모자 어디" is 버섯인간 모자
  // (o:8546), not the 버섯 (o:5500) its first word is; "버섯 어디" is still 버섯; "구리 주괴 상자 어디" keeps 구리 주괴
  const W = b4World('5', [{ id: 1, sess: 's1', t: T5, play: 0, kind: 'session_start' }, { id: 2, sess: 's1', t: T5 + 60, play: 60, kind: 'fight', d: { secs: 3, enemies: { Slime: 1 }, with: [], downs: 0 } }], null);
  fs.writeFileSync(path.join(W.d, 'memory.json'), JSON.stringify({ baseSet: 0, baseXY: [0, 0], chestId: [100, 100, 100], chestXY: [2, 0, 5, -1, 9, 9], chestSeen: [T5, T5, T5], chestPlaced: [0, 0, 0], chestOpened: [T5, T5, T5], chestSlots: [18, 17, 18, 17, 18, 17],
    chestItems: [0, 5500, 120, 1, 8546, 3, 2, 1001, 4] }));
  const c = W.ctx(), f = (t) => M.runQuery(c, { q: 'find', text: t }).text;
  const cap = f('버섯 모자 어디'), mush = f('버섯 어디'), bar = f('구리 주괴 상자 어디');
  ok(cap.includes('o:8546×3') && !cap.includes('o:5500×120'), 'memall (review-B1 반영 확인 2): find "버섯 모자 어디" → the chest with 버섯인간 모자, not the one with 버섯', cap);
  ok(mush.includes('o:5500×120') && !mush.includes('o:8546'), 'memall: find "버섯 어디" is still 버섯', mush);
  ok(bar.includes('o:1001×4'), 'memall: find "구리 주괴 상자 어디" keeps 구리 주괴 (no longer name fits the words)', bar);
}

// ---------------------------------------------------------------- 13. review-M2 M-1: avoid_set / avoid_clear lines
console.log('13. avoid_set / avoid_clear (M2 L8) are described, not a bare kind name');
{
  const d = charDir('avbot');
  const evs = [E('session_start', 0),
    E('avoid_set', 100, { src: 'llm', ents: ['cell:1,0'], d: { at: 'tile:20,0', tile: [20, 0], r: 8, why: '슬라임 굴 넓게', set: 1793770100, was: { r: 4, why: '슬라임 굴', set: 1793770000 }, zones: 3, report: 7, clock: '2026-11-15T15:40:00.000+09:00' } }),
    E('avoid_set', 110, { src: 'llm', ents: ['cell:3,3'], d: { at: 'tile:50,50', tile: [50, 50], r: 5, why: '', set: 1793770110, zones: 4, report: 8, clock: '2026-11-15T15:40:10.000+09:00' } }),
    E('avoid_clear', 200, { src: 'llm', ents: [], d: { at: 'core', r: 3, why: '', set: 1793770100, held_s: 100, zones: 3, report: 9, clock: '2026-11-15T15:41:40.000+09:00' } }),
    E('avoid_clear', 300, { src: 'llm', ents: ['cell:1,0'], d: { at: 'tile:20,0', tile: [20, 0], r: 8, why: '슬라임 굴 넓게', set: 1793770100, held_s: 7300, zones: 2, report: 10, clock: '2026-11-15T15:43:20.000+09:00' } })];
  fs.writeFileSync(path.join(d, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 400 }));
  const ctx = M.context({ root: ROOT, world: W, member: 'avbot', game });
  const wh = M.runQuery(ctx, { q: 'when', ago_min: [10, 0] }).text;
  console.log(wh.split('\n').map((l) => '    | ' + l).join('\n'));
  ok(!/\] \S+ avoid_(set|clear)$/m.test(wh), 'AV1: no bare avoid_set / avoid_clear line', wh);
  has(wh, `[e:${evs[1].id}] 5분 전 피할 곳 정함 tile:20,0 반경 8(슬라임 굴 넓게) · 전에는 반경 4(슬라임 굴) · 그 뒤 피할 곳 3곳 · 보고 #7에 답한 판단 (위쪽 판단이 정한 것)`, 'AV2: a zone set: place, radius, why, what it was, the count after, the report');
  has(wh, '피할 곳 정함 tile:50,50 반경 5(까닭 없음) · 그 뒤 피할 곳 4곳', 'AV2: a new zone without a why');
  has(wh, '피할 곳 풂 코어 반경 3(까닭 없음) · 걸려 있던 시간 2분 · 정한 때', 'AV3: a zone cleared: the core zone, how long it was on');
  has(wh, '피할 곳 풂 tile:20,0 반경 8(슬라임 굴 넓게) · 걸려 있던 시간 2.0시간', 'AV3: held_s in hours');
  const nr = M.runQuery(ctx, { q: 'near', place: 'tile:20,0', radius: 4 }).text;
  ok(/avoid_set 1, avoid_clear 1/.test(nr) && nr.includes('피할 곳 정함 tile:20,0'), 'AV4: near the zone lists its set and clear (the core zone has no tile: not there)', nr);
  has(M.runQuery(ctx, { q: 'find', text: '슬라임 굴' }).text, '피할 곳 풂 tile:20,0', 'AV5: find by the why');
  has(M.runQuery(ctx, { q: 'find', text: '피할 곳' }).text, "'피할 곳': 관찰 0, 전에 한 말 4", 'AV5: find "피할 곳" reaches all four (the answer\'s, src llm)');
}
{
  const d = charDir('avauto');
  const evs = [E('session_start', 0),
    E('avoid_clear', 120, { src: 'llm', ents: ['cell:1,0'], d: { at: 'tile:20,0', tile: [20, 0], r: 6, why: '만료', set: 1793768320, held_s: 1800, zones: 0, report: -1, clock: '2026-11-15T15:40:20.000+09:00' } })];
  fs.writeFileSync(path.join(d, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 200 }));
  const ctx = M.context({ root: ROOT, world: W, member: 'avauto', game });
  const wh = M.runQuery(ctx, { q: 'when', ago_min: [10, 0] }).text;
  has(wh, '피할 곳 풂 tile:20,0 반경 6(만료) · 걸려 있던 시간 30분', 'AV6: automatic prune avoid_clear rendered');
  ok(wh.includes('(자동 만료·기지 정리)') && !wh.includes('보고 #-1') && !wh.includes('위쪽 판단이 정한 것'), 'AV6 (R-1): automatic prune uses (자동 만료·기지 정리), not report #-1', wh);
}
// ---------------------------------------------------------------- 14. aboutdup (2026-11-18): an attempt once in about o:
console.log('14. about o: shows an attempt aimed at it once (its end event line, with the placing note)');
{
  const d = charDir('dupbot');
  const evs = [E('session_start', 0),
    // an end event with the item in its ents (as the mod writes it): in the event lines
    E('goal_end', 100, { run: 'u.1', ents: ['item:CopperBar', 'cell:0,0', 'area:Slime'], d: { run: 'u.1', key: 'smelt:CopperBar', item: 'CopperBar', count: 4, outcome: 'completed', got: 4, secs: 60, source: 'llm', play0: 40, play1: 100 } }),
    E('goal_end', 200, { run: 'u.2', ents: ['item:CopperBar', 'cell:0,0', 'area:Slime'], d: { run: 'u.2', key: 'take:CopperBar', item: 'CopperBar', count: 2, outcome: 'blocked', cls: 'no_place', got: 0, secs: 30, source: 'llm', play0: 170, play1: 200 } }),
    // an end event without the item in its ents (older records): only the attempt line can show it
    E('goal_end', 300, { run: 'u.3', ents: [], d: { run: 'u.3', key: 'store:CopperBar', item: 'CopperBar', count: 0, outcome: 'completed', secs: 5, source: 'llm', play0: 295, play1: 300 } }),
    // a placing attempt: its placing note goes on its end event line
    E('goal_end', 400, { run: 'u.4', ents: ['item:Furnace', 'cell:0,0', 'area:Slime'], d: { run: 'u.4', key: 'place:Furnace', item: 'Furnace', count: 1, outcome: 'completed', secs: 3, source: 'llm', play0: 397, play1: 400 } })];
  fs.writeFileSync(path.join(d, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 500 }));
  fs.writeFileSync(path.join(d, 'memory.json'), JSON.stringify({ stationId: [+game.byName.get('Furnace').slice(2)], stationXY: [6, 7] }));
  const ctx = M.context({ root: ROOT, world: W, member: 'dupbot', game });
  const a = M.runQuery(ctx, { q: 'about', target: 'o:1001' }).text;
  console.log(a.split('\n').map((l) => '    | ' + l).join('\n'));
  const times = (t, s) => t.split(s).length - 1;
  ok(times(a, '[r:u.1]') === 1 && times(a, '[r:u.2]') === 1 && times(a, '[r:u.3]') === 1, 'AD1: each attempt aimed at it is shown once', a);
  has(a, `[e:${evs[1].id}] 7분 전 [r:u.1] smelt:CopperBar×4 → 완료 4/4, 1분, llm`, 'AD1: the attempt stays on its end event line (the e: id, the time, the result and the count got)');
  has(a, '[r:u.2] take:CopperBar×2 → 막힘(기지·상자에 갈 곳/넣을 곳 없음) 0/2', 'AD1: a blocked attempt keeps its result and class');
  ok(a.split('\n').filter((l) => l.startsWith('[r:')).join('\n') === '[r:u.3] store:CopperBar → 완료 (단계 기준, 전량·현재 잔량 미확인), 0분, llm', 'AD2: an attempt whose end event is not among the event lines (no item ent) is still its own attempt line', a);
  ok(a.includes('이것을 목표로 한 시도 3'), 'AD3: the summary still counts the attempts aimed at it');
  const f = M.runQuery(ctx, { q: 'about', target: 'o:4004' }).text;
  console.log(f.split('\n').map((l) => '    | ' + l).join('\n'));
  ok(times(f, '[r:u.4]') === 1 && f.includes(`[e:${evs[4].id}] 2분 전 [r:u.4] place:Furnace×1 → 완료, 0분, llm · 놓은 자리(기억한 용광로) 타일 6,7`), 'AD4: a placing attempt once, its placing note on its end event line', f);
}
// ---------------------------------------------------------------- 13. near show (2026-11-18 near-선택조회)
// near names the sections it gives (show); without show, the result is the one of before byte for byte (the 11-15 replays
// of near-선택조회-구현 compare it with 09b486a2; here: show [] / '' / null = no show). With chest the 8-chest cap is lifted.
console.log('13. near show (the sections asked, the chests uncapped, the names read, a tile with decimals)');
{
  const d = charDir('showbot'), T = (play) => 1793770000 + play, at = ['cell:0,0', 'area:Slime'];
  const evs = [E('session_start', 0)];
  for (let i = 0; i < 30; i++) evs.push(E('goal_end', 100 + i * 10, { run: `s1.g${i}`, ents: ['item:CopperOre', ...at], d: { run: `s1.g${i}`, key: 'gather:CopperOre', item: 'CopperOre', count: 5, outcome: 'completed', cls: '', cause: '', got: 5, secs: 60, downs: 0, down_by: [], area: 'Slime', source: 'llm', c0: C(), c1: C(), play0: 40 + i * 10, play1: 100 + i * 10 } }));
  for (let i = 0; i < 40; i++) evs.push(E('fight', 500 + i * 20, { ents: ['enemy:Caveling', ...at], d: { secs: 5, enemies: { Caveling: 1 }, with: [], together: false, downs: 0, boss: '', c: C() } }));
  evs.push(E('down', 1400, { ents: ['enemy:Caveling', ...at], d: { cause: '(5,5)', enemies: ['Caveling'] } }), E('down', 1500, { ents: ['enemy:Caveling', ...at], d: { cause: '(6,5)', enemies: ['Caveling'] } }));
  evs.push(E('chat', 1600, { ents: ['player:Luminous', ...at], src: 'host', d: { from: 'Luminous', role: 'host', to: ['Claude'], all: false, text: '@Claude 상자 정리해', tile: [1, 1] } }));
  fs.writeFileSync(path.join(d, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 3600 }));
  // 80 chests around 0,0: the 35 nearest looked into (copper bars), 45 never; one placed workbench, an ore, a field, water
  const cid = [], cxy = [], cseen = [], cpl = [], cop = [], csl = [], cit = [];
  const spots = []; for (let x = -6; x <= 6; x++) for (let y = -6; y <= 6; y++) if (x || y) spots.push([x, y]);
  spots.sort((a, b) => Math.hypot(...a) - Math.hypot(...b) || a[0] - b[0] || a[1] - b[1]);
  for (let i = 0; i < 80; i++) { cid.push(100); cxy.push(...spots[i]); cseen.push(T(i < 70 ? 3500 : 600)); cpl.push(0); cop.push(i < 35 ? T(3000) : 0); csl.push(18, i < 35 ? 17 : 0); if (i < 35) cit.push(i, 1001, i + 1); }
  fs.writeFileSync(path.join(d, 'memory.json'), JSON.stringify({ baseSet: 0, baseXY: [0, 0], oreXY: [20, 20], oreId: [1500], oreSeen: [T(1200)], oreTs: [0],
    stationId: [4003], stationXY: [3, 9], stationSeen: [T(3500)], stationPlaced: [1],
    chestId: cid, chestXY: cxy, chestSeen: cseen, chestPlaced: cpl, chestOpened: cop, chestSlots: csl, chestItems: cit,
    waterXY: [10, 10], waterSeen: [T(1800)] }));
  farmFile([[-2, -9, T(600)]]);
  fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ version: 1, seenId: [1001, 1500, 4003], seenAt: [], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const exits = [['g:6,12:S', '고른 출구가 막힘', 2, 9], ['g:-20,5:W', '막다른 길(통로 끝 또는 막힘)', 1, 5]];
  fs.writeFileSync(path.join(d, 'travel-memory.json'), JSON.stringify({ version: 5, xy: [0, 0], walk: [true], exitKeys: exits.map((e) => e[0]), exitOutcomes: exits.map((e) => e[1]), exitVisits: exits.map((e) => e[2]), exitSeq: exits.map((e) => e[3]), exitSteps: exits.map(() => 1) }));
  fs.writeFileSync(path.join(d, 'avoid-zones.json'), JSON.stringify({ version: 1, zones: [{ at: 'tile:4,14', x: 4, y: 14, r: 3, why: '동굴인 무리', set: T(2400) }] }));
  const ctx = M.context({ root: ROOT, world: W, member: 'showbot', game, tile: [0, 0] });
  const N = (o) => M.runQuery(ctx, { q: 'near', place: 'here', radius: 32, ...o });
  const all = N({}), sum0 = all.text.split('\n')[0];
  for (const o of [{ show: [] }, { show: '' }, { show: null }]) { const r = N(o); ok(r.text === all.text && r.hits === all.hits && !r.show, `NS0: show ${JSON.stringify(o.show)} = no show, byte for byte (text and hits)`); }
  ok(!Object.hasOwn(M.runQueries(ctx, [{ q: 'near', place: 'here', radius: 32 }]).log[0], 'show'), 'NS0: the log of a near without show is as before (no show field)');
  // chest: the summary counts every kind, says the sections; only the chest section; all 80 chests, the looked-into ones in full
  const ch = N({ show: ['chest'] });
  console.log(ch.text.split('\n').map((l) => '    | ' + l).join('\n'));
  const L1 = ch.text.split('\n');
  ok(L1[0].startsWith(`${sum0} · 고른 칸만(show): chest — 다른 칸은 뺌(보려면 show에 더하거나 show 없이 다시); 뺀 사건의 마지막 때: `) && /goal_end \S+.*fight \S+.*down \S+.*chat /.test(L1[0]), 'NS1: the summary line as before + the sections shown + when each kind left out was last', L1[0]);
  ok(!/\[e:|기억한 광석|기억한 제작대|막힌 길|막다른 길|피할 곳|밭|· 물 |가 본 적|내가 놓은 제작대/.test(ch.text), 'NS1: no event line, no old ores / stations line, no other section', ch.text);
  const cs = secOf(ch.text, '상자 80개');
  ok(JSON.stringify(M.runQueries(ctx, [{ q: 'near', place: 'here', radius: 32, show: '상자' }]).log[0].show) === '["chest"]', 'NS2: the log of runQueries has the sections given (rule 6)');
  // events by name: fights (a minor kind) — the latest 25 lines, the rest counted; goal ends not listed
  const fi = N({ show: 'fight' }), fl = fi.text.split('\n').filter((l) => l.startsWith('[e:'));
  // the kinds' own names, separators, Korean names, plural, unknown values
  const gc = N({ show: 'goal_end|chat' });
  ok(gc.text.includes('(show를 고쳐 읽음: goal_end→goal, chat→talk)') && gc.text.split('\n')[0].includes('고른 칸만(show): goal, talk') && gc.text.includes('@Claude 상자 정리해') && gc.text.includes('[r:'), 'NS4: the summary line\'s kind names (goal_end, chat) read as goal, talk; | splits', gc.text.slice(0, 500));
  ok(JSON.stringify(N({ show: 'down · fight,goal ' }).show) === '["down","fight","goal"]' && JSON.stringify(N({ show: ['chests', 'Station'] }).show) === '["chest","station"]' && JSON.stringify(N({ show: ['chest,station'] }).show) === '["chest","station"]', 'NS4: · , and spaces split; plural and case; a list item holding several');
  const ko = N({ show: '막힌 길·피할 곳 들은 말' });
  ok(JSON.stringify(ko.show) === '["blocked","avoid","heard"]' && secOf(ko.text, '막힌 길 1곳') && secOf(ko.text, '피할 곳 1곳') && !secOf(ko.text, '막다른 길') && ko.text.includes('(show를 고쳐 읽음: 막힌길→blocked, 피할곳→avoid, 들은말→heard)'), 'NS4: Korean names with a space (막힌 길, 피할 곳, 들은 말)', ko.text);
  ok(secOf(N({ show: ['dead_end'] }).text, '막다른 길 1곳') && !secOf(N({ show: ['dead_end'] }).text, '막힌 길'), 'NS4: dead_end alone: the dead ends without the blocked ways');
  const uk = N({ show: ['chest', 'bogus'] });
  ok(uk.text.split('\n')[1].startsWith("(show의 'bogus'는 모르는 칸 — 뺌; 쓸 수 있는 것: chest, station, ore,") && JSON.stringify(uk.show) === '["chest"]', 'NS5: an unknown value dropped, said with the names that work', uk.text.split('\n')[1]);
  const uk2 = N({ show: ['bogus'] });
  ok(uk2.text === `${sum0}\n(show의 'bogus'는 모르는 칸 — 뺌, 남는 칸이 없어 모든 칸을 냄; 쓸 수 있는 것: ${M.NEAR_SHOW.join(', ')})\n${all.text.split('\n').slice(1).join('\n')}` && uk2.hits === all.hits, 'NS5: none left: every section (the result without show), said so');
  const inc = M.runQuery(ctx, { q: 'near', place: 'here', radius: 32, include: ['station'] });
  ok(inc.text.startsWith('(칸 이름을 고쳐 읽음: include→show)\n') && inc.text.includes('기억한 제작대: ') && !inc.text.includes('내가 놓은 제작대') && JSON.stringify(inc.show) === '["station"]', 'NS6: another field name (include) read as show, said so; station = the old line (no placed section)', inc.text.slice(0, 300));
  ok(N({ show: ['ore'] }).text.includes('기억한 광석: ') && !N({ show: ['ore'] }).text.includes('기억한 제작대'), 'NS6: ore = the old ores line and its section');
  // events = every event line by the rules of now
  const ev = N({ show: ['events'] }), evLines = (t) => t.split('\n').filter((l) => l.startsWith('[e:') || l.startsWith('(줄 ')).join('\n');
  ok(evLines(ev.text) === evLines(all.text) && evLines(all.text).length > 0 && !secOf(ev.text, '상자'), 'NS7: events = the event lines (and the counted line) of no show, without the sections');
  // a tile with decimals (the [지금 상황] 마지막 쓰러짐 line): rounded, not an error
  const dz = M.runQuery(ctx, { q: 'near', place: 'tile:-61.7,10.6', radius: 8 }), db = M.runQuery(ctx, { q: 'near', place: '-61.7,10.6', radius: 8 });
  ok(!dz.err && dz.text.startsWith('타일 -62,11 둘레 8타일') && !db.err && db.text.startsWith('(칸 이름을 고쳐 읽음: place 좌표→tile:x,y)\n타일 -62,11 둘레 8타일'), 'NS8: tile:-61.7,10.6 and "-61.7,10.6" read as tile -62,11', `${dz.text.slice(0, 60)} | ${db.text.slice(0, 80)}`);
  ok(M.runQuery(ctx, { q: 'near', place: 'tile:3,-4' }).text.startsWith('타일 3,-4 둘레 32타일'), 'NS8: a whole tile as before');
  // the links off: the spatial sections cannot be given — said on the summary line
  if (!M.LINKS_EXPLICIT) { M.linksFollow(false); const off = N({ show: ['chest', 'down'] }); M.linksFollow(true); ok(off.text.split('\n')[0].endsWith(' (지금 기억 칸 꺼짐)') && off.text.includes('[e:') && !secOf(off.text, '상자'), 'NS9: links off: "(지금 기억 칸 꺼짐)", the events asked still listed', off.text.split('\n')[0]); }
  // 검수 4 (M11): the last time of each kind left out, exactly (the latest, not the oldest)
  ok(L1[0].endsWith('; 뺀 사건의 마지막 때: goal_end 54분 전, fight 39분 전, down 35분 전, chat 33분 전'), 'NS1b: each kind left out with its latest time', L1[0]);
  // 검수 2: with show, no empty count line when every event asked is a line (33 > WIDE_CAP, all kept)
  const gdt = N({ show: ['goal', 'down', 'talk'] });
  ok(gdt.text.split('\n').filter((l) => l.startsWith('[e:')).length === 33 && !gdt.text.includes('(줄 '), 'NS11: goal, down, talk: the 33 lines, no "(줄 33개 가운데 0개는 종류만 셈" line', gdt.text.slice(0, 400));
  // 검수 4 (M15): hits with show = the lines and entries kept (the downs only: 2)
  // 검수 5: plural of an alias
  ok(JSON.stringify(N({ show: 'Dead-Ends deadends dead-end' }).show) === '["dead_end"]' && !N({ show: 'Dead-Ends deadends' }).text.includes('모르는 칸'), 'NS4b: Dead-Ends, deadends, dead-end read as dead_end');
  farmGone();
}
// Pages, what was delivered (items), and the old boss fights whose place, people and length are not known
{
  const d = charDir('pages'), at = ['cell:0,0', 'area:Slime'];
  const evs = [E('session_start', 0)];
  for (let i = 0; i < 400; i++) evs.push(E('goal_end', 100 + i, { run: `s2.g${i}`, ents: ['item:CopperOre', ...at], d: { run: `s2.g${i}`, key: 'gather:CopperOre', item: 'CopperOre', count: 5, outcome: 'completed', got: 5, secs: 60, source: 'llm', play0: 100 + i, play1: 100 + i, t1: 1793770100 + i } }));
  for (let i = 0; i < 3; i++) evs.push(E('chat', 1800 + i * 10, { ents: ['player:Luminous', ...at], src: 'llm', d: { from: 'Claude', role: 'me', host: 'Luminous', text: `내 말 ${i}번`, trigger: 'host_said' } }));
  const fail = E('act', 90, { run: 's2.g0', ents: at, d: { v: 1, act: 'farm.plant', key: 'farm:HeartBerrySeed', item: 'HeartBerrySeed', res: 'fail', target: { type: 'area', where: 'farm' }, state: {}, why: '범위 안 심을 빈 칸 0', why_code: '0' } });
  evs.splice(1, 0, { ...fail, d: { ...fail.d, tile: [1, 1] } });
  // two fights 31 s apart: the first of a boss, as the older record writes it (no tile), the second an ordinary one
  const boss = E('fight', 2000, { ents: ['enemy:SlimeBoss', 'player:Luminous', 'cell:0,0', 'area:Slime'], d: { secs: 67.8, enemies: { SlimeBoss: 1 }, with: ['Luminous(호스트)', 'Grok(AI)'], downs: 0, boss: 'SlimeBoss', c: C({ cell: '0,0' }) } });
  const plain = E('fight', 2031, { ents: ['enemy:Caveling', 'player:Luminous', 'cell:0,0', 'area:Slime'], d: { secs: 9, enemies: { Caveling: 2 }, with: ['Luminous(호스트)'], downs: 0, boss: '', c: C({ cell: '0,0' }) } });
  evs.push(boss, plain);
  fs.writeFileSync(path.join(d, 'events.jsonl'), evs.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 3600 }));
  const ctx = M.context({ root: ROOT, world: W, member: 'pages', game, tile: [0, 0] });
  ctx.memTime = true;
  const near = { q: 'near', place: 'tile:0,0', radius: 32 };
  const whole = M.runQuery(ctx, near).text.split('\n'), ask = (o, opts) => M.runQueries(ctx, [{ ...near, ...o }], opts);
  const first = ask({}).items[0], pages = Array.from({ length: first.pages }, (_, i) => ask({ page: i + 1 }).items[0].lines.map((l) => l.text));
  // (a page that begins inside a section has its head again, marked)
  const again = (l) => l.endsWith(GOES_ON), goal = whole.find((l) => l.startsWith('[목표 끝 400'));
  ok(first.pages > 1 && pages[1][1] === `${goal}${GOES_ON}` && pages.every((p) => p[0] === whole[0] && p.join('\n').length < 31000) && [whole[0], ...pages.flatMap((p) => p.slice(1, -1).filter((l) => !again(l)))].join('\n') === whole.join('\n')
    && pages[0].at(-1).includes(`모두 ${whole.length.toLocaleString('en-US')}줄`), 'the pages put together are every line of the result, in order', `${first.pages} pages, ${whole.length} lines`);
  ok(ask({ page: first.pages + 1 }).items[0].err === 'arg', 'a page that is not there: err arg');
  const heads = whole.filter((l) => /^\[(?!e:)/.test(l)).map((l) => l.split(' ·')[0]);
  ok(heads.indexOf('[말 3') < heads.indexOf('[목표 끝 400') && heads.indexOf('[말 3') >= 0, 'near: the kinds with few records come before the many', heads.join(' '));
  // what did not fit or is on another page was not shown: its failure stays open to a re-ask, and asking again gives it
  const failOn = pages.findIndex((p) => p.some((l) => l.startsWith(`[e:${fail.id}]`))) + 1, other = failOn === 1 ? 2 : 1;
  ok(failOn > 0 && ask({ page: failOn }).failRefs.some((r) => r.id === fail.id) && !ask({ page: other }).failRefs.length, 'a failure on another page is not among the shown ones');
  const small = ask({ page: failOn }, { room: 2000 }), later = ask({ page: failOn });
  ok(!small.items[0].sent && !small.items[0].lines.length && !small.failRefs.length && small.log[0].sent === false && small.text.includes('남은 자리가 모자라 싣지 않음') && later.items[0].sent && later.failRefs.length === 1,
    'a query with no room is named, not shown, and is sent when asked again');
  // the old boss fight: in no place, no person's fights, no length — still under the boss, marked
  const p = M.runQuery(ctx, { q: 'about', target: 'p:Luminous' }).text, b = M.runQuery(ctx, { q: 'about', target: 'SlimeBoss' }).text;
  const together = p.slice(p.indexOf('[함께 싸움'));
  ok(together.startsWith('[함께 싸움 1(묶음 1)]') && together.includes(`[e:${plain.id}]`) && !p.includes(`e:${boss.id}`) && !p.includes('Grok') && !p.includes('68초') && p.includes('불확실한 옛 보스 싸움 1개'), 'an old boss fight is not a fight together, and is said to be left out', p.slice(0, 600));
  ok(!whole.some((l) => l.startsWith(`[e:${boss.id}]`)) && whole.some((l) => l.startsWith(`[e:${plain.id}]`)) && whole[0].includes('자리가 불확실한 옛 보스 싸움 1개'), 'nor at a place');
  const line = b.split('\n').find((l) => l.startsWith(`[e:${boss.id}]`)) || '';
  ok(line.includes('불확실') && !line.includes('타일') && !line.includes('Luminous') && !/싸움 \d+초/.test(line), 'under the boss it stands without a place, people or a length', line);
}
// a boss's encounter, a fight and an area settled later than they were seen (d.at), and who was near (d.with)
{
  const d = charDir('moments'), foe = 'ab12cd34.1:77:2', boss = ['enemy:SlimeBoss', `boss:${foe}`];
  const seen = E('boss_seen', 20, { ents: [...boss, 'cell:-5,7', 'area:Slime'], d: { boss: 'SlimeBoss', first: true, hp: 6459, max: 6459, tile: [-80, 112], me: [-78, 104], foe, with: ['Gemini(AI)', 'Luminous(호스트)'], c: C() } });
  const said = E('chat', 90, { ents: ['cell:3,3'], src: 'llm', d: { from: 'Claude', role: 'me', text: '달아남', trigger: 'periodic', tile: [50, 60], with: [] } });
  const when = (play) => ({ t: said.t - 90 + play, play });
  const fight = E('fight', 95, { ents: [...boss, 'player:Luminous', 'cell:-5,6', 'area:Slime'], d: { secs: 38, enemies: { SlimeBoss: 1 }, with: ['Luminous(호스트)'], downs: 0, boss: 'SlimeBoss', end_hp: 150, max_hp: 210, damage: 60, fell: {}, at: when(58), tile: [-78, 109], start: [-84, 101], boss_tile: [-80, 112], foe, c: C() } });
  const left = E('boss_left', 120, { ents: [...boss, 'cell:-5,7', 'area:Slime'], d: { boss: 'SlimeBoss', seen: seen.id, at: when(59), tile: [-80, 113], me: [-76, 100], hp: 3100, max: 6459, foe, why: 'unseen', with: ['Gemini(AI)'] } });
  const absent = E('boss_absent', 300, { ents: ['enemy:SlimeBoss', 'cell:-5,7', 'area:Slime'], d: { boss: 'SlimeBoss', tile: [-80, 112], me: [-76, 110], with: [] } });
  const kill = E('boss_kill', 400, { ents: boss, d: { boss: 'SlimeBoss', last_tile: [-74, 110], me: [-72, 108], with: [], last_hp: 9, max: 6459, foe, note: '', c: C() } });
  const old = E('chat', 450, { ents: ['player:Luminous', 'cell:0,0'], src: 'host', d: { from: 'Luminous', role: 'host', to: ['Claude'], text: '잘했어', tile: [1, 3] } });
  fs.writeFileSync(path.join(d, 'events.jsonl'), [seen, said, fight, left, absent, kill, old].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 600 }));
  fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ version: 1, seenId: [3020], foughtId: [3020], heldId: [], tiles: [], dropSrc: [], dropItem: [] }));
  const ctx = M.context({ root: ROOT, world: W, member: 'moments', game, tile: [0, 0] }), q = (o) => M.runQuery(ctx, o).text;
  const ids = (text) => [...text.matchAll(/\[e:(\d+)\]/g)].map((m) => +m[1]);
  const all = q({ q: 'when', ago_min: [100, 0] }), line = (e) => all.split('\n').find((l) => l.startsWith(`[e:${e.id}]`)) || '';
  ok(ids(all).join() === [seen, fight, left, said, absent, kill, old].map((e) => e.id).join(), 'when: in the order things happened, not the order they were written', ids(all).join());
  const f = q({ q: 'follow', id: `e:${said.id}` }).split('\n'), around = f.slice(f.findIndex((l) => l.startsWith('[앞뒤 사건]')) + 1);
  ok(ids(around.join('\n')).join() === [seen, fight, left, absent, kill, old].map((e) => e.id).join() && around[1].startsWith('32초 전'), 'follow: the events before and after by the same order', around.join('\n'));
  ok(line(fight).includes('싸움 38초') && line(fight).includes('싸운 자리 타일 -78,109(시작 -84,101) · 보스 자리 타일 -80,112') && !line(fight).includes('불확실') && !line(fight).includes('곁 '), 'a fight says where it was fought and where the boss was', line(fight));
  ok(line(left).includes(`마지막으로 본 자리 타일 -80,113 · 그때 체력 3100/6459 · 처음 본 사건 e:${seen.id}`) && line(left).endsWith('· 곁 Gemini'), 'a boss lost: the last place and health seen, the first event of the encounter, who was near', line(left));
  ok(line(absent).includes('가 보니 보스 없음') && line(absent).includes('본 자리 타일 -80,112 · 그때 내 자리 타일 -76,110') && line(kill).includes('처치 자리 모름, 마지막으로 본 자리 타일 -74,110'), 'a place without its boss; a kill whose place was not read says so', `${line(absent)}\n${line(kill)}`);
  const stored = (e) => q({ q: 'follow', id: `e:${e.id}` }).split('\n').find((l) => l.startsWith('저장된 값')) || '';
  ok(stored(said).includes('곁에 아무도 없음') && stored(old).includes('곁 기록 없음') && stored(left).includes(`같은 보스 실체 표지 ${foe}`) && !all.includes(foe), 'the stored values tell nobody near from no record of it, and hold the boss\'s mark', `${stored(said)}\n${stored(old)}\n${stored(left)}`);
  const p = q({ q: 'about', target: 'p:Gemini' });
  ok(p.includes('곁에 있던 일 1') && p.slice(p.indexOf('[곁에 있던 일 1]')).includes(`[e:${left.id}]`) && q({ q: 'when', ago_min: [100, 0], kind: 'boss' }).includes('사건 4개'), 'a person\'s records near; kind boss is the four boss kinds', p);
  // Unfought boss spectator: boss_seen, boss_left, boss_kill, and follow storedLine all hide HP/max/last_hp.
  const du = charDir('moments_unfought');
  fs.writeFileSync(path.join(du, 'events.jsonl'), [seen, left, kill].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(du, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 600 }));
  fs.writeFileSync(path.join(du, 'known.json'), JSON.stringify({ version: 1, seenId: [3020], foughtId: [], heldId: [], tiles: [], dropSrc: [], dropItem: [] }));
  const uctx = M.context({ root: ROOT, world: W, member: 'moments_unfought', game, tile: [0, 0] });
  const uAll = M.runQuery(uctx, { q: 'when', ago_min: [100, 0] }).text;
  const uKillFollow = M.runQuery(uctx, { q: 'follow', id: `e:${kill.id}` }).text;
  ok(!uAll.includes('6459') && !uAll.includes('3100') && !uKillFollow.includes('6459') && !uKillFollow.includes('마지막으로 본 체력'),
    'unfought boss spectator hides HP/max/last_hp across boss_seen, boss_left, boss_kill, and follow storedLine', `${uAll}\n---\n${uKillFollow}`);
}
// what a down took and what came back: the records joined by the down's key; an opening without one by its grave's tile and its things
{
  const d = charDir('losses'), W2 = ['Gemini(AI)'];
  const down = (play, x) => { const e = E('down', play, { ents: ['enemy:Caveling', 'cell:0,0', `down:s1.${nid + 1}`], d: { cause: 'Caveling의 공격', enemies: ['Caveling'], tile: [x, 5], with: W2, c: C() } }); return e; };
  const loss = (play, of, x, lost, o = {}) => E('down_loss', play, { ents: ['cell:0,0'], d: { ...(of ? { down: `s1.${of.id}` } : {}), grave: true, tile: [x, 5], me: [0, 0], ...(lost ? { lost } : {}), with: [], ...o } });
  const back = (play, x, how, o) => E('down_back', play, { ents: ['cell:0,0'], d: { how, tile: [x, 5], me: [x, 6], with: [], ...o } });
  const things = { IronOre: 12, TinSword: 1 };
  // opened in the same connection: part of it came, the sword fell and was picked up after
  const a = down(100, 10), la = loss(110, a, 10, things), oa = back(200, 10, 'open', { down: `s1.${a.id}`, had: things, back: { IronOre: 12 }, fell: { TinSword: 1 } }), pa = back(205, 10, 'pickup', { down: `s1.${a.id}`, open: `s1.${oa.id}`, back: { TinSword: 1 } });
  // opened after a rejoin (no key): one loss held the same at that tile; its fallen things are not known to have come back
  const b = down(300, 20), lb = loss(310, b, 20, things), ob = back(400, 20, 'open', { had: { TinSword: 1, IronOre: 12 }, back: { IronOre: 10 }, fell: { TinSword: 1 } });
  // two losses alike at one tile: the opening is nobody's
  const c1 = down(500, 30), l1 = loss(510, c1, 30, { Wood: 5 }), c2 = down(520, 30), l2 = loss(530, c2, 30, { Wood: 5 }), oc = back(600, 30, 'open', { had: { Wood: 5 }, back: { Wood: 5 }, fell: {} });
  const none = down(700, 40), ln = loss(710, none, 40, null, { grave: false }), empty = down(720, 41), le = loss(730, empty, 41, {}), bare = down(740, 42);
  fs.writeFileSync(path.join(d, 'events.jsonl'), [a, la, oa, pa, b, lb, ob, c1, l1, c2, l2, oc, none, ln, empty, le, bare].sort((x, y) => x.id - y.id).map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 800 }));
  const ctx = M.context({ root: ROOT, world: W, member: 'losses', game, tile: [0, 0] }), q = (o) => M.runQuery(ctx, o).text;
  const all = q({ q: 'when', ago_min: [100, 0], kind: 'down' }), line = (e) => all.split('\n').find((l) => l.startsWith(`[e:${e.id}]`)) || '';
  ok(line(a).endsWith(` · 무덤 타일 10,5에 든 것 IronOre×12·TinSword×1 [e:${la.id}] · 돌아온 것 IronOre×12·TinSword×1 [e:${oa.id}] [e:${pa.id}] · 곁 Gemini`), 'a down says what its grave held and what came back, the opening and the pickup together', line(a));
  ok(line(b).includes(`에 든 것 IronOre×12·TinSword×1 [e:${lb.id}] · 돌아온 것 IronOre×10 [e:${ob.id}] · 돌아온 것이 확인되지 않음 IronOre×2·TinSword×1`) && line(ob).includes(`내 무덤을 엶 · 가방에 들어온 것 IronOre×10 · 무덤에 남아 떨어진 것 TinSword×1 · 무덤 타일 20,5 · 그 쓰러짐 e:${b.id}`),
    'an opening without a key belongs to the one loss that held the same there; what did not come is said as not confirmed', `${line(b)}\n${line(ob)}`);
  ok([c1, c2].every((x) => line(x).includes('돌아온 것이 확인되지 않음 Wood×5') && !line(x).includes(`e:${oc.id}`)) && line(oc).includes('어느 쓰러짐의 것인지 모름'), 'two losses alike at the tile: the opening is joined to neither', `${line(c1)}\n${line(oc)}`);
  ok(line(none).includes(`잃은 것 모름(무덤을 찾지 못함) [e:${ln.id}]`) && line(empty).includes(`무덤 타일 41,5에 든 것 없음 [e:${le.id}]`) && !line(empty).includes('확인되지 않음') && line(bare).includes('잃은 것 기록 없음'), 'no grave found, an empty grave and no record of it are told apart', `${line(none)}\n${line(empty)}\n${line(bare)}`);
  ok(line(pa).includes(`내 무덤에서 떨어진 것을 주움 TinSword×1 · 무덤 타일 10,5 · 그 쓰러짐 e:${a.id}`) && q({ q: 'follow', id: `e:${pa.id}` }).includes(`그 무덤을 연 사건 e:${oa.id}`), 'a pickup names its down, and the opening in its stored values', line(pa));
}
// a grave opened with a full bag: nothing came in, all of it fell; what is picked up after is joined through the opening, after a rejoin too.
// With a time range, only what is in it is joined to a down
{
  const d = charDir('fullbag'), W4 = ['Gemini(AI)'], things = { IronOre: 12, TinSword: 1 };
  const down = (play, x) => E('down', play, { ents: ['enemy:Caveling', 'cell:0,0'], d: { cause: 'Caveling의 공격', enemies: ['Caveling'], tile: [x, 5], with: W4, c: C() } });
  const rec = (kind, play, x, o) => E(kind, play, { ents: ['cell:0,0'], d: { tile: [x, 5], me: [x, 6], with: [], ...o } });
  const a = down(100, 10), la = rec('down_loss', 110, 10, { down: `s1.${a.id}`, grave: true, lost: things });
  const oa = rec('down_back', 200, 10, { how: 'open', had: things, back: {}, fell: things }), pa = rec('down_back', 3000, 10, { how: 'pickup', open: `s1.${oa.id}`, back: { IronOre: 12 } });
  fs.writeFileSync(path.join(d, 'events.jsonl'), [a, la, oa, pa].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 4000 }));
  fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ version: 1, seenId: [1001], seenAt: [a.t], heldId: [1001], heldAt: [a.t], tiles: [], tilesAt: [], dropSrc: [], dropItem: [], updated: a.t }));
  const ctx = M.context({ root: ROOT, world: W, member: 'fullbag', game, tile: [0, 0] }), q = (o) => M.runQuery(ctx, o).text;
  ctx.memTime = true; ctx.recvAt = (a.t + 4000) * 1000;
  const lineOf = (text, e) => text.split('\n').find((l) => l.includes(`[e:${e.id}]`) && / 쓰러짐\(| 무덤을 엶/.test(l)) || '', all = q({ q: 'when', ago_min: [100, 0], kind: 'down' });
  ok(lineOf(all, oa).includes('가방에 들어온 것 없음 · 무덤에 남아 떨어진 것 IronOre×12·TinSword×1') && lineOf(all, oa).includes(`그 쓰러짐 e:${a.id}`), 'an opening nothing came in of, joined by what it held', lineOf(all, oa));
  ok(lineOf(all, a).includes(`돌아온 것 IronOre×12 [e:${pa.id}] · 돌아온 것이 확인되지 않음 TinSword×1`), 'the pickup after it counts for the down', lineOf(all, a));
  const near = q({ q: 'about', target: 'p:Gemini', t: [a.t - 10, a.t + 300] }), cut = lineOf(near, a);
  ok(cut.includes(`에 든 것 IronOre×12·TinSword×1 [e:${la.id}] · 이 구간 밖의 잃은 것·회수 기록은 뺌`) && !near.includes(`e:${pa.id}`) && !cut.includes('확인되지 않음') && lineOf(q({ q: 'about', target: 'p:Gemini' }), a).includes(`[e:${pa.id}]`), 'about a person in a time range: what came back later is left out and said so', cut);
  const held = q({ q: 'about', target: 'o:1001' });
  ok(held.includes('사건 기록 없음') && held.split('\n')[0].endsWith(' · 출처 기록 없음'), 'a thing it already had, with no event at all, says its source is not on record', held);
}
// where an item came from: each confirmed source in its own words, a thing had with no source record says so once, and nothing is guessed
{
  const d = charDir('sources'), W3 = ['Gemini(AI)'];
  const from = (play, item, count, k, name, o = {}) => E('item_from', play, { ents: [`item:${item}`, 'cell:0,0', 'area:Slime', ...(k === 'enemy' || k === 'boss' ? [`enemy:${name}`] : k === 'grave' ? [`player:${name}`] : name !== 'hand' ? [`item:${name}`] : [])], d: { item, count, src: { k, name, ...(o.via ? { via: o.via } : {}) }, ...(o.tile === null ? {} : { tile: o.tile || [12, 4] }), me: [11, 5], ...(o.foe ? { foe: o.foe } : {}), with: o.with || [] } });
  const a = from(100, 'Wood', 3, 'enemy', 'Slime', { with: W3 }), b = from(110, 'TinOre', 1, 'boss', 'SlimeBoss', { via: 'chest', foe: 'ab12cd34.1:77:2' }), c1 = from(120, 'TinOre', 2, 'boss', 'SlimeBoss', { foe: 'ab12cd34.1:77:2' });
  const e1 = from(130, 'CopperOre', 1, 'break', 'DirtWall'), e2 = from(140, 'Wood', 5, 'chest', 'InventoryChest'), e3 = from(150, 'CopperBar', 4, 'make', 'Furnace'), e4 = from(160, 'Torch', 4, 'make', 'hand'), e5 = from(170, 'Wood', 1, 'enemy', 'Caveling', { tile: null });
  const g1 = from(172, 'TinOre', 5, 'grave', 'Gemini', { tile: [-28, 4], with: W3 }), g2 = from(174, 'TinOre', 2, 'grave', 'Gemini', { tile: [-28, 4] });
  const f1 = E('item_first', 180, { ents: ['item:IronOre'], d: { item: 'IronOre', count: 1, tile: [1, 1], with: [] } }), f2 = E('item_first', 185, { ents: ['item:Wood'], d: { item: 'Wood', count: 1, tile: [1, 1], with: [] } });
  const all0 = [a, b, c1, e1, e2, e3, e4, e5, g1, g2, f1, f2];
  fs.writeFileSync(path.join(d, 'events.jsonl'), all0.map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 200 }));
  const ctx = M.context({ root: ROOT, world: W, member: 'sources', game, tile: [0, 0] }), q = (o) => M.runQuery(ctx, o).text;
  const all = q({ q: 'when', ago_min: [100, 0], kind: 'item' }), line = (e) => all.split('\n').find((l) => l.startsWith(`[e:${e.id}]`)) || '';
  const has = (e, ...w) => w.every((x) => line(e).includes(x));
  ok(has(a, '얻은 출처 ', '×3 · ', '에게서 떨어진 것을 주움 · 쓰러진 자리 타일 12,4', ' · 곁 Gemini') && has(c1, '에게서 떨어진 것을 주움') && has(b, '의 처치 상자 타일 12,4에서 꺼냄 · 그때 내 자리 타일 11,5'), 'an enemy\'s drop, a boss\'s and its chest', [a, b, c1].map(line).join('\n'));
  ok(has(e1, '부서진 ', '에서 나온 것을 주움 · 부서진 자리 타일 12,4') && has(e2, ' 타일 12,4에서 꺼냄 · 그때 내 자리 타일 11,5') && !line(e2).includes('처치 상자') && has(e3, ' 타일 12,4에서 만들어진 것') && has(e4, '맨손으로 만듦 · 만든 자리 타일 12,4'), 'a broken thing, a chest, a station, by hand', [e1, e2, e3, e4].map(line).join('\n'));
  ok(has(e5, '쓰러진 자리 모름(같은 종류 여럿이 함께)'), 'several of a kind at different places: the kind alone', line(e5));
  ok(has(g1, '얻은 출처 ', '×5 · Gemini의 무덤에서 떨어진 것을 주움 · 무덤 자리 타일 -28,4') && has(g2, '×2 · Gemini의 무덤에서'), 'out of someone else\'s grave: whose, where and how many, each time', [g1, g2].map(line).join('\n'));
  const whose = q({ q: 'about', target: 'p:Gemini' });
  ok(whose.includes('[이 사람을 다룬 기록 2]') && whose.includes(`[e:${g1.id}]`) && whose.includes(`[e:${g2.id}]`) && !/\bn:Gemini/.test(whose + all) && whose.split('\n')[0].includes('곁에 있던 일 1') && whose.split('\n')[0].endsWith(' · 마지막 방금'), 'about the grave\'s owner lists them, once each, the last of them as the last time', whose);
  const row = (e, I) => { const x = new I(d, game), a = { sess: e.sess, t: e.t, play: e.play, kind: e.kind, run: e.run, src: e.src, ents: e.ents }; if (x.addDb) x.addDb({ ...a, sid: e.id, schema: 'exp.d/1', payload: JSON.stringify(e.d), with: e.d.with, about: [], plan: [], place: { x: -28, y: 4, cx: 0, cy: 0 } }); else x.add({ ...a, id: e.id, d: e.d }); return JSON.stringify(x.ev[0]); };
  ok(row(g1, MemIndex) === row(g1, DbIndex), 'the database\'s row of it is the file\'s', `${row(g1, MemIndex)}\n${row(g1, DbIndex)}`);
  const head = (t) => q({ q: 'about', target: t }).split('\n')[0];
  ok(head('IronOre').includes('출처 기록 없음') && !head('Wood').includes('출처 기록 없음') && !q({ q: 'about', target: 'IronOre' }).includes('얻은 출처'), 'a thing had with no source record says so in its head line alone', `${head('IronOre')}\n${head('Wood')}`);
  const st = q({ q: 'follow', id: `e:${b.id}` });
  ok(st.includes('같은 보스 실체 표지 ab12cd34.1:77:2') && st.includes('곁에 아무도 없음') && !st.includes('뜻을 적지 않은 값') && !/n:hand|o:hand/.test(q({ q: 'follow', id: `e:${e4.id}` })), 'the stored values: the kill\'s mark; by hand is no thing', st);
  ok(q({ q: 'near', place: 'tile:12,4', radius: 4, show: ['item'] }).includes(`[e:${a.id}]`), 'near lists it at its source\'s place');
}
// follow r: the chests and ores seen while the attempt was open (a store that keeps them), each once as last seen
{
  const d = charDir('touched');
  const s0 = E('goal_start', 10, { run: 's1.1', ents: ['item:CopperOre'], d: { key: 'gather:CopperOre', count: 5, source: 'llm', tile: [0, 0], with: [] } });
  const s1 = E('goal_end', 100, { run: 's1.1', ents: ['item:CopperOre'], d: { run: 's1.1', key: 'gather:CopperOre', item: 'CopperOre', outcome: 'completed', cls: '', got: 5, count: 5, secs: 90, downs: 0, source: 'llm', tile: [3, 4], play0: 10, play1: 100 } });
  fs.writeFileSync(path.join(d, 'events.jsonl'), [s0, s1].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 200 }));
  const ctx = M.context({ root: ROOT, world: W, member: 'touched', game, tile: [0, 0] }), q = () => M.runQuery(ctx, { q: 'follow', id: 'r:s1.1' }).text;
  const was = M.LINKS.spatial; M.LINKS.spatial = true;
  try {
    const files = q();
    ctx.store.touched = (run) => (run !== 's1.1' ? [] : [
      { kind: 'chest_opened', d: { chest: 'InventoryChest', tile: [7, 8], items: [['Wood', 5]] } }, { kind: 'chest_reread', d: { chest: 'InventoryChest', tile: [7, 8], items: [] } },
      { kind: 'tiles_changed', d: { mark: 'ore', changes: [[40, 12, 'present', 'CopperOre'], [41, 12, 'present', 'CopperOre']], seen: 0 } }, { kind: 'tiles_changed', d: { mark: 'ore', changes: [[40, 12, 'gone', 'CopperOre']], seen: 3 } }]);
    const t = q();
    ok(!files.includes('이어짐') && t.includes('[이어짐 · 이 시도 중 상자·광석 3]') && /- 광석 tile:40,12 .* · 없어진 것을 봄\(누가 캤는지 모름\)/.test(t) && /- 광석 tile:41,12 .* · 새로 봄/.test(t) && /- 상자 tile:7,8 .* · 다시 봄\(든 것 없음\)/.test(t), 'the chests and ores of an attempt, each as last seen; the files have none', t);
  } finally { M.LINKS.spatial = was; }
}
// 희귀 자연 채집물 위치 기억 (2026-11-23; design work/2026-11/2026-11-23-희귀채집물/design.md 3.3, 3.5-3): the places the mod keeps
// (memory.json findId …) in about (the known tail, the remembered places), near (희귀 채집물 section, a no-damage hit the
// character met) and find (the remembered group, the 본 적 있는 것 section for the kinds the words name). A memory file
// without the arrays (an older mod) and every other kind keep their text; the links off keep the old part.
{
  console.log('희귀 자연 채집물');
  const T = (play) => 1793770000 + play;
  const mk = (member, mem) => {
    const d = charDir(member);
    fs.writeFileSync(path.join(d, 'events.jsonl'), [E('session_start', 0), E('item_first', 50, { ents: ['item:Slime'], d: { item: 'Slime', count: 1 } })].map((e) => JSON.stringify(e)).join('\n') + '\n');
    fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 1200 }));
    fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ version: 1, seenId: [5501, 5616, 2203, 1500], seenAt: [T(660), T(700), T(400), T(100)], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
    fs.writeFileSync(path.join(d, 'memory.json'), JSON.stringify(mem));
    return M.context({ root: ROOT, world: W, member, game, tile: [45, -23] });
  };
  const withFinds = { findId: [5501, 2203, 5606], findXY: [45, -35, 51, -28, 40, -20], findWH: [2, 2, 1, 1, 1, 1], findFirst: [T(660), T(400), T(800)], findSeen: [T(840), T(1000), T(800)],
    noDmgId: [2203], noDmgXY: [51, -28], noDmgSeen: [T(1000)] };
  const c = mk('rare1', withFinds);
  const ab = M.runQuery(c, { q: 'about', target: 'o:5501' }).text;
  console.log(ab.split('\n').map((l) => '    | ' + l).join('\n'));
  has(ab, 'o:5501 거대 버섯(GiantMushroom) (희귀): 사건 기록 없음 · 직접 본 적 있음(처음 약 9분 전) · 가방에 든 적 없음 — 본 자리 1곳 기억(아래 지금 기억)', 'RARE1: about a find kind with a remembered place: the known tail says it and points below');
  has(ab, '[지금 기억 · o:5501 거대 버섯 기억한 자리 1곳(지금 위치에서 가까운 순)]\n- tile:45,-35(거리 12, 2x2, 처음 본 때 9분 전, 마지막으로 본 때 6분 전, 호스트가 직접 캘 것(스스로 캐지 않음))', 'RARE1: the place, its size, first and last seen');
  const af = M.runQuery(c, { q: 'about', target: 'o:5616' }).text;
  has(af, '가방에 든 적 없음 — 기억한 자리 0곳(다시 보면 자리를 기억함)', 'RARE2: a find kind seen but no place now: said so, as the character knows it (검수 사소 1)', af);
  const nr = M.runQuery(c, { q: 'near', place: 'here', radius: 32 }).text;
  console.log(nr.split('\n').filter((l) => l.includes('희귀') || /o:(5501|2203|5606) /.test(l)).map((l) => '    | ' + l).join('\n'));
  has(nr, '[지금 기억 · 희귀 채집물 3곳(가까운 순)]\n- 호박 애벌레 바위 o:5606 tile:40,-20(거리 6, 마지막으로 본 때 7분 전, 호스트가 직접 캘 것(스스로 캐지 않음))\n- 금광석 바위 o:2203 tile:51,-28(거리 8, 마지막으로 본 때 3분 전, 3분 전 쳐도 체력이 줄지 않았음, 호스트가 직접 캘 것(스스로 캐지 않음))\n- 거대 버섯 o:5501 tile:45,-35(거리 12, 2x2, 마지막으로 본 때 6분 전, 호스트가 직접 캘 것(스스로 캐지 않음))',
    'RARE3: near: every find in the circle, nearest first; the unnamed boulder by its look; a hit without damage the character met (no game data such as a drill)');
  hasNot(nr, '드릴', 'RARE3: no developer fact (drill) in what the character reads');
  const fd = M.runQuery(c, { q: 'find', text: '거대버섯' }).text;
  console.log(fd.split('\n').map((l) => '    | ' + l).join('\n'));
  has(fd, '[지금 기억 · 기억한 거대 버섯(GiantMushroom) o:5501 1곳(지금 위치에서 가까운 순) · 마지막으로 본 때 6분 전]\n- tile:45,-35(거리 12, 호스트가 직접 캘 것(스스로 캐지 않음))', 'RARE4: find: the remembered place');
  has(fd, '[지금 기억 · 본 적 있는 것 1(자리와 별개, 직접 본 적·가방에 든 적)]\n- o:5501 거대 버섯: 직접 본 적 있음(처음 약 9분 전) · 가방에 든 적 없음', 'RARE4: find says it was seen (the 11-23 gap)');
  has(M.runQuery(c, { q: 'find', text: '호박 애벌레 바위' }).text, '기억한 호박 애벌레 바위 o:5606 1곳', 'RARE4: the unnamed boulder found by its look');
  has(M.runQuery(c, { q: 'find', text: '고대 깃털' }).text, '[지금 기억 · 본 적 있는 것 1(자리와 별개, 직접 본 적·가방에 든 적)]\n- o:5616 고대 깃털: 직접 본 적 있음', 'RARE4: seen without a place: find still says seen');
  hasNot(M.runQuery(c, { q: 'find', text: '구리' }).text, '본 적 있는 것', 'RARE4: words naming no find kind: no such section');
  // an older memory file (no arrays): about, near and find as before; every find forgotten (empty arrays): no place now
  const c0 = mk('rare0', { oreXY: [50, -30], oreId: [1500], oreSeen: [T(900)] });
  const ab0 = M.runQuery(c0, { q: 'about', target: 'o:5501' }).text, fd0 = M.runQuery(c0, { q: 'find', text: '거대버섯' }).text, nr0 = M.runQuery(c0, { q: 'near', place: 'here', radius: 32 }).text;
  ok(!nr0.includes('희귀') && !ab0.includes('기억한 자리'), 'RARE5: … no place section in about / near');
  has(fd0, '[지금 기억 · 본 적 있는 것 1(자리와 별개, 직접 본 적·가방에 든 적)]\n- o:5501 거대 버섯: 직접 본 적 있음(처음 약 9분 전) · 가방에 든 적 없음', 'RARE5 (검수 중요-2): find says seen for a find kind seen before the places were kept');
  hasNot(M.runQuery(c0, { q: 'find', text: '조가비' }).text, '본 적 있는 것', 'RARE5: a find kind never seen: no such section');
  has(M.runQuery(mk('rare2', { findId: [], findXY: [], findWH: [], findFirst: [], findSeen: [] }), { q: 'about', target: 'o:5501' }).text, '— 기억한 자리 0곳(다시 보면 자리를 기억함)', 'RARE5: arrays kept, every find forgotten: no place now');
  // the links off: the old part (the tail as before), no section
  const was = { ...M.LINKS }; M.LINKS.spatial = M.LINKS.text = M.LINKS.heard = false;
  try {
    const c3 = mk('rare1', withFinds), off = M.runQuery(c3, { q: 'about', target: 'o:5501' }).text;
  } finally { Object.assign(M.LINKS, was); }
  // near show find (and its Korean names): that section alone
  const sf = M.runQuery(c, { q: 'near', place: 'here', radius: 32, show: ['find'] }), sk = M.runQuery(c, { q: 'near', place: 'here', radius: 32, show: '희귀 채집물' });
  ok(sf.text.includes('[지금 기억 · 희귀 채집물 3곳(가까운 순)]') && !sf.text.includes('광석을 마지막으로') && JSON.stringify(sf.show) === '["find"]' && JSON.stringify(sk.show) === '["find"]' && JSON.stringify(M.nearShow('채집물').names ? [...M.nearShow('채집물').names] : null) === '["find"]',
    'RARE8: near show find (채집물, 희귀, 희귀 채집물): the finds section alone', sf.text.slice(0, 400));
  // the mod's list (Core/AIRareFinds.cs Names) and the bridge's (RARE_FIND_IDS) are the same kinds
  const src = fs.readFileSync(new URL('../../../Assets/AIPlayerSpike/Scripts/Core/AIRareFinds.cs', import.meta.url), 'utf8');
  const names = [...src.slice(src.indexOf('Names ='), src.indexOf('};', src.indexOf('Names ='))).matchAll(/"(\w+)"/g)].map((m) => m[1]);
  const ids = names.map((n) => Object.entries(game.nodes).find(([k, v]) => k.startsWith('o:') && v.name === n)?.[0]).map((k) => +String(k).slice(2)).sort((a, b) => a - b);
  ok(names.length === 13 && JSON.stringify(ids) === JSON.stringify([...M.RARE_FIND_IDS].sort((a, b) => a - b)), 'RARE7: the mod\'s 13 names are the bridge\'s 13 ids (game graph)', JSON.stringify(ids));
}
// ---------------------------------------------------------------- base chest memory exclusion (body.stock v2 baseChests)
console.log('10. base chest memory exclusion (near, near show, about, find; null keeps parity)');
{
  const d = charDir('basechest'), T = (play) => 1793770000 + play;
  const CHEST_ID = +game.byName.get('InventoryChest').slice(2), BAR_ID = +game.byName.get('CopperBar').slice(2);
  fs.writeFileSync(path.join(d, 'events.jsonl'), [E('session_start', 0)].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 1200 }));
  fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ version: 1, seenId: [CHEST_ID, BAR_ID], seenAt: [T(100), T(100)], heldId: [BAR_ID], heldAt: [T(100)], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  fs.writeFileSync(path.join(d, 'memory.json'), JSON.stringify({
    baseSet: 1, baseXY: [0, 0],
    chestId: [CHEST_ID, CHEST_ID, CHEST_ID],
    chestXY: [2, 0, 3, 0, 15, 0],
    chestSeen: [T(1100), T(1100), T(1100)],
    chestPlaced: [1, 1, 0],
    chestOpened: [T(1000), T(1000), T(1000)],
    chestSlots: [18, 10, 18, 12, 18, 14],
    chestItems: [0, BAR_ID, 9, 1, BAR_ID, 4, 2, BAR_ID, 2],
  }));
  const cBase = M.context({ root: ROOT, world: W, member: 'basechest', game, tile: [0, 0] });
  const cNull = M.context({ root: ROOT, world: W, member: 'basechest', game, tile: [0, 0] });
  const cAllBase = M.context({ root: ROOT, world: W, member: 'basechest', game, tile: [0, 0] });
  cBase.baseChests = new Set(['2,0', '3,0']);
  cNull.baseChests = null;
  cAllBase.baseChests = new Set(['2,0', '3,0', '15,0']);

  // near (without show)
  const nMix = M.runQuery(cBase, { q: 'near', place: 'here', radius: 32 }).text;
  const nNull = M.runQuery(cNull, { q: 'near', place: 'here', radius: 32 }).text;
  const nAll = M.runQuery(cAllBase, { q: 'near', place: 'here', radius: 32 }).text;
  ok(nMix.includes('tile:15,0') && !nMix.includes('tile:2,0') && !nMix.includes('tile:3,0') && nMix.includes('[기지 상자 2개 — 최신 내용은 이번 보고의 team.base·chests 참고]'),
    'BASECHEST1: near hides base chests, keeps outside chest, appends 1-line count notice', nMix);
  ok(nNull.includes('tile:2,0') && nNull.includes('tile:3,0') && nNull.includes('tile:15,0') && !nNull.includes('[기지 상자'),
    'BASECHEST1: baseChests=null keeps all chests unchanged', nNull);
  ok(!nAll.includes('지금 기억 · 상자') && !nAll.includes('tile:2,0') && nAll.includes('[기지 상자 3개 — 최신 내용은 이번 보고의 team.base·chests 참고]'),
    'BASECHEST1: near with only base chests emits single notice line with no chest section header', nAll);

  // near with show: ['chest'] (chestSection single filter)
  const sMix = M.runQuery(cBase, { q: 'near', place: 'here', radius: 32, show: ['chest'] }).text;
  const sAll = M.runQuery(cAllBase, { q: 'near', place: 'here', radius: 32, show: ['chest'] }).text;
  ok(sMix.includes('지금 기억 · 상자 1개') && sMix.includes('tile:15,0') && !sMix.includes('tile:2,0') && sMix.includes('[기지 상자 2개 — 최신 내용은 이번 보고의 team.base·chests 참고]'),
    'BASECHEST2: near show chest filters once via chestSection', sMix);
  ok(!sAll.includes('지금 기억 · 상자') && sAll.includes('[기지 상자 3개 — 최신 내용은 이번 보고의 team.base·chests 참고]'),
    'BASECHEST2: near show chest with only base chests returns single notice line', sAll);

  // about item & about chest
  const aBar = M.runQuery(cBase, { q: 'about', target: `o:${BAR_ID}` }).text;
  const aChest = M.runQuery(cBase, { q: 'about', target: `o:${CHEST_ID}` }).text;
  ok(aBar.includes('tile:15,0') && !aBar.includes('tile:2,0') && !aBar.includes('tile:3,0') && aBar.includes('[기지 상자 내용은 이번 보고의 team.base·chests 참고]'),
    'BASECHEST3: about item excludes base chests from inside list and appends tail notice', aBar);
  ok(aChest.includes('기억한 이 상자 1개') && aChest.includes('tile:15,0') && !aChest.includes('tile:2,0') && aChest.includes('[기지 상자 2개 — 최신 내용은 이번 보고의 team.base·chests 참고]'),
    'BASECHEST3: about chest excludes base chests and appends count notice', aChest);

  // find item & find chest
  const fBar = M.runQuery(cBase, { q: 'find', text: '구리 주괴' }).text;
  const fChest = M.runQuery(cBase, { q: 'find', text: '상자' }).text;
  ok(fBar.includes('상자 안 1곳') && fBar.includes('tile:15,0') && !fBar.includes('tile:2,0') && fBar.includes('[기지 상자 내용은 이번 보고의 team.base·chests 참고]'),
    'BASECHEST4: find item excludes base chests from inside list and appends tail notice', fBar);
  ok(fChest.includes('tile:15,0') && !fChest.includes('tile:2,0') && fChest.includes('[기지 상자 2개 — 최신 내용은 이번 보고의 team.base·chests 참고]'),
    'BASECHEST4: find chest excludes base chests and appends count notice', fChest);

  // find chest across multiple chest kinds: single aggregated base-chest notice line
  const CHEST2_KEY = game.byName.get('InventoryAncientChest') || [...game.byName.entries()].find(([k, v]) => k !== 'InventoryChest' && k.includes('Chest') && game.nodes[v]?.ko?.includes('상자'))?.[1];
  const CHEST2_ID = +CHEST2_KEY.slice(2);
  const dMulti = charDir('basechest_multi');
  fs.writeFileSync(path.join(dMulti, 'events.jsonl'), [E('session_start', 0)].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dMulti, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 1200 }));
  fs.writeFileSync(path.join(dMulti, 'known.json'), JSON.stringify({ version: 1, seenId: [CHEST_ID, CHEST2_ID], seenAt: [T(100), T(100)], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  fs.writeFileSync(path.join(dMulti, 'memory.json'), JSON.stringify({
    baseSet: 1, baseXY: [0, 0],
    chestId: [CHEST_ID, CHEST_ID, CHEST2_ID],
    chestXY: [2, 0, 3, 0, 4, 0],
    chestSeen: [T(1100), T(1100), T(1100)],
    chestPlaced: [1, 1, 1],
    chestOpened: [T(1000), T(1000), T(1000)],
    chestSlots: [18, 10, 18, 12, 18, 14],
    chestItems: [],
  }));
  const cMulti = M.context({ root: ROOT, world: W, member: 'basechest_multi', game, tile: [0, 0] });
  cMulti.baseChests = new Set(['2,0', '3,0', '4,0']);
  const fMulti = M.runQuery(cMulti, { q: 'find', text: '상자' }).text;
  const noticeHits = fMulti.match(/\[기지 상자 \d+개 — 최신 내용은 이번 보고의 team\.base·chests 참고\]/g) || [];
  ok(noticeHits.length === 1 && noticeHits[0] === '[기지 상자 3개 — 최신 내용은 이번 보고의 team.base·chests 참고]',
    'BASECHEST5: find chest aggregates base chest notice into a single line across chest kinds', fMulti);

  // Live body.stock base chest recall: !S independence, Korean objKey, canonical role exact match,
  // non-match on "나무 벽"/"요리 솥", about allowed pass without kg.widenView, removed base chest blocked by base_bounds,
  // NoWay separation, table_stale freshness, outpost near hint.
  const dLive = charDir('basechest_live');
  const WOOD_ID = +game.byName.get('Wood').slice(2);
  const FURNACE_ID = +game.byName.get('Furnace').slice(2);
  const HELM_ID = +game.byName.get('CopperHelm').slice(2);
  const WALL_WOOD_ID = +game.byName.get('WallWoodBlock').slice(2);
  fs.writeFileSync(path.join(dLive, 'events.jsonl'), [E('session_start', 0)].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dLive, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 1200 }));
  // Intentionally omit CopperHelm from known.json to test allowed(ctx) pass for opened base chest items without widening ctx.view.
  fs.writeFileSync(path.join(dLive, 'known.json'), JSON.stringify({ version: 1, seenId: [CHEST_ID, BAR_ID, WOOD_ID, FURNACE_ID], seenAt: [T(100), T(100), T(100), T(100)], heldId: [BAR_ID], heldAt: [T(100)], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  // Stale memory.json has old CopperBar=99 at (2,0) and a deleted base chest at (5,0) with CopperBar=77.
  fs.writeFileSync(path.join(dLive, 'memory.json'), JSON.stringify({
    baseSet: 1, baseXY: [0, 0],
    chestId: [CHEST_ID, CHEST_ID, CHEST_ID],
    chestXY: [2, 0, 5, 0, 28, 0],
    chestSeen: [T(1100), T(1100), T(1100)],
    chestPlaced: [1, 1, 0],
    chestOpened: [T(500), T(500), T(1000)],
    chestSlots: [18, 10, 18, 10, 18, 14],
    chestItems: [0, BAR_ID, 99, 1, BAR_ID, 77, 2, BAR_ID, 3],
  }));
  const liveStockRaw = {
    v: 2,
    scopes: {
      know: { label: '아는 상자 합(남의 몫 포함)', summed: 4, items: { CopperBar: 12, Furnace: 2, CopperHelm: 4, WallWoodBlock: 50 }, unseen: [], noway: [{ at: [4, 0], items: { CopperBar: 6 } }] },
      'base:base': { label: '본 기지 상자 합', summed: 3, stale: false, items: { CopperBar: 12, Furnace: 2, CopperHelm: 4, WallWoodBlock: 50 }, unseen: [], noway: [{ at: [4, 0], items: { CopperBar: 6 } }] },
      'base:tile:200,0': { label: '전초기지 tile:200,0 상자 합', summed: 1, stale: true, items: { Wood: 33 }, unseen: [], noway: [] },
    },
    base_lines: [{ base: 'base', line: 0, head: '공용 상자 4개(0초 전 읽음 · 남은 칸 20)', tail: '' }],
    base_bounds: [
      { id: 'base', x: 0, y: 0, r: 20, boxes: [[-10, -10, 10, 10]] },
      { id: 'tile:200,0', x: 200, y: 0, r: 20, boxes: [] },
    ],
    targeted: [],
    outside_lines: [],
    stations: [],
    chests: [
      { key: 'chest:InventoryChest@2,0', id: 'InventoryChest', x: 2, y: 0, base: 'base', opened: true, free: 10, slots: 18, opened_unix: T(1190), noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['mineral'], tag: '[광물]' }, items: { CopperBar: 12 } },
      { key: 'chest:InventoryChest@3,0', id: 'InventoryChest', x: 3, y: 0, base: 'base', opened: true, free: 5, slots: 18, opened_unix: T(1180), noway: false, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'groups', groups: ['placeable'], tag: '[설치물]' }, items: { Furnace: 2, WallWoodBlock: 50 } },
      { key: 'chest:InventoryChest@4,0', id: 'InventoryChest', x: 4, y: 0, base: 'base', opened: true, free: 5, slots: 18, opened_unix: T(1150), noway: true, from_table: true, table_live: true, table_stale: false, prompt_visible: true, role: { kind: 'unused', groups: [], tag: '[안 씀]' }, items: { CopperBar: 6, CopperHelm: 4 } },
      { key: 'chest:InventoryChest@202,0', id: 'InventoryChest', x: 202, y: 0, base: 'tile:200,0', opened: true, free: 12, slots: 18, opened_unix: T(600), noway: false, from_table: true, table_live: true, table_stale: true, prompt_visible: true, role: { kind: 'none', groups: [], tag: '' }, items: { Wood: 33 } },
    ],
  };
  const liveStock = readStock(liveStockRaw);
  const cLive = M.context({ root: ROOT, world: W, member: 'basechest_live', game, tile: [0, 0] });
  cLive.stock = liveStock;
  cLive.baseChests = baseChestKeysOf(liveStock);

  // BASECHEST6: live stock answers current value (12), separates NoWay (6), blocks stale (99) and deleted chest (5,0 / 77) via base_bounds
  const fLiveBar = M.runQuery(cLive, { q: 'find', text: '구리 주괴' }).text;
  ok(fLiveBar.includes('chest:InventoryChest@2,0') && fLiveBar.includes('×12') && fLiveBar.includes('기지 표')
    && fLiveBar.includes('chest:InventoryChest@4,0') && fLiveBar.includes('가는 길 없음') && fLiveBar.includes('×6')
    && !fLiveBar.includes('99') && !fLiveBar.includes('tile:5,0') && !fLiveBar.includes('77') && fLiveBar.includes('tile:28,0'),
    'BASECHEST6: find Korean item returns live stock (12), separates NoWay (6), blocks stale 99 and removed base chest (5,0) via base_bounds', fLiveBar);

  // BASECHEST7: canonical role exact match ("설치물", "안 씀", "[안 씀]") vs non-match ("나무 벽", "요리 솥", "설치물 상자")
  const fPlaceable = M.runQuery(cLive, { q: 'find', text: '설치물' }).text;
  const fUnused = M.runQuery(cLive, { q: 'find', text: '안 씀' }).text;
  const fWoodWall = M.runQuery(cLive, { q: 'find', text: '나무 벽' }).text;
  const fCookPot = M.runQuery(cLive, { q: 'find', text: '요리 솥' }).text;
  const fRolePhrase = M.runQuery(cLive, { q: 'find', text: '설치물 상자' }).text;
  ok(fPlaceable.includes('[지금 기억 · 기지 상자 [설치물] 1개') && fPlaceable.includes('chest:InventoryChest@3,0')
    && fUnused.includes('[지금 기억 · 기지 상자 [안 씀] 1개') && fUnused.includes('chest:InventoryChest@4,0'),
    'BASECHEST7a: find matches exact canonical role words (설치물, 안 씀)', `${fPlaceable}\n---\n${fUnused}`);
  ok(!fWoodWall.includes('기지 상자 [') && !fCookPot.includes('기지 상자 [') && !fRolePhrase.includes('기지 상자 [설치물]'),
    'BASECHEST7b: find does not falsely role-match "나무 벽", "요리 솥", or non-exact "설치물 상자"', `${fWoodWall}\n---\n${fCookPot}\n---\n${fRolePhrase}`);

  // BASECHEST8: about allows opened base chest item (CopperHelm) without widening ctx.view (qGame still closed!)
  const aHelm = M.runQuery(cLive, { q: 'about', target: `o:${HELM_ID}` });
  const gHelm = M.runQuery(cLive, { q: 'game', op: 'how', target: `o:${HELM_ID}` });
  ok(!aHelm.err && aHelm.text.includes('chest:InventoryChest@4,0') && aHelm.text.includes('가는 길 없음 1곳 합 4개')
    && !cLive.view.open.has(`o:${HELM_ID}`) && gHelm.err === 'target',
    'BASECHEST8: about passes allowed(ctx) for opened base chest item while keeping game-open boundary closed', `${aHelm.text}\n---\n${gHelm.text}`);

  // BASECHEST9: near show:["chest"] and without show + outpost stale freshness + outpost hint
  const nFull = M.runQuery(cLive, { q: 'near', place: 'base', radius: 32, show: ['chest'] }).text;
  const nOutpost = M.runQuery(cLive, { q: 'near', place: 'tile:200,0', radius: 32, show: ['chest'] }).text;
  const nNoShow = M.runQuery(cLive, { q: 'near', place: 'base', radius: 32 }).text;
  ok(nFull.includes('[지금 기억 · 기지 상자 3개(접근 가능 2개, 가는 길 없음 1개') && nFull.includes('chest:InventoryChest@2,0')
    && nOutpost.includes('전초기지 tile:200,0') && nOutpost.includes('기지 표·오래됨') && nOutpost.includes('×33')
    && !nNoShow.includes('[지금 기억 · 기지 상자 3개') && nNoShow.includes('전초기지는 {"q":"near","place":"tile:200,0","show":["chest"]}'),
    'BASECHEST9: near show:chest returns live base chests in full mode, stale outpost label, and a 1-line summary with outpost hint without show', `${nFull}\n---\n${nOutpost}\n---\n${nNoShow}`);

  // BASECHEST10: !S independence (no memory.json at all, personal spatial memory is null)
  const dEmptySp = charDir('basechest_empty_sp');
  fs.writeFileSync(path.join(dEmptySp, 'events.jsonl'), [E('session_start', 0)].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dEmptySp, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 1200 }));
  fs.writeFileSync(path.join(dEmptySp, 'known.json'), JSON.stringify({ version: 1, seenId: [BAR_ID], seenAt: [T(100)], heldId: [], heldAt: [], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  const cEmptySp = M.context({ root: ROOT, world: W, member: 'basechest_empty_sp', game, tile: [0, 0] });
  cEmptySp.stock = liveStock;
  cEmptySp.baseChests = baseChestKeysOf(liveStock);
  const eNear = M.runQuery(cEmptySp, { q: 'near', place: 'here', radius: 32, show: ['chest'] }).text;
  const eAbout = M.runQuery(cEmptySp, { q: 'about', target: `o:${BAR_ID}` }).text;
  const eFind = M.runQuery(cEmptySp, { q: 'find', text: '구리 주괴' }).text;
  ok(eNear.includes('chest:InventoryChest@2,0') && eAbout.includes('접근 가능 1곳 합 12개') && eFind.includes('chest:InventoryChest@2,0'),
    'BASECHEST10: near, about, and find query live base chests even when personal spatial memory S is null', `${eNear}\n---\n${eAbout}\n---\n${eFind}`);

  // BASECHEST11: hasChestDetail=false falls back to legacy notice (even with base_bounds & partial opened); opened+null items never prints "비어 있음"
  const corruptStock = readStock({
    ...liveStockRaw,
    base_lines: [],
    chests: [
      { ...liveStockRaw.chests[0], items: 'corrupt' },
      ...liveStockRaw.chests.slice(1),
    ],
  });
  const cCorrupt = M.context({ root: ROOT, world: W, member: 'basechest_live', game, tile: [0, 0] });
  cCorrupt.stock = corruptStock;
  cCorrupt.baseChests = baseChestKeysOf(corruptStock);
  const nCorrupt = M.runQuery(cCorrupt, { q: 'near', place: 'base', radius: 32, show: ['chest'] }).text;
  const corruptLine = liveBaseChestLine(cCorrupt, { key: 'chest:InventoryChest@2,0', id: 'InventoryChest', x: 2, y: 0, base: 'base', opened: true, free: 10, slots: 18, openedUnix: T(1190), noway: false, fromTable: true, tableLive: true, tableStale: false, role: null, items: null }, [0, 0]);
  ok(!corruptStock.hasChestDetail && !nCorrupt.includes('[지금 기억 · 기지 상자') && nCorrupt.includes('[기지 상자 2개 — 최신 내용은 이번 보고의 team.base·chests 참고]')
    && corruptLine.includes('내용 확인 안 됨') && !corruptLine.includes('비어 있음'),
    'BASECHEST11: hasChestDetail=false falls back cleanly without bypassing via base_bounds/opened, and opened+null items prints 내용 확인 안 됨', `${nCorrupt}\n---\n${corruptLine}`);

  // BASECHEST12: outside chest inside non-rectangular base bounding box (base: "") stays visible in near/find/about while absent tile inside base_bounds stays suppressed
  const dConcave = charDir('basechest_concave');
  fs.writeFileSync(path.join(dConcave, 'events.jsonl'), [E('session_start', 0)].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(dConcave, 'exp_state.json'), JSON.stringify({ v: 1, next: nid + 1, play: 1200 }));
  fs.writeFileSync(path.join(dConcave, 'known.json'), JSON.stringify({ version: 1, seenId: [CHEST_ID, BAR_ID], seenAt: [T(100), T(100)], heldId: [BAR_ID], heldAt: [T(100)], tiles: [], tilesAt: [], dropSrc: [], dropItem: [] }));
  // (2,0) live base chest, (5,0) demolished old base chest (absent from stock.chests), (8,8) live outside chest inside ShareBox [-10..10,-10..10]
  fs.writeFileSync(path.join(dConcave, 'memory.json'), JSON.stringify({
    baseSet: 1, baseXY: [0, 0],
    chestId: [CHEST_ID, CHEST_ID, CHEST_ID],
    chestXY: [2, 0, 5, 0, 8, 8],
    chestSeen: [T(1100), T(1100), T(1100)],
    chestPlaced: [1, 1, 0],
    chestOpened: [T(500), T(500), T(1000)],
    chestSlots: [18, 10, 18, 10, 18, 14],
    chestItems: [0, BAR_ID, 99, 1, BAR_ID, 77, 2, BAR_ID, 11],
  }));
  const concaveStock = readStock({
    ...liveStockRaw,
    chests: [
      liveStockRaw.chests[0],
      { key: 'chest:InventoryChest@8,8', id: 'InventoryChest', x: 8, y: 8, base: '', opened: true, free: 14, slots: 18, opened_unix: T(1000), noway: false, from_table: false, table_live: false, table_stale: false, prompt_visible: true, role: { kind: 'none', groups: [], tag: '' } },
    ],
  });
  const cConcave = M.context({ root: ROOT, world: W, member: 'basechest_concave', game, tile: [0, 0] });
  cConcave.stock = concaveStock;
  cConcave.baseChests = baseChestKeysOf(concaveStock);
  const ccNear = M.runQuery(cConcave, { q: 'near', place: 'base', radius: 20, show: ['chest'] }).text;
  const ccFind = M.runQuery(cConcave, { q: 'find', text: '구리 주괴' }).text;
  const ccAbout = M.runQuery(cConcave, { q: 'about', target: `o:${BAR_ID}` }).text;
  ok(ccNear.includes('tile:8,8') && !ccNear.includes('tile:5,0')
    && ccFind.includes('tile:8,8') && !ccFind.includes('tile:5,0') && !ccFind.includes('77')
    && ccAbout.includes('tile:8,8') && !ccAbout.includes('tile:5,0'),
    'BASECHEST12: outside chest (base:"") inside bounding box stays visible in near/find/about while absent tile (5,0) is suppressed', `${ccNear}\n---\n${ccFind}\n---\n${ccAbout}`);
}
fs.rmSync(ROOT, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
