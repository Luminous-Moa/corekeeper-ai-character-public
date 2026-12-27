// Offline comparison of 7b, 9a and both K1 captures. No bridge server, API client or model invocation.
// node Tools/ai-bridge/test/memory-recall-replay.mjs --stage base --tree <archive-or-worktree> --design <design-v2> --out <replay>
// The tree is one whose front asks its queries in one call (createFront({ call })), as the captures were made.
// Repeat with --stage a1|a2|b|write --against <prior stage>. --tree can also point at Tools/. Set KG_DATA for K1.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { parseArgs, isDeepStrictEqual } from 'node:util';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { inputs, sources, read, sha } from './memory-recall-history.mjs';
import { normalizeFrontLog } from './front-log.mjs';
import { frequency } from './memory-recall-frequency.mjs';
import { quantities } from './memory-recall-checks.mjs';
import { report, measures } from './memory-recall-report.mjs';

async function loadTree(tree) {
  const root = path.resolve(tree);
  const tools = path.basename(root).toLowerCase() === 'tools' ? root : path.join(root, 'Tools');
  const dir = path.join(tools, 'ai-bridge');
  const mod = { tpl: read(path.join(dir, 'brief.md')) };
  for (const [key, name] of Object.entries({ ms: 'memstore', sql: 'memstore-db', kg: '../knowledge/kg', mem: 'memory',
    scene: 'scene-record', derive: 'memderive', asm: 'assemble', sel: 'select', ret: 'select-retrieve',
    sb: 'select-brief', stock: 'stock', last: 'lastjoin', front: 'front', loop: 'recall-loop', fail: 'fail-recheck',
    dump: '../prompt-compare/facts' })) {
    mod[key] = await import(pathToFileURL(path.join(dir, name + '.mjs')).href);
  }
  const ref = path.resolve(tools, '../ref');
  mod.tree = { tools, ref: fs.existsSync(ref) ? read(ref).trim() : null, codeHash: mod.scene.codeHashOf(dir) };
  return mod;
}

