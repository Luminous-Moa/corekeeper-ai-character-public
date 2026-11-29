// 기지 비전 설계 시뮬 (2026-11-22 줄설계 재설계서 3절): each map × each judge, turn 1 (the labelled picture + table → a zones+rows
// draft) and turn 2 (the draft laid on the map → confirm or a fixed answer), offline. Then index.html to compare by eye.
//   node Tools/vision-sim/run.mjs [--maps b2-fresh,b2-s2-core,b2-host,b2-scatter] [--models claude,neon] [--out <dir>] [--fake]
//                                  [--timeout 900] [--engine game [--from <dir>]]
//   --maps: core-tests b2 fixture names, Tools/vision-sim/cases names (real-*, make-real-cases.mjs) or case folder paths;
//           the results go to <out>\<case folder name>\<model>\
//   --models: claude · neon (gemini-4-neon-high, effort high) · neon-medium (gemini-4-neon-medium, effort medium)
// Needs Tools/vision-sim built (dotnet build -c Release in Tools/vision-sim). The judges:
//   claude  claude CLI, --model claude-opus-5-5 --effort high, images as stream-json base64 blocks, every tool off
//           (as ai-chatroom lib/agents/cli/claude.mjs)
//   neon    agy CLI, --model gemini-4-neon-high --effort high; agy reads only text on stdin, so the pictures are copied into an
//           empty folder that is the call's cwd and the model opens them with its file view tool (as ai-chatroom agy.mjs);
//           every permissioned tool denied (--settings)
// --fake: a made-up answer from space.json instead of a judge (the pipeline end to end, no model call).
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const REPO = path.resolve(HERE, '..', '..');
// VISION_SIM_EXE: another build of VisionSim (e.g. while a run uses the default one)
const EXE = process.env.VISION_SIM_EXE || path.join(HERE, 'bin', 'Release', 'net10.0', process.platform === 'win32' ? 'VisionSim.exe' : 'VisionSim');
const CASES = path.join(REPO, 'Tools', 'core-tests', 'fixtures', 'baseplan', 'b2');
const DEFAULT_OUT = 'C:\\Dev\\.head\\sessions\\코어키퍼-AI-캐릭터\\work\\2026-11\\2026-11-22-기지-비전-시뮬';

function arg(name, def) { const i = process.argv.indexOf(`--${name}`); return i > 0 && i + 1 < process.argv.length ? process.argv[i + 1] : def; }
const FAKE = process.argv.includes('--fake');
const MAPS = arg('maps', 'b2-fresh,b2-s2-core,b2-host,b2-scatter').split(',').filter(Boolean);
const MODELS = arg('models', 'claude,neon').split(',').filter(Boolean);
const OUT = path.resolve(arg('out', DEFAULT_OUT));
const TIMEOUT = Number(arg('timeout', '900')) * 1000;
// --input text: the contrast run — the game's text map in the prompt instead of the picture, no image sent (turn 2: a text result
// map); the results go to <case>\<model>-text\. --jobs: how many map × model runs at once
const TEXT = arg('input', 'image') === 'text';
const JOBS = Math.max(1, Number(arg('jobs', '6')));
// --prompt min (with --input text): information only — no principles, no must / must-not lines; results to <case>\<model>-text-min\
const MIN = arg('prompt', 'full') === 'min';
if (MIN && !TEXT) { console.error('--prompt min needs --input text'); process.exit(2); }
// --engine game (3판 7절 증명 1, no model call): the answers a run stored (--from <dir>, default the sim's results; the folder of
// --models / --input / --prompt, e.g. claude-text-min) read again by the mod's own code (VisionSim game: AIBasePlanRules.Check, rows laid
// as slots, ResultMap · Applied). Writes turn<N>-game-* into <out>\<case>\<folder>\ and <out>\replay.md: the plain apply's results
// (turn<N>-summary.txt, turn<N>-result.json of --from) beside the game's, and whether the game asks turn 2 (this answer's warnings or cuts).
const ENGINE = arg('engine', 'sim');
const FROM = path.resolve(arg('from', DEFAULT_OUT));
if (ENGINE !== 'sim' && ENGINE !== 'game') { console.error('--engine sim | game'); process.exit(2); }

