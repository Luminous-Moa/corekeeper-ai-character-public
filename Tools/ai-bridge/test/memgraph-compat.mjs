// memgraph-compat.mjs — B1 (2026-11-15, 기억앞단-전호출 설계 6-7): the new links must not change what the results said
// before. On real AIPlayers records it runs one query set through the memgraph.mjs of a base commit and through this one:
//   off: this checkout with the links off (LINKS.spatial = LINKS.text = LINKS.heard = false) = the base, byte for byte
//        (text and hits)
//   on:  with the links on, the result is the base result byte for byte, then only B1 sections ("[지금 기억 · …]",
//        "[내 말 · …]", "[계획 · …]", and B4's "[들은 말 · …]", "[채팅창 알림 · …]" headers and "- " entries: review-B1
//        상-1, so a cap per section never lets the new lines push the old ones out, nor the other way). hits never fall.
//        The index is the same (with chat.jsonl: the base rows kept, in order, and the one 들은 말 row).
//        One exception, counted apart: a target the base could not resolve (err) that is now a person only heard in the
//        world talk (B4: "about p:ChatGPT" for a member whose records never met ChatGPT), and follow h:<id>.
// Since no line of an old answer is lost, a recall measure that looks for facts in the results cannot fall (11-09·11-12
// answer sets). It also reports the sizes (median growth per query kind) and a few results of the new links.
// Run: node test/memgraph-compat.mjs --base <dir holding the base commit's Tools/ai-bridge/memgraph.mjs and Tools/knowledge>
//        --root <AIPlayers copy> [--root …] [--queries <front.jsonl|recall.jsonl copy>] [--world <id>] [--now <dir>] [--show]
//   (the base: git archive f1e55448 Tools/ai-bridge Tools/knowledge | tar -x -C <dir>; KG_DATA as for memgraph.test)
// Reads only; never the live AIPlayers folder unless given (copy it first: it is written while the game runs).
// --now <dir> (the commit before B4 with the final B1 sections: git archive f7cd62c1 …) adds:
//   now:   this checkout with heard off = that commit, byte for byte; and a world without chat.jsonl with heard on too
//   heard: a world with chat.jsonl: the old part (up to the first section) = that commit's, byte for byte; without its
//          들은 말 / 채팅창 알림 sections the result is that commit's, except the B1 sections memall fixed after it (counted)
// A world with chat.jsonl also gets the heard queries: about each speaker (name and member id), when [600,0] with kind
// heard / notice, and follow h: of a few lines.
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import * as N from '../memgraph.mjs';

const argv = process.argv.slice(2);
const args = (k) => argv.flatMap((a, i) => (a === `--${k}` ? [argv[i + 1]] : []));
const base = args('base')[0], roots = args('root'), qfiles = args('queries'), onlyWorld = args('world')[0], show = argv.includes('--show'), nowDir = args('now')[0];
// 기억 SQLite B11 (design-v3 1.1 ④, B11 design 4.1): --base-links — the base is a commit that has the LINKS sections itself (the
// B start 2d38e9a3 or later, e.g. 9cbcb5ab): on is then the base with ITS links on, byte for byte (text and hits), in place
// of "the links-off base + B1 sections only" (which a base with sections fails by design: the 162 of 묶음⓪)
const baseLinks = argv.includes('--base-links');
if (!base || !roots.length) { console.log('usage: --base <dir> --root <AIPlayers copy> [--root …] [--queries <log>] [--world <id>] [--now <dir>] [--show]'); process.exit(2); }
const O = await import(pathToFileURL(path.join(base, 'Tools/ai-bridge/memgraph.mjs')).href);
const P = nowDir ? await import(pathToFileURL(path.join(nowDir, 'Tools/ai-bridge/memgraph.mjs')).href) : null;
const gameN = N.findGame().game, gameO = O.findGame().game, gameP = P ? P.findGame().game : null;
if (!gameN || !gameO) { console.log('the check needs the game graph (KG_DATA)'); process.exit(2); }

// logged queries (front.jsonl "queries", recall.jsonl rounds[].request) by world/member
const logged = new Map();
for (const f of qfiles) for (const l of fs.readFileSync(f, 'utf8').split('\n')) {
  let r; try { r = JSON.parse(l); } catch { continue; }
  const qs = [...(Array.isArray(r.queries) ? r.queries : []), ...(r.rounds || []).flatMap((x) => x.request || [])].filter((q) => q && typeof q === 'object' && q.q && q.q !== 'game');
  const k = `${r.world}/${r.member}`;
  if (!logged.has(k)) logged.set(k, []);
  logged.get(k).push(...qs);
}

