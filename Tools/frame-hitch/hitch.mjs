// hitch.mjs — after a live run: did the screen stutter because of the mod, and which part; and where the time between a
// decision answer and the next request goes (전투-선택지정비 3-지연.md, 2026-11-09). Reads Player.log lines written by
// AIFrameProf (HITCH, PERF ... hitches) and the decision SEND (timeline[...]) / RESULT (planner=...) lines.
//
//   node Tools/frame-hitch/hitch.mjs <Player.log> [more logs ...] [--md out.md] [--scene <name>]
//        --scene <name>: only the lines between the test scene marks of that name ("TEST-ONLY scene begin|end
//        name=<name>", /ai mark; Tools/scene-filter.mjs). The 30 s PERF windows are not cut at the marks: a window is
//        counted when its line falls inside the scene.
//   node Tools/frame-hitch/hitch.mjs selftest
//   --sysmon <dir>: waitdiag (2026-11-14): join the waiting frames with the live-run system monitor's folder
//        (Tools/frame-hitch/sysmon.ps1) by wall clock. The "wait classes" part (compute / job-wait / other-process /
//        other-wait) is always there; it reads the HITCH line's probe fields (Tools/frame-hitch/waitclass.mjs).
//
// Without the new lines (logs older than combat-latency-20261109) it still reports the PERF frame maxima and the
// RESULT->SEND gaps, and says that the HITCH lines are missing.
import fs from 'fs';
import { sceneLines, sceneNames } from '../scene-filter.mjs';
import { probeOf, pagingOf, procFaultsOf, procCoverOf, oldCpuOf, waitReport, readSysmon, selftestWait } from './waitclass.mjs';

const pct = (a, q) => { if (!a.length) return NaN; const s = [...a].sort((x, y) => x - y); return s[Math.min(s.length - 1, Math.max(0, Math.ceil(q * s.length) - 1))]; };
const f1 = v => Number.isFinite(v) ? v.toFixed(1) : '-';
const f2 = v => Number.isFinite(v) ? v.toFixed(2) : '-';
const PLANNER = /^(planner|exp)/;           // upper LLM work done in the game (the bridge is another process)
const DECISION = /^(prep|cand\.|decision\.|plan\.unsliced|tunnel\.plan|threat|observe|memory)/;
const UPDATE_TOP = /^(scenes\.pump|records\.pump|basearea\.frame|replies\.flush)$/;   // the mod's per-frame work outside the members' ticks (top sections of Update)

