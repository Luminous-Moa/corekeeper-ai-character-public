// sidefacts.test.mjs — the side-value rule (sidefacts.mjs readSide) and stock.mjs readStock on it: the version check, a
// missing value → unknown and a warning, a value parse cannot use, and readStock's results the same as before it was put on
// the rule (old below: stock.mjs readStock as it was at 6e676b5c5) on the stock fixtures (stock-fixture.mjs) and odd bodies. No game, no CLI.
// Run: node test/sidefacts.test.mjs
import { readSide, UNKNOWN, isSide, makeSideBundle, isSideBundle } from '../sidefacts.mjs';
import { readStock, STOCK_V } from '../stock.mjs';
import { readVitalsFacts, VITALS_FACTS_V } from '../vitalsfacts.mjs';
import { readWorldFacts, WORLD_FACTS_V } from '../worldfacts.mjs';
import { readObsFacts, OBS_FACTS_V } from '../obsfacts.mjs';
import { stockFrom } from './stock-fixture.mjs';

let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const J = JSON.stringify;

// ---- readSide
const parse = (x) => (Array.isArray(x.list) ? { value: x.list.length } : { why: 'has no list' });
const o = { v: 2, parse, unknown: 'counts not known' };
{ const r = readSide({ side: { v: 2, list: [1, 2] } }, 'side', o);
  ok(r.known === true && r.state === 'known' && r.value === 2 && r.warning === '', `the version read: known, the parsed value, no warning (${J(r)})`); }
for (const [what, body, warn] of [
  ['no body', undefined, 'body.side missing: counts not known'],
  ['no value', {}, 'body.side missing: counts not known'],
  ['null', { side: null }, 'body.side missing: counts not known'],
  ['a string', { side: 'v2' }, 'body.side missing: counts not known'],
  ['another version', { side: { v: 1, list: [] } }, 'body.side v 1 (reads v 2): counts not known'],
  ['no version', { side: { list: [] } }, 'body.side v undefined (reads v 2): counts not known'],
  ['a value parse cannot use', { side: { v: 2 } }, 'body.side has no list: counts not known'],
]) {
  const r = readSide(body, 'side', o);
  ok(r.known === false && r.state === UNKNOWN && r.value === null && r.warning === warn, `${what}: unknown and the warning "${r.warning}"`);
}
ok(readSide({ side: { v: 2 } }, 'side', { v: 2 }).value?.v === 2, 'no parse: the value as it is');
ok(readSide({ report: { v: 2, list: [] }, side: undefined }, 'side', o).known === false, 'another field of the body (the report) is never read instead');

