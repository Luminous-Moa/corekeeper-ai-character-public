// assemble.test.mjs — the one assembly of the first input (assemble.mjs), no CLI, no LLM:
//  1. plan.mjs decisions (assemble-drive.mjs: host_said, goal_done, back_up, periodic; no side block / every prefetched block
//     and the lasting block) send the same brief and turn as the bridge of e56cf7005 did with this brief.md (GOLDEN: their hashes there, its brief.md replaced by this one);
//  2. assemble() = the assembly plan.mjs did inline before it (ref below, those lines as they were), byte for byte, on the
//     live reports with their memory, every order of present blocks, the selection on / brief whole / off;
//  3. a selection that throws: the whole brief and the report as they are, sel null, selErr, the error;
//  4. Tools/prompt-compare/rebuild.mjs loads this assemble.mjs from the tree and its scene rebuild goes through it, giving
//     what its lines for a tree without it give.
// Run: node test/assemble.test.mjs   (needs the game graph: KG_DATA or Tools/knowledge/data)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { findGame, createMemoryOpener, memoryIndex } from '../memory.mjs';
import { viewForCall } from '../select-retrieve.mjs';
import { createSelector } from '../select.mjs';
import { reportTurn } from '../recall-loop.mjs';
import { assemble, BLOCK_ORDER } from '../assemble.mjs';
import { drive, liveWorld, liveReports, briefRawOf, SCENES, W, NOW } from './assemble-drive.mjs';
import { loadTree, rebuildScene } from '../../prompt-compare/rebuild.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const { game } = findGame();
if (!game) { console.log('assemble: needs the game graph (KG_DATA)'); process.exit(2); }

// ---- 1. the decisions against the golden hashes on assemble-drive.mjs (body.stock v2 without places/chests text fallback)
const GOLDEN = {
  'host_said/none': 'd8f1bfce034ef944', 'goal_done/none': '393d357aa26b45d1', 'back_up/none': '4e3c70b6931f3fdc', 'periodic/none': 'f725f369cf2bbf45',
  'host_said/all': 'cade5d5207cfe6c2', 'goal_done/all': '1e6688fa3caecff2', 'back_up/all': '76e28f83283b5214', 'periodic/all': 'cf576d376c7c08d6',
};
const hash = (x) => crypto.createHash('sha256').update(`${x.brief}\n===== TURN =====\n${x.turn}`).digest('hex').slice(0, 16);
const D = await drive();
for (const x of D) { const k = `${x.label}/${x.blocks ? 'all' : 'none'}`; ok(hash(x) === GOLDEN[k], `plan.mjs ${k}: brief + turn as the bridge of e56cf7005 (${hash(x)})`); }
{ const t = D.find((x) => x.label === 'goal_done' && x.blocks).turn;
  const at = ['prefetched (지난 판단', 'memory front block (goal_done)', `carried failures of ${W}/claude`, '이번 판단의 기억 찾아보기', 'lasting block of claude'].map((s) => t.indexOf(s));
  ok(at.every((i, k) => i > 0 && (k === 0 || i > at[k - 1])), `the blocks in the turn, in order: prefetch, front, carried failures, search note, lasting (${at.join(',')})`); }

// ---- 2. assemble() = the inline assembly of plan.mjs before it (plan.mjs of 6e676b5c5 and e56cf7005, the selection to reportTurn, with the
// prefetched string grown as it was: pf, front, then after the selection lastjoin and the carried failures)
function ref({ selector, body, briefOf, pk, report, ctx, name, index, noSearch, recvAt, blocks, searchNote, lastingBlock }) {
  let brief = briefOf(), prefetched = '';
  if (blocks.pf) prefetched = blocks.pf;
  if (blocks.front) prefetched = prefetched ? `${prefetched}\n\n${blocks.front}` : blocks.front;
  let sel = null, selErr = '', turnBody = body, facts = '', lead = '', numberLast = false;
  if (selector?.on()) {
    try {
      sel = selector.select({ pk, report, view: ctx?.view || null, name, hostName: ctx?.store.meta().hostName || '', prefetched: !!prefetched, recall: !!index || !noSearch, mem: ctx, nowSec: recvAt / 1000, stock: body.stock });
      turnBody = { ...body, report: sel.report }; facts = sel.facts;
      if (sel.brief) brief = sel.brief;
      if (sel.split) { lead = sel.varying || ''; numberLast = true; }
    } catch (e) { sel = null; turnBody = body; facts = ''; lead = ''; numberLast = false; brief = briefOf(); selErr = String(e?.stack || e).slice(0, 300); }
  }
  if (blocks.lastjoin) prefetched = prefetched ? `${prefetched}\n\n${blocks.lastjoin}` : blocks.lastjoin;
  const carried = blocks.failCarried; if (carried) prefetched = prefetched ? `${prefetched}\n\n${carried}` : carried;
  const baseTurn = reportTurn(turnBody, { index, prefetched, searchNote, facts, lead, numberLast, lasting: lastingBlock });
  return { brief, turn: baseTurn, prefetched, sel, selErr, turnBody, facts };
}
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'assemble-test-'));
const root = liveWorld(path.join(T, 'AIPlayers'), game);
const LIVE = liveReports(), briefRaw = briefRawOf(), whole = briefRaw.split('{{name}}').join('Claude');
const openMemory = createMemoryOpener(viewForCall);
const noMs = (l) => (l ? { ...l, ms: 0 } : l);
const sameOut = (a, b) => a.brief === b.brief && a.turn === b.turn && a.prefetched === b.prefetched && a.selErr === b.selErr && a.facts === b.facts
  && JSON.stringify(a.turnBody) === JSON.stringify(b.turnBody) && !!a.sel === !!b.sel && JSON.stringify(noMs(a.sel?.log)) === JSON.stringify(noMs(b.sel?.log));
