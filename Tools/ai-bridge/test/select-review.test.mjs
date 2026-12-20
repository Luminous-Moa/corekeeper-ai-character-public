// Tests written for the findings of the independent review of prompt selection (2026-11-10,
// work/2026-11/2026-11-10-프롬프트선별-구현/review/검수.md). Each block was written before its fix and failed then.
// Run: node test/select-review.test.mjs   (the fact-line blocks need the game graph: KG_DATA or Tools/knowledge/data)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { findGame } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { createSelector } from '../select.mjs';
import { retrieve, viewForCall, loadTable } from '../select-retrieve.mjs';
import { dropRules, stripSoloCoop } from '../select-brief.mjs';
import { stockFrom, vitalsFrom, worldFrom, eventsFrom, goalFacts, gearFacts, makeReport } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const briefTpl = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const briefRaw = briefTpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '');
const table = loadTable();
const { game } = findGame();

// a small report; `order` is the host's open order
const CHEST = (at, what, ago = '1분') => `InventoryChest (${at}) 5칸, Gemini가 놓음: ${ago} 전에 열었을 때 빈 칸 2/18, 든 것 ${what}`;
const goalFactsOf = (r) => {
  const work = r?.state?.work || {};
  let now = null;
  const run = String(work.goal_now?.running || r?.recent?.experience?.running || '').match(/^(craft|smelt|gather):([A-Za-z0-9]+)(?:×(\d+))?/);
  const gt = String(work.goal_now?.text || ''), txt = gt.match(/\(([A-Za-z0-9]+)\) (\d+)개 (만들기|모으기)/);
  if (run) now = { do: run[1], item: run[2], count: run[3] ? +run[3] : (work.goal_now?.count || 0), mode: run[1] === 'smelt' ? (/꺼내기/.test(gt) && !/넣기/.test(gt) ? 'take' : 'put') : '', slot: -1 };
  else if (txt) now = { do: txt[3] === '만들기' ? 'craft' : 'gather', item: txt[1], count: +txt[2], mode: '', slot: -1 };
  const plan = [];
  for (const [at, list] of [['next', work.plan?.next], ['left', work.plan?.stopped?.left]]) {
    for (const s of Array.isArray(list) ? list : []) {
      const m = typeof s === 'string' && s.match(/^(craft|smelt|gather) ([A-Za-z0-9]+)(?: (\d+))?/);
      if (!m) continue;
      const mode = /mode=take/.test(s) ? 'take' : /mode=put/.test(s) ? 'put' : '';
      const count_is = /count_is=more\b/.test(s) ? 'more' : /count_is=total\b/.test(s) ? 'total' : '';
      plan.push({ do: m[1], item: m[2], count: m[3] ? +m[3] : 0, count_is, mode, slot: -1, at });
    }
  }
  const orders = [];
  const seen = new Set();
  const hostOrders = Array.isArray(work.host_orders) ? work.host_orders : [];
  for (const o of hostOrders) {
    if (!o || !Number.isInteger(o.id) || seen.has(o.id)) continue;
    seen.add(o.id);
    const text = String(o.text || '');
    const is_cmd = text.startsWith('/ai ');
    const cmd = text.match(/^\/ai goal .*?\(([A-Za-z0-9]+)\) (\d+)개 (만들기|모으기)/);
    orders.push({ id: o.id, state: o.state || '', text, is_cmd, ago_s: Number.isFinite(o.ago_s) ? o.ago_s : 0, unix: 0, goal: cmd ? { do: cmd[3] === '만들기' ? 'craft' : 'gather', item: cmd[1], count: +cmd[2] } : null });
  }
  const activeOrder = hostOrders.find((o) => o && o.active) || hostOrders[hostOrders.length - 1];
  const latest_order_id = activeOrder && Number.isInteger(activeOrder.id) ? activeOrder.id : 0;
  return goalFacts({ now, plan, latest_order_id, orders });
};
const gearFactsOf = (r) => {
  const body = r?.state?.body || {};
  const eq = String(body.inventory_actions?.equipment || '');
  const worn = [...new Set((eq.match(/[A-Z][A-Za-z0-9]{2,}/g) || []))];
  const handItem = (String(body.me?.hand || '').match(/^([A-Z][A-Za-z0-9]{2,})/) || [])[1] || '';
  const moShown = Array.isArray(body.maintain_options) && body.maintain_options.length > 0;
  const hasAlert = Array.isArray(r?.timeline) && r.timeline.some((e) => e && e.kind === 'gear_alert');
  return gearFacts({
    hand: { item: handItem, slot: handItem ? 0 : -1, wear: 'usable', broken: false, worn: false },
    worn,
    alert: { has: hasAlert },
    maintain_options: { shown: moShown, count: moShown ? body.maintain_options.length : 0 },
  });
};
const mk = (order, patch = {}) => {
  const base = makeReport({
    wake: { trigger: 'host_said' },
    timeline: order ? [{ kind: 'chat', id: 1, ago_s: 3, who: 'Luminous', host: true, to_me: true, text: order }] : [],
    state: {
      work: {
        goal_now: { text: '없음', by: 'none' },
        ...(order ? { host_orders: [{ id: 9, text: order, ago_s: 3, state: '받음', active: true }] } : {}),
      },
      body: {
        me: { hp: '100/100', hunger: 60, hand: 'WoodSword', tile: '0,0', bag: {}, gear: '곡괭이 3자루 중 쓸 수 있는 것 3자루' },
      },
      world: {
        can_do: { smelt: { 'station:Furnace@3,0': ['CopperBar: CopperOre 1개당 1개'] }, stations_in_view: [] },
        smelt_stations: ['station:Furnace@3,0: 입력 빈 칸'],
        places: ['base 기지 (0,0), 0칸', 'station:Furnace@3,0 본 제작대, 3칸', 'station:CopperWorkbench@4,0 본 제작대, 4칸'],
        places_more: {},
      },
    },
    recent: { experience: { recent: [], by_goal: [] } },
  });
  return makeReport({
    ...base,
    ...patch,
    wake: { ...base.wake, ...(patch.wake || {}) },
    timeline: patch.timeline ?? base.timeline,
    state: {
      work: { ...base.state.work, ...(patch.state?.work || {}) },
      body: { ...base.state.body, ...(patch.state?.body || {}), me: { ...base.state.body.me, ...(patch.state?.body?.me || {}) } },
      world: { ...base.state.world, ...(patch.state?.world || {}) },
    },
    recent: { ...base.recent, ...(patch.recent || {}) },
  });
};

if (!game) console.log('fact lines: SKIPPED (no KG data: set KG_DATA)');
else {
  const id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['CopperWorkbench', 'Furnace', 'WoodenWorkBench', 'CopperOre', 'Wood', 'InventoryChest', 'Mushroom', 'CopperBar', 'CopperMiningPick'].map(id), heldId: ['WoodMiningPick'].map(id) };
  const run = (r) => { const gf = goalFactsOf(r), ef = eventsFrom(r); return retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r, gf, ef), table, stock: stockFrom(r), goalFacts: gf, eventsFacts: ef, gearFacts: gearFactsOf(r), vitalsFacts: vitalsFrom(r), worldFacts: worldFrom(r) }); };
  const facts = (r) => run(r).facts.join('\n');

  // ---------------------------------------------------------------- A1. enough in the bag: met, and no word of a chest
  console.log('A1. the bag already holds enough');
  {
    const r = mk('@Gemini 구리 주괴 5개 제련해 줘', { state: { world: { chests: [CHEST('-32,30', 'CopperOre 22')] } } }); r.state.body.me.bag = { CopperOre: 20 };
    const F = facts(r);
    ok(/구리 광석\(CopperOre\) ×5 \[가방 20\/5 → 충족\]/.test(F) && !/꺼내/.test(F), 'a material the bag covers: "충족", nothing about taking from a chest', F);
    const r2 = mk('@Gemini 구리 주괴 5개 제련해 줘'); r2.state.body.me.bag = { CopperBar: 7 };
    const F2 = facts(r2);
    ok(/가방에 이미 7개 있음/.test(F2) && !/꺼내|만들어야|재료/.test(F2), 'the ordered thing is already in the bag: one line that says so, no recipe, no chest', F2);
    const r3 = mk('@Gemini 구리 광석 15개를 용광로에 넣어 제련해 줘. 넣고 나면 다른 일을 해 줘.', { state: { world: { chests: [CHEST('-32,30', 'CopperOre 22')] } } }); r3.state.body.me.bag = { CopperOre: 20 };
    ok(!/꺼내면 충족/.test(facts(r3)), 'c010 (ore named as the material, 20 in the bag): no "꺼내면 충족" line', facts(r3));
  }

  // ---------------------------------------------------------------- A2. every known chest counts; only what is lacking is opened
  console.log('A2. chests are summed; only the lacking amount is opened');
  {
    const two = [CHEST('1,1', 'CopperOre 10'), CHEST('2,2', 'Slime 3, CopperOre 10')];
    const F = facts(mk('@Gemini 구리 주괴 15개 제련해 줘', { state: { world: { chests: two } } }));
    ok(/구리 광석\(CopperOre\) ×15 \[가방 0\/15, 아는 상자 합\(남의 몫 포함\)에 20 → 꺼내면 충족\]/.test(F) && !/모자람/.test(F), 'two chests with 10 + 10 for 15: the mod\'s know scope sum (body.stock), judged by it', F);
    const F2 = facts(mk('@Gemini 구리 곡괭이 3개 만들어 줘', { state: { world: { chests: [CHEST('1,1', 'CopperBar 1, Wood 48'), CHEST('2,2', 'CopperBar 2')] }, body: { me: { hp: '100/100', bag: { CopperBar: 1 }, gear: '' } } } }));
    ok(/구리 주괴\(CopperBar\) ×6 \[가방 1\/6, 아는 상자 합\(남의 몫 포함\)에 3 → 2개 모자람 · 만드는 법은 아래 줄\]/.test(F2) && /구리 주괴\(CopperBar\) ×2 만들기\(위 재료의 모자란 양\).*구리 광석\(CopperOre\) ×2 /.test(F2), '6 bars needed, 1 in the bag and 3 in chests: the next line is for the 2 that lack, with ore for 2', F2);
    const F3 = facts(mk('@Gemini 상자 15개를 (-40,10) 주변에 놓아 줘', { state: { world: { chests: [CHEST('1,1', 'InventoryChest 6'), CHEST('2,2', 'InventoryChest 7')] }, body: { me: { hp: '100/100', bag: { InventoryChest: 3 }, gear: '' } } } }));
    ok(!/얻기|만들기|나무\(Wood\)/.test(F3), 'an order to place 15 chests (3 in the bag, 13 in chests): no line about crafting chests', F3);
  }

  // ---------------------------------------------------------------- A3. grouped chests: the count is the stock's, not the line's
  console.log('A3. chests grouped by area');
  {
    const g = ['area:-32,32,16 상자 12개, 가장 가까운 것 4칸 — 열어 본 것 9개, 마지막으로 열었을 때 음식이 든 상자 1개(Mushroom); 상자별 내용은 그 구역에 가서 봄'];
    const r = mk('@Gemini 구리 주괴 5개 제련해 줘', { state: { world: { chests: g } } });
    const F = retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r, goalFactsOf(r), eventsFrom(r)), table, stock: stockFrom(r, { items: { CopperOre: 9 } }), goalFacts: goalFactsOf(r), eventsFacts: eventsFrom(r) }).facts.join('\n');
    ok(/구리 광석\(CopperOre\) ×5 \[가방 0\/5, 아는 상자 합\(남의 몫 포함\)에 9 → 꺼내면 충족\]/.test(F) && !/열어 본 상자에는 없음|구역으로 묶여/.test(F), 'chests grouped by area in the report: the mod still counts them in body.stock — the count is said, never "열어 본 상자에는 없음"', F);
  }

  // ---------------------------------------------------------------- A4. what counts as wanted
  console.log('A4. only the object of a verb of obtaining is wanted');
  {
    const seeds = (r) => run(r).seeds.map((s) => s.name);
    const o1 = mk('@Gemini 상자에 든 구리 광석 3개를 용광로에 넣어 제련해 줘.');
    ok(!seeds(o1).includes('InventoryChest') && !seeds(o1).includes('Furnace') && !/상자\(InventoryChest\)/.test(facts(o1)), '"상자에 든 … 용광로에 넣어": the chest and the furnace are places, not wanted (c051)', `${seeds(o1)} / ${facts(o1)}`);
    const o2 = mk('@Gemini 버섯 야수 잡아줘');
    ok(seeds(o2).length === 0 && facts(o2) === '', '"버섯 야수 잡아줘": nothing wanted, no fact line (c006)', `${seeds(o2)} / ${facts(o2)}`);
    const o3 = mk('@Gemini 구리 주괴 5개 말고 3개만 만들어 줘');
    ok(!/×5/.test(facts(o3)), '"5개 말고 3개만": the amount is not read as 5', facts(o3));
    const o4 = mk('@Gemini 구리 곡괭이 만들어 줘');
    ok(seeds(o4).includes('CopperMiningPick') && /구리 곡괭이\(CopperMiningPick\).*만들기\(지시 9[^)]*수량 없음: 1개분/.test(facts(o4)), 'no amount in the order: the line says it is for one', facts(o4));
    const o5 = mk('@Gemini 구리 광석을 용광로에 넣어 구리 주괴 5개를 제련해 줘.');
    ok(seeds(o5).join() === 'CopperBar' && /구리 주괴\(CopperBar\) ×5 만들기\(지시 9/.test(facts(o5)), 'material named first, product with the verb: only the product is wanted', `${seeds(o5)} / ${facts(o5)}`);
    const o6 = mk(null, { state: { work: { goal_now: { text: 'CopperMiningPick(CopperMiningPick) 1개 만들기', by: 'host', count: 1, running: 'craft:CopperMiningPick×1(호스트) 0초째' }, step: { acquired: 0, count: 1, left: 1 } } } });
    o6.state.body.me.bag = { CopperMiningPick: 2 };
    ok(seeds(o6).join() === 'CopperMiningPick' && /구리 곡괭이\(CopperMiningPick\) ×1 만들기\(지금 목표; 가방에 지금 2개\)/.test(facts(o6)), 'a craft goal with 1 left: the recipe for 1, whatever the bag holds (the program counts what is made)', facts(o6));
    const o7 = mk(null, { state: { work: { goal_now: { text: 'CopperOre(CopperOre) 10개 모으기', by: 'host', count: 10, running: 'gather:CopperOre×10(호스트) 0초째' }, step: { acquired: 0, count: 10, left: 10 } }, world: { chests: [CHEST('-32,30', 'CopperOre 22', '7분')] } } });
    ok(/모으는 것\(지금 목표\) 구리 광석\(CopperOre\) — 남은 양 10, 가방에 0개, 아는 상자 합\(남의 몫 포함\)에 22/.test(facts(o7)) && !/꺼내면 충족|캐거나/.test(facts(o7)), 'a gather goal: what is held, no "꺼내면 충족", no guess about where it comes from', facts(o7));
    const o8 = mk('@Gemini 안전한 곳에서 쉬어', { state: { work: { craft_needed: 'WoodSword(무기가 없음): 제작대 CopperWorkbench (-3,1) 4.0칸 실제 레시피 재료 Wood 5개 더 필요' }, world: { chests: [CHEST('-32,30', 'Wood 31')] } } });
    ok(facts(o8) === '', 'craft_needed is the mod\'s own note: it does not make a "바라는 것" line (c009)', facts(o8));
  }

  // ---------------------------------------------------------------- A5. order <-> record: the same item only; small wording
  console.log('A5. records, wording');
  {
    const r = mk('@Gemini 구리 광석 5개 캐 줘', { recent: { experience: { recent: ['2분 전 smelt:CopperBar×5(LLM) → 완료, 13초, Slime에서'], by_goal: [] } } });
    r.state.work.host_orders[0].ago_s = 600; r.state.work.host_orders[0].state = '따름';
    ok(!/완료 기록/.test(facts(r)), 'an order about ore is not linked to a record about bars', facts(r));
    const many = Array.from({ length: 7 }, (_, i) => `${i + 1}분 전 smelt:CopperBar×5(LLM) → 완료, 13초, Slime에서`);
    const r2 = mk('@Gemini 구리 주괴 5개를 제련해 줘', { recent: { experience: { recent: many, by_goal: [] } } }); r2.state.work.host_orders[0].ago_s = 3600; r2.state.work.host_orders[0].state = '따름';
    ok(!/완료 기록|기억 기록/.test(facts(r2)), 'matching record lines alone (no memory graph) are not stated as the work of the order', facts(r2));
    const pl = ['station:Furnace@3,0 본 제작대, 3칸', 'station:Furnace@30,0 본 제작대, 30칸', 'station:Furnace@60,0 본 제작대, 60칸'];
    const r3 = mk('@Gemini 구리 주괴 5개를 제련해 줘', { state: { world: { places: pl, smelt_stations: [], can_do: {} } } });
    ok(/station:Furnace@3,0.*외 1곳/.test(facts(r3)), 'more than 2 known stations: the line says how many more', facts(r3));
    const kn2 = { seenId: ['CopperOre'].map(id), heldId: ['CopperMiningPick'].map(id) };
    const rClosed = mk('@Gemini 구리 곡괭이 만들어 줘', { state: { world: { places: [], smelt_stations: [], can_do: {} } } });
    const closed = retrieve(rClosed, { game, view: kg.openView(game, kn2), table, goalFacts: goalFactsOf(rClosed), eventsFacts: eventsFrom(rClosed) }).facts.join('\n');
    const none = facts(mk('@Gemini 구리 주괴 5개를 제련해 줘'));
    ok(/만드는 법은 아직 모름/.test(closed) && /구리 광석\(CopperOre\)[^\]]*만드는 법은 아직 모름/.test(none) && !/게임 자료에 없음|캐거나 주워/.test(closed + none), 'a recipe the character may not see and a thing with no recipe read the same ("아직 모름"); no guess', `${closed}\n${none}`);
    const dn = mk(null, { wake: { trigger: 'back_up' }, recent: { downs: ['2026-11-04 09:07:42 (-6.0,-2.0) 적 근처', '2026-11-05 09:07:42 (-5.0,-2.0) 적 근처', '2026-11-10 18:50:00 (-6.5,-1.0) 적 근처', '2026-11-10 18:56:43 (-5.6,-1.9) 적 근처'].map((text, i) => ({ id: i + 1, text })) } });
    ok(/마지막 쓰러짐 앞 24시간에 2번.*전체\(2026-11-04 09:07:42 ~ 2026-11-10 18:56:43\)로는 4번/.test(facts(dn)), 'repeated downs: the recent ones and the whole record are told apart', facts(dn));
    const pm = mk('@Gemini 구리 주괴 5개를 제련해 줘', { state: { world: { places: [], smelt_stations: [], can_do: {}, places_more: { station: 3 } } } });
    ok(/places가 줄어서 옴/.test(facts(pm)) && !/아는 곳 없음/.test(facts(pm)), 'places came shortened (places_more): the station is "not in this input", not "아는 곳 없음"', facts(pm));
  }
}

