// lasting.test.mjs — lasting.mjs (what lasts past a join): the fields taken out of an answer, their shape, the rules of
// standing / direction / project on the state, the block's text, the file (unknown keys kept, a broken file never written
// over, no temp file left), the notes of what was not applied, and the two places it touches: reportTurn's block place
// and lastJoinHint's skipWords.
// Run: node test/lasting.test.mjs   (temp folders only)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { DEFAULT_DIRECTION, FILE, takeFields, shapeFields, applyFields, blockText, skipWordsOf, readState, writeState, fileOf, createLasting, sameWords } from '../lasting.mjs';
import { reportTurn } from '../recall-loop.mjs';
import { lastJoinHint } from '../lastjoin.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 700)}` : ''}`); } else console.log(`  [OK] ${what}`); };
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'lasting-'));
const W = 'c'.repeat(32);
const NOW = Date.UTC(2026, 10, 28, 3, 0, 0), NOWS = NOW / 1000;
const report = (activeOrder = { id: 3, text: '@Gemini 앞으로 농사는 네가 맡아', ago_s: 2, state: '받음' }) => ({
  wake: { trigger: 'host_said' },
  state: {
    work: {
      host_orders: [
        { id: 2, text: '@Gemini  구리 10개 캐 와', ago_s: 300, state: '따름' },
        { ...activeOrder, active: true },
      ],
    },
  },
});
const apply = (state, member, w, rep = report(), o = {}) => applyFields(state, { member, fields: shapeFields(w), report: rep, hostName: 'Luminous', nowSec: NOWS, reportId: 7, ...o });
const empty = () => ({ v: 1, world: W, seq: 0, members: {} });

console.log('1. the fields out of the answer');
{
  const a = { decision: 'set', goal: { do: 'explore' }, standing: [{ text: 'x' }], direction: { order_id: 3, text: 'd' }, project: 'p', project_why: 'w', say: 's' };
  const w = takeFields(a);
  ok(w && Object.keys(w).join() === 'standing,direction,project,project_why' && Object.keys(a).join() === 'decision,goal,say', 'the four fields are taken out, the rest of the answer stays', Object.keys(a).join());
  const b = { decision: 'keep', why: 'w' };
  ok(takeFields(b) === null && JSON.stringify(b) === '{"decision":"keep","why":"w"}' && takeFields(null) === null, 'an answer without them: null, the answer as it was');
}

console.log('2. the shape');
{
  const one = shapeFields({ standing: { text: ' 농사를 맡는다 ', order_id: '3' } });
  ok(one.standing.length === 1 && one.standing[0].add.text === '농사를 맡는다' && one.standing[0].add.kind === 'role' && one.standing[0].add.orderId === 3 && !one.drops.length, 'one object alone is a list of one; text trimmed, kind role when missing, order_id "3" read as 3');
  const mix = shapeFields({ standing: [{ text: 'a', kind: 'promise' }, 'x', { kind: 'role' }, { id: 's1', state: 'done' }, { id: 's2', state: 'gone' }, { id: 's3' }, { id: 's4', text: '새 글' }] });
  ok(mix.standing.length === 3 && mix.standing[0].add.kind === 'promise' && mix.standing[1].id === 's1' && mix.standing[1].state === 'done' && mix.standing[2].id === 's4' && mix.standing[2].text === '새 글', 'the wrong entries are left out, the others kept', JSON.stringify(mix.standing));
  ok(mix.drops.length === 4 && mix.drops.some((d) => d.includes('s2') && d.includes('done 또는 drop')) && mix.drops.some((d) => d.includes('standing[1]')), 'each dropped entry has its line', mix.drops.join(' | '));
  const d = shapeFields({ direction: 'x', project: 5, project_why: ['a'] });
  ok(d.direction === null && d.project === undefined && d.projectWhy === undefined && d.drops.length === 3, 'direction not an object, project / project_why not a string: dropped, with lines');
  const n = shapeFields({ standing: null, direction: null, project: null, project_why: null });
  ok(!n.standing.length && n.direction === null && n.project === undefined && !n.drops.length, 'null fields are no fields');
  ok(shapeFields({ project: '' }).project === '' && shapeFields({ direction: { text: 'd' } }).direction.orderId === null, 'project "" is kept (it removes the project); a direction without order_id is read (applied or not by the rule)');
}

