// role-check.test.mjs — role-check.mjs (the role check of an answer's new standing items): the checker's texts, its
// answer read as verdicts, the re-ask text, what the kept answer did with each item, and one decision's run with a fake
// member CLI, a fake checker and a real lasting.mjs on a temp folder: 가능 as it is / 일부 · 불가능 asked again and the second
// answer kept / no time: the first answer kept and the verdict in the next turn / a checker that fails: as it is /
// a re-ask that fails / the mod gone / the switch. Also lasting.mjs's part of it (fresh, mark, the block's tag).
// Run: node test/role-check.test.mjs   (temp folders only)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { LIST_FILE, DEFAULTS, systemText, turnText, parseVerdicts, normVerdict, normOthers, verdictLine, reaskText, outcomes, createRoleCheck } from '../role-check.mjs';
import { createLasting, freshStanding, blockText, readState, applyFields, shapeFields } from '../lasting.mjs';
import { lastCallSec } from '../recall-loop.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${String(extra).slice(0, 900)}` : ''}`); } else console.log(`  [OK] ${what}`); };
const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'role-check-'));
const HOST = '@Gemini 기지 설계는 네가 맡아', FARM = '@Gemini 앞으로 농사는 네가 맡아';
const report = (text = HOST, extra = {}) => ({ wake: { trigger: 'host_said' }, state: { work: { host_orders: [{ id: 3, text, ago_s: 1, state: '받음', active: true }] } }, ...extra });

