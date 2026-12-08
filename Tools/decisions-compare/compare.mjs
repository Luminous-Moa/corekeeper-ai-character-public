// compare.mjs — same-input offline comparison of the action-decision providers (Celeris celeris-1.1-decision vs OpenAI
// gpt-6-luna, DecisionsSettings in Assets/AIPlayerSpike/Scripts/AIDecisions.cs). Every request is sent unchanged to each
// chosen provider (only "model" differs); choices, probabilities, latency, tokens and estimated cost are compared.
//
//   node Tools/decisions-compare/compare.mjs --out <dir> --log <decisions-HHmmss.log> [--log ...]
//   node Tools/decisions-compare/compare.mjs --out <dir> --requests <dir of *.json bodies | reqs.json | *.jsonl> [...]
//   options: --providers celeris,openai (default both) · --reps N (default 1) · --limit N (requests) · --cap N (total
//            calls, default 600) · --conc N (per provider, default 2) · --dry (build requests.jsonl only, no calls)
//   node Tools/decisions-compare/compare.mjs selftest      (offline: log parsing and body building)
//
// Sources:
//   --log       a decisionlog.on file (AIPlayers/decisions-<HHmmss>.log, AITestSwitches): each "DECISION #n INPUT" line is
//               rebuilt into the body AIBrain.BuildJsonSteps sends (instructions read from AIBrain.Loop.cs), and the
//               "DECISION #n ANSWER" line of the same character gives the logged choice.
//   --requests  saved bodies {model,input,questions} (e.g. 2026-11-05 전투 사전조사 requests/*.json) or reqs.json entries
//               {id,who,input,opts:[{value,desc}]} with the instructions the 재질문 test used (send.js INSTR). These are
//               older input formats: compare the providers with each other, not with today's game.
// Keys: CELERIS_API_KEY / OPENAI_API_KEY from the process, else the Windows user environment. Never printed or written.
// Stops a provider at 401/403, at a second 429, or after 3 failures in a row.
import fs from 'fs';
import os from 'os';
import path from 'path';
import { execFileSync } from 'child_process';
import { fileURLToPath } from 'url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(HERE, '..', '..');
const SETTINGS_FILE = path.join(os.homedir(), 'AppData', 'LocalLow', 'Pugstorm', 'Core Keeper', 'AIPlayers', 'decisions-settings.json');
const TIMEOUT_MS = 12000;   // settings timeoutSeconds 10 + 2, as UnityWebRequest.timeout

// mirrors DecisionsSettings (AIDecisions.cs); a game settings file overrides model ids and prices
export function providers() {
  const p = {
    celeris: { model: 'celeris-1.1-decision', usdPerM: 0.004, url: 'https://inference.celeris.ai/celeris-1-decision/v1/decisions', keyVar: 'CELERIS_API_KEY' },
    openai: { model: 'gpt-6-luna', usdPerM: 0.10, url: 'https://api.openai.com/v1/decisions', keyVar: 'OPENAI_API_KEY' },
  };
  try {
    const j = JSON.parse(fs.readFileSync(SETTINGS_FILE, 'utf8').replace(/^﻿/, ''));
    if (j.celerisModel) p.celeris.model = j.celerisModel;
    if (typeof j.celerisUsdPerMillionInputTokens === 'number') p.celeris.usdPerM = j.celerisUsdPerMillionInputTokens;
    if (j.openaiModel) p.openai.model = j.openaiModel;
    if (typeof j.openaiUsdPerMillionInputTokens === 'number') p.openai.usdPerM = j.openaiUsdPerMillionInputTokens;
    if (!('provider' in j) && j.model) { p.openai.model = j.model; if (typeof j.usdPerMillionInputTokens === 'number') p.openai.usdPerM = j.usdPerMillionInputTokens; }
  } catch { }
  for (const v of Object.values(p)) v.usdPerM = +v.usdPerM.toFixed(6);   // the game writes floats (0.10000000149…)
  return p;
}

// the instruction text AIBrain.BuildJsonSteps sends, with {AIAgent.Cur.Name} left as a hole
export function gameInstructions(loopSource) {
  const m = loopSource.match(/\\"instructions\\":"\);\s*\r?\n\s*sb\.Append\(Q\(\$"([^"]*)"\)\);/);
  if (!m) throw new Error('instructions not found in AIBrain.Loop.Input.cs');
  const rest = m[1].replace('{AIAgent.Cur.Name}', '');
  if (/[{}]/.test(rest)) throw new Error('instructions have a hole other than {AIAgent.Cur.Name}: update compare.mjs');
  return m[1];
}

