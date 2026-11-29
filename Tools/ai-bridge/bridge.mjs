// ai-bridge — local bridge between the Core Keeper AI mod and each member's subscription CLI
// (claude → claude, gpt → codex, gemini → agy, grok → grok; the chatroom's member table).
// Design: work/2026-11/2026-11-04-위쪽LLM-구독CLI-설계.md; reports: work/2026-11/2026-11-04-위쪽LLM-첫단계.md,
// work/2026-11/2026-11-04-멤버넷-캐릭터.md (session 코어키퍼-AI-캐릭터).
//
// - Uses the chatroom's CLI adapters read-only (C:\Dev\ai-chatroom\lib\agents\adapters.mjs): finding the CLI,
//   login check, every tool off, the same flags. Nothing in the chatroom is written; this bridge keeps its own
//   working folder (data/cwd/<member>/chat under this folder), one per member, so members never share prompt files.
// - Subscription, not API: API-key variables (ANTHROPIC_API_KEY, OPENAI_API_KEY, GEMINI_API_KEY, GOOGLE_API_KEY,
//   XAI_API_KEY) are removed from this process (children inherit the cleaned env). Per member the login must show
//   the subscription: claude `auth status` authMethod "claude.ai"; codex `login status` "using ChatGPT"; grok and agy
//   logged in (their CLIs have only the account login). Otherwise the bridge refuses plans for that member ("auth").
// - Quota: each CLI's account usage without a model call (claude `-p /usage`, codex app-server rateLimits, grok
//   ACP billing, agy `-p /usage`), read at start and again every 10 minutes per member. Above 85% in any main window
//   the member is skipped (error "limit"). Grok and agy are run only after the chatroom's LoginGate (logged out they
//   open a browser login page by themselves). When usage cannot be read, plans for that member are refused too
//   ("limit", unknown) unless it is claude (first slice behaviour kept).
// - One plan per member at a time (409 busy); different members run at the same time.
// - Memory graph search (기억-그래프-검색, work/2026-11/2026-11-04-기억-그래프-검색/1-설계.md): every report turn gets the
//   character's memory_index (memgraph.mjs); the CLI may answer {"decision":"recall","recall":[...]} and is asked again
//   with the results (recall-loop.mjs), at most recallBudget searches per decision, or carry "prefetch" queries in its
//   answer for the next decision. recall/prefetch never reach the mod. One decision ends within DEADLINE_SEC of the
//   request (the checks before the first call count); each CLI call gets the time left as its own limit.
//
// API (127.0.0.1:8331):
//   GET  /v1/health            -> {ok, members: {<id>: {...}}, busy}
//   POST /v1/plan  {member, world, report_id, goal_rev, report} -> {ok, ms, answer|null, raw, error, ..., recall_summary}
//   POST /v1/judge {member, world, kind:"base_area"|"base_plan"|"farm_plan", base:{id,x,y}, map_text, map_hash, prompt_rev, images?, host_notes?}
//                  -> {ok, ms, kind, world, base, map_hash, prompt_rev, answer|null, raw, error, ...} (judge.mjs; 기지범위LLM S3)
// Log: logs/plan.jsonl (one line per decision; `select` = what the prompt selection did), logs/recall.jsonl (queries
// and results in full, for the developer), logs/prompts/ (one call's whole prompt, only while the dump is on).
// Prompt selection (select.mjs; 2026-11-10 프롬프트선별-구현): config promptSelect (master) and selectCut / selectFacts /
// selectBrief; mark files logs/prompt-select.off, select-cut.off, select-facts.off, select-brief.off.
// 비발화 근거 관측 (nonspeech-observe.mjs, 2026-11-15; on by default since 2026-11-17): config nonSpeechObserve {on,
// aReportFixed, budgetMs}, off by the mark file logs/nonspeech-observe.off; one line per non-host_said call in logs/nonspeech-observe.jsonl, the input unchanged.
// Modules (refactor S8): preflight.mjs (login, subscription, usage, health), plan.mjs (one decision, in stages),
// protocol.mjs (the answer shape, the reply envelope and every error envelope). This file: config, the chatroom
// CLIs, the server (a closed connection stops the decision) and the checks at start.

