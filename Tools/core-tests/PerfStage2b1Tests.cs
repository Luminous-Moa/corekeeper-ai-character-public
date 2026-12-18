using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

// Stage 2-b1 checks: offline disk door cache, travel hooked M fields + MCheck throttling,
// 120Hz planner value comparisons, AIJournal lazy promotion + AIJournalMirror,
// expedition bounds and order preservation, AIFrameProf scope/frame split, and pure report fast paths.
public static class PerfStage2b1Tests
{
    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static void Check(bool ok, string msg) => Program.Check(ok, msg);

    public static void Run()
    {
        CheckDiskDoorCache();
        CheckTravelHooksAndMCheck();
        CheckPlannerHotPath();
        CheckJournalLazyAndMirror();
        CheckExpeditionBounds();
        CheckFrameProfSplit();
        CheckReportPureFastPaths();
    }

    static void CheckDiskDoorCache()
    {
        // SharedEdgeDiskCache 3-tuple invalidation & offline exclusion semantics
        var cache = new SharedEdgeDiskCache<List<(int x, int y)>>();
        int scans = 0;
        IEnumerable<KeyValuePair<string, List<(int x, int y)>>> Scan(string w)
        {
            scans++;
            yield return new KeyValuePair<string, List<(int x, int y)>>("m1", new List<(int, int)> { (1, 2), (3, 4) });
            yield return new KeyValuePair<string, List<(int x, int y)>>("m2", new List<(int, int)> { (3, 4), (5, 6) });
        }
        var liveNone = new List<(string, string, List<(int, int)>, bool)>();
        var off1 = cache.OfflineDiskPlans("w1", liveNone, Scan);
        int ver1 = cache.MutationVer;
        var off2 = cache.OfflineDiskPlans("w1", liveNone, Scan);
        var liveM1 = new List<(string, string, List<(int, int)>, bool)> { ("m1", "w1", null, false) };
        var offM1Live = cache.OfflineDiskPlans("w1", liveM1, Scan);
        bool dropped = cache.DropDiskMember("m2");
        int ver2 = cache.MutationVer;
        var offAfterDrop = cache.OfflineDiskPlans("w1", liveNone, Scan);
        cache.SyncWorld("w2");
        int ver3 = cache.MutationVer;
        Check(scans == 1 && off1.Count == 2 && off2.Count == 2 && offM1Live.Count == 1 && offM1Live[0].memberId == "m2"
            && dropped && ver2 > ver1 && offAfterDrop.Count == 1 && offAfterDrop[0].memberId == "m1" && ver3 > ver2,
            "S2B1-1: SharedEdgeDiskCache scans once per world, excludes loaded members regardless of planActive, and bumps MutationVer on drop/world switch");

        string shared = Src("AIEdge.Shared.cs");
        Check(shared.Contains("private static HashSet<int2> _diskDoorSet;")
            && shared.Contains("private static List<int2> _diskDoorOrder;")
            && shared.Contains("int ver = PlanMutationVer;")
            && shared.Contains("int sig = LiveStatesSignature(worldId);")
            && shared.Contains("_diskDoorSet = null;\n        _diskDoorOrder = null;")
            && shared.Contains("if (_diskDoorSet.Count == 0) return false;")
            && shared.Contains("return _diskDoorSet.Contains(t) && !IsWalkDoorTile(t);")
            && shared.Contains("if (!IsWalkDoorTile(d)) yield return d;"),
            "S2B1-1 wiring: AIEdge.Shared caches offline disk doors by (world, PlanMutationVer, LiveStatesSignature), invalidates on mutation, preserves first-seen order, and evaluates !IsWalkDoorTile live");
    }

