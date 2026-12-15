// report-fixture.mjs — shared test input builders for 4-zone reports, side-fact payloads, and /v1/plan bodies (tests only).
// Re-exports the per-domain report->side converters and provides valid default builders for all 7 side-fact kinds.
import { STOCK_V } from '../stock.mjs';
import { GOAL_FACTS_V } from '../goalfacts.mjs';
import { EVENTS_FACTS_V } from '../eventsfacts.mjs';
import { GEAR_FACTS_V } from '../gearfacts.mjs';
import { VITALS_FACTS_V } from '../vitalsfacts.mjs';
import { WORLD_FACTS_V } from '../worldfacts.mjs';
import { OBS_FACTS_V } from '../obsfacts.mjs';
import { stockFrom } from './stock-fixture.mjs';
import { vitalsFrom } from './vitals-fixture.mjs';
import { goalFrom } from './goal-fixture.mjs';
import { eventsFrom } from './events-fixture.mjs';
import { worldFrom } from './world-fixture.mjs';

export { stockFrom, vitalsFrom, goalFrom, eventsFrom, worldFrom };

const isPlainObj = (x) => !!x && typeof x === 'object' && !Array.isArray(x);
const mergeObj = (base, patch) => (
  isPlainObj(patch) ? { ...base, ...patch } : (patch !== undefined ? patch : base)
);

export function goalFacts(overrides = {}) {
  return {
    v: GOAL_FACTS_V,
    now: null,
    last: null,
    stopped: null,
    shown_fail_refs: [],
    plan_now: null,
    recent_first: null,
    last_decision: null,
    plan: [],
    latest_order_id: 0,
    orders: [],
    ...overrides,
  };
}

export function orderFact(id, state, text, overrides = {}) {
  return {
    id,
    state,
    text,
    is_cmd: false,
    ago_s: 3,
    unix: 1733500039,
    goal: null,
    ...overrides,
  };
}

export function eventsFacts(overrides = {}) {
  return {
    v: EVENTS_FACTS_V,
    chat: [],
    ...overrides,
  };
}

export function gearFacts(overrides = {}) {
  const base = {
    v: GEAR_FACTS_V,
    hand: { item: '', slot: -1, wear: 'none', broken: false, worn: false },
    worn: [],
    usable_picks: 2,
    broken_bag_slots: [],
    has_damaged_gear: false,
    alert: { has: false, trigger: '', items: [] },
    repair_station: { known: false, x: 0, y: 0, in_bag: false, in_base: false },
    maintain_options: { shown: false, count: 0 },
    maintenance: { has_pending: false, pending_kind: '', has_salvage: false, has_repair: false },
    shortages: null,
    first_repair: { shown: false, field: '' },
  };
  if (!isPlainObj(overrides)) return base;
  return {
    ...base,
    ...overrides,
    hand: mergeObj(base.hand, overrides.hand),
    alert: mergeObj(base.alert, overrides.alert),
    repair_station: mergeObj(base.repair_station, overrides.repair_station),
    maintain_options: mergeObj(base.maintain_options, overrides.maintain_options),
    maintenance: mergeObj(base.maintenance, overrides.maintenance),
    first_repair: mergeObj(base.first_repair, overrides.first_repair),
  };
}

export function vitalsFacts(overrides = {}) {
  const base = {
    v: VITALS_FACTS_V,
    hp: { now: 100, max: 100, tile: [0, 0] },
    can_recover_grave: false,
    fights: [],
    downs: [],
    losses: [],
    open_requests: [],
  };
  if (!isPlainObj(overrides)) return base;
  return {
    ...base,
    ...overrides,
    hp: mergeObj(base.hp, overrides.hp),
  };
}

export function worldFacts(overrides = {}) {
  const base = {
    v: WORLD_FACTS_V,
    smelt: { has_alert: false, has_overlap: false, has_deferred: false, stations: [], usable: {} },
    cook: { has_output: false },
    food: { hunger: 68 },
    farm: { has_work: false },
    experience: { recent: [] },
  };
  if (!isPlainObj(overrides)) return base;
  const smelt = mergeObj(base.smelt, overrides.smelt);
  if (isPlainObj(overrides.smelt)
    && 'stations' in overrides.smelt && !('usable' in overrides.smelt) && Array.isArray(smelt.stations)) {
    const autoUsable = {};
    for (const s of smelt.stations) {
      if (!s || typeof s !== 'object' || s.unknown) continue;
      if (s.out_item && Number.isInteger(s.out_now) && s.out_now > 0) {
        autoUsable[s.out_item] = autoUsable[s.out_item] || [0, 0];
        autoUsable[s.out_item][0] += s.out_now;
      }
      if (s.pending_item && Number.isInteger(s.pending) && s.pending > 0) {
        autoUsable[s.pending_item] = autoUsable[s.pending_item] || [0, 0];
        autoUsable[s.pending_item][1] += s.pending;
      }
    }
    smelt.usable = autoUsable;
  }
  return {
    ...base,
    ...overrides,
    smelt,
    cook: mergeObj(base.cook, overrides.cook),
    food: mergeObj(base.food, overrides.food),
    farm: mergeObj(base.farm, overrides.farm),
    experience: mergeObj(base.experience, overrides.experience),
  };
}

export function obsFacts(overrides = {}) {
  return {
    v: OBS_FACTS_V,
    suppressed_craft_items: [],
    ...overrides,
  };
}

