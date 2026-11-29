// judge-run.mjs — the base-area judgement run offline (기지범위LLM S3, design.md 3.3 · 4장; impl-s3.md): cases × members × repeats
// through POST /v1/judge, every answer read and scored with the mod's own C# rules (Tools/core-tests BaseAreaTool:
// --base-area-prep / --base-area-score), so the score never drifts from what the mod would do with the answer.
//
//   node Tools/ai-bridge/judge-run.mjs --cases <dir> [--members claude,gpt,gemini,grok] [--reps 3] [--out <dir>]
//        (--bridge http://127.0.0.1:<port> | --start-bridge <port> [--fake <module>] [--config <bridge config.json>])
//        [--notes "호스트 말" …] [--timeout-sec 200] [--allow-live]
//        [--kind base_area | base_plan | farm_plan] [--max-calls N]   (기지 설계 ①단계 B6: planMain below)
//
// Cases (--cases is a folder of cases, or one case folder):
//   <case>/area-input.json   area-input v1 (a dump of S2, an offline reader, or a test map) — scored
//   <case>/truth.json        optional: {"v":1, "map_hash":"…", "base":["A","C"], "tiles":[[x,y],…], "not":["F"]}
//   <case>/notes.txt         optional: host notes, one per line (else --notes)
//   <case>/prompt.txt + <case>/meta.json without area-input.json: the text is sent as it is, answers kept, not scored
//     (meta.json: {world, base:{id,x,y}, map_hash, prompt_rev})
// Output (--out, default a new folder in the system temp): <case>/prompt.txt, meta.json, answers.jsonl, score.json, and
// summary.json (all cases); one summary line per case and member on the console, "JUDGE-RUN OK" at the end.
// The live bridge (port 8331) is refused unless --allow-live: another conversation's game run may use it.
// --start-bridge runs bridge.mjs on that port with its logs in <out>/bridge-logs (with --fake: AI_BRIDGE_FAKE_CHAT, no CLI).
// --start-bridge 0 (basearea2 2026-11-15): the bridge takes a free port from the system and says it ('listening on …:<port>'); that
// port is used — runs in several worktrees at once no longer meet on one fixed port (judge-run.test.mjs).
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import crypto from 'node:crypto';
import { spawn, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const CORE_TESTS = path.resolve(HERE, '..', 'core-tests');
const LIVE_PORT = 8331;
const PLAN_KINDS = ['base_plan', 'farm_plan'];   // 기지 설계 ①단계 B6: planMain below

export function parseArgs(argv) {
  const o = { members: ['claude'], reps: 1, notes: [], timeoutSec: 0, allowLive: false, kind: 'base_area', maxCalls: 0 };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i], v = () => argv[++i];
    if (a === '--cases') o.cases = v();
    else if (a === '--kind') o.kind = v();
    else if (a === '--max-calls') o.maxCalls = Math.max(0, +v() | 0);
    else if (a === '--members') o.members = v().split(',').map((s) => s.trim()).filter(Boolean);
    else if (a === '--reps') o.reps = Math.max(1, +v() | 0);
    else if (a === '--out') o.out = v();
    else if (a === '--bridge') o.bridge = v();
    else if (a === '--start-bridge') o.startPort = +v();
    else if (a === '--fake') o.fake = path.resolve(v());
    else if (a === '--config') o.config = path.resolve(v());
    else if (a === '--notes') o.notes.push(v());
    else if (a === '--timeout-sec') o.timeoutSec = +v();
    else if (a === '--allow-live') o.allowLive = true;
    else if (a === '--dotnet-project') o.project = path.resolve(v());
    else throw new Error(`unknown argument ${a}`);
  }
  if (!o.cases) throw new Error('--cases <dir> is needed');
  // 기지 설계 3판 2.1: base_plan's bridge limit is 240 s (the mod waits 260 s) — the client waits 300 s unless told
  if (!(o.timeoutSec > 0)) o.timeoutSec = o.kind === 'base_plan' ? 300 : 200;
  if (!PLAN_KINDS.includes(o.kind) && o.kind !== 'base_area') throw new Error(`--kind must be base_area, ${PLAN_KINDS.join(', ')}`);
  if (!o.bridge && o.startPort == null) throw new Error('--bridge <url> or --start-bridge <port> is needed');
  const port = o.startPort != null ? o.startPort : +(new URL(o.bridge).port || 80);
  if (port === LIVE_PORT && !o.allowLive) throw new Error(`port ${LIVE_PORT} is the live bridge (refused without --allow-live)`);
  return o;
}

