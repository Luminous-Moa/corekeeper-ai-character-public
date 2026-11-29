// Reuse the pinned installation extraction (게임원본-상호작용), without running the game.
// node extract-gear.mjs --source <that folder> --out <gear.json> [--game <install>]
// The raw authoring links/settings are static facts, not proof of a runtime action. Numeric settings stay developer-only.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
const args = Object.fromEntries(process.argv.slice(2).reduce((a, x, i, xs) => x.startsWith('--') ? [...a, [x.slice(2), xs[i + 1]]] : a, []));
if (!args.source || !args.out) throw new Error('--source and --out are required');
const root = path.resolve(args.source), game = args.game || 'C:/Program Files (x86)/Steam/steamapps/common/Core Keeper';
const read = (p) => fs.readFileSync(p, 'utf8');
const json = (p) => JSON.parse(read(p).replace(/([:\[,]\s*)-?(?:Infinity|NaN)(?=\s*[,}\]])/g, '$1null'));
const sha = (p) => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex');
const cm = json(path.join(root, 'code-manifest.json'));
const manifest = read(path.join(game, '../../appmanifest_1621690.acf'));
const build = manifest.match(/"buildid"\s+"(\d+)"/)?.[1];
if (build !== cm.steam_buildid) throw new Error(`code snapshot build ${cm.steam_buildid} differs from install ${build}`);
const sources = {};
function code(rel) {
  const f = path.join(root, 'code', rel), h = sha(f);
  if (cm.outputs_sha256[rel] !== h) throw new Error(`pinned code differs: ${rel}`);
  const asm = rel.split('/')[0] + '.dll', dll = path.join(game, 'CoreKeeper_Data/Managed', asm);
  if (sha(dll) !== cm.inputs_sha256[asm]) throw new Error(`installed DLL differs: ${asm}`);
  sources[rel] = h;
  return read(f);
}
function enumeration(rel) {
  const t = code(rel), body = t.slice(t.indexOf('{') + 1, t.lastIndexOf('}'));
  let id = -1;
  return Object.fromEntries(body.split(',').map((s) => s.trim()).filter(Boolean).map((s) => {
    const m = /^(\w+)(?:\s*=\s*(\d+))?$/.exec(s);
    if (!m) throw new Error(`unsupported enum ${rel}: ${s}`);
    id = m[2] ? +m[2] : id + 1;
    return [id, m[1]];
  }));
}
const talents = enumeration('Pug.Base/PetTalent.cs');
const secondaryTerms = enumeration('Pug.Base/SecondaryUseTerm.cs');
const mechanics = enumeration('Pug.Base/SecondaryUseMechanic.cs');
const petCode = code('Pug.Other/PetExtensions.cs');
const maxLevel = +petCode.match(/maxLevel\s*=\s*(\d+)/)?.[1];
const factor = petCode.match(/petType == PetType.Melee\) \? ([\d.]+)f : ([\d.]+)f/);
const power = +petCode.match(/math.pow\(GetLevelFromXP\(petExperience\), ([\d.]+)f\)/)?.[1];
if (!maxLevel || !factor || !power) throw new Error('PetExtensions damage formula not recognized');
const roundEven = (x) => x % 1 === .5 ? Math.round(x / 2) * 2 : Math.round(x);
const damage = (f) => Array.from({ length: maxLevel }, (_, i) => roundEven(Math.fround(Math.fround(Math.pow(i + 1, Math.fround(power))) * Math.fround(f))));
const petDamage = { maxLevel, power, factors: { Melee: +factor[1], Range: +factor[2] }, Melee: damage(+factor[1]), Range: damage(+factor[2]) };
// Read and pin the code used to interpret the static authoring configuration and to police visibility.
for (const rel of ['Pug.Base/PetInfosTable.cs', 'Pug.Other/PetTalentUIElement.cs', 'Pug.Other/SlotUIBase.cs',
  'Pug.Other/EquipmentSlot.cs', 'Pug.Other/PlayerEquipment/QueueHitSystem.cs',
  'Pug.Other/PlayerEquipment/PlayerAttackRoutineSystem.cs', 'Pug.Other/PlayerEquipment/RangeWeaponSpawnProjectileSystem.cs',
  'Pug.ECS.Authoring/SecondaryUseAuthoring.cs', 'Pug.ECS.Conversion/DropLootConverter.cs',
  'Pug.Other/CastingOpenItemResultEvaluationSystem.cs', 'Pug.ECS.Conversion/WarmupConverter.cs',
  'Pug.ECS.Conversion/MeleeAttackStateConverter.cs', 'Pug.Other/MinionExtensions.cs']) code(rel);
const damageCode = code('Pug.Other/EntityUtility.cs');
const effects = enumeration('Pug.Base/ConditionEffect.cs');
const sumMethod = damageCode.slice(damageCode.indexOf('public static void GetAttackerDamageIncrease('));
if (!sumMethod.includes('damageIncreasePercentage = attackerConditions[33].value') ||
    !sumMethod.includes('damageIncreasePercentage += attackerConditions[8].value') ||
    !sumMethod.includes('damageIncreasePercentage += attackerConditions[116].value') ||
    !damageCode.includes('damageIncreasePercentage / 1000f')) throw new Error('damage stage changed; inspect before extracting');