import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { AIPLAYERS, findGame, withTimeHelp } from './memory.mjs';
import { childrenOf } from './recall-loop.mjs';
import { createPreflight, quotaOffFromEnv } from './preflight.mjs';
import { createPlan } from './plan.mjs';
import { createSelector } from './select.mjs';
import { createFront } from './front.mjs';
import { createNsObserve, MARK as MARK_NSOBS, MARK_OFF as MARK_NSOBS_OFF } from './nonspeech-observe.mjs';
import { errNotFound, errBridge } from './protocol.mjs';
import { createJudge } from './judge.mjs';
import { createLasting } from './lasting.mjs';
import { createRoleCheck } from './role-check.mjs';

for (const k of ['ANTHROPIC_API_KEY', 'OPENAI_API_KEY', 'GEMINI_API_KEY', 'GOOGLE_API_KEY', 'XAI_API_KEY']) delete process.env[k]; // before anything spawns a CLI

const HERE = path.dirname(fileURLToPath(import.meta.url));
const CHATROOM = 'C:/Dev/ai-chatroom';
const PORT = Number(process.env.AI_BRIDGE_PORT || 8331);
const QUOTA_SKIP_PCT = 85;
// 사용자 결정 2026-11-15 "85퍼라고 멈추는 일은 다른 llm 구독도 무시": over / unknown usage only logged, never skipped, by
// default (preflight.mjs quotaOffFromEnv). AI_BRIDGE_QUOTA_ON=1 turns the stop on; AI_BRIDGE_QUOTA_OFF=1 (2026-11-13) still works and wins.
const { off: QUOTA_OFF, why: QUOTA_OFF_WHY } = quotaOffFromEnv(process.env);
const PLAN_TIMEOUT_SEC = 90;     // one CLI call at most (each call's own limit is the time left, below)
const DEADLINE_SEC = 120;        // one decision, from when the request came in (the mod waits 150 s)

// member id -> CLI and in-game name (the chatroom's lib/members.mjs ids and CLIs; names as in the mod's AIAgents.cs)
const MEMBERS = {
  claude: { cli: 'claude', name: 'Claude' },
  gpt: { cli: 'codex', name: 'ChatGPT' },
  gemini: { cli: 'agy', name: 'Gemini' },
  grok: { cli: 'grok', name: 'Grok' },
};

