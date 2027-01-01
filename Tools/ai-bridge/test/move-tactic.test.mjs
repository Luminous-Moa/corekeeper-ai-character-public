// move-tactic.mjs with a stand-in model (no live model called): schema validation (400 cases),
// concurrent duplicate defense (409 vs parallel other member 200), text model parsing & hold_sec 4..8 clamping,
// decision model choices mapping (gemini-decision, liquid-decision, celeris-decision), signal abort & log lines,
// and POST /v1/move-tactic on real bridge.mjs (including celeris-decision array wire format).
// Run: node test/move-tactic.test.mjs
import fs from 'node:fs';
import http from 'node:http';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { MOVE_BLOCKS, MOVE_TRIGGERS, RULE, SYSTEM, bodyProblem, choicesOf, createMoveTactic, parseTextReply, situationText } from '../move-tactic.mjs';
import { makeTable } from '../llm/table.mjs';
import { putSecret } from '../llm/secrets.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'move-tactic-test-'));
let child = null;
process.on('exit', () => { child?.kill(); try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
process.once('SIGINT', () => process.exit(130));

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);

const NAMES = { claude: 'Claude', gpt: 'ChatGPT', gemini: 'Gemini', grok: 'Grok' };
const EXAMPLE = {
  v: 1,
  member: 'gemini',
  world: '0123456789abcdef0123456789abcdef',
  ask_id: 12,
  goal_rev: 7,
  limit_ms: 10000,
  trigger: 'hazard_exit_bounce',
  goal: {
    kind: 'goto',
    label: 'tile:280,-32',
    dist: 27.0,
    walk_only: false,
  },
  me: {
    hp: 252,
    max_hp: 300,
    hp_pct: 84,
    potions: 7,
    heal_foods: 20,
    pick_dmg: 401,
    pick_dur_pct: 100,
    can_mine: true,
  },
  options: {
    floor: {
      present: true,
      kind: 'acid',
      tiles: 3,
      tick_dmg: 12,
      route_steps: 31,
    },
    detour: {
      present: true,
      steps: 42,
      extra_steps: 10,
      floor_tiles: 0,
    },
    dig: {
      present: true,
      steps: 55,
      walls: 5,
      wall_cap: 4,
      est_hits: 18,
      floor_tiles: 0,
      explosive: false,
    },
    other_dry_exits: 0,
  },
  recent: {
    bounces: 2,
    window_sec: 4.0,
    prev_block: null,
    prev_failed_why: null,
  },
  allowed_blocks: ['detour_dry', 'breach_floor', 'dig_through', 'replan_upper'],
};
const example = (over = {}) => ({ ...JSON.parse(JSON.stringify(EXAMPLE)), ...over });

function rig({ reply = () => ({ block: 'detour_dry', hold_sec: 6, why: '마른 우회' }), cfg = {}, call = null } = {}) {
  const sent = [], logs = [];
  const llm = {
    call: call || (async (o) => {
      sent.push(o);
      const r = await reply(o);
      if (typeof r === 'string') return { ok: true, text: r };
      if (r.error) return { ok: false, text: '', ...r };
      return { ok: true, text: JSON.stringify(r), usage: { input: 420, output: 20 } };
    }),
  };
  const ask = createMoveTactic({ llm, table: makeTable(cfg), names: NAMES, log: (o) => logs.push(o), now: () => 1766700840_000 });
  return { ask, sent, logs };
}

function extended() {
  const b = example({ trigger: 'fled_zone_blocked', allowed_blocks: [...MOVE_BLOCKS] });
  Object.assign(b.me, { has_hoe: true, hoe_size: 3, hoe_dur_pct: 92 });
  b.options.floor.breach_dmg = 42;
  b.options.hoe = { present: true, tiles: 3, est_presses: 1, hoe_dmg: 0 };
  b.options.fled = { present: true, flights: 1, cause: 'health', defer_left_sec: 0, gate_open: false, dist_to_base: 180 };
  return b;
}

{
  const r = rig({ reply: () => ({ block: 'hoe_floor' }) });
  const res = await r.ask(extended());
  const text = r.sent[0]?.turn ?? '';
  ok(res.status === 200 && res.out.block === 'hoe_floor' && text.includes('breach_dmg=42') && text.includes('hoe_dmg=0')
    && text.includes('extra_steps=+10') && text.includes('fled: present=true flights=1 cause=health') && text.includes('hoe_dur_pct=92%'),
    'extended v1 separates breach, hoe, extra steps and fled facts');
  ok(same(r.logs[0]?.input_summary, { breach_dmg: 42, hoe_dmg: 0, hoe_tiles: 3, extra_steps: 10,
    fled: { present: true, flights: 1, cause: 'health', defer_left_sec: 0, gate_open: false } }), 'extended input summary');
  for (const [field, value] of [['options.hoe.hoe_dmg', 1], ['options.hoe', null], ['options.fled.cause', 'unknown'],
    ['options.fled.defer_left_sec', -1], ['options.fled.gate_open', 1], ['me.has_hoe', 1], ['me.hoe_size', -1],
    ['me.hoe_dur_pct', 101], ['options.floor.breach_dmg', '42']]) {
    const b = extended();
    const keys = field.split('.');
    const k = keys.pop();
    keys.reduce((o, key) => o[key], b)[k] = value;
    ok((await r.ask(b)).status === 400, `400 on invalid ${field}`);
  }
}

console.log('1. schema validation (400 cases) & pure numeric situationText');
{
  ok(bodyProblem(example(), NAMES) === null, 'valid example passes bodyProblem');
  const txt = situationText(example(), NAMES);
  ok(txt.includes('hp=252/300 (84%)') && txt.includes('tiles=3 tick_dmg=12 route_steps=31') && txt.includes('walls=5 wall_cap=4'),
    'situationText renders pure numeric facts', txt);

  const badCases = [
    ['null body', null],
    ['wrong v', example({ v: 2 })],
    ['unknown member', example({ member: 'bob' })],
    ['invalid world guid', example({ world: 'not-a-guid' })],
    ['negative ask_id', example({ ask_id: -1 })],
    ['negative goal_rev', example({ goal_rev: -1 })],
    ['limit_ms too low', example({ limit_ms: 999 })],
    ['limit_ms too high', example({ limit_ms: 30001 })],
    ['unknown trigger', example({ trigger: 'random_trigger' })],
    ['bad me max_hp 0', (() => { const b = example(); b.me.max_hp = 0; return b; })()],
    ['bad options.other_dry_exits negative', (() => { const b = example(); b.options.other_dry_exits = -1; return b; })()],
    ['bad recent.prev_block unknown', (() => { const b = example(); b.recent.prev_block = 'teleport'; return b; })()],
    ['empty allowed_blocks', example({ allowed_blocks: [] })],
    ['unknown block in allowed_blocks', example({ allowed_blocks: ['detour_dry', 'fly'] })],
    ['duplicate block in allowed_blocks', example({ allowed_blocks: ['replan_upper', 'replan_upper'] })],
  ];
  for (const [what, body] of badCases) {
    const r = rig();
    const { status, out } = await r.ask(body);
    ok(status === 400 && out.ok === false && out.error === 'bad request' && typeof out.detail === 'string' && !r.sent.length,
      `400 on ${what} (${out.detail})`);
  }
}

console.log('2. concurrency 409 defense & cross-member parallelism');
{
  let releaseGemini;
  const gate = new Promise((res) => { releaseGemini = res; });
  const r = rig({
    call: async (o) => {
      if (o.turn.includes('member=Gemini')) await gate;
      return { ok: true, text: JSON.stringify({ block: 'detour_dry', hold_sec: 5, why: 'ok' }) };
    },
  });
  const pGem1 = r.ask(example({ member: 'gemini', ask_id: 1 }));
  const pGemDup = await r.ask(example({ member: 'gemini', ask_id: 2 }));
  const pClaude = await r.ask(example({ member: 'claude', ask_id: 3 }));
  releaseGemini();
  const rGem1 = await pGem1;
  ok(pGemDup.status === 409 && pGemDup.out.ok === false && pGemDup.out.error === 'busy' && pGemDup.out.detail === 'already in flight'
    && pGemDup.out.ask_id === 2 && pGemDup.out.goal_rev === 7,
    'duplicate (world, member) returns 409 busy', JSON.stringify(pGemDup));
  ok(pClaude.status === 200 && pClaude.out.ok && rGem1.status === 200 && rGem1.out.ok,
    'different member runs in parallel and returns 200', JSON.stringify({ claude: pClaude.out, gemini: rGem1.out }));
}

console.log('3. text model parsing, hold_sec 4..8 clamping & out-of-allowed rejection');
{
  ok(parseTextReply('{"block":"breach_floor","hold_sec":2,"why":"a"}', EXAMPLE.allowed_blocks).hold_sec === 4
    && parseTextReply('{"block":"breach_floor","hold_sec":15,"why":"b"}', EXAMPLE.allowed_blocks).hold_sec === 8
    && parseTextReply('{"block":"breach_floor","why":"c"}', EXAMPLE.allowed_blocks).hold_sec === 6
    && parseTextReply('{"block":"skip_exit","hold_sec":6}', EXAMPLE.allowed_blocks) === null,
    'parseTextReply clamps hold_sec to 4..8, defaults to 6, and rejects blocks outside allowed_blocks');

  const r1 = rig({ reply: () => '판단:\n```json\n{"block":"breach_floor","hold_sec":2,"why":"3칸 통과"}\n```' });
  const a1 = await r1.ask(example());
  ok(a1.status === 200 && a1.out.ok && a1.out.block === 'breach_floor' && a1.out.hold_sec === 4 && a1.out.why === '3칸 통과'
    && r1.sent[0].tag === 'role:moveTactic' && r1.sent[0].system === SYSTEM && r1.sent[0].turn.includes('[선택 가능한 코드 블록]'),
    'fenced JSON parsed and hold_sec=2 clamped to 4', JSON.stringify(a1.out));

  const r2 = rig({ reply: () => ({ block: 'dig_through', hold_sec: 15, why: '5벽 파기' }) });
  const a2 = await r2.ask(example());
  ok(a2.status === 200 && a2.out.ok && a2.out.block === 'dig_through' && a2.out.hold_sec === 8,
    'hold_sec=15 clamped to 8', JSON.stringify(a2.out));

  const r3 = rig({ reply: () => ({ block: 'replan_upper', why: '상위 인계' }) });
  const a3 = await r3.ask(example());
  ok(a3.status === 200 && a3.out.ok && a3.out.block === 'replan_upper' && a3.out.hold_sec === 6,
    'missing hold_sec defaults to 6', JSON.stringify(a3.out));

  const rBadBlk = rig({ reply: () => ({ block: 'skip_exit', hold_sec: 6, why: 'not allowed' }) });
  const aBadBlk = await rBadBlk.ask(example());
  ok(aBadBlk.status === 200 && aBadBlk.out.ok === false && aBadBlk.out.error === 'parse' && rBadBlk.logs[0].error === 'parse' && rBadBlk.logs[0].ok === false,
    'block outside allowed_blocks fails with error:parse', JSON.stringify(aBadBlk.out));

  const rTimeout = rig({ reply: () => ({ error: 'timeout', detail: 'timeout: 6s' }) });
  const aTimeout = await rTimeout.ask(example());
  ok(aTimeout.status === 200 && aTimeout.out.ok === false && aTimeout.out.error === 'timeout' && aTimeout.out.goal_rev === 7 && typeof aTimeout.out.ms === 'number',
    'timeout error propagated as HTTP 200 ok:false with ms/way/model', JSON.stringify(aTimeout.out));
}

console.log('4. decision models (gemini-decision, liquid-decision, celeris-decision) and signal abort');
{
  for (const [way, model] of [
    ['gemini-decision', 'gemini-decision-1'],
    ['liquid-decision', 'd1.3-ultra'],
    ['celeris-decision', 'celeris-1.1-decision'],
  ]) {
    const cfg = { roles: { moveTactic: { way, model, effort: 'none' } } };
    const full = rig({ cfg, reply: () => ({ pick: 'c8' }) });
    const all = await full.ask(extended());
    ok(all.out.block === 'fled_wait' && full.sent[0].choices.length === 8
      && full.sent[0].choices.every(({ code, text }, i) => code === `c${i + 1}` && text.startsWith(MOVE_BLOCKS[i])),
      `${way} maps all eight blocks and resolves c8`);
    const r = rig({ cfg, reply: () => ({ pick: 'c2', why: '확률 0.86' }) });
    const res = await r.ask(example());
    const o = r.sent[0];
    const wantChoices = choicesOf(EXAMPLE.allowed_blocks).map(({ code, text }) => ({ code, text }));
    ok(res.status === 200 && res.out.ok && res.out.block === 'breach_floor' && res.out.hold_sec === 6 && res.out.way === way && res.out.model === model
      && o.system === RULE && !o.turn.includes('[선택 가능한 코드 블록]') && same(o.choices, wantChoices),
      `${way} receives RULE + choices and maps c2 -> breach_floor with hold_sec=6`, JSON.stringify(res.out));
  }

  let aborted = false;
  const rAbort = rig({
    call: (o) => new Promise((res) => o.signal.addEventListener('abort', () => {
      aborted = true;
      res({ ok: false, text: '', error: 'aborted', detail: 'aborted: client gone' });
    })),
  });
  const ac = new AbortController();
  const p = rAbort.ask(example(), { signal: ac.signal });
  ac.abort();
  const outAbort = await p;
  ok(aborted && outAbort.out.error === 'aborted' && rAbort.logs[0].gone === true,
    'signal abort cancels model call and logs gone:true');
}

if (process.platform !== 'win32') {
  console.log('  SKIPPED: bridge HTTP endpoint check (key store needs Windows)');
} else {
  console.log('5. POST /v1/move-tactic on real bridge.mjs (celeris-decision array wire format)');
  const seen = path.join(T, 'fetch.jsonl');
  fs.writeFileSync(path.join(T, 'fetch.mjs'), `import fs from 'node:fs';
let n = 0;
globalThis.fetch = (url, o) => {
  const idx = n++;
  fs.appendFileSync(${JSON.stringify(seen)}, JSON.stringify({ idx, url, auth: o.headers?.Authorization || o.headers?.authorization || '', body: JSON.parse(o.body) }) + '\\n');
  if (idx === 0) return Promise.resolve(new Response(JSON.stringify({ answers: [{ name: 'm', choice: 'c2', probabilities: [{ value: 'c1', probability: 0.14 }, { value: 'c2', probability: 0.86 }] }] })));
  return new Promise((_, no) => o.signal.addEventListener('abort', () => { fs.appendFileSync(${JSON.stringify(seen)}, '"aborted"\\n'); no(o.signal.reason); }));
};`);
  const way = { way: 'gemini-api', model: 'gemini-4-helium', effort: 'low' };
  const dec = { way: 'celeris-decision', model: 'celeris-1.1-decision', effort: 'none' };
  fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({
    aiPlayers: path.join(T, 'AIPlayers'),
    kgData: path.join(T, 'none'),
    upperStrategy: false,
    surfaceMultiturn: false,
    characters: { claude: way, gpt: way, gemini: way, grok: way },
    roles: { front: way, roleCheck: way, exploreDir: dec, bossTactic: dec, moveTactic: dec },
  }));
  await putSecret(T, 'gemini_key', 'AIzaSyFAKEmovetactic_gemini_key_0123456789ab');
  await putSecret(T, 'celeris_key', 'cel_FAKEmovetactic_key_0123456789abcdef');
  const port = await new Promise((res) => { const s = net.createServer(); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
  const env = { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_PORT: String(port), MEM_FRONT: '0' };
  for (const k of ['AI_BRIDGE_LOGS', 'AI_BRIDGE_FAKE_CHAT', 'AI_BRIDGE_MEMBERS']) delete env[k];
  child = spawn(process.execPath, ['--import', pathToFileURL(path.join(T, 'fetch.mjs')).href, path.join(HERE, '..', 'bridge.mjs')], { env, stdio: ['ignore', 'pipe', 'pipe'] });
  let text = '';
  child.stdout.on('data', (d) => (text += d));
  child.stderr.on('data', (d) => (text += d));
  const until = async (f) => { for (let i = 0; i < 300 && !f(); i++) await new Promise((r) => setTimeout(r, 50)); return !!f(); };
  const lines = (f) => { try { return fs.readFileSync(f, 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l)); } catch { return []; } };
  const post = (data, { closeWhen } = {}) => new Promise((resolve) => {
    const req = http.request({ host: '127.0.0.1', port, path: '/v1/move-tactic', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => {
      let t = '';
      res.on('data', (d) => (t += d));
      res.on('end', () => resolve({ status: res.statusCode, out: JSON.parse(t) }));
    });
    req.on('error', () => resolve({ status: 0 }));
    req.end(data);
    if (closeWhen) until(closeWhen).then(() => req.destroy());
  });

  ok(await until(() => text.includes('listening')) && text.includes('ai-bridge: move tactic celeris-decision celeris-1.1-decision none ready'),
    'bridge starts and logs role:moveTactic ready on celeris-decision', text.slice(-600));
  const a = await post(JSON.stringify(EXAMPLE));
  const b = await post('{');
  const logFile = path.join(T, 'logs', 'move-tactic.jsonl');
  const sent0 = lines(seen)[0];
  ok(a.status === 200 && a.out.ok && a.out.block === 'breach_floor' && a.out.hold_sec === 6 && a.out.why === '확률 0.86'
    && a.out.way === 'celeris-decision' && a.out.model === 'celeris-1.1-decision' && b.status === 400
    && sent0?.url === 'https://inference.celeris.ai/celeris-1-decision/v1/decisions'
    && Array.isArray(sent0?.body?.questions) && sent0.body.questions[0]?.name === 'm',
    'POST /v1/move-tactic answers valid celeris-decision request and rejects invalid JSON with 400', JSON.stringify([a, b, sent0?.url]));
  await post(JSON.stringify(EXAMPLE), { closeWhen: () => lines(seen).length === 2 });
  ok(await until(() => lines(seen).at(-1) === 'aborted' && lines(logFile).length === 2)
    && lines(logFile)[0].input_summary?.breach_dmg === 36 && lines(logFile)[0].input_summary?.hoe_dmg === 0
    && lines(logFile)[0].input_summary?.fled?.present === false
    && typeof lines(logFile)[0].ts === 'string' && lines(logFile)[0].ok === true && lines(logFile)[0].block === 'breach_floor'
    && lines(logFile)[1].gone === true && lines(logFile)[1].error === 'aborted' && lines(logFile)[1].ok === false,
    'client disconnect aborts request and writes logs/move-tactic.jsonl', JSON.stringify(lines(logFile).map((l) => [l.ts, l.ok, l.block, l.gone, l.error])));
}

ok(MOVE_BLOCKS.length === 8 && Object.keys(MOVE_TRIGGERS).length === 6, 'exports 8 blocks and 6 triggers');
console.log(fails ? `${fails}/${checks} FAILED` : `MOVE TACTIC: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
