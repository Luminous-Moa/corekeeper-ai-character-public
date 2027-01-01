// rebuild.mjs — one scene's first prompt built again by a bridge tree (its own select, recall-loop, memory and brief), and
// the checks and the build of a run: check (a tree + the report it ran with = the recorded prompt, byte for byte), the
// dual report check (report_old equal to report outside G; report == report_old with the time fields masked), build
// (prompts/<id>/old.txt: the old tree with report_old, new.txt: the new tree with report).
// Only the prompt path of the bridge is imported: select, select-retrieve, select-brief, recall-loop, memquery, memstore,
// memory, memderive, lastjoin, and assemble when the tree has it — never adapters, front, judge or plan (test/rebuild.test.mjs).
import fs from 'node:fs';
import crypto from 'node:crypto';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { viewFromJson, codeHashOf } from '../ai-bridge/scene-record.mjs';
import { bridgeDir, cutFolder, frozenBlocksOf, loadScene, sceneIds, manifestOf, saveManifest, writeJson, checkKg } from './scene.mjs';
import { diffReports, clockOnly, parseGList, compareWireDirs, wireBodies, decodeWire } from './firstreport.mjs';
import { splitPromptParts, parsePrompt as parsePromptReport } from './facts.mjs';
import { detectShape, hasMixedFourZoneKeys, toCanonicalFlat } from './report-shape.mjs';

export const PROMPT_MODULES = ['select.mjs', 'select-retrieve.mjs', 'select-brief.mjs', 'recall-loop.mjs', 'memquery.mjs', 'memstore.mjs', 'memory.mjs', 'memderive.mjs', 'lastjoin.mjs'];
// the one assembly of the first input (assemble.mjs): a tree that has it builds the prompt with it; an older tree has none
export const ASSEMBLE_MODULE = 'assemble.mjs';
const DB_READ_ENTRY = 'memsql-read.mjs';

const REGEX_PREV_PUNCT = new Set(['(', '[', '{', ',', ';', ':', '=', '!', '?', '&', '|', '^', '~', '+', '-', '*', '%', '<', '>', '/']);
const REGEX_PREV_KW = new Set(['return', 'throw', 'case', 'in', 'of', 'typeof', 'void', 'delete', 'yield', 'await', 'else', 'do', 'new']);

// Lightweight JS tokenizer that skips comments and keeps string, template, and regex literals opaque
// so static import/export extraction never matches keywords inside literals or comments.
function tokenizeJs(src) {
  const tokens = [];
  const n = src.length;
  let i = 0;

  const skipQuoted = (q) => {
    let val = '';
    i++;
    while (i < n) {
      const ch = src[i++];
      if (ch === '\\') {
        if (i < n) val += src[i++];
        continue;
      }
      if (ch === q) break;
      val += ch;
    }
    return val;
  };

  const skipTemplate = () => {
    i++;
    while (i < n) {
      const ch = src[i];
      if (ch === '\\') { i += 2; continue; }
      if (ch === '`') { i++; break; }
      if (ch === '$' && src[i + 1] === '{') {
        i += 2;
        let depth = 1;
        while (i < n && depth > 0) {
          const c = src[i];
          const nx = src[i + 1];
          if (c === '/' && nx === '/') { i += 2; while (i < n && src[i] !== '\n') i++; continue; }
          if (c === '/' && nx === '*') { i += 2; while (i < n && !(src[i] === '*' && src[i + 1] === '/')) i++; i += 2; continue; }
          if (c === '\'' || c === '"') { skipQuoted(c); continue; }
          if (c === '`') { skipTemplate(); continue; }
          if (c === '{') { depth++; i++; continue; }
          if (c === '}') { depth--; i++; continue; }
          i++;
        }
        continue;
      }
      i++;
    }
  };

  while (i < n) {
    const c = src[i];
    const next = src[i + 1];
    if (c === ' ' || c === '\t' || c === '\r' || c === '\n') { i++; continue; }
    if (c === '/' && next === '/') {
      i += 2;
      while (i < n && src[i] !== '\n') i++;
      continue;
    }
    if (c === '/' && next === '*') {
      i += 2;
      while (i < n && !(src[i] === '*' && src[i + 1] === '/')) i++;
      i += 2;
      continue;
    }
    if (c === '\'' || c === '"') {
      tokens.push({ type: 'string', value: skipQuoted(c) });
      continue;
    }
    if (c === '`') {
      skipTemplate();
      tokens.push({ type: 'template', value: '' });
      continue;
    }
    if (c === '/') {
      const prev = tokens.at(-1);
      const canRegex = !prev
        || (prev.type === 'punct' && REGEX_PREV_PUNCT.has(prev.value))
        || (prev.type === 'ident' && REGEX_PREV_KW.has(prev.value));
      if (canRegex) {
        i++;
        let inClass = false;
        while (i < n) {
          const ch = src[i++];
          if (ch === '\\') { if (i < n) i++; continue; }
          if (ch === '[') { inClass = true; continue; }
          if (ch === ']') { inClass = false; continue; }
          if (ch === '/' && !inClass) break;
          if (ch === '\n') break;
        }
        while (i < n && /[a-zA-Z]/.test(src[i])) i++;
        tokens.push({ type: 'regex', value: '' });
        continue;
      }
    }
    if (/[A-Za-z_$]/.test(c)) {
      let j = i + 1;
      while (j < n && /[\w$]/.test(src[j])) j++;
      tokens.push({ type: 'ident', value: src.slice(i, j) });
      i = j;
      continue;
    }
    if (/[0-9]/.test(c)) {
      let j = i + 1;
      while (j < n && /[0-9A-Fa-fxX_.]/.test(src[j])) j++;
      tokens.push({ type: 'number', value: src.slice(i, j) });
      i = j;
      continue;
    }
    tokens.push({ type: 'punct', value: c });
    i++;
  }
  return tokens;
}

function isRelativeSpec(spec) {
  return typeof spec === 'string' && (spec.startsWith('./') || spec.startsWith('../'));
}

export function staticRelativeSpecifiers(src) {
  const tokens = tokenizeJs(src);
  const specs = [];
  const len = tokens.length;
  for (let i = 0; i < len; i++) {
    const tok = tokens[i];
    if (tok.type !== 'ident' || (tok.value !== 'import' && tok.value !== 'export')) continue;
    const prev = i > 0 ? tokens[i - 1] : null;
    if (prev?.type === 'punct' && prev.value === '.') continue;
    const nx = tokens[i + 1];
    if (!nx) continue;

    if (tok.value === 'import') {
      if (nx.type === 'punct' && (nx.value === '(' || nx.value === '.')) continue;
      if (nx.type === 'string') {
        if (isRelativeSpec(nx.value)) specs.push(nx.value);
        continue;
      }
      // Scan static import clause tokens until `from '<spec>'`
      let j = i + 1;
      let braceDepth = 0;
      while (j < len) {
        const t = tokens[j];
        if (braceDepth === 0 && t.type === 'ident' && t.value === 'from') {
          const sp = tokens[j + 1];
          if (sp?.type === 'string' && isRelativeSpec(sp.value)) specs.push(sp.value);
          break;
        }
        if (t.type === 'punct' && t.value === '{') { braceDepth++; j++; continue; }
        if (t.type === 'punct' && t.value === '}') {
          if (braceDepth === 0) break;
          braceDepth--;
          j++;
          continue;
        }
        if (t.type === 'ident' || (t.type === 'punct' && (t.value === '*' || t.value === ',')) || (braceDepth > 0 && t.type === 'string')) {
          j++;
          continue;
        }
        break;
      }
    } else {
      // export * [as ns] from '<spec>'  |  export { ... } from '<spec>'
      if (nx.type === 'punct' && nx.value === '*') {
        let j = i + 2;
        if (tokens[j]?.type === 'ident' && tokens[j].value === 'as' && tokens[j + 1]?.type === 'ident') j += 2;
        if (tokens[j]?.type === 'ident' && tokens[j].value === 'from' && tokens[j + 1]?.type === 'string' && isRelativeSpec(tokens[j + 1].value)) {
          specs.push(tokens[j + 1].value);
        }
      } else if (nx.type === 'punct' && nx.value === '{') {
        let j = i + 2;
        let braceDepth = 1;
        while (j < len && braceDepth > 0) {
          if (tokens[j].type === 'punct' && tokens[j].value === '{') braceDepth++;
          else if (tokens[j].type === 'punct' && tokens[j].value === '}') braceDepth--;
          j++;
        }
        if (braceDepth === 0 && tokens[j]?.type === 'ident' && tokens[j].value === 'from' && tokens[j + 1]?.type === 'string' && isRelativeSpec(tokens[j + 1].value)) {
          specs.push(tokens[j + 1].value);
        }
      }
    }
  }
  return specs;
}

// Collect all local modules reachable from Tools/ai-bridge/memsql-read.mjs via static relative import/export statements.
export function collectDbReadModules(treeDir) {
  const root = path.resolve(treeDir);
  const entry = path.join(bridgeDir(root), DB_READ_ENTRY);
  if (!fs.existsSync(entry) || !fs.statSync(entry).isFile()) return [];
  const visited = new Set();
  const rels = new Set();
  const queue = [entry];
  const relPosix = (abs) => path.relative(root, abs).replace(/\\/g, '/');
  while (queue.length) {
    const cur = queue.shift();
    const normCur = path.resolve(cur);
    if (visited.has(normCur)) continue;
    const rel = relPosix(normCur);
    if (rel.startsWith('..') || path.isAbsolute(rel)) continue;
    if (!fs.existsSync(normCur) || !fs.statSync(normCur).isFile()) continue;
    visited.add(normCur);
    rels.add(rel);
    if (!/\.(?:m?js|cjs)$/i.test(normCur)) continue;
    const text = fs.readFileSync(normCur, 'utf8');
    for (const spec of staticRelativeSpecifiers(text)) {
      const target = path.resolve(path.dirname(normCur), spec);
      if (!visited.has(target)) queue.push(target);
    }
  }
  return [...rels].sort();
}

