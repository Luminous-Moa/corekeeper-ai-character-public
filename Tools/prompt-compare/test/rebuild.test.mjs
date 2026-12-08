// rebuild.test.mjs — made-up scenes (fixture.mjs: this checkout's bridge with a fake chat, the scene record on) built again:
// the same tree gives the recorded prompt byte for byte; a tree with one letter changed is caught (its identity, and with
// identity off its first difference); report_old equal outside G and the change outside G caught; build of the old tree with
// report_old; the memory cut by id; view0's Sets; lastjoin called again per tree; dirty / commit scenes left out and the stop
// rule; the rebuild modules never reach adapters, front, judge or plan. No CLI, no LLM. Needs KG_DATA (the game graph).
import { test, before } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { pathToFileURL } from 'node:url';
import { makeScenes, REPO, G, OPEN_ORDER, KG } from '../fixture.mjs';
import { pick, makeTree, saveManifest, readJson, writeJson, bridgeDir } from '../scene.mjs';
import { check, build, buildPair, loadTree, rebuildScene, PROMPT_MODULES } from '../rebuild.mjs';
import { viewToJson, viewFromJson } from '../../ai-bridge/scene-record.mjs';

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-rebuild-'));
let F, base;
const runOf = (name, { oldTree = base, newTree = base, from = F } = {}) => {
  const run = path.join(T, name);
  pick({ scenes: from.scenes, aiplayers: from.aiplayers, kg: from.kg, out: run });
  for (const [k, src] of [['old', oldTree], ['new', newTree]]) fs.cpSync(src, path.join(run, `tree-${k}`), { recursive: true });
  saveManifest(run, { g: G });
  return run;
};
const sceneFile = (run, re) => path.join(run, 'scenes', fs.readdirSync(path.join(run, 'scenes')).find((f) => re.test(f)));
const edit = (file, fn) => { const o = readJson(file); fn(o); writeJson(file, o); };

before(async () => {
  assert.ok(fs.existsSync(path.join(KG, 'current.txt')), `the game graph is needed (KG_DATA): ${KG}`);
  F = await makeScenes(path.join(T, 'fx'));
  base = path.join(T, 'tree-base');
  makeTree({ dest: base, fromDir: REPO });
});

test('the same tree gives every recorded prompt byte for byte', async () => {
  assert.equal(F.count, 6);
  const r = await check(runOf('same'), { tree: 'new' });
  assert.equal(r.kg.ok, true);
  assert.equal(r.left_out, 0, JSON.stringify(r.rows.filter((x) => x.left_out)));
  assert.equal(r.same, 6, JSON.stringify(r.rows.filter((x) => !x.same).map((x) => x.first_diff)));
  assert.equal(r.ok, true);
});

test('a tree with one letter changed: its tree hash leaves the scenes out; with identity off the first difference', async () => {
  const changed = path.join(T, 'tree-changed');
  fs.cpSync(base, changed, { recursive: true });
  const bf = path.join(bridgeDir(changed), 'brief.md'), t = fs.readFileSync(bf, 'utf8');
  const i = t.indexOf('다.');
  fs.writeFileSync(bf, `${t.slice(0, i)}다!${t.slice(i + 2)}`);
  const run = runOf('changed', { newTree: changed });
  const a = await check(run, { tree: 'new' });
  assert.equal(a.left_out, 6); assert.ok(a.rows.every((x) => /tree hash/.test(x.left_out))); assert.ok(a.stop);
  const b = await check(run, { tree: 'new', identity: false });
  assert.equal(b.same, 0);
  for (const x of b.rows) { assert.ok(x.first_diff, x.id); assert.match(x.first_diff.rebuilt, /다!/); assert.doesNotMatch(x.first_diff.recorded.slice(0, x.first_diff.rebuilt.indexOf('다!') + 2), /다!/); }
});

