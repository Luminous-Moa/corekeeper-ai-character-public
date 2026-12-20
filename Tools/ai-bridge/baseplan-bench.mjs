// baseplan-bench.mjs — 4-arm offline comparison runner for base_plan:
//   baseline    : current 3rd-edition prompt + up to 2 turns (system_mode: default)
//   precomputed : Arm A — enhanced Turn-1 fact sheet + extended 2-turn check (prefix_text + system_mode: default)
//   combined    : Arm B — enhanced Turn-1 summary in prefix_text + 3-tool loop (find_sites/inspect_region/simulate_plan) + 1-slot commit
//   pure        : Arm C — minimal overview in prefix_text + 4-tool loop (+ inspect_base) + 1-slot commit
//
// Runs strictly through POST /v1/judge (the real bridge path: claude-cli / codex-cli / anthropic-api / openai-api, or --fake)
// and invokes a pre-built BasePlanTool executable (--tool-exe) directly per call (no `dotnet run` overhead per round).
//
// Usage:
//   node Tools/ai-bridge/baseplan-bench.mjs --cases <dir[,dir2]> [--arms baseline,precomputed,combined,pure]
//     [--members claude,gpt] [--reps 1] [--deadline-sec 240] [--max-rounds 3] [--out <dir>]
//     [--tool-exe <path/to/CoreTests.exe>] (--bridge <url> | --start-bridge <port>)
//     [--config <bridge config.json>] [--fake [<fake-chat.mjs>]] [--fake-tool] [--seed <str>] [--allow-live]
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import http from 'node:http';
import crypto from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';
import { startBridge, findPlanCases } from './judge-run.mjs';
import { MAP_TEXT_MAX, oneObject } from './judge.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const LIVE_PORT = 8331;
export const ARMS = ['baseline', 'precomputed', 'combined', 'pure'];
export const TOOL_ARMS = new Set(['combined', 'pure']);
const MAX_CALLS_PER_ROUND = 4;
const FORCE_FINAL_RESERVE_SEC = 35;
const MIN_CALL_TIMEOUT_SEC = 10;

const readJson = (f) => JSON.parse(fs.readFileSync(f, 'utf8').replace(/^\uFEFF/, ''));
const fileHash = (f) => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');

function inputHashes(caseDir) {
  const file = path.join(caseDir, 'case.json');
  const area = path.resolve(caseDir, readJson(file).area || 'area-input.json');
  return { case: fileHash(file), area: fs.existsSync(area) ? fileHash(area) : null };
}

export function defaultToolExe() {
  const names = process.platform === 'win32'
    ? ['CoreTests.exe', 'CoreTests.dll']
    : ['CoreTests', 'CoreTests.dll'];
  const base = path.resolve(HERE, '..', 'core-tests', 'bin', 'Release');
  if (!fs.existsSync(base)) return path.join(base, 'net10.0', names[0]);
  const tfms = fs.readdirSync(base, { withFileTypes: true }).filter((e) => e.isDirectory()).map((e) => e.name).sort().reverse();
  for (const tfm of tfms) {
    for (const name of names) {
      const cand = path.join(base, tfm, name);
      if (fs.existsSync(cand)) return cand;
    }
  }
  return path.join(base, 'net10.0', names[0]);
}

export function parseArgs(argv) {
  const o = {
    cases: '',
    arms: [...ARMS],
    members: ['claude'],
    reps: 1,
    deadlineSec: 240,
    maxRounds: 3,
    out: '',
    toolExe: process.env.BASEPLAN_TOOL_EXE || '',
    bridge: '',
    startPort: null,
    config: '',
    fake: false,
    fakeModule: '',
    fakeTool: false,
    seed: '',
    allowLive: false,
  };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    const next = () => {
      if (i + 1 >= argv.length) throw new Error(`${a} requires a value`);
      return argv[++i];
    };
    if (a === '--cases') o.cases = next();
    else if (a === '--arms') o.arms = next().split(',').map((s) => s.trim()).filter(Boolean);
    else if (a === '--members') o.members = next().split(',').map((s) => s.trim()).filter(Boolean);
    else if (a === '--reps') o.reps = Math.max(1, Number.parseInt(next(), 10) || 1);
    else if (a === '--deadline-sec') o.deadlineSec = Math.max(15, Number.parseInt(next(), 10) || 240);
    else if (a === '--max-rounds') o.maxRounds = Math.max(1, Number.parseInt(next(), 10) || 3);
    else if (a === '--out') o.out = next();
    else if (a === '--tool-exe') o.toolExe = path.resolve(next());
    else if (a === '--bridge') o.bridge = next();
    else if (a === '--start-bridge') o.startPort = Number.parseInt(next(), 10);
    else if (a === '--config') o.config = path.resolve(next());
    else if (a === '--seed') o.seed = next();
    else if (a === '--allow-live') o.allowLive = true;
    else if (a === '--fake-tool') o.fakeTool = true;
    else if (a === '--fake') {
      o.fake = true;
      if (i + 1 < argv.length && !argv[i + 1].startsWith('--')) o.fakeModule = path.resolve(argv[++i]);
    } else {
      throw new Error(`unknown argument ${a}`);
    }
  }
  if (!o.cases) throw new Error('--cases <dir> is required');
  if (!o.arms.length) throw new Error('--arms must name at least one arm');
  for (const arm of o.arms) {
    if (!ARMS.includes(arm)) throw new Error(`unknown arm "${arm}" (expected: ${ARMS.join(', ')})`);
  }
  if (!o.members.length) throw new Error('--members must name at least one member');
  if (o.bridge && o.startPort != null) {
    throw new Error('--bridge and --start-bridge cannot be used together');
  }
  if (o.fake && o.bridge) {
    throw new Error('--fake cannot be used with --bridge (refused to prevent calling a live/paid bridge)');
  }
  if (o.startPort != null && (!Number.isInteger(o.startPort) || o.startPort < 0 || o.startPort > 65535)) {
    throw new Error('--start-bridge requires a valid port number');
  }
  if (!o.bridge && o.startPort == null) o.startPort = 0;
  const port = o.startPort != null ? o.startPort : Number(new URL(o.bridge).port || 80);
  if (port === LIVE_PORT && !o.allowLive) {
    throw new Error(`port ${LIVE_PORT} is the live bridge (refused without --allow-live)`);
  }
  return o;
}

function postJudge(baseUrl, body, clientTimeoutMs) {
  return new Promise((resolve) => {
    const u = new URL('/v1/judge', baseUrl);
    const data = Buffer.from(JSON.stringify(body), 'utf8');
    const t0 = Date.now();
    const req = http.request(
      {
        host: u.hostname,
        port: u.port,
        path: u.pathname,
        method: 'POST',
        agent: false,
        headers: { 'Content-Type': 'application/json', 'Content-Length': data.length },
      },
      (res) => {
        const parts = [];
        res.on('data', (d) => parts.push(d));
        res.on('end', () => {
          let j = null;
          try { j = JSON.parse(Buffer.concat(parts).toString('utf8')); } catch { /* non-JSON */ }
          resolve({ status: res.statusCode, j, ms: Date.now() - t0 });
        });
      },
    );
    req.setTimeout(clientTimeoutMs, () => req.destroy(new Error('client timeout')));
    req.on('error', (e) => resolve({ status: 0, j: { ok: false, error: 'client', detail: String(e.message || e) }, ms: Date.now() - t0 }));
    req.end(data);
  });
}

