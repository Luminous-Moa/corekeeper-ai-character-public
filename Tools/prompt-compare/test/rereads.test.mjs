// rereads.test.mjs — every anchor of rereads.json is found in this checkout; an item whose anchors are gone stops counting;
// the lines a stage's diff adds with a text search are found (bridge and C#) and must be sorted by a person.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { mkTemp } from '../../test-tmp.mjs';
import { execFileSync } from 'node:child_process';
import { readerOf, checkAnchors, counts, audit, newLines, sortNew, loadList, STAGE8B_ABSENT_IDS, STAGE7A_ABSENT_IDS, STAGE7B_ABSENT_IDS, STAGE9A_ABSENT_IDS, STAGE9B_ABSENT_IDS, STAGE_4ZONE_ABSENT_IDS, DEFAULT_ABSENT_IDS, ACTIVE_FLOOR } from '../rereads.mjs';
import { REPO } from '../fixture.mjs';

function makeAuditCopy(overrideFiles = {}) {
  const list = loadList();
  const rels = new Set(['Tools/ai-bridge/select-brief.mjs', 'Tools/ai-bridge/memrender.mjs', 'Tools/prompt-compare/render-writes-allow.json']);
  for (const it of [...list.bridge, ...list.csharp, ...list.effects]) {
    for (const f of [...(it.files || (it.file ? [{ file: it.file }] : [])), ...(it.call ? [it.call] : [])]) {
      if (f?.file) rels.add(f.file);
    }
  }
  const tmp = mkTemp('pc-audit-');
  for (const rel of rels) {
    const src = path.join(REPO, rel);
    const dst = path.join(tmp, rel);
    if (!fs.existsSync(src)) continue;
    fs.mkdirSync(path.dirname(dst), { recursive: true });
    fs.writeFileSync(dst, Object.hasOwn(overrideFiles, rel) ? overrideFiles[rel] : fs.readFileSync(src, 'utf8'));
  }
  return tmp;
}

test('every anchor of rereads.json is in this checkout (absent items named)', () => {
  const au = audit(REPO);
  assert.equal(au.ok, true, JSON.stringify({ missing: au.anchors.missing, revived: au.revived, guards: au.guards_failed }));
  assert.deepEqual(au.anchors.missing, []);
  assert.deepEqual(au.revived, []);
  assert.deepEqual(au.guards_failed, []);
  assert.ok(au.anchors.checked >= 175, `${au.anchors.checked} anchors`);
  assert.deepEqual(ACTIVE_FLOOR, { bridge: 14, csharp: 3, effects: 58, calls: 55 });
  assert.ok(au.counts.c.ids.length >= 14, `bridge active rows ${au.counts.c.ids.length} < 14`);
  assert.ok(au.counts.d.rows >= 3, `csharp active rows ${au.counts.d.rows} < 3`);
  assert.ok(au.counts.e.places >= 58, `effects active places ${au.counts.e.places} < 58`);
  assert.ok(au.counts.e.calls >= 55, `effects active call anchors ${au.counts.e.calls} < 55`);
  assert.equal(au.counts.c.words, 5, `W rows ${au.counts.c.words}`);
  for (const id of au.anchors.absent) assert.ok(loadList().bridge.concat(loadList().csharp, loadList().effects).find((x) => x.id === id)?.why, `${id} says why it is absent`);
  const c = au.counts;
  for (const id of ['M1', 'W1', 'W2', 'W3', 'W5', 'W6']) assert.ok(c.c.ids.includes(id), `${id} present in bridge counts`);
  for (const id of ['R15', 'R20', 'R22', 'R23', 'R27', 'R28', 'R29', 'R30', 'M3', 'W4']) assert.ok(!c.c.ids.includes(id), `${id} absent from bridge counts`);
  assert.equal(c.c.cells, 30, `bridge cells should drop from 33 to 30 after R30 removal, got ${c.c.cells}`);
  assert.equal(c.d.rows, 3, `csharp active rows should be 3 after C6/C7 removal (9b-1 A07), got ${c.d.rows}`);
  assert.equal(c.d.places, 3, `csharp active places should be 3, got ${c.d.places}`);
  for (const id of ['C2', 'C12', 'C20']) assert.ok(c.d.ids.includes(id), `${id} present in csharp counts`);
  for (const id of ['C1', 'C6', 'C7', 'C8', 'C10', 'C11', 'C17', 'C19', 'C21', 'C22', 'C23']) assert.ok(!c.d.ids.includes(id), `${id} absent from csharp counts`);
});

