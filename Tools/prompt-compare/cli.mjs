// cli.mjs — the old and the new prompt of the same game moment, compared (design: work/2026-12/2026-12-02-프롬프트구조-0단계-설계.md).
//   pick       --scenes <logs/scenes> --aiplayers <AIPlayers> --kg <graph folder> --out <run> [--only <regex>]
//   trees      --run <run> [--repo <repo>] (--old <commit> | --old-dir <repo root>) (--new <commit> | --new-dir <repo root>) [--mid <commit> | --mid-dir <dir>] [--g f1,f2]
//   check      --run <run> [--tree new|old] [--scenes-run <earlier run>] [--g f1,f2] [--g-list field=<regex>]… [--no-identity]  -> check-<tree>.json,
//              checked-<tree>.json (its record). --g-list: a G field that is a list: lines with a head the regex matches are the stage's,
//              the rest must stay the same lines in order (단계 2: events=^(계획 d+/d+단계 |목표 |계획 재료 부족 예상|재료를 가는 길 없는 상자|호스트 지시 #))
//   build      --run <run>   needs the last checks of tree-new and tree-old held -> prompts/<id>/{old,new}.txt, meta.json (brief_chunks: the varying
//              brief sections of each side)
//              --pair base-1|1-2 [--strip a.b,…]: the step pairs (rebuild.mjs PAIRS) -> prompts-<pair>/; metrics --prompts prompts-<pair>
//              --stage 9b --a <bodies> --b <bodies> --a-rev <commit> --b-rev <commit> [--no-a17]: the no-change gate (rebuild.mjs build9b): the bodies
//              compared as bytes, each kept scene rebuilt by each tree with its own body, briefs / first turns / sys_hashes compared
//              -> prompts-9b/, build-9b.json; exit 1 on any difference, a missing pair or nothing compared
//              --stage 9b2 [--a <bodies> --b <bodies>] [--a-rev <commit> --b-rev <commit>] [--no-identity] [--strict]: per-side rebuild
//              (rebuild.mjs build9b2): supplies each side's report, stock and all side-facts as a pair, rebuilds memory index per side,
//              verifies original out.brief/out.turn first, and separates uncomparable scenes (missing pair, cut mismatch, origin mismatch,
//              report-dependent front/pf) with reasons and counts -> prompts-9b2/, build-9b2.json; exit 1 on stop, 0 compared, or --strict hit
//   wire       --stage 9b --a <bodies> --b <bodies> [--a-rev <commit>] [--b-rev <commit>] [--no-a17] [--out <file>]   the bodies the game sent, paired
//              by report and compared as bytes (firstreport.mjs compareWireDirs; --no-a17 requires exact byte match with no A17 drops); exit 1 on a difference, a missing pair or no pair
//   goalfacts-vs-text --run <run> [--tree new]   per scene with body.goal_facts: the fact lines the tree selects from the goal values
//              against those from the report's words (no goal_facts) -> goalfacts-vs-text.json; exit 1 when a scene differs (each named)
//   metrics    --run <run> [--stage N] [--repo <repo> --base <commit> --head <commit>] [--classified <file>] [--except-b3 id,…] [--closed fact/key=text]… [--allow-unmeasured] [--allow-person] -> metrics.json
//              --prompts-dir <dir> [--stage N] [--repo <dir> --rev <rev>] [--baseline <metrics-single.json>] [--allow-unmeasured] [--allow-person] [--out <file>]
//              (the stage's rules: stage-rules.json; single-run baseline file: metrics-single.json saved in the previous passed live-run result folder of the same stage; generate the initial baseline of a stage with --allow-unmeasured)
//   live-audit --prompts-dir <dir> --plan <plan.jsonl> --stage <N> [--judge <judge.jsonl>] [--player-log <Player.log>] [--lower-log <file>]… [--repo <dir> --rev <rev>] [--baseline <metrics-single.json>] [--require-phrase id]… [--allow-unmeasured] [--allow-person] [--out <json>]
//   misread    --plan <plan.jsonl> --prompts-dir <dir> --run-id <id> [--repeat-threshold 2] [--sample-per-member 5] [--seed <str>] [--out <candidates.json>] [--sample-out <dir>]
//              --summarize --candidates <candidates.json> --judged <judged.json> [--sample-manifest <manifest.json>] [--sample-judged <judged.json>] [--md <out.md>]
//   rereads    (--root <dir> | --repo <repo> --rev <commit>) [--render-closure]   anchors and counts; with --render-closure the rereads.json
//              write anchors inside the functions Render reaches in three calls (stage 1 (e) ①)
//   render-writes (--dir <dir> | --repo <repo> --rev <commit>) [--allow <json>] [--root Class.Fn]… [--root-if Class.Fn]… [--no-strict-allow]
//              state writes and open calls on tainted state across all checked roots (default AIPlanReport.Render); every hit must be in
//              render-writes-allow.json by concrete key (wildcards forbidden; unused allow entries fail when all 7 default roots are checked)
//   effects    --log <Player.log>   the REPORT-EFFECTS lines of a dual-render run, checked (stage 1 4-3 (가)(다)(라)(마)) and each on part's cover (7-1)
//   boundary   --run <dir> --player-log <Player.log> [--out <file>]   consecutive accepted four-zone timeline/recent boundary check (0 pairs = fail)
//   dualcheck  --repo <repo> --base <commit> --head <commit> [--allow C.F,…] [--states a,b]
//   delcheck   --repo <repo> --head <commit> --del <commit>
//   first      --a <bodies> --b <bodies> [--stage 8b|8c|7b|9a|9b] [--g f1,f2] [--g-list field=<regex>]… [--nth k: each member's k-th body] [--twice: one build launched twice] [--out <file>] | first --guide
//   blind-run  (blind-run.mjs; [--cap phase:member=n] after a cap) · blind-pack (blind-pack.mjs; main: [--scenes a,b] [--stage-of id=2,id=3];
//              reask: [--judges n] — a judge more than the main phase had saw nothing and makes a stopped packet possible) · blind-read · blind-fake-judge (blind-read.mjs)
//   tables     the 7-4 threshold tables (judge-math.mjs)
//   seats-check --plan <bridge logs/plan.jsonl> [--judge <judge.jsonl>]   cli claude·codex, via claude·gpt, model not gemini / grok (seatcheck.mjs)
//   fixture    --out <dir> [--from <repo root>] [--db]   made-up scenes (fixture.mjs: a bridge, a fake chat, the scene record on;
//              --db: the database path, memSqlRead on)
// Tests: node --test "Tools/prompt-compare/test/*.test.mjs"   (KG_DATA: the game graph; dotnet builds cs-syntax)
import fs from 'node:fs';
import path from 'node:path';
import { pick, makeTree, saveManifest, manifestOf, writeJson, readJson } from './scene.mjs';
import { check, build, buildPair, build9b, build9b2 } from './rebuild.mjs';
import { metrics, metricsSingle, pickScenes } from './metrics.mjs';
import { readerOf, checkAnchors, counts, audit, newLines, sortNew, coarse, scriptsOf, renderClosure, renderWrites, listAt, DEFAULT_ROOTS, parseAllowList } from './rereads.mjs';
import { effectsCheck } from './effects.mjs';
import { dualcheck, delcheck } from './dualcheck.mjs';
import { compareFirst, compareWireDirs, GUIDE, parseGList } from './firstreport.mjs';
import { seatsOf, realChat, fakeChat, blindRun, parseRuns, parseCaps } from './blind-run.mjs';
import { packMain, packReask } from './blind-pack.mjs';
import { readRun, writeRead, fakeJudge } from './blind-read.mjs';
import { quantile, reproR, pEff } from './judge-math.mjs';
import { makeScenes, makeDbScenes } from './fixture.mjs';
import { seatCheck } from './seatcheck.mjs';
import { checkRunBoundary } from './boundary.mjs';
import { liveAudit } from './live-audit.mjs';
import { extractMisread, summarizeMisread } from './misread.mjs';
import { readConfig } from '../ai-bridge/llm/table.mjs';

