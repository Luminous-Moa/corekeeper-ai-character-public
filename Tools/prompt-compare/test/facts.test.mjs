// facts.test.mjs — the fact finders on made-up prompts of the three judged conflict kinds of design 5-1 (M-a the frozen gear
// alert, M-b one ended job on two clocks, M-c the chest list and the chest ids), the lead's answer example left out, pair():
// coverage and the value net; metrics' kind matching.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parsePrompt, measure, pair, xyOf, classifyExecEvent, summarizeEvents8b } from '../facts.mjs';
import { kindOf, loadKinds } from '../metrics.mjs';
import { makePrompt } from './test-inputs.mjs';

const prompt = (report, opts = {}) => makePrompt(report, { ...opts, tail: '답은 JSON 하나만.\n' });
const kinds = loadKinds();
const conflicts = (d) => { const m = measure(d); return Object.entries(m).filter(([k]) => k !== '__overlaps').flatMap(([f, ks]) => ks.filter((k) => k.conflict).map((k) => ({ f, key: k.key, kind: kindOf(f, k, kinds) }))); };

const MA = { me: { gear: '곡괭이 1자루: WoodMiningPick[슬롯 0, 손] 닳음(내구도 18/최대 88)', hand: 'WoodMiningPick — 닳음(내구도 18/88)' }, gear_alert: 'WoodMiningPick[슬롯 0] 곧 부서짐(내구도 26/88)' };
const MB = { last_ended: { text: '상자에서 꺼내기 CopperOre 22개', ago_s: 109 }, experience: { recent: ['방금 take:CopperOre×22(완료, 0분)', '5분 전 gather:Wood×5(완료)'] } };
const MC = { chests: ['InventoryChest (3,4) 2.0칸: CopperOre 5'], inventory_actions: { chest_ids: [{ id: 'chest:3,4', desc: 'InventoryChest, 안 열어 봄' }] } };

test('M-a: the frozen gear alert and the gear line of one item@slot conflict, kind M-a', () => {
  const c = conflicts(parsePrompt(prompt(MA)));
  assert.deepEqual(c, [{ f: 'gear.durability', key: 'WoodMiningPick@0', kind: 'M-a' }]);
});
test('M-b: last_ended 109 s and the same job\'s recent line "방금" (< 90 s) conflict, kind M-b; 89 s does not', () => {
  assert.deepEqual(conflicts(parsePrompt(prompt(MB))), [{ f: 'ended.when', key: 'take:CopperOre:22', kind: 'M-b' }]);
  assert.deepEqual(conflicts(parsePrompt(prompt({ ...MB, last_ended: { ...MB.last_ended, ago_s: 89 } }))), []);
});
test('M-c: the chest list knows the inside, the chest ids say not opened, kind M-c', () => {
  assert.deepEqual(conflicts(parsePrompt(prompt(MC))), [{ f: 'chest.seen', key: '3,4', kind: 'M-c' }]);
});
test('the lead\'s answer example is not a fact; a lead line that is one is', () => {
  const ex = '답 예: {"do":"maintain","note":"WoodMiningPick[슬롯 0] 내구도 1/88"}';
  const m = measure(parsePrompt(prompt(MA, { lead: ex })));
  assert.ok(!m['gear.durability'][0].places.includes('lead'));
  const m2 = measure(parsePrompt(prompt(MA, { lead: '지금 WoodMiningPick[슬롯 0] 내구도 18/88' })));
  assert.ok(m2['gear.durability'][0].places.includes('lead'));
  assert.equal(m['gear.durability'][0].n, 3, 'me.gear, me.hand, gear_alert: three places, (a) counts n-1 = 2');
});
test('pair: an old (fact, key) the new prompt lacks is lost; the new prompt saying a value where no finder looks is caught', () => {
  const oldD = parsePrompt(prompt(MA));
  const newD = parsePrompt(prompt({ me: { gear: '곡괭이 1자루' }, alerts: '곡괭이 26/88' }));
  const p = pair(oldD, newD);
  assert.ok(p.lost.includes('gear.durability/WoodMiningPick@0'));
  assert.ok(p.net.some((x) => x.fact === 'gear.durability' && x.text === '26/88' && x.new === 1 && x.old === 0), JSON.stringify(p.net));
  const same = pair(oldD, parsePrompt(prompt(MA)));
  assert.deepEqual(same, { lost: [], net: [] });
});
test('(b3): goal age and run age in one prompt', () => {
  const m = measure(parsePrompt(prompt({ goal_now: { text: '구리 광석(CopperOre) 5개 모으기', for_s: 40 }, experience: { running: 'gather:CopperOre×5(12초째)' } })));
  assert.deepEqual(m.__overlaps, ['목표 나이(실제)·실행 나이(play)']);
});

