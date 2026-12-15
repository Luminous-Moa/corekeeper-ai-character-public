// live-audit.mjs — offline live-run audit over bridge logs (prompts/, plan.jsonl, optional judge.jsonl and Player.log).
// Pure local file analysis: zero LLM or network calls. Unmeasured checks fail unless explicitly relaxed.
import fs from 'node:fs';
import path from 'node:path';
import { seatCheck } from './seatcheck.mjs';
import { parsePrompt, EXEC_LOWER_LEAK_7B_PATTERNS, LIFE_MENU_LEAK_7B_PATTERNS, hasExecLowerLeak7b, findReplanNoise7b, hasReplanNoise7b, hasLifeMenuLeak7b } from './facts.mjs';
import { toCanonicalFlat } from './report-shape.mjs';
import { metricsSingle } from './metrics.mjs';

const canonRep = (report) => (report && typeof report === 'object' ? toCanonicalFlat(report).flat : null);

export const SIDE_WARNING_KEYS = [
  'stock_warning',
  'goal_facts_warning',
  'events_facts_warning',
  'gear_facts_warning',
  'vitals_facts_warning',
  'world_facts_warning',
  'obs_facts_warning',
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
    eligible: ({ report, sel }) => canonRep(report)?.trigger === 'host_said' && (sel?.facts || 0) > 0,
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
  {
    id: 'e2_lower_leak',
    pattern: 'E2 아래층 잡음 누출 0건',
    mode: 'expect_absent',
    eligible: ({ report, lowerEvidence }) => {
      const r = canonRep(report);
      if (!r) return false;
      const eo = typeof r.execution_observation === 'string' ? r.execution_observation.trim() : '';
      if (eo && eo !== '없음') return true;
      return (lowerEvidence?.e2_lower || 0) > 0;
    },
    match: ({ report }) => hasExecLowerLeak7b(report),
  },
  {
    id: 'e3_replan_noise',
    pattern: 'E3 재계획 잡음 0건',
    mode: 'expect_absent',
    eligible: ({ report }) => {
      const r = canonRep(report);
      if (!r) return false;
      if (r.trigger === 'action_replan') return true;
      const evs = Array.isArray(r.events) ? r.events : [];
      return evs.some((e) => /^(?:호스트 따라가기 실패|행동 판단기가 재계획 요청:|진척 없는 반복|채집·이동 목록을 몸 행동 없이|현장 이탈 선택 전에 미검토 자원 기회:|현재 채집 전제 상실|정비 장비를 잃음|자동 가공 꺼내기 정체|원래 부탁 #.*완료 선언을 보류함|가기:|탐험:|이동:|귀환:|무덤:|따라가기:|지목 상자 접근:|상자 접근:|제작대 접근:|가공 시설 접근:|놓기 자리 접근:|요리 솥 접근:|농사 자리 접근:|정비 시설 접근:)/.test(String(e ?? '')));
    },
    match: ({ report }) => hasReplanNoise7b(report),
  },
  {
    id: 'e3_replan_move_hp',
    pattern: 'E3 이동·상자 접근 재계획 체력·배고픔 0건',
    mode: 'expect_absent',
    eligible: ({ report }) => {
      const r = canonRep(report);
      if (!r) return false;
      const evs = Array.isArray(r.events) ? r.events : [];
      if (evs.some((e) => /^(?:탐험|가기|이동|귀환|무덤|따라가기|지목 상자 접근|상자 접근|제작대 접근|가공 시설 접근|놓기 자리 접근|요리 솥 접근|농사 자리 접근|정비 시설 접근):/.test(String(e ?? '')))) return true;
      const why = typeof r.why_ended === 'string' ? r.why_ended : '';
      return /(?:지목 상자|상자|제작대|가공 시설|놓기 자리|요리 솥|농사 자리|정비 시설) 접근:/.test(why);
    },
    match: ({ report }) => findReplanNoise7b(report).some((h) => h.tag === 'move_hp'),
  },
  {
    id: 'e3_replan_rare_tail',
    pattern: 'E3 현장 이탈 미검토 자원 기회 안내 꼬리 0건',
    mode: 'expect_absent',
    eligible: ({ report }) => {
      const r = canonRep(report);
      if (!r) return false;
      const evs = Array.isArray(r.events) ? r.events : [];
      return evs.some((e) => String(e ?? '').startsWith('현장 이탈 선택 전에 미검토 자원 기회:'));
    },
    match: ({ report }) => findReplanNoise7b(report).some((h) => h.tag === 'rare_tail'),
  },
  {
    id: 'e3_replan_goal_rev',
    pattern: 'E3 원래 부탁 완료 선언 보류 목표 세대 0건',
    mode: 'expect_absent',
    eligible: ({ report }) => {
      const r = canonRep(report);
      if (!r) return false;
      const evs = Array.isArray(r.events) ? r.events : [];
      return evs.some((e) => /^원래 부탁 #.*완료 선언을 보류함/.test(String(e ?? '')));
    },
    match: ({ report }) => findReplanNoise7b(report).some((h) => h.tag === 'goal_rev'),
  },
  {
    id: 'life_menu_leak',
    pattern: '생활 목록 메뉴 상태 누출 0건',
    mode: 'expect_absent',
    eligible: ({ report, lowerEvidence }) => {
      if (!report || typeof report !== 'object') return false;
      if (hasLifeMenuLeak7b(report)) return true;
      return (lowerEvidence?.life_menu || 0) > 0;
    },
    match: ({ report }) => hasLifeMenuLeak7b(report),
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

const RE_LOWER_E2_EXTRA = /명시 확보 조건으로 추가 몸 입력 보류:/;
const RE_LOWER_LIFE_MENU_EXTRA = /\bLIFE VIEW:|\bLIFE:\s*list\s+(?:closed|open\s+held)\b/;

export function scanLowerEvidence({ playerLog = null, lowerLogs = [], lowerLines = [] } = {}) {
  let e2_lower = 0;
  let life_menu = 0;
  let sources = 0;
  const missing_files = [];

  const scanText = (text) => {
    const lines = String(text ?? '').replace(/\r\n/g, '\n').split('\n');
    for (const line of lines) {
      if (!line) continue;
      if (EXEC_LOWER_LEAK_7B_PATTERNS.some((p) => line.includes(p.text)) || RE_LOWER_E2_EXTRA.test(line)) {
        e2_lower++;
      }
      if (LIFE_MENU_LEAK_7B_PATTERNS.some((p) => line.includes(p.text)) || RE_LOWER_LIFE_MENU_EXTRA.test(line)) {
        life_menu++;
      }
    }
  };

  if (playerLog && fs.existsSync(playerLog)) {
    sources++;
    scanText(fs.readFileSync(playerLog, 'utf8'));
  }
  const logList = Array.isArray(lowerLogs) ? lowerLogs : (lowerLogs ? [lowerLogs] : []);
  for (const lf of logList) {
    if (!lf) continue;
    if (!fs.existsSync(lf)) {
      missing_files.push(lf);
      continue;
    }
    sources++;
    scanText(fs.readFileSync(lf, 'utf8'));
  }
  if (Array.isArray(lowerLines) && lowerLines.length > 0) {
    sources++;
    scanText(lowerLines.join('\n'));
  }
  return { e2_lower, life_menu, sources, missing_files };
}

export async function liveAudit({
  promptsDir,
  plan,
  stage = null,
  judge = null,
  playerLog = null,
  lowerLogs = [],
  lowerLines = [],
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
    const report = canonRep(parsed?.report);
    parsedDumps.push({ file: f, id, sel: hdr.parsed, report, facts: parsed?.facts || '', lead: parsed?.lead || '' });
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

  // Player.log (optional) and lower-layer occurrence evidence
  const player = auditPlayerLog(playerLog);
  if (!player.ok) failures.push({ check: 'player_log', reason: player.status === 'missing_file' ? 'missing Player.log' : `exceptions=${player.exceptions.length}, compile=${player.compile_errors.length}, http=${player.http_errors.length}` });
  const lowerEvidence = scanLowerEvidence({ playerLog, lowerLogs, lowerLines });
  if (lowerEvidence.missing_files.length > 0) {
    failures.push({ check: 'lower_logs', reason: `missing lower log file(s): ${lowerEvidence.missing_files.join(', ')}` });
  }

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
      const ctx = { ...d, lowerEvidence };
      if (pc.eligible(ctx)) {
        eligible_turns++;
        if (pc.match(ctx)) matched_turns++;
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
    lower_evidence: lowerEvidence,
    metrics,
    phrases,
    required_phrases,
    failures,
  };
}
