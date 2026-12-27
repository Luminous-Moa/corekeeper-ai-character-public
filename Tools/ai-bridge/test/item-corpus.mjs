import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createItemNames } from '../item-names.mjs';
import { DEFAULT_KG } from '../memstore.mjs';
import { loadTree, rebuildScene } from '../../prompt-compare/rebuild.mjs';
import { loadScene, sceneIds } from '../../prompt-compare/scene.mjs';
import { parsePrompt } from '../../prompt-compare/facts.mjs';

const root = fileURLToPath(new URL('../../../', import.meta.url));
const kg = process.env.KG_DATA || DEFAULT_KG;
const pulled = process.env.FZ1T01_PULLED || path.resolve(root, '../live-run/fz1-tpc/FZ1T01/pulled');
const plan = path.resolve(kg, '../../ai-bridge/logs/plan.jsonl');

// Remove only the protected fields from the parsed copy before scanning for item IDs.
// Splits recent.chat out from non-chat fields so slim chat secondary truncation never masks non-chat protected changes.
function takeProtected({ state: { world, work, body }, timeline, recent }) {
  const nonChat = [];
  function take(rows, ...keys) {
    for (const row of rows || []) for (const key of keys) {
      if (row && Object.hasOwn(row, key)) {
        nonChat.push([key, row[key]]);
        delete row[key];
      }
    }
  }
  take([world.host], 'name');
  take(world.visible_players, 'name');
  take(world.team?.members, 'name');
  take(timeline?.filter(e => e.kind === 'chat'), 'who', 'text', 'to');
  take(work.host_orders, 'text', 'note');
  take(body.open_requests, 'reply');
  take(timeline?.filter(e => e.kind === 'my_decision'), 'why');
  take(work.avoid, 'why');
  take(work.extra, 'why');
  const chat = [];
  for (const row of recent?.chat || []) {
    const entry = { id: row?.id };
    for (const key of ['who', 'text', 'to']) {
      if (row && Object.hasOwn(row, key)) {
        entry[key] = row[key];
        delete row[key];
      }
    }
    chat.push(entry);
  }
  return { nonChat, chat };
}

async function checkScenes(tree, names, runs) {
  const ids = new Set([...tree.game.byName].filter(([, key]) => tree.game.nodes[key].ko).map(([id]) => id));
  const displays = new Set([...ids].map(names.displayOf));
  function noDuplicates(text, id) {
    for (const m of text.matchAll(/(?=\(([^()\n]+(?:\([^()\n]+\))?)\))/g)) {
      if (displays.has(m[1]) && text.endsWith(m[1], m.index)) assert.fail(id + ' duplicate ' + m[1]);
    }
  }
  const sites = s => s.match(/Slime · 마지막/g)?.length || 0;
  let count = 0, biomes = 0, fields = 0, briefDelta = 0, turnDelta = 0, directDelta = 0;
  for (const run of runs) for (const id of sceneIds(run)) {
    const scene = loadScene(run, id);
    const original = parsePrompt(scene.out.turn).report;
    const direct = names.translateText(scene.out.turn, { protectedNames: names.protectedNames(original) });
    noDuplicates(direct, id);
    assert.equal(sites(direct), sites(scene.out.turn), id);
    biomes += sites(direct);
    directDelta += direct.length - scene.out.turn.length;
    // Rebuilt without opening a writable memory cut. The recorded turn had the memory index in it, the rebuilt one has none.
    const { brief, turn } = await rebuildScene(tree, run, id, { ...scene, mem_state: null });
    const { report } = parsePrompt(turn);
    const json = JSON.stringify(report);
    const origChatMore = Number(original.recent?.chat_more) || 0;
    const curChatMore = Number(report.recent?.chat_more) || 0;
    const kept = takeProtected(report);
    const origKept = takeProtected(original);
    assert.deepEqual(kept.nonChat, origKept.nonChat, id);
    if (report.wake?.slim === true && curChatMore > origChatMore) {
      assert.equal(kept.chat.length + (curChatMore - origChatMore), origKept.chat.length, `${id}: slim chat_more delta mismatch`);
      const origById = new Map(origKept.chat.map((e, i) => [e.id ?? `idx:${i}`, e]));
      for (let i = 0; i < kept.chat.length; i++) {
        const cur = kept.chat[i];
        const orig = origById.get(cur.id ?? `idx:${i}`);
        assert.ok(orig, `${id}: surviving chat id missing from original: ${JSON.stringify(cur)}`);
        assert.deepEqual(cur, orig, `${id}: surviving chat entry altered`);
      }
    } else {
      assert.deepEqual(kept.chat, origKept.chat, id);
    }
    fields += kept.nonChat.length + kept.chat.reduce((n, e) => n + Object.keys(e).length - 1, 0);
    assert.equal(sites(turn), sites(scene.out.turn) - sites(scene.blocks.index || ''), id);
    const text = brief + '\n' + turn.replace(json, () => JSON.stringify(report)).replaceAll('\\"', '"');
    noDuplicates(text, id);
    for (const m of text.matchAll(/\b[A-Z]\w*\b/g)) {
      if (!ids.has(m[0])) continue;
      const before = text.slice(Math.max(0, m.index - 12), m.index);
      const after = text.slice(m.index + m[0].length, m.index + m[0].length + 12);
      if (/(?:area|p):$/.test(before)) continue;
      if (/^(Slime|Larva)$/.test(m[0]) && (/^(에서| · 마지막|; 마지막 쓰러짐)/.test(after) || /지대\)·$/.test(before))) continue;
      assert.fail(id + ' remaining ID: ' + before + m[0] + after);
    }
    briefDelta += brief.length - scene.out.brief.length;
    turnDelta += turn.length - scene.out.turn.length;
    count++;
  }
  assert.equal(count, 193);
  assert.equal(biomes, 253);
  assert.ok(fields > 0);
  const mean = n => (n / count).toFixed(2);
  assert.ok(directDelta < 0);
  console.log('Recorded out.turn: X(X)=0, biomes=' + biomes + '/253, mean text-only delta ' + mean(directDelta));
  console.log('Reduced rebuild ' + count + '/193, X(X)=0, biomes=' + biomes + '/253, protected changes=0/' + fields
    + ', remaining IDs=0, mean chars delta vs recorded: brief ' + mean(briefDelta) + ', turn ' + mean(turnDelta)
    + ', total ' + mean(briefDelta + turnDelta));
  return count;
}