// every subset of the four blocks (each block's text names it)
const SUBSETS = Array.from({ length: 16 }, (_, m) => Object.fromEntries(BLOCK_ORDER.filter((_, i) => m & (1 << i)).map((k) => [k, `${k} block\n두 줄`])));
const CFGS = [['selection on', {}], ['brief whole', { selectBrief: false }], ['selection off', { selectCut: false, selectFacts: false, selectBrief: false }]];
let n = 0, bad = [];
for (const [label, rid, trigger] of SCENES) {
  const report = { ...structuredClone(LIVE[rid].report), trigger };
  const body = { member: 'claude', world: W, report_id: +rid.slice(1), goal_rev: 22, report };
  const ctx = openMemory({ root, world: W, member: 'claude', game, report, recvAt: NOW * 1000, joinEnd: false, includeReportView: true, reportId: body.report_id });
  ctx.memTime = true;
  const index = memoryIndex(ctx), pk = `${W}/claude`;
  for (const [cl, cfg] of CFGS) {
    for (const blocks of SUBSETS) for (const lastingBlock of ['', 'lasting block']) for (const noSearch of [false, true]) {
      const searchNote = noSearch ? '이번 판단에는 기억 찾아보기(recall)를 쓸 수 없다(x).' : '이번 판단의 기억 찾아보기(recall): 최대 2번.';
      const s1 = createSelector({ game, briefRaw, cfg, logsDir: null }), s2 = createSelector({ game, briefRaw, cfg, logsDir: null });
      for (const s of [s1, s2]) s.note(pk, { goal: { do: 'craft' } });
      const o = ref({ selector: s1, body, briefOf: () => whole, pk, report, ctx, name: 'Claude', index, noSearch, recvAt: NOW * 1000, blocks, searchNote, lastingBlock });
      const a = assemble({ selector: s2, body, brief: whole, index, searchNote, lasting: lastingBlock, blocks },
        { pk, report, view: ctx.view || null, name: 'Claude', hostName: ctx.store.meta().hostName || '', recall: !!index || !noSearch, mem: ctx, nowSec: NOW, stock: body.stock });
      n++; if (!sameOut(a, o) || a.error) bad.push(`${label} ${cl} ${Object.keys(blocks).join('+') || '-'} ${lastingBlock ? 'lasting' : ''} ${noSearch ? 'nosearch' : ''}`);
    }
  }
}
ok(!bad.length && n === SCENES.length * CFGS.length * 16 * 4, `assemble = the inline assembly before it: ${n} cases (4 triggers × selection on / brief whole / off × 16 block sets × lasting × search), brief, turn, prefetched, sent report, facts, selection log`, bad.slice(0, 5).join(' | '));
{ const report = LIVE.r12.report, body = { report_id: 12, goal_rev: 22, report };
  const flag = (blocks) => { let f; assemble({ selector: { on: () => true, select: (x) => { f = x.prefetched; return { report, facts: '', brief: '', varying: '', split: false, log: {} }; } }, body, brief: whole, blocks }, { report }); return f; };
  ok(flag({ pf: 'p' }) === true && flag({ front: 'f' }) === true && flag({ lastjoin: 'l', failCarried: 'c' }) === false && flag({}) === false, 'the selection\'s prefetched flag: the prefetch or the front only (not the join-end block, not the carried failures)'); }

