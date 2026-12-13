// Offline tests of prompt selection (select.mjs and its parts; 2026-11-10 프롬프트선별-구현). No CLI, no game.
// Run: node test/select.test.mjs   (the game-graph checks need KG_DATA or Tools/knowledge/data; skipped with a note
// when there is none). The last part starts bridge.mjs on port 8398 with a fake CLI and temp logs.
import fs from 'node:fs';
import crypto from 'node:crypto';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { findGame } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { createPlan } from '../plan.mjs';
import { withTimeHelp } from '../memquery.mjs';
import { reportTurn } from '../recall-loop.mjs';
import { createSelector, FACTS_HEAD } from '../select.mjs';
import { cutReport, cutMark, BIG_CHARS } from '../select-report.mjs';
import { splitBrief, composeBrief, dropRules } from '../select-brief.mjs';
import { retrieve, viewForCall, loadTable, findMentions, linkOrderRecords } from '../select-retrieve.mjs';
import { vitalsFrom, worldFrom, goalFrom, eventsFrom, gearFacts, makePlanBody, makeSideBundle } from './report-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);

const briefTpl = fs.readFileSync(path.join(HERE, '..', 'brief.md'), 'utf8');
const briefMode = (t, withIndex) => t.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, withIndex ? '$1' : '').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, withIndex ? '' : '$1');
const briefRaw = briefMode(briefTpl, true);
const fullBrief = (name) => briefRaw.split('{{name}}').join(name);   // what bridge.mjs briefFor gives with memTime off (createPlan here)
// the bridge process with memTime on (its default since 2026-11-25): the when line ends with the t sentence (bridge.mjs briefMode)
const fullBriefTime = (name) => withTimeHelp(briefRaw, '- when ago_min:').split('{{name}}').join(name);
const table = loadTable();

// ---- a report like the mod's: every skeleton field, small fields, long lists
const places = [];
places.push('base 기지 (-32,32), 호스트가 정함, 60칸', 'core 코어 (0,0), 90칸', 'farm 공용 밭 6칸, 61칸');
for (let i = 0; i < 200; i++) places.push(`ore:CopperOre@${100 + i},${-i} 광석 벽, ${20 + i}칸, ${i}분 전에 봄`);
places.push('station:Furnace@-18,38 본 제작대, 180칸, 5분 전에 봄', 'station:CopperWorkbench@-44,16 본 제작대, 190칸, 5분 전에 봄');
const recent = [];
for (let i = 0; i < 60; i++) recent.push(`${i < 2 ? '방금' : `${i}분 전`} follow(LLM) → 다른 목표로 바뀜, ${i + 3}초, Slime에서`);
recent[30] = '9분 전 smelt:CopperBar×5(LLM) → 완료, 13초, Slime에서';
recent[50] = '67분 전 smelt:CopperBar×5(LLM) → 완료, 13초, Slime에서';
// structured expedition_observation.near items (over BIG_CHARS so cutReport slices near)
const expNear = Array.from({ length: 60 }, (_, i) => `ResourceKind${String(i).padStart(2, '0')} ${i + 1}곳(최소 ${i + 1}칸, 주변 관측 요약 테스트 항목)`);
expNear[42] = 'CopperOre 5곳(최소 43칸, 대표 42,42, 주변 관측 요약 테스트 항목)';
const expLimits = [{ order: 1, item: 'CopperOre', acquired: 2, max: 15 }];
const downs = Array.from({ length: 40 }, (_, i) => `2026-11-0${1 + (i % 9)} 09:${String(10 + i)}:00 (${i < 30 ? 300 + i * 20 : -6 + (i % 3)}.5,${i < 30 ? 40 : -2}.1) 적 근처(마지막으로 본 적: MushroomBrute 0.8 hp540, MushroomEnemy 5.2 hp105)`);
const baseReport = () => ({
  trigger: 'host_said',
  goal: { source: 'host', text: 'CopperMiningPick(CopperMiningPick) 1개 만들기', now: true },
  goal_now: { text: 'CopperMiningPick(CopperMiningPick) 1개 만들기', by: 'host', for_s: 0, mode: '', second: '', where: '', count: 1 },
  step: { acquired: 0, count: 1, left: 1, close: true }, extra: [], plan: null, plan_max: 0,
  expedition_observation: { at: '1,1', near: [...expNear], limits: expLimits.map((x) => ({ ...x })), limit_error: '원부탁 확인 필요' },
  host_order: { id: 18, text: '@Gemini 구리 곡괭이 1개 만들어 줘', ago_s: 5, state: '받음', note: '' },
  host_orders_open: [{ id: 3, text: '@Gemini 구리 광석을 용광로에 넣어 구리 주괴 5개를 제련해 줘.', ago_s: 617, state: '따름', note: '' }],
  chat: [{ from: 'Luminous', to: 'Gemini', to_me: true, ago_s: 5, text: '@Gemini 구리 곡괭이 1개 만들어 줘', host: true }],
  recent_fights: ['100초 전 끝, 16초: SlimeBlob.'], last_decision: { ago_s: 78, what: 'keep — 이어 감' }, why_ended: '', events: ['호스트가 말함'],
  me: { hp: '102/102', hunger: 63, hand: 'WoodSword', core_dist: 38, tile: '-37,11', bag: { WoodMiningPick: 3, Mushroom: 12 }, enemies_in_view: 0, gear: '곡괭이 3자루 중 쓸 수 있는 것 3자루: WoodMiningPick[슬롯 0] 새것(내구도 200/200)' },
  hp_note: '지금 102/102.', recent_downs: downs, lost_on_down: [], avoid: [], memory: '본 구역 10칸',
  can_do: { gather: ['CopperOre', 'Wood'], explore: true, craft: { 손: ['Torch: Wood 0/1'] }, craft_more: 0, place: [], stations_in_view: [], smelt: { 'station:Furnace@-18,38': ['CopperBar: CopperOre 1개당 1개'] }, recover_grave: false },
  smelt_stations: ['station:Furnace@-18,38: 입력 빈 칸, 출력 빈 칸(기지 공용), 가공 중 아님'], base: { where: '(-32,32), 호스트가 정함', distance: 22 },
  chests: ['InventoryChest (-37,10) 1칸, Gemini가 놓음: 1분 전에 열었을 때 빈 칸 18/18, 든 것 비어 있음', 'InventoryChest (-32,30) 20칸, Gemini가 놓음: 7분 전에 열었을 때 빈 칸 2/18, 든 것 WallDirtBlock 403, CopperOre 22, Wood 48'],
  bag_storable: 'Slime 1', inventory_actions: { bag_slots: [{ slot: 0, item: 'WoodMiningPick', count: 1 }], equipment: '착용: 없음', chest_ids: [], operations: ['equip'] },
  hunger_note: '지금 63', food: 'Mushroom 12', food_sources: '지금 화면: 없음', farm: { plots: 0, in_view: 0, empty: 0, growing: 0, dry: 0, ripe: 0, seeds: '없음' }, cook: { pots: '없음', ingredients: 'Mushroom 12' },
  places, places_more: {}, experience: { now: '곡괭이 WoodMiningPick', play_hours: 2.8, goal_runs: 106, running: 'craft:CopperMiningPick×1(호스트) 0초째', recent, by_goal: [{ key: 'follow', runs: 15, done: 8, blocked: 0, other: 7, block: '없음', note: 'x' }] },
  craft_needed: '', host: { in_world: true, distance: 38 }, visible_players: [], last_answer_rejected: null,
  maintenance_observation: '장비 정비: 자기 pending 없음.', a_new_field_the_mod_added: { anything: Array.from({ length: 400 }, (_, i) => `row ${i}`) },
});

