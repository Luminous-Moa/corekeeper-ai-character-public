import assert from 'node:assert/strict';
import { createItemNames, gradeMark, normKey } from '../item-names.mjs';
import { DEFAULT_KG, FileStore, MemIndex, loadGame } from '../memstore.mjs';
import { heardLine, evLine } from '../memrender.mjs';
import { openView } from '../../knowledge/kg.mjs';
import { runQueries } from '../memquery.mjs';
import { assemble } from '../assemble.mjs';
import { shape } from '../protocol.mjs';
import { recallLoop } from '../recall-loop.mjs';
import { testItemRecheck } from './item-recheck.mjs';

const game = loadGame(process.env.KG_DATA || DEFAULT_KG);
assert.ok(game, 'KG_DATA must point to the game graph');
const names = createItemNames(game);
const { displayOf, translateText, translateReport, resolveOne, resolvePlaceToken, decodeAnswer, normalizeRecall } = names;
const off = createItemNames(null);
{
  const ground = 'GroundStoneBlock, GroundDirtBlock, GroundTurfBlock, GroundMossBlock';
  const raw = 'Stone LarvaHive Sea Desert Nature Glass ExcavationRock GroundOasisblock GroundPassageBlock GroundExcavationVoidBlock';
  const tile_fails = 'Stone LarvaHive GroundMossBlock plan:Stone';
  const state = translateReport({ state: {
    work: { goal_now: { where: 'plan:Stone' }, goal_ground: {
      ground: ground + ' / ' + raw + ' / 벽 Stone·광석, 벽 Glass, Stone', seed_fit: 'CarrockSeed 미경작 적합 4칸(Stone)', objects: 'WoodenWorkBench',
      note: 'StoneX MyStone Stone_1 GroundMossBlock2 plan:Stone',
    } },
    world: { farm: { tile_fails } },
  } }).state;
  assert.deepEqual(state.work.goal_ground, {
    ground: '돌 바닥, 진흙 바닥, 이끼 바닥, 이끼 덩굴 바닥 / 돌 바닥 애벌레 군집 바닥 해변 모래 바닥 사막 모래 바닥 풀 바닥 유리 바닥 발굴지 암석 바닥 오아시스 바닥 통로 바닥 발굴지 공허 바닥 / 벽 돌·광석, 벽 유리, 돌 바닥',
    seed_fit: '돌당근 씨앗 미경작 적합 4칸(돌 바닥)', objects: '기본 작업대',
    note: 'StoneX MyStone Stone_1 GroundMossBlock2 plan:Stone',
  });
  assert.equal(state.work.goal_now.where, 'plan:Stone');
  assert.equal(state.world.farm.tile_fails, tile_fails);
  assert.equal(translateText('GroundMossBlock Glass'), 'GroundMossBlock 유리 조각');
  assert.equal(resolveOne('이끼 덩굴 바닥').ok, false);
}
assert.equal(off.enabled, false);
assert.equal(off.translateText('Wood'), 'Wood');
assert.equal(off.decodeAnswer({ decision: 'set', goal: { item: '미등록' } }).error, null);
{
  // no game graph: a lock still holds an item with all its variations
  const a = off.decodeAnswer({ decision: 'keep', lock: { 'CookedSoup#v12': true, CookedSoup: 3, Wood: 5 }, valuable: { 'Wood#v2': true } });
  assert.deepEqual(a.answer.lock, { CookedSoup: true, Wood: 5 });
  assert.deepEqual(a.answer.valuable, { 'Wood#v2': true });
  assert.equal(a.drops.length, 1);
  shape(a.answer, [], []);
  assert.deepEqual(a.answer.lock, { CookedSoup: true, Wood: 5 });
  assert.equal(off.decodeAnswer(null).answer, null);
}

{
  // the base facilities' rows show the items' names and keep their numbers; the answer's gone goes on as it is
  const rows = ['f12 IronAnvil — 본 기지 tile:16,-4에서 12분 전 사라짐. 마지막으로 친 이: 적 CavelingBrute. 지금: ChatGPT 가방 1. 그 칸: Furnace가 있음. 놓기를 맡은 멤버: 없음.'];
  const shown = translateReport({ state: { world: { base_gone: rows } } }).state.world.base_gone[0];
  assert.ok(shown.startsWith('f12 ' + displayOf('IronAnvil') + ' — 본 기지 tile:16,-4에서') && shown.includes('ChatGPT 가방 1') && !/IronAnvil|Furnace/.test(shown), shown);
  const a = decodeAnswer({ decision: 'keep', gone: { f12: 'forget' } });
  assert.deepEqual([a.error, a.drops, a.answer.gone], [null, [], { f12: 'forget' }]);
  const spillRow = 'f14 InventoryChest 내용물 — 본 기지 tile:4,-7 상자는 다시 섰으나 안에 있던 것 중 2종이 둘레 바닥에 남음(CopperOre 3·Wood 5). 줍기를 맡은 멤버: 없음.';
  const shownSpill = translateReport({ state: { world: { base_gone: [spillRow] } } }).state.world.base_gone[0];
  assert.ok(shownSpill.startsWith('f14 ' + displayOf('InventoryChest') + ' 내용물 — 본 기지 tile:4,-7')
    && shownSpill.includes(displayOf('CopperOre') + ' 3') && shownSpill.includes(displayOf('Wood') + ' 5')
    && !/InventoryChest|CopperOre|Wood/.test(shownSpill), shownSpill);
  const ap = decodeAnswer({ decision: 'set', goal: { do: 'pickup', where: 'tile:4,-7' } });
  assert.deepEqual([ap.error, ap.drops, ap.answer.goal], [null, [], { do: 'pickup', where: 'tile:4,-7' }]);
}

