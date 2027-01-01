// assemble.test.mjs — the one assembly of the first input (assemble.mjs), no CLI, no LLM:
//  1. plan.mjs decisions (assemble-drive.mjs: host_said, goal_done, back_up, periodic; no side block / every prefetched block
//     and the lasting block) keep a single fixed brief hash across scenes and match their 4-zone golden hashes;
//  2. assemble() = the reference assembly below (original inline order plus recent game answers), byte for byte, on the
//     live reports with their memory, every order of present blocks, the selection on / brief whole / off;
//  3. a selection that throws: the whole brief and the report as they are, sel null, selErr, the error;
//  4. Tools/prompt-compare/rebuild.mjs loads this assemble.mjs from the tree and its scene rebuild goes through it, giving
//     what its lines for a tree without it give;
//  5. selected goal_stalled / valuable scenes and sleep/use report fields.
// Run: node test/assemble.test.mjs   (needs the game graph: KG_DATA or Tools/knowledge/data)
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { findGame, createMemoryOpener, clockAbs, withQueryGuide } from '../memory.mjs';
import { viewForCall } from '../select-retrieve.mjs';
import { cutReport, BIG_CHARS } from '../select-report.mjs';
import { createSelector } from '../select.mjs';
import { composeBrief, splitBrief, stripSoloCoop } from '../select-brief.mjs';
import { createItemNames } from '../item-names.mjs';
import { reportTurn } from '../recall-loop.mjs';
import { assemble, BLOCK_ORDER } from '../assemble.mjs';
import { drive, liveWorld, liveReports, briefRawOf, SCENES, W, NOW } from './assemble-drive.mjs';
import { makePlanBody, makeSideBundle, goalFrom, eventsFrom } from './report-fixture.mjs';
import { loadTree, rebuildScene } from '../../prompt-compare/rebuild.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
let fails = 0, checks = 0;
const ok = (c, what, extra = '') => { checks++; if (!c) { fails++; console.log(`  [FAIL] ${what}${extra ? `\n         ${extra}` : ''}`); } else console.log(`  [OK] ${what}`); };
const { game } = findGame();
if (!game) { console.log('assemble: needs the game graph (KG_DATA)'); process.exit(2); }
const itemNames = createItemNames(game);
const sections = JSON.parse(fs.readFileSync(path.join(HERE, '../brief-sections.json'), 'utf8'));
const split = splitBrief(withQueryGuide(fs.readFileSync(path.join(HERE, '../brief.md'), 'utf8')), sections);
const maintenance = itemNames.translateText(split.chunks.find((c) => c.id === 'b.do.maintain')?.text || '', { protectQuotes: false });
ok(maintenance.includes('폐품 조각+재료') && !maintenance.includes('폐품 조각와'), 'salvage names the scrap and returned materials');
ok(split.ok && split.whole.split('\n').length === 169 && split.chunks.length === 86
  && split.chunks.every(({ id, raw }, i) => raw.startsWith(sections.chunks[i].start)
    && raw.split('\n').length === (id === 'b.lasting' ? 7 : sections.chunks[i].lines)), 'brief: 169 lines, all 86 chunk starts and lengths');
{ // the row of the base facilities gone goes with the reports that have them, never in the fixed part
  const of = (world) => composeBrief(split, { report: { wake: { trigger: 'periodic' }, state: { world } }, name: 'Claude' }), head = '- state.world.base_gone(있을 때):';
  const some = of({ base_gone: ['f1 Furnace'] }), none = of({ base_gone: [] });
  ok(some.varying.includes(head) && some.fields.includes('b.f.base_gone') && !none.varying.includes(head) && !some.brief.includes(head) && some.brief === none.brief, 'b.f.base_gone: only with a report that has base_gone'); }

