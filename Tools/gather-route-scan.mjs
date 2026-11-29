// gather-route-scan.mjs — how wasteful the gather script's order of targets was, counted from a Player.log
// (채집 동선 2026-11-11; user play 1: "뻔히 보이는 광석 안캐고 다른데 가서 캔 다음 다시 와서 캐는 광경이 자주 보이네").
//   node Tools/gather-route-scan.mjs <Player.log> [--who <name>] [--from <decision#>] [--to <decision#>] [--list]
//   node Tools/gather-route-scan.mjs selftest
// It reads only the lines the mod writes: "DECISION #n SCRIPT rule=… pick=[kind key] … running=…", "SKILL … START at (x,y)",
// "SKILL … DONE|FAILED|CANCELLED after … start=(x,y) end=(x,y)". Per character:
//   picks        script picks of a gather target (rules R6a / R6b / R6-하던채집재개)
//   갈아탐       a new target picked while the script's own target still ran (stops on the way, rule 가는길에들름, counted apart)
//   다시 고름    a target picked again after it was started, not finished (failed / cancelled), and another target was
//                picked in between ("버렸다가 돌아옴")
//   되돌아옴     a target picked from more than FAR tiles away although the body had been within NEAR tiles of it before
//                (it was beside it, left, and walked back)
//   기억한 대상 왕복  remembered targets picked in the order A, B, A
//   moved        the sum of |end - start| of every action that ended while the script decided (straight per action: a
//                lower bound of the tiles walked)
// The numbers are for comparing two runs of the same kind of scene; --list prints each event with its decision number.
import fs from 'fs';

const NEAR = 6, FAR = 12;
const targetRule = r => r.startsWith('R6a-') || r.startsWith('R6b-') || r === 'R6-하던채집재개';
export function keyTile(key) {
  if (!key) return null;
  const k = key.split('|')[0], c = k.lastIndexOf(':'); if (c < 0) return null;
  const m = /^(-?\d+),(-?\d+)$/.exec(k.slice(c + 1)); return m ? [Number(m[1]), Number(m[2])] : null;
}
const dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);

