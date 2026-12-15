// F7 uses the same event windows, host input and scripted answers with every bridge under comparison.
import fs from 'node:fs';
import path from 'node:path';

const lines = file => fs.existsSync(file) ? fs.readFileSync(file, 'utf8').trim().split(/\r?\n/).filter(Boolean).map(s => JSON.parse(s)) : [];
export async function driveF7(T, kg, bridge = new URL('../', import.meta.url)) {
  const [{ createPlan }, { createFront }, { createSelector }, { createFailRecheck }, { FileStore, findGame }, { briefRawOf }, { goalFrom }, { eventsFrom }, { vitalsFrom }] =
    await Promise.all(['plan', 'front', 'select', 'fail-recheck', 'memstore', 'test/assemble-drive', 'test/goal-fixture', 'test/events-fixture', 'test/vitals-fixture']
      .map(name => import(new URL(name + '.mjs', bridge))));
  const { game } = findGame(kg), briefRaw = briefRawOf();
  if (!game) throw new Error('F7 needs the real game graph (KG_DATA)');
  const seven = lines(new URL('./fixtures/fail-recheck/f7-7b.jsonl', import.meta.url));
  const { world, sess, run } = seven[0], target = seven.find((e) => e.id === 540).d;
  const [x, y] = target.tile;

  // 7b P7bR Claude events 538–543 have no way-memory. Surround the excerpt with synthetic attempts.
  // The earlier planting gives a success at 540's tile. Only a later, separate NoStand makes 540 persistent.
  const events = [];
  function attempt(id, play, key, mode, acts, failure = null) {
    const s = id < 538 ? 'ba417e10' : sess, r = `${s}.${id}`, t = 1796891096 + play;
    const row = (kind, offset, d) => events.push({ id: id + offset, world, char: 'claude', sess: s, run: r, t: t + offset,
      play: play + offset, src: kind === 'goal_start' ? 'llm' : 'game', kind, d });
    const source = `llm:claude#${id}`, [kind, item = ''] = key.split(':'), end = failure ? 2 : 1;
    const step = { key, count: 1, start: 0, ...(mode ? { mode, where: 'farm' } : {}) };
    row('goal_start', 0, { ...step, source });
    if (failure) row('act', 1, failure);
    row('goal_end', end, { ...step, run: r, sess: s, kind, item, source: 'llm', source_raw: source,
      outcome: failure ? 'blocked' : 'completed', tile: [13, -7], play0: play, play1: play + end, t0: t, t1: t + end,
      secs: end, got: -1, resets: 0, ...(kind === 'smelt' ? { took: 1 } : { acts }) });
  }
  attempt(488, 100, 'farm:RootSeed', 'plant', [{ act: 'farm.plant', item: 'RootSeed', where: 'farm', ok: 1, fail: 0, tiles: [[x, y]] }]);
  for (let i = 0; i < 24; i++) attempt(490 + i * 2, 200 + i * 100, 'smelt:IronBar');
  events.push(...seven);
  attempt(544, 3120, 'farm:HeartBerrySeed', 'plant', [{ act: 'farm.plant', item: 'HeartBerrySeed', where: 'farm', ok: 0, fail: 1, tiles: [] }],
    { v: 1, act: 'farm.plant', key: 'farm:HeartBerrySeed', item: 'HeartBerrySeed', step_item: 'HeartBerrySeed', res: 'fail',
      target: { type: 'tile', name: '심을 칸', where: 'farm' }, tile: [x, y], state: { tileset: 'Dirt', dug: true }, why: '옆에 설 칸 없음', why_code: 'no_reach' });

  const qGoal = { q: 'goal', key: 'g:farm:RootSeed' }, near = { q: 'near', place: 'here', radius: 24, show: ['goal'] };
  const follow = { q: 'follow', id: `r:${run}` }, rule = { q: 'game', op: 'rule', target: '심기' };
  const goal = { do: 'farm', mode: 'harvest', where: 'tile:15,-7', count: 1 };
  const reply = (answer) => ({ ok: true, text: JSON.stringify(answer), ms: 1, detail: '' });
  const cases = [];
  async function check(rid, options = {}) {
    const { direct = null, cut = false, original = false, cleared = false, area = null, entry = false, prefetch = false } = options;
    const input = original ? seven : area ? area.events : events;
    const root = path.join(T, `f7-${rid}`), dir = path.join(root, world, 'claude');
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(path.join(dir, 'exp_state.json'), JSON.stringify({ play: 3500 }));
    fs.writeFileSync(path.join(dir, 'known.json'), JSON.stringify({ seenId: [], heldId: [] }));
    fs.writeFileSync(path.join(dir, 'events.jsonl'), input.map((e) => JSON.stringify(e)).join('\n') + '\n');
    if (!original && !area) fs.writeFileSync(path.join(dir, 'way-memory.json'), JSON.stringify({
      version: 1, id: [1], kind: [2], x: [x], y: [y], key: [`farm:plant:${x},${y}`], reason: [23],
      blocks: ['옆에 설 칸 없음'], firstUnix: [1796894217], lastUnix: [1796894217],
      released: [cleared], releasedBy: [cleared ? 'map' : ''], releasedUnix: [cleared ? 1796894300 : 0],
    }));
    const turns = [], queries = area ? area.queries : original ? [follow, rule] : [qGoal, direct ? near : follow, rule];
    const answer = area?.goal ?? goal;
    const env = { MEM_FRONT: '1', MEM_FRONT_NEW: '1', MEM_FRONT_GATE_N: '1' };
    if (cut) env.MEM_FRONT_N = area ? 'follow:0' : 'follow:1';
    if (entry) env.MEM_FRONT_ENTRY_MAX = '340';
    if (options.safe) env.MEM_FRONT_SAFE_MAX = '1000';
    const front = createFront({ logsDir: root, readKey: false, env,
      gate: async () => ({ ok: true, pPast: 1, pGame: 1, ms: 1 }), call: async () => reply({ recall: queries }) });
    const responses = [];
    let log, warming = prefetch;
    const plan = createPlan({
      MEMBERS: { claude: { cli: 'claude', name: 'Claude' } }, cfg: { aiPlayers: root, prefetchTtlMin: 30, memoryIndex: true, recall: true },
      game, memTime: true, selector: area?.synthetic ? null : createSelector({ game, briefRaw }), briefFor: () => briefRaw.replaceAll('{{name}}', 'Claude'),
      front, failRecheck: createFailRecheck({ logsDir: root }), busy: new Set(), DEADLINE_SEC: 120, p90Sec: () => 10, lat: { claude: [] },
      preflight: { check: async () => ({ found: true, login: true, subscriptionOk: true }) }, log: p => { log = p; }, recallLog: () => {},
      call: async (member, brief, turn) => {
        if (warming) return reply({ for: { report: rid - 1, goal_rev: 1 }, decision: 'hold', prefetch: [{ q: 'follow', id: 'e:543' }] });
        turns.push(turn);
        const a = direct && turns.length === 1 ? { decision: 'recall', recall: [{ q: 'follow', id: 'e:' + direct }] }
          : { for: { report: rid, goal_rev: 1 }, decision: 'set', goal: answer };
        responses.push(a);
        return reply(a);
      },
    });
    if (prefetch) {
      await plan({ member: 'claude', world, report_id: rid - 1, goal_rev: 1, report: { wake: { trigger: 'periodic' }, timeline: [], state: { work: { goal_now: { text: '없음', by: 'none' } }, body: { me: { hp: '100/100', tile: '0,0' } }, world: {} }, recent: {} } });
      warming = false;
    }
    const report = {
      wake: { trigger: 'host_said' },
      timeline: area ? [{ kind: 'event', seq: 1, ago_s: 1, text: area.evidence }] : [],
      state: {
        work: {
          goal_now: { text: '없음', by: 'none' },
          host_orders: [{ id: 1, text: area?.text ?? '@Claude 네가 거둔 자리에 다시 심어 줘', active: true, ago_s: 2, state: '받음' }],
        },
        body: { me: { tile: '6,-11', hp: '124/124' } },
        world: {},
      },
      recent: {},
    };
    const gf = goalFrom(report, area?.eventFailRefs ? { shown_fail_refs: area.eventFailRefs } : {});
    const ef = eventsFrom(report);
    const body = { member: 'claude', world, report_id: rid, goal_rev: 1, report,
      goal_facts: gf, events_facts: ef, vitals_facts: vitalsFrom(report) };
    const { out } = await plan(body);
    const f = lines(path.join(root, 'fail-recheck.jsonl')).find(l => l.report_id === rid), auto = lines(path.join(root, 'front.jsonl')).at(-1);
    const turn = turns[direct ? 1 : 0] || '', first = turns[0] || '';
    const source = { body, queries, env, input: [...input], prefetch, selector: !area?.synthetic, goal: answer, direct,
      way: lines(path.join(dir, 'way-memory.json')) };
    cases.push({ rid, ...options, source, responses, turn, first, turns, queries, out, f, log, auto, goal: answer, run, target, x, y,
      store: () => FileStore.open({ root, world, member: 'claude', game }) });
  }
  await check(60, { original: true });
  await check(61, { direct: 541 });
  await check(62, { direct: 540 });
  await check(63);
  await check(64, { cut: true });
  attempt(547, 3380, 'farm', 'harvest', [{ act: 'farm.harvest', item: '', where: 'farm', ok: 1, fail: 0, tiles: [[x, y]] }]);
  await check(65, { direct: 541, cleared: true });
  // A named seed can be excluded because of its ground. A second, synthetic itemless
  // harvest exercises the mode check with the selector's own farm instructions disabled.
  const success = { q: 'goal', key: 'g:farm' };
  const details = { q: 'follow', id: 'r:' + sess + '.544', rel: 'act' };
  function area(synthetic = false) {
    const mode = synthetic ? 'harvest' : 'plant', item = synthetic ? '' : 'RootSeed';
    const ground = synthetic ? 'Dirt' : 'Crystal', why = synthetic ? '범위 안 된 칸 0' : '범위 안 심을 빈 칸 0';
    const step = { key: item ? 'farm:' + item : 'farm', mode, item, count: 0, start: 0, where: 'rect:9,-6,10,-4' };
    const r = sess + '.544';
    const row = (id, kind, d) => ({ id, kind, sess, run: r, world, char: 'claude', t: 1796894100 + id - 544, play: 3100 + id - 544, src: kind === 'goal_start' ? 'llm' : 'game', d });
    const events = [...seven,
      row(544, 'goal_start', { ...step, source: 'llm:claude#4' }),
      row(545, 'act', { v: 1, key: step.key, act: 'farm.' + mode, item, step_item: item, res: 'fail', tile: [9, -6],
        target: { type: 'area', name: '범위', where: step.where }, state: { cut: { [ground]: 1 }, cut_tiles: [[9, -6, ground]] },
        why: why + '(한 칸 제외)', why_code: '0' }),
      row(546, 'goal_end', { ...step, run: r, sess, source: 'llm', source_raw: 'llm:claude#4', outcome: 'blocked',
        tile: [7, -8], play0: 3100, play1: 3102, secs: 2, got: -1, resets: 0 })];
    return { events, synthetic, text: '@Claude 지난 일 얼마나 했어?', evidence: why + ' · ' + ground,
      goal: { do: 'farm', mode, where: step.where, ...(item ? { item } : {}) }, queries: [success, rule] };
  }
  const seed = area();
  await check(66, { area: { ...seed, queries: [rule] } });
  await check(67, { area: seed });
  await check(68, { area: { ...seed, queries: [success, details, rule] } });
  await check(69, { area: { ...seed, queries: [success, details, rule] }, cut: true });
  await check(70, { area: { ...seed, queries: [rule] }, direct: 543 });
  await check(71, { area: { ...seed, text: '@Claude 심기 RootSeed 2칸이라고 했어?' } });
  await check(72, { area: area(true) });
  await check(73, { area: { ...seed, queries: [rule] }, prefetch: true });
  await check(74, { area: { ...seed, text: '@Claude 네가 거둔 자리가 어디야?' }, entry: true });
  const chat = { id: 547, world, sess, char: 'claude', src: 'host', t: 1796894120, play: 3120, kind: 'chat',
    d: { from: 'Luminous', role: 'host', text: '심기 RootSeed 2칸', tile: [7, -8] } };
  await check(75, { area: { ...seed, events: [...seed.events, chat], queries: [success, { q: 'follow', id: 'e:547' }, rule] } });
  await check(76, { area: { ...seed, queries: [success, { q: 'follow', id: 'e:546' }, rule] } });
  await check(77, { area: { ...seed, queries: [success, { q: 'follow', id: 'e:543' }, rule] }, safe: true });
  await check(78, { area: { ...seed, text: '@Claude 심기 RootSeed 2칸이라고 했어?',
    evidence: '목표 막힘: 농사 심기 RootSeed · where=rect:9,-6,10,-4 — 범위 안 심을 빈 칸 0(한 칸 제외, Crystal)',
    eventFailRefs: [{ id: 545 }] } });
  return cases;
}
