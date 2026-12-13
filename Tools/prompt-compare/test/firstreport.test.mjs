// firstreport.test.mjs — the same-save first-report check on made-up bodies kept by the fake bridge (--bodies): A.report
// equals B.report_old but the time fields; B.report differs from B.report_old only inside G; a field outside them is listed.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { startFake, KEEP_STEP } from '../../ai-bridge/test/fake-bridge.mjs';
import { compareFirst, diffReports, diffReport8b, expectedEvents8b, expectedReport8b, diffReport8c, expectedEvents8c, expectedReport8c, diffReport9a, maskText, clockOnly, compareWire, compareWireDirs, STAGE9B_WIRE_DROPS } from '../firstreport.mjs';
import { makeFirstReport as report, makePlanRequest as req } from './test-inputs.mjs';

const CLI = fileURLToPath(new URL('../cli.mjs', import.meta.url));

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-first-'));
const post = (port, body) => new Promise((resolve, reject) => {
  const data = JSON.stringify(body);
  const r = http.request({ host: '127.0.0.1', port, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(data) } }, (res) => { let t = ''; res.on('data', (c) => (t += c)); res.on('end', () => resolve({ status: res.statusCode, text: t })); });
  r.on('error', reject); r.end(data);
});

async function bodies(dir, list) {
  const server = await startFake({ steps: [KEEP_STEP], port: 0, logFile: path.join(dir, 'requests.jsonl'), quiet: true, bodiesDir: dir });
  const port = server.address().port, got = [];
  for (const b of list) got.push(await post(port, b));
  server.close();
  return got;
}

test('the fake bridge keeps every body and answers keep', async () => {
  const A = path.join(T, 'A');
  const got = await bodies(A, [req(report()), req(report({ trigger: 'goal_done' }), { report_id: 2 })]);
  assert.equal(JSON.parse(got[0].text).answer.decision, 'keep');
  assert.equal(JSON.parse(got[1].text).answer.for.report, 2);
  assert.deepEqual(fs.readdirSync(A).filter((f) => f.endsWith('.json')).sort(), ['claude-r1-1.json', 'claude-r2-2.json']);
  assert.equal(JSON.parse(fs.readFileSync(path.join(A, 'claude-r1-1.json'), 'utf8')).report.me.gear, report().me.gear, 'the body whole (a Korean text intact)');
});

test('A.report = B.report_old but the time fields; B.report vs B.report_old only in G; others listed', async () => {
  const A = path.join(T, 'A2'), B = path.join(T, 'B2');
  await bodies(A, [req(report()), req(report(), { member: 'gpt' })]);
  const later = report({ last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 191 }, experience: { recent: ['3분 전 gather:Wood×5(완료)'] }, why_ended: '목표 끝남(오늘 13:06)' });
  await bodies(B, [
    req({ ...later, me: { ...later.me, gear: '곡괭이: WoodMiningPick 80/200' } }, { report_old: later }),
    req(later, { member: 'gpt', report_old: { ...later, me: { ...later.me, hp: '90/100' } } }),
  ]);
  const r = compareFirst(A, B, { g: ['me.gear'] });
  const c = r.members.find((x) => x.member === 'claude'), g = r.members.find((x) => x.member === 'gpt');
  assert.equal(c.ok, true, JSON.stringify(c)); assert.deepEqual(c.b_vs_b_old_in_g, ['me.gear']);
  assert.equal(g.ok, false); assert.deepEqual(g.a_vs_b_old.map((d) => d.path), ['me.hp']); assert.deepEqual(g.b_vs_b_old_outside_g, ['me.hp']);
  assert.equal(r.ok, false);
});

test('time masking: ago_s, "N분 전", clock times; a number that is not a time stays', () => {
  assert.equal(maskText('2분 전 gather:Wood×5(완료) 오늘 13:05'), '<t> gather:Wood×5(완료) <t>');
  assert.equal(diffReports({ a: { ago_s: 1 }, b: '방금' }, { a: { ago_s: 99 }, b: '7분 전' }).same, true);
  assert.equal(diffReports({ n: 'Wood 5개' }, { n: 'Wood 6개' }).same, false);
});

test('B.report vs B.report_old is the same moment: a time word outside G is a difference (no time masking there)', async () => {
  const A = path.join(T, 'A3'), B = path.join(T, 'B3');
  await bodies(A, [req(report())]);
  const later = report({ last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 191 } });
  await bodies(B, [req({ ...later, experience: { recent: ['방금 gather:Wood×5(완료)'] } }, { report_old: later })]);
  const c = compareFirst(A, B, { g: ['me.gear'] }).members[0];
  assert.deepEqual(c.b_vs_b_old_outside_g, ['experience.recent[0]']); assert.equal(c.ok, false);
  assert.deepEqual(c.a_vs_b_old, [], 'A vs B.report_old (two runs): the time fields masked');
});

test('first --twice: one build launched twice — A.report = B.report with the time fields masked; without twice it asks for report_old', async () => {
  const A = path.join(T, 'A4'), B = path.join(T, 'B4');
  await bodies(A, [req(report()), req(report(), { member: 'gpt' })]);
  const later = report({ last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 191 }, experience: { recent: ['3분 전 gather:Wood×5(완료)'] } });
  await bodies(B, [req(later), req({ ...later, team: { base: ['Cow 17개'] } }, { member: 'gpt' })]);
  const r = compareFirst(A, B, { twice: true });
  assert.equal(r.mode, 'twice');
  const c = r.members.find((x) => x.member === 'claude'), g = r.members.find((x) => x.member === 'gpt');
  assert.equal(c.ok, true); assert.ok(c.raw_diff_paths.includes('last_ended.ago_s'), 'the time fields differ unmasked');
  assert.equal(g.ok, false); assert.deepEqual(g.a_vs_b.map((d) => d.path), ['team.base[0]']);
  const d = compareFirst(A, B);
  assert.equal(d.ok, false); assert.match(d.members[0].why, /report_old.*--twice/);
});

