// boss-tactic.mjs with a stand-in model (no live model called): schema validation (400, downed_allies:null),
// concurrent duplicate defense (409 vs parallel other member 200), text model parsing & hold_sec 4..8 clamping,
// decision model choices mapping, signal abort & log lines, and POST /v1/boss-tactic on real bridge.mjs.
// Run: node test/boss-tactic.test.mjs
import fs from 'node:fs';
import http from 'node:http';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { BOSS_BLOCKS, BOSS_TRIGGERS, RULE, SYSTEM, bodyProblem, choicesOf, createBossTactic, situationText } from '../boss-tactic.mjs';
import { makeTable } from '../llm/table.mjs';
import { putSecret } from '../llm/secrets.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'boss-tactic-test-'));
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
  member: 'claude',
  world: '0123456789abcdef0123456789abcdef',
  ask_id: 7,
  fight_n: 2,
  limit_ms: 6000,
  trigger: 'outer_stall',
  boss: {
    name: '군집의 어머니',
    dist: 14.2,
    arena_dist: 15.1,
    safe_r: 16.0,
    hp_pct: 88,
    line_open: false,
    targets_me: false,
    hit_me_recent: false,
    enraged: false,
  },
  me: {
    hp_pct: 94,
    potions: 5,
    has_melee: true,
    has_ranged: true,
    using_ranged: true,
    melee_dps: 180,
    ranged_dps: 110,
    shoot_max: 10.0,
    in_dmg_floor: false,
    melee_fallback: false,
  },
  path: {
    found: true,
    best_steps: 6,
    best_cost: 16,
    min_dmg_tiles: 2,
    goal_in_grid: false,
  },
  arena: {
    allies: 4,
    downed_allies: null,
    adds: 3,
    prio_kind: 'SummonEgg',
    prio_dist: 8.4,
  },
  recent: {
    no_attack_sec: 2.7,
    weapon_flips_3s: 0,
    dmg_evades_3s: 0,
  },
  allowed_blocks: ['global_approach', 'breach_floor', 'ranged_lock', 'priority_clear', 'retreat'],
};
const example = (over = {}) => ({ ...JSON.parse(JSON.stringify(EXAMPLE)), ...over });

function rig({ reply = () => ({ block: 'global_approach', hold_sec: 6, why: '외곽 접근' }), cfg = {}, call = null } = {}) {
  const sent = [], logs = [];
  const llm = {
    call: call || (async (o) => {
      sent.push(o);
      const r = await reply(o);
      if (typeof r === 'string') return { ok: true, text: r };
      if (r.error) return { ok: false, text: '', ...r };
      return { ok: true, text: JSON.stringify(r), usage: { input: 500, output: 25 } };
    }),
  };
  const ask = createBossTactic({ llm, table: makeTable(cfg), names: NAMES, log: (o) => logs.push(o), now: () => 1766700840_000 });
  return { ask, sent, logs };
}

