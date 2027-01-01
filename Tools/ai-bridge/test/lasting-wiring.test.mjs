// lasting-wiring.test.mjs — what lasts past a join (lasting.mjs) in the running bridge, with a fake CLI (no real CLI, no
// game): the block in every report turn, the answer's standing / project / direction taken out before the mod and kept in
// AIPlayers/<world>/lasting.json, the lines in the next turns (the member's own, the mates'), the same after the bridge
// is started again and a join ended in between (the role stays, the last-join block keeps only the one-time instruction),
// the direction for every member, what was not applied told once, the close of a role, and the switch (config and mark file).
// Run: node test/lasting-wiring.test.mjs   (starts bridge.mjs on port 8395 with a temp config; nothing is written to the real logs/ or AIPlayers)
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

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'lasting-wiring-'));
const W = 'e'.repeat(32), ROOT = path.join(T, 'AIPlayers'), FILE = path.join(ROOT, W, 'lasting.json');
const T0 = Math.floor(Date.now() / 1000) - 3600;
const FARM = '@Gemini 앞으로 농사는 네가 맡아', CU = '@Gemini 구리 광석 10개 캐 와', DEF = '@모두 앞으로는 방어부터 다지자', STOP = '@Gemini 농사는 이제 그만해도 돼';
const ln = (who, id, kind, play, o = {}) => JSON.stringify({ id, sess: 's', t: T0 + play, play, world: W, char: who, kind, run: null, ents: o.ents || [], src: o.src || 'game', d: o.d || {} });
const gdir = path.join(ROOT, W, 'gemini');
fs.mkdirSync(gdir, { recursive: true });
const gev = path.join(gdir, 'events.jsonl');
fs.writeFileSync(gev, [
  ln('gemini', 1, 'session_start', 0, { d: { goal_runs: 0, play: 0, repaired: '' } }),
  ln('gemini', 2, 'chat', 50, { src: 'host', ents: ['player:Luminous'], d: { role: 'host', from: 'Luminous', text: FARM, to: ['gemini'] } }),
].join('\n') + '\n');
fs.writeFileSync(path.join(gdir, 'exp_state.json'), JSON.stringify({ play: 600 }));
fs.writeFileSync(path.join(gdir, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
const writeCfg = (extra = {}) => fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: ROOT, kgData: KG, memSqlRead: 'off', upperStrategy: false, surfaceMultiturn: false, ...extra }));
// the fake CLI: every call's brief and turn are written down; the answers by report number
fs.writeFileSync(path.join(T, 'fake.mjs'), `
import fs from 'node:fs';
export default async function (member, brief, turn) {
  const rid = +(turn.match(/보고 번호 (\\d+)/) || [])[1];
  fs.appendFileSync(${JSON.stringify(path.join(T, 'calls.jsonl'))}, JSON.stringify({ member, rid, brief, turn }) + '\\n');
  const FOR = { report: rid, goal_rev: 1 };
  const j = (o) => ({ ok: true, text: JSON.stringify({ for: FOR, ...o }), ms: 20, detail: '', usage: { input: 1, output: 1 } });
  if (rid === 10) return j({ decision: 'keep', order: 'follow', say: '@Luminous 앞으로 농사는 제가 맡을게요', why: '역할을 받음', standing: [{ order_id: 1, kind: 'role', text: '농사를 맡는다' }], project: '밭을 넓힌다', project_why: '식량' });
  if (rid === 20) return j({ decision: 'keep', order: 'answered', say: '@Luminous 네, 방어부터 볼게요', direction: { order_id: 4, text: '방어부터 다지기' } });
  if (rid === 21) return j({ decision: 'keep', direction: { text: '탐험부터' }, standing: [{ id: 's99', state: 'done' }] });
  if (rid === 30) return j({ decision: 'keep', order: 'done', say: '@Luminous 농사는 내려놓을게요', standing: [{ id: 's1', state: 'drop', note: '호스트가 그만하라고 함', order_id: 6 }] });
  if (rid === 35) return j({ for: { report: 34, goal_rev: 1 }, decision: 'keep', project: '번호가 다른 답', standing: [{ text: '번호가 다른 역할' }] });
  if (rid === 36) return j({ for: { report: 36, goal_rev: 0 }, decision: 'keep', project: '번호가 다른 답', standing: [{ text: '번호가 다른 역할' }] });
  if (rid === 37) return j({ for: undefined, decision: 'keep', project: '번호가 없는 답', standing: [{ text: '번호가 없는 역할' }] });
  if (rid === 40) return j({ decision: 'hold', why: 'x', project: '스위치가 꺼진 동안 적은 것' });
  return j({ decision: 'hold', why: 'x' });
}`);

