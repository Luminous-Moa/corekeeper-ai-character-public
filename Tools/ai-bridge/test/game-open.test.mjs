// What a report opens of the game knowledge, and what the host's words bring into the prompt (2026-11-11
// 게임지식-답-수정; session 코어키퍼-AI-캐릭터 work/2026-11/2026-11-11-게임지식-답-수정.md):
//   1. viewForCall: the mod's own wording and the host's words open the things they name; a teammate's words, the
//      character's own words and a monster's name do not
//   2. the same view reaches recall through plan.mjs (a game query answers about a thing only this report names)
//   3. hostMentions: whole names, one object each, no everyday word
//   4. hostKnowledge: the fact lines of what the host named (the three sentences of the 2026-11-11 play)
//   5. the memory index: seen facilities without a recipe list
// Needs the game graph (KG_DATA or Tools/knowledge/data). The parts that need the repair rules and aliases of
// rules.json are skipped, with a note, on a graph built before them.
// Run: node test/game-open.test.mjs
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { withQueryGuide } from '../memory.mjs';
import { findGame, context, memoryIndex, runQueries } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { createSelector, FACTS_HEAD } from '../select.mjs';
import { stockFrom, goalFrom, eventsFrom, gearFacts, makeOrderReport } from './report-fixture.mjs';
import { readSideBundle } from '../select.mjs';
import { retrieve, viewForCall, reportKeys, hostMentions, hostTexts, loadTable, HOST_THINGS, HOST_LINE, HOST_RULES, HOST_RULE, SALVAGE_TAIL, salvageLine, salvageable } from '../select-retrieve.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const { game } = findGame();
if (!game) { console.log('ALL 0 CHECKS OK — WARNING: SKIPPED (no KG data: set KG_DATA)'); process.exit(0); }
const table = loadTable();
const briefTpl = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const briefRaw = withQueryGuide(briefTpl);
const key = (n) => game.byName.get(n), id = (n) => +key(n).slice(2);
const NEW = !!game.nodes['r:repair-scrap'];   // the graph has the repair rules, the facility link and the aliases
const REPAIR = key('SalvageAndRepairStation'), SCRAP = key('ScrapPart');
// the mod's maintenance text (AIMaintenance.cs:422 with Missing :238 and CostsText :241)
const MAINT = '장비 정비: 자기 pending 없음. station:SalvageAndRepairStation@-1,-2 장비 WoodMiningPick(슬롯 12, 부서짐): 실제 비용 ScrapPart 1(main 0); ScrapPart 1개 부족(main 0/1). 상자 꺼내기/준비 필요';
const mk = (order, patch = {}) => makeOrderReport(order, {
  state: {
    body: {
      me: { hp: '100/100', hunger: 60, hand: 'WoodSword', tile: '0,0', bag: {}, gear: '곡괭이 1자루 중 쓸 수 있는 것 1자루' },
      ...(patch.state?.body || {}),
    },
    ...(patch.state?.work ? { work: patch.state.work } : {}),
    ...(patch.state?.world ? { world: patch.state.world } : {}),
  },
  ...(patch.wake ? { wake: patch.wake } : {}),
  ...(patch.timeline ? { timeline: patch.timeline } : {}),
  ...(patch.recent ? { recent: patch.recent } : {}),
});
// a character early in the game: it has seen the basic workbench and the furnace, holds wood and ore
const known = { seenId: ['WoodenWorkBench', 'Furnace', 'CopperOre', 'Wood', 'CopperBar'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] };
const parseMaintGoal = (text) => {
  const m = String(text || '').match(/^장비 정비 (repair|upgrade|salvage|recover) 1회/);
  if (!m) return null;
  const item = (String(text).match(/ · item=([A-Za-z0-9]+)/) || [])[1] || '';
  const sm = String(text).match(/ · slot=(\d+)/);
  return { do: 'maintain', item, count: 1, mode: m[1], slot: sm ? +sm[1] : -1 };
};
const goalFactsOf = (r) => {
  const work = r?.state?.work || {};
  const running = work.goal_now?.text && work.goal_now.text !== '없음';
  const nowText = running ? work.goal_now.text : '';
  let now = null;
  if (nowText) now = parseMaintGoal(nowText) || { do: 'gather', item: 'Wood', count: 10, mode: '', slot: -1 };
  let last = null;
  const lastSe = Array.isArray(r?.timeline) ? [...r.timeline].reverse().find((e) => e?.kind === 'step_end') : null;
  if (!now && lastSe?.step) {
    const p = parseMaintGoal(lastSe.step) || { do: 'gather', item: 'Wood', mode: '', slot: -1 };
    last = { do: p.do, item: p.item, mode: p.mode, where: '', slot: p.slot, outcome: lastSe.outcome || 'blocked', in_timeline: true, answer_report: 0, move_blocked: false, items: [] };
  }
  return goalFrom(r, { now, last });
};
const gearFactsOf = (r) => {
  const body = r?.state?.body || {};
  const work = r?.state?.work || {};
  const tl = Array.isArray(r?.timeline) ? r.timeline : [];
  const slots = Array.isArray(body.inventory_actions?.bag_slots) ? body.inventory_actions.bag_slots : [];
  const brokenSlots = slots.filter((s) => /^부서짐/.test(String(s?.state || ''))).map((s) => s.slot);
  const maintTl = tl.filter((e) => e?.kind === 'maintenance_result').map((e) => e.text).join(' ');
  const mo = String(work.maintenance || maintTl || '');
  const lack = mo.match(/([A-Z][A-Za-z0-9]{2,}) (\d+)개 부족\(main (\d+)\/(\d+)\)/);
  const about = (mo.match(/장비 ([A-Z][A-Za-z0-9]{2,})\(.*?\): 실제 비용/) || [])[1] || '';
  const g = goalFactsOf(r);
  const mg = g.now || g.last;
  const shortages = lack ? { mode: mg?.mode || 'repair', item: about, slot: mg?.slot ?? -1, list: [{ item: lack[1], need: +lack[4], have: +lack[3], lack: +lack[2] }] } : null;
  const moShown = Array.isArray(body.maintain_options) && body.maintain_options.length > 0;
  return gearFacts({
    hand: { item: String(body.me?.hand || '').split(' ')[0] || '', slot: 0, wear: 'usable', broken: false, worn: false },
    usable_picks: 1,
    broken_bag_slots: brokenSlots,
    has_damaged_gear: brokenSlots.length > 0,
    alert: { has: tl.some((e) => e?.kind === 'gear_alert') },
    maintain_options: { shown: moShown, count: moShown ? body.maintain_options.length : 0 },
    shortages,
  });
};
const bare = { seenId: ['Wood'].map(id), heldId: [], tiles: [], dropSrc: [], dropItem: [] };   // nothing but wood
const viewOf = (r, kn = known) => viewForCall(game, kg.openView(game, kn), r, goalFactsOf(r), eventsFrom(r));
const run = (r, kn = known) => retrieve(r, { game, view: viewOf(r, kn), table, stock: stockFrom(r), goalFacts: goalFactsOf(r), eventsFacts: eventsFrom(r), gearFacts: gearFactsOf(r) });