console.log('3. standing: adding');
{
  const st = empty();
  const r = apply(st, 'gemini', { standing: [{ order_id: 3, kind: 'role', text: '농사를 맡는다' }] });
  const it = st.members.gemini.standing[0];
  ok(r.changed && r.applied[0].op === 'standing_add' && it.id === 's1' && it.host_text === '@Gemini 앞으로 농사는 네가 맡아' && it.host === 'Luminous' && it.at === NOWS && it.report === 7 && it.kind === 'role', 'order_id in the report: the host words are copied, the host name, the time and the report id kept', JSON.stringify(it));
  ok(r.applied[0].kind === 'role' && r.applied[0].text === '농사를 맡는다' && r.applied[0].host_text === it.host_text, 'the added item is told with id, kind, text and host_text');
  const r2 = apply(st, 'gemini', { standing: [{ kind: 'promise', text: '돌아오면 같이 유리 대장간을 만든다' }, { order_id: 99, text: '횃불을 채워 둔다' }] });
  ok(r2.applied.length === 2 && st.members.gemini.standing[1].host_text === '' && st.members.gemini.standing[1].host === '' && st.members.gemini.standing[2].host_text === '' && !r2.notApplied.length, 'no order_id, or one that is not in the report: kept as written by the member itself (no host words)');
  ok(st.members.gemini.standing.map((x) => x.id).join() === 's1,s2,s3' && st.seq === 3, 'ids go up over the file');
  const st2 = empty(); apply(st2, 'gemini', { standing: [{ order_id: 3, text: '농사를 맡는다' }] });
  const same = apply(st2, 'gemini', { standing: [{ order_id: 9, text: '농사를   맡는다' }] }, report({ id: 9, text: '@gemini 앞으로  농사는 네가 맡아', state: '받음' }));
  ok(same.applied[0].op === 'standing_same' && same.applied[0].id === 's1' && !same.changed && st2.members.gemini.standing.length === 1, 'the same host words (spaces, case) and the same text: no new item');
  const two = apply(st2, 'gemini', { standing: [{ order_id: 3, text: '내일 같이 보스를 잡는다', kind: 'promise' }] });
  ok(two.applied[0].op === 'standing_add' && st2.members.gemini.standing.length === 2, 'the same host words with another text: a new item (one line of the host can hold two)');
  const other = apply(st2, 'claude', { standing: [{ order_id: 3, text: '농사를 맡는다' }] });
  ok(other.applied[0].op === 'standing_add' && st2.members.claude.standing[0].id === 's3', 'another member with the same words and text: its own item, the ids never the same');
}

console.log('4. standing: closing and rewording');
{
  const st = empty();
  apply(st, 'gemini', { standing: [{ order_id: 3, text: '농사를 맡는다' }, { text: '약속 하나', kind: 'promise' }] });
  apply(st, 'claude', { standing: [{ text: '탐험을 맡는다' }] });
  const r = apply(st, 'gemini', { standing: [{ id: 's2', state: 'done' }] });
  ok(r.applied[0].op === 'standing_done' && st.members.gemini.standing.length === 1 && st.members.gemini.closed[0].id === 's2' && st.members.gemini.closed[0].state === 'done' && st.members.gemini.closed[0].closed_at === NOWS, 'done: the item goes to closed with its state and time');
  const stop = report({ id: 5, text: '@Gemini 농사는 이제 그만해도 돼', state: '받음' });
  const r2 = apply(st, 'gemini', { standing: [{ id: 's1', state: 'drop', note: '호스트가 그만하라고 함', order_id: 5 }] }, stop);
  const c = st.members.gemini.closed[1];
  ok(r2.applied[0].op === 'standing_drop' && c.state === 'drop' && c.note === '호스트가 그만하라고 함' && c.close_host_text === '@Gemini 농사는 이제 그만해도 돼' && c.host_text === '@Gemini 앞으로 농사는 네가 맡아' && !st.members.gemini.standing.length, 'drop with order_id: the closing host words are copied, the note kept, the item\'s own words stay');
  const r3 = apply(st, 'gemini', { standing: [{ id: 's3', state: 'drop' }, { id: 's9', state: 'done' }] });
  ok(!r3.changed && r3.notApplied.length === 2 && r3.notApplied.every((n) => n.why === 'no_id') && st.members.claude.standing.length === 1, 'another member\'s id and an id that is not there: not applied, told', JSON.stringify(r3.notApplied));
  const r4 = apply(st, 'claude', { standing: [{ id: 's3', text: '탐험과 지도를 맡는다', kind: 'role' }] });
  ok(r4.applied[0].op === 'standing_text' && st.members.claude.standing[0].text === '탐험과 지도를 맡는다' && st.members.claude.standing[0].id === 's3', 'id + text: the item is reworded, its id stays');
}

