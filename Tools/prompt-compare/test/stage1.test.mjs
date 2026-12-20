// stage1.test.mjs — the tools of 프롬프트 구조 1단계 (설계 4-4·4-5·6-2 ②) on made-up input: the clock rule, the REPORT-EFFECTS
// reader (its checks and each on part's cover), render-writes (a static write five calls below Render caught; the allow list; a
// local list not reported), the render closure, dualcheck's effect→value lines (their calls not followed) and noeffect regions,
// first --nth. Builds cs-syntax (dotnet).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { mkTemp } from '../../test-tmp.mjs';
import { execFileSync, spawnSync } from 'node:child_process';
import { clockOnly, compareFirst } from '../firstreport.mjs';
import { effectsCheck } from '../effects.mjs';
import { scriptsOf, renderWrites, renderClosure, parseAllowList, CHANGING_NAMES, DEFAULT_ROOTS } from '../rereads.mjs';
import { dualcheck } from '../dualcheck.mjs';

test('the clock rule: a second or minute boundary is clock, any other difference is not', () => {
  assert.equal(clockOnly([{ path: 'goal.ago_s', a: '12', b: '13' }, { path: 'why_ended', a: '"3분 전 끝남"', b: '"4분 전 끝남"' }]), true);
  assert.equal(clockOnly([{ path: 'goal.ago_s', a: '12', b: '14' }]), false);
  assert.equal(clockOnly([{ path: 'me.hp', a: '"10/10"', b: '"9/10"' }]), false);
  assert.equal(clockOnly([{ path: 'memory', a: '"구리 3곳"', b: '"구리 4곳"' }]), false);   // a number outside the time words
  assert.equal(clockOnly([]), false);
});

const off = { dual: 'off', order: 'na', old: 'na', rh: 'na', oh: 'na', gather: 'na' };
const line = (o) => `[AIPlayerSpike] t=1.0 claude: REPORT-EFFECTS r=${o.r ?? 1} dual=${o.dual ?? 'on'} order=${o.order ?? 'ok'} gather=${o.gather ?? 'E1a:R1,E13:-'} render2=${o.render2 ?? 'same'} render_hash=${o.rh ?? 'same'} oldseg=40 old_hash=${o.oh ?? 'same'} inold=log:${o.log ?? 0},event:0,rec:0 old=${o.old ?? 'ok'} clock_ms=12${o.tail ?? ''}`;
test('effects: the REPORT-EFFECTS lines checked (가)(다)(라)(마)', () => {
  const ok = effectsCheck([line({ r: 1 }), line({ r: 2, ...off }), line({ r: 3, render2: 'diff@10 "ago_s:12,x"/"ago_s:13,x"' })].join('\n'));
  assert.equal(ok.ok, true, JSON.stringify(ok.problems)); assert.equal(ok.render2_clock, 1); assert.equal(ok.on, 2); assert.equal(ok.off, 1);
  for (const bad of [line({ order: 'bad@E13(old:E12)' }), line({ tail: ' hash_missing=R6:AILife.S' }), line({ tail: ' hash_missing=exit:AIFrameProf._cur.logLines' }), line({ old: 'error' }), line({ oh: 'diff:R13@E12' }), line({ log: 1, tail: ' inold_at=E18a' }), line({ rh: 'diff:R32' }), line({ render2: 'diff@5 "hp:10"/"hp:90"' })])
    assert.equal(effectsCheck(bad).ok, false, bad);
  assert.ok(effectsCheck(line({ log: 1, tail: ' inold_at=E18a' })).problems.some((p) => p.includes('after E18a')));
});

test('effects: the cover of each run of on reports — the steps that changed a state row, the ones that never did', () => {
  const r = effectsCheck([line({ r: 1, gather: 'E1a:R1,E17:-,E22:R22+R27' }), line({ r: 2, gather: 'E1a:R1,E17:R17,E22:-' }), line({ r: 3, ...off }),
    line({ r: 4, gather: 'E1a:R1,E17:-,E22:-' })].join('\n'));
  assert.equal(r.ok, true, JSON.stringify(r.problems));
  assert.deepEqual(r.cover.map((p) => [p.from_r, p.to_r, p.reports]), [[1, 2, 2], [4, 4, 1]]);
  assert.deepEqual(r.cover[0].written, [{ step: 'E1a', reports: 2, rows: ['R1'] }, { step: 'E17', reports: 1, rows: ['R17'] }, { step: 'E22', reports: 1, rows: ['R22', 'R27'] }]);
  assert.deepEqual(r.cover[0].never, []);
  assert.deepEqual(r.cover[1].never, ['E17', 'E22']);
});

