// The condition search reads the chests from the mod's chest stock beside the report (body.stock, stock.mjs), never from the report's
// text: the know scope (아는 상자 합(남의 몫 포함)) as the mod counted it — a chest with no way left out and said by place, a chest no
// one read inside said by place with no number; team.base's lines (본 기지 상자 합, 가는 길 없는 상자 …) are not read for a count; a
// body with no stock (or another version): nothing counted, "상자 수 모름", no shortage judged from the chests.
// Run: node test/select-basestock.test.mjs   (the fact-line blocks need the game graph: KG_DATA or Tools/knowledge/data)
import { findGame } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { retrieve, viewForCall, loadTable } from '../select-retrieve.mjs';
import { readStock, inKnow, knowText } from '../stock.mjs';
import { goalFrom, eventsFrom, stockFacts, makeReport } from './report-fixture.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

// the mod's body.stock v2 (Core/AIReportStock.BridgeJson)
const STOCK = (know, base = null, lines = [], more = {}) => stockFacts(
  { summed: 2, ...know },
  {
    base: base ? { summed: 2, read_ago_s: 1, stale: false, ...base } : null,
    outside_lines: lines,
    stations: more.stations || [{ key: 'station:Furnace@3,0', kind: 'station', id: 'Furnace', x: 3, y: 0, in_view: false }, { key: 'station:CopperWorkbench@4,0', kind: 'station', id: 'CopperWorkbench', x: 4, y: 0, in_view: false }],
    chests: more.chests || [],
  },
);
const S2 = STOCK({ items: { AncientCoin: 48, CopperOre: 22, Wood: 9 }, noway: [{ at: [31, 16], items: { CopperBar: 5 } }], unseen: [{ at: [-32, -1], base: '' }] },
  { items: { AncientCoin: 48, CopperOre: 22, Wood: 9 }, noway: [{ at: [31, 16], items: { CopperBar: 5 } }] }, [{ at: [-32, -1], line: 0, items: {} }]);

// ---------------------------------------------------------------- T1. reading body.stock (no game graph)
console.log('T1. body.stock read as the mod sent it');
{
  const st = readStock(S2), bar = inKnow(st, 'CopperBar'), ore = inKnow(st, 'CopperOre');
  ok(st.has && st.outsideLines.map((x) => x.line).join() === '0' && bar.total === 0 && bar.noway.length === 1 && bar.noway[0].n === 5 && ore.total === 22 && ore.unseen.length === 1,
    'the know scope: its count as it is (no sum made here), the no-way chests holding the item, the unseen chests, the outside lines', JSON.stringify({ bar, ore }));
  ok(knowText(bar) === '아는 상자 합(남의 몫 포함)에 없음; 가는 길 없는 상자 (31,16)에 5' && knowText(ore) === '아는 상자 합(남의 몫 포함)에 22',
    'the words: the scope name, the count or 없음, the no-way chest by place (its number not in the count)');
  const none = inKnow(readStock(null), 'CopperBar'), bad = inKnow(readStock({ v: 2, scopes: {} }), 'CopperBar');
  ok(none.none && bad.none && knowText(none) === '상자 수 모름' && !readStock(undefined).has,
    'no stock (an older mod, a replayed record) or no know scope: nothing counted, "상자 수 모름"');
  // the base:base scope beside know is not read by the fact lines (they take know only); adding nothing up
  const both = readStock(STOCK({ items: { Wood: 3 } }, { items: { Wood: 40 } }));
  ok(inKnow(both, 'Wood').total === 3, 'the fact lines take know as it is — the base scope (40) is not added to it');
}