console.log('5. direction');
{
  const st = empty();
  const ask = report({ id: 4, text: '@모두 앞으로는 방어부터 다지자', state: '받음' });
  const no = apply(st, 'gemini', { direction: { text: '방어부터 다지기' } }, ask);
  ok(!no.changed && !st.direction && no.notApplied[0].what === 'direction' && no.notApplied[0].why === 'no_open_order', 'no order_id: not changed, told');
  const closed = apply(st, 'gemini', { direction: { order_id: 4, text: '방어부터 다지기' } }, report({ id: 4, text: '@모두 앞으로는 방어부터 다지자', state: '끝남' }));
  ok(!closed.changed && !st.direction && closed.notApplied[0].why === 'no_open_order', 'order_id of a closed instruction (the latest, 끝남): not changed');
  const yes = apply(st, 'gemini', { direction: { order_id: 4, text: '방어부터 다지기' } }, ask);
  ok(yes.changed && yes.applied[0].op === 'direction_set' && st.direction.text === '방어부터 다지기' && st.direction.by === 'gemini' && st.direction.host_text === '@모두 앞으로는 방어부터 다지자' && st.direction.host === 'Luminous', 'order_id of an open instruction of this report: the world\'s direction changes, the host words copied');
  const second = apply(st, 'claude', { direction: { order_id: 8, text: '성벽과 함정부터' } }, report({ id: 8, text: '@모두  앞으로는 방어부터 다지자', state: '받음' }));
  ok(!second.changed && second.applied[0].op === 'direction_already' && st.direction.text === '방어부터 다지기' && !second.notApplied.length, 'another member with the same host words: the first one stays (log only)');
  const again = apply(st, 'gemini', { direction: { order_id: 4, text: '방어 시설부터 다지기' } }, ask);
  ok(again.changed && st.direction.text === '방어 시설부터 다지기', 'the member that wrote it rewords it with the same host words');
  const open = apply(st, 'grok', { direction: { order_id: 2, text: '구리부터' } });
  ok(open.changed && st.direction.by === 'grok' && st.direction.host_text === '@Gemini  구리 10개 캐 와', 'an earlier open instruction (host_orders_open) counts too');
}

console.log('6. project');
{
  const st = empty();
  const a = apply(st, 'grok', { project: ' 구리 장비를 갖춘다 ', project_why: '주석 지대 준비' });
  ok(a.changed && a.applied[0].op === 'project_set' && st.members.grok.project.text === '구리 장비를 갖춘다' && st.members.grok.project.why === '주석 지대 준비' && st.members.grok.project.at === NOWS, 'written: the member\'s project');
  const b = apply(st, 'grok', { project: '구리 장비를 갖춘다' }, report(), { nowSec: NOWS + 600 });
  ok(!b.changed && !b.applied.length && st.members.grok.project.at === NOWS, 'the same text again: nothing applied (the time it was written stays)');
  const c = apply(st, 'grok', { project: '주석 장비로 올린다' });
  ok(c.changed && st.members.grok.project.text === '주석 장비로 올린다' && st.members.grok.project.why === '', 'a new text: replaced');
  ok(!apply(st, 'grok', { decision: 'keep' }).changed && st.members.grok.project.text === '주석 장비로 올린다', 'no field: as it was');
  const w = apply(st, 'grok', { project_why: '다음 지대가 버겁다' });
  ok(w.changed && w.applied[0].op === 'project_why' && st.members.grok.project.why === '다음 지대가 버겁다', 'project_why alone: the reason of the project there is');
  const d = apply(st, 'grok', { project: '' });
  ok(d.changed && d.applied[0].op === 'project_clear' && !st.members.grok.project, '"" removes it');
  const n = apply(st, 'grok', { project_why: 'x' });
  ok(!n.changed && n.notApplied[0].why === 'no_project', 'project_why without a project: not applied, told');
}

