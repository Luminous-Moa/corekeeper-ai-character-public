// Equipment knowledge (2026-11-09 장비지식-보강): effect texts and units, slots, sets, the comparison search, per-level
// and runtime-only fields, and the visibility rule (--as view). Needs the built graph (node build.mjs).
// Run: node test/gear.test.mjs [--kg <Tools/knowledge/data>]
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import * as kg from '../kg.mjs';
import * as M from '../../ai-bridge/memgraph.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const arg = (k, d) => { const i = process.argv.indexOf(`--${k}`); return i > 0 ? process.argv[i + 1] : d; };
const KG = arg('kg', process.env.KG_DATA || path.join(HERE, '..', 'data'));
const g = kg.loadGraph(KG);
let fails = 0, n = 0;
const ok = (c, msg) => { n++; if (!c) fails++; console.log(`  [${c ? 'OK' : 'FAIL'}] ${msg}`); };
const has = (t, s, msg) => ok(String(t).includes(s), `${msg}${String(t).includes(s) ? '' : `\n      want: ${s}\n      got: ${String(t).slice(0, 400)}`}`);
const hasNot = (t, s, msg) => ok(!String(t).includes(s), `${msg}${String(t).includes(s) ? `\n      unwanted: ${s}` : ''}`);
const id = (name) => Object.keys(g.nodes).find((k) => g.nodes[k].name === name);
const find = (q, view) => kg.search(g, q, view).lines.join('\n');

console.log(`graph ${KG}: ${Object.keys(g.nodes).length} nodes, sources ${JSON.stringify(g.sources.gear)}`);
ok(g.sources.gear?.conds, 'condition table in the graph (dump or assets)');
ok(g.sources.gear?.sets, 'set bonuses in the graph (dump or assets)');

console.log('units and texts (tooltip formatting)');
has(kg.condText(g, 'c:173', 95), '근접 및 원거리 공격 속도 +9.5%', 'AttackSpeed 95 -> +9.5% (showDecimal)');
has(kg.condText(g, 'c:150', 119), '피해 +11.9%', 'AllDamageIncrease 119 -> +11.9%');
has(kg.condText(g, 'c:12', 7), '치명타 확률 +7%', 'CritChance 7 -> +7% (no decimal)');
has(kg.condText(g, 'c:11', 15), '방어력 +15', 'ArmorIncrease 15 -> flat +15');
has(kg.condText(g, 'c:4', 136), '이동 속도 +13.6%', 'MovementSpeedIncrease 136 -> +13.6%');
has(kg.condText(g, 'c:18', -321), '4초간 32.1% 감소', 'a no-sign condition shows the absolute value');

console.log('item lines');
const shadow = id('ShadowBreastArmor');
const st = kg.stats(g, shadow, null);
has(st, '아이템 레벨 19', 'armor shows its item level');
has(st, '근접 및 원거리 공격 속도 +9.5%', 'armor effects in tooltip units');
const helio = kg.uses(g, id('HelioNecklace'), null).join('\n');
has(helio, '물리 근접 피해 +17.1%', 'necklace effect in units');
const sword = kg.stats(g, id('SolariteSword'), null);
has(sword, '근접 공격 속도 +4.5%', 'weapon line carries its effects in units');
hasNot(sword, 'MeleeAttackSpeedIncrease', 'no internal condition names');

console.log('sets');
const su = kg.uses(g, shadow, null).join('\n');
has(su, '세트 그림자(o:8577 그림자 투구·o:8672 그림자 갑옷·o:8758 그림자 하의): 2벌: 나와 주변의 모든 아군이 주는 피해 +31.3%', 'shadow set: pieces with keys and the 2-piece aura');
const pand = find('팬더리움 세트');
has(pand, '3벌: 한동안 직접 피해를 받지 않은 경우 근접 피해 +80.0%, 이동 속도 +14.3%', 'pandorium set: its own condition text (not the shared description), both 3-piece bonuses');
has(find('히드라 뼈 세트'), '2벌: 근접 공격 시 원거리 피해가 30% 증가할 확률', 'hydra bone set bonus is the ranged one');
ok(g.edges.some((e) => e[0] === 'set_piece' && e[1] === shadow), 'item -> set relation (set_piece)');
ok(g.edges.some((e) => e[0] === 'set_bonus' && e[1] === 'set:61' && e[2] === 'c:144'), 'set -> condition relation (set_bonus)');
ok(g.edges.some((e) => e[0] === 'in_slot' && e[1] === shadow && e[2] === 's:Equipment_BreastArmor'), 'item -> slot relation (in_slot)');

