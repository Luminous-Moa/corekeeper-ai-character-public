// report-shape.mjs — shape detection ('flat' | 'four_zone'), canonical flat projection with four-zone display path
// mapping, and consecutive four-zone timeline/recent boundary invariant verification.

const isPlainObj = (v) => v != null && typeof v === 'object' && !Array.isArray(v);

const FOUR_ZONE_KEYS = ['wake', 'timeline', 'state', 'recent'];

const OUTCOME_KO = {
  completed: '완료',
  blocked: '막힘',
  unknown: '결과 모름',
  system: '실행 장애',
  cancelled: '취소',
  empty: '빈손 꺼내기(완료 아님)',
  replaced: '다른 목표로 바뀜',
  exhausted: '탐험할 곳 없음',
};

const EVENT_WORD_TO_OUTCOME = {
  '완료': 'completed',
  '완료(위쪽이 끝냄)': 'completed',
  '막힘': 'blocked',
  '결과 모름': 'unknown',
  '모름': 'unknown',
  '실행 장애': 'system',
  '시스템': 'system',
  '호스트가 취소': 'cancelled',
  '내려놓음(hold)': 'cancelled',
  '코드가 바꿈': 'cancelled',
  '취소': 'cancelled',
  '빈손 꺼내기(완료 아님)': 'empty',
  '빈손 꺼내기': 'empty',
  '다른 목표로 바뀜': 'replaced',
  '탐험할 곳 없음': 'exhausted',
};

const WORK_DIRECT_KEYS = ['step', 'extra', 'avoid', 'craft_needed'];
const BODY_DIRECT_KEYS = [
  'me', 'hp_note', 'hunger_note', 'maintain_options', 'reinforce_options',
  'first_repair_station', 'repair_station_note', 'inventory_actions',
  'tidy_ask', 'tidy_put', 'lock', 'gear_sets', 'lost_on_down', 'open_requests',
];
const WORLD_DIRECT_KEYS = [
  'base', 'base_boundary', 'chests', 'bag_storable', 'team',
  'smelt_stations', 'smelt_deferred', 'cook', 'farm', 'food', 'food_sources',
  'can_do', 'places', 'places_more', 'memory', 'host', 'visible_players',
];

export function detectShape(report) {
  if (!isPlainObj(report)) return 'flat';
  const keys = Object.keys(report);
  if (
    keys.length === 4
    && FOUR_ZONE_KEYS.every((k) => Object.hasOwn(report, k))
    && isPlainObj(report.wake)
    && Array.isArray(report.timeline)
    && isPlainObj(report.state)
    && isPlainObj(report.recent)
  ) {
    return 'four_zone';
  }
  return 'flat';
}

export function hasMixedFourZoneKeys(report) {
  if (!isPlainObj(report)) return false;
  if (detectShape(report) === 'four_zone') return false;
  return FOUR_ZONE_KEYS.some((k) => Object.hasOwn(report, k));
}

function joinText(prev, next, sep = ' / ') {
  const a = typeof prev === 'string' ? prev.trim() : '';
  const b = typeof next === 'string' ? next.trim() : '';
  if (!a) return b;
  if (!b) return a;
  return `${a}${sep}${b}`;
}

function formatStepEndWhy(item) {
  const rawOut = String(item.outcome || '').trim();
  const koOut = OUTCOME_KO[rawOut] || rawOut || '완료';
  const donePart = item.done && typeof item.done.n === 'number' && typeof item.done.m === 'number'
    ? `(된 칸 ${item.done.n}/${item.done.m})`
    : '';
  const handlingPart = typeof item.handling === 'string' && item.handling.trim() ? ` · ${item.handling.trim()}` : '';
  const acceptedPart = Number.isInteger(item.accepted_by) && item.accepted_by > 0
    ? ` · 받아들임(보고 #${item.accepted_by})`
    : '';
  const agoWord = typeof item.ago_s === 'number'
    ? (item.ago_s < 90 ? '방금' : `${Math.round(item.ago_s / 60)}분 전`)
    : '방금';
  const parts = [];
  if (typeof item.what === 'string' && item.what.trim()) parts.push(item.what.trim());
  if (typeof item.again === 'string' && item.again.trim()) parts.push(item.again.trim());
  if (typeof item.where === 'string' && item.where.trim()) parts.push(item.where.trim());
  if (typeof item.change === 'string' && item.change.trim()) parts.push(item.change.trim());
  if (typeof item.basis === 'string' && item.basis.trim()) {
    const b = item.basis.trim();
    parts.push(b.startsWith('근거:') ? b : `근거: ${b}`);
  }
  const head = `${koOut}${donePart}${handlingPart}${acceptedPart} · ${agoWord}`;
  return parts.length ? `${head} — ${parts.join(' · ')}` : head;
}

function formatStepEndLine(item) {
  const rawOut = String(item.outcome || '').trim();
  const koOut = OUTCOME_KO[rawOut] || rawOut || '완료';
  const handlingPart = typeof item.handling === 'string' && item.handling.trim() ? ` · ${item.handling.trim()}` : '';
  const step = String(item.step || item.goal || '').trim();
  const donePart = item.done && typeof item.done.n === 'number' && typeof item.done.m === 'number'
    ? ` (된 칸 ${item.done.n}/${item.done.m})`
    : '';
  const head = `목표 ${koOut}${handlingPart}${step ? `: ${step}` : ''}${donePart}`;
  const detail = [item.what, item.where, item.basis]
    .filter((s) => typeof s === 'string' && s.trim())
    .map((s) => s.trim())
    .join(' · ');
  return detail ? `${head} — ${detail}` : head;
}