export function bodyOf(model, input, instructions, choices) {
  return { model, input, questions: [{ type: 'choice', name: 'action', instructions, choices: choices.map(c => ({ value: c.value, description: c.desc })) }] };
}

// one decisionlog line -> { who, id, kind: 'input'|'answer', ... } or null
export function parseLogLine(line) {
  const h = line.match(/^t=[\d.]+ (?:@(\S+) )?DECISION #(\d+) (INPUT|ANSWER)\b(.*)$/);
  if (!h) return null;
  const who = h[1] || '', id = +h[2], rest = h[4];
  if (h[3] === 'ANSWER') {
    const c = rest.match(/ choice=(\S+)/);
    return { who, id, kind: 'answer', choice: c ? c[1] : null };
  }
  const a = rest.indexOf(' input=[');
  const b = rest.lastIndexOf('] options(');
  if (a < 0 || b < a) return { who, id, kind: 'input', bad: 'no input/options' };
  const prefetch = /^ \(prefetch\)/.test(rest);
  const input = rest.substring(a + 8, b).split(' ⏎ ').join('\n');
  const om = rest.substring(b).match(/^\] options\((\d+)\):(.*)$/);
  if (!om) return { who, id, kind: 'input', bad: 'options header' };
  const n = +om[1];
  const parts = om[2].split(' || ').slice(1);
  const choices = [];
  for (const p of parts) {
    const sp = p.indexOf(' ');
    const value = sp < 0 ? p : p.substring(0, sp);
    let desc = sp < 0 ? '' : p.substring(sp + 1);
    if (desc.startsWith('[')) { const e = desc.indexOf('] '); desc = e >= 0 ? desc.substring(e + 2) : desc.replace(/^\[[^\]]*\]$/, ''); }
    choices.push({ value, desc });
  }
  if (choices.length !== n) return { who, id, kind: 'input', bad: `options ${choices.length}/${n} (a text holds " || ")` };
  return { who, id, kind: 'input', prefetch, input, choices };
}

export function fromLog(text, instructions, label) {
  const out = [], answers = new Map(), skipped = [];
  for (const line of text.split(/\r?\n/)) {
    const r = parseLogLine(line);
    if (!r) continue;
    const k = r.who + '#' + r.id;
    if (r.kind === 'answer') { answers.set(k, r.choice); continue; }
    if (r.bad) { skipped.push(`${k}: ${r.bad}`); continue; }
    out.push({ id: `${label}:${r.who || '-'}#${r.id}`, key: k, who: r.who, input: r.input, choices: r.choices, instructions: instructions.replace('{AIAgent.Cur.Name}', r.who) });
  }
  for (const x of out) { x.logged = answers.get(x.key) ?? null; delete x.key; }
  return { items: out, skipped };
}

const REQUESTION_INSTR = '목표와 지금 상황에서 {N}가 다음에 할 행동 하나를 고르시오. 각 선택지는 지금 실제로 시작할 수 있는 행동이다. 지금 하는 행동(계속하기)이 여전히 알맞으면 그것을 이어 가고, 새로 생긴 사실이 있을 때 바꾼다(바꾸면 새 행동은 처음부터 시작한다).';

export function fromRequests(p) {
  const items = [];
  const one = (j, id) => {
    if (j && j.questions && j.input != null) {
      const q = j.questions[0];
      items.push({ id, input: j.input, instructions: q.instructions, choices: (q.choices || []).map(c => ({ value: c.value, desc: c.description ?? '' })), logged: null });
    } else if (j && j.opts && j.input != null) {
      items.push({ id: j.id || id, input: j.input, instructions: REQUESTION_INSTR.replace('{N}', j.who || ''), choices: j.opts.map(o => ({ value: o.value, desc: o.desc ?? '' })), logged: null });
    } else throw new Error(`not a request: ${id}`);
  };
  const st = fs.statSync(p);
  if (st.isDirectory()) {
    for (const f of fs.readdirSync(p).filter(f => f.endsWith('.json')).sort()) one(JSON.parse(fs.readFileSync(path.join(p, f), 'utf8').replace(/^﻿/, '')), f.replace(/\.json$/, ''));
  } else if (p.endsWith('.jsonl')) {
    fs.readFileSync(p, 'utf8').split(/\r?\n/).filter(Boolean).forEach((l, i) => one(JSON.parse(l), `${path.basename(p)}:${i + 1}`));
  } else {
    const j = JSON.parse(fs.readFileSync(p, 'utf8').replace(/^﻿/, ''));
    (Array.isArray(j) ? j : [j]).forEach((x, i) => one(x, `${path.basename(p)}:${i + 1}`));
  }
  return items;
}

