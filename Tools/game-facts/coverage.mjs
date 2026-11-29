// 전수 점검표 (연결-설계.md 3.3): 추출 JSON과 dump에서, 지금 판단 입력이 낼 수 있는 사실과 자료 층(AIGameFacts)이
// 더해 줄 수 있는 사실, 비는 칸을 표로 만든다. 모델이 받는 문장은 건드리지 않는다 — 다음 단계 문구 작업의 범위표다.
//   node Tools/game-facts/coverage.mjs [--facts <folder>]... [--dump <dump.json>] [--out <folder>]
// 결과: <out>/점검표.md, <out>/점검표.json (기본 <정보추출 폴더>/점검표, 저장소 밖).
import fs from 'node:fs';
import path from 'node:path';
import { args, load, key, BUNDLES } from './inputs.mjs';
import { buildModel, contentHash, liveAttackFacts } from './model.mjs';

const a = args(process.argv.slice(2));
let input;
try { input = load(a); } catch (e) { console.log(`COVERAGE FAILED: ${e.message}`); process.exit(1); }
if (input.skip) { console.log(`COVERAGE SKIPPED: the extraction is not on this machine (none of ${input.dirs.join(' ; ')})`); process.exit(0); }
const model = buildModel(input);
input.inputHash = contentHash(model);
const { bundles, dump } = input;
const outDir = a.out || path.join(path.dirname(path.dirname(input.files[BUNDLES.damage].path)), '점검표');

// ---- 생물 ----
// 지금의 전조 문장(AIFightSkill.cs AIEnemyTell.KindOf → Core/AIAttackTell.cs)은 적 하나에 공격 한 종류만 다룬다:
// 돌진 → 근접 → 점프 → 원거리 순서로 처음 걸리는 것, 그리고 접촉 피해(TouchAttackCD)의 닿는 거리.
// 여기서는 추출의 켜진 공격 컴포넌트로 그 판정을 흉내 낸다(실행 중 ECS 컴포넌트가 아니라 원본 컴포넌트 기준 — 추정).
const TELL_ORDER = ['charge', 'melee', 'jump', 'range'];
const TELL_KO = { charge: '돌진', melee: '근접', jump: '점프', range: '원거리', touch: '접촉' };
const reasonsOf = new Map();
for (const [b, j] of [['monster-attacks', bundles.attacks], ['몬스터-특수공격', bundles.special], ['몬스터-행동', bundles.behaviour]])
  for (const u of j.unresolved || []) { const k = key(u.id, u.var); if (!reasonsOf.has(k)) reasonsOf.set(k, new Set()); reasonsOf.get(k).add(`${u.reason}(${b})`); }
const withoutAttack = new Map(bundles.attacks.creaturesWithoutAttack.map(o => [key(o.id, o.var), o]));
const behaviourKeys = new Set(bundles.behaviour.objects.map(o => key(o.id, o.var)));