// The K1 dump contains the selected report and brief, not the raw scene. Reuse just those parts
// and the original non-memory text. Rebuild the automatic block and the index independently.
function k1Inputs(m, row) {
  const { turn, brief } = m.dump.splitPromptParts(read(row.source.prompt));
  const { plan, front, index, events, key } = row;
  assert.equal(brief.length, plan.sys_chars);
  assert.equal(turn.length, plan.calls[0].chars);
  const marker = '이번 구간 보고(JSON):\n';
  const [lead, rest] = turn.split(marker);
  const [json] = rest.split('\n');
  const report = JSON.parse(json);
  const text = events.at(-1).d.text;
  assert.equal(text, front.utt);
  const isFourZone = report && typeof report === 'object' && report.wake && Array.isArray(report.timeline) && report.state && report.recent;
  const orders = isFourZone
    ? (Array.isArray(report.state?.work?.host_orders) ? report.state.work.host_orders : [])
    : [
        ...(report.host_order && typeof report.host_order === 'object' ? [report.host_order] : []),
        ...(Array.isArray(report.host_orders_open) ? report.host_orders_open : []),
      ];
  const hostOrder = orders.find(o => o?.text === text) ?? orders[0];
  assert.equal(hostOrder?.text, text);
  const chats = isFourZone
    ? [
        ...(Array.isArray(report.timeline) ? report.timeline.filter(x => x?.kind === 'chat') : []),
        ...(Array.isArray(report.recent?.chat) ? report.recent.chat : []),
      ]
    : (Array.isArray(report.chat) ? report.chat : []);
  assert(chats.some(c => c.to_me && c.host && c.text === text));
  const start = turn.indexOf(index);
  assert(start >= 0 && turn.indexOf(index, start + 1) < 0);
  const frontStart = start + index.length + 2;
  const frozen = turn.slice(frontStart, frontStart + front.inject_chars);
  const [searchNote, lasting] = turn.slice(frontStart + frozen.length + 2).split('\n\n');
  assert(searchNote.startsWith('이번 판단') && lasting.startsWith('오래 가는 것'));
  // A v6 order fixture supplies only the original instruction. No unrecorded side data is asserted.
  const order = { ...hostOrder, is_cmd: false, goal: null, unix: events.at(-1).t };
  const goal_facts = { v: 6, now: null, last: null, stopped: null, shown_fail_refs: [], plan_now: null, recent_first: null, last_decision: null,
    plan: [], latest_order_id: order.id, orders: [order] };
  const reportForBridge = isFourZone ? report : {
    wake: { trigger: report.trigger || 'host_said', ...(report.slim ? { slim: true } : {}) },
    timeline: [],
    state: {
      work: {
        ...(orders.length ? { host_orders: orders } : {}),
        ...(report.goal_now ? { goal_now: report.goal_now } : report.goal ? { goal_now: { text: report.goal.text || '없음', by: report.goal.by || 'none' } } : {}),
        ...(report.plan ? { plan: report.plan } : {}),
      },
      body: { ...(report.me ? { me: report.me } : {}) },
      world: {
        ...(report.base ? { base: report.base } : {}),
        ...(report.chests ? { chests: report.chests } : {}),
        ...(report.places ? { places: report.places } : {}),
        ...(report.host ? { host: report.host } : {}),
      },
    },
    recent: {
      ...(chats.length ? { chat: chats } : {}),
      ...(report.experience ? { experience: report.experience } : {}),
    },
  };
  const body = { report_id: key.report, goal_rev: plan.goal_rev, report: reportForBridge, goal_facts };
  const sel = { report, split: true, brief, varying: lead.slice(0, -2) };
  const fixed = { body, brief, selector: { on: () => true, select: () => sel }, searchNote, lasting };
  const control = m.asm.assemble({ ...fixed, index, blocks: { front: frozen } });
  assert.equal(control.turn === turn, true, row.id + ' selected report reconstruction');
  return { body, fixed, frozen, original: { turn, brief }, name: 'Claude', tile: events.at(-1).d.tile };
}

function prepare(m, row, game, scratch) {
  const { sc, key, id } = row;
  const { world, member, recvAt } = key;
  const si = sc?.select_in;
  Object.assign(m.derive.LINKS, si?.links ?? { spatial: true, text: true, heard: true });
  const inp = sc ? { body: sc.body, name: sc.name, tile: sc.mem_state.tile, frozen: sc.blocks.front, original: sc.out } : k1Inputs(m, row);
  const { body, name, tile } = inp;
  const side = { goalFacts: body.goal_facts, eventsFacts: body.events_facts, gearFacts: body.gear_facts,
    vitalsFacts: body.vitals_facts, worldFacts: body.world_facts, obsFacts: body.obs_facts };
  const { store, db, fileIndex, scope } = sources(m, row, game, scratch);
  const ctx = m.mem.contextOf(store, { world, member, game, tile }, undefined, !!db);
  ctx.recvAt = recvAt;
  ctx.memTime = !!row.plan.mem_time;
  ctx.baseChests = m.stock.baseChestKeys(body.stock);
  if (db) ctx.dbSince = db.since;
  if (sc) {
    assert.deepEqual(m.scene.viewToJson(ctx.view), si.view0, id + ' disclosed view');
    assert.equal(ctx.dbSince, si.dbSince);
    assert.equal(ctx.play, sc.mem_state.play);
    if (si.widened_at_memory) ctx.view = m.ret.viewForCall(game, ctx.view, body.report, side.goalFacts, side.eventsFacts, side.obsFacts);
  }
  const utterance = m.front.hostUtterance(body.report, member, m.front.DEFAULT_MEMBERS, side);
  assert.equal(utterance, row.front.utt, id + ' original addressee');
  const index = m.mem.memoryIndex(ctx);
  const nowSec = m.sel.asOfSec(body, recvAt);
  const pk = `${world}/${member}`;
  const select = { pk, report: body.report, view: ctx.view, name, hostName: store.meta().hostName, recall: si?.recall ?? true,
    mem: ctx, nowSec, stock: body.stock, ...side };
  const exclusions = [];
  if (!sc) exclusions.push('장면·수신 시각 원본 없음. 기록된 선별 보고와 v6 지시 대조 입력 사용', '당시 기지·공간 파일 및 보고 확장 공개 범위 미확인');
  if (!db) exclusions.push('DB 사본 없음. 파일 사건만 사용, 공유 대화·공개 지식 미측정');
  if (scope.lostMarks) exclusions.push(`후속 갱신 공간 표식 ${scope.lostMarks}건 제외`);
  exclusions.push('당시 공유 밭 파일 없음');
  Object.assign(scope, { kind: 'partial', exclusions, events: store.meta().count, spatial: db ? 'as-of observations and retained marks' : null,
    sharedFarm: null, publicView: sc ? 'verified against scene' : db ? 'as-of grants only' : null, chat: db ? 'as-of audience' : null,
    assembly: sc ? 'current selector' : 'selected K1 report + v6 instruction fixture',
    indexMatchesOriginal: index === (sc?.blocks.index ?? row.index) });
  const sideBundle = typeof m.sel.readSideBundle === 'function' ? m.sel.readSideBundle(body, body.report) : null;
  if (sideBundle) select.side = sideBundle;
  return { ...inp, ctx, side, sideBundle, select, index, scope, fileIndex, db };
}