const cfgFile = path.join(process.env.AI_BRIDGE_CONFIG || path.join(HERE, 'config.json'));
// TEST ONLY: AI_BRIDGE_FAKE_CHAT=<module> replaces the CLI call (default export: async (member, brief, turn, sec) ->
// {ok, text, ms, detail}) and skips the login/usage checks. For the offline wiring test and nothing else.
const FAKE_CHAT = process.env.AI_BRIDGE_FAKE_CHAT ? (await import(pathToFileURL(path.resolve(process.env.AI_BRIDGE_FAKE_CHAT)).href)).default : null;
const cfg = {
  // the chatroom's usual models and efforts (C:\Dev\ai-chatroom\config.json "agents", 2026-11-04), boost not used
  agents: {
    claude: { model: 'claude-opus-5-5', effort: 'low' },
    gpt: { model: 'gpt-6.1-sol', effort: 'low' },
    gemini: { model: 'gemini-3.8-flash-low' },
    grok: { model: 'grok-4.7', effort: 'low' },
  },
  turnTimeoutSec: PLAN_TIMEOUT_SEC,
  // 기지 설계 3판 2.1 (사용자 결정 "기지설계때만 high로"): the judge kinds' own effort and time limit (judge.mjs judgeCfg) — base_plan at
  // high (Claude) and 240 s (the mod waits 260 s, its runner 280 s); the other kinds and the members' plans as before
  judgeEffort: { base_plan: 'high' },
  judgeTimeoutSecByKind: { base_plan: 240 },
  bins: {},
  memoryIndex: true,                                        // the memory_index in every report turn (replay compares off/on)
  recall: true,                                             // the CLI may search its memory (recall) and carry prefetch
  recallBudget: { claude: 2, gpt: 2, gemini: 2, grok: 2 },  // searches per decision, per member (e.g. gemini: 1)
  prefetchTtlMin: 30,
  promptSelect: true,                                       // prompt selection (select.mjs), the master switch. false: the prompt as before, byte for byte. Also off while logs/prompt-select.off exists (no restart)
  selectCut: true,                                          // its three parts, each also off while its mark file exists: cut long lists (logs/select-cut.off),
  selectFacts: true,                                        //   the condition search and its fact lines (logs/select-facts.off),
  selectBrief: true,                                        //   the brief as a fixed head + the sections this report needs (logs/select-brief.off; off: the whole brief, then the new text). All three off = the master off
  nonSpeechObserve: { on: true, aReportFixed: false, budgetMs: 50 },    // 비발화 근거 관측 (observe only; the input is the same bytes). On by default (2026-11-17, user "관측 늘 켜"); logs/nonspeech-observe.off turns it off (no restart). aReportFixed: true once the mod build that reports others' repair stations is installed
  promptDump: false,                                        // write every call's whole prompt (brief + first turn) to logs/prompts/. Also on while logs/prompt-dump.on exists (no restart)
  // the memory front with the new host-line path (memall, user 11-17 '기본 켬'; the measured set of e2e-memall: MEM_FRONT=1
  // MEM_FRONT_NEW=1). Off: env MEM_FRONT=0 / config memFront:false / logs/mem-front.off (memFrontNew the same way).
  // memFrontAll, memFrontCode and memFrontGateDecision stay off (front.mjs defaults; not used by the user's decision)
  memFront: true,
  memFrontNew: true,
  memSqlRead: 'on',                                         // 기억 SQLite B8: read the memory database — off / shadow / on (memRead below; mark files logs/memsql-read.off / .on / .shadow / .compare). ON by default since 2026-11-25 (user "일단 켜놓은채로 하고 재본 다음 최적화"; the mod writes it by default too, AIPlayers/memsql.off); config "off" or logs/memsql-read.off turns it off
  // memTime (config; ON by default since 2026-11-25, user "기본으로 켜자" — not written here so the config object stays as before; memTime:false turns it off): 기억 SQLite B12: real times in the memory results, the t field, the brief's / first call's t sentence (MEM_TIME below)
  lastJoinOrders: { on: true, maxGapHours: 72 },            // 접속 끝 지시 처리 (lastjoin.mjs, 2026-11-15): the next join's first calls get "지난 접속에서 못 끝낸 호스트 지시". On by default (2026-11-17, user "2. c"); logs/last-join-orders.off turns it off (no restart). Off: the memory index leaves the join-end records out (the input is the same bytes as before)
  lasting: { on: true },                                    // what lasts past a join (lasting.mjs): the direction, standing roles / promises and projects in AIPlayers/<world>/lasting.json, a block at the end of every report turn. logs/lasting.off turns it off (no restart): no block, the answer's fields taken out and not applied, the file not touched
  roleCheck: { on: true, model: 'claude-sonnet-5-5', effort: 'low', timeoutSec: 12 },   // the role check (role-check.mjs; needs lasting): an answer that adds standing items is checked by this model against role-check-list.md inside the decision, and on 일부 / 불가능 the member is asked once more. logs/role-check.off turns it off (no restart): the answer goes on unchecked
  kgData: null,                                             // the game knowledge graph; null: KG_DATA, then this checkout's Tools/knowledge/data (memgraph findGame)
  aiPlayers: AIPLAYERS,
  ...(fs.existsSync(cfgFile) ? JSON.parse(fs.readFileSync(cfgFile, 'utf8')) : {}),
};

// TEST ONLY (config "seats"): a member's seat runs on another CLI and model for a model comparison in the game, e.g.
// "seats": {"gpt": {"via": "claude", "model": "claude-haiku-5-5", "effort": "low"}}. via is the chatroom member whose CLI
// is used (claude → claude CLI, gemini → agy); the seat keeps its own name, working folder, login/usage checks and
// logs. Two seats on one CLI share its bin, so a closed connection kills both seats' calls on that CLI (rare: the mod
// gives up only after 150 s). Without "seats" nothing changes.
const SEATS = cfg.seats || {};
const VIA_CLI = { claude: 'claude', gemini: 'agy', gpt: 'codex', grok: 'grok' };
for (const [id, st] of Object.entries(SEATS)) if (MEMBERS[id] && VIA_CLI[st.via]) MEMBERS[id].cli = VIA_CLI[st.via];

const { Adapters } = await import(pathToFileURL(path.join(CHATROOM, 'lib/agents/adapters.mjs')).href);
const { CLI } = await import(pathToFileURL(path.join(CHATROOM, 'lib/agents/cli/index.mjs')).href);
const { run, running, killTree } = await import(pathToFileURL(path.join(CHATROOM, 'lib/agents/run.mjs')).href);

