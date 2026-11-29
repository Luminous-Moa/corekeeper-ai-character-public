// memgraph.mjs — one AI character's memory graph (an index rebuilt from its own event log), the low-resolution index
// ("memory_index") the upper LLM always sees, and the seven queries it can send through the bridge (recall).
// Design: work/2026-11/2026-11-04-기억-그래프-검색/1-설계.md (session 코어키퍼-AI-캐릭터), revision 2 + re-check R2/R3.
//
// - The source is the character's events*.jsonl only (written by the mod, AIExpCore.cs). Nothing here writes there.
// - Object nodes use the game knowledge graph's keys (o:<ObjectID number>); names not in the game data stay n:<name>.
// - What the character may see of the game graph is its own known.json (kg.mjs openView). The view is never null here
//   (null would be the developer's full view): missing/unreadable known.json -> the last view, else an empty one.
// - Coordinates shown to and taken from the LLM are game tiles (the report's). 16-tile cells stay inside.
//
// Developer command line:
//   node memgraph.mjs index|about|goal|near|when|follow|game|find [args] --member claude [--world <id>] [--root <AIPlayers>]
//   e.g. node memgraph.mjs about o:3050 --member claude      node memgraph.mjs near here --tile -70,120 --member claude
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { AIPLAYERS, asStore, findGame, withMemoryStore } from './memstore.mjs';
import { context } from './memctx.mjs';
import * as derive from './memderive.mjs';
import * as render from './memrender.mjs';
import * as query from './memquery.mjs';

export { AIPLAYERS, DEFAULT_KG, END_STATE, FileStore, MemIndex, _chatReadSizes, findGame, isJoinEnd, kgCandidates, loadGame } from './memstore.mjs';
export { BIOME_KO, FIND_NAMES, LINKS, LINKS_EXPLICIT, RARE_FIND_IDS, linksFollow, planGoalKeys, talkNames } from './memderive.mjs';
export { B1_HEAD, ago, memName, objName, runLine } from './memrender.mjs';
export { CAPS, LIMITS, NEAR_SHOW, NEAR_SPATIAL, QUERY_NAMES, freezeQueries, nearShow, sentenceNames } from './memquery.mjs';

export { context, openMemory } from './memctx.mjs';

// The original public API accepted a manually assembled { idx, play, ... }
// context or a MemIndex. Storage-neutral implementations accept MemStore.
const onContext = fn => (ctx, ...args) => fn(withMemoryStore(ctx), ...args);
export const playerRelations = onContext(derive.playerRelations);
export const knownNote = onContext(render.knownNote);
export const header = onContext(render.header);
export const memoryIndex = onContext(query.memoryIndex);
export const resolveTarget = onContext(query.resolveTarget);
export const runQuery = onContext(query.runQuery);
export const runQueries = onContext(query.runQueries);
export const spatial = onContext(query.spatial);

export const mealsOf = index => asStore(index).meals();
export const orderLinker = index => derive.orderLinker(asStore(index));
export const orderChains = index => derive.orderChains(asStore(index));

function parseArgs(a) {
  const o = { _: [] };
  for (let i = 0; i < a.length; i++) if (a[i].startsWith('--')) o[a[i].slice(2)] = a[i + 1] && !a[i + 1].startsWith('--') ? a[++i] : true; else o._.push(a[i]);
  return o;
}

async function main() {
  const args = parseArgs(process.argv.slice(2));
  const [cmd, ...rest] = args._;
  const root = args.root || AIPLAYERS, member = args.member || 'claude';
  let world = args.world;
  if (!world) { const ws = fs.readdirSync(root).filter((w) => fs.existsSync(path.join(root, w, member, 'events.jsonl'))); if (ws.length !== 1) throw new Error(`--world needed (${ws.join(', ')})`); world = ws[0]; }
  const { game } = findGame(args.data);
  const tile = args.tile ? args.tile.split(',').map(Number) : null;
  const t0 = performance.now();
  const ctx = context({ root, world, member, game, tile });
  const t1 = performance.now();
  if (cmd === 'index' || !cmd) { console.log(memoryIndex(ctx)); console.error(`(${ctx.store.meta().count} events, build ${(t1 - t0).toFixed(1)} ms)`); return; }
  const v = rest.join(' ');
  const q = cmd === 'about' ? { q: 'about', target: v } : cmd === 'goal' ? { q: 'goal', key: v } : cmd === 'near' ? { q: 'near', place: v || 'here', radius: args.radius } : cmd === 'when' ? { q: 'when', ago_min: v.split(',').map(Number) }
    : cmd === 'follow' ? { q: 'follow', id: v, rel: args.rel } : cmd === 'game' ? { q: 'game', op: rest[0], target: rest.slice(1).join(' ') } : { q: 'find', text: v };
  console.log(runQueries(ctx, [q]).text);
}

if (import.meta.url === pathToFileURL(process.argv[1] || '').href) main().catch((e) => { console.error(e.message); process.exit(1); });
