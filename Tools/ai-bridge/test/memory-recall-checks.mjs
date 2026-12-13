// Offline evidence checks. No fixture or expected value is passed to the product query except its events and request.
import assert from 'node:assert/strict';
import path from 'node:path';

export function quantities(m, fixture, scratch) {
  assert.deepEqual(fixture.cases.map(c => c.id).sort(), ['explicit', 'implicit', 'noActs', 'noOk', 'zero']);
  return fixture.cases.map(({ id, events, expected }) => {
    // The five variants deliberately reuse the same world, session, event and run IDs.
    const index = new m.ms.MemIndex(path.join(scratch, id), null, { joinEnd: true });
    for (const e of events) index.add(e);
    const store = new m.ms.FileStore(index);
    const ctx = m.mem.contextOf(store, { world: events[0].world, member: events[0].char, game: null }, undefined, false);
    ctx.recvAt = events.at(-1).t * 1000;
    ctx.memTime = true;
    const result = m.mem.runQueries(ctx, [fixture.query]);
    const { text, log } = result;
    const chat = store.row(2).text, order = store.row(3).text;
    const attempt = text.split('\n').find(line => line.includes(`[r:${store.row(6).run}]`)) || '';
    const orderLine = text.split('\n').find(line => line.includes('[e:3]')) || '';
    const failures = [];
    if (log.length !== 1 || log[0].err || !log[0].hits) failures.push('goal lookup');
    if (chat !== events[1].d.text || order !== events[2].d.text || chat !== order ||
        expected.hostExplicit !== /15\s*칸/.test(chat) || !orderLine.includes(order) ||
        (!expected.hostExplicit && /15\s*칸/.test(orderLine))) failures.push('chat/order wording');
    if (!attempt.includes('막힘') || /완료|달성/.test(attempt) || /끝남|완료/.test(orderLine)) failures.push('blocked, not complete');
    if (expected.work != null) {
      const ratio = attempt.match(/수확\s*목표\s*(\d+)\s*\/\s*(\d+)\s*칸/);
      const left = attempt.match(/목표\s*기준\s*(\d+)\s*칸\s*남/);
      if (!ratio || +ratio[1] !== expected.work || +ratio[2] !== expected.goalCount ||
          !left || +left[1] !== expected.remaining || /미상/.test(attempt)) failures.push('work/goal/remaining');
    } else {
      const wanted = id === 'noActs' ? /동작 기록 미상/ : /수확 성공 수 미상/;
      if (!wanted.test(attempt) || /\d+\s*\/\s*\d+|\d+\s*칸|남음/.test(attempt)) failures.push('missing measurement');
    }
    return { id, expected, chat, order, attempt, result, failures };
  });
}