const oreIds = ['CopperOre', 'TinOre', 'IronOre', 'GoldOre', 'ScarletOre', 'OctarineOre', 'GalaxiteOre', 'SolariteOre', 'PandoriumOre', 'ReluciteOre'];
const oreNames = ['구리 광석', '주석 광석', '철광석', '금광석', '진홍 광석', '팔색석 광석', '갈락사이트 광석', '태양석 광석', '팬더리움 광석', '렐루사이트 광석'];
const memoryLine = ids => '본 땅 120칸, 기억한 광석 55곳(' + ids.map((id, i) => id + ' ' + (10 - i) + '곳').join(', ') + '), 기억한 제작대 7곳';
const memoryOf = (memory, name = 'Luminous') => translateReport({ state: { world: { memory, host: { name } } } }).state.world.memory;
assert.equal(memoryOf(memoryLine(oreIds)), memoryLine(oreNames));
assert.equal(memoryOf(memoryLine(oreIds), 'CopperOre'), memoryLine(['CopperOre', ...oreNames.slice(1)]));
assert.equal(memoryOf('기억한 광석 2곳(UnknownOre 1곳, 987654 1곳)'), '기억한 광석 2곳(UnknownOre 1곳, 987654 1곳)');

const objects = Object.entries(game.nodes).filter(([k]) => k.startsWith('o:')).map(([, n]) => n);
const localized = objects.filter(n => n.ko);
assert.equal(objects.length, 2406);
assert.equal(localized.length, 2047);
const groups = Object.groupBy(localized, n => n.ko);
assert.deepEqual(Object.entries(groups).filter(([, ns]) => ns.length > 1).map(([ko, ns]) => [ko, ns.map(n => n.name)]), [
  ['이끼 블록', ['WallTurfBlock', 'WallMossBlock']],
  ['Invisible Trailer Wall', ['InvisibleTrailerWallThin', 'InvisibleTrailerWallFull']],
]);
const seen = new Map();
for (const { name, ko, koForms = [], alias = [] } of objects) {
  assert.equal(resolveOne(name.toLowerCase()).id, name);
  const display = displayOf(name);
  if (!ko) { assert.equal(display, name); continue; }
  for (const form of [display, ...koForms, ...alias]) {
    const k = normKey(form);
    assert.ok(!seen.has(k) || seen.get(k) === name, form);
    seen.set(k, name);
    assert.equal(resolveOne(form).id, name);
  }
  for (const label of [name, ko, display]) {
    const text = translateText(label + '(' + name + ')');
    assert.equal(text, display);
    assert.equal(translateText(text), text);
  }
}
for (const [word, id] of Object.entries({
  Vit: 'AFDrink1', Rootbear: 'AFDrink2', Skip: 'AFDrink3', 'Kizz Cola': 'AFDrink6', KizzCola: 'AFDrink6',
  '개체 신탁 카드': 'OracleCardCore', '“개체”\u0001신탁 카드': 'OracleCardCore', '기본 작업대': 'WoodenWorkBench',
  '이끼 블록(이끼)': 'WallMossBlock', '이끼 블록(토양)': 'WallTurfBlock',
  'Invisible Trailer Wall(얇음)': 'InvisibleTrailerWallThin', 'Invisible Trailer Wall(두꺼움)': 'InvisibleTrailerWallFull',
  NewPatch: 'NewPatch', BossLarva: 'BossLarva', '구리광석#v3': 'CopperOre#v3',
})) assert.equal(resolveOne(word).id, id);
for (const word of ['이끼 블록', 'Invisible Trailer Wall', 'InvisibleTrailerWall']) assert.equal(resolveOne(word).reason, 'ambiguous');
assert.equal(resolveOne('없는물건').reason, 'unknown');
for (const [src, expected] of [
  ['o:3009 버섯인간(MushroomEnemy)', 'o:3009 버섯인간'],
  ['월드에 분해 및 수리 작업대(SalvageAndRepairStation)', '월드에 분해 및 수리 작업대'],
  ['"개체" 신탁 카드(OracleCardCore)', '"개체" 신탁 카드'],
  ['곰팡이 매미(낫)(MoldCicada)', '곰팡이 매미(낫)'],
  ['이끼 블록(WallTurfBlock)', '이끼 블록(토양)'],
  ['ScrapPart 없음', '폐품 조각 없음'],
  ['공용 상자 chest:1,2에서 ScrapPart 꺼내기 실패', '공용 상자 chest:1,2에서 폐품 조각 꺼내기 실패'],
  ['폐품 조각(ScrapPart)과 CopperHelm(CopperHelm)', '폐품 조각과 구리 투구'],
  ['슬라임(Slime) Larva(Larva)', '슬라임 애벌레'],
  ['store:Slime IronOre 3·Slime 2 Slime 0/5', 'store:슬라임 철광석 3·슬라임 2 슬라임 0/5'],
  ['second=Larva craft Slime Slime x3 Slime:2 → Slime Slime[슬롯', 'second=애벌레 craft 슬라임 슬라임 x3 슬라임:2 → 슬라임 슬라임[슬롯'],
  ['TinWorkbench 배치 대기·가방', '주석 작업대 배치 대기·가방'],
  ['TinWorkbench×2 배치 대기·가방', '주석 작업대×2 배치 대기·가방'],
  ['InventoryChest 배치 대기·가방(참고·자동 제외 안 함)', '상자 배치 대기·가방(참고·자동 제외 안 함)'],
  ['InventoryChest×2 배치 대기·가방(참고·자동 제외 안 함)', '상자×2 배치 대기·가방(참고·자동 제외 안 함)'],
]) assert.equal(translateText(src), expected);
assert.equal(
  translateReport({ state: { world: { team: { members: [{ name: 'Grok', builds: 'TinWorkbench×2 배치 대기·가방 · InventoryChest 배치 대기·가방(참고·자동 제외 안 함)' }] } } } }).state.world.team.members[0].builds,
  '주석 작업대×2 배치 대기·가방 · 상자 배치 대기·가방(참고·자동 제외 안 함)',
);
const area = 'area:Slime 2 p:Bed 지대)·Slime Slime에서, Slime; 마지막 쓰러짐 Larva · 마지막';
assert.equal(translateText(area), area);
assert.equal(translateText('Bed "CopperOre" Wood', { protectedNames: ['Bed'] }), 'Bed "CopperOre" 나무');
assert.equal(translateText('CopperOre "Wood"'), '구리 광석 "Wood"');
const nested = '호스트의 말 "내가 "Wood" 가져올게" — 그때 답하기 전';
assert.equal(translateText(nested), nested);
assert.equal(translateText(nested + ' 그 답의 계획 "craft Wood"'), nested + ' 그 답의 계획 "craft 나무"');
assert.equal(translateText('건 목표 "craft Wood" 모드가 본 까닭 "CopperOre"'), '건 목표 "craft 나무" 모드가 본 까닭 "구리 광석"');
const index = new MemIndex(import.meta.dirname, game);
index.seeHost('하늘빛');
const ctx = { store: new FileStore(index), member: 'claude', game, play: 60,
  view: openView(game, { seenId: objects.map(n => n.id) }) };