function mergeObs(existing, text) {
  const t = typeof text === 'string' ? text.trim() : '';
  if (!t) return existing;
  if (existing == null || typeof existing === 'string') return joinText(existing, t, '\n');
  if (isPlainObj(existing)) return { ...existing, result: joinText(existing.result, t, '\n') };
  return { state: existing, result: t };
}

function formatEffectLine(eff) {
  if (typeof eff === 'string') return eff.trim();
  if (!isPlainObj(eff)) return '';
  return [eff.kind, eff.target, eff.state, eff.detail]
    .filter((s) => typeof s === 'string' && s.trim())
    .map((s) => s.trim())
    .join(': ');
}

function chatRowToFlat(c) {
  if (!isPlainObj(c)) return c;
  const out = {
    ...(c.id != null ? { id: c.id } : {}),
    ...(c.ago_s != null ? { ago_s: c.ago_s } : {}),
    from: c.from ?? c.who ?? '',
    who: c.who ?? c.from ?? '',
    text: c.text ?? '',
  };
  if (c.to != null) out.to = c.to;
  if (c.host != null) out.host = c.host;
  if (c.to_me != null) out.to_me = c.to_me;
  if (c.is_me != null) out.is_me = c.is_me;
  return out;
}

function lineTextOf(entry) {
  if (typeof entry === 'string') return entry;
  if (isPlainObj(entry) && typeof entry.text === 'string') return entry.text;
  return '';
}