// ---------------------------------------------------------------- B. the brief: recall, the mode rule
console.log('B. brief sections');
{
  const { splitBrief, composeBrief } = await import('../select-brief.mjs');
  const S = splitBrief(briefRaw);
  const per = mk(null, { wake: { trigger: 'periodic' } });
  const withIdx = composeBrief(S, { report: per, name: 'Gemini', recall: true }), noIdx = composeBrief(S, { report: per, name: 'Gemini', recall: false });
  ok(withIdx.sections.includes('b.recall') && withIdx.brief.includes('## 기억 찾아보기') && noIdx.sections.includes('b.recall') && noIdx.brief === withIdx.brief, 'plan-cache: the recall section is fixed — in the system prompt of every call, with or without the index and the "최대 N번" line in the turn');
  { const map = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8')); map.chunks.find((c) => c.id === 'b.recall').fixed = false;
    const S1 = splitBrief(briefRaw, map), w1 = composeBrief(S1, { report: per, name: 'Gemini', recall: true }), n1 = composeBrief(S1, { report: per, name: 'Gemini', recall: false });
    ok(w1.varying.includes('## 기억 찾아보기') && !w1.brief.includes('## 기억 찾아보기') && n1.dropped.includes('b.recall'), 'with its fixed flag taken away the recall section goes with the index again: carried when it is in the turn, dropped only when it is not'); }
  // plan.mjs tells the selector whether the turn has them
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-review-')), W = 'b'.repeat(32), dir = path.join(T, W, 'gemini');
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'events.jsonl'), JSON.stringify({ id: 1, sess: 's', t: 1, play: 100, world: W, char: 'gemini', kind: 'down', run: null, ents: ['enemy:Caveling', 'cell:-5,7', 'area:Slime'], src: 'game', d: { cause: 'x (-70.2,120.4) y', enemies: ['Caveling'], c: { hp: 100, tlv: 1, wlv: 1, alv: 0 } } }) + '\n');
  const { createPlan } = await import('../plan.mjs');
  const got = [], turns = [];
  const stub = { on: () => true, note: () => {}, select: (a) => { got.push(a); return { report: a.report, brief: null, facts: '', log: { on: true } }; } };
  const mkPlan = (recall) => createPlan({ MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } }, cfg: { prefetchTtlMin: 30, aiPlayers: T, memoryIndex: recall, recall, recallBudget: {} }, call: async (m, b, turn) => { turns.push(turn); return { ok: true, text: '{"decision":"hold"}', ms: 1, detail: '' }; }, game: null,
    briefFor: () => 'BRIEF', busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: () => {}, recallLog: () => {}, lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, selector: stub });
  await mkPlan(true)({ member: 'gemini', world: W, report_id: 1, goal_rev: 1, report: per });
  await mkPlan(false)({ member: 'gemini', world: W, report_id: 2, goal_rev: 1, report: per });
  ok(got[0]?.recall === true && turns[0].includes('memory_index') && turns[0].includes('최대 2번') && got[1]?.recall === false && !turns[1].includes('memory_index'), 'plan.mjs: recall is true exactly when the turn carries the index or allows a search');
  fs.rmSync(T, { recursive: true, force: true });
  ok(!fs.readFileSync(path.join(HERE, '..', 'select.mjs'), 'utf8').includes("decision === 'recall'"), 'the dead "recall answer" memory is gone (a recall never reaches note())');
  { const mapM = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8')); mapM.chunks.find((c) => c.id === 'b.do.maintain').fixed = false;
    const Sm = splitBrief(briefRaw, mapM), bm = composeBrief(Sm, { report: mk('@Gemini 구리 주괴 5개 제련해 줘'), name: 'Gemini', recall: true });
    ok(S.chunks.some((c) => c.id === 'b.do.modes') && bm.dropped.includes('b.do.maintain') && bm.brief.includes('  - mode/second 누락'), 'the mode/second rule line is its own chunk: carried without the maintain section while another section that uses mode is carried'); }
}

// ---------------------------------------------------------------- C. places: by kind, not "the nearest 12"
console.log('C. places');
{
  const { cutReport } = await import('../select-report.mjs');
  const places = ['base 기지 (0,0), 0칸', 'core 코어 (0,0), 0칸', 'farm 공용 밭 6칸, 3칸'];
  for (let i = 1; i <= 92; i++) places.push(`water:${i},1 물, ${i}칸`);
  for (let i = 0; i < 100; i++) places.push(`ore:CopperOre@${100 + i},5 광석 벽, ${20 + i}칸, 9분 전에 봄`);
  for (let i = 0; i < 30; i++) places.push(`ore:TinOre@${300 + i},5 광석 벽, ${200 + i}칸, 9분 전에 봄`);
  const keepAll = ['chest:InventoryChest@-32,30 내가 놓은 상자, 140칸', 'chest:CopperChest@-32,-1 공용 상자, 141칸', 'pot:CookingPot@-32,33 내 솥, 142칸', 'station:Furnace@-18,38 본 제작대, 150칸', 'station:SalvageAndRepairStation@120,90 본 제작대, 150칸', 'station:UpgradeForge@121,90 본 제작대, 151칸', 'door:WoodDoor@5,5 문, 160칸'];
  places.push(...keepAll);
  const r = mk(null, { wake: { trigger: 'gear_worn' }, state: { world: { places } } });
  const { report: out, cuts } = cutReport(r, {});
  const p = out.state.world.places, mark = p.at(-1);
  ok(keepAll.every((x) => p.includes(x)) && ['base', 'core', 'farm'].every((x) => p.some((l) => l.startsWith(x + ' '))), 'stations, chests, pots, doors, base, core, farm stay however far (they are the where of goto·place·maintain·smelt)', p.filter((l) => !/^(water|ore)/.test(l)).join(' | '));
  ok(p.filter((l) => l.startsWith('water:')).length === 2 && p.includes('water:1,1 물, 1칸') && p.filter((l) => l.startsWith('ore:CopperOre')).length === 6 && p.filter((l) => l.startsWith('ore:TinOre')).length === 6, 'the many kinds are cut to the nearest: water 2, each ore 6', `${p.length}`);
  ok(/전체 232개 중 \d+개만 실음/.test(mark) && /water 92개 중 2개/.test(mark) && /ore:CopperOre 100개 중 6개/.test(mark) && /ore:TinOre 30개 중 6개/.test(mark) && cuts.find((c) => c.id === 'places'), 'the mark says how many of each cut kind are carried', mark);
}