// the cases of a folder: one case folder, or its sub folders that hold a case
export function findCases(dir) {
  const isCase = (d) => fs.existsSync(path.join(d, 'area-input.json')) || (fs.existsSync(path.join(d, 'prompt.txt')) && fs.existsSync(path.join(d, 'meta.json')));
  if (isCase(dir)) return [{ name: path.basename(dir), dir }];
  return fs.readdirSync(dir, { withFileTypes: true }).filter((e) => e.isDirectory() && isCase(path.join(dir, e.name))).map((e) => ({ name: e.name, dir: path.join(dir, e.name) })).sort((a, b) => a.name.localeCompare(b.name));
}

function dotnet(project, args, label) {
  const r = spawnSync('dotnet', ['run', '-c', 'Release', '--no-build', '--project', project, '--', ...args], { encoding: 'utf8', windowsHide: true });
  if (r.status !== 0) throw new Error(`${label}: dotnet exit ${r.status}\n${(r.stdout || '').slice(-800)}\n${(r.stderr || '').slice(-800)}`);
  return (r.stdout || '').trim().split('\n').pop();
}

function post(base, body, timeoutMs) {
  return new Promise((resolve) => {
    const u = new URL('/v1/judge', base);
    const data = Buffer.from(JSON.stringify(body), 'utf8');
    const t0 = Date.now();
    // agent: false — a new connection a call (2026-11-15 impl-s4-moat.md 0장): Node's default agent keeps the connection alive, the
    // bridge closes one idle 5 s (keepAliveTimeout), and a dotnet check between two calls (spawnSync: base_plan · farm_plan) blocks
    // the event loop past that, so the next call went down the closed connection (read ECONNRESET)
    const req = http.request({ host: u.hostname, port: u.port, path: u.pathname, method: 'POST', agent: false, headers: { 'Content-Type': 'application/json', 'Content-Length': data.length } }, (res) => {
      const parts = []; res.on('data', (d) => parts.push(d));
      res.on('end', () => { let j = null; try { j = JSON.parse(Buffer.concat(parts).toString('utf8')); } catch { /* not JSON */ } resolve({ status: res.statusCode, j, ms: Date.now() - t0 }); });
    });
    req.setTimeout(timeoutMs, () => req.destroy(new Error('client timeout')));
    req.on('error', (e) => resolve({ status: 0, j: { ok: false, error: 'client', detail: String(e.message || e) }, ms: Date.now() - t0 }));
    req.end(data);
  });
}

// M1 (review-s4-moat.md): the port the bridge GOT is checked too — with 0 the system may give 8331 (this PC's dynamic range is
// 1024-15000); then that bridge is stopped and started again (a few tries), never left listening on the live port.
// o.isLive (tests only): which got port counts as live; the default is 8331 unless --allow-live.
export async function startBridge(o, out, tries = 5) {
  const isLive = o.isLive || ((p) => p === LIVE_PORT && !o.allowLive);
  for (let n = 1; ; n++) {
    const b = await startBridgeOnce(o, out);
    const port = +new URL(b.url).port;
    if (!isLive(port)) return b;
    await new Promise((r) => { if (b.child.exitCode != null) r(); else { b.child.once('exit', r); b.child.kill(); } });
    if (n >= tries || o.startPort !== 0)
      throw new Error(`the bridge got port ${port}, the live bridge (refused without --allow-live${o.startPort === 0 ? `, ${n} tries` : ''})`);
  }
}