test('down.last: a world position with decimals, negative or not, is read as its game tile (round half to even)', () => {
  const r = { recent_downs: ['2026-12-03 12:03:25 (3.1,-11.3) 원인 모름 — 한 번에 피해 124'], lost_on_down: [{ down: 1, fell_at: 'tile:3,-11' }] };
  assert.deepEqual(conflicts(parsePrompt(prompt(r))), [], 'the same tile in both: no conflict');
  const m = measure(parsePrompt(prompt({ ...r, recent_downs: ['2026-12-03 12:03:25 (3.4,-10.9) 원인 모름'] })));
  assert.deepEqual(m['down.last'][0].list.map((o) => o.value), ['3,-11', '3,-11']);
  assert.equal(xyOf('(-2.5,-0.5)'), '-2,0'); assert.equal(xyOf('(1.5,2.5)'), '2,2'); assert.equal(xyOf('chest:12,-4'), '12,-4');
  assert.deepEqual(conflicts(parsePrompt(prompt({ ...r, recent_downs: ['2026-12-03 12:03:25 (8.2,-11.3) 원인 모름'] }))), [{ f: 'down.last', key: 'last', kind: null }], 'another tile is still a conflict');
});

// every AIGoalText.Format form and the step command form read as do:item:count; a job of another kind with the
// same item is another job (the false pair of 1판 M-b: store WoodSword / maintain WoodSword)
test('goal forms: do:item:count for every Format form and the command form', () => {
  const k = (t) => measure(parsePrompt(prompt({ goal: { text: t, now: true }, goal_now: { text: t } })))['goal.current'][0]?.list[0]?.value;
  const want = {
    '구리 광석(CopperOre) 5개 모으기': 'gather:CopperOre:5', '구리 투구(CopperHelm) 1개 만들기': 'craft:CopperHelm:1',
    '상자에서 꺼내기 Wood 4개 · base': 'take:Wood:4', '착용·교체 WitchDoctorBreastArmor 1개 · 물품 칸 19': 'equip:WitchDoctorBreastArmor:1',
    '손에 들기 CopperSword 1개': 'hold:CopperSword:1', '기지 상자에 보관': 'store::', '기지 상자에 Wood 보관 20개 chest:3,-4': 'store:Wood:20',
    '기지 상자에 CopperOre 보관(가방에 5개 남김) chest:3,-4': 'store:CopperOre:', '탐험': 'explore::', '호스트 따라가기': 'follow::', '기지로 돌아가기': 'home::',
    'tile:3,-4(으)로 가기': 'goto::', '내 무덤 열기 — tile:3,-4(가서 휘둘러 맞힘)': 'grave::', 'CopperAnvil을(를) base에 놓기': 'place:CopperAnvil:',
    '장비 정비 repair 1회 · item=WoodSword · slot=3': 'maintain:WoodSword:', '자동 가공 넣기 — station:Furnace@3,4에 CopperBar 2개분 재료 넣기(가공은 시설이 함; 꺼내기는 따로)': 'smelt:CopperBar:2',
    '밭 가꾸기(일구기·심기·물 주기·거두기) · item=HeartBerrySeed': 'farm:HeartBerrySeed:', '요리하기(솥에 재료 넣기·다 된 요리 꺼내기)': 'cook::',
    'gather Wood 1': 'gather:Wood:1', 'store CopperOre base': 'store:CopperOre:', 'home': 'home::', 'equip WitchDoctorBreastArmor slot=19': 'equip:WitchDoctorBreastArmor:',
  };
  for (const [t, v] of Object.entries(want)) assert.equal(k(t), v, t);
});
test('ended.when: another kind with the same item is not the same job; the ended goal counts as a place; a date line is read', () => {
  const r = { last_ended: { text: '기지 상자에 WoodSword 보관 1개 chest:1,2', ago_s: 300 }, experience: { recent: ['방금 maintain:WoodSword(LLM) → 완료, 3초'] } };
  assert.deepEqual(conflicts(parsePrompt(prompt(r))), [], 'store WoodSword / maintain WoodSword: two jobs, no pair');
  const g = { goal: { text: 'gather Wood 1', ago_s: 0 }, experience: { recent: ['11/29 15:02 gather:Wood×1(LLM) → 완료, 3초'] } };
  const m = measure(parsePrompt(prompt(g)));
  assert.deepEqual(m['ended.when'].map((x) => x.places), [['goal']], 'the ended goal is a place; a date line has no ago to set against');
  assert.deepEqual(m.__overlaps, [], 'goal gather Wood 1 and recent[0] gather:Wood×1: the same job');
});
test('ended.which: the outcome word of why_ended and of the job\'s experience line', () => {
  const r = { last_ended: { text: 'gather Wood 1', ago_s: 3 }, why_ended: '막힘 · 방금 — 나무가 안 보임', experience: { recent: ['방금 gather:Wood×1(LLM) → 완료, 3초'] } };
  assert.deepEqual(conflicts(parsePrompt(prompt(r))), [{ f: 'ended.which', key: 'gather:Wood:1', kind: 'M-d' }]);
  assert.deepEqual(conflicts(parsePrompt(prompt({ ...r, why_ended: '완료 · 방금 — 다 모음' }))), []);
});
test('plan.short: the plan key and the receive-time event line (history) are places of one fact', () => {
  const m = measure(parsePrompt(prompt({ plan: { step: 1, of: 2, now: 'craft CopperHelm 1', short: '계획 재료 부족 예상: CopperBar 2 모자람' }, events: ['계획 재료 부족 예상: CopperBar 2 모자람'] })));
  assert.deepEqual(m['plan.short'][0].places, ['plan.short', 'events']);
});

