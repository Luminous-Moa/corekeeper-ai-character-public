#!/usr/bin/env node
// noprogress-scan.mjs — 장면 기록에서 '진척 없는 반복' 구간을 집계한다 (반복오류 2026-11-11).
//
// 사용법: node Tools/noprogress-scan.mjs <scenes-….jsonl.gz | scenes-….jsonl> [--fixture <out.tsv>] [--quiet]
//   장면 기록(AIPlayers/scenes/<world>/scenes-*.jsonl.gz, 풀린 .jsonl도 됨)을 읽어 ① 목표 구간별 위치 범위·가방 변화·
//   선택 종류, ② 같은 꼴(키의 숫자를 지운 꼴) 답이 이어진 구간, ③ 두 답이 번갈아 나온 구간, ④ 기술 종료 통계와
//   즉시(0.6초 안) Done/Cancelled 수·'벽 0개' Done, ⑤ 위쪽 호출, ⑥ 무진척 감시 판정(모드의 Core/AINoProgress.cs와 같은
//   규칙·수치: 최근 20초/결정 12개, 같은 꼴 8번 또는 2~3꼴 번갈음, 위치 12칸 안, 가방·목표·새로 본 칸 변화 없음)과 그 판정에서 나갈 위쪽 보고 횟수·시각, 파서 나가는 길을 내는 결정 수를
//   낸다. 실기 뒤 그 판의 기록 파일 하나를 주면 되고, 끝 줄 '무진척 판정 N구간, 합 S초'가 그 판의 요약이다.
//   --fixture는 core-tests NP가 다시 돌리는 결정 표(시각·위치·목표·선택·가방·본 칸)를 쓴다. --quiet는 ⑥만 낸다.
//   도구·장비는 내구도가 수량 자리에 있어 이름(Pick·Sword·Armor 등)으로 가려 1개로 센다(모드는 게임 자료로 가림).
import fs from 'fs';
import zlib from 'zlib';

const args = process.argv.slice(2);
const fixtureAt = args.indexOf('--fixture');
const fixtureOut = fixtureAt >= 0 ? args[fixtureAt + 1] : null;
const quiet = args.includes('--quiet');
const input = args.filter((a, i) => !a.startsWith('--') && i !== fixtureAt + 1 - (fixtureAt < 0 ? args.length + 2 : 0))[0];
if (!input || (fixtureAt >= 0 && !fixtureOut)) {
  console.error('usage: node Tools/noprogress-scan.mjs <scenes.jsonl[.gz]> [--fixture <out.tsv>] [--quiet]'); process.exit(2);
}
let raw = fs.readFileSync(input);
if (raw[0] === 0x1f && raw[1] === 0x8b) raw = zlib.gunzipSync(raw);

// ---- the rule of Core/AINoProgress.cs (keep the two in step; core-tests NP replays the fixture this file writes)
const NP = { WindowSeconds: 20, MinDecisions: 12, SameCount: 8, AltEach: 3, MaxShapes: 3, BoxTiles: 12, SharePercent: 80 };
function shape(kind, key) {
  let k = key || '';
  if (k === '') return kind || '';
  const bar = k.indexOf('|'); const cut = bar >= 0;
  if (cut) k = k.slice(0, bar);
  k = k.replace(/-?\d+/g, '#');
  if (cut) k += '|…';
  return k.length > 60 ? k.slice(0, 60) : k;
}
const counted = (kind, key) => !!kind && !kind.includes('wait') && !(kind === 'continue' && (key || '').split(':')[0].includes('wait')) && kind !== 'life_nav' && kind !== 'inventory_menu' && kind !== 'expedition_nav';
const moveGoal = k => k === 'Explore' || k === 'Goto' || k === 'Home';
const REPORT_GAP = 120;   // AINoProgress.ReportGapSeconds
const NONSTACK = /Pick|Sword|Armor|Lantern|Helm|Shovel|Hoe|Bow|Ring|Necklace|Can$|Shield|Bag$|Slingshot|Gun/;
function goalKind(text) {
  if (!text) return 'None';
  if (/^탐험/.test(text)) return 'Explore';
  if (/따라/.test(text)) return 'Follow';
  if (/보관/.test(text)) return 'Store';
  if (/놓기/.test(text)) return 'Place';
  if (/자동 가공/.test(text)) return 'Smelt';
  if (/기지로 돌아가기/.test(text)) return 'Home';
  if (/\(으\)로 가기/.test(text)) return 'Goto';
  if (/모으기/.test(text)) return 'Gather';
  if (/만들기/.test(text)) return 'Craft';
  if (/내려놓/.test(text)) return 'Drop';
  if (/건네/.test(text)) return 'Give';
  if (/요리/.test(text)) return 'Cook';
  if (/밭|농사/.test(text)) return 'Farm';
  return 'Other';
}
const putAway = k => k === 'Store' || k === 'Drop' || k === 'Give';
const lossCounts = k => putAway(k) || k === 'Place' || k === 'Smelt' || k === 'Cook' || k === 'Farm';
const watched = k => k !== 'None' && k !== 'Follow';
function bagProgress(before, after, kind, item, lastKind) {
  if (!before || !after) return '';
  if (!putAway(kind)) for (const k of Object.keys(after)) if (after[k] > (before[k] || 0)) return `가방 ${k} +${after[k] - (before[k] || 0)}`;
  if (!lossCounts(kind)) return '';
  for (const k of Object.keys(before)) {
    const a = after[k] || 0; if (a >= before[k]) continue;
    if (item) { if (k === item) return `가방 ${k} -${before[k] - a}`; }
    else if (lastKind !== 'eat') return `가방 ${k} -${before[k] - a}`;
  }
  return '';
}