// ---------------------------------------------------------------- 1. the report: skeleton and small fields, lists
console.log('report: what is carried');
{
  const r = baseReport(), before = JSON.stringify(r);
  const { report: out, cuts } = cutReport(r, {});
  ok(JSON.stringify(r) === before, 'the report that came in is not changed');
  const cutKeys = new Set(['places', 'experience', 'recent_downs', 'expedition_observation']);
  ok(Object.keys(r).every((k) => cutKeys.has(k) || same(out[k], r[k])) && same(Object.keys(out), Object.keys(r)), 'every skeleton field and every small field is carried as it is, in the same order');
  ok(same(out.a_new_field_the_mod_added, r.a_new_field_the_mod_added) && JSON.stringify(r.a_new_field_the_mod_added).length > BIG_CHARS, 'a field the table does not know is carried whole, however long');
  ok(same(out.chests, r.chests) && same(out.chat, r.chat) && same(out.experience.by_goal, r.experience.by_goal), 'a list under 2,500 chars is not cut');
  const p = cuts.find((c) => c.id === 'places');
  ok(p && p.n === 205 && out.places.length === p.m + 1 && new RegExp(`^\\(전체 205개 중 ${p.m}개만 실음: ore:CopperOre 200개 중 6개\\.`).test(out.places.at(-1)), `places is cut and says so (${p?.m} of ${p?.n})`, out.places.at(-1));
  ok(['base 기지', 'core 코어', 'farm 공용 밭'].every((s) => out.places.some((x) => x.startsWith(s))) && out.places.includes(places[3]) && out.places.includes(places[8]) && !out.places.includes(places[9]) && out.places.includes(places[203]) && out.places.includes(places[204]), 'places: base, core, farm and both far stations stay; the ore is cut to its nearest 6');
  const rc = cuts.find((c) => c.id === 'exp.recent');
  ok(rc && out.experience.recent.slice(0, 12).every((x, i) => x === recent[i]) && !out.experience.recent.includes(recent[40]) && out.experience.now === r.experience.now && out.experience.running === r.experience.running, 'experience.recent: the newest 12 stay, the rest of experience is as it is');
  const d = cuts.find((c) => c.id === 'recent_downs');
  ok(d && downs.slice(-6).every((x) => out.recent_downs.includes(x)) && !out.recent_downs.includes(downs[0]), 'recent_downs: the last 6 stay');
  const f = cuts.find((c) => c.id === 'exp_field');
  ok(f && f.n === 60 && f.m === 10
    && out.expedition_observation.near.length === 11
    && out.expedition_observation.near.slice(0, 10).every((x, i) => x === expNear[i])
    && out.expedition_observation.near.at(-1) === cutMark(f.n, f.m)
    && out.expedition_observation.at === '1,1'
    && same(out.expedition_observation.limits, expLimits)
    && out.expedition_observation.limit_error === '원부탁 확인 필요',
    'expedition_observation.near is cut as a standard list (first 10 + cutMark) while sibling keys at/limits/limit_error stay intact');
  const rExpSit = baseReport(); rExpSit.goal_now.text = 'CopperOre 5개 모으기';
  const oExpSit = cutReport(rExpSit, { forced: new Map([['exp_field', new Set([55])]]) });
  ok(oExpSit.report.expedition_observation.near.includes(expNear[42])
    && oExpSit.report.expedition_observation.near.includes(expNear[55])
    && oExpSit.report.expedition_observation.near.at(-1) === cutMark(60, 12)
    && rExpSit.expedition_observation.near.length === 60,
    'expedition_observation.near keeps situation matches and forced indexes without mutating the source object');
  const failures = Array.from({ length: 100 }, (_, i) => ({ skill: '농사', reason: `실패 ${i} ` + 'x'.repeat(40) }));
  const rfReport = baseReport(); rfReport.recent_failures = failures;
  ok(same(cutReport(rfReport, {}).report.recent_failures, failures) && JSON.stringify(failures).length > BIG_CHARS, 'recent failures pass through without truncation');
  for (const field of ['execution_observation', 'why_ended', 'recent_failures']) {
    const test = baseReport(); test.events = Array.from({ length: 100 }, (_, i) => `event ${i} ${'ordinary '.repeat(8)}`);
    test.events[20] = 'TinOre 실패 (-78,33)'; test[field] = field === 'recent_failures' ? [{ reason: 'TinOre (-78,33)' }] : 'TinOre (-78,33)';
    ok(cutReport(test, {}).report.events.includes(test.events[20]), `${field} preserves matching failure events`);
  }
  // a name of the situation keeps its lines
  const r2 = baseReport(); r2.goal_now.text = 'goto station:Furnace@-18,38'; r2.last_decision.what = 'set — ore:CopperOre@250,-150 로 감';
  const o2 = cutReport(r2, {}).report;
  ok(o2.places.includes(places[153]) && o2.places.some((x) => x.startsWith('station:Furnace@-18,38')), 'a line with a name or a tile from the goal or the last decision stays (far away too)');
  const o3 = cutReport(r, { forced: new Map([['exp.recent', new Set([50])]]) }).report;
  ok(o3.experience.recent.includes(recent[50]), 'a line the search asks for stays');
  // 안 쓰는 물건 정리 X2b (2026-11-19, design.md 4-2): tidy_ask · stash_hint are not lists this file cuts (a field it does not know is never
  // cut) — they reach the prompt as the mod wrote them, a big report too (select-report.mjs needs no change for them)
  const r4 = baseReport(); r4.tidy_ask = { how: '켬: 이 칸이 bag_storable 설명보다 앞섬.', bag: 'BombPepperSeed 14→[재료] -3,2 (씨앗) · '.repeat(20), soon: 'Torch 10→[설치물] -1,4 (횃불)' }; r4.stash_hint = '켬: 이 안내가 bag_storable보다 앞섬.';
  const o4 = cutReport(r4, {}).report;
  ok(JSON.stringify(o4.tidy_ask) === JSON.stringify(r4.tidy_ask) && o4.stash_hint === r4.stash_hint && JSON.stringify(r4.tidy_ask).length > BIG_CHARS / 4, 'tidy_ask and stash_hint go through the cut as written (X2b)');
  // 안 쓰는 물건 정리 X6 (2026-11-19, design.md 4-2): tidy_ask.gear (a list inside tidy_ask, 900 chars at most) goes through the cut as written too
  const r5 = baseReport(); r5.tidy_ask = { how: '장비 "gear":{"u1":"keep"|"share"|"unused"}', gear: ['MiningPick(캐기 값 큰 순): u1 CopperMiningPick 캐기 +40 내구 12% [내 가방 칸 7] · '.repeat(8), 'Ring(효과 순): u4 LuckRing {Luck+3} [내 가방 칸 11]'] };
  const o5 = cutReport(r5, {}).report;
  ok(JSON.stringify(o5.tidy_ask) === JSON.stringify(r5.tidy_ask), 'tidy_ask.gear goes through the cut as written (X6)');
}