// ---------------------------------------------------------------- D. the fixed list of goal.do and brief.md
console.log('D. the list of every goal.do');
{
  const { splitBrief, composeBrief } = await import('../select-brief.mjs');
  const S = splitBrief(briefRaw);
  const head = composeBrief(S, { report: mk('x'), name: 'Gemini', recall: true }).brief.split('## 이번 보고에 맞춰 붙인 부분')[0];
  const doBlock = head.slice(head.indexOf('goal.do 전체 목록'), head.indexOf('위 설명에 없는 조건부 규칙은'));
  const lines = doBlock.split('\n').filter((l) => /^- .+\([a-z_·]+\): /.test(l));
  const lineOf = (k) => lines.find((l) => new RegExp(`\\((?:[a-z_·]*·)?${k}(?:·[a-z_·]*)?\\): `).test(l)) || '';
  ok(lines.length >= 15 && lines.every((l) => l.split(' · ').length === 3 && l.includes(' · 얻는 것: ') && l.includes(' · 필요한 것: ')), 'every line has the same three parts');
  ok(/게임 쪽이/.test(lineOf('craft')) && !/손 제작이 아니면 놓여 있는 제작대/.test(lineOf('craft')), 'craft: as brief.md says, the wood workbench and the button workbenches made on it are set up by the game', lineOf('craft'));
  ok(!/곡괭이/.test(lineOf('gather')), 'gather: no pickaxe requirement that brief.md does not state', lineOf('gather'));
  ok(/mode마다/.test(lineOf('farm')) && /recover/.test(lineOf('maintain')), 'farm: what is needed is told per mode; maintain names recover too', `${lineOf('farm')} | ${lineOf('maintain')}`);
  ok(!lines.some((l) => /끝은 step\.stop/.test(l)), 'no line carries an ending note that others of the same rule lack');
  // the kinds brief.md has = the kinds the list has
  const raw = briefRaw.replace(/^\uFEFF/, '');
  const doLine = raw.split(/\r?\n/).find((l) => l.startsWith('- goal.do:')) || '';
  const fromDo = (doLine.slice(0, doLine.indexOf('. ')).match(/(?:^- goal\.do: | \/ )([a-z_]+)/g) || []).map((x) => x.replace(/^- goal\.do: | \/ /, ''));
  const usage = raw.slice(raw.indexOf('- goal.do:'), raw.indexOf('- say는'));   // the usage lines under the goal.do line
  const fromSubs = [...usage.matchAll(/^  - ([a-z_]+(?:\/[a-z_]+)?)[:(]/gm)].flatMap((m) => m[1].split('/')).filter((k) => k !== 'mode' && k !== 'second');
  const invLine = raw.split(/\r?\n/).find((l) => l.startsWith('- 가방·장비 목표는')) || '';
  const fromInv = [...invLine.matchAll(/(?:: |, )([a-z]+)\(/g)].map((m) => m[1]);
  const inBrief = new Set([...fromDo, ...fromSubs, ...fromInv]), inList = new Set(lines.flatMap((l) => l.match(/\(([a-z_·]+)\): /)[1].split('·')));
  ok(fromDo.length >= 11 && fromInv.includes('give') && [...inBrief].every((k) => inList.has(k)) && [...inList].every((k) => inBrief.has(k)), 'the list has exactly the goal.do kinds brief.md names (the goal.do line, its usage lines, the bag·gear rule)', `brief only: ${[...inBrief].filter((k) => !inList.has(k))} / list only: ${[...inList].filter((k) => !inBrief.has(k))}`);
}

// ---------------------------------------------------------------- E. three switches; off = the base commit's bytes
console.log('E. switches');
{
  const { createPlan } = await import('../plan.mjs');
  const BASE = 'bcf3f6eb';   // ai-character before prompt selection
  const big = (order) => { const r = mk(order, { state: { world: { chests: [CHEST('-32,30', 'CopperOre 22')] } } }); r.state.world.places = [...r.state.world.places, ...Array.from({ length: 150 }, (_, i) => `ore:CopperOre@${100 + i},5 광석 벽, ${20 + i}칸, 9분 전에 봄`)]; return r; };
  const rep = big('@Gemini 구리 주괴 5개 제련해 줘'), rep2 = big('@Gemini 나 따라와'); rep2.wake.trigger = 'periodic';
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-switch-'));
  const sel = (cfg, files = []) => { const d = fs.mkdtempSync(path.join(T, 'logs-')); for (const f of files) fs.writeFileSync(path.join(d, f), ''); return createSelector({ game, briefRaw, cfg, logsDir: d }); };
  const run = (s, r = rep) => s.select({ pk: 'w/gemini', report: r, view: null, name: 'Gemini', recall: true, goalFacts: goalFactsOf(r), eventsFacts: eventsFrom(r) });
  const all = run(sel({}));
  ok(all.log.switches && all.log.switches.cut && all.log.switches.facts && all.log.switches.brief && all.log.cuts.length === 1 && all.varying.startsWith('## 이번 보고에 맞춰 붙인 부분') && all.split === true, 'default: all three on, and the log says so', JSON.stringify(all.log.switches));
  for (const [how, s] of [['config selectCut:false', sel({ selectCut: false })], ['file select-cut.off', sel({}, ['select-cut.off'])]]) {
    const o = run(s);
    ok(o.log.switches?.cut === false && o.log.cuts.length === 0 && JSON.stringify(o.report.state.world.places) === JSON.stringify(rep.state.world.places) && o.varying.startsWith('## 이번 보고에 맞춰 붙인 부분') && !o.brief.includes('전체 N개 중 M개만 실음') && (!game || o.facts !== ''), `${how}: no list is cut (and the brief does not speak of cut lists); facts and section selection still on`);
  }
  for (const [how, s] of [['config selectFacts:false', sel({ selectFacts: false })], ['file select-facts.off', sel({}, ['select-facts.off'])]]) {
    const o = run(s);
    ok(o.log.switches?.facts === false && o.facts === '' && o.log.seeds.length === 0 && o.log.cuts.length === 1 && !o.brief.includes('프로그램이 찾아 넣은 사실') && o.log.sections.includes('b.do.smelt'), `${how}: no search, no fact lines (and the brief does not speak of them); lists still cut, sections still selected`);
  }
  for (const [how, mkS] of [['config selectBrief:false', () => sel({ selectBrief: false })], ['file select-brief.off', () => sel({}, ['select-brief.off'])]]) {
    const o = run(mkS()), o2 = run(mkS(), rep2);
    const whole = briefRaw.replace(/^\uFEFF/, '').replace(/\r\n/g, '\n').trimEnd().split('{{name}}').join('Gemini');
    const wholeSolo = stripSoloCoop(whole, rep);
    const teamRep = { ...rep, state: { ...rep.state, world: { ...rep.state.world, team: { members: [{ name: 'Claude', goal: '나무' }] } } } };
    const ot = run(mkS(), teamRep);
    ok(o.log.switches?.brief === false && o.brief.startsWith(wholeSolo) && !o.brief.includes('coop') && ot.brief.startsWith(whole) && o.brief.slice(wholeSolo.length).includes('goal.do 전체 목록') && !o.brief.includes('이번 보고에 맞춰 붙인 부분') && !o.brief.includes('아래에 붙는다') && o.varying === '' && o.split === false && o.log.sections === null, `${how}: solo omits coop from whole brief, multi-AI keeps full whole brief (no varying part)`);
    ok(o.brief === o2.brief && o.log.cuts.length === 1, `${how}: the brief is the same bytes in two different calls; lists still cut`);
  }
  const off3 = [sel({ selectCut: false, selectFacts: false, selectBrief: false }), sel({}, ['select-cut.off', 'select-facts.off', 'select-brief.off']), sel({ promptSelect: false }), sel({}, ['prompt-select.off'])];
  ok(off3.every((s) => s.on() === false) && sel({ selectCut: false, selectFacts: false }).on() === true, 'all three off (by config or by files) is off, like the master switch');

  // the bytes of the base commit: its own plan.mjs, against this branch with everything off. Both are given this
  // branch's brief.md (2026-11-11: brief.md itself was reworded after the live run — the equip/hold item rule and the
  // place example — so the base commit's own brief.md is no longer the text to compare; what must hold is that with
  // everything off the whole brief.md and the whole report go out exactly as the code before prompt selection sent them)
  const B = path.join(T, 'base'); fs.mkdirSync(B);
  const ar = spawnSync('git', ['archive', BASE, 'Tools/ai-bridge', 'Tools/knowledge'], { cwd: path.resolve(HERE, '..', '..', '..'), maxBuffer: 1 << 28 });
  const un = ar.status === 0 ? spawnSync('tar', ['-x', '-f', '-'], { cwd: B, input: ar.stdout }) : { status: 1 };
  if (ar.status !== 0 || un.status !== 0) console.log(`  (base commit ${BASE} could not be read with git archive + tar: the byte comparison is SKIPPED)`);
  else {
    const baseDir = path.join(B, 'Tools', 'ai-bridge');
    const basePlan = (await import(pathToFileURL(path.join(baseDir, 'plan.mjs')).href)).createPlan;
    const mode = (t) => t.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, '$1').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, '');
    const briefOf = (dir) => { const t = fs.readFileSync(path.join(dir, 'brief.md'), 'utf8'); return () => mode(t).split('{{name}}').join('Gemini'); };   // bridge.mjs briefFor
    const W = 'c'.repeat(32), dir = path.join(T, 'AIPlayers', W, 'gemini');
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, 'events.jsonl'), JSON.stringify({ id: 1, sess: 's', t: 1, play: 100, world: W, char: 'gemini', kind: 'down', run: null, ents: ['enemy:Caveling', 'cell:-5,7', 'area:Slime'], src: 'game', d: { cause: 'x (-70.2,120.4) y', enemies: ['Caveling'], c: { hp: 100, tlv: 1, wlv: 1, alv: 0 } } }) + '\n');
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 600 }));
    const noTile = (r) => ({ ...r, state: { ...r.state, body: { ...r.state.body, me: { ...r.state.body.me, tile: '' } } } });
    const sent = async (create, briefFor, extra) => {
      const seen = [];
      const fake = async (m, brief, turn) => { seen.push({ brief, turn }); return { ok: true, text: '{"decision":"hold","why":"w"}', ms: 1, detail: '' }; };
      const plan = create({ MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } }, cfg: { prefetchTtlMin: 30, aiPlayers: path.join(T, 'AIPlayers'), memoryIndex: true, recall: true, recallBudget: {} }, SEATS: {}, VIA_CLI: {}, call: fake, FAKE_CHAT: fake, adapters: null, game: null,
        briefFor, busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: () => {}, recallLog: () => {}, lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, ...extra });
      const outs = [];
      for (const [i, r] of [noTile(rep), noTile(rep2), [1, 2]].entries()) outs.push(JSON.stringify((await plan({ member: 'gemini', world: W, report_id: 10 + i, goal_rev: 1, report: r, ...(Array.isArray(r) ? {} : { vitals_facts: vitalsFrom(r) }) })).out).replace(/"ms":\d+/g, '"ms":0'));
      return { seen, outs };
    };
    const here = briefOf(path.join(HERE, '..'));
    const base = await sent(basePlan, here, {});
    // the memory index's tool level reads '캐는 도구 Lv' now where the base commit's said '곡괭이 Lv': that wording is
    // taken as the same — the base's turn reworded, its char counts grown by 2 a place (one call a report)
    const grown = base.seen.map((x) => x.turn.split('곡괭이 Lv').length - 1);
    for (const x of base.seen) x.turn = x.turn.split('곡괭이 Lv').join('캐는 도구 Lv');
    base.outs = base.outs.map((o, i) => o.replace(/"(prompt_chars|turn_chars|index_chars)":(\d+)/g, (m, k, n) => `"${k}":${+n + 2 * grown[i]}`));
    ok(base.seen[0].brief === here() && base.seen[0].turn.includes(JSON.stringify(noTile(rep))), 'what the base commit\'s code sends is the whole brief.md and the whole report');
    ok(base.seen.length === 3 && base.seen[0].turn.includes('memory_index') && base.seen[0].brief.startsWith('\uFEFF너는 Gemini다.'), 'the base commit\'s plan.mjs ran (3 calls, with the memory index)');
    for (const [how, s] of [['promptSelect:false', off3[2]], ['prompt-select.off', off3[3]], ['the three config keys false', off3[0]], ['the three mark files', off3[1]]]) {
      const cur = await sent(createPlan, here, { selector: s });
      const expectBrief = (i) => i < 2 ? stripSoloCoop(base.seen[i].brief, i === 0 ? rep : rep2) : base.seen[i].brief;
      ok(cur.seen.every((x, i) => x.brief === expectBrief(i) && x.turn === base.seen[i].turn && (i >= 2 || !x.brief.includes('coop'))), `${how}: solo strips coop from whole brief while keeping turn bytes identical to base`);
    }
    const on = await sent(createPlan, here, { selector: sel({}) });
    ok(on.seen[0].turn !== base.seen[0].turn && on.seen[0].brief.includes('## 기억 찾아보기') && on.seen[1].brief.includes('## 기억 찾아보기') && on.seen[2].turn === base.seen[2].turn && on.seen[2].brief === base.seen[2].brief, 'on: selected; the recall section is there with the index in both calls; a report that is an array is sent as before');
    const throwing = { ...sel({}), note: () => { throw new Error('note failed'); } };
    const th = await sent(createPlan, here, { selector: throwing });
    ok(th.outs.length === 3 && th.outs.every((o) => JSON.parse(o).ok === true), 'an exception in note() does not fail the decision');
  }
  // the answer memory is per character (test with fixed stripped so b.do.farm drop rule applies)
  const { splitBrief: splitBrief9 } = await import('../select-brief.mjs');
  const map9 = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8'));
  for (const c of map9.chunks) delete c.fixed;
  const s9 = createSelector({ game, briefRaw, cfg: {}, split: splitBrief9(briefRaw, map9) });
  s9.note('w/gemini', { decision: 'set', goal: { do: 'farm', mode: 'plant' } });
  const wfRep2 = worldFrom(rep2);
  const other = s9.select({ pk: 'w/claude', report: rep2, view: null, name: 'Claude', worldFacts: wfRep2 }), own = s9.select({ pk: 'w/gemini', report: rep2, view: null, name: 'Gemini', worldFacts: wfRep2 });
  const otherWork = s9.select({ pk: 'w/claude', report: rep2, view: null, name: 'Claude', worldFacts: worldFrom(rep2, { farm: { has_work: true } }) });
  ok(!other.log.sections.includes('b.do.farm') && own.log.sections.includes('b.do.farm') && otherWork.log.sections.includes('b.do.farm'), 'an answer of one character brings its usage section to that character only (known world_facts control)');
  try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* imported base modules may hold the folder on Windows */ }
}

// ---------------------------------------------------------------- F. found when the fact lines of the whole sample were read again
if (game) {
  console.log('F. fact lines of the sample, second reading');
  const id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['CopperWorkbench', 'CopperAnvil', 'Furnace', 'WoodenWorkBench', 'CopperOre', 'Wood', 'CopperBar'].map(id), heldId: ['WoodMiningPick'].map(id) };
  const facts = (r) => retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r, goalFactsOf(r), eventsFrom(r)), table, stock: stockFrom(r), goalFacts: goalFactsOf(r), eventsFacts: eventsFrom(r), gearFacts: gearFactsOf(r), vitalsFacts: vitalsFrom(r) }).facts.join('\n');
  const a = mk('@Gemini 용광로에 구리 주괴 4개 제련할 재료 넣어 줘'); a.state.body.me.bag = { CopperBar: 2 };
  ok(/구리 주괴\(CopperBar\) ×4 만들기\(지시 9; 가방에 지금 2개\).*구리 광석\(CopperOre\) ×4 /.test(facts(a)), 'an order for 4 with 2 in the bag (c007): the recipe is for the 4 that were asked, the 2 held are stated, not subtracted', facts(a));
  const b = mk(null, { state: { work: { plan: { step: 1, of: 3, now: 'gather CopperOre 5', next: ['craft CopperHelm 1', 'craft CopperSword 1'] } }, world: { places: ['station:CopperAnvil@3,-1 본 제작대, 3칸', 'station:Furnace@3,0 본 제작대, 3칸'] } } });
  const Fb = facts(b);
  ok((Fb.match(/만드는 법은 아래 줄/g) || []).length === (Fb.match(/만들기\(위 재료의 모자란 양\)/g) || []).length && /만드는 법은 위의 구리 주괴\(CopperBar\) 줄과 같음\(그 줄의 수량과는 따로 셈\)/.test(Fb), 'two plan steps that both lack bars: "아래 줄" only where a line follows; the second points to the line above', Fb);
  const c = mk('@Gemini 구리 광석 10개 캐 줘', { state: { world: { chests: [CHEST('-32,30', 'CopperOre 22')] } } });
  ok(/모으는 것\(지시 9\) 구리 광석\(CopperOre\) — 수량 10, 가방에 0개/.test(facts(c)) && !/남은 양/.test(facts(c)), 'an order to gather: its amount is "수량", not "남은 양" (that is the running goal\'s)', facts(c));
  const d = mk('@Gemini 구리 주괴 5개를 제련해 줘', { state: { world: { places: ['station:Furnace@3,0 본 제작대, 3칸', 'station:Furnace@30,0 본 제작대, 30칸', 'station:Furnace@60,0 본 제작대, 60칸'], smelt_stations: [], can_do: {} } } });
  ok(/시설\(하나면 됨\) 용광로\(Furnace\) — 아는 곳 station:Furnace@3,0, station:Furnace@30,0 외 1곳 \//.test(facts(d)), 'several known stations of one kind: the name once, then the places', facts(d));
  const pk = (step, n) => { const r = mk(null, { state: { work: { plan: { step: 1, of: 2, now: 'home', next: [step] } }, world: { places: ['station:WoodenWorkBench@3,0 본 제작대, 3칸'] } } }); r.state.body.me.bag = { WoodMiningPick: n }; return facts(r); };
  ok(/나무 곡괭이\(WoodMiningPick\) ×6 만들기\(계획 단계; 가방에 지금 4개\).*나무\(Wood\) ×24 /.test(pk('craft WoodMiningPick 10', 4)), 'N1: a total plan step (count_is left out) makes only what the bag lacks: 10 - 4 = 6, materials for 6', pk('craft WoodMiningPick 10', 4));
  ok(/나무 곡괭이\(WoodMiningPick\) ×10 만들기.*나무\(Wood\) ×40 /.test(pk('craft WoodMiningPick 10 count_is=more', 4)), 'N1: a count_is=more step needs its whole count (10 more, materials for 10)', pk('craft WoodMiningPick 10 count_is=more', 4));
  ok(!/WoodMiningPick/.test(pk('craft WoodMiningPick 3', 4)) && /×6 만들기/.test(pk('craft WoodMiningPick 10 count_is=total', 4)), 'N1: a total step the bag already covers needs nothing; an explicit count_is=total counts like a left-out one', pk('craft WoodMiningPick 3', 4));
  // end N1
}