// Reuse the recorded gate aggregate and model text, including empty query arrays. All callbacks
// are local. An unexpected gate outcome or a different query list invalidates the pairing.
export async function replayQuery(m, row, p, all) {
  const { key, front: f, plan, id } = row;
  const { member, world, report, recvAt } = key;
  const source = f.reuse ? all.find(r => r.key.plate === key.plate && r.key.session === key.session &&
    r.key.member === member && r.key.report === f.reuse.report_id && r.key.recvAt < recvAt)?.front : f;
  assert(source && source.gate_n > 0 && source.gate_got === source.gate_n, id + ' gate');
  const saved = normalizeFrontLog(source);
  let clock = recvAt, gate = 0, queryCalls = 0;
  const fr = m.front.createFront({ env: {}, readKey: false, now: () => clock,
    cfg: { memFront: true, memFrontNew: true, memFrontGateN: saved.gate_n, memFrontSafeMax: saved.inject_max ?? 40000 },
    gate: async () => { gate++; return { ok: true, pPast: saved.past, pGame: saved.game, ps: saved.ps }; },
    call: async () => { queryCalls++; return { ok: !!saved.query_gen_raw, text: saved.query_gen_raw, ms: saved.query_gen_ms }; } });
  const args = { member, name: p.name, world, reportId: report, ctx: p.ctx, report: p.body.report, ...p.side, recallOk: !plan.no_search };
  if (f.reuse) {
    clock -= f.reuse.ago_ms;
    await fr.run({ ...args, reportId: f.reuse.report_id });
    clock = recvAt;
  }
  const result = await fr.run(args);
  assert.equal(gate, saved.gate_n, id + ' gate callback count');
  assert.equal(queryCalls, Number(saved.query_gen_ms != null), id + ' query model callback count');
  assert.equal(result.log?.error, undefined, id + ' front error');
  assert.equal(result.log?.need, f.need, id + ' gate verdict');
  assert.equal(result.log?.why, f.why, id + ' gate reason');
  assert.equal(result.log?.reuse?.report_id, f.reuse?.report_id, id + ' memo source');
  assert.deepEqual(result.log.queries, f.queries, id + ' saved queries');
  return { ...result, settings: fr.status() };
}