test('revival guard catches defer:"stage9" entries restored in render-writes-allow.json', () => {
  const liveAllow = JSON.parse(fs.readFileSync(path.join(REPO, 'Tools/prompt-compare/render-writes-allow.json'), 'utf8'));
  const withDefer = { ...liveAllow, 'AIReportGear.RenderUnusedKindLine: p.Repair': { why: 'revived defer', defer: 'stage9' } };
  const tmp = makeAuditCopy({ 'Tools/prompt-compare/render-writes-allow.json': JSON.stringify(withDefer, null, 2) });
  const res = audit(tmp);
  assert.equal(res.ok, false, 'reviving defer:"stage9" in render-writes-allow.json must fail audit(tmpDir)');
  assert.ok(res.guards_failed.some((g) => g.id === 'P-014' && g.file === 'Tools/prompt-compare/render-writes-allow.json'),
    JSON.stringify(res.guards_failed));
});

test('revival guard catches restored C11, C21, or C22 parser anchors', () => {
  assert.deepEqual(STAGE9A_ABSENT_IDS, ['C11', 'C21', 'C22']);
  const list = loadList();
  for (const id of STAGE9A_ABSENT_IDS) {
    const it = list.csharp.find((x) => x.id === id);
    assert.ok(it && it.absent && it.file && it.anchors.length > 0, `${id} must be absent with anchors`);
    const cur = fs.readFileSync(path.join(REPO, it.file), 'utf8');
    const tmp = makeAuditCopy({ [it.file]: `${cur}\n// revived anchor:\n${it.anchors[0]}\n` });
    const res = audit(tmp);
    assert.equal(res.ok, false, `reviving ${id} anchor in ${it.file} must fail audit(tmpDir)`);
    assert.ok(res.revived.some((r) => r.id === id && r.file === it.file), JSON.stringify(res.revived));
  }
});

test('revival guard catches restored C1, C17, or C19 parser anchors', () => {
  assert.deepEqual(STAGE7A_ABSENT_IDS, ['C1', 'C17', 'C19']);
  const list = loadList();
  for (const id of STAGE7A_ABSENT_IDS) {
    const it = list.csharp.find((x) => x.id === id);
    assert.ok(it && it.absent && it.file && it.anchors.length > 0, `${id} must be absent with anchors`);
    const cur = fs.readFileSync(path.join(REPO, it.file), 'utf8');
    const tmp = makeAuditCopy({ [it.file]: `${cur}\n// revived anchor:\n${it.anchors[0]}\n` });
    const res = audit(tmp);
    assert.equal(res.ok, false, `reviving ${id} anchor in ${it.file} must fail audit(tmpDir)`);
    assert.ok(res.revived.some((r) => r.id === id && r.file === it.file), JSON.stringify(res.revived));
  }
});

