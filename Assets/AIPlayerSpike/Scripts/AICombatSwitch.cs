// AICombatSwitch — 전투 스크립트 1a: the switch files (design 5.1). Called once a second from AITestSwitches.Refresh.
//   AIPlayers/combatscript.off  - 기본 켬 (2026-11-15, 사용자 결정 "기본으로 켬"): the combat script is on unless this file
//                                 exists (read with or without testcmds.on). With the file the
//                                 decision model fights as before and nothing here runs but the SWITCH-FILE line. That line
//                                 is written for the first state read and at every change afterwards (as the gather / craft
//                                 switches): "ON (default; …)" or "OFF (combatscript.off: …)". The game facts tables are
//                                 unpacked (AIGameFacts.Warm, ~65 ms on a background thread) only when it turns on — by
//                                 default at the first refresh. combatscript.on, the switch before 기본 켬, is not read any
//                                 more: a test scene that still puts it in runs as before (on is the default).
//   AIPlayers/combatmeasure.on  - TEST ONLY (honoured only with testcmds.on and the switch on): the measure mode. The
//                                 script takes a fight and the body does one simple thing, picked by the file's first
//                                 line (CombatMeasurePlan): stand | back [seconds] | side [seconds] | swing | once | eat, and door=<seconds>.
//                                 An empty file is "stand". The file is read again when it changes, so the line can be
//                                 changed while the game runs. (A file rather than a test command: the command table is in
//                                 AIBody.cs / AIBody.Commands.cs, which this stage does not touch.)
//                                 "ground" is no body: the hook logs the walk map of where the character stands.
//   AIPlayers/combatwatch.on    - with the switch on: WATCH ONLY. The script takes no fight; the decision model fights as
//                                 before while the enemies' attacks are read and the same COMBAT-MEASURE lines and the
//                                 round line are written — the "off" side of a comparison, counted from the same lines.
//                                 Read with or without testcmds.on.
//   AIPlayers/combatcommit.off  - 2d-1a (design-2d.md 개정 2, 제안 12 정함 2026-11-19: 기본 켬): the charge body (Core/AICombatCommit.cs,
//                                 좌우 회피 against MushroomBrute) is on unless this file exists. With it the safety valve refuses the
//                                 brute as before 2d (the decision model fights it). Read with or without testcmds.on; one SWITCH-FILE
//                                 line for the first state read and at every change.
//   AIPlayers/combatrange.off   - R 몸 (2026-11-23, 전투 전종 설계 3.3 R 앞당김: 기본 켬): the safety valve lets a melee + straight-shot kind
//                                 with one single straight shot an attack (검수 8 I2 — by the extraction's values: CavelingShaman 3051, CavelingHunter 3053, CavelingScholar 3056, GhostScholar 3401, VoidCavelingShaman 3551; CavelingAssassin
//                                 3059 shoots a spread every 0.35 s re-aiming: ⑦c) pass to the script — the fighting body with the shot's side step over it, an oblique
//                                 approach in its cooldown. With the file it is refused as before (⑦c: the decision model fights it; the
//                                 shot is still side-stepped in the flight and the flight tried again). One SWITCH-FILE line as combatcommit.
//   AIPlayers/passby.off        - 기본 켬: the walk past a slower enemy on a destination walk (S/AIApproachRules.cs, Core/AIPassBy.cs).
//                                 With it an enemy that targets this character on a walk is fought as before. One SWITCH-FILE line.
//   AIPlayers/prestrike.off     - 기본 켬: the pre-strike while gathering (S/AIApproachRules.cs, Core/AIPreStrike.cs). With it an
//                                 enemy that has not noticed this character is not fought first. One SWITCH-FILE line.
//   AIPlayers/retreatloop.off   - 기본 켬: the retreat loop (Core/AIRetreatLoop.cs, S/AIApproachRules.cs JudgeLoop). With it the
//                                 step rules' R1 retreats from an enemy that does not target this character however often it
//                                 comes back, as before. One SWITCH-FILE line.
// 1b-2: with the switch on alone (no combatwatch.on) the script TAKES the fight (the fighting body, Core/AICombatBody.cs) when the safety
// valve lets it; a fight it does not take is the decision model's, with the reading and measuring lines.
// mainfile (2026-11-16, 주스레드-파일작업 sweep.md A1): the switch files are looked at in the switch snapshot (AIFileFlags,
// Core/AIFileWatch.cs: the poll thread looks, the main thread reads what it saw; a file put in or taken away is seen at
// most one poll round later). The measure file is read only when its length or write time changed since its last read.
// hitchport (2026-11-23): on the official branch the switch is combatscript.off (기본 켬) and combatcommit.off,
// combatrange.off, combatranged.off were added beside it — all are looked at in the snapshot as well.
using System;
using System.IO;