function lfSha256(file) {
  if (!fs.existsSync(file) || !fs.statSync(file).isFile()) return null;
  const text = fs.readFileSync(file, 'utf8').replace(/\r\n/g, '\n');
  return crypto.createHash('sha256').update(text, 'utf8').digest('hex');
}

function readDbSchemaConst(treeDir) {
  const file = path.join(bridgeDir(treeDir), 'memstore-db.mjs');
  if (!fs.existsSync(file) || !fs.statSync(file).isFile()) return null;
  const tokens = tokenizeJs(fs.readFileSync(file, 'utf8'));
  for (let i = 0; i + 4 < tokens.length; i++) {
    if (
      tokens[i].type === 'ident' && tokens[i].value === 'export'
      && tokens[i + 1].type === 'ident' && tokens[i + 1].value === 'const'
      && tokens[i + 2].type === 'ident' && tokens[i + 2].value === 'DB_SCHEMA'
      && tokens[i + 3].type === 'punct' && tokens[i + 3].value === '='
      && tokens[i + 4].type === 'number' && /^\d+$/.test(tokens[i + 4].value)
    ) {
      return Number(tokens[i + 4].value);
    }
  }
  return null;
}

// Compare all DB read-path modules reachable from memsql-read.mjs across two bridge trees.
export function compareDbReadCode(oldTreeDir, newTreeDir) {
  const oldRoot = path.resolve(oldTreeDir);
  const newRoot = path.resolve(newTreeDir);
  const oldMods = collectDbReadModules(oldRoot);
  const newMods = collectDbReadModules(newRoot);
  const union = [...new Set([...oldMods, ...newMods])].sort();
  const changed_files = [];
  for (const rel of union) {
    const ho = lfSha256(path.join(oldRoot, rel));
    const hn = lfSha256(path.join(newRoot, rel));
    if (ho !== hn) changed_files.push(rel);
  }
  const schema = { old: readDbSchemaConst(oldRoot), new: readDbSchemaConst(newRoot) };
  const reasons = [];
  if (oldMods.length === 0) reasons.push(`missing DB read entry in old tree (Tools/ai-bridge/${DB_READ_ENTRY})`);
  if (newMods.length === 0) reasons.push(`missing DB read entry in new tree (Tools/ai-bridge/${DB_READ_ENTRY})`);
  if (changed_files.length > 0) reasons.push(`DB read-path modules changed: ${changed_files.join(', ')}`);
  if (schema.old == null || schema.new == null) reasons.push(`missing DB_SCHEMA constant (old=${schema.old}, new=${schema.new})`);
  else if (schema.old !== schema.new) reasons.push(`DB_SCHEMA changed (old=${schema.old}, new=${schema.new})`);
  return { changed_files, schema, reasons, why: reasons.join('; '), same: reasons.length === 0 };
}
const trees = new Map();
export async function loadTree(tree, kg) {
  const key = `${path.resolve(tree)}|${kg}`;
  if (trees.has(key)) return trees.get(key);
  const B = bridgeDir(tree);
  const imp = (f) => import(pathToFileURL(path.join(B, f)).href);
  const [sel, ret, sb, rl, mq, ms, mem, md, lj] = await Promise.all(PROMPT_MODULES.map(imp));
  const game = kg ? ms.loadGame(kg) : null;
  if (kg && !game) throw new Error(`no game graph in ${kg}`);
  const asm = fs.existsSync(path.join(B, ASSEMBLE_MODULE)) ? await imp(ASSEMBLE_MODULE) : null;
  const names = fs.existsSync(path.join(B, 'item-names.mjs')) ? await imp('item-names.mjs') : null;
  const st = fs.existsSync(path.join(B, 'stock.mjs')) ? await imp('stock.mjs') : null;
  const t = { tree, B, sel, ret, sb, rl, mq, ms, mem, md, lj, asm, st, defaultLinks: { ...md.LINKS }, game, tpl: fs.readFileSync(path.join(B, 'brief.md'), 'utf8') };
  t.itemNames = names?.createItemNames?.(game);
  trees.set(key, t);
  return t;
}

// The brief as that tree's bridge.mjs makes it, and the memory index its plan.mjs put in the turn. A tree with withQueryGuide
// (memquery.mjs) fills the query guide in and has no index. An earlier one (0b1faee2b in test/rebuild-9b2.test.mjs) wrote the
// queries in brief.md itself, with [[index]] / [[noindex]] parts, and its index is the scene's or built from its memory
// (rebuildIndex, or a scene recorded by a bridge that had none).
function briefRaw(t, si) {
  if (t.mq.withQueryGuide) return t.mq.withQueryGuide(t.tpl);
  const on = si.memoryIndex !== false;
  const b = t.tpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, on ? '$1' : '').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, on ? '' : '$1');
  return si.memTime ? t.mq.withTimeHelp(b, '- when ago_min:') : b;
}
const indexOf = (t, sc, ctx, rebuildIndex) => (t.mq.withQueryGuide || sc.select_in.memoryIndex === false ? ''
  : !rebuildIndex && typeof sc.blocks.index === 'string' ? sc.blocks.index : ctx ? t.mem.memoryIndex(ctx) : '');

// the member's memory context at the scene: the cut folder opened as the bridge's files path, the scene's clock on it
function openCut(t, run, id, sc) {
  const cut = cutFolder(run, id, sc);
  if (!cut) return { _cut: { count: 0, lastId: null, ok: false, missing: true }, _missingCut: true };
  const { root } = cut;
  const si = sc.select_in, ms = sc.mem_state;
  const index = new t.ms.MemIndex(path.join(root, sc.world, sc.member), t.game, { joinEnd: !!si.joinEnd });
  const ctx = t.mem.context({ root, world: sc.world, member: sc.member, game: t.game, index, tile: ms.tile });
  ctx.recvAt = sc.recvAt; ctx.play = ms.play; ctx.store.state.play = ms.play;
  if (si.memTime) ctx.memTime = true;
  if (si.dbSince) ctx.dbSince = si.dbSince;
  const meta = ctx.store.meta();
  const want = sc.mem_cut.file || sc.mem_cut;   // the database path: the file index the decision had beside the database's
  ctx._cut = { count: meta.count, lastId: meta.lastId ?? null, ok: meta.count === want.count && (meta.lastId ?? null) === (want.lastId ?? null) };
  return ctx;
}

function baseChestsOf(t, stock, side = null) {
  if (side && typeof t.st?.baseChestKeysOf === 'function') return t.st.baseChestKeysOf(side.stock);
  if (typeof t.st?.baseChestKeys === 'function') return t.st.baseChestKeys(stock);
  return null;
}

function applyLinks(t, links) {
  const src = links && typeof links === 'object' ? links : {};
  for (const k of Object.keys(t.md.LINKS)) t.md.LINKS[k] = Object.hasOwn(src, k) ? Boolean(src[k]) : Boolean(t.defaultLinks?.[k]);
  Object.assign(t.md.LINKS, src);
}