const [cmd, ...argv] = process.argv.slice(2);
const opt = (k, d = null) => { const i = argv.indexOf(`--${k}`); return i >= 0 ? argv[i + 1] : d; };
const has = (k) => argv.includes(`--${k}`);
const list = (k) => (opt(k) ? opt(k).split(',').map((x) => x.trim()).filter(Boolean) : null);
const show = (o) => console.log(JSON.stringify(o, null, 1));
const all = (k) => argv.flatMap((x, i) => (x === `--${k}` ? [argv[i + 1]] : []));   // a repeated option
const parseClosed = (vals) => {
  if (!vals || !vals.length) return [];
  if (vals.length > 1) return vals.map((x) => String(x ?? '').trim()).filter(Boolean);
  return String(vals[0] ?? '')
    .split(/,(?=[a-z][a-z0-9_.]*\/[^=]+=)/)
    .map((x) => x.trim())
    .filter(Boolean);
};
const run = opt('run') && path.resolve(opt('run'));

switch (cmd) {
  case 'pick': show(pick({ scenes: path.resolve(opt('scenes')), aiplayers: path.resolve(opt('aiplayers')), kg: opt('kg'), out: path.resolve(opt('out')), only: opt('only') ? new RegExp(opt('only')) : null })); break;
  case 'trees': {
    const repo = path.resolve(opt('repo', '.'));
    const old = makeTree({ dest: path.join(run, 'tree-old'), repo, commit: opt('old'), fromDir: opt('old-dir') && path.resolve(opt('old-dir')) });
    const nw = makeTree({ dest: path.join(run, 'tree-new'), repo, commit: opt('new'), fromDir: opt('new-dir') && path.resolve(opt('new-dir')) });
    const mid = opt('mid') || opt('mid-dir') ? makeTree({ dest: path.join(run, 'tree-mid'), repo, commit: opt('mid'), fromDir: opt('mid-dir') && path.resolve(opt('mid-dir')) }) : null;
    const info = (t) => ({ commit: t.commit, gitTree: t.gitTree, fromDir: t.fromDir });
    saveManifest(run, { trees: { old: info(old), new: info(nw), ...(mid ? { mid: info(mid) } : {}) }, ...(list('g') ? { g: list('g') } : {}) });
    show(manifestOf(run).trees); break;
  }
  case 'check': { const tree = opt('tree', 'new'); const r = await check(run, { tree, g: list('g'), gList: all('g-list').length ? all('g-list') : null, identity: !has('no-identity'), scenesRun: opt('scenes-run') && path.resolve(opt('scenes-run')) }); writeJson(path.join(run, `check-${tree}${opt('scenes-run') ? '-scenes-run' : ''}.json`), r); show({ ...r, rows: (r.rows || []).filter((x) => !x.same || x.left_out || x.dual).slice(0, 20) }); process.exitCode = r.ok ? 0 : 1; break; }
  case 'build': {
    const stage = opt('stage');
    if (stage != null && stage !== '9b' && stage !== '9b2' && stage !== '4zone') { console.error(`build --stage ${stage}: only 9b, 9b2, 4zone`); process.exitCode = 2; break; }
    if (stage === '9b') {
      let r;
      try { r = await build9b(run, { a: opt('a') && path.resolve(opt('a')), b: opt('b') && path.resolve(opt('b')), revA: opt('a-rev'), revB: opt('b-rev'), ...(has('no-a17') ? { drops: [] } : {}) }); }
      catch (e) { show({ ok: false, stage: '9b', error: String(e?.message || e) }); process.exitCode = 1; break; }
      show({ ...r, rows: r.rows.filter((x) => !x.ok) }); process.exitCode = r.ok ? 0 : 1; break;
    }
    if (stage === '9b2' || stage === '4zone') {
      let r;
      try {
        r = await build9b2(run, {
          stage,
          a: opt('a') && path.resolve(opt('a')),
          b: opt('b') && path.resolve(opt('b')),
          revA: opt('a-rev'),
          revB: opt('b-rev'),
          identity: !has('no-identity'),
          strict: has('strict'),
        });
      } catch (e) { show({ ok: false, stage, error: String(e?.message || e) }); process.exitCode = 1; break; }
      show({
        ...r,
        rows: r.rows.map((x) => ({
          id: x.id,
          comparable: x.comparable,
          ...(x.comparable
            ? { same: x.same, brief_same: x.brief_same, turn_same: x.turn_same, index_same: x.index_same, world_facts_v: x.world_facts_v, shape: x.shape }
            : { reason: x.reason, reasons: x.reasons, why: x.why }),
        })),
      });
      process.exitCode = r.ok ? 0 : 1;
      break;
    }
    if (opt('pair')) { const r = await buildPair(run, opt('pair'), { strip: list('strip') || [] }); show(r.map((m) => ({ id: m.id, same: m.same }))); break; }
    const r = await build(run); show(r.map((m) => ({ id: m.id, same: m.same, brief_same: m.brief_same, turn_same: m.turn_same, report_old: m.report_old }))); break; }
  case 'metrics': {
    const rawStage = opt('stage');
    const stageVal = rawStage == null ? null : (/^\d+$/.test(rawStage) ? Number(rawStage) : rawStage);
    const allowUnmeasured = has('allow-unmeasured');
    const allowPerson = has('allow-person');
    if (opt('prompts-dir')) {
      let rereads = null;
      if (opt('repo')) {
        const repo = path.resolve(opt('repo')), rev = opt('rev', 'HEAD');
        const read = readerOf({ repo, rev });
        const anchors = checkAnchors(read);
        const rc = renderClosure(scriptsOf({ repo, rev }));
        rereads = { anchors: { checked: anchors.checked, missing: anchors.missing, absent: anchors.absent }, counts: counts(read), render_closure: { places: rc.places, functions: rc.functions } };
      }
      const baseline = opt('baseline') ? readJson(path.resolve(opt('baseline'))) : null;
      const m = metricsSingle({ promptsDir: path.resolve(opt('prompts-dir')), stage: stageVal, rereads, baseline, allowUnmeasured, allowPerson });
      if (opt('out')) writeJson(path.resolve(opt('out')), m);
      show(m);
      process.exitCode = m.ok ? 0 : 1;
      break;
    }
    let rereads = null;
    if (opt('repo')) {
      const repo = path.resolve(opt('repo')), classified = opt('classified') ? readJson(opt('classified')) : {};
      const lines = newLines({ repo, base: opt('base'), head: opt('head') });
      rereads = { old: counts(readerOf({ repo, rev: opt('base') }), listAt({ repo, rev: opt('base') })), new: counts(readerOf({ repo, rev: opt('head') }), listAt({ repo, rev: opt('head') })),
        sorted: { bridge: sortNew(lines.filter((l) => l.file.endsWith('.mjs')), classified), cs: sortNew(lines.filter((l) => l.file.endsWith('.cs')), classified) } };
    }
    const m = metrics({ run, prompts: opt('prompts', 'prompts'), stage: stageVal, rereads, allowLost: list('allow-lost') || [], closed: parseClosed(all('closed')), exceptB3: list('except-b3') || [], allowUnmeasured, allowPerson });
    const P = opt('prompts', 'prompts');
    const trig = fs.existsSync(path.join(run, P))
      ? Object.fromEntries(fs.readdirSync(path.join(run, P)).map((id) => [id, fs.existsSync(path.join(run, P, id, 'meta.json')) ? readJson(path.join(run, P, id, 'meta.json')).trigger : 'x']))
      : {};
    m.pick_scenes = pickScenes(m, trig);
    writeJson(opt('out') ? path.resolve(opt('out')) : path.join(run, opt('prompts') ? `metrics-${opt('prompts')}.json` : 'metrics.json'), m);
    show({ ...m, by_scene: undefined });
    process.exitCode = m.ok ? 0 : 1;
    break;
  }
  case 'live-audit': {
    const rawStage = opt('stage');
    const stageVal = rawStage == null ? null : (/^\d+$/.test(rawStage) ? Number(rawStage) : rawStage);
    const r = await liveAudit({
      promptsDir: opt('prompts-dir') && path.resolve(opt('prompts-dir')),
      plan: opt('plan') && path.resolve(opt('plan')),
      stage: stageVal,
      judge: opt('judge') && path.resolve(opt('judge')),
      playerLog: opt('player-log') && path.resolve(opt('player-log')),
      lowerLogs: all('lower-log').map((p) => path.resolve(p)),
      repo: opt('repo') && path.resolve(opt('repo')),
      rev: opt('rev', 'HEAD'),
      baseline: opt('baseline') && path.resolve(opt('baseline')),
      allowUnmeasured: has('allow-unmeasured'),
      allowPerson: has('allow-person'),
      requirePhrase: all('require-phrase'),
    });
    if (opt('out')) writeJson(path.resolve(opt('out')), r);
    show(r);
    process.exitCode = r.ok ? 0 : 1;
    break;
  }
  case 'misread': {
    if (has('summarize')) {
      const candidatesData = readJson(path.resolve(opt('candidates')));
      const judgedData = readJson(path.resolve(opt('judged')));
      const manifestPath = opt('sample-manifest')
        ? path.resolve(opt('sample-manifest'))
        : (candidatesData.sample?.out_dir ? path.join(candidatesData.sample.out_dir, 'sample-manifest.json') : null);
      const sampleManifest = manifestPath && fs.existsSync(manifestPath) ? readJson(manifestPath) : null;
      const sampleJudged = opt('sample-judged') ? readJson(path.resolve(opt('sample-judged'))) : null;
      const r = summarizeMisread({
        candidatesData,
        judgedData,
        sampleManifest,
        sampleJudged,
        mdOut: opt('md') ? path.resolve(opt('md')) : null,
      });
      show(r);
      process.exitCode = r.ok ? 0 : 1;
      break;
    }
    const { result } = extractMisread({
      plan: path.resolve(opt('plan')),
      promptsDir: opt('prompts-dir') && path.resolve(opt('prompts-dir')),
      runId: opt('run-id', 'run'),
      seed: opt('seed'),
      repeatThreshold: +opt('repeat-threshold', 2),
      samplePerMember: +opt('sample-per-member', 5),
      out: opt('out') && path.resolve(opt('out')),
      sampleOut: opt('sample-out') && path.resolve(opt('sample-out')),
    });
    show(result);
    process.exitCode = result.ok ? 0 : 1;
    break;
  }
  case 'rereads': {
    const read = opt('root') ? readerOf({ root: path.resolve(opt('root')) }) : readerOf({ repo: path.resolve(opt('repo')), rev: opt('rev') });
    const au = audit(read);
    const a = au.anchors;
    const rc = has('render-closure') ? renderClosure(scriptsOf(opt('root') ? { root: path.resolve(opt('root')) } : { repo: path.resolve(opt('repo')), rev: opt('rev') })) : null;
    show({ anchors: { checked: a.checked, missing: a.missing, absent: a.absent }, revived: au.revived, guards_failed: au.guards_failed, counts: au.counts, ...(opt('root') ? { coarse: coarse(path.resolve(opt('root'))) } : {}), ...(rc ? { render_closure: rc } : {}) });
    process.exitCode = !au.ok || (rc && rc.places.length) ? 1 : 0; break;
  }
  case 'render-writes': {
    // --dir: a folder (the repository root or a tree); else --repo / --rev. --root Class.Fn (repeatable): each root apart, it must
    // be there; --root-if Class.Fn: the same when it is there, else listed absent. None: AIPlanReport.Render. All roots check open
    // calls on tainted receivers, reject wildcard (*), and fail on unused allow entries when all 7 default roots are given unless --no-strict-allow.
    const src = scriptsOf(opt('dir') ? { root: path.resolve(opt('dir')) } : { repo: path.resolve(opt('repo')), rev: opt('rev') });
    const allow = readJson(opt('allow') ? path.resolve(opt('allow')) : new URL('./render-writes-allow.json', import.meta.url));
    const parsedAllow = parseAllowList(allow);
    const must = all('root'), maybe = all('root-if'), roots = must.length || maybe.length ? [...must, ...maybe] : ['AIPlanReport.Render'];
    const strictAllow = !has('no-strict-allow');
    const out = { ok: true, roots: {}, absent: [], wildcard_allow: parsedAllow.wildcard, invalid_allow: parsedAllow.invalid, unused_allow: [] };
    const usedAll = new Set();
    for (const r of roots) {
      if (!src.byType.has(r)) { if (maybe.includes(r) && !must.includes(r)) { out.absent.push(r); continue; } out.ok = false; out.roots[r] = { ok: false, why: 'no such function' }; continue; }
      const x = renderWrites(src, allow, [r], { open: true, strictAllow: false });
      for (const k of x.used_allow || []) usedAll.add(k);
      out.roots[r] = { ...x, unused_allow: undefined }; if (!x.ok) out.ok = false;
    }
    const checkedCount = Object.keys(out.roots).length;
    if (checkedCount === 0) {
      out.ok = false;
      out.error = '0 roots checked';
    }
    const allDefaultRoots = DEFAULT_ROOTS.every((r) => Boolean(out.roots[r]) && src.byType.has(r));
    out.unused_allow = [...parsedAllow.entries.keys()].filter((k) => !usedAll.has(k)).sort();
    if (out.wildcard_allow.length || out.invalid_allow.length) out.ok = false;
    if (strictAllow && allDefaultRoots && out.unused_allow.length) out.ok = false;
    else if (strictAllow && !allDefaultRoots && out.unused_allow.length) out.unused_allow_note = `skipped unused_allow failure (${out.unused_allow.length} unused; pass all ${DEFAULT_ROOTS.length} default roots to enforce)`;
    const notAllowed = Object.values(out.roots).reduce((n, x) => n + (x.not_allowed?.length || 0), 0);
    const openNotClosed = Object.values(out.roots).reduce((n, x) => n + (x.open_not_closed?.length || 0), 0);
    out.summary = `roots ${Object.keys(out.roots).length}/${roots.length}${out.absent.length ? ` (absent: ${out.absent.join(', ')})` : ''}, not allowed ${notAllowed}, open calls not closed ${openNotClosed}, wildcard allow ${out.wildcard_allow.length}, unused allow ${out.unused_allow.length}`;
    show(out); console.log(out.ok ? `RENDER WRITES OK ${out.summary}` : `RENDER WRITES FAIL ${out.summary}`); process.exitCode = out.ok ? 0 : 1; break;
  }
  case 'effects': {
    const r = effectsCheck(fs.readFileSync(path.resolve(opt('log')), 'utf8'));
    show(r); process.exitCode = r.ok ? 0 : 1; break;
  }
  case 'boundary': {
    const r = checkRunBoundary({
      run,
      playerLog: opt('player-log') && path.resolve(opt('player-log')),
    });
    if (opt('out')) writeJson(path.resolve(opt('out')), r);
    show(r);
    process.exitCode = r.ok ? 0 : 1;
    break;
  }
  case 'dualcheck': { const r = dualcheck({ repo: path.resolve(opt('repo')), base: opt('base'), head: opt('head'), allow: list('allow') || [], states: list('states') || [], effects: [...new Set(readJson(new URL('./rereads.json', import.meta.url)).effects.filter((e) => e.how !== 'gone' && e.how !== 'P' && e.row !== 26).map((e) => e.fn))] }); show(r); process.exitCode = r.ok ? 0 : 1; break; }   // first loads (row 26, P): Gather loads them before any old piece reads them
  case 'delcheck': { const r = delcheck({ repo: path.resolve(opt('repo')), head: opt('head'), del: opt('del') }); show(r); process.exitCode = r.ok ? 0 : 1; break; }
  case 'wire': {
    if (opt('stage') !== '9b') { console.error('wire: --stage 9b'); process.exitCode = 2; break; }
    if (!opt('a') || !opt('b')) { console.error('wire: --a <bodies> --b <bodies>'); process.exitCode = 2; break; }
    const r = compareWireDirs(path.resolve(opt('a')), path.resolve(opt('b')), { revA: opt('a-rev'), revB: opt('b-rev'), ...(has('no-a17') ? { drops: [] } : {}) });
    if (opt('out')) writeJson(path.resolve(opt('out')), r);
    show({ ...r, rows: r.rows.filter((x) => !x.ok) }); process.exitCode = r.ok ? 0 : 1; break;
  }
  case 'first': {
    if (has('guide')) { console.log(GUIDE); break; }
    const r = compareFirst(path.resolve(opt('a')), path.resolve(opt('b')), {
      g: list('g') || [],
      twice: has('twice'),
      nth: +opt('nth', 1),
      gList: parseGList(all('g-list')),
      stage: opt('stage'),
      stage8b: has('stage-8b'),
      stage8c: has('stage-8c'),
      stage7b: has('stage-7b'),
      stage9a: has('stage-9a'),
    });
    if (opt('out')) writeJson(path.resolve(opt('out')), r);
    show(r); process.exitCode = r.ok ? 0 : 1; break;
  }
  case 'blind-run': {
    const members = list('members') || ['claude', 'gpt'], phase = opt('phase', 'main');
    const config = opt('config') ? readJson(path.resolve(opt('config'))) : readConfig();
    const seats = seatsOf(config, members);
    const runs = parseRuns(phase === 'reask' ? opt('reask-runs', 'claude=3,gpt=5') : opt('runs', 'claude=2,gpt=8'));
    const caps = parseCaps(opt('cap', ''));
    const buildRecord = opt('build-record') && path.resolve(opt('build-record'));
    const chat = has('fake') ? fakeChat(seats) : await realChat({ seats, timeoutSec: +opt('timeout', 200) });
    let scenes = list('scenes');
    try {
      if (phase === 'reask' && !scenes) {
        const r = readJson(path.join(run, 'read.json'));
        for (const m of members) { const sc = r.asked.filter((a) => a.member === m).map((a) => a.scene); if (sc.length) { const x = await blindRun({ run, phase, scenes: sc, members: [m], runs, chat, seats, fake: has('fake'), caps, buildRecord }); show(x); if (x.missing.length || x.stopped) process.exitCode = 1; } }
        break;
      }
      const x = await blindRun({ run, phase, scenes, members, runs, chat, seats, fake: has('fake'), caps, buildRecord });
      show(x); if (x.missing.length || x.stopped) process.exitCode = 1;
    } catch (e) { show({ ok: false, error: String(e?.message || e) }); process.exitCode = 1; }
    break;
  }
  case 'blind-pack': {
    try {
      const promptsDirOpt = opt('prompts-dir') ? path.resolve(opt('prompts-dir')) : null;
      const r = opt('phase') === 'reask'
        ? packReask({ run, read: readJson(path.resolve(opt('read', path.join(run, 'read.json')))), judges: +opt('judges', 4), promptsDir: promptsDirOpt })
        : packMain({ run, judges: +opt('judges', 4), scenes: list('scenes'), stageOf: opt('stage-of') ? Object.fromEntries(list('stage-of').map((x) => x.split('='))) : null, promptsDir: promptsDirOpt });
      show(r);
    } catch (e) { show({ ok: false, error: String(e?.message || e) }); process.exitCode = 1; }
    break;
  }
  case 'blind-read': { const r = readRun({ run, reasons: opt('reasons') ? readJson(path.resolve(opt('reasons'))) : {} }); writeRead(run, r); show({ result: r.result, asked: r.asked, q4: r.q4, reasons_to_read: r.reasons_to_read.map((x) => `${x.member} ${x.scene}`), models: Object.fromEntries(Object.entries(r.models).map(([m, x]) => [m, { p_eff: x.p_eff, T: x.T, new_bad: x.new_bad, cond1: x.cond1, fisher_p: x.fisher_p, S: x.S, r: x.r, machine: x.machine_repro, q4: x.q4, result: x.result }])) }); break; }
  case 'blind-fake-judge': show(fakeJudge({ run, phase: opt('phase', 'main'), bad: (list('bad') || []).map((x) => { const [scene, member] = x.split(':'); return { scene, member }; }) })); break;
  case 'tables': {
    const rows = [];
    for (const k of [0, 1, 2, 4, 6, 8]) rows.push({ k, gpt8: `${pEff(k, 80).toFixed(3)} → ${quantile(80, pEff(k, 80), 0.975)}`, gpt5: `${pEff(k, 40).toFixed(3)} → ${quantile(50, pEff(k, 40), 0.975)}`, claude: `${pEff(k, 20).toFixed(3)} → ${quantile(20, pEff(k, 20), 0.975)}` });
    const r = (n, p) => [1, 2, 3, 5, 10].map((S) => { const x = reproR(n, p, S); return x === Infinity ? '낼 수 없음' : x; }).join(' / ');
    show({ T: rows, rS: [0.025, 0.05, 0.1, 0.15, 0.2].map((p) => ({ p, gpt_n5: r(5, p), claude_n3: r(3, p) })) }); break;
  }
  case 'seats-check': { const r = seatCheck({ plan: opt('plan') && path.resolve(opt('plan')), judge: opt('judge') && path.resolve(opt('judge')) }); show(r); process.exitCode = r.ok ? 0 : 1; break; }
  case 'fixture': show(has('db') ? await makeDbScenes(path.resolve(opt('out'))) : await makeScenes(path.resolve(opt('out')), { fromDir: opt('from') ? path.resolve(opt('from')) : undefined })); break;
  default: console.log(fs.readFileSync(new URL(import.meta.url), 'utf8').split('\n').filter((l) => l.startsWith('//')).join('\n')); process.exitCode = cmd ? 2 : 0;
}
