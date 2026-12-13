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
import { bridgeDir, cutFolder, loadScene, sceneIds, manifestOf, saveManifest, writeJson, checkKg } from './scene.mjs';
import { diffReports, clockOnly, parseGList, compareWireDirs, wireBodies, decodeWire } from './firstreport.mjs';
import { splitPromptParts } from './facts.mjs';

export const PROMPT_MODULES = ['select.mjs', 'select-retrieve.mjs', 'select-brief.mjs', 'recall-loop.mjs', 'memquery.mjs', 'memstore.mjs', 'memory.mjs', 'memderive.mjs', 'lastjoin.mjs'];
// the one assembly of the first input (assemble.mjs): a tree that has it builds the prompt with it; an older tree has none
export const ASSEMBLE_MODULE = 'assemble.mjs';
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
  const t = { tree, B, sel, ret, sb, rl, mq, ms, mem, md, lj, asm, game, tpl: fs.readFileSync(path.join(B, 'brief.md'), 'utf8') };
  trees.set(key, t);
  return t;
}

// bridge.mjs briefMode: the [[index]] / [[noindex]] parts by the memory index setting, the t sentence while memTime is on
function briefRaw(t, memoryIndex, memTime) {
  const b = t.tpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, memoryIndex ? '$1' : '').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, memoryIndex ? '' : '$1');
  return memTime ? t.mq.withTimeHelp(b, '- when ago_min:') : b;
}

// the member's memory context at the scene: the cut folder opened as the bridge's files path, the scene's clock on it
function openCut(t, run, id, sc) {
  const { root } = cutFolder(run, id, sc);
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
  const selector = t.sel.createSelector({ game: t.game, briefRaw: raw, cfg: { promptSelect: true, selectCut: !!sw.cut, selectFacts: !!sw.facts, selectBrief: !!sw.brief }, logsDir: null });
  if (si.lastKinds?.length) selector.note(pk, { plan: si.lastKinds.map((k) => ({ do: k })) });
  return selector;
}
const nowOf = (t, sc) => (typeof t.sel.asOfSec === 'function' ? t.sel.asOfSec(sc.body, sc.recvAt) : sc.select_in.nowSec);
export async function rebuildScene(t, run, id, sc, form = 'new', { strip = [] } = {}) {
  const si = sc.select_in, b = sc.blocks, body = sc.body;
  const report = stripPaths(form === 'old' && body.report_old ? body.report_old : form === 'mid' && body.report_mid ? body.report_mid : body.report || {}, strip);
  const stock = form === 'old' && body.stock_old ? body.stock_old : body.stock;
  const goalFacts = form === 'old' && body.goal_facts_old != null ? body.goal_facts_old : body.goal_facts;
  const eventsFacts = form === 'old' && body.events_facts_old != null ? body.events_facts_old : body.events_facts;
  const vitalsFacts = form === 'old' && body.vitals_facts_old != null ? body.vitals_facts_old : body.vitals_facts;
  const obsFacts = form === 'old' && body.obs_facts_old != null ? body.obs_facts_old : body.obs_facts;
  Object.assign(t.md.LINKS, si.links || {});
  const raw = briefRaw(t, si.memoryIndex, si.memTime);
  const whole = raw.split('{{name}}').join(sc.name);
  let brief = t.sb.isSlim(report) ? t.sb.slimBrief(whole) : whole;
  const ctx = sc.mem_state ? openCut(t, run, id, sc) : null;
  const side = typeof t.sel.readSideBundle === 'function' && ((ctx && si.widened_at_memory && t.game) || si.on)
    ? t.sel.readSideBundle({
      stock,
      goal_facts: goalFacts,
      events_facts: eventsFacts,
      gear_facts: body.gear_facts,
      vitals_facts: vitalsFacts,
      world_facts: body.world_facts,
      obs_facts: obsFacts,
    }, report)
    : null;
  if (ctx) {
    ctx.view = si.widened_at_memory && t.game
      ? (side
        ? t.ret.viewForCall(t.game, viewFromJson(si.view0), report, null, null, null, side)
        : t.ret.viewForCall(t.game, viewFromJson(si.view0), report, goalFacts, eventsFacts, obsFacts))
      : viewFromJson(si.view0);
  }
  const pk = `${sc.world}/${sc.member}`;
  const nowSec = nowOf(t, sc);
  const selectorOf = () => selectorFor(t, si, raw, pk);
  // lastjoin.mjs is pure: called again with this tree's report and the cut records (never kept from the scene)
  const lastjoinOf = () => (si.joinEnd && ctx && sc.lastjoin_in ? t.lj.lastJoinHint({ ev: ctx.store.rows(), report, nowSec, maxGapHours: sc.lastjoin_in.maxGapHours, hostName: si.hostName, skipWords: sc.lastjoin_in.skipWords }).block || '' : '');
  if (!t.asm) throw new Error(`tree ${t.tree} has no ${ASSEMBLE_MODULE}`);
  const lastjoin = lastjoinOf();
  const a = t.asm.assemble({ selector: si.on ? selectorOf() : null, body: { report_id: sc.report_id, goal_rev: sc.goal_rev, report }, brief, index: b.index, searchNote: b.searchNote, lasting: b.lasting, resultChain: b.resultChain || '',
    blocks: { pf: b.pf, front: b.front, lastjoin, failCarried: b.failCarried } },
    { pk, report, view: ctx?.view || null, name: sc.name, hostName: si.hostName || '', recall: !!si.recall, mem: ctx, nowSec, stock, goalFacts, eventsFacts, gearFacts: body.gear_facts, vitalsFacts, worldFacts: body.world_facts, obsFacts, ...(side ? { side } : {}) });
  if (a.error) throw a.error;   // a selection that throws stops the rebuild (the scene's own selection did not throw: select_in.on)
  return { brief: a.brief, turn: a.turn, sys_hash: sysHashOf(a.brief), report, cut: ctx?._cut || null, chunks: a.sel ? a.sel.log?.varying_ids || a.sel.log?.sections || null : null };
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
  const to = await loadTree(path.join(run, 'tree-old'), kgDir), tn = await loadTree(path.join(run, 'tree-new'), kgDir);
  fs.rmSync(path.join(run, 'prompts'), { recursive: true, force: true });
  const made = [];
  for (const id of kept.ids) {
    const sc = loadScene(run, id);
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
  writeJson(builtOf(run), { at: new Date().toISOString(), checks: checksHashOf(run), ids: made.map((m) => m.id) });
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
  const to = await loadTree(path.join(run, 'tree-old'), kgDir), tn = await loadTree(path.join(run, 'tree-new'), kgDir);
  const rows = [];
  for (const id of allNewIds) {
    const sc = loadScene(run, id), key = `${sc.world}|${sc.member}|${sc.report_id}`;
    const row = { id, report: key, member: sc.member, report_id: sc.report_id };
    rows.push(row);
    if (leftOutNew.has(id)) { row.ok = false; row.why = `checked-new left out: ${leftOutNew.get(id)}`; continue; }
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
    scenes: rows.length, compared, differ: rows.filter((r) => !r.ok).length, wire: { ok: wire.ok, pairs: wire.pairs, differ: wire.differ, bad: wire.bad, why: wire.why, rows: wire.rows.filter((r) => !r.ok) }, rows,
    ...(compared === 0 ? { why: 'no scene compared' } : {}) };
  writeJson(resFile, res);
  return res;
}
