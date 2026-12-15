// events-fixture.mjs — builds a valid body.events_facts v2 (chat-only) side value from a 4-zone fixture report (for tests only).
import { EVENTS_FACTS_V } from '../eventsfacts.mjs';
import { mentions, DEFAULT_MEMBERS } from '../front.mjs';

export function eventsFrom(r = {}, overrides = {}, { member = null, members = DEFAULT_MEMBERS } = {}) {
  const rep = r && typeof r === 'object' ? r : {};
  const rawChats = [
    ...(Array.isArray(rep.recent?.chat) ? rep.recent.chat : []),
    ...(Array.isArray(rep.timeline) ? rep.timeline.filter((x) => x && typeof x === 'object' && x.kind === 'chat') : []),
  ].filter((c) => c && typeof c === 'object');

  const usedIds = new Set();
  for (const c of rawChats) {
    if (Number.isInteger(c.id) && c.id >= 0) usedIds.add(c.id);
  }
  let nextId = 1;
  const allocId = () => {
    while (usedIds.has(nextId)) nextId++;
    usedIds.add(nextId);
    return nextId++;
  };

  const seen = new Set();
  const chat = [];
  for (const c of rawChats) {
    const id = Number.isInteger(c.id) && c.id >= 0 && !seen.has(c.id) ? c.id : allocId();
    seen.add(id);
    const rawFrom = String(c.who ?? c.from ?? '');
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
    chat.push({
      id,
      from,
      from_real: fromReal,
      host,
      is_me: isMe,
      to_me: toMe,
      text,
    });
  }
  return {
    v: EVENTS_FACTS_V,
    chat,
    ...overrides,
  };
}
