// 기지 자원 원칙 ② (basestock.on, 2026-11-15, 기지자원동기화 live-k5/principle-gap.md 2-3 1): the condition search reads the base
// stock table's chest rows of team.base (select-retrieve.mjs tableChests / stateOf). With the switch off the team.base chest row
// has no "(…)" head and the fact lines are byte for byte those of a report without it.
// Run: node test/select-basestock.test.mjs   (the fact-line blocks need the game graph: KG_DATA or Tools/knowledge/data)
import { findGame } from '../memgraph.mjs';
import * as kg from '../../knowledge/kg.mjs';
import { retrieve, viewForCall, loadTable, tableChests } from '../select-retrieve.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };

// the mod's rows (Core/AIShareBoard.BaseBody; the head Core/AIBaseStock.Head)
const ON = (body, head = '12초 전 읽음', n = 2) => `공용 상자 ${n}개(${head}): ${body}`;
const OFF = (body, n = 2) => `공용 상자 ${n}개: ${body}`;
const TWO = 'chest:InventoryChest@-80,37 빈 칸 14/18 CopperOre 3·Wood 40 · chest:InventoryChest@-76,38 빈 칸 17/18 CopperOre 4';
const STATIONS = 'Furnace 1개: station:Furnace@3,0 빔';

// ---------------------------------------------------------------- T1. the rows read (no game graph)
console.log('T1. tableChests reads the table rows only');
{
  const t = tableChests({ team: { base: [STATIONS, ON(TWO)] } });
  ok(t.length === 2 && t[0].at === '-80,37' && t[0].items.CopperOre === 3 && t[0].items.Wood === 40 && t[1].at === '-76,38' && t[1].items.CopperOre === 4 && !t[0].unseen && !t.some((x) => x.sum),
    'two table chests with their tiles and contents; the station row is not a chest row', JSON.stringify(t));
  const s = tableChests({ team: { base: [ON('든 것 합 CopperOre 6·Stone 120 · chest:InventoryChest@-80,37 빈 칸 14/18 · chest:InventoryChest@-76,38 못 봄', '3초 전 읽음', 18)] } });
  ok(s.length === 3 && s[0].sum && s[0].items.CopperOre === 6 && s[0].items.Stone === 120 && Object.keys(s[1].items).length === 0 && !s[1].unseen && s[2].unseen,
    'the cut row: the sum carries the contents, a cut chest none, a chest not read is unseen', JSON.stringify(s));
  const o = tableChests({ team: { base: [`[전초기지 tile:30,4] ${ON('chest:InventoryChest@31,5 빈 칸 10/18 CopperOre 2', '25분 전 읽은 값 — 기지가 멀어 지금 못 읽음', 1)}`, ON('chest:CopperChest@-92,32 빈 칸 27/27 비어 있음', '기억 값 — 아직 못 읽음', 1)] } });
  ok(o.length === 2 && o[0].base === '전초기지 tile:30,4' && o[0].items.CopperOre === 2 && o[1].base === '' && Object.keys(o[1].items).length === 0,
    'an outpost row (its label) and an empty chest; every head of AIBaseStock.Head is a table head', JSON.stringify(o));
  ok(tableChests({ team: { base: [OFF('chest:InventoryChest@-80,37 빈 칸 14/18 CopperOre 3·Wood 40(12초 전 Gemini 엶)')] } }).length === 0 && tableChests({}).length === 0 && tableChests({ team: {} }).length === 0,
    'switch off ("공용 상자 n개: …", no head) or no team: nothing read');
  // 상자분류정리 K6 (chestsort.on): the rule line heads team.base; a role chest's part has its tag ahead — read the same
  const RULE = '상자 규칙: chest 앞 [ ]는 용도. 본 기지 넣기·정리는 코드가 용도 상자로(지목 무시). 정리·정비는 물건 옮기기, 상자 더 놓기 아님. 빈 상자 0. 호스트 요청과 다르면 say로 까닭을 말함.';
  const tagged = tableChests({ team: { base: [RULE, STATIONS, ON('[광물] chest:InventoryChest@-80,37 빈 칸 14/18 CopperOre 3·Wood 40 · [블록2] chest:InventoryChest@-76,38 빈 칸 17/18 CopperOre 4')] } });
  ok(JSON.stringify(tagged) === JSON.stringify(t), 'K6: tagged parts ([광물], [블록2]) and the rule line read as the untagged row (the rule line is no table row)', JSON.stringify(tagged));
  const tagCut = tableChests({ team: { base: [ON('든 것 합 CopperOre 6·Stone 120 · [광물] chest:InventoryChest@-80,37 빈 칸 14/18 · [뺌] chest:InventoryChest@-76,38 못 봄', '3초 전 읽음', 18)] } });
  ok(JSON.stringify(tagCut) === JSON.stringify(s), 'K6: the cut row with tags ([뺌] on a chest not read) as without', JSON.stringify(tagCut));
}