// the outcome word trimmed the same way on both sides, pair() by fitting job keys, the
// ended.when line of the same ending, the (b3) pair 'another job or another ending of the same job', the forms the review missed
test('ended.which: words with what follows them are the same word on both sides (no conflict)', () => {
  for (const [why, exp] of [['내려놓음(hold)', '내려놓음(hold)'], ['완료(위쪽이 끝냄)', '완료'], ['막힘(된 칸 3/9)', '막힘(모을 곳 못 찾음)'], ['빈손 꺼내기(완료 아님)', '빈손 꺼내기'], ['완료', '완료 24/10']]) {
    const r = { last_ended: { text: 'gather Wood 10', ago_s: 3 }, why_ended: `${why} · 방금 — 까닭`, experience: { recent: [`방금 gather:Wood×10(LLM) → ${exp}, 3초`] } };
    assert.deepEqual(conflicts(parsePrompt(prompt(r))), [], `${why} / ${exp}`);
  }
});
test('pair: a goal-form job key is covered by the step-form key that fits it (equip 1개 / no count, place N=1, farm count)', () => {
  for (const [a, b] of [['착용·교체 WitchDoctorBreastArmor 1개 · 물품 칸 19', 'equip WitchDoctorBreastArmor slot=19'], ['CopperAnvil을(를) base에 놓기', 'place CopperAnvil 1 base'], ['밭 가꾸기(일구기·심기·물 주기·거두기) · count=5', 'farm count=5']]) {
    const p = pair(parsePrompt(prompt({ last_ended: { text: a, ago_s: 3 } })), parsePrompt(prompt({ last_ended: { text: b, ago_s: 3 } })));
    assert.deepEqual(p.lost, [], `${a} -> ${b}`);
  }
});
test('ended.when: the line of the same ending (why_ended\'s word) is set against the ended one, not an older line of the job', () => {
  const r = { goal: { text: 'store CopperOre (미룸)', ago_s: 0 }, why_ended: '완료 · 방금 — 미룸', experience: { recent: ['방금 gather:CopperOre×2(LLM) → 완료, 72초', '5분 전 store:CopperOre(LLM) → 막힘(넣을 곳 없음), 0초', '방금 store:CopperOre(LLM) → 완료, 1초'] } };
  assert.deepEqual(conflicts(parsePrompt(prompt(r))), []);
});
test('(b3): the same job with another ending in recent[0] counts; the same ending does not', () => {
  const b3 = (r) => measure(parsePrompt(prompt(r))).__overlaps.filter((x) => x.startsWith('마지막 끝남'));
  const r = { goal: { text: '밭 가꾸기(일구기·심기·물 주기·거두기)', ago_s: 819 }, why_ended: '완료 · 14분 전 — 밭 일 끝', experience: { recent: ['2분 전 farm(LLM) → 내려놓음(hold), 4분'] } };
  assert.equal(b3(r).length, 1);
  assert.equal(b3({ ...r, goal: { ...r.goal, ago_s: 120 }, why_ended: '내려놓음(hold) · 2분 전 — hold' }).length, 0);
});
test('forms: running goal without text; ground pick-up, unequip, drop, give, smelt take, place N개, farm count, maintain with no mode, runKey forms', () => {
  const k = (t) => measure(parsePrompt(prompt({ goal: { text: t, now: true }, goal_now: { text: t } })))['goal.current'][0]?.list[0]?.value;
  const want = {
    '바닥에 남은 내 물건 줍기 — tile:3,-4(그 칸에 가서 서서 자동 줍기를 기다림)': 'grave::', '착용 해제 CopperHelm 1개 · 물품 칸 2': 'unequip:CopperHelm:1',
    '바닥에 내려놓기 Wood 3개': 'drop:Wood:3', '건네기 Wood 2개': 'give:Wood:2', '자동 가공 꺼내기 — station:Furnace@1,2에서 CopperBar 4개 꺼내기(기지 공용; 덜 됐으면 곁에서 기다림)': 'smelt:CopperBar:4',
    '자동 가공 꺼내기 — 에서 결과물 나온 것과 가공 중인 것 전부 꺼내기(기지 공용)': 'smelt::', 'CopperAnvil을(를) base에 놓기 3개': 'place:CopperAnvil:3',
    '밭 가꾸기(일구기·심기·물 주기·거두기) · count=5': 'farm::5', '장비 정비  1회 · item=WoodSword': 'maintain:WoodSword:',
  };
  for (const [t, v] of Object.entries(want)) assert.equal(k(t), v, t);
  const m = measure(parsePrompt(prompt({ goal: { now: true }, goal_now: { text: '탐험' }, experience: { running: 'cook×3(12초째)' } })));
  assert.deepEqual(m['goal.current'][0].list.map((o) => [o.place, o.value]), [['goal_now.text', 'explore::'], ['experience.running', 'cook::3']]);
  const m2 = measure(parsePrompt(prompt({ goal_now: { text: '구리 투구(CopperHelm) 1개 만들기' }, experience: { running: 'craft:CopperHelm(5초째)' } })));
  assert.equal(m2['goal.current'][0].list.find((o) => o.place === 'experience.running')?.value, 'craft:CopperHelm:');
  const m3 = measure(parsePrompt(prompt({ experience: { running: 'store:CopperOre(LLM)' } })));
  assert.equal(m3['goal.current'][0].list.find((o) => o.place === 'experience.running')?.value, 'store:CopperOre:');
});

