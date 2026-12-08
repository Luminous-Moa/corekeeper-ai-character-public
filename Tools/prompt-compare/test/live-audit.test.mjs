// live-audit.test.mjs — offline live-audit, misread extraction/sampling/summarize, zero-LLM/subprocess guarantees,
// phrase-check source-literal and real select-retrieve positive fixture checks, and CLI exit codes.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync, spawnSync } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { liveAudit, auditPlayerLog, PHRASE_CHECKS } from '../live-audit.mjs';
import { extractMisread, summarizeMisread, UNMAPPED_CHUNKS, BRIEF_FILE } from '../misread.mjs';
import { factLines } from '../../ai-bridge/select-retrieve.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const COMPARE_DIR = path.resolve(HERE, '..');
const REPO = path.resolve(COMPARE_DIR, '..', '..');
const CLI = path.join(COMPARE_DIR, 'cli.mjs');

const makePromptDump = ({ member = 'claude', reportId = 1, trigger = 'periodic', select = { on: true, switches: { cut: true, facts: true, brief: true }, sections: ['b.do.farm'], dropped: [], stops: { unknown: 0 } }, report = null, facts = '', includeSelectHeader = true } = {}) => {
  const rep = report || {
    trigger,
    report_slim: true,
    me: { hp: '100/100', hunger: 80, bag: { HeartBerrySeed: 2 } },
    farm: { plots: 10, in_view: 10, empty: 2, growing: 3, dry: 1, ripe: 2, seeds: 'HeartBerrySeed 2', water_known: 2 },
    places: ['water:1,1', 'water:1,2'],
    places_more: { water: 0 },
  };
  const hdr = [
    `# member ${member} world w1 report ${reportId} trigger ${trigger}`,
    ...(includeSelectHeader ? [`# select ${JSON.stringify(select)}`] : []),
    '# brief 100 chars (sys deadbeef), turn 100 chars',
  ].join('\n');
  return `${hdr}\n===== BRIEF =====\n고정 안내\n===== TURN =====\n이번 구간 보고(JSON):\n${JSON.stringify(rep)}\n${facts ? `\n프로그램이 찾아 넣은 사실:\n${facts}\n` : ''}\n보고 번호 ${reportId}, 목표 수정 번호 1.\n`;
};

const makePlanRow = ({ member = 'claude', reportId = 1, trigger = 'periodic', cli = 'claude', model = 'claude-sonnet-5-5', error = null, shapeDropped = undefined, select = { on: true, sections: ['b.do.farm'], dropped: [] }, answer = { decision: 'keep', why: 'ok' }, rounds = 0 } = {}) => ({
  member,
  report_id: reportId,
  trigger,
  cli,
  model,
  ok: !error,
  error,
  shape_dropped: shapeDropped,
  rounds,
  select,
  answer,
});

// 1. Static transitive import graph check (static import/export + dynamic import())
test('zero LLM guarantee (static): transitive static and dynamic import graph of live-audit, misread, seatcheck, seat-policy never reaches llm/, adapters, or rebuild.mjs', () => {
  const entries = ['live-audit.mjs', 'misread.mjs', 'seatcheck.mjs', 'seat-policy.mjs'].map((f) => path.join(COMPARE_DIR, f));
  const STATIC_RE = /\b(?:import|export)\s+(?:[^'"]*?\s+from\s+)?['"]([^'"]+)['"]/g;
  const DYNAMIC_RE = /\bimport\s*\(\s*([^)]+?)\s*\)/g;
  const visited = new Set();
  const builtins = new Map();
  const dynamicComputed = [];

  const walk = (file) => {
    const abs = path.resolve(file);
    if (visited.has(abs) || !fs.existsSync(abs) || !abs.endsWith('.mjs')) return;
    visited.add(abs);
    const src = fs.readFileSync(abs, 'utf8');
    const dir = path.dirname(abs);
    const follow = (spec) => {
      if (spec.startsWith('node:')) {
        if (!builtins.has(abs)) builtins.set(abs, new Set());
        builtins.get(abs).add(spec);
        return;
      }
      if (spec.startsWith('.')) {
        const next = path.resolve(dir, spec);
        walk(next);
      }
    };
    for (const m of src.matchAll(STATIC_RE)) follow(m[1]);
    for (const m of src.matchAll(DYNAMIC_RE)) {
      const arg = m[1].trim();
      const lit = arg.match(/^['"]([^'"]+)['"]$/);
      if (lit) follow(lit[1]);
      else dynamicComputed.push({ file: path.relative(COMPARE_DIR, abs), expr: arg });
    }
  };

  for (const e of entries) walk(e);
  const rels = [...visited].map((p) => path.relative(REPO, p).replace(/\\/g, '/'));
  assert.deepEqual(dynamicComputed, [], `computed dynamic imports not allowed in audit graph: ${JSON.stringify(dynamicComputed)}`);
  const forbidden = rels.filter((r) => /\/llm\/|adapters|\/rebuild\.mjs$/.test(r));
  assert.deepEqual(forbidden, [], `forbidden modules reached: ${JSON.stringify(forbidden)}`);

  // Default paths (misread, seatcheck, seat-policy, metrics, facts) must never import node:child_process
  const noProc = ['misread.mjs', 'seatcheck.mjs', 'seat-policy.mjs', 'metrics.mjs', 'facts.mjs'];
  for (const f of noProc) {
    const abs = path.join(COMPARE_DIR, f);
    assert.ok(!builtins.get(abs)?.has('node:child_process'), `${f} must not import node:child_process`);
  }
});