console.log('7. the block');
{
  const e = blockText(null, { member: 'gemini', nowMs: NOW });
  ok(e === `오래 가는 것 (접속이 끝나도 남는다):\ndirection: ${DEFAULT_DIRECTION} (기본값)\nstanding: 없음\nproject: 없음`, 'an empty world: four lines, the default direction', e);
  const st = empty();
  const day = 86400;
  apply(st, 'gemini', { standing: [{ order_id: 3, text: '농사를 맡는다' }] }, report(), { nowSec: NOWS - 3 * day });
  apply(st, 'gemini', { standing: [{ kind: 'promise', text: '돌아오면 같이 유리 대장간을 만든다' }] }, report(), { nowSec: NOWS - 3 * 3600 });
  apply(st, 'gemini', { standing: [{ order_id: 3, kind: 'guard', text: '기지를 지킨다' }] }, report({ id: 3, text: '/ai goal 지키기', state: '따름' }), { nowSec: NOWS - 30 });
  apply(st, 'claude', { standing: [{ text: '탐험을 맡는다' }, { text: '횃불을 채운다', kind: 'promise' }] });
  apply(st, 'gemini', { direction: { order_id: 3, text: '방어부터 다지기' }, project: '구리 장비를 갖춘다' }, report(), { nowSec: NOWS - 40 * 60 });
  const b = blockText(st, { member: 'gemini', names: { claude: 'Claude', gemini: 'Gemini' }, nowMs: NOW, hostName: 'Luminous' });
  const L = b.split('\n');
  const dOld = new Date((NOWS - 3 * day) * 1000), md = `${dOld.getMonth() + 1}/${dOld.getDate()}`;
  ok(L[0] === '오래 가는 것 (접속이 끝나도 남는다):' && L[1] === 'direction: 방어부터 다지기 — Luminous의 말 "@Gemini 앞으로 농사는 네가 맡아", 40분 전', 'the direction with the host words and when', L[1]);
  ok(L[2] === 'standing:' && L[3].startsWith('- s1 [역할] 농사를 맡는다 — Luminous의 말 "@Gemini 앞으로 농사는 네가 맡아", ' + md + ' ') && L[3].endsWith('에 받음'), 'a standing item: id, kind, text, the host words, the day it was taken (an older day: the date)', L[3]);
  ok(L[4] === '- s2 [약속] 돌아오면 같이 유리 대장간을 만든다 — 호스트 말 없이 스스로 적음, 3시간 전에 적음', 'an item without host words says so; hours ago', L[4]);
  ok(L[5] === '- s3 [guard] 기지를 지킨다 — "/ai goal 지키기", 방금 받음', 'another kind as written; a /ai goal without "의 말"; just now', L[5]);
  ok(L[6] === '동료가 맡은 것: Claude — [역할] 탐험을 맡는다, [약속] 횃불을 채운다', 'the other members\' open items in one line', L[6]);
  ok(L[7] === 'project: 구리 장비를 갖춘다 (40분 전에 적음)' && L.length === 8, 'the project and when', L[7]);
  const c = blockText(st, { member: 'claude', names: { gemini: 'Gemini' }, nowMs: NOW, notes: ['direction — x', 'standing s9 — y'] });
  ok(c.includes('동료가 맡은 것: Gemini — [역할] 농사를 맡는다') && c.includes('project: 없음') && c.endsWith('지난 답에서 반영하지 않은 것: direction — x / standing s9 — y'), 'another member\'s block: its own items, the mates line, the notes last', c);
  const y = { ...empty(), direction: { text: 'd', host_text: 'h', host: '', at: NOWS - day } };
  ok(/^direction: d — 호스트의 말 "h", 어제 \d\d:\d\d$/m.test(blockText(y, { member: 'grok', nowMs: NOW })), 'yesterday: "어제 HH:MM"; no host name known: 호스트', blockText(y, { member: 'grok', nowMs: NOW }));
  ok(blockText(y, { member: 'grok', nowMs: NOW, hostName: 'Luminous' }).includes('Luminous의 말 "h"'), 'an item kept without a host name gets the name known now');
  const sk = skipWordsOf(st, 'gemini');
  ok(sk.has(sameWords('@gemini 앞으로  농사는 네가 맡아')) && sk.has('/ai goal 지키기') && sk.size === 2 && skipWordsOf(null, 'gemini').size === 0, 'skipWords: the host words of the member\'s open items and the direction, folded');
}