const SYS_TEXT = '도구는 쓰지 않는다. 이 대화의 글만 보고 판단한다. 글이 정한 꼴의 답 하나만 쓴다.';
const SYS = '첨부한 그림 파일은 열어서 직접 보되, 그 밖의 도구는 쓰지 않는다. 이 대화의 글과 그림만 보고 판단한다. 글이 정한 꼴의 답 하나만 쓴다.';
const AGY_DENY = { permissions: { deny: ['command(*)', 'write_file(*)', 'read_url(*)', 'execute_url(*)', 'mcp(*)'] } };

function sim(...a) { return execFileSync(EXE, a, { encoding: 'utf8' }).trim(); }

function run(bin, args, { input, cwd, env, timeoutMs }) {
  return new Promise((resolve) => {
    const t0 = Date.now();
    const p = spawn(bin, args, { cwd, env: env || process.env, windowsHide: true });
    let stdout = '', stderr = '', killed = false;
    const timer = setTimeout(() => { killed = true; p.kill(); }, timeoutMs);
    p.stdout.on('data', (d) => { stdout += d; });
    p.stderr.on('data', (d) => { stderr += d; });
    p.on('error', (e) => { stderr += String(e); });
    p.on('close', (code) => { clearTimeout(timer); resolve({ code, stdout, stderr, killed, ms: Date.now() - t0 }); });
    if (input != null) p.stdin.end(input); else p.stdin.end();
  });
}

function findClaude() {
  const c = [path.join(os.homedir(), '.local', 'bin', 'claude.exe'), path.join(os.homedir(), '.local', 'bin', 'claude')];
  for (const f of c) if (fs.existsSync(f)) return f;
  return 'claude';
}
function findAgy() {
  const f = path.join(os.homedir(), 'AppData', 'Local', 'agy', 'bin', 'agy.exe');
  return fs.existsSync(f) ? f : 'agy';
}

async function callClaude(text, images, dir, tag) {
  const cwd = fs.mkdtempSync(path.join(os.tmpdir(), 'vsim-claude-'));
  const sysFile = path.join(cwd, 'system.md');
  fs.writeFileSync(sysFile, images.length ? SYS : SYS_TEXT);
  const content = images.map((f) => ({ type: 'image', source: { type: 'base64', media_type: 'image/png', data: fs.readFileSync(f).toString('base64') } }));
  content.push({ type: 'text', text });
  const input = JSON.stringify({ type: 'user', message: { role: 'user', content } }) + '\n';
  const args = ['-p', '--model', 'claude-opus-5-5', '--effort', 'high', '--tools', '', '--strict-mcp-config', '--no-session-persistence',
    '--setting-sources', '', '--system-prompt-file', sysFile, '--input-format', 'stream-json', '--output-format', 'stream-json', '--verbose'];
  const r = await run(findClaude(), args, { input, cwd, timeoutMs: TIMEOUT });
  fs.writeFileSync(path.join(dir, `${tag}-stream.jsonl`), r.stdout);
  if (r.stderr) fs.writeFileSync(path.join(dir, `${tag}-stderr.txt`), r.stderr);
  let out = '', usage = null, error = '';
  for (const line of r.stdout.split('\n')) {
    let j; try { j = JSON.parse(line); } catch { continue; }
    if (j.type === 'result') { out = j.is_error ? '' : String(j.result ?? ''); usage = j.usage || null; if (j.is_error) error = String(j.result ?? j.subtype); }
  }
  fs.rmSync(cwd, { recursive: true, force: true });
  return { text: out, usage, ms: r.ms, code: r.code, killed: r.killed, error: error || (r.code !== 0 ? r.stderr.slice(-400) : '') };
}