async function startBridgeOnce(o, out) {
  const env = { ...process.env, AI_BRIDGE_PORT: String(o.startPort), AI_BRIDGE_LOGS: path.join(out, 'bridge-logs'), AI_BRIDGE_MEMBERS: o.members.join(',') };
  if (o.fake) env.AI_BRIDGE_FAKE_CHAT = o.fake;
  if (o.config) env.AI_BRIDGE_CONFIG = o.config;
  const child = spawn(process.execPath, [path.join(HERE, 'bridge.mjs')], { env, stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true });
  let text = '';
  child.stdout.on('data', (d) => (text += d)); child.stderr.on('data', (d) => (text += d));
  // the port the bridge says it listens on (the one asked for; with 0, the one the system gave) — the whole line (L7: a number
  // cut while the output is still coming is not read)
  const said = () => { const m = /listening on http:\/\/127\.0\.0\.1:(\d+)\r?\n/.exec(text); return m ? +m[1] : 0; };
  const up = await new Promise((r) => { const t = setInterval(() => { if (said() > 0) { clearInterval(t); r(true); } }, 50); setTimeout(() => { clearInterval(t); r(false); }, 120000); child.on('exit', () => { clearInterval(t); r(false); }); });
  if (!up) { child.kill(); throw new Error(`bridge did not start on ${o.startPort}:\n${text.slice(-1200)}`); }
  return { child, url: `http://127.0.0.1:${said()}`, text: () => text };
}

// ---- 기지 설계 ①단계 B6 (2026-11-15-기지설계-1단계 design.md 9장 B6): --kind base_plan | farm_plan
// Cases: folders holding case.json of that kind (BasePlanTool.cs says the fields). Per case: --base-plan-prep (the C# prompt), then
// per member × rep one call; the raw answer is read by the C# check (--base-plan-check: AIBasePlanRules.Check with B4's dig rule /
// AIFarmPlanRules.Check); an AskAgain is asked once more with the C# retry prompt (as the mod will: asked 2), its answer read again.
// <out>/<case>/<member>-r<rep>-a<asked>/{raw.txt, verdict.json, picture.txt, retry-prompt.txt}, <case>/answers.jsonl (one line
// per call), summary.json. --max-calls N stops calling once N calls went out (a 409 is no call).
// 기지 설계 3판 2.2: a turn-1 verdict whose next is AcceptThenAsk (its own warnings or a cut row tile) is asked turn 2 with the C# text
// (turn2-prompt.txt: the turn-1 text + the result map, as the mod sends it); its answer read as turn 2 (confirm → Close, readable →
// Accept, else Close). --cases may name several folders with commas.
export function findPlanCases(dir, kind) {
  if (dir.includes(',')) return dir.split(',').filter(Boolean).flatMap((d) => findPlanCases(path.resolve(d), kind));
  const kindOf = (d) => { try { return JSON.parse(fs.readFileSync(path.join(d, 'case.json'), 'utf8').replace(/^﻿/, '')).kind; } catch { return null; } };
  if (fs.existsSync(path.join(dir, 'case.json'))) return kindOf(dir) === kind ? [{ name: path.basename(dir), dir }] : [];
  return fs.readdirSync(dir, { withFileTypes: true }).filter((e) => e.isDirectory() && kindOf(path.join(dir, e.name)) === kind).map((e) => ({ name: e.name, dir: path.join(dir, e.name) })).sort((a, b) => a.name.localeCompare(b.name));
}