const adapters = new Adapters(HERE, cfg);
// brief.md is shared; {{name}} is the member's in-game name
const briefTpl = fs.readFileSync(path.join(HERE, 'brief.md'), 'utf8');
// 기억 SQLite B12 (design-v3 3.5): memTime — the memory results carry real times (one per line by the real clock: "83분 전",
// "어제 23:10", "11/14 20:05"; 기억고침묶음 1), the index's first line "지금 11/16(월) 14:02", an attempt's end place, when ·
// about · find take t, the front block keeps the time ranges of about / find (U2-a), and the when lines of brief.md and the
// first-call instructions get the t sentence (memquery QUERY_HELP.t). ON by default (2026-11-25, user "기본으로 켜자"; was off by
// default, D3): env MEM_TIME=0 or config memTime:false turns it off, env MEM_TIME=1 turns it on over config memTime:false (env
// wins, as memFront). Read once here (the brief is built from it; no mark file). Off: none of it — every byte as before (no start
// line, no plan.jsonl field).
const MEM_TIME = process.env.MEM_TIME === '1' || (process.env.MEM_TIME !== '0' && cfg.memTime !== false);
if (MEM_TIME) console.log('ai-bridge: memory time ON (env MEM_TIME=0 or config memTime:false turns it off; read at start)');
const briefMode0 = (t, withIndex) => t.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, withIndex ? '$1' : '').replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, withIndex ? '' : '$1');
const briefMode = (t, withIndex) => (MEM_TIME ? withTimeHelp(briefMode0(t, withIndex), '- when ago_min:') : briefMode0(t, withIndex));
const briefFor = (id) => briefMode(briefTpl, !!cfg.memoryIndex).split('{{name}}').join(MEMBERS[id].name);
const LOGS = process.env.AI_BRIDGE_LOGS ? path.resolve(process.env.AI_BRIDGE_LOGS) : path.join(HERE, 'logs');
fs.mkdirSync(LOGS, { recursive: true });
const logFile = path.join(LOGS, 'plan.jsonl');
const log = (o) => fs.appendFileSync(logFile, JSON.stringify({ t: new Date().toISOString(), ...o }) + '\n');
const recallLog = (o) => fs.appendFileSync(path.join(LOGS, 'recall.jsonl'), JSON.stringify({ t: new Date().toISOString(), ...o }) + '\n');

// ---- the game graph (memgraph.mjs), once; the per-decision memory state is in plan.mjs
const { game, dir: gameDir, looked: gameLooked } = findGame(cfg.kgData || undefined);
console.log(game ? `ai-bridge: game graph ${gameDir} (${Object.keys(game.nodes).length} nodes, build ${game.game?.steamBuildId ?? '?'})`
  : `ai-bridge: game graph NOT FOUND (looked in ${gameLooked.join(' ; ')}): no game queries, object names only. Set kgData in config.json`);
// CLI latency p90 per member from the last 20 calls (plan.jsonl at start, then every call)
const lat = Object.fromEntries(Object.keys(MEMBERS).map((id) => [id, []]));
try {
  for (const l of fs.readFileSync(logFile, 'utf8').trim().split('\n').slice(-2000)) {
    let o; try { o = JSON.parse(l); } catch { continue; }
    if (!o.member || !lat[o.member] || !o.ok) continue;
    if (Array.isArray(o.calls)) { for (const c of o.calls) if (c.ok && c.ms) lat[o.member].push(c.ms); } else if (typeof o.ms === 'number') lat[o.member].push(o.ms);
  }
} catch { /* no log yet */ }
const P90_DEFAULT = { claude: 10, codex: 15, agy: 20, grok: 15 };
function p90Sec(id) {
  const l = lat[id].slice(-20).filter((x) => x > 0).sort((a, b) => a - b);
  return l.length >= 5 ? l[Math.min(l.length - 1, Math.ceil(l.length * 0.9) - 1)] / 1000 : P90_DEFAULT[MEMBERS[id].cli];
}

const busy = new Set();
const preflight = createPreflight({ MEMBERS, adapters, CLI, run, HERE, QUOTA_SKIP_PCT, busy, FAKE_CHAT, QUOTA_OFF, QUOTA_OFF_WHY });
console.log(QUOTA_OFF ? `ai-bridge: usage limit OFF (${QUOTA_OFF_WHY}): members over the limit or with usage unknown are not skipped, only logged`
  : `ai-bridge: usage limit ON (${QUOTA_OFF_WHY}): members over ${QUOTA_SKIP_PCT}% or with usage unknown are skipped`);
