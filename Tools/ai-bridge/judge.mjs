// judge.mjs — POST /v1/judge: one call of a member's CLI that judges something once (기지범위LLM S3, design 2026-11-14-기지범위LLM
// design.md 3.3 · 7장; impl-s3.md). The first kind is "base_area": which zones of the map are the host's base.
// - The prompt is the mod's whole text (HEAD 결정 2026-11-14): Core AIBaseAreaMap.Prompt makes the brief, the legend, the grid
//   and the zone lines and carries PromptRev; the bridge sends map_text as the one turn, unchanged. The system prompt is only
//   JUDGE_SYS below (no word of the Core brief again).
// - No recall loop, no memory index, no prompt selection: one adapters.chat call (images: opts.images, the chatroom's own rule
//   for who can see them), at most cfg.judgeTimeoutSec (150 s).
// - One judgement per world at a time: the busy key "judge:<world>" (409 busy). It does not hold the member's plan key; the
//   CLI runs in its own working folder (adapters.cwd(member, "judge")), so a plan of the same member does not share files.
// - A closed connection does not kill the CLI (a kill by binary would also hit a plan of the same member): the call runs to its
//   end, is logged with gone:true and dropped; the world stays busy until then. The mod waits longer than judgeTimeoutSec.
// - The reply carries back kind, world, base, map_hash and prompt_rev of the request: the mod drops a late answer to a map
//   that changed (base moved, another map hash). The answer is read again by the mod with AIBaseAreaRules.Check(raw): THAT is
//   the reading (검수 S3 반영). The bridge's "answer" and its ok / error "parse" are for reference only (the log, a person):
//   the one whole JSON object of the text by oneObject below, whose shape rule is Check's, but JSON.parse is stricter than the
//   mod's ExpJson on a few texts (known: a bad escape "\q", a leading zero 01 — the bridge says parse, the mod reads them).
// - raw is the CLI's whole text, never cut (검수 S3 중간 1: the mod reads it again); a text over RAW_LIMIT is refused (ok false,
//   error too_long). Only the log line keeps a cut copy (LOG_RAW_MAX).
// - A failed call while a /v1/plan of the same member ran beside it is error "interrupted" (검수 S3 중간 2, HEAD 결정): the
//   plan's closed connection kills every child of that CLI (bridge.mjs, kept as it is), this call too — a call failure to try
//   again (S4), not "spawn" (no CLI).
// - 기지 설계 3판 2.1 (사용자 결정 "기지설계때만 high로"): judgeCfg(kind, member, cfg) — a kind's own effort (cfg.judgeEffort,
//   base_plan: high) and time limit (cfg.judgeTimeoutSecByKind, base_plan: 240 s; else judgeTimeoutSec 150 s) for the one call; the
//   member's other calls keep their own effort (the call's adapter gets a copy of the config). The log line has the effort too.
// Log: logs/judge.jsonl (one line per request).
import path from 'node:path';
import { cliErr, errUnknownMember, errBusy, errSpawn, errLogin, errAuth, errLimit } from './protocol.mjs';

// 기지 설계 ①단계 B0 (2026-11-15-기지설계-1단계 design.md 3.1): "base_plan" (the base's zones, slots, digs: Core AIBasePlanMap /
// AIBasePlanRules) and "farm_plan" (which seeds, how many tiles: the fact text in map_text, its input hash in map_hash). The same
// request, reply and busy key: one judgement per world whatever the kind (S4 6.8; the mod's runner queues base_area > base_plan >
// farm_plan). Any other kind: 400.
export const JUDGE_KINDS = ['base_area', 'base_plan', 'farm_plan'];
export const JUDGE_TIMEOUT_SEC = 150;

// 3판 2.1: the one judge call's effort and time limit by its kind (pure: the tests read it without a CLI). effort: the kind's
// (cfg.judgeEffort[kind]) else the member's own (cfg.agents[member].effort); timeoutSec: cfg.judgeTimeoutSecByKind[kind] else
// cfg.judgeTimeoutSec else 150
export function judgeCfg(kind, member, cfg) {
  const base = Number(cfg?.judgeTimeoutSec) > 0 ? Number(cfg.judgeTimeoutSec) : JUDGE_TIMEOUT_SEC;
  const byKind = Number(cfg?.judgeTimeoutSecByKind?.[kind]);
  const effort = cfg?.judgeEffort?.[kind] || cfg?.agents?.[member]?.effort || null;
  return { timeoutSec: byKind > 0 ? byKind : base, effort };
}
export const MAP_TEXT_MAX = 120000;   // the chatroom adapters' longest prompt (Adapters.maxPromptChars)
// the fixed system line: how to answer, not what (the task and the answer form are in the mod's text)
export const JUDGE_SYS = '도구를 쓰지 말고, 이 대화의 글만 보고 판단한다. 글이 정한 꼴의 답 하나만 쓴다.';
const WORLD_RE = /^[0-9a-f]{32}$/;
export const RAW_LIMIT = 64 * 1024;   // the reply's raw at most (a judge answer is a few hundred chars)
const LOG_RAW_MAX = 4000;           // the log line's copy only