// Project a flat or four-zone report onto the canonical flat key space while preserving four-zone display paths in `at`.
export function toCanonicalFlat(report) {
  const shape = detectShape(report);
  if (shape === 'flat') {
    return { flat: isPlainObj(report) ? report : {}, shape: 'flat', at: {} };
  }
  const flat = {};
  const at = {};
  const wake = isPlainObj(report.wake) ? report.wake : {};
  const timeline = Array.isArray(report.timeline) ? report.timeline : [];
  const state = isPlainObj(report.state) ? report.state : {};
  const work = isPlainObj(state.work) ? state.work : {};
  const body = isPlainObj(state.body) ? state.body : {};
  const world = isPlainObj(state.world) ? state.world : {};
  const recent = isPlainObj(report.recent) ? report.recent : {};

  if (wake.trigger !== undefined) {
    flat.trigger = wake.trigger;
    at.trigger = 'wake.trigger';
  }
  if (wake.slim !== undefined) {
    flat.report_slim = wake.slim;
    at.report_slim = 'wake.slim';
  }

  // state.work
  if (work.goal_now !== undefined) {
    flat.goal_now = work.goal_now;
    at.goal_now = 'state.work.goal_now';
    at['goal_now.text'] = 'state.work.goal_now.text';
    at['goal_now.for_s'] = 'state.work.goal_now.for_s';
  }
  for (const k of WORK_DIRECT_KEYS) {
    if (work[k] !== undefined) {
      flat[k] = work[k];
      at[k] = `state.work.${k}`;
    }
  }
  if (work.plan !== undefined) {
    const plan = isPlainObj(work.plan) ? { ...work.plan } : work.plan;
    if (isPlainObj(plan)) {
      if (plan.held_why && !plan.stopped) {
        plan.stopped = {
          at: plan.now || '',
          why: plan.held_why,
          left: Array.isArray(plan.next) ? plan.next : (Array.isArray(plan.rest) ? plan.rest : []),
        };
        at['plan.stopped'] = 'state.work.plan.held_why';
      } else if (plan.stopped) {
        at['plan.stopped'] = 'state.work.plan.stopped';
      }
      if (plan.dropped !== undefined) {
        flat.plan_dropped = plan.dropped;
        at.plan_dropped = 'state.work.plan.dropped';
      }
      at.plan = 'state.work.plan';
      at['plan.now'] = 'state.work.plan.now';
      at['plan.short'] = 'state.work.plan.short';
    }
    flat.plan = plan;
  }
  if (Array.isArray(work.host_orders) && work.host_orders.length > 0) {
    const activeIdx = work.host_orders.findIndex((o) => isPlainObj(o) && o.active === true);
    if (activeIdx >= 0) {
      flat.host_order = work.host_orders[activeIdx];
      at.host_order = 'state.work.host_orders[]';
      at['host_order.state'] = 'state.work.host_orders[].state';
      const rest = work.host_orders.filter((_, idx) => idx !== activeIdx);
      if (rest.length > 0) {
        flat.host_orders_open = rest;
        at.host_orders_open = 'state.work.host_orders[]';
        at['host_orders_open[].state'] = 'state.work.host_orders[].state';
      }
    } else {
      flat.host_orders_open = work.host_orders;
      at.host_orders_open = 'state.work.host_orders[]';
      at['host_orders_open[].state'] = 'state.work.host_orders[].state';
    }
  }
  if (work.goal_status !== undefined) {
    flat.goal_observation = joinText(flat.goal_observation, String(work.goal_status), '\n');
    at.goal_observation = 'state.work.goal_status';
  }
  if (work.expedition !== undefined) {
    flat.expedition_observation = work.expedition;
    at.expedition_observation = 'state.work.expedition';
  }
  if (work.maintenance !== undefined) {
    flat.maintenance_observation = work.maintenance;
    at.maintenance_observation = 'state.work.maintenance';
  }
  if (work.execution !== undefined) {
    flat.execution_observation = work.execution;
    at.execution_observation = 'state.work.execution';
  }

  // state.body
  for (const k of BODY_DIRECT_KEYS) {
    if (body[k] !== undefined) {
      flat[k] = body[k];
      at[k] = `state.body.${k}`;
    }
  }
  if (body.me !== undefined) {
    at['me.hp'] = 'state.body.me.hp';
    at['me.hunger'] = 'state.body.me.hunger';
    at['me.bag'] = 'state.body.me.bag';
    at['me.hand'] = 'state.body.me.hand';
    at['me.gear'] = 'state.body.me.gear';
  }
  if (body.inventory_actions !== undefined) {
    at['inventory_actions.chest_ids'] = 'state.body.inventory_actions.chest_ids';
    at['inventory_actions.bag_slots[].state'] = 'state.body.inventory_actions.bag_slots[].state';
  }
  if (body.lost_on_down !== undefined) {
    at['lost_on_down.fell_at'] = 'state.body.lost_on_down[].fell_at';
  }

  // state.world
  for (const k of WORLD_DIRECT_KEYS) {
    if (world[k] !== undefined) {
      flat[k] = world[k];
      at[k] = `state.world.${k}`;
    }
  }
  if (world.cook !== undefined) {
    at['cook.pots'] = 'state.world.cook.pots';
    at['cook.ingredients'] = 'state.world.cook.ingredients';
  }
  if (world.farm !== undefined) {
    at['farm.seeds'] = 'state.world.farm.seeds';
    at['farm.water_known'] = 'state.world.farm.water_known';
    at['farm.counts'] = 'state.world.farm';
  }
  if (world.host !== undefined && world.host.distance !== undefined) {
    at['host.distance'] = 'state.world.host.distance';
  }
  if (world.team !== undefined) {
    at['team.base'] = 'state.world.team.base';
    at['team.base[]'] = 'state.world.team.base[]';
  }
  if (world.can_do !== undefined) {
    at['can_do.stations_in_view'] = 'state.world.can_do.stations_in_view';
  }

  // recent
  const recentChats = Array.isArray(recent.chat) ? recent.chat.map(chatRowToFlat) : [];
  if (recent.chat_more !== undefined) {
    flat.chat_more = recent.chat_more;
    at.chat_more = 'recent.chat_more';
  }
  if (recent.ended !== undefined) {
    flat.recent_ended = recent.ended;
    at.recent_ended = 'recent.ended';
  }
  const exp = isPlainObj(recent.experience) ? { ...recent.experience } : {};
  if (isPlainObj(work.goal_now) && typeof work.goal_now.running === 'string' && work.goal_now.running) {
    exp.running = work.goal_now.running;
    at['experience.running'] = 'state.work.goal_now.running';
  }
  if (Object.keys(exp).length > 0) {
    flat.experience = exp;
    at.experience = 'recent.experience';
    if (exp.recent !== undefined) {
      at['experience.recent'] = 'recent.experience.recent';
      at['experience.recent[0]'] = 'recent.experience.recent[0]';
      at['experience.recent[k]'] = 'recent.experience.recent[k]';
      at['experience.recent[]'] = 'recent.experience.recent[]';
    }
    if (exp.now !== undefined) at['experience.now'] = 'recent.experience.now';
  }
  const recentFights = Array.isArray(recent.fights) ? recent.fights.map(lineTextOf).filter(Boolean) : [];
  if (recent.fights_more !== undefined) {
    flat.recent_fights_more = recent.fights_more;
    at.recent_fights_more = 'recent.fights_more';
  }
  const recentDowns = Array.isArray(recent.downs) ? recent.downs.map(lineTextOf).filter(Boolean) : [];
  if (recent.downs_more !== undefined) {
    flat.recent_downs_more = recent.downs_more;
    at.recent_downs_more = 'recent.downs_more';
  }

  // timeline[]
  const tlChats = [];
  const tlFights = [];
  const tlDowns = [];
  const tlEvents = [];
  const tlFailures = [];
  const stepEnds = [];
  let hasFullRejected = false;
  let hasPartialRejected = false;
  for (const item of timeline) {
    if (!isPlainObj(item)) continue;
    const kind = item.kind;
    if (kind === 'my_decision') {
      flat.last_decision = item;
      at.last_decision = 'timeline[kind=my_decision]';
      if (Array.isArray(item.effects)) {
        for (const eff of item.effects) {
          if (isPlainObj(eff) && eff.kind === 'answer_partial_rejected' && typeof eff.detail === 'string' && eff.detail.trim()) {
            flat.last_answer_rejected = joinText(flat.last_answer_rejected, eff.detail);
            hasPartialRejected = true;
          }
        }
      }
    } else if (kind === 'answer_rejected') {
      const reason = typeof item.reason === 'string' && item.reason ? item.reason : JSON.stringify(item);
      flat.last_answer_rejected = joinText(flat.last_answer_rejected, reason);
      hasFullRejected = true;
    } else if (kind === 'step_end') {
      stepEnds.push(item);
    } else if (kind === 'host_stop') {
      const txt = typeof item.text === 'string' && item.text.trim() ? item.text.trim() : '호스트가 멈춤';
      tlEvents.push(txt);
      if (Array.isArray(item.effects)) {
        for (const eff of item.effects) {
          const line = formatEffectLine(eff);
          if (line) tlEvents.push(line);
        }
      }
    } else if (kind === 'chat') {
      tlChats.push(chatRowToFlat(item));
    } else if (kind === 'gear_alert' || kind === 'smelt_alert' || kind === 'find_alert' || kind === 'smelt_overlap' || kind === 'coop_event') {
      flat[kind] = joinText(flat[kind], item.text);
      at[kind] = `timeline[kind=${kind}]`;
    } else if (kind === 'fight') {
      const txt = lineTextOf(item);
      if (txt) tlFights.push(txt);
    } else if (kind === 'down') {
      const txt = lineTextOf(item);
      if (txt) tlDowns.push(txt);
    } else if (kind === 'failure_group') {
      tlFailures.push(item);
    } else if (kind === 'goal_observation') {
      flat.goal_observation = joinText(flat.goal_observation, item.text, '\n');
      at.goal_observation = work.goal_status !== undefined
        ? 'state.work.goal_status+timeline[kind=goal_observation]'
        : 'timeline[kind=goal_observation]';
    } else if (kind === 'life_observation') {
      flat.life_observation = joinText(flat.life_observation, item.text, '\n');
      at.life_observation = 'timeline[kind=life_observation]';
    } else if (kind === 'maintenance_result') {
      flat.maintenance_observation = mergeObs(flat.maintenance_observation, item.text);
      at.maintenance_observation = work.maintenance !== undefined
        ? 'state.work.maintenance+timeline[kind=maintenance_result]'
        : 'timeline[kind=maintenance_result]';
    } else if (kind === 'execution_observation') {
      flat.execution_observation = mergeObs(flat.execution_observation, item.text);
      at.execution_observation = work.execution !== undefined
        ? 'state.work.execution+timeline[kind=execution_observation]'
        : 'timeline[kind=execution_observation]';
    } else if (kind === 'event') {
      if (typeof item.text === 'string' && item.text.length > 0) tlEvents.push(item.text);
    }
  }

  if (hasFullRejected || hasPartialRejected) {
    at.last_answer_rejected = hasFullRejected && hasPartialRejected
      ? 'timeline[kind=answer_rejected]+timeline[kind=my_decision].effects'
      : (hasFullRejected ? 'timeline[kind=answer_rejected]' : 'timeline[kind=my_decision].effects');
  }
  if (stepEnds.length > 0) {
    if (stepEnds.length > 1) {
      flat.step_ends = stepEnds.map((se) => ({
        step: se.step || se.goal || '',
        outcome: se.outcome || '',
        why: formatStepEndWhy(se),
        ...(typeof se.ago_s === 'number' ? { ago_s: se.ago_s } : {}),
        ...(se.source ? { source: se.source } : {}),
        ...(se.done ? { done: se.done } : {}),
      }));
      at.step_ends = 'timeline[kind=step_end]';
      for (const prevEnd of stepEnds.slice(0, -1)) {
        tlEvents.push(formatStepEndLine(prevEnd));
      }
    }
    const lastStepEnd = stepEnds[stepEnds.length - 1];
    flat.last_ended = {
      text: lastStepEnd.step || lastStepEnd.goal || '',
      ...(typeof lastStepEnd.ago_s === 'number' ? { ago_s: lastStepEnd.ago_s } : {}),
      ...(lastStepEnd.source ? { source: lastStepEnd.source } : {}),
      ...(lastStepEnd.done ? { done: lastStepEnd.done } : {}),
    };
    flat.why_ended = formatStepEndWhy(lastStepEnd);
    at.last_ended = 'timeline[kind=step_end]';
    at.why_ended = 'timeline[kind=step_end]';
  }
  if (recentChats.length || tlChats.length) {
    flat.chat = [...recentChats, ...tlChats];
    at.chat = tlChats.length && recentChats.length
      ? 'timeline[kind=chat]+recent.chat'
      : (tlChats.length ? 'timeline[kind=chat]' : 'recent.chat');
  }
  if (recentFights.length || tlFights.length) {
    flat.recent_fights = [...recentFights, ...tlFights];
    at.recent_fights = tlFights.length && recentFights.length
      ? 'timeline[kind=fight]+recent.fights'
      : (tlFights.length ? 'timeline[kind=fight]' : 'recent.fights');
  }
  if (recentDowns.length || tlDowns.length) {
    flat.recent_downs = [...recentDowns, ...tlDowns];
    at.recent_downs = tlDowns.length && recentDowns.length
      ? 'timeline[kind=down]+recent.downs'
      : (tlDowns.length ? 'timeline[kind=down]' : 'recent.downs');
  }
  if (tlEvents.length) {
    flat.events = tlEvents;
    at.events = 'timeline[kind=event]';
  }
  if (tlFailures.length) {
    flat.recent_failures = tlFailures;
    at.recent_failures = 'timeline[kind=failure_group]';
  }

  return { flat, shape: 'four_zone', at };
}

