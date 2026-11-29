// waitclass.mjs — what a long frame waited on, from the HITCH line's probe fields (waitdiag 2026-11-14,
// work/2026-11/2026-11-13-준비계산-나누기/waitdiag-impl-1.md; wait-frames.md 5절), joined with the live-run system monitor
// (Tools/frame-hitch/sysmon.ps1) by wall clock. A module of hitch.mjs (its "wait classes" part; --sysmon <dir>; its
// selftest runs selftestWait):
//
//   node Tools/frame-hitch/hitch.mjs <Player.log> [--sysmon <dir>]
//
// The probe fields (AIWaitProbe.Fields, before " | sections"):
//   "; probe main=3.21ms proc=45.2ms procTimes=46.9ms sys=10.4% cpus=16 ioR=2 ioW=5 ioO=40 ioKB=40 rate=4.700GHz at=01:09:12.345"
// Classes (frame F ms; main M = the main thread's CPU in the frame, cycle-exact; others O = proc - M = the game's other
// threads — job workers, audio AND the render thread: the render thread counts as an "other game thread" here, so a
// frame whose main thread waited on the GPU while the render thread was busy reads as job-wait; S = the whole machine's
// busy %, N processors):
//   compute        M >= F/2: the main thread worked most of the frame
//   other-process  S >= 90 and the other processes' share (S/100*N - proc/F) is at least half the machine: the machine was
//                  full with someone else's work, the main thread was not scheduled
//   job-wait       O/F >= 1 (the game's other threads together kept at least one processor busy over the frame) while the
//                  main thread mostly did not run: it waited while the game's jobs / render thread worked (busy together
//                  is not proof that it waited FOR them; a long frame alone gives no baseline of the usual O/F)
//   other-wait     the rest (was "dpc-io"): the main thread, the game's other threads and the machine were all mostly idle —
//                  it waited on something that is not CPU work in this process: the GPU (present), a lock held by a
//                  sleeping thread, disk or network IO, an interrupt / DPC. Nothing here tells these apart; the hints narrow
//                  it: io (the process did IO in the frame), dpc (sysmon's DPC+interrupt share at that second is high), log
//                  (a log section of 30 ms or more)
// The thresholds (T) are provisional: set before any live run with these fields, to be tuned on the first one (the report
// says so on its thresholds line). proc can lag the running threads by a few ms (QueryProcessCycleTime adds a running
// thread's current slice late), so O near the job-wait threshold is uncertain.
// Lines without the probe (older logs): "compute" / "wait (old line)" from "main thread cpu" (15.6 ms steps) when it is
// there, else "unknown".
import fs from 'fs';
import path from 'path';

export const T = { computeShare: 0.5, jobCores: 1.0, sysFull: 90, otherHalf: 0.5, dpcPct: 5, nearCounterMs: 1500, nearTopMs: 6000, eventMs: 5000,
  // 검수 M2 · 재검수 R-M2 (downlog-review.md): the paging hints are relative to the same run's other HITCH lines, as RATES —
  // the machine's hard-fault reads per second of the frame at least pagingTimes x the median rate of the other lines (and at
  // least pagingMin reads); this process's hard faults per second of its window likewise. Fewer than pagingBaseMin other lines:
  // no baseline, no hint (the report says so). 재검수 R-M1: the process window must cover at least procCoverShare of the frame
  // and the frame be at least procWindowShare of the window (a window before the frame says nothing of it)
  pagingTimes: 3, pagingMin: 20, procFaultTimes: 3, procFaultMin: 20, pagingBaseMin: 5, procCoverShare: 0.5, procWindowShare: 0.2 };