console.log('search: slots, synonyms, effects, sets, several names');
const rings = find('반지');
has(rings, '반지: ', 'rings by slot');
has(rings, 'o:18850 초거대 벌레 반지 Lv17', 'rings sorted by level with level');
ok(kg.search(g, '반지', null).lines.length <= kg.LIST_MAX + 4, 'list is capped (title, items, more, sets, rule)');
has(find('가방'), 'o:8404 팔색석 배낭', "'가방' finds the backpacks (game category 배낭)");
has(find('바지'), 'o:8758 그림자 하의', "'바지' finds leggings too (slot, not name)");
has(find('랜턴'), 'o:8304 진주 등불', "'랜턴' finds the lanterns (등불)");
has(find('보조손'), 'o:8364 히드라 뼈 방패', "'보조손' finds off-hands");
const pets = kg.search(g, '펫', null);
ok(pets.hits === 17, `'펫' lists every pet (${pets.hits})`);
has(pets.lines.join('\n'), '일렉트로 펫', 'pet line says which egg hatches it (not as "<pet> 알")');
has(find('근접 무기'), 'o:8977 공허 곤봉 Lv18', "'근접 무기' includes the void club (no '검' in its name)");
has(find('무기'), '근접 무기·원거리 무기', "'무기' lists every weapon slot");
const crit = find('반지 치명');
has(crit, '반지 가운데 효과', 'slot + effect word');
hasNot(crit, '초거대 벌레 반지', 'effect filter drops rings without the effect');
has(crit, '윤이 나는 금색 가시 반지', 'effect filter keeps the crit rings');
has(find('세트'), '세트 그림자', "'세트' lists sets");
const two = find('공허 곤봉, 태양석 검');
has(two, 'o:8977 공허 곤봉', 'comma: first name');
has(two, 'o:8910 태양석 검', 'comma: second name');
has(find('종결 무기'), '모르는 낱말이라 뺌: 종결', 'unknown words are dropped and said');
has(find('무기 근접'), '근접 무기:', "'무기 근접' picks the melee weapon slot");

console.log('runtime-only fields (as the dump will give them)');
const g2 = structuredClone({ nodes: g.nodes, edges: g.edges, game: { ...g.game, levelMax: 20 }, sources: g.sources });
kg.indexGraph(g2);
const bag = id('OctarineBackpack');
g2.nodes[bag].inv = { size: 20, next: 21, pouch: false };
g2.nodes[bag].invLv = Array.from({ length: 21 }, (_, i) => 8 + i);
const sh = g2.nodes[shadow];
sh.eqLv = Array.from({ length: 21 }, (_, i) => [[6, 60 + i], [11, 30 + i], [150, 100 + i], [173, 90 + i]]);
const det = kg.gearDetail(g2, shadow, null).join('\n');
has(det, '최대 레벨 20: 최대 체력 +80, 방어력 +50, 피해 +12.0%, 근접 및 원거리 공격 속도 +11.0%', 'upgrade line from per-level effects');
has(kg.gearDetail(g2, bag, null).join('\n'), '소지품 칸 +20 (업그레이드하면 최대 28)', 'bag slots and upgraded slots');
has(kg.gearLine(g2, bag, null), '소지품 칸 +20', 'bag slots in the list line');
const pet = id('PetDog');
g2.nodes[pet].pet = 'Melee';
has(kg.gearLine(g2, pet, null), '근접 공격 펫', 'pet type in the list line');

console.log('review 2026-11-10: names first, ranking, weapon speed, words');
const ore = kg.search(g, '광석', null).lines.join('\n');
has(ore, '찾음(열린 것만): o:1500 구리 광석(CopperOre)', "'광석' is a name search: the ores in the old form");
ok(kg.find(g, '광석', null).filter((k) => !g.nodes[k].slot).every((k) => ore.includes(k)), "'광석': every non-equipment name hit listed (no cap)");
hasNot(ore, 'r:gear-stack', "'광석': no equipment rule");
hasNot(ore, '효과 낱말로 좁히기', "'광석': no equipment hint");
for (const w of ['물고기', '슬라임', '보스', '체력', '화염']) {
  const t = kg.search(g, w, null).lines.join('\n');
  const nonGear = kg.find(g, w, null).filter((k) => !g.nodes[k].slot);
  if (nonGear.length) has(t.split('\n')[0], '찾음(열린 것만)', `'${w}': names first`);
}
has(find('효과 근접'), "가운데 효과 '근접'", "'효과 근접' asks for the effect");
has(find('근접'), "'효과 근접'", "a name hit that is also an effect word says how to ask for the effect");
const neck = kg.search(g, '목걸이 피해', null).lines;
hasNot(neck[1], '채굴', "'목걸이 피해': mining damage does not rank first");
hasNot(find('목걸이 피해'), '탑 껍데기 목걸이', "'피해' does not match mining-only items");
const rc = kg.search(g, '반지 치명', null).lines;
has(rc[0], '아이템 레벨 높은 순', 'effect lists by item level, not by summed values of different units');
has(rc[1], '나선 반지', "'반지 치명' first is the highest level ring with crit");
has(find('근접 무기'), '공속 0.4초', 'weapon lines carry the attack speed');
has(find('원거리 무기'), 'o:91 소멸 광선', 'a non-magic beam weapon is ranged, not melee');
hasNot(find('근접 무기'), '소멸 광선', 'the beam weapon is not in the melee list');
has(find('원거리 무기'), '스톰브링어 Lv19 피해 84~102, 공속 0.2초, 피해는 근접·물리로 셈', 'a beam with melee damage says so in the ranged list');
has(find('드루이드라 세트'), '세트 드루이드라의 반지 등', 'a set without a common name is named by its first piece');
has(kg.condText(g, 'c:334', 264), '238-290', 'showAsDamageDeviation: the damage range');
const six = kg.search(g, '반지, 목걸이, 보조손, 가방, 랜턴, 세트', null).lines.join('\n');
ok((six.split('[세트]')[1] || '').split('\n').filter((l) => /^  Lv/.test(l)).length >= 8, 'a set part keeps at least 8 sets in a 6-part query');
const gg = M.loadGame(KG);
const howOre = M.runQuery({ game: gg, view: kg.openView(g, { seenId: kg.find(g, '광석', null).map((k) => +k.slice(2)), heldId: [], tiles: [] }), idx: { ev: [] } }, { q: 'game', op: 'how', target: '광석' });
has(howOre.text, "'광석'를 하나로 정하지 못함. 비슷한 것: o:1500 구리 광석", "bridge how '광석': similar names as before (not a list of equipment)");
has(kg.rule(g, '강화').join('\n'), 'r:gear-reinforce', "'강화' is the game's word for reinforce");