async function planMain(o, out, project) {
  const cases = findPlanCases(o.cases.includes(',') ? o.cases : path.resolve(o.cases), o.kind);
  if (!cases.length) throw new Error(`no ${o.kind} case in ${o.cases}`);
  const b = spawnSync('dotnet', ['build', '-c', 'Release', '-nologo', '-v', 'q', project], { encoding: 'utf8', windowsHide: true });
  if (b.status !== 0) throw new Error(`core-tests build failed:\n${(b.stdout || '').slice(-1200)}`);
  const readJson = (f) => JSON.parse(fs.readFileSync(f, 'utf8').replace(/^﻿/, ''));
  const prepared = cases.map((c) => {
    const cdir = path.join(out, c.name); fs.mkdirSync(cdir, { recursive: true });
    dotnet(project, ['--base-plan-prep', c.dir, cdir], `prep ${c.name}`);
    const meta = readJson(path.join(cdir, 'meta.json'));
    const world = /^[0-9a-f]{32}$/.test(meta.world || '') ? meta.world : crypto.createHash('md5').update(`judge-run:${c.name}`).digest('hex');
    return { ...c, cdir, meta, world, text: fs.readFileSync(path.join(cdir, 'prompt.txt'), 'utf8') };
  });
  let bridge = null, url = o.bridge, calls = 0, stopped = false;
  if (o.startPort != null) { bridge = await startBridge(o, out); url = bridge.url; }
  const summary = { out, url, kind: o.kind, members: o.members, reps: o.reps, cases: [] };
  try {
    for (const c of prepared) {
      const ansFile = path.join(c.cdir, 'answers.jsonl');
      fs.writeFileSync(ansFile, '');
      const runs = [];
      for (const member of o.members)
        for (let rep = 1; rep <= o.reps; rep++) {
          let text = c.text; const tries = [];
          for (let asked = 1; asked <= 2; asked++) {
            if (o.maxCalls && calls >= o.maxCalls) { stopped = true; break; }
            const body = { member, world: c.world, kind: o.kind, base: c.meta.base, map_text: text, map_hash: c.meta.map_hash, prompt_rev: c.meta.prompt_rev, host_notes: [], images: [] };
            let r = null;
            for (let t = 0; t < 4; t++) { r = await post(url, body, o.timeoutSec * 1000); if (r.status !== 409) break; await new Promise((s) => setTimeout(s, 5000)); }
            if (r.status !== 409) calls++;
            const j = r.j || {};
            const late = j.map_hash !== undefined && (j.map_hash !== body.map_hash || j.prompt_rev !== body.prompt_rev);
            const answered = r.status === 200 && (!j.error || j.error === 'parse') && !late;
            const adir = path.join(c.cdir, `${member}-r${rep}-a${asked}`); fs.mkdirSync(adir, { recursive: true });
            fs.writeFileSync(path.join(adir, 'prompt.txt'), text);
            fs.writeFileSync(path.join(adir, 'raw.txt'), j.raw ?? '');
            let v = null;
            if (answered) { dotnet(project, ['--base-plan-check', c.dir, path.join(adir, 'raw.txt'), String(asked), adir], `check ${c.name}`); v = readJson(path.join(adir, 'verdict.json')); }
            const line = { case: c.name, member, rep, asked, turn: 1, status: r.status, ok: !!j.ok, error: j.error || null, detail: j.detail || null, ms: j.ms ?? r.ms, model: j.model || null, effort: j.effort || null, usage: j.usage ?? null,
              prompt_chars: text.length, late, result: v ? v.result : late ? 'Late' : 'CallFailed', next: v ? v.next || v.result : null, verdict: v, raw: j.raw ?? '' };
            fs.appendFileSync(ansFile, JSON.stringify(line) + '\n');
            tries.push(line);
            console.log(`  ${c.name} ${member} #${rep} ask ${asked}: ${r.status} ${j.ok ? 'ok' : j.error} ${j.ms ?? r.ms} ms effort ${j.effort || '-'} → ${line.next || line.result}${v && v.error ? ` (${v.error})` : ''}`);
            // 기지 설계 3판 2.2: turn 2 only when turn 1 has warnings of its own or cut row tiles (the C# text: turn2-prompt.txt)
            if (v && v.next === 'AcceptThenAsk' && !(o.maxCalls && calls >= o.maxCalls)) {
              const t2 = fs.readFileSync(path.join(adir, 'turn2-prompt.txt'), 'utf8');
              const body2 = { ...body, map_text: t2 };
              let r2 = null;
              for (let t = 0; t < 4; t++) { r2 = await post(url, body2, o.timeoutSec * 1000); if (r2.status !== 409) break; await new Promise((q) => setTimeout(q, 5000)); }
              if (r2.status !== 409) calls++;
              const j2 = r2.j || {};
              const late2 = j2.map_hash !== undefined && (j2.map_hash !== body2.map_hash || j2.prompt_rev !== body2.prompt_rev);
              const answered2 = r2.status === 200 && (!j2.error || j2.error === 'parse') && !late2;
              const adir2 = path.join(c.cdir, `${member}-r${rep}-a${asked}-t2`); fs.mkdirSync(adir2, { recursive: true });
              fs.writeFileSync(path.join(adir2, 'prompt.txt'), t2);
              fs.writeFileSync(path.join(adir2, 'raw.txt'), j2.raw ?? '');
              let v2 = null;
              if (answered2) { dotnet(project, ['--base-plan-check', c.dir, path.join(adir2, 'raw.txt'), String(asked), adir2, '2'], `check ${c.name} turn 2`); v2 = readJson(path.join(adir2, 'verdict.json')); }
              const line2 = { case: c.name, member, rep, asked, turn: 2, status: r2.status, ok: !!j2.ok, error: j2.error || null, detail: j2.detail || null, ms: j2.ms ?? r2.ms, model: j2.model || null, effort: j2.effort || null, usage: j2.usage ?? null,
                prompt_chars: t2.length, late: late2, result: v2 ? v2.next : 'Close', next: v2 ? v2.next : 'Close', verdict: v2, raw: j2.raw ?? '' };
              fs.appendFileSync(ansFile, JSON.stringify(line2) + '\n');
              tries.push(line2);
              console.log(`  ${c.name} ${member} #${rep} turn 2: ${r2.status} ${j2.ok ? 'ok' : j2.error} ${j2.ms ?? r2.ms} ms effort ${j2.effort || '-'} → ${line2.next}`);
            }
            if (!v || v.result !== 'AskAgain') break;
            text = fs.readFileSync(path.join(adir, 'retry-prompt.txt'), 'utf8');
          }
          if (tries.length) runs.push({ member, rep, tries });
          if (stopped) break;
        }
      const s = planSummary(o.kind, runs);
      summary.cases.push({ name: c.name, map_hash: c.meta.map_hash, prompt_rev: c.meta.prompt_rev, prompt_chars: c.text.length, ...s });
      console.log(`${c.name}: n ${s.n} accept ${s.accept} (first ${s.accept_first}, after ask again ${s.accept_second}; taken at once ${s.accept_now}, turn 2 ${s.turn2}: closed ${s.turn2_close} fixed ${s.turn2_fixed}; effort ${s.efforts.join('/') || '-'}) none ${s.none} failed ${s.call_failed}` +
        (o.kind === 'base_plan' && s.overlay === false ? ' [칸 덧사실 없음: 낙관일 수 있음]' : '') + (o.kind === 'base_plan' ? ` STRICT ${s.strict}/${s.n} path_fail ${s.path_fail} digs ${s.with_digs}/${s.n} farm_ok ${s.farm_ok} keep_lost ${JSON.stringify(s.keep_lost)} rects ${s.rects} miscount ${s.miscount} over ${s.over} near_unmet ${s.near_unmet} moves ${s.moves} (max ${s.moves_max}, not misfit ${s.moves_not_misfit}, blocked ${s.moves_blocked})` : ` not_all ${s.not_all} totals ${JSON.stringify(s.totals)}`) +
        ` ms ${s.ms_mean} tokens in ${s.tokens_in} out ${s.tokens_out}`);
      if (stopped) { console.log(`stopped: --max-calls ${o.maxCalls} reached`); break; }
    }
  } finally {
    if (bridge) bridge.child.kill();
  }
  summary.calls = calls; summary.stopped = stopped;
  fs.writeFileSync(path.join(out, 'summary.json'), JSON.stringify(summary, null, 1));
  console.log(`JUDGE-RUN OK: ${o.kind} ${prepared.length} case(s) × ${o.members.length} member(s) × ${o.reps}, ${calls} call(s) → ${out}`);
  return summary;
}