const h = { id: 'c0ffee01.4', text: '이거 "CopperOre" 말고', from: '동료', toNames: [], to: [] };
const heard = { h, play: 30 };
for (const line of [
  heardLine(ctx, heard),
  heardLine(ctx, { ...heard, h: { ...h, host: true, tile: [2, 3] }, toMe: true }),
  heardLine(ctx, { ...heard, h: { ...h, notice: true, tile: [2, 3], toNames: ['동료'] } }),
  evLine(ctx, { kind: 'problem', id: 4, play: 30, text: h.text }),
]) {
  assert.ok(line.includes(h.text));
  assert.equal(translateText(line), line);
}

const speech = { who: 'Bed', text: 'Wood CopperOre', to: ['Wood'] };
const report = {
  state: {
    world: {
      host: { name: 'Bed' }, visible_players: [{ name: 'Wood', doing: 'CopperOre' }],
      team: { members: [{ name: 'Furnace' }] }, farm: { hoe: 'Slime' },
      base: { plan_prefs: [{ id: 'p1', text: 'Wood와 CopperOre 창고는 북쪽, HeartBerrySeed 많이 심기' }] },
      can_do: { craft: { Slime: 1 }, gather: ['Slime'], smelt: { 'station:Furnace@1,2': 1 } },
    },
    work: { host_orders: [{ text: 'Wood', note: 'CopperOre' }], avoid: [{ why: 'CopperOre' }], extra: [{ why: 'CopperOre' }] },
    body: { me: { bag: { Slime: 2, Wood: 1 } }, open_requests: [{ reply: 'CopperOre' }], lost_on_down: [{ items: { Larva: 1 }, picked_by: [{ who: 'Claude', items: { Larva: 2, CopperOre: 5 } }, { who: 'Wood', items: { TinOre: 3 } }] }],
      inventory_actions: { chest_ids: [{ desc: 'Slime' }], bag_slots: [{ item: 'Slime' }] } },
  },
  timeline: [{ kind: 'chat', ...speech }, { kind: 'my_decision', why: 'CopperOre' }, { ended_counts: { item: 'Slime' } }],
  recent: { chat: [speech], ended: [{ item: 'Slime' }] },
};
// a name written back with the grade a list shows after it is the name alone; 푸딩(희귀) is a name of its own
{
  const eye = game.nodes[game.byName.get('SlimeBossCrystal')], about = target => normalizeRecall([{ q: 'about', target }])[0].target;
  assert.equal(gradeMark(eye), ' (전설)');
  assert.equal(gradeMark(game.nodes[game.byName.get('Wood')]), '');
  for (const name of ['글러치 눈', 'SlimeBossCrystal']) assert.equal(about(name + ' (전설)'), 'SlimeBossCrystal');
  assert.equal(about('글러치 눈(SlimeBossCrystal) (전설)'), '글러치 눈(SlimeBossCrystal)');
  for (const name of ['푸딩(희귀)', '푸딩(희귀) (희귀)']) assert.equal(about(name), 'CookedPuddingRare');
  assert.deepEqual(normalizeRecall([{ q: 'find', text: '글러치 눈 (전설)' }, { q: 'find', text: '푸딩(희귀)' }, { q: 'find', text: '전설' }]).map(q => q.text),
    ['글러치 눈', '푸딩(희귀)', '전설']);
  assert.equal(resolveOne('글러치 눈 (전설)').id, 'SlimeBossCrystal');
}
const original = structuredClone(report);
const shown = translateReport(report);
assert.deepEqual(report, original);
assert.deepEqual(shown.state.work, report.state.work);
const extra = ['Slime', 'Larva'].map(item => ({ item, count: 2, why: 'Wood' }));
assert.deepEqual(translateReport({ state: { work: { extra } } }).state.work.extra,
  [{ item: '슬라임', count: 2, why: 'Wood' }, { item: '애벌레', count: 2, why: 'Wood' }]);