// 2. Runtime stub check: fetch AND node:child_process (spawn/exec/execFile/sync) throw on any call
test('zero LLM guarantee (runtime): liveAudit (no --repo) and misread make 0 fetch and 0 child_process calls', () => {
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-nollm-'));
  const promptsDir = path.join(T, 'prompts');
  fs.mkdirSync(promptsDir, { recursive: true });
  fs.writeFileSync(path.join(promptsDir, '2026-12-07T00_00_00.000Z-claude-r1-periodic.txt'), makePromptDump({ member: 'claude', reportId: 1 }));
  const plan = path.join(T, 'plan.jsonl');
  fs.writeFileSync(plan, JSON.stringify(makePlanRow({ member: 'claude', reportId: 1 })) + '\n');

  const runner = path.join(T, 'run-isolated.mjs');
  const script = `
import { registerHooks } from 'node:module';
const blocked = () => { throw new Error('CHILD_PROCESS_FORBIDDEN'); };
registerHooks({
  resolve(spec, ctx, next) {
    if (spec === 'node:child_process' || spec === 'child_process') return { shortCircuit: true, url: 'data:text/javascript,export const spawn=()=>{throw new Error("CP_BLOCK")};export const exec=()=>{throw new Error("CP_BLOCK")};export const execFile=()=>{throw new Error("CP_BLOCK")};export const spawnSync=()=>{throw new Error("CP_BLOCK")};export const execSync=()=>{throw new Error("CP_BLOCK")};export const execFileSync=()=>{throw new Error("CP_BLOCK")};' };
    return next(spec, ctx);
  },
});
globalThis.fetch = async () => { throw new Error('FETCH_FORBIDDEN'); };
const { liveAudit } = await import(${JSON.stringify(pathToFileURL(path.join(COMPARE_DIR, 'live-audit.mjs')).href)});
const { extractMisread, summarizeMisread } = await import(${JSON.stringify(pathToFileURL(path.join(COMPARE_DIR, 'misread.mjs')).href)});
const audit = await liveAudit({ promptsDir: ${JSON.stringify(promptsDir)}, plan: ${JSON.stringify(plan)}, stage: '6c', allowUnmeasured: true });
const { result, manifest } = extractMisread({ plan: ${JSON.stringify(plan)}, promptsDir: ${JSON.stringify(promptsDir)}, runId: 't1', sampleOut: ${JSON.stringify(path.join(T, 'samples'))} });
const sum = summarizeMisread({ candidatesData: result, judgedData: [], sampleManifest: manifest, sampleJudged: manifest.turns.map((t) => ({ id: t.id, misread: false, field: null, quote: null, note: 'ok' })) });
console.log(JSON.stringify({ auditOk: audit.ok, scanned: result.scanned_turns, sumOk: sum.ok }));
`;
  fs.writeFileSync(runner, script);
  const out = JSON.parse(execFileSync(process.execPath, [runner], { encoding: 'utf8' }).trim().split('\n').at(-1));
  assert.deepEqual(out, { auditOk: true, scanned: 1, sumOk: true });
});