async function callJudgeWithBusyRetry(baseUrl, body, timeoutSec, deadlineAt) {
  let r = null;
  for (let attempt = 0; attempt < 4; attempt++) {
    const remainingMs = deadlineAt - Date.now();
    if (remainingMs < MIN_CALL_TIMEOUT_SEC * 1000) return { status: 0, j: { error: 'timeout' }, ms: 0 };
    const timeout_sec = Math.min(timeoutSec, Math.floor(remainingMs / 1000));
    r = await postJudge(baseUrl, { ...body, timeout_sec }, Math.min(remainingMs, (timeout_sec + 15) * 1000));
    if (r.status !== 409) break;
    if (attempt === 3 || remainingMs < 2000 + MIN_CALL_TIMEOUT_SEC * 1000) break;
    await new Promise((res) => setTimeout(res, 2000));
  }
  return r;
}

function runToolExe(toolExe, args, label, deadlineAt = null) {
  const t0 = Date.now();
  let bin = toolExe;
  let argv = args;
  if (/\.(m?js|cjs)$/i.test(toolExe)) {
    bin = process.execPath;
    argv = [toolExe, ...args];
  } else if (/\.dll$/i.test(toolExe)) {
    bin = 'dotnet';
    argv = [toolExe, ...args];
  }
  const timeout = deadlineAt == null ? 0 : Math.max(1, deadlineAt - Date.now());
  const r = spawnSync(bin, argv, { encoding: 'utf8', windowsHide: true, timeout });
  const ms = Date.now() - t0;
  if (r.error) throw new Error(`${label}: failed to execute ${toolExe}: ${r.error.message}`, { cause: r.error });
  if (r.status !== 0) {
    throw new Error(`${label}: tool exit ${r.status}\n${(r.stdout || '').slice(-800)}\n${(r.stderr || '').slice(-800)}`);
  }
  return { ms, stdout: (r.stdout || '').trim(), stderr: (r.stderr || '').trim() };
}

// Built-in pure-JS fake BasePlanTool for --fake-tool / offline dry-run verification without dotnet.
function createFakeToolRunner() {
  const fakeLayout = (plan) => ({
    zones: plan.zones || [],
    slots: [...(plan.slots || []), ...(plan.rows || [])],
    unplaced: [],
  });

  return {
    prepArm(caseDir, arm, outDir) {
      const t0 = Date.now();
      fs.mkdirSync(outDir, { recursive: true });
      const caseName = path.basename(caseDir);
      const firstDesign = readJson(path.join(caseDir, 'case.json')).first_design === true;
      const hash = crypto.createHash('sha256').update(`${caseName}:${arm}`).digest('hex').slice(0, 16);
      const world = crypto.createHash('md5').update(`fake-bench:${caseName}`).digest('hex');
      const meta = {
        kind: 'base_plan',
        world,
        base: { id: 'base', x: 0, y: 0 },
        map_hash: hash,
        prompt_rev: 4,
        arm,
        first_design: firstDesign,
        system_mode: TOOL_ARMS.has(arm) && !firstDesign ? 'base_plan_tools' : '',
      };
      fs.writeFileSync(path.join(outDir, 'meta.json'), JSON.stringify(meta, null, 2));
      if (arm === 'baseline') {
        const prompt = `[BENCH ARM=baseline CASE=${caseName}]\n[지도]\n.....\n[사실] 기본 3판 프롬프트\n`;
        fs.writeFileSync(path.join(outDir, 'prompt.txt'), prompt);
      } else {
        const prefix = `[BENCH ARM=${arm} CASE=${caseName}]\n[불변 접두부] 지도 및 규칙 스냅샷 (${arm})\n` + 'x'.repeat(256) + '\n';
        const turn = `[턴 1 요청] arm=${arm} case=${caseName} 설계를 진행하라.\n`;
        fs.writeFileSync(path.join(outDir, 'prefix.txt'), prefix);
        fs.writeFileSync(path.join(outDir, 'turn.txt'), turn);
        fs.writeFileSync(path.join(outDir, 'prompt.txt'), prefix + '\n' + turn);
      }
      return { ms: Date.now() - t0 };
    },
    toolExec(caseDir, sessionStatePath, rawReplyPath, outDir) {
      const t0 = Date.now();
      fs.mkdirSync(outDir, { recursive: true });
      const raw = fs.existsSync(rawReplyPath) ? fs.readFileSync(rawReplyPath, 'utf8') : '';
      let state = { round: 0, has_draft: false, draft_raw: '' };
      if (fs.existsSync(sessionStatePath)) {
        try { state = readJson(sessionStatePath); } catch { /* */ }
      }
      const obj = oneObject(raw).obj;
      const fakeScorecard = {
        accepted: true, committable: true, path_ok: true, signal_solved: true,
        cuts: 0, own_warnings: 0, total_warnings: 0, dig_tiles: 0,
        zone_fragments: { craft: 1, store: 1, farm: 1, path: 1, total: 4 },
        min_aisle_width: 2, core_open_sides: 4, core_clear_tiles: 8, avg_walk_steps: 4.0,
        real10_unmet: 0, overflow20_stations: 0, overflow20_materials: 0, tie20_stations: 0, unopened_near: 0,
        power: { generators: 0, powered: 0, unpowered: 0, overlaps: 0 },
        order_sim: { forward: { placed: 2, fallbacks: 0, unplaced: 0 }, reverse: { placed: 2, fallbacks: 0, unplaced: 0 } },
        automation_overlaps: [],
      };
      const fakeVerdict = {
        kind: 'base_plan', case: path.basename(caseDir), asked: 1, turn: 1,
        result: 'Accept', next: 'Accept', strict: true, path_ok: true, farm_ok: true,
        cuts: 0, own_warnings: 0, near_unmet: 0, warnings: [],
      };
      let out;
      if (obj && Array.isArray(obj.zones)) {
        fakeScorecard.committable = obj.zones.length > 0;
        fs.writeFileSync(path.join(outDir, 'final-raw.txt'), JSON.stringify(obj), 'utf8');
        out = {
          status: 'final', case: path.basename(caseDir), round: state.round, calls_executed: 0,
          committed: false, commit_why: '', error: '', tool_output: fakeScorecard.committable ? '' : 'committable=false',
          verdict: { ...fakeVerdict, ...fakeLayout(obj) }, scorecard: fakeScorecard,
        };
      } else if (obj && obj.action === 'commit') {
        if (state.has_draft && state.draft_committable && state.draft_raw) {
          fs.writeFileSync(path.join(outDir, 'final-raw.txt'), state.draft_raw, 'utf8');
          out = {
            status: 'final', case: path.basename(caseDir), round: state.round, calls_executed: 0,
            committed: true, commit_why: obj.why || '', error: '', tool_output: '',
            verdict: { ...fakeVerdict, ...fakeLayout(JSON.parse(state.draft_raw)) }, scorecard: fakeScorecard,
          };
        } else {
          state.has_draft = false;
          state.draft_committable = false;
          state.draft_raw = '';
          out = {
            status: 'invalid', case: path.basename(caseDir), round: state.round, calls_executed: 0,
            committed: false, commit_why: '', error: 'no committable draft in session', tool_output: '',
            verdict: null, scorecard: null,
          };
        }
      } else if (obj && ((obj.action === 'tools' && Array.isArray(obj.calls)) || obj.tool)) {
        const calls = (Array.isArray(obj.calls) ? obj.calls : [obj]).slice(0, MAX_CALLS_PER_ROUND);
        state.round = (state.round || 0) + 1;
        const lines = [`[도구 결과 — 라운드 ${state.round}]`];
        let scorecard = null;
        for (const c of calls) {
          const name = toolName(c);
          if (name === 'simulate_plan') {
            const draft = draftFrom(c);
            state.has_draft = !!draft;
            state.draft_committable = Array.isArray(draft?.zones) && draft.zones.length > 0;
            state.draft_raw = draft ? JSON.stringify(draft) : '';
            scorecard = draft ? { ...fakeScorecard, committable: state.draft_committable } : null;
            lines.push(`- ${name}: committable=${state.draft_committable} cuts=0 dig_tiles=0 avg_walk_steps=4`);
          } else {
            lines.push(`- ${name}: fake ok`);
          }
        }
        out = {
          status: 'tools', case: path.basename(caseDir), round: state.round, calls_executed: calls.length,
          committed: false, commit_why: '', error: '', tool_output: lines.join('\n'),
          verdict: null, scorecard,
        };
      } else {
        out = {
          status: 'invalid', case: path.basename(caseDir), round: state.round, calls_executed: 0,
          committed: false, commit_why: '', error: 'invalid tool reply', tool_output: '',
          verdict: null, scorecard: null,
        };
      }
      fs.mkdirSync(path.dirname(sessionStatePath), { recursive: true });
      fs.writeFileSync(sessionStatePath, JSON.stringify(state, null, 2), 'utf8');
      fs.writeFileSync(path.join(outDir, 'result.json'), JSON.stringify(out, null, 2), 'utf8');
      return { ms: Date.now() - t0 };
    },
    checkOne(caseDir, rawFile, asked, outDir, turn = 1) {
      const t0 = Date.now();
      fs.mkdirSync(outDir, { recursive: true });
      const raw = fs.existsSync(rawFile) ? fs.readFileSync(rawFile, 'utf8') : '';
      let parsed = null;
      try { parsed = JSON.parse(raw); } catch { /* */ }
      const hasZones = !!(parsed && Array.isArray(parsed.zones));
      const needsTurn2 = turn === 1 && hasZones && parsed.why === 'needs-turn2';
      const verdict = {
        kind: 'base_plan',
        case: path.basename(caseDir),
        asked,
        turn,
        result: hasZones ? 'Accept' : 'None',
        ...fakeLayout(parsed || {}),
        next: hasZones ? (needsTurn2 ? 'AcceptThenAsk' : 'Accept') : 'None',
        strict: hasZones,
        path_ok: hasZones,
        farm_ok: hasZones,
        cuts: 0,
        own_warnings: needsTurn2 ? 1 : 0,
        near_unmet: 0,
        scorecard: {
          accepted: hasZones, committable: hasZones, path_ok: hasZones, signal_solved: hasZones,
          cuts: 0, own_warnings: needsTurn2 ? 1 : 0, total_warnings: needsTurn2 ? 1 : 0, dig_tiles: 0,
          zone_fragments: { craft: 1, store: 1, farm: 1, path: 1, total: 4 },
          min_aisle_width: 2, core_open_sides: 4, core_clear_tiles: 8, avg_walk_steps: 4.0,
          real10_unmet: 0, overflow20_stations: 0, overflow20_materials: 0, tie20_stations: 0, unopened_near: 0,
          power: { generators: 0, powered: 0, unpowered: 0, overlaps: 0 },
          order_sim: { forward: { placed: 2, fallbacks: 0, unplaced: 0 }, reverse: { placed: 2, fallbacks: 0, unplaced: 0 } },
          automation_overlaps: [],
        },
        warnings: needsTurn2 ? ['fake turn2 check requested'] : [],
      };
      if (needsTurn2) {
        fs.writeFileSync(path.join(outDir, 'turn2-prompt.txt'), '[결과 지도]\n[경고] 확인 후 확정 또는 수정하라.\n');
      }
      fs.writeFileSync(path.join(outDir, 'verdict.json'), JSON.stringify(verdict, null, 2));
      return { ms: Date.now() - t0 };
    },
  };
}