const PORT = await new Promise((res, rej) => { const s = net.createServer(); s.unref(); s.on('error', rej); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); }), LOGS = path.join(T, 'logs');
let child = null, outText = '';
async function start(env = {}) {
  outText = '';
  child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], {
    env: { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'claude,gemini', AI_BRIDGE_LOGS: LOGS, ...env },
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
const calls = () => (fs.existsSync(path.join(T, 'calls.jsonl')) ? fs.readFileSync(path.join(T, 'calls.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l)) : []);
const jl = (f) => (fs.existsSync(path.join(LOGS, f)) ? fs.readFileSync(path.join(LOGS, f), 'utf8').trim().split('\n').map((l) => JSON.parse(l)) : []);
const rep = (member, rid, report = {}) => ({
  member, world: W, report_id: rid, goal_rev: 1,
  report: {
    wake: { trigger: 'periodic', ...(report.wake || {}) },
    timeline: report.timeline ?? [],
    state: {
      work: { ...(report.state?.work || {}) },
      body: { me: { hp: '100/100', tile: '0,0', ...(report.state?.body?.me || {}) }, ...(report.state?.body || {}) },
      world: { ...(report.state?.world || {}) },
    },
    recent: { ...(report.recent || {}) },
  },
});
// one decision: the reply, the turn the fake CLI got, and its block (from the block's head to the blank line after it)
async function ask(member, rid, report) {
  const n = calls().length, out = await post(rep(member, rid, report));
  const c = calls().slice(n).at(-1) || { turn: '', brief: '' };
  const i = c.turn.indexOf('오래 가는 것 (접속이 끝나도 남는다):');
  return { out, turn: c.turn, brief: c.brief, block: i < 0 ? '' : c.turn.slice(i, c.turn.indexOf('\n\n', i)) };
}
const DEFAULT4 = '오래 가는 것 (접속이 끝나도 남는다):\ndirection: 코어를 베이스로 발전시키기 (기본값)\nstanding: 없음\nproject: 없음';

// ---------------------------------------------------------------- 1. selection off: the first turn, a role written down
console.log('1. the block, the fields taken out, the file (prompt selection off)');
writeCfg({ promptSelect: false });
ok(await start(), 'bridge started with the fake CLI', outText.slice(0, 400));
ok(outText.includes('lasting state ON'), 'the start line says the lasting state is on');
const a1 = await ask('gemini', 1);
ok(a1.block === DEFAULT4, 'the first turn of an empty world: the default block', a1.block);
ok(/^\[보고 시각: [^\]\n]+\]\n\n보고 번호 1,/.test(a1.turn) && a1.turn.indexOf(DEFAULT4) > a1.turn.indexOf('이번 판단의 기억 찾아보기') && a1.turn.endsWith(`\n\n답은 JSON 하나만. "for"에는 {"report": 1, "goal_rev": 1}를 그대로 넣는다.`) && a1.turn.includes(`${DEFAULT4}\n\n답은 JSON 하나만`), 'selection off (the number line first): the block after the search note, just above the answer line');
ok(!fs.existsSync(FILE), 'reading writes no file');
const a10 = await ask('gemini', 10, { wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ id: 1, text: FARM, ago_s: 2, state: '받음', active: true }] } } });
ok(a10.out.ok && a10.out.answer?.decision === 'keep' && a10.out.answer.order === 'follow' && a10.out.answer.say?.includes('농사') && !['standing', 'direction', 'project', 'project_why'].some((k) => k in a10.out.answer), 'the answer to the mod: order and say as they were, none of the four fields', JSON.stringify(a10.out.answer));
const f1 = fs.existsSync(FILE) ? JSON.parse(fs.readFileSync(FILE, 'utf8')) : null;
ok(f1 && f1.v === 1 && f1.world === W && f1.members.gemini.standing[0].id === 's1' && f1.members.gemini.standing[0].host_text === FARM && f1.members.gemini.standing[0].host === 'Luminous' && f1.members.gemini.project.text === '밭을 넓힌다' && f1.members.gemini.project.why === '식량' && !f1.direction, 'lasting.json: the role with the host\'s words and name, the project', JSON.stringify(f1));
ok(fs.readdirSync(path.join(ROOT, W)).sort().join() === 'gemini,lasting.json', 'the world folder: the member folder and the one new file');
{ const l = jl('lasting.jsonl').at(-1), p = jl('plan.jsonl').filter((x) => x.report_id === 10).at(-1);
  ok(l && l.member === 'gemini' && l.report_id === 10 && l.trigger === 'host_said' && l.say === true && l.applied.map((x) => x.op).join() === 'standing_add,project_set' && l.after.open === 1, 'lasting.jsonl: one line for the decision that wrote', JSON.stringify(l));
  ok(p?.lasting?.shown === true && p.lasting.open === 0 && p.lasting.wrote.join() === 'standing,project,project_why' && p.lasting.added?.[0]?.id === 's1' && p.lasting.added[0].text === '농사를 맡는다' && !('standing' in (p.answer || {})), 'plan.jsonl: the lasting field (shown, what it wrote, the added item)', JSON.stringify(p?.lasting));
  const p1 = jl('plan.jsonl').filter((x) => x.report_id === 1).at(-1);
  ok(p1?.lasting?.shown === true && p1.lasting.chars === DEFAULT4.length && !p1.lasting.wrote, 'plan.jsonl: a decision that wrote nothing still has the field (the denominator)', JSON.stringify(p1?.lasting)); }