// 3. Phrase checks: select-retrieve.mjs literal presence + live positive fixture + not_observed vs pass + --require-phrase
test('phrase checks: select-retrieve.mjs source contains expected literals, real factLines output matches unknown_recipe, and not_observed is distinct from pass', async () => {
  const src = fs.readFileSync(path.join(REPO, 'Tools', 'ai-bridge', 'select-retrieve.mjs'), 'utf8');
  assert.ok(src.includes("'만드는 법은 아직 모름'"), 'select-retrieve.mjs must contain unknown recipe phrase literal');
  assert.ok(src.includes("'만드는 법은 아직 모름 · 얻는 곳은 조회하지 않음'"), 'select-retrieve.mjs must contain UNKNOWN constant literal');
  assert.ok(src.includes("'만드는 레시피 없음(게임 자료)'"), 'select-retrieve.mjs must contain host no-recipe literal');

  // Execute real select-retrieve.mjs factLines on minimal positive fixture (state: 'unknown')
  const fakeGame = {
    nodes: {
      'o:1': { name: 'CopperBar', ko: '구리 주괴' },
      'o:2': { name: 'CopperOre', ko: '구리 광석' },
      'o:3': { name: 'Furnace', ko: '화로' },
    },
  };
  const fakeR = {
    trees: [{
      k: 'o:1',
      top: { from: '지금 목표', n: 2, more: false },
      state: 'unknown',
      carried: false,
      have: 0,
      chest: { total: 0, unseen: 0, none: true, parts: [] },
    }],
    holds: [],
  };
  const lines = factLines(fakeGame, fakeR, null, null);
  const joined = lines.join('\n');
  assert.ok(joined.includes('만드는 법은 아직 모름'), `real factLines output missing expected phrase: ${joined}`);
  assert.ok(joined.includes('만드는 법은 아직 모름 · 얻는 곳은 조회하지 않음'), `real factLines output missing UNKNOWN detail: ${joined}`);

  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-phrase-'));
  const promptsDir = path.join(T, 'prompts');
  fs.mkdirSync(promptsDir, { recursive: true });
  const plan = path.join(T, 'plan.jsonl');
  fs.writeFileSync(plan, JSON.stringify(makePlanRow({ member: 'claude', reportId: 1 })) + '\n');

  // Case A: stops.unknown === 0 => unknown_recipe is not_observed (non-blocking by default, fails with requirePhrase)
  fs.writeFileSync(path.join(promptsDir, '2026-12-07T00_00_00.000Z-claude-r1-periodic.txt'), makePromptDump({
    member: 'claude', reportId: 1,
    select: { on: true, sections: ['b.do.farm'], dropped: [], stops: { unknown: 0 } },
  }));
  const rUnobs = await liveAudit({ promptsDir, plan, stage: '6c', allowUnmeasured: true });
  assert.equal(rUnobs.ok, true);
  const phUnobs = rUnobs.phrases.find((p) => p.id === 'unknown_recipe');
  assert.equal(phUnobs.eligible_turns, 0);
  assert.equal(phUnobs.status, 'not_observed');

  const rReqFail = await liveAudit({ promptsDir, plan, stage: '6c', allowUnmeasured: true, requirePhrase: ['unknown_recipe'] });
  assert.equal(rReqFail.ok, false);
  assert.ok(rReqFail.failures.some((f) => f.check === 'phrase'));

  // Case B: stops.unknown === 1 with real factLines output => status 'pass' and passes requirePhrase
  fs.writeFileSync(path.join(promptsDir, '2026-12-07T00_00_00.000Z-claude-r1-periodic.txt'), makePromptDump({
    member: 'claude', reportId: 1,
    select: { on: true, sections: ['b.do.farm'], dropped: [], stops: { unknown: 1 }, facts: lines.length },
    facts: joined,
  }));
  const rObsPass = await liveAudit({ promptsDir, plan, stage: '6c', allowUnmeasured: true, requirePhrase: ['unknown_recipe', 'unknown_recipe_detail'] });
  assert.equal(rObsPass.ok, true, JSON.stringify(rObsPass.failures));
  assert.equal(rObsPass.phrases.find((p) => p.id === 'unknown_recipe').status, 'pass');
  assert.equal(rObsPass.phrases.find((p) => p.id === 'unknown_recipe_detail').status, 'pass');
  assert.ok(PHRASE_CHECKS.length >= 4);
});

