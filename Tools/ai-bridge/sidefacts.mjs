// sidefacts.mjs — one rule for reading a side value: a value the mod sends beside the report in the POST body (body.stock,
// …), never in the prompt. The value carries its version (v); the bridge reads only the version it knows. A body without the
// value, with another version, or with a value its parse cannot use: the value is not known ('unknown') and the reader gets a
// warning (the selection log's). The report's text is never read instead.
//
//   readSide(body, key, { v, parse, unknown })
//     body     the POST body (or any object holding the value under key)
//     key      the value's field in the body ('stock')
//     v        the version this bridge reads
//     parse    (value) -> { value } (known) or { why } (not usable: why is said in the warning)
//     unknown  what the warning says is not known ('chest counts not known')
//   -> { known: true, value, warning: '' } or { known: false, value: null, warning }

export const UNKNOWN = 'unknown';

export function readSide(body, key, { v, parse = (x) => ({ value: x }), unknown = 'not known' } = {}) {
  const x = body && typeof body === 'object' ? body[key] : undefined;
  const none = (why) => ({ known: false, state: UNKNOWN, value: null, warning: `body.${key} ${why}: ${unknown}` });
  if (!x || typeof x !== 'object') return none('missing');
  if (x.v !== v) return none(`v ${x.v} (reads v ${v})`);
  const r = parse(x) || {};
  if (r.why) return none(r.why);
  return { known: true, state: 'known', value: r.value, warning: '' };
}
