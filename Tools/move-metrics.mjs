#!/usr/bin/env node
// move-metrics.mjs — 이동·탐험 실기의 잣대를 한 판의 Player.log와 장면 기록에서 뽑는다 (이동탐험 실기 2026-11-13, live-plan.md 2-2).
// 몸의 자리와 새로 본 칸은 상태·기억 일지에서, 스크립트 선택과 재계획은 Player.log에서 읽는다.
// 이전 기록에 요청 시각이 있으면 두 시계를 대조한다.
//
//   node Tools/move-metrics.mjs <Player.log> <scenes-*.jsonl[.gz]> [--agent gemini] [--scene <이름>]… [--label <판>]
//                               [--json <out.json>] [--tsv] [--trk <dir>]
//   node Tools/move-metrics.mjs --compare <a.json[,a2.json…]> <b.json[,b2.json…]> [--names 끈,이동]
//   node Tools/move-metrics.mjs selftest
//
// 구간: Player.log의 'TEST-ONLY scene begin name=<이름>' ~ '… end name=<이름>' (AITestControl, Tools/scene-filter.mjs와 같은 표지).
//   같은 이름을 여러 번 돌렸으면 구간이 여럿(이름#2 …). 끝 표지가 없으면 다음 begin이나 로그 끝까지(open).
// 장면 파일에서 (그 멤버의 일지 줄만):
//   자리·시각   {"j":"state"}의 s:AIMotion.State.lastT(시각, Player.log t=와 같은 시계),
//               lastPos([x,y,z]; 안 바뀌면 줄에 없어 앞 값을 씀), trail([{Item1:t,Item2:[x,y,z]}] 지난 0.3초쯤의 촘촘한 궤적)
//   새로 본 칸  {"j":"mem"}의 AITravel.State.Map|{"X":..,"Y":..} 열쇠가 처음 나온 것 — 그 멤버의 첫 관측 줄(reset: 그때까지의 지도 전체 =
//               불러온 탐색 기억 + 그 전에 본 것)은 바탕이라 안 세고, 그 뒤 줄에 처음 나온 열쇠만 셈(값만 바뀐 칸은 안 셈). 시각은 같은 관측의
//               state 줄 lastT(mem 줄에는 시각이 없고, 한 관측에서 state 줄이 mem 줄 앞에 쓰임)
// 잣대(구간마다):
//   새칸        구간 안에 처음 본 칸 수(그중 걷는 칸), 60초 창별(0~60/60~120/…), 60초당(= 새칸 ÷ 걸린 초 × 60)
//   상자        구간 첫 자리부터의 자리 범위(x·z 어느 쪽이든)가 12칸을 처음 넘은 시각 − 구간 시작
//   걸음        표본을 이은 꺾은선 길이(칸). walk2s는 같은 꺾은선을 2초 간격으로 다시 표본한 길이 — 두 쪽의 관측 간격이
//               달라도 같은 간격으로 견주는 값. 효율 = walk2s ÷ 새칸. 순간이동(두 표본 사이 8칸 넘게, 초당 7칸보다 빠르게 — 걷는 속도는 초당 6.4칸까지였음)은 빼고 따로 셈.
//               쓰러진 뒤 먼 곳에서 다시 서는 것처럼 느린 자리 바뀜은 못 가려 걸음에 들어감(쓰러짐 수를 함께 봄)
//   되밟음      꺾은선을 0.25칸씩 따라가며 칸마다 떠난 시각을 적고, 10초 넘게 떠났던 칸에 다시 들어선 횟수
//   스크립트    'DECISION #n SCRIPT rule=… area=…' (area= 없는 채집은 gather)
//   위쪽        'SCRIPT-REPLAN #n'(area별), 'TEST-ONLY upper off: report … dropped'
//   사고        exception(대소문자 무시, 모든 줄), 'Killing player because stuck', 'VITALS: DOWN'
// 점검표용 세기: TRAVEL-ENTER 줄(repeat A<->A, repeat 전체, step-back-ignored, cross-dip-ignored(실기 1 D1: 들어섬 아님), bounce-ignored, mode=Wander), halt= 값별,
//   stood=, '[M-포기한땅뿐:'·'(M-포기한땅뿐:', rule=M-탐색멈춤·M-파서나감, '폭발성 벽을 부수는 길…뺀 선택지' 줄,
//   M-파서나감 줄 안의 '폭발성 벽', running=travel: 인 판단의 SCRIPT-REPLAN area=move, COMBAT MODE 안의 area=move 고름,
//   SCRIPT prep=·'PREP finished work= maxSlice='·HITCH(그 멤버가 sections에 든 것)·PERF의 그 멤버 avg/max,
//   'ANALYSIS …s: n= avg= max='(분석 시간 요약 줄 — roommodel.on·analysisms.on 설정도 확인).
// 못 세는 것: '직전 분석으로는 같은 방이던 들어섬'은 로그에 그 사실(직전 분석이 두 칸을 한 방으로 읽었는지)이 없어 여기서 못 센다.
//   --trk <dir>가 구간마다 <판>-<구간>.trk(지도 일지 + 관측마다의 몸 칸; room-track.mjs와 같은 꼴)를 쓰고,
//   'dotnet run -c Release --project Tools/core-tests -- --room-track <dir>'가 분석을 다시 돌려 그 수를 낸다.
//   여기서는 대신 '되돌이'(a->b 뒤 10초 안의 b->a)를 TRAVEL-ENTER 줄에서 센다.
import fs from 'fs';
import path from 'path';
import zlib from 'zlib';
import { pathToFileURL } from 'url';

export const P = { BoxTiles: 12, AwaySeconds: 10, WindowSeconds: 60, ResampleSeconds: 2, StepTiles: 0.25, TeleportTiles: 8, TeleportSpeed: 7, FlipSeconds: 10 };
const COMBAT_TRIGGER = /^(전투 중 계속 다시 판단|긴급:|새 적 보임|체력 감소)/;   // EV13 sendcount.sh와 같은 거름 (AIBrain.Loop.cs의 계기 글)
const LINE = /^\[AIPlayerSpike\] t=(-?[\d.]+) (?:@(\S+) )?(.*)$/;
const MARK = /^TEST-ONLY scene (begin|end) name=(\S+)/;
const median = a => { if (!a.length) return null; const s = [...a].sort((x, y) => x - y), m = s.length >> 1; return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2; };
const max = a => a.length ? a.reduce((m, v) => v > m ? v : m, -Infinity) : null;
const sum = a => a.reduce((s, v) => s + v, 0);
const r1 = v => v == null ? null : Math.round(v * 10) / 10;
const r2 = v => v == null ? null : Math.round(v * 100) / 100;
const stat = a => ({ n: a.length, median: r2(median(a)), max: r2(max(a)) });
const inc = (o, k, n = 1) => { o[k] = (o[k] || 0) + n; };
const tileOf = (x, z) => Math.round(x) + ',' + Math.round(z);