// 4. liveAudit failure condition table
test('liveAudit enforces failure table: missing prompts, banned model, select off/error, side warnings, Player.log errors, and baseline requirement', async () => {
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-audit-'));
  const promptsDir = path.join(T, 'prompts');
  fs.mkdirSync(promptsDir, { recursive: true });
  fs.writeFileSync(path.join(promptsDir, '2026-12-07T00_00_00.000Z-claude-r1-periodic.txt'), makePromptDump({ member: 'claude', reportId: 1 }));
  const plan = path.join(T, 'plan.jsonl');
  fs.writeFileSync(plan, JSON.stringify(makePlanRow({ member: 'claude', reportId: 1 })) + '\n');
  const plog = path.join(T, 'Player.log');
  fs.writeFileSync(plog, '[AIPlayerSpike] t=1.0 ok exceptions=0\n');

  // Missing prompts dir fails
  const rNoDir = await liveAudit({ promptsDir: path.join(T, 'nope'), plan, stage: '6c', allowUnmeasured: true });
  assert.equal(rNoDir.ok, false);

  // Without baseline and without allowUnmeasured => fails on metrics.baseline_a
  const rNoBase = await liveAudit({ promptsDir, plan, stage: '6c', playerLog: plog });
  assert.equal(rNoBase.ok, false);
  assert.equal(rNoBase.metrics.rule.baseline_a, 'not measured');

  // With baseline + allowUnmeasured (for rereads) => passes
  const rPass = await liveAudit({ promptsDir, plan, stage: '6c', playerLog: plog, baseline: { stage: '6c', scenes: 1, dup_stage: 99 }, allowUnmeasured: true });
  assert.equal(rPass.ok, true, JSON.stringify(rPass.failures));

  // Uncalled limit-skip row does not fail select health and is reported separately
  const planLimit = path.join(T, 'plan-limit.jsonl');
  fs.writeFileSync(planLimit, [
    JSON.stringify(makePlanRow({ member: 'claude', reportId: 1 })),
    JSON.stringify({ member: 'gpt', ok: false, error: 'limit', detail: 'quota', report_id: 1, trigger: 'periodic' }),
  ].join('\n') + '\n');
  const rLimit = await liveAudit({ promptsDir, plan: planLimit, stage: '6c', baseline: { stage: '6c', scenes: 1, dup_stage: 99 }, allowUnmeasured: true });
  assert.equal(rLimit.ok, true, JSON.stringify(rLimit.failures));
  assert.equal(rLimit.select.skipped_select_rows, 1);
  assert.equal(rLimit.select.bad_plan_rows.length, 0);

  // Mismatched (member, report_id) between plan.jsonl and prompts/ fails
  const planMismatch = path.join(T, 'plan-mismatch.jsonl');
  fs.writeFileSync(planMismatch, JSON.stringify(makePlanRow({ member: 'gpt', reportId: 9 })) + '\n');
  const rMismatch = await liveAudit({ promptsDir, plan: planMismatch, stage: '6c', allowUnmeasured: true });
  assert.equal(rMismatch.ok, false);
  assert.equal(rMismatch.id_match.ok, false);
  assert.deepEqual(rMismatch.id_match.unmatched_plan_ids, ['gpt-r9']);
  assert.deepEqual(rMismatch.id_match.unmatched_dump_ids, ['claude-r1']);

  // Duplicate (member, report_id) in plan.jsonl fails
  const planDup = path.join(T, 'plan-dup.jsonl');
  fs.writeFileSync(planDup, [
    JSON.stringify(makePlanRow({ member: 'claude', reportId: 1 })),
    JSON.stringify(makePlanRow({ member: 'claude', reportId: 1 })),
  ].join('\n') + '\n');
  const rDup = await liveAudit({ promptsDir, plan: planDup, stage: '6c', allowUnmeasured: true });
  assert.equal(rDup.ok, false);
  assert.deepEqual(rDup.id_match.duplicate_plan_ids, ['claude-r1']);

  // Corrupted JSONL line in plan.jsonl or judge.jsonl fails with parse_errors > 0
  const planCorrupt = path.join(T, 'plan-corrupt.jsonl');
  fs.writeFileSync(planCorrupt, JSON.stringify(makePlanRow({ member: 'claude', reportId: 1 })) + '\n{"member":"claude", BROKEN\n');
  const rCorruptPlan = await liveAudit({ promptsDir, plan: planCorrupt, stage: '6c', allowUnmeasured: true });
  assert.equal(rCorruptPlan.ok, false);
  assert.equal(rCorruptPlan.parse_errors.plan.length, 1);

  const judgeCorrupt = path.join(T, 'judge-corrupt.jsonl');
  fs.writeFileSync(judgeCorrupt, JSON.stringify({ kind: 'base_area', member: 'claude', via: 'claude', cli: 'claude', model: 'claude-sonnet-5-5' }) + '\n{broken judge\n');
  const rCorruptJudge = await liveAudit({ promptsDir, plan, judge: judgeCorrupt, stage: '6c', allowUnmeasured: true });
  assert.equal(rCorruptJudge.ok, false);
  assert.equal(rCorruptJudge.parse_errors.judge.length, 1);

  // Side warning in plan.jsonl fails
  const planWarn = path.join(T, 'plan-warn.jsonl');
  fs.writeFileSync(planWarn, JSON.stringify(makePlanRow({ member: 'claude', reportId: 1, select: { on: true, world_facts_warning: 'missing' } })) + '\n');
  const rWarn = await liveAudit({ promptsDir, plan: planWarn, stage: '6c', allowUnmeasured: true });
  assert.equal(rWarn.ok, false);
  assert.equal(rWarn.side_warnings.count, 1);

  // select.on === false fails
  const planSelOff = path.join(T, 'plan-seloff.jsonl');
  fs.writeFileSync(planSelOff, JSON.stringify(makePlanRow({ member: 'claude', reportId: 1, select: { on: false, error: 'boom' } })) + '\n');
  const rSelOff = await liveAudit({ promptsDir, plan: planSelOff, stage: '6c', allowUnmeasured: true });
  assert.equal(rSelOff.ok, false);
  assert.equal(rSelOff.select.ok, false);

  // Banned Gemini model fails
  const planGem = path.join(T, 'plan-gem.jsonl');
  fs.writeFileSync(planGem, JSON.stringify(makePlanRow({ member: 'claude', reportId: 1, model: 'gemini-3-flash' })) + '\n');
  const rGem = await liveAudit({ promptsDir, plan: planGem, stage: '6c', allowUnmeasured: true });
  assert.equal(rGem.ok, false);

  // Player.log: product 3 HTTP formats (code=, http=, HTTP N) with 200 ok vs 0/409/500 fail, and body= exclusion
  const okRealLog = path.join(T, 'Player-real-ok.log');
  fs.writeFileSync(okRealLog, [
    '[AIPlayerSpike] t=124.4 BASEAREA reply #1 ms=4866 http=200 error=- next=Accept',
    '[AIPlayerSpike] t=249.2 BASEPLAN reply #3 ms=58513 http=200',
    '[AIPlayerSpike] t=297.4 @Claude PLANNER: report #1 answer after 12.3s code=200 error=null body={"ok":true,"say":"DECISION #9 HTTP 500 NullReferenceException: quoted"}',
  ].join('\n') + '\n');
  const rRealOk = auditPlayerLog(okRealLog);
  assert.equal(rRealOk.ok, true, JSON.stringify(rRealOk));
  assert.equal(rRealOk.http_checked, 3);
  assert.equal(rRealOk.http_errors.length, 0);
  assert.equal(rRealOk.exceptions.length, 0);

  const badLog = path.join(T, 'Player-bad.log');
  fs.writeFileSync(badLog, [
    'NullReferenceException: Object reference not set',
    '[AIPlayerSpike] t=297.4 @Claude PLANNER: report #2 answer after 12.3s code=409 error=busy body={"ok":false}',
    '[AIPlayerSpike] t=249.2 BASEPLAN reply #3 ms=58513 http=500',
    '[AIPlayerSpike] t=124.4 BASEAREA reply #1 ms=12 http=0 (Cannot connect)',
    "[AIPlayerSpike] t=133.7 @Claude DECISION #7 HTTP 0 net='Cannot connect' error='timeout' request='' after 5.00s",
    "[AIPlayerSpike] t=134.0 @Claude DECISION #8 HTTP 500 net='' error='server' request='r1' after 1.00s",
  ].join('\n') + '\n');
  const rBadLog = await liveAudit({ promptsDir, plan, stage: '6c', playerLog: badLog, allowUnmeasured: true });
  assert.equal(rBadLog.ok, false);
  assert.equal(rBadLog.player_log.exceptions.length, 1);
  assert.equal(rBadLog.player_log.http_checked, 5);
  assert.deepEqual(rBadLog.player_log.http_errors.map((e) => e.code), [409, 500, 0, 0, 500]);
});