// per case: a run is one member × rep (its first answer and, after an AskAgain, the second); the last verdict counts
export function planSummary(kind, runs) {
  const t1 = (r) => r.tries.filter((t) => (t.turn || 1) === 1);
  const last = (r) => { const l = t1(r); return l.length ? l[l.length - 1] : r.tries[r.tries.length - 1]; };
  const all = runs.flatMap((r) => r.tries);
  const vs = runs.map((r) => last(r).verdict).filter(Boolean);
  const acc = runs.filter((r) => last(r).result === 'Accept');
  const mean = (a) => (a.length ? Math.round(a.reduce((p, q) => p + q, 0) / a.length) : null);
  const s = {
    n: runs.length, calls: all.length, accept: acc.length, accept_first: runs.filter((r) => r.tries[0].result === 'Accept').length,
    accept_second: acc.filter((r) => t1(r).length > 1).length, none: runs.filter((r) => last(r).result === 'None').length,
    // 3판 2.2: turn 1 taken at once (no warning of its own), turn 2 asked, and how it ended; the efforts the bridge said
    accept_now: runs.filter((r) => last(r).next === 'Accept').length, turn2: runs.filter((r) => r.tries.some((t) => t.turn === 2)).length,
    turn2_close: runs.filter((r) => r.tries.some((t) => t.turn === 2 && t.next === 'Close')).length, turn2_fixed: runs.filter((r) => r.tries.some((t) => t.turn === 2 && t.next === 'Accept')).length,
    efforts: [...new Set(all.map((t) => t.effort).filter(Boolean))],
    call_failed: runs.filter((r) => last(r).result === 'CallFailed' || last(r).result === 'Late').length,
    ms_mean: mean(all.map((t) => t.ms).filter((x) => typeof x === 'number')),
    // the CLI's usage: cached is a part of input (claude: input 2844, cached 2842), reasoning is told apart from output
    tokens_in: all.reduce((p, t) => p + (t.usage?.input || 0), 0), tokens_cached: all.reduce((p, t) => p + (t.usage?.cached || 0), 0),
    tokens_out: all.reduce((p, t) => p + (t.usage?.output || 0), 0), tokens_reasoning: all.reduce((p, t) => p + (t.usage?.reasoning || 0), 0),
    errors: all.map((t) => t.verdict?.error || t.error).filter(Boolean),
  };
  if (kind === 'base_plan') {
    const av = acc.map((r) => last(r).verdict);
    const rects = all.flatMap((t) => t.verdict?.rects || []);
    Object.assign(s, {
      // HEAD 결정 (B6 통과 정의, 설계 9장 그대로): a run passes when Check accepts (asking again included), the path holds, the dig
      // tiles are really left after the check where the case needs digs, and the farm room fills the plan — all four (verdict.strict)
      strict: av.filter((v) => v.strict).length, overlay: vs.length ? vs.every((v) => v.overlay) : null,
      path_fail: av.filter((v) => v.path_ok === false).length, with_digs: av.filter((v) => v.dig_tiles > 0).length, farm_ok: av.filter((v) => v.farm_ok).length,
      signal_solved: av.filter((v) => v.signal_solved).length, keep_lost: av.map((v) => v.keep_lost).filter((x) => x !== null && x !== undefined),
      dig_tiles: av.map((v) => v.dig_tiles), dig_asked: av.map((v) => v.dig_asked), farm_room: av.map((v) => `${v.farm_room}/${v.farm_total}`), slots: av.map((v) => v.slots.length),
      rects: rects.length, miscount: rects.filter((r) => r.miscount).length, over: rects.filter((r) => r.over.length).length,
      shifts: rects.filter((r) => r.miscount).map((r) => `${r.kind}:${r.best[0]},${r.best[1]}`), bad_tiles: rects.reduce((p, r) => p + r.bad, 0), rect_tiles: rects.reduce((p, r) => p + r.tiles, 0),
      // 기지 설계 ②단계 N4 (5.3 끝): N2's 10-tile misses, the moves kept (all from the lines not fitting the design?), the moves dropped as
      // the object may not move (a full or unread chest, moved within 24 h, asked once, no stand) — over the accepted runs
      near_unmet: av.reduce((p, v) => p + (v.near_unmet || 0), 0), moves: av.reduce((p, v) => p + (v.moves ? v.moves.length : 0), 0),
      moves_max: av.reduce((p, v) => Math.max(p, v.moves ? v.moves.length : 0), 0), moves_not_misfit: av.reduce((p, v) => p + (v.moves ? v.moves.filter((m) => !m.misfit).length : 0), 0),
      moves_blocked: av.reduce((p, v) => p + (v.moves_blocked || 0), 0), moves_items: av.map((v) => (v.moves || []).map((m) => `${m.n}:${m.item}:${m.owner}`).join(' ')),
    });
  } else {
    Object.assign(s, { not_all: vs.filter((v) => v.not_all).length, totals: vs.map((v) => v.total), crops: vs.map((v) => v.crops.map((c) => `${c.seed}:${c.tiles}`).join(' ')) });
  }
  return s;
}