    static void CheckTravelHooksAndMCheck()
    {
        // AIMapWhy.Note / NoteTileset including tileset 0 preservation and removal
        var why = new Dictionary<AITravelRules.Cell, byte>();
        var ts = new Dictionary<AITravelRules.Cell, byte>();
        var cell = new AITravelRules.Cell(7, -3);
        bool w1 = AIMapWhy.Note(why, cell, walk: false, code: AIMapWhy.Wall);
        bool t1 = AIMapWhy.NoteTileset(ts, cell, walk: false, why: AIMapWhy.Wall, tileset: AIMapWhy.ClampTileset(0));
        bool t1Same = AIMapWhy.NoteTileset(ts, cell, walk: false, why: AIMapWhy.Wall, tileset: 0);
        bool hasZero = ts.TryGetValue(cell, out byte stored0) && stored0 == 0;
        bool w2 = AIMapWhy.Note(why, cell, walk: true, code: AIMapWhy.Walk);
        bool t2 = AIMapWhy.NoteTileset(ts, cell, walk: true, why: AIMapWhy.Walk, tileset: AIMapWhy.UnknownTileset);
        Check(w1 && t1 && !t1Same && hasZero && w2 && t2 && !why.ContainsKey(cell) && !ts.ContainsKey(cell),
            "S2B1-2: AIMapWhy preserves tileset 0 as a valid entry and reports independent change/removal flags");

        string ws = Src("AIWState.cs"), tr = Src("AITravel.cs");
        Check(ws.Contains("\"AITravel.State.Why\"") && ws.Contains("\"AITravel.State.Tileset\"") && ws.Contains("\"AITravel.State.OverGround\"")
            && ws.Contains("public static void RequestFull(AIAgent agent, string field)")
            && ws.Contains("w.PreSynced[hi] = false;") && ws.Contains("w.PreRef[hi] = null;")
            && ws.Contains("public const int LargeMCheckThreshold = 4096;")
            && ws.Contains("public const int LargeMCheckStride = 16;")
            && ws.Contains("mcheck-full.on")
            && ws.Contains("ShouldRunMCheck(f.MCount[i] > LargeMCheckThreshold, checkPass, IsMCheckFullOn())")
            && ws.Contains("ShouldRunMCheck(AIWText.CountOf(live) > LargeMCheckThreshold, checkPass, IsMCheckFullOn())"),
            "S2B1-2 wiring: AIWState hooks Why/Tileset/OverGround, exposes RequestFull for Clear/Fill invalidation, and throttles MCheck on >4096 fields every 16 passes unless mcheck-full.on");

        Check(tr.Contains("RequestTravelHooksFull();")
            && tr.Contains("if (ogChanged) { if (AISceneLog.On) AIWState.Note(\"AITravel.State.OverGround\", key, og ? \"1\" : null, isSet: true); }")
            && tr.Contains("if (whyChanged) { if (AISceneLog.On) AIWState.Note(\"AITravel.State.Why\", key, s.Why.TryGetValue(key, out byte storedWhy) ? (object)storedWhy : null); }")
            && tr.Contains("if (tsChanged) { if (AISceneLog.On) AIWState.Note(\"AITravel.State.Tileset\", key, s.Tileset.TryGetValue(key, out byte storedTs) ? (object)storedTs : null); }"),
            "S2B1-2 wiring: AITravel notes Map/OverGround(isSet:true)/Why/Tileset(preserving 0) independently and invalidates on Clear/Fill");
    }

