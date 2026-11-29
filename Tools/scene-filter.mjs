// scene-filter.mjs — cuts a log to the lines of one test scene (치트모드-전투보완 7, 2026-11-10).
// A scene is marked by the TEST ONLY command /ai mark (or a "mark" line of a command script, AITestScript):
//   [AIPlayerSpike] t=812.4 TEST-ONLY scene begin name=melee-1v1 wall=2026-11-10T21:05:09 tick=123456
//   [AIPlayerSpike] t=839.7 TEST-ONLY scene end name=melee-1v1 wall=2026-11-10T21:05:36 tick=124010 dur=27.3
// The same lines are in the decision log file ("t=812.40 TEST-ONLY scene begin …"). Used by
// Tools/frame-hitch/hitch.mjs and Tools/combat-choice-tally.mjs (--scene <name>).
//
//   sceneLines(text, name) -> { text, scenes, open, lines }
//     text   the lines between each begin and its end mark of that name (the marks themselves left out)
//     scenes how many begin marks of that name were found (the same name may be run several times)
//     open   the last begin has no end mark (the log was cut, or the script stopped): its lines go to the end of the log
//     lines  how many lines were kept
//   node Tools/scene-filter.mjs selftest
import { pathToFileURL } from 'url';

const MARK = /TEST-ONLY scene (begin|end) name=(\S+)/;

export function sceneLines(text, name) {
  const out = [];
  let scenes = 0, inside = false;
  for (const line of text.split(/\r?\n/)) {
    const m = MARK.exec(line);
    if (m && m[2] === name) {
      if (m[1] === 'begin') { scenes++; inside = true; }
      else inside = false;
      continue;
    }
    if (inside) out.push(line);
  }
  return { text: out.join('\n'), scenes, open: inside, lines: out.length };
}

// The names marked in a log, in order of their first begin (for the "no such scene" message).
export function sceneNames(text) {
  const names = [];
  for (const line of text.split(/\r?\n/)) {
    const m = MARK.exec(line);
    if (m && m[1] === 'begin' && !names.includes(m[2])) names.push(m[2]);
  }
  return names;
}

function selftest() {
  const log = [
    '[AIPlayerSpike] t=1.0 @Gemini before',
    '[AIPlayerSpike] t=2.0 TEST-ONLY scene begin name=a wall=2026-11-10T21:05:09 tick=10',
    '[AIPlayerSpike] t=3.0 @Gemini in a 1',
    '[AIPlayerSpike] t=3.5 TEST-ONLY scene begin name=b wall=2026-11-10T21:05:10 tick=20',
    '[AIPlayerSpike] t=4.0 @Gemini in a and b\r',
    '[AIPlayerSpike] t=5.0 TEST-ONLY scene end name=a wall=2026-11-10T21:05:12 tick=30 dur=3.0',
    '[AIPlayerSpike] t=6.0 @Gemini in b only',
    't=7.00 TEST-ONLY scene begin name=a wall=2026-11-10T21:05:20 tick=40',
    't=8.00 @Gemini in a 2',
  ].join('\n');
  const a = sceneLines(log, 'a'), b = sceneLines(log, 'b'), none = sceneLines(log, 'c');
  const ok = a.scenes === 2 && a.open && a.lines === 4 && a.text.includes('in a 1') && a.text.includes('in a and b') && a.text.includes('in a 2') && !a.text.includes('in b only') && !a.text.includes('before')
    && a.text.includes('scene begin name=b') && !a.text.includes('scene begin name=a')
    && b.scenes === 1 && b.open && b.text.includes('in b only') && b.text.includes('in a and b') && !b.text.includes('in a 1')
    && none.scenes === 0 && none.lines === 0 && sceneNames(log).join(',') === 'a,b';
  console.log(ok ? 'SELFTEST OK' : 'SELFTEST FAIL ' + JSON.stringify({ a, b, none }));
  process.exit(ok ? 0 : 1);
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  if (process.argv[2] === 'selftest') selftest();
  else console.log('usage: node Tools/scene-filter.mjs selftest (a module: sceneLines(text, name), sceneNames(text))');
}