// ---- 1. the decisions against the 4-zone golden hashes on assemble-drive.mjs
const GOLDEN = {
  'host_said/none': '0329a11139492fd7', 'goal_done/none': '1961425b29cdf654', 'back_up/none': '9cc87874f6103f73', 'periodic/none': '89ae98764147e7fe',
  'host_said/all': '983f7a25457df7e8', 'goal_done/all': '4db36a8b2d709562', 'back_up/all': 'ad92680a195666a2', 'periodic/all': '02123e78136107c3',
};
const hash = (x) => crypto.createHash('sha256').update(`${x.brief}\n===== TURN =====\n${x.turn}`).digest('hex').slice(0, 16);
const hashText = (s) => crypto.createHash('sha256').update(s).digest('hex').slice(0, 16);
const D = await drive();
const briefHashes = new Set(D.map((x) => hashText(x.brief)));
ok(D.length === 8 && briefHashes.size === 1, `plan.mjs 8 scenes share one fixed system brief hash (${[...briefHashes].join(',')})`);
ok(D[0].brief.includes('"n:구리 광석"') && D[0].brief.includes('보고·기억에 나온 이름 그대로, 띄어쓰기·괄호 포함')
  && !/CopperOre|ObjectID|한글 이름은 빠진다/.test(D[0].brief), 'the fixed brief uses the names shown in the report and memory');
const rules = D[0].brief;
ok(/기다릴 이유가 있거나.*쉴 때.*호스트 대기 지시는 order follow\..*안전·약속.*다른 일.*다른 사건이 없으면 약 2분.*hold\+order defer\/drop/.test(rules)
  && rules.includes('goal 없이 {"decision":"hold","for":{...}}로 적으며, 손에 들기인 goal.do:"hold"(item 필요)와 별개다')
  && rules.includes('대기는 goal이 아닌 decision:"hold"')
  && !rules.includes('cook의 mode=take')
  && /수확이 목적이면 동료 작업과 겹치지 않는 대상 작물.*farm harvest.*harvest는 다 자란 칸 0이면 즉시 종료\(60초 내 익을 작물 있으면 곁 대기\)\. 기지 밭 전체가 확인된 상태에서 ripe=0이고 60초 넘게 남았으면\(또는 익을 예정 없음\) 접수 단계에서 거절된다/.test(rules)
  && rules.includes('keep=그대로 둠(가방 조각은 내가 가짐), share=장비 상자(타 멤버 사용), unused=[안 씀] 상자(공용)')
  && rules.includes('여러 품목과 share·unused 표시된 가방 장비를 본 기지 상자에 정리할 때 {"do":"store"} 한 단계로 일괄 처리된다'),
  'selected brief keeps neutral hold distinction, timed harvest facts, gear meanings, and batch store facts');
ok(/만피여도 실제 회복 효과와 가방 보유량, 현재 기지 상자의 동료 몫 제외 가용량.*회복 음식과 치유 물약.*실제 가방에 들어온 수량 기준.*확인량은 동료 몫 포함·가용량은 제외.*가방 조리식은 재료별 회복 효과까지 반영/.test(rules)
  && !rules.includes('한 품목으로 필요한 만큼') && !rules.includes('별도 take 단계로'),
  'selected brief gives recovery supply facts and legend without prescriptive step procedures');