const { state, authCheck, quotaCheck, health } = preflight;
// ---- prompt selection (select.mjs) and the developer's prompt dump
let selector = null;
try {
  selector = createSelector({ game, briefRaw: briefMode(briefTpl, !!cfg.memoryIndex), cfg, logsDir: LOGS });
  console.log(`ai-bridge: prompt selection ${selector.on() ? 'ON' : 'off'} ${JSON.stringify(selector.switches())} (config promptSelect / selectCut / selectFacts / selectBrief, or the files prompt-select.off / select-cut.off / select-facts.off / select-brief.off in ${LOGS}); brief split ${selector.brief.ok ? 'ok' : 'NOT USED — ' + selector.brief.why}${selector.brief.notes.length ? ' / ' + selector.brief.notes.join(' / ') : ''}`);
} catch (e) { console.log(`ai-bridge: prompt selection NOT STARTED (${String(e.message || e).slice(0, 200)}): every call sends everything`); }
const dumpDir = path.join(LOGS, 'prompts');
const promptDump = (o) => {
  if (!cfg.promptDump && !fs.existsSync(path.join(LOGS, 'prompt-dump.on'))) return;
  fs.mkdirSync(dumpDir, { recursive: true });
  const name = `${new Date().toISOString()}-${o.member}-r${o.report_id}-${o.trigger || 'x'}.txt`.replace(/[^A-Za-z0-9.-]+/g, '_');
  const head = [`# member ${o.member} world ${o.world} report ${o.report_id} trigger ${o.trigger}`, `# select ${JSON.stringify(o.select)}`,
    `# brief ${o.brief.length} chars (sys ${o.sys_hash || '-'}), turn ${o.turn.length} chars (the first turn; a recall adds its results after it)`];
  fs.writeFileSync(path.join(dumpDir, name), [...head, '===== BRIEF =====', o.brief, '===== TURN =====', o.turn, ''].join('\n'));
};
// ---- the memory front (front.mjs, 2026-11-12): Celeris gate → Opus query list → results in the turn, on host_said
// reports. On by default (cfg above, 2026-11-17); env MEM_FRONT=0, config memFront:false or logs/mem-front.off turns it off
// (the file without a restart).
const front = createFront({ cfg, logsDir: LOGS, members: MEMBERS });   // members: the @name rule (front E)
{ const fs0 = front.status();
  console.log(`ai-bridge: memory front ${front.on() ? 'ON' : 'off'} (default on; env MEM_FRONT=0, config memFront:false or file mem-front.off in ${LOGS} turns it off), chat lines ${front.chatOn() ? 'on' : 'off'} (MEM_FRONT_CHAT=0 / memFrontChat / mem-front-chat.off), cap ${fs0.new ? `per section by count (${Object.entries(fs0.count_n || {}).map(([k, v]) => `${k} ${v}`).join(', ')}; MEM_FRONT_N), one entry ${fs0.entry_max} chars, safety net ${fs0.safe_max} chars (MEM_FRONT_NEW on)` : `${fs0.max} chars (MEM_FRONT_MAX / memFrontMax)`}${fs0.gate_decision ? ', gate input with the latest decision (MEM_FRONT_GATE_DECISION)' : ''}, Celeris key ${fs0.key ? 'found' : 'NOT FOUND (the gate counts every host line as needed)'}, claude CLI ${fs0.cli ? 'found' : 'NOT FOUND (no Opus call, no block)'}, gate ${fs0.gate_n} calls averaged (MEM_FRONT_GATE_N / memFrontGateN), need at past>=${fs0.past_t} or game>=${fs0.game_t} (memFrontPastT / memFrontGameT), input ${fs0.gate_who} (memFrontGateWho), gate chat ${fs0.gate_chat} lines (memFrontGateChat), reuse ${fs0.reuse_s} s (memFrontReuseSec)`); }
