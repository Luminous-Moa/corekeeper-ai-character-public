import { HEARD_MATCH_S, LINKS, heardNow, heardOrder, talkNames } from './memderive.mjs';
import { AIPLAYERS, FileStore, MemIndex } from './memstore.mjs';
import { readVitalsFacts, tileOf } from './vitalsfacts.mjs';

import path from 'node:path';
// The bridge's memory entry point. All decision consumers use the store-backed API.
export { AIPLAYERS, asStore, findGame, withMemoryStore } from './memstore.mjs';
export { linksFollow, orderLinker, planGoalKeys, talkNames } from './memderive.mjs';
export { B1_HEAD, ago, atTime, nowMs, runLine, tagUnix, clockU1, clockRel } from './memrender.mjs';
export { QUERY_HELP, freezeQueries, memoryIndex, runQueries, sentenceNames, withTimeHelp } from './memquery.mjs';

let heardWarned = '';

// ctx.heard: {list (latest first), named: key -> rows} or null (no file, nothing heard, heard off). Each row: {h (the line),
// play (on this character's clock), toMe (a host line that named it, not in its record), notice}.
// Q4 (user decision 2026-11-23, D2): only the lines said while this character was in the world are what it heard — the
// store gives only those (store.heard(), B7a: FileStore by its time line, heardRow); here its own words and the host's
// lines to it that are in its record are left out, and the rest ordered and named.
function heardOf(ctx) {
  if (!LINKS.heard) return null;
  const raw = ctx.store.heard();
  if (!raw) return null;
  const me = ctx.member, hit = heardCache.get(raw);
  if (hit && hit.play === ctx.play && hit.game === ctx.game) return hit.v;
  const rows = ctx.store.rows(), mine = rows.filter((r) => r.kind === 'chat' && r.role === 'host');
  // review-B4 M-2: the same words. The whole texts first (the events keep the whole text: ExpRun.Trim does not cut, so a
  // short line ending in "…" — "@Gemini 음…" — is the same line, not one cut); then the file's line cut at 2000 letters
  // ("…(N자 생략)") against the start of the event's text; last, an event text cut by an older build (300 letters, "…").
  // The whole texts by a map (review-B4 L-5: not every host event for every line).
  const byText = new Map();
  for (const r of mine) { if (!byText.has(r.text)) byText.set(r.text, []); byText.get(r.text).push(r.t); }
  const CUT = /…\(\d+자 생략\)$/;
  const sameLine = (h) => {
    if ((byText.get(h.text) || []).some((t) => Math.abs(t - h.t) <= HEARD_MATCH_S)) return true;
    const near = mine.filter((r) => Math.abs(r.t - h.t) <= HEARD_MATCH_S);
    if (!near.length) return false;
    if (CUT.test(h.text)) { const a = h.text.replace(CUT, ''); if (near.some((r) => r.text.startsWith(a))) return true; }
    return near.some((r) => { if (!/…(\(\d+자 생략\))?$/.test(r.text)) return false; const a = r.text.replace(/…(\(\d+자 생략\))?$/, ''); return a.length >= 20 && h.text.startsWith(a); });
  };
  // a row as the queries read it (heardRow's shape: a line the store gives was heard, so neither before nor away)
  const row = ({ h, n, play }, toMe) => ({ h, play, before: false, away: false, toMe, notice: h.notice, n });
  const list = [];
  for (const l of raw.lines) {
    const h = l.h;
    if (!h.host && !h.notice && h.fromId === me) continue;
    // a host line with a mention that named it (v2 mention; to_all with nobody in to: no member was in the world)
    const named = h.host && h.mention && (h.to.includes(me) || (h.toAll && !h.to.length));
    if (named && sameLine(h)) continue;
    list.push(row(l, named));
  }
  list.sort(heardOrder);
  // the game names in what was heard (talkNames, as the host's words): what the words named, never what it met
  const named = new Map();
  for (const x of list) {
    if (!x.h._named || x.h._named.game !== ctx.game) x.h._named = { game: ctx.game, keys: talkNames(ctx.game, x.h.text) };
    for (const k of x.h._named.keys) { if (!named.has(k)) named.set(k, []); named.get(k).push(x); }
  }
  // the game / command notices, placed only when asked for (latest first)
  let ex = null;
  const extra = () => ex || (ex = raw.extra().map((l) => row(l, false)).sort(heardOrder));
  // nothing heard (an empty file, only its own lines): null, as without the file — every result stays as before
  // extraFrom: the real time of the oldest game / command notice the file keeps (before the Q4 filter: what lost() counts
  // is older than it, whoever was in the world)
  const v = list.length || raw.extraCount ? { list, named, extra, extraFrom: raw.extraFrom, now: heardNow(ctx, raw.lastT), lost: raw.lost } : null;
  heardCache.set(raw, { play: ctx.play, game: ctx.game, v });
  return v;
}