// 5. misread: branches 1-3, unmapped chunks, denominators, deterministic blind sample pack, exhaustive summarize
test('misread: extracts branches 1-3, lists unmapped chunks, builds deterministic pure sample pack, and enforces exhaustive --summarize', () => {
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-misread-'));
  const promptsDir = path.join(T, 'prompts');
  fs.mkdirSync(promptsDir, { recursive: true });
  const plan = path.join(T, 'plan.jsonl');

  const rows = [
    // Turn 1: format reject (parse error) -> branch 1
    makePlanRow({ member: 'claude', reportId: 1, error: 'parse', answer: null }),
    // Turn 2 & 3: repeated non-keep signature -> turn 3 hits branch 2
    makePlanRow({ member: 'claude', reportId: 2, answer: { decision: 'set', goal: { do: 'gather', item: 'Wood', where: 'near' } } }),
    makePlanRow({ member: 'claude', reportId: 3, answer: { decision: 'set', goal: { do: 'gather', item: 'Wood', where: 'near' } } }),
    // Turn 4: dropped b.do.farm but answer sets farm -> branch 3
    makePlanRow({ member: 'claude', reportId: 4, select: { on: true, sections: [], dropped: ['b.do.farm', 'b.valuable', 'b.r.mates'] }, answer: { decision: 'set', goal: { do: 'farm' } } }),
    // Turn 5: aborted -> skipped
    makePlanRow({ member: 'claude', reportId: 5, error: 'aborted', answer: null }),
    // Turn 6..12: 7 clean pure turns (normal keep does not trigger branch 2)
    ...[6, 7, 8, 9, 10, 11, 12].map((r) => makePlanRow({ member: 'claude', reportId: r, answer: { decision: 'keep', why: `steady ${r}` } })),
  ];
  fs.writeFileSync(plan, rows.map((r) => JSON.stringify(r)).join('\n') + '\n');
  for (const r of rows) {
    fs.writeFileSync(path.join(promptsDir, `2026-12-07T00_00_${String(r.report_id).padStart(2, '0')}.000Z-${r.member}-r${r.report_id}-${r.trigger}.txt`),
      makePromptDump({ member: r.member, reportId: r.report_id, trigger: r.trigger }));
  }

  const out1 = path.join(T, 'cand1.json');
  const samp1 = path.join(T, 'samples1');
  const samp2 = path.join(T, 'samples2');
  const { result: r1, manifest: m1 } = extractMisread({ plan, promptsDir, runId: 'RUN-X', out: out1, sampleOut: samp1 });
  const { manifest: m2 } = extractMisread({ plan, promptsDir, runId: 'RUN-X', sampleOut: samp2 });

  assert.equal(r1.ok, true, JSON.stringify(r1.errors));
  assert.equal(r1.total_turns, 12);
  assert.equal(r1.skipped_turns, 1);
  assert.equal(r1.scanned_turns, 11);
  assert.equal(r1.matched_prompts, 11);
  assert.equal(r1.missing_prompts, 0);
  assert.deepEqual(r1.unmapped_chunks.map((x) => x.chunk), ['b.valuable', 'b.r.mates']);
  assert.ok(UNMAPPED_CHUNKS.every((x) => x.status === '미대응(표본 읽기 몫)'));

  const byId = new Map(r1.candidates.map((c) => [c.id, c]));
  assert.ok(byId.get('claude-r1')?.branches.includes('format_reject'));
  assert.ok(byId.get('claude-r3')?.branches.includes('repeat'));
  assert.ok(byId.get('claude-r4')?.branches.includes('dropped_chunk_f1_3'));
  assert.deepEqual(byId.get('claude-r4')?.dropped_chunks, ['b.do.farm']);
  assert.ok(!byId.has('claude-r5'), 'aborted turn must be skipped');

  // Sample reader brief neutrality: no population disclosure and no real report field example
  const briefText = fs.readFileSync(BRIEF_FILE, 'utf8');
  assert.ok(!briefText.includes('증상 후보 턴을 제외한'), 'brief must not reveal candidate exclusion population');
  assert.ok(!briefText.includes('증상 없는'), 'brief must not hint symptom-free turns');
  assert.ok(!briefText.includes('farm.seeds'), 'brief must not cite real report field farm.seeds');
  assert.ok(briefText.includes('workshop.lamps'), 'brief should use fictional example field');

  // Sample pack checks: deterministic, 5 per member, excludes aborted/errors/candidates, includes brief_sha256
  assert.equal(m1.sample_count, 5);
  assert.deepEqual(m1.turns.map((t) => t.id), m2.turns.map((t) => t.id), 'deterministic SHA-256 selection');
  assert.ok(m1.brief_sha256 && m1.brief_sha256.length === 64);
  assert.ok(fs.existsSync(BRIEF_FILE));
  for (const t of m1.turns) {
    assert.ok(!byId.has(t.id) && t.id !== 'claude-r5', `sample turn ${t.id} must be from pure non-candidate pool`);
    assert.ok(fs.existsSync(path.join(samp1, `${t.id}.md`)));
  }
  assert.ok(fs.existsSync(path.join(samp1, 'sample-pack.md')));
  assert.ok(fs.existsSync(path.join(samp1, 'sample-manifest.json')));

  // Summarize: invalid/empty candidatesData schema fails; missing sampleJudged renders "미측정"
  const emptySchema = summarizeMisread({ candidatesData: {}, judgedData: [] });
  assert.equal(emptySchema.ok, false);
  const badCountSchema = summarizeMisread({ candidatesData: { ...r1, candidate_count: 999 }, judgedData: [] });
  assert.equal(badCountSchema.ok, false);
  const dupCandSchema = summarizeMisread({
    candidatesData: { total_turns: 2, scanned_turns: 2, candidate_count: 2, candidates: [{ id: 'a-r1', member: 'a' }, { id: 'a-r1', member: 'a' }] },
    judgedData: [{ id: 'a-r1', category: '오독 아님' }],
  });
  assert.equal(dupCandSchema.ok, false);

  // Summarize: missing candidate fails
  const partial = summarizeMisread({ candidatesData: r1, judgedData: [{ id: 'claude-r1', category: '형식 거절' }] });
  assert.equal(partial.ok, false);
  assert.ok(partial.errors.some((e) => e.includes('missing candidate')));

  // Summarize: invalid class fails
  const badCls = summarizeMisread({
    candidatesData: r1,
    judgedData: r1.candidates.map((c) => ({ id: c.id, category: '없는분류' })),
  });
  assert.equal(badCls.ok, false);

  // Summarize without sampleJudged prints 미측정 instead of 0건 / 0턴
  const fullJudged = [
    { id: 'claude-r1', category: '형식 거절', note: 'parse err' },
    { id: 'claude-r3', category: '오독 아님', note: 'retry' },
    { id: 'claude-r4', category: '빠진 규칙 덩어리 탓 오독(F1-3)', note: 'farm dropped' },
  ];
  const noSampleSum = summarizeMisread({ candidatesData: r1, judgedData: fullJudged });
  assert.equal(noSampleSum.ok, true, JSON.stringify(noSampleSum.errors));
  assert.match(noSampleSum.markdown, /표본 읽기: 미측정/);
  assert.doesNotMatch(noSampleSum.markdown, /0건 \/ 표본 0턴/);
  assert.equal(noSampleSum.sample.status, '미측정');

  // Summarize: full valid judged + sampleJudged passes and separates symptom vs sample lines
  const fullSample = m1.turns.map((t, idx) => ({
    id: t.id,
    misread: idx === 0,
    field: idx === 0 ? 'farm.seeds' : null,
    quote: idx === 0 ? '"seeds":"HeartBerrySeed 2"' : null,
    note: idx === 0 ? 'misread seed count' : 'ok',
  }));
  const mdPath = path.join(T, 'summary.md');
  const full = summarizeMisread({ candidatesData: r1, judgedData: fullJudged, sampleManifest: m1, sampleJudged: fullSample, mdOut: mdPath });
  assert.equal(full.ok, true, JSON.stringify(full.errors));
  assert.equal(full.symptom_count, 2);
  assert.match(full.markdown, /증상 2건 \/ 훑은 턴 11/);
  assert.match(full.markdown, /표본 오독 1건 \/ 표본 5턴/);
  assert.ok(fs.existsSync(mdPath));
});

