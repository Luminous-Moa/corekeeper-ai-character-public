// plan.mjs — one POST /v1/plan decision, in stages: reserve the member (busy) → preflight → memory context (index,
// prefetch, may it search) → recallLoop (the CLI calls) → after the loop (error word, prefetch kept) → envelope → logs.
// Refactor S8 (work/2026-11/2026-11-04-리팩토링/2-계획.md): moved out of bridge.mjs with the same order and values. The
// reply's keys live in protocol.mjs; the member checks in preflight.mjs; config, CLIs and the server stay in bridge.mjs.
// The memory state of the decisions (index per world/member, prefetch per world/member, last search cap) lives here.
import crypto from 'node:crypto';
import { createMemoryOpener, memoryIndex, runQueries, freezeQueries, linksFollow } from './memory.mjs';
import { recallLoop, reportTurn, PrefetchStore, usageSum, CAP_WORDS } from './recall-loop.mjs';
import { viewForCall } from './select-retrieve.mjs';
import { isSlim, slimBrief } from './select-brief.mjs';
import { shape, dropsText, cliErr, envelope, errUnknownMember, errBusy, errSpawn, errLogin, errAuth, errLimit } from './protocol.mjs';

const WORLD_RE = /^[0-9a-f]{32}$/;

// deps from bridge.mjs: the member table and config, the CLI adapters (FAKE_CHAT in the wiring test), the game graph,
// the brief, the busy set (shared with health), preflight.check, the logs, the CLI latency (lat, p90Sec), the deadline.
// selector (select.mjs, optional): prompt selection before reportTurn; promptDump(o): the developer's dump of one call's
// whole prompt (bridge.mjs; a no-op unless turned on).
// lastJoin (bridge.mjs, optional; 접속 끝 지시 처리 2026-11-15): {on(), maxGapHours()} — on: the memory index takes the
// join-end records in and the turn gets lastjoin.mjs's block; off or absent: neither (the same bytes as before).
// nsobs (nonspeech-observe.mjs, optional; off by default): the observe-only line of a call not set off by the host's words.
// memRead (bridge.mjs, optional; 기억 SQLite B8): the read switch memSqlRead {mode(), compare(), logsDir, state} — off or
// absent: the memory as before (the files; no mem_src in plan.jsonl, no memdb_note in the reply). shadow / on: memory.mjs
// hands the decision to memsql-read.mjs (the database checked, compared, or answering): plan.jsonl gets mem_src, and on
// a change of the member's state (on only) the reply gets memdb_note before recall_summary.
// lasting (lasting.mjs createLasting, optional): what lasts past a join — the turn gets its block, the answer's standing /
// direction / project / project_why are taken out (the mod never gets them) and applied to AIPlayers/<world>/lasting.json,
// plan.jsonl gets the field lasting. Absent: none of it (the same bytes as before). Given but switched off: the fields are
// still taken out of the answer, nothing else.
// roleCheck (role-check.mjs, optional; needs lasting): an answer that adds standing items is checked by a separate model
// inside the decision, and the member may be asked once more; plan.jsonl gets role_check. Absent or off: none of it.
// memTime (bridge.mjs, optional; 기억 SQLite B12): true — the decision's memory context carries ctx.memTime (the real times,
// t, lines; memrender / memquery / front read it) and plan.jsonl gets mem_time: true. false or absent: neither (as before).
export function createPlan({ MEMBERS, cfg, SEATS, VIA_CLI, FAKE_CHAT, adapters, game, briefFor, busy, preflight, log, recallLog, lat, p90Sec, DEADLINE_SEC, selector = null, promptDump = null, front = null, lastJoin = null, nsobs = null, memRead = null, memTime = false, lasting = null, roleCheck = null }) {
  const openMemory = createMemoryOpener(viewForCall, undefined, memRead);
  let lastJoinMod = null;      // lastjoin.mjs, imported the first time the switch is on
  const prefetches = new PrefetchStore(cfg.prefetchTtlMin * 60000);   // (world/member) -> {queries (frozen), atMs}
  const capHitLast = new Set();          // (world/member) whose last decision ended on the search cap (the next one: no searches)

  return async function plan(body, recvAt = Date.now(), aborted = () => false) {
    const member = body.member || 'claude';
    if (!MEMBERS[member]) return errUnknownMember(MEMBERS);
    if (busy.has(member)) return errBusy();
    busy.add(member);   // reserved before the checks, so a second report of the same member waits (409)
    try {
      // ---- preflight (preflight.mjs): login, subscription, usage
      const m = await preflight.check(member);
      const cli = MEMBERS[member].cli;
      if (!m.found) return errSpawn(cli);
      if (!m.login) return errLogin(m);
      if (!m.subscriptionOk) return errAuth(cli, m);
      if (m.skip) {
        log({ member, ok: false, error: 'limit', detail: m.skipWhy, report_id: body.report_id, trigger: body.report?.trigger });
        return errLimit(m);
      }
      // 보고 줄이기 B3 (select-brief.mjs slimBrief): a slim report's brief has the paragraph in its memory section (select.mjs adds it
      // to the selected brief); any other report: briefFor as before
      const briefOf = () => (isSlim(body.report) ? slimBrief(briefFor(member)) : briefFor(member));
      let brief = briefOf();   // the whole brief; replaced below when prompt selection is on
      // ---- memory context: this character's index and context (the world id is checked before it goes into a path)
      const report = body.report || {};
      let ctx = null, index = '', prefetched = '', pfUsed = null, memNote = '';
      const pk = `${body.world}/${member}`;
      // 접속 끝 지시 처리 (design 3.4, 검수 K2): the switch read once per call. When it changed since this member's index was
      // built, that index is dropped and built again (the index reads by appending: it would not change by itself). Only
      // the index map follows the switch — pk, the prefetches, the cap mark and the selector's state stay as they are.
      const joinEnd = !!lastJoin?.on();
      if (WORLD_RE.test(String(body.world || ''))) {
        try {
          // memall (review-merge 중-2): the memgraph links (B1 spatial / text, B4 heard) come on with the front's new path
          // only (MEM_FRONT and MEM_FRONT_NEW), for the whole decision — memory_index, prefetch, recall and the block.
          // Off: the turn of f1e55448 byte for byte, chat.jsonl or not. AI_MEMGRAPH_LINKS set fixes them instead.
          linksFollow(!!(front?.on() && front?.newOn?.()));
          ctx = openMemory({ root: cfg.aiPlayers, world: body.world, member, game, report, recvAt, joinEnd,
            includeReportView: !!(game && selector?.switches().facts), reportId: body.report_id });
          if (ctx && typeof ctx.then === 'function') ctx = await ctx;   // memSqlRead shadow / on (memsql-read.mjs); off: the context itself
          if (memTime === true && ctx) ctx.memTime = true;   // B12: before the index (now = ctx.recvAt)
          if (cfg.memoryIndex) index = memoryIndex(ctx);
        } catch (e) { ctx = null; memNote = `memory: ${String(e.message || e).slice(0, 120)}`; }
      } else memNote = 'memory: world id not usable';
      // what the last decision asked to look up for this one: used once, then dropped (re-check R2)
      const pf = ctx && cfg.recall ? prefetches.take(pk) : null;
      if (pf) {
        const r = runQueries(ctx, pf.queries);
        prefetched = `prefetched (지난 판단 ${Math.round((Date.now() - pf.atMs) / 60000)}분 전에 미리 찾음: ${pf.queries.map((q) => q?.q).join(', ')}, 그 답은 적용 여부 모름)\n${r.text}`;
        pfUsed = { queries: pf.queries, log: r.log };
      }
      // ---- the memory front (front.mjs; off by default): on a host_said report, the gate, the Opus query list and the
      // results as one block after the prefetched one. Off: nothing here runs and the turn is the same bytes as before.
      // B2 (front memFrontAll, off by default): every report but smelt_overlap (front.mjs SIT_SKIP) goes the situation
      // path; the report carries its trigger. Off: the log's mode / fallback / parallel_drop stay undefined (not written).
      let frontLog = null;
      if (front?.on()) {
        if (ctx && !aborted()) {
          // this decision's search rule (the same as noSearch below): no recall hint in the block when it cannot search
          const frontRecall = !!cfg.recall && !(capHitLast.has(pk) || (report.trigger === 'retry' && String(report.last_answer_rejected || '').includes(CAP_WORDS)));
          const fr = await front.run({ member, name: MEMBERS[member].name, world: body.world, reportId: body.report_id, ctx, report, recallOk: frontRecall });
          frontLog = fr.log;
          if (fr.block) prefetched = prefetched ? `${prefetched}\n\n${fr.block}` : fr.block;
        } else front.skip({ member, world: body.world, reportId: body.report_id, report, why: !ctx ? (memNote || 'no memory context') : 'aborted' });
      }
      // ---- may this decision search (recall), and how often
      const lastRejected = String(report.last_answer_rejected || '');
      const capRetry = capHitLast.has(pk) || (report.trigger === 'retry' && lastRejected.includes(CAP_WORDS));
      // 제련 겹침 (design 6장): a smelt_overlap report carries every fact its decision needs (the smelt_overlap field) — no search, so
      // the first call may use the deadline. A smelt_overlap merged into another trigger keeps that trigger's rule
      const overlap = report.trigger === 'smelt_overlap';
      const noSearch = !cfg.recall || !ctx || capRetry || overlap;
      const noSearchWhy = !cfg.recall ? '기억 찾아보기가 꺼져 있다' : !ctx ? '이번에는 기억을 읽을 수 없다' : capRetry ? '직전 판단이 검색 상한에서 끝나 이번 다시 묻기에는 검색이 없다' : '제련 겹침 판단은 보고의 smelt_overlap 칸의 사실로 한다';
      capHitLast.delete(pk);
      const budget = cfg.recall ? (cfg.recallBudget?.[member] ?? 2) : 0;
      const searchNote = noSearch ? `이번 판단에는 기억 찾아보기(recall)를 쓸 수 없다(${noSearchWhy}).` : `이번 판단의 기억 찾아보기(recall): 최대 ${budget}번.`;
      // ---- prompt selection (select.mjs): what of the report and the brief this call carries. Off, or any exception:
      // everything as before (the same bytes), and the log says so.
      // With the brief split (2026-11-12 plan-cache): brief = the fixed part only (the system prompt, the same bytes in
      // every call of this member, so the CLI's prompt cache holds it), and the varying part goes at the front of the
      // turn; the report-number line then goes to the end of the turn.
      let sel = null, selErr = '', turnBody = body, facts = '', lead = '', numberLast = false;
      if (selector?.on()) {
        try {
          sel = selector.select({ pk, report, view: ctx?.view || null, name: MEMBERS[member].name, hostName: ctx?.store.meta().hostName || '', prefetched: !!prefetched, recall: !!index || !noSearch, mem: ctx, nowSec: recvAt / 1000 });
          turnBody = { ...body, report: sel.report }; facts = sel.facts;
          if (sel.brief) brief = sel.brief;
          if (sel.split) { lead = sel.varying || ''; numberLast = true; }
        } catch (e) { sel = null; turnBody = body; facts = ''; lead = ''; numberLast = false; brief = briefOf(); selErr = String(e?.stack || e).slice(0, 300); }
      }
      // ---- what lasts past a join (lasting.mjs): the block for the end of the turn and the host words it carries, read
      // once per decision (a recall's later calls send the same first turn). It needs no memory context.
      const lastingOn = !!lasting?.usable(body.world);
      let lastingIn = null;
      if (lastingOn) {
        try { lastingIn = lasting.read({ world: body.world, member, nowMs: recvAt, hostName: ctx?.store.meta().hostName || '' }); }
        catch (e) { lastingIn = { block: '', skipWords: null, log: { shown: false, error: String(e?.message || e).slice(0, 200) } }; }
      }
      // ---- 접속 끝 지시 처리 (lastjoin.mjs; off by default): after the selection (its prefetched flag stays what the
      // prefetch and the front made), at the end of the prefetched blocks. Off: nothing here runs, no log field.
      let lastJoinLog;
      if (joinEnd) {
        try {
          if (ctx) {
            lastJoinMod = lastJoinMod || await import('./lastjoin.mjs');
            const lj = lastJoinMod.lastJoinHint({ ev: ctx.store.rows(), report, nowSec: recvAt / 1000, maxGapHours: lastJoin.maxGapHours(), hostName: ctx.store.meta().hostName, skipWords: lastingIn?.skipWords || null });
            lastJoinLog = lj.log;
            if (lj.block) prefetched = prefetched ? `${prefetched}\n\n${lj.block}` : lj.block;
          } else lastJoinLog = { e: null, items: 0, given: false, skipped_why: 'no_ctx' };   // 권고 6: an accepted answer now uses the hint up unseen
        } catch (e) { lastJoinLog = { e: null, items: 0, given: false, skipped_why: 'error', error: String(e?.message || e).slice(0, 200) }; }
      }
      const baseTurn = reportTurn(turnBody, { index, prefetched, searchNote, facts, lead, numberLast, lasting: lastingIn?.block || '' });
      // ---- 비발화 근거 관측 (nonspeech-observe.mjs; off by default): judged here, on the first input as built, before
      // the CLI calls; written after them. It reads only: brief, baseTurn, the selected report, the memory stay as they are.
      let nsLine = null;
      if (nsobs?.on() && report.trigger !== 'host_said') {
        try {
          const nsIn = { member, world: body.world, reportId: body.report_id, goalRev: body.goal_rev, report, sentReport: turnBody.report || {}, facts, index, prefetched, search: sel ? sel.search : null, selLog: sel ? sel.log : null, baseTurn, ctx, nowSec: recvAt / 1000 };
          if (ctx) { await nsobs.prepare(); nsLine = nsobs.judge(nsIn); } else nsLine = nsobs.skipLine(nsIn, memNote || 'no memory context');
        } catch { nsLine = null; }
      }
      const sysHash = crypto.createHash('sha256').update(brief).digest('hex').slice(0, 8);   // for the cache analysis: two calls with the same hash send the same system prompt
      if (promptDump) { try { promptDump({ member, world: body.world, report_id: body.report_id, trigger: report.trigger, brief, turn: baseTurn, sys_hash: sysHash, select: sel ? sel.log : { on: false, error: selErr || undefined } }); } catch { /* the dump never stops a decision */ } }
      // ---- the CLI calls (recall-loop.mjs)
      // each call's own time limit without touching the shared cfg (other members run at the same time)
      const chat = FAKE_CHAT ? (turn, sec) => FAKE_CHAT(member, brief, turn, sec)
        : (turn, sec) => {
          const st = SEATS[member], via = st && VIA_CLI[st.via] ? st.via : member;
          const ad = Object.create(adapters);
          ad.cfg = { ...adapters.cfg, turnTimeoutSec: sec, agents: !st ? adapters.cfg.agents : { ...adapters.cfg.agents, [via]: { model: st.model, ...(st.effort ? { effort: st.effort } : {}) } } };   // a seat on its own CLI changes only the model/effort
          if (via !== member) ad.cwd = (id, sub) => adapters.cwd(member, sub);   // the seat's own folder (no shared prompt files)
          return ad.chat(via, brief, turn);
        };
      const loop = await recallLoop({
        chat,
        runQueries: (qs, o) => runQueries(ctx, qs, o),
        baseTurn, recvAt, deadlineMs: DEADLINE_SEC * 1000, budget, p90Sec: p90Sec(member), agy: cli === 'agy', aborted, noSearch, noSearchWhy,
      });
      // ---- the role check (role-check.mjs): an answer that adds standing items is checked, and the member may be asked once
      // more inside this decision (loop then carries the second answer and its call). Never throws; null: nothing to check.
      const role = lastingOn && roleCheck?.on() ? await roleCheck.run({ loop, chat, baseTurn, budget, recvAt, deadlineMs: DEADLINE_SEC * 1000, p90Sec: p90Sec(member), agy: cli === 'agy', aborted,
        member, name: MEMBERS[member].name, world: body.world, key: pk, report, reportId: body.report_id, hostName: ctx?.store.meta().hostName || '' }) : null;
      // ---- after the loop: latency, prefetch, the error word (protocol.mjs shape/cliErr)
      for (const c of loop.calls) if (c.ok && c.ms) lat[member].push(c.ms);
      if (pf && !loop.calls.length) prefetches.giveBack(pk, pf);   // ended before any CLI call: kept for the next one
      const r = loop.last || { ok: false, text: '', ms: 0, detail: loop.detail || '' };
      const answer = loop.answer || null;
      const lastingFields = lasting && answer ? lasting.take(answer) : null;   // before shape() and the envelope: never to the mod
      if (selector && answer) { try { selector.note(pk, answer); } catch { /* never fails a decision */ } }   // its goal kinds bring their usage sections with the next reports
      const countIsDropped = [];   // 목표 수 규칙 R1: count_is values shape() removed (logged below; the answer is kept)
      const shapeDrops = [];      // 문구 BC L20: avoid / extra / step parts shape() took out (to the mod: shape_dropped → last_answer_rejected)
      const bad = loop.error ? null : shape(answer, countIsDropped, shapeDrops);
      const error = loop.error === 'cli' ? cliErr(r.detail || '') : loop.error ? loop.error : bad ? 'parse' : null;
      if (loop.capHit && error === 'parse') capHitLast.add(pk);
      const usage = usageSum(loop.calls) || r.usage;   // all calls of this decision (each sends the whole prompt again)
      // a prefetch carried by an answer that goes to the mod: frozen to this moment's tile and play time (R2)
      if (!error && loop.prefetch?.length && ctx && cfg.recall && !aborted()) prefetches.put(pk, freezeQueries(loop.prefetch, { tile: ctx.tile, play: ctx.play, ...(ctx.memTime === true ? { realNow: (ctx.recvAt > 0 ? ctx.recvAt : Date.now()) / 1000 } : {}) }));   // 기억고침묶음 1: + the real window while memTime is on
      // the lasting fields of an answer that goes to the mod are applied (the same condition as the prefetch above); the
      // notes of the block are used up once a call that carried them came back
      let lastingLog, lastingApplied = null;
      if (lastingOn) {
        lastingLog = { ...(lastingIn?.log || { shown: false }) };
        try {
          if (lastingIn?.block && loop.calls.some((c) => c.ok)) lasting.shown(pk);
          if (!error && lastingFields && !aborted()) Object.assign(lastingLog, lastingApplied = lasting.apply({ world: body.world, member, key: pk, fields: lastingFields, report, reportId: body.report_id, trigger: report.trigger, hostName: ctx?.store.meta().hostName || '', nowSec: recvAt / 1000, say: typeof answer?.say === 'string' && !!answer.say.trim() }));
        } catch (e) { lastingLog.error = String(e?.message || e).slice(0, 200); }
      }
      const roleLog = role ? role.done(lastingApplied, !error && !aborted()) : undefined;   // after the apply: the check kept on what stayed, the log line
      const totalMs = Date.now() - recvAt;
      const lastTurnChars = loop.calls.length ? loop.calls[loop.calls.length - 1].chars : baseTurn.length;
      // ---- the reply (protocol.mjs) and the logs
      const memdbNote = ctx?.memdbNote ? `[기억] ${MEMBERS[member].name}: ${ctx.memdbNote}` : undefined;   // B10: the read switch's state changed (on only)
      const shapeDropped = !error ? dropsText(shapeDrops) : undefined;   // 검수 사소 2: at most 8 lines, then '외 n개'
      const out = envelope({ error, member, cli, r, totalMs, body, answer, bad, loop, brief, lastTurnChars, usage, index, pfUsed, memdbNote, shapeDropped });
      if (memdbNote) ctx.memdbSent?.(!aborted());   // review 사소-3: the mod closed the connection — the note goes with the next decision
      log({ member, cli, model: r.model, ms: totalMs, ok: out.ok, error, world: body.world, report_id: body.report_id, goal_rev: body.goal_rev, trigger: report.trigger,
        turn_chars: out.turn_chars, prompt_chars: out.prompt_chars, answer_chars: out.answer_chars, sys_chars: brief.length, sys_hash: sysHash, usage, quota_pct: m.maxPct,
        rounds: loop.rounds.length, recall: loop.rounds.map((x, i) => ({ round: i + 1, queries: x.log, ms: x.ms })), calls: loop.calls, prefetch_used: !!pfUsed, front: frontLog ? { need: frontLog.need, why: frontLog.why, queries: frontLog.queries, inject_chars: frontLog.inject_chars, ms: frontLog.total_ms, err: frontLog.opus_err || frontLog.gate_err || frontLog.error, mode: frontLog.mode, fallback: frontLog.fallback, parallel_drop: frontLog.parallel_drop } : undefined,
        index_chars: index.length, select: sel ? sel.log : { on: false, error: selErr || undefined }, total_ms: totalMs, deadline_hit: loop.deadlineHit, cap_hit: loop.capHit, no_search: noSearch, mem_note: memNote || undefined, mem_src: ctx?.memSrc, count_is_dropped: countIsDropped.some((x) => !x.field) ? countIsDropped.filter((x) => !x.field) : undefined, maintain_where_dropped: countIsDropped.some((x) => x.field === 'where') ? countIsDropped.filter((x) => x.field === 'where') : undefined, shape_dropped: shapeDropped,
        answer: answer && { decision: answer.decision, goal: answer.goal, plan: answer.plan, order: answer.order, orders: answer.orders, problem: answer.problem, say: answer.say, step: answer.step, extra: answer.extra, avoid: answer.avoid, base: answer.base, about: answer.about, help: answer.help, stash: answer.stash, gear: answer.gear }, prefetch: loop.prefetch || undefined,
        ...(lastJoinLog ? { last_join: lastJoinLog } : {}), ...(memTime === true ? { mem_time: true } : {}), ...(lastingLog ? { lasting: lastingLog } : {}), ...(roleLog ? { role_check: roleLog } : {}) });
      if (nsLine) nsobs.write(nsLine, { loop, answer, error });
      if (loop.rounds.length || pfUsed || index) recallLog({ member, world: body.world, report_id: body.report_id, index, prefetched: pfUsed ? prefetched : undefined,
        rounds: loop.rounds.map((x) => ({ request: x.request, why: x.why, result: x.result })), prefetch: loop.prefetch || undefined });
      return { status: 200, out };
    } finally {
      busy.delete(member);
    }
  };
}
