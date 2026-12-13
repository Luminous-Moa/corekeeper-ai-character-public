// Measured original charges and fixed-response replay sizes are separate series.
import fs from 'node:fs';
import path from 'node:path';
import { isDeepStrictEqual } from 'node:util';
import { sha } from './memory-recall-history.mjs';
import { normalizeFrontLog } from './front-log.mjs';
import { firstK1, secondK1, parts, foldable, missingEvidence, retainedFacts, checkHarvestControls } from './memory-recall-checks.mjs';

function usage(u) {
  if (!u) return null;
  const cached = u.cached ?? u.cache_read ?? null;
  const write = u.cache_write ?? null;
  // Historical Claude records used 'in' for the non-cache input; current 'input' includes
  // reads and writes. A provider that reports just reads supplies no separate write measure.
  const uncached = u.in ?? (u.input != null && cached != null ? u.input - cached - (write ?? 0) : null);
  return { input: u.input ?? null, cacheRead: cached, cacheWrite: write, uncached,
    output: u.output ?? u.out ?? null, reasoning: u.reasoning ?? null, apiMs: u.api_ms ?? null, usd: u.cost_usd ?? null };
}

function cost(front, plan) {
  const f = normalizeFrontLog(front);
  const recorded = plan.calls.map((c, i) => ({ step: c.fail_reask ? 'recheck' : i === 0 ? 'decision' : 'retry',
    ms: c.ms, usage: usage(c.usage) }));
  if (f.query_gen_ms != null) recorded.unshift({ step: 'query', ms: f.query_gen_ms, usage: usage(f.query_gen_usage) });
  const gate = f.reuse || f.gate_shared ? 0 : f.gate_n;
  const charges = recorded.map(c => c.usage?.usd).filter(Number.isFinite);
  return { model: plan.model, cli: plan.cli, gate: { requested: gate, received: f.gate_got ?? null,
    ms: f.gate_ms ?? null, usage: null }, recorded, upperCalls: plan.calls.length,
    modelRequests: recorded.length + gate, frontMs: f.total_ms, bridgeMs: plan.total_ms, lookupMs: f.query_ms ?? null,
    directCalls: plan.rounds, directMs: plan.rounds === 0 ? 0 : null, confirmedCharges: charges.length,
    confirmedUsd: charges.length ? charges.reduce((a, b) => a + b, 0) : null,
    totalUsd: gate || charges.length !== recorded.length ? null : charges.reduce((a, b) => a + b, 0),
    utteranceToFirstValidMs: null, utteranceToFinalMs: null, utteranceToFirstActionMs: null, answerCorrect: null, actionCorrect: null };
}

const refs = text => (text || '').match(/\b(?:e:\d+|r:[\da-f]+\.\d+)\b/gi) ?? [];
const ids = text => [...new Set(refs(text))];
const absent = (a, b) => a.filter(id => !b.includes(id));

// Only coordinates attached to this harvest count. An end tile or a bounding rectangle
// that also contains attractor cells cannot substitute for the exact successful set.
function harvestLocation(block) {
  const line = parts(block)[0]?.split('\n').find(s => s.includes('r:2ad446bb.642') && s.includes('수확'));
  const actual = new Set();
  for (const [, x, x2, y, y2] of line?.matchAll(/x=(-?\d+)(?:…(-?\d+))? y=(-?\d+)(?:…(-?\d+))?/g) ?? []) {
    const right = Number(x2 ?? x), end = Number(y2 ?? y);
    if (right < +x || end < +y || right - x > 12 || end - y > 12) return false;
    for (let i = +x; i <= right; i++) for (let j = +y; j <= end; j++) actual.add(`${i},${j}`);
  }
  const H = ['14,-5', '14,-4', '15,-4', '15,-5', '15,-6', '15,-7', '16,-6', '16,-5', '16,-4', '17,-4', '17,-5', '17,-6'];
  return actual.size === H.length && H.every(point => actual.has(point));
}

// Within near, split the body from the existing aggregate and its optional suggestion.
// Keep the closing parenthesis in the aggregate so removing only the suggestion is measured exactly.
function outputSizes(block, results) {
  const sections = parts(block);
  return results.map(({ q, target, chars }, i) => {
    const section = sections[i] ?? '';
    const summary = q === 'near' ? section.split('\n').find(line => line.startsWith('(줄 ') && line.includes('종류만 셈')) || '' : '';
    const advice = summary.match(/ — .*?(?=\)$)/)?.[0] || '';
    return { q, target, raw: chars, visible: section.length, body: section.length - summary.length,
      count: summary.length - advice.length, hint: advice.length, summary };
  });
}