    static void CheckPlannerHotPath()
    {
        var si = new StationIntentState();
        Check(!si.MatchesRowKey("s1", 0, 2, true, 1, "host", false, "", 0), "S2B1-3: fresh StationIntentState row key is invalid");
        si.SetRowKey("s1", 0, 2, true, 1, "host", false, "", 0);
        Check(si.MatchesRowKey("s1", 0, 2, true, 1, "host", false, "", 0), "S2B1-3: identical StationIntent row key matches");
        Check(!si.MatchesRowKey("s2", 0, 2, true, 1, "host", false, "", 0)
            && !si.MatchesRowKey("s1", 1, 2, true, 1, "host", false, "", 0)
            && !si.MatchesRowKey("s1", 0, 3, true, 1, "host", false, "", 0)
            && !si.MatchesRowKey("s1", 0, 2, false, 1, "host", false, "", 0)
            && !si.MatchesRowKey("s1", 0, 2, true, 2, "host", false, "", 0)
            && !si.MatchesRowKey("s1", 0, 2, true, 1, "plan", false, "", 0)
            && !si.MatchesRowKey("s1", 0, 2, true, 1, "host", true, "", 0)
            && !si.MatchesRowKey("s1", 0, 2, true, 1, "host", false, "Workbench:1", 0)
            && !si.MatchesRowKey("s1", 0, 2, true, 1, "host", false, "", 1),
            "S2B1-3: changing any StationIntent signature component invalidates fast-path match");
        si.Clear();
        Check(!si.MatchesRowKey("s1", 0, 2, true, 1, "host", false, "", 0), "S2B1-3: Clear resets StationIntent row key");

        string share = Src("AIPlanner.Share.cs"), station = Src("AIPlanner.StationIntent.cs");
        Check(share.Contains("bool sameSig = S._shareWalkIndex == idx && S._shareWalkCount == cnt && string.Equals(S._shareWalkSource, src, StringComparison.Ordinal);")
            && share.Contains("S._shareWalkSig = $\"{src}|{idx}|{cnt}\";"),
            "S2B1-3 wiring: ShareWalkTick uses 3-field value comparison and keeps _shareWalkSig synced on publish");
        Check(station.Contains("private static string SiSig()")
            && station.Contains("|{(AIBasePlan.On ? 1 : 0)}|")
            && station.Contains("if (at == SiAt.Set) { StationIntentRow(server, player, ms); si.RowSig = SiSig(); SyncSiRowKey(si); si.SetCredit(p?.Source, p?.Credit); }")
            && station.Contains("if (withinRefresh && si.MatchesRowKey(planSrc, planIdx, planCnt, goalReal, goalKind, goalSrc, basePlanOn, defSig, placedCnt))"),
            "S2B1-3 wiring: StationIntent syncs row key on Set and Tick, includes AIBasePlan.On in SiSig, and checks value key before string assembly");
    }