async function callNeon(text, images, dir, tag, model = 'gemini-4-neon-high', effort = 'high') {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'vsim-agy-'));
  const view = path.join(root, 'view'); const tmp = path.join(root, 'tmp');
  fs.mkdirSync(view); fs.mkdirSync(tmp);
  const names = images.map((f, i) => { const n = `photo${i + 1}.png`; fs.copyFileSync(f, path.join(view, n)); return n; });
  const prompt = !images.length ? `${SYS_TEXT}\n\n=====\n\n${text}` : `${SYS}\n\n=====\n\n${text}\n\n[사진 파일] 붙인 그림은 지금 작업 폴더에 ${names.join(', ')}로 있어(순서대로). 파일 보기 도구로 열어서 직접 봐. 다른 파일은 열지 마.`;
  const input = `${JSON.stringify({ event: 'user', message: { content: prompt } })}\n`;
  const args = ['--model', model, '--effort', effort, '--input-format', 'stream-json', '--output-format', 'stream-json',
    '--print-timeout', `${Math.round(TIMEOUT / 1000)}s`, '--settings', JSON.stringify(AGY_DENY)];
  const env = { ...process.env, TEMP: tmp, TMP: tmp, TMPDIR: tmp };
  const r = await run(findAgy(), args, { input, cwd: view, env, timeoutMs: TIMEOUT + 10000 });
  fs.writeFileSync(path.join(dir, `${tag}-stream.jsonl`), r.stdout);
  if (r.stderr) fs.writeFileSync(path.join(dir, `${tag}-stderr.txt`), r.stderr);
  let out = '', usage = null, error = '';
  for (const line of r.stdout.split('\n')) {
    let j; try { j = JSON.parse(line); } catch { continue; }
    if (j?.event === 'result' && j.result) { out = j.result.response || ''; usage = j.result.usage || null; if (j.result.status && j.result.status !== 'SUCCESS') error = `status=${j.result.status}`; }
  }
  fs.rmSync(root, { recursive: true, force: true });
  return { text: out, usage, ms: r.ms, code: r.code, killed: r.killed, error: error || (r.code !== 0 ? r.stderr.slice(-400) : '') };
}

// a made-up draft from space.json: R1's free rectangle split into craft · store above a 2-wide path and a farm below
function fakeAnswer(dir, turn) {
  if (turn === 2) return { text: '{"confirm":true}', usage: null, ms: 0, code: 0 };
  const sp = JSON.parse(fs.readFileSync(path.join(dir, 'space.json'), 'utf8'));
  const [x0, y0, x1, y1] = (sp.rooms[0] || { rect: [-5, -5, 5, 5] }).rect;
  const my = Math.floor((y0 + y1) / 2), mx = Math.floor((x0 + x1) / 2);
  const ans = {
    zones: [
      { id: 'craft', kind: 'craft', rects: [[x0, my + 2, mx - 1, y1]] },
      { id: 'store', kind: 'store', rects: [[mx + 2, my + 2, x1, y1]] },
      { id: 'farm1', kind: 'farm', rects: [[x0, y0, x1, my - 1]] },
      { id: 'path1', kind: 'path', rects: [[x0, my, x1, my + 1], [mx, my + 2, mx + 1, y1]] },
    ],
    rows: [
      { zone: 'craft', kind: 'make', from: [x0, y1], to: [Math.min(x0 + 3, mx - 1), y1], front: 'S' },
      { zone: 'craft', kind: 'smelt', from: [x0, my + 2], to: [Math.min(x0 + 2, mx - 1), my + 2], front: 'N' },
      { zone: 'craft', kind: 'cook', from: [mx - 1, my + 2], to: [mx - 1, my + 2], front: 'N' },
      { zone: 'store', kind: 'chest', from: [mx + 2, y1], to: [x1, y1], front: 'S' },
    ],
    slots: [], digs: [], moves: [], keep: false, why: 'fake',
  };
  return { text: JSON.stringify(ans), usage: null, ms: 0, code: 0 };
}

const CALL = {
  claude: callClaude,
  neon: (t, i, d, g) => callNeon(t, i, d, g, 'gemini-4-neon-high', 'high'),
  'neon-medium': (t, i, d, g) => callNeon(t, i, d, g, 'gemini-4-neon-medium', 'medium'),
  'neon-low': (t, i, d, g) => callNeon(t, i, d, g, 'gemini-4-neon-low', 'low'),
};

