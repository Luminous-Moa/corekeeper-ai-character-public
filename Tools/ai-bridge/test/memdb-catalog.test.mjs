// memdb-catalog.mjs (기억 통합 SQLite 단계 C, 2026-11-15; report impl-c.md): the member-scoped catalog query against the
// mod's real writer. The catalog package is made by Tools/knowledge/memcatalog.mjs from a small knowledge graph
// (kg.loadGraph of a temp data folder); the C# Core (Tools/core-tests --memdb-catalog) writes claude's grants and chests
// and imports the package through the one writer, holding the import inside its transaction until this test releases
// it. Every file is under the OS temp folder.
//  1. while the first import is held: not_ready (never "no recipe"); after it: the known recipe -> its materials ->
//     claude's own chests (two chests summed, gpt's never), possible now / by the last look / material short /
//     information short, evidence ids and sources
//  2. nothing closed shows: a recipe of an unseen station, a closed key, a name that does not exist — the same answer;
//     candidates from open kinds only; a station known by name alone opens no recipe; a monster known by name alone
//     shows no HP (kind / craft / candidates / errors)
//  3. R3 after a restart: another chest instance at a known chest's tile (not opened) -> its old contents an
//     unconfirmed alternative, not added -> information short, not "possible"
//  4. a second catalog version (another amount) held in its import: the old version's rules meanwhile; after it the new
//     rules, the grants marked with the catalog they were known under; a continuation context keeps the old boundary
//  5. not ready: a missing database, another build's catalog, a context of another generation
// Run: node test/memdb-catalog.test.mjs   (needs dotnet; the core-tests project is built first)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { MemDbReader, memDbPath } from '../memdb.mjs';
import { buildCoreTests } from './core-build.mjs';
import { MemCatalog } from '../memdb-catalog.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { writePackage } from '../../knowledge/memcatalog.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(HERE, '..', '..', '..');
const PROJ = path.join(ROOT, 'Tools', 'core-tests');
const DLL = path.join(PROJ, 'bin', 'Release', 'net10.0', 'CoreTests.dll');
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const J = (x) => JSON.stringify(x);

buildCoreTests();   // B0a: one build under a lock (core-build.mjs); none when gates.sh built it (CORE_TESTS_BUILT=1)
const runCore = (args) => spawn('dotnet', [DLL, ...args], { stdio: ['ignore', 'pipe', 'pipe'] });
const finished = (p) => new Promise((r) => { let out = ''; p.stdout.on('data', (d) => (out += d)); p.stderr.on('data', (d) => (out += d)); p.on('close', (code) => r({ code, out })); });
const until = async (f, ms = 30000) => { const t = Date.now(); while (Date.now() - t < ms) { if (f()) return true; await sleep(20); } return f(); };