// ---------------------------------------------------------------- 1. what a report opens
console.log('1. viewForCall: what a report opens');
{
  const v0 = kg.openView(game, bare);
  ok(!v0.open.has(SCRAP) && !v0.open.has(REPAIR), '(a character that has seen only wood: the repair station and scrap parts are closed)');
  const v = viewOf(mk(null, { timeline: [{ kind: 'maintenance_result', ago_s: 1, text: MAINT }] }), bare);
  ok(v.open.has(SCRAP), 'the mod\'s cost wording ("실제 비용 ScrapPart 1(main 0)") opens ScrapPart');
  ok(v.open.has(key('WoodMiningPick')), 'and the item that text names');
  for (const [f, r] of [
    ['gear_alert', mk(null, { timeline: [{ kind: 'gear_alert', ago_s: 1, text: '수리에 ScrapPart 필요' }] })],
    ['craft_needed', mk(null, { state: { work: { craft_needed: 'ScrapPart(목표 품목): 재료 없음' } } })],
    ['can_do.gather', mk(null, { state: { world: { can_do: { gather: ['ScrapPart'], craft: {}, smelt: {} } } } })],
    ['cook', mk(null, { state: { world: { cook: { ingredients: 'ScrapPart 1' } } } })],
  ])
    ok(viewOf(r, bare).open.has(SCRAP), `also in ${f} (written by the mod from what it observed)`);
  // one open rule with the mod (AIKnowledge.OpenStationKinds): a station in view, remembered or on the base board (all three go to
  // world.places) or in the bag opens its recipes; a station never seen does not
  {
    const CW = key('CopperWorkbench'), TW = key('TinWorkbench');
    const recipesOf = (k) => (game.in[k]?.crafted_at || []).map((e) => e[1]);
    const opens = (v, k) => v.stations.has(k) && recipesOf(k).every((r) => v.recipes.has(r));
    const placesRep = (text) => mk(null, { state: { world: { places: [text] } } });
    ok(CW && TW && recipesOf(CW).length > 0 && !opens(kg.openView(game, bare), CW), '(a character that has seen only wood: the copper workbench\'s recipes are closed)');
    ok(opens(viewOf(placesRep('station:CopperWorkbench@4,0 본 제작대, 4칸'), bare), CW), '(a) a station in view (world.places) opens its recipes');
    ok(opens(viewOf(placesRep('station:CopperWorkbench@40,0 본 제작대, 40칸'), bare), CW), '(b) a remembered station (world.places) opens its recipes');
    ok(opens(viewOf(placesRep('station:CopperWorkbench@-9,0 본 제작대, 9칸'), bare), CW), '(c) a station only on the base board (world.places from PlanStations) opens its recipes');
    ok(opens(viewOf(mk(null, { state: { body: { me: { hp: '1/1', bag: { CopperWorkbench: 1 }, gear: '' } } } }), bare), CW), '(d) a station in the bag (me.bag) opens its recipes');
    ok(!opens(viewOf(placesRep('station:CopperWorkbench@4,0 본 제작대, 4칸'), bare), TW), '(e) a station never seen stays closed');
    // (c') the team report took the base board's station out of places (state.world.team.base only): body.stock.stations still
    // carries it (the mod's stock stations read the base board too), and the call's side bundle opens it as the mod does
    const teamRep = mk(null, { state: { world: { places: ['base 기지 (0,0), 0칸'], team: { base: ['station:CopperWorkbench@-9,0 공용 제작대'] } } } });
    const stock = { v: 2, scopes: { know: { label: '아는 상자 합(남의 몫 포함)', items: {}, noway: [], unseen: [] } }, outside_lines: [], chests: [],
      stations: [{ key: 'station:CopperWorkbench@-9,0', kind: 'station', id: 'CopperWorkbench', x: -9, y: 0, in_view: false }] };
    const S = readSideBundle({ stock }, teamRep);
    ok(!opens(viewForCall(game, kg.openView(game, bare), teamRep, goalFactsOf(teamRep), eventsFrom(teamRep)), CW)
      && opens(viewForCall(game, kg.openView(game, bare), teamRep, null, null, null, S), CW),
      "(c') a base board station only in team.base: the side bundle's body.stock.stations opens its recipes (the report text alone does not)");
  }
  // plan.short carries step text chosen by the model (outputs/stations) and is NOT in modTexts; only structured obs_facts.suppressed_craft_items opens omitted shortage items as named
  {
    const TIN_WB = key('TinWorkbench'), COPPER_BAR = key('CopperBar');
    const shortRep = mk(null, { state: { work: { plan: { now: 'craft TinWorkbench 1', short: '계획 재료 부족 예상: CopperBar 2 모자람(1단계 craft TinWorkbench 1: 0/2 — 가방 0, 제작대 10칸 안 상자 0)' } } } });
    const vNoObs = viewForCall(game, kg.openView(game, bare), shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), null);
    const vEmptyObs = viewForCall(game, kg.openView(game, bare), shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), { v: 1, suppressed_craft_items: [] });
    const vBadObs = viewForCall(game, kg.openView(game, bare), shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), { v: 99, suppressed_craft_items: ['CopperBar'] });
    const obsWithShort = { v: 1, suppressed_craft_items: ['CopperBar', 'MushroomBrute'] };
    const obsWithKnownFalse = { v: 1, known: false, suppressed_craft_items: ['CopperBar', 'MushroomBrute'] };
    const obsWithKnownTrue = { v: 1, known: true, suppressed_craft_items: ['CopperBar', 'MushroomBrute'] };
    const obsSpoofTrue = { known: true, suppressed_craft_items: ['CopperBar'] };
    const obsSpoofCamel = { known: true, suppressedCraftItems: ['CopperBar'] };
    const vWithObs = viewForCall(game, kg.openView(game, bare), shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsWithShort);
    const vKnownFalse = viewForCall(game, kg.openView(game, bare), shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsWithKnownFalse);
    const vKnownTrue = viewForCall(game, kg.openView(game, bare), shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsWithKnownTrue);
    const vSpoofTrue = viewForCall(game, kg.openView(game, bare), shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsSpoofTrue);
    const vSpoofCamel = viewForCall(game, kg.openView(game, bare), shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsSpoofCamel);
    const kWithObs = reportKeys(game, shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsWithShort);
    const kKnownFalse = reportKeys(game, shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsWithKnownFalse);
    const kKnownTrue = reportKeys(game, shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsWithKnownTrue);
    const kSpoofTrue = reportKeys(game, shortRep, goalFactsOf(shortRep), eventsFrom(shortRep), obsSpoofTrue);
    ok(TIN_WB && COPPER_BAR
      && !vNoObs.open.has(TIN_WB) && !vNoObs.open.has(COPPER_BAR)
      && !vEmptyObs.open.has(TIN_WB) && !vEmptyObs.open.has(COPPER_BAR)
      && !vBadObs.open.has(COPPER_BAR)
      && !vSpoofTrue.open.has(COPPER_BAR) && !vSpoofCamel.open.has(COPPER_BAR)
      && !kSpoofTrue.named.includes(COPPER_BAR),
      'plan.short alone opens neither step output/station (TinWorkbench) nor shortage items (CopperBar), and invalid/spoofed-known obs_facts open nothing');
    ok(vWithObs.open.has(COPPER_BAR) && !vWithObs.open.has(TIN_WB) && !vWithObs.open.has(key('MushroomBrute'))
      && kWithObs.named.includes(COPPER_BAR) && !kWithObs.seen.includes(COPPER_BAR) && !kWithObs.named.includes(TIN_WB),
      'obs_facts.suppressed_craft_items opens only the omitted shortage item (CopperBar) as named, leaving TinWorkbench and monsters closed');
    const eqKeys = (a, b) => JSON.stringify(a) === JSON.stringify(b);
    const eqView = (a, b) => eqKeys([...a.open].sort(), [...b.open].sort()) && eqKeys([...a.stations].sort(), [...b.stations].sort()) && eqKeys([...a.recipes].sort(), [...b.recipes].sort());
    ok(eqView(vKnownFalse, vWithObs) && eqView(vKnownTrue, vWithObs)
      && eqKeys(kKnownFalse, kWithObs) && eqKeys(kKnownTrue, kWithObs),
      'valid v1 obs_facts with wire known:false or known:true opens CopperBar identically to valid v1 without known');
    const selPlain = createSelector({ game, briefRaw }).select({ report: shortRep, view: kg.openView(game, bare), name: 'Gemini', stock: stockFrom(shortRep), goalFacts: goalFactsOf(shortRep), eventsFacts: eventsFrom(shortRep), gearFacts: gearFactsOf(shortRep), obsFacts: obsWithShort });
    const selFalse = createSelector({ game, briefRaw }).select({ report: shortRep, view: kg.openView(game, bare), name: 'Gemini', stock: stockFrom(shortRep), goalFacts: goalFactsOf(shortRep), eventsFacts: eventsFrom(shortRep), gearFacts: gearFactsOf(shortRep), obsFacts: obsWithKnownFalse });
    const selTrue = createSelector({ game, briefRaw }).select({ report: shortRep, view: kg.openView(game, bare), name: 'Gemini', stock: stockFrom(shortRep), goalFacts: goalFactsOf(shortRep), eventsFacts: eventsFrom(shortRep), gearFacts: gearFactsOf(shortRep), obsFacts: obsWithKnownTrue });
    const selSpoof = createSelector({ game, briefRaw }).select({ report: shortRep, view: kg.openView(game, bare), name: 'Gemini', stock: stockFrom(shortRep), goalFacts: goalFactsOf(shortRep), eventsFacts: eventsFrom(shortRep), gearFacts: gearFactsOf(shortRep), obsFacts: obsSpoofTrue });
    ok(!selPlain.log.obs_facts_warning && !selFalse.log.obs_facts_warning && !selTrue.log.obs_facts_warning
      && selFalse.facts === selPlain.facts && selTrue.facts === selPlain.facts
      && selFalse.brief === selPlain.brief && selTrue.brief === selPlain.brief
      && selFalse.varying === selPlain.varying && selTrue.varying === selPlain.varying
      && !!selSpoof.log.obs_facts_warning,
      'selector.select: valid v1 obs_facts with wire known:false or known:true matches plain v1 with no warning; spoofed known:true emits obs_facts_warning');
  }
  // the fields that carry words the model or the host chose (a goal's item, a plan step, a reason) open nothing:
  // review 2026-11-11 — "실행 관측([현재 목표 OctarineBar(OctarineBar) 1개 모으기 …" opened OctarineBar for its own goal
  const OCT = key('OctarineBar');
  const echo = mk(null, {
    timeline: [
      { kind: 'event', seq: 1, ago_s: 3, text: '실행 관측([현재 목표 OctarineBar(OctarineBar) 1개 모으기, 목표 세대 3, 실행 1] 채집: 아는 곳 없음)' },
      { kind: 'event', seq: 2, ago_s: 2, text: '호스트 지시 #1을 미룸(나무 곡괭이로는 OctarineBar를 캘 수 없음)' },
      { kind: 'step_end', ago_s: 1, step: 'gather OctarineBar 5', outcome: 'blocked', basis: "현재 목표 'OctarineBar(OctarineBar) 1개 모으기'의 완료 조건을 확인함" },
      { kind: 'execution_observation', ago_s: 1, text: "… / 현재 실행의 원래 목표 'OctarineBar(OctarineBar) 1개 모으기'(목표 세대 3, 실행 1)" },
      { kind: 'goal_observation', ago_s: 1, text: "목표 'OctarineBar(OctarineBar) 5개 모으기'" },
      { kind: 'life_observation', ago_s: 1, text: '생활 목록 열림: 제작 > OctarineBar, 1쪽(목록을 둘러보는 것만으로는 몸 행동과 목표가 바뀌지 않음).' },
    ],
    state: {
      work: {
        goal_now: { text: 'OctarineBar(OctarineBar) 1개 모으기', by: 'me' },
        plan: { now: 'gather OctarineBar 1', next: [], stopped: { at: 'gather OctarineBar 5', why: 'hold: OctarineBar는 아직 못 캠', left: [] }, paused: '남은 계획 단계(craft OctarineBar 1)' },
      },
    },
  });
  ok(OCT && !viewOf(echo, bare).open.has(OCT), 'timeline events/step_end/observations, plan.stopped.why, plan.paused: the model\'s own goal coming back in the mod\'s lines opens nothing');
  // only ObjectID spellings are read in the mod\'s wording: its fixed Korean guidance does not open things in every call
  const fixed = mk(null, {
    timeline: [{ kind: 'maintenance_result', ago_s: 1, text: '폐품 조각 1개 부족' }],
    state: {
      world: {
        can_do: { craft: {}, smelt: { 'station:x': ['지금 가방 0개·시설 근처 상자 0개로 최대 0개'] } },
        cook: { pots: '없음', ingredients: '없음', best: '없음' },
        farm: { note: '물뿌리개는 물에서 채움', hoe: 'None', water_can: 'None' },
      },
    },
  });
  ok(!['InventoryChest', 'CookingPot', 'WaterCan'].some((n) => viewOf(fixed, bare).open.has(key(n)) && !v0.open.has(key(n))) && !viewOf(fixed, bare).open.has(SCRAP) && viewOf(fixed, bare).open.size === viewOf(mk(null), bare).open.size, 'the mod\'s fixed Korean sentences ("시설 근처 상자", "요리 솥 입력 칸", "물뿌리개는") and Korean names in its wording open nothing; nor does "None"');
  // can_do.craft and can_do.craft_short: the stations they list are in use (seen, with their lists); what the lists name is open
  const vc = viewOf(mk(null, { state: { world: { can_do: { craft: { CopperWorkbench: ['CopperMiningPick: CopperBar 0/3, Wood 0/5'] }, smelt: {}, stations_in_view: [] } } } }), bare);
  ok(vc.stations.has(key('CopperWorkbench')) && vc.open.has(key('CopperMiningPick')) && vc.recipes.has(key('CopperMiningPick')), 'can_do.craft: its station is a seen station (its recipes open), the things it lists are open');
  const vcs = viewOf(mk(null, { state: { world: { can_do: { craft: {}, craft_short: { CopperWorkbench: ['CopperMiningPick'] }, smelt: {}, stations_in_view: [] } } } }), bare);
  ok(vcs.stations.has(key('CopperWorkbench')) && vcs.open.has(key('CopperMiningPick')) && vcs.recipes.has(key('CopperMiningPick')), 'can_do.craft_short: its station is a seen station (its recipes open), the things it lists are open');
  // a thing only named is not a seen station
  const vn = viewOf(mk(null, { timeline: [{ kind: 'gear_alert', ago_s: 1, text: 'CopperWorkbench가 필요함' }] }), bare);
  ok(vn.open.has(key('CopperWorkbench')) && !vn.stations.has(key('CopperWorkbench')) && !vn.open.has(key('CopperMiningPick')), 'a station the mod only names: open, but not seen — its recipes stay closed');
  // not opened: a teammate's words, the character's own words, the goal text, the quoted request, a monster
  const mate = mk(null, { timeline: [{ kind: 'chat', id: 1, who: 'Solar', to: 'Gemini', to_me: true, ago_s: 3, text: '@Gemini 고철(ScrapPart)은 폐품 조각이야' }] });
  ok(!viewOf(mate, bare).open.has(SCRAP), 'a teammate\'s chat line naming ScrapPart opens nothing');
  ok(!viewOf(mk(null, { timeline: [{ kind: 'my_decision', report: 1, ago_s: 5, what: 'set', why: 'ScrapPart 모으기' }], state: { work: { plan: { now: 'gather ScrapPart 3', next: ['craft ScrapPart 1'] }, extra: [{ item: 'ScrapPart', count: 1, why: 'x' }] } } }), bare).open.has(SCRAP), 'the character\'s own words (my_decision, plan steps, extra) open nothing');
  ok(!viewOf(mk(null, { state: { work: { goal_now: { text: 'ScrapPart(ScrapPart) 1개 모으기', by: 'me' }, expedition: { at: '0,0', near: ['원래 부탁 @Gemini ScrapPart 구해 줘'] } } } }), bare).open.has(SCRAP), 'the goal text and expedition (worded from what was asked) open nothing');
  ok(!viewOf(mk(null, { timeline: [{ kind: 'event', seq: 1, ago_s: 1, text: '쓰러짐(적 근처(마지막으로 본 적: MushroomBrute 0.8 hp540))' }, { kind: 'step_end', ago_s: 1, step: 'explore', outcome: 'blocked', basis: 'CavelingBrute 근처' }] }), bare).open.has(key('MushroomBrute')) && !viewOf(mk('@Gemini MushroomBrute 조심해'), bare).open.has(key('MushroomBrute')), 'a monster is never opened by its name (the mod\'s wording or the host\'s)');
  // the host's words open what they name
  ok(viewOf(mk('@Gemini ScrapPart 있어?'), bare).open.has(SCRAP) && viewOf(mk('@Gemini 폐품 조각이 필요해'), bare).open.has(SCRAP), 'the host\'s words open what they name (ObjectID name, the game\'s Korean name)');
  const open2 = mk(null, { wake: { trigger: 'periodic' }, state: { work: { host_orders: [{ id: 3, text: '@Gemini 폐품 조각을 모아 줘', active: true, ago_s: 400, state: '따름' }, { id: 2, text: '@Gemini 구리 작업대를 놓아 줘', ago_s: 900, state: '끝남', closed: true }] } } });
  ok(viewOf(open2, bare).open.has(SCRAP) && !viewOf(open2, bare).open.has(key('CopperWorkbench')), 'an order still open counts; a closed one does not');
  const prefOnly = mk(null, { wake: { trigger: 'periodic' }, state: { world: { base: { where: '코어 (0,0)', plan_prefs: [{ id: 'p1', text: 'ScrapPart 모아서 폐품 조각 상자 옆에 밭 넓게' }] } } } });
  ok(!viewOf(prefOnly, bare).open.has(SCRAP) && !reportKeys(game, prefOnly, goalFactsOf(prefOnly), eventsFrom(prefOnly)).named.includes(SCRAP), 'state.world.base.plan_prefs alone does not open undisclosed items');
  // the same function twice, and the given view untouched
  const r = mk('@Gemini ScrapPart 있어?', { timeline: [{ kind: 'chat', id: 1, who: 'Luminous', to: 'Gemini', to_me: true, ago_s: 0, host: true, text: '@Gemini ScrapPart 있어?' }, { kind: 'maintenance_result', ago_s: 1, text: MAINT }] }), once = viewOf(r, bare), twice = viewForCall(game, once, r, goalFactsOf(r), eventsFrom(r));
  ok(once.open.size === twice.open.size && once.stations.size === twice.stations.size && once.recipes.size === twice.recipes.size && !v0.open.has(SCRAP), 'applied twice it changes nothing more; the known.json view is not touched');
  const K = reportKeys(game, r, goalFactsOf(r), eventsFrom(r));
  ok(K.named.includes(SCRAP) && !K.seen.includes(SCRAP), 'reportKeys: a named thing is "named", not "seen"');
  // Early core boss statues stay out of openView.stations until activated; mid/late biome statues open normally.
  {
    const HIVE_ST = key('LarvaHiveBossStatue'), RITUAL = key('RitualDagger');
    const NATURE_ST = key('NatureBossStatue'), BIRD_SCAN = key('BirdBossScanner');
    const hiveKnown = { seenId: [id('LarvaHiveBossStatue')], heldId: [], tiles: [], dropSrc: [], dropItem: [] };
    const vHive = kg.openView(game, hiveKnown);
    ok(HIVE_ST && RITUAL && vHive.open.has(HIVE_ST) && !vHive.stations.has(HIVE_ST) && !vHive.recipes.has(RITUAL) && !vHive.open.has(RITUAL),
      'openView: seen LarvaHiveBossStatue opens the statue itself, not its station recipes or RitualDagger');
    const natureKnown = { seenId: [id('NatureBossStatue')], heldId: [], tiles: [], dropSrc: [], dropItem: [] };
    const vNature = kg.openView(game, natureKnown);
    ok(NATURE_ST && BIRD_SCAN && vNature.stations.has(NATURE_ST) && vNature.recipes.has(BIRD_SCAN) && vNature.open.has(BIRD_SCAN),
      'openView: seen NatureBossStatue (BiomeBossStatue) opens its station recipes including BirdBossScanner');
    const vHostMention = viewOf(mk('@Gemini LarvaHiveBossStatue 확인해 줘'), hiveKnown);
    const vModMention = viewOf(mk(null, { timeline: [{ kind: 'gear_alert', ago_s: 1, text: 'LarvaHiveBossStatue 확인' }] }), hiveKnown);
    ok(!vHostMention.stations.has(HIVE_ST) && !vHostMention.recipes.has(RITUAL) && !vHostMention.open.has(RITUAL)
      && !vModMention.stations.has(HIVE_ST) && !vModMention.recipes.has(RITUAL) && !vModMention.open.has(RITUAL),
      'viewForCall: mentioning LarvaHiveBossStatue in host chat or mod wording does not open RitualDagger');
    const vCanDoCraft = viewOf(mk(null, { state: { world: { can_do: { craft: { LarvaHiveBossStatue: ['RitualDagger: IronBar 0/15, AncientGemstone 0/3'] }, smelt: {}, stations_in_view: [] } } } }), hiveKnown);
    const vStationsInView = viewOf(mk(null, { state: { world: { can_do: { craft: {}, smelt: {}, stations_in_view: ['station:LarvaHiveBossStatue@8,5'] } } } }), hiveKnown);
    ok(vCanDoCraft.stations.has(HIVE_ST) && vCanDoCraft.recipes.has(RITUAL) && vCanDoCraft.open.has(RITUAL)
      && vStationsInView.stations.has(HIVE_ST) && vStationsInView.recipes.has(RITUAL) && vStationsInView.open.has(RITUAL),
      'viewForCall: once activated and listed in can_do.craft or stations_in_view, LarvaHiveBossStatue opens as a station with RitualDagger');
    const dumpOnlyNodes = Object.fromEntries(Object.entries(game.nodes).map(([k, n]) => {
      const { facts: _facts, ...rest } = n;
      return [k, rest];
    }));
    const dumpOnlyGraph = kg.indexGraph({ ...game, nodes: dumpOnlyNodes });
    const vDumpHive = kg.openView(dumpOnlyGraph, hiveKnown);
    const vDumpNature = kg.openView(dumpOnlyGraph, natureKnown);
    ok(vDumpHive.open.has(HIVE_ST) && !vDumpHive.stations.has(HIVE_ST) && !vDumpHive.recipes.has(RITUAL) && !vDumpHive.open.has(RITUAL)
      && vDumpNature.stations.has(NATURE_ST) && vDumpNature.recipes.has(BIRD_SCAN) && vDumpNature.open.has(BIRD_SCAN),
      'openView (dump-only graph without facts): LarvaHiveBossStatue stays closed while NatureBossStatue opens normally');
    const outOfViewRep = mk(null, { state: { world: { can_do: { craft: {}, smelt: {}, stations_in_view: [] } } } });
    const activeStock = {
      v: 2,
      scopes: { know: { label: '아는 상자 합(남의 몫 포함)', items: {}, noway: [], unseen: [] } },
      outside_lines: [],
      chests: [],
      stations: [{ key: 'station:LarvaHiveBossStatue@8,5', kind: 'station', id: 'LarvaHiveBossStatue', x: 8, y: 5, in_view: false }],
    };
    const inactiveStock = { ...activeStock, stations: [] };
    const sideActive = readSideBundle({ stock: activeStock }, outOfViewRep);
    const sideInactive = readSideBundle({ stock: inactiveStock }, outOfViewRep);
    const vOutActive = viewForCall(game, kg.openView(game, hiveKnown), outOfViewRep, null, null, null, sideActive);
    const vOutInactive = viewForCall(game, kg.openView(game, hiveKnown), outOfViewRep, null, null, null, sideInactive);
    ok(vOutActive.stations.has(HIVE_ST) && vOutActive.recipes.has(RITUAL) && vOutActive.open.has(RITUAL)
      && !vOutInactive.stations.has(HIVE_ST) && !vOutInactive.recipes.has(RITUAL) && !vOutInactive.open.has(RITUAL),
      'viewForCall: out-of-view activated LarvaHiveBossStatue in body.stock.stations keeps RitualDagger open; absent when inactive stays closed');
  }
}

