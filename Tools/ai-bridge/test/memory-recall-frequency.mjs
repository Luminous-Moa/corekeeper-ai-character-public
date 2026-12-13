// C uses one labelled corpus for every stage. No model calls or automatic classification.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { read, sha } from './memory-recall-history.mjs';
import { normalizeFrontLog } from './front-log.mjs';

export function frequency(rows, out, labelsFile) {
  const repeat = new Map();
  const samples = rows.map(({ id, key, front, events, sc, sql, source }) => {
    const f = normalizeFrontLog(front);
    const session = events.filter(e => e.sess === key.session);
    const said = session.findLast(e => e.kind === 'chat' && e.d.role === 'host');
    assert.equal(said.d.text.slice(0, 300), f.utt, id);
    const text = said.d.text;
    const repeated = repeat.get(text) ?? null;
    repeat.set(text, id);
    const evidence = session.filter(e => ['order', 'plan_result', 'goal_start', 'goal_continue', 'goal_end'].includes(e.kind) && e.id < said.id);
    return { id, key, text, repeated, reused: f.reuse ?? null, queryCall: f.query_gen_ms != null, gate: [f.gate_got ?? null, f.gate_n ?? null],
      partialGate: f.gate_got != null && f.gate_got < f.gate_n, event: said.id, eventTime: said.t, dbReadAt: sql.ts,
      fileLast: sql.checks.F, dbLast: sql.checks.D, waitedMs: sql.checks.waited_ms,
      priorSessions: [...new Set(events.map(e => e.sess))].filter(s => s !== key.session),
      goalFacts: sc?.body.goal_facts ?? null, original: source.eventFile,
      evidence: evidence.map(({ id, t, kind, run, d }) => ({ id, t, kind, run, d })) };
  });
  const dump = (name, data) => fs.writeFileSync(path.join(out, name), JSON.stringify(data, null, 2) + '\n');
  // Opaque ids and a stable shuffled order, with no candidate names, prompts or observed decisions.
  const review = samples.map(s => ({ token: sha(JSON.stringify(s.key)).slice(0, 16), text: s.text, singleProgress: null,
    sufficient: null, previousSession: null, ambiguousRuns: null, delayed: null, reason: '' }));
  const tokens = new Map(review.map((r, i) => [samples[i].id, r.token]));
  review.sort((a, b) => a.token.localeCompare(b.token));
  const labels = labelsFile ? JSON.parse(read(labelsFile)) : review;
  const byToken = new Map(labels.map(l => [l.token, l]));
  assert.equal(labels.length, samples.length, 'C duplicate label');
  assert.equal(byToken.size, samples.length, 'C labels must cover the 61 unique utterances');
  for (const s of samples) {
    s.label = byToken.get(tokens.get(s.id));
    assert.equal(s.label?.text, s.text, s.id);
    for (const field of ['singleProgress', 'sufficient', 'previousSession', 'ambiguousRuns', 'delayed']) {
      assert([null, false, true].includes(s.label[field]), s.id + ' ' + field);
    }
    if (s.label.sufficient) assert.equal(s.label.singleProgress, true, s.id);
  }
  if (!fs.existsSync(path.join(out, 'C-review.json'))) dump('C-review.json', review);
  dump('C-evidence.json', samples.map(({ label, ...s }) => ({ token: tokens.get(s.id), ...s })));
  const table = ['| 판 | 발화 | 검색어 호출 | 호출 중 단일 진행 질문 | 그중 근거 완비 | 표현 반복 | 질의 재사용 | 이전 접속 의존 | 복수 후보 | 부분 게이트 | 기록 지연 |',
    '|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|'];
  for (const plate of [...new Set(samples.map(s => s.key.plate)), '전체']) {
    const subset = samples.filter(s => plate === '전체' || s.key.plate === plate);
    const called = subset.filter(s => s.queryCall);
    const count = (a, k) => a.filter(x => x[k]).length;
    const judged = (a, k) => a.some(x => x.label[k] === null) ? '미판정' : a.filter(x => x.label[k]).length;
    const single = judged(called, 'singleProgress');
    const singleRows = called.filter(x => x.label.singleProgress);
    const sufficient = single === '미판정' ? single : judged(singleRows, 'sufficient');
    const detail = k => single === '미판정' ? single : single ? judged(singleRows, k) : '해당 없음';
    table.push('| ' + [plate, subset.length, called.length, single, sufficient, count(subset, 'repeated'), count(subset, 'reused'),
      detail('previousSession'), detail('ambiguousRuns'), count(subset, 'partialGate'), detail('delayed')].join(' | ') + ' |');
  }
  table.push('', '판·멤버·보고·수신 시각으로 한 번씩 셌다. 표현 반복은 네 판 자료에서 동일한 원문이 두 번째부터 나온 횟수이고, 질의 재사용은 앞단 로그의 reuse다.',
    'K1의 수신 시각은 계획 완료 시각에서 처리 시간을 뺀 추정치다. 단일 진행 질문과 근거 완비는 저장 자료의 가림 판정만 사용한다. 미판정은 0으로 세지 않는다.',
    '이전 접속 의존·복수 후보·기록 지연은 단일 진행 질문에만 판정했다. 나머지는 해당 없음이다.',
    '근거 완비는 당시 지시 상태와 실행 종료를 답할 수 있다는 뜻이다. 전량 보관이나 현재 잔량을 단정하거나 검색어 호출을 생략할 근거로 쓸 수 없다.');
  fs.writeFileSync(path.join(out, 'C.md'), table.join('\n') + '\n');
}
