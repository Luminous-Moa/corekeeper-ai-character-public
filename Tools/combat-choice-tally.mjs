// 전투 선택지정비 (2026-11-09) 실기 성향 집계: reads a Player.log and tallies the combat mode.
//   node Tools/combat-choice-tally.mjs <Player.log> [--who Gemini] [--scene <name>]   (the log and the options in any order)
//        --scene <name>: only the lines between the test scene marks of that name ("TEST-ONLY scene begin|end
//        name=<name>", /ai mark; Tools/scene-filter.mjs). A combat mode open at the end mark counts no seconds.
//   node Tools/combat-choice-tally.mjs selftest
// Lines read (written by AIBrain.CombatChoices.cs / AIBrain.Loop.cs):
//   [AIPlayerSpike] t=12.3 @Gemini COMBAT MODE #4 enter (watch): <why> ...
//   [AIPlayerSpike] t=19.0 @Gemini COMBAT MODE #4 exit (...): ...
//   [AIPlayerSpike] t=13.1 @Gemini COMBAT-CHOICE #55 cat=치기+이동 kind=fight key=fight:77:back running=attack:77 tell=yes [...]
//   [AIPlayerSpike] t=13.1 @Gemini DECISION #55 RESULT ... latency=0.27s ...
// Output per character: modes (count, seconds), choices per category, with an attack tell up (and how many of those were
// moves), changes of the chosen key per second in the mode, reversals (A→B→A within 1.5 s), wield picks, latency p50.
import fs from 'fs';
import { sceneLines, sceneNames } from './scene-filter.mjs';

// The command line: the log path and --who / --scene in any order (검수 반영 8: "--scene s1 Player.log" read "--scene"
// as the file). error = what is wrong.
export function parseArgs(a) {
  const r = { file: null, who: null, scene: null, error: null };
  for (let i = 0; i < a.length; i++) {
    if (a[i] === '--who' || a[i] === '--scene') {
      const v = a[i + 1];
      if (v === undefined || v.startsWith('--')) { r.error = a[i] + ' needs a name'; return r; }
      r[a[i].slice(2)] = v; i++;
    } else if (a[i].startsWith('--')) { r.error = 'unknown option ' + a[i]; return r; }
    else if (r.file === null) r.file = a[i];
    else { r.error = 'one log file at a time (' + r.file + ', ' + a[i] + ')'; return r; }
  }
  if (r.file === null) r.error = 'no log file';
  return r;
}

