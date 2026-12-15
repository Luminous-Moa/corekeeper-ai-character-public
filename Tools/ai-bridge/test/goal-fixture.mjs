// goal-fixture.mjs — builds a valid body.goal_facts v6 side value from a 4-zone fixture report (for tests only).
import { GOAL_FACTS_V } from '../goalfacts.mjs';

const WHERE_WORDS = new Set(['base', 'home', 'farm', 'here', 'chest', 'pot']);

function parseStepText(st) {
  const w = String(st || '').trim().split(/\s+/);
  const d = /^[a-z_]+$/.test(w[0] || '') ? w[0] : '';
  const w1 = w[1] || '';
  const isItemToken = !!w1 && !/^\d+$/.test(w1) && !w1.includes('=') && !w1.includes(':') && !WHERE_WORDS.has(w1);
  const item = isItemToken ? w1 : '';
  const cntTok = isItemToken ? w[2] : w[1];
  const cnt = /^\d+$/.test(cntTok || '') ? +cntTok : 0;
  const modeM = String(st || '').match(/\bmode=([a-z_]+)/);
  const slotM = String(st || '').match(/\bslot=(-?\d+)/);
  const ciM = String(st || '').match(/\bcount_is=([a-z_]+)/);
  const whereM = String(st || '').match(/\bwhere=([^\s·]+)/);
  let where = whereM ? whereM[1] : '';
  if (!where) {
    const loc = w.slice(1).find((tok) => /^(?:station|pot|chest|tile|rect|region):/.test(tok) || WHERE_WORDS.has(tok));
    if (loc) where = loc;
  }
  return { do: d, item, count: cnt, count_is: ciM ? ciM[1] : '', mode: modeM ? modeM[1] : '', slot: slotM ? +slotM[1] : -1, where };
}

function parseOrder(o, nowUnix = 0) {
  const text = String(o?.text || '');
  const isCmd = typeof o?.is_cmd === 'boolean' ? o.is_cmd : text.startsWith('/ai ');
  let goal = o?.goal ?? null;
  if (!goal && isCmd) {
    const m = text.match(/^\/ai goal .*?\(([A-Za-z0-9]+)\) (\d+)개 (만들기|모으기)/);
    if (m) goal = { do: m[3] === '모으기' ? 'gather' : 'craft', item: m[1], count: +m[2] };
  }
  const ago = Number.isFinite(o?.ago_s) ? o.ago_s : 0;
  const unix = Number.isFinite(o?.unix) && o.unix > 0 ? o.unix : (nowUnix > 0 ? Math.max(0, nowUnix - ago) : 0);
  return {
    id: Number.isInteger(o?.id) ? o.id : 1,
    state: String(o?.state || ''),
    text,
    is_cmd: isCmd,
    ago_s: ago,
    unix,
    goal,
  };
}

export function goalFrom(r = {}, overrides = {}) {
  const rep = r && typeof r === 'object' ? r : {};
  const work = rep.state?.work && typeof rep.state.work === 'object' ? rep.state.work : {};
  const tl = Array.isArray(rep.timeline) ? rep.timeline : [];
  const recent = rep.recent && typeof rep.recent === 'object' ? rep.recent : {};

  const plan = [];
  let stopped = null;
  let plan_now = null;
  if (work.plan && typeof work.plan === 'object') {
    if (work.plan.now) {
      const pn = parseStepText(work.plan.now);
      plan_now = { do: pn.do, item: pn.item };
    }
    if (Array.isArray(work.plan.next)) {
      for (const s of work.plan.next) {
        const p = parseStepText(s);
        plan.push({ do: p.do, item: p.item, count: p.count, count_is: p.count_is, mode: p.mode, slot: p.slot, at: 'next' });
      }
    }
    if (work.plan.stopped) {
      const at = parseStepText(work.plan.stopped.at);
      stopped = { at_do: at.do, at_item: at.item, answer_report: 0, move_blocked: false, items: [] };
      if (Array.isArray(work.plan.stopped.left)) {
        for (const s of work.plan.stopped.left) {
          const p = parseStepText(s);
          plan.push({ do: p.do, item: p.item, count: p.count, count_is: p.count_is, mode: p.mode, slot: p.slot, at: 'left' });
        }
      }
    }
  }

  const re0 = Array.isArray(recent.ended) && recent.ended[0] ? recent.ended[0] : null;
  const recent_first = re0?.do ? { do: String(re0.do), item: String(re0.item || '') } : null;

  let last_decision = null;
  const decisions = tl.filter((ev) => ev && ev.kind === 'my_decision');
  if (decisions.length) {
    const ld = decisions[decisions.length - 1];
    const what = String(ld.what || '');
    const why = typeof ld.why === 'string' ? ld.why : '';
    last_decision = {
      report: Number.isInteger(ld.report) ? ld.report : 0,
      head: what,
      why,
    };
  }

  let last = null;
  const stepEnds = tl.filter((ev) => ev && ev.kind === 'step_end');
  if (stepEnds.length) {
    const se = stepEnds[stepEnds.length - 1];
    const parsed = parseStepText(se.step || '');
    last = {
      do: parsed.do,
      item: parsed.item,
      mode: parsed.mode,
      where: parsed.where || (typeof se.where === 'string' && /^(?:tile|rect|region|station|pot|chest):/.test(se.where) ? se.where : ''),
      slot: parsed.slot,
      outcome: typeof se.outcome === 'string' ? se.outcome : 'blocked',
      in_timeline: true,
      answer_report: 0,
      move_blocked: false,
      items: [],
    };
  }

  const orders = [];
  const seen = new Set();
  let latest_order_id = 0;
  if (Array.isArray(work.host_orders)) {
    for (const o of work.host_orders) {
      if (!o || !o.text) continue;
      const po = parseOrder(o);
      if (o.active === true) latest_order_id = po.id;
      if (!seen.has(po.id)) { seen.add(po.id); orders.push(po); }
    }
    if (!latest_order_id && orders.length) {
      const openOrder = work.host_orders.find((o) => o && o.text && o.closed !== true);
      latest_order_id = openOrder && Number.isInteger(openOrder.id) ? openOrder.id : orders[0].id;
    }
  }

  return {
    v: GOAL_FACTS_V,
    now: null,
    last,
    stopped,
    shown_fail_refs: [],
    plan_now,
    recent_first,
    last_decision,
    plan,
    latest_order_id,
    orders,
    ...overrides,
  };
}
