// firstreport.test.mjs — the same-save first-report check on made-up bodies kept by the fake bridge (--bodies): A.report
// equals B.report_old but the time fields; B.report differs from B.report_old only inside G; a field outside them is listed.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import { startFake, KEEP_STEP } from '../../ai-bridge/test/fake-bridge.mjs';
import { compareFirst, diffReports, maskText, clockOnly } from '../firstreport.mjs';

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-first-'));
const post = (port, body) => new Promise((resolve, reject) => {
  const data = JSON.stringify(body);
  const r = http.request({ host: '127.0.0.1', port, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(data) } }, (res) => { let t = ''; res.on('data', (c) => (t += c)); res.on('end', () => resolve({ status: res.statusCode, text: t })); });
  r.on('error', reject); r.end(data);
});
const report = (extra = {}) => ({ trigger: 'auto_on', me: { hp: '100/100', gear: 'WoodMiningPick[슬롯 0] 쓸 만함(내구도 80/200)' }, last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 130 }, experience: { recent: ['2분 전 gather:Wood×5(완료)'] }, why_ended: '목표 끝남(오늘 13:05)', ...extra });

async function bodies(dir, list) {
  const server = await startFake({ steps: [KEEP_STEP], port: 0, logFile: path.join(dir, 'requests.jsonl'), quiet: true, bodiesDir: dir });
  const port = server.address().port, got = [];
  for (const b of list) got.push(await post(port, b));
  server.close();
  return got;
}

test('the fake bridge keeps every body and answers keep', async () => {
  const A = path.join(T, 'A');
  const got = await bodies(A, [{ member: 'claude', world: 'w', report_id: 1, goal_rev: 1, report: report() }, { member: 'claude', world: 'w', report_id: 2, goal_rev: 1, report: report({ trigger: 'goal_done' }) }]);
  assert.equal(JSON.parse(got[0].text).answer.decision, 'keep');
  assert.equal(JSON.parse(got[1].text).answer.for.report, 2);
  assert.deepEqual(fs.readdirSync(A).filter((f) => f.endsWith('.json')).sort(), ['claude-r1-1.json', 'claude-r2-2.json']);
  assert.equal(JSON.parse(fs.readFileSync(path.join(A, 'claude-r1-1.json'), 'utf8')).report.me.gear, report().me.gear, 'the body whole (a Korean text intact)');
});

test('A.report = B.report_old but the time fields; B.report vs B.report_old only in G; others listed', async () => {
  const A = path.join(T, 'A2'), B = path.join(T, 'B2');
  await bodies(A, [
    { member: 'claude', world: 'w', report_id: 1, goal_rev: 1, report: report() },
    { member: 'gpt', world: 'w', report_id: 1, goal_rev: 1, report: report() },
  ]);
  const later = report({ last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 191 }, experience: { recent: ['3분 전 gather:Wood×5(완료)'] }, why_ended: '목표 끝남(오늘 13:06)' });
  await bodies(B, [
    { member: 'claude', world: 'w', report_id: 1, goal_rev: 1, report: { ...later, me: { ...later.me, gear: '곡괭이: WoodMiningPick 80/200' } }, report_old: later },
    { member: 'gpt', world: 'w', report_id: 1, goal_rev: 1, report: later, report_old: { ...later, me: { ...later.me, hp: '90/100' } } },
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
  await bodies(A, [{ member: 'claude', world: 'w', report_id: 1, goal_rev: 1, report: report() }]);
  const later = report({ last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 191 } });
  await bodies(B, [{ member: 'claude', world: 'w', report_id: 1, goal_rev: 1, report: { ...later, experience: { recent: ['방금 gather:Wood×5(완료)'] } }, report_old: later }]);
  const c = compareFirst(A, B, { g: ['me.gear'] }).members[0];
  assert.deepEqual(c.b_vs_b_old_outside_g, ['experience.recent[0]']); assert.equal(c.ok, false);
  assert.deepEqual(c.a_vs_b_old, [], 'A vs B.report_old (two runs): the time fields masked');
});

test('first --twice: one build launched twice — A.report = B.report with the time fields masked; without twice it asks for report_old', async () => {
  const A = path.join(T, 'A4'), B = path.join(T, 'B4');
  await bodies(A, [{ member: 'claude', world: 'w', report_id: 1, goal_rev: 1, report: report() }, { member: 'gpt', world: 'w', report_id: 1, goal_rev: 1, report: report() }]);
  const later = report({ last_ended: { text: '나무(Wood) 5개 모으기', ago_s: 191 }, experience: { recent: ['3분 전 gather:Wood×5(완료)'] } });
  await bodies(B, [{ member: 'claude', world: 'w', report_id: 1, goal_rev: 1, report: later }, { member: 'gpt', world: 'w', report_id: 1, goal_rev: 1, report: { ...later, team: { base: ['Cow 17개'] } } }]);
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
});
