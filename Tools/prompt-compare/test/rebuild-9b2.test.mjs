// rebuild-9b2.test.mjs — per-side rebuild and uncomparable-scene separation tests (build --stage 9b2).
// Verifies widened_at_memory on/off, empty/off index, new furnace item widening view/index on the new side only
// (zero leakage into old side), original-side out.brief/out.turn/sys_hash reproduction first, v3/v4 world_facts
// per-version isolation, and separation + reason/count reporting for missing pairs, cut mismatches, and
// report-dependent front/pf blocks without mutating original scene files.
import { test, before } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import crypto from 'node:crypto';
import path from 'node:path';
import { mkTemp } from '../../test-tmp.mjs';
import { execFileSync } from 'node:child_process';
import { pathToFileURL } from 'node:url';
import { makeScenes, REPO, G, KG, NOW, W } from '../fixture.mjs';
import { goalFrom } from '../../ai-bridge/test/goal-fixture.mjs';
import { pick, makeTree, saveManifest, readJson, writeJson, bridgeDir, frozenBlocksOf } from '../scene.mjs';
import { build9b2, loadTree, rebuildScene, promptText } from '../rebuild.mjs';

const T = mkTemp('pc-rebuild-9b2-');
const CLI = path.join(REPO, 'Tools', 'prompt-compare', 'cli.mjs');
let F, base;

const shaFile = (f) => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');
const runOf = (name, { oldTree = base, newTree = base, from = F } = {}) => {
  const run = path.join(T, name);
  fs.rmSync(run, { recursive: true, force: true });
  pick({ scenes: from.scenes, aiplayers: from.aiplayers, kg: from.kg, out: run });
  for (const [k, src] of [['old', oldTree], ['new', newTree]]) fs.cpSync(src, path.join(run, `tree-${k}`), { recursive: true });
  saveManifest(run, { g: G });
  return run;
};
const sceneFile = (run, re) => path.join(run, 'scenes', fs.readdirSync(path.join(run, 'scenes')).find((f) => re.test(f)));
const edit = (file, fn) => { const o = readJson(file); fn(o); writeJson(file, o); };
const cli = (args) => {
  try { return { status: 0, out: JSON.parse(execFileSync(process.execPath, [CLI, ...args], { encoding: 'utf8', env: { ...process.env, KG_DATA: KG } })) }; }
  catch (e) { let out = null; try { out = JSON.parse(String(e.stdout || '')); } catch { out = null; } return { status: e.status, out }; }
};
const bodiesFrom = (name, scenesDir, { skip = null, mutate = null } = {}) => {
  const d = path.join(T, name);
  fs.rmSync(d, { recursive: true, force: true });
  fs.mkdirSync(d, { recursive: true });
  let n = 0;
  for (const f of fs.readdirSync(scenesDir).filter((x) => x.endsWith('.json')).sort()) {
    if (skip && skip.test(f)) continue;
    const sc = readJson(path.join(scenesDir, f));
    const body = structuredClone(sc.body);
    if (mutate) mutate(f, body, sc);
    fs.writeFileSync(path.join(d, `${sc.member}-r${sc.report_id}-${++n}.json`), JSON.stringify(body));
  }
  return d;
};

// Re-record a scene's out.{brief,turn,sys_hash} and blocks.index from a tree using rebuildIndex so the scene is a valid
// recorded snapshot of that tree + body.
async function reRecordScene(treeDir, run, file, { rebuildIndex = true } = {}) {
  const sc = readJson(file);
  const id = path.basename(file, '.json');
  const t = await loadTree(treeDir, F.kg);
  const rb = await rebuildScene(t, run, id, sc, 'new', { rebuildIndex });
  sc.blocks.index = rb.index;
  sc.out = { ...sc.out, brief: rb.brief, turn: rb.turn, sys_hash: rb.sys_hash };
  writeJson(file, sc);
  return { sc, rb };
}

before(async () => {
  assert.ok(fs.existsSync(path.join(KG, 'current.txt')), `the game graph is needed (KG_DATA): ${KG}`);
  F = await makeScenes(path.join(T, 'fx'));
  base = path.join(T, 'tree-base');
  makeTree({ dest: base, fromDir: REPO });
});