test('clockOnly: relative time boundaries inside and outside sentences', () => {
  assert.equal(clockOnly([{ path: 'goal.dur', a: '"59초"', b: '"1분"' }]), true);
  assert.equal(clockOnly([{ path: 'goal.dur', a: '"59초째"', b: '"1분째"' }]), true);
  assert.equal(clockOnly([{ path: 'last_ended.when', a: '"방금"', b: '"1초"' }]), true);
  assert.equal(clockOnly([{ path: 'last_ended.when', a: '"방금"', b: '"1초 전"' }]), true);
  assert.equal(clockOnly([{ path: 'team.base[0]', a: '"공용 상자 8개(표 59초 전 읽음): 구리 10"', b: '"공용 상자 8개(표 1분 전 읽음): 구리 10"' }]), true);
  assert.equal(clockOnly([{ path: 'team.base[0]', a: '"공용 상자 8개(표 59초 전 읽음): 구리 10"', b: '"공용 상자 8개(표 1분 전 읽음): 구리 12"' }]), false);
  assert.equal(clockOnly([{ path: 'team.base[0]', a: '"표 59초 전 읽음"', b: '"표 1분 전 먹음"' }]), false);
  assert.equal(clockOnly([{ path: 'team.base[0]', a: '"표 1분 전 읽음"', b: '"표 11분 전 읽음"' }]), false);
  assert.equal(clockOnly([{ path: 'experience.recent[0]', a: '"방금 gather:Wood×5(완료)"', b: '"2분 전 gather:Wood×5(완료)"' }]), false);
  // Non-clock fields must never pass clockOnly even if their last key is "at" or text contains seconds
  assert.equal(clockOnly([{ path: 'plan.stopped.at', a: '"gather Wood"', b: '"home"' }]), false);
  assert.equal(clockOnly([{ path: 'chat[0].text', a: '"@Claude 5초 뒤에 와"', b: '"@Claude 6초 뒤에 와"' }]), false);
  assert.equal(clockOnly([{ path: 'chat[0].text', a: '"5초"', b: '"6초"' }]), false);
});

test('stage 8b first-report comparison without report_old (real 8b body) rejects plan.stopped.at and chat text counterexamples via API and CLI', async () => {
  const baseOld = report({
    why_ended: '완료 · 방금 — 요청 수량 달성',
    plan: { stopped: { at: 'gather Wood', why: '막힘', left: ['home'] } },
    chat: [{ from: 'Luminous', to: 'Claude', to_me: true, ago_s: 5, new: true, text: '@Claude 5초 뒤에 와', host: true }],
    events: [
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 2] 통로 탐색: 갈래 2개)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: 요청 수량 확보 (5/5))',
      '계획 2단계를 모두 끝냄',
    ],
  });
  const goodNew = {
    ...structuredClone(baseOld),
    last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 135 },
    why_ended: '완료 · 2분 전 — 요청 수량 달성',
    chat: [{ from: 'Luminous', to: 'Claude', to_me: true, ago_s: 6, new: true, text: '@Claude 5초 뒤에 와', host: true }],
    events: [
      '실행 관측(목표 조건 관측: 요청 수량 확보 (5/5))',
      '계획 2단계를 모두 끝냄',
    ],
  };

  // 1) Direct comparison without B.report_old passes when only approved events + approved time fields differ
  const A0 = path.join(T, 'A8b-noold'), B0 = path.join(T, 'B8b-noold-ok');
  await bodies(A0, [req(baseOld)]);
  await bodies(B0, [req(goodNew)]);
  const okRes = compareFirst(A0, B0, { stage8b: true });
  assert.equal(okRes.mode, 'stage8b');
  assert.equal(okRes.ok, true, JSON.stringify(okRes));

  // 2) Counterexample 1: plan.stopped.at changed ("gather Wood" -> "home") must fail ok:false (both API and CLI)
  const badStoppedAt = structuredClone(goodNew);
  badStoppedAt.plan.stopped.at = 'home';
  const B1 = path.join(T, 'B8b-bad-at');
  await bodies(B1, [req(badStoppedAt)]);
  const resAt = compareFirst(A0, B1, { stage8b: true });
  assert.equal(resAt.ok, false);
  assert.deepEqual(resAt.members[0].b_vs_expected_outside_g, ['plan.stopped.at']);

  let cliAtStatus = 0, cliAtOut = '';
  try {
    cliAtOut = execFileSync(process.execPath, [CLI, 'first', '--stage-8b', '--a', A0, '--b', B1], { encoding: 'utf8' });
  } catch (e) {
    cliAtStatus = e.status;
    cliAtOut = String(e.stdout || '');
  }
  assert.equal(cliAtStatus, 1, 'CLI must exit 1 on plan.stopped.at change');
  assert.equal(JSON.parse(cliAtOut).ok, false);

  // 3) Counterexample 2: chat[0].text changed ("5초" -> "6초") must fail ok:false (both API and CLI)
  const badChatText = structuredClone(goodNew);
  badChatText.chat[0].text = '@Claude 6초 뒤에 와';
  const B2 = path.join(T, 'B8b-bad-chat');
  await bodies(B2, [req(badChatText)]);
  const resChat = compareFirst(A0, B2, { stage8b: true });
  assert.equal(resChat.ok, false);
  assert.deepEqual(resChat.members[0].b_vs_expected_outside_g, ['chat[0].text']);

  let cliChatStatus = 0, cliChatOut = '';
  try {
    cliChatOut = execFileSync(process.execPath, [CLI, 'first', '--stage-8b', '--a', A0, '--b', B2], { encoding: 'utf8' });
  } catch (e) {
    cliChatStatus = e.status;
    cliChatOut = String(e.stdout || '');
  }
  assert.equal(cliChatStatus, 1, 'CLI must exit 1 on chat text 5초 -> 6초 change');
  assert.equal(JSON.parse(cliChatOut).ok, false);

  // 4) Same-moment dual-8b (report_old present) rejects chat[0].ago_s 5 -> 6 (no clockOnly bypass)
  const badDualAgo = structuredClone(baseOld);
  badDualAgo.events = goodNew.events;
  badDualAgo.chat[0].ago_s = 6;
  const B3 = path.join(T, 'B8b-bad-dual-ago');
  await bodies(B3, [req(badDualAgo, { report_old: baseOld })]);
  const resDualAgo = compareFirst(A0, B3, { stage8b: true });
  assert.equal(resDualAgo.ok, false);
  assert.deepEqual(resDualAgo.members[0].b_vs_b_old_outside_g, ['chat[0].ago_s']);

  // 5) Free-form time words in events ("5초 기다려" -> "6초 기다려") and plan.stopped.why ("hold: 5초 기다려" -> "hold: 6초 기다려")
  //    must FAIL (ok: false), while renderer-appended relative time (" · 방금 — " -> " · 2초 전 — ") passes
  const freeOld = report({
    why_ended: '내려놓음(hold) · 방금 — 5초 기다려',
    plan: { stopped: { at: 'gather Wood', why: 'hold: 5초 기다려', left: [] } },
    events: ['호스트가 말함: 5초 기다려'],
  });
  const freeTimeOnlyRel = structuredClone(freeOld);
  freeTimeOnlyRel.why_ended = '내려놓음(hold) · 2초 전 — 5초 기다려';
  assert.equal(diffReport8b(freeOld, freeTimeOnlyRel, { mask: true }).same, true);

  const freeBadEvent = structuredClone(freeOld);
  freeBadEvent.events = ['호스트가 말함: 6초 기다려'];
  assert.equal(diffReport8b(freeOld, freeBadEvent, { mask: true }).same, false);
  assert.deepEqual(diffReport8b(freeOld, freeBadEvent, { mask: true }).outsideG, ['events[0]']);

  const freeBadStoppedWhy = structuredClone(freeOld);
  freeBadStoppedWhy.plan.stopped.why = 'hold: 6초 기다려';
  assert.equal(diffReport8b(freeOld, freeBadStoppedWhy, { mask: true }).same, false);
  assert.deepEqual(diffReport8b(freeOld, freeBadStoppedWhy, { mask: true }).outsideG, ['plan.stopped.why']);

  const freeBadWhyEndedText = structuredClone(freeOld);
  freeBadWhyEndedText.why_ended = '내려놓음(hold) · 2초 전 — 6초 기다려';
  assert.equal(diffReport8b(freeOld, freeBadWhyEndedText, { mask: true }).same, false);
  assert.deepEqual(diffReport8b(freeOld, freeBadWhyEndedText, { mask: true }).outsideG, ['why_ended']);
});