ok(/예약 결과\(prefetched\)와 최근 게임 조회도 이미 확인.*"how".*새로 본 제작대.*다른 용도.*묶음 중 새 대상/.test(rules)
  && /set\/keep\/hold\/ask 답에 "prefetch".*\[질의\]를 넣으면.*한 번.*3번.*이번에 보인 ID만.*"recall_keep":\["g1"\].*다음부터 3번/.test(rules),
  'selected brief counts prior answers, allows new questions and distinguishes reservation from extension');
{
  const coopChunk = split.chunks.find((c) => c.id === 'b.f.coop')?.text || '';
  const includesAll = (...facts) => facts.every(fact => coopChunk.includes(fact));
  ok(includesAll('progress[]', '(at)', '(dist)', '(now)', 'next: []', '생략 미확인', 'more', 'summary:true'),
    'b.f.coop distinguishes progress, missing next steps and summary rows');
  ok(includesAll('need(', '현재 접속', 'escort는 전원', 'help는 1', 'accept(', '정원 남은 active', '첫 수락 즉시')
    && !coopChunk.includes('start('), 'b.f.coop covers capacity, immediate escort start and mid-join');
  ok(includesAll('notify(', '파트너→요청자', '요청자→파트너', '전원 비상', '"all"'),
    'b.f.coop describes role-based routing and emergency broadcast');
  ok(includesAll('hold', '깨움', '부활', '무덤 회수', '행동을 그대로', '다시 깨우지', 'say', '대화에 남'),
    'b.f.coop describes wake events and chat retained on unchanged replies');
  ok(includesAll('정상 follow', '귀환', '철수', '단일 to', '깨우지'),
    'b.f.coop describes normal follow and the wake exceptions');
}
for (const x of D) {
  const k = `${x.label}/${x.blocks ? 'all' : 'none'}`;
  const got = hash(x);
  ok(got === GOLDEN[k], `plan.mjs ${k}: brief + turn matches golden (${got})`);
  const rep = JSON.parse(x.turn.split('이번 구간 보고(JSON):\n')[1].split('\n')[0]);
  ok(rep && rep.wake?.trigger === x.label && Array.isArray(rep.timeline) && !!rep.state?.work && !!rep.state?.body && !!rep.state?.world && !!rep.recent,
    `plan.mjs ${k}: sent report in turn is 4-zone (wake/timeline/state/recent)`);
  ok(rep.state.body.me.bag['나무 곡괭이'] === 4 && !('WoodMiningPick' in rep.state.body.me.bag),
    `plan.mjs ${k}: bag keys in the sent report use display names`);
}
{ const t = D.find((x) => x.label === 'goal_done' && x.blocks).turn;
  ok(t.includes('세운 목표 "craft 구리 곡괭이 1 station:구리 작업대@-44,16'), 'the quoted plan in memory uses display names');
  const at = ['prefetched (지난 판단', 'memory front block (goal_done)', `carried failures of ${W}/claude`, 'lasting block of claude'].map((s) => t.indexOf(s));
  ok(at.every((i, k) => i > 0 && (k === 0 || i > at[k - 1])), `the blocks in the turn, in order: prefetch, front, carried failures, lasting (${at.join(',')})`); }

// ---- 2. independent reference assembly
function ref({ selector, body, briefOf, pk, report, ctx, name, noSearch, recvAt, blocks, searchNote, lastingBlock }) {
  let brief = briefOf(), prefetched = '';
  if (blocks.pf) prefetched = blocks.pf;
  if (blocks.front) prefetched = prefetched ? `${prefetched}\n\n${blocks.front}` : blocks.front;
  let sel = null, selErr = '', turnBody = body, facts = '', lead = '', numberLast = false;
  if (selector?.on()) {
    try {
      sel = selector.select({ pk, report, view: ctx?.view || null, name, hostName: ctx?.store.meta().hostName || '', prefetched: !!prefetched, recall: !noSearch, mem: ctx, nowSec: recvAt / 1000, stock: body.stock, goalFacts: body.goal_facts, eventsFacts: body.events_facts, gearFacts: body.gear_facts, vitalsFacts: body.vitals_facts, worldFacts: body.world_facts, obsFacts: body.obs_facts });
      turnBody = { ...body, report: sel.report }; facts = sel.facts;
      if (sel.brief) brief = sel.brief;
      if (sel.split) { lead = sel.varying || ''; numberLast = true; }
    } catch (e) { sel = null; turnBody = body; facts = ''; lead = ''; numberLast = false; brief = briefOf(); selErr = String(e?.stack || e).slice(0, 300); }
  }
  if (!sel) brief = stripSoloCoop(brief, turnBody?.report);
  if (blocks.recentGame) prefetched = prefetched ? `${prefetched}\n\n${blocks.recentGame}` : blocks.recentGame;
  if (blocks.lastjoin) prefetched = prefetched ? `${prefetched}\n\n${blocks.lastjoin}` : blocks.lastjoin;
  const carried = blocks.failCarried; if (carried) prefetched = prefetched ? `${prefetched}\n\n${carried}` : carried;
  const baseTurn = reportTurn(turnBody, { time: ctx ? clockAbs(recvAt / 1000, true) : '', prefetched, searchNote, facts, lead, numberLast, lasting: lastingBlock });
  return { brief, turn: baseTurn, prefetched, sel, selErr, turnBody, facts };
}
const T = fs.mkdtempSync(path.join(os.tmpdir(), 'assemble-test-'));
const root = liveWorld(path.join(T, 'AIPlayers'), game);
const LIVE = liveReports(), briefRaw = briefRawOf(), whole = briefRaw.split('{{name}}').join('Claude');
{
  const body = { report_id: 1, goal_rev: 2, report: { state: { world: { host: { name: 'CopperOre' } }, body: { me: { bag: { Wood: 2 } } } } } };
  const a = assemble({ body, itemNames, brief: whole, blocks: { front: 'p:CopperOre Wood' },
    searchNote: 'find CopperBar', resultChain: 'g:gather:Wood', lasting: 'lasting Wood' });
  ok(a.brief.includes('"n:구리 광석"') && a.brief.includes('폐품 조각+재료 30~49% 회수') && a.turn.includes('"나무":2')
    && a.turn.includes('g:gather:나무\n\np:CopperOre 나무\n\nfind 구리 주괴\n\nlasting Wood'),
    'the brief ignores player collisions, the turn localizes facts and memory and preserves lasting');
  ok(a.turnBody === body && body.report.state.body.me.bag.Wood === 2 && a.facts === 'g:gather:Wood' && a.prefetched === 'p:CopperOre Wood',
    'observation still receives the original report, facts and prefetched blocks');
}
const openMemory = createMemoryOpener(viewForCall);
const noMs = (l) => (l ? { ...l, ms: 0 } : l);
const sameOut = (a, b) => a.brief === b.brief && a.turn === b.turn && a.prefetched === b.prefetched && a.selErr === b.selErr && a.facts === b.facts
  && JSON.stringify(a.turnBody) === JSON.stringify(b.turnBody) && !!a.sel === !!b.sel && JSON.stringify(noMs(a.sel?.log)) === JSON.stringify(noMs(b.sel?.log));