// ---- the Player.log: the lines of the mod, cut into scenes
export function readLog(text) {
  const lines = []; let t = 0;
  for (const raw of text.split(/\r?\n/)) {
    const m = LINE.exec(raw);
    if (m) { t = Number(m[1]); lines.push({ t, who: m[2] || '', msg: m[3], mod: true }); }
    else if (raw && /exception|Killing player because stuck/i.test(raw)) lines.push({ t, who: '', msg: raw, mod: false });   // the game's own lines carry no time: the last mod line's
  }
  const segs = []; const open = new Map(); const count = {};
  lines.forEach((l, i) => {
    const m = l.mod && !l.who ? MARK.exec(l.msg) : null; if (!m) return;
    if (m[1] === 'begin') {
      for (const s of open.values()) if (s.i1 < 0) { s.i1 = i; s.t1 = l.t; }   // a begin closes what was left open
      open.clear();
      inc(count, m[2]); const s = { name: m[2], run: count[m[2]], i0: i, t0: l.t, i1: -1, t1: l.t, open: true }; segs.push(s); open.set(m[2], s);
    } else { const s = open.get(m[2]); if (s) { s.i1 = i; s.t1 = l.t; s.open = false; open.delete(m[2]); } }
  });
  for (const s of segs) if (s.i1 < 0) { s.i1 = lines.length; s.t1 = lines.length ? lines[lines.length - 1].t : s.t0; }
  return { lines, segs };
}

// ---- the scene file: the journal lines of one member (state: clock + position; mem: the travel map), the requests' clocks
export function readScenes(buf, agent) {
  if (buf[0] === 0x1f && buf[1] === 0x8b) buf = zlib.gunzipSync(buf, { maxOutputLength: 4 * 1024 * 1024 * 1024 - 1 });
  const out = { name: '', obs: [], pts: [], cells: [], reqs: [], stateLines: 0, memLines: 0, mapOrder: [] };
  const known = new Set(); let lastT = null, pos = null, start = 0;
  while (start < buf.length) {
    let end = buf.indexOf(10, start); if (end < 0) end = buf.length;
    const head = buf.toString('utf8', start, Math.min(end, start + 24));
    const lineAt = start; start = end + 1;
    if (head.startsWith('{"j":"state"') || head.startsWith('{"j":"mem"')) {
      let d; try { d = JSON.parse(buf.toString('utf8', lineAt, end)); } catch { continue; }
      if (d.a !== agent || !d.ch) continue;
      if (d.j === 'state') {
        out.stateLines++; let trail = null;
        for (const [k, v] of d.ch) {
          if (k === 's:AIMotion.State.lastT') lastT = Number(v);
          else if (k === 's:AIMotion.State.lastPos') { try { const p = JSON.parse(v); pos = [p[0], p[2]]; } catch { } }
          else if (k === 's:AIMotion.State.trail') { try { trail = JSON.parse(v); } catch { } }
        }
        if (lastT == null) continue;
        if (trail) for (const p of trail) if (p && p.Item2) out.pts.push([p.Item1, p.Item2[0], p.Item2[2]]);
        if (pos) { out.pts.push([lastT, pos[0], pos[1]]); out.obs.push([lastT, pos[0], pos[1]]); out.mapOrder.push(['p', lastT, Math.round(pos[0]), Math.round(pos[1])]); }
      } else {
        out.memLines++;
        for (const [k, v] of d.ch) {
          if (!k.startsWith('AITravel.State.Map|')) continue;
          let c; try { c = JSON.parse(k.slice(19)); } catch { continue; }
          const gone = v === null || v === undefined, walk = v === 'true' || v === true;
          out.mapOrder.push(['m', c.X, c.Y, gone ? '-' : walk ? 1 : 0]);
          const key = c.X + ',' + c.Y; if (gone || known.has(key)) continue;
          known.add(key); out.cells.push([lastT == null ? -1 : lastT, walk ? 1 : 0, !!d.reset]);
        }
      }
      continue;
    }
    if (head.startsWith('{"v":')) {   // a scene (one sent request): only its header is read, never the whole line
      const h = buf.toString('utf8', lineAt, Math.min(end, lineAt + 1200));
      const a = /"agent":"([^"]*)"/.exec(h); if (!a || a[1] !== agent) continue;
      const req = /"req":(\d+)/.exec(h), tObs = /"tObs":(-?[\d.]+)/.exec(h), tSend = /"tSend":(-?[\d.]+)/.exec(h), nm = /"name":"([^"]*)"/.exec(h);
      if (nm && !out.name) out.name = nm[1];
      if (req && tSend) out.reqs.push({ req: Number(req[1]), tObs: tObs ? Number(tObs[1]) : null, tSend: Number(tSend[1]), lastT });
    }
  }
  out.pts.sort((a, b) => a[0] - b[0]);
  return out;
}

// ---- the walk of one stretch of time: box, length, tiles walked back onto
export function walkOf(pts, t0, t1) {
  const s = []; let lastT = -Infinity;
  for (const p of pts) { if (p[0] < t0 || p[0] > t1 || p[0] <= lastT) continue; s.push(p); lastT = p[0]; }
  const w = { samples: s.length, walk: 0, walk2s: 0, boxExit: null, retrace: 0, teleports: 0, tiles: 0, start: null, end: null, span: 0 };
  if (!s.length) return w;
  w.start = [r1(s[0][1]), r1(s[0][2])]; w.end = [r1(s[s.length - 1][1]), r1(s[s.length - 1][2])];
  let minX = s[0][1], maxX = minX, minZ = s[0][2], maxZ = minZ;
  const left = new Map(), seen = new Set(); let cur = tileOf(s[0][1], s[0][2]); seen.add(cur);
  const legs = []; let part = 0;   // the legs walked (no teleports): [ta, xa, za, tb, xb, zb, part] — a teleport starts a new part
  for (let i = 1; i < s.length; i++) {
    const a = s[i - 1], b = s[i], d = Math.hypot(b[1] - a[1], b[2] - a[2]), dt = b[0] - a[0];
    if (d > P.TeleportTiles && d / Math.max(dt, 1e-3) > P.TeleportSpeed) {
      w.teleports++; part++; left.set(cur, a[0]); cur = tileOf(b[1], b[2]); seen.add(cur);
      if (w.boxExit == null) { minX = maxX = b[1]; minZ = maxZ = b[2]; }   // the box starts again where the body was put
      continue;
    }
    w.walk += d; legs.push([a[0], a[1], a[2], b[0], b[1], b[2], part]);
    const n = Math.max(1, Math.ceil(d / P.StepTiles));
    for (let k = 1; k <= n; k++) {
      const f = k / n, t = a[0] + dt * f, tile = tileOf(a[1] + (b[1] - a[1]) * f, a[2] + (b[2] - a[2]) * f);
      if (tile === cur) continue;
      if (left.has(tile) && t - left.get(tile) > P.AwaySeconds) w.retrace++;
      left.set(cur, t); cur = tile; seen.add(tile);
    }
    minX = Math.min(minX, b[1]); maxX = Math.max(maxX, b[1]); minZ = Math.min(minZ, b[2]); maxZ = Math.max(maxZ, b[2]);
    w.span = Math.max(w.span, maxX - minX, maxZ - minZ);
    if (w.boxExit == null && Math.max(maxX - minX, maxZ - minZ) > P.BoxTiles) w.boxExit = r1(b[0] - t0);
  }
  // the same line sampled again every ResampleSeconds (a leg's position at a time is the straight line between its ends)
  let li = 0, prev = null, prevPart = -1;
  for (let t = s[0][0]; t <= s[s.length - 1][0] + 1e-6 && legs.length; t += P.ResampleSeconds) {
    while (li < legs.length - 1 && legs[li][3] < t) li++;
    const g = legs[li]; if (t < g[0] || t > g[3] + P.ResampleSeconds) { prev = null; continue; }
    const f = g[3] > g[0] ? Math.min(1, Math.max(0, (t - g[0]) / (g[3] - g[0]))) : 1, at = [g[1] + (g[4] - g[1]) * f, g[2] + (g[5] - g[2]) * f];
    if (prev && prevPart === g[6]) w.walk2s += Math.hypot(at[0] - prev[0], at[1] - prev[1]);
    prev = at; prevPart = g[6];
  }
  w.walk = r1(w.walk); w.walk2s = r1(w.walk2s); w.span = r1(w.span); w.tiles = seen.size;
  return w;
}