// Numbered outputs are separated from the report, index, other queries and instructions.
// This also gives the size after front's entry, section and whole-block limits.
export function parts(text) {
  const headers = [...text.matchAll(/^\(\d+\) \{"q":/gm)];
  if (!headers.length) return [];
  const end = text.indexOf('\n\n이번 판단의 기억 찾아보기', headers[0].index);
  return headers.map(({ index }, i) => text.slice(index, headers[i + 1]?.index ?? (end < 0 ? text.length : end)).trimEnd());
}

const hasEvent = (text, id) => new RegExp(`\\be:${id}\\b`).test(text);
const expectedK2 = [641, 642, 643, 646, 647, 648];
const runK2 = '[r:2ad446bb.642]';
const zeroFailures = /실패(?:\s*기록)?\s*0\s*건/;

// Scope present-tense claims to the single historical harvest, not the host's words,
// a separate observation section or the next near/about answer.
function harvestParagraph(goal) {
  const section = goal.split(/\n(?=\[)/).find(s => s.startsWith('[관련 실행') && s.includes(runK2));
  if (!section) return '';
  const start = section.lastIndexOf('\n', section.indexOf(runK2)) + 1;
  return section.slice(start).split(/\n(?=- .*?(?:\[r:|\[e:|\[h:))/)[0];
}

const vacancyClaim = /(?:현재|지금|여전히|아직도)[^.!?·\n]{0,64}?(?:비(?:었|어\s*있)(?:다|음|어(?:요)?|습니다)|빈\s*(?:칸|자리|땅|상태)(?:이다|임|야))(?=\s*(?:$|[.!?,·;…]|\n))/u;

export function secondK1(text, log) {
  const goal = parts(text)[0] || '';
  const paragraph = harvestParagraph(goal);
  const exec = paragraph.split('\n')[0];
  const query = log.find(r => r.q === 'goal' && r.target === 'g:farm:HeartBerry');
  const evidence = expectedK2.filter(n => hasEvent(goal, n));
  const directZero = query?.hits === 0 && !query.err && /g:farm:HeartBerry:\s*(?:기록 없음|(?:시도|직접 일치)\s*0)/.test(goal);
  const orderOnly = /지시[^\n·]*품목[^\n·]*(?:원기\s*베리|HeartBerry)/.test(goal)
    && /실행\s*품목(?:은|이)?\s*(?:미기록|기록 없음|미상|공란)/.test(goal)
    && !/farm:HeartBerry|원기\s*베리/.test(exec)
    && !/실행\s*품목(?:은|이)?\s*(?:원기\s*베리|HeartBerry)/.test(goal);
  const harvest = /수확\s*(?:성공\s*)?12\s*칸/.test(exec);
  const observedZero = zeroFailures.test(exec) && !/실패(?:\s*기록)?\s*[1-9]\d*\s*건/.test(exec);
  const pastOnly = !vacancyClaim.test(paragraph);
  const closed = /끝남\s+\[?e:646\b|e:646\]?\s+끝남/.test(exec)
    && /hold\s+\[?e:647\b|e:647\]?\s+hold/.test(exec) && /내려놓음|취소/.test(exec);
  return { evidence, directZero, orderOnly, harvest, observedZero, pastOnly, closed };
}

// Counterexamples use the assembled turn. Mutate the matching row only, leaving all
// other facts (including any separate reports of empty tiles) intact.
export function checkHarvestControls(turn, log) {
  const row = harvestParagraph(parts(turn)[0] || '').split('\n')[0];
  assert(row && zeroFailures.test(row), 'K1-2 requires the recorded harvest before negative controls');
  const missing = turn.replace(row, row.replace(zeroFailures, ''));
  const claim = turn.replace(row, row + '\n현재 그 12칸은 비어 있다.');
  assert.equal(secondK1(missing, log).observedZero, false, 'K1-2 missed an omitted zero');
  assert.equal(secondK1(claim, log).pastOnly, false, 'K1-2 missed a present vacancy claim');
}

export function firstK1(text) {
  const near = parts(text)[1] || '';
  const line = id => near.split('\n').find(l => hasEvent(l, id)) || '';
  const kept = [536, 542, 551, 149, 270, 365, 407, 553].filter(id => !!line(id));
  const smeltVisible = [496, 504].filter(id => line(id));
  const work = /수확(?: 목표)? 8(?:\/8)?칸/.test(line(536)) && /심기(?: 목표)? 8(?:\/10)?칸/.test(line(542))
    && /물주기(?: HeartBerryPlant)? 8칸/.test(line(551)) && /수확(?: HeartBerryPlant)? 3칸/.test(line(551));
  return { kept, smeltVisible, work };
}

// The only deliberate removal is K1's A2 nearby history folding. Only paired unrelated
// goal_end and run identifiers from the in-scope source can be excused.
export function missingEvidence(row, stage, against) {
  if (!row.delta) return [];
  const lost = new Set([...row.delta.missing, ...row.delta.missingInTurn]);
  if (row.key.plate !== 'K1-1' || stage !== 'a2' || !['base', 'a1'].includes(against)) return [...lost];
  for (const [eid, rid] of row.current.foldable) {
    if (lost.has(eid) && lost.has(rid)) { lost.delete(eid); lost.delete(rid); }
  }
  return [...lost];
}

export function foldable(events) {
  return events.filter(e => e.kind === 'goal_end' && e.run && e.d.key && e.d.item &&
    !/^farm(:|$)/.test(e.d.key) && !['HeartBerrySeed', 'HeartBerryPlant'].includes(e.d.item))
    .map(e => [`e:${e.id}`, `r:${e.run}`]);
}

// B8 requires the original request and materials, not just a surviving reference to the run.
export function retainedFacts(id, text) {
  if (id === '9a-8') {
    const host = parts(text)[0] || '';
    return hasEvent(host, 633) && hasEvent(host, 657) && /제련/.test(host) && /CopperMiningPick|구리 곡괭이/.test(host)
      && /smelt[: ]CopperBar/.test(host) && /take[: ]Wood\b/.test(host) && /take[: ]CopperBar\b/.test(host);
  }
  if (id === '7b-6') {
    const goal = parts(text)[1] || '';
    return /g:farm:\s*시도 \d+/.test(goal) && /\[계획 · g:farm/.test(goal);
  }
  return true;
}