// ---- readStock on the rule = direct v2 parser
function oldReadStock(stock) {
  const v = stock && typeof stock === 'object' ? stock.v : undefined;
  const scopes = v === STOCK_V && stock.scopes && typeof stock.scopes === 'object' ? stock.scopes : null;
  const k = scopes?.know && typeof scopes.know === 'object' ? scopes.know : null;
  const know = k ? { label: String(k.label || '아는 상자 합(남의 몫 포함)'), items: k.items && typeof k.items === 'object' ? k.items : {}, noway: Array.isArray(k.noway) ? k.noway : [], unseen: Array.isArray(k.unseen) ? k.unseen : [] } : null;
  const outsideLines = Array.isArray(stock?.outside_lines) ? stock.outside_lines.map((x) => ({ ...(Array.isArray(x?.at) && x.at.length === 2 && Number.isInteger(x.at[0]) && Number.isInteger(x.at[1]) ? { at: [x.at[0], x.at[1]] } : {}), line: +x?.line, items: x?.items && typeof x.items === 'object' ? x.items : {} })).filter((x) => Number.isInteger(x.line) && x.line >= 0) : [];
  const stations = Array.isArray(stock?.stations) ? stock.stations.filter((x) => x && typeof x === 'object' && typeof x.id === 'string' && x.id).map((x) => ({ key: String(x.key || ''), kind: String(x.kind || ''), id: x.id, x: Number.isFinite(+x.x) ? +x.x : 0, y: Number.isFinite(+x.y) ? +x.y : 0, inView: Boolean(x.in_view) })) : [];
  const chests = Array.isArray(stock?.chests) ? stock.chests.filter((x) => x && typeof x === 'object' && Number.isFinite(+x.x) && Number.isFinite(+x.y)).map((x) => ({ key: String(x.key || ''), id: String(x.id || ''), x: +x.x, y: +x.y, base: String(x.base || ''), opened: null, free: null, slots: null, openedUnix: 0, noway: false, fromTable: false, tableLive: false, tableStale: false, promptVisible: true, bossReward: false, role: null, items: null })) : [];
  const warning = !stock || typeof stock !== 'object' ? 'body.stock missing: chest counts not known' : v !== STOCK_V ? `body.stock v ${v} (reads v ${STOCK_V}): chest counts not known` : !know ? 'body.stock has no know scope: chest counts not known' : '';
  return { has: !!know, know: know && !warning ? know : null, bases: new Map(), standing: '', baseLines: [], baseBounds: [], targeted: new Set(), targetedTakes: [], outsideLines: warning ? [] : outsideLines, stations: warning ? [] : stations, chests: warning ? [] : chests, nowayShown: { base: [], chests: [] }, hasChestDetail: false, warning };
}
const chests = ['InventoryChest (3,4) 든 것 Wood 10, CopperOre 5', 'InventoryChest (-8,2) 안을 아직 못 봄', 'area: 기지', 'InventoryChest (31,16) 든 것 TinOre 2 외', 'InventoryChest (1,1) 든 것 Wood 4'];
const fx = [stockFrom({ state: { world: { chests } } }), stockFrom({ state: { world: { chests } } }, { items: { Wood: 3 }, noway: [{ at: [31, 16], items: { TinOre: 2 } }] }), stockFrom({ state: { world: { chests: [] } } }), stockFrom({})];
const odd = [undefined, null, 0, '', 'stock', [], [1], { v: 2 }, { v: 1, scopes: { know: {} } }, { v: '2', scopes: { know: {} } }, { v: 2, scopes: null }, { v: 2, scopes: { know: null } }, { v: 2, scopes: { know: 'x' } },
  { v: 2, scopes: { mine: {} }, outside_lines: [{ line: 3, items: { A: 1 } }] }, { v: 0, scopes: { know: { items: { A: 1 } } }, outside_lines: [{ line: 3 }] }];
const all = [...fx, ...odd];
const diff = all.filter((s) => J(readStock(s)) !== J(oldReadStock(s)));
ok(!diff.length, `readStock = direct v2 parser on ${all.length} stocks (${fx.length} from stock-fixture.mjs, ${odd.length} odd bodies)`, J(diff.slice(0, 2)));
{ const sEmpty = readStock({ v: 2, scopes: { know: {} } });
  const sMalformed = readStock({ v: 2, scopes: { know: { label: '', items: null, noway: {}, unseen: 'x' } }, outside_lines: [], stations: [], chests: [] });
  ok(!sEmpty.has && sEmpty.warning.includes('invalid know.items') && !sMalformed.has && sMalformed.warning.includes('invalid know.items'),
    'readStock rejects v2 bodies missing required know/top-level schema fields with a warning'); }
{ const s = readStock(fx[1]);
  ok(s.has && s.know.items.Wood === 17 && s.know.noway.length === 1 && s.know.unseen.length === 1 && s.outsideLines.length === 3 && s.chests.length === 4 && s.warning === '', `a fixture stock read (${J(s.know.items)})`); }
ok(readStock(undefined).warning === 'body.stock missing: chest counts not known' && readStock({ v: 1, scopes: { know: {} } }).warning === 'body.stock v 1 (reads v 2): chest counts not known' && readStock({ v: 9 }).warning === 'body.stock v 9 (reads v 2): chest counts not known' && readStock({ v: 2 }).warning === 'body.stock has no know scope: chest counts not known',
  'readStock warnings: missing, v1 rejected, another version, no know scope (the selection log\'s stock_warning)');
ok(VITALS_FACTS_V === 1 && readVitalsFacts(undefined).warning.startsWith('body.vitals_facts missing:')
  && readVitalsFacts({ v: 99 }).warning.startsWith('body.vitals_facts v 99 (reads v 1):')
  && readVitalsFacts({ v: 1, hp: { now: 100, max: 100 }, can_recover_grave: false, fights: [], downs: [], losses: {}, open_requests: [] }).warning.startsWith('body.vitals_facts invalid losses:'),
  'readVitalsFacts on readSide: missing, version mismatch, and malformed required field warnings');