console.log('8. the file');
{
  const root = path.join(TMP, 'AIPlayers'), dir = path.join(root, W);
  fs.mkdirSync(dir, { recursive: true });
  ok(readState(root, W).ok && readState(root, W).state === null, 'no file: an empty world');
  fs.writeFileSync(fileOf(root, W), JSON.stringify({ v: 1, world: W, seq: 4, later: { a: 1 }, members: { gemini: { standing: [], badge: 'x', projects: [1] } } }));
  const L = createLasting({ root, names: { gemini: 'Gemini', claude: 'Claude' }, logsDir: TMP, now: () => NOW });
  const res = L.apply({ world: W, member: 'gemini', fields: { standing: [{ order_id: 3, text: '농사를 맡는다' }], project: 'p' }, report: report(), reportId: 7, trigger: 'host_said', hostName: 'Luminous', say: true });
  const after = JSON.parse(fs.readFileSync(fileOf(root, W), 'utf8'));
  ok(after.later?.a === 1 && after.members.gemini.badge === 'x' && after.members.gemini.projects[0] === 1 && after.members.gemini.standing[0].id === 's5' && after.members.gemini.project.text === 'p', 'unknown keys (top and under a member) are kept; the id goes on from the file\'s seq', JSON.stringify(after));
  ok(res.applied.join() === 'standing_add,project_set' && res.added?.length === 1 && res.added[0].id === 's5' && res.added[0].kind === 'role' && res.added[0].text === '농사를 맡는다' && res.added[0].host_text === '@Gemini 앞으로 농사는 네가 맡아' && res.wrote.join() === 'standing,project', 'apply() returns what was written, the ops, and the standing items this answer added', JSON.stringify(res));
  ok(fs.readdirSync(dir).join() === FILE, 'no temp file left', fs.readdirSync(dir).join());
  const line = JSON.parse(fs.readFileSync(path.join(TMP, 'lasting.jsonl'), 'utf8').trim().split('\n').at(-1));
  ok(line.member === 'gemini' && line.report_id === 7 && line.trigger === 'host_said' && line.say === true && line.wrote.project === 'p' && line.applied[0].op === 'standing_add' && line.after.open === 1 && line.after.project === true && line.after.direction === '기본값', 'lasting.jsonl: one line with what was written, applied and the state after', JSON.stringify(line));
  // notes: told in the next block, kept until a turn that carried them went out
  L.apply({ world: W, member: 'gemini', fields: { direction: { text: 'd' }, standing: [{ id: 's77', state: 'done' }] }, report: report() });
  const r1 = L.read({ world: W, member: 'gemini', hostName: 'Luminous' });
  ok(r1.block.includes('지난 답에서 반영하지 않은 것: standing s77 — 네 열린 항목에 그런 id가 없음 / direction — ') && r1.log.notes === 2 && r1.log.shown && r1.log.open === 1 && r1.log.project === true, 'what was not applied is in the member\'s next block', r1.block);
  ok(L.read({ world: W, member: 'gemini' }).block.includes('지난 답에서 반영하지 않은 것') && !L.read({ world: W, member: 'claude' }).block.includes('지난 답에서'), 'still there when read again (no call went out); not in another member\'s block');
  L.shown(`${W}/gemini`);
  ok(!L.read({ world: W, member: 'gemini' }).block.includes('지난 답에서'), 'after shown(): gone');
  ok(L.read({ world: W, member: 'claude' }).block.includes('동료가 맡은 것: Gemini — [역할] 농사를 맡는다') && L.read({ world: W, member: 'claude' }).skipWords.size === 0, 'another member reads the mates line from the same file');
  // a broken file: never written over, no block, the fields not applied, told
  fs.writeFileSync(fileOf(root, W), '{"v":1, "members": {');
  const rb = L.read({ world: W, member: 'gemini' });
  const ab = L.apply({ world: W, member: 'gemini', fields: { project: 'q' }, report: report() });
  ok(!rb.block && rb.log.shown === false && /parse/.test(rb.log.error) && /parse/.test(ab.error) && fs.readFileSync(fileOf(root, W), 'utf8') === '{"v":1, "members": {', 'a broken file: no block, nothing applied, the file as it was', JSON.stringify([rb.log, ab]));
  fs.rmSync(fileOf(root, W));
  ok(L.read({ world: W, member: 'gemini' }).block.includes('지난 답의 standing·direction·project를 저장하지 못함'), 'and the member is told its last fields were not saved');
  // the world's folder is the mod's: not made here
  const W2 = 'd'.repeat(32);
  const nw = L.apply({ world: W2, member: 'gemini', fields: { project: 'q' }, report: report() });
  ok(/no world folder/.test(nw.error) && !fs.existsSync(path.join(root, W2)) && L.read({ world: W2, member: 'gemini' }).block.includes('저장하지 못함'), 'no world folder: not made, not saved, told', JSON.stringify(nw));
  writeState(root, W, { v: 1, world: W, seq: 0, members: {} });
  ok(readState(root, W).state.seq === 0 && fs.readdirSync(dir).join() === FILE, 'writeState: the file, nothing else');
  // the switch and the world id
  let on = true; const S = createLasting({ root, on: () => on });
  ok(S.usable(W) && !S.usable('../../x') && !S.usable('') && (on = false, !S.usable(W)) && !S.on(), 'usable: the switch on and a 32-hex world id');
}