// ---- 접속 끝 지시 처리 (lastjoin.mjs, 2026-11-15; on by default since 2026-11-17): off while logs/last-join-orders.off
// exists, or with config lastJoinOrders.on:false unless logs/last-join-orders.on exists (read on every call, no restart). lastjoin.mjs is imported by plan.mjs only while on.
const lastJoin = {
  on: () => !fs.existsSync(path.join(LOGS, 'last-join-orders.off'))
    && (cfg.lastJoinOrders?.on !== false || fs.existsSync(path.join(LOGS, 'last-join-orders.on'))),
  maxGapHours: () => (+cfg.lastJoinOrders?.maxGapHours > 0 ? +cfg.lastJoinOrders.maxGapHours : 72),
};
console.log(`ai-bridge: last-join orders ${lastJoin.on() ? 'ON' : 'off'} (config lastJoinOrders.on, default on; file last-join-orders.off / .on in ${LOGS}), max gap ${lastJoin.maxGapHours()} h`);
// ---- 비발화 근거 관측 (nonspeech-observe.mjs, 2026-11-15; on by default since 2026-11-17): off while
// logs/nonspeech-observe.off exists, or with config nonSpeechObserve.on:false unless logs/nonspeech-observe.on exists
const nsobs = createNsObserve({ cfg, logsDir: LOGS });
// review R8: no start line while off (the bridge's output stays as before); the mark file turns it on later without one
if (nsobs.on()) { const s = nsobs.status(); console.log(`ai-bridge: nonspeech observe ${nsobs.on() ? 'ON' : 'off'} (config nonSpeechObserve.on, default on; file ${MARK_NSOBS_OFF} / ${MARK_NSOBS} in ${LOGS}), aReportFixed ${s.aReportFixed}, budget ${s.budgetMs} ms, memory database ${s.memsql ? 'on (the default: no AIPlayers/memsql.off; SQLite read beside the files)' : 'off (AIPlayers/memsql.off found: files only)'}`); }
// ---- 기억 SQLite B8 (design-v3 3.3, design v1 6.1): the read switch memSqlRead — off, shadow (answer from the files,
// read and compare the database), on (the default since 2026-11-25: answer from the database when every check passes, else the files). config memSqlRead
// "off" | "shadow" | "on"; the mark files logs/memsql-read.off / .on / .shadow win (in that order; read on every call, no
// restart); logs/memsql-read.compare with on: also compare. Off: memsql-read.mjs is never imported, nothing printed, no
// mem_src / memdb_note (the bytes of before); the first decision in another mode prints "ai-bridge: memory sqlite read <mode>".
const memRead = {
  mode: () => (fs.existsSync(path.join(LOGS, 'memsql-read.off')) ? 'off' : fs.existsSync(path.join(LOGS, 'memsql-read.on')) ? 'on'
    : fs.existsSync(path.join(LOGS, 'memsql-read.shadow')) ? 'shadow' : ['off', 'shadow', 'on'].includes(cfg.memSqlRead) ? cfg.memSqlRead : 'on'),
  compare: () => fs.existsSync(path.join(LOGS, 'memsql-read.compare')),
  logsDir: LOGS, state: new Map(),
};
// ---- what lasts past a join (lasting.mjs): on unless config lasting.on:false or logs/lasting.off exists (read on every call)
const lasting = createLasting({ root: cfg.aiPlayers, logsDir: LOGS, names: Object.fromEntries(Object.entries(MEMBERS).map(([id, m]) => [id, m.name])),
  on: () => cfg.lasting?.on !== false && !fs.existsSync(path.join(LOGS, 'lasting.off')) });
console.log(`ai-bridge: lasting state ${lasting.on() ? 'ON' : 'off'} (config lasting.on, default on; file lasting.off in ${LOGS}), file <AIPlayers>/<world>/lasting.json`);
// ---- the role check (role-check.mjs): on unless config roleCheck.on:false or logs/role-check.off exists (read on every
// call). TEST ONLY: AI_BRIDGE_FAKE_ROLE_CHECK=<module> replaces the checker's call (default export: async (system, turn,
// ms, {model, effort}) -> {ok, text, ms, err}); with a fake CLI and no fake checker there is no checker (the check is off).
const FAKE_ROLE_CHECK = process.env.AI_BRIDGE_FAKE_ROLE_CHECK ? (await import(pathToFileURL(path.resolve(process.env.AI_BRIDGE_FAKE_ROLE_CHECK)).href)).default : null;
const roleCheck = createRoleCheck({ lasting, logsDir: LOGS, cfg: cfg.roleCheck, call: FAKE_ROLE_CHECK || (FAKE_CHAT ? null : undefined),
  on: () => cfg.roleCheck?.on !== false && !fs.existsSync(path.join(LOGS, 'role-check.off')) });