const S = 'Assets/AIPlayerSpike/Scripts';
const tree = (files) => {
  const root = mkTemp('pc-stage1-');
  for (const [f, t] of Object.entries(files)) { fs.mkdirSync(path.dirname(path.join(root, f)), { recursive: true }); fs.writeFileSync(path.join(root, f), t); }
  return root;
};
test('render-writes: a static write five calls below Render fails until allowed with a why; a local list is not reported', () => {
  const root = tree({
    [`${S}/AIPlanReport.cs`]: 'public static partial class AIPlanReport\n{\n    internal static string Render(ReportFacts f, AIBuildLap lap, out string a, out string b) { a = null; b = null; return A.One(1) + Local(); }\n    static string Local() { var l = new System.Collections.Generic.List<int>(); l.Add(1); return ""; }\n}\n',
    [`${S}/A.cs`]: 'public static class A { public static string One(int x) => B.Two(x); public static string One(int x, int y) { _bad = 1; return ""; } static int _bad; }\n',
    [`${S}/B.cs`]: 'public static class B { public static string Two(int x) => C.Three(x); }\n',
    [`${S}/C.cs`]: 'public static class C { public static string Three(int x) => D.Four(x); }\n',
    [`${S}/D.cs`]: 'public static class D { public static string Four(int x) { E.Five(); return ""; } }\n',
    [`${S}/E.cs`]: 'public static class E { static int _x; public static void Five() { _x = 1; } }\n',
  });
  const src = scriptsOf({ root });
  const r = renderWrites(src, {});
  assert.deepEqual(r.not_allowed.map((w) => w.at), ['E.Five: _x']);   // A.One(int, int) is not reached: the call has one argument
  assert.equal(renderWrites(src, { 'E.Five: _x': 'a test cache' }).ok, true);
  const wild = renderWrites(src, { 'E.Five: *': 'wildcard is forbidden' });
  assert.equal(wild.ok, false);
  assert.deepEqual(wild.wildcard_allow, ['E.Five: *']);
  const c = renderClosure(src, { effects: [{ id: 'X1', row: 1, how: 'G', fn: 'E.Five', file: `${S}/E.cs`, anchors: ['_x = 1;'] }] }, 3);
  assert.deepEqual(c.places, []);   // E.Five is four calls below Render: outside the closure of three
  assert.deepEqual(renderClosure(src, { effects: [{ id: 'X1', row: 1, how: 'G', fn: 'E.Five', file: `${S}/E.cs`, anchors: ['_x = 1;'] }] }, 5).places, ['X1']);
});

