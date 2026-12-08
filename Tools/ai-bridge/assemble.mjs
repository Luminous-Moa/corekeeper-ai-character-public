// assemble.mjs — the one place a decision's first input is put together from values already read: prompt selection
// (select.mjs, when the selector is on), the prefetched blocks in their order, the brief, and the turn (recall-loop.mjs
// reportTurn). plan.mjs calls it for every decision; Tools/prompt-compare/rebuild.mjs calls the same function of the tree it
// rebuilds, so the order of the parts lives here only. Nothing here reads files, the memory or the clock beyond what select
// reads from the values it is given; nothing here logs.
//
//   assemble({ selector, body, brief, blocks, index, searchNote, lasting }, select)
//     selector    select.mjs createSelector(...) or null (no selection)
//     body        the body the turn is built from when the selection is off or failed ({report_id, goal_rev, report, …})
//     brief       the whole brief (the slim one for a slim report) — kept when the selection is off or failed
//     blocks      {pf, front, lastjoin, failCarried}: the prefetched blocks, in that order in the turn ('' / undefined: none)
//     index, searchNote, lasting: reportTurn's parts as they are
//     select      select()'s inputs but the prefetched flag: {pk, report, view, name, hostName, recall, mem, nowSec, stock, …}
//   -> { brief, turn, prefetched, sel, selErr, error, turnBody, facts }
// The selection's prefetched flag is what the prefetch and the memory front gave (blocks.pf, blocks.front): the join-end
// block and the carried failures come after it. With the brief split (select brief.split) the varying part leads the turn
// and the report-number line goes to its end. Any exception of the selection: everything as with the selection off, sel
// null, selErr the stack's head (the log's), error the exception itself.
import { reportTurn } from './recall-loop.mjs';

export const BLOCK_ORDER = ['pf', 'front', 'lastjoin', 'failCarried'];

export function assemble({ selector = null, body, brief, blocks = {}, index = '', searchNote = '', lasting = '', resultChain = '' }, select = {}) {
  let sel = null, selErr = '', error = null, turnBody = body, facts = '', lead = '', numberLast = false, out = brief;
  if (selector?.on()) {
    try {
      sel = selector.select({ ...select, prefetched: !!(blocks.pf || blocks.front) });
      turnBody = { ...body, report: sel.report }; facts = sel.facts;
      if (sel.brief) out = sel.brief;
      if (sel.split) { lead = sel.varying || ''; numberLast = true; }
    } catch (e) { sel = null; turnBody = body; facts = ''; lead = ''; numberLast = false; out = brief; selErr = String(e?.stack || e).slice(0, 300); error = e; }
  }
  const prefetched = BLOCK_ORDER.map((k) => blocks[k]).filter(Boolean).join('\n\n');
  const outFacts = [facts, resultChain].filter(Boolean).join('\n\n');
  const turn = reportTurn(turnBody, { index, prefetched, searchNote, facts: outFacts, lead, numberLast, lasting });
  return { brief: out, turn, prefetched, sel, selErr, error, turnBody, facts: outFacts };
}
