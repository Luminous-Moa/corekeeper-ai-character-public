// metrics.mjs — structure measures of a built run (prompts/<id>/old.txt, new.txt) and of a single live prompt folder
// (metricsSingle): per side (a) doubled places Σ(n−1), Σn beside, distinct value counts, (b) conflict candidates and scenes
// with a judged conflict kind (conflict-kinds.json), (b2) keys in two forms or more, (b3) overlaps, prompt sizes; per pair
// coverage (an old (fact, key) the new prompt lacks), value net (new − old > 0), and stage-rules.json allow_add recalculation.
// summarizeRule produces ok/failed_rules/person_rules so CLI exit codes reflect rule failures and unmeasured checks.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { FACTS, measure, pair, parsePrompt, splitPromptParts, sameVal, summarizeEvents8b, allowedExecBodies, summarizeEvents8c, findLegacy8cHits, normalizeEvent8c, summarize7b, LIST_HASH, goalAny, coverKey } from './facts.mjs';
import { detectShape, isAbsorbedInFourZone } from './report-shape.mjs';

const DO_ALIAS = {
  recover: 'grave',
  recover_grave: 'grave',
  maintenance: 'maintain',
  탐험: 'explore',
  귀환: 'home',
  이동: 'goto',
  따라가기: 'follow',
  무덤: 'grave',
  '무덤 회수': 'grave',
  농사: 'farm',
  채집: 'gather',
  제작: 'craft',
  제련: 'smelt',
  요리: 'cook',
  정비: 'maintain',
  배치: 'place',
  정리: 'store',
  꺼내기: 'take',
};
function normJobKey(d, item = '', count = '') {
  const dd = DO_ALIAS[String(d || '').trim()] || String(d || '').trim();
  const it = String(item || '').trim();
  const n = count != null && count !== '' && Number(count) > 0 ? String(count) : '';
  return dd ? `${dd}:${it}:${n}` : '';
}

function keyFromTargetText(txt) {
  const s = String(txt || '').trim();
  if (!s) return null;
  const parsed = goalAny(s);
  if (parsed) return parsed;
  if (DO_ALIAS[s]) return `${DO_ALIAS[s]}::`;
  for (const [ko, en] of Object.entries(DO_ALIAS)) {
    if (s.startsWith(ko)) return `${en}::`;
  }
  return null;
}