console.log('1. the checker\'s texts');
{
  const list = fs.readFileSync(LIST_FILE, 'utf8');
  const sys = systemText(list);
  ok(sys.startsWith('너는 Core Keeper 게임 모드의 역할 검수자다.') && sys.includes('- 가능: ') && sys.includes('- 일부: ') && sys.includes('- 불가능: '), 'the system text: the task and the three verdicts');
  ok(sys.includes('{"verdict": "가능" | "일부" | "불가능", "can": ') && sys.includes('## 참고 자료: 캐릭터 LLM이 고를 수 있는 목표') && sys.includes('[가능]') && sys.includes('[일부]') && sys.includes('[불가능]') && sys.trimEnd().endsWith('비추어 판정한다.'), 'the answer shape, then the list file: the goal kinds and the three groups');
  ok(sys.includes('- 기지 설계(구역·자리·캘 곳) {다른 쪽이 함: 별도 LLM 호출이 정함}') && sys.includes('- 놓인 물건 옮기기(재배치)') && /- 농사\(자기 밭/.test(sys) && sys.includes('- 낚시 {아무도 안 함') && sys.includes('"others": "다른 쪽" | "아무도" | ""'), 'the list names base design as done elsewhere, fishing as done by nobody, farming as 가능; the answer has others');
  const posCan = sys.indexOf('[가능]'), posPart = sys.indexOf('[일부]'), posNo = sys.indexOf('[불가능]');
  const canBlock = sys.slice(posCan, posPart), partBlock = sys.slice(posPart, posNo), noBlock = sys.slice(posNo);
  ok(sys.includes('sleep(침대에서 자기)') && sys.includes('use(가방 물건 한 번 직접 쓰기)') && sys.includes('hunt(보스 사냥)')
    && sys.includes('가능한 범위 안에서 자연스럽게 표현한 약속·역할')
    && sys.includes('세부 예외나 미지원 대상을 따로 덧붙이지 않았더라도 가능에 해당하며')
    && canBlock.includes('- 침대에서 자기·쉬기(sleep:') && canBlock.includes('- 지정한 소모품·음식·물약·악기 한 번 쓰기(use:')
    && canBlock.includes('- 보스 잡기(초반 지원 보스 8종:') && canBlock.includes('고름') && !partBlock.includes('- 보스 잡기')
    && canBlock.includes('일상적인 보스 사냥 약속은 예외 대상을 따로 적지 않아도 가능')
    && canBlock.includes('미지원 보스를 직접 지목하거나 모든 보스를 예외 없이 잡겠다고 맡는 경우는 제외')
    && canBlock.includes('연주 성공 보장과 평소 자동 먹기 시점 결정은 별개')
    && !noBlock.includes('침대에서 자기'),
    'sleep, use, and hunt appear in the goal list and [가능], with relaxed natural-promise criteria');
  ok(sys.includes('look(상자 열어 내용 보기)') && sys.includes('sort_chest(상자 안 정렬)')
    && canBlock.includes('- 상자를 열어 내용만 확인하기·상자 안 정렬(look·sort_chest: 상자 하나나 상자 구역을 가리킴 — 정렬 요청 뒤 칸 변화가 안 보이면 결과 모름)')
    && !noBlock.includes('상자를 열어 내용만 확인하기') && !noBlock.includes('상자 안 정렬'),
    'look and sort_chest appear in the goal list and [가능] (not [불가능]), with the unknown result of a sort said');
  ok(noBlock.includes('- 가방 정렬(가득 찼을 때 한 번·무덤 회수 때, 핫바 되돌림 포함) {다른 쪽이 함: 스크립트 자동}')
    && !noBlock.includes('본 기지 대기 중 근처 기지 상자 빠른 쌓기')
    && noBlock.includes('- 지정해서 시키는 빠른 쌓기(근처·지정 상자) {아무도 안 함: 빠른 쌓기 지시 없음}')
    && !noBlock.includes('현재 빠른 쌓기 지시·자동 실행 없음')
    && noBlock.includes('- 가방 안 원하는 칸으로 직접 옮기기 {아무도 안 함: 임의 배치 기능 없음}')
    && !sys.includes('행동 판단기') && !sys.includes('아래층') && !sys.includes('P-137') && !sys.includes('P-138'),
    'the three [불가능] inventory/chest lines: bag sort is done by the script (다른 쪽), quick stack on request and bag slot moves by nobody; retired auto quick-stack line removed');
  ok(systemText('﻿a\r\nb\n\n') === systemText('a\nb'), 'the list is taken without a BOM, CRLF or trailing blank lines');
  ok(turnText('Gemini', [{ text: '기지 설계를 맡는다', kind: 'role', host_text: HOST }]) === `캐릭터: Gemini\n호스트의 말: "${HOST}"\n캐릭터가 적은 역할: "기지 설계를 맡는다"`, 'one item: the three lines');
  const two = turnText('Gemini', [{ text: 'a', kind: 'role', host_text: 'h' }, { text: 'b', kind: 'promise', host_text: '' }]);
  ok(two.includes('1. 호스트의 말: "h" / 캐릭터가 적은 역할: "a"') && two.includes('2. 호스트의 말: (없음 — 캐릭터가 스스로 적음) / 캐릭터가 적은 약속: "b"') && two.includes('{"items": ['), 'several items: numbered, a promise and an item without host words said so, the answer as items', two);
}

console.log('2. the checker\'s answer');
{
  ok(normVerdict('가능') === '가능' && normVerdict(' 불가능 ') === '불가능' && normVerdict('일부만 가능') === '일부' && normVerdict('불가') === '불가능' && normVerdict('yes') === null, 'the verdict word, read loosely');
  const v = parseVerdicts('```json\n{"verdict": "불가능", "can": "", "why": "별도 호출이 정한다"}\n```', 1);
  ok(v && v.length === 1 && v[0].verdict === '불가능' && v[0].can === '' && v[0].why === '별도 호출이 정한다', 'one object for one item');
  const m = parseVerdicts('{"items": [{"verdict": "가능", "can": "", "why": "a"}, {"verdict": "일부", "can": "농사", "why": "b"}]}', 2);
  ok(m && m[0].verdict === '가능' && m[1].verdict === '일부' && m[1].can === '농사', 'items for several');
  ok(parseVerdicts('{"items": [{"verdict": "가능"}]}', 1)?.[0].verdict === '가능', 'items of one is read too');
  const o = parseVerdicts('{"items": [{"verdict": "불가능", "others": "다른 쪽", "why": "a"}, {"verdict": "일부", "can": "준비", "others": "아무도", "why": "b"}, {"verdict": "가능", "others": "아무도"}, {"verdict": "불가능", "why": "c"}]}', 4);
  ok(o && o.map((x) => x.others).join() === 'others,none,,', 'others: 다른 쪽 / 아무도; none for 가능 and when not said', JSON.stringify(o));
  ok(normOthers(' 다른 쪽') === 'others' && normOthers('\t아무도 ') === 'none' && normOthers('글쎄') === null, 'others read with spaces around it');
  ok(parseVerdicts('{"verdict": "가능"}', 2) === null && parseVerdicts('{"items": [{"verdict": "가능"}]}', 2) === null && parseVerdicts('모르겠다', 1) === null && parseVerdicts('{"verdict": "글쎄"}', 1) === null, 'a wrong count, no JSON, an unknown word: null');
}

console.log('3. the words to the member and what the kept answer did');
{
  const it = { text: '기지 설계를 맡는다', kind: 'role', host_text: HOST, verdict: '불가능', can: '', why: '기지 설계는 별도 LLM 호출이 정한다' };
  const part = { text: '농사와 기지 설계를 맡는다', kind: 'role', host_text: 'h', verdict: '일부', can: '농사', why: '기지 설계는 별도 호출' };
  ok(verdictLine(it, 'Luminous') === `"기지 설계를 맡는다"(Luminous의 말 "${HOST}"): 불가능. 까닭: 기지 설계는 별도 LLM 호출이 정한다 → 이 일은 맡지 못한다는 것을 say로 Luminous에게 알린다.`, 'a 불가능 line, telling the host', verdictLine(it, 'Luminous'));
  ok(verdictLine(part) === '"농사와 기지 설계를 맡는다"(호스트의 말 "h"): 일부. 할 수 있는 부분: 농사. 까닭: 기지 설계는 별도 호출 → 못 맡는 부분을 say로 호스트에게 알린다.' && verdictLine({ text: 'x', host_text: '', verdict: '가능' }) === '"x"(스스로 적음): 가능.', 'a 일부 line with the part; a 가능 line; an item of its own');
  ok(verdictLine({ ...it, others: 'others' }, 'Luminous') === `"기지 설계를 맡는다"(Luminous의 말 "${HOST}"): 불가능. 까닭: 기지 설계는 별도 LLM 호출이 정한다 → 이 일은 모드의 다른 기능이 맡으니 역할에는 네가 할 수 있는 부분만 적는다.`, 'done elsewhere: the host is not told, the role keeps its own part');
  const bagSortRaw = parseVerdicts('{"verdict": "불가능", "can": "", "others": "다른 쪽", "why": "가방이 가득 차거나 무덤 회수 때 스크립트가 자동 정렬한다"}', 1);
  ok(bagSortRaw && bagSortRaw[0].verdict === '불가능' && bagSortRaw[0].others === 'others'
    && verdictLine({ text: '가방 자동 정렬을 맡는다', kind: 'role', host_text: '@Gemini 가방 정렬은 네가 맡아', ...bagSortRaw[0] }, 'Luminous')
      .endsWith('→ 이 일은 모드의 다른 기능이 맡으니 역할에는 네가 할 수 있는 부분만 적는다.'),
    'standalone bag sort verdict maps others="다른 쪽" to done-elsewhere without telling the host');
  const tunnel = { text: '동쪽으로 통로를 뚫는다', kind: 'promise', host_text: '동쪽으로 길 좀 내 줘', verdict: '일부', can: '바닥·다리 깔기', others: 'none', why: '지정한 선을 따라 벽 파기는 지원하지 않는다' };
  ok(verdictLine(tunnel, 'Luminous').endsWith('→ 못 맡는 부분을 say로 Luminous에게 알린다.') && verdictLine({ ...part, others: 'others' }).endsWith('→ 못 하는 부분은 모드의 다른 기능이 맡으니 역할에는 네가 할 수 있는 부분만 적는다.') && verdictLine({ ...tunnel, host_text: '' }) === '"동쪽으로 통로를 뚫는다"(스스로 적음): 일부. 할 수 있는 부분: 바닥·다리 깔기. 까닭: 지정한 선을 따라 벽 파기는 지원하지 않는다', 'done by nobody: the host is told; 일부 done elsewhere; done by nobody but of its own: nobody told');
  const first = { decision: 'keep', say: '맡을게요', standing: [{ order_id: 3, kind: 'role', text: '기지 설계를 맡는다' }] };
  const t = reaskText(first, [it], 'Luminous');
  ok(t.startsWith('\n너의 앞선 답: {"decision":"keep"') && t.includes('"standing":[{"order_id":3') && t.includes('역할 검수 결과') && t.includes('- "기지 설계를 맡는다"(Luminous의 말')
    && t.includes('게임 채팅(say)은 호스트와 나누는 동료의 말이라') && t.includes('시스템·모드 용어 대신 게임 속 자연스러운 표현으로 적는다.')
    && t.includes('앞선 답은 아직 게임에 전해지지 않았고') && t.trimEnd().endsWith('recall은 쓰지 않는다.'), 'the re-ask: the first answer with its standing, the verdict lines, natural chat note, the facts, write it again', t);
  const A = (...texts) => texts.map((text, i) => ({ id: `s${i + 1}`, text }));
  ok(outcomes([it], null, true).join() === 'not_applied', 'nothing applied: not_applied');
  ok(outcomes([it], [], true).join() === 'removed' && outcomes([it], A('기지 설계를  맡는다'), true).join() === 'kept' && outcomes([it], A('기지 배치를 돕는다'), true).join() === 'reworded', 'the second answer: removed / kept (the same words) / reworded');
  ok(outcomes([it], A('기지 설계를 맡는다'), false).join() === 'as_first', 'the first answer stayed: as_first');
  ok(outcomes([{ text: 'a', verdict: '가능' }, part], A('a', '농사를 맡는다'), true).join() === 'ok,reworded' && outcomes([{ text: 'a', verdict: '가능' }, part], A('a'), true).join() === 'ok,removed', 'a 가능 item beside it keeps its own line');
}

console.log('4. the time for one more call (recall-loop.mjs lastCallSec)');
{
  ok(lastCallSec(100) === 90 && lastCallSec(50) === 47 && lastCallSec(11) === 8 && lastCallSec(10.9) === 0 && lastCallSec(-5) === 0, 'min(90, left - 3), floored; under 8 s: none');
}

console.log('5. lasting.mjs\'s part: what an answer would add, the check kept on an item, the block');
{
  const W = 'a'.repeat(32), root = path.join(TMP, 'p5');
  fs.mkdirSync(path.join(root, W), { recursive: true });
  const st = { v: 1, world: W, seq: 1, members: { gemini: { standing: [{ id: 's1', kind: 'role', text: '농사를 맡는다', host: 'Luminous', host_text: FARM, at: 1, changed: 1, report: 1 }], closed: [] } } };
  const ans = { decision: 'keep', standing: [{ order_id: 3, kind: 'role', text: '기지 설계를 맡는다' }, { id: 's1', state: 'done' }, { kind: 'promise', text: '같이 간다' }, 'x'] };
  const f = freshStanding(st, { member: 'gemini', answer: ans, report: report() });
  ok(f.length === 2 && f[0].text === '기지 설계를 맡는다' && f[0].host_text === HOST && f[0].kind === 'role' && f[1].kind === 'promise' && f[1].host_text === '' && JSON.stringify(ans.standing[0]) === '{"order_id":3,"kind":"role","text":"기지 설계를 맡는다"}', 'the new items with their host words; a state change and a bad part are not items; the answer is not changed', JSON.stringify(f));
  ok(freshStanding(st, { member: 'gemini', answer: { standing: { order_id: 3, text: ' 농사를  맡는다' } }, report: report(FARM) }).length === 0 && freshStanding(st, { member: 'claude', answer: { standing: { order_id: 3, text: '농사를 맡는다' } }, report: report(FARM) }).length === 1, 'an item the member keeps already (the same host words and text) is not new; another member\'s is');
  ok(freshStanding(null, { member: 'gemini', answer: { decision: 'keep' }, report: report() }).length === 0 && freshStanding(null, { member: 'gemini', answer: null }).length === 0, 'no standing field: nothing');
  fs.writeFileSync(path.join(root, W, 'lasting.json'), JSON.stringify(st));
  const lasting = createLasting({ root, names: { gemini: 'Gemini' } });
  ok(lasting.fresh({ world: W, member: 'gemini', answer: ans, report: report() }).length === 2, 'fresh reads the file');
  const n = lasting.mark({ world: W, member: 'gemini', marks: [{ id: 's1', check: { verdict: '일부', can: '심고 거두기', why: '밭 계획은 별도 호출', model: 'm', at: 5 } }, { id: 's9', check: { verdict: '불가능' } }] });
  const after = readState(root, W).state;
  ok(n === 1 && after.members.gemini.standing[0].check.verdict === '일부' && after.seq === 1, 'mark keeps the check on the member\'s open item; an unknown id is passed over');
  const b = blockText(after, { member: 'gemini', hostName: 'Luminous', nowMs: 2000, checks: ['"x"(호스트의 말 "h"): 불가능. 까닭: y'] });
  ok(b.includes(`- s1 [역할] 농사를 맡는다 — Luminous의 말 "${FARM}"`) && /받음 \(역할 검수: 일부 — 할 수 있는 부분: 심고 거두기\)$/m.test(b), 'the block: a 일부 item ends with the part it can do', b);
  ok(b.split('\n').at(-1) === '지난 답에 적은 standing의 역할 검수 결과(적은 대로 남아 있다): "x"(호스트의 말 "h"): 불가능. 까닭: y', 'the block: the verdicts the member has not seen, as its last line');
  after.members.gemini.standing[0].check = { verdict: '불가능', can: '', why: '기능 없음' };
  ok(blockText(after, { member: 'gemini', nowMs: 2000 }).includes('(역할 검수: 불가능 — 기능 없음)'), 'the block: a 불가능 item ends with the reason');
  const plain = JSON.parse(JSON.stringify(st));
  ok(!blockText(plain, { member: 'gemini', nowMs: 2000 }).includes('역할 검수'), 'no check, no verdict lines: the block as before');
  applyFields(after, { member: 'gemini', fields: shapeFields({ standing: [{ id: 's1', text: '밭에 심고 거둔다' }] }), report: report(), nowSec: 9 });
  ok(after.members.gemini.standing[0].text === '밭에 심고 거둔다' && !('check' in after.members.gemini.standing[0]), 'rewording an item drops its check');
}

// ---- one decision's run
const W = 'b'.repeat(32);
function world(name) {
  const root = path.join(TMP, name);
  fs.mkdirSync(path.join(root, W), { recursive: true });
  return root;
}
const FIRST = { decision: 'keep', order: 'follow', say: '@Luminous 기지 설계는 제가 맡을게요', standing: [{ order_id: 3, kind: 'role', text: '기지 설계를 맡는다' }] };
const MODEL = 'claude-sonnet-5-5';
// a decision as plan.mjs runs it: the loop's result, the check, the fields applied, done
async function decide({ root, first = FIRST, verdict, second, clock = { t: 1000000 }, firstMs = 5000, checkMs = 2000, secondMs = 6000, p90 = 10, checker, aborted = () => false, on = () => true, rep = report(), logs = null, call, cfg = { model: MODEL, effort: 'low' } }) {
  const lasting = createLasting({ root, names: { gemini: 'Gemini' }, now: () => clock.t });
  const seen = { checker: [], chat: [] };
  const fakeCheck = checker || (async (system, turn, ms, o) => { seen.checker.push({ system, turn, ms, o }); clock.t += checkMs; return { ok: true, ms: checkMs, text: typeof verdict === 'string' ? verdict : JSON.stringify(verdict) }; });
  const rc = createRoleCheck({ on, call: call === undefined ? fakeCheck : call, lasting, logsDir: logs, cfg, now: () => clock.t });
  const recvAt = clock.t; clock.t += firstMs;
  const loop = { rounds: [], calls: [{ ms: firstMs, ok: true, timeoutSec: 90, chars: 10, usage: null }], searches: 0, capHit: false, deadlineHit: false, answer: JSON.parse(JSON.stringify(first)), prefetch: null, last: { ok: true, text: JSON.stringify(first), ms: firstMs } };
  const chat = async (turn, sec) => { seen.chat.push({ turn, sec }); clock.t += secondMs; return typeof second === 'function' ? second(turn, sec) : { ok: true, ms: secondMs, text: JSON.stringify(second), usage: { input: 1 } }; };
  const role = rc.on() ? await rc.run({ loop, chat, baseTurn: 'BASE TURN', budget: 2, recvAt, deadlineMs: 120000, p90Sec: p90, aborted, member: 'gemini', name: 'Gemini', world: W, report: rep, reportId: 7, hostName: 'Luminous' }) : null;
  let applied = null;
  if (!loop.error && loop.answer) { const fields = lasting.take(loop.answer); if (fields) applied = lasting.apply({ world: W, member: 'gemini', fields, report: rep, reportId: 7, hostName: 'Luminous', nowSec: clock.t / 1000 }); }
  const log = role ? role.done(applied, !loop.error && !!loop.answer) : undefined;
  return { loop, role, log, seen, lasting, applied, state: readState(root, W).state, next: () => lasting.read({ world: W, member: 'gemini', nowMs: clock.t, hostName: 'Luminous' }).block };
}
const NO = { verdict: '불가능', can: '', why: '기지 설계는 별도 LLM 호출이 정한다' };

console.log('6. every verdict 가능: the answer as it is');
{
  const root = world('p6');
  const farm = { decision: 'keep', order: 'follow', say: '농사 맡을게요', standing: [{ order_id: 3, kind: 'role', text: '농사를 맡는다' }] };
  const d = await decide({ root, first: farm, rep: report(FARM), verdict: { verdict: '가능', can: '', why: 'farm 목표로 한다' } });
  ok(d.seen.checker.length === 1 && d.seen.chat.length === 0 && d.loop.calls.length === 1, 'the checker once, the member not again');
  ok(d.seen.checker[0].turn === `캐릭터: Gemini\n호스트의 말: "${FARM}"\n캐릭터가 적은 역할: "농사를 맡는다"` && d.seen.checker[0].system.includes('[불가능]') && d.seen.checker[0].o.model === MODEL && d.seen.checker[0].o.effort === 'low' && d.seen.checker[0].ms === 12000, 'the checker gets the list, the item, the model and its time limit', JSON.stringify(d.seen.checker[0].o));
  ok(d.state.members.gemini.standing.length === 1 && !('check' in d.state.members.gemini.standing[0]) && d.loop.answer.say === '농사 맡을게요', 'the role is kept with no check on it; the answer is the first one');
  ok(d.log.items === 1 && d.log.verdicts.join() === '가능' && d.log.reasked === false && d.log.not_asked === 'all_ok' && d.log.outcome.join() === 'ok' && d.log.check_ms === 2000 && !d.next().includes('역할 검수'), 'the log part; nothing about it in the next block', JSON.stringify(d.log));
}

console.log('7. 불가능: asked again, the second answer is the decision\'s answer');
{
  const root = world('p7'), logs = path.join(TMP, 'logs7'); fs.mkdirSync(logs);
  const second = { decision: 'keep', order: 'answered', say: '@Luminous 기지 설계는 따로 정해져서 제가 맡을 수는 없어요', prefetch: [{ q: 'about', target: 'x' }] };
  const d = await decide({ root, verdict: NO, second, logs });
  ok(d.seen.chat.length === 1 && d.seen.chat[0].sec === 90 && d.loop.calls.length === 2 && d.loop.calls[1].role_reask === true && d.loop.calls[1].ok && d.loop.calls[1].timeoutSec === 90, 'the member is asked once more with the time that is left (a last call)', JSON.stringify(d.loop.calls));
  const t = d.seen.chat[0].turn;
  ok(t.startsWith('BASE TURN\n\n너의 앞선 답: {') && t.includes('"say":"@Luminous 기지 설계는 제가 맡을게요"') && t.includes(`- "기지 설계를 맡는다"(Luminous의 말 "${HOST}"): 불가능. 까닭: 기지 설계는 별도 LLM 호출이 정한다 → 이 일은 맡지 못한다는 것을 say로 Luminous에게 알린다.`), 'the turn: the first turn, the first answer, the verdict', t);
  ok(d.loop.answer.say === second.say && !('prefetch' in d.loop.answer) && d.loop.prefetch.length === 1 && d.loop.last.text === JSON.stringify(second), 'loop.answer / last / prefetch are the second answer\'s');
  ok(!d.state && d.applied === null, 'the second answer wrote no standing: nothing is kept');
  const x = await decide({ root: world('p7x'), verdict: NO, second: { decision: 'keep' } });
  ok(x.role.done(null, false).outcome.join() === 'not_applied', 'an answer that did not go to the mod: not_applied');
  ok(d.log.reasked && d.log.reask_ok && d.log.outcome.join() === 'removed' && d.log.verdicts.join() === '불가능' && d.log.reask_ms === 6000 && !d.log.next_turn, 'the log part: asked again, removed', JSON.stringify(d.log));
  const line = JSON.parse(fs.readFileSync(path.join(logs, 'role-check.jsonl'), 'utf8').trim());
  ok(line.member === 'gemini' && line.world === W && line.report_id === 7 && line.trigger === 'host_said' && line.model === MODEL && line.items[0].host_text === HOST && line.items[0].text === '기지 설계를 맡는다' && line.items[0].verdict === '불가능' && line.items[0].why === NO.why && line.check_ms === 2000 && line.reasked === true && line.reask_ms === 6000 && line.say_first === FIRST.say && line.say_final === second.say && line.outcome[0] === 'removed', 'logs/role-check.jsonl: one line with the host words, the item, the verdict, the times, both says, the outcome', JSON.stringify(line));
}

console.log('8. 일부: reworded in the second answer; kept with the same words: the check stays on the item');
{
  const first = { decision: 'keep', order: 'follow', say: '둘 다 맡을게요', standing: [{ order_id: 3, kind: 'role', text: '농사와 기지 설계를 맡는다' }] };
  const part = { verdict: '일부', can: '농사(자기 밭 일구기·심기·거두기)', why: '기지 설계는 별도 LLM 호출이 정한다' };
  const h = '@Gemini 농사랑 기지 설계는 네가 맡아';
  const d = await decide({ root: world('p8a'), first, rep: report(h), verdict: part, second: { decision: 'keep', order: 'follow', say: '농사는 맡을게요. 기지 설계는 제가 정할 수 없어요', standing: [{ order_id: 3, kind: 'role', text: '농사를 맡는다' }] } });
  ok(d.state.members.gemini.standing.length === 1 && d.state.members.gemini.standing[0].text === '농사를 맡는다' && d.state.members.gemini.standing[0].host_text === h && !('check' in d.state.members.gemini.standing[0]), 'the reworded role is kept as written, with the host words and no check');
  ok(d.log.outcome.join() === 'reworded' && d.seen.checker.length === 1 && !d.next().includes('역할 검수'), 'reworded; the second answer is not checked again; nothing in the next block', JSON.stringify(d.log));
  const k = await decide({ root: world('p8b'), first, rep: report(h), verdict: part, second: first });
  ok(k.state.members.gemini.standing[0].text === '농사와 기지 설계를 맡는다' && k.state.members.gemini.standing[0].check.verdict === '일부' && k.state.members.gemini.standing[0].check.can === part.can && k.state.members.gemini.standing[0].check.model === MODEL, 'written again with the same words: taken, the check kept on it');
  const b = k.next();
  ok(k.log.outcome.join() === 'kept' && k.log.reasked && !k.log.next_turn && b.includes('(역할 검수: 일부 — 할 수 있는 부분: 농사(자기 밭 일구기·심기·거두기))') && !b.includes('지난 답에 적은 standing의 역할 검수 결과'), 'kept; the block\'s line carries the part; no verdict line (the member saw it)', b);
}

console.log('9. no time for one more call: the first answer stays, the verdict goes into the next turn');
{
  const d = await decide({ root: world('p9'), verdict: NO, firstMs: 105000, second: { decision: 'hold' } });   // 13 s left after the check: a last call would be 10 s, under the member's p90 20
  ok(d.seen.checker.length === 1 && d.seen.checker[0].ms === 12000 && d.seen.chat.length === 1 && d.seen.chat[0].sec === 10 && d.log.reasked === true, 'a last call as long as the member\'s p90 (10 s) is taken', JSON.stringify(d.log));
  const p = await decide({ root: world('p9p'), verdict: NO, firstMs: 105000, p90: 20, second: { decision: 'hold' } });   // the same 10 s, p90 20
  ok(p.seen.checker.length === 1 && p.seen.chat.length === 0 && p.loop.calls.length === 1 && p.loop.answer.say === FIRST.say && p.log.not_asked === 'no_time' && p.log.reasked === false, 'a last call shorter than the member\'s p90: checked, not asked again, the first answer stays', JSON.stringify(p.log));
  ok(p.state.members.gemini.standing[0].check.verdict === '불가능' && p.log.outcome.join() === 'as_first' && p.log.next_turn === true, 'the role is kept as written, with the check on it');
  const b = p.next();
  ok(b.includes('(역할 검수: 불가능 — 기지 설계는 별도 LLM 호출이 정한다)') && b.split('\n').at(-1) === `지난 답에 적은 standing의 역할 검수 결과(적은 대로 남아 있다): "기지 설계를 맡는다"(Luminous의 말 "${HOST}"): 불가능. 까닭: 기지 설계는 별도 LLM 호출이 정한다 → 이 일은 맡지 못한다는 것을 say로 Luminous에게 알린다.`, 'the next turn\'s block: the tag on the line and the verdict line', b);
  p.lasting.shown(`${W}/gemini`);
  const b2 = p.next();
  ok(!b2.includes('지난 답에 적은 standing의 역할 검수 결과') && b2.includes('(역할 검수: 불가능'), 'once a turn carried it the verdict line is gone; the tag stays');
  const n = await decide({ root: world('p9n'), verdict: NO, firstMs: 115000 });   // 5 s left: under 3 s for the checker after the margin
  ok(n.seen.checker.length === 0 && n.log.not_asked === 'no_time_check' && n.log.verdicts.join() === '' + [null] && n.state.members.gemini.standing.length === 1 && !('check' in n.state.members.gemini.standing[0]) && !n.next().includes('역할 검수'), 'no time even for the checker: not checked, the role kept as written', JSON.stringify(n.log));
  const s = await decide({ root: world('p9s'), verdict: NO, firstMs: 110000, second: { decision: 'hold' } });   // 10 s left: the checker gets 7 s
  ok(s.seen.checker[0].ms === 7000, 'the checker\'s limit is cut to the time left less the margin', String(s.seen.checker[0]?.ms));
}

console.log('10. the checker fails: the first answer as it is');
{
  const e = await decide({ root: world('p10a'), checker: async () => ({ ok: false, text: '', ms: 12000, err: 'timeout' }) });
  ok(e.seen.chat.length === 0 && e.loop.answer.say === FIRST.say && e.state.members.gemini.standing.length === 1 && !('check' in e.state.members.gemini.standing[0]) && e.log.check_error === 'timeout' && e.log.reasked === false && !e.next().includes('역할 검수'), 'a timeout: kept as written, the log says why', JSON.stringify(e.log));
  const p = await decide({ root: world('p10b'), verdict: '잘 모르겠습니다' });
  ok(p.log.check_error === 'parse' && p.seen.chat.length === 0 && p.state.members.gemini.standing.length === 1, 'an answer that is not a verdict: the same');
  const t = await decide({ root: world('p10c'), checker: async () => { throw new Error('boom'); } });
  ok(t.role.log.error === 'boom' && t.state.members.gemini.standing.length === 1 && t.loop.answer.say === FIRST.say, 'a checker that throws never stops the decision');
  const missing = createRoleCheck({ call: async () => ({ ok: true, text: '{}' }), cfg: { model: MODEL, effort: 'low' }, lasting: createLasting({ root: world('p10d') }), listFile: path.join(TMP, 'none.md') });
  const loop = { rounds: [], calls: [], answer: JSON.parse(JSON.stringify(FIRST)) };
  const h = await missing.run({ loop, chat: async () => ({ ok: false }), baseTurn: '', recvAt: Date.now(), deadlineMs: 120000, member: 'gemini', world: W, report: report() });
  ok(h && /^list: /.test(h.log.check_error) && loop.answer.say === FIRST.say, 'the list file missing: not checked, the first answer stays');
}

console.log('11. the re-ask fails or comes back as a recall: the first answer stays, the verdict goes into the next turn');
{
  const f = await decide({ root: world('p11a'), verdict: NO, second: () => ({ ok: false, ms: 90000, text: '', detail: 'timeout after 90s' }) });
  ok(f.loop.calls.length === 2 && f.loop.calls[1].ok === false && f.loop.answer.say === FIRST.say && f.loop.last.text === JSON.stringify(FIRST) && f.log.reasked && f.log.reask_ok === false && f.log.outcome.join() === 'as_first' && f.log.next_turn === true, 'a failed call: counted, the first answer and its call stay', JSON.stringify(f.log));
  ok(f.state.members.gemini.standing[0].check.verdict === '불가능' && f.next().includes('지난 답에 적은 standing의 역할 검수 결과'), 'kept with the check; told in the next turn');
  const r = await decide({ root: world('p11b'), verdict: NO, second: { decision: 'recall', recall: [{ q: 'about' }] } });
  ok(r.loop.answer.say === FIRST.say && r.role.log.reask_error === 'recall' && r.log.next_turn === true, 'a recall is not taken');
  const g = await decide({ root: world('p11c'), verdict: NO, second: () => ({ ok: true, ms: 100, text: '음...' }) });
  ok(g.loop.answer.say === FIRST.say && g.role.log.reask_error === 'parse', 'no JSON is not taken');
  const s = await decide({ root: world('p11d'), verdict: NO, second: { say: '못 맡아' } });
  ok(s.loop.answer.say === FIRST.say && s.loop.answer.decision === FIRST.decision && s.role.log.reask_error === 'shape: bad decision' && s.log.next_turn === true, 'an answer that fails the shape check is not taken: the first answer stays, the verdict goes into the next turn', JSON.stringify(s.role.log));
}

console.log('12. several new items in one answer, an item of the member\'s own, a promise');
{
  const first = { decision: 'keep', say: 's', standing: [{ order_id: 3, kind: 'role', text: '농사를 맡는다' }, { kind: 'promise', text: '주변 일반 몬스터를 먼저 선공해 사냥한다' }, { id: 's77', state: 'done' }] };
  const d = await decide({ root: world('p12'), first, rep: report('@Gemini 농사 맡고, 주변 몹도 먼저 가서 다 잡아 줘'), verdict: { items: [{ verdict: '가능', can: '', why: 'a' }, { verdict: '일부', can: '몬스터 있는 곳으로 가기', why: '전투 규칙이 알아채지 않은 일반 적은 먼저 치지 않는다' }] }, second: first });
  ok(d.seen.checker.length === 1 && d.seen.checker[0].turn.includes('캐릭터가 적은 것이 2개다') && d.seen.checker[0].turn.includes('캐릭터가 적은 약속: "주변 일반 몬스터를 먼저 선공해 사냥한다"'), 'one call for both; the state change is not sent');
  ok(d.seen.chat[0].turn.includes('- "농사를 맡는다"(Luminous의 말') && d.seen.chat[0].turn.includes(': 가능.\n- "주변 일반 몬스터를 먼저 선공해 사냥한다"(스스로 적음): 일부. 할 수 있는 부분: 몬스터 있는 곳으로 가기. 까닭: 전투 규칙이 알아채지 않은 일반 적은 먼저 치지 않는다\n'),'the re-ask lists every verdict; an item of its own does not tell the host', d.seen.chat[0].turn);
  const s = d.state.members.gemini.standing;
  ok(s.length === 2 && !('check' in s[0]) && s[1].check.verdict === '일부' && d.log.outcome.join() === 'ok,kept' && d.log.verdicts.join() === '가능,일부', 'both kept; only the 일부 one carries its check', JSON.stringify(d.log));
}

console.log('13. nothing to check, the mod gone, the switch');
{
  const none = await decide({ root: world('p13a'), first: { decision: 'keep', project: 'p', standing: [{ id: 's1', state: 'done' }] }, verdict: NO });
  ok(none.role === null && none.seen.checker.length === 0 && none.log === undefined, 'no new standing item: the checker is not called, no log part');
  const root = world('p13b');
  fs.writeFileSync(path.join(root, W, 'lasting.json'), JSON.stringify({ v: 1, world: W, seq: 1, members: { gemini: { standing: [{ id: 's1', kind: 'role', text: '기지 설계를 맡는다', host: 'Luminous', host_text: HOST, at: 1, changed: 1, report: 1 }], closed: [] } } }));
  const same = await decide({ root, verdict: NO });
  ok(same.role === null && same.seen.checker.length === 0, 'an item the member keeps already: not checked again');
  let gone = false;
  const a = await decide({ root: world('p13c'), checker: async () => { gone = true; return { ok: true, ms: 1, text: JSON.stringify(NO) }; }, aborted: () => gone });
  ok(a.loop.error === 'aborted' && !a.loop.answer && a.seen.chat.length === 0 && a.applied === null && !a.state, 'the mod closed the connection during the check: the decision ends as aborted, nothing is kept');
  const off = await decide({ root: world('p13d'), verdict: NO, on: () => false });
  ok(off.role === null && off.seen.checker.length === 0 && off.state.members.gemini.standing.length === 1 && !('check' in off.state.members.gemini.standing[0]), 'the switch off: no check, the role kept as written');
  const noCall = createRoleCheck({ call: null, lasting: {}, cfg: { model: MODEL, effort: 'low' } });
  const noModel = createRoleCheck({ call: async () => ({}), lasting: {} });
  const withModel = createRoleCheck({ call: async () => ({}), lasting: {}, cfg: { on: true, model: 'claude-haiku-5-5', effort: 'medium', timeoutSec: 8 } });
  ok(!('model' in DEFAULTS) && !('effort' in DEFAULTS) && DEFAULTS.timeoutSec === 12, 'DEFAULTS holds only timeoutSec (no model or effort)');
  ok(noCall.on() === false && createRoleCheck({ call: async () => ({}), lasting: null, cfg: { model: MODEL } }).on() === false && noModel.on() === false && withModel.on() === true, 'off when no checker, no lasting, or no model; on when call + lasting + model');
  ok(withModel.settings().model === 'claude-haiku-5-5' && withModel.settings().effort === 'medium' && withModel.settings().timeoutSec === 8 && noModel.settings().model === undefined && noModel.settings().timeoutSec === 12, 'bridge cfg (model, effort, timeoutSec) survives filter into settings()');
}

fs.rmSync(TMP, { recursive: true, force: true });
console.log(fails ? `FAILED ${fails} of ${checks}` : `ALL ${checks} ROLE CHECK CHECKS OK`);
process.exit(fails ? 1 : 0);