public static class AICombatSwitch
{
    public static bool Measure;                                   // combatmeasure.on is honoured now
    public static bool Watch;                                     // combatwatch.on: read and measure only, take no fight
    public static bool Commit = true;                             // 2d-1a: no combatcommit.off — the charge body takes MushroomBrute (기본 켬)
    private static bool _commitLogged;
    public static bool Range = true;                              // R 몸: no combatrange.off — the R body takes a melee + straight-shot kind (기본 켬)
    private static bool _rangeLogged;
    public static bool Ranged = true;                             // 원거리 R1: no combatranged.off — the script fights with our straight-shot ranged weapon (기본 켬)
    private static bool _rangedLogged;
    public static bool ManyRanged = true;                         // ⑥r: no combatmanyranged.off — the many body starts with the ranged weapon when there is one (기본 켬); off: in melee (⑥m)
    private static bool _manyLogged;
    public static bool PassBy = true;                             // no passby.off — a slower enemy is walked past on a destination walk (AIApproachRules, 기본 켬)
    private static bool _passLogged;
    public static bool PreStrike = true;                          // no prestrike.off — the pre-strike while gathering (AIApproachRules, 기본 켬)
    private static bool _preLogged;
    public static bool RetreatLoop = true;                        // no retreatloop.off — after 3 low-health retreats because of one enemy the 4th R1 fights it (기본 켬)
    private static bool _loopLogged;
    public static bool Orbit;                                     // 결함 1 실기 비교: combatorbit.on — the ⑥r kite walk is the B1 orbit (기본 끔: the old walk away)
    private static bool _orbitLogged;
    public static CombatMeasurePlan Plan = new CombatMeasurePlan();
    public static int PlanVersion;                                // changes with the file's line (the skill starts its program over)
    private static string _raw;                                   // the measure file's text as last read (null: no file / not honoured)
    private static bool _warmed;
    private static bool _logged;                                  // 기본 켬: the first state read is said once, then every change
    private static AIFileWatch.Stat _rawStat;                     // mainfile: the measure file's length and time at its last read (Exists false: read it again)