// ---------------------------------------------------------------- 2. the brief
console.log('brief: fixed head, conditional sections');
const S = splitBrief(briefRaw);
{
  ok(S.ok && S.notes.length === 0, 'brief-sections.json matches brief.md (every start found, every line count as expected)', `${S.why || ''} ${S.notes.join(' / ')}`);
  const lines = briefRaw.replace(/^\uFEFF/, '').split(/\r?\n/).filter((l) => l.trim());
  const all = S.chunks.map((c) => c.text).join('\n');
  ok(lines.every((l) => all.includes(l)), 'every line of brief.md is in some chunk');
  const aRep = cutReport(baseReport(), {}).report;
  const a = composeBrief(S, { report: aRep, name: 'Gemini', vitalsFacts: vitalsFrom(aRep), worldFacts: worldFrom(aRep) });
  // the rule words of the report fields are in the fixed part (the system prompt) of every call, also when the
  // report has no cook / food field (fixed field lines and always chunks), and never in the varying part
  {
    const moved = ['게임 규칙: 배고픔은 0~100', '배고프면 먹기: 채집·제작·이동·농사·정비 규칙이 맡는 단계(gather·craft·explore·goto·follow·unequip·farm·maintain 등', '게임 규칙: 요리 솥 입력 칸 둘에',
      'state의 부서짐(내구도 0)은 그 물건의 효과가 없다는 뜻이다', '기지의 desc는 기지 이름·좌표와 떨어진 칸 수다', '도착은 보관·제작·부탁의 완료와 별개다',
      'limits가 걸린 품목은 상한을 넘겨 채집하지 않으며, 상한 초과를 막을 수 없으면 프로그램이 실행을 보류한다.',
      '정비는 일반 수리·단일 레벨 업그레이드·물건 하나 분해(salvage)만 지원하고', '목록 밖의 일: 건축', '- hp_note: 체력이 저절로 차는지', '저절로 차는 것 말고 체력을 채우는 길은 회복 효과가 있는 음식·물약을 먹는 것(가방의 것, 기지 상자에서 꺼낸 것, 요리; 지정한 음식·물약 한 회는 use)과 보이는 내 침대·빈 침대에서 자는 것(sleep)이다.', '누가 언제 먹나: ① gather·craft·smelt', '③ 답 decision hold(손에 들기 goal.do hold와 다름)로 목표 없이 서 있는 평시에는 스스로 먹지 않으며', 'goal_observation은 목표 조건을 프로그램이 관측한 글이고(관측한 것이 있을 때 실림)'];
    const bare = cutReport(baseReport(), {}).report; delete bare.cook; delete bare.hunger_note; delete bare.food; delete bare.inventory_actions;
    const calls = [composeBrief(S, { report: aRep, name: 'Gemini', vitalsFacts: vitalsFrom(aRep), worldFacts: worldFrom(aRep) }), composeBrief(S, { report: bare, name: 'Gemini', vitalsFacts: vitalsFrom(bare), worldFacts: worldFrom(bare) })];
    const miss = moved.filter((m) => !calls.every((c) => c.brief.includes(m) && !c.varying.includes(m)));
    ok(!miss.length && calls[0].brief === calls[1].brief && !calls[0].brief.includes('- cannot_yet:'), 'the rules are in the fixed brief of every call (the same bytes with or without those fields), none in the varying part', miss.join(' | '));
  }
  const rf = baseReport(); rf.recent_failures = [{ skill: '농사', count: 1, reason: '길 없음' }];
  const withFailures = composeBrief(S, { report: rf, name: 'Gemini', vitalsFacts: vitalsFrom(rf), worldFacts: worldFrom(rf) });
  ok(!a.varying.includes('- recent_failures:') && !a.brief.includes('- recent_failures:') && withFailures.varying.includes('- recent_failures:') && withFailures.fields.includes('b.f.recent_failures'), 'recent failure description is conditional and varying');
  const rb = baseReport(); rb.trigger = 'back_up'; rb.host_order = null; rb.host_orders_open = []; rb.chat = []; rb.lost_on_down = [{ down: 1, grave: { at: 'tile:1,1' } }]; rb.farm = { plots: 6, ripe: 2, seeds: 'RootSeed 1' };
  const b = composeBrief(S, { report: rb, name: 'Gemini', recall: false, vitalsFacts: vitalsFrom(rb), worldFacts: worldFrom(rb) });   // a turn without the index and without searches
  const bNoFarmWork = composeBrief(S, { report: rb, name: 'Gemini', recall: false, vitalsFacts: vitalsFrom(rb), worldFacts: worldFrom(rb, { farm: { has_work: false } }) });
  ok(a.split && b.split && a.headChars === a.brief.length && a.brief === b.brief && a.varying !== b.varying && a.varying.startsWith('## 이번 보고에 맞춰 붙인 부분\n') && !a.brief.includes('이번 보고에 맞춰 붙인 부분\n'), `plan-cache: the brief (the system prompt) is the same bytes in two different calls (${a.brief.length} chars); only the varying part for the turn differs`);
  // the fixed part is brief.md without the varying chunks, in brief.md's order and spacing (plan-cache)
  { const fx = S.chunks.filter((c) => c.kind === 'always' || c.fixed).map((c) => c.raw).join('\n').trimEnd();
    const order = S.chunks.filter((c) => c.fixed).map((c) => a.brief.indexOf(c.text.split('{{name}}').join('Gemini')));
    ok(a.brief.startsWith(fx.split('{{name}}').join('Gemini')) && order.every((x, i) => x >= 0 && (i === 0 || x > order[i - 1])) && a.brief.includes('- host: 호스트가 월드에 있는지') && /last_answer_rejected[^\n]*\n\n답은 JSON 하나만 쓴다\./.test(a.brief), 'the fixed part: every fixed chunk at its own place, brief.md\'s blank lines kept'); }
  ok(S.fixedIds.length === 29 && S.fixedIds.every((id) => !a.varying.includes(S.chunks.find((c) => c.id === id).text.split('{{name}}').join('Gemini').split('\n')[0])), `no fixed chunk is repeated in the varying part (${S.fixedIds.length} fixed)`);
  ok(a.brief.startsWith('너는 Gemini다.') && !a.brief.includes('{{name}}') && !a.brief.includes('[['), 'the head starts as brief.md does; no marks left');
  ok(a.brief.slice(0, a.headChars).includes('goal.do 전체 목록') && a.brief.slice(0, a.headChars).includes('- 농사(farm):') && a.brief.slice(0, a.headChars).includes('위 goal.do 설명에 상세 사용법이 없는 행동은, 그 행동의 조건이 이번 보고에 있을 때') && a.brief.includes('보고 차례 맨 앞의 "이번 보고에 맞춰 붙인 부분"'), 'the one-line list of every goal.do is in the fixed head, and the head says where the varying part is');
  const doLines = a.brief.slice(0, a.headChars).split('\n').filter((l) => /^- .+\([a-z_·]+\): /.test(l));
  ok(doLines.length === 17 && doLines.every((l) => l.split(' · ').length === 3 && l.includes(' · 얻는 것: ') && l.includes(' · 필요한 것: '))
    && doLines.some((l) => l.startsWith('- 잠자기(sleep):') && l.includes('보이는 내 침대나 빈 침대'))
    && doLines.some((l) => l.startsWith('- 사용(use):') && l.includes('item') && l.includes('선택 slot') && l.includes('입력만 확인되면 결과 모름')),
    'every line of the list has the same three parts (하는 일 · 얻는 것 · 필요한 것), including sleep and use', String(doLines.length));
  {
    const rv = baseReport(); rv.host_order = { id: 19, text: '@Gemini 값진 광석 보이면 알려 줘', ago_s: 3, state: '받음', note: '' };
    const v = composeBrief(S, { report: rv, name: 'Gemini', vitalsFacts: vitalsFrom(rv), worldFacts: worldFrom(rv) });
    ok(a.split && b.split && v.split
      && a.brief.includes('- goal.do:') && a.brief.includes('sleep(인자 없음)') && a.brief.includes('use(item 필수, slot 선택, 한 번)')
      && a.brief.includes('진행 중인 sleep 또는 같은 물품·요청 칸의 use를 set이나 새 계획 첫 단계로 다시 주면 하던 한 회를 이어 가며, 깨우거나 다시 쓰지 않는다.')
      && !a.brief.includes('- valuable(선택)') && !a.brief.includes('- avoid(선택)') && !a.brief.includes('  - recover_grave(')
      && a.dropped.includes('b.valuable') && a.dropped.includes('b.avoid') && a.dropped.includes('b.do.grave')
      && !a.varying.includes('- valuable(선택)') && !a.varying.includes('- avoid(선택)') && !a.varying.includes('  - recover_grave(')
      && v.varyingIds.includes('b.valuable') && v.varying.includes('- valuable(선택)') && !v.varying.includes('행동 판단기')
      && b.varyingIds.includes('b.avoid') && b.varying.includes('- avoid(선택)') && !b.varying.includes('행동 판단기')
      && b.varyingIds.includes('b.do.grave') && b.varying.includes('  - recover_grave(')
      && !briefRaw.includes('행동 판단기') && !briefRaw.includes('아래층') && !briefRaw.includes('P-137') && !briefRaw.includes('P-138'),
      'goal.do syntax stays fixed while valuable/avoid/recover_grave appear only in varying when selected, with split active and no legacy judge/stage-7 text');
  }
  ok(a.dropped.includes('b.do.farm') && a.dropped.includes('b.do.grave') && a.dropped.includes('b.r.periodic') && !a.brief.includes('  - farm: mode는'), 'host_said, no farm, no grave: the farm, grave and periodic sections are dropped');
  ok(a.sections.includes('b.r.host') && a.sections.includes('b.recall') && a.sections.includes('b.do.craft') && a.sections.includes('b.do.smelt') && a.sections.includes('b.r.inventory'), 'host_said: the host rules, recall, craft, smelt, inventory sections stay');
  ok(b.sections.includes('b.do.grave') && b.sections.includes('b.avoid') && b.sections.includes('b.do.farm') && ['b.do.grave', 'b.avoid', 'b.do.farm'].every((id) => b.varyingIds.includes(id)) && b.varying.includes('  - farm: mode는') && bNoFarmWork.dropped.includes('b.do.farm'), 'back_up with a grave and ripe crops: grave, avoid and farm stay in the varying part, and flipping farm.has_work false drops b.do.farm');
  { const d = dropRules(rb, { recall: false });
    ok(d.has('b.r.host') && d.has('b.recall') && b.sections.includes('b.r.host') && b.sections.includes('b.recall') && !b.varyingIds.includes('b.r.host') && !b.dropped.includes('b.recall') && b.brief.includes('## 기억 찾아보기'), 'plan-cache: the host rules and recall are fixed — carried in the fixed part though the drop rule (kept) would drop them here'); }
  ok(!b.varying.includes('- chat: 최근 대화') && a.varying.includes('- chat: 최근 대화') && b.varying.includes('- lost_on_down:') && !a.varying.includes('- lost_on_down:') && !a.brief.includes('- chat: 최근 대화'), 'a varying field description comes only with a field that has a value, in the varying part');
  // 무덤 도움 요청 ((라) 2026-11-16): the open_requests description comes only with open requests; the down rule's exception names it
  { const ro = baseReport(); ro.trigger = 'back_up'; ro.lost_on_down = [{ down: 1, grave: { at: 'tile:1,1', recover_downs: 3, recover_note: '이 무덤을 열려다 3번 쓰러짐(MushroomBrute 3)' } }];
    ro.open_requests = [{ about: 'grave', grave: 'tile:1,1', asked_ago_s: 30, said_ago_s: 30, times: 1, downs: 3, said: '같이 가줄 수 있어?', reply: null }];
    const o = composeBrief(S, { report: ro, name: 'Gemini', recall: false });
    ok(o.varying.includes('- open_requests:') && o.fields.includes('b.f.open_requests') && !a.varying.includes('- open_requests:') && !a.brief.includes('- open_requests:')
      && a.brief.includes('3번 이상 쓰러졌으면(grave.recover_downs) 그대로 다시 recover_grave하지 않는다') && a.brief.includes('이미 청했는지는 open_requests'),
      'open_requests: its description only with an open request (varying); the fixed down rule says 3 downs → gear, other work or the host help'); }
  // 무덤 채팅 요청 (2026-11-17), 무덤도움판정 (2026-11-23): a say is judged a help request beside the answer, so the brief has no
  // "help" field; the down rule keeps follow as a goal.do apart from decision hold
  ok(!S.fixedIds.includes('b.help') && !a.brief.includes('- help(선택)') && !a.brief.includes('"help": "grave"')
    && a.brief.includes('그 say가 무덤 도움 요청으로 남는다') && !a.brief.includes('따라가며 청하면 follow,'),
    'help: no "help" field or mark in the brief; the down rule says the say stays as the grave help request');
  ok(a.brief.includes('- hunger_note:') && a.fields.includes('b.f.hunger_note') && !a.varyingIds.includes('b.f.hunger_note'), 'a fixed field description (hunger_note) is in the fixed part');
  // 제작쪽 실기결함 2: the base actions go with a host instruction about a base (the pickaxe request and back_up: not carried)
  { const rh = baseReport(); rh.host_order = { id: 19, text: '@Gemini 여기를 전초기지로 하자', ago_s: 3, state: '받음', note: '' };
    const c = composeBrief(S, { report: rh, name: 'Gemini' });
    ok(c.varyingIds.includes('b.base') && c.varying.includes('- base(선택, 호스트 지시일 때만)') && c.varying.includes('add_outpost') && !a.sections.includes('b.base') && !b.sections.includes('b.base') && !a.brief.includes('add_outpost'),
      'the base answer field: carried (varying part) with a host instruction about a base, dropped otherwise'); }
  // the base range recognition: '인식 그만해' carries the base field (area_stop) with no base word; base.area_ask carries its line
  { const rs = baseReport(); rs.host_order = { id: 20, text: '@Gemini 인식은 그만해도 될 것 같아', ago_s: 2, state: '받음', note: '' };
    const c = composeBrief(S, { report: rs, name: 'Gemini' });
    const rq = baseReport(); rq.base = Object.assign({}, rq.base || {}, { area_ask: [{ no: '1번', place: '북쪽 방' }] });
    const q = composeBrief(S, { report: rq, name: 'Gemini' });
    ok(c.varyingIds.includes('b.base') && c.varying.includes('area_stop') && q.fields.includes('b.f.area_ask') && q.varying.includes('- base.area_ask:') && q.varying.includes('호스트가 어디냐고 되물으면 place·more로 설명하고') && !q.brief.includes('호스트가 어디냐고 되물으면') && !a.fields.includes('b.f.area_ask'),
      'the stop words carry the base field (area_stop) with no base word; base.area_ask carries its description (with how to answer an ask-back) only when the report has one'); }
  // the range looked at again: '범위 다시 봐 줘' carries the base field (area_redo); a line with no base word carries it only while the
  // mod's range notice is open (base.area_notice)
  { const rr = baseReport(); rr.host_order = { id: 21, text: '@Gemini 범위 다시 봐 줘', ago_s: 2, state: '받음', note: '' };
    const c = composeBrief(S, { report: rr, name: 'Gemini' });
    const rn = baseReport(); rn.host_order = { id: 22, text: '@Gemini 거기는 아니야', ago_s: 2, state: '받음', note: '' };
    rn.base = Object.assign({}, rn.base || {}, { area_notice: { said: '판단 기준이 새로 나와 기지 범위를 다시 봤어. 기지 남쪽 굴(156칸)을 범위에서 빼 두었어. 다르면 말해 줘.', ago_s: 40 } });
    const n = composeBrief(S, { report: rn, name: 'Gemini' });
    const rw = baseReport(); rw.host_order = { id: 23, text: '@Gemini 거기는 아니야', ago_s: 2, state: '받음', note: '' };
    const w = composeBrief(S, { report: rw, name: 'Gemini' });
    ok(c.varyingIds.includes('b.base') && c.varying.includes('area_redo') && n.varyingIds.includes('b.base') && n.varying.includes('area_notice') && !w.varyingIds.includes('b.base') && !(w.sections || []).includes('b.base'),
      'area_redo: the range words carry the base field; a line with no base word carries it with base.area_notice, not without'); }
  // without fixed flags the split is the one before plan-cache: every conditional chunk goes to the varying part
  { const map = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8')); for (const c of map.chunks) delete c.fixed;
    const S0 = splitBrief(briefRaw, map), a0 = composeBrief(S0, { report: cutReport(baseReport(), {}).report, name: 'Gemini' });
    ok(S0.ok && !S0.fixedIds.length && a0.varying.includes('  - smelt(') && !a0.brief.includes('  - smelt(') && a0.brief.length < a.brief.length, 'no fixed flag: the conditional chunks all go to the varying part'); }
  const cRep = cutReport(baseReport(), {}).report;
  const cDrop = composeBrief(S, { report: cRep, name: 'Gemini', worldFacts: worldFrom(cRep) });
  const c = composeBrief(S, { report: cRep, name: 'Gemini', ask: ['b.do.farm'], worldFacts: worldFrom(cRep) });
  ok(cDrop.dropped.includes('b.do.farm') && c.sections.includes('b.do.farm') && c.varying.includes('  - farm: mode는'), 'a section the search asks for is carried even when the rule would drop it');
  ok(!dropRules({ trigger: 'periodic', me: { hp: '10/100' } }).has('b.r.lowhp') && [...dropRules({ trigger: 'x' })].every((id) => S.selIds.includes(id)), 'the drop rule names only conditional sections');
  // a changed brief.md
  const moved = splitBrief(briefRaw.replace('- valuable(선택)', '- VALUABLE(선택)'));
  ok(!moved.ok && /valuable/.test(moved.why), 'a start that is not found: the split says so (the selector then sends the whole brief)');
  const grown = splitBrief(briefRaw.replace(/(\r?\n)(  - cook: )/, '$1  - a new line someone added$1$2'));
  ok(grown.ok && grown.notes.length === 1 && grown.chunks.find((x) => x.id === 'b.do.farm').kind === 'always', 'a chunk whose line count changed is carried always', grown.notes.join(' / '));
}