const num = s => (s == null || s === '?') ? NaN : parseFloat(s);
// the probe fields of one HITCH line (null when it has none)
export function probeOf(line) {
  const m = line.match(/; probe main=(\S+) proc=(\S+) procTimes=(\S+) sys=(\S+) cpus=(\d+) ioR=(\S+) ioW=(\S+) ioO=(\S+) ioKB=(\S+) rate=(\S+?)(?: at=(\d\d:\d\d:\d\d(?:\.\d+)?))?(?= \| |;|$)/);
  if (!m) return null;
  return { main: num(m[1]), proc: num(m[2]), procTimes: num(m[3]), sys: num(m[4]), cpus: +m[5], ioR: num(m[6]), ioW: num(m[7]), ioO: num(m[8]), ioKB: num(m[9]), rate: num(m[10]), at: m[11] || null };
}
// goals.check 대기 5.2 (2026-11-15): "; sys hard-fault reads +N pages +M" — the whole machine's hard page fault reads in the
// frame (AIWaitProbe.PagingFields; null when the line has none)
export function pagingOf(line) {
  const m = line.match(/; sys hard-fault reads \+(\d+) pages \+(\d+|\?)/);
  return m ? { reads: +m[1], pages: num(m[2]) } : null;
}
// 검수 M2: "; proc hard faults +N in 1.0s, 0.4s old" — this process's own hard faults over the last 1 s sample window
// (AIHardFaults: a thread-pool timer; the frame is in or near that window, not equal to it)
export function procFaultsOf(line) {
  const m = line.match(/; proc hard faults \+(\d+) in ([\d.]+)s, ([\d.]+)s old/);
  return m ? { n: +m[1], win: +m[2], age: +m[3] } : null;
}
// 재검수 R-M1: "HITCHPF at=<the HITCH's at=> frame Xms: proc hard faults +N over Ys covering it (as before its start, bs after
// its end)" — the window from the last sample before the frame to the first after it (AIFrameProf.TakeHitchFaults)
export function procCoverOf(line) {
  const m = line.match(/HITCHPF at=(\S+) frame ([\d.]+)ms: proc hard faults \+(\d+) over ([\d.]+)s covering it \(([\d.]+)s before its start, ([\d.]+)s after its end\)/);
  return m ? { at: m[1], frame: +m[2], n: +m[3], span: +m[4], before: +m[5], after: +m[6] } : null;
}
const sortedNum = a => a.filter(Number.isFinite).sort((x, y) => x - y);
// 재검수 R-M2: the median of a sorted list without one value equal to x (the line itself; x NaN: none left out); NaN when fewer
// than T.pagingBaseMin values are left
export function medianWithout(sorted, x) {
  const n = sorted.length; let i = -1;
  if (Number.isFinite(x)) { let lo = 0, hi = n; while (lo < hi) { const m = (lo + hi) >> 1; if (sorted[m] < x) lo = m + 1; else hi = m; } if (lo < n && sorted[lo] === x) i = lo; }
  const m = i >= 0 ? n - 1 : n;
  if (m < T.pagingBaseMin) return NaN;
  const at = j => (i >= 0 && j >= i) ? sorted[j + 1] : sorted[j];
  return m % 2 ? at((m - 1) / 2) : (at(m / 2 - 1) + at(m / 2)) / 2;
}
// the machine's hard-fault reads per second of the frame; this process's hard faults per second of its HITCH-line window
export const pagingRate = h => h.paging && h.frame > 0 ? h.paging.reads / (h.frame / 1000) : NaN;
export const procRate = h => h.procFaults && h.procFaults.win > 0 ? h.procFaults.n / h.procFaults.win : NaN;
// 검수 M2 · 재검수 R-M2: the run's rates the hints are measured against (each line is measured without itself)
export function pagingContext(hitches) {
  return { rates: sortedNum(hitches.map(pagingRate)), procRates: sortedNum(hitches.map(procRate)) };
}
// 재검수 R-M1: the process window for a frame — the HITCHPF window covering it when there is one, else the HITCH line's own
// window (which ENDED age s before the line: it overlaps the frame by max(0, min(win, F - age))); cover = the share of the
// frame inside it, share = the share of it that is the frame. The count is every thread of the process, not the main thread.
export function procWindow(h) {
  const F = h.frame / 1000;
  if (h.procCover) { const c = h.procCover; return { n: c.n, win: c.span, cover: 1, share: c.span > 0 ? Math.min(1, F / c.span) : 0, src: 'HITCHPF' }; }
  if (h.procFaults) { const p = h.procFaults; const ov = Math.max(0, Math.min(p.win, F - p.age)); return { n: p.n, win: p.win, cover: F > 0 ? ov / F : 0, share: p.win > 0 ? ov / p.win : 0, src: 'line' }; }
  return null;
}
// the baselines as the report's thresholds line says them
export function pagingBaseline(ctx) {
  const say = (name, k) => k - 1 < T.pagingBaseMin ? `${name} baseline: too few HITCH lines (${k}) — no ${name} hints` : `${name} baseline: ${k} HITCH lines, median rate ${f1(medianWithout(name === 'paging' ? ctx.rates : ctx.procRates, NaN))}/s`;
  return say('paging', ctx.rates.length) + '; ' + say('proc-paging', ctx.procRates.length);
}
// the older fields (기록쓰기분리 구현 3): "; main thread cpu Xms; page faults +N"
export function oldCpuOf(line) {
  const c = line.match(/; main thread cpu ([\d.]+)ms/), p = line.match(/; page faults \+(\d+)/);
  return { cpu: c ? +c[1] : NaN, pf: p ? +p[1] : NaN };
}