const table = loadTable();
const { game } = findGame();
// a small report (as select-review.test.mjs): `order` is the host's open order
const mk = (order, patch = {}) => ({
  trigger: 'host_said', goal: null, goal_now: { text: '없음', by: 'none' }, step: null, extra: [], plan: null,
  host_order: order ? { id: 9, text: order, ago_s: 3, state: '받음' } : null, host_orders_open: [], chat: [{ from: 'Luminous', host: true, text: order || '' }],
  last_decision: null, last_answer_rejected: null, craft_needed: '', events: [],
  me: { hp: '100/100', hunger: 60, hand: 'WoodSword', tile: '0,0', bag: {}, gear: '곡괭이 3자루 중 쓸 수 있는 것 3자루' },
  recent_downs: [], lost_on_down: [], avoid: [], can_do: { smelt: { 'station:Furnace@3,0': ['CopperBar: CopperOre 1개당 1개'] }, stations_in_view: [] },
  smelt_stations: ['station:Furnace@3,0: 입력 빈 칸'], chests: [], places: ['base 기지 (0,0), 0칸', 'station:Furnace@3,0 본 제작대, 3칸', 'station:CopperWorkbench@4,0 본 제작대, 4칸'],
  places_more: {}, experience: { running: null, recent: [], by_goal: [] }, host: { in_world: true }, ...patch,
});
const CHEST = (at, what) => `InventoryChest (${at}) 5칸, Gemini가 놓음: 1분 전에 열었을 때 빈 칸 2/18, 든 것 ${what}`;

