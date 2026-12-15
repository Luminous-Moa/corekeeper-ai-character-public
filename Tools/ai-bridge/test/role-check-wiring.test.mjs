// role-check-wiring.test.mjs — the role check (role-check.mjs) in the running bridge, with a fake member CLI and a fake
// checker (no real CLI, no game): a role the checker calls 가능 goes on as it is; on 불가능 the member is asked once more
// inside the same decision and the second answer is the one the mod gets; a 일부 role written again with the same words
// is kept with the check on it (the next turn's block shows it); a checker that fails leaves the answer as it is; the
// mark file turns the check off with no restart (the turn's bytes are the same on and off); a fake CLI without a fake
// checker has no checker.
// Run: node test/role-check-wiring.test.mjs   (starts bridge.mjs on port 8396 with a temp config; nothing is written to the real logs/ or AIPlayers)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import net from 'node:net';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const KG = process.env.KG_DATA || path.resolve(HERE, '..', '..', 'knowledge', 'data');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 900)}` : ''}`); } else console.log(`  [OK] ${what}`); };

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'role-check-wiring-'));
const W = 'd'.repeat(32), ROOT = path.join(T, 'AIPlayers'), FILE = path.join(ROOT, W, 'lasting.json');
const T0 = Math.floor(Date.now() / 1000) - 3600;
const FARM = '@Gemini 앞으로 농사는 네가 맡아', BASE = '@Gemini 기지 설계는 네가 맡아', MIX = '@Gemini 농사랑 기지 설계는 네가 맡아', FIX = '@Gemini 고장 난 건 네가 맡아', MOVE = '@Gemini 놓인 작업대 옮기는 건 네가 맡아';
const ln = (who, id, kind, play, o = {}) => JSON.stringify({ id, sess: 's', t: T0 + play, play, world: W, char: who, kind, run: null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
const gdir = path.join(ROOT, W, 'gemini');
fs.mkdirSync(gdir, { recursive: true });
fs.writeFileSync(path.join(gdir, 'events.jsonl'), [
  ln('gemini', 1, 'session_start', 0, { d: { goal_runs: 0, play: 0, repaired: '' } }),
  ln('gemini', 2, 'chat', 50, { src: 'host', ents: ['player:Luminous'], d: { role: 'host', from: 'Luminous', text: FARM, to: ['gemini'] } }),
].join('\n') + '\n');
fs.writeFileSync(path.join(gdir, 'exp_state.json'), JSON.stringify({ play: 600 }));
fs.writeFileSync(path.join(gdir, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: ROOT, kgData: KG, memSqlRead: 'off', promptSelect: false }));
// the fake member CLI: every call is written down; the answers by report number, and by whether the turn is the re-ask
fs.writeFileSync(path.join(T, 'fake.mjs'), `
import fs from 'node:fs';
export default async function (member, brief, turn, sec) {
  const rid = +(turn.match(/보고 번호 (\\d+)/) || [])[1], again = turn.includes('역할 검수 결과');
  fs.appendFileSync(${JSON.stringify(path.join(T, 'calls.jsonl'))}, JSON.stringify({ member, rid, again, sec, turn }) + '\\n');
  const FOR = { report: rid, goal_rev: 1 };
  const j = (o) => ({ ok: true, text: JSON.stringify({ for: FOR, ...o }), ms: 20, detail: '', usage: { input: 1, output: 1 } });
  const role = (text) => [{ order_id: 1, kind: 'role', text }];
  if (rid === 10) return j({ decision: 'keep', order: 'follow', say: '@Luminous 농사는 제가 맡을게요', standing: role('농사를 맡는다') });
  if (rid === 20) return again ? j({ decision: 'keep', order: 'answered', say: '@Luminous 기지 설계는 따로 정해져서 제가 맡을 수는 없어요' })
    : j({ decision: 'keep', order: 'follow', say: '@Luminous 기지 설계는 제가 맡을게요', standing: role('기지 설계를 맡는다') });
  if (rid === 30) return j({ decision: 'keep', order: 'follow', say: again ? '@Luminous 농사는 맡고 설계는 도울게요' : '@Luminous 둘 다 맡을게요', standing: role('농사와 기지 설계를 맡는다') });
  if (rid === 40) return j({ decision: 'keep', order: 'follow', say: '@Luminous 고칠게요', standing: role('고장 난 것을 고친다') });
  if (rid === 50) return j({ decision: 'keep', order: 'follow', say: '@Luminous 옮길게요', standing: role('놓인 작업대를 옮긴다') });
  return j({ decision: 'hold', why: 'x' });
}`);
// the fake checker: its calls are written down; the verdict by the words of the item
fs.writeFileSync(path.join(T, 'checker.mjs'), `
import fs from 'node:fs';
export default async function (system, turn, ms, o) {
  fs.appendFileSync(${JSON.stringify(path.join(T, 'checks.jsonl'))}, JSON.stringify({ system, turn, ms, o }) + '\\n');
  const j = (v) => ({ ok: true, ms: 30, text: JSON.stringify(v) });
  if (turn.includes('고장')) return { ok: false, ms: 12000, text: '', err: 'timeout' };
  if (turn.includes('농사와 기지 설계')) return j({ verdict: '일부', can: '농사', why: '기지 설계는 별도 LLM 호출이 정한다' });
  if (turn.includes('기지 설계') || turn.includes('작업대')) return j({ verdict: '불가능', can: '', why: '별도 LLM 호출이 정한다' });
  return j({ verdict: '가능', can: '', why: 'farm 목표로 한다' });
}`);

const PORT = await new Promise((res, rej) => { const s = net.createServer(); s.unref(); s.on('error', rej); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); }), LOGS = path.join(T, 'logs');
let child = null, outText = '';
async function start(env = {}) {
  outText = '';
  child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], {
    env: { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), AI_BRIDGE_FAKE_ROLE_CHECK: path.join(T, 'checker.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude,gemini', AI_BRIDGE_LOGS: LOGS, ...env },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  child.stdout.on('data', (d) => (outText += d)); child.stderr.on('data', (d) => (outText += d));
  await new Promise((r) => { const t = setInterval(() => { if (outText.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 15000); });
  return outText.includes('listening');
}
async function stop() { if (!child) return; const c = child; child = null; c.kill(); await new Promise((r) => c.once('exit', r)); }
function post(body) {
  return new Promise((resolve) => {
    const req = http.request({ host: '127.0.0.1', port: PORT, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => {
      let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => { try { resolve(JSON.parse(t)); } catch { resolve({ ok: false, text: t }); } });
    });
    req.on('error', () => resolve({ ok: false }));
    req.end(JSON.stringify(body));
  });
}
const jlf = (f) => (fs.existsSync(f) ? fs.readFileSync(f, 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l)) : []);
const calls = () => jlf(path.join(T, 'calls.jsonl')), checksOf = () => jlf(path.join(T, 'checks.jsonl')), jl = (f) => jlf(path.join(LOGS, f));
const host = (text) => ({ wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ id: 1, text, ago_s: 2, state: '받음', active: true }] } } });
const rep = (member, rid, report = {}) => ({
  member, world: W, report_id: rid, goal_rev: 1,
  report: {
    wake: { trigger: 'periodic', ...(report.wake || {}) },
    timeline: report.timeline || [],
    state: {
      work: report.state?.work || {},
      body: { me: { hp: '100/100', tile: '0,0' }, ...(report.state?.body || {}) },
      world: report.state?.world || {},
    },
    recent: report.recent || {},
  },
});
// one decision: the reply, the member CLI's calls of it, the checker's calls of it
async function ask(member, rid, report) {
  const n = calls().length, k = checksOf().length, out = await post(rep(member, rid, report));
  const cs = calls().slice(n), c = cs.at(0) || { turn: '' };
  const i = c.turn.indexOf('오래 가는 것 (접속이 끝나도 남는다):');
  return { out, cs, checks: checksOf().slice(k), turn: c.turn, block: i < 0 ? '' : c.turn.slice(i, c.turn.indexOf('\n\n', i)) };
}
const state = () => JSON.parse(fs.readFileSync(FILE, 'utf8'));
const rc = (rid) => jl('role-check.jsonl').filter((x) => x.report_id === rid).at(-1), pl = (rid) => jl('plan.jsonl').filter((x) => x.report_id === rid).at(-1);

