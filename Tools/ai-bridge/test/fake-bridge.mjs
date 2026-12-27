// fake-bridge.mjs — a stand-in for bridge.mjs that answers POST /v1/plan from a fixed sequence of replies (refactor plan
// 2-계획.md A.3 and B.1 scenario 10, review F8). It runs the mod's planner branches a real CLI almost never produces
// (limit with retry_after_s, parse, 409 busy, an answer the mod's check drops, hold, an upper-LLM follow goal), so a live
// run before and after a refactor step can compare what the mod does with the same replies.
// No CLI, no memory, no network beyond 127.0.0.1. Owned by the C# refactor worker (plan A.3), not by the bridge split.
//
//   node test/fake-bridge.mjs --seq test/fake-seq/l0.json [--port 8331] [--log <requests.jsonl>]
//        Step i answers the i-th POST /v1/plan; after the last step the last one repeats. In a step's body the strings
//        "{{report_id}}" / "{{goal_rev}}" become the request's numbers. A step's "delay_ms" holds its answer back that long.
//        GET /v1/health answers {ok:true, fake:true}.
//        Every request is logged (time, step, member, report_id, goal_rev, trigger, last_answer_rejected) to --log
//        (default: logs-fake/requests-<time>.jsonl next to this file) and to the console.
//   node test/fake-bridge.mjs --bodies <dir> [--seq <file>] [--port 8331]
//        Every POST /v1/plan body is also written whole to <dir>/<member>-r<report_id>-<n>.json (the first-report
//        comparison of Tools/prompt-compare firstreport.mjs). Without --seq every request is answered keep.
//   A step with "member" and / or "trigger" (and "nth": the n-th request of that member and trigger, 1-based) is keyed: once
//   any step is keyed the sequence is a table — a request gets the first keyed step its member, trigger and nth fit, else keep
//   (the order of the other members' requests, an auto_on of 'upper on', never moves an answer). Unkeyed steps then never answer.
//   node test/fake-bridge.mjs selftest      starts on a free port, checks order, substitution, repeat, log, keyed steps; exits.
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { mkTemp } from '../../test-tmp.mjs';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));

export function loadSeq(file) {
  const j = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^﻿/, ''));
  if (!Array.isArray(j.steps) || j.steps.length === 0) throw new Error(`${file}: no steps`);
  for (const s of j.steps) if (!Number.isInteger(s.status) || typeof s.body !== 'object') throw new Error(`${file}: step "${s.name}" needs status and body`);
  return j.steps;
}

export function render(step, req) {
  const num = (v) => (Number.isFinite(+v) ? String(+v) : 'null');
  return JSON.stringify(step.body)
    .split('"{{report_id}}"').join(num(req.report_id))
    .split('"{{goal_rev}}"').join(num(req.goal_rev));
}

export const KEEP_STEP = { name: 'keep (--bodies without --seq)', status: 200, body: { ok: true, member: 'claude', cli: 'fake', model: null, effort: null, ms: 5, report_id: '{{report_id}}', goal_rev: '{{goal_rev}}',
  answer: { decision: 'keep', for: { report: '{{report_id}}', goal_rev: '{{goal_rev}}' }, why: 'fake bridge keep' }, raw: '', error: null, detail: null, prompt_chars: 0, turn_chars: 0, answer_chars: 0,
  usage: null, usage_last: null, stderr_api_override: false, calls: 1, searches: 0, prefetch_used: false, recall_summary: '' } };

export const keyedSeq = (steps) => steps.some((s) => s.member != null || s.trigger != null);
// keyed table: the step of this request (nth: its count among the requests of that member and trigger, this one counted) or null (keep)
export function keyedStep(steps, member, trigger, nth) {
  return steps.find((s) => (s.member != null || s.trigger != null) && (s.member == null || s.member === member) && (s.trigger == null || s.trigger === trigger) && (s.nth == null || s.nth === nth)) || null;
}

