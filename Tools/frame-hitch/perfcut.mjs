// perfcut.mjs — 모드성능 설계 (2026-11-23 design.md 6절) S0: the numbers each stage is compared on, read from one Player.log,
// so a run before a stage and a run after it give the same table (S0 baseline, then S1, S2 ...).
//   - per 5-minute bucket: PREP finished count, work avg / p95, tiles avg / p95, max step slice, unsliced (whole single
//     searches inside a step), syncMs (S0+: their ms), the budget in force (S0+: PREP budget=)
//   - foreground frame windows (PERF p50 < 12 ms): fps, missed vsyncs per second (frames the period would have shown minus
//     frames shown, per second), and with S0+ logs the BUDGET line's own count (missed=) and the preparation's use per frame
//   - HITCH lines (>= 50 ms) in the foreground (unity dt < 30 ms), by owner: the mod section with the most ms when the mod made
//     at least half the frame (prep, tunnel.plan, plan.unsliced, planner.*, ...), else "GC+outside" / "outside"
//   - S0+ lines: PREP-MISS sites (whole searches inside a build), PLAN-SYNC sites (whole searches outside), COMBAT-REACT frames
//   - S3+ (2026-11-24): COMBAT-REACT's home= (the retreat way from the home distance map: ready / wait / unreach / exact) and
//     homeMs=, COMBAT-HOME (frames from a leg planned while the map was not ready to the exact retreat leg), PATH 30 s lines (the
//     path worker's lanes, the borrowed prep ms, the home asks), HOME-MAP built lines; and from every log the fight's long
//     frames: the HITCH lines' combat.step / combat.ground sections and their tunnel.plan notes at combat call sites
//
//   - 모드성능2 R0 (2026-11-24, design-2.md 3-① P7 · 3-② G0): the BUDGET line's step size bands (steps=≤1/1-2.5/2.5-5/5-15/>15,
//     stepP50/P95/Max, the phases of the bands above 2.5 ms), the GCSTAT lines (collections, the frames they were in, the gaps,
//     allocation per second and its source, the used heap) and the SECTIONS lines (the mod's Σ by section, the bytes by section);
//     the foreground window classes follow the BUDGET period (60 / 120 / 144 Hz alike, review 1 L6), and a HITCH the mod made at
//     least half of with a collection in it is owned "GC(안: <section>)" (the section's allocation called the collection)
//
//   node Tools/frame-hitch/perfcut.mjs <Player.log> [--from <t>] [--to <t>] [--json out.json]
//   node Tools/frame-hitch/perfcut.mjs selftest
// Logs older than S0 have no BUDGET / PREP-MISS / PLAN-SYNC / COMBAT-REACT lines: those parts say "none in this log".
import fs from 'fs';

const pct = (a, q) => { if (!a.length) return NaN; const s = [...a].sort((x, y) => x - y); return s[Math.min(s.length - 1, Math.max(0, Math.ceil(q * s.length) - 1))]; };
const avg = a => a.length ? a.reduce((x, y) => x + y, 0) / a.length : NaN;
const f1 = v => Number.isFinite(v) ? v.toFixed(1) : '-';
const f2 = v => Number.isFinite(v) ? v.toFixed(2) : '-';
// the owners of a HITCH the mod made (at least half the frame): the analysis' classification (2026-11-23-플레이성능-분석 cls.js),
// the largest of these sections (inclusive: plan.unsliced is inside prep and is counted apart)
const OWNERS = ['prep', 'path', 'tunnel.plan', 'planner.answer', 'planner.report', 'goals.check', 'goals.end', 'threat', 'memory.force', 'travel.load', 'observe', 'exp', 'share',
  'scenes.pump', 'records.pump', 'basearea.frame', 'replies.flush'];   // the mod's per-frame work outside the members' ticks (top sections of Update)

function addSites(map, text) {
  // "sites=A.cs:1 x2 13.0ms max 9.0, B.cs:2 x1 4.0ms max 4.0[, +3 more]"
  for (const m of text.matchAll(/([^\s,]+:\d+|other|\?:\d+) x(\d+) ([\d.]+)ms max ([\d.]+)/g)) {
    const s = map.get(m[1]) || { n: 0, ms: 0, max: 0 };
    s.n += +m[2]; s.ms += +m[3]; s.max = Math.max(s.max, +m[4]); map.set(m[1], s);
  }
}