const WORDS = ['물', '물 어디', '막힘', '막혔던 곳', '막다른', '상자', '구리', '나무', '쓰러', '피할 곳', '밭', '철광석', '구리 주괴', '작업대', '먹', '동굴인', '버섯', '주석', '횃불'];
function querySet(ctx) {
  const idx = ctx.idx, qs = [];
  const tiles = [...new Set(idx.ev.filter((r) => r.tile).map((r) => r.tile.join(',')))];
  const pick = (a, n) => (a.length <= n ? a : Array.from({ length: n }, (_, i) => a[Math.floor((i * a.length) / n)]));
  for (const p of ['here', 'base', 'core', 'area:Slime', ...pick(tiles, 10).map((t) => `tile:${t}`)]) for (const radius of [16, 32, 64]) qs.push({ q: 'near', place: p, radius });
  const ents = [...idx.byEnt.entries()].sort((a, b) => b[1].length - a[1].length || (a[0] < b[0] ? -1 : 1)).map(([k]) => k);
  const mem = ctx.mem || {}, memIds = [...new Set([...(mem.stationId || []), ...(mem.oreId || []), ...(mem.chestId || []), ...(mem.chestItems || []).filter((_, i) => i % 3 === 1)])].map((id) => `o:${id}`);
  for (const k of [...new Set([...pick(ents, 60), ...memIds.slice(0, 40), ...[...idx.byNamed.keys()].slice(0, 20)])]) qs.push({ q: 'about', target: k });
  for (const k of pick([...idx.byKey.keys()].sort(), 40)) qs.push({ q: 'goal', key: `g:${k}` });
  for (const k of ['explore', 'goto', 'home', 'craft:CopperMiningPick', 'gather:IronOre', 'smelt:TinBar']) qs.push({ q: 'goal', key: `g:${k}` });
  for (const w of WORDS) qs.push({ q: 'find', text: w });
  for (const a of [[30, 0], [120, 60], [600, 0]]) qs.push({ q: 'when', ago_min: a });
  const kinds = ['plan_result', 'chat', 'problem', 'order', 'down', 'goal_end', 'fight'];
  for (const kd of kinds) for (const r of pick(idx.ev.filter((x) => x.kind === kd), 4)) qs.push({ q: 'follow', id: `e:${r.id}` });
  for (const u of pick([...idx.runs.keys()], 6)) qs.push({ q: 'follow', id: `r:${u}` });
  return qs;
}

const lines = (t) => String(t).split('\n');
// review-B1 상-1: the new result is the old one byte for byte, then only B1 sections (a header N.B1_HEAD, then "- "
// entries; a header may have no entry when its count says what was left out)
function sub(oldT, newT) {
  if (!newT.startsWith(oldT)) { const a = lines(oldT), b = lines(newT); const i = a.findIndex((l, k) => l !== b[k]); return { ok: false, lost: `line ${i + 1}: ${a[i]}` }; }
  const rest = newT.slice(oldT.length).replace(/^\n/, '');
  if (!rest) return { ok: true, added: 0, grown: 0 };
  const b = lines(rest), bad = b.find((l) => !N.B1_HEAD.test(l) && !l.startsWith('- '));
  if (bad != null || !N.B1_HEAD.test(b[0])) return { ok: false, lost: `not a B1 section line after the old result: ${bad ?? b[0]}` };
  return { ok: true, added: b.length, grown: 0, sections: b.filter((l) => N.B1_HEAD.test(l)).length };
}
// the index (not a query result): every old row is still there, in order (with chat.jsonl the 들은 말 row is new)
function kept(oldT, newT) {
  const a = lines(oldT), b = lines(newT);
  let j = 0;
  for (const l of a) { while (j < b.length && b[j] !== l) j++; if (j >= b.length) return false; j++; }
  return true;
}
// B4's sections taken out (a 들은 말 / 채팅창 알림 header and its "- " entries): the result of the commit before B4
const HEARD_FAM = /^\[(들은 말|채팅창 알림) · .*\]$/;
function noHeard(t) {
  const out = [];
  let drop = false;
  for (const l of lines(t)) {
    if (N.B1_HEAD.test(l)) drop = HEARD_FAM.test(l);
    else if (!l.startsWith('- ')) drop = false;
    if (!drop) out.push(l);
  }
  return out.join('\n');
}
// the heard queries of a world with chat.jsonl
function heardQueries(ctx) {
  if (!ctx.heard) return [];
  const ppl = ctx.heard.list.filter((x) => !x.notice);
  const who = [...new Set(ppl.flatMap(({ h }) => (h.host ? [] : [h.from, h.fromId].filter(Boolean))))].slice(0, 6);
  return [...who.map((w) => ({ q: 'about', target: w.includes(':') ? w : `p:${w}` })), ...who.map((w) => ({ q: 'about', target: w })),
    { q: 'when', ago_min: [600, 0], kind: 'heard' }, { q: 'when', ago_min: [600, 0], kind: 'notice' }, { q: 'when', ago_min: [120, 0] },
    ...ctx.heard.list.filter((_, i) => i % Math.max(1, Math.floor(ctx.heard.list.length / 4)) === 0).slice(0, 4).map((x) => ({ q: 'follow', id: `h:${x.h.id}` }))];
}
const median = (a) => { if (!a.length) return 0; const s = [...a].sort((x, y) => x - y); return s[Math.floor(s.length / 2)]; };
const setLinks = (on, heard = on) => { N.LINKS.spatial = on; N.LINKS.text = on; N.LINKS.heard = heard; };