// ---------------------------------------------------------------- 2. recall sees the same view (plan.mjs)
console.log('2. plan(): recall answers about what this report names');
{
  const { createPlan } = await import('../plan.mjs');
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-open-')), Wd = 'e'.repeat(32), dir = path.join(T, Wd, 'gemini');
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'events.jsonl'), '');
  fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 100 }));
  // as on 2026-11-11: the repair station made and placed (seen, held), scrap parts never seen
  fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ ...known, seenId: [...known.seenId, id('SalvageAndRepairStation')] }));
  const mkPlan = (selector) => {
    const seen = [];
    const plan = createPlan({ MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } }, cfg: { prefetchTtlMin: 30, aiPlayers: T, recall: true },
      call: async (m, brief, turn) => { seen.push(turn); return { ok: true, ms: 1, detail: '', text: turn.includes('검색 결과:') ? '{"decision":"hold","why":"w"}' : JSON.stringify({ decision: 'recall', recall: [{ q: 'game', op: 'how', target: 'ScrapPart' }, { q: 'game', op: 'station', target: 'SalvageAndRepairStation' }] }) }; },
      game, briefFor: () => 'brief', busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: () => {}, recallLog: () => {}, selector });
    return { plan, seen };
  };
  const old = game.nodes[REPAIR] && (game.out[REPAIR]?.uses_item || []).length > 0;   // with the link, the seen station opens scrap parts by itself
  const CLOSED = "'폐품 조각'를 하나로 정하지 못함 (열린 것 가운데 없음)";
  // the report's opening is part of the fact search: with selectFacts off, the master switch off or no selector, recall
  // sees known.json's view alone, as before this feature
  for (const [name, selector, opens] of [['prompt selection on', createSelector({ game, briefRaw }), true], ['selectFacts off', createSelector({ game, briefRaw, cfg: { selectFacts: false } }), false],
    ['promptSelect off', createSelector({ game, briefRaw, cfg: { promptSelect: false } }), false], ['no selector', null, false]]) {
    const { plan, seen } = mkPlan(selector);
    const rep49 = mk('@Gemini 곡괭이 수리해 줘', {
      timeline: [{ kind: 'chat', id: 1, who: 'Luminous', to: 'Gemini', to_me: true, ago_s: 0, host: true, text: '@Gemini 곡괭이 수리해 줘' }, { kind: 'maintenance_result', ago_s: 1, text: MAINT }],
      state: { body: { me: { hp: '100/100', tile: '0,0', bag: { WoodMiningPick: 1 }, hand: 'WoodMiningPick', gear: '' } } },
    });
    await plan({ member: 'gemini', world: Wd, report_id: 49, goal_rev: 1, report: rep49, goal_facts: goalFactsOf(rep49), events_facts: eventsFrom(rep49) });
    const res = seen[1] || '';
    ok(res.includes('너의 검색 요청: [{"q":"game","op":"how","target":"ScrapPart"}'), `${name}: recall echoes the original request`);
    if (opens || old) ok(seen.length === 2 && /o:\d+ 폐품 조각 \(how, 이 캐릭터가 본 범위\)\n  \(아는 얻는 법 없음\)\n  설명: 필요 없는 아이템을 분해하여 얻은/.test(res), `${name}: "game how ScrapPart" is answered ${opens ? 'in the call whose report names it (the cost text)' : '(this graph: the seen repair station opens it)'}, with the description line`, res.slice(res.indexOf('검색 결과:'), res.indexOf('검색 결과:') + 400));
    else ok(seen.length === 2 && res.includes(CLOSED), `${name}: recall sees known.json's view alone — "game how ScrapPart" is "not among the open things", as before`, res.slice(res.indexOf('검색 결과:'), res.indexOf('검색 결과:') + 300));
    ok(/\(여기서 만드는 레시피 목록이 없는 시설 — 제작대가 아님/.test(res) && !res.includes('본 적 없는 제작대라'), `${name}: "game station SalvageAndRepairStation" says it is a facility without recipes`);
    if (!old) {
      const { plan: p2, seen: s2 } = mkPlan(selector);
      await p2({ member: 'gemini', world: Wd, report_id: 50, goal_rev: 1, report: mk(null, { wake: { trigger: 'periodic' }, timeline: [{ kind: 'chat', id: 1, who: 'Solar', to: 'Gemini', to_me: true, ago_s: 3, text: '@Gemini ScrapPart 줄까?' }] }) });
      ok((s2[1] || '').includes(CLOSED), `${name}: a report that does not name it (only a teammate does): "not among the open things", as before`);
    }
  }
  // valid v1 obs_facts with wire known:false or known:true matches plain v1 across first turn and recall search; spoofed known:true stays closed with warning
  {
    const WdObs = 'f'.repeat(32), dirObs = path.join(T, WdObs, 'gemini');
    fs.mkdirSync(dirObs, { recursive: true });
    fs.writeFileSync(path.join(dirObs, 'events.jsonl'), '');
    fs.writeFileSync(path.join(dirObs, 'exp_state.json'), JSON.stringify({ play: 100 }));
    fs.writeFileSync(path.join(dirObs, 'known.json'), JSON.stringify(bare));
    const shortRep = mk(null, { wake: { trigger: 'periodic' }, state: { work: { plan: { now: 'craft TinWorkbench 1', short: '계획 재료 부족 예상: CopperBar 2 모자람' } } } });
    const runObs = async (obs_facts) => {
      const turns = [], warns = [];
      const p = createPlan({
        MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } },
        cfg: { prefetchTtlMin: 30, aiPlayers: T, recall: true },
        call: async (m, brief, turn) => {
          turns.push(turn);
          return { ok: true, ms: 1, detail: '', text: turn.includes('검색 결과:') ? '{"decision":"hold","why":"w"}' : JSON.stringify({ decision: 'recall', recall: [{ q: 'game', op: 'how', target: 'CopperBar' }] }) };
        },
        game, briefFor: () => 'brief', busy: new Set(),
        preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) },
        log: () => {}, recallLog: () => {},
        selector: createSelector({ game, briefRaw }),
        onSideWarnings: (w) => warns.push(w),
      });
      await p({ member: 'gemini', world: WdObs, report_id: 60, goal_rev: 1, report: shortRep, stock: stockFrom(shortRep), goal_facts: goalFactsOf(shortRep), events_facts: eventsFrom(shortRep), gear_facts: gearFactsOf(shortRep), obs_facts });
      return { turns, warns };
    };
    const rPlain = await runObs({ v: 1, suppressed_craft_items: ['CopperBar'] });
    const rFalse = await runObs({ v: 1, known: false, suppressed_craft_items: ['CopperBar'] });
    const rTrue = await runObs({ v: 1, known: true, suppressed_craft_items: ['CopperBar'] });
    const rSpoof = await runObs({ known: true, suppressed_craft_items: ['CopperBar'] });
    ok(rPlain.turns.length === 2 && /o:\d+ 구리 주괴 \(how, 이 캐릭터가 본 범위\)/.test(rPlain.turns[1])
      && rFalse.turns[0] === rPlain.turns[0] && rFalse.turns[1] === rPlain.turns[1]
      && rTrue.turns[0] === rPlain.turns[0] && rTrue.turns[1] === rPlain.turns[1]
      && !rPlain.warns.some((w) => w.obs_facts)
      && !rFalse.warns.some((w) => w.obs_facts)
      && !rTrue.warns.some((w) => w.obs_facts)
      && (rSpoof.turns[1] || '').includes("'구리 주괴'를 하나로 정하지 못함 (열린 것 가운데 없음)")
      && rSpoof.warns.some((w) => !!w.obs_facts),
      'plan(): valid v1 obs_facts with known:false or known:true yields identical first turn and recall search with no warning; spoofed known:true stays closed with warning');
  }
  try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* ignore */ }
}

