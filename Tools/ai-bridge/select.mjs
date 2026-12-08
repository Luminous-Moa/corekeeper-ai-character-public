// select.mjs — prompt selection for one upper-LLM call (2026-11-10 프롬프트선별-구현, session 코어키퍼-AI-캐릭터:
// work/2026-11/2026-11-10-프롬프트선별-구현/구현.md). plan.mjs calls select() before reportTurn.
// Three switches, each on by default, each with a config key and a mark file in the logs folder (no restart):
//   cut   (selectCut,   logs/select-cut.off)   : list fields over 2,500 chars are cut, with a mark (select-report.mjs)
//   facts (selectFacts, logs/select-facts.off) : the condition search — wanted item -> open recipe -> checked against
//                                                this report's bag, chests and stations — its fact lines after the
//                                                report and the list lines it keeps (select-retrieve.mjs); and the
//                                                short knowledge lines of the things the host's words name
//                                                (hostKnowledge, 2026-11-11)
//   brief (selectBrief, logs/select-brief.off) : the brief in two parts (select-brief.mjs, 2026-11-12 plan-cache):
//                                                a fixed one (the system prompt, the same bytes in every call), and
//                                                the varying one for the front of the turn: only the sections whose
//                                                subject is not clearly absent. Off: the whole brief.md, then the new
//                                                text (how the report is carried, the list of every goal.do)
// All three off, or the master off (config promptSelect: false, or logs/prompt-select.off): the bridge sends what it
// sent before this feature, byte for byte. While any is on, host.name is added when the bridge knows the name.
// Only what the 2026-11-10 tests showed to work is here: no embeddings, no model picking or dropping parts, no voting.
// Any exception in here: plan.mjs sends everything for that call and logs it.
import fs from 'node:fs';
import path from 'node:path';
import { cutReport } from './select-report.mjs';
import { retrieve, viewForCall, loadTable } from './select-retrieve.mjs';
import { readStock } from './stock.mjs';
import { readGoalFacts } from './goalfacts.mjs';
import { readGearFacts } from './gearfacts.mjs';
import { readVitalsFacts } from './vitalsfacts.mjs';
import { readWorldFacts } from './worldfacts.mjs';
import { splitBrief, composeBrief, isSlim, slimBrief } from './select-brief.mjs';

// the bridge's 'now' of one report: the moment the mod read the report's values (body.report_unix, unix seconds), else the
// moment the bridge got it (recvAt ms) — the mod may hold a report up to 5 s, so a time the report gives as ago_s is counted from it
// (plan.mjs: the selection's nowSec and the last-join hint; Tools/prompt-compare/rebuild.mjs the same)
export const asOfSec = (body, recvAt) => (Number.isFinite(body?.report_unix) && body.report_unix > 0 ? body.report_unix : recvAt / 1000);
export const FACTS_HEAD = '프로그램이 찾아 넣은 사실(열린 게임 지식과 이번 보고로 계산한 것, 지시가 아님):';
export const SWITCHES = { cut: ['selectCut', 'select-cut.off'], facts: ['selectFacts', 'select-facts.off'], brief: ['selectBrief', 'select-brief.off'] };
const KEEP_CALLS = 2;   // an answer's goal kinds bring their usage sections for this many next calls
const DO_KIND = { unequip: 'equip', hold: 'equip', drop: 'equip', give: 'equip' };