const a11 = await ask('gemini', 11);
ok(a11.block.includes(`- s1 [역할] 농사를 맡는다 — Luminous의 말 "${FARM}", 방금 받음`) && a11.block.includes('project: 밭을 넓힌다 (방금 적음)') && !a11.block.includes('동료가 맡은 것'), 'the member\'s next turn carries its role and project', a11.block);
const c12 = await ask('claude', 12);
ok(c12.block === `오래 가는 것 (접속이 끝나도 남는다):\ndirection: 코어를 베이스로 발전시키기 (기본값)\nstanding: 없음\n동료가 맡은 것: Gemini — [역할] 농사를 맡는다\nproject: 없음`, 'another member (no memory folder of its own): the mates line, its own project none', c12.block);

// ---------------------------------------------------------------- 2. the join ends, the bridge is started again
console.log('2. after the join ended and the bridge was started again (prompt selection on)');
await stop();
fs.appendFileSync(gev, [
  ln('gemini', 3, 'order', 300, { ents: ['player:Luminous'], d: { text: FARM, was: '따름', now: '접속끝', why: '접속이 끝나 지시 목록을 비움', report: 10, trigger: 'session_end', host: 'Luminous', id: 1, note: '', ago_s: 240, last_report: 11 } }),
  ln('gemini', 4, 'order', 300, { ents: ['player:Luminous'], d: { text: CU, was: '따름', now: '접속끝', why: '접속이 끝나 지시 목록을 비움', report: 10, trigger: 'session_end', host: 'Luminous', id: 2, note: '', ago_s: 100, last_report: 11 } }),
  ln('gemini', 5, 'session_end', 301, { d: { reason: 'left the hosted game', last_report: 11, closed: 2, orders: [1, 2] } }),
  ln('gemini', 6, 'session_start', 302, { d: { goal_runs: 0, play: 302, repaired: '' } }),
].join('\n') + '\n');
writeCfg();
ok(await start(), 'bridge started again', outText.slice(0, 400));
ok(/brief split ok/.test(outText), 'prompt selection: the brief still splits with the new section (not turned off)', outText.split('\n').find((l) => l.includes('prompt selection')) || outText.slice(0, 300));
const b1 = await ask('gemini', 13);
ok(b1.block.includes(`- s1 [역할] 농사를 맡는다 — Luminous의 말 "${FARM}", `) && b1.block.includes('project: 밭을 넓힌다'), 'the role and the project are in the first turn after the restart', b1.block);
ok(b1.turn.includes('지난 접속에서 못 끝낸 호스트 지시') && b1.turn.includes('구리 광석 10개') && !b1.turn.slice(b1.turn.indexOf('지난 접속에서 못 끝낸'), b1.turn.indexOf('오래 가는 것 (접속')).includes('농사는 네가 맡아'), 'the last-join block keeps the one-time instruction and leaves the role\'s words to the lasting block', b1.turn.slice(b1.turn.indexOf('지난 접속에서 못 끝낸'), b1.turn.indexOf('오래 가는 것 (접속') + 20));
ok(b1.brief.includes('## 오래 가는 것 (direction·standing·project)') && b1.brief.indexOf('## 오래 가는 것') < b1.brief.indexOf('## 기억 찾아보기') && b1.turn.includes(`${b1.block}\n\n보고 번호 13,`), 'selection on: the section is in the system prompt before the memory section; the block just above the number line');
{ const p = jl('plan.jsonl').filter((x) => x.report_id === 13).at(-1), sysOf = (rid) => jl('plan.jsonl').filter((x) => x.report_id === rid).at(-1)?.sys_hash;
  ok(p?.select && !p.select.error && p.select.on !== false && p.lasting?.open === 1 && p.lasting.project === true, 'plan.jsonl: the selection ran without an error; lasting open 1, project there', JSON.stringify([p?.select?.error, p?.lasting]));
  const c14 = await ask('claude', 14), g15 = await ask('gemini', 15);
  ok(c14.block.includes('동료가 맡은 것: Gemini — [역할] 농사를 맡는다') && sysOf(13) && sysOf(13) === sysOf(15), 'the mates line after the restart; a member\'s system prompt is the same bytes in two calls (the block is in the turn)', `${sysOf(13)} ${sysOf(15)}`);
  ok(g15.block === b1.block && g15.turn.includes('보고 번호 15'), 'the same block in the member\'s next call'); }