console.log('1. 가능: the role goes on as it is');
ok(await start(), 'bridge started with the fake CLI and the fake checker', outText.slice(0, 400));
ok(/role check ON .*model claude-sonnet-5-5 effort low, limit 12 s/.test(outText), 'the start line: the role check is on, its model and limit', outText.split('\n').find((l) => l.includes('role check')) || '');
{
  const a = await ask('gemini', 10, host(FARM));
  ok(a.out.ok && a.cs.length === 1 && a.checks.length === 1 && a.out.calls === 1, 'one member call, one checker call');
  ok(a.checks[0].turn === `캐릭터: Gemini\n호스트의 말: "${FARM}"\n캐릭터가 적은 역할: "농사를 맡는다"` && a.checks[0].system.includes('## 참고 자료: 일의 목록과 판정') && a.checks[0].o.model === 'claude-sonnet-5-5' && a.checks[0].ms === 12000, 'the checker gets the item with the host\'s words, the list file and the model', a.checks[0].turn);
  ok(a.out.answer.say === '@Luminous 농사는 제가 맡을게요' && !('standing' in a.out.answer) && state().members.gemini.standing.length === 1 && !('check' in state().members.gemini.standing[0]), 'the answer to the mod as it was (no standing); the role kept, no check on it');
  const l = rc(10), p = pl(10);
  ok(l && l.member === 'gemini' && l.world === W && l.trigger === 'host_said' && l.items[0].host_text === FARM && l.items[0].verdict === '가능' && l.reasked === false && l.not_asked === 'all_ok' && l.outcome.join() === 'ok' && typeof l.check_ms === 'number', 'role-check.jsonl: one line', JSON.stringify(l));
  ok(p?.role_check?.items === 1 && p.role_check.verdicts.join() === '가능' && p.role_check.reasked === false && p.calls.length === 1, 'plan.jsonl: the role_check field', JSON.stringify(p?.role_check));
}

