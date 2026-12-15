// stock.mjs: the judge table shared with core-tests STK-4 (Tools/core-tests/fixtures/stock-judge-table.json), body.stock read as the
// mod sent it (the know count used as it is, nothing added up), the no-way chests and the unseen chests by place, no stock or another
// version → '상자 수 모름' with a warning,
// and the fact lines unchanged when the report's chest text changes (no text is read for a count).
// Run: node test/stock.test.mjs   (the fact-line block needs the game graph: KG_DATA or Tools/knowledge/data)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { judge, unseenWords, readStock, inKnow, knowText, stationsOf, placedOf, baseChestKeys, STOCK_NONE, STOCK_V } from '../stock.mjs';
import { findGame } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { retrieve, viewForCall, loadTable } from '../select-retrieve.mjs';
import { goalFrom } from './goal-fixture.mjs';
import { eventsFrom } from './events-fixture.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

console.log('ST1. the judge table (the mod\'s AIStockJudge, core-tests STK-4)');
{
  const t = JSON.parse(fs.readFileSync(path.join(HERE, '..', '..', 'core-tests', 'fixtures', 'stock-judge-table.json'), 'utf8'));
  const bad = t.rows.filter((r) => { const v = judge(r.need, r.bag, r.n, r.unseen.map((a) => ({ at: a }))); return v.verdict !== r.verdict || v.lack !== r.lack || v.words !== r.words; });
  ok(t.rows.length >= 8 && bad.length === 0, `every row of stock-judge-table.json (${t.rows.length}) judged the same`, JSON.stringify(bad));
  const sr = fs.readFileSync(path.join(HERE, '..', 'select-retrieve.mjs'), 'utf8');
  ok(unseenWords([]) === '' && sr.includes('const v = judge(nd.q, nd.have, nd.chest.total, nd.chest.unseen);') && sr.includes('return `${base}${ch} ${v.words}${tail}]`;'),
    "the fact line's verdict is judge()'s (the one judgement, its words), not a count of its own");
  ok(sr.includes('S.stations = (nm) => stationsOf(st, nm);') && sr.includes('S.placed = (nm) => placedOf(st, nm);')
     && !sr.includes('(?:station|pot):') && !sr.includes('isChest = (nm) => /Chest$/.test(nm);'),
    'select-retrieve.mjs reads stations and placed chests via stock.mjs helpers without places/chests text regex');
}

