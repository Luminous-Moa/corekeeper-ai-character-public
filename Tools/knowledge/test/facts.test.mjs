// Game facts in the graph (2026-11-10 정보추출 연결, design: session 코어키퍼-AI-캐릭터
// work/2026-11/2026-11-10-정보추출/연결-설계.md 3.1): what build.mjs --facts put on the nodes, the Korean lines kg.mjs
// makes of them, and who may read them. Runs against the real built graph and the bundles cached beside it
// (data/<build>/facts/), not synthetic data.
// Run: node test/facts.test.mjs [--kg <Tools/knowledge/data>]
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import * as kg from '../kg.mjs';
import * as M from '../../ai-bridge/memgraph.mjs';
import { num, labelCount } from '../facts-lines.mjs';
import { verifyFacts, BUNDLE_KEYS } from '../facts-source.mjs';
import { bannedNames, hasSpawnWord, BOX_SHAPE, PUB_EDIT, READABLE } from '../facts-rules.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const arg = (k, d) => { const i = process.argv.indexOf(`--${k}`); return i > 0 ? process.argv[i + 1] : d; };
const KG = arg('kg', process.env.KG_DATA || path.join(HERE, '..', 'data'));
const g = kg.loadGraph(KG);
let fails = 0, n = 0;
const ok = (c, msg) => { n++; if (!c) fails++; console.log(`  [${c ? 'OK' : 'FAIL'}] ${msg}`); };
const has = (t, s, msg) => ok(String(t).includes(s), `${msg}${String(t).includes(s) ? '' : `\n      want: ${s}\n      got: ${String(t).slice(0, 700)}`}`);
const hasNot = (t, s, msg) => { const hit = s instanceof RegExp ? s.exec(String(t)) : String(t).includes(s) ? [s] : null; ok(!hit, `${msg}${hit ? `\n      unwanted: ${hit[0]}` : ''}`); };
const text = (lines) => lines.join('\n');

if (!g.sources.facts) { console.log(`the graph at ${KG} has no facts: build with --facts first`); process.exit(1); }
const build = fs.readFileSync(path.join(KG, 'current.txt'), 'utf8').trim();
const bundles = Object.fromEntries(Object.entries(BUNDLE_KEYS).map(([name, key]) => [key, JSON.parse(fs.readFileSync(path.join(KG, build, 'facts', `${name}.json`), 'utf8'))]));
console.log(`graph ${KG}: facts ${JSON.stringify({ ...g.sources.facts.count, byBundle: undefined })}`);
const view0 = (seenId = [], heldId = [], extra = {}) => kg.openView(g, { seenId, heldId, tiles: [], dropSrc: [], dropItem: [], ...extra });
// Build a character view that has experienced every creature, pattern, and variant (for B/C/D/N wording invariants).
function allExperiencedView() {
  const seenId = [], foughtId = [], patterns = [], variants = [];
  const allPats = [
    'melee', 'jump', 'bossJump', 'charge', 'range', 'mortar', 'explode', 'explodeOnImpact',
    'touch', 'continuous', 'snake', 'damageObject', 'enrage', 'phase', 'vulnerable',
    'teleport', 'shield', 'healOther', 'beam', 'ray', 'buried', 'armSlam',
  ];
  for (const x of Object.values(g.nodes)) {
    if (!(x.id > 0)) continue;
    seenId.push(x.id);
    if (x.type === 'Creature') {
      foughtId.push(x.id);
      for (const p of allPats) patterns.push(`${x.id}:${p}`);
      for (const s of x.facts?.special?.summons || []) if (s.patternKey) patterns.push(`${x.id}:${s.patternKey}`);
      for (const rm of x.facts?.special?.runtimeMortars || []) patterns.push(`${x.id}:mortar:${rm.id}`);
      for (const rp of x.facts?.attacks?.runtimeProjectiles || []) patterns.push(`${x.id}:range:${rp.id}`);
      if (x.facts?.special?.mortarShot?.projectile?.id > 0) patterns.push(`${x.id}:mortar:${x.facts.special.mortarShot.projectile.id}`);
      if (x.facts?.special?.hatch?.spawns?.id > 0) patterns.push(`${x.id}:summon:${x.facts.special.hatch.spawns.id}:${x.facts.special.hatch.spawns.variation || 0}`);
      for (const v of x.variants || []) if (v.var > 0) variants.push(`${x.id}:${v.var}:0`);
    }
  }
  return view0(seenId, [], { foughtId, patterns, variants });
}
const ALL = allExperiencedView();   // a character that has experienced everything
const dev = (id) => text(kg.uses(g, `o:${id}`, null));
const chr = (id, v = ALL) => text(kg.uses(g, `o:${id}`, v));

// The five examples of the monster-attack extraction (추출지침 5절): object, attack kind word, damage.
const FIVE = [[3000, '점프', 19], [3009, '돌진', 26], [3050, '근접', 102], [3061, '원거리', 48], [3180, '돌진', 58]];

console.log('(b)(d) developer view: every fact, the five examples');
for (const [id, kind, dmg] of FIVE) has(dev(id), `공격(${kind}): 피해 ${dmg}(`, `o:${id} ${g.nodes[`o:${id}`].ko}: ${kind} ${dmg}`);
const dev3050 = dev(3050);
has(dev3050, '예고 0.35초', 'caveling melee tell 0.35 s');
has(dev3050, '쿨다운 1~3초', 'caveling melee cooldown 1~3 s');
has(dev3050, '사거리 1.5칸', 'caveling melee range 1.5 tiles');
has(dev3050, '쫓는 속도 5칸/초', 'caveling chase speed in tiles per second');
has(dev3050, '쫓기 시작 거리 8칸', 'caveling chase start distance');
has(dev(3180), '한 번에 받는 피해 상한(폭발 피해에는 적용되지 않음) 1', 'shrooman brute: damage cap per hit');
has(dev(3000), '사거리 1.732칸', 'orange slime jump range is the square root (1.732)');
has(dev(3061), '사거리 0~15칸', 'skirmisher range 0~15');
has(dev(3061), '탄 o:9242(속도(게임 내부 값) 12, 수명 10초, 판정 반지름 0.2칸)', 'skirmisher line carries its projectile');
has(dev3050, '원본 키(개발자 시점', 'developer sees the unlabelled keys raw');
has(dev3050, '원본 sourceKey(개발자 시점): CAB-', 'developer sees the sourceKey (same key as the action graph)');
// boss: pattern damage, enrage and phase conditions
has(dev(3020), '보스 점프: 착지 피해 44', 'developer: slime boss jump damage');
has(dev(3020), '격노: 체력이 이 비율 이하가 되면 격노 30%', 'slime boss enrage condition');
has(dev(3020), '죽으면 나오는 상자', 'developer sees the boss chest');
ok(Object.values(g.nodes).some((x) => x.facts?.special?.phase) && Object.entries(g.nodes).filter(([, x]) => x.facts?.special?.phase).every(([k]) => text(kg.uses(g, k, null)).includes('단계 전환: 체력이 이 비율 이하가 되면 다음 단계')), 'phase change condition on every boss that has one');
// every summarised attack of the bundle is on its node's lines with the bundle's damage (no retyped value)
let atk = 0, atkBad = [];
for (const o of bundles.attacks.objects) {
  if (o.var !== 0) continue;
  const t = dev(o.id);
  for (const a of o.attacks) { if (!a.summary || a.damage == null || a.raw?.disabled) continue; atk++; if (!new RegExp(`피해 ${a.damage}[,(\\n]|피해 ${a.damage}$`, 'm').test(t)) atkBad.push(`${o.id}:${a.kind}`); }
}
ok(atk > 80 && !atkBad.length, `all ${atk} summarised attacks (variation 0, not switched off) show the extraction's damage${atkBad.length ? `; missing ${atkBad.slice(0, 8).join(', ')}` : ''}`);