// every subset of the blocks (each block's text names it)
const SUBSETS = Array.from({ length: 2 ** BLOCK_ORDER.length }, (_, m) => Object.fromEntries(BLOCK_ORDER.filter((_, i) => m & (1 << i)).map((k) => [k, `${k} block\n두 줄`])));
const CFGS = [['selection on', {}], ['brief whole', { selectBrief: false }], ['selection off', { selectCut: false, selectFacts: false, selectBrief: false }]];
const bagRules = (text) => text.includes('{"do":"store"}') && text.includes('{"do":"store","where":"base"}') && text.includes('{"do":"store","where":"base:main"}')
  && text.includes('{"do":"store","item":')
  && text.split('탐험할 때는 물을 메워 건널 벽 블록을 조금 들고 다니면 좋다.').length === 2
  && text.includes('store는 잠근 품목·남은 계획 사용분·이 계획 꺼냄분·장비를 뺀 나머지를 보관한다. state.body.lock은 지금 잠근 품목. 가방에 든 남의 몫과 진행 중인 작업(시설 옮기기·기지 넓히기·벽 되메우기·장비 수리)에 쓸 만큼도 남는다.')
  && text.includes('chest:x,y를 지목하면 그 상자에, area:x,y,크기·base:area:x,y,크기를 지목하면 그 구역 안 상자에만 넣는다(자리가 없으면 막힘).')
  && text.includes('답에 "lock":{"품목":남길 수|true(전부)|false(풀기)}를 함께 적어 잠글 수 있다. 잠금은 풀 때까지 유지되고 같은 답의 store에도 적용된다. 잠그지 않은 음식·회복약·벽 블록은 store 때 상자로 들어간다.')
  && text.includes('가방 장비의 share·unused 표시는 단독 이동 없이 본 기지 일괄 store 단계에서 옮겨지며')
  && text.includes('(코드: 맡기기)는 프로그램이 동료 몫을 공용 상자에 돌려놓는 단계다')
  && text.includes('(코드: 정리)는 네가 선택한 일괄 store를 품목별로 나눈 단계다')
  && text.includes('take의 slot은 꺼낼 상자의 출발 칸 번호(0부터)') && text.includes('가방 물건의 slot은 bag_slots 번호')
  && text.includes('본 기지 경계 15칸 이내, 전초기지 제외') && text.includes('비장비 칸 우선 교환·사용 뒤 원래 칸 자동 복원')
  && !/me\.bag_tidy|bag_sort|tidy_put|stash|지목 무시|200개|빠른 쌓기|기본 자동 보관|초과분 자동 보관|밖에서는 귀환 후 실행|본 기지에서만 실행|들던 장비 가방 이동·미복원/.test(text);