test('render-writes: synthetic negative checks for write kinds, alias bindings, open calls in Render, and value-local non-firing', () => {
  const checkHits = (code, rootName = 'AIPlanReport.Render', allow = {}, opts = {}) => {
    const root = tree({ [`${S}/T.cs`]: code });
    return renderWrites(scriptsOf({ root }), allow, [rootName], { open: true, ...opts });
  };

  // 1. call-site out/ref argument on state
  const rOutRef = checkHits('public static class AIPlanReport { static int _s; static void Helper(out int a, ref int b) { a = 1; b = 2; } public static void Render() { Helper(out _s, ref _s); } }');
  assert.equal(rOutRef.ok, false);
  assert.ok(rOutRef.not_allowed.some((w) => w.at === 'AIPlanReport.Render: _s' && w.kind === 'arg:out'));
  assert.ok(rOutRef.not_allowed.some((w) => w.at === 'AIPlanReport.Render: _s' && w.kind === 'arg:ref'));

  // 2. out var alias from tainted receiver
  const rOutVar = checkHits('public static class AIPlanReport { static Box S; public static void Render() { if (S.Map.TryGetValue(1, out var list)) list.Add(2); } }');
  assert.equal(rOutVar.ok, false);
  assert.ok(rOutVar.not_allowed.some((w) => w.at === 'AIPlanReport.Render: list' && w.kind === 'call:Add'));

  // 3. conditional access mutating call (?.)
  const rCond = checkHits('public static class AIPlanReport { static Box S; public static void Render() { S.Blocked?.Add(1); } }');
  assert.equal(rCond.ok, false);
  assert.ok(rCond.not_allowed.some((w) => w.at === 'AIPlanReport.Render: S.Blocked' && w.kind === 'call:Add'));

  // 4. expanded Changing methods + statement-position Insert vs expression-position string.Insert on tainted receiver
  const rChanging = checkHits('public static class AIPlanReport { static Box S; public static void Render() { S.L.RemoveRange(0, 1); S.L.InsertRange(0, S.L); S.C.Reset(); S.Sb.Append("x"); S.L.Insert(0, 1); var t = S.Name.Insert(0, "a"); } }');
  assert.equal(rChanging.ok, false);
  const kinds = new Set(rChanging.not_allowed.map((w) => w.kind));
  for (const k of ['call:RemoveRange', 'call:InsertRange', 'call:Reset', 'call:Append', 'call:Insert']) assert.ok(kinds.has(k), `missing ${k}`);
  assert.ok(!rChanging.not_allowed.some((w) => w.at.includes('S.Name')), 'string.Insert in expression position on tainted receiver must not fire');

  // 5. simple assignment alias
  const rAssign = checkHits('public static class AIPlanReport { static Box S; public static void Render() { System.Collections.Generic.List<int> cur = null; cur = S.List; cur.Add(1); } }');
  assert.equal(rAssign.ok, false);
  assert.ok(rAssign.not_allowed.some((w) => w.at === 'AIPlanReport.Render: cur' && w.kind === 'call:Add'));

  // 6. foreach and tuple deconstruction alias
  const rLoop = checkHits('public static class AIPlanReport { static Box S; public static void Render() { foreach (var item in S.Items) item.Dirty = true; foreach (var (k, v) in S.Pairs) v.Clear(); } }');
  assert.equal(rLoop.ok, false);
  assert.ok(rLoop.not_allowed.some((w) => w.at === 'AIPlanReport.Render: item.Dirty'));
  assert.ok(rLoop.not_allowed.some((w) => w.at === 'AIPlanReport.Render: v' && w.kind === 'call:Clear'));

  // 7. declaration pattern (is T x), recursive pattern (is {} x), switch case pattern (case T x)
  const rPat = checkHits('public static class AIPlanReport { static Box S; public static void Render() { if (S.A is Node n) n.Val = 1; if (S.B is {} r) r.Val = 2; switch (S.C) { case Node c: c.Val = 3; break; } } }');
  assert.equal(rPat.ok, false);
  for (const t of ['n.Val', 'r.Val', 'c.Val']) assert.ok(rPat.not_allowed.some((w) => w.at === `AIPlanReport.Render: ${t}`), `missing ${t}`);

  // 8. open call on tainted receiver inside AIPlanReport.Render itself
  const rOpen = checkHits('public static class AIPlanReport { static Box S; public static void Render(EventLog events) { events.Note("x"); S.Log?.Mark("y"); } }');
  assert.equal(rOpen.ok, false);
  assert.ok(rOpen.open_not_closed.some((o) => o.at === 'AIPlanReport.Render: ~events.Note'));
  assert.ok(rOpen.open_not_closed.some((o) => o.at === 'AIPlanReport.Render: ~S.Log?.Mark'));

  // 9. ref parameter and ref local direct write
  const rRef = checkHits('public static class AIPlanReport { static int[] _arr; public static void Render(ref int n) { n = 3; ref int slot = ref _arr[0]; slot = 4; } }');
  assert.equal(rRef.ok, false);
  assert.ok(rRef.not_allowed.some((w) => w.at === 'AIPlanReport.Render: n'));
  assert.ok(rRef.not_allowed.some((w) => w.at === 'AIPlanReport.Render: slot'));

  // 10. value-type local reassignment / incdec and bare local rebind of reference field do NOT false-positive
  const rClean = checkHits('public static class AIPlanReport { public static string Render(int firstU, string nearTxt, Box f, out string a) { a = ""; int k = firstU; ++k; k += 2; string t = nearTxt; t += "!"; int n = f.Count; n++; var p = f.Next; p = null; return t; } }');
  assert.equal(rClean.ok, true, JSON.stringify(rClean.not_allowed));
  assert.equal(rClean.not_allowed.length, 0);

  // 11. strictAllow rejects unused entries, accepts { why, defer: 'stage9' }, and rejects bad defer values
  const rStrict = checkHits('public static class AIPlanReport { static int _x; public static void Render() { _x = 1; } }', 'AIPlanReport.Render', {
    'AIPlanReport.Render: _x': { why: 'deferred write', defer: 'stage9' },
    'AIPlanReport.Render: _unused': 'stale allow',
  }, { strictAllow: true });
  assert.equal(rStrict.ok, false);
  assert.deepEqual(rStrict.unused_allow, ['AIPlanReport.Render: _unused']);

  const badDefer = parseAllowList({
    'A.B: x': { why: 'typo', defer: 'stage99' },
    'A.B: y': { why: 'empty', defer: '' },
    'A.B: z': { why: 'missing defer' },
    'A.B: ok': { why: 'valid', defer: 'stage9' },
  });
  assert.deepEqual(badDefer.invalid.sort(), ['A.B: x', 'A.B: y', 'A.B: z']);
  assert.deepEqual([...badDefer.entries.keys()], ['A.B: ok']);

  // 12. project-declared method names (Replace, TryGet, Copy) are NOT auto-closed by READ_NAME or FreshCopy
  const rProjNames = checkHits([
    'public sealed class Extra { int _n; public void Replace(int x) { _n = x; } public bool TryGet(out int v) { v = _n; return true; } public Frame Copy() => null; }',
    'public sealed class Frame { public int Count; }',
    'public static class AIPlanReport {',
    '  static Box S;',
    '  public static void Render() {',
    '    S.Extra.Replace(1);',
    '    S.Extra.TryGet(out var v);',
    '    var c = S.Frame.Copy();',
    '    c.Count = 0;',
    '  }',
    '}',
  ].join('\n'));
  assert.equal(rProjNames.ok, false);
  assert.ok(rProjNames.open_not_closed.some((o) => o.at === 'AIPlanReport.Render: ~S.Extra.Replace'));
  assert.ok(rProjNames.open_not_closed.some((o) => o.at === 'AIPlanReport.Render: ~S.Extra.TryGet'));
  assert.ok(rProjNames.not_allowed.some((w) => w.at === 'AIPlanReport.Render: c.Count'));

  // 13. unresolved uppercase-receiver calls (e.g. static property DlWriter.Replace / DlWriter.Post) are preserved as open calls
  const rUpper = checkHits([
    'public sealed class Writer { public void Replace(string s) {} public void Post(string s) {} }',
    'public static class AIPlanReport { static Writer DlWriter => null; public static void Render() { DlWriter.Replace("x"); DlWriter.Post("y"); } }',
  ].join('\n'));
  assert.equal(rUpper.ok, false);
  assert.ok(rUpper.open_not_closed.some((o) => o.at === 'AIPlanReport.Render: ~DlWriter.Replace'));
  assert.ok(rUpper.open_not_closed.some((o) => o.at === 'AIPlanReport.Render: ~DlWriter.Post'));

  // 14. unified write-target root extraction: state?.List.Add, invocation result .Add, and (cond ? a : b).Add
  const rWriteRoots = checkHits([
    'public static class AIPlanReport {',
    '  static Box S;',
    '  static System.Collections.Generic.List<int> GetList() => null;',
    '  public static void Render(Box state, bool cond) {',
    '    var local = new System.Collections.Generic.List<int>();',
    '    state?.List.Add(1);',
    '    S.GetList().Add(2);',
    '    GetList().Add(3);',
    '    (cond ? local : S.List).Add(4);',
    '  }',
    '}',
  ].join('\n'));
  assert.equal(rWriteRoots.ok, false);
  assert.ok(rWriteRoots.not_allowed.some((w) => w.at === 'AIPlanReport.Render: state?.List' && w.kind === 'call:Add'), JSON.stringify(rWriteRoots.not_allowed));
  assert.ok(rWriteRoots.not_allowed.some((w) => w.at === 'AIPlanReport.Render: S.GetList()' && w.kind === 'call:Add'), JSON.stringify(rWriteRoots.not_allowed));
  assert.ok(rWriteRoots.not_allowed.some((w) => w.at === 'AIPlanReport.Render: GetList()' && w.kind === 'call:Add'), JSON.stringify(rWriteRoots.not_allowed));
  assert.ok(rWriteRoots.not_allowed.some((w) => w.at === 'AIPlanReport.Render: (cond ? local : S.List)' && w.kind === 'call:Add'), JSON.stringify(rWriteRoots.not_allowed));

  // 15. CopyTo writes destination argument (args[0]), not receiver
  const rCopyTo = checkHits([
    'public static class AIPlanReport {',
    '  static Box S;',
    '  public static void Render() {',
    '    var local = new int[4];',
    '    local.CopyTo(S.Buffer, 0);',
    '    S.Items.CopyTo(local, 0);',
    '  }',
    '}',
  ].join('\n'));
  assert.equal(rCopyTo.ok, false);
  assert.deepEqual(rCopyTo.not_allowed.map((w) => `${w.at}|${w.kind}`), ['AIPlanReport.Render: S.Buffer|call:CopyTo']);
  assert.deepEqual(rCopyTo.open_not_closed, []);

  // 16. instance method writing its own fields (_n = 1, _items.Add) is caught
  const rInst = checkHits('public sealed class Box { int _n; System.Collections.Generic.List<int> _items; public void Touch() { _n = 1; _items.Add(2); } }', 'Box.Touch');
  assert.equal(rInst.ok, false);
  assert.ok(rInst.not_allowed.some((w) => w.at === 'Box.Touch: _n'));
  assert.ok(rInst.not_allowed.some((w) => w.at === 'Box.Touch: _items' && w.kind === 'call:Add'));
});