// a map: a case folder path, a name under Tools/vision-sim/cases (real-*), or a name under the core-tests b2 fixtures
function caseOf(map) {
  if (/[\\/]/.test(map) && fs.existsSync(path.join(map, 'case.json'))) return { dir: path.resolve(map), name: path.basename(path.resolve(map)) };
  const own = path.join(HERE, 'cases', map);
  if (fs.existsSync(path.join(own, 'case.json'))) return { dir: own, name: map };
  return { dir: path.join(CASES, map), name: map };
}

// case.json "situation" (a redesign …): one line put before the picture legend of the turn-1 and turn-2 prompts
function situate(caseDir, file) {
  let s = '';
  try { s = JSON.parse(fs.readFileSync(path.join(caseDir, 'case.json'), 'utf8')).situation || ''; } catch { /* none */ }
  if (!s || !fs.existsSync(file)) return;
  const t = fs.readFileSync(file, 'utf8');
  let i = t.indexOf('[그림 색]');
  if (i < 0) i = t.indexOf('[사람식 설계 원칙]');   // the text prompt: before the principles
  if (i < 0) i = t.indexOf('[게임 사실]');          // the min prompt: before the game's facts
  if (i >= 0) fs.writeFileSync(file, `${t.slice(0, i)}[상황] ${s}\n${t.slice(i)}`);
}

async function one(map, model) {
  if (!CALL[model]) throw new Error(`unknown model ${model} (claude · neon · neon-medium · neon-low)`);
  const cs = caseOf(map);
  const dir = path.join(OUT, cs.name, MIN ? `${model}-text-min` : TEXT ? `${model}-text` : model);
  const p1 = MIN ? 'turn1-prompt-text-min.txt' : TEXT ? 'turn1-prompt-text.txt' : 'turn1-prompt.txt';
  const p2 = MIN ? 'turn2-prompt-text-min.txt' : TEXT ? 'turn2-prompt-text.txt' : 'turn2-prompt.txt';
  fs.mkdirSync(dir, { recursive: true });
  const caseDir = cs.dir;
  console.log(sim('prep', caseDir, dir));
  situate(caseDir, path.join(dir, p1));
  const rec = { map, model, input: TEXT ? 'text' : 'image', prompt: MIN ? 'min' : 'full', fake: FAKE, at: new Date().toISOString(), turns: [] };
  const t1 = FAKE ? fakeAnswer(dir, 1) : await CALL[model](fs.readFileSync(path.join(dir, p1), 'utf8'), TEXT ? [] : [path.join(dir, 'turn1.png')], dir, 'turn1');
  fs.writeFileSync(path.join(dir, 'turn1-raw.txt'), t1.text);
  rec.turns.push({ turn: 1, ms: t1.ms, usage: t1.usage, code: t1.code, killed: t1.killed, error: t1.error });
  console.log(`  ${model} turn1 ${t1.ms}ms ${t1.error ? 'ERROR ' + t1.error : ''}`);
  console.log(sim('apply', caseDir, path.join(dir, 'turn1-raw.txt'), dir, '1'));
  situate(caseDir, path.join(dir, p2));
  const t2 = FAKE ? fakeAnswer(dir, 2) : await CALL[model](fs.readFileSync(path.join(dir, p2), 'utf8'), TEXT ? [] : [path.join(dir, 'turn1.png'), path.join(dir, 'turn1-result.png')], dir, 'turn2');
  fs.writeFileSync(path.join(dir, 'turn2-raw.txt'), t2.text);
  rec.turns.push({ turn: 2, ms: t2.ms, usage: t2.usage, code: t2.code, killed: t2.killed, error: t2.error });
  console.log(`  ${model} turn2 ${t2.ms}ms ${t2.error ? 'ERROR ' + t2.error : ''}`);
  const confirm = /"confirm"\s*:\s*true/.test(t2.text) && !/"zones"/.test(t2.text);
  rec.final = confirm ? 'turn1' : 'turn2';
  if (!confirm) console.log(sim('apply', caseDir, path.join(dir, 'turn2-raw.txt'), dir, '2'));
  fs.writeFileSync(path.join(dir, 'run.json'), JSON.stringify(rec, null, 2));
  return rec;
}