let n = 0, bad = [];
for (const [label, rid, trigger] of SCENES) {
  const report = structuredClone(LIVE[rid].report);
  report.wake = { ...(report.wake || {}), trigger };
  const body = makePlanBody({ member: 'claude', world: W, report_id: +rid.slice(1), goal_rev: 22, report, sides: makeSideBundle(report, {}, { include: ['goal_facts', 'events_facts'] }) });
  const ctx = openMemory({ root, world: W, member: 'claude', game, report, goalFacts: body.goal_facts, eventsFacts: body.events_facts, recvAt: NOW * 1000, joinEnd: false, includeReportView: true, reportId: body.report_id });
  ctx.memTime = true;
  const pk = `${W}/claude`;
  for (const [cl, cfg] of CFGS) {
    for (const blocks of SUBSETS) for (const lastingBlock of ['', 'lasting block']) for (const noSearch of [false, true]) {
      const searchNote = noSearch ? '이번 판단에는 기억 찾아보기(recall)를 쓸 수 없다(x).' : '';
      const s1 = createSelector({ game, briefRaw, cfg, logsDir: null }), s2 = createSelector({ game, briefRaw, cfg, logsDir: null });
      for (const s of [s1, s2]) s.note(pk, { goal: { do: 'craft' } });
      const o = ref({ selector: s1, body, briefOf: () => whole, pk, report, ctx, name: 'Claude', noSearch, recvAt: NOW * 1000, blocks, searchNote, lastingBlock });
      const a = assemble({ selector: s2, body, brief: whole, searchNote, lasting: lastingBlock, blocks },
        { pk, report, view: ctx.view || null, name: 'Claude', hostName: ctx.store.meta().hostName || '', recall: !noSearch, mem: ctx, nowSec: NOW, stock: body.stock, goalFacts: body.goal_facts, eventsFacts: body.events_facts });
      n++; if (!sameOut(a, o) || a.error || !bagRules(a.brief)) bad.push(`${label} ${cl} ${Object.keys(blocks).join('+') || '-'} ${lastingBlock ? 'lasting' : ''} ${noSearch ? 'nosearch' : ''}`);
    }
  }
}
ok(!bad.length && n === SCENES.length * CFGS.length * SUBSETS.length * 4, `assemble = reference: ${n} cases (4 triggers × selection on / brief whole / off × ${SUBSETS.length} block sets × lasting × search), brief, turn, prefetched, sent report, facts, selection log`, bad.slice(0, 5).join(' | '));
{ const report = LIVE.r12.report, body = { report_id: 12, goal_rev: 22, report };
  const flag = (blocks) => { let f; assemble({ selector: { on: () => true, select: (x) => { f = x.prefetched; return { report, facts: '', brief: '', varying: '', split: false, log: {} }; } }, body, brief: whole, blocks }, { report }); return f; };
  ok(flag({ pf: 'p' }) === true && flag({ front: 'f' }) === true && flag({ recentGame: 'r', lastjoin: 'l', failCarried: 'c' }) === false && flag({}) === false, 'only prefetch and front set the selection prefetched flag'); }