// pair() covers by the same item (a blank item covers no named one); a real M-b (the same outcome word, another time)
test('pair: store:: does not cover store:Wood:16 (a blank item fits only a blank item)', () => {
  const p = pair(parsePrompt(prompt({ last_ended: { text: '기지 상자에 Wood 보관 16개 chest:1,2', ago_s: 3 } })), parsePrompt(prompt({ last_ended: { text: '기지 상자에 보관', ago_s: 3 } })));
  assert.ok(p.lost.includes('ended.when/store:Wood:16'), JSON.stringify(p.lost));
});
test('ended.when: why_ended with the same outcome word and another time is a real M-b', () => {
  const r = { last_ended: { text: 'gather Wood 10', ago_s: 420 }, why_ended: '완료 · 7분 전 — 다 모음', experience: { recent: ['방금 gather:Wood×10(LLM) → 완료, 3초'] } };
  assert.deepEqual(conflicts(parsePrompt(prompt(r))), [{ f: 'ended.when', key: 'gather:Wood:10', kind: 'M-b' }]);
});

test('ended.when / ended.which: experience.recent lines count as history so pair() has no false loss; bare keys do not fall back across outcomes', () => {
  const oldP = parsePrompt(prompt({ last_ended: { text: 'gather Wood 5', ago_s: 60 }, why_ended: '완료 · 1분 전 — 끝', experience: { recent: ['방금 explore(LLM) → 완료, 2초', '1분 전 gather:Wood×5(LLM) → 완료, 5초'] } }));
  const newP = parsePrompt(prompt({ last_ended: { text: 'explore', ago_s: 5 }, why_ended: '완료 · 방금 — 끝', experience: { recent: ['방금 explore(LLM) → 완료, 2초', '1분 전 gather:Wood×5(LLM) → 완료, 5초'] } }));
  assert.deepEqual(pair(oldP, newP).lost, [], 'gather:Wood:5 stays covered by experience.recent[]');
  const bare = { last_ended: { text: 'home', ago_s: 300 }, why_ended: '완료 · 5분 전 — 복귀', experience: { recent: ['방금 home(LLM) → 막힘(길 없음), 1초'] } };
  assert.deepEqual(conflicts(parsePrompt(prompt(bare))), [], 'bare key with whyWord does not pair against a different outcome word');
});

