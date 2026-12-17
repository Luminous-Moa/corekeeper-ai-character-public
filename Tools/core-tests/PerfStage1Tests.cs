// Stage 1 performance invariants: travel seen marks, hot-path caches, async record saves, and host wall watch seq.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

public static class PerfStage1Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "PERF-STAGE1 " + what);
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j >= 0 && j < src.Length; j++)
        {
            if (src[j] == '{') depth++;
            else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1);
        }
        return "";
    }

    public static void Run()
    {
        TravelSeenMark();
        SwitchPathCache();
        HostWallWatchSeq();
        AsyncRecordSaveAndWait();
        ShareAndExploreWiring();
        ExpeditionObserveWiring();
        BaseAreaSubProfiling();
        Stage2aLazyWriterAndWiring();
    }

    static void TravelSeenMark()
    {
        var map = new Dictionary<AITravelRules.Cell, bool>();
        var firstSeq = new Dictionary<AITravelRules.Cell, int>();
        int seenSeq = 0;
        int resetGen = 1;

        var cInit = new AITravelRules.Cell(1, 1);
        var cNew1 = new AITravelRules.Cell(2, 1);
        var cNew2 = new AITravelRules.Cell(3, 1);
        var cNever = new AITravelRules.Cell(4, 1);

        // Initial loaded tile (absent from firstSeq -> seq 0)
        map[cInit] = true;
        int mark0Gen = resetGen, mark0Seq = seenSeq;

        // First runtime observation
        bool had1 = map.TryGetValue(cNew1, out _);
        map[cNew1] = true;
        if (!had1) firstSeq[cNew1] = ++seenSeq;
        int mark1Gen = resetGen, mark1Seq = seenSeq;

        // Walk flip on existing keys must preserve initial/first seen sequence
        bool hadInitFlip = map.TryGetValue(cInit, out _);
        map[cInit] = false;
        if (!hadInitFlip) firstSeq[cInit] = ++seenSeq;
        bool hadNew1Flip = map.TryGetValue(cNew1, out _);
        map[cNew1] = false;
        if (!hadNew1Flip) firstSeq[cNew1] = ++seenSeq;

        // Second runtime observation after mark1
        bool had2 = map.TryGetValue(cNew2, out _);
        map[cNew2] = true;
        if (!had2) firstSeq[cNew2] = ++seenSeq;

        Check(AITravelRules.WasKnownAt(mark0Gen, resetGen, mark0Seq, map, firstSeq, cInit)
              && !AITravelRules.WasKnownAt(mark0Gen, resetGen, mark0Seq, map, firstSeq, cNew1)
              && !AITravelRules.WasKnownAt(mark0Gen, resetGen, mark0Seq, map, firstSeq, cNever),
            "P1-1 WasKnownAt: initial loaded tile known at seq 0 even after walk flip; later/unseen tiles false");
        Check(AITravelRules.WasKnownAt(mark1Gen, resetGen, mark1Seq, map, firstSeq, cInit)
              && AITravelRules.WasKnownAt(mark1Gen, resetGen, mark1Seq, map, firstSeq, cNew1)
              && !AITravelRules.WasKnownAt(mark1Gen, resetGen, mark1Seq, map, firstSeq, cNew2),
            "P1-1 WasKnownAt: tile seen before mark1 stays known after walk flip; tile seen after mark1 is false");

        // Unstarted mark (-1) and post-reset generation mismatch
        Check(!AITravelRules.WasKnownAt(-1, resetGen, 0, map, firstSeq, cInit),
            "P1-1 WasKnownAt: unstarted AIWalkStep mark (-1) never matches initial ResetGen (1)");
        resetGen++;
        Check(!AITravelRules.WasKnownAt(mark1Gen, resetGen, mark1Seq, map, firstSeq, cInit)
              && !AITravelRules.WasKnownAt(mark1Gen, resetGen, mark1Seq, map, firstSeq, cNew1),
            "P1-1 WasKnownAt: world reset generation mismatch returns false for every tile");

        string tr = NoComments(Src("AITravel.cs"));
        string ws = NoComments(Src("AIWalkStep.cs"));
        string ensure = Body(tr, "private static State Ensure()");
        string observe = Body(tr, "internal static void ObserveView(");
        Check(!tr.Contains("SnapshotKnown")
              && tr.Contains("public int ResetGen = 1;")
              && tr.Contains("internal static void CaptureSeenMark(out int resetGen, out int seenSeq)")
              && tr.Contains("internal static bool WasKnownAt(int resetGen, int seenSeq, int2 t)")
              && ensure.Contains("s.FirstSeenSeq.Clear(); s.SeenSeq = 0; s.ResetGen++;")
              && observe.Contains("bool hadKey = s.Map.TryGetValue(key, out bool old);")
              && observe.Contains("if (!hadKey) s.FirstSeenSeq[key] = ++s.SeenSeq;"),
            "P1-1 AITravel wiring: SnapshotKnown removed, FirstSeenSeq updated only on !hadKey, Ensure resets gen");
        Check(ws.Contains("private int _seenGenAtStart = -1;")
              && ws.Contains("AITravel.CaptureSeenMark(out _seenGenAtStart, out _seenSeqAtStart);")
              && ws.Contains("private bool KnownAtStart(int2 t) => AITravel.WasKnownAt(_seenGenAtStart, _seenSeqAtStart, t);")
              && !ws.Contains("SnapshotKnown")
              && ws.Contains("_knownPathAtStart = KnownPathExists("),
            "P1-1 AIWalkStep wiring: _seenGenAtStart starts at -1, CaptureSeenMark/WasKnownAt wired, _knownPathAtStart preserved");
    }

    static void SwitchPathCache()
    {
        string d1 = Path.Combine("W1", "AIPlayers");
        string d2 = Path.Combine("W2", "AIPlayers");
        string a1 = AIBaseAreaFlow.OffPath(d1), a1b = AIBaseAreaFlow.OffPath(d1), a2 = AIBaseAreaFlow.OffPath(d2);
        string s1 = AIBaseAreaFlow.ShareOffPath(d1), s1b = AIBaseAreaFlow.ShareOffPath(d1);
        string g1 = AIBaseAreaGrow.OffPath(d1), g1b = AIBaseAreaGrow.OffPath(d1);
        string p1 = AIBasePlanFlow.OffPath(d1), p1b = AIBasePlanFlow.OffPath(d1);
        string pd1 = AIBasePlanFlow.OffPath(d1, AIBasePlanFlow.DigOffFile), pd1b = AIBasePlanFlow.OffPath(d1, AIBasePlanFlow.DigOffFile);
        Check(ReferenceEquals(a1, a1b) && a2 == Path.Combine(d2, AIBaseAreaFlow.OffFile)
              && ReferenceEquals(s1, s1b) && ReferenceEquals(g1, g1b)
              && ReferenceEquals(p1, p1b) && ReferenceEquals(pd1, pd1b) && p1 != pd1,
            "P1-2 switch OffPath caches return identical string reference for unchanged dir and update on dir change");
    }

    static void HostWallWatchSeq()
    {
        var watch = new HostWallWatch();
        var confirmed = new List<(int x, int y, int obj)>();
        var snaps = new List<HostPlacementSnap>();

        // Consecutive evaluation seqs (1, 2, 3) behave like frame-1 even across 6x skipped render frames.
        snaps.Add(new HostPlacementSnap { PlayerId = 7, PlacedRunning = false, PlacedTick = 0, AimX = 5, AimY = 5, AimLoaded = true, AimHasWall = true, Frame = 1 });
        watch.Step("w1", 1f, snaps, (x, y) => (true, true, 100), (x, y, o) => confirmed.Add((x, y, o)));

        // Trigger on pre-existing wall with Frame = 2 (diff == 1) must be suppressed.
        snaps[0] = new HostPlacementSnap { PlayerId = 7, PlacedRunning = true, PlacedTick = 10, LastX = 5, LastY = 5, TileTimerRunning = true, TileTimerTick = 10, PrevIsWall = true, AimX = 6, AimY = 5, AimLoaded = true, AimHasWall = false, Frame = 2 };
        watch.Step("w1", 1.05f, snaps, (x, y) => (true, true, 100), (x, y, o) => confirmed.Add((x, y, o)));

        // Trigger on newly placed wall at (6, 5) with Frame = 3 (aim at Frame 2 had AimHasWall = false) confirms.
        snaps[0] = new HostPlacementSnap { PlayerId = 7, PlacedRunning = true, PlacedTick = 20, LastX = 6, LastY = 5, TileTimerRunning = true, TileTimerTick = 20, PrevIsWall = true, AimX = 7, AimY = 5, AimLoaded = true, AimHasWall = false, Frame = 3 };
        watch.Step("w1", 1.1f, snaps, (x, y) => x == 6 && y == 5 ? (true, true, 200) : (true, false, 0), (x, y, o) => confirmed.Add((x, y, o)));

        Check(confirmed.Count == 1 && confirmed[0] == (6, 5, 200),
            $"P1-2 HostWallWatch consecutive frameSeq suppresses pre-existing wall and confirms new wall (count={confirmed.Count})");

        string book = NoComments(Src("AIPlacedWallBook.cs"));
        string tr = NoComments(Src("AITileReader.cs"));
        string watchBody = Body(book, "static void WatchHostFrame(World server)");
        string hostedBody = Body(book, "public static void HostedFrame(bool hosted, World server)");
        int readAt = watchBody.IndexOf("AIWallData.ReadHostPlacements(server, _hostSnaps, nextSeq);", StringComparison.Ordinal);
        int commitSeqAt = watchBody.IndexOf("_hostTick.StepSeq = nextSeq;", StringComparison.Ordinal);
        int commitTickAt = watchBody.IndexOf("_hostTick.LastTick = tick;", StringComparison.Ordinal);
        Check(watchBody.Contains("AIReadQuery<Unity.NetCode.NetworkTime>.Of(server)")
              && watchBody.Contains("_hostWatch.Clear();")
              && readAt > 0 && commitSeqAt > readAt && commitTickAt > readAt
              && hostedBody.Contains("if (!hosted) { _hostTick.Reset(); AIWallData.ClearHostPlacementQuery(); }")
              && tr.Contains("HostPlacementQueryOf(server)")
              && tr.Contains("public static void ClearHostPlacementQuery()")
              && tr.Contains("public static void ReadHostPlacements(World server, List<HostPlacementSnap> outSnaps, int frameSeq)"),
            "P1-2 HostWallWatch wiring: ServerTick gate, _hostWatch.Clear on server/world switch, post-read StepSeq/LastTick commit, cached EntityQuery, and disposal on leave");
    }

    static void AsyncRecordSaveAndWait()
    {
        // In-flight async write (Queued == 0 while Done < Posted) must still be waited on by Flush.
        string dir = Path.Combine(Path.GetTempPath(), "ck-perf-s1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var asyncWriter = new AIRecordWriter(sync: false);
        try
        {
            string targetFile = Path.Combine(dir, "roles.json");
            using var inSwap = new ManualResetEventSlim(false);
            using var releaseSwap = new ManualResetEventSlim(false);
            asyncWriter.BeforeSwap = _ =>
            {
                inSwap.Set();
                releaseSwap.Wait(3000);
            };
            asyncWriter.Replace(targetFile, "{\"v\":1}", AIRecordWriter.Utf8);
            bool enteredSwap = inSwap.Wait(3000);
            bool inFlightState = enteredSwap && asyncWriter.Queued == 0 && asyncWriter.Done < asyncWriter.Posted;
            Task.Run(() => { Thread.Sleep(40); releaseSwap.Set(); });
            bool flushed = asyncWriter.Flush(3000, full: true);
            Check(inFlightState && flushed && asyncWriter.Done == asyncWriter.Posted && File.Exists(targetFile) && File.ReadAllText(targetFile) == "{\"v\":1}",
                "P1-4 in-flight async Replace has Queued==0 && Done<Posted and Flush waits until swap finishes");
        }
        finally
        {
            asyncWriter.Stop(2000);
            try { Directory.Delete(dir, true); } catch { }
        }

        // Main-base chest placement check must not emit a definitive 70% rejection during temporary WaitPath timeout.
        string probeWorld = "w-perf-s1-" + Guid.NewGuid().ToString("N");
        try
        {
            ChestSortProbeScene.AIShare.Reset(probeWorld);
            ChestSortProbeScene.AIChestSortBase.RowList = new List<SortChest>
            {
                new SortChest { Key = "chest:InventoryChest@0,1", Slots = 18, Free = 10, Opened = true, X = 0, Y = 1 },
            };
            ChestSortProbeScene.AIChestSortBase.Live = true;
            var cw = new ChestSortProbeScene.World();
            var cp = new ChestSortProbeScene.Entity { Index = 1 };
            var cg = new ChestSortProbeScene.AIGoal { item = ChestSortProbeScene.ObjectID.InventoryChest, count = 1, source = "llm:Alice#1" };

            ChestSortProbeScene.AIRecords.WaitPathResult = false;
            var dBusy = ChestSortProbeScene.AIShare.ChestPlaceCheck(cw, cp, cg, 0, 0, readOnly: false);
            var dBusyRo = ChestSortProbeScene.AIShare.ChestPlaceCheck(cw, cp, cg, 0, 0, readOnly: true);

            ChestSortProbeScene.AIRecords.WaitPathResult = true;
            ChestSortProbeScene.AIShare.NowMsValue += 6000;
            var dReady = ChestSortProbeScene.AIShare.ChestPlaceCheck(cw, cp, cg, 0, 0, readOnly: false);

            Check(!dBusy.Checked && dBusy.Allow && !dBusyRo.Checked && dBusyRo.Allow && dReady.Checked && !dReady.Allow,
                "P1-4 ChestPlaceCheck skips judgment during temporary WaitPath timeout and resumes 70% check once roles load");
        }
        finally
        {
            ChestSortProbeScene.AIShare.Reset();
        }

        Check(AICharLoad.LooksWhole("{\"v\":1}") && !AICharLoad.LooksWhole("{\"v\":1") && !AICharLoad.LooksWhole(""),
            "P1-4 AICharLoad.LooksWhole rejects truncated .tmp text");

        string unused = NoComments(Src("AIPlanner.Unused.cs"));
        string uSave = Body(unused, "private static void UnusedSave()");
        string uLoad = Body(unused, "private static GearJudged UnusedJudged()");
        int uWriteAt = uSave.IndexOf("string text = target.Write();", StringComparison.Ordinal);
        int uDirtyAt = uWriteAt > 0 ? uSave.IndexOf("u.Dirty = false;", uWriteAt, StringComparison.Ordinal) : -1;
        int uRepAt = uSave.IndexOf("AIRecords.Writer.Replace(", StringComparison.Ordinal);
        int uWaitAt = uLoad.IndexOf("AIRecords.WaitPath(", StringComparison.Ordinal);
        int uNotWaitedAt = uLoad.IndexOf("if (!waited)", StringComparison.Ordinal);
        int uTmpAt = uLoad.IndexOf(".tmp", StringComparison.Ordinal);
        Check(!uSave.Contains("WriteAllText")
              && uDirtyAt > uWriteAt && uRepAt > uDirtyAt
              && uSave.Contains("ReferenceEquals(u.J, target)")
              && uLoad.Contains("bool waited = AIRecords.WaitPath(path,")
              && uWaitAt > 0 && uNotWaitedAt > uWaitAt && uTmpAt > uNotWaitedAt
              && uLoad.Contains("AICharLoad.LooksWhole(tmpText)"),
            "P1-4 AIPlanner.Unused: async Replace, Dirty=false after Write and before Replace, stale onFail guard, WaitPath before .tmp");

        string cs = NoComments(Src("AIShare.ChestSort.cs"));
        string rSave = Body(cs, "private static void SaveRoles()");
        string rLoad = Body(cs, "private static ChestRoleStore Roles(");
        string rJudge = Body(cs, "private static ChestPlaceDecision Judge(");
        string rWiden = Body(cs, "public static ChestPlaceDecision WidenChestCheck(");
        int rWriteAt = rSave.IndexOf("string text = target.Write();", StringComparison.Ordinal);
        int rDirtyAt = rWriteAt > 0 ? rSave.IndexOf("_rolesDirty = false;", rWriteAt, StringComparison.Ordinal) : -1;
        int rRepAt = rSave.IndexOf("AIRecords.Writer.Replace(", StringComparison.Ordinal);
        int rRoAt = rLoad.IndexOf("if (readOnly) return null;", StringComparison.Ordinal);
        int rWaitAt = rLoad.IndexOf("AIRecords.WaitPath(", StringComparison.Ordinal);
        int rNotWaitedAt = rLoad.IndexOf("if (!waited)", StringComparison.Ordinal);
        int rTmpAt = rLoad.IndexOf(".tmp", StringComparison.Ordinal);
        const string rolesBusyGuard = "if (ScopeOfBase(b) == ChestSortScope.Full && roles == null && _roles == null && NowMs < _rolesRetryMs) return none;";
        Check(!rSave.Contains("WriteAllText")
              && rDirtyAt > rWriteAt && rRepAt > rDirtyAt
              && rSave.Contains("ReferenceEquals(_roles, target)")
              && rRoAt > 0 && rWaitAt > rRoAt && rNotWaitedAt > rWaitAt && rTmpAt > rNotWaitedAt
              && rLoad.Contains("AICharLoad.LooksWhole(tmpText)")
              && rJudge.Contains(rolesBusyGuard) && rWiden.Contains(rolesBusyGuard),
            "P1-4 AIShare.ChestSort: async Replace, _rolesDirty=false after Write and before Replace, readOnly before WaitPath, LooksWhole .tmp, and retry-window guard");

        string pl = NoComments(Src("AIPlanner.cs"));
        string fSave = Body(pl, "private static void FindToldSave(");
        string fLoad = Body(pl, "private static AIFindTold FindToldOf(");
        string fTick = Body(pl, "private static void TickFinds(");
        int fTryAt = fSave.IndexOf("try", StringComparison.Ordinal);
        int fPathAt = fSave.IndexOf("FindToldPath(w)", StringComparison.Ordinal);
        int fClearAt = fSave.IndexOf("_findToldDirtyWorlds.Remove(w);", StringComparison.Ordinal);
        int fRepAt = fSave.IndexOf("AIRecords.Writer.Replace(", StringComparison.Ordinal);
        int fWaitAt = fLoad.IndexOf("AIRecords.WaitPath(p,", StringComparison.Ordinal);
        int fNotWaitedAt = fLoad.IndexOf("if (!waited)", StringComparison.Ordinal);
        int fTmpAt = fLoad.IndexOf(".tmp", StringComparison.Ordinal);
        Check(!pl.Contains("_findToldGate")
              && !fSave.Contains("WriteAllText")
              && fSave.Contains("if (string.IsNullOrEmpty(w) || t == null) return;")
              && fSave.Contains("if (!_findTold.TryGetValue(w, out var loaded) || !ReferenceEquals(loaded, t)) return;")
              && fTryAt > 0 && fPathAt > fTryAt && fClearAt > fTryAt && fRepAt > fClearAt
              && fLoad.Contains("if (string.IsNullOrEmpty(w))")
              && fLoad.Contains("_findToldLoadRetryMs[w] =")
              && fWaitAt > 0 && fNotWaitedAt > fWaitAt && fTmpAt > fNotWaitedAt
              && fTick.Contains("if (_findToldDirtyWorlds.Count > 0)")
              && fTick.Contains("foreach (string dw in _findToldDirtyWorlds)"),
            "P1-4 AIPlanner FindTold: per-world dirty/retry tracking, no _findToldGate, FindToldPath inside try, unloaded-store guard, WaitPath retry, and TickFinds per-world retry");

        string mod = NoComments(Src("AIPlayerSpikeMod.cs"));
        string dispAll = Body(mod, "internal static void DisposeAll(");
        Check(dispAll.IndexOf("AIShare.ChestSortClear();", StringComparison.Ordinal) > 0
              && dispAll.IndexOf("AIShare.ChestSortClear();", StringComparison.Ordinal) < dispAll.IndexOf("LeaveGroupEnd(reason);", StringComparison.Ordinal)
              && dispAll.Contains("AIRecords.Writer.Done < AIRecords.Writer.Posted")
              && !dispAll.Contains("AIRecords.Writer.Queued > 0")
              && dispAll.Contains("AITunnel.ClearPools();")
              && dispAll.Contains("AIWallData.ClearHostPlacementQuery();"),
            "P1-4 DisposeAll flushes whenever Done < Posted, calls ChestSortClear before LeaveGroupEnd, clears pools and host placement query");

        string bodyPlans = NoComments(Src("AIBodyPlans.cs"));
        string bpReset = Body(bodyPlans, "internal static void Reset()");
        int jobsIdx = bpReset.IndexOf("s.Jobs.Clear();", StringComparison.Ordinal);
        int namedIdx = bpReset.IndexOf("s.Named.Clear();", StringComparison.Ordinal);
        Check(jobsIdx > 0 && namedIdx > jobsIdx
              && bpReset.IndexOf("t.Job.Abandon();", StringComparison.Ordinal) > 0
              && bpReset.IndexOf("t.Job.Abandon();", StringComparison.Ordinal) < jobsIdx
              && bpReset.IndexOf("t.Job.Abandon();", jobsIdx, StringComparison.Ordinal) > jobsIdx
              && bpReset.IndexOf("t.Job.Abandon();", jobsIdx, StringComparison.Ordinal) < namedIdx,
            "P1-3 AIBodyPlans.Reset abandons both s.Jobs and s.Named pooled jobs before clearing");

        string smelt = NoComments(Src("AIShare.SmeltOrder.cs"));
        string swBody = Body(smelt, "private static void SmeltOrderSwitch(");
        Check(swBody.Contains("AIFileFlags.Exists(_smeltOffPath)") && !swBody.Contains("File.Exists("),
            "P1-4 SmeltOrderSwitch uses cached path and AIFileFlags.Exists without File.Exists");
    }

    static void ShareAndExploreWiring()
    {
        string share = NoComments(Src("AIShare.cs"));
        string tick = Body(share, "public static void Tick(");
        Check(share.Contains("public string LastSigSource;") && share.Contains("public string LastSig;")
              && tick.Contains("if (m.LastSig == null || !string.Equals(m.LastSigSource, stSource, StringComparison.Ordinal)")
              && tick.Contains("if (m.Gate.Due(sig, look, now) == null) return;"),
            "P1-2 AIShare.Tick caches sig string across unchanged frames");

        string cap = NoComments(Src("AIWCapture.cs"));
        string exp = NoComments(Src("AIBrain.Candidates.Explore.cs"));
        string helper = Body(cap, "public static AICalcRecord BeginExploreFrontier(");
        Check(helper.Contains("if (!AISceneLog.On) return null;")
              && exp.Contains("AIWCalc.BeginExploreFrontier(tf, st._fJob.Start, me, trappedNow);")
              && !exp.Contains("AISceneLog.On"),
            "P1-2 AIWCalc.BeginExploreFrontier centralizes AISceneLog.On check and avoids Explore array allocation");
    }

    static void ExpeditionObserveWiring()
    {
        string exp = NoComments(Src("AIExpedition.cs"));
        string obs = Body(exp, "public static void Observe(");
        string secured = Body(exp, "private static long SecuredOf(");
        string body = NoComments(Src("AIBody.cs"));
        string invCounts = Body(body, "internal static Dictionary<ObjectID, int> InventoryCounts(");
        string stubs = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "execution-tests", "Stubs.cs")).Replace("\r\n", "\n");
        int swapAt = obs.IndexOf("s.LastObsCounts = s.ObsCounts;", StringComparison.Ordinal);
        int loopAt = obs.IndexOf("foreach (var kv in s.ObsBefore)", StringComparison.Ordinal);
        Check(body.Contains("internal static void FillInventoryCounts(World server, Entity player, Dictionary<ObjectID, int> dst)")
              && invCounts.Length > 0 && !invCounts.Contains("FillInventoryCounts(")
              && stubs.Contains("public static void FillInventoryCounts(World w, Entity p, Dictionary<ObjectID, int> dst)")
              && obs.Contains("AIBody.FillInventoryCounts(server, player, s.ObsCounts);")
              && obs.Contains("if (!s.HasLastObs || !SameCounts(s.ObsCounts, s.LastObsCounts))")
              && loopAt > 0 && swapAt > loopAt
              && !exp.Contains("LastObsReceiving")
              && secured.Contains("ItemName(goal.item)")
              && exp.Contains("ItemNameCacheCap = 4096"),
            "P1-2 AIExpedition.Observe uses FillInventoryCounts, InventoryCounts stays report-pure, bounded ItemName cache (incl. SecuredOf), no dead LastObsReceiving");
    }

    static void BaseAreaSubProfiling()
    {
        string area = NoComments(Src("AIBaseArea.cs"));
        string frame = Body(area, "public static void Frame(bool hosted, World server)");
        string[] tags = { "basearea.hostwall", "basearea.read", "basearea.grow.frame", "basearea.stock", "basearea.plan", "basearea.drive", "basearea.watch" };
        bool all = true;
        foreach (string tag in tags)
            if (!frame.Contains($"AIFrameProf.S(\"{tag}\")")) all = false;
        Check(all, "P1-4 AIBaseArea.Frame exposes all 7 sub-profiling sections");
    }

    static void Stage2aLazyWriterAndWiring()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ck-perf-s2a-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // 1) Inline(sync:true) lazy Replace writes payload and reports serializer exceptions via onFailed with accurate log.
            var inlineNotes = new List<string>();
            var inline = new AIRecordWriter(sync: true) { RetryDelaysMs = Array.Empty<int>(), OnNote = m => inlineNotes.Add(m) };
            string f1 = Path.Combine(dir, "inline.json");
            inline.Replace(f1, () => "{\"ok\":1}", AIRecordWriter.Utf8);
            string failedPath = null;
            inline.Replace(f1, (Func<string>)(() => throw new InvalidOperationException("boom")), AIRecordWriter.Utf8, null, p => failedPath = p);
            bool serNoteOk = inlineNotes.Exists(m => m.Contains("serializing") && !m.Contains("retries"));
            Check(File.Exists(f1) && File.ReadAllText(f1) == "{\"ok\":1}" && failedPath == f1 && serNoteOk,
                "P2a AIRecordWriter inline lazy Replace writes payload, routes serializer exception to onFailed, and logs serializing failure");

            // 2) Async writer skips superseded lazy Replace without invoking the older serializer and routes async serializer failure on Pump.
            var asyncWriter = new AIRecordWriter(sync: false) { RetryDelaysMs = Array.Empty<int>() };
            try
            {
                string fBlock = Path.Combine(dir, "block.json");
                string fTarget = Path.Combine(dir, "travel.json");
                string fBad = Path.Combine(dir, "bad.json");
                using var enteredBlock = new ManualResetEventSlim(false);
                using var releaseBlock = new ManualResetEventSlim(false);
                asyncWriter.BeforeWrite = (p, _) =>
                {
                    if (p == fBlock)
                    {
                        enteredBlock.Set();
                        releaseBlock.Wait(3000);
                    }
                };
                asyncWriter.Replace(fBlock, "hold", AIRecordWriter.Utf8);
                bool held = enteredBlock.Wait(3000);
                int calls1 = 0, calls2 = 0;
                asyncWriter.Replace(fTarget, () => { Interlocked.Increment(ref calls1); return "{\"v\":1}"; }, AIRecordWriter.Utf8);
                asyncWriter.Replace(fTarget, () => { Interlocked.Increment(ref calls2); return "{\"v\":2}"; }, AIRecordWriter.Utf8);
                string asyncFailed = null;
                asyncWriter.Replace(fBad, (Func<string>)(() => throw new InvalidOperationException("async-boom")), AIRecordWriter.Utf8, null, p => asyncFailed = p);
                releaseBlock.Set();
                bool flushed = asyncWriter.Flush(3000, full: true);
                var asyncNotes = new List<string>();
                asyncWriter.Pump(m => asyncNotes.Add(m));
                Check(held && flushed && calls1 == 0 && calls2 == 1 && File.ReadAllText(fTarget) == "{\"v\":2}"
                      && asyncFailed == fBad && asyncNotes.Exists(m => m.Contains("serializing") && !m.Contains("retries")),
                    $"P2a AIRecordWriter async lazy Replace skips superseded serializer (calls1={calls1}, calls2={calls2}) and pumps serializer failure");
            }
            finally
            {
                asyncWriter.Stop(2000);
            }

            // 3) Normal WaitImpl completion must NOT call DrainInline() or race with the live writer thread on subsequent queued writes.
            var orderWriter = new AIRecordWriter(sync: false) { RetryDelaysMs = Array.Empty<int>() };
            try
            {
                string fGate = Path.Combine(dir, "gate.json");
                string fOrder = Path.Combine(dir, "order.json");
                using var inGate = new ManualResetEventSlim(false);
                using var releaseGate = new ManualResetEventSlim(false);
                int writerTid = 0;
                var execTids = new List<int>();
                var orderSeq = new List<int>();
                orderWriter.BeforeWrite = (p, _) =>
                {
                    if (p == fGate)
                    {
                        Volatile.Write(ref writerTid, Thread.CurrentThread.ManagedThreadId);
                        inGate.Set();
                        releaseGate.Wait(3000);
                    }
                };
                long seqGate = orderWriter.Replace(fGate, "gate", AIRecordWriter.Utf8);
                bool enteredGate = inGate.Wait(3000);
                orderWriter.Barrier();
                orderWriter.Replace(fOrder, () =>
                {
                    lock (execTids) { execTids.Add(Thread.CurrentThread.ManagedThreadId); orderSeq.Add(1); }
                    Thread.Sleep(30);
                    return "{\"step\":1}";
                }, AIRecordWriter.Utf8);
                orderWriter.Barrier();
                orderWriter.Replace(fOrder, () =>
                {
                    lock (execTids) { execTids.Add(Thread.CurrentThread.ManagedThreadId); orderSeq.Add(2); }
                    return "{\"step\":2}";
                }, AIRecordWriter.Utf8);
                var waiter = Task.Run(() => orderWriter.Wait(seqGate, 3000, full: true));
                Thread.Sleep(20);
                releaseGate.Set();
                bool gateDone = waiter.GetAwaiter().GetResult();
                bool allFlushed = orderWriter.Flush(3000, full: true);
                int wtid = Volatile.Read(ref writerTid);
                bool allOnWriter = wtid != 0 && execTids.Count == 2 && execTids[0] == wtid && execTids[1] == wtid;
                bool strictOrder = orderSeq.Count == 2 && orderSeq[0] == 1 && orderSeq[1] == 2 && File.ReadAllText(fOrder) == "{\"step\":2}";
                Check(enteredGate && gateDone && allFlushed && allOnWriter && strictOrder,
                    $"P2a AIRecordWriter WaitImpl normal completion never drains inline (onWriter={allOnWriter}, order={string.Join(",", orderSeq)})");
            }
            finally
            {
                orderWriter.Stop(2000);
            }
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