export function analyse(text) {
  const lines = text.split(/\r?\n/);
  const r = { hitch: [], perf: [], send: [], result: [], lastResultAt: new Map(), gaps: [], walls: [] };
  for (const l of lines) {
    const tm = l.match(/\bt=(\d+(?:\.\d+)?)/); const t = tm ? +tm[1] : NaN;
    const who = (l.match(/ @(\S+) /) || [])[1] || '';
    let m;
    if (/\bwall=\d{4}-/.test(l)) r.walls.push(l);   // waitdiag: the scene marks' wall clock (waitclass.mjs wallMarks)
    { const pc = l.includes('HITCHPF at=') ? procCoverOf(l) : null; if (pc) { (r.covers || (r.covers = new Map())).set(pc.at, pc); continue; } }   // 재검수 R-M1: joined below by at=
    if ((m = l.match(/HITCH frame ([\d.]+)ms: mod ([\d.]+)ms, outside the mod ([\d.]+)ms; GC gen0\+(\d+) gen1\+(\d+) gen2\+(\d+); log (\d+) lines (\d+) chars(?:; (\d+) more)?.*? \| sections: (.*?) \| AIs: (.*?)(?: \| notes: (.*?))?(?: \| unity dt [\d.]+ms)?$/))) {
      const sections = m[10] === '-' ? [] : m[10].split(', ').map(s => { const x = s.match(/^(\S+) ([\d.]+)/); return x ? { name: x[1], ms: +x[2] } : null; }).filter(Boolean);
      r.hitch.push({ t, frame: +m[1], mod: +m[2], outside: +m[3], gc: +m[4] + +m[5] + +m[6], gc2: +m[6], logLines: +m[7], more: +(m[9] || 0), sections, ais: m[11], notes: m[12] || '', cpu: oldCpuOf(l).cpu, pf: oldCpuOf(l).pf, probe: probeOf(l), paging: pagingOf(l), procFaults: procFaultsOf(l) });
    } else if ((m = l.match(/PERF (\d+)s: .*?frame ms avg ([\d.]+) p50 ([\d.]+) p95 ([\d.]+) p99 ([\d.]+) max ([\d.]+);.*?mod per AI \[(.*?)\](?:; hitches >(\d+)ms (\d+) \(mod at least half (\d+), with GC (\d+)\))?/))) {
      const modMax = Math.max(0, ...[...m[7].matchAll(/\/([\d.]+)ms max/g)].map(x => +x[1]));
      r.perf.push({ t, max: +m[6], p99: +m[5], modMax, hitches: m[9] != null ? +m[9] : null, modHeavy: m[10] != null ? +m[10] : null, gc: m[11] != null ? +m[11] : null });
    } else if ((m = l.match(/DECISION #(\d+) SEND .*?trigger='([^']*)'.*?prep=([\d.]+)ms/))) {
      const tl = l.match(/timeline\[answer->prep (\S+?)(?:ms)?, prep wall (\d+)ms, answer->send (\S+?)(?:ms)?, frames (\d+), budget waits (\d+), work ([\d.]+)ms, max step slice ([\d.]+)ms, slow steps (\d+), phases (.*?), planner (\S+)\]/);
      const combat = /^(전투|자기 방어|긴급)/.test(m[2]);
      const s = { t, who, id: +m[1], combat, prep: +m[3] };
      if (tl) Object.assign(s, { gap: tl[1] === '-' ? NaN : +tl[1], wall: +tl[2], toSend: tl[3] === '-' ? NaN : +tl[3], frames: +tl[4], waits: +tl[5], work: +tl[6], maxSlice: +tl[7], slow: +tl[8], phases: tl[9], planner: tl[10] });
      const last = r.lastResultAt.get(who);
      if (last != null && t - last < 3) r.gaps.push({ combat, gap: t - last });
      r.send.push(s);
    } else if ((m = l.match(/DECISION #(\d+) RESULT .*?latency=([\d.]+)s tokens=(\d+)(?:.*?planner=(\S+))?/))) {
      r.result.push({ t, who, id: +m[1], latency: +m[2], tokens: +m[3], planner: m[4] || null });
      r.lastResultAt.set(who, t);
    }
  }
  if (r.covers) for (const x of r.hitch) if (x.probe && x.probe.at && r.covers.has(x.probe.at)) x.procCover = r.covers.get(x.probe.at);   // 재검수 R-M1
  return r;
}

export function report(r, name = '', sm = null) {
  const out = [];
  const p = s => out.push(s);
  p(`# frame hitches and decision timing${name ? ` — ${name}` : ''}`);
  // 1. frames
  const perfMax = r.perf.map(x => x.max), perfMod = r.perf.map(x => x.modMax);
  p(`\n## frames (PERF, ${r.perf.length} windows of 30 s)`);
  if (r.perf.length) {
    const both = r.perf.filter(x => x.max > 50 && x.modMax >= x.max * 0.8).length;
    p(`- worst frame per window: p50 ${f1(pct(perfMax, .5))}ms, p90 ${f1(pct(perfMax, .9))}ms, max ${f1(Math.max(...perfMax))}ms`);
    p(`- windows whose worst frame is over 50 ms: ${r.perf.filter(x => x.max > 50).length}; of them the mod's worst tick was at least 80% of it: ${both}`);
    const counted = r.perf.filter(x => x.hitches != null);
    if (counted.length) p(`- HITCH counts (>50 ms): ${counted.reduce((a, x) => a + x.hitches, 0)} in ${counted.length} windows; mod at least half of the frame ${counted.reduce((a, x) => a + x.modHeavy, 0)}; with a GC ${counted.reduce((a, x) => a + x.gc, 0)}`);
  }
  // 2. hitches
  p(`\n## HITCH lines (${r.hitch.length})`);
  if (!r.hitch.length) p('- none in this log (a log older than the frame profiler, or no frame over 50 ms)');
  else {
    const modHeavy = r.hitch.filter(h => h.mod >= h.frame * 0.5);
    p(`- mod at least half of the frame: ${modHeavy.length}/${r.hitch.length}; outside the mod (the game itself, GC, rendering): ${r.hitch.length - modHeavy.length}`);
    p(`- with a GC collection in the frame: ${r.hitch.filter(h => h.gc > 0).length} (gen2 ${r.hitch.filter(h => h.gc2 > 0).length})`);
    const lead = new Map(), sum = new Map();
    for (const h of r.hitch) {
      // the largest non-top section: the leaf-most named work (top sections ai:/ui., Update's own top sections and the wrappers
      // brain/body are skipped); a frame with nothing inside Update's own top sections is led by the largest of them
      const inner = h.sections.filter(s => !/^(ai:|ui\.|brain$|body$)/.test(s.name) && !UPDATE_TOP.test(s.name));
      const leader = inner[0] || h.sections.find(s => UPDATE_TOP.test(s.name));
      if (leader) lead.set(leader.name, (lead.get(leader.name) || 0) + 1);
      for (const s of h.sections) sum.set(s.name, (sum.get(s.name) || 0) + s.ms);
    }
    p(`- largest named section per hitch: ${[...lead].sort((a, b) => b[1] - a[1]).slice(0, 10).map(([k, v]) => `${k} ${v}`).join(', ') || '-'}`);
    p(`- ms summed over hitches: ${[...sum].sort((a, b) => b[1] - a[1]).slice(0, 12).map(([k, v]) => `${k} ${v.toFixed(0)}`).join(', ')}`);
    const planner = modHeavy.filter(h => h.sections.some(s => PLANNER.test(s.name) && s.ms >= h.mod * 0.5)).length;
    const decision = modHeavy.filter(h => h.sections.some(s => DECISION.test(s.name) && s.ms >= h.mod * 0.5)).length;
    p(`- mod hitches where upper-LLM work (planner/exp) is at least half the mod: ${planner}; where decision work (prep/candidates/observe/plans) is: ${decision}`);
    const steps = new Map();
    for (const h of r.hitch) for (const m of h.notes.matchAll(/prep step ([\d.]+)ms at (\S+)/g)) steps.set(m[2], (steps.get(m[2]) || 0) + 1);
    if (steps.size) p(`- slow preparation steps in hitch frames, by phase: ${[...steps].sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ')}`);
    p(`- AI state in hitch frames: decision on the way ${r.hitch.filter(h => /decision on the way/.test(h.ais)).length}, preparation running ${r.hitch.filter(h => /prep running/.test(h.ais)).length}, planner on the way ${r.hitch.filter(h => /planner on the way/.test(h.ais)).length}`);
  }
  // 3. decision timing
  p(`\n## decisions`);
  for (const combat of [true, false]) {
    const res = r.result.filter(x => { const s = r.send.find(y => y.who === x.who && y.id === x.id); return s ? s.combat === combat : !combat; });
    const lat = res.map(x => x.latency);
    p(`- ${combat ? 'combat' : 'other'}: answers ${res.length}, latency p50 ${f2(pct(lat, .5))}s p90 ${f2(pct(lat, .9))}s; tokens p50 ${pct(res.map(x => x.tokens), .5) || '-'}`);
    const g = r.gaps.filter(x => x.combat === combat).map(x => x.gap);
    if (g.length) p(`  - RESULT -> next SEND (log time, 0.1 s steps): p50 ${f2(pct(g, .5))}s p90 ${f2(pct(g, .9))}s (n ${g.length})`);
    const tl = r.send.filter(s => s.combat === combat && s.wall != null);
    if (tl.length) {
      const fin = a => a.filter(Number.isFinite);
      p(`  - timeline (n ${tl.length}): answer->prep p50 ${f1(pct(fin(tl.map(s => s.gap)), .5))}ms; prep wall p50 ${f1(pct(tl.map(s => s.wall), .5))}ms p90 ${f1(pct(tl.map(s => s.wall), .9))}ms; answer->send p50 ${f1(pct(fin(tl.map(s => s.toSend)), .5))}ms p90 ${f1(pct(fin(tl.map(s => s.toSend)), .9))}ms; work p50 ${f1(pct(tl.map(s => s.work), .5))}ms; frames p50 ${pct(tl.map(s => s.frames), .5)}; max step slice p50 ${f1(pct(tl.map(s => s.maxSlice), .5))}ms p90 ${f1(pct(tl.map(s => s.maxSlice), .9))}ms`);
      const ph = new Map();
      for (const s of tl) for (const m of s.phases.matchAll(/(\S+) ([\d.]+)/g)) ph.set(m[1], (ph.get(m[1]) || 0) + +m[2]);
      p(`  - preparation work by phase (summed ms, top 5 of each request): ${[...ph].sort((a, b) => b[1] - a[1]).slice(0, 10).map(([k, v]) => `${k} ${v.toFixed(0)}`).join(', ')}`);
    }
    const withP = res.filter(x => x.planner === 'on-the-way').map(x => x.latency), noP = res.filter(x => x.planner === 'none').map(x => x.latency);
    if (withP.length || noP.length) p(`  - latency while an upper-LLM report was on the way: p50 ${f2(pct(withP, .5))}s (n ${withP.length}); otherwise p50 ${f2(pct(noP, .5))}s (n ${noP.length})`);
  }
  out.push(waitReport(r.hitch, r.walls.join('\n'), sm));   // waitdiag: the wait classes (and the sysmon join)
  return out.join('\n');
}

function selftest() {
  const sample = [
    '[AIPlayerSpike] t=10.0 @Gemini DECISION #1 SEND rev=1 trigger=\'전투 중 계속 다시 판단\' goal=\'없음\' candidates=20 inputChars=1900 prep=70.0ms[frames 6, wall 80.0ms] motion=boundary | options=20 (full facts in request; decisionlog.on records them) | timeline[answer->prep 9ms, prep wall 120ms, answer->send 129ms, frames 9, budget waits 0, work 71.2ms, max step slice 40.1ms, slow steps 2, phases cands:sync 30.1 start:observe 12.0, planner none]',
    '[AIPlayerSpike] t=10.3 @Gemini DECISION #1 RESULT choice=c1 (x) top=[c1=0.9] confidence=0.9 latency=0.27s tokens=6000 cached=0 cost=$0.000020 planner=none',
    '[AIPlayerSpike] t=10.5 @Gemini DECISION #2 SEND rev=1 trigger=\'전투 중 계속 다시 판단\' goal=\'없음\' candidates=20 inputChars=1900 prep=60.0ms[frames 6, wall 70.0ms] motion=boundary | timeline[answer->prep 8ms, prep wall 110ms, answer->send 118ms, frames 8, budget waits 0, work 60.0ms, max step slice 30.0ms, slow steps 1, phases cands:sync 25.0, planner on-the-way]',
    '[AIPlayerSpike] t=11.0 HITCH frame 116.7ms: mod 110.3ms, outside the mod 6.4ms; GC gen0+1 gen1+0 gen2+0; log 3 lines 900 chars | sections: ai:Gemini 110.3, brain 109.0, prep 105.2, plan.unsliced 88.0(x2, max 60.0), observe 3.1 | AIs: Gemini: decision none, prep running, planner none | notes: prep step 88.1ms at cands:items',
    '[AIPlayerSpike] t=12.0 HITCH frame 60.0ms: mod 2.0ms, outside the mod 58.0ms; GC gen0+0 gen1+0 gen2+0; log 0 lines 0 chars | sections: ai:Gemini 2.0 | AIs: Gemini: decision on the way 0.10s, prep none, planner on the way | unity dt 8.3ms',
    '[AIPlayerSpike] t=30.0 PERF 30s: AIs in world 1; frames 3500 (116.7 fps); frame ms avg 8.5 p50 8.33 p95 8.33 p99 16.67 max 116.7; server ticks/s 20.0; mod per AI [Gemini 0.50ms avg/110.3ms max]; hitches >50ms 2 (mod at least half 1, with GC 1)',
  ].join('\n');
  const r = analyse(sample);
  const ok = r.hitch.length === 2 && r.perf.length === 1 && r.perf[0].hitches === 2 && r.send.length === 2 && r.send[0].wall === 120 && r.result[0].planner === 'none'
    && r.hitch[0].sections[3].name === 'plan.unsliced' && r.gaps.length === 1 && r.hitch[1].ais === 'Gemini: decision on the way 0.10s, prep none, planner on the way' && r.hitch[1].notes === '';
  const text = report(r, 'selftest');
  const ok2 = /mod at least half of the frame: 1\/2/.test(text) && /largest named section per hitch: prep 1/.test(text) && /cands:items 1/.test(text);
  // --scene: only the lines between the marks of that name (치트모드-전투보완 7)
  const marked = sample.split('\n');
  marked.splice(3, 0, '[AIPlayerSpike] t=10.9 TEST-ONLY scene begin name=s1 wall=2026-11-10T21:05:09 tick=100');
  marked.splice(5, 0, '[AIPlayerSpike] t=11.5 TEST-ONLY scene end name=s1 wall=2026-11-10T21:05:10 tick=112 dur=0.6');
  const cut = sceneLines(marked.join('\n'), 's1'); const rs = analyse(cut.text);
  const ok3 = cut.scenes === 1 && !cut.open && rs.hitch.length === 1 && rs.hitch[0].frame === 116.7 && rs.send.length === 0 && rs.perf.length === 0
    && analyse(sceneLines(marked.join('\n'), 'nope').text).hitch.length === 0;
  // waitdiag: the probe fields, the classes and the sysmon join (waitclass.mjs); the sample lines above have no probe and say so
  const ok4 = selftestWait(analyse) && r.hitch.every(h => h.probe === null && Number.isNaN(h.cpu)) && /no probe fields: a log older than waitdiag/.test(text);
  // Update's own top sections: the work inside basearea.frame leads its frame; a replies.flush frame with nothing inside is led by it
  const up = [
    '[AIPlayerSpike] t=40.0 HITCH frame 90.0ms: mod 80.0ms, outside the mod 10.0ms; GC gen0+0 gen1+0 gen2+0; log 0 lines 0 chars | sections: basearea.frame 75.0, basearea.read 70.0, ai:Claude 4.0 | AIs: - | unity dt 8.3ms',
    '[AIPlayerSpike] t=41.0 HITCH frame 70.0ms: mod 60.0ms, outside the mod 10.0ms; GC gen0+0 gen1+0 gen2+0; log 0 lines 0 chars | sections: replies.flush 55.0, ai:Claude 4.0 | AIs: - | unity dt 8.3ms',
  ].join('\n');
  const ok5 = /largest named section per hitch: (basearea\.read 1, replies\.flush 1|replies\.flush 1, basearea\.read 1)/.test(report(analyse(up), 'selftest-update'));
  console.log(ok && ok2 && ok3 && ok4 && ok5 ? 'SELFTEST OK' : 'SELFTEST FAIL\n' + text);
  process.exit(ok && ok2 && ok3 && ok4 && ok5 ? 0 : 1);
}

// run only as the script itself (waitclass.mjs imports analyse from here)
const self = !!process.argv[1] && fs.existsSync(process.argv[1]) && fs.realpathSync(process.argv[1]) === fs.realpathSync(new URL(import.meta.url));
const args = self ? process.argv.slice(2) : [];
if (!self) { /* imported */ }
else if (args[0] === 'selftest') selftest();
else if (args.length) {
  const mdAt = args.indexOf('--md'); const md = mdAt >= 0 ? args[mdAt + 1] : null;
  const scAt = args.indexOf('--scene'); const scene = scAt >= 0 ? args[scAt + 1] : null;
  if (scAt >= 0 && !scene) { console.error('--scene needs a name'); process.exit(2); }
  const smAt = args.indexOf('--sysmon'); const sm = smAt >= 0 ? readSysmon(args[smAt + 1]) : null;
  const files = args.filter((a, i) => a !== '--md' && (mdAt < 0 || i !== mdAt + 1) && a !== '--scene' && (scAt < 0 || i !== scAt + 1) && a !== '--sysmon' && (smAt < 0 || i !== smAt + 1));
  const parts = files.map(f => {
    const text = fs.readFileSync(f, 'utf8');
    if (!scene) return report(analyse(text), f, sm);
    const cut = sceneLines(text, scene);
    if (!cut.scenes) return `# ${f}: no scene '${scene}' in this log (marked scenes: ${sceneNames(text).join(', ') || 'none'})`;
    return report(analyse(cut.text), `${f} — scene '${scene}' (${cut.scenes} marked interval(s), ${cut.lines} lines${cut.open ? ', the last one has no end mark' : ''})`, sm);
  });
  const text = parts.join('\n\n');
  if (md) fs.writeFileSync(md, text + '\n');
  console.log(text);
}
else console.log('usage: node Tools/frame-hitch/hitch.mjs <Player.log> [...] [--md out.md] [--scene <name>] [--sysmon <dir>] | selftest');