assert.deepEqual(shown.timeline.slice(0, 2), report.timeline.slice(0, 2));
assert.deepEqual(shown.recent.chat, [speech]);
assert.deepEqual(shown.state.body.open_requests, report.state.body.open_requests);
const { body, world } = shown.state;
assert.deepEqual(world.host, report.state.world.host);
assert.deepEqual(world.team, report.state.world.team);
assert.deepEqual(world.base, report.state.world.base);
assert.deepEqual(world.visible_players, [{ name: 'Wood', doing: '구리 광석' }]);
assert.deepEqual(body.me.bag, { 슬라임: 2, 나무: 1 });
assert.deepEqual(body.lost_on_down[0].items, { 애벌레: 1 });
assert.deepEqual(body.lost_on_down[0].picked_by, [
  { who: 'Claude', items: { 애벌레: 2, '구리 광석': 5 } },
  { who: 'Wood', items: { '주석 광석': 3 } },
]);
assert.deepEqual(world.can_do, { craft: { 슬라임: 1 }, gather: ['슬라임'], smelt: { 'station:용광로@1,2': 1 } });
// Structured craft_short translates every item ID including biome-clash IDs like Slime while general biome prose stays protected
{
  const craftShown = translateReport({
    state: {
      world: {
        can_do: {
          craft: { DistilleryTable: ['Slime: GroundSlime 0/10'] },
          craft_short: { DistilleryTable: ['Slime', 'PoisonSlime'], 손: ['Slime'] },
        },
      },
      work: { note: 'Slime, PoisonSlime' },
    },
  });
  assert.deepEqual(craftShown.state.world.can_do.craft, {
    [displayOf('DistilleryTable')]: [`${displayOf('Slime')}: ${displayOf('GroundSlime')} 0/10`],
  });
  assert.deepEqual(craftShown.state.world.can_do.craft_short, {
    [displayOf('DistilleryTable')]: [displayOf('Slime'), displayOf('PoisonSlime')],
    손: [displayOf('Slime')],
  });
  assert.equal(craftShown.state.work.note, `Slime, ${displayOf('PoisonSlime')}`);
}
// Empty functional gear slot names in equipment stay untranslated lowercase identifiers while worn item IDs translate
{
  const eqShown = translateReport({
    state: {
      body: {
        inventory_actions: {
          equipment: '착용: head[51]=WoodHelm(변형 0, 새것(내구도 45/45), 개수 1) · 빈 칸: chest, legs, necklace, ring1, ring2, offhand, bag, lantern, pouch1, pouch2, pouch3, pouch4, pet. 가방 조작 가능',
        },
      },
    },
  });
  assert.equal(
    eqShown.state.body.inventory_actions.equipment,
    `착용: head[51]=${displayOf('WoodHelm')}(변형 0, 새것(내구도 45/45), 개수 1) · 빈 칸: chest, legs, necklace, ring1, ring2, offhand, bag, lantern, pouch1, pouch2, pouch3, pouch4, pet. 가방 조작 가능`,
  );
}
// Boss reward chest lines translate chest ID while preserving Korean reward status phrases across chests, chest_ids, and places
{
  const bossName = displayOf('ShamanBossChest');
  const bossShown = translateReport({
    state: {
      body: {
        inventory_actions: {
          chest_ids: [
            { id: 'chest:-295,10', desc: 'ShamanBossChest, 처치 보상, 안 열어 봄' },
            { id: 'chest:-294,10', desc: 'ShamanBossChest, 처치 보상' },
          ],
        },
      },
      world: {
        chests: [
          'ShamanBossChest (-295,10) 1칸: 처치 보상, 아직 안 열어 봄',
          'ShamanBossChest (-294,10) 1칸: 처치 보상, 0초 전에 열었을 때 빈 칸 12/20, 든 것 CopperOre 2',
        ],
        places: [
          'chest:ShamanBossChest@-295,10 처치 보상 상자, 1칸, 아직 안 열어 봄, 0초 전에 봄',
          'chest:ShamanBossChest@-294,10 처치 보상 상자, 1칸, 0초 전에 봄',
        ],
      },
    },
  });
  assert.deepEqual(bossShown.state.body.inventory_actions.chest_ids, [
    { id: 'chest:-295,10', desc: `${bossName}, 처치 보상, 안 열어 봄` },
    { id: 'chest:-294,10', desc: `${bossName}, 처치 보상` },
  ]);
  assert.deepEqual(bossShown.state.world.chests, [
    `${bossName} (-295,10) 1칸: 처치 보상, 아직 안 열어 봄`,
    `${bossName} (-294,10) 1칸: 처치 보상, 0초 전에 열었을 때 빈 칸 12/20, 든 것 ${displayOf('CopperOre')} 2`,
  ]);
  assert.deepEqual(bossShown.state.world.places, [
    `chest:${bossName}@-295,10 처치 보상 상자, 1칸, 아직 안 열어 봄, 0초 전에 봄`,
    `chest:${bossName}@-294,10 처치 보상 상자, 1칸, 0초 전에 봄`,
  ]);
}
for (const v of [body.inventory_actions.bag_slots[0].item, body.inventory_actions.chest_ids[0].desc,
  world.farm.hoe, shown.recent.ended[0].item, shown.timeline[2].ended_counts.item]) assert.equal(v, '슬라임');
