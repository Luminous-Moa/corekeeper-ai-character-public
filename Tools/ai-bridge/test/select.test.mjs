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
places.push('base 기지 (-32,32), 호스트가 정함, 60칸', 'core 코어 (0,0), 90칸', 'farm 내 밭 6칸, 61칸');
for (let i = 0; i < 200; i++) places.push(`ore:CopperOre@${100 + i},${-i} 광석 벽, ${20 + i}칸, ${i}분 전에 봄`);
places.push('station:Furnace@-18,38 본 제작대, 180칸, 5분 전에 봄', 'station:CopperWorkbench@-44,16 본 제작대, 190칸, 5분 전에 봄');
const recent = [];
for (let i = 0; i < 60; i++) recent.push(`${i < 2 ? '방금' : `${i}분 전`} follow(LLM) → 다른 목표로 바뀜, ${i + 3}초, Slime에서`);
recent[30] = '9분 전 smelt:CopperBar×5(LLM) → 완료, 13초, Slime에서';
recent[50] = '67분 전 smelt:CopperBar×5(LLM) → 완료, 13초, Slime에서';
// the closing sentences AIExpedition.ReportText puts after the field list (the same text as core-tests ReportSlimTests ExpClose)
const EXP_CLOSE = '. 채집은 목표량에 닿아도 가까이 남은 대상이 있고 가방·체력·음식이 넉넉하면 프로그램이 이어 캐다가 멈출 조건이 생기면 이 단계를 완료함(max_count나 원래 부탁의 명시 상한이 걸린 단계는 목표량에서 완료). 가는 길 가까이의 다른 광석 챙기기와 위험할 때 물러나기·먹기도 프로그램 규칙이 함. 귀환·다른 곁일·더 캐기·멈추기는 네가 계획과 정기 점검(step.count·step.stop·extra)으로 정함. 원래 부탁·급함·가방·위험·누적 지연을 함께 고려. 도착은 보관/제작/부탁 완료와 별개.';
const downs = Array.from({ length: 40 }, (_, i) => `2026-11-0${1 + (i % 9)} 09:${String(10 + i)}:00 (${i < 30 ? 300 + i * 20 : -6 + (i % 3)}.5,${i < 30 ? 40 : -2}.1) 적 근처(마지막으로 본 적: MushroomBrute 0.8 hp540, MushroomEnemy 5.2 hp105)`);
const baseReport = () => ({
  trigger: 'host_said',
  goal: { source: 'host', text: 'CopperMiningPick(CopperMiningPick) 1개 만들기', now: true },
  goal_now: { text: 'CopperMiningPick(CopperMiningPick) 1개 만들기', by: 'host', for_s: 0, mode: '', second: '', where: '', count: 1 },
  step: { acquired: 0, count: 1, left: 1, close: true }, extra: [], goal_observation: ' /  / ', plan: null, plan_max: 0,
  expedition_observation: `원정: 원래 부탁 x; 현재 작업 y; 마지막 현장 관측(1,1, 이후 상태는 재확인) ${Array.from({ length: 60 }, (_, i) => `부수기 — Mushroom (${i},${i}) ${i}.0칸, 체력 10. 목표와 별개로 부술 수 있는 관측 물체.`).join(' / ')}${EXP_CLOSE}`,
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
  craft_needed: '', cannot_yet: ['건축'], host: { in_world: true, distance: 38 }, visible_players: [], last_answer_rejected: null,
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
  ok(['base 기지', 'core 코어', 'farm 내 밭'].every((s) => out.places.some((x) => x.startsWith(s))) && out.places.includes(places[3]) && out.places.includes(places[8]) && !out.places.includes(places[9]) && out.places.includes(places[203]) && out.places.includes(places[204]), 'places: base, core, farm and both far stations stay; the ore is cut to its nearest 6');
  const rc = cuts.find((c) => c.id === 'exp.recent');
  ok(rc && out.experience.recent.slice(0, 12).every((x, i) => x === recent[i]) && !out.experience.recent.includes(recent[40]) && out.experience.now === r.experience.now && out.experience.running === r.experience.running, 'experience.recent: the newest 12 stay, the rest of experience is as it is');
  const d = cuts.find((c) => c.id === 'recent_downs');
  ok(d && downs.slice(-6).every((x) => out.recent_downs.includes(x)) && !out.recent_downs.includes(downs[0]), 'recent_downs: the last 6 stay');
  const f = cuts.find((c) => c.id === 'exp_field');
  ok(f && out.expedition_observation.startsWith('원정: 원래 부탁 x; 현재 작업 y; 마지막 현장 관측(1,1') && out.expedition_observation.endsWith(EXP_CLOSE) && out.expedition_observation.includes(cutMark(f.n, f.m)), 'the field list of expedition_observation is cut inside the string, head and closing sentences kept');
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
  const a = composeBrief(S, { report: cutReport(baseReport(), {}).report, name: 'Gemini' });
  const rf = baseReport(); rf.recent_failures = [{ skill: '농사', count: 1, reason: '길 없음' }];
  const withFailures = composeBrief(S, { report: rf, name: 'Gemini' });
  ok(!a.varying.includes('- recent_failures:') && !a.brief.includes('- recent_failures:') && withFailures.varying.includes('- recent_failures:') && withFailures.fields.includes('b.f.recent_failures'), 'recent failure description is conditional and varying');
  const rb = baseReport(); rb.trigger = 'back_up'; rb.host_order = null; rb.host_orders_open = []; rb.chat = []; rb.lost_on_down = [{ down: 1, grave: { at: 'tile:1,1' } }]; rb.farm = { plots: 6, ripe: 2, seeds: 'RootSeed 1' };
  const b = composeBrief(S, { report: rb, name: 'Gemini', recall: false });   // a turn without the index and without searches
  ok(a.split && b.split && a.headChars === a.brief.length && a.brief === b.brief && a.varying !== b.varying && a.varying.startsWith('## 이번 보고에 맞춰 붙인 부분\n') && !a.brief.includes('이번 보고에 맞춰 붙인 부분\n'), `plan-cache: the brief (the system prompt) is the same bytes in two different calls (${a.brief.length} chars); only the varying part for the turn differs`);
  // the fixed part is brief.md without the varying chunks, in brief.md's order and spacing (plan-cache)
  { const fx = S.chunks.filter((c) => c.kind === 'always' || c.fixed).map((c) => c.raw).join('\n').trimEnd();
    const order = S.chunks.filter((c) => c.fixed).map((c) => a.brief.indexOf(c.text.split('{{name}}').join('Gemini')));
    ok(a.brief.startsWith(fx.split('{{name}}').join('Gemini')) && order.every((x, i) => x >= 0 && (i === 0 || x > order[i - 1])) && a.brief.includes('- host: 호스트가 월드에 있는지') && /last_answer_rejected[^\n]*\n\n답은 JSON 하나만 쓴다\./.test(a.brief), 'the fixed part: every fixed chunk at its own place, brief.md\'s blank lines kept'); }
  ok(S.fixedIds.length === 29 && S.fixedIds.every((id) => !a.varying.includes(S.chunks.find((c) => c.id === id).text.split('{{name}}').join('Gemini').split('\n')[0])), `no fixed chunk is repeated in the varying part (${S.fixedIds.length} fixed)`);
  ok(a.brief.startsWith('너는 Gemini다.') && !a.brief.includes('{{name}}') && !a.brief.includes('[['), 'the head starts as brief.md does; no marks left');
  ok(a.brief.slice(0, a.headChars).includes('goal.do 전체 목록') && a.brief.slice(0, a.headChars).includes('- 농사(farm):') && a.brief.slice(0, a.headChars).includes('위 goal.do 설명에 상세 사용법이 없는 행동은, 그 행동의 조건이 이번 보고에 있을 때') && a.brief.includes('보고 차례 맨 앞의 "이번 보고에 맞춰 붙인 부분"'), 'the one-line list of every goal.do is in the fixed head, and the head says where the varying part is');
  const doLines = a.brief.slice(0, a.headChars).split('\n').filter((l) => /^- .+\([a-z_·]+\): /.test(l));
  ok(doLines.length === 15 && doLines.every((l) => l.split(' · ').length === 3 && l.includes(' · 얻는 것: ') && l.includes(' · 필요한 것: ')), 'every line of the list has the same three parts (하는 일 · 얻는 것 · 필요한 것)', String(doLines.length));
  ok(a.dropped.includes('b.do.farm') && a.dropped.includes('b.do.grave') && a.dropped.includes('b.r.periodic') && !a.brief.includes('  - farm: mode는'), 'host_said, no farm, no grave: the farm, grave and periodic sections are dropped');
  ok(a.sections.includes('b.r.host') && a.sections.includes('b.recall') && a.sections.includes('b.do.craft') && a.sections.includes('b.do.smelt') && a.sections.includes('b.r.inventory'), 'host_said: the host rules, recall, craft, smelt, inventory sections stay');
  ok(b.sections.includes('b.do.grave') && b.sections.includes('b.avoid') && b.sections.includes('b.do.farm') && ['b.do.grave', 'b.avoid', 'b.do.farm'].every((id) => b.varyingIds.includes(id)) && b.varying.includes('  - farm: mode는'), 'back_up with a grave and ripe crops: grave, avoid and farm stay, in the varying part');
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
  // without fixed flags the split is the one before plan-cache: every conditional chunk goes to the varying part
  { const map = JSON.parse(fs.readFileSync(path.join(HERE, '..', 'brief-sections.json'), 'utf8')); for (const c of map.chunks) delete c.fixed;
    const S0 = splitBrief(briefRaw, map), a0 = composeBrief(S0, { report: cutReport(baseReport(), {}).report, name: 'Gemini' });
    ok(S0.ok && !S0.fixedIds.length && a0.varying.includes('  - smelt(') && !a0.brief.includes('  - smelt(') && a0.brief.length < a.brief.length, 'no fixed flag: the conditional chunks all go to the varying part'); }
  const c = composeBrief(S, { report: cutReport(baseReport(), {}).report, name: 'Gemini', ask: ['b.do.farm'] });
  ok(c.sections.includes('b.do.farm') && c.varying.includes('  - farm: mode는'), 'a section the search asks for is carried even when the rule would drop it');
  ok(!dropRules({ trigger: 'periodic', me: { hp: '10/100' } }).has('b.r.lowhp') && [...dropRules({ trigger: 'x' })].every((id) => S.selIds.includes(id)), 'the drop rule names only conditional sections');
  // a changed brief.md
  const moved = splitBrief(briefRaw.replace('- valuable(선택)', '- VALUABLE(선택)'));
  ok(!moved.ok && /valuable/.test(moved.why), 'a start that is not found: the split says so (the selector then sends the whole brief)');
  const grown = splitBrief(briefRaw.replace(/(\r?\n)(  - cook: )/, '$1  - a new line someone added$1$2'));
  ok(grown.ok && grown.notes.length === 1 && grown.chunks.find((x) => x.id === 'b.do.farm').kind === 'always', 'a chunk whose line count changed is carried always', grown.notes.join(' / '));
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
  const run = (r, known = knownAll) => retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r), table });
  // nothing in the bag: the pick opens to bars and wood, the bars open to ore; ore and wood are in a chest
  const R1 = run(baseReport());
  const F1 = R1.facts.join('\n');
  ok(R1.seeds[0].name === 'CopperMiningPick' && R1.seeds[0].from === '지금 목표' && /구리 곡괭이\(CopperMiningPick\) ×1 만들기\(지금 목표; 가방에 지금 0개\).*제작\(craft\).*station:CopperWorkbench@-44,16/.test(F1), 'the running goal\'s item is wanted and its recipe is opened', F1);
  ok(/구리 주괴\(CopperBar\) ×2 \[가방 0\/2, 열어 본 상자에는 없음 → 2개 모자람 · 만드는 법은 아래 줄\]/.test(F1) && /구리 주괴\(CopperBar\) ×2 만들기\(위 재료의 모자란 양\) — 자동 가공\(smelt\).*station:Furnace@-18,38.*구리 광석\(CopperOre\) ×2 \[가방 0\/2, 상자 \(-32,30\)에 22\(열어 본 때 기준\) → 꺼내면 충족\]/.test(F1), 'an unmet material is opened one more step; a material in a chest stops there', F1);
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
  // what the fact lines say about a miss
  const r4 = baseReport(); r4.host_orders_open = []; r4.chests = ['InventoryChest (-47,4) 29칸, 공용 상자: 안을 아직 못 봄'];
  ok(/아는 상자 1개는 모두 안을 아직 못 봄\(아직 모름\)/.test(run(r4).facts.join('\n')) && !/열어 본 상자에는 없음/.test(run(r4).facts.join('\n')), 'the only known chest was never opened: "아직 모름", and not "열어 본 상자에는 없음"');
  const r4b = baseReport(); r4b.host_orders_open = []; r4b.chests = ['InventoryChest (-47,4) 29칸, 공용 상자: 안을 아직 못 봄', 'InventoryChest (-32,30) 20칸: 든 것 Slime 3'];
  ok(/열어 본 상자에는 없음 — 안을 못 본 상자 1개는 아직 모름/.test(run(r4b).facts.join('\n')), 'not in the opened chest while another chest was never opened: both are said');
  const r5 = baseReport(); r5.host_orders_open = []; delete r5.chests;
  ok(/상자 칸이 이번 보고에 없음\(조회하지 않음\)/.test(run(r5).facts.join('\n')), 'no chests field: "조회하지 않음"');
  const r6 = baseReport(); r6.host_orders_open = []; r6.chests = ['InventoryChest (-32,30) 20칸: 든 것 WallDirtBlock 403, Slime 3 외'];
  ok(/이번 입력에서 생략됨/.test(run(r6).facts.join('\n')), 'a chest whose content is cut with "외": "이번 입력에서 생략됨"');
  ok(/얻는 곳은 조회하지 않음/.test(run(r4).facts.join('\n')), 'a material with no recipe: where to get it is "조회하지 않음"');
  // open order <-> the record that closes it, far down the list; an older record of the same item is not linked
  const links = linkOrderRecords(baseReport(), game, [baseReport().host_orders_open[0]]);
  ok(links.some((l) => l.i === 30 && l.numHit && l.done) && !links.some((l) => l.i === 50), 'the order (617 s ago) is linked to the 9-minutes-old record of its item and amount, not to the 67-minutes-old one');
  ok(R1.forced.get('exp.recent')?.has(30) && !/완료 기록|기억 기록/.test(F1), 'that record is kept in the cut list; without the memory graph no fact line says whose work it is', F1);
  const sel = createSelector({ game, briefRaw });
  const s1 = sel.select({ report: baseReport(), view: kg.openView(game, knownAll), name: 'Gemini', hostName: 'Luminous' });
  ok(s1.report.experience.recent.includes(recent[30]) && s1.facts.startsWith(FACTS_HEAD), 'select(): the record line is in the report that is sent; the facts have their head line');
  ok(s1.report.places.some((p) => p.startsWith('station:Furnace@-18,38')) && s1.report.places.some((p) => p.startsWith('station:CopperWorkbench@-44,16')), 'select(): the stations of the opened conditions stay in the cut places list');
  // situations of the bridge table
  const rb = baseReport(); rb.trigger = 'back_up'; rb.host_order = null; rb.host_orders_open = []; rb.lost_on_down = [{ down: 1, grave: { at: 'tile:1,1' } }];
  rb.me.gear = '곡괭이 4자루 중 쓸 수 있는 것 1자루: x';
  rb.recent_downs = [...downs.slice(0, 30), '2026-11-10 09:10:00 (-6.5,-2.1) 적 근처', '2026-11-10 09:40:00 (-5.5,-2.1) 적 근처', '2026-11-10 09:50:00 (-4.5,-2.1) 적 근처'];
  const Rb = run(rb);
  ok(['back_up', 'downs_repeat', 'lost_items', 'tools_scarce'].every((x) => Rb.situations.includes(x)) && ['avoid', 'recover_grave', 'craft'].every((g) => Rb.goals.has(g)), 'bridge table: back_up, repeated downs, a grave, one usable pick -> avoid, recover_grave, craft', Rb.situations.join(','));
  ok(/둘레 6칸 안의 쓰러짐: 마지막 쓰러짐 앞 24시간에 3번/.test(Rb.facts.join('\n')) && Rb.forced.get('recent_downs')?.size === 3, 'repeated downs: a fact line with the count, and those lines kept', Rb.facts.join('\n'));
  // the last answer's goal kind brings its usage section with the next two reports
  const sel2 = createSelector({ game, briefRaw });
  const before = sel2.select({ pk: 'w/m', report: baseReport(), view: null, name: 'Gemini' });
  sel2.note('w/m', { decision: 'set', plan: [{ do: 'farm', mode: 'plant' }, { do: 'give', item: 'Wood' }] });
  const n1 = sel2.select({ pk: 'w/m', report: baseReport(), view: null, name: 'Gemini' }), n2 = sel2.select({ pk: 'w/m', report: baseReport(), view: null, name: 'Gemini' }), n3 = sel2.select({ pk: 'w/m', report: baseReport(), view: null, name: 'Gemini' });
  ok(before.log.dropped.includes('b.do.farm') && n1.log.sections.includes('b.do.farm') && n2.log.sections.includes('b.do.farm') && n3.log.dropped.includes('b.do.farm'), 'an answer with do:farm brings the farm usage with the next two reports, then no longer');
  const rj = baseReport(); rj.last_answer_rejected = '단계 1 farm: mode가 필요함';
  ok(sel2.select({ pk: 'x', report: rj, view: null, name: 'Gemini' }).log.sections.includes('b.do.farm'), 'a goal kind named in the reject reason brings its usage section');
  // the host's name
  ok(s1.report.host.name === 'Luminous' && s1.log.host_name && same(Object.keys(s1.report.host), ['in_world', 'distance', 'name']), 'the host name the bridge knows goes into host');
  const rn = baseReport(); rn.chat = [];
  ok(!('name' in sel.select({ report: rn, view: null, name: 'Gemini' }).report.host) && sel.select({ report: baseReport(), view: null, name: 'Gemini' }).report.host.name === 'Luminous', 'no name known: nothing added; else the name of the chat line marked host');
  // the log of one call
  const lg = s1.log;
  ok(lg.on === true && lg.report_chars > lg.sent_chars && lg.cuts.some((c) => c.list === 'places' && c.n === 205 && c.m < 205) && Array.isArray(lg.sections) && lg.facts === s1.facts.split('\n').length - 1 && typeof lg.ms === 'number', 'the log: chars before and after, N/M per cut list, sections, fact lines, ms', JSON.stringify(lg).slice(0, 300));
}