// ---------------------------------------------------------------- G. the second review (review2/재검수.md, 2026-11-10)
console.log('G. second review');
{
  const host = { id: 1, who: 'Luminous', host: true, text: 'x' };
  const rHostOnly = mk('x', { timeline: [], recent: { chat: [host], chat_more: 3 } });
  const rWithMate = mk('x', { timeline: [], recent: { chat: [host, { id: 2, who: 'Claude', text: 'y' }], chat_more: 3 } });
  ok(dropRules(rHostOnly, { eventsFacts: eventsFrom(rHostOnly) }).has('b.r.mates') && !dropRules(rWithMate, { eventsFacts: eventsFrom(rWithMate) }).has('b.r.mates'), 'chat_more does not count as a companion\'s line (the companion rule section goes only with a real line)');
}
if (game) {
  const id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['CopperWorkbench', 'CopperAnvil', 'Furnace', 'WoodenWorkBench', 'CopperOre', 'Wood', 'CopperBar', 'CopperMiningPick', 'InventoryChest', 'CopperHelm'].map(id), heldId: ['WoodMiningPick'].map(id) };
  const run = (r) => { const gf = goalFactsOf(r), ef = eventsFrom(r); return retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r, gf, ef), table, stock: stockFrom(r), goalFacts: gf, eventsFacts: ef, gearFacts: gearFactsOf(r), vitalsFacts: vitalsFrom(r), worldFacts: worldFrom(r) }); };
  const facts = (r) => run(r).facts.join('\n');
  const DONE = /완료 기록|기억 기록/;   // (2026-11-11 fix4: without the memory graph no line links an order to a record; the graph cases are in block H)

  // 1: order <-> record
  const rec = (order, line, ago, state = '따름') => { const r = mk(order, { recent: { experience: { recent: [line], by_goal: [] } } }); r.state.work.host_orders[0].ago_s = ago; r.state.work.host_orders[0].state = state; return r; };
  const SMELT = '@Gemini 용광로에 구리 주괴 4개 제련할 재료 넣어 줘';
  const c007 = rec(SMELT, '방금 smelt:CopperBar×4(LLM) → 완료, 30초, Slime에서', 0, '받음');
  ok(!DONE.test(facts(c007)) && run(c007).forced.get('exp.recent')?.has(0), 'c007: a record that ended just before an order given 0 s ago is not that order\'s completion (its line still stays in the cut list)', facts(c007));
  ok(!DONE.test(facts(rec(SMELT, '2분 전 smelt:CopperBar×4(LLM) → 완료, 30초, Slime에서', 30))), 'an order 30 s old, a record "2분 전": not linked');
  ok(!DONE.test(facts(rec(SMELT, '방금 smelt:CopperBar×4(LLM) → 완료, 30초, Slime에서', 100))), '"방금" may be up to 90 s ago and the run took 30 s: an order 100 s old is not linked (unsure = no line)');
  ok(!DONE.test(facts(rec(SMELT, '5분 전 smelt:CopperBar×4(LLM) → 완료, 30초, Slime에서', 295))) && !DONE.test(facts(rec(SMELT, '6분 전 smelt:CopperBar×4(LLM) → 완료, 1초, Slime에서', 377, '미룸'))), 'c040·c068: "5분 전" for an order 295 s old, "6분 전" for one 377 s old: not linked');
  ok(!DONE.test(facts(rec(SMELT, '6분 전 smelt:CopperBar×4(LLM) → 완료, 1초, Slime에서', 439, '받음'))), 'c068·c083: an order still "받음" was never taken up — no record is its work, whatever the times read');
  ok(!DONE.test(facts(rec(SMELT, '2분 전 smelt:CopperBar×4(LLM) → 완료, 30초, Slime에서', 600))), 'a followed order 600 s old and a smelt record "2분 전": the text of the report alone links nothing (block H: the graph does)');
  ok(!DONE.test(facts(rec(SMELT, '2분 전 store:CopperBar×4(LLM) → 완료, 3초, Slime에서', 600))), 'an order to smelt and a store record of the same item and amount: not linked');
  ok(!DONE.test(facts(rec(SMELT, '2분 전 craft:CopperBar×4(LLM) → 완료 0/4, 30초, Slime에서', 600))) && !DONE.test(facts(rec(SMELT, '2분 전 smelt:CopperBar×4(LLM) → 완료 2/4, 30초, Slime에서', 600))), '"완료 0/4", "완료 2/4": not a completion of the amount');
  ok(!DONE.test(facts(rec('@Gemini 구리 투구 1개 만들어 줘', '2분 전 equip:CopperHelm×1(LLM) → 완료, 2초, Slime에서', 600))), 'an order to make a helm and an equip record: not linked');
  ok(!DONE.test(facts(rec('/ai goal 착용 해제 CopperHelm 1개', '2분 전 equip:CopperHelm×1(호스트) → 완료, 4초, Slime에서', 600))), 'c057: an order to take off and an equip record: not linked');
  ok(!DONE.test(facts(rec(SMELT, '2분 전 smelt:CopperBar×4(LLM) → 완료, 30초, Slime에서', undefined))), 'an order with no time: not linked');

  // 2: inventory_actions.chest_ids are placed chests, not held
  const inv = (equipment) => ({ bag_slots: [], equipment, chest_ids: [{ id: 'chest:1,1', desc: 'InventoryChest 내가 놓음' }, { id: 'chest:2,2', desc: 'CopperHelm 공용, 안 열어 봄' }], operations: ['equip'] });
  const ch = mk('@Gemini 상자 1개 만들어 줘', { state: { body: { inventory_actions: inv('착용: 없음. 착용 프리셋 1/3. 가방 조작 가능') } } });
  ok(!/이미|착용 중/.test(facts(ch)) && /상자\(InventoryChest\) ×1 만들기\(지시 9; 가방에 지금 0개\)/.test(facts(ch)), 'a chest kind named only in chest_ids is not held: the order to make a chest gets its recipe line', facts(ch));
  const helm = (eq) => facts(mk('@Gemini 구리 투구 1개 만들어 줘', { state: { body: { inventory_actions: inv(eq) } } }));
  ok(/구리 투구\(CopperHelm\) ×1 만들기\(지시 9; 가방에 지금 0개\)/.test(helm('착용: 없음.')) && /지시 9의 구리 투구\(CopperHelm\) ×1 — 손에 들었거나 착용 중\(가방 수량에는 없음\)/.test(helm('착용: head[51]=CopperHelm(변형 0, 새것(내구도 90/90), 개수 1). 착용 프리셋 1/3.')), 'worn gear is held, and the line says it is worn or in the hand, not "in the bag"', helm('착용: 없음.'));

  // 3: a ban, a question, another doer, a verb that describes another noun
  const seeds = (t) => run(mk(t, { state: { world: { chests: [CHEST('1,1', 'CopperOre 22, Wood 31, CopperBar 3')] } } })).seeds.map((s) => `${s.name}:${s.kind}`).join(',');
  for (const t of ['@Gemini 구리 곡괭이 만들지 마', '@Gemini 구리 곡괭이 만들었어?', '@Gemini 구리 곡괭이 만들 수 있어?', '@Gemini 내가 구리 곡괭이 만들 테니 넌 쉬어', '@Gemini 구리 주괴 가져가도 돼', '@Gemini 구리 주괴 제련하지 마', '@Gemini 구리 주괴 5개 제련했어?', '@Gemini 구리 곡괭이 만들어 주지 마', '@Gemini 구리 곡괭이 만들면 알려 줘'])
    ok(seeds(t) === '' && facts(mk(t)) === '', `"${t.slice(8)}": nothing is wanted, no fact line`, seeds(t));
  ok(seeds('@Gemini 상자 만들 나무 캐 줘') === 'Wood:gather', '"상자 만들 나무 캐 줘": the wood is wanted, the chest is not', seeds('@Gemini 상자 만들 나무 캐 줘'));
  ok(seeds('@Gemini 구리 곡괭이 만들어 줄래?') === 'CopperMiningPick:make' && seeds('@Gemini 구리 주괴 4개 제련해 줄 수 있어?') === 'CopperBar:make' && seeds(SMELT) === 'CopperBar:make' && seeds('@Gemini 구리 곡괭이 만들어. 광석은 캐지 마') === 'CopperMiningPick:make', 'a request stays a request: "만들어 줄래?", "제련해 줄 수 있어?", "제련할 재료 넣어 줘", and a ban in another sentence');

  // 4: "N개 더"
  const more = mk('@Gemini 구리 주괴 5개 더 제련해 줘'); more.state.body.me.bag = { CopperBar: 12, CopperOre: 5 };
  ok(/구리 주괴\(CopperBar\) ×5 더 만들기\(지시 9; 가방에 지금 12개\).*구리 광석\(CopperOre\) ×5 \[가방 5\/5 → 충족\]/.test(facts(more)) && !/이미/.test(facts(more)), '"5개 더" with 12 in the bag: 5 more are made, what is held is stated and does not cover it', facts(more));
  const more2 = mk('@Gemini 구리 주괴 3개만 더 만들어 줘'); more2.state.body.me.bag = { CopperBar: 3 };
  ok(/구리 주괴\(CopperBar\) ×3 더 만들기\(지시 9; 가방에 지금 3개\)/.test(facts(more2)), '"3개만 더" with 3 in the bag: 3 more', facts(more2));

  // 5: the repeated-downs line only when it is about this fight or this place
  const DOWNS = ['2026-11-08 11:49:25 (39.3,-12.4) 적 근처', '2026-11-08 11:50:01 (-1.6,0.2) 적 근처', '2026-11-08 11:50:26 (-2.2,-3.4) 적 근처'].map((text, i) => ({ id: i + 1, text }));
  const fight = (trigger, tile, mine) => { const r = mk(null, { wake: { trigger }, recent: { downs: DOWNS, fights: [{ id: 1, text: '95초 전 끝, 4초: SlimeBlob. 쓰러진 적 없음. 나 쓰러짐 1번, 받은 피해 0' }, { id: 2, text: `0초 전 끝, 35초: MushroomBrute. 쓰러진 적 없음. 나 쓰러짐 ${mine}번, 받은 피해 56, 끝 체력 46/102` }] } }); r.state.body.me.tile = tile; return r; };
  const far = run(fight('fight_end', '58,5', 0));
  ok(!/둘레/.test(far.facts.join('\n')) && far.situations.includes('downs_repeat') && far.forced.get('recent_downs')?.size === 2, 'c073: a fight far from the last down with no down of its own — no line (the situation and the kept list lines stay)', far.facts.join('\n'));
  ok(!/둘레/.test(facts(fight('fight_end', '-5,-14', 0))), 'c072: 11 tiles from the last down, no down in this fight — no line');
  ok(/가장 최근에 쓰러진 곳 \(-2,-3; 2026-11-08 11:50:26에 쓰러짐\) 둘레 6칸 안의 쓰러짐: 마지막 쓰러짐 앞 24시간에 2번/.test(facts(fight('fight_end', '-1,-3', 0))), 'c078: standing within the radius of the last down — the line, with when that down was', facts(fight('fight_end', '-1,-3', 0)));
  ok(/둘레/.test(facts(fight('fight_end', '58,5', 1))) && /둘레/.test(facts(fight('back_up', '0,0', 0))), 'a down in the fight that just ended, or just back up: the line');

  // 6: one material in two plan steps
  const two = (bag, chests = []) => { const r = mk(null, { state: { work: { plan: { step: 1, of: 3, now: 'goto base', next: ['craft WoodMiningPick 1', 'craft InventoryChest 1'] } }, world: { chests } } }); r.state.body.me.bag = bag; return facts(r); };   // 4 + 5 wood
  ok(/같은 재료가 여러 줄에 있음\(줄마다 같은 가방·상자로 따로 셈\): 나무\(Wood\) — 합치면 ×9 필요, 가방 6 → 합쳐서는 3개 모자람/.test(two({ Wood: 6 })), 'two steps need 4 + 5 wood, 6 in the bag: each line is met, and a line says that together 3 are lacking', two({ Wood: 6 }));
  ok(/합치면 ×9 필요, 가방 0, 상자 합 5 → 합쳐서는 4개 모자람/.test(two({}, [CHEST('1,1', 'Wood 5')])), 'the same with 5 in a chest: together 4 are lacking', two({}, [CHEST('1,1', 'Wood 5')]));
  ok(!/같은 재료가/.test(two({ Wood: 9 })) && /합치면 ×9 필요, 가방 6, 상자 합 5 → 합치면 가방만으로는 3개 모자람/.test(two({ Wood: 6 }, [CHEST('1,1', 'Wood 5')])), 'enough together: no line; enough only with the chest: the line says the bag alone is short');
  const SM = (line) => `station:Furnace@3,0: ${line}, 지금 보임`;
  const bars = (bag, stations) => { const r = mk(null, { state: { work: { plan: { step: 1, of: 3, now: 'home', next: ['craft CopperHelm 1', 'craft CopperSword 1'] } }, world: { smelt_stations: stations, places: ['station:CopperAnvil@4,1 제작대, 4칸', 'station:Furnace@3,0 제작대, 3칸'] } } }); r.state.body.me.bag = bag; return facts(r); };
  const noSm = bars({ CopperBar: 2 }, []), withSm = bars({ CopperBar: 2 }, [SM('입력 CopperOre 40개(CopperBar 20개분), 출력 CopperBar 1개(기지 공용), 예상 남은 약 120초')]);
  ok(/구리 주괴\(CopperBar\) — 합치면 ×11 필요, 가방 2 → 합쳐서는 9개 모자람/.test(noSm) && !/제련 중/.test(noSm), 'fix 3: no station holds bars — the combined line as before (9 lacking)', noSm);
  ok(/합치면 ×11 필요, 가방 2, 상자 합 0\(남의 몫 포함\), 시설 출력 1 중 너 1, 제련 예정 20 중 너 20 → 모자람 0\(가방에 들어온 양은 아님\)/.test(withSm), 'fix 3: 20 bars smelting and 1 out: said with usable split, and counted with the bag — 0 lacking', withSm);
  const stalled = bars({ CopperBar: 2 }, [SM('입력 CopperOre 4개(CopperBar 2개분), 출력 빈 칸(기지 공용), 출력이 막혀 멈춤 — 출력을 꺼내면 이어짐(출력 한도 99)')]);
  ok(/가방 2, 상자 합 0\(남의 몫 포함\), 제련 예정 2 중 너 2 → 모자람 7\(가방에 들어온 양은 아님\)/.test(stalled), 'fix 3: a stalled station still reports its usable pending share without per-item time guess (2 of 9, 7 lacking)', stalled);
  const other = bars({ CopperBar: 2 }, [SM('입력 TinOre 40개(TinBar 20개분), 출력 TinBar 3개(기지 공용), 예상 남은 약 60초')]);
  ok(/합쳐서는 9개 모자람/.test(other) && !/제련 중/.test(other), 'fix 3: another result smelting is not counted for bars', other);
  const c039 = mk(null, { state: { work: { goal_now: { text: 'CopperBar 2개 제련', by: 'me', running: 'smelt:CopperBar×2(LLM) 1초째' }, plan: { step: 1, of: 3, now: 'smelt CopperBar 2 station:Furnace@3,0 mode=put', next: ['smelt CopperBar 2 station:Furnace@3,0 mode=take', 'craft CopperMiningPick 1'] } } } }); c039.state.body.me.bag = { CopperOre: 2, Wood: 4 };
  ok(/구리 주괴\(CopperBar\) ×2 \[가방 0\/2, 아는 상자 합\(남의 몫 포함\)에 없음 → 2개 모자람 · 위의 구리 주괴\(CopperBar\) ×2 만들기 줄이 같은 물건을 만듦/.test(facts(c039)) && !/같은 재료가|만들어야 함/.test(facts(c039)), 'c039: the bars the goal is making are the bars the next step lacks — the line says the line above makes that thing, and the ore is not counted twice', facts(c039));
  const FULL = ['craft CopperHelm 1 station:CopperAnvil@4,1', 'craft CopperBreastArmor 1 station:CopperAnvil@4,1', 'craft CopperPantsArmor 1 station:CopperAnvil@4,1', 'craft CopperSword 1 station:CopperAnvil@4,1'];
  const full = (bag, smelt) => { const r = mk(null, { state: { work: { plan: { step: 1, of: 7, now: 'home', next: [...(smelt == null ? [] : [`smelt CopperBar ${smelt} station:Furnace@3,0 mode=put`, 'smelt CopperBar station:Furnace@3,0 mode=take']), ...FULL] } }, world: { places: ['station:CopperAnvil@4,1 제작대, 4칸', 'station:Furnace@3,0 제작대, 3칸'] } } }); r.state.body.me.bag = bag; return facts(r); };
  const r16 = full({ CopperBar: 10, CopperOre: 27 }, 27);
  ok(/구리 주괴\(CopperBar\) ×27 만들기\(계획 단계; 가방에 지금 10개\)/.test(r16) && /같은 재료가 여러 줄에 있음\(줄마다 같은 가방·상자로 따로 셈\): 구리 주괴\(CopperBar\) — 합치면 ×26 필요, 가방 10 → 합치면 가방만으로는 16개 모자람$/m.test(r16) && !/×53|합쳐서는/.test(r16), 'r#16: a step making 27 bars and four pieces needing 26: the sum is ×26 (the 27 are supply, not a use), and only the bag alone is short', r16);
  const r17 = full({ CopperBar: 19 });
  ok(/합치면 ×26 필요, 가방 19 → 합쳐서는 7개 모자람$/m.test(r17), 'r#17: the same four pieces with no smelt step, 19 in the bag: together 7 are lacking (each line alone is met)', r17);
  const few = full({ CopperBar: 10, CopperOre: 5 }, 5);
  ok(/합치면 ×26 필요, 가방 10 → 합쳐서는 11개 모자람\(위 줄에서 만드는 5개를 뺀 값\)$/m.test(few) && !/×31/.test(few), 'a step making only 5 bars for the 26, 10 in the bag: 11 are lacking together after the 5 made above, and the line says so (the 5 are not added to the need)', few);
  const fewSaid = full({ CopperBar: 6, CopperOre: 5 }, 5);
  ok(/합치면 ×26 필요, 가방 6 → 합쳐서는 15개 모자람\(위 줄에서 만드는 5개를 뺀 값\)\(줄마다 적힌 모자람의 합은 3개\)$/m.test(fewSaid), 'the same with 6 in the bag (the breastplate and pants lines lack 2 + 1): 15 after the 5 made, and the sum of the lines\' shortages as before', fewSaid);

  // 7·8: wording
  const unseen = ['InventoryChest (5,1) 33칸, 공용 상자: 안을 아직 못 봄', 'InventoryChest (3,2) 35칸, 공용 상자: 안을 아직 못 봄'];
  const u = mk('@Gemini 구리 곡괭이 1개 만들어 줘', { state: { world: { chests: unseen } } }); u.state.body.me.bag = { Wood: 4 };
  ok(/아는 상자 합\(남의 몫 포함\)에 없음 → 2개 모자람 · 안을 모르는 상자 2개\(\(5,1\) \(3,2\)\)/.test(facts(u)) && !/열어 본 상자에는 없음/.test(facts(u)), 'c039·c091: no chest was ever opened — no number for them, their places said with the shortage; not "열어 본 상자에는 없음"', facts(u));
  ok(/2개 모자람 · 안을 모르는 상자 2개\(\(5,1\) \(3,2\)\) · 만드는 법은 아래 줄\]/.test(facts(u)) && !/만들어야 함/.test(facts(u)), 'a lacking material that can be made: where its recipe is, as a fact ("만들어야 함" is gone)');
  const st = mk(null, { state: { work: { plan: { stopped: { left: ['craft WoodMiningPick 2'] } } } } });
  ok(/나무 곡괭이\(WoodMiningPick\) ×2 만들기\(멈춘 계획의 남은 단계;/.test(facts(st)), 'c019·c102: a step left of a stopped plan is named so, not "계획 단계"', facts(st));
}