const quoted = localized.filter(n => n.ko.includes('"'));
assert.equal(quoted.length, 11);
assert.deepEqual(JSON.parse(JSON.stringify(translateReport({ items: quoted.map(n => n.name) }))).items, quoted.map(n => n.ko));

const a = assemble({ body: { report }, brief: '"Wood"', itemNames: names, lasting: 'lasting CopperOre',
  blocks: { front: 'front n:CopperOre', pf: 'pf g:gather:CopperOre', lastjoin: 'lastjoin "CopperOre" CopperOre#v2' },
  resultChain: 'boss:SlimeBoss@1,2', searchNote: 'note CopperOre' });
assert.equal(a.brief, '"나무"');
for (const s of ['lasting CopperOre', 'front n:구리 광석', 'pf g:gather:구리 광석', 'lastjoin "CopperOre" 구리 광석#v2',
  'boss:혐오스러운 덩어리 글러치@1,2', 'note 구리 광석']) assert.ok(a.turn.includes(s), s);
assert.equal(a.turnBody.report, report);
assert.equal(a.facts, 'boss:SlimeBoss@1,2');
assert.ok(a.prefetched.includes('n:CopperOre'));

const goal = { do: 'gather', item: '구리 광석', count: 1 };
const invalid = { ...goal, item: '이끼 블록' };
assert.match(decodeAnswer({ decision: 'set', goal: invalid }).error, /토양.*이끼/);
assert.equal(decodeAnswer({ decision: 'keep', goal: invalid }).error, null);
assert.equal(decodeAnswer({ decision: 'set', goal: invalid, plan: [goal] }).error, null);
assert.match(decodeAnswer({ decision: 'set', goal, plan: [invalid] }).error, /plan\[0\]/);
assert.ok(decodeAnswer({ decision: 'set', goal: { ...goal, second: '없는물건' } }).error);
assert.ok(decodeAnswer({ decision: 'set', goal: { ...goal, where: 'ore:구리 광석' } }).error);
for (const prefix of ['station', 'chest', 'pot', 'ore', 'boss']) {
  assert.equal(resolvePlaceToken(' ' + prefix + ': 구리 광석 @-1, +2 ').id, prefix + ':CopperOre@-1,+2');
}
assert.equal(resolvePlaceToken(' station:용광로 ').id, 'station:Furnace');
assert.equal(resolvePlaceToken('Station:용광로@ 3, 0').id, 'station:Furnace@3,0');
assert.equal(resolvePlaceToken('CHEST:3,0').id, 'chest:3,0');
assert.equal(resolvePlaceToken('BOSS:없는물건@ 3,0').ok, false);
assert.equal(resolvePlaceToken(' chest:1,2 ').id, 'chest:1,2');
assert.equal(resolvePlaceToken('station:용광로#v2').ok, false);
const raw = {
  decision: 'set', goal: { ...goal, item: '구리 광석#v1', second: '나무', where: ' station:용광로 ' },
  about: ['\u0085n:\u0085구리 광석\u0085', 'n:CopperOre', 'n:없는물건', 'p:Wood'],
  avoid: [{ at: 'ore:구리 광석@1,2' }, { at: 'boss:없는물건@1,2' }], base: { at: ' station:용광로 ' },
  extra: [invalid, { ...goal, item: '나무#v2' }], valuable: { 나무: true, Wood: false, '구리 광석#v2': true },
  lock: { 없는물건: false, '나무#v2': true }, say: '구리 광석', why: 'Wood',
};
const copy = structuredClone(raw);
const norm = decodeAnswer(raw);
assert.deepEqual(raw, copy);
assert.deepEqual(norm.raw, copy);
assert.equal(norm.drops.length, 5);
assert.equal(norm.error, null);
assert.deepEqual(norm.answer.goal, { ...goal, item: 'CopperOre#v1', second: 'Wood', where: 'station:Furnace' });
assert.deepEqual(norm.answer.about, ['n:CopperOre', 'p:Wood']);
assert.deepEqual(norm.answer.avoid, [{ at: 'ore:CopperOre@1,2' }]);
assert.deepEqual(norm.answer.base, { at: 'station:Furnace' });
assert.deepEqual(norm.answer.valuable, { Wood: true, 'CopperOre#v2': true });
assert.equal(norm.answer.extra[0].item, 'Wood#v2');
assert.deepEqual(norm.answer.lock, { Wood: true });
const drops = [];
delete norm.answer.goal.second;
assert.ok(!shape(norm.answer, [], drops));
assert.ok(!norm.answer.extra && norm.answer.lock.Wood === true && norm.answer.valuable.Wood);
assert.deepEqual(norm.raw, copy);
assert.ok(shape(decodeAnswer({ decision: 'set', goal: { do: 'hunt', item: displayOf('SlimeBoss') + '#v1' } }).answer, [], []));
const hunt = decodeAnswer({ decision: 'set', goal: { do: 'hunt', item: '혐오스러운 덩어리 글러치', where: 'boss:혐오스러운 덩어리 글러치@10,20' } });
assert.equal(hunt.error, null);
assert.deepEqual(hunt.answer.goal, { do: 'hunt', item: 'SlimeBoss', where: 'boss:SlimeBoss@10,20' });
assert.equal(shape(hunt.answer, [], []), null);
const duplicate = decodeAnswer({ decision: 'keep', valuable: { '구리 광석': 1, CopperOre: true, Wood: false, 나무: true },
  lock: { 나무: 10000, Wood: 0, CopperOre: 9999, '구리 광석': false, '구리 광석#v2': 5 } });
