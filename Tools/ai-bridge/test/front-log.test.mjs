import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import * as front from '../front.mjs';
import { goalFrom } from './goal-fixture.mjs';
import { eventsFrom } from './events-fixture.mjs';
import { normalizeFrontLog } from './front-log.mjs';
import { frequency } from './memory-recall-frequency.mjs';
import { replayQuery } from './memory-recall-replay.mjs';
import { measures } from './memory-recall-report.mjs';

test('current fields win in mixed logs without changing the captured row', () => {
  const row = { opus_ms: 9, query_gen_ms: 0, query_ms: 2, query_gen_err: null, opus_err: 'busy',
    reuse: { queries: false, opus: true }, opus_wait_ms: 3, opus_err_raw: 'detail', opus_objects: 2, opus_over: 1, opus_why: 'why' };
  const before = structuredClone(row);
  const current = normalizeFrontLog(row);
  assert.deepEqual(current, { query_gen_ms: 0, query_ms: 2, query_gen_err: null, reuse: { queries: false },
    query_gen_wait_ms: 3, query_gen_err_raw: 'detail', query_gen_objects: 2, query_gen_over: 1, query_gen_why: 'why' });
  assert.deepEqual(normalizeFrontLog(current), current);
  assert.deepEqual(row, before);
  assert.deepEqual(normalizeFrontLog({ reuse: { report_id: 1, opus: true } }), { reuse: { report_id: 1, queries: true } });
});

test('replay, frequency and cost distinguish generation from lookup in both formats', async t => {
  const out = fs.mkdtempSync(path.join(os.tmpdir(), 'front-log-'));
  t.after(() => fs.rmSync(out, { recursive: true, force: true }));
  const text = '@Claude hello';
  const report = { wake: { trigger: 'host_said' }, timeline: [{ kind: 'chat', id: 1, ago_s: 0, who: 'Host', host: true, to_me: true, text }] };
  const original = { brief: '', turn: '' };
  const p = { original, frozen: '', name: 'Claude', body: { report },
    ctx: { store: { rows: () => [], meta: () => ({ hostName: 'Host' }) }, play: 100, game: null, view: null },
    side: { goalFacts: goalFrom(report), eventsFacts: eventsFrom(report) } };
  const raw = '{"recall":[]}', usage = { input: 77 };
  for (const fields of [{ opus_ms: 13, opus_raw: raw, opus_usage: usage }, { query_gen_ms: 13, query_gen_raw: raw, query_gen_usage: usage }]) {
    const row = { id: 'sample', key: { plate: 'sample', session: 1, member: 'claude', world: 'w', report: 1, recvAt: 1000 },
      front: { ...fields, utt: text, gate_n: 1, gate_got: 1, past: 1, game: 0, need: true, why: 'past', queries: [], query_ms: 2 },
      plan: { calls: [], rounds: 0 }, events: [{ sess: 1, kind: 'chat', id: 1, d: { role: 'host', text } }],
      sql: { checks: {} }, source: {} };
    const result = await replayQuery({ front }, row, p, [row]);
    assert.equal(result.log.query_gen_ms, 13);
    assert.equal(result.log.query_gen_raw, raw);
    assert.deepEqual(result.log, normalizeFrontLog(result.log));
    const repeat = { ...row, key: { ...row.key, report: 2, recvAt: 1100 },
      front: { need: true, why: 'past', queries: [], reuse: { report_id: 1, ago_ms: 100 } } };
    const reused = await replayQuery({ front }, repeat, p, [row, repeat]);
    assert.equal(reused.log.reuse.queries, true);
    assert.equal(reused.log.query_gen_ms, undefined);
    const { historical } = measures(row, p, result, original, { direct: 0 });
    assert.equal(historical.lookupMs, 2);
    assert.equal(historical.recorded[0].ms, 13);
    assert.equal(historical.recorded[0].usage.input, 77);
    frequency([row], out);
    assert.equal(JSON.parse(fs.readFileSync(path.join(out, 'C-evidence.json'), 'utf8'))[0].queryCall, true);
  }
});
