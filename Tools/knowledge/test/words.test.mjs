// words.test.mjs — the words people use for game knowledge (2026-11-12 기억정비; session 코어키퍼-AI-캐릭터,
// work/2026-11/2026-11-12-기억정비/kg-impl.md): the game's own names the dump left empty (names-extra.json), a full set
// of one material, healing, spacing ("구리검"), cooked dishes. On the real graph (KG_DATA).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import * as kg from '../kg.mjs';

const KG = process.env.KG_DATA || path.join(path.dirname(new URL(import.meta.url).pathname.replace(/^\/(\w:)/, '$1')), '..', 'data');
if (!fs.existsSync(path.join(KG, 'current.txt'))) { console.log(`SKIPPED (no KG data at ${KG})`); process.exit(0); }
const g = kg.loadGraph(KG);
let fails = 0, n = 0;
const ok = (c, m) => { n++; if (!c) fails++; console.log(`  [${c ? 'OK' : 'FAIL'}] ${m}`); };
const text = (l) => (Array.isArray(l) ? l : l.lines).join('\n');
const view = (seenId, heldId = []) => kg.openView(g, { seenId, heldId, tiles: [], dropSrc: [], dropItem: [] });
const key = (name) => Object.keys(g.nodes).find((k) => k.startsWith('o:') && g.nodes[k].name === name);

console.log('names the dump left empty');
ok(g.nodes[key('SlimeBoss')].ko === '혐오스러운 덩어리 글러치', 'a boss: its game name (Names/SlimeBoss)');
ok(g.nodes[key('TheCore')].ko === '코어', 'the Core: MapMarkers/TheCore');
ok(g.nodes[key('CookedPudding')].ko === '푸딩', 'a name the graph has is kept');
ok(g.nodes[key('CookedPuddingRare')].ko === '푸딩(희귀)', 'a rare dish: the plain dish\'s name with its tier');
ok(kg.resolve(g, '희귀 푸딩', null) === key('CookedPuddingRare'), '"희귀 푸딩" finds the rare dish');
ok(kg.resolve(g, '푸딩', null) === key('CookedPudding'), '"푸딩" is still the plain dish');
{
  const raw = JSON.parse(fs.readFileSync(path.join(KG, fs.readFileSync(path.join(KG, 'current.txt'), 'utf8').trim(), 'graph.json'), 'utf8'));
  raw.game.steamBuildId = 'other-build';
  const g2 = kg.indexGraph(raw); kg.applyNames(g2);
  ok(g2.nodes[key('SlimeBoss')].ko === g.nodes[key('SlimeBoss')].ko, 'names-extra.json applies matching ObjectID names across builds');
  const tmp = path.join(os.tmpdir(), `names-extra-${process.pid}.json`);
  fs.writeFileSync(tmp, JSON.stringify({ build: g.game.steamBuildId, names: [{ k: key('CookedPudding'), name: 'CookedPudding', ko: '가짜', term: 'x' }] }));
  const g3 = kg.indexGraph(JSON.parse(fs.readFileSync(path.join(KG, fs.readFileSync(path.join(KG, 'current.txt'), 'utf8').trim(), 'graph.json'), 'utf8')));
  kg.applyNames(g3, tmp); fs.rmSync(tmp);
  ok(g3.nodes[key('CookedPudding')].ko === '푸딩', 'names-extra.json never replaces a name the dump gave');
}