// form 'new': body.report / body.stock; 'mid': body.report_mid / body.stock (falls back to body.report); 'old': body.report_old / body.stock_old (each falls back to the new one). The side values
// a tree's select may read (body.goal_facts, body.events_facts, etc.) go to every tree: a tree that does not read them leaves them. The bridge's 'now' is
// the tree's own: its select.mjs asOfSec(body, recvAt) when it has one (body.report_unix), else the scene's nowSec (recvAt).
// A tree with assemble.mjs builds the prompt with it (the bridge's own assembly, given the scene's blocks); an older tree with
// the lines below, the same order. Returns {brief, turn, report (the one used), cut, chunks}.
// strip (build --pair): report paths (a.b) taken out of a copy of the report used — a step's new keys left out of the
// pair before that step
export function stripPaths(report, paths = []) {
  if (!paths.length) return report;
  const r = structuredClone(report);
  for (const p of paths) { const ks = p.split('.'), last = ks.pop(); let o = r; for (const k of ks) o = o && typeof o === 'object' ? o[k] : null; if (o && typeof o === 'object') delete o[last]; }
  return r;
}
// the scene's selector as the bridge made it (its switches, the plan kinds it had noted)
function selectorFor(t, si, raw, pk) {
  const sw = si.switches || {};
  const selector = t.sel.createSelector({ game: t.game, briefRaw: raw, cfg: { promptSelect: true, selectCut: !!sw.cut, selectFacts: !!sw.facts, selectBrief: !!sw.brief }, logsDir: null, ...(typeof si.multiMember === 'boolean' ? { multiMember: si.multiMember } : {}) });
  if (si.lastKinds?.length) selector.note(pk, { plan: si.lastKinds.map((k) => ({ do: k })) });
  return selector;
}
const nowOf = (t, sc, body = sc.body) => (typeof t.sel.asOfSec === 'function' ? t.sel.asOfSec(body, sc.recvAt) : sc.select_in.nowSec);
export async function rebuildScene(t, run, id, sc, form = 'new', { strip = [], rebuildIndex = false } = {}) {
  const si = sc.select_in, b = sc.blocks, body = sc.body;
  const report = stripPaths(form === 'old' && body.report_old ? body.report_old : form === 'mid' && body.report_mid ? body.report_mid : body.report || {}, strip);
  const stock = form === 'old' && body.stock_old != null ? body.stock_old : body.stock;
  const goalFacts = form === 'old' && body.goal_facts_old != null ? body.goal_facts_old : body.goal_facts;
  const eventsFacts = form === 'old' && body.events_facts_old != null ? body.events_facts_old : body.events_facts;
  const gearFacts = form === 'old' && body.gear_facts_old != null ? body.gear_facts_old : body.gear_facts;
  const vitalsFacts = form === 'old' && body.vitals_facts_old != null ? body.vitals_facts_old : body.vitals_facts;
  const worldFacts = form === 'old' && body.world_facts_old != null ? body.world_facts_old : body.world_facts;
  const obsFacts = form === 'old' && body.obs_facts_old != null ? body.obs_facts_old : body.obs_facts;
  applyLinks(t, si.links);
  const raw = briefRaw(t, si);
  const whole = raw.split('{{name}}').join(sc.name);
  let brief = t.sb.isSlim(report) ? t.sb.slimBrief(whole) : whole;
  const opened = sc.mem_state ? openCut(t, run, id, sc) : null;
  const cut = opened?._cut || null;
  const ctx = opened && !opened._missingCut ? opened : null;
  const side = typeof t.sel.readSideBundle === 'function' && (ctx || si.on)
    ? t.sel.readSideBundle({
      stock,
      goal_facts: goalFacts,
      events_facts: eventsFacts,
      gear_facts: gearFacts,
      vitals_facts: vitalsFacts,
      world_facts: worldFacts,
      obs_facts: obsFacts,
    }, report)
    : null;
  if (ctx) {
    ctx.baseChests = baseChestsOf(t, stock, side);
    if (side?.stock) ctx.stock = side.stock;
    const view0 = viewFromJson(si.view0);
    ctx.view = si.widened_at_memory && t.game
      ? (side
        ? t.ret.viewForCall(t.game, view0, report, null, null, null, side)
        : t.ret.viewForCall(t.game, view0, report, goalFacts, eventsFacts, obsFacts))
      : view0;
  }
  const index = indexOf(t, sc, ctx, rebuildIndex);
  const pk = `${sc.world}/${sc.member}`;
  const nowBody = form === 'old' && body.report_unix_old != null ? { ...body, report_unix: body.report_unix_old } : body;
  const nowSec = nowOf(t, sc, nowBody);
  const selectorOf = () => selectorFor(t, si, raw, pk);
  // lastjoin.mjs is pure: called again with this tree's report and the cut records (never kept from the scene)
  const lastjoinOf = () => (si.joinEnd && ctx && sc.lastjoin_in ? t.lj.lastJoinHint({ ev: ctx.store.rows(), report, nowSec, maxGapHours: sc.lastjoin_in.maxGapHours, hostName: si.hostName, skipWords: sc.lastjoin_in.skipWords }).block || '' : '');
  if (!t.asm) throw new Error(`tree ${t.tree} has no ${ASSEMBLE_MODULE}`);
  const lastjoin = lastjoinOf();
  const hasActiveOneShotStrategy = Boolean(b.strategy_system_tail && !sc.out?.surface);
  const a = t.asm.assemble({ selector: si.on ? selectorOf() : null, body: { report_id: sc.report_id, goal_rev: sc.goal_rev, report }, brief, index, searchNote: b.searchNote, ...((b.strategy && !hasActiveOneShotStrategy) ? { strategy: b.strategy } : {}), lasting: b.lasting, resultChain: b.resultChain || '',
    itemNames: t.itemNames, blocks: { pf: b.pf, front: b.front, recentGame: b.recentGame || '', lastjoin, failCarried: b.failCarried, ...(b.bearing ? { bearing: b.bearing } : {}) } },
    { pk, report, view: ctx?.view || null, name: sc.name, hostName: si.hostName || '', recall: !!si.recall, ...(typeof si.canRecall === 'boolean' ? { canRecall: si.canRecall } : {}), ...(typeof si.multiMember === 'boolean' ? { multiMember: si.multiMember } : {}), mem: ctx, nowSec, stock, goalFacts, eventsFacts, gearFacts, vitalsFacts, worldFacts, obsFacts, ...(side ? { side } : {}) });
  if (a.error) throw a.error;   // a selection that throws stops the rebuild (the scene's own selection did not throw: select_in.on)
  let outBrief = a.brief, outTurn = a.turn;
  if (hasActiveOneShotStrategy && t.asm.applyOneShotStrategy) {
    const protectedNames = new Set([...(t.itemNames?.protectedNames?.(report) || []), si.hostName, sc.name].filter(Boolean));
    ({ brief: outBrief, turn: outTurn } = t.asm.applyOneShotStrategy({
      brief: a.brief, turn: a.turn, strategy: b.strategy || '', systemTail: b.strategy_system_tail || '', itemNames: t.itemNames, protectedNames,
    }));
  }
  if (b.precision_system_tail) outBrief += `\n\n${b.precision_system_tail}\n`;
  return { brief: outBrief, turn: outTurn, sys_hash: sysHashOf(outBrief), report, index, view: ctx?.view || null, cut, chunks: a.sel ? a.sel.log?.varying_ids || a.sel.log?.sections || null : null };
}
// plan.mjs's sys_hash of a brief: the first 8 hex of its SHA-256
export const sysHashOf = (brief) => crypto.createHash('sha256').update(brief).digest('hex').slice(0, 8);
export const promptText = (brief, turn) => `===== BRIEF =====\n${brief}\n===== TURN =====\n${turn}\n`;
export const parsePrompt = splitPromptParts;
const firstDiff = (a, b) => { let k = 0; while (k < a.length && k < b.length && a[k] === b[k]) k++; return k === a.length && k === b.length ? -1 : k; };
const around = (s, k) => s.slice(Math.max(0, k - 120), k + 200);

// ---------------------------------------------------------------- check
// tree 'new' | 'old': that tree with the report the scene ran with must give the recorded prompt. A scene is left out (with
// the reason) when dirty, when the bridge that recorded it is not the tree (its Tools/ai-bridge and Tools/knowledge git trees,
// else its file hash), when the memory cut does not match, when the rebuilt prompt is not the recorded one, or when its
// report_old differs from report outside G (byte for byte, but the same_moment_false fields). Stop rule:
// more than 10% left out, or one trigger more than 25% of its scenes. scenesRun: the scenes (and their memory) of another
// run — an earlier run's scenes on the tree before the stage. identity false: the bridge is not compared (a tree changed on
// purpose, to see where it differs). g: the stage's G, kept in the manifest (the one place build reads it). Every check writes
// its record checked-<tree>.json over the one before — first as stop "running" (a check killed half way leaves that), then
// whatever its end (a stop, the game graph, an error): the tree it saw (manifest trees, code hash), the game graph (current,
// steamBuildId), G, the hash of the scene files, scenes_run, identity, ok, stop and the scenes kept — build reads the two.
export function sameBridge(br, treeInfo, hashes) {
  const gt = br.gitTree, tt = treeInfo.gitTree;
  if (gt?.bridge && tt?.bridge) return gt.bridge === tt.bridge && gt.knowledge === tt.knowledge ? null : `bridge tree ${String(gt.bridge).slice(0, 9)} / knowledge ${String(gt.knowledge).slice(0, 9)} is not the tree's ${String(tt.bridge).slice(0, 9)} / ${String(tt.knowledge).slice(0, 9)}`;
  if (br.treeHash) return hashes.has(br.treeHash) ? null : `tree hash ${br.treeHash} is not the tree's`;
  return 'the scene names no bridge (no git tree, no tree hash)';
}
export const recordOf = (run, tree) => path.join(run, `checked-${tree}.json`);
// the scene files a check read, as one hash (names and bytes)
export function scenesHashOf(src) {
  const h = crypto.createHash('sha256');
  for (const id of sceneIds(src)) h.update(`${id}\t${crypto.createHash('sha256').update(fs.readFileSync(path.join(src, 'scenes', `${id}.json`))).digest('hex')}\n`);
  return h.digest('hex').slice(0, 16);
}
const kgNow = (kgDir) => { const k = checkKg(kgDir, []); return { kgCurrent: k.kgCurrent, steamBuildId: k.steamBuildId }; };
export async function check(run, opts = {}) {
  const { tree = 'new', identity = true, scenesRun = null } = opts;
  if (opts.g) saveManifest(run, { g: opts.g });
  if (opts.gList) saveManifest(run, { g_list: opts.gList });   // ['events=<regex>'] kept in the manifest as G is
  const man = manifestOf(run), src = scenesRun || run, kgDir = opts.kg || man.kg || manifestOf(src).kg;
  const treeDir = path.join(run, `tree-${tree}`), treeInfo = man.trees?.[tree] || {};
  const record = (res, ids) => writeJson(recordOf(run, tree), { at: new Date().toISOString(), tree, trees: treeInfo, codeHash: fs.existsSync(bridgeDir(treeDir)) ? codeHashOf(bridgeDir(treeDir)) : null,
    kg: kgNow(kgDir), g: man.g || [], scenes_hash: fs.existsSync(path.join(src, 'scenes')) ? scenesHashOf(src) : null,
    scenes_run: scenesRun || null, identity, ok: !!res.ok, stop: res.stop || null, ids, left_out: (res.rows || []).filter((r) => r.left_out).map((r) => ({ id: r.id, why: r.left_out })) });
  record({ ok: false, stop: 'running' }, []);
  let res;
  try { res = await checkScenes(run, { ...opts, tree, identity, scenesRun, treeDir, treeInfo }); }
  catch (e) { record({ ok: false, stop: `error: ${String(e?.message || e).slice(0, 200)}` }, []); throw e; }
  record(res, res.stop ? [] : res.rows.filter((r) => !r.left_out).map((r) => r.id));
  return res;
}
async function checkScenes(run, { tree, g = null, kg = null, identity, scenesRun, treeDir, treeInfo }) {
  const man = manifestOf(run), src = scenesRun || run, kgDir = kg || man.kg || manifestOf(src).kg;
  const ids = sceneIds(src), scenes = ids.map((id) => loadScene(src, id));
  const kgc = checkKg(kgDir, scenes);
  if (!kgc.ok) return { ok: false, stop: 'kg', kg: kgc };
  const t = await loadTree(treeDir, kgDir);
  const hashes = new Set([codeHashOf(bridgeDir(treeDir))]);
  const G = g || man.g || [], GL = parseGList(man.g_list || []);
  const rows = [];
  for (let i = 0; i < ids.length; i++) {
    const id = ids[i], sc = scenes[i], row = { id, member: sc.member, report: sc.report_id, trigger: sc.trigger || 'x' };
    const br = sc.bridge || {};
    if (br.dirty) row.left_out = 'dirty';
    else if (identity) { const why = sameBridge(br, treeInfo, hashes); if (why) row.left_out = why; }
    if (!row.left_out) {
      const r = await rebuildScene(t, src, id, sc, 'new');
      const want = sc.mem_cut?.file || sc.mem_cut;
      if (r.cut && !r.cut.ok) row.left_out = `memory cut ${r.cut.count} rows / last ${r.cut.lastId}, the scene had ${want.count} / ${want.lastId}`;
      else {
        const kb = firstDiff(r.brief, sc.out.brief), kt = firstDiff(r.turn, sc.out.turn);
        row.same = kb < 0 && kt < 0;
        if (!row.same && !(tree === 'mid' && !identity)) { row.left_out = 'rebuilt ≠ dump'; row.first_diff = kb >= 0 ? { part: 'brief', at: kb, rebuilt: around(r.brief, kb), recorded: around(sc.out.brief, kb) } : { part: 'turn', at: kt, rebuilt: around(r.turn, kt), recorded: around(sc.out.turn, kt) }; }
        else if (row.same && sc.out.sys_hash == null) { row.same = false; row.left_out = 'missing recorded sys_hash'; }
        else if (row.same && sc.out.sys_hash !== r.sys_hash) { row.same = false; row.left_out = `recorded sys_hash ${sc.out.sys_hash} is not its brief's ${r.sys_hash}`; }
      }
    }
    if (sc.body?.report_old) {
      const d = diffReports(sc.body.report, sc.body.report_old, { g: G, mask: false, maskPaths: sc.body.same_moment_false || [], gList: GL });
      const outside = d.diffs.filter((x) => d.outsideG.includes(x.path)), clock = clockOnly(outside);   // 단계 1 시계 규칙: a clock boundary only is 'clock'
      row.dual = { same: d.same, clock, fields: d.diffs.map((x) => x.path), outside_g: d.outsideG };
      if (d.outsideG.length && !clock && !row.left_out) row.left_out = 'report_old ≠ report outside G';
    }
    rows.push(row);
  }
  const out = rows.filter((r) => r.left_out), byTrig = {};
  for (const r of rows) { byTrig[r.trigger] ??= { n: 0, out: 0 }; byTrig[r.trigger].n++; if (r.left_out) byTrig[r.trigger].out++; }
  const outRate = rows.length ? out.length / rows.length : 0;
  const trigOver = Object.entries(byTrig).filter(([, v]) => v.out / v.n > 0.25).map(([k]) => k);
  const stop = !rows.length ? 'no scenes' : outRate > 0.1 ? `left out ${(outRate * 100).toFixed(1)}% > 10%` : trigOver.length ? `trigger over 25% left out: ${trigOver.join(', ')}` : null;
  const kept = rows.filter((r) => !r.left_out);
  const dualRows = rows.filter((r) => r.dual);
  const res = { ok: !stop, tree, scenes_run: scenesRun || undefined, kg: kgc, scenes: rows.length, same: kept.length,
    left_out: out.length, left_out_rate: +outRate.toFixed(3), by_trigger: byTrig, stop, g: G,
    dual: dualRows.length ? { scenes: dualRows.length, same: dualRows.filter((r) => r.dual.same).length, outside_g: dualRows.filter((r) => r.dual.outside_g.length).map((r) => r.id) } : null, rows };
  return res;
}

