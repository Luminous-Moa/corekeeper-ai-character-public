// goal-fixture.mjs — builds a valid body.goal_facts v5 side value from a fixture report (for tests only).
import { GOAL_FACTS_V } from '../goalfacts.mjs';

const PTR_RE = /까닭은 last_decision\(보고 #(\d+) 답\)/;
const WHERE_WORDS = new Set(['base', 'home', 'farm', 'here', 'chest', 'pot']);

function ptrMeta(line) {
  const s = String(line ?? '');
  const m = PTR_RE.exec(s);
  if (!m) return { answer_report: 0, ptr_pre: '', ptr_post: '' };
  return {
    answer_report: +m[1],
    ptr_pre: s.slice(0, m.index),
    ptr_post: s.slice(m.index + m[0].length),
  };
}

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
  return { do: d, item, count: cnt, count_is: ciM ? ciM[1] : '', mode: modeM ? modeM[1] : '', slot: slotM ? +slotM[1] : -1 };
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
  const plan = [];
  let stopped = null;
  let plan_now = null;
  if (rep.plan && typeof rep.plan === 'object') {
    if (rep.plan.now) {
      const pn = parseStepText(rep.plan.now);
      plan_now = { do: pn.do, item: pn.item };
    }
    if (Array.isArray(rep.plan.next)) {
      for (const s of rep.plan.next) plan.push({ ...parseStepText(s), at: 'next' });
    }
    if (rep.plan.stopped) {
      const at = parseStepText(rep.plan.stopped.at);
      const pm = ptrMeta(rep.plan.stopped.why);
      stopped = { at_do: at.do, at_item: at.item, ...pm, move_blocked: false, items: [] };
      if (Array.isArray(rep.plan.stopped.left)) {
        for (const s of rep.plan.stopped.left) plan.push({ ...parseStepText(s), at: 'left' });
      }
    }
  }
  const re0 = Array.isArray(rep.recent_ended) && rep.recent_ended[0] ? rep.recent_ended[0] : null;
  const recent_first = re0?.do ? { do: String(re0.do), item: String(re0.item || '') } : null;

  let last_decision = null;
  if (rep.last_decision && typeof rep.last_decision === 'object') {
    const what = String(rep.last_decision.what || '');
    const sep = what.indexOf(' — ');
    const head = sep < 0 ? what : what.slice(0, sep);
    const why = sep < 0 ? '' : what.slice(sep + 3);
    last_decision = {
      report: Number.isInteger(rep.last_decision.report) ? rep.last_decision.report : 0,
      head,
      why,
    };
  }

  let last = null;
  if (rep.why_ended || rep.last_ended?.text) {
    const pm = ptrMeta(rep.why_ended);
    last = { do: '', item: '', mode: '', slot: -1, ...pm, move_blocked: false, items: [] };
  }

  const orders = [];
  const seen = new Set();
  if (Array.isArray(rep.host_orders_open)) {
    for (const o of [...rep.host_orders_open].reverse()) {
      if (!o || !o.text) continue;
      const po = parseOrder(o);
      if (!seen.has(po.id)) { seen.add(po.id); orders.push(po); }
    }
  }
  let latest_order_id = 0;
  if (rep.host_order && rep.host_order.text) {
    const po = parseOrder(rep.host_order);
    latest_order_id = po.id;
    if (!seen.has(po.id)) { seen.add(po.id); orders.push(po); }
  }

  return {
    v: GOAL_FACTS_V,
    now: null,
    last,
    stopped,
    plan_now,
    recent_first,
    last_decision,
    plan,
    latest_order_id,
    orders,
    ...overrides,
  };
}
