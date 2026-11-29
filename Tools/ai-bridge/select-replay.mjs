// select-replay.mjs — run the prompt selection over recorded calls and measure it (no CLI, no game, nothing written
// unless --out). The sample is not in the repository: it is read from the session folder.
//   node select-replay.mjs --calls <calls.jsonl> [--gold <gold dir>] [--known <known.json>] [--kg <Tools/knowledge/data>]
//                          [--member Gemini] [--host <name>] [--show c018,c037] [--out <result.json>] [--facts <facts.txt>]
//                          [--off cut,facts,brief]   (switches to turn off)
//                          [--mem <one character's AIPlayers folder: events*.jsonl, exp_state.json>] [--now <epoch seconds>]
// --mem: the memory graph the fact lines read what a host order led to from (select-retrieve.mjs orderInGraph). It is
// used for a call only with the time that call's report came in: the call's own "now" (epoch seconds), else --now.
// Without both, the calls are measured as the bridge does when it cannot read the memory (nothing said of the orders).
// calls.jsonl: one call per line {id, member, report_id, rev, report, index, gold}. With --gold (the simulation's gold/
// folder: judgeA/<id>.json, split.json) it counts the calls whose "must" parts were all carried.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createMemoryOpener, findGame } from './memory.mjs';
import * as kg from '../knowledge/kg.mjs';
import { createSelector } from './select.mjs';
import { reportTurn } from './recall-loop.mjs';
import { listItems } from './select-report.mjs';

