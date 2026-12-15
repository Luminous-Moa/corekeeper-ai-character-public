// misread.mjs — symptom-based misread candidate extraction (branches 1-3), deterministic blind sample pack generation
// for symptomless misread review, and exhaustive classification summary (--summarize).
// Pure local file analysis: zero LLM, network, or subprocess calls.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { parsePrompt, splitPromptParts } from './facts.mjs';
import { toCanonicalFlat } from './report-shape.mjs';

const canonRep = (report) => (report && typeof report === 'object' ? toCanonicalFlat(report).flat : null);
const triggerOf = (row, report) => row?.trigger ?? canonRep(report)?.trigger ?? null;
const hasBlockedStepEnd = (nextReport, rawNextReport = null) => {
  const nr = canonRep(nextReport);
  if (/^막힘/.test(String(nr?.why_ended || ''))) return true;
  const raw = rawNextReport || nextReport;
  if (Array.isArray(raw?.timeline)) {
    return raw.timeline.some((it) => it && typeof it === 'object' && it.kind === 'step_end' && (it.outcome === 'blocked' || it.outcome === '막힘'));
  }
  return false;
};

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const BRIEF_FILE = path.join(HERE, 'sample-reader-brief.md');
export const MISREAD_CLASSES = [
  '새 꼴 오독',
  '빠진 규칙 덩어리 탓 오독(F1-3)',
  '기존/미손댐 칸 오독',
  '형식 거절',
  '오독 아님',
];

// Chunks whose semantic misread cannot be decided by deterministic answer keys alone (delegated to sample reading).
export const UNMAPPED_CHUNKS = [
  {
    chunk: 'b.valuable',
    status: '미대응(표본 읽기 몫)',
    why: 'plan.jsonl answer has no valuable key; detecting valuable-item misuse requires reading report and answer semantics',
  },
  {
    chunk: 'b.r.mates',
    status: '미대응(표본 읽기 몫)',
    why: 'judging whether say/goal responded inappropriately to an AI teammate chat line requires semantic reading',
  },
];

// Deterministic rules for the 13 mappable chunks out of 15 in brief-sections.json / dropRules.
export const MAPPED_CHUNK_RULES = {
  'b.do.farm': ({ ans }) => ans?.goal?.do === 'farm' || (Array.isArray(ans?.plan) && ans.plan.some((s) => s?.do === 'farm')) || Boolean(ans?.farm_plan),
  'b.do.cook': ({ ans }) => ans?.goal?.do === 'cook' || (Array.isArray(ans?.plan) && ans.plan.some((s) => s?.do === 'cook')),
  'b.do.maintain': ({ ans }) => ans?.goal?.do === 'maintain' || (Array.isArray(ans?.plan) && ans.plan.some((s) => s?.do === 'maintain')),
  'b.do.grave': ({ ans }) => ['recover_grave', 'grave'].includes(ans?.goal?.do) || (Array.isArray(ans?.plan) && ans.plan.some((s) => ['recover_grave', 'grave'].includes(s?.do))),
  'b.avoid': ({ ans }) => ans?.avoid != null,
  'b.base': ({ ans }) => ans?.base != null,
  'b.problem': ({ ans }) => ans?.problem != null,
  'b.r.problem': ({ ans, row, report }) => ans?.problem != null || ['fight_end', 'goal_stalled'].includes(triggerOf(row, report)),
  'b.r.stalled': ({ ans, row, report, nextReport, rawNextReport }) => {
    const nr = canonRep(nextReport);
    return ['goal_stalled', 'plan_step_failed', 'retry', 'action_replan'].includes(triggerOf(row, report))
      && (ans?.decision === 'keep' || hasBlockedStepEnd(nextReport, rawNextReport) || Boolean(nr?.last_answer_rejected));
  },
  'b.r.periodic': ({ ans, row, report }) => triggerOf(row, report) === 'periodic' && ans?.decision === 'set',
  'b.recall': ({ row }) => (row?.rounds || 0) > 0,
  'b.r.share': ({ ans }) => {
    const isShare = (s) => ['take', 'store'].includes(s?.do) && String(s?.where || '').includes('base');
    return isShare(ans?.goal) || (Array.isArray(ans?.plan) && ans.plan.some(isShare));
  },
  'b.r.host': ({ ans }) => (typeof ans?.order === 'string' ? ans.order.trim().length > 0 : ans?.order != null) || (Array.isArray(ans?.orders) && ans.orders.length > 0),
};

