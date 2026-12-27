import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { normalizeFrontLog } from './front-log.mjs';
import { frequency } from './memory-recall-frequency.mjs';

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

test('frequency counts a generation call in both formats', t => {
  const out = fs.mkdtempSync(path.join(os.tmpdir(), 'front-log-'));
  t.after(() => fs.rmSync(out, { recursive: true, force: true }));
  const text = '@Claude hello', raw = '{"recall":[]}';
  for (const fields of [{ opus_ms: 13, opus_raw: raw }, { query_gen_ms: 13, query_gen_raw: raw }]) {
    const row = { id: 'sample', key: { plate: 'sample', session: 1, member: 'claude', world: 'w', report: 1, recvAt: 1000 },
      front: { ...fields, utt: text, gate_n: 1, gate_got: 1, past: 1, game: 0, need: true, why: 'past', queries: [], query_ms: 2 },
      plan: { calls: [], rounds: 0 }, events: [{ sess: 1, kind: 'chat', id: 1, d: { role: 'host', text } }],
      sql: { checks: {} }, source: {} };
    frequency([row], out);
    assert.equal(JSON.parse(fs.readFileSync(path.join(out, 'C-evidence.json'), 'utf8'))[0].queryCall, true);
  }
});
