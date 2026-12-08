// seatcheck.mjs — after a live run, verify no gemini / grok call in bridge logs (cli claude/codex/API ways,
// via claude/gpt, model never gemini/grok). Missing files or zero called rows fail (unmeasured = fail).
//   node cli.mjs seats-check --plan <bridge logs/plan.jsonl> [--judge <bridge logs/judge.jsonl>]
import fs from 'node:fs';
import { BANNED, VIA_OK } from './seat-policy.mjs';

const CLI_OK = ['claude', 'codex', 'claude-cli', 'codex-cli', 'anthropic-api', 'openai-api'];
function readJsonl(f) {
  if (!f || !fs.existsSync(f)) return null;
  const rows = [], parse_errors = [];
  const rawLines = fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n').split('\n');
  for (let i = 0; i < rawLines.length; i++) {
    const l = rawLines[i].trim();
    if (!l) continue;
    try { rows.push(JSON.parse(l)); }
    catch { parse_errors.push({ line: i + 1, text: l.slice(0, 120) }); }
  }
  return { rows, parse_errors };
}
const called = (o) => o.cli != null || o.model != null;
const bad = (o, callModels = []) => !CLI_OK.includes(o.cli) || (o.via != null && !VIA_OK.includes(o.via)) || BANNED.test(o.model ?? '') || callModels.some((x) => BANNED.test(x));

export function seatCheck({ plan = null, judge = null }) {
  const out = { ok: true };
  if (!plan && !judge) {
    out.ok = false;
    out.plan = null;
    out.judge = null;
    out.error = 'neither plan nor judge log provided';
    return out;
  }
  if (plan) {
    const P = readJsonl(plan);
    if (P) {
      const all = P.rows.filter((o) => o.member && o.event !== 'start'), rows = all.filter(called), by = {}, flagged = [];
      for (const o of rows) {
        const k = `${o.member}|${o.cli ?? '-'}|${o.model ?? '-'}`; by[k] = (by[k] || 0) + 1;
        const callModels = (Array.isArray(o.calls) ? o.calls : []).map((c) => c?.model).filter(Boolean);
        if (bad(o, callModels)) flagged.push({ report: o.report_id, member: o.member, cli: o.cli, model: o.model, call_models: callModels });
      }
      out.plan = { lines: rows.length, no_call: all.length - rows.length, by_member_cli_model: by, calls_with_model: rows.filter((o) => (o.calls || []).some((c) => c?.model)).length, flagged, parse_errors: P.parse_errors };
      if (rows.length === 0 || flagged.length || P.parse_errors.length) out.ok = false;
    } else {
      out.plan = 'no file';
      out.ok = false;
    }
  } else out.plan = null;
  if (judge) {
    const Jl = readJsonl(judge);
    if (Jl) {
      const made = Jl.rows.filter(called), flagged = made.filter((o) => bad(o)).map((o) => ({ member: o.member, via: o.via, cli: o.cli, model: o.model }));
      out.judge = { lines: made.length, no_call: Jl.rows.length - made.length, flagged, parse_errors: Jl.parse_errors };
      if (made.length === 0 || flagged.length || Jl.parse_errors.length) out.ok = false;
    } else {
      out.judge = 'no file (no judgement made)';
      out.ok = false;
    }
  } else out.judge = null;
  return out;
}
