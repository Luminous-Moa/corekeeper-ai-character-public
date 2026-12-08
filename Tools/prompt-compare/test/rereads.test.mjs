// rereads.test.mjs — every anchor of rereads.json is found in this checkout; an item whose anchors are gone stops counting;
// the lines a stage's diff adds with a text search are found (bridge and C#) and must be sorted by a person.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { readerOf, checkAnchors, counts, newLines, sortNew, loadList } from '../rereads.mjs';
import { REPO } from '../fixture.mjs';

test('every anchor of rereads.json is in this checkout (absent items named)', () => {
  const a = checkAnchors(readerOf({ root: REPO }));
  assert.deepEqual(a.missing, []);
  assert.ok(a.checked > 200, `${a.checked} anchors`);
  for (const id of a.absent) assert.ok(loadList().bridge.concat(loadList().csharp, loadList().effects).find((x) => x.id === id)?.why, `${id} says why it is absent`);
  const c = counts(readerOf({ root: REPO }));
  for (const id of ['R30', 'M1']) assert.ok(c.c.ids.includes(id), `${id} present in bridge counts`);
  for (const id of ['C2', 'C12', 'C21', 'C22', 'C23']) assert.ok(c.d.ids.includes(id), `${id} present in csharp counts`);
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
  const G = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-rereads-'));
  const git = (...a) => execFileSync('git', ['-C', G, ...a], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
  fs.mkdirSync(path.join(G, 'Tools', 'ai-bridge'), { recursive: true }); fs.mkdirSync(path.join(G, 'Assets'), { recursive: true });
  fs.writeFileSync(path.join(G, 'Tools', 'ai-bridge', 'a.mjs'), 'export const a = 1;\n');
  fs.writeFileSync(path.join(G, 'Assets', 'B.cs'), 'class B {\n  int F() { return 1; }\n}\n');
  git('init', '-q'); git('add', '.'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'base');
  fs.mkdirSync(path.join(G, 'Tools', 'ai-bridge', 'llm'), { recursive: true });
  fs.mkdirSync(path.join(G, 'Tools', 'ai-bridge', 'test'), { recursive: true });
  fs.writeFileSync(path.join(G, 'Tools', 'ai-bridge', 'a.mjs'), 'export const a = 1;\nconst m = s.match(/(\\d+)개/);\n// x.test(y) in a comment\n');
  fs.writeFileSync(path.join(G, 'Tools', 'ai-bridge', 'llm', 'call.mjs'), 'export const f = (s) => s.match(/foo/);\n');
  fs.writeFileSync(path.join(G, 'Tools', 'ai-bridge', 'test', 'a.test.mjs'), 'const t = "x".match(/x/);\n');
  fs.writeFileSync(path.join(G, 'Assets', 'B.cs'), 'class B {\n  int F() { return 1; }\n  bool G(string s) => s.StartsWith("지난 단계 ");\n  const string K = "x";\n}\n');
  git('add', '.'); git('-c', 'user.name=t', '-c', 'user.email=t@t', 'commit', '-qm', 'head');
  const lines = newLines({ repo: G, base: 'HEAD~1', head: 'HEAD' });
  assert.deepEqual(lines.map((l) => `${l.file}:${l.line} ${l.korean}`), ['Assets/B.cs:3 true', 'Tools/ai-bridge/a.mjs:2 true']);
  assert.ok(!lines.some((l) => l.file.includes('/llm/') || l.file.includes('/test/')), 'llm/ and test/ excluded from newLines');
  assert.equal(sortNew(lines).ok, false);
  const sorted = sortNew(lines, { [lines[0].key]: 'reread', [lines[1].key]: 'not: the measuring of a test' });
  assert.equal(sorted.ok, true); assert.equal(sorted.rereads.length, 1);
  const lineFree = sortNew(lines, { [`${lines[0].file} ${lines[0].text}`]: 'reread', [`${lines[1].file} ${lines[1].text}`]: 'not: line-free key' });
  assert.equal(lineFree.ok, true); assert.equal(lineFree.rereads.length, 1);
});