// ---------------------------------------------------------------- 3. the names in the host's words
console.log('3. hostMentions: whole names, one object each');
{
  const names = (t, patch) => { const r = mk(t, patch); return hostMentions(game, r, goalFactsOf(r), eventsFrom(r)).map((m) => game.nodes[m.k].name).join(','); };
  ok(names('@Gemini 분해 및 수리 작업대를 만들면 수리돼') === 'SalvageAndRepairStation', '"분해 및 수리 작업대를 만들면 수리돼": the repair station');
  ok(names('@Gemini 상자 15개를 (-40,10) 주변에 놓아 줘') === 'InventoryChest' && names('@Gemini 용광로(39,-13)에 구리 광석 20개를 넣어 둬') === 'Furnace,CopperOre', 'a name before an amount, a bracket or a particle');
  ok(names('@Gemini 구리 곡괭이 만들어 줘') === 'CopperMiningPick' && names('@Gemini 구리 곡괭이 만들지 마') === '' && names('@Gemini 구리 곡괭이 만들었어?') === '', 'before a verb of obtaining only when it is an order to obtain it');
  ok(names('@Gemini 버섯 야수 잡아줘') === '' && names('@Gemini 나무꾼처럼 일해') === '' && names('@모두 구리를 대량으로 캐서 풀세트를 맞춰보자.') === '', '"버섯 야수" (the host\'s word for a monster), "나무꾼", "구리를": no thing named');
  ok(names('@Gemini 그림을 그려 봐, 고치면 말해 줘. 표지도.') === '', 'everyday words that are also game names (그림, 고치, 표지) name nothing');
  ok(names('@Gemini 동굴인이 오면 도망쳐') === '', 'a monster named by the host: nothing (never opened by name)');
  ok(names('/ai goal CopperOre(CopperOre) 20개 모으기') === 'CopperOre' && names('@Gemini 나무랑 구리 광석을 가져와') === 'Wood,CopperOre', 'an ObjectID spelling; two things in the order said, each once');
  const ht = (r) => hostTexts(r, goalFactsOf(r), eventsFrom(r)).join('|');
  ok(ht(mk('@Gemini a', { wake: { trigger: 'periodic' }, recent: { chat: [{ id: 1, who: 'Luminous', host: true, text: '옛말' }] }, timeline: [] })) === '@Gemini a' && ht(mk(null, { timeline: [{ kind: 'chat', id: 1, who: 'Solar', text: '동료 말' }, { kind: 'chat', id: 2, who: 'Luminous', host: true, text: '새 말' }] })) === '새 말', 'hostTexts: the order, and on host_said the newest host line of the chat — never a teammate\'s');
  if (NEW) ok(names('@Gemini 수리대는 주괴 5개') === 'SalvageAndRepairStation' && names('@Gemini 분해하면 고철이 나와') === 'ScrapPart' && names('@Gemini 수리대에 고철 있어?') === 'SalvageAndRepairStation,ScrapPart', 'aliases: 수리대, 고철');
  else console.log('  (aliases SKIPPED: the graph was built before rules.json had them)');
}