function createExeToolRunner(toolExe) {
  return {
    prepArm(caseDir, arm, outDir) {
      fs.mkdirSync(outDir, { recursive: true });
      if (arm === 'baseline') {
        try {
          return runToolExe(toolExe, ['--base-plan-prep-arm', caseDir, arm, outDir], `prep-arm ${arm}`);
        } catch {
          return runToolExe(toolExe, ['--base-plan-prep', caseDir, outDir], `prep ${arm}`);
        }
      }
      return runToolExe(toolExe, ['--base-plan-prep-arm', caseDir, arm, outDir], `prep-arm ${arm}`);
    },
    toolExec(caseDir, sessionStatePath, rawReplyPath, outDir, deadlineAt) {
      fs.mkdirSync(outDir, { recursive: true });
      return runToolExe(toolExe, ['--base-plan-tool-exec', caseDir, sessionStatePath, rawReplyPath, outDir], 'tool-exec', deadlineAt);
    },
    checkOne(caseDir, rawFile, asked, outDir, turn = 1, deadlineAt) {
      fs.mkdirSync(outDir, { recursive: true });
      return runToolExe(toolExe, ['--base-plan-check', caseDir, rawFile, String(asked), outDir, String(turn)], `check turn ${turn}`, deadlineAt);
    },
  };
}

// Built-in fake chat module written to temp when --fake is used without a custom module.
function writeBuiltInFakeChat(outDir) {
  const file = path.join(outDir, '_fake-bench-chat.mjs');
  const code = `
const DRAFT = {
  zones: [
    { id: 'craft', kind: 'craft', rects: [[-6, 2, -1, 6]] },
    { id: 'store', kind: 'store', rects: [[1, 2, 6, 6]] },
    { id: 'farm1', kind: 'farm', rects: [[-6, -6, 6, -2]] },
    { id: 'path1', kind: 'path', rects: [[-6, -1, 6, 1]] },
  ],
  rows: [
    { zone: 'craft', kind: 'make', from: [-6, 6], to: [-2, 6], front: 'S' },
    { zone: 'store', kind: 'chest', from: [1, 6], to: [5, 6], front: 'S' },
  ],
  slots: [], digs: [], moves: [], keep: false, why: 'fake-ok',
};
export default async function (member, system, turn, sec, opts = {}) {
  const prefix = opts.turnPrefix || '';
  const all = prefix + '\\n' + turn;
  const cached = prefix && (turn.includes('[도구 결과') || turn.includes('[도구 오류')) ? prefix.length : 0;
  const cacheWrite = prefix && !cached ? prefix.length : 0;
  const makeResp = (obj) => {
    const text = JSON.stringify(obj);
    return {
      ok: true, text, ms: 12, detail: '', model: 'fake-bench-model', effort: opts.effort || 'high',
      usage: { input: system.length + prefix.length + turn.length, output: text.length, cached, cache_write: cacheWrite, cost_usd: 0.001 },
    };
  };
  if (all.includes('ARM=pure')) {
    if (!turn.includes('라운드 1]')) {
      return makeResp({ action: 'tools', calls: [{ tool: 'inspect_base' }, { tool: 'find_sites', kind: 'row', use: 'make' }] });
    }
    if (!turn.includes('라운드 2]')) {
      return makeResp({ action: 'tools', calls: [{ tool: 'simulate_plan', draft: DRAFT, render_crop: true }] });
    }
    return makeResp({ action: 'commit', why: 'simulated ok' });
  }
  if (all.includes('ARM=combined')) {
    if (!turn.includes('라운드 1]')) {
      return makeResp({ action: 'tools', calls: [{ tool: 'find_sites', kind: 'power' }, { tool: 'simulate_plan', draft: DRAFT, render_crop: true }] });
    }
    return makeResp({ action: 'commit', why: 'combined simulated ok' });
  }
  if (all.includes('ARM=precomputed') && !turn.includes('[결과 지도]')) {
    return makeResp({ ...DRAFT, why: 'needs-turn2' });
  }
  if (turn.includes('[결과 지도]')) {
    return makeResp({ ...DRAFT, why: 'turn2-final' });
  }
  return makeResp(DRAFT);
}
`;
  fs.writeFileSync(file, code, 'utf8');
  return file;
}