// ---------------------------------------------------------------- build
// prompts/<id>/old.txt (tree-old + report_old / stock_old), new.txt (tree-new + report / stock), meta.json — for the scenes the
// last check of tree-new kept on this run's own scenes. One place for every condition (buildRefusal): the last check of each
// tree is there, ok, not stopped (nor "running": killed half way), with identity on, kept scenes, and saw what is there now:
// the tree (manifest trees, code hash), the game graph (current, steamBuildId), G, the scene files (scenes_run's for the
// tree-old one; tree-new's on this run's own scenes). The prompts folder is made anew; a refused build removes it and the build
// record (built.json), which blind-run asks for.
export function buildRefusal(run, trees = ['new', 'old']) {
  const man = manifestOf(run), kg = man.kg ? kgNow(man.kg) : null;
  for (const tree of trees) {
    const f = recordOf(run, tree), rec = fs.existsSync(f) ? JSON.parse(fs.readFileSync(f, 'utf8')) : null;
    const src = rec?.scenes_run || run;
    const why = !rec ? 'no check' : rec.stop ? `its check stopped (${rec.stop})` : !rec.ok ? 'its check was not ok' : tree !== 'mid' && rec.identity === false ? 'its check had identity off'
      : tree !== 'old' && rec.scenes_run ? 'its last check was on the scenes of another run' : !rec.ids?.length ? 'its check kept no scene'
        : JSON.stringify(rec.trees || {}) !== JSON.stringify(man.trees?.[tree] || {}) || rec.codeHash !== codeHashOf(bridgeDir(path.join(run, `tree-${tree}`))) ? `tree-${tree} is not the tree that check saw`
          : JSON.stringify(rec.kg || {}) !== JSON.stringify(kg || {}) ? `the game graph is not the one its check saw (${rec.kg?.kgCurrent} → ${kg?.kgCurrent})`
            : JSON.stringify(rec.g || []) !== JSON.stringify(man.g || []) ? `G is not the one its check used (${(rec.g || []).join(',')} → ${(man.g || []).join(',')})`
              : !fs.existsSync(path.join(src, 'scenes')) || rec.scenes_hash !== scenesHashOf(src) ? 'the scene files changed since its check' : null;
    if (why) return { tree, why };
  }
  return null;
}
export const builtOf = (run) => path.join(run, 'built.json');
// build --pair: the step pairs of a stage with two steps, each in prompts-<pair>/ (metrics --prompts):
//   base-1: old = tree-old + report_old, new = tree-mid + report_mid (or report) with the second step's paths stripped
//   1-2:    old = tree-mid + report_mid (or report) with those paths stripped, new = tree-new + report
// The checks of tree-old, tree-mid and tree-new must hold (check --tree mid with trees --mid). strip: report paths (단계 2:
// last_ended.orders, goal.orders).
export const PAIRS = { 'base-1': { old: ['old', 'old', false], new: ['mid', 'mid', true] }, '1-2': { old: ['mid', 'mid', true], new: ['new', 'new', false] } };
export async function buildPair(run, pair, { strip = [], kg = null } = {}) {
  const P = PAIRS[pair]; if (!P) throw new Error(`no pair ${pair} (${Object.keys(PAIRS).join(', ')})`);
  const man = manifestOf(run), kgDir = kg || man.kg, out = path.join(run, `prompts-${pair}`);
  const no = buildRefusal(run, ['new', 'old', 'mid']);
  if (no) { fs.rmSync(out, { recursive: true, force: true }); throw new Error(`build --pair needs the last checks of tree-new, tree-old and tree-mid to hold — tree-${no.tree}: ${no.why}`); }
  const kept = JSON.parse(fs.readFileSync(recordOf(run, 'new'), 'utf8'));
  const tOf = {}; for (const k of ['old', 'mid', 'new']) tOf[k] = await loadTree(path.join(run, `tree-${k}`), kgDir);
  fs.rmSync(out, { recursive: true, force: true });
  const made = [];
  for (const id of kept.ids) {
    const sc = loadScene(run, id);
    const side = async ([tree, form, st]) => rebuildScene(tOf[tree], run, id, sc, form, { strip: st ? strip : [] });
    const o = await side(P.old), n = await side(P.new);
    const dir = path.join(out, id); fs.mkdirSync(dir, { recursive: true });
    const oldText = promptText(o.brief, o.turn), newText = promptText(n.brief, n.turn);
    fs.writeFileSync(path.join(dir, 'old.txt'), oldText); fs.writeFileSync(path.join(dir, 'new.txt'), newText);
    const meta = { id, pair, member: sc.member, trigger: sc.trigger, strip, same: oldText === newText, brief_chunks: { old: o.chunks, new: n.chunks } };
    writeJson(path.join(dir, 'meta.json'), meta); made.push(meta);
  }
  return made;
}
// the two check records as one hash: what built.json was made from
export const checksHashOf = (run) => crypto.createHash('sha256').update(['new', 'old'].map((t) => (fs.existsSync(recordOf(run, t)) ? fs.readFileSync(recordOf(run, t)) : '')).join('\n')).digest('hex').slice(0, 16);
export async function build(run, { kg = null } = {}) {
  const man = manifestOf(run), kgDir = kg || man.kg;
  const no = buildRefusal(run);
  if (no) {
    fs.rmSync(path.join(run, 'prompts'), { recursive: true, force: true }); fs.rmSync(builtOf(run), { force: true });
    throw new Error(`build needs the last checks of tree-new and tree-old to hold — tree-${no.tree}: ${no.why} (prompts/ removed)`);
  }
  fs.rmSync(builtOf(run), { force: true });
  const kept = JSON.parse(fs.readFileSync(recordOf(run, 'new'), 'utf8'));
  const oldDir = path.join(run, 'tree-old'), newDir = path.join(run, 'tree-new');
  const dbDiff = compareDbReadCode(oldDir, newDir);
  const to = await loadTree(oldDir, kgDir), tn = await loadTree(newDir, kgDir);
  fs.rmSync(path.join(run, 'prompts'), { recursive: true, force: true });
  const made = [];
  const uncomparableScenes = [];
  const dbAffected = [];
  for (const id of kept.ids) {
    const sc = loadScene(run, id);
    if (sc.select_in?.memSrc === 'db' && !dbDiff.same) {
      const why = dbDiff.why || `DB read-path modules changed: ${dbDiff.changed_files.join(', ')}`;
      dbAffected.push(id);
      uncomparableScenes.push({ id, reason: 'db_read_code_diff', reasons: ['db_read_code_diff'], why });
      continue;
    }
    const o = await rebuildScene(to, run, id, sc, 'old'), n = await rebuildScene(tn, run, id, sc, 'new');
    const dir = path.join(run, 'prompts', id);
    fs.mkdirSync(dir, { recursive: true });
    const oldText = promptText(o.brief, o.turn), newText = promptText(n.brief, n.turn);
    fs.writeFileSync(path.join(dir, 'old.txt'), oldText);
    fs.writeFileSync(path.join(dir, 'new.txt'), newText);
    const meta = { id, member: sc.member, name: sc.name, report_id: sc.report_id, trigger: sc.trigger, report_old: !!sc.body.report_old, flags: sc.flags,
      same: oldText === newText, brief_same: o.brief === n.brief, turn_same: o.turn === n.turn, first_diff: oldText === newText ? -1 : firstDiff(oldText, newText), brief_chunks: { old: o.chunks, new: n.chunks } };
    writeJson(path.join(dir, 'meta.json'), meta);
    made.push(meta);
  }
  const builtRecord = {
    at: new Date().toISOString(),
    checks: checksHashOf(run),
    ids: made.map((m) => m.id),
    ...(dbAffected.length > 0 ? {
      uncomparable: uncomparableScenes.length,
      uncomparable_scenes: uncomparableScenes,
    } : {}),
    ...(!dbDiff.same ? {
      db_read_diff: { changed_files: dbDiff.changed_files, schema: dbDiff.schema, reasons: dbDiff.reasons, why: dbDiff.why, affected_scenes: dbAffected },
    } : {}),
  };
  writeJson(builtOf(run), builtRecord);
  return made;
}

