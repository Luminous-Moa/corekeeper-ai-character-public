// blind.test.mjs — the blind path without any LLM: the seat guard (gemini / grok never reachable, only claude and gpt),
// realChat through the llm layer with fake-cli stand-ins (isolated one-shot flags, cliVersions check), then on
// made-up scenes: blind-run --fake (claude 2, gpt 8) → blind-pack (main, old A/A, new A/A, key, summary) → made-up
// judgements with one bad scene → blind-read (ask again) → blind-run reask → hidden reask pack → blind-read (machine
// reproduction, the HEAD reason check) → the reasons read → fail. Caps and the claude 4-scene limit.
import { test, before } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { makeScenes, REPO, G } from '../fixture.mjs';
import { pick, makeTree, readJson, saveManifest } from '../scene.mjs';
import { build, check } from '../rebuild.mjs';
import * as BR from '../blind-run.mjs';
const { seatsOf, realChat, fakeChat, blindRun, parseRuns, VIA_OK } = BR;
const parseCaps = (s) => { if (!BR.parseCaps) throw new Error('blind-run.mjs parseCaps: none'); return BR.parseCaps(s); };
import { packMain, packReask } from '../blind-pack.mjs';
import { readRun, fakeJudge } from '../blind-read.mjs';

const T = fs.mkdtempSync(path.join(os.tmpdir(), 'pc-blind-'));
process.on('exit', () => { try { fs.rmSync(T, { recursive: true, force: true }); } catch { /* */ } });
let run;
const quiet = () => {};
// a copy of the built run without its answers and packets
const cloneRun = (to) => fs.cpSync(run, to, { recursive: true, filter: (p) => !/^[\\/](answers|pack|pack-reask|cut|read\.json)([\\/]|$)/.test(p.slice(run.length)) });
before(async () => {
  const F = await makeScenes(path.join(T, 'fx'));
  run = path.join(T, 'run');
  pick({ scenes: F.scenes, aiplayers: F.aiplayers, kg: F.kg, out: run });
  for (const k of ['old', 'new']) makeTree({ dest: path.join(run, `tree-${k}`), fromDir: REPO });
  saveManifest(run, { g: G });
  await check(run, { tree: 'new' }); await check(run, { tree: 'old' });
  await build(run);
});

test('the seat guard: only claude and gpt, never a gemini / grok model, allows API ways', () => {
  const ok = seatsOf({}, ['claude', 'gpt']);
  assert.deepEqual(Object.values(ok).map((s) => `${s.via}/${s.way}/${s.cli}`), ['claude/claude-cli/claude', 'gpt/codex-cli/codex']);
  assert.throws(() => seatsOf({}, ['gemini']), /only claude, gpt/);
  assert.throws(() => seatsOf({}, ['grok']), /only claude, gpt/);
  assert.throws(() => seatsOf({ characters: { claude: { model: 'gemini-3.8-flash' } } }, ['claude']), /not allowed/);
  assert.throws(() => seatsOf({ characters: { gpt: { model: 'grok-4.7' } } }, ['gpt']), /not allowed/);
  assert.throws(() => seatsOf({ characters: { gpt: { way: 'gemini-api', model: 'gpt-6.1-terra', effort: 'low' } } }, ['gpt']), /not allowed/);
  const api = seatsOf({ characters: { claude: { way: 'anthropic-api', model: 'claude-sonnet-5-5', effort: 'low' }, gpt: { way: 'openai-api', model: 'gpt-6.1-terra', effort: 'low' } } }, VIA_OK);
  assert.deepEqual(Object.values(api).map((s) => `${s.via}/${s.cli}`), ['claude/anthropic-api', 'gpt/openai-api']);
});