test('stage 8b narrowed byte diff (H7): only approved blocked-line removal and #11 header strip pass; losing 1 allowed obs line or 1 host speech char fails', async () => {
  const oldRep = report({
    chat: [{ from: 'Luminous', to: 'Claude', to_me: true, ago_s: 2, new: true, text: '@Claude 구리 광석 5개 캐 줘', host: true }],
    host_order: { id: 5, state: '받음', text: '@Claude 구리 광석 5개 캐 줘', ago_s: 2 },
    events: [
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 2] 통로 탐색: 갈래 2개)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 3] 요리 · 1접시 꺼내기 결과: 완료)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: 요청 수량 확보 (5/5))',
      '호스트 지시 #5을 미룸(hold)',
      '계획 2단계를 모두 끝냄',
    ],
  });
  const goodNew = {
    ...structuredClone(oldRep),
    events: [
      '실행 관측(목표 조건 관측: 요청 수량 확보 (5/5))',
      '호스트 지시 #5을 미룸(hold)',
      '계획 2단계를 모두 끝냄',
    ],
  };

  assert.deepEqual(expectedEvents8b(oldRep.events), goodNew.events);
  assert.deepEqual(expectedReport8b(oldRep), goodNew);

  const okDiff = diffReport8b(oldRep, goodNew);
  assert.equal(okDiff.same, true, JSON.stringify(okDiff.diffs));
  assert.deepEqual(okDiff.outsideG, []);

  // 1) Losing 1 allowed goal observation line fails
  const lostObs = structuredClone(goodNew);
  lostObs.events = lostObs.events.slice(1);
  const dLostObs = diffReport8b(oldRep, lostObs);
  assert.equal(dLostObs.same, false);
  assert.ok(dLostObs.outsideG.some((p) => p.startsWith('events')));

  // 2) Losing 1 character from host chat speech fails
  const lostHostChar = structuredClone(goodNew);
  lostHostChar.chat[0].text = '@Claude 구리 광석 5개 캐 ';
  const dLostChat = diffReport8b(oldRep, lostHostChar);
  assert.equal(dLostChat.same, false);
  assert.deepEqual(dLostChat.outsideG, ['chat[0].text']);

  // 3) Leaking 1 blocked line fails
  const leakedBlocked = structuredClone(goodNew);
  leakedBlocked.events.unshift('실행 관측(통로 탐색: 갈래 2개)');
  const dLeak = diffReport8b(oldRep, leakedBlocked);
  assert.equal(dLeak.same, false);
  assert.ok(dLeak.outsideG.some((p) => p.startsWith('events')));

  // 4) Leaving #11 header on an allowed line fails
  const leakedHead = structuredClone(goodNew);
  leakedHead.events[0] = '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: 요청 수량 확보 (5/5))';
  const dHead = diffReport8b(oldRep, leakedHead);
  assert.equal(dHead.same, false);
  assert.deepEqual(dHead.outsideG, ['events[0]']);

  // 5) compareFirst(..., { stage8b: true }) end-to-end check
  const A = path.join(T, 'A8b'), B = path.join(T, 'B8b');
  await bodies(A, [req(oldRep), req(oldRep, { member: 'gpt' })]);
  await bodies(B, [req(goodNew, { report_old: oldRep }), req(lostHostChar, { member: 'gpt', report_old: oldRep })]);
  const res = compareFirst(A, B, { stage8b: true });
  assert.equal(res.mode, 'dual-8b');
  assert.equal(res.members.find((m) => m.member === 'claude').ok, true);
  assert.equal(res.members.find((m) => m.member === 'gpt').ok, false);
  assert.deepEqual(res.members.find((m) => m.member === 'gpt').b_vs_b_old_outside_g, ['chat[0].text']);
  assert.equal(res.ok, false);
});

test('stage 8c narrowed byte diff: approved 11 transforms pass; normal deletion, item/count mutation, order swap, and CLI --stage-8c failures caught', async () => {
  const oldRep = report({
    events: [
      'share_deposit: [광물] 상자 가득 — CopperOre는 chest:1,2(여분 상자)에 넣음',
      '보스 SlimeBoss: 맞서지 않고 물러남(why=boss-flee)',
      'blockkeep: 메우기 블록 50→200 채움(DirtWall 150개, 상자 1,2)',
      '계획 2단계를 모두 끝냄',
    ],
  });
  const goodNew = {
    ...structuredClone(oldRep),
    events: [
      '[광물] 상자 가득 — CopperOre는 chest:1,2(여분 상자)에 넣음',
      '보스 SlimeBoss: 맞서지 않고 물러남',
      '메우기 블록 50→200 채움(DirtWall 150개, 상자 1,2)',
      '계획 2단계를 모두 끝냄',
    ],
  };

  assert.deepEqual(expectedEvents8c(oldRep.events), goodNew.events);
  assert.deepEqual(expectedReport8c(oldRep), goodNew);
  assert.equal(diffReport8c(oldRep, goodNew).same, true);

  const A = path.join(T, 'A8c'), B = path.join(T, 'B8c-ok'), BBad = path.join(T, 'B8c-bad');
  await bodies(A, [req(oldRep)]);
  await bodies(B, [req(goodNew)]);
  const okRes = compareFirst(A, B, { stage8c: true });
  assert.equal(okRes.mode, 'stage8c');
  assert.equal(okRes.ok, true, JSON.stringify(okRes));

  const badNew = structuredClone(goodNew);
  badNew.events[2] = '메우기 블록 50→201 채움(DirtWall 151개, 상자 1,2)';
  await bodies(BBad, [req(badNew)]);
  const badRes = compareFirst(A, BBad, { stage8c: true });
  assert.equal(badRes.ok, false);
  assert.deepEqual(badRes.members[0].b_vs_expected_outside_g, ['events[2]']);

  let cliStatus = 0, cliOut = '';
  try {
    cliOut = execFileSync(process.execPath, [CLI, 'first', '--stage-8c', '--a', A, '--b', BBad], { encoding: 'utf8' });
  } catch (e) {
    cliStatus = e.status;
    cliOut = String(e.stdout || '');
  }
  assert.equal(cliStatus, 1, 'CLI first --stage-8c must exit 1 on count mutation');
  assert.equal(JSON.parse(cliOut).ok, false);
});