function checkAnswers(names) {
  let count = 0, changed = 0;
  for (const line of fs.readFileSync(plan, 'utf8').split('\n')) {
    if (!line.trim()) continue;
    const row = JSON.parse(line);
    if (!row.answer || row.ok === false || row.error) continue;
    const { answer } = row;
    const shown = structuredClone(answer);
    for (const step of [...(shown.plan ?? [shown.goal]), ...(shown.extra ?? [])]) {
      if (!step) continue;
      for (const k of ['item', 'second']) if (step[k]) step[k] = names.displayOf(step[k]);
      if (step.where) step.where = names.translateText(step.where);
    }
    for (const k of ['lock', 'valuable']) if (shown[k]) {
      shown[k] = Object.fromEntries(Object.entries(shown[k]).map(([id, v]) => [names.displayOf(id), v]));
    }
    for (const k of ['avoid', 'base']) for (const row of [shown[k]].flat()) {
      if (row?.at) row.at = names.translateText(row.at);
    }
    if (shown.about) shown.about = shown.about.map(key => key.startsWith('n:') ? names.translateText(key) : key);
    if (JSON.stringify(shown) !== JSON.stringify(answer)) changed++;
    const result = names.decodeAnswer(shown);
    assert.ok(!result.error, result.error);
    assert.deepEqual(result.drops, []);
    assert.deepEqual(result.answer, answer);
    count++;
  }
  assert.ok(changed > 0);
  console.log('plan.jsonl round trips=' + count + ', localized=' + changed + ', failures=0');
  return count;
}

const checkLivePlan = process.env.ITEM_CORPUS_LIVE_PLAN === '1' && fs.existsSync(plan);
let scenes = 0, answers = 0;
if (fs.existsSync(pulled) || checkLivePlan) {
  const tree = await loadTree(root, kg);
  const names = createItemNames(tree.game);
  if (fs.existsSync(pulled)) {
    const runs = ['bridge-logs', 'bridge-logs-f5'].map(dir => path.join(pulled, dir));
    scenes = await checkScenes(tree, names, runs);
  }
  if (checkLivePlan) answers = checkAnswers(names);
}
export const corpusSummary = !scenes && !answers ? 'corpus SKIPPED'
  : 'FZ1T01 ' + (scenes ? scenes + '/193' : 'SKIPPED') + ', plan answers ' + (answers ? answers + '/' + answers : 'SKIPPED');