const bad = (detail) => ({ status: 400, out: { ok: false, error: 'bad request', detail } });

// the request's own fields, checked (null: fine)
export function checkRequest(b) {
  if (!b || typeof b !== 'object') return 'no body';
  if (!JUDGE_KINDS.includes(b.kind)) return `kind must be one of ${JUDGE_KINDS.join(', ')}`;
  if (!WORLD_RE.test(String(b.world || ''))) return 'world must be the 32-hex world guid';
  if (!b.base || typeof b.base !== 'object' || !Number.isInteger(b.base.x) || !Number.isInteger(b.base.y)) return 'base needs integer x and y';
  if (typeof b.map_text !== 'string' || !b.map_text.trim()) return 'map_text missing';
  if (b.map_text.length > MAP_TEXT_MAX) return `map_text over ${MAP_TEXT_MAX} chars`;
  if (typeof b.map_hash !== 'string' || !b.map_hash) return 'map_hash missing';
  if (!Number.isInteger(b.prompt_rev)) return 'prompt_rev must be an integer';
  if (b.images != null && (!Array.isArray(b.images) || b.images.some((f) => typeof f !== 'string' || !path.isAbsolute(f)))) return 'images must be absolute paths';
  if (b.host_notes != null && (!Array.isArray(b.host_notes) || b.host_notes.some((s) => typeof s !== 'string'))) return 'host_notes must be strings';
  return null;
}

// ---- the one whole JSON object in a text: the same rule as Core AIBaseAreaRules.Object (C#): every balanced {…} (strings
// skipped) whose shape is strict JSON counts; exactly one → that object; two or more, or none → null with why.
// judge-run's parity check (test/judge-run.test.mjs) compares this with the C# verdict on the same texts.
function balanced(t, i) {
  let depth = 0, str = false;
  for (let j = i; j < t.length; j++) {
    const c = t[j];
    if (str) { if (c === '\\') j++; else if (c === '"') str = false; continue; }
    if (c === '"') str = true;
    else if (c === '{') depth++;
    else if (c === '}' && --depth === 0) return j;
  }
  return -1;
}
// a strict JSON value from p (the C# WellFormed: numbers by its loose digit run, a tab allowed inside a string); returns the
// end index or -1
function wellFormed(t, p) {
  const skip = (q) => { while (q < t.length && /\s/.test(t[q])) q++; return q; };
  const str = (q) => { q++; while (q < t.length) { const c = t[q]; if (c === '\\') { q += 2; continue; } if (c === '"') return q + 1; if (c < ' ' && c !== '\t') return -1; q++; } return -1; };
  const value = (q) => {
    q = skip(q);
    if (q >= t.length) return -1;
    const c = t[q];
    if (c === '{' || c === '[') {
      const close = c === '{' ? '}' : ']'; q = skip(q + 1);
      if (q < t.length && t[q] === close) return q + 1;
      for (;;) {
        if (c === '{') {
          q = skip(q);
          if (t[q] !== '"' || (q = str(q)) < 0) return -1;
          q = skip(q);
          if (t[q] !== ':') return -1;
          q++;
        }
        if ((q = value(q)) < 0) return -1;
        q = skip(q);
        if (q >= t.length) return -1;
        if (t[q] === ',') { q++; continue; }
        if (t[q] === close) return q + 1;
        return -1;
      }
    }
    if (c === '"') return str(q);
    for (const w of ['true', 'false', 'null']) if (t.startsWith(w, q)) return q + w.length;
    const s = q;
    if (t[q] === '-') q++;
    while (q < t.length && /[0-9.eE+-]/.test(t[q])) q++;
    return q > s && /[0-9]/.test(t[q - 1]) ? q : -1;
  };
  const e = value(p);
  return e < 0 ? -1 : skip(e);
}
const tabsInStrings = (s) => { let o = '', str = false; for (let i = 0; i < s.length; i++) { const c = s[i]; if (str && c === '\\') { o += c + (s[i + 1] ?? ''); i++; continue; } if (c === '"') str = !str; o += str && c === '\t' ? '\\t' : c; } return o; };
export function oneObject(raw) {
  const t = String(raw ?? '');
  if (!t.trim()) return { obj: null, why: '빈 답' };
  let whole = 0, found = null, broken = false;
  for (let i = 0; i < t.length; i++) {
    if (t[i] !== '{') continue;
    const end = balanced(t, i);
    if (end < 0) continue;
    const s = t.slice(i, end + 1);
    if (wellFormed(s, 0) === s.length) { whole++; found = s; i = end; } else broken = true;
  }
  if (whole > 1) return { obj: null, why: 'JSON 객체가 둘 이상' };
  if (whole === 0) return { obj: null, why: broken ? 'JSON 문법이 틀림' : 'JSON 객체가 아님' };
  try { return { obj: JSON.parse(tabsInStrings(found)), why: '' }; } catch (e) { return { obj: null, why: `JSON 값을 읽지 못함 (${String(e.message).slice(0, 60)})` }; }
}