test('stage 7b compareFirst --stage 7b: approved event fragment removals pass; unapproved mutation fails via API and CLI', async () => {
  const oldRep = report({
    events: [
      '실행 관측(명시 확보 조건으로 추가 몸 입력 보류: 원부탁#7 도달. 원래 목표는 유지하며 가능한 다른 행동·상위 조건 조정을 판단.)',
      '원래 부탁 #3 완료 선언을 보류함, 목표 세대 5. 운반 계획 llm:a#1.',
      '현장 이탈 선택 전에 미검토 자원 기회: TinOre@1,2. 재방문 이동이 필요해짐. 유효한 현장 행동은 계속 판단.',
      '가기: 지목 상자 (12,-8)로 갈 길 없음. 체력 85/100, 배고픔 64/100. 스크립트는 기다림.',
      '계획 2단계를 모두 끝냄',
    ],
  });
  const goodNew = {
    ...structuredClone(oldRep),
    events: [
      '실행 관측(명시 확보 조건으로 추가 몸 입력 보류: 원부탁#7 도달)',
      '원래 부탁 #3 완료 선언을 보류함. 운반 계획 llm:a#1.',
      '현장 이탈 선택 전에 미검토 자원 기회: TinOre@1,2. 재방문 이동이 필요해짐.',
      '가기: 지목 상자 (12,-8)로 갈 길 없음. 스크립트는 기다림.',
      '계획 2단계를 모두 끝냄',
    ],
  };

  const A = path.join(T, 'A7b'), B = path.join(T, 'B7b-ok'), BBad = path.join(T, 'B7b-bad');
  await bodies(A, [req(oldRep)]);
  await bodies(B, [req(goodNew)]);
  const okRes = compareFirst(A, B, { stage: '7b' });
  assert.equal(okRes.mode, 'stage7b');
  assert.equal(okRes.ok, true, JSON.stringify(okRes));

  const cliOkOut = execFileSync(process.execPath, [CLI, 'first', '--stage', '7b', '--a', A, '--b', B], { encoding: 'utf8' });
  assert.equal(JSON.parse(cliOkOut).ok, true);
  assert.equal(JSON.parse(cliOkOut).mode, 'stage7b');

  const badNew = structuredClone(goodNew);
  badNew.events[3] = '가기: 지목 상자 (99,99)로 갈 길 없음. 스크립트는 기다림.';
  await bodies(BBad, [req(badNew)]);
  const badRes = compareFirst(A, BBad, { stage: '7b' });
  assert.equal(badRes.ok, false);
  assert.deepEqual(badRes.members[0].b_vs_expected_outside_g, ['events[3]']);

  let cliStatus = 0, cliOut = '';
  try {
    cliOut = execFileSync(process.execPath, [CLI, 'first', '--stage', '7b', '--a', A, '--b', BBad], { encoding: 'utf8' });
  } catch (e) {
    cliStatus = e.status;
    cliOut = String(e.stdout || '');
  }
  assert.equal(cliStatus, 1, 'CLI first --stage 7b must exit 1 on unapproved event body change');
  assert.equal(JSON.parse(cliOut).ok, false);
});

