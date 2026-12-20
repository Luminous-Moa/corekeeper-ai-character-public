// assemble-drive.mjs — decisions of plan.mjs createPlan with a fake chat (no CLI, no LLM) on the live fixture reports, for
// assemble.test.mjs: the first input (brief, turn) each decision sent, on the triggers host_said, goal_done, back_up and
// periodic, once with no side block and once with every prefetched block (a prefetch from the answer before, a memory front,
// the join-end path, carried failures) and the lasting block. Only this folder's ../ modules are imported, so the same file
// in another tree's test folder drives that tree (how the golden of assemble.test.mjs was taken). Needs the game graph.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { findGame, withTimeHelp } from '../memory.mjs';
import { createPlan } from '../plan.mjs';
import { createSelector } from '../select.mjs';
import { makePlanBody, makeSideBundle } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const W = 'd'.repeat(32), NOW = 1794320000, PLAY = 9000;
// the scenes: [label, live fixture report, trigger it is sent with]
export const SCENES = [['host_said', 'r12', 'host_said'], ['goal_done', 'r14', 'goal_done'], ['back_up', 'r13', 'back_up'], ['periodic', 'r13', 'periodic']];

export function liveWorld(root, game) {
  const id = (n) => +game.byName.get(n).slice(2);
  const dir = path.join(root, W, 'claude');
  fs.mkdirSync(dir, { recursive: true });
  fs.copyFileSync(path.join(HERE, 'fixtures', 'select-live-20261111-events.jsonl'), path.join(dir, 'events.jsonl'));
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: PLAY }));
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: ['CopperWorkbench', 'Furnace', 'CopperOre', 'Wood', 'InventoryChest'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] }));
  fs.writeFileSync(path.join(dir, 'memory.json'), JSON.stringify({ baseSet: true, baseXY: [-40, 10] }));
  return root;
}
export const liveReports = () => JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures', 'select-live-20261111.json'), 'utf8'));
export const briefRawOf = () => withTimeHelp(fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8').replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, ''), '- when ago_min:');

// -> [{label, blocks, brief, turn}] in order (each run: its own plan, selector and memory folder)
export async function drive() {
  const { game } = findGame();
  if (!game) throw new Error('assemble-drive: needs the game graph (KG_DATA)');
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'assemble-drive-'));
  const LIVE = liveReports(), briefRaw = briefRawOf(), out = [];
  try {
    for (const blocks of [false, true]) {
      const root = liveWorld(path.join(T, blocks ? 'all' : 'none'), game);
      const seen = [];
      // Each decision is new, even when two triggers reuse the same live fixture.
      let reportId = 12;
      const goalRev = 22;
      const side = blocks ? {
        front: { on: () => true, newOn: () => false, run: async ({ report }) => ({ block: `memory front block (${report.wake?.trigger})`, log: {} }), skip: () => {} },
        lastJoin: { on: () => true, maxGapHours: () => 6 },
        failRecheck: { on: () => true, takeCarried: (pk) => ({ text: `carried failures of ${pk}`, refs: [] }), run: async () => null },
        lasting: { usable: () => true, read: ({ member }) => ({ block: `lasting block of ${member}`, skipWords: null, log: { shown: true } }), take: () => null, shown: () => {}, apply: () => ({}) },
      } : {};
      const plan = createPlan({ MEMBERS: { claude: { cli: 'claude', name: 'Claude' } }, cfg: { prefetchTtlMin: 30, aiPlayers: root, memoryIndex: true, recall: true, recallBudget: {} },
        call: async (m, brief, turn) => { seen.push({ brief, turn }); return { ok: true, text: JSON.stringify({ decision: 'set', for: { report: reportId, goal_rev: goalRev }, goal: { do: 'craft', item: 'CopperMiningPick', count: 1 }, ...(blocks ? { prefetch: [{ q: 'CopperOre' }] } : {}) }), ms: 5, detail: '', usage: { input: 1, output: 1 } }; },
        game, briefFor: () => briefRaw.split('{{name}}').join('Claude'), busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: () => {}, recallLog: () => {},
        lat: { claude: [] }, p90Sec: () => 10, DEADLINE_SEC: 1e9, selector: createSelector({ game, briefRaw, cfg: {}, logsDir: null }), memTime: true, ...side });
      for (const [label, rid, trigger] of SCENES) {
        const n = seen.length;
        const rep = structuredClone(LIVE[rid].report);
        rep.wake = { ...(rep.wake || {}), trigger };
        await plan(makePlanBody({
          member: 'claude',
          world: W,
          report_id: reportId,
          goal_rev: goalRev,
          report: rep,
          sides: makeSideBundle(rep, {}, { include: ['goal_facts', 'events_facts', 'vitals_facts', 'world_facts'] }),
        }), NOW * 1000);
        out.push({ label, blocks, brief: seen[n]?.brief, turn: seen[n]?.turn });
        reportId++;
      }
    }
  } finally { fs.rmSync(T, { recursive: true, force: true }); }
  return out;
}