test('report_old: equal outside G (the made-up stage G = me.gear, hp_note); a field outside G changed is caught; time words masked', async () => {
  const run = runOf('dual');
  const r = await check(run, { tree: 'new' });
  const c14 = r.rows.find((x) => /claude-r14/.test(x.id)), g14 = r.rows.find((x) => /gpt-r14/.test(x.id));
  assert.deepEqual(c14.dual.fields, ['hp_note', 'me.gear']); assert.deepEqual(c14.dual.outside_g, []);
  assert.equal(g14.dual.same, true, 'only a time word differs');
  edit(sceneFile(run, /claude-r14/), (sc) => { sc.body.report_old.trigger = 'other'; });
  const r2 = await check(run, { tree: 'new' });
  assert.deepEqual(r2.rows.find((x) => /claude-r14/.test(x.id)).dual.outside_g, ['trigger']);
  assert.equal(r2.ok, false);
});

test('build: the same tree pair gives the same prompts but where report_old differs; the old tree builds with report_old', async () => {
  const run = runOf('build');
  await check(run, { tree: 'new' });
  await check(run, { tree: 'old' });
  const made = await build(run);
  for (const m of made) assert.equal(m.same, !m.report_old, m.id);
  const id = made.find((m) => /claude-r14/.test(m.id)).id;
  const o = fs.readFileSync(path.join(run, 'prompts', id, 'old.txt'), 'utf8'), n = fs.readFileSync(path.join(run, 'prompts', id, 'new.txt'), 'utf8');
  assert.match(o, /성한 곡괭이/); assert.doesNotMatch(n, /성한 곡괭이/);
});

test('build with a test new tree (one brief line changed, its scenes recorded by it): every scene differs in that one line only', async () => {
  const t2 = path.join(T, 'tree-briefline');
  fs.cpSync(base, t2, { recursive: true });
  const bf = path.join(bridgeDir(t2), 'brief.md'), lines = fs.readFileSync(bf, 'utf8').split('\n');
  const k = lines.findIndex((l) => /^- /.test(l) && l.length > 20);
  lines[k] = `${lines[k]} (시험 줄)`;
  fs.writeFileSync(bf, lines.join('\n'));
  const F2 = await makeScenes(path.join(T, 'fx-briefline'), { fromDir: t2 });
  const run = runOf('briefline', { newTree: t2, from: F2 });
  assert.equal((await check(run, { tree: 'new' })).ok, true);
  await check(run, { tree: 'old', scenesRun: runOf('briefline-prior') });   // tree-old checked on scenes it recorded (an earlier run)
  const made = await build(run);
  for (const m of made.filter((x) => !x.report_old)) {
    const A = fs.readFileSync(path.join(run, 'prompts', m.id, 'old.txt'), 'utf8').split('\n'), B = fs.readFileSync(path.join(run, 'prompts', m.id, 'new.txt'), 'utf8').split('\n');
    const onlyB = B.filter((l) => !A.includes(l)), onlyA = A.filter((l) => !B.includes(l));
    assert.deepEqual(onlyB, [lines[k]], m.id); assert.equal(onlyA.length, 1, m.id);
  }
});

