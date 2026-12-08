// live-audit.mjs — offline live-run audit over bridge logs (prompts/, plan.jsonl, optional judge.jsonl and Player.log).
// Pure local file analysis: zero LLM or network calls. Unmeasured checks fail unless explicitly relaxed.
import fs from 'node:fs';
import path from 'node:path';
import { seatCheck } from './seatcheck.mjs';
import { parsePrompt } from './facts.mjs';
import { metricsSingle } from './metrics.mjs';

export const SIDE_WARNING_KEYS = [
  'stock_warning',
  'goal_facts_warning',
  'gear_facts_warning',
  'vitals_facts_warning',
  'world_facts_warning',
  'goal_warning',
  'gear_warning',
  'vitals_warning',
  'world_warning',
];

// Phrase / pattern checks inspected strictly against the turn's retrieved facts and # select metadata (never fixed brief).
// mode: 'expect_present' means eligible_turns > 0 && matched_turns > 0 => 'pass', matched_turns === 0 => 'fail';
//       'expect_absent'  means eligible_turns > 0 && matched_turns === 0 => 'pass', matched_turns > 0 => 'fail'.
// When eligible_turns === 0, status is always 'not_observed' (distinct from 'pass').
export const PHRASE_CHECKS = [
  {
    id: 'unknown_recipe',
    pattern: '만드는 법은 아직 모름',
    mode: 'expect_present',
    eligible: ({ sel }) => ((sel?.stops?.unknown || 0) > 0),
    match: ({ facts }) => facts.includes('만드는 법은 아직 모름'),
  },
  {
    id: 'unknown_recipe_detail',
    pattern: '만드는 법은 아직 모름 · 얻는 곳은 조회하지 않음',
    mode: 'expect_present',
    eligible: ({ sel }) => ((sel?.stops?.unknown || 0) > 0),
    match: ({ facts }) => facts.includes('만드는 법은 아직 모름 · 얻는 곳은 조회하지 않음'),
  },
  {
    id: 'host_no_recipe',
    pattern: '만드는 레시피 없음(게임 자료)',
    mode: 'expect_present',
    eligible: ({ report, sel }) => report?.trigger === 'host_said' && (sel?.facts || 0) > 0,
    match: ({ facts }) => facts.includes('만드는 레시피 없음(게임 자료)'),
  },
  {
    id: 'farm_chunk_selected',
    pattern: 'b.do.farm',
    mode: 'expect_present',
    eligible: ({ sel }) => sel?.on === true && Array.isArray(sel?.sections),
    match: ({ sel }) => Array.isArray(sel?.sections) && sel.sections.includes('b.do.farm'),
  },
  {
    id: 'select_error_phrase',
    pattern: 'select.error',
    mode: 'expect_absent',
    eligible: ({ sel }) => sel != null,
    match: ({ sel }) => Boolean(sel?.error),
  },
];

function readJsonl(file) {
  if (!file || !fs.existsSync(file)) return null;
  const rows = [];
  const parse_errors = [];
  const rawLines = fs.readFileSync(file, 'utf8').replace(/\r\n/g, '\n').split('\n');
  for (let i = 0; i < rawLines.length; i++) {
    const l = rawLines[i].trim();
    if (!l) continue;
    try { rows.push(JSON.parse(l)); }
    catch { parse_errors.push({ line: i + 1, text: l.slice(0, 120) }); }
  }
  return { rows, parse_errors };
}