// 5b. misread edge cases: missing prompts/0 turns fail, aborted adjacency, branch 3 share/stalled/host, timeout error excluded from sample pool
test('misread edge cases: missing prompts and 0 turns fail; aborted breaks adjacency; branch 3 share/stalled/host; timeout excluded from sample pool', () => {
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-misread-edge-'));
  const promptsDir = path.join(T, 'prompts');
  fs.mkdirSync(promptsDir, { recursive: true });
  const plan = path.join(T, 'plan.jsonl');

  const rows = [
    // r1 -> r2(aborted) -> r3(report has last_answer_rejected): r1 must NOT get r3's rejection
    makePlanRow({ member: 'claude', reportId: 1, answer: { decision: 'keep', why: 'ok1' } }),
    makePlanRow({ member: 'claude', reportId: 2, error: 'aborted', answer: null }),
    makePlanRow({ member: 'claude', reportId: 3, answer: { decision: 'keep', why: 'ok3' } }),
    // r4: error=timeout (non-parse error) must be excluded from sample pool
    makePlanRow({ member: 'claude', reportId: 4, error: 'timeout', answer: null }),
    // r5: dropped b.r.share with plan step store base:main -> branch 3
    makePlanRow({ member: 'claude', reportId: 5, select: { on: true, sections: [], dropped: ['b.r.share'] }, answer: { decision: 'set', goal: { do: 'gather', item: 'Wood' }, plan: [{ do: 'store', where: 'base:main' }] } }),
    // r6: dropped b.r.stalled with trigger plan_step_failed and decision keep -> branch 3
    makePlanRow({ member: 'claude', reportId: 6, trigger: 'plan_step_failed', select: { on: true, sections: [], dropped: ['b.r.stalled'] }, answer: { decision: 'keep' } }),
    // r7: dropped b.r.host with empty order "" -> must NOT trigger branch 3
    makePlanRow({ member: 'claude', reportId: 7, select: { on: true, sections: [], dropped: ['b.r.host'] }, answer: { decision: 'keep', order: '' } }),
    // r8: clean pure turn
    makePlanRow({ member: 'claude', reportId: 8, answer: { decision: 'keep', why: 'clean' } }),
  ];
  fs.writeFileSync(plan, rows.map((r) => JSON.stringify(r)).join('\n') + '\n');
  for (const r of rows) {
    const rep = r.report_id === 3
      ? { trigger: r.trigger, report_slim: true, last_answer_rejected: 'bad goal', me: { hp: '100/100' } }
      : null;
    fs.writeFileSync(
      path.join(promptsDir, `2026-12-07T00_00_${String(r.report_id).padStart(2, '0')}.000Z-${r.member}-r${r.report_id}-${r.trigger}.txt`),
      makePromptDump({ member: r.member, reportId: r.report_id, trigger: r.trigger, report: rep }),
    );
  }

  const { result, manifest } = extractMisread({ plan, promptsDir, runId: 'EDGE', samplePerMember: 99 });
  assert.equal(result.ok, true, JSON.stringify(result.errors));
  const byId = new Map(result.candidates.map((c) => [c.id, c]));
  assert.ok(!byId.has('claude-r1'), 'r1 must not receive rejection from r3 across aborted r2');
  assert.ok(byId.get('claude-r5')?.dropped_chunks.includes('b.r.share'), 'b.r.share must catch plan step store base');
  assert.ok(byId.get('claude-r6')?.dropped_chunks.includes('b.r.stalled'), 'b.r.stalled must catch plan_step_failed trigger');
  assert.ok(!byId.has('claude-r7'), 'b.r.host must ignore empty string order');
  // Pure sample pool: r1, r7, r8 (r2 aborted, r3 has last_answer_rejected, r4 timeout/null answer, r5/r6 candidates)
  assert.deepEqual(manifest.turns.map((t) => t.id), ['claude-r1', 'claude-r7', 'claude-r8']);
  assert.equal(manifest.pool_count, 3);

  // Missing prompts dir fails
  const noDir = extractMisread({ plan, promptsDir: path.join(T, 'nope'), runId: 'EDGE' });
  assert.equal(noDir.result.ok, false);
  assert.equal(noDir.result.matched_prompts, 0);
  assert.equal(noDir.result.missing_prompts, 7);

  // One missing prompt fails and names the missing ID; sample pool excludes turns without prompt
  const partialDir = path.join(T, 'prompts-partial');
  fs.cpSync(promptsDir, partialDir, { recursive: true });
  fs.unlinkSync(path.join(partialDir, '2026-12-07T00_00_08.000Z-claude-r8-periodic.txt'));
  const missOne = extractMisread({ plan, promptsDir: partialDir, runId: 'EDGE', samplePerMember: 99 });
  assert.equal(missOne.result.ok, false);
  assert.equal(missOne.result.missing_prompts, 1);
  assert.deepEqual(missOne.result.missing_prompt_ids, ['claude-r8']);
  assert.ok(!missOne.manifest.turns.some((t) => t.id === 'claude-r8'), 'turn without prompt must not enter sample pool');

  // 0 scanned turns fails
  const emptyPlan = path.join(T, 'plan-empty.jsonl');
  fs.writeFileSync(emptyPlan, JSON.stringify({ event: 'start', members: ['claude'] }) + '\n');
  const zeroRes = extractMisread({ plan: emptyPlan, promptsDir, runId: 'ZERO' });
  assert.equal(zeroRes.result.ok, false);
  assert.equal(zeroRes.result.scanned_turns, 0);
});