console.log('1. schema validation (400 cases) & downed_allies:null');
{
  ok(bodyProblem(example(), NAMES) === null, 'valid example with downed_allies:null passes bodyProblem');
  const withDowned0 = example();
  withDowned0.arena.downed_allies = 0;
  ok(bodyProblem(withDowned0, NAMES) === null && situationText(example(), NAMES).includes('쓰러진 동료: 미관측')
    && situationText(withDowned0, NAMES).includes('쓰러진 동료: 0명'), 'distinguishes downed_allies null (미관측) from 0 (0명)');

  const badCases = [
    ['null body', null],
    ['wrong v', example({ v: 2 })],
    ['unknown member', example({ member: 'bob' })],
    ['invalid world guid', example({ world: 'not-a-guid' })],
    ['negative fight_n', example({ fight_n: -1 })],
    ['limit_ms out of range', example({ limit_ms: 0 })],
    ['unknown trigger', example({ trigger: 'random_trigger' })],
    ['bad downed_allies negative', (() => { const b = example(); b.arena.downed_allies = -1; return b; })()],
    ['empty allowed_blocks', example({ allowed_blocks: [] })],
    ['unknown block in allowed_blocks', example({ allowed_blocks: ['global_approach', 'teleport_hack'] })],
    ['duplicate block in allowed_blocks', example({ allowed_blocks: ['retreat', 'retreat'] })],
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
  let releaseClaude;
  const gate = new Promise((res) => { releaseClaude = res; });
  const r = rig({
    call: async (o) => {
      if (o.turn.includes('캐릭터: Claude')) await gate;
      return { ok: true, text: JSON.stringify({ block: 'global_approach', hold_sec: 5, why: 'ok' }) };
    },
  });
  const pClaude1 = r.ask(example({ member: 'claude', ask_id: 1 }));
  const pClaudeDup = await r.ask(example({ member: 'claude', ask_id: 2 }));
  const pGpt = await r.ask(example({ member: 'gpt', ask_id: 3 }));
  releaseClaude();
  const rClaude1 = await pClaude1;
  ok(pClaudeDup.status === 409 && pClaudeDup.out.ok === false && pClaudeDup.out.error === 'busy' && pClaudeDup.out.ask_id === 2 && pClaudeDup.out.fight_n === 2,
    'duplicate (world, member) returns 409 busy', JSON.stringify(pClaudeDup));
  ok(pGpt.status === 200 && pGpt.out.ok && rClaude1.status === 200 && rClaude1.out.ok,
    'different member runs in parallel and returns 200', JSON.stringify({ gpt: pGpt.out, claude: rClaude1.out }));
}

console.log('3. text model parsing, hold_sec 4..8 clamping & out-of-allowed rejection');
{
  const r1 = rig({ reply: () => '판단 결과:\n```json\n{"block":"breach_floor","hold_sec":2,"why":"산성 2칸 돌파"}\n```' });
  const a1 = await r1.ask(example());
  ok(a1.status === 200 && a1.out.ok && a1.out.block === 'breach_floor' && a1.out.hold_sec === 4 && a1.out.why === '산성 2칸 돌파' && a1.out.decision === false
    && r1.sent[0].tag === 'role:bossTactic' && r1.sent[0].system === SYSTEM && r1.sent[0].turn.includes('[선택 가능한 코드 블록]'),
    'fenced JSON parsed, hold_sec=2 clamped to 4, and decision=false for text model', JSON.stringify(a1.out));

  const r2 = rig({ reply: () => ({ block: 'ranged_lock', hold_sec: 15, why: '사격 고정' }) });
  const a2 = await r2.ask(example());
  ok(a2.status === 200 && a2.out.ok && a2.out.block === 'ranged_lock' && a2.out.hold_sec === 8,
    'hold_sec=15 clamped to 8', JSON.stringify(a2.out));

  const r3 = rig({ reply: () => ({ block: 'priority_clear', why: '쫄 정리' }) });
  const a3 = await r3.ask(example());
  ok(a3.status === 200 && a3.out.ok && a3.out.block === 'priority_clear' && a3.out.hold_sec === 6,
    'missing hold_sec defaults to 6', JSON.stringify(a3.out));

  // melee_path is NOT in example().allowed_blocks
  const rBadBlk = rig({ reply: () => ({ block: 'melee_path', hold_sec: 6, why: 'forbidden' }) });
  const aBadBlk = await rBadBlk.ask(example());
  ok(aBadBlk.status === 200 && aBadBlk.out.ok === false && aBadBlk.out.error === 'parse' && rBadBlk.logs[0].error === 'parse',
    'block outside allowed_blocks fails with error:parse', JSON.stringify(aBadBlk.out));

  const rTimeout = rig({ reply: () => ({ error: 'timeout', detail: 'timeout: 6s' }) });
  const aTimeout = await rTimeout.ask(example());
  ok(aTimeout.status === 200 && aTimeout.out.ok === false && aTimeout.out.error === 'timeout' && aTimeout.out.fight_n === 2,
    'timeout error propagated as HTTP 200 ok:false', JSON.stringify(aTimeout.out));
}

console.log('4. decision models (gemini-decision & liquid-decision) and signal abort');
{
  for (const [way, model] of [['gemini-decision', 'gemini-decision-1'], ['liquid-decision', 'd1.3-ultra']]) {
    const cfg = { roles: { bossTactic: { way, model, effort: 'none' } } };
    const r = rig({ cfg, reply: () => ({ pick: 'c2', why: '확률 0.81' }) });
    const res = await r.ask(example());
    const o = r.sent[0];
    const wantChoices = choicesOf(EXAMPLE.allowed_blocks).map(({ code, text }) => ({ code, text }));
    ok(res.status === 200 && res.out.ok && res.out.block === 'breach_floor' && res.out.hold_sec === 6 && res.out.way === way && res.out.decision === true
      && o.system === RULE && !o.turn.includes('[선택 가능한 코드 블록]') && same(o.choices, wantChoices),
      `${way} receives RULE + choices, maps c2 -> breach_floor with hold_sec=6, and returns decision=true`, JSON.stringify(res.out));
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
  console.log('5. POST /v1/boss-tactic on real bridge.mjs');
  const seen = path.join(T, 'fetch.jsonl');
  fs.writeFileSync(path.join(T, 'fetch.mjs'), `import fs from 'node:fs';
let n = 0;
globalThis.fetch = (url, o) => {
  const idx = n++;
  fs.appendFileSync(${JSON.stringify(seen)}, JSON.stringify({ idx, url, body: JSON.parse(o.body) }) + '\\n');
  if (idx === 0) return Promise.resolve(new Response(JSON.stringify({ answers: { m: { choice: 'c1', probabilities: { c1: 0.84 } } } })));
  return new Promise((_, no) => o.signal.addEventListener('abort', () => { fs.appendFileSync(${JSON.stringify(seen)}, '"aborted"\\n'); no(o.signal.reason); }));
};`);
  const way = { way: 'gemini-api', model: 'gemini-4-helium', effort: 'low' };
  const dec = { way: 'gemini-decision', model: 'gemini-decision-1', effort: 'none' };
  fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({
    aiPlayers: path.join(T, 'AIPlayers'),
    kgData: path.join(T, 'none'),
    upperStrategy: false,
    surfaceMultiturn: false,
    characters: { claude: way, gpt: way, gemini: way, grok: way },
    roles: { front: way, roleCheck: way, exploreDir: dec, bossTactic: dec },
  }));
  await putSecret(T, 'gemini_key', 'AIzaSyFAKEbosstactic_gemini_key_0123456789ab');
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
    const req = http.request({ host: '127.0.0.1', port, path: '/v1/boss-tactic', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => {
      let t = '';
      res.on('data', (d) => (t += d));
      res.on('end', () => resolve({ status: res.statusCode, out: JSON.parse(t) }));
    });
    req.on('error', () => resolve({ status: 0 }));
    req.end(data);
    if (closeWhen) until(closeWhen).then(() => req.destroy());
  });

  ok(await until(() => text.includes('listening')) && text.includes('ai-bridge: boss tactic gemini-decision gemini-decision-1 none ready'),
    'bridge starts and logs role:bossTactic ready', text.slice(-600));
  const a = await post(JSON.stringify(EXAMPLE));
  const b = await post('{');
  const logFile = path.join(T, 'logs', 'boss-tactic.jsonl');
  ok(a.status === 200 && a.out.ok && a.out.block === 'global_approach' && a.out.hold_sec === 6 && a.out.way === 'gemini-decision' && a.out.decision === true && b.status === 400,
    'POST /v1/boss-tactic answers valid request with decision=true and rejects invalid JSON with 400', JSON.stringify([a, b]));
  await post(JSON.stringify(EXAMPLE), { closeWhen: () => lines(seen).length === 2 });
  ok(await until(() => lines(seen).at(-1) === 'aborted' && lines(logFile).length === 2)
    && lines(logFile)[0].block === 'global_approach'
    && lines(logFile)[1].gone === true && lines(logFile)[1].error === 'aborted',
    'client disconnect aborts request and writes logs/boss-tactic.jsonl', JSON.stringify(lines(logFile).map((l) => [l.block, l.gone, l.error])));
}

ok(BOSS_BLOCKS.length === 6 && Object.keys(BOSS_TRIGGERS).length === 3, 'exports 6 blocks and 3 triggers');
console.log(fails ? `${fails}/${checks} FAILED` : `BOSS TACTIC: ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