function assemble(m, row, p, block) {
  const { sc, id } = row;
  if (!sc) return m.asm.assemble({ ...p.fixed, index: p.index, blocks: { front: block } });
  const { select_in: si, blocks: b, lastjoin_in: lj } = sc;
  assert(!b.pf && !b.failCarried, id + ' requires a prior-decision block');
  const raw = m.tpl.replace(/\[\[index\]\]([\s\S]*?)\[\[\/index\]\]/g, si.memoryIndex ? '$1' : '')
    .replace(/\[\[noindex\]\]([\s\S]*?)\[\[\/noindex\]\]/g, si.memoryIndex ? '' : '$1');
  const briefRaw = si.memTime ? m.mem.withTimeHelp(raw, '- when ago_min:') : raw;
  const sw = si.switches;
  const selector = si.on ? m.sel.createSelector({ game: p.ctx.game, briefRaw, cfg: {
    promptSelect: true, selectCut: sw.cut, selectFacts: sw.facts, selectBrief: sw.brief } }) : null;
  if (si.lastKinds?.length) selector.note(p.select.pk, { plan: si.lastKinds.map(k => ({ do: k })) });
  const whole = briefRaw.replaceAll('{{name}}', p.name);
  const brief = m.sb.isSlim(p.body.report) ? m.sb.slimBrief(whole) : whole;
  const lastjoin = si.joinEnd && lj ? m.last.lastJoinHint({ ev: p.ctx.store.rows(), report: p.body.report,
    nowSec: p.select.nowSec, hostName: p.select.hostName, ...lj }).block : '';
  const chain = m.fail.resultHostChain({ store: p.ctx.store, report: p.body.report, goalFacts: p.side.goalFacts,
    nowSec: p.select.nowSec, hostName: p.select.hostName });
  const a = m.asm.assemble({ selector, body: p.body, brief, index: p.index, searchNote: b.searchNote,
    lasting: b.lasting, resultChain: chain, blocks: { front: block, lastjoin } }, p.select);
  if (a.error) throw a.error;
  return a;
}

// The plan log retains the decision payload. Only K1 reasked, and its first response survives
// as the exact goal/plan fields in the recheck log; the second answer survives as raw text.
async function replayAnswers(m, row, p, baseTurn, { frontRefs = [], reportRefs = [], reportNoWayChests = [] } = {}) {
  const { key, plan, recheck } = row;
  const { world, member, recvAt, report: reportId } = key;
  const first = recheck ? { decision: 'set', ...recheck.first } : plan.answer;
  assert(first && plan.calls.length === (recheck ? 2 : 1), row.id);
  let cursor = 0, clock = recvAt + row.front.total_ms;
  const chat = async () => {
    const i = cursor++, call = plan.calls[i];
    if (!call) return { ok: false, detail: 'no captured answer' };
    clock += call.ms;
    return { ok: call.ok, ms: call.ms, text: i === 0 ? JSON.stringify(first) : recheck.reask_answer };
  };
  const options = { chat, baseTurn, recvAt, deadlineMs: 120000, budget: 2, now: () => clock };
  const loop = await m.loop.recallLoop({ ...options, noSearch: plan.no_search,
    runQueries: () => { throw new Error(row.id + ' unexpected direct lookup'); } });
  assert(!loop.error && loop.answer, row.id + ' invalid saved decision');
  const shown = typeof m.fail.collectShown === 'function'
    ? m.fail.collectShown({ world, member, reportRefs, frontRefs, rounds: loop.rounds, reportNoWayChests })
    : null;
  const fail = await m.fail.createFailRecheck({ now: options.now }).run({
    ...options, loop, member, world, reportId, ctx: p.ctx, trigger: 'host_said', hostName: p.select.hostName,
    ...(shown ? { shown } : {}),
    ...(p.sideBundle?.world?.noPathLive ? { noPathLive: p.sideBundle.world.noPathLive } : {}),
    ...(p.sideBundle?.world?.peerBaseLive ? { peerBaseLive: p.sideBundle.world.peerBaseLive } : {}),
  });
  const log = fail?.log;
  if (log?.error) throw new Error(row.id + ' ' + log.error);
  return { calls: cursor, direct: loop.rounds.length, groups: log?.groups ?? [], present: log?.present ?? 0,
    asked_groups: log?.asked_groups ?? [], reasked: !!log?.reasked, answerSource: recheck ? 'fail-recheck.first goal/plan + reask_answer' : 'plan.answer' };
}

