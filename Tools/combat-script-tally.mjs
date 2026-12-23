// 전투 스크립트 2c-p (2026-11-15; design-2c.md 개정 3 11.3): the count lines every measure and live run of 2c (and 2d) reports
// apart, whatever the scene is about — read from Player.log.
//   node Tools/combat-script-tally.mjs <Player.log> [--who Gemini] [--scene <name>]
//   node Tools/combat-script-tally.mjs selftest
// Lines read (AIBrain.CombatScript.cs, AICombatRules.cs, AICombatScriptSkill*.cs):
//   COMBAT-SCRIPT round fight=#N … downed=0|1 … holds= retakes= heldAtEnd= answers= stuckAnswers= cat= downByBoss=0|1 downBy=<kind>
//   COMBAT-SCRIPT engage … rule=<r> call=leave acted=1 (taken to run away)       a health leave at the engage point acted
//   COMBAT-SCRIPT retreat … rule=<r> call=leave acted=1                          … at the escape point
//   COMBAT-SCRIPT flee start … health=1 / flee end … outcome=<o>                 the health flights and how they ended
//   COMBAT-SCRIPT engage … rule=cannot-flee call=fight / retreat … rule=cannot-flee call=stay / cannotflee … fights on
//   COMBAT-SCRIPT fleerest …                                                      the health flight's rest
//   rule=unavoidable                                                              (reference) the unavoidable leave
//   2c-p: COMBAT-SCRIPT safetyheld / retake / answer … branch=<b> answer=<a>
// 2d-1a (2026-11-19, design-2d.md 4.9): the charge body's counts — the brute rounds it took (cat=⑦a-charge taken=1: charges after
// the take, those that hit, swings in / out of the window, forced side steps, relocations), the charge go / relocate lines, and
// a rest punish beyond 3 tiles (제안 6: must be 0).
// The rows (11.3): downed by MushroomBrute / by a boss (downByBoss=1) / others by kind; the health leave acted (engage,
// escape), of it ran away vs 'cannot flee → fought on'; fleerest; unavoidable. A round line without downBy= (before 2c-p)
// counts its down as "unread".
// review-2cp 중-2 / 하: an engage health leave the health flight's rest stopped (its fleerest line follows for the same fight)
// did not act — it is taken off the engage count; a flight's end is a health flight's only when its start said health=1.
// In the rest the escape point writes no health leave line (AICombatRules.Escape), so the escape count holds as it is.
// Note: engage rule=cannot-flee is written whenever 'cannot flee' is latched, health leave or not (11.3's own definition).
// P1a (2026-11-22, 전투 전종 설계 개정 2 3.5.1-8 · 6.3): the leave of a fight the script did not hold — COMBAT-SCRIPT leave-held …
// → take src=<held|released|escaped> body=<b> (and its bossflee line); the round line's leaveHeld= fleeRetry= bossFlee=;
// the flight's retreat to the retreat point (flee retreat / flee retreat none).
// R 몸 (2026-11-23, 전투 전종 설계 3.3 R · 6.3 'dodge kind='): the straight shot's side step — COMBAT-SCRIPT dodge kind=range go … (a walk started:
// start=early|shot|locked, forced=) and dodge kind=range end … body=<fight|hold|retry|flee> moved=0|1 forced= hit=0|1 (once per shot at me);
// the round line's rangeShots= rangeHits= rangeDodges= rangeForced=.
import fs from 'fs';
import { pathToFileURL } from 'url';
import { sceneLines } from './scene-filter.mjs';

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

const HEALTH_RULES = new Set(['one-hit-down', 'unavoidable']);