// ---------------------------------------------------------------- build --stage 9b
// The no-change gate of stage 9b. a, b: the bodies the game sent at the base commit (revA) and at the candidate (revB), kept by
// the fake bridge. Every body of a is paired with b by its report and compared as bytes (firstreport compareWire). Every scene
// the last check of tree-new kept is rebuilt twice: tree-old with the body of a, tree-new with the body of b — each side its own
// body whole, nothing taken from the other — and the two briefs, first turns and sys_hashes are compared (compareSides9b). A scene
// must be the moment of its pair (its body is the body of a or of b), with a body on both sides. A tree made from a commit must
// be the commit its bodies name. ok only when the wire is ok, at least one scene is compared and every scene is the same.
// Writes prompts-9b/<id>/{old,new}.txt, meta.json and build-9b.json (the result).
export function compareSides9b(o, n) {
  const kb = firstDiff(o.brief, n.brief), kt = firstDiff(o.turn, n.turn);
  const hashOk = { old: o.sys_hash === sysHashOf(o.brief), new: n.sys_hash === sysHashOf(n.brief) };
  const out = { brief_same: kb < 0, turn_same: kt < 0, sys_hash_same: o.sys_hash === n.sys_hash, sys_hash_ok: hashOk, sys_hash: { old: o.sys_hash, new: n.sys_hash } };
  out.ok = out.brief_same && out.turn_same && out.sys_hash_same && hashOk.old && hashOk.new;
  if (kb >= 0) out.first_diff = { part: 'brief', at: kb, old: around(o.brief, kb), new: around(n.brief, kb) };
  else if (kt >= 0) out.first_diff = { part: 'turn', at: kt, old: around(o.turn, kt), new: around(n.turn, kt) };
  else if (!out.ok) out.first_diff = { part: 'sys_hash', old: o.sys_hash, new: n.sys_hash };
  return out;
}
const isHexSha = (s) => typeof s === 'string' && /^[0-9a-f]{7,40}$/i.test(s);
const isSysHash = (s) => typeof s === 'string' && /^[0-9a-f]{8}$/i.test(s);
const revMatches = (commit, rev) => isHexSha(commit) && isHexSha(rev) && commit.toLowerCase().startsWith(rev.toLowerCase());
export async function build9b(run, { a, b, revA, revB, kg = null, drops } = {}) {
  if (!a || !b) throw new Error('build --stage 9b needs --a and --b (the bodies of the base and of the candidate)');
  if (!revA || !revB) throw new Error('build --stage 9b needs --a-rev and --b-rev (the commits the bodies were sent by)');
  const man = manifestOf(run), kgDir = kg || man.kg, out = path.join(run, 'prompts-9b'), resFile = path.join(run, 'build-9b.json');
  fs.rmSync(out, { recursive: true, force: true }); fs.rmSync(resFile, { force: true });
  const no = buildRefusal(run);
  if (no) throw new Error(`build --stage 9b needs the last checks of tree-new and tree-old to hold — tree-${no.tree}: ${no.why}`);
  const trees = { old: man.trees?.old || {}, new: man.trees?.new || {} };
  const revs = { old: { rev: revA, commit: trees.old.commit || null, code: codeHashOf(bridgeDir(path.join(run, 'tree-old'))) }, new: { rev: revB, commit: trees.new.commit || null, code: codeHashOf(bridgeDir(path.join(run, 'tree-new'))) } };
  const revWhy = [];
  for (const [k, r] of [['old', revA], ['new', revB]]) {
    if (!isHexSha(revs[k].commit)) revWhy.push(`tree-${k} has no confirmed commit SHA (commit: ${revs[k].commit ?? 'null'})`);
    else if (!revMatches(revs[k].commit, r)) revWhy.push(`the bodies' rev ${r} is not tree-${k}'s commit ${revs[k].commit.slice(0, 9)}`);
  }
  const wire = compareWireDirs(a, b, { ...(drops ? { drops } : {}), revA, revB });
  const A = wireBodies(a), B = wireBodies(b);
  const recNew = JSON.parse(fs.readFileSync(recordOf(run, 'new'), 'utf8'));
  const recOld = JSON.parse(fs.readFileSync(recordOf(run, 'old'), 'utf8'));
  const oldSrc = recOld.scenes_run || run;
  const allNewIds = sceneIds(run), allOldIds = sceneIds(oldSrc);
  const gateWhy = [];
  const leftOutNew = new Map((recNew.left_out || []).map((x) => [x.id, x.why]));
  const leftOutOld = new Map((recOld.left_out || []).map((x) => [x.id, x.why]));
  if (leftOutNew.size > 0) gateWhy.push(`checked-new left out ${leftOutNew.size} scene(s): ${[...leftOutNew.entries()].map(([i, w]) => `${i} (${w})`).join(', ')}`);
  if (leftOutOld.size > 0) gateWhy.push(`checked-old left out ${leftOutOld.size} scene(s): ${[...leftOutOld.entries()].map(([i, w]) => `${i} (${w})`).join(', ')}`);
  const newKeptSet = new Set(recNew.ids || []), oldKeptSet = new Set(recOld.ids || []);
  if (allNewIds.length !== newKeptSet.size || allNewIds.some((id) => !newKeptSet.has(id))) {
    gateWhy.push(`checked-new kept ${newKeptSet.size}/${allNewIds.length} scenes (0 left out required)`);
  }
  if (allOldIds.length !== oldKeptSet.size || allOldIds.some((id) => !oldKeptSet.has(id))) {
    gateWhy.push(`checked-old kept ${oldKeptSet.size}/${allOldIds.length} scenes (0 left out required)`);
  }
  if (oldSrc === run) {
    const oldSorted = [...oldKeptSet].sort(), newSorted = [...newKeptSet].sort();
    if (oldSorted.length !== newSorted.length || oldSorted.some((id, idx) => id !== newSorted[idx])) {
      gateWhy.push('checked-old and checked-new kept scene ids do not match 1:1');
    }
  }
  const oldReportKeys = [];
  for (const id of allOldIds) {
    const osc = loadScene(oldSrc, id);
    oldReportKeys.push(`${osc.world}|${osc.member}|${osc.report_id}`);
    const oHash = osc.out?.sys_hash;
    const oBriefHash = typeof osc.out?.brief === 'string' ? sysHashOf(osc.out.brief) : null;
    if (!isSysHash(oHash)) gateWhy.push(`old scene ${id}: missing or invalid recorded sys_hash`);
    else if (oHash !== oBriefHash) gateWhy.push(`old scene ${id}: recorded sys_hash ${oHash} is not its brief's ${oBriefHash}`);
  }
  const newReportKeys = allNewIds.map((id) => { const nsc = loadScene(run, id); return `${nsc.world}|${nsc.member}|${nsc.report_id}`; });
  const oldKeysSorted = [...oldReportKeys].sort(), newKeysSorted = [...newReportKeys].sort();
  if (oldKeysSorted.length !== newKeysSorted.length || oldKeysSorted.some((k, idx) => k !== newKeysSorted[idx])) {
    gateWhy.push(`checked-old (${oldKeysSorted.length}) and checked-new (${newKeysSorted.length}) scene report identities do not match 1:1`);
  }
  const oldDir9b = path.join(run, 'tree-old'), newDir9b = path.join(run, 'tree-new');
  const dbDiff9b = compareDbReadCode(oldDir9b, newDir9b);
  const to = await loadTree(oldDir9b, kgDir), tn = await loadTree(newDir9b, kgDir);
  const rows = [];
  const dbAffected9b = [];
  const uncomparableScenes9b = [];
  for (const id of allNewIds) {
    const sc = loadScene(run, id), key = `${sc.world}|${sc.member}|${sc.report_id}`;
    const row = { id, report: key, member: sc.member, report_id: sc.report_id };
    rows.push(row);
    if (leftOutNew.has(id)) { row.ok = false; row.why = `checked-new left out: ${leftOutNew.get(id)}`; continue; }
    if (sc.select_in?.memSrc === 'db' && !dbDiff9b.same) {
      const why = dbDiff9b.why || `DB read-path modules changed: ${dbDiff9b.changed_files.join(', ')}`;
      row.ok = false;
      row.comparable = false;
      row.reason = 'db_read_code_diff';
      row.reasons = ['db_read_code_diff'];
      row.why = why;
      dbAffected9b.push(id);
      uncomparableScenes9b.push({ id, reason: 'db_read_code_diff', reasons: ['db_read_code_diff'], why });
      continue;
    }
    const recHash = sc.out?.sys_hash;
    const recBriefHash = typeof sc.out?.brief === 'string' ? sysHashOf(sc.out.brief) : null;
    if (!isSysHash(recHash)) { row.ok = false; row.why = 'missing or invalid recorded sys_hash'; continue; }
    if (recHash !== recBriefHash) { row.ok = false; row.why = `recorded sys_hash ${recHash} is not its brief's ${recBriefHash}`; continue; }
    const ka = [...A.by.keys()].filter((k) => k.startsWith(`${key}#`)), kb = [...B.by.keys()].filter((k) => k.startsWith(`${key}#`));
    if (ka.length !== 1 || kb.length !== 1) { row.ok = false; row.why = !ka.length ? 'no body in A' : !kb.length ? 'no body in B' : `the report was sent more than once (A ${ka.length}, B ${kb.length})`; continue; }
    const bodyA = JSON.parse(decodeWire(A.by.get(ka[0]).buf)), bodyB = JSON.parse(decodeWire(B.by.get(kb[0]).buf));
    const own = JSON.stringify(sc.body);
    row.scene_side = own === JSON.stringify(bodyB) ? 'b' : own === JSON.stringify(bodyA) ? 'a' : null;
    if (!row.scene_side) { row.ok = false; row.why = 'the scene body is neither body of its report'; continue; }
    const o = await rebuildScene(to, run, id, { ...sc, body: bodyA }, 'new'), n = await rebuildScene(tn, run, id, { ...sc, body: bodyB }, 'new');
    Object.assign(row, compareSides9b(o, n));
    const ownBuilt = row.scene_side === 'b' ? n : o;
    if (ownBuilt.brief !== sc.out.brief || ownBuilt.turn !== sc.out.turn || ownBuilt.sys_hash !== recHash) {
      row.ok = false;
      row.why = 'rebuilt scene does not match recorded out';
    }
    const dir = path.join(out, id); fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, 'old.txt'), promptText(o.brief, o.turn)); fs.writeFileSync(path.join(dir, 'new.txt'), promptText(n.brief, n.turn));
    writeJson(path.join(dir, 'meta.json'), { ...row, rev: revs });
  }
  const compared = rows.filter((r) => 'brief_same' in r).length;
  const res = { ok: wire.ok && !revWhy.length && !gateWhy.length && compared > 0 && compared === allNewIds.length && rows.every((r) => r.ok), stage: '9b', at: new Date().toISOString(), revs, rev_why: revWhy, gate_why: gateWhy,
    scenes: rows.length, compared, differ: rows.filter((r) => !r.ok).length,
    ...(dbAffected9b.length > 0 ? {
      uncomparable: uncomparableScenes9b.length,
      uncomparable_scenes: uncomparableScenes9b,
    } : {}),
    ...(!dbDiff9b.same ? {
      db_read_diff: { changed_files: dbDiff9b.changed_files, schema: dbDiff9b.schema, reasons: dbDiff9b.reasons, why: dbDiff9b.why, affected_scenes: dbAffected9b },
    } : {}),
    wire: { ok: wire.ok, pairs: wire.pairs, differ: wire.differ, bad: wire.bad, why: wire.why, rows: wire.rows.filter((r) => !r.ok) }, rows,
    ...(compared === 0 ? { why: 'no scene compared' } : {}) };
  writeJson(resFile, res);
  return res;
}