function sizes(f, brief, turn, block) {
  const c = refs(block);
  const report = turn.split('이번 구간 보고(JSON):\n')[1]?.split('\n')[0] ?? '';
  return { before: f.result_chars ?? 0, automatic: block.length, system: brief.length, firstTurn: turn.length, total: brief.length + turn.length,
    systemHash: sha(brief), turnHash: sha(turn), automaticHash: sha(block), results: f.results ?? [], countCut: f.count_cut ?? 0,
    charCut: f.cut_chars ?? 0, entryCut: f.entry_cut ?? 0, identifiers: [...new Set(c)], repeatedReferences: c.length - new Set(c).size,
    alsoInReport: ids(report).filter(id => c.includes(id)), firstTurnIdentifiers: ids(turn) };
}

export function measures(row, p, result, a, checks, previous) {
  const { front, plan } = row;
  const original = sizes(front, p.original.brief, p.original.turn, p.frozen);
  const current = sizes(result.log, a.brief, a.turn, result.block);
  current.retainedFacts = [result.block, a.turn].every(text => retainedFacts(row.id, text));
  if (row.key.plate.startsWith('K1')) {
    current.outputs = outputSizes(result.block, current.results);
    original.outputs = outputSizes(p.frozen, original.results);
  }
  if (row.key.plate === 'K1-1') {
    const auto = firstK1(result.block), final = firstK1(a.turn);
    current.kept = auto.kept.filter(id => final.kept.includes(id));
    current.smeltVisible = [...new Set([...auto.smeltVisible, ...final.smeltVisible])];
    current.work = auto.work && final.work;
    current.foldable = foldable(row.events);
    current.ruleMissOneLine = [result.block, a.turn].every(text =>
      parts(text)[2]?.split('\n').slice(1).join('\n') === '이 낱말에 맞는 공개 규칙 없음');
  }
  if (row.key.plate === 'K1-2') {
    current.harvestExact = harvestLocation(result.block) && harvestLocation(a.turn);
    current.autoEvidence = secondK1(result.block, current.results);
    current.finalEvidence = secondK1(a.turn, current.results);
    if (current.finalEvidence.observedZero && current.finalEvidence.pastOnly) checkHarvestControls(a.turn, current.results);
    current.evidence = current.autoEvidence.evidence.filter(n => current.finalEvidence.evidence.includes(n));
  }
  const saved = { direct: plan.rounds, reasked: !!plan.fail_recheck?.reasked, groups: row.recheck?.groups ?? [],
    present: row.recheck?.present ?? 0, asked_groups: row.recheck?.asked_groups ?? [] };
  const delta = previous ? differences(current, checks, previous.current, previous.checks) : null;
  return { original, current, checks, saved, delta, historical: cost(front, plan), comparedToOriginal: differences(current, checks, original, saved) };
}

function differences(current, checks, before, saved) {
  return { ...Object.fromEntries(['before', 'automatic', 'system', 'firstTurn', 'total'].map(k => [k, current[k] - before[k]])),
    sameBlock: current.automaticHash === before.automaticHash, sameTurn: current.turnHash === before.turnHash,
    sameSystem: current.systemHash === before.systemHash, missing: absent(before.identifiers, current.identifiers),
    added: absent(current.identifiers, before.identifiers), missingInTurn: absent(before.firstTurnIdentifiers, current.firstTurnIdentifiers),
    extraRecall: checks.direct > saved.direct, extraRecheck: checks.reasked && !saved.reasked,
    recheckChanged: !['groups', 'present', 'asked_groups', 'reasked'].every(k => isDeepStrictEqual(checks[k], saved[k])),
    queryChanges: current.results.map((r, i) => {
      const prior = before.outputs?.[i];
      const sizes = prior ? Object.fromEntries(['visible', 'body', 'count', 'hint'].map(k => [k, current.outputs[i][k] - prior[k]])) : {};
      return { q: r.q, target: r.target, chars: r.chars - before.results[i].chars, ...sizes,
        hits: r.hits - before.results[i].hits, errorChanged: r.err !== before.results[i].err };
    }) };
}