// ---------------------------------------------------------------- 4. the fact lines of what the host named
console.log('4. hostKnowledge: the fact lines');
{
  const host = (R) => R.hostKnow.join('\n');
  // the three sentences of the 2026-11-11 play, for a character that has no repair station yet
  const A = run(mk('@Gemini 분해 및 수리 작업대를 만들면 수리돼')), FA = host(A);
  ok(/^호스트 말의 "분해 및 수리 작업대" = 분해 및 수리 작업대\(SalvageAndRepairStation\) \[o:\d+\]: 아는 곳 없음\(아직 모름\)(?: · 수리 비용 재료 폐품 조각\(ScrapPart\): 가방에 지금 0개)? · 게임 설명 "도구와 장비 등 필요 없는 물건을 폐기 처분하거나 부서진 물건을 정비합니다\."/.test(FA), 'sentence 1: the line names what the host said, the object, what the character has of it (first) and the game\'s description', FA);
  ok(/만드는 곳\(하나면 됨\) 기본 작업대\(WoodenWorkBench\).*재료\(모두 필요\) 나무\(Wood\) ×5\(가방 0\), 구리 주괴\(CopperBar\) ×5\(가방 0\)/.test(FA) && /여기서 만드는 레시피 목록은 없는 시설$/m.test(FA), 'how it is made (where, what, what the bag holds), that nothing is made at it', FA);
  ok(A.seeds.length === 0 && A.trees.length === 0 && !/만들기\(/.test(A.facts.join('\n')), 'it is not an order to make it: nothing is wanted, no making line');
  ok(A.facts.slice(-A.hostKnow.length).join('\n') === FA && !/하라|해야|하세요|할 것/.test(FA), 'the lines are the last fact lines, worded as facts');
  if (NEW) {
    ok(A.hostKnow.length === 3 && A.hostKnow[1].startsWith('게임 규칙 r:repair-scrap: [게임 데이터] ') && A.hostKnow[2].startsWith('게임 규칙 r:salvage-scrap: [게임 데이터] '), 'with the repair and salvage rules after it', FA);
    const B = run(mk('@Gemini 수리대는 주괴 5개')), FB = host(B);
    ok(/^호스트 말의 "수리대" = 분해 및 수리 작업대\(SalvageAndRepairStation\)/.test(FB) && /구리 주괴\(CopperBar\) ×5\(가방 0\)/.test(FB) && B.hostKnow.length === 3, 'sentence 2 "수리대는 주괴 5개": the alias resolves; the recipe line says 구리 주괴 ×5', FB);
    const C = run(mk('@Gemini 분해하면 고철이 나와')), FC = host(C);
    ok(/^호스트 말의 "고철" = 폐품 조각\(ScrapPart\) \[o:\d+\]: 가방에 지금 0개 · 게임 설명 "필요 없는 아이템을 분해하여 얻은 다양한 소재입니다\. 분해 및 수리 작업대에서 아이템을 수리하는 데 씁니다\." · 만드는 법은 아직 모름$/m.test(FC) && /게임 규칙 r:salvage-scrap: .*폐품 조각\(ScrapPart\)이 나온다/.test(FC), 'sentence 3 "분해하면 고철이 나와": scrap parts — the bag, the description, "not known" (never seen: whether a recipe exists is not told), and the salvage rule', FC);
    // both named: the rules once
    const D = run(mk('@Gemini 수리대에서 고철로 수리해'));
    ok(D.hostKnow.filter((l) => l.startsWith('호스트 말의')).length === 2 && D.hostKnow.filter((l) => l.startsWith('게임 규칙 r:')).length === 2, 'the station and the scrap in one sentence: two lines, each rule once', host(D));
    // it has the station placed: still the rules (they are the point), no recipe
    const E = run(mk('@Gemini 수리대에서 곡괭이 수리해', { state: { world: { places: ['base 기지 (0,0), 0칸', 'station:SalvageAndRepairStation@-1,-2 본 제작대, 1칸'] } } }));
    ok(/아는 곳 station:SalvageAndRepairStation@-1,-2/.test(host(E)) && !/만드는 곳|재료\(모두 필요\)/.test(E.hostKnow[0]) && E.hostKnow.length === 3, 'a station it already has placed: where it is, no recipe, the rules', host(E));
  } else console.log('  (the rule and alias sentences SKIPPED: the graph was built before rules.json had them)');
  // a thing it has, without a rule: no line
  ok(run(mk('@Gemini 용광로에 구리 광석을 넣어', { state: { world: { places: ['station:Furnace@3,0 본 제작대, 3칸'] }, body: { me: { hp: '1/1', bag: { CopperOre: 9 }, gear: '' } } } })).hostKnow.length === 0, 'a placed furnace and ore in the bag: nothing to add');
  ok(run(mk('@Gemini 상자 15개를 놓아 줘', { state: { body: { me: { hp: '1/1', bag: { InventoryChest: 3 }, gear: '' } } } })).hostKnow.length === 0 && run(mk('@Gemini 상자에 넣어', { state: { world: { chests: ['InventoryChest (1,1) 5칸, Gemini가 놓음: 1분 전에 열었을 때 빈 칸 2/18, 든 것 Wood 3'] } } })).hostKnow.length === 0, 'chests in the bag, or a known chest: no line (and never a recipe for a thing it has)');
  // a thing a making line is about: no second line
  const M1 = run(mk('@Gemini 구리 곡괭이 만들어 줘', { state: { world: { places: ['station:CopperWorkbench@4,0 본 제작대, 4칸'] } } }), { ...known, seenId: [...known.seenId, id('CopperWorkbench')] });
  ok(M1.seeds.length === 1 && M1.hostKnow.length === 0 && /구리 곡괭이\(CopperMiningPick\) 만들기\(지시 9/.test(M1.facts[0]), 'a thing the making line above is about gets no second line', M1.facts.join('\n'));
  // closed knowledge stays closed: a station never seen gives no recipe
  const N = run(mk('@Gemini 구리 모루 있어?'), bare);
  ok(/호스트 말의 "구리 모루"/.test(host(N)) && / · 만드는 법은 아직 모름 · /.test(host(N)) && !/재료\(모두 필요\)/.test(host(N)) && /제작대\(레시피 목록은 아직 못 봄\)/.test(host(N)), 'a station named by the host that was never seen: no recipe, no recipe list', host(N));
  // caps
  const many = run(mk('@Gemini 구리 모루, 구리 작업대, 주석 작업대, 철 작업대 중에 뭐가 있어?'), bare);
  ok(many.hostKnow.filter((l) => l.startsWith('호스트 말의')).length === HOST_THINGS && HOST_THINGS === 2, `at most ${HOST_THINGS} things a call`, host(many));
  const all = [A, many, N].flatMap((R) => R.hostKnow);
  ok(all.every((l) => l.length <= (l.startsWith('게임 규칙') ? HOST_RULE : HOST_LINE)) && A.hostKnow.filter((l) => l.startsWith('게임 규칙 r:')).length <= HOST_RULES, `a line is at most ${HOST_LINE} characters, a rule line ${HOST_RULE}, ${HOST_RULES} rule lines a call (longest here ${Math.max(...all.map((l) => l.length))})`);
  // a teammate's words bring nothing; the facts switch turns the lines off
  ok(run(mk(null, { wake: { trigger: 'periodic' }, timeline: [{ kind: 'chat', id: 1, who: 'Solar', to: 'Gemini', text: '@Gemini 분해 및 수리 작업대를 만들어' }] })).hostKnow.length === 0, 'a teammate naming the station: no line');
  const rSel = mk('@Gemini 분해 및 수리 작업대를 만들면 수리돼');
  const sel = (cfg) => createSelector({ game, briefRaw, cfg }).select({ report: rSel, view: kg.openView(game, known), name: 'Gemini', goalFacts: goalFactsOf(rSel), eventsFacts: eventsFrom(rSel) });
  ok(sel({}).facts.startsWith(FACTS_HEAD) && sel({}).facts.includes('- 호스트 말의 "분해 및 수리 작업대"') && sel({ selectFacts: false }).facts === '', 'select(): the lines go out under the fact head; selectFacts off: none');
}

// ---------------------------------------------------------------- 4b. the cases of the independent review (2026-11-11)
// work/2026-11/2026-11-11-게임지식-답-검수/검수.md: each of these gave a line it should not have.
console.log('4b. review cases: places, other meanings, bans, repeats');
{
  const lines = (t, patch, kn) => run(mk(t, patch), kn).hostKnow;
  const names = (t, patch) => { const r = mk(t, patch); return hostMentions(game, r, goalFactsOf(r), eventsFrom(r)).map((m) => game.nodes[m.k].name).join(','); };
  const BAG = { state: { body: { me: { hp: '116/116', hunger: 60, hand: 'CopperMiningPick', tile: '0,-2', bag: { CopperMiningPick: 1, WoodMiningPick: 1, CopperBar: 3, Wood: 6 }, gear: '' } } } };
  // 1. a thing named as a place: no recipe; any chest it knows is a known chest
  const chest = { state: { ...BAG.state, world: { chests: ['CopperChest (3,2) 4칸: CopperOre 10'], places: ['base 기지 (0,0), 2칸', 'chest:CopperChest@3,2 상자, 4칸'] } } };
  ok(lines('@Gemini 상자에 구리 광석 넣어', chest).length === 0, '"상자에 구리 광석 넣어" with a copper chest known: no line (a chest of another kind is a known chest)', lines('@Gemini 상자에 구리 광석 넣어', chest).join('\n'));
  const noChest = run(mk('@Gemini 상자에 구리 광석 넣어', BAG)).facts.join('\n');
  ok(!/상자\(InventoryChest\)|만드는 곳|나무\(Wood\)/.test(noChest), 'the same with no chest known: the chest is a place — no line of it, no recipe', noChest);
  for (const t of ['@Gemini 나무에 숨어 있어', '@Gemini 포털로 와', '@Gemini 침대에서 자고 와', '@Gemini 용광로 옆에 서 있어']) ok(lines(t, BAG).length === 0, `"${t.slice(8)}": a place — no line`, lines(t, BAG).join('\n'));
  if (NEW) {
    const at = lines('@Gemini 수리대에서 곡괭이 수리해 줘', BAG);
    ok(at.length === 3 && /^호스트 말의 "수리대" = .*: 아는 곳 없음\(아직 모름\) · 수리 비용 재료 폐품 조각\(ScrapPart\): 가방에 지금 0개 · 게임 설명/.test(at[0]) && !/만드는 곳|재료\(모두 필요\)|만드는 법/.test(at[0]), '"수리대에서 … 수리해 줘" (none known): named as a place — what it is and the rules, no recipe', at[0]);
  }
  // 2. words of another meaning
  ok(names('@Gemini 슬라임을 잡아 줘') === '' && names('@Gemini 슬라임이 몰려와 조심해') === '' && names('@Gemini 폭탄이 터지니까 물러서') === '', 'a name that is also a monster\'s, in a sentence of fighting or danger: not the thing (슬라임, 폭탄)');
  ok(names('@Gemini 슬라임 5개 모아 줘') === 'Slime', 'the same name with an amount and a verb of getting: the thing');
  ok(names('@Gemini 전선을 유지해') === '' && names('@Gemini 전선에서 물러나') === '' && names('@Gemini 전선 5개 만들어 줘') === 'ElectricalWire', 'an everyday word (전선): only with an amount or a verb that handles a thing');
  ok(names('@Gemini Player 근처로 와') === '' && names('@Gemini None') === '' && names('@Gemini Water 조심해. Lava도 조심') === '', 'ObjectID spellings that are values, not things (None, Player, Water, Lava): nothing');
  ok(!viewOf(mk('@Gemini None'), bare).open.has('o:0') && !viewOf(mk(null, { timeline: [{ kind: 'step_end', ago_s: 1, step: 'none', outcome: 'blocked', basis: 'None' }], state: { world: { farm: { hoe: 'None', water_can: 'None' } } } }), bare).open.has('o:0'), 'o:0 (None) is never opened — not by the host, not by the mod\'s wording');
  if (NEW) {
    ok(names('@Gemini 뉴스 스크랩은 됐어') === '' && names('@Gemini 그건 폐품이야 버려') === '' && names('@Gemini 폐품 처리 좀 해') === '' && names('@Gemini 스크랩해 둬') === '', '"스크랩", "폐품" are not aliases (everyday uses)');
    ok(JSON.stringify(game.nodes[SCRAP].alias) === '["고철"]' && JSON.stringify(game.nodes[REPAIR].alias) === '["수리대","분해대","수리 작업대","분해 작업대","분해 수리대"]', 'the aliases: 고철 / 수리대·분해대·수리 작업대·분해 작업대·분해 수리대');
    // 3. bans and refusals: no line, with or without a particle
    for (const t of ['@Gemini 수리대는 만들지 마', '@Gemini 수리대 만들지 마', '@Gemini 수리대 필요 없어', '@Gemini 그대로 수리대로 가지 말고 기다려', '@Gemini 수리대를 만들었어?']) ok(lines(t, BAG).length === 0, `"${t.slice(8)}": no line`, lines(t, BAG).join('\n').slice(0, 200));
    ok(viewOf(mk('@Gemini 수리대는 만들지 마'), bare).open.has(REPAIR), '(the thing is still open: recall answers about it)');
    ok(lines('@Gemini 고철 몇 개 있어?', BAG).length === 3 && lines('@Gemini 수리대를 만들면 수리돼', BAG).length === 3, 'a question or a statement about the thing is not a ban: the lines');
    // 4. said once: an order that stays open is not said again in later calls
    const open = (trigger, state, text = '@Gemini 수리대에서 곡괭이 수리해 줘') => mk(null, {
      wake: { trigger },
      timeline: [{ kind: 'chat', id: 1, who: 'Luminous', host: true, ago_s: 300, text }],
      state: { ...BAG.state, work: { host_orders: [{ id: 9, text, active: true, ago_s: 300, state }] } },
    });
    ok(run(open('host_said', '받음')).hostKnow.length === 3, 'the call of the new words (host_said): the lines');
    for (const tr of ['goal_done', 'periodic', 'action_replan']) ok(run(open(tr, '따름')).hostKnow.length === 0, `a later call (${tr}) with the order still open: not said again`);
    ok(viewOf(open('periodic', '따름'), bare).open.has(REPAIR) && viewOf(open('periodic', '따름'), bare).open.has(SCRAP), '…while the things stay open for recall');
    const make = run(open('goal_done', '따름', '@Gemini 수리대 1개 만들어 줘'));
    ok(make.seeds.some((x) => x.name === 'SalvageAndRepairStation') && make.hostKnow.length === 3 && /만드는 법은 위의 만들기 줄/.test(make.hostKnow[0]), 'a later call of an open order to make the thing: its line and rules stay (beside the making line)', make.facts.join('\n').slice(0, 300));
    const newer = mk('@Gemini 구리 모루는 뭐야?', {
      state: {
        ...BAG.state,
        work: {
          host_orders: [
            { id: 9, text: '@Gemini 구리 모루는 뭐야?', active: true, ago_s: 0, state: '받음' },
            { id: 3, text: '@Gemini 수리대에서 곡괭이 수리해 줘', ago_s: 500, state: '따름' },
          ],
        },
      },
    });
    ok(run(newer).hostKnow.length === 1 && run(newer).hostKnow[0].includes('"구리 모루"'), 'new words beside an older open order: only the new words\' thing');
  }
  ok(lines('/ai goal 착용 해제 CopperHelm 1개', BAG).length === 0 && lines('/ai goal GalaxiteOre(GalaxiteOre) 20개 모으기', BAG).length === 0, 'a /ai command is not a sentence about the thing: no line');
  // 6. small things
  const never = lines('@Gemini 갈락사이트 광석은 뭐야?', BAG, bare)[0] || '', anvil = lines('@Gemini 구리 모루는 뭐야?', BAG, bare)[0] || '';
  ok(/만드는 법은 아직 모름$/.test(never) && / · 만드는 법은 아직 모름 · /.test(anvil) && !/레시피 없음|본 적 없음/.test(never + anvil), 'a thing never seen: one wording whether or not the game has a recipe for it', `${never}\n${anvil}`);
  ok(/: 가방에 지금 0개 · 게임 설명/.test(never) && /: 아는 곳 없음\(아직 모름\) · 게임 설명/.test(anvil), 'what the character has of it comes first (a cut line keeps it)', `${never}
${anvil}`);
}

// ---------------------------------------------------------------- 4c. what the mod reports lacking (2026-11-11 실기)
// The live play: bag ScrapPart 0, a worn pick, broken spare picks. "수리대에서 곡괭이 수리해 줘" -> maintain repair ->
// the mod: "ScrapPart 1개 부족(main 0/1)" -> two action_replan calls with no fact line, and the model held.
console.log('4c. the thing the mod reports lacking: its knowledge and the bag\'s salvage candidates');
{
  const LACKING = '장비 정비: 자기 pending 없음. station:SalvageAndRepairStation@-40,15 장비 CopperMiningPick(변형 0, 닳음(내구도 60/400, 15%) — 곧 부서짐, 개수 1): 실제 비용 ScrapPart 1(main 0); ScrapPart 1개 부족(main 0/1). 상자 꺼내기/준비 필요';
  const slots = [{ slot: 0, item: 'CopperMiningPick', variation: 0, state: '새것(내구도 400/400)', count: 1 }, { slot: 1, item: 'SmallLantern', variation: 0, count: 1 }, { slot: 2, item: 'CopperWorkbench', variation: 0, count: 1 },
    { slot: 5, item: 'WoodMiningPick', variation: 0, state: '부서짐(내구도 0/최대 200)', count: 1 }, { slot: 6, item: 'WoodSword', variation: 0, state: '쓸 만함(내구도 74/88, 84%)', count: 1 },
    { slot: 7, item: 'WoodMiningPick', variation: 0, state: '쓸 만함(내구도 65/200, 32%)', count: 1 }, { slot: 8, item: 'Wood', variation: 0, count: 3 }, { slot: 9, item: 'WoodMiningPick', variation: 0, state: '부서짐(내구도 0/최대 200)', count: 1 },
    { slot: 14, item: 'CopperMiningPick', variation: 0, state: '닳음(내구도 60/400, 15%)', count: 1 }];
  const ORDER = '@Gemini 수리대에서 곡괭이 수리해 줘';
  const stuck = (patch = {}) => {
    const baseStuck = mk(null, {
      wake: { trigger: 'action_replan' },
      timeline: [{ kind: 'maintenance_result', ago_s: 1, text: LACKING }],
      state: {
        work: {
          goal_now: { text: '장비 정비 repair 1회 · item=CopperMiningPick · slot=14 · where=station:SalvageAndRepairStation@-40,15', by: 'me', source: 'llm:gemini#1' },
          host_orders: [{ id: 5, text: ORDER, active: true, ago_s: 21, state: '따름' }],
        },
        body: {
          me: { hp: '107/107', hunger: 60, hand: 'CopperMiningPick', tile: '-40,14', bag: { CopperMiningPick: 2, WoodMiningPick: 3, WoodSword: 1, Wood: 3 }, gear: '' },
          inventory_actions: { bag_slots: slots, equipment: '착용: head[51]=WoodHelm' },
        },
        world: {
          places: ['base 기지 (-32,32), 20칸', 'station:SalvageAndRepairStation@-40,15 본 제작대, 1칸'],
          chests: ['InventoryChest (-32,30) 18칸, Gemini가 놓음: 2분 전에 열었을 때 빈 칸 2/18, 든 것 WallDirtBlock 403, ScrapPart 11, Wood 31'],
        },
      },
    });
    if (patch.wake) baseStuck.wake = { ...baseStuck.wake, ...patch.wake };
    if (patch.timeline) baseStuck.timeline = patch.timeline;
    if (patch.work) Object.assign(baseStuck.state.work, patch.work);
    if (patch.body) Object.assign(baseStuck.state.body, patch.body);
    if (patch.world) Object.assign(baseStuck.state.world, patch.world);
    return baseStuck;
  };
  const R = run(stuck()), F = R.facts.join('\n');
  ok(R.lack.join() === 'ScrapPart' && /^모드가 모자란다고 본 재료 폐품 조각\(ScrapPart\) \[o:\d+\]: 1개 부족\(모드가 정비 판단 때 센 본 가방\+파우치\+시설 10칸 안 상자 0\/필요 1\) · 이번 보고의 본 가방에 0개 · 아는 상자 합\(남의 몫 포함\)에 11 · 게임 설명 "필요 없는 아이템을 분해하여 얻은/.test(R.hostKnow[0] || ''), 'action_replan with the mod\'s "ScrapPart 1개 부족(main 0/1)": a line of the lacking thing — how many (the mod\'s count, said as 본 가방+파우치), this report\'s bag, the chest that holds it, the description', F);
  ok(/^가방의 장비·도구 칸\(.*\) 6개 중 4개: slot 5 WoodMiningPick 부서짐\(내구도 0\/최대 200\), slot 9 WoodMiningPick 부서짐\(내구도 0\/최대 200\), slot 7 WoodMiningPick 쓸 만함\(내구도 65\/200, 32%\), slot 0 CopperMiningPick 새것\(내구도 400\/400\) · 모드가 분해를 거절하는 것: 착용 중인 장비, 손에 든 물건, 지금 주 도구로 쓰는 곡괭이·무기, 하나뿐인 쓸 수 있는 곡괭이·무기 · /.test(R.hostKnow[1] || ''), 'the bag\'s gear and tools the salvage rule seems to cover: broken first, then kinds held twice; not stacking things, not the slot being repaired (14); and what the mod refuses', R.hostKnow[1]);
  ok(!/분해하라|분해해야|분해하세요|분해할 것/.test(F) && !/slot 14|slot 2 |slot 8 |Wood 3/.test(R.hostKnow[1]), 'facts only: nothing says to salvage; the workbench, the wood and the repair\'s own slot are not listed');
  if (NEW) ok(R.hostKnow.length === 3 && R.hostKnow[2].startsWith('게임 규칙 r:salvage-scrap: ') && !F.includes('r:repair-scrap'), 'with the rule of how it is obtained (r:salvage-scrap), not the repair rule', F);
  ok(R.goals.has('maintain') && !F.includes('호스트 말의'), 'the maintain section goes with it; the host\'s open order is not said again');
  ok(R.hostKnow.every((l) => l.length <= (l.startsWith('게임 규칙') ? HOST_RULE : HOST_LINE)), 'the lines keep the caps');
  // every call that reports it, whatever the trigger and without any host order
  for (const tr of ['periodic', 'goal_done', 'retry']) ok(run(stuck({ wake: { trigger: tr }, work: { host_orders: [] } })).lack.length === 1, `also on ${tr}, with no host order`);
  // nothing lacking: nothing added
  const fine = run(stuck({ timeline: [{ kind: 'maintenance_result', ago_s: 1, text: '장비 정비: 자기 pending 없음. 실제 내구도 변화 확인; ScrapPart 가방·파우치 3→2, 실제 감소 1, 요청 비용 1.' }] }));
  ok(fine.lack.length === 0 && fine.hostKnow.length === 0, 'a maintenance text that reports no shortage: no line');
  ok(run(stuck({ timeline: [{ kind: 'event', seq: 1, ago_s: 1, text: '실행 관측(ScrapPart 1개 부족(main 0/1))' }, { kind: 'step_end', ago_s: 1, step: 'maintain', outcome: 'blocked', basis: 'ScrapPart 1개 부족(main 0/1)' }] })).lack.length === 0, 'only the fields the mod writes from what it observed count (not events / step_end)');
  // no gear in the bag: the lacking line alone
  const bare2 = run(stuck({ body: { inventory_actions: { bag_slots: [{ slot: 8, item: 'Wood', variation: 0, count: 3 }] } } }));
  ok(bare2.hostKnow.filter((l) => l.startsWith('가방의 장비')).length === 0 && bare2.lack.length === 1, 'no gear in the bag: no candidate line');
  // the host names the lacking thing in the same call: said once, both rules
  const both = run(stuck({
    wake: { trigger: 'host_said' },
    timeline: [
      { kind: 'maintenance_result', ago_s: 1, text: LACKING },
      { kind: 'chat', id: 1, who: 'Luminous', host: true, ago_s: 0, text: '@Gemini 고철이 없으면 장비를 분해해서 고쳐 줘' },
    ],
    work: { host_orders: [{ id: 6, text: '@Gemini 고철이 없으면 장비를 분해해서 고쳐 줘', active: true, ago_s: 0, state: '받음' }] },
  }));
  if (NEW) ok(both.hostKnow.filter((l) => l.includes('폐품 조각(ScrapPart) [o:')).length === 1 && both.hostKnow.filter((l) => l.startsWith('게임 규칙 r:')).length === 2 && both.hostKnow.at(-2).startsWith('게임 규칙 r:salvage-scrap'), 'the host names the lacking thing too: one line of it, the salvage rule first', both.hostKnow.join('\n').slice(0, 400));
  // 3. the first call of an order to repair at the station: what it holds of the repair material
  if (NEW) {
    const st0 = stuck();
    const first = run(mk(ORDER, { state: { body: { me: st0.state.body.me, inventory_actions: st0.state.body.inventory_actions }, world: { places: st0.state.world.places, chests: st0.state.world.chests } } }));
    ok(/^호스트 말의 "수리대" = .*: 아는 곳 station:SalvageAndRepairStation@-40,15 · 수리 비용 재료 폐품 조각\(ScrapPart\): 가방에 지금 0개, 아는 상자 합\(남의 몫 포함\)에 11 · 게임 설명/.test(first.hostKnow[0] || '') && first.lack.length === 0, '"수리대에서 곡괭이 수리해 줘" (first call): the host line says what it holds of the repair material (bag 0, the chest)', first.hostKnow[0]);
    ok(!/수리 비용 재료/.test(run(mk('@Gemini 수리대는 뭐야?', { state: { world: { places: st0.state.world.places } } })).hostKnow[0] || 'x'), 'a sentence that is not about repairing: no such part');
    ok(!/\d+개 필요|비용 \d/.test(first.hostKnow[0]), 'how many the repair takes is not stated (the mod reads the real cost)');
  }

  // ---- 4d. lackfix (stale shortage, maintain_options, irreversible notice)
  console.log('4d. the shortage only while it is now; the mod\'s maintain_options list; the irreversible notice kept');
  const noLine = (R) => R.lack.length === 0 && !R.hostKnow.some((l) => /^(모드가 모자란다고 본 재료|가방의 장비)/.test(l));
  const stRef = stuck();
  const REPAIR_STEP = stRef.state.work.goal_now.text;
  const other = { work: { goal_now: { text: 'Wood 10 모으기', by: 'me', source: 'llm:gemini#2' } } };
  const none = {
    work: { goal_now: { text: '없음', by: 'none' } },
    timeline: [{ kind: 'maintenance_result', ago_s: 1, text: LACKING }, { kind: 'step_end', ago_s: 78, step: REPAIR_STEP, source: 'host', outcome: 'blocked' }],
  };
  const endedOther = {
    work: { goal_now: { text: '없음', by: 'none' } },
    timeline: [{ kind: 'maintenance_result', ago_s: 1, text: LACKING }, { kind: 'step_end', ago_s: 5, step: 'Wood 10 모으기', source: 'llm:gemini#2', outcome: 'completed' }],
  };
  for (const [what, p] of [
    ['another goal runs now', other],
    ['no goal runs and the latest goal is another kind', endedOther],
    ['no goal at all (no step_end)', { work: { goal_now: { text: '없음', by: 'none' } } }],
    ['no goal runs, the latest goal a repair of another piece', { work: { goal_now: { text: '없음', by: 'none' } }, timeline: [{ kind: 'maintenance_result', ago_s: 1, text: LACKING }, { kind: 'step_end', ago_s: 5, step: '장비 정비 repair 1회 · item=WoodSword · slot=6 · where=station:SalvageAndRepairStation@-40,15', source: 'host', outcome: 'blocked' }] }],
    ['no goal runs, the latest goal the same repair, but me.bag holds 11', { ...none, body: { me: { ...stRef.state.body.me, bag: { ...stRef.state.body.me.bag, ScrapPart: 11 } } } }],
    ['host_said, another goal', { ...other, wake: { trigger: 'host_said' } }],
    ['a salvage maintenance goal runs (it reads no cost)', { work: { goal_now: { text: '장비 정비 salvage 1회 · item=WoodMiningPick · slot=5 · where=station:SalvageAndRepairStation@-40,15', by: 'me' } } }],
    ['a new repair goal on another piece, before the mod judged it', { work: { goal_now: { text: '장비 정비 repair 1회 · item=WoodSword · slot=6 · where=station:SalvageAndRepairStation@-40,15', by: 'me' } } }],
  ]) {
    const S1 = run(stuck(p));
    ok(noLine(S1) && !S1.goals.has('maintain'), `M1 stale shortage text, ${what}: no lacking line, no candidate line, no maintain section from it`, S1.hostKnow.join('\n').slice(0, 300));
  }
  const filledUp = run(stuck({ body: { me: { ...stRef.state.body.me, bag: { ...stRef.state.body.me.bag, ScrapPart: 11 } }, inventory_actions: { ...stRef.state.body.inventory_actions, bag_slots: [...slots, { slot: 20, item: 'ScrapPart', variation: 0, count: 11 }] } } }));
  ok(noLine(filledUp), 'M1 the repair goal still runs but me.bag has ScrapPart 11 ≥ need 1: no line (never "가방 0" next to 11)', filledUp.hostKnow.join('\n').slice(0, 200));
  const some = run(stuck({ timeline: [{ kind: 'maintenance_result', ago_s: 1, text: LACKING.replace('ScrapPart 1(main 0); ScrapPart 1개 부족(main 0/1)', 'ScrapPart 5(main 0); ScrapPart 5개 부족(main 0/5)') }], body: { me: { ...stRef.state.body.me, bag: { ...stRef.state.body.me.bag, ScrapPart: 2 } } } }));
  ok(some.lack.join() === 'ScrapPart' && /5개 부족\(모드가 정비 판단 때 센 본 가방\+파우치\+시설 10칸 안 상자 0\/필요 5\) · 이번 보고의 본 가방에 2개 · /.test(some.hostKnow[0] || ''), 'M1 fewer than the need in the bag now: the line, with both counts each named by what it counts', some.hostKnow[0]);
  for (const [what, p] of [
    ['r3 action_replan', none],
    ['r4 host_said "고철이 없으면 …"', {
      wake: { trigger: 'host_said' },
      work: { goal_now: { text: '없음', by: 'none' }, host_orders: [{ id: 6, text: '@Gemini 고철이 없으면 안 쓰는 장비 하나 분해해서 고쳐 줘', active: true, ago_s: 0, state: '받음' }] },
      timeline: [
        { kind: 'maintenance_result', ago_s: 1, text: LACKING },
        { kind: 'step_end', ago_s: 167, step: REPAIR_STEP, source: 'host', outcome: 'blocked' },
        { kind: 'chat', id: 1, who: 'Luminous', host: true, ago_s: 0, text: '@Gemini 고철이 없으면 안 쓰는 장비 하나 분해해서 고쳐 줘' },
      ],
    }],
  ]) {
    const N = run(stuck(p)), cand = N.hostKnow.find((l) => l.startsWith('가방의 장비')) || '';
    ok(N.lack.join() === 'ScrapPart' && /^모드가 모자란다고 본 재료 폐품 조각/.test(N.hostKnow[0] || '') && cand && !/slot 14 /.test(cand) && N.goals.has('maintain'),
      `N1 ${what}: no goal runs, the latest goal is the same repair, bag 0 — the lacking line, the candidates without slot 14, the maintain section`, N.hostKnow.join('\n').slice(0, 300));
  }
  {
    const S8 = JSON.parse(fs.readFileSync(path.join(HERE, 'fixtures', 'maintenance-stale-report.json'), 'utf8'));
    const at8 = { work: { goal_now: S8.goal_now }, world: { places: ['station:SalvageAndRepairStation@-75,33 본 제작대, 1칸'] } };
    const old8 = run(stuck({ ...at8, timeline: [{ kind: 'maintenance_result', ago_s: 1, text: S8.before }] })), new8 = run(stuck({ ...at8, timeline: [{ kind: 'maintenance_result', ago_s: 1, text: S8.after }] }));
    ok(old8.lack.length === 0 && /분해 요청은 처리됐으나/.test(S8.before), '결함 8 before: r77 carried the old salvage sentence under the repair goal — no lacking line (what the live run saw)');
    ok(new8.lack.join() === 'ScrapPart' && /^모드가 모자란다고 본 재료 폐품 조각\(ScrapPart\) \[o:\d+\]: 1개 부족\(모드가 정비 판단 때 센 본 가방\+파우치\+시설 10칸 안 상자 0\/필요 1\)/.test(new8.hostKnow[0] || ''),
      '결함 8 after: the first report of the repair goal says "ScrapPart 1개 부족(main 0/1)" — the lacking line', new8.hostKnow.join('\n').slice(0, 300));
  }
  ok(!/slot 14 /.test(R.hostKnow[1] || '') && !/slot 7 /.test(run(stuck({ work: { goal_now: { text: '장비 정비 upgrade 1회 · item=WoodMiningPick · slot=7 · where=station:UpgradeForge@1,1', by: 'me' } }, timeline: [{ kind: 'maintenance_result', ago_s: 1, text: LACKING.replace('CopperMiningPick(', 'WoodMiningPick(') }] })).hostKnow.find((l) => l.startsWith('가방의 장비')) || 'slot 7 '),
    'M1 the slot of the running repair / upgrade goal is never a candidate');
  // M2: the mod's own candidates (maintain_options, AIGearCompare.Line ②) — the bridge sends no list of its own
  const OPTS = ['CopperMiningPick[슬롯 14] 15%(60/400) — ①수리 ScrapPart 1(수리대 @-40,15, 게임 비용) · 가진 ScrapPart 가방 0·상자 몫 11·무덤 0 → 충분'];
  const withOpts = run(stuck({ body: { maintain_options: OPTS } }));
  ok(withOpts.lack.join() === 'ScrapPart' && !withOpts.hostKnow.some((l) => l.startsWith('가방의 장비')) && / · 분해해서 채우는 후보는 보고의 maintain_options ②\(모드가 거절할 칸은 뺀 목록\)/.test(withOpts.hostKnow[0] || ''),
    'M2 maintain_options carried: the lacking line points to it, and no candidate list of the bridge goes too (one list of what may be salvaged)', withOpts.hostKnow.join('\n').slice(0, 400));
  if (NEW) ok(withOpts.hostKnow.some((l) => l.startsWith('게임 규칙 r:salvage-scrap')), 'M2 the salvage rule line stays');
  for (const [what, v] of [['absent', undefined], ['empty', []]]) {
    const W2 = run(stuck({ body: { maintain_options: v } }));
    ok(W2.hostKnow.some((l) => l.startsWith('가방의 장비')) && !/maintain_options/.test(W2.hostKnow[0] || ''), `M2 maintain_options ${what}: the bridge's candidate line as before`);
  }
  // L1: long names — whole candidates are left out, the refusals and "되돌릴 수 없음" always end the line
  const longest = Object.entries(game.nodes).filter(([k, n]) => k.startsWith('o:') && n.stack === false && n.lv >= 0 && !(n.rarity >= 4) && n.type !== 'NonObtainable').map(([, n]) => n.name).sort((a, b) => b.length - a.length);
  for (const pick of [longest.slice(0, 4), ['GalaxiteMiningPick', 'ScarletMiningPick', 'OctarineMiningPick', 'SolariteMiningPick'], ['CopperMiningPick', 'WoodMiningPick', 'TinMiningPick', 'IronMiningPick']]) {
    const bs = pick.map((nm, i) => ({ slot: 20 + i, item: nm, state: '쓸 만함(내구도 1300/1500, 86%)', count: 1 }));
    const l = run(stuck({ body: { inventory_actions: { bag_slots: bs } } })).hostKnow.find((x) => x.startsWith('가방의 장비')) || '';
    const shown = (l.match(/slot \d+ /g) || []).length, said = +((l.match(/ (\d+)개 중 (\d+)개: /) || [])[2] || (l.match(/ (\d+)개: /) || [])[1]);
    ok(l.length <= HOST_LINE && l.endsWith(SALVAGE_TAIL) && shown >= 1 && shown === said && !/…/.test(l), `L1 ${pick[0]}…: ${l.length} chars, the tail whole, ${shown} whole candidates and the count says ${said}`, l);
  }
  const huge = salvageLine([{ slot: 1, item: 'X'.repeat(400), state: '부서짐' }]);
  ok(huge.length <= HOST_LINE && huge.endsWith(SALVAGE_TAIL), 'L1 even one candidate longer than the line: it is cut, the tail is not');
  // review mutation 1: the legendary exclusion — a broken legendary sword would sort first
  const leg = [{ slot: 10, item: 'LegendarySword', state: '부서짐(내구도 0/최대 900)', count: 1 }, { slot: 11, item: 'WoodSword', state: '부서짐(내구도 0/최대 88)', count: 1 }];
  const legStuck = stuck({ body: { inventory_actions: { bag_slots: leg } } });
  const legR = run(legStuck);
  ok(game.byName.has('LegendarySword') && game.nodes[key('LegendarySword')].rarity >= 4 && salvageable(game, legStuck, goalFactsOf(legStuck), gearFactsOf(legStuck)).map((s) => s.item).join() === 'WoodSword'
    && /: slot 11 WoodSword /.test(legR.hostKnow.find((l) => l.startsWith('가방의 장비')) || '') && !legR.hostKnow.join('\n').includes('LegendarySword'),
    'mutation: a legendary piece (LegendarySword, the game does not salvage it) is never a candidate; the plain broken sword is', legR.hostKnow.join('\n').slice(0, 300));
  // review mutation 2 (uncaught before): the open check on the lacking things — with a view this report did not widen
  // (ScrapPart closed: a character that has seen only wood) nothing is said of it; widened by the report, it is
  const stBase = stuck();
  const closed = retrieve(stBase, { game, view: kg.openView(game, bare), table, goalFacts: goalFactsOf(stBase), eventsFacts: eventsFrom(stBase), gearFacts: gearFactsOf(stBase) }), widened = run(stBase, bare);
  ok(!kg.openView(game, bare).open.has(SCRAP) && closed.lack.length === 0 && !closed.hostKnow.some((l) => l.includes('ScrapPart')) && widened.lack.join() === 'ScrapPart',
    'mutation: a lacking thing that is not open in the view gives no line (the same report with its own words opened: the line)', closed.hostKnow.join('\n').slice(0, 200));
}

// ---------------------------------------------------------------- 5. the memory index
console.log('5. memory index: seen facilities without a recipe list');
{
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-index-')), Wd = 'f'.repeat(32), dir = path.join(T, Wd, 'gemini');
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'events.jsonl'), '');
  const index = (seen) => { fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ ...known, seenId: [...known.seenId, ...seen.map(id)] })); return memoryIndex(context({ root: T, world: Wd, member: 'gemini', game })); };
  const line = (t) => t.split('\n').find((l) => l.includes('본 적 있는 제작대')) || '';
  const none = line(index([])), one = line(index(['SalvageAndRepairStation'])), six = line(index(['SalvageAndRepairStation', 'UpgradeForge', 'InventoryChest', 'CopperChest', 'IronChest', 'DecorativePot']));
  ok(!none.includes('레시피 목록이 없는 시설') && / 본 적 있는 제작대 2종\(/.test(none), 'none seen: the line is as it was', none);
  ok(/본 적 있는 제작대 2종\(.*?\)\) · 레시피 목록이 없는 시설 1종\(o:\d+ 분해 및 수리 작업대\(SalvageAndRepairStation\)\) · 보이는 레시피/.test(one), 'the seen repair station is named, apart from the stations', one);
  ok(/레시피 목록이 없는 시설 6종\(.* 외 2\)/.test(six) && six.includes('SalvageAndRepairStation') && six.includes('UpgradeForge') && six.length - none.length < 260, `six seen: four named (those one works at first), the rest counted — the line grows by ${six.length - none.length} characters`, six);
  // open only as a recipe result (never seen): not listed
  ok(!line(index([])).includes('SalvageAndRepairStation'), 'a facility that is only open as a recipe of a seen station is not "seen"');
  index(['UpgradeForge']);
  const q = runQueries(context({ root: T, world: Wd, member: 'gemini', game }), [{ q: 'game', op: 'station', target: 'UpgradeForge' }]).text;
  ok(q.includes('레시피 목록이 없는 시설') && q.includes('도구와 무기를 업그레이드'), 'and its station query answers what it is', q);
  try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* ignore */ }
}