console.log('2. 불가능: asked once more in the same decision, the second answer goes to the mod');
{
  const a = await ask('gemini', 20, host(BASE));
  ok(a.out.ok && a.cs.length === 2 && a.cs[0].again === false && a.cs[1].again === true && a.checks.length === 1 && a.out.calls === 2, 'two member calls (the second the re-ask), one checker call', JSON.stringify(a.cs.map((c) => c.again)));
  const t2 = a.cs[1].turn;
  ok(t2.startsWith(a.cs[0].turn) && t2.includes('너의 앞선 답: {') && t2.includes('"say":"@Luminous 기지 설계는 제가 맡을게요"') && t2.includes(`- "기지 설계를 맡는다"(Luminous의 말 "${BASE}"): 불가능. 까닭: 별도 LLM 호출이 정한다 → 이 일은 맡지 못한다는 것을 say로 Luminous에게 알린다.`) && t2.includes('다시 쓴 답만 전해진다'), 'the re-ask turn: the first turn, the first answer, the verdict with the host\'s name and words', t2.slice(a.cs[0].turn.length));
  ok(a.cs[1].sec > 60 && a.cs[1].sec <= 90, 'the re-ask has the time that is left', String(a.cs[1].sec));
  ok(a.out.answer.say === '@Luminous 기지 설계는 따로 정해져서 제가 맡을 수는 없어요' && a.out.answer.order === 'answered' && !('standing' in a.out.answer), 'the mod gets the second answer', JSON.stringify(a.out.answer));
  ok(state().members.gemini.standing.length === 1 && state().members.gemini.standing[0].text === '농사를 맡는다', 'nothing new is kept');
  const l = rc(20), p = pl(20);
  ok(l.items[0].verdict === '불가능' && l.reasked === true && l.reask_ok === true && l.outcome.join() === 'removed' && l.say_first.includes('맡을게요') && l.say_final.includes('맡을 수는 없어요') && !l.next_turn, 'role-check.jsonl: asked again, removed, both says', JSON.stringify(l));
  ok(p.role_check.reasked === true && p.role_check.outcome.join() === 'removed' && p.calls.length === 2 && p.calls[1].role_reask === true && p.answer.say.includes('맡을 수는 없어요') && !p.lasting.wrote, 'plan.jsonl: both calls, the second answer, nothing written', JSON.stringify(p.role_check));
  const n = await ask('gemini', 21);
  ok(!n.block.includes('역할 검수') && n.block.includes('- s1 [역할] 농사를 맡는다'), 'the next turn: nothing about the check', n.block);
}

console.log('3. 일부, written again with the same words: kept with the check on it');
{
  const a = await ask('gemini', 30, host(MIX));
  ok(a.cs.length === 2 && a.out.answer.say === '@Luminous 농사는 맡고 설계는 도울게요', 'asked again; the second answer goes to the mod');
  const it = state().members.gemini.standing.find((x) => x.text === '농사와 기지 설계를 맡는다');
  ok(it && it.host_text === MIX && it.check?.verdict === '일부' && it.check.can === '농사' && it.check.model === 'claude-sonnet-5-5', 'the role is taken as written; the check is kept on the item', JSON.stringify(it));
  ok(rc(30).outcome.join() === 'kept' && !rc(30).next_turn && rc(30).marked === 1, 'role-check.jsonl: kept, marked');
  const n = await ask('gemini', 31);
  ok(new RegExp(`- ${it.id} \\[역할\\] 농사와 기지 설계를 맡는다 — Luminous의 말 "${MIX}", .*받음 \\(역할 검수: 일부 — 할 수 있는 부분: 농사\\)`).test(n.block) && !n.block.includes('지난 답에 적은 standing의 역할 검수 결과'), 'the next turn\'s block: the part it can do at the end of the line; no verdict line (the member saw it)', n.block);
  const c = await ask('claude', 32);
  ok(c.block.includes('동료가 맡은 것: Gemini — [역할] 농사를 맡는다, [역할] 농사와 기지 설계를 맡는다') && !c.block.includes('역할 검수'), 'a mate\'s line carries the roles, not the check', c.block);
}