test('widened_at_memory ON with new furnace item widens view and index on new side only; zero leakage into old side; original scenes untouched', async () => {
  const run = runOf('widen-furnace');
  const f = sceneFile(run, /claude-r12/);
  const id = path.basename(f, '.json');
  const origScene = readJson(f);

  // Old body (A): baseline without ScarletBar in smelt_stations, and empty world_facts.smelt.stations
  const bodyA = structuredClone(origScene.body);
  bodyA.report.state.world.smelt_stations = ['station:Furnace@1,1: 비어 있음'];
  bodyA.world_facts = { ...structuredClone(bodyA.world_facts), v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [], usable: {} } };
  bodyA.gear_facts = {
    v: 2,
    hand: { item: 'WoodMiningPick', slot: 0, wear: 'usable', broken: false, worn: false },
    worn: [],
    usable_picks: 1,
    broken_bag_slots: [],
    has_damaged_gear: false,
    alert: { has: false, trigger: '', items: [] },
    repair_station: { known: false, x: 0, y: 0, in_bag: false, in_base: false },
    maintain_options: { shown: false, count: 0 },
    maintenance: { has_pending: false, pending_kind: '', has_salvage: false, has_repair: false },
    shortages: null,
    first_repair: { shown: false, field: '' },
  };

  // New body (B): furnace now holds unseen ScarletBar + TinOre, with matching world_facts & worn ScarletHelm in gear_facts
  const bodyB = structuredClone(bodyA);
  bodyB.report.state.world.smelt_stations = ['station:Furnace@1,1: 출력 ScarletBar×3, 제련 중 TinOre→TinBar×2'];
  bodyB.world_facts = {
    ...structuredClone(bodyA.world_facts),
    v: 5,
    smelt: {
      has_alert: false,
      has_overlap: false,
      has_deferred: false,
      stations: [{ key: 'station:Furnace@1,1', pending_item: 'TinBar', pending: 2, out_item: 'ScarletBar', out_now: 3, left_s: 30, done_est: false, stalled: false }],
      usable: { ScarletBar: [3, 0], TinBar: [0, 2] },
    },
    cook: { has_output: true },
  };
  bodyB.gear_facts = {
    ...structuredClone(bodyA.gear_facts),
    has_damaged_gear: true,
    worn: ['WoodHelm'],
  };

  // Record the scene as produced by the NEW side (so its frozen blocks.index carries the widened new view!)
  edit(f, (sc) => {
    sc.body = structuredClone(bodyB);
    sc.select_in.widened_at_memory = true;
    sc.select_in.memoryIndex = true;
    sc.flags = { frozen_report_dependent: ['index'] };
  });
  await reRecordScene(path.join(run, 'tree-new'), run, f);

  // Snapshot original scene bytes to verify immutability
  const sceneFiles = fs.readdirSync(path.join(run, 'scenes')).map((x) => path.join(run, 'scenes', x));
  const beforeHashes = Object.fromEntries(sceneFiles.map((p) => [p, shaFile(p)]));

  const dirA = bodiesFrom('wf-a', path.join(run, 'scenes'), {
    mutate: (fn, b) => { if (/claude-r12/.test(fn)) Object.assign(b, structuredClone(bodyA)); },
  });
  const dirB = bodiesFrom('wf-b', path.join(run, 'scenes'));

  const res = await build9b2(run, { a: dirA, b: dirB });
  assert.equal(res.ok, true, JSON.stringify({ stop: res.stop, uncomparable: res.uncomparable_scenes }));

  const row = res.rows.find((x) => x.id === id);
  assert.equal(row.comparable, true, JSON.stringify(row));
  assert.equal(row.origin_verified, true);
  assert.equal(row.scene_side, 'b');
  assert.equal(row.index_same, false, 'new furnace item must widen new index without widening old index');
  assert.ok(row.view_counts.new.open > row.view_counts.old.open, `expected new.open (${row.view_counts.new.open}) > old.open (${row.view_counts.old.open})`);

  const oldTxt = fs.readFileSync(path.join(run, 'prompts-9b2', id, 'old.txt'), 'utf8');
  const newTxt = fs.readFileSync(path.join(run, 'prompts-9b2', id, 'new.txt'), 'utf8');
  assert.match(newTxt, new RegExp(`열린 물체 ${row.view_counts.new.open}`));
  assert.match(oldTxt, new RegExp(`열린 물체 ${row.view_counts.old.open}`));
  assert.doesNotMatch(oldTxt, new RegExp(`열린 물체 ${row.view_counts.new.open}`), 'old prompt must not inherit new widened index count');
  assert.match(newTxt, /진홍 바/, 'new prompt shows the new furnace item');
  assert.doesNotMatch(oldTxt, /ScarletBar|진홍 바/, 'old prompt must not contain new furnace item');
  assert.ok(newTxt.includes('  - cook:') && Array.isArray(row.brief_chunks.new) && !row.brief_chunks.new.includes('b.do.cook'), 'b.do.cook stays fixed in new brief');
  assert.ok(oldTxt.includes('  - cook:') && Array.isArray(row.brief_chunks.old) && !row.brief_chunks.old.includes('b.do.cook'), 'b.do.cook stays fixed in old brief');
  assert.deepEqual(row.flags, { frozen_report_dependent: ['index'] }, 'original flags preserved without erasing');

  // Original scene files on disk must be byte-for-byte untouched
  for (const p of sceneFiles) assert.equal(shaFile(p), beforeHashes[p], `scene file mutated: ${p}`);

  // Also verify rebuildScene(form='old') uses world_facts_old and gear_facts_old directly
  const scDual = readJson(f);
  scDual.body = { ...structuredClone(bodyB), report_old: structuredClone(bodyA.report), world_facts_old: structuredClone(bodyA.world_facts), gear_facts_old: structuredClone(bodyA.gear_facts) };
  const t = await loadTree(path.join(run, 'tree-old'), F.kg);
  let seenWorld = null, seenGear = null;
  const spy = { ...t, asm: { assemble: (o, si) => { seenWorld = si.worldFacts; seenGear = si.gearFacts; return t.asm.assemble(o, si); } } };
  const rbOld = await rebuildScene(spy, run, id, scDual, 'old', { rebuildIndex: true });
  assert.equal(seenWorld.cook.has_output, false);
  assert.equal(seenGear.has_damaged_gear, false);
  assert.equal(rbOld.view.open.size, row.view_counts.old.open);
  const rbNew = await rebuildScene(spy, run, id, scDual, 'new', { rebuildIndex: true });
  assert.equal(seenWorld.cook.has_output, true, 'new side sees cook.has_output=true without leaking into old');
  assert.equal(rbNew.view.open.size, row.view_counts.new.open);
});

