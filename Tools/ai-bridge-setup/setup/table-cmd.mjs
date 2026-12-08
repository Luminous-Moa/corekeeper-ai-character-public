// table-cmd.mjs — the commands that write the user's config.json: set (one character's or role's way / model / effort,
// checked with the same rules as the bridge) and migrate (the development PC's old Tools/ai-bridge/config.json with
// agents / seats / bins, rewritten as characters / roles in the bridge home's config.json).
import fs from 'node:fs';
import path from 'node:path';
import { makeTable, defaults, configPath, readConfig, OLD_KEYS, wayDefault, modelWarning } from '../../ai-bridge/llm/table.mjs';

const writeConfig = (f, cfg) => { fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, JSON.stringify(cfg, null, 2) + '\n'); };
export const tableLines = (t) => [
  ...Object.entries(t.characters).map(([id, e]) => `  ${id.padEnd(15)} ${e.way.padEnd(14)} ${e.model} ${e.effort}`),
  ...Object.entries(t.roles).map(([id, e]) => `  ${`role:${id}`.padEnd(15)} ${e.way.padEnd(14)} ${e.model} ${e.effort}`),
];

// Lines for the entries whose model does not look like their way's company (empty when none).
export const warningLines = (t) => [...Object.entries(t.characters), ...Object.entries(t.roles).map(([id, e]) => [`role:${id}`, e])]
  .map(([id, e]) => [id, modelWarning(e)]).filter(([, w]) => w).map(([id, w]) => `경고: ${id} — ${w}`);

// set <member> <way> [model] [effort] / set role:<front|roleCheck> <way> [model] [effort]. Without a model the entry
// takes the way's default model and effort (wayDefault), so a way change never keeps the other company's model.
export async function set(ctx, [who, way, model, effort]) {
  if (!who || !way) { ctx.out('쓰는 법: setup.cmd set <claude|gpt|gemini|grok|role:front|role:roleCheck> <방식> [모델] [강도]'); return 1; }
  const f = configPath(ctx.env);
  let cfg;
  try { cfg = readConfig(ctx.env); } catch (e) { ctx.out(e.message); return 1; }
  const group = who.startsWith('role:') ? 'roles' : 'characters', id = group === 'roles' ? who.slice(5) : who;
  const entry = model ? { ...(cfg[group]?.[id] || {}), way, model } : { way, ...wayDefault(group, id, way) };
  if (effort) entry.effort = effort;
  const next = { ...cfg, [group]: { ...(cfg[group] || {}), [id]: entry } };
  let table;
  try { table = makeTable(next, defaults(), f); } catch (e) { ctx.out(e.message); return 1; }
  writeConfig(f, next);
  ctx.out(`저장함: ${f}`);
  for (const l of [...tableLines(table), ...warningLines(table)]) ctx.out(l);
  return 0;
}

const VIA = { claude: 'claude-cli', gpt: 'codex-cli' };   // the old seats' "via" members whose CLI the new table has

// The old settings as the new ones: {cfg, notes}. Throws when the result does not pass the table's checks.
export function migrated(old) {
  const base = defaults(), notes = [], characters = {};
  const { agents = {}, seats = {}, bins, roleCheck, ...rest } = old;
  for (const id of Object.keys(base.characters)) {
    const seat = seats[id], a = agents[id];
    if (seat && VIA[seat.via]) characters[id] = { way: VIA[seat.via], model: seat.model || base.characters[id].model, effort: seat.effort || base.characters[id].effort };
    else if (a && VIA[id]) characters[id] = { way: VIA[id], model: a.model || base.characters[id].model, effort: a.effort || base.characters[id].effort };
    else if (a || seat) notes.push(`${id}: 옛 설정(${seat ? `seat via ${seat.via}` : 'agents'})을 옮길 방식이 없어 기본값을 씀`);
  }
  if (bins !== undefined) notes.push('bins: 고정 판만 부르므로 버림');
  const out = { ...rest, characters };
  if (roleCheck) {
    const { model, effort, ...keep } = roleCheck;
    if (model || effort) out.roles = { roleCheck: { way: 'claude-cli', ...(model ? { model } : {}), ...(effort ? { effort } : {}) } };
    if (Object.keys(keep).length) out.roleCheck = keep;
  }
  makeTable(out);
  return { cfg: out, notes };
}

// migrate [--from <old config.json>] [--force]
export async function migrate(ctx, args) {
  const i = args.indexOf('--from');
  const from = i >= 0 ? args[i + 1] : path.join(ctx.setupDir, '..', 'ai-bridge', 'config.json');
  const to = configPath(ctx.env);
  if (!from || !fs.existsSync(from)) { ctx.out(`옛 설정이 없음: ${from}`); return 1; }
  let old;
  try { old = JSON.parse(fs.readFileSync(from, 'utf8').replace(/^﻿/, '')); } catch (e) { ctx.out(`옛 설정을 읽지 못함: ${e.message}`); return 1; }
  if (!OLD_KEYS.some((k) => k in old) && !('roleCheck' in old)) { ctx.out('옛 키(agents·seats·bins)가 없음: 옮길 것 없음.'); return 0; }
  let cur = {};
  try { cur = readConfig(ctx.env); } catch { /* broken: treated as not empty below */ cur = null; }
  if ((cur === null || Object.keys(cur).length) && !args.includes('--force')) { ctx.out(`새 설정이 이미 있음: ${to} (덮으려면 --force)`); return 1; }
  let r;
  try { r = migrated(old); } catch (e) { ctx.out(`옮긴 설정이 검사를 통과하지 못함: ${e.message}`); return 1; }
  writeConfig(to, r.cfg);
  ctx.out(`옮김: ${from} → ${to}`);
  for (const n of r.notes) ctx.out(`  ${n}`);
  for (const l of tableLines(makeTable(r.cfg))) ctx.out(l);
  return 0;
}