{
  const id = 'b.r.smelt-approach';
  const line = S.chunks.find((c) => c.id === id).text;
  const report = { ...baseReport(), trigger: 'goal_stalled', why_ended: '시설 접근 막힘',
    plan: { stopped: { at: 'smelt CopperBar 1 mode=put', why: '붙잡힘 — 같은 단계 2번째 막힘', left: [] } } };
  const step = { at: 'held', do: 'smelt', mode: 'put', item: 'CopperBar', count: 1, count_is: '', slot: -1 };
  const stopped = { at_do: 'smelt', at_item: 'CopperBar', answer_report: 0, ptr_pre: '', ptr_post: '', move_blocked: true, items: [] };
  const facts = goalFrom({}, { plan: [step], stopped });
  const draw = (goalFacts, input = report) => composeBrief(S, { report: input, name: 'Gemini', goalFacts });
  const yes = draw(facts);
  const no = draw({ ...facts, stopped: { ...stopped, move_blocked: false } });
  ok(yes.varyingIds.includes(id) && yes.varying.split(line).length === 2 && !yes.brief.includes(line)
    && yes.brief === no.brief && yes.varying.replace('\n' + line, '') === no.varying,
    'held smelt put: only a movement block adds one varying line, leaving the fixed brief unchanged');
  ok(draw(facts, { trigger: 'goal_stalled' }).varyingIds.includes(id)
    && !draw(facts, { ...report, trigger: 'host_said' }).varyingIds.includes(id),
    'smelt approach uses goal facts without display text or a station name, and skips host questions');
  const others = [{ mode: 'take' }, { do: 'craft' }, { at: 'next' }, { at: 'left' }]
    .map((change) => ({ ...facts, plan: [{ ...step, ...change }] }));
  ok([...others, null, { ...facts, v: 4 }, { ...facts, plan: [] }, { ...facts, stopped: null },
    { ...facts, stopped: { ...stopped, move_blocked: 'true' } }].every((f) => draw(f).dropped.includes(id)),
    'smelt approach skips other steps, missing or invalid goal facts even when the displayed text suggests a match');
  const whole = composeBrief(S, { report, name: 'Gemini', sw: { brief: false } });
  ok(!whole.split && !whole.varying && whole.brief.split(line).length === 2,
    'section selection off: the complete brief retains the conditional smelt paragraph once');
}