test('stage 9a compareFirst --stage 9a: 1:1 A vs B without report_old masks approved time fields and fails on non-time diffs via API and CLI', async () => {
  const oldRep = report({
    why_ended: '완료 · 방금 — 요청 수량 달성',
    team: { members: [{ name: 'GPT', where: '기지 3칸' }], base: ['Furnace 1개: station:Furnace@2,1 빔'], shared: [] },
    chat: [{ from: 'Luminous', to: 'Claude', to_me: true, ago_s: 5, new: true, text: '@Claude 5초 뒤에 와', host: true }],
  });
  const goodNew = {
    ...structuredClone(oldRep),
    last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 145 },
    experience: { recent: ['3분 전 gather:Wood×5(완료)'] },
    why_ended: '완료 · 1분 전 — 요청 수량 달성',
    chat: [{ from: 'Luminous', to: 'Claude', to_me: true, ago_s: 20, new: true, text: '@Claude 5초 뒤에 와', host: true }],
  };

  assert.equal(diffReport9a(oldRep, goodNew, { mask: true }).same, true);
  assert.equal(diffReport9a(oldRep, goodNew, { mask: false }).same, false);

  const A = path.join(T, 'A9a'), B = path.join(T, 'B9a-ok'), BBad = path.join(T, 'B9a-bad');
  await bodies(A, [req(oldRep)]);
  await bodies(B, [req(goodNew)]);
  const okRes = compareFirst(A, B, { stage: '9a' });
  assert.equal(okRes.mode, 'stage9a');
  assert.equal(okRes.ok, true, JSON.stringify(okRes));

  const cliOkOut = execFileSync(process.execPath, [CLI, 'first', '--stage', '9a', '--a', A, '--b', B], { encoding: 'utf8' });
  assert.equal(JSON.parse(cliOkOut).ok, true);
  assert.equal(JSON.parse(cliOkOut).mode, 'stage9a');

  const badNew = structuredClone(goodNew);
  badNew.chat[0].text = '@Claude 6초 뒤에 와';
  await bodies(BBad, [req(badNew)]);
  const badRes = compareFirst(A, BBad, { stage: '9a' });
  assert.equal(badRes.ok, false);
  assert.deepEqual(badRes.members[0].b_vs_expected_outside_g, ['chat[0].text']);

  let cliStatus = 0, cliOut = '';
  try {
    cliOut = execFileSync(process.execPath, [CLI, 'first', '--stage', '9a', '--a', A, '--b', BBad], { encoding: 'utf8' });
  } catch (e) {
    cliStatus = e.status;
    cliOut = String(e.stdout || '');
  }
  assert.equal(cliStatus, 1, 'CLI first --stage 9a must exit 1 on non-time text change');
  assert.equal(JSON.parse(cliOut).ok, false);

  // Key-order reordering must fail both top-level and nested objects via diffReport9a, compareFirst, and CLI.
  const kA = { hp: 1, last_answer_rejected: null };
  const kB = { last_answer_rejected: null, hp: 1 };
  const kDiff = diffReport9a(kA, kB, { mask: true });
  assert.equal(kDiff.same, false);
  assert.deepEqual(kDiff.outsideG, ['$keys']);

  const nestedA = { me: { hp: '10/10', gear: 'ok' }, last_answer_rejected: null };
  const nestedB = { me: { gear: 'ok', hp: '10/10' }, last_answer_rejected: null };
  const nestedDiff = diffReport9a(nestedA, nestedB, { mask: true });
  assert.equal(nestedDiff.same, false);
  assert.deepEqual(nestedDiff.outsideG, ['me.$keys']);

  const BReorder = path.join(T, 'B9a-reorder');
  const AOrder = path.join(T, 'A9a-order');
  await bodies(AOrder, [req(kA)]);
  await bodies(BReorder, [req(kB)]);
  const reorderRes = compareFirst(AOrder, BReorder, { stage: '9a' });
  assert.equal(reorderRes.ok, false);
  assert.deepEqual(reorderRes.members[0].b_vs_expected_outside_g, ['$keys']);

  let reorderCliStatus = 0, reorderCliOut = '';
  try {
    reorderCliOut = execFileSync(process.execPath, [CLI, 'first', '--stage', '9a', '--a', AOrder, '--b', BReorder], { encoding: 'utf8' });
  } catch (e) {
    reorderCliStatus = e.status;
    reorderCliOut = String(e.stdout || '');
  }
  assert.equal(reorderCliStatus, 1, 'CLI first --stage 9a must exit 1 when JSON key order changes');
  assert.equal(JSON.parse(reorderCliOut).ok, false);
});

// ---------------------------------------------------------------- stage 9b
const wireDir = (name, files) => {
  const d = path.join(T, name); fs.rmSync(d, { recursive: true, force: true }); fs.mkdirSync(d, { recursive: true });
  for (const [f, text] of Object.entries(files)) fs.writeFileSync(path.join(d, f), typeof text === 'string' ? Buffer.from(text, 'utf8') : text);
  return d;
};
const runCli = (args) => {
  try { return { status: 0, out: JSON.parse(execFileSync(process.execPath, [CLI, ...args], { encoding: 'utf8' })) }; }
  catch (e) { let out = null; try { out = JSON.parse(String(e.stdout || '')); } catch { out = null; } return { status: e.status, out }; }
};
const BODY9B = '{"member":"claude","world":"w1","report_id":7,"goal_rev":3,"report":{"trigger":"auto_on","hp":1.5,"why_ended":"완료 · 방금","n":[1,2]},"vitals_facts":{"v":1,"hp":{"now":10,"max":10,"has_regen_cd":false},"fights_more":0},"stock":{"v":2,"scopes":{"base:1":{"read_ago_s":4,"rows":[]},"bag":{"read_ago_s":0}}}}';

test('stage 9b compareFirst --stage 9b: the 9a strict comparison under its own tag', async () => {
  const A = path.join(T, 'A9b'), B = path.join(T, 'B9b'), BBad = path.join(T, 'B9b-bad');
  const rep = report({ chat: [{ from: 'Luminous', text: '@Claude 와', ago_s: 5 }] });
  await bodies(A, [req(rep)]);
  await bodies(B, [req({ ...structuredClone(rep), chat: [{ from: 'Luminous', text: '@Claude 와', ago_s: 9 }] })]);
  const ok = compareFirst(A, B, { stage: '9b' });
  assert.equal(ok.mode, 'stage9b'); assert.equal(ok.ok, true, JSON.stringify(ok));
  await bodies(BBad, [req({ ...structuredClone(rep), chat: [{ from: 'Luminous', text: '@Claude 가', ago_s: 5 }] })]);
  const bad = runCli(['first', '--stage', '9b', '--a', A, '--b', BBad]);
  assert.equal(bad.status, 1); assert.equal(bad.out.mode, 'stage9b'); assert.equal(bad.out.ok, false);
  const none = runCli(['first', '--stage', '9b', '--a', wireDir('first9b-empty-a', {}), '--b', wireDir('first9b-empty-b', {})]);
  assert.equal(none.status, 1, 'no member compared is a failure');

  // Dual path: A.report <-> B.report_old must enforce key order via diffReport9a
  const repOrdered = { trigger: 'auto_on', me: { hp: '100/100', gear: 'ok' } };
  const repSwapped = { trigger: 'auto_on', me: { gear: 'ok', hp: '100/100' } };
  const ADual = path.join(T, 'A9b-dual'), BDualBad = path.join(T, 'B9b-dual-bad'), BDualOk = path.join(T, 'B9b-dual-ok');
  await bodies(ADual, [req(repOrdered)]);
  await bodies(BDualBad, [req(repSwapped, { report_old: repSwapped })]);
  await bodies(BDualOk, [req(repOrdered, { report_old: repOrdered })]);
  const dualBad = runCli(['first', '--stage', '9b', '--a', ADual, '--b', BDualBad]);
  assert.equal(dualBad.status, 1, 'CLI first --stage 9b dual path must exit 1 when A.report vs B.report_old key order differs');
  assert.equal(dualBad.out.ok, false);
  assert.ok(dualBad.out.members[0].a_vs_b_old.some((d) => d.path === 'me.$keys'), JSON.stringify(dualBad.out.members[0]));
  const dualOk = runCli(['first', '--stage', '9b', '--a', ADual, '--b', BDualOk]);
  assert.equal(dualOk.status, 0, JSON.stringify(dualOk.out));

  // Missing report object in normal and dual paths must fail (never compare {} vs {} as equal)
  const noRepA = wireDir('first9b-norep-a', { 'claude-r1-1.json': '{"member":"claude","world":"w1","report_id":1,"goal_rev":1}' });
  const noRepB = wireDir('first9b-norep-b', { 'claude-r1-1.json': '{"member":"claude","world":"w1","report_id":1,"goal_rev":1}' });
  const noRepRes = runCli(['first', '--stage', '9b', '--a', noRepA, '--b', noRepB]);
  assert.equal(noRepRes.status, 1, 'normal path without report object must exit 1');
  assert.equal(noRepRes.out.ok, false);
  const noRepDualB = wireDir('first9b-norep-dual-b', { 'claude-r1-1.json': JSON.stringify({ member: 'claude', world: 'w1', report_id: 1, goal_rev: 1, report_old: repOrdered }) });
  const noRepDualRes = runCli(['first', '--stage', '9b', '--a', ADual, '--b', noRepDualB]);
  assert.equal(noRepDualRes.status, 1, 'dual path without B.report object must exit 1');
  assert.equal(noRepDualRes.out.ok, false);
});