export function analyse(text, from = -Infinity, to = Infinity) {
  const r = { gcstat: [], gcStart: '', sections: [], prep: [], perf: [], budget: [], hitch: [], miss: new Map(), missBuilds: 0, sync: new Map(), syncWindows: 0, react: [], homeUp: [], path: [], built: [], trips: [], segs: 0 };
  for (const raw of text.split(/\r?\n/).map(x => x.replace(/\r$/, ''))) {   // 모드성능2 R0: a last line with no newline keeps no CR
    const tm = raw.match(/\bt=(\d+(?:\.\d+)?) /); if (!tm) continue;
    const t = +tm[1]; if (t < from || t > to) continue;
    let m;
    if ((m = raw.match(/PREP finished: .*?work=([\d.]+)ms maxSlice=([\d.]+)ms .*?tiles=(\d+) budgetWaits=(\d+) slowSteps=(\d+) .*?unsliced=(\d+)(?: budget=([\d.]+)ms)?(?: .*?syncMs=([\d.]+))?(?: ahead=(\d+)\/(\d+))?(?: aheadMs=[\d.]+ aheadFail=(\d+))?/))) {
      r.prep.push({ t, work: +m[1], slice: +m[2], tiles: +m[3], waits: +m[4], slow: +m[5], unsliced: +m[6], budget: m[7] != null ? +m[7] : NaN, syncMs: m[8] != null ? +m[8] : NaN, aheadHits: m[9] != null ? +m[9] : NaN, aheadRuns: m[10] != null ? +m[10] : NaN, aheadFail: m[11] != null ? +m[11] : NaN, window: +((raw.match(/ window=(\d+) /) || [0, NaN])[1]), far: +((raw.match(/ far=(\d+) /) || [0, NaN])[1]), frames: +((raw.match(/ frames=(\d+) /) || [0, NaN])[1]), combat: / combat$/.test(raw) });
    } else if ((m = raw.match(/PERF (\d+)s: AIs in world (\d+); frames (\d+) \(([\d.]+) fps\); frame ms avg ([\d.]+) p50 ([\d.]+) p95 ([\d.]+) p99 ([\d.]+) max ([\d.]+);/))) {
      r.perf.push({ t, secs: +m[1], ais: +m[2], frames: +m[3], fps: +m[4], p50: +m[6], p95: +m[7], p99: +m[8], max: +m[9] });
    } else if ((m = raw.match(/BUDGET (\d+)s: period=([\d.]+)ms prep=([\d.]+)ms path=([\d.]+)ms frames=(\d+) missed=(\d+) late=(\d+) prepFrames=(\d+) prepP50=([\d.]+)ms prepP95=([\d.]+)ms prepMax=([\d.]+)ms over=(\d+) over1=(\d+) waits=(\d+) combatFirst=(\d+) starved=(\d+)/))) {
      const b = { t, secs: +m[1], period: +m[2], prep: +m[3], path: +m[4], frames: +m[5], missed: +m[6], late: +m[7], prepFrames: +m[8], p50: +m[9], p95: +m[10], max: +m[11], over: +m[12], over1: +m[13], waits: +m[14], combatFirst: +m[15], starved: +m[16] };
      // 모드성능2 R0: the frame pacing (frame p50/p95/p99, the rise over the frame before, frames over fixed caps)
      const pc = raw.match(/ frameP50=([\d.]+)ms frameP95=([\d.]+)ms frameP99=([\d.]+)ms jumpP99=([\d.]+)ms jump8=(\d+) jump16=(\d+) over16\.7=(\d+) over22\.2=(\d+) over33\.3=(\d+)/);
      if (pc) b.pace = { p50: +pc[1], p95: +pc[2], p99: +pc[3], jumpP99: +pc[4], jump8: +pc[5], jump16: +pc[6], over167: +pc[7], over222: +pc[8], over333: +pc[9] };
      // 모드성능2 R0 P7: the step size bands and the phases of the big ones
      const st = raw.match(/ steps=(\d+)\/(\d+)\/(\d+)\/(\d+)\/(\d+) stepP50=([\d.]+)ms stepP95=([\d.]+)ms stepMax=([\d.]+)ms/);
      if (st) {
        b.steps = st.slice(1, 6).map(Number); b.stepP50 = +st[6]; b.stepP95 = +st[7]; b.stepMax = +st[8]; b.bandPhases = {};
        for (const x of raw.matchAll(/ step(2\.5-5|5-15|>15)=\[(.*?)\]/g))
          b.bandPhases[x[1]] = [...x[2].matchAll(/([^\s,\[]+) x(\d+) ([\d.]+)ms/g)].map(y => ({ phase: y[1], n: +y[2], ms: +y[3] }));
      }
      r.budget.push(b);
    } else if ((m = raw.match(/GCSTAT start: (.*)$/))) {
      r.gcStart = m[1];
    } else if ((m = raw.match(/GCSTAT (\d+)s: n=(\d+) frames=(\d+) gcFrameMs=([\d.]+)\/([\d.]+) gapS=([\d.]+)\/([\d.]+) allocMB\/s=([\d.]+|-)\((\w+)\) usedMB=(\d+|\?)/))) {
      r.gcstat.push({ t, secs: +m[1], n: +m[2], frames: +m[3], frameP50: +m[4], frameMax: +m[5], gapP50: +m[6], gapMin: +m[7], allocMBs: m[8] === '-' ? NaN : +m[8], src: m[9], usedMB: m[10] === '?' ? NaN : +m[10] });
    } else if ((m = raw.match(/SECTIONS (\d+)s: mod=([\d.]+)ms \| ms: (.*?) \| alloc: (.*)$/))) {
      const ms = {}, mb = {};
      for (const x of m[3].matchAll(/([\w.:>-]+) ([\d.]+)\(n (\d+), frame max ([\d.]+)\)/g)) ms[x[1]] = { ms: +x[2], n: +x[3], max: +x[4] };
      for (const x of m[4].matchAll(/([\w.:>-]+) ([\d.]+)MB/g)) mb[x[1]] = +x[2];
      r.sections.push({ t, secs: +m[1], mod: +m[2], ms, mb, src: (m[4].match(/\((\w+)\)$/) || [0, m[4].trim() === 'off' ? 'off' : ''])[1] });
    } else if ((m = raw.match(/HITCH frame ([\d.]+)ms: mod ([\d.]+)ms, outside the mod ([\d.]+)ms; GC gen0\+(\d+) gen1\+(\d+) gen2\+(\d+);.*? \| sections: (.*?) \| AIs: .*?(?: \| unity dt ([\d.]+)ms)?$/))) {
      const s = {}; if (m[7] !== '-') for (const x of m[7].matchAll(/([\w.:]+) ([\d.]+)/g)) s[x[1]] = +x[2];
      const frame = +m[1], mod = +m[2], gc = +m[4] + +m[5] + +m[6];
      let owner;
      if (mod >= frame * 0.5) { let bv = 0; owner = 'other-mod'; for (const k of OWNERS) if ((s[k] || 0) > bv) { bv = s[k]; owner = k; } if (gc > 0) owner = `GC(안: ${owner})`; }   // 모드성능2 R0: a collection in it apart
      else owner = gc > 0 ? 'GC+outside' : 'outside';
      // 모드성능 S3: a fight's long frame — the combat sections and the whole searches noted at combat call sites
      const notes = (raw.match(/ \| notes: (.*?) \| unity dt /) || [0, ''])[1];
      const combatPlans = [...notes.matchAll(/tunnel\.plan ([\d.]+)ms at ((?:AICombat|AIBrain\.CombatScript)[\w.]*\.cs:\d+)/g)].map(x => ({ ms: +x[1], site: x[2] }));
      r.hitch.push({ t, frame, mod, gc, owner, unsliced: s['plan.unsliced'] || 0, unityDt: m[8] != null ? +m[8] : NaN, step: s['combat.step'] || 0, ground: s['combat.ground'] || 0, path: s['path'] || 0, plan: s['tunnel.plan'] || 0, combatPlans });
    } else if ((m = raw.match(/PREP-MISS rev=\d+ n=(\d+) ms=([\d.]+) max=([\d.]+) sites=(.*)$/))) {
      r.missBuilds++; addSites(r.miss, m[4]);
    } else if ((m = raw.match(/PLAN-SYNC (\d+)s: n=(\d+) ms=([\d.]+) max=([\d.]+) sites=(.*)$/))) {
      r.syncWindows++; addSites(r.sync, m[5]);
    } else if ((m = raw.match(/COMBAT-REACT fight=#\d+ frames=(-?\d+) planned=(\d) planMs=([\d.]+) retreatMs=([\d.]+)(?: homeMs=([\d.]+) home=(\w+))?/))) {
      r.react.push({ t, frames: +m[1], planned: +m[2], planMs: +m[3], retreatMs: +m[4], homeMs: m[5] != null ? +m[5] : NaN, home: m[6] || '' });
    } else if ((m = raw.match(/COMBAT-HOME fight=#\d+ frames=(-?\d+) taken=(\d)/))) {
      r.homeUp.push({ t, frames: +m[1], taken: +m[2] });
    } else if ((m = raw.match(/PATH (\d+)s: combat frames=(\d+) ms=([\d.]+) max=([\d.]+) waits=(\d+) \| walk frames=(\d+) ms=([\d.]+) max=([\d.]+) waits=(\d+) \| bg frames=(\d+) ms=([\d.]+) max=([\d.]+) waits=(\d+) \| borrow frames=(\d+) ms=([\d.]+) max=([\d.]+) over=(\d+)(?: \| home asks ready=(\d+) wait=(\d+) unreach=(\d+) stale=(\d+) exact=(\d+) askMs=([\d.]+) askMax=([\d.]+) builds=(\d+) moved=(\d+) refresh=(\d+) repairs=(\d+)(?: shared=\d+)? fails=(\d+) maps=(\d+) tiles=(\d+) kb=(\d+))?/))) {
      const v = m.slice(1).map(x => x == null ? NaN : +x);
      // 모드성능 S5: the body's plans on the worker (the walk lane), 검수 2 M1: the home maps' KB per member
      const body = raw.match(/body jobs=(\d+) spot=(\d+) waitF=(\d+)\/(\d+) ms=([\d.]+) max=([\d.]+) fails=(\d+) cancelled=(\d+)/) || raw.match(/body jobs=(\d+) spot=(\d+) waitF=-()() ms=([\d.]+) max=([\d.]+) fails=(\d+) cancelled=(\d+)/);
      const perMember = +((raw.match(/ perMemberKb=(\d+)/) || [0, NaN])[1]);
      r.path.push({ t, secs: v[0], combat: { frames: v[1], ms: v[2], max: v[3], waits: v[4] }, walk: { frames: v[5], ms: v[6], max: v[7], waits: v[8] }, perMember,
        body: body ? { jobs: +body[1], spot: +body[2], waitP50: body[3] === '' ? NaN : +body[3], waitMax: body[4] === '' ? NaN : +body[4], ms: +body[5], max: +body[6], fails: +body[7], oneMax: +((raw.match(/ oneMax=([\d.]+)/) || [0, NaN])[1]) } : null, bg: { frames: v[9], ms: v[10], max: v[11], waits: v[12] }, borrow: { frames: v[13], ms: v[14], max: v[15] }, over: v[16],
        ready: v[17], wait: v[18], unreach: v[19], stale: v[20], exact: v[21], askMs: v[22], askMax: v[23], builds: v[24], moved: v[25], refresh: v[26], repairs: v[27], fails: v[28], maps: v[29], tiles: v[30], kb: v[31] });
    } else if ((m = raw.match(/HOME-MAP built (?:src|far)=\(-?\d+,-?\d+\)(?: near=\S+)? why=([\w ]+?) tiles=(\d+)(?: nearTiles=\d+)? blocks=(\d+) kb=(\d+)(?: farKb=\d+ nearKb=\d+)? pops=(\d+) reads=(\d+)(?: repairWork=\d+)? ms=([\d.]+) frames=(\d+) after=([\d.]+)s(?: swaps=\d+)? lane=(\w+)/))) {
      r.built.push({ t, why: m[1], tiles: +m[2], kb: +m[4], pops: +m[5], ms: +m[7], frames: +m[8], after: +m[9], lane: m[10] });
    } else if ((m = raw.match(/TUNNEL-TRIP trip=\S+ target=\(-?\d+,-?\d+\) segs=(\d+) walked=(\d+) straight=(-?\d+) walked\/straight=(\S+) best=(-?\d+) backtracked=(\d+) drift=(\d+) taboo=(\d+) result=(\w+)/))) {
      r.trips.push({ t, segs: +m[1], walked: +m[2], straight: +m[3], ratio: m[4] === '-' ? NaN : +m[4], best: +m[5], back: +m[6], drift: +m[7], result: m[9] });
    } else if (/TUNNEL-SEG trip=/.test(raw)) r.segs++;
  }
  return r;
}

export function report(r, name = '') {
  const out = []; const p = s => out.push(s);
  p(`# perfcut ${name}`);
  // ---- PREP by 5 minutes
  p('');
  p('## PREP finished (5분 구간)');
  p('| t | n | work avg | work p95 | tiles avg | tiles p95 | maxSlice max | unsliced | syncMs | budget 중앙 | ahead 받음/잼 | ahead 실패 |');
  p('|---|---|---|---|---|---|---|---|---|---|---|---|');
  const buckets = new Map();
  for (const x of r.prep) { const b = Math.floor(x.t / 300) * 300; (buckets.get(b) || buckets.set(b, []).get(b)).push(x); }
  for (const [b, xs] of [...buckets].sort((a, c) => a[0] - c[0])) {
    const sm = xs.map(x => x.syncMs).filter(Number.isFinite), bg = xs.map(x => x.budget).filter(Number.isFinite), ah = xs.filter(x => Number.isFinite(x.aheadRuns)), af = xs.map(x => x.aheadFail).filter(Number.isFinite);
    p(`| ${b} | ${xs.length} | ${f1(avg(xs.map(x => x.work)))} | ${f1(pct(xs.map(x => x.work), 0.95))} | ${f1(avg(xs.map(x => x.tiles)))} | ${f1(pct(xs.map(x => x.tiles), 0.95))} | ${f1(Math.max(...xs.map(x => x.slice)))} | ${xs.reduce((s, x) => s + x.unsliced, 0)} | ${sm.length ? f1(sm.reduce((s, x) => s + x, 0)) : '-'} | ${bg.length ? f2(pct(bg, 0.5)) : '-'} | ${ah.length ? `${ah.reduce((s, x) => s + x.aheadHits, 0)}/${ah.reduce((s, x) => s + x.aheadRuns, 0)}` : '-'} | ${af.length ? af.reduce((s, x) => s + x, 0) : '-'} |`);
  }
  // ---- 검수 1 M4: frames to complete, combat preparations apart (the decision model's fight decisions: before / after compare)
  p('');
  p('## PREP 끝난 프레임 수 (전투 / 비전투)');
  // 재검수 1b N3: frames= counts only the frames that ran a slice (budgetWaits= the frames it was denied): a preparation's whole
  // time to complete is about frames + budgetWaits
  p('| 종류 | n | frames 중앙 | frames p90 | frames 최대 | work 중앙 ms | budgetWaits 중앙 | 끝까지(frames+waits) 중앙 | 끝까지 p90 | 끝까지 최대 |');
  p('|---|---|---|---|---|---|---|---|---|---|');
  for (const [name, xs] of [['전투', r.prep.filter(x => x.combat)], ['비전투', r.prep.filter(x => !x.combat)]]) {
    const fr = xs.map(x => x.frames).filter(Number.isFinite);
    const all = xs.filter(x => Number.isFinite(x.frames)).map(x => x.frames + x.waits);
    p(`| ${name} | ${xs.length} | ${f1(pct(fr, 0.5))} | ${f1(pct(fr, 0.9))} | ${fr.length ? Math.max(...fr) : '-'} | ${f1(pct(xs.map(x => x.work), 0.5))} | ${f1(pct(xs.map(x => x.waits), 0.5))} | ${f1(pct(all, 0.5))} | ${f1(pct(all, 0.9))} | ${all.length ? Math.max(...all) : '-'} |`);
  }
  // ---- foreground frames
  p('');
  // the analysis' window classes: FG fps >= 95 and p50 < 8.43, BG p50 >= 33, else MIX
  p('## 전경 프레임 (PERF 창: FG = fps ≥ 0.79/주기·p50 < 1.012 주기 (BUDGET period, 없으면 120 Hz: 95·8.43), BG = p50 ≥ 33, 나머지 MIX)');
  // 모드성능2 R0 (review 1 L6): the window's BUDGET period (logged right after its PERF line) sets the thresholds — fps ≥ 0.79 of
  // the period's rate and p50 under 1.012 periods (120 Hz: 95 fps and 8.43 ms as before); a log without BUDGET keeps 120 Hz
  const periodAt = t => { const b = r.budget.find(y => Math.abs(y.t - t) <= 1.5); return b && b.period > 0 ? b.period : 1000 / 120; };
  const cls = x => { const P = periodAt(x.t); return x.p50 >= 33 ? 'BG' : x.fps >= 0.79 * 1000 / P && x.p50 < P * 1.012 ? 'FG' : 'MIX'; };
  r.perf.forEach((x, i) => { x.cls = cls(x); x.t0 = i ? r.perf[i - 1].t : x.t - x.secs; });
  const fg = r.perf.filter(x => x.cls === 'FG' && x.ais > 0);
  const period = x => x.p50;   // the window's own p50 is its frame period
  const missedPerSec = x => Math.max(0, x.secs * 1000 / period(x) - x.frames) / x.secs;
  p(`- 창 ${fg.length}개 / 전체 ${r.perf.length}개 (BG ${r.perf.filter(x => x.cls === 'BG').length}, MIX ${r.perf.filter(x => x.cls === 'MIX').length})`);
  if (fg.length) p(`- fps 평균 ${f1(avg(fg.map(x => x.fps)))} (최저 ${f1(Math.min(...fg.map(x => x.fps)))}), 놓친 주기/초 평균 ${f1(avg(fg.map(missedPerSec)))} (최대 ${f1(Math.max(...fg.map(missedPerSec)))}), p95 중앙 ${f2(pct(fg.map(x => x.p95), 0.5))} ms`);
  // ---- BUDGET (S0+)
  p('');
  p('## BUDGET (S0+)');
  if (!r.budget.length) p('- none in this log');
  else {
    const fb = r.budget.filter(x => x.period < 30);   // 모드성능2 R0: every foreground rate (60 Hz too), not the background 30 fps
    const all = fb.length ? fb : r.budget;
    p(`- 창 ${r.budget.length}개 (전경 ${fb.length}); period 중앙 ${f2(pct(all.map(x => x.period), 0.5))} ms, prep budget ${f2(pct(all.map(x => x.prep), 0.5))} ms, path budget ${f2(pct(all.map(x => x.path), 0.5))} ms`);
    p(`- 놓친 주기/초 ${f1(avg(all.map(x => x.missed / x.secs)))} (늦은 프레임/초 ${f1(avg(all.map(x => x.late / x.secs)))}); prep 쓴 프레임의 ms p95 중앙 ${f2(pct(all.map(x => x.p95), 0.5))}, 최대 ${f2(Math.max(...all.map(x => x.max)))}; 예산 넘은 프레임 ${all.reduce((s, x) => s + x.over, 0)} (1 ms 넘게 ${all.reduce((s, x) => s + x.over1, 0)}); 기다림 ${all.reduce((s, x) => s + x.waits, 0)}, 전투 먼저 ${all.reduce((s, x) => s + x.combatFirst, 0)}, 굶김 ${all.reduce((s, x) => s + x.starved, 0)}`);
  }
  // ---- 모드성능2 R0: the step size bands (BUDGET tail), GCSTAT, SECTIONS
  p('');
  p('## 프레임 고름 (R0+: BUDGET frameP*/jump*/over*; 30초당, 고정 ms 상한이라 주사율과 무관)');
  {
    const bp = r.budget.filter(x => x.pace && x.period < 30);
    if (!bp.length) p('- none in this log');
    else {
      const per30 = f => f1(avg(bp.map(x => f(x.pace) * 30 / x.secs)));
      p(`- 창 ${bp.length}개; 프레임 p50 중앙 ${f2(pct(bp.map(x => x.pace.p50), 0.5))} ms, p95 중앙 ${f2(pct(bp.map(x => x.pace.p95), 0.5))}, p99 중앙 ${f2(pct(bp.map(x => x.pace.p99), 0.5))} (최악 ${f2(Math.max(...bp.map(x => x.pace.p99)))}); 튐 p99 중앙 ${f2(pct(bp.map(x => x.pace.jumpP99), 0.5))} ms; 30초당 튐 >8 ms ${per30(x => x.jump8)}, >16 ms ${per30(x => x.jump16)}; 상한 넘음 16.7 ms ${per30(x => x.over167)}, 22.2 ms ${per30(x => x.over222)}, 33.3 ms ${per30(x => x.over333)}`);
    }
  }
  p('');
  p('## 준비 단계 크기 띠 (R0+: BUDGET steps=)');
  {
    const bs = r.budget.filter(x => x.steps && x.period < 30);
    if (!bs.length) p('- none in this log');
    else {
      const tot = [0, 1, 2, 3, 4].map(i => bs.reduce((a, x) => a + x.steps[i], 0)), all = tot.reduce((a, x) => a + x, 0);
      p(`- 창 ${bs.length}개, 단계 ${all}개: ≤1 ${tot[0]}, 1-2.5 ${tot[1]}, 2.5-5 ${tot[2]}, 5-15 ${tot[3]}, >15 ${tot[4]} (30초당 >2.5 ms ${f1((tot[2] + tot[3] + tot[4]) / bs.length)}); stepP95 중앙 ${f2(pct(bs.map(x => x.stepP95), 0.5))} ms, stepMax 최대 ${f1(Math.max(...bs.map(x => x.stepMax)))} ms; over1/30초 평균 ${f1(avg(bs.map(x => x.over1 * 30 / x.secs)))}`);
      for (const band of ['>15', '5-15', '2.5-5']) {
        const ph = new Map(); for (const x of bs) for (const q of (x.bandPhases[band] || [])) { const v = ph.get(q.phase) || { n: 0, ms: 0 }; v.n += q.n; v.ms += q.ms; ph.set(q.phase, v); }
        p(`- ${band} ms 위상: ${[...ph].sort((a, b) => b[1].n - a[1].n).slice(0, 8).map(([k, v]) => `${k} x${v.n} ${f1(v.ms)}ms`).join(', ') || '-'}`);
      }
    }
  }
  p('');
  p('## GCSTAT (R0+)');
  if (!r.gcstat.length) p('- none in this log');
  else {
    const g = r.gcstat, sec = g.reduce((a, x) => a + x.secs, 0), al = g.map(x => x.allocMBs).filter(Number.isFinite), n = g.reduce((a, x) => a + x.n, 0);
    p(`- ${r.gcStart || '(start line none)'}`);
    p(`- 창 ${g.length}개: 수집 ${n} (30초당 ${f2(n * 30 / sec)}); 수집 든 프레임 중앙 ${f1(pct(g.filter(x => x.frames).map(x => x.frameP50), 0.5))} ms 최대 ${f1(Math.max(0, ...g.map(x => x.frameMax)))} ms; 간격 중앙 ${f1(pct(g.filter(x => x.gapP50 > 0).map(x => x.gapP50), 0.5))} s; 할당 ${al.length ? f2(avg(al)) : '-'} MB/s (${[...new Set(g.map(x => x.src))].join('/')}); used 최대 ${Math.max(0, ...g.map(x => x.usedMB).filter(Number.isFinite))} MB`);
  }
  p('');
  p('## SECTIONS (R0+: 30초 구역 합, 할당)');
  if (!r.sections.length) p('- none in this log');
  else {
    const sec = r.sections.reduce((a, x) => a + x.secs, 0), ms = new Map(), mb = new Map();
    for (const x of r.sections) { for (const [k, v] of Object.entries(x.ms)) { const o = ms.get(k) || { ms: 0, max: 0 }; o.ms += v.ms; o.max = Math.max(o.max, v.max); ms.set(k, o); } for (const [k, v] of Object.entries(x.mb)) mb.set(k, (mb.get(k) || 0) + v); }
    p(`- 창 ${r.sections.length}개; 모드(top 구역) 평균 ${f2(r.sections.reduce((a, x) => a + x.mod, 0) / sec)} ms/s; 할당 출처 ${[...new Set(r.sections.map(x => x.src))].join('/')}`);
    p(`- ms/s: ${[...ms].sort((a, b) => b[1].ms - a[1].ms).slice(0, 12).map(([k, v]) => `${k} ${f2(v.ms / sec)} (프레임 최대 ${f1(v.max)})`).join(', ')}`);
    p(`- MB/s: ${[...mb].sort((a, b) => b[1] - a[1]).slice(0, 10).map(([k, v]) => `${k} ${f2(v / sec)}`).join(', ') || '-'}`);
  }
  // ---- HITCH owners (foreground)
  p('');
  p('## ≥50ms HITCH 주인 (전경: FG 창, 또는 MIX 창에서 unity dt가 33.3 ms가 아닌 것)');
  const win = t => r.perf.find(x => t > x.t0 && t <= x.t);
  const fh = r.hitch.filter(h => { const w = win(h.t); return !!w && (w.cls === 'FG' || (w.cls === 'MIX' && !(Math.abs(h.unityDt - 33.3) < 1.5))); });
  const own = new Map(); for (const h of fh) own.set(h.owner, (own.get(h.owner) || 0) + 1);
  p(`- 전경 ${fh.length}줄 / 전체 ${r.hitch.length}줄; 모드가 절반 이상 ${fh.filter(h => h.mod >= h.frame * 0.5).length}; GC 낀 것 ${fh.filter(h => h.gc > 0).length}`);
  p(`- 주인: ${[...own].sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ') || '-'}`);
  p(`- plan.unsliced ≥ 10 ms가 든 줄 ${fh.filter(h => h.unsliced >= 10).length}; 프레임 중앙 ${f1(pct(fh.map(h => h.frame), 0.5))} ms, 최대 ${f1(Math.max(0, ...fh.map(h => h.frame)))} ms`);
  // ---- sites
  const siteLines = (map) => [...map].sort((a, b) => b[1].ms - a[1].ms).slice(0, 12).map(([k, s]) => `  - ${k}: ${s.n}회 ${f1(s.ms)} ms (최대 ${f1(s.max)})`);
  p('');
  p('## PREP-MISS (S0+: 준비 안 통째 탐색 자리)');
  if (!r.missBuilds) p('- none in this log'); else { p(`- 판 ${r.missBuilds}개`); out.push(...siteLines(r.miss)); }
  p('');
  p('## PLAN-SYNC (S0+: 준비 밖 동기 AITunnel.Plan 자리)');
  if (!r.syncWindows) p('- none in this log'); else { p(`- 창 ${r.syncWindows}개`); out.push(...siteLines(r.sync)); }
  p('');
  p('## COMBAT-REACT (S0+: 이탈 판단 → 첫 달아나기 입력)');
  if (!r.react.length) p('- none in this log');
  else {
    p(`- ${r.react.length}번; frames 0: ${r.react.filter(x => x.frames === 0).length}, 최대 ${Math.max(...r.react.map(x => x.frames))}; planMs 중앙 ${f1(pct(r.react.map(x => x.planMs), 0.5))} 최대 ${f1(Math.max(...r.react.map(x => x.planMs)))}; retreatMs 중앙 ${f1(pct(r.react.map(x => x.retreatMs), 0.5))} 최대 ${f1(Math.max(...r.react.map(x => x.retreatMs)))}`);
    const hk = new Map(); for (const x of r.react) if (x.home) hk.set(x.home, (hk.get(x.home) || 0) + 1);
    const hm = r.react.map(x => x.homeMs).filter(Number.isFinite);
    p(hk.size ? `- (S3+) 물러날 길 출처: ${[...hk].sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ')}; homeMs 중앙 ${f2(pct(hm, 0.5))} 최대 ${f2(Math.max(...hm))}` : '- (S3+) home= none in this log (before S3 the retreat way was the whole search: retreatMs)');
  }
  p('');
  p('## COMBAT-HOME (S3+: 지도 준비 전 다리 → 정확한 물러날 다리)');
  if (!r.homeUp.length) p('- none in this log');
  else { const tk = r.homeUp.filter(x => x.taken === 1).map(x => x.frames); p(`- ${r.homeUp.length}번 (바꿈 ${tk.length}); frames 중앙 ${f1(pct(tk, 0.5))} p90 ${f1(pct(tk, 0.9))} 최대 ${tk.length ? Math.max(...tk) : '-'}`); }
  p('');
  p('## 전투 긴 프레임 (HITCH의 combat.step / combat.ground, 전투 자리 tunnel.plan)');
  {
    const ch = r.hitch.filter(h => h.step > 0 || h.ground > 0);
    const cp = r.hitch.flatMap(h => h.combatPlans);
    const big = ch.filter(h => h.step > 5), withPlan = big.filter(h => h.plan > 0);
    p(`- combat 구역이 든 HITCH ${ch.length}줄: combat.step 최대 ${f1(Math.max(0, ...ch.map(h => h.step)))} ms (5 ms 넘는 줄 ${big.length}, 그중 tunnel.plan 구역이 든 줄 ${withPlan.length}, 그 tunnel.plan 최대 ${f1(Math.max(0, ...withPlan.map(h => h.plan)))} ms), combat.ground 최대 ${f1(Math.max(0, ...ch.map(h => h.ground)))} ms`);
    const by = new Map(); for (const x of cp) { const v = by.get(x.site) || { n: 0, max: 0 }; v.n++; v.max = Math.max(v.max, x.ms); by.set(x.site, v); }
    p(`- 전투 자리 tunnel.plan ≥ 10 ms 메모 ${cp.length}개${by.size ? ': ' + [...by].sort((a, b) => b[1].n - a[1].n).map(([k, v]) => `${k} x${v.n} 최대 ${f1(v.max)}`).join(', ') : ''}`);
    const pathH = r.hitch.filter(h => h.path > 0);
    p(`- (S3+) path 구역이 든 HITCH ${pathH.length}줄, path 최대 ${f1(Math.max(0, ...pathH.map(h => h.path)))} ms`);
  }
  p('');
  p('## PATH (S3+: 경로 일꾼 차선·집 거리 지도 묻기)');
  if (!r.path.length) p('- none in this log');
  else {
    const sec = r.path.reduce((a, x) => a + x.secs, 0), sum = f => r.path.reduce((a, x) => a + (Number.isFinite(f(x)) ? f(x) : 0), 0), mx = f => Math.max(0, ...r.path.map(f).filter(Number.isFinite));
    p(`- 창 ${r.path.length}개; 전투 차선 ${f2(sum(x => x.combat.ms) / sec)} ms/s (프레임 최대 ${f2(mx(x => x.combat.max))}, 기다림 ${sum(x => x.combat.waits)}), 배경 ${f2(sum(x => x.bg.ms) / sec)} ms/s (최대 ${f2(mx(x => x.bg.max))}, 기다림 ${sum(x => x.bg.waits)}), 빌린 준비 몫 ${f2(sum(x => x.borrow.ms) / sec)} ms/s (${sum(x => x.borrow.frames)}프레임, 최대 ${f2(mx(x => x.borrow.max))}), 넘친 프레임 ${sum(x => x.over)}`);
    p(`- 묻기: ready ${sum(x => x.ready)}, wait ${sum(x => x.wait)} (막힘 ${sum(x => x.stale)}), unreach ${sum(x => x.unreach)}, exact(예전 통째) ${sum(x => x.exact)}; 묻기 ms 합 ${f1(sum(x => x.askMs))} 최대 ${f2(mx(x => x.askMax))}; 만들기 ${sum(x => x.builds)} (옮김 ${sum(x => x.moved)}, 새로 고침 ${sum(x => x.refresh)}), 칸 고침 ${sum(x => x.repairs)}, 실패 ${sum(x => x.fails)}; 지도 최대 ${mx(x => x.maps)}개 ${mx(x => x.tiles)}칸 ${mx(x => x.kb)} KB`);
  }
  p('');
  p('## 판단 창·구간 이동·몸 쪽 일꾼 (S4·S5+)');
  {
    const wp = r.prep.filter(x => x.window > 0);
    if (!wp.length && !r.trips.length && !r.path.some(x => x.body)) p('- none in this log');
    else
    {
      if (wp.length) p(`- PREP window= ${[...new Set(wp.map(x => x.window))].join('/')}: ${wp.length}판, 첫 구간 합 ${wp.reduce((a, x) => a + (x.far || 0), 0)} (판당 최대 ${Math.max(...wp.map(x => x.far || 0))}); tiles p95 ${f1(pct(wp.map(x => x.tiles), 0.95))} 최대 ${Math.max(...wp.map(x => x.tiles))}`);
      const ratios = r.trips.map(x => x.ratio).filter(Number.isFinite);
      if (r.trips.length) p(`- 구간 이동 ${r.trips.length}번 (TUNNEL-SEG ${r.segs}줄): 멈춤 ${r.trips.filter(x => x.result === 'stopped').length}, 도착 ${r.trips.filter(x => x.result === 'done').length}, 실패 ${r.trips.filter(x => x.result === 'failed').length}, 끊김 ${r.trips.filter(x => x.result === 'cut').length}; walked/straight 중앙 ${ratios.length ? f2(pct(ratios, 0.5)) : '-'} p90 ${ratios.length ? f2(pct(ratios, 0.9)) : '-'}; 되돌아섬 합 ${r.trips.reduce((a, x) => a + x.back, 0)}; drift 최대 ${Math.max(0, ...r.trips.map(x => x.drift))}`);
      const bw = r.path.filter(x => x.body);
      if (bw.length)
      {
        const sb = f => bw.reduce((a, x) => a + (Number.isFinite(f(x)) ? f(x) : 0), 0), mb = f => Math.max(0, ...bw.map(f).filter(Number.isFinite));
        p(`- 몸 쪽 일: ${sb(x => x.body.jobs)}개 (그 자리에서 끝 ${sb(x => x.body.spot)}), 기다린 프레임 창 최대 ${mb(x => x.body.waitMax)}, ms 합 ${f1(sb(x => x.body.ms))} 한 일 최대 ${f2(mb(x => x.body.max))} (R0+ 한 프레임 최대 ${f2(mb(x => x.body.oneMax))}), 실패 ${sb(x => x.body.fails)}; 걷기 차선 ${f1(sb(x => x.walk.ms))} ms (프레임 최대 ${f2(mb(x => x.walk.max))}, 기다림 ${sb(x => x.walk.waits)}); 집 지도 멤버당 최대 ${mb(x => x.perMember)} KB`);
      }
    }
  }
  p('');
  p('## HOME-MAP built (S3+)');
  if (!r.built.length) p('- none in this log');
  else p(`- ${r.built.length}번 (전투 차선 ${r.built.filter(x => x.lane === 'combat').length}); tiles 중앙 ${f1(pct(r.built.map(x => x.tiles), 0.5))} 최대 ${Math.max(...r.built.map(x => x.tiles))}; 일 ms 중앙 ${f1(pct(r.built.map(x => x.ms), 0.5))} 최대 ${f1(Math.max(...r.built.map(x => x.ms)))}; 프레임 중앙 ${f1(pct(r.built.map(x => x.frames), 0.5))} 최대 ${Math.max(...r.built.map(x => x.frames))}; KB 최대 ${Math.max(...r.built.map(x => x.kb))}`);
  return out.join('\n');
}

function selftest() {
  let fail = 0;
  const ok = (c, what) => { console.log(`  [${c ? 'OK' : 'FAIL'}] ${what}`); if (!c) fail++; };
  const L = (t, who, s) => `[AIPlayerSpike] t=${t} ${who ? '@' + who + ' ' : ''}${s}\r`;
  const log = [
    L(10, 'Claude', 'PREP finished: rev=1 frames=3 plans=1 cached=0 work=20.0ms maxSlice=3.10ms trees=0 expanded=0 merge=0/0/0/0/0c~0MB tiles=1500 budgetWaits=0 slowSteps=1 prewarm=0/0/0 prewarmWork=0.0ms unsliced=2'),
    L(20, 'Grok', 'PREP finished: rev=2 frames=9 plans=4 cached=1 work=40.0ms maxSlice=1.30ms trees=2 expanded=900 merge=1/1/0/0/10c~0MB tiles=2500 budgetWaits=3 slowSteps=0 prewarm=0/0/0 prewarmWork=0.0ms unsliced=0 budget=1.25ms window=0 far=0 coarseMs=0.0 syncMs=12.5 ahead=3/4 aheadMs=6.0 aheadFail=1 combat'),
    L(310, 'Claude', 'PREP finished: rev=3 frames=3 plans=1 cached=0 work=80.0ms maxSlice=9.00ms trees=0 expanded=0 merge=0/0/0/0/0c~0MB tiles=17000 budgetWaits=0 slowSteps=1 prewarm=0/0/0 prewarmWork=0.0ms unsliced=1 budget=3.00ms window=0 far=0 coarseMs=0.0 syncMs=0.0'),
    L(30, '', 'PERF 30s: AIs in world 4; frames 3300 (110.0 fps); frame ms avg 9.09 p50 8.33 p95 16.67 p99 25.00 max 60.0; server ticks/s 50.0; mono heap 900 MB, used 700 MB, working set 4000 MB; mod per AI [Claude 0.50ms avg/20.0ms max]; hitches >50ms 1 (mod at least half 1, with GC 0); watch prep 0회'),
    L(60, '', 'PERF 30s: AIs in world 4; frames 900 (30.0 fps); frame ms avg 33.33 p50 33.33 p95 33.34 p99 33.34 max 40.0; server ticks/s 50.0; mono heap 900 MB, used 700 MB, working set 4000 MB; mod per AI [Claude 0.50ms avg/20.0ms max]; hitches >50ms 0 (mod at least half 0, with GC 0); watch prep 0회'),
    L(30, '', 'BUDGET 30s: period=8.33ms prep=1.25ms path=0.83ms frames=3300 missed=300 late=250 prepFrames=1000 prepP50=1.10ms prepP95=1.40ms prepMax=9.80ms over=30 over1=5 waits=400 combatFirst=12 starved=1 combatFrames=3'),
    L(25, '', 'HITCH frame 80.0ms: mod 70.0ms, outside the mod 10.0ms; GC gen0+0 gen1+0 gen2+0; log 3 lines 300 chars | sections: ai:Claude 70.0, brain 69.0, prep 65.0, plan.unsliced 60.0 | AIs: Claude: decision none, prep running, planner none | unity dt 8.3ms'),
    L(26, '', 'HITCH frame 60.0ms: mod 5.0ms, outside the mod 55.0ms; GC gen0+1 gen1+1 gen2+1; log 3 lines 300 chars | sections: ai:Claude 5.0 | AIs: - | unity dt 8.3ms'),
    L(45, '', 'HITCH frame 55.0ms: mod 5.0ms, outside the mod 50.0ms; GC gen0+0 gen1+0 gen2+0; log 3 lines 300 chars | sections: ai:Claude 5.0 | AIs: - | unity dt 33.3ms'),
    L(20, 'Grok', 'PREP-MISS rev=2 n=3 ms=12.5 max=8.0 sites=AIBrain.Candidates.cs:286 x2 8.5ms max 8.0, AIBrain.Candidates.Gather.cs:171 x1 4.0ms max 4.0'),
    L(30, '', 'PLAN-SYNC 30s: n=4 ms=50.0 max=30.0 sites=AICombatScriptSkill.Flee.cs:172 x1 30.0ms max 30.0, AITunnel.cs:1440 x3 20.0ms max 9.0'),
    L(40, 'Claude', 'COMBAT-REACT fight=#3 frames=0 planned=1 planMs=21.5 retreatMs=20.0'),
    L(41, 'Claude', 'COMBAT-REACT fight=#4 frames=0 planned=1 planMs=1.5 retreatMs=0.1 homeMs=0.08 home=ready'),
    L(42, 'Gemini', 'COMBAT-REACT fight=#5 frames=0 planned=1 planMs=1.9 retreatMs=0.2 homeMs=0.20 home=wait(집 거리 지도 준비 중(first, 3프레임째))'),
    L(43, 'Gemini', 'COMBAT-HOME fight=#5 frames=4 taken=1 from=Toward to=기지 안쪽 쪽 30칸(마지막 다리) (3,4) way=31 tiles homeMs=0.10 — the exact way home replaces the leg'),
    L(44, '', 'HITCH frame 30.0ms: mod 25.0ms, outside the mod 5.0ms; GC gen0+0 gen1+0 gen2+0; log 3 lines 300 chars | sections: ai:Claude 25.0, combat.step 24.0, tunnel.plan 22.0, combat.ground 1.0 | AIs: Claude: decision none, prep none, planner none | notes: tunnel.plan 22.0ms at AICombatScriptSkill.Flee.cs:172 | unity dt 8.3ms'),
    L(60, '', 'PATH 30s: combat frames=12 ms=20.0 max=2.10 waits=1 | walk frames=0 ms=0.0 max=0.00 waits=0 | bg frames=300 ms=150.0 max=0.90 waits=40 | borrow frames=10 ms=9.0 max=1.25 over=2 | home asks ready=5 wait=2 unreach=0 stale=1 exact=0 askMs=1.2 askMax=0.40 builds=2 moved=1 refresh=0 repairs=30 fails=0 maps=2 tiles=40000 kb=500'),
    L(61, 'Claude', 'HOME-MAP built src=(0,-2) why=first tiles=30000 blocks=60 kb=380 pops=31000 reads=33000 ms=25.0 frames=30 after=0.30s lane=bg'),
  ].join('\n');
  const r = analyse(log);
  ok(r.prep.length === 3 && r.prep[0].unsliced === 2 && Number.isNaN(r.prep[0].budget) && r.prep[1].budget === 1.25 && r.prep[1].syncMs === 12.5 && r.prep[1].aheadHits === 3 && r.prep[1].aheadRuns === 4 && r.prep[1].aheadFail === 1 && Number.isNaN(r.prep[2].aheadFail) && r.prep[1].combat && r.prep[1].frames === 9 && r.prep[0].frames === 3 && r.prep[2].tiles === 17000,
    'PREP finished of an old log (no budget=) and of an S0 log (budget=, syncMs=, combat)');
  ok(r.perf.length === 2 && r.budget.length === 1 && r.budget[0].missed === 300 && r.budget[0].starved === 1, 'PERF windows and the BUDGET line');
  ok(r.hitch.length === 4 && r.hitch[0].owner === 'prep' && r.hitch[0].unsliced === 60 && r.hitch[1].owner === 'GC+outside' && r.hitch[2].unityDt === 33.3,
    'HITCH owners (the analysis classes): the largest owner section (prep holds plan.unsliced, counted apart), GC + outside');
  ok(r.miss.get('AIBrain.Candidates.cs:286').n === 2 && r.sync.get('AITunnel.cs:1440').ms === 20 && r.react[0].planMs === 21.5, 'PREP-MISS / PLAN-SYNC sites and COMBAT-REACT');
  ok(r.react[0].home === '' && r.react[1].home === 'ready' && r.react[2].home === 'wait' && r.react[2].homeMs === 0.2 && r.homeUp[0].frames === 4 && r.homeUp[0].taken === 1
    && r.path.length === 1 && r.path[0].borrow.ms === 9 && r.path[0].ready === 5 && r.path[0].kb === 500 && r.built[0].tiles === 30000 && r.built[0].lane === 'bg'
    && r.hitch[3].step === 24 && r.hitch[3].combatPlans.length === 1 && r.hitch[3].combatPlans[0].site === 'AICombatScriptSkill.Flee.cs:172',
    'S3: COMBAT-REACT home= / homeMs=, COMBAT-HOME, PATH, HOME-MAP built, a HITCH with combat.step and a combat-site tunnel.plan note');
  const text = report(r, 'selftest');
  ok(text.includes('| 전투 | 1 | 9.0 | 9.0 | 9 | 40.0 | 3.0 | 12.0 | 12.0 | 12 |') && text.includes('| 3/4 | 1 |') && text.includes('| 비전투 | 2 | 3.0 |') && text.includes('| 0 | 2 | 30.0 |') && text.includes('| 300 | 1 | 80.0 |') && text.includes('창 1개 / 전체 2개') && text.includes('놓친 주기/초 평균 10.0')
    && text.includes('전경 2줄 / 전체 4줄') && text.includes('주인: prep 1, GC+outside 1') && text.includes('plan.unsliced ≥ 10 ms가 든 줄 1') && text.includes('AIBrain.Candidates.cs:286: 2회 8.5 ms (최대 8.0)'),
    'the report: 5-minute PREP buckets, foreground windows (missed = 3600 - 3300 frames over 30 s = 10/s), foreground HITCH owners, sites');
  ok(text.includes('물러날 길 출처: ready 1, wait 1') && text.includes('- 1번 (바꿈 1); frames 중앙 4.0') && text.includes('combat.step 최대 24.0 ms (5 ms 넘는 줄 1, 그중 tunnel.plan 구역이 든 줄 1, 그 tunnel.plan 최대 22.0 ms)') && text.includes('AICombatScriptSkill.Flee.cs:172 x1 최대 22.0')
    && text.includes('빌린 준비 몫 0.30 ms/s') && text.includes('묻기: ready 5, wait 2 (막힘 1)') && text.includes('지도 최대 2개 40000칸 500 KB') && text.includes('- 1번 (전투 차선 0); tiles 중앙 30000.0'),
    'the S3 report parts: the retreat way sources, the frames to the exact leg, the fight long frames, the PATH lanes and asks, the builds');
  const r2 = analyse([
    L(70, 'Claude', 'PREP finished: rev=4 frames=9 plans=12 cached=0 work=20.0ms maxSlice=1.30ms trees=2 expanded=6400 merge=1/1/0/0/10c~0MB tiles=6500 budgetWaits=3 slowSteps=0 prewarm=0/0/0 prewarmWork=0.0ms unsliced=0 budget=1.25ms window=40 far=3 coarseMs=0.0 syncMs=0.0 ahead=3/4 aheadMs=6.0 aheadFail=0'),
    L(71, 'Claude', 'TUNNEL-SEG trip=dig:200,0 seg=1 at=(0,0) gate=(40,0) leg=40 walls=0 rest=160 h=200 best=200 turned=0 taboo=0 edgeTaboo=0 wait=2'),
    L(80, 'Claude', 'TUNNEL-TRIP trip=dig:200,0 target=(200,0) segs=5 walked=230 straight=200 walked/straight=1.15 best=0 backtracked=1 drift=3 taboo=4 result=done wait=12'),
    L(90, 'Claude', 'TUNNEL-TRIP trip=dig:300,0 target=(300,0) segs=4 walked=150 straight=300 walked/straight=0.50 best=250 backtracked=3 drift=17 taboo=5 result=stopped wait=8'),
    L(90, '', 'PATH 30s: combat frames=0 ms=0.0 max=0.00 waits=0 | walk frames=20 ms=12.0 max=0.83 waits=3 | bg frames=10 ms=5.0 max=0.50 waits=0 | borrow frames=0 ms=0.0 max=0.00 over=0 | home asks ready=0 wait=0 unreach=0 stale=0 exact=0 askMs=0.0 askMax=0.00 builds=1 moved=0 refresh=0 repairs=3 shared=2 fails=0 maps=2 tiles=30000 kb=560 farKb=380 nearKb=180 perMemberKb=560 | body jobs=14 spot=9 waitF=1/6 ms=12.5 max=1.40 fails=0 cancelled=1'),
    L(91, 'Claude', 'HOME-MAP built far=(0,-2) near=(5,3) why=moved tiles=30000 nearTiles=900 blocks=60 kb=560 farKb=380 nearKb=180 pops=31000 reads=33000 repairWork=40 ms=25.0 frames=30 after=0.30s swaps=1 lane=bg'),
  ].join('\n'));
  const text2 = report(r2, 'selftest2');
  ok(r2.trips.length === 2 && r2.segs === 1 && r2.trips[1].result === 'stopped' && r2.path[0].body.jobs === 14 && r2.path[0].walk.ms === 12 && r2.path[0].perMember === 560 && r2.built.length === 1 && r2.built[0].why === 'moved' && r2.prep[0].far === 3 && r2.prep[0].window === 40
    && text2.includes('- PREP window= 40: 1판, 첫 구간 합 3') && text2.includes('- 구간 이동 2번 (TUNNEL-SEG 1줄): 멈춤 1, 도착 1') && text2.includes('- 몸 쪽 일: 14개 (그 자리에서 끝 9)') && text2.includes('집 지도 멤버당 최대 560 KB'),
    'S4·S5 / 검수 2: PREP window= far=, TUNNEL-SEG / TUNNEL-TRIP, the PATH body tail and the walk lane, the new HOME-MAP line');
  const old = report(analyse(log.split('\n').filter(l => !/BUDGET|PREP-MISS|PLAN-SYNC|COMBAT-REACT|COMBAT-HOME|PATH |HOME-MAP/.test(l)).join('\n')));
  ok((old.match(/none in this log/g) || []).length === 12, 'an old log: the four S0 parts, the three S3 parts, the S4·S5 part and the four R0 parts say none');
  // 모드성능2 R0: the BUDGET tail (the lines AIStepBands / AIGcWindow / AISectionWindow write, core-tests PC2 R0*), a 60 Hz log
  const r3 = analyse([
    L(100, '', 'GCSTAT start: incremental=1 sliceNs=3000000 alloc=heap (thread counter moved 0 of 65536, heap read 6 ns) frameAlloc=recorder'),
    L(130, '', 'PERF 30s: AIs in world 3; frames 1680 (56.0 fps); frame ms avg 17.86 p50 16.67 p95 33.30 p99 50.00 max 80.0; server ticks/s 50.0; mono heap 900 MB, used 700 MB, working set 4000 MB; mod per AI [Claude 0.50ms avg/20.0ms max]; hitches >50ms 2 (mod at least half 1, with GC 1); watch prep 0회'),
    L(130, '', 'BUDGET 30s: period=16.67ms prep=2.50ms path=1.67ms frames=1680 missed=120 late=100 prepFrames=500 prepP50=1.10ms prepP95=4.40ms prepMax=40.00ms over=150 over1=90 waits=10 combatFirst=0 starved=0 combatFrames=0 frameP50=16.67ms frameP95=16.70ms frameP99=33.30ms jumpP99=16.60ms jump8=30 jump16=12 over16.7=40 over22.2=20 over33.3=5 steps=900/200/40/12/3 stepP50=0.40ms stepP95=2.80ms stepMax=41.2ms step2.5-5=[cands:walls x20 60.0ms, start:take x20 55.0ms] step5-15=[cands:digore>cands:breakables x10 80.0ms, +2] step>15=[cands:breakables>cands:memores x3 90.0ms]'),
    L(130, '', 'GCSTAT 30s: n=4 frames=4 gcFrameMs=52.1/56.0 gapS=6.2/3.1 allocMB/s=3.80(recorder) usedMB=1135'),
    L(130, '', 'SECTIONS 30s: mod=148.2ms | ms: brain 120.1(n 900, frame max 41.0), prep 90.0(n 500, frame max 40.0), cand.mem.veins 30.0(n 20, frame max 25.0) | alloc: cand.mem.veins 12.40MB, cand.brk.scan 3.00MB (heap)'),
    L(120, '', 'HITCH frame 90.0ms: mod 60.0ms, outside the mod 30.0ms; GC gen0+1 gen1+1 gen2+1; log 3 lines 300 chars | sections: ai:Claude 60.0, brain 59.0, prep 58.0 | AIs: - | unity dt 16.7ms'),
    L(121, '', 'HITCH frame 70.0ms: mod 60.0ms, outside the mod 10.0ms; GC gen0+0 gen1+0 gen2+0; log 3 lines 300 chars | sections: ai:Claude 60.0, brain 59.0, prep 58.0 | AIs: - | unity dt 16.7ms'),
  ].join('\n'));
  const text3 = report(r3, 'selftest3');
  ok(r3.budget[0].steps.join('/') === '900/200/40/12/3' && r3.budget[0].stepP95 === 2.8 && r3.budget[0].bandPhases['5-15'][0].phase === 'cands:digore>cands:breakables' && r3.budget[0].bandPhases['>15'][0].n === 3
    && r3.gcstat[0].n === 4 && r3.gcstat[0].allocMBs === 3.8 && r3.gcstat[0].src === 'recorder' && r3.sections[0].ms['cand.mem.veins'].max === 25 && r3.sections[0].mb['cand.mem.veins'] === 12.4 && r3.sections[0].src === 'heap'
    && r3.hitch[0].owner === 'GC(안: prep)' && r3.hitch[1].owner === 'prep' && r3.budget[0].pace.jump16 === 12 && r3.budget[0].pace.over222 === 20 && r3.budget[0].pace.p99 === 33.3,
    'R0: the BUDGET step bands and their phases, GCSTAT, SECTIONS (ms and MB by section), a HITCH with a collection owned "GC(안: prep)"');
  ok(text3.includes('창 1개 / 전체 1개') && text3.includes('단계 1155개: ≤1 900, 1-2.5 200, 2.5-5 40, 5-15 12, >15 3') && text3.includes('>15 ms 위상: cands:breakables>cands:memores x3 90.0ms')
    && text3.includes('수집 4 (30초당 4.00)') && text3.includes('3.80 MB/s (recorder)') && text3.includes('cand.mem.veins 0.41') && text3.includes('주인: GC(안: prep) 1, prep 1') && text3.includes('30초당 튐 >8 ms 30.0, >16 ms 12.0; 상한 넘음 16.7 ms 40.0, 22.2 ms 20.0, 33.3 ms 5.0'),
    'R0 report: a 60 Hz window is foreground by its BUDGET period (56 fps ≥ 0.79·60, p50 16.67 < 1.012·16.67), the bands, GCSTAT, SECTIONS MB/s, the GC owner');
  // a mod-heavy frame of Update's own work outside the members' ticks is owned by that section, not 'other-mod'
  const r4 = analyse([
    L(200, '', 'HITCH frame 90.0ms: mod 80.0ms, outside the mod 10.0ms; GC gen0+0 gen1+0 gen2+0; log 3 lines 300 chars | sections: basearea.frame 75.0, basearea.read 70.0, ai:Claude 4.0 | AIs: - | unity dt 16.7ms'),
    L(201, '', 'HITCH frame 70.0ms: mod 60.0ms, outside the mod 10.0ms; GC gen0+0 gen1+0 gen2+0; log 3 lines 300 chars | sections: replies.flush 55.0, ai:Claude 4.0 | AIs: - | unity dt 16.7ms'),
  ].join('\n'));
  ok(r4.hitch.length === 2 && r4.hitch[0].owner === 'basearea.frame' && r4.hitch[1].owner === 'replies.flush',
    'HITCH owners: basearea.frame / replies.flush (top sections of Update outside the members\' ticks) own their frames');
  console.log(fail === 0 ? 'PERFCUT SELFTEST OK' : `PERFCUT SELFTEST FAILED ${fail}`);
  return fail;
}

const [cmd, ...rest] = process.argv.slice(2);
if (cmd === 'selftest') process.exit(selftest());
else if (cmd) {
  const opt = k => { const i = rest.indexOf(`--${k}`); return i >= 0 ? rest[i + 1] : undefined; };
  const r = analyse(fs.readFileSync(cmd, 'utf8'), opt('from') != null ? +opt('from') : -Infinity, opt('to') != null ? +opt('to') : Infinity);
  console.log(report(r, cmd));
  if (opt('json')) fs.writeFileSync(opt('json'), JSON.stringify({ ...r, miss: [...r.miss], sync: [...r.sync] }, null, 1));
} else console.log('usage: node Tools/frame-hitch/perfcut.mjs <Player.log> [--from t] [--to t] [--json out] | selftest');