// ---------------------------------------------------------------- 3. the direction
console.log('3. the direction, and what was not applied');
const d20 = await ask('gemini', 20, { wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ id: 4, text: DEF, ago_s: 1, state: '받음', active: true }] } } });
ok(d20.out.ok && !('direction' in d20.out.answer) && JSON.parse(fs.readFileSync(FILE, 'utf8')).direction?.text === '방어부터 다지기', 'a direction with the id of an open instruction: the world\'s direction changes, the field does not reach the mod');
const d22 = await ask('claude', 22), d23 = await ask('gemini', 23);
ok(d22.block.includes(`direction: 방어부터 다지기 — Luminous의 말 "${DEF}", 방금`) && d23.block.includes(`direction: 방어부터 다지기 — Luminous의 말 "${DEF}", 방금`), 'every member\'s next turn has it, with the host name kept when it was written', `${d22.block}\n${d23.block}`);
await ask('claude', 21, { wake: { trigger: 'periodic' } });
const n24 = await ask('claude', 24), n25 = await ask('claude', 25);
ok(JSON.parse(fs.readFileSync(FILE, 'utf8')).direction.text === '방어부터 다지기' && n24.block.includes('지난 답에서 반영하지 않은 것: standing s99 — 네 열린 항목에 그런 id가 없음 / direction — order_id가') && !n25.block.includes('지난 답에서'), 'a direction without an instruction and an id that is not the member\'s: not applied, told in the next turn once', n24.block);
{ const l = jl('lasting.jsonl').filter((x) => x.report_id === 21).at(-1);
  ok(l && !l.applied.length && l.not_applied.map((x) => x.why).sort().join() === 'no_id,no_open_order' && l.after.direction === '방어부터 다지기', 'lasting.jsonl: what was not applied and why', JSON.stringify(l)); }

// ---------------------------------------------------------------- 4. the host takes the role back
console.log('4. the role closed');
const s30 = await ask('gemini', 30, { wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ id: 6, text: STOP, ago_s: 1, state: '받음', active: true }] } } });
const f4 = JSON.parse(fs.readFileSync(FILE, 'utf8'));
ok(s30.out.answer?.order === 'done' && !f4.members.gemini.standing.length && f4.members.gemini.closed[0].id === 's1' && f4.members.gemini.closed[0].state === 'drop' && f4.members.gemini.closed[0].close_host_text === STOP, 'the member drops it with the host\'s words: the item goes to closed', JSON.stringify(f4.members.gemini));
const s31 = await ask('gemini', 31), s32 = await ask('claude', 32);
ok(s31.block.includes('standing: 없음') && !s32.block.includes('동료가 맡은 것') && s31.block.includes('project: 밭을 넓힌다'), 'the next turns: no role, no mates line; the project stays');