// ---- 3. a selection that throws: as with the selection off (the old fallback), and the log's selErr
{ const report = LIVE.r14.report, body = { report_id: 14, goal_rev: 22, report };
  const boom = { on: () => true, select: () => { throw new Error('boom in select'); } };
  const blocks = { pf: 'pf', lastjoin: 'lj' };
  const a = assemble({ selector: boom, body, brief: whole, index: 'idx', searchNote: 'note', lasting: 'L', blocks }, { report });
  const o = ref({ selector: boom, body, briefOf: () => whole, pk: '', report, ctx: null, name: 'Claude', index: 'idx', noSearch: true, recvAt: NOW * 1000, blocks, searchNote: 'note', lastingBlock: 'L' });
  ok(a.sel === null && a.brief === whole && a.turn === reportTurn(body, { index: 'idx', prefetched: 'pf\n\nlj', searchNote: 'note', lasting: 'L' }) && a.turnBody === body && a.facts === '',
    'a selection that throws: sel null, the whole brief, the report as it is in the turn');
  ok(/boom in select/.test(a.selErr) && a.selErr.length <= 300 && a.error?.message === 'boom in select' && a.selErr.split('\n')[0] === o.selErr.split('\n')[0] && sameOut({ ...a, selErr: '' }, { ...o, selErr: '' }), `selErr (the stack's head, ≤ 300) and the error; the rest as the old fallback (${a.selErr.split('\n')[0]})`);
  const s = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const b2 = { report_id: 3, goal_rev: 1, report: 'not an object' };
  const x = assemble({ selector: s, body: b2, brief: whole }, { report: b2.report });
  ok(x.sel === null && /the report is not an object/.test(x.selErr) && x.brief === whole && x.turn === reportTurn(b2, {}), 'select.mjs\'s own throw (a report that is not an object): the same fallback'); }

// ---- 4. rebuild.mjs: single assembly path through the tree's assemble.mjs
{ const REPO = path.resolve(HERE, '..', '..', '..');
  const t = await loadTree(REPO, null);
  ok(t.asm && t.asm.assemble === assemble, 'rebuild.mjs loadTree: the tree\'s assemble.mjs, the very function plan.mjs calls');
  let calls = 0; const spy = { ...t, asm: { assemble: (o, si) => { calls++; return t.asm.assemble(o, si); } } };
  const report = structuredClone(LIVE.r12.report);
  const sc = { world: W, member: 'claude', name: 'Claude', report_id: 12, goal_rev: 22, recvAt: NOW * 1000, mem_state: null,
    select_in: { on: true, switches: { cut: true, facts: true, brief: true }, memoryIndex: true, memTime: true, joinEnd: false, view0: null, hostName: '', lastKinds: ['craft'], prefetchedFlag: true, recall: true, nowSec: NOW },
    blocks: { index: 'index', pf: 'pf block', front: '', failCarried: 'carried', searchNote: 'note', lasting: 'lasting' }, body: { report } };
  const r1 = await rebuildScene(spy, T, 'x', sc);
  const directSel = createSelector({ game: null, briefRaw, cfg: { promptSelect: true, selectCut: true, selectFacts: true, selectBrief: true }, logsDir: null });
  directSel.note(`${W}/claude`, { plan: [{ do: 'craft' }] });
  const d1 = assemble({ selector: directSel, body: { report_id: 12, goal_rev: 22, report }, brief: whole, index: 'index', searchNote: 'note', lasting: 'lasting', blocks: { pf: 'pf block', front: '', lastjoin: '', failCarried: 'carried' } },
    { pk: `${W}/claude`, report, view: null, name: 'Claude', hostName: '', recall: true, mem: null, nowSec: NOW, stock: undefined, goalFacts: undefined });
  ok(calls === 1 && r1.brief === d1.brief && r1.turn === d1.turn && JSON.stringify(r1.chunks) === JSON.stringify(d1.sel?.log?.varying_ids || d1.sel?.log?.sections || null) && r1.turn.includes('pf block\n\ncarried'), `rebuildScene goes through assemble once and matches direct assemble (${r1.turn.length} chars)`);
  let threw = false; try { await rebuildScene({ ...t, asm: null }, T, 'x', sc); } catch { threw = true; }
  ok(threw, 'rebuildScene rejects a tree without assemble.mjs');
  const off = { ...sc, select_in: { ...sc.select_in, on: false } };
  const r2 = await rebuildScene(spy, T, 'x', off);
  const d2 = assemble({ selector: null, body: { report_id: 12, goal_rev: 22, report }, brief: whole, index: 'index', searchNote: 'note', lasting: 'lasting', blocks: { pf: 'pf block', front: '', lastjoin: '', failCarried: 'carried' } },
    { pk: `${W}/claude`, report, view: null, name: 'Claude', hostName: '', recall: true, mem: null, nowSec: NOW, stock: undefined, goalFacts: undefined });
  ok(calls === 2 && r2.brief === d2.brief && r2.turn === d2.turn && r2.chunks === null, 'and with the selection off'); }

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