ok(WORLD_FACTS_V === 5 && readWorldFacts(undefined).warning.startsWith('body.world_facts missing:')
  && readWorldFacts({ v: 4 }).warning.startsWith('body.world_facts v 4 (reads v 5):')
  && readWorldFacts({ v: 3 }).warning.startsWith('body.world_facts v 3 (reads v 5):')
  && readWorldFacts({ v: 2 }).warning.startsWith('body.world_facts v 2 (reads v 5):')
  && readWorldFacts({ v: 99 }).warning.startsWith('body.world_facts v 99 (reads v 5):')
  && readWorldFacts({ v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [null], usable: {} }, cook: { has_output: false }, food: { hunger: 50 }, farm: { has_work: false }, experience: { recent: [] } }).warning.startsWith('body.world_facts invalid smelt.stations entry:')
  && readWorldFacts({ v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [{ key: 'station:Furnace@1,0', unknown: true }, { key: 'station:Furnace@1,0', unknown: true }], usable: {} }, cook: { has_output: false }, food: { hunger: 50 }, farm: { has_work: false }, experience: { recent: [] } }).warning.startsWith('body.world_facts duplicate smelt.stations key:')
  && readWorldFacts({ v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [] }, cook: { has_output: false }, food: { hunger: 50 }, farm: { has_work: false }, experience: { recent: [] } }).warning.startsWith('body.world_facts invalid smelt.usable:')
  && readWorldFacts({ v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [], usable: { CopperBar: [-1, 0] } }, cook: { has_output: false }, food: { hunger: 50 }, farm: { has_work: false }, experience: { recent: [] } }).warning.startsWith('body.world_facts invalid smelt.usable entry:')
  && readWorldFacts({ v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [], usable: {} }, cook: { has_output: false }, food: { hunger: 50 }, farm: { has_work: 'true' }, experience: { recent: [] } }).warning.startsWith('body.world_facts invalid farm:')
  && readWorldFacts({ v: 5, smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [], usable: {} }, cook: { has_output: false }, food: { hunger: 50 }, farm: { has_work: false }, experience: { recent: [null] } }).warning.startsWith('body.world_facts invalid experience.recent entry:'),
  'readWorldFacts v5 on readSide: missing, v4/v3/v2/version mismatch, duplicate station key, missing/malformed smelt.usable, and malformed station/farm/experience entry warnings');
{ const oOk = readObsFacts({ v: 1, suppressed_craft_items: ['CopperBar', 'Wood'] });
  const oWireFalse = readObsFacts({ v: 1, known: false, suppressed_craft_items: ['CopperBar'] });
  const oWireTrue = readObsFacts({ v: 1, known: true, suppressed_craft_items: ['CopperBar'] });
  const oSpoof = readObsFacts({ known: true, suppressed_craft_items: ['CopperBar'] });
  ok(OBS_FACTS_V === 1 && oOk.known && oOk.warning === '' && J(oOk.suppressedCraftItems) === '["CopperBar","Wood"]'
    && oWireFalse.known && oWireFalse.warning === '' && J(oWireFalse.suppressedCraftItems) === '["CopperBar"]'
    && oWireTrue.known && oWireTrue.warning === '' && J(oWireTrue.suppressedCraftItems) === '["CopperBar"]'
    && !oSpoof.known && oSpoof.warning.startsWith('body.obs_facts v undefined (reads v 1):')
    && !readObsFacts(undefined).known && readObsFacts(undefined).warning.startsWith('body.obs_facts missing:')
    && !readObsFacts({ v: 0, suppressed_craft_items: [] }).known && readObsFacts({ v: 0, suppressed_craft_items: [] }).warning.startsWith('body.obs_facts v 0 (reads v 1):')
    && !readObsFacts({ v: 1, suppressed_craft_items: 'CopperBar' }).known && readObsFacts({ v: 1, suppressed_craft_items: [123] }).warning.startsWith('body.obs_facts invalid suppressed_craft_items entry:'),
    'readObsFacts v1 on readSide: valid items (incl. wire known:false/true), spoofed known:true rejected, missing, version mismatch, and malformed entries');
  const b = makeSideBundle({ obs: oOk });
  ok(isSide('obs_facts', oOk) && !isSide('obs_facts', JSON.parse(J(oOk))) && !isSide('obs_facts', { known: true, suppressedCraftItems: ['CopperBar'] })
    && isSideBundle(b) && !isSideBundle({ obs: oOk }) && !isSideBundle(JSON.parse(J(b))),
    'sidefacts symbol markers: validated values and bundles are recognized while wire JSON clones and plain objects are never accepted'); }

console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