console.log('9. reportTurn: the block\'s place');
{
  const b = { report_id: 7, goal_rev: 3, report: { wake: { trigger: 'plan_done' } } };
  const BLOCK = '오래 가는 것 (접속이 끝나도 남는다):\ndirection: x (기본값)\nstanding: 없음\nproject: 없음';
  const FORL = '답은 JSON 하나만. "for"에는 {"report": 7, "goal_rev": 3}를 그대로 넣는다.';
  const opts = { prefetched: 'PF', searchNote: 'NOTE' };
  ok(reportTurn(b, opts) === reportTurn(b, { ...opts, lasting: '' }) && !reportTurn(b, opts).includes('오래 가는 것'), 'no block: the turn as before');
  const off = reportTurn(b, { ...opts, lasting: BLOCK });
  ok(off === ['보고 번호 7, 목표 수정 번호 3.', '이번 구간 보고(JSON):', JSON.stringify(b.report), '', 'PF', '', 'NOTE', '', BLOCK, '', FORL].join('\n'), 'the number line at the top (selection off): the block after the search note, before the last blank line', off);
  const on = reportTurn(b, { ...opts, lasting: BLOCK, numberLast: true, lead: 'LEAD' });
  ok(on === ['LEAD', '', '이번 구간 보고(JSON):', JSON.stringify(b.report), '', 'PF', '', 'NOTE', '', BLOCK, '', '보고 번호 7, 목표 수정 번호 3.', FORL].join('\n'), 'the number line last (the brief split): the block just above it', on);
  ok(reportTurn(b, { lasting: BLOCK }) === ['보고 번호 7, 목표 수정 번호 3.', '이번 구간 보고(JSON):', JSON.stringify(b.report), '', BLOCK, '', FORL].join('\n'), 'nothing else in the turn: after the report');
  ok(reportTurn(b, { ...opts, time: '12/25(금) 14:40' }) === `[보고 시각: 12/25(금) 14:40]\n\n${reportTurn(b, opts)}`, 'the time of the report is the first line');
}

