// dualcheck.test.mjs — cs-syntax on an interpolated string with braces and on the calls it cannot follow; dualcheck and
// delcheck on made-up commits: moved only = pass, one letter changed = fail, a function below changed = fail, a capture
// calling a side effect = fail, an old state read outside the marks = fail, the delete commit removing only marked lines =
// pass and one more line = fail. Builds cs-syntax (dotnet) once.
import { test, before } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { syntaxOf, dualcheck, delcheck, buildCs } from '../dualcheck.mjs';

const S = 'Assets/AIPlayerSpike/Scripts';
const PLANNER = `public static partial class AIPlanner
{
    static string RenderGear(int a)
    {
        var s = $"x{a}y{{z}}{(a > 1 ? "}" : "{")}";
        return Helper(a) + s;
    }
    static string Helper(int a) { OnDone?.Invoke(a); var l = list.Select(Map); return a.ToString() + AIBrain.PrepNote; }
    static string Other() { return "o"; }
}
`;
const OLD = (body = 'var s = $"x{a}y{{z}}{(a > 1 ? "}" : "{")}";') => `public static partial class AIPlanner
{
    // dual-old begin g1 from ${S}/AIPlanner.cs:RenderGear
    static string RenderGearOld(int a)
        {
            ${body}
        return Helper(a) + s;
    }
    // dual-old end
}
`;
const NEWPLANNER = PLANNER.replace('return Helper(a) + s;', 'return "new " + s;').replace('static string Other()', 'static string _lastDecision; // dual-old\n    static string Other()');
let G;
const git = (...a) => execFileSync('git', ['-C', G, ...a], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
const commit = (files, msg) => { for (const [f, t] of Object.entries(files)) { const p = path.join(G, S, f); if (t == null) fs.rmSync(p); else { fs.mkdirSync(path.dirname(p), { recursive: true }); fs.writeFileSync(p, t); } } git('add', '-A'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', msg); return git('rev-parse', 'HEAD').trim(); };
const at = (rev, fn) => { git('checkout', '-q', rev); return fn(); };
let base, good;

before(() => {
  buildCs();
  G = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-dual-'));
  git('init', '-q');
  base = commit({ 'AIPlanner.cs': PLANNER }, 'base');
  good = commit({ 'AIPlanner.cs': NEWPLANNER, 'AIReportDual.cs': OLD() }, 'dual render');
});

test('cs-syntax: the function with an interpolated string keeps its bounds; the calls it cannot follow are listed', () => {
  const m = syntaxOf({ 'p.cs': PLANNER })['p.cs'];
  const r = m.find((x) => x.name === 'RenderGear'), h = m.find((x) => x.name === 'Helper');
  assert.deepEqual([r.start, r.end, r.bodyStart, r.bodyEnd], [3, 7, 4, 7]);
  assert.deepEqual(r.calls.map((c) => c.name), ['Helper']);
  assert.deepEqual(h.unresolved.map((u) => `${u.kind} ${u.text}`).sort(), ['conditional OnDone?.Invoke', 'group Map', 'member a.ToString', 'member list.Select', 'property AIBrain.PrepNote'].sort());
  assert.equal(syntaxOf({ 'q.cs': OLD() })['q.cs'][0].hash, r.hash, 'the moved body: the same hash (white space aside)');
});

test('dualcheck: moved only passes; the unfollowed calls of its closure are listed', () => {
  const r = dualcheck({ repo: G, base, head: good });
  assert.equal(r.ok, true, r.problems.join('\n'));
  assert.equal(r.moves[0].same, true);
  assert.ok(r.moves[0].unresolved.list.some((u) => u.kind === 'property' && u.text === 'AIBrain.PrepNote'));
});

test('dualcheck: one letter changed in the moved body fails', () => {
  const head = commit({ 'AIReportDual.cs': OLD('var s = $"x{a}Y{{z}}{(a > 1 ? "}" : "{")}";') }, 'changed');
  const r = dualcheck({ repo: G, base, head });
  assert.equal(r.ok, false); assert.match(r.problems.join(' '), /not the moved body/);
  git('reset', '-q', '--hard', good);
});

test('dualcheck: a function below the moved one changed by the same commit fails, unless named', () => {
  const head = commit({ 'AIPlanner.cs': NEWPLANNER.replace('return a.ToString() +', 'return a.ToString() + "!" +') }, 'helper changed');
  const r = dualcheck({ repo: G, base, head });
  assert.equal(r.ok, false); assert.deepEqual(r.moves[0].closure_changed, ['AIPlanner.Helper']);
  assert.equal(dualcheck({ repo: G, base, head, allow: ['AIPlanner.Helper'] }).ok, true);
  git('reset', '-q', '--hard', good);
});

test('dualcheck: a capture calling a side effect fails; reading a value passes', () => {
  const cap = (line) => `public static partial class AIPlanner\n{\n    // dual-old capture begin c1\n    static int Cap() { ${line} }\n    // dual-old end\n}\n`;
  const bad = commit({ 'AIReportCapture.cs': cap('return AISmelt.InView(1).Count;') }, 'capture bad');
  const r = dualcheck({ repo: G, base, head: bad, effects: ['AISmelt.InView', 'S._gatherFood'] });
  assert.equal(r.ok, false); assert.deepEqual(r.captures[0].effects, ['AISmelt.InView']);
  const ok = commit({ 'AIReportCapture.cs': cap('return S._gatherFood;') }, 'capture reads');
  assert.equal(dualcheck({ repo: G, base, head: ok, effects: ['AISmelt.InView', 'S._gatherFood'] }).ok, true);
  git('reset', '-q', '--hard', good);
});

test('dualcheck: an old state read outside the marks fails', () => {
  const head = commit({ 'AIPlanner.cs': NEWPLANNER.replace('return "new " + s;', 'return "new " + s + _lastDecision;') }, 'state read');
  const r = dualcheck({ repo: G, base, head, states: ['_lastDecision'] });
  assert.equal(r.ok, false); assert.equal(r.state_reads[0].line, 6);
  assert.equal(dualcheck({ repo: G, base, head: good, states: ['_lastDecision'] }).ok, true);
  git('reset', '-q', '--hard', good);
});

test('delcheck: removing only the marked lines (and the dual file) passes; one more line fails', () => {
  const del = commit({ 'AIReportDual.cs': null, 'AIPlanner.cs': NEWPLANNER.replace('    static string _lastDecision; // dual-old\n', '') }, 'delete');
  assert.equal(delcheck({ repo: G, head: good, del }).ok, true);
  git('reset', '-q', '--hard', good);
  const del2 = commit({ 'AIReportDual.cs': null, 'AIPlanner.cs': NEWPLANNER.replace('    static string _lastDecision; // dual-old\n', '').replace('    static string Other() { return "o"; }\n', '') }, 'delete more');
  const r = delcheck({ repo: G, head: good, del: del2 });
  assert.equal(r.ok, false); assert.match(r.problems[0], /removed outside the marks: static string Other/);
  git('reset', '-q', '--hard', good);
  const del3 = commit({ 'AIReportDual.cs': null, 'AIPlanner.cs': NEWPLANNER.replace('    static string _lastDecision; // dual-old\n', '    static int added;\n') }, 'delete adds');
  assert.equal(delcheck({ repo: G, head: good, del: del3 }).ok, false);
});

test('cs-syntax: white space inside a string literal is part of the body hash; overloads are told apart', () => {
  const m = syntaxOf({ 'a.cs': 'class A {\n  string F() { return "a  b"; }\n  int G(int x) { return x; }\n  int G(string x) { return 1; }\n}\n', 'b.cs': 'class A {\n    string F()   {  return "a b";  }\n}\n' });
  const fa = m['a.cs'].find((x) => x.name === 'F'), fb = m['b.cs'].find((x) => x.name === 'F');
  assert.notEqual(fa.hash, fb.hash, 'two spaces in the text are not one');
  const gs = m['a.cs'].filter((x) => x.name === 'G');
  assert.notEqual(gs[0].sig, gs[1].sig);
  const same = syntaxOf({ 'c.cs': 'class A {\n    string F()   {\n      return "a  b";\n  }\n}\n' })['c.cs'][0];
  assert.equal(same.hash, fa.hash, 'white space between tokens still does not count');
});

// a state mark with its reason after a colon ('// dual-old: why') is a marked line too
test('regionsOf: // dual-old and // dual-old: why are marked lines', async () => {
  const { regionsOf } = await import('../dualcheck.mjs');
  const r = regionsOf('int a; // dual-old\nint b; // dual-old: what only the old render reads\nint c; // dual-older\nint d;');
  assert.deepEqual(r.marked.map((x) => x.line), [1, 2]);
});