function emptyUsage() {
  return { input: 0, output: 0, cached: 0, cache_write: 0, cost_usd: null };
}

function addUsage(acc, u) {
  if (!u || typeof u !== 'object') return;
  acc.input += Number(u.input) || 0;
  acc.output += Number(u.output) || 0;
  acc.cached += Number(u.cached) || 0;
  acc.cache_write += Number(u.cache_write) || 0;
  if (typeof u.cost_usd === 'number' && Number.isFinite(u.cost_usd)) {
    acc.cost_usd = Number(((acc.cost_usd ?? 0) + u.cost_usd).toFixed(6));
  }
}

function percentile(values, p) {
  if (!values.length) return null;
  const sorted = [...values].sort((a, b) => a - b);
  const idx = Math.min(sorted.length - 1, Math.max(0, Math.ceil(sorted.length * p) - 1));
  return Math.round(sorted[idx]);
}

function mean(values) {
  if (!values.length) return null;
  return Math.round(values.reduce((a, b) => a + b, 0) / values.length);
}

export function buildBlindMapping(runs, seed = '') {
  const rngSeed = seed || crypto.randomBytes(8).toString('hex');
  const keyed = runs.map((r, idx) => ({
    r,
    sortKey: crypto.createHash('sha256').update(`${rngSeed}:${idx}:${r.case}:${r.arm}:${r.member}:${r.rep}`).digest('hex'),
  }));
  keyed.sort((a, b) => a.sortKey.localeCompare(b.sortKey));
  const mapping = [];
  const manifest = [];
  keyed.forEach(({ r }, i) => {
    const blindId = `B${String(i + 1).padStart(3, '0')}`;
    r.blind_id = blindId;
    const pngName = `${r.case}_${blindId}.png`;
    const blindRawRel = path.posix.join('blind-inputs', `${r.case}_${blindId}.raw.txt`);
    mapping.push({
      blind_id: blindId,
      case: r.case,
      arm: r.arm,
      member: r.member,
      rep: r.rep,
      run_dir: r.run_dir,
      final_raw: r.final_raw_path,
      blind_raw: blindRawRel,
      verdict: r.verdict_path,
      png_name: pngName,
    });
    if (r.complete_plan === false) return;
    manifest.push({
      blind_id: blindId,
      case: r.case,
      case_dir: r.case_dir,
      final_raw: blindRawRel,
      png_name: pngName,
    });
  });
  return { seed: rngSeed, mapping, manifest };
}

export function aggregateRuns(runs) {
  const summarizeGroup = (group) => {
    const llmMs = group.map((r) => r.llm_ms).filter((x) => typeof x === 'number');
    const toolMs = group.map((r) => r.tool_ms).filter((x) => typeof x === 'number');
    const usage = emptyUsage();
    for (const r of group) addUsage(usage, r.usage);
    const accepted = group.filter((r) => r.submitted !== false && (r.verdict?.result === 'Accept' || r.verdict?.next === 'Accept')).length;
    const replies = group.reduce((n, r) => n + (r.responses || 0), 0);
    const completed = group.filter((r) => r.complete_plan).length;
    const passed = group.filter((r) => r.comparison_pass).length;
    const strict = group.filter((r) => r.submitted !== false && r.verdict?.strict === true).length;
    const timeouts = group.filter((r) => r.timed_out).length;
    const forceFinals = group.filter((r) => r.force_final).length;
    const committed = group.filter((r) => r.committed).length;
    const roundsTotal = group.reduce((a, r) => a + (r.rounds || 0), 0);
    const toolCallsTotal = group.reduce((a, r) => a + (r.tool_calls || 0), 0);
    const cacheRatio = usage.input > 0 ? Number((usage.cached / usage.input).toFixed(4)) : 0;
    return {
      n: group.length,
      responses: replies,
      complete_plans: completed,
      comparison_pass: passed,
      comparison_rate: group.length ? Number((passed / group.length).toFixed(3)) : 0,
      reviewed: group.filter((r) => r.review?.reviewed).length,
      reviewed_unchanged: group.filter((r) => r.review?.reviewed && r.review.same_layout === true).length,
      reviewed_revised: group.filter((r) => r.review?.reviewed && r.review.same_layout === false).length,
      accept: accepted,
      strict,
      accept_rate: group.length ? Number((accepted / group.length).toFixed(3)) : 0,
      strict_rate: group.length ? Number((strict / group.length).toFixed(3)) : 0,
      p50_llm_ms: percentile(llmMs, 0.5),
      p90_llm_ms: percentile(llmMs, 0.9),
      mean_llm_ms: mean(llmMs),
      mean_tool_ms: mean(toolMs),
      mean_rounds: group.length ? Number((roundsTotal / group.length).toFixed(2)) : 0,
      mean_tool_calls: group.length ? Number((toolCallsTotal / group.length).toFixed(2)) : 0,
      usage,
      cache_hit_ratio: cacheRatio,
      timeouts,
      force_finals: forceFinals,
      committed,
    };
  };

  const byArm = {};
  for (const arm of ARMS) {
    const g = runs.filter((r) => r.arm === arm);
    if (g.length) byArm[arm] = summarizeGroup(g);
  }
  const byCaseArm = {};
  const caseNames = [...new Set(runs.map((r) => r.case))].sort();
  for (const c of caseNames) {
    byCaseArm[c] = {};
    for (const arm of ARMS) {
      const g = runs.filter((r) => r.case === c && r.arm === arm);
      if (g.length) byCaseArm[c][arm] = summarizeGroup(g);
    }
  }
  const { responses, complete_plans, comparison_pass } = summarizeGroup(runs);
  return { total_runs: runs.length, responses, complete_plans, comparison_pass, by_arm: byArm, by_case_arm: byCaseArm };
}