function stats(values) {
  const v = values.filter(Number.isFinite).sort((a, b) => a - b);
  const n = v.length;
  if (!n) return { n: 0, median: null, p95: null, max: null };
  return { n, median: (v[Math.floor((n - 1) / 2)] + v[Math.floor(n / 2)]) / 2, p95: v[Math.ceil(.95 * n) - 1], max: v.at(-1) };
}

function summary(rows) {
  const out = {};
  const add = (k, fn) => out[k] = stats(rows.map(fn));
  for (const k of ['original', 'current', 'delta', 'comparedToOriginal']) {
    for (const f of ['before', 'automatic', 'system', 'firstTurn', 'total']) add(k + '.' + f, r => r[k]?.[f]);
  }
  add('original.nonemptyAutomatic', r => r.original.automatic || null);
  for (const k of ['modelRequests', 'upperCalls', 'frontMs', 'bridgeMs', 'lookupMs', 'directCalls', 'directMs',
    'confirmedUsd', 'totalUsd', 'utteranceToFirstValidMs', 'utteranceToFinalMs', 'utteranceToFirstActionMs']) add(k, r => r.historical[k]);
  add('gateMs', r => r.historical.gate.ms);
  for (const step of ['query', 'decision', 'recheck', 'retry']) {
    const calls = rows.flatMap(r => r.historical.recorded.filter(c => c.step === step));
    out[step + '.ms'] = stats(calls.map(c => c.ms));
    for (const k of ['input', 'cacheRead', 'cacheWrite', 'uncached', 'output', 'reasoning', 'usd', 'apiMs']) {
      out[step + '.' + k] = stats(calls.map(c => c.usage?.[k]));
    }
  }
  return out;
}

function appendK1(table, { against, rows }) {
  const signed = n => !Number.isFinite(n) ? '—' : n > 0 ? '+' + n : String(n);
  table.push('', '## K1 두 장면의 입력 변화', '',
    `${against ? against + ' 재생' : '기록된 원문'} 대비 글자 증감이다. 두 장면은 38건의 통계와 256자 예산에서 분리했다.`,
    '제한 전은 조회 결과 길이다. 표시 합계는 자동 본문 안에서 해당 질의가 차지한 길이다. 집계문과 그 뒤 재조회 권유를 본문에서 분리했고 질의 사이 줄바꿈과 공통 머리말은 공통 부분에 넣었다.',
    '', '| 장면 | 질의 | 제한 전 | 표시 본문 | 집계문 | 권유 | 표시 합계 |', '|---|---|---:|---:|---:|---:|---:|');
  const selected = rows.filter(r => r.key.plate.startsWith('K1'));
  for (const row of selected) {
    const d = row.delta ?? row.comparedToOriginal;
    for (const v of d.queryChanges) {
      table.push('| ' + [row.id, v.q + ' ' + v.target, ...[v.chars, v.body, v.count, v.hint, v.visible].map(signed)].join(' | ') + ' |');
    }
    const rest = d.automatic - d.queryChanges.reduce((sum, v) => sum + v.visible, 0);
    table.push(`| ${row.id} | 공통 부분 | — | — | — | — | ${signed(rest)} |`);
  }
  table.push('', '| 장면 | 자동 본문 | 시스템 | 첫 턴 | 최종 합계 |', '|---|---:|---:|---:|---:|');
  for (const row of selected) {
    const d = row.delta ?? row.comparedToOriginal;
    table.push('| ' + [row.id, ...[d.automatic, d.system, d.firstTurn, d.total].map(signed)].join(' | ') + ' |');
  }
}