export function displayPlace(place, at) {
  if (!at || !place) return place;
  if (Object.hasOwn(at, place)) return at[place];
  // Match longest prefix before '.' or '['
  const m = String(place).match(/^([^.[\]]+)(.*)$/);
  if (m && Object.hasOwn(at, m[1])) return `${at[m[1]]}${m[2]}`;
  return place;
}

function normLabel(s) {
  return String(s ?? '').replace(/\s+/g, ' ').trim();
}

function stripEventStepTail(raw) {
  let s = normLabel(raw);
  const dash = s.indexOf(' — ');
  if (dash >= 0) s = s.slice(0, dash).trim();
  s = s.replace(/\s*\(된 칸 \d+\/\d+\)\s*$/, '').trim();
  return s;
}

const STEP_EVENT_RE = /^(?:계획 \d+\/\d+단계|목표)\s+(완료(?:\(위쪽이 끝냄\))?|막힘|결과 모름|모름|실행 장애|시스템|호스트가 취소|내려놓음\(hold\)|코드가 바꿈|취소|빈손 꺼내기(?:\(완료 아님\))?|다른 목표로 바뀜|탐험할 곳 없음)(?:\s*·\s*[^:]+?)?(?::\s*(.+))?$/;

// Check whether a flat events[] line corresponds to a derived event that the four-zone report absorbed into
// structured timeline entries or timeline[].effects[] (order_changed, plan_held, plan_dropped, plan_done,
// partial rejection, step_end, host_stop, down, execution_observation). Returns false for unrelated events
// or when the expected effect/item/step is absent.
export function isAbsorbedInFourZone(rawLine, fourZoneReport) {
  if (detectShape(fourZoneReport) !== 'four_zone') return false;
  const line = String(rawLine ?? '').trim();
  if (!line) return false;
  const timeline = Array.isArray(fourZoneReport.timeline) ? fourZoneReport.timeline : [];
  const effects = [];
  const stepEnds = [];
  const hostStops = [];
  const downs = [];
  const goalObs = [];
  const execObs = [];
  for (const it of timeline) {
    if (!isPlainObj(it)) continue;
    if (it.kind === 'step_end') stepEnds.push(it);
    else if (it.kind === 'host_stop') hostStops.push(it);
    else if (it.kind === 'down') downs.push(it);
    else if (it.kind === 'goal_observation') goalObs.push(it);
    else if (it.kind === 'execution_observation') execObs.push(it);
    if (Array.isArray(it.effects)) {
      for (const eff of it.effects) if (isPlainObj(eff)) effects.push(eff);
    }
  }

  // OrderState: "호스트 지시 #3을 따름(...)" | "호스트 부탁 #3을(를) 지금 하지 않음(미룸, hold...)"
  const om = line.match(/^호스트 (?:지시|부탁) #(\d+)(?:을\(를\)|을)\s*(?:지금 하지 않음\(([^,)]+)|([^\s(]+))/);
  if (om) {
    const orderId = om[1];
    const state = (om[2] || om[3] || '').trim();
    const idRe = new RegExp(`(?:^|#|order#)${orderId}$`);
    return effects.some((e) => (
      e.kind === 'order_changed'
      && idRe.test(String(e.target || '').trim())
      && (!state || !e.state || String(e.state).trim() === state)
    ));
  }

  // PlanState: plan_held (match step index k/n and repeat count Nth when present)
  const hm = line.match(/^계획\s+(\d+\/\d+)단계\s+붙잡힘(?:\((.+)\))?$/);
  if (hm) {
    const wantStep = hm[1];
    const nthM = (hm[2] || '').match(/(\d+)번째/);
    const wantNth = nthM ? nthM[1] : '';
    const stepRe = new RegExp(`(?:^|\\s|step\\s*)${wantStep.replace('/', '\\/')}(?:$|\\s|단계)`);
    const nthRe = wantNth ? new RegExp(`(?<!\\d)${wantNth}번째`) : null;
    return effects.some((e) => (
      e.kind === 'plan_held'
      && stepRe.test(String(e.target || ''))
      && (!nthRe || !e.detail || nthRe.test(String(e.detail)))
    )) || timeline.some((it) => (
      it?.kind === 'event'
      && String(it.text || '').includes(`계획 ${wantStep}단계 붙잡힘`)
      && (!nthRe || nthRe.test(String(it.text || '')))
    ));
  }
  if (/계획.*붙잡/.test(line)) {
    return effects.some((e) => e.kind === 'plan_held');
  }

  // PlanState: plan_dropped (match dropped step names or host goal text)
  const pdSteps = line.match(/^이 답으로 원래 계획에서 빠진 단계 (\d+)개:\s*(.+)$/);
  if (pdSteps) {
    const wantSteps = pdSteps[2].split(/\s*(?:→|,)\s*/).map(normLabel).filter(Boolean);
    const stateDropped = Array.isArray(fourZoneReport.state?.work?.plan?.dropped?.steps)
      ? fourZoneReport.state.work.plan.dropped.steps.map(normLabel)
      : [];
    return effects.some((e) => {
      if (e.kind !== 'plan_dropped') return false;
      const tgt = normLabel(e.target);
      return wantSteps.length > 0 && wantSteps.every((ws) => tgt.includes(ws) || stateDropped.some((sd) => sd.includes(ws)));
    });
  }
  const pdHost = line.match(/^호스트가 건 목표 '(.+)'가 이 답에 없음$/);
  if (pdHost) {
    const wantGoal = normLabel(pdHost[1]);
    return effects.some((e) => (
      e.kind === 'plan_dropped'
      && (normLabel(e.target).includes(wantGoal) || normLabel(e.detail).includes(wantGoal))
    ));
  }
  if (/계획.*버림/.test(line)) {
    return effects.some((e) => e.kind === 'plan_dropped');
  }

  // PlanState: plan_done (match exact step count)
  const doneM = line.match(/^계획 (\d+)단계를 모두 끝냄$/);
  if (doneM) {
    const nRe = new RegExp(`(?<!\\d)${doneM[1]}단계`);
    return effects.some((e) => (
      e.kind === 'plan_done'
      && (nRe.test(String(e.target || '')) || nRe.test(String(e.detail || '')))
    ));
  }

  // Partial rejections: match each rejection kind, target, and detail separately so one cannot mask another
  const partialDetails = effects
    .filter((e) => e.kind === 'answer_partial_rejected')
    .map((e) => normLabel([e.target, e.detail].filter((s) => typeof s === 'string' && s.trim()).join(' ')))
    .filter(Boolean);

  // PlanCut: "계획을 N단계까지만 받음(...)"
  const cutM = line.match(/^계획을 (\d+)단계까지만 받음/);
  if (cutM) {
    const cnt = cutM[1];
    const cutToRe = new RegExp(`(?<!\\d)${cnt}단계(?:까지만|까지)`);
    const frontRe = new RegExp(`앞의\\s*${cnt}단계`);
    const nextStepRe = new RegExp(`(?<!\\d)${Number(cnt) + 1}단계\\s*(?:이후|부터)?\\s*(?:제외|잘림|받지|거절)`);
    const stepNextRe = new RegExp(`단계\\s*${Number(cnt) + 1}(?!\\d)`);
    return partialDetails.some((d) => (
      !/명시\s*상한|max_count|원부탁|extra|보조 목표|avoid|피할 곳/.test(d)
      && (cutToRe.test(d) || frontRe.test(d) || nextStepRe.test(d) || stepNextRe.test(d))
      && (/계획|단계/.test(d))
    ));
  }

  // PlanLimitRejected: "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: <reason>"
  const limM = line.match(/^명시 상한의 원래 부탁을(?:[^:]*:\s*(.+))?$/);
  if (limM) {
    const reason = normLabel(limM[1] || '');
    return partialDetails.some((d) => (
      /명시|상한|max_count|원부탁|원래 부탁/.test(d)
      && (!reason || d.includes(reason) || (d.length >= 8 && reason.includes(d)))
    ));
  }

  // PolicyExtra: "보조 목표에서 뺀 항목: <items>" | "보조 목표 변경 안 함(모든 항목 잘못됨): <items>"
  const extraM = line.match(/^보조 목표( 변경 안 함\(모든 항목 잘못됨\)|에서 뺀 항목):\s*(.+)$/);
  if (extraM) {
    const body = normLabel(extraM[2]);
    return partialDetails.some((d) => /(?:^|\s)extra\b|보조 목표/.test(d) && d.includes(body));
  }

  // PolicyAvoid: "피할 곳에서 뺀 항목: <items>" | "피할 곳 변경 안 함(모든 항목 잘못됨): <items>"
  const avoidM = line.match(/^피할 곳( 변경 안 함\(모든 항목 잘못됨\)|에서 뺀 항목):\s*(.+)$/);
  if (avoidM) {
    const body = normLabel(avoidM[2]);
    return partialDetails.some((d) => /(?:^|\s)avoid\b|피할 곳/.test(d) && d.includes(body));
  }

  // PolicyBaseGateRefused: "기지 안 바꿈: <gateText>"
  const baseGateM = line.match(/^기지 안 바꿈:\s*(.+)$/);
  if (baseGateM) {
    const gateText = normLabel(baseGateM[1]);
    return partialDetails.some((d) => d.includes(gateText));
  }

  // CraftStationIntentTaken: "시설 단계 뺌: <step1(why)> / <step2(why)>"
  const siM = line.match(/^시설 단계 뺌:\s*(.+)$/);
  if (siM) {
    const rawBody = siM[1].replace(/\s*—\s*계획 받지 않음$/, '').trim();
    const parts = rawBody.split(/\s*\/\s*/).map((seg) => normLabel(seg.replace(/\([^)]*\)\s*$/, ''))).filter(Boolean);
    const tokens = parts.flatMap((p) => p.split('·').map(normLabel).filter(Boolean));
    return partialDetails.some((d) => (
      d.includes(normLabel(rawBody))
      || (tokens.length > 0 && tokens.every((tok) => d.includes(tok)))
    ));
  }

  // CombatPlayerDown: "쓰러짐(...)" merged into timeline[kind=down]
  const dm = line.match(/^쓰러짐\((.*)\)$/);
  if (dm) {
    const cause = normLabel(dm[1]);
    return downs.some((d) => !cause || String(d.text || '').includes(cause));
  }

  // ExecutionObserved: "실행 관측(목표 조건 관측: ...)" or "실행 관측(...)"
  const gcm = line.match(/^실행 관측\(목표 조건 관측:\s*(.+)\)$/);
  if (gcm) {
    const body = normLabel(gcm[1]);
    return stepEnds.some((se) => String(se.what || '').includes(body) || String(se.basis || '').includes(body))
      || goalObs.some((go) => String(go.text || '').includes(body))
      || execObs.some((eo) => String(eo.text || '').includes(body));
  }
  const exm = line.match(/^실행 관측\((.+)\)$/);
  if (exm) {
    const body = normLabel(exm[1]);
    const activeExec = fourZoneReport.state?.work?.execution;
    return execObs.some((eo) => String(eo.text || '').includes(body))
      || (typeof activeExec === 'string' && activeExec.includes(body));
  }

  // StepResult event line: "계획 1/2단계 막힘: ..." | "목표 완료: ..." | "목표 호스트가 취소: ..."
  const sm = line.match(STEP_EVENT_RE);
  if (sm) {
    const wantOutcome = EVENT_WORD_TO_OUTCOME[sm[1]] || sm[1];
    const shown = sm[2] ? stripEventStepTail(sm[2]) : '';
    const matchesStep = (se) => {
      const seOut = String(se.outcome || '').trim();
      if (seOut !== wantOutcome) return false;
      if (!shown) return true;
      const stepLbl = normLabel(se.step);
      const goalLbl = normLabel(se.goal);
      return stepLbl === shown || goalLbl === shown;
    };
    if (stepEnds.some(matchesStep)) return true;
    if (wantOutcome === 'cancelled') {
      return effects.some((e) => e.kind === 'goal_cancelled' && (!shown || normLabel(e.target) === shown));
    }
    return false;
  }

  // SessionHostStopped: "호스트가 멈춤(...)"
  if (/^호스트가.*멈춤/.test(line)) {
    return hostStops.length > 0;
  }

  return false;
}