// ---------------------------------------------------------------- build --stage 9b2
// Per-side rebuild and comparison for diffs across versions. Each tree receives its own report, stock and all side-fact
// payloads as a pair (never borrowing from the other side), its own view from openCut + view0 + viewForCall and, on a tree
// that has one, its own memory index, and first verifies exact reproduction of
// the recorded out.brief/out.turn on the scene's originating side. Scenes with missing pairs, cut mismatches, failed
// origin reproduction, or report-dependent front/pf without per-side reproduction basis are separated out with reasons
// and counts instead of entering full-turn comparison. Original scene files are never modified.
const SIDE_FACT_KEYS = ['stock', 'goal_facts', 'events_facts', 'gear_facts', 'vitals_facts', 'world_facts', 'obs_facts'];
const FOUR_ZONE_SIDE_VERSIONS = {
  old: { stock: 2, goal_facts: 5, events_facts: 1, gear_facts: 2, vitals_facts: 1, world_facts: 4, obs_facts: 1 },
  new: { stock: 2, goal_facts: 6, events_facts: 2, gear_facts: 2, vitals_facts: 1, world_facts: 5, obs_facts: 1 },
};
const sameSet = (a, b) => (!a && !b) || (!!a && !!b && a.size === b.size && [...a].every((x) => b.has(x)));
const viewCountsOf = (v) => (v ? { open: v.open?.size ?? 0, recipes: v.recipes?.size ?? 0, stations: v.stations?.size ?? 0 } : null);

function stripDualKeys(body) {
  const out = {};
  for (const [k, v] of Object.entries(body || {})) {
    if (k === 'report_old' || k === 'report_mid' || k === 'report_unix_old' || k.endsWith('_old')) continue;
    out[k] = v;
  }
  return out;
}

const unixOf = (body) => (Number.isFinite(body?.report_unix) && body.report_unix > 0 ? body.report_unix : null);

function validatePair9b2(bodyA, bodyB, { stage = '9b2' } = {}) {
  if (!bodyA?.report || typeof bodyA.report !== 'object' || Array.isArray(bodyA.report)) {
    return { reason: 'missing_pair', why: 'missing or invalid report in A' };
  }
  if (!bodyB?.report || typeof bodyB.report !== 'object' || Array.isArray(bodyB.report)) {
    return { reason: 'missing_pair', why: 'missing or invalid report in B' };
  }
  if (stage === '4zone') {
    const shapeA = detectShape(bodyA.report), shapeB = detectShape(bodyB.report);
    if (shapeA !== 'flat' || hasMixedFourZoneKeys(bodyA.report) || shapeB !== 'four_zone') {
      return {
        reason: 'invalid_4zone_shape',
        why: `4zone requires old=flat (no four-zone keys) and new=four_zone (exact 4 keys); got old=${shapeA}${hasMixedFourZoneKeys(bodyA.report) ? '+mixed' : ''}, new=${shapeB}${hasMixedFourZoneKeys(bodyB.report) ? '+mixed' : ''}`,
      };
    }
  }
  const missingA = [], missingB = [];
  for (const k of SIDE_FACT_KEYS) {
    const hasA = bodyA[k] != null, hasB = bodyB[k] != null;
    if (stage === '4zone') {
      if (!hasA) missingA.push(k);
      if (!hasB) missingB.push(k);
    } else {
      if (hasB && !hasA) missingA.push(k);
      else if (hasA && !hasB) missingB.push(k);
    }
  }
  if (missingA.length || missingB.length) {
    const parts = [];
    if (missingA.length) parts.push(`missing in A: ${missingA.join(', ')}`);
    if (missingB.length) parts.push(`missing in B: ${missingB.join(', ')}`);
    return { reason: 'missing_pair', why: `incomplete side-fact pair (${parts.join('; ')})` };
  }
  if (stage === '4zone') {
    const badVer = [];
    for (const k of SIDE_FACT_KEYS) {
      const wantA = FOUR_ZONE_SIDE_VERSIONS.old[k], gotA = bodyA[k]?.v ?? null;
      const wantB = FOUR_ZONE_SIDE_VERSIONS.new[k], gotB = bodyB[k]?.v ?? null;
      if (gotA !== wantA) badVer.push(`A.${k}.v=${gotA} (want ${wantA})`);
      if (gotB !== wantB) badVer.push(`B.${k}.v=${gotB} (want ${wantB})`);
    }
    if (badVer.length) {
      return { reason: 'side_fact_version_mismatch', why: `4zone side-fact schema mismatch (${badVer.join('; ')})` };
    }
  }
  const ua = unixOf(bodyA), ub = unixOf(bodyB);
  if (stage === '4zone' && (ua == null || ub == null)) {
    return { reason: 'clock_mismatch', why: `4zone requires positive report_unix in both A (${ua ?? 'none'}) and B (${ub ?? 'none'})` };
  }
  if (ua !== ub) {
    return { reason: 'clock_mismatch', why: `report_unix mismatch between A (${ua ?? 'none'}) and B (${ub ?? 'none'})` };
  }
  return null;
}

function dualPairFor9b2(sc, { stage = '9b2' } = {}) {
  const body = sc?.body;
  if (!body?.report_old || typeof body.report_old !== 'object' || Array.isArray(body.report_old)) {
    return { reason: 'missing_pair', why: 'no report_old in scene' };
  }
  const bodyB = stripDualKeys(body);
  const bodyA = { ...bodyB, report: body.report_old };
  if (body.report_unix_old != null) bodyA.report_unix = body.report_unix_old;
  else if (stage === '4zone') delete bodyA.report_unix;
  for (const k of SIDE_FACT_KEYS) {
    if (body[`${k}_old`] != null) bodyA[k] = body[`${k}_old`];
    else delete bodyA[k];
  }
  const err = validatePair9b2(bodyA, bodyB, { stage });
  if (err) return err;
  return { bodyA, bodyB, sceneSide: 'b' };
}

function bodiesPairFor9b2(sc, key, A, B, treeInfoOld, hashesOld, treeInfoNew, hashesNew, { stage = '9b2' } = {}) {
  const ka = [...A.by.keys()].filter((k) => k.startsWith(`${key}#`));
  const kb = [...B.by.keys()].filter((k) => k.startsWith(`${key}#`));
  const badTag = `${sc.member}-r${sc.report_id}-`;
  if (!ka.length || !kb.length) {
    const badA = !ka.length ? A.bad.find((x) => x.file.startsWith(badTag)) : null;
    const badB = !kb.length ? B.bad.find((x) => x.file.startsWith(badTag)) : null;
    const why = badA ? `invalid JSON body in A (${badA.file}: ${badA.why})`
      : badB ? `invalid JSON body in B (${badB.file}: ${badB.why})`
        : !ka.length && !kb.length ? 'no body in A or B' : !ka.length ? 'no body in A' : 'no body in B';
    return { reason: 'missing_pair', why };
  }
  if (ka.length !== 1 || kb.length !== 1) {
    return { reason: 'duplicate_body', why: `the report was sent more than once (A ${ka.length}, B ${kb.length})` };
  }
  let bodyA, bodyB;
  try { bodyA = JSON.parse(decodeWire(A.by.get(ka[0]).buf)); } catch (e) { return { reason: 'missing_pair', why: `invalid body in A: ${e.message}` }; }
  try { bodyB = JSON.parse(decodeWire(B.by.get(kb[0]).buf)); } catch (e) { return { reason: 'missing_pair', why: `invalid body in B: ${e.message}` }; }
  const own = JSON.stringify(sc.body), sa = JSON.stringify(bodyA), sb = JSON.stringify(bodyB);
  const matchA = own === sa, matchB = own === sb;
  if (!matchA && !matchB) return { reason: 'scene_body_not_in_pair', why: 'the scene body is neither body A nor body B' };
  const err = validatePair9b2(bodyA, bodyB, { stage });
  if (err) return err;
  let sceneSide = matchB ? 'b' : 'a';
  if (matchA && matchB) {
    const errOld = sameBridge(sc.bridge || {}, treeInfoOld, hashesOld);
    const errNew = sameBridge(sc.bridge || {}, treeInfoNew, hashesNew);
    if (!errOld && errNew) sceneSide = 'a';
    else sceneSide = 'b';
  }
  return { bodyA, bodyB, sceneSide };
}

