using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

public static class MoveCloseC1Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "MVC1 " + what);
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        DropTimeCappedPreservesPersistent();
        CombatTakeoverHoldsNoProgressWindow();
        NonFarmDigIgnoresFarmFailsAtAllCallers();
        RecheckCellCursorHandlesReorderingAndToolUpgrade();
        StepScriptDropPicksAndApplyGuards();
        FallbackWallRecordsActualItemAndUnknownBy();
    }

    static void DropTimeCappedPreservesPersistent()
    {
        var me = new WayMemoryTests.Me { B = (0, 0), T = 10f };
        var mem = new AIWayMemory();
        mem.Note(WayPlace.Gate(5, 0, 0, "exit:5,0"), WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 10f, 1000);
        mem.Note(WayPlace.Tile(8, 0), WayReason.NoPath, "", new WayEvidence { InRange = true }, WayNotes.ActDest, "길 없음", 10f, 1000);
        mem.NoteFarmGroundMismatch(me, 3, 4, "HeartBerrySeed", 101, 5, "Crystal", "Dirt");
        mem.NoteFarmTile(me, 4, 4, WayReason.NoStand, "plant", 0, "설 자리 없음", "설 자리 없음");

        mem.Note(WayPlace.Tile(12, 0), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActDest, "실패", 10f, 1000);
        mem.Note(WayPlace.Choice("craft:Wood", (1, 1)), WayReason.ActFailed, "a", new WayEvidence(), WayNotes.ActOther, "행동 실패", 10f, 1000);
        mem.NotePlanNone(me, 15, 0, "막힘", "chest:15,0", null, true, 1);
        mem.NoteFarmTile(me, 5, 4, WayReason.FarmHold, "hoe", 1, "작물 보호", "작물 보호");
        mem.NoteFlight(20f, 20f, CombatFleeCause.Health, 10f, FightSpotParams.Default, 1000);
        mem.NoteFlight(20f, 20f, CombatFleeCause.Health, 11f, FightSpotParams.Default, 1001);

        int dropped = mem.DropTimeCapped();
        bool onlyPersistent = mem.Live.Count == 4
            && mem.FledSpots.Count == 0
            && !mem.HasSay
            && mem.Dirty;
        bool hasAllPersistent = true;
        foreach (var r in mem.Live) hasAllPersistent &= AIWayMemory.Reloads(r.Reason);

        var reloaded = new AIWayMemory();
        int readN = reloaded.FromRows(mem.ToRows(), 200f);

        string wayLayer = Src("AIWayLayer.Memory.cs");
        string brain = Src("AIBrain.cs");
        bool wired = brain.Contains("AIWayLayer.ResetMember();")
            && wayLayer.Contains("internal static void ResetMember(string member)")
            && wayLayer.Contains("if (h.SeedLeft != null)")
            && wayLayer.Contains("if (!h.Mem.Dirty) { _held.Remove(member); return; }")
            && wayLayer.Contains("SeedRound(h, now, saveOnDone: false)")
            && wayLayer.Contains("AIRecords.WaitPath(h.Path, \"way-memory.json \" + why)")
            && wayLayer.Contains("SaveSync(h, \"reset\")")
            && wayLayer.Contains("h.Mem.DropTimeCapped();");

        Check(dropped == 5 && onlyPersistent && hasAllPersistent && readN == 4 && reloaded.Live.Count == 4 && wired,
            $"#1 DropTimeCapped drops {dropped} time-capped rows, preserves 4 persistent rows across ToRows/FromRows ({readN}), and ResetMember wiring ({wired})");
    }

    static void CombatTakeoverHoldsNoProgressWindow()
    {
        NoProgressFacts Facts(float at, bool inCombat) => new NoProgressFacts
        {
            goalRev = 1,
            goalKind = GoalKind.Explore,
            goalItem = "",
            seenCells = 10,
            inCombat = inCombat,
            at = at,
        };

        var withCombat = new NoProgressWatch();
        var withoutCombat = new NoProgressWatch();
        var withQuiet = new NoProgressWatch();

        // Reach MinDecisions=12 (with SameCount=8+ repeated shape) before combat starts.
        for (int i = 0; i < AINoProgress.MinDecisions; i++)
        {
            float t = i * 1f;
            withCombat.Note(t, 5f, 5f, "dig", $"dig:{i},0", Facts(t, false));
            withoutCombat.Note(t, 5f, 5f, "dig", $"dig:{i},0", Facts(t, false));
            withQuiet.Note(t, 5f, 5f, "dig", $"dig:{i},0", Facts(t, false));
        }

        // 35s combat takeover (> StaleSeconds 30s)
        bool heldDuringCombat = true;
        bool counterexampleStalledDuringCombat = withoutCombat.Verdict(15f).Stalled;
        for (int f = 0; f < 20; f++)
        {
            float t = 12f + f * 1.8f;
            withCombat.Observe(Facts(t, true));
            heldDuringCombat &= withCombat.Held && !withCombat.Verdict(t).Stalled;
            // Quiet-after-fight frames pass inCombat: false (must not freeze or shift the window)
            withQuiet.Observe(Facts(t, false));
        }
        bool countFrozen = withCombat.Count == AINoProgress.MinDecisions;

        // Right after 35s combat ends (t=47): withCombat shifts entries forward so stall resumes;
        // withoutCombat and quiet-after-fight have gone stale (> StaleSeconds 30s).
        float afterT = 47f;
        bool stalledAfterCombat = withCombat.Verdict(afterT, Facts(afterT, false)).Stalled;
        bool staleWithoutCombat = !withoutCombat.Verdict(afterT, Facts(afterT, false)).Stalled;
        bool staleWithQuiet = !withQuiet.Verdict(afterT, Facts(afterT, false)).Stalled;

        // Also check 7 pre-combat decisions -> combat -> 8th decision reaches SameCount=8 with WindowSeconds=20s
        var sevenPlusOne = new NoProgressWatch();
        for (int i = 0; i < AINoProgress.SameCount - 1; i++)
            sevenPlusOne.Note(i * 3f, 5f, 5f, "dig", $"dig:{i},0", Facts(i * 3f, false));
        sevenPlusOne.Observe(Facts(19f, true));
        sevenPlusOne.Observe(Facts(55f, false)); // combat ended after 36s -> entries shift +36s (36..54)
        sevenPlusOne.Note(57f, 5f, 5f, "dig", "dig:99,0", Facts(57f, false)); // span 57-36 = 21s >= 20s, SameCount = 8
        bool stalledAtEighth = sevenPlusOne.Verdict(57f).Stalled;

        string cb = Src("AIBrain.CombatScript.cs");
        string np = Src("AIBrain.NoProgress.cs");
        int handledAt = cb.IndexOf("if (!o.Handled)", StringComparison.Ordinal);
        int quietEnd = cb.IndexOf("if (!o.Start && AICombatScript.QuietEatDue", handledAt, StringComparison.Ordinal);
        string notHandledBlock = handledAt > 0 && quietEnd > handledAt ? cb.Substring(handledAt, quietEnd - handledAt) : "";
        string handledBlock = quietEnd > 0 ? cb.Substring(quietEnd, Math.Min(600, cb.Length - quietEnd)) : "";
        bool wired = !notHandledBlock.Contains("NpWatchObserveCombat")
            && handledBlock.Contains("if (st.InCharge) NpWatchObserveCombat(now);")
            && np.Contains("if (!AINoProgress.Watched(kind, followHold)) return;")
            && np.Contains("inCombat = true");

        Check(heldDuringCombat && counterexampleStalledDuringCombat && countFrozen && stalledAfterCombat && staleWithoutCombat && staleWithQuiet && stalledAtEighth && wired,
            $"#5 combat takeover holds NpWatch ({heldDuringCombat}/{countFrozen}), counterexample stalls during combat ({counterexampleStalledDuringCombat}), resumes after 35s combat ({stalledAfterCombat}), stale without combat/quiet ({staleWithoutCombat}/{staleWithQuiet}), 7+1 reaches SameCount=8 ({stalledAtEighth}), wired ({wired})");
    }

    static void NonFarmDigIgnoresFarmFailsAtAllCallers()
    {
        var me = new GatherWayTests.Here();
        me.M.B = (0, 0);
        me.M.T = 10f;
        var mem = new AIWayMemory();
        mem.NoteFarmGroundMismatch(me, 10, 0, "HeartBerrySeed", 101, 5, "Crystal", "Dirt");
        mem.NoteFarmTile(me, 10, 0, WayReason.FarmHold, "hoe", 1, "작물 보호", "작물 보호");
        mem.NoteFarmTile(me, 10, 0, WayReason.NoStand, "plant", 0, "설 자리 없음", "설 자리 없음");
        mem.Note(WayPlace.Tile(20, 0), WayReason.NoPath, "", new WayEvidence { InRange = true }, WayNotes.ActDest, "길 없음", 10f, me.Unix);

        // Caller 1: Core/AIMoveRun.cs (RowAsk -> NonFarmDigReasons)
        var mv = new MoveRunState(1);
        var mvRows = new List<MoveRow>
        {
            new MoveRunRow { Kind = "dig", Key = "dig:10,0", ExKey = "dig:10,0", DigOut = true, Dist = 5f, X = 10, Y = 0 },
            new MoveRunRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", DigOut = true, Dist = 4f, X = 20, Y = 0 },
            new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var mvFacts = new MoveRunFacts { Now = 11f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = mem, WayNow = me };
        var mvPick = mv.Decide(mvRows, mvFacts, MoveRunParams.Default);
        bool movePicksFarmTile = mvPick.Index == 0 && mvPick.MemSkips.Exists(s => s.key == "dig:20,0" && s.rec.Reason == WayReason.NoPath)
            && !mvPick.MemSkips.Exists(s => s.key == "dig:10,0");

        // Caller 2: Core/AIGatherScript.cs (GatherAsk -> NonFarmDigReasons)
        var gs = new GatherScriptState(1);
        var gsRows = new List<GatherRow>
        {
            new GatherRow { Kind = "dig", Key = "dig:10,0", ExKey = "dig:10,0", Progress = true, Remembered = true, Dist = 5f, X = 10, Y = 0, HasPos = true },
            new GatherRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", Progress = true, Remembered = true, Dist = 4f, X = 20, Y = 0, HasPos = true },
            new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var gsFacts = new GatherFacts { Now = 11f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50, Way = mem, WayNow = me };
        var gsPick = gs.Decide(gsRows, gsFacts, GatherScriptParams.Default);
        bool gatherPicksFarmTile = gsPick.Index == 0 && gsPick.MemSkips.Exists(s => s.key == "dig:20,0" && s.rec.Reason == WayReason.NoPath)
            && !gsPick.MemSkips.Exists(s => s.key == "dig:10,0");

        // Caller 3: AIWayLayer.Memory.cs SkipTile + reflection pin ChoiceReasons still present
        string wayLayer = Src("AIWayLayer.Memory.cs");
        bool skipTileWired = wayLayer.Contains("Reasons = AIWayMemory.NonFarmDigReasons");
        bool skipTileLogic = !mem.Ask(WayChooser.Code, WayPlace.Tile(10, 0), me, new WayAskFor { Reasons = AIWayMemory.NonFarmDigReasons }).Skip
            && mem.Ask(WayChooser.Code, WayPlace.Tile(20, 0), me, new WayAskFor { Reasons = AIWayMemory.NonFarmDigReasons }).Skip;
        var choiceReasonsField = typeof(AIWayMemory).GetField("ChoiceReasons", BindingFlags.NonPublic | BindingFlags.Static);

        Check(movePicksFarmTile && gatherPicksFarmTile && skipTileWired && skipTileLogic && choiceReasonsField != null,
            $"#7 NonFarmDigReasons across MoveRun ({movePicksFarmTile}), GatherScript ({gatherPicksFarmTile}), SkipTile ({skipTileWired}/{skipTileLogic}), ChoiceReasons preserved ({choiceReasonsField != null})");
    }

    static void RecheckCellCursorHandlesReorderingAndToolUpgrade()
    {
        var me = new GatherWayTests.Here();
        me.M.B = (0, 0);
        me.M.ToolV = 10;
        var mem = new AIWayMemory();
        var r = mem.NotePlanNone(me, 10, 0, "막힘", "chest:10,0", null, true, 1);

        var round1Order = new[] { (9, 0), (11, 0), (10, -1), (10, 1) };
        int max = 3, searches = 0;
        bool allChecked = true;
        foreach (var c in round1Order)
        {
            if (mem.RecheckCellDone(r, me, 2, c.Item1, c.Item2)) continue;
            if (searches >= max) { allChecked = false; break; }
            searches++;
            mem.RecheckCellNote(r, me, 2, c.Item1, c.Item2);
        }
        bool partialUnmarked = !allChecked && searches == 3 && mem.RecheckPick(me, 2, 3).Contains(r);

        // Round 2: reversed stand list (player moved) — only the 4th cell (10, 1) is searched
        var round2Order = new[] { (10, 1), (10, -1), (11, 0), (9, 0) };
        int r2Searches = 0;
        var visited2 = new List<(int, int)>();
        bool r2AllChecked = true;
        foreach (var c in round2Order)
        {
            if (mem.RecheckCellDone(r, me, 2, c.Item1, c.Item2)) continue;
            if (r2Searches >= max) { r2AllChecked = false; break; }
            r2Searches++;
            visited2.Add(c);
            mem.RecheckCellNote(r, me, 2, c.Item1, c.Item2);
        }
        if (r2AllChecked) mem.RecheckMark(r, me, 2, 10f);
        bool r2Completed = r2AllChecked && r2Searches == 1 && visited2.Count == 1 && visited2[0] == (10, 1)
            && mem.RecheckPick(me, 2, 3).Count == 0;

        // Tool upgrade resets cursor and makes all cells eligible again
        me.M.ToolV = 50;
        bool toolPickedAgain = mem.RecheckPick(me, 2, 3).Contains(r)
            && !mem.RecheckCellDone(r, me, 2, 9, 0)
            && !mem.RecheckCellDone(r, me, 2, 10, 1);

        Check(partialUnmarked && r2Completed && toolPickedAgain,
            $"#8 RecheckDone cursor: partial budget stays unmarked ({partialUnmarked}), reversed order visits only remaining cell ({r2Completed}), tool upgrade resets ({toolPickedAgain})");
    }

    static void StepScriptDropPicksAndApplyGuards()
    {
        string step = Src("AIBrain.StepScript.cs");
        string combat = Src("AIBrain.CombatScript.cs");
        string move = Src("AIBrain.MoveScript.cs");
        string gather = Src("AIBrain.GatherScript.cs");
        string craft = Src("AIBrain.CraftScript.cs");
        string brain = Src("AIBrain.cs");

        bool combatCallsDrop = combat.Contains("StepScriptDropPicks(\"combat takeover\");");
        bool resetCallsDrop = brain.Contains("StepScriptDropPicks(\"reset\");");
        bool clearsCommit = step.Contains("ClearUnappliedCommit(") && step.Contains("st.ClearCommit();");
        bool moveGuard = move.Contains("if (!MoveScriptInCharge || StepScriptBlockedByCombat)");
        bool gatherGuard = gather.Contains("if (!GatherScriptInCharge || StepScriptBlockedByCombat)");
        bool craftGuard = craft.Contains("if ((!CraftScriptInCharge && !(d != null && d.Blocked)) || StepScriptBlockedByCombat)")
            && step.Contains("StepScriptBlockedByCombat => AICombatChoices.On || S._inCombat;");

        // Core check: clearing an unapplied commit allows immediate re-selection
        var mv = new MoveRunState(7);
        var rows = new List<MoveRow>
        {
            new MoveRunRow { Kind = "dig", Key = "dig:5,0", ExKey = "dig:5,0", DigOut = true, Dist = 3f, X = 5, Y = 0 },
            new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var f = new MoveRunFacts { Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 20 };
        var p1 = mv.Decide(rows, f, MoveRunParams.Default);
        bool hadCommit = p1.Index == 0 && mv.CommitRunKey == "dig:5,0";
        mv.ClearCommit();
        bool cleared = mv.CommitKey == "" && mv.CommitRunKey == "";
        f.Now = 2f;
        var p2 = mv.Decide(rows, f, MoveRunParams.Default);
        bool repicked = p2.Index == 0 && mv.CommitRunKey == "dig:5,0";

        Check(combatCallsDrop && resetCallsDrop && clearsCommit && moveGuard && gatherGuard && craftGuard && hadCommit && cleared && repicked,
            $"#14 StepScriptDropPicks & guards: combat={combatCallsDrop}, reset={resetCallsDrop}, commit={clearsCommit}, guards={moveGuard}/{gatherGuard}/{craftGuard}, repick={hadCommit}/{cleared}/{repicked}");
    }

    static void FallbackWallRecordsActualItemAndUnknownBy()
    {
        var bases = new[] { (0, 0) };
        var w = new AIPlacedWalls();

        bool ignoresNone = !w.NoteFallback(5, 0, "None", "", 100, bases)
            && !w.NoteFallback(5, 0, "", "", 100, bases)
            && !w.Contains(5, 0);

        bool recordsUnknown = w.NoteFallback(5, 0, "WallStoneBlock", AIPlacedWalls.UnknownBy, 100, bases)
            && w.At(5, 0)?.Item == "WallStoneBlock"
            && w.At(5, 0)?.By == "미상";

        // Roundtrip persistence keeps "미상"
        var rr = AIPlacedWalls.TryRead(w.Write(), out var back);
        bool roundtrip = rr == AIBasePlanSet.ReadResult.Ok && back.At(5, 0)?.Item == "WallStoneBlock" && back.At(5, 0)?.By == "미상";

        // Display in AIBaseDigRules shows "미상", never "멤버", for both "미상" and empty By
        var legacy = new AIPlacedWalls();
        legacy.Note(11, 0, "WallStoneBlock", "미상", 100, bases);
        legacy.Note(11, 1, "WallClayBlock", "", 100, bases);
        var room = BasePlanMapTests.Room();
        var f = new BaseDigFacts { Ledger = legacy, MadeTileset = _ => false, WallData = _ => (50, 0), Explosive = _ => false, BestDamage = 25 };
        var ctx = AIBaseDigRules.Context(room, f);
        string whyUnknown = AIBaseDigRules.Classify(ctx, 11, 0).Why;
        string whyEmpty = AIBaseDigRules.Classify(ctx, 11, 1).Why;
        bool displayOk = whyUnknown == "놓은 벽 장부(WallStoneBlock, 미상)" && whyEmpty == "놓은 벽 장부(WallClayBlock, 미상)";

        // Host 1-second priority protection
        var hBook = new AIPlacedWalls();
        hBook.Note(7, 0, "WallWoodBlock", AIPlacedWalls.HostBy, 100, bases);
        bool keepsHost0 = !hBook.NoteFallback(7, 0, "WallWoodBlock", AIPlacedWalls.UnknownBy, 100, bases) && hBook.At(7, 0)?.By == "호스트";
        bool keepsHost1 = !hBook.NoteFallback(7, 0, "WallStoneBlock", AIPlacedWalls.UnknownBy, 101, bases) && hBook.At(7, 0)?.By == "호스트" && hBook.At(7, 0)?.Item == "WallWoodBlock";
        bool allowsAfterWindow = hBook.NoteFallback(7, 0, "WallStoneBlock", AIPlacedWalls.UnknownBy, 102, bases) && hBook.At(7, 0)?.By == "미상" && hBook.At(7, 0)?.Item == "WallStoneBlock";

        string ts = Src("AITunnelSkill.cs");
        string pl = Src("AIPlace.cs");
        string bk = Src("AIPlacedWallBook.cs");
        bool wired = ts.Contains("out ObjectID actualWall") && pl.Contains("out ObjectID actualWall")
            && bk.Contains("AIPlacedWalls.KeepRecentHost(") && bk.Contains("if (item == ObjectID.None) return;");

        Check(ignoresNone && recordsUnknown && roundtrip && displayOk && keepsHost0 && keepsHost1 && allowsAfterWindow && wired,
            $"A1 fallback wall: none={ignoresNone}, unknown={recordsUnknown}, rt={roundtrip}, display={displayOk} ('{whyUnknown}' / '{whyEmpty}'), host1s={keepsHost0}/{keepsHost1}/{allowsAfterWindow}, wired={wired}");
    }
}
