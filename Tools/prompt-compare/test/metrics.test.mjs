// metrics.test.mjs — the stage rule of (e) gives the render-path call places for a person, never a pass or a fail by itself;
// the conflict scenes of pick-scenes are the stage's kinds only.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync, spawnSync } from 'node:child_process';
import { metrics, metricsSingle, pickScenes, recomputeEffectiveDup, sizeStats } from '../metrics.mjs';
import { splitPromptParts, LIST_HASH } from '../facts.mjs';
import { readerOf, counts } from '../rereads.mjs';
import { REPO } from '../fixture.mjs';
import { makePrompt as prompt, makeDumpPrompt as dumpPrompt } from './test-inputs.mjs';

test('(e) at stage 1: the side-effect places with their render-path call for a person, not pass / fail', () => {
  const run = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-metrics-'));
  fs.mkdirSync(path.join(run, 'prompts', 's1'), { recursive: true });
  for (const f of ['old', 'new']) fs.writeFileSync(path.join(run, 'prompts', 's1', `${f}.txt`), prompt({ me: { hp: '10/10' } }));
  const c = counts(readerOf({ root: REPO }));
  const m = metrics({ run, stage: 1, rereads: { old: c, new: c, sorted: { bridge: { ok: true }, cs: { ok: true } } } });
  assert.match(m.rule.e, /^person/);
  assert.equal(m.ok, false, 'person rule fails ok unless allowPerson is set');
  assert.equal(metrics({ run, stage: 1, rereads: { old: c, new: c, sorted: { bridge: { ok: true }, cs: { ok: true } } }, allowPerson: true }).ok, true);
  assert.equal(m.rereads.new.e.list.length, 65);   // rereads.json v2 (stage 1): 33 rows, 65 places
  assert.ok(m.rereads.new.e.list.filter((x) => x.call).length >= 58 && m.rereads.new.e.list.every((x) => 'call_present' in x));
});

test('pick-scenes: conflict scenes of the stage\'s kinds only', () => {
  const m = { by_scene: [
    { id: 'a', old: { kinds: ['M-a'] }, new: { kinds: [] } },
    { id: 'b', old: { kinds: ['M-b'] }, new: { kinds: [] } },
    { id: 'c', old: { kinds: ['M-c'] }, new: { kinds: [] } },
  ], stage: 3 };
  assert.deepEqual(pickScenes(m).conflict.map((x) => x.id), ['a']);
  assert.deepEqual(pickScenes({ ...m, stage: 2 }).conflict.map((x) => x.id), ['b']);
});

test('splitPromptParts handles bridge dump headers and throws on missing BRIEF/TURN or report marker', () => {
  const d = splitPromptParts(dumpPrompt({ me: { hp: '10/10' } }));
  assert.equal(d.brief, '안내');
  assert.match(d.turn, /이번 구간 보고/);
  assert.throws(() => splitPromptParts('no markers here'), /missing_marker/);
  assert.throws(() => splitPromptParts('===== BRIEF =====\n안내\nno turn'), /missing_marker/);
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-bad-marker-'));
  fs.writeFileSync(path.join(dir, 'bad.txt'), '===== BRIEF =====\n안내\n===== TURN =====\n보고 없음\n');
  assert.throws(() => metricsSingle({ promptsDir: dir, stage: '6c', allowUnmeasured: true }), /missing_report_marker/);
});

