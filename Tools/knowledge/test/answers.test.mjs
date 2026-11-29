// What a character is answered about things the game knowledge holds little of (2026-11-11 게임지식-답-수정; session
// 코어키퍼-AI-캐릭터 work/2026-11/2026-11-11-게임지식-답-수정.md): a facility nothing is made at (the repair station),
// a thing with no known way to get it (scrap parts), a thing a report only names, and — when the graph was built
// from the rules.json of that work — the repair/salvage rules, the facility link and the aliases.
// Runs against the real built graph. Run: node test/answers.test.mjs [--kg <Tools/knowledge/data>]
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import * as kg from '../kg.mjs';
import * as M from '../../ai-bridge/memgraph.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const arg = (k, d) => { const i = process.argv.indexOf(`--${k}`); return i > 0 ? process.argv[i + 1] : d; };
const KG = arg('kg', process.env.KG_DATA || path.join(HERE, '..', 'data'));
const g = kg.loadGraph(KG);
let fails = 0, n = 0;
const ok = (c, msg, got = '') => { n++; if (!c) fails++; console.log(`  [${c ? 'OK' : 'FAIL'}] ${msg}${c || !got ? '' : `\n      got: ${String(got).slice(0, 700)}`}`); };
const id = (name) => Object.values(g.nodes).find((x) => x.name === name && x.id > 0 && g.nodes[`o:${x.id}`] === x).id;
const view = (seen = [], held = []) => kg.openView(g, { seenId: seen.map(id), heldId: held.map(id), tiles: [], dropSrc: [], dropItem: [] });
const T = (l) => l.join('\n');
const REPAIR = `o:${id('SalvageAndRepairStation')}`, SCRAP = `o:${id('ScrapPart')}`, BENCH = `o:${id('WoodenWorkBench')}`, CUBENCH = `o:${id('CopperWorkbench')}`, WOOD = `o:${id('Wood')}`, CHEST = `o:${id('InventoryChest')}`;
const NOT_SEEN = '(본 적 없는 제작대라 목록을 모름)';

console.log('1. station of something nothing is made at');
{
  const v = view(['WoodenWorkBench', 'SalvageAndRepairStation', 'Wood', 'InventoryChest']);
  const s = kg.station(g, REPAIR, v), t = T(s);
  ok(s[0].startsWith('(여기서 만드는 레시피 목록이 없는 시설') && !t.includes('본 적 없는'), 'the repair station (seen, no recipes in the game data): "a facility without a recipe list", not "not seen yet"', t);
  ok(t.includes('설명: 도구와 장비 등 필요 없는 물건을 폐기 처분하거나 부서진 물건을 정비합니다.') && /만드는 곳: 기본 작업대\(WoodenWorkBench\).* \/ 재료: 나무\(Wood\) ×5, 구리 주괴\(CopperBar\) ×5/.test(t), 'with its description (as uses gives it) and how it is made (as how gives it)', t);
  ok(new Set(s).size === s.length && !/아는 쓰임 없음|아는 얻는 법 없음/.test(t), 'no line twice, no "nothing known" line', t);
  ok(kg.station(g, CHEST, v)[0].startsWith('(여기서 만드는 레시피 목록이 없는 시설') && T(kg.station(g, CHEST, v)).includes('보관 칸'), 'a chest: the same form, with its storage line');
  ok(T(kg.station(g, WOOD, v)) === '(제작대가 아님: 여기서 만드는 레시피 목록이 없음 — 쓰임은 uses, 얻는 법은 how로 봄)', 'a material: "no station" in one line', T(kg.station(g, WOOD, v)));
  // a real station that is open only as a recipe result of a seen station: the old words stay
  ok(v.open.has(CUBENCH) && !v.stations.has(CUBENCH) && T(kg.station(g, CUBENCH, v)) === NOT_SEEN, 'a station with recipes that was never seen: "not seen yet", as before', T(kg.station(g, CUBENCH, v)));
  ok(T(kg.station(g, REPAIR, view(['Wood']))) === '(이 캐릭터에게 열리지 않음)', 'not open: closed, as before');
  ok(kg.station(g, BENCH, v).length > 5 && !T(kg.station(g, BENCH, v)).includes('시설'), 'a seen station: its recipe list, as before');
  ok(T(kg.station(g, REPAIR, null)) === '(레시피 없음 — 뽑기 전이면 레시피 데이터가 아직 없음)', 'the developer view is as before');
  ok(kg.isFacility(g, REPAIR) && kg.isFacility(g, CHEST) && !kg.isFacility(g, WOOD) && !kg.isFacility(g, SCRAP), 'isFacility: the repair station and a chest, not a material');
}