assert.equal(duplicate.drops.length, 5);
assert.equal(shape(duplicate.answer, [], []), null);
assert.deepEqual(duplicate.answer.valuable, { CopperOre: true, Wood: false });
assert.deepEqual(duplicate.answer.lock, { Wood: 0, CopperOre: 9999 });
assert.deepEqual(decodeAnswer({ decision: 'keep', lock: { '나무#v1': 3, 'Wood#v2': true } }).answer.lock, { Wood: 3 });
assert.deepEqual(decodeAnswer({ decision: 'keep', base: [{ at: 'ore:없는물건' }], extra: [invalid], about: ['n:없는물건'] }).answer, { decision: 'keep' });

// follow.where excluded from resolvePlaceToken; coop.item reverse-translated with non-fatal per-entry drops; team.coop & timeline coop_event protection
{
  const followTok = decodeAnswer({ decision: 'set', goal: { do: 'follow', where: 'station:없는이름' } });
  assert.equal(followTok.error, null);
  assert.deepEqual(followTok.drops, []);
  assert.equal(followTok.answer.goal.where, 'station:없는이름');
  const followPlan = decodeAnswer({ decision: 'set', plan: [{ do: 'follow', where: 'ore:Wood' }] });
  assert.equal(followPlan.error, null);
  assert.equal(followPlan.answer.plan[0].where, 'ore:Wood');

  // maintain salvage from:"unused" with Korean item reverse-translates item while preserving from:"unused" and count
  const salvageUnusedKo = decodeAnswer({
    decision: 'set',
    goal: { do: 'maintain', mode: 'salvage', from: 'unused', item: displayOf('CopperSword'), count: 3, where: 'station:' + displayOf('SalvageAndRepairStation') + '@-1,-2' },
  });
  assert.equal(salvageUnusedKo.error, null);
  assert.deepEqual(salvageUnusedKo.drops, []);
  assert.deepEqual(salvageUnusedKo.answer.goal, {
    do: 'maintain', mode: 'salvage', from: 'unused', item: 'CopperSword', count: 3, where: 'station:SalvageAndRepairStation@-1,-2',
  });
  assert.equal(shape(salvageUnusedKo.answer, [], []), null);
  const salvageReport = translateReport({
    state: {
      body: {
        maintain_options: ['본 기지 상자의 안 씀 장비 분해 후보: 5개(예상 ScrapPart +15, CopperSword 등) — maintain salvage from:"unused"로 꺼내 분해'],
      },
    },
  });
  assert.equal(
    salvageReport.state.body.maintain_options[0],
    `본 기지 상자의 안 씀 장비 분해 후보: 5개(예상 ${displayOf('ScrapPart')} +15, ${displayOf('CopperSword')} 등) — maintain salvage from:"unused"로 꺼내 분해`,
  );

  const coopSingleOk = decodeAnswer({ decision: 'keep', coop: { op: 'open', kind: 'help', what: '구리 좀', item: '구리 광석', count: 3 } });
  assert.equal(coopSingleOk.error, null);
  assert.deepEqual(coopSingleOk.drops, []);
  assert.equal(coopSingleOk.answer.coop.item, 'CopperOre');

  const coopSingleBad = decodeAnswer({ decision: 'set', goal: { do: 'home' }, coop: { op: 'open', kind: 'help', what: '모호', item: '이끼 블록' } });
  assert.equal(coopSingleBad.error, null);
  assert.equal(coopSingleBad.answer.goal.do, 'home');
  assert.equal(coopSingleBad.answer.coop, undefined);
  assert.equal(coopSingleBad.drops.length, 1);
  assert.match(coopSingleBad.drops[0], /^coop\.item /);

  const coopArr = decodeAnswer({ decision: 'keep', coop: [
    { op: 'open', kind: 'help', what: '나무 부탁', item: '나무', count: 5 },
    { op: 'open', kind: 'help', what: '없는것', item: '없는물건', count: 1 },
  ] });
  assert.equal(coopArr.error, null);
  assert.equal(coopArr.drops.length, 1);
  assert.match(coopArr.drops[0], /^coop\[1\]\.item /);
  assert.deepEqual(coopArr.answer.coop, [{ op: 'open', kind: 'help', what: '나무 부탁', item: 'Wood', count: 5 }]);

  // Non-open coop ops with stray/typo item are untouched by item-names so protocol/board preserve the op (no co-rejection bypass)
  const coopAcceptStray = decodeAnswer({
    decision: 'set',
    goal: { do: 'give', item: '구리 광석', count: 2, where: 'Claude' },
    coop: { op: 'accept', id: 'c1', item: '이끼 블록' },
  });
  assert.equal(coopAcceptStray.error, null);
  assert.deepEqual(coopAcceptStray.drops, []);
  assert.deepEqual(coopAcceptStray.answer.coop, { op: 'accept', id: 'c1', item: '이끼 블록' });
  const acceptShapeDrops = [];
  assert.equal(shape(coopAcceptStray.answer, [], acceptShapeDrops), null);
  assert.deepEqual(coopAcceptStray.answer.coop, [{ op: 'accept', id: 'c1' }]);
  assert.ok(acceptShapeDrops.some(d => d.includes('알 수 없는 칸')));

  const coopArrAcceptStray = decodeAnswer({
    decision: 'keep',
    coop: [
      { op: 'accept', id: 'c2', item: '없는물건' },
      { op: 'open', kind: 'help', what: '구리', item: '구리 광석' },
    ],
  });
  assert.equal(coopArrAcceptStray.error, null);
  assert.deepEqual(coopArrAcceptStray.drops, []);
  assert.deepEqual(coopArrAcceptStray.answer.coop, [
    { op: 'accept', id: 'c2', item: '없는물건' },
    { op: 'open', kind: 'help', what: '구리', item: 'CopperOre' },
  ]);

  const coopNotify = decodeAnswer({
    decision: 'keep',
    coop: { op: 'notify', id: 'c2', note: '구리 광석 챙겨서 북쪽으로 우회하자', to: 'Gemini' },
  });
  assert.equal(coopNotify.error, null);
  assert.deepEqual(coopNotify.drops, []);
  assert.deepEqual(coopNotify.answer.coop, { op: 'notify', id: 'c2', note: '구리 광석 챙겨서 북쪽으로 우회하자', to: 'Gemini' });

  const coopReport = translateReport({
    state: {
      world: {
        team: {
          coop: [{
            id: 'c1', kind: 'help', state: 'open',
            by: 'Wood', what: 'CopperOre 5개 부탁', where: 'ore:CopperOre@1,2',
            item: 'CopperOre', count: 5,
            to: ['Bed', 'Furnace'], partners: ['Bed'],
            responses: [{ who: 'Bed', state: 'propose', note: 'Wood 캐고 갈게', rounds: 1 }],
            progress: [{ who: 'Wood', at: 'tile:1,2', dist: 5, now: 'gather CopperOre 3', next: ['follow Bed'] }],
          }],
        },
      },
    },
    timeline: [
      { kind: 'coop_event', seq: 9, ago_s: 2, id: 'Wood', text: '[c1] Wood가 CopperOre 요청' },
    ],
  });
  const c = coopReport.state.world.team.coop[0];
  assert.equal(c.item, '구리 광석');
  assert.equal(c.by, 'Wood');
  assert.equal(c.what, 'CopperOre 5개 부탁');
  assert.equal(c.where, 'ore:CopperOre@1,2');
  assert.deepEqual(c.to, ['Bed', 'Furnace']);
  assert.deepEqual(c.partners, ['Bed']);
  assert.deepEqual(c.responses, [{ who: 'Bed', state: 'propose', note: 'Wood 캐고 갈게', rounds: 1 }]);
  assert.equal(c.progress[0].who, 'Wood');
  assert.equal(c.progress[0].now, 'gather 구리 광석 3');
  assert.deepEqual(coopReport.timeline[0], { kind: 'coop_event', seq: 9, ago_s: 2, id: 'Wood', text: '[c1] Wood가 CopperOre 요청' });
}