// ---- read the scenes
const rows = [], ends = [], uppers = []; let last = null, seen = 0;
const goalId = t => (t || '').split(' — 이 단계')[0];
for (const l of raw.toString('utf8').split('\n')) {
  if (!l) continue;
  if (l.startsWith('{"v":{"scene"')) {
    const o = JSON.parse(l); const p = JSON.parse(o.W.obs['w.me.pos']);
    const bag = {};
    for (const b of JSON.parse(o.W.obs['w.bag'] || '[]')) bag[b[1]] = (bag[b[1]] || 0) + (NONSTACK.test(b[1]) ? 1 : b[3]);
    const goal = (o.legacy.input.match(/목표: ([^\n]*)/) || [])[1] || '';
    const fr = v => Math.fround(+(+v).toFixed(2));   // the fixture's two decimals as a float, as the mod's watch holds them
    last = { n: +o.id.split('-')[1], t: fr(o.hdr.tObs), x: fr(p[0]), y: fr(p[2]), goal, gid: goalId(goal), bagRaw: o.W.obs['w.bag'], bag, seen, nch: o.legacy.choices.length };
    rows.push(last);
  } else if (l.startsWith('{"ev":"answer"')) {
    const o = JSON.parse(l); const r = rows.find(x => x.n === +o.id.split('-')[1]);
    if (r) { r.kind = o.kind; r.key = o.key; r.ok = o.ok; r.conf = o.confidence; }
  } else if (l.startsWith('{"ev":"apply"')) {
    const o = JSON.parse(l); const r = rows.find(x => x.n === +o.id.split('-')[1]); if (r) r.apply = o.outcome;
  } else if (l.startsWith('{"ev":"skill_end"')) {
    const o = JSON.parse(l); ends.push({ t: last?.t, name: o.name, key: o.key || '', status: o.status, sec: +o.seconds, reason: o.reason || '' });
  } else if (l.startsWith('{"ev":"upper"')) {
    const o = JSON.parse(l); uppers.push({ t: last?.t, ...o });
  } else if (l.startsWith('{"j":"mem"')) {
    const o = JSON.parse(l); for (const c of o.ch) if (c[0].startsWith('AIMemory.State._seen') && c[1] === '1') seen++;
  }
}
if (rows.length === 0) { console.error('no scenes in ' + input); process.exit(1); }
let rev = 0; for (let i = 0; i < rows.length; i++) { if (i > 0 && rows[i].gid !== rows[i - 1].gid) rev++; rows[i].rev = rev; rows[i].gk = goalKind(rows[i].goal); rows[i].item = (rows[i].gid.match(/[A-Z][A-Za-z]+/) || [''])[0]; if (rows[i].gk === 'Explore' || rows[i].gk === 'Home') rows[i].item = ''; }