if (!game) console.log('fact lines: SKIPPED (no KG data: set KG_DATA)');
else {
  const id = (n) => +game.byName.get(n).slice(2);
  const known = { seenId: ['CopperWorkbench', 'Furnace', 'WoodenWorkBench', 'CopperOre', 'Wood', 'InventoryChest', 'CopperBar', 'CopperMiningPick'].map(id), heldId: ['WoodMiningPick'].map(id) };
  const run = (r) => retrieve(r, { game, view: viewForCall(game, kg.openView(game, known), r), table });
  const facts = (r) => run(r).facts.join('\n');
  const SMELT = '@Gemini 구리 주괴 5개 제련해 줘', PICK = '@Gemini 구리 곡괭이 만들어 줘';

  // ---------------------------------------------------------------- T2. on: what the base chests hold counts
  console.log('T2. on: the table chests are counted');
  {
    const r = mk(SMELT, { team: { base: [STATIONS, ON(TWO)] } }), R = run(r), F = R.facts.join('\n');
    ok(/구리 광석\(CopperOre\) ×5 \[가방 0\/5, 상자 \(-80,37\)에 3, \(-76,38\)에 4 — 합 7\(기지 상자 표\) → 꺼내면 충족\]/.test(F) && !/아는 상자 없음|모자람/.test(F),
      'ore for 5 bars in two base chests (chests empty): named by tile, judged by the sum, "(기지 상자 표)", nothing lacking', F);
    ok(R.goals.has('take') && ![...(R.forced.get('chests') || [])].some((i) => i == null), 'the take section goes with it; no list line of chests is forced for a table chest');
    const s = mk(SMELT, { team: { base: [ON('든 것 합 CopperOre 6·Stone 120 · chest:InventoryChest@-80,37 빈 칸 14/18 · chest:InventoryChest@-76,38 빈 칸 17/18', '3초 전 읽음', 18)] } });
    ok(/구리 광석\(CopperOre\) ×5 \[가방 0\/5, 기지 상자 합에 6\(기지 상자 표\) → 꺼내면 충족\]/.test(facts(s)), 'the cut row: the sum counts once (the cut chests add nothing)', facts(s));
    const m = mk(SMELT, { chests: [CHEST('-32,30', 'CopperOre 1')], team: { base: [`[전초기지 tile:30,4] ${ON('chest:InventoryChest@31,5 빈 칸 10/18 CopperOre 4', '25분 전 읽은 값 — 기지가 멀어 지금 못 읽음', 1)}`] } });
    ok(/구리 광석\(CopperOre\) ×5 \[가방 0\/5, 상자 \(-32,30\)에 1, \(31,5\)에 4 — 합 5\(열어 본 때·기지 상자 표 기준\) → 꺼내면 충족\]/.test(facts(m)), 'a chest line and an outpost table chest: both, the chest line first, the words say both sources', facts(m));
  }

  // ---------------------------------------------------------------- T3. on: what they do not hold
  console.log('T3. on: a thing the table chests do not hold');
  {
    const F = facts(mk(PICK, { team: { base: [ON('chest:InventoryChest@-80,37 빈 칸 14/18 Wood 40')] } }));
    ok(/구리 주괴\(CopperBar\) ×2 \[가방 0\/2, 열어 본 상자·기지 상자 표에는 없음 → 2개 모자람/.test(F) && !/아는 상자 없음/.test(F), 'bars in no base chest: "기지 상자 표에는 없음", never "아는 상자 없음"', F);
    const U = facts(mk(PICK, { team: { base: [ON('chest:InventoryChest@-80,37 빈 칸 14/18 Wood 40 · chest:InventoryChest@-76,38 못 봄')] } }));
    ok(/구리 주괴\(CopperBar\) ×2 \[가방 0\/2, 열어 본 상자·기지 상자 표에는 없음 — 안을 못 본 상자 1개는 아직 모름 → 2개 모자람/.test(U), 'a table chest not read yet: "아직 모름" for it', U);
  }

  // ---------------------------------------------------------------- T4. off: the same bytes
  console.log('T4. off: the fact lines are as without team.base');
  {
    for (const [order, chests] of [[SMELT, []], [PICK, []], [SMELT, [CHEST('-32,30', 'CopperOre 2')]]]) {
      const without = run(mk(order, { chests })), off = run(mk(order, { chests, team: { base: [STATIONS, OFF('chest:InventoryChest@-80,37 빈 칸 14/18 CopperOre 3·Wood 40(12초 전 Gemini 엶) · chest:InventoryChest@-76,38 빈 칸 17/18 CopperBar 4(1분 전 Gemini 엶)')] } }));
      ok(JSON.stringify(off.facts) === JSON.stringify(without.facts) && JSON.stringify([...off.goals]) === JSON.stringify([...without.goals]), `off row, ${order} / chests ${chests.length}: facts and goal kinds the same`, `${off.facts.join(' | ')}\n         ${without.facts.join(' | ')}`);
    }
    ok(/아는 상자 없음 → 2개 모자람/.test(facts(mk(PICK, { team: { base: [OFF('chest:InventoryChest@-80,37 빈 칸 14/18 Wood 40(12초 전 Gemini 엶)')] } }))), 'off, no chests: the words as before ("아는 상자 없음")');
  }

  // ---------------------------------------------------------------- T5. K6 검수 L3: a chest line with its role word reads as without
  console.log('T5. on: a chests line with its role word ahead');
  {
    const CHESTQ = '@Gemini 나무 상자 어디 있어?';
    const none = run(mk(CHESTQ)), plain = run(mk(CHESTQ, { chests: [CHEST('-32,30', 'CopperOre 1')] })), tagged = run(mk(CHESTQ, { chests: [`[광물] ${CHEST('-32,30', 'CopperOre 1')}`] }));
    // with no chest known the host's chest gets its line ('아는 곳 없음'); a known placed one (got) none — the role word must not lose it
    ok(/아는 곳 없음/.test(none.facts.join('\n')) && !/아는 곳 없음/.test(plain.facts.join('\n')) && JSON.stringify(tagged.facts) === JSON.stringify(plain.facts),
      'the placed chest is known the same with "[광물] " ahead (no "아는 곳 없음" line)', `${none.facts.join(' | ')}\n         ${tagged.facts.join(' | ')}\n         ${plain.facts.join(' | ')}`);
  }
}

console.log(fails ? `${fails}/${checks} FAILED` : `ALL ${checks} CHECKS OK${game ? '' : ' — WARNING: the fact-line blocks were SKIPPED (no KG data: set KG_DATA)'}`);
process.exit(fails ? 1 : 0);