function creatureRow(o) {
  const k = key(o.id, o.var);
  const m = model.monsters.get(k) || null;
  const dupN = model.dups.get(k) || 0;
  const kinds = m ? m.attacks.map(x => x.kind) : [];
  const tellKind = TELL_ORDER.find(t => kinds.includes(t)) || null;
  const touch = kinds.includes('touch');
  // 전조가 다루지 않는 공격: 전조가 고른 한 종류(그 첫 컴포넌트)와 접촉 말고 나머지
  const untold = []; let told = false;
  if (m) for (const x of m.attacks) {
    if (x.kind === tellKind && !told) { told = true; continue; }
    if (x.kind === 'touch') continue;
    untold.push(x.kind);
  }
  const attackFacts = m ? m.attacks.map(x => ({ kind: x.kind, damage: x.damage, timed: x.tell !== null, disabled: x.disabled === true, runtimeMayDiffer: x.runtime, difficulty: x.diff })) : [];
  const marked = m ? { disabled: m.attacks.filter(x => x.disabled === true).length + m.patterns.filter(x => x.disabled === true).length, runtimeMayDiffer: m.attacks.filter(x => x.runtime).length + m.patterns.filter(x => x.runtime).length + (m.mortar && m.mortar.runtime ? 1 : 0) + m.explosions.filter(x => x.runtime).length } : { disabled: 0, runtimeMayDiffer: 0 };
  const special = m ? { mortar: !!m.mortar, explosions: m.explosions.length, enrage: !!m.enrage, phase: !!m.phase, patternDamages: m.patterns.length, patternDamageMissing: m.patterns.filter(p => p.damage === null).length } : null;
  const behaviour = m && m.inBehaviour ? { walk: m.walk, chase: m.chase, chaseStart: m.chaseStart, chaseNever: m.chaseNever, cap: m.capKnown ? m.cap : undefined, flying: m.flying, enemy: m.enemy,
    immunities: [m.immunePush && '밀침', m.immuneRanged && '원거리', m.playerOnly && '플레이어만 공격 가능', m.nonHittable && '맞지 않음', m.immuneDefault && `피해 면역(${m.immuneDefault})`].filter(Boolean) } : null;
  const hasAttackFacts = !!m && liveAttackFacts(m);   // 꺼진 공격만 있는 것은 공격 사실로 세지 않는다
  const gaps = [];
  if (dupN) gaps.push(`원본이 ${dupN}개(같은 번호·변종) — 자료 층은 값을 주지 않음`);
  else if (!m) gaps.push('추출 묶음 어디에도 없음');
  else {
    if (!hasAttackFacts) gaps.push(withoutAttack.has(k) ? '공격 컴포넌트 없음(공격 사실 없음)' : marked.disabled ? '공격이 원본에서 꺼져 있음(값은 있으나 피해를 주지 않음)' : '공격 컴포넌트는 있으나 추출에 정리된 공격 값이 없음(보스 컴포넌트뿐)');
    else if (marked.disabled) gaps.push(`꺼진 공격 ${marked.disabled}건`);
    if (marked.runtimeMayDiffer) gaps.push(`실행 중 달라질 수 있는 값 ${marked.runtimeMayDiffer}건`);
    const noDamage = m.attacks.filter(x => x.damage === null).map(x => x.kind);
    if (noDamage.length) gaps.push(`피해 값 없음: ${noDamage.join(', ')}`);
    if (special && special.patternDamageMissing) gaps.push(`패턴 피해 값 없음 ${special.patternDamageMissing}건`);
    if (!m.inBehaviour) gaps.push('행동 묶음에 없음');
    else {
      if (m.walk === null) gaps.push('걷기 칸/초 없음');
      if (m.chase === null) gaps.push('쫓기 사실 없음');
    }
  }
  if (!o.ko) gaps.push('한국어 이름 없음');
  return { id: o.id, var: o.var, ko: o.ko || '', en: o.en || '', tellKind, tellTouch: touch, tellCovers: !!tellKind || touch, tellUnknown: dupN > 0, untold, attackFacts, marked, special, behaviour, hasAttackFacts,
    inBehaviour: behaviourKeys.has(k), duplicateSources: dupN, gaps, unresolved: [...(reasonsOf.get(k) || [])].sort() };
}
const byKey = (x, y) => x.id - y.id || x.var - y.var;
const creatures = dump.objects.filter(o => o.type === 'Creature').sort(byKey).map(creatureRow);

const count = f => creatures.filter(f).length;
const tally = (rows, f) => { const m = {}; for (const r of rows) for (const x of [].concat(f(r))) m[x] = (m[x] || 0) + 1; return m; };
const noFactsReason = r => (r.duplicateSources ? '원본이 여러 개(중복 키)' : r.gaps.find(g => /공격|추출/.test(g)) || '그 밖');
const creatureSummary = {
  total: creatures.length,
  tellCovers: count(r => r.tellCovers),
  tellByKind: tally(creatures.filter(r => r.tellKind), r => r.tellKind),
  tellTouchOnly: count(r => !r.tellKind && r.tellTouch),
  tellUnknownDuplicate: count(r => r.tellUnknown),
  tellNotCovered: count(r => !r.tellCovers && !r.tellUnknown),
  tellHasUntoldAttacks: count(r => r.tellCovers && r.untold.length > 0),
  factsFillable: count(r => r.hasAttackFacts),
  factsFillableNotTold: count(r => r.hasAttackFacts && !r.tellCovers && !r.tellUnknown),
  toldButNoStaticFacts: count(r => r.tellCovers && !r.hasAttackFacts),
  behaviourFacts: count(r => !!r.behaviour),
  walkSpeed: count(r => r.behaviour && r.behaviour.walk !== null),
  chaseFacts: count(r => r.behaviour && r.behaviour.chase !== null),
  stillEmpty: count(r => !r.hasAttackFacts),
  stillEmptyByReason: tally(creatures.filter(r => !r.hasAttackFacts), noFactsReason),
  attackDamageMissing: count(r => r.gaps.some(g => /^피해 값 없음/.test(g))),
  hasDisabledAttack: count(r => r.marked.disabled > 0),
  hasRuntimeMayDiffer: count(r => r.marked.runtimeMayDiffer > 0),
  noKoName: count(r => !r.ko),
};