// ---------------------------------------------------------------- H. the live run of 2026-11-11 (실기 결과 live-result.md)
console.log('H. live run');
{
  // r2·r11·r49·r52: equip / hold answered with a slot and no item. The mod needs the item (AIInventoryGoalForm.Check
  // "품목을 지정해야 함", AIInventory.CheckGoal "물품 지정 필요"), so the answer form stays refused and the brief says so.
  const { shape } = await import('../protocol.mjs');
  ok(shape({ decision: 'set', goal: { do: 'equip', slot: 3, where: 'Helm' } }) === 'equip needs item' && shape({ decision: 'set', plan: [{ do: 'hold', slot: 11 }, { do: 'follow' }] }) === 'plan[0]: hold needs item', 'the live answers {"do":"equip","slot":3,"where":"Helm"} and {"do":"hold","slot":11} are refused: item is required');
  ok(shape({ decision: 'set', goal: { do: 'hold', item: 'CopperMiningPick', slot: 11 } }) === null && shape({ decision: 'set', goal: { do: 'equip', item: 'MushroomHelm', slot: 3 } }) === null && shape({ decision: 'set', goal: { do: 'unequip', slot: 3 } }) === null, 'item with a slot is taken (unequip alone may name the worn slot only)');
  const raw = briefRaw.replace(/^﻿/, '').split(/\r?\n/);
  const inv = raw.find((l) => l.startsWith('- 가방·장비 목표는')) || '', fld = raw.find((l) => l.startsWith('- state.body.inventory_actions:')) || '';
  ok(/equip·hold·take·drop·give·use는 item\(보고·기억에 나온 이름 그대로, 띄어쓰기·괄호 포함\)이 꼭 있어야 한다/.test(inv) && /item 없이 되는 것은 unequip과 store뿐이다/.test(inv) && /착용 슬롯 번호는 unequip 및 maintain 활성 착용 장비에서만/.test(inv) && inv.includes('{"do": "hold", "item": "CopperMiningPick", "slot": 11}') && !/특정 개별 물건의 관측된 출발 슬롯이며/.test(inv), 'brief.md, the bag·gear rule: item is required, slot only adds which one, with one example');
  ok(!/특정 물건은 slot으로 지정한다/.test(fld) && /item\(품목 이름\)에 그 물건의 slot을 덧붙인다/.test(fld), 'brief.md, inventory_actions: a slot is added to the item, it does not name the thing alone');
  const sel = fs.readFileSync(path.join(HERE, '..', 'brief-select.md'), 'utf8');
  ok(/- 가방·장비\(equip·unequip·hold·drop·give\): .*item 이름\(slot만으로는 안 됨/.test(sel), 'the fixed goal.do list says it too (the rule section is not carried in every call)');
  // r15: the place example read as a recipe ("구리 검은 구리 모루가 필요"). No example pairs a named station with what it makes.
  const all = raw.join('\n');
  ok(!/CopperAnvil|CopperSword|구리 모루/.test(all + sel), 'brief.md and brief-select.md do not name the copper anvil or the copper sword');
  // 2026-11-12 user decision (live 6), worded after the review (G4, 반영 확인 F1): a smelt of about a minute or more gets a step
  // worth doing between put and take (the time may come after the plan was taken: a set then is fine); a thing made for someone
  // is given at the end of the plan (the user's decision; not put off behind long unrelated steps), one give per thing — not
  // 'right after it is made' (alternating make / give stops the later makes when the recipient is out of view, design 2-5 2).
  // The rule section is carried in every call (no drop rule), so it stays short.
  const planRule = raw.find((l) => l.startsWith('- 계획:')) || '';
  ok(/약 1분 넘게 걸리는 단계가 있고.*그동안 할 만한 단계가 있으면, 넣기와 꺼내기 사이에 그 단계를 넣는다/.test(planRule) && /계획을 받은 뒤 보고에 오면 그때 set으로 다시 짜도 된다/.test(planRule)
    && /다른 사람에게 주려고 만드는 물건은 계획 끝에\(만든 물건과 무관한 긴 단계 뒤로 미루지 말고\) 그 사람에게 건네는 give 단계를 물건마다 하나씩 넣는다/.test(planRule) && !/만든 뒤 곧바로/.test(planRule),
    'brief.md, the plan rule: a step worth doing while a smelt of a minute or more runs (a set later is fine); a give per thing made for someone at the end of the plan', planRule.slice(0, 200));
  // 공용생활 (dev-3a 2026-11-13): the plan's own smelt results are kept for it (left in the station or back in a shared chest) when
  // another member takes first — so the wait may leave the station. One short sentence in the plan rule beside the smelt sentence
  // (the smelt goal line, 84, is the 공용 side's and is not touched).
  // impl-5-share-review N1: only while that plan has a take step; the take from the chest then is the game's (no extra step)
  ok(/넣기와 꺼내기 사이에 그 단계를 넣는다\. 계획이 넣은 제련 결과는 그 계획에 꺼내기 단계가 있는 동안 남이 먼저 꺼내도 이 계획 몫만큼은 시설에 남겨지거나 공용 상자로 돌아오니\(그때 꺼내기는 게임 쪽이 상자에서 채운다\), 기다리는 동안 시설 곁을 비워도 된다\./.test(planRule),
    "brief.md, the plan rule: the plan's smelt results are kept for it (while it has a take) when another member takes first — the wait may leave the station", planRule.slice(0, 260));
  const place = raw.find((l) => l.startsWith('  - place(')) || '';
  ok(/형식만 보인 것이다/.test(place) && /"item": "<state\.world\.can_do\.place에 있는 제작대>"/.test(place) && /"item": "<그 제작대에서 만든다고 확인한 품목>"/.test(place), 'the place example carries placeholders and says it is a form only', place.slice(-260));
  ok(/이 안내문의 예시 JSON에 적힌 품목·시설·좌표는 형식을 보이려는 것이지 이 월드의 사실이 아니다/.test(raw.find((l) => l.startsWith('- 보고에 없는 사실을')) || ''), 'the always-carried "no made-up facts" rule says the examples are forms, not facts of this world');
  const { splitBrief, composeBrief } = await import('../select-brief.mjs');
  const S = splitBrief(briefRaw), head = composeBrief(S, { report: mk('x'), name: 'Gemini', recall: true });
  ok(S.ok && !S.notes.length && head.brief.slice(0, head.headChars).includes('형식을 보이려는 것이지') && head.brief.slice(0, head.headChars).includes('slot만으로는 안 됨'), 'the split still matches, and both new sentences are in the fixed head');
  // (plan-cache: the recall section is fixed now; this checks the place sentence for when its fixed flag is taken away)
  const map0 = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8')); for (const c of map0.chunks) delete c.fixed;
  const noRecall = composeBrief(splitBrief(briefRaw, map0), { report: mk('x', { state: { world: { can_do: { place: ['CopperWorkbench:1'] } } } }), name: 'Gemini', recall: false, ask: ['b.do.place'] });
  const nrAll = noRecall.brief + noRecall.varying;
  ok(!nrAll.includes('## 기억 찾아보기') && !nrAll.includes('game how') && nrAll.includes('쓸 수 있으면 기억 찾아보기로 확인'), 'a call without the recall section: the new sentences do not name a query that section alone explains');
}
if (game) {
  // r12~r14: "@Gemini 구리 곡괭이 1개 만들어 줘" — made, the give was blocked, dropped; at r14 (goal_done of the drop, bag 0)
  // the recipe line of the order came again. What the order led to is read from the memory graph (fix4, 2026-11-11):
  // order event -> the answer that made it 따름 -> the goal runs of that answer. fixtures/select-live-20261111-events.jsonl
  // holds the events of those scenes (orders #3 and #4 have the same words), with r14 arriving at NOW.
  const { FileStore, MemIndex } = await import('../memgraph.mjs');
  const { orderInGraph } = await import('../select-retrieve.mjs');
  const LIVE = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures', 'select-live-20261111.json'), 'utf8'));
  const NOW = 1794320000, PLAY = 9000;
  const memOf = (idx, play = PLAY) => ({ idx, play, cond: idx.lastCond, game, member: 'gemini' });
  const liveIdx = new MemIndex('', game); liveIdx.addText(fs.readFileSync(path.join(HERE, 'fixtures', 'select-live-20261111-events.jsonl'), 'utf8'), true);
  const id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['CopperWorkbench', 'Furnace', 'WoodenWorkBench', 'CopperOre', 'Wood', 'CopperBar', 'CopperMiningPick', 'InventoryChest'].map(id), heldId: ['WoodMiningPick'].map(id) };
  const run = (r, mem = null, nowSec = NOW) => { const gf = goalFactsOf(r), ef = eventsFrom(r); return retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r, gf, ef), table, mem, nowSec, stock: stockFrom(r), goalFacts: gf, eventsFacts: ef, gearFacts: gearFactsOf(r), vitalsFacts: vitalsFrom(r), worldFacts: worldFrom(r) }); };
  const facts = (r, mem, nowSec) => run(r, mem, nowSec).facts.join('\n');
  const r14 = () => structuredClone(LIVE.r14.report);
  const RECIPE = /구리 곡괭이\(CopperMiningPick\) ×1 만들기\(지시 4; 가방에 지금 0개\)/, GRAPH = /기억 기록|완료 기록/;
  ok(RECIPE.test(LIVE.r14.facts_live.join('\n')), 'the live r14 dump carried the recipe line of the order (what is fixed here)');

  // the order of the report in the graph: by its words and the time it was given
  const r14Active = LIVE.r14.report.state.work.host_orders.find((o) => o.active) || LIVE.r14.report.state.work.host_orders[0];
  const G4 = orderInGraph({ ...r14Active, is_cmd: false, unix: 0 }, memOf(liveIdx), NOW);
  ok(G4 && G4.reports.join() === '12' && G4.rs.map((u) => `${u.key}:${u.outcome}`).join() === 'craft:CopperMiningPick:completed,give:CopperMiningPick:replaced', 'r14: order #4 is the order event of report 12, and its goals are that answer\'s craft (completed) and give (replaced) — not the same words\' order #3 (reports 6·9)', JSON.stringify(G4 && [G4.reports, G4.rs.map((u) => u.key)]));
  const { idx, ...fields } = memOf(liveIdx);
  const stored = { ...fields, store: new FileStore(idx) };
  const { queryParts, queryTurn, situationParts } = await import('../front.mjs');
  const hostParts = queryParts(memOf(liveIdx), 'Gemini', 'hello'), canonical = queryParts(stored, 'Gemini', 'hello');
  ok(hostParts.turn === canonical.turn && hostParts.system === canonical.system && hostParts.turn.includes('\n\n캐릭터: Gemini')
    && queryTurn(memOf(liveIdx), 'hello') === queryParts(stored, '', 'hello').turn, 'r14: a manual index-only context gives the original speech turn');
  ok(JSON.stringify(situationParts(memOf(liveIdx), 'Gemini', r14(), { goalFacts: goalFactsOf(r14()), eventsFacts: eventsFrom(r14()) })) === JSON.stringify(situationParts(stored, 'Gemini', r14(), { goalFacts: goalFactsOf(r14()), eventsFacts: eventsFrom(r14()) })),
    'r14: a manual index-only context also builds the situation prompt');
  const R14 = run(r14(), memOf(liveIdx));
  const WANT = '지시 4의 구리 곡괭이(CopperMiningPick) ×1 — 기억 기록: 이 지시를 따름으로 바꾼 답(보고 #12)이 세운 목표 "craft CopperMiningPick 1 station:CopperWorkbench@-44,16 → give CopperMiningPick 1 Luminous"의 결과 — '
    + '방금 [r:live1111.721] craft:CopperMiningPick×1 → 완료 1/1, 0분, Slime, llm · 그때 캐는 도구 Lv1; 방금 [r:live1111.723] give:CopperMiningPick×1 → 다른 목표로 바뀜, 0분, Slime, llm · 그때 캐는 도구 Lv1'
    + ' · 그 뒤에 끝난 이 품목의 다른 목표 — 방금 [r:live1111.726] drop:CopperMiningPick×1 → 완료, 0분, Slime, llm · 그때 캐는 도구 Lv1 · 가방에 지금 0개 · 만드는 법은 이번 입력에 싣지 않음';
  ok(R14.facts.length === 1 && R14.facts[0] === WANT, 'r14 with the graph: no recipe line; same-report drop step_end suppresses duplicate observation tail in facts', R14.facts.join('\n'));
  const r14Past = r14();
  r14Past.timeline = r14Past.timeline.filter((e) => e.kind !== 'step_end');
  const R14Past = run(r14Past, memOf(liveIdx));
  ok(R14Past.facts.length === 1 && R14Past.facts[0].includes('[r:live1111.726] drop:CopperMiningPick×1 → 완료 · 출발 슬롯 10 감소와 새 바닥 물품 1개 생성 확인, 0분'),
    'r14 past recall (drop step_end not in current report timeline): drop observation tail is preserved honestly', R14Past.facts.join('\n'));
  ok(R14.goals.has('craft') && R14.seeds.length === 1 && (R14.forced.get('chests')?.size || 0) > 0 && R14.forced.get('exp.recent')?.size > 0 && R14.orderGraph.asked === 1 && R14.orderGraph.found === 1, 'r14: the search itself is as before (goal kinds, seeds, kept list lines); the log counts the order as found in the graph');
  // through plan.mjs: the character's events.jsonl on disk, the report arriving at NOW
  {
    const { createPlan } = await import('../plan.mjs');
    const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-graph-')), Wd = 'd'.repeat(32), dir = path.join(T, Wd, 'gemini');
    fs.mkdirSync(dir, { recursive: true });
    fs.copyFileSync(path.join(HERE, 'fixtures', 'select-live-20261111-events.jsonl'), path.join(dir, 'events.jsonl'));
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: PLAY }));
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ ...known, tiles: [], dropSrc: [], dropItem: [] }));
    const seen = [], logs = [];
    const plan = createPlan({ MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } }, cfg: { prefetchTtlMin: 30, aiPlayers: T, memoryIndex: true, recall: true, recallBudget: {} }, call: async (m, brief, turn) => { seen.push(turn); return { ok: true, text: '{"decision":"hold","why":"w"}', ms: 1, detail: '' }; }, game,
      briefFor: () => 'brief', busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: (o) => logs.push(o), recallLog: () => {}, lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 1e9 /* the fixture's NOW is not this machine's clock */, selector: createSelector({ game, briefRaw }) });
    const rep14 = r14();
    await plan({ member: 'gemini', world: Wd, report_id: 14, goal_rev: 22, report: rep14, goal_facts: goalFactsOf(rep14), events_facts: eventsFrom(rep14) }, NOW * 1000);
    ok(seen.length === 1 && seen[0].includes('- 지시 4의 구리 곡괭이 ×1 — 기억 기록: 이 지시를 따름으로 바꾼 답(보고 #12)이 세운 목표') && !RECIPE.test(seen[0]) && !seen[0].includes('구리 곡괭이 ×1 만들기(지시 4; 가방에 지금 0개)') && logs[0]?.select?.order_graph?.found === 1, 'plan(): the turn that goes to the CLI carries the graph line (the memory context and the arrival time reach the search); the log says the order was found', JSON.stringify(logs[0]?.select?.order_graph));
    try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* ignore */ }
  }
  // the graph cannot say: as without a graph — the recipe line, nothing about the order's goals
  const plain = facts(r14());
  // the live run's line said each chest from the report text (the bridge's old reading); the chest counts are now the mod's know scope
  // (body.stock), the rest of the line as in the live run
  const liveNow = LIVE.r14.facts_live.map((l) => l.slice(2)).join('\n')
    .replace('[가방 0/4, 상자 (-44,12)에 16, (-32,30)에 31 — 합 47(열어 본 때 기준) → 꺼내면 충족]', '[가방 0/4, 아는 상자 합(남의 몫 포함)에 47 → 꺼내면 충족]')
    .replace('[가방 0/2, 상자 (-32,-1)에 8(열어 본 때 기준) → 꺼내면 충족]', '[가방 0/2, 아는 상자 합(남의 몫 포함)에 8 → 꺼내면 충족]');
  ok(RECIPE.test(plain) && !GRAPH.test(plain) && plain === liveNow, 'r14 without memory (ctx null): the recipe line as in the live run (the chest counts the stock\'s), no line about records', plain);
  ok(facts(r14(), memOf(liveIdx), null) === plain && facts(r14(), memOf(new MemIndex('', game))) === plain, 'no clock, or a graph with no event of that order: the same');
  { const r = r14(); r.state.work.host_orders[0].state = '막힘'; const F = facts(r, memOf(liveIdx)); ok(RECIPE.test(F) && !GRAPH.test(F), 'the report\'s state of the order is not the last event\'s (the file is behind, or another order): unknown, the recipe line', F); }
  { const r = r14(); r.state.work.host_orders[0].ago_s = 10; const F = facts(r, memOf(liveIdx)); ok(RECIPE.test(F) && !GRAPH.test(F), 'an order given after those events (the same words said again 10 s ago, having taken over 따름): not that order\'s events', F); }
  // r12 (just given, 받음) and r13 (made, the give runs) at their own times
  ok(facts(LIVE.r12.report, memOf(liveIdx), NOW - 38) === LIVE.r12.facts_live.map((l) => l.slice(2)).join('\n'), 'r12 (the order was just given, "받음"; the graph holds order #3\'s craft and give of the same words): the recipe line as in the live run, nothing of #3');
  { const F = facts(LIVE.r13.report, memOf(liveIdx), NOW - 16).split('\n'); ok(F[0] === '지시 4의 구리 곡괭이(CopperMiningPick) ×1 — 가방에 이미 1개 있음' && /^지시 4 — 기억 기록: 이 지시를 따름으로 바꾼 답\(보고 #12\)이 세운 목표 ".*"의 결과 — .*craft:CopperMiningPick×1 → 완료 1\/1/.test(F[1]) && F.length === 2, 'r13 (made, in the bag): "가방에 이미 1개 있음", and a line of the order\'s goals from the graph', F.join('\n')); }

  // small graphs of other shapes (events as the mod writes them; times relative to NOW)
  let seq = 0;
  const E = (ago, kind, d, run = null) => ({ id: ++seq, sess: 's1', t: NOW - ago, play: PLAY - ago, world: 'w', char: 'gemini', kind, run, ents: [], src: 'llm', d });
  const ord = (ago, text, was, now, report) => E(ago, 'order', { text, was, now, why: '', report, trigger: 'host_said', host: 'Luminous' });
  const ans = (ago, report, goal) => E(ago, 'plan_result', { result: 'accepted', report, trigger: 'host_said', decision: 'set', goal, why: '', say: '', reason: '', secs: 1 });
  const end = (ago, report, key, count, outcome, got = -1) => { const r = `s1.${++seq}`, [kind, item = ''] = key.split(':'); return E(ago, 'goal_end', { run: r, sess: 's1', key, kind, item, count, outcome, cls: '', cause: '', got, secs: 1, downs: 0, down_by: [], area: 'Slime', source: 'llm', source_raw: `llm:gemini#${report}` }, r); };
  const graph = (evs) => { const idx = new MemIndex('', game); for (const e of evs) idx.add(e); return memOf(idx); };
  const withOrder = (text, ago, state, patch = {}) => { const r = mk(text, patch); r.state.work.host_orders[0].ago_s = ago; r.state.work.host_orders[0].state = state; return r; };
  const PICK = '@Gemini 구리 곡괭이 1개 만들어 줘', SYN = /구리 곡괭이\(CopperMiningPick\) ×1 만들기\(지시 9; 가방에 지금 0개\)/;

  // review3 F1·F2: the hand-over is its own part of the order; the graph has no make run -> the recipe line stays
  const F1T = '@Gemini 지금 가진 구리 곡괭이는 바닥에 내려놓고 구리 곡괭이 1개 새로 만들어 줘', F2T = '@Gemini 구리 곡괭이 1개 나한테 건네주고 구리 곡괭이 1개 더 만들어 줘';
  const f1 = facts(withOrder(F1T, 38, '따름'), graph([ans(24, 13, 'drop CopperMiningPick 1'), ord(24, F1T, '받음', '따름', 13), end(2, 13, 'drop:CopperMiningPick', 1, 'completed')]));
  ok(SYN.test(f1) && /^지시 9 — 기억 기록: 이 지시를 따름으로 바꾼 답\(보고 #13\)이 세운 목표 "drop CopperMiningPick 1"의 결과 — 방금 \[r:s1\.\d+\] drop:CopperMiningPick×1 → 완료/m.test(f1) && !/싣지 않음/.test(f1), 'F1 "가진 것은 내려놓고 1개 새로 만들어 줘", the graph holds only the drop: the recipe line, and the drop stated as that answer\'s goal', f1);
  const f2 = facts(withOrder(F2T, 38, '따름'), graph([ans(24, 13, 'give CopperMiningPick 1 Luminous'), ord(24, F2T, '받음', '따름', 13), end(2, 13, 'give:CopperMiningPick', 1, 'completed')]));
  ok(/구리 곡괭이\(CopperMiningPick\) ×1 더 만들기\(지시 9; 가방에 지금 0개\)/.test(f2) && /give:CopperMiningPick×1 → 완료/.test(f2) && !/싣지 않음/.test(f2), 'F2 "1개 건네주고 1개 더 만들어 줘", the graph holds only the give: the recipe line', f2);
  const f1b = facts(withOrder(F1T, 120, '따름'), graph([ans(100, 13, 'drop CopperMiningPick 1 → craft CopperMiningPick 1'), ord(100, F1T, '받음', '따름', 13), end(90, 13, 'drop:CopperMiningPick', 1, 'completed'), end(60, 13, 'craft:CopperMiningPick', 1, 'completed', 1)]));
  ok(!SYN.test(f1b) && /craft:CopperMiningPick×1 → 완료 1\/1.*만드는 법은 이번 입력에 싣지 않음/.test(f1b), 'the same order once the graph holds its completed craft: no recipe line', f1b);

  // the same item ordered again: the earlier order's craft and give are not the new order's
  const again = [ans(600, 5, 'craft CopperMiningPick 1 → give CopperMiningPick 1 Luminous'), ord(600, PICK, '받음', '따름', 5), end(590, 5, 'craft:CopperMiningPick', 1, 'completed', 1), end(580, 5, 'give:CopperMiningPick', 1, 'completed'), ord(575, PICK, '따름', '끝남', 6)];
  ok(SYN.test(facts(withOrder(PICK, 3, '받음'), graph(again))) && !GRAPH.test(facts(withOrder(PICK, 3, '받음'), graph(again))), 'the same words said again 3 s ago ("받음", no event of its own yet): the recipe line, nothing of the earlier order\'s runs');
  const again2 = facts(withOrder(PICK, 40, '따름'), graph([...again, ans(30, 9, 'take Wood 4 chest:1,1 → craft CopperMiningPick 1'), ord(30, PICK, '받음', '따름', 9), end(10, 9, 'take:Wood', 4, 'completed')]));
  ok(SYN.test(again2) && /보고 #9\)이 세운 목표/.test(again2) && /take:Wood×4 → 완료/.test(again2) && !/give:CopperMiningPick/.test(again2), 'the new order followed, its craft not done yet: the recipe line; the graph line has only the new answer\'s goals', again2);

  // amounts and results
  const one = (text, evs, ago = 600, state = '따름') => facts(withOrder(text, ago, state), graph(evs));
  const made = (report, n, outcome = 'completed', got = n) => [ans(500, report, `craft CopperMiningPick ${n}`), ord(500, PICK.replace('1개', `${n}개`), '받음', '따름', report), end(400, report, 'craft:CopperMiningPick', n, outcome, got)];
  ok(!SYN.test(one(PICK, made(5, 1))) && /싣지 않음/.test(one(PICK, made(5, 1))), 'a followed order whose craft run completed 1/1: no recipe line');
  ok(SYN.test(one(PICK, made(5, 1, 'blocked', 0))) && /craft:CopperMiningPick×1 → 막힘 0\/1/.test(one(PICK, made(5, 1, 'blocked', 0))), 'the craft run ended blocked: the recipe line, and the run with its result');
  { const T2 = PICK.replace('1개', '2개'), F = one(T2, [ans(500, 5, 'craft CopperMiningPick 1'), ord(500, T2, '받음', '따름', 5), end(400, 5, 'craft:CopperMiningPick', 1, 'completed', 1)]); ok(/×2 만들기\(지시 9; 가방에 지금 0개\)/.test(F) && !/싣지 않음/.test(F), 'the order asked for 2 and the graph holds one made: the recipe line for 2', F); }
  ok(!SYN.test(one(PICK, made(5, 1), 600, '미룸')) === false, 'the order\'s state in the report ("미룸") is not the last event\'s ("따름"): unknown');
  // what an automatic station makes: every smelt step of the plan (put and take) completed
  const BAR = '@Gemini 구리 주괴 5개를 제련해 줘', BARS = /구리 주괴\(CopperBar\) ×5 만들기\(지시 9; 가방에 지금 0개\)/, SM = 'smelt CopperBar 5 station:Furnace@3,0 mode=put → smelt CopperBar 5 station:Furnace@3,0 mode=take';
  const putOnly = one(BAR, [ans(500, 5, SM), ord(500, BAR, '받음', '따름', 5), end(480, 5, 'smelt:CopperBar', 5, 'completed')]);
  ok(BARS.test(putOnly) && /smelt:CopperBar×5 → 완료/.test(putOnly) && !/싣지 않음/.test(putOnly), 'an order to smelt whose put step alone completed: the recipe line (the bars are not out yet)', putOnly);
  const putTake = one(BAR, [ans(500, 5, SM), ord(500, BAR, '받음', '따름', 5), end(480, 5, 'smelt:CopperBar', 5, 'completed'), end(440, 5, 'smelt:CopperBar', 5, 'completed')]);
  ok(!BARS.test(putTake) && /싣지 않음/.test(putTake), 'put and take both completed: no recipe line', putTake);

  // the shapes of the second review (c007·c040·c068·c083·c057): record lines of the same item in the report, and a graph
  // that holds no goal of this order
  const SMELT = '@Gemini 용광로에 구리 주괴 4개 제련할 재료 넣어 줘', OLD = [ans(900, 2, 'smelt CopperBar 4 station:Furnace@3,0 mode=put'), ord(900, '@Gemini 구리 주괴 4개 제련해 줘', '받음', '따름', 2), end(880, 2, 'smelt:CopperBar', 4, 'completed'), ord(870, '@Gemini 구리 주괴 4개 제련해 줘', '따름', '끝남', 3)];
  const recs = (line) => ({ recent: { experience: { recent: [line], by_goal: [] } } });
  const c007 = withOrder(SMELT, 0, '받음', recs('방금 smelt:CopperBar×4(LLM) → 완료, 30초, Slime에서'));
  ok(/구리 주괴\(CopperBar\) ×4 만들기\(지시 9; 가방에 지금 0개\)/.test(facts(c007, graph(OLD))) && !GRAPH.test(facts(c007, graph(OLD))) && run(c007, graph(OLD)).forced.get('exp.recent')?.has(0), 'c007: an order given 0 s ago and a "방금" record of another order\'s smelt: the recipe line, no line about records (the record line still stays in the cut list)', facts(c007, graph(OLD)));
  const c068 = withOrder(SMELT, 439, '받음', recs('6분 전 smelt:CopperBar×4(LLM) → 완료, 1초, Slime에서'));
  ok(!GRAPH.test(facts(c068, graph(OLD))), 'c068·c083: an order still "받음" has no event: nothing is stated, whatever the record lines read');
  const c040 = withOrder(SMELT, 295, '미룸', recs('5분 전 smelt:CopperBar×4(LLM) → 완료, 30초, Slime에서'));
  const c040g = graph([...OLD, ans(290, 7, 'gather CopperOre 4 → smelt CopperBar 4 station:Furnace@3,0 mode=put'), ord(290, SMELT, '받음', '따름', 7), ord(200, SMELT, '따름', '미룸', 8)]);
  ok(/×4 만들기\(지시 9; 가방에 지금 0개\)/.test(facts(c040, c040g)) && !GRAPH.test(facts(c040, c040g)), 'c040: an order put off before any goal of its answer ended: the recipe line, no line (the "5분 전" record is the earlier order\'s run)', facts(c040, c040g));
  const c057 = withOrder('/ai goal 착용 해제 CopperHelm 1개', 600, '따름', recs('2분 전 equip:CopperHelm×1(호스트) → 완료, 4초, Slime에서'));
  ok(facts(c057, graph(OLD)) === '', 'c057: an order to take off gear wants nothing made: no fact line');
  // ---- review 4 (review4/검수.md, 2026-11-11)
  // B1: a run whose end the mod did not see is closed at the next session's load, so its goal_end event carries the NEW
  // session while the run, its d.sess and its source_raw report number are the old session's (the real memory
  // a66565…/gemini e:146~151: answer #1 of session 04517ad8 gave wood armor; answer #1 of session 1cdf0ac9 follows another order)
  {
    const ev2 = (idn, sess, ago, kind, d, run = null) => ({ id: idn, sess, t: NOW - ago, play: PLAY - ago, world: 'w', char: 'gemini', kind, run, ents: [], src: 'llm', d });
    const T1 = '@Gemini 나 갑옷좀 줘볼래?', T2 = '@Gemini 구리 곡괭이 2개 만들어 줘';
    const evs = [
      ev2(146, 'old00001', 900, 'order', { text: T1, was: '받음', now: '따름', why: '', report: 1, trigger: 'host_said', host: 'Luminous' }),
      ev2(148, 'old00001', 900, 'plan_result', { result: 'accepted', report: 1, trigger: 'host_said', decision: 'set', goal: 'give WoodBreastArmor 1 Luminous', why: '', say: '', reason: '', secs: 1 }),
      // written at the load of the next session: the event's sess is the new one
      ev2(149, 'new00002', 300, 'goal_end', { run: 'old00001.147', sess: 'old00001', key: 'give:WoodBreastArmor', kind: 'give', item: 'WoodBreastArmor', count: 1, outcome: 'unknown', cls: '', cause: '세션이 끝나 목표의 끝을 보지 못함', got: -1, secs: 2, downs: 0, down_by: [], area: 'Slime', source: 'llm', source_raw: 'llm:gemini#1', t0: NOW - 898, t1: NOW - 300 }, 'old00001.147'),
      ev2(152, 'new00002', 100, 'plan_result', { result: 'accepted', report: 1, trigger: 'host_said', decision: 'set', goal: 'gather CopperOre 6', why: '', say: '', reason: '', secs: 1 }),
      ev2(153, 'new00002', 100, 'order', { text: T2, was: '받음', now: '따름', why: '', report: 1, trigger: 'host_said', host: 'Luminous' }),
      ev2(155, 'new00002', 20, 'goal_end', { run: 'new00002.154', sess: 'new00002', key: 'gather:CopperOre', kind: 'gather', item: 'CopperOre', count: 6, outcome: 'blocked', cls: 'no_source', cause: '', got: 0, secs: 70, downs: 0, down_by: [], area: 'Slime', source: 'llm', source_raw: 'llm:gemini#1', t0: NOW - 95, t1: NOW - 20 }, 'new00002.154'),
    ];
    const mem = graph(evs), G = orderInGraph({ id: 9, text: T2, is_cmd: false, ago_s: 120, unix: 0, state: '따름' }, mem, NOW);
    ok(mem.idx.runs.get('old00001.147').sess === 'old00001' && G && G.rs.map((u) => u.run).join() === 'new00002.154', 'B1: a run closed at the next session\'s load keeps its own session, so the new session\'s answer of the same number does not get it', JSON.stringify(G && G.rs.map((u) => u.run)));
    const F = facts(withOrder(T2, 120, '따름'), mem);
    ok(/지시 9 — 기억 기록: 이 지시를 따름으로 바꾼 답\(보고 #1\)이 세운 목표 "gather CopperOre 6"의 결과 — 방금 \[r:new00002\.154\] gather:CopperOre×6 → 막힘\(모을 곳 못 찾음\) 0\/6/.test(F) && !/WoodBreastArmor/.test(F), 'B1: the fact line of that order has its own gather only, not the earlier session\'s give', F);
    const { playerRelations } = await import('../memgraph.mjs');
    const ask = playerRelations(mem, 'Luminous').ask.filter((a) => a.g).map((a) => `${a.g.text} => ${a.rs.map((u) => u.run).join()}`).sort().join(' | ');
    ok(ask === `${T2} => new00002.154 | ${T1} => old00001.147`, 'B1: the about-player rows too — each order has the run of its own session\'s answer', ask);
  }
  // F1: the makes the left-out recipe rests on are always in the line, first; the other runs follow, the newest first
  {
    const P5 = 'take Wood 4 chest:1,1 → take CopperBar 2 chest:2,2 → craft CopperMiningPick 1', P6 = 'smelt CopperBar 2 station:Furnace@3,0 mode=put → smelt CopperBar 2 station:Furnace@3,0 mode=take → craft CopperMiningPick 1';
    const F = one(PICK, [ans(500, 5, P5), ord(500, PICK, '받음', '따름', 5), end(490, 5, 'take:Wood', 4, 'completed'), end(480, 5, 'take:CopperBar', 2, 'blocked'), ord(480, PICK, '따름', '막힘', 5), ans(470, 6, P6), ord(470, PICK, '막힘', '따름', 6), end(460, 6, 'smelt:CopperBar', 2, 'completed'), end(440, 6, 'smelt:CopperBar', 2, 'completed'), end(430, 6, 'craft:CopperMiningPick', 1, 'completed', 1)]);
    const at = (s) => F.indexOf(s);
    ok(/싣지 않음/.test(F) && at('craft:CopperMiningPick×1 → 완료 1/1') > 0 && at('craft:CopperMiningPick×1 → 완료 1/1') < at('smelt:CopperBar×2 → 완료') && at('smelt:CopperBar×2 → 완료') < at('take:CopperBar×2 → 막힘') && /외 \d건\(이번 입력에서 생략됨\)/.test(F), 'F1: five runs, the completed craft is the last: it is written first, then the others from the newest, and what is left out is counted', F);
  }
  // F2: one line's graph words stay within WORDS_CAP; a plan given again is written once, the last two plans at most
  {
    const { WORDS_CAP } = await import('../select-retrieve.mjs');
    const LONG = 'take Wood 4 chest:1,1 → take CopperBar 2 chest:2,2 → smelt CopperBar 2 station:Furnace@-42,16 mode=put → smelt CopperBar 2 station:Furnace@-42,16 mode=take → craft CopperMiningPick 1 station:CopperWorkbench@-44,16 → give CopperMiningPick 1 Luminous';
    const evs = [ord(900, PICK, '받음', '따름', 5), ans(900, 5, LONG)];
    for (const [i, rep] of [21, 23, 25].entries()) evs.push(end(880 - i * 100, rep - 1, 'take:Wood', 4, 'completed'), ord(870 - i * 100, PICK, '따름', '막힘', rep - 1), ans(860 - i * 100, rep, LONG), ord(860 - i * 100, PICK, '막힘', '따름', rep), end(850 - i * 100, rep, 'smelt:CopperBar', 2, 'completed'), end(840 - i * 100, rep, 'smelt:CopperBar', 2, 'completed'), end(830 - i * 100, rep, 'craft:CopperMiningPick', 1, 'completed', 1), end(820 - i * 100, rep, 'give:CopperMiningPick', 1, 'blocked'));
    const F = one(PICK, evs, 920), words = F.slice(F.indexOf('기억 기록:'), F.indexOf(' · 가방에 지금'));
    ok(words.length <= WORDS_CAP && F.split(LONG).length === 2 && /craft:CopperMiningPick×1 → 완료 1\/1/.test(words) && /생략됨/.test(words), `F2: four answers with the same six-step plan and twelve runs: the plan once, the make kept, the rest marked as left out, ${words.length} <= ${WORDS_CAP} characters`, F);
    const two = one(PICK, [ord(900, PICK, '받음', '따름', 5), ans(900, 5, 'gather Wood 4'), end(880, 5, 'gather:Wood', 4, 'completed'), ord(870, PICK, '따름', '막힘', 5), ans(860, 6, 'take CopperBar 2 chest:2,2'), ord(860, PICK, '막힘', '따름', 6), end(850, 6, 'take:CopperBar', 2, 'completed'), ord(840, PICK, '따름', '막힘', 6), ans(830, 7, 'craft CopperMiningPick 1'), ord(830, PICK, '막힘', '따름', 7), end(820, 7, 'craft:CopperMiningPick', 1, 'completed', 1)], 920);
    ok(/"take CopperBar 2 chest:2,2 \/ craft CopperMiningPick 1"\(앞의 계획 1개는 이번 입력에서 생략됨\)/.test(two), 'F2: three different plans: the last two, and the one before is counted', two);
  }
  // F3: a /ai goal set again seconds after the same one completed — the earlier command's closing event and run are not
  // the new order's
  {
    const CMD = '/ai goal 구리 곡괭이(CopperMiningPick) 1개 만들기';
    const hostRun = (endAgo, secs, outcome, got) => { const e = end(endAgo, 0, 'craft:CopperMiningPick', 1, outcome, got); e.d.source = 'host'; e.d.source_raw = 'host'; e.d.t0 = NOW - endAgo - secs; e.d.t1 = NOW - endAgo; e.d.play0 = PLAY - endAgo - secs; e.d.play1 = PLAY - endAgo; return e; };
    for (const gap of [1, 3, 5]) {
      // the first command's craft completes; `gap` s later the same command again: the mod closes the first as 멈춤 at that moment; the second gets stuck 2 s on
      const evs = [hostRun(60 + gap, 20, 'completed', 1), E(60, 'order', { text: CMD, was: '따름', now: '멈춤', why: 'host /ai goal', report: 7, trigger: 'host_goal', host: 'Luminous' }), hostRun(58, 2, 'blocked', 0), E(58, 'order', { text: CMD, was: '따름', now: '막힘', why: 'goal stuck', report: 7, trigger: 'host_goal', host: 'Luminous' })];
      const F = facts(withOrder(CMD, 60, '막힘'), graph(evs));
      ok(SYN.test(F) && !/완료 1\/1/.test(F) && /지시 9 — 기억 기록: 이 지시로 건 목표의 결과 — 방금 \[r:s1\.\d+\] craft:CopperMiningPick×1 → 막힘 0\/1/.test(F), `F3: the same /ai goal again ${gap} s after the first completed, the new one stuck: the recipe line, and only the new command's own run`, F);
    }
  }
  // F4: a plan of which no step was taken (result accepted, decision set-refused) set no goal
  {
    const refused = E(500, 'plan_result', { result: 'accepted', report: 5, trigger: 'host_said', decision: 'set-refused', goal: 'smelt CopperBar 5 station:Furnace@9,9 mode=put → smelt CopperBar 5 station:Furnace@9,9 mode=take', why: '', say: '', reason: '', secs: 1 });
    const F = one(BAR, [refused, ord(500, BAR, '받음', '따름', 5), ord(490, BAR, '따름', '막힘', 5), ans(480, 8, 'smelt CopperBar 5 station:Furnace@3,0 mode=take'), ord(480, BAR, '막힘', '따름', 8), end(440, 8, 'smelt:CopperBar', 5, 'completed')]);
    ok(!/Furnace@9,9/.test(F) && /이 세운 목표 "smelt CopperBar 5 station:Furnace@3,0 mode=take"의 결과/.test(F) && /싣지 않음/.test(F), 'F4: the refused plan is not written as a plan that was set (and its steps do not count as smelt steps still to run)', F);
  }
  // made, then lost at a down: the report shows it — the recipe line is given
  {
    const lost = (ago) => { const r = withOrder(PICK, 600, '따름'); r.wake.trigger = 'back_up'; r.state.body.lost_on_down = [{ down: 3, ago_s: ago, fell_at: 'tile:10,10', items: { CopperMiningPick: 1 }, grave: null }]; return r; };
    const hasT = made(5, 1); hasT[2].d.t1 = NOW - 400;
    const F = facts(lost(120), graph(hasT));
    ok(SYN.test(F) && /^지시 9 — 기억 기록: .*craft:CopperMiningPick×1 → 완료 1\/1/m.test(F) && !/싣지 않음/.test(F), 'made 400 s ago, lost at a down 120 s ago (lost_on_down names it): the recipe line, and the make stated in the line of the order\'s goals', F);
    const noTime = lost(120); delete noTime.state.body.lost_on_down[0].ago_s;
    ok(/싣지 않음/.test(facts(lost(900), graph(hasT))) && SYN.test(facts(noTime, graph(hasT))), 'a loss before it was made does not count; a loss whose time is not given does (the recipe line)');
    { const r = withOrder(PICK, 600, '따름'); r.state.body.lost_on_down = [{ down: 3, ago_s: 120, items: { Wood: 34 } }]; ok(/싣지 않음/.test(facts(r, graph(hasT))), 'another item lost: not this one'); }
  }
  // the time base: "N분 전" of the graph line is play time, as in experience.recent and the memory queries
  { const mem = graph(made(5, 1)); mem.play = PLAY + 3000; const F = facts(withOrder(PICK, 600, '따름'), mem); ok(/— 57분 전 \[r:s1\.\d+\] craft:CopperMiningPick×1 → 완료 1\/1/.test(F), 'the run\'s age is counted from the character\'s play time now (memgraph ago), not from the wall clock', F); }
}

// maintain_options keeps b.do.maintain via body.gear_facts
{
  const base = { wake: { trigger: 'periodic' }, state: { body: { me: { hp: '100/100' } } } };
  const withOpts = { wake: { trigger: 'periodic' }, state: { body: { me: { hp: '100/100' }, maintain_options: ['CopperHelm[머리 착용] 13%(12/90) — ①수리 ScrapPart 5'] } } };
  const emptyOpts = { wake: { trigger: 'periodic' }, state: { body: { me: { hp: '100/100' }, maintain_options: [] } } };
  const bareLine = { wake: { trigger: 'periodic' }, state: { body: { me: { hp: '100/100' }, maintain_options: '닳은 장비 1개(CopperHelm 13%)' } } };
  ok(dropRules(base, { gearFacts: gearFactsOf(base) }).has('b.do.maintain') && !dropRules(withOpts, { gearFacts: gearFactsOf(withOpts) }).has('b.do.maintain')
    && dropRules(emptyOpts, { gearFacts: gearFactsOf(emptyOpts) }).has('b.do.maintain') && dropRules(bareLine, { gearFacts: gearFactsOf(bareLine) }).has('b.do.maintain'),
    'the full maintain_options (its lines) keeps b.do.maintain; none, empty or a bare line: dropped as before');
  const unknownDmg = { ...gearFactsOf(base), has_damaged_gear: null };
  const hasDmg = { ...gearFactsOf(base), has_damaged_gear: true };
  ok(!dropRules(base, { gearFacts: unknownDmg }).has('b.do.maintain') && !dropRules(base, { gearFacts: hasDmg }).has('b.do.maintain'),
    'gear_facts v2: has_damaged_gear true or null (missing inventory) keeps b.do.maintain');
}

// slim report (wake.slim === true)
console.log('F. 보고 줄이기 (wake.slim)');
{
  const { slimBrief, isSlim, SLIM_TEXT, SLIM_AT } = await import('../select-brief.mjs');
  const big = mk('@Gemini 구리 주괴 5개 제련해 줘', { state: { world: { chests: [CHEST('-32,30', 'CopperOre 22')] } } });
  big.state.world.places = [...big.state.world.places, ...Array.from({ length: 150 }, (_, i) => `ore:CopperOre@${100 + i},5 광석 벽, ${20 + i}칸, 9분 전에 봄`), '(ore:CopperOre 400곳 중 가까운 6곳만 실음 — 나머지는 기억 검색으로)'];
  big.recent.chat = Array.from({ length: 60 }, (_, i) => ({ id: i + 1, who: '호스트', ago_s: 6000 - i * 100, text: `말 ${i} ${'가'.repeat(60)}`, host: true }));
  const T2 = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-slim-'));
  const sel = (cfg = {}) => createSelector({ game, briefRaw, cfg, logsDir: fs.mkdtempSync(path.join(T2, 'logs-')) });
  const run = (s, r) => s.select({ pk: 'w/gemini', report: r, view: null, name: 'Gemini', recall: true, goalFacts: goalFactsOf(r), eventsFacts: eventsFrom(r) });
  const plain = run(sel(), big), slim = run(sel(), { ...big, wake: { ...big.wake, slim: true } }), cutOff = run(sel({ selectCut: false }), big), slimCutOff = run(sel({ selectCut: false }), { ...big, wake: { ...big.wake, slim: true } });
  ok(plain.log.cuts.length === 2 && plain.log.slim === undefined && plain.brief.includes('긴 목록(state.world.places') && JSON.stringify(plain.log).indexOf('"slim"') < 0, 'a report without wake.slim: its long lists cut as before, the brief speaks of cut lists, the log has no slim key', JSON.stringify(plain.log.cuts));
  ok(slim.log.cuts.length === 2 && slim.log.slim === true && slim.report.state.world.places.some((l) => String(l).includes('400곳 중 가까운 6곳만 실음')) && slim.report.recent.chat.length < big.recent.chat.length && slim.report.recent.chat_more === big.recent.chat.length - slim.report.recent.chat.length && slim.log.sent_chars < slim.log.report_chars,
    `wake.slim: secondary cut applies when selectCut is on (places ${slim.report.state.world.places.length}, recent.chat ${slim.report.recent.chat.length}, chat_more ${slim.report.recent.chat_more}), mod count line preserved`);
  ok(slimCutOff.log.cuts.length === 0 && slimCutOff.log.slim === true && JSON.stringify(slimCutOff.report.state.world.places) === JSON.stringify(big.state.world.places) && JSON.stringify(slimCutOff.report.recent.chat) === JSON.stringify(big.recent.chat),
    'wake.slim with selectCut off: no list is cut');
  ok(slim.brief.includes('긴 목록(state.world.places') && slim.brief === slimBrief(plain.brief) && slim.varying === plain.varying && slim.log.switches.cut === true && slim.log.fixed_chars === slim.brief.length && slim.log.brief_head_chars === slim.brief.length && !slimCutOff.brief.includes('긴 목록(state.world.places'), 'wake.slim: brief keeps [[cut]] when selectCut is on, aligns brief_head_chars with fixed_chars, and omits [[cut]] when selectCut is off');
  // Negative-savings guard: 7 unrelated IronOre lines (6 kept by PLACE_ORE, 1 short 20-char line dropped) -> placesMark would lengthen list, so cutReport must skip cutting it
  const negReport = mk('@Gemini 안녕', { state: { world: { places: [...Array.from({ length: 6 }, (_, i) => `ore:IronOre@${100 + i},0 광석 벽, ${10 + i}칸, ${'가'.repeat(420)}`), 'ore:IronOre@199,0, 99칸'] } } });
  const negOut = run(sel(), negReport);
  ok(!negOut.log.cuts.some((c) => c.list === 'places') && negOut.report.state.world.places.length === 7,
    'cutReport skips cutting a list when idx < work.length would lengthen it via cutMark (kept >= chars)', JSON.stringify(negOut.log.cuts));
  ok(!isSlim({ wake: { slim: 'true' } }) && !isSlim({ wake: { slim: 1 } }) && !isSlim({ report_slim: true }) && !isSlim(null) && !isSlim([]) && isSlim({ wake: { slim: true } }), 'only wake.slim === true makes a report slim');
  const b = cutOff.brief, sb = slimCutOff.brief;
  ok(sb.includes(SLIM_TEXT) && sb.indexOf(SLIM_TEXT) < sb.indexOf(SLIM_AT) && sb.indexOf(SLIM_TEXT) > sb.indexOf('## 기억 찾아보기') && sb.replace(`${SLIM_TEXT}\n`, '') === b && sb.indexOf(SLIM_TEXT) < sb.indexOf('작업량·계획 길이') && sb.indexOf(SLIM_TEXT) > sb.indexOf('결과는 Gemini 자신의 기록'), 'slimBrief: the paragraph in the memory section, after what recall results mean and before the prefetch line; nothing else changed');
  const whole = briefRaw.split('{{name}}').join('Gemini'), sw = slimBrief(whole), eol = whole.includes('\r\n') ? '\r\n' : '\n';
  ok(sw.replace(`${SLIM_TEXT.split('\n').join(eol)}${eol}`, '') === whole && sw.indexOf('보고 줄이기(') < sw.indexOf(SLIM_AT) && slimBrief(sb) !== sb === true, 'slimBrief on the whole brief.md (selection off, its own line ends) puts the paragraph at the same place');
  ok(slimBrief('x') === `x\n\n${SLIM_TEXT}\n`, 'slimBrief: a brief without that last section gets it at the end');
  fs.rmSync(T2, { recursive: true, force: true });
  {
    const { DOWN_RADIUS, DOWN_RECENT_H } = await import('../select-retrieve.mjs');
    const { readVitalsFacts, downsNearFromVitals } = await import('../vitalsfacts.mjs');
    const cs = fs.readFileSync(path.join(HERE, '..', '..', '..', 'Assets', 'AIPlayerSpike', 'Scripts', 'Core', 'AIReportSlim.cs'), 'utf8');
    const m = cs.match(/DownsNearRadius = ([\d.]+), DownsNearHours = ([\d.]+);/);
    ok(m && +m[1] === DOWN_RADIUS && +m[2] === DOWN_RECENT_H, `the mod keeps the downs the bridge counts: AIReportSlim DownsNearRadius / DownsNearHours = select-retrieve DOWN_RADIUS / DOWN_RECENT_H (${m?.slice(1)} / ${DOWN_RADIUS}, ${DOWN_RECENT_H})`);
    const D = (h, mi) => `2026-11-16 ${String(h).padStart(2, '0')}:${String(mi).padStart(2, '0')}:00 (10.0,20.0) enemy:Caveling`;
    const downs = [D(9, 0), D(9, 30), D(10, 0), D(10, 30), D(11, 0), D(11, 10)].map((text, i) => ({ id: i + 1, text }));
    const F = (s, d) => `${s}초 전 끝, 12초: Caveling. 쓰러진 적 없음. 나 쓰러짐 ${d}번, 받은 피해 40, 끝 체력 60/100. 이 월드 전적: Caveling 싸움 9번 중 쓰러짐 2번`;
    const fights = [F(9000, 0), F(8000, 0), F(7000, 0), F(6000, 0), F(5000, 0), F(4000, 0), F(3000, 0), F(20, 1)].map((text, i) => ({ id: i + 1, text }));
    const full = { wake: { trigger: 'fight_end' }, timeline: [], state: { body: { me: { tile: '0,0' } } }, recent: { downs, fights } };
    const keptF = fights.filter((x, i) => i >= fights.length - 4 || +x.text.match(/^(\d+)초/)[1] <= 600);
    const slimR = { ...full, wake: { trigger: 'fight_end', slim: true }, recent: { downs, fights: keptF, fights_more: fights.length - keptF.length } };
    const fullVf = vitalsFrom(full), slimVf = vitalsFrom(slimR);
    const a = downsNearFromVitals(readVitalsFacts(fullVf), { radius: DOWN_RADIUS, hours: DOWN_RECENT_H, trigger: full.wake.trigger });
    const b = downsNearFromVitals(readVitalsFacts(slimVf), { radius: DOWN_RADIUS, hours: DOWN_RECENT_H, trigger: slimR.wake.trigger });
    ok(a.tied && b.tied && a.recent === b.recent && a.n === b.n && a.total === b.total && a.recent === 6, `downsNearFromVitals: the slim report gives the whole report's judgement (tied ${b.tied}, recent ${b.recent}, n ${b.n}, total ${b.total})`);
    const R1 = retrieve(full, { game: null, view: null, table, vitalsFacts: fullVf }), R2 = retrieve(slimR, { game: null, view: null, table, vitalsFacts: slimVf });
    const dl = (R) => R.facts.filter((l) => l.startsWith('가장 최근에 쓰러진 곳'));
    ok(dl(R1).length === 1 && JSON.stringify(dl(R1)) === JSON.stringify(dl(R2)), 'the fact line about the latest down place is the same with the slim report', JSON.stringify(dl(R2)));
  }
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK${game ? '' : ' — WARNING: the fact-line blocks were SKIPPED (no KG data: set KG_DATA)'}`);
process.exit(fails ? 1 : 0);
