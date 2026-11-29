// front.mjs — the memory front (2026-11-12, 기억검색-첫호출, user decision "이 구조로 확정"): before the member's CLI
// call, on a host_said report:
//   1. Celeris gate (one Decisions call): kind past/now/chat + predicate "game knowledge needed". Need when
//      past >= 0.7 or game >= 0.5 (the formula with 0 misses on the 11-12 gold), or the utterance has 또·다시·아까·
//      마저·하던·전에·저번·지난번·처음에 (opt-celeris GATE_WORDS). Gate error or timeout: need.
//   2. Opus first call (claude CLI, claude-opus-5-5, effort low, every tool off, subscription): the 11-12 sim's
//      opus-k+names instruction and turn (memory index + the open game names + the host's words) + the last chat lines.
//      memcache (2026-11-12): the names and the index's game section sit at the end of the system (the CLI caches it),
//      the rest of the index, the chat lines and the host's words in the turn
//      (not measured: its own switch). Answer: {"recall":[...]} → memory queries (first 3) and game queries (first 3).
//      Error, timeout or no free slot (at most OPUS_MAX at once): no injection.
//   3. memgraph runQueries on the call's ctx → one block for the turn ("관계없으면 쓰지 않는다"), at most INJECT_MAX
//      chars (cut per query, marked). The member answers once; its own recall stays (the way out).
// Off (default): plan.mjs does not call this at all — the turn is the same bytes as before.
// Review 1 (2026-11-12): the cap is 15000 by default (env MEM_FRONT_MAX or config memFrontMax), when results keep their
// newest lines, MEM_FRONT=0 wins over config memFront, a decision that cannot search gets no recall hint, the Celeris
// key is taken out of process.env once read, Opus usage and skipped decisions are logged.
// Switches: env MEM_FRONT=1 or config memFront:true turns it on; the file logs/mem-front.off turns it off without a
// restart. The chat lines: env MEM_FRONT_CHAT=0, config memFrontChat:false or logs/mem-front-chat.off turn them off.
// Log: logs/front.jsonl, one line per host_said decision (gate values, verdict, Opus queries, times, injected chars).
// Keys: CELERIS_API_KEY from the process, else the Windows user environment; never printed or logged. The Opus child
// gets no API key variables.
// frontfix (2026-11-12, user-approved; measured in the 코어키퍼-AI-캐릭터 session folder,
// work/2026-11/2026-11-12-첫호출-판정/impl.md):
//   A. the gate is N calls at once (env MEM_FRONT_GATE_N / config memFrontGateN, default GATE.N = 10), averaged; the
//      calls not back by GATE.TIMEOUT_MS are dropped, none back = gate error = need. The same request within
//      GATE.SHARE_MS shares the batch in flight. The input keeps the member's name (the neutral 'AI 캐릭터' input lost
//      accuracy on the gold: memFrontGateWho:'neutral' turns it on, and then the members share one batch per host line);
//      the chat lines before can go in too (memFrontGateChat: n lines, default 0 — they lowered accuracy).
//      Thresholds: config memFrontPastT / memFrontGameT (env MEM_FRONT_PAST_T / MEM_FRONT_GAME_T), default 0.5 / 0.45
//      (user decision after review 1: the first recommendation; 0.7 / 0.5 before).
//   C. the Opus text's first 600 chars go to the log; every JSON object in the text is read. Objects with recall: their
//      recall and game lists only; with none of them: the game / memory lists and bare query objects (MEM_MAX / K_MAX
//      unchanged).
//   D. the same member, world, host_order id and host line (normalized) within REUSE_MS (env MEM_FRONT_REUSE_SEC /
//      config memFrontReuseSec): the earlier verdict and Opus queries are used again (the search runs anew), logged as
//      reuse. A new saying of the same words gets a new order id: judged anew.
//   E. the host's words are the ones this member got (hostUtterance: host_order.text, else the newest line naming it or
//      @모두/@all); only when there is none and the newest host line names other members (@name, not this member, not
//      @모두/@all): no gate, no Opus, a skipped line in the log (the mention rule of Core/AIMention.cs Parse).
//   F. the instruction says to check an earlier hand-over with the goal key g:give:<item>, not about p:<host>.
// B2 (2026-11-15, 기억앞단-전호출 design §1, user decisions of 11-15: "기억 검색이 필요하면 해야지", no cost ceiling, D1):
// the switch memFrontAll (env MEM_FRONT_ALL=1 / config memFrontAll:true; MEM_FRONT_ALL=0 wins; the file
// logs/mem-front-all.off turns it off without a restart; needs the front itself on). Off (default): every byte as above.
// memFrontNew (MEM_FRONT_NEW=1 / config memFrontNew:true / logs/mem-front-new.off; memFrontAll implies it; off by
// default) turns on, for the host's words: the one system (the new links, heard lines), the fallback queries, the count
// cap and safety net, the Opus limit and OPUS.MAX_ALL, so they can go live while the non-speech path waits for a decision.
// memFrontCode (user decision 11-15 "(나)에 (다)를 더하는 걸로", after gate-sim; MEM_FRONT_CODE=1 / config memFrontCode:true
// / logs/mem-front-code.off; off by default; implies memFrontNew): a report that is not the host's words gets no gate and
// no Opus; the triggers of CODE_TRIGGERS (memFrontCodeTriggers) get codeQueries — local queries only — under the count
// caps; the others nothing. The memFrontAll path below (Celeris + Opus on every call) is kept behind its switch, off.
// memFrontAll on, every upper-LLM call gets the front:
//   - a report that is not the host's words (the "situation": periodic, goal_stalled, plan_done, goal_done, back_up, …)
//     is judged by its own gate input (situationText, ≤ 600 chars, no chat lines) and questions (kind past/now/routine
//     + game; the choice order reversed in half of the N calls), thresholds memFrontSitPastT / memFrontSitGameT (env
//     MEM_FRONT_SIT_PAST_T / _GAME_T), default 0.3 / 0.3 (leaning to "need" until the new gold sets them);
//   - sequential (user decision 11-15 "celeris 판정이 검색 필요 없음이면 opus 첫 호출도 빼야지"): the gate first, the
//     Opus first call only on "need" or a gate error. D1's parallel start is kept as a setting, off by default
//     (memFrontParallel:true / MEM_FRONT_PARALLEL=1: both start together, a "no" drops the Opus answer, parallel_drop);
//   - the Opus turn: the index without its game section, a [지금 상황] block (≤ 3000 chars), the last chat lines, and
//     "계기: …" last; the system is ONE for both turns (opusSystemAll: the instruction with both paragraphs, the B1
//     links — water, chest contents, blocked exits, avoid zones, placed stations, fields, plan decisions — and the B4
//     heard lines as about p:<speaker> / find; the game section and the names stay last, so one cache serves both);
//   - Opus fails (busy, timeout, parse, usage limit): code-chosen default queries per trigger (fallbackQueries, design
//     1-5; memFrontFallback:false / MEM_FRONT_FALLBACK=0 turns it off), the block says so;
//   - the same situation again within SIT.REUSE_MS (memFrontSitReuseSec; same member, world, goal, why_ended, plan step,
//     host order id, and the same trigger or a retry) reuses the queries, the search runs anew;
//   - smelt_overlap is skipped (its facts are in the report and its search is off); OPUS.MAX_ALL (3) Opus calls at once;
//   - the block (user 11-15 "최근 정보는 일정 숫자까지만 상한을 둬서"): a count cap per query kind and section (COUNT_N,
//     memFrontN) instead of the 15 000-char cut; a character cap only as the safety net (SAFE_MAX 40 000, memFrontSafeMax,
//     logged as safe_cut). MEM_FRONT_MAX (the cut while memFrontAll is off) takes 0 / off for no cap;
//   - the Opus limit memFrontOpusSec (default 8 s);
//   - front.jsonl gets mode ('speech' | 'situation'), trigger, fallback, parallel_drop, count_cut, safe_cut.
import { spawn, execFileSync } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { withMemoryStore, memoryIndex, runQueries, planGoalKeys, B1_HEAD, talkNames, sentenceNames, withTimeHelp, nowMs, tagUnix, clockRel } from './memory.mjs';
import * as kg from '../knowledge/kg.mjs';

// N 10: the flip rate over 106 gold/play keys (id input) was 0 from N=3 on at 0.5/0.45 and 0.94 % at N=10 for 0.7/0.5
// (one key sat on the threshold); 10 calls at once take as long as one (about 0.2 s
// warm, 0.6 s on new connections; 160 at once still all 200, 320 got 429s). SHARE_MS: the members' reports of one host
// line arrive within a few seconds (front.jsonl 11-12: 0~25 s apart).
export const GATE = { PAST_T: 0.5, GAME_T: 0.45, TIMEOUT_MS: 2000, N: 10, N_MAX: 40, SHARE_MS: 30000 };
// D: a member's report of the same host instruction again — the game's resend (11-12: grok #27/#28 1.5 min apart after
// a 52 s CLI timeout; claude #52/#53 9 s and #55/#56 14 s, the answer thrown away as old and asked again; each pair one
// host_order id). 180 s covers one member call at
// its longest (90 s) and the resend, and is short enough that words said again minutes later are judged anew.
export const REUSE_MS = 180000;
// MAX_ALL (B2): with every call on the front, one slot per member (three members calling at once never wait as busy)
export const OPUS = { MODEL: 'claude-opus-5-5', EFFORT: 'low', TIMEOUT_MS: 8000, MAX: 2, MAX_ALL: 3, MIN_LEFT_MS: 2500, HARD_EXTRA_MS: 2000 };
// B2: the situation path. PAST_T / GAME_T: the starting thresholds, leaning to "need" (design 1-2; the new gold sets
// them). REUSE_MS: a resend of the same situation (design 1-4 ③). TEXT_MAX: the gate input; STATE_MAX: the Opus
// [지금 상황] block; EV_GATE / EV_OPUS: the last event lines in each.
export const SIT = { PAST_T: 0.3, GAME_T: 0.3, REUSE_MS: 60000, TEXT_MAX: 600, STATE_MAX: 3000, EV_GATE: 2, EV_OPUS: 5 };
// the triggers the situation path skips: smelt_overlap (smeltoverlap d7e6f77d: every fact in the report, search off)
export const SIT_SKIP = new Set(['smelt_overlap']);
// review 1 (2026-11-12, HEAD decision on results/front-cap/sweep: 6000 → 15000 lost no memory, block median 2.4k the
// same): the default cap; env MEM_FRONT_MAX or config memFrontMax set another
export const INJECT_MAX = 15000;
// B2 (user 11-15): with memFrontAll on, the count cap (COUNT_N) bounds the block; this character cap is only the safety
// net for an abnormal result (the 11-15 results under the count cap: max 24.1k), logged as safe_cut when it cuts
export const SAFE_MAX = 40000;
const MARK_RESERVE = 50, QUERY_HEAD_MAX = 400;
export const CHAT_LINES = 6;
const MEM_MAX = 3, K_MAX = 3;
export const GATE_RE = /또|다시|아까|마저|하던|전에|저번|지난번|처음에/;
const CELERIS = { url: 'https://inference.celeris.ai/celeris-1-decision/v1/decisions', model: 'celeris-1.1-decision' };

// ---------------------------------------------------------------- the host's words of this report
// On host_said, the words this member got (frontfix review, 2026-11-12): the report's host_order.text — the game's latest
// host instruction to this member, set by AIPlanner.OnHostSaid right before the host_said report (an "/ai goal" order
// is not a chat line and is passed over) —, else the newest host line naming this member or @모두/@all, else the
// newest host line (front E then skips it when it names other members). Without member: the newest host line (the
// rule of 4d1948e2). The chat holds every member's lines: a report built late (the member busy) can have newer lines
// to others after its own (grok #27/#28 of 11-12: host_order '@모두 나 거대 버섯…', newest '@Claude 수리하면…').
// Otherwise none: no front.
export function hostUtterance(report, member = null, members = DEFAULT_MEMBERS) {
  if (report?.trigger !== 'host_said' || !Array.isArray(report.chat)) return '';
  const order = String(report.host_order?.text || '').trim();
  if (order && !order.startsWith('/ai ')) return order;
  const hosts = [...report.chat].reverse().filter((x) => x?.host === true && x.text);
  if (member) {
    // the game's own mark (AIChatLog: to_me) when the line has it, else the mention rule
    const mine = hosts.find((x) => { if (typeof x.to_me === 'boolean') return x.to_me; const m = mentions(String(x.text), members); return m.all || m.ids.includes(member); });
    if (mine) return String(mine.text).trim();
  }
  return hosts.length ? String(hosts[0].text).trim() : '';
}
// the chat lines before the utterance (both sides; before its newest saying, all lines when it is not in the chat),
// oldest first, at most n
export function chatLines(report, utt, n = CHAT_LINES) {
  if (!Array.isArray(report?.chat)) return [];
  const chat = report.chat.filter((x) => x && x.text);
  let end = chat.length;
  for (let i = chat.length - 1; i >= 0; i--) if (chat[i].host === true && String(chat[i].text).trim() === utt) { end = i; break; }
  return chat.slice(0, end).map((x) => `${x.from || (x.host ? '호스트' : '?')}: ${String(x.text).replace(/\s+/g, ' ')}`).slice(-n);   // 채팅-글자수 (2026-11-23): a line whole (was cut at 300)
}

// ---------------------------------------------------------------- E. who the host line names
// AIMention.cs (Core) in JS: "@token" where the token starts with an alias (the longest wins; an English alias needs a
// word end, a Korean one takes a particle: "@클로드야"); "@모두"/"@all"… names every member. Not a mention after a
// letter (a@b). members: { id: { name } } (bridge MEMBERS); the aliases are the name, the id and AIMention.Members' extras.
const MENTION_EXTRA = { claude: ['클로드'], gpt: ['챗지피티', '지피티', 'codex'], gemini: ['제미나이', '제미니'], grok: ['그록'] };
const MENTION_ALL = ['모두', '다들', 'all', 'everyone'];
export const DEFAULT_MEMBERS = { claude: { name: 'Claude' }, gpt: { name: 'ChatGPT' }, gemini: { name: 'Gemini' }, grok: { name: 'Grok' } };
const tokenChar = (c) => /[\p{L}\p{N}_-]/u.test(c);
const asciiWord = (c) => /[A-Za-z0-9_-]/.test(c);
export function mentions(text, members = DEFAULT_MEMBERS) {
  const table = [...Object.entries(members).map(([id, m]) => ({ id, al: [m?.name, id, ...(MENTION_EXTRA[id] || [])].filter(Boolean).map((a) => String(a).toLowerCase()) })), { id: 'all', al: MENTION_ALL }];
  const ids = new Set(); let all = false;
  const t = String(text || '');
  for (let i = 0; i < t.length; i++) {
    if (t[i] !== '@' || (i > 0 && tokenChar(t[i - 1]))) continue;
    let j = i + 1; while (j < t.length && tokenChar(t[j])) j++;
    const tok = t.slice(i + 1, j).toLowerCase();
    let best = null, len = 0;
    for (const m of table) for (const a of m.al) {
      if (a.length <= len || !tok.startsWith(a)) continue;
      if (tok.length > a.length && /^[\x00-\x7f]+$/.test(a) && asciiWord(tok[a.length])) continue;
      best = m; len = a.length;
    }
    if (best?.id === 'all') all = true; else if (best) ids.add(best.id);
  }
  return { ids: [...ids], all };
}
// the line names members and this one is not among them (and it is not @모두): the front has nothing to do for it
export function namesOthers(text, member, members = DEFAULT_MEMBERS) {
  const m = mentions(text, members);
  return !m.all && m.ids.length > 0 && !m.ids.includes(member) ? m.ids : null;
}

