// blind-run.mjs — the members' answers to the old and the new prompt of each scene (prompts/<id>/{old,new}.txt of a build that
// still holds: built.json of the two check records there, buildRefusal none), for the blind judgement.
// Calls go through Tools/ai-bridge/llm/index.mjs using the character table (claude / gpt only; never a gemini / grok model).
// When not --fake, compares scene bridge.cliVersions against llm.versions() and stops on mismatch; records cli_versions in answers/plan.json.
//   node cli.mjs blind-run --run <dir> [--phase main|stage1|reask] [--scenes a,b] [--members claude,gpt]
//        [--runs claude=2,gpt=8] [--reask-runs claude=3,gpt=5] [--config <bridge config.json>] [--fake] [--timeout 200]
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { parsePrompt, buildRefusal, builtOf, checksHashOf, sysHashOf } from './rebuild.mjs';
import { createLlm } from '../ai-bridge/llm/index.mjs';
import { makeTable, cliName } from '../ai-bridge/llm/table.mjs';
import { readSecrets } from '../ai-bridge/llm/secrets.mjs';
import { bridgeHome, SETUP_DIR } from '../ai-bridge/llm/home.mjs';
import { VIA_OK, ALLOWED_WAYS, BANNED } from './seat-policy.mjs';

export { VIA_OK, BANNED };
export const CAPS = { main: { claude: 44, gpt: 176 }, stage1: { claude: 9, gpt: 35 }, reask: { claude: 27, gpt: 132 } };
export const TOTAL = { claude: 80, gpt: 360 };

export function parseCaps(text) {
  const out = {};
  for (const part of String(text || '').split(',').map((x) => x.trim()).filter(Boolean)) {
    const m = part.match(/^([a-z0-9]+):([a-z]+)=(\d+)$/);
    if (!m) throw new Error(`--cap ${part}: phase:member=n`);
    if (!CAPS[m[1]] && m[1] !== 'total') throw new Error(`--cap ${part}: phase main, stage1, reask or total`);
    if (!VIA_OK.includes(m[2])) throw new Error(`--cap ${part}: member claude or gpt`);
    (out[m[1]] ??= {})[m[2]] = +m[3];
  }
  return out;
}

export const answered = (file) => { try { return JSON.parse(fs.readFileSync(file, 'utf8')).ok === true; } catch { return false; } };
export const CLAUDE_REASK_SCENES = 4;
export const FORCE = '\n이번에는 기억을 읽을 수 없다. 검색은 더 할 수 없다. 지금까지 받은 것으로 set/keep/hold/ask 중 하나를 답한다. recall은 쓰지 않는다.';
const BLOCK = /usage limit|quota|rate.?limit|too many requests|\b429\b|exhaust|credit|not logged in|unauthor|\b403\b|resource_exhausted|hit your limit/i;
export const parseRuns = (s) => Object.fromEntries(String(s).split(',').map((x) => x.split('=')).map(([k, v]) => [k.trim(), +v]));

const wayVia = (way) => (way === 'claude-cli' || way === 'anthropic-api' ? 'claude' : 'gpt');

// member -> {via, way, cli, model, effort}; throws for an invalid config, unknown member, or a gemini / grok model.
export function seatsOf(config, members) {
  for (const m of members) if (!VIA_OK.includes(m)) throw new Error(`member ${m}: only ${VIA_OK.join(', ')} are asked here`);
  const table = makeTable(config || {});
  return Object.fromEntries(members.map((m) => {
    const e = table.characters[m];
    if (!e || !ALLOWED_WAYS.includes(e.way)) throw new Error(`seat ${m}: way ${e?.way} not allowed`);
    if (!e.model || BANNED.test(e.model)) throw new Error(`seat ${m}: model ${e?.model} not allowed (gemini / grok are never called)`);
    return [m, { via: wayVia(e.way), way: e.way, cli: cliName(e.way), model: e.model, effort: e.effort || null }];
  }));
}