// Compare the same event scope directly. A DB-only nearby section or a later shared plot
// must not be treated as an extra fact in one of the event streams.
function parity(m, row, p) {
  if (!p.db) return null;
  const fi = p.fileIndex, di = p.db.cache.index;
  const mismatch = (a, b) => !isDeepStrictEqual(a, b);
  const eventDiff = fi.ev.filter((e, i) => mismatch(e, di.ev[i])).map(e => e.id);
  const runDiff = [...fi.runs].filter(([run, u]) => mismatch(u, di.runs.get(run))).map(([run]) => run);
  const queries = row.front.queries ?? [];
  const narrow = idx => {
    const state = { play: p.ctx.play, dir: p.ctx.store.dir, member: p.ctx.member, view: p.ctx.view, known: p.ctx.store.known() };
    const ctx = m.mem.contextOf(new m.ms.FileStore(idx, state), p.ctx, undefined, false);
    ctx.recvAt = p.ctx.recvAt;
    ctx.dbSince = p.ctx.dbSince;
    ctx.memTime = p.ctx.memTime;
    const opt = { maxQ: queries.length, sections: false, autoSpeech: true,
      wantTiles: m.front.wantTilesFor?.(p.body.report, p.ctx.member, undefined, { ...p.side, game: p.ctx.game }) ?? false };
    return m.mem.runQueries(ctx, queries, opt);
  };
  const file = narrow(fi), database = narrow(di);
  return { events: [fi.ev.length, di.ev.length], runs: [fi.runs.size, di.runs.size],
    eventDiff, runDiff, outputEqual: !mismatch(file, database), outputHash: sha(file.text) };
}

function replayIdentity(row, gameHash) {
  return sha(JSON.stringify([row.key, row.source.eventsHash, row.front, row.plan, row.recheck, row.sc, gameHash]));
}