test('render-writes CLI guards: 0 checked roots fails; --root-if absent extra root still enforces unused_allow when all 9 default roots are present', () => {
  const cliPath = new URL('../cli.mjs', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
  const root = tree({
    [`${S}/Roots.cs`]: [
      'public static class AIPlanReport { public static void Render() {} }',
      'public static class AIPlanner { public static void GoalFactsGather() {} public static void PlanShortGather() {} public static void EventsFactsGather() {} }',
      'public static class AIMaintenance { public static void GearFactsGather() {} }',
      'public static class AIBase { public static void StockFactsGather() {} }',
      'public static class AIVitals { public static void VitalsFactsGather() {} }',
      'public static class AIReportWorldGather { public static void WorldFactsGather() {} }',
      'public static class AIReportObsGather { public static void ObsFactsGather() {} }',
    ].join('\n'),
  });
  const emptyAllowFile = path.join(root, 'allow-empty.json');
  fs.writeFileSync(emptyAllowFile, JSON.stringify({}));
  const allowFile = path.join(root, 'allow.json');
  fs.writeFileSync(allowFile, JSON.stringify({ 'AIPlanReport.Render: _stale': 'unused entry' }));

  // 0 roots checked (--root-if No.Such only) must exit 1
  const rZero = spawnSync(process.execPath, [cliPath, 'render-writes', '--dir', root, '--allow', allowFile, '--root-if', 'No.Such'], { encoding: 'utf8' });
  assert.equal(rZero.status, 1);

  // All 9 default roots + absent --root-if No.Such passes with an empty allow list, then fails when one stale key is added
  assert.equal(DEFAULT_ROOTS.length, 9);
  const cleanArgs = [cliPath, 'render-writes', '--dir', root, '--allow', emptyAllowFile];
  for (const r of DEFAULT_ROOTS) cleanArgs.push('--root', r);
  cleanArgs.push('--root-if', 'No.Such');
  const rClean = spawnSync(process.execPath, cleanArgs, { encoding: 'utf8' });
  assert.equal(rClean.status, 0, rClean.stdout + rClean.stderr);
  assert.match(rClean.stdout, /RENDER WRITES OK/);
  assert.match(rClean.stdout, /unused allow 0/);

  const args = [cliPath, 'render-writes', '--dir', root, '--allow', allowFile];
  for (const r of DEFAULT_ROOTS) args.push('--root', r);
  args.push('--root-if', 'No.Such');
  const rUnused = spawnSync(process.execPath, args, { encoding: 'utf8' });
  assert.equal(rUnused.status, 1);
  assert.match(rUnused.stdout, /unused allow 1/);
});

test('Changing method set in cs-syntax/Program.cs matches CHANGING_NAMES in rereads.mjs', () => {
  const csPath = new URL('../cs-syntax/Program.cs', import.meta.url);
  const src = fs.readFileSync(csPath, 'utf8');
  const block = src.match(/static readonly HashSet<string> Changing = new HashSet<string>\s*\{([\s\S]*?)\};/);
  assert.ok(block, 'Changing HashSet not found in Program.cs');
  const csNames = [...block[1].matchAll(/"([A-Za-z0-9_]+)"/g)].map((m) => m[1]).sort();
  const jsNames = [...CHANGING_NAMES].sort();
  assert.deepEqual(csNames, jsNames);
});

test('render-writes-allow.json: no wildcards, valid metadata, zero stage9 defers, and entry count capped at measured total', () => {
  const allowPath = new URL('../render-writes-allow.json', import.meta.url);
  const raw = JSON.parse(fs.readFileSync(allowPath, 'utf8'));
  const parsed = parseAllowList(raw);
  assert.deepEqual(parsed.wildcard, []);
  assert.deepEqual(parsed.invalid, []);
  const stage9Defers = [...parsed.entries.entries()].filter(([, v]) => v.defer === 'stage9').map(([k]) => k);
  assert.deepEqual(stage9Defers, []);
  const supplyReads = ['AIBase.CheckEdibleEffects: raw', 'AIBase.CheckEdibleEffects: ~condition.ToString'];
  for (const key of supplyReads) assert.ok(parsed.entries.has(key), key);
  assert.equal(parsed.entries.size - supplyReads.length, 174);
});

test('dualcheck: a call on an effect→value line is not followed; an unmarked one to a changed function or a side effect fails', () => {
  const G = mkTemp('pc-stage1-git-');
  const git = (...a) => execFileSync('git', ['-C', G, ...a], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
  const P = 'S/P.cs', O = 'S/P.Old.cs';
  const put = (f, t) => { fs.mkdirSync(path.dirname(path.join(G, f)), { recursive: true }); fs.writeFileSync(path.join(G, f), t); };
  put(P, 'public static partial class P\n{\n    internal static string F(int a)\n    {\n        var s = G(a);\n        return s;\n    }\n    static string G(int a) => a.ToString();\n}\n');
  git('init', '-q'); git('add', '.'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'base');
  const old = (mark) => `public static partial class P\n{\n    // dual-old begin t1 from ${P}:F noeffect\n    internal static System.Collections.Generic.IEnumerator<string> FDualOld(int a)\n    {\n        yield return "E1";   // dual-old effect→value E1\n        var s = G(a);${mark ? '   // dual-old effect→value E1' : ''}\n        yield return "=" + s;   // dual-old effect→value end\n    }\n    // dual-old end\n}\n`;
  put(P, 'public static partial class P\n{\n    internal static string F(int a)\n    {\n        var s = G(a);\n        return s;\n    }\n    static string G(int a) => "x" + a;\n}\n');
  put(O, old(true));
  git('add', '.'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'head');
  const r = dualcheck({ repo: G, base: 'HEAD~1', head: 'HEAD', scripts: 'S', effects: ['P.G'] });
  assert.equal(r.ok, true, JSON.stringify(r.problems));
  put(O, old(false)); git('add', '.'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'unmarked');
  const bad = dualcheck({ repo: G, base: 'HEAD~2', head: 'HEAD', scripts: 'S', effects: ['P.G'] });
  assert.equal(bad.ok, false);
  assert.ok(bad.problems.some((p) => /calls functions this commit changed: P\.G/.test(p)) && bad.problems.some((p) => /calls side effects: P\.G/.test(p)), JSON.stringify(bad.problems));
});

test('first --nth: each member\'s k-th body', () => {
  const dir = (bodies) => { const d = mkTemp('pc-nth-'); bodies.forEach(([f, b]) => fs.writeFileSync(path.join(d, f), JSON.stringify(b))); return d; };
  const rep = (x) => ({ report: { me: { hp: x } }, report_old: { me: { hp: x } } });
  const A = dir([['claude-r1-1.json', { report: { me: { hp: '1' } } }], ['claude-r2-2.json', { report: { me: { hp: '2' } } }]]);
  const B = dir([['claude-r1-1.json', rep('1')], ['claude-r2-2.json', rep('2')]]);
  assert.equal(compareFirst(A, B, { nth: 1 }).ok, true); assert.equal(compareFirst(A, B, { nth: 2 }).ok, true);
  const B2 = dir([['claude-r1-1.json', rep('1')], ['claude-r2-2.json', rep('3')]]);
  assert.equal(compareFirst(A, B2, { nth: 1 }).ok, true); assert.equal(compareFirst(A, B2, { nth: 2 }).ok, false);
});