function apiKey(name) {
  if (process.env[name]) return process.env[name];
  try {
    return execFileSync('powershell.exe', ['-NoProfile', '-Command', `[Environment]::GetEnvironmentVariable('${name}','User')`], { encoding: 'utf8' }).trim();
  } catch { return ''; }
}

async function call(prov, key, body) {
  const ctl = new AbortController();
  const timer = setTimeout(() => ctl.abort(), TIMEOUT_MS);
  const t0 = performance.now();
  let status = 0, text = '', err = '', serverTiming = '';
  try {
    const r = await fetch(prov.url, { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + key }, body: JSON.stringify(body), signal: ctl.signal });
    status = r.status; serverTiming = r.headers.get('server-timing') || '';
    text = await r.text();
  } catch (e) { err = String(e && e.name || e); }
  clearTimeout(timer);
  const ms = performance.now() - t0;
  let j = null; try { j = JSON.parse(text); } catch { }
  const a = j && j.answers && j.answers[0];
  let msg = (j && j.error && (j.error.message || JSON.stringify(j.error))) || (status && status !== 200 ? text.slice(0, 300) : err);
  if (msg && key) msg = msg.split(key).join('[redacted]');
  return {
    status, ms: Math.round(ms), serverTiming, err: msg || '',
    type: a && a.type, choice: a && a.choice, confidence: a && a.confidence,
    probabilities: a && a.probabilities, tokens: j && j.usage && j.usage.input_tokens,
    cached: j && j.usage && j.usage.input_tokens_details && j.usage.input_tokens_details.cached_tokens,
  };
}

function q(arr, p) { if (!arr.length) return null; const s = [...arr].sort((a, b) => a - b); return s[Math.min(s.length - 1, Math.max(0, Math.ceil(p * s.length) - 1))]; }

function summarize(items, results, provs, names) {
  const S = { requests: items.length, providers: {} , perRequest: [] };
  for (const n of names) {
    const rs = results.filter(r => r.provider === n);
    const ok = rs.filter(r => r.status === 200 && r.type === 'choice' && r.choice);
    const lat = ok.map(r => r.ms);
    const tok = ok.reduce((a, r) => a + (r.tokens || 0), 0);
    const errs = {};
    for (const r of rs) if (!(r.status === 200 && r.type === 'choice' && r.choice)) { const k = `${r.status} ${r.type || ''} ${(r.err || '').slice(0, 80)}`.trim(); errs[k] = (errs[k] || 0) + 1; }
    const withLogged = ok.filter(r => r.logged);
    S.providers[n] = {
      model: provs[n].model, calls: rs.length, answers: ok.length, errors: errs,
      latencyMs: { p50: q(lat, 0.5), p95: q(lat, 0.95), max: q(lat, 1) },
      tokensMean: ok.length ? Math.round(tok / ok.length) : null, usd: +(tok * provs[n].usdPerM / 1e6).toFixed(6),
      sameAsLogged: withLogged.length ? `${withLogged.filter(r => r.choice === r.logged).length}/${withLogged.length}` : null,
    };
  }
  for (const it of items) {
    const row = { id: it.id, options: it.choices.length, logged: it.logged };
    for (const n of names) {
      const cs = results.filter(r => r.provider === n && r.id === it.id && r.choice).map(r => r.choice);
      const cnt = {}; for (const c of cs) cnt[c] = (cnt[c] || 0) + 1;
      const top = Object.entries(cnt).sort((a, b) => b[1] - a[1])[0];
      row[n] = top ? `${top[0]} ${top[1]}/${cs.length}` : '-';
      row[n + 'Top'] = top ? top[0] : null;
    }
    S.perRequest.push(row);
  }
  if (names.length === 2) {
    const both = S.perRequest.filter(r => r[names[0] + 'Top'] && r[names[1] + 'Top']);
    S.agreement = `${both.filter(r => r[names[0] + 'Top'] === r[names[1] + 'Top']).length}/${both.length} requests with the same most-chosen option`;
  }
  return S;
}