test('realChat via llm layer: isolated one-shot CLI flags, banned seat refused, cliVersions mismatch stops blindRun', async () => {
  const fakeCliDir = path.join(REPO, 'Tools', 'ai-bridge', 'test', 'fake-cli');
  const home = path.join(T, 'llm-home'); fs.mkdirSync(home, { recursive: true });
  const bins = { claude: [process.execPath, path.join(fakeCliDir, 'claude.mjs')], codex: [process.execPath, path.join(fakeCliDir, 'codex.mjs')] };
  const secrets = {};
  const seats = seatsOf({}, ['claude', 'gpt']);
  const chat = await realChat({ seats, home, bins, secrets, timeoutSec: 15 });
  const rc = await chat('claude', 'BRIEF', 'TURN');
  const rg = await chat('gpt', 'BRIEF', 'TURN');
  assert.equal(rc.ok, true, rc.detail); assert.equal(rg.ok, true, rg.detail);
  const c = JSON.parse(rc.text), g = JSON.parse(rg.text);
  for (const f of ['-p', '--strict-mcp-config', '--no-session-persistence', '--setting-sources']) assert.ok(c.argv.includes(f), `claude ${f}`);
  assert.equal(c.argv[c.argv.indexOf('--setting-sources') + 1], ''); assert.equal(c.argv[c.argv.indexOf('--model') + 1], 'claude-sonnet-5-5');
  for (const f of ['exec', '--ephemeral', '--ignore-user-config']) assert.ok(g.argv.includes(f), `codex ${f}`);
  assert.equal(g.argv[g.argv.indexOf('-s') + 1], 'read-only'); assert.equal(g.argv[g.argv.indexOf('-m') + 1], 'gpt-6.1-terra');
  const ver = await chat.versions();
  assert.equal(ver['claude-cli'], '2.1.335'); assert.equal(ver['codex-cli'], '0.167.0-alpha.4.1');
  const bad = await realChat({ seats: { gpt: { via: 'gpt', way: 'codex-cli', cli: 'codex', model: 'gemini-3.8-flash', effort: 'low' } }, home, bins, secrets });
  assert.throws(() => bad('gpt', 'B', 'T'), /refused/);
  const badGemWay = await realChat({ seats: { gpt: { via: 'gpt', way: 'gemini-api', cli: 'gemini-api', model: 'gpt-6.1-terra', effort: 'low' } }, home, bins, secrets });
  assert.throws(() => badGemWay('gpt', 'B', 'T'), /refused/);

  // cliVersions mismatch stops blindRun before any call; matching versions run and record cli_versions in plan.json
  const rMis = path.join(T, 'run-ver-mis'); cloneRun(rMis);
  const scFile = path.join(rMis, 'scenes', fs.readdirSync(path.join(rMis, 'scenes')).sort()[0]);
  const sc0 = readJson(scFile);
  sc0.bridge.cliVersions = { 'claude-cli': '9.9.9', 'codex-cli': '0.167.0-alpha.4.1' };
  fs.writeFileSync(scFile, JSON.stringify(sc0));
  await check(rMis, { tree: 'new' }); await check(rMis, { tree: 'old' }); await build(rMis);
  const id0 = path.basename(scFile, '.json');
  await assert.rejects(blindRun({ run: rMis, scenes: [id0], members: ['claude'], runs: { claude: 1 }, chat, seats, fake: false, log: quiet }), /CLI version mismatch/);
  assert.ok(!fs.existsSync(path.join(rMis, 'answers')), 'nothing called on CLI version mismatch');

  const rMatch = path.join(T, 'run-ver-ok'); cloneRun(rMatch);
  const scFile2 = path.join(rMatch, 'scenes', `${id0}.json`);
  const sc2 = readJson(scFile2);
  sc2.bridge.cliVersions = { 'claude-cli': '2.1.335', 'codex-cli': '0.167.0-alpha.4.1' };
  fs.writeFileSync(scFile2, JSON.stringify(sc2));
  await check(rMatch, { tree: 'new' }); await check(rMatch, { tree: 'old' }); await build(rMatch);
  const okChat = async () => ({ ok: true, text: '{"decision":"keep","why":"ok"}', ms: 1, detail: '' });
  okChat.versions = () => chat.versions();
  const rm = await blindRun({ run: rMatch, scenes: [id0], members: ['claude'], runs: { claude: 1 }, chat: okChat, seats, fake: false, log: quiet });
  assert.equal(rm.missing.length, 0);
  const pl = readJson(path.join(rMatch, 'answers', 'plan.json'));
  assert.deepEqual(pl.cli_versions, { 'claude-cli': '2.1.335', 'codex-cli': '0.167.0-alpha.4.1' });
});