export function stockFacts(know = {}, { base = null, outside_lines = [], stations = [], chests = [], scopes = null, v = STOCK_V } = {}) {
  const builtScopes = scopes || {
    know: { label: '아는 상자 합(남의 몫 포함)', summed: 0, items: {}, unseen: [], noway: [], ...know },
    ...(base ? { 'base:base': { label: '본 기지 상자 합', summed: 0, stale: false, items: {}, unseen: [], noway: [], ...base } } : {}),
  };
  return {
    v,
    scopes: builtScopes,
    outside_lines,
    stations,
    chests,
  };
}

export function makeReport(patch = {}) {
  const base = {
    wake: { trigger: 'host_said' },
    timeline: [],
    state: {
      work: {
        goal_now: { text: '없음', by: 'none' },
      },
      body: {
        me: { hp: '100/100', hunger: 60, hand: 'WoodMiningPick', tile: '0,0', bag: {}, gear: '' },
        inventory_actions: { bag_slots: [], equipment: '', chest_ids: [], operations: [] },
      },
      world: {
        base: { where: '(0,0)', distance: 0 },
        chests: [],
        cook: { pots: '', ingredients: '', best: '' },
        farm: { plots: 0, in_view: 0, empty: 0, growing: 0, dry: 0, ripe: 0, next_ripe_s: -1, seeds: '', seeds_in_chests: 0, hoe: '', water_can: '', water_known: 0 },
        can_do: { craft: {}, smelt: {}, stations_in_view: [] },
        places: ['base 기지 (0,0), 0칸'],
        host: { in_world: true },
      },
    },
    recent: {},
  };
  if (!isPlainObj(patch)) return base;
  const pState = isPlainObj(patch.state) ? patch.state : {};
  const pWork = isPlainObj(pState.work) ? pState.work : {};
  const pBody = isPlainObj(pState.body) ? pState.body : {};
  const pWorld = isPlainObj(pState.world) ? pState.world : {};
  return {
    ...base,
    ...patch,
    wake: mergeObj(base.wake, patch.wake),
    timeline: Array.isArray(patch.timeline) ? patch.timeline : base.timeline,
    state: {
      work: {
        ...base.state.work,
        ...pWork,
        goal_now: mergeObj(base.state.work.goal_now, pWork.goal_now),
      },
      body: {
        ...base.state.body,
        ...pBody,
        me: mergeObj(base.state.body.me, pBody.me),
        inventory_actions: mergeObj(base.state.body.inventory_actions, pBody.inventory_actions),
      },
      world: {
        ...base.state.world,
        ...pWorld,
        base: mergeObj(base.state.world.base, pWorld.base),
        cook: mergeObj(base.state.world.cook, pWorld.cook),
        farm: mergeObj(base.state.world.farm, pWorld.farm),
        can_do: mergeObj(base.state.world.can_do, pWorld.can_do),
        host: mergeObj(base.state.world.host, pWorld.host),
      },
    },
    recent: mergeObj(base.recent, patch.recent),
  };
}

export function makeOrderReport(order, patch = {}, { member = 'Gemini', host = 'Luminous', orderId = 9, agoS = 0, state = '받음', chatId = 1, alwaysChat = false } = {}) {
  const tlChat = order
    ? [{ kind: 'chat', id: chatId, who: host, to: member, to_me: true, ago_s: agoS, host: true, text: order }]
    : (alwaysChat ? [{ kind: 'chat', id: chatId, who: host, host: true, ago_s: agoS, text: '' }] : []);
  const pTimeline = Array.isArray(patch?.timeline) ? patch.timeline : null;
  const pWork = isPlainObj(patch?.state?.work) ? patch.state.work : {};
  const hostOrders = Object.hasOwn(pWork, 'host_orders')
    ? pWork.host_orders
    : (order ? [{ id: orderId, text: order, active: true, ago_s: agoS, state }] : undefined);
  return makeReport({
    ...patch,
    timeline: pTimeline !== null ? pTimeline : tlChat,
    state: {
      ...(isPlainObj(patch?.state) ? patch.state : {}),
      work: {
        ...pWork,
        ...(hostOrders !== undefined ? { host_orders: hostOrders } : {}),
      },
    },
  });
}

export function makeSideBundle(report, overrides = {}, {
  include = ['stock', 'goal_facts', 'events_facts', 'gear_facts', 'vitals_facts', 'world_facts', 'obs_facts'],
  member = null,
} = {}) {
  const out = {};
  for (const key of include) {
    if (Object.hasOwn(overrides, key)) {
      if (overrides[key] !== undefined) out[key] = overrides[key];
      continue;
    }
    if (key === 'stock') out.stock = stockFrom(report);
    else if (key === 'goal_facts') out.goal_facts = goalFrom(report);
    else if (key === 'events_facts') out.events_facts = eventsFrom(report, {}, { member });
    else if (key === 'gear_facts') out.gear_facts = gearFacts();
    else if (key === 'vitals_facts') out.vitals_facts = vitalsFrom(report);
    else if (key === 'world_facts') out.world_facts = worldFrom(report);
    else if (key === 'obs_facts') out.obs_facts = obsFacts();
  }
  for (const [k, v] of Object.entries(overrides)) {
    if (!Object.hasOwn(out, k) && v !== undefined) out[k] = v;
  }
  return out;
}

export function makePlanBody({
  member = 'claude',
  world = 'w',
  report_id = 1,
  goal_rev = 1,
  report = { wake: { trigger: 'goal_done' }, timeline: [], state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} }, recent: {} },
  sides = null,
  ...rest
} = {}) {
  return {
    member,
    world,
    report_id,
    goal_rev,
    report,
    ...(sides || {}),
    ...rest,
  };
}