function esc(s) { return String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c])); }
function readOr(f, d = '') { try { return fs.readFileSync(f, 'utf8'); } catch { return d; } }

function index() {
  const maps = fs.readdirSync(OUT, { withFileTypes: true }).filter((d) => d.isDirectory()).map((d) => d.name).sort();
  let h = `<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>기지 비전 설계 비교</title>
<style>body{font-family:system-ui,sans-serif;margin:16px;background:#fafafa;color:#222}h2{margin-top:32px;border-bottom:2px solid #ccc}
.row{display:flex;gap:16px;flex-wrap:wrap;align-items:flex-start}.col{flex:1 1 420px;min-width:320px;background:#fff;border:1px solid #ddd;padding:8px;border-radius:6px}
img{width:100%;height:auto;image-rendering:pixelated;border:1px solid #ccc}pre{white-space:pre-wrap;font-size:12px;background:#f3f3f3;padding:6px;max-height:320px;overflow:auto}
details{margin-top:6px}.why{font-size:13px;background:#eef6ff;padding:6px;border-radius:4px}</style>
<h1>기지 비전 설계 비교</h1><p>지도마다: 1턴 입력 그림, 그리고 모델별 최종 결과(2턴에서 확정이면 1턴 결과, 고쳤으면 2턴 결과). 1턴 결과·요약·원답은 펼쳐 볼 수 있다.</p>`;
  for (const map of maps) {
    const models = fs.readdirSync(path.join(OUT, map), { withFileTypes: true }).filter((d) => d.isDirectory()).map((d) => d.name).sort();
    if (!models.length) continue;
    h += `<h2>${esc(map)}</h2><div class="row"><div class="col"><b>1턴 입력 그림</b><img src="${esc(map)}/${esc(models[0])}/turn1.png"><details><summary>공간 표</summary><pre>${esc(readOr(path.join(OUT, map, models[0], 'space.txt')))}</pre></details></div>`;
    for (const m of models) {
      const d = path.join(OUT, map, m);
      const rec = JSON.parse(readOr(path.join(d, 'run.json'), '{}'));
      const fin = rec.final === 'turn2' ? 2 : 1;
      let why = ''; try { const t = readOr(path.join(d, `turn${fin}-raw.txt`)); why = JSON.parse(t.slice(t.indexOf('{'), t.lastIndexOf('}') + 1)).why || ''; } catch { /* none */ }
      const secs = (rec.turns || []).map((t) => `${t.turn}턴 ${(t.ms / 1000).toFixed(0)}초${t.error ? ' 오류' : ''}`).join(' · ');
      h += `<div class="col"><b>${esc(m)}</b> — 최종: ${fin === 2 ? '2턴에서 고침' : '2턴에서 확정(1턴 그대로)'}${rec.fake ? ' (가짜 답)' : ''}<br><small>${esc(secs)}</small>
<img src="${esc(map)}/${esc(m)}/turn${fin}-result.png"><div class="why">${esc(why)}</div>
<details><summary>최종 요약</summary><pre>${esc(readOr(path.join(d, `turn${fin}-summary.txt`)))}</pre></details>
${fin === 2 ? `<details><summary>1턴 결과 그림·요약</summary><img src="${esc(map)}/${esc(m)}/turn1-result.png"><pre>${esc(readOr(path.join(d, 'turn1-summary.txt')))}</pre></details>` : ''}
<details><summary>원답</summary><pre>1턴:\n${esc(readOr(path.join(d, 'turn1-raw.txt')))}\n\n2턴:\n${esc(readOr(path.join(d, 'turn2-raw.txt')))}</pre></details></div>`;
    }
    h += '</div>';
  }
  fs.writeFileSync(path.join(OUT, 'index.html'), h + '</html>\n');
  console.log(`index: ${path.join(OUT, 'index.html')}`);
}