function md(data, found) {
  const { stage, against, rows, results, limitations } = data;
  const table = [`# 기억 검색 재생 · ${stage}${against ? ' / ' + against : ''}`, '',
    `제품 ${data.tree.ref || data.tree.codeHash} · Node ${data.node} · ${data.created}`, '',
    `당시 기준과 현재 재생을 나눴다. 7b·9a 38건의 지표는 부분 대조다. K1은 두 판을 개별 표시한다. 외부 모델 호출 0회.`,
    '원본의 ms·토큰·비용은 저장된 호출에서 읽었다. 게이트는 요청 수에 포함했다. 비용 확인분은 확인할 수 있는 호출만 합산했다.',
    '후보의 응답은 저장된 판단 내용으로 고정했다. 새 답과 행동의 정확도·실제 지연·캐시 비용은 미측정이다. 개별 응답 및 복원 근거는 각 장면 JSON에 있다.',
    '', '## 7b·9a 부분 결과', '',
    'original은 기록된 원문, current는 이 판의 재생, delta는 같은 장면의 이전 판 대비 차이, comparedToOriginal은 기록된 원문 대비 차이다.',
    'before는 제한 전 질의 결과, automatic은 조립에 들어간 자동 본문, system과 firstTurn은 최종 조립된 시스템과 첫 턴, total은 둘의 합이다. 길이는 JS 문자열 기준이다.',
    '시간은 밀리초, 비용은 달러, input·cacheRead·cacheWrite·uncached·output은 토큰 수다. 제공자 입력에 포함된 캐시 수를 중복 합산하지 않았다.',
    '', '| 지표 | 건수 | 중앙값 | 95백분위 | 최대 |', '|---|---:|---:|---:|---:|'];
  for (const [k, v] of Object.entries(results)) {
    if (v.n) table.push('| ' + [k, v.n, ...[v.median, v.p95, v.max].map(n => +n.toFixed(9))].join(' | ') + ' |');
  }
  appendK1(table, data);
  if (data.quantity) {
    table.push('', '## 고정 수량 입력 5종', '', '각 사례마다 독립 색인에 원문 사건을 넣고 같은 목표 질의를 실행했다. 실제 출력과 원문은 report.json의 quantity에 남겼다.',
      '', '| 사례 | 호스트가 15칸 명시 | 조회된 실행 | 판정 |', '|---|---|---|---|');
    for (const q of data.quantity) table.push(`| ${q.id} | ${q.expected.hostExplicit ? '예' : '아니요'} | ${q.attempt} | ${q.failures.join(', ') || '통과'} |`);
  }
  table.push('', '## 복원 제외와 차이', '');
  for (const [key, n] of Object.entries(limitations)) table.push(`- ${key} ${n}건`);
  const k1 = rows.find(r => r.key.plate === 'K1-1').current;
  const k2 = rows.find(r => r.key.plate === 'K1-2').current;
  table.push('', `파일과 DB의 공통 사건 범위를 비교한 ${rows.filter(r => r.eventParity).length}건 중 차이 ${found.parity.length}건. 이전 판 대비 재확인 변화 ${found.recheck.length}건.`,
    `원문과 자동 입력이 다른 장면은 ${found.changedFromOriginal.join(', ') || '없음'}이다. 원문과 재확인이 다른 장면은 ${found.originalRecheckChanges.join(', ') || '없음'}이다.`,
    'K1 두 판은 선별된 보고에서 지시 원문을 대조하고 첫 응답의 목표·계획만 복원했다. 두 번째 판은 기지 조회와 실패 재확인의 원래 조건을 복원하지 못했다.',
    `첫 K1의 남은 필수 사건은 ${k1.kept.join(', ')}이다. 둘레에 남은 철 제련 사건은 ${k1.smeltVisible.join(', ') || '없음'}이다.`,
    `두 번째 K1의 지시·실행 근거는 ${k2.evidence.join(', ') || '미표시'}이다. 수확 12칸은 ${k2.harvestExact ? '정답 집합과 일치한다' : '확인되지 않는다'}.`,
    `이전 판 대비 자동 본문 변화는 ${found.changed.join(', ') || '없음'}, 기존 식별자가 빠진 장면은 ${found.missing.join(', ') || '없음'}이다. A2의 무관한 종료 집계를 제외한 누락은 ${found.unexpectedMissing.join(', ') || '없음'}이다. 사건별 차이는 report.json의 delta에 있다.`,
    `필수 검사 실패는 ${found.failedChecks.join(', ') || '없음'}이다.`,
    '', '## 장면별 입력', '', '| 장면 | 접속 | 보고 | DB 순번 | 파일 끝 | 원래 자동 | 제한 전 | 자동 | 증감 | 시스템 | 첫 턴 | 합계 증감 | 재확인 |', '|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|');
  for (const r of rows) table.push('| ' + [r.id, r.key.session, r.key.report, r.key.committed, r.key.fileCut.lastId, r.original.automatic,
    r.current.before, r.current.automatic, r.delta?.automatic ?? '—', r.current.system, r.current.firstTurn, r.delta?.total ?? '—', r.checks.reasked ? '있음' : '없음'].join(' | ') + ' |');
  table.push('', '## 장면별 복원 범위', '', '| 장면 | 출처 | 사건 | 제외 공간 표식 | 공유 밭 | 대화 | 공개 정보 | 최종 조립 |', '|---|---|---:|---:|---|---|---|---|');
  for (const r of rows) table.push('| ' + [r.id, r.scope.source, r.scope.events, r.scope.lostMarks ?? '미측정', '자료 없음',
    r.scope.chat ? '당시 청자' : '미측정', r.scope.publicView ? (r.source.scene ? '장면 일치' : 'DB 공개만') : '미측정',
    r.source.scene ? '현행 조립' : '선별 보고 고정'].join(' | ') + ' |');
  return table.join('\n') + '\n';
}