export function renderMarkdownReport(summary, runs) {
  const lines = [
    '# base_plan 4-Arm Offline Comparison Report',
    '',
    `- Generated ${new Date().toISOString()}`,
    `- ${summary.total_runs} runs, ${summary.responses} replies, ${summary.complete_plans} complete layouts and ${summary.comparison_pass} passing layouts`,
    `- Cases include ${Object.keys(summary.by_case_arm).join(', ') || '-'}`,
    `- ${summary.fake ? 'Simulated' : 'Model'} replies with ${summary.fake_tool ? 'simulated checks' : 'C# checks'}`,
    '',
    'Replies include tool requests. A complete layout has accepted zones and placement slots. A pass also requires strict and committable results, no unplaced demand or fallbacks in either order, and completion within the deadline.',
    '',
    '## Overall by Arm',
    '',
    '| Arm | n | Replies | Complete | Pass | Accept | Strict | p50 LLM ms | p90 LLM ms | Mean Tool ms | Mean Rounds | Input | Cached | Cache Write | Cache Hit | Cost USD | Timeouts | Force Final |',
    '|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|',
  ];
  for (const [arm, s] of Object.entries(summary.by_arm)) {
    const cost = s.usage.cost_usd == null ? '-' : s.usage.cost_usd.toFixed(4);
    lines.push(
      `| ${arm} | ${s.n} | ${s.responses} | ${s.complete_plans} | ${s.comparison_pass}/${s.n} | ${s.accept}/${s.n} | ${s.strict}/${s.n} | ${s.p50_llm_ms ?? '-'} | ${s.p90_llm_ms ?? '-'} | ${s.mean_tool_ms ?? '-'} | ${s.mean_rounds} | ${s.usage.input} | ${s.usage.cached} | ${s.usage.cache_write} | ${(s.cache_hit_ratio * 100).toFixed(1)}% | ${cost} | ${s.timeouts} | ${s.force_finals} |`,
    );
  }
  lines.push('', '## Per-Case Breakdown', '');
  lines.push('| Case | Arm | n | Replies | Complete | Pass | Accept | Strict | p50 LLM ms | Mean Tool ms | Mean Rounds | Cached / Input | Timeouts |');
  lines.push('|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|');
  for (const [cName, armMap] of Object.entries(summary.by_case_arm)) {
    for (const [arm, s] of Object.entries(armMap)) {
      lines.push(
        `| ${cName} | ${arm} | ${s.n} | ${s.responses} | ${s.complete_plans} | ${s.comparison_pass}/${s.n} | ${s.accept}/${s.n} | ${s.strict}/${s.n} | ${s.p50_llm_ms ?? '-'} | ${s.mean_tool_ms ?? '-'} | ${s.mean_rounds} | ${s.usage.cached}/${s.usage.input} | ${s.timeouts} |`,
      );
    }
  }
  lines.push('', '## Blind PNG Evaluation Index', '');
  lines.push('| Blind ID | Case | PNG Output | Pass | Strict | LLM ms | Tool ms | Rounds |');
  lines.push('|---|---|---|---:|---:|---:|---:|---:|');
  for (const r of [...runs].sort((a, b) => String(a.blind_id || '').localeCompare(String(b.blind_id || '')))) {
    lines.push(
      `| ${r.blind_id || '-'} | ${r.case} | ${r.complete_plan ? `${r.case}_${r.blind_id}.png` : '-'} | ${r.comparison_pass ? 'YES' : 'NO'} | ${r.verdict?.strict ? 'YES' : 'NO'} | ${r.llm_ms} | ${r.tool_ms} | ${r.rounds} |`,
    );
  }
  lines.push('');
  return lines.join('\n');
}

function judgeTrace({ status, j, ms }) {
  return {
    status, ok: !!j?.ok, error: j?.error || null, ms: j?.ms ?? ms, usage: j?.usage ?? null,
    model: j?.model ?? null, effort: j?.effort ?? null, response_chars: j?.raw?.trim().length || 0,
  };
}

const toolName = (call) => (String(call?.tool || '').trim() || String(call?.name || '').trim()).toLowerCase();

function draftFrom(call) {
  const args = call?.args || call;
  const draft = args?.draft ?? (Array.isArray(args?.zones) ? args : null);
  return typeof draft === 'string' ? oneObject(draft).obj : draft;
}

// Compare submitted design fields without counting an explanation edit as a layout change.
function layoutOf(plan) {
  const layout = { keep: plan.keep === true };
  for (const key of ['zones', 'rows', 'slots', 'digs', 'moves', 'walls', 'doors']) {
    layout[key] = Array.isArray(plan[key]) ? plan[key].map((item) => {
      if (item && typeof item === 'object' && !Array.isArray(item)) {
        const { why, ...fields } = item;
        return fields;
      }
      return item;
    }) : plan[key] ?? [];
  }
  return layout;
}

function reviewMetrics(sc) {
  if (!sc) return null;
  // All quantitative fields come from C#. Detailed issue and row lists stay in the round's result.json.
  return Object.fromEntries(Object.entries(sc).filter(([, value]) => !Array.isArray(value)));
}

function validationFeedback(result) {
  if (result.tool_output?.trim()) return result.tool_output;
  const { verdict, scorecard } = result;
  return [
    verdict?.error, verdict?.path_why, verdict?.signal_why,
    ...(scorecard?.access_issues || []),
    ...(verdict?.warnings || []),
  ].filter(Boolean).join('\n') || '유효한 전체 설계와 배치 조건을 확인하세요.';
}

function toolTurn(prep, history, forceFinal) {
  const end = forceFinal
    ? '\n\n[마감 안내] 최종 설계 JSON({"zones":[...],...})을 바로 낸다. 마지막 simulate_plan이 committable=true일 때만 {"action":"commit","why":"..."}도 가능하다.'
    : '';
  let available = MAP_TEXT_MAX - prep.prefixText.length - prep.turnText.length - end.length;
  let recent = '';
  for (let i = history.length - 1; i >= 0; i--) {
    const entry = '\n\n' + history[i];
    if (entry.length > available) {
      const omitted = '\n[분량 제한으로 일부 기록 생략]';
      if (available > omitted.length) recent = (recent ? '' : entry.slice(0, available - omitted.length)) + omitted + recent;
      break;
    }
    recent = entry + recent;
    available -= entry.length;
  }
  return prep.turnText + recent + end;
}

function comparisonIssues(verdict, scorecard, complete, error) {
  const issues = [];
  if (error) issues.push(error);
  if (!complete) issues.push('incomplete_plan');
  if (verdict?.strict !== true) issues.push('strict');
  if (scorecard?.committable !== true) issues.push('committable');
  if (verdict?.unplaced?.length > 0) issues.push('unplaced');
  for (const order of ['forward', 'reverse']) {
    const sim = scorecard?.order_sim?.[order];
    if (sim?.unplaced == null || sim?.fallbacks == null) issues.push(order + '_unverified');
    else {
      if (sim.unplaced !== 0) issues.push(order + '_unplaced');
      if (sim.fallbacks !== 0) issues.push(order + '_fallbacks');
    }
  }
  return issues;
}