console.log('a full set of one material');
const copper = ['CopperHelm', 'CopperBreastArmor', 'CopperPantsArmor'].map(key);
for (const w of ['구리 풀세트', '구리 한 벌', '구리 세트', '구리풀세트']) {
  const t = text(kg.search(g, w, null));
  ok(copper.every((k) => t.includes(k)) && t.includes('같은 재료의 방어구 칸 전부') && !t.includes(key('CopperSword')), `'${w}': the copper helm, breastplate and pants, no sword`);
}
{
  const t = text(kg.search(g, '구리 풀세트', null));
  ok(/^\s+구리 투구\(CopperHelm\): 만드는 곳 .*구리 모루.* \/ 재료 .*구리 주괴/m.test(t), 'each piece with its station and materials');
  const t2 = text(kg.search(g, '철 풀세트', null));
  ok(['IronHelm', 'IronBreastArmor', 'IronPantsArmor'].map(key).every((k) => t2.includes(k)), 'the same rule for another material (iron)');
  const t3 = text(kg.search(g, '팬더리움 세트', null));
  ok(t3.startsWith("세트 '팬더리움'") && !t3.includes('같은 재료의 방어구'), "'<X> 세트' of a set-bonus group stays the set search");
  ok(text(kg.search(g, '세트', null)).startsWith('세트'), "'세트' alone stays the set list");
  ok(kg.isListWord(g, '구리 풀세트') && kg.isListWord(g, '구리 한 벌'), 'a full set is a list word (how/uses answer it as find does)');
  ok(!kg.isListWord(g, '팬더리움 세트'), 'a set-bonus group name is not made a list word');
  ok(!kg.isListWord(g, '나무 풀세트 아님 단어'), 'other words are not');
  const v = view([1500], [8500].length ? [] : []);   // nothing of copper armor open
  ok(!text(kg.search(g, '구리 풀세트', v)).includes('같은 재료의 방어구') && !copper.some((k) => text(kg.search(g, '구리 풀세트', v)).includes(k)), 'no copper armor open: no full set answer, no piece told (review 1)');
  const v1 = view([8500]);
  const t1 = text(kg.search(g, '구리 풀세트', v1));
  ok(t1.includes(copper[0]) && !t1.includes(copper[1]) && /갑옷: 열린 것 가운데 없음/.test(t1), 'one piece open: that piece, the other slots none open');
}

console.log('healing');
{
  const vh = view([8003, 8500, 8600, 8700, 5500]);   // a character that saw heart berries, mushrooms and copper armor
  const t = text(kg.search(g, '체력 회복', vh));
  ok(t.includes(key('HeartBerry')) && t.includes('먹으면 체력이 차는 것'), "'체력 회복': foods that heal (heart berry)");
  ok(!t.includes(`${copper[0]} `), "'체력 회복': not the copper helm (maximum health only)");
  ok(text(kg.search(g, '회복템', vh)).includes(key('HeartBerry')), "'회복템' too");
  const ring = text(kg.search(g, '반지 회복', null));
  ok(/1초마다 체력|공격 시 체력/.test(ring) && !/^\s+o:\d+ [^\n]*Lv\d+ [^\n]*\[반지\] 최대 체력 \+\d+(, 방어력 \+\d+)?$/m.test(ring), "'반지 회복': rings that heal, not rings with only maximum health");
  ok(text(kg.search(g, '최대 체력', vh)).includes(copper[0]), "'최대 체력' still finds maximum health armor");
  ok(!/마나/.test(text(kg.search(g, '체력 회복', null)).split('장비 효과로')[1]?.split('\n').slice(1).join('\n').match(/1초마다 \+[\d.]+ 마나$/m)?.[0] || ''), 'mana regeneration is not healing');
}

console.log('spacing');
ok(kg.resolve(g, '구리검', null) === key('CopperSword'), "'구리검' is 구리 검");
ok(kg.resolve(g, '구리 검', null) === key('CopperSword'), "'구리 검' as before");
ok(kg.find(g, '구리검', null).includes(key('CopperSword')), "find '구리검'");
ok(text(kg.search(g, '구리검', null)).includes(key('CopperSword')), "search '구리검'");

console.log('cooked dishes');
{
  const rare = key('CookedPuddingRare');
  const h = kg.how(g, rare, null);
  ok(h.some((l) => l.startsWith('요리: 요리 솥')) && h.some((l) => /푸딩\(CookedPudding\)의 희귀 등급/.test(l)), 'how of a rare dish: made by cooking, the rare tier of pudding');
  ok(!h.includes('(아는 얻는 법 없음)'), 'no "nothing known" line then');
  const v = view([], [9551]);
  ok(kg.how(g, rare, v).some((l) => l.startsWith('요리: 요리 제작대(아직 본 적 없음)')), 'a character that has not seen a cooking pot is not told its name');
  ok(!kg.how(g, key('CopperSword'), null).some((l) => l.startsWith('요리:')), 'other things: no cooking line');
}