test('widened_at_memory OFF, empty/off memoryIndex, dbSince/memTime/LINKS/baseChests parity', async () => {
  const run = runOf('widen-off-index-off');

  // 1) widened_at_memory = false, memoryIndex = true, dbSince set: new furnace item must NOT widen view or index
  const f1 = sceneFile(run, /claude-r12/);
  const id1 = path.basename(f1, '.json');
  edit(f1, (sc) => {
    sc.select_in.widened_at_memory = false;
    sc.select_in.memoryIndex = true;
    sc.select_in.dbSince = NOW - 3600;
    sc.select_in.memTime = true;
    sc.select_in.links = { spatial: false, text: false, heard: false };
    sc.flags = { frozen_report_dependent: [] };
  });
  await reRecordScene(path.join(run, 'tree-new'), run, f1);

  // 2) memoryIndex = false (index off): rebuilt index must stay empty even with mem_state present
  const f2 = sceneFile(run, /claude-r14/);
  const id2 = path.basename(f2, '.json');
  edit(f2, (sc) => {
    sc.select_in.memoryIndex = false;
    sc.select_in.widened_at_memory = true;
    sc.blocks.index = '';
    sc.flags = { frozen_report_dependent: [] };
  });
  await reRecordScene(path.join(run, 'tree-new'), run, f2);

  // Give claude-r12 a new furnace item ONLY in bodyA so A vs B reports differ, while widened_at_memory=false keeps view=view0
  const dirA = bodiesFrom('woff-a', path.join(run, 'scenes'), {
    mutate: (fn, b) => {
      if (/claude-r12/.test(fn)) b.report.state.world.smelt_stations = ['station:Furnace@1,1: 출력 ScarletBar×5'];
    },
  });
  const dirB = bodiesFrom('woff-b', path.join(run, 'scenes'));

  const res = await build9b2(run, { a: dirA, b: dirB });
  assert.equal(res.ok, true, JSON.stringify(res.uncomparable_scenes));

  const r1 = res.rows.find((x) => x.id === id1);
  assert.equal(r1.comparable, true, JSON.stringify(r1));
  assert.equal(r1.view_counts.old.open, r1.view_counts.new.open, 'widened_at_memory=false keeps view at view0 on both sides');
  assert.equal(r1.index_same, true, 'widened_at_memory=false keeps index identical despite new furnace item');
  const txt1Old = fs.readFileSync(path.join(run, 'prompts-9b2', id1, 'old.txt'), 'utf8');
  assert.match(txt1Old, /기억 DB의 겪은 일은 /, 'dbSince preserved in rebuilt index');

  const r2 = res.rows.find((x) => x.id === id2);
  assert.equal(r2.comparable, true, JSON.stringify(r2));
  assert.equal(r2.index_same, true);
  const txt2Old = fs.readFileSync(path.join(run, 'prompts-9b2', id2, 'old.txt'), 'utf8');
  const txt2New = fs.readFileSync(path.join(run, 'prompts-9b2', id2, 'new.txt'), 'utf8');
  assert.doesNotMatch(txt2Old, /memory_index \(/, 'off memoryIndex stays empty on old side');
  assert.doesNotMatch(txt2New, /memory_index \(/, 'off memoryIndex stays empty on new side');

  // Verify baseChests is wired into ctx per side from each side's stock
  const t = await loadTree(path.join(run, 'tree-new'), F.kg);
  const sc1 = readJson(f1);
  let capturedBaseChests = null;
  const spy = { ...t, mem: { ...t.mem, memoryIndex: (ctx) => { capturedBaseChests = ctx.baseChests; return t.mem.memoryIndex(ctx); } } };
  sc1.body.stock = { ...structuredClone(sc1.body.stock), chests: [{ key: 'chest@5,-3', id: 'InventoryChest', x: 5, y: -3, base: 'main' }, { key: 'chest@9,9', id: 'InventoryChest', x: 9, y: 9, base: '' }] };
  await rebuildScene(spy, run, id1, sc1, 'new', { rebuildIndex: true });
  assert.ok(capturedBaseChests instanceof Set && capturedBaseChests.has('5,-3') && !capturedBaseChests.has('9,9'), 'baseChests populated from side stock');
});

test('original side out.brief/out.turn/sys_hash reproduction is verified first; mismatches are separated and 0 comparable fails CLI', async () => {
  const run = runOf('origin-check');
  const fTurn = sceneFile(run, /claude-r12/);
  const fBrief = sceneFile(run, /claude-r14/);
  const fHash = sceneFile(run, /gpt-r12/);

  edit(fTurn, (sc) => { sc.out.turn += 'X'; });
  edit(fBrief, (sc) => { sc.out.brief += 'Y'; });
  edit(fHash, (sc) => { sc.out.sys_hash = sc.out.sys_hash === '00000000' ? '00000001' : '00000000'; });

  const dirA = bodiesFrom('org-a', path.join(run, 'scenes'));
  const dirB = bodiesFrom('org-b', path.join(run, 'scenes'));

  const res = await build9b2(run, { a: dirA, b: dirB });
  // gpt-r13 (no mem_state, no pf) is still valid & comparable; 3 origin mismatches + 2 pf scenes are separated
  assert.equal(res.compared, 1);
  assert.equal(res.uncomparable_by_reason.origin_mismatch, 3);

  const rTurn = res.rows.find((x) => /claude-r12/.test(x.id));
  const rBrief = res.rows.find((x) => /claude-r14/.test(x.id));
  const rHash = res.rows.find((x) => /gpt-r12/.test(x.id));
  assert.equal(rTurn.comparable, false); assert.equal(rTurn.reason, 'origin_mismatch'); assert.equal(rTurn.first_diff.part, 'turn');
  assert.equal(rBrief.comparable, false); assert.equal(rBrief.reason, 'origin_mismatch'); assert.equal(rBrief.first_diff.part, 'brief');
  assert.equal(rHash.comparable, false); assert.equal(rHash.reason, 'origin_mismatch'); assert.equal(rHash.first_diff.part, 'sys_hash');
  for (const r of [rTurn, rBrief, rHash]) {
    assert.equal(fs.existsSync(path.join(run, 'prompts-9b2', r.id)), false, `origin mismatch ${r.id} must not be written to prompts-9b2`);
  }

  // Tamper the last comparable scene (gpt-r13) too -> 0 comparable scenes -> CLI must exit 1
  edit(sceneFile(run, /gpt-r13/), (sc) => { sc.out.turn += 'Z'; });
  const cliFail = cli(['build', '--stage', '9b2', '--run', run, '--a', dirA, '--b', dirB]);
  assert.equal(cliFail.status, 1);
  assert.equal(cliFail.out.ok, false);
  assert.equal(cliFail.out.compared, 0);
  assert.equal(cliFail.out.uncomparable_by_reason.origin_mismatch, 4);
});

test('v3 and v4 world_facts per-version isolation: real baseline commit 0b1faee2b + independent plan capture vs current v4', async () => {
  // Extract the real baseline commit 0b1faee2b (v3 world_facts) and capture a scene independently via its own plan.mjs
  const treeV3 = path.join(T, 'tree-v3-0b1faee2b');
  const v3Info = makeTree({ dest: treeV3, repo: REPO, commit: '0b1faee2b' });
  const B3 = bridgeDir(treeV3);
  const imp3 = (f) => import(pathToFileURL(path.join(B3, f)).href);
  const [{ createPlan }, { createSelector }, { createSceneRecord }, ms3, mq3] = await Promise.all(
    ['plan.mjs', 'select.mjs', 'scene-record.mjs', 'memstore.mjs', 'memquery.mjs'].map(imp3),
  );
  const game3 = ms3.loadGame(F.kg);
  assert.ok(game3, 'v3 tree loads real game graph');

  const capDir = path.join(T, 'v3-cap');
  fs.rmSync(capDir, { recursive: true, force: true });
  const capAi = path.join(capDir, 'AIPlayers'), capLogs = path.join(capDir, 'logs');
  fs.cpSync(F.aiplayers, capAi, { recursive: true });
  fs.mkdirSync(capLogs, { recursive: true });

  const tpl3 = fs.readFileSync(path.join(B3, 'brief.md'), 'utf8');
  const briefRaw3 = mq3.withTimeHelp(
    tpl3.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, ''),
    '- when ago_min:',
  );
  const rec3 = createSceneRecord({ logsDir: capLogs, cfg: { sceneRecord: true }, here: B3, gameDir: F.kg, game: game3, gitCmd: path.join(capDir, 'no-git'), warn: () => {} });
  const writes = [];
  const origWrite = rec3.write;
  rec3.write = (o) => { const p = origWrite(o); writes.push(p); return p; };
  let capturedBrief = null, capturedTurn = null;
  const fakeChat = async (_member, brief, turn) => {
    capturedBrief = brief;
    capturedTurn = turn;
    return { ok: true, text: JSON.stringify({ decision: 'keep' }), ms: 5, detail: '', usage: { input: 1, output: 1 } };
  };
  const plan3 = createPlan({
    MEMBERS: { claude: { cli: 'claude', name: 'Claude' } },
    cfg: { prefetchTtlMin: 1e9, aiPlayers: capAi, memoryIndex: true, recall: true, recallBudget: {} },
    SEATS: {}, VIA_CLI: {},
    call: fakeChat, FAKE_CHAT: fakeChat, adapters: null, game: game3, briefFor: () => 'BRIEF', busy: new Set(),
    preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) },
    log: () => {}, recallLog: () => {}, lat: { claude: [] }, p90Sec: () => 10, DEADLINE_SEC: 1e9,
    selector: createSelector({ game: game3, briefRaw: briefRaw3, cfg: {}, logsDir: capLogs }),
    memTime: true, lastJoin: { on: () => true, maxGapHours: () => 1e6 }, sceneRecord: rec3,
  });

  // Construct a multi-line craft plan needing CopperBar across two recipes (CopperHelm + CopperSword)
  const sampleScene = readJson(path.join(F.scenes, fs.readdirSync(F.scenes).find((x) => /claude-r12/.test(x))));
  const makeSmeltBody = (baseBody, v) => {
    const b = structuredClone(baseBody);
    b.report_unix = NOW;
    if (v === 3) {
      const r4 = baseBody.report;
      const w4 = r4.state?.world || {};
      const b4 = r4.state?.body || {};
      const wk4 = r4.state?.work || {};
      b.report = {
        trigger: r4.wake?.trigger || 'periodic',
        me: { ...(b4.me || { hp: '100/100', hunger: 80 }), bag: {} },
        goal_now: wk4.goal_now || { text: '없음' },
        can_do: w4.can_do || {},
        chests: w4.chests || [],
        team: w4.team || {},
        places: [...(w4.places || []), 'station:CopperAnvil@4,1 제작대, 4칸'],
        plan: {
          now: 'craft CopperHelm 1',
          next: ['craft CopperSword 1'],
        },
        smelt_stations: ['station:Furnace@1,1: 출력 CopperBar×4, 제련 중 CopperOre→CopperBar×2'],
      };
      b.goal_facts = {
        v: 5,
        now: { do: 'craft', item: 'CopperHelm', count: 1, mode: '', slot: -1 },
        last: null,
        plan_now: { do: 'craft', item: 'CopperHelm' },
        plan: [{ do: 'craft', item: 'CopperSword', count: 1, count_is: '', mode: '', slot: -1, at: 'next' }],
        stopped: null,
        recent_first: null,
        last_decision: null,
        latest_order_id: 0,
        orders: [],
      };
      b.events_facts = { v: 1, events: [], chat: [] };
    } else {
      b.report.state.body.me.bag = {};
      b.report.state.world.places = [...(b.report.state.world.places || []), 'station:CopperAnvil@4,1 제작대, 4칸'];
      b.report.state.work.plan = {
        now: 'craft CopperHelm 1',
        next: ['craft CopperSword 1'],
      };
      b.goal_facts = goalFrom(b.report);
      b.report.state.world.smelt_stations = ['station:Furnace@1,1: 출력 CopperBar×4, 제련 중 CopperOre→CopperBar×2'];
    }
    b.stock = { v: 2, scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 0, items: {}, unseen: [], noway: [] } }, outside_lines: [], stations: [], chests: [] };
    b.world_facts = {
      v,
      smelt: {
        has_alert: false,
        has_overlap: false,
        has_deferred: false,
        stations: v >= 4
          ? [
            { key: 'station:Furnace@1,1', pending_item: 'CopperBar', pending: 2, out_item: 'CopperBar', out_now: 4, left_s: 20, done_est: false, stalled: false },
            { key: 'station:Furnace@5,-2', unknown: true },
          ]
          : [{ key: 'station:Furnace@1,1', pending_item: 'CopperBar', pending: 2, out_item: 'CopperBar', out_now: 4, left_s: 20, done_est: false, stalled: false }],
        ...(v >= 4 ? { usable: { CopperBar: [1, 1] } } : {}),
      },
      cook: { has_output: false },
      food: { hunger: 80 },
      farm: { has_work: false },
      experience: { recent: [] },
    };
    return b;
  };

  const bodyV3 = makeSmeltBody(sampleScene.body, 3);
  const bodyV5 = makeSmeltBody(sampleScene.body, 5);

  // Independently run real bc3672e56 plan.mjs to record the v3 scene (never calling rebuildScene)
  await plan3(structuredClone(bodyV3), NOW * 1000);
  await Promise.all(writes);
  assert.ok(typeof capturedBrief === 'string' && typeof capturedTurn === 'string', 'independent v3 capture produced brief & turn');

  const run = path.join(T, 'v3-v4-real');
  fs.rmSync(run, { recursive: true, force: true });
  pick({ scenes: rec3.dir, aiplayers: capAi, kg: F.kg, out: run });
  fs.cpSync(treeV3, path.join(run, 'tree-old'), { recursive: true });
  fs.cpSync(base, path.join(run, 'tree-new'), { recursive: true });
  saveManifest(run, { g: G, trees: { old: { commit: v3Info.commit }, new: { commit: null } } });

  const id = fs.readdirSync(path.join(run, 'scenes')).find((x) => x.endsWith('.json')).slice(0, -5);
  const dirA = path.join(T, 'v34-real-a');
  const dirB = path.join(T, 'v34-real-b');
  fs.rmSync(dirA, { recursive: true, force: true });
  fs.rmSync(dirB, { recursive: true, force: true });
  fs.mkdirSync(dirA, { recursive: true });
  fs.mkdirSync(dirB, { recursive: true });
  fs.writeFileSync(path.join(dirA, `claude-r${bodyV3.report_id}-1.json`), JSON.stringify(bodyV3));
  fs.writeFileSync(path.join(dirB, `claude-r${bodyV5.report_id}-1.json`), JSON.stringify(bodyV5));

  const res = await build9b2(run, { a: dirA, b: dirB, identity: true });
  const row = res.rows.find((x) => x.id === id);
  assert.equal(row.comparable, true, JSON.stringify(row));
  assert.equal(row.scene_side, 'a', 'originating side must be identified as real bc3672e56 tree-old (v3)');
  assert.equal(row.origin_verified, true);
  assert.deepEqual(row.world_facts_v, { old: 3, new: 5 });
  assert.equal(row.turn_same, false);

  const oldTxt = fs.readFileSync(path.join(run, 'prompts-9b2', id, 'old.txt'), 'utf8');
  const newTxt = fs.readFileSync(path.join(run, 'prompts-9b2', id, 'new.txt'), 'utf8');
  assert.equal(oldTxt, promptText(capturedBrief, capturedTurn), 'old.txt must match independent bc3672e56 capture byte for byte');
  // Real bc3672e56 keeps v3 total contract (4+2 total deducted); current v5 reads usable [1,1] + unknown row and refuses numeric shortage
  assert.match(oldTxt, /제련 중 2\(약 20초 뒤\), 시설 출력 4\(꺼내면 됨\) → 모자람 \d+\(시설 안 몫까지 합친 값/, 'real bc3672e56 side keeps v3 total readout');
  assert.doesNotMatch(oldTxt, /중 너 |칸 미확인/, 'real bc3672e56 side must never emit v4/v5 usable or unknown furnace wording');
  assert.match(newTxt, /상자 합 0\(남의 몫 포함\), 확인한 시설 출력 4 중 너 1, 제련 예정 2 중 너 1, 화로 1곳 칸 미확인 → 총부족 확정 못 함/, 'new side reads v5 usable [1,1] + unknown furnace independently');
  assert.doesNotMatch(newTxt, /(?:구리 주괴|CopperBar)[^\n]*→ 모자람 \d+/, 'new side must not confirm numeric shortage when unknown furnace exists');

  // Cross-version negative check: real v3 input given to v5 tree (or v5 to real bc3672e56 tree) must NOT be converted
  const tOld = await loadTree(path.join(run, 'tree-old'), F.kg);
  const tNew = await loadTree(path.join(run, 'tree-new'), F.kg);
  const v3OnV5 = tNew.sel.readSideBundle(bodyV3, bodyV3.report);
  const v5OnV3 = tOld.sel.readSideBundle(bodyV5, bodyV5.report);
  assert.equal(v3OnV5.world.known, false, 'v5 tree must reject v3 world_facts rather than converting');
  assert.match(v3OnV5.world.warning, /v 3 \(reads v 5\)/);
  assert.equal(v5OnV3.world.known, false, 'real bc3672e56 v3 tree must reject v5 world_facts rather than downgrading');
  assert.match(v5OnV3.world.warning, /v 5 \(reads v 3\)/);
});