    static void CheckJournalLazyAndMirror()
    {
        // Live journal (KeepRevs > 0): single-rev lazy promotion & same-rev in-place update/delete
        var live = new AIJournal { KeepRevs = 4 };
        Check(live.Apply(1, "f|a", "v1") && live.HistoryEntries == 0 && live.Current("f|a") == "v1" && live.At("f|a", 0) == null && live.At("f|a", 1) == "v1",
            "S2B1-4: KeepRevs > 0 first insert stays in _now without allocating _hist");
        Check(live.Apply(1, "f|a", "v1b") && live.HistoryEntries == 0 && live.Current("f|a") == "v1b" && live.At("f|a", 1) == "v1b",
            "S2B1-4: same-rev overwrite stays unpromoted in _now");
        Check(live.Apply(1, "f|temp", "x") && live.Apply(1, "f|temp", null) && live.HistoryEntries == 0 && !live.Has("f|temp") && live.At("f|temp", 1) == null,
            "S2B1-4: same-rev delete removes from _now without allocating _hist");
        Check(live.Apply(2, "f|a", "v2") && live.HistoryEntries == 2 && live.At("f|a", 1) == "v1b" && live.At("f|a", 2) == "v2",
            "S2B1-4: cross-rev update promotes previous and new values to _hist");
        Check(live.Apply(3, "f|b", "only") && live.Apply(4, "f|a", null), "S2B1-4: cross-rev delete and second single-rev key");
        var at3 = live.EntriesAt(3, "f|");
        var at4 = live.EntriesAt(4, "f|");
        Check(at3.Count == 2 && at3[0].Key == "f|a" && at3[0].Value == "v2" && at3[1].Key == "f|b" && at3[1].Value == "only"
            && at4.Count == 1 && at4[0].Key == "f|b" && at4[0].Value == "only" && live.At("f|a", 3) == "v2" && live.At("f|a", 4) == null,
            "S2B1-4: KeepRevs > 0 At and EntriesAt return both promoted and single-rev keys accurately");
        // Verify ContentHash matches reference KeepRevs == 0 journal with identical operations
        var full = new AIJournal { KeepRevs = 0 };
        full.Apply(1, "f|a", "v1"); full.Apply(1, "f|a", "v1b"); full.Apply(1, "f|temp", "x"); full.Apply(1, "f|temp", null);
        full.Apply(2, "f|a", "v2"); full.Apply(3, "f|b", "only"); full.Apply(4, "f|a", null);
        Check(live.ContentHash == full.ContentHash && live.HashAt(4, out ulong hl) && full.HashAt(4, out ulong hf) && hl == hf,
            "S2B1-4: lazy-promoted live journal produces identical ContentHash and HashAt as full history journal");

        // Replay journal (KeepRevs == 0): single-rev key preserved before Reset
        var replay = new AIJournal { KeepRevs = 0 };
        replay.Apply(1, "field|single", "before_reset");
        replay.Reset(5);
        replay.Apply(5, "field|after", "new_val");
        var preResetEntries = replay.EntriesAt(1, "field|");
        Check(replay.KnownAt(1) && replay.At("field|single", 1) == "before_reset" && replay.At("field|single", 5) == null
            && preResetEntries.Count == 1 && preResetEntries[0].Key == "field|single" && preResetEntries[0].Value == "before_reset",
            "S2B1-4: KeepRevs == 0 preserves single-rev keys across Reset for At and EntriesAt");

        // AIJournalMirror byte-for-byte header parity against AIJournals
        var refJ = new AIJournals { KeepRevs = 256 };
        var mir = new AIJournalMirror();
        var lines = new List<AIJournal.Line>
        {
            new AIJournal.Line { Kind = "tile", Rev = 1, Reset = true, Changes = { new KeyValuePair<string, string>("1,2", "1.0"), new KeyValuePair<string, string>("3,4", "2.1") } },
            new AIJournal.Line { Kind = "tile", Rev = 2, Changes = { new KeyValuePair<string, string>("1,2", null), new KeyValuePair<string, string>("5,6", "3.0") } },
            new AIJournal.Line { Kind = "tile", Rev = 3 },
            new AIJournal.Line { Kind = "mem", Agent = "a1", Rev = 1, Reset = true, Changes = { new KeyValuePair<string, string>("m|k1", "10"), new KeyValuePair<string, string>("m|k2", "20") } },
            new AIJournal.Line { Kind = "mem", Agent = "a1", Rev = 2, Changes = { new KeyValuePair<string, string>("m|k1", "11") } },
            new AIJournal.Line { Kind = "state", Agent = "a1", Rev = 1, Reset = true, Changes = { new KeyValuePair<string, string>("s:x", "1") } },
            new AIJournal.Line { Kind = "state", Agent = "a1", Rev = 2, Reset = true, Changes = { new KeyValuePair<string, string>("s:y", "2") } },
        };
        foreach (var l in lines) { refJ.Apply(l); mir.Apply(l); }
        string HeaderOf(AIJournal j, string kind, string agent)
        {
            var h = new AIJournal.Line { Kind = kind, Agent = agent, Rev = j.Rev, Reset = true };
            h.Changes.AddRange(j.Entries());
            return h.ToJson();
        }
        string HeaderOfM(AIJournalMirror.Table t, string kind, string agent)
        {
            var h = new AIJournal.Line { Kind = kind, Agent = agent, Rev = t.Rev, Reset = true };
            h.Changes.AddRange(t.Entries());
            return h.ToJson();
        }
        Check(mir.Tiles.Base == refJ.Tiles.Base && mir.Tiles.Rev == refJ.Tiles.Rev
            && HeaderOfM(mir.Tiles, "tile", "") == HeaderOf(refJ.Tiles, "tile", "")
            && HeaderOfM(mir.Mem["a1"], "mem", "a1") == HeaderOf(refJ.Mem["a1"], "mem", "a1")
            && HeaderOfM(mir.State["a1"], "state", "a1") == HeaderOf(refJ.State["a1"], "state", "a1"),
            "S2B1-4: AIJournalMirror matches AIJournals Base/Rev/Entries and Reset header JSON byte-for-byte");
    }