// ---- Creature가 아닌데 자료 층에 공격 사실이 있는 물체 (함정·펫·보스 부위 등) ----
const dumpByKey = new Map(dump.objects.map(o => [key(o.id, o.var), o]));
const otherWithFacts = {};
for (const m of model.monsters.values()) {
  const d = dumpByKey.get(key(m.id, m.var));
  const type = d ? d.type : '(dump 없음)';
  if (type === 'Creature') continue;
  if (!liveAttackFacts(m)) continue;
  otherWithFacts[type] = (otherWithFacts[type] || 0) + 1;
}

// ---- 물건 ----
// 효과 문구: 그 물건이 주는 효과(dump의 equip = 착용 효과, eat = 먹을 때 효과; 효과 번호 0은 뺀다)마다
// 피해-계산 conditions에 한국어 문구 틀(ko)이 있는가.
const condKo = new Map(bundles.damage.conditions.map(c => [c.id, c]));
const GROUPS = [
  ['음식', ['Eatable']],
  ['무기', ['MeleeWeapon', 'RangeWeapon', 'ThrowingWeapon', 'SummoningWeapon', 'BeamWeapon']],
  ['방어구·장신구', ['Helm', 'BreastArmor', 'PantsArmor', 'Necklace', 'Ring', 'Offhand', 'Lantern', 'Bag', 'Pouch']],
  ['도구', ['Shovel', 'MiningPick', 'Hoe', 'WaterCan', 'Bucket', 'BugNet', 'Seeder', 'FishingRod', 'Sledge', 'RoofingTool', 'DrillTool', 'PaintTool']],
  ['설치물', ['PlaceablePrefab']],
];
const groupOf = new Map(GROUPS.flatMap(([g, ts]) => ts.map(t => [t, g])));
function itemRow(o) {
  const ids = [...new Set([...(o.equip || []), ...(o.eat || [])].map(e => e[0]).filter(id => id !== 0))];
  const noText = ids.filter(id => !(condKo.get(id) && condKo.get(id).ko));
  const unitUnknown = ids.filter(id => !condKo.get(id) || condKo.get(id).unit === 'unknown');
  return { id: o.id, var: o.var, type: o.type, ko: o.ko || '', en: o.en || '', effects: ids.length, effectsNoText: noText, effectsUnitUnknown: unitUnknown, hasDesc: !!o.descKo };
}
const items = dump.objects.filter(o => o.type !== 'Creature').sort(byKey).map(itemRow);
function itemStats(rows) {
  return {
    total: rows.length,
    nameMissing: rows.filter(r => !r.ko).length,
    withEffects: rows.filter(r => r.effects > 0).length,
    effectTextComplete: rows.filter(r => r.effects > 0 && r.effectsNoText.length === 0).length,
    effectTextMissing: rows.filter(r => r.effectsNoText.length > 0).length,
    effectUnitUnknown: rows.filter(r => r.effectsUnitUnknown.length > 0).length,
    noEffects: rows.filter(r => r.effects === 0).length,
    descMissing: rows.filter(r => !r.hasDesc).length,
  };
}
const types = [...new Set(items.map(r => r.type))].sort();
const itemsByType = Object.fromEntries(types.map(t => [t, itemStats(items.filter(r => r.type === t))]));
const itemsByGroup = Object.fromEntries([...GROUPS.map(([g]) => g), '그 밖'].map(g => [g, itemStats(items.filter(r => (groupOf.get(r.type) || '그 밖') === g))]));
const missingTextConditions = tally(items, r => r.effectsNoText.map(id => `${id} ${condKo.get(id) ? condKo.get(id).name : '?'}`));

// ---- 효과·타일 ----
const conditionSummary = {
  total: model.conditions.length,
  koMissing: model.conditions.filter(c => !c.ko).length,
  byUnit: tally(bundles.damage.conditions, c => c.unit),
};
const tileSummary = { keys: model.tiles.size, withEffects: [...model.tiles.values()].filter(t => t.effects.length).length };

// ---- 쓰기 ----
const json = { version: 1, inputHash: input.inputHash, inputs: Object.fromEntries(Object.entries(input.files).map(([n, f]) => [n, f.sha256])),
  creatureSummary, creatures, otherObjectsWithAttackFacts: otherWithFacts, itemsByGroup, itemsByType, missingTextConditions,
  itemsNameMissing: items.filter(r => !r.ko).map(r => ({ id: r.id, var: r.var, type: r.type })),
  itemsEffectTextMissing: items.filter(r => r.effectsNoText.length).map(r => ({ id: r.id, var: r.var, type: r.type, ko: r.ko, conditions: r.effectsNoText })),
  conditionSummary, tileSummary, duplicateKeys: [...model.dups].map(([k, n]) => ({ key: k, sources: n })), buildWarnings: model.warnings };

