// judge-math.mjs — the numbers of the pass reading (design 7-4): the noise floor from the old-form A/A pairs by direction
// (p_eff, Laplace), the condition 1 threshold T (the 97.5% quantile of Bin(N, p_eff)), the reproduction threshold r(S)
// (P(Bin(n, p_eff) >= r) <= 0.025 / S, Bonferroni over the S scenes asked again), the one-sided Fisher test of the new-form
// A/A against the old-form A/A, and the reading table.
const lf = [0]; for (let i = 1; i <= 2000; i++) lf[i] = lf[i - 1] + Math.log(i);
const pmf = (n, k, p) => (p <= 0 ? (k === 0 ? 1 : 0) : p >= 1 ? (k === n ? 1 : 0) : Math.exp(lf[n] - lf[k] - lf[n - k] + k * Math.log(p) + (n - k) * Math.log(1 - p)));
export const cdf = (n, k, p) => { let s = 0; for (let i = 0; i <= k; i++) s += pmf(n, i, p); return s; };
export const quantile = (n, p, q) => { for (let t = 0; t <= n; t++) if (cdf(n, t, p) >= q) return t; return n; };
// Infinity: no r <= n meets it (the model's asking again cannot reproduce)
export const reproR = (n, p, S, alpha = 0.025) => { for (let r = 1; r <= n; r++) if (1 - cdf(n, r - 1, p) <= alpha / Math.max(1, S)) return r; return Infinity; };
const lc = (n, k) => lf[n] - lf[k] - lf[n - k];
// P(X_new >= kNew | kNew + kOld bad directions, both of size m)
export const fisherGreater = (kNew, kOld, m) => {
  const K = kNew + kOld; let p = 0;
  for (let x = kNew; x <= Math.min(K, m); x++) p += Math.exp(lc(m, x) + lc(m, K - x) - lc(2 * m, K));
  return p;
};
export const pEff = (k, D) => (k + 1) / (D + 2);
export const RULE = { q1: 0.975, alpha: 0.025, fisher: 0.01 };

// One model. aa: {oldBad, newBad, D} (bad directions, D = 2M); main: {N, newBad, badScenes [ids]}; reask: {n, byScene
// {id: new-bad count}} or null (not asked yet); reasons: {id: true when HEAD read the same misunderstanding r times} (the
// HEAD reason check; absent: not read yet); ops: the operational ambiguities ([texts]); incomplete: what is missing against
// the plan — pairs not answered or not judged, a scene not asked again ([texts]): no pass, no ambiguity is read from it.
export function readModel({ aa, main, reask = null, reasons = {}, ops = [], incomplete = [] }) {
  const p = pEff(aa.oldBad, aa.D);
  const T = quantile(main.N, p, RULE.q1);
  const cond1 = main.newBad <= T;
  const fisherP = fisherGreater(aa.newBad, aa.oldBad, aa.D);
  const shaky = fisherP < RULE.fisher;
  const S = main.badScenes.length;
  const r = reask && S > 0 ? reproR(reask.n, p, S, RULE.alpha) : null;
  const machine = reask && r !== Infinity ? main.badScenes.filter((id) => (reask.byScene[id] || 0) >= r) : [];
  const confirmed = machine.filter((id) => reasons[id] === true);
  const toHead = machine.filter((id) => reasons[id] === undefined);
  const downgraded = machine.filter((id) => reasons[id] === false);
  let result;
  if (confirmed.length) result = 'fail';
  else if (!reask && S > 0) result = 'asking again';
  else if (incomplete.length) result = 'incomplete';
  else if (toHead.length) result = 'HEAD reason check';
  else if (confirmed.length) result = 'fail';
  else if (!cond1 || shaky || downgraded.length || ops.length) result = 'ambiguous';
  else result = 'pass';
  return { p_eff: +p.toFixed(4), N: main.N, new_bad: main.newBad, T, cond1, fisher_p: +fisherP.toFixed(5), shaky, S, r: r === Infinity ? 'none' : r,
    machine_repro: machine, head_reason_check: toHead, confirmed, downgraded, ops, incomplete, result };
}
// the two models together: fail if either fails, else incomplete / waiting / ambiguous if either is, else pass
export function readBoth(byModel) {
  const rs = Object.values(byModel).map((m) => m.result);
  return rs.includes('fail') ? 'fail' : rs.includes('incomplete') ? 'incomplete' : rs.includes('asking again') ? 'asking again' : rs.includes('HEAD reason check') ? 'HEAD reason check' : rs.includes('ambiguous') ? 'ambiguous → 7-5' : 'pass';
}