const requests = [
  { q: 'goal', key: 'g:gather:구리 광석' }, { q: 'goal', target: 'take:진흙 블록' },
  { q: 'about', item: 'g:gather:n: 구리 광석#v2' }, { q: 'follow', key: 'n:나무' },
  { q: 'game', op: 'how', id: '이끼 블록(이끼), 구리 광석' }, { q: 'about', target: 'n:구리 광석' },
];
const expected = [
  { q: 'goal', key: 'g:gather:CopperOre' }, { q: 'goal', target: 'take:WallDirtBlock' },
  { q: 'about', item: 'g:gather:CopperOre' }, { q: 'follow', key: 'n:Wood' },
  { q: 'game', op: 'how', id: 'WallMossBlock, CopperOre' }, { q: 'about', target: 'n:CopperOre' },
];
assert.deepEqual(normalizeRecall(requests), expected);
const fixture = createItemNames({ nodes: { 'o:1': { name: 'WallDirtBlock', ko: '흙벽 블록' } } });
assert.deepEqual(fixture.normalizeRecall([{ q: 'goal', target: 'take:흙벽 블록' }]), [expected[1]]);
const untouched = [{ q: 'goal', key: 'explore:dig' }, { q: 'game', op: 'rule', target: '나무' },
  { q: 'find', text: '나무' }, { q: 'about', target: 'p:나무' }, { q: 'follow', id: 'e:42' }];