// ---------------------------------------------------------------- 2b. team (공용생활 2026-11-12 커밋 5, design.md 4-4 · 4-5)
console.log('team: the shared base field');
{
  const withTeam = () => { const r = baseReport(); r.places = places.filter((x) => !x.startsWith('station:')); r.smelt_stations = [];
    r.team = { members: [{ name: 'Claude', goal: 'craft CopperHelmet 1', now: '2/4 smelt CopperBar station:Furnace@-18,38 mode=take', where: '기지 3칸' }], base: ['station:Furnace@-18,38 (Furnace 1개): @-18,38 가공 중(CopperOre 10→CopperBar, 약 8초, 출력 2) 기다리는 계획 1(Claude)'], shared: [] }; return r; };
  const r = withTeam(), { report: out, cuts } = cutReport(r, {});
  ok(same(out.team, r.team) && !cuts.some((c) => c.id.startsWith('team')), 'team under its budgets is carried whole (the mod fits it, FitTeam)');
  const p = cuts.find((c) => c.id === 'places');
  ok(p && p.n === 203 && !out.places.some((x) => x.startsWith('station:')) && out.places.some((x) => x.startsWith('base 기지')), 'places without the station lines team.base carried is cut as before (ore to the nearest 6, fixed lines stay)');
  const big = withTeam(); big.team.shared = Array.from({ length: 30 }, (_, i) => `Item${i} — 지금 ${i} | 내가 쓸 수 있는 수 지금 0·다 나오면 0 ${'x'.repeat(80)}`);
  const ob = cutReport(big, {});
  ok(ob.cuts.some((c) => c.id === 'team.shared') && ob.report.team.shared.length === 7 && /^\(전체 30개 중 6개만 실음/.test(ob.report.team.shared.at(-1)) && same(ob.report.team.base, big.team.base), 'a team.shared over 2,500 chars (the mod never sends one) is cut as the second safety; team.base is never cut');
  const a = composeBrief(S, { report: out, name: 'Gemini' });
  ok(a.fields.includes('b.f.team') && a.sections.includes('b.r.share') && a.brief.includes('- team: 공용 기지') && a.brief.includes('- 공용 기지 규칙: 기지 상자·시설과') && !a.varying.includes('- team:') && !a.varying.includes('- 공용 기지 규칙'), 'the team field and the shared base rule are fixed: in the system prompt, not the turn');
  ok(dropRules(baseReport()).has('b.r.share') && !dropRules(out).has('b.r.share'), 'the drop condition of the rule (kept for when it is not fixed): no team.members → dropped');
  const r0 = baseReport(), o0 = cutReport(r0, {}).report, a0 = composeBrief(S, { report: o0, name: 'Gemini' });
  ok(!('team' in o0) && same(Object.keys(o0), Object.keys(r0)) && !a0.varying.includes('- team:') && !a0.varying.includes('공용 기지 규칙'), 'no team in the report: nothing about it is added to the turn (the same bytes as before)');
  ok(a.brief.includes('places: ') && /team.base에 식별자로 실린 줄은 여기서 빠진다/.test(a.brief) && /여기엔 내가 넣은 기록만 남는다/.test(briefRaw), 'places / smelt_stations say what team.base took from them');
}

// ---------------------------------------------------------------- 3. the search (needs the game graph)
// (the cases the review found — amounts, chest sums, grouped chests, what counts as wanted — are in select-review.test.mjs)
const { game } = findGame();
if (!game) console.log('search: SKIPPED (no KG data: set KG_DATA)');
else {
  console.log('search: conditions, open knowledge, orders and records');
  const key = (n) => game.byName.get(n), id = (n) => +key(n).slice(2);
  const knownAll = { seenId: ['CopperWorkbench', 'Furnace', 'WoodenWorkBench', 'CopperOre', 'Wood'].map(id), heldId: ['WoodMiningPick'].map(id) };
  // the mod's chest stock beside the report (body.stock v2): the know scope, outside lines, stations and chests
  const baseStations = [
    { key: 'station:Furnace@-18,38', kind: 'station', id: 'Furnace', x: -18, y: 38, in_view: false },
    { key: 'station:CopperWorkbench@-44,16', kind: 'station', id: 'CopperWorkbench', x: -44, y: 16, in_view: false },
  ];
  const baseChests = [
    { key: 'chest:InventoryChest@-37,10', id: 'InventoryChest', x: -37, y: 10, base: '' },
    { key: 'chest:InventoryChest@-32,30', id: 'InventoryChest', x: -32, y: 30, base: '' },
  ];
  const know = (items, more = {}) => ({
    v: 2,
    scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 2, items, unseen: more.unseen || [], noway: more.noway || [] } },
    outside_lines: more.lines || [],
    stations: more.stations || baseStations,
    chests: more.chests || baseChests,
  });
  const baseStock = know({ WallDirtBlock: 403, CopperOre: 22, Wood: 48 }, { lines: [{ at: [-32, 30], line: 1, items: { WallDirtBlock: 403, CopperOre: 22, Wood: 48 } }] });
  const baseGoalNow = { do: 'craft', item: 'CopperMiningPick', count: 1, mode: '', slot: -1 };
  const goalFactsOf = (r) => goalFrom(r, { now: baseGoalNow });
  const baseGoalFacts = goalFactsOf(baseReport());
  const baseGearFacts = gearFacts({ hand: { item: 'WoodMiningPick', slot: 0, wear: 'usable', broken: false, worn: false } });
  const run = (r, known = knownAll, stock = baseStock, goalFacts = goalFactsOf(r), gearFacts = baseGearFacts, vitalsFacts = vitalsFrom(r), worldFacts = worldFrom(r), eventsFacts = eventsFrom(r)) => retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r, goalFacts, eventsFacts), table, stock, goalFacts, gearFacts, vitalsFacts, worldFacts, eventsFacts });
  // nothing in the bag: the pick opens to bars and wood, the bars open to ore; ore and wood are in a chest
  const R1 = run(baseReport());
  const F1 = R1.facts.join('\n');
  ok(R1.seeds[0].name === 'CopperMiningPick' && R1.seeds[0].from === '지금 목표' && /구리 곡괭이\(CopperMiningPick\) ×1 만들기\(지금 목표; 가방에 지금 0개\).*제작\(craft\).*station:CopperWorkbench@-44,16/.test(F1), 'the running goal\'s item is wanted and its recipe is opened', F1);
  ok(/구리 주괴\(CopperBar\) ×2 \[가방 0\/2, 아는 상자 합\(남의 몫 포함\)에 없음 → 2개 모자람 · 만드는 법은 아래 줄\]/.test(F1) && /구리 주괴\(CopperBar\) ×2 만들기\(위 재료의 모자란 양\) — 자동 가공\(smelt\).*station:Furnace@-18,38.*구리 광석\(CopperOre\) ×2 \[가방 0\/2, 아는 상자 합\(남의 몫 포함\)에 22 → 꺼내면 충족\]/.test(F1), 'an unmet material is opened one more step; a material in a chest stops there', F1);
  ok(R1.names.has('CopperOre') && R1.names.has('Furnace') && R1.goals.has('smelt') && R1.goals.has('craft') && R1.goals.has('take'), 'the names and goal kinds of the opened conditions come out');
  ok(R1.seeds.some((s) => s.name === 'CopperBar' && s.n === 5 && s.from === '지시 3') && !R1.seeds.some((s) => s.name === 'CopperOre' || s.name === 'Furnace'), 'the open order: the bars (with the verb) are wanted, the ore and the furnace it names are not');
  // the materials are in the bag: the search stops there and never reaches the ore
  const r2 = baseReport(); r2.host_orders_open = []; r2.me.bag = { CopperBar: 2, Wood: 4 }; r2.chests = [];
  const R2 = run(r2), F2 = R2.facts.join('\n');
  ok(/구리 주괴\(CopperBar\) ×2 \[가방 2\/2 → 충족\]/.test(F2) && !F2.includes('CopperOre') && !R2.names.has('CopperOre') && !R2.goals.has('smelt') && R2.stops.met === 2, 'a met condition is not opened further (no ore, no furnace, no smelt)', F2);
  // closed knowledge: the workbench was never seen
  const r3 = baseReport(); r3.host_orders_open = []; r3.places = r3.places.filter((p) => !p.includes('CopperWorkbench'));
  const R3 = run(r3, { seenId: ['CopperOre'].map(id), heldId: ['CopperMiningPick'].map(id) }), F3 = R3.facts.join('\n');
  ok(!/구리 주괴|CopperBar|나무\(Wood\)|CopperWorkbench/.test(F3) && /만드는 법은 아직 모름/.test(F3) && R3.closed > 0 && !R3.names.has('CopperBar'), 'a recipe of a station the character has not seen is not used: "아직 모름", no materials named', F3);
  // (the goal text alone does not open it: the mod words it from what was asked for. What the host names is open — 2026-11-11)
  const r3b = { ...r3, host_order: null, chat: [] };
  const R3b = run(r3b, { seenId: [], heldId: [] });
  ok(!R3b.seeds.some((s) => s.name === 'CopperMiningPick') && R3b.closed > 0 && !R3b.facts.join('\n').includes('CopperMiningPick'), 'an object that is not open to the character is not wanted at all');
  const R3c = run(r3, { seenId: [], heldId: [] }), F3c = R3c.facts.join('\n');
  ok(R3c.seeds.some((s) => s.name === 'CopperMiningPick') && /만드는 법은 아직 모름/.test(F3c) && !/구리 주괴|CopperBar|CopperWorkbench/.test(F3c), 'the same thing named by the host is open and wanted; its recipe stays closed ("아직 모름", no materials, no station named)', F3c);
  ok(findMentions(game, '구리 곡괭이 만들어')[0].k === key('CopperMiningPick') && findMentions(game, '버섯인간 야수').every((m) => m.k !== key('Mushroom')), 'findMentions: the longest name wins; a shorter name inside it is not taken');
  // what the fact lines say about a miss: the stock's know scope — a chest no one read inside is said by place with the shortage, a
  // chest with no way by place (not counted), no stock: not asked; the report's chest text is never read for a count
  const r4 = baseReport(); r4.host_orders_open = []; r4.chests = ['InventoryChest (-47,4) 29칸, 공용 상자: 안을 아직 못 봄'];
  const unseenOnly = know({}, { unseen: [{ at: [-47, 4], base: '' }] }), F4 = run(r4, knownAll, unseenOnly).facts.join('\n');
  ok(/아는 상자 합\(남의 몫 포함\)에 없음 → \d+개 모자람 · 안을 모르는 상자 1개\(\(-47,4\)\)/.test(F4) && !/열어 본 상자에는 없음/.test(F4), 'the only known chest was never opened: no number for it, its place said with the shortage', F4);
  const F4b = run(r4, knownAll, know({ Slime: 3 }, { unseen: [{ at: [-47, 4], base: '' }] })).facts.join('\n');
  ok(/아는 상자 합\(남의 몫 포함\)에 없음 → \d+개 모자람 · 안을 모르는 상자 1개\(\(-47,4\)\)/.test(F4b), 'not in the opened chests while another chest was never opened: both are said', F4b);
  const r5 = baseReport(); r5.host_orders_open = [];
  const F5 = run(r5, knownAll, null).facts.join('\n');
  ok(/구리 주괴\(CopperBar\) ×2 \[가방 0\/2, 상자 수 모름 · 만드는 법은 아래 줄\]/.test(F5) && !/모자람|꺼내면 충족/.test(F5), 'no body.stock (an older mod, a replayed record): "상자 수 모름", no shortage judged from the chests, no count read from the report text', F5);
  const r6 = baseReport(); r6.host_orders_open = []; r6.chests = ['InventoryChest (-32,30) 20칸: 든 것 WallDirtBlock 403, CopperOre 1 외'];
  ok(/구리 광석\(CopperOre\) ×2 \[가방 0\/2, 아는 상자 합\(남의 몫 포함\)에 22 → 꺼내면 충족\]/.test(run(r6).facts.join('\n')), 'the report\'s chest text is not read: a changed chest line gives the stock\'s count');
  const F7 = run(baseReport(), knownAll, know({ CopperOre: 22 }, { noway: [{ at: [31, 16], items: { CopperBar: 5 } }] })).facts.join('\n');
  ok(/구리 주괴\(CopperBar\) ×2 \[가방 0\/2, 아는 상자 합\(남의 몫 포함\)에 없음; 가는 길 없는 상자 \(31,16\)에 5 → 2개 모자람 · 만드는 법은 아래 줄\]/.test(F7), 'a chest with no way that holds it: said by place, not counted (2-6 (8))', F7);
  ok(/얻는 곳은 조회하지 않음/.test(F4), 'a material with no recipe: where to get it is "조회하지 않음"');
  // open order <-> the record that closes it, far down the list; an older record of the same item is not linked; no fallback without world_facts
  const links = linkOrderRecords(baseReport(), game, [baseReport().host_orders_open[0]], worldFrom(baseReport()));
  const linksNoWf = linkOrderRecords(baseReport(), game, [baseReport().host_orders_open[0]], null);
  ok(links.some((l) => l.i === 30 && l.numHit && l.done) && !links.some((l) => l.i === 50) && linksNoWf.length === 0, 'the order (617 s ago) is linked to the 9-minutes-old record via world_facts v2 (not to the 67-minutes-old one), and stays empty without world_facts');
  ok(R1.forced.get('exp.recent')?.has(30) && !/완료 기록|기억 기록/.test(F1), 'that record is kept in the cut list; without the memory graph no fact line says whose work it is', F1);
  const sel = createSelector({ game, briefRaw });
  const brS1 = baseReport();
  const s1 = sel.select({ report: brS1, view: kg.openView(game, knownAll), name: 'Gemini', hostName: 'Luminous', goalFacts: goalFactsOf(brS1), eventsFacts: eventsFrom(brS1), worldFacts: worldFrom(brS1) });
  ok(s1.report.experience.recent.includes(recent[30]) && s1.facts.startsWith(FACTS_HEAD), 'select(): the record line is in the report that is sent; the facts have their head line');
  ok(s1.report.places.some((p) => p.startsWith('station:Furnace@-18,38')) && s1.report.places.some((p) => p.startsWith('station:CopperWorkbench@-44,16')), 'select(): the stations of the opened conditions stay in the cut places list');
  const s1s = sel.select({ report: brS1, view: kg.openView(game, knownAll), name: 'Gemini', hostName: 'Luminous', stock: baseStock, goalFacts: goalFactsOf(brS1), eventsFacts: eventsFrom(brS1) });
  ok(s1s.log.stock_scopes === 1 && /아는 상자 합\(남의 몫 포함\)에 22 → 꺼내면 충족/.test(s1s.facts) && /상자 수 모름/.test(s1.facts) && /body\.stock missing/.test(s1.log.stock_warning) && s1s.log.stock_warning === undefined && !('stock' in s1s.report),
    'select(): body.stock reaches the fact lines (the log counts its scopes); without it "상자 수 모름" and the log warning; the report sent carries no stock', s1s.facts);
  // situations of the bridge table
  const rb = baseReport(); rb.trigger = 'back_up'; rb.host_order = null; rb.host_orders_open = []; rb.lost_on_down = [{ down: 1, grave: { at: 'tile:1,1' } }];
  rb.me.gear = '곡괭이 4자루 중 쓸 수 있는 것 1자루: x';
  rb.recent_downs = [...downs.slice(0, 30), '2026-11-10 09:10:00 (-6.5,-2.1) 적 근처', '2026-11-10 09:40:00 (-5.5,-2.1) 적 근처', '2026-11-10 09:50:00 (-4.5,-2.1) 적 근처'];
  const Rb = run(rb, knownAll, baseStock, baseGoalFacts, { ...baseGearFacts, usable_picks: 1 });
  ok(['back_up', 'downs_repeat', 'lost_items', 'tools_scarce'].every((x) => Rb.situations.includes(x)) && ['avoid', 'recover_grave', 'craft'].every((g) => Rb.goals.has(g)), 'bridge table: back_up, repeated downs, a grave, one usable pick -> avoid, recover_grave, craft', Rb.situations.join(','));
  ok(/둘레 6칸 안의 쓰러짐: 마지막 쓰러짐 앞 24시간에 3번/.test(Rb.facts.join('\n')) && Rb.forced.get('recent_downs')?.size === 3, 'repeated downs: a fact line with the count, and those lines kept', Rb.facts.join('\n'));
  // the last answer's goal kind brings its usage section with the next two reports
  const sel2 = createSelector({ game, briefRaw });
  const brFarm = baseReport(), wfFarm = worldFrom(brFarm);
  const before = sel2.select({ pk: 'w/m', report: brFarm, view: null, name: 'Gemini', worldFacts: wfFarm });
  sel2.note('w/m', { decision: 'set', plan: [{ do: 'farm', mode: 'plant' }, { do: 'give', item: 'Wood' }] });
  const n1 = sel2.select({ pk: 'w/m', report: brFarm, view: null, name: 'Gemini', worldFacts: wfFarm }), n2 = sel2.select({ pk: 'w/m', report: brFarm, view: null, name: 'Gemini', worldFacts: wfFarm }), n3 = sel2.select({ pk: 'w/m', report: brFarm, view: null, name: 'Gemini', worldFacts: wfFarm });
  ok(before.log.dropped.includes('b.do.farm') && n1.log.sections.includes('b.do.farm') && n2.log.sections.includes('b.do.farm') && n3.log.dropped.includes('b.do.farm'), 'an answer with do:farm brings the farm usage with the next two reports, then no longer');
  const rj = baseReport(); rj.last_answer_rejected = '단계 1 farm: mode가 필요함';
  ok(sel2.select({ pk: 'x', report: rj, view: null, name: 'Gemini', worldFacts: worldFrom(rj) }).log.sections.includes('b.do.farm'), 'a goal kind named in the reject reason brings its usage section');
  // the host's name
  ok(s1.report.host.name === 'Luminous' && s1.log.host_name && same(Object.keys(s1.report.host), ['in_world', 'distance', 'name']), 'the host name the bridge knows goes into host');
  const rn = baseReport(); rn.chat = [];
  ok(!('name' in sel.select({ report: rn, view: null, name: 'Gemini', eventsFacts: eventsFrom(rn) }).report.host) && sel.select({ report: brS1, view: null, name: 'Gemini', eventsFacts: eventsFrom(brS1) }).report.host.name === 'Luminous', 'no name known: nothing added; else the name of the chat line marked host');
  // the log of one call
  const lg = s1.log;
  ok(lg.on === true && lg.report_chars > lg.sent_chars && lg.cuts.some((c) => c.list === 'places' && c.n === 205 && c.m < 205) && Array.isArray(lg.sections) && lg.facts === s1.facts.split('\n').length - 1 && typeof lg.ms === 'number', 'the log: chars before and after, N/M per cut list, sections, fact lines, ms', JSON.stringify(lg).slice(0, 300));
}