export function report(dir, data) {
  const { rows } = data;
  const cohort = rows.filter(r => r.source.scene);
  data.results = summary(cohort);
  data.limitations = {};
  for (const r of rows) for (const reason of r.scope.exclusions) {
    const key = reason.replace(/표식 \d+건 제외/, '표식 제외');
    data.limitations[key] = (data.limitations[key] ?? 0) + 1;
  }
  const cases = test => rows.filter(test).map(r => r.id);
  const found = data.flags = {
    parity: cases(({ eventParity: e }) => e && (e.eventDiff.length || e.runDiff.length || e.runs[0] !== e.runs[1] || !e.outputEqual)),
    recheck: cases(r => r.delta?.recheckChanged), additional: cases(r => r.delta?.extraRecheck || r.delta?.extraRecall),
    missing: cases(r => r.delta?.missing.length || r.delta?.missingInTurn.length),
    originalRecheckChanges: cases(r => r.comparedToOriginal.recheckChanged),
    changedFromOriginal: cases(r => !r.comparedToOriginal.sameBlock),
    changed: cases(r => r.delta && !r.delta.sameBlock),
  };
  const delta = data.results['delta.automatic'];
  for (const row of rows) {
    if (row.delta) row.delta.unexpectedMissing = missingEvidence(row, data.stage, data.against);
  }
  found.unexpectedMissing = cases(r => r.delta?.unexpectedMissing.length);
  data.budget = delta.n && data.stage === 'b' ? { partialOnly: true, medianWithin: delta.median <= 0,
    maxWithin: delta.max <= 256, noNewCalls: found.additional.length === 0 } : null;
  const first = rows.find(r => r.key.plate === 'K1-1');
  const second = rows.find(r => r.key.plate === 'K1-2');
  const failed = found.failedChecks = [];
  for (const id of found.unexpectedMissing) failed.push(id + ' missing identifiers');
  if (data.stage !== 'base') {
    if (!first.current.ruleMissOneLine) failed.push('K1-1 rule miss');
    if (first.current.kept.length !== 8) failed.push('K1-1 missing evidence');
  }
  if (['a1', 'a2'].includes(data.stage)) {
    if (first.delta.total >= 0) failed.push('K1-1 input not reduced');
    if (data.stage === 'a2' && first.current.smeltVisible.length) failed.push('K1-1 unrelated smelting');
  }
  if (['b', 'write'].includes(data.stage)) {
    for (const id of cases(r => !r.current.retainedFacts)) failed.push(id + ' request/materials or attempt/plan distinction');
    if (!first.current.work) failed.push('K1-1 action counts');
    if (!second.current.harvestExact || second.current.evidence.length !== 6) failed.push('K1-2 evidence');
    for (const which of ['autoEvidence', 'finalEvidence']) {
      const facts = second.current[which];
      for (const k of ['directZero', 'orderOnly', 'harvest', 'observedZero', 'pastOnly', 'closed']) if (!facts[k]) failed.push(`K1-2 ${which}.${k}`);
    }
    if (data.quantity?.length !== 5) failed.push('B3 five cases');
    for (const q of data.quantity ?? []) for (const reason of q.failures) failed.push(`B3 ${q.id} ${reason}`);
    if (data.budget && (!data.budget.medianWithin || !data.budget.maxWithin)) failed.push('B input budget');
  }
  fs.writeFileSync(path.join(dir, 'report.json'), JSON.stringify(data, null, 2) + '\n');
  fs.writeFileSync(path.join(dir, 'report.md'), md(data, found));
  console.log(JSON.stringify({ stage: data.stage, paired: cohort.length, original: data.results['original.automatic'],
    current: data.results['current.automatic'], delta, ...found, budget: data.budget, externalModelCalls: 0 }, null, 2));
  if (found.parity.length || found.recheck.length || found.additional.length || failed.length) process.exitCode = 1;
}