// ---- 3. a selection that throws: as with the selection off (the old fallback), and the log's selErr
{ const report = LIVE.r14.report, body = { report_id: 14, goal_rev: 22, report };
  const boom = { on: () => true, select: () => { throw new Error('boom in select'); } };
  const blocks = { pf: 'pf', recentGame: 'rg', lastjoin: 'lj' };
  const a = assemble({ selector: boom, body, brief: whole, searchNote: 'note', lasting: 'L', blocks }, { report });
  const o = ref({ selector: boom, body, briefOf: () => whole, pk: '', report, ctx: null, name: 'Claude', noSearch: true, recvAt: NOW * 1000, blocks, searchNote: 'note', lastingBlock: 'L' });
  ok(a.sel === null && a.brief === stripSoloCoop(whole, report) && !a.brief.includes('coop') && a.turn === reportTurn(body, { prefetched: 'pf\n\nrg\n\nlj', searchNote: 'note', lasting: 'L' }) && a.turnBody === body && a.facts === '',
    'a selection that throws: sel null, whole brief minus coop for solo, the report as it is in the turn');
  const aMulti = assemble({ selector: null, body, brief: whole }, { report, multiMember: true });
  ok(aMulti.brief === whole && aMulti.brief.includes('- state.world.team.coop'),
    'assemble with selector null and multiMember: true keeps coop block on solo report');
  ok(/boom in select/.test(a.selErr) && a.selErr.length <= 300 && a.error?.message === 'boom in select' && a.selErr.split('\n')[0] === o.selErr.split('\n')[0] && sameOut({ ...a, selErr: '' }, { ...o, selErr: '' }), `selErr (the stack's head, ≤ 300) and the error; the rest as the old fallback (${a.selErr.split('\n')[0]})`);
  const s = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  const b2 = { report_id: 3, goal_rev: 1, report: 'not an object' };
  const x = assemble({ selector: s, body: b2, brief: whole }, { report: b2.report });
  ok(x.sel === null && /the report is not an object/.test(x.selErr) && x.brief === whole && x.turn === reportTurn(b2, {}), 'select.mjs\'s own throw (a report that is not an object): the same fallback'); }

// ---- 4. rebuild.mjs: single assembly path through the tree's assemble.mjs
{ const REPO = path.resolve(HERE, '..', '..', '..');
  const t = await loadTree(REPO, null);
  ok(t.asm && t.asm.assemble === assemble, 'rebuild.mjs loadTree: the tree\'s assemble.mjs, the very function plan.mjs calls');
  let calls = 0; const spy = { ...t, asm: { assemble: (o, si) => { calls++; return t.asm.assemble(o, si); } } };
  const report = structuredClone(LIVE.r12.report);
  const sc = { world: W, member: 'claude', name: 'Claude', report_id: 12, goal_rev: 22, recvAt: NOW * 1000, mem_state: null,
    select_in: { on: true, switches: { cut: true, facts: true, brief: true }, memTime: true, joinEnd: false, view0: null, hostName: '', lastKinds: ['craft'], prefetchedFlag: true, recall: true, nowSec: NOW },
    blocks: { pf: 'pf block', front: '', failCarried: 'carried', searchNote: 'note', lasting: 'lasting' }, body: { report } };
  const r1 = await rebuildScene(spy, T, 'x', sc);
  const directSel = createSelector({ game: null, briefRaw, cfg: { promptSelect: true, selectCut: true, selectFacts: true, selectBrief: true }, logsDir: null });
  directSel.note(`${W}/claude`, { plan: [{ do: 'craft' }] });
  const d1 = assemble({ selector: directSel, body: { report_id: 12, goal_rev: 22, report }, brief: whole, searchNote: 'note', lasting: 'lasting', blocks: { pf: 'pf block', front: '', lastjoin: '', failCarried: 'carried' } },
    { pk: `${W}/claude`, report, view: null, name: 'Claude', hostName: '', recall: true, mem: null, nowSec: NOW, stock: undefined, goalFacts: undefined });
  ok(calls === 1 && r1.brief === d1.brief && r1.turn === d1.turn && JSON.stringify(r1.chunks) === JSON.stringify(d1.sel?.log?.varying_ids || d1.sel?.log?.sections || null) && r1.turn.includes('pf block\n\ncarried'), `rebuildScene goes through assemble once and matches direct assemble (${r1.turn.length} chars)`);
  let threw = false; try { await rebuildScene({ ...t, asm: null }, T, 'x', sc); } catch { threw = true; }
  ok(threw, 'rebuildScene rejects a tree without assemble.mjs');
  const recent = await rebuildScene(t, T, 'x', { ...sc, blocks: { ...sc.blocks, front: 'front', recentGame: '최근 게임 조회' } });
  ok(recent.turn === r1.turn.replace('pf block\n\ncarried', 'pf block\n\nfront\n\n최근 게임 조회\n\ncarried'),
    'new scene rebuilds recent answers after front, old scenes remain unchanged');
  const off = { ...sc, select_in: { ...sc.select_in, on: false } };
  const r2 = await rebuildScene(spy, T, 'x', off);
  const d2 = assemble({ selector: null, body: { report_id: 12, goal_rev: 22, report }, brief: whole, searchNote: 'note', lasting: 'lasting', blocks: { pf: 'pf block', front: '', lastjoin: '', failCarried: 'carried' } },
    { pk: `${W}/claude`, report, view: null, name: 'Claude', hostName: '', recall: true, mem: null, nowSec: NOW, stock: undefined, goalFacts: undefined });
  ok(calls === 2 && r2.brief === d2.brief && r2.turn === d2.turn && r2.chunks === null, 'and with the selection off'); }