// ---------------------------------------------------------------- 4. plan(): off = the same bytes; an exception = everything
console.log('plan(): off, on, exception');
{
  const MEMBERS = { gemini: { cli: 'codex', name: 'Gemini' } };
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-select-'));
  const seen = [], logs = [], dumps = [];
  const fake = async (member, brief, turn) => { seen.push({ brief, turn }); return { ok: true, text: JSON.stringify({ decision: 'hold', why: 'w' }), ms: 20, detail: '', usage: { input: 5, output: 1 } }; };
  const mk = (selector) => createPlan({ MEMBERS, cfg: { prefetchTtlMin: 30, aiPlayers: T, memoryIndex: true, recall: true, recallBudget: {} }, call: fake, game: null,
    briefFor: (m) => fullBrief(MEMBERS[m].name), busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: (o) => logs.push(o), recallLog: () => {},
    lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, selector, promptDump: (o) => dumps.push(o) });
  const body = (r = baseReport(), extra = {}) => makePlanBody({
    member: 'gemini',
    world: 'not-a-world',
    report_id: 11,
    goal_rev: 2,
    report: r,
    sides: makeSideBundle(r, {}, { include: ['goal_facts', 'events_facts', 'vitals_facts'] }),
    ...extra,
  });
  // what the bridge sent before this change (recall-loop.mjs reportTurn as it was, plan.mjs's note for "no memory")
  const NOTE = '이번 판단에는 기억 찾아보기(recall)를 쓸 수 없다(이번에는 기억을 읽을 수 없다).';
  const oldTurn = (b) => [`보고 번호 ${b.report_id}, 목표 수정 번호 ${b.goal_rev}.`, '이번 구간 보고(JSON):', JSON.stringify(b.report), '', NOTE, '', `답은 JSON 하나만. "for"에는 {"report": ${b.report_id}, "goal_rev": ${b.goal_rev}}를 그대로 넣는다.`].join('\n');
  const offFile = path.join(T, 'prompt-select.off');
  const cfg = { promptSelect: false };
  const selector = createSelector({ game, briefRaw, cfg, logsDir: T });
  const plan = mk(selector);
  await plan(body());
  ok(seen.at(-1).brief === fullBrief('Gemini') && seen.at(-1).turn === oldTurn(body()) && logs.at(-1).select.on === false, 'promptSelect false: the brief and the turn are the bytes sent before (the whole brief.md, the whole report)');
  ok(reportTurn(body(), { searchNote: NOTE }) === oldTurn(body()), 'reportTurn without facts is the turn as before');
  cfg.promptSelect = true;
  await plan(body());
  const on = seen.at(-1), lg = logs.at(-1).select;
  ok(on.brief !== fullBrief('Gemini') && on.turn.length < oldTurn(body()).length && lg.on === true && lg.cuts.length >= 3 && on.turn.includes('개만 실음') && on.turn.includes('"name":"Luminous"'), `on: a shorter turn with the cut marks and the host name (${oldTurn(body()).length} -> ${on.turn.length} chars)`);
  ok(logs.at(-1).turn_chars === on.turn.length && logs.at(-1).prompt_chars === on.brief.length + on.turn.length && dumps.at(-1).brief === on.brief && dumps.at(-1).turn === on.turn, 'the log counts the prompt that was sent; the dump gets that brief and turn');
  // plan-cache: the varying part leads the turn, the report-number line is at its end, the log has the system's hash
  { const num = '보고 번호 11, 목표 수정 번호 2.';
    const tl = on.turn.split('\n');
    ok(on.turn.split('보고 번호 ').length === 2 && on.turn.split(num).length === 2, 'on: the report-number line is in the turn once (not at its start and its end both)');
    ok(lg.brief_chars === lg.fixed_chars + lg.varying_chars && lg.brief_head_chars === lg.fixed_chars, 'select log: brief_chars is the whole brief text as before (fixed + varying); fixed_chars and varying_chars split it');
    ok(on.turn.startsWith('## 이번 보고에 맞춰 붙인 부분\n') && tl.indexOf('이번 구간 보고(JSON):') > 0 && tl.at(-2) === num && !on.turn.startsWith(num) && on.turn.indexOf('이번 구간 보고(JSON):') > lg.varying_chars, 'on: the turn starts with the varying part; the report-number line is next to last, before the "for" line');
    const sha = crypto.createHash('sha256').update(on.brief).digest('hex').slice(0, 8);
    ok(logs.at(-1).sys_hash === sha && logs.at(-1).sys_chars === on.brief.length && dumps.at(-1).sys_hash === sha && lg.fixed_chars === on.brief.length && lg.varying_chars > 0 && on.turn.slice(lg.varying_chars, lg.varying_chars + 2) === '\n\n', 'plan.jsonl: sys_hash (sha256, 8 hex) and sys_chars of the system prompt; select: fixed_chars, varying_chars');
    const r2 = baseReport(); r2.trigger = 'back_up'; r2.chat = []; r2.lost_on_down = [{ down: 1, grave: { at: 'tile:1,1' } }];
    await plan(body(r2, { report_id: 12 }));
    ok(seen.at(-1).brief === on.brief && logs.at(-1).sys_hash === sha && seen.at(-1).turn !== on.turn, 'another report (back_up, no chat, a grave): the same system prompt bytes, a different turn'); }
  fs.writeFileSync(offFile, '');
  await plan(body());
  ok(seen.at(-1).brief === fullBrief('Gemini') && seen.at(-1).turn === oldTurn(body()) && logs.at(-1).select.on === false, 'the file prompt-select.off turns it off without a restart: the same bytes as before again');
  fs.rmSync(offFile);
  const broken = { on: () => true, note: () => {}, select: () => { throw new Error('boom in select'); } };
  await mk(broken)(body());
  ok(seen.at(-1).brief === fullBrief('Gemini') && seen.at(-1).turn === oldTurn(body()) && logs.at(-1).select.on === false && /boom in select/.test(logs.at(-1).select.error) && logs.at(-1).ok === true, 'an exception in the selection: that call sends everything and the log has the error');
  const badSplit = createSelector({ game, briefRaw: briefRaw.replace('- valuable(선택)', '- VALUABLE(선택)'), cfg: {} });
  await mk(badSplit)(body());
  ok(!badSplit.brief.ok && seen.at(-1).brief.includes('- VALUABLE(선택)') && seen.at(-1).brief.includes('  - farm: mode는') && seen.at(-1).brief.includes('goal.do 전체 목록') && !seen.at(-1).brief.includes('이번 보고에 맞춰 붙인 부분') && seen.at(-1).turn.includes('개만 실음') && /valuable/.test(logs.at(-1).select.brief_note), 'brief.md does not match the split: the whole brief is sent (then the new text), the report is still selected');
  fs.rmSync(T, { recursive: true, force: true });
}