// deps from bridge.mjs: the member table, config, the fake CLI (tests), the chatroom adapters, the shared busy set (health
// shows it), preflight.check, the judge log.
export function createJudge({ MEMBERS, cfg, FAKE_CHAT, adapters, busy, preflight, log }) {
  return async function judge(body, recvAt = Date.now(), aborted = () => false) {
    const member = body?.member || 'claude';
    if (!MEMBERS[member]) return errUnknownMember(MEMBERS);
    const why = checkRequest(body);
    if (why) return bad(why);
    // 3판 2.1: this call's time limit and effort by its kind (made here, in the call: not once at createJudge)
    const { timeoutSec, effort } = judgeCfg(body.kind, member, cfg);
    const key = `judge:${body.world}`;
    if (busy.has(key)) { log({ kind: body.kind, member, world: body.world, ok: false, error: 'busy', map_hash: body.map_hash }); return errBusy(); }
    busy.add(key);
    const echo = { kind: body.kind, world: body.world, base: { id: body.base.id ?? 'base', x: body.base.x, y: body.base.y }, map_hash: body.map_hash, prompt_rev: body.prompt_rev };
    try {
      const m = await preflight.check(member);
      const cli = MEMBERS[member].cli;
      if (!m.found) return errSpawn(cli);
      if (!m.login) return errLogin(m);
      if (!m.subscriptionOk) return errAuth(cli, m);
      if (m.skip) { log({ ...echo, member, ok: false, error: 'limit', detail: m.skipWhy }); return errLimit(m); }
      const turn = body.map_text;
      const opts = Array.isArray(body.images) && body.images.length ? { images: body.images } : {};
      const call = FAKE_CHAT ? FAKE_CHAT(member, JUDGE_SYS, turn, timeoutSec, opts)
        : (() => {
          const ad = Object.create(adapters);
          // a copy for this call: the kind's effort on this member only (its plan calls keep theirs), the kind's time limit
          const agents = { ...(adapters.cfg?.agents || {}) };
          if (effort) agents[member] = { ...(agents[member] || {}), effort };
          ad.cfg = { ...adapters.cfg, agents, turnTimeoutSec: timeoutSec };
          ad.cwd = (id, sub) => adapters.cwd(member, 'judge');   // its own folder: a plan of the same member runs beside it
          return ad.chat(member, JUDGE_SYS, turn, opts);
        })();
      // was a plan of the same member running beside this call (its closed connection would kill this CLI too)?
      let planBeside = busy.has(member);
      const watch = setInterval(() => { if (busy.has(member)) planBeside = true; }, 100);
      let timer;
      const limit = new Promise((res) => { timer = setTimeout(() => res({ ok: false, text: '', ms: timeoutSec * 1000, detail: `judge timeout after ${timeoutSec} s` }), timeoutSec * 1000 + 2000); });
      const r = (await Promise.race([Promise.resolve(call).catch((e) => ({ ok: false, text: '', ms: 0, detail: String(e?.message || e) })), limit])) || { ok: false, text: '', detail: 'no result' };
      clearTimeout(timer); clearInterval(watch);
      const ms = Date.now() - recvAt;
      const text = String(r.text || '');
      const tooLong = text.length > RAW_LIMIT;
      const parsed = r.ok && !tooLong ? oneObject(text) : { obj: null, why: '' };
      let error = !r.ok ? cliErr(r.detail || '') : tooLong ? 'too_long' : parsed.obj ? null : 'parse';
      if (error === 'spawn' && planBeside) error = 'interrupted';
      const errWhy = error === 'too_long' ? `answer ${text.length} chars > ${RAW_LIMIT}`
        : error === 'interrupted' ? `a /v1/plan of ${member} ran beside it (its closed connection kills every ${cli} child): a call failure, try again — ${String(r.detail || '').slice(0, 200)}`
        : r.ok ? parsed.why : String(r.detail || '').slice(0, 300);
      const out = {
        ok: !error, member, cli, model: r.model, effort: r.effort ?? effort, ms, ...echo,
        answer: error ? null : parsed.obj, raw: tooLong ? '' : text, error,
        detail: error ? errWhy : null,
        prompt_chars: JUDGE_SYS.length + turn.length, answer_chars: String(r.text || '').length, usage: r.usage, images: opts.images ? opts.images.length : 0,
      };
      log({ ...echo, member, cli, model: r.model, effort: r.effort ?? effort, ok: out.ok, error, detail: out.detail, ms, gone: aborted() || undefined, prompt_chars: out.prompt_chars,
        answer_chars: out.answer_chars, usage: r.usage, host_notes: body.host_notes, images: out.images, raw: text.slice(0, LOG_RAW_MAX), raw_cut: text.length > LOG_RAW_MAX || undefined, plan_beside: planBeside || undefined });
      return { status: 200, out };
    } finally {
      busy.delete(key);
    }
  };
}