// Verify whether a lost ended.when/ended.which key is explicitly accounted for in a four-zone report:
// moved into timeline[kind=step_end], absorbed into timeline[kind=host_stop].effects[kind=goal_cancelled],
// suppressed as same-goal replacement (my_decision + state.work.goal_now), preserved in recent.ended,
// or dropped intentionally as a previous-interval lingering flat last_ended/goal whose history remains in
// recent.experience (while never excusing an orphan dropped recent_ended row).
export function isEndedAccountedInFourZone(key, fourZoneReport, oldReport = null) {
  if (!key || detectShape(fourZoneReport) !== 'four_zone') return false;
  const tl = Array.isArray(fourZoneReport.timeline) ? fourZoneReport.timeline : [];
  for (const it of tl) {
    if (!it) continue;
    if (it.kind === 'step_end') {
      const ec = it.ended_counts;
      if (ec && typeof ec === 'object') {
        const k = normJobKey(ec.do, ec.item, ec.count);
        if (k && coverKey(k, key)) return true;
      }
      for (const txt of [it.step, it.goal]) {
        const k = txt ? keyFromTargetText(txt) : null;
        if (k && coverKey(k, key)) return true;
      }
    } else if (it.kind === 'host_stop' && Array.isArray(it.effects)) {
      for (const eff of it.effects) {
        if (eff?.kind !== 'goal_cancelled') continue;
        const k = keyFromTargetText(eff.target);
        if (k && coverKey(k, key)) return true;
      }
    }
  }
  const gn = fourZoneReport.state?.work?.goal_now;
  const hasSetDecision = tl.some((it) => it && it.kind === 'my_decision' && it.decision === 'set');
  if (hasSetDecision && gn && typeof gn === 'object' && gn.by !== 'none' && gn.text && gn.text !== '없음') {
    const kNow = keyFromTargetText(gn.text);
    if (kNow && coverKey(kNow, key)) return true;
    for (const it of tl) {
      if (it?.kind === 'my_decision' && it.what) {
        const kWhat = keyFromTargetText(it.what);
        if (kWhat && coverKey(kWhat, key)) return true;
      }
    }
  }
  const recEnded = Array.isArray(fourZoneReport.recent?.ended) ? fourZoneReport.recent.ended : [];
  for (const row of recEnded) {
    if (!row || typeof row !== 'object') continue;
    const k = normJobKey(row.do, row.item, row.count);
    if (k && coverKey(k, key)) return true;
  }
  if (oldReport && typeof oldReport === 'object') {
    const inOldRecentEnded = Array.isArray(oldReport.recent_ended) && oldReport.recent_ended.some((row) => {
      if (!row || typeof row !== 'object') return false;
      const k = normJobKey(row.do, row.item, row.count);
      return Boolean(k && coverKey(k, key));
    });
    const lingeringText = oldReport.last_ended?.text || (!oldReport.goal?.now ? oldReport.goal?.text : '');
    const lingeringKey = lingeringText ? keyFromTargetText(lingeringText) : null;
    if (!inOldRecentEnded && lingeringKey && coverKey(lingeringKey, key)) {
      if (gn && typeof gn === 'object' && gn.by !== 'none') {
        for (const txt of [gn.text, gn.running]) {
          if (!txt) continue;
          const kGn = keyFromTargetText(txt);
          if (kGn && coverKey(kGn, key)) return true;
          const rm = String(txt).match(/^([a-z_]+)(?::([A-Za-z0-9_]+))?(?:×(\d+))?\(/);
          if (rm) {
            const kRun = normJobKey(rm[1], rm[2] || '', rm[3] || '');
            if (kRun && coverKey(kRun, key)) return true;
          }
        }
      }
      const exp = fourZoneReport.recent?.experience;
      const byGoal = Array.isArray(exp?.by_goal) ? exp.by_goal : [];
      for (const bg of byGoal) {
        if (!bg || typeof bg !== 'object' || !bg.key) continue;
        const [d, item = ''] = String(bg.key).split(':');
        const k = normJobKey(d, item, '');
        if (k && coverKey(k, key)) return true;
      }
      const recLines = Array.isArray(exp?.recent) ? exp.recent : [];
      for (const line of recLines) {
        const m = String(line || '').match(/\b([a-z_]+)(?::([A-Za-z0-9_]+))?(?:×(\d+))?\(/);
        if (!m) continue;
        const k = normJobKey(m[1], m[2] || '', m[3] || '');
        if (k && coverKey(k, key)) return true;
      }
    }
  }
  return false;
}

const isAllStage = (stage) => String(stage) === '4zone';
const JOB_KEY_RE = /^[a-z_]+:[^:]*:[^:]*$/;
const coverJobKey = (a, b) => {
  const [da, ia, na] = a.split(':'), [db, ib, nb] = b.split(':');
  return da === db && ia === ib && (!na || !nb || na === nb);
};
function shapeSummary(shapes) {
  const u = [...new Set(shapes.filter(Boolean))];
  if (!u.length) return null;
  return u.length === 1 ? u[0] : 'mixed';
}

export function compareEvents8c(oldEvents, newEvents) {
  const o = (Array.isArray(oldEvents) ? oldEvents : []).map((x) => normalizeEvent8c(x));
  const n = (Array.isArray(newEvents) ? newEvents : []).map((x) => String(x ?? ''));
  if (o.length === n.length && o.every((v, i) => v === n[i])) return { ok: true, kind: 'match' };
  const countMap = (arr) => { const m = new Map(); for (const x of arr) m.set(x, (m.get(x) || 0) + 1); return m; };
  const mo = countMap(o), mn = countMap(n);
  if (o.length === n.length && mo.size === mn.size && [...mo].every(([k, c]) => mn.get(k) === c)) {
    return { ok: false, kind: 'order', expected: o, new: n };
  }
  if (n.length < o.length) return { ok: false, kind: 'missing', expected: o, new: n };
  if (n.length > o.length) return { ok: false, kind: 'extra', expected: o, new: n };
  return { ok: false, kind: 'body', expected: o, new: n };
}

export function compareAllowedExec8b(oldBodies, newBodies) {
  const o = Array.isArray(oldBodies) ? oldBodies : [];
  const n = Array.isArray(newBodies) ? newBodies : [];
  if (o.length === n.length && o.every((v, i) => v === n[i])) return { ok: true, kind: 'match' };
  const countMap = (arr) => { const m = new Map(); for (const x of arr) m.set(x, (m.get(x) || 0) + 1); return m; };
  const mo = countMap(o), mn = countMap(n);
  if (o.length === n.length && mo.size === mn.size && [...mo].every(([k, c]) => mn.get(k) === c)) {
    return { ok: false, kind: 'order', old: o, new: n };
  }
  if (n.length < o.length) {
    const dupLost = [...mo].some(([k, c]) => (mn.get(k) || 0) > 0 && (mn.get(k) || 0) < c);
    return { ok: false, kind: dupLost ? 'duplicate_lost' : 'missing', old: o, new: n };
  }
  if (n.length > o.length) return { ok: false, kind: 'extra', old: o, new: n };
  return { ok: false, kind: 'body', old: o, new: n };
}

const HERE = path.dirname(fileURLToPath(import.meta.url));
export const loadStageRules = (file = path.join(HERE, 'stage-rules.json')) => JSON.parse(fs.readFileSync(file, 'utf8'));
const getStageRule = (rules, stage) => {
  if (stage == null || !rules || typeof rules !== 'object') return null;
  const v = rules[String(stage)];
  return v != null && typeof v === 'object' && !Array.isArray(v) ? v : null;
};
export function judge(word, o, n) {
  if (word === 'down') return n < o ? 'pass' : 'fail';
  if (word === 'not_up') return n <= o ? 'pass' : 'fail';
  if (word === 'zero') return n === 0 ? 'pass' : 'fail';
  if (word === 'zero_kept') return o === 0 ? (n === 0 ? 'pass' : 'fail') : `person: the base is ${o}, not 0`;
  if (word === 'zero_or_down') return o === 0 ? (n === 0 ? 'pass' : 'fail') : n < o ? 'pass' : 'fail';
  if (word === 'record') return 'record';
  return `person: ${word}`;
}
export const loadKinds = (file = path.join(HERE, 'conflict-kinds.json')) => JSON.parse(fs.readFileSync(file, 'utf8')).kinds;

export const placeMatches = (p, head) => p === head || p.startsWith(`${head}.`) || p.startsWith(`${head}[`);

// a conflict candidate (fact, key entry of measure) is of a kind when the fact matches, every place head of the kind holds
// a non-history value, and those places actually participate in the disagreement (among themselves when >= 2 places, or
// against another valued place when the kind names 1 specific place head)
export function kindOf(factId, k, kinds) {
  const valued = k.list.filter((o) => !o.history && o.value != null);
  return kinds.find((x) => {
    if (x.fact !== factId) return false;
    if (!x.places.every((p) => valued.some((o) => placeMatches(o.place, p)))) return false;
    const relevant = valued.filter((o) => x.places.some((p) => placeMatches(o.place, p)));
    if (x.places.length >= 2) {
      return relevant.some((a, idx) => relevant.slice(idx + 1).some((b) => !sameVal(a.value, b.value)));
    }
    return relevant.some((a) => valued.some((b) => !sameVal(a.value, b.value)));
  })?.id || null;
}

const SIZE_FIELDS = ['report_chars', 'brief_chars', 'lead_chars', 'turn_chars', 'total_chars', 'top_fields'];
export function sizeStats(list, { omitTopFields = false } = {}) {
  const fields = omitTopFields ? SIZE_FIELDS.filter((f) => f !== 'top_fields') : SIZE_FIELDS;
  const out = {};
  for (const field of fields) {
    const vals = list.map((s) => s?.[field]).filter((v) => typeof v === 'number').sort((a, b) => a - b);
    if (!vals.length) {
      out[field] = { min: 0, median: 0, mean: 0, max: 0 };
      continue;
    }
    const n = vals.length;
    const mid = Math.floor(n / 2);
    const median = n % 2 ? vals[mid] : +((vals[mid - 1] + vals[mid]) / 2).toFixed(1);
    const mean = +(vals.reduce((a, b) => a + b, 0) / n).toFixed(1);
    out[field] = { min: vals[0], median, mean, max: vals[n - 1] };
  }
  return out;
}

export function distinctSummary(sceneOuts) {
  const by_fact = {};
  const distribution = {};
  let max_distinct = 0;
  let distinct_gt1_total = 0;
  for (const f of FACTS) {
    by_fact[f.id] = { keys: 0, dup: 0, places: 0, max_distinct: 0, distinct_gt1: 0 };
  }
  for (const s of sceneOuts) {
    for (const f of FACTS) {
      const bf = s.by_fact?.[f.id];
      if (!bf) continue;
      const dst = by_fact[f.id];
      dst.keys += bf.keys || 0;
      dst.dup += bf.dup || 0;
      dst.places += bf.places || 0;
      dst.max_distinct = Math.max(dst.max_distinct, bf.max_distinct || 0);
      dst.distinct_gt1 += bf.distinct_gt1 || 0;
      max_distinct = Math.max(max_distinct, bf.max_distinct || 0);
      distinct_gt1_total += bf.distinct_gt1 || 0;
      for (const [k, cnt] of Object.entries(bf.distinct_dist || {})) {
        distribution[k] = (distribution[k] || 0) + cnt;
      }
    }
  }
  return { by_fact, max_distinct, distinct_gt1_total, distribution };
}

function side(text, kinds, stage) {
  const d = parsePrompt(text);
  if (!d) throw new Error('missing_report_marker: report JSON marker not found');
  const parts = splitPromptParts(text);
  const m = measure(d);
  const shape = detectShape(d.report);
  const allStage = isAllStage(stage);
  const out = { shape, dup: 0, dup_stage: 0, places: 0, by_fact: {}, candidates: [], kinds: [], form_multi: 0, overlaps: m.__overlaps, conflicts_by_fact: {} };
  for (const f of FACTS) {
    const ks = m[f.id];
    const dup = ks.reduce((s, k) => s + k.n - 1, 0);
    out.dup += dup; if (stage != null && (allStage || String(f.stage) === String(stage))) out.dup_stage += dup;
    out.places += ks.reduce((s, k) => s + k.n, 0);
    const distMap = {};
    let maxDist = 0, gt1 = 0;
    for (const k of ks) {
      const dv = k.distinct ?? 0;
      distMap[dv] = (distMap[dv] || 0) + 1;
      if (dv > maxDist) maxDist = dv;
      if (dv > 1) gt1++;
      if (k.forms > 1) out.form_multi++;
      if (k.conflict) {
        const kind = kindOf(f.id, k, kinds);
        const ats = [...new Set(k.list.filter((o) => !o.history && o.at).map((o) => o.at))];
        out.candidates.push({ fact: f.id, key: k.key, kind, ...(ats.length ? { at: ats } : {}) });
        if (kind) out.kinds.push(kind);
        out.conflicts_by_fact[f.id] = (out.conflicts_by_fact[f.id] || 0) + 1;
      }
    }
    out.by_fact[f.id] = { keys: ks.length, dup, places: ks.reduce((s, k) => s + k.n, 0), max_distinct: maxDist, distinct_gt1: gt1, distinct_dist: distMap };
  }
  out.events_8b = summarizeEvents8b(d.report);
  out.events_8c = summarizeEvents8c(d.report);
  out.stage_7b = summarize7b(d.report);
  out.size = {
    report_chars: d.reportChars,
    brief_chars: parts.brief.length,
    lead_chars: d.lead.length,
    turn_chars: parts.turn.length,
    total_chars: parts.brief.length + parts.turn.length,
    top_fields: Object.keys(d.report).length,
  };
  return { out, d, m };
}

// Recompute doubled places Σmax(0, |P'_new| - 1) for one (fact, key) using place lists as multisets so duplicate
// place names in a key are never collapsed and empty allow_add always matches raw k.n - 1.
export function recomputeEffectiveDup(oldPlaces, newPlaces, factId, allowAdd, appliedCounts) {
  const oldMultiset = new Map();
  for (const p of oldPlaces || []) oldMultiset.set(p, (oldMultiset.get(p) || 0) + 1);
  const kept = [];
  for (const p of newPlaces || []) {
    const rem = oldMultiset.get(p) || 0;
    if (rem > 0) {
      oldMultiset.set(p, rem - 1);
      kept.push(p);
    } else {
      const idx = allowAdd.findIndex((reg) => reg.fact === factId && placeMatches(p, reg.place));
      if (idx >= 0) {
        appliedCounts[idx]++;
      } else {
        kept.push(p);
      }
    }
  }
  return Math.max(0, kept.length - 1);
}

export function summarizeRule(rule, { scenes = 1, allowUnmeasured = false, allowPerson = false } = {}) {
  if (scenes === 0 && !rule.scenes) rule.scenes = 'fail (0 scenes)';
  const failed_rules = [];
  const person_rules = [];
  const unmeasured_rules = [];
  const visit = (obj, prefix = '') => {
    for (const [k, v] of Object.entries(obj || {})) {
      const name = prefix ? `${prefix}.${k}` : k;
      if (typeof v === 'string') {
        if (/^fail\b/.test(v)) failed_rules.push({ rule: name, value: v });
        else if (v === 'no stage' || v === 'not measured') {
          unmeasured_rules.push({ rule: name, value: v });
          if (!allowUnmeasured) failed_rules.push({ rule: name, value: v });
        } else if (/^person\b/.test(v)) {
          person_rules.push({ rule: name, value: v });
        }
      } else if (v && typeof v === 'object' && !Array.isArray(v)) {
        visit(v, name);
      }
    }
  };
  visit(rule);
  const ok = failed_rules.length === 0 && (allowPerson || person_rules.length === 0);
  return { ok, failed_rules, person_rules, unmeasured_rules };
}

// run: built run; stage: the stage the facts belong to; allowLost: ['fact/key'] the stage design allows to go; closed:
// ['fact/key=text'] value-net findings closed as another fact; rereads: {old, new} counts (rereads.mjs counts) and
// sorted (sortNew results for the bridge and the C#); rules: stage-rules.json; exceptB3: scene ids left out of (b3).
export function metrics({ run, prompts = 'prompts', stage = null, kinds = loadKinds(), allowLost = [], closed = [], rereads = null, rules = loadStageRules(), exceptB3 = [], allowUnmeasured = false, allowPerson = false }) {
  const promptRoot = path.join(run, prompts);
  const ids = fs.existsSync(promptRoot) ? fs.readdirSync(promptRoot).filter((d) => fs.existsSync(path.join(promptRoot, d, 'new.txt'))).sort() : [];
  const scenes = [], sum = { old: { dup: 0, dup_stage: 0, places: 0, kindScenes: 0, stageKindScenes: 0, b3: 0, candidates: 0 }, new: { dup: 0, dup_stage: 0, raw_dup_stage: 0, places: 0, kindScenes: 0, stageKindScenes: 0, b3: 0, candidates: 0 } };
  const lost = [], net = [], b3By = { old: {}, new: {} }, confBy = { old: {}, new: {} }, chunkDiff = [], allowedDiffs8b = [], eventDiffs8c = [];
  const R = getStageRule(rules, stage);
  const allowAdd = Array.isArray(R?.allow_add) ? R.allow_add : [];
  const appliedCounts = allowAdd.map(() => 0);
  const allowed = (l) => allowLost.includes(l) || (R?.allow_lost || []).some((p) => l.startsWith(p));
  const kindStage = Object.fromEntries(kinds.map((k) => [k.id, k.stage]));
  const allStage = isAllStage(stage);
  const stageFacts = stage != null ? (allStage ? FACTS : FACTS.filter((f) => String(f.stage) === String(stage))) : [];
  let effectiveNewDupStage = 0;
  const valueDrifts = [];

  for (const id of ids) {
    const o = side(fs.readFileSync(path.join(promptRoot, id, 'old.txt'), 'utf8'), kinds, stage);
    const n = side(fs.readFileSync(path.join(promptRoot, id, 'new.txt'), 'utf8'), kinds, stage);
    const p = pair(o.d, n.d);
    for (const [k, s] of [['old', o.out], ['new', n.out]]) {
      sum[k].dup += s.dup; sum[k].dup_stage += s.dup_stage; sum[k].places += s.places; sum[k].candidates += s.candidates.length; sum[k].b3 += s.overlaps.length;
      if (s.kinds.length) sum[k].kindScenes++;
      if (stage != null && s.kinds.some((x) => allStage || String(kindStage[x]) === String(stage))) sum[k].stageKindScenes++;
      if (!exceptB3.includes(id)) for (const x of s.overlaps) b3By[k][x] = (b3By[k][x] || 0) + 1;
      for (const [fid, c] of Object.entries(s.conflicts_by_fact)) confBy[k][fid] = (confBy[k][fid] || 0) + c;
    }
    for (const f of stageFacts) {
      const oldByKey = new Map((o.m[f.id] || []).map((k) => [k.key, k.places]));
      for (const nk of n.m[f.id] || []) {
        effectiveNewDupStage += recomputeEffectiveDup(oldByKey.get(nk.key) || [], nk.places, f.id, allowAdd, appliedCounts);
      }
    }
    if (allStage) {
      for (const f of FACTS) {
        const oEntries = o.m[f.id] || [];
        const nEntries = n.m[f.id] || [];
        for (const nk of nEntries) {
          const okEntry = oEntries.find((x) => x.key === nk.key || (JOB_KEY_RE.test(x.key) && JOB_KEY_RE.test(nk.key) && coverJobKey(x.key, nk.key)));
          if (!okEntry) continue;
          const oVals = okEntry.list.filter((x) => !x.history && x.value != null).map((x) => x.value);
          const nVals = nk.list.filter((x) => !x.history && x.value != null).map((x) => x.value);
          if (oVals.length > 0 && nVals.length > 0 && !nVals.every((nv) => oVals.some((ov) => sameVal(ov, nv)))) {
            const ats = [...new Set(nk.list.filter((x) => !x.history && x.at).map((x) => x.at))];
            valueDrifts.push({ scene: id, fact: f.id, key: nk.key, old: oVals, new: nVals, ...(ats.length ? { at: ats } : {}) });
          }
        }
      }
    }
    const meta = fs.existsSync(path.join(promptRoot, id, 'meta.json')) ? JSON.parse(fs.readFileSync(path.join(promptRoot, id, 'meta.json'), 'utf8')) : null;
    if (meta?.brief_chunks && JSON.stringify(meta.brief_chunks.old) !== JSON.stringify(meta.brief_chunks.new)) chunkDiff.push(id);
    const newEventsSet8c = String(stage) === '8c'
      ? new Set((Array.isArray(n.d.report?.events) ? n.d.report.events : []).map((x) => String(x ?? '').trim()))
      : null;
    for (const l of p.lost) {
      if (allowed(l)) continue;
      if (newEventsSet8c && l.startsWith('events.line/')) {
        const rawLine = l.slice('events.line/'.length);
        if (findLegacy8cHits(rawLine).length > 0 && newEventsSet8c.has(normalizeEvent8c(rawLine).trim())) continue;
      }
      if (allStage && n.out.shape === 'four_zone' && l.startsWith('events.line/')) {
        const rawLine = l.slice('events.line/'.length);
        if (isAbsorbedInFourZone(rawLine, n.d.report)) continue;
      }
      if (allStage && n.out.shape === 'four_zone' && /^ended\.(when|which)\//.test(l)) {
        const key = l.slice(l.indexOf('/') + 1);
        if (isEndedAccountedInFourZone(key, n.d.report, o.d.report)) continue;
      }
      lost.push({ scene: id, lost: l });
    }
    for (const x of p.net) {
      if (closed.includes(`${x.fact}/${x.key}=${x.text}`)) continue;
      if (newEventsSet8c && x.fact === 'events.line' && findLegacy8cHits(x.key).length > 0 && newEventsSet8c.has(normalizeEvent8c(x.key).trim())) continue;
      net.push({ scene: id, ...x });
    }
    if (String(stage) === '8b') {
      const cmp = compareAllowedExec8b(allowedExecBodies(o.d.report), allowedExecBodies(n.d.report));
      if (!cmp.ok) allowedDiffs8b.push({ scene: id, ...cmp });
    }
    if (String(stage) === '8c') {
      const cmp = compareEvents8c(o.d.report?.events, n.d.report?.events);
      if (!cmp.ok) eventDiffs8c.push({ scene: id, ...cmp });
    }
    scenes.push({ id, old: o.out, new: n.out, lost: p.lost, net: p.net });
  }
  sum.new.raw_dup_stage = sum.new.dup_stage;
  sum.new.dup_stage = effectiveNewDupStage;

  const per = (k) => ({ ...sum[k], dup_per_scene: ids.length ? +(sum[k].dup / ids.length).toFixed(2) : 0 });
  const down = (a, b) => b < a;
  const rule = R ? {
    a: judge(R.a, sum.old.dup_stage, sum.new.dup_stage),
    b: judge(R.b, sum.old.stageKindScenes, sum.new.stageKindScenes),
    coverage: lost.length ? 'fail' : 'pass',
    value_net: net.length ? 'person (close each or fix the finder)' : 'pass',
  } : {
    a: stage == null ? 'no stage' : down(sum.old.dup_stage, sum.new.dup_stage) ? 'pass' : 'fail',
    b: stage == null ? 'no stage' : sum.old.stageKindScenes === 0 ? (sum.new.stageKindScenes === 0 && (down(sum.old.dup_stage, sum.new.dup_stage) || down(sum.old.b3, sum.new.b3)) ? 'pass (0 kept, (a) or (b3) down)' : 'fail') : down(sum.old.stageKindScenes, sum.new.stageKindScenes) ? 'pass' : 'fail',
    coverage: lost.length ? 'fail' : 'pass',
    value_net: net.length ? 'person (close each or fix the finder)' : 'pass',
  };
  const allowAddSummary = allowAdd.map((reg, i) => ({ ...reg, applied_places: appliedCounts[i] }));
  const unusedAllowAdd = allowAddSummary.filter((x) => x.applied_places === 0);
  if (allowAdd.length) {
    rule.allow_add = unusedAllowAdd.length ? `fail (unused: ${unusedAllowAdd.map((x) => `${x.fact}:${x.place}`).join(', ')})` : 'pass';
  }
  if (R?.overlaps) rule.b3 = Object.fromEntries(Object.entries(R.overlaps).map(([id, w]) => [id, `${judge(w, b3By.old[id] || 0, b3By.new[id] || 0)} (${b3By.old[id] || 0} → ${b3By.new[id] || 0})`]));
  const sum7b = (list) => {
    const acc = { lower_leaks: 0, exec_lower_leaks: 0, life_menu_leaks: 0, replan_noise: 0, why_ended_noise: 0, event_noise: 0 };
    for (const s of list) {
      const e = s?.stage_7b;
      if (!e) continue;
      for (const k of Object.keys(acc)) acc[k] += e[k] || 0;
    }
    return acc;
  };
  const stage7bPair = (String(stage) === '7b' || allStage)
    ? { old: sum7b(scenes.map((x) => x.old)), new: sum7b(scenes.map((x) => x.new)) }
    : null;
  const zeroHitCount = (sideKey, fid) => {
    if (stage7bPair && fid === 'obs.lower_leak') return stage7bPair[sideKey].lower_leaks;
    if (stage7bPair && fid === 'events.replan_noise') return stage7bPair[sideKey].replan_noise;
    return confBy[sideKey][fid] || 0;
  };
  if (allStage) {
    rule.value_preserved = valueDrifts.length === 0
      ? 'pass'
      : `fail (${valueDrifts.length}: ${valueDrifts.slice(0, 5).map((v) => `${v.scene}:${v.fact}${v.key ? `/${v.key}` : ''}`).join(', ')})`;
  }
  if (R?.conflicts) rule.conflicts = Object.fromEntries(Object.entries(R.conflicts).map(([fid, w]) => {
    const oCnt = w === 'zero' ? zeroHitCount('old', fid) : (confBy.old[fid] || 0);
    const nCnt = w === 'zero' ? zeroHitCount('new', fid) : (confBy.new[fid] || 0);
    return [fid, `${judge(w, oCnt, nCnt)} (${oCnt} → ${nCnt})`];
  }));
  if (rereads) {
    const c = rereads.new.c.items < rereads.old.c.items || rereads.new.c.cells < rereads.old.c.cells;
    const cNotUp = rereads.new.c.items <= rereads.old.c.items && rereads.new.c.cells <= rereads.old.c.cells;
    rule.c = !rereads.sorted?.bridge?.ok ? 'fail (new lines not sorted)' : R?.c === 'not_up' ? (cNotUp ? 'pass' : 'fail') : c ? 'pass' : 'fail';
    rule.d = !rereads.sorted?.cs?.ok ? 'fail (new lines not sorted)' : R ? judge(R.d, rereads.old.d.places, rereads.new.d.places) : rereads.new.d.places < rereads.old.d.places ? 'pass' : 'fail';
    if (stage === 1) rule.e = `person: ${rereads.new.e.list.length} places, ${rereads.new.e.calls} render-path call anchors still in the code — each: written in the render path or before it?`;
    else if (R?.e) rule.e = judge(R.e, rereads.old.e.places, rereads.new.e.places);
  } else rule.c = rule.d = 'not measured';
  const facts_record = Object.fromEntries((R?.facts_record || []).map((fid) => [fid, null]));
  const placesOf = (sd, fid) => scenes.reduce((n, x) => n + (x[sd].by_fact[fid]?.places || 0), 0);
  for (const fid of Object.keys(facts_record)) facts_record[fid] = { old: placesOf('old', fid), new: placesOf('new', fid) };
  const sumEvents8b = (list) => {
    const acc = { obs_allowed: 0, obs_allowed_with_head: 0, obs_total_allowed: 0, blocked: 0, malformed: 0, noise: 0, other_events: 0, preserved_total: 0, total_events: 0 };
    for (const s of list) {
      const e = s?.events_8b;
      if (!e) continue;
      for (const k of Object.keys(acc)) acc[k] += e[k] || 0;
    }
    return acc;
  };
  const events8bPair = String(stage) === '8b'
    ? { old: sumEvents8b(scenes.map((x) => x.old)), new: sumEvents8b(scenes.map((x) => x.new)), allowed_diffs: allowedDiffs8b }
    : null;
  if (events8bPair) {
    rule.events_8b = {
      occurred: events8bPair.new.obs_allowed > 0
        ? `pass (${events8bPair.new.obs_allowed})`
        : 'fail (unobserved: 0 allowed obs)',
      noise_zero: events8bPair.new.noise === 0
        ? 'pass (0)'
        : `fail (blocked=${events8bPair.new.blocked}, head=${events8bPair.new.obs_allowed_with_head}, malformed=${events8bPair.new.malformed})`,
      allowed_preserved: allowedDiffs8b.length === 0
        ? `pass (${events8bPair.old.obs_total_allowed} → ${events8bPair.new.obs_allowed})`
        : `fail (${allowedDiffs8b.map((x) => `${x.scene}:${x.kind}`).join(', ')})`,
    };
  }
  const sumEvents8c = (list) => {
    const acc = { changed_clean: 0, changed_legacy: 0, changed_total: 0, kept_prefix: 0, structured_clean: 0, structured_legacy: 0, structured_total: 0, legacy_lines: 0, legacy_prefix_hits: 0, legacy_phrase_hits: 0, other_events: 0, total_events: 0, by_tag: {} };
    for (const s of list) {
      const e = s?.events_8c;
      if (!e) continue;
      for (const k of Object.keys(acc)) {
        if (k === 'by_tag') {
          for (const [tk, tv] of Object.entries(e.by_tag || {})) acc.by_tag[tk] = (acc.by_tag[tk] || 0) + tv;
        } else {
          acc[k] += e[k] || 0;
        }
      }
    }
    return acc;
  };
  const events8cPair = String(stage) === '8c'
    ? { old: sumEvents8c(scenes.map((x) => x.old)), new: sumEvents8c(scenes.map((x) => x.new)), event_diffs: eventDiffs8c }
    : null;
  if (events8cPair) {
    rule.events_8c = {
      occurred: events8cPair.new.changed_clean > 0
        ? `pass (${events8cPair.new.changed_clean})`
        : `fail (unobserved: 0 changed 8c events${events8cPair.new.kept_prefix > 0 ? `, kept_prefix=${events8cPair.new.kept_prefix}` : ''})`,
      legacy_zero: events8cPair.new.legacy_lines === 0
        ? 'pass (0)'
        : `fail (legacy_lines=${events8cPair.new.legacy_lines}, prefix=${events8cPair.new.legacy_prefix_hits}, phrase=${events8cPair.new.legacy_phrase_hits})`,
      events_preserved: eventDiffs8c.length === 0
        ? `pass (${events8cPair.old.total_events} → ${events8cPair.new.total_events})`
        : `fail (${eventDiffs8c.map((x) => `${x.scene}:${x.kind}`).join(', ')})`,
    };
  }
  const oldShape = shapeSummary(scenes.map((x) => x.old.shape));
  const newShape = shapeSummary(scenes.map((x) => x.new.shape));
  const crossShape = oldShape != null && newShape != null && oldShape !== newShape;
  const summary = summarizeRule(rule, { scenes: ids.length, allowUnmeasured, allowPerson });
  return {
    list_hash: LIST_HASH,
    stage,
    scenes: ids.length,
    shape: { old: oldShape, new: newShape },
    old: per('old'),
    new: per('new'),
    ...(events8bPair ? { events_8b: events8bPair } : {}),
    ...(events8cPair ? { events_8c: events8cPair } : {}),
    ...(String(stage) === '7b' && stage7bPair ? { stage_7b: stage7bPair } : {}),
    ...(allStage ? { value_drifts: valueDrifts } : {}),
    size: {
      old: sizeStats(scenes.map((x) => x.old.size), { omitTopFields: crossShape }),
      new: sizeStats(scenes.map((x) => x.new.size), { omitTopFields: crossShape }),
    },
    distinct: { old: distinctSummary(scenes.map((x) => x.old)), new: distinctSummary(scenes.map((x) => x.new)) },
    b3_by: b3By,
    conflicts_by_fact: confBy,
    except_b3: exceptB3,
    facts_record,
    allow_add: allowAddSummary,
    brief_chunk_diff: { scenes: chunkDiff.length, ids: chunkDiff },
    lost,
    net,
    rule,
    failed_rules: summary.failed_rules,
    person_rules: summary.person_rules,
    ok: summary.ok,
    rereads,
    by_scene: scenes,
  };
}

// Single live run structural metrics over a prompts directory (prompts/*.txt).
export function metricsSingle({ promptsDir, stage = null, kinds = loadKinds(), rereads = null, rules = loadStageRules(), baseline = null, allowUnmeasured = false, allowPerson = false }) {
  const files = promptsDir && fs.existsSync(promptsDir)
    ? fs.readdirSync(promptsDir).filter((f) => f.endsWith('.txt')).sort()
    : [];
  const R = getStageRule(rules, stage);
  const allStage = isAllStage(stage);
  const kindStage = Object.fromEntries(kinds.map((k) => [k.id, k.stage]));
  const sceneOuts = [];
  const empty_reports = [];
  let dup = 0, dup_stage = 0, places = 0, form_multi = 0, kindScenes = 0, stageKindScenes = 0;
  const candidates = [];
  const conflicts_by_fact = {};
  const overlaps = {};
  for (const f of files) {
    const { out, d } = side(fs.readFileSync(path.join(promptsDir, f), 'utf8'), kinds, stage);
    if (!d.report || typeof d.report !== 'object' || Array.isArray(d.report) || Object.keys(d.report).length === 0) {
      empty_reports.push(f);
      continue;
    }
    dup += out.dup;
    dup_stage += out.dup_stage;
    places += out.places;
    form_multi += out.form_multi;
    if (out.kinds.length) kindScenes++;
    if (stage != null && out.kinds.some((x) => allStage || String(kindStage[x]) === String(stage))) stageKindScenes++;
    for (const c of out.candidates) candidates.push({ file: f, ...c });
    for (const [fid, cnt] of Object.entries(out.conflicts_by_fact)) conflicts_by_fact[fid] = (conflicts_by_fact[fid] || 0) + cnt;
    for (const ov of out.overlaps) overlaps[ov] = (overlaps[ov] || 0) + 1;
    sceneOuts.push({ file: f, ...out });
  }
  const validScenes = sceneOuts.length;
  const dup_stage_per_scene = validScenes ? +(dup_stage / validScenes).toFixed(4) : 0;
  const dist = distinctSummary(sceneOuts);
  const stageFacts = R ? FACTS.filter((f) => (allStage || String(f.stage) === String(stage)) && R?.conflicts?.[f.id] !== 'zero') : [];
  const stage_fact_hits = Object.fromEntries(stageFacts.map((f) => [f.id, dist.by_fact[f.id]?.places || 0]));
  const stageFactTotal = Object.values(stage_fact_hits).reduce((a, b) => a + b, 0);

  let baselineRule = 'not measured';
  let baselineSummary = null;
  if (baseline != null && typeof baseline === 'object') {
    const bListHash = typeof baseline.list_hash === 'string' && baseline.list_hash.trim() ? baseline.list_hash.trim() : null;
    const bStage = baseline.stage ?? null;
    const bScenes = baseline.scenes ?? null;
    const bDup = baseline.dup_stage;
    const bPerScene = typeof baseline.dup_stage_per_scene === 'number'
      ? baseline.dup_stage_per_scene
      : (typeof bDup === 'number' && typeof bScenes === 'number' && bScenes > 0 ? +(bDup / bScenes).toFixed(4) : null);
    baselineSummary = {
      list_hash: bListHash,
      stage: bStage,
      scenes: bScenes,
      dup_stage: typeof bDup === 'number' ? bDup : null,
      dup_stage_per_scene: bPerScene,
    };
    if (!bListHash) {
      baselineRule = `fail (missing baseline list_hash: current=${LIST_HASH})`;
    } else if (bListHash !== LIST_HASH) {
      baselineRule = `fail (list_hash mismatch: current=${LIST_HASH}, baseline=${bListHash})`;
    } else if (stage == null || bStage == null || String(bStage) !== String(stage)) {
      baselineRule = `fail (stage mismatch: current=${stage ?? 'none'}, baseline=${bStage ?? 'none'})`;
    } else if (typeof bDup !== 'number' || typeof bScenes !== 'number' || bScenes <= 0 || bPerScene == null) {
      baselineRule = 'fail (invalid baseline: requires numeric dup_stage and scenes > 0)';
    } else if (dup_stage_per_scene <= bPerScene) {
      baselineRule = `pass (${dup_stage_per_scene}/scene [${dup_stage}/${validScenes}] <= ${bPerScene}/scene [${bDup}/${bScenes}])`;
    } else {
      baselineRule = `fail (${dup_stage_per_scene}/scene [${dup_stage}/${validScenes}] > ${bPerScene}/scene [${bDup}/${bScenes}])`;
    }
  }

  const rule = {
    scenes: validScenes > 0 ? 'pass' : 'fail (0 scenes)',
    ...(empty_reports.length > 0 ? { empty_reports: `fail (${empty_reports.length} empty report JSON)` } : {}),
    stage: R ? 'pass' : 'no stage',
    ...(R && stageFacts.length > 0 ? { stage_facts: stageFactTotal > 0 ? `pass (${stageFactTotal})` : 'not measured' } : {}),
    b: stageKindScenes === 0 ? 'pass' : `fail (${stageKindScenes})`,
    baseline_a: baselineRule,
    rereads: rereads
      ? ((rereads.anchors?.missing?.length || 0) === 0 && (rereads.render_closure?.places?.length || 0) === 0
        ? 'pass'
        : `fail (missing=${rereads.anchors?.missing?.length || 0}, render_closure=${rereads.render_closure?.places?.length || 0})`)
      : 'not measured',
  };
  const stage7bSingle = (String(stage) === '7b' || allStage)
    ? sceneOuts.reduce((acc, s) => {
      const e = s.stage_7b;
      if (e) for (const k of Object.keys(acc)) acc[k] += e[k] || 0;
      return acc;
    }, { lower_leaks: 0, exec_lower_leaks: 0, life_menu_leaks: 0, replan_noise: 0, why_ended_noise: 0, event_noise: 0 })
    : null;
  if (R?.conflicts) {
    rule.conflicts = Object.fromEntries(Object.entries(R.conflicts).map(([fid, w]) => {
      let cnt = conflicts_by_fact[fid] || 0;
      if (w === 'zero' && stage7bSingle) {
        if (fid === 'obs.lower_leak') cnt = stage7bSingle.lower_leaks;
        else if (fid === 'events.replan_noise') cnt = stage7bSingle.replan_noise;
      }
      return [fid, cnt === 0 ? 'pass (0)' : `fail (${cnt})`];
    }));
  }
  const events8bSingle = String(stage) === '8b'
    ? sceneOuts.reduce((acc, s) => {
      const e = s.events_8b;
      if (e) for (const k of Object.keys(acc)) acc[k] += e[k] || 0;
      return acc;
    }, { obs_allowed: 0, obs_allowed_with_head: 0, obs_total_allowed: 0, blocked: 0, malformed: 0, noise: 0, other_events: 0, preserved_total: 0, total_events: 0 })
    : null;
  if (events8bSingle) {
    rule.events_8b = {
      occurred: events8bSingle.obs_allowed > 0 ? `pass (${events8bSingle.obs_allowed})` : 'not measured',
      noise_zero: events8bSingle.noise === 0
        ? 'pass (0)'
        : `fail (blocked=${events8bSingle.blocked}, head=${events8bSingle.obs_allowed_with_head}, malformed=${events8bSingle.malformed})`,
    };
  }
  const events8cSingle = String(stage) === '8c'
    ? sceneOuts.reduce((acc, s) => {
      const e = s.events_8c;
      if (e) {
        for (const k of Object.keys(acc)) {
          if (k === 'by_tag') {
            for (const [tk, tv] of Object.entries(e.by_tag || {})) acc.by_tag[tk] = (acc.by_tag[tk] || 0) + tv;
          } else {
            acc[k] += e[k] || 0;
          }
        }
      }
      return acc;
    }, { changed_clean: 0, changed_legacy: 0, changed_total: 0, kept_prefix: 0, structured_clean: 0, structured_legacy: 0, structured_total: 0, legacy_lines: 0, legacy_prefix_hits: 0, legacy_phrase_hits: 0, other_events: 0, total_events: 0, by_tag: {} })
    : null;
  if (events8cSingle) {
    rule.events_8c = {
      occurred: events8cSingle.changed_clean > 0
        ? `pass (${events8cSingle.changed_clean})`
        : `fail (unobserved: 0 changed 8c events${events8cSingle.kept_prefix > 0 ? `, kept_prefix=${events8cSingle.kept_prefix}` : ''})`,
      legacy_zero: events8cSingle.legacy_lines === 0
        ? 'pass (0)'
        : `fail (legacy_lines=${events8cSingle.legacy_lines}, prefix=${events8cSingle.legacy_prefix_hits}, phrase=${events8cSingle.legacy_phrase_hits})`,
    };
  }
  const summary = summarizeRule(rule, { scenes: validScenes, allowUnmeasured, allowPerson });
  return {
    list_hash: LIST_HASH,
    stage,
    shape: shapeSummary(sceneOuts.map((x) => x.shape)),
    scenes: validScenes,
    empty_reports,
    dup,
    dup_stage,
    dup_stage_per_scene,
    dup_per_scene: validScenes ? +(dup / validScenes).toFixed(2) : 0,
    places,
    stage_fact_hits,
    ...(events8bSingle ? { events_8b: events8bSingle } : {}),
    ...(events8cSingle ? { events_8c: events8cSingle } : {}),
    ...(String(stage) === '7b' && stage7bSingle ? { stage_7b: stage7bSingle } : {}),
    by_fact: dist.by_fact,
    distinct: { max_distinct: dist.max_distinct, distinct_gt1_total: dist.distinct_gt1_total, distribution: dist.distribution },
    candidates,
    kindScenes,
    stageKindScenes,
    conflicts_by_fact,
    form_multi,
    overlaps,
    size: sizeStats(sceneOuts.map((x) => x.size)),
    rereads,
    baseline: baselineSummary,
    rule,
    failed_rules: summary.failed_rules,
    person_rules: summary.person_rules,
    ok: summary.ok,
  };
}

// scene candidates for the blind judgement (design 3-1 pick-scenes): conflict scenes (a judged kind of the stage in the old
// prompt, gone in the new one) and general scenes (one per trigger)
export function pickScenes(m, triggerOf = {}, kinds = loadKinds()) {
  const ofStage = (k) => m.stage == null || isAllStage(m.stage) || String(kinds.find((x) => x.id === k)?.stage) === String(m.stage);
  const conflict = m.by_scene.map((s) => ({ s, gone: s.old.kinds.filter((k) => ofStage(k) && !s.new.kinds.includes(k)) })).filter((x) => x.gone.length).map((x) => ({ id: x.s.id, kinds: x.gone }));
  const general = {};
  for (const s of m.by_scene) { const t = triggerOf[s.id] || 'x'; if (!general[t] && !conflict.some((c) => c.id === s.id)) general[t] = s.id; }
  return { conflict, general };
}