// ---------------------------------------------------------------- 4b. the report's now (asOfSec)
// The mod may hold a report up to 5 s before it goes; body.report_unix says when the report read its values, and the bridge counts
// the report's ago_s from it (a host order's given time), not from when it got the body.
console.log('the report\'s now: body.report_unix');
{
  const { asOfSec } = await import('../select.mjs');
  const NOW = 1794320000;
  ok(asOfSec({ report_unix: NOW - 5 }, NOW * 1000) === NOW - 5 && asOfSec({}, NOW * 1000) === NOW && asOfSec({ report_unix: '1794319995' }, NOW * 1000) === NOW && asOfSec(null, NOW * 1000) === NOW
    && asOfSec({ report_unix: 0 }, NOW * 1000) === NOW && asOfSec({ report_unix: -3 }, NOW * 1000) === NOW,
    'asOfSec: body.report_unix when it is a number above 0, else the arrival (recvAt / 1000)');
  // plan(): the selection gets it as nowSec (a spy selection that throws after reading it: the call goes on with everything)
  const got = [], T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-asof-'));
  const spy = { on: () => true, note: () => {}, select: (inp) => { got.push(inp.nowSec); throw new Error('spy'); } };
  const plan = createPlan({ MEMBERS: { gemini: { cli: 'codex', name: 'Gemini' } }, cfg: { prefetchTtlMin: 30, aiPlayers: T, memoryIndex: true, recall: true, recallBudget: {} },
    call: async () => ({ ok: true, text: JSON.stringify({ decision: 'hold', why: 'w' }), ms: 1, detail: '', usage: { input: 1, output: 1 } }), game: null,
    briefFor: () => fullBrief('Gemini'), busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: () => {}, recallLog: () => {},
    lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 1e9 /* NOW is not this machine's clock */, selector: spy });
  const b = { member: 'gemini', world: 'not-a-world', report_id: 11, goal_rev: 2, report: baseReport() };
  await plan({ ...b, report_unix: NOW - 5 }, NOW * 1000);
  await plan(b, NOW * 1000);
  const planSrc = fs.readFileSync(path.join(HERE, '..', 'plan.mjs'), 'utf8');
  ok(got.length === 2 && got[0] === NOW - 5 && got[1] === NOW && planSrc.includes('lastJoinHint({ ev: ctx.store.rows(), report, nowSec: asOfSec(body, recvAt),'),
    `plan(): the selection's nowSec is the report's read time with report_unix, the arrival without (${got.join(', ')}); the last-join hint the same`);
  fs.rmSync(T, { recursive: true, force: true });
  // the order's given time in the memory graph (orderInGraph): a /ai goal given at NOW-65 whose craft started then and was stuck 20 s on;
  // the report read at NOW-5 (host_order.ago_s 60) and held 5 s — counted from the arrival the goal seems to start before the order
  if (game) {
    const { MemIndex } = await import('../memgraph.mjs');
    const { orderInGraph, GIVEN_SLACK } = await import('../select-retrieve.mjs');
    const PLAY = 9000, CMD = '/ai goal 구리 곡괭이(CopperMiningPick) 1개 만들기', RUN = 's1.100';
    let seq = 0;
    const E = (ago, kind, d, run = null) => ({ id: ++seq, sess: 's1', t: NOW - ago, play: PLAY - ago, world: 'w', char: 'gemini', kind, run, ents: [], src: 'host', d });
    const idx = new MemIndex('', game);
    for (const e of [
      E(45, 'goal_end', { run: RUN, sess: 's1', key: 'craft:CopperMiningPick', kind: 'craft', item: 'CopperMiningPick', count: 1, outcome: 'blocked', cls: '', cause: '', got: 0, secs: 20, downs: 0, down_by: [], area: 'Slime',
        source: 'host', source_raw: 'host', t0: NOW - 65, t1: NOW - 45, play0: PLAY - 65, play1: PLAY - 45 }, RUN),
      E(45, 'order', { text: CMD, was: '따름', now: '막힘', why: 'goal stuck', report: 7, trigger: 'host_goal', host: 'Luminous' }),
    ]) idx.add(e);
    const mem = { idx, play: PLAY, cond: idx.lastCond, game, member: 'gemini' }, o = { id: 9, text: CMD, is_cmd: true, ago_s: 60, unix: 0, state: '막힘' };
    const atRead = orderInGraph(o, mem, asOfSec({ report_unix: NOW - 5 }, NOW * 1000)), atArrival = orderInGraph(o, mem, asOfSec({}, NOW * 1000));
    ok(GIVEN_SLACK === 3 && atRead?.rs.map((u) => u.run).join() === RUN && atArrival && atArrival.rs.length === 0,
      `orderInGraph: given = report_unix − ago_s — the goal the order started is its own (${atRead?.rs.map((u) => u.run).join()}); from the arrival (5 s held, slack 3 s) it is not (${atArrival?.rs.length})`);
  }
}