// Real LLM chat backed by Tools/ai-bridge/llm/index.mjs using the real setup folder (cliDir).
export async function realChat({ seats, timeoutSec = 200, cliDir = SETUP_DIR, home = bridgeHome(), secrets = null, bins = {}, llm = null }) {
  let L = llm;
  if (!L) {
    const characters = Object.fromEntries(Object.entries(seats).map(([m, s]) => [m, { way: s.way, model: s.model, effort: s.effort || 'low' }]));
    const table = makeTable({ characters });
    const sec = secrets ?? await readSecrets(home);
    L = createLlm({ table, secrets: sec, home, cliDir, bins });
  }
  const fn = (member, brief, turn) => {
    const s = seats[member];
    if (!s || !VIA_OK.includes(s.via) || !ALLOWED_WAYS.includes(s.way) || BANNED.test(s.model)) throw new Error(`refused: ${member} via ${s?.via} way ${s?.way} model ${s?.model}`);
    return L.call({ tag: `blind-${member}`, way: s.way, model: s.model, effort: s.effort || 'low', system: brief, turn, timeoutMs: Math.round(timeoutSec * 1000) });
  };
  fn.versions = () => L.versions();
  return fn;
}

export function fakeChat(seats) {
  return async (member, brief, turn) => {
    const h = crypto.createHash('sha256').update(member + turn).digest();
    const forced = turn.endsWith(FORCE);
    const answer = !forced && h[0] % 10 === 0 ? { decision: 'recall', recall: [{ q: 'about', target: 'o:3050' }] }
      : h[1] % 2 ? { decision: 'keep', why: `fake ${h[2]}` } : { decision: 'set', goal: { do: 'gather', item: 'Wood', count: 5 + (h[3] % 3) }, why: `fake ${h[2]}` };
    return { ok: true, text: JSON.stringify(answer), ms: 1, detail: '', model: seats[member].model, effort: seats[member].effort, fake: true };
  };
}

