// eventsfacts.mjs — reads the mod's body.events_facts v1 side value (Core/AIReportEvents.BridgeJson; never in the prompt):
// event pointer spans aligned 1:1 with report.events[] and structured chat entries aligned 1:1 with report.chat[].
//   {v:1,
//    events:[{answer_report, ptr_pre, ptr_post}],
//    chat:[{from, from_real, host, is_me, to_me, text}]}
// Missing, mismatched version, malformed fields, or pre-cut events length mismatch return known: false with a warning
// and never fall back to report text.

import { readSide, markSide, isSide, sideMeta } from './sidefacts.mjs';

export const EVENTS_FACTS_V = 1;

const isStr = (x) => typeof x === 'string';
const isInt = (x) => Number.isInteger(x);
const isBool = (x) => typeof x === 'boolean';
const isObj = (x) => !!x && typeof x === 'object' && !Array.isArray(x);

export function readEventsFacts(eventsFacts, report = null) {
  const r = readSide({ events_facts: eventsFacts }, 'events_facts', {
    v: EVENTS_FACTS_V,
    unknown: 'event and chat values not known',
    parse: (x) => {
      if (!Array.isArray(x.events)) return { why: 'has no events list' };
      if (!Array.isArray(x.chat)) return { why: 'has no chat list' };
      const events = [];
      for (const e of x.events) {
        if (!isObj(e) || !isInt(e.answer_report) || !isStr(e.ptr_pre) || !isStr(e.ptr_post)) {
          return { why: 'has invalid event entry' };
        }
        events.push({
          answer_report: e.answer_report,
          ptr_pre: e.ptr_pre,
          ptr_post: e.ptr_post,
        });
      }
      const chat = [];
      for (const c of x.chat) {
        if (!isObj(c) || !isStr(c.from) || !isBool(c.from_real) || !isBool(c.host) || !isBool(c.is_me) || !isBool(c.to_me) || !isStr(c.text)) {
          return { why: 'has invalid chat entry' };
        }
        chat.push({
          from: c.from,
          from_real: c.from_real,
          host: c.host,
          is_me: c.is_me,
          to_me: c.to_me,
          text: c.text,
        });
      }
      return { value: { events, chat } };
    },
  });
  const meta = { provided: eventsFacts != null };
  if (!r.known) return markSide('events_facts', { known: false, events: [], chat: [], warning: r.warning }, meta);
  if (report && Array.isArray(report.events) && r.value.events.length !== report.events.length) {
    return markSide('events_facts', {
      known: false,
      events: [],
      chat: [],
      warning: `body.events_facts events length mismatch (${r.value.events.length} != ${report.events.length}): event and chat values not known`,
    }, meta);
  }
  if (report && Array.isArray(report.chat) && r.value.chat.length !== report.chat.length) {
    return markSide('events_facts', {
      known: false,
      events: [],
      chat: [],
      warning: `body.events_facts chat length mismatch (${r.value.chat.length} != ${report.chat.length}): event and chat values not known`,
    }, meta);
  }
  return markSide('events_facts', { known: true, ...r.value, warning: '' }, meta);
}

// Derives a post-cut validated events_facts reading from a pre-cut validated reading using cutReport's kept indices.
export function sliceEventsFacts(ef, cuts) {
  if (!isSide('events_facts', ef)) return markSide('events_facts', { known: false, events: [], chat: [], warning: '' });
  if (!ef.known) return ef;
  const chatCut = Array.isArray(cuts) ? cuts.find((c) => c.id === 'chat') : null;
  const evCut = Array.isArray(cuts) ? cuts.find((c) => c.id === 'events') : null;
  if (!chatCut && !evCut) return ef;
  const chat = chatCut ? chatCut.idx.map((i) => ef.chat[i]).filter((x) => x !== undefined) : ef.chat;
  const events = evCut ? evCut.idx.map((i) => ef.events[i]).filter((x) => x !== undefined) : ef.events;
  return markSide('events_facts', { known: true, events, chat, warning: '' }, sideMeta(ef));
}