function extractIds(list, key, source, where, violations) {
  const out = [];
  const arr = Array.isArray(list) ? list : [];
  for (let idx = 0; idx < arr.length; idx++) {
    const it = arr[idx];
    if (isPlainObj(it) && typeof it[key] === 'number' && Number.isSafeInteger(it[key])) {
      out.push(it[key]);
    } else {
      violations.push({
        source,
        kind: 'invalid_id',
        id: isPlainObj(it) ? (it[key] ?? null) : null,
        detail: `invalid or missing ${source} ${key} in ${where}[${idx}]`,
      });
    }
  }
  return out;
}

// Verify interval boundary invariants across two consecutive four-zone reports:
// event seq, fight id, down id, and chat id must have valid numeric ids, strictly increasing order
// within each section, zero intra-report overlap, zero duplication across consecutive timelines,
// monotonic forward progression, and proper rollover from prev.timeline to next.recent without silent drops.
export function checkTimelineBoundary(prevReport, nextReport, { refusedAll = false } = {}) {
  const violations = [];
  const checked = { event: 0, coop_event: 0, fight: 0, down: 0, chat: 0 };
  if (detectShape(prevReport) !== 'four_zone') {
    violations.push({ source: 'report', kind: 'invalid_shape', id: null, detail: 'prevReport is not four_zone' });
  }
  if (detectShape(nextReport) !== 'four_zone') {
    violations.push({ source: 'report', kind: 'invalid_shape', id: null, detail: 'nextReport is not four_zone' });
  }
  if (violations.length) return { ok: false, violations, checked };

  const checkDupAndOrder = (ids, source, where) => {
    const seen = new Set();
    let prevVal = -Infinity;
    for (const id of ids) {
      if (seen.has(id)) {
        violations.push({ source, kind: 'duplicate_in_section', id, detail: `duplicate ${source} id ${id} in ${where}` });
      } else if (id < prevVal) {
        violations.push({ source, kind: 'non_monotonic_in_section', id, detail: `${source} id ${id} < previous ${prevVal} in ${where}` });
      }
      seen.add(id);
      if (id > prevVal) prevVal = id;
    }
    return seen;
  };

  // 1) Events & coop_events (timeline-only, identified by seq)
  for (const evKind of ['event', 'coop_event']) {
    const prevEvItems = prevReport.timeline.filter((x) => x?.kind === evKind);
    const nextEvItems = nextReport.timeline.filter((x) => x?.kind === evKind);
    const prevEvents = extractIds(prevEvItems, 'seq', evKind, 'prev.timeline', violations);
    const nextEvents = extractIds(nextEvItems, 'seq', evKind, 'next.timeline', violations);
    checked[evKind] = prevEvItems.length + nextEvItems.length;
    const prevEvSet = checkDupAndOrder(prevEvents, evKind, 'prev.timeline');
    checkDupAndOrder(nextEvents, evKind, 'next.timeline');
    const prevEvMax = prevEvents.length ? Math.max(...prevEvents) : -Infinity;
    for (const seq of nextEvents) {
      if (prevEvSet.has(seq)) {
        violations.push({ source: evKind, kind: 'reappeared_in_next_timeline', id: seq, detail: `${evKind} seq ${seq} appeared in both prev and next timeline` });
      } else if (seq <= prevEvMax) {
        violations.push({ source: evKind, kind: 'non_monotonic_next_timeline', id: seq, detail: `${evKind} seq ${seq} <= prev max ${prevEvMax}` });
      }
    }
  }

  // 2) Dual-bucket sources: fight, down, chat
  const sources = [
    { name: 'fight', tlKind: 'fight', recKey: 'fights', moreKey: 'fights_more', allowRewind: false },
    { name: 'down', tlKind: 'down', recKey: 'downs', moreKey: 'downs_more', allowRewind: false },
    { name: 'chat', tlKind: 'chat', recKey: 'chat', moreKey: 'chat_more', allowRewind: refusedAll },
  ];

  for (const s of sources) {
    const prevTlItems = prevReport.timeline.filter((x) => x?.kind === s.tlKind);
    const prevRecItems = Array.isArray(prevReport.recent?.[s.recKey]) ? prevReport.recent[s.recKey] : [];
    const nextTlItems = nextReport.timeline.filter((x) => x?.kind === s.tlKind);
    const nextRecItems = Array.isArray(nextReport.recent?.[s.recKey]) ? nextReport.recent[s.recKey] : [];
    const prevTl = extractIds(prevTlItems, 'id', s.name, 'prev.timeline', violations);
    const prevRec = extractIds(prevRecItems, 'id', s.name, 'prev.recent', violations);
    const nextTl = extractIds(nextTlItems, 'id', s.name, 'next.timeline', violations);
    const nextRec = extractIds(nextRecItems, 'id', s.name, 'next.recent', violations);
    checked[s.name] = prevTlItems.length + prevRecItems.length + nextTlItems.length + nextRecItems.length;

    const prevTlSet = checkDupAndOrder(prevTl, s.name, 'prev.timeline');
    const prevRecSet = checkDupAndOrder(prevRec, s.name, 'prev.recent');
    const nextTlSet = checkDupAndOrder(nextTl, s.name, 'next.timeline');
    const nextRecSet = checkDupAndOrder(nextRec, s.name, 'next.recent');

    // Intra-report disjointness and ordering (recent < timeline)
    for (const [label, tlArr, recArr, recSet] of [
      ['prev', prevTl, prevRec, prevRecSet],
      ['next', nextTl, nextRec, nextRecSet],
    ]) {
      const minTl = tlArr.length ? Math.min(...tlArr) : Infinity;
      for (const id of tlArr) {
        if (recSet.has(id)) {
          violations.push({ source: s.name, kind: 'overlap_timeline_recent', id, detail: `${s.name} id ${id} in both ${label}.timeline and ${label}.recent` });
        }
      }
      for (const id of recArr) {
        if (id >= minTl) {
          violations.push({ source: s.name, kind: 'boundary_order', id, detail: `${s.name} ${label}.recent id ${id} >= min(${label}.timeline) ${minTl}` });
        }
      }
    }

    // Inter-report progression (skipped for chat when refusedAll rewinds chat into next.timeline)
    if (!s.allowRewind) {
      const prevAll = [...prevRec, ...prevTl];
      const prevMax = prevAll.length ? Math.max(...prevAll) : -Infinity;
      for (const id of nextTl) {
        if (prevTlSet.has(id) || prevRecSet.has(id)) {
          violations.push({ source: s.name, kind: 'reappeared_in_next_timeline', id, detail: `${s.name} id ${id} reappeared in next.timeline` });
        } else if (id <= prevMax) {
          violations.push({ source: s.name, kind: 'non_monotonic_next_timeline', id, detail: `${s.name} id ${id} <= prev max ${prevMax}` });
        }
      }
    }

    // Rollover / no-loss check: every prev.timeline item must survive into next.recent (or next.timeline when allowRewind),
    // with old-tail capping strictly bounded by recent.<moreKey>. For chat, older pinned rows (open-order pins) may sit
    // before the trimmed window while the newest tail is retained, so missing ids older than max(next.recent) are counted
    // against chat_more rather than failing against min(next.recent).
    const rawMore = Number(nextReport.recent?.[s.moreKey] || 0);
    const nextMore = Number.isFinite(rawMore) && rawMore > 0 ? rawMore : 0;
    const minNextRec = nextRec.length ? Math.min(...nextRec) : Infinity;
    const maxNextRec = nextRec.length ? Math.max(...nextRec) : -Infinity;
    const missingOld = [];
    for (const id of prevTl) {
      if (nextTlSet.has(id)) continue; // kept on rewind, or already reported as reappeared_in_next_timeline
      if (nextRecSet.has(id)) continue;
      const canBeTrimmed = nextMore > 0 && nextRec.length > 0 && (s.name === 'chat' ? id < maxNextRec : id < minNextRec);
      if (canBeTrimmed) {
        missingOld.push(id);
      } else {
        violations.push({
          source: s.name,
          kind: 'missing_from_next_recent',
          id,
          detail: s.allowRewind
            ? `${s.name} id ${id} from prev.timeline missing from both next.timeline and next.recent`
            : `${s.name} id ${id} from prev.timeline missing from next.recent`,
        });
      }
    }
    if (missingOld.length > nextMore) {
      for (const id of missingOld.slice(nextMore)) {
        violations.push({
          source: s.name,
          kind: 'missing_from_next_recent',
          id,
          detail: `${s.name} id ${id} missing from next.recent (${missingOld.length} missing exceeds ${s.moreKey}=${nextMore})`,
        });
      }
    }
  }

  return { ok: violations.length === 0, violations, checked };
}