let fails = 0, total = 0, heardWorlds = 0, heardNew = 0, heardSecs = 0, b1Changed = 0;
const b1Shown = [];
const growth = {}, examples = [];
const fail = (what) => { fails++; if (fails <= 20) console.log(`  [FAIL] ${what}`); };
for (const root of roots) {
  for (const world of fs.readdirSync(root).filter((w) => /^[0-9a-f]{32}$/.test(w) && (!onlyWorld || w === onlyWorld))) {
    const chat = fs.existsSync(path.join(root, world, 'chat.jsonl'));
    if (chat) heardWorlds++;
    for (const member of fs.readdirSync(path.join(root, world)).filter((m) => fs.existsSync(path.join(root, world, m, 'events.jsonl')))) {
      const tileOf = (ctx) => { const r = [...ctx.idx.ev].reverse().find((x) => x.tile); return r ? r.tile : null; };
      if (baseLinks) O.LINKS.spatial = O.LINKS.text = O.LINKS.heard = false;
      const co0 = O.context({ root, world, member, game: gameO });
      const tile = tileOf(co0);
      const co = O.context({ root, world, member, game: gameO, tile });
      let coOn = null;
      if (baseLinks) { O.LINKS.spatial = O.LINKS.text = O.LINKS.heard = true; coOn = O.context({ root, world, member, game: gameO, tile, index: new O.MemIndex(path.join(root, world, member), gameO) }); O.LINKS.spatial = O.LINKS.text = O.LINKS.heard = false; }
      const fresh = () => new N.MemIndex(path.join(root, world, member), gameN);
      setLinks(false);
      const cOff = N.context({ root, world, member, game: gameN, tile });
      setLinks(true, false);
      const cNoH = P ? N.context({ root, world, member, game: gameN, tile, index: fresh() }) : null;
      setLinks(true);
      const cOn = N.context({ root, world, member, game: gameN, tile, index: fresh() });
      const cp = P ? P.context({ root, world, member, game: gameP, tile }) : null;
      const qs = [...querySet(co), ...heardQueries(cOn), ...(logged.get(`${world}/${member}`) || [])];
      let n = 0, added = 0, changed = 0;
      const tagW = `${world.slice(0, 8)}/${member}`;
      // the index (the heard row is new: with chat.jsonl, the base rows kept in order)
      const iO = O.memoryIndex(co);
      setLinks(false);
      if (N.memoryIndex(cOff) !== iO) fail(`${tagW} index: off != base`);
      setLinks(true);
      const iN = N.memoryIndex(cOn);
      if (baseLinks) { O.LINKS.spatial = O.LINKS.text = O.LINKS.heard = true; if (O.memoryIndex(coOn) !== iN) fail(`${tagW} index: on != base on`); }
      else if (!cOn.heard ? iN !== iO : !kept(iO, iN)) fail(`${tagW} index: on != base`);
      if (P) {
        const iP = P.memoryIndex(cp);
        setLinks(true, false);
        if (N.memoryIndex(cNoH) !== iP) fail(`${tagW} index: heard off != now`);
        setLinks(true);
        if (!cOn.heard && iN !== iP) fail(`${tagW} index: no heard lines, heard on != now`);
      }
      for (const q of qs) {
        n++; total++;
        if (baseLinks) O.LINKS.spatial = O.LINKS.text = O.LINKS.heard = false;
        const ro = O.runQuery(co, q);
        if (baseLinks) O.LINKS.spatial = O.LINKS.text = O.LINKS.heard = true;
        setLinks(false);
        const rf = N.runQuery(cOff, q);
        setLinks(true);
        const rn = N.runQuery(cOn, q);
        const tag = `${tagW} ${JSON.stringify(q)}`;
        if (rf.text !== ro.text || rf.hits !== ro.hits) fail(`${tag}: off != base`);
        if (baseLinks) {
          const rb = O.runQuery(coOn, q);
          if (rb.text !== rn.text || rb.hits !== rn.hits) { const a = lines(rb.text), b = lines(rn.text), i = a.findIndex((l, k) => l !== b[k]); fail(`${tag}: on != base on (line ${i + 1}: ${String(a[i]).slice(0, 100)} | ${String(b[i]).slice(0, 100)})`); }
          (growth[q.q] ||= []).push(1);
          continue;
        }
        // B4: the base had no such target, now a person heard in the world talk / a heard line (h:): new, counted apart;
        // still the result of the commit before B4 without its heard sections when the target was resolved there too
        const heardOnly = ro.err && !rn.err && cOn.heard && (q.q === 'about' || q.q === 'follow');
        const s = heardOnly ? { ok: true, added: lines(rn.text).length, grown: 0 } : sub(ro.text, rn.text);
        if (heardOnly) heardNew++;
        if (!s.ok) fail(`${tag}: a base line is gone: ${s.lost.slice(0, 160)}`);
        else if (rn.hits < ro.hits) fail(`${tag}: hits fell ${ro.hits} -> ${rn.hits}`);
        else if (s.added || s.grown) { changed++; added += s.added; if (examples.length < 400) examples.push({ tag, add: rn.text.length - ro.text.length }); }
        heardSecs += lines(rn.text).filter((l) => HEARD_FAM.test(l)).length;
        if (P) {
          const rp = P.runQuery(cp, q);
          setLinks(true, false);
          const rh = N.runQuery(cNoH, q);
          setLinks(true);
          // against now (f7cd62c1): the old part (up to the first section) byte for byte; the B1 sections may differ where
          // memall fixed them after f7cd62c1 (review-B1 반영 확인 2·4: sentence names, the dead ends by the base) — those
          // are counted and shown, never a lost old line (trailing line breaks aside: an old text ending in one — find /
          // when without an event — gives it to the sections)
          const oldOf = (t) => { const L = lines(t), i = L.findIndex((l) => N.B1_HEAD.test(l)); return (i < 0 ? L : L.slice(0, i)).join('\n').replace(/\n+$/, ''); };
          const vsNow = (r, what, t = r.text) => {
            if (t.replace(/\n+$/, '') === rp.text.replace(/\n+$/, '') && r.hits >= rp.hits) return;
            if (rp.err || oldOf(r.text) !== oldOf(rp.text)) { fail(`${tag}: ${what}: the old part != now`); return; }
            b1Changed++; if (b1Shown.length < 6) b1Shown.push(`${what} ${tag.slice(0, 110)}`);
          };
          vsNow(rh, 'heard off');
          if (!cOn.heard) vsNow(rn, 'no heard lines, heard on');
          else if (!rp.err) vsNow(rn, 'heard sections out', noHeard(rn.text));
        }
        (growth[q.q] ||= []).push(rn.text.length / Math.max(1, ro.text.length));
      }
      console.log(`  ${tagW}: ${n} queries, ${changed} with new lines (${added} lines added), events ${cOn.idx.ev.length}${cOn.heard ? `, heard ${cOn.heard.list.length}` : ''}`);
    }
  }
}
if (P) console.log(`now checks (heard off = now; no chat.jsonl = now; with chat.jsonl = now + heard sections): worlds with chat.jsonl ${heardWorlds}`);
if (P) console.log(`B1 sections changed from now (memall fixes after f7cd62c1): ${b1Changed}${b1Shown.length ? ` — e.g. ${b1Shown.join(' | ')}` : ''}`);
console.log(`heard: ${heardSecs} 들은 말 / 채팅창 알림 sections in the results; ${heardNew} results new (a target only heard, or h:)`);
console.log('size (new chars / base chars, per query kind): ' + Object.entries(growth).map(([k, a]) => `${k} median ${median(a).toFixed(3)} max ${Math.max(...a).toFixed(2)} (n ${a.length})`).join(' · '));
const all = Object.values(growth).flat();
console.log(`all queries: median ${median(all).toFixed(3)}, share grown ${(all.filter((x) => x > 1).length / Math.max(1, all.length)).toFixed(3)}`);
if (show) for (const e of examples.sort((a, b) => b.add - a.add).slice(0, 15)) console.log(`  +${e.add} ${e.tag.slice(0, 160)}`);
console.log(fails ? `${fails} FAILED of ${total}` : `COMPAT CHECKS OK (${total} queries)`);
process.exit(fails ? 1 : 0);