// ---------------------------------------------------------------- 5. bridge.mjs with a fake CLI: wired, logged, dumped
console.log('bridge.mjs wiring');
{
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-select-wiring-'));
  const KG = process.env.KG_DATA || path.resolve(HERE, '..', '..', 'knowledge', 'data');
  fs.writeFileSync(path.join(T, 'config.json'), JSON.stringify({ aiPlayers: path.join(T, 'AIPlayers'), kgData: KG }));
  fs.writeFileSync(path.join(T, 'fake.mjs'), `import fs from 'node:fs';
export default async function (member, brief, turn) {
  fs.writeFileSync(${JSON.stringify(path.join(T, 'seen.json'))}, JSON.stringify({ brief, turn }));
  return { ok: true, text: JSON.stringify({ decision: 'hold', for: { report: 1, goal_rev: 1 }, why: 'w' }), ms: 20, detail: '', usage: { input: 1, output: 1 } };
}`);
  const PORT = 8398, LOGS = path.join(T, 'logs');
  const child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], { env: { ...process.env, AI_BRIDGE_HOME: T, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'gemini', AI_BRIDGE_LOGS: LOGS }, stdio: ['ignore', 'pipe', 'pipe'] });
  let outText = '';
  child.stdout.on('data', (d) => (outText += d)); child.stderr.on('data', (d) => (outText += d));
  await new Promise((r) => { const t = setInterval(() => { if (outText.includes('listening')) { clearInterval(t); r(); } }, 50); setTimeout(() => { clearInterval(t); r(); }, 15000); });
  ok(outText.includes('listening') && /prompt selection ON .*brief split ok/.test(outText), 'bridge.mjs starts with prompt selection on and says so', outText.slice(0, 600));
  const post = (b) => new Promise((resolve) => { const data = JSON.stringify(b); const req = http.request({ host: '127.0.0.1', port: PORT, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json' } }, (res) => { let t = ''; res.on('data', (d) => (t += d)); res.on('end', () => resolve({ status: res.statusCode, text: t })); }); req.on('error', () => resolve({ status: 0, text: '' })); req.end(data); });
  const b = { member: 'gemini', world: 'c'.repeat(32), report_id: 1, goal_rev: 1, report: baseReport() };
  const r1 = await post(b);
  const line = () => JSON.parse(fs.readFileSync(path.join(LOGS, 'plan.jsonl'), 'utf8').trim().split('\n').at(-1));
  const seen1 = JSON.parse(fs.readFileSync(path.join(T, 'seen.json'), 'utf8'));
  ok(r1.status === 200 && JSON.parse(r1.text).ok && line().select?.on === true && line().select.cuts.length >= 3 && seen1.turn.includes('개만 실음') && seen1.turn.startsWith('## 이번 보고에 맞춰 붙인 부분') && !seen1.brief.includes('## 이번 보고에 맞춰 붙인 부분') && /^[0-9a-f]{8}$/.test(line().sys_hash), 'a plan through the server: selected (the varying part at the front of the turn), and plan.jsonl has the select entry and the system hash');
  ok(JSON.parse(r1.text).prompt_chars === seen1.brief.length + seen1.turn.length && !fs.existsSync(path.join(LOGS, 'prompts')), 'the reply counts the prompt that was sent; no dump unless it is turned on');
  fs.writeFileSync(path.join(LOGS, 'prompt-dump.on'), '');
  await post({ ...b, report_id: 2 });
  const files = fs.existsSync(path.join(LOGS, 'prompts')) ? fs.readdirSync(path.join(LOGS, 'prompts')) : [];
  const seen2 = JSON.parse(fs.readFileSync(path.join(T, 'seen.json'), 'utf8'));
  const dump = files.length ? fs.readFileSync(path.join(LOGS, 'prompts', files[0]), 'utf8') : '';
  ok(files.length === 1 && /gemini-r2-host_said\.txt$/.test(files[0]) && dump.includes(`===== BRIEF =====\n${seen2.brief}\n===== TURN =====\n${seen2.turn}\n`), 'the file prompt-dump.on: the call\'s whole prompt is written to logs/prompts/', files.join(','));
  fs.writeFileSync(path.join(LOGS, 'prompt-select.off'), '');
  await post({ ...b, report_id: 3 });
  const seen3 = JSON.parse(fs.readFileSync(path.join(T, 'seen.json'), 'utf8'));
  ok(seen3.brief === fullBriefTime('Gemini') && seen3.turn.includes(JSON.stringify(b.report)) && line().select.on === false, 'the file prompt-select.off: the whole brief (memTime on by default: with the t sentence) and the whole report again');
  child.kill();
  await new Promise((r) => setTimeout(r, 200));
  try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* the child may still hold a file */ }
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK${game ? '' : ' — WARNING: the search (fact-line) block was SKIPPED (no KG data: set KG_DATA)'}`);
process.exit(fails ? 1 : 0);