function jsonOr(f) { try { return JSON.parse(fs.readFileSync(f, 'utf8')); } catch { return null; } }

function replay(map, model) {
  const cs = caseOf(map);
  const folder = MIN ? `${model}-text-min` : TEXT ? `${model}-text` : model;
  const src = path.join(FROM, cs.name, folder), dir = path.join(OUT, cs.name, folder);
  if (!fs.existsSync(path.join(src, 'turn1-raw.txt'))) { console.error(`${cs.name} ${folder}: no stored turn1-raw.txt in ${src}`); return null; }
  fs.mkdirSync(dir, { recursive: true });
  const row = { map: cs.name, folder, sim: [], game: [] };
  for (const turn of [1, 2]) {
    const raw = path.join(src, `turn${turn}-raw.txt`);
    if (!fs.existsSync(raw)) continue;
    console.log(sim('game', cs.dir, raw, dir, String(turn)));
    row.game[turn] = jsonOr(path.join(dir, `turn${turn}-game.json`));
    const s = jsonOr(path.join(src, `turn${turn}-result.json`));
    const sumText = readOr(path.join(src, `turn${turn}-summary.txt`));
    const confirm = turn === 2 && /"confirm"\s*:\s*true/.test(readOr(raw)) && !/"zones"/.test(readOr(raw));
    row.sim[turn] = s ? { ...s, confirm } : { confirm, summary: sumText };
  }
  return row;
}

function replayTable(rows) {
  const t = (o, k) => (o && o[k] != null ? o[k] : '-');
  let md = `# 게임 코드 경로 재생 (--engine game)\n\n저장된 답: ${FROM}\n\n`;
  md += '| 판 | 턴 | 시뮬 놓임 | 시뮬 잘림 | 시뮬 경고 | 게임 판정 | 게임 놓임(시설·상자) | 게임 잘림 | 게임 경고(이번 답) | 잘림 까닭 |\n|---|---|---|---|---|---|---|---|---|---|\n';
  let ask2 = 0;
  for (const r of rows) {
    if (!r) continue;
    for (const turn of [1, 2]) {
      const s = r.sim[turn], g = r.game[turn];
      if (!s && !g) continue;
      if (turn === 1 && g && g.next === 'AcceptThenAsk') ask2++;
      const simCol = s && s.confirm ? ['confirm', '', ''] : [t(s, 'placed'), t(s, 'cut'), t(s, 'warnings')];
      const gameCol = g && g.confirm ? ['Close (confirm)', '', '', '', ''] : [`${t(g, 'next')}${g && g.error ? ' — ' + g.error : ''}`, `${t(g, 'slots')} (${t(g, 'stations')}·${t(g, 'chests')})`, t(g, 'cuts'), `${t(g, 'warnings')} (${t(g, 'own_warnings')})`, g && g.cut_why ? g.cut_why.join(', ') : ''];
      md += `| ${r.map} | ${turn} | ${simCol.join(' | ')} | ${gameCol.join(' | ')} |\n`;
    }
  }
  md += `\n2턴 조건(이번 답 경고·잘림)으로 1턴 뒤 2턴을 묻는 판: ${ask2} / ${rows.filter(Boolean).length}\n`;
  fs.writeFileSync(path.join(OUT, 'replay.md'), md);
  console.log(md);
}

fs.mkdirSync(OUT, { recursive: true });
if (ENGINE === 'game') {
  const rows = [];
  for (const map of MAPS) for (const m of MODELS) rows.push(replay(map, m));
  replayTable(rows);
  process.exit(0);
}
const todo = [];
for (const map of MAPS) for (const m of MODELS) todo.push([map, m]);
async function worker() { for (let w; (w = todo.shift());) await one(w[0], w[1]).catch((e) => console.error(`${w[0]} ${w[1]}: ${e.stack || e}`)); }
await Promise.all(Array.from({ length: Math.min(JOBS, todo.length) }, worker));
index();