// h: { frame, sections:[{name, ms}], probe, cpu }; sys: optional sysmon sample near the frame ({dpc, intr})
export function classify(h, sys = null, ctx = null) {
  const F = h.frame, p = h.probe;
  const logMax = Math.max(0, ...(h.sections || []).filter(s => s.name === 'log').map(s => s.max ?? s.ms));
  const hints = [];
  if (logMax >= 30) hints.push('log');
  if (!p) {
    if (Number.isFinite(h.cpu)) return { cls: h.cpu >= F * T.computeShare ? 'compute' : 'wait (old line)', hints, why: `main thread cpu ${h.cpu}ms (15.6 ms steps)` };
    return { cls: 'unknown', hints, why: 'no cpu fields' };
  }
  const M = Number.isFinite(p.main) ? p.main : h.cpu;   // before the rate was measured: the coarse value
  if (!Number.isFinite(M)) return { cls: 'unknown', hints, why: 'main thread cpu not read' };
  if (M >= F * T.computeShare) return { cls: 'compute', hints, why: `main ${M.toFixed(1)}ms of ${F.toFixed(1)}` };
  const proc = Number.isFinite(p.proc) ? p.proc : p.procTimes;
  const O = Number.isFinite(proc) ? Math.max(0, proc - M) : NaN, N = p.cpus || 1;
  if (Number.isFinite(p.sys) && p.sys >= T.sysFull) {
    const otherCores = p.sys / 100 * N - (Number.isFinite(proc) ? proc / F : 0);
    if (otherCores >= N * T.otherHalf) return { cls: 'other-process', hints, why: `machine ${p.sys}% busy, other processes ~${otherCores.toFixed(1)} of ${N} processors` };
  }
  if (Number.isFinite(O) && O / F >= T.jobCores) return { cls: 'job-wait', hints, why: `other game threads ${O.toFixed(1)}ms = ${(O / F).toFixed(2)} processors over the frame, main ${M.toFixed(1)}ms` };
  if ((p.ioR || 0) + (p.ioW || 0) > 0 || (p.ioKB || 0) > 0) hints.push('io');
  // 검수 M2 · 재검수: relative to the run (ctx = pagingContext; none without it) — 'paging' = the machine's hard-fault reads per
  // second of the frame stand out (the disk was busy: anyone's reads, not proof of our own); 'proc-paging' = this process's
  // hard faults per second of a window that covers the frame stand out (every thread of the process, not the main thread's)
  if (ctx && h.paging) {
    const base = medianWithout(ctx.rates, pagingRate(h));
    if (Number.isFinite(base) && h.paging.reads >= T.pagingMin && pagingRate(h) >= T.pagingTimes * base) hints.push('paging');
  }
  const pw = ctx ? procWindow(h) : null;
  if (pw && pw.cover >= T.procCoverShare && pw.share >= T.procWindowShare && pw.n >= T.procFaultMin) {
    const base = medianWithout(ctx.procRates, procRate(h));
    if (Number.isFinite(base) && pw.n / pw.win >= T.procFaultTimes * base) hints.push('proc-paging');
  }
  if (sys && Number.isFinite(sys.dpc) && (sys.dpc + (sys.intr || 0)) >= T.dpcPct) hints.push('dpc');
  return { cls: 'other-wait', hints, why: `main ${M.toFixed(1)}ms, other game threads ${Number.isFinite(O) ? O.toFixed(1) : '?'}ms, machine ${Number.isFinite(p.sys) ? p.sys + '%' : '?'} busy` };
}

