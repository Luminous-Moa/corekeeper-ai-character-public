// select-replay.mjs — runs prompt selection over recorded calls and measures it (no CLI, no game, nothing written
// unless --out).
//   node select-replay.mjs --calls <calls.jsonl> [--gold <gold dir>] [--known <known.json>] [--kg <Tools/knowledge/data>]
//                          [--member Gemini] [--host <name>] [--show c018,c037] [--out <result.json>] [--facts <facts.txt>]
//                          [--off cut,facts,brief]   (switches to turn off)
//                          [--mem <one character's AIPlayers folder: events*.jsonl, exp_state.json>] [--now <epoch seconds>]
// --mem: memory graph used by orderInGraph when a report clock is available (report_unix > c.now > c.recvAt/1000 > --now).
// calls.jsonl: one call per line {id, member, report_id, rev, report, index, gold, stock?, goal_facts?, events_facts?,
// gear_facts?, vitals_facts?, world_facts?, obs_facts?, report_unix?} (or wrapped under c.body). Missing side values
// remain unknown with warnings and are never reconstructed from report text.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createMemoryOpener, findGame } from './memory.mjs';
import * as kg from '../knowledge/kg.mjs';
import { createSelector, readSideBundle } from './select.mjs';
import { reportTurn } from './recall-loop.mjs';
import { listItems } from './select-report.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const LIST_IDS = new Set(['chat', 'recent_fights', 'recent_downs', 'chests', 'places', 'exp.recent', 'exp.by_goal', 'exp_field']);

// Matches select.mjs asOfSec priority: positive finite report_unix wins, then legacy c.now, c.recvAt (ms), then --now.
export function replayNowSec(c, nowFallback = null) {
  if (Number.isFinite(c?.report_unix) && c.report_unix > 0) return c.report_unix;
  if (Number.isFinite(c?.body?.report_unix) && c.body.report_unix > 0) return c.body.report_unix;
  if (typeof c?.now === 'number' && Number.isFinite(c.now)) return c.now;
  if (typeof c?.recvAt === 'number' && Number.isFinite(c.recvAt)) return c.recvAt / 1000;
  return Number.isFinite(nowFallback) ? nowFallback : null;
}

// Feeds stored side facts (if present on c or c.body) through the same readSideBundle boundary as live plan calls.
// Absent side facts stay unknown with warnings; nothing is restored from report text.
export function replaySelectInput(c, { view = null, name = 'Gemini', hostName = '', mem = null, nowFallback = null } = {}) {
  const src = c?.body && typeof c.body === 'object' ? c.body : {};
  const report = c?.report ?? src.report ?? {};
  const side = readSideBundle({
    stock: c?.stock ?? src.stock,
    goal_facts: c?.goal_facts ?? src.goal_facts,
    events_facts: c?.events_facts ?? src.events_facts,
    gear_facts: c?.gear_facts ?? src.gear_facts,
    vitals_facts: c?.vitals_facts ?? src.vitals_facts,
    world_facts: c?.world_facts ?? src.world_facts,
    obs_facts: c?.obs_facts ?? src.obs_facts,
  }, report);
  const rawCanRecall = typeof c?.select_in?.canRecall === 'boolean'
    ? c.select_in.canRecall
    : typeof c?.canRecall === 'boolean'
      ? c.canRecall
      : undefined;
  const rawMultiMember = typeof c?.select_in?.multiMember === 'boolean'
    ? c.select_in.multiMember
    : typeof c?.body?.multi_member === 'boolean'
      ? c.body.multi_member
      : typeof c?.multiMember === 'boolean'
        ? c.multiMember
        : undefined;
  return {
    pk: '',
    report,
    view,
    name,
    hostName,
    mem,
    nowSec: replayNowSec(c, nowFallback),
    side,
    ...(rawCanRecall !== undefined ? { canRecall: rawCanRecall } : {}),
    ...(rawMultiMember !== undefined ? { multiMember: rawMultiMember } : {}),
  };
}