// ---------------------------------------------------------------- 4. plan(): off = the same bytes; an exception = everything
console.log('plan(): off, on, exception');
{
  const MEMBERS = { gemini: { cli: 'agy', name: 'Gemini' } };
  const T = fs.mkdtempSync(path.join(os.tmpdir(), 'bridge-select-'));
  const seen = [], logs = [], dumps = [];
  const fake = async (member, brief, turn) => { seen.push({ brief, turn }); return { ok: true, text: JSON.stringify({ decision: 'hold', why: 'w' }), ms: 20, detail: '', usage: { input: 5, output: 1 } }; };
  const mk = (selector) => createPlan({ MEMBERS, cfg: { prefetchTtlMin: 30, aiPlayers: T, memoryIndex: true, recall: true, recallBudget: {} }, SEATS: {}, VIA_CLI: {}, FAKE_CHAT: fake, adapters: null, game: null,
    briefFor: (m) => fullBrief(MEMBERS[m].name), busy: new Set(), preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true, skip: false, maxPct: 1 }) }, log: (o) => logs.push(o), recallLog: () => {},
    lat: { gemini: [] }, p90Sec: () => 10, DEADLINE_SEC: 120, selector, promptDump: (o) => dumps.push(o) });
  const body = () => ({ member: 'gemini', world: 'not-a-world', report_id: 11, goal_rev: 2, report: baseReport() });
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
    await plan({ ...body(), report_id: 12, report: r2 });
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
  const child = spawn(process.execPath, [path.join(HERE, '..', 'bridge.mjs')], { env: { ...process.env, AI_BRIDGE_PORT: String(PORT), AI_BRIDGE_CONFIG: path.join(T, 'config.json'), AI_BRIDGE_FAKE_CHAT: path.join(T, 'fake.mjs'), MEM_FRONT: '0', AI_BRIDGE_MEMBERS: 'gemini', AI_BRIDGE_LOGS: LOGS }, stdio: ['ignore', 'pipe', 'pipe'] });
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