const heardCache = new WeakMap();

export function context({ root = AIPLAYERS, world, member, game, index, tile = null }, project = ctx => ctx) {
  return contextOf(FileStore.open({ root, world, member, game, index }), { world, member, game, tile }, project);
}

// One decision's context over a store (FileStore, or memsql-read.mjs's DbStore: 기억 SQLite B8). heard false: no heard
// lines (a DbStore before B11 has none to give: the read switch answers a decision with LINKS on from the files).
export function contextOf(store, { world, member, game, tile = null }, project = ctx => ctx, heard = true) {
  const { play, lastCond: cond } = store.meta();
  const { view, viewNote } = store.known();
  const ctx = project({ dir: store.dir, world, member, store, game, view, viewNote, play, cond, tile });
  if (!heard) { ctx.heard = null; return ctx; }
  // B4: null without the world talk file. (review-merge 하-7: a throw here loses the heard lines only, never the context)
  try { ctx.heard = heardOf(ctx); } catch (e) { ctx.heard = null; const why = String(e?.message || e).slice(0, 200); if (heardWarned !== why) { heardWarned = why; console.error(`[memgraph] heard lines not read: ${why}`); } }
  return ctx;
}

// Give each bridge instance its own incremental indexes. A changed join-end
// setting requires replaying the file under that setting.
// read (기억 SQLite B8, bridge.mjs; absent: off): the read switch memSqlRead — {mode() 'off' | 'shadow' | 'on', compare(),
// logsDir, state}. Off: the context of the files, as before (memsql-read.mjs is not imported). Shadow / on: the files'
// context is made first as always (the freshness check's F, the fallback), then memsql-read.mjs reads the database and
// gives the decision's context (a Promise: the freshness wait is asynchronous) — the files' (shadow, a fallback) or the
// database's (on) — with memSrc and memdbNote on it.
let sqlRead = null;
export function createMemoryOpener(viewForCall, project, read = null) {
  const indexes = new Map();
  return function openMemory({ root = AIPLAYERS, world, member, game, tile, report, vitalsFacts = null, recvAt, includeReportView = true, joinEnd = false, reportId }) {
    const mode = read ? read.mode() : 'off', t0 = mode === 'off' ? 0 : performance.now();
    const dir = path.join(root, world, member);
    let index = indexes.get(dir);
    if (!index || index.joinEnd !== joinEnd || index.game !== game) {
      index = new MemIndex(dir, game, { joinEnd });
      indexes.set(dir, index);
    }
    if (tile === undefined) tile = tileOf(readVitalsFacts(vitalsFacts));
    // view0 / widened: the view before the report widened it, and whether it did (scene-record.mjs keeps both)
    const widen = (c) => {
      c.view0 = c.view; c.widened = false;
      if (includeReportView && report && game && c.view && viewForCall) {
        try { c.view = viewForCall(game, c.view, report); c.widened = true; } catch { /* keep the file's last usable view */ }
      }
      return c;
    };
    // fileCut: the files' index of this decision (rows and last id), beside a database context (scene-record.mjs keeps it)
    const fileCut = (c) => { if (c) c.fileCut = { count: index.ev.length, lastId: index.ev.at(-1)?.id ?? null }; return c; };
    // 기억DB 빠르게 (2026-11-26; 조사 4.1-3): on without compare the database answers when its checks pass — the files give it only
    // the freshness check's F (the index read on) and their state (play, memory.json, bases.json); known.json, the view and the
    // heard lines of the files are read only when the files answer (fullFile: the context off makes, on that same state)
    if (mode === 'on' && !read.compare?.()) {
      const store = FileStore.open({ root, world, member, game, index }, { known: false });
      const lite = { dir: store.dir, world, member, store, game, play: store.state.play, tile };
      const fullFile = () => { FileStore.completeKnown(store.state, game); const c = contextOf(new FileStore(index, store.state), { world, member, game, tile }, project); c.recvAt = recvAt; return widen(c); };
      const filesMs = performance.now() - t0;
      return (sqlRead ??= import('./memsql-read.mjs')).then((m) => m.decide({ read, mode, fileCtx: lite, fullFile, root, world, member, game, tile, joinEnd, recvAt, reportId, project, widen, filesMs })).then(fileCut);
    }
    const ctx = context({ root, world, member, game, index, tile }, project);
    ctx.recvAt = recvAt;
    widen(ctx);
    if (mode === 'off') return ctx;
    const filesMs = performance.now() - t0;
    return (sqlRead ??= import('./memsql-read.mjs')).then((m) => m.decide({ read, mode, fileCtx: ctx, root, world, member, game, tile: ctx.tile, joinEnd, recvAt, reportId, project, widen, filesMs })).then(fileCut);
  };
}