// ---- one scene of one run
function measure(seg, log, sc, name) {
  const dur = seg.t1 - seg.t0, me = l => l.who === name;
  const L = log.lines.slice(seg.i0 + 1, seg.i1);
  const m = { scene: seg.name, run: seg.run, t0: seg.t0, t1: seg.t1, seconds: r1(dur), open: seg.open };
  // new cells
  const cells = sc.cells.filter(c => !c[2] && c[0] >= seg.t0 && c[0] <= seg.t1);
  const wins = Array(Math.max(1, Math.ceil(dur / P.WindowSeconds))).fill(0);
  for (const c of cells) wins[Math.min(wins.length - 1, Math.floor((c[0] - seg.t0) / P.WindowSeconds))]++;
  m.newCells = cells.length; m.newWalkable = cells.filter(c => c[1]).length; m.newPerWindow = wins; m.newPer60 = dur > 0 ? r1(cells.length / dur * 60) : null;
  // the walk
  const w = walkOf(sc.pts, seg.t0, seg.t1);
  const obs = sc.obs.filter(o => o[0] >= seg.t0 && o[0] <= seg.t1), gaps = []; for (let i = 1; i < obs.length; i++) gaps.push(obs[i][0] - obs[i - 1][0]);
  Object.assign(m, { boxExitSeconds: w.boxExit, walk: w.walk, walk2s: w.walk2s, efficiency: m.newCells > 0 ? r2(w.walk2s / m.newCells) : null, retrace: w.retrace, tilesStoodOn: w.tiles, span: w.span, teleports: w.teleports,
    start: w.start, end: w.end, observations: obs.length, obsGap: stat(gaps), samples: w.samples });
  // The older SEND and COMBAT-CHOICE lines have no bearing on script picks or upper reports.
  const sends = { all: 0, prefetch: 0, nonCombatTrigger: 0, outsideCombatMode: 0 }, script = { all: 0, byArea: {}, byRule: {} }, replan = { all: 0, byArea: {}, texts: [] };
  const halt = {}, stood = [], prepSend = [], prepScript = [], prepWork = [], prepSlice = [], enter = { lines: 0, entries: 0, repeatSame: 0, repeatAll: 0, repeatVisits: 0, stepBack: 0, crossDip: 0, bounce: 0, wander: 0, flips: 0 };
  const counts = { givenUpPick: 0, givenUpStand: 0, stopSearch: 0, digOut: 0, digOutExplosive: 0, explosiveLeftOut: 0, replanWhileTravel: 0, moveInCombat: 0, dropped: 0, discard: 0, noprogress: 0, blocked: 0, upperDropped: 0, mix: 0, combatChoice: 0, combatModes: 0 };
  const running = new Map(); let combat = false, first = null, lastEnter = null; const ana = { lines: 0, n: 0, ms: 0, max: null, model: {} };
  let exceptions = 0, stuck = 0, downs = 0, hitch = 0, hitchMine = 0; const hitchMs = [], perfAvg = [], perfMax = [];
  for (const l of L) {
    const s = l.msg;
    if (/exception/i.test(s)) exceptions++;
    if (s.includes('Killing player because stuck')) stuck++;
    if (!l.mod) continue;
    if (!l.who) {
      let x;
      if ((x = /^HITCH frame ([\d.]+)ms/.exec(s))) { hitch++; hitchMs.push(Number(x[1])); if (s.includes('ai:' + name + ' ')) hitchMine++; }
      else if (s.startsWith('PERF ') && (x = new RegExp('[\\[ ]' + name + ' ([\\d.]+)ms avg/([\\d.]+)ms max').exec(s))) { perfAvg.push(Number(x[1])); perfMax.push(Number(x[2])); }
      continue;
    }
    if (!me(l)) continue;
    let x;
    if ((x = /^COMBAT MODE #\d+ (enter|exit) /.exec(s))) { combat = x[1] === 'enter'; if (combat) counts.combatModes++; continue; }
    if (s.startsWith('COMBAT-CHOICE #')) { counts.combatChoice++; continue; }
    if ((x = /^DECISION #(\d+) SEND( \(prefetch\))? rev=\d+ trigger='(.*?)' goal='/.exec(s))) {
      sends.all++; if (x[2]) sends.prefetch++; if (!COMBAT_TRIGGER.test(x[3])) sends.nonCombatTrigger++; if (!combat) sends.outsideCombatMode++;
      const p = / prep=([\d.]+)ms\[/.exec(s); if (p) prepSend.push(Number(p[1]));
      continue;
    }
    if ((x = /^DECISION #(\d+) SCRIPT rule=(\S+) (?:kind=\S+ )?pick=\[([^\]]*)\]/.exec(s))) {
      const area = (/ area=(\S+)$/.exec(s) || [, 'gather'])[1], rule = x[2];
      script.all++; inc(script.byArea, area); inc(script.byRule, rule);
      if (!first) first = `SCRIPT ${rule} [${x[3]}]`;
      const run = (/ running=(\S+) prep=/.exec(s) || [])[1]; if (run) running.set(x[1], run);
      const p = / prep=([\d.]+)ms/.exec(s); if (p) prepScript.push(Number(p[1]));
      const h = / halt=(\S+)/.exec(s); if (h) inc(halt, h[1]);
      const st = / stood=([\d.]+)s/.exec(s); if (st) stood.push(Number(st[1]));
      if (area === 'move' && combat) counts.moveInCombat++;
      if (rule === 'M-탐색멈춤') counts.stopSearch++;
      if (rule === 'M-파서나감') { counts.digOut++; if (s.includes('폭발성 벽')) counts.digOutExplosive++; }
      if (s.includes('[M-포기한땅뿐:')) counts.givenUpPick++;
      if (s.includes('(M-포기한땅뿐:')) counts.givenUpStand++;
      if (/\[폭발성 벽을 부수는 길(·벽)?이라 뺀 선택지 \d+개\]/.test(s)) counts.explosiveLeftOut++;
      continue;
    }
    if (/^DECISION #\d+ MIX by=/.test(s)) { counts.mix++; continue; }
    if (/^DECISION #\d+ SCRIPT dropped /.test(s)) { counts.dropped++; continue; }
    if (/^DECISION #\d+ SCRIPT DISCARD: /.test(s)) { counts.discard++; continue; }
    if ((x = /^SCRIPT-REPLAN #\d+ \((?:decision #(\d+)|MIX, before decision #\d+)\): (.*?)(?: area=(\w+))?$/.exec(s))) {
      const area = x[3] || 'gather'; replan.all++; inc(replan.byArea, area); replan.texts.push(`t=${l.t} ${area}: ${x[2].slice(0, 160)}`);
      if (area === 'move' && x[1] && (running.get(x[1]) || '').startsWith('travel:')) counts.replanWhileTravel++;
      continue;
    }
    if (s.startsWith('SCRIPT-BLOCKED ')) { counts.blocked++; continue; }
    if (s.startsWith('NOPROGRESS')) { counts.noprogress++; continue; }
    if (/^TEST-ONLY upper off: report '.*' dropped/.test(s)) { counts.upperDropped++; continue; }
    if (s.startsWith('VITALS: DOWN')) { downs++; continue; }
    if ((x = /^PREP finished: .* work=([\d.]+)ms maxSlice=([\d.]+)ms/.exec(s))) { prepWork.push(Number(x[1])); prepSlice.push(Number(x[2])); continue; }
    if ((x = /^ANALYSIS (\d+)s: n=(\d+) avg=([\d.]+)ms max=([\d.]+)ms model=(\w+) \| total n=(\d+) avg=([\d.]+)ms max=([\d.]+)ms/.exec(s))) {
      ana.lines++; ana.n += Number(x[2]); ana.ms += Number(x[2]) * Number(x[3]); ana.max = Math.max(ana.max ?? 0, Number(x[4])); inc(ana.model, x[5]); continue;
    }
    if (s.startsWith('TRAVEL-ENTER ')) {
      enter.lines++;
      for (const r of s.matchAll(/repeat (\d+)<->(\d+) x(\d+) new visits in [\d.]+s/g)) { enter.repeatAll++; enter.repeatVisits += Number(r[3]); if (r[1] === r[2]) enter.repeatSame++; }
      if ((x = /^TRAVEL-ENTER (\d+)->(\d+) at \((-?\d+),(-?\d+)\) mode=(\w+)/.exec(s))) {
        if (s.includes(' step-back-ignored ')) enter.stepBack++;
        else if (s.includes(' cross-dip-ignored ')) enter.crossDip++;   // 실기 1 D1 (5d38d788): a corner of the room beside while crossing — not a visit
        else if (s.includes(' bounce-ignored ')) enter.bounce++;
        else {
          enter.entries++; if (x[5] === 'Wander') enter.wander++;
          if (lastEnter && lastEnter.a === x[2] && lastEnter.b === x[1] && l.t - lastEnter.t <= P.FlipSeconds) enter.flips++;
          lastEnter = { a: x[1], b: x[2], t: l.t };
        }
      }
    }
  }
  Object.assign(m, { first, modelCalls: sends, scriptPicks: script, upper: { scriptReplan: replan.all, byArea: replan.byArea, upperOffDropped: counts.upperDropped, texts: replan.texts },
    trouble: { exceptions, stuck, downs }, travelEnter: enter, halt, stood: stat(stood),
    check: { givenUpPick: counts.givenUpPick, givenUpStand: counts.givenUpStand, stopSearch: counts.stopSearch, digOut: counts.digOut, digOutExplosive: counts.digOutExplosive, explosiveLeftOut: counts.explosiveLeftOut,
      replanWhileTravel: counts.replanWhileTravel, moveInCombat: counts.moveInCombat, scriptDropped: counts.dropped, scriptDiscard: counts.discard, noprogress: counts.noprogress, blocked: counts.blocked, mix: counts.mix,
      combatModes: counts.combatModes, combatChoices: counts.combatChoice },
    perf: { prepSend: stat(prepSend), prepScript: stat(prepScript), prepWork: stat(prepWork), prepMaxSlice: stat(prepSlice), hitch, hitchWithMe: hitchMine, hitchMaxMs: r1(max(hitchMs)), perfAvgMs: r2(median(perfAvg)), perfMaxMs: r2(max(perfMax)),
      analysis: ana.lines ? { lines: ana.lines, n: ana.n, avgMs: ana.n ? r2(ana.ms / ana.n) : null, maxMs: ana.max, model: ana.model } : null } });
  return m;
}

export function metrics(logText, sceneBuf, opt = {}) {
  const agent = opt.agent || 'gemini', log = readLog(logText), sc = readScenes(sceneBuf, agent);
  const name = opt.name || sc.name || (agent === 'gpt' ? 'ChatGPT' : agent[0].toUpperCase() + agent.slice(1));
  // the clocks: a request's send time in the scene file beside the t= of its 'DECISION #n SEND' line; the journal's lastT beside the request's observation time
  const sendT = new Map(); for (const l of log.lines) if (l.who === name) { const x = /^DECISION #(\d+) SEND/.exec(l.msg); if (x && !sendT.has(Number(x[1]))) sendT.set(Number(x[1]), l.t); }
  const dSend = [], dObs = [];
  for (const q of sc.reqs) { if (sendT.has(q.req)) dSend.push(Math.abs(sendT.get(q.req) - q.tSend)); if (q.tObs != null && q.lastT != null) dObs.push(Math.abs(q.tObs - q.lastT)); }
  const switches = log.lines.filter(l => l.msg.startsWith('SWITCH-FILE ') && /^SWITCH-FILE (move script|room model|analysis ms)/.test(l.msg)).map(l => `t=${l.t} ${l.msg.slice(12, 60)}`);
  const code = (log.lines.find(l => l.msg.startsWith('SCENES: installed code ')) || { msg: '' }).msg.slice(23, 80);
  let segs = log.segs; if (opt.scenes && opt.scenes.length) segs = segs.filter(s => opt.scenes.includes(s.name));
  const out = { tool: 'move-metrics', v: 1, label: opt.label || '', agent, name, code, switches,
    clock: { pairs: dSend.length, sendDiffMedian: r2(median(dSend)), sendDiffMax: r2(max(dSend)), journalPairs: dObs.length, journalDiffMedian: r2(median(dObs)), journalDiffMax: r2(max(dObs)) },
    source: { logLines: log.lines.length, stateLines: sc.stateLines, memLines: sc.memLines, mapCellsAtStart: sc.cells.filter(c => c[2]).length, mapCellsNew: sc.cells.filter(c => !c[2]).length, scenesInLog: log.segs.map(s => s.name + (s.run > 1 ? '#' + s.run : '')) },
    scenes: segs.map(s => measure(s, log, sc, name)) };
  if (opt.trk) {
    fs.mkdirSync(opt.trk, { recursive: true });
    for (const s of segs) {
      const o = [`${opt.label || 'run'} ${s.name}${s.run > 1 ? '#' + s.run : ''} (${agent}, ${s.t0}~${s.t1} s)`];
      for (const e of sc.mapOrder) { if (e[0] === 'm') o.push(`m ${e[1]} ${e[2]} ${e[3]}`); else if (e[1] >= s.t0 && e[1] <= s.t1) o.push(`p ${e[1]} ${e[2]} ${e[3]}`); }
      fs.writeFileSync(path.join(opt.trk, `${opt.label || 'run'}-${s.name}${s.run > 1 ? '-' + s.run : ''}.trk`), o.join('\n') + '\n');
    }
  }
  return out;
}

// ---- text
const kv = o => Object.keys(o).length ? Object.entries(o).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ') : '-';
const n = v => v == null ? '-' : String(v);
const COLS = [
  ['장면', m => m.scene + (m.run > 1 ? '#' + m.run : '') + (m.open ? '(open)' : '')], ['초', m => n(m.seconds)], ['새칸', m => n(m.newCells)], ['걷는', m => n(m.newWalkable)], ['60초당', m => n(m.newPer60)],
  ['창별', m => m.newPerWindow.join('/')], ['상자초', m => n(m.boxExitSeconds)], ['걸음', m => n(m.walk)], ['2초걸음', m => n(m.walk2s)], ['효율', m => n(m.efficiency)], ['되밟음', m => n(m.retrace)],
  ['스크립트', m => n(m.scriptPicks.all)], ['move', m => n(m.scriptPicks.byArea.move || 0)], ['위쪽', m => n(m.upper.scriptReplan)],
  ['예외', m => n(m.trouble.exceptions)], ['갇힘', m => n(m.trouble.stuck)], ['쓰러짐', m => n(m.trouble.downs)],
];
export function tsv(r) { return [COLS.map(c => c[0]).join('\t'), ...r.scenes.map(m => COLS.map(c => c[1](m)).join('\t'))].join('\n'); }
function table(rows) {
  const wide = s => [...s].reduce((w, ch) => w + (ch.charCodeAt(0) > 0x2e7f ? 2 : 1), 0);
  const w = rows[0].map((_, i) => Math.max(...rows.map(r => wide(r[i]))));
  return rows.map(r => r.map((c, i) => c + ' '.repeat(w[i] - wide(c))).join('  ').trimEnd()).join('\n');
}
export function report(r) {
  const o = [];
  o.push(`MOVE-METRICS ${r.label ? r.label + ' ' : ''}${r.name}(${r.agent}) code=${r.code || '?'} switches=[${r.switches.join('; ') || '관련 설정 로그 없음'}]`);
  if (r.clock.pairs || r.clock.journalPairs) {
    o.push(`이전 기록의 시계 대조  SEND와 tSend ${r.clock.pairs}쌍, 차이 중앙 ${n(r.clock.sendDiffMedian)}s 최대 ${n(r.clock.sendDiffMax)}s. 일지 lastT와 tObs ${r.clock.journalPairs}쌍, 중앙 ${n(r.clock.journalDiffMedian)}s 최대 ${n(r.clock.journalDiffMax)}s`);
  } else o.push('시계 대조 불가 (비교할 시각 쌍이 없음)');
  o.push(`원천: 로그 ${r.source.logLines}줄, state 일지 ${r.source.stateLines}줄, mem 일지 ${r.source.memLines}줄, 지도 칸 처음 ${r.source.mapCellsAtStart} + 판 중 ${r.source.mapCellsNew}; 로그의 장면 ${r.source.scenesInLog.join(' ') || '없음'}`);
  if (!r.scenes.length) { o.push('구간 없음'); return o.join('\n'); }
  o.push(''); o.push(table([COLS.map(c => c[0]), ...r.scenes.map(m => COLS.map(c => c[1](m)))]));
  for (const m of r.scenes) {
    const c = m.check, e = m.travelEnter, p = m.perf;
    o.push(''); o.push(`[${m.scene}${m.run > 1 ? '#' + m.run : ''}] t=${m.t0}~${m.t1}${m.open ? ' (끝 표지 없음)' : ''} 자리 ${m.start ? m.start.join(',') : '-'} → ${m.end ? m.end.join(',') : '-'} 범위 ${n(m.span)}칸, 관측 ${m.observations}번(간격 중앙 ${n(m.obsGap.median)}s 최대 ${n(m.obsGap.max)}s), 선 칸 ${m.tilesStoodOn}, 순간이동 ${m.teleports}`);
    o.push(`  첫 고름: ${m.first || '-'}`);
    if (m.modelCalls.all || c.combatChoices) o.push(`  이전 로그의 SEND ${m.modelCalls.all}, COMBAT-CHOICE ${c.combatChoices}`);
    o.push(`  스크립트 고름 ${m.scriptPicks.all} area[${kv(m.scriptPicks.byArea)}] rule[${kv(m.scriptPicks.byRule)}]`);
    o.push(`  위쪽: SCRIPT-REPLAN ${m.upper.scriptReplan} [${kv(m.upper.byArea)}], upper off로 버린 보고 ${m.upper.upperOffDropped}`);
    for (const t of m.upper.texts) o.push(`    ${t}`);
    o.push(`  TRAVEL-ENTER ${e.lines}줄: 들어섬 ${e.entries}, repeat A<->A ${e.repeatSame}, repeat 전체 ${e.repeatAll}(x합 ${e.repeatVisits}), step-back-ignored ${e.stepBack}, cross-dip-ignored ${e.crossDip}, bounce-ignored ${e.bounce}, mode=Wander ${e.wander}, 되돌이(10초 안 a->b->a) ${e.flips}`);
    o.push(`  halt[${kv(m.halt)}] stood n=${m.stood.n} 중앙 ${n(m.stood.median)}s 최대 ${n(m.stood.max)}s`);
    o.push(`  [M-포기한땅뿐] 고름 줄 ${c.givenUpPick}, 선 줄 ${c.givenUpStand}; M-탐색멈춤 ${c.stopSearch}; M-파서나감 ${c.digOut}(그 줄에 '폭발성 벽' ${c.digOutExplosive}); 폭발성 벽 뺀 선택지 줄 ${c.explosiveLeftOut}; running=travel: 중 REPLAN area=move ${c.replanWhileTravel}; 전투 중 area=move ${c.moveInCombat}(COMBAT MODE ${c.combatModes}번)`);
    o.push(`  SCRIPT dropped ${c.scriptDropped}, DISCARD ${c.scriptDiscard}, MIX ${c.mix}, NOPROGRESS ${c.noprogress}, SCRIPT-BLOCKED ${c.blocked}; 예외 ${m.trouble.exceptions}, 갇힘 ${m.trouble.stuck}, 쓰러짐 ${m.trouble.downs}`);
    o.push(`  SCRIPT prep n=${p.prepScript.n} 중앙 ${n(p.prepScript.median)} 최대 ${n(p.prepScript.max)}ms; PREP work n=${p.prepWork.n} 중앙 ${n(p.prepWork.median)} 최대 ${n(p.prepWork.max)}ms, maxSlice 중앙 ${n(p.prepMaxSlice.median)} 최대 ${n(p.prepMaxSlice.max)}ms`);
    o.push(`  HITCH ${p.hitch}(이 멤버가 든 것 ${p.hitchWithMe}, 최대 ${n(p.hitchMaxMs)}ms); PERF ${r.name} avg 중앙 ${n(p.perfAvgMs)}ms, max 최대 ${n(p.perfMaxMs)}ms; 분석 ${p.analysis ? `${p.analysis.n}번 평균 ${n(p.analysis.avgMs)}ms 최대 ${n(p.analysis.maxMs)}ms (요약 ${p.analysis.lines}줄, model ${kv(p.analysis.model)})` : 'ANALYSIS 줄 없음'}`);
  }
  return o.join('\n');
}

// ---- two sides beside each other: every scene name both have; several runs of a side give the median and the values
const CMP = [
  ['걸린 초', m => m.seconds], ['새로 본 칸', m => m.newCells], ['60초당 새 칸', m => m.newPer60], ['상자 벗어난 초', m => m.boxExitSeconds], ['걸음(칸)', m => m.walk], ['2초 걸음(칸)', m => m.walk2s], ['걸음 효율', m => m.efficiency],
  ['되밟음', m => m.retrace], ['관측 간격 중앙 s', m => m.obsGap.median], ['스크립트 고름', m => m.scriptPicks.all], ['고름 area=move', m => m.scriptPicks.byArea.move || 0],
  ['위쪽 요청', m => m.upper.scriptReplan], ['TRAVEL-ENTER 들어섬', m => m.travelEnter.entries], ['repeat A<->A', m => m.travelEnter.repeatSame], ['step-back-ignored', m => m.travelEnter.stepBack], ['cross-dip-ignored', m => m.travelEnter.crossDip], ['되돌이', m => m.travelEnter.flips],
  ['prep SCRIPT 중앙 ms', m => m.perf.prepScript.median], ['PREP work 최대 ms', m => m.perf.prepWork.max], ['HITCH', m => m.perf.hitch], ['HITCH 이 멤버', m => m.perf.hitchWithMe],
  ['분석 평균 ms', m => m.perf.analysis ? m.perf.analysis.avgMs : null], ['분석 최대 ms', m => m.perf.analysis ? m.perf.analysis.maxMs : null], ['예외', m => m.trouble.exceptions], ['갇힘', m => m.trouble.stuck], ['쓰러짐', m => m.trouble.downs],
];
export function compare(sides, names) {
  const by = sides.map(runs => { const g = new Map(); for (const r of runs) for (const m of r.scenes) { if (!g.has(m.scene)) g.set(m.scene, []); g.get(m.scene).push(m); } return g; });
  const scenes = [...by[0].keys()].filter(k => by.every(g => g.has(k)));
  const o = [`MOVE-METRICS COMPARE ${names.map((nm, i) => `${nm}(${sides[i].map(r => r.label || '?').join(',')})`).join(' | ')}`];
  const cell = (ms, f) => { const v = ms.map(f); const have = v.filter(x => x != null); if (!have.length) return '-'; return v.length === 1 ? String(v[0]) : `${r2(median(have))} [${v.map(n).join(' ')}]`; };
  const result = {};
  for (const sc of scenes) {
    o.push(''); o.push(`[${sc}] ${names.map((nm, i) => `${nm} ${by[i].get(sc).length}판`).join(', ')}${by.some(g => g.get(sc).length > 1) ? ' — 여러 판은 중앙값 [값 전부]' : ''}`);
    o.push(table([['잣대', ...names], ...CMP.map(([label, f]) => [label, ...by.map(g => cell(g.get(sc), f))])]));
    result[sc] = Object.fromEntries(CMP.map(([label, f]) => [label, by.map(g => { const have = g.get(sc).map(f).filter(x => x != null); return have.length ? r2(median(have)) : null; })]));
  }
  const only = by.map((g, i) => [...g.keys()].filter(k => !scenes.includes(k)).map(k => `${names[i]}:${k}`)).flat();
  if (only.length) { o.push(''); o.push(`한쪽에만 있는 장면: ${only.join(' ')}`); }
  return { text: o.join('\n'), result, scenes };
}

// ---- selftest: a small fixed run (a log and a scene file made here), every count known by hand
function selftest() {
  const L = (t, s, who = 'Bot') => `[AIPlayerSpike] t=${t} ${who ? '@' + who + ' ' : ''}${s}`;
  const J = (t, x, z, trail) => JSON.stringify({ j: 'state', a: 'bot', v: 1, rev: 1, ch: [['s:AIMotion.State.lastPos', JSON.stringify([x, 0, z])], ['s:AIMotion.State.lastT', String(t)], ['s:AIMotion.State.trail', JSON.stringify((trail || []).map(p => ({ Item1: p[0], Item2: [p[1], 0, p[2]] })))]] });
  const M = (cells, reset) => JSON.stringify({ j: 'mem', a: 'bot', v: 1, rev: 1, ...(reset ? { reset: true } : {}), ch: cells.map(c => [`AITravel.State.Map|{"X":${c[0]},"Y":${c[1]}}`, c[2] === null ? null : String(c[2])]) });
  const Q = (req, tObs, tSend) => JSON.stringify({ v: 1, id: `bot-${req}-x`, hdr: { agent: 'bot', name: 'Bot', req, rev: 1, tObs, tSend }, W: {} });
  const scene = [
    J(90, 0, 0), M([[0, 0, true], [1, 0, true], [0, 1, false]], true),                      // before the scene: the map known at the start (3)
    JSON.stringify({ j: 'state', a: 'other', v: 1, rev: 1, ch: [['s:AIMotion.State.lastT', '100'], ['s:AIMotion.State.lastPos', '[50,0,50]']] }), M([[9, 9, true]]).replace('"a":"bot"', '"a":"other"'),
    J(100, 0, 0), M([[2, 0, true], [3, 0, false]]), Q(1, 100, 100.1),                       // t=100: 2 new (1 walkable)
    J(104, 4, 0, [[103.8, 3.8, 0]]), M([[4, 0, true], [1, 0, true]]),                        // 1 new (1,0 was known)
    J(110, 10, 0), M([[10, 0, true], [11, 0, true], [12, 0, null]]),                        // 2 new; a forgotten cell is no new one
    J(116, 14, 0), Q(2, 116, 116.2), JSON.stringify({ ev: 'answer', id: 'bot-2-x', ok: true, kind: 'request_plan', key: 'control:plan' }),   // the box is left here (span 14 > 12)
    J(120, 14, 0), J(128, 0, 0),                                                            // walks back over tiles left more than 10 s ago
    J(170, 0, 0), M([[20, 0, true]]),                                                       // 1 new in the second window
    J(175, 60, 60),                                                                         // a teleport: not walked
    J(200, 60, 60), M([[70, 70, true]]),                                                    // after the scene
  ].join('\n');
  const send = (t, n, trig, pre = '') => L(t, `DECISION #${n} SEND${pre} rev=1 trigger='${trig}' goal='탐험' candidates=5 inputChars=10 prep=40.0ms[frames 1] motion=boundary (x) | options=5`);
  const pick = (t, n, rule, tail) => L(t, `DECISION #${n} SCRIPT rule=${rule} pick=[travel_turn travel:area:1:2,3] tier=- why='w${tail.why || ''}' trigger='x' choices=3 similar=0 seed=1 draw=-1 steps=0 excluded=0 hp=1/1 hunger=1 room=1 prev=0 halt=${tail.halt || '-'}${tail.stood ? ` stood=${tail.stood}s` : ''} running=${tail.running || '-'} prep=${tail.prep || '10.0'}ms${tail.area === '' ? '' : ' area=' + (tail.area || 'move')}`);
  const log = [
    L(1, 'SCENES: installed code abc123@move-20261113', ''), L(2, 'SWITCH-FILE move script: ON (movescript.on: the move rules pick the exploration step)', ''),
    L(95, 'DECISION #0 SEND rev=1 trigger=\'before\' goal=\'없음\' candidates=1 inputChars=1 prep=1.0ms[x] motion=boundary (x) | options=1'),
    L(100, 'TEST-ONLY scene begin name=t1 wall=2026-11-13T00:00:00 tick=1', ''),
    send(100.1, 1, '새 목표'), L(100.3, 'DECISION #1 RESULT choice=c1 (통로 탐색 — 남쪽) top=[c1=0.5] confidence=0.5 latency=0.2s tokens=1 cached=0 cost=$0 planner=none APPLY'),
    L(100.3, 'PREP finished: rev=1 frames=3 plans=1 cached=0 work=42.5ms maxSlice=9.50ms trees=0 expanded=0 tiles=1 budgetWaits=0 slowSteps=0 prewarm=0/0/0 prewarmWork=0.0ms unsliced=0'),
    pick(101, 3, 'M-걸어서새곳', { halt: 'Fork', stood: '1.50', running: 'travel:area:1:2,3', prep: '12.0' }),
    L(102, 'TRAVEL-ENTER 1->2 at (3,0) mode=Follow walk-to=(4,0) path-areas=[2]'),
    L(105, 'TRAVEL-ENTER 2->1 at (2,0) mode=Wander walk-to=- path-areas=[none]'),         // a flip (2->1 within 10 s of 1->2) and a Wander
    L(106, 'TRAVEL-ENTER 1->1 at (2,1) mode=Follow step-back-ignored (left 1.0s ago, 1 cell from (2,0))'),
    L(107, 'TRAVEL-ENTER 2->1 at (2,0) mode=Follow walk-to=- path-areas=[none] bounce-ignored (left 1.0s ago, 1 cell from (2,0))'),
    L(108, 'TRAVEL-ENTER repeat 4<->4 x3 new visits in 2.0s; repeat 4<->5 x2 new visits in 1.0s (run end)'),
    pick(109, 4, 'M-포기한땅뿐', { halt: 'Fork', why: " [M-포기한땅뿐: 출구 'e'은(는) 직전에 머문 방(1)으로 돌아가 포기한 땅(1,1) 쪽으로만 이어져 걷지 않음] (M-포기한땅뿐: 30초 뒤 다시 봄)" }),
    pick(110, 5, 'M-파서나감', { why: ' [폭발성 벽을 부수는 길이라 뺀 선택지 2개]', running: 'travel:run:1' }),
    L(110.5, 'SCRIPT-REPLAN #1 (decision #5): 걸어서 갈 새 곳 없음 area=move'), L(110.6, "TEST-ONLY upper off: report 'script_replan' dropped (no upper-model call)"),
    pick(111, 6, 'M-탐색멈춤', { halt: 'Loop' }), L(111.5, 'DECISION #6 SCRIPT DISCARD: stale (left out 5s) area=move'),
    L(112, 'COMBAT MODE #1 enter (build): Caveling 4.0칸: 나를 노림 — combat choices only until 3 s without a threat or a hit'),
    send(113, 7, '전투 중 계속 다시 판단'), L(113.2, 'COMBAT-CHOICE #7 cat=fight kind=fight key=fight:1 running=- tell=no'), pick(113.5, 8, 'M-탐험계속', {}),
    L(114, 'COMBAT MODE #1 exit (tick): 3초 조용함 — no combat threat and no hit for 3 s; choices 1'),
    send(116.2, 2, '곧 끝남: x', ' (prefetch)'), pick(117, 9, 'R6a-보이는대상', { area: '' }), pick(118, 10, 'C1-정확제작', { area: 'craft' }),
    L(119, 'VITALS: DOWN #1 at (0.0,0.0) hunger 1'), L(120, 'ANALYSIS 30s: n=10 avg=2.00ms max=5.00ms model=on | total n=10 avg=2.00ms max=5.00ms'), L(150, 'ANALYSIS 30s: n=30 avg=4.00ms max=9.50ms model=on | total n=40 avg=3.50ms max=9.50ms'),
    L(121, 'HITCH frame 80.0ms: mod 70.0ms, outside the mod 10.0ms | sections: ai:Bot 70.0, body 1.0 | unity dt 16.7ms', ''), L(122, 'HITCH frame 60.0ms: mod 1.0ms | sections: ai:Other 1.0 | unity dt 16.7ms', ''),
    L(130, 'PERF 30s: AIs in world 2; mod per AI [Other 0.10ms avg/9.0ms max, Bot 0.20ms avg/7.5ms max]; hitches >50ms 2', ''),
    L(131, 'DECISION #11 SEND rev=1 trigger=\'x\' goal=\'x\' candidates=1 inputChars=1 prep=1.0ms[x] motion=boundary (x) | options=1', 'Other'),
    'NullReferenceException: Object reference not set', 'Killing player because stuck',
    L(180, 'TEST-ONLY scene end name=t1 wall=2026-11-13T00:01:20 tick=2 dur=80.0', ''),
    L(190, 'TEST-ONLY scene begin name=t2 wall=2026-11-13T00:01:30 tick=3', ''), send(195, 12, '새 목표'),
  ].join('\n');
  const r = metrics(log, Buffer.from(scene), { agent: 'bot', label: 'self' });
  console.log(report(r)); console.log(tsv(r));
  const m = r.scenes[0], t2 = r.scenes[1], e = m.travelEnter, c = m.check, p = m.perf, near = (a, b) => Math.abs(a - b) < 0.11;
  const checks = [
    [r.name === 'Bot' && r.scenes.length === 2 && m.scene === 't1' && m.seconds === 80 && !m.open && t2.open && t2.modelCalls.all === 1, 'scenes cut by the marks (an open one runs to the end)'],
    [r.clock.pairs === 2 && near(r.clock.sendDiffMax, 0) && r.clock.journalPairs === 2 && near(r.clock.journalDiffMax, 0), 'the clocks: SEND t= beside tSend, lastT beside tObs'],
    [r.code.startsWith('abc123@move') && r.switches.length === 1, 'installed code and the switch lines'],
    [m.newCells === 6 && m.newWalkable === 5 && m.newPerWindow.join() === '5,1' && m.newPer60 === 4.5 && r.source.mapCellsAtStart === 3, 'new cells: first seen only, per 60 s window, another member and a forgotten cell not counted'],
    [m.boxExitSeconds === 16 && near(m.walk, 28) && near(m.walk2s, 28) && m.teleports === 1 && near(m.efficiency, 4.67), 'box left at 16 s, 28 tiles walked (the teleport is not walked), efficiency'],
    [m.retrace === 11, 'walked back onto the 11 tiles left more than 10 s before (0..10; 11..13 were left less than 10 s before)'],
    [m.modelCalls.all === 3 && m.modelCalls.prefetch === 1 && m.modelCalls.nonCombatTrigger === 2 && m.modelCalls.outsideCombatMode === 2, 'model calls: all, prefetch, without combat triggers, outside combat mode (another member not counted)'],
    [m.scriptPicks.all === 7 && m.scriptPicks.byArea.move === 5 && m.scriptPicks.byArea.gather === 1 && m.scriptPicks.byArea.craft === 1 && m.scriptPicks.byRule['M-파서나감'] === 1, 'script picks by area (no area= is gather) and rule'],
    [m.upper.scriptReplan === 1 && m.upper.byArea.move === 1 && !('requestPlanAnswers' in m.upper) && m.upper.upperOffDropped === 1, 'only script replans count toward upper requests, even with a historical answer'],
    [m.trouble.exceptions === 1 && m.trouble.stuck === 1 && m.trouble.downs === 1, 'exception, stuck, down'],
    [e.lines === 5 && e.entries === 2 && e.repeatSame === 1 && e.repeatAll === 2 && e.repeatVisits === 5 && e.stepBack === 1 && e.bounce === 1 && e.wander === 1 && e.flips === 1, 'TRAVEL-ENTER: entries, repeat A<->A, step-back-ignored, bounce-ignored, Wander, flips'],
    [m.halt.Fork === 2 && m.halt.Loop === 1 && m.halt['-'] === 4 && m.stood.n === 1 && m.stood.max === 1.5, 'halt= by value, stood='],
    [c.givenUpPick === 1 && c.givenUpStand === 1 && c.stopSearch === 1 && c.digOut === 1 && c.digOutExplosive === 1 && c.explosiveLeftOut === 1 && c.replanWhileTravel === 1 && c.moveInCombat === 1 && c.scriptDiscard === 1, 'check list counts'],
    [p.prepSend.n === 3 && p.prepSend.median === 40 && p.prepScript.n === 7 && p.prepScript.max === 12 && p.prepWork.max === 42.5 && p.prepMaxSlice.max === 9.5, 'prep= of SEND and SCRIPT lines, PREP finished'],
    [p.hitch === 2 && p.hitchWithMe === 1 && p.hitchMaxMs === 80 && p.perfAvgMs === 0.2 && p.perfMaxMs === 7.5, 'HITCH (with this member) and PERF'],
    [p.analysis && p.analysis.n === 40 && p.analysis.avgMs === 3.5 && p.analysis.maxMs === 9.5 && t2.perf.analysis === null, 'ANALYSIS summary lines (none without the switch)'],
    [m.first === 'SCRIPT M-걸어서새곳 [travel_turn travel:area:1:2,3]', 'the first pick'],
  ];
  // Same run on the current journal format, without any request headers or answers.
  const journals = scene.split('\n').filter(line => line.startsWith('{"j":')).join('\n');
  const current = log.split('\n').filter(line => !/ (SEND|RESULT|COMBAT-CHOICE) /.test(line)).join('\n')
    .replace('combat choices only until', 'combat mode active until').replace('; choices 1', '');
  const jr = metrics(current, zlib.gzipSync(journals), { agent: 'bot' });
  const jm = jr.scenes[0];
  checks.push([jr.name === 'Bot' && jr.clock.pairs === 0 && jr.clock.journalPairs === 0
    && jr.clock.sendDiffMax === null && jr.clock.journalDiffMax === null && report(jr).includes('시계 대조 불가')
    && jm.modelCalls.all === 0 && jm.check.combatChoices === 0 && jm.first === m.first
    && jm.walk === m.walk && jm.walk2s === m.walk2s && jm.newCells === m.newCells && jm.newWalkable === m.newWalkable
    && jm.observations === m.observations && jm.retrace === m.retrace && jm.scriptPicks.all === m.scriptPicks.all
    && jm.upper.scriptReplan === 1 && jm.upper.byArea.move === 1 && jm.perf.hitchWithMe === 1 && jm.trouble.downs === 1,
    'state and memory journals alone preserve motion and script statistics without a clock comparison']);
  const gpt = metrics(current.replaceAll('@Bot ', '@ChatGPT '), Buffer.from(journals.replaceAll('"a":"bot"', '"a":"gpt"')), { agent: 'gpt' });
  checks.push([gpt.name === 'ChatGPT' && gpt.scenes[0].scriptPicks.all === 7 && gpt.scenes[0].newCells === 6
    && gpt.scenes[0].walk === m.walk, 'journal member id gpt matches Player.log @ChatGPT without request headers']);
  // 실기 1 D1 (5d38d788): the same run with a corner of the room beside stepped on while crossing — counted apart, not an entry, no flip
  const dipLine = L(107.5, 'TRAVEL-ENTER 1->3 at (2,-1) mode=Cross cross-dip-ignored (crossing to (2,-3), 0.3s and 1 cell from (2,0))');
  const ed = metrics(log.replace(L(108, 'TRAVEL-ENTER repeat'), dipLine + '\n' + L(108, 'TRAVEL-ENTER repeat')), Buffer.from(scene), { agent: 'bot', label: 'self' }).scenes[0].travelEnter;
  checks.push([e.crossDip === 0 && ed.lines === 6 && ed.crossDip === 1 && ed.entries === 2 && ed.flips === 1 && ed.wander === 1 && ed.stepBack === 1 && ed.bounce === 1, 'TRAVEL-ENTER: cross-dip-ignored (실기 1 D1) counted apart — not an entry, no flip']);
  const b = JSON.parse(JSON.stringify(r)); b.label = 'self2'; b.scenes[0].newCells = 10; b.scenes[0].boxExitSeconds = null;
  const cmp = compare([[r, b], [b]], ['끈', '이동']); console.log(cmp.text);
  checks.push([cmp.scenes.join() === 't1,t2' && cmp.result.t1['새로 본 칸'].join() === '8,10' && cmp.result.t1['상자 벗어난 초'].join() === '16,' && cmp.text.includes('8 [6 10]'), 'compare: the median of several runs beside the other side, a missing value left out']);
  let bad = 0; for (const [ok, what] of checks) { console.log(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) bad++; }
  console.log(bad === 0 ? `MOVE-METRICS SELFTEST OK (${checks.length} checks)` : `MOVE-METRICS SELFTEST FAILED (${bad})`);
  process.exit(bad === 0 ? 0 : 1);
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const a = process.argv.slice(2), usage = 'usage: node Tools/move-metrics.mjs <Player.log> <scenes.jsonl[.gz]> [--agent gemini] [--scene <name>]… [--label <판>] [--json <out.json>] [--tsv] [--trk <dir>]\n       node Tools/move-metrics.mjs --compare <a.json[,a2.json…]> <b.json[,…]> [--names 끈,이동] | selftest';
  if (a[0] === 'selftest') selftest();
  else if (a[0] === '--compare') {
    const files = [], opt = { names: null };
    for (let i = 1; i < a.length; i++) { if (a[i] === '--names') opt.names = a[++i].split(','); else files.push(a[i]); }
    if (files.length < 2) { console.error(usage); process.exit(2); }
    const sides = files.map(f => f.split(',').map(x => JSON.parse(fs.readFileSync(x, 'utf8'))));
    console.log(compare(sides, opt.names && opt.names.length === sides.length ? opt.names : sides.map((s, i) => s[0].label || String.fromCharCode(65 + i))).text);
  } else {
    const files = [], opt = { scenes: [] }; let json = null, asTsv = false;
    for (let i = 0; i < a.length; i++) {
      if (a[i] === '--agent') opt.agent = a[++i]; else if (a[i] === '--scene') opt.scenes.push(a[++i]); else if (a[i] === '--label') opt.label = a[++i]; else if (a[i] === '--json') json = a[++i];
      else if (a[i] === '--tsv') asTsv = true; else if (a[i] === '--trk') opt.trk = a[++i]; else files.push(a[i]);
    }
    if (files.length !== 2) { console.error(usage); process.exit(2); }
    const r = metrics(fs.readFileSync(files[0], 'utf8'), fs.readFileSync(files[1]), opt);
    r.files = { log: files[0], scenes: files[1] };
    console.log(asTsv ? tsv(r) : report(r));
    if (json) fs.writeFileSync(json, JSON.stringify(r, null, 1));
  }
}