async function runSingleArm({ runner, url, caseInfo, arm, prep, member, rep, runDir, deadlineSec, maxRounds }) {
  fs.mkdirSync(runDir, { recursive: true });
  const tStart = Date.now();
  const deadlineAt = tStart + deadlineSec * 1000;
  const usage = emptyUsage();
  let llmMs = 0;
  let toolMs = 0;
  let rounds = 0;
  let toolCalls = 0;
  let timedOut = false;
  let forceFinal = false;
  let committed = false;
  let submitted = false;
  let finalRaw = '';
  let finalError = null;
  let verdict = null;
  let scorecard = null;
  const trace = [];

  function checkedReply(run, file) {
    const started = Date.now();
    const entry = trace.at(-1);
    try {
      entry.tool_ms = run().ms;
      return readJson(file);
    } catch (e) {
      timedOut = e.cause?.code === 'ETIMEDOUT';
      finalError = timedOut ? 'deadline' : 'tool_error';
      entry.tool_error = e.message;
      entry.tool_ms ??= Date.now() - started;
      return null;
    } finally {
      toolMs += entry.tool_ms;
    }
  }

  const remainingSec = () => Math.floor((deadlineAt - Date.now()) / 1000);
  const callTimeoutSec = () => Math.max(MIN_CALL_TIMEOUT_SEC, Math.min(deadlineSec, remainingSec() - 5));

  const finalRawPath = path.join(runDir, 'final-raw.txt');
  const verdictPath = path.join(runDir, 'verdict.json');
  const useTools = TOOL_ARMS.has(arm) && !prep.meta.first_design && (prep.meta.system_mode === 'base_plan_tools' || !('system_mode' in prep.meta));
  const review = {
    simulations: [], reviewed: false,
    skipped_reason: prep.meta.first_design ? 'first_design' : arm !== 'combined' ? 'other_arm' : !useTools ? 'tools_disabled' : null,
    initial: null, final: null, same_draft: null, same_layout: null, decision: null, decision_why: null,
  };
  let firstDraft = null;
  let pendingReview = null;

  if (!useTools) {
    // Non-tool arms: baseline & precomputed (up to 2 turns, matching mod flow)
    let curTurn = prep.turnText;
    for (let asked = 1; asked <= 2; asked++) {
      if (remainingSec() < MIN_CALL_TIMEOUT_SEC) { timedOut = true; finalError = 'deadline'; break; }
      const tSec = callTimeoutSec();
      const body = {
        member,
        world: prep.world,
        kind: 'base_plan',
        base: prep.meta.base,
        map_text: curTurn,
        map_hash: prep.meta.map_hash,
        prompt_rev: prep.meta.prompt_rev,
        timeout_sec: tSec,
        system_mode: 'default',
        host_notes: [],
        ...(prep.prefixText ? { prefix_text: prep.prefixText } : {}),
      };
      const r = await callJudgeWithBusyRetry(url, body, tSec, deadlineAt);
      rounds++;
      const j = r.j || {};
      llmMs += typeof j.ms === 'number' ? j.ms : r.ms;
      addUsage(usage, j.usage);
      const rdir = path.join(runDir, `ask-${asked}`);
      fs.mkdirSync(rdir, { recursive: true });
      const rawFile = path.join(rdir, 'raw.txt');
      fs.writeFileSync(rawFile, j.raw ?? '', 'utf8');
      trace.push({ step: `ask-${asked}`, ...judgeTrace(r) });
      if (j.error === 'timeout' || r.status === 0) { timedOut = true; finalError = j.error || 'timeout'; break; }
      if (r.status !== 200 || (j.error && j.error !== 'parse')) { finalError = j.error || `http_${r.status}`; break; }
      finalRaw = j.raw ?? '';
      verdict = checkedReply(() => runner.checkOne(caseInfo.dir, rawFile, asked, rdir, 1, deadlineAt), path.join(rdir, 'verdict.json'));
      if (!verdict) break;
      scorecard = verdict?.scorecard ?? null;
      submitted = verdict.result === 'Accept';
      if (verdict.next === 'AcceptThenAsk') {
        if (remainingSec() < MIN_CALL_TIMEOUT_SEC) { timedOut = true; finalError = 'deadline'; break; }
        const t2Path = path.join(rdir, 'turn2-prompt.txt');
        if (fs.existsSync(t2Path)) {
          // CheckOne includes the baseline prompt. Other arms already carry their own map and rules in prefix_text.
          let t2Text = fs.readFileSync(t2Path, 'utf8');
          const start = t2Text.search(/^=====\r?\n\[2턴\]/m);
          if (prep.prefixText && start >= 0) t2Text = t2Text.slice(start);
          const t2Sec = callTimeoutSec();
          const body2 = { ...body, map_text: t2Text, timeout_sec: t2Sec };
          const r2 = await callJudgeWithBusyRetry(url, body2, t2Sec, deadlineAt);
          rounds++;
          const j2 = r2.j || {};
          llmMs += typeof j2.ms === 'number' ? j2.ms : r2.ms;
          addUsage(usage, j2.usage);
          const rdir2 = path.join(runDir, `ask-${asked}-t2`);
          fs.mkdirSync(rdir2, { recursive: true });
          const rawFile2 = path.join(rdir2, 'raw.txt');
          fs.writeFileSync(rawFile2, j2.raw ?? '', 'utf8');
          trace.push({ step: `ask-${asked}-t2`, ...judgeTrace(r2) });
          if (j2.error === 'timeout' || r2.status === 0) { timedOut = true; finalError = j2.error || 'timeout'; }
          else if (r2.status === 200 && (!j2.error || j2.error === 'parse')) {
            const v2 = checkedReply(() => runner.checkOne(caseInfo.dir, rawFile2, asked, rdir2, 2, deadlineAt), path.join(rdir2, 'verdict.json'));
            if (!v2) break;
            if (v2.next === 'Accept') {
              finalRaw = j2.raw ?? '';
              verdict = v2;
              scorecard = v2?.scorecard ?? null;
            }
            else if (v2.why !== 'confirm') finalError = v2.error || 'invalid_revision';
          }
          else finalError = j2.error || `http_${r2.status}`;
        } else finalError = 'missing_revision_prompt';
        break;
      }
      if (verdict.result !== 'AskAgain') break;
      const retryPath = path.join(rdir, 'retry-prompt.txt');
      if (!fs.existsSync(retryPath)) break;
      curTurn = prep.prefixText
        ? `${prep.turnText}\n[앞 답을 읽지 못함] ${verdict.error || '응답 형식 오류'}\n[답 형식]에 맞는 JSON 하나를 쓴다.`
        : fs.readFileSync(retryPath, 'utf8');
    }
  } else {
    // Tool arms: combined & pure (multi-round with fixed prefix_text, C# session state, and 1-slot commit)
    const history = [];
    const sessionStatePath = path.join(runDir, 'session-state.json');
    let directReviewUsed = false;
    for (let round = 1; round <= maxRounds + 1; round++) {
      const rem = remainingSec();
      if (rem < MIN_CALL_TIMEOUT_SEC) {
        timedOut = true;
        finalError = 'deadline';
        break;
      }
      const isForceFinal = round > maxRounds || rem <= FORCE_FINAL_RESERVE_SEC;
      if (isForceFinal) forceFinal = true;
      const tSec = callTimeoutSec();
      const turnText = toolTurn(prep, history, isForceFinal);
      const body = {
        member,
        world: prep.world,
        kind: 'base_plan',
        base: prep.meta.base,
        map_text: turnText,
        map_hash: prep.meta.map_hash,
        prompt_rev: prep.meta.prompt_rev,
        timeout_sec: tSec,
        system_mode: 'base_plan_tools',
        host_notes: [],
        ...(prep.prefixText ? { prefix_text: prep.prefixText } : {}),
      };
      const r = await callJudgeWithBusyRetry(url, body, tSec, deadlineAt);
      rounds++;
      const j = r.j || {};
      llmMs += typeof j.ms === 'number' ? j.ms : r.ms;
      addUsage(usage, j.usage);
      const rdir = path.join(runDir, `round-${round}`);
      fs.mkdirSync(rdir, { recursive: true });
      const rawFile = path.join(rdir, 'raw.txt');
      fs.writeFileSync(rawFile, j.raw ?? '', 'utf8');
      trace.push({ round, force_final: isForceFinal, ...judgeTrace(r) });

      if (pendingReview) {
        const { event, output } = pendingReview;
        const included = !!output && turnText.includes(output);
        fs.writeFileSync(path.join(rdir, 'review-turn.txt'), turnText, 'utf8');
        if (included && r.status === 200) {
          event.presented_round = round;
          if (!j.error && j.raw?.trim()) {
            event.reply_round = round;
            review.reviewed = true;
          }
        }
        pendingReview = null;
      }

      if (j.error === 'timeout' || r.status === 0) { timedOut = true; finalError = j.error || 'timeout'; break; }
      if (r.status !== 200 || (j.error && j.error !== 'parse')) { finalError = j.error || `http_${r.status}`; break; }

      const answer = j.answer ?? oneObject(j.raw).obj;
      if (isForceFinal && answer && !('zones' in answer) && answer.keep !== true && (answer.tool || answer.calls)) {
        finalRaw = j.raw ?? '';
        finalError = 'tool_call_during_force_final';
        break;
      }
      const direct = Array.isArray(answer?.zones) || answer?.keep === true;
      let inputFile = rawFile;
      let request = answer;
      if (direct && arm === 'combined' && !directReviewUsed && review.simulations.length === 0) {
        directReviewUsed = true;
        if (round > Math.min(maxRounds, 3)) review.skipped_reason = 'round_limit';
        else if (isForceFinal || remainingSec() <= FORCE_FINAL_RESERVE_SEC) review.skipped_reason = 'deadline_reserve';
        else {
          // C# alone writes the session draft, checks its generation and authorizes a subsequent commit.
          request = { action: 'tools', calls: [{ tool: 'simulate_plan', args: { draft: answer } }] };
          inputFile = path.join(rdir, 'review-request.json');
          fs.writeFileSync(inputFile, JSON.stringify(request), 'utf8');
        }
      }
      const automatic = inputFile !== rawFile;
      const tres = checkedReply(() => runner.toolExec(caseInfo.dir, sessionStatePath, inputFile, rdir, deadlineAt), path.join(rdir, 'result.json'));
      if (!tres) { finalRaw = j.raw ?? ''; break; }
      toolCalls += Number(tres.calls_executed) || 0;
      trace.at(-1).tool_status = tres.status;

      if (tres.status === 'final') {
        committed = !!tres.committed;
        verdict = tres.verdict || null;
        scorecard = tres.scorecard || verdict?.scorecard || null;
        const fRaw = path.join(rdir, 'final-raw.txt');
        finalRaw = fs.existsSync(fRaw) ? fs.readFileSync(fRaw, 'utf8') : (j.raw ?? '');
        // A long first reply may leave time for a final correction but no further tool round.
        if (arm === 'combined' && !isForceFinal && !tres.committed && toolCalls === 0 &&
            review.skipped_reason === 'deadline_reserve' && !review.direct_feedback &&
            scorecard?.committable === false && remainingSec() >= MIN_CALL_TIMEOUT_SEC) {
          review.direct_feedback = { round, presented_round: null, reply_round: null };
          firstDraft = answer;
          review.initial = reviewMetrics(scorecard);
          pendingReview = { event: review.direct_feedback, output: validationFeedback(tres) };
          history.push('[직접 제출한 안]\n' + finalRaw, pendingReview.output);
          continue;
        }
        if (review.simulations.length || review.direct_feedback) {
          const finalPlan = oneObject(finalRaw).obj;
          review.final = reviewMetrics(scorecard);
          review.decision = committed ? 'commit' : 'submit';
          review.decision_why = (committed ? tres.commit_why : verdict?.why ?? finalPlan?.why) || null;
          if (firstDraft && finalPlan) {
            review.same_draft = isDeepStrictEqual(firstDraft, finalPlan);
            review.same_layout = isDeepStrictEqual(layoutOf(firstDraft), layoutOf(finalPlan));
          }
        }
        submitted = true;
        break;
      }
      if (tres.status === 'tools') {
        if (isForceFinal) {
          finalRaw = j.raw ?? '';
          finalError = 'tool_call_during_force_final';
          break;
        }
        const calls = Array.isArray(request?.calls) ? request.calls : [request];
        const sims = calls.slice(0, MAX_CALLS_PER_ROUND).filter((call) => toolName(call) === 'simulate_plan');
        if (sims.length > 0 && tres.calls_executed > 0) {
          const draft = draftFrom(sims.at(-1));
          if (review.simulations.length === 0) {
            firstDraft = draft;
            review.initial = reviewMetrics(tres.scorecard);
          }
          review.skipped_reason = null;
          review.simulations.push({
            source: automatic ? 'automatic' : 'model', round, count: sims.length,
            request: path.relative(runDir, inputFile), result: path.relative(runDir, path.join(rdir, 'result.json')),
            committable: tres.scorecard?.committable ?? null, presented_round: null, reply_round: null,
          });
          pendingReview = { event: review.simulations.at(-1), output: tres.tool_output };
          history.push(automatic ? `[직접 제출한 안]\n${j.raw}` : `[라운드 ${round}에 검토한 요청]\n${j.raw}`);
        }
        const decision = automatic
          ? (tres.scorecard?.committable === true
            ? '\n[검토 후 응답] 수정한 전체 설계나 현재 안의 확정 요청 {"action":"commit","why":"선택 근거"}을 낼 수 있다.'
            : '\n[검토 후 응답] 이 안은 확정할 수 없다. 수정한 전체 안을 내거나 도구로 다시 확인할 수 있다.')
          : '';
        history.push((tres.tool_output || `[도구 결과 — 라운드 ${round}]\n(빈 출력)`) + decision);
        continue;
      }
      // status === 'invalid'
      finalRaw = j.raw ?? '';
      verdict = tres.verdict || null;
      scorecard = tres.scorecard || verdict?.scorecard || null;
      if (!isForceFinal && round <= maxRounds) {
        history.push(`[도구 오류 — 라운드 ${round}]\n${tres.error || '응답 형식 오류'}`);
        if (tres.tool_output || verdict) history.push(validationFeedback(tres));
        continue;
      }
      finalError = tres.error || j.error || 'invalid';
      break;
    }
  }

  fs.writeFileSync(finalRawPath, finalRaw, 'utf8');
  if (verdict) fs.writeFileSync(verdictPath, JSON.stringify({ ...verdict, ...(scorecard ? { scorecard } : {}) }, null, 2), 'utf8');
  const totalMs = Date.now() - tStart;
  if (totalMs > deadlineSec * 1000) {
    timedOut = true;
    finalError ||= 'deadline';
  }
  const accepted = submitted && (verdict?.result === 'Accept' || verdict?.next === 'Accept');
  const complete = !!(accepted && verdict.zones?.some((z) => (z.tiles ?? z.rects?.length) > 0) && verdict.slots?.length);
  const issues = comparisonIssues(verdict, scorecard, complete, finalError);
  const record = {
    case: caseInfo.name,
    case_dir: caseInfo.dir,
    input_sha256: prep.hashes,
    started_at: new Date(tStart).toISOString(),
    map_hash: prep.meta.map_hash,
    prompt_rev: prep.meta.prompt_rev,
    submitted,
    arm,
    member,
    rep,
    blind_id: null,
    ok: !finalError && accepted,
    responses: trace.filter((entry) => entry.response_chars > 0).length,
    complete_plan: complete,
    comparison_pass: issues.length === 0,
    comparison_issues: issues,
    error: finalError,
    llm_ms: llmMs,
    tool_ms: toolMs,
    total_ms: totalMs,
    rounds,
    tool_calls: toolCalls,
    usage,
    timed_out: timedOut,
    force_final: forceFinal,
    committed,
    review,
    verdict,
    scorecard: scorecard ?? verdict?.scorecard ?? null,
    run_dir: runDir,
    final_raw_path: finalRawPath,
    verdict_path: verdict ? verdictPath : null,
    trace,
  };
  fs.writeFileSync(path.join(runDir, 'run.json'), JSON.stringify(record, null, 2), 'utf8');
  return record;
}