console.log('2. how of a thing with no known way to get it');
{
  const v = kg.widenView(g, view(['Wood']), [], [SCRAP]);
  const h = kg.how(g, SCRAP, v);
  ok(h[0] === '(아는 얻는 법 없음)' && h[1] === '설명: 필요 없는 아이템을 분해하여 얻은 다양한 소재입니다. 분해 및 수리 작업대에서 아이템을 수리하는 데 씁니다.', 'scrap parts: "nothing known" and the game\'s description under it', T(h));
  ok(!T(kg.how(g, WOOD, view(['Wood', 'WoodenWorkBench']))).includes('설명: ') || T(kg.how(g, WOOD, view(['Wood']))).includes('(아는 얻는 법 없음)'), 'the description is added only under "nothing known"');
  const dev = kg.how(g, SCRAP, null);
  ok(!dev.some((l) => l.startsWith('설명: ')), 'the developer view is as before (no description line)', T(dev));
}

console.log('3. a thing a report only names (widenView named)');
{
  const base = view(['Wood']);
  const named = kg.widenView(g, base, [], [CUBENCH, SCRAP]);
  ok(named.open.has(CUBENCH) && named.open.has(SCRAP) && !named.stations.has(CUBENCH) && named.recipes.size === base.recipes.size, 'named: the object opens; a named station is not a seen station (no recipe opens)');
  ok(T(kg.station(g, CUBENCH, named)) === NOT_SEEN, 'its recipe list stays "not seen yet"', T(kg.station(g, CUBENCH, named)));
  const seen = kg.widenView(g, base, [CUBENCH]);
  ok(seen.stations.has(CUBENCH) && seen.recipes.size > base.recipes.size, 'seen (as before): the station opens with its recipes');
  ok(!base.open.has(SCRAP) && !base.open.has(CUBENCH), 'the view given is not changed');
  ok(kg.resolve(g, 'ScrapPart', base) === null && kg.resolve(g, 'ScrapPart', named) === SCRAP && kg.resolve(g, '폐품 조각', named) === SCRAP, 'name lookup: closed before, by ObjectID name and by the game\'s Korean name after');
}

console.log('4. recall game answers (memgraph)');
{
  const { game } = M.findGame(KG);
  const v = kg.widenView(game, kg.openView(game, { seenId: ['WoodenWorkBench', 'SalvageAndRepairStation', 'Wood'].map(id), heldId: [] }), [], [SCRAP]);
  const q = (op, target, vv = v) => M.runQuery({ game, view: vv, idx: { ev: [] } }, { q: 'game', op, target });
  ok(q('station', 'SalvageAndRepairStation').text.includes('레시피 목록이 없는 시설') && !q('station', 'SalvageAndRepairStation').err, 'game station SalvageAndRepairStation: the facility answer');
  ok(q('how', 'ScrapPart').text.includes('설명: 필요 없는 아이템을 분해하여'), 'game how ScrapPart: the description line');
  const closed = kg.openView(game, { seenId: ['Wood'].map(id), heldId: [] });
  // 범위 밖 안내 (2026-11-12, memgraph): the first line as before, then one line that the character does not know it yet
  ok(q('how', 'ScrapPart', closed).text === "'ScrapPart'를 하나로 정하지 못함 (열린 것 가운데 없음)\n이 캐릭터의 열린 게임 지식에 없음(열리지 않음)" && q('how', 'ScrapPart', closed).err === 'target', 'not open: the words of "not among the open things" as before, and "not known yet"', q('how', 'ScrapPart', closed).text);
}