// the knowledge graph: WorkBench makes CopperSword from CopperBar x2 (x3 in version B) + Wood; Torch by hand from Wood;
// SecretStation (never seen) makes GoldSword; Slime a monster with HP 180 that heals 7% of it every 5 s; tile 5:1 is TinOre
function graph(barsPerSword) {
  const n = (id, name, ko, x = {}) => [`o:${id}`, { id, name, ko, ...x }];
  return {
    version: 1, game: { steamBuildId: 777, appVersion: 'test' }, built: 'test', sources: { test: { sha256: 'x' } }, unresolved: [],
    nodes: Object.fromEntries([
      ['o:6000', { id: 6000, name: 'Player' }], n(100, 'Wood', '나무', { role: ['material'] }), n(101, 'CopperBar', '구리 주괴', { role: ['material'] }),
      n(105, 'TinOre', '주석 광석'), n(200, 'CopperSword', '구리 검', { role: ['weapon'] }), n(201, 'GoldSword', '금 검', { role: ['weapon'] }), n(300, 'Torch', '횃불'),
      n(900, 'WorkBench', '작업대', { type: 'PlaceablePrefab', role: ['placeable', 'station'] }), n(901, 'SecretStation', '비밀 작업대', { type: 'PlaceablePrefab', role: ['placeable', 'station'] }),
      n(1100, 'Chest', '상자', { type: 'PlaceablePrefab', role: ['placeable'] }), n(1300, 'Slime', '슬라임', { type: 'Creature', role: ['creature'], hp: 180, facts: { behaviour: { maxHealth: 180, healthRegenPercentPerFiveSec: 7 } } }),   // HP where the real graph has it (facts.behaviour.maxHealth -> the 체력 fact line)
      ['t:5:1', { name: '5:1' }],
    ]),
    edges: [
      ['ingredient', 'o:101', 'o:200', { n: barsPerSword }], ['ingredient', 'o:100', 'o:200', { n: 1 }], ['crafted_at', 'o:200', 'o:900', { n: 1 }],
      ['hand_craft', 'o:300', 'o:6000', { n: 1 }], ['ingredient', 'o:100', 'o:300', { n: 1 }],
      ['crafted_at', 'o:201', 'o:901', { n: 1 }], ['ingredient', 'o:101', 'o:201', { n: 5 }],
      ['tile_is', 't:5:1', 'o:105'], ['uses_loot', 'o:1300', 'l:1'], ['loot_item', 'l:1', 'o:101', { w: 1 }],
    ],
  };
}
function exportVia(tmp, name, g) {
  const data = path.join(tmp, `kg-${name}`), build = String(g.game.steamBuildId);
  fs.mkdirSync(path.join(data, build), { recursive: true });
  fs.writeFileSync(path.join(data, build, 'graph.json'), JSON.stringify(g));
  fs.writeFileSync(path.join(data, 'current.txt'), build);
  return writePackage(kg.loadGraph(data), path.join(tmp, `pkg-${name}`));   // as the bridge loads it
}

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'memdb-catalog-node-'));
const WORLD = 'w-test-0001';
const db = memDbPath(path.join(tmp, 'AIPlayers'), WORLD);
const rel = (f) => fs.existsSync(f);