const table = loadTable();
const { game } = findGame();
if (!game) console.log('fact lines: SKIPPED (no KG data: set KG_DATA)');
else {
  // ---------------------------------------------------------------- T2. the fact lines on body.stock
  console.log('T2. the fact lines read the know scope (S2: CopperBar only in a chest with no way)');
  const id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['CopperWorkbench', 'Furnace', 'CopperOre', 'CopperBar', 'CopperAnvil', 'Wood'].map(id), heldId: ['WoodMiningPick'].map(id) };
  const mk = (patch = {}) => makeReport({
    timeline: [{ kind: 'chat', id: 1, who: 'Luminous', host: true, ago_s: 3, text: '@Gemini 구리 모루 1개 만들어 줘' }],
    state: {
      work: {
        host_orders: [{ id: 9, text: '@Gemini 구리 모루 1개 만들어 줘', active: true, ago_s: 3, state: '받음' }],
        ...(patch.work || {}),
      },
      body: {
        me: { hp: '100/100', bag: { CopperBar: 5 }, gear: '' },
        ...(patch.body || {}),
      },
      world: {
        can_do: { smelt: { 'station:Furnace@3,0': ['CopperBar: CopperOre 1개당 1개'] }, stations_in_view: [] },
        smelt_stations: ['station:Furnace@3,0: 입력 빈 칸'],
        places: ['station:Furnace@3,0 본 제작대, 3칸', 'station:CopperWorkbench@4,0 본 제작대, 4칸'],
        chests: ['InventoryChest (-32,-1) 4칸, 공용 상자: 안을 아직 못 봄'],
        team: { base: ['공용 상자 8개(1초 전 읽음): 본 기지 상자 합(상자 7개) AncientCoin 48·CopperOre 22·Wood 9 · chest:InventoryChest@2,3 빈 칸 14/18',
          '가는 길 없는 상자 [장비] chest:InventoryAncientChest@31,16 빈 칸 11/18: CopperBar 5 — 2분 전 (11,16)에서 길 못 찾음(벽)'] },
        ...(patch.world || {}),
      },
    },
  });
  const facts = (r, stock) => { const gf = goalFrom(r), ef = eventsFrom(r); return retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r, gf, ef), table, stock, goalFacts: gf, eventsFacts: ef }).facts.join('\n'); };
  const F = facts(mk(), S2);
  ok(/구리 주괴\(CopperBar\) ×\d+ \[가방 5\/\d+, 아는 상자 합\(남의 몫 포함\)에 없음; 가는 길 없는 상자 \(31,16\)에 5 → \d+개 모자람 · 안을 모르는 상자 1개\(\(-32,-1\)\)/.test(F) && !/꺼내면 충족\]/.test(F.split('\n')[0].replace(/구리 광석[^\]]*\]/g, '')),
    'the S2 bars: the know scope has none, the chest with no way said by place and not counted, the unseen chest by place — no "꺼내면 충족" for the bars', F);
  ok(/구리 광석\(CopperOre\) ×\d+ \[가방 0\/\d+, 아는 상자 합\(남의 몫 포함\)에 22 → 꺼내면 충족 · 안을 모르는 상자 1개\(\(-32,-1\)\)\]/.test(F),
    'the ore: the know count (22) as the mod gave it → 꺼내면 충족, with the unseen chest said', F);
  // the report's text is not read: other team.base / chests words, the same lines
  const r2 = mk({ world: { team: { base: ['공용 상자 8개(1초 전 읽음): 든 것 합 CopperBar 99·CopperOre 1'] }, chests: ['InventoryChest (5,5) 3칸: 든 것 CopperBar 40'] } });
  ok(facts(r2, S2) === F, 'other team.base and chests text (a "든 것 합 CopperBar 99", a chest line with 40): the same fact lines — counts come from body.stock only', facts(r2, S2));
  const Fn = facts(mk(), null);
  ok(/구리 주괴\(CopperBar\) ×8 \[가방 5\/8, 상자 수 모름/.test(Fn) && !/아는 상자 합|꺼내면 충족|모자람/.test(Fn), 'no body.stock: "상자 수 모름", nothing counted from team.base and no shortage judged', Fn);
  // the kept chest lines when a list is cut: the outside chests' lines body.stock names
  const rCut = mk({ body: { me: { hp: '100/100', bag: {}, gear: '' } } }), gfCut = goalFrom(rCut), efCut = eventsFrom(rCut);
  const R = retrieve(rCut, { game, view: viewForCall(game, kg.openView(game, known), rCut, gfCut, efCut), table, goalFacts: gfCut, eventsFacts: efCut, stock: STOCK({ items: { CopperOre: 22 } }, null, [{ at: [-32, -1], line: 0, items: { CopperOre: 4 } }, { at: [-40, 2], line: 1, items: { Wood: 9 } }]) });
  ok((R.forced.get('chests') || new Set()).has(0) && !(R.forced.get('chests') || new Set()).has(1), 'an item in the chests: only the outside chest lines that hold it (body.stock says what each holds) are kept when the chests list is cut', JSON.stringify([...(R.forced.get('chests') || [])]));
}

console.log(fails === 0 ? `ALL ${checks} CHECKS OK` : `${fails}/${checks} FAILED`);
process.exit(fails === 0 ? 0 : 1);
