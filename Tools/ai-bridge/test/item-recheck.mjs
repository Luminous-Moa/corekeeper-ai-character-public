import assert from 'node:assert/strict';
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { createFailRecheck } from '../fail-recheck.mjs';
import { FileStore, MemIndex } from '../memstore.mjs';
import { recallLoop } from '../recall-loop.mjs';
import { createRoleCheck } from '../role-check.mjs';

const host = '@Claude "CopperOre" 대신 Wood 모아봐.';
const first = {
  decision: 'set', goal: { do: 'farm', mode: 'plant', item: '원기 베리 씨앗', where: 'farm', count: 20 },
  say: 'Wood, "CopperOre" 확인', why: 'HeartBerrySeed 심기', standing: [{ text: 'Wood 공급' }],
  extra: [{ item: '없는물건', count: 1, why: 'CopperOre' }], prefetch: [{ q: 'about', target: 'n:나무' }],
};
const second = {
  ...first, goal: { do: 'gather', item: '구리 광석', count: 3 },
  prefetch: [{ q: 'goal', key: 'g:gather:구리 광석' }],
};
const reply = a => ({ ok: true, text: JSON.stringify(a), ms: 2 });

export async function testItemRecheck(itemNames) {
  const dir = new URL('./fixtures/fail-recheck/w0a/claude/', import.meta.url);
  const idx = new MemIndex(fileURLToPath(dir), null);
  const events = fs.readFileSync(new URL('events.jsonl', dir), 'utf8').trim().split('\n');
  for (const line of events) {
    const ev = JSON.parse(line);
    if (ev.d?.text?.startsWith('@Claude 크리스탈 블록에서는')) ev.d.text = host;
    idx.add(ev);
  }
  const ctx = { store: new FileStore(idx, {}) };
  let checkerCalls = 0;
  const role = createRoleCheck({
    cfg: { model: 'fake' },
    lasting: { fresh: () => [{ host_text: host, text: first.standing[0].text, kind: 'role' }] },
    call: async () => {
      checkerCalls++;
      return reply({ verdict: '일부', can: 'CopperOre 모으기', why: 'Wood 부족' });
    },
  });
  for (const check of [createFailRecheck({}), role]) {
    const opts = { itemNames, ctx, member: 'claude', hostName: '1', world: 'w0a', recvAt: Date.now(), deadlineMs: 120000, baseTurn: '보고 "Wood"' };
    const loop = await recallLoop({ ...opts, chat: async () => reply(first) });
    assert.equal(loop.nameDrops.length, 1);
    assert.equal(loop.answer.extra, undefined);
    const sent = [];
    const run = a => check.run({ ...opts, loop, chat: async turn => { sent.push(turn); return reply(a); } });
    loop.nameError = '잘못된 이름';
    assert.equal(await run(second), null);
    assert.equal(sent.length, 0);
    assert.equal(checkerCalls, 0);
    loop.nameError = null;
    const prior = structuredClone(loop);
    for (const goal of [{ do: 'gather', item: '이끼 블록' }, { do: 'unknown' }]) {
      const bad = await run({ ...second, goal });
      assert.equal(bad?.log.reask_ok, false);
      for (const field of ['answer', 'raw', 'nameDrops', 'nameError', 'prefetch', 'last', 'callIdx']) {
        assert.deepEqual(loop[field], prior[field], field);
      }
    }
    const good = await run(second);
    assert.equal(good?.log.reask_ok, true);
    assert.equal(sent.length, 3);
    sent.forEach((turn, i) => {
      assert.equal(loop.calls[i + 1].chars, turn.length);
      assert.ok(turn.startsWith(opts.baseTurn));
      assert.ok(turn.includes('너의 앞선 답: ' + JSON.stringify(prior.raw)));
      assert.ok(turn.includes(host));
      if (check === role) assert.ok(turn.includes('구리 광석 모으기') && turn.includes('나무 부족'));
      else assert.ok(turn.includes(good.facts) && good.facts.includes('원기 베리 씨앗') && !good.facts.includes('HeartBerrySeed'));
    });
    assert.equal(loop.nameError, null);
    assert.deepEqual(loop.nameDrops, prior.nameDrops);
    assert.equal(loop.answer.goal.item, 'CopperOre');
    assert.equal(loop.raw.goal.item, '구리 광석');
    assert.deepEqual(loop.raw.extra, first.extra);
    assert.equal(loop.prefetch[0].key, 'g:gather:CopperOre');
    assert.deepEqual(loop.last, reply(second));
    assert.equal(loop.callIdx, 3);

    for (const cleanFirst of [false, true]) {
      const initial = cleanFirst ? { ...first, extra: undefined } : first;
      const final = { ...second, extra: cleanFirst ? [{ item: '다른물건', count: 1 }] : undefined };
      const retry = await recallLoop({ ...opts, chat: async () => reply(initial) });
      assert.equal(retry.nameDrops.length, cleanFirst ? 0 : 1);
      const accepted = await check.run({ ...opts, loop: retry, chat: async () => reply(final) });
      assert.equal(accepted?.log.reask_ok, true);
      assert.equal(retry.callIdx, 1);
      assert.equal(retry.nameDrops.length, cleanFirst ? 1 : 0);
      if (cleanFirst) assert.match(retry.nameDrops[0], /다른물건/);
    }
  }
  assert.ok(checkerCalls > 0);
}
