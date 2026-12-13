// events-fixture.mjs — builds a valid body.events_facts v1 side value from a fixture report (for tests only).
import { EVENTS_FACTS_V } from '../eventsfacts.mjs';
import { mentions, DEFAULT_MEMBERS } from '../front.mjs';

const PTR_RE = /까닭은 last_decision\(보고 #(\d+) 답\)/;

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

export function eventsFrom(r = {}, overrides = {}, { member = null, members = DEFAULT_MEMBERS } = {}) {
  const rep = r && typeof r === 'object' ? r : {};
  const events = (Array.isArray(rep.events) ? rep.events : []).map((line) => ptrMeta(line));
  const chat = (Array.isArray(rep.chat) ? rep.chat : [])
    .filter((c) => c && typeof c === 'object')
    .map((c) => {
      const rawFrom = String(c.from || '');
      const isMe = typeof c.is_me === 'boolean' ? c.is_me : rawFrom.endsWith('(나)');
      const from = isMe && rawFrom.endsWith('(나)') ? rawFrom.slice(0, -3) : rawFrom;
      const host = c.host === true;
      const fromReal = typeof c.from_real === 'boolean' ? c.from_real : (!!from && (!host || from !== '호스트'));
      const text = String(c.text || '');
      let toMe;
      if (typeof c.to_me === 'boolean') toMe = c.to_me;
      else if (host && !isMe && member) {
        const m = mentions(text, members);
        toMe = m.all || m.ids.includes(member);
      } else toMe = false;
      return {
        from,
        from_real: fromReal,
        host,
        is_me: isMe,
        to_me: toMe,
        text,
      };
    });
  return {
    v: EVENTS_FACTS_V,
    events,
    chat,
    ...overrides,
  };
}