test('real audit(tmpDir) entry point catches restored pre-8b parser sources and M3 by-priority removal while permitting M3 legacy disk path', () => {
  const show669 = (rel) => execFileSync('git', ['-C', REPO, 'show', `669da8afb:${rel}`], { encoding: 'utf8', maxBuffer: 64 << 20 });

  // 1) Restoring actual 669da8afb source files into a real tmpDir must fail audit(tmpDir)
  const restoreCases = [
    ['Tools/ai-bridge/select.mjs', ['R15']],
    ['Tools/ai-bridge/front.mjs', ['R20', 'R27', 'R28', 'R29']],
    ['Tools/ai-bridge/memrender.mjs', ['M3']],
    ['Tools/ai-bridge/select-brief.mjs', ['W1']],
    ['Assets/AIPlayerSpike/Scripts/Core/AIPlanRules.cs', ['C8', 'C23']],
    ['Assets/AIPlayerSpike/Scripts/AIBrain.CombatScript.cs', ['C10']],
  ];
  for (const [rel, expectedIds] of restoreCases) {
    const tmp = makeAuditCopy({ [rel]: show669(rel) });
    const res = audit(tmp);
    assert.equal(res.ok, false, `audit(tmpDir) must fail when 669da8afb ${rel} is restored`);
    const caughtIds = new Set([...res.revived.map((x) => x.id), ...res.guards_failed.map((x) => x.id)]);
    for (const id of expectedIds) {
      assert.ok(caughtIds.has(id), `audit(tmpDir) for restored ${rel} must report ${id}, got ${JSON.stringify({ revived: res.revived, guards: res.guards_failed })}`);
    }
  }

  // 2) M3 behavioral-regression mutant: removing `if (by !== undefined)` from outWord without reviving old variable names still fails audit(tmpDir)
  const memLive = fs.readFileSync(path.join(REPO, 'Tools/ai-bridge/memrender.mjs'), 'utf8');
  const memNoBy = memLive.replace('  if (by !== undefined) return CANCEL_BY_KO[by] || CANCEL_BY_KO.code;\n', '');
  assert.notEqual(memNoBy, memLive, 'expected by-priority line in memrender.mjs');
  const tmpM3 = makeAuditCopy({ 'Tools/ai-bridge/memrender.mjs': memNoBy });
  const resM3 = audit(tmpM3);
  assert.equal(resM3.ok, false, 'removing outWord by-priority must fail audit(tmpDir)');
  assert.ok(resM3.guards_failed.some((g) => g.id === 'M3'), JSON.stringify(resM3.guards_failed));

  // 3) Live memrender.mjs keeps legacyCancelledWord for legacy disk rows without by and passes audit(REPO)
  assert.ok(memLive.includes('function legacyCancelledWord(cause)'));
  assert.equal(audit(REPO).ok, true);
  assert.deepEqual(STAGE8B_ABSENT_IDS, ['R15', 'R20', 'R27', 'R28', 'R29', 'M3', 'C8', 'C10', 'C23']);
});

test('counts: an item whose anchors are all gone no longer counts', () => {
  const read = readerOf({ root: REPO }), all = counts(read);
  const r1 = loadList().bridge.find((x) => x.id === 'R1');
  const without = (rel) => { const t = read(rel); return r1.files.reduce((s, f) => (f.file === rel ? f.anchors.reduce((u, a) => u.split(a).join(''), s) : s), t); };
  const less = counts((rel) => (r1.files.some((f) => f.file === rel) ? without(rel) : read(rel)));
  assert.equal(less.c.items, all.c.items - 1); assert.equal(less.c.cells, all.c.cells - r1.cells);
  assert.ok(all.e.places >= 26, `${all.e.places} side-effect places`);
});

