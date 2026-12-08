// select-brief.mjs — the brief of one call when prompt selection is on (2026-11-10 프롬프트선별-구현).
// Section selection on (2026-11-12 plan-cache: the brief is two parts, sent apart):
//   brief   (the system prompt; the same bytes in every call of a member, so a CLI's prompt cache can hold all of it):
//           every `always` chunk of brief.md and every `fixed` one (a section or field description carried in
//           almost every call, brief-sections.json) at its own place and with brief.md's blank lines, then
//           brief-select.md (how the report is carried + the one-line list of every goal.do)
//   varying (this call; plan.mjs puts it at the front of the turn, before the report): the descriptions of the other
//           report fields that have a value, and the other conditional sections that were not dropped, under
//           "## 이번 보고에 맞춰 붙인 부분". A section is dropped only when the report clearly lacks what it is about
//           (dropRules) and neither the bridge table (select-bridge.json) nor the last answers asked for it.
// codex, grok and agy join brief and turn into one text, so they read the same words as a claude member; only claude
// gets the varying part in the user message instead of the system prompt.
// Section selection off (the brief switch, or brief.md does not match the split): the whole brief.md as it is, then
// brief-select.md — again the same bytes in every call, and no varying part.
// The split of brief.md is data (brief-sections.json): line starts, not line numbers. A start that is not found
// turns section selection off; a chunk whose line count changed is carried always.
// brief-select.md has parts for the switches: [[cut]]…[[/cut]] (lists are cut), [[facts]]…[[/facts]] (fact lines),
// [[brief]]…[[/brief]] / [[nobrief]]…[[/nobrief]] (sections are / are not selected).
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { readGearFacts } from './gearfacts.mjs';
import { readGoalFacts } from './goalfacts.mjs';
import { readVitalsFacts, hpRatio } from './vitalsfacts.mjs';
import { readWorldFacts } from './worldfacts.mjs';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const readJson = (f) => JSON.parse(fs.readFileSync(f, 'utf8').replace(/^\uFEFF/, ''));
const part = (t, tag, on) => t.replace(new RegExp(`\\[\\[${tag}\\]\\]([\\s\\S]*?)\\[\\[/${tag}\\]\\]\\n?`, 'g'), on ? '$1' : '');

// The text added after the brief for these switches ({{name}} still in it).
export function addonText(extra, { cut = true, facts = true, brief = true } = {}) {
  let t = String(extra).replace(/^\uFEFF/, '').replace(/\r\n/g, '\n');
  t = part(t, 'cut', cut); t = part(t, 'facts', facts); t = part(t, 'brief', brief); t = part(t, 'nobrief', !brief);
  return `${t.trim()}\n`;
}

// tpl: brief.md after the [[index]] marks are resolved, {{name}} still in it.
export function splitBrief(tpl, map = readJson(path.join(HERE, 'brief-sections.json')), extra = fs.readFileSync(path.join(HERE, 'brief-select.md'), 'utf8')) {
  const whole = String(tpl).replace(/^\uFEFF/, '').replace(/\r\n/g, '\n').trimEnd();
  const lines = whole.split('\n');
  const notes = [], starts = [];
  const base = { whole, extra, groups: map.groups || {}, notes };
  let from = 0;
  for (const c of map.chunks) {
    let at = -1;
    for (let i = from; i < lines.length; i++) if (lines[i].startsWith(c.start)) { at = i; break; }
    if (at < 0) return { ...base, ok: false, why: `brief.md: no line starts with "${c.start}" (${c.id})`, chunks: [], selIds: [], fixedIds: [] };
    starts.push(at); from = at + 1;
  }
  if (starts[0] !== 0) return { ...base, ok: false, why: 'brief.md: text before the first chunk', chunks: [], selIds: [], fixedIds: [] };
  const chunks = map.chunks.map((c, i) => {
    const body = lines.slice(starts[i], i + 1 < starts.length ? starts[i + 1] : lines.length);
    let kind = c.kind;
    if (c.lines && body.length !== c.lines && kind !== 'always') { kind = 'always'; notes.push(`${c.id}: ${body.length} lines, expected ${c.lines} — carried always`); }
    const raw = body.join('\n');   // with its blank lines, for the fixed part (brief.md's own spacing)
    while (body.length && !body[body.length - 1].trim()) body.pop();   // the blank lines between blocks of the varying part are set when composing
    return { id: c.id, kind, fixed: kind !== 'always' && !!c.fixed, group: c.group || '', lead: c.lead || '', follows: c.follows || [], with: c.with || [], text: body.join('\n'), raw };
  });
  // the fixed part: the always and the fixed chunks in brief.md's order, spaced as brief.md is
  const always = chunks.filter((c) => c.kind === 'always' || c.fixed).map((c) => c.raw).join('\n').trimEnd();
  return { ...base, ok: true, chunks, always, selIds: chunks.filter((c) => c.kind === 'sel').map((c) => c.id), fixedIds: chunks.filter((c) => c.fixed).map((c) => c.id) };
}

