// gear-words.mjs on a small fixture graph (test/fixtures/gear-words: 23 nodes cut from build 26332184's graph — the KG data is not in
// every worktree). The mod's formatter (Core/AIGearWords.cs) is checked in core-tests UF8B-W against the very strings below (WANT), so
// the two sides follow one convention (kg.mjs condValue / condText).
// Run: node Tools/knowledge/test/gear-words.test.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { loadGraph, condText } from '../kg.mjs';
import { build, render, TARGET, SetMax } from '../gear-words.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, n = 0;
const ok = (c, msg) => { n++; if (!c) fails++; console.log(`  [${c ? 'OK' : 'FAIL'}] ${msg}`); };
const g = loadGraph(path.join(HERE, 'fixtures', 'gear-words'), { extraNames: false });
const m = build(g, 'fixture');
const cond = (id) => m.conds.find((r) => r[0] === id);
const item = (name) => m.items.find((r) => r[0] === name);

// the strings the C# formatter must give too (UF8B-W)
export const WANT = [
  ['c:6', 25, '최대 체력 +25'], ['c:150', 72, '피해 +7.2%'], ['c:129', 30, '식물을 먹거나 식물로 요리한 음식을 먹을 때 획득하는 음식 수치 +30%'],
  ['c:18', -150, '대상의 이동 속도 4초간 15.0% 감소'], ['c:334', 30, '저주받은 적이 사망 시 폭발해 27-33의 폭발물 피해'],
];
for (const [c, v, want] of WANT) ok(condText(g, c, v, 0) === want, `kg.mjs condText ${c} ${v} → ${want} (got ${condText(g, c, v, 0)})`);

ok(JSON.stringify(cond(6)) === JSON.stringify([6, 'IncreasedMaxHealth', '최대 체력 {0}', '', 0]), 'cond row: id, name, ko, no flags, same 0');
ok(cond(150)?.[3] === 'd' && cond(18)?.[3] === 'dn' && cond(234)?.[3] === 'h' && cond(334)?.[3] === 'v', 'cond flags: d = dec, n = noSign, h = hide, v = dev (the graph\'s own fields)');
ok(cond(76)?.[4] === 150 && cond(59)?.[4] === 4, 'cond same: the description\'s condition (DamageIncreaseFromRunning → 150)');
ok(cond(129)?.[3] === '', 'unit unknown (c:129): no dec unless the graph says dec');
ok(JSON.stringify(item('ShamanBossCrystalShard')) === JSON.stringify(['ShamanBossCrystalShard', '말루가즈 소환 우상 재료', '', '']), 'use: the recipe it is the material of first (facts.base.recipeInput.produces)');
ok(item('ShamanBossScanner') === undefined, 'use: only a material use (code-review-8b 하-4) — a description (flavour) is no use: no row for a piece with neither a material use nor a set');
ok(JSON.stringify(item('IronHelm')) === JSON.stringify(['IronHelm', '', '[철제 세트]', 11]), `set: an equip piece gets no use; its set tag, the bonus left out when longer than ${SetMax} chars`);
ok(item('RingOfStone')?.[2] === '[암석 반지 등 세트 2벌: 채굴 피해 +49]', `set: a short bonus is kept; a set without ko is named as kg.mjs does (first piece + 등) (${item('RingOfStone')?.[2]})`);
ok(m.items.every((r) => r[1] === '' || r[1].endsWith(' 재료')), 'every use is a material use ("… 재료") or none');
ok(m.station.length === 2 && m.station[0][0] === 'Wood' && m.station[0][1] === 5 && m.station[1][0] === 'CopperBar' && m.station[1][1] === 5, 'unusedfix-8c: the repair station recipe from its ingredient edges (Wood 5, CopperBar 5)');
ok(item('WoodSword')?.[3] === 1 || item('IronHelm')?.[3] === 11, 'unusedfix-8c: the repair ScrapPart of a broken piece (repairScrapPartsFull)');
const text = render(m);
ok(text.includes('internal const string Conds = "') && text.includes('\\t') && !text.includes('\t'), 'render: one C# file, the tables as escaped string literals');
// the committed file (made from the full graph) parses the same way
const real = fs.readFileSync(TARGET, 'utf8');
const lit = (name) => JSON.parse(real.match(new RegExp(`${name} = (".*");`))[1]);
const rows = lit('Items').split('\n').map((r) => r.split('\t'));
ok(rows.every((r) => r[1] === '' || r[1].endsWith(' 재료')), 'the committed table: every use a material use (code-review-8b 하-4)');
ok(lit('Conds').split('\n').length > 300 && rows.some((r) => r[0] === 'ShamanBossCrystalShard' && r[1] === '말루가즈 소환 우상 재료') && rows.every((r) => r.length === 4),
  `the committed AIGearKgData.cs: ${lit('Conds').split('\n').length} conditions, ${rows.length} items, the shard's use`);
console.log(fails ? `FAILED ${fails} of ${n}` : `ALL ${n} CHECKS OK`);
process.exit(fails ? 1 : 0);