console.log('(a) character view: staged experience opening (seen -> fought -> pattern -> variant)');
// Seen only (no fought, no patterns): outer appearance only, no HP/defense/attacks/patterns/variants.
const seenOnly = view0([3050, 3000, 3020, 5513, 4004, 1300, 3902], [3180, 8003]);
const seen3050Only = chr(3050, seenOnly);
has(seen3050Only, '움직임:', 'seen-only caveling: outer movement visible');
has(seen3050Only, '전투 정보: 아직 직접 싸워 보지 않아', 'seen-only caveling: neutral guidance');
hasNot(seen3050Only, /공격\(|체력 510|쫓기 시작 거리|방어 /, 'seen-only caveling: HP/attack/chase hidden');
const seen3020Only = chr(3020, seenOnly);
hasNot(seen3020Only, /보스 점프|격노|착지 피해|체력 /, 'seen-only slime boss: boss jump/enrage/HP hidden');
hasNot(seen3020Only, '상자', 'seen-only boss: chest hidden');
// Non-combat creatures preserve base/farm/item at seen without combat guidance.
const seenCow = chr(1300, seenOnly);
has(seenCow, '가축:', 'seen-only non-combat Cow preserves farm bundle');
hasNot(seenCow, '아직 직접 싸워 보지 않아', 'non-combat Cow gets no combat guidance');
const seenMerchant = chr(3902, seenOnly);
has(seenMerchant, '상인:', 'seen-only non-combat SlimeMerchant preserves base merchant bundle');
hasNot(seenMerchant, '아직 직접 싸워 보지 않아', 'non-combat SlimeMerchant gets no combat guidance');

// Seen + pattern only (witnessed without fighting): pattern opens independently, HP/chase stay hidden.
const patOnly = view0([3020], [], { patterns: ['3020:bossJump'] });
const bossPatOnly = chr(3020, patOnly);
has(bossPatOnly, '보스 점프: 착지 피해 44, 예고 0.65초', 'pattern-only boss: experienced bossJump opens independently');
hasNot(bossPatOnly, /격노 때 예고|격노 때 공중|격노:|체력 /, 'pattern-only boss: enrage-derived numbers and HP stay hidden');
has(bossPatOnly, '몬스터: 아직 직접 싸워 보지 않아 체력·방어력은 모름', 'KG-1: pattern-only o:3020 omits "공격 정보는 모름"');
hasNot(bossPatOnly, '공격 정보는 모름', 'KG-1: pattern-only o:3020 does not contradict revealed bossJump');

const hivePatOnly = chr(3005, view0([3005], [], { patterns: ['3005:mortar:9300'] }));
has(hivePatOnly, '몬스터: 아직 직접 싸워 보지 않아 체력·방어력은 모름', 'KG-1: pattern-only o:3005 omits "공격 정보는 모름"');
hasNot(hivePatOnly, '공격 정보는 모름', 'KG-1: pattern-only o:3005 does not contradict revealed mortarShot');
has(hivePatOnly, '박격포:', 'KG-1: pattern-only o:3005 still reveals mortarShot');

const hiveSeenOnly = chr(3005, view0([3005]));
has(hiveSeenOnly, '몬스터: 아직 직접 싸워 보지 않아 체력·방어력·공격 정보는 모름', 'KG-1: pure seen o:3005 keeps "체력·방어력·공격 정보는 모름"');

// Fought + experienced patterns: HP/chase/defense + experienced patterns open, unexperienced stay closed.
const view = view0([3050, 3000, 3020, 5513, 4004], [3180, 8003], {
  foughtId: [3050, 3000, 3020],
  patterns: ['3050:melee', '3000:jump', '3020:bossJump', '3020:enrage'],
});
const seen = chr(3050, view);
has(seen, '공격(근접): 피해 102(보통 난이도; 어려움 2배·캐주얼 절반), 예고 0.35초', 'fought+melee caveling: attack facts');
has(seen, '몬스터: 체력 510, 공격력 근접 102', 'fought+melee caveling: hp/attack line opens');
has(seen, '쫓기 시작 거리 8칸', 'fought caveling: chase facts');
has(text(kg.how(g, 'o:3050', view)), '공격(근접): 피해 102', 'how of a fought+melee monster carries the attack facts too');
hasNot(seen, '원본 키', 'character does not get unlabelled raw keys');
hasNot(seen, 'sourceKey', 'character does not get source keys');
hasNot(seen, '드롭 표', 'drop table stays closed');
const unseen = view0([3050]);
has(chr(3061, unseen), '열리지 않음', 'unseen skirmisher: closed');
ok(kg.factLines(g, 'o:3061', unseen).length === 0 && kg.stats(g, 'o:3061', unseen) === null, 'unseen skirmisher: no fact line, no stats line');
// open by another way (held) but never seen: a monster's numbers still need "seen"
hasNot(chr(3180, view), '공격(', 'monster open without being seen (held id): no attack facts');
hasNot(chr(3180, view), '몬스터: 체력', 'monster open without being seen: no hp line');
// inside an open boss: experienced patterns open, chests and non-combat spawns stay closed
const seenBoss = chr(3020, view);
has(seenBoss, '보스 점프: 착지 피해 44, 예고 0.65초', 'fought+bossJump boss: jump damage and pattern');
has(seenBoss, '격노 때 예고', 'fought+bossJump+enrage boss: enraged jump numbers open once enrage is experienced');
has(seenBoss, '격노: 체력이 이 비율 이하가 되면 격노 30%', 'fought+enrage boss: enrage condition');
hasNot(seenBoss, '상자', 'boss: chest stays closed');
hasNot(seenBoss, 'SlimeMerchant', 'boss: non-combat deathSpawn stays closed');

// Cross-leak checks: mortar _halfWhenEnraged, behaviour _capLifts, shared projectile o:9201 shooter list.
const hiveNoEnrage = view0([3005], [], { foughtId: [3005], patterns: ['3005:mortar:9300'] });
has(chr(3005, hiveNoEnrage), '박격포:', 'LarvaHiveBoss mortar:9300 opens mortarShot');
hasNot(chr(3005, hiveNoEnrage), /격노 중에는 쿨다운이 절반|소환·생성물:|산성화된 슬라임 점액|산성 애벌레/, 'LarvaHiveBoss mortar:9300 alone hides enrage half-cd, mortarFloor, and eggHatch summons');
const hiveFloorSummon = view0([3005, 3004], [], {
  foughtId: [3005, 3004],
  patterns: ['3005:mortar:9300', '3005:mortarFloor:9300', '3005:summon:3004:1', '3005:summon:3002:2', '3005:enrage'],
});
const hiveText = chr(3005, hiveFloorSummon);
has(hiveText, '격노 중에는 쿨다운이 절반', 'LarvaHiveBoss with enrage opens half-cd');
has(hiveText, '박격포 착탄 산성화된 슬라임 점액', 'LarvaHiveBoss mortarFloor:9300 opens acid floor');
has(hiveText, '알 부화 산성 애벌레(변종 1, 3마리, 확률 33.3%)', 'LarvaHiveBoss summon:3004:1 opens AcidLarva var 1 hatch');
has(hiveText, '알 부화 거대한 애벌레(변종 2, 항상 추가 1마리)', 'LarvaHiveBoss summon:3002:2 includes guaranteed extra BigLarva var 2');
hasNot(hiveText, '알 부화 애벌레(', 'unexperienced summon:3001:2 stays hidden');

const bruteNoCharge = view0([3180], [], { foughtId: [3180] });
has(chr(3180, bruteNoCharge), '한 번에 받는 피해 상한(폭발 피해에는 적용되지 않음) 1', 'fought ShroomanBrute sees damage cap');
hasNot(chr(3180, bruteNoCharge), '돌진형이라', 'fought ShroomanBrute without charge pattern hides _capLifts');
const bruteWithCharge = view0([3180], [], { foughtId: [3180], patterns: ['3180:charge'] });
has(chr(3180, bruteWithCharge), '돌진형이라 기절 중이거나 돌진이 부딪힌 동안은 이 상한이 풀림', 'ShroomanBrute with charge pattern shows _capLifts');

const sharedProjView = view0([9201, 3028, 3058], [], { foughtId: [3028, 3058], patterns: ['3058:range:9201'] });
const proj9201Text = chr(9201, sharedProjView);
has(proj9201Text, '말루가즈', 'shared projectile o:9201 lists shooter that experienced range:9201');
hasNot(proj9201Text, '이그니어스', 'shared projectile o:9201 hides shooter that has not experienced range:9201');
ok(!kg.factsOpen(g, 'o:9201', view0([9201, 3028, 3058], [], { foughtId: [3028, 3058] })), 'o:9201 facts stay closed when no shooter experienced firing it');

// Special cases: o:3003 (var:0 dup:1 base), o:3090 (BirdBoss summons + var:1), o:3004 (AcidLarva var:1), o:3183 (3162), o:3149 (mortar:6613), o:3190 (9284/9333/3195).
const larvaBossFought = view0([3003], [], { foughtId: [3003], patterns: ['3003:snake'] });
has(chr(3003, larvaBossFought), '몸통(뱀):', 'o:3003 (var:0 dup:1) opens snake on fought+snake');
hasNot(chr(3003, view0([3003])), '몸통(뱀):', 'o:3003 seen-only hides snake');
const birdBase = view0([3090], [], { foughtId: [3090], patterns: ['3090:beam', '3090:summon:3093:0'] });
has(chr(3090, birdBase), '소환 하늘 광선', 'o:3090 beam opens BirdBossBeam summon');
has(chr(3090, birdBase), '소환 치유 수정', 'o:3090 summon:3093:0 opens BirdBossStone summon');
hasNot(chr(3090, birdBase), '변종 1(', 'o:3090 without variant 1 hides var 1 diff');
has(chr(3090, view0([3090], [], { foughtId: [3090], variants: ['3090:1:0'] })), '변종 1(', 'o:3090 with variant 1 opens var 1 diff');
const acidBase = view0([3004, 5513], [], { foughtId: [3004], patterns: ['3004:explodeOnImpact'] });
has(chr(3004, acidBase), '피해 64', 'o:3004 base explodeOnImpact damage 64');
hasNot(chr(3004, acidBase), '변종 1(', 'o:3004 without variant 1 hides var 1');
has(chr(3004, view0([3004, 5513], [], { foughtId: [3004], patterns: ['3004:explodeOnImpact'], variants: ['3004:1:0'] })), '피해 102', 'o:3004 with variant 1 shows 102');
has(chr(3183, view0([3183], [], { foughtId: [3183], patterns: ['3183:summon:3162:0'] })), '소환 공허 안전 지대', 'o:3183 GiantCicadaBoss summon:3162:0 opens CoreBossVoidImmuneZone');
has(chr(3149, view0([3149], [], { foughtId: [3149], patterns: ['3149:mortar:6613'] })), '소환 박격포 피해 338', 'o:3149 HydraBossVoid mortar:6613 opens nilipedeMortar damage 338');
hasNot(chr(3149, view0([3149], [], { foughtId: [3149], patterns: ['3149:mortar:9318'] })), '소환 박격포 피해', 'o:3149 HydraBossVoid does NOT open nilipedeMortar on Nature mortar:9318');
const robotExp = view0([3190], [], { foughtId: [3190], patterns: ['3190:range:9284', '3190:mortarFloor:9333', '3190:summon:3195:0'] });
has(chr(3190, robotExp), '공격(원거리): 피해 315', 'o:3190 RobotBoss range:9284 opens ranged attack');
has(chr(3190, robotExp), '박격포 착탄 화염 바닥', 'o:3190 mortarFloor:9333 opens Napalm floor');
has(chr(3190, robotExp), '박격포 착탄 공허 추적체', 'o:3190 summon:3195:0 opens RobotBossVoidChaser');
// Legacy known.json (A3): missing foughtId/patterns/variants keys works cleanly with 0 spoilers.
const legacyView = kg.openView(g, { version: 1, seenId: [3005], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
ok(legacyView.fought.size === 0 && legacyView.patterns.size === 0 && legacyView.variants.size === 0, 'A3 legacy known.json initializes empty experience sets');
hasNot(chr(3005, legacyView), /박격포:|소환·생성물:|격노:|체력 /, 'A3 legacy known.json reveals no unexperienced boss patterns');

// Gate 2 regression checks: roofHole, runtime projectile isolation, non-Creature summon gating, mortarProjectile floor gating
const hydraNatureRoof = kg.openView(g, { seenId: [3145], foughtId: [3145], patterns: ['3145:mortarFloor:9314'], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
has(chr(3145, hydraNatureRoof), '지붕 구멍', 'HydraBossNature mortarFloor:9314 renders roofHole in Korean');
const igneousRt = kg.openView(g, { seenId: [3028], foughtId: [3028], patterns: ['3028:range:9201'], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
has(chr(3028, igneousRt), '속도(게임 내부 값) 13', 'LavaSlimeBoss range:9201 shows runtime projectile 9201 speed (13)');
hasNot(chr(3028, igneousRt), /속도\(게임 내부 값\) 5\b/, 'LavaSlimeBoss range:9201 does not leak static projectile 9240 speed (5)');
hasNot(kg.stats(g, 'o:3028', igneousRt) || '', /LavaSlimeBossProjectile|9240/, 'LavaSlimeBoss stats with range:9201 only does not leak static projectile 9240');
const hydraVoid6613 = kg.openView(g, { seenId: [3149], foughtId: [3149], patterns: ['3149:mortar:6613'], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
has(chr(3149, hydraVoid6613), '소환 박격포 피해 338', 'HydraBossVoid mortar:6613 opens nilipedeMortar 338');
hasNot(chr(3149, hydraVoid6613), /탄 한 발의 피해 170/, 'HydraBossVoid mortar:6613 does not leak static mortarShot 9313 (170)');
const chaserSeenOnly = kg.openView(g, { seenId: [3195], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
hasNot(chr(3195, chaserSeenOnly), /소환·생성물:/, 'o:3195 RobotBossVoidChaser (PlaceablePrefab) gates deathSpawn summon until pattern experienced');
const chaserSummon = kg.openView(g, { seenId: [3195], patterns: ['3195:summon:6612:1'], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
has(chr(3195, chaserSummon), '소환·생성물:', 'o:3195 RobotBossVoidChaser opens deathSpawn once summon:6612:1 experienced');
const mortarCastOnly = kg.openView(g, { seenId: [3005, 5513, 9300], patterns: ['3005:mortar:9300'], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
has(chr(9300, mortarCastOnly), '박격포 탄:', 'mortar projectile o:9300 opens basic mortarProjectile facts when mortar:9300 experienced');
hasNot(chr(9300, mortarCastOnly), /착탄 자리에 생기는 타일/, 'mortar projectile o:9300 hides spawnTilesOnLand until mortarFloor:9300 experienced');
const mortarWithFloor = kg.openView(g, { seenId: [3005, 5513, 9300], patterns: ['3005:mortar:9300', '3005:mortarFloor:9300'], heldId: [], tiles: [], dropSrc: [], dropItem: [] });
has(chr(9300, mortarWithFloor), '착탄 자리에 생기는 타일', 'mortar projectile o:9300 opens spawnTilesOnLand once mortarFloor:9300 experienced');

console.log('non-monster objects: the usual open rule');
has(chr(5513, view), '밟고 있으면: 슬라임으로 인해 이동 속도 -50.0%', 'seen acid slime floor: what standing on it does');
has(chr(5513, view), '산성 피해', 'seen acid slime floor: acid damage');
ok(kg.factLines(g, 'o:5513', unseen).length === 0, 'tile not open: no fact line');
const berry = chr(8003, view);
has(berry, '요리 재료로 넣으면', 'held heart berry: cooking facts');
hasNot(berry, '씨앗', 'an object named by a fact is not named while it is not open');
has(berry, '(아직 못 본 것)', 'it is told as not yet met');

console.log('(c) variations and duplicate sources are never merged');
let dupN = 0, dupBad = [], baseN = 0, baseBad = [], varN = 0, varBad = [];
for (const [key, j] of Object.entries(bundles)) {
  if (key === 'attacks') continue;
  for (const o of j.objects) {
    const node = g.nodes[`o:${o.id}`];
    const vs = (node?.variants || []).filter((v) => v.b === key && v.var === o.var && v.src === o.sourceKey);
    if (o.duplicateKey) { dupN++; if (vs.length !== 1 || !vs[0].dup) dupBad.push(`${key} ${o.id}:${o.var}`); }
    else if (o.var === 0) { baseN++; if (node?.factSrc?.[key] !== o.sourceKey || vs.length) baseBad.push(`${key} ${o.id}`); }
    else { varN++; if (vs.length !== 1 || vs[0].dup) varBad.push(`${key} ${o.id}:${o.var}`); }
  }
}
ok(dupN > 0 && !dupBad.length, `all ${dupN} duplicateKey entries are kept apart under variants with their sourceKey${dupBad.length ? `; bad ${dupBad.slice(0, 5)}` : ''}`);
ok(!baseBad.length, `all ${baseN} single variation-0 entries are the node's own facts${baseBad.length ? `; bad ${baseBad.slice(0, 5)}` : ''}`);
ok(!varBad.length, `all ${varN} other-variation entries are under variants${varBad.length ? `; bad ${varBad.slice(0, 5)}` : ''}`);
ok(dupN === g.sources.facts.count.duplicateSources, `the build counted the same duplicate sources (${g.sources.facts.count.duplicateSources})`);
const larva = g.nodes['o:3003'];   // BossLarva: 3003:0 has two sources
ok(!larva.facts?.special && !larva.facts?.behaviour && larva.variants.filter((v) => v.b === 'special' && v.dup).length === 2, 'o:3003 (two sources of 3003:0): no base facts, both sources kept');
has(dev(3003), '원본이 2개라 값을 하나로 정하지 않음', 'o:3003: the line says there are two sources');
ok(new Set(larva.variants.filter((v) => v.b === 'special').map((v) => v.src)).size === 2, 'o:3003: the two sources keep their own sourceKey');
has(dev(3003), 'duplicate_object_key', 'o:3003: the attack bundle left it unresolved (developer line)');
ok(g.nodes['o:3001'].variants.filter((v) => v.b === 'behaviour' && v.var === 1 && v.dup).length === 4, 'o:3001 variation 1: four sources kept');
has(dev(8001), '변종 1(기본과 다른 줄)', 'a variation with other values is told apart (rare seed)');
// a character never gets a sourceKey, also where duplicate sources differ and are listed one by one
const dupNodes = Object.keys(g.nodes).filter((k) => (g.nodes[k].variants || []).some((v) => v.dup));
const dupLines = dupNodes.flatMap((k) => kg.factLines(g, k, ALL));
ok(dupNodes.length > 50 && dupLines.some((l) => /^ {2}원본 \d+: /.test(l)) && !dupLines.some((l) => /CAB-|sourceKey/.test(l)), `duplicate-source lines of ${dupNodes.length} objects carry no sourceKey for a character (${dupLines.filter((l) => /^ {2}원본 \d+: /.test(l)).length} per-source lines)`);
ok(dupNodes.flatMap((k) => kg.factLines(g, k, null)).some((l) => /^ {2}원본 \d+\(CAB-/.test(l)), 'the developer sees which source each line is of');

console.log('A. extracted rules: closed unless listed, clean and readable; the character text is the extraction\'s own');
const sumRules = Object.values(bundles).reduce((a, j) => a + (j.rules || []).length, 0);
const ruleNodes = Object.keys(g.nodes).filter((k) => k.startsWith('r:f-') && !k.startsWith('r:f-effect-'));
ok(ruleNodes.length === sumRules, `every bundle rule is a rule node (${ruleNodes.length}/${sumRules})`);
const empty = view0();
const hand = Object.keys(g.nodes).filter((k) => k.startsWith('r:') && !g.nodes[k].facts);
ok(hand.every((k) => kg.ruleKeys(g, empty).includes(k)), `the ${hand.length} hand-written rules stay open to every character`);
const openExt = kg.ruleKeys(g, empty).filter((k) => g.nodes[k].facts), closedExt = Object.keys(g.nodes).filter((k) => k.startsWith('r:f-') && !g.nodes[k].open);
ok(openExt.length > 0 && openExt.length + closedExt.length === Object.keys(g.nodes).filter((k) => k.startsWith('r:f-')).length && openExt.every((k) => g.nodes[k].open && g.nodes[k].pub), `extracted rules: ${openExt.length} open to a character with nothing seen (${openExt.filter((k) => !k.startsWith('r:f-effect-')).length} rules + ${openExt.filter((k) => k.startsWith('r:f-effect-')).length} effect units), ${closedExt.length} developer-only`);
for (const id of ['f-base-boss-spawn', 'f-base-event-terminal', 'f-base-merchant-spawn', 'f-base-boss-summon', 'f-base-craft-prerequisites', 'f-farm-bait.boss', 'f-farm-critter.spawn', 'f-item-item-boss-summon', 'f-damage-R10', 'f-damage-U01', 'f-tile-immune-zone-effects'])
  ok(!openExt.includes(`r:${id}`) && !text(kg.rule(g, id, empty)).includes(`r:${id} [`), `closed for a character: ${id}`);
// every open extracted rule, in the text a character gets (by id, exactly what the rule query returns)
const banned = bannedNames({ nodes: g.nodes });
const monsterNames = Object.entries(g.nodes).filter(([k, x]) => k.startsWith('o:') && (x.type === 'Creature' || /Boss/.test(x.name || ''))).flatMap(([, x]) => [x.name, x.ko, x.en]).filter((s) => s && s.length >= 2);
const condNames = Object.entries(g.nodes).filter(([k]) => k.startsWith('c:')).map(([, x]) => x.name).filter(Boolean).sort((a, b) => b.length - a.length);
// a word of a code name, split at capitals: "spawnChance", "SpawnState", "ToSpawn" hold the word spawn, "Respawn" does not
const codeWords = (t) => t.split(/[^A-Za-z]+/).flatMap((tok) => tok.split(/(?<=[a-z])(?=[A-Z])/)).map((w) => w.toLowerCase());
ok(hasSpawnWord('spawnChance') && hasSpawnWord('(SpawnState)') && hasSpawnWord('ChanceToSpawnX') && !hasSpawnWord('ImmuneToDamageAfterRespawn') && !hasSpawnWord('respawnTimer'), 'the spawn word is matched as a word of a name, not inside Respawn');
const bad = [];
const pubOf = {};
for (const k of openExt) {
  const line = kg.rule(g, k.slice(2), empty)[0];
  if (!line.startsWith(`${k} [`)) { bad.push(`${k}: not returned`); continue; }
  pubOf[k] = line.slice(line.indexOf('] ') + 2);
  const noConds = condNames.reduce((t, c) => t.split(c).join(''), line);   // effect names are not events ("…ToSpawn…")
  const why = [];
  if (/\.cs\b|\.json\b|\.mjs\b|gear\.json|dump\.|\bdump\b/.test(line)) why.push('file path');
  if (/읽지 않았|읽지 않음|미확인|추정|확인하지 못|확인 못|찾지 못했|못 찾았|이번 추출|이 보고서|\[근거|참고:|묶음 범위|묶음에서/.test(line)) why.push('extraction memo');
  if (/상자/.test(line) && !BOX_SHAPE.has(`${g.nodes[k].facts}:${g.nodes[k].id.slice(`f-${g.nodes[k].facts}-`.length)}`)) why.push('chest');   // 판정 상자: the shape of a hit box
  if (/loot|드롭/i.test(noConds)) why.push('loot');
  if (/스폰/.test(noConds) || codeWords(noConds).some((w) => /^spawn(s|ed|ing|er)?$/.test(w))) why.push('spawn');
  const nm = monsterNames.find((s) => (/^[\x20-\x7e]+$/.test(s) ? new RegExp(`\\b${s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}\\b`).test(line) : line.includes(s)));
  if (nm) why.push(`monster name ${nm}`);
  if (why.length) bad.push(`${k}: ${why.join(', ')}`);
}
ok(!bad.length, `all ${openExt.length} open extracted rules: no monster or boss name, chest, loot, spawn word, file path or extraction memo${bad.length ? `\n      ${bad.slice(0, 6).join('\n      ')}` : ''}`);
ok([...BOX_SHAPE].every((x) => /상자/.test(text(Object.values(bundles).flatMap((j) => j.rules || []).filter((r) => r.id === x.split(':')[1]).map((r) => r.formula ?? r.text)))), 'the hit-box exemption is only for rules whose 상자 is a shape');

// N1: nothing inside a formula is changed. The character text must be the extraction's formula with only whole
// pieces left out — a whole parenthesis or whole sentences — each of them a remark about the extraction, plus the
// edits listed in PUB_EDIT. Checked here from the bundles, not from the build's own record.
const norm1 = (s) => s.replace(/\s+/g, ' ').trim();
const srcRule = {};
for (const [key, j] of Object.entries(bundles)) {
  for (const r of j.rules || []) srcRule[`r:f-${key}-${r.id}`] = { key, id: r.id, title: r.title, body: r.formula ?? r.text ?? '', notes: r.notes || '' };
  for (const e of j.effects || []) srcRule[`r:f-effect-${e.name}`] = { key, id: `effect-${e.name}`, title: null, body: null, notes: '' };
}
const isMemoPiece = (s) => /[\w./-]+\.(cs|json|mjs)\b|\bdump\b|읽지 않|미확인|추정|확인하지|확인 못|확인됨|확인은|까지 확인|줄만 확인|찾지 못했|못 찾았|못 찾음|못 찾아 |이번 추출|이 보고서|묶음|검사 \d|\d+건|코드상|에 담음|호출문|실측|unverified/.test(s);
// Whether "to" is "from" with only whole remarks left out: sentence by sentence, a sentence of the extraction is
// either in the character text as it is, or as it is without its remark parentheses, or it is a remark and absent.
// Returns the pieces left out, or a string saying which sentence was changed.
function derived(from, to) {
  const T = norm1(to), cut = [];
  let cur = 0;
  const take = (s) => { const at = T.startsWith(s, cur) ? cur : T.startsWith(` ${s}`, cur) ? cur + 1 : -1; if (at < 0) return false; cur = at + s.length; return true; };
  for (const sent of norm1(from).split(/(?<=[.。])\s+/).filter(Boolean)) {
    if (take(sent)) continue;
    let bare = sent;
    const pc = [];
    for (let i = 0; i < 4; i++) bare = bare.replace(/\s*\([^()]*\)/g, (m) => { if (!isMemoPiece(m)) return m; pc.push(m.trim()); return ''; });
    if (pc.length && bare.trim() && take(norm1(bare))) { cut.push(...pc); continue; }
    if (isMemoPiece(sent)) { cut.push(sent); continue; }
    return `changed: ${sent.slice(0, 90)}`;
  }
  return T.slice(cur).trim() ? `text that is not in the extraction: ${T.slice(cur).trim().slice(0, 90)}` : cut;
}
let changed = [], cutRules = 0, cutPieces = 0;
for (const k of openExt.filter((x) => !x.startsWith('r:f-effect-'))) {
  const s = srcRule[k], edit = PUB_EDIT[`${s.key}:${s.id}`] || {};
  let pub = pubOf[k];
  if (edit.scope) pub = pub.replace(` (범위: ${edit.scope})`, '');
  const noteAt = pub.lastIndexOf(' (조건·예외: ');
  const pubNotes = noteAt >= 0 ? pub.slice(noteAt + ' (조건·예외: '.length, -1) : '';
  if (noteAt >= 0) pub = pub.slice(0, noteAt);
  const title = edit.title || s.title;
  if (!pub.startsWith(`${title} — `)) { changed.push(`${k}: title`); continue; }
  let body = s.body;
  for (const [from, to] of edit.replace || []) body = body.split(from).join(to);
  const cb = derived(body, pub.slice(title.length + 3));
  const cn = /^\s*[[{]/.test(s.notes) ? (pubNotes ? 'a table in the notes was kept' : [s.notes]) : derived(s.notes, pubNotes);
  if (typeof cb === 'string' || typeof cn === 'string') { changed.push(`${k}: ${typeof cb === 'string' ? cb : cn}`); continue; }
  if (cb.length + cn.length) { cutRules++; cutPieces += cb.length + cn.length; }
}
ok(!changed.length,`N1 formulas unchanged: 0 open rules whose text differs from the extraction's except by whole remarks cut (${cutRules} rules with ${cutPieces} pieces cut) and the listed edits${changed.length ? `\n      ${changed.slice(0, 5).join('\n      ')}` : ''}`);
has(pubOf['r:f-item-item-weapon-damage'] || text(kg.rule(g, 'f-item-item-weapon-damage', null)), '(쿨다운/(원거리0.6|근거리0.4))×난수×(원거리1.2|근거리1.7)', 'N1 "근거리" is not cut as "근거"');
has(pubOf['r:f-farm-pet.follow'], '길을 못 찾고 1초 동안 0.1칸 이상 가까워지지 못하면 순간이동', 'N1 "길을 못 찾고" is the game\'s behaviour, not a remark');
ok(openExt.every((k) => !/\/\)|××|\(\s*\)|— $/.test(pubOf[k] || '')), 'N1 no formula left with a hole');
// N2: conditions that were in the notes are in the character text
has(pubOf['r:f-tile-force-field'], '조건·예외: 플레이어 쪽 대상 조건은 발원자가 플레이어에게 적대', 'N2 force field: the condition for the player is kept');
has(pubOf['r:f-tile-surface-override'], '곰팡이 바닥 효과에는 이 취소가 적용되지 않는다', 'N2 surface override: the exception is kept');
has(pubOf['r:f-damage-R01'], '플레이어가 맞을 때 피해가 처리되는 순서', 'N2 R01: the title is narrowed to what was verified');
has(pubOf['r:f-damage-R01'], '범위: 몬스터의 모든 공격이 이 순서를 거치는지는 확인되지 않았다', 'N2 R01: its scope is said');
has(pubOf['r:f-damage-R12'], 'round((20 + Mining[7]) × max(1+MiningPercentage[38]/100,0))', 'N2 R12 carries the formula for placed objects itself (R04 is closed as unreadable)');
// P1: readable, by the stated measure, computed here
const share = (t) => (t.match(/[A-Za-z]/g) || []).length / t.length, names = (t) => new Set((t.match(/[A-Za-z_][A-Za-z0-9_.]*[A-Za-z0-9_]/g) || []).filter((w) => /[a-z][A-Z]|[._]/.test(w))).size;
const unread = openExt.filter((k) => share(pubOf[k]) >= READABLE.latinShare || names(pubOf[k]) >= READABLE.codeNames);
ok(!unread.length, `P1 every open rule text is under ${READABLE.latinShare * 100}% Latin letters and ${READABLE.codeNames} code names${unread.length ? `: ${unread.slice(0, 5).join(' ')}` : ''}`);
ok(closedExt.includes('r:f-farm-grow.water') && closedExt.includes('r:f-tile-conveyor') && closedExt.includes('r:f-damage-R24'), 'P1 rules that are mostly code names are developer-only (grow.water, conveyor, R24)');
// P2: opened again
has(pubOf['r:f-damage-R08'], '일부 보스 제외', 'P2 R08 is open with the boss clause said without the name');
hasNot(pubOf['r:f-damage-R08'], 'WallBoss', 'P2 R08 names no boss');
ok(openExt.includes('r:f-farm-critter.catch.net'), 'P2 the bug net rule is open (its 상자 is a hit box)');

const idx = text(kg.rule(g, '', empty));
has(idx, '게임 코드에서 읽은 규칙', 'the rule list tells the extracted rules exist');
ok(closedExt.every((k) => !idx.includes(g.nodes[k].title)), 'the rule list for a character names no closed rule');
hasNot(text(kg.rule(g, '보스', empty)), /r:f-base-boss|r:f-farm-bait|r:f-item-item-boss/, "character: 'rule 보스' gives no boss spawn/summon rule");
has(text(kg.rule(g, '회피', empty)), 'r:f-damage-R03', 'character: a general extracted rule is found by a word');
has(text(kg.rule(g, 'f-effect-MovementSpeed', empty)), '천분율', 'effect unit rule (MovementSpeed is per mille)');
hasNot(text(kg.rule(g, 'f-damage-R03', empty)), '참고:', 'character text has no "참고" heading');
has(text(kg.rule(g, 'f-base-boss-spawn', null)), 'BossSpawnSystem', 'developer: the closed rule is there in full');
has(text(kg.rule(g, 'f-damage-U01', null)), '[미확인]', 'developer: the unverified rule is there');
ok(g.nodes['c:302'].unit === 'permille', 'condition unit on the c: node (SlowedByGroundSlime)');
const sumUnres = Object.values(bundles).reduce((a, j) => a + (j.unresolved || []).length + (j.globalUnresolved || []).length, 0);
const inGraph = g.unresolved.filter((u) => /^facts\//.test(u[1]) || (u[0] === 'facts' && !/effect kinds without/.test(u[1]))).length;
ok(inGraph === sumUnres, `every unresolved entry of the bundles is in the graph's unresolved (${inGraph}/${sumUnres})`);
console.log(`  rule text sizes for a character with nothing seen: list ${idx.length} chars, 'rule 피해' ${text(kg.rule(g, '피해', empty)).length}, 'rule 보스' ${text(kg.rule(g, '보스', empty)).length}`);

console.log('B. labels that read wrongly (review 2026-11-10): the old wording must not come back');
hasNot(chr(3057), '자는 시간 0초', 'B1 sleep duration 0 is not "sleeps 0 s"');
has(chr(3057), '깨울 때까지 잠', 'B1 it sleeps until woken');
hasNot(chr(3157), '공격(원거리)', 'B2 an attack the source switched off is not told as an attack');
hasNot(chr(3157), '원거리 탄', 'B2 nor on the old attack line');
has(dev(3157), '꺼져 있어 쓰이지 않음', 'B2 the developer sees it is switched off');
const can = Object.keys(g.nodes).find((k) => g.nodes[k].facts?.farm?.maxFullness != null);
has(text(kg.uses(g, can, ALL)), '가득 찼을 때의 양', 'B3 maxFullness is the full amount of a water can or bucket');
ok(Object.keys(g.nodes).every((k) => !kg.factLines(g, k, ALL).some((l) => l.includes('포만감'))), 'B3 no line calls it cattle fullness');
const merchants = Object.keys(g.nodes).filter((k) => g.nodes[k].facts?.base?.merchant);
ok(merchants.length >= 5 && merchants.every((k) => !/\d개\)|None/.test(text(kg.factLines(g, k, ALL).filter((l) => l.startsWith('상인:'))))), 'B4 merchant goods: no piece unit on the quantity, no blank slot as goods');
ok(kg.factLines(g, 'o:3902', unseen).length === 0 && text(kg.factLines(g, 'o:3902', ALL)).includes('상인: 파는 것'), 'B4 a merchant never seen is closed with its goods; a seen one lists them');
hasNot(chr(3902, view0([3902])), /주머니 작업대|구리 광석/, 'B4 goods the character has not met are not named');
hasNot(chr(3093), '주변 치유', 'B5 a heal aura that is switched off is not told');
const snakeOff = Object.keys(g.nodes).filter((k) => g.nodes[k].facts?.special?.snake?.damageDisabled);
ok(snakeOff.length > 0 && snakeOff.every((k) => { const l = kg.factLines(g, k, ALL).find((x) => x.startsWith('몸통(뱀):')); return l && l.includes('피해 없음') && !/닿으면 피해 \d/.test(l); }), `B6 snake bodies with damage switched off (${snakeOff.length}) give no damage value`);
has(chr(3004), '바닥 타일을 까는 반지름', 'B7 explodeOnImpact radius lays tiles');
hasNot(chr(3004), '타일을 부수는 반지름', 'B7 it does not break tiles');
has(chr(9235), '끌어당김', 'B8 a negative force pulls');
has(chr(2220), '밀어냄', 'B8 a positive force pushes');
const term = Object.keys(g.nodes).find((k) => g.nodes[k].facts?.base?.eventTerminal);
has(text(kg.factLines(g, term, ALL)), '시작할 때 타이머(0이 되면 성공) 45초, 타이머가 이 값에 닿으면 실패 60초', 'B9 event terminal: start value and failure threshold');
const wps = Object.keys(g.nodes).filter((k) => g.nodes[k].facts?.base?.waypoint);
ok(wps.length > 0 && wps.every((k) => !kg.factLines(g, k, ALL).some((l) => l.startsWith('포탈:'))), `B10 no portal line on the ${wps.length} waypoints`);
ok(Object.keys(g.nodes).every((k) => !kg.factLines(g, k, ALL).some((l) => l.includes('거인 제단'))), 'B11 titan shrine line (its own number) is gone');
hasNot(chr(3090), '플레이어 것이 아닌 공격은 맞지 않음', 'B12 the one-frame flag is not told as lasting');
has(chr(5971), '죽을 때만 터짐', 'B13 without the proximity fuse it only blows up on death');
hasNot(chr(5971), /이 거리 안에 오면 시작|체력이 이 비율/, 'B13 no approach distance or health ratio then');
has(chr(3190), '실행 중에 탄·피해·시간 값을 바꾸므로', 'B14 a mortar the boss system rewrites says so');
has(chr(3023), '대상이 아니라 자기 자리에 쏨', 'B14 shootAtSelf is told');
has(chr(3080), '피해는 소환·설치될 때의 레벨에 따라 이 값과 다를 수 있음', 'B14 per-level damage says so');

console.log('C. other lines that read wrongly');
const allLines = [...ALL.open].flatMap((k) => kg.factLines(g, k, ALL));
const none = (re, msg) => { const hit = allLines.find((l) => re.test(l)); ok(!hit, `${msg}${hit ? `\n      unwanted: ${hit.slice(0, 200)}` : ''}`); };
none(/적으로 분류|적 표지|적\(난이도/, 'the enemy mark is not told to a character (it is not hostility)');
none(/진영/, 'no faction name for a character');
hasNot(chr(1300), '쫓기:', 'cattle: no chase line (it would read as chasing the player)');
has(chr(3050), '무엇을 쫓는지는 자료에 없음', 'a monster chase line says the target is not known');
hasNot(chr(3050), '이동 속도 50', 'the raw speed leaves the old line when tiles per second are known');
has(chr(3190), '걷기 0.0044칸/초', 'a small speed keeps its digits');
ok(num(0.125) === '0.125' && num(0.0044) === '0.0044' && num(1.7321) === '1.732' && num(0) === '0', 'num keeps significant digits');
has(chr(3050), '전투 중이 아니고 체력이 가득일 때 이만큼 지나면 잠듦', 'sleep: when it falls asleep');
has(chr(3050), '보이는 플레이어가 이 거리 안에 오면 깸', 'sleep: what wakes it');
has(chr(3157), '체력을 이만큼 잃으면 일찍 끝남 25%', 'vulnerable phase: the ratio as a percentage');
has(chr(3023), '발사 묶음 사이 간격 0.1초', 'mortar: the gap has its unit');
none(/^전투: .*적이라/, 'no difficulty heading over all attacks');
ok(allLines.filter((l) => /^(지속 피해|폭발물|자폭|접촉 공격|부딪히면 폭발):/.test(l)).every((l) => !l.includes('어려움 2배')), 'the difficulty factor is only on melee, jump, ranged and charge lines');
hasNot(chr(3004), /공격이 없음|공격 컴포넌트 없음/, '"no attack" is not said over another way of dealing damage');
has(chr(3180), '기절 중이거나 돌진이 부딪힌 동안은 이 상한이 풀림', 'damage cap: the condition for a charger');
none(/몸집 반지름/, 'combat radius is not called body size');
hasNot(chr(3157), /쫓는 속도|쫓기 시작 거리/, 'a chase that is disabled gets no chase values');
has(dev(1222), '포기하지 않음', 'never gives up …');
hasNot(dev(1222), '포기 뒤 다시 쫓기까지', '… so no retry time after giving up');
has(chr(8001), '심고 수확까지(물 준 땅 위에서만 흐르는 시간) 600초', 'crop time is time on watered ground');
none(/놓으면 밝히는 범위|방 최대 크기|물에 닿으면 사라짐/, 'light, bed and water labels say what they mean');
has(text(allLines), '탁자 위에 올려두면 밝히는 범위', 'light on a table');
has(text(allLines), '방으로 치는 최대 면적 64칸', 'bed room area');
has(text(allLines), '물뿌리개로 지워짐', 'removed by the watering can');
has(chr(2051), '그 피해(플레이어에게는 0) 1000', 'summon area damage is not damage to the player');
none(/^(애벌레 보스|접촉 공격|광선|새 보스|문어 보스|벽 보스|전기 구슬|시즌|재료로 넣기|효과를 받지 않는 것): |내다보는 시간|가까운 제작대가|주요 보스|따라다니는 것/, 'keys read only as far as the converter are developer-only');
has(dev(3020), '주요 보스', 'the developer still has them');

console.log('D. developer marks and English names');
none(/\.cs\b|Authoring|\[근거|묶음\)/, 'tool effects carry no file or class names');
has(chr(1), '하는 일 땅 파기·개체 캐내기·타일 캐내기. 영역 안 작은 벌레를 죽임', 'shovel: what it does, in plain words');
const english = allLines.map((l) => l.replace(/[A-Za-z0-9_]+\(내부 이름\)/g, '')).filter((l) => /[A-Za-z]{3,}/.test(l));
ok(!english.length, `no English enum or internal name in a character's fact lines except marked internal names${english.length ? `\n      ${english[0].slice(0, 200)}` : ''}`);
hasNot(chr(2051, view0([2051])), /SlimeBoss|KingSlime/, 'a boss never seen is not named on the summon area');
// (2026-11-12 기억정비: the boss names the dump left empty come from the game's localization, names-extra.json)
has(chr(2051, view0([2051, 3020])), '보스 혐오스러운 덩어리 글러치', 'a seen boss: its game name (Names/SlimeBoss, names-extra.json)');
hasNot(chr(152, view0([152])), /SnakeBoss|미끼:|Sea/, 'bait: no unseen boss name, no region, no empty bait line');
hasNot(chr(153, view0([153])), /Hydra|미끼:|Nature/, 'hydra bait: the same');
// station: recipe conditions only for a seen station; every alternative is said; a boss is named only when seen
const pod = Object.keys(g.nodes).find((k) => (g.nodes[k].facts?.base?.crafting?.recipes || []).some((r) => r.availableIf?.some((a) => a.kind === 'bossKilled')));
const podId = g.nodes[pod].id, podSeen = view0([podId]);
const condLines = (v) => text([...kg.factLines(g, pod, v), ...kg.station(g, pod, v)].filter((l) => l.startsWith('제작이 열리는 조건')));
has(condLines(podSeen), '조건을 채워야 열리는 레시피가', 'seen station: says some recipes need a condition');
has(condLines(podSeen), '어떤 콘텐츠 묶음이 꺼져 있을 때 또는 아직 못 본 보스를 잡은 세계', 'N9 every alternative of the condition is said ("또는"), an unseen boss without its name');
const bossNames = /BirdBoss|OctopusBoss|ScarabBoss|HydraBoss|새 보스|문어 보스|풍뎅이 보스|히드라/;
hasNot(condLines(podSeen), bossNames, 'N9 seen station, bosses unseen: no boss is named in the condition lines');
hasNot(condLines(view0([podId], [3090, 3110, 3131, 3145, 3146, 3147])), bossNames, 'N9 bosses open another way but never seen are not named either');
has(condLines(view0([podId, 3090])), '어떤 콘텐츠 묶음이 꺼져 있을 때 또는 하늘 거인 아제오스를 잡은 세계', 'N9 the boss is named once it was seen');
hasNot(condLines(view0([podId, 3090])), /OctopusBoss|ScarabBoss|HydraBoss/, 'N9 and only that boss');
ok(!kg.factLines(g, pod, view0([3050])).some((l) => l.includes('제작이 열리는 조건')), 'station not open: no conditions');
has(text(kg.uses(g, pod, null)), '(birdBoss)를 잡은 세계', 'developer: the conditions in full');
// a monster named by another object's fact: only when seen (open another way is not enough)
hasNot(chr(2051, view0([2051], [3020, 3025])), /SlimeBoss|KingSlime/, 'N9 a monster that is open but not seen is not named by another object\'s line');
has(text(kg.factLines(g, 'o:3906', null).filter((l) => l.startsWith('상인:'))), '방호 투구', 'the developer sees the merchant\'s goods …');
hasNot(text(kg.factLines(g, 'o:3906', null).filter((l) => l.startsWith('상인:'))), /None|#0\b/, 'N9 … without the blank slots');
const [labOpen, labDev] = labelCount();
console.log(`  labels: ${labOpen} a character can read, ${labDev} developer-only`);

console.log('N. second review (2026-11-10): lines that still read wrongly');
// N3 a self-destruct without a tracker enters the state whatever the distance and health
for (const id of [355, 362, 366, 367]) {
  hasNot(chr(id), /가까이 오면 터짐|이 거리 안에 오면|조금이라도 맞은 뒤|체력이 이 비율/, `N3 o:${id} has no tracker: no approach distance or health condition`);
  has(dev(id), '주변을 살피는 장치가 없어 거리·체력 조건 없이 자폭 상태에 들어감', `N3 o:${id}: the developer is told why`);
}
const fused = Object.keys(g.nodes).filter((k) => g.nodes[k].facts?.special?.explodeState?.proximityFuse && g.nodes[k].facts?.behaviour?.detectRadius != null);
ok(fused.every((k) => text(kg.factLines(g, k, ALL)).includes('이 거리 안에 오면 자폭 상태 시작')), `N3 with a tracker (${fused.length} objects) the approach distance is told`);
// N4 an explosive that makes no explosion
const noBoom = Object.keys(g.nodes).filter((k) => g.nodes[k].facts?.special?.explosive?.ignoreExploding);
ok(noBoom.length >= 9 && noBoom.every((k) => !kg.factLines(g, k, ALL).some((l) => l.startsWith('폭발물:'))), `N4 no explosive line for the ${noBoom.length} objects that make no explosion`);
has(dev(1350), '터질 때 이 폭발물은 폭발을 만들지 않음', 'N4 the developer is told');
// N5 no chance of a tile that is "none"
none(/그 확률|^부수기: \(확률|타일 \(확률/, 'N5 no chance without the tile it is the chance of');
hasNot(chr(361), '부서지면 얹히는', 'N5 o:361 leaves no tile');
// N6 a tile is named by its object, not by the type word
none(/번데기|점액 바닥/, 'N6 no tile is called by the chrysalis or slime-ground type word');
for (const id of [5505, 5506, 5504, 5508, 5517]) hasNot(text(kg.factLines(g, `o:${id}`, ALL)), '번데기', `N6 o:${id} ${g.nodes[`o:${id}`].ko} is not a chrysalis`);
has(chr(3004), '까는 타일 산성화된 슬라임 점액', 'N6 the tile laid is named by its object');
hasNot(chr(3004, view0([3004])), '산성화된 슬라임 점액', 'N6 and only when that object is open');
// N7 the bait line is told once the boss was seen
has(chr(152, view0([152, 3148])), '미끼: 끌어들이는 보스 SnakeBossSegment(내부 이름)', 'N7 bait: the boss it draws, when seen');
has(chr(153, view0([153, 3145])), '미끼: 끌어들이는 보스 야생 거인 드루이드라', 'N7 hydra bait: the same');
hasNot(chr(153, view0([153, 3146])), '미끼:', 'N7 another hydra seen does not open it');
hasNot(chr(152, view0([152], [3148])), '미끼:', 'N7 nor a boss that is open but not seen');
// N10
hasNot(chr(3192), /쏘는 탄 0발|0발/, 'N10 no "0 shots" where the shot is set at run time');
has(chr(3192), '탄은 실행 중에 정해져', 'N10 it says so instead');
has(chr(9322), '평소 힘과 켜진 동안 더해지는 힘의 방향이 반대', 'N10 o:9322: pulls, and a push is added while on');
has(chr(2220), '켜진 동안 반지름 안의 대상을 밀어냄', 'N10 a force that only acts while on says so');
none(/수량 값/, 'N10 the merchant quantity number, whose meaning is not known, is not told');
ok(!allLines.some((l) => /모양 사각형/.test(l) && /반지름/.test(l.slice(l.indexOf('면역 구역:'), l.indexOf('덮는 칸')))), 'N10 a rectangular immunity zone has no radius');
ok((chr(6521).match(/레버/g) || []).length === 1, 'N10 lever is said once');
ok((text(kg.factLines(g, 'o:8374', ALL)).match(/쿨다운/g) || []).length === 1, 'N10 the off-hand cooldown is said once');
const halves = Object.keys(g.nodes).filter((k) => kg.factLines(g, k, ALL).some((l) => l.startsWith('박격포:') && l.includes('격노 중에는 쿨다운이 절반')));
ok(halves.length > 0 && halves.every((k) => g.nodes[k].facts?.special?.enrage) && Object.keys(g.nodes).filter((k) => g.nodes[k].facts?.special?.mortarShot && !g.nodes[k].facts.special.enrage).every((k) => !text(kg.factLines(g, k, ALL).filter((l) => !l.startsWith('변종'))).includes('격노 중')), `N10 "half while enraged" only on the ${halves.length} mortar users that have an enrage state`);
has(chr(3180), '한 번에 받는 피해 상한(폭발 피해에는 적용되지 않음) 1', 'N10 the damage cap does not hold for explosions');
// P3 keys read up to the System are open
has(text(allLines), '다른 몬스터 치유: 초당 치유량 ', 'P3 healOther amount per second (read up to the System)');
has(text(allLines), '플레이어의 거리 기반 겨냥 대상에서 빠짐', 'P3 nonHittable');

// The boss health a character reads: the game's rule by the number of players against the four values seen in play, once in a
// result, and nothing of a boss it has not fought itself
for (const [id, players, hp] of [[3020, 5, 6459], [3003, 5, 14617], [3020, 6, 7205], [3003, 6, 15840]]) {
  const v = { ...view0([id], [], { foughtId: [id] }), players };
  ok(kg.healthText(g, `o:${id}`, v).includes(`지금 ${players}명이면 ${hp} `), `health of o:${id} with ${players} players is ${hp}`);
  ok(kg.healthText(g, `o:${id}`, { ...view0([id], []), players }) === '', `seen-only o:${id} hides health`);
}
{
  const v = { ...view0([3020], [], { foughtId: [3020] }), players: 5, hpSeen: new Map([['o:3020', { max: 6459, t: 1797557820 }]]) }, t = text(kg.how(g, 'o:3020', v));
  has(t, '직접 본 최대 6459', 'the health it saw itself stands beside it');
  hasNot(t, '2459', 'the one-player health is not said again'); hasNot(t, '3688', 'nor the hard one'); hasNot(t, '1230', 'nor the casual one');
  ok(kg.healthText(g, 'o:3005', v) === '', 'a boss not seen: no health');
}

console.log('E. leak, exhaustively: a character\'s output does not depend on the numbers of monsters it has not seen');
// The graph with every number of the unseen monsters (and of the projectiles only they shoot) removed must give
// the same character output as the real graph: all uses/how/station of open objects, the rule list and every rule.
function stripped(seenSet) {
  const g2 = kg.indexGraph(JSON.parse(fs.readFileSync(path.join(KG, build, 'graph.json'), 'utf8')));
  kg.applyNames(g2);   // (the same graph as g, names included, only the numbers cut)
  let cut = 0;
  for (const [k, x] of Object.entries(g2.nodes)) {
    if (!k.startsWith('o:')) continue;
    const unseenMonster = x.type === 'Creature' && !seenSet.has(k);
    const onlyTheirs = x.shotBy?.length && x.shotBy.every((s) => g2.nodes[s]?.type === 'Creature' && !seenSet.has(s));
    if (!unseenMonster && !onlyTheirs) continue;
    for (const f of ['facts', 'variants', 'gaps', 'factSrc', 'hp', 'red', 'atk', 'speed', 'wdmg', 'shotBy']) delete x[f];
    cut++;
  }
  return [g2, cut];
}
const creatureIds = Object.values(g.nodes).filter((x) => x.type === 'Creature').map((x) => x.id);
const otherIds = Object.values(g.nodes).filter((x) => x.id > 0 && x.type && x.type !== 'Creature').map((x) => x.id);
const combos = { 'nothing seen': [[], []], 'three things': [[3050, 1500, 4004], [10]], 'test view': [[3050, 3000, 3020, 5513, 4004], [3180, 8003]], 'every object, no monster': [otherIds, []],
  'every object, monsters held not seen': [otherIds, creatureIds], 'every object, half the monsters': [[...otherIds, ...creatureIds.filter((_, i) => i % 2 === 0)], []], 'every object, the other half': [[...otherIds, ...creatureIds.filter((_, i) => i % 2 === 1)], []] };
let outputs = 0;
for (const [name, [seenId, heldId]] of Object.entries(combos)) {
  const v1 = view0(seenId, heldId), [g2, cut] = stripped(v1.seen), v2 = kg.openView(g2, { seenId, heldId, tiles: [], dropSrc: [], dropItem: [] });
  const out = (gg, vv) => { const o = []; for (const k of [...vv.open].sort()) for (const op of ['uses', 'how', 'station']) o.push(`${k} ${op}\n${kg[op](gg, k, vv).join('\n')}`); o.push(kg.rule(gg, '', vv).join('\n')); for (const r of kg.ruleKeys(gg, vv)) o.push(kg.rule(gg, r.slice(2), vv).join('\n')); for (const w of ['피해', '보스', '슬라임', '반지']) { o.push(kg.rule(gg, w, vv).join('\n')); o.push(kg.search(gg, w, vv).lines.join('\n')); } return o; };
  const a = out(g, v1), b = out(g2, v2);
  const diff = a.findIndex((x, i) => x !== b[i]);
  outputs += a.length;
  ok(a.length === b.length && diff < 0, `${name}: ${a.length} outputs equal with ${cut} unseen monsters' numbers removed${diff >= 0 ? `\n      differs at: ${a[diff].slice(0, 300)}` : ''}`);
}
console.log(`  compared ${outputs} outputs`);

console.log('build check (verifyFacts)');
const fake = (inputs) => ({ name: 'x', json: { inputs } });
const same = { 'objects.json': 'a', 'components.jsonl': 'b', 'dump.json': 'c' };
const throws = (f) => { try { f(); return false; } catch { return true; } };
ok(throws(() => verifyFacts([fake(same), fake({ ...same, 'objects.json': 'z' })], { buildid: build })), 'bundles of different inputs are refused');
ok(throws(() => verifyFacts([fake(same)], { buildid: build })), 'bundles that cannot be tied to the build are refused');
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'facts-test-'));
fs.writeFileSync(path.join(tmp, 'code-manifest.json'), JSON.stringify({ steam_buildid: '1' }));
fs.writeFileSync(path.join(tmp, 'raw-hash-after.json'), JSON.stringify([{ Path: 'raw\\objects.json', Hash: 'A' }]));
ok(throws(() => verifyFacts([fake(same)], { buildid: build, sourceRoot: tmp })), 'a source snapshot of another game build is refused');
fs.writeFileSync(path.join(tmp, 'code-manifest.json'), JSON.stringify({ steam_buildid: build }));
ok(verifyFacts([fake(same)], { buildid: build, sourceRoot: tmp }).source.includes(`build ${build}`), 'same build and same raw/objects.json hash: accepted');
fs.rmSync(tmp, { recursive: true, force: true });
ok(g.sources.facts.check?.source || g.sources.facts.check?.dump === 'same', `this graph's facts were checked against the build (${JSON.stringify(g.sources.facts.check?.source || g.sources.facts.check?.dump)})`);

console.log('through the bridge query (memgraph runQuery: what the upper LLM gets)');
const game = M.loadGame(KG);
const q = (op, target, v = view) => M.runQuery({ game, view: v, idx: { ev: [] } }, { q: 'game', op, target }).text;
has(q('uses', 'o:3050'), '공격(근접): 피해 102(보통 난이도; 어려움 2배·캐주얼 절반), 예고 0.35초', 'recall game uses of a seen monster: attack line');
has(q('how', '동굴인'), '쫓기 시작 거리 8칸', 'recall game how by name: chase line');
has(q('uses', 'o:3061', unseen), '열리지 않음', 'recall game uses of an unseen monster: closed');
has(q('uses', 'o:3050, o:5513'), '밟고 있으면', 'several targets in one query');
has(q('rule', '회피'), 'r:f-damage-R03', 'recall game rule finds an open extracted rule');
hasNot(q('rule', '회피'), '참고:', 'recall game rule gives the character text');
hasNot(q('rule', 'f-base-boss-spawn'), 'BossSpawnSystem', 'recall game rule does not give a closed rule');
hasNot(q('rule', '보스 스폰'), /r:f-base-boss-spawn|r:f-base-boss-summon/, 'nor by words');

console.log(fails ? `${fails}/${n} FAILED` : `ALL ${n} FACTS CHECKS OK`);
process.exit(fails ? 1 : 0);