// 보고 줄이기 B3 (2026-11-16, work/2026-11/2026-11-16-보고줄이기-M1B3; design 2026-11-15-기억앞단-전호출 4-3): a report with
// "report_slim": true (the mod's AITestSwitches.ReportSlim) carries the state now and the recent part only. Its brief gets
// the paragraph of brief-slim.md as a line of the memory section, after what recall results mean and before the prefetch
// line "set/keep/hold/ask 답에" (검수 S4: not next to "작업량·계획 길이 … 자르지 않는다", which is about the answer), else at the end,
// whether the brief is whole or split; a report without the field: plan.mjs never calls this (the same bytes as before).
// Every slim call of a member gets the same paragraph, so the system prompt stays one text for the CLI's prompt cache.
export const SLIM_TEXT = fs.readFileSync(path.join(HERE, 'brief-slim.md'), 'utf8').replace(/^\uFEFF/, '').replace(/\r\n/g, '\n').trim();
export const SLIM_AT = 'set/keep/hold/ask 답에';
export const isSlim = (report) => !!report && typeof report === 'object' && !Array.isArray(report) && report.report_slim === true;
export function slimBrief(brief, text = SLIM_TEXT) {
  const t = String(brief), eol = t.includes('\r\n') ? '\r\n' : '\n', para = text.split('\n').join(eol);
  const m = t.match(new RegExp(`(^|\\n)${SLIM_AT}`));
  if (!m) return `${t.replace(/\s+$/, '')}${eol}${eol}${para}${eol}`;
  const at = m.index + m[1].length;
  return `${t.slice(0, at)}${para}${eol}${t.slice(at)}`;
}

const at = (o, p) => p.split('.').reduce((v, k) => (v == null ? v : v[k]), o);
const filled = (v) => !(v === undefined || v === null || v === '' || (Array.isArray(v) && !v.length) || (typeof v === 'object' && !Array.isArray(v) && !Object.keys(v).length));
const J = (v) => (v == null ? '' : typeof v === 'string' ? v : JSON.stringify(v));
const STALL = ['goal_stalled', 'plan_step_failed', 'retry'];

// The conditional sections whose subject is clearly absent from this report (the wide rule of the simulation, report
// 6절; farm and cook also stay while the report shows something to do there). Everything not named here is carried.
// recall: the turn carries the memory index or allows a search — then the recall section always goes with it.
const isMaintStep = (x) => !!x && (x.do === 'maintain' || x.item === 'SalvageAndRepairStation' || x.item === 'ScrapPart');
function hasMaintainGoal(goalFacts) {
  const F = readGoalFacts(goalFacts);
  if (!F.known) return goalFacts != null;
  return isMaintStep(F.now) || isMaintStep(F.last) || F.plan.some(isMaintStep);
}
function hostSpeechWords(r) {
  const parts = [];
  if (r.host_order?.text) parts.push(String(r.host_order.text));
  if (Array.isArray(r.host_orders_open)) for (const o of r.host_orders_open) if (o?.text) parts.push(String(o.text));
  return parts.join(' ');
}