try {
  const A = exportVia(tmp, 'a', graph(2)), B = exportVia(tmp, 'b', graph(3));
  const A2 = exportVia(tmp, 'a2', graph(2));
  ok(A.id.startsWith('kg-777-') && A.id !== B.id && A2.id === A.id && A2.fileSha === A.fileSha && fs.readFileSync(path.join(tmp, 'pkg-a', 'current.txt'), 'utf8').trim() === `${A.id} ${A.fileSha}`,
    `the package: id kg-<build>-<data hash> (${A.id}); the same graph exported again = the same id and bytes; another graph another id; current.txt names id and SHA-256`);

  // ---------------------------------------------------------------- 1. the first import held
  console.log('== the first import, held inside its transaction');
  const p1 = runCore(['--memdb-catalog', db, 'first', path.join(tmp, 'pkg-a')]);
  const d1 = finished(p1);
  ok(await until(() => rel(db + '.holding')), 'the C# writer holds the catalog import open (claude\'s grants and chests committed before it)');
  const reader = new MemDbReader(db, { expect: { world: WORLD } });
  const mc = new MemCatalog(reader);
  const held = mc.query({ member: 'claude', op: 'craft', target: '구리 검' });
  const heldList = mc.query({ member: 'claude', op: 'craftable' });
  ok(held.status === 'not_ready' && held.reason === 'catalog_not_ready' && heldList.status === 'not_ready' && held.scope.committed_sequence > 0,
    `while the import is held: not_ready / catalog_not_ready (not "no such recipe", not empty); the member data is there (boundary ${held.scope?.committed_sequence})`);
  fs.writeFileSync(db + '.release', '');
  const o1 = await d1;
  ok(o1.code === 0, 'the writer committed the import and stopped', o1.out.slice(-400));
  fs.rmSync(db + '.release');

  const r1 = mc.query({ member: 'claude', op: 'craft', target: '구리 검' });
  const it = r1.items?.[0], bar = it?.materials.find((m) => m.kind === 'o:101'), wood = it?.materials.find((m) => m.kind === 'o:100');
  ok(r1.status === 'ok' && r1.scope.catalog === A.id && r1.scope.catalog_build === '777' && r1.scope.member === 'claude' && r1.scope.as_of_sequence === r1.scope.committed_sequence && r1.query_id,
    `after the import: ok, scope = world / generation / member / catalog ${r1.scope?.catalog} (build 777) / sequence ${r1.scope?.committed_sequence}, a query id`);
  ok(it && it.target.kind === 'o:200' && it.at.length === 1 && it.at[0].kind === 'o:900' && it.at[0].known_via.length === 1 && it.at[0].known_via[0].type === 'seen' && it.at[0].known_via[0].event_id > 0 && it.at[0].known_via[0].grant_id > 0 && it.at[0].known_via[0].catalog_then === null,
    'the recipe at the WorkBench, known by claude\'s seen grant (grant and event id; known before any catalog was active: catalog_then null)');
  ok(bar && bar.need === 2 && bar.observed.amount === 2 && bar.observed.places.length === 2 && bar.observed.places.every((p) => p.observation_id > 0 && p.event_id > 0 && p.source === 'direct_observation' && p.complete && p.observed_utc > 0) && bar.alternatives.length === 0,
    'CopperBar: 2 needed, 1 + 1 in two chests at two tiles (independent: summed), each with observation / event id, time, complete; gpt\'s 50 never counted');
  ok(bar.verdict === 'possible_by_last_observation' && wood.verdict === 'possible_by_last_observation' && it.verdict === 'possible_by_last_observation' && bar.now === null && r1.sufficiency.bag_given === false,
    'no current bag given: "possible by the last look" (to be checked again), not "possible now"');
  const now = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', now: { bag: { CopperBar: 2, Wood: 1 }, at_utc: 1763400100 } });
  ok(now.items[0].verdict === 'possible_now' && now.items[0].materials.every((m) => m.now.source === 'current_report'), 'the current report\'s bag covers it: possible now (source current_report)');
  const two = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', amount: 2, now: { bag: {} } });
  const twoNo = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', amount: 2 });
  ok(two.items[0].verdict === 'material_short' && two.items[0].materials.find((m) => m.kind === 'o:101').need === 4 && twoNo.items[0].verdict === 'information_short',
    'two swords (4 bars, 2 known): material short with the (empty) bag given; information short without a bag (the bag could have them)');
  const big = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', amount: 26, now: { bag: {} } });
  ok(big.items[0].materials.find((m) => m.kind === 'o:101').observed.amount === 2 && big.items[0].verdict === 'material_short', 'gpt\'s chest of 50 bars is never claude\'s (52 needed, 2 known)');
  const torch = mc.query({ member: 'claude', op: 'craft', target: 'Torch' });
  ok(torch.status === 'ok' && torch.items[0].at[0].kind === 'hand' && torch.items[0].at[0].known_via[0].source === 'rule', 'a hand recipe is open to every character (source: rule)');
  const list = mc.query({ member: 'claude', op: 'craftable' });
  ok(list.status === 'ok' && J(list.items.map((x) => x.target.kind).sort()) === J(['o:200', 'o:300']), `craftable from the last-seen chests: ${list.items.map((x) => x.target.name).join(', ')}`);
  const far = mc.query({ member: 'claude', op: 'craftable', near: { x: 1000, y: 1000, r: 10 } });
  ok(far.status === 'no_record' && far.items.length === 0, 'craftable near a place with no chest recorded: no_record (not "nothing can be made")');
  const tin = mc.query({ member: 'claude', op: 'kind', target: 'TinOre' });
  ok(tin.status === 'ok' && tin.items[0].known_via[0].type === 'tile', 'a tile grant opens the tile\'s object (tile_is), with its evidence');

  // ---------------------------------------------------------------- 2. nothing closed shows
  console.log('== nothing closed shows');
  const strip = (x) => J({ ...x, query_id: undefined });
  const gold = mc.query({ member: 'claude', op: 'craft', target: 'GoldSword' }), goldKey = mc.query({ member: 'claude', op: 'craft', target: 'o:201' });
  const none = mc.query({ member: 'claude', op: 'craft', target: 'Excalibur' });
  ok(gold.status === 'not_known' && strip(gold) === strip({ ...none }) && strip(goldKey) === strip({ ...none }).replace('"Excalibur"', '"o:201"') && !J(gold).includes('o:201') && !J(gold).includes('GoldSword') && !J(gold).includes('SecretStation'),
    'a recipe of a station never seen, its closed key and a name the game does not have: the same not_known (nothing says it exists)');
  ok(gold.reason === 'kind_not_known' && none.candidates.length === 0, 'not_known without candidates outside the view');
  const cand = mc.query({ member: 'claude', op: 'craft', target: 'Copper' });
  ok(cand.status === 'not_known' && J(cand.candidates.map((c) => c.kind).sort()) === J(['o:101', 'o:200']), `an unclear name: candidates of open kinds only (${cand.candidates.map((c) => c.name).join(', ')})`);
  const sword = mc.query({ member: 'claude', op: 'craft', target: 'Sword' });
  ok(sword.status === 'ok' && sword.items[0].target.kind === 'o:200', '"Sword" is CopperSword alone: the closed GoldSword does not make it ambiguous (which would tell that it exists)');
  const wood0 = mc.query({ member: 'claude', op: 'craft', target: 'Wood' });
  ok(wood0.status === 'not_known' && wood0.reason === 'recipe_not_known' && !('closed' in wood0) && !J(wood0).includes('exists'), 'an open kind with no recipe it knows: recipe_not_known (no exists / closed count)');
  const named = mc.query({ member: 'claude', op: 'craft', target: 'GoldSword', now: { named: ['SecretStation'] } });
  const seenNow = mc.query({ member: 'claude', op: 'craft', target: 'GoldSword', now: { seen: ['SecretStation'], bag: {} } });
  ok(named.status === 'not_known' && seenNow.status === 'ok' && seenNow.items[0].at[0].known_via.some((e) => e.source === 'current_report'),
    'the station known by name alone opens no recipe; seen in the current report it does (source current_report, this request only)');
  const again = mc.query({ member: 'claude', op: 'craft', target: 'GoldSword' });
  ok(again.status === 'not_known', 'the report overlay made no grant (the next query without it: not known again)');
  const slimeNamed = mc.query({ member: 'claude', op: 'kind', target: '슬라임', now: { named: ['Slime'] } });
  const slimeCraft = mc.query({ member: 'claude', op: 'craft', target: 'Slime', now: { named: ['Slime'] } });
  const slimeCand = mc.query({ member: 'claude', op: 'kind', target: '슬', now: { named: ['Slime'] } });
  const slimeNo = mc.query({ member: 'claude', op: 'kind', target: '슬라임' });
  const all = J([slimeNamed, slimeCraft, slimeCand, slimeNo].map((x) => ({ ...x, query_id: 0, scope: 0 })));
  ok(slimeNamed.status === 'ok' && slimeNamed.items[0].facts.length === 0 && slimeNamed.items[0].seen === false && !all.includes('180') && !/"hp"|체력|HP|7%/.test(all),
    'a monster known by name alone: its name only — no HP (180) or other facts in kind, craft, candidates or the error answers');
  ok(slimeNo.status === 'not_known' && slimeCraft.reason === 'recipe_not_known', 'without the name in the report it is not known; with it, no recipe');
  const gptSlime = mc.query({ member: 'gpt', op: 'kind', target: 'Slime' });
  ok(gptSlime.status === 'ok' && gptSlime.items[0].seen === true && gptSlime.items[0].facts.some((l) => l.includes('체력') && l.includes('7%')),
    `the control: gpt has fought the Slime, so its health facts are open to gpt (${J(gptSlime.items?.[0]?.facts)}) — the check above would see a leak`);
  const gptBar = mc.query({ member: 'gpt', op: 'craft', target: 'CopperSword' });
  ok(gptBar.status === 'not_known', 'gpt never saw the WorkBench: its recipe is not known to gpt (grants are per member)');

  // ---------------------------------------------------------------- 3. R3 after a restart
  console.log('== R3: a restart, another chest instance at a known chest\'s tile');
  const o3 = await finished(runCore(['--memdb-catalog', db, 'r3']));
  ok(o3.code === 0, 'the restarted writer wrote', o3.out.slice(-300));
  const r3 = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', now: { bag: {} } });
  const bar3 = r3.items[0].materials.find((m) => m.kind === 'o:101');
  ok(bar3.observed.amount === 1 && bar3.alternatives.length === 1 && bar3.alternatives[0].amount === 1 && bar3.alternatives[0].counted === false && bar3.alternatives[0].identity === 'unconfirmed' && bar3.unknown_places === 1,
    'the tile (30,20) now holds a chest whose sameness is not confirmed and not opened: its old 1 bar is an alternative (not added); 1 counted');
  ok(bar3.verdict === 'information_short' && r3.items[0].verdict === 'information_short', 'so: information short (the alternative would decide it), not "possible", not "material short"');

  // ---------------------------------------------------------------- 4. a second catalog version
  console.log('== a second catalog version, held in its import');
  const before = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', now: { bag: { CopperBar: 3, Wood: 1 } } });
  const p4 = runCore(['--memdb-catalog', db, 'second', path.join(tmp, 'pkg-b')]);
  const d4 = finished(p4);
  ok(await until(() => rel(db + '.holding')), 'the import of version B is held');
  const mid = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', now: { bag: { CopperBar: 3, Wood: 1 } } });
  ok(mid.status === 'ok' && mid.scope.catalog === A.id && mid.items[0].materials.find((m) => m.kind === 'o:101').need === 2, 'meanwhile: the active version A answers (2 bars), never a part of B');
  fs.writeFileSync(db + '.release', '');
  const o4 = await d4;
  ok(o4.code === 0, 'B committed', o4.out.slice(-300));
  const after = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', now: { bag: { CopperBar: 3, Wood: 1 } } });
  const ev = after.items[0].at[0].known_via[0];
  ok(after.scope.catalog === B.id && after.items[0].materials.find((m) => m.kind === 'o:101').need === 3 && ev.catalog_then === null && after.scope.active_catalog_now === B.id,
    'after B: B\'s rules (3 bars); the grant it rests on says the catalog it was known under (none active then), apart from the rules used');
  const ctxQ = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', now: { bag: { CopperBar: 3, Wood: 1 } }, ctx: { generation: before.scope.generation, catalog: before.scope.catalog, committed: before.scope.committed_sequence } });
  ok(ctxQ.scope.catalog === A.id && ctxQ.scope.as_of_sequence === before.scope.committed_sequence && ctxQ.scope.active_catalog_now === B.id && ctxQ.items[0].materials.find((m) => m.kind === 'o:101').need === 2 && strip({ ...ctxQ, scope: 0 }) === strip({ ...before, scope: 0 }),
    'a continuation context of before B reads the same boundary and version A again (same answer), and says B is active now');

  // ---------------------------------------------------------------- 5. not ready
  console.log('== not ready');
  const miss = new MemCatalog(new MemDbReader(path.join(tmp, 'nothing', 'memory.sqlite'))).query({ member: 'claude', op: 'craft', target: 'CopperSword' });
  ok(miss.status === 'not_ready' && miss.reason === 'memory_missing', 'no database: not_ready (memory_missing), not an empty answer');
  const build = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', expectBuild: 999 });
  ok(build.status === 'not_ready' && build.reason === 'catalog_of_another_build', 'the bridge\'s game build differs from the catalog\'s: not_ready');
  const gen = mc.query({ member: 'claude', op: 'craft', target: 'CopperSword', ctx: { generation: 'another', committed: 1 } });
  ok(gen.status === 'not_ready' && gen.reason === 'context_changed' && gen.continuation?.requery === true, 'a context of another generation: not_ready, requery');
  let wrote = false; try { reader.db.exec("INSERT INTO members VALUES('x', 1)"); wrote = true; } catch { /* readOnly */ }
  ok(!wrote, 'the reader never writes');
  reader.close();
} finally {
  try { fs.rmSync(tmp, { recursive: true, force: true }); } catch { /* best effort */ }
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