// ---- the watch (NoProgressWatch.Note / Verdict)
function watch(rows) {
  let win = [], has = false, gRev = 0, gSeen = -1, gBag = null, lastKind = '';
  const out = []; out.reports = []; out.digOut = 0; let cur = null; let reportedAt = -9999;
  for (const r of rows) {
    if (r.kind === undefined) continue;   // no usable answer
    let why = '';
    if (!watched(r.gk)) why = '감시하지 않는 목표';
    else if (has) {
      if (r.rev !== gRev) why = '목표 바뀜';
      else if (r.seen > gSeen) why = `새로 본 칸 +${r.seen - gSeen}`;
      else why = bagProgress(gBag, r.bag, r.gk, r.item, lastKind);
    }
    has = true; gRev = r.rev; gSeen = r.seen; gBag = r.bag;
    if (why !== '') { win = []; if (why === '목표 바뀜') reportedAt = -9999; if (cur) { cur.t1 = cur.lastT; cur.end = why; cur = null; } }
    if (watched(r.gk) && counted(r.kind, r.key)) win.push({ t: r.t, x: r.x, y: r.y, shape: shape(r.kind, r.key) });
    lastKind = r.kind || '';
    const v = verdict(win);
    if (v.stalled && r.t - reportedAt >= REPORT_GAP) { reportedAt = r.t; out.reports.push(r.t); }
    if (v.stalled && (moveGoal(r.gk) || v.shapes.every(([k]) => k.startsWith('travel:')))) out.digOut++;
    if (v.stalled) { if (!cur) { cur = { t0: r.t, since: win[0].t, goal: r.gid, v, n: 0 }; out.push(cur); } cur.lastT = r.t; cur.n++; cur.vLast = v; }
    else if (cur) { cur.t1 = cur.lastT; cur.end = '판정 풀림(꼴·범위)'; cur = null; }
  }
  if (cur) { cur.t1 = cur.lastT; cur.end = '기록 끝'; }
  return out;
}
function verdict(win) {
  const v = { stalled: false }; const n = win.length;
  if (n < NP.SameCount) return v;
  const lastE = win[n - 1];
  if (n < NP.MinDecisions && lastE.t - win[0].t < NP.WindowSeconds) return v;
  let from = n - 1; while (from > 0 && lastE.t - win[from - 1].t <= NP.WindowSeconds) from--;
  if (n - from < NP.MinDecisions) from = Math.max(0, n - NP.MinDecisions);
  const m = n - from; if (m < NP.SameCount) return v;
  const counts = new Map(); let minX = Infinity, maxX = -Infinity, minY = Infinity, maxY = -Infinity;
  for (let i = from; i < n; i++) { const e = win[i]; counts.set(e.shape, (counts.get(e.shape) || 0) + 1); minX = Math.min(minX, e.x); maxX = Math.max(maxX, e.x); minY = Math.min(minY, e.y); maxY = Math.max(maxY, e.y); }
  const top = [...counts].sort((a, b) => a[1] !== b[1] ? b[1] - a[1] : (a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0));
  Object.assign(v, { seconds: lastE.t - win[from].t, decisions: m, minX, maxX, minY, maxY });
  if (Math.max(maxX - minX, maxY - minY) > NP.BoxTiles) return v;
  let take = 0, sum = 0;
  if (top[0][1] >= NP.SameCount && top[0][1] * 100 >= NP.SharePercent * m) take = 1;
  else for (let i = 0; i < top.length && i < NP.MaxShapes && top[i][1] >= NP.AltEach; i++) {
    sum += top[i][1];
    if (i >= 1 && sum >= NP.SameCount && sum * 100 >= NP.SharePercent * m) { take = i + 1; break; }
  }
  if (take === 0) return v;
  v.stalled = true; v.shapes = top.slice(0, take);
  return v;
}