console.log(`ai-bridge: role check ${roleCheck.on() ? 'ON' : 'off'} (config roleCheck.on, default on; file role-check.off in ${LOGS}), model ${roleCheck.settings().model} effort ${roleCheck.settings().effort}, limit ${roleCheck.settings().timeoutSec} s, list role-check-list.md`);
const plan = createPlan({ MEMBERS, cfg, SEATS, VIA_CLI, FAKE_CHAT, adapters, game, briefFor, busy, preflight, log, recallLog, lat, p90Sec, DEADLINE_SEC, selector, promptDump, front, lastJoin, nsobs, memRead, memTime: MEM_TIME, lasting, roleCheck });
// 기지범위LLM S3: one judgement call (judge.mjs), its own log
const judgeLog = (o) => fs.appendFileSync(path.join(LOGS, 'judge.jsonl'), JSON.stringify({ t: new Date().toISOString(), ...o }) + '\n');
const judge = createJudge({ MEMBERS, cfg, FAKE_CHAT, adapters, busy, preflight, log: judgeLog });

const server = http.createServer(async (req, res) => {
  const send = (status, o) => { res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' }); res.end(JSON.stringify(o)); };
  try {
    if (req.method === 'GET' && req.url === '/v1/health') return send(200, health());
    if (req.method === 'POST' && req.url === '/v1/plan') {
      const recvAt = Date.now();   // the decision's deadline counts from here
      // the body's bytes are joined before decoding: a Korean letter split over two chunks must not break (a report over 64 KB)
      const parts = [];
      for await (const c of req) parts.push(typeof c === 'string' ? Buffer.from(c) : c);
      const raw = Buffer.concat(parts).toString('utf8');
      const body = JSON.parse(raw || '{}');
      let finished = false, gone = false;
      // The mod gave up (closed the connection): stop this decision and kill this member's CLI only (members and CLIs
      // are 1:1); the other members' calls go on.
      res.on('close', () => {
        if (finished) return;
        gone = true;
        const bin = MEMBERS[body.member]?.cli && adapters.bins[MEMBERS[body.member].cli];
        for (const c of childrenOf(running, bin)) killTree(c.pid);
      });
      const { status, out } = await plan(body, recvAt, () => gone);
      finished = true;
      return send(status, out);
    }
    if (req.method === 'POST' && req.url === '/v1/judge') {
      const recvAt = Date.now();
      const parts = [];
      for await (const c of req) parts.push(typeof c === 'string' ? Buffer.from(c) : c);
      const body = JSON.parse(Buffer.concat(parts).toString('utf8') || '{}');
      let finished = false, gone = false;
      res.on('close', () => { if (!finished) gone = true; });   // judge.mjs: the CLI is not killed, the result is logged and dropped
      const { status, out } = await judge(body, recvAt, () => gone);
      finished = true;
      return send(status, out);
    }
    const nf = errNotFound();
    send(nf.status, nf.out);
  } catch (e) {
    const be = errBridge(e);
    send(be.status, be.out);
  }
});

// Members to check at start: all four, or AI_BRIDGE_MEMBERS=claude,gemini
const startMembers = (process.env.AI_BRIDGE_MEMBERS || Object.keys(MEMBERS).join(',')).split(',').map((x) => x.trim()).filter((x) => MEMBERS[x]);
if (!FAKE_CHAT) for (const id of startMembers) { await authCheck(id); state[id].authAt = Date.now(); await quotaCheck(id, true); }
const h = health();
for (const id of startMembers) {
  const m = h.members[id];
  console.log(`ai-bridge: ${id} (${m.cli}) found=${m.found} login=${m.login} auth=${m.authMethod} subscription=${m.subscription} usage=${JSON.stringify(m.windows)} ${m.skip ? 'SKIP ' + m.skipWhy : 'ok'} ${m.quotaNote}`);
}
log({ event: 'start', members: startMembers, health: h, game_graph: gameDir, memory_index: !!cfg.memoryIndex, recall: !!cfg.recall, prompt_select: !!selector?.on(), prompt_select_switches: selector?.switches() || null, prompt_select_brief: selector?.brief || null, mem_front: front.on(), mem_front_chat: front.chatOn(), mem_front_status: front.status(), agents: cfg.agents, seats: SEATS });
server.listen(PORT, '127.0.0.1', () => console.log(`ai-bridge listening on http://127.0.0.1:${server.address().port}`));   // PORT 0 (judge-run --start-bridge 0): the port the system gave