console.log('10. lastJoinHint: skipWords');
{
  const T0 = 1_800_000_000;
  const R = (id, kind, o = {}) => ({ id, kind, t: T0 + id, sess: 's1', ...o });
  const ev = [R(1, 'session_start'),
    R(2, 'order', { atEnd: true, text: '@Gemini 구리 광석 10개 캐 와', was: '따름', now: '접속끝', host: 'Luminous' }),
    R(3, 'order', { atEnd: true, text: '@Gemini 앞으로 농사는 네가 맡아', was: '따름', now: '접속끝', host: 'Luminous' }),
    R(4, 'session_end')];
  const base = lastJoinHint({ ev, report: {}, nowSec: T0 + 600 });
  ok(base.block.includes('구리 광석 10개') && base.block.includes('농사는 네가 맡아') && base.log.items === 2, 'no skipWords: both instructions, as before');
  const same = lastJoinHint({ ev, report: {}, nowSec: T0 + 600, skipWords: null }), emptySet = lastJoinHint({ ev, report: {}, nowSec: T0 + 600, skipWords: new Set() });
  ok(same.block === base.block && emptySet.block === base.block && JSON.stringify(same.log) === JSON.stringify(base.log), 'skipWords null or empty: the same result');
  const sk = lastJoinHint({ ev, report: {}, nowSec: T0 + 600, skipWords: new Set([sameWords('@gemini  앞으로 농사는 네가 맡아')]) });
  ok(sk.block.includes('구리 광석 10개') && !sk.block.includes('농사는 네가 맡아') && sk.log.items === 1, 'the instruction the lasting block carries is left out; the one-time one stays', sk.block);
  const all = lastJoinHint({ ev, report: {}, nowSec: T0 + 600, skipWords: new Set([sameWords('@Gemini 앞으로 농사는 네가 맡아'), sameWords('@Gemini 구리 광석 10개 캐 와')]) });
  ok(!all.block && all.log.skipped_why === 'all_lasting' && all.log.given === false, 'every item carried there: no block (all_lasting)');

  // Closed latest order omitted from state.work.host_orders is still matched via goal_facts.orders
  const closedGf = {
    v: 6,
    known: true,
    orders: new Map([
      [99, { id: 99, state: '끝남', text: '@Gemini 구리 광석 10개 캐 와', is_cmd: false, ago_s: 15, unix: T0 + 585, goal: null }],
    ]),
  };
  const ljClosed = lastJoinHint({ ev, report: { state: { work: { host_orders: [] } } }, goalFacts: closedGf, nowSec: T0 + 600 });
  ok(ljClosed.block.includes('농사는 네가 맡아') && !ljClosed.block.includes('구리 광석 10개') && ljClosed.log.items === 1,
    'lastJoinHint skips an order re-given and already closed in this interval via goal_facts.orders', ljClosed.block);

  const stClosed = { v: 1, world: 'a'.repeat(32), seq: 0, members: {} };
  const apClosed = applyFields(stClosed, {
    member: 'gemini',
    fields: shapeFields({
      standing: [{ text: '구리 광석 담당', kind: 'role', order_id: 99 }],
      direction: { order_id: 99, text: '구리 우선' },
    }),
    report: { state: { work: { host_orders: [] } } },
    goalFacts: closedGf,
    hostName: 'Luminous',
    nowSec: T0 + 600,
    reportId: 7,
  });
  ok(stClosed.members.gemini.standing[0]?.host_text === '@Gemini 구리 광석 10개 캐 와'
    && apClosed.notApplied.some((n) => n.what === 'direction' && n.why === 'no_open_order'),
    'lasting applyFields resolves host_text of closed latest order via goal_facts.orders while direction still requires an open order',
    JSON.stringify({ standing: stClosed.members.gemini.standing, notApplied: apClosed.notApplied }));
}

fs.rmSync(TMP, { recursive: true, force: true });
console.log(fails ? `FAILED ${fails} of ${checks}` : `ALL ${checks} LASTING CHECKS OK`);
process.exit(fails ? 1 : 0);