console.log('ST2. body.stock v2 as the mod sent it');
{
  const stock = {
    v: 2,
    scopes: {
      know: { label: '아는 상자 합(남의 몫 포함)', summed: 9, items: { CopperOre: 22, Wood: 9 }, unseen: [{ at: [-32, -1], base: '' }], noway: [{ at: [31, 16], items: { CopperBar: 5 } }, { at: [2, 5], items: { CopperBar: 1, Wood: 4 } }] },
      'base:base': { label: '본 기지 상자 합', summed: 7, items: { CopperOre: 50 }, unseen: [], noway: [] },
    },
    outside_lines: [{ at: [-32, -1], line: 3, items: { Wood: 2 } }, { at: [-40, 2], line: 5, items: { CopperOre: 1 } }],
    stations: [
      { key: 'station:Furnace@2,1', kind: 'station', id: 'Furnace', x: 2, y: 1, in_view: true },
      { key: 'pot:CookingPot@-1,3', kind: 'pot', id: 'CookingPot', x: -1, y: 3, in_view: false },
      { key: '', kind: 'station', id: 'CopperAnvil', x: 0, y: 0, in_view: true },
    ],
    chests: [
      { key: 'chest:InventoryChest@2,-2', id: 'InventoryChest', x: 2, y: -2, base: 'base' },
      { key: 'chest:CopperChest@-32,-1', id: 'CopperChest', x: -32, y: -1, base: '' },
    ],
  };
  const st = readStock(stock), ore = inKnow(st, 'CopperOre'), bar = inKnow(st, 'CopperBar'), wood = inKnow(st, 'Wood');
  ok(STOCK_V === 2 && ore.total === 22 && wood.total === 9 && st.outsideLines.map((x) => x.line).join() === '3,5' && st.outsideLines[0].items.Wood === 2, 'the know count is used as it is (the base scope\'s 50 is not added), the outside lines read');
  ok(knowText(bar) === '아는 상자 합(남의 몫 포함)에 없음; 가는 길 없는 상자 (31,16)에 5·(2,5)에 1' && knowText(wood) === '아는 상자 합(남의 몫 포함)에 9; 가는 길 없는 상자 (2,5)에 4',
    'the no-way chests holding the item, by place with their number (not in the count)', `${knowText(bar)} / ${knowText(wood)}`);
  ok(judge(8, 5, bar.total, bar.unseen).words === '→ 3개 모자람 · 안을 모르는 상자 1개((-32,-1))', 'the unseen chest: by place, no number for it (the S2 bars: 5/8, none in know, 3 lacking)');
  ok(stationsOf(st, 'Furnace').join() === 'station:Furnace@2,1' && stationsOf(st, 'CookingPot').join() === 'pot:CookingPot@-1,3' && stationsOf(st, 'CopperAnvil').join() === '화면에 보임' && stationsOf(st, 'TinAnvil').length === 0,
    'stationsOf returns keyed stations, pots, or 화면에 보임 for view-only stations');
  ok(placedOf(st, 'InventoryChest').join(',') === 'chest:InventoryChest@2,-2,chest:CopperChest@-32,-1' && placedOf(st, 'Furnace').join() === 'station:Furnace@2,1',
    'placedOf returns all chest keys for any *Chest name and delegates stations to stationsOf');
  const bk = baseChestKeys(stock);
  ok(bk instanceof Set && bk.size === 1 && bk.has('2,-2') && !bk.has('-32,-1') && baseChestKeys(null) === null && baseChestKeys({ v: 1, scopes: stock.scopes }) === null,
    'baseChestKeys collects only base-assigned chest tiles and returns null on missing or v1 stock');
  const none = readStock(null), old = readStock({ v: 1, scopes: stock.scopes, outside_lines: stock.outside_lines });
  ok(knowText(inKnow(none, 'Wood')) === STOCK_NONE && STOCK_NONE === '상자 수 모름' && none.warning.startsWith('body.stock missing') && !old.has && old.warning.startsWith('body.stock v 1 (reads v 2)') && old.outsideLines.length === 0 && old.stations.length === 0 && old.chests.length === 0 && readStock(stock).warning === '',
    'no stock or v1 stock: nothing counted, empty stations/chests, "상자 수 모름", and the warning says why');

  // Required v2 schema fields: missing or mistyped know.items / know.noway / know.unseen / outside_lines / stations / chests -> has: false + warning
  const badStockCases = [
    ['know.items array', { ...stock, scopes: { know: { ...stock.scopes.know, items: [] } } }, 'has invalid know.items'],
    ['know.items null', { ...stock, scopes: { know: { ...stock.scopes.know, items: null } } }, 'has invalid know.items'],
    ['know.noway missing', { ...stock, scopes: { know: { label: 'k', items: {}, unseen: [] } } }, 'has no know.noway list'],
    ['know.unseen missing', { ...stock, scopes: { know: { label: 'k', items: {}, noway: [] } } }, 'has no know.unseen list'],
    ['outside_lines missing', (() => { const x = { ...stock }; delete x.outside_lines; return x; })(), 'has no outside_lines list'],
    ['stations missing', (() => { const x = { ...stock }; delete x.stations; return x; })(), 'has no stations list'],
    ['chests missing', (() => { const x = { ...stock }; delete x.chests; return x; })(), 'has no chests list'],
  ];
  const badStockRes = badStockCases.filter(([, val, why]) => {
    const r = readStock(val);
    return r.has || !r.warning.includes(why);
  });
  ok(badStockRes.length === 0, 'readStock rejects missing/invalid required v2 fields with has:false and warning', JSON.stringify(badStockRes.map((x) => x[0])));

  // Optional noway_shown structured field: parses valid base/chests, defaults empty when absent or malformed without warning
  const stDefault = readStock(stock);
  const stNoWay = readStock({ ...stock, noway_shown: { base: [[42, 10]], chests: [[-32, -1, 0]] } });
  const stBadNoWay = readStock({ ...stock, noway_shown: { base: [['bad', 10]], chests: [] } });
  ok(stDefault.has && stDefault.nowayShown.base.length === 0 && stDefault.nowayShown.chests.length === 0
    && stNoWay.has && stNoWay.warning === '' && JSON.stringify(stNoWay.nowayShown) === '{"base":[[42,10]],"chests":[[-32,-1,0]]}'
    && stBadNoWay.has && stBadNoWay.warning === '' && stBadNoWay.nowayShown.base.length === 0 && stBadNoWay.nowayShown.chests.length === 0,
    'readStock parses optional noway_shown and degrades malformed noway_shown to empty without warning');
}