if (effects[33] !== 'AllDamage' || effects[8] !== 'PhysicalMeleeDamage' || effects[116] !== 'MeleeDamage') throw new Error('effect indices changed');
const damageRule = '피해 % 합산 단계: 일반 피해와 공격의 마법/물리 근접/물리 원거리 피해, 그리고 근접/원거리 피해 %를 해당 공격 종류에 따라 더한 뒤 max(1+합/1000, 0)을 곱한다(내부값 100=10%). 예: 일반 +10%와 물리 근접 +20%는 이 단계에서 1.30배. 최종 피해 전체 공식은 아니며, 기본 피해에 더하는 값·치명타·상대 조건·피해 감소·무작위 편차 등 다른 단계는 별도이다. 마법 여부가 종류별 첫 선택보다 우선하고, 뒤의 근접/원거리 분기는 isRanged 기준이다.';
const raw = path.join(root, 'raw');
const objects = json(path.join(raw, 'objects.json'));
const components = new Map(read(path.join(raw, 'components.jsonl')).trim().split(/\r?\n/).map((s) => {
  const x = JSON.parse(s.replace(/([:\[,]\s*)-?(?:Infinity|NaN)(?=\s*[,}\]])/g, '$1null')); return [x.key, x];
}));
const objectsOut = {}, unresolved = [];
const classes = ['SecondaryUseAuthoring', 'LeaveTrailAuthoring', 'WarmupAuthoring', 'AOEAttackAuthoring', 'RangeWeaponAuthoring'];
for (const o of objects.filter((o) => o.variation === 0)) {
  const cs = o.links.filter((l) => l.kind === 'authoringRef').flatMap((l) => l.matches.flatMap((m) => m.components.map((c) => components.get(c.key)).filter(Boolean)));
  const get = (c) => cs.filter((x) => x.script?.class === c && x.data?.m_Enabled !== 0);
  const result = { source: o.sourceKey, components: [] };
  // Keep conflicting source variants unresolved, rather than choosing a prefab silently.
  for (const cls of classes) {
    const xs = get(cls);
    if (xs.length > 1) { unresolved.push([o.objectId, `multiple ${cls}`]); continue; }
    if (!xs.length) continue;
    const x = xs[0], d = { ...x.data };
    for (const k of Object.keys(d)) if (k.startsWith('m_') || k === 'entityMono') delete d[k];
    result.components.push({ type: cls, key: x.key, sha256: x.rawByteSha256, data: d });
  }
  const cast = get('CastItemAuthoring');
  if (cast.length === 1 && cast[0].data.useType === 7) {
    const drops = get('DropLootAuthoring');
    if (drops.length === 1 && drops[0].data.hasLootDropsOnUse) {
      const list = drops[0].data.onUseLootDrops?.lootDrops || [];
      if (list.length === 1 && list[0].chance === 1 && list[0].amount === 1) {
        result.hatches = { pet: list[0].lootDropID, key: drops[0].key, sha256: drops[0].rawByteSha256 };
      } else unresolved.push([o.objectId, 'egg has non-deterministic on-use loot']);
    } else unresolved.push([o.objectId, 'egg has no unique on-use loot authoring']);
  }
  if (get('PetAuthoring').length === 1) {
    const attacks = get('MeleeAttackStateAuthoring');
    if (attacks.length === 1) result.petHits = { hits: attacks[0].data.amountOfHits, key: attacks[0].key };
  }
  if (!result.components.length && !result.hatches && !result.petHits) continue;
  if (objectsOut[o.objectId]) { unresolved.push([o.objectId, 'multiple object sources; omitted']); objectsOut[o.objectId] = null; continue; }
  objectsOut[o.objectId] = result;
}
// Validate the pinned bundle against the current installation. This also ties reused raw records to the installed build.
const im = json(path.join(root, 'inputs/manifest.json'));
const bundle = path.join(game, 'CoreKeeper_Data/StreamingAssets/aa/StandaloneWindows64/defaultlocalgroup_assets_all.bundle');
if (sha(bundle) !== im.files['defaultlocalgroup_assets_all.bundle']) throw new Error('installed authoring bundle differs from the pinned extraction');
const out = { version: 1, build: +build, sources: { root, code: sources, raw: Object.fromEntries(['objects.json', 'components.jsonl'].map((n) => [n, sha(path.join(raw, n))])), bundle: im.files['defaultlocalgroup_assets_all.bundle'] },
  talents, secondaryTerms, mechanics, petDamage, damageRule, objects: Object.fromEntries(Object.entries(objectsOut).filter(([, v]) => v)), unresolved };
fs.mkdirSync(path.dirname(path.resolve(args.out)), { recursive: true });
fs.writeFileSync(args.out, JSON.stringify(out));
console.log(`gear extracted build ${build}: objects ${Object.keys(out.objects).length}, eggs ${Object.values(out.objects).filter((o) => o.hatches).length}, talent enum ${Object.keys(talents).length}, unresolved ${unresolved.length} -> ${args.out}`);
