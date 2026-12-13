// sidefacts-roundtrip.test.mjs — runs the real C# BridgeJson serializers via CoreTests.dll --sidefacts-dump
// and verifies that all five JS bridge readers (goal, gear, stock, vitals, world) round-trip both normal
// boundary payloads and null contracts cleanly.
// Run: node Tools/ai-bridge/test/sidefacts-roundtrip.test.mjs
import { execFileSync } from 'node:child_process';
import { buildCoreTests } from './core-build.mjs';
import { GOAL_FACTS_V, readGoalFacts } from '../goalfacts.mjs';
import { EVENTS_FACTS_V, readEventsFacts } from '../eventsfacts.mjs';
import { GEAR_FACTS_V, readGearFacts } from '../gearfacts.mjs';
import { STOCK_V, readStock, inKnow, stationsOf, baseChestKeys } from '../stock.mjs';
import { VITALS_FACTS_V, readVitalsFacts, openGraves, lastFightEnemy, lastFellTile, lastDownKiller } from '../vitalsfacts.mjs';
import { WORLD_FACTS_V, readWorldFacts, smeltOf } from '../worldfacts.mjs';
import { OBS_FACTS_V, readObsFacts } from '../obsfacts.mjs';
import { resolvePtr, situationText, situationState, codeQueries, fallbackQueries, SIT_POINTER } from '../front.mjs';
import { findGame } from '../memory.mjs';
import { retrieve, viewForCall, loadTable } from '../select-retrieve.mjs';
import { stockFrom } from './stock-fixture.mjs';
import * as kg from '../../knowledge/kg.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => {
  checks++;
  if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); }
  else console.log(`  [OK] ${what}`);
};

const dll = buildCoreTests();
const rawOut = execFileSync('dotnet', [dll, '--sidefacts-dump'], { encoding: 'utf8' }).trim();
let dump = null;
try { dump = JSON.parse(rawOut); }
catch (e) { ok(false, 'SF0 C# --sidefacts-dump emits valid JSON', e.message); }

