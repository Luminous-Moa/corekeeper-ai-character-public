// Run against a graph built from the real pinned extraction, not synthetic equipment data.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import * as kg from '../kg.mjs';
import * as M from '../../ai-bridge/memgraph.mjs';
import { readPetTalents } from '../assets.mjs';
const g = kg.loadGraph(process.env.KG_DATA || undefined);   // the graph gates.sh names (KG_DATA), else Tools/knowledge/data
let count = 0;
const check = (v, message) => { assert.ok(v, message); console.log(`OK ${++count}: ${message}`); };
const key = (name) => Object.keys(g.nodes).find((k) => g.nodes[k].name === name);
const all = kg.openView(g, { seenId: Object.values(g.nodes).filter((n) => n.type).map((n) => n.id) });
const query = (op, target, view = all) => M.runQuery({ game: g, view, idx: { ev: [] } }, { q: 'game', op, target }).text;
check(g.sources.gear.extra?.petTalents === 37, 'real PetInfosTable has 37 numeric talent records');
check(Object.values(g.nodes).filter((n) => n.petDamage).length === 13, 'only 13 attacking pets have damage (4 owner-buff pets do not)');
check(g.edges.filter((e) => e[0] === 'hatches_into').length === 17 && g.edges.filter((e) => e[0] === 'hatches_into').every((e) => e[3].link === 'DropLootAuthoring.onUseLootDrops' && !e[3].derived), 'all 17 eggs use exact asset links');
check(query('uses', '공허 곤봉').includes('보조 기능: 위험의 흔적'), 'bridge returns the actual void-club secondary tooltip');
check(!query('uses', '공허 곤봉').includes('정적 원본'), 'hidden numeric weapon settings stay developer-only');
check(kg.uses(g, key('VoidClub'), null).join('\n').includes('1.5초, 3단계') && kg.uses(g, key('VoidClub'), null).join('\n').includes('6개, VoidClubTrail'), 'developer sees void-club charge and trail configuration');
check(kg.uses(g, 'o:9137', null).join('\n').includes('발사 예열'), 'minigun warmup is extracted');
check(query('uses', '지하테리어').includes('Lv10 519-633') && !query('uses', '지하테리어').includes('재능 후보'), 'public pet damage is baseline and candidate talents stay hidden');
check(kg.uses(g, key('PetDog'), null).join('\n').includes('치명타 확률 +10%'), 'developer talent text contains the table numeric effect');
check(query('uses', key('PetMeleeCat')).includes('5연타의 한 타당') && query('uses', key('PetMeleeCat')).includes('Lv10 105-127'), 'melee cat damage follows tooltip per-hit division before damage range');
check(query('find', '펫').split('\n').some((l) => l.includes('o:1267') && l.includes('5연타의 한 타당')), 'pet comparison list states the cat damage is per hit of a five-hit attack');
check(query('uses', '팬더리움').includes('세트 팬더리움') && query('uses', '팬더리움').includes('3벌:'), 'bare common set name reaches set output through qGame');
for (const [name, id] of [['고대 보석', 1600], ['요리 솥', 4013], ['애벌레', 3001]]) {
  check(query('uses', name).startsWith(`o:${id} `), `exact object '${name}' keeps precedence over common set prefixes`);
}
check(kg.search(g, '화염', all).lines.join('\n').includes('찾음(열린 것만)'), 'find retains name search precedence');
check(query('uses', '대형 물약 주머니').includes('넣을 수 있는 것: 물약'), 'pouch tag is displayed in Korean');
check(query('rule', '피해 합산').includes('1.30배') && query('rule', '피해 합산').includes('최종 피해 전체 공식은 아니며'), 'bridge damage rule states the actual additive stage and its limit');
const closed = kg.openView(g, { seenId: [1221] });
check(!query('uses', 'o:1221', closed).includes('지하테리어'), 'exact egg link still requires pet and egg both open');
check(!query('uses', '공허 곤봉', closed).includes('위험의 흔적'), 'closed weapon does not leak secondary text');
check(readPetTalents(Buffer.from('PetInfosTable'), []).length === 0, 'truncated/invalid resource table cannot invent numeric talent data');
// Read the real character file without changing live state; copy nothing into the game.
const at = process.argv.indexOf('--known');
const file = at > 0 ? process.argv[at + 1] : null;
if (file) {
  const before = fs.readFileSync(file);
  const known = JSON.parse(before.toString('utf8').replace(/^\uFEFF/, ''));
  const real = kg.openView(g, known);
  const candidates = kg.search(g, '펫', real).lines.join('\n');
  const ids = [...candidates.matchAll(/\bo:(\d+)/g)].map((m) => `o:${m[1]}`);
  check(ids.every((id) => real.open.has(id)), 'actual Claude known.json search lists only open pets/eggs');
  const hidden = query('uses', 'o:8977', real);
  check(real.open.has('o:8977') || !hidden.includes('위험의 흔적'), 'actual Claude view preserves closed late-game weapon boundary');
  check(Buffer.compare(before, fs.readFileSync(file)) === 0, 'actual known.json is unchanged');
  console.log(`real known: ${file}; open ${real.open.size}; pet query:\n${candidates}`);
} else console.log('actual character verification: pass --known <real known.json> to run the read-only check');
console.log(`ALL ${count} FOLLOWUP CHECKS OK`);