// ---- 5. selected goal_stalled (ExecBlocked / Unconfirmed), valuable selection, and new report fields
{
  const sel = createSelector({ game, briefRaw, cfg: {}, logsDir: null });
  for (const present of [true, false]) {
    const report = structuredClone(LIVE.r12.report);
    if (present) report.state.work.goal_ground = { tiles: 1, in_view: 1, ground: 'GroundMossBlock' };
    const a = assemble({ selector: sel, body: { member: 'claude', world: W, report_id: 90, goal_rev: 22, report }, brief: whole, itemNames },
      { pk: W + '/claude', report, view: null, name: 'Claude', hostName: 'Luminous', recall: true, mem: null, nowSec: NOW,
        goalFacts: goalFrom(report), eventsFacts: eventsFrom(report) });
    ok(a.sel?.split && a.sel.log.varying_ids.includes('b.f.goal_ground') === present
      && a.turn.includes('- state.work.goal_ground(있을 때):') === present
      && a.turn.includes('"ground":"이끼 덩굴 바닥"') === present
      && !a.brief.includes('state.work.goal_ground'), 'goal_ground description and translated value follow field presence: ' + present);
  }
  const stalledCases = [
    {
      name: 'ExecBlocked',
      outcome: 'blocked',
      basis: '재료 부족(CopperBar 0/2)',
      stopped: { at: 'craft CopperMiningPick 1', why: '붙잡힘', left: ['give CopperMiningPick 1 host'] },
    },
    {
      name: 'Unconfirmed',
      outcome: 'unknown',
      basis: '사용 입력 뒤 결과 미확인',
      stopped: { at: 'use HealingPotion 1', why: '붙잡힘', left: ['home'] },
    },
  ];
  for (const sc of stalledCases) {
    const report = structuredClone(LIVE.r12.report);
    report.wake = { trigger: 'goal_stalled' };
    report.timeline = [{ kind: 'step_end', ago_s: 0, step: sc.stopped.at, outcome: sc.outcome, basis: sc.basis }];
    report.state.work.plan = { stopped: sc.stopped };
    const body = { member: 'claude', world: W, report_id: 91, goal_rev: 23, report, goal_facts: goalFrom(report), events_facts: eventsFrom(report) };
    const a = assemble({ selector: sel, body, brief: whole, searchNote: '', lasting: '', blocks: {} },
      { pk: `${W}/claude`, report, view: null, name: 'Claude', hostName: 'Luminous', recall: true, mem: null, nowSec: NOW, goalFacts: body.goal_facts, eventsFacts: body.events_facts });
    ok(a.sel?.split === true && a.sel.log.varying_ids.includes('b.r.stalled')
      && a.turn.includes('- goal_stalled는 목표가 막혔거나 실행 결과를 확인하지 못해 끝났다는 뜻이다. timeline step_end에서 결과·까닭')
      && !a.brief.includes('- goal_stalled는 목표가 막혔거나')
      && a.brief.includes('step.stop 병기 시 결과 수용 후 다음 단계로'),
      `goal_stalled (${sc.name}): selected brief exposes stalled rule in varying`);
  }
  const rv = structuredClone(LIVE.r12.report);
  rv.wake = { trigger: 'host_said' };
  rv.state.work.host_orders = [{ id: 99, text: '@Claude 값진 광석 보이면 알려 줘', ago_s: 2, state: '받음', active: true }];
  const av = assemble({ selector: sel, body: { member: 'claude', world: W, report_id: 92, goal_rev: 24, report: rv }, brief: whole, blocks: {} },
    { pk: `${W}/claude`, report: rv, view: null, name: 'Claude', hostName: 'Luminous', recall: true, mem: null, nowSec: NOW, goalFacts: goalFrom(rv), eventsFacts: eventsFrom(rv) });
  ok(av.sel?.split === true && av.sel.log.varying_ids.includes('b.valuable')
    && av.turn.includes('기본은 광석·귀중품·희귀 재료, 보유 최고 채굴 도구보다 낮은 광석은 희귀 이상만; 계획 품목은 상시 알림')
    && av.turn.includes('알림 전용, 채집은 gather·goto로 지정')
    && !av.sel.varying.includes('행동 판단기'),
    'valuable selected scene exposes valuable section without legacy judge wording');

  const rNew = structuredClone(LIVE.r12.report);
  rNew.state.world.can_do = { ...(rNew.state.world.can_do || {}), sleep: true };
  rNew.state.body.inventory_actions = {
    ...(rNew.state.body.inventory_actions || {}),
    bag_slots: [{ slot: 0, item: 'HealingPotion', count: 2, usable: true }, { slot: 1, item: 'WoodMiningPick', count: 1 }],
    operations: ['equip', 'unequip', 'hold', 'store', 'take', 'drop', 'give', 'use'],
  };
  const piece = 'A'.repeat(310);
  const line = piece + '[머리 착용] 부서짐(0/90) — ①수리 ScrapPart 5(아는 수리대 없음, 식으로 계산) · 가진 ScrapPart 가방 0·상자 몫 0·무덤 0 → 5 모자람'
    + ' ②분해 뒤 수리: 분해할 후보 없음 ③이것 분해 뒤 새로: ScrapPart +10 ④새로 CopperBar 6(가방 0·상자 몫 0) ⑤수리대 짓기 Wood 15(가방 0·상자 몫 0)';
  const setLine = `묶음: 닳은 2부위 수리 ScrapPart 5(가진 ScrapPart 가방 0·상자 몫 0·무덤 0) · 분해로 얻을 수 있는 것 +0(가방 후보) · 닳은 것 분해 +11(${piece}·CopperPantsArmor)`;
  rNew.state.body.maintain_options = [line, setLine, ...Array.from({ length: 8 }, (_, i) => '기타'.repeat(180) + i)];
  const cut = cutReport(rNew, {}).report.state.body.maintain_options;
  ok(JSON.stringify(rNew.state.body.maintain_options).length > BIG_CHARS && cut.length < 10 && cut[0] === line && cut[1] === setLine,
    'cutReport shortens the list and preserves both selected lines over 300 characters');
  const aNew = assemble({ selector: sel, body: { member: 'claude', world: W, report_id: 93, goal_rev: 25, report: rNew }, brief: whole, blocks: {} },
    { pk: `${W}/claude`, report: rNew, view: null, name: 'Claude', hostName: 'Luminous', recall: true, mem: null, nowSec: NOW, goalFacts: goalFrom(rNew), eventsFacts: eventsFrom(rNew) });
  const sentRep = JSON.parse(aNew.turn.split('이번 구간 보고(JSON):\n')[1].split('\n')[0]);
  const sentOptions = sentRep.state.body.maintain_options;
  ok(sentOptions[0] === line && sentOptions[1] === setLine, 'assemble carries both long maintain_options lines intact');
  ok(aNew.sel?.split === true
    && sentRep.state?.world?.can_do?.sleep === true
    && sentRep.state?.body?.inventory_actions?.bag_slots?.[0]?.usable === true
    && sentRep.state?.body?.inventory_actions?.operations?.includes('use')
    && aNew.brief.includes('sleep: 시야 안 내/빈 침대 있으면 true')
    && aNew.brief.includes('usable:true는 use 입력 가능 품목')
    && aNew.brief.includes('goal.do 조작(operations; use 포함)')
    && !('sleep' in (LIVE.r12.report.state?.world?.can_do || {})),
    'separate input test carries can_do.sleep, bag_slots[].usable, and operations use while keeping past fixtures intact');
}

fs.rmSync(T, { recursive: true, force: true });
console.log(fails ? `${fails} of ${checks} CHECKS FAILED` : `ALL ${checks} CHECKS OK`);
process.exit(fails ? 1 : 0);