// briefRaw: brief.md with the [[index]] marks resolved and {{name}} still in it. logsDir: where the mark files are.
export function createSelector({ game = null, briefRaw, cfg = {}, logsDir = null, table = loadTable(), split = null }) {
  const S = split || splitBrief(briefRaw);
  const last = new Map();   // world/member -> {kinds, left}
  const marked = (file) => !!logsDir && fs.existsSync(path.join(logsDir, file));
  const switches = () => {
    const master = cfg.promptSelect !== false && !marked('prompt-select.off');
    return Object.fromEntries(Object.entries(SWITCHES).map(([k, [key, file]]) => [k, master && cfg[key] !== false && !marked(file)]));
  };
  return {
    brief: { ok: S.ok, why: S.why || '', notes: S.notes || [] },
    switches,
    on: () => Object.values(switches()).some(Boolean),
    // the goal kinds of an answer (goal.do, plan[].do), remembered for the next calls of that character
    note(pk, answer) {
      const kinds = [answer?.goal, ...(Array.isArray(answer?.plan) ? answer.plan : [])].map((g) => g && typeof g.do === 'string' && (DO_KIND[g.do] || g.do)).filter((k) => k && table.goals[k]);
      if (kinds.length) last.set(pk, { kinds: [...new Set(kinds)], left: KEEP_CALLS });
    },
    // recall: the turn carries the memory index or allows a search (then the recall section goes with it)
    // mem, nowSec: the character's memory context and the clock when the report came in — what a host order led to
    // is read from the memory graph (select-retrieve.mjs orderInGraph); without them nothing is said about it
    // stock: the mod's chest stock beside the report (body.stock) — the fact lines' chest counts (none: '조회하지 않음')
    // goalFacts: the mod's goal values beside the report (body.goal_facts) — the fact lines' seeds (none: the report's words)
    select({ pk = '', report, view = null, name, hostName = '', prefetched = false, recall = true, mem = null, nowSec = null, stock = null, goalFacts = null, gearFacts = null, vitalsFacts = null, worldFacts = null, hints = null }) {
      const t0 = performance.now();
      if (!report || typeof report !== 'object' || Array.isArray(report)) throw new Error('the report is not an object');   // plan.mjs then sends it as it is
      const sw = switches();
      const lk = last.get(pk);
      const lastKinds = lk ? lk.kinds : [], lastLeft = lk ? lk.left : 0;
      if (lk && --lk.left <= 0) last.delete(pk);
      const R = retrieve(report, { game, view: game && sw.facts ? viewForCall(game, view, report) : null, table, lastKinds, conditions: sw.facts, mem, nowSec, stock, goalFacts, gearFacts, vitalsFacts, worldFacts });
      const host = hostName || (Array.isArray(report.chat) ? [...report.chat].reverse().find((c) => c?.host === true && c.from && c.from !== '호스트')?.from : '') || '';
      // 보고 줄이기 B3 (사용자 결정 D3, 2026-11-15): a slim report (the mod's report_slim) is not cut — the mod kept what it
      // carries; and the brief does not say lists are cut ([[cut]] of brief-select.md). Other reports: as before
      const slim = isSlim(report);
      const cut = sw.cut && !slim ? cutReport(report, { forced: R.forced, skipNames: [host, name] }) : { report: { ...report }, cuts: [] };
      const out = cut.report;
      let hostAdded = false;
      if (host && out.host && typeof out.host === 'object' && !Array.isArray(out.host) && !('name' in out.host)) { out.host = { ...out.host, name: host }; hostAdded = true; }
      const ask = [...R.goals.keys()].flatMap((g) => table.goals[g]?.brief || []);
      const B = composeBrief(S, { report: out, name, ask, prefetched, recall, sw: slim ? { ...sw, cut: false } : sw, gearFacts, goalFacts, vitalsFacts, worldFacts, hints });
      const brief = slim ? slimBrief(B.brief) : B.brief;   // 보고 줄이기 B3: the paragraph of brief-slim.md in the memory section
      const facts = R.facts.length ? `${FACTS_HEAD}\n${R.facts.map((l) => `- ${l}`).join('\n')}` : '';
      const reportChars = JSON.stringify(report).length, sentChars = JSON.stringify(out).length;
      return {
        report: out, brief, varying: B.varying, split: B.split, facts, cuts: cut.cuts, search: R,
        log: {
          on: true, switches: sw, slim: slim || undefined, report_chars: reportChars, sent_chars: sentChars, cuts: cut.cuts.map((c) => ({ list: c.id, n: c.n, m: c.m })),
          sections: B.sections, dropped: B.dropped, field_lines: B.fields ? B.fields.length : null, varying_ids: B.varyingIds || undefined,
          // brief_chars: the whole brief text the model reads, as before plan-cache (fixed + varying; the varying part now
          // travels in the turn). fixed_chars / varying_chars: the two parts (fixed = the system prompt)
          brief_chars: brief.length + B.varying.length, brief_head_chars: B.headChars, fixed_chars: brief.length, varying_chars: B.varying.length, brief_note: S.ok ? undefined : S.why,
          facts: R.facts.length, fact_chars: facts.length, seeds: R.seeds.map((s) => `${s.name}${s.n == null ? '' : `×${s.n}`}`), goals: [...R.goals.keys()], situations: R.situations,
          stops: R.stops, closed: R.closed, last_kinds: lastKinds.length ? lastKinds : undefined, last_left: lastKinds.length ? lastLeft : undefined, stock_scopes: stock && stock.scopes && typeof stock.scopes === 'object' ? Object.keys(stock.scopes).length : 0, stock_warning: readStock(stock).warning || undefined, goal_facts_warning: readGoalFacts(goalFacts).warning || undefined, gear_facts_warning: readGearFacts(gearFacts).warning || undefined, vitals_facts_warning: readVitalsFacts(vitalsFacts).warning || undefined, world_facts_warning: readWorldFacts(worldFacts).warning || undefined, lack: R.lack?.length ? R.lack : undefined, order_graph: R.orderGraph, host_name: hostAdded, ms: Math.round((performance.now() - t0) * 10) / 10,
        },
      };
    },
  };
}