test('cook.ingredients: extracts only bag quantities across legacy, LOD 1, C# fallback, and ignores chest-only/LOD 0', () => {
  const keys = (r) => (measure(parsePrompt(prompt(r)))['cook.ingredients'] || []).map((x) => [x.key, x.list.map((o) => [o.place, o.value])]);
  // Legacy bag-only format
  assert.deepEqual(keys({ me: { bag: { Mushroom: 4, HeartBerry: 2 } }, cook: { ingredients: 'Mushroom 4, HeartBerry 2' } }), [
    ['Mushroom', [['cook.ingredients', '4'], ['me.bag', '4']]],
    ['HeartBerry', [['cook.ingredients', '2'], ['me.bag', '2']]],
  ]);
  // LOD 0 summary -> ignored (no conflict)
  assert.deepEqual(keys({ me: { bag: { HeartBerry: 4 } }, cook: { ingredients: '보유 재료 6종(가방 1·상자 5)' } }), []);
  // New LOD 1 expanded format -> extracts only explicit bag quantities, skips chest-only and outpost-only
  const lod1 = {
    me: { bag: { HeartBerry: 4, Mushroom: 2 } },
    cook: {
      ingredients: 'HeartBerry(가방 4): 음식 +19 / Mushroom(가방 2·상자 56): 음식 +19 / BombPepper(상자 75): 음식 +10 / Carrock(전초기지 tile:10,20 상자 9): 음식 +15 / 외 2종(상자)',
    },
  };
  assert.deepEqual(keys(lod1), [
    ['HeartBerry', [['cook.ingredients', '4'], ['me.bag', '4']]],
    ['Mushroom', [['cook.ingredients', '2'], ['me.bag', '2']]],
  ]);
  assert.deepEqual(conflicts(parsePrompt(prompt(lod1))), []);
  // C# fallback chest-only -> ignored (no false conflict with empty bag)
  assert.deepEqual(conflicts(parsePrompt(prompt({ me: { bag: {} }, cook: { ingredients: '상자: BombPepper 75, Mushroom 56' } }))), []);
  assert.deepEqual(conflicts(parsePrompt(prompt({ me: { bag: {} }, cook: { ingredients: '전초기지 tile:40,-12 상자: Carrock 9' } }))), []);
  // C# fallback combined -> extracts only bag part
  assert.deepEqual(keys({ me: { bag: { Mushroom: 4 } }, cook: { ingredients: '가방: Mushroom 4 / 상자: BombPepper 75, Mushroom 56' } }), [
    ['Mushroom', [['cook.ingredients', '4'], ['me.bag', '4']]],
  ]);
  // Korean display-name reports (with spaces) -> extracts bag quantities and detects M-f mismatches
  const koLod1Ok = {
    me: { bag: { '원기 베리': 4, '금색 원기 베리': 2 } },
    cook: {
      ingredients: '원기 베리(가방 4·상자 56): 음식 +19, 최대 체력 +25 (600초) / 금색 원기 베리(가방 2): 음식 +18 / 폭탄 후추(상자 75): 음식 +10, 이동 속도 +21.0% (60초) / 돌당근(전초기지 tile:10,20 상자 9): 음식 +15 / 외 2종(가방)',
    },
  };
  assert.deepEqual(keys(koLod1Ok), [
    ['원기 베리', [['cook.ingredients', '4'], ['me.bag', '4']]],
    ['금색 원기 베리', [['cook.ingredients', '2'], ['me.bag', '2']]],
  ]);
  assert.deepEqual(conflicts(parsePrompt(prompt(koLod1Ok))), []);
  const koLod1Bad = {
    me: { bag: { '원기 베리': 1 } },
    cook: { ingredients: '원기 베리(가방 4·상자 56): 음식 +19 / 폭탄 후추(상자 75): 음식 +10' },
  };
  assert.deepEqual(conflicts(parsePrompt(prompt(koLod1Bad))), [{ f: 'cook.ingredients', key: '원기 베리', kind: 'M-f' }]);
  const koFallbackBad = {
    me: { bag: { '원기 베리': 1 } },
    cook: { ingredients: '가방: 원기 베리 4 / 상자: 폭탄 후추 75' },
  };
  assert.deepEqual(conflicts(parsePrompt(prompt(koFallbackBad))), [{ f: 'cook.ingredients', key: '원기 베리', kind: 'M-f' }]);
  const koText = measure(parsePrompt(prompt(koLod1Ok)))['cook.ingredients'][0].list[0].text;
  assert.equal(koText, '원기 베리(가방 4·상자 56)');
});

test('gear.durability: broken hand item with "내구도 0/최대 N" is matched', () => {
  const r = { me: { hand: 'CopperMiningPick — 부서짐(내구도 0/최대 90)', gear: '곡괭이 1자루: CopperMiningPick[슬롯 0, 손] 부서짐(내구도 0/최대 90)' } };
  const m = measure(parsePrompt(prompt(r)));
  assert.equal(m['gear.durability'].length, 1);
  assert.deepEqual(m['gear.durability'][0].places.sort(), ['me.gear', 'me.hand']);
  assert.equal(m['gear.durability'][0].conflict, false);
  assert.equal(m['gear.durability'][0].distinct, 1);
});

test('ended.which plan.stopped: pointer and bare hold text are skipped even when words differ; non-pointer mismatch fires M-e even when experience.recent matches why_ended', () => {
  // Pointer with different outcome word ("완료" vs "막힘"): would conflict if pointer filter were removed
  const ptr = { last_ended: { text: 'store base', ago_s: 1 }, why_ended: '완료 · 방금 — 끝', plan: { stopped: { at: 'store base', why: '붙잡힘 — 막힘, 까닭은 why_ended' } } };
  assert.deepEqual(conflicts(parsePrompt(prompt(ptr))), []);
  const bareHold = { last_ended: { text: 'store base', ago_s: 1 }, why_ended: '완료 · 방금 — 끝', plan: { stopped: { at: 'store base', why: '붙잡힘' } } };
  assert.deepEqual(conflicts(parsePrompt(prompt(bareHold))), []);
  const nonPtr = { last_ended: { text: 'store base', ago_s: 1 }, why_ended: '완료 · 방금 — 끝', plan: { stopped: { at: 'store base', why: '붙잡힘 — 막힘(상자 가득)' } } };
  assert.deepEqual(conflicts(parsePrompt(prompt(nonPtr))), [{ f: 'ended.which', key: 'store::', kind: 'M-e' }]);
  // When why_ended and experience.recent agree ("완료") while plan.stopped disagrees ("막힘"), kindOf must classify as M-e (not M-d)
  const agreeRecent = {
    last_ended: { text: 'store base', ago_s: 1 },
    why_ended: '완료 · 방금 — 끝',
    experience: { recent: ['방금 store(LLM) → 완료, 1초'] },
    plan: { stopped: { at: 'store base', why: '붙잡힘 — 막힘(상자 가득)' } },
  };
  assert.deepEqual(conflicts(parsePrompt(prompt(agreeRecent))), [{ f: 'ended.which', key: 'store::', kind: 'M-e' }]);
});