export async function build9b2(run, { a = null, b = null, revA = null, revB = null, kg = null, identity = true, strict = false, stage = '9b2' } = {}) {
  if (stage !== '9b2' && stage !== '4zone') throw new Error(`build --stage ${stage}: only 9b2, 4zone`);
  if ((a && !b) || (!a && b)) throw new Error(`build --stage ${stage} needs both --a and --b (or neither for dual-scene *_old pairs)`);
  if ((revA && !revB) || (!revA && revB)) throw new Error(`build --stage ${stage} needs both --a-rev and --b-rev when checking commits`);
  const outDirName = stage === '4zone' ? 'prompts-4zone' : 'prompts-9b2';
  const resFileName = stage === '4zone' ? 'build-4zone.json' : 'build-9b2.json';
  const man = manifestOf(run), kgDir = kg || man.kg, out = path.join(run, outDirName), resFile = path.join(run, resFileName);
  fs.rmSync(out, { recursive: true, force: true }); fs.rmSync(resFile, { force: true });
  const oldDir = path.join(run, 'tree-old'), newDir = path.join(run, 'tree-new');
  if (!fs.existsSync(bridgeDir(oldDir)) || !fs.existsSync(bridgeDir(newDir))) {
    throw new Error(`build --stage ${stage} needs both tree-old and tree-new in the run folder`);
  }
  const trees = { old: man.trees?.old || {}, new: man.trees?.new || {} };
  const hashesOld = new Set([codeHashOf(bridgeDir(oldDir))]);
  const hashesNew = new Set([codeHashOf(bridgeDir(newDir))]);
  const revs = {
    old: { rev: revA, commit: trees.old.commit || null, code: [...hashesOld][0] },
    new: { rev: revB, commit: trees.new.commit || null, code: [...hashesNew][0] },
  };
  const revWhy = [];
  if (revA && revB) {
    for (const [k, r] of [['old', revA], ['new', revB]]) {
      if (!isHexSha(revs[k].commit)) revWhy.push(`tree-${k} has no confirmed commit SHA (commit: ${revs[k].commit ?? 'null'})`);
      else if (!revMatches(revs[k].commit, r)) revWhy.push(`the bodies' rev ${r} is not tree-${k}'s commit ${revs[k].commit.slice(0, 9)}`);
    }
  }
  const ids = sceneIds(run), scenes = ids.map((id) => loadScene(run, id));
  const kgc = checkKg(kgDir, scenes);
  if (!kgc.ok || revWhy.length) {
    const res = {
      ok: false, stage, prompts_dir: outDirName, mode: a && b ? 'bodies' : 'dual', at: new Date().toISOString(),
      stop: !kgc.ok ? 'kg' : 'rev', kg: kgc, revs, rev_why: revWhy,
      scenes: ids.length, compared: 0, same: 0, differ: 0, uncomparable: 0,
      uncomparable_by_reason: {}, uncomparable_reason_hits: {}, uncomparable_scenes: [], bad_bodies: [], rows: [],
    };
    writeJson(resFile, res);
    return res;
  }
  const dbDiff = compareDbReadCode(oldDir, newDir);
  const to = await loadTree(oldDir, kgDir), tn = await loadTree(newDir, kgDir);
  const A = a ? wireBodies(a) : null, B = b ? wireBodies(b) : null;
  const badBodies = A && B ? [...A.bad.map((x) => ({ side: 'A', ...x })), ...B.bad.map((x) => ({ side: 'B', ...x }))] : [];
  const rows = [];
  const dbAffected = [];
  const separate = (row, reason, why, extra = {}) => {
    row.comparable = false;
    row.reason = reason;
    row.reasons = extra.reasons || [reason];
    row.why = why;
    Object.assign(row, extra);
  };
  for (let i = 0; i < ids.length; i++) {
    const id = ids[i], sc = scenes[i], key = `${sc.world}|${sc.member}|${sc.report_id}`;
    const row = { id, report: key, member: sc.member, name: sc.name, report_id: sc.report_id, trigger: sc.trigger || 'x' };
    rows.push(row);
    if (sc.bridge?.dirty) { separate(row, 'dirty', 'scene bridge is dirty'); continue; }
    if (sc.select_in?.memSrc === 'db' && !dbDiff.same) {
      dbAffected.push(id);
      separate(row, 'db_read_code_diff', dbDiff.why || `DB read-path modules changed: ${dbDiff.changed_files.join(', ')}`);
      continue;
    }
    const pair = A && B
      ? bodiesPairFor9b2(sc, key, A, B, trees.old, hashesOld, trees.new, hashesNew, { stage })
      : dualPairFor9b2(sc, { stage });
    if (pair.reason) { separate(row, pair.reason, pair.why); continue; }
    const { bodyA, bodyB, sceneSide } = pair;
    row.scene_side = sceneSide;
    if (identity) {
      const why = sameBridge(sc.bridge || {}, sceneSide === 'a' ? trees.old : trees.new, sceneSide === 'a' ? hashesOld : hashesNew);
      if (why) { separate(row, 'bridge_mismatch', why); continue; }
    }
    if (typeof sc.out?.brief !== 'string' || typeof sc.out?.turn !== 'string') {
      separate(row, 'origin_mismatch', 'missing recorded out.brief or out.turn');
      continue;
    }
    const ownTree = sceneSide === 'a' ? to : tn, ownBody = sceneSide === 'a' ? bodyA : bodyB;
    const ownBuilt = await rebuildScene(ownTree, run, id, { ...sc, body: ownBody }, 'new', { rebuildIndex: true });
    if (sc.mem_state && (!ownBuilt.cut || !ownBuilt.cut.ok)) {
      const want = sc.mem_cut?.file || sc.mem_cut;
      const why = !want ? 'missing mem_cut for mem_state'
        : `memory cut ${ownBuilt.cut?.count ?? 0} rows / last ${ownBuilt.cut?.lastId ?? null}, the scene had ${want.count} / ${want.lastId ?? null}`;
      separate(row, 'cut_mismatch', why);
      continue;
    }
    const kb = firstDiff(ownBuilt.brief, sc.out.brief), kt = firstDiff(ownBuilt.turn, sc.out.turn);
    if (kb >= 0 || kt >= 0) {
      const first_diff = kb >= 0
        ? { part: 'brief', at: kb, rebuilt: around(ownBuilt.brief, kb), recorded: around(sc.out.brief, kb) }
        : { part: 'turn', at: kt, rebuilt: around(ownBuilt.turn, kt), recorded: around(sc.out.turn, kt) };
      separate(row, 'origin_mismatch', 'original side rebuild does not match recorded out.brief/out.turn', { first_diff });
      continue;
    }
    if (sc.out.sys_hash != null && sc.out.sys_hash !== ownBuilt.sys_hash) {
      separate(row, 'origin_mismatch', `recorded sys_hash ${sc.out.sys_hash} does not match rebuilt ${ownBuilt.sys_hash}`, {
        first_diff: { part: 'sys_hash', rebuilt: ownBuilt.sys_hash, recorded: sc.out.sys_hash },
      });
      continue;
    }
    const frozen = frozenBlocksOf(sc);
    const pfBaseDiff = frozen.hasPfBlock && !sameSet(baseChestsOf(to, bodyA.stock), baseChestsOf(tn, bodyB.stock));
    const frontDep = frozen.front;
    const pfDep = frozen.pf || pfBaseDiff;
    const recentGameDep = frozen.recentGame;
    const shapeA = detectShape(bodyA.report), shapeB = detectShape(bodyB.report);
    const crossShape = shapeA !== shapeB;
    const flatA = toCanonicalFlat(bodyA.report).flat, flatB = toCanonicalFlat(bodyB.report).flat;
    const whyA = String(flatA.why_ended || ''), whyB = String(flatB.why_ended || '');
    const blockedOf = (shape, flat, gf) => {
      if (shape === 'four_zone' && gf?.v === 6 && gf.last != null && typeof gf.last.in_timeline === 'boolean') {
        return gf.last.in_timeline === true && gf.last.outcome === 'blocked';
      }
      return String(flat.why_ended || '').includes('막힘');
    };
    const blockedA = blockedOf(shapeA, flatA, bodyA.goal_facts);
    const blockedB = blockedOf(shapeB, flatB, bodyB.goal_facts);
    const hasBlock = blockedA || blockedB || whyA.includes('막힘') || whyB.includes('막힘');
    let rcDiff = false;
    if (!crossShape) {
      rcDiff = hasBlock
        && (whyA !== whyB
          || String(flatA.last_ended?.text || '') !== String(flatB.last_ended?.text || '')
          || String(flatA.goal?.text || '') !== String(flatB.goal?.text || ''));
    } else {
      const flatSide = shapeA === 'flat' ? { body: bodyA, flat: flatA, why: whyA } : { body: bodyB, flat: flatB, why: whyB };
      const fzSide = shapeA === 'four_zone' ? { body: bodyA, flat: flatA, why: whyA } : { body: bodyB, flat: flatB, why: whyB };
      const endedTextOf = (fl) => String(fl.last_ended?.text || (!fl.goal?.now ? fl.goal?.text : '') || '');
      const textA = endedTextOf(flatA), textB = endedTextOf(flatB);
      const flatLastTxt = endedTextOf(flatSide.flat);
      const fzLastTxt = endedTextOf(fzSide.flat);
      const isFarmBlock = (
        flatSide.body.goal_facts?.last?.do === 'farm'
        || fzSide.body.goal_facts?.last?.do === 'farm'
        || /farm|밭/.test(flatLastTxt)
        || /farm|밭/.test(fzLastTxt)
      );
      const flatBlocked = flatSide.why.includes('막힘');
      const fzBlocked = blockedOf('four_zone', fzSide.flat, fzSide.body.goal_facts);
      const hasResultChain = Boolean(sc.blocks?.resultChain && String(sc.blocks.resultChain).trim());
      if (isFarmBlock && (flatBlocked || fzBlocked || hasResultChain)) {
        if (flatBlocked !== fzBlocked) {
          rcDiff = true;
        } else {
          const normRefs = (r) => (r == null ? null : (Array.isArray(r) ? r : undefined));
          const refsA = normRefs(bodyA.goal_facts?.last?.fail_refs);
          const refsB = normRefs(bodyB.goal_facts?.last?.fail_refs);
          const bothRefs = refsA !== undefined && refsB !== undefined && JSON.stringify(refsA) === JSON.stringify(refsB);
          const shownIdsOf = (body) => {
            const gf = body.goal_facts;
            if (gf?.v === 6 && Array.isArray(gf.shown_fail_refs)) {
              return [...new Set(gf.shown_fail_refs.map((x) => x?.id).filter((id) => Number.isInteger(id) && id > 0))].sort((a, b) => a - b);
            }
            const ids = [];
            for (const r of gf?.last?.fail_refs || []) if (Number.isInteger(r?.id) && r.id > 0) ids.push(r.id);
            for (const r of gf?.stopped?.fail_refs || []) if (Number.isInteger(r?.id) && r.id > 0) ids.push(r.id);
            for (const ev of body.events_facts?.events || []) {
              for (const r of ev?.fail_refs || []) if (Number.isInteger(r?.id) && r.id > 0) ids.push(r.id);
            }
            return [...new Set(ids)].sort((a, b) => a - b);
          };
          const sameShownRefs = JSON.stringify(shownIdsOf(bodyA)) === JSON.stringify(shownIdsOf(bodyB));
          const sameLastText = textA === textB;
          const whereA = bodyA.goal_facts?.v === 6 ? String(bodyA.goal_facts.last?.where || '') : '';
          const whereB = bodyB.goal_facts?.v === 6 ? String(bodyB.goal_facts.last?.where || '') : '';
          const sameWhere = (!whereA || !whereB || whereA === whereB)
            && (!whereA || textB.includes(whereA) || whyB.includes(whereA))
            && (!whereB || textA.includes(whereB) || whyA.includes(whereB));
          const normWhyCore = (s) => String(s || '')
            .replace(/ · (?:방금|\d+(?:\.\d+)?(?:초|분|시간) 전|어제 \d{1,2}:\d{2}|\d{1,2}\/\d{1,2} \d{1,2}:\d{2})(?= —| ·|$)/g, ' · <t>')
            .replace(/\s*·\s*까닭은 last_decision\(보고 #\d+ 답\)/g, '')
            .replace(/ — 까닭은 last_decision\(보고 #\d+ 답\)\s*·\s*/g, ' — ')
            .replace(/ — 까닭은 last_decision\(보고 #\d+ 답\)$/g, '')
            .replace(/네 지난 답\(보고 #\d+\)의 까닭:\s*/g, '')
            .replace(/\s+/g, ' ')
            .trim();
          const sameWhyCore = normWhyCore(whyA) === normWhyCore(whyB);
          rcDiff = !(bothRefs && sameShownRefs && sameLastText && sameWhere && sameWhyCore);
        }
      } else {
        rcDiff = false;
      }
    }
    const rcDep = frozen.resultChain || rcDiff;
    if (frontDep || pfDep || rcDep || recentGameDep) {
      const reasons = [
        ...(frontDep ? ['front_report_dependent'] : []),
        ...(pfDep ? ['pf_report_dependent'] : []),
        ...(recentGameDep ? ['recentGame_report_dependent'] : []),
        ...(rcDep ? ['resultChain_report_dependent'] : []),
      ];
      const reason = reasons.length === 1 ? reasons[0]
        : (reasons.length === 2 && frontDep && pfDep ? 'front_pf_report_dependent' : reasons.join('+'));
      const names = [
        ...(frontDep ? ['front'] : []),
        ...(pfDep ? ['pf'] : []),
        ...(recentGameDep ? ['recentGame'] : []),
        ...(rcDep ? ['resultChain'] : []),
      ].join(' and ');
      separate(row, reason, `${names} depends on the report without per-side reproduction basis`, {
        reasons,
        origin_verified: true,
        frozen_report_dependent: frozen.declared,
      });
      continue;
    }
    const otherTree = sceneSide === 'a' ? tn : to, otherBody = sceneSide === 'a' ? bodyB : bodyA;
    const otherBuilt = await rebuildScene(otherTree, run, id, { ...sc, body: otherBody }, 'new', { rebuildIndex: true });
    if (sc.mem_state && (!otherBuilt.cut || !otherBuilt.cut.ok)) {
      const want = sc.mem_cut?.file || sc.mem_cut;
      const why = !want ? 'missing mem_cut for mem_state'
        : `memory cut ${otherBuilt.cut?.count ?? 0} rows / last ${otherBuilt.cut?.lastId ?? null}, the scene had ${want.count} / ${want.lastId ?? null}`;
      separate(row, 'cut_mismatch', why, { origin_verified: true });
      continue;
    }
    const o = sceneSide === 'a' ? ownBuilt : otherBuilt, n = sceneSide === 'b' ? ownBuilt : otherBuilt;
    const oldPrompt = promptText(o.brief, o.turn);
    const newPrompt = promptText(n.brief, n.turn);
    if (stage === '4zone') {
      const oldParsedRep = parsePromptReport(oldPrompt).report;
      const newParsedRep = parsePromptReport(newPrompt).report;
      const outShapeA = detectShape(oldParsedRep), outShapeB = detectShape(newParsedRep);
      if (outShapeA !== 'flat' || hasMixedFourZoneKeys(oldParsedRep) || outShapeB !== 'four_zone') {
        separate(row, 'invalid_4zone_shape', `rebuilt 4zone prompt reports must be old=flat, new=four_zone (got old=${outShapeA}, new=${outShapeB})`, { origin_verified: true });
        continue;
      }
    }
    const cmp = compareSides9b(o, n);
    row.comparable = true;
    row.origin_verified = true;
    row.same = cmp.ok;
    row.brief_same = cmp.brief_same;
    row.turn_same = cmp.turn_same;
    row.index_same = o.index === n.index;
    row.sys_hash = cmp.sys_hash;
    row.sys_hash_same = cmp.sys_hash_same;
    row.sys_hash_ok = cmp.sys_hash_ok;
    row.world_facts_v = { old: bodyA.world_facts?.v ?? null, new: bodyB.world_facts?.v ?? null };
    row.shape = { old: shapeA, new: shapeB };
    row.view_counts = { old: viewCountsOf(o.view), new: viewCountsOf(n.view) };
    row.brief_chunks = { old: o.chunks, new: n.chunks };
    row.flags = sc.flags || null;
    if (cmp.first_diff) row.first_diff = cmp.first_diff;
    const dir = path.join(out, id);
    fs.mkdirSync(dir, { recursive: true });
    const sha256Text = (s) => crypto.createHash('sha256').update(s, 'utf8').digest('hex');
    row.prompt_sha = { old: sha256Text(oldPrompt), new: sha256Text(newPrompt) };
    fs.writeFileSync(path.join(dir, 'old.txt'), oldPrompt);
    fs.writeFileSync(path.join(dir, 'new.txt'), newPrompt);
    writeJson(path.join(dir, 'meta.json'), { ...row, rev: revs });
  }
  const comparableRows = rows.filter((r) => (
    r.comparable
    && r.origin_verified === true
    && (stage !== '4zone' || (r.shape?.old === 'flat' && r.shape?.new === 'four_zone'))
  ));
  const uncomparableRows = rows.filter((r) => !r.comparable);
  const byReason = {}, reasonHits = {};
  for (const r of uncomparableRows) {
    byReason[r.reason] = (byReason[r.reason] || 0) + 1;
    for (const code of r.reasons || [r.reason]) reasonHits[code] = (reasonHits[code] || 0) + 1;
  }
  const compared = comparableRows.length, uncomparable = uncomparableRows.length;
  const buildSig = crypto.createHash('sha256').update(JSON.stringify({
    stage,
    prompts_dir: outDirName,
    revs,
    ids: comparableRows.map((r) => [r.id, r.sys_hash?.old ?? null, r.sys_hash?.new ?? null, r.prompt_sha?.old ?? null, r.prompt_sha?.new ?? null]),
  })).digest('hex').slice(0, 16);
  const res = {
    ok: kgc.ok && !revWhy.length && compared > 0 && (!strict || uncomparable === 0),
    stage,
    prompts_dir: outDirName,
    build_sig: buildSig,
    mode: a && b ? 'bodies' : 'dual',
    at: new Date().toISOString(),
    kg: kgc,
    revs,
    rev_why: revWhy,
    scenes: rows.length,
    compared,
    same: comparableRows.filter((r) => r.same).length,
    differ: comparableRows.filter((r) => !r.same).length,
    uncomparable,
    uncomparable_by_reason: byReason,
    uncomparable_reason_hits: reasonHits,
    uncomparable_scenes: uncomparableRows.map((r) => ({ id: r.id, reason: r.reason, reasons: r.reasons, why: r.why })),
    ...(!dbDiff.same ? {
      db_read_diff: { changed_files: dbDiff.changed_files, schema: dbDiff.schema, reasons: dbDiff.reasons, why: dbDiff.why, affected_scenes: dbAffected },
    } : {}),
    bad_bodies: badBodies,
    rows,
    ...(compared === 0 ? { why: 'no comparable scene' } : {}),
  };
  writeJson(resFile, res);
  return res;
}