function text(S, names) {
  const L = [`requests ${S.requests}${S.agreement ? ' · ' + S.agreement : ''}`];
  for (const n of names) {
    const p = S.providers[n];
    L.push(`${n} (${p.model}): answers ${p.answers}/${p.calls}, latency p50 ${p.latencyMs.p50}ms p95 ${p.latencyMs.p95}ms max ${p.latencyMs.max}ms, tokens/call ${p.tokensMean}, est. $${p.usd}${p.sameAsLogged ? ', same as logged ' + p.sameAsLogged : ''}`);
    for (const [k, v] of Object.entries(p.errors)) L.push(`  error x${v}: ${k}`);
  }
  L.push('', ['id', 'options', 'logged', ...names].join('\t'));
  for (const r of S.perRequest) L.push([r.id, r.options, r.logged ?? '-', ...names.map(n => r[n])].join('\t'));
  return L.join('\n');
}

function args(argv) {
  const a = { log: [], requests: [], providers: ['celeris', 'openai'], reps: 1, limit: Infinity, cap: 600, conc: 2, dry: false, out: null };
  for (let i = 0; i < argv.length; i++) {
    const k = argv[i], v = () => argv[++i];
    if (k === '--log') a.log.push(v()); else if (k === '--requests') a.requests.push(v());
    else if (k === '--providers') a.providers = v().split(',').map(s => s.trim()).filter(Boolean);
    else if (k === '--reps') a.reps = +v(); else if (k === '--limit') a.limit = +v(); else if (k === '--cap') a.cap = +v();
    else if (k === '--conc') a.conc = Math.max(1, +v()); else if (k === '--dry') a.dry = true; else if (k === '--out') a.out = v();
    else throw new Error('unknown argument ' + k);
  }
  return a;
}

async function main(argv) {
  const a = args(argv);
  if (!a.out) throw new Error('--out <dir> is required');
  const provs = providers();
  for (const n of a.providers) if (!provs[n]) throw new Error('unknown provider ' + n);
  const instr = gameInstructions(fs.readFileSync(path.join(ROOT, 'Assets', 'AIPlayerSpike', 'Scripts', 'AIBrain.Loop.Input.cs'), 'utf8'));
  let items = [];
  for (const f of a.log) { const r = fromLog(fs.readFileSync(f, 'utf8'), instr, path.basename(f, '.log')); items.push(...r.items); if (r.skipped.length) console.log(`${f}: skipped ${r.skipped.length} (${r.skipped.slice(0, 3).join('; ')})`); }
  for (const f of a.requests) items.push(...fromRequests(f));
  items = items.filter(it => it.choices.length >= 2).slice(0, a.limit);
  fs.mkdirSync(a.out, { recursive: true });
  fs.writeFileSync(path.join(a.out, 'requests.jsonl'), items.map(it => JSON.stringify({ id: it.id, logged: it.logged, body: bodyOf('<provider model>', it.input, it.instructions, it.choices) })).join('\n') + '\n');
  console.log(`requests ${items.length}; providers ${a.providers.map(n => `${n}=${provs[n].model} $${provs[n].usdPerM}/M`).join(', ')}; reps ${a.reps}; calls ${items.length * a.reps * a.providers.length} (cap ${a.cap})`);
  if (a.dry) { console.log('dry: wrote ' + path.join(a.out, 'requests.jsonl')); return; }
  if (items.length * a.reps * a.providers.length > a.cap) throw new Error(`calls exceed --cap ${a.cap}; lower --reps/--limit or raise --cap`);
  const keys = {};
  for (const n of a.providers) { keys[n] = apiKey(provs[n].keyVar); if (!keys[n]) throw new Error(`${provs[n].keyVar} not found (process or user environment)`); }
  const resFile = path.join(a.out, 'results.jsonl');
  const results = [];
  await Promise.all(a.providers.map(async n => {
    const todo = []; for (const it of items) for (let r = 0; r < a.reps; r++) todo.push(it);
    let i = 0, fails = 0, r429 = 0, stop = '';
    const worker = async () => {
      while (i < todo.length && !stop) {
        const it = todo[i++];
        const r = await call(provs[n], keys[n], bodyOf(provs[n].model, it.input, it.instructions, it.choices));
        const row = { provider: n, model: provs[n].model, id: it.id, logged: it.logged, ...r };
        results.push(row); fs.appendFileSync(resFile, JSON.stringify(row) + '\n');
        const good = r.status === 200 && r.type === 'choice' && r.choice;
        fails = good ? 0 : fails + 1;
        if (r.status === 401 || r.status === 403) stop = `HTTP ${r.status} ${r.err}`;
        else if (r.status === 429 && ++r429 >= 2) stop = 'second 429';
        else if (fails >= 3) stop = `3 failures in a row (last: ${r.status} ${r.err})`;
      }
    };
    await Promise.all([...Array(a.conc)].map(worker));
    if (stop) console.log(`${n}: stopped — ${stop}`);
  }));
  const S = summarize(items, results, provs, a.providers);
  fs.writeFileSync(path.join(a.out, 'summary.json'), JSON.stringify(S, null, 2));
  const t = text(S, a.providers);
  fs.writeFileSync(path.join(a.out, 'summary.txt'), t + '\n');
  console.log(t.split('\n').slice(0, 1 + a.providers.length * 4).join('\n'));
}