    public static void Refresh(string dir, bool test)
    {
        bool on = true;
        try { on = !AIFileFlags.Exists(Path.Combine(dir, "combatscript.off")); } catch { }
        if (on != AITestSwitches.CombatScript || !_logged)
        {
            AITestSwitches.CombatScript = on; _logged = true;
            if (!on) AIApproachRules.ClearAll();   // nothing would end the approach states while the script is off
            AIPlayerSpikeMod.Log($"SWITCH-FILE combat script: {(on ? "ON (default; AIPlayers/combatscript.off turns it off: the script takes a fight against one melee enemy that targets this character: approach, strike in its cooldown, bait, step back from its wind-up; combatwatch.on = watch only)" : "OFF (combatscript.off: the decision model fights as before)")}");
            if (on && !_warmed)
            {
                _warmed = true;
                System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { AIGameFacts.Warm(); } catch { } });
            }
        }
        bool commit = true;
        try { commit = !AIFileFlags.Exists(Path.Combine(dir, "combatcommit.off")); } catch { }
        if (commit != Commit || !_commitLogged)
        {
            Commit = commit; _commitLogged = true;
            AIPlayerSpikeMod.Log($"SWITCH-FILE combat commit: {(commit ? "ON (default; AIPlayers/combatcommit.off turns it off: the combat script takes a MushroomBrute that targets this character 1:1 — side-steps its charge, strikes only in its vulnerable window)" : "OFF (combatcommit.off: MushroomBrute is refused by the safety valve as before 2d — the decision model fights it)")}");
        }
        bool range = true;
        try { range = !AIFileFlags.Exists(Path.Combine(dir, "combatrange.off")); } catch { }
        if (range != Range || !_rangeLogged)
        {
            Range = range; _rangeLogged = true;
            AIPlayerSpikeMod.Log($"SWITCH-FILE combat range: {(range ? "ON (default; AIPlayers/combatrange.off turns it off: the combat script takes a melee + single straight-shot kind 1:1 (CavelingShaman 3051, CavelingHunter 3053, CavelingScholar 3056, GhostScholar 3401, VoidCavelingShaman 3551) — side-steps its shot, closes in obliquely in its cooldown and strikes)" : "OFF (combatrange.off: a straight-shot kind is refused by the safety valve as before — the decision model fights it; the flight still side-steps its shots)")}");
        }
        bool ranged = true;
        try { ranged = !AIFileFlags.Exists(Path.Combine(dir, "combatranged.off")); } catch { }
        if (ranged != Ranged || !_rangedLogged)
        {
            Ranged = ranged; _rangedLogged = true;
            AIPlayerSpikeMod.Log($"SWITCH-FILE combat ranged: {(ranged ? "ON (default; AIPlayers/combatranged.off turns it off: the combat script fights with a straight-shot ranged weapon — a member with no melee weapon shoots a melee kind, a jump kind or a straight shooter from where it stands, and a member with both shoots an enemy it cannot walk to)" : "OFF (combatranged.off: a member with no melee weapon runs away as in P2; the ranged weapon is not used by the script)")}");
        }
        bool many = true;
        try { many = !AIFileFlags.Exists(Path.Combine(dir, "combatmanyranged.off")); } catch { }
        if (many != ManyRanged || !_manyLogged)
        {
            ManyRanged = many; _manyLogged = true;
            AIPlayerSpikeMod.Log($"SWITCH-FILE combat many ranged: {(many ? "ON (default; AIPlayers/combatmanyranged.off turns it off: two or more enemies that target this character, all of kinds a body reads, are fought with a straight-shot ranged weapon when there is one — dodge, walk away and shoot, the melee weapon only when cornered)" : "OFF (combatmanyranged.off: two or more that target this character are fought in melee by the many body, ⑥m)")}");
        }
        bool orbit = false;
        try { orbit = AIFileFlags.Exists(Path.Combine(dir, "combatorbit.on")); } catch { }
        if (orbit != Orbit || !_orbitLogged)
        {
            Orbit = orbit; _orbitLogged = true;
            AIPlayerSpikeMod.Log($"SWITCH-FILE combat orbit: {(orbit ? "ON (combatorbit.on: in a many ranged fight the walk away is the orbit — it picks among 16 ways by the open run, the room at its end and a side bonus tied to the near threats' speed; narrow places walk straight away as before)" : "OFF (default; AIPlayers/combatorbit.on turns it on: in a many ranged fight the walk away is straight away from the threats, the first way open enough)")}");
        }
        bool pass = true;
        try { pass = !AIFileFlags.Exists(Path.Combine(dir, "passby.off")); } catch { }
        if (pass != PassBy || !_passLogged)
        {
            PassBy = pass; _passLogged = true;
            AIPlayerSpikeMod.Log($"SWITCH-FILE pass by: {(pass ? "ON (default; AIPlayers/passby.off turns it off: on a destination walk of the move rules one slower enemy that starts targeting this character is walked past when the rest of the way opens a gap of 10 tiles — else the fight)" : "OFF (passby.off: an enemy that targets this character on a walk is fought as before)")}");
        }
        bool pre = true;
        try { pre = !AIFileFlags.Exists(Path.Combine(dir, "prestrike.off")); } catch { }
        if (pre != PreStrike || !_preLogged)
        {
            PreStrike = pre; _preLogged = true;
            AIPlayerSpikeMod.Log($"SWITCH-FILE pre-strike: {(pre ? "ON (default; AIPlayers/prestrike.off turns it off: while the gather rules are in charge one enemy that can come within 4 tiles, of a kind the script takes, is fought before it targets this character)" : "OFF (prestrike.off: an enemy that has not noticed this character is not fought first, as before)")}");
        }
        bool rloop = true;
        try { rloop = !AIFileFlags.Exists(Path.Combine(dir, "retreatloop.off")); } catch { }
        if (rloop != RetreatLoop || !_loopLogged)
        {
            RetreatLoop = rloop; _loopLogged = true;
            AIPlayerSpikeMod.Log($"SWITCH-FILE retreat loop: {(rloop ? "ON (default; AIPlayers/retreatloop.off turns it off: at low health, after 3 retreats because of one enemy that does not target this character, the 4th R1 fights it instead)" : "OFF (retreatloop.off: R1 retreats from such an enemy however often, as before)")}");
        }
        bool watch = false;
        if (on) { try { watch = AIFileFlags.Exists(Path.Combine(dir, "combatwatch.on")); } catch { } }
        if (watch != Watch)
        {
            Watch = watch;
            AIPlayerSpikeMod.Log($"SWITCH-FILE combat watch: {(watch ? "ON (combatwatch.on: the script takes no fight — the decision model fights, the attacks are read and measured)" : "OFF (the script takes the fights the safety valve lets it)")}");
        }
        string raw = null;
        if (on && test)
        {
            try
            {
                string p = Path.Combine(dir, "combatmeasure.on");
                var st = AIFileFlags.Get(p);
                if (!st.Exists) _rawStat = default;
                else if (_rawStat.Exists && st.Length == _rawStat.Length && st.WriteUtc == _rawStat.WriteUtc) raw = _raw;   // unchanged since its last read
                else { raw = File.ReadAllText(p); if (raw.Length > 200) raw = raw.Substring(0, 200); _rawStat = st; }
            }
            catch { raw = null; _rawStat = default; }
        }
        else _rawStat = default;
        if (raw != _raw)
        {
            _raw = raw; Measure = raw != null; Plan = CombatMeasurePlan.Parse(raw ?? ""); PlanVersion++;
            AIPlayerSpikeMod.Log($"TEST-ONLY combat measure: {(Measure ? $"ON (combatmeasure.on: '{Plan.Text}' — the body only does this instead of fighting)" : "OFF")}");
        }
    }
}
