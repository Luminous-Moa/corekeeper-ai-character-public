// explore-dir.mjs with a stand-in model (no model is called): the text of the direction question and of the deep thought's
// block, the choices shuffled the same way for the same ask_id, the answer read, the time limit and the closed connection
// reaching the model call, a wrong body refused, one log line; then POST /v1/explore-dir of a real bridge.mjs in a temporary
// home whose fetch is replaced before it starts.
// Run: node test/explore-dir.test.mjs
import fs from 'node:fs';
import http from 'node:http';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { angleDiffDeg, choicesOf, createExploreDir, extractDeepTargetCoord, extractGoalCoord, readFar, renderBearingFactLine, renderDeepBlock, RULE, SYSTEM } from '../explore-dir.mjs';
import { readObsFacts } from '../obsfacts.mjs';
import { makeTable } from '../llm/table.mjs';
import { putSecret } from '../llm/secrets.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'explore-dir-test-'));
let child = null;
process.on('exit', () => { child?.kill(); try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);

// the example of the contract between the mod and the bridge: the C# test of the question's body has the same text
const EXAMPLE = `{"v":1,"member":"gemini","world":"e9c5e193243d3aa937c9c0b8864e2083","ask_id":7,"limit_ms":8000,"ask":"blocked",
 "me":{"x":-21,"y":20,"hp":239,"max_hp":239,"hunger":58},
 "reason":"미탐사 외곽을 탐험해 금광석을 찾음","needs":[{"item":"GoldOre","n":12},{"item":"IronOre","n":null}],
 "last":{"d":1,"at":1766700000},
 "far":{"base":{"main":true,"x":0,"y":0},"at":1766700800,"from":[-21,20],
  "dirs":[[388,22,239],[412,140,151],[432,210,30],[401,150,-140],[427,-20,-250],null,[396,-230,10],[406,-150,170]],
  "exp":[{"d":1,"block":[1,1766700780]},{"d":2,"down":[2,1766698400,"Caveling"],"fled":[1,1766700200]}],
  "events":[["pick",140,151,1766699800,1],["arrived",140,151,1766700260],["blocked",150,155,1766700780,1]],
  "mates":[{"id":"gpt","angle":null,"to":[-120,-160]},{"id":"claude","angle":null,"to":null}]},
 "ores":[[4,"GoldOre",21,249],[2,"CopperOre",75,166]]}`;
const example = (o = {}) => ({ ...JSON.parse(EXAMPLE), ...o });
const NOW = 1766700840_000;
const names = { claude: 'Claude', gpt: 'ChatGPT', gemini: 'Gemini', grok: 'Grok' };
const KO = { GoldOre: '금광석', IronOre: '철광석', CopperOre: '구리 광석' };
const itemNames = { translateText: (s) => KO[s] ?? s };
const HINT = { on: true, angle: { v: 90, at: 1 }, goal: '동쪽 땅을 넓히며 새 광석을 찾는다', why: '가까운 철이 줄었고, 동쪽은 아직 본 곳이 적다' };

function rig({ reply = () => ({ pick: 'c1', why: '까닭' }), hint = HINT, cfg = {}, call = null } = {}) {
  const sent = [], logs = [], hints = [];
  const llm = { call: call || (async (o) => { sent.push(o); const r = reply(o); return typeof r === 'string' ? { ok: true, text: r } : r.error ? { ok: false, text: '', ...r } : { ok: true, text: JSON.stringify(r), usage: { input: 900, output: 30 } }; }) };
  const ask = createExploreDir({ llm, table: makeTable(cfg), itemNames, names, now: () => NOW, log: (o) => logs.push(o), strategy: { exploreHint: (o) => { hints.push(o); return hint; } } });
  return { ask, sent, logs, hints };
}
const turnOf = async (body, hint) => { const r = rig({ hint }); await r.ask(body); return r.sent[0].turn; };

console.log('1. the question');
{
  const r = rig(), { status, out } = await r.ask(example()), o = r.sent[0];
  const choices = choicesOf(readFar(example().far).value, 7);
  const want = `[나]
이름: Gemini
상태: 체력 239/239, 배고픔 58/100(높을수록 배부름)
지금 탐험하는 까닭: 미탐사 외곽을 탐험해 금광석을 찾음
지금 필요한 재료: 금광석 12개, 철광석

[탐험 상황]
기준점은 본 기지 (0,0)이고 방향은 기지에서 본 방향이다. 0도=북, 시계 방향.
내 위치: (-21,20), 기지에서 북서쪽 29칸
심층이 정한 방향: 동(90도). 심층의 지금 방향: 동쪽 땅을 넓히며 새 광석을 찾는다
심층의 까닭: 가까운 철이 줄었고, 동쪽은 아직 본 곳이 적다
앞서 고른 방향: 북동(45도), 14분 전
지금 묻는 까닭: 가다가 길이 막혀 되돌아옴

[방향마다 겪은 일]
북: 특별한 일 없음
북동: 길이 막혀 되돌아옴 1번(마지막 1분 전)
동: Caveling에게 2번 쓰러짐(마지막 41분 전), 적에게 밀려 물러남 1번(마지막 11분 전), 본 광석 구리 광석 75곳(가장 가까운 곳 166칸)
남동: 특별한 일 없음
남: 본 광석 금광석 21곳(249칸)
남서: 특별한 일 없음
서: 특별한 일 없음
북서: 특별한 일 없음

[동료가 향하는 쪽]
ChatGPT: 남서(225도) 쪽 (-120,-160)으로 가는 중
Claude: 먼 탐험 중이 아님

[지금까지 있었던 일 — 오래된 것부터]
17분 전: 북동(45도)으로 고름, 목적지 (140,151)
10분 전: 북동쪽 (140,151)에 도착
1분 전: 북동쪽으로 가다 (150,155)에서 길이 막혀 더 가지 못함

[고를 수 있는 방향]
${choices.map((c) => `${c.code}: ${c.text}`).join('\n')}`;
  ok(o.turn === want, 'the turn of the contract\'s example', o.turn);
  ok(o.system === SYSTEM && o.system.startsWith('코어키퍼 캐릭터가 탐험할 방향을 정한다. 이 캐릭터가') && o.system.endsWith('걸어서 갈 수 있다. 답은 {"pick":"c1","why":"한 줄 근거"} JSON 하나만 출력한다.'), 'the system');
  ok(o.tag === 'role:exploreDir' && o.way === 'claude-cli' && o.model === 'claude-haiku-5-5' && o.effort === 'low' && o.timeoutMs === 8000 && !('choices' in o), 'the call: the role\'s way, model and effort, limit_ms as its time limit');
  ok(same(r.hints, [{ world: example().world, member: 'gemini' }]), 'the deep thought\'s direction is asked for this world and member');
  ok(status === 200 && same(out, { ok: true, ask_id: 7, dir: choices[0].dir, why: '까닭', ms: 0, way: 'claude-cli', model: 'claude-haiku-5-5' }), 'the reply', JSON.stringify(out));
  ok(r.logs.length === 1 && r.logs[0].turn === want && r.logs[0].system === SYSTEM && r.logs[0].dir === choices[0].dir && r.logs[0].raw === '{"pick":"c1","why":"까닭"}'
    && r.logs[0].ask === 'blocked' && r.logs[0].usage.output === 30 && r.logs[0].error === null && r.logs[0].gone === false && r.logs[0].choices.length === 7, 'one log line with what was sent, the choices and the answer');
}
{
  const bare = example({ ask: 'leave', reason: '', needs: [], last: null, ores: [] });
  Object.assign(bare.far, { base: { main: false, x: 0, y: 0 }, exp: [], events: [], mates: [] });
  const t = await turnOf(bare, { on: false });
  ok(!/까닭: 미탐사|심층의|앞서 고른|동료가 향하는|있었던 일/.test(t) && t.includes('지금 필요한 재료: 따로 없음\n') && t.includes('기준점은 코어 (0,0)이고 방향은 코어에서 본 방향이다.')
    && t.includes('코어에서 북서쪽 29칸\n심층이 정한 방향: 아직 없음\n지금 묻는 까닭: 가까이에 탐험할 새 곳이 다 떨어짐\n') && (t.match(/특별한 일 없음/g) || []).length === 8,
    'nothing known: the lines without a value are left out, no base counts from the core, the deep thought off is "아직 없음"', t);
  ok((await turnOf(bare, { on: true, angle: null, goal: '기지를 안정시킨다', why: '' })).includes('\n심층이 정한 방향: 아직 없음. 심층의 지금 방향: 기지를 안정시킨다\n지금 묻는'), 'the deep thought with a course but no angle and no reason');
  const walk = example(); walk.far.events = [['widen', 171, 160, 1766700700, 1], ['pick', 171, 160, 1766700700, 1], ['blocked', 150, 155, 1766700780, 1]];
  walk.ores = [[0, 'CopperOre', 90, 9], [0, 'TinOre', 80, 9], [0, 'Coal', 70, 9], [0, 'IronOre', 1, 50]];
  const w = await turnOf(walk);
  ok(w.includes('\n1분 전: 북동쪽 (171,160)으로 가다 (150,155)에서 길이 막혀 더 가지 못함\n'), 'a walk cut off names where it was going when the pick before it is there');
  ok(w.includes('\n2분 전: 정해진 방향에 갈 수 있는 새 땅이 없어 북동(45도) 쪽 (171,160)까지 넓혀 고름\n2분 전: 북동(45도)으로 고름, 목적지 (171,160)\n'), 'a direction widened before a pick is told');
  ok(w.includes('\n북: 본 광석 철광석 1곳(가장 가까운 곳 50칸), 구리 광석 90곳(9칸), TinOre 80곳(9칸)\n'), 'ores: the needed ones first, then the many, three kinds a direction');
}

console.log('2. choices and answers');
{
  const far = readFar(example().far).value, of = (id) => choicesOf(far, id);
  ok(same(of(7), of(7)) && new Set([1, 2, 3, 4, 5, 6].map((id) => of(id)[0].dir)).size > 1 && of(3).every((c, i) => c.code === `c${i + 1}`)
    && same(of(3).map((c) => c.dir).sort(), [0, 1, 2, 3, 4, 6, 7]), 'the same ask_id gives the same order, others another; a direction out of reach is not a choice');
  const get = async (reply) => { const r = rig({ reply }); const { status, out } = await r.ask(example()); return { status, ...out, logged: r.logs[0].error }; };
  const said = await get(() => '생각해 보면\n```json\n{"pick":"c3","why":"금광석 쪽"}\n```');
  ok(said.ok && said.dir === of(7)[2].dir && said.why === '금광석 쪽', 'an answer inside other words is read');
  for (const [what, reply, error] of [['a code not in the list', () => ({ pick: 'c8' }), 'parse'], ['no JSON', () => '동쪽', 'parse'], ['no pick', () => ({ why: 'x' }), 'parse'],
    ['the time limit', () => ({ error: 'timeout', detail: 'timeout: x' }), 'timeout'], ['logged out', () => ({ error: 'login', detail: 'not logged in' }), 'login'], ['an empty answer', () => ({ error: 'empty', detail: 'empty: x' }), 'parse']]) {
    const g = await get(reply);
    ok(g.status === 200 && g.ok === false && g.ask_id === 7 && g.error === error && g.logged === error && typeof g.detail === 'string' && !('dir' in g), `${what}: 200 with ok false and ${error}`, JSON.stringify(g));
  }
  const cfg = { roles: { exploreDir: { way: 'gemini-decision', model: 'gemini-decision-1', effort: 'none' } } }, d = rig({ cfg });
  const res = await d.ask(example()), o = d.sent[0];
  ok(res.out.ok && res.out.way === 'gemini-decision' && o.system === RULE && o.turn.endsWith('길이 막혀 더 가지 못함') && !o.turn.includes('[고를 수 있는 방향]') && same(o.choices, of(7).map(({ code, text }) => ({ code, text }))),
    'a decision model gets the rule, the situation and the choices apart');
}

console.log('3. a closed connection, a wrong body');
{
  let aborted = false;
  const r = rig({ call: (o) => new Promise((res) => o.signal.addEventListener('abort', () => { aborted = true; res({ ok: false, text: '', error: 'aborted', detail: 'aborted: x' }); })) });
  const ac = new AbortController(), p = r.ask(example(), { signal: ac.signal });
  ac.abort();
  ok((await p).out.error === 'aborted' && aborted && r.logs[0].gone === true, 'the caller\'s signal ends the model call; the log says the connection was gone');
  const far = (o) => example({ far: { ...example().far, ...o } });
  for (const [what, body] of [['nothing', null], ['another version', example({ v: 2 })], ['an unknown member', example({ member: 'bob' })], ['a world that is no guid', example({ world: '../x' })], ['no ask_id', example({ ask_id: null })],
    ['a limit of 0', example({ limit_ms: 0 })], ['an unknown ask', example({ ask: 'toString' })], ['no hunger', example({ me: { x: 1, y: 1, hp: 1, max_hp: 1 } })], ['ores of direction 8', example({ ores: [[8, 'A', 1, 1]] })],
    ['far missing', example({ far: undefined })], ['seven directions', far({ dirs: Array(7).fill(null) })], ['no direction in reach', far({ dirs: Array(8).fill(null) })]]) {
    const b = rig(), { status, out } = await b.ask(body);
    ok(status === 400 && out.ok === false && out.detail && !b.sent.length, `${what}: 400, no call (${out.detail})`);
  }
}

console.log('4. the deep thought\'s block');
{
  const at = (h, m) => Math.floor(new Date(2026, 11, 27, h, m).getTime() / 1000), nowMs = at(14, 33) * 1000;
  const raw = {
    base: { main: true, x: 12, y: -8 }, at: at(14, 32), from: [-21, 20],
    dirs: [[296, 22, 239], [312, 140, 151], [381, 210, 30], [340, 150, -140], null, [330, -120, -160], [335, -230, 10], [350, -150, 170]],
    exp: [{ d: 2, down: [2, at(14, 21), 'Caveling'], block: [1, at(14, 28)] }],
    events: [['arrived', 1, 1, at(13, 50)], ['arrived', 120, 4, at(14, 10)], ['unknown', 1, 1, at(14, 15)], ['widen', 140, 151, at(14, 21), 1], ['pick', 140, 151, at(14, 21), 1]],
    mates: [{ id: 'gpt', angle: 180, to: [-120, -160] }, { id: 'gemini', angle: null, to: null }],
  };
  const obs = readObsFacts({ v: 1, suppressed_craft_items: ['A'], far_explore: raw }), far = obs.farExplore;
  const block = (o) => renderDeepBlock({ far, names, nowMs, ...o });
  const lines = block({ angle: { v: 90, at: at(14, 2) * 1000 } }).split('\n');
  ok(obs.known && !obs.warning && lines[0] === '[탐험 방향]' && lines.length === 7
    && lines[1] === '기준점은 본 기지 (12,-8)이고 각도는 여기서 잰다(0=북, 시계 방향: 90=동, 180=남, 270=서). 아래는 14:32에 (-21,20)에서 기억한 길로 걸어서 닿는, 아직 보지 않은 땅 가운데 방향마다 가장 가까운 곳이다. 그 너머에 무엇이 있는지는 아직 아무도 모른다.'
    && lines[2] === '- 북(0) 296걸음 (22,239) · 북동(45) 312걸음 (140,151) · 동(90) 381걸음 (210,30) · 남동(135) 340걸음 (150,-140) · 남(180) 걸어서 닿는 새 땅 없음 · 남서(225) 330걸음 (-120,-160) · 서(270) 335걸음 (-230,10) · 북서(315) 350걸음 (-150,170)'
    && lines[3] === '겪은 일: 동 — Caveling에게 2번 쓰러짐(마지막 12분 전), 길이 막혀 되돌아옴 1번(마지막 5분 전)'
    && lines[4] === '지금 정한 각도: 90(동), 14:02에 정함. 그 뒤 14:10 (120,4) 도착, 14:21 정해진 방향에 갈 수 있는 새 땅이 없어 북동(45) 쪽까지 넓힘, 14:21 북동(45) 쪽을 고름.'
    && lines[5] === '동료: ChatGPT 정한 각도 180, 지금 남서(225) 쪽 (-120,-160)으로 가는 중 · Gemini 정한 각도 없음'
    && lines[6].startsWith('"explore_angle": 앞으로 넓혀 갈 방향을'), 'the block; only what happened since the angle was set', lines.join('\n'));
  ok(block({}).includes('\n지금 정한 각도: 없음(떠날 때마다 상황을 보고 고른다)\n') && renderDeepBlock({ far: null, names, nowMs }) === ''
    && renderDeepBlock({ far: null, bad: '"동쪽"', names, nowMs }) === '직전 답의 explore_angle "동쪽"은 0~359 정수나 null이 아니어서 쓰지 않았다. 앞의 값이 이어진다.'
    && block({ bad: '360' }).startsWith('직전 답의 explore_angle 360은 '), 'no angle; no facts: no block; a wrong answer is told, with the block or alone');
  const badFar = readObsFacts({ v: 1, suppressed_craft_items: ['A'], far_explore: { ...raw, dirs: [] } }), none = readObsFacts({ v: 1, suppressed_craft_items: ['A'] });
  ok(badFar.known && same(badFar.suppressedCraftItems, ['A']) && badFar.farExplore === null && badFar.warning.startsWith('body.obs_facts far_explore bad dirs:') && none.farExplore === null && none.warning === '',
    'obs_facts: a wrong far_explore is left out with a warning, the rest stays; one without it has no warning');
}

console.log('4b. renderBearingFactLine');
{
  const mkRep = (tile, baseWhere = '코어 구역 (0,0) (기본값)', goalWhere = '') => ({
    state: {
      body: { me: { tile } },
      world: { base: { where: baseWhere } },
      work: goalWhere ? { goal_now: { where: goalWhere } } : {},
    },
  });
  // Collinear north (r24) and off-axis (non-collinear) goto
  const gNorth = renderBearingFactLine({
    report: mkRep('0,350', '코어 구역 (0,0) (기본값)', 'tile:31,444'),
    goal: { known: true, now: { do: 'goto' } },
  });
  ok(gNorth === '[방위 사실] 현재 위치 (0,350) · 목표 (31,444)은 현재에서 북쪽(18°), 99칸 (코어(0,0) 기준 북쪽 4°) (좌표축 +x=동, +y=북)',
    'goto north collinear shows relative and core bearings', gNorth);

  const gOffAxis = renderBearingFactLine({
    report: mkRep('0,350', '코어 구역 (0,0) (기본값)', 'boss:SlimeBoss@150,300'),
    goal: { known: true, plan_now: { do: 'hunt' } },
  });
  ok(gOffAxis === '[방위 사실] 현재 위치 (0,350) · 목표 (150,300)은 현재에서 동쪽(108°), 158칸 (코어(0,0) 기준 북동쪽 27°) (좌표축 +x=동, +y=북)',
    'off-axis hunt distinguishes relative bearing (108°) from core bearing (27°)', gOffAxis);

  // goto base without main base falls back to core (0,0); with main base uses main base coords
  const gBaseFallback = renderBearingFactLine({
    report: mkRep('0,-100', '코어 구역 (0,0) (기본값)', 'base'),
    goal: { known: true, now: { do: 'goto' } },
  });
  ok(gBaseFallback === '[방위 사실] 현재 위치 (0,-100) · 목표 (0,0)은 현재에서 북쪽(0°), 100칸 (좌표축 +x=동, +y=북)',
    'goto base without main base falls back to core (0,0) and omits redundant base-to-base paren', gBaseFallback);

  const gGraveMain = renderBearingFactLine({
    report: mkRep('10,20', '본 기지 (-40,10)', 'tile:10,-80'),
    goal: { known: true, now: { do: 'recover_grave' } },
  });
  ok(gGraveMain.includes('목표 (10,-80)은 현재에서 남쪽(180°), 100칸 (본 기지(-40,10) 기준 남동쪽 151°)'),
    'recover_grave with main base reports relative south and main-base bearing', gGraveMain);

  // explore with angle:N + deep target from goal/roadmap + angleDiffDeg wraparound; action_rules excluded
  ok(angleDiffDeg(0, 355) === 5 && angleDiffDeg(355, 0) === 5 && angleDiffDeg(180, 0) === 180,
    'angleDiffDeg handles 0/355 wraparound');
  ok(extractDeepTargetCoord({ goal: '기지 정비', roadmap: [], action_rules: ['위험 시 (99,99)로 이동'] }) === null
    && same(extractDeepTargetCoord({ goal: '준비', roadmap: ['1단계', '북쪽 tile:31,444 이동'] }), [31, 444]),
    'extractDeepTargetCoord scans goal -> roadmap only and ignores action_rules');

  const gExplore = renderBearingFactLine({
    report: mkRep('0,350', '코어 구역 (0,0) (기본값)', 'angle:355'),
    goal: { known: true, now: { do: 'explore' } },
    stratBrief: { goal: '북쪽 (31,444) 탐색', roadmap: [] },
  });
  ok(gExplore === '[방위 사실] 현재 위치 (0,350), 코어(0,0)에서 북쪽(0°), 350칸 · 탐험 희망 방향 355°(북쪽) · 심층 목표 (31,444)은 현재에서 북쪽(18°), 99칸 (코어 기준 북쪽 4°, 탐험 희망 방향과 9° 차이) (좌표축 +x=동, +y=북)',
    'explore uses DIRS[dirOfAngle], same-base angleDiffDeg wraparound, and desired-direction wording', gExplore);

  // Safe omissions: current == target (angle === null), missing coords, non-movement goals
  ok(renderBearingFactLine({ report: mkRep('10,20', '코어 구역 (0,0) (기본값)', 'tile:10,20'), goal: { known: true, now: { do: 'goto' } } }) === ''
    && renderBearingFactLine({ report: mkRep('10,20', '코어 구역 (0,0) (기본값)', ''), goal: { known: true, now: { do: 'goto' } } }) === ''
    && renderBearingFactLine({ report: mkRep('10,20', '코어 구역 (0,0) (기본값)', 'station:Workbench@10,30'), goal: { known: true, now: { do: 'craft' } } }) === ''
    && renderBearingFactLine({ report: mkRep(''), goal: { known: true, now: { do: 'explore' } } }) === ''
    && extractGoalCoord('core') && same(extractGoalCoord('core'), [0, 0]),
    'renderBearingFactLine safely returns empty string when current==target, coords missing, or non-movement goal');
}

if (process.platform !== 'win32') console.log('  SKIPPED: the bridge\'s endpoint (the key store needs Windows)');
else {
  console.log('5. POST /v1/explore-dir');
  const seen = path.join(T, 'fetch.jsonl');
  fs.writeFileSync(path.join(T, 'fetch.mjs'), `import fs from 'node:fs';
let n = 0;
globalThis.fetch = (url, o) => { const first = n++ === 0; fs.appendFileSync(${JSON.stringify(seen)}, JSON.stringify({ url, body: JSON.parse(o.body) }) + '\\n');
  return first ? Promise.resolve(new Response(JSON.stringify({ answers: { m: { choice: 'c2', probabilities: { c2: 0.713 } } } })))
    : new Promise((_, no) => o.signal.addEventListener('abort', () => { fs.appendFileSync(${JSON.stringify(seen)}, '"aborted"\\n'); no(o.signal.reason); })); };`);
  const way = { way: 'gemini-api', model: 'gemini-4-helium', effort: 'low' };
  fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: path.join(T, 'AIPlayers'), kgData: path.join(T, 'none'), upperStrategy: false, surfaceMultiturn: false,
    characters: { claude: way, gpt: way, gemini: way, grok: way }, roles: { front: way, roleCheck: way, exploreDir: { way: 'gemini-decision', model: 'gemini-decision-1', effort: 'none' } } }));
  await putSecret(T, 'gemini_key', 'AIzaSyFAKEexplore_gemini_key_0123456789abc');
  const port = await new Promise((res) => { const s = net.createServer(); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
  const env = { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_PORT: String(port), MEM_FRONT: '0' };
  for (const k of ['AI_BRIDGE_LOGS', 'AI_BRIDGE_FAKE_CHAT', 'AI_BRIDGE_MEMBERS']) delete env[k];
  child = spawn(process.execPath, ['--import', pathToFileURL(path.join(T, 'fetch.mjs')).href, path.join(HERE, '..', 'bridge.mjs')], { env, stdio: ['ignore', 'pipe', 'pipe'] });
  let text = ''; child.stdout.on('data', (d) => (text += d)); child.stderr.on('data', (d) => (text += d));
  const until = async (f) => { for (let i = 0; i < 300 && !f(); i++) await new Promise((r) => setTimeout(r, 50)); return !!f(); };
  const lines = (f) => { try { return fs.readFileSync(f, 'utf8').trim().split('\n').map((l) => JSON.parse(l)); } catch { return []; } };
  const post = (data, { closeWhen } = {}) => new Promise((resolve) => {
    const req = http.request({ host: '127.0.0.1', port, path: '/v1/explore-dir', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => { let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => resolve({ status: res.statusCode, out: JSON.parse(t) })); });
    req.on('error', () => resolve({ status: 0 }));
    req.end(data);
    if (closeWhen) until(closeWhen).then(() => req.destroy());
  });
  ok(await until(() => text.includes('listening')) && text.includes('ai-bridge: explore direction gemini-decision gemini-decision-1 none ready'), 'the bridge starts and says which model picks the direction', text.slice(-600));
  const a = await post(EXAMPLE), b = await post('{'), log = path.join(T, 'logs', 'explore-dir.jsonl');
  ok(a.status === 200 && a.out.ok && a.out.dir === choicesOf(readFar(example().far).value, 7)[1].dir && a.out.why === '확률 0.71' && a.out.way === 'gemini-decision' && b.status === 400, 'the example is answered through the decision model; a body that is not JSON is 400', JSON.stringify([a, b]));
  await post(EXAMPLE, { closeWhen: () => lines(seen).length === 2 });
  ok(await until(() => lines(seen).at(-1) === 'aborted' && lines(log).length === 2) && lines(log)[1].gone === true && lines(log)[1].error === 'aborted' && lines(log)[0].dir === a.out.dir, 'the mod closing the connection ends the model\'s request; explore-dir.jsonl has a line for each question', JSON.stringify(lines(log).map((l) => [l.gone, l.error])));
}

console.log(fails ? `${fails}/${checks} FAILED` : `EXPLORE DIR: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
