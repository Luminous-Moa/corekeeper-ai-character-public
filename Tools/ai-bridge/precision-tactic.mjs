import { DECISION_WAYS } from './llm/table.mjs';
import { firstJson } from './recall-loop.mjs';

export const ALWAYS_PRECISION_CODES = ['move_spot', 'hold_spot', 'step_gap', 'slip_past', 'spread_ally'];
export const PRECISION_CODES = [...ALWAYS_PRECISION_CODES, 'hoe_hazard', 'poke_lure', 'engage_melee', 'engage_ranged', 'mark_apart', 'focus_summon'];
export const DONE_CODE = 'done';
export const PRECISION_TACTIC_BRIEF_TAIL = `정밀행동(선택, 답 최상위 "tactic"): 전투·위험 돌파·보스 역할 분담이 꼭 필요할 때만 state.world.can_do.tactic 안의 코드로 {"intent": "<120자 이내 의도>", "codes": ["..."], "anchor": "tile:x,y"(선택)}를 적고, 일상 채집·농사·제작·정리에는 생략한다(해제는 null 또는 {}).
- 기동: move_spot(anchor로 이동), hold_spot(자리 사수·추격 금지), step_gap(탄막·장판 빈틈 회피), slip_past(교전 무시 돌파·이탈), spread_ally(동료와 산개)
- 장비: hoe_hazard(위험 바닥 괭이질), poke_lure(원거리 1발 유인; anchor 동반 시 이동 자동 개방), engage_melee(근접 타격), engage_ranged(원거리 사격), mark_apart(동료 미전담 적 분산 마크), focus_summon(소환물·알 우선 파괴)`;

export const appendPrecisionTacticBrief = (brief, ready) => ready ? `${brief}\n\n${PRECISION_TACTIC_BRIEF_TAIL}\n` : brief;

function cleanRejection(text) {
  if (typeof text !== 'string' || !text.includes('tactic')) return text;
  const prefix = '브리지가 답의 꼴이 틀린 부분을 뺌: ';
  const kept = [];
  let carry = '';
  for (const part of text.split(' / ')) {
    const body = part.startsWith(prefix) ? part.slice(prefix.length) : part;
    if (/^tactic(?:\.[\w]+)?:/.test(body)) {
      if (body !== part) carry = prefix;
      continue;
    }
    kept.push(carry + part);
    carry = '';
  }
  return kept.join(' / ');
}

function cleanTimelineEntry(entry) {
  if (entry?.kind === 'answer_rejected') {
    const reason = cleanRejection(entry.reason);
    if (reason !== entry.reason) return reason ? { ...entry, reason } : null;
  }
  if (!Array.isArray(entry?.effects)) return entry;
  const effects = [];
  let changed = false;
  for (const effect of entry.effects) {
    if (effect?.kind === 'answer_partial_rejected') {
      const detail = cleanRejection(effect.detail);
      if (detail !== effect.detail) {
        changed = true;
        if (detail) effects.push({ ...effect, detail });
        continue;
      }
    }
    effects.push(effect);
  }
  if (!changed) return entry;
  const clean = { ...entry, effects };
  if (!effects.length) delete clean.effects;
  return clean;
}

export function stripPrecisionTacticReport(report) {
  const work = report?.state?.work, world = report?.state?.world;
  let result = report;
  if (Array.isArray(report?.timeline)) {
    const timeline = report.timeline.map(cleanTimelineEntry);
    if (timeline.some((entry, i) => entry !== report.timeline[i]))
      result = { ...report, timeline: timeline.filter(entry => entry !== null) };
  }
  if (work?.tactic === undefined && world?.can_do?.tactic === undefined) return result;
  const state = { ...report.state };
  if (work?.tactic !== undefined) {
    state.work = { ...work };
    delete state.work.tactic;
  }
  if (world?.can_do?.tactic !== undefined) {
    state.world = { ...world, can_do: { ...world.can_do } };
    delete state.world.can_do.tactic;
  }
  return { ...result, state };
}

