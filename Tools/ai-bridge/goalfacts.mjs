// goalfacts.mjs — reads the mod's body.goal_facts side value (Core/AIReportGoal.BridgeJson; never in the prompt):
// the running goal (including slot), the last end, remaining plan steps, and host orders.
//   {v:3, now:{do,item,count,count_is,mode,slot}|null,
//    last:{do,item,mode,slot}|null,
//    plan:[{do,item,count,count_is,mode,where,slot,at:"next"|"held"|"left"}],
//    orders:[{id,state,goal:{do,item,count}|null}]}
// Missing or mismatched version returns known: false with a warning and never falls back to report text.

import { readSide } from './sidefacts.mjs';

export const GOAL_FACTS_V = 3;

const str = (x) => (typeof x === 'string' ? x : '');
const int = (x) => (Number.isInteger(x) ? x : 0);
const goalOf = (g) => ({ do: str(g.do), item: str(g.item), count: int(g.count) });

export function readGoalFacts(goalFacts) {
  const r = readSide({ goal_facts: goalFacts }, 'goal_facts', { v: GOAL_FACTS_V, unknown: 'goal values not known', parse: (x) => {
    if (x.now !== null && (typeof x.now !== 'object' || Array.isArray(x.now) || !Number.isInteger(x.now.slot))) return { why: 'has no now' };
    if (!('last' in x) || (x.last !== null && (typeof x.last !== 'object' || Array.isArray(x.last)))) return { why: 'has no last' };
    if (!Array.isArray(x.plan)) return { why: 'has no plan list' };
    if (!Array.isArray(x.orders)) return { why: 'has no orders list' };
    const now = x.now ? { ...goalOf(x.now), count_is: str(x.now.count_is), mode: str(x.now.mode), slot: x.now.slot } : null;
    const last = x.last ? { do: str(x.last.do), item: str(x.last.item), mode: str(x.last.mode), slot: Number.isInteger(x.last.slot) ? x.last.slot : -1 } : null;
    for (const s of x.plan) {
      if (!s || typeof s !== 'object' || Array.isArray(s) || !Number.isInteger(s.slot)) return { why: 'has invalid plan step slot' };
    }
    const plan = x.plan.filter((s) => s && typeof s === 'object' && (s.at === 'next' || s.at === 'left' || s.at === 'held'))
      .map((s) => ({ ...goalOf(s), count_is: str(s.count_is), mode: str(s.mode), where: str(s.where), slot: s.slot, at: s.at }));
    const orders = new Map(x.orders.filter((o) => o && typeof o === 'object' && Number.isInteger(o.id))
      .map((o) => [o.id, { id: o.id, state: str(o.state), goal: o.goal && typeof o.goal === 'object' ? goalOf(o.goal) : null }]));
    return { value: { now, plan, orders, last } };
  } });
  return r.known ? { known: true, ...r.value, warning: '' } : { known: false, now: null, plan: [], orders: new Map(), last: null, warning: r.warning };
}