function lastRejectedOf(report) {
  const tl = Array.isArray(report?.timeline) ? report.timeline : [];
  for (let idx = tl.length - 1; idx >= 0; idx--) {
    const ev = tl[idx];
    if (!ev || typeof ev !== 'object') continue;
    if (ev.kind === 'answer_rejected') return ev.reason || ev.detail || ev.text || 'rejected';
    if (ev.kind === 'my_decision' && Array.isArray(ev.effects)) {
      const part = ev.effects.find((e) => e && typeof e === 'object' && e.kind === 'answer_partial_rejected');
      if (part) return part.detail || part.reason || 'partial_rejected';
    }
  }
  return null;
}

export function startFake({ steps, port = 8331, logFile, quiet = false, bodiesDir = null }) {
  let i = 0;
  const keyed = keyedSeq(steps), seen = new Map();
  fs.mkdirSync(path.dirname(logFile), { recursive: true });
  if (bodiesDir) fs.mkdirSync(bodiesDir, { recursive: true });
  const server = http.createServer(async (req, res) => {
    const send = (status, text) => { res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' }); res.end(text); };
    try {
      if (req.method === 'GET' && req.url === '/v1/health') return send(200, JSON.stringify({ ok: true, fake: true, members: {}, busy: [] }));
      if (req.method === 'POST' && req.url === '/v1/plan') {
        const parts = [];   // keep raw request bytes intact so invalid UTF-8 survives untouched for wire checks
        for await (const c of req) parts.push(typeof c === 'string' ? Buffer.from(c) : c);
        const rawBuf = Buffer.concat(parts);
        let body = {};
        try { body = JSON.parse(rawBuf.toString('utf8') || '{}'); } catch { body = {}; }
        const trigger = body.report?.wake?.trigger;
        let k = Math.min(i, steps.length - 1), step = steps[k]; i++;
        if (keyed) {
          const sk = `${body.member}|${trigger}`, nth = (seen.get(sk) || 0) + 1; seen.set(sk, nth);
          step = keyedStep(steps, body.member, trigger, nth) || KEEP_STEP; k = steps.indexOf(step);
        }
        const entry = { t: new Date().toISOString(), n: i, step: k + 1, name: step.name, status: step.status, member: body.member, report_id: body.report_id, goal_rev: body.goal_rev,
          trigger, last_answer_rejected: lastRejectedOf(body.report) };
        fs.appendFileSync(logFile, JSON.stringify(entry) + '\n');
        if (bodiesDir) fs.writeFileSync(path.join(bodiesDir, `${body.member}-r${body.report_id}-${i}.json`.replace(/[^A-Za-z0-9.-]+/g, '_')), rawBuf);
        if (!quiet) console.log(`fake-bridge: #${i} step ${k + 1} (${step.status}) member=${body.member} report=${body.report_id} rev=${body.goal_rev} trigger=${entry.trigger}`);
        if (step.delay_ms > 0) await new Promise((r) => setTimeout(r, step.delay_ms));
        return send(step.status, render(step, body));
      }
      send(404, JSON.stringify({ ok: false, error: 'not found' }));
    } catch (e) {
      send(500, JSON.stringify({ ok: false, error: 'bridge', detail: String(e.message || e).slice(0, 300) }));
    }
  });
  return new Promise((resolve) => server.listen(port, '127.0.0.1', () => resolve(server)));
}

function post(port, obj) {
  return new Promise((resolve, reject) => {
    const data = JSON.stringify(obj);
    const r = http.request({ host: '127.0.0.1', port, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(data) } }, (res) => {
      let t = ''; res.on('data', (c) => (t += c)); res.on('end', () => resolve({ status: res.statusCode, text: t }));
    });
    r.on('error', reject); r.end(data);
  });
}