const dash = s => (s === '' || s === null || s === undefined ? '–' : s);
const n = v => (v === null || v === undefined ? '–' : String(v));
const kv = o => Object.entries(o).sort((x, y) => y[1] - x[1]).map(([k, v]) => `${k} ${v}`).join(', ') || '없음';
const tellText = r => (r.tellUnknown ? '모름(중복 키)' : r.tellKind ? TELL_KO[r.tellKind] + (r.tellTouch ? '+접촉' : '') : r.tellTouch ? '접촉만' : '없음');
const attackText = r => r.attackFacts.map(x => `${x.kind} ${n(x.damage)}${x.timed ? '' : '*'}${x.disabled ? '(꺼짐)' : ''}${x.runtimeMayDiffer ? '~' : ''}`).join(', ') || '–';
const specialText = r => { const s = r.special; if (!s) return '–'; return [s.mortar && '박격포', s.explosions && `폭발 ${s.explosions}`, s.enrage && '격노', s.phase && '단계', s.patternDamages && `패턴 피해 ${s.patternDamages}`].filter(Boolean).join(', ') || '–'; };
const behaviourText = r => { const b = r.behaviour; if (!b) return '–'; return [`걷기 ${n(b.walk)}`, `쫓기 ${n(b.chase)}`, `시작 ${n(b.chaseStart)}`, b.chaseNever === null ? null : b.chaseNever ? '포기 안 함' : '포기함', b.cap !== undefined && `상한 ${n(b.cap)}`, b.flying && '비행', ...b.immunities].filter(Boolean).join(', '); };
const s = creatureSummary;
const statRow = (name, t) => `| ${name} | ${t.total} | ${t.nameMissing} | ${t.withEffects} | ${t.effectTextComplete} | ${t.effectTextMissing} | ${t.effectUnitUnknown} | ${t.noEffects} | ${t.descMissing} |`;
const md = `# 전수 점검표 — 지금 주는 정보와 자료 층 (자동 생성)

\`Tools/game-facts/coverage.mjs\`가 추출 JSON 여덟 묶음과 dump에서 만든다. 손으로 고치지 않는다. 입력 해시 \`${input.inputHash}\`.
이 표는 다음 단계(문구 작업)의 범위를 정하는 자료다. 모델이 받는 문장은 이번 단계에서 바뀌지 않았다.

## 1. 요약

### 생물 (dump 종류 Creature, ${s.total}종 — 번호·변종 단위)

| 항목 | 수 |
|---|---|
| 지금 전조 문장이 다루는 생물 (돌진·근접·점프·원거리 가운데 하나, 또는 접촉) | ${s.tellCovers} (${kv(s.tellByKind)}${s.tellTouchOnly ? `, 접촉만 ${s.tellTouchOnly}` : ''}) |
| 전조가 다루지 않는 생물 (공격 컴포넌트가 없거나 네 종류·접촉이 아님) | ${s.tellNotCovered} |
| 판정하지 않은 생물 (중복 키 — 공격 컴포넌트가 붙어 있어 실행 중에는 전조가 다룰 수 있음) | ${s.tellUnknownDuplicate} |
| 전조가 다루는 생물 가운데 전조가 다루지 않는 공격이 더 있는 생물 | ${s.tellHasUntoldAttacks} |
| 자료 층에 공격 사실이 있는 생물 (공격·패턴 피해·박격포·폭발 가운데 하나 이상, 꺼진 공격은 빼고) | ${s.factsFillable} |
| 그 가운데 지금 전조가 전혀 다루지 않는 생물 (중복 키 제외) | ${s.factsFillableNotTold} |
| 자료 층에 행동 사실이 있는 생물 | ${s.behaviourFacts} (걷기 칸/초 ${s.walkSpeed}, 쫓기 ${s.chaseFacts}) |
| 여전히 공격 사실이 비는 생물 | ${s.stillEmpty} (${kv(s.stillEmptyByReason)}) |
| 공격은 있으나 피해 값이 없는 공격이 있는 생물 | ${s.attackDamageMissing} |
| 원본에서 꺼진 공격이 있는 생물 | ${s.hasDisabledAttack} |
| 실행 중 달라질 수 있다고 표시된 값이 있는 생물 | ${s.hasRuntimeMayDiffer} |
| 한국어 이름이 없는 생물 | ${s.noKoName} |

- "지금 전조 문장이 다루는가"는 \`AIEnemyTell.KindOf\`의 순서(돌진 → 근접 → 점프 → 원거리, 처음 걸리는 한 종류 + 접촉)를 추출의 켜진 공격 컴포넌트에 적용한 것이다. 실행 중 판정은 ECS 컴포넌트를 보므로 이 열은 **추정**이다.
- 지금 전조 문장이 내는 것: 공격 종류, 사거리, 예고 시간, (근접) 맞는 시점, 남은 쿨다운, 지금 단계. 실행 중 그 개체에서 읽는다.
- 자료 층이 더해 줄 수 있는 것: 피해, 공격 길이, 쿨다운 범위, 판정 반지름, 연타 수, 탄 번호, 전조가 고르지 않은 나머지 공격, 박격포·폭발·격노·단계·보스 패턴 피해, 걷기·쫓기 칸/초, 쫓기 시작 거리·포기 여부, 피해 상한, 비행·면역·적 표지.
- Creature가 아닌데 자료 층에 공격 사실이 있는 물체: ${kv(otherWithFacts)}.
- 생물에 걸린 추출 미해결 이유(생물 수): ${kv(tally(creatures, r => r.unresolved))}.

### 물건 (dump의 Creature 아닌 ${items.length}항목)

효과 = dump의 착용 효과(\`equip\`)와 먹을 때 효과(\`eat\`)의 효과 번호(0 제외). 효과 문구 = 피해-계산 \`conditions\`의 한국어 문구 틀.

| 묶음 | 전체 | 이름 없음 | 효과 있음 | 효과 문구 모두 있음 | 효과 문구 빠진 것 있음 | 단위 미확인 효과 있음 | 효과 없음 | 설명 문구 없음 |
|---|---|---|---|---|---|---|---|---|
${[...GROUPS.map(([g]) => g), '그 밖'].map(g => statRow(g, itemsByGroup[g])).join('\n')}

묶음: ${GROUPS.map(([g, ts]) => `${g} = ${ts.join(', ')}`).join(' / ')} / 그 밖 = 나머지 종류.

문구 틀이 없는 효과 번호(그 효과를 주는 물건 수): ${kv(missingTextConditions)}.

### 효과·타일

- 효과 ${conditionSummary.total}종: 한국어 문구 틀 없음 ${conditionSummary.koMissing}종. 단위: ${kv(conditionSummary.byUnit)}.
- 타일 (종류, 세트) ${tileSummary.keys}개: 밟는 효과가 있는 것 ${tileSummary.withEffects}개.
- 같은 번호·변종에 원본이 여러 개인 키 ${model.dups.size}개: 자료 층은 "원본이 여러 개"라고만 답한다.

## 2. 생물 전체

공격 열: \`종류 피해\`. \`*\`는 시간·사거리 요약이 없는 공격(피해만), \`(꺼짐)\`은 원본에서 꺼진 공격, \`~\`는 실행 중 달라질 수 있는 값, \`–\`는 값 없음. 속도는 칸/초, 거리는 칸.

| 번호 | 한국어 | 영어 | 지금 전조 | 전조가 안 다루는 공격 | 자료 층: 공격 | 자료 층: 특수 | 자료 층: 행동 | 비는 칸 |
|---|---|---|---|---|---|---|---|---|
${creatures.map(r => `| ${r.id}:${r.var} | ${dash(r.ko)} | ${dash(r.en)} | ${tellText(r)} | ${r.untold.join(', ') || '–'} | ${attackText(r)} | ${specialText(r)} | ${behaviourText(r)} | ${r.gaps.join('; ') || '–'} |`).join('\n')}

## 3. 물건 종류별

| 종류 | 전체 | 이름 없음 | 효과 있음 | 효과 문구 모두 있음 | 효과 문구 빠진 것 있음 | 단위 미확인 효과 있음 | 효과 없음 | 설명 문구 없음 |
|---|---|---|---|---|---|---|---|---|
${types.map(t => statRow(`${t} (${groupOf.get(t) || '그 밖'})`, itemsByType[t])).join('\n')}

물건별 목록(이름 없는 것, 효과 문구가 빠진 것)은 \`점검표.json\`의 \`itemsNameMissing\`, \`itemsEffectTextMissing\`에 있다.
`;
fs.mkdirSync(outDir, { recursive: true });
fs.writeFileSync(path.join(outDir, '점검표.json'), JSON.stringify(json, null, 1) + '\n');
fs.writeFileSync(path.join(outDir, '점검표.md'), md);
console.log(`COVERAGE WRITTEN: ${outDir}`);
console.log(JSON.stringify({ creatureSummary, itemsByGroup, conditionSummary, tileSummary, otherWithFacts, missingTextConditions }, null, 1));