test('incomplete pairs, cut mismatch, and report-dependent front/pf are separated with reasons and counts; dual-scene mode and CLI flags work', async () => {
  const run = runOf('uncomp');
  // Clone scenes to cover every separation reason in one run:
  //   claude-r12: comparable clean scene
  //   claude-r13: fixture scene with blocks.pf + widened_at_memory=true -> pf_report_dependent
  //   claude-r14: edit to add blocks.front (and clear flags to prove flag-erasure cannot bypass separation!) -> front_report_dependent
  //   gpt-r12: edit mem_cut.count so cut fails -> cut_mismatch
  //   gpt-r14: fixture scene with blocks.pf + add blocks.front -> front_pf_report_dependent
  //   gpt-r13: skip in B -> missing_pair (no body in B)
  // Plus add a 7th scene (claude-r99) whose body matches neither A nor B -> scene_body_not_in_pair
  const fFront = sceneFile(run, /claude-r14/);
  const fCut = sceneFile(run, /gpt-r12/);
  const fBoth = sceneFile(run, /gpt-r14/);
  const fClean = sceneFile(run, /claude-r12/);

  edit(fFront, (sc) => {
    sc.blocks.front = '기억 앞단 블록(보고 의존)';
    sc.flags = { frozen_report_dependent: [] }; // deliberately empty flag: must still be caught!
  });
  await reRecordScene(path.join(run, 'tree-new'), run, fFront);

  edit(fBoth, (sc) => {
    sc.blocks.front = '기억 앞단 + pf';
  });
  await reRecordScene(path.join(run, 'tree-new'), run, fBoth);

  edit(fCut, (sc) => {
    sc.mem_cut.count += 99;
  });

  // Add 7th scene claude-r99 with mismatched body vs A/B
  const sc99 = readJson(fClean);
  sc99.report_id = 99;
  sc99.body.report_id = 99;
  const id99 = path.basename(fClean, '.json').replace(/-r12$/, '-r99');
  const f99 = path.join(run, 'scenes', `${id99}.json`);
  writeJson(f99, sc99);
  await reRecordScene(path.join(run, 'tree-new'), run, f99);
  const man = readJson(path.join(run, 'manifest.json'));
  saveManifest(run, { scenes: [...man.scenes, id99].sort() });

  const dirA = bodiesFrom('uncomp-a', path.join(run, 'scenes'), {
    mutate: (fn, b) => { if (/-r99\.json$/.test(fn)) b.report.trigger = 'other_a'; },
  });
  const dirB = bodiesFrom('uncomp-b', path.join(run, 'scenes'), {
    skip: /gpt-r13/,
    mutate: (fn, b) => { if (/-r99\.json$/.test(fn)) b.report.trigger = 'other_b'; },
  });

  // Snapshot all scene files before running CLI
  const sceneFiles = fs.readdirSync(path.join(run, 'scenes')).map((x) => path.join(run, 'scenes', x));
  const beforeHashes = Object.fromEntries(sceneFiles.map((p) => [p, shaFile(p)]));

  const cliOk = cli(['build', '--stage', '9b2', '--run', run, '--a', dirA, '--b', dirB]);
  assert.equal(cliOk.status, 0, JSON.stringify(cliOk.out));
  const res = readJson(path.join(run, 'build-9b2.json'));
  assert.equal(res.ok, true);
  assert.equal(res.scenes, 7);
  assert.equal(res.compared, 1);
  assert.equal(res.uncomparable, 6);
  assert.equal(res.compared + res.uncomparable, res.scenes);
  assert.deepEqual(res.uncomparable_by_reason, {
    pf_report_dependent: 1,
    front_report_dependent: 1,
    front_pf_report_dependent: 1,
    cut_mismatch: 1,
    missing_pair: 1,
    scene_body_not_in_pair: 1,
  });
  assert.equal(res.uncomparable_reason_hits.front_report_dependent, 2);
  assert.equal(res.uncomparable_reason_hits.pf_report_dependent, 2);

  // Only claude-r12 may exist in prompts-9b2/
  const builtIds = fs.readdirSync(path.join(run, 'prompts-9b2')).sort();
  assert.deepEqual(builtIds, [path.basename(fClean, '.json')]);
  for (const p of sceneFiles) assert.equal(shaFile(p), beforeHashes[p], `original scene file must remain unmodified: ${p}`);

  // CLI with --strict must fail (exit 1) when uncomparable > 0
  const cliStrict = cli(['build', '--stage', '9b2', '--run', run, '--a', dirA, '--b', dirB, '--strict']);
  assert.equal(cliStrict.status, 1);
  assert.equal(cliStrict.out.ok, false);

  // pf with widened_at_memory=false: comparable when baseChests matches, separated when baseChests differs
  const runPfBase = runOf('pf-basechests');
  const fPf = sceneFile(runPfBase, /claude-r12/);
  const idPf = path.basename(fPf, '.json');
  edit(fPf, (sc) => {
    sc.select_in.widened_at_memory = false;
    sc.blocks.pf = 'prefetched (지난 판단 1분 전)';
    sc.flags = { frozen_report_dependent: [] };
  });
  await reRecordScene(path.join(runPfBase, 'tree-new'), runPfBase, fPf);
  const pfA1 = bodiesFrom('pfb-a1', path.join(runPfBase, 'scenes'));
  const pfB1 = bodiesFrom('pfb-b1', path.join(runPfBase, 'scenes'));
  const rSameBase = await build9b2(runPfBase, { a: pfA1, b: pfB1 });
  assert.equal(rSameBase.rows.find((x) => x.id === idPf).comparable, true, 'pf without widening and with identical baseChests is comparable');

  const pfA2 = bodiesFrom('pfb-a2', path.join(runPfBase, 'scenes'), {
    mutate: (fn, b) => {
      if (/claude-r12/.test(fn)) {
        b.stock = { ...structuredClone(b.stock), chests: [{ key: 'chest@1,2', id: 'InventoryChest', x: 1, y: 2, base: 'main' }] };
      }
    },
  });
  const rDiffBase = await build9b2(runPfBase, { a: pfA2, b: pfB1 });
  const rowDiffBase = rDiffBase.rows.find((x) => x.id === idPf);
  assert.equal(rowDiffBase.comparable, false);
  assert.equal(rowDiffBase.reason, 'pf_report_dependent', 'pf with differing baseChests between sides must be separated');

  // Dual-scene mode (no --a/--b): requires complete *_old side-fact pair; separates partial or missing *_old
  const runDual = runOf('dual-9b2');
  const fDualOk = sceneFile(runDual, /claude-r14/);
  const idDualOk = path.basename(fDualOk, '.json');
  edit(fDualOk, (sc) => {
    sc.body.stock_old = structuredClone(sc.body.stock);
    sc.body.goal_facts_old = structuredClone(sc.body.goal_facts);
    sc.body.events_facts_old = structuredClone(sc.body.events_facts);
    sc.body.vitals_facts_old = structuredClone(sc.body.vitals_facts);
    sc.body.world_facts_old = structuredClone(sc.body.world_facts);
  });
  const rDual = await build9b2(runDual);
  assert.equal(rDual.mode, 'dual');
  assert.equal(rDual.ok, true);
  assert.equal(rDual.compared, 1, JSON.stringify(rDual.uncomparable_scenes));
  assert.equal(rDual.rows.find((x) => x.id === idDualOk).comparable, true);
  assert.ok(rDual.uncomparable_by_reason.missing_pair >= 4, 'scenes without complete *_old pair separated in dual mode');
});