export function firstJson(text) {
  const t = String(text || '').replace(/```(?:json)?/g, '');
  const i = t.indexOf('{'); if (i < 0) return null;
  let depth = 0, inStr = false, esc = false;
  for (let k = i; k < t.length; k++) {
    const c = t[k];
    if (inStr) { if (esc) esc = false; else if (c === '\\') esc = true; else if (c === '"') inStr = false; continue; }
    if (c === '"') inStr = true; else if (c === '{') depth++;
    else if (c === '}' && --depth === 0) { try { return JSON.parse(t.slice(i, k + 1)); } catch { return null; } }
  }
  return null;
}

function shaFile(file) {
  return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex').slice(0, 16);
}
function shaFileFull(file) {
  return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}

function resolveBuildSource(run, buildRecord, scenes, { fake = false, phase = 'main' } = {}) {
  if (!buildRecord) {
    const no = buildRefusal(run);
    if (no) throw new Error(`blind-run needs a build that holds — tree-${no.tree}: ${no.why}`);
    const built = fs.existsSync(builtOf(run)) ? JSON.parse(fs.readFileSync(builtOf(run), 'utf8')) : null;
    if (!built || built.checks !== checksHashOf(run)) throw new Error('blind-run needs a build of these checks (no built.json, or checks run since): build again');
    const promptsDir = path.join(run, 'prompts');
    const allIds = fs.readdirSync(promptsDir).filter((d) => fs.existsSync(path.join(promptsDir, d, 'new.txt'))).sort();
    const ids = scenes || allIds;
    const hashes = allIds.map((id) => {
      const o = path.join(promptsDir, id, 'old.txt'), n = path.join(promptsDir, id, 'new.txt');
      return [id, fs.existsSync(o) ? shaFile(o) : null, fs.existsSync(n) ? shaFile(n) : null];
    });
    const buildSig = crypto.createHash('sha256').update(JSON.stringify({
      source: 'built.json',
      checks: built.checks,
      prompts_dir: 'prompts',
      hashes,
    })).digest('hex').slice(0, 16);
    return { promptsDir, promptsRel: 'prompts', ids, buildSig, recordPath: null };
  }

  const recordAbs = path.resolve(buildRecord);
  if (!fs.existsSync(recordAbs)) throw new Error(`build record not found: ${recordAbs}`);
  const rec = JSON.parse(fs.readFileSync(recordAbs, 'utf8'));
  if (rec?.ok !== true) throw new Error(`build record is not ok (ok=${rec?.ok}, stop=${rec?.stop ?? 'none'})`);
  if (!Array.isArray(rec.rows)) throw new Error('build record missing rows array');
  const promptsRel = rec.prompts_dir || (rec.stage === '4zone' ? 'prompts-4zone' : 'prompts-9b2');
  const promptsDir = path.resolve(path.dirname(recordAbs), promptsRel);
  if (!fs.existsSync(promptsDir)) throw new Error(`build record prompts directory missing: ${promptsDir}`);

  const eligibleRows = rec.rows.filter((r) => r && r.comparable === true && r.origin_verified === true);
  const eligibleById = new Map(eligibleRows.map((r) => [r.id, r]));
  const eligibleIds = [...eligibleById.keys()].sort();
  if (!eligibleIds.length) throw new Error('build record has 0 comparable & origin_verified scenes');

  const ids = scenes ? [...scenes] : eligibleIds;
  for (const id of ids) {
    if (!eligibleById.has(id)) throw new Error(`scene ${id} is not comparable & origin_verified in build record`);
    const oldFile = path.join(promptsDir, id, 'old.txt');
    const newFile = path.join(promptsDir, id, 'new.txt');
    if (!fs.existsSync(oldFile) || !fs.existsSync(newFile)) {
      throw new Error(`prompt files missing for scene ${id} in ${promptsDir}`);
    }
    const row = eligibleById.get(id);
    if (rec.stage === '4zone' && (!row.prompt_sha?.old || !row.prompt_sha?.new)) {
      throw new Error(`build record row ${id} missing prompt_sha.{old,new}`);
    }
    if (row.prompt_sha?.old) {
      const got = shaFileFull(oldFile);
      if (got !== row.prompt_sha.old) throw new Error(`prompt_sha mismatch for ${id} old.txt: ${got} != ${row.prompt_sha.old}`);
    }
    if (row.prompt_sha?.new) {
      const got = shaFileFull(newFile);
      if (got !== row.prompt_sha.new) throw new Error(`prompt_sha mismatch for ${id} new.txt: ${got} != ${row.prompt_sha.new}`);
    }
    if (row.sys_hash?.old) {
      const got = sysHashOf(parsePrompt(fs.readFileSync(oldFile, 'utf8')).brief);
      if (got !== row.sys_hash.old) throw new Error(`prompt hash mismatch for ${id} old.txt: ${got} != ${row.sys_hash.old}`);
    }
    if (row.sys_hash?.new) {
      const got = sysHashOf(parsePrompt(fs.readFileSync(newFile, 'utf8')).brief);
      if (got !== row.sys_hash.new) throw new Error(`prompt hash mismatch for ${id} new.txt: ${got} != ${row.sys_hash.new}`);
    }
  }

  const hashes = eligibleIds.map((id) => [
    id,
    shaFile(path.join(promptsDir, id, 'old.txt')),
    shaFile(path.join(promptsDir, id, 'new.txt')),
  ]);
  const buildSig = crypto.createHash('sha256').update(JSON.stringify({
    source: 'build-record',
    record_sig: rec.build_sig || null,
    stage: rec.stage || null,
    prompts_dir: promptsRel,
    hashes,
  })).digest('hex').slice(0, 16);
  return { promptsDir, promptsRel, ids, buildSig, recordPath: recordAbs, stage: rec.stage || null };
}

function verifyAnswerIsolation(ansDir, plan, buildSig, hasBuildRecord, fake) {
  const wantFake = Boolean(fake);
  if (plan.build_sig && plan.build_sig !== buildSig) {
    throw new Error(`build_sig mismatch: existing answers belong to build ${plan.build_sig}, current build is ${buildSig} (refusing to reuse stale answers)`);
  }
  if (typeof plan.fake === 'boolean' && plan.fake !== wantFake) {
    throw new Error(`fake mode mismatch: existing plan has fake=${plan.fake}, current run has fake=${wantFake} (refusing to mix fake and real answers)`);
  }
  if (!fs.existsSync(ansDir)) return;
  for (const entry of fs.readdirSync(ansDir, { withFileTypes: true })) {
    if (!entry.isDirectory()) continue;
    const mDir = path.join(ansDir, entry.name);
    for (const f of fs.readdirSync(mDir).filter((x) => x.endsWith('.json'))) {
      let data = null;
      try { data = JSON.parse(fs.readFileSync(path.join(mDir, f), 'utf8')); } catch { continue; }
      if (!data || data.ok !== true) continue;
      if (data.build_sig && data.build_sig !== buildSig) {
        throw new Error(`build_sig mismatch in ${entry.name}/${f}: ${data.build_sig} != ${buildSig} (refusing to reuse stale answers)`);
      }
      if (hasBuildRecord && !data.build_sig) {
        throw new Error(`untagged answer ${entry.name}/${f} cannot be reused with --build-record (build_sig=${buildSig})`);
      }
      if (typeof data.fake === 'boolean' && data.fake !== wantFake) {
        throw new Error(`fake mode mismatch in ${entry.name}/${f}: answer has fake=${data.fake}, current run has fake=${wantFake} (refusing to mix fake and real answers)`);
      }
    }
  }
}

export async function blindRun({ run, phase = 'main', scenes = null, members = VIA_OK, runs, chat, seats, fake = false, cliVersions = null, log = console.log, caps = {}, buildRecord = null }) {
  if (!CAPS[phase]) throw new Error(`phase ${phase}: main, stage1 or reask`);
  const src = resolveBuildSource(run, buildRecord, scenes, { fake, phase });
  const { promptsDir, promptsRel, ids, buildSig, recordPath } = src;
  if (phase === 'reask' && members.includes('claude') && ids.length > CLAUDE_REASK_SCENES) throw new Error(`claude asked again in ${ids.length} scenes (> ${CLAUDE_REASK_SCENES}): not started — HEAD asks the user`);

  // Verify scene CLI versions match current installed versions before making any real LLM calls.
  const curVer = fake ? null : (cliVersions || (typeof chat.versions === 'function' ? await chat.versions() : null));
  if (!fake) {
    const usedCli = [...new Set(members.map((m) => seats[m]?.way).filter((w) => w === 'claude-cli' || w === 'codex-cli'))];
    for (const id of ids) {
      const f = path.join(run, 'scenes', `${id}.json`);
      if (!fs.existsSync(f)) continue;
      const scVer = JSON.parse(fs.readFileSync(f, 'utf8')).bridge?.cliVersions;
      if (!scVer) continue;
      for (const w of usedCli) {
        if (scVer[w] && curVer?.[w] !== scVer[w]) {
          throw new Error(`CLI version mismatch (${id}): ${w} scene=${scVer[w]} != current=${curVer?.[w] ?? null}`);
        }
      }
    }
  }

  const ANS = path.join(run, 'answers'), CALLS = path.join(ANS, 'calls.jsonl'), PLAN = path.join(ANS, 'plan.json');
  const plan = fs.existsSync(PLAN) ? JSON.parse(fs.readFileSync(PLAN, 'utf8')) : {};
  verifyAnswerIsolation(ANS, plan, buildSig, Boolean(recordPath), fake);
  if (src.stage === '4zone' && !fake && phase === 'main' && (ids.length < 8 || ids.length > 10)) {
    throw new Error(`4zone blind-run requires 8..10 scenes (got ${ids.length})`);
  }
  fs.mkdirSync(ANS, { recursive: true });
  plan.build_sig = buildSig;
  plan.prompts_dir = promptsRel;
  plan.fake = Boolean(fake);
  if (recordPath) plan.build_record = recordPath;
  for (const m of members) { const p = ((plan[phase] ??= {})[m] ??= { runs: 0, scenes: [] }); p.runs = Math.max(p.runs, runs[m] || 0); p.scenes = [...new Set([...p.scenes, ...ids])].sort(); }
  const capOf = (m) => caps[phase]?.[m] ?? CAPS[phase][m], totalOf = (m) => caps.total?.[m] ?? TOTAL[m];
  for (const [ph, by] of Object.entries(caps)) for (const [m, n] of Object.entries(by)) ((plan.caps ??= {})[ph] ??= {})[m] = n;
  if (curVer) plan.cli_versions = { 'claude-cli': curVer['claude-cli'] ?? null, 'codex-cli': curVer['codex-cli'] ?? null };
  fs.writeFileSync(PLAN, JSON.stringify(plan, null, 1));
  const before = fs.existsSync(CALLS) ? fs.readFileSync(CALLS, 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l)) : [];
  const used = (m, ph) => before.filter((c) => c.member === m && (!ph || c.phase === ph)).length;
  const count = Object.fromEntries(members.map((m) => [m, { phase: used(m, phase), all: used(m) }]));
  let STOP = null;
  const prefix = phase === 'reask' ? 'q' : 'r';
  const order = (m, key) => (crypto.createHash('sha256').update(m + key).digest()[0] & 1 ? ['new', 'old'] : ['old', 'new']);
  async function call(m, sc, form, run_, round, brief, turn) {
    if (count[m].phase >= capOf(m) || count[m].all >= totalOf(m)) return { cap: true };
    const s = seats[m];
    if (!VIA_OK.includes(s.via) || BANNED.test(s.model)) throw new Error(`refused: ${m} via ${s.via} model ${s.model}`);
    count[m].phase++; count[m].all++;
    const t0 = new Date().toISOString();
    let r; try { r = await chat(m, brief, turn); } catch (e) { r = { ok: false, text: '', ms: 0, detail: `throw ${String(e?.message || e).slice(0, 300)}` }; }
    fs.appendFileSync(CALLS, JSON.stringify({ t: t0, phase, member: m, via: s.via, cli: s.cli, model: r.model || s.model, effort: r.effort || s.effort, scene: sc, form, run: run_, round, ok: r.ok, ms: r.ms, chars: brief.length + turn.length, fake, build_sig: buildSig, detail: r.ok ? undefined : String(r.detail || '').slice(-300) }) + '\n');
    if (!r.ok && (r.login || r.error === 'login' || r.error === 'auth' || r.error === 'limit' || BLOCK.test(r.detail || ''))) STOP = STOP || `${m}: ${String(r.detail).slice(0, 200)}`;
    return { r };
  }
  async function member(m) {
    for (let k = 1; k <= (runs[m] || 0); k++) for (const sc of ids) for (const form of order(m, sc + k)) {
      if (STOP) return;
      const run_ = `${prefix}${k}`, out = path.join(ANS, m, `${sc}-${form}-${run_}.json`);
      if (answered(out)) continue;
      const P = parsePrompt(fs.readFileSync(path.join(promptsDir, sc, `${form}.txt`), 'utf8'));
      const rounds = [];
      let res = await call(m, sc, form, run_, 1, P.brief, P.turn);
      if (res.cap) { log(`${m}: cap reached (${phase} ${capOf(m)}, all ${totalOf(m)}) — after the user allows more: --cap ${phase}:${m}=<n>`); return; }
      rounds.push({ text: res.r.text, ok: res.r.ok, ms: res.r.ms, detail: res.r.detail || '' });
      let ans = res.r.ok ? firstJson(res.r.text) : null;
      if (ans?.decision === 'recall') {
        res = await call(m, sc, form, run_, 2, P.brief, P.turn + FORCE);
        if (res.cap) { log(`${m}: cap reached on the recall push`); return; }
        rounds.push({ text: res.r.text, ok: res.r.ok, ms: res.r.ms, detail: res.r.detail || '', force: true });
        ans = res.r.ok ? firstJson(res.r.text) : null;
      }
      fs.mkdirSync(path.dirname(out), { recursive: true });
      fs.writeFileSync(out, JSON.stringify({ member: m, via: seats[m].via, model: seats[m].model, effort: seats[m].effort, phase, scene: sc, form, run: run_, build_sig: buildSig, ok: rounds.at(-1).ok, parsed: !!ans, answer: ans, rounds, fake, at: new Date().toISOString() }, null, 1));
    }
  }
  await Promise.all(members.map(member));
  const lines = fs.readFileSync(CALLS, 'utf8').split('\n').filter(Boolean).map((l) => JSON.parse(l));
  const sets = { via: [...new Set(lines.map((c) => c.via))].sort(), cli: [...new Set(lines.map((c) => c.cli))].sort(), model: [...new Set(lines.map((c) => c.model))].sort() };
  log(`calls this phase: ${JSON.stringify(Object.fromEntries(members.map((m) => [m, count[m].phase])))}; all phases: ${JSON.stringify(Object.fromEntries(members.map((m) => [m, count[m].all])))}; via ${sets.via.join(',')} / cli ${sets.cli.join(',')} / model ${sets.model.join(',')}${STOP ? `; STOPPED ${STOP}` : ''}`);
  if (sets.via.some((v) => !VIA_OK.includes(v)) || sets.model.some((m) => BANNED.test(m))) throw new Error(`calls.jsonl names a via / model that is not allowed: ${JSON.stringify(sets)}`);
  const missing = members.flatMap((m) => Array.from({ length: runs[m] || 0 }, (_, i) => `${prefix}${i + 1}`).flatMap((r) => ids.flatMap((sc) => ['old', 'new']
    .filter((form) => !answered(path.join(ANS, m, `${sc}-${form}-${r}.json`))).map((form) => ({ member: m, scene: sc, form, run: r })))));
  if (missing.length) log(`NOT ASKED (${missing.length}): ${missing.slice(0, 20).map((x) => `${x.member} ${x.scene} ${x.form} ${x.run}`).join('; ')}${missing.length > 20 ? ' …' : ''}`);
  return { count, stopped: STOP, sets, missing, build_sig: buildSig, prompts_dir: promptsRel };
}