function readJsonl(file) {
  if (!file || !fs.existsSync(file)) throw new Error(`missing plan log: ${file}`);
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

function indexPrompts(promptsDir) {
  const byKey = new Map();
  if (!promptsDir || !fs.existsSync(promptsDir)) return byKey;
  const files = fs.readdirSync(promptsDir).filter((f) => f.endsWith('.txt')).sort();
  for (const f of files) {
    const full = path.join(promptsDir, f);
    const text = fs.readFileSync(full, 'utf8');
    let key = null;
    const mName = f.match(/-([a-z0-9_]+)-r(\d+)-/i);
    if (mName) key = `${mName[1]}-r${mName[2]}`;
    else {
      const mHdr = text.match(/^# member (\S+) .* report (\d+)/m);
      if (mHdr) key = `${mHdr[1]}-r${mHdr[2]}`;
    }
    if (key) {
      const parsed = parsePrompt(text);
      byKey.set(key, { file: f, fullPath: full, text, report: canonRep(parsed?.report), rawReport: parsed?.report || null });
    }
  }
  return byKey;
}

const repeatSignature = (ans) => {
  if (!ans || !ans.decision || ans.decision === 'keep') return null;
  return [ans.decision, ans.goal?.do || '', ans.goal?.item || '', ans.goal?.where || ''].join('|');
};

const sha256Hex = (data) => crypto.createHash('sha256').update(data).digest('hex');

export function extractMisread({
  plan,
  promptsDir = null,
  runId = 'run',
  seed = null,
  repeatThreshold = 2,
  samplePerMember = 5,
  out = null,
  sampleOut = null,
  briefFile = BRIEF_FILE,
} = {}) {
  const parsedLog = readJsonl(plan);
  const rows = parsedLog.rows.filter((o) => o.member && o.event !== 'start');
  const promptsDirExists = Boolean(promptsDir && fs.existsSync(promptsDir));
  const promptIndex = indexPrompts(promptsDir);
  const total_turns = rows.length;
  const isSkippedRow = (r) => r.error === 'aborted' || (r.cli == null && r.model == null);
  const skipped = rows.filter(isSkippedRow);
  const scanned = rows.filter((r) => !isSkippedRow(r));
  const skipped_turns = skipped.length;
  const scanned_turns = scanned.length;

  // Keep full per-member sequence (including skipped/aborted turns) so adjacency checks never bridge across aborted or missing turns
  const byMemberAll = new Map();
  const byMember = new Map();
  let matched_prompts = 0;
  const missing_prompt_ids = [];
  for (let idx = 0; idx < rows.length; idx++) {
    const row = rows[idx];
    const id = `${row.member}-r${row.report_id}`;
    const isSkipped = isSkippedRow(row);
    const p = isSkipped ? null : (promptIndex.get(id) || null);
    if (!isSkipped) {
      if (p) matched_prompts++;
      else missing_prompt_ids.push(id);
    }
    const item = { id, row, seq: idx, skipped: isSkipped, prompt: p, report: p?.report || null, rawReport: p?.rawReport || null, ans: row.answer || null };
    if (!byMemberAll.has(row.member)) byMemberAll.set(row.member, []);
    byMemberAll.get(row.member).push(item);
    if (!isSkipped) {
      if (!byMember.has(row.member)) byMember.set(row.member, []);
      byMember.get(row.member).push(item);
    }
  }
  const sortTurns = (a, b) => ((a.row.report_id ?? a.seq) - (b.row.report_id ?? b.seq)) || (a.seq - b.seq);
  for (const list of byMemberAll.values()) list.sort(sortTurns);
  for (const list of byMember.values()) list.sort(sortTurns);

  const branches = {
    format_reject: { checked: 0, matched: 0 },
    repeat: { checked: 0, matched: 0 },
    dropped_chunk_f1_3: { checked: 0, matched: 0 },
  };
  const candMap = new Map();
  const addHit = (item, branch, detail) => {
    if (!candMap.has(item.id)) {
      candMap.set(item.id, {
        id: item.id,
        member: item.row.member,
        report_id: item.row.report_id,
        trigger: item.row.trigger || item.report?.trigger || null,
        prompt_file: item.prompt?.file || null,
        branches: [],
        dropped_chunks: [],
        reasons: [],
      });
    }
    const c = candMap.get(item.id);
    if (!c.branches.includes(branch)) c.branches.push(branch);
    if (detail.dropped_chunks) {
      for (const ch of detail.dropped_chunks) if (!c.dropped_chunks.includes(ch)) c.dropped_chunks.push(ch);
    }
    c.reasons.push(detail.reason);
  };

  for (const fullList of byMemberAll.values()) {
    let sigStreak = 0;
    let prevSig = null;
    let errStreak = 0;
    let prevScanned = null;
    for (let i = 0; i < fullList.length; i++) {
      const item = fullList[i];
      if (item.skipped) {
        sigStreak = 0;
        prevSig = null;
        errStreak = 0;
        prevScanned = null;
        continue;
      }
      if (prevScanned && typeof prevScanned.row.report_id === 'number' && typeof item.row.report_id === 'number'
        && item.row.report_id !== prevScanned.row.report_id + 1) {
        sigStreak = 0;
        prevSig = null;
        errStreak = 0;
      }
      const rawNext = i + 1 < fullList.length ? fullList[i + 1] : null;
      const isAdjacentNext = Boolean(
        rawNext
        && !rawNext.skipped
        && (typeof item.row.report_id !== 'number' || typeof rawNext.row.report_id !== 'number' || rawNext.row.report_id === item.row.report_id + 1),
      );
      const next = isAdjacentNext ? rawNext : null;
      const nextReport = next?.report || null;
      item.nextReport = nextReport;

      // Branch 1: format / rejection
      branches.format_reject.checked++;
      const b1Reasons = [];
      if (item.row.error === 'parse') b1Reasons.push('error=parse');
      if (item.row.shape_dropped) b1Reasons.push(`shape_dropped=${String(item.row.shape_dropped).slice(0, 120)}`);
      if (nextReport?.last_answer_rejected) b1Reasons.push(`next.last_answer_rejected=${String(nextReport.last_answer_rejected).slice(0, 120)}`);
      if (b1Reasons.length) {
        branches.format_reject.matched++;
        addHit(item, 'format_reject', { reason: b1Reasons.join('; ') });
      }

      // Branch 2: consecutive repeat (non-keep identical signature or repeated parse/reject error)
      branches.repeat.checked++;
      const sig = repeatSignature(item.ans);
      if (sig && sig === prevSig) sigStreak++;
      else { sigStreak = sig ? 1 : 0; prevSig = sig; }
      const isErrTurn = item.row.error === 'parse' || Boolean(item.report?.last_answer_rejected);
      errStreak = isErrTurn ? errStreak + 1 : 0;
      const b2Reasons = [];
      if (sig && sigStreak >= repeatThreshold) b2Reasons.push(`repeat_sig(${sigStreak}x): ${sig}`);
      if (errStreak >= repeatThreshold) b2Reasons.push(`repeat_error(${errStreak}x)`);
      if (b2Reasons.length) {
        branches.repeat.matched++;
        addHit(item, 'repeat', { reason: b2Reasons.join('; ') });
      }

      // Branch 3: dropped brief chunk rule mismatch (13 mappable chunks; unmapped chunks listed separately)
      const dropped = Array.isArray(item.row.select?.dropped) ? item.row.select.dropped : [];
      branches.dropped_chunk_f1_3.checked++;
      const matchedChunks = [];
      for (const ch of dropped) {
        const fn = MAPPED_CHUNK_RULES[ch];
        if (!fn) continue;
        if (fn({ ans: item.ans, row: item.row, report: item.report, nextReport, rawNextReport: next?.rawReport || null })) matchedChunks.push(ch);
      }
      if (matchedChunks.length) {
        branches.dropped_chunk_f1_3.matched++;
        addHit(item, 'dropped_chunk_f1_3', {
          dropped_chunks: matchedChunks,
          reason: `dropped chunks matched answer/turn: ${matchedChunks.join(', ')}`,
        });
      }
      prevScanned = item;
    }
  }

  const candidates = [...candMap.values()].sort((a, b) => a.member.localeCompare(b.member) || (a.report_id ?? 0) - (b.report_id ?? 0));
  const candidateIds = new Set(candidates.map((c) => c.id));

  // Deterministic blind sample selection from turns that have both prompt text and answer JSON (excluding errors, rejections, and branch 1-3 candidates)
  const effectiveSeed = String(seed || runId || 'run');
  const membersSorted = [...byMember.keys()].sort();
  const samplePoolByMember = {};
  const sampledTurns = [];
  let pool_count = 0;
  for (const m of membersSorted) {
    const pure = byMember.get(m).filter((item) => (
      Boolean(item.prompt?.text)
      && item.ans != null
      && !item.row.error
      && !item.row.shape_dropped
      && !item.report?.last_answer_rejected
      && !item.nextReport?.last_answer_rejected
      && !candidateIds.has(item.id)
    ));
    pool_count += pure.length;
    samplePoolByMember[m] = pure.length;
    const ranked = pure
      .map((item) => ({ item, score: sha256Hex(`${effectiveSeed}:${m}:${item.id}`) }))
      .sort((a, b) => (a.score < b.score ? -1 : a.score > b.score ? 1 : 0))
      .slice(0, samplePerMember)
      .map((x) => x.item)
      .sort((a, b) => (a.row.report_id ?? 0) - (b.row.report_id ?? 0));
    for (const item of ranked) sampledTurns.push(item);
  }

  const briefAbs = path.resolve(briefFile);
  const briefSha256 = fs.existsSync(briefAbs) ? sha256Hex(fs.readFileSync(briefAbs)) : null;
  const manifest = {
    run_id: runId,
    seed: effectiveSeed,
    sample_per_member: samplePerMember,
    brief_file: path.relative(process.cwd(), briefAbs).replace(/\\/g, '/'),
    brief_sha256: briefSha256,
    members: membersSorted,
    pool_by_member: samplePoolByMember,
    pool_count,
    sample_count: sampledTurns.length,
    turns: sampledTurns.map((item) => ({
      id: item.id,
      member: item.row.member,
      report_id: item.row.report_id,
      trigger: item.row.trigger || null,
      prompt_file: item.prompt?.file || null,
      pack_file: `${item.id}.md`,
    })),
  };

  if (sampleOut) {
    fs.mkdirSync(sampleOut, { recursive: true });
    fs.writeFileSync(path.join(sampleOut, 'sample-manifest.json'), JSON.stringify(manifest, null, 2) + '\n');
    const packParts = [
      `# 표본 읽기 묶음 (${runId})`,
      '',
      `- 브리프 파일: \`${manifest.brief_file}\` (SHA-256: \`${briefSha256 || 'missing'}\`)`,
      `- 씨앗: \`${effectiveSeed}\` · 멤버당 표본: ${samplePerMember} · 총 ${sampledTurns.length}턴 (모집단 ${pool_count}턴)`,
      `- 핵심 물음: "답이 보고의 값을 틀리게 읽었는가, 읽었다면 어느 칸의 어떤 글 때문인가"`,
      '',
    ];
    for (const item of sampledTurns) {
      let promptBody = item.prompt?.text || '(프롬프트 파일 없음)';
      if (item.prompt?.text) {
        try {
          const parts = splitPromptParts(item.prompt.text);
          promptBody = `===== BRIEF =====\n${parts.brief}\n===== TURN =====\n${parts.turn}`;
        } catch {
          promptBody = item.prompt.text;
        }
      }
      const turnMd = [
        `## ${item.id} (member=${item.row.member}, report_id=${item.row.report_id}, trigger=${item.row.trigger || '-'})`,
        '',
        '### 프롬프트',
        '```text',
        promptBody,
        '```',
        '',
        '### 답 (JSON)',
        '```json',
        JSON.stringify(item.ans, null, 2),
        '```',
        '',
      ].join('\n');
      fs.writeFileSync(path.join(sampleOut, `${item.id}.md`), turnMd);
      packParts.push(turnMd);
    }
    fs.writeFileSync(path.join(sampleOut, 'sample-pack.md'), packParts.join('\n'));
  }

  const extractErrors = [];
  if (parsedLog.parse_errors.length > 0) extractErrors.push(`plan.jsonl parse errors: ${parsedLog.parse_errors.length}`);
  if (!promptsDir) extractErrors.push('promptsDir not provided');
  else if (!promptsDirExists) extractErrors.push(`promptsDir does not exist: ${promptsDir}`);
  else if (promptIndex.size === 0) extractErrors.push('promptsDir has 0 prompt files');
  if (scanned_turns === 0) extractErrors.push('0 scanned decision turns');
  if (missing_prompt_ids.length > 0) extractErrors.push(`${missing_prompt_ids.length} scanned turn(s) missing prompt dump: ${missing_prompt_ids.slice(0, 10).join(', ')}`);

  const result = {
    ok: extractErrors.length === 0,
    errors: extractErrors,
    run_id: runId,
    seed: effectiveSeed,
    repeat_threshold: repeatThreshold,
    total_turns,
    scanned_turns,
    skipped_turns,
    matched_prompts,
    missing_prompts: missing_prompt_ids.length,
    missing_prompt_ids,
    parse_errors: parsedLog.parse_errors,
    branches,
    unmapped_chunks: UNMAPPED_CHUNKS,
    candidate_count: candidates.length,
    candidates,
    sample: {
      sample_per_member: samplePerMember,
      pool_count,
      sample_count: sampledTurns.length,
      brief_sha256: briefSha256,
      out_dir: sampleOut || null,
    },
  };
  if (out) {
    fs.mkdirSync(path.dirname(path.resolve(out)), { recursive: true });
    fs.writeFileSync(out, JSON.stringify(result, null, 2) + '\n');
  }
  return { result, manifest };
}

export function summarizeMisread({ candidatesData, judgedData, sampleManifest = null, sampleJudged = null, mdOut = null }) {
  const errors = [];
  if (!candidatesData || typeof candidatesData !== 'object' || Array.isArray(candidatesData)) {
    errors.push('candidatesData must be a JSON object');
  }
  const hasCandsArr = Array.isArray(candidatesData?.candidates);
  if (!hasCandsArr) errors.push('candidatesData.candidates must be an array');
  if (!Number.isInteger(candidatesData?.total_turns) || candidatesData.total_turns < 0) {
    errors.push('candidatesData.total_turns must be a non-negative integer');
  }
  if (!Number.isInteger(candidatesData?.scanned_turns) || candidatesData.scanned_turns < 0) {
    errors.push('candidatesData.scanned_turns must be a non-negative integer');
  }
  const cands = hasCandsArr ? candidatesData.candidates : [];
  if (!Number.isInteger(candidatesData?.candidate_count) || candidatesData.candidate_count !== cands.length) {
    errors.push(`candidatesData.candidate_count (${candidatesData?.candidate_count}) must equal candidates.length (${cands.length})`);
  }
  const candById = new Map();
  for (const c of cands) {
    if (!c || typeof c.id !== 'string' || !c.id.trim()) {
      errors.push('candidate entry missing non-empty string id');
      continue;
    }
    if (candById.has(c.id)) {
      errors.push(`duplicate candidate id in candidatesData: ${c.id}`);
      continue;
    }
    candById.set(c.id, c);
  }
  const judgedList = Array.isArray(judgedData) ? judgedData : (Array.isArray(judgedData?.items) ? judgedData.items : null);
  if (!judgedList) errors.push('judged data must be a JSON array');

  const seenIds = new Set();
  const by_class = Object.fromEntries(MISREAD_CLASSES.map((k) => [k, 0]));
  const by_member = {};
  const by_dropped_chunk = {};
  const examples = [];

  for (const row of judgedList || []) {
    const id = row?.id;
    const cls = row?.category ?? row?.class;
    if (!id || typeof id !== 'string') { errors.push('judged entry missing string id'); continue; }
    if (!candById.has(id)) { errors.push(`unknown candidate id in judged: ${id}`); continue; }
    if (seenIds.has(id)) { errors.push(`duplicate candidate id in judged: ${id}`); continue; }
    seenIds.add(id);
    if (!MISREAD_CLASSES.includes(cls)) { errors.push(`invalid class '${cls}' for ${id}`); continue; }
    by_class[cls]++;
    const cand = candById.get(id);
    by_member[cand.member] = (by_member[cand.member] || 0) + (cls === '오독 아님' ? 0 : 1);
    if (cls === '빠진 규칙 덩어리 탓 오독(F1-3)') {
      for (const ch of cand.dropped_chunks || []) by_dropped_chunk[ch] = (by_dropped_chunk[ch] || 0) + 1;
    }
    if (cls !== '오독 아님' && examples.length < 10) examples.push({ id, class: cls, note: row.note || '' });
  }
  for (const id of candById.keys()) {
    if (!seenIds.has(id)) errors.push(`missing candidate id in judged: ${id}`);
  }

  let sampleSummary = null;
  if (sampleJudged != null) {
    if (!sampleManifest || !Array.isArray(sampleManifest.turns)) {
      errors.push('sampleManifest with turns[] is required when sampleJudged is provided');
    } else {
      const sList = Array.isArray(sampleJudged) ? sampleJudged : (Array.isArray(sampleJudged?.items) ? sampleJudged.items : null);
      if (!sList) errors.push('sampleJudged must be a JSON array');
      const mIds = new Set(sampleManifest.turns.map((t) => t.id));
      const seenS = new Set();
      const misreadRows = [];
      for (const row of sList || []) {
        const id = row?.id;
        if (!id || !mIds.has(id)) { errors.push(`unknown sample id in sampleJudged: ${id}`); continue; }
        if (seenS.has(id)) { errors.push(`duplicate sample id in sampleJudged: ${id}`); continue; }
        seenS.add(id);
        if (typeof row.misread !== 'boolean') { errors.push(`sample '${id}' misread must be boolean`); continue; }
        if (row.misread) misreadRows.push({ id, field: row.field || null, quote: row.quote || null, note: row.note || '' });
      }
      for (const id of mIds) {
        if (!seenS.has(id)) errors.push(`missing sample id in sampleJudged: ${id}`);
      }
      sampleSummary = { total_samples: mIds.size, misread_count: misreadRows.length, items: misreadRows };
    }
  }

  const symptom_count = cands.length - (by_class['오독 아님'] || 0);
  const scanned_turns = candidatesData?.scanned_turns ?? 0;
  const total_turns = candidatesData?.total_turns ?? scanned_turns;
  const lines = [
    `## 오독 요약 (${candidatesData?.run_id || 'run'})`,
    '',
    `- 증상 판정: **증상 ${symptom_count}건 / 훑은 턴 ${scanned_turns}** (전체 결정 ${total_turns}턴, 후보 ${cands.length}건 전수 분류)`,
    ...MISREAD_CLASSES.map((k) => `  - ${k}: ${by_class[k]}건`),
  ];
  if (Object.keys(by_member).length) {
    lines.push(`- 멤버별 증상: ${Object.entries(by_member).sort().map(([m, n]) => `${m} ${n}`).join(', ')}`);
  }
  if (Object.keys(by_dropped_chunk).length) {
    lines.push(`- 빠진 규칙 덩어리별(F1-3): ${Object.entries(by_dropped_chunk).sort().map(([ch, n]) => `${ch} ${n}`).join(', ')}`);
  }
  if (examples.length) {
    lines.push(`- 대표 장면: ${examples.map((e) => `${e.id}(${e.class})`).join(', ')}`);
  }
  if (sampleSummary) {
    lines.push(`- 표본 읽기: **표본 오독 ${sampleSummary.misread_count}건 / 표본 ${sampleSummary.total_samples}턴**`);
    if (sampleSummary.items.length) {
      lines.push('', '| 턴 ID | 칸 | 원인 글 | 메모 |', '|---|---|---|---|');
      for (const it of sampleSummary.items) {
        lines.push(`| ${it.id} | ${it.field || '-'} | ${String(it.quote || '-').replace(/\|/g, '\\|')} | ${String(it.note || '-').replace(/\|/g, '\\|')} |`);
      }
    }
  } else {
    lines.push('- 표본 읽기: 미측정 (미제출)');
  }
  const markdown = lines.join('\n') + '\n';
  if (mdOut && errors.length === 0) {
    fs.mkdirSync(path.dirname(path.resolve(mdOut)), { recursive: true });
    fs.writeFileSync(mdOut, markdown);
  }
  return {
    ok: errors.length === 0,
    errors,
    total_turns,
    scanned_turns,
    candidate_count: cands.length,
    symptom_count,
    by_class,
    by_member,
    by_dropped_chunk,
    examples,
    sample: sampleSummary || { status: '미측정' },
    markdown,
  };
}