    static void CheckExpeditionBounds()
    {
        var led = new ExpeditionLedger();
        for (int i = 0; i < 300; i++)
        {
            string f = "fact-" + i;
            bool should = led.ShouldReport(f);
            if (!should) throw new InvalidOperationException("unexpected duplicate " + f);
            led.Sent(i + 1, new[] { f });
            led.Accepted(i + 1);
        }
        led.Sent(999, new[] { "lost-fact" });
        led.Lost(999);
        var ledFields = typeof(ExpeditionLedger).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        bool singleReviewedField = ledFields.All(f => f.Name != "reviewedOrder")
            && ledFields.Any(f => f.Name == "reviewed" && f.FieldType == typeof(List<string>));
        Check(singleReviewedField
            && led.ReviewedCount == ExpeditionLedger.MaxReviewed
            && !led.Reviewed("fact-0") && led.Reviewed("fact-299")
            && !led.ShouldReport("fact-0") && !led.ShouldReport("fact-299")
            && !led.Reviewed("lost-fact"),
            "S2B1-6: ExpeditionLedger bounds reviewed in a single FIFO List without duplicate scene serialization while keeping reported intact");

        var g1 = new object(); var g2 = new object();
        var goalMap = new Dictionary<object, long> { [g1] = 10, [g2] = 20 };
        ExpeditionPruning.KeepOnlyGoal(goalMap, g2);
        var orderMap = new Dictionary<string, long>(StringComparer.Ordinal) { ["1|Wood"] = 5, ["2|Tin"] = 7, ["3|CopperOre"] = 9, ["4|IronOre"] = 11 };
        ExpeditionPruning.PruneMissingOrders(orderMap, id => id == 2 || id == 4);
        orderMap["5|GoldOre"] = 13;
        orderMap["6|ScarletOre"] = 15;
        var orderKeys = orderMap.Keys.ToList();
        bool orderPreserved = orderKeys.Count == 4
            && orderKeys[0] == "2|Tin" && orderKeys[1] == "4|IronOre"
            && orderKeys[2] == "5|GoldOre" && orderKeys[3] == "6|ScarletOre";
        var workMap = new Dictionary<object, int>();
        var workQ = new Queue<object>();
        var w0 = new object(); var w1 = new object(); var w2 = new object();
        workMap[w0] = 0; workQ.Enqueue(w0);
        workMap[w1] = 1; workQ.Enqueue(w1);
        workMap[w2] = 2; workQ.Enqueue(w2);
        ExpeditionPruning.PruneOldWork(workMap, workQ, w0, 2);
        Check(goalMap.Count == 1 && goalMap[g2] == 20
            && workMap.Count == 2 && workMap.ContainsKey(w0) && !workMap.ContainsKey(w1) && workMap.ContainsKey(w2)
            && orderPreserved,
            "S2B1-6: ExpeditionPruning drops completed goals, bounds Work FIFO while preserving current, and preserves insertion order across PruneMissingOrders + subsequent inserts");
    }