test('build --stage 9b2 rejects mismatched commit revs, bad stage option, and single --a without --b', async () => {
  const run = runOf('revs-9b2');
  saveManifest(run, { trees: { old: { commit: 'a'.repeat(40) }, new: { commit: 'b'.repeat(40) } } });
  const dirA = bodiesFrom('revs-a', path.join(run, 'scenes'));
  const dirB = bodiesFrom('revs-b', path.join(run, 'scenes'));

  const okRev = cli(['build', '--stage', '9b2', '--run', run, '--a', dirA, '--b', dirB, '--a-rev', 'aaaaaaaaa', '--b-rev', 'bbbbbbbbb']);
  assert.equal(okRev.status, 0);

  const badRev = cli(['build', '--stage', '9b2', '--run', run, '--a', dirA, '--b', dirB, '--a-rev', 'ccccccccc', '--b-rev', 'bbbbbbbbb']);
  assert.equal(badRev.status, 1);
  assert.equal(badRev.out.ok, false);
  assert.equal(badRev.out.stop, 'rev');

  const onlyA = cli(['build', '--stage', '9b2', '--run', run, '--a', dirA]);
  assert.equal(onlyA.status, 1);
  assert.match(onlyA.out.error, /--a and --b/);

  const badStage = cli(['build', '--stage', '9b9', '--run', run]);
  assert.equal(badStage.status, 2);
});