// 6. CLI exit code checks for metrics, live-audit, misread --summarize
test('cli.mjs exit codes: metrics, live-audit, misread --summarize return 0 on pass and 1 on failure', () => {
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-cli-'));
  const promptsDir = path.join(T, 'prompts');
  fs.mkdirSync(promptsDir, { recursive: true });
  fs.writeFileSync(path.join(promptsDir, '2026-12-07T00_00_00.000Z-claude-r1-periodic.txt'), makePromptDump({ member: 'claude', reportId: 1 }));
  const plan = path.join(T, 'plan.jsonl');
  fs.writeFileSync(plan, JSON.stringify(makePlanRow({ member: 'claude', reportId: 1 })) + '\n');
  const baseOut = path.join(T, 'base.json');

  // metrics --prompts-dir without --baseline or --allow-unmeasured exits 1
  const mFail = spawnSync(process.execPath, [CLI, 'metrics', '--prompts-dir', promptsDir, '--stage', '6c'], { encoding: 'utf8' });
  assert.equal(mFail.status, 1);

  // metrics --prompts-dir with --allow-unmeasured exits 0 and writes baseline
  const mOk = spawnSync(process.execPath, [CLI, 'metrics', '--prompts-dir', promptsDir, '--stage', '6c', '--allow-unmeasured', '--out', baseOut], { encoding: 'utf8' });
  assert.equal(mOk.status, 0, mOk.stderr || mOk.stdout);

  // live-audit with --require-phrase unknown_recipe (not_observed) exits 1
  const aFail = spawnSync(process.execPath, [CLI, 'live-audit', '--prompts-dir', promptsDir, '--plan', plan, '--stage', '6c', '--baseline', baseOut, '--allow-unmeasured', '--require-phrase', 'unknown_recipe'], { encoding: 'utf8' });
  assert.equal(aFail.status, 1);

  // live-audit without --require-phrase exits 0
  const aOk = spawnSync(process.execPath, [CLI, 'live-audit', '--prompts-dir', promptsDir, '--plan', plan, '--stage', '6c', '--baseline', baseOut, '--allow-unmeasured'], { encoding: 'utf8' });
  assert.equal(aOk.status, 0, aOk.stderr || aOk.stdout);

  // misread extract with missing prompts-dir exits 1; with valid prompts-dir exits 0
  const exFail = spawnSync(process.execPath, [CLI, 'misread', '--plan', plan, '--prompts-dir', path.join(T, 'missing-prompts'), '--run-id', 'x'], { encoding: 'utf8' });
  assert.equal(exFail.status, 1);
  const exOk = spawnSync(process.execPath, [CLI, 'misread', '--plan', plan, '--prompts-dir', promptsDir, '--run-id', 'x'], { encoding: 'utf8' });
  assert.equal(exOk.status, 0, exOk.stderr || exOk.stdout);

  // misread --summarize with missing candidate or broken {} schema exits 1
  const candPath = path.join(T, 'cands.json');
  const judgedPath = path.join(T, 'judged.json');
  fs.writeFileSync(candPath, JSON.stringify({}));
  fs.writeFileSync(judgedPath, JSON.stringify([]));
  const sBroken = spawnSync(process.execPath, [CLI, 'misread', '--summarize', '--candidates', candPath, '--judged', judgedPath], { encoding: 'utf8' });
  assert.equal(sBroken.status, 1);

  fs.writeFileSync(candPath, JSON.stringify({ run_id: 'x', total_turns: 1, scanned_turns: 1, candidate_count: 1, candidates: [{ id: 'claude-r1', member: 'claude', dropped_chunks: [] }] }));
  fs.writeFileSync(judgedPath, JSON.stringify([]));
  const sFail = spawnSync(process.execPath, [CLI, 'misread', '--summarize', '--candidates', candPath, '--judged', judgedPath], { encoding: 'utf8' });
  assert.equal(sFail.status, 1);

  fs.writeFileSync(judgedPath, JSON.stringify([{ id: 'claude-r1', category: '오독 아님' }]));
  const sOk = spawnSync(process.execPath, [CLI, 'misread', '--summarize', '--candidates', candPath, '--judged', judgedPath], { encoding: 'utf8' });
  assert.equal(sOk.status, 0, sOk.stderr || sOk.stdout);
});