test('smelt.stock and station.known are disjoint; station.known scans only the 5 specified fields and captures off-screen cook.pots', () => {
  const r = {
    smelt_stations: ['station:Furnace@6,-7: 내가 넣은 기록 CopperBar 3개분'],
    smelt_alert: 'station:Furnace@6,-7: 가공 완료',
    plan: { now: 'smelt CopperBar 7 station:SmelterKiln@9,9 mode=take' },
    team: { base: ['Furnace 1개: @6,-7 빔', 'station:CopperWorkbench@1,2'] },
    cook: { pots: '(7,-7) 화면 밖, 29초 전에 봄: CookingPot (7,-7) 비어 있음; CookingPot (1,2) 3.0칸: 비어 있음' },
  };
  const m = measure(parsePrompt(prompt(r)));
  assert.deepEqual(m['smelt.stock'][0].places.sort(), ['smelt_alert', 'smelt_stations']);
  assert.equal(m['smelt.stock'][0].conflict, false);
  const keys = m['station.known'].map((x) => x.key).sort();
  assert.deepEqual(keys, ['CookingPot@1,2', 'CookingPot@7,-7', 'CopperWorkbench@1,2', 'Furnace@6,-7']);
  assert.ok(!keys.includes('SmelterKiln@9,9'), 'plan.now must not be scanned by station.known');
  assert.ok(m['station.known'].every((x) => x.places.every((p) => !p.startsWith('smelt_'))));
});

test('cook.ingredients, host.dist, farm.seeds, farm.water, farm.work, hp.max normal exceptions and mismatches', () => {
  // cook.ingredients
  const cookOk = { cook: { ingredients: 'HeartBerry 4, Mushroom 2' }, me: { bag: { HeartBerry: 4, Mushroom: 2 } } };
  assert.deepEqual(conflicts(parsePrompt(prompt(cookOk))), []);
  const cookNone = { cook: { ingredients: '없음' }, me: { bag: {} } };
  assert.equal(measure(parsePrompt(prompt(cookNone)))['cook.ingredients'].length, 0);
  const cookBad = { cook: { ingredients: 'HeartBerry 4' }, me: { bag: { HeartBerry: 1 } } };
  assert.deepEqual(conflicts(parsePrompt(prompt(cookBad))), [{ f: 'cook.ingredients', key: 'HeartBerry', kind: 'M-f' }]);

  // host.dist: single role=host matches; 2 hosts skips visible_players
  const hostOk = { host: { name: '1', distance: 11 }, visible_players: [{ name: 'Luminous', role: 'host', distance: 11 }] };
  assert.deepEqual(conflicts(parsePrompt(prompt(hostOk))), []);
  const twoHosts = { host: { name: '1', distance: 11 }, visible_players: [{ name: 'A', role: 'host', distance: 5 }, { name: 'B', role: 'host', distance: 12 }] };
  assert.deepEqual(conflicts(parsePrompt(prompt(twoHosts))), []);
  const hostBad = { host: { name: '1', distance: 11 }, visible_players: [{ name: 'Luminous', role: 'host', distance: 7 }] };
  assert.deepEqual(conflicts(parsePrompt(prompt(hostBad))), [{ f: 'host.dist', key: '', kind: 'M-g' }]);

  // farm.seeds
  const seedOk = { farm: { seeds: 'HeartBerrySeed 3' }, me: { bag: { HeartBerrySeed: 3 } } };
  assert.deepEqual(conflicts(parsePrompt(prompt(seedOk))), []);
  const seedBad = { farm: { seeds: 'HeartBerrySeed 3' }, me: { bag: { HeartBerrySeed: 1 } } };
  assert.deepEqual(conflicts(parsePrompt(prompt(seedBad))), [{ f: 'farm.seeds', key: 'HeartBerrySeed', kind: 'M-h' }]);

  // farm.water: slim checks places + places_more.water; non-slim skips places
  const waterSlimOk = { report_slim: true, farm: { water_known: 5 }, places: ['water:1,2', 'water:1,3'], places_more: { water: 3 } };
  assert.deepEqual(conflicts(parsePrompt(prompt(waterSlimOk))), []);
  const waterNonSlim = { report_slim: false, farm: { water_known: 50 }, places: ['water:1,2', 'water:1,3'] };
  assert.deepEqual(conflicts(parsePrompt(prompt(waterNonSlim))), []);
  const waterBad = { report_slim: true, farm: { water_known: 10 }, places: ['water:1,2'], places_more: { water: 2 } };
  assert.deepEqual(conflicts(parsePrompt(prompt(waterBad))), [{ f: 'farm.water', key: '', kind: 'M-i' }]);

  // farm.work: empty <= empty_all not checked; plan active skips empty+growing+ripe <= in_view
  const farmPlanActive = { farm: { plots: 14, in_view: 14, empty: 10, empty_all: 4, growing: 6, dry: 2, ripe: 6, plan: '밭 계획 14칸' } };
  assert.deepEqual(conflicts(parsePrompt(prompt(farmPlanActive))), []);
  const farmNoPlanBad = { farm: { plots: 14, in_view: 14, empty: 10, growing: 6, dry: 2, ripe: 6 } };
  assert.equal(conflicts(parsePrompt(prompt(farmNoPlanBad)))[0]?.f, 'farm.work');
  const farmDryBad = { farm: { plots: 14, in_view: 14, empty: 0, growing: 2, dry: 3, ripe: 0 } };
  assert.equal(conflicts(parsePrompt(prompt(farmDryBad)))[0]?.f, 'farm.work');

  // hp.max
  const hpBad = { me: { hp: '50/100' }, experience: { now: '최대 체력 120' } };
  assert.deepEqual(conflicts(parsePrompt(prompt(hpBad))), [{ f: 'hp.max', key: '', kind: 'M-k' }]);
});

