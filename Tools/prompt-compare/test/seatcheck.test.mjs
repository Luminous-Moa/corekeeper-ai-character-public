// seatcheck.test.mjs — the bridge logs after a live run: a seat named gemini / grok answered on codex is fine; a cli other than
// claude / codex, a via other than claude / gpt, or a gemini / grok model (the line's, or a call's when there is one) is caught;
// plan.jsonl calls[] without model are read by cli·model; a line that made no call (limit, busy) is not checked.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { seatCheck } from '../seatcheck.mjs';

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-seat-'));
const L = (a) => a.map((o) => JSON.stringify(o)).join('\n') + '\n';

test('plan.jsonl: cli and model looked at, the member name not; calls[] with no model', () => {
  const plan = path.join(T, 'plan.jsonl');
  fs.writeFileSync(plan, L([{ event: 'start', members: ['claude', 'gemini'] },
    { member: 'gemini', cli: 'codex', model: 'gpt-6.1-terra', report_id: 1, calls: [{ ms: 9, ok: true, timeoutSec: 60, chars: 10, usage: null }] },
    { member: 'claude', cli: 'claude', model: 'claude-sonnet-5-5', report_id: 2, calls: [{ ms: 9, ok: true }] },
    { member: 'claude', cli: 'anthropic-api', model: 'claude-sonnet-5-5', report_id: 21 },
    { member: 'gpt', cli: 'openai-api', model: 'gpt-6.1-terra', report_id: 22 },
    { member: 'claude', cli: 'claude-cli', model: 'claude-sonnet-5-5', report_id: 23 },
    { member: 'gpt', cli: 'codex-cli', model: 'gpt-6.1-terra', report_id: 24 },
    { member: 'grok', ok: false, error: 'limit', report_id: 3 }]));
  const ok = seatCheck({ plan });
  assert.equal(ok.ok, true); assert.equal(ok.plan.lines, 6); assert.equal(ok.plan.no_call, 1); assert.equal(ok.plan.calls_with_model, 0);
  assert.equal(ok.plan.by_member_cli_model['gemini|codex|gpt-6.1-terra'], 1);
  assert.equal(ok.plan.by_member_cli_model['claude|anthropic-api|claude-sonnet-5-5'], 1);
  assert.equal(ok.plan.by_member_cli_model['gpt|openai-api|gpt-6.1-terra'], 1);
  fs.appendFileSync(plan, L([{ member: 'gemini', cli: 'agy', model: 'x-flash', report_id: 4 }, { member: 'grok', cli: 'grok', model: 'x-fast', report_id: 5 },
    { member: 'gpt', cli: 'codex', model: 'gpt-6.1-terra', report_id: 6, calls: [{ model: 'grok-4.7' }] }, { member: 'gpt', cli: 'codex', model: 'gemini-3.8-flash', report_id: 7 }]));
  const bad = seatCheck({ plan });
  assert.equal(bad.ok, false); assert.deepEqual(bad.plan.flagged.map((x) => x.report), [4, 5, 6, 7]); assert.equal(bad.plan.calls_with_model, 1);
});

test('judge.jsonl: via, cli and model; no file means no judgement', () => {
  const judge = path.join(T, 'judge.jsonl');
  fs.writeFileSync(judge, L([{ kind: 'base_area', member: 'gemini', via: 'gpt', cli: 'codex', model: 'gpt-6.1-terra' }, { kind: 'base_area', member: 'claude', cli: 'claude', model: 'claude-sonnet-5-5' },
    { kind: 'base_area', member: 'gemini', ok: false, error: 'busy' }]));
  const ok = seatCheck({ judge });
  assert.equal(ok.ok, true); assert.equal(ok.judge.lines, 2); assert.equal(ok.judge.no_call, 1);
  fs.appendFileSync(judge, L([{ kind: 'base_area', member: 'gemini', via: 'gemini', cli: 'codex', model: 'gpt-6.1-terra' }, { kind: 'base_area', member: 'grok', cli: 'agy', model: 'x' }]));
  assert.equal(seatCheck({ judge }).judge.flagged.length, 2);
  const missingJudge = seatCheck({ judge: path.join(T, 'none.jsonl') });
  assert.match(missingJudge.judge, /no judgement/);
  assert.equal(missingJudge.ok, false, 'missing judge file fails when explicitly requested');
});

test('seatCheck: missing files, 0 called rows, or neither file fails (unmeasured = fail)', () => {
  assert.equal(seatCheck({}).ok, false);
  const missingPlan = seatCheck({ plan: path.join(T, 'missing-plan.jsonl') });
  assert.equal(missingPlan.plan, 'no file');
  assert.equal(missingPlan.ok, false);

  const emptyPlan = path.join(T, 'empty-plan.jsonl');
  fs.writeFileSync(emptyPlan, L([{ event: 'start', members: ['claude'] }, { member: 'claude', ok: false, error: 'limit', report_id: 1 }]));
  const rEmptyPlan = seatCheck({ plan: emptyPlan });
  assert.equal(rEmptyPlan.plan.lines, 0);
  assert.equal(rEmptyPlan.ok, false);

  const emptyJudge = path.join(T, 'empty-judge.jsonl');
  fs.writeFileSync(emptyJudge, L([{ kind: 'base_area', member: 'claude', ok: false, error: 'busy' }]));
  const rEmptyJudge = seatCheck({ judge: emptyJudge });
  assert.equal(rEmptyJudge.judge.lines, 0);
  assert.equal(rEmptyJudge.ok, false);

  const badJsonPlan = path.join(T, 'bad-json-plan.jsonl');
  fs.writeFileSync(badJsonPlan, L([{ member: 'claude', cli: 'claude', model: 'claude-sonnet-5-5', report_id: 1 }]) + '{corrupt line\n');
  const rBadJson = seatCheck({ plan: badJsonPlan });
  assert.equal(rBadJson.ok, false);
  assert.equal(rBadJson.plan.parse_errors.length, 1);
});