test('the fake path: run, pack, judge, read, ask again, hidden pack, read again', async () => {
  const seats = seatsOf({}, VIA_OK), baseChat = fakeChat(seats);
  let forcedRecall = false;
  const chat = async (m, b, t) => {
    const r = await baseChat(m, b, t);
    if (!forcedRecall && !t.endsWith(BR.FORCE)) {
      forcedRecall = true;
      return { ...r, text: JSON.stringify({ decision: 'recall', recall: [{ q: 'about', target: 'o:3050' }] }) };
    }
    return r;
  };
  const r1 = await blindRun({ run, runs: parseRuns('claude=2,gpt=8'), chat, seats, fake: true, log: quiet });
  const calls = fs.readFileSync(path.join(run, 'answers', 'calls.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  assert.ok(r1.count.claude.phase >= 24 && r1.count.claude.phase <= 44 && r1.count.gpt.phase >= 96 && r1.count.gpt.phase <= 176, JSON.stringify(r1.count));
  assert.deepEqual(r1.sets.via, ['claude', 'gpt']); assert.deepEqual(r1.sets.cli, ['claude', 'codex']);
  assert.ok(calls.every((c) => c.fake === true && !/gemini|grok/i.test(c.model)));
  assert.ok(calls.some((c) => c.round === 2), 'a recall answer asked once more');
  const p = packMain({ run });
  assert.deepEqual(p.kinds, { main: 60, 'aa-old': 30, 'aa-new': 30 });
  for (const f of ['key.json', 'summary.json', 'judge-J1.md', 'judge-J4.form.jsonl']) assert.ok(fs.existsSync(path.join(run, 'pack', f)), f);
  const key = readJson(path.join(run, 'pack', 'key.json'));
  for (const [, x] of Object.entries(key.pairs).filter(([, x]) => x.kind.startsWith('aa-'))) assert.ok(!key.judges[x.scene].includes(x.judges[0]), 'A/A to a judge who did not see the scene\'s main pairs');
  assert.ok(!fs.readFileSync(path.join(run, 'pack', 'judge-J1.md'), 'utf8').match(/\bold\.txt|new\.txt|"form"/), 'no form names in the packet');
  const bad = Object.keys(key.gab).find((s) => /gpt-r12/.test(s));
  fakeJudge({ run, phase: 'main', bad: [{ scene: bad, member: 'gpt' }] });
  const m1 = readRun({ run });
  assert.deepEqual(m1.asked, [{ member: 'gpt', scene: bad }]); assert.equal(m1.models.gpt.result, 'asking again'); assert.equal(m1.models.gpt.new_bad, 8);
  assert.equal(m1.models.claude.result, 'pass');
  fs.writeFileSync(path.join(run, 'read.json'), JSON.stringify(m1));
  const r2 = await blindRun({ run, phase: 'reask', scenes: [bad], members: ['gpt'], runs: parseRuns('gpt=5'), chat, seats, fake: true, log: quiet });
  assert.ok(r2.count.gpt.phase >= 10 && r2.count.gpt.phase <= 132);
  const q = packReask({ run, read: m1 });
  assert.equal(q.pairs, 10, '5 asked again + 5 main pairs of other scenes');
  const rk = readJson(path.join(run, 'pack-reask', 'key.json'));
  const sawScene = (j) => new Set(Object.values(key.pairs).filter((p) => p.judges.includes(j)).map((p) => p.scene));
  const seenBad = new Set(Object.values(key.pairs).filter((p) => p.scene === bad).flatMap((p) => p.judges));
  for (const x of Object.values(rk.pairs)) {
    assert.ok(!seenBad.has(x.judges[0]), `the reask judge ${x.judges[0]} saw none of the scene's pairs (main or A/A)`);
    if (x.kind === 'mix') assert.ok(!sawScene(x.judges[0]).has(x.scene), `a mixed pair of ${x.scene}: its judge did not see that scene`);
  }
  const ids = Object.keys(rk.pairs).sort(), reaskIds = Object.entries(rk.pairs).filter(([, x]) => x.kind === 'reask').map(([id]) => id).sort();
  assert.notDeepEqual(reaskIds, ids.slice(0, reaskIds.length), 'the reask pairs are not the first numbers');
  fakeJudge({ run, phase: 'reask', bad: [{ scene: bad, member: 'gpt' }] });
  const m2 = readRun({ run });
  assert.deepEqual(m2.models.gpt.machine_repro, [bad]); assert.equal(m2.models.gpt.result, 'HEAD reason check');
  assert.equal(m2.reasons_to_read[0].scene, bad); assert.match(m2.reasons_to_read[0].reasons[0], /^[PQ]\d+ J\d+: .*굳은 알림/, 'each reason names its judge');
  assert.equal(readRun({ run, reasons: { gpt: { [bad]: true } } }).result, 'fail');
  assert.equal(readRun({ run, reasons: { gpt: { [bad]: false } } }).result, 'ambiguous → 7-5');
});

test('caps: a phase stops at its cap; claude asked again in more than 4 scenes is refused', async () => {
  const seats = seatsOf({}, VIA_OK), chat = fakeChat(seats);
  const capRun = path.join(T, 'caprun');
  cloneRun(capRun);
  const r = await blindRun({ run: capRun, phase: 'stage1', members: ['claude'], runs: { claude: 10 }, chat, seats, fake: true, log: quiet });
  assert.equal(r.count.claude.phase, 9);
  assert.ok(r.missing.length > 0 && r.missing.every((x) => x.scene && x.form && x.run), 'the answers not asked are listed');
  await assert.rejects(blindRun({ run: capRun, phase: 'reask', members: ['claude'], scenes: ['a', 'b', 'c', 'd', 'e'], runs: { claude: 3 }, chat, seats, fake: true, log: quiet }), /claude asked again in 5 scenes/);
});

test('asking again not done for a model is not a pass: the model reads incomplete', async () => {
  const seats = seatsOf({}, VIA_OK), chat = fakeChat(seats);
  const r3 = path.join(T, 'run3');
  cloneRun(r3);
  const r = await blindRun({ run: r3, runs: parseRuns('claude=2,gpt=8'), chat, seats, fake: true, log: quiet });
  assert.deepEqual(r.missing, []);
  packMain({ run: r3 });
  const key = readJson(path.join(r3, 'pack', 'key.json'));
  const bad = Object.keys(key.gab).find((s) => /claude-r13/.test(s));
  fakeJudge({ run: r3, phase: 'main', bad: [{ scene: bad, member: 'claude' }] });
  const m1 = readRun({ run: r3 });
  assert.equal(m1.models.claude.result, 'asking again');
  fs.writeFileSync(path.join(r3, 'read.json'), JSON.stringify(m1));
  await blindRun({ run: r3, phase: 'reask', scenes: [], members: ['gpt'], runs: parseRuns('gpt=5'), chat, seats, fake: true, log: quiet });
  packReask({ run: r3, read: m1 });
  fakeJudge({ run: r3, phase: 'reask', bad: [] });
  const m2 = readRun({ run: r3 });
  assert.notEqual(m2.models.claude.result, 'pass', JSON.stringify(m2.models.claude));
  assert.notEqual(m2.result, 'pass');
  assert.ok(m2.models.claude.incomplete?.some((x) => /다시 묻기/.test(x) && x.includes(bad)), JSON.stringify(m2.models.claude.incomplete));
});

test('packMain: only the scenes with answers get judges; one overlapped scene per stage given', async () => {
  const seats = seatsOf({}, VIA_OK), chat = fakeChat(seats);
  const r4 = path.join(T, 'run4');
  cloneRun(r4);
  const all = fs.readdirSync(path.join(r4, 'prompts')).sort(), some = all.slice(0, 4);
  await blindRun({ run: r4, scenes: some, runs: parseRuns('claude=2,gpt=2'), chat, seats, fake: true, log: quiet });
  packMain({ run: r4, stageOf: { [some[0]]: 2, [some[1]]: 2, [some[2]]: 3, [some[3]]: 3 } });
  const key = readJson(path.join(r4, 'pack', 'key.json'));
  assert.deepEqual(Object.keys(key.judges).sort(), some);
  assert.equal(Object.values(key.judges).filter((j) => j.length === 2).length, 2, 'one overlapped scene in each of the two stages');
});

test('a call that failed (a stop: usage limit) leaves no answer: asked again on the next run, never in a pair', async () => {
  const seats = seatsOf({}, VIA_OK), good = fakeChat(seats);
  const r5 = path.join(T, 'run5');
  cloneRun(r5);
  const ids = fs.readdirSync(path.join(r5, 'prompts')).sort().slice(0, 4);
  let n = 0;
  const limited = async (m, b, t) => (m === 'gpt' && ++n === 3 ? { ok: false, text: '', ms: 1, detail: 'ERROR: You have hit your usage limit' } : good(m, b, t));
  const a = await blindRun({ run: r5, scenes: ids, runs: { claude: 2, gpt: 2 }, chat: limited, seats, fake: true, log: quiet });
  assert.ok(a.stopped && a.missing.length > 0);
  const failedFiles = () => fs.readdirSync(path.join(r5, 'answers', 'gpt')).filter((f) => !readJson(path.join(r5, 'answers', 'gpt', f)).ok);
  const b = await blindRun({ run: r5, scenes: ids, runs: { claude: 2, gpt: 2 }, chat: good, seats, fake: true, log: quiet });
  assert.deepEqual(b.missing, []); assert.deepEqual(failedFiles(), [], 'the failed call asked again');
  // a failed answer that is there (a timeout) is not answered: missing, and in no pair
  const one = fs.readdirSync(path.join(r5, 'answers', 'gpt'))[0], f = path.join(r5, 'answers', 'gpt', one);
  fs.writeFileSync(f, JSON.stringify({ ...readJson(f), ok: false, parsed: false, answer: null }));
  packMain({ run: r5 });
  const key = readJson(path.join(r5, 'pack', 'key.json')), m = one.match(/^(.+)-(old|new)-(r\d+)\.json$/);
  assert.deepEqual(Object.values(key.pairs).filter((p) => p.member === 'gpt' && p.scene === m[1] && [p.X, p.Y].some((s) => s.form === m[2] && s.run === m[3])), []);
  fakeJudge({ run: r5, phase: 'main', bad: [] });
  assert.equal(readRun({ run: r5 }).models.gpt.result, 'incomplete');
});

test('after a cap: a raised cap for that member and phase (given on the command line) asks only what is missing', async () => {
  const seats = seatsOf({}, VIA_OK), chat = fakeChat(seats);
  const r6 = path.join(T, 'run6');
  cloneRun(r6);
  const a = await blindRun({ run: r6, phase: 'stage1', members: ['claude'], runs: { claude: 4 }, chat, seats, fake: true, log: quiet });
  assert.equal(a.count.claude.phase, 9); assert.ok(a.missing.length > 0);
  const calls1 = fs.readFileSync(path.join(r6, 'answers', 'calls.jsonl'), 'utf8').trim().split('\n').length;
  const there = new Set(fs.readdirSync(path.join(r6, 'answers', 'claude')));   // (the call the cap stopped at may be a recall whose second call was not made: no answer yet)
  const b = await blindRun({ run: r6, phase: 'stage1', members: ['claude'], runs: { claude: 4 }, chat, seats, fake: true, log: quiet, caps: parseCaps('stage1:claude=80') });
  assert.deepEqual(b.missing, []);
  const calls = fs.readFileSync(path.join(r6, 'answers', 'calls.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  const asked = calls.slice(calls1).map((c) => `${c.scene}-${c.form}-${c.run}.json`);
  assert.ok(there.size > 0 && !asked.some((f) => there.has(f)), 'an answer that is there is not asked for again'); assert.ok(asked.length > 0);
  assert.equal(readJson(path.join(r6, 'answers', 'plan.json')).caps.stage1.claude, 80, 'the raised cap kept in plan.json');
  assert.throws(() => parseCaps('main:gemini=9'), /member/); assert.throws(() => parseCaps('nope:claude=9'), /phase/);
});

test('the fake answers do not change with the brief\'s length: the cap run above asks the same calls and gets the same answers', async () => {
  const seats = seatsOf({}, VIA_OK), chat = fakeChat(seats);
  const one = async (k) => (await chat('claude', 'b'.repeat(k), 'the same turn')).text;
  const texts = await Promise.all(Array.from({ length: 20 }, (_, k) => one(1000 + k)));
  assert.equal(new Set(texts).size, 1, 'one answer whatever the brief');
  const runOnce = async (k) => {
    const r = path.join(T, `run-len${k}`); cloneRun(r);
    const padded = (m, b, t) => chat(m, b + ' '.repeat(k), t);
    const a = await blindRun({ run: r, phase: 'stage1', members: ['claude'], runs: { claude: 4 }, chat: padded, seats, fake: true, log: quiet });
    const b = await blindRun({ run: r, phase: 'stage1', members: ['claude'], runs: { claude: 4 }, chat: padded, seats, fake: true, log: quiet, caps: parseCaps('stage1:claude=80') });
    const calls = fs.readFileSync(path.join(r, 'answers', 'calls.jsonl'), 'utf8').trim().split('\n').map((l) => JSON.parse(l)).map((c) => `${c.scene}|${c.form}|${c.run}|${c.round}`);
    const answers = fs.readdirSync(path.join(r, 'answers', 'claude')).sort().map((f) => `${f} ${JSON.stringify(readJson(path.join(r, 'answers', 'claude', f)).answer)}`);
    return JSON.stringify({ first: a.count.claude.phase, missing: b.missing.length, calls, answers });
  };
  const base = await runOnce(0);
  for (const k of [1, 2, 3, 5, 8, 13]) assert.equal(await runOnce(k), base, `the brief ${k} letters longer`);
});

test('blind-run asks only for the prompts of a build that still holds', async () => {
  const seats = seatsOf({}, VIA_OK), chat = fakeChat(seats);
  const r7 = path.join(T, 'run7'); cloneRun(r7);
  fs.rmSync(path.join(r7, 'built.json'));
  await assert.rejects(blindRun({ run: r7, runs: { claude: 1, gpt: 1 }, chat, seats, fake: true, log: quiet }), /build/);
  const r8 = path.join(T, 'run8'); cloneRun(r8);
  fs.appendFileSync(path.join(r8, 'tree-old', 'Tools', 'ai-bridge', 'brief.md'), '\n(changed after the build)\n');
  await assert.rejects(blindRun({ run: r8, runs: { claude: 1, gpt: 1 }, chat, seats, fake: true, log: quiet }), /tree-old/);
  assert.ok(!fs.existsSync(path.join(r8, 'answers')), 'nothing asked');
});