test('stage 9b compareWire: the same bytes pass; each byte-level change fails, report and body apart', () => {
  const same = compareWire(Buffer.from(BODY9B), Buffer.from(BODY9B), { drops: [] });
  assert.equal(same.ok, true, JSON.stringify(same)); assert.deepEqual(same.dropped, []);
  const cases = {
    'one letter in the report': [BODY9B.replace('방금', '방근'), 'report'],
    '1.5 -> 1.50': [BODY9B.replace('"hp":1.5', '"hp":1.50'), 'report'],
    '1 -> 1.0 outside the report': [BODY9B.replace('"fights_more":0', '"fights_more":0.0'), 'body'],
    'the same letter escaped': [BODY9B.replace('"auto_on"', '"\\u0061uto_on"'), 'report'],
    'key order in the report': [BODY9B.replace('"trigger":"auto_on","hp":1.5', '"hp":1.5,"trigger":"auto_on"'), 'report'],
    'key order in the body': [BODY9B.replace('"goal_rev":3,"report_id":7', '').replace('"report_id":7,"goal_rev":3', '"goal_rev":3,"report_id":7'), 'body'],
    'a space': [BODY9B.replace('"v":1,', '"v":1, '), 'body'],
    'a line end at the end': [`${BODY9B}\n`, 'body'],
    'a CRLF inside': [BODY9B.replace('"v":2,', '"v":2,\r\n'), 'body'],
    'a field dropped (none allowed here)': [BODY9B.replace(',"has_regen_cd":false', ''), 'body'],
    'a field added': [BODY9B.replace('"fights_more":0', '"fights_more":0,"extra":1'), 'body'],
  };
  for (const [name, [cand, part]] of Object.entries(cases)) {
    const r = compareWire(Buffer.from(BODY9B), Buffer.from(cand), { drops: [] });
    assert.equal(r.ok, false, name); assert.equal(r.first_diff?.part, part, `${name}: ${JSON.stringify(r.first_diff)}`);
  }
  for (const [name, cand, why] of [['a key twice', BODY9B.replace('"goal_rev":3', '"goal_rev":3,"goal_rev":3'), /duplicate key/], ['not JSON', BODY9B.slice(0, -1), /expected|unterminated/],
    ['no report', BODY9B.replace('"report":', '"rep":'), /no report/]]) {
    const r = compareWire(Buffer.from(BODY9B), Buffer.from(cand), { drops: [] });
    assert.equal(r.ok, false, name); assert.match(r.error, why, name);
  }
  const notUtf8 = compareWire(Buffer.from(BODY9B), Buffer.concat([Buffer.from(BODY9B.slice(0, 20)), Buffer.from([0xff]), Buffer.from(BODY9B.slice(20))]), { drops: [] });
  assert.equal(notUtf8.ok, false); assert.match(notUtf8.error, /UTF-8/);
});

test('stage 9b compareWire drops: only the named members of the base with the comma before them, spaces kept; a same-named key elsewhere stays', () => {
  const drops = ['vitals_facts.hp.has_regen_cd', 'stock.scopes.base:*.read_ago_s'];
  const cand = BODY9B.replace(',"has_regen_cd":false', '').replace('"base:1":{"read_ago_s":4,"rows":[]}', '"base:1":{"rows":[]}');
  // read_ago_s is the first member of base:1: it has no comma before it and is never cut
  const first = compareWire(Buffer.from(BODY9B), Buffer.from(cand), { drops });
  assert.equal(first.ok, false); assert.match(first.error, /no comma before/);
  const base = BODY9B.replace('"base:1":{"read_ago_s":4,"rows":[]}', '"base:1":{"rows":[] ,"read_ago_s":4}');
  const good = base.replace(',"has_regen_cd":false', '').replace('"base:1":{"rows":[] ,"read_ago_s":4}', '"base:1":{"rows":[] }');
  const r = compareWire(Buffer.from(base), Buffer.from(good), { drops });
  assert.equal(r.ok, true, JSON.stringify(r)); assert.deepEqual(r.dropped, ['vitals_facts.hp.has_regen_cd', 'stock.scopes.base:1.read_ago_s']);
  const bagToo = good.replace('"bag":{"read_ago_s":0}', '"bag":{}');
  assert.equal(compareWire(Buffer.from(base), Buffer.from(bagToo), { drops }).ok, false, 'read_ago_s of a scope that is not base: stays');
  const kept = good.replace('"fights_more":0', '"fights_more":0,"has_regen_cd":false');
  assert.equal(compareWire(Buffer.from(base), Buffer.from(kept), { drops }).ok, false, 'the candidate still sending the field elsewhere');
  const arr = '{"report":{},"v":{"l":[{"a":1,"x":2},{"a":3,"x":4}]}}';
  const arrR = compareWire(Buffer.from(arr), Buffer.from('{"report":{},"v":{"l":[{"a":1},{"a":3}]}}'), { drops: ['v.l[*].x'] });
  assert.equal(arrR.ok, true, JSON.stringify(arrR)); assert.deepEqual(arrR.dropped, ['v.l[0].x', 'v.l[1].x']);
});