export async function runBench(argv) {
  const o = parseArgs(argv);
  const out = path.resolve(o.out || fs.mkdtempSync(path.join(os.tmpdir(), 'baseplan-bench-')));
  fs.mkdirSync(out, { recursive: true });
  const cases = findPlanCases(o.cases.includes(',') ? o.cases : path.resolve(o.cases), 'base_plan');
  if (!cases.length) throw new Error(`no base_plan case in ${o.cases}`);

  const toolExe = o.toolExe || defaultToolExe();
  const useFakeTool = !!o.fakeTool;
  if (!useFakeTool && !fs.existsSync(toolExe)) {
    throw new Error(`BasePlanTool executable not found: ${toolExe} (build Tools/core-tests once and pass --tool-exe, or pass --fake-tool explicitly)`);
  }
  const runner = useFakeTool ? createFakeToolRunner() : createExeToolRunner(toolExe);

  let fakeChatPath = o.fakeModule;
  if (o.fake && !fakeChatPath) fakeChatPath = writeBuiltInFakeChat(out);

  // Prep every case × arm once before calling the LLM.
  const preps = new Map();
  for (const c of cases) {
    const hashes = inputHashes(c.dir);
    for (const arm of o.arms) {
      const pdir = path.join(out, c.name, arm, '_prep');
      runner.prepArm(c.dir, arm, pdir);
      const meta = readJson(path.join(pdir, 'meta.json'));
      const world = /^[0-9a-f]{32}$/.test(meta.world || '')
        ? meta.world
        : crypto.createHash('md5').update(`baseplan-bench:${c.name}:${arm}`).digest('hex');
      const prefixPath = path.join(pdir, 'prefix.txt');
      const turnPath = path.join(pdir, 'turn.txt');
      const promptPath = path.join(pdir, 'prompt.txt');
      const prefixText = fs.existsSync(prefixPath) ? fs.readFileSync(prefixPath, 'utf8') : '';
      const turnText = fs.existsSync(turnPath)
        ? fs.readFileSync(turnPath, 'utf8')
        : fs.readFileSync(promptPath, 'utf8');
      preps.set(`${c.dir}::${arm}`, { meta, world, prefixText, turnText, pdir, hashes });
    }
  }

  let bridge = null;
  let url = o.bridge;
  if (o.startPort != null && !url) {
    bridge = await startBridge({ startPort: o.startPort, members: o.members, fake: fakeChatPath || undefined, config: o.config || undefined, allowLive: o.allowLive }, out);
    url = bridge.url;
  }

  const runs = [];
  const resultsFile = path.join(out, 'results.jsonl');
  fs.writeFileSync(resultsFile, '', 'utf8');
  try {
    for (const c of cases) {
      for (const arm of o.arms) {
        const prep = preps.get(`${c.dir}::${arm}`);
        for (const member of o.members) {
          for (let rep = 1; rep <= o.reps; rep++) {
            const requested = path.join(out, c.name, arm, `${member}-r${rep}`);
            const runDir = fs.existsSync(requested) ? fs.mkdtempSync(requested + '-') : requested;
            const rec = await runSingleArm({
              runner, url, caseInfo: c, arm, prep, member, rep, runDir,
              deadlineSec: o.deadlineSec, maxRounds: o.maxRounds,
            });
            runs.push(rec);
            console.log(`  ${c.name} [${arm}] ${member}#${rep}: complete=${rec.complete_plan} pass=${rec.comparison_pass} strict=${!!rec.verdict?.strict} rounds=${rec.rounds} tools=${rec.tool_calls} llm=${rec.llm_ms}ms tool=${rec.tool_ms}ms cached=${rec.usage.cached}/${rec.usage.input}`);
          }
        }
      }
    }
  } finally {
    if (bridge) bridge.child.kill();
  }

  const blind = buildBlindMapping(runs, o.seed);
  const blindInputsDir = path.join(out, 'blind-inputs');
  fs.mkdirSync(blindInputsDir, { recursive: true });
  for (const m of blind.mapping) {
    if (m.blind_raw && m.final_raw && fs.existsSync(m.final_raw)) {
      fs.copyFileSync(m.final_raw, path.join(out, m.blind_raw));
    }
  }
  for (const r of runs) fs.appendFileSync(resultsFile, JSON.stringify(r) + '\n', 'utf8');
  const summary = {
    out,
    arms: o.arms,
    members: o.members,
    reps: o.reps,
    deadline_sec: o.deadlineSec,
    max_rounds: o.maxRounds,
    fake: !!o.fake,
    fake_tool: useFakeTool,
    blind_seed: blind.seed,
    ...aggregateRuns(runs),
  };
  fs.writeFileSync(path.join(out, 'summary.json'), JSON.stringify(summary, null, 2), 'utf8');
  fs.writeFileSync(path.join(out, 'summary.md'), renderMarkdownReport(summary, runs), 'utf8');
  fs.writeFileSync(path.join(out, 'blind-key.json'), JSON.stringify({ seed: blind.seed, entries: blind.mapping }, null, 2), 'utf8');
  fs.writeFileSync(path.join(out, 'blind-render-manifest.json'), JSON.stringify({ entries: blind.manifest }, null, 2), 'utf8');
  console.log(`BASEPLAN-BENCH OK: ${runs.length} run(s) across ${o.arms.length} arm(s) → ${out}`);
  return { out, summary, runs, blind };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  runBench(process.argv.slice(2))
    .then(() => process.exit(0))
    .catch((e) => {
      console.error(`BASEPLAN-BENCH FAILED: ${e.message}`);
      process.exit(1);
    });
}
