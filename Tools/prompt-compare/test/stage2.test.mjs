// stage2.test.mjs — the tools of 프롬프트 구조 2단계 on made-up input: render-writes from another root (a read-only
// walk) with its open calls on state, the stage rules (stage-rules.json) in metrics, the per-fact (b3) and conflict counts, the
// brief chunk difference, check / first --g-list (a G field that is a list: its lines by head left out, the rest compared in
// order), build --pair (the step pairs). Builds cs-syntax (dotnet).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { scriptsOf, renderWrites, READ_NAME, CREATES } from '../rereads.mjs';
import { metrics, judge } from '../metrics.mjs';

const S = 'Assets/AIPlayerSpike/Scripts';
const tree = (files) => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-stage2-'));
  for (const [f, t] of Object.entries(files)) { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); }
  return root;
};

test('render-writes --root: another root\'s closure; its open calls on state closed by a reading name or by the list', () => {
  const root = tree({
    [`${S}/P.cs`]: 'public static partial class P\n{\n    static Box S;\n    public static string Walk(int x) { var n = S._seen.TryGetValue(x, out var v); S._seen.Note(x); return Q.Two(x); }\n    public static string Other() { _w = 1; return ""; }\n    static int _w;\n}\n',
    [`${S}/Q.cs`]: 'public static class Q { static int _c; public static string Two(int x) { _c = x; return ""; } }\n',
  });
  const src = scriptsOf({ root });
  const r = renderWrites(src, {}, ['P.Walk'], { open: true });
  assert.deepEqual(r.not_allowed.map((w) => w.at), ['Q.Two: _c']);   // P.Other is not reached
  assert.deepEqual(r.open_not_closed.map((o) => o.at), ['P.Walk: ~S._seen.Note']);   // TryGetValue is a reading name
  assert.equal(r.ok, false);
  const ok = renderWrites(src, { 'Q.Two: _c': 'a test cache', 'P.Walk: ~S._seen.Note': 'a test: the walk notes nothing (named)' }, ['P.Walk'], { open: true });
  assert.equal(ok.ok, true, JSON.stringify(ok));
  assert.deepEqual(ok.open_listed, ['P.Walk: ~S._seen.Note']);
  assert.equal(renderWrites(src, {}, ['P.None']).ok, false, 'a root not there is not ok');
});

test('render-writes: a call on state that makes what it does not find (GetOrCreateValue, GetValue with a factory) is a write, not a read', () => {
  const root = tree({
    [`${S}/W.cs`]: 'public static partial class W\n{\n    static Box S; static Table _t; static Table Boxes;\n'
      + '    public static int Walk(object k) { var a = _t.GetOrCreateValue(k); var b = Boxes.GetValue(k, _ => new Box()); var c = S._t.GetValue(k, Make); var d = _t.GetValue(k); var e = S._t.TryGetValue(k, out var v); return 0; }\n'
      + '    static Box Make(object k) => new Box();\n}\n',
  });
  const src = scriptsOf({ root });
  const r = renderWrites(src, {}, ['W.Walk'], { open: true });
  assert.deepEqual(r.not_allowed.map((w) => `${w.at} ${w.kind}`).sort(), ['W.Walk: ~Boxes.GetValue create', 'W.Walk: ~S._t.GetValue create', 'W.Walk: ~_t.GetOrCreateValue create']);
  assert.deepEqual(r.open_not_closed, [], 'GetValue(k) and TryGetValue stay reading names; the creating calls are not open calls');
  assert.equal(r.ok, false);
  const listed = renderWrites(src, { 'W.Walk: ~Boxes.GetValue': 'a test', 'W.Walk: ~S._t.GetValue': 'a test', 'W.Walk: ~_t.GetOrCreateValue': 'a test' }, ['W.Walk'], { open: true });
  assert.equal(listed.ok, true, JSON.stringify(listed));
  assert.equal(renderWrites(src, {}, ['W.Walk']).ok, false, 'Render (open off) counts them too');
  assert.ok(!READ_NAME.test('GetOrCreateValue') && READ_NAME.test('GetValue') && CREATES('GetValue', 2) && !CREATES('GetValue', 1) && CREATES('GetOrCreateValue', 1));
});