export function tally(text, who = null) {
  const re = /t=([0-9.]+) @(\w+) (COMBAT-SCRIPT .*)$/;
  const chars = new Map();
  const C = (w) => {
    if (!chars.has(w)) chars.set(w, { rounds: 0, downed: 0, downBy: {}, downBrute: 0, downBoss: 0, engageLeave: 0, retreatLeave: 0, leaveByRule: {}, fleeHealth: 0, fleeEnd: {}, fled: 0,
      cannotFleeEngage: 0, cannotFleeRetreat: 0, cannotFleeFlight: 0, fleerest: 0, reentries: 0, unavoidable: 0, held: 0, retake: 0, answers: {}, roundHolds: 0, roundRetakes: 0, heldAtEnd: 0,
      fleeEndOther: {}, engageRested: 0, _engageAt: new Map(), _healthFlight: new Set(),
      leaveHeldTake: 0, leaveHeldBy: {}, leaveHeldBody: {}, bossFleeLines: 0, roundLeaveHeld: 0, roundFleeAgain: 0, roundFleeRetry: 0, roundBossFlee: 0, retreat: 0, retreatNone: 0, eatWait: 0,
      commitRounds: 0, chargesAfterTake: 0, chargeHits: 0, punishSwings: 0, offWindowSwings: 0, forced: 0, relocations: 0, commitKilled: 0, chargeGo: 0, chargeGoForced: 0, relocateStart: 0, relocateArrived: 0, relocateNone: 0, relocateRetry: 0, restPunishFar: 0,
      rangeGo: 0, rangeGoEarly: 0, rangeGoBack: 0, rangeHitGaps: [], rangeGoForced: 0, rangeShots: 0, rangeMoved: 0, rangeHit: 0, rangeHitMoved: 0, rangeForced: 0, rangeByBody: {}, rangeHitByBody: {}, roundRangeShots: 0, roundRangeHits: 0,
      myShots: 0, myShotsShut: 0, myFates: {}, myStopRules: 0, wieldTo: {}, rangedTakes: 0, roundShots: 0, roundShotHits: 0,
      manyTakes: 0, manyShifts: {}, manyModes: {}, manyDodges: 0, manyDodgeForced: 0, manySwitch: {}, manyEnds: 0, manyEndHits: 0, manyEndShots: 0, manyEndCornered: 0, manyEndFlips: 0, manyEndSecs: 0, manyStay: 0, manyLeave: 0, manyOneHit: [], manyWalk: {}, manyWay: {} });
    return chars.get(w);
  };
  for (const line of text.split(/\r?\n/)) {
    const m = re.exec(line); if (!m) continue;
    const w = m[2], s = m[3];
    const fight = (/ fight=#(\d+)/.exec(s) || [])[1];
    if (who && w !== who) continue;
    const c = C(w); let x;
    if (/rule=unavoidable\b/.test(s) && /^COMBAT-SCRIPT (engage|retreat) /.test(s)) c.unavoidable++;
    if (s.startsWith('COMBAT-SCRIPT leave-held ')) {   // P1a: the leave of a fight the script did not hold
      if (/ wait=eat\b/.test(s)) c.eatWait++;
      else if (/ → take /.test(s)) {
        c.leaveHeldTake++;
        const src = (x = / src=(\w+)/.exec(s)) ? x[1] : '?'; c.leaveHeldBy[src] = (c.leaveHeldBy[src] || 0) + 1;
        const body = (x = / body=(\w+)/.exec(s)) ? x[1] : '?'; c.leaveHeldBody[body] = (c.leaveHeldBody[body] || 0) + 1;
      }
    }
    if (s.startsWith('COMBAT-SCRIPT bossflee ')) c.bossFleeLines++;
    if (s.startsWith('COMBAT-SCRIPT dodge kind=range go ')) { c.rangeGo++; if (/ start=early\b/.test(s)) c.rangeGoEarly++; if (/ start=back\b/.test(s)) c.rangeGoBack++; if (/ forced=1\b/.test(s)) c.rangeGoForced++; }   // R 몸
    else if (s.startsWith('COMBAT-SCRIPT dodge kind=range end ')) {
      c.rangeShots++;
      const body = (x = / body=(\w+)/.exec(s)) ? x[1] : '?'; const hit = / hit=1\b/.test(s), moved = / moved=1\b/.test(s);
      c.rangeByBody[body] = (c.rangeByBody[body] || 0) + 1;
      if (moved) c.rangeMoved++; if (/ forced=1\b/.test(s)) c.rangeForced++;
      if (hit && (x = / hitGap=([0-9.]+)/.exec(s))) c.rangeHitGaps.push(+x[1]);   // 실기 8e42de5a 결함 2: my gap to the line at the hit
      if (hit) { c.rangeHit++; if (moved) c.rangeHitMoved++; c.rangeHitByBody[body] = (c.rangeHitByBody[body] || 0) + 1; }
    }
    // 원거리 R1: our own shots (shot / shot end fate= / wield to= / the round's shots= shotHits=)
    // ⑥r 여러 마리 원거리 (2026-11-26, design 3.1판 3.11): take / shift / state / dodge / switch / end
    if (s.startsWith('COMBAT-SCRIPT many take ')) c.manyTakes++;
    else if ((x = /^COMBAT-SCRIPT many engage fight=#\d+ (stay|leave) worst=(\S*) oneHit=(-?\d+)/.exec(s))) { if (x[1] === 'stay') c.manyStay++; else c.manyLeave++; c.manyOneHit.push(x[2] + ':' + x[3]); }   // 결함 3: the take's one hit (stay / leave)
    else if (s.startsWith('COMBAT-SCRIPT many shift ')) { const k = (x = / from=(\S+) to=(\S+)/.exec(s)) ? x[1] + '>' + x[2] : '?'; c.manyShifts[k] = (c.manyShifts[k] || 0) + 1; }
    else if (s.startsWith('COMBAT-SCRIPT many dodge ')) { if (/ again=1\b/.test(s)) continue; c.manyDodges++; if (/ forced=1/.test(s)) c.manyDodgeForced++; }
    else if (s.startsWith('COMBAT-SCRIPT many switch ')) { const k = (x = / to=(\w+) why=([\w:-]+)/.exec(s)) ? x[1] + ':' + x[2].split(':')[0] : '?'; c.manySwitch[k] = (c.manySwitch[k] || 0) + 1; }
    else if (s.startsWith('COMBAT-SCRIPT many end ')) { c.manyEnds++; const g = (n) => (x = new RegExp(' ' + n + '=([0-9.]+)').exec(s)) ? +x[1] : 0; c.manyEndHits += g('hitsTaken'); c.manyEndShots += g('shots'); c.manyEndCornered += g('cornered'); c.manyEndFlips += g('modeFlips'); c.manyEndSecs += g('secs'); const wk = (x = / walk=(\w+)/.exec(s)) ? x[1] : '-'; const w = c.manyWalk[wk] || (c.manyWalk[wk] = { n: 0, hits: 0, shots: 0, secs: 0, flips: 0, cornered: 0 }); w.n++; w.hits += g('hitsTaken'); w.shots += g('shots'); w.secs += g('secs'); w.flips += g('modeFlips'); w.cornered += g('cornered'); }   // 검수 4 사소 3: the end lines by walk (C / orbit / mixed)
    else if (s.startsWith('COMBAT-SCRIPT many fight=')) {
      const k = (x = / mode=(\w+)/.exec(s)) ? x[1] : '?'; c.manyModes[k] = (c.manyModes[k] || 0) + 1;
      // 검수 4 사소 3: the kite walks' way kinds (only kite lines name this frame's way; others say last:… or -)
      if (k === 'kite' && (x = / way=([a-z]+)/.exec(s))) c.manyWay[x[1]] = (c.manyWay[x[1]] || 0) + 1;
    }
    if (s.startsWith('COMBAT-SCRIPT shot end ')) { if ((x = / fate=(\S+)/.exec(s))) { const f = x[1]; c.myFates[f] = (c.myFates[f] || 0) + 1; if (/ stopRule=/.test(s)) c.myStopRules++; } }
    else if (s.startsWith('COMBAT-SCRIPT shot ')) { c.myShots++; if (/ line=shut/.test(s)) c.myShotsShut++; }
    if (s.startsWith('COMBAT-SCRIPT wield ')) { const t = (x = / to=(\w+) why=([\w:-]+)/.exec(s)) ? x[1] + ':' + x[2].split(':')[0] : '?'; c.wieldTo[t] = (c.wieldTo[t] || 0) + 1; if (/ to=ranged why=(rangedOnly|unreachable)\b/.test(s)) c.rangedTakes++; }
    if (s.startsWith('COMBAT-SCRIPT round ') && (x = / shots=(\d+) shotHits=(\d+)/.exec(s))) { c.roundShots += +x[1]; c.roundShotHits += +x[2]; }
    if (s.startsWith('COMBAT-SCRIPT flee retreat none ')) c.retreatNone++;
    else if (s.startsWith('COMBAT-SCRIPT flee retreat ')) c.retreat++;
    if (s.startsWith('COMBAT-SCRIPT round ')) {
      c.rounds++;
      if (/ fled=1\b/.test(s)) c.fled++;
      if ((x = / holds=(\d+) retakes=(\d+) heldAtEnd=(\d)/.exec(s))) { c.roundHolds += +x[1]; c.roundRetakes += +x[2]; c.heldAtEnd += +x[3]; }
      if ((x = / rangeShots=(\d+) rangeHits=(\d+)/.exec(s))) { c.roundRangeShots += +x[1]; c.roundRangeHits += +x[2]; }   // R 몸
      if ((x = / leaveHeld=(\d+)(?: fleeAgain=(\d+))? fleeRetry=(\d+) bossFlee=(\d+)/.exec(s))) { c.roundLeaveHeld += +x[1]; if (x[2]) c.roundFleeAgain += +x[2]; c.roundFleeRetry += +x[3]; c.roundBossFlee += +x[4]; }   // P1a
      // 2d-1a (design-2d.md 4.9): the charge body's counts of a round it took against the brute
      if (/ cat=⑦a-charge\b/.test(s) && / taken=1\b/.test(s) && (x = / chargesAfterTake=(\d+|-) chargeHits=(\d+) punishSwings=(\d+) offWindowSwings=(\d+) forced=(\d+) relocations=(\d+)/.exec(s))) {
        c.commitRounds++; c.chargesAfterTake += x[1] === '-' ? 0 : +x[1]; c.chargeHits += +x[2]; c.punishSwings += +x[3]; c.offWindowSwings += +x[4]; c.forced += +x[5]; c.relocations += +x[6];
        if (/ killed=1\b/.test(s)) c.commitKilled++;
      }
      if (/ downed=1\b/.test(s)) {
        c.downed++;
        const by = (x = / downBy=(\S+)/.exec(s)) ? x[1] : 'unread';
        const boss = / downByBoss=1\b/.test(s);
        c.downBy[by] = (c.downBy[by] || 0) + 1;
        if (by === 'MushroomBrute') c.downBrute++;
        if (boss) c.downBoss++;
      }
    }
    else if (s.startsWith('COMBAT-SCRIPT charge go ')) { c.chargeGo++; if (/ forced=1\b/.test(s)) c.chargeGoForced++; }
    else if (s.startsWith('COMBAT-SCRIPT relocate ')) { if (/ start /.test(s)) c.relocateStart++; else if (/ arrived /.test(s)) c.relocateArrived++; else if (/ none /.test(s)) c.relocateNone++; else if (/ retry /.test(s)) c.relocateRetry++; }
    // review-2d1a 꼭-2: the rest's 3 tiles are where the walk to the window STARTED (startDist=), not where it ended; a window struck on a
    // relocation has no rest cap (review A1: relocating=1 is not counted)
    else if (s.startsWith('COMBAT-SCRIPT punish ') && / mode=rest\b/.test(s) && !/ relocating=1\b/.test(s)) { const sd = / startDist=([0-9.]+)/.exec(s); if (sd && +sd[1] > 3.0) c.restPunishFar++; }
    else if ((x = /^COMBAT-SCRIPT engage .* rule=(\S+) call=(leave|fight)( acted=1 \(taken to run away\))?/.exec(s))) {
      if (x[2] === 'leave' && x[3] && HEALTH_RULES.has(x[1])) { c.engageLeave++; c.leaveByRule['engage:' + x[1]] = (c.leaveByRule['engage:' + x[1]] || 0) + 1; if (fight) c._engageAt.set(fight, x[1]); }
      if (x[1] === 'cannot-flee' && x[2] === 'fight' && / cannotFlee=1\b/.test(s)) c.cannotFleeEngage++;
    }
    else if ((x = /^COMBAT-SCRIPT retreat .* rule=(\S+) call=(leave|stay)( acted=1)?/.exec(s))) {
      if (x[2] === 'leave' && x[3] && HEALTH_RULES.has(x[1])) { c.retreatLeave++; c.leaveByRule['retreat:' + x[1]] = (c.leaveByRule['retreat:' + x[1]] || 0) + 1; }
      if (x[1] === 'cannot-flee' && x[2] === 'stay') c.cannotFleeRetreat++;
    }
    else if (/^COMBAT-SCRIPT flee start .* health=1\b/.test(s)) { c.fleeHealth++; if (fight) c._healthFlight.add(fight); }
    else if (/^COMBAT-SCRIPT flee start /.test(s)) { if (fight) c._healthFlight.delete(fight); }
    else if ((x = /^COMBAT-SCRIPT flee end .*outcome=(\S+)/.exec(s))) { const to = fight && c._healthFlight.has(fight) ? c.fleeEnd : c.fleeEndOther; to[x[1]] = (to[x[1]] || 0) + 1; }
    else if (/^COMBAT-SCRIPT cannotflee .* a health leave: fights on/.test(s)) c.cannotFleeFlight++;
    else if (s.startsWith('COMBAT-SCRIPT reentry ')) c.reentries++;
    else if (s.startsWith('COMBAT-SCRIPT fleerest ')) {
      c.fleerest++;
      const r = fight && c._engageAt.get(fight);
      if (r) { c.engageLeave--; c.leaveByRule['engage:' + r]--; c.engageRested++; c._engageAt.delete(fight); }
    }
    else if (s.startsWith('COMBAT-SCRIPT safetyheld ')) c.held++;
    else if (s.startsWith('COMBAT-SCRIPT retake ')) c.retake++;
    else if ((x = /^COMBAT-SCRIPT answer .*branch=(\S+)(?: answer=(\S+))?/.exec(s))) { const k = x[1] + (x[2] ? ':' + x[2] : ''); c.answers[k] = (c.answers[k] || 0) + 1; }
  }
  for (const c of chars.values()) { delete c._engageAt; delete c._healthFlight; for (const k of Object.keys(c.leaveByRule)) if (!c.leaveByRule[k]) delete c.leaveByRule[k]; }
  return Object.fromEntries(chars);
}

export function report(t) {
  const out = [];
  for (const [w, c] of Object.entries(t)) {
    const others = Object.entries(c.downBy).filter(([k]) => k !== 'MushroomBrute').map(([k, n]) => `${k} ${n}`).join(', ') || '-';
    out.push(`@${w}: rounds ${c.rounds}`);
    out.push(`  downed by MushroomBrute ${c.downBrute} · by a boss ${c.downBoss} · others [${others}] (downed ${c.downed})`);
    out.push(`  health leave acted: engage ${c.engageLeave} · escape ${c.retreatLeave} [${Object.entries(c.leaveByRule).map(([k, n]) => `${k} ${n}`).join(', ')}] (engage leaves the rest stopped, not counted: ${c.engageRested})`);
    out.push(`    ran away: health flights ${c.fleeHealth} (ends [${Object.entries(c.fleeEnd).map(([k, n]) => `${k} ${n}`).join(', ')}], rounds fled=1 ${c.fled})`);
    out.push(`    cannot flee → fought on: engage ${c.cannotFleeEngage} · escape ${c.cannotFleeRetreat} · during the flight ${c.cannotFleeFlight}`);
    out.push(`  reentries ${c.reentries}${c.fleerest ? ` · fleerest ${c.fleerest}` : ''} · (reference) unavoidable ${c.unavoidable} · other (non-health) flights' ends [${Object.entries(c.fleeEndOther).map(([k, n]) => `${k} ${n}`).join(', ')}]`);
    out.push(`  2c-p: safety holds ${c.held} (round holds ${c.roundHolds}, held at the end ${c.heldAtEnd}) · retakes ${c.retake} (round ${c.roundRetakes}) · answers [${Object.entries(c.answers).map(([k, n]) => `${k} ${n}`).join(', ')}]`);
    out.push(`  P1a: leave-held takes ${c.leaveHeldTake} [by ${Object.entries(c.leaveHeldBy).map(([k, n]) => `${k} ${n}`).join(', ') || '-'}; body ${Object.entries(c.leaveHeldBody).map(([k, n]) => `${k} ${n}`).join(', ') || '-'}] (eat waits ${c.eatWait}) · round leaveHeld ${c.roundLeaveHeld}${c.roundFleeAgain ? ` fleeAgain ${c.roundFleeAgain}` : ''} fleeRetry ${c.roundFleeRetry} bossFlee ${c.roundBossFlee} (bossflee lines ${c.bossFleeLines}) · retreat ${c.retreat} (none ${c.retreatNone})`);
    if (c.rangeShots || c.rangeGo || c.roundRangeShots || c.roundRangeHits) {
      const kv = (o) => Object.entries(o).map(([k, n]) => `${k} ${n}`).join(', ') || '-';
      out.push(`  R: shots at me ${c.rangeShots}, hit ${c.rangeHit} (${c.rangeShots ? (100 * c.rangeHit / c.rangeShots).toFixed(0) : '-'} %) · stepped out ${c.rangeMoved} (hit anyway ${c.rangeHitMoved}; forced ${c.rangeForced}) · by body [${kv(c.rangeByBody)}] hits by body [${kv(c.rangeHitByBody)}] · go lines ${c.rangeGo} (early ${c.rangeGoEarly}, back ${c.rangeGoBack}, forced ${c.rangeGoForced}) · hit gaps [${c.rangeHitGaps.join(', ') || '-'}] · round rangeShots ${c.roundRangeShots} rangeHits ${c.roundRangeHits}`);
    }
    if (c.myShots || c.rangedTakes || c.roundShots) {
      const kv = (o) => Object.entries(o).map(([k, n]) => `${k} ${n}`).join(', ') || '-';
      out.push(`  R1: ranged takes ${c.rangedTakes} · my shots ${c.myShots} (line shut ${c.myShotsShut}) · fates [${kv(c.myFates)}] · stop rules ${c.myStopRules} · wields [${kv(c.wieldTo)}] · round shots ${c.roundShots} hits ${c.roundShotHits}`);
    }
    if (c.manyTakes || c.manyEnds || Object.keys(c.manyShifts).length) {
      const kv = (o) => Object.entries(o).map(([k, n]) => `${k} ${n}`).join(', ') || '-';
      out.push(`  ⑥r: takes ${c.manyTakes} · shifts [${kv(c.manyShifts)}] · stretches ${c.manyEnds} (${c.manyEndSecs.toFixed(0)} s, shots ${c.manyEndShots}, hits taken ${c.manyEndHits}, cornered ${c.manyEndCornered}, mode flips ${c.manyEndFlips} = ${(c.manyEndSecs > 0 ? c.manyEndFlips / c.manyEndSecs : 0).toFixed(2)}/s by the end lines' modeFlips) · engage stay ${c.manyStay} / leave ${c.manyLeave} [oneHit ${c.manyOneHit.join(' ')}] · dodges ${c.manyDodges} (forced ${c.manyDodgeForced}) · switches [${kv(c.manySwitch)}] · state lines [${kv(c.manyModes)}]`);
      const wl = Object.entries(c.manyWalk).map(([k, w]) => `${k} ${w.n} (${w.secs.toFixed(0)} s, shots ${w.shots}, hits taken ${w.hits}, cornered ${w.cornered}, flips ${(w.secs > 0 ? w.flips / w.secs : 0).toFixed(2)}/s)`).join(' · ');
      if (wl) out.push(`  ⑥r by walk: ${wl} · kite ways [${kv(c.manyWay)}]`);   // 검수 4 사소 3: combatorbit.on off / on side by side
    }
    if (c.commitRounds || c.chargeGo) {
      const sw = c.punishSwings + c.offWindowSwings;
      out.push(`  2d-1a: brute rounds taken ${c.commitRounds} (killed ${c.commitKilled}) · charges after the take ${c.chargesAfterTake}, hit ${c.chargeHits} (${c.chargesAfterTake ? (100 * c.chargeHits / c.chargesAfterTake).toFixed(0) : '-'} %) · swings in the window ${c.punishSwings}/${sw} (${sw ? (100 * c.punishSwings / sw).toFixed(0) : '-'} %) · side steps ${c.chargeGo} (forced ${c.chargeGoForced}; round forced ${c.forced}) · relocate start ${c.relocateStart} arrived ${c.relocateArrived} none ${c.relocateNone} retry ${c.relocateRetry} (round ${c.relocations}) · rest punish beyond 3 tiles ${c.restPunishFar}`);
    }
  }
  return out.join('\n');
}

function selftest() {
  const L = (t, s) => `[AIPlayerSpike] t=${t} @Gemini ${s}`;
  const log = [
    L(1, 'TEST-ONLY scene begin name=cs-x wall=1 tick=1'),
    L(2, "COMBAT-SCRIPT engage fight=#1 e=5 Caveling rule=one-hit-down call=leave acted=1 (taken to run away) cannotFlee=0 why='x'"),
    L(3, "COMBAT-SCRIPT flee start fight=#1 planned=1 why='x' health=1 route=a"),
    L(4, "COMBAT-SCRIPT flee end fight=#1 outcome=Escaped why='y' after 3.0s"),
    L(5, "COMBAT-SCRIPT retreat fight=#2 e=6 rule=one-hit-down call=leave acted=1 why='z'"),
    L(6, "COMBAT-SCRIPT retreat fight=#2 e=6 rule=cannot-flee call=stay why='z'"),
    L(7, "COMBAT-SCRIPT engage fight=#3 e=7 Caveling rule=cannot-flee call=fight cannotFlee=1 why='q'"),
    L(8, "COMBAT-SCRIPT cannotflee fight=#3 why='①' leave='x' — a health leave: fights on (held 15s)"),
    L(8.5, "COMBAT-SCRIPT engage fight=#4 e=5 Caveling rule=one-hit-down call=leave acted=1 (taken to run away) cannotFlee=0 why='r'"),
    L(8.9, 'COMBAT-SCRIPT reentry fight=#4 e=5 3.0s after escaping from it (re-entries 1)'),
    L(9, 'COMBAT-SCRIPT fleerest fight=#4 e=5 3.0s after'),
    L(9.1, "COMBAT-SCRIPT flee start fight=#12 planned=1 why='진척 없음' health=0 route=a"),
    L(9.2, "COMBAT-SCRIPT flee end fight=#12 outcome=Escaped why='y' after 3.0s"),
    L(10, "COMBAT-SCRIPT engage fight=#5 e=8 Caveling rule=unavoidable call=leave acted=1 (taken to run away) why='u'"),
    L(11, "COMBAT-SCRIPT safetyheld fight=#6 why='안 맡음 — 2' cat=⑥many"),
    L(12, "COMBAT-SCRIPT retake fight=#6 why='x' heldFor=2.0s retakes=1"),
    L(13, "COMBAT-SCRIPT answer fight=#7 branch=stuck answer=flee why='x'"),
    L(14, 'COMBAT-SCRIPT round fight=#1 mode=fight how=Released taken=1 downed=0 fled=1 holds=0 retakes=0 heldAtEnd=0 answers=0 stuckAnswers=0 cat=①melee downByBoss=0 downBy=-'),
    L(15, 'COMBAT-SCRIPT round fight=#8 mode=fight how=Down taken=1 downed=1 fled=0 holds=1 retakes=1 heldAtEnd=0 answers=0 stuckAnswers=0 cat=①melee downByBoss=0 downBy=MushroomBrute'),
    L(16, 'COMBAT-SCRIPT round fight=#9 mode=fight how=notTaken taken=0 downed=1 fled=0 holds=1 retakes=0 heldAtEnd=1 answers=0 stuckAnswers=0 cat=⑧a-slimeBoss downByBoss=1 downBy=SlimeBoss'),
    L(17, 'COMBAT-SCRIPT round fight=#10 mode=fight how=Down taken=1 downed=1 fled=0'),
    L(18, 'TEST-ONLY scene end name=cs-x wall=2 tick=2'),
    L(19, 'COMBAT-SCRIPT round fight=#11 mode=fight how=Down taken=1 downed=1 downByBoss=0 downBy=Caveling'),
    L(20, "COMBAT-SCRIPT charge go fight=#20 e=9 #3 distAtGo=4.10 pick=+90 free=2.00 pred=miss1.6/wall3.0 forced=0 forcedInFight=0"),
    L(21, "COMBAT-SCRIPT charge go fight=#20 e=9 #4 distAtGo=3.10 pick=-90 free=0.50 pred=hit@0.40 forced=1 forcedInFight=1"),
    L(22, "COMBAT-SCRIPT relocate fight=#20 e=9 start why='forced 2' to=(1,2) steps=3"),
    L(22.5, "COMBAT-SCRIPT relocate fight=#20 e=9 retry why='걷는 칸 지도 10걸음 안에 열린 자리 없음(야수 1.5칸 안 칸 2개 뺌)' foeDist=0.40 relocations=0 forcedInFight=2 — searched again every 0.25s while its charge gap lasts (at most 24; its end said once)"),
    L(23, "COMBAT-SCRIPT relocate fight=#20 e=9 arrived to=(1,2) sideRoom=2.00"),
    L(24, "COMBAT-SCRIPT punish fight=#20 e=9 #4 arriveVulnLeft=2.10 swings=4 dmg=[] endBy=cap startDist=3.40 closeDist=1.20 mode=rest relocating=0 foeHp=0"),
    L(24.1, "COMBAT-SCRIPT punish fight=#20 e=9 #5 arriveVulnLeft=2.10 swings=4 dmg=[] endBy=cap startDist=2.40 closeDist=4.20 mode=rest relocating=0 foeHp=0"),
    L(24.2, "COMBAT-SCRIPT punish fight=#20 e=9 #6 arriveVulnLeft=2.10 swings=4 dmg=[] endBy=cap startDist=5.40 closeDist=1.20 mode=rest relocating=1 foeHp=0"),
    L(25, 'COMBAT-SCRIPT round fight=#20 mode=fight how=ModeEnded taken=1 killed=1 downed=0 fled=0 holds=0 retakes=0 heldAtEnd=0 answers=0 stuckAnswers=0 cat=⑦a-charge charges=5 chargesAfterTake=4 chargeHits=1 punishSwings=6 offWindowSwings=0 forced=1 relocations=1 downByBoss=0 downBy=-'),
    L(26, "COMBAT-SCRIPT leave-held fight=#21 src=held why='x' worst=Shaman → take body=flee cat=⑦c-other light=[]"),
    L(26.1, "COMBAT-SCRIPT leave-held fight=#22 wait=eat held 0.10s — the running eat finishes first (3.5.1-5)"),
    L(26.2, "COMBAT-SCRIPT leave-held fight=#22 src=released why='x' → take body=fleeRetry cat=⑦c-other light=[]"),
    L(26.3, "COMBAT-SCRIPT bossflee fight=#23 e=4 Boss — reported upward"),
    L(26.4, "COMBAT-SCRIPT flee retreat fight=#24 e=4 to=core (1,2) way=9 tiles"),
    L(26.5, "COMBAT-SCRIPT flee retreat none fight=#25 why='x'"),
    L(26.6, 'COMBAT-SCRIPT dodge kind=range go fight=#30 e=4 CavelingShaman #1 body=fight start=early pick=side+ forced=0 dist=3.10 gap=0.00 need=1.10 impactIn=-1.00 windupLeft=0.09 locked=0 walk=5.70 hp=300'),
    L(26.7, 'COMBAT-SCRIPT dodge kind=range end fight=#30 e=4 #1 body=fight moved=1 start=early pick=side+ forced=0 gap0=0.30 gap=1.30 hit=0 drop=0 hp=300 (shots 1, hits 0)'),
    L(26.8, 'COMBAT-SCRIPT dodge kind=range go fight=#30 e=4 CavelingShaman #2 body=flee start=shot pick=side- forced=1 dist=4.10 gap=0.10 need=1.10 impactIn=0.20 windupLeft=-1.00 locked=0 walk=5.70 hp=300'),
    L(26.9, 'COMBAT-SCRIPT dodge kind=range end fight=#30 e=4 #2 body=flee moved=1 start=shot pick=side- forced=1 gap0=0.10 gap=0.70 hit=1 drop=76 hitGap=0.62 hitAt=0.31 earliest=0.20 me=(1.00,2.00) proj=(1.20,2.10) projBy=rec projDir=(-1.00,0.00) projSpeed=13.0/12.8 lineDev=0.02 gapNow=0.10 projAge=0.02 hp=224 (shots 2, hits 1)'),
    L(26.95, 'COMBAT-SCRIPT dodge kind=range end fight=#30 e=4 #3 body=flee moved=0 start=- pick=- forced=0 gap0=2.10 gap=2.20 hit=0 drop=0 hp=224 (shots 3, hits 1)'),
    L(28, 'COMBAT-SCRIPT wield fight=#40 to=ranged why=rangedOnly slot0:WoodBow melee=- cat=②rangedOnly reach=- line open=1 wide=1 d=8.0'),
    L(28.1, 'COMBAT-SCRIPT shot fight=#40 n=1 e=5 d=8.00 line=wide dur=256 gate=-0.400 lead=1.300 next=1.30(approach) foePhase=0 hp=163 foeHp=510'),
    L(28.4, 'COMBAT-SCRIPT shot end fight=#40 n=1 fate=hit d=8.00 flight=0.55s found=1 dmg=40 (shots 1, hits 1)'),
    L(28.8, 'COMBAT-SCRIPT shot fight=#40 n=2 e=5 d=6.00 line=shut:wall dur=255 gate=-0.400 lead=1.000 next=1.00(approach) foePhase=0 hp=163 foeHp=470'),
    L(29.2, 'COMBAT-SCRIPT shot end fight=#40 n=2 fate=stopped d=6.00 flight=0.20s found=1 stop=(3,0) dmg=0 stopRule=learned (3,0) (shots 2, hits 1)'),
    L(29.3, 'COMBAT-SCRIPT shot end fight=#40 n=2 stop=(9,9) left out — off the shot\'s line from (0.0,0.0) to the target'),
    L(29.5, 'COMBAT-SCRIPT wield fight=#40 to=melee why=durability:5 slot0->slot1 wields=1'),
    L(27, 'COMBAT-SCRIPT round fight=#21 mode=fight how=fightEnded taken=1 downed=0 fled=0 holds=0 retakes=0 heldAtEnd=0 answers=0 stuckAnswers=0 leaveHeld=1 fleeRetry=1 bossFlee=0 cat=⑦c-other downByBoss=0 downBy=-'),
    // ⑥r 여러 마리 원거리 (2026-11-26)
    L(40, "COMBAT-SCRIPT many take fight=#50 foes=3 kinds=melee:1,jump:2,charge:0,shooter:0,unknown:0 weapon=slot2:WoodBow melee=slot0 why='x' (⑥r)"),
    L(40, "COMBAT-SCRIPT many engage fight=#50 stay worst=Caveling oneHit=83 hitsICanTake=3"),
    L(40.2, "COMBAT-SCRIPT many engage fight=#51 leave worst= oneHit=0 hitsICanTake=1 sumHitsToKill=3 flee=1"),
    L(40.5, 'COMBAT-SCRIPT many fight=#50 mode=kite target=e7:SlimeBlob near=1 fast=0 shot=go dist=3.20 band=-0.10 run=3.0 foes=3 hp=90 bestRun=3.0 me=(1.0,2.0) nearE=(3.0,2.0) way=orbit:45'),
    L(41, 'COMBAT-SCRIPT many dodge fight=#50 by=e7:jump pick=prefer forced=1 others=2 dir=(1.00,0.00) again=0'),
    L(41.2, 'COMBAT-SCRIPT many dodge fight=#50 by=e7:jump pick=45! forced=1 others=2 dir=(0.71,0.71) again=1'),
    L(42, 'COMBAT-SCRIPT many switch fight=#50 to=melee why=many-corner run=1.2 backs=0 near=2 (⑥r 3.6)'),
    L(43, 'COMBAT-SCRIPT many shift fight=#50 from=⑥r-manyRanged to=⑦b-jump mine=1 shifts=1 weapon=melee (⑥r design 2.3)'),
    L(43, 'COMBAT-SCRIPT many end fight=#50 why=shift:⑦b-jump foesMax=3 shots=12 hitsTaken=1 cornered=1 switches=1 shifts=1 forcedDodges=1 dodges=3 dodgeShare=0.20 modeFlips=4 damage=300 secs=3.0 walk=orbit'),
  ].join('\n');
  const all = tally(log).Gemini, sc = tally(sceneLines(log, 'cs-x').text).Gemini;
  const ok = [
    all.manyTakes === 1 && all.manyModes.kite === 1 && all.manyDodges === 1 && all.manyDodgeForced === 1 && all.manySwitch['melee:many-corner'] === 1 && all.manyShifts['⑥r-manyRanged>⑦b-jump'] === 1
      && all.manyEnds === 1 && all.manyStay === 1 && all.manyOneHit[0] === 'Caveling:83' && report(tally(log)).includes('1.33/s') && all.manyEndShots === 12 && all.manyEndHits === 1 && report(tally(log)).includes('⑥r: takes 1')
      && all.manyLeave === 1 && all.manyOneHit[1] === ':0' && all.manyWalk.orbit && all.manyWalk.orbit.n === 1 && all.manyWay.orbit === 1 && report(tally(log)).includes('⑥r by walk: orbit 1'),
    all.leaveHeldTake === 2 && all.leaveHeldBy.held === 1 && all.leaveHeldBy.released === 1 && all.leaveHeldBody.flee === 1 && all.leaveHeldBody.fleeRetry === 1 && all.eatWait === 1 && all.bossFleeLines === 1 && all.retreat === 1 && all.retreatNone === 1
      && all.roundLeaveHeld === 1 && all.roundFleeAgain === 0 && all.roundFleeRetry === 1 && all.roundBossFlee === 0 && report(tally(log)).includes('P1a: leave-held takes 2'),
    all.rangeHitGaps.length === 1 && all.rangeHitGaps[0] === 0.62 && all.rangeGo === 2 && all.rangeGoEarly === 1 && all.rangeGoForced === 1 && all.rangeShots === 3 && all.rangeMoved === 2 && all.rangeHit === 1 && all.rangeHitMoved === 1 && all.rangeForced === 1 && all.rangeByBody.flee === 2 && all.rangeByBody.fight === 1 && all.rangeHitByBody.flee === 1
      && (() => { const t = tally(L(1, 'COMBAT-SCRIPT round fight=#30 mode=fight how=fightEnded taken=1 downed=0 fled=0 holds=0 retakes=0 heldAtEnd=0 answers=0 stuckAnswers=0 leaveHeld=0 fleeAgain=0 fleeRetry=0 bossFlee=0 cat=⑦r-range rangeShots=3 rangeHits=1 rangeDodges=2 rangeForced=1 downByBoss=0 downBy=-')); const r = t.Gemini; return r.roundRangeShots === 3 && r.roundRangeHits === 1 && r.rounds === 1 && report(t).includes('round rangeShots 3 rangeHits 1'); })() && report(tally(log)).includes('R: shots at me 3, hit 1 (33 %) · stepped out 2 (hit anyway 1; forced 1)'),
    all.rounds === 7 && all.downed === 4 && all.downBrute === 1 && all.downBoss === 1 && all.downBy.SlimeBoss === 1 && all.downBy.unread === 1 && all.downBy.Caveling === 1,
    all.engageLeave === 2 && all.engageRested === 1 && all.leaveByRule['engage:one-hit-down'] === 1 && all.retreatLeave === 1 && all.leaveByRule['engage:unavoidable'] === 1 && all.fleeHealth === 1 && all.fleeEnd.Escaped === 1 && all.fleeEndOther.Escaped === 1 && all.fled === 1,
    all.cannotFleeEngage === 1 && all.cannotFleeRetreat === 1 && all.cannotFleeFlight === 1 && all.fleerest === 1 && all.reentries === 1 && all.unavoidable === 1,
    all.held === 1 && all.retake === 1 && all.answers['stuck:flee'] === 1 && all.roundHolds === 2 && all.roundRetakes === 1 && all.heldAtEnd === 1,
    sc.rounds === 4 && sc.downed === 3 && !sc.downBy.Caveling,
    report(tally(log)).includes('downed by MushroomBrute 1 · by a boss 1'),
    parseArgs(['--scene', 'cs-x', 'a.log']).file === 'a.log' && parseArgs(['a.log', '--who', 'Gemini', '--scene', 'cs-x']).who === 'Gemini'
      && parseArgs(['--who', 'Gemini', 'a.log']).file === 'a.log' && parseArgs(['a.log', '--scene']).error && parseArgs(['--scene', 'cs-x']).error
      && parseArgs(['a.log', 'b.log']).error && !!parseArgs(['a.log', '--nope']).error,
    all.rangedTakes === 1 && all.myShots === 2 && all.myShotsShut === 1 && all.myFates.hit === 1 && all.myFates.stopped === 1 && !all.myFates['?'] && all.myStopRules === 1 && all.wieldTo['ranged:rangedOnly'] === 1 && all.wieldTo['melee:durability'] === 1 && report(tally(log)).includes('R1: ranged takes 1 · my shots 2 (line shut 1)'),
    (() => {
      const bossLog = '[AIPlayerSpike] t=1 @BossOnly COMBAT-SCRIPT round fight=#60 mode=fight how=ModeEnded taken=1 killed=1 downed=0 fled=0 holds=0 retakes=0 heldAtEnd=0 answers=0 stuckAnswers=0 cat=⑧boss mode=ranged:boss rangedWeapon=slot1 shots=7 shotHits=0 downByBoss=0 downBy=-';
      const bt = tally(bossLog);
      const b = bt.BossOnly;
      const br = report(bt);
      return b.myShots === 0 && b.rangedTakes === 0 && b.roundShots === 7 && br.includes('R1: ranged takes 0 · my shots 0') && br.includes('round shots 7 hits 0');
    })(),
    all.commitRounds === 1 && all.commitKilled === 1 && all.chargesAfterTake === 4 && all.chargeHits === 1 && all.punishSwings === 6 && all.forced === 1 && all.relocations === 1
      && all.chargeGo === 2 && all.chargeGoForced === 1 && all.relocateStart === 1 && all.relocateArrived === 1 && all.relocateNone === 0 && all.relocateRetry === 1 && all.restPunishFar === 1 && report(tally(log)).includes('2d-1a: brute rounds taken 1 (killed 1) · charges after the take 4, hit 1 (25 %)') && report(tally(log)).includes('none 0 retry 1 (round 1)'),
  ];
  const bad = ok.map((v, i) => v ? null : i).filter((v) => v !== null);
  if (bad.length) { console.log('SELFTEST FAILED: checks ' + bad.join(',')); process.exit(1); }
  console.log(`COMBAT-SCRIPT TALLY SELFTEST OK (${ok.length})`);
}

if (import.meta.url === pathToFileURL(process.argv[1] || '').href) {
  const a = process.argv.slice(2);
  if (a[0] === 'selftest') selftest();
  else {
    const r = parseArgs(a);
    if (r.error) { console.log('usage: node Tools/combat-script-tally.mjs <Player.log> [--who Gemini] [--scene <name>] | selftest (' + r.error + ')'); process.exit(2); }
    let text = fs.readFileSync(r.file, 'utf8');
    if (r.scene) { const f = sceneLines(text, r.scene); text = f.text; console.log(`scene ${r.scene}: ${f.scenes} run(s)${f.open ? ' (the last has no end mark)' : ''}`); }
    console.log(report(tally(text, r.who)));
  }
}
