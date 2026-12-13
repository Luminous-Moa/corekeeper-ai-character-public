using System;
using System.Collections.Generic;
using System.IO;

public static class BaseStationSyncTests
{
    const string Main = "base";
    static readonly List<ShareBase> Bases = new List<ShareBase>
    {
        new ShareBase(Main, true, 0, 0),
        new ShareBase("tile:100,0", false, 100, 0),
    };
    static string BaseOf(int x, int y) => AIBaseStock.BaseOf(Bases, null, x, y);

    static BoardStation Scan(string kind, int x, int y, long ms = 0, bool process = false, bool pot = false)
        => new BoardStation { Key = $"station:{kind}@{x},{y}", Kind = kind, X = x, Y = y, SeenMs = ms, Process = process, Pot = pot };

    static string Src(string rel)
    {
        string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel);
        return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : "";
    }

    public static void Run()
    {
        TestMergeSequence();
        TestSyncOnlyRenderingAndUpgrade();
        TestUnloadedAndZeroReadsSafety();
        TestPruneAndGoneReread();
        TestMyKeysAndFitTeamFacts();
        TestRankForSmeltUnknownVsIdle();
        TestBaseGonePriority();
        TestFirstRepairBoardSuppression();
        TestClassificationDeferredSafety();
        TestBoardOnlyCraftStationPlanShortAndTeardown();
        TestWiring();
    }

    static void TestMergeSequence()
    {
        const long T0 = 10_000_000;
        string key = "station:Furnace@2,1";
        var board = new ShareBoard();
        var st = new BaseStationState();

        // Member A observes the furnace with live slot state.
        board.PutStation(new BoardStation
        {
            Key = key, Kind = "Furnace", X = 2, Y = 1,
            SeenBy = "Claude", PlacedBy = "Claude", SeenMs = T0,
            Process = true, StateKnown = true, StateMs = T0, Visible = true,
            InputItem = "CopperOre", InputN = 6, OutputItem = "CopperBar", OutputN = 2, Coming = 4, Left = 20f,
        });

        // Three presence scans preserve every observation field and never introduce a fake "base" member name.
        bool preserved = true;
        for (int i = 1; i <= 3; i++)
        {
            long t = T0 + 2000L * i;
            AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { Scan("Furnace", 2, 1, t, process: true) }, true, (x, y) => true, BaseOf, t, settled: true);
            var cur = board.Stations[key];
            preserved &= cur.SeenMs == T0 && cur.SeenBy == "Claude" && cur.Visible && cur.StateKnown && cur.StateMs == T0
                && cur.InputItem == "CopperOre" && cur.InputN == 6 && cur.OutputItem == "CopperBar" && cur.OutputN == 2
                && cur.Coming == 4 && cur.PlacedBy == "Claude";
        }
        bool noBaseSeenBy = true;
        foreach (var s in board.Stations.Values) if (s.SeenBy == "base") noBaseSeenBy = false;

        // Delayed older upload is ignored.
        board.PutStation(new BoardStation
        {
            Key = key, Kind = "Furnace", X = 2, Y = 1,
            SeenBy = "Claude", SeenMs = T0 - 500,
            Process = true, StateKnown = true, StateMs = T0 - 500, Visible = false,
            InputItem = "CopperOre", InputN = 9, OutputItem = "CopperBar", OutputN = 0, Coming = 9,
        });
        bool oldIgnored = board.Stations[key].InputN == 6 && board.Stations[key].OutputN == 2 && board.Stations[key].SeenMs == T0;

        // Member B's newer observation advances state and seen metadata.
        board.PutStation(new BoardStation
        {
            Key = key, Kind = "Furnace", X = 2, Y = 1,
            SeenBy = "Gemini", SeenMs = T0 + 7000,
            Process = true, StateKnown = true, StateMs = T0 + 7000, Visible = true,
            InputItem = "CopperOre", InputN = 1, OutputItem = "CopperBar", OutputN = 5, Coming = 1, Left = 4f,
        });
        bool bAdvanced = board.Stations[key].SeenBy == "Gemini" && board.Stations[key].SeenMs == T0 + 7000
            && board.Stations[key].OutputN == 5 && board.Stations[key].PlacedBy == "Claude";

        // Teardown with loaded + active + hold satisfied (another station keeps base non-empty): 1st miss keeps, 2nd miss calls MarkGone.
        var bench = Scan("WoodenWorkBench", -1, 0, T0 + 8000);
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { Scan("Furnace", 2, 1, T0 + 8000, process: true), bench }, true, (x, y) => true, BaseOf, T0 + 8000, settled: true);
        var miss1 = AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { bench }, true, (x, y) => true, BaseOf, T0 + 10_000, settled: true);
        bool afterMiss1 = board.Stations.ContainsKey(key) && st.Row(key).Missed == 1 && !board.Gone.ContainsKey(key) && miss1.Missed.Contains(key);
        var miss2 = AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { bench }, true, (x, y) => true, BaseOf, T0 + 12_000, settled: true);
        bool afterMiss2 = !board.Stations.ContainsKey(key) && st.Row(key) == null && board.Gone.TryGetValue(key, out long goneAt) && goneAt == T0 + 12_000 && miss2.Removed.Contains(key);

        // Old personal memory re-uploads cannot resurrect the removed station.
        board.PutStation(new BoardStation { Key = key, Kind = "Furnace", X = 2, Y = 1, SeenBy = "Claude", SeenMs = T0, Process = true, StateKnown = true, StateMs = T0 });
        board.PutStation(new BoardStation { Key = key, Kind = "Furnace", X = 2, Y = 1, SeenBy = "Gemini", SeenMs = T0 + 7000, Process = true, StateKnown = true, StateMs = T0 + 7000 });
        bool blockedResurrect = !board.Stations.ContainsKey(key);

        Program.Check(preserved && noBaseSeenBy && oldIgnored && bAdvanced && afterMiss1 && afterMiss2 && blockedResurrect,
            "BSTN-merge. member A obs -> 3 presence scans unchanged & no 'base' SeenBy -> old upload ignored -> member B advances -> 2 held misses MarkGone -> old re-uploads blocked");
    }

    static void TestSyncOnlyRenderingAndUpgrade()
    {
        const long T0 = 20_000_000;
        var board = new ShareBoard();
        var st = new BaseStationState();
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>
        {
            Scan("Furnace", 3, 2, T0, process: true),
            Scan("SalvageAndRepairStation", -2, 1, T0),
        }, true, (x, y) => true, BaseOf, T0, settled: true);

        var fur = board.Stations["station:Furnace@3,2"];
        var rep = board.Stations["station:SalvageAndRepairStation@-2,1"];
        string furState = AIShareBoard.StationState(fur, T0 + 500, ms => "0초 전", "Claude");

        // Even if a caller omits the key from mine, SeenBy == "" must not emit "(X가 봄)" or "가 지금 봄".
        var teamNoMine = AIShareBoard.BuildTeam(board, "Claude", new HashSet<string>(), Bases, 0, 0, null, null, ms => "0초 전", T0 + 500);
        string noMineText = string.Join(" | ", AIShareBoard.RenderBaseLines(teamNoMine));
        bool cleanNoMine = !noMineText.Contains("가 봄") && !noMineText.Contains("가 지금 봄") && !noMineText.Contains("base");

        // A real member sighting with second-truncated SeenMs upgrades a sync-only button row.
        long truncatedSecMs = (T0 / 1000L) * 1000L - 1000L;
        board.PutStation(new BoardStation { Key = rep.Key, Kind = rep.Kind, X = rep.X, Y = rep.Y, SeenBy = "Claude", SeenMs = truncatedSecMs });
        bool upgraded = board.Stations[rep.Key].SeenBy == "Claude" && board.Stations[rep.Key].SeenMs == truncatedSecMs;

        Program.Check(fur.SeenBy == "" && !fur.Visible && !fur.StateKnown && furState == "칸 상태 못 봄" && cleanNoMine && upgraded,
            $"BSTN-sync-row. sync-only row has empty SeenBy/Visible=false/StateKnown=false, renders safely without fake viewer words ('{noMineText}'), and upgrades on real sighting");
    }

    static void TestUnloadedAndZeroReadsSafety()
    {
        const long T0 = 30_000_000;
        var board = new ShareBoard();
        var st = new BaseStationState();
        string k1 = "station:WoodenWorkBench@1,1";
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { Scan("WoodenWorkBench", 1, 1, T0) }, true, (x, y) => true, BaseOf, T0, settled: true);

        // Unloaded preserves row and does not count misses.
        var unl = AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>(), false, (x, y) => true, BaseOf, T0 + 2000, settled: false);
        bool keptUnloaded = unl.Unloaded && st.Get(Main).Stale && board.Stations.ContainsKey(k1) && st.Row(k1).Missed == 0;

        // Tile outside enable/hold circle (tileMiss false) preserves row even when loaded with another station present.
        var other = Scan("Furnace", 4, 4, T0 + 4000, process: true);
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { other }, true, (x, y) => !(x == 1 && y == 1), BaseOf, T0 + 4000, settled: true);
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { other }, true, (x, y) => !(x == 1 && y == 1), BaseOf, T0 + 6000, settled: true);
        bool keptOutsideEnable = board.Stations.ContainsKey(k1) && st.Row(k1).Missed == 0;

        // Zero-read safety: unsettled empty scan does not increment ZeroReads; settled requires ZeroReadsToTrust (3) scans before trusting empty.
        var b2 = new ShareBoard();
        var st2 = new BaseStationState();
        AIBaseStationSync.Apply(b2, st2, Main, new List<BoardStation> { Scan("WoodenWorkBench", 1, 1, T0) }, true, (x, y) => true, BaseOf, T0, settled: true);
        AIBaseStationSync.Apply(b2, st2, Main, new List<BoardStation>(), true, (x, y) => true, BaseOf, T0 + 2000, settled: false);
        bool unsettledZero = st2.Get(Main).ZeroReads == 0 && b2.Stations.ContainsKey(k1);
        var z1 = AIBaseStationSync.Apply(b2, st2, Main, new List<BoardStation>(), true, (x, y) => true, BaseOf, T0 + 4000, settled: true);
        var z2 = AIBaseStationSync.Apply(b2, st2, Main, new List<BoardStation>(), true, (x, y) => true, BaseOf, T0 + 6000, settled: true);
        bool heldForTwo = z1.NoneFound && z2.NoneFound && st2.Get(Main).ZeroReads == 2 && b2.Stations.ContainsKey(k1) && st2.Row(k1).Missed == 0;
        var z3 = AIBaseStationSync.Apply(b2, st2, Main, new List<BoardStation>(), true, (x, y) => true, BaseOf, T0 + 8000, settled: true);
        bool thirdMissedOnce = !z3.NoneFound && b2.Stations.ContainsKey(k1) && st2.Row(k1).Missed == 1;
        var z4 = AIBaseStationSync.Apply(b2, st2, Main, new List<BoardStation>(), true, (x, y) => true, BaseOf, T0 + 10_000, settled: true);
        bool fourthRemoved = !b2.Stations.ContainsKey(k1) && b2.Gone.ContainsKey(k1) && z4.Removed.Contains(k1);

        Program.Check(keptUnloaded && keptOutsideEnable && unsettledZero && heldForTwo && thirdMissedOnce && fourthRemoved,
            "BSTN-safety. unloaded and outside-109 tiles keep rows; zero-read safety defers deletion until settled ZeroReadsToTrust(3) then MissedToRemove(2)");
    }

    static void TestPruneAndGoneReread()
    {
        const long T0 = 40_000_000;
        bool narrow = false;
        string DynBaseOf(int x, int y) => Math.Abs(x) <= (narrow ? 5 : 20) && Math.Abs(y) <= (narrow ? 5 : 20) ? Main : null;

        var board = new ShareBoard();
        var st = new BaseStationState();
        string syncKey = "station:WoodenWorkBench@12,0";
        string seenKey = "station:Furnace@14,0";
        string stayKey = "station:SalvageAndRepairStation@2,0";

        board.PutStation(new BoardStation { Key = seenKey, Kind = "Furnace", X = 14, Y = 0, SeenBy = "Claude", SeenMs = T0, Process = true, StateKnown = true, StateMs = T0 });
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>
        {
            Scan("WoodenWorkBench", 12, 0, T0),
            Scan("Furnace", 14, 0, T0, process: true),
            Scan("SalvageAndRepairStation", 2, 0, T0),
        }, true, (x, y) => true, DynBaseOf, T0, settled: true);

        narrow = true;
        var pruned = AIBaseStationSync.Prune(board, st, DynBaseOf);
        bool pruneOk = pruned.Contains(syncKey) && pruned.Contains(seenKey) && !pruned.Contains(stayKey)
            && !board.Stations.ContainsKey(syncKey) && board.Stations.ContainsKey(seenKey) && board.Stations.ContainsKey(stayKey)
            && st.Row(syncKey) == null && st.Row(seenKey) == null && st.Row(stayKey) != null && st.Get(Main).Forced;

        // GoneReread schedules Forced reread without dropping immediately, respecting tileMiss hold.
        narrow = false;
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { Scan("SalvageAndRepairStation", 2, 0, T0 + 1000) }, true, (x, y) => false, DynBaseOf, T0 + 1000, settled: true);
        bool notForced = !AIBaseStationSync.IsForced(st, Main);
        bool rrBase = AIBaseStationSync.GoneReread(st, stayKey, DynBaseOf);
        bool rrChest = AIBaseStationSync.GoneReread(st, "chest:Chest@2,0", DynBaseOf);
        bool rrOut = AIBaseStationSync.GoneReread(st, "station:Furnace@60,0", DynBaseOf);
        bool keptBeforeHold = board.Stations.ContainsKey(stayKey) && !board.Gone.ContainsKey(stayKey) && AIBaseStationSync.IsForced(st, Main);
        // Before 3s hold is met (tileMiss false), reread does not drop the station.
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>(), true, (x, y) => false, DynBaseOf, T0 + 2000, settled: false);
        bool heldProtected = board.Stations.ContainsKey(stayKey) && st.Row(stayKey).Missed == 0;
        // Once tileMiss is true, 2 misses confirm removal via MarkGone even on empty base read (GoneSeen).
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>(), true, (x, y) => true, DynBaseOf, T0 + 5000, settled: false);
        bool goneMiss1 = board.Stations.ContainsKey(stayKey) && st.Row(stayKey).Missed == 1;
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>(), true, (x, y) => true, DynBaseOf, T0 + 7000, settled: false);
        bool goneRemoved = !board.Stations.ContainsKey(stayKey) && board.Gone.ContainsKey(stayKey);

        Program.Check(pruneOk && notForced && rrBase && !rrChest && !rrOut && keptBeforeHold && heldProtected && goneMiss1 && goneRemoved,
            "BSTN-prune-gone. Prune drops outside sync-only rows while keeping member-seen rows; GoneReread schedules Forced reread and respects tileMiss hold");
    }

    static void TestMyKeysAndFitTeamFacts()
    {
        const long T0 = 50_000_000;
        var board = new ShareBoard();
        var st = new BaseStationState();
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>
        {
            Scan("WoodenWorkBench", 1, 0, T0),
            Scan("SalvageAndRepairStation", 2, 0, T0),
            Scan("Furnace", 3, 0, T0, process: true),
            Scan("CookingPot", 4, 0, T0, pot: true),
        }, true, (x, y) => true, BaseOf, T0, settled: true);
        board.PutStation(new BoardStation { Key = "station:Furnace@60,0", Kind = "Furnace", X = 60, Y = 0, SeenBy = "Gemini", SeenMs = T0, Process = true });

        var keys = AIBaseStationSync.BaseStationKeys(board, BaseOf);
        bool keysOk = keys.Count == 3
            && keys.Contains("station:WoodenWorkBench@1,0")
            && keys.Contains("station:SalvageAndRepairStation@2,0")
            && keys.Contains("station:Furnace@3,0")
            && !keys.Contains("station:CookingPot@4,0")
            && !keys.Contains("station:Furnace@60,0");

        var mine = new HashSet<string>(keys, StringComparer.Ordinal);
        var team = AIShareBoard.BuildTeam(board, "Claude", mine, Bases, 0, 0, new List<TeamSharedRow>(), null, ms => "0초 전", T0);
        var lines = AIShareBoard.RenderBaseLines(team);
        string joined = string.Join(" | ", lines);
        bool shownOk = team.HasShownId("station:WoodenWorkBench@1,0")
            && team.HasShownId("station:SalvageAndRepairStation@2,0")
            && team.HasShownId("station:Furnace@3,0")
            && !team.HasShownId("station:CookingPot@4,0")
            && !team.HasShownId("station:Furnace@60,0")
            && team.ShownByKind.ContainsKey("WoodenWorkBench")
            && team.ShownByKind.ContainsKey("SalvageAndRepairStation")
            && team.ShownByKind.ContainsKey("Furnace")
            && !team.ShownByKind.ContainsKey("CookingPot")
            && !joined.Contains("CookingPot")
            && !joined.Contains("내 기억엔 없음");

        Program.Check(keysOk && shownOk,
            $"BSTN-team. BaseStationKeys includes base non-pot stations in MyKeys -> FitTeamFacts ShownIds/ShownByKind expose them while keeping pots out (BOARD13): '{joined}'");
    }

    static void TestRankForSmeltUnknownVsIdle()
    {
        // K4: a closer synced furnace with StateKnown == false must NEVER tie with or outrank a confirmed idle furnace (StateKnown == true && !Busy).
        var syncedNear = new BoardStation { Key = "station:Furnace@1,0", Kind = "Furnace", X = 1, Y = 0, Process = true, StateKnown = false };
        var idleFar = new BoardStation { Key = "station:Furnace@10,0", Kind = "Furnace", X = 10, Y = 0, Process = true, StateKnown = true };
        var busyNear = new BoardStation { Key = "station:Furnace@2,0", Kind = "Furnace", X = 2, Y = 0, Process = true, StateKnown = true, InputItem = "CopperOre", InputN = 5, OutputItem = "CopperBar", Coming = 3, Left = 12f };
        var blockedNear = new BoardStation { Key = "station:Furnace@1,1", Kind = "Furnace", X = 1, Y = 1, Process = true, StateKnown = true, OutputItem = "TinBar", OutputN = 2 };

        var ranked = AIShareBoard.RankForSmelt("CopperBar", "CopperOre", new List<BoardStation> { blockedNear, busyNear, syncedNear, idleFar }, _ => 0, 0, 0);
        string order = string.Join(",", ranked.ConvertAll(s => s.Key));
        Program.Check(order == "station:Furnace@10,0,station:Furnace@1,0,station:Furnace@2,0,station:Furnace@1,1",
            $"BSTN-k4-rank. RankForSmelt strictly orders confirmed idle < StateKnown=false synced < confirmed busy < blocked: {order}");
    }

    static void TestBaseGonePriority()
    {
        const long T0 = 60_000_000;
        var board = new ShareBoard();
        string key = "station:SalvageAndRepairStation@2,1";
        board.MarkGone(key, T0);
        bool olderGone = board.IsGoneAfter(key, (T0 / 1000L - 5) * 1000L);
        bool exactGone = board.IsGoneAfter(key, T0);
        bool newerAlive = !board.IsGoneAfter(key, (T0 / 1000L + 5) * 1000L);
        bool emptyFalse = !board.IsGoneAfter("", T0);
        Program.Check(olderGone && exactGone && newerAlive && emptyFalse,
            "BSTN-gone-priority. ShareBoard.IsGoneAfter prioritizes base teardown over older personal memory while allowing newer sightings");
    }

    static void TestFirstRepairBoardSuppression()
    {
        var mats = new List<FirstRepairMat>
        {
            new FirstRepairMat { Item = "Wood", Need = 5, Bag = 10, Shared = 0 },
            new FirstRepairMat { Item = "CopperBar", Need = 5, Bag = 10, Shared = 0 },
        };
        var fWithBoard = new FirstRepairFacts
        {
            LedgerKnown = true, EverPlaced = false, Trigger = "plan_done", BaseSet = true, Near = true,
            Mats = mats, BoardStationInBase = true,
        };
        var fWithoutBoard = new FirstRepairFacts
        {
            LedgerKnown = true, EverPlaced = false, Trigger = "plan_done", BaseSet = true, Near = true,
            Mats = mats, BoardStationInBase = false,
        };
        var pWith = AIFirstRepairRules.Decide(fWithBoard);
        var pWithout = AIFirstRepairRules.Decide(fWithoutBoard);
        Program.Check(pWith.Form == '\0' && pWithout.Form == 'F',
            $"BSTN-firstrepair. EverPlaced=false with BoardStationInBase=true suppresses duplicate first proposal ('{pWith.Why}'), while false still proposes F");
    }

    static void TestClassificationDeferredSafety()
    {
        const long T0 = 70_000_000;
        var board = new ShareBoard();
        var st = new BaseStationState();
        string kFur = "station:Furnace@2,1";
        string kRep = "station:SalvageAndRepairStation@-2,1";
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>
        {
            Scan("Furnace", 2, 1, T0, process: true),
            Scan("SalvageAndRepairStation", -2, 1, T0),
        }, true, (x, y) => true, BaseOf, T0, settled: true);

        // Three consecutive scans while DB/prefab classification is deferred (empty or partial) must never increment Missed, ZeroReads, or MarkGone.
        bool deferredKept = true;
        for (int i = 1; i <= 3; i++)
        {
            long t = T0 + 2000L * i;
            var partialScan = i == 2 ? new List<BoardStation> { Scan("Furnace", 2, 1, t, process: true) } : new List<BoardStation>();
            var r = AIBaseStationSync.Apply(board, st, Main, partialScan, true, (x, y) => true, BaseOf, t, settled: true, classificationDeferred: true);
            deferredKept &= r.Deferred
                && st.Get(Main).ZeroReads == 0
                && board.Stations.ContainsKey(kFur) && board.Stations.ContainsKey(kRep)
                && st.Row(kFur).Missed == 0 && st.Row(kRep).Missed == 0
                && board.Gone.Count == 0;
        }

        // Once classification is ready, real presence refreshes rows and real teardown removes after MissedToRemove(2).
        var readyOk = AIBaseStationSync.Apply(board, st, Main, new List<BoardStation>
        {
            Scan("Furnace", 2, 1, T0 + 8000, process: true),
            Scan("SalvageAndRepairStation", -2, 1, T0 + 8000),
        }, true, (x, y) => true, BaseOf, T0 + 8000, settled: true, classificationDeferred: false);
        var miss1 = AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { Scan("Furnace", 2, 1, T0 + 10_000, process: true) }, true, (x, y) => true, BaseOf, T0 + 10_000, settled: true, classificationDeferred: false);
        var miss2 = AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { Scan("Furnace", 2, 1, T0 + 12_000, process: true) }, true, (x, y) => true, BaseOf, T0 + 12_000, settled: true, classificationDeferred: false);
        bool teardownWorksAfterReady = !readyOk.Deferred && miss1.Missed.Contains(kRep) && miss2.Removed.Contains(kRep) && !board.Stations.ContainsKey(kRep) && board.Gone.ContainsKey(kRep);

        Program.Check(deferredKept && teardownWorksAfterReady,
            "BSTN-defer. 3 consecutive classificationDeferred scans preserve rows with Missed=0 and Gone=0; normal teardown resumes when DB is ready");
    }

    static void TestBoardOnlyCraftStationPlanShortAndTeardown()
    {
        const long T0 = 80_000_000;
        var board = new ShareBoard();
        var st = new BaseStationState();
        string benchKey = "station:WoodenWorkBench@2,0";
        AIBaseStationSync.Apply(board, st, Main, new List<BoardStation> { Scan("WoodenWorkBench", 2, 0, T0) }, true, (x, y) => true, BaseOf, T0, settled: true);

        // Personal memory has NO WoodenWorkBench; board alone knows it.
        var emptyPersonal = new List<(string Key, string Kind, int X, int Y, long SeenUnix)>();
        AIBaseStationSync.BuildReportStationViews(emptyPersonal, board, BaseOf, out var livePersonal, out var planUnion);
        bool unionHasBoardBench = livePersonal.Count == 0 && planUnion.Count == 1 && planUnion[0].Key == benchKey;

        // Near-station chest beside the board-only crafting station holds Wood=10 -> PlanShort and Materials agree on 10 (not 0).
        var chests = new List<StockChest>
        {
            new StockChest { Key = "chest:3,0", X = 3, Y = 0, Opened = true, Items = new Dictionary<string, int> { ["Wood"] = 10 } },
        };
        var nearPart = AIStockScope.Part(AIStockScope.NearKey(benchKey), AIStockScope.NearLabel(AIStockScope.NearKind.Craft), AIStockScope.Near(chests, planUnion[0].X, planUnion[0].Y), false);
        int nearWood = nearPart.Count("Wood");

        // Real PlanShortGather forwards f.PlanStations (the union including board-only base stations) into PlanWorldReadOnly.
        var psWorld = new PlanWorld
        {
            ChestRange = 10,
            Craft = (item, where) => item == "WoodBridge" && where == benchKey
                ? new PlanCraftCost { OutPerCall = 1, Costs = new List<(string item, int amount)> { ("Wood", 5) } }
                : null,
        };
        psWorld.NearStation[benchKey + "|Wood"] = nearWood;
        PlanShortScene.AIPlanner.Reset(psWorld);
        PlanShortScene.AIPlanner.S.Plan.Set("llm:m8#1", new List<PlanStep> { new PlanStep("craft", "WoodBridge", 2, benchKey) });
        var rf = new PlanShortScene.ReportFacts
        {
            MemoryStations = new List<PlanShortScene.AIMemory.Station>(),
            PlanStations = new List<PlanShortScene.AIMemory.Station> { new PlanShortScene.AIMemory.Station() },
        };
        string shortBeforeTeardown = PlanShortScene.AIPlanner.PlanShortGather(new PlanShortScene.World(), new PlanShortScene.Entity(), rf);
        bool forwardedPlanStations = ReferenceEquals(PlanShortScene.AIPlanner.LastMemStations, rf.PlanStations) && string.IsNullOrEmpty(shortBeforeTeardown);

        // After teardown (MarkGone newer than personal memory), station disappears from livePersonal (places), planUnion (PlanShort), BaseStationKeys (team.base), and candidates.
        var oldPersonal = new List<(string Key, string Kind, int X, int Y, long SeenUnix)>
        {
            (benchKey, "WoodenWorkBench", 2, 0, T0 / 1000L),
        };
        board.MarkGone(benchKey, T0 + 10_000);
        AIBaseStationSync.BuildReportStationViews(oldPersonal, board, BaseOf, out var personalAfterGone, out var unionAfterGone);
        var keysAfterGone = AIBaseStationSync.BaseStationKeys(board, BaseOf);
        bool goneEverywhere = personalAfterGone.Count == 0 && unionAfterGone.Count == 0 && !keysAfterGone.Contains(benchKey) && board.IsGoneAfter(benchKey, T0);

        Program.Check(unionHasBoardBench && nearWood == 10 && forwardedPlanStations && goneEverywhere,
            $"BSTN-planshort-teardown. board-only bench nearWood={nearWood}, forwardedPlanStations={forwardedPlanStations}, goneEverywhere={goneEverywhere}");
    }

    static void TestWiring()
    {
        string sync = Src("Core/AIBaseStationSync.cs");
        string stock = Src("AIBaseStock.cs");
        string cook = Src("AICook.cs");
        string share = Src("AIShare.cs");
        string wb = Src("AIShare.WorldBoard.cs");
        string craft = Src("AICraft.cs");
        string smelt = Src("AISmelt.cs");
        string cookShare = Src("AICook.Share.cs");
        string first = Src("AIFirstRepair.cs");
        string maint = Src("AIMaintenance.cs");
        string salv = Src("AIMaintenance.Salvage.cs");
        string mfacts = Src("AIMaintenance.Facts.cs");
        string rgather = Src("AIReportGather.cs");
        string pshort = Src("AIPlanner.PlanShort.cs");

        bool syncOk = sync.Contains("AIBaseStock.MissedToRemove") && sync.Contains("AIBaseStock.ZeroReadsToTrust")
            && !sync.Contains("const int MissedToRemove") && !sync.Contains("const int ZeroReadsToTrust")
            && sync.Contains("board.MarkGone(")
            && sync.Contains("bool classificationDeferred = false");
        int potIdx = cook.IndexOf("public static bool IsPotItem(", StringComparison.Ordinal);
        string potBody = potIdx >= 0 ? cook.Substring(potIdx, Math.Min(600, cook.Length - potIdx)) : "";
        bool cookDbOk = cook.Contains("public static bool IsDbReady(World server)")
            && potBody.Contains("if (server == null || !Bank(server, out _)) return false;")
            && potBody.Contains("catch { return false; }");
        bool stockOk = stock.Contains("public static readonly BaseStationState StationState = new BaseStationState();")
            && stock.Contains("AIBaseStationSync.Apply(")
            && stock.Contains("AIBaseStationSync.Prune(")
            && stock.Contains("AIBaseStationSync.GoneReread(")
            && stock.Contains("PugDatabase.GetObjectInfo(id) == null || !AICook.IsDbReady(server)")
            && stock.Contains("StationClass.Defer")
            && stock.Contains("deferredBases.Contains(b.Id)")
            && stock.Contains("CraftingType.Cattle")
            && stock.Contains("AIShare.Board.Stations.Values")
            && !stock.Contains("AIFirstRepair.Seen");
        bool shareOk = share.Contains("AIBaseStockReader.StationState.Clear();") && share.Contains("AIBaseStockReader.Hold.Clear();")
            && wb.Contains("AIBaseStationSync.BaseStationKeys(Board, AIBaseStockReader.BaseOf)")
            && wb.Contains("public static bool IsBaseGone(")
            && wb.Contains("public static List<BoardStation> BaseBoardStations(");
        bool consumersOk = craft.Contains("KnownMemoryAndBaseStations(") && craft.Contains("AIShare.BaseBoardStations(") && craft.Contains("AIShare.IsBaseGone(")
            && smelt.Contains("AIShare.BaseBoardStations(") && smelt.Contains("AIShare.IsBaseGone(")
            && cookShare.Contains("AIShare.IsBaseGone(")
            && first.Contains("f.BoardStationInBase = rs != null && rs.BoardStationInBase;")
            && rgather.Contains("F.PlanStations = planStations;")
            && rgather.Contains("AIShare.IsBaseGone(key, m.seenUnix)")
            && rgather.Contains("AIShare.BaseBoardStations(s => !s.Pot)")
            && pshort.Contains("f.PlanStations ?? f.MemoryStations");
        bool maintOk = maint.Contains("KnownStationsFor(World world, Entity player, string mode)")
            && maint.Contains("AIBaseStockReader.BaseOf(b.X, b.Y) != null")
            && maint.Contains("AIShare.IsBaseGone(")
            && salv.Contains("KnownStationsFor(world, player, \"salvage\")")
            && mfacts.Contains("KnownStationsFor(world, player, \"repair\")")
            && !mfacts.Contains("AIShare.Board.Stations.Values");

        Program.Check(syncOk && cookDbOk && stockOk && shareOk && consumersOk && maintOk,
            $"BSTN-wiring. sync={syncOk} cookDb={cookDbOk} stock={stockOk} share={shareOk} consumers={consumersOk} maint={maintOk}");
    }
}