const SYSTEM = '현재 상황과 직전 행동을 보고 의도에 가장 맞는 정밀행동 하나를 고른다. 동료 전담 대상은 가급적 피하고 생존을 우선한다.';
const validText = (s, max) => typeof s === 'string' && s.trim() && s.length <= max;

export function bodyProblem(b, names) {
  if (b?.v !== 1) return 'expected v 1';
  if (typeof b.member !== 'string' || !Object.hasOwn(names, b.member)) return 'unknown member';
  if (typeof b.world !== 'string' || !/^[0-9a-f]{32}$/.test(b.world)) return 'expected 32-hex world';
  for (const field of ['ask_id', 'goal_rev', 'tactic_seq']) {
    if (!Number.isInteger(b[field]) || b[field] < (field === 'ask_id' ? 1 : 0)) return `bad ${field}`;
  }
  if (!Number.isInteger(b.limit_ms) || b.limit_ms < 200 || b.limit_ms > 10000) return 'expected limit_ms 200..10000';
  if (!validText(b.tactic?.intent, 160)) return 'bad tactic.intent';
  if (!validText(b.situation, 1200)) return 'bad situation';
  if (!Array.isArray(b.choices) || b.choices.length < 2 || b.choices.length > 8) return 'expected 2..8 choices';
  const seen = new Set();
  for (const c of b.choices) {
    if (typeof c?.id !== 'string' || !/^c[1-8]$/.test(c.id) || seen.has(c.id)) return 'bad or duplicate choice id';
    if (!PRECISION_CODES.includes(c.code) && c.code !== DONE_CODE) return 'bad choice code';
    if (!validText(c.text, 240)) return 'bad choice text';
    seen.add(c.id);
  }
  return null;
}

export function createPrecisionTactic({ llm, table, names, log = () => {} }) {
  const inFlight = new Set();
  return async function precisionTactic(b, { signal } = {}) {
    const problem = bodyProblem(b, names);
    if (problem) return { status: 400, out: { ok: false, error: 'bad request', detail: problem } };
    const { world, member, ask_id, goal_rev, tactic_seq } = b;
    const ids = { ask_id, goal_rev, tactic_seq };
    const key = `${world}:${member}`;
    if (inFlight.has(key)) return { status: 409, out: { ok: false, ...ids, error: 'busy', detail: 'precision-tactic already in flight for member' } };
    inFlight.add(key);
    try {
      await llm?.refreshSecretsIfChanged?.();
      const entry = table.roles.precisionTactic;
      if (!DECISION_WAYS.includes(entry?.way) || !llm?.status('role:precisionTactic')?.ready) {
        return { status: 200, out: { ok: false, ...ids, error: 'not_ready', detail: 'precisionTactic decision model key not ready', ms: 0 } };
      }
      const { intent, anchor = null } = b.tactic;
      const turn = `${names[member]} | 의도: ${intent} | 기준: ${anchor || '없음'}\n${b.situation}`;
      const choices = b.choices.map((c) => ({ code: c.id, text: `[${c.code}] ${c.text}` }));
      const r = await llm.call({ tag: 'role:precisionTactic', ...entry, system: SYSTEM, turn, choices, timeoutMs: b.limit_ms, signal });
      const result = r.ok ? firstJson(r.text) : null;
      const pick = b.choices.find((c) => c.id === result?.pick);
      const why = result?.why || '';
      const error = pick ? null : (!r.error || r.error === 'empty' ? 'parse' : r.error);
      const { way, model } = entry, ms = r.ms;
      log({ world, member, ...ids, intent, anchor, choices: b.choices, pick: pick?.id ?? null, pick_code: pick?.code ?? null,
        why, way, model, ms, gone: !!signal?.aborted, error });
      return { status: 200, out: pick
        ? { ok: true, ...ids, id: pick.id, code: pick.code, why, way, model, ms }
        : { ok: false, ...ids, error, detail: r.detail || 'invalid choice', ms } };
    } finally {
      inFlight.delete(key);
    }
  };
}