test('the memory is cut by id: a scene cut earlier sees no record after its lastId (rows, meta)', async () => {
  const run = runOf('cut');
  const f = sceneFile(run, /claude-r12/);
  edit(f, (sc) => { sc.mem_cut.lastId -= 5; sc.mem_cut.count -= 5; });
  const sc = readJson(f), t = await loadTree(path.join(run, 'tree-new'), F.kg);
  const r = await rebuildScene(t, run, path.basename(f, '.json'), sc, 'new');
  assert.deepEqual(r.cut, { count: sc.mem_cut.count, lastId: sc.mem_cut.lastId, ok: true });
  const ev = fs.readFileSync(path.join(run, 'cut', path.basename(f, '.json'), sc.world, sc.member, 'events.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l).id);
  assert.ok(ev.every((x) => x <= sc.mem_cut.lastId) && ev.length === sc.mem_cut.count);
  const c = await check(run, { tree: 'new' });
  assert.notEqual(c.rows.find((x) => /claude-r12/.test(x.id)).same, undefined, 'the cut scene is still rebuilt');
});

test('view0: Sets survive JSON in their order', () => {
  const v = { open: new Set(['o:3', 'o:1', 'o:2']), stations: new Set(), recipes: new Set(['r:9']), drops: [['o:1', 'o:2']], seen: new Set(['o:1']) };
  const back = viewFromJson(JSON.parse(JSON.stringify(viewToJson(v))));
  for (const k of ['open', 'stations', 'recipes', 'seen']) { assert.ok(back[k] instanceof Set); assert.deepEqual([...back[k]], [...v[k]]); }
  assert.deepEqual(back.drops, v.drops);
  assert.equal(JSON.stringify(new Set([1])), '{}', 'why the tag is needed');
});

test('lastjoin is called again per tree with that tree\'s report, never taken from the scene', async () => {
  const run = runOf('lastjoin');
  const f = sceneFile(run, /gpt-r12/);
  edit(f, (sc) => { sc.blocks.lastjoin = 'XXX-KEPT-BLOCK'; sc.body.report_old = { ...structuredClone(sc.body.report), host_orders_open: [{ id: 9, text: OPEN_ORDER, state: '따름' }] }; });
  await check(run, { tree: 'new', g: [...G, 'host_orders_open'] });   // the made-up stage changes host_orders_open too
  await check(run, { tree: 'old', g: [...G, 'host_orders_open'] });
  await build(run);
  const id = path.basename(f, '.json');
  const o = fs.readFileSync(path.join(run, 'prompts', id, 'old.txt'), 'utf8'), n = fs.readFileSync(path.join(run, 'prompts', id, 'new.txt'), 'utf8');
  assert.match(n, /지난 접속에서 못 끝낸 호스트 지시/); assert.doesNotMatch(o, /지난 접속에서 못 끝낸 호스트 지시/, 'the old report has the order again: no block');
  assert.doesNotMatch(n + o, /XXX-KEPT-BLOCK/);
});

test('scenes left out: dirty, another bridge; more than 10% left out stops', async () => {
  const run = runOf('leftout');
  edit(sceneFile(run, /claude-r12/), (sc) => { sc.bridge.dirty = true; });
  edit(sceneFile(run, /claude-r13/), (sc) => { sc.bridge.treeHash = 'b'.repeat(16); });
  const r = await check(run, { tree: 'new' });
  assert.equal(r.rows.find((x) => /claude-r12/.test(x.id)).left_out, 'dirty');
  assert.match(r.rows.find((x) => /claude-r13/.test(x.id)).left_out, /tree hash bbbbbbbbbbbbbbbb is not the tree's/);
  assert.equal(r.left_out, 2); assert.match(r.stop, /left out 33\.3% > 10%/); assert.equal(r.ok, false);
});

test('a game graph of another build stops the check', async () => {
  const run = runOf('kg');
  edit(sceneFile(run, /claude-r12/), (sc) => { sc.bridge.steamBuildId = 1; });
  const r = await check(run, { tree: 'new' });
  assert.equal(r.stop, 'kg'); assert.equal(r.kg.mismatched.length, 1);
});

test('the rebuild modules never import adapters, front, judge or plan', () => {
  const tree = path.join(T, 'tree-base');
  const script = `import { registerHooks } from 'node:module';
const seen = []; registerHooks({ resolve(s, c, n) { const r = n(s, c); seen.push(r.url); return r; } });
const { loadTree } = await import(${JSON.stringify(pathToFileURL(path.resolve('Tools/prompt-compare/rebuild.mjs')).href)});
await loadTree(${JSON.stringify(tree)}, ${JSON.stringify(F.kg)});
console.log(JSON.stringify(seen.filter((u) => u.startsWith('file:')).map((u) => u.split('/').slice(-2).join('/'))));`;
  fs.writeFileSync(path.join(T, 'graph.mjs'), script);   // a file, not -e: kg.mjs reads process.argv[1]
  const seen = JSON.parse(execFileSync(process.execPath, [path.join(T, 'graph.mjs')], { cwd: REPO, encoding: 'utf8' }).trim().split('\n').at(-1));
  assert.ok(seen.length >= PROMPT_MODULES.length, seen.join(','));
  const bad = seen.filter((u) => /adapters|\/front\.mjs|judge|\/plan\.mjs|ai-chatroom|nonspeech|role-check|fail-recheck/.test(u));
  assert.deepEqual(bad, []);
});

test('the same-moment check is byte for byte: a time word outside G is caught; only same_moment_false fields are masked', async () => {
  const run = runOf('dualtime');
  const f = sceneFile(run, /gpt-r14/);
  edit(f, (sc) => { delete sc.body.same_moment_false; });
  const a = (await check(run, { tree: 'new' })).rows.find((x) => /gpt-r14/.test(x.id));
  assert.ok(a.dual.outside_g.some((p) => /^experience\.recent\[\d+\]$/.test(p)), JSON.stringify(a.dual));
  edit(f, (sc) => { sc.body.same_moment_false = ['experience.recent']; });
  const b = (await check(run, { tree: 'new' })).rows.find((x) => /gpt-r14/.test(x.id));
  assert.equal(b.dual.same, true, JSON.stringify(b.dual));
});

test('a scene whose rebuild differs from its dump is left out; build makes only the kept scenes; a stopped check refuses build', async () => {
  const run = runOf('kept');
  // twelve scenes (each twice) so that one left out stays under 10%
  const man = readJson(path.join(run, 'manifest.json'));
  for (const id of man.scenes) fs.copyFileSync(path.join(run, 'scenes', `${id}.json`), path.join(run, 'scenes', `${id}-b.json`));
  saveManifest(run, { scenes: [...man.scenes, ...man.scenes.map((id) => `${id}-b`)].sort() });
  const bad = sceneFile(run, /claude-r12\.json$/);
  edit(bad, (sc) => { sc.out.turn += ' '; });
  const r = await check(run, { tree: 'new' });
  await check(run, { tree: 'old' });
  const row = r.rows.find((x) => x.id === path.basename(bad, '.json'));
  assert.match(row.left_out || '', /rebuilt ≠ dump/); assert.equal(r.left_out, 1); assert.equal(r.stop, null); assert.equal(r.ok, true);
  const kept = readJson(path.join(run, 'checked-new.json'));
  assert.equal(kept.ids.length, 11); assert.ok(!kept.ids.includes(row.id));
  const made = await build(run);
  assert.equal(made.length, 11); assert.ok(!fs.existsSync(path.join(run, 'prompts', row.id)));
  edit(sceneFile(run, /claude-r13\.json$/), (sc) => { sc.out.brief += ' '; });
  edit(sceneFile(run, /gpt-r12\.json$/), (sc) => { sc.out.brief += ' '; });
  const r2 = await check(run, { tree: 'new' });
  assert.ok(r2.stop); await assert.rejects(build(run), /check/);
});

test('identity by the bridge and knowledge trees, not the repository commit (an earlier run\'s scenes on the stage-before tree)', async () => {
  const run = runOf('gittree');
  saveManifest(run, { trees: { new: { commit: 'a'.repeat(40), gitTree: { bridge: 't-bridge', knowledge: 't-know' } } } });
  edit(sceneFile(run, /claude-r12/), (sc) => { sc.bridge = { ...sc.bridge, commit: 'b'.repeat(40), treeHash: 'x', gitTree: { bridge: 't-bridge', knowledge: 't-know' } }; });
  edit(sceneFile(run, /claude-r13/), (sc) => { sc.bridge = { ...sc.bridge, commit: 'a'.repeat(40), treeHash: 'x', gitTree: { bridge: 't-other', knowledge: 't-know' } }; });
  const r = await check(run, { tree: 'new' });
  assert.equal(r.rows.find((x) => /claude-r12/.test(x.id)).left_out, undefined, 'another commit, the same trees: kept');
  assert.match(r.rows.find((x) => /claude-r13/.test(x.id)).left_out, /tree/, 'the same commit name, another bridge tree: left out');
});

test('a database-path scene (memSqlRead on) is cut by the file index and rebuilt byte for byte', async () => {
  const { makeDbScenes } = await import('../fixture.mjs');
  assert.equal(typeof makeDbScenes, 'function', 'fixture.mjs makeDbScenes');
  const D = await makeDbScenes(path.join(T, 'fxdb'));
  const run = path.join(T, 'db');
  pick({ scenes: D.scenes, aiplayers: D.aiplayers, kg: D.kg, out: run });
  fs.cpSync(base, path.join(run, 'tree-new'), { recursive: true });
  const sc = readJson(path.join(run, 'scenes', fs.readdirSync(path.join(run, 'scenes'))[0]));
  assert.equal(sc.select_in.memSrc, 'db'); assert.ok(sc.mem_cut.file, 'the file index count and last id kept beside the database ones');
  const r = await check(run, { tree: 'new' });
  assert.equal(r.same, D.count, JSON.stringify(r.rows.map((x) => x.left_out || x.first_diff?.part)));
});

test('a scene whose report_old differs outside G is left out and never built; past the 10% rule build refuses', async () => {
  const run = runOf('outsideg');
  const man = readJson(path.join(run, 'manifest.json'));
  for (const id of man.scenes) fs.copyFileSync(path.join(run, 'scenes', `${id}.json`), path.join(run, 'scenes', `${id}-b.json`));
  saveManifest(run, { scenes: [...man.scenes, ...man.scenes.map((id) => `${id}-b`)].sort() });
  const bad = sceneFile(run, /gpt-r14\.json$/);
  edit(bad, (sc) => { delete sc.body.same_moment_false; });
  const r = await check(run, { tree: 'new' });
  await check(run, { tree: 'old' });
  const row = r.rows.find((x) => x.id === path.basename(bad, '.json'));
  assert.match(row.left_out || '', /outside G/); assert.equal(r.left_out, 1); assert.equal(r.stop, null);
  const made = await build(run);
  assert.equal(made.length, 11); assert.ok(!made.some((m) => m.id === row.id));
  edit(sceneFile(run, /gpt-r14-b\.json$/), (sc) => { delete sc.body.same_moment_false; });
  edit(sceneFile(run, /claude-r14\.json$/), (sc) => { sc.body.report_old.trigger = 'other'; });
  const r2 = await check(run, { tree: 'new' });
  assert.ok(r2.stop, 'three of twelve left out'); await assert.rejects(build(run), /check/);
});

test('build refuses a check record of another tree-new', async () => {
  const run = runOf('keptother');
  await check(run, { tree: 'new' });
  const bf = path.join(bridgeDir(path.join(run, 'tree-new')), 'brief.md');
  fs.writeFileSync(bf, fs.readFileSync(bf, 'utf8') + '\n(trees changed after the check)\n');
  await assert.rejects(build(run), /tree/);
});

test('build needs the last check of tree-new and of tree-old, both ok, on the trees there now', async () => {
  const run = runOf('bothchecks');
  await check(run, { tree: 'new' });
  await assert.rejects(build(run), /old/, 'no check of tree-old');
  await check(run, { tree: 'old' });
  assert.equal((await build(run)).length, 6);
  // a tree-old nobody checked (one brief line gone): refused; its own check stops, and still refused
  const bf = path.join(bridgeDir(path.join(run, 'tree-old')), 'brief.md'), lines = fs.readFileSync(bf, 'utf8').split('\n');
  fs.writeFileSync(bf, lines.filter((l, i) => i !== lines.findIndex((x) => /^- trigger:/.test(x))).join('\n'));
  await assert.rejects(build(run), /tree-old/);
  const r = await check(run, { tree: 'old' });
  assert.ok(r.stop); await assert.rejects(build(run), /old/);
});

test('a check that stops (another game graph) overwrites its record: build refuses', async () => {
  const run = runOf('kgrecord');
  await check(run, { tree: 'new' }); await check(run, { tree: 'old' });
  for (const f of fs.readdirSync(path.join(run, 'scenes'))) edit(path.join(run, 'scenes', f), (sc) => { sc.bridge.kgCurrent = 'another'; });
  assert.equal((await check(run, { tree: 'new' })).stop, 'kg');
  await assert.rejects(build(run), /kg/);
});

test('a change in tree-new Tools/knowledge after the check: build refuses', async () => {
  const run = runOf('knowchange');
  await check(run, { tree: 'new' }); await check(run, { tree: 'old' });
  fs.appendFileSync(path.join(run, 'tree-new', 'Tools', 'knowledge', 'kg.mjs'), '\n// changed\n');
  await assert.rejects(build(run), /tree-new/);
});

test('build compares the records with the game graph, G and the scene files there now', async () => {
  const run = runOf('recordnow');
  await check(run, { tree: 'new' }); await check(run, { tree: 'old' });
  const man = readJson(path.join(run, 'manifest.json'));
  // (가) the game graph moved to another build after the checks
  const K = path.join(T, 'kg-other'); fs.mkdirSync(path.join(K, '99999999'), { recursive: true });
  fs.writeFileSync(path.join(K, 'current.txt'), '99999999'); fs.writeFileSync(path.join(K, '99999999', 'graph.json'), JSON.stringify({ game: { steamBuildId: 99999999 } }));
  saveManifest(run, { kg: K });
  await assert.rejects(build(run), /game graph/);
  saveManifest(run, { kg: man.kg });
  // (나) G narrowed after the checks
  saveManifest(run, { g: ['hp_note'] });
  await assert.rejects(build(run), /G/);
  saveManifest(run, { g: man.g });
  // a scene file changed after the checks
  edit(sceneFile(run, /claude-r12/), (sc) => { sc.out.turn += ' '; });
  await assert.rejects(build(run), /scene/);
});

test('a check killed half way leaves a running record: build refuses; a refused build leaves no prompts', async () => {
  const run = runOf('killed');
  await check(run, { tree: 'new' }); await check(run, { tree: 'old' });
  assert.equal((await build(run)).length, 6);
  const { spawn } = await import('node:child_process');
  const child = spawn(process.execPath, [path.join(REPO, 'Tools', 'prompt-compare', 'cli.mjs'), 'check', '--run', run, '--tree', 'new'], { stdio: 'ignore', env: { ...process.env, KG_DATA: KG } });
  const rec = path.join(run, 'checked-new.json');
  for (let i = 0; i < 400 && readJson(rec).stop !== 'running'; i++) await new Promise((r) => setTimeout(r, 25));
  const gone = child.exitCode !== null || child.signalCode !== null ? Promise.resolve() : new Promise((r) => child.on('exit', r));
  child.kill('SIGKILL'); await gone;
  assert.equal(readJson(rec).stop, 'running', 'the record a killed check leaves');
  await assert.rejects(build(run), /running/);
  assert.ok(!fs.existsSync(path.join(run, 'prompts')), 'a refused build removed the prompts of the build before');
});

test('check --tree mid --no-identity allows buildPair even when tree-mid differs from dump, and form old uses goal_facts_old', async () => {
  const mid = path.join(T, 'tree-mid-diff');
  fs.cpSync(base, mid, { recursive: true });
  const bf = path.join(bridgeDir(mid), 'brief.md');
  fs.writeFileSync(bf, fs.readFileSync(bf, 'utf8') + '\n(mid tree diff)\n');
  const run = runOf('midpair');
  fs.cpSync(mid, path.join(run, 'tree-mid'), { recursive: true });
  await check(run, { tree: 'new' });
  await check(run, { tree: 'old' });
  const rm = await check(run, { tree: 'mid', identity: false });
  assert.equal(rm.ok, true, JSON.stringify(rm.stop));
  assert.equal(rm.left_out, 0);
  const made = await buildPair(run, '1-2');
  assert.equal(made.length, 6);
  const t = await loadTree(path.join(run, 'tree-old'), F.kg);
  let seenGoal = null;
  const spy = { ...t, asm: { assemble: (o, si) => { seenGoal = si.goalFacts; return t.asm.assemble(o, si); } } };
  const f = sceneFile(run, /claude-r12/), sc = readJson(f);
  sc.body.goal_facts = { v: 2 }; sc.body.goal_facts_old = { v: 1 };
  await rebuildScene(spy, run, path.basename(f, '.json'), sc, 'old');
  assert.deepEqual(seenGoal, { v: 1 });
});

test('form mid uses body.report_mid when present and falls back to body.report; buildPair uses report_mid on mid side', async () => {
  const run = runOf('reportmid');
  fs.cpSync(base, path.join(run, 'tree-mid'), { recursive: true });
  const f = sceneFile(run, /claude-r14/);
  edit(f, (sc) => {
    const midReport = structuredClone(sc.body.report);
    midReport.hp_note = '중간 보고 표식';
    sc.body.report_mid = midReport;
    sc.body.stock = { v: 2, scopes: {} };
    sc.body.stock_old = { v: 1, scopes: {} };
  });
  const t = await loadTree(path.join(run, 'tree-mid'), F.kg);
  const sc = readJson(f), id = path.basename(f, '.json');
  let seenStock = null;
  const spy = { ...t, asm: { assemble: (o, si) => { seenStock = si.stock; return t.asm.assemble(o, si); } } };
  const rMid = await rebuildScene(spy, run, id, sc, 'mid');
  assert.equal(rMid.report.hp_note, '중간 보고 표식');
  assert.equal(seenStock.v, 2);
  const rOld = await rebuildScene(spy, run, id, sc, 'old');
  assert.equal(seenStock.v, 1);
  assert.notEqual(rOld.report.hp_note, '중간 보고 표식');
  const scNoMid = structuredClone(sc);
  delete scNoMid.body.report_mid;
  const rFallback = await rebuildScene(t, run, id, scNoMid, 'mid');
  assert.equal(rFallback.report.hp_note, scNoMid.body.report.hp_note);

  await check(run, { tree: 'new' });
  await check(run, { tree: 'old' });
  await check(run, { tree: 'mid', identity: false });
  await buildPair(run, 'base-1');
  await buildPair(run, '1-2');
  const b1New = fs.readFileSync(path.join(run, 'prompts-base-1', id, 'new.txt'), 'utf8');
  const b1Old = fs.readFileSync(path.join(run, 'prompts-base-1', id, 'old.txt'), 'utf8');
  const p12Old = fs.readFileSync(path.join(run, 'prompts-1-2', id, 'old.txt'), 'utf8');
  const p12New = fs.readFileSync(path.join(run, 'prompts-1-2', id, 'new.txt'), 'utf8');
  assert.match(b1New, /중간 보고 표식/);
  assert.doesNotMatch(b1Old, /중간 보고 표식/);
  assert.match(p12Old, /중간 보고 표식/);
  assert.doesNotMatch(p12New, /중간 보고 표식/);
});

test('sceneOf and rebuildScene preserve non-empty resultChain block byte for byte', async () => {
  const { sceneOf } = await import('../../ai-bridge/scene-record.mjs');
  const { assemble } = await import('../../ai-bridge/assemble.mjs');
  const chainText = '끝난 농사 막힘 결과와 이어진 호스트 말 사슬:\n- 지난 막힘 1건';
  const report = { trigger: 'goal_stalled', me: { hp: '100/100', hunger: 80 }, goal_now: { text: '없음' } };
  const t = await loadTree(base, null);
  const brief = t.tpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '$1').split('{{name}}').join('Claude');
  const assembled = assemble(
    { selector: null, body: { report_id: 77, goal_rev: 3, report }, brief, index: '', searchNote: '', lasting: '', resultChain: chainText, blocks: { pf: '', front: '', lastjoin: '', failCarried: '' } },
    { pk: 'w/claude', report, view: null, name: 'Claude', hostName: '', recall: false, mem: null, nowSec: 1700000000 },
  );
  const sc = sceneOf(
    {
      body: { world: 'w', report_id: 77, goal_rev: 3, report },
      recvAt: 1700000000000,
      member: 'claude',
      name: 'Claude',
      ctx: null,
      joinEnd: false,
      memTime: false,
      memoryIndex: false,
      select: { on: false, error: undefined, switches: null, recall: false, hostName: '', log: null },
      blocks: { index: '', pf: '', front: '', lastjoin: '', lastjoinIn: null, failCarried: '', searchNote: '', lasting: '', resultChain: chainText },
      out: { brief: assembled.brief, turn: assembled.turn, sys_hash: 'deadbeef' },
    },
    { commit: null, treeHash: '0'.repeat(16), dirty: false },
  );
  assert.equal(sc.blocks.resultChain, chainText);
  const rebuilt = await rebuildScene(t, T, 'rc-test', sc, 'new');
  assert.equal(rebuilt.brief, sc.out.brief);
  assert.equal(rebuilt.turn, sc.out.turn);
  assert.match(rebuilt.turn, /끝난 농사 막힘 결과와 이어진 호스트 말 사슬/);
});

test('plan.mjs createPlan forwards failRecheck.resultChain into sceneRecord.write blocks.resultChain', async () => {
  const { createPlan } = await import('../../ai-bridge/plan.mjs');
  const chainText = '끝난 농사 막힘 결과와 이어진 호스트 말 사슬:\n- 지난 막힘 1건';
  const worldId = fs.readdirSync(F.aiplayers).find((d) => /^[0-9a-f]{32}$/.test(d));
  assert.ok(worldId, 'fixture aiplayers must contain a 32-hex world folder');
  let written = null;
  const plan = createPlan({
    MEMBERS: { claude: { name: 'Claude', cli: 'claude', model: 'claude-sonnet-5-5' } },
    cfg: { aiPlayers: F.aiplayers, prefetchTtlMin: 5, recall: false, memoryIndex: false },
    call: async () => ({ ok: true, model: 'claude-sonnet-5-5', text: JSON.stringify({ decision: 'keep', why: 'ok' }), ms: 1 }),
    game: null,
    briefFor: () => '고정 안내',
    busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 0 }) },
    log: () => {},
    recallLog: () => {},
    lat: { add: () => {} },
    p90Sec: () => 10,
    DEADLINE_SEC: 60,
    failRecheck: {
      on: () => true,
      carried: () => '',
      resultChain: () => chainText,
      run: async () => null,
    },
    sceneRecord: {
      on: () => true,
      write: (payload) => { written = payload; },
    },
  });
  const body = {
    world: worldId,
    member: 'claude',
    report_id: 91,
    goal_rev: 1,
    report: { trigger: 'goal_stalled', me: { hp: '100/100', hunger: 80 }, goal_now: { text: '없음' } },
  };
  await plan(body, 1700000000000);
  assert.equal(written?.blocks?.resultChain, chainText);
});