const f0 = v => v.toFixed(0);
if (!quiet) {
  console.log(`결정 ${rows.length}개, 시간 ${f0(rows[0].t)}~${f0(rows.at(-1).t)}초 (${input})`);
  // 1) goal segments
  const segs = []; for (const r of rows) { const s = segs.at(-1); if (s && s.gid === r.gid) { s.t1 = r.t; s.rows.push(r); } else segs.push({ gid: r.gid, t0: r.t, t1: r.t, rows: [r] }); }
  console.log('\n== ① 목표 구간(30초 이상 또는 결정 30개 이상)');
  for (const s of segs) {
    const d = s.t1 - s.t0, n = s.rows.length; if (d < 30 && n < 30) continue;
    const xs = s.rows.map(r => r.x), ys = s.rows.map(r => r.y);
    const cells = new Set(s.rows.map(r => Math.round(r.x) + ',' + Math.round(r.y))).size;
    const kinds = {}; for (const r of s.rows) kinds[r.kind] = (kinds[r.kind] || 0) + 1;
    let bagChg = 0; for (let i = 1; i < s.rows.length; i++) if (s.rows[i].bagRaw !== s.rows[i - 1].bagRaw) bagChg++;
    console.log(`${f0(s.t0)}~${f0(s.t1)} (${f0(d)}초, 결정 ${n}) ${s.gid.slice(0, 60)} | 서 본 칸 ${cells}, 범위 x${f0(Math.min(...xs))}~${f0(Math.max(...xs))} y${f0(Math.min(...ys))}~${f0(Math.max(...ys))}, 가방 변화 ${bagChg}번, 새로 본 칸(4x4) +${s.rows.at(-1).seen - s.rows[0].seen} | ${JSON.stringify(kinds)}`);
  }
  // 2) runs of one shape
  const sh = r => shape(r.kind, r.key);
  console.log('\n== ② 같은 꼴 답이 8번 이상 이어진 구간');
  let i = 0;
  while (i < rows.length) {
    let j = i; const k = sh(rows[i]); while (j + 1 < rows.length && sh(rows[j + 1]) === k) j++;
    if (j - i + 1 >= 8) { const sl = rows.slice(i, j + 1); console.log(`${f0(rows[i].t)}~${f0(rows[j].t)} ×${j - i + 1} ${k} | 칸 ${new Set(sl.map(r => Math.round(r.x) + ',' + Math.round(r.y))).size}, 가방 변화 ${new Set(sl.map(r => r.bagRaw)).size - 1} | 목표 ${rows[i].gid.slice(0, 40)}`); }
    i = j + 1;
  }
  // 3) two shapes in turn
  console.log('\n== ③ 두 답 번갈아(ABAB) 10번 이상');
  i = 0;
  while (i + 3 < rows.length) {
    const a = sh(rows[i]), b = sh(rows[i + 1]); if (a === b) { i++; continue; }
    let j = i + 2; while (j < rows.length && sh(rows[j]) === ((j - i) % 2 ? b : a)) j++;
    if (j - i >= 10) { const sl = rows.slice(i, j); console.log(`${f0(rows[i].t)}~${f0(rows[j - 1].t)} ×${j - i} [${a}] ↔ [${b}] | 칸 ${new Set(sl.map(r => Math.round(r.x) + ',' + Math.round(r.y))).size}, 가방 변화 ${new Set(sl.map(r => r.bagRaw)).size - 1}`); i = j; } else i++;
  }
  // 4) skill ends
  console.log('\n== ④ 기술 종료 통계 (즉시 = 0.6초 안)');
  const es = {}; for (const e of ends) { const k = e.name + ' ' + e.status; es[k] = es[k] || { n: 0, quick: 0, sec: 0 }; es[k].n++; es[k].sec += e.sec; if (e.sec < 0.6) es[k].quick++; }
  for (const [k, v] of Object.entries(es).sort((a, b) => b[1].n - a[1].n)) console.log(`${k}: ${v.n}번 (즉시 ${v.quick}), 합 ${f0(v.sec)}초`);
  const quickKeys = {}; for (const e of ends) if (e.sec < 0.6 && (e.status === 'Done' || e.status === 'Cancelled')) { const k = `${e.name} ${e.status} ${shape('', e.key)}`; quickKeys[k] = (quickKeys[k] || 0) + 1; }
  console.log('즉시 Done/Cancelled 5번 이상인 꼴: ' + (Object.entries(quickKeys).filter(([, n]) => n >= 5).sort((a, b) => b[1] - a[1]).map(([k, n]) => `${k} ×${n}`).join(' | ') || '없음'));
  const zero = {}; for (const e of ends) if (e.status === 'Done' && /벽 0개 뚫음/.test(e.reason) && /가방 변화 없음/.test(e.reason)) zero[e.key] = (zero[e.key] || 0) + 1;
  console.log("Done인데 성과 0('벽 0개 뚫음 · 가방 변화 없음'): " + (Object.entries(zero).map(([k, n]) => `${k} ×${n}`).join(' | ') || '없음'));
  console.log('Failed: ' + (ends.filter(e => e.status === 'Failed').map(e => `${f0(e.t ?? 0)}초 ${e.name}[${e.key.slice(0, 30)}] ${e.reason.slice(0, 80)}`).join(' || ') || '없음'));
  const disc = rows.filter(r => r.apply === 'Discard').length;
  console.log(`버린 답(Discard) ${disc}번, 답 실패 ${rows.filter(r => r.ok === false).length}번, 확신 0.4 미만 ${rows.filter(r => r.conf < 0.4).length}/${rows.length}`);
  // 5) upper calls
  console.log('\n== ⑤ 위쪽 호출');
  for (const u of uppers) console.log(`${f0(u.t ?? 0)}초 #${u.report} ${u.trigger} ${u.decision} ${u.step || ''} ${u.reject ? 'reject=' + u.reject : ''} ${f0(+u.secs)}초`);
}
// 6) the watch
const stalls = watch(rows);
console.log(`\n== ⑥ 무진척 감시 판정 (최근 ${NP.WindowSeconds}초/결정 ${NP.MinDecisions}개, 같은 꼴 ${NP.SameCount}번 또는 번갈음, 위치 ${NP.BoxTiles}칸 안)`);
let total = 0;
for (const s of stalls) {
  const v = s.vLast;
  console.log(`${f0(s.since)}초부터 → ${f0(s.t0)}초에 걸림 ~ ${f0(s.t1)}초 (끝: ${s.end}) | 걸린 결정 ${s.n}개 | ${v.shapes.map(([k, c]) => `'${k}' ${c}번`).join(' ↔ ')} / 결정 ${v.decisions}개 ${f0(v.seconds)}초 | 위치 x${f0(v.minX)}~${f0(v.maxX)} y${f0(v.minY)}~${f0(v.maxY)} | 목표 ${s.goal.slice(0, 50)}`);
}
{ let end = -Infinity; for (const s of [...stalls].sort((a, b) => a.since - b.since)) { const a = Math.max(s.since, end); if (s.t1 > a) total += s.t1 - a; end = Math.max(end, s.t1); } }
console.log(`위쪽 보고 ${stalls.reports.length}번(간격 ${REPORT_GAP}초, 목표가 바뀌면 새로): ${stalls.reports.map(f0).join(' ')}초 | 파서 나가는 길을 내는 결정 ${stalls.digOut}개`);
console.log(`무진척 판정 ${stalls.length}구간, 합 ${f0(total)}초(겹침 뺌) (기록 ${f0(rows.at(-1).t - rows[0].t)}초 가운데)`);

// the key up to its first '|' (the shape reads no further)
function fixKey(key) { const k = key || ''; const bar = k.indexOf('|'); return bar >= 0 ? k.slice(0, bar + 1) : k; }
if (fixtureOut) {
  // t x y rev goalKind goalItem kind key seen bag(= when unchanged)
  const lines = ['# noprogress-scan fixture: t\tx\ty\tgoalRev\tgoalKind\tgoalItem\tkind\tkey\tseen\tbag (= same as the line above)']; let prevBag = null;
  for (const r of rows) {
    if (r.kind === undefined) continue;
    const bag = Object.keys(r.bag).sort().map(k => k + ':' + r.bag[k]).join(',');
    lines.push([r.t.toFixed(2), r.x.toFixed(2), r.y.toFixed(2), r.rev, r.gk, r.item, r.kind, fixKey(r.key), r.seen, bag === prevBag ? '=' : bag].join('\t'));
    prevBag = bag;
  }
  lines.push('# stalls: ' + stalls.map(s => `${f0(s.t0)}-${f0(s.t1)}`).join(' '));
  fs.writeFileSync(fixtureOut, lines.join('\n') + '\n');
  console.log(`fixture: ${lines.length - 2} decisions -> ${fixtureOut}`);
}
