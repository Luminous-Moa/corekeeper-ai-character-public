// extract-boss-summons.mjs — deterministic extraction of boss summons and runtime projectile swaps
// from decompiled Pug.Other/*System.cs into Tools/knowledge/boss-summons.json.
// Usage: node Tools/knowledge/extract-boss-summons.mjs [--decomp <dir>] [--out <file>] [--check]
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { summonPatternKey } from './pattern-keys.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const DEFAULT_DECOMP = 'C:/Dev/_ref/corekeeper-decomp';
const DEFAULT_OUT = path.join(HERE, 'boss-summons.json');
const BUILD_ID = 26332184;

const SOURCE_FILES = [
  'LarvaHiveBossHatchEggStateSystem.cs',
  'LarvaHiveEggHatchStateSystem.cs',
  'HatchWhenPlayerNearbyStateSystem.cs',
  'SlimeBossSystem.cs',
  'BirdBossSystem.cs',
  'OctopusBossSystem.cs',
  'ScarabBossSystem.cs',
  'HydraBossSystem.cs',
  'CoreBossSystem.cs',
  'CicadaGiantBossSystem.cs',
  'SpiderRobotSystem.cs',
];

function parseArgs(argv) {
  const o = {};
  for (let i = 0; i < argv.length; i++) {
    if (argv[i].startsWith('--')) {
      const k = argv[i].slice(2);
      o[k] = argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[++i] : true;
    }
  }
  return o;
}

const sha256 = (buf) => crypto.createHash('sha256').update(buf).digest('hex');

function parseObjectIds(decompRoot) {
  const file = path.join(decompRoot, 'Pug.Base', 'ObjectID.cs');
  if (!fs.existsSync(file)) throw new Error(`ObjectID.cs not found at ${file}`);
  const text = fs.readFileSync(file, 'utf8');
  const byName = {};
  for (const line of text.split(/\r?\n/)) {
    const m = /^\s*([A-Za-z0-9_]+)\s*=\s*(-?\d+)\s*,?/.exec(line);
    if (m) byName[m[1]] = Number(m[2]);
  }
  return byName;
}

function mustMatch(file, text, re, label) {
  const m = re.exec(text);
  if (!m) throw new Error(`${file}: expected pattern not found (${label})`);
  return m;
}