// ---------------------------------------------------------------- wall clock
// typeperf "11/14/2026 08:42:22.012" and ISO "2026-11-14T08:42:22.012" (local time) -> ms
export function parseLocal(s) {
  let m = s.match(/^(\d{1,2})\/(\d{1,2})\/(\d{4}) (\d{1,2}):(\d\d):(\d\d)(?:\.(\d+))?/);
  if (m) return new Date(+m[3], +m[1] - 1, +m[2], +m[4], +m[5], +m[6], m[7] ? +(m[7] + '00').slice(0, 3) : 0).getTime();
  m = s.match(/^(\d{4})-(\d\d)-(\d\d)[T ](\d\d):(\d\d):(\d\d)(?:\.(\d+))?/);
  if (m) return new Date(+m[1], +m[2] - 1, +m[3], +m[4], +m[5], +m[6], m[7] ? +(m[7] + '00').slice(0, 3) : 0).getTime();
  return NaN;
}
// "01:09:12.345" on the day nearest to refMs (a run over midnight picks the right day)
export function atOn(at, refMs) {
  const m = at.match(/^(\d\d):(\d\d):(\d\d)(?:\.(\d+))?$/); if (!m || !Number.isFinite(refMs)) return NaN;
  const d = new Date(refMs); let best = NaN;
  for (const k of [-1, 0, 1]) {
    const v = new Date(d.getFullYear(), d.getMonth(), d.getDate() + k, +m[1], +m[2], +m[3], m[4] ? +(m[4] + '00').slice(0, 3) : 0).getTime();
    if (!Number.isFinite(best) || Math.abs(v - refMs) < Math.abs(best - refMs)) best = v;
  }
  return best;
}
// the scene marks' wall clock ("TEST-ONLY scene begin|end name=… wall=2026-11-13T23:43:27") against the log's t=: for lines
// without at= (older logs) wall = mark wall + (t - mark t)
export function wallMarks(text) {
  const out = [];
  for (const l of text.split(/\r?\n/)) {
    const m = l.match(/\bt=(\d+(?:\.\d+)?) .*?\bwall=(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)/);
    if (m) out.push({ t: +m[1], wall: parseLocal(m[2]) });
  }
  return out;
}
export function wallOf(h, marks, refMs) {
  if (h.probe && h.probe.at) {
    const ref = Number.isFinite(refMs) ? refMs : (marks.length ? marks[0].wall + (h.t - marks[0].t) * 1000 : NaN);
    return atOn(h.probe.at, ref);
  }
  if (!marks.length || !Number.isFinite(h.t)) return NaN;
  let best = marks[0]; for (const k of marks) if (Math.abs(k.t - h.t) < Math.abs(best.t - h.t)) best = k;
  return best.wall + (h.t - best.t) * 1000;
}

// ---------------------------------------------------------------- the system monitor's files (sysmon.ps1)
function csvRow(l) { const out = []; let cur = '', q = false; for (let i = 0; i < l.length; i++) { const c = l[i]; if (q) { if (c === '"') { if (l[i + 1] === '"') { cur += '"'; i++; } else q = false; } else cur += c; } else if (c === '"') q = true; else if (c === ',') { out.push(cur); cur = ''; } else cur += c; } out.push(cur); return out; }
function readCsv(file) { if (!fs.existsSync(file)) return []; return fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '').split(/\r?\n/).filter(l => l.trim()).map(csvRow); }
export function readSysmon(dir) {
  const r = { dir, counters: [], top: [], events: [], meta: '' };
  const c = readCsv(path.join(dir, 'counters.csv'));
  if (c.length > 1) {
    const head = c[0];
    const col = re => head.findIndex(h => re.test(h));
    const ix = { total: col(/\\Processor\(_Total\)\\% Processor Time$/), dpc: col(/% DPC Time$/), intr: col(/% Interrupt Time$/), priv: col(/% Privileged Time$/), diskq: col(/Current Disk Queue Length$/), runq: col(/Processor Queue Length$/), hard: col(/Page Reads\/sec$/) };
    for (const row of c.slice(1)) {
      const at = parseLocal(row[0]); if (!Number.isFinite(at)) continue;
      const v = k => ix[k] >= 0 ? parseFloat(row[ix[k]]) : NaN;
      r.counters.push({ at, total: v('total'), dpc: v('dpc'), intr: v('intr'), priv: v('priv'), diskq: v('diskq'), runq: v('runq'), hard: v('hard') });
    }
  }
  for (const row of readCsv(path.join(dir, 'top.csv')).slice(1)) { const at = parseLocal(row[0]); if (Number.isFinite(at)) r.top.push({ at, name: row[2], pid: +row[1], cpu: parseFloat(row[3]) }); }
  for (const f of ['events-system.csv', 'events-application.csv']) for (const row of readCsv(path.join(dir, f)).slice(1)) { const at = parseLocal(row[0]); if (Number.isFinite(at)) r.events.push({ at, log: f.includes('system') ? 'System' : 'Application', id: row[1], level: row[2], provider: row[3], msg: (row[4] || '').slice(0, 120) }); }
  if (fs.existsSync(path.join(dir, 'meta.txt'))) r.meta = fs.readFileSync(path.join(dir, 'meta.txt'), 'utf8');
  r.from = r.counters.length ? r.counters[0].at : NaN; r.to = r.counters.length ? r.counters[r.counters.length - 1].at : NaN;
  return r;
}
export function sysNear(sm, at) {
  if (!sm || !Number.isFinite(at)) return null;
  let best = null; for (const s of sm.counters) if (!best || Math.abs(s.at - at) < Math.abs(best.at - at)) best = s;
  if (!best || Math.abs(best.at - at) > T.nearCounterMs) return null;
  let topAt = NaN; for (const t of sm.top) if (!Number.isFinite(topAt) || Math.abs(t.at - at) < Math.abs(topAt - at)) topAt = t.at;
  const top = Number.isFinite(topAt) && Math.abs(topAt - at) <= T.nearTopMs ? sm.top.filter(t => t.at === topAt).sort((a, b) => b.cpu - a.cpu).slice(0, 3) : [];
  const ev = sm.events.filter(e => Math.abs(e.at - at) <= T.eventMs);
  return { ...best, dt: best.at - at, top, ev };
}