// an answer whose "for" is not this report's is dropped by the mod: nothing of it is kept
{ const held = fs.readFileSync(FILE, 'utf8'), n = jl('lasting.jsonl').length;
  for (const [rid, what] of [[35, 'another report'], [36, 'another goal_rev'], [37, 'no for']]) {
    const a = await ask('gemini', rid);
    ok(a.out.ok && !('project' in a.out.answer) && !('standing' in a.out.answer) && fs.readFileSync(FILE, 'utf8') === held && jl('lasting.jsonl').length === n, `an answer for ${what}: lasting.json is not changed`);
  } }

// ---------------------------------------------------------------- 5. the switch
console.log('5. the switch');
const on40 = await ask('claude', 41);
fs.writeFileSync(path.join(LOGS, 'lasting.off'), '');
const before = fs.readFileSync(FILE, 'utf8'), nLines = jl('lasting.jsonl').length;
const off41 = await ask('claude', 41), off40 = await ask('claude', 40);
ok(!off41.block && off41.turn === on40.turn.replace(`\n\n${on40.block}`, '') && on40.block, 'logs/lasting.off: no block — the turn is the turn with the block taken out, byte for byte');
ok(off40.out.ok && !('project' in off40.out.answer) && fs.readFileSync(FILE, 'utf8') === before && jl('lasting.jsonl').length === nLines && !('lasting' in jl('plan.jsonl').filter((x) => x.report_id === 40).at(-1)), 'off: the field is still taken out of the answer, nothing applied, no log line, no plan.jsonl field');
fs.rmSync(path.join(LOGS, 'lasting.off'));
ok((await ask('claude', 42)).block.includes('direction: 방어부터 다지기'), 'the mark file removed: the block is back (no restart)');
await stop();
writeCfg({ lasting: { on: false } });
const W2 = 'f'.repeat(32);
ok(await start() && outText.includes('lasting state off'), 'config lasting.on false: the start line says off');
{ const n = calls().length, out = await post({ ...rep('claude', 40), world: W2 }), c = calls().slice(n).at(-1);
  ok(out.ok && !c.turn.includes('오래 가는 것') && !('project' in out.answer) && !fs.existsSync(path.join(ROOT, W2)) && fs.readFileSync(FILE, 'utf8') === before, 'config off: no block, the field taken out, no file made or changed'); }
await stop();

// upperStrategy default-ON + lasting.off: strategy must not read or write lasting.json
{
  const W3 = '9'.repeat(32);
  fs.mkdirSync(path.join(ROOT, W3, 'claude'), { recursive: true });
  fs.writeFileSync(path.join(T, 'fake-strat.mjs'), `export default async () => ({ ok: true, text: JSON.stringify({ goal: '정찰', direction: '새 방향', standing: ['새 역할'] }), ms: 5, model: 'claude-opus-5-6', effort: 'medium', way: 'claude-cli', usage: { input: 100, output: 20 } });`);
  fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: ROOT, kgData: KG, memSqlRead: 'off', surfaceMultiturn: false }));
  fs.writeFileSync(path.join(LOGS, 'lasting.off'), '');
  ok(await start({ AI_BRIDGE_FAKE_STRATEGY: path.join(T, 'fake-strat.mjs') }), 'bridge started with upperStrategy default-ON and lasting.off');
  const r3 = await post({ ...rep('claude', 50, { wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ id: 1, text: '새 방향 잡아줘', ago_s: 1, state: '받음', active: true }] } } }), world: W3 });
  await new Promise((r) => setTimeout(r, 150));
  ok(r3.ok && !fs.existsSync(path.join(ROOT, W3, 'lasting.json')), 'upperStrategy default-ON + lasting.off: strategy does not create or write lasting.json');
  fs.rmSync(path.join(LOGS, 'lasting.off'), { force: true });
  await stop();
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} LASTING WIRING CHECKS OK`);
process.exit(fails ? 1 : 0);