console.log('visibility (--as view)');
const view = kg.openView(g, { seenId: [8577, 8883, 1221, 1222], heldId: [], tiles: [] });
const vr = find('반지', view);
has(vr, '반지: 1개', 'only open rings');
const vh = find('투구', view);
has(vh, '그림자 투구', 'open helm listed');
has(vh, '그림자: 2벌', 'its set bonus is visible (tooltip shows it)');
hasNot(vh, '판도리움', 'closed items not listed');
const vs = find('세트', view);
has(vs, '세트: 1개', 'only sets with an open piece');
has(vs, '그림자 갑옷', 'set pieces named as the tooltip lists them');
const vu = kg.uses(g, shadow, view).join('\n');
has(vu, '열리지 않음', 'a closed piece itself stays closed');
has(kg.how(g, 'o:1222', view).join('\n'), '부화: 금이 간 충직한 알', 'egg -> pet when both are open');
const view2 = kg.openView(g, { seenId: [1222], heldId: [], tiles: [] });
hasNot(kg.how(g, 'o:1222', view2).join('\n'), '부화', 'egg -> pet hidden when the egg is not open');
hasNot(kg.how(g, 'o:8577', view).join('\n'), '드롭 표', 'drop tables stay developer-only');

console.log('bridge game query (memgraph qGame)');
const ctx = { game: (() => { const x = M.loadGame(KG); return x; })(), view, idx: null };
const q = (o) => M.runQuery({ ...ctx, idx: { ev: [] } }, { q: 'game', ...o });
const r1 = q({ op: 'find', target: '반지' });
has(r1.text, '윤이 나는 금색 가시 반지 Lv13 치명타 확률 +6%', 'find gives effects in one go');
ok(r1.hits === 1, 'find hits = items listed');
const r2 = q({ op: 'uses', target: 'o:8577 그림자 투구' });
has(r2.text, 'o:8577 그림자 투구', "a key with its name ('o:8577 그림자 투구') is read as the key");
const r3 = q({ op: 'uses', target: 'o:8577, o:8883' });
has(r3.text, '그림자 투구', 'several uses targets: first');
has(r3.text, '윤이 나는 금색 가시 반지', 'several uses targets: second');
const v3 = kg.openView(g, { seenId: [8577, 8883, 18850], heldId: [], tiles: [] });   // two rings: '반지' is not one name
const r4 = M.runQuery({ game: ctx.game, view: v3, idx: { ev: [] } }, { q: 'game', op: 'uses', target: '반지, 투구' });
has(r4.text, '목록으로 답함', "uses with a slot word answers with the list (not 'cannot pick one')");
has(r4.text, '그림자 투구', 'uses slot list: second part');
const petsTxt = pets.lines.join('\n');
has(petsTxt, '지하테리어', 'pet line: the pet');
has(petsTxt, ' · 금이 간 충직한 알에서 부화', 'pet line: the egg as its own part');
hasNot(petsTxt, ', (', 'pet line: no ", ("');
ok(pets.lines.filter((l) => /^  o:/.test(l)).length === 17, 'all 17 pets in one list');
const rg = M.runQuery({ game: ctx.game, view: v3, idx: { ev: [] } }, { q: 'game', op: 'how', target: '장비 강화' });
has(rg.text, 'r:gear-reinforce', "how '장비 강화' with nothing open points at the rule");
const ru = M.runQuery({ game: ctx.game, view: null && v3 || kg.openView(g, { seenId: [kg.find(g, '강화된', null)[0]].filter(Boolean).map((k) => +k.slice(2)), heldId: [], tiles: [] }), idx: { ev: [] } }, { q: 'game', op: 'uses', target: '강화' });
has(ru.text, 'r:gear-reinforce', "uses '강화' that resolves to a '강화된…' thing also points at the rule");

console.log(fails ? `${fails} OF ${n} CHECKS FAILED` : `ALL ${n} CHECKS OK`);
process.exit(fails ? 1 : 0);