export function tally(text, who = null) {
  const re = /t=([0-9.]+) @(\w+) (.*)$/;
  const chars = new Map();
  const C = (w) => { if (!chars.has(w)) chars.set(w, { modes: 0, secs: 0, open: null, cats: {}, exitWhy: {}, tell: 0, tellMoves: 0, choices: [], lat: [], enterWhy: {} }); return chars.get(w); };
  for (const line of text.split(/\r?\n/)) {
    const m = re.exec(line); if (!m) continue;
    const t = parseFloat(m[1]), w = m[2], rest = m[3];
    if (who && w !== who) continue;
    const c = C(w);
    let x;
    if ((x = /^COMBAT MODE #\d+ enter \([^)]*\): (.*?)( —|$)/.exec(rest))) { c.modes++; c.open = t; const why = x[1].replace(/[0-9.]+칸/g, 'N칸').slice(0, 40); c.enterWhy[why] = (c.enterWhy[why] || 0) + 1; }
    else if ((x = /^COMBAT MODE #\d+ exit \([^)]*\):? ?(모두 처치|3초 조용함)?/.exec(rest))) { const why = x[1] || '기타'; c.exitWhy[why] = (c.exitWhy[why] || 0) + 1; if (c.open != null) { c.secs += t - c.open; c.open = null; } }
    else if ((x = /^COMBAT-CHOICE #(\d+) cat=(.+?) kind=(\S+) key=(\S+) running=(\S+) tell=(yes|no)/.exec(rest))) {
      const cat = x[2], kind = x[3], tell = x[6] === 'yes';
      c.cats[cat] = (c.cats[cat] || 0) + 1;
      if (tell) { c.tell++; if (['move', 'fight', 'away', 'retreat'].includes(kind) || cat === '빠져나가기') c.tellMoves++; }
      c.choices.push({ t, key: x[4], cat, kind, running: x[5] });
    }
    else if (c.open != null && (x = /^DECISION #\d+ RESULT .* latency=([0-9.]+)s/.exec(rest))) c.lat.push(parseFloat(x[1]));
  }
  const out = {};
  for (const [w, c] of chars) {
    let changes = 0, reversals = 0;
    const eff = c.choices.map(ch => ch.cat === '이어 가기' ? { ...ch, key: ch.running } : ch);
    for (let i = 1; i < eff.length; i++) {
      if (eff[i].key !== eff[i - 1].key) changes++;
      if (i >= 2 && eff[i].key === eff[i - 2].key && eff[i].key !== eff[i - 1].key && eff[i].t - eff[i - 2].t <= 1.5) reversals++;
    }
    const lat = [...c.lat].sort((a, b) => a - b);
    out[w] = {
      modes: c.modes, seconds: +c.secs.toFixed(1), choices: c.choices.length, categories: c.cats,
      withTell: c.tell, withTellMoves: c.tellMoves,
      changesPerSecond: c.secs > 0 ? +(changes / c.secs).toFixed(2) : 0, changes, reversals,
      wield: c.cats['무기 바꾸기'] || 0, latencyP50: lat.length ? lat[Math.floor(lat.length / 2)] : null, enterWhy: c.enterWhy, exitWhy: c.exitWhy,
    };
  }
  return out;
}

function selftest() {
  const log = [
    '[AIPlayerSpike] t=10.0 @Gemini COMBAT MODE #1 enter (watch): Caveling 4.0칸: 나를 노림 — combat choices only',
    '[AIPlayerSpike] t=10.3 @Gemini COMBAT-CHOICE #1 cat=무기 바꾸기 kind=wield key=wield:inventory:hold:12:3 running=- tell=no',
    '[AIPlayerSpike] t=10.3 @Gemini DECISION #1 RESULT choice=c1 (x) top=[] confidence=0.5 latency=0.27s tokens=1',
    '[AIPlayerSpike] t=10.8 @Gemini COMBAT-CHOICE #2 cat=치기(다가가며/제자리) kind=attack key=attack:77 running=- tell=yes [Caveling 곧 공격]',
    '[AIPlayerSpike] t=11.3 @Gemini COMBAT-CHOICE #3 cat=치기+이동 kind=fight key=fight:77:back running=attack:77 tell=yes [x]',
    '[AIPlayerSpike] t=11.8 @Gemini COMBAT-CHOICE #4 cat=치기(다가가며/제자리) kind=attack key=attack:77 running=fight:77:back tell=no',
    '[AIPlayerSpike] t=12.3 @Gemini COMBAT-CHOICE #5 cat=이어 가기 kind=continue key=attack:77 running=attack:77 tell=no',
    '[AIPlayerSpike] t=16.0 @Gemini COMBAT MODE #1 exit (watch): 모두 처치 — every foe',
  ].join('\n');
  const r = tally(log).Gemini;
  // --scene: only the lines between the marks of that name (치트모드-전투보완 7)
  const marked = log.split('\n');
  marked.splice(3, 0, '[AIPlayerSpike] t=10.5 TEST-ONLY scene begin name=s1 wall=2026-11-10T21:05:09 tick=100');
  marked.splice(6, 0, '[AIPlayerSpike] t=11.5 TEST-ONLY scene end name=s1 wall=2026-11-10T21:05:10 tick=120 dur=1.0');
  const cut = sceneLines(marked.join('\n'), 's1'); const rs = tally(cut.text).Gemini;
  const okScene = cut.scenes === 1 && rs.choices === 2 && rs.withTell === 2 && rs.modes === 0 && rs.wield === 0 && sceneLines(marked.join('\n'), 'nope').scenes === 0;
  if (!okScene) { console.log('SELFTEST FAIL (scene) ' + JSON.stringify(rs)); process.exit(1); }
  // the command line in any order (검수 반영 8)
  const p1 = parseArgs(['--scene', 's1', 'Player.log']), p2 = parseArgs(['Player.log', '--who', 'Gemini', '--scene', 's1']), p3 = parseArgs(['--who', 'Gemini', 'a.log']);
  const okArgs = p1.file === 'Player.log' && p1.scene === 's1' && p1.who === null && !p1.error
    && p2.file === 'Player.log' && p2.who === 'Gemini' && p2.scene === 's1' && !p2.error && p3.file === 'a.log' && p3.who === 'Gemini'
    && parseArgs(['a.log', '--scene']).error && parseArgs(['--scene', 's1']).error && parseArgs(['a.log', 'b.log']).error && parseArgs(['a.log', '--nope']).error;
  if (!okArgs) { console.log('SELFTEST FAIL (args) ' + JSON.stringify([p1, p2, p3])); process.exit(1); }
  const ok = r.modes === 1 && r.seconds === 6 && r.choices === 5 && r.withTell === 2 && r.withTellMoves === 1 && r.wield === 1 && r.reversals === 1 && r.latencyP50 === 0.27 && r.exitWhy["모두 처치"] === 1;
  console.log(ok ? 'SELFTEST OK' : 'SELFTEST FAIL ' + JSON.stringify(r));
  process.exit(ok ? 0 : 1);
}

if (process.argv[1] && process.argv[1].endsWith('combat-choice-tally.mjs')) {
  const a = process.argv.slice(2);
  if (a[0] === 'selftest') selftest();
  else if (!a[0]) { console.error('usage: node Tools/combat-choice-tally.mjs <Player.log> [--who Name] [--scene <name>] | selftest'); process.exit(2); }
  else {
    const arg = parseArgs(a);
    if (arg.error) { console.error(arg.error + '; usage: node Tools/combat-choice-tally.mjs <Player.log> [--who Name] [--scene <name>] | selftest'); process.exit(2); }
    let text = fs.readFileSync(arg.file, 'utf8');
    if (arg.scene) {
      const name = arg.scene;
      const cut = sceneLines(text, name);
      if (!cut.scenes) { console.error(`no scene '${name}' in this log (marked scenes: ${sceneNames(text).join(', ') || 'none'})`); process.exit(1); }
      console.error(`scene '${name}': ${cut.scenes} marked interval(s), ${cut.lines} lines${cut.open ? ', the last one has no end mark' : ''}`);
      text = cut.text;
    }
    console.log(JSON.stringify(tally(text, arg.who), null, 2));
  }
}