async function run(opts) {
  const { stage, tree, out, design, labels } = opts;
  const against = opts.against ?? ({ a1: 'base', a2: 'a1', b: 'a2', write: 'b' })[stage];
  const stages = ['base', 'a1', 'a2', 'b', 'write'];
  assert(stages.includes(stage) && (!against || stages.includes(against) && stages.indexOf(against) < stages.indexOf(stage)),
    '--stage base|a1|a2|b|write [--against earlier-stage]');
  const keys = {};
  let quantityInput;
  for (const name of ['정답표.md', '수량-입력.json']) {
    const bytes = fs.readFileSync(path.join(design, name));
    const hash = sha(bytes);
    assert(read(path.join(design, '정답표.sha256')).split(/\r?\n/).some(line => line.trim() === hash + '  ' + name), name + ' changed');
    keys[name] = hash;
    if (name === '수량-입력.json') quantityInput = JSON.parse(bytes.toString('utf8').replace(/^\uFEFF/, ''));
  }
  const all = inputs(opts);
  const dir = path.join(out, stage);
  fs.mkdirSync(dir, { recursive: true });
  const reviewed = path.join(out, 'C-labels.json');
  if (stage === 'base' || labels) frequency(all, out, labels ?? (fs.existsSync(reviewed) ? reviewed : null));
  const m = await loadTree(tree);
  const prior = against && JSON.parse(read(path.join(out, against, 'report.json')));
  if (prior) assert.deepEqual(keys, prior.keys, 'answer sheet differs from the comparison stage');
  const rows = [], games = new Map(), kg = {}, dbHashes = {};
  const scratch = fs.mkdtempSync(path.join(dir, 'cut-'));
  let quantity = null;
  try {
    if (stage === 'b' || stage === 'write') quantity = quantities(m, quantityInput, scratch);
    for (const row of all.filter(x => x.selected)) {
      const plate = row.key.plate;
      if (!(plate in dbHashes)) {
        const file = path.join(row.home, 'memory.sqlite');
        dbHashes[plate] = fs.existsSync(file) ? sha(fs.readFileSync(file)) : null;
      }
      if (prior?.dbHashes) assert.equal(prior.dbHashes[plate], dbHashes[plate], plate + ' DB archive changed');
      const gameDir = row.sc ? path.join(row.root, 'kg-data') : process.env.KG_DATA;
      assert(gameDir, 'Set KG_DATA to the game knowledge directory');
      if (!games.has(gameDir)) {
        const game = m.ms.loadGame(gameDir);
        assert(game, 'missing game graph ' + gameDir);
        games.set(gameDir, game);
      }
      const game = games.get(gameDir);
      if (!kg[plate]) {
        const version = read(path.join(gameDir, 'current.txt')).trim();
        kg[plate] = { gameDir, version, build: game.game.steamBuildId,
          sha256: sha(fs.readFileSync(path.join(gameDir, version, 'graph.json'))) };
      }
      if (row.sc) assert.equal(kg[plate].build, row.sc.bridge.steamBuildId);
      const p = prepare(m, row, game, scratch);
      const result = await replayQuery(m, row, p, all);
      const a = assemble(m, row, p, result.block);
      const checks = await replayAnswers(m, row, p, a.turn, { frontRefs: result.failRefs || [], reportRefs: a.failRefs || [], reportNoWayChests: a.noWayChests || [] });
      const eventParity = parity(m, row, p);
      const identity = replayIdentity(row, kg[plate].sha256);
      const previous = prior?.rows.find(x => x.id === row.id);
      if (prior) assert.equal(previous?.identity, identity, row.id + ' inputs changed between stages');
      if (previous?.source.promptHash) assert.equal(previous.source.promptHash, row.source.promptHash, row.id + ' prompt changed');
      const metrics = measures(row, p, result, a, checks, previous);
      const settings = { bridge: row.sc?.bridge ?? null, selector: row.sc?.select_in.switches ?? row.plan.select.switches,
        front: result.settings, memTime: p.ctx.memTime, links: { ...m.derive.LINKS }, joinEnd: p.fileIndex.joinEnd };
      const item = { id: row.id, key: row.key, identity, source: row.source, settings, stage, scope: p.scope, eventParity, ...metrics };
      rows.push(item);
      fs.writeFileSync(path.join(dir, row.id + '.json'), JSON.stringify({ ...item, gate: row.front, original: p.original,
        originalFront: p.frozen, savedDecision: row.plan.answer, originalRecheck: row.recheck, automatic: result.block,
        assembled: { brief: a.brief, turn: a.turn } }, null, 2) + '\n');
    }
  } finally {
    // The only transient file is created in this process's private directory.
    for (const name of fs.readdirSync(scratch)) fs.unlinkSync(path.join(scratch, name));
    fs.rmdirSync(scratch);
  }
  assert.equal(rows.length, 40);
  report(dir, { stage, against: against ?? null, created: new Date().toISOString(), node: process.version,
    tree: m.tree, keys, kg, dbHashes, externalModelCalls: 0, rows, quantity });
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url) && !process.env.NODE_TEST_CONTEXT) {
  const { values } = parseArgs({ options: Object.fromEntries(['tree', 'stage', 'out', 'design', 'against', 'live', 'labels'].map(k => [k, { type: 'string' }])) });
  for (const k of ['stage', 'tree', 'design', 'out']) assert(values[k], 'missing --' + k);
  await run({ live: 'C:/Dev/live-run', ...values });
}