// ---------------------------------------------------------------- the report part
const pct = (a, q) => { if (!a.length) return NaN; const s = [...a].sort((x, y) => x - y); return s[Math.min(s.length - 1, Math.max(0, Math.ceil(q * s.length) - 1))]; };
const f1 = v => Number.isFinite(v) ? v.toFixed(1) : '-';
const mean = a => { const v = a.filter(Number.isFinite); return v.length ? v.reduce((x, y) => x + y, 0) / v.length : NaN; };   // a sample typeperf left blank is not a 0
const hhmmss = ms => { if (!Number.isFinite(ms)) return '-'; const d = new Date(ms); const z = (n, k = 2) => String(n).padStart(k, '0'); return `${z(d.getHours())}:${z(d.getMinutes())}:${z(d.getSeconds())}.${z(d.getMilliseconds(), 3)}`; };

// hitches: hitch.mjs analyse().hitch (each with probe / cpu); text: the log (for the scene marks); sm: readSysmon or null
export function waitReport(hitches, text, sm = null, list = 30) {
  const out = []; const p = s => out.push(s);
  const marks = wallMarks(text || '');
  const withProbe = hitches.filter(h => h.probe).length;
  p(`\n## wait classes (${withProbe}/${hitches.length} HITCH lines with probe fields)`);
  if (!hitches.length) { p('- no HITCH lines'); return out.join('\n'); }
  if (!withProbe) p('- no probe fields: a log older than waitdiag-20261114; classed from "main thread cpu" where it is there (15.6 ms steps: compute or wait only)');
  const ref = sm && Number.isFinite(sm.from) ? sm.from : NaN;
  const ctx = pagingContext(hitches);   // 검수 M2: the paging hints are relative to this run
  const rows = hitches.map(h => { const wall = wallOf(h, marks, ref); const s = sm ? sysNear(sm, wall) : null; return { h, wall, s, c: classify(h, s, ctx) }; });
  const by = new Map(); for (const r of rows) { if (!by.has(r.c.cls)) by.set(r.c.cls, []); by.get(r.c.cls).push(r); }
  for (const cls of ['compute', 'job-wait', 'other-process', 'other-wait', 'wait (old line)', 'unknown']) {
    const g = by.get(cls); if (!g) continue;
    const hint = new Map(); for (const r of g) for (const k of r.c.hints) hint.set(k, (hint.get(k) || 0) + 1);
    const fr = g.map(r => r.h.frame), mains = g.map(r => r.h.probe ? r.h.probe.main : r.h.cpu).filter(Number.isFinite);
    const others = g.filter(r => r.h.probe && Number.isFinite(r.h.probe.proc) && Number.isFinite(r.h.probe.main)).map(r => Math.max(0, r.h.probe.proc - r.h.probe.main));
    const sys = g.map(r => r.h.probe ? r.h.probe.sys : NaN).filter(Number.isFinite);
    p(`- ${cls}: ${g.length}; frame p50 ${f1(pct(fr, .5))}ms max ${f1(Math.max(...fr))}; main p50 ${f1(pct(mains, .5))}ms; other game threads p50 ${f1(pct(others, .5))}ms; machine busy p50 ${f1(pct(sys, .5))}%${hint.size ? `; hints ${[...hint].map(([k, v]) => `${k} ${v}`).join(', ')}` : ''}`);
  }
  p(`- thresholds (PROVISIONAL, set before any live run; tune on the first one): compute main >= ${T.computeShare} x frame; other-process machine >= ${T.sysFull}% with other processes >= ${T.otherHalf} of it; job-wait other game threads (render thread included) >= ${T.jobCores} processor; other-wait = the rest (GPU / lock / IO / DPC, not told apart); dpc hint DPC+interrupt >= ${T.dpcPct}%; paging / proc-paging hints: the machine's hard-fault reads per second of the frame / this process's hard faults per second of a window covering >= ${T.procCoverShare} of the frame (and the frame >= ${T.procWindowShare} of it) >= ${T.pagingTimes} x the median rate of the other HITCH lines and >= ${T.pagingMin}; ${pagingBaseline(ctx)}`);
  if (sm) {
    const joined = rows.filter(r => r.s);
    p(`\n## joined with sysmon (${sm.dir}; ${sm.counters.length} samples ${hhmmss(sm.from)}-${hhmmss(sm.to)}, top ${sm.top.length} rows, events ${sm.events.length})`);
    const remote = (sm.meta.match(/^remote:.*$/m) || [])[0]; if (remote) p(`- ${remote}`);
    for (const l of (sm.meta.match(/^skipped:.*$/mg) || [])) p(`- ${l}`);
    p(`- HITCH frames with a sample within ${T.nearCounterMs / 1000}s: ${joined.length}/${rows.length}${rows.some(r => !Number.isFinite(r.wall)) ? ` (${rows.filter(r => !Number.isFinite(r.wall)).length} without a wall clock: no at= and no scene mark)` : ''}`);
    for (const cls of ['compute', 'job-wait', 'other-process', 'other-wait', 'wait (old line)', 'unknown']) {
      const g = joined.filter(r => r.c.cls === cls); if (!g.length) continue;
      const m = k => f1(mean(g.map(r => r.s[k])));
      p(`  - ${cls} (${g.length}): mean at that second — machine ${m('total')}%, DPC ${m('dpc')}%, interrupt ${m('intr')}%, kernel ${m('priv')}%, disk queue ${m('diskq')}, hard page reads/s ${m('hard')}`);
    }
    const base = sm.counters; if (base.length) { const m = k => f1(mean(base.map(s => s[k]))); p(`  - (whole run, every second: machine ${m('total')}%, DPC ${m('dpc')}%, interrupt ${m('intr')}%, disk queue ${m('diskq')})`); }
    const ev = joined.filter(r => r.s.ev.length); if (ev.length) p(`- HITCH frames with a System/Application event within ${T.eventMs / 1000}s: ${ev.length} (${[...new Set(ev.flatMap(r => r.s.ev.map(e => e.provider)))].slice(0, 8).join(', ')})`);
  }
  const shown = rows.filter(r => r.c.cls !== 'compute').slice(0, list);
  if (shown.length) {
    p(`\n### waiting frames (first ${shown.length})`);
    p('| t | wall | frame | class | main | others | machine | io r/w/o KB | hints | sysmon DPC/intr/disk q | top processes | events |');
    p('|---:|---|---:|---|---:|---:|---:|---|---|---|---|---|');
    for (const r of shown) {
      const q = r.h.probe || {};
      const io = r.h.probe ? `${q.ioR}/${q.ioW}/${q.ioO} ${q.ioKB}` : '-';
      const others = Number.isFinite(q.proc) && Number.isFinite(q.main) ? f1(Math.max(0, q.proc - q.main)) : '-';
      p(`| ${f1(r.h.t)} | ${hhmmss(r.wall)} | ${f1(r.h.frame)} | ${r.c.cls} | ${f1(Number.isFinite(q.main) ? q.main : r.h.cpu)} | ${others} | ${f1(q.sys)} | ${io} | ${r.c.hints.join(',') || '-'} | ${r.s ? `${f1(r.s.dpc)}/${f1(r.s.intr)}/${f1(r.s.diskq)}` : '-'} | ${r.s ? r.s.top.map(t => `${t.name} ${f1(t.cpu)}`).join(', ') || '-' : '-'} | ${r.s ? r.s.ev.map(e => `${e.log[0]}${e.id} ${e.provider}`).slice(0, 2).join('; ') || '-' : '-'} |`);
    }
  }
  return out.join('\n');
}