async function selftest() {
  let fail = 0;
  const ok = (c, what) => { console.log(`  [${c ? 'OK' : 'FAIL'}] ${what}`); if (!c) fail++; };
  const seqFile = path.join(HERE, 'fake-seq', 'l0.json');
  const steps = loadSeq(seqFile);
  ok(steps.length === 6, `l0.json has 6 steps (${steps.length})`);
  const logFile = path.join(mkTemp('fake-bridge-'), 'requests.jsonl');
  const server = await startFake({ steps, port: 0, logFile, quiet: true });
  const port = server.address().port;
  const got = [];
  for (let n = 1; n <= 8; n++) {
    const timeline = n === 2 ? [{ kind: 'answer_rejected', report: 41, ago_s: 2, reason: 'bad_json' }] : [];
    got.push(await post(port, { member: 'claude', world: 'w', report_id: 40 + n, goal_rev: 7, report: { wake: { trigger: n === 1 ? 'auto_on' : 'retry' }, timeline, state: { work: {}, body: {}, world: {} }, recent: {} } }));
  }
  ok(got.map((g) => g.status).join() === '429,200,200,409,200,200,200,200', `statuses in order, the last repeats (${got.map((g) => g.status).join()})`);
  const all = got.map((g) => JSON.parse(g.text));
  ok(all[0].error === 'limit' && all[0].retry_after_s === 120, 'step 1: limit with retry_after_s 120');
  ok(all[1].error === 'parse' && all[1].answer === null && all[1].report_id === 42, 'step 2: parse error, report_id substituted as a number');
  ok(all[2].answer.decision === 'set' && all[2].answer.goal.do === 'follow' && all[2].answer.for.report === 43 && all[2].answer.for.goal_rev === 7, 'step 3: set follow, for = the request');
  ok(all[3].error === 'busy', 'step 4: busy');
  ok(all[4].answer.goal.item === 'IronOre' && all[4].error === null, 'step 5: gather IronOre');
  ok(all[5].answer.decision === 'hold' && all[7].answer.decision === 'hold' && all[7].answer.for.report === 48, 'step 6: hold, repeated with the new report number');
  const keys = Object.keys(all[2]);
  ok(keys.indexOf('answer') < keys.indexOf('error') && keys[keys.length - 1] === 'recall_summary', 'envelope key order as bridge.mjs (answer before error, recall_summary last)');
  const lines = fs.readFileSync(logFile, 'utf8').trim().split('\n').map((l) => JSON.parse(l));
  ok(lines.length === 8 && lines[0].trigger === 'auto_on' && lines[1].last_answer_rejected === 'bad_json' && lines[7].step === 6, 'requests logged with step, trigger, and timeline answer_rejected');
  const h = await new Promise((resolve) => http.get({ host: '127.0.0.1', port, path: '/v1/health' }, (res) => { let t = ''; res.on('data', (c) => (t += c)); res.on('end', () => resolve(JSON.parse(t))); }));
  ok(h.ok === true && h.fake === true, 'health answers');
  server.close();
  // keyed steps: (member, trigger, nth), any other request keeps; an auto_on of another member in between moves nothing
  const kSteps = loadSeq(path.join(HERE, 'fake-seq', 'stage2-first.json'));
  ok(keyedSeq(kSteps) && kSteps.every((s) => s.member && s.trigger), `stage2-first.json is keyed (${kSteps.length} steps)`);
  const ks = await startFake({ steps: kSteps, port: 0, logFile: path.join(path.dirname(logFile), 'keyed.jsonl'), quiet: true });
  const kp = ks.address().port;
  const ans = async (member, trigger) => JSON.parse((await post(kp, { member, world: 'w', report_id: 5, goal_rev: 1, report: { wake: { trigger }, timeline: [], state: { work: {}, body: {}, world: {} }, recent: {} } })).text).answer;
  const a0 = await ans('gpt', 'auto_on'), a1 = await ans('gpt', 'host_said'), a2 = await ans('claude', 'auto_on'), a3 = await ans('gpt', 'plan_step_failed'), a4 = await ans('gpt', 'plan_step_failed'), a5 = await ans('claude', 'host_said'), a6 = await ans('gemini', 'host_goal');
  ok(a0.decision === 'keep' && a2.decision === 'keep' && a6.decision === 'keep', 'keyed: no fitting step keeps (auto_on, another member)');
  ok(a1.decision === 'set' && a1.plan?.[0]?.item === 'CopperHelm' && a1.order === 'follow', 'keyed: (gpt, host_said) — the CopperHelm plan, order follow');
  ok(a3.decision === 'set' && a3.plan?.[0]?.item === 'Wood' && a4.decision === 'keep', 'keyed: (gpt, plan_step_failed) the first time only (nth 1), then keep');
  ok(a5.decision === 'set' && a5.plan?.[0]?.do === 'gather' && a5.order === 'follow' && a5.why.length > 130, 'keyed: (claude, host_said) — gather Wood 1 / store Wood base, follow, why over 130 letters');
  ks.close();
  // raw UTF-8 byte preservation: invalid bytes (0xFF, 0xFE) are saved verbatim without replacement characters
  const rawDir = path.join(path.dirname(logFile), 'raw-bodies');
  const rs = await startFake({ steps: [KEEP_STEP], port: 0, logFile: path.join(path.dirname(logFile), 'raw.jsonl'), quiet: true, bodiesDir: rawDir });
  const rp = rs.address().port;
  const rawPayload = Buffer.concat([Buffer.from('{"member":"claude","world":"w","report_id":9,"goal_rev":1,"report":{"x":"'), Buffer.from([0xff, 0xfe]), Buffer.from('"}}')]);
  await new Promise((resolve, reject) => {
    const r = http.request({ host: '127.0.0.1', port: rp, path: '/v1/plan', method: 'POST', headers: { 'Content-Type': 'application/json', 'Content-Length': rawPayload.length } }, (res) => {
      res.resume(); res.on('end', resolve);
    });
    r.on('error', reject); r.end(rawPayload);
  });
  rs.close();
  const savedFiles = fs.readdirSync(rawDir).filter((f) => f.endsWith('.json'));
  const savedBuf = savedFiles.length === 1 ? fs.readFileSync(path.join(rawDir, savedFiles[0])) : Buffer.alloc(0);
  ok(savedFiles.length === 1 && savedBuf.equals(rawPayload), 'bodiesDir saves raw request bytes intact (0xFF/0xFE preserved without U+FFFD replacement)');
  console.log(fail === 0 ? 'SELFTEST OK' : `SELFTEST FAILED ${fail}`);
  return fail;
}

const argv = process.argv.slice(2);
const opt = (k, d) => { const i = argv.indexOf(`--${k}`); return i >= 0 ? argv[i + 1] : d; };
if (argv[0] === 'selftest') process.exit(await selftest());
else if (argv.includes('--seq') || argv.includes('--bodies')) {
  const steps = argv.includes('--seq') ? loadSeq(path.resolve(opt('seq'))) : [KEEP_STEP];
  const bodiesDir = argv.includes('--bodies') ? path.resolve(opt('bodies')) : null;
  const port = Number(opt('port', 8331));
  const logFile = path.resolve(opt('log', path.join(HERE, 'logs-fake', `requests-${new Date().toISOString().replace(/[:.]/g, '-')}.jsonl`)));
  await startFake({ steps, port, logFile, bodiesDir });
  console.log(`fake-bridge listening on http://127.0.0.1:${port} (${steps.length} steps, log ${logFile}${bodiesDir ? `, bodies ${bodiesDir}` : ''})`);
} else if (argv.length) {
  console.log('usage: node test/fake-bridge.mjs --seq <file> [--port 8331] [--log <file>] [--bodies <dir>] | --bodies <dir> | selftest');
  process.exit(2);
}