function selftest() {
  const loop = fs.readFileSync(path.join(ROOT, 'Assets', 'AIPlayerSpike', 'Scripts', 'AIBrain.Loop.Input.cs'), 'utf8');
  const instr = gameInstructions(loop);
  const fail = m => { console.log('FAIL ' + m); process.exitCode = 1; };
  if (!instr.includes('{AIAgent.Cur.Name}')) fail('instructions hole');
  const log = [
    't=10.00 @Claude DECISION #7 INPUT rev=3 trigger=\'시작\' running=- motion=boundary input=[줄1 ⏎ 줄2 [괄호] 끝] options(3): || c1 [mine m:1,2] 흙 캐기 (1,2) || c2 [wait wait] 기다리기 || c3 [continue mine:1] 계속하기',
    't=10.30 @Claude DECISION #7 ANSWER choice=c2 [wait wait] probs=[c2 0.9] confidence=0.800 latency=0.30s running=-',
    't=11.00 @Gemini DECISION #7 INPUT (prefetch) rev=1 trigger=\'x\' running=- motion=boundary input=[a] options(2): || c1 [explore e] 탐험 || c2 [wait wait] 쉬기 || 깨진',
  ].join('\n');
  const r = fromLog(log, instr, 'L');
  if (r.items.length !== 1) fail('items ' + r.items.length);
  if (r.skipped.length !== 1) fail('skipped ' + r.skipped.length);
  const it = r.items[0] || {};
  if (it.input !== '줄1\n줄2 [괄호] 끝') fail('input ' + JSON.stringify(it.input));
  if (JSON.stringify(it.choices) !== JSON.stringify([{ value: 'c1', desc: '흙 캐기 (1,2)' }, { value: 'c2', desc: '기다리기' }, { value: 'c3', desc: '계속하기' }])) fail('choices ' + JSON.stringify(it.choices));
  if (it.logged !== 'c2') fail('logged ' + it.logged);
  if (!it.instructions || it.instructions.includes('{') || !it.instructions.includes('Claude')) fail('instructions name');
  const b = bodyOf('m', it.input, it.instructions, it.choices);
  const keys = JSON.stringify([Object.keys(b), Object.keys(b.questions[0]), Object.keys(b.questions[0].choices[0])]);
  if (keys !== JSON.stringify([['model', 'input', 'questions'], ['type', 'name', 'instructions', 'choices'], ['value', 'description']])) fail('body shape ' + keys);
  const p = providers();
  if (!p.celeris.url.endsWith('/celeris-1-decision/v1/decisions') || p.celeris.keyVar !== 'CELERIS_API_KEY') fail('celeris provider');
  if (!process.exitCode) console.log('SELFTEST OK');
}

if (process.argv[2] === 'selftest') selftest();
else main(process.argv.slice(2)).catch(e => { console.error('ERROR ' + e.message); process.exit(1); });
