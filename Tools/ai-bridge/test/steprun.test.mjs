// 막힘 결과 (2026-12-02 설계 3판) — the bridge side of the step result: the real-clock time words (clockRel, the same input table as
// the mod's AIClockWords, core-tests SR-C), a goal run's n/m on its memory line (runLine) and the result words of a cancelled run by
// its cause (outWord, as the mod's AIStepResult.OutcomeWord). Run: node test/steprun.test.mjs
import * as R from '../memrender.mjs';

let fail = 0, n = 0;
const ok = (c, what, got) => { n++; if (c) console.log(`  [OK] ${what}`); else { fail++; console.log(`  [FAIL] ${what}${got !== undefined ? ` — got ${JSON.stringify(got)}` : ''}`); } };
const local = (y, mo, d, h, mi) => new Date(y, mo - 1, d, h, mi, 0).getTime() / 1000;

// BR-1: clockRel on the SR-C table
const NOW = local(2026, 12, 2, 12, 0) * 1000, ns = NOW / 1000;
const table = [[ns - 89, '방금'], [ns - 90, '2분 전'], [ns - 5399, '90분 전'], [ns - 5400, '2시간 전'], [local(2026, 12, 1, 23, 10), '어제 23:10'], [local(2026, 11, 14, 20, 5), '11/14 20:05'], [0, '']];
ok(table.every(([u, w]) => R.clockRel(u, NOW) === w), 'BR-1 clockRel: 방금 / N분 전 / N시간 전 / 어제 HH:MM / M/D HH:MM / no time', table.map(([u]) => R.clockRel(u, NOW)));

// BR-2: a run's line holds its result as the class word, how much was done (n/m of a range farm run in place of got/count), and why
const ctx = { store: { row: () => null, place: () => null }, cond: null, member: 'gemini' };
const u = { run: 's3.7', key: 'farm:HeartBerrySeed', count: 0, outcome: 'blocked', cls: 'ground_mismatch', cause: 'stalled: 밭 범위 막힘(된 칸 0/9)', got: -1, doneN: 0, doneM: 9, secs: 60, downs: 0, downBy: [], area: '', source: '' };
const line = R.runLine(ctx, u);
const says = (l, ...parts) => l.startsWith('[r:s3.7] ') && parts.every((p) => l.includes(p));
ok(says(line, 'farm:HeartBerrySeed', '막힘(땅이 씨앗과 안 맞음)', ' 0/9', '밭 범위 막힘'), 'BR-2 runLine: the class word, 0/9, the cause', line);
const old = R.runLine(ctx, { ...u, doneN: undefined, doneM: undefined, cls: 'cannot_craft', got: 2, count: 5 });
ok(says(old, '막힘(만들 방법 없음)', ' 2/5'), 'BR-2 a run without n/m: got/count as before', old);
const rc = R.runLine(ctx, { ...u, cls: 'root_covered', doneN: 3, doneM: 4 });
ok(says(rc, '막힘(큰 뿌리가 덮여 있음)', ' 3/4'), 'BR-2 root_covered class word in CLS_KO', rc);
for (const [cls, ko] of [
  ['boss_firepower', '보스전 화력 부족'],
  ['boss_defeat', '보스전 패배'],
  ['boss_missing', '보스 못 찾음'],
  ['boss_unsupported', '미지원 보스'],
]) {
  const bl = R.runLine(ctx, { ...u, key: 'hunt:BossLarva', doneN: undefined, doneM: undefined, cls });
  ok(R.CLS_KO[cls] === ko && says(bl, `막힘(${ko})`), `BR-2b ${cls} class word in CLS_KO`, bl);
}

// BR-3: cancelled by its cause; the other outcomes as the table
ok(R.outWord('cancelled', '/ai goal gather Wood 3') === '호스트가 취소' && R.outWord('cancelled', '/ai stop') === '호스트가 취소', 'BR-3 cancelled by the host');
ok(R.outWord('cancelled', 'upper LLM hold: 기다림') === '내려놓음(hold)', 'BR-3 cancelled by a hold answer');
ok(R.outWord('cancelled', '실행기 막힘 직전 재확인: 준비 단계를 넣어 다시 시작') === '코드가 바꿈' && R.outWord('cancelled', '') === '코드가 바꿈', 'BR-3 cancelled by the code (C5 recheck, no cause)');
ok(R.outWord('completed') === '완료' && R.outWord('empty') === '빈손 꺼내기(완료 아님)' && R.outWord('blocked') === '막힘', 'BR-3 the other outcomes as OUT_KO');

console.log(fail === 0 ? `STEPRUN CHECKS OK (${n})` : `STEPRUN FAILED ${fail} of ${n}`);
process.exit(fail);