export async function main(argv) {
  const o = parseArgs(argv);
  const out = path.resolve(o.out || fs.mkdtempSync(path.join(os.tmpdir(), 'judge-run-')));
  fs.mkdirSync(out, { recursive: true });
  const project = o.project || CORE_TESTS;
  if (PLAN_KINDS.includes(o.kind)) return planMain(o, out, project);
  const cases = findCases(path.resolve(o.cases));
  if (!cases.length) throw new Error(`no case in ${o.cases}`);
  if (cases.some((c) => fs.existsSync(path.join(c.dir, 'area-input.json')))) {
    const b = spawnSync('dotnet', ['build', '-c', 'Release', '-nologo', '-v', 'q', project], { encoding: 'utf8', windowsHide: true });
    if (b.status !== 0) throw new Error(`core-tests build failed:\n${(b.stdout || '').slice(-1200)}`);
  }
  // 1. the prompts (C# AIBaseAreaMap.Prompt) or the given texts
  const prepared = [];
  for (const c of cases) {
    const cdir = path.join(out, c.name); fs.mkdirSync(cdir, { recursive: true });
    const input = path.join(c.dir, 'area-input.json');
    const notesFile = path.join(c.dir, 'notes.txt');
    const notes = fs.existsSync(notesFile) ? fs.readFileSync(notesFile, 'utf8').split(/\r?\n/).map((s) => s.trim()).filter(Boolean) : o.notes;
    if (fs.existsSync(input)) dotnet(project, ['--base-area-prep', input, cdir, ...notes], `prep ${c.name}`);
    else { fs.copyFileSync(path.join(c.dir, 'prompt.txt'), path.join(cdir, 'prompt.txt')); fs.copyFileSync(path.join(c.dir, 'meta.json'), path.join(cdir, 'meta.json')); }
    const meta = JSON.parse(fs.readFileSync(path.join(cdir, 'meta.json'), 'utf8').replace(/^﻿/, ''));
    const world = /^[0-9a-f]{32}$/.test(meta.world || '') ? meta.world : crypto.createHash('md5').update(`judge-run:${c.name}`).digest('hex');
    prepared.push({ ...c, cdir, input: fs.existsSync(input) ? input : null, meta, world, notes, text: fs.readFileSync(path.join(cdir, 'prompt.txt'), 'utf8') });
  }
  // 2. the calls, one at a time (the bridge allows one judgement per world)
  let bridge = null, url = o.bridge;
  if (o.startPort != null) { bridge = await startBridge(o, out); url = bridge.url; }
  const summary = { out, url, members: o.members, reps: o.reps, cases: [] };
  try {
    for (const c of prepared) {
      const ansFile = path.join(c.cdir, 'answers.jsonl');
      fs.writeFileSync(ansFile, '');
      for (const member of o.members)
        for (let rep = 1; rep <= o.reps; rep++) {
          const body = { member, world: c.world, kind: 'base_area', base: c.meta.base, map_text: c.text, map_hash: c.meta.map_hash, prompt_rev: c.meta.prompt_rev, host_notes: c.notes, images: [] };
          let r = null;
          for (let tries = 0; tries < 4; tries++) { r = await post(url, body, o.timeoutSec * 1000); if (r.status !== 409) break; await new Promise((s) => setTimeout(s, 5000)); }
          const j = r.j || {};
          const late = j.map_hash !== undefined && (j.map_hash !== body.map_hash || j.prompt_rev !== body.prompt_rev);
          fs.appendFileSync(ansFile, JSON.stringify({ case: c.name, member, rep, status: r.status, ok: !!j.ok, error: j.error || null, detail: j.detail || null, ms: j.ms ?? r.ms, model: j.model || null,
            raw: j.raw ?? '', answer: j.answer ?? null, map_hash: j.map_hash ?? null, prompt_rev: j.prompt_rev ?? null, late, usage: j.usage ?? null }) + '\n');
          console.log(`  ${c.name} ${member} #${rep}: ${r.status} ${j.ok ? 'ok' : j.error} ${j.ms ?? r.ms} ms`);
        }
      // 3. the score (C# AIBaseAreaRules on every raw answer)
      let score = null;
      if (c.input) {
        const truth = path.join(c.dir, 'truth.json');
        dotnet(project, ['--base-area-score', c.input, ansFile, fs.existsSync(truth) ? truth : '-', path.join(c.cdir, 'score.json')], `score ${c.name}`);
        score = JSON.parse(fs.readFileSync(path.join(c.cdir, 'score.json'), 'utf8').replace(/^﻿/, ''));
        for (const [m, s] of Object.entries(score.members))
          console.log(`${c.name} ${m}: n ${s.n} failed ${s.call_failed} bad ${s.bad} edge_recall ${s.edge_recall} false_tiles ${s.false_tiles} zone_recall ${s.zone_recall} iou ${s.iou} agree ${s.agree} ms ${s.ms_mean} (choice ${s.mode})`);
        console.log(`${c.name} fallback: ${JSON.stringify(score.fallback.zones)} edge_recall ${score.fallback.metrics.edge_recall} false_tiles ${score.fallback.metrics.false_tiles}`);
      } else console.log(`${c.name}: no area-input.json — answers kept, not scored`);
      summary.cases.push({ name: c.name, map_hash: c.meta.map_hash, prompt_rev: c.meta.prompt_rev, prompt_chars: c.text.length, scored: !!score, members: score?.members ?? null, fallback: score?.fallback ?? null, truth: score?.truth ?? null });
    }
  } finally {
    if (bridge) bridge.child.kill();
  }
  fs.writeFileSync(path.join(out, 'summary.json'), JSON.stringify(summary, null, 1));
  console.log(`JUDGE-RUN OK: ${prepared.length} case(s) × ${o.members.length} member(s) × ${o.reps} → ${out}`);
  return summary;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2)).catch((e) => { console.error(`JUDGE-RUN FAILED: ${e.message}`); process.exit(1); });
}