const { game } = findGame();
if (!game) console.log('ST3: SKIPPED (no KG data: set KG_DATA)');
else {
  console.log('ST3. the fact lines do not read the report\'s chest/places text');
  const table = loadTable(), id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['Furnace', 'CopperOre', 'CopperBar', 'SalvageAndRepairStation'].map(id), heldId: [] };
  const rep = (chests, base, places = ['station:Furnace@3,0 본 제작대, 3칸']) => ({
    wake: { trigger: 'host_said' },
    timeline: [{ kind: 'chat', id: 1, who: 'Luminous', host: true, ago_s: 3, text: '@Gemini 구리 주괴 5개 제련해 줘' }],
    state: {
      work: {
        goal_now: { text: '없음', by: 'none' },
        host_orders: [{ id: 1, text: '@Gemini 구리 주괴 5개 제련해 줘', active: true, ago_s: 3, state: '받음' }],
      },
      body: { me: { hp: '100/100', bag: {}, gear: '' } },
      world: { places, smelt_stations: [], can_do: {}, chests, team: { base } },
    },
    recent: {},
  });
  const stock = {
    v: 2,
    scopes: { know: { label: '아는 상자 합(남의 몫 포함)', summed: 1, items: { CopperOre: 3 }, unseen: [], noway: [] } },
    outside_lines: [],
    stations: [{ key: 'station:Furnace@9,8', kind: 'station', id: 'Furnace', x: 9, y: 8, in_view: false }],
    chests: [{ key: 'chest:CopperChest@5,5', id: 'CopperChest', x: 5, y: 5, base: 'base' }],
  };
  const F = (r, st = stock) => retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r), table, stock: st, goalFacts: goalFrom(r), eventsFacts: eventsFrom(r) }).facts.join('\n');
  const a = F(rep(['InventoryChest (1,1) 2칸: 든 것 CopperOre 40'], ['공용 상자 1개(1초 전 읽음): 본 기지 상자 합(상자 1개) CopperOre 77'], ['station:Furnace@3,0 본 제작대, 3칸']));
  const b = F(rep([], ['공용 상자 1개(1초 전 읽음): 든 것 합 CopperOre 12'], []));
  ok(a === b && /구리 광석\(CopperOre\) ×5 \[가방 0\/5, 아는 상자 합\(남의 몫 포함\)에 3 → 2개 모자람/.test(a) && a.includes('station:Furnace@9,8') && !a.includes('station:Furnace@3,0'),
    'two reports with different chest, team.base, and places text produce identical lines from body.stock v2 (no report text reread)', a);
  const noStock = F(rep([], [], ['station:Furnace@3,0 본 제작대, 3칸']), null);
  ok(!noStock.includes('station:Furnace@3,0'), 'missing body.stock does not fall back to places text for stations', noStock);
  const hostRep = {
    ...rep([], [], []),
    timeline: [{ kind: 'chat', id: 2, who: 'Luminous', host: true, ago_s: 3, text: '@Gemini 수리대에서 곡괭이 수리해 줘' }],
    state: {
      ...rep([], [], []).state,
      work: {
        goal_now: { text: '없음', by: 'none' },
        host_orders: [{ id: 2, text: '@Gemini 수리대에서 곡괭이 수리해 줘', active: true, ago_s: 3, state: '받음' }],
      },
    },
  };
  const hostChest = retrieve(hostRep,
    { game, view: viewForCall(game, kg.openView(game, known), hostRep), table, stock: { ...stock, stations: [{ key: 'station:SalvageAndRepairStation@-1,-2', kind: 'station', id: 'SalvageAndRepairStation', x: -1, y: -2, in_view: false }] }, goalFacts: goalFrom(hostRep), eventsFacts: eventsFrom(hostRep) }).hostKnow.join('\n');
  ok(hostChest.includes('아는 곳 station:SalvageAndRepairStation@-1,-2'), 'hostKnowledge reads placed facilities from body.stock v2 even when places is empty', hostChest);
}

console.log(fails === 0 ? `ALL ${checks} STOCK CHECKS OK` : `${fails}/${checks} FAILED`);
process.exit(fails === 0 ? 0 : 1);