function extract(decompRoot) {
  const otherDir = path.join(decompRoot, 'Pug.Other');
  const oid = parseObjectIds(decompRoot);
  const idOf = (name) => {
    const v = oid[name];
    if (!(v > 0)) throw new Error(`unknown ObjectID: ${name}`);
    return v;
  };

  const sources = {};
  const texts = {};
  for (const f of SOURCE_FILES) {
    const full = path.join(otherDir, f);
    if (!fs.existsSync(full)) throw new Error(`decompiled source missing: ${full}`);
    const raw = fs.readFileSync(full);
    sources[`Pug.Other/${f}`] = sha256(raw);
    texts[f] = raw.toString('utf8');
  }

  const entries = {};
  const ensure = (name) => {
    const id = idOf(name);
    const k = `o:${id}`;
    return (entries[k] ||= { id, name, summons: [], runtimeMortars: [], runtimeProjectiles: [] });
  };
  const addSummon = (bossName, s) => {
    const e = ensure(bossName);
    const targetId = idOf(s.name);
    const rec = {
      kind: s.kind,
      via: s.via,
      id: targetId,
      name: s.name,
      var: s.var || 0,
      ...(s.chance != null ? { chance: s.chance } : {}),
      ...(s.amount ? { amount: s.amount } : {}),
      ...(s.guaranteed ? { guaranteed: true } : {}),
      source: 'decomp',
      patternKey: s.patternKey || summonPatternKey(targetId, s.var || 0, s.name),
    };
    const sig = `${rec.via}|${rec.id}|${rec.var}|${rec.guaranteed ? 1 : 0}|${rec.patternKey}`;
    if (!e.summons.some((x) => `${x.via}|${x.id}|${x.var}|${x.guaranteed ? 1 : 0}|${x.patternKey}` === sig)) {
      e.summons.push(rec);
    }
  };
  const addMortar = (bossName, projName) => {
    const e = ensure(bossName);
    const id = idOf(projName);
    if (!e.runtimeMortars.some((x) => x.id === id)) e.runtimeMortars.push({ id, name: projName });
  };
  const addProj = (bossName, projName) => {
    const e = ensure(bossName);
    const id = idOf(projName);
    if (!e.runtimeProjectiles.some((x) => x.id === id)) e.runtimeProjectiles.push({ id, name: projName });
  };

  // 1 & 2. LarvaHiveBossHatchEggStateSystem + LarvaHiveEggHatchStateSystem
  mustMatch('LarvaHiveBossHatchEggStateSystem.cs', texts['LarvaHiveBossHatchEggStateSystem.cs'], /StateID\.LarvaHiveBossHatchEgg/, 'LarvaHiveBossHatchEgg state');
  mustMatch('LarvaHiveBossHatchEggStateSystem.cs', texts['LarvaHiveBossHatchEggStateSystem.cs'], /LarvaHiveEggHatchStateCD/, 'LarvaHiveEggHatchStateCD reference');
  const eggCs = texts['LarvaHiveEggHatchStateSystem.cs'];
  mustMatch('LarvaHiveEggHatchStateSystem.cs', eggCs, /rnd\.NextInt\(0,\s*3\)\s*switch/, '3-way hatch switch');
  const eggCases = [
    { name: 'Larva', re: /case\s+ObjectID\.Larva:\s*num\s*=\s*rnd\.NextInt\((\d+),\s*(\d+)\);\s*variation\s*=\s*(\d+);/ },
    { name: 'BigLarva', re: /case\s+ObjectID\.BigLarva:\s*num\s*=\s*rnd\.NextInt\((\d+),\s*(\d+)\);\s*variation\s*=\s*(\d+);/ },
    { name: 'AcidLarva', re: /case\s+ObjectID\.AcidLarva:\s*num\s*=\s*rnd\.NextInt\((\d+),\s*(\d+)\);\s*variation\s*=\s*(\d+);/ },
  ];
  const eggSpawns = [];
  for (const c of eggCases) {
    const m = mustMatch('LarvaHiveEggHatchStateSystem.cs', eggCs, c.re, `egg hatch case ${c.name}`);
    const min = Number(m[1]), max = Number(m[2]) - 1, variation = Number(m[3]);
    eggSpawns.push({ kind: 'creature', via: 'eggHatch', name: c.name, var: variation, chance: +(1 / 3).toFixed(3), amount: [min, max] });
  }
  const extraBig = mustMatch(
    'LarvaHiveEggHatchStateSystem.cs',
    eggCs,
    /EntityUtility\.CreateEntity\(ecb,\s*transform\.Position\s*\+\s*\w+,\s*ObjectID\.(\w+),\s*1,\s*databaseLocal,\s*(\d+)\)/,
    'guaranteed extra BigLarva spawn',
  );
  eggSpawns.push({ kind: 'creature', via: 'eggHatch', name: extraBig[1], var: Number(extraBig[2]), amount: [1, 1], guaranteed: true });
  for (const holder of ['LarvaHiveEgg', 'LarvaHiveBoss', 'LarvaHiveHalloweenBoss']) {
    for (const s of eggSpawns) addSummon(holder, s);
  }

  // 3. HatchWhenPlayerNearbyStateSystem (verifies prefab hatch mechanic for Cocoon / VoidLarvaCocoon)
  mustMatch('HatchWhenPlayerNearbyStateSystem.cs', texts['HatchWhenPlayerNearbyStateSystem.cs'], /StateID\.HatchWhenPlayerNearby/, 'HatchWhenPlayerNearby state');
  mustMatch('HatchWhenPlayerNearbyStateSystem.cs', texts['HatchWhenPlayerNearbyStateSystem.cs'], /EntityUtility\.CreateEntity\(ecb,\s*position,\s*hatchState\.objectToSpawn/, 'hatchState.objectToSpawn create');

  // 4. SlimeBossSystem (LavaSlimeBoss runtime FireballProjectile)
  const slimeCs = texts['SlimeBossSystem.cs'];
  mustMatch('SlimeBossSystem.cs', slimeCs, /ObjectID\.LavaSlimeBoss/, 'LavaSlimeBoss check');
  const slimeProj = mustMatch('SlimeBossSystem.cs', slimeCs, /projectileID\s*=\s*ObjectID\.(FireballProjectile)\s*;/, 'LavaSlimeBoss FireballProjectile');
  addProj('LavaSlimeBoss', slimeProj[1]);

  // 5. BirdBossSystem
  const birdCs = texts['BirdBossSystem.cs'];
  const birdBeam = mustMatch('BirdBossSystem.cs', birdCs, /EntityUtility\.CreateEntity\([^;]*ObjectID\.(BirdBossBeam)/, 'BirdBossBeam');
  const birdStone = mustMatch('BirdBossSystem.cs', birdCs, /EntityUtility\.CreateEntity\([^;]*ObjectID\.(BirdBossStone)/, 'BirdBossStone');
  addSummon('BirdBoss', { kind: 'hazard', via: 'bossSystem', name: birdBeam[1], patternKey: 'beam' });
  addSummon('BirdBoss', { kind: 'hazard', via: 'bossSystem', name: birdStone[1] });

  // 6. OctopusBossSystem
  const octoCs = texts['OctopusBossSystem.cs'];
  const octoTentacle = mustMatch('OctopusBossSystem.cs', octoCs, /EntityUtility\.CreateEntity\([^;]*ObjectID\.(OctopusTentacle)/, 'OctopusTentacle');
  addSummon('OctopusBoss', { kind: 'creature', via: 'bossSystem', name: octoTentacle[1] });

  // 7. ScarabBossSystem
  const scarabCs = texts['ScarabBossSystem.cs'];
  const scarabMortar = mustMatch('ScarabBossSystem.cs', scarabCs, /mortarProjectileID\s*=\s*ObjectID\.(SandExplosionWithScarab)\s*;/, 'SandExplosionWithScarab');
  addMortar('ScarabBoss', scarabMortar[1]);

  // 8. HydraBossSystem (joint summons + runtime mortars)
  const hydraCs = texts['HydraBossSystem.cs'];
  mustMatch('HydraBossSystem.cs', hydraCs, /objectDataCD\.objectID\s*==\s*ObjectID\.HydraBossSea[\s\S]*?objectID\s*=\s*ObjectID\.HydraBossNature/, 'HydraBossSea spawns Nature');
  mustMatch('HydraBossSystem.cs', hydraCs, /objectDataCD\.objectID\s*!=\s*ObjectID\.HydraBossVoid[\s\S]*?ObjectID\.HydraBossSea\s*:\s*ObjectID\.HydraBossNature/, 'HydraBossDesert spawns Sea/Nature');
  mustMatch('HydraBossSystem.cs', hydraCs, /dynamicBuffer2\.Length\s*==\s*3[\s\S]*?ObjectID\.HydraBossSea[\s\S]*?ObjectID\.HydraBossDesert\s*:\s*ObjectID\.HydraBossNature/, 'HydraBossVoid spawns Sea/Desert/Nature');
  addSummon('HydraBossSea', { kind: 'creature', via: 'bossSystem', name: 'HydraBossNature' });
  addSummon('HydraBossDesert', { kind: 'creature', via: 'bossSystem', name: 'HydraBossNature' });
  addSummon('HydraBossDesert', { kind: 'creature', via: 'bossSystem', name: 'HydraBossSea' });
  addSummon('HydraBossVoid', { kind: 'creature', via: 'bossSystem', name: 'HydraBossNature' });
  addSummon('HydraBossVoid', { kind: 'creature', via: 'bossSystem', name: 'HydraBossSea' });
  addSummon('HydraBossVoid', { kind: 'creature', via: 'bossSystem', name: 'HydraBossDesert' });

  const hydraMortars = [
    ['HydraBossDesert', 'HydraBossLavaMortarProjectile'],
    ['HydraBossSea', 'HydraBossIceShardMortarProjectile'],
    ['HydraBossNature', 'HydraBossStalactiteMortarProjectile'],
    ['HydraBossNature', 'HydraBossShockwaveMortarProjectile'],
    ['HydraBossNature', 'HydraBossSpawnNilipedeMortarProjectile'],
    ['HydraBossVoid', 'MovingVoidTrapMortarProjectile'],
  ];
  for (const [bossName, projName] of hydraMortars) {
    mustMatch('HydraBossSystem.cs', hydraCs, new RegExp(`mortarProjectileID\\s*=\\s*ObjectID\\.${projName}\\s*;`), `${bossName} -> ${projName}`);
    addMortar(bossName, projName);
  }

  // 9. CoreBossSystem
  const coreCs = texts['CoreBossSystem.cs'];
  for (const [name, patternKey] of [['CoreBossOrb', null], ['CoreBossBeam', 'beam'], ['CoreBossVoidImmuneZone', null]]) {
    mustMatch('CoreBossSystem.cs', coreCs, new RegExp(`EntityUtility\\.CreateEntity\\([^;]*ObjectID\\.${name}`), `CoreBoss -> ${name}`);
    addSummon('CoreBoss', { kind: 'hazard', via: 'bossSystem', name, ...(patternKey ? { patternKey } : {}) });
  }
  const coreWhirl = mustMatch('CoreBossSystem.cs', coreCs, /rangeState\.projectileID\s*=\s*ObjectID\.(CoreBossWhirlwindProjectile)\s*;/, 'CoreBossWhirlwindProjectile');
  addProj('CoreBoss', coreWhirl[1]);

  // 10. CicadaGiantBossSystem
  const cicadaCs = texts['CicadaGiantBossSystem.cs'];
  for (const [name, kind] of [
    ['CicadaNymph', 'creature'],
    ['DesertCicadaEnemy', 'creature'],
    ['GiantCicadaBossShield', 'hazard'],
    ['CoreBossVoidImmuneZone', 'hazard'],
  ]) {
    mustMatch('CicadaGiantBossSystem.cs', cicadaCs, new RegExp(`EntityUtility\\.CreateEntity\\([^;]*ObjectID\\.${name}`), `GiantCicadaBoss -> ${name}`);
    addSummon('GiantCicadaBoss', { kind, via: 'bossSystem', name });
  }

  // 11. SpiderRobotSystem
  const robotCs = texts['SpiderRobotSystem.cs'];
  for (const projName of ['RobotBossVoidMortarProjectile', 'RobotBossFireRocketMortarProjectile']) {
    mustMatch('SpiderRobotSystem.cs', robotCs, new RegExp(`mortarProjectileID\\s*=\\s*ObjectID\\.${projName}\\s*;`), `RobotBoss -> ${projName}`);
    addMortar('RobotBoss', projName);
  }
  const robotLarge = mustMatch('SpiderRobotSystem.cs', robotCs, /rangeStateRef\.projectileID\s*=\s*ObjectID\.(RobotBossLargeProjectile)\s*;/, 'RobotBossLargeProjectile');
  addProj('RobotBoss', robotLarge[1]);

  const sortedEntries = Object.fromEntries(
    Object.entries(entries).sort((a, b) => a[1].id - b[1].id),
  );
  return { version: 1, build: BUILD_ID, sources, entries: sortedEntries };
}

function main() {
  const args = parseArgs(process.argv.slice(2));
  const decomp = args.decomp || process.env.CK_DECOMP || DEFAULT_DECOMP;
  const out = args.out || DEFAULT_OUT;
  const check = Boolean(args.check);

  if (check) {
    if (!fs.existsSync(path.join(decomp, 'Pug.Other')) || !fs.existsSync(path.join(decomp, 'Pug.Base', 'ObjectID.cs'))) {
      console.log(`BOSS SUMMONS SKIPPED (decompiled sources not found at ${decomp})`);
      process.exit(0);
    }
    if (!fs.existsSync(out)) {
      console.error(`BOSS SUMMONS FAIL: missing ${out}`);
      process.exit(1);
    }
    const existing = JSON.parse(fs.readFileSync(out, 'utf8'));
    const fresh = extract(decomp);
    const a = JSON.stringify(existing, null, 2);
    const b = JSON.stringify(fresh, null, 2);
    if (a !== b) {
      console.error(`BOSS SUMMONS FAIL: ${out} differs from decompiled sources (rerun extract-boss-summons.mjs)`);
      process.exit(1);
    }
    console.log(`BOSS SUMMONS CHECK OK (${Object.keys(fresh.sources).length} sources, ${Object.keys(fresh.entries).length} entries)`);
    process.exit(0);
  }

  const doc = extract(decomp);
  fs.writeFileSync(out, JSON.stringify(doc, null, 2) + '\n', 'utf8');
  console.log(`wrote ${out}: ${Object.keys(doc.sources).length} sources, ${Object.keys(doc.entries).length} entries`);
}

main();