export function dropRules(r, { prefetched = false, recall = true, gearFacts = null, goalFacts = null, vitalsFacts = null, worldFacts = null, hints = null } = {}) {
  const t = J([r.host_order, r.host_orders_open, r.goal_now, r.goal, r.last_ended, r.plan, r.last_answer_rejected, r.gear_alert, r.smelt_alert, r.last_decision, r.experience?.running]);
  const trig = String(r.trigger || '');
  const vf = readVitalsFacts(vitalsFacts);
  const wf = readWorldFacts(worldFacts);
  const hp = hpRatio(vf);
  const drop = new Set();
  const keepFarm = !wf.known || wf.farm.hasWork || /farm|밭|씨앗|Seed|물뿌리개|(?<!곡)괭이|작물|농사/i.test(t);
  if (!keepFarm) drop.add('b.do.farm');
  const keepCook = !wf.known || wf.cook.hasOutput || (wf.food.hunger >= 0 && wf.food.hunger < 40) || /cook|요리|솥/i.test(t);
  if (!keepCook) drop.add('b.do.cook');
  const gf = readGearFacts(gearFacts);
  const hostSpeech = hostSpeechWords(r);
  const keepMaintain = trig.startsWith('gear')
    || (gearFacts != null && !gf.known)
    || (gf.known && (gf.alert.has || gf.hand.worn || gf.hand.broken || gf.hasDamagedGear !== false || gf.maintenance.hasPending || gf.maintenance.hasSalvage || gf.maintenance.hasRepair || gf.maintainOptions.shown || !!gf.shortages || gf.firstRepair.shown))
    || hasMaintainGoal(goalFacts)
    || /maintain|수리|업그레이드|repair|upgrade|부서|닳|분해|salvage|폐품|ScrapPart/i.test(hostSpeech);
  if (!keepMaintain) drop.add('b.do.maintain');
  const keepGrave = trig === 'back_up' || !vf.known || vf.losses.length > 0 || vf.canRecoverGrave || /무덤|grave/i.test(t);
  if (!keepGrave) drop.add('b.do.grave');
  if (trig !== 'periodic') drop.add('b.r.periodic');
  if (![...STALL, 'action_replan'].includes(trig)) drop.add('b.r.stalled');
  if (!recall && !prefetched && !/recall|만들 방법 없음|제작법/.test(t + J(r.why_ended))) drop.add('b.recall');
  if (!/값진|valuable|알려/i.test(t)) drop.add('b.valuable');
  // (an entry that is not an object is the mark a cut list ends with, not somebody's line)
  if (!(r.chat || []).some((c) => c && typeof c === 'object' && !c.host && !String(c.from).includes('(나)') && c.from !== '호스트')) drop.add('b.r.mates');
  if (!filled(r.team?.members)) drop.add('b.r.share');   // 공용생활 (design.md 4-5): the shared base rule goes with team.members (fixed now; this stays for when it is not)
  const canDropSafety = vf.known && !['back_up', 'fight_end'].includes(trig) && vf.losses.length === 0 && hp != null && hp >= 0.6 && !filled(r.avoid);
  if (canDropSafety) {
    drop.add('b.avoid');
    // the problem field and its rule are also about a goal that keeps stalling
    if (!STALL.includes(trig)) { drop.add('b.problem'); drop.add('b.r.problem'); }
  }
  if (!r.host_order?.text && !trig.startsWith('host') && !filled(r.host_orders_open)) drop.add('b.r.host');
  // 제작쪽 실기결함 2: the base actions are for a host instruction about a base only (the game applies them only then); the mod's open range notice (base.area_notice) carries it too (an area_redo to it needs no base word)
  if (!/기지|전초|거점|본진|범위|인식|base|outpost/i.test(J([r.host_order, r.host_orders_open])) && !filled(r.base?.area_notice)) drop.add('b.base');
  if (hints && typeof hints === 'object') {
    for (const id of Array.isArray(hints.keep) ? hints.keep : []) drop.delete(id);
    for (const id of Array.isArray(hints.drop) ? hints.drop : []) drop.add(id);
  }
  return drop;
}

// report: the report as it will be sent (after the lists are cut). ask: section ids the search and the last answers
// asked for. sw: the switches {cut, facts, brief}. Returns brief (the system prompt: the same bytes in every call of a
// member), varying (the text for the front of the turn; '' when there is none or the brief is sent whole), split (the
// brief is in these two parts), and what was carried: sections / fields (every carried one, the fixed ones too),
// varyingIds (the ones in the varying part), dropped (the conditional sections not carried).
// A fixed chunk is carried whatever the drop rule says; the drop rules of b.r.host and b.recall stay for when their
// fixed flag is taken away again.
export function composeBrief(S, { report, name, ask = [], prefetched = false, recall = true, sw = {}, gearFacts = null, goalFacts = null, vitalsFacts = null, worldFacts = null, hints = null }) {
  const sub = (t) => t.split('{{name}}').join(name);
  const whole = !S.ok || sw.brief === false;
  const extra = addonText(S.extra, { ...sw, brief: !whole });
  if (whole) {   // the whole brief, then the new text
    const brief = sub(`${S.whole}\n\n${extra}`);
    return { brief, varying: '', split: false, headChars: brief.length, sections: null, dropped: null, fields: null, varyingIds: null };
  }
  const drop = dropRules(report, { prefetched, recall, gearFacts, goalFacts, vitalsFacts, worldFacts, hints });
  for (const id of ask) drop.delete(id);
  const carried = new Set(S.chunks.filter((c) => c.kind === 'sel' && (c.fixed || (!c.with.length && !drop.has(c.id)))).map((c) => c.id));
  for (const c of S.chunks) if (c.kind === 'sel' && c.with.length && c.with.some((id) => carried.has(id))) carried.add(c.id);   // a rule shared by several sections goes with any of them
  const out = [], sections = [], fields = [], varyingIds = [], seenLead = new Set();
  let group = null;
  for (const c of S.chunks) {
    if (c.kind === 'always') continue;
    if (!c.fixed && (c.kind === 'field' ? !c.follows.some((p) => filled(at(report, p))) : !carried.has(c.id))) continue;
    (c.kind === 'field' ? fields : sections).push(c.id);
    if (c.fixed) continue;   // already in the fixed part
    varyingIds.push(c.id);
    if (c.group !== group) { group = c.group; out.push(''); if (S.groups[group]) out.push(S.groups[group]); }
    if (c.lead && !seenLead.has(c.lead)) { seenLead.add(c.lead); out.push(c.lead); }
    out.push(c.text);
  }
  const brief = sub(`${S.always}\n\n${extra}`);
  const varying = out.length ? sub(`## 이번 보고에 맞춰 붙인 부분\n${out.join('\n')}`) : '';
  return { brief, varying, split: true, headChars: brief.length, sections, dropped: S.selIds.filter((id) => !sections.includes(id)), fields, varyingIds };
}