test('allow_add recalculates per (fact, key) multiset: empty allow_add matches raw, new key registration never masks unregistered +1, unused registration fails', () => {
  // Multiset check: duplicate place name in same key is preserved when allow_add is empty
  assert.equal(recomputeEffectiveDup(['p1'], ['p1', 'p1'], 'f', [], []), 1);

  // Empty allow_add on live fixtures: effective === raw
  const fixtures = JSON.parse(fs.readFileSync(new URL('./fixtures/live-reports-6abc.json', import.meta.url), 'utf8'));
  const runFx = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-allow-empty-'));
  fixtures.forEach((fx, i) => {
    const dir = path.join(runFx, 'prompts', `s${i}`);
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, 'old.txt'), prompt(fx.report));
    fs.writeFileSync(path.join(dir, 'new.txt'), prompt(fx.report));
  });
  const mFx = metrics({ run: runFx, stage: '6c', allowUnmeasured: true });
  assert.ok(mFx.new.raw_dup_stage > 0, 'fixture raw_dup_stage must be > 0 for non-vacuous check');
  assert.equal(mFx.new.dup_stage, mFx.new.raw_dup_stage);

  // Registered place on a brand-new key (0 -> 1) + unregistered +1 on another key => rule.a MUST fail
  const runMask = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-allow-mask-'));
  fs.mkdirSync(path.join(runMask, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runMask, 'prompts', 's1', 'old.txt'), prompt({
    smelt_stations: ['station:Furnace@1,1: x'],
  }));
  fs.writeFileSync(path.join(runMask, 'prompts', 's1', 'new.txt'), prompt({
    smelt_stations: ['station:Furnace@1,1: x'],
    smelt_alert: 'station:Furnace@1,1: done',
    smelt_overlap: 'station:Furnace@9,9: new key',
  }));
  const rulesWithReg = {
    '6a': {
      a: 'not_up', b: 'zero_or_down', c: 'not_up', d: 'not_up', e: 'not_up',
      allow_add: [{ fact: 'smelt.stock', place: 'smelt_overlap', why: 'new overlap line' }],
    },
  };
  const mMask = metrics({ run: runMask, stage: '6a', rules: rulesWithReg, allowUnmeasured: true });
  assert.equal(mMask.old.dup_stage, 0);
  assert.equal(mMask.new.raw_dup_stage, 1);
  assert.equal(mMask.new.dup_stage, 1, 'new key registration (0->1) must not cancel unregistered +1 on another key');
  assert.equal(mMask.rule.a, 'fail');
  assert.equal(mMask.ok, false);

  // Unused allow_add registration fails even when dup_stage stays flat
  const rulesUnused = {
    '6a': {
      a: 'not_up', b: 'zero_or_down', c: 'not_up', d: 'not_up', e: 'not_up',
      allow_add: [{ fact: 'smelt.stock', place: 'smelt_overlap', why: 'unused entry' }],
    },
  };
  const runUnused = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-allow-unused-'));
  fs.mkdirSync(path.join(runUnused, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runUnused, 'prompts', 's1', 'old.txt'), prompt({ smelt_stations: ['station:Furnace@1,1: x'] }));
  fs.writeFileSync(path.join(runUnused, 'prompts', 's1', 'new.txt'), prompt({ smelt_stations: ['station:Furnace@1,1: x'] }));
  const mUnused = metrics({ run: runUnused, stage: '6a', rules: rulesUnused, allowUnmeasured: true });
  assert.match(mUnused.rule.allow_add, /^fail \(unused:/);
  assert.equal(mUnused.ok, false);
});

