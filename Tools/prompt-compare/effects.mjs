// effects.mjs — the REPORT-EFFECTS lines of a dual-render run (프롬프트 구조 1단계 설계 4-3), one per report, checked:
//   (가) dual on: the old pieces wrote nothing — the state rows the same around every piece (old_hash=same), no log line, event or
//        record post while they ran (inold=log:0,event:0,rec:0), every state row and exit read (no hash_missing)
//   (다) dual on: Render wrote nothing (render_hash=same)
//   (라) every report: Render drawn twice gave the same bytes, or differs only by the clock rule (render2=diff@… around a clock)
//   (마) dual on: the old ReportJson stopped where Gather's steps were (order=ok) and ended (old=ok)
// and the cover (설계 7-1): gather=Ek:R1+R27,… (dual on) names the state rows each Gather step changed; per run of on reports in a
// row (a part of the run), the steps that changed a row and the steps that never did.
import { maskText, MASK_KEYS } from './firstreport.mjs';

const LINE = /REPORT-EFFECTS r=(\d+) dual=(on|off) order=(\S+) gather=(\S*) render2=(same|diff@(\d+) "(.*?)"\/"(.*?)") render_hash=(\S+) oldseg=(\d+) old_hash=(\S+) inold=log:(-?\d+),event:(-?\d+),rec:(-?\d+) old=(\w+) clock_ms=(\S+)/;
const nums = (s) => (String(s).match(/\d+(?:\.\d+)?/g) || []).map(Number);

// gather: {step: [rows it changed]} with the switch on, null off (gather=na)
const steps = (s) => s === 'na' ? null : Object.fromEntries(s.split(',').filter(Boolean).map((kv) => { const [k, v = '-'] = kv.split(':'); return [k, v === '-' ? [] : v.split('+')]; }));

export function parseEffects(text) {
  const out = [];
  for (const l of String(text).split(/\r?\n/)) {
    const m = l.match(LINE); if (!m) continue;
    out.push({ r: +m[1], dual: m[2], order: m[3], gather: steps(m[4]), render2: m[6] == null ? 'same' : 'diff', at: m[6] == null ? null : +m[6], a: m[7], b: m[8],
      render_hash: m[9], oldseg: +m[10], old_hash: m[11], inold: { log: +m[12], event: +m[13], rec: +m[14] }, old: m[15], clock_ms: m[16],
      inold_at: (l.match(/ inold_at=(\S+)/) || [])[1] || null, hash_missing: (l.match(/ hash_missing=(\S+)/) || [])[1] || null });
  }
  return out;
}

// the snippets around a render2 difference: the clock rule (the same once the time words and the time keys' numbers are masked, each
// number within one of the other's)
const keyMask = (s) => MASK_KEYS.reduce((t, k) => t.replace(new RegExp('\\b' + k + '[\'"]?:\\d+', 'g'), k + ':#'), String(s));
const clockSnip = (a, b) => maskText(keyMask(a)) === maskText(keyMask(b)) && nums(a).length === nums(b).length && nums(a).every((v, i) => Math.abs(v - nums(b)[i]) <= 1);

// the cover of each run of on reports in a row: the steps that changed a state row (with the rows and how many reports) and the ones
// that never did
export function cover(rows) {
  const parts = [];
  let cur = null;
  for (const x of rows) {
    if (x.dual !== 'on' || !x.gather) { cur = null; continue; }
    if (!cur) parts.push(cur = { from_r: x.r, reports: 0, steps: {} });
    cur.reports++; cur.to_r = x.r;
    for (const [k, rs] of Object.entries(x.gather)) {
      const s = cur.steps[k] ??= { reports: 0, rows: [] };
      if (rs.length) { s.reports++; for (const r of rs) if (!s.rows.includes(r)) s.rows.push(r); }
    }
  }
  return parts.map((p) => ({ from_r: p.from_r, to_r: p.to_r, reports: p.reports,
    written: Object.entries(p.steps).filter(([, s]) => s.reports).map(([k, s]) => ({ step: k, reports: s.reports, rows: s.rows })),
    never: Object.entries(p.steps).filter(([, s]) => !s.reports).map(([k]) => k) }));
}

export function effectsCheck(text) {
  const rows = parseEffects(text), on = rows.filter((x) => x.dual === 'on'), off = rows.filter((x) => x.dual === 'off'), problems = [];
  for (const x of on) {
    if (x.old_hash !== 'same') problems.push(`(가) r=${x.r} old pieces changed state rows: ${x.old_hash}`);
    if (x.inold.log || x.inold.event || x.inold.rec) problems.push(`(가) r=${x.r} old pieces: log ${x.inold.log}, events ${x.inold.event}, record posts ${x.inold.rec}${x.inold_at ? ` (the pieces after ${x.inold_at})` : ''}`);
    if (x.render_hash !== 'same') problems.push(`(다) r=${x.r} Render changed state rows: ${x.render_hash}`);
    if (x.order !== 'ok' || x.old !== 'ok') problems.push(`(마) r=${x.r} order=${x.order} old=${x.old}`);
    if (x.hash_missing) problems.push(`(가) r=${x.r} state rows or exits not read (a renamed field: fix AIReportDual's row): ${x.hash_missing}`);
  }
  let clock = 0;
  for (const x of rows) if (x.render2 === 'diff') { if (clockSnip(x.a, x.b)) clock++; else problems.push(`(라) r=${x.r} Render twice differs at ${x.at}: "${x.a}" / "${x.b}"`); }
  return { ok: rows.length > 0 && problems.length === 0, reports: rows.length, on: on.length, off: off.length, render2_clock: clock, cover: cover(rows), problems };
}