if (dump) {
  const { ok_cases: okc, edge_cases: edge, null_cases: nul } = dump;
  ok(okc && edge && nul
    && okc.goal?.v === GOAL_FACTS_V
    && okc.events?.v === EVENTS_FACTS_V
    && okc.gear?.v === GEAR_FACTS_V
    && okc.stock?.v === STOCK_V
    && okc.vitals?.v === VITALS_FACTS_V
    && okc.world?.v === WORLD_FACTS_V,
    'SF1 all 6 C# BridgeJson producers emit matching schema versions (goal v5, events v1, gear v2, stock v2, vitals v1, world v3)');

  // ---- 1. goal_facts (AIReportGoal.BridgeJson v5 <-> readGoalFacts)
  const g = readGoalFacts(okc.goal);
  ok(g.known && g.warning === ''
    && g.now?.do === 'maintain' && g.now.item === 'CopperMiningPick' && g.now.count === 1
    && g.now.mode === 'repair' && g.now.slot === 3 && !('count_is' in okc.goal.now)
    && g.last?.do === 'smelt' && g.last.item === 'CopperBar' && g.last.mode === 'put' && g.last.slot === -1
    && !('outcome' in okc.goal.last) && !('by' in okc.goal.last)
    && g.last.answer_report === 12 && g.last.ptr_pre.startsWith('내려놓음(hold)')
    && g.last.move_blocked === false && Array.isArray(g.last.items) && g.last.items.length === 0
    && g.stopped?.at_do === 'gather' && g.stopped.at_item === 'Wood' && g.stopped.answer_report === 12 && g.stopped.ptr_pre === 'hold, '
    && g.stopped.move_blocked === false && Array.isArray(g.stopped.items) && g.stopped.items.length === 0
    && g.plan_now === null
    && g.recent_first?.do === 'gather' && g.recent_first.item === 'Wood'
    && g.last_decision?.report === 12 && g.last_decision.head === 'hold gather Wood 10, 호스트 지시 defer' && g.last_decision.why === '원문 why'
    && !('decision' in okc.goal.last_decision) && !('order' in okc.goal.last_decision) && !('steps' in okc.goal.last_decision)
    && g.plan.length === 3
    && g.plan[0].at === 'next' && g.plan[0].slot === -1 && !('where' in okc.goal.plan[0])
    && g.plan[1].at === 'held' && g.plan[1].do === 'maintain' && g.plan[1].mode === 'repair' && g.plan[1].slot === 5
    && g.plan[2].at === 'left' && g.plan[2].do === 'craft' && g.plan[2].item === 'CopperHelm' && g.plan[2].slot === -1
    && g.plan.every((s) => s.at !== 'now')
    && g.latest_order_id === 12 && g.orders.size === 2
    && g.orders.get(11)?.state === '받음' && g.orders.get(11)?.is_cmd === true && g.orders.get(11)?.ago_s === 3 && g.orders.get(11)?.unix === 1733500039 && g.orders.get(11)?.goal?.do === 'maintain'
    && g.orders.get(12)?.state === '진행중' && g.orders.get(12)?.is_cmd === false && g.orders.get(12)?.goal === null,
    'SF2 AIReportGoal.BridgeJson v5 round-trips now/last/stopped(move_blocked,items)/plan_now/recent_first/last_decision/plan/orders',
    JSON.stringify({ raw: okc.goal, parsed: g }));

  const gIdle = readGoalFacts(edge.goal_idle);
  ok(gIdle.known && gIdle.warning === '' && gIdle.now === null && gIdle.last === null && gIdle.stopped === null && gIdle.plan_now === null && gIdle.recent_first === null && gIdle.last_decision === null && gIdle.plan.length === 0 && gIdle.latest_order_id === 0 && gIdle.orders.size === 0,
    'SF2b AIReportGoal.BridgeJson idle case (now:null, last:null, stopped:null, plan_now:null) round-trips cleanly');

  if (edge.goal_v5_stops) {
    const { game: gGame } = findGame();
    const sFull = readGoalFacts(edge.goal_v5_stops.chest_full);
    const sApproach = readGoalFacts(edge.goal_v5_stops.chest_approach);
    const sCook = readGoalFacts(edge.goal_v5_stops.cook_stall);
    const sCraft = readGoalFacts(edge.goal_v5_stops.craft_short);
    const cqFull = JSON.stringify(codeQueries({ trigger: 'goal_stalled' }, { game: gGame, goalFacts: edge.goal_v5_stops.chest_full }));
    const fqFull = JSON.stringify(fallbackQueries({ trigger: 'goal_stalled' }, { game: gGame, goalFacts: edge.goal_v5_stops.chest_full }));
    const cqApproach = JSON.stringify(codeQueries({ trigger: 'goal_stalled' }, { game: gGame, goalFacts: edge.goal_v5_stops.chest_approach }));
    const cqCook = JSON.stringify(codeQueries({ trigger: 'goal_stalled' }, { game: gGame, goalFacts: edge.goal_v5_stops.cook_stall }));
    const cqCraft = JSON.stringify(codeQueries({ trigger: 'goal_stalled' }, { game: gGame, goalFacts: edge.goal_v5_stops.craft_short }));
    ok(sFull.known && !sFull.last.move_blocked && !sFull.stopped.move_blocked
      && cqFull === '[{"q":"goal","key":"g:store:Wood"}]'
      && fqFull === '[{"q":"goal","key":"g:store:Wood"},{"q":"near","place":"here","radius":24,"show":["chest","station"]}]'
      && sApproach.known && sApproach.last.move_blocked && sApproach.stopped.move_blocked
      && cqApproach === '[{"q":"goal","key":"g:store:Wood"},{"q":"near","place":"here","radius":16,"show":["blocked","dead_end","avoid","down"]}]'
      && sCook.known && !sCook.last.move_blocked && JSON.stringify(sCook.last.items) === '["CookingPot"]'
      && cqCook === '[{"q":"goal","key":"g:cook:Mushroom"},{"q":"about","target":"CookingPot"}]'
      && sCraft.known && !sCraft.last.move_blocked && cqCraft.includes('{"q":"about","target":"CopperBar"}') && cqCraft.includes('{"q":"about","target":"Wood"}'),
      'SF2c C# -> goal_facts v5 -> front.mjs round-trip: P3R chest full, chest approach move_blocked, P5R CookingPot, craft shortage',
      JSON.stringify({ cqFull, fqFull, cqApproach, cqCook, cqCraft }));
  }

  // ---- 1b. events_facts (AIReportEvents.BridgeJson v1 <-> readEventsFacts) + F1-12 full C#->JS round-trip (SF6b)
  const ev = readEventsFacts(okc.events);
  const evEmpty = readEventsFacts(edge.events_empty);
  ok(ev.known && ev.warning === ''
    && ev.events.length === 2
    && ev.events[0].answer_report === 12 && ev.events[0].ptr_pre === '호스트 지시 #5을 미룸(hold, ' && ev.events[0].ptr_post === ')'
    && ev.events[1].answer_report === 0 && ev.events[1].ptr_pre === '' && ev.events[1].ptr_post === ''
    && ev.chat.length === 4
    && ev.chat[0].from === 'Luminous' && ev.chat[0].from_real === true && ev.chat[0].host === true && ev.chat[0].is_me === false && ev.chat[0].to_me === true
    && ev.chat[1].from === '호스트' && ev.chat[1].from_real === false && ev.chat[1].host === true
    && ev.chat[2].from === 'Claude' && ev.chat[2].is_me === true && ev.chat[2].to_me === false
    && ev.chat[3].from === 'ChatGPT' && ev.chat[3].host === false && ev.chat[3].is_me === false
    && evEmpty.known && evEmpty.events.length === 0 && evEmpty.chat.length === 0,
    'SF6a AIReportEvents.BridgeJson v1 round-trips pointer events, non-pointer events, chat from_real/is_me/to_me, and empty edge case',
    JSON.stringify(ev));

  const f112 = edge.f112_scene;
  const r11Tx = situationText(f112.r11.report, 'Claude', { goalFacts: f112.r11.goal_facts, eventsFacts: f112.r11.events_facts });
  const r11St = situationState(f112.r11.report, { goalFacts: f112.r11.goal_facts, eventsFacts: f112.r11.events_facts });
  const r12aTx = situationText(f112.r12a.report, 'Claude', { goalFacts: f112.r12a.goal_facts, eventsFacts: f112.r12a.events_facts });
  const r12aSt = situationState(f112.r12a.report, { goalFacts: f112.r12a.goal_facts, eventsFacts: f112.r12a.events_facts });
  const r12bTx = situationText(f112.r12b.report, 'Claude', { goalFacts: f112.r12b.goal_facts, eventsFacts: f112.r12b.events_facts });
  const r12bSt = situationState(f112.r12b.report, { goalFacts: f112.r12b.goal_facts, eventsFacts: f112.r12b.events_facts });

  const EV1_PTR = '호스트 지시 #5을 미룸(hold, 까닭은 last_decision(보고 #10 답))';
  const EV2_PTR = "호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold, 까닭은 last_decision(보고 #10 답)). 하던 'gather Wood 10'은(는) 그대로 계속함";
  const EV1_W10 = '호스트 지시 #5을 미룸(hold, W10)';
  const EV2_W10 = "호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold, W10). 하던 'gather Wood 10'은(는) 그대로 계속함";
  const EV1_SIT = `호스트 지시 #5을 미룸(hold, ${SIT_POINTER})`;
  const EV2_SIT = `호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold, ${SIT_POINTER}). 하던 'gather Wood 10'은(는) 그대로 계속함`;
  const r11Ev = Array.isArray(f112.r11.report.events) ? f112.r11.report.events : [];
  const r11ValidShape = (r11Ev.length === 1 && r11Ev[0] === EV1_PTR)
    || (r11Ev.length === 2 && r11Ev[0] === EV1_PTR && r11Ev[1] === EV2_PTR);
  const r11ResolvedW10 = r11Ev.length === 2 ? [EV1_W10, EV2_W10] : [EV1_W10];
  const r11ResolvedSit = r11Ev.length === 2 ? [EV1_SIT, EV2_SIT] : [EV1_SIT];

  const expR11Tx = [
    'Core Keeper 게임 속 AI 캐릭터 Claude가 다음 할 일을 정하려 한다.',
    '계기: 정해진 때가 되어 하던 일을 다시 본다(periodic).',
    '지금 목표: 없음 / 방금 끝난 목표: gather Wood 10 — 내려놓음(hold) · 방금 — W10',
    '계획: gather Wood 10 — hold, W10 / 남은 단계: home',
    '호스트의 가장 최근 지시: @Claude 구리 캐 줘 (상태 미룸, 3초 전)',
    `최근 일: ${r11ResolvedW10.join(' / ')}`,
  ].join('\n');
  const expR11St = [
    '계기: 정해진 때가 되어 하던 일을 다시 본다(periodic)',
    '지금 목표: 없음',
    `계획: gather Wood 10 — hold, ${SIT_POINTER} / 남은 단계: home`,
    '방금 끝난 목표: gather Wood 10',
    `끝난 까닭: 내려놓음(hold) · 방금 — ${SIT_POINTER}`,
    '지난 판단: hold, 호스트 지시 defer — W10',
    '최근 일(오래된 것부터):',
    ...r11ResolvedSit.map((l) => `- ${l}`),
    '호스트의 가장 최근 지시: #5 @Claude 구리 캐 줘 (상태 미룸, 3초 전)',
    '몸: 모름',
  ].join('\n');
  const expR12aTx = [
    'Core Keeper 게임 속 AI 캐릭터 Claude가 다음 할 일을 정하려 한다.',
    '계기: 정해진 때가 되어 하던 일을 다시 본다(periodic).',
    '지금 목표: 없음 / 방금 끝난 목표: gather Wood 10 — 내려놓음(hold) · 방금 — 네 지난 답(보고 #10)의 까닭: W10',
    '계획: gather Wood 10 — hold: W10 / 남은 단계: home',
    '호스트의 가장 최근 지시: @Claude 구리 캐 줘 (상태 미룸, 3초 전)',
  ].join('\n');
  const expR12aSt = [
    '계기: 정해진 때가 되어 하던 일을 다시 본다(periodic)',
    '지금 목표: 없음',
    '계획: gather Wood 10 — hold: W10 / 남은 단계: home',
    '방금 끝난 목표: gather Wood 10',
    '끝난 까닭: 내려놓음(hold) · 방금 — 네 지난 답(보고 #10)의 까닭: W10',
    '지난 판단: keep — W11',
    '호스트의 가장 최근 지시: #5 @Claude 구리 캐 줘 (상태 미룸, 3초 전)',
    '몸: 모름',
  ].join('\n');
  const expR12bTx = [
    'Core Keeper 게임 속 AI 캐릭터 Claude가 다음 할 일을 정하려 한다.',
    '계기: 정해진 때가 되어 하던 일을 다시 본다(periodic).',
    '지금 목표: 없음 / 방금 끝난 목표: gather Wood 10 — 내려놓음(hold) · 방금 — 네 지난 답(보고 #10)의 까닭: W10',
    '계획: gather Wood 10 — hold: W10 / 남은 단계: home',
    '호스트의 가장 최근 지시: @Claude 구리 캐 줘 (상태 미룸, 3초 전)',
    "최근 일: 호스트 지시 #5을 미룸(hold: W10) / 호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold: W10). 하던 'gather Wood 10'은(는) 그대로 계속함",
  ].join('\n');
  const expR12bSt = [
    '계기: 정해진 때가 되어 하던 일을 다시 본다(periodic)',
    '지금 목표: 없음',
    '계획: gather Wood 10 — hold: W10 / 남은 단계: home',
    '방금 끝난 목표: gather Wood 10',
    '끝난 까닭: 내려놓음(hold) · 방금 — 네 지난 답(보고 #10)의 까닭: W10',
    '지난 판단: keep — W11',
    '최근 일(오래된 것부터):',
    '- 호스트 지시 #5을 미룸(hold: W10)',
    "- 호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold: W10). 하던 'gather Wood 10'은(는) 그대로 계속함",
    '호스트의 가장 최근 지시: #5 @Claude 구리 캐 줘 (상태 미룸, 3초 전)',
    '몸: 모름',
  ].join('\n');

  ok(r11ValidShape
    && f112.r11.events_facts.events.length === r11Ev.length
    && f112.r12a.report.events.length === 0 && f112.r12a.events_facts.events.length === 0
    && f112.r12b.report.events.length === 2 && f112.r12b.events_facts.events.length === 2
    && r11Tx === expR11Tx && r11St === expR11St
    && r12aTx === expR12aTx && r12aSt === expR12aSt
    && r12bTx === expR12bTx && r12bSt === expR12bSt,
    'SF6b real C# report + goal_facts v4 + events_facts v1 round-trips #11 pointer, #12 accepted, and #12 lost-redelivered with exact full-text equality',
    JSON.stringify({ r11Tx, expR11Tx, r11St, expR11St, r12aTx, expR12aTx, r12aSt, expR12aSt, r12bTx, expR12bTx, r12bSt, expR12bSt }));

  // ---- 2. gear_facts (AIReportGear.BridgeJson <-> readGearFacts)
  const gr = readGearFacts(okc.gear);
  ok(gr.known && gr.warning === ''
    && gr.hand.item === 'CopperMiningPick' && gr.hand.slot === 0 && gr.hand.wear === 'worn' && gr.hand.worn && !gr.hand.broken
    && gr.worn.length === 1 && gr.worn[0] === 'CopperMiningPick'
    && gr.usablePicks === 1
    && gr.brokenSlots.size === 2 && gr.brokenSlots.has(2) && gr.brokenSlots.has(5)
    && gr.hasDamagedGear === true
    && gr.alert.has && gr.alert.trigger === 'gear_broken' && gr.alert.items[0] === 'WoodMiningPick'
    && gr.repairStation.known && gr.repairStation.x === 6 && gr.repairStation.y === -4 && !gr.repairStation.inBag && gr.repairStation.inBase
    && gr.maintainOptions.shown && gr.maintainOptions.count === 2
    && gr.maintenance.hasPending && gr.maintenance.pendingKind === 'repair' && gr.maintenance.hasSalvage && !gr.maintenance.hasRepair
    && gr.shortages?.mode === 'repair' && gr.shortages.item === 'WoodMiningPick' && gr.shortages.slot === 2
    && gr.shortages.list.length === 1 && gr.shortages.list[0].item === 'ScrapParts' && gr.shortages.list[0].lack === 3
    && gr.firstRepair.shown && gr.firstRepair.field === 'first_repair_station',
    'SF3 AIReportGear.BridgeJson round-trips worn hand, usable picks, broken bag slots, repair station, shortages, and first_repair',
    JSON.stringify(gr));

  const grBroken = readGearFacts(edge.gear_broken);
  const grReadFailed = readGearFacts(edge.gear_read_failed);
  ok(grBroken.known && grBroken.warning === ''
    && grBroken.hand.wear === 'broken' && grBroken.hand.broken && !grBroken.hand.worn
    && grBroken.hasDamagedGear === false
    && !grBroken.repairStation.known && grBroken.repairStation.inBag && grBroken.shortages === null
    && grReadFailed.known && grReadFailed.warning === '' && grReadFailed.hasDamagedGear === null,
    'SF3b AIReportGear.BridgeJson broken hand, unknown repair station, and Inventory=null (has_damaged_gear:null) round-trip cleanly');

  // ---- 3. stock (AIReportStock.BridgeJson <-> readStock)
  const st = readStock(okc.stock);
  const rawScopes = okc.stock.scopes || {};
  const knowOre = inKnow(st, 'CopperOre');
  const baseKeys = baseChestKeys(okc.stock);
  ok(st.has && st.warning === ''
    && st.know.items.CopperOre === 18 && st.know.items.Wood === 40
    && st.know.unseen.length === 1 && st.know.unseen[0].at[0] === 8 && st.know.unseen[0].at[1] === -6
    && knowOre.total === 18 && knowOre.noway.length === 1 && knowOre.noway[0].n === 5
    && rawScopes['base:base'] && !('read_ago_s' in rawScopes['base:base']) && rawScopes['base:base'].stale === false
    && rawScopes['near:station:Furnace@3,0']?.label === '시설 10칸 안 상자'
    && st.outsideLines.length === 1 && st.outsideLines[0].line === 2 && st.outsideLines[0].items.TinOre === 7
    && stationsOf(st, 'Furnace')[0] === 'station:Furnace@3,0'
    && stationsOf(st, 'CookingPot')[0] === '화면에 보임'
    && baseKeys?.size === 1 && baseKeys.has('2,1') && !baseKeys.has('-20,15'),
    'SF4 AIReportStock.BridgeJson round-trips know/base/near scopes, base stale without read_ago_s, unseen/noway, outside_lines, stations, and chests',
    JSON.stringify(st));
  // an older body.stock v2 that still carries read_ago_s on a base scope reads the same
  const oldStock = structuredClone(okc.stock);
  oldStock.scopes['base:base'] = { label: oldStock.scopes['base:base'].label, summed: oldStock.scopes['base:base'].summed, read_ago_s: 0, ...oldStock.scopes['base:base'] };
  ok(JSON.stringify(readStock(oldStock)) === JSON.stringify(st) && JSON.stringify(baseChestKeys(oldStock) ? [...baseChestKeys(oldStock)] : null) === JSON.stringify(baseKeys ? [...baseKeys] : null),
    'SF4b an older body.stock with read_ago_s on base:base gives the same reading', JSON.stringify(oldStock.scopes['base:base']));

  // ---- 4. vitals_facts (AIReportVitals.BridgeJson <-> readVitalsFacts)
  const vt = readVitalsFacts(okc.vitals);
  const graves = openGraves(vt);
  ok(vt.known && vt.warning === ''
    && vt.hp.now === 45 && vt.hp.max === 120
    && vt.tile?.[0] === -5 && vt.tile?.[1] === 12
    && vt.canRecoverGrave === true
    && vt.fights.length === 1 && vt.lastFightDowns === 1 && lastFightEnemy(vt) === 'Slime'
    && vt.downs.length === 1 && lastDownKiller(vt) === 'Slime'
    && vt.losses.length === 1 && lastFellTile(vt) === 'tile:-4,11'
    && graves.length === 1 && graves[0].at === 'tile:-4,11' && graves[0].itemsCount === 7
    && vt.openRequests.length === 1 && vt.openRequests[0].grave === 'tile:-4,11' && vt.openRequests[0].heard === true,
    'SF5 AIReportVitals.BridgeJson round-trips hp/tile, can_recover_grave, fights, downs, open graves, and open_requests',
    JSON.stringify(vt));
  // the members no reader takes are not sent; an older body that still has them reads the same
  const unread = { hp: ['has_regen_cd', 'regen_delay_s', 'regen_pct_5s', 'steady_regen', 'still_s', 'heal_foods'], top: ['fights_more', 'downs_more'],
    loss: ['ground_left', 'ground_near'], grave: ['recover_downs'], ask: ['asked_unix'] };
  const sentUnread = [
    ...unread.hp.filter((k) => k in (okc.vitals.hp || {})).map((k) => `hp.${k}`),
    ...unread.top.filter((k) => k in okc.vitals),
    ...(okc.vitals.losses || []).flatMap((l, i) => [...unread.loss.filter((k) => k in l), ...unread.grave.filter((k) => k in (l.grave || {})).map((k) => `grave.${k}`)].map((k) => `losses[${i}].${k}`)),
    ...(okc.vitals.open_requests || []).flatMap((r, i) => unread.ask.filter((k) => k in r).map((k) => `open_requests[${i}].${k}`)),
  ];
  ok(sentUnread.length === 0 && okc.vitals.losses?.length === 1 && okc.vitals.open_requests?.length === 1,
    'SF5b AIReportVitals.BridgeJson sends none of the 12 unread vitals members', sentUnread.join(', '));
  const oldVitals = structuredClone(okc.vitals);
  Object.assign(oldVitals.hp, { has_regen_cd: true, regen_delay_s: 3.5, regen_pct_5s: 2, steady_regen: 0.4, still_s: 125, heal_foods: [{ id: 'Carrot', n: 2, info: '체력 +10' }] });
  Object.assign(oldVitals, { fights_more: 4, downs_more: 2 });
  for (const l of oldVitals.losses) { l.grave.recover_downs = 3; l.ground_left = true; l.ground_near = 'tile:-4,11'; }
  for (const r of oldVitals.open_requests) r.asked_unix = 1700000185;
  const vtOld = readVitalsFacts(oldVitals);
  ok(JSON.stringify(openGraves(vtOld)) === JSON.stringify(graves) && lastFightEnemy(vtOld) === lastFightEnemy(vt) && lastFellTile(vtOld) === lastFellTile(vt)
    && lastDownKiller(vtOld) === lastDownKiller(vt) && vtOld.known === vt.known && vtOld.warning === vt.warning
    && JSON.stringify({ ...vtOld, losses: null, openRequests: null }) === JSON.stringify({ ...vt, losses: null, openRequests: null }),
    'SF5c an older body.vitals_facts with the 12 unread members reads the same (hp, tile, graves, fights, downs)', JSON.stringify(vtOld));

  // ---- 5. world_facts (AIReportWorld.BridgeJson <-> readWorldFacts)
  const wf = readWorldFacts(okc.world);
  const cb = smeltOf(wf, 'CopperBar');
  ok(wf.known && wf.warning === ''
    && wf.smelt.hasAlert && wf.smelt.hasOverlap && !wf.smelt.hasDeferred
    && wf.smelt.stations.length === 2
    && wf.smelt.stations.some((s) => s.key === 'station:Furnace@3,0' && s.pending === 5 && s.outNow === 1 && s.leftS === 19)
    && wf.smelt.stations.some((s) => s.key === 'station:Furnace@70,0' && s.pending === 1 && s.leftS === 0 && !s.doneEst)
    && !wf.smelt.stations.some((s) => s.key === 'station:Furnace@99,0')
    && cb.pending === 6 && cb.out === 1 && cb.secs === 19
    && wf.cook.hasOutput === true
    && wf.food.hunger === 68
    && wf.farm.hasWork === true
    && wf.experience.recent.length === 2
    && wf.experience.recent[0].i === 1 && wf.experience.recent[0].kind === 'maintain' && wf.experience.recent[0].item === 'CopperMiningPick' && !wf.experience.recent[0].done
    && wf.experience.recent[1].i === 2 && wf.experience.recent[1].kind === 'smelt' && wf.experience.recent[1].item === 'CopperBar' && wf.experience.recent[1].agoS === 0 && wf.experience.recent[1].done,
    'SF6 AIReportWorld.BridgeJson round-trips smelt stations (including 7th observed, excluding FromLoadOnly), cook, food, farm.has_work, and experience.recent',
    JSON.stringify(wf));

  // ---- 6. Null contracts across all 6 producers
  const gNull = readGoalFacts(nul.goal);
  const evNull = readEventsFacts(nul.events);
  const grNull = readGearFacts(nul.gear);
  const vtNull = readVitalsFacts(nul.vitals);
  const wfNull = readWorldFacts(nul.world);
  ok(nul.goal?.v === 0 && !gNull.known && gNull.warning.length > 0
    && nul.events?.v === 0 && !evNull.known && evNull.warning.length > 0
    && nul.gear?.v === 0 && !grNull.known && grNull.warning.length > 0
    && nul.vitals?.v === 0 && !vtNull.known && vtNull.warning.length > 0
    && nul.world?.v === 0 && !wfNull.known && wfNull.warning.length > 0,
    'SF7 null inputs for goal/events/gear/vitals/world emit {"v":0} and parse as known:false with non-empty warnings');

  const stNull = readStock(nul.stock);
  ok(nul.stock?.v === STOCK_V
    && Object.keys(nul.stock.scopes || {}).length === 0
    && Array.isArray(nul.stock.outside_lines) && nul.stock.outside_lines.length === 0
    && Array.isArray(nul.stock.stations) && nul.stock.stations.length === 0
    && Array.isArray(nul.stock.chests) && nul.stock.chests.length === 0
    && !stNull.has && stNull.warning.includes('has no know scope'),
    'SF8 null input for AIReportStock.BridgeJson emits the empty v2 contract and readStock marks has:false with warning');

  // ---- 7. C# -> JS cross-side held maintenance shortage carry & slot/mode isolation
  const { game } = findGame();
  if (!game) {
    ok(false, 'SF9 C#->JS held maintenance shortage round-trip requires KG_DATA');
  } else {
    const table = loadTable();
    const id = (n) => +game.byName.get(n).slice(2);
    const known = { seenId: ['WoodenWorkBench', 'Furnace', 'CopperOre', 'Wood', 'CopperBar'].map(id), heldId: ['WoodMiningPick'].map(id), tiles: [], dropSrc: [], dropItem: [] };
    const report = {
      trigger: 'periodic',
      goal_now: { text: 'Wood 5개 모으기', by: 'me', count: 5 },
      step: null,
      plan: null,
      host_order: null,
      host_orders_open: [],
      experience: { running: null },
      me: { hp: '100/100', hunger: 80, hand: 'CopperMiningPick', tile: '-40,14', bag: { Wood: 2, CopperMiningPick: 2, WoodMiningPick: 1 }, gear: '' },
      inventory_actions: {
        bag_slots: [
          { slot: 0, item: 'CopperMiningPick', variation: 0, state: '새것(내구도 400/400)', count: 1 },
          { slot: 5, item: 'WoodMiningPick', variation: 0, state: '부서짐(내구도 0/최대 200)', count: 1 },
          { slot: 14, item: 'CopperMiningPick', variation: 0, state: '닳음(내구도 60/400, 15%)', count: 1 },
        ],
      },
      places: ['base 기지 (-32,32), 20칸', 'station:SalvageAndRepairStation@-40,15 본 제작대, 1칸'],
      chests: ['InventoryChest (-32,30) 18칸: 1분 전에 열었을 때 빈 칸 2/18, 든 것 ScrapPart 11'],
    };
    const runWith = (gearJson) => retrieve(report, {
      game,
      view: viewForCall(game, kg.openView(game, known), report),
      table,
      stock: stockFrom(report),
      goalFacts: edge.held_maint_goal,
      gearFacts: gearJson,
    });
    const matchGear = readGearFacts(edge.held_maint_gear_match);
    const wrongSlotGear = readGearFacts(edge.held_maint_gear_wrong_slot);
    const wrongModeGear = readGearFacts(edge.held_maint_gear_wrong_mode);
    const rMatch = runWith(edge.held_maint_gear_match);
    const rWrongSlot = runWith(edge.held_maint_gear_wrong_slot);
    const rWrongMode = runWith(edge.held_maint_gear_wrong_mode);
    const candLine = rMatch.hostKnow.find((l) => l.startsWith('가방의 장비')) || '';
    ok(matchGear.known && matchGear.shortages?.slot === 14 && matchGear.shortages?.mode === 'repair'
      && rMatch.lack.join() === 'ScrapPart'
      && /^모드가 모자란다고 본 재료 폐품 조각\(ScrapPart\)/.test(rMatch.hostKnow[0] || '')
      && /slot 5 WoodMiningPick/.test(candLine) && !/slot 14 /.test(candLine),
      'SF9a C#->JS held repair slot 14 under running gather emits ScrapPart shortage line and excludes slot 14 from salvage candidates',
      JSON.stringify({ lack: rMatch.lack, hostKnow: rMatch.hostKnow }));
    ok(wrongSlotGear.known && wrongSlotGear.shortages === null && rWrongSlot.lack.length === 0
      && wrongModeGear.known && wrongModeGear.shortages === null && rWrongMode.lack.length === 0,
      'SF9b C#->JS held repair slot 14 drops stale shortage from different slot or upgrade mode',
      JSON.stringify({ wrongSlot: wrongSlotGear.shortages, wrongMode: wrongModeGear.shortages }));
  }

  // ---- 8. C# -> JS R20 4-path codeQueries/fallbackQueries round-trip (stopped/held/plan_now/recent_first + trim/case)
  {
    const r20 = edge.r20_paths;
    const eq = (a, b) => JSON.stringify(a) === JSON.stringify(b);
    const cqStopped = codeQueries({ trigger: 'action_replan' }, { goalFacts: r20.stopped_padded });
    const fqStopped = fallbackQueries({ trigger: 'action_replan' }, { goalFacts: r20.stopped_padded });
    const cqHeld = codeQueries({ trigger: 'action_replan' }, { goalFacts: r20.held_lower });
    const fqHeld = fallbackQueries({ trigger: 'action_replan' }, { goalFacts: r20.held_lower });
    const cqActive = codeQueries({ trigger: 'action_replan' }, { goalFacts: r20.active_padded });
    const fqActive = fallbackQueries({ trigger: 'action_replan' }, { goalFacts: r20.active_padded });
    const cqRecent = codeQueries({ trigger: 'action_replan' }, { goalFacts: r20.recent_only });
    const fqRecent = fallbackQueries({ trigger: 'action_replan' }, { goalFacts: r20.recent_only });
    ok(r20.stopped_padded?.stopped?.at_item === ' Wood '
      && eq(cqStopped, [{ q: 'goal', key: 'g:gather:Wood' }, { q: 'game', op: 'how', target: 'Wood' }])
      && eq(fqStopped, [{ q: 'goal', key: 'g:gather:Wood' }])
      && r20.held_lower?.stopped?.at_item === 'wood'
      && eq(cqHeld, [{ q: 'goal', key: 'g:gather' }])
      && eq(fqHeld, [{ q: 'goal', key: 'g:gather' }])
      && r20.active_padded?.plan_now?.item === ' Wood '
      && eq(cqActive, [{ q: 'goal', key: 'g:gather:Wood' }, { q: 'game', op: 'how', target: 'Wood' }])
      && eq(fqActive, [{ q: 'goal', key: 'g:gather:Wood' }])
      && r20.recent_only?.recent_first?.do === 'craft' && r20.recent_only?.recent_first?.item === 'CopperHelm'
      && eq(cqRecent, [{ q: 'goal', key: 'g:craft:CopperHelm' }, { q: 'game', op: 'how', target: 'CopperHelm' }])
      && eq(fqRecent, [{ q: 'goal', key: 'g:craft:CopperHelm' }]),
      'SF10 C#->JS R20 4-path round-trip (stopped/held/plan_now/recent_first) trims padded item and drops lowercase item in codeQueries/fallbackQueries',
      JSON.stringify({ cqStopped, fqStopped, cqHeld, fqHeld, cqActive, fqActive, cqRecent, fqRecent }));
  }

  // ---- 9. C# -> JS obs_facts v1 round-trip (AIReportObs.BridgeJson <-> readObsFacts)
  {
    const obsOk = readObsFacts(okc.obs);
    const obsEmpty = readObsFacts(edge.obs_empty);
    const obsNull = readObsFacts(nul.obs);
    ok(okc.obs?.v === OBS_FACTS_V && obsOk.known && obsOk.warning === ''
      && JSON.stringify(obsOk.suppressedCraftItems) === '["CopperBar","Wood"]'
      && edge.obs_empty?.v === OBS_FACTS_V && obsEmpty.known && obsEmpty.warning === '' && obsEmpty.suppressedCraftItems.length === 0
      && nul.obs?.v === 0 && !obsNull.known && obsNull.warning.length > 0 && obsNull.suppressedCraftItems.length === 0,
      'SF11 AIReportObs.BridgeJson v1 round-trips suppressed_craft_items (ok, empty, and null v0 contract)',
      JSON.stringify({ ok: okc.obs, empty: edge.obs_empty, nul: nul.obs, obsOk, obsEmpty, obsNull }));
  }
}

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