export function scan(text, opt = {}) {
  const who = new Map();
  const get = n => { if (!who.has(n)) who.set(n, { name: n, picks: 0, byRule: {}, switches: 0, detours: 0, repicks: 0, returns: 0, pingpong: 0, moved: 0, actions: 0, events: [], pos: null, been: [], started: new Map(), lastScript: false, order: [], rem: [], inRange: false }); return who.get(n); };
  for (const line of text.split(/\r?\n/)) {
    const h = /t=([\d.]+) @(\S+) (.*)$/.exec(line); if (!h) continue;
    const t = Number(h[1]), w = get(h[2]), rest = h[3];
    if (opt.who && h[2] !== opt.who) continue;
    let m;
    if ((m = /^DECISION #(\d+) (\S+)/.exec(rest))) {
      const n = Number(m[1]);
      w.inRange = (opt.from == null || n >= opt.from) && (opt.to == null || n <= opt.to);
      if (m[2] !== 'SCRIPT') { if (m[2] === 'SEND') w.lastScript = false; continue; }
      const d = /^DECISION #\d+ SCRIPT rule=(\S+) pick=\[(\S+) ?([^\]]*)\] tier=(\S+).* running=(\S+)/.exec(rest); if (!d) continue;
      w.lastScript = true;
      if (!w.inRange) continue;
      const [, rule, kind, key, tier, running] = d;
      w.byRule[rule] = (w.byRule[rule] || 0) + 1;
      if (!targetRule(rule) || kind === 'continue') continue;
      const tile = keyTile(key); if (!tile) continue;
      const id = tile.join(',');
      w.picks++;
      const runTile = running !== '-' ? keyTile(running) : null;
      if (runTile && runTile.join(',') !== id && /^(dig|mine|gather|root|break|goto):/.test(running)) {
        if (rule.includes('가는길에들름')) { w.detours++; w.events.push(`#${n} t=${t} 가는 길에 들름: ${running} → ${key}`); }
        else { w.switches++; w.events.push(`#${n} t=${t} 갈아탐: ${running} → ${key} (${rule})`); }
      }
      const last = w.order.length ? w.order[w.order.length - 1] : null;
      const st = w.started.get(id);
      if (st && !st.finished && last !== id && w.order.slice(st.at).some(x => x !== id)) { w.repicks++; w.events.push(`#${n} t=${t} 다시 고름: ${key} (#${st.n}에 시작했다가 끝내지 못하고 다른 대상을 고른 뒤)`); }
      if (w.pos && dist(w.pos, tile) > FAR) {
        const b = w.been.find(p => dist(p.pos, tile) <= NEAR);
        if (b) { w.returns++; w.events.push(`#${n} t=${t} 되돌아옴: ${key} — 지금 ${dist(w.pos, tile).toFixed(1)}칸 떨어져 있는데 t=${b.t}에는 ${dist(b.pos, tile).toFixed(1)}칸 옆에 있었음`); }
      }
      if (tier === 'remembered') {
        const r = w.rem;
        if (r.length >= 2 && r[r.length - 1] !== id && r[r.length - 2] === id) { w.pingpong++; w.events.push(`#${n} t=${t} 기억한 대상 왕복: ${r[r.length - 2]} → ${r[r.length - 1]} → ${id}`); }
        if (r[r.length - 1] !== id) r.push(id);
      }
      if (last !== id) w.order.push(id);
      if (!st || st.finished) w.started.set(id, { n, at: w.order.length - 1, finished: false });
      continue;
    }
    if ((m = /^SKILL .*? START at \((-?[\d.]+),(-?[\d.]+)\)/.exec(rest))) { w.pos = [Number(m[1]), Number(m[2])]; if (w.inRange) w.been.push({ t, pos: w.pos }); continue; }
    if ((m = /^SKILL (.+?) (DONE|FAILED|CANCELLED) after .*?start=\((-?[\d.]+),(-?[\d.]+)\) end=\((-?[\d.]+),(-?[\d.]+)\)/.exec(rest))) {
      const s = [Number(m[3]), Number(m[4])], e = [Number(m[5]), Number(m[6])];
      w.pos = e;
      if (w.lastScript && w.inRange) { w.moved += dist(s, e); w.actions++; w.been.push({ t, pos: e }); }
      if (m[2] === 'DONE') { const tg = /target=[^\[\]]*?\((-?\d+),(-?\d+)\)/.exec(rest) || /벽 \((-?\d+),(-?\d+)\) 부숨/.exec(rest); if (tg) { const st = w.started.get(`${tg[1]},${tg[2]}`); if (st) st.finished = true; } }
      continue;
    }
    if ((m = / pos=\((-?[\d.]+),(-?[\d.]+)\)/.exec(rest))) { w.pos = [Number(m[1]), Number(m[2])]; continue; }   // a running walk / swing says where the body is
    if ((m = /^MEMORY: ore at \((-?\d+),(-?\d+)\) seen gone/.exec(rest))) { const st = w.started.get(`${m[1]},${m[2]}`); if (st) st.finished = true; }
  }
  return [...who.values()].filter(w => w.picks > 0 || w.actions > 0);
}

export function report(rows, list) {
  const out = [];
  for (const w of rows) {
    out.push(`@${w.name}: target picks ${w.picks}, 갈아탐 ${w.switches}, 가는 길에 들름 ${w.detours}, 다시 고름 ${w.repicks}, 되돌아옴 ${w.returns}, 기억한 대상 왕복 ${w.pingpong}, moved ${w.moved.toFixed(1)} tiles in ${w.actions} actions`);
    out.push('  rules: ' + Object.entries(w.byRule).sort().map(([k, v]) => `${k} ${v}`).join(', '));
    if (list) for (const e of w.events) out.push('  ' + e);
  }
  return out.join('\n');
}

function selftest() {
  const L = (t, s) => `[AIPlayerSpike] t=${t} @Bot ${s}`;
  const pick = (t, n, rule, key, tier, running = '-') => L(t, `DECISION #${n} SCRIPT rule=${rule} pick=[dig ${key}] tier=${tier} why='x' trigger='y' choices=3 similar=1 seed=1 draw=-1 steps=0 fails=0 excluded=0 hp=1/1 hunger=1 have=0 running=${running} prep=1.0ms`);
  const end = (t, how, s, e, tg) => L(t, `SKILL 파들어가기 ${how} after 1.0s: reason='r' start=(${s}) end=(${e}) facts=[target=기억한 광석 CopperOre (${tg}) wall=True]`);
  const log = [
    L(0, 'SKILL 걷기 START at (0.00,0.00)'),
    pick(1, 1, 'R6b-기억한대상', 'dig:20,0', 'remembered'),
    L(1, 'SKILL 파들어가기 START at (0.00,0.00)'),
    pick(3, 2, 'R6a-보이는대상', 'dig:18,2', 'visible', 'dig:20,0'),            // 갈아탐 (the body is at 17,0: beside 20,0)
    end(3, 'CANCELLED', '0.00,0.00', '17.00,0.00', '20,0'),
    L(3, 'SKILL 파들어가기 START at (17.00,0.00)'),
    end(5, 'DONE', '17.00,0.00', '18.00,1.00', '18,2'),
    pick(5, 3, 'R6b-기억한대상', 'dig:-10,0', 'remembered'),                     // leaves 20,0 behind
    L(5, 'SKILL 파들어가기 START at (18.00,1.00)'),
    end(9, 'DONE', '18.00,1.00', '-9.00,0.00', '-10,0'),
    pick(9, 4, 'R6b-기억한대상', 'dig:20,0', 'remembered'),                      // 다시 고름 + 되돌아옴 + 왕복
    L(9, 'SKILL 파들어가기 START at (-9.00,0.00)'),
    end(14, 'DONE', '-9.00,0.00', '19.00,0.00', '20,0'),
    pick(14, 5, 'R6a-가는길에들름', 'dig:22,0', 'visible', 'dig:40,0'),
  ].join('\n');
  const [w] = scan(log);
  const ok = w.picks === 5 && w.switches === 1 && w.detours === 1 && w.repicks === 1 && w.returns === 1 && w.pingpong === 1 && Math.abs(w.moved - (17 + Math.hypot(1, 1) + Math.hypot(27, 1) + 28)) < 0.01
    && keyTile('gather:mine:-37,7|mine:-37,8').join() === '-37,7' && keyTile('break:123') === null && scan(log, { from: 3, to: 3 })[0].picks === 1;
  console.log(report([w], true));
  console.log(ok ? 'ROUTE-SCAN SELFTEST OK' : 'ROUTE-SCAN SELFTEST FAILED');
  process.exit(ok ? 0 : 1);
}

if (process.argv[1] && import.meta.url.endsWith(process.argv[1].replace(/\\/g, '/').split('/').pop())) {
  const a = process.argv.slice(2);
  if (a[0] === 'selftest') selftest();
  else if (!a[0]) { console.log('usage: node Tools/gather-route-scan.mjs <Player.log> [--who <name>] [--from <decision#>] [--to <decision#>] [--list] | selftest'); process.exit(2); }
  else {
    const opt = {}; let list = false;
    for (let i = 1; i < a.length; i++) { if (a[i] === '--who') opt.who = a[++i]; else if (a[i] === '--from') opt.from = Number(a[++i]); else if (a[i] === '--to') opt.to = Number(a[++i]); else if (a[i] === '--list') list = true; }
    console.log(report(scan(fs.readFileSync(a[0], 'utf8'), opt), list));
  }
}