test('build --stage 9b2 separates resultChain_report_dependent, incomplete side-fact pairs in bodies mode, and report_unix clock_mismatch in both modes', async () => {
  const run = runOf('rc-pair-clock');
  const fRc = sceneFile(run, /claude-r12/);
  const fRcOther = sceneFile(run, /claude-r14/);
  const fMissSide = sceneFile(run, /gpt-r12/);
  const fClock = sceneFile(run, /gpt-r13/);
  const idRc = path.basename(fRc, '.json');
  const idRcOther = path.basename(fRcOther, '.json');
  const idMissSide = path.basename(fMissSide, '.json');
  const idClock = path.basename(fClock, '.json');

  // 1) Scene with non-empty blocks.resultChain -> separated as resultChain_report_dependent (never copied to opposite side)
  edit(fRc, (sc) => {
    sc.blocks.resultChain = '끝난 농사 막힘 결과와 이어진 호스트 말 사슬:\n- 바로잡아 성공으로 이어진 말';
    sc.flags = { frozen_report_dependent: [] };
  });
  await reRecordScene(path.join(run, 'tree-new'), run, fRc);
  assert.equal(frozenBlocksOf(readJson(fRc)).resultChain, true);

  // 2) Scene with empty blocks.resultChain on B while A has differing blocked why_ended -> resultChain_report_dependent
  edit(fRcOther, (sc) => { sc.blocks.resultChain = ''; });
  await reRecordScene(path.join(run, 'tree-new'), run, fRcOther);

  // 3) Scene with report_unix on B so A's differing report_unix triggers clock_mismatch
  edit(fClock, (sc) => { sc.body.report_unix = NOW; });
  await reRecordScene(path.join(run, 'tree-new'), run, fClock);

  const dirA = bodiesFrom('rcpc-a', path.join(run, 'scenes'), {
    mutate: (fn, b) => {
      if (/claude-r14/.test(fn)) {
        b.report.timeline = [...(b.report.timeline || []), { id: 999, kind: 'step_end', text: '막힘 · 방금 — 다른 농사 막힘', outcome: 'blocked' }];
        if (b.goal_facts) b.goal_facts = { ...b.goal_facts, last: { do: 'farm', outcome: 'blocked', in_timeline: true, where: '밭' } };
      }
      if (/gpt-r12/.test(fn)) delete b.world_facts;
      if (/gpt-r13/.test(fn)) b.report_unix = NOW + 60;
    },
  });
  const dirB = bodiesFrom('rcpc-b', path.join(run, 'scenes'));

  const res = await build9b2(run, { a: dirA, b: dirB });
  const rRc = res.rows.find((x) => x.id === idRc);
  const rRcOther = res.rows.find((x) => x.id === idRcOther);
  const rMiss = res.rows.find((x) => x.id === idMissSide);
  const rClk = res.rows.find((x) => x.id === idClock);
  assert.equal(rRc.comparable, false); assert.equal(rRc.reason, 'resultChain_report_dependent'); assert.equal(rRc.origin_verified, true);
  assert.equal(rRcOther.comparable, false); assert.equal(rRcOther.reason, 'resultChain_report_dependent'); assert.equal(rRcOther.origin_verified, true);
  assert.equal(rMiss.comparable, false); assert.equal(rMiss.reason, 'missing_pair'); assert.match(rMiss.why, /world_facts/);
  assert.equal(rClk.comparable, false); assert.equal(rClk.reason, 'clock_mismatch'); assert.match(rClk.why, /report_unix/);

  // 4) Dual mode: report_unix_old mismatch -> clock_mismatch
  const runDualClk = runOf('dual-clock-9b2');
  const fDualClk = sceneFile(runDualClk, /claude-r14/);
  const idDualClk = path.basename(fDualClk, '.json');
  edit(fDualClk, (sc) => {
    sc.body.report_unix = NOW;
    sc.body.report_unix_old = NOW - 30;
    sc.body.stock_old = structuredClone(sc.body.stock);
    sc.body.goal_facts_old = structuredClone(sc.body.goal_facts);
    sc.body.events_facts_old = structuredClone(sc.body.events_facts);
    sc.body.vitals_facts_old = structuredClone(sc.body.vitals_facts);
    sc.body.world_facts_old = structuredClone(sc.body.world_facts);
  });
  const rDualClk = await build9b2(runDualClk);
  const rowDualClk = rDualClk.rows.find((x) => x.id === idDualClk);
  assert.equal(rowDualClk.comparable, false);
  assert.equal(rowDualClk.reason, 'clock_mismatch');

  // 5) recentGame with widened_at_memory=true separates as recentGame_report_dependent even when flags are empty
  const runRg = runOf('rg-dep-9b2');
  const fRg = sceneFile(runRg, /claude-r12/);
  const idRg = path.basename(fRg, '.json');
  edit(fRg, (sc) => {
    sc.select_in = { ...sc.select_in, widened_at_memory: true };
    sc.blocks = { ...sc.blocks, recentGame: '최근 게임 조회\n[g1] how Plank (보고 10, 2026-12-19 00:00 UTC, 이번 포함 2회) 널빤지 · 아직 본 적 없는 제작대' };
    sc.flags = { frozen_report_dependent: [] };
  });
  await reRecordScene(path.join(runRg, 'tree-new'), runRg, fRg);
  const rRg = await build9b2(runRg, { a: bodiesFrom('rg-a', path.join(runRg, 'scenes')), b: bodiesFrom('rg-b', path.join(runRg, 'scenes')) });
  const rowRg = rRg.rows.find((x) => x.id === idRg);
  assert.equal(rowRg.comparable, false);
  assert.equal(rowRg.reason, 'recentGame_report_dependent');
  assert.equal(rowRg.origin_verified, true);
});