function dumpIdOf(file, text) {
  const mName = file.match(/-([a-z0-9_]+)-r(\d+)-/i);
  if (mName) return `${mName[1]}-r${mName[2]}`;
  const mHdr = String(text ?? '').match(/^# member (\S+) .* report (\d+)/m);
  if (mHdr) return `${mHdr[1]}-r${mHdr[2]}`;
  return null;
}

export function parseDumpSelectHeader(text) {
  const lines = String(text ?? '').replace(/\r\n/g, '\n').split('\n');
  for (let i = 0; i < Math.min(lines.length, 10); i++) {
    const l = lines[i];
    if (l.startsWith('===== BRIEF =====')) break;
    if (l.startsWith('# select ')) {
      try { return { found: true, parsed: JSON.parse(l.slice('# select '.length)), raw: l }; }
      catch { return { found: true, parsed: null, raw: l, error: 'invalid_json' }; }
    }
  }
  return { found: false, parsed: null, raw: null };
}

function collectWarnings(sel) {
  if (!sel || typeof sel !== 'object') return [];
  const hits = [];
  for (const k of SIDE_WARNING_KEYS) {
    const v = sel[k];
    if (typeof v === 'string' && v.trim()) hits.push({ key: k, value: v.trim() });
  }
  return hits;
}

const RE_CS_EXCEPTION = /\b[A-Za-z0-9_.]*Exception:/;
const RE_CS_COMPILE_ERR = /\berror CS\d{4}\b/;
// Product HTTP log formats:
// 1. AIPlanner: PLANNER: report #N answer after ...s code={code} ...
// 2. AIBaseArea / AIBasePlan.Judge / AIBaseAreaFlow: reply #N ms=... http={code} ...
// 3. AIBrain.Loop.Cycle: DECISION #N HTTP {code} ...
const RE_HTTP_FORMATS = [
  /\bPLANNER:\s*report\s+#\d+\s+answer\b.*?\bcode=(\d+)\b/,
  /\breply\s+#\d+\b.*?\bhttp=(\d+)\b/,
  /\bDECISION\s+#\d+\s+HTTP\s+(\d+)\b/,
];

function stripBodyTail(line) {
  const idx = line.indexOf(' body=');
  return idx >= 0 ? line.slice(0, idx) : line;
}

export function auditPlayerLog(playerLog) {
  if (!playerLog) return { status: 'not_provided', ok: true, lines: 0, http_checked: 0, exceptions: [], compile_errors: [], http_errors: [] };
  if (!fs.existsSync(playerLog)) return { status: 'missing_file', ok: false, lines: 0, http_checked: 0, exceptions: [], compile_errors: [], http_errors: [] };
  const rawLines = fs.readFileSync(playerLog, 'utf8').replace(/\r\n/g, '\n').split('\n');
  const exceptions = [], compile_errors = [], http_errors = [];
  let http_checked = 0;
  for (let i = 0; i < rawLines.length; i++) {
    const inspect = stripBodyTail(rawLines[i]);
    if (RE_CS_EXCEPTION.test(inspect)) exceptions.push({ line: i + 1, text: inspect.trim().slice(0, 200) });
    if (RE_CS_COMPILE_ERR.test(inspect)) compile_errors.push({ line: i + 1, text: inspect.trim().slice(0, 200) });
    for (const re of RE_HTTP_FORMATS) {
      const m = inspect.match(re);
      if (m) {
        http_checked++;
        const code = Number(m[1]);
        if (code !== 200) http_errors.push({ line: i + 1, code, text: inspect.trim().slice(0, 200) });
        break;
      }
    }
  }
  const ok = exceptions.length === 0 && compile_errors.length === 0 && http_errors.length === 0;
  return { status: ok ? 'pass' : 'fail', ok, lines: rawLines.length, http_checked, exceptions, compile_errors, http_errors };
}

export async function liveAudit({
  promptsDir,
  plan,
  stage = null,
  judge = null,
  playerLog = null,
  repo = null,
  rev = 'HEAD',
  baseline = null,
  allowUnmeasured = false,
  allowPerson = false,
  requirePhrase = [],
  phraseChecks = PHRASE_CHECKS,
} = {}) {
  const failures = [];
  const promptFiles = promptsDir && fs.existsSync(promptsDir)
    ? fs.readdirSync(promptsDir).filter((f) => f.endsWith('.txt')).sort()
    : [];
  const promptsOk = Boolean(promptsDir && fs.existsSync(promptsDir) && promptFiles.length > 0);
  if (!promptsOk) failures.push({ check: 'promptsDir', reason: !promptsDir || !fs.existsSync(promptsDir) ? 'missing directory' : '0 prompt files' });

  // Seat check (plan mandatory; judge optional)
  const seats = seatCheck({ plan: plan || null, judge: judge || null });
  if (!plan) {
    seats.ok = false;
    failures.push({ check: 'plan', reason: 'plan.jsonl path not provided' });
  } else if (!seats.ok) {
    failures.push({ check: 'seats', reason: 'seat check failed (missing file, 0 called rows, parse errors, or banned/invalid cli/via/model)' });
  }

  // JSONL parse error accounting for plan.jsonl and optional judge.jsonl
  const planParsed = readJsonl(plan);
  const judgeParsed = judge ? readJsonl(judge) : null;
  const planParseErrors = planParsed?.parse_errors || [];
  const judgeParseErrors = judgeParsed?.parse_errors || [];
  const parseErrorsTotal = planParseErrors.length + judgeParseErrors.length;
  if (parseErrorsTotal > 0) {
    failures.push({
      check: 'parse_errors',
      reason: `plan=${planParseErrors.length}, judge=${judgeParseErrors.length}`,
    });
  }

  // Select health & side-fact warnings from called decision rows in plan.jsonl and prompt dump headers
  const decisionRows = (planParsed?.rows || []).filter((o) => o.member && o.event !== 'start');
  const calledRows = decisionRows.filter((o) => o.cli != null || o.model != null);
  const skippedSelectRows = decisionRows.length - calledRows.length;
  const selectBadPlan = [];
  const warnings = [];
  const planIdCounts = new Map();
  for (const row of calledRows) {
    const id = `${row.member}-r${row.report_id}`;
    planIdCounts.set(id, (planIdCounts.get(id) || 0) + 1);
    if (row.select?.on !== true || (typeof row.select?.error === 'string' && row.select.error.trim())) {
      selectBadPlan.push({ member: row.member, report_id: row.report_id, select_on: row.select?.on ?? null, error: row.select?.error ?? null });
    }
    for (const w of collectWarnings(row.select)) {
      warnings.push({ source: 'plan.jsonl', member: row.member, report_id: row.report_id, ...w });
    }
  }

  const missingSelectHeaders = [];
  const parsedDumps = [];
  const dumpIdFiles = new Map();
  const unidentifiedDumps = [];
  for (const f of promptFiles) {
    const text = fs.readFileSync(path.join(promptsDir, f), 'utf8');
    const id = dumpIdOf(f, text);
    if (!id) unidentifiedDumps.push(f);
    else {
      if (!dumpIdFiles.has(id)) dumpIdFiles.set(id, []);
      dumpIdFiles.get(id).push(f);
    }
    const hdr = parseDumpSelectHeader(text);
    if (!hdr.found || !hdr.parsed) {
      missingSelectHeaders.push({ file: f, reason: hdr.found ? 'invalid_json' : 'missing_header' });
    } else if (hdr.parsed.on !== true || (typeof hdr.parsed.error === 'string' && hdr.parsed.error.trim())) {
      missingSelectHeaders.push({ file: f, reason: hdr.parsed.on !== true ? 'select_off' : `select_error:${hdr.parsed.error}` });
    } else {
      for (const w of collectWarnings(hdr.parsed)) {
        warnings.push({ source: f, ...w });
      }
    }
    const parsed = parsePrompt(text);
    parsedDumps.push({ file: f, id, sel: hdr.parsed, report: parsed?.report || null, facts: parsed?.facts || '', lead: parsed?.lead || '' });
  }
  const selectOk = selectBadPlan.length === 0 && missingSelectHeaders.length === 0 && calledRows.length > 0;
  if (!selectOk) {
    failures.push({
      check: 'select',
      reason: `bad_plan_rows=${selectBadPlan.length}, bad_dump_headers=${missingSelectHeaders.length}, called_rows=${calledRows.length}`,
    });
  }
  if (warnings.length > 0) {
    failures.push({ check: 'side_warnings', reason: `${warnings.length} side-fact warning(s)` });
  }

  // Cross-check (member, report_id) between called plan rows and prompt dumps
  const duplicatePlanIds = [...planIdCounts.entries()].filter(([, c]) => c > 1).map(([id]) => id).sort();
  const duplicateDumpIds = [...dumpIdFiles.entries()].filter(([, fsList]) => fsList.length > 1).map(([id]) => id).sort();
  const unmatchedPlanIds = [...planIdCounts.keys()].filter((id) => !dumpIdFiles.has(id)).sort();
  const unmatchedDumpIds = [...dumpIdFiles.keys()].filter((id) => !planIdCounts.has(id)).sort();
  const matchedIds = [...planIdCounts.keys()].filter((id) => dumpIdFiles.has(id)).sort();
  const idMatchOk = unidentifiedDumps.length === 0
    && duplicatePlanIds.length === 0
    && duplicateDumpIds.length === 0
    && unmatchedPlanIds.length === 0
    && unmatchedDumpIds.length === 0;
  if (!idMatchOk) {
    failures.push({
      check: 'id_match',
      reason: `unmatched_plan=${unmatchedPlanIds.length}, unmatched_dump=${unmatchedDumpIds.length}, dup_plan=${duplicatePlanIds.length}, dup_dump=${duplicateDumpIds.length}, unidentified_dumps=${unidentifiedDumps.length}`,
    });
  }

  // Player.log (optional)
  const player = auditPlayerLog(playerLog);
  if (!player.ok) failures.push({ check: 'player_log', reason: player.status === 'missing_file' ? 'missing Player.log' : `exceptions=${player.exceptions.length}, compile=${player.compile_errors.length}, http=${player.http_errors.length}` });

  // Optional static rereads check via dynamic import only when repo is specified
  let rereadsInfo = null;
  if (repo) {
    const { readerOf, checkAnchors, counts, scriptsOf, renderClosure } = await import('./rereads.mjs');
    const read = readerOf({ repo: path.resolve(repo), rev });
    const anchors = checkAnchors(read);
    const rc = renderClosure(scriptsOf({ repo: path.resolve(repo), rev }));
    rereadsInfo = { anchors: { checked: anchors.checked, missing: anchors.missing, absent: anchors.absent }, counts: counts(read), render_closure: { places: rc.places, functions: rc.functions } };
  }

  // Structural metrics (metricsSingle)
  const baselineObj = typeof baseline === 'string'
    ? (fs.existsSync(baseline) ? JSON.parse(fs.readFileSync(baseline, 'utf8')) : null)
    : baseline;
  const metrics = metricsSingle({
    promptsDir,
    stage,
    rereads: rereadsInfo,
    baseline: baselineObj,
    allowUnmeasured,
    allowPerson,
  });
  if (!metrics.ok) failures.push({ check: 'metrics', reason: metrics.failed_rules.map((x) => `${x.rule}=${x.value}`).join('; ') || 'metrics failed' });

  // Phrase / pattern checks (non-blocking by default; required IDs enforce status === 'pass')
  const phrases = phraseChecks.map((pc) => {
    let eligible_turns = 0;
    let matched_turns = 0;
    for (const d of parsedDumps) {
      if (pc.eligible(d)) {
        eligible_turns++;
        if (pc.match(d)) matched_turns++;
      }
    }
    let status;
    if (eligible_turns === 0) status = 'not_observed';
    else if (pc.mode === 'expect_absent') status = matched_turns === 0 ? 'pass' : 'fail';
    else status = matched_turns > 0 ? 'pass' : 'fail';
    return { id: pc.id, pattern: pc.pattern, mode: pc.mode, eligible_turns, matched_turns, status };
  });
  const phraseById = new Map(phrases.map((p) => [p.id, p]));
  const required_phrases = [];
  for (const reqId of requirePhrase || []) {
    const p = phraseById.get(reqId);
    if (!p) {
      required_phrases.push({ id: reqId, ok: false, status: 'unknown_phrase_id' });
      failures.push({ check: 'phrase', reason: `unknown required phrase id '${reqId}'` });
    } else if (p.status !== 'pass') {
      required_phrases.push({ id: reqId, ok: false, status: p.status });
      failures.push({ check: 'phrase', reason: `required phrase '${reqId}' status=${p.status} (eligible=${p.eligible_turns}, matched=${p.matched_turns})` });
    } else {
      required_phrases.push({ id: reqId, ok: true, status: p.status });
    }
  }

  return {
    ok: failures.length === 0,
    prompts: { dir: promptsDir || null, files: promptFiles.length, ok: promptsOk },
    seats,
    judge_status: judge ? (seats.judge && typeof seats.judge === 'object' ? 'checked' : 'missing_file') : 'not_provided',
    parse_errors: { ok: parseErrorsTotal === 0, count: parseErrorsTotal, plan: planParseErrors, judge: judgeParseErrors },
    select: { ok: selectOk, decision_rows: decisionRows.length, called_rows: calledRows.length, skipped_select_rows: skippedSelectRows, bad_plan_rows: selectBadPlan, missing_dump_headers: missingSelectHeaders },
    id_match: {
      ok: idMatchOk,
      matched: matchedIds.length,
      unmatched_plan_ids: unmatchedPlanIds,
      unmatched_dump_ids: unmatchedDumpIds,
      duplicate_plan_ids: duplicatePlanIds,
      duplicate_dump_ids: duplicateDumpIds,
      unidentified_dumps: unidentifiedDumps,
    },
    side_warnings: { ok: warnings.length === 0, count: warnings.length, items: warnings },
    player_log: player,
    metrics,
    phrases,
    required_phrases,
    failures,
  };
}