test('new lines of a diff: regex / text-search calls added in the bridge and the C#, comments left out; unsorted fails', () => {
  const G = mkTemp('pc-rereads-');
  const git = (...a) => execFileSync('git', ['-C', G, ...a], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
  fs.mkdirSync(path.join(G, 'Tools', 'ai-bridge'), { recursive: true }); fs.mkdirSync(path.join(G, 'Assets'), { recursive: true });
  fs.writeFileSync(path.join(G, 'Tools', 'ai-bridge', 'a.mjs'), 'export const a = 1;\n');
  fs.writeFileSync(path.join(G, 'Assets', 'B.cs'), 'class B {\n  int F() { return 1; }\n}\n');
  git('init', '-q'); git('add', '.'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'base');
  fs.mkdirSync(path.join(G, 'Tools', 'ai-bridge', 'llm'), { recursive: true });
  fs.mkdirSync(path.join(G, 'Tools', 'ai-bridge', 'test'), { recursive: true });
  fs.writeFileSync(path.join(G, 'Tools', 'ai-bridge', 'a.mjs'), 'export const a = 1;\nconst m = s.match(/(\\d+)개/);\n// x.test(y) in a comment\nconst p = s.startsWith("a");\nconst q = s.endsWith("b");\nconst r = s.includes("막힘");\n');
  fs.writeFileSync(path.join(G, 'Tools', 'ai-bridge', 'llm', 'call.mjs'), 'export const f = (s) => s.match(/foo/);\n');
  fs.writeFileSync(path.join(G, 'Tools', 'ai-bridge', 'test', 'a.test.mjs'), 'const t = "x".match(/x/);\n');
  fs.writeFileSync(path.join(G, 'Assets', 'B.cs'), 'class B {\n  int F() { return 1; }\n  bool G(string s) => s.StartsWith("지난 단계 ");\n  const string K = "x";\n}\n');
  git('add', '.'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'head');
  const lines = newLines({ repo: G, base: 'HEAD~1', head: 'HEAD' });
  assert.deepEqual(lines.map((l) => `${l.file}:${l.line} ${l.korean}`), [
    'Assets/B.cs:3 true',
    'Tools/ai-bridge/a.mjs:2 true',
    'Tools/ai-bridge/a.mjs:4 false',
    'Tools/ai-bridge/a.mjs:5 false',
    'Tools/ai-bridge/a.mjs:6 true',
  ]);
  assert.ok(!lines.some((l) => l.file.includes('/llm/') || l.file.includes('/test/')), 'llm/ and test/ excluded from newLines');
  assert.equal(sortNew(lines).ok, false);
  const allSorted = Object.fromEntries(lines.map((l, idx) => [l.key, idx === 0 ? 'reread' : idx === 1 ? 'not: the measuring of a test' : 'not']));
  const sorted = sortNew(lines, allSorted);
  assert.equal(sorted.ok, true); assert.equal(sorted.rereads.length, 1); assert.deepEqual(sorted.invalid, []);
  const lineFree = sortNew(lines, Object.fromEntries(lines.map((l, idx) => [`${l.file} ${l.text}`, idx === 0 ? 'reread' : 'not: line-free key'])));
  assert.equal(lineFree.ok, true); assert.equal(lineFree.rereads.length, 1);
  // Typos and non-allowed classification values must fail sortNew
  for (const badVal of ['rereads', 'no', 'not:', 'not:   ', 'not_reread', 'ok', true, 1]) {
    const badMap = { ...allSorted, [lines[1].key]: badVal };
    const badRes = sortNew(lines, badMap);
    assert.equal(badRes.ok, false, `sortNew must reject invalid value ${JSON.stringify(badVal)}`);
    assert.equal(badRes.invalid.length, 1);
  }
});

test('revival guards: catches R22/R23 tokens and evLines(r, 1)[0] in front.mjs, verifies 37->33 cells, and catches legacy event tokens in Scripts/**/*.cs', () => {
  // Verify R22/R23 are marked absent with 2 cells each (total bridge cells 37 -> 33)
  assert.deepEqual(STAGE7B_ABSENT_IDS, ['R22', 'R23']);
  const list = loadList();
  const r22 = list.bridge.find((x) => x.id === 'R22');
  const r23 = list.bridge.find((x) => x.id === 'R23');
  assert.equal(r22?.cells, 2);
  assert.equal(r22?.absent, true);
  assert.equal(r23?.cells, 2);
  assert.equal(r23?.absent, true);
  const liveCounts = counts(readerOf({ root: REPO }), list);
  assert.equal(liveCounts.c.cells, 30);
  const restoredList = { ...list, bridge: list.bridge.map((x) => (x.id === 'R22' || x.id === 'R23' ? { ...x, absent: false } : x)) };
  const frontLive = fs.readFileSync(path.join(REPO, 'Tools/ai-bridge/front.mjs'), 'utf8');
  const frontWithBothAnchors = `${frontLive}\n${r22.files[0].anchors[0]}\n${r23.files[0].anchors[0]}\n`;
  const readWithBoth = (rel) => (rel === 'Tools/ai-bridge/front.mjs' ? frontWithBothAnchors : readerOf({ root: REPO })(rel));
  assert.equal(counts(readWithBoth, restoredList).c.cells, 34);

  // 1) front.mjs revival of evLines(r, 1)[0], stopWhy, MOVE_RE, or namedItems must fail audit(tmpDir)
  for (const [id, snippet] of [
    ['R22', 'const x = evLines(r, 1)[0];'],
    ['R22', 'const stopWhy = (r) => r.why_ended;'],
    ['R22', 'const MOVE_RE = /이동/;'],
    ['R23', 'function namedItems(text, game) { return []; }'],
  ]) {
    const tmpFront = makeAuditCopy({ 'Tools/ai-bridge/front.mjs': `${frontLive}\n${snippet}\n` });
    const resFront = audit(tmpFront);
    assert.equal(resFront.ok, false, `reviving ${snippet} must fail audit(tmpDir)`);
    assert.ok(resFront.guards_failed.some((g) => g.id === id && g.file === 'Tools/ai-bridge/front.mjs'),
      `expected ${id} guard for ${snippet}, got ${JSON.stringify(resFront.guards_failed)}`);
  }

  // 2) C# forbidden tokens in a newly added partial .cs file must all fail audit(tmpDir)
  const forbiddenCases = [
    ['EventKind.LegacyNote', 'public static class X { object A() => EventKind.LegacyNote; }'],
    ['LegacyText', 'public static class X { string LegacyText { get; } }'],
    ['FromLegacy', 'public static class X { object A() => EventRecord.FromLegacy("x"); }'],
    ['AIPlanner.AddEvent(', 'public static class X { void A() { AIPlanner.AddEvent("x"); } }'],
    ['AddEvent(', 'public static partial class AIPlanner { void A() { AddEvent("x"); } }'],
  ];
  for (const [token, src] of forbiddenCases) {
    const tmp = makeAuditCopy();
    const newPartial = path.join(tmp, 'Assets/AIPlayerSpike/Scripts/Core/AIReportEvents.Extra.cs');
    fs.mkdirSync(path.dirname(newPartial), { recursive: true });
    fs.writeFileSync(newPartial, src);
    const res = audit(tmp);
    assert.equal(res.ok, false, `reviving ${token} must fail audit(tmpDir)`);
    assert.ok(res.guards_failed.some((g) => g.id === 'E4' && g.file === 'Assets/AIPlayerSpike/Scripts/Core/AIReportEvents.Extra.cs' && g.why.includes(token)),
      `expected E4 guard for ${token}, got ${JSON.stringify(res.guards_failed)}`);
  }

  // 3) AICombatSense.cs is exempt from AddEvent( guard
  const tmpExempt = makeAuditCopy();
  const senseFile = path.join(tmpExempt, 'Assets/AIPlayerSpike/Scripts/AICombatSense.cs');
  fs.mkdirSync(path.dirname(senseFile), { recursive: true });
  fs.writeFileSync(senseFile, 'public static class AICombatSense { static void AddEvent(string s) {} void F() { AddEvent("ok"); } }\n');
  const resExempt = audit(tmpExempt);
  assert.equal(resExempt.ok, true, JSON.stringify({ missing: resExempt.anchors.missing, guards: resExempt.guards_failed }));

  // 4) Git revision mode (audit({ repo, rev }) / readerOf({ repo, rev })) also catches newly added partial .cs file
  const gitRepo = makeAuditCopy();
  const git = (...a) => execFileSync('git', ['-C', gitRepo, ...a], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
  const badPartial = path.join(gitRepo, 'Assets/AIPlayerSpike/Scripts/Core/AIReportEvents.NewRevival.cs');
  fs.mkdirSync(path.dirname(badPartial), { recursive: true });
  fs.writeFileSync(badPartial, 'public static partial class AIPlanner { void F() { AddEvent("boom"); } }\n');
  git('init', '-q');
  git('add', '.');
  git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'revival');
  const resGit = audit({ repo: gitRepo, rev: 'HEAD' });
  assert.equal(resGit.ok, false, 'git revision audit must catch unqualified AddEvent( in new partial file');
  assert.ok(resGit.guards_failed.some((g) => g.id === 'E4' && g.file === 'Assets/AIPlayerSpike/Scripts/Core/AIReportEvents.NewRevival.cs' && g.why.includes('AddEvent(')),
    JSON.stringify(resGit.guards_failed));
});

test('stage 9b guard: every removed row stays in the list, absent, with its anchors; taking one out or making it active fails', () => {
  assert.deepEqual(STAGE9B_ABSENT_IDS, ['C6', 'C7', 'W4']);
  assert.deepEqual(STAGE_4ZONE_ABSENT_IDS, ['R30']);
  for (const id of STAGE9A_ABSENT_IDS.concat(STAGE7B_ABSENT_IDS, STAGE7A_ABSENT_IDS, STAGE8B_ABSENT_IDS, STAGE9B_ABSENT_IDS, STAGE_4ZONE_ABSENT_IDS)) assert.ok(DEFAULT_ABSENT_IDS.includes(id), id);
  const list = loadList();
  const gone = { ...list, csharp: list.csharp.filter((x) => x.id !== 'C22') };
  const r1 = audit(REPO, { list: gone });
  assert.equal(r1.ok, false); assert.ok(r1.guards_failed.some((g) => g.id === 'C22' && /no longer in the list/.test(g.why)), JSON.stringify(r1.guards_failed));
  const active = structuredClone(list); delete active.csharp.find((x) => x.id === 'C22').absent;
  const r2 = audit(REPO, { list: active });
  assert.equal(r2.ok, false); assert.ok(r2.guards_failed.some((g) => g.id === 'C22' && /active again/.test(g.why)), JSON.stringify(r2.guards_failed));
  const bare = structuredClone(list); bare.csharp.find((x) => x.id === 'C22').anchors = [];
  const r3 = audit(REPO, { list: bare });
  assert.equal(r3.ok, false); assert.ok(r3.guards_failed.some((g) => g.id === 'C22' && /no anchors/.test(g.why)));
});

test('stage 9b floor guard: dropping a single active entry from bridge, csharp, effects, or call anchors fails audit', () => {
  const list = loadList();
  const dropBridge = { ...list, bridge: list.bridge.filter((x) => x.id !== 'R1') };
  const rBridge = audit(REPO, { list: dropBridge });
  assert.equal(rBridge.ok, false);
  assert.ok(rBridge.guards_failed.some((g) => g.id === 'FLOOR:bridge'), JSON.stringify(rBridge.guards_failed));

  const dropCsharp = { ...list, csharp: list.csharp.filter((x) => x.id !== 'C2') };
  const rCsharp = audit(REPO, { list: dropCsharp });
  assert.equal(rCsharp.ok, false);
  assert.ok(rCsharp.guards_failed.some((g) => g.id === 'FLOOR:csharp'), JSON.stringify(rCsharp.guards_failed));

  const firstActiveEffect = list.effects.find((x) => !x.absent);
  const dropEffect = { ...list, effects: list.effects.filter((x) => x.id !== firstActiveEffect.id) };
  const rEffect = audit(REPO, { list: dropEffect });
  assert.equal(rEffect.ok, false);
  assert.ok(rEffect.guards_failed.some((g) => g.id === 'FLOOR:effects'), JSON.stringify(rEffect.guards_failed));

  const dropCall = { ...list, effects: list.effects.map((x) => ({ ...x })) };
  const withCall = dropCall.effects.find((x) => !x.absent && x.call);
  delete withCall.call;
  const rCall = audit(REPO, { list: dropCall });
  assert.equal(rCall.ok, false);
  assert.ok(rCall.guards_failed.some((g) => g.id === 'FLOOR:calls'), JSON.stringify(rCall.guards_failed));
});

test('stage 9b A06/A07: whole-tree C# revival guard catches C6 and C7 patterns in another file with renamed variables, while CleanReason and selector decomposition pass', () => {
  // Independent literal snippets (never copied from rereads.json) in a brand-new C# file with renamed variables
  const otherRel = 'Assets/AIPlayerSpike/Scripts/Core/OtherFailHelper.cs';
  const c6Cases = [
    ['FarmWhyCode symbol', 'public static class AltAct { static string FarmWhyCode(string msg) => "no_reach"; }'],
    ['Contains 바뀌지 않음', 'public static class AltAct { static string Infer(string msg) => msg.Contains("바뀌지 않음") ? "no_change" : ""; }'],
    ['Contains 변화 없음', 'public static class AltAct { static string Infer(string whyText) => whyText.Contains("변화 없음") ? "no_change" : ""; }'],
    ['Contains 범위 누름이', 'public static class AltAct { static string Infer(string detail) => detail.Contains("범위 누름이") ? "harm" : ""; }'],
  ];
  for (const [label, src] of c6Cases) {
    const tmp = makeAuditCopy();
    const dst = path.join(tmp, otherRel);
    fs.mkdirSync(path.dirname(dst), { recursive: true });
    fs.writeFileSync(dst, src + '\n');
    const res = audit(tmp);
    assert.equal(res.ok, false, `C6 revival (${label}) in another file must fail audit`);
    assert.ok(res.guards_failed.some((g) => g.id === 'C6' && g.file === otherRel),
      `expected C6 guard on ${otherRel} for ${label}, got ${JSON.stringify(res.guards_failed)}`);
  }

  const c7Cases = [
    ['bag tail IndexOf', 'public static class AltFail { static string Cut(string raw) { int p = raw.IndexOf("· 가방", System.StringComparison.Ordinal); return p < 0 ? raw : raw.Substring(0, p); } }'],
    ['NumberShape regex', 'using System.Text.RegularExpressions; public static class AltFail { static string Mask(string val) => Regex.Replace(val ?? "", @"(?<!\\d)-?\\d+(?:\\.\\d+)?", "#"); }'],
    ['coord (x,y) regex', 'using System.Text.RegularExpressions; public static class AltFail { static Match Find(string txt) => Regex.Match(txt ?? "", @"\\(-?\\d+\\s*,\\s*-?\\d+\\)"); }'],
    ['NormalizeReason helper', 'public static class AltFail { static string NormalizeReason(string v) => v; }'],
    ['NormalizeKey helper', 'public static class AltFail { static string NormalizeKey(string v) => v; }'],
  ];
  for (const [label, src] of c7Cases) {
    const tmp = makeAuditCopy();
    const dst = path.join(tmp, otherRel);
    fs.mkdirSync(path.dirname(dst), { recursive: true });
    fs.writeFileSync(dst, src + '\n');
    const res = audit(tmp);
    assert.equal(res.ok, false, `C7 revival (${label}) in another file must fail audit`);
    assert.ok(res.guards_failed.some((g) => g.id === 'C7' && g.file === otherRel),
      `expected C7 guard on ${otherRel} for ${label}, got ${JSON.stringify(res.guards_failed)}`);
  }

  // Positive control: display CleanReason and structural selector decomposition pass with 0 false positives
  const tmpClean = makeAuditCopy();
  const cleanDst = path.join(tmpClean, otherRel);
  fs.mkdirSync(path.dirname(cleanDst), { recursive: true });
  fs.writeFileSync(cleanDst, [
    'using System;',
    'using System.Linq;',
    'using System.Text.RegularExpressions;',
    'public static class CleanSelectorControl {',
    '  public static string CleanReason(string raw) {',
    '    string s = Regex.Replace(raw ?? "", @"[\\r\\n\\t]+", " ");',
    '    return new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();',
    '  }',
    '  public static string SelectorShape(string w) {',
    '    if (w != null && w.StartsWith("region:", StringComparison.Ordinal)) return "region:#,#";',
    '    if (w != null && w.StartsWith("tile:", StringComparison.Ordinal)) return "tile:#,#";',
    '    return w ?? "";',
    '  }',
    '}',
  ].join('\n') + '\n');
  const cleanRes = audit(tmpClean);
  assert.equal(cleanRes.ok, true, JSON.stringify({ missing: cleanRes.anchors.missing, revived: cleanRes.revived, guards: cleanRes.guards_failed }));
  assert.deepEqual(cleanRes.guards_failed, []);
});

test('stage 9b A06: restoring the C6 why_code inference in AIActFact.cs fails audit(tmpDir)', () => {
  const cur = fs.readFileSync(path.join(REPO, 'Assets/AIPlayerSpike/Scripts/Core/AIActFact.cs'), 'utf8');
  const revived = `${cur}\npublic static class Revived { public static string FarmWhyCode(string c) {\nif (c.Contains("바뀌지 않음") || c.Contains("변화 없음")) return "no_change";\nif (c.Contains("범위 누름이")) return "harm";\nreturn "no_reach"; } }\n`;
  const res = audit(makeAuditCopy({ 'Assets/AIPlayerSpike/Scripts/Core/AIActFact.cs': revived }));
  assert.equal(res.ok, false);
  assert.equal(res.revived.filter((r) => r.id === 'C6').length, 2, JSON.stringify(res.revived));
});

test('stage 9b A07: restoring C7 failure-key anchors in AIFailureReport.cs fails audit(tmpDir), while CleanReason stays allowed', () => {
  const cur = fs.readFileSync(path.join(REPO, 'Assets/AIPlayerSpike/Scripts/Core/AIFailureReport.cs'), 'utf8');
  assert.ok(cur.includes('public static string CleanReason('), 'display CleanReason remains in AIFailureReport.cs');
  assert.equal(audit(REPO).ok, true);
  const revived = `${cur}\npublic static class RevivedC7 { static string F(string s, string text, string reason) {\nint bag = s.IndexOf("· 가방", StringComparison.Ordinal);\nvar a = Regex.Replace(text ?? "", @"(?<!\\d)-?\\d+(?:\\.\\d+)?", "#");\nvar m = Regex.Match(reason ?? "", @"\\(-?\\d+\\s*,\\s*-?\\d+\\)");\nreturn a + m.Value + bag; } }\n`;
  const res = audit(makeAuditCopy({ 'Assets/AIPlayerSpike/Scripts/Core/AIFailureReport.cs': revived }));
  assert.equal(res.ok, false);
  assert.equal(res.revived.filter((r) => r.id === 'C7').length, 3, JSON.stringify(res.revived));
});

test('stage 9b B1: W4 revival guard catches re-inserted text-present / stripFarmTileFails / withoutFarmSummaries / report JSON reverse-parse while preserving R30 goalSelectors, facilityWhy, front reserveFailureRows, fresh and left', () => {
  const list = loadList();
  const w4 = list.bridge.find((x) => x.id === 'W4');
  assert.ok(w4 && w4.absent === true && w4.files[0].anchors.length === 4, 'W4 must be absent with 4 text-inspection anchors');
  const cur = fs.readFileSync(path.join(REPO, 'Tools/ai-bridge/fail-recheck.mjs'), 'utf8');
  const frontCur = fs.readFileSync(path.join(REPO, 'Tools/ai-bridge/front.mjs'), 'utf8');

  // Positive preservation checks
  assert.ok(cur.includes('const facilityWhy ='), 'facilityWhy stays in fail-recheck.mjs');
  assert.ok(cur.includes('const fresh = groups.filter(g => !seen.has(g));'), 'fresh selection line stays in fail-recheck.mjs');
  assert.ok(cur.includes('const left = groups.filter(g => selected.has(g));'), 'left selection line stays in fail-recheck.mjs');
  assert.ok(frontCur.includes('function reserveFailureRows(') && frontCur.includes('row.spans'), 'front.mjs preserves spans and reserveFailureRows');
  assert.equal(audit(REPO).ok, true);

  // R30 anchor revival check
  const r30 = list.bridge.find((x) => x.id === 'R30');
  assert.ok(r30 && r30.absent === true && r30.files[0].anchors.length === 3, 'R30 must be absent with 3 anchors');
  for (const anchor of r30.files[0].anchors) {
    const res = audit(makeAuditCopy({ 'Tools/ai-bridge/fail-recheck.mjs': `${cur}\n// revived:\n${anchor}\n` }));
    assert.equal(res.ok, false, `reviving R30 anchor must fail audit: ${anchor}`);
    assert.ok(res.revived.some((r) => r.id === 'R30'), JSON.stringify(res.revived));
  }

  // Anchor revival checks (each of the 3 anchors)
  for (const anchor of w4.files[0].anchors) {
    const res = audit(makeAuditCopy({ 'Tools/ai-bridge/fail-recheck.mjs': `${cur}\n// revived:\n${anchor}\n` }));
    assert.equal(res.ok, false, `reviving W4 anchor must fail audit: ${anchor}`);
    assert.ok(res.revived.some((r) => r.id === 'W4'), JSON.stringify(res.revived));
  }

  // Independent forbidden-pattern revival checks
  for (const [label, snippet] of [
    ['facilityPresent', 'function facilityPresent(t, g, r) { return false; }'],
    ['placePresent', 'function placePresent(t, g) { return false; }'],
    ['chestNoWayInReport', 'function chestNoWayInReport(t, g) { return false; }'],
    ['peerFarmPresent', 'function peerFarmPresent(t, g) { return false; }'],
    ['stripPeerCarriedLines', 'function stripPeerCarriedLines(t) { return t; }'],
    ['presentOne', 'export function presentOne(t, f) { return false; }'],
    ['stripFarmTileFails', 'export function stripFarmTileFails(t) { return t; }'],
    ['withoutFarmSummaries', 'function withoutFarmSummaries(t, s) { return t; }'],
    ['shownStep', 'function shownStep(t) { return null; }'],
    ['report JSON reverse-parse', 'function probe(line) { if (line.includes(\'"why\')) return JSON.parse(line); return null; }'],
  ]) {
    const res = audit(makeAuditCopy({ 'Tools/ai-bridge/fail-recheck.mjs': `${cur}\n${snippet}\n` }));
    assert.equal(res.ok, false, `reviving W4 ${label} must fail audit`);
    assert.ok(res.guards_failed.some((g) => g.id === 'W4' && g.file === 'Tools/ai-bridge/fail-recheck.mjs'),
      `expected W4 guard for ${label}, got ${JSON.stringify(res.guards_failed)}`);
  }
});
