// Combat mode lifetime, member inventory, candidate preparation and usage journal.
using System;
using System.IO;

public static class CombatModeTests
{
    static string Src(string f) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));

    public static void Run()
    {
        // ---- the mode's step
        bool on = false; float last = -99f;
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 0f) == CombatModeEvent.None && !on, "CM1. no threat, no hit: no mode");
        Program.Check(AICombatMode.Step(ref on, ref last, true, false, 1f) == CombatModeEvent.Entered && on, "CM1. a combat threat enters the mode");
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 2.5f) == CombatModeEvent.Running && on, "CM1. threat gone 1.5 s: the mode holds");
        Program.Check(AICombatMode.Step(ref on, ref last, false, true, 3.9f) == CombatModeEvent.Running && on, "CM1. a hit keeps it");
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 6.8f) == CombatModeEvent.Running && on, "CM1. 2.9 s after the hit: still on");
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 6.95f) == CombatModeEvent.Exited && !on, "CM1. 3 s without threat or hit: the mode ends");
        on = false; last = -99f;
        Program.Check(AICombatMode.Step(ref on, ref last, false, true, 10f) == CombatModeEvent.Entered, "CM1. the self-defence step (5 args) still enters on a hit (no-goal episode, unchanged)");
        on = false; last = -99f;
        Program.Check(AICombatMode.Step(ref on, ref last, false, true, 10f, false) == CombatModeEvent.None && !on, "CM1 (고칠 것 3). the combat mode does not enter on a hit with no combat threat (poison, fire, behind a wall)");
        Program.Check(AICombatMode.Step(ref on, ref last, true, true, 10.2f, false) == CombatModeEvent.Entered && AICombatMode.Step(ref on, ref last, false, true, 12.0f, false) == CombatModeEvent.Running,
            "CM1 (고칠 것 3). a combat threat enters it; a hit keeps it on");

        // ---- agreement 4: every foe seen dead, no other threat, no hit → ends at once; otherwise the 3 s rule
        on = false; last = -99f;
        AICombatMode.Step(ref on, ref last, true, false, 20f, false);
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 20.5f, true) == CombatModeEvent.ExitedAllKilled && !on, "CM4. all foes killed, no threat, no hit: ends at once (no 3 s)");
        on = false; last = -99f; AICombatMode.Step(ref on, ref last, true, false, 30f, false);
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 30.5f, false) == CombatModeEvent.Running && on, "CM4. a foe gone off / out of view / behind a wall (not seen dead): the 3 s rule holds");
        Program.Check(AICombatMode.Step(ref on, ref last, true, false, 30.7f, true) == CombatModeEvent.Running && on, "CM4. foes dead but another threat now: stays");
        Program.Check(AICombatMode.Step(ref on, ref last, false, true, 30.9f, true) == CombatModeEvent.Running && on, "CM4. foes dead but hit just now: stays");
        Program.Check(AICombatMode.Step(ref on, ref last, false, false, 31.2f, true) == CombatModeEvent.ExitedAllKilled, "CM4. then the last foe's death with no threat and no hit ends it");
        Program.Check(AICombatMode.AllKilled(2, 2) && !AICombatMode.AllKilled(2, 1) && !AICombatMode.AllKilled(0, 0), "CM4. all killed = every recorded foe dead (no foe recorded is not 'all killed')");
        bool off = false; float l2 = -99f;
        Program.Check(AICombatMode.Step(ref off, ref l2, false, false, 40f, true) == CombatModeEvent.None && !off, "CM4. outside the mode the kill rule does nothing");

        string loop = Src("AIBrain.Loop.cs"), motion = Src("AIBrain.Loop.Motion.cs"), build = Src("AIBrain.Loop.Build.cs");
        string cc = Src("AIBrain.CombatChoices.cs"), cand = Src("AIBrain.Candidates.cs"), invSrc = Src("AIInventory.cs");
        string actions = Src("AIActions.cs"), combat = Src("AICombat.cs"), sense = Src("AICombatSense.cs");
        Program.Check(invSrc.Contains("private static Hand WeaponHand() => S.combatOn ? (S.combatWeapon ?? S.weapon) : S.weapon;")
            && invSrc.Contains("var h = forMining ? S.mining : WeaponHand(); if (h == null) return false;")
            && invSrc.Contains("if (info != null && AIHandCapabilities.IsWeapon(type)) { if (S.combatOn) S.combatWeapon = h; else S.weapon = h; }")
            && cc.Contains("AIInventory.SetCombat(s.On);") && cc.Contains("AIInventory.SetCombat(false);"),
            "CMW13. the combat-chosen weapon is read only in the combat mode");
        Program.Check(build.Contains("b.ItemsSteps()") && build.Contains("b.FollowSteps()")
            && build.Contains("b.ExploreSteps()") && build.Contains("AIGathering.AddCandidates(server, player, o, candidates);"),
            "CMW14. non-combat candidate stages remain connected");
        string prep = Src("AIBrain.Preparation.cs");
        Program.Check(!Src("AIExpedition.cs").Contains("ReleaseHold(") && !Src("AIExpedition.cs").Contains("s.Hold")
            && cand.Contains("if (DirectRoute(candidate.key) || candidate.kind == \"gather_group\" || candidate.entity != Entity.Null) continue;")
            && prep.Contains("job.PrewarmTargets = PrewarmFor(false)?.Stable;") && prep.Contains("var m = PrewarmFor(true);"),
            "CMW14f. entity-carrying breaks are skipped from cataloguing, no list hold, route prewarming survives");

        {
            string tmp = Path.Combine(Path.GetTempPath(), "cm-latest-writer-" + Guid.NewGuid().ToString("N") + ".json");
            var lw = new AILatestWriter();
            for (int i = 0; i < 200; i++) lw.Post(tmp, "v" + i);
            lw.Flush();
            System.Threading.Thread.Sleep(50); lw.Flush();
            string got = File.Exists(tmp) ? File.ReadAllText(tmp) : "";
            Program.Check(got == "v199" && lw.Writes <= 200 && Src("AIDecisionsApi.cs").Contains("UsageWriter.Post(Path.Combine(Dir, \"decisions-usage.json\")") && !Src("AIDecisionsApi.cs").Contains("File.WriteAllText(Path.Combine(Dir, \"decisions-usage.json\")")
                && Src("AIPlayerSpikeMod.cs").Contains("AIDecisionsApi.FlushUsage();"),
                $"LW (7-실기2분석 A1). usage writes leave the main thread; the newest wins, nothing older lands after it, shutdown flushes (got '{got}', writes {lw.Writes})");
            try { File.Delete(tmp); } catch { }
            // 재확인 5 R11: a failing write (a directory where the file should be) is reported on the caller's thread at the
            // next Post, never on the worker; the worker is released, so a later write to a good path still lands
            string badDir = Path.Combine(Path.GetTempPath(), "cm-latest-writer-dir-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(badDir);
            int mainId = System.Threading.Thread.CurrentThread.ManagedThreadId, errThread = -1, errs = 0;
            var lw2 = new AILatestWriter(e => { errs++; errThread = System.Threading.Thread.CurrentThread.ManagedThreadId; });
            lw2.Post(badDir, "x");
            for (int i = 0; i < 100 && (lw2.Running || lw2.Failures == 0); i++) System.Threading.Thread.Sleep(10);
            bool releasedAfterFail = !lw2.Running && lw2.Failures == 1 && errs == 0;
            string good = Path.Combine(Path.GetTempPath(), "cm-latest-writer-ok-" + Guid.NewGuid().ToString("N") + ".json");
            lw2.Post(good, "after");
            lw2.Flush();
            Program.Check(releasedAfterFail && errs == 1 && errThread == mainId && File.Exists(good) && File.ReadAllText(good) == "after",
                $"LW2 (재확인 5 R11). a write failure: no callback on the worker, the worker released, the error reported on the caller's thread at the next Post, and the next write lands (released {releasedAfterFail}, errs {errs}, thread {(errThread == mainId ? "caller" : errThread.ToString())})");
            try { File.Delete(good); Directory.Delete(badDir); } catch { }
        }

        Program.Check(loop.Contains("_inCombat = AICombatChoices.Observe(server, AIEdge.ObserveAnyThreat(server, player, o.enemies, Settings().combatRange) || CombatScriptRangedOpenAny(now), now, \"watch\");")
            && loop.Contains("_inCombat = AICombatChoices.Observe(server, threats.Count > 0 || CombatScriptRangedOpenAny(now), now, \"idle watch\");")
            && motion.Contains("SelfDefenceEnd(server, player, now, \"위협 없음\", \"자기 방어 끝: 위협 없음\", ") && motion.Contains("AICombatChoices.End(modeWhy);"), "CMW1. every threat watch goes through the combat mode; self-defence end closes it too");
        int az = build.IndexOf("candidates = AvoidZones(server, player, candidates);", StringComparison.Ordinal),
            ef = build.IndexOf("AIFieldChoices.ExitsFirst(candidates", StringComparison.Ordinal);
        Program.Check(az > 0 && ef > az, "CMW2. avoid-zone filtering precedes exit ordering and tails");
        Program.Check(!loop.Contains("AIChestMode") && invSrc.Contains("if (_move != null && AIInventory.Errand(_move.mode)) AIInventory.CloseChest();"), "CMW3. no chest open mode; an interrupted chest errand closes its chest");
        Program.Check(cand.Contains("closeFight = CloseFight(o) && !AICombatChoices.On"),
            "CMW4. no close-fight wrapping in combat mode");
        Program.Check(cc.Contains("COMBAT MODE #{s.N} enter") && cc.Contains("COMBAT MODE #{s.N} exit"),
            "CMW6. combat mode logs enter and exit with reasons");
        Program.Check(cc.Contains("AITargetEnd.How(em, f, 0, out _) == SkillEnd.Killed") && cc.Contains("AIEdge.ThreatEntitiesSince(now - 0.6f, s.Foes)")
            && cc.Contains("exit ({where}): 모두 처치") && cc.Contains("exit ({where}): 3초 조용함") && motion.Contains("float sdQuiet = _sd && AICombatChoices.AllKilledAt >= _sdStart"),
            "CMW8a. combat mode state machine exit wiring");
        Program.Check(combat.Contains("public static class AITargetEnd") && combat.Contains("AIRunGate.KilledSeen(true, hasHp, hp)")
            && sense.Contains("public static bool IsRanged(") && sense.Contains("em.HasComponent<TouchAttackCD>(e)")
            && sense.Contains("return AIKeepAwayPick.ZoneRadius(") && sense.Contains("_kinds[id] = k;")
            && combat.Contains("AIEnemyTell.IsRanged(") && combat.Contains("AIEnemyTell.ZoneRadius("),
            "CMW9. AICombat confirms kills and uses cached ranged classification and contact-zone reads");
        string commands = Src("AIBody.Commands.cs"), body = Src("AIBody.cs");
        Program.Check(!commands.Contains("case \"attack\":") && !commands.Contains("case \"attacknow\":")
            && !body.Contains("\"attack\"") && !body.Contains("\"attacknow\"")
            && !actions.Contains("[\"attack\"]") && !actions.Contains("[\"attacknow\"]")
            && commands.Contains("case \"hold\":") && commands.Contains("AITestControl.Command(server, player, arg, parts);")
            && body.Contains("\"hold\"") && Src("AIPlayerSpikeMod.Chat.cs").Contains("arg == \"hold\" && AIAgent.Cur.Hold"),
            "CMW5. retired attack commands have no entry while host hold keeps registration and dispatch");
    }
}