test('stage 8b events.noise & events.obs_allowed: whitelist-based classification catches non-whitelist lines and remaining #11 headers while preserving all 6 whitelist groups', () => {
  // Blocked lines beyond any 5-phrase blacklist (branch/loop/dead-end/2s refresh/life/nav/door)
  const blockedLines = [
    '실행 관측(통로 탐색: 갈래 2개 발견)',
    '실행 관측(통로 탐색: 순환 감지, 방향 전환)',
    '실행 관측(통로 탐색: 막다른 길)',
    '실행 관측(묶음 채집: 대상 1개 남음 (대기 조건 재관측, 현재 실행 2.0초 경과))',
    '실행 관측(요리 · 1접시 꺼내기 결과: 완료)',
    '실행 관측(이동 (3,4): 벽 막힘)',
    '실행 관측(지난 문 (1,2) 닫기: 닫음)',
    '실행 관측([현재 목표 탐험, 목표 세대 2, 실행 5] 파들어가기: 진행 중)',
  ];
  for (const line of blockedLines) {
    assert.equal(classifyExecEvent(line).kind, 'blocked', line);
  }

  // All 6 whitelist groups (AIGoals.cs:588,589,599,624,644; AIGoalFeatures.StallNote; AIExpedition.cs:310)
  const allowedBodies = [
    '목표 조건 관측: 요청 수량 확보 (5/5). 프로그램이 이 단계를 완료함',
    "목표 '구리 광석(CopperOre) 5개 모으기'의 완료 조건을 다시 확인할 수 없음. 가방 합계 4/5",
    "단계 완료 선택을 현재 사실로 재검사함. 목표 '구리 광석(CopperOre) 5개 모으기'.",
    '완료 판정 보류: 추가 확인 필요',
    '목표 진척 후보 없음. 주변에 광석 없음',
    '새 탐색 후보 없음. 경계 없음',
    '따라가기 진행 후보 없음. 지난 실패로 뺀 후보: follow:1',
    '명시 확보 조건으로 추가 몸 입력 보류: 상한 10 도달. 원래 목표는 유지',
    '갈 방법이 없음 — 길 없음',
    '놓을 방법이 없음 — 빈 칸 없음',
    '밭 일을 할 방법이 없음 — 씨앗 없음',
    '요리할 방법이 없음 — 솥 없음',
    '기지로 갈 방법이 없음 — 기지 미설정',
    '넣을 방법이 없음 — 상자 가득',
    '자동 가공 put: 실행할 선택지 없음; 상태 모름; 이번 단계 넣음 0·꺼냄 0',
    '장비 정비: 자기 pending 없음',
    '내 무덤을 열 방법이 없음 — 무덤 안 보임',
    '내 무덤이 열림 — 물건이 가방에 들어오기를 기다림',
    '바닥에 남은 내 물건 (3,-4)에 갈 방법이 없음 — 진행할 후보 없음',
    '본 기지 범위 안에 지금 넣을 수 있는 상자/슬롯이 없음',
    '요청과 일치하는 현재 가방 물품·유효 목적 슬롯이 없음',
  ];
  for (const body of allowedBodies) {
    assert.equal(classifyExecEvent(`실행 관측(${body})`).kind, 'allowed', body);
    assert.equal(classifyExecEvent(`실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] ${body})`).kind, 'allowed_with_head', body);
  }

  // Clean 8b report: 0 noise, > 0 obs_allowed, dup = 0, no conflict
  const cleanRep = {
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(목표 조건 관측: 요청 수량 확보 (5/5))',
      '실행 관측(새 탐색 후보 없음. 경계 없음)',
      '계획 2단계를 모두 끝냄',
    ],
  };
  const mClean = measure(parsePrompt(prompt(cleanRep)));
  assert.deepEqual(mClean['events.noise'], []);
  assert.equal(mClean['events.obs_allowed'].length, 2);
  assert.equal(mClean['events.obs_allowed'].reduce((s, k) => s + k.n - 1, 0), 0);
  assert.deepEqual(summarizeEvents8b(cleanRep), {
    obs_allowed: 2,
    obs_allowed_with_head: 0,
    obs_total_allowed: 2,
    blocked: 0,
    malformed: 0,
    noise: 0,
    other_events: 1,
    preserved_total: 3,
    total_events: 3,
  });

  // Malformed unclosed "실행 관측(" line must be caught as malformed noise (never silently classified as other)
  const malformedLine = '실행 관측(통로 탐색: 갈래 2개';
  assert.equal(classifyExecEvent(malformedLine).kind, 'malformed');
  const mMalformed = measure(parsePrompt(prompt({ events: [malformedLine] })));
  assert.equal(mMalformed['events.noise'].length, 1);
  assert.equal(mMalformed['events.noise'][0].n - 1, 1);
  assert.equal(mMalformed['events.noise'][0].conflict, true);
  assert.equal(summarizeEvents8b({ events: [malformedLine] }).malformed, 1);
  assert.equal(summarizeEvents8b({ events: [malformedLine] }).noise, 1);
  assert.equal(summarizeEvents8b({ events: [malformedLine] }).other_events, 0);

  // 1 blocked line or 1 remaining #11 header triggers events.noise conflict with dup = 1
  const leakBlocked = measure(parsePrompt(prompt({ events: ['실행 관측(통로 탐색: 갈래 2개)'] })));
  assert.equal(leakBlocked['events.noise'].length, 1);
  assert.equal(leakBlocked['events.noise'][0].n - 1, 1);
  assert.equal(leakBlocked['events.noise'][0].conflict, true);

  const leakHead = measure(parsePrompt(prompt({ events: ['실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: 완료)'] })));
  assert.equal(leakHead['events.noise'][0].n - 1, 1);
  assert.equal(leakHead['events.noise'][0].conflict, true);
  assert.equal(leakHead['events.obs_allowed'].length, 1);

  // pair(): #11 header stripping keeps events.obs_allowed covered; deleting allowed obs or non-exec event reports lost
  const oldP = parsePrompt(prompt({
    goal_now: { text: '탐험' },
    events: [
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 2] 통로 탐색: 갈래 2개)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: 완료)',
      '계획 2단계를 모두 끝냄',
    ],
  }));
  const newClean = parsePrompt(prompt({
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(목표 조건 관측: 완료)',
      '계획 2단계를 모두 끝냄',
    ],
  }));
  const pClean = pair(oldP, newClean);
  assert.ok(!pClean.lost.some((l) => l.startsWith('events.obs_allowed/')), JSON.stringify(pClean.lost));
  assert.ok(!pClean.lost.includes('events.line/계획 2단계를 모두 끝냄'), JSON.stringify(pClean.lost));

  const newDroppedAllowed = parsePrompt(prompt({ goal_now: { text: '탐험' }, events: ['계획 2단계를 모두 끝냄'] }));
  assert.ok(pair(oldP, newDroppedAllowed).lost.includes('events.obs_allowed/#0:목표 조건 관측: 완료'));

  const newDroppedOther = parsePrompt(prompt({ goal_now: { text: '탐험' }, events: ['실행 관측(목표 조건 관측: 완료)'] }));
  assert.ok(pair(oldP, newDroppedOther).lost.includes('events.line/계획 2단계를 모두 끝냄'));

  // Duplicate allowed obs loss (2 -> 1) and order swap ([A, B] -> [B, A]) are both caught by pair()
  const oldDup = parsePrompt(prompt({
    goal_now: { text: '탐험' },
    events: [
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 0] 목표 조건 관측: 완료)',
      '실행 관측([현재 목표 탐험, 목표 세대 1, 실행 1] 목표 조건 관측: 완료)',
    ],
  }));
  const newDupLostOne = parsePrompt(prompt({
    goal_now: { text: '탐험' },
    events: ['실행 관측(목표 조건 관측: 완료)'],
  }));
  assert.ok(pair(oldDup, newDupLostOne).lost.includes('events.obs_allowed/#1:목표 조건 관측: 완료'));

  const oldOrdered = parsePrompt(prompt({
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(목표 조건 관측: A)',
      '실행 관측(새 탐색 후보 없음. B)',
    ],
  }));
  const newSwapped = parsePrompt(prompt({
    goal_now: { text: '탐험' },
    events: [
      '실행 관측(새 탐색 후보 없음. B)',
      '실행 관측(목표 조건 관측: A)',
    ],
  }));
  assert.ok(pair(oldOrdered, newSwapped).lost.length >= 2, JSON.stringify(pair(oldOrdered, newSwapped).lost));
});