test('metricsSingle: 0 scenes, empty {}, invalid stage "note", stage_fact_hits, per-scene baseline & stage mismatch, rule.b and rule.conflicts failures, and repeatable --closed with comma', () => {
  const emptyDir = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-single-empty-'));
  const mEmpty = metricsSingle({ promptsDir: emptyDir, stage: '6c', allowUnmeasured: true });
  assert.equal(mEmpty.ok, false);
  assert.match(mEmpty.rule.scenes, /^fail/);

  // Empty report JSON {} must not count as a valid scene and must fail even with allowUnmeasured
  const emptyRepDir = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-single-emptyrep-'));
  fs.writeFileSync(path.join(emptyRepDir, '01.txt'), dumpPrompt({}));
  const mEmptyRep = metricsSingle({ promptsDir: emptyRepDir, stage: '6c', allowUnmeasured: true });
  assert.equal(mEmptyRep.scenes, 0);
  assert.deepEqual(mEmptyRep.empty_reports, ['01.txt']);
  assert.match(mEmptyRep.rule.empty_reports, /^fail/);
  assert.equal(mEmptyRep.ok, false);

  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-single-ok-'));
  fs.writeFileSync(path.join(dir, '01.txt'), dumpPrompt({
    report_slim: true,
    me: { hp: '100/100', bag: { HeartBerrySeed: 2 } },
    farm: { plots: 10, in_view: 10, empty: 2, growing: 3, dry: 1, ripe: 2, seeds: 'HeartBerrySeed 2', water_known: 4 },
    places: ['water:1,1', 'water:1,2'],
    places_more: { water: 2 },
  }));
  // Non-object stage key ("note") is rejected as no stage
  const mNote = metricsSingle({ promptsDir: dir, stage: 'note' });
  assert.equal(mNote.rule.stage, 'no stage');
  assert.equal(mNote.ok, false);

  // Stage whose facts never fired produces stage_facts = 'not measured' and fails without allowUnmeasured
  const mNoHits = metricsSingle({
    promptsDir: dir, stage: '6a',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '6a', scenes: 1, dup_stage: 0 },
  });
  assert.equal(mNoHits.rule.stage_facts, 'not measured');
  assert.equal(mNoHits.stage_fact_hits['cook.ingredients'], 0);
  assert.equal(mNoHits.ok, false);

  // Without baseline and without allowUnmeasured => baseline_a = 'not measured', ok = false
  const mNoBase = metricsSingle({ promptsDir: dir, stage: '6c', rereads: { anchors: { missing: [] }, render_closure: { places: [] } } });
  assert.equal(mNoBase.rule.baseline_a, 'not measured');
  assert.equal(mNoBase.ok, false);
  assert.ok(mNoBase.dup_stage > 0, 'fixture report must produce dup_stage > 0');
  assert.ok(mNoBase.stage_fact_hits['farm.seeds'] > 0);
  assert.ok(mNoBase.size.total_chars.min > 0 && mNoBase.size.total_chars.max === mNoBase.size.total_chars.min);
  assert.equal(sizeStats([]).total_chars.mean, 0);

  // Per-scene baseline comparison: matching list_hash passes, missing/mismatched list_hash rejected,
  // lower per-scene baseline fails, stage mismatch fails immediately
  const mMissingHash = metricsSingle({
    promptsDir: dir, stage: '6c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { stage: '6c', scenes: 10, dup_stage: mNoBase.dup_stage * 10 },
  });
  assert.match(mMissingHash.rule.baseline_a, /^fail \(missing baseline list_hash/);
  assert.equal(mMissingHash.ok, false);

  const mMismatchHash = metricsSingle({
    promptsDir: dir, stage: '6c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: '000000000000', stage: '6c', scenes: 10, dup_stage: mNoBase.dup_stage * 10 },
  });
  assert.match(mMismatchHash.rule.baseline_a, /^fail \(list_hash mismatch/);
  assert.equal(mMismatchHash.ok, false);

  const mPass = metricsSingle({
    promptsDir: dir, stage: '6c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '6c', scenes: 10, dup_stage: mNoBase.dup_stage * 10 },
  });
  assert.match(mPass.rule.baseline_a, /^pass/);
  assert.equal(mPass.baseline.list_hash, LIST_HASH);
  assert.equal(mPass.ok, true);

  const mFail = metricsSingle({
    promptsDir: dir, stage: '6c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '6c', scenes: 10, dup_stage: Math.max(0, mNoBase.dup_stage * 10 - 1) },
  });
  assert.match(mFail.rule.baseline_a, /^fail/);
  assert.equal(mFail.ok, false);

  const mStageMismatch = metricsSingle({
    promptsDir: dir, stage: '6c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '6b', scenes: 1, dup_stage: 99 },
  });
  assert.match(mStageMismatch.rule.baseline_a, /^fail \(stage mismatch/);
  assert.equal(mStageMismatch.ok, false);

  // rule.b and rule.conflicts failure paths in metricsSingle
  const badDir = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-single-conflict-'));
  fs.writeFileSync(path.join(badDir, '01.txt'), dumpPrompt({
    report_slim: true,
    me: { hp: '100/100', bag: { HeartBerrySeed: 1 } },
    farm: { plots: 10, in_view: 10, empty: 2, growing: 2, dry: 5, ripe: 2, seeds: 'HeartBerrySeed 9', water_known: 4 },
    places: ['water:1,1', 'water:1,2'],
    places_more: { water: 2 },
  }));
  const mConf = metricsSingle({
    promptsDir: badDir, stage: '6c',
    rereads: { anchors: { missing: [] }, render_closure: { places: [] } },
    baseline: { list_hash: LIST_HASH, stage: '6c', scenes: 1, dup_stage: 99 },
  });
  assert.match(mConf.rule.b, /^fail/);
  assert.match(mConf.rule.conflicts['farm.seeds'], /^fail/);
  assert.match(mConf.rule.conflicts['farm.work'], /^fail/);
  assert.equal(mConf.ok, false);

  // CLI repeatable --closed supports values containing commas (e.g. coordinates @6,-7)
  const runClosed = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-closed-'));
  fs.mkdirSync(path.join(runClosed, 'prompts', 's1'), { recursive: true });
  fs.writeFileSync(path.join(runClosed, 'prompts', 's1', 'old.txt'), prompt({ team: { base: ['station:Furnace@6,-7'] } }));
  fs.writeFileSync(path.join(runClosed, 'prompts', 's1', 'new.txt'), prompt({ team: { base: ['station:Furnace@6,-7'] }, extra_note: 'Furnace@6,-7 and CopperWorkbench@1,2' }));
  const cliPath = path.join(REPO, 'Tools', 'prompt-compare', 'cli.mjs');
  const cliRes = spawnSync(process.execPath, [
    cliPath, 'metrics', '--run', runClosed, '--stage', '6b', '--allow-unmeasured',
    '--closed', 'station.known/Furnace@6,-7=Furnace@6,-7',
  ], { encoding: 'utf8' });
  assert.equal(cliRes.status, 0, cliRes.stderr || cliRes.stdout);
  const parsedCli = JSON.parse(cliRes.stdout);
  assert.equal(parsedCli.net.length, 0);
  assert.equal(parsedCli.rule.value_net, 'pass');
});