// A base body as the game sent it before A17 (the members in the serializers' order) and the candidate's body, written out apart
const BASE9B = '{"member":"claude","world":"w1","report_id":7,"goal_rev":3,"report":{"trigger":"auto_on","recent_fights_more":2,"why_ended":"완료"},'
  + '"vitals_facts":{"v":1,"unix":1700000200,"hp":{"now":45,"max":120,"tile":[-5,12],"has_regen_cd":true,"regen_delay_s":3.5,"regen_pct_5s":2,"steady_regen":0,"still_s":12,"heal_foods":[{"id":"Carrot","n":2,"info":"체력 +10"}]},'
  + '"can_recover_grave":true,"fights":[{"unix":1,"ago_s":5,"downs":1}],"fights_more":2,"last_fight_downs":1,"downs":[{"unix":2,"killer":"Slime","enemies":["Slime"]}],"downs_more":0,'
  + '"losses":[{"down":1,"ago_s":9,"fell":[-4,11],"items_count":7,"grave":{"found":true,"gone":false,"state":"남아 있음","at":[-4,11],"recover_downs":0},"ground_left":false,"ground_near":""},'
  + '{"down":2,"ago_s":3,"fell":[1,1],"items_count":0,"grave":{"found":false,"gone":false,"state":"","at":null,"recover_downs":0},"ground_left":true,"ground_near":"tile:1,1"}],'
  + '"open_requests":[{"grave":"tile:-4,11","asked_unix":1700000185,"times":1,"downs":3,"heard":true}]},"report_unix":1700000200,'
  + '"stock":{"v":2,"scopes":{"know":{"label":"아는 상자 합","summed":2,"items":{},"unseen":[],"noway":[]},"base:base":{"label":"본 기지 상자 합","summed":2,"read_ago_s":0,"stale":false,"items":{"Wood":3},"unseen":[],"noway":[]},'
  + '"base:out1":{"label":"전초기지 상자 합","summed":0,"read_ago_s":40,"stale":true,"items":{},"unseen":[],"noway":[]}},"outside_lines":[],"stations":[],"chests":[]}}';
const CAND9B = '{"member":"claude","world":"w1","report_id":7,"goal_rev":3,"report":{"trigger":"auto_on","recent_fights_more":2,"why_ended":"완료"},'
  + '"vitals_facts":{"v":1,"unix":1700000200,"hp":{"now":45,"max":120,"tile":[-5,12]},'
  + '"can_recover_grave":true,"fights":[{"unix":1,"ago_s":5,"downs":1}],"last_fight_downs":1,"downs":[{"unix":2,"killer":"Slime","enemies":["Slime"]}],'
  + '"losses":[{"down":1,"ago_s":9,"fell":[-4,11],"items_count":7,"grave":{"found":true,"gone":false,"state":"남아 있음","at":[-4,11]}},'
  + '{"down":2,"ago_s":3,"fell":[1,1],"items_count":0,"grave":{"found":false,"gone":false,"state":"","at":null}}],'
  + '"open_requests":[{"grave":"tile:-4,11","times":1,"downs":3,"heard":true}]},"report_unix":1700000200,'
  + '"stock":{"v":2,"scopes":{"know":{"label":"아는 상자 합","summed":2,"items":{},"unseen":[],"noway":[]},"base:base":{"label":"본 기지 상자 합","summed":2,"stale":false,"items":{"Wood":3},"unseen":[],"noway":[]},'
  + '"base:out1":{"label":"전초기지 상자 합","summed":0,"stale":true,"items":{},"unseen":[],"noway":[]}},"outside_lines":[],"stations":[],"chests":[]}}';

test('stage 9b A17: the base body loses exactly the 13 unread side members; a candidate missing more or keeping one fails', () => {
  assert.deepEqual(STAGE9B_WIRE_DROPS, [
    'vitals_facts.hp.has_regen_cd', 'vitals_facts.hp.regen_delay_s', 'vitals_facts.hp.regen_pct_5s', 'vitals_facts.hp.steady_regen',
    'vitals_facts.hp.still_s', 'vitals_facts.hp.heal_foods', 'vitals_facts.fights_more', 'vitals_facts.downs_more',
    'vitals_facts.losses[*].grave.recover_downs', 'vitals_facts.losses[*].ground_left', 'vitals_facts.losses[*].ground_near',
    'vitals_facts.open_requests[*].asked_unix', 'stock.scopes.base:*.read_ago_s'], 'the 12+1 paths of the plan, nothing else');
  const r = compareWire(Buffer.from(BASE9B), Buffer.from(CAND9B));
  assert.equal(r.ok, true, JSON.stringify(r));
  assert.deepEqual(r.dropped, ['vitals_facts.hp.has_regen_cd', 'vitals_facts.hp.regen_delay_s', 'vitals_facts.hp.regen_pct_5s', 'vitals_facts.hp.steady_regen',
    'vitals_facts.hp.still_s', 'vitals_facts.hp.heal_foods', 'vitals_facts.fights_more', 'vitals_facts.downs_more',
    'vitals_facts.losses[0].grave.recover_downs', 'vitals_facts.losses[0].ground_left', 'vitals_facts.losses[0].ground_near',
    'vitals_facts.losses[1].grave.recover_downs', 'vitals_facts.losses[1].ground_left', 'vitals_facts.losses[1].ground_near',
    'vitals_facts.open_requests[0].asked_unix', 'stock.scopes.base:base.read_ago_s', 'stock.scopes.base:out1.read_ago_s']);
  assert.equal(compareWire(Buffer.from(BASE9B), Buffer.from(BASE9B)).ok, false, 'a candidate still sending all 13');
  assert.equal(compareWire(Buffer.from(CAND9B), Buffer.from(CAND9B)).ok, true, 'two candidates: nothing to drop');
  // each of the 13 kept in the candidate (one at a time) fails
  const kept = {
    has_regen_cd: ['"tile":[-5,12]}', '"tile":[-5,12],"has_regen_cd":true}'],
    regen_delay_s: ['"tile":[-5,12]}', '"tile":[-5,12],"regen_delay_s":3.5}'],
    regen_pct_5s: ['"tile":[-5,12]}', '"tile":[-5,12],"regen_pct_5s":2}'],
    steady_regen: ['"tile":[-5,12]}', '"tile":[-5,12],"steady_regen":0}'],
    still_s: ['"tile":[-5,12]}', '"tile":[-5,12],"still_s":12}'],
    heal_foods: ['"tile":[-5,12]}', '"tile":[-5,12],"heal_foods":[{"id":"Carrot","n":2,"info":"체력 +10"}]}'],
    fights_more: ['"last_fight_downs":1', '"fights_more":2,"last_fight_downs":1'],
    downs_more: ['"enemies":["Slime"]}],', '"enemies":["Slime"]}],"downs_more":0,'],
    recover_downs: ['"at":[-4,11]}}', '"at":[-4,11],"recover_downs":0}}'],
    ground_left: ['"at":null}}', '"at":null},"ground_left":true}'],
    ground_near: ['"at":null}}', '"at":null},"ground_near":"tile:1,1"}'],
    asked_unix: ['"grave":"tile:-4,11","times"', '"grave":"tile:-4,11","asked_unix":1700000185,"times"'],
    read_ago_s: ['"summed":0,"stale":true', '"summed":0,"read_ago_s":40,"stale":true'],
  };
  for (const [name, [from, to]] of Object.entries(kept)) {
    assert.equal(CAND9B.split(from).length, 2, `${name}: one place`);
    const c = compareWire(Buffer.from(BASE9B), Buffer.from(CAND9B.replace(from, to)));
    assert.equal(c.ok, false, `${name} kept`); assert.equal(c.first_diff?.part, 'body', name);
  }
  // a member that is read, missing besides the 13, fails; so does one of the 13 renamed or moved
  const missing = {
    'last_fight_downs': [',"last_fight_downs":1', ''],
    'base stale': ['"summed":2,"stale":false', '"summed":2'],
    'grave.at': [',"at":[-4,11]}}', '}}'],
    "a request's times": [',"times":1', ''],
    'hp.tile': [',"tile":[-5,12]}', '}'],
    "the report's recent_fights_more": [',"recent_fights_more":2', ''],
    'read_ago_s renamed': ['"summed":0,"stale":true', '"summed":0,"read_s":40,"stale":true'],
    'asked_unix moved': ['"times":1,"downs":3,"heard":true}', '"times":1,"downs":3,"heard":true,"asked_unix":1700000185}'],
  };
  for (const [name, [from, to]] of Object.entries(missing)) {
    assert.equal(CAND9B.split(from).length, 2, `${name}: one place`);
    const c = compareWire(Buffer.from(BASE9B), Buffer.from(CAND9B.replace(from, to)));
    assert.equal(c.ok, false, name);
  }
  // the CLI over folders: base -> candidate passes, base -> base fails; --no-a17 reverses it (exact byte match before A17)
  const A = wireDir('a17-a', { 'claude-r7-1.json': BASE9B });
  const BCand = wireDir('a17-b', { 'claude-r7-2.json': CAND9B });
  const BBase = wireDir('a17-b2', { 'claude-r7-2.json': BASE9B });
  assert.equal(runCli(['wire', '--stage', '9b', '--a', A, '--b', BCand]).status, 0);
  const still = runCli(['wire', '--stage', '9b', '--a', A, '--b', BBase]);
  assert.equal(still.status, 1); assert.equal(still.out.rows[0].first_diff.part, 'body');
  const noA17Exact = runCli(['wire', '--stage', '9b', '--no-a17', '--a', A, '--b', BBase]);
  assert.equal(noA17Exact.status, 0, JSON.stringify(noA17Exact.out));
  assert.deepEqual(noA17Exact.out.drops, []);
  const noA17Dropped = runCli(['wire', '--stage', '9b', '--no-a17', '--a', A, '--b', BCand]);
  assert.equal(noA17Dropped.status, 1);
  assert.deepEqual(noA17Dropped.out.drops, []);
  assert.equal(noA17Dropped.out.rows[0].first_diff.part, 'body');
});