test('stage rules: the rule words; metrics at stage 2 judges (a)(b) by the words and adds the (b3) pair and the conflicts by fact', () => {
  assert.equal(judge('down', 3, 2), 'pass'); assert.equal(judge('down', 3, 3), 'fail'); assert.equal(judge('not_up', 3, 3), 'pass');
  assert.equal(judge('zero_kept', 0, 0), 'pass'); assert.equal(judge('zero_kept', 0, 1), 'fail'); assert.match(judge('zero_kept', 2, 0), /^person/);
  assert.equal(judge('zero_or_down', 2, 1), 'pass'); assert.equal(judge('record', 1, 9), 'record');
  const run = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-metrics2-'));
  const p = (r) => `===== BRIEF =====\n안내\n===== TURN =====\n이번 구간 보고(JSON):\n${JSON.stringify(r)}\n\n보고 번호 1, 목표 수정 번호 2.\n`;
  const sc = (id, o, n, chunks) => { const d = path.join(run, 'prompts', id); fs.mkdirSync(d, { recursive: true }); fs.writeFileSync(path.join(d, 'old.txt'), p(o)); fs.writeFileSync(path.join(d, 'new.txt'), p(n)); if (chunks) fs.writeFileSync(path.join(d, 'meta.json'), JSON.stringify({ id, brief_chunks: chunks })); };
  // s1: the ended job differs from recent[0] in the old prompt, not in the new; s2: the goal text said twice in the old one only
  sc('s1', { last_ended: { text: '구리 광석(CopperOre) 5개 모으기', ago_s: 3 }, goal_now: { text: '탐험' }, experience: { recent: ['방금 home(LLM) → 완료, 3초'] } },
    { last_ended: { text: 'home' }, goal_now: { text: '탐험' }, experience: { recent: ['방금 home(LLM) → 완료, 3초'] } }, { old: ['a', 'b'], new: ['a'] });
  sc('s2', { goal: { text: '탐험', now: true }, goal_now: { text: '탐험' } }, { goal: { now: true }, goal_now: { text: '탐험' }, plan: { now: 'x', short: '계획 재료 부족 예상: x' } }, { old: ['a'], new: ['a'] });
  const m = metrics({ run, stage: 2 });
  assert.equal(m.rule.a, 'pass', JSON.stringify(m.old));
  assert.match(m.rule.b3['마지막 끝남(last_ended)·가장 최근 끝난 일(recent[0])이 다른 일'], /^pass \(1 → 0\)/);
  assert.match(m.rule.conflicts['ended.when'], /^pass \(0 → 0\)/);
  assert.deepEqual(m.brief_chunk_diff, { scenes: 1, ids: ['s1'] });
  assert.deepEqual(m.facts_record, {}, 'stage 2 records no fact by its places alone');
  assert.deepEqual(m.lost.map((x) => x.scene + ' ' + x.lost), ['s1 ended.when/gather:CopperOre:5'], 'the ended job of s1 changed (a plan.short on the new side only is not lost)');
  // stage 2 allows no loss: a plan.short the old prompt had and the new one has not is lost
  const run2 = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-metrics2-lost-')), d2 = path.join(run2, 'prompts', 's3');
  fs.mkdirSync(d2, { recursive: true });
  fs.writeFileSync(path.join(d2, 'old.txt'), p({ goal_now: { text: '탐험' }, plan: { now: 'x', short: '계획 재료 부족 예상: x' } }));
  fs.writeFileSync(path.join(d2, 'new.txt'), p({ goal_now: { text: '탐험' }, plan: { now: 'x' } }));
  assert.deepEqual(metrics({ run: run2, stage: 2 }).lost.map((x) => x.scene + ' ' + x.lost), ['s3 plan.short/']);
  const ex = metrics({ run, stage: 2, exceptB3: ['s1'] });
  assert.match(ex.rule.b3['마지막 끝남(last_ended)·가장 최근 끝난 일(recent[0])이 다른 일'], /^fail \(0 → 0\)/, 'a named exception scene is left out of (b3)');
});

test('--g-list: the stage\'s lines of a G list field left out by head, the rest compared in order (outside G)', async () => {
  const { diffReports, parseGList } = await import('../firstreport.mjs');
  const gList = parseGList(['events=^(계획 \\d+/\\d+단계 |목표 |호스트 지시 #)']);
  const a = { events: ['계획 1/2단계 완료: 나무(Wood) 1개 모으기', '쓰러짐', '호스트 지시 #1을 따름(…)'], me: 1 };
  const same = diffReports({ ...a, events: ['계획 1/2단계 완료: gather Wood 1', '쓰러짐', '호스트 지시 #1을 따름(전문)'] }, a, { g: ['events'], mask: false, gList });
  assert.deepEqual(same.outsideG, [], JSON.stringify(same.diffs));
  const moved = diffReports({ ...a, events: ['쓰러짐', '계획 1/2단계 완료: gather Wood 1', '새 줄'] }, a, { g: ['events'], mask: false, gList });
  assert.deepEqual(moved.outsideG, ['events(rest)']);
});

test('build --pair: the second step\'s report paths stripped from a copy', async () => {
  const { stripPaths, PAIRS } = await import('../rebuild.mjs');
  const r = { last_ended: { text: 'x', orders: [1] }, goal: { now: true, orders: [] }, plan: null };
  const s = stripPaths(r, ['last_ended.orders', 'goal.orders', 'host_order.note']);
  assert.deepEqual(s, { last_ended: { text: 'x' }, goal: { now: true }, plan: null });
  assert.deepEqual(r.last_ended.orders, [1], 'the scene\'s report is not touched');
  assert.deepEqual(Object.keys(PAIRS), ['base-1', '1-2']);
});

test('stage-rules.json has stage 2 g_list 3 extra heads and stage 3 rules', async () => {
  const { loadStageRules } = await import('../metrics.mjs');
  const rules = loadStageRules();
  assert.ok(Array.isArray(rules['2'].g_list) && rules['2'].g_list.length === 1);
  assert.match(rules['2'].g_list[0], /호스트 부탁 #/);
  assert.match(rules['2'].g_list[0], /호스트가 멈춤/);
  assert.match(rules['2'].g_list[0], /이 답으로 원래 계획에서 빠진 단계/);
  assert.equal(rules['3'].a, 'down');
  assert.equal(rules['3'].b, 'zero_or_down');
  assert.equal(rules['3'].c, 'down');
  assert.equal(rules['3'].d, 'down');
  assert.equal(rules['3'].e, 'not_up');
  assert.equal(rules['3'].conflicts['repair.station'], 'zero_or_down');
  assert.equal(rules['3'].conflicts['gear.durability'], 'zero_or_down');
});