function main() {
  const openMemory = createMemoryOpener();
  const arg = (k, d = null) => { const i = process.argv.indexOf(`--${k}`); return i < 0 ? d : process.argv[i + 1]; };
  const readJson = (f) => JSON.parse(fs.readFileSync(f, 'utf8').replace(/^\uFEFF/, ''));
  const calls = fs.readFileSync(arg('calls'), 'utf8').trim().split('\n').filter(Boolean).map((l) => JSON.parse(l));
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
  const nowFallback = arg('now') != null ? +arg('now') : null;

  function goldOf(c, report) {
    let j; try { j = readJson(path.join(goldDir, 'judgeA', `${c.id}.json`)); } catch { return null; }
    const must = new Set(), help = new Set();
    for (const [id, lv] of Object.entries(j.sections || {})) {
      const n = LIST_IDS.has(id) ? listItems(report, id).length : 0, it = j.items?.[id], tgt = lv === 'must' ? must : help;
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
    const src = c?.body && typeof c.body === 'object' ? c.body : {};
    const report = c.report ?? src.report ?? {};
    const name = c.member || arg('member', 'Gemini');
    const body = { report_id: c.report_id ?? src.report_id, goal_rev: c.rev ?? c.goal_rev ?? src.goal_rev ?? 0, report };
    const fullBrief = briefRaw.split('{{name}}').join(name);
    const full = fullBrief.length + reportTurn(body, { index: c.index || '', searchNote: NOTE }).length;
    const selIn = replaySelectInput(c, { view, name, hostName: arg('host', ''), mem, nowFallback });
    const s = selector.on() ? selector.select(selIn)
      : { report, brief: fullBrief, facts: '', cuts: [], log: { dropped: null, facts: 0, fact_chars: 0, ms: 0, cuts: [], stops: {}, closed: 0, brief_head_chars: fullBrief.length, stock_warning: selIn.side.stock.warning || undefined, goal_facts_warning: selIn.side.goal.warning || undefined, events_facts_warning: selIn.side.events.warning || undefined, gear_facts_warning: selIn.side.gear.warning || undefined, vitals_facts_warning: selIn.side.vitals.warning || undefined, world_facts_warning: selIn.side.world.warning || undefined, obs_facts_warning: selIn.side.obs.warning || undefined } };
    if (s.log.order_graph) { graph.asked += s.log.order_graph.asked; graph.found += s.log.order_graph.found; }
    const turn = reportTurn({ ...body, report: s.report }, { index: c.index || '', searchNote: NOTE, facts: s.facts, lead: s.varying || '', numberLast: !!s.split });
    const brief = s.brief || fullBrief;
    const cutIdx = new Map(s.cuts.map((x) => [x.id, new Set(x.idx)]));
    const has = (u) => {
      if (u.startsWith('b:')) return !s.log.dropped || !s.log.dropped.includes(u.slice(2));
      if (u.startsWith('sec:')) return true;
      const m = u.match(/^it:(.+)#(\d+)$/); return !cutIdx.has(m[1]) || cutIdx.get(m[1]).has(+m[2]);
    };
    const g = goldDir ? goldOf(c, report) : null;
    const sideWarnings = {};
    for (const k of ['stock_warning', 'goal_facts_warning', 'events_facts_warning', 'gear_facts_warning', 'vitals_facts_warning', 'world_facts_warning', 'obs_facts_warning']) {
      if (s.log[k]) sideWarnings[k] = s.log[k];
    }
    const row = { id: c.id, trigger: report.wake?.trigger, full, sent: brief.length + turn.length, brief: brief.length, turn: turn.length, head: s.log.brief_head_chars, facts: s.log.facts, fact_chars: s.log.fact_chars, ms: s.log.ms, cuts: s.log.cuts, dropped: s.log.dropped, stops: s.log.stops, closed: s.log.closed,
      ...(Object.keys(sideWarnings).length ? { side_warnings: sideWarnings } : {}),
      brief_head: s.brief ? s.brief.slice(0, s.log.brief_head_chars) : null };
    if (g) { row.must = g.must.size; row.missed = [...g.must].filter((u) => !has(u)); row.help = g.help.size; row.helpKept = [...g.help].filter(has).length; }
    rows.push(row);
    const work = report.state?.work || {}, bodyState = report.state?.body || {};
    const orders = Array.isArray(work.host_orders) ? work.host_orders : [];
    const activeOrder = orders.find((o) => o?.active) || orders[0] || null;
    const otherOrders = orders.filter((o) => o && o !== activeOrder);
    if (s.facts) factsOut.push(`--- ${c.id} ${row.trigger} | order: ${activeOrder?.text || ''} (${activeOrder?.state || ''}) | open: ${otherOrders.map((o) => o.text).join(' / ')} | goal: ${work.goal_now?.text || ''} | running: ${work.goal_now?.running || ''} | bag: ${JSON.stringify(bodyState.me?.bag || {})}`, ...s.facts.split('\n').slice(1));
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
    order_graph: { memory: arg('mem') || null, ...graph },
  };
  if (goldDir) {
    sum.must_calls = withMust.length; sum.all_must = withMust.filter((r) => !r.missed.length).length; sum.missed = withMust.filter((r) => r.missed.length).map((r) => ({ id: r.id, missed: r.missed }));
    sum.help_kept = +(withHelp.reduce((a, r) => a + r.helpKept / r.help, 0) / withHelp.length).toFixed(3);
    try { const sp = readJson(path.join(goldDir, 'split.json')); const ck = withMust.filter((r) => sp.check.includes(r.id)); sum.check = `${ck.filter((r) => !r.missed.length).length}/${ck.length}`; } catch { /* no split */ }
  }
  console.log(JSON.stringify(sum, null, 1));
  if (arg('facts')) fs.writeFileSync(arg('facts'), factsOut.join('\n') + '\n');
  if (arg('out')) fs.writeFileSync(arg('out'), JSON.stringify({ sum, rows: rows.map(({ brief_head, ...r }) => r) }, null, 1));
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
