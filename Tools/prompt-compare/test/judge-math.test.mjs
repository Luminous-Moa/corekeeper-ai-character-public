// judge-math.test.mjs — the 7-4 numbers as the design's tables give them (k → p_eff → T, r(S)), the one-sided Fisher test,
// and the reading table on made-up counts.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { pEff, quantile, reproR, fisherGreater, readModel, readBoth } from '../judge-math.mjs';

test('k → p_eff → T (design 7-4 table)', () => {
  const T = { 0: [3, 4, 3], 1: [5, 6, 5], 2: [7, 7, 6], 4: [9, 11, 8], 6: [12, 14, 11], 8: [15, 17, 13] };
  const P = { 0: ['0.012', '0.024', '0.045'], 1: ['0.024', '0.048', '0.091'], 2: ['0.037', '0.071', '0.136'], 4: ['0.061', '0.119', '0.227'], 6: ['0.085', '0.167', '0.318'], 8: ['0.110', '0.214', '0.409'] };
  for (const k of Object.keys(T).map(Number)) {
    const got = [[80, 80], [40, 50], [20, 20]].map(([D, N]) => quantile(N, pEff(k, D), 0.975));
    assert.deepEqual(got, T[k], `k=${k}`);
    assert.deepEqual([80, 40, 20].map((D) => pEff(k, D).toFixed(3)), P[k], `k=${k}`);
  }
});
test('r(S) (design 7-4 table; Infinity = cannot reproduce)', () => {
  const S = [1, 2, 3, 5, 10];
  const gpt = { 0.025: [2, 2, 2, 3, 3], 0.05: [2, 3, 3, 3, 3], 0.1: [3, 3, 4, 4, 4], 0.15: [4, 4, 4, 4, 4], 0.2: [4, 4, 4, 5, 5] };
  const cl = { 0.025: [2, 2, 2, 2, 2], 0.05: [2, 2, 2, 3, 3], 0.1: [3, 3, 3, 3, 3], 0.15: [3, 3, 3, 3, Infinity], 0.2: [3, 3, 3, Infinity, Infinity] };
  for (const p of Object.keys(gpt)) { assert.deepEqual(S.map((s) => reproR(5, +p, s)), gpt[p], `gpt ${p}`); assert.deepEqual(S.map((s) => reproR(3, +p, s)), cl[p], `claude ${p}`); }
});
test('Fisher one-sided: equal counts are not shaky, many more new-form bad directions are', () => {
  assert.ok(fisherGreater(2, 2, 80) > 0.4);
  assert.ok(fisherGreater(12, 1, 80) < 0.01);
  assert.equal(+fisherGreater(0, 0, 20).toFixed(6), 1);
});
test('the reading table', () => {
  const aa = { oldBad: 2, newBad: 2, D: 80 };
  const pass = readModel({ aa, main: { N: 80, newBad: 3, badScenes: ['s1', 's2'] }, reask: { n: 5, byScene: { s1: 1 } } });
  assert.equal(pass.T, 7); assert.equal(pass.cond1, true); assert.equal(pass.result, 'pass'); assert.equal(pass.r, 2);
  const wait = readModel({ aa, main: { N: 80, newBad: 3, badScenes: ['s1'] } });
  assert.equal(wait.result, 'asking again');
  const repro = readModel({ aa, main: { N: 80, newBad: 3, badScenes: ['s1', 's2'] }, reask: { n: 5, byScene: { s1: 4 } } });
  assert.deepEqual(repro.machine_repro, ['s1']); assert.equal(repro.result, 'HEAD reason check');
  assert.equal(readModel({ aa, main: { N: 80, newBad: 3, badScenes: ['s1', 's2'] }, reask: { n: 5, byScene: { s1: 4 } }, reasons: { s1: true } }).result, 'fail');
  assert.equal(readModel({ aa, main: { N: 80, newBad: 3, badScenes: ['s1', 's2'] }, reask: { n: 5, byScene: { s1: 4 } }, reasons: { s1: false } }).result, 'ambiguous');
  assert.equal(readModel({ aa, main: { N: 80, newBad: 9, badScenes: ['s1'] }, reask: { n: 5, byScene: {} } }).result, 'ambiguous', 'condition 1 broken');
  assert.equal(readModel({ aa: { oldBad: 0, newBad: 12, D: 80 }, main: { N: 80, newBad: 0, badScenes: [] }, reask: null }).result, 'ambiguous', 'the new form shaky');
  assert.equal(readBoth({ claude: { result: 'pass' }, gpt: { result: 'ambiguous' } }), 'ambiguous → 7-5');
  assert.equal(readBoth({ claude: { result: 'fail' }, gpt: { result: 'pass' } }), 'fail');
});