console.log('4. a checker that fails: the answer as it is');
{
  const a = await ask('gemini', 40, host(FIX));
  ok(a.out.ok && a.cs.length === 1 && a.checks.length === 1 && a.out.answer.say === '@Luminous 고칠게요', 'checked once, not asked again');
  const it = state().members.gemini.standing.find((x) => x.text === '고장 난 것을 고친다');
  ok(it && !('check' in it) && rc(40).check_error === 'timeout' && rc(40).reasked === false && pl(40).role_check.check_error === 'timeout', 'the role kept as written; the logs say why', JSON.stringify(rc(40)));
}

console.log('5. the mark file: off with no restart, the same turn bytes on and off');
{
  fs.writeFileSync(path.join(LOGS, 'role-check.off'), '');
  const off = await ask('gemini', 60);
  const a = await ask('gemini', 50, host(MOVE));
  ok(a.cs.length === 1 && a.checks.length === 0 && a.out.answer.say === '@Luminous 옮길게요' && !pl(50).role_check && !rc(50), 'off: no checker call, no re-ask, no log');
  const it = state().members.gemini.standing.find((x) => x.text === '놓인 작업대를 옮긴다');
  ok(it && !('check' in it), 'off: the role kept as written');
  const off2 = await ask('gemini', 60);
  fs.rmSync(path.join(LOGS, 'role-check.off'));
  const on = await ask('gemini', 60);
  ok(on.turn === off2.turn && off.turn !== on.turn && off.turn.replace(/\n- s\d+ \[역할\] 놓인 작업대를 옮긴다[^\n]*/, '') === on.turn.replace(/\n- s\d+ \[역할\] 놓인 작업대를 옮긴다[^\n]*/, ''), 'the same report\'s turn is the same bytes with the check on and off (only the role added in between differs)');
}
await stop();

console.log('6. a fake CLI without a fake checker: no checker');
ok(await start({ AI_BRIDGE_FAKE_ROLE_CHECK: '' }) && outText.includes('role check off'), 'the start line says the role check is off');
{
  const st = state(); st.members.gemini.standing = st.members.gemini.standing.filter((x) => x.text !== '기지 설계를 맡는다'); fs.writeFileSync(FILE, JSON.stringify(st));
  const a = await ask('gemini', 20, host(BASE));
  ok(a.cs.length === 1 && a.checks.length === 0 && a.out.answer.say === '@Luminous 기지 설계는 제가 맡을게요' && state().members.gemini.standing.some((x) => x.text === '기지 설계를 맡는다' && !('check' in x)), 'the first answer goes on unchecked and is kept as written');
}
await stop();

console.log('7. roles.roleCheck table override reaches checker');
{
  const cfg2 = path.join(T, 'config-role.json');
  fs.writeFileSync(cfg2, JSON.stringify({ aiPlayers: ROOT, kgData: KG, memSqlRead: 'off', promptSelect: false, roles: { roleCheck: { way: 'openai-api', model: 'gpt-6.1-terra', effort: 'medium' } } }));
  ok(await start({ AI_BRIDGE_CONFIG: cfg2 }) && /role check ON .*model gpt-6\.1-terra effort medium/.test(outText), 'roles.roleCheck override shown on start line', outText.split('\n').find((l) => l.includes('role check')) || '');
  const st2 = state(); st2.members.gemini.standing = st2.members.gemini.standing.filter((x) => x.text !== '놓인 작업대를 옮긴다'); fs.writeFileSync(FILE, JSON.stringify(st2));
  const a = await ask('gemini', 50, host(MOVE));
  ok(a.checks.length === 1 && a.checks[0].o.model === 'gpt-6.1-terra' && a.checks[0].o.effort === 'medium', 'roles.roleCheck model and effort passed to checker', JSON.stringify(a.checks[0]?.o));
  await stop();
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} ROLE CHECK WIRING CHECKS OK`);
process.exit(fails ? 1 : 0);