// ---- the rules, the link and the aliases of rules.json (a graph built before them: skipped, said so)
const hasNew = !!g.nodes['r:repair-scrap'];
if (!hasNew) console.log(`5–7. SKIPPED: the graph at ${KG} was built before the repair rules (rules.json 2026-11-11): rebuild with build.mjs`);
else {
  console.log('5. repair and salvage rules');
  {
    const v = view(['Wood']);
    const rep = g.nodes['r:repair-scrap'], sal = g.nodes['r:salvage-scrap'];
    ok(rep && sal && !rep.facts && !sal.facts && rep.src.length >= 3 && sal.src.length >= 3, 'both rules are hand-written rules with their sources');
    for (const k of [REPAIR, SCRAP]) ok(['r:repair-scrap', 'r:salvage-scrap'].every((r) => (g.in[k]?.rule_about || []).some((e) => e[1] === r)), `both rules are about ${g.nodes[k].name}`);
    ok(kg.ruleKeys(g, v).includes('r:repair-scrap') && T(kg.rule(g, '수리', v)).includes('r:repair-scrap') && T(kg.rule(g, '분해', v)).includes('r:salvage-scrap') && T(kg.rule(g, '고철', v)).includes('r:salvage-scrap'), 'open to every character; found by 수리, 분해, 고철');
    ok(/폐품 조각\(ScrapPart\)만 든다/.test(rep.text) && /올림\(기본값 × 닳은 비율\)/.test(rep.text) && /폐품 조각\(ScrapPart\)이 나온다/.test(sal.text) && /30%\(내구도 0\)~49%\(내구도 가득\)/.test(sal.text), 'the sentences the code was checked for: scrap only, cost by wear; salvage gives scrap and 30–49% of the materials');
    ok(!/명령|maintain|AI|모드/.test(rep.text + sal.text), 'nothing about what the mod can or cannot do');
    const seen = view(['WoodenWorkBench', 'SalvageAndRepairStation']);
    const s = kg.station(g, REPAIR, seen);
    ok(s.filter((l) => l.startsWith('규칙 r:')).length === 2 && s.findIndex((l) => l.startsWith('만드는 곳')) < s.findIndex((l) => l.startsWith('규칙 r:')), 'station of the repair station: both rules, after how it is made', T(s));
    ok(kg.how(g, SCRAP, seen).some((l) => l.startsWith('규칙 r:salvage-scrap')) && kg.uses(g, SCRAP, seen).some((l) => l.startsWith('규칙 r:repair-scrap')), 'how/uses of scrap parts carry the rules');
  }
  console.log('6. the repair station opens scrap parts (uses_item)');
  {
    ok((g.out[REPAIR]?.uses_item || []).some((e) => e[2] === SCRAP), 'the link is in the graph');
    ok(view(['SalvageAndRepairStation']).open.has(SCRAP), 'seen the station: scrap parts are open');
    ok(view(['WoodenWorkBench']).open.has(REPAIR) && view(['WoodenWorkBench']).open.has(SCRAP), 'the station open as a recipe of a seen workbench: scrap parts open too');
    ok(!view(['Wood']).open.has(SCRAP), 'neither open: scrap parts stay closed');
    ok(kg.widenView(g, view(['Wood']), [], [REPAIR]).open.has(SCRAP) && kg.widenView(g, view(['Wood']), [REPAIR]).open.has(SCRAP), 'a report that names or shows the station opens them as well');
  }
  console.log('7. aliases');
  {
    const v = view(['WoodenWorkBench']), none = view(['Wood']);
    ok(kg.resolve(g, '수리대', v) === REPAIR && kg.resolve(g, '고철', v) === SCRAP && kg.resolve(g, '폐품', v) === SCRAP, '수리대 -> the repair station, 고철·폐품 -> scrap parts');
    ok(kg.resolve(g, '고철', none) === null && kg.search(g, '고철', none).hits === 0, 'an alias does not open anything: closed stays closed');
    ok(kg.search(g, '고철', v).lines.join('\n').includes(`${SCRAP} 폐품 조각(ScrapPart)`) && kg.search(g, '수리대', v).hits === 1, 'find 고철 / 수리대');
    ok(kg.resolve(g, '분해 및 수리 작업대', v) === REPAIR && kg.resolve(g, '나무', v) === WOOD, 'the game\'s own names resolve as before');
    const own = new Set(Object.entries(g.nodes).filter(([k]) => k.startsWith('o:')).flatMap(([, x]) => [x.name, x.ko, x.en].filter(Boolean).map((s) => s.toLowerCase())));
    ok(Object.values(g.nodes).every((x) => (x.alias || []).every((a) => !own.has(a.toLowerCase()))), 'no alias is the game name of an object');
    const { game } = M.findGame(KG);
    const r = M.runQuery({ game, view: kg.openView(game, { seenId: [id('WoodenWorkBench')], heldId: [] }), idx: { ev: [] } }, { q: 'game', op: 'how', target: '수리대' }).text;
    ok(r.startsWith(`${REPAIR} 분해 및 수리 작업대(SalvageAndRepairStation) (how`) && (r.match(/r:repair-scrap/g) || []).length === 1, 'recall game how 수리대: the station, each rule once', r);
  }
}

console.log(fails ? `${fails}/${n} FAILED` : `ALL ${n} ANSWER CHECKS OK${hasNew ? '' : ' — WARNING: the rule, link and alias blocks were SKIPPED (the graph has no repair rules: rebuild it)'}`);
process.exit(fails ? 1 : 0);