// ---------------------------------------------------------------- selftest (called by hitch.mjs selftest too)
export function selftestWait(analyse) {
  const L = (t, frame, mod, cpu, probe, sections = 'ai:Claude 2.0') => `[AIPlayerSpike] t=${t} HITCH frame ${frame}ms: mod ${mod}ms, outside the mod ${(frame - mod).toFixed(1)}ms; GC gen0+0 gen1+0 gen2+0; log 0 lines 0 chars; main thread cpu ${cpu}ms; page faults +6${probe} | sections: ${sections} | AIs: Claude: decision none, prep none, planner none | unity dt 8.3ms`;
  const P = (main, proc, sys, at, io = 'ioR=0 ioW=0 ioO=3 ioKB=0') => `; probe main=${main} proc=${proc} procTimes=? sys=${sys} cpus=16 ${io} rate=4.700GHz at=${at}`;
  const text = [
    '[AIPlayerSpike] t=99.0 TEST-ONLY scene begin name=s wall=2026-11-14T01:09:00 tick=1',
    L(100.0, 60.0, 55.0, 46.9, P('52.10ms', '120.0ms', '20.0%', '01:09:01.000')),            // compute
    L(101.0, 70.0, 2.0, 0.0, P('3.20ms', '140.0ms', '25.0%', '01:09:02.000')),               // job-wait: others 136.8 = 1.95 processors
    L(102.0, 64.0, 2.0, 15.6, P('2.00ms', '20.0ms', '97.0%', '01:09:03.000')),               // other-process
    L(103.0, 80.0, 2.0, 0.0, P('1.00ms', '30.0ms', '8.0%', '01:09:04.000', 'ioR=0 ioW=4 ioO=9 ioKB=12')),   // other-wait (io)
    L(104.0, 66.0, 2.0, 0.0, P('?', '?', '?', '01:09:05.000')),                              // before the rate: old cpu 0 -> other-wait
    L(110.0, 58.0, 1.0, 0.0, ''),                                                            // old line: wait
    '[AIPlayerSpike] t=111.0 HITCH frame 60.9ms: mod 0.0ms, outside the mod 60.9ms; GC gen0+0 gen1+0 gen2+0; log 1 lines 238 chars | sections: - | AIs: - | unity dt 50.0ms',   // no cpu fields
  ].join('\n');
  const r = analyse(text);
  const cls = r.hitch.map(h => classify(h).cls);
  const ok1 = r.hitch.length === 7 && JSON.stringify(cls) === JSON.stringify(['compute', 'job-wait', 'other-process', 'other-wait', 'other-wait', 'wait (old line)', 'unknown'])
    && r.hitch[3].probe.ioW === 4 && classify(r.hitch[3]).hints.includes('io') && r.hitch[1].probe.at === '01:09:02.000' && r.hitch[0].probe.rate === 4.7 && Number.isNaN(r.hitch[4].probe.main);
  // sysmon join: a fixture folder as sysmon.ps1 writes it
  const dir = fs.mkdtempSync(path.join(process.env.TMP || process.env.TEMP || '.', 'waitclass-'));
  try {
    fs.writeFileSync(path.join(dir, 'counters.csv'), [
      '"(PDH-CSV 4.0) (Korea Standard Time)(-540)","\\\\PC\\Processor(_Total)\\% Processor Time","\\\\PC\\Processor(_Total)\\% DPC Time","\\\\PC\\Processor(_Total)\\% Interrupt Time","\\\\PC\\Processor(_Total)\\% Privileged Time","\\\\PC\\PhysicalDisk(_Total)\\Current Disk Queue Length","\\\\PC\\System\\Processor Queue Length","\\\\PC\\Memory\\Page Reads/sec"',
      ...[0, 1, 2, 3, 4, 5].map(i => `"11/14/2026 01:09:0${i}.100","${i === 4 ? 12 : 10}.0","${i === 4 ? 9.5 : 0.3}","${i === 4 ? 2.0 : 0.2}","3.0","${i === 4 ? 3 : 0}","0","0"`),
    ].join('\r\n'));
    fs.writeFileSync(path.join(dir, 'top.csv'), 'time,pid,name,cpu_pct\r\n2026-11-14T01:09:04.000,4,System,30.5\r\n2026-11-14T01:09:04.000,1234,CoreKeeper,180.2\r\n');
    fs.writeFileSync(path.join(dir, 'events-system.csv'), 'time,id,level,provider,message\r\n2026-11-14T01:09:06.000,7040,4,Service Control Manager,"서비스 시작 유형이 바뀌었습니다, ""자동"""\r\n');
    fs.writeFileSync(path.join(dir, 'meta.txt'), 'start: 2026-11-14T01:08:58\r\nremote: parsec process no; rdp no\r\nskipped: none\r\n');
    const sm = readSysmon(dir);
    const h3 = r.hitch[3], wall = wallOf(h3, wallMarks(text), sm.from), s = sysNear(sm, wall);
    const c3 = classify(h3, s);
    const old = r.hitch[5], wOld = wallOf(old, wallMarks(text), NaN);   // old line: scene mark 01:09:00 at t=99 -> t=110 is 01:09:11
    const rep = waitReport(r.hitch, text, sm, 10);
    const ok2 = sm.counters.length === 6 && s && s.dpc === 9.5 && s.top[0].name === 'CoreKeeper' && s.ev.length === 1 && s.ev[0].id === '7040' && c3.hints.includes('dpc')
      && hhmmss(wOld) === '01:09:11.000' && /job-wait: 1;/.test(rep) && /other-wait \(2\): mean at that second/.test(rep) && /remote: parsec process no/.test(rep) && rep.includes("thresholds (PROVISIONAL") && !/dpc-io/.test(rep) && /\| 103\.0 \| 01:09:04\.000 \| 80\.0 \| other-wait \|/.test(rep);
    // goals.check 대기 5.2: the hard-fault field after the probe — the probe still reads, the field reads, an other-wait gets 'paging'
    // 검수 M2 · 재검수 R-M1 · R-M2: the hints are relative rates. Usual lines: 100 ms frames with 10 reads (100/s) and 5 faults
    // in a 1 s window. A 700 ms frame at 1797 reads gets 'paging'; one at the same 100/s rate (70 reads) does not; with two
    // lines there is no baseline. A process window covering the frame gets 'proc-paging'; one that lies before it (age >= frame)
    // does not, and a HITCHPF window covering it does.
    const lp = L(105.0, 700.0, 690.0, 15.6, P('16.56ms', '52.7ms', '48.2%', '01:09:06.000', 'ioR=1 ioW=11 ioO=136 ioKB=154') + '; sys hard-fault reads +1797 pages +4251; proc hard faults +144 in 1.0s, 0.3s old');
    const hp = { frame: 700, sections: [], probe: probeOf(lp), cpu: 15.6, paging: pagingOf(lp), procFaults: procFaultsOf(lp) };
    const usual = [1, 2, 3, 4, 5, 6].map(k => ({ frame: 100, paging: { reads: 10, pages: 10 }, procFaults: { n: 5, win: 1, age: 0.5 } }));
    const ctx = pagingContext([...usual, hp]);
    const hLong = { ...hp, paging: { reads: 70, pages: 70 }, procFaults: { n: 5, win: 1, age: 0.3 } };
    const hOld = { ...hp, procFaults: { n: 144, win: 1, age: 0.9 } };
    const pfLine = '[AIPlayerSpike] t=105.9 HITCHPF at=01:09:06.000 frame 700.0ms: proc hard faults +150 over 1.9s covering it (0.6s before its start, 0.6s after its end)';
    const hCover = { ...hOld, procCover: procCoverOf(pfLine) };
    const has = (h, k, c = ctx) => classify(h, null, c).hints.includes(k);
    const ctx2 = pagingContext([usual[0], hp]);
    const ok3 = hp.probe && hp.probe.at === '01:09:06.000' && hp.paging.reads === 1797 && hp.paging.pages === 4251 && hp.procFaults.n === 144 && hp.procFaults.win === 1 && hp.procFaults.age === 0.3
      && medianWithout(ctx.rates, pagingRate(hp)) === 100 && medianWithout(ctx.procRates, procRate(hp)) === 5
      && classify(hp, null, ctx).cls === 'other-wait' && has(hp, 'paging') && has(hp, 'proc-paging')
      && !has(hLong, 'paging') && !has(hLong, 'proc-paging')
      && !has(hOld, 'proc-paging') && procWindow(hOld).cover === 0
      && hCover.procCover && hCover.procCover.at === '01:09:06.000' && hCover.procCover.n === 150 && has(hCover, 'proc-paging') && procWindow(hCover).src === 'HITCHPF'
      && !has(hp, 'paging', ctx2) && !has(hp, 'proc-paging', ctx2) && /paging baseline: too few HITCH lines \(2\)/.test(pagingBaseline(ctx2)) && /paging baseline: 7 HITCH lines/.test(pagingBaseline(ctx))
      && !classify(hp).hints.includes('paging')
      && pagingOf(L(1, 60, 1, 0, '')) === null && procFaultsOf(L(1, 60, 1, 0, '')) === null && procCoverOf(lp) === null;
    if (!(ok1 && ok2 && ok3)) console.log(rep, cls, s, c3, hp);
    return ok1 && ok2 && ok3;
  } finally { try { fs.rmSync(dir, { recursive: true, force: true }); } catch { } }
}