// ---------------------------------------------------------------- 1. the gate
// T: the thresholds in use ({ p, g }; config memFrontPastT / memFrontGameT), the GATE defaults when not given
export function verdict({ ok, pPast, pGame }, utt, T = { p: GATE.PAST_T, g: GATE.GAME_T }) {
  const wordPass = GATE_RE.test(utt);
  if (!ok) return { need: true, why: 'gate-error', wordPass };
  if (pPast >= T.p) return { need: true, why: 'past', wordPass };
  if (pGame >= T.g) return { need: true, why: 'game', wordPass };
  if (wordPass) return { need: true, why: 'words', wordPass };
  return { need: false, why: 'no', wordPass };
}
// the 11-12 sim gateK: the same input and questions, byte for byte
export function gateQuestions(member) {
  return [
    { type: 'choice', name: 'kind', instructions: `${member}가 이 말에 알맞게 대답하거나 따르려면 무엇이 필요한가?`, choices: [
      { value: 'past', description: '전에 있었던 일(싸움·쓰러짐·해 본 목표·받은 부탁·만든 것·간 곳·함께 한 일·건넨 것 등)을 떠올려야 한다. 겪어 봤는지, 있었는지를 묻는 말도 여기에 든다.' },
      { value: 'now', description: '지금 상태나 지금 보이는 것만으로 된다(지금 체력·가방 같은 지금 상태, 지금 바로 할 짧은 행동).' },
      { value: 'chat', description: '인사·감사·칭찬·잡담이라 기억이 필요 없다.' },
    ] },
    { type: 'predicate', name: 'game', instructions: '이 말에 알맞게 대답하거나 따르려면 게임 지식(물건을 얻는 법·재료·제작대에서 만드는 것·장비 효과·몬스터 정보·게임 규칙)을 봐야 하는가? 인사·감사·잡담이거나, 지금 상태나 지난 일만 묻는 말이면 아니다.' },
  ];
}
export const gateInput = (member, host, utt) => `Core Keeper 게임 속 AI 캐릭터 ${member}에게 ${host}(호스트)가 방금 이렇게 말했다: "${utt}"`;
// A (measured, off by default): the input without the member's name, and the chat lines before the host line
export const NEUTRAL = 'AI 캐릭터';
export const gateInputNeutral = (host, utt) => `Core Keeper 게임 속 AI 캐릭터에게 ${host}(호스트)가 방금 이렇게 말했다: "${utt}"`;
// memall (user decision 11-15, off by default — MEM_FRONT_GATE_DECISION=1 / config memFrontGateDecision:true): the
// member's latest decision (its goal and why, short) after the host's words, so "@ChatGPT 이제 자율행동" is judged with
// what it was doing ("주석 3개 더 캐면 주석 검"). Off: the input byte for byte as before. The gate (Celeris) has no cache;
// the Opus system and turn do not change.
export const GATE_DECISION_MAX = 160;
// review-merge 하-3: "<plan> — <why>" (the plan chain is often over 159 chars: the why was cut off in 1 of 5) → the why
// first, then as much of the plan as fits: "<why> ← <plan>"
export function decisionLine(report) {
  const w = String(report?.last_decision?.what ?? '').replace(/\s+/g, ' ').trim();
  if (!w) return '';
  const i = w.lastIndexOf(' — ');
  if (i < 0 || w.length <= GATE_DECISION_MAX) return clip1(w, GATE_DECISION_MAX);
  const why = clip1(w.slice(i + 3), 100), room = GATE_DECISION_MAX - why.length - 3;
  return room >= 20 ? `${why} ← ${clip1(w.slice(0, i), room)}` : why;
}
export function gateRequest({ member, host, utt, neutral = false, chat = [], decision = '' }) {
  const said = neutral ? gateInputNeutral(host, utt) : gateInput(member, host, utt);
  const base = decision ? `${said}\n${neutral ? NEUTRAL : member}의 바로 앞 판단(목표와 까닭): ${decision}` : said;
  return { input: chat.length ? `[바로 앞 대화] 오래된 것부터\n${chat.join('\n')}\n\n${base}` : base, questions: gateQuestions(neutral ? NEUTRAL : member) };
}
// ---------------------------------------------------------------- B2: the situation (a report that is not the host's words)
// each trigger as one Korean line (design 1-1); an unknown trigger is named as it is
export const TRIGGER_KO = {
  host_said: '호스트가 말하거나 지시했다',
  goal_stalled: '목표가 막혔다', plan_step_failed: '계획의 한 단계가 실패했다', plan_step_unused: '계획의 한 단계가 쓰이지 않고 끝났다',
  back_up: '쓰러졌다가 코어에서 다시 일어났다', fight_end: '싸움이 끝났다',
  plan_done: '계획을 다 마쳤다', goal_done: '목표를 이뤘다', goal_end: '목표가 끝났다',
  action_replan: '하던 일 중에 코드가 다시 판단을 청했다(까닭은 최근 일의 끝 줄)', periodic: '정해진 때가 되어 하던 일을 다시 본다',
  gear_worn: '장비가 닳아 곧 부서진다', gear_broken: '장비가 부서졌다', smelt_ready: '넣어 둔 가공이 다 됐다',
  rare_find: '호스트가 직접 캐도록 남겨 두는 희귀 채집물을 처음 봤거나, 길을 뚫다가 그런 것을 부숴 얻었다',
  retry: '앞의 답이 받아들여지지 않아 다시 묻는다',
};
export const triggerKo = (t) => TRIGGER_KO[t] || `계기 ${t || '없음'}`;
const clip1 = (s, n) => { s = String(s ?? '').replace(/\s+/g, ' ').trim(); return s.length > n ? s.slice(0, n - 1) + '…' : s; };
const goalTextOf = (r) => { const g = r?.goal_now?.text; return g && g !== '없음' ? g : ''; };
// the plan as one line: the stopped step and why, or the step now (k/n) and the next ones
function planLine(p, n = 160) {
  if (!p || typeof p !== 'object') return '';
  if (p.stopped) return clip1(`${p.stopped.at || '?'} — ${p.stopped.why || ''}${Array.isArray(p.stopped.left) && p.stopped.left.length ? ` / 남은 단계: ${p.stopped.left.join(' → ')}` : ''}`, n);
  if (p.now) return clip1(`${p.step ?? '?'}/${p.of ?? '?'} ${p.now}${Array.isArray(p.next) && p.next.length ? ` → ${p.next.join(' → ')}` : ''}${p.paused ? ' (멈춤)' : ''}`, n);
  return '';
}
const orderLine = (o, n = 120) => o && o.text ? clip1(`${o.text} (상태 ${o.state || '?'}${Number.isFinite(o.ago_s) ? `, ${o.ago_s}초 전` : ''})`, n) : '';
const evLines = (r, k) => (Array.isArray(r?.events) ? r.events : []).slice(-k).map((x) => String(x ?? ''));
// design 1-1: the gate's input for a situation, at most SIT.TEXT_MAX chars (no chat lines: they lowered the accuracy)
export function situationText(report, member) {
  const r = report || {}, L = [`Core Keeper 게임 속 AI 캐릭터 ${member}가 다음 할 일을 정하려 한다.`, `계기: ${triggerKo(r.trigger)}(${r.trigger || '?'}).`];
  const now = goalTextOf(r), last = r.last_ended?.text || (!now && r.goal?.text) || '';
  const g = [now ? `지금 목표: ${clip1(now, 90)}` : '지금 목표: 없음', last ? `방금 끝난 목표: ${clip1(last, 70)}${r.why_ended ? ` — ${clip1(r.why_ended, 60)}` : ''}` : ''].filter(Boolean).join(' / ');
  L.push(g);
  const pl = planLine(r.plan, 130); if (pl) L.push(`계획: ${pl}`);
  const ho = orderLine(r.host_order, 100); if (ho) L.push(`호스트의 가장 최근 지시: ${ho}`);
  const ev = evLines(r, SIT.EV_GATE).map((x) => clip1(x, 90)); if (ev.length) L.push(`최근 일: ${ev.join(' / ')}`);
  const me = r.me || {}, body = [me.hp ? `체력 ${me.hp}` : '', me.hunger != null ? `배고픔 ${me.hunger}` : '', Number.isFinite(me.core_dist) ? `코어에서 ${me.core_dist}칸` : '', r.trigger === 'back_up' ? '쓰러졌다가 막 일어남' : ''].filter(Boolean).join(', ');
  if (body) L.push(`몸: ${body}`);
  const t = L.join('\n');
  return t.length > SIT.TEXT_MAX ? t.slice(0, SIT.TEXT_MAX) : t;
}
// design 1-1: the situation's questions; flip: the choices in reverse order (half of the N calls, 11-14 sim)
export function situationQuestions(member, flip = false) {
  const choices = [
    { value: 'past', description: '전에 겪은 일(같은 목표를 해 본 결과·막힌 까닭, 쓰러진 곳과 원인, 받은 부탁의 진행, 둔 곳·본 곳)을 떠올려야 다음 할 일을 잘 정할 수 있다.' },
    { value: 'now', description: '보고에 있는 지금 상태만으로 다음 할 일을 정할 수 있다.' },
    { value: 'routine', description: '하던 계획을 그대로 이어 가면 되어 따로 볼 것이 없다.' },
  ];
  return [
    { type: 'choice', name: 'kind', instructions: `${member}가 다음 할 일을 잘 정하려면 무엇이 필요한가?`, choices: flip ? [...choices].reverse() : choices },
    { type: 'predicate', name: 'game', instructions: '다음 할 일을 정하려면 게임 지식(물건을 얻는 법·재료·제작대에서 만드는 것·장비 효과·몬스터 정보·게임 규칙)을 봐야 하는가?' },
  ];
}
// the N requests of one situation: the same input, the choices reversed in floor(n/2) of them (the last ones)
export function situationRequests(member, report, n) {
  const input = situationText(report, member), keep = n - Math.floor(n / 2);
  return Array.from({ length: n }, (_, i) => ({ input, questions: situationQuestions(member, i >= keep) }));
}
// no word rule (the words are the host's); gate error → need
export function verdictSit({ ok, pPast, pGame }, T = { p: SIT.PAST_T, g: SIT.GAME_T }) {
  if (!ok) return { need: true, why: 'gate-error' };
  if (pPast >= T.p) return { need: true, why: 'past' };
  if (pGame >= T.g) return { need: true, why: 'game' };
  return { need: false, why: 'no' };
}
// design 1-3: the turn's [지금 상황] block (≤ SIT.STATE_MAX): what the next decision is about, the open orders, the body
export function situationState(report) {
  const r = report || {}, L = [`계기: ${triggerKo(r.trigger)}(${r.trigger || '?'})`];
  const gn = r.goal_now || {};
  L.push(`지금 목표: ${goalTextOf(r) ? clip1(`${gn.text}${gn.by ? ` (정한 쪽 ${gn.by}${Number.isFinite(gn.for_s) ? `, ${gn.for_s}초째` : ''})` : ''}`, 300) : '없음'}`);
  if (r.step && typeof r.step === 'object') L.push(`단계 진행: ${clip1(JSON.stringify(r.step), 160)}`);
  const pl = planLine(r.plan, 400); if (pl) L.push(`계획: ${pl}`);
  if (r.plan_dropped?.steps?.length) L.push(`계획에서 빠진 단계: ${clip1(r.plan_dropped.steps.join(' → '), 200)}`);
  if (Array.isArray(r.extra) && r.extra.length) L.push(`곁목표: ${clip1(r.extra.map((x) => `${x.item} ${x.have ?? 0}/${x.count ?? '?'}${x.filled ? '(채움)' : ''}`).join(', '), 240)}`);
  const last = r.last_ended?.text || (!goalTextOf(r) && r.goal?.text) || '';
  if (last) L.push(`방금 끝난 목표: ${clip1(last, 200)}`);
  if (r.why_ended) L.push(`끝난 까닭: ${clip1(r.why_ended, 240)}`);
  if (Array.isArray(r.recent_ended) && r.recent_ended[0]) { const e = r.recent_ended[0]; L.push(`마지막으로 끝난 목표 결과: ${clip1(`${e.do} ${e.item || ''} ${e.count ?? ''} → ${e.end}${e.got != null ? `, 얻음 ${e.got}` : ''}${Number.isFinite(e.ago_s) ? `, ${e.ago_s}초 전` : ''}`, 160)}`); }
  if (r.last_decision?.what) L.push(`지난 판단: ${clip1(r.last_decision.what, 300)}`);
  const ev = evLines(r, SIT.EV_OPUS).map((x) => `- ${clip1(x, 220)}`); if (ev.length) L.push('최근 일(오래된 것부터):', ...ev);
  const ho = orderLine(r.host_order, 240); if (ho) L.push(`호스트의 가장 최근 지시: ${r.host_order.id != null ? `#${r.host_order.id} ` : ''}${ho}`);
  const open = Array.isArray(r.host_orders_open) ? r.host_orders_open.filter((o) => o && o.text) : [];
  if (open.length) L.push(`열린 호스트 지시: ${clip1(open.map((o) => `#${o.id} ${o.text} (${o.state || '?'})`).join(' / '), 300)}`);
  const me = r.me || {};
  L.push(`몸: ${[me.hp ? `체력 ${me.hp}` : '', me.hunger != null ? `배고픔 ${me.hunger}` : '', me.hand ? `손 ${clip1(me.hand, 80)}` : '', Number.isFinite(me.core_dist) ? `코어에서 ${me.core_dist}칸` : '', me.tile ? `tile:${me.tile}` : ''].filter(Boolean).join(', ') || '모름'}`);
  if (r.gear_alert) L.push(`장비 알림: ${clip1(r.gear_alert, 200)}`);
  if (r.smelt_alert) L.push(`가공 알림: ${clip1(r.smelt_alert, 200)}`);
  if (r.find_alert) L.push(`희귀 채집물 알림: ${clip1(r.find_alert, 600)}`);
  if (Array.isArray(r.recent_fights) && r.recent_fights.length) L.push(`마지막 싸움: ${clip1(r.recent_fights[r.recent_fights.length - 1], 200)}`);
  if (r.trigger === 'back_up' && Array.isArray(r.recent_downs) && r.recent_downs.length) L.push(`마지막 쓰러짐: ${clip1(r.recent_downs[r.recent_downs.length - 1], 240)}`);
  const graves = (Array.isArray(r.lost_on_down) ? r.lost_on_down : []).filter((x) => x?.grave && !/없어짐/.test(String(x.grave.state || '')));
  if (graves.length) L.push(`남은 무덤: ${clip1(graves.map((x) => `${x.grave.at}(${Object.keys(x.items || {}).length}종)`).join(', '), 160)}`);
  const t = L.join('\n');
  return t.length > SIT.STATE_MAX ? t.slice(0, SIT.STATE_MAX) : t;
}
// the goal key a situation is about (g:do:Item, as goal_end writes it): the stopped step, the step now, the last ended
export function goalKeyOf(report) {
  const p = report?.plan || {};
  for (const st of [p.stopped?.at, p.now]) { const k = st ? planGoalKeys(st)[0] : ''; if (k) return `g:${k}`; }
  const e = Array.isArray(report?.recent_ended) ? report.recent_ended[0] : null;
  return e?.do ? `g:${e.do}${e.item ? `:${e.item}` : ''}` : '';
}
const enemyOf = (line) => { const m = /초:\s*([A-Za-z][A-Za-z0-9_]*)/.exec(String(line || '')); return m ? m[1] : ''; };
const gearOf = (text) => { const m = /([A-Z][A-Za-z0-9_]+)\[/.exec(String(text || '')) || /([A-Z][A-Za-z0-9_]+)\s+—/.exec(String(text || '')); return m ? m[1] : ''; };
// design 1-5: when the Opus call fails, the queries the code picks from the trigger (memory first, then game); host:
// the host's name for about p:<host> (an open order, or the host's words)
// memall (review-B2 하-4): the host's words lead too — a find of the first game name they hold (its Korean name), else of
// their first content word (not an @name, not a common word), after about p:<host> and the goal
const FIND_STOP = new Set(['어디', '어디야', '어디에', '뭐', '뭐야', '뭐해', '왜', '이제', '지금', '그거', '거기', '여기', '저기', '이거', '저거', '좀', '다시', '그럼', '그래', '다들', '모두', '우리', '나랑', '너', '너는', '있어', '없어', '했어', '해줘', '줘', '해', '할', '수', '있어?', '알아', '몰라']);
export function speechFind(utt, game = null) {
  const t = String(utt || '').replace(/@\S+/g, ' ').trim();
  if (!t) return '';
  // (review-merge 하-7: the most complete name of the sentence, as find does — "버섯 모자" is 버섯인간 모자)
  const ks = game ? [...sentenceNames(game, t, talkNames(game, t))] : [];
  const k = ks.sort((a, b) => (game.nodes[b]?.ko || '').length - (game.nodes[a]?.ko || '').length)[0] || null, n = k ? game.nodes[k] : null;
  if (n?.ko || n?.name) return n.ko || n.name;
  const w = t.split(/\s+/).map((x) => x.replace(/[?!.,~…]+$/g, '')).find((x) => x.length >= 2 && !FIND_STOP.has(x));
  return w || '';
}
// near-선택조회 (설계 4절, 검토 고칠 점 1·7, user decision 3): the code's own near names its sections (memgraph near show).
// A stop: by its reason — moving (MOVE_RE) → the ways around; else (no chest to put into, no station, …: all 19 stops of
// the 11-15 sample) → the chests and stations. A down: the downs, the fights and the avoided places where it fell. Gear:
// the stations and the chests (the scrap kept in them).
const SHOW_MOVE = ['blocked', 'dead_end', 'avoid', 'down'], SHOW_STORE = ['chest', 'station'], SHOW_DOWN = ['down', 'fight', 'avoid'], SHOW_GEAR = ['station', 'chest'];
const stopWhy = (r) => [r.why_ended, r.plan?.stopped?.why, evLines(r, 1)[0]].filter(Boolean).join(' ');
const stopShow = (r) => [...(MOVE_RE.test(stopWhy(r)) ? SHOW_MOVE : SHOW_STORE)];
// where it fell (lost_on_down's last fell_at, tile:x,y) — after getting up, here is the core
const fellAt = (r) => { const lost = Array.isArray(r.lost_on_down) ? r.lost_on_down[r.lost_on_down.length - 1] : null; return /^tile:-?\d+,-?\d+$/.test(String(lost?.fell_at || '')) ? lost.fell_at : ''; };
export function fallbackQueries(report, { host = '', speech = false, utt = '', game = null } = {}) {
  const r = report || {}, t = r.trigger, key = goalKeyOf(r), mq = [], kq = [];
  const add = (q) => { const k = JSON.stringify(q); if (![...mq, ...kq].some((x) => JSON.stringify(x) === k)) (q.q === 'game' ? kq : mq).push(q); };
  const openOrder = (Array.isArray(r.host_orders_open) && r.host_orders_open.some((o) => o && o.text)) || ['받음', '따름'].includes(r.host_order?.state);
  if (speech) { if (host) add({ q: 'about', target: `p:${host}` }); if (key) add({ q: 'goal', key }); const w = speechFind(utt, game); if (w) add({ q: 'find', text: w }); }
  else if (['goal_stalled', 'plan_step_failed', 'plan_step_unused'].includes(t)) { if (key) add({ q: 'goal', key }); add({ q: 'near', place: 'here', radius: 24, show: stopShow(r) }); }
  else if (t === 'back_up') { add({ q: 'near', place: fellAt(r) || 'here', radius: 32, show: [...SHOW_DOWN] }); add({ q: 'when', ago_min: [30, 0], kind: 'down' }); }
  else if (t === 'fight_end') { const e = enemyOf(Array.isArray(r.recent_fights) ? r.recent_fights[r.recent_fights.length - 1] : ''); if (e) add({ q: 'about', target: e }); if (key) add({ q: 'goal', key }); }
  else if (t === 'rare_find') add({ q: 'near', place: 'here', radius: 24, show: ['find'] });
  else if (t === 'gear_worn' || t === 'gear_broken') { const g = gearOf(r.gear_alert) || gearOf(r.me?.hand); if (g) { add({ q: 'goal', key: `g:craft:${g}` }); add({ q: 'game', op: 'how', target: g }); } add({ q: 'near', place: 'base', radius: 32, show: [...SHOW_GEAR] }); }
  else if (key) add({ q: 'goal', key });
  if (!speech && openOrder && host) add({ q: 'about', target: `p:${host}` });
  return [...mq.slice(0, MEM_MAX), ...kq.slice(0, K_MAX)];
}

// B2 code path (user decision 11-15 "(나)에 (다)를 더하는 걸로", after gate-sim): a report that is not the host's words
// gets no Celeris gate and no Opus call. Only the triggers where memory is likely to help (CODE_TRIGGERS: a stall, a
// failed or unused plan step, a replan, the return after a down) get the code's own queries (local, no network), injected
// under the same count caps; the others get nothing (the slimmed report, and the member's own recall).
// Why these and these queries (measure\gate-sim.md, gold\needgray): of the 116 non-speech calls of the 150-call gold,
// the ones a search would have served were all action_replan — s015 (the repair station's place, a worn pickaxe), s036
// (where TinOre comes from), s059 (how repair takes ScrapPart). Stalls, failed steps and downs are the user's examples
// and design 1-5. Queries, at most MEM_MAX memory + K_MAX game:
//   every one: goal g:<the current / stopped / last goal key> (the attempts of that goal and why they ended)
//   goal_stalled, plan_step_failed, plan_step_unused: the things named in the stop reason (about <item>), near here 16
//     when the reason is about moving (blocked, path, exit)
//   action_replan: game how <the goal's item> when the goal gathers or crafts something; about the repair station when the
//     hand or the gear is worn or broken
//   back_up: near <where it fell> 24, the enemy that downed it (about), when [30, 0] down (the goal only when room is left)
export const CODE_TRIGGERS = ['goal_stalled', 'plan_step_failed', 'plan_step_unused', 'action_replan', 'back_up'];
const MOVE_RE = /이동|경로|길이 막|길을|길이 없|출구|통로|막다른|도달|갈 수 없/;   // not the bare 막힘 ("실행기가 막힘으로 끝냄" is any stop)
const WORN_RE = /닳음|곧 부서짐|부서짐|부서진|broken/;
// the game objects named in a text (the internal names the report writes, CopperOre), known to the game graph, in order
function namedItems(text, game) {
  if (!game?.nodes) return [];
  const en = game._frontNames ||= (() => { const m = new Map(); for (const [k, n] of Object.entries(game.nodes)) if (k.startsWith('o:') && n?.name && !m.has(n.name)) m.set(n.name, k); return m; })();
  const out = [];
  for (const m of String(text || '').matchAll(/\b([A-Z][A-Za-z0-9]+)\b/g)) if (en.has(m[1]) && !out.includes(m[1])) out.push(m[1]);
  return out;
}
// the do and item of the goal the situation is about, from the same places as goalKeyOf
function goalStepOf(report) {
  const p = report?.plan || {};
  for (const st of [p.stopped?.at, p.now]) { const w = String(st || '').trim().split(/\s+/); if (/^[a-z_]+$/.test(w[0] || '')) return { do: w[0], item: /^[A-Z][A-Za-z0-9_]*$/.test(w[1] || '') ? w[1] : '' }; }
  const e = Array.isArray(report?.recent_ended) ? report.recent_ended[0] : null;
  return e?.do ? { do: e.do, item: e.item || '' } : { do: '', item: '' };
}
// the queries of the code path for one report ([] when the trigger is not one of `triggers`); game: the game graph
// (ctx.game) to keep only names it knows
export function codeQueries(report, { game = null, triggers = CODE_TRIGGERS } = {}) {
  const r = report || {}, t = r.trigger;
  if (!triggers.includes(t)) return [];
  const mq = [], kq = [];
  const add = (q) => { const k = JSON.stringify(q); if (![...mq, ...kq].some((x) => JSON.stringify(x) === k)) (q.q === 'game' ? kq : mq).push(q); };
  const key = goalKeyOf(r);
  if (key && t !== 'back_up') add({ q: 'goal', key });   // back_up: the down first, the goal last
  if (['goal_stalled', 'plan_step_failed', 'plan_step_unused'].includes(t)) {
    const why = [r.why_ended, r.plan?.stopped?.why, evLines(r, 1)[0]].filter(Boolean).join(' ');
    const step = goalStepOf(r);
    for (const it of namedItems(why, game)) if (it !== step.item) add({ q: 'about', target: it });
    if (MOVE_RE.test(why)) add({ q: 'near', place: 'here', radius: 16, show: [...SHOW_MOVE] });   // near-선택조회 4절
  } else if (t === 'action_replan') {
    const step = goalStepOf(r);
    if (step.item && ['gather', 'craft', 'smelt', 'cook'].includes(step.do)) add({ q: 'game', op: 'how', target: step.item });
    if (WORN_RE.test(String(r.me?.hand || '')) || r.gear_alert) add({ q: 'about', target: 'SalvageAndRepairStation' });
  } else if (t === 'back_up') {
    const lost = Array.isArray(r.lost_on_down) ? r.lost_on_down[r.lost_on_down.length - 1] : null;
    const fell = /^tile:-?\d+,-?\d+$/.test(String(lost?.fell_at || '')) ? lost.fell_at : '';
    add({ q: 'near', place: fell || 'here', radius: 24, show: [...SHOW_DOWN] });   // near-선택조회 4절 (+fight: 검토 고칠 점 7)
    const down = Array.isArray(r.recent_downs) ? r.recent_downs[r.recent_downs.length - 1] : '';
    const enemy = /적 ([A-Za-z][A-Za-z0-9_]*)의 공격/.exec(String(down || ''))?.[1];
    if (enemy) add({ q: 'about', target: enemy });
    add({ q: 'when', ago_min: [30, 0], kind: 'down' });
    if (key) add({ q: 'goal', key });
  }
  return [...mq.slice(0, MEM_MAX), ...kq.slice(0, K_MAX)];
}

const avg = (a) => a.reduce((s, x) => s + x, 0) / a.length;
const sdOf = (a) => { const m = avg(a); return Math.sqrt(avg(a.map((x) => (x - m) ** 2))); };
// n single gate answers → one: the mean of the ones that came back ({ ok, pPast, pGame, ps }), their spread, how many
export function gateMean(rs, n = rs.length) {
  const good = rs.filter((r) => r && r.ok && Number.isFinite(r.pPast) && Number.isFinite(r.pGame));
  const err = rs.find((r) => r && !r.ok)?.err || '';
  if (!good.length) return { ok: false, err: err || 'no answer', n, got: 0, pPast: 1, pGame: 1, ps: {} };
  const ps = {};
  for (const k of new Set(good.flatMap((r) => Object.keys(r.ps || {})))) { const v = good.map((r) => r.ps?.[k]).filter((x) => Number.isFinite(x)); if (v.length) ps[k] = +avg(v).toFixed(3); }
  return { ok: true, err: good.length < n ? err : '', n, got: good.length, pPast: avg(good.map((r) => r.pPast)), pGame: avg(good.map((r) => r.pGame)), sdPast: sdOf(good.map((r) => r.pPast)), sdGame: sdOf(good.map((r) => r.pGame)), ps };
}

let celerisKey;
// read once, then removed from process.env so the members' CLIs (spawned later from this process) never inherit it
export function celerisKeyOf() {
  if (celerisKey !== undefined) return celerisKey;
  let v = process.env.CELERIS_API_KEY || '';
  if (!v && process.platform === 'win32') { try { v = execFileSync('powershell.exe', ['-NoProfile', '-Command', "[Environment]::GetEnvironmentVariable('CELERIS_API_KEY','User')"], { encoding: 'utf8', windowsHide: true, timeout: 3000 }).trim(); } catch { v = ''; } }
  delete process.env.CELERIS_API_KEY;
  return (celerisKey = v);
}
// the gate's answers as numbers, or null when the shape is not the one asked for (review 1: treated as an error → need)
export function gateValues(j) {
  const answers = {}; for (const a of Array.isArray(j?.answers) ? j.answers : []) if (a && a.name) answers[a.name] = a;
  const probs = answers.kind?.probabilities;
  if (!Array.isArray(probs) || !probs.length) return null;
  const ps = {};
  for (const p of probs) { if (!p || typeof p.value !== 'string' || typeof p.probability !== 'number' || !Number.isFinite(p.probability)) return null; ps[p.value] = p.probability; }
  const game = answers.game?.probability;
  if (typeof ps.past !== 'number' || typeof game !== 'number' || !Number.isFinite(game)) return null;
  return { ps, pPast: ps.past, pGame: game };
}
const scrub = (s) => { s = String(s || ''); const k = celerisKey; return k ? s.split(k).join('[redacted]') : s; };

// one Decisions call: { input, questions } → { ok, pPast, pGame, ps, ms, err }; signal: the batch's abort (its time limit)
async function celerisGate({ input, questions }, { signal } = {}) {
  const t0 = Date.now();
  const k = celerisKeyOf();
  if (!k) return { ok: false, err: 'no CELERIS_API_KEY', ms: 0, pPast: 1, pGame: 1, ps: {} };
  let status = 0, j = null, err = '';
  try {
    const r = await fetch(CELERIS.url, { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + k }, body: JSON.stringify({ model: CELERIS.model, input, questions }), signal });
    status = r.status; const t = await r.text();
    try { j = JSON.parse(t); } catch { err = t.slice(0, 200); }
    if (status !== 200) err = j?.error?.message || err || `HTTP ${status}`;
  } catch (e) { err = e?.name === 'AbortError' ? 'timeout' : String(e?.message || e).slice(0, 200); }
  const gv = status === 200 && !err ? gateValues(j) : null;
  if (status === 200 && !err && !gv) err = 'shape';
  const ok = !!gv;
  return { ok, err: scrub(err), ms: Date.now() - t0, pPast: ok ? gv.pPast : 1, pGame: ok ? gv.pGame : 1, ps: gv?.ps || {} };
}

// ---------------------------------------------------------------- 2. the Opus first call (11-12 sim opus-k+names)
const OPUS_SYS_1111 = (name) => `너는 Core Keeper 게임 속 캐릭터 ${name}다. 호스트가 방금 너에게 한 말을 받았다.
이 말에 대답하거나 따르기 전에, 보고 밖에 저장된 ${name}의 기억에서 무엇을 찾아볼지 정한다. 지금은 찾을 것만 정한다. 대답이나 행동은 다음 차례에 검색 결과와 게임 보고를 함께 받아서 한다.
차례에 memory_index(목차)가 붙는다. ${name}가 이 월드에서 겪은 적·장소·동료의 요약이다. 적·장소·동료 칸은 상한 없이 모두 점수순으로 실린다. 목표 시도·물건·광석처럼 목차에 칸이 없는 기록은 아래 질의로 찾는다. ${name}가 본 게임 지식(제작대·레시피)의 요약과 [게임 물건 이름] 목록은 이 지시의 맨 끝에 있다.

답은 JSON 하나만 쓴다:
{"decision": "recall", "recall": [{"q": "about", "target": "o:3050"}], "why": "짧게"}
한 번에 질의 3개까지. 필요한 것은 한 번에 함께 묻는다. 검색은 이번 한 번뿐이다.
- {"q": "about", "target": "o:3050"} — about target: 목차의 키(o:3050, area:Larva, tile:-80,112, p:이름)나 이름 → 그 대상과 겪은 일
- 플레이어(p:이름이나 캐릭터 이름)의 about은 그 사람과 겪은 일을 칸으로 나눠 보여 준다: 부탁받은 일(그 사람이 실제로 한 말 → 세운 목표 → 결과), 주고받은 것, 함께 한 일, 나눈 말, 함께 싸움(이어진 싸움은 묶음)
- {"q": "goal", "key": "g:gather:CopperOre"} — goal key: g:gather:CopperOre 꼴 → 그 목표를 해 본 시도들(전 기간). before: n분 전보다 앞의 것만. 동사: gather·craft·smelt·store·take·give·drop·place·equip·unequip·hold·farm·cook·goto·home·maintain·explore·follow·recover_grave(뒤 셋은 물건 없음)
- {"q": "near", "place": "base", "radius": 32} — near place: here·base·core·tile:x,y(타일 좌표)·area:이름, radius 양의 정수 → 둘레의 쓰러짐·싸움·목표 결과·기억한 광석·제작대
- {"q": "when", "ago_min": [90, 30], "kind": "down"} — when ago_min: [90, 30] → 90분 전~30분 전 사건(kind로 거를 수 있음. kind는 near의 사건 칸 이름(down·fight·goal·talk·eat·area·heard)과 같다)
- {"q": "follow", "id": "e:12"} — follow id: e:번호·r:시도·o:·area:·tile: (rel: down|fight|goal 등) → 그 기록에 이어진 것
- {"q": "game", "op": "how", "target": "이름"} — game op: how(얻는 법)·uses(쓰임·효과·세트·업그레이드)·station(제작대 목록)·find(이름, 장착 칸·효과 낱말·세트: '반지', '근접 무기', '반지 치명', '세트'), target → ${name}가 본 범위의 게임 지식. target은 쉼표로 여럿
- {"q": "find", "text": "낱말"} — find text: 낱말 → 그 말이 든 기록
- 호스트가 함께 겪은 일을 물으면(예: "나랑 뭐 했지?", "우리 아까 뭐 했더라?") "나"·"우리"의 상대는 그 말을 한 사람이다. {"q": "about", "target": "<그 이름>"}으로 찾는다.
결과는 ${name} 자신의 기록과 본 게임 지식뿐이다.
인사·잡담이거나, 지금 상태·지금 보이는 것·지금 바로 할 짧은 행동만으로 되는 말이라 기억을 찾을 필요가 없으면 recall을 빈 목록으로 둔다: {"decision": "recall", "recall": [], "why": "짧게"}`;
const GAME_ADD = '필요하면 그 캐릭터가 본 범위의 게임 지식도 함께 꺼낸다. '
  + 'game: how 얻는 법·재료·만드는 곳, uses 쓰임·효과·몬스터 정보, station 그 제작대에서 만들 수 있는 것(레시피 목록), find 이름·장착 칸·효과 낱말·세트로 찾기(\'반지\', \'근접 무기\'), rule 게임 규칙(target은 낱말). target은 쉼표로 여럿. '
  + '물건을 만들어 달라는 말이면 그 물건의 how를, 여러 조각을 함께 말하면 그 조각들이나 그것들을 만드는 제작대의 station을, 장비 종류로 물으면 find를, 게임의 원리로 물으면 rule을 쓴다. '
  + "예: '나무 활 만들 수 있어?' → {\"q\":\"game\",\"op\":\"how\",\"target\":\"나무 활\"} / '요리 솥에서 뭐 만들어?' → {\"q\":\"game\",\"op\":\"station\",\"target\":\"요리 솥\"} / '바지 좋은 거 있어?' → {\"q\":\"game\",\"op\":\"find\",\"target\":\"바지\"} / '벽 부수는 적 있어?' → {\"q\":\"game\",\"op\":\"rule\",\"target\":\"벽\"}. "
  + `game 질의는 기억 질의와 따로 ${K_MAX}개까지 쓴다. 게임 지식이 필요 없으면 쓰지 않는다.`;
const PROMPT2 = 'game의 target은 [게임 물건 이름] 목록에 있는 이름(한국어나 영어)이나 o:키를 그대로 쓴다. 사람이 쓴 말이 목록 이름과 다르면 가장 가까운 목록 이름으로 바꿔 쓴다. station은 질의 하나에 제작대 하나만 쓴다. '
  + "무엇을 가리키는지 기억을 봐야 아는 말('아까 그거', '하던 거')이면 첫 고르기에서 기억을 찾고, 두 번째 고르기에서 그 물건의 game 질의를 쓴다."
  // F (2026-11-12): '앞서 건넸나' went to about p:<host> (7~22k chars, cut at the cap); g:give:<item> is ~4k (live7 records)
  + ' 앞서 건넸는지 확인할 때는 {"q":"about","target":"p:호스트"} 대신 goal 질의 {"q":"goal","key":"g:give:CopperSword"}를 쓴다(물건은 [게임 물건 이름]의 괄호 안 영어 이름).';
const GAME_LINE_END = 'target은 쉼표로 여럿\n';
// memcache (2026-11-12, user "캐시히트 가능한 부분을 최대한 늘리자"): the claude CLI caches the system prompt as one
// block; the turn changes every call and is written anew. So the system holds the instruction AND what changes only
// when the character's view of the game changes — the game-knowledge section of the memory index and the open names
// list (sorted by key: the same open set gives the same bytes whatever order known.json had). The turn holds what
// changes every call: the rest of the memory index (relative times, counts), the chat lines, the host's words.
// Measured in the 코어키퍼-AI-캐릭터 session folder, work/2026-11/2026-11-12-opus-cache/impl.md.
// B12 (D9, design-v3 3.5): time (memTime on: ctx.memTime) — the when line gets the t sentence (QUERY_HELP.t); off: as before
export const WHEN_1111 = '- {"q": "when", "ago_min"', WHEN_ALL = WHEN_1111;
export function opusSystem(name, { game = '', names = '', time = false } = {}) {
  const s = time ? withTimeHelp(OPUS_SYS_1111(name), WHEN_1111) : OPUS_SYS_1111(name);
  const i = s.indexOf(GAME_LINE_END);
  const base = s.slice(0, i + GAME_LINE_END.length) + `  ${GAME_ADD} ${PROMPT2}\n` + s.slice(i + GAME_LINE_END.length);
  return base + (game ? `\n\n[본 게임 지식 요약]\n${game}` : '') + (names ? `\n\n[게임 물건 이름] 이 캐릭터가 본 범위(이 밖의 것은 아직 모름)\n${names}` : '');
}
// B2 (design 1-3): ONE system for both turns — the host's words and the situation — so one cache serves both. The
// query lines name what B1a/B1b linked into the graph (memgraph 'current memory' rows of near / about / find, the plan
// decisions of goal, follow's names) and the B4 heard lines (about p:<speaker> / find; agreed with the B4 worker:
// no new q kind). GAME_ADD and PROMPT2 are the 11-12 sim's, unchanged; the game section and the names stay last.
const OPUS_SYS_ALL = (name) => `너는 Core Keeper 게임 속 캐릭터 ${name}다. 다음 행동을 정하기 전에, 보고 밖에 저장된 ${name}의 기억에서 무엇을 찾아볼지 정한다. 지금은 찾을 것만 정한다. 대답이나 행동은 다음 차례에 검색 결과와 게임 보고를 함께 받아서 한다.
차례는 두 가지다.
- 차례 끝 줄이 "<이름>(호스트): 말"이면 호스트가 방금 너에게 한 말을 받은 것이다. 이 말에 대답하거나 따르기 전에 찾을 것을 정한다.
- 차례에 [지금 상황]이 있고 끝 줄이 "계기: …"이면 호스트의 말 없이 다음 할 일을 정하는 차례다. 게임 보고에는 지금 상태와 짧은 최근분만 있고, 지난 기록(전에 해 본 목표와 막힌 까닭, 쓰러진 곳과 원인, 받은 부탁의 진행, 둔 곳·본 곳, 막혔던 길, 피할 곳)은 여기서 찾아야만 보인다. 지난 기록이 다음 할 일을 바꿀 수 있으면 찾는다.
차례에 memory_index(목차)가 붙는다. ${name}가 이 월드에서 겪은 적·장소·동료의 요약이다. 적·장소·동료 칸은 상한 없이 모두 점수순으로 실린다. 목표 시도·물건·상자·광석처럼 목차에 칸이 없는 기록은 아래 질의로 찾는다. ${name}가 본 게임 지식(제작대·레시피)의 요약과 [게임 물건 이름] 목록은 이 지시의 맨 끝에 있다.

답은 JSON 하나만 쓴다:
{"decision": "recall", "recall": [{"q": "about", "target": "o:3050"}], "why": "짧게"}
한 번에 질의 3개까지. 필요한 것은 한 번에 함께 묻는다. 검색은 이번 한 번뿐이다.
- {"q": "about", "target": "o:3050"} — about target: 목차의 키(o:3050, area:Larva, tile:-80,112, p:이름)나 이름 → 그 대상과 겪은 일. 결과 끝의 칸에 물건이면 그 물건이 든 상자 자리와 개수(안을 본 때의 내용), 광석·제작대면 기억한 자리와 마지막으로 본 때, 내 말·판단·문제 보고에 나온 것, 들은 말에 나온 것도 붙는다
- 플레이어(p:이름이나 캐릭터 이름)의 about은 그 사람과 겪은 일을 칸으로 나눠 보여 준다: 부탁받은 일(그 사람이 실제로 한 말 → 세운 목표 → 결과), 주고받은 것, 함께 한 일, 나눈 말, 함께 싸움(이어진 싸움은 묶음), 그리고 끝에 들은 말(그 사람이 다른 멤버에게나 모두에게 한 말, 호스트가 그 사람에게 한 말). 캐릭터 이름이나 멤버 id만 써도 된다
- {"q": "goal", "key": "g:gather:CopperOre"} — goal key: g:gather:CopperOre 꼴 → 그 목표를 해 본 시도들(전 기간)과 그 목표를 계획에 넣은 판단(시도가 없어도 나온다). before: n분 전보다 앞의 것만. 동사: gather·craft·smelt·store·take·give·drop·place·equip·unequip·hold·farm·cook·goto·home·maintain·explore·follow·recover_grave(뒤 셋은 물건 없음)
- {"q": "near", "place": "base", "radius": 32, "show": ["chest", "station"]} — near place: here·base·core·tile:x,y(타일 좌표)·area:이름, radius 양의 정수, show 볼 칸 → 그 둘레에서 show에 적은 칸만 나온다. 지금 기억 칸: chest(상자와 안을 본 때의 내용), station(제작대, 내가 놓은 것), ore(기억한 광석), find(본 희귀 자연 채집물 자리), water(가까운 물가), farm(밭), blocked(가 보고 막혔던 길), dead_end(막다른 길), avoid(피할 곳), visited(가 본 적이 있는지). 둘레의 사건 칸: down(쓰러짐), fight(싸움), goal(목표 결과), talk(그 자리에서 나눈 말·받은 지시), eat(먹음), area(지역 들어감), events(사건 전부), heard(그 자리에서 들은 말·채팅창 알림). 이번에 필요한 칸만 적는다. show를 빼면 모든 칸이 나온다(기지 둘레는 쌓인 사건만 1만 자가 넘는다)
- {"q": "when", "ago_min": [90, 30], "kind": "down"} — when ago_min: [90, 30] → 90분 전~30분 전 사건과 그 구간의 들은 말(kind로 거를 수 있음 — near의 사건 칸 이름과 같다. "kind": "heard"면 들은 말만, "notice"면 채팅창 알림만)
- {"q": "follow", "id": "e:12"} — follow id: e:번호·r:시도·h:들은 말·o:·area:·tile: (rel: down|fight|goal 등) → 그 기록에 이어진 것(판단이면 계획에 든 목표, 내 말이면 나온 물건, h:이면 그 한 줄의 말한 이·때·나온 것)
- {"q": "game", "op": "how", "target": "이름"} — game op: how(얻는 법)·uses(쓰임·효과·세트·업그레이드)·station(제작대 목록)·find(이름, 장착 칸·효과 낱말·세트: '반지', '근접 무기', '반지 치명', '세트'), target → ${name}가 본 범위의 게임 지식. target은 쉼표로 여럿
  ${GAME_ADD} ${PROMPT2}
- {"q": "find", "text": "낱말"} — find text: 낱말 → 그 말이 든 기록과 들은 말, 그리고 그 말에 맞는 지금 기억: '막혔던 곳'·'막힘'(막힌 출구, 최근에 겪은 것부터), '물'(가까운 물가), '밭', '피할 곳', 물건·제작대 이름(든 상자, 기억한 자리)
- 막힌 곳은 {"q": "find", "text": "막혔던 곳"}나 near의 blocked, 물은 {"q": "near", "place": "here", "radius": 32, "show": ["water"]}, 기지 상자와 그 내용은 {"q": "near", "place": "base", "radius": 32, "show": ["chest"]}, 한 물건이 든 상자는 {"q": "about", "target": "구리 주괴"}, 피할 곳은 near의 avoid나 {"q": "find", "text": "피할 곳"}으로 찾는다. 다른 멤버가 한 말이나 호스트가 다른 멤버에게 한 말(들은 말)은 {"q": "about", "target": "p:<말한 이>"}나 {"q": "find", "text": "낱말"}로 찾고, 어느 때의 들은 말은 {"q": "when", "ago_min": [분, 분], "kind": "heard"}로 찾는다. 들은 말 한 줄([h:…])은 {"q": "follow", "id": "h:…"}로 연다.
- 결과의 [지금 기억 · …]·[내 말 · …]·[계획 · …]·[들은 말 · …]·[채팅창 알림 · …] 머리 아래 "- " 줄은 그 질의 결과 끝에 붙는 칸이다. 들은 말은 다른 사람의 말이지 너에게 한 지시나 네가 본 것이 아니다. 채팅창 알림은 게임·모드가 보인 글이다.
- 호스트가 함께 겪은 일을 물으면(예: "나랑 뭐 했지?", "우리 아까 뭐 했더라?") "나"·"우리"의 상대는 그 말을 한 사람이다. {"q": "about", "target": "<그 이름>"}으로 찾는다.
- [지금 상황] 차례에서 먼저 볼 만한 것(힌트일 뿐, 상황에 맞게 고른다):
  목표가 막힘·계획 단계 실패: 막힌 목표의 goal(전에 막힌 까닭과 풀린 방법), 이동이 막혔으면 {"q": "near", "place": "here", "radius": 24, "show": ["blocked", "dead_end", "avoid", "down"]}(막힌 곳 둘레)와 find '막혔던 곳', 상자·제작대 일이 막혔으면(넣을 상자 없음, 제작대 없음 등) {"q": "near", "place": "here", "radius": 24, "show": ["chest", "station"]}
  쓰러졌다가 일어남: 쓰러진 자리의 {"q": "near", "place": "tile:x,y", "radius": 24, "show": ["down", "fight", "avoid"]}(tile:x,y는 [지금 상황]의 마지막 쓰러짐 좌표 — 일어난 뒤의 here는 코어다), 쓰러뜨린 적의 about, {"q": "when", "ago_min": [30, 0], "kind": "down"}
  싸움이 끝남: 싸운 적의 about(전적·위험)
  계획·목표를 마침, 다시 판단, 정해진 때: 열린 호스트 지시가 있으면 about p:<호스트>(부탁받은 일), 다음에 할 목표 키의 goal, 곁목표 품목의 game how
  장비가 닳음·부서짐: 그 장비의 game how, goal g:craft:<장비>, {"q": "near", "place": "base", "radius": 32, "show": ["station", "chest"]}(제작대, 상자에 둔 고철)
  가공이 다 됨: 대개 필요한 사실이 보고에 있다
결과는 ${name} 자신의 기록, 들은 말, 본 게임 지식뿐이다.
호스트의 말이 인사·잡담이거나, 지금 상태·지금 보이는 것·지금 바로 할 짧은 행동만으로 되는 말이라 기억을 찾을 필요가 없으면 recall을 빈 목록으로 둔다: {"decision": "recall", "recall": [], "why": "짧게"}
[지금 상황] 차례에서는 하던 계획을 그대로 이어 가면 되고 필요한 사실이 [지금 상황]에 다 있을 때만 recall을 빈 목록으로 둔다.`;
export function opusSystemAll(name, { game = '', names = '', time = false } = {}) {
  return (time ? withTimeHelp(OPUS_SYS_ALL(name), WHEN_ALL) : OPUS_SYS_ALL(name)) + (game ? `\n\n[본 게임 지식 요약]\n${game}` : '') + (names ? `\n\n[게임 물건 이름] 이 캐릭터가 본 범위(이 밖의 것은 아직 모름)\n${names}` : '');
}
// B2: the situation turn (design 1-3): the index without its game section, [지금 상황], the last chat lines, the trigger last
function situationParts(ctx, name, report, { chat = [] } = {}) {
  const { mem, game } = splitIndex(memoryIndex(ctx));
  const system = opusSystemAll(name, { game, names: nameList(ctx), ...(ctx.memTime === true ? { time: true } : {}) });
  const turn = mem + `\n\n[지금 상황]\n${situationState(report)}` + (chat.length ? `\n\n[바로 앞 대화] 오래된 것부터\n${chat.join('\n')}` : '') + `\n\n계기: ${triggerKo(report?.trigger)}. 다음 할 일을 정하기 전에 무엇을 찾아볼지 정한다.`;
  return { system, turn };
}
// the memory index split at its game-knowledge section (it depends only on the view): { mem, game }. Review 1 F4: this
// leans on memgraph memoryIndex pushing '게임 지식' as its LAST section (every row starts with a space, so no row equals
// the head) — a section added after it would silently go to the system; front.test.mjs checks the split.
const GAME_SEC = '\n게임 지식\n';
export function splitIndex(text) {
  const i = text.lastIndexOf(GAME_SEC);
  return i < 0 ? { mem: text, game: '' } : { mem: text.slice(0, i), game: text.slice(i + GAME_SEC.length) };
}
// o:keys by number (then text)
const byKey = (a, b) => (+a.slice(2) || 0) - (+b.slice(2) || 0) || (a < b ? -1 : a > b ? 1 : 0);
export function nameList(ctx) {
  const g = ctx.game, view = ctx.view, out = [];
  if (!g || !view) return '';
  for (const k of [...view.open].sort(byKey)) {
    const n = g.nodes[k];
    if (!k.startsWith('o:') || !n || k === 'o:6000' || n.type === 'PlayerType') continue;
    out.push(`${k} ${kg.nameOf(g, k)}${n.en ? ` / ${n.en}` : ''}${view.stations?.has(k) ? ' (제작대)' : ''}`);
  }
  return out.join('\n');
}
// the call's two parts (memcache): system = instruction + the index's game section + names; turn = the memory index
// without its game section + the chat lines before the utterance when on + "<host>(호스트): utt"
// all (B2, memFrontAll on): the one system of both turns; the turn stays the same bytes
function opusParts(ctx, name, utt, { chat = [], all = false } = {}) {
  const host = ctx.store.meta().hostName || '호스트';
  const { mem, game } = splitIndex(memoryIndex(ctx));
  const system = (all ? opusSystemAll : opusSystem)(name, { game, names: nameList(ctx), ...(ctx.memTime === true ? { time: true } : {}) });
  const turn = mem + (chat.length ? `\n\n[바로 앞 대화] 오래된 것부터\n${chat.join('\n')}` : '') + `\n\n${host}(호스트): ${utt}`;
  return { system, turn };
}
// Standalone callers also pass index-only replay contexts.
const replaySituationParts = (ctx, ...args) => situationParts(withMemoryStore(ctx), ...args);
const replayOpusParts = (ctx, ...args) => opusParts(withMemoryStore(ctx), ...args);
export { replaySituationParts as situationParts, replayOpusParts as opusParts };
export function opusTurn(ctx, utt, opt = {}) { return replayOpusParts(ctx, '', utt, opt).turn; }
export const sysHash = (s) => crypto.createHash('sha1').update(s).digest('hex').slice(0, 8);
export { firstJson } from './recall-loop.mjs';
// C: every top-level JSON object in the text, in order (```json fences dropped; text between them skipped)
export function allJson(text) {
  const t = String(text || '').replace(/```(?:json)?/g, '');
  const out = [];
  let i = t.indexOf('{');
  while (i >= 0) {
    let depth = 0, inStr = false, esc = false, end = -1;
    for (let k = i; k < t.length; k++) {
      const c = t[k];
      if (inStr) { if (esc) esc = false; else if (c === '\\') esc = true; else if (c === '"') inStr = false; continue; }
      if (c === '"') inStr = true;
      else if (c === '{') depth++;
      else if (c === '}' && --depth === 0) { end = k; break; }
    }
    if (end < 0) break;
    try { const o = JSON.parse(t.slice(i, end + 1)); if (o && typeof o === 'object' && !Array.isArray(o)) out.push(o); } catch { /* not JSON: go on after it */ }
    i = t.indexOf('{', end + 1);
  }
  return out;
}
const isQuery = (q) => q && typeof q === 'object' && !Array.isArray(q) && typeof q.q === 'string';
// review 1 F1: only the fields that hold queries — recall, the game lists (game, knowledge, game_queries: an item with
// op and no q is a game query) and, only when no object of the answer has recall, the memory lists (memory, mem,
// queries) and an object that is itself a query. Any other list ("rejected", "considered", …) and an example inside
// the prose after an answer with recall are not queries.
const GAME_KEY = /^(game|knowledge|game_?quer(?:y|ies))$/i, MEM_KEY = /^(memory|mem|memory_?quer(?:y|ies)|queries)$/i;
function queriesOf(o, withRecall) {
  if (!withRecall) { if (isQuery(o)) return { found: true, list: [o] }; }
  else if (!Array.isArray(o.recall)) return { found: false, list: [] };
  let found = false; const list = [];
  for (const [k, v] of Object.entries(o)) {
    if (!Array.isArray(v)) continue;
    const game = GAME_KEY.test(k);
    if (k !== 'recall' && !game && (withRecall || !MEM_KEY.test(k))) continue;
    const qs = v.map((q) => isQuery(q) ? q : game && q && typeof q === 'object' && !Array.isArray(q) && typeof q.op === 'string' ? { q: 'game', ...q } : null).filter(Boolean);
    if (k === 'recall') { found = true; list.unshift(...qs); } else if (qs.length) { found = true; list.push(...qs); }
  }
  return { found, list };
}
// {"recall":[...]} (or several objects, or lists under other fields) → memory queries (first MEM_MAX) and game queries
// (first K_MAX), repeats dropped; null when no object has recall or a query list. answer: one object or a list of them
export function splitQueries(answer) {
  const objs = (Array.isArray(answer) ? answer : [answer]).filter((o) => o && typeof o === 'object' && !Array.isArray(o));
  let found = false; const seen = new Set(), list = [];
  const withRecall = objs.some((o) => Array.isArray(o.recall));
  for (const o of objs) {
    const r = queriesOf(o, withRecall); found ||= r.found;
    for (const q of r.list) { const k = JSON.stringify(q); if (!seen.has(k)) { seen.add(k); list.push(q); } }
  }
  if (!found) return null;
  return { mq: list.filter((q) => q.q !== 'game').slice(0, MEM_MAX), kq: list.filter((q) => q.q === 'game').slice(0, K_MAX), all: list.length };
}

// a counting gate: at most `max` at once; acquire(ms) gives up after ms (resolves false). max: a number, or (B2) a
// function read at every acquire and release (OPUS.MAX_ALL while memFrontAll is on)
export function slots(max) {
  let used = 0; const wait = [];
  const cap = typeof max === 'function' ? max : () => max;
  return {
    get used() { return used; },
    acquire(ms) {
      if (used < cap()) { used++; return Promise.resolve(true); }
      return new Promise((resolve) => {
        const w = { resolve, timer: setTimeout(() => { const i = wait.indexOf(w); if (i >= 0) wait.splice(i, 1); resolve(false); }, Math.max(0, ms)) };
        wait.push(w);
      });
    },
    release() { const w = used <= cap() ? wait.shift() : null; if (w) { clearTimeout(w.timer); w.resolve(true); } else used = Math.max(0, used - 1); },
  };
}

export function claudeBinOf() {
  const c = [process.env.CLAUDE_BIN, path.join(os.homedir(), '.local', 'bin', process.platform === 'win32' ? 'claude.exe' : 'claude')].find((f) => f && fs.existsSync(f));
  return c || null;
}
const WORK = path.join(os.tmpdir(), 'ai-bridge-front', String(process.pid));
// claude CLI once (model / effort: the Opus call's unless given — role-check.mjs gives its own). Review 1: the stdin pipe and the taskkill child have 'error' listeners (a turn over the pipe's
// buffer while claude.exe has already ended threw EPIPE and killed the bridge); the call resolves once, at the latest
// HARD_EXTRA_MS after its limit even when 'close' never comes, so the slot is always handed back.
export function claudeCall(bin, system, turn, timeoutMs, { model = OPUS.MODEL, effort = OPUS.EFFORT } = {}) {
  fs.mkdirSync(WORK, { recursive: true });
  const sysFile = path.join(WORK, `system-${Math.random().toString(36).slice(2)}.md`);
  fs.writeFileSync(sysFile, system);
  const args = ['-p', '--model', model, '--tools', '', '--strict-mcp-config', '--no-session-persistence',
    '--setting-sources', '', '--system-prompt-file', sysFile, '--effort', effort, '--output-format', 'json'];
  const env = { ...process.env };
  for (const k of ['ANTHROPIC_API_KEY', 'OPENAI_API_KEY', 'GEMINI_API_KEY', 'GOOGLE_API_KEY', 'XAI_API_KEY', 'CELERIS_API_KEY']) delete env[k];
  return new Promise((resolve) => {
    const t0 = Date.now();
    let done = false, timer = null, hard = null;
    const finish = (o) => { if (done) return; done = true; clearTimeout(timer); clearTimeout(hard); try { fs.rmSync(sysFile, { force: true }); } catch { /* */ } resolve({ ms: Date.now() - t0, usage: null, ...o }); };
    let child;
    try { child = spawn(bin, args, { cwd: WORK, env, windowsHide: true, stdio: ['pipe', 'pipe', 'pipe'] }); } catch (e) { finish({ ok: false, text: '', err: `spawn ${e.message}` }); return; }
    let out = '', errText = '', timedOut = false;
    const kill = () => {
      try {
        if (process.platform === 'win32') { const k = spawn('taskkill', ['/pid', String(child.pid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' }); k.on('error', () => { /* never throws */ }); }
        else child.kill();
      } catch { /* */ }
    };
    timer = setTimeout(() => { timedOut = true; kill(); }, timeoutMs);
    hard = setTimeout(() => { kill(); finish({ ok: false, text: '', err: 'timeout (no close)' }); }, timeoutMs + OPUS.HARD_EXTRA_MS);
    child.stdout.on('data', (d) => { out += d; });
    child.stderr.on('data', (d) => { errText += d; });
    child.stdin.on('error', () => { /* the child ended before it read the turn: 'close' reports it */ });
    child.stdout.on('error', () => { /* */ });
    child.stderr.on('error', () => { /* */ });
    child.on('error', (e) => finish({ ok: false, text: '', err: `spawn ${e.message}` }));
    child.on('close', (code) => {
      let j = null; try { j = JSON.parse(out); } catch { /* */ }
      const text = j?.type === 'result' && !j.is_error ? String(j.result ?? '') : '';
      const err = timedOut ? 'timeout' : code !== 0 || !text.trim() ? `exit=${code} ${String(j?.result ?? j?.subtype ?? errText).slice(0, 200)}` : '';
      const u = j?.usage || {}; const n = (x) => Number(x) || 0;
      const usage = j ? { in: n(u.input_tokens), cache_read: n(u.cache_read_input_tokens), cache_write: n(u.cache_creation_input_tokens), out: n(u.output_tokens), cost_usd: typeof j.total_cost_usd === 'number' ? j.total_cost_usd : undefined, api_ms: n(j.duration_api_ms) } : null;
      finish({ ok: !err, text, err, usage });
    });
    try { child.stdin.end(turn); } catch { /* the 'error' listener and 'close' report it */ }
  });
}

// ---------------------------------------------------------------- 3. the block for the turn
// parts of a runQueries text: the head line(s) before "(1) {", then one part per query
export function splitParts(text) {
  const idx = []; const re = /^\(\d+\) \{/gm; let m;
  while ((m = re.exec(text))) idx.push(m.index);
  if (!idx.length) return { head: text, parts: [] };
  return { head: text.slice(0, idx[0]).replace(/\n+$/, ''), parts: idx.map((s, i) => text.slice(s, i + 1 < idx.length ? idx[i + 1] : undefined).replace(/\n+$/, '')) };
}
const markText = (dropped, recallOk, tail) => `  …(줄임: ${tail ? '앞쪽(오래된) ' : ''}${dropped}자 생략${recallOk ? ', 더 보려면 recall로 이 질의를 다시' : ''})`;
// B2 count cap (user 11-15 "최근 정보는 일정 숫자까지만 상한을 둬서 주입하자"): while memFrontAll is on, a query part keeps
// at most COUNT_N[kind] entries per section instead of the character cut. An entry is a "[e:…]" or "- …" line with its
// indented continuation lines ("  · 싸움 3번…" under a goal attempt); a section is a run of entries between other lines
// (a "[부탁받은 일 8]" head, a summary line). memgraph's order is kept: about / near / find / goal / follow list the
// newest (near: the downs first) on top → the first N; when lists in time order → the last N. The dropped ones become
// one line "(그 밖 K개 …)". Not counted (memgraph caps them already, so no double cap): the '[지금 기억 …]' section of
// find and about, a section whose head says "최근 n개" (B1b: own words 5, plan decisions 3), memgraph's own overflow
// lines ("- 외 91곳", "- (그 밖 6개 …)"), and game parts. The defaults come from the 11-15 real results (impl-B2.md).
// aboutdup (2026-11-18): about's attempt line "[r:…] …" (an attempt aimed at the thing whose end event is not among the
// event lines) is an entry too, counted with the event lines above it. It was read as a section head before, so none was
// counted (11-15 about o:1001: 65 passed whole). No other query starts a line with "[r:" (goal's are "- …").
export const COUNT_N = { about: 20, near: 100, when: 100, find: 30, goal: 10, follow: 10 };
// 기억 SQLite B12 U2-a (design-v3 3.5; v1 11.5): while memTime is on, a counted about / find section over its COUNT_N keeps
// its top `top` entries (score order) and then spreads the rest of its room over `bins` equal slices of the real-time range
// of the others (each slice's best first, round by round), entries without a time only with room left; kept in their own
// order, and the "(그 밖 K개는 줄임 …)" line says the range of what was left out ("빠진 때 11/14 20:05~3시간 전", "시각 모름
// M개"). The times are the lines' own (memrender tagUnix — the head of an event line, the end of an attempt line — by the decision's now). The B1 sections are not counted
// (as before), so only the event / attempt lines ([e: / [r:) are spread. cutPart stays the safety net. config memTimeCut
// {top, bins}; memTime off: never used, the first-N rule as before.
export const MEM_TIME_CUT = { top: 3, bins: 4 };
const SPAN_SHOW = 4;
export function spreadKeep(run, m, { top = MEM_TIME_CUT.top, bins = MEM_TIME_CUT.bins, now = Date.now() } = {}) {
  const tOf = run.map((e) => tagUnix(e[0], now)), sel = new Set();
  for (let i = 0; i < Math.min(top, m, run.length); i++) sel.add(i);
  const rest = run.map((_, i) => i).filter((i) => !sel.has(i)), timed = rest.filter((i) => tOf[i] != null);
  if (timed.length && sel.size < m) {
    let lo = Infinity, hi = -Infinity;
    for (const i of timed) { if (tOf[i] < lo) lo = tOf[i]; if (tOf[i] > hi) hi = tOf[i]; }
    const B = Array.from({ length: bins }, () => []), w = (hi - lo) / bins;
    for (const i of timed) B[w > 0 ? Math.min(bins - 1, Math.floor((tOf[i] - lo) / w)) : 0].push(i);
    for (let r = 0; sel.size < m; r++) { let any = false; for (const b of B) { if (sel.size >= m) break; if (r < b.length) { sel.add(b[r]); any = true; } } if (!any) break; }
  }
  for (const i of rest) { if (sel.size >= m) break; if (tOf[i] == null) sel.add(i); }
  const gone = run.map((_, i) => i).filter((i) => !sel.has(i)), gt = gone.map((i) => tOf[i]).filter((t) => t != null), unk = gone.length - gt.length;
  // the left-out times as spans that hold no kept line (review-7 사2): sorted by time, a kept line between two left-out ones
  // starts a new span; at most SPAN_SHOW spans named, the rest counted
  const kt = [...sel].map((i) => tOf[i]).filter((t) => t != null), gs = [...gt].sort((x, y) => x - y), spans = [];
  for (const t of gs) { const s = spans.at(-1); if (s && !kt.some((k) => k > s.b && k < t)) s.b = t; else spans.push({ a: t, b: t }); }
  const one = (s) => `${clockRel(s.a, now)}${s.b > s.a && clockRel(s.b, now) !== clockRel(s.a, now) ? `~${clockRel(s.b, now)}` : ''}`;   // 기억고침묶음 1: the lines' own form
  const range = spans.length ? `빠진 때 ${spans.slice(0, SPAN_SHOW).map(one).join(', ')}${spans.length > SPAN_SHOW ? ` 외 ${spans.length - SPAN_SHOW}구간` : ''}` : '';
  const note = range || unk ? ` — ${[range, unk ? `시각 모름 ${unk}개` : ''].filter(Boolean).join(', ')}` : '';
  return { kept: run.filter((_, i) => sel.has(i)), k: gone.length, note };
}
const ENTRY_RE = /^(\[e:\d+\]|\[r:[^\]\s]+\] |- )/, OWN_OVER_RE = /^- (외 |\(그 밖)/, CONT_RE = /^\s+\S/;
// memall (review-B2 중-2): one entry over ENTRY_MAX chars (an "부탁받은 일" row of a long-open host order: its state chain
// and every goal set under it, up to 4.9k) keeps its start and its end (the row ends with its event ids "· 사건 e:…"), the
// middle cut with the ids it held (e:, r:, g:) named so it can be followed. Counted entries only (the B1 / B4 sections are
// memgraph's, capped there). MEM_FRONT_ENTRY_MAX / memFrontEntryMax; 0 / off: none.
export const ENTRY_MAX = 1500;
const ENTRY_HEAD = 900, ENTRY_TAIL = 300, ID_RE = /\b(?:e:\d+|r:[\w.:-]+|g:[\w:.-]+)/g;
export function capEntry(e, max = ENTRY_MAX, recallOk = true) {
  const t = e.join('\n');
  if (!Number.isFinite(max) || t.length <= max) return { e, cut: 0 };
  // review-merge 하-2: cut at a token boundary (a space, "," ";" "→" "·"), never inside an id (e:12345 → e:12 would
  // name another event): the head ends before its last boundary, the tail starts after its first one
  const h0 = Math.min(ENTRY_HEAD, Math.floor(max * 0.6)), t0 = t.length - Math.min(ENTRY_TAIL, Math.floor(max * 0.2));
  const BND = /[\s,;→·]/;
  let head = h0; while (head > h0 - 120 && head > 0 && !BND.test(t[head - 1])) head--; if (!BND.test(t[head - 1] || ' ')) head = h0;
  let tl = t0; while (tl < t0 + 120 && tl < t.length && !BND.test(t[tl - 1])) tl++; if (!BND.test(t[tl - 1] || ' ')) tl = t0;
  const tail = t.length - tl;
  const mid = t.slice(head, t.length - tail), ids = [...new Set(mid.match(ID_RE) || [])];
  const named = ids.length ? `, 그 안의 ${ids.slice(0, 12).join(',')}${ids.length > 12 ? ` 외 ${ids.length - 12}개` : ''}` : '';
  return { e: (t.slice(0, head) + ` …(이 항목 ${mid.length}자 줄임${named}${recallOk ? ' — follow나 recall로 봄' : ''})… ` + t.slice(t.length - tail)).split('\n'), cut: mid.length };
}
// find (review-B2 하-1): its event lines are what it saw (관찰), then what it said (전에 한 말) — two parts of one run, each
// ranked by score; counted apart so a wide word keeps both: its own words at least floor(n/3) when there are that many
const FIND_HEAD_RE = /^'.*': 관찰 (\d+), 전에 한 말 (\d+)$/;
// time (B12 U2-a): {top, bins, now} while memTime is on — about / find spread their kept entries over time (spreadKeep);
// null (memTime off, every other caller): the first m, byte for byte as before
export function capEntries(part, kind, n, recallOk = true, entryMax = ENTRY_MAX, time = null) {
  if (!Number.isFinite(n) || n < 0 || kind === 'game') return { text: part, dropped: 0, sections: 0 };
  const lines = part.split('\n'), out = [];
  let dropped = 0, sections = 0, exempt = false, i = 0, findObs = null, cutChars = 0;
  const more = recallOk ? ' — 더 보려면 recall로 이 질의를 다시' : '';
  const spread = !!time && (kind === 'about' || kind === 'find');
  const keep = (run, m, last = false) => {   // the first m entries (last: and the run's last one, goal's first attempt)
    if (run.length <= m) { for (const e of run) out.push(...e); return; }
    // (review-merge 하-1: last kept at m + 1 too — the first attempt is the run's last, one more than the cap)
    if (last && run.length === m + 1) { for (const e of run) out.push(...e); return; }
    // review-7 중3: the event / attempt lines only ([e: · [r:, as design-v3 3.5) — p: about's "- " rows keep the first m
    if (spread && /^\[(e|r):/.test(run[0]?.[0] || '')) { const s = spreadKeep(run, m, time); sections++; dropped += s.k; for (const e of s.kept) out.push(...e); out.push(`(그 밖 ${s.k}개는 줄임${s.note}${more})`); return; }
    const k = run.length - m - (last ? 1 : 0);
    sections++; dropped += k;
    for (const e of run.slice(0, m)) out.push(...e);
    out.push(`(그 밖 ${k}개는 줄임${more})`);
    if (last) out.push(...run[run.length - 1]);
  };
  while (i < lines.length) {
    const l = lines[i];
    if (kind === 'find' && findObs == null) { const m = FIND_HEAD_RE.exec(l); if (m) findObs = +m[1]; }
    if (!ENTRY_RE.test(l) || OWN_OVER_RE.test(l)) {
      // a section head. memall: a B1 / B4 section (memgraph B1_HEAD: 지금 기억 · 내 말 · 계획 · 들은 말 · 채팅창 알림) is its own
      // section and never counted here — memgraph caps each one already (its header says what it left out), and the plan
      // goals of one decision (follow e:, up to 14) are one list (review-B1 반영 확인 3)
      if (/^\[(?!e:)/.test(l)) exempt = B1_HEAD.test(l) || /^\[지금 기억/.test(l) || /최근 \d+개/.test(l);
      out.push(l); i++; continue;
    }
    if (l.startsWith('[e:') || l.startsWith('[r:')) exempt = false;   // event (and attempt) lines after a '[지금 기억]' block (find) are counted again
    const run = [];   // one section: its entries, each with its continuation lines
    while (i < lines.length && ENTRY_RE.test(lines[i]) && !OWN_OVER_RE.test(lines[i])) {
      const e = [lines[i++]];
      while (i < lines.length && CONT_RE.test(lines[i]) && !ENTRY_RE.test(lines[i])) e.push(lines[i++]);
      run.push(e);
    }
    if (exempt) { for (const e of run) out.push(...e); continue; }
    for (let j = 0; j < run.length; j++) { const c = capEntry(run[j], entryMax, recallOk); run[j] = c.e; cutChars += c.cut; }
    if (kind === 'find' && findObs != null && run[0]?.[0].startsWith('[e:')) {
      // the first event run of find: 관찰 (the first findObs entries), then 전에 한 말
      const obs = run.slice(0, findObs), said = run.slice(findObs), sKeep = Math.min(said.length, Math.max(Math.floor(n / 3), n - obs.length));
      keep(obs, n - sKeep); keep(said, sKeep); findObs = -1; continue;
    }
    if (run.length <= n) { for (const e of run) out.push(...e); continue; }
    if (kind === 'when') { const k = run.length - n; sections++; dropped += k; out.push(`(앞쪽 그 밖 ${k}개는 줄임${more})`); for (const e of run.slice(-n)) out.push(...e); }
    else keep(run, n, kind === 'goal');   // goal (review-B2 하-3): the first attempt (the run's last, with its inside) stays
  }
  return { text: out.join('\n'), dropped, sections, entry_cut: cutChars };
}
// one part cut to at most `share` chars. when (oldest first): the query line and its summary line, then the newest
// lines that fit; the others (about, find, …): the first lines that fit. The mark is always inside the share.
export function cutPart(p, share, kind, recallOk = true) {
  if (p.length <= share) return { text: p, dropped: 0 };
  const lines = p.split('\n');
  const tail = kind === 'when';
  const headN = tail ? Math.min(2, lines.length) : 0;
  const keepHead = lines.slice(0, headN), rest = lines.slice(headN);
  const budget = share - MARK_RESERVE;
  let len = keepHead.reduce((a, l) => a + l.length + 1, 0);
  const kept = [];
  if (tail) { for (let i = rest.length - 1; i >= 0; i--) { if (len + rest[i].length + 1 > budget) break; kept.unshift(rest[i]); len += rest[i].length + 1; } }
  else { for (const l of rest) { if (len + l.length + 1 > budget) break; kept.push(l); len += l.length + 1; } }
  const dropped = Math.max(0, p.length - len);
  const mark = markText(dropped, recallOk, tail);
  let text = tail ? [...keepHead, mark, ...kept].join('\n') : [...keepHead, ...kept, mark].join('\n');
  if (text.length > share) text = text.slice(0, Math.max(0, share));   // only when even the kept head is over the share
  return { text, dropped };
}
// every part gets an even share of what is left (small parts first, whole); the result is at most `max` chars
export function capParts(head, parts, max = INJECT_MAX, kinds = [], recallOk = true) {
  const total = head.length + parts.reduce((a, p) => a + p.length + 1, 0);
  if (total <= max) return { text: [head, ...parts].join('\n'), cut: 0 };
  const h = head.length > max ? head.slice(0, max) : head;
  let room = Math.max(0, max - h.length), cut = 0;
  const sorted = parts.map((p, i) => ({ p, i })).sort((a, b) => a.p.length - b.p.length);
  const out = new Array(parts.length);
  sorted.forEach(({ p, i }, k) => {
    const share = Math.floor(room / (sorted.length - k)) - 1;   // -1: the line break before it
    if (share <= 0) { out[i] = ''; cut += p.length; return; }
    const c = cutPart(p, share, kinds[i], recallOk);
    out[i] = c.text; cut += c.dropped; room -= c.text.length + 1;
  });
  const text = [h, ...out.filter((x) => x !== '')].join('\n');
  return { text: text.length > max ? text.slice(0, max) : text, cut };
}
// B2 opt: situation (the trigger in Korean: the block is about the next decision, not the host's words), fallback (the
// code's default queries after an Opus failure). Without opt: the bytes of before.
export function blockOf(queries, text, recallOk = true, { situation = '', fallback = false, code = false } = {}) {
  let qs = queries.map((q) => JSON.stringify(q)).join(' ');
  if (qs.length > QUERY_HEAD_MAX) qs = qs.slice(0, QUERY_HEAD_MAX - 1) + '…';
  const more = recallOk ? ' 모자라면 recall로 더 찾는다.' : '';
  if (!situation && !fallback && !code) return `[미리 찾은 기억·게임 지식] 호스트의 방금 말에 맞춰 코드가 먼저 찾아 둔 것이다(질의: ${qs}). 이 말과 관계없으면 쓰지 않는다.${more}\n${text}`;
  const what = situation ? `지금 상황(계기: ${situation})` : '호스트의 방금 말';
  const how = code ? `코드가 계기에 따라 정한 기본 검색이다(질의: ${qs})` : fallback ? `코드가 고른 기본 검색이다(질의 고르기가 실패해 계기에 따라 정한 질의: ${qs})` : `코드가 먼저 찾아 둔 것이다(질의: ${qs})`;
  return `[미리 찾은 기억·게임 지식] ${what}에 맞춰 ${how}. ${situation ? '다음 할 일과' : '이 말과'} 관계없으면 쓰지 않는다.${more}\n${text}`;
}

// ---------------------------------------------------------------- the front, one per bridge
// readKey: read CELERIS_API_KEY now (and take it out of process.env) — off in tests that pass their own gate
// members: { id: { name } } (bridge MEMBERS) for E's mention rule. gate (tests): one Decisions call,
// ({ input, questions }, { signal }) → { ok, pPast, pGame, ps, ms, err }; the front makes N of them
export function createFront({ cfg = {}, logsDir, env = process.env, gate = null, call = null, now = Date.now, readKey = !gate, members = DEFAULT_MEMBERS }) {
  const mark = (f) => !!logsDir && fs.existsSync(path.join(logsDir, f));
  // B2: every upper-LLM call (MEM_FRONT_ALL=0 wins over config memFrontAll:true; the file turns it off without a restart)
  const allOn = () => env.MEM_FRONT_ALL !== '0' && (env.MEM_FRONT_ALL === '1' || cfg.memFrontAll === true) && !mark('mem-front-all.off');
  // B2 on the host's words alone (user 11-15, gate-sim: the non-speech path waits for a decision; these are needed either
  // way): the one system with the new links, the count cap and safety net, the fallback queries, the Opus limit and
  // OPUS.MAX_ALL. MEM_FRONT_NEW=1 / config memFrontNew:true (MEM_FRONT_NEW=0 wins; logs/mem-front-new.off turns it off);
  // memFrontAll turns it on too. Off (default): every byte as before.
  // the code path (user 11-15 "(나)에 (다)"): MEM_FRONT_CODE=1 / config memFrontCode:true / logs/mem-front-code.off;
  // memFrontAll (the Celeris + Opus situation path, kept off by default) wins when both are on
  const codeOn = () => env.MEM_FRONT_CODE !== '0' && (env.MEM_FRONT_CODE === '1' || cfg.memFrontCode === true) && !mark('mem-front-code.off');
  const codeTriggers = (() => { const raw = env.MEM_FRONT_CODE_TRIGGERS !== undefined && env.MEM_FRONT_CODE_TRIGGERS !== '' ? env.MEM_FRONT_CODE_TRIGGERS : cfg.memFrontCodeTriggers; const l = Array.isArray(raw) ? raw : typeof raw === 'string' ? raw.split(/[,\s]+/) : null; return l ? l.map(String).filter(Boolean) : [...CODE_TRIGGERS]; })();
  const newOn = () => allOn() || codeOn() || (env.MEM_FRONT_NEW !== '0' && (env.MEM_FRONT_NEW === '1' || cfg.memFrontNew === true) && !mark('mem-front-new.off'));
  const opusSlots = slots(() => newOn() ? OPUS.MAX_ALL : OPUS.MAX);
  const bin = call ? null : claudeBinOf();
  const hasKey = readKey ? !!celerisKeyOf() : null;
  const gateFn = gate || celerisGate;
  const callOpus = call || ((system, turn, ms) => bin ? claudeCall(bin, system, turn, ms) : Promise.resolve({ ok: false, text: '', ms: 0, err: 'claude CLI not found' }));
  // MEM_FRONT=0 wins over config memFront:true; MEM_FRONT=1 or memFront:true turns it on
  const on = () => env.MEM_FRONT !== '0' && (env.MEM_FRONT === '1' || cfg.memFront === true) && !mark('mem-front.off');
  const chatOn = () => env.MEM_FRONT_CHAT !== '0' && cfg.memFrontChat !== false && !mark('mem-front-chat.off');
  // B2 (user 11-15: the cap may change): 0 / off / none / false → no cap (Infinity: nothing cut); 1..999 or not a
  // number → the default, as before
  const maxOf = () => {
    const raw = env.MEM_FRONT_MAX !== undefined && env.MEM_FRONT_MAX !== '' ? env.MEM_FRONT_MAX : cfg.memFrontMax;
    if (raw === 0 || raw === false || /^(0|off|none|false)$/i.test(String(raw ?? '').trim())) return Infinity;
    const v = Number(raw); return Number.isFinite(v) && v >= 1000 ? Math.floor(v) : INJECT_MAX;
  };
  const injectMax = maxOf();
  // A·B·D settings, read once (env first, then config); a value out of range keeps the default
  const num = (e, c, def, okv) => { const raw = env[e] ?? cfg[c]; const v = Number(raw); return raw !== undefined && raw !== null && raw !== '' && Number.isFinite(v) && okv(v) ? v : def; };
  const gateN = Math.floor(num('MEM_FRONT_GATE_N', 'memFrontGateN', GATE.N, (v) => v >= 1 && v <= GATE.N_MAX));
  const T = { p: num('MEM_FRONT_PAST_T', 'memFrontPastT', GATE.PAST_T, (v) => v >= 0 && v <= 1), g: num('MEM_FRONT_GAME_T', 'memFrontGameT', GATE.GAME_T, (v) => v >= 0 && v <= 1) };
  // who the gate input names: 'id' (claude, gpt, …: the input of 4d1948e2 and the 11-12 sim), 'name' (the in-game name),
  // 'neutral' ('AI 캐릭터': the members then share one batch per host line)
  const gateWho = ['id', 'name', 'neutral'].includes(env.MEM_FRONT_GATE_WHO || cfg.memFrontGateWho) ? (env.MEM_FRONT_GATE_WHO || cfg.memFrontGateWho) : 'id';
  const gateChatN = Math.floor(num('MEM_FRONT_GATE_CHAT', 'memFrontGateChat', 0, (v) => v >= 0 && v <= 20));
  const reuseMs = num('MEM_FRONT_REUSE_SEC', 'memFrontReuseSec', REUSE_MS / 1000, (v) => v >= 0 && v <= 3600) * 1000;
  // B2 settings (read once; they act only while memFrontAll is on)
  const TS = { p: num('MEM_FRONT_SIT_PAST_T', 'memFrontSitPastT', SIT.PAST_T, (v) => v >= 0 && v <= 1), g: num('MEM_FRONT_SIT_GAME_T', 'memFrontSitGameT', SIT.GAME_T, (v) => v >= 0 && v <= 1) };
  const parallel = env.MEM_FRONT_PARALLEL !== undefined && env.MEM_FRONT_PARALLEL !== '' ? env.MEM_FRONT_PARALLEL === '1' : cfg.memFrontParallel === true;   // off by default (user 11-15)
  const fallbackOn = env.MEM_FRONT_FALLBACK !== undefined && env.MEM_FRONT_FALLBACK !== '' ? env.MEM_FRONT_FALLBACK !== '0' : cfg.memFrontFallback !== false;
  const sitReuseMs = num('MEM_FRONT_SIT_REUSE_SEC', 'memFrontSitReuseSec', SIT.REUSE_MS / 1000, (v) => v >= 0 && v <= 3600) * 1000;
  // the Opus call's limit while memFrontAll is on (MEM_FRONT_OPUS_SEC / memFrontOpusSec, 3..30 s; default OPUS.TIMEOUT_MS):
  // the real runs of 11-15 hit 8 s in 2 to 6 of 22 calls; the user weighs the wait against the fallback queries. Off: 8 s
  const opusMsAll = num('MEM_FRONT_OPUS_SEC', 'memFrontOpusSec', OPUS.TIMEOUT_MS / 1000, (v) => v >= 3 && v <= 30) * 1000;
  const opusMs = () => newOn() ? opusMsAll : OPUS.TIMEOUT_MS;
  // B2 count cap (user 11-15): entries per section per query kind (MEM_FRONT_N "about:8,near:30" / config memFrontN
  // {about: 8, …}; a kind set to off / -1: not counted); the character cap only as the safety net, logged when it cuts
  // (MEM_FRONT_SAFE_MAX / memFrontSafeMax, default SAFE_MAX; 0 / off: none; under 1000: the default). Both act while
  // memFrontAll is on; off, the 15 000-char cut (MEM_FRONT_MAX) as before.
  const countN = (() => {
    const o = { ...COUNT_N }, raw = env.MEM_FRONT_N !== undefined && env.MEM_FRONT_N !== '' ? env.MEM_FRONT_N : cfg.memFrontN;
    const pairs = typeof raw === 'string' ? raw.split(/[,\s]+/).filter(Boolean).map((x) => x.split(':')) : raw && typeof raw === 'object' ? Object.entries(raw) : [];
    for (const [k, v] of pairs) { if (!k) continue; const t = String(v).trim().toLowerCase(); if (t === 'off' || t === '-1' || t === 'infinity') o[k] = Infinity; else { const n = Number(t); if (Number.isInteger(n) && n >= 0 && n <= 1000) o[k] = n; } }
    return o;
  })();
  const safeMax = (() => {
    const raw = env.MEM_FRONT_SAFE_MAX !== undefined && env.MEM_FRONT_SAFE_MAX !== '' ? env.MEM_FRONT_SAFE_MAX : cfg.memFrontSafeMax;
    if (raw === 0 || raw === false || /^(0|off|none|false)$/i.test(String(raw ?? '').trim())) return Infinity;
    const v = Number(raw); return Number.isFinite(v) && v >= 1000 ? Math.floor(v) : SAFE_MAX;
  })();
  // memall (review-B2 중-2): one counted entry over this many chars keeps its start, its end and the ids in between
  // (MEM_FRONT_ENTRY_MAX / memFrontEntryMax; 0 / off: none; under 300: the default)
  const entryMax = (() => {
    const raw = env.MEM_FRONT_ENTRY_MAX !== undefined && env.MEM_FRONT_ENTRY_MAX !== '' ? env.MEM_FRONT_ENTRY_MAX : cfg.memFrontEntryMax;
    if (raw === 0 || raw === false || /^(0|off|none|false)$/i.test(String(raw ?? '').trim())) return Infinity;
    const v = Number(raw); return Number.isFinite(v) && v >= 300 ? Math.floor(v) : ENTRY_MAX;
  })();
  // B12 U2-a: config memTimeCut {top: 0..50, bins: 1..20} (a value out of range keeps the default); acts while memTime is on
  const memTimeCut = (() => { const o = { ...MEM_TIME_CUT }, c = cfg.memTimeCut; if (c && typeof c === 'object') { if (Number.isInteger(c.top) && c.top >= 0 && c.top <= 50) o.top = c.top; if (Number.isInteger(c.bins) && c.bins >= 1 && c.bins <= 20) o.bins = c.bins; } return o; })();
  // memall (user decision 11-15): the member's latest decision in the host-speech gate input (decisionLine); off by default,
  // MEM_FRONT_GATE_DECISION=0 wins over the config; logs/mem-front-gate-decision.off turns it off without a restart
  const gateDecOn = () => env.MEM_FRONT_GATE_DECISION !== '0' && (env.MEM_FRONT_GATE_DECISION === '1' || cfg.memFrontGateDecision === true) && !mark('mem-front-gate-decision.off');
  const settings = { gate_n: gateN, past_t: T.p, game_t: T.g, gate_who: gateWho, gate_chat: gateChatN, reuse_s: reuseMs / 1000 };
  const allSettings = { sit_past_t: TS.p, sit_game_t: TS.g, parallel, fallback: fallbackOn, sit_reuse_s: sitReuseMs / 1000, opus_max: OPUS.MAX_ALL, opus_s: opusMsAll / 1000, count_n: Object.fromEntries(Object.entries(countN).map(([k, v]) => [k, v === Infinity ? 'off' : v])), safe_max: safeMax === Infinity ? 'off' : safeMax, entry_max: entryMax === Infinity ? 'off' : entryMax };
  const status = () => ({ key: hasKey, cli: call ? true : !!bin, max: injectMax === Infinity ? 'off' : injectMax, ...settings, ...(gateDecOn() ? { gate_decision: true } : {}), ...(newOn() ? { new: true, ...(allOn() ? { all: true } : {}), ...(codeOn() ? { code: true, code_triggers: codeTriggers } : {}), ...allSettings } : {}) });
  const logFile = logsDir ? path.join(logsDir, 'front.jsonl') : null;
  const write = (o) => { if (!logFile) return; try { fs.appendFileSync(logFile, JSON.stringify({ t: new Date().toISOString(), ...o }) + '\n'); } catch { /* the log never stops a decision */ } };
  // a host_said decision the front did not run on (no memory context, the connection closed): one line. B2 (on): any
  // decision the situation path would have run on, too
  const skip = ({ member, world, reportId, report, why }) => {
    const utt = hostUtterance(report, member, members);
    if (utt) write({ member, world, report_id: reportId, utt: utt.slice(0, 300), skipped: why, ...(newOn() ? { mode: 'speech', trigger: report?.trigger } : {}) });
    else if ((allOn() ? !SIT_SKIP.has(report?.trigger) : codeOn() && codeTriggers.includes(report?.trigger)) && report?.trigger) write({ member, world, report_id: reportId, mode: allOn() ? 'situation' : 'code', trigger: report.trigger, skipped: why });
  };

  // A: N gate calls at once under one time limit (a call that ignores the abort still ends the batch at the limit);
  // the same request within GATE.SHARE_MS shares the batch in flight (with the neutral input: all members of a line).
  // B2: req may be a list (one request per call: the situation's reversed choices); one request is the bytes of before.
  const batches = new Map();   // request text -> { t, p }
  function gateBatch(req) {
    const reqs = Array.isArray(req) ? req : [req];
    const key = reqs.map((q) => q.input + '\u0000' + JSON.stringify(q.questions)).join('\u0001'), t = now();
    for (const [k, b] of batches) if (t - b.t > GATE.SHARE_MS) batches.delete(k);
    const had = batches.get(key);
    if (had) return { p: had.p, shared: true };
    const p = (async () => {
      const t1 = Date.now();
      const ctl = new AbortController();
      let timer; const limit = new Promise((res) => { timer = setTimeout(() => { ctl.abort(); res({ ok: false, err: 'timeout' }); }, GATE.TIMEOUT_MS); });
      const one = (_, i) => Promise.race([Promise.resolve().then(() => gateFn(reqs[i % reqs.length], { signal: ctl.signal })).catch((e) => ({ ok: false, err: String(e?.message || e).slice(0, 200) })), limit]);
      const rs = await Promise.all(Array.from({ length: gateN }, one));
      clearTimeout(timer);
      return { ...gateMean(rs, gateN), ms: Date.now() - t1 };
    })();
    batches.set(key, { t, p });
    return { p, shared: false };
  }
  const gateLog = (g, b) => ({ past: +(g.pPast ?? 0).toFixed(3), game: +(g.pGame ?? 0).toFixed(3), ps: g.ps, gate_n: g.n, gate_got: g.got, past_sd: g.sdPast === undefined ? undefined : +g.sdPast.toFixed(3), game_sd: g.sdGame === undefined ? undefined : +g.sdGame.toFixed(3), gate_ms: g.ms, gate_err: g.err || undefined, gate_shared: b.shared || undefined });
  // D: the decision (verdict + Opus queries) of a member's host line, kept REUSE_MS for the same words again
  const memo = new Map();   // world|member|words -> { t, reportId, p: Promise<decision | null> }
  const normUtt = (s) => String(s).normalize('NFC').toLowerCase().replace(/\s+/g, ' ').replace(/[\s.!?~…]+$/, '').trim();

  // one Opus call on built parts → { ok, qs, why } with the log fields written into L (the order of before);
  // ok false: busy, a failed call or no query list in the answer (L.opus_err says which)
  async function askOpus(system, turn, L) {
    Object.assign(L, { sys_chars: system.length, sys_hash: sysHash(system), turn_chars: turn.length });
    const tw = now(), lim = opusMs();
    const got = await opusSlots.acquire(lim - OPUS.MIN_LEFT_MS);
    L.wait_ms = now() - tw;
    if (!got) { L.opus_err = 'busy'; return { ok: false }; }
    const left = lim - L.wait_ms;
    if (left < OPUS.MIN_LEFT_MS) { opusSlots.release(); L.opus_err = 'busy'; return { ok: false }; }
    let r;
    try { r = await callOpus(system, turn, left); } finally { opusSlots.release(); }
    L.opus_ms = r.ms; if (r.usage) L.opus_usage = r.usage;
    if (!r.ok) { L.opus_err = r.err; return { ok: false }; }
    L.opus_raw = String(r.text).slice(0, 600);   // C
    const objs = allJson(r.text);
    const sq = splitQueries(objs);
    if (!sq) { L.opus_err = 'parse'; return { ok: false }; }
    if (objs.length > 1) L.opus_objects = objs.length;
    if (sq.all > sq.mq.length + sq.kq.length) L.opus_over = sq.all - sq.mq.length - sq.kq.length;   // over MEM_MAX / K_MAX
    return { ok: true, qs: [...sq.mq, ...sq.kq], why: String(objs.find((o) => o.why)?.why || '').slice(0, 200) };
  }

  // the verdict and the Opus queries for one host line → { v, qs: null (no Opus answer) | [...], why, keep } with the
  // log fields written into L; keep: a decision worth using again (the gate answered; no Opus failure).
  // all (B2): the one system of both turns
  async function decide({ member, name, ctx, report, utt, host, L, all = false }) {
    const gateChat = gateChatN > 0 ? chatLines(report, utt, gateChatN) : [];
    const decision = gateDecOn() ? decisionLine(report) : '';
    const req = gateRequest({ member: gateWho === 'name' ? (name || member) : member, host, utt, neutral: gateWho === 'neutral', chat: gateChat, decision });
    const b = gateBatch(req);
    const g = await b.p;
    const v = verdict(g, utt, T);
    Object.assign(L, { ...gateLog(g, b), gate_who: gateWho === 'id' ? undefined : gateWho, gate_chat: gateChat.length || undefined, gate_decision: decision ? true : undefined, need: v.need, why: v.why, word: v.wordPass || undefined });
    if (!v.need) return { v, qs: null, keep: g.ok };
    const chat = chatOn() ? chatLines(report, utt) : [];
    L.chat_lines = chat.length;
    // review 1 F1: the two parts are built before a slot is taken — a throw here (memoryIndex, nameList) goes to the
    // catch below holding no slot (built after acquire and outside its try, two throws left every later call busy)
    const { system, turn } = opusParts(ctx, name, utt, { chat, all });
    const o = await askOpus(system, turn, L);
    if (!o.ok) return { v, qs: null, keep: false, failed: true };
    return { v, qs: o.qs, why: o.why, keep: g.ok };
  }
  // B2: the same for a situation. Default (sequential, user 11-15): the gate, then Opus only on "need" / gate error.
  // memFrontParallel (D1, off by default): the gate and Opus start together; a "no" drops the Opus answer (its
  // call runs to its end in the background and gives its slot back; its fields are not logged), else the front waits for
  // it. Serial: the gate, then Opus when needed.
  async function decideSit({ member, name, ctx, report, L }) {
    const reqs = situationRequests(gateWho === 'name' ? (name || member) : member, report, gateN);
    // the parts before any slot is held (review 1 F1); sequential: only when the gate says need
    const chat = chatOn() ? chatLines(report, '') : [];
    const partsOf = () => situationParts(ctx, name, report, { chat });
    const O = {};
    const opusP = parallel ? (() => { const p = partsOf(); return askOpus(p.system, p.turn, O); })() : null;
    if (opusP) opusP.catch(() => {});   // a throw in the dropped call is not unhandled
    const b = gateBatch(reqs);
    const g = await b.p;
    const v = verdictSit(g, TS);
    Object.assign(L, { ...gateLog(g, b), gate_flip: Math.floor(gateN / 2) || undefined, need: v.need, why: v.why, parallel: parallel || undefined });
    if (!v.need) { if (opusP) L.parallel_drop = true; return { v, qs: null, keep: g.ok }; }
    L.chat_lines = chat.length;
    const tw = now();
    const o = await (opusP || (() => { const p = partsOf(); return askOpus(p.system, p.turn, O); })());
    if (opusP) L.opus_wait_ms = now() - tw;   // how long the front waited for Opus after the gate
    Object.assign(L, O);
    if (!o.ok) return { v, qs: null, keep: false, failed: true };
    return { v, qs: o.qs, why: o.why, keep: g.ok };
  }
  // B2 ③: the decision of a situation, kept SIT.REUSE_MS for the same situation again (a resend, a retry)
  const sitMemo = new Map();   // world|member|goal|why|step|order -> { t, reportId, trigger, p }
  const sitKey = (world, member, r) => [world, member, goalTextOf(r) || r.goal?.text || '', r.why_ended || '', planLine(r.plan, 400), r.host_order?.id ?? ''].map(String).join('|');

  // a decision (memo'd) → { d, reused } with L filled; the memo entry is settled with the decision when it is kept
  async function decided(map, key, ms, reportId, L, sameAs, fn) {
    for (const [k, m] of map) if (now() - m.t > ms) map.delete(k);
    const prev = ms > 0 ? map.get(key) : null;
    let d = prev && sameAs(prev) ? await prev.p : null;
    if (d) return { d, prev };
    let settle = () => {};
    const entry = { t: now(), reportId, trigger: L.trigger, p: new Promise((res) => { settle = res; }) };
    if (ms > 0) map.set(key, entry);
    try { d = await fn(); }
    finally {
      const keep = d?.keep ? { ...d, L: { past: L.past, game: L.game } } : null;
      if (!keep && map.get(key) === entry) map.delete(key);
      settle(keep);
    }
    return { d, prev: null };
  }

  // returns { block: '' | text, log }; never throws. recallOk false: this decision cannot search (the block says nothing of recall)
  async function run({ member, name, world, reportId, ctx: inputCtx, report, recallOk = true }) {
    const ctx = withMemoryStore(inputCtx);
    const t0 = now();
    const L = { member, world, report_id: reportId };
    try {
      const all = allOn(), nw = newOn();   // nw: the B2 changes of the host's words (all and code imply it)
      const utt = hostUtterance(report, member, members);   // the words this member got (host_order, else a line to it)
      const trigger = report?.trigger;
      // code (all off): a report that is not the host's words, on CODE_TRIGGERS only — the code's queries, no gate, no Opus
      const code = !utt && !all && codeOn() && !!trigger && codeTriggers.includes(trigger) && !SIT_SKIP.has(trigger);
      // off: only the host's words. all: every report but the skipped triggers. code: the code triggers
      if (!ctx || (!utt && !code && (!all || !trigger || SIT_SKIP.has(trigger)))) return { block: '', log: null };
      const sit = !utt;
      if (nw) Object.assign(L, { mode: code ? 'code' : sit ? 'situation' : 'speech', trigger });
      const host = ctx.store.meta().hostName || '호스트';
      let d, prev;
      if (code) {
        const cq = codeQueries(report, { game: ctx.game, triggers: codeTriggers });
        d = { v: { need: cq.length > 0, why: 'code' }, qs: cq, code: true };
        Object.assign(L, { need: d.v.need, why: 'code' });
      } else if (!sit) {
        L.utt = utt.slice(0, 300);
        // E: a line for other members only — nothing to look up for this one
        const others = namesOthers(utt, member, members);
        if (others) { L.skipped = 'names-other'; L.to = others; L.total_ms = now() - t0; write(L); return { block: '', log: L }; }
        // D: the same words again within the window → the earlier decision (waited for when still running)
        // review 1 F2: with the host_order id when the words are that order's (a resend of the same order is reused; the
        // host saying the same words anew gets a new id); without one, the words alone
        const oid = report.host_order?.id != null && String(report.host_order.text || '').trim() === utt ? report.host_order.id : '';
        const mk = `${world}|${member}|${oid}|${normUtt(utt)}`;
        ({ d, prev } = await decided(memo, mk, reuseMs, reportId, L, () => true, () => decide({ member, name, ctx, report, utt, host, L, all: nw })));
        if (prev) Object.assign(L, { past: d.L.past, game: d.L.game, need: d.v.need, why: d.v.why, word: d.v.wordPass || undefined, reuse: { report_id: prev.reportId, ago_ms: now() - prev.t, opus: !!d.qs } });
      } else {
        // B2 ③: the same situation again (the same trigger, or a retry of it)
        ({ d, prev } = await decided(sitMemo, sitKey(world, member, report), sitReuseMs, reportId, L, (p) => p.trigger === trigger || trigger === 'retry', () => decideSit({ member, name, ctx, report, L })));
        if (prev) Object.assign(L, { past: d.L.past, game: d.L.game, need: d.v.need, why: d.v.why, reuse: { report_id: prev.reportId, ago_ms: now() - prev.t, opus: !!d.qs, trigger: prev.trigger } });
      }
      let qs = d.v.need ? d.qs : null, fallback = false;
      // B2 (design 1-5): Opus failed → the code's default queries for the trigger (on only)
      if (nw && fallbackOn && d.v.need && !qs && d.failed) { qs = fallbackQueries(report, { host, speech: !sit, utt: sit ? '' : utt, game: ctx?.game || null }); fallback = qs.length > 0; if (fallback) L.fallback = true; }
      if (!d.v.need || !qs) { L.total_ms = now() - t0; write(L); return { block: '', log: L }; }
      L.queries = qs; L.opus_why = (!fallback && d.why) || undefined;
      if (!qs.length) { L.self_filtered = true; L.total_ms = now() - t0; write(L); return { block: '', log: L }; }
      const tq = now();
      // memall (review-B1 반영 확인 1): off, the old path (15k character cut) gets the old results only — without the B1 / B4
      // sections at their end, so the block is the one of before (the sections would take the old lines' share); on, the
      // sections come and capEntries keeps each one apart
      const res = runQueries(ctx, qs, { maxQ: qs.length, ...(nw ? {} : { sections: false }) });
      const { head, parts } = splitParts(res.text);
      const bo = sit || fallback ? { situation: sit ? triggerKo(trigger) : '', fallback, code: !!d.code } : undefined;
      const kinds = qs.map((q) => q.q);
      // B2 (on): the count cap per query kind first; the character cap is then only the safety net (safeMax, logged)
      let ps = parts, counted = null;
      const tc = ctx.memTime === true ? { ...memTimeCut, now: nowMs(ctx) } : null;   // B12 U2-a (memTime on only)
      if (nw) { counted = { dropped: 0, sections: 0, entry: 0 }; ps = parts.map((p, i) => { const c = capEntries(p, kinds[i], countN[kinds[i]] ?? Infinity, recallOk, entryMax, tc); counted.dropped += c.dropped; counted.sections += c.sections; counted.entry += c.entry_cut || 0; return c.text; }); }
      const max = nw ? safeMax : injectMax;
      const room = max - blockOf(qs, '', recallOk, bo).length;
      const capped = capParts(head, ps, room, kinds, recallOk);
      // memall (review-merge 중-3): the safety net cuts a part from its end, where the B1 / B4 sections are — say what it
      // cut: the old lines and the section lines (headers and entries) gone, so a lost 들은 말 section is seen in front.jsonl
      if (nw && capped.cut) {
        const kept = new Set(capped.text.split('\n')), lost = { old: 0, sections: 0 };
        for (const p of ps) { let sec = false; for (const l of p.split('\n')) { if (B1_HEAD.test(l)) sec = true; else if (!l.startsWith('- ')) sec = false; if (!kept.has(l)) lost[sec ? 'sections' : 'old']++; } }
        L.safe_cut_lost = lost;
      }
      let block = blockOf(qs, capped.text, recallOk, bo);
      if (block.length > max) block = block.slice(0, max);   // never: capParts keeps to room; the last guard
      Object.assign(L, { query_ms: now() - tq, result_chars: res.text.length, inject_chars: block.length, inject_max: max === Infinity ? 0 : max, cut_chars: capped.cut || undefined, count_cut: counted?.dropped || undefined, count_sections: counted?.sections || undefined, entry_cut: counted?.entry || undefined, safe_cut: nw && capped.cut ? true : undefined, recall_ok: recallOk ? undefined : false, results: res.log, total_ms: now() - t0 });
      write(L);
      return { block, log: L };
    } catch (e) {
      L.error = String(e?.message || e).slice(0, 200); L.total_ms = now() - t0; write(L);
      return { block: '', log: L };
    }
  }
  return { on, allOn, newOn, codeOn, chatOn, run, skip, status, slots: opusSlots };
}