    static void CheckFrameProfSplit()
    {
        AIAllocMeter.ResolveSources("thread", false, out string sT, out string fT, out string nT);
        AIAllocMeter.ResolveSources("heap", false, out string sH0, out string fH0, out string nH0);
        AIAllocMeter.ResolveSources("heap", true, out string sH1, out string fH1, out string nH1);
        AIAllocMeter.ResolveSources(null, false, out string sN, out string fN, out string nN);
        Check(sT == "thread" && fT == "thread" && nT == "thread"
            && sH0 == null && fH0 == "heap" && nH0 == "frame-heap"
            && sH1 == "heap" && fH1 == "heap" && nH1 == "heap"
            && sN == null && fN == null && nN == "off",
            "S2B1-7: AIAllocMeter.ResolveSources disables per-scope heap sampling by default while preserving frame-heap GCSTAT");

        var sw = new AISectionWindow(2);
        sw.AddFrame(1, new[] { 1.5 }, new[] { 1 }, new[] { 0L });
        string secLine = sw.LineAndReset(30, 1, new[] { "brain" }, new[] { true }, sH0);
        var gw = new AIGcWindow();
        gw.Frame(10.0, 16.0, 0, 1024 * 1024);
        string gcLine = gw.LineAndReset(30, fH0, 100L * 1024 * 1024);
        bool secMatch = secLine.EndsWith("| alloc: off", StringComparison.Ordinal);
        bool gcMatch = Regex.IsMatch(gcLine, @"GCSTAT \d+s: n=\d+ frames=\d+ gcFrameMs=[\d.]+/[\d.]+ gapS=[\d.]+/[\d.]+ allocMB/s=([\d.]+|-)\((\w+)\) usedMB=(\d+|\?)");
        Check(secMatch && gcMatch && gcLine.Contains("(heap)"),
            $"S2B1-7: SECTIONS emits 'off' and GCSTAT emits '(heap)' compatible with perfcut.mjs \\w+ parser ({secLine} | {gcLine})");
    }