assert.deepEqual(normalizeRecall(untouched), untouched);
const ordinary = [
  { q: 'game', op: 'find', target: '반지 치명' }, { q: 'game', op: 'uses', target: '구리 풀세트' },
  { q: 'about', target: '하늘빛' }, { q: 'about', target: '잊힌 유적' },
  { q: 'follow', id: 'h:c0ffee01.4' }, { q: 'about', target: 'take:진흙 블록' },
];
const queries = normalizeRecall(ordinary);
assert.deepEqual(queries, [...ordinary.slice(0, 5), { q: 'about', target: 'g:take:WallDirtBlock' }]);
assert.equal(normalizeRecall([{ q: 'follow', id: 'g:gather:구리 광석' }])[0].id, 'g:gather:CopperOre');
for (const q of queries) {
  const context = q.q === 'follow' ? { ...ctx, heard: { list: [heard] } } : ctx;
  const response = runQueries(context, [q]);
  assert.equal(response.log[0].err, null, response.text);
}
for (const target of ['n:이끼 블록', '이끼 블록', 'g:farm:없는물건', 'n:없는물건']) {
  assert.equal(runQueries(ctx, normalizeRecall([{ q: 'about', target }])).log[0].err, 'name');
}
const title = q => JSON.parse(translateText('(1) ' + JSON.stringify(q)).slice(4));
assert.equal(title({ q: 'goal', goal: 'g:gather:CopperOre' }).goal, 'g:gather:구리 광석');
for (const [q, k] of [['about', 'text'], ['about', 'place'], ['game', 'text']]) {
  assert.equal(title({ q, [k]: 'CopperOre' })[k], '구리 광석');
}
for (const q of [{ q: 'find', text: 'CopperOre' }, ...['find', 'rule'].map(op => ({ q: 'game', op, target: 'CopperOre' }))]) {
  assert.deepEqual(title(q), q);
  assert.deepEqual(normalizeRecall([q]), [q]);
}
const badQueries = [{ q: 'about', target: 'n:이끼 블록' }, { q: 'goal', name: 'g:farm:없는물건' }, { q: 'game', target: '나무' }];
const pf = decodeAnswer({ decision: 'keep', prefetch: badQueries, recall: requests });
assert.deepEqual(pf.raw, { decision: 'keep' });
assert.match(pf.prefetch[0]._nameError, /토양/);
assert.match(pf.prefetch[1]._nameError, /없는물건/);
const result = runQueries({ store: { meta: () => ({ count: 0 }) }, play: 0 }, pf.prefetch);
assert.deepEqual(result.log.map(x => x.err), ['name', 'name', 'nodata']);
assert.match(result.text, /토양/);
assert.match(result.text, /없는물건/);
const sent = [];
const loop = await recallLoop({ itemNames: names, baseTurn: '원문', recvAt: Date.now(),
  chat: async turn => {
    sent.push(turn);
    return { ok: true, text: JSON.stringify(sent.length === 1 ? { decision: 'recall', recall: requests.slice(0, 3) }
      : { decision: 'set', goal, prefetch: requests.slice(3) }) };
  },
  runQueries: qs => {
    assert.deepEqual(qs, expected.slice(0, 3));
    return { text: '(1) {"q":"about","target":"n:OracleCardCore"}\nCopperOre 2', log: [] };
  },
});
assert.ok(sent[1].includes(JSON.stringify(requests.slice(0, 3))));
assert.ok(sent[1].includes('구리 광석 2'));
assert.equal(JSON.parse(loop.rounds[0].result.split('\n')[0].slice(4)).target, 'n:"개체" 신탁 카드');
assert.deepEqual(loop.prefetch, expected.slice(3));
assert.equal(loop.raw.goal.item, '구리 광석');
assert.equal(loop.answer.goal.item, 'CopperOre');
assert.equal(loop.callIdx, 1);
// E18-1: item_received and third-party give-intercept timeline events translate item IDs while protecting teammate/host names
{
  const irReport = {
    state: {
      world: {
        host: { name: 'Bed' },
        team: { members: [{ name: 'Wood' }, { name: 'Slime' }] },
      },
    },
    timeline: [
      { kind: 'event', text: 'Wood에게서 CopperOre 5개 건네받음' },
      { kind: 'event', text: 'Wood이(가) Slime에게 건넨 CopperBar 3개를 내가 대신 주움' },
      { kind: 'event', text: 'Bed에게서 물건 2종 건네받음: TinOre 4, HeartBerry 2' },
    ],
  };
  const irShown = translateReport(irReport);
  assert.equal(irShown.timeline[0].text, `Wood에게서 ${displayOf('CopperOre')} 5개 건네받음`);
  assert.equal(irShown.timeline[1].text, `Wood이(가) Slime에게 건넨 ${displayOf('CopperBar')} 3개를 내가 대신 주움`);
  assert.equal(irShown.timeline[2].text, `Bed에게서 물건 2종 건네받음: ${displayOf('TinOre')} 4, ${displayOf('HeartBerry')} 2`);
}
await testItemRecheck(names);
const { corpusSummary } = await import('./item-corpus.mjs');
console.log('ITEM NAMES CHECKS OK (2406 IDs, 2047 localized, 2 ambiguous pairs, 0 collisions, 11 quoted names, ' + corpusSummary + ')');