// 6. a boss this character has not seen itself, though a fight of its own names it: no health, no death chest — even with
//    the chest seen; both of a boss it has seen
{
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'game-open-boss-')), Wd = 'd'.repeat(32), d = path.join(T, Wd, 'gpt');
  fs.mkdirSync(d, { recursive: true });
  const fight = (n, boss) => ({ id: n, sess: 's1', t: 1793770000 + n, play: n, world: Wd, char: 'gpt', kind: 'fight', run: null, src: 'game', ents: [`enemy:${boss}`], d: { secs: 5, enemies: { [boss]: 1 }, with: [], downs: 0, boss } });
  fs.writeFileSync(path.join(d, 'events.jsonl'), [fight(1, 'LarvaHiveBoss'), fight(2, 'SlimeBoss')].map((e) => JSON.stringify(e)).join('\n') + '\n');
  fs.writeFileSync(path.join(d, 'exp_state.json'), JSON.stringify({ play: 60 }));
  fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ seenId: ['SlimeBoss', 'GlurchChest', 'HivemotherChest'].map(id), foughtId: ['SlimeBoss'].map(id), heldId: [], tiles: [], dropSrc: [], dropItem: [] }));
  const ctx = context({ root: T, world: Wd, member: 'gpt', game }), about = (n) => runQueries(ctx, [{ q: 'about', target: key(n) }]).text;
  const unseen = about('LarvaHiveBoss'), fought = about('SlimeBoss');
  ok(unseen.includes('[e:1]') && !unseen.includes('체력 ' + game.nodes[key('LarvaHiveBoss')].hp) && !unseen.includes('(체력') && !unseen.includes('처치 상자'), 'a boss not seen itself: its fight, no health, no death chest', unseen);
  ok(fought.includes('(체력 ') && fought.includes('[처치 상자 · ') && fought.includes(key('GlurchChest')), 'a boss fought: its health and its death chest', fought);
  // Seen-only boss (never fought): health stays hidden while seen chest still shows.
  fs.writeFileSync(path.join(d, 'known.json'), JSON.stringify({ seenId: ['SlimeBoss', 'GlurchChest'].map(id), heldId: [], tiles: [], dropSrc: [], dropItem: [] }));
  const seenOnlyCtx = context({ root: T, world: Wd, member: 'gpt', game });
  const seenOnlyText = runQueries(seenOnlyCtx, [{ q: 'about', target: key('SlimeBoss') }]).text;
  ok(!seenOnlyText.includes('(체력 ') && seenOnlyText.includes('[처치 상자 · '), 'a boss seen only (not fought): no health shown', seenOnlyText);
  try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* ignore */ }
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK${NEW ? '' : ' — WARNING: the parts that need the repair rules and aliases were SKIPPED (rebuild the graph: Tools/knowledge/build.mjs)'}`);
process.exit(fails ? 1 : 0);
