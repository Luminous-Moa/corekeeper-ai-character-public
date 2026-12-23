// facts.mjs — the fact list of the structure measures (design 4-1): the facts, their finders over one prompt (the report
// JSON, the bridge's fact lines, the varying brief), measure (places per fact and key, conflicts, forms) and pair (coverage
// and the value net between an old and a new prompt of one scene). One list for every stage; LIST_HASH says which list
// measured a run. The finders read text by regular expressions: this is the measuring tool, not product code.
// A finding: {place, key, value, form, text, history?}. key: the thing the fact is about (gear item@slot, an ended job
// item:count, an order #id, a chest x,y, a station item@x,y; '' when it has none). value: normalized (times as [lo, hi)
// ranges from the render rules; two ranges that overlap are the same value; null: the place counts, the value not).
// text: the letters the finder matched (the value net looks for them). history: a copy of a past line (counted as a place,
// never a conflict).
import crypto from 'node:crypto';
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { roundEven } from '../ai-bridge/memderive.mjs';
import { toCanonicalFlat, displayPlace } from './report-shape.mjs';

const MARK = '이번 구간 보고(JSON):\n';
const FACTS_HEAD = '프로그램이 찾아 넣은 사실';
export function splitPromptParts(text) {
  text = String(text ?? '').replace(/\r\n/g, '\n');
  const head = '===== BRIEF =====\n';
  const turnMark = '\n===== TURN =====\n';
  const b0 = text.indexOf(head);
  if (b0 < 0) throw new Error('missing_marker: BRIEF marker not found');
  const m = text.indexOf(turnMark, b0);
  if (m < 0) throw new Error('missing_marker: TURN marker not found');
  return { brief: text.slice(b0 + head.length, m), turn: text.slice(m + turnMark.length).replace(/\n$/, '') };
}
// prompt text (===== BRIEF ===== / ===== TURN =====, or a bridge dump) -> {report, reportChars, facts, lead, all}
export function parsePrompt(text) {
  text = text.replace(/\r\n/g, '\n');
  const i = text.indexOf(MARK); if (i < 0) return null;
  const t0 = text.indexOf('===== TURN =====\n');
  const lead = t0 >= 0 && t0 < i ? text.slice(t0 + 17, i).trim() : '';
  const j = text.indexOf('\n', i + MARK.length);
  const report = JSON.parse(text.slice(i + MARK.length, j));
  const rest = text.slice(j);
  let facts = '';
  if (rest.startsWith('\n\n' + FACTS_HEAD)) { const e = rest.indexOf('\n\n', 2); facts = e < 0 ? rest.slice(2) : rest.slice(2, e); }
  // the answer examples of the lead ({"do":…}) are not facts
  return { report, reportChars: j - (i + MARK.length), facts, lead: lead.replace(/{[^{}]*}/g, '{…}'), all: text };
}
const leaves = (o, p = '', out = []) => {
  if (typeof o === 'string') out.push([p, o]);
  else if (Array.isArray(o)) o.forEach((v) => leaves(v, `${p}[]`, out));
  else if (o && typeof o === 'object') for (const [k, v] of Object.entries(o)) leaves(v, p ? `${p}.${k}` : k, out);
  return out;
};
const PAST = /^(events|chat|experience\.recent|recent_|last_decision|why_ended|host_order|goal_observation|execution_observation|life_observation|expedition_observation)/;
// time ranges by the render rules, written here by hand as the C# has them: AIExpCore.Ago / Dur (minutes rounded, hours to
// 0.1 — "N.N시간"), AIClockWords.Rel (whole hours — "N시간 전": a whole number may be either, so its range is the wider one)
const minI = (n) => [Math.max(90, n * 60 - 30), n * 60 + 30];
const hourI = (h) => { const half = Number.isInteger(h) ? 1800 : 180; return [Math.max(5400, h * 3600 - half), h * 3600 + half]; };
export function agoI(s) {
  s = String(s); let m;
  if (/^방금/.test(s)) return [0, 90];
  if ((m = s.match(/^(\d+)분 전/))) return minI(+m[1]);
  if ((m = s.match(/^([\d.]+)시간 전/))) return hourI(+m[1]);
  return null;
}
export function durI(s) {
  s = String(s); let m;
  if ((m = s.match(/(\d+)초째/))) return [+m[1] - 0.5, +m[1] + 0.5];
  if ((m = s.match(/(\d+)분째/))) return minI(+m[1]);
  if ((m = s.match(/([\d.]+)시간째/))) return hourI(+m[1]);
  return null;
}
const secI = (n) => [n, n + 1];
// goal texts in three forms (C# AIGoalText.Format, PlanStep.Text, the running line) read as one key do:item:count (every
// Format form, so a job of another kind with the same item is never the same job). do: the goal kind's word (a grave visit
// 'grave', the experience line's 'recover' too); item / count: '' when the form has none. A smelt put and a smelt take of one item are
// one key (the experience line carries no mode either: they are not told apart)
const DO = { recover: 'grave', recover_grave: 'grave', maintenance: 'maintain' };
const key3 = (d, item, n) => `${DO[d] || d}:${item || ''}:${n || ''}`;
const VERB = { '착용·교체': 'equip', '착용 해제': 'unequip', '손에 들기': 'hold', '상자에서 꺼내기': 'take', '바닥에 내려놓기': 'drop', '건네기': 'give' };
const KO = [
  [/^(.+?)\(([A-Za-z0-9_]+)\) (\d+)개 (만들기|모으기)/, (m) => key3(m[4] === '만들기' ? 'craft' : 'gather', m[2], m[3])],
  [/^(착용·교체|착용 해제|손에 들기|상자에서 꺼내기|바닥에 내려놓기|건네기)(?: ([A-Za-z0-9_]+))?(?: (\d+)개)?(?= · |$)/, (m) => key3(VERB[m[1]], m[2], m[3])],
  [/^기지 상자에(?: ([A-Za-z0-9_]+))? 보관(?: (\d+)개)?/, (m) => key3('store', m[1], m[2])],
  [/^(탐험)$/, () => key3('explore')],
  [/^호스트 따라가기$/, () => key3('follow')],
  [/^기지로 돌아가기$/, () => key3('home')],
  [/^\S+\(으\)로 가기$/, () => key3('goto')],
  [/^(바닥에 남은 내 물건 줍기|내 무덤 열기)/, () => key3('grave')],
  [/^([A-Za-z0-9_]+)을\(를\) \S+에 놓기(?: (\d+)개)?/, (m) => key3('place', m[1], m[2])],
  [/^장비 정비 \S* ?1회(?: · item=([A-Za-z0-9_]+))?/, (m) => key3('maintain', m[1])],
  [/^자동 가공 넣기 — \S*에 ([A-Za-z0-9_]+) (\d+)개분/, (m) => key3('smelt', m[1], m[2])],
  [/^자동 가공 꺼내기 — \S*에서 (?:([A-Z][A-Za-z0-9_]+)|결과물) (?:(\d+)개)?/, (m) => key3('smelt', m[1], m[2])],
  [/^밭 가꾸기\(/, (m, t) => key3('farm', (t.match(/ · item=([A-Za-z0-9_]+)/) || [])[1], (t.match(/ · count=(\d+)/) || [])[1])],
  [/^요리하기\(/, (m, t) => key3('cook', (t.match(/ · item=([A-Za-z0-9_]+)/) || [])[1], (t.match(/ · count=(\d+)/) || [])[1])],
];
const goalKo = (t) => { t = String(t); for (const [re, f] of KO) { const m = t.match(re); if (m) return f(m, t); } return null; };
const goalCmd = (t) => { const m = String(t).match(/^(gather|craft|smelt|take|store|explore|goto|home|farm|equip|unequip|hold|drop|give|place|follow|cook|maintain|recover_grave|grave)\b(?: ([A-Z][A-Za-z0-9_]*)(?=\s|$))?(?: (\d+)(?=\s|$))?/); return m ? key3(m[1], m[2], m[3]) : null; };
// a goal text in either form (the Format words, or a plan step's command words — the shown text of a plan step's goal)
export const goalAny = (t) => goalKo(t) || goalCmd(t);
const runKey = (t) => { const m = String(t).match(/^([a-z_]+)(?::([A-Za-z0-9_]+))?(?:×(\d+))?\(/); return m ? key3(m[1], m[2], m[3]) : null; };
// an outcome word without what follows it — " n/m" or "(…)": "완료 24/10", "막힘(모을 곳 못 찾음)", "내려놓음(hold)", "완료(위쪽이 끝냄)",
// "막힘(된 칸 3/9)", "빈손 꺼내기(완료 아님)" -> 완료, 막힘, 내려놓음, 완료, 막힘, 빈손 꺼내기 (why_ended's head and an experience line alike)
const wordOf = (s) => String(s).replace(/\s+\d+\/\d+.*$/, '').replace(/\(.*$/, '').trim();
// an experience line: "방금 / N분 전 / N시간 전 / 어제 HH:MM" (ago read) or "MM/DD HH:MM" (ago not read), the job, its outcome word
const recentOf = (s) => { const m = String(s).match(/^(방금|\d+분 전|[\d.]+시간 전|어제 \S+|\d{1,2}\/\d{1,2} \d{1,2}:\d{2}) ([a-z_]+)(?::([A-Za-z0-9_]+))?(?:×(\d+))?\([^)]*\)(?: → ([^,]+))?/); return m ? { ago: agoI(m[1]), key: key3(m[2], m[3], m[4]), text: m[1], word: m[5] ? wordOf(m[5]) : null } : null; };
const sameKey = (a, b) => { if (!a || !b) return false; const [da, ia, na] = a.split(':'), [db, ib, nb] = b.split(':'); return da === db && (!ia || !ib || ia === ib) && (!na || !nb || na === nb); };
const JOB = /^[a-z_]+:[^:]*:[^:]*$/;
// coverage of a job key (pair): the same do and item, the counts equal or one blank
export const coverKey = (a, b) => { const [da, ia, na] = a.split(':'), [db, ib, nb] = b.split(':'); return da === db && ia === ib && (!na || !nb || na === nb); };
// the ended job a report names: last_ended (a goal running), else the goal when it is not running (the ended one); its text in
// either form (단계 2 shows a plan step's command words there)
// why_ended's outcome word (its head before " · ", trimmed as wordOf), null when none
const whyWord = (r) => { const w = String(r.why_ended || '').match(/^([^·—]+?) · /); return w ? wordOf(w[1]) : null; };
const endedOf = (r) => { const o = r.last_ended || (r.goal && !r.goal.now && r.goal.text ? r.goal : null); const key = o && goalAny(o.text); return key ? { o, key, place: o === r.last_ended ? 'last_ended' : 'goal' } : null; };
// the first x,y of a text as the game tile (the mod's AIBody.TileOf, round half to even): "(3.4,-10.9)" -> "3,-11"
const XY = /(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)/;
const xyRaw = (s) => (String(s).match(XY) || [''])[0];
export const xyOf = (s) => { const m = String(s).match(XY); return m ? `${roundEven(+m[1])},${roundEven(+m[2])}` : ''; };
const head = (p) => p.split('.')[0].replace(/\[\]$/, '');

// Stage 8b execution observation whitelist (goal condition, stall note, and expedition hold groups)
const EXEC_OBS_PREFIX = '실행 관측(';
const EXEC_OBS_RE = /^실행 관측\(([\s\S]*)\)$/;
const EXEC_HEAD_RE = /^\[현재 목표 [^\]]*\]\s*/;
const EXEC_HEAD_PREFIX_RE = /^\[현재 목표 /;
export const EXEC_WHITELIST_HEADS = [
  /^목표 조건 관측:/,
  /^목표 '.*'의 완료 조건을 다시 확인할 수 없음\./,
  /^단계 완료 선택을 현재 사실로 재검사함\./,
  /^완료 판정 보류/,
  /^목표 진척 후보 없음\./,
  /^새 탐색 후보 없음\./,
  /^따라가기 진행 후보 없음\./,
  /^진행 후보 없음\./,
  /^명시 확보 조건으로 추가 몸 입력 보류:/,
  /^(?:갈|놓을|밭 일을 할|요리할|기지로 갈|넣을) 방법이 없음 — /,
  /^자동 가공 /,
  /^장비 정비: /,
  /^바닥에 남은 내 물건 \(-?\d+,-?\d+\)에 갈 방법이 없음 — /,
  /^내 무덤이 열림 — /,
  /^내 무덤은 열렸으나 회수가 끝나지 않음 — /,
  /^내 무덤을 열 방법이 없음 — /,
  /^요청과 일치하는 현재 가방 물품·유효 목적 슬롯이 없음/,
  /^본 기지 범위 안에 지금 넣을 수 있는 상자\/슬롯이 없음/,
  /^기지 기준점 도착 후 현재 관측·조작 가능한 상자\/슬롯이 없음/,
  /^명시한 기지 기준점으로 먼저 이동해야 함/,
  /^(?:게임 월드 없음|가방을 관측할 수 없음|UIActionBuffer 없음|쓰러진 상태|게스트 권한으로 가방 변경 불가|커서에 물품이 있음)(?:$|\s)/,
];
export const isWhitelistedExecBody = (body) => EXEC_WHITELIST_HEADS.some((re) => re.test(String(body ?? '')));
export function classifyExecEvent(line) {
  const s = String(line ?? '');
  if (!s.startsWith(EXEC_OBS_PREFIX)) {
    return { kind: 'other', raw: s, body: '', hasHead: false, whitelisted: false };
  }
  const m = s.match(EXEC_OBS_RE);
  if (!m) {
    return { kind: 'malformed', raw: s, body: s.slice(EXEC_OBS_PREFIX.length), hasHead: false, whitelisted: false };
  }
  const inner = m[1];
  const hasHead = EXEC_HEAD_PREFIX_RE.test(inner);
  const body = hasHead ? inner.replace(EXEC_HEAD_RE, '') : inner;
  const whitelisted = isWhitelistedExecBody(body);
  if (!whitelisted) return { kind: 'blocked', raw: s, body, hasHead, whitelisted: false };
  return { kind: hasHead ? 'allowed_with_head' : 'allowed', raw: s, body, hasHead, whitelisted: true };
}
export function allowedExecBodies(report) {
  const r = toCanonicalFlat(report).flat;
  const evs = Array.isArray(r?.events) ? r.events : [];
  const out = [];
  for (const e of evs) {
    const c = classifyExecEvent(e);
    if (c.whitelisted) out.push(c.body);
  }
  return out;
}
export function summarizeEvents8b(report) {
  const r = toCanonicalFlat(report).flat;
  const evs = Array.isArray(r?.events) ? r.events : [];
  let obs_allowed = 0, obs_allowed_with_head = 0, blocked = 0, malformed = 0, other_events = 0;
  for (const e of evs) {
    const c = classifyExecEvent(e);
    if (c.kind === 'allowed') obs_allowed++;
    else if (c.kind === 'allowed_with_head') obs_allowed_with_head++;
    else if (c.kind === 'blocked') blocked++;
    else if (c.kind === 'malformed') malformed++;
    else other_events++;
  }
  return {
    obs_allowed,
    obs_allowed_with_head,
    obs_total_allowed: obs_allowed + obs_allowed_with_head,
    blocked,
    malformed,
    noise: blocked + obs_allowed_with_head + malformed,
    other_events,
    preserved_total: obs_allowed + other_events,
    total_events: evs.length,
  };
}

// Stage 8c legacy internal prefixes (7 removed), kept prefixes (5 unchanged), and F1-F4 phrases (4 updated)
export const LEGACY_PREFIXES_8C = [
  'share_deposit:',
  'share_pickup:',
  'share_place:',
  'share_craft:',
  'basewiden_store:',
  'blockkeep:',
  'smelt_take_empty:',
];
const LEGACY_PREFIX_STEMS_8C = LEGACY_PREFIXES_8C.map((p) => p.slice(0, -1)).join('|');
const LEGACY_PREFIX_8C_RE = new RegExp(`^(${LEGACY_PREFIX_STEMS_8C}):`);
const LEGACY_PREFIX_8C_STRIP_RE = new RegExp(`^(?:${LEGACY_PREFIX_STEMS_8C}): ?`);
export const KEPT_PREFIX_8C_RE = /^(?:stash|lock|gear|store|tidy|unused):/;
export const LEGACY_PHRASES_8C = [
  { id: 'F1', from: '(새 어림은 사건 글로)', to: '(기다림이 늘면 다시 알림)' },
  { id: 'F2', from: '(why=boss-flee)', to: '' },
  { id: 'F3', from: '손 규칙 K3:', to: '기다리는 중 채집:' },
  { id: 'F4', from: 'K3 채집이', to: '기다리는 중 채집으로' },
];
export const STRUCTURED_8C_PATTERNS = [
  /^대기 중 맡기기 못 함 — /,
  /^이번 단계에서 꺼낸 것 중 내 몫이 아닌 것 /,
  /^넣을 용도 상자에 자리가 없거나 길이 없어 /,
  /^(?:내가 기지에 넣기로 미룬|가방의 남의 몫·남는 것) .+ 넣을 공용 상자가 없음/,
  /^\[[^\]]+\] 상자 가득 — .+ 상자\)에 넣음/,
  /^station:\S+의 .+ 넣을 공용 상자가 없어 시설에 둠/,
  /^상자에서 내 몫 .+ 있었음\(나머지는 공용으로 풂\)/,
  /^\S+의 내 .+ 몫은 남이 공용 상자로 옮겨 둠 — /,
  /^(?:호스트 요청 — |시험 명령 — )?(?:place|craft) \S+ 건너뜀/,
  /^(?:호스트 요청 — |시험 명령 — )?\S+ \d+개 (?:만듦|놓음) — /,
  /^place \S+ \d+개 중 \d+개 줄임 — /,
  /^캔 블록 \S+ \d+개를 넣을 상자가 없어 가방에 둠$/,
  /^메우기 블록 /,
  / 빈손 꺼내기 — 완료 아님\./,
  /\(기다림이 늘면 다시 알림\)/,
  /^보스 .+: 맞서지 않고 물러남$/,
  /\(기다리는 중 채집:/,
  /\(기다리는 중 채집으로 /,
];
export function findLegacy8cHits(line) {
  const s = String(line ?? '');
  const hits = [];
  const pm = s.match(LEGACY_PREFIX_8C_RE);
  if (pm) hits.push({ kind: 'prefix', tag: `${pm[1]}:` });
  for (const p of LEGACY_PHRASES_8C) {
    if (s.includes(p.from)) hits.push({ kind: 'phrase', tag: p.id, text: p.from });
  }
  return hits;
}
export function normalizeEvent8c(line) {
  let out = String(line ?? '').replace(LEGACY_PREFIX_8C_STRIP_RE, '');
  for (const p of LEGACY_PHRASES_8C) out = out.split(p.from).join(p.to);
  return out;
}
export const isKeptPrefix8cEvent = (line) => KEPT_PREFIX_8C_RE.test(String(line ?? ''));
export const isStructured8cEvent = (line) => STRUCTURED_8C_PATTERNS.some((re) => re.test(String(line ?? '')));
export function summarizeEvents8c(report) {
  const r = toCanonicalFlat(report).flat;
  const evs = Array.isArray(r?.events) ? r.events : [];
  let changed_clean = 0, changed_legacy = 0, kept_prefix = 0, legacy_lines = 0, legacy_prefix_hits = 0, legacy_phrase_hits = 0, other_events = 0;
  const by_tag = {};
  for (const e of evs) {
    const hits = findLegacy8cHits(e);
    const norm = normalizeEvent8c(e);
    const isChanged = isStructured8cEvent(norm);
    const isKept = !isChanged && isKeptPrefix8cEvent(norm);
    if (hits.length) {
      legacy_lines++;
      for (const h of hits) {
        if (h.kind === 'prefix') legacy_prefix_hits++;
        else legacy_phrase_hits++;
        by_tag[h.tag] = (by_tag[h.tag] || 0) + 1;
      }
      if (isChanged) changed_legacy++;
    } else if (isChanged) {
      changed_clean++;
    } else if (isKept) {
      kept_prefix++;
    } else {
      other_events++;
    }
  }
  return {
    changed_clean,
    changed_legacy,
    changed_total: changed_clean + changed_legacy,
    kept_prefix,
    structured_clean: changed_clean,
    structured_legacy: changed_legacy,
    structured_total: changed_clean + changed_legacy,
    legacy_lines,
    legacy_prefix_hits,
    legacy_phrase_hits,
    by_tag,
    other_events,
    total_events: evs.length,
  };
}

// Upper-report lower-layer leak and replan noise patterns.
export const EXEC_LOWER_LEAK_7B_PATTERNS = [
  { tag: 'exit_cand', text: '출구 후보에 있음' },
  { tag: 'exec_side', text: '실행 쪽(' },
  { tag: 'not_added_bundle', text: '현재 선택 묶음에는 추가하지 않음' },
  { tag: 'keep_orig_goal', text: '원래 목표는 유지하며' },
  { tag: 'keep_orig_order', text: '원래 부탁과 남은 선택은 유지' },
];
export const LIFE_MENU_LEAK_7B_PATTERNS = [
  { tag: 'life_open', text: '생활 목록 열림:' },
  { tag: 'life_closed', text: '프로그램이 생활 목록을 닫음' },
];
const MOVE_HEAD_7B_RE = /^(?:탐험|가기|이동|귀환|무덤|따라가기|지목 상자 접근|상자 접근|제작대 접근|가공 시설 접근|놓기 자리 접근|요리 솥 접근|농사 자리 접근|정비 시설 접근):/;
const MOVE_HP_HUNGER_7B_RE = /체력 \d+\/\d+(?:, 배고픔 \d+\/100)?\./;
const MOVE_HP_HUNGER_7B_STRIP_RE = / 체력 \d+\/\d+(?:, 배고픔 \d+\/100)?\./;
const GOAL_REV_7B_RE = /목표 세대 /;
const GOAL_REV_7B_STRIP_RE = /, 목표 세대 \d+/;
const RARE_TAIL_7B = '유효한 현장 행동은 계속 판단.';
const SMELT_EMPTY_7B = 'smelt_take_empty';

export function findObsLowerLeaks7b(report) {
  const r = toCanonicalFlat(report).flat;
  const hits = [];
  const textOf = (v) => (typeof v === 'string' ? v : leaves(v).map(([, s]) => s).join('\n'));
  const eo = textOf(r?.execution_observation);
  if (eo) {
    for (const p of EXEC_LOWER_LEAK_7B_PATTERNS) {
      if (eo.includes(p.text)) hits.push({ place: 'execution_observation', kind: 'exec_lower', tag: p.tag, text: p.text });
    }
  }
  const lo = textOf(r?.life_observation);
  if (lo) {
    for (const p of LIFE_MENU_LEAK_7B_PATTERNS) {
      if (lo.includes(p.text)) hits.push({ place: 'life_observation', kind: 'life_menu', tag: p.tag, text: p.text });
    }
  }
  return hits;
}
export const hasExecLowerLeak7b = (report) => findObsLowerLeaks7b(report).some((h) => h.kind === 'exec_lower');
export const hasLifeMenuLeak7b = (report) => findObsLowerLeaks7b(report).some((h) => h.kind === 'life_menu');

export function findReplanNoise7b(report) {
  const r = toCanonicalFlat(report).flat;
  const hits = [];
  const evs = Array.isArray(r?.events) ? r.events : [];
  for (let i = 0; i < evs.length; i++) {
    const s = String(evs[i] ?? '');
    if (GOAL_REV_7B_RE.test(s) && !/^실행 관측\(\[현재 목표 /.test(s)) {
      hits.push({ place: `events[${i}]`, kind: 'event', tag: 'goal_rev', text: '목표 세대 ' });
    }
    if (s.includes(RARE_TAIL_7B)) hits.push({ place: `events[${i}]`, kind: 'event', tag: 'rare_tail', text: RARE_TAIL_7B });
    if (MOVE_HEAD_7B_RE.test(s) && MOVE_HP_HUNGER_7B_RE.test(s)) hits.push({ place: `events[${i}]`, kind: 'event', tag: 'move_hp', text: (s.match(MOVE_HP_HUNGER_7B_RE) || [''])[0] });
    if (s.includes(SMELT_EMPTY_7B) && !s.startsWith('smelt_take_empty:')) {
      hits.push({ place: `events[${i}]`, kind: 'event', tag: 'smelt_empty', text: SMELT_EMPTY_7B });
    }
  }
  const why = typeof r?.why_ended === 'string' ? r.why_ended : '';
  if (why) {
    if (why.includes(SMELT_EMPTY_7B)) hits.push({ place: 'why_ended', kind: 'why_ended', tag: 'smelt_empty', text: SMELT_EMPTY_7B });
    if (MOVE_HP_HUNGER_7B_RE.test(why)) hits.push({ place: 'why_ended', kind: 'why_ended', tag: 'move_hp', text: (why.match(MOVE_HP_HUNGER_7B_RE) || [''])[0] });
  }
  return hits;
}
export const hasReplanNoise7b = (report) => findReplanNoise7b(report).length > 0;

export function normalizeEvent7b(line) {
  const s = String(line ?? '');
  if (s.startsWith('실행 관측(명시 확보 조건으로 추가 몸 입력 보류:')) {
    return s.replace('. 원래 목표는 유지하며 가능한 다른 행동·상위 조건 조정을 판단.)', ')');
  }
  if (s.startsWith('원래 부탁 #')) {
    return s.replace(GOAL_REV_7B_STRIP_RE, '');
  }
  if (s.startsWith('현장 이탈 선택 전에 미검토 자원 기회:')) {
    return s.replace(' 유효한 현장 행동은 계속 판단.', '');
  }
  if (/^(?:가기|탐험|귀환|무덤|따라가기):/.test(s)) {
    return s.replace(MOVE_HP_HUNGER_7B_STRIP_RE, '');
  }
  return s;
}

export function summarize7b(report) {
  const lower = findObsLowerLeaks7b(report);
  const noise = findReplanNoise7b(report);
  return {
    lower_leaks: lower.length,
    exec_lower_leaks: lower.filter((x) => x.kind === 'exec_lower').length,
    life_menu_leaks: lower.filter((x) => x.kind === 'life_menu').length,
    replan_noise: noise.length,
    why_ended_noise: noise.filter((x) => x.kind === 'why_ended').length,
    event_noise: noise.filter((x) => x.kind === 'event').length,
  };
}

export const FACTS = [
  { id: 'goal.current', stage: 2, what: '지금 목표(품목·수)', find({ report: r }) {
    const out = []; const add = (place, v, form, text, history) => { if (v) out.push({ place, key: '', value: v, form, text, history }); };
    if (r.goal?.now) add('goal.text', goalAny(r.goal.text), 'ko', r.goal.text);
    add('goal_now.text', goalKo(r.goal_now?.text), 'ko', r.goal_now?.text);
    if (r.plan?.now) add('plan.now', goalCmd(r.plan.now), 'cmd', r.plan.now);
    add('experience.running', runKey(r.experience?.running), 'run', String(r.experience?.running || '').split('(')[0]);
    const eo = String(r.execution_observation || '').match(/^\[현재 목표 ([^,]+),/); if (eo) add('execution_observation', goalKo(eo[1]), 'ko', eo[1]);
    const ev = (r.events || []).map((e) => String(e).match(/^실행 관측\(\[현재 목표 ([^,]+),/)).filter(Boolean).at(-1); if (ev) add('events', goalKo(ev[1]), 'ko', ev[1], true);
    return out;
  } },
  { id: 'goal.age', stage: 2, what: '지금 목표가 선 지(실제 시계)', find({ report: r }) {
    return typeof r.goal_now?.for_s === 'number' && r.goal_now.text !== '없음' ? [{ place: 'goal_now.for_s', key: '', value: secI(r.goal_now.for_s), form: 'num', text: `"for_s":${r.goal_now.for_s}` }] : [];
  } },
  { id: 'run.age', stage: 2, what: '지금 실행이 돈 지(play 시계)', find({ report: r }) {
    const d = r.experience?.running && durI(r.experience.running); return d ? [{ place: 'experience.running', key: '', value: d, form: 'ko', text: (String(r.experience.running).match(/[\d.]+(?:초|분|시간)째/) || [''])[0] }] : [];
  } },
  { id: 'ended.when', stage: 2, what: '끝난 일 하나가 끝난 때(key = do:품목:수)', find({ report: r, shape }) {
    const out = [];
    const e = endedOf(r), lk = e && e.key;
    if (lk && typeof e.o.ago_s === 'number') out.push({ place: e.place, key: lk, value: secI(e.o.ago_s), form: 'num', text: `"ago_s":${e.o.ago_s}` });
    // recent is newest first: the newest line of the same job whose outcome word is why_ended's (the same ending), else the newest
    // line of the same job (do:item:count) — except bare keys without item/count when why_ended already names an outcome.
    // In four_zone reports, recent.experience.recent excludes this interval's timeline[kind=step_end], so a strictly older
    // row (o.ago[0] > e.o.ago_s) is a separate earlier run from a previous interval, while a row claiming to be newer than
    // or equal to step_end still participates so M-b time inversions (e.g. step_end 109s vs recent "방금" <90s) are caught.
    const rec = r.experience?.recent || [], ww = whyWord(r);
    const bare = lk && /^[^:]+::$/.test(lk);
    const stepAgo = typeof e?.o?.ago_s === 'number' ? e.o.ago_s : null;
    const isOlderFourZoneRow = (o) => shape === 'four_zone' && stepAgo != null && Array.isArray(o?.ago) && o.ago[0] > stepAgo;
    let i = ww ? rec.findIndex((s) => { const o = recentOf(s); return o && o.ago && lk && sameKey(o.key, lk) && o.word === ww && !isOlderFourZoneRow(o); }) : -1;
    if (i < 0 && !(bare && ww)) i = rec.findIndex((s) => { const o = recentOf(s); return o && o.ago && lk && sameKey(o.key, lk) && !isOlderFourZoneRow(o); });
    if (i >= 0) { const o = recentOf(rec[i]); out.push({ place: `experience.recent[${i === 0 ? 0 : 'k'}]`, key: lk, value: o.ago, form: 'ko', text: rec[i].split('(')[0] }); }
    for (let j = 0; j < rec.length; j++) {
      if (j === i) continue;
      const o = recentOf(rec[j]);
      if (o && o.ago && !(i >= 0 && sameKey(o.key, lk))) out.push({ place: 'experience.recent[]', key: o.key, value: o.ago, form: 'ko', text: rec[j].split('(')[0], history: true });
    }
    return out;
  } },
  { id: 'ended.which', stage: 2, what: '끝난 일 하나의 결과 말(key = do:품목:수)', find({ report: r, shape }) {
    const out = [];
    const e = endedOf(r), lk = e && e.key;
    const rec = r.experience?.recent || [];
    let i = -1;
    if (lk) {
      // why_ended describes the last ended step or goal (the one last_ended / the ended goal names): its head word is the outcome
      const w = String(r.why_ended || '').match(/^([^·—]+?) · /); if (w) out.push({ place: 'why_ended', key: lk, value: wordOf(w[1]), form: 'ko', text: w[1].trim() });
      // the same ending only: the job's line whose time fits the ended one's (an older ending of the same job is another ending —
      // a time that does not fit is ended.when's). In four_zone reports, recent.experience.recent excludes this interval's step_end,
      // so a bare recent line (e.g. farm::) is a distinct earlier run rather than a conflict with a named step_end (farm:HeartBerrySeed:).
      const at = typeof e.o.ago_s === 'number' ? secI(e.o.ago_s) : null;
      const lkItem = lk.split(':')[1] || '';
      i = rec.findIndex((s) => {
        const o = recentOf(s);
        if (!(o && o.word && sameKey(o.key, lk) && o.ago && at && sameVal(o.ago, at))) return false;
        if (shape === 'four_zone' && lkItem && !(o.key.split(':')[1] || '')) return false;
        return true;
      });
      if (i >= 0) { const o = recentOf(rec[i]); out.push({ place: `experience.recent[${i === 0 ? 0 : 'k'}]`, key: lk, value: o.word, form: 'exp', text: `→ ${o.word}` }); }
    }
    if (r.plan?.stopped?.why) {
      const raw = String(r.plan.stopped.why).trim();
      if (raw && raw !== '붙잡힘') {
        const body = raw.replace(/^(?:붙잡힘|버림(?:\([^)]*\))?)\s*—\s*/, '').trim();
        const isPointer = !body || /(?:^|,\s*)까닭은 (?:why_ended|last_decision)/.test(body);
        if (!isPointer) {
          const sk = goalAny(r.plan.stopped.at || '') || lk;
          const sw = wordOf(body.split(/[,·—]/)[0].trim());
          if (sk && sw) out.push({ place: 'plan.stopped', key: sk, value: sw, form: 'plan', text: body.slice(0, 30) });
        }
      }
    }
    for (let j = 0; j < rec.length; j++) {
      if (j === i) continue;
      const o = recentOf(rec[j]);
      if (o && o.word && !(i >= 0 && sameKey(o.key, lk))) out.push({ place: 'experience.recent[]', key: o.key, value: o.word, form: 'exp', text: `→ ${o.word}`, history: true });
    }
    return out;
  } },
  { id: 'plan.short', stage: 2, what: '계획 재료 부족(자리만 셈)', find({ report: r }) {
    const out = [];
    if (r.plan?.short) out.push({ place: 'plan.short', key: '', value: null, form: 'plan', text: String(r.plan.short).slice(0, 12) });
    for (const e of r.events || []) if (/^계획 재료 부족 예상/.test(String(e))) out.push({ place: 'events', key: '', value: null, form: 'event', text: '계획 재료 부족 예상', history: true });
    return out;
  } },
  { id: 'gear.durability', stage: 3, what: '장비 하나의 내구도(지금/최대)', find({ report: r, facts, lead }) {
    const out = [];
    const scan = (p, s) => { for (const m of s.matchAll(/([A-Z][A-Za-z0-9]+)\[슬롯 (\d+)(?:, 손)?\][^\[]*?(?:내구도 |\()(\d+)\/(?:최대 )?(\d+)/g)) out.push({ place: p, key: `${m[1]}@${m[2]}`, value: `${m[3]}/${m[4]}`, form: head(p), text: m[0].slice(m[0].lastIndexOf(m[3])) }); };
    for (const [p, s] of leaves(r)) if (!PAST.test(p)) scan(p, s);
    scan('facts', facts); scan('lead', lead);
    for (const b of r.inventory_actions?.bag_slots || []) { const m = String(b.state || '').match(/내구도 (\d+)\/(?:최대 )?(\d+)/); if (m) out.push({ place: 'inventory_actions.bag_slots[].state', key: `${b.item}@${b.slot}`, value: `${m[1]}/${m[2]}`, form: 'slot', text: m[0].slice(4) }); }
    const h = String(r.me?.hand || '').match(/^([A-Z][A-Za-z0-9]+) — .*?내구도 ((\d+)\/(?:최대 )?(\d+))/);
    if (h) { const slot = (String(r.me?.gear || '').match(new RegExp(`${h[1]}\\[슬롯 (\\d+), 손\\]`)) || [])[1]; if (slot) out.push({ place: 'me.hand', key: `${h[1]}@${slot}`, value: `${h[3]}/${h[4]}`, form: 'hand', text: h[2] }); }
    return out;
  } },
  { id: 'repair.station', stage: 3, what: '수리대 자리(또는 모름)', find({ report: r, facts, lead }) {
    const out = [];
    const scan = (p, s) => {
      for (const m of s.matchAll(/(?:수리대 @|SalvageAndRepairStation@)(-?\d+,-?\d+)/g)) out.push({ place: p, key: '', value: m[1], form: head(p), text: m[1] });
      const u = s.match(/수리대[^.;]{0,20}(모름|없음|못 봄)/); if (u) out.push({ place: p, key: '', value: '모름', form: head(p), text: u[0] });
    };
    for (const [p, s] of leaves(r)) if (!PAST.test(p)) scan(p, s);
    scan('facts', facts); scan('lead', lead);
    return out;
  } },
  { id: 'smelt.stock', stage: '6a', what: '제련 시설 자리(key = 품목@x,y, 자리만 셈)', find({ report: r }) {
    const out = [];
    const scan = (place, s) => {
      for (const m of String(s || '').matchAll(/station:([A-Za-z][A-Za-z0-9]*)@(-?\d+,-?\d+)/g)) {
        out.push({ place, key: `${m[1]}@${m[2]}`, value: null, form: place, text: `${m[1]}@${m[2]}` });
      }
    };
    for (const s of r.smelt_stations || []) scan('smelt_stations', s);
    if (r.smelt_alert) scan('smelt_alert', r.smelt_alert);
    if (r.smelt_overlap) scan('smelt_overlap', r.smelt_overlap);
    return out;
  } },
  { id: 'cook.ingredients', stage: '6a', what: '요리 재료 가방 수량(key = 품목)', find({ report: r }) {
    const raw = String(r.cook?.ingredients || '').trim();
    if (!raw || raw === '없음' || raw.startsWith('보유 재료 ')) return [];
    const out = [], bag = r.me?.bag || {};
    const pushItem = (item, qty, text) => {
      out.push({ place: 'cook.ingredients', key: item, value: qty, form: 'ko', text });
      const bq = bag[item] ?? 0;
      out.push({ place: 'me.bag', key: item, value: String(bq), form: 'num', text: `"${item}":${bq}` });
    };
    const parseNameQtyList = (s) => {
      for (const part of s.split(/\s*,\s*/)) {
        const trimmed = part.trim();
        const m = trimmed.match(/^(.+?)\s+(\d+)$/);
        if (m) pushItem(m[1].trim(), m[2], trimmed);
      }
    };
    const segs = raw.split(/\s*\/\s*/);
    if (segs.some((seg) => /^.+?\((?:가방|상자|전초기지\s)/.test(seg))) {
      for (const seg of segs) {
        const m = seg.match(/^(.+?)\((가방\s+(\d+)(?:·[^()]+)?)\)(?::.*)?$/);
        if (!m) continue;
        const item = m[1].trim();
        pushItem(item, m[3], `${item}(${m[2]})`);
      }
      return out;
    }
    if (/^(?:가방|상자|전초기지\s[^\n/]*?상자):\s*/.test(raw)) {
      for (const seg of segs) {
        const bagSeg = seg.match(/^가방:\s*(.+)$/);
        if (bagSeg) parseNameQtyList(bagSeg[1]);
      }
      return out;
    }
    parseNameQtyList(raw);
    return out;
  } },
  { id: 'station.known', stage: '6b', what: '아는 시설 하나(key = 품목@x,y, 자리만 셈)', find({ report: r, facts }) {
    const out = [];
    const scan = (p, s) => {
      for (const m of s.matchAll(/(?:station|pot):([A-Za-z][A-Za-z0-9]*)@(-?\d+,-?\d+)/g)) {
        out.push({ place: p, key: `${m[1]}@${m[2]}`, value: null, form: head(p), text: `${m[1]}@${m[2]}` });
      }
      if (p === 'team.base[]' || p === 'team.base') {
        const u = s.match(/^([A-Z][A-Za-z0-9]+) \d+개:\s*@(-?\d+,-?\d+)/);
        if (u) out.push({ place: p, key: `${u[1]}@${u[2]}`, value: null, form: 'team', text: `${u[1]}@${u[2]}` });
      }
    };
    for (const [p, s] of leaves(r.team?.base, 'team.base')) scan(p, s);
    for (const [p, s] of leaves(r.places, 'places')) scan(p, s);
    for (const [p, s] of leaves(r.can_do?.stations_in_view, 'can_do.stations_in_view')) scan(p, s);
    for (const s of r.cook?.pots ? [].concat(r.cook.pots) : []) {
      const str = String(s);
      for (const m of str.matchAll(/\b([A-Z][A-Za-z0-9]*)\s+\((-?\d+,-?\d+)\)/g)) {
        out.push({ place: 'cook.pots', key: `${m[1]}@${m[2]}`, value: null, form: 'cook', text: m[0] });
      }
    }
    scan('facts', facts);
    return out;
  } },
  { id: 'host.dist', stage: '6b', what: '호스트 거리', find({ report: r }) {
    const out = [];
    if (typeof r.host?.distance === 'number') out.push({ place: 'host.distance', key: '', value: String(r.host.distance), form: 'num', text: `"distance":${r.host.distance}` });
    const hosts = (Array.isArray(r.visible_players) ? r.visible_players : []).filter((p) => p && p.role === 'host' && typeof p.distance === 'number');
    if (hosts.length === 1) out.push({ place: 'visible_players', key: '', value: String(hosts[0].distance), form: 'vp', text: `"distance":${hosts[0].distance}` });
    return out;
  } },
  { id: 'farm.seeds', stage: '6c', what: '밭 씨앗 가방 수량(key = 씨앗)', find({ report: r }) {
    const raw = String(r.farm?.seeds || '').trim();
    if (!raw || raw === '없음') return [];
    const out = [], bag = r.me?.bag || {};
    for (const m of raw.matchAll(/([A-Z][A-Za-z0-9_]*)\s+(\d+)/g)) {
      const item = m[1], qty = m[2];
      out.push({ place: 'farm.seeds', key: item, value: qty, form: 'ko', text: `${item} ${qty}` });
      const bq = bag[item] ?? 0;
      out.push({ place: 'me.bag', key: item, value: String(bq), form: 'num', text: `"${item}":${bq}` });
    }
    return out;
  } },
  { id: 'farm.water', stage: '6c', what: '아는 물 타일 수', find({ report: r }) {
    if (typeof r.farm?.water_known !== 'number') return [];
    const out = [{ place: 'farm.water_known', key: '', value: String(r.farm.water_known), form: 'num', text: `"water_known":${r.farm.water_known}` }];
    if (r.report_slim === true) {
      const shown = (Array.isArray(r.places) ? r.places : []).filter((x) => /^water:/.test(String(x))).length;
      const more = typeof r.places_more?.water === 'number' ? r.places_more.water : 0;
      out.push({ place: 'places', key: '', value: String(shown + more), form: 'places', text: `water:${shown}+${more}` });
    }
    return out;
  } },
  { id: 'farm.work', stage: '6c', what: '밭 칸 수 불변식', find({ report: r }) {
    const f = r.farm;
    if (!f || typeof f.plots !== 'number' || typeof f.in_view !== 'number') return [];
    const bad = [];
    if (typeof f.dry === 'number' && typeof f.growing === 'number' && f.dry > f.growing) bad.push(`dry(${f.dry})>growing(${f.growing})`);
    if (f.in_view > f.plots) bad.push(`in_view(${f.in_view})>plots(${f.plots})`);
    if (!f.plan && typeof f.empty === 'number' && typeof f.growing === 'number' && typeof f.ripe === 'number' && f.empty + f.growing + f.ripe > f.in_view) {
      bad.push(`empty+growing+ripe(${f.empty + f.growing + f.ripe})>in_view(${f.in_view})`);
    }
    if (bad.length) {
      const expr = bad.join(';');
      return [
        { place: 'farm.invariant', key: '', value: 'ok', form: 'inv', text: 'farm.invariant' },
        { place: 'farm.counts', key: '', value: `violated:${expr}`, form: 'counts', text: expr },
      ];
    }
    return [{ place: 'farm.counts', key: '', value: 'ok', form: 'counts', text: 'farm.counts' }];
  } },
  { id: 'chest.seen', stage: 4, what: '상자 하나의 안을 봤는가(key = x,y)', find({ report: r, facts }) {
    const out = [];
    for (const s of r.chests || []) { const m = String(s).match(/^\S+ \((-?\d+,-?\d+)\) [\d.]+칸: (.*)$/); if (m) out.push({ place: 'chests', key: m[1], value: /^안을 아직 못 봄/.test(m[2]) ? 'unseen' : 'seen', form: 'chests', text: `(${m[1]})` }); }
    for (const c of r.inventory_actions?.chest_ids || []) { const k = xyOf(c.id); if (k) out.push({ place: 'inventory_actions.chest_ids', key: k, value: /안 열어 봄/.test(c.desc || '') ? 'unseen' : null, form: 'ids', text: k }); }
    for (const [p, s] of leaves(r)) {
      if (p === 'chests' || PAST.test(p)) continue;
      for (const m of s.matchAll(/chest:[A-Za-z]+@(-?\d+,-?\d+)( 빈 칸 \d+\/\d+)?/g)) out.push({ place: p, key: m[1], value: m[2] ? 'seen' : null, form: head(p), text: m[0] });
    }
    const u = facts.match(/안을 모르는 상자 \d+개\(([^)]*(?:\)[^)]*)*?)\)/); if (u) for (const m of u[1].matchAll(/\((-?\d+,-?\d+)\)/g)) out.push({ place: 'facts', key: m[1], value: 'unseen', form: 'facts', text: m[0] });
    return out;
  } },
  { id: 'bag.count', stage: 3, what: '가방 안 품목 하나의 수(key = 품목)', find({ report: r, facts }) {
    const out = []; const bag = r.me?.bag || {};
    const add = (p, item, n, form, text) => out.push({ place: p, key: item, value: String(n), form, text });
    const seen = new Set();
    for (const [p, s] of leaves(r)) {
      if (PAST.test(p)) continue;
      for (const m of s.matchAll(/([A-Z][A-Za-z0-9_]+) \d+\(가방 (\d+)/g)) { add(p, m[1], m[2], head(p), `가방 ${m[2]}`); seen.add(m[1]); }
      for (const m of s.matchAll(/가진 ScrapPart 가방 (\d+)/g)) { add(p, 'ScrapPart', m[1], head(p), `가방 ${m[1]}`); seen.add('ScrapPart'); }
      for (const m of s.matchAll(/폐품 조각 \d+\(가방 (\d+)/g)) { add(p, 'ScrapPart', m[1], head(p), `가방 ${m[1]}`); seen.add('ScrapPart'); }
    }
    for (const m of facts.matchAll(/\(([A-Z][A-Za-z0-9_]+)\) ×\d+ \[가방 (\d+)\//g)) { add('facts', m[1], m[2], 'facts', `가방 ${m[2]}`); seen.add(m[1]); }
    for (const it of seen) add('me.bag', it, bag[it] || 0, 'num', `"${it}":${bag[it] || 0}`);
    return out;
  } },
  { id: 'hp.now', stage: 5, what: '지금 체력/최대', find({ report: r }) {
    const out = [];
    const a = String(r.me?.hp || '').match(/^(\d+)\/(\d+)$/); if (a) out.push({ place: 'me.hp', key: '', value: `${a[1]}/${a[2]}`, form: 'num', text: a[0] });
    const b = String(r.hp_note || '').match(/지금 (\d+)\/(\d+)/); if (b) out.push({ place: 'hp_note', key: '', value: `${b[1]}/${b[2]}`, form: 'ko', text: `${b[1]}/${b[2]}` });
    return out;
  } },
  { id: 'hunger.now', stage: '6a', what: '지금 배고픔', find({ report: r }) {
    const out = [];
    if (typeof r.me?.hunger === 'number') out.push({ place: 'me.hunger', key: '', value: String(r.me.hunger), form: 'num', text: `"hunger":${r.me.hunger}` });
    const b = String(r.hunger_note || '').match(/지금 (-?\d+)/); if (b) out.push({ place: 'hunger_note', key: '', value: b[1], form: 'ko', text: b[0] });
    return out;
  } },
  { id: 'hp.max', stage: 5, what: '최대 체력', find({ report: r }) {
    const out = [];
    const a = String(r.me?.hp || '').match(/\/(\d+)$/); if (a) out.push({ place: 'me.hp', key: '', value: a[1], form: 'num', text: a[0] });
    const e = String(r.experience?.now || '').match(/최대 체력 (\d+)/); if (e) out.push({ place: 'experience.now', key: '', value: e[1], form: 'ko', text: e[0] });
    return out;
  } },
  { id: 'down.last', stage: 5, what: '마지막 쓰러짐 자리(key = 끝 줄)', find({ report: r }) {
    const out = [];
    const d = (r.recent_downs || []).at(-1), dl = d && String(d).replace(/^\S+ \S+ /, ''); const dx = dl && xyOf(dl); if (dx) out.push({ place: 'recent_downs', key: 'last', value: dx, form: 'line', text: xyRaw(dl) });
    const l = (r.lost_on_down || []).at(-1); const lx = l && xyOf(l.fell_at || ''); if (lx) out.push({ place: 'lost_on_down.fell_at', key: 'last', value: lx, form: 'tile', text: xyRaw(l.fell_at) });
    const e = (r.events || []).filter((x) => /쓰러짐/.test(x)).at(-1); if (e) out.push({ place: 'events', key: 'last', value: xyOf(e) || null, form: 'ko', text: xyRaw(e) || '쓰러짐', history: true });
    return out;
  } },
  { id: 'host_order.state', stage: 2, what: '호스트 지시 하나의 상태', find({ report: r, rawReport }) {
    const out = [];
    for (const o of [r.host_order, ...(r.host_orders_open || [])]) if (o && o.id != null && o.state) out.push({ place: o === r.host_order ? 'host_order.state' : 'host_orders_open[].state', key: `#${o.id}`, value: o.state, form: 'word', text: `"state":"${o.state}"` });
    for (const e of r.events || []) { const m = String(e).match(/^호스트 지시 #(\d+)을 (\S+?)(?:\(|$)/); if (m) out.push({ place: 'events', key: `#${m[1]}`, value: m[2], form: 'ko', text: m[0], history: true }); }
    if (Array.isArray(rawReport?.timeline)) {
      for (const item of rawReport.timeline) {
        if (!Array.isArray(item?.effects)) continue;
        for (const eff of item.effects) {
          if (eff?.kind !== 'order_changed' || typeof eff.state !== 'string' || !eff.state) continue;
          const m = String(eff.target || '').match(/#(\d+)/);
          if (m) out.push({ place: 'events', key: `#${m[1]}`, value: eff.state, form: 'word', text: `"state":"${eff.state}"`, history: true, at: 'timeline[].effects[].state' });
        }
      }
    }
    return out;
  } },
  { id: 'prep.note', stage: 'none', what: '준비 글(craft_needed) 사본(key = 머리 품목, 자리만 셈)', find({ report: r }) {
    const m = String(r.craft_needed || '').match(/^([A-Z][A-Za-z0-9_]+)\(/); if (!m) return [];
    const h = `${m[1]}(`; const out = [{ place: 'craft_needed', key: m[1], value: null, form: 'ko', text: h }];
    for (const [p, s] of leaves(r)) if (p !== 'craft_needed' && s.includes(h) && /더 필요|없음/.test(s)) out.push({ place: p, key: m[1], value: null, form: 'ko', text: h, history: p.startsWith('events') });
    return out;
  } },
  { id: 'events.line', stage: '8a', what: '한 보고 안 동일 사건 줄 중복(메타 가드 전용, 8a 합격 증거 아님)', find({ report: r }) {
    const out = [];
    const evs = Array.isArray(r.events) ? r.events : [];
    for (let i = 0; i < evs.length; i++) {
      const s = String(evs[i] ?? '').trim();
      if (!s) continue;
      out.push({ place: `events[${i}]`, key: s, value: null, form: 'event', text: s.slice(0, 30), history: true });
    }
    return out;
  } },
  { id: 'events.noise', stage: '8b', what: '화이트리스트 외·손상 실행 관측 또는 #11 머리표 잔존 줄 수(8b 차단 누출 = 0 기대)', find({ report: r }) {
    const evs = Array.isArray(r.events) ? r.events : [];
    const hits = [];
    for (let i = 0; i < evs.length; i++) {
      const c = classifyExecEvent(evs[i]);
      if (c.kind === 'blocked' || c.kind === 'allowed_with_head' || c.kind === 'malformed') {
        hits.push({ place: `events[${i}]`, key: 'noise', value: `${c.kind}:${i}`, form: c.kind, text: '' });
      }
    }
    if (!hits.length) return [];
    return [{ place: 'events.whitelist', key: 'noise', value: 'clean', form: 'inv', text: '' }, ...hits];
  } },
  { id: 'events.obs_allowed', stage: '8b', what: '화이트리스트 허용 실행 관측 발생 수(순서·횟수 보존 확인용)', find({ report: r }) {
    const out = [];
    const evs = Array.isArray(r.events) ? r.events : [];
    let seq = 0;
    for (let i = 0; i < evs.length; i++) {
      const c = classifyExecEvent(evs[i]);
      if (c.whitelisted) {
        out.push({ place: 'events', key: `#${seq++}:${c.body}`, value: null, form: c.hasHead ? 'head' : 'clean', text: c.body.slice(0, 30), history: true });
      }
    }
    return out;
  } },
  { id: 'events.structured_8c', stage: '8c', what: '8c 변경 새 문장(제거 표지 7종·F1~F4 새 꼴 본문) 발생 수(양성 계측)', find({ report: r }) {
    const out = [];
    const evs = Array.isArray(r.events) ? r.events : [];
    let seq = 0;
    for (let i = 0; i < evs.length; i++) {
      const norm = normalizeEvent8c(evs[i]);
      if (isStructured8cEvent(norm)) {
        const hasLegacy = findLegacy8cHits(evs[i]).length > 0;
        out.push({ place: 'events', key: `#${seq++}:${norm}`, value: null, form: hasLegacy ? 'legacy' : 'clean', text: norm.slice(0, 30), history: true });
      }
    }
    return out;
  } },
  { id: 'events.kept_prefix_8c', stage: 'none', what: '8c 유지 표지 6종(stash/lock/gear/store/tidy/unused) 발생 수(참고 계측)', find({ report: r }) {
    const out = [];
    const evs = Array.isArray(r.events) ? r.events : [];
    let seq = 0;
    for (let i = 0; i < evs.length; i++) {
      const norm = normalizeEvent8c(evs[i]);
      if (!isStructured8cEvent(norm) && isKeptPrefix8cEvent(norm)) {
        out.push({ place: 'events', key: `#${seq++}:${norm}`, value: null, form: 'kept', text: norm.slice(0, 30), history: true });
      }
    }
    return out;
  } },
  { id: 'events.legacy_prefix', stage: '8c', what: '제거된 8c 옛 내부 표지 7종 및 F1~F4 옛 문구 잔존 줄 수(8c 잔존 = 0 기대)', find({ report: r }) {
    const evs = Array.isArray(r.events) ? r.events : [];
    const hits = [];
    for (let i = 0; i < evs.length; i++) {
      const tags = findLegacy8cHits(evs[i]);
      if (tags.length) {
        hits.push({ place: `events[${i}]`, key: 'legacy', value: `${tags.map((t) => t.tag).join('+')}:${i}`, form: tags[0].kind, text: '' });
      }
    }
    if (!hits.length) return [];
    return [{ place: 'events.clean_8c', key: 'legacy', value: 'clean', form: 'inv', text: '' }, ...hits];
  } },
  { id: 'obs.lower_leak', stage: '7b', what: '위쪽 execution_observation·life_observation 아래층 누출 조각 수(누출 = 0 기대)', find({ report: r }) {
    const hits = findObsLowerLeaks7b(r);
    if (!hits.length) return [];
    return [
      { place: 'obs.clean_7b', key: 'lower_leak', value: 'clean', form: 'inv', text: '' },
      ...hits.map((h, i) => ({ place: h.place, key: 'lower_leak', value: `${h.tag}:${i}`, form: h.kind, text: '' })),
    ];
  } },
  { id: 'events.replan_noise', stage: '7b', what: 'events[]·why_ended의 제거 대상 재계획·영어 표지 잡음 조각 수(잔존 = 0 기대)', find({ report: r }) {
    const hits = findReplanNoise7b(r);
    if (!hits.length) return [];
    return [
      { place: 'events.clean_7b', key: 'replan_noise', value: 'clean', form: 'inv', text: '' },
      ...hits.map((h, i) => ({ place: h.place, key: 'replan_noise', value: `${h.tag}:${i}`, form: h.kind, text: '' })),
    ];
  } },
];
// (b3) two facts of a similar name in one prompt
export const OVERLAPS = [
  { id: '목표 나이(실제)·실행 나이(play)', test: (r) => typeof r.goal_now?.for_s === 'number' && r.goal_now.text !== '없음' && !!durI(r.experience?.running || '') },
  { id: '마지막 끝남(last_ended)·가장 최근 끝난 일(recent[0])이 다른 일', test: (r) => { const e = endedOf(r), lk = e?.key; const o = recentOf((r.experience?.recent || [])[0] || ''); if (!lk || !o) return false; if (!sameKey(o.key, lk)) return true;
    // the same job, another ending: its time does not fit the ended one's, or its outcome word is not why_ended's
    const at = typeof e.o.ago_s === 'number' ? secI(e.o.ago_s) : null, ww = whyWord(r);
    return !!(at && o.ago && !sameVal(o.ago, at) || ww && o.word && o.word !== ww); } },
];
export const LIST_HASH = crypto.createHash('sha256').update(fs.readFileSync(fileURLToPath(import.meta.url))).digest('hex').slice(0, 12);

export function sameVal(a, b) {
  if (a == null || b == null) return true;
  if (Array.isArray(a) && Array.isArray(b)) return a[0] < b[1] && b[0] < a[1];
  if (typeof a === 'string' && typeof b === 'string' && JOB.test(a) && JOB.test(b)) return sameKey(a, b);   // do:item:count, a blank part fits any
  return a === b;
}
// d: parsePrompt's result -> {factId: [{key, places, n, conflict, forms, list}], __overlaps: [ids]}
export function measure(d) {
  const { flat, shape, at } = toCanonicalFlat(d.report);
  const cd = shape === 'four_zone' ? { ...d, report: flat, rawReport: d.report, shape } : { ...d, shape };
  const res = {};
  for (const f of FACTS) {
    const by = new Map();
    for (const raw of f.find(cd)) {
      const o = shape === 'four_zone' ? { ...raw, at: raw.at || displayPlace(raw.place, at) } : raw;
      if (!by.has(o.key)) by.set(o.key, []);
      by.get(o.key).push(o);
    }
    res[f.id] = [...by].map(([key, list]) => {
      const places = [...new Set(list.map((o) => o.place))];
      const vals = []; for (const o of list.filter((x) => !x.history && x.value != null)) if (!vals.some((v) => sameVal(v, o.value))) vals.push(o.value);
      return { key, places, n: places.length, distinct: vals.length, conflict: vals.length > 1, forms: new Set(list.map((o) => o.form)).size, list };
    });
  }
  res.__overlaps = OVERLAPS.filter((o) => o.test(flat)).map((o) => o.id);
  return res;
}
const count = (hay, needle) => { if (!needle) return 0; let n = 0, i = 0; while ((i = hay.indexOf(needle, i)) >= 0) { n++; i += needle.length; } return n; };
// An old and a new prompt of one scene: lost = (fact, key) of the old that the new has nowhere (coverage); net = a fact's
// letters found in the new prompt more often outside the finders' places than in the old prompt (new - old > 0).
export function pair(oldD, newD) {
  const mo = measure(oldD), mn = measure(newD), lost = [], net = [];
  for (const f of FACTS) {
    // a job key (do:item:count) is covered by one of the same do and item whose count fits (a blank count fits any: a goal's form
    // shows a count the step's does not); a blank item covers no named one (store:: does not cover store:Wood:16)
    for (const k of mo[f.id]) if (!mn[f.id].some((x) => x.key === k.key || JOB.test(x.key) && JOB.test(k.key) && coverKey(x.key, k.key))) lost.push(`${f.id}/${k.key}`);
    const keys = new Set([...mo[f.id], ...mn[f.id]].map((k) => k.key));
    for (const key of keys) {
      const lo = mo[f.id].find((x) => x.key === key)?.list || [], ln = mn[f.id].find((x) => x.key === key)?.list || [];
      for (const text of new Set([...lo, ...ln].map((o) => o.text).filter((t) => t && t.length >= 3))) {
        const freeOld = count(oldD.all, text) - lo.filter((o) => o.text === text).length;
        const freeNew = count(newD.all, text) - ln.filter((o) => o.text === text).length;
        if (freeNew - freeOld > 0) net.push({ fact: f.id, key, text, old: freeOld, new: freeNew });
      }
    }
  }
  return { lost, net };
}