const openMemory = createMemoryOpener();
const HERE = path.dirname(fileURLToPath(import.meta.url));
const arg = (k, d = null) => { const i = process.argv.indexOf(`--${k}`); return i < 0 ? d : process.argv[i + 1]; };
const readJson = (f) => JSON.parse(fs.readFileSync(f, 'utf8').replace(/^\uFEFF/, ''));
const calls = fs.readFileSync(arg('calls'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
const goldDir = arg('gold'), show = new Set((arg('show') || '').split(',').filter(Boolean));
const { game, dir: gameDir } = findGame(arg('kg') || undefined);
let known = { seenId: [], heldId: [] };
if (arg('known')) known = readJson(arg('known'));
const view = game ? kg.openView(game, known) : null;
const briefTpl = fs.readFileSync(path.join(HERE, 'brief.md'), 'utf8');
const briefRaw = briefTpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '');
const off = new Set((arg('off') || '').split(',').filter(Boolean));
const selector = createSelector({ game, briefRaw, cfg: { selectCut: !off.has('cut'), selectFacts: !off.has('facts'), selectBrief: !off.has('brief') } });
const factsOut = [];
let mem = null;
if (arg('mem')) {
  const dir = path.resolve(arg('mem')), parent = path.dirname(dir);
  mem = openMemory({ root: path.dirname(parent), world: path.basename(parent), member: path.basename(dir), game });
  mem.member = arg('member', 'Gemini').toLowerCase();
}
const graph = { asked: 0, found: 0 };
const NOTE = '이번 판단의 기억 찾아보기(recall): 최대 2번.';
const LIST_IDS = new Set(['chat', 'events', 'recent_fights', 'recent_downs', 'chests', 'places', 'exp.recent', 'exp.by_goal', 'exp_field']);

// the judge's file -> units: 'b:<section>', 'sec:<id>', 'it:<id>#<n>' (as the simulation's lib/gold.mjs)
function goldOf(c) {
  let j; try { j = readJson(path.join(goldDir, 'judgeA', `${c.id}.json`)); } catch { return null; }
  const must = new Set(), help = new Set();
  for (const [id, lv] of Object.entries(j.sections || {})) {
    const n = LIST_IDS.has(id) ? listItems(c.report, id).length : 0, it = j.items?.[id], tgt = lv === 'must' ? must : help;
    if (n < 2 || it === 'all' || it === undefined) { if (n >= 2) for (let i = 0; i < n; i++) tgt.add(`it:${id}#${i}`); else tgt.add(`sec:${id}`); continue; }
    const mm = (it.must || []).filter((x) => x < n), hh = (it.help || []).filter((x) => x < n);
    if (lv === 'must') { for (const x of mm) must.add(`it:${id}#${x}`); for (const x of hh) (mm.length ? help : must).add(`it:${id}#${x}`); } else for (const x of [...mm, ...hh]) help.add(`it:${id}#${x}`);
  }
  for (const [id, lv] of Object.entries(j.brief || {})) (lv === 'must' ? must : help).add(`b:${id}`);
  for (const u of must) help.delete(u);
  return { must, help };
}

const rows = [];
for (const c of calls) {
  if (goldDir && !c.gold) continue;
  const name = c.member || arg('member', 'Gemini');
  const body = { report_id: c.report_id, goal_rev: c.rev ?? c.goal_rev ?? 0, report: c.report };
  const fullBrief = briefRaw.split('{{name}}').join(name);
  const full = fullBrief.length + reportTurn(body, { index: c.index || '', searchNote: NOTE }).length;
  const s = selector.on() ? selector.select({ pk: '', report: c.report, view, name, hostName: arg('host', ''), mem, nowSec: typeof c.now === 'number' ? c.now : arg('now') ? +arg('now') : null })
    : { report: c.report, brief: fullBrief, facts: '', cuts: [], log: { dropped: null, facts: 0, fact_chars: 0, ms: 0, cuts: [], stops: {}, closed: 0, brief_head_chars: fullBrief.length } };   // every switch off: as the bridge then does
  if (s.log.order_graph) { graph.asked += s.log.order_graph.asked; graph.found += s.log.order_graph.found; }
  const turn = reportTurn({ ...body, report: s.report }, { index: c.index || '', searchNote: NOTE, facts: s.facts, lead: s.varying || '', numberLast: !!s.split });   // as plan.mjs (2026-11-12 plan-cache)
  const brief = s.brief || fullBrief;
  const cutIdx = new Map(s.cuts.map((x) => [x.id, new Set(x.idx)]));
  const has = (u) => {
    if (u.startsWith('b:')) return !s.log.dropped || !s.log.dropped.includes(u.slice(2));
    if (u.startsWith('sec:')) return true;   // nothing but a list over the limit is ever cut
    const m = u.match(/^it:(.+)#(\d+)$/); return !cutIdx.has(m[1]) || cutIdx.get(m[1]).has(+m[2]);
  };
  const g = goldDir ? goldOf(c) : null;
  const row = { id: c.id, trigger: c.report.trigger, full, sent: brief.length + turn.length, brief: brief.length, turn: turn.length, head: s.log.brief_head_chars, facts: s.log.facts, fact_chars: s.log.fact_chars, ms: s.log.ms, cuts: s.log.cuts, dropped: s.log.dropped, stops: s.log.stops, closed: s.log.closed,
    brief_head: s.brief ? s.brief.slice(0, s.log.brief_head_chars) : null };
  if (g) { row.must = g.must.size; row.missed = [...g.must].filter((u) => !has(u)); row.help = g.help.size; row.helpKept = [...g.help].filter(has).length; }
  rows.push(row);
  if (s.facts) factsOut.push(`--- ${c.id} ${row.trigger} | order: ${c.report.host_order?.text || ''} (${c.report.host_order?.state || ''}) | open: ${(c.report.host_orders_open || []).map((o) => o.text).join(' / ')} | goal: ${c.report.goal_now?.text || ''} | running: ${c.report.experience?.running || ''} | bag: ${JSON.stringify(c.report.me?.bag || {})}`, ...s.facts.split('\n').slice(1));
  if (show.has(c.id)) { console.log(`\n===== ${c.id} (${row.trigger}) ${row.full} -> ${row.sent} chars`); console.log(JSON.stringify(s.log)); console.log(s.facts || '(no facts)'); }
}
const avg = (f) => Math.round(rows.reduce((a, r) => a + f(r), 0) / rows.length);
const withMust = rows.filter((r) => r.must > 0), withHelp = rows.filter((r) => r.help > 0);
const heads = new Set(rows.map((r) => r.brief_head));
const sum = {
  calls: rows.length, game_graph: gameDir, full_avg: avg((r) => r.full), sent_avg: avg((r) => r.sent), sent_max: Math.max(...rows.map((r) => r.sent)), cut_pct: Math.round((1 - avg((r) => r.sent) / avg((r) => r.full)) * 100),
  brief_avg: avg((r) => r.brief), turn_avg: avg((r) => r.turn), brief_head_chars: rows[0]?.head, brief_heads_same: heads.size === 1,
  fact_lines_avg: +(rows.reduce((a, r) => a + r.facts, 0) / rows.length).toFixed(2), fact_chars_avg: avg((r) => r.fact_chars), select_ms_avg: +(rows.reduce((a, r) => a + r.ms, 0) / rows.length).toFixed(2), select_ms_max: Math.max(...rows.map((r) => r.ms)),
  stops: rows.reduce((a, r) => { for (const [k, v] of Object.entries(r.stops)) a[k] = (a[k] || 0) + v; return a; }, {}), closed: rows.reduce((a, r) => a + r.closed, 0),
  order_graph: { memory: arg('mem') || null, ...graph },   // host orders with a wanted thing: asked of the memory graph / found in it
};
if (goldDir) {
  sum.must_calls = withMust.length; sum.all_must = withMust.filter((r) => !r.missed.length).length; sum.missed = withMust.filter((r) => r.missed.length).map((r) => ({ id: r.id, missed: r.missed }));
  sum.help_kept = +(withHelp.reduce((a, r) => a + r.helpKept / r.help, 0) / withHelp.length).toFixed(3);
  try { const sp = readJson(path.join(goldDir, 'split.json')); const ck = withMust.filter((r) => sp.check.includes(r.id)); sum.check = `${ck.filter((r) => !r.missed.length).length}/${ck.length}`; } catch { /* no split */ }
}
console.log(JSON.stringify(sum, null, 1));
if (arg('facts')) fs.writeFileSync(arg('facts'), factsOut.join('\n') + '\n');
if (arg('out')) fs.writeFileSync(arg('out'), JSON.stringify({ sum, rows: rows.map(({ brief_head, ...r }) => r) }, null, 1));