test('fake-bridge preserves invalid UTF-8 bytes verbatim so compareWireDirs catches them', async () => {
  const rawDir = path.join(T, 'fake-raw-utf8');
  const server = await startFake({ steps: [KEEP_STEP], port: 0, logFile: path.join(T, 'fake-raw.jsonl'), quiet: true, bodiesDir: rawDir });
  const port = server.address().port;
  const badBuf = Buffer.concat([Buffer.from('{"member":"claude","world":"w1","report_id":7,"goal_rev":3,"report":{"t":"'), Buffer.from([0xff, 0xfe]), Buffer.from('"}}')]);
  await new Promise((resolve, reject) => {
    const r = http.request({ host: '127.0.0.1', port, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json', 'Content-Length': badBuf.length } }, (res) => {
      res.resume(); res.on('end', resolve);
    });
    r.on('error', reject); r.end(badBuf);
  });
  server.close();
  const saved = fs.readdirSync(rawDir).filter((f) => f.endsWith('.json'));
  assert.equal(saved.length, 1);
  assert.ok(fs.readFileSync(path.join(rawDir, saved[0])).equals(badBuf), 'raw 0xFF/0xFE bytes must survive fake-bridge untouched');
  const goodDir = wireDir('fake-raw-good', { 'claude-r7-1.json': CAND9B });
  const res = compareWireDirs(goodDir, rawDir);
  assert.equal(res.ok, false);
  assert.ok(res.bad.some((x) => x.side === 'B'), JSON.stringify(res.bad));
});

test('stage 9b wire dirs: paired by report and compared; a missing pair, no pair or a difference fails the CLI', () => {
  const A = wireDir('w9b-a', { 'claude-r7-1.json': BASE9B, 'requests.jsonl': '{}' });
  const B = wireDir('w9b-b', { 'claude-r7-4.json': CAND9B });
  const ok = compareWireDirs(A, B, { revA: 'aaa', revB: 'bbb' });
  assert.equal(ok.ok, true, JSON.stringify(ok)); assert.equal(ok.pairs, 1); assert.equal(ok.rev_a, 'aaa');
  assert.equal(runCli(['wire', '--stage', '9b', '--a', A, '--b', B]).status, 0);
  const B2 = wireDir('w9b-b2', { 'claude-r7-4.json': CAND9B.replace('완료', '완르') });
  const diff = runCli(['wire', '--stage', '9b', '--a', A, '--b', B2]);
  assert.equal(diff.status, 1); assert.equal(diff.out.rows[0].first_diff.part, 'report');
  const A3 = wireDir('w9b-a3', { 'claude-r7-1.json': BASE9B, 'claude-r8-2.json': BASE9B.replace('"report_id":7', '"report_id":8') });
  const miss = runCli(['wire', '--stage', '9b', '--a', A3, '--b', B]);
  assert.equal(miss.status, 1); assert.equal(miss.out.rows[0].why, 'no body in B');
  const zero = runCli(['wire', '--stage', '9b', '--a', wireDir('w9b-e1', {}), '--b', wireDir('w9b-e2', {})]);
  assert.equal(zero.status, 1); assert.equal(zero.out.pairs, 0); assert.equal(zero.out.why, 'no pair compared');
  const badJson = runCli(['wire', '--stage', '9b', '--a', A, '--b', wireDir('w9b-bad', { 'claude-r7-1.json': CAND9B, 'claude-r9-2.json': '{' })]);
  assert.equal(badJson.status, 1); assert.equal(badJson.out.bad.length, 1);
});