console.log('review 1 (2026-11-12)');
{
  // 1 slot and set words are no material
  for (const w of ['방어구 세트', '갑옷 세트', '투구 세트']) {
    const t = text(kg.search(g, w, null));
    ok(/^세트: \d+개/.test(t) && !t.includes('같은 재료의 방어구'), `1 '${w}': the set list as before, not a full set`);
  }
  // 2 spacing only across whole words, never for effect words
  const nameKey = (ko) => Object.keys(g.nodes).find((k) => k.startsWith('o:') && g.nodes[k].ko === ko);
  for (const [w, ko] of [['피해', '피 해골'], ['대상', '고대 상자'], ['시작', '낚시 작업대'], ['인해', '동굴인 해골']]) {
    const k = nameKey(ko);
    ok(k && !kg.find(g, w, null).includes(k) && kg.resolve(g, w, null) !== k && !text(kg.search(g, w, null)).includes(`${k} `), `2 '${w}' is not ${ko}`);
  }
  // 3 a material not open to the character: the old answer, not "0개(열린 것)"
  const novice = view([3050, 1500, 4004]);
  const pt = text(kg.search(g, '팬더리움 풀세트', novice));
  ok(!pt.includes('같은 재료의 방어구') && !/0개\(열린 것\)/.test(pt) && !pt.includes('팬더리움 투구'), '3 unseen 팬더리움 풀세트: nothing told of it');
  // 4 '철' is not '철제': '철 세트' answers the iron armor
  const iron = view([8504, 8604, 8704, 4004]);
  const it = text(kg.search(g, '철 세트', iron));
  ok(it.includes('같은 재료의 방어구') && ['IronHelm', 'IronBreastArmor', 'IronPantsArmor'].map(key).every((k) => it.includes(k)), "4 '철 세트': the iron armor (not an empty set search)");
  ok(text(kg.search(g, '철제 세트', iron)).startsWith("세트 '철제'"), "4 '철제 세트' (the set-bonus group's own name): the set search");
  // 5 healing by the effect kind: not 'Health' in other names
  const cond = (nm) => Object.keys(g.nodes).find((k) => k.startsWith('c:') && g.nodes[k].name === nm);
  for (const nm of ['GainArmorAtLowHealth', 'GainAttackSpeedFromMissingHealth', 'ChanceOnHitToKillTargetWithLowerHealth', 'WellFedHealthIncrease', 'StarvingHealthDecrease', 'ReducedMagicBarrierRegenDelayPercentage', 'IncreasedMaxHealth', 'IncreasedManaRegen'])
    if (cond(nm)) ok(!kg.isHealCond(g, cond(nm)), `5 ${nm} is not healing`);
  for (const nm of ['HealOverTime', 'LifeOnHit', 'LifeOnMinionHit', 'LifeOnPetHit', 'HealthAddition', 'HealthAdditionPercentage', 'GainHealthRegenWhileBelowHalfHealth', 'ChanceToRestoreHealthOnMeleeHit'])
    if (cond(nm)) ok(kg.isHealCond(g, cond(nm)), `5 ${nm} is healing`);
  // 6 '마나 회복' is no health: the old text comparison, many items (not one pajama hat)
  const mr = kg.search(g, '마나 회복', null);
  ok(mr.hits > 1 && !mr.lines[0].includes('체력을 채우는 것'), "6 '마나 회복': not the healing list");
  ok(!kg.search(g, '마나 재생', null).lines[0].includes('체력을 채우는 것'), "6 '마나 재생' too");
  // (should-fix) a space before the set word: '카세트', '선셋' are no sets
  for (const w of ['카세트', '선셋']) ok(!text(kg.search(g, w, null)).includes('같은 재료의 방어구') && !kg.isListWord(g, w), `'${w}' is no full set`);
}

console.log(fails ? `FAILED ${fails} of ${n}` : `ALL ${n} WORD CHECKS OK`);
process.exit(fails ? 1 : 0);
