// exitclass.test.mjs — 기억 SQLite B3 W8 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v3.md 2.1 W8, D10,
// J1): the exit class table Tools/core-tests/fixtures/exit-class-table.json read by the bridge's own classes of an exit
// outcome (memquery.mjs BLOCKED_RE / DEAD_RE: "막힌 길" / "막다른 길"). core-tests MDB-P5 holds the mod's
// AIMemRules.ExitClass (the class the memory database keeps in exit_result) to the same table, so the two sides answer one
// table: blocked = BLOCKED_RE; dead_end = DEAD_RE and not BLOCKED_RE; passed / stopped = neither.
//   node Tools/ai-bridge/test/exitclass.test.mjs
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { BLOCKED_RE, DEAD_RE } from '../memquery.mjs';

const table = JSON.parse(fs.readFileSync(new URL('../../core-tests/fixtures/exit-class-table.json', import.meta.url), 'utf8'));
const js = (o) => (BLOCKED_RE.test(o) ? 'blocked' : DEAD_RE.test(o) ? 'dead_end' : 'neither');
const want = (c) => (c === 'blocked' || c === 'dead_end' ? c : 'neither');
let n = 0;
for (const c of table.cases) {
  assert.equal(js(c.outcome), want(c.class), `${c.outcome}: the bridge reads ${js(c.outcome)}, the table says ${c.class}`);
  n++;
}
assert.ok(n >= 14, `the table has ${n} words`);
console.log(`EXITCLASS CHECKS OK (${n} words: the bridge's BLOCKED_RE / DEAD_RE = the table = the mod's AIMemRules.ExitClass in core-tests MDB-P5)`);