    static void CheckReportPureFastPaths()
    {
        // Esc 0-alloc fast path & byte-for-byte parity
        string clean = "CopperOre 12, 본 기지 (0,0)";
        Check(ReferenceEquals(AIReportStock.Esc(clean), clean), "S2B1-10: Esc returns original string reference when no escaping needed");
        string RefEsc(string s)
        {
            var t = (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
            for (int i = 0; i < t.Length; i++)
                if (t[i] < ' ')
                {
                    var c = t.ToCharArray();
                    for (int j = i; j < c.Length; j++) if (c[j] < ' ') c[j] = ' ';
                    return new string(c);
                }
            return t;
        }
        string[] samples = { null, "", "plain", "a\"b\\c\nd\re\tf\0g\x1fh", "\"\\\"", "\n\r\t", "한글 \"테스트\" \\경로\n줄바꿈" };
        bool escAll = samples.All(x => AIReportStock.Esc(x) == RefEsc(x));
        Check(escAll, "S2B1-10: Esc matches legacy implementation across all control/escape/null/unicode inputs");

        // PlacesFields lazy formatting byte-for-byte parity against eager formatting (both slim=true and slim=false)
        long nowUnix = 10000;
        var pf = new PlacesFacts
        {
            MeX = 0f, MeZ = 0f, BaseText = "(0,0)", BaseX = 2, BaseY = -1, EdgePlanActive = true,
            StandMain = false, StandX = 50, StandY = 50, FarmCount = 12, FarmMinDist = 7f,
            Outposts = { new PlaceOutpostFact { Id = "base:50,50", By = "", X = 50, Y = 50 }, new PlaceOutpostFact { Id = "base:-30,10", By = "Alice", X = -30, Y = 10 } },
            Pots =
            {
                new PlacePotFact { Id = "CookingPot", X = 3, Y = 4, InMain = true, Avoid = null, SeenUnix = nowUnix - 45 },
                new PlacePotFact { Id = "CookingPot", X = 5, Y = 6, InMain = false, Avoid = new PotUse { Kind = PotUseKind.Avoid, Cooking = true, By = "Bob" }, SeenUnix = nowUnix - 120 },
                new PlacePotFact { Id = "CookingPot", X = 7, Y = 8, InMain = false, Avoid = new PotUse { Kind = PotUseKind.Use }, SeenUnix = 0 },
            },
            Stations =
            {
                new PlaceStationFact { Id = "Workbench", X = 1, Y = 2, InMain = true, SeenUnix = nowUnix - 10 },
                new PlaceStationFact { Id = "Furnace", X = 8, Y = 9, InMain = false, SeenUnix = nowUnix - 7200 },
            },
            Bosses = { new PlaceBossFact { Id = "Glurch", X = 40, Y = 0, SeenUnix = nowUnix - 300 } },
        };
        string[] oreKinds = { "CopperOre", "TinOre", "IronOre", "GoldOre" };
        for (int i = 0; i < 40; i++)
            pf.Ores.Add(new PlaceOreFact { Ore = oreKinds[i % oreKinds.Length], X = 10 + i * 3, Y = (i % 5) - 2, SeenUnix = i % 2 == 0 ? nowUnix - i * 30 : 0 });
        for (int i = 0; i < 15; i++)
            pf.Waters.Add(new PlaceWaterFact { X = -10 - i * 2, Y = i });

        var world = new ReportWorldFacts { Unix = nowUnix, Places = pf };
        var teamShown = new HashSet<string>(StringComparer.Ordinal) { AIPlaces.ObjectId("station", "Workbench", 1, 2) };

        // Verify lazy lines stay unformatted in BuildPlaceLines
        var built = AIReportWorld.BuildPlaceLines(pf, nowUnix);
        bool lazyUnformatted = built.Where(l => l.Group == "ore" || l.Group == "water").All(l => l.Text == null);

        // Independent golden reference matching a723a3abb places formatting/ordering/more without calling product builders or pickers
        string GoldenPlacesFields(bool slim)
        {
            float Dist(int x, int y) => (float)Math.Sqrt((x - pf.MeX) * (x - pf.MeX) + (y - pf.MeZ) * (y - pf.MeZ));
            string F0(float v) => v.ToString("F0", CultureInfo.InvariantCulture);
            string Ago(long seen)
            {
                if (seen <= 0) return "";
                long sec = nowUnix - seen;
                string w = sec < 60 ? $"{sec}초 전" : sec < 3600 ? $"{sec / 60}분 전" : $"{sec / 3600}시간 전";
                return ", " + w + "에 봄";
            }

            var fixedRows = new List<(float d, string text)>
            {
                (-3f, $"base 본 기지 {pf.BaseText}, {F0(Dist(pf.BaseX, pf.BaseY))}칸{(pf.EdgePlanActive ? ", 둘레 있음" : "")}{(pf.StandMain ? "" : $" — 지금 전초기지 ({pf.StandX},{pf.StandY}) 안이라 base·where 없는 place는 그 전초기지에 놓음")}"),
                (-2f, $"core 코어 구역 귀환 지점 (0,0), {F0(Dist(0, 0))}칸"),
                (-1f, $"farm 공용 밭 {pf.FarmCount}칸, {F0(pf.FarmMinDist)}칸"),
            };
            foreach (var ob in pf.Outposts)
            {
                float od = Dist(ob.X, ob.Y);
                fixedRows.Add((-2.5f + od / 1e6f, $"{ob.Id} 전초기지({(string.IsNullOrEmpty(ob.By) ? "호스트" : ob.By)}가 정함), {F0(od)}칸{(!pf.StandMain && pf.StandX == ob.X && pf.StandY == ob.Y ? ", 지금 이 안" : "")}"));
            }
            fixedRows.Sort((a, b) => a.d.CompareTo(b.d));

            var otherRows = new List<(float d, string text)>();
            var potTiles = new HashSet<(int, int)>();
            foreach (var pot in pf.Pots)
            {
                potTiles.Add((pot.X, pot.Y));
                float d = Dist(pot.X, pot.Y);
                string extra = pot.Avoid == null ? "" : ", " + (pot.Avoid.Why ?? "");
                otherRows.Add((d, $"pot:{pot.Id}@{pot.X},{pot.Y} 요리 솥, {F0(d)}칸{(pot.InMain ? ", 기지 안" : "")}{extra}{Ago(pot.SeenUnix)}"));
            }
            foreach (var st in pf.Stations)
            {
                if (potTiles.Contains((st.X, st.Y))) continue;
                string sk = $"station:{st.Id}@{st.X},{st.Y}";
                if (teamShown.Contains(sk)) continue;
                float d = Dist(st.X, st.Y);
                otherRows.Add((d, $"{sk} 제작대, {F0(d)}칸{(st.InMain ? ", 기지 안" : "")}{Ago(st.SeenUnix)}"));
            }
            foreach (var b in pf.Bosses)
            {
                float d = Dist(b.X, b.Y);
                otherRows.Add((d, $"boss:{b.Id}@{b.X},{b.Y} 보스, {F0(d)}칸{Ago(b.SeenUnix)}"));
            }
            otherRows.Sort((a, b) => a.d.CompareTo(b.d));

            var oreRows = pf.Ores.Select(o => (d: Dist(o.X, o.Y), sub: o.Ore, text: $"ore:{o.Ore}@{o.X},{o.Y} 광석 벽, {F0(Dist(o.X, o.Y))}칸{Ago(o.SeenUnix)}")).ToList();
            oreRows.Sort((a, b) => a.d.CompareTo(b.d));
            var waterRows = pf.Waters.Select(w => (d: Dist(w.X, w.Y), text: $"water:{w.X},{w.Y} 아는 물, {F0(Dist(w.X, w.Y))}칸")).ToList();
            waterRows.Sort((a, b) => a.d.CompareTo(b.d));

            var res = new List<string>();
            var tail = new List<string>();
            var more = new Dictionary<string, int>();
            res.AddRange(fixedRows.Select(r => r.text));
            res.AddRange(otherRows.Select(r => r.text));
            if (!slim)
            {
                res.AddRange(oreRows.Select(r => r.text));
                res.AddRange(waterRows.Select(r => r.text));
            }
            else
            {
                var subOrder = new List<string>();
                var subAll = new Dictionary<string, int>();
                var subKept = new Dictionary<string, int>();
                foreach (var o in oreRows)
                {
                    if (!subAll.ContainsKey(o.sub)) { subOrder.Add(o.sub); subAll[o.sub] = 0; subKept[o.sub] = 0; }
                    subAll[o.sub]++;
                    if (subKept[o.sub] < 6) { res.Add(o.text); subKept[o.sub]++; }
                    else { more.TryGetValue("ore", out int c); more["ore"] = c + 1; }
                }
                foreach (var sub in subOrder)
                    if (subKept[sub] < subAll[sub]) tail.Add($"(ore:{sub} {subAll[sub]}곳 중 가까운 {subKept[sub]}곳만 실음 — 나머지는 기억 검색으로)");

                int wKept = 0;
                foreach (var wt in waterRows)
                {
                    if (wKept < 3) { res.Add(wt.text); wKept++; }
                    else { more.TryGetValue("water", out int c); more["water"] = c + 1; }
                }
                if (wKept < waterRows.Count) tail.Add($"(아는 물 {waterRows.Count}칸 중 가까운 {wKept}칸만 실음 — 나머지는 기억 검색으로)");
                res.AddRange(tail);
            }

            var sb = new StringBuilder();
            sb.Append("\"places\":[");
            for (int i = 0; i < res.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(RefEsc(res[i])).Append('"'); }
            sb.Append("],\"places_more\":{");
            int j = 0;
            foreach (var kv in more) { if (j++ > 0) sb.Append(','); sb.Append($"\"{RefEsc(kv.Key)}\":{kv.Value}"); }
            sb.Append('}');
            return sb.ToString();
        }
        string lazySlim = AIReportWorld.PlacesFields(world, teamShown, slim: true, AIReportStock.Esc);
        string goldenSlim = GoldenPlacesFields(slim: true);
        string lazyFull = AIReportWorld.PlacesFields(world, teamShown, slim: false, AIReportStock.Esc);
        string goldenFull = GoldenPlacesFields(slim: false);
        Check(lazyUnformatted && lazySlim == goldenSlim && lazyFull == goldenFull
            && !lazySlim.Contains("station:Workbench@1,2")
            && lazySlim.Contains("station:Furnace@8,9 제작대, 12칸, 2시간 전")
            && lazySlim.Contains("\"places_more\":{\"ore\":16,\"water\":12}")
            && lazySlim.Contains("ore:CopperOre 10곳 중 가까운 6곳만 실음")
            && lazySlim.Contains("아는 물 15칸 중 가까운 3칸만 실음"),
            "S2B1-10: PlacesFields lazy formatting matches independent a723a3abb golden expectation byte-for-byte in both slim and full modes");
    }
}
