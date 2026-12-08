// metrics.mjs — structure measures of a built run (prompts/<id>/old.txt, new.txt) and of a single live prompt folder
// (metricsSingle): per side (a) doubled places Σ(n−1), Σn beside, distinct value counts, (b) conflict candidates and scenes
// with a judged conflict kind (conflict-kinds.json), (b2) keys in two forms or more, (b3) overlaps, prompt sizes; per pair
// coverage (an old (fact, key) the new prompt lacks), value net (new − old > 0), and stage-rules.json allow_add recalculation.
// summarizeRule produces ok/failed_rules/person_rules so CLI exit codes reflect rule failures and unmeasured checks.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { FACTS, measure, pair, parsePrompt, splitPromptParts, sameVal, LIST_HASH } from './facts.mjs';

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
export function sizeStats(list) {
  const out = {};
  for (const field of SIZE_FIELDS) {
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
  const out = { dup: 0, dup_stage: 0, places: 0, by_fact: {}, candidates: [], kinds: [], form_multi: 0, overlaps: m.__overlaps, conflicts_by_fact: {} };
  for (const f of FACTS) {
    const ks = m[f.id];
    const dup = ks.reduce((s, k) => s + k.n - 1, 0);
    out.dup += dup; if (stage != null && String(f.stage) === String(stage)) out.dup_stage += dup;
    out.places += ks.reduce((s, k) => s + k.n, 0);
    const distMap = {};
    let maxDist = 0, gt1 = 0;
    for (const k of ks) {
      const dv = k.distinct ?? 0;
      distMap[dv] = (distMap[dv] || 0) + 1;
      if (dv > maxDist) maxDist = dv;
      if (dv > 1) gt1++;
      if (k.forms > 1) out.form_multi++;
      if (k.conflict) { const kind = kindOf(f.id, k, kinds); out.candidates.push({ fact: f.id, key: k.key, kind }); if (kind) out.kinds.push(kind); out.conflicts_by_fact[f.id] = (out.conflicts_by_fact[f.id] || 0) + 1; }
    }
    out.by_fact[f.id] = { keys: ks.length, dup, places: ks.reduce((s, k) => s + k.n, 0), max_distinct: maxDist, distinct_gt1: gt1, distinct_dist: distMap };
  }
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
  const lost = [], net = [], b3By = { old: {}, new: {} }, confBy = { old: {}, new: {} }, chunkDiff = [];
  const R = getStageRule(rules, stage);
  const allowAdd = Array.isArray(R?.allow_add) ? R.allow_add : [];
  const appliedCounts = allowAdd.map(() => 0);
  const allowed = (l) => allowLost.includes(l) || (R?.allow_lost || []).some((p) => l.startsWith(p));
  const kindStage = Object.fromEntries(kinds.map((k) => [k.id, k.stage]));
  const stageFacts = stage != null ? FACTS.filter((f) => String(f.stage) === String(stage)) : [];
  let effectiveNewDupStage = 0;

  for (const id of ids) {
    const o = side(fs.readFileSync(path.join(promptRoot, id, 'old.txt'), 'utf8'), kinds, stage);
    const n = side(fs.readFileSync(path.join(promptRoot, id, 'new.txt'), 'utf8'), kinds, stage);
    const p = pair(o.d, n.d);
    for (const [k, s] of [['old', o.out], ['new', n.out]]) {
      sum[k].dup += s.dup; sum[k].dup_stage += s.dup_stage; sum[k].places += s.places; sum[k].candidates += s.candidates.length; sum[k].b3 += s.overlaps.length;
      if (s.kinds.length) sum[k].kindScenes++;
      if (stage != null && s.kinds.some((x) => String(kindStage[x]) === String(stage))) sum[k].stageKindScenes++;
      if (!exceptB3.includes(id)) for (const x of s.overlaps) b3By[k][x] = (b3By[k][x] || 0) + 1;
      for (const [fid, c] of Object.entries(s.conflicts_by_fact)) confBy[k][fid] = (confBy[k][fid] || 0) + c;
    }
    for (const f of stageFacts) {
      const oldByKey = new Map((o.m[f.id] || []).map((k) => [k.key, k.places]));
      for (const nk of n.m[f.id] || []) {
        effectiveNewDupStage += recomputeEffectiveDup(oldByKey.get(nk.key) || [], nk.places, f.id, allowAdd, appliedCounts);
      }
    }
    const meta = fs.existsSync(path.join(promptRoot, id, 'meta.json')) ? JSON.parse(fs.readFileSync(path.join(promptRoot, id, 'meta.json'), 'utf8')) : null;
    if (meta?.brief_chunks && JSON.stringify(meta.brief_chunks.old) !== JSON.stringify(meta.brief_chunks.new)) chunkDiff.push(id);
    for (const l of p.lost) if (!allowed(l)) lost.push({ scene: id, lost: l });
    for (const x of p.net) if (!closed.includes(`${x.fact}/${x.key}=${x.text}`)) net.push({ scene: id, ...x });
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
  if (R?.conflicts) rule.conflicts = Object.fromEntries(Object.entries(R.conflicts).map(([fid, w]) => [fid, `${judge(w, confBy.old[fid] || 0, confBy.new[fid] || 0)} (${confBy.old[fid] || 0} → ${confBy.new[fid] || 0})`]));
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
  const summary = summarizeRule(rule, { scenes: ids.length, allowUnmeasured, allowPerson });
  return {
    list_hash: LIST_HASH,
    stage,
    scenes: ids.length,
    old: per('old'),
    new: per('new'),
    size: { old: sizeStats(scenes.map((x) => x.old.size)), new: sizeStats(scenes.map((x) => x.new.size)) },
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
    if (stage != null && out.kinds.some((x) => String(kindStage[x]) === String(stage))) stageKindScenes++;
    for (const c of out.candidates) candidates.push({ file: f, ...c });
    for (const [fid, cnt] of Object.entries(out.conflicts_by_fact)) conflicts_by_fact[fid] = (conflicts_by_fact[fid] || 0) + cnt;
    for (const ov of out.overlaps) overlaps[ov] = (overlaps[ov] || 0) + 1;
    sceneOuts.push({ file: f, ...out });
  }
  const validScenes = sceneOuts.length;
  const dup_stage_per_scene = validScenes ? +(dup_stage / validScenes).toFixed(4) : 0;
  const dist = distinctSummary(sceneOuts);
  const stageFacts = R ? FACTS.filter((f) => String(f.stage) === String(stage)) : [];
  const stage_fact_hits = Object.fromEntries(stageFacts.map((f) => [f.id, dist.by_fact[f.id]?.places || 0]));
  const stageFactTotal = Object.values(stage_fact_hits).reduce((a, b) => a + b, 0);

  let baselineRule = 'not measured';
  let baselineSummary = null;
  if (baseline != null && typeof baseline === 'object') {
    const bStage = baseline.stage ?? null;
    const bScenes = baseline.scenes ?? null;
    const bDup = baseline.dup_stage;
    const bPerScene = typeof baseline.dup_stage_per_scene === 'number'
      ? baseline.dup_stage_per_scene
      : (typeof bDup === 'number' && typeof bScenes === 'number' && bScenes > 0 ? +(bDup / bScenes).toFixed(4) : null);
    baselineSummary = {
      stage: bStage,
      scenes: bScenes,
      dup_stage: typeof bDup === 'number' ? bDup : null,
      dup_stage_per_scene: bPerScene,
    };
    if (stage == null || bStage == null || String(bStage) !== String(stage)) {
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
  if (R?.conflicts) {
    rule.conflicts = Object.fromEntries(Object.keys(R.conflicts).map((fid) => {
      const cnt = conflicts_by_fact[fid] || 0;
      return [fid, cnt === 0 ? 'pass (0)' : `fail (${cnt})`];
    }));
  }
  const summary = summarizeRule(rule, { scenes: validScenes, allowUnmeasured, allowPerson });
  return {
    list_hash: LIST_HASH,
    stage,
    scenes: validScenes,
    empty_reports,
    dup,
    dup_stage,
    dup_stage_per_scene,
    dup_per_scene: validScenes ? +(dup / validScenes).toFixed(2) : 0,
    places,
    stage_fact_hits,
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
  const ofStage = (k) => m.stage == null || String(kinds.find((x) => x.id === k)?.stage) === String(m.stage);
  const conflict = m.by_scene.map((s) => ({ s, gone: s.old.kinds.filter((k) => ofStage(k) && !s.new.kinds.includes(k)) })).filter((x) => x.gone.length).map((x) => ({ id: x.s.id, kinds: x.gone }));
  const general = {};
  for (const s of m.by_scene) { const t = triggerOf[s.id] || 'x'; if (!general[t] && !conflict.some((c) => c.id === s.id)) general[t] = s.id; }
  return { conflict, general };
}
