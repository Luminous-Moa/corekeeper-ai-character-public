using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

// C0 tests: AIWorldBookStore<T>, AIBatchWriter.FlushComplete, DigFillDebtBookData, and game-side persistence wiring (G2·G3).
public static class WorldBookTests
{
    static void C(bool ok, string msg) => Program.Check(ok, msg);
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    static (AIBaseAreaFiles io, Dictionary<string, string> fs, List<string> logs) MemFs()
    {
        var fs = new Dictionary<string, string>(StringComparer.Ordinal);
        var logs = new List<string>();
        var io = new AIBaseAreaFiles
        {
            Exists = p => fs.ContainsKey(p),
            Read = p => fs[p],
            Write = (p, s) => fs[p] = s,
            Replace = (tmp, p) => { fs[p] = fs[tmp]; fs.Remove(tmp); },
            Move = (a, b) => { fs[b] = fs[a]; fs.Remove(a); },
            Log = l => logs.Add(l),
        };
        return (io, fs, logs);
    }

    public static void Run()
    {
        BatchWriterFlushContract();
        WorldBookStoreLifecycle();
        DigFillBookDataAndTtl();
        DebtBookBehavioralContracts();
        GameWiring();
    }

    static void BatchWriterFlushContract()
    {
        // 1) Worker popped _text from _gate and paused BEFORE entering _io: FlushComplete waits until worker finishes.
        {
            var popped = new ManualResetEventSlim(false);
            var releaseBeforeIo = new ManualResetEventSlim(false);
            string written = null;
            var wr = new AIBatchWriter(0, (p, t) => { written = t; });
            wr.Sleep = _ => { };
            wr.BeforeIo = () => { popped.Set(); releaseBeforeIo.Wait(2000); };
            wr.Post("a.json", "v1");
            C(popped.Wait(2000), "WB-Flush1: worker popped text before _io");
            bool flushed = false;
            var flusher = new Thread(() => { flushed = wr.FlushComplete(waitMs: 2000); });
            flusher.Start();
            Thread.Sleep(40);
            C(flusher.IsAlive && written == null, "WB-Flush1: FlushComplete waits while worker is between _gate and _io");
            releaseBeforeIo.Set();
            C(flusher.Join(2000) && flushed && written == "v1", "WB-Flush1: FlushComplete returns true only after worker completes write");
        }

        // 2) v1 stuck in _io while v2 posted: FlushComplete respects monotonic Stopwatch deadline even with pending text,
        //    then retry after unblock writes v2 without re-posting!
        {
            var v1InIo = new ManualResetEventSlim(false);
            var releaseV1 = new ManualResetEventSlim(false);
            string written = null;
            var wr = new AIBatchWriter(0, (p, t) =>
            {
                if (t == "v1") { v1InIo.Set(); releaseV1.Wait(3000); }
                written = t;
            });
            wr.Sleep = _ => { };
            wr.Post("b.json", "v1");
            C(v1InIo.Wait(2000), "WB-Flush2: v1 worker entered _io");
            wr.Post("b.json", "v2");
            var sw = Stopwatch.StartNew();
            bool okTimeout = wr.FlushComplete(waitMs: 80);
            sw.Stop();
            C(!okTimeout && sw.ElapsedMilliseconds < 600, $"WB-Flush2: pending v2 behind stuck v1 obeys monotonic deadline ({sw.ElapsedMilliseconds}ms)");
            releaseV1.Set();
            bool okRetry = wr.FlushComplete(waitMs: 2000);
            C(okRetry && written == "v2", $"WB-Flush2: retry after unblock writes latest v2 (got '{written}')");
        }

        // 3) v1 throws right before v2 succeeds vs final version v2 fails & retries without new Post:
        //    verifies version-scoped error reporting and preservation of unwritten latest text.
        {
            var v1Entered = new ManualResetEventSlim(false);
            var releaseV1Err = new ManualResetEventSlim(false);
            bool failV2 = false;
            string written = null;
            var wr = new AIBatchWriter(0, (p, t) =>
            {
                if (t == "v1") { v1Entered.Set(); releaseV1Err.Wait(2000); throw new IOException("stale v1 fail"); }
                if (failV2) throw new IOException("v2 disk full");
                written = t;
            });
            wr.Sleep = _ => { };
            wr.Post("c.json", "v1");
            C(v1Entered.Wait(2000), "WB-Flush3: v1 inside _io");
            wr.Post("c.json", "v2");
            releaseV1Err.Set();
            long errVer = -1; Exception gotErr = null;
            bool okV2 = wr.FlushComplete(e => gotErr = e, waitMs: 2000, onVersionError: (v, e) => errVer = v);
            C(okV2 && written == "v2" && gotErr == null, $"WB-Flush3a: v1 error does not fail newer v2 flush (ok={okV2} written={written} errVer={errVer})");

            // Now fail final version v3: error belongs to v3, latest text preserved, retrying FlushComplete without Post succeeds.
            failV2 = true;
            wr.Post("c.json", "v3");
            errVer = -1; gotErr = null;
            bool okV3Fail = wr.FlushComplete(e => gotErr = e, waitMs: 2000, onVersionError: (v, e) => errVer = v);
            C(!okV3Fail && gotErr != null && errVer == 3 && wr.HasUnwritten, $"WB-Flush3b: failed v3 reports version 3 and keeps unwritten text (ok={okV3Fail} errVer={errVer} unw={wr.HasUnwritten})");
            failV2 = false;
            bool okV3Retry = wr.FlushComplete(waitMs: 2000);
            C(okV3Retry && written == "v3" && !wr.HasUnwritten, $"WB-Flush3c: retrying FlushComplete without new Post writes preserved v3 (ok={okV3Retry} written={written})");
        }

        // 4) Last-row delete failure followed by retry persists empty debts:[] so deleted row never resurrects.
        {
            var prevChanged = DigFillDebt.OnChanged;
            var prevClock = DigFillDebt.UnixNow;
            DigFillDebt.UnixNow = () => 60000;
            try
            {
                DigFillDebt.ClearAll();
                DigFillDebt.SyncWorld("wDel");
                string saved = null;
                bool failWrite = false;
                var wr = new AIBatchWriter(0, (p, t) => { if (failWrite) throw new IOException("temp fail"); saved = t; });
                wr.Queue = a => a();
                wr.Sleep = _ => { };
                DigFillDebt.OnChanged = () => wr.Post("del.json", DigFillDebtBookData.FromLive().Write());
                DigFillDebt.Of("c").Add(1, 2, 301, 0, "guard-breach", DigFillWhyKind.Other, "x", placed: true);
                C(wr.FlushComplete(waitMs: 1000) && saved != null && saved.Contains("[\"c\",1,2,"), "WB-Flush4a: initial debt saved");
                failWrite = true;
                bool removed = DigFillDebt.Of("c").Remove(1, 2);
                bool failRes = wr.FlushComplete(waitMs: 1000);
                C(removed && !failRes && wr.HasUnwritten && saved.Contains("[\"c\",1,2,"), "WB-Flush4b: failed last delete retains unwritten empty snapshot");
                failWrite = false;
                bool retryRes = wr.FlushComplete(waitMs: 1000);
                C(retryRes && saved.Contains("\"debts\":[]") && DigFillDebtBookData.TryRead(saved, out var reloaded) == AIBasePlanSet.ReadResult.Ok && reloaded.Count == 0,
                    "WB-Flush4c: retry writes empty debts:[] and reload sees 0 rows");
            }
            finally
            {
                DigFillDebt.OnChanged = prevChanged;
                DigFillDebt.UnixNow = prevClock;
                DigFillDebt.ClearAll();
            }
        }

        // 5) Legacy 3 books' void Flush() returns immediately even while a worker is blocked in _io (0ms exit regression).
        {
            var inIo = new ManualResetEventSlim(false);
            var unblock = new ManualResetEventSlim(false);
            var wr = new AIBatchWriter(0, (p, t) => { inIo.Set(); unblock.Wait(3000); });
            wr.Sleep = _ => { };
            wr.Post("legacy.json", "v1");
            C(inIo.Wait(2000), "WB-Flush5: legacy worker in _io");
            var sw = Stopwatch.StartNew();
            wr.Flush();
            sw.Stop();
            unblock.Set();
            C(sw.ElapsedMilliseconds < 200, $"WB-Flush5: legacy void Flush returns immediately without waiting ({sw.ElapsedMilliseconds}ms)");
        }
    }

    static void WorldBookStoreLifecycle()
    {
        var (io, fs, _) = MemFs();
        bool unreadable = false;
        var origRead = io.Read;
        io.Read = p => unreadable ? throw new IOException("locked") : origRead(p);

        var store = new AIWorldBookStore<DigFillDebtBookData>(
            DigFillDebtBookData.FileName, "DIGFILLDEBT", 5000,
            t => (DigFillDebtBookData.TryRead(t, out var d), d),
            d => d.Write(),
            () => new DigFillDebtBookData(),
            (loaded, mem) => loaded.Merge(mem),
            w => w + "/" + DigFillDebtBookData.FileName,
            io);
        store.QueueOverride = _ => { };

        // Empty load -> writable -> save -> flush -> ResetLoadedState -> same world reloads from disk.
        C(store.EnsureLoaded("wA", 1f, out var b0, out bool jl0) && jl0 && b0.Count == 0 && store.IsWritable("wA"), "WB-Store1: empty world loads writable");
        b0.Put(new DigFillDebtRow { Who = "c", X = 4, Y = -2, Obj = 301, Depth = 0, Source = "guard-breach", Placed = true, CreatedUnix = 1000 });
        C(store.SaveSnapshot("wA", b0) && store.FlushWorld("wA") && fs.ContainsKey("wA/dig-fill-debt.json"), "WB-Store1: snapshot saved & flushed");
        store.ResetLoadedState();
        C(!store.IsWritable("wA") && store.EnsureLoaded("wA", 2f, out var b1, out bool jl1) && jl1 && b1.Count == 1, "WB-Store1: same world re-entry reloads from disk after ResetLoadedState");

        // Deleting last item persists empty array so it does not resurrect.
        var emptySnap = new DigFillDebtBookData();
        C(store.SaveSnapshot("wA", emptySnap) && store.FlushWorld("wA") && fs["wA/dig-fill-debt.json"].Contains("\"debts\":[]"), "WB-Store2: deleting last debt writes empty debts array");
        store.ResetLoadedState();
        C(store.EnsureLoaded("wA", 3f, out var b2, out _) && b2.Count == 0, "WB-Store2: reload sees 0 debts");

        // .tmp recovery when main file missing.
        fs.Remove("wA/dig-fill-debt.json");
        var tmpData = new DigFillDebtBookData();
        tmpData.Put(new DigFillDebtRow { Who = "c", X = 7, Y = 8, Obj = 300, CreatedUnix = 2000 });
        fs["wA/dig-fill-debt.json.tmp"] = tmpData.Write();
        store.ResetLoadedState();
        C(store.EnsureLoaded("wA", 4f, out var bTmp, out _) && bTmp.Count == 1 && fs.ContainsKey("wA/dig-fill-debt.json"), "WB-Store3: .tmp recovered on load");

        // Broken file quarantined to .bad, still writable for new records.
        fs["wB/dig-fill-debt.json"] = "{not valid json";
        C(store.EnsureLoaded("wB", 5f, out var bBad, out _) && bBad.Count == 0 && store.Broken && store.IsWritable("wB") && fs.ContainsKey("wB/dig-fill-debt.json.bad"), "WB-Store4: broken file quarantined as .bad");

        // Future version never overwritten (main file AND .tmp-only future file).
        fs["wF/dig-fill-debt.json"] = "{\"v\":99,\"debts\":[]}";
        C(!store.EnsureLoaded("wF", 6f, out _, out _) && !store.IsWritable("wF") && store.LastLoad == AIBasePlanStore.Load.Future, "WB-Store5: future version not writable");
        C(!store.SaveSnapshot("wF", new DigFillDebtBookData()) && fs["wF/dig-fill-debt.json"].Contains("\"v\":99"), "WB-Store5: future version never overwritten");

        string futureTmpRaw = "{\"v\":99,\"debts\":[],\"extra\":\"keep\"}";
        fs["wFT/dig-fill-debt.json.tmp"] = futureTmpRaw;
        C(!store.EnsureLoaded("wFT", 7f, out _, out _) && !store.IsWritable("wFT") && store.LastLoad == AIBasePlanStore.Load.Future
            && !store.SaveSnapshot("wFT", new DigFillDebtBookData()) && fs["wFT/dig-fill-debt.json.tmp"] == futureTmpRaw,
            "WB-Store5b: future-version .tmp without main file is Load.Future, non-writable, and bytes preserved");

        // Extra root fields preserved across load -> MarkTold -> last delete -> flush.
        fs["wEx/dig-fill-debt.json"] = "{\"v\":1,\"debts\":[[\"c\",5,6,301,0,\"guard-breach\",0,\"w\",1,0,0,5000]],\"custom_v1\":42}\n";
        C(store.EnsureLoaded("wEx", 8f, out var bEx, out _) && bEx.Extra != null && bEx.Extra.ContainsKey("custom_v1"), "WB-Store7a: v1 extra root field loaded");
        var prevClockEx = DigFillDebt.UnixNow;
        DigFillDebt.UnixNow = () => 5100;
        try
        {
            DigFillDebt.ClearAll();
            DigFillDebt.SyncWorld("wEx");
            DigFillDebt.MergeLoaded(bEx.ToLiveItems());
            DigFillDebt.Of("c").MarkTold(DigFillDebt.Of("c").Items[0]);
            var snapTold = DigFillDebtBookData.FromLive(bEx.Extra);
            C(store.SaveSnapshot("wEx", snapTold) && store.FlushWorld("wEx") && fs["wEx/dig-fill-debt.json"].Contains("\"custom_v1\":42"),
                "WB-Store7b: v1 extra root field preserved after MarkTold save");
            DigFillDebt.Of("c").Remove(5, 6);
            var snapEmpty = DigFillDebtBookData.FromLive(bEx.Extra);
            C(store.SaveSnapshot("wEx", snapEmpty) && store.FlushWorld("wEx") && fs["wEx/dig-fill-debt.json"].Contains("\"debts\":[]") && fs["wEx/dig-fill-debt.json"].Contains("\"custom_v1\":42"),
                "WB-Store7c: v1 extra root field preserved after last-row delete");
        }
        finally
        {
            DigFillDebt.UnixNow = prevClockEx;
            DigFillDebt.ClearAll();
        }

        // Unreadable retries after 5s; world switch resets _lastLoad and _readAt.
        fs["wU/dig-fill-debt.json"] = tmpData.Write();
        unreadable = true;
        C(!store.EnsureLoaded("wU", 10f, out _, out _) && !store.IsWritable("wU") && store.LastLoad == AIBasePlanStore.Load.Unreadable, "WB-Store6: unreadable stays non-writable");
        unreadable = false;
        C(!store.EnsureLoaded("wU", 12f, out _, out _), "WB-Store6: retry waits full 5s");
        C(store.EnsureLoaded("wU", 15f, out var bU, out _) && bU.Count == 1 && store.IsWritable("wU"), "WB-Store6: retry succeeds at +5s");
    }

    static void DigFillBookDataAndTtl()
    {
        var prevClock = DigFillDebt.UnixNow;
        var prevChanged = DigFillDebt.OnChanged;
        long nowUnix = 50000;
        int changeCount = 0;
        DigFillDebt.UnixNow = () => nowUnix;
        DigFillDebt.OnChanged = () => changeCount++;
        try
        {
            DigFillDebt.ClearAll();
            DigFillDebt.SyncWorld("w1");
            var d = DigFillDebt.Of("claude");
            d.Add(10, 20, 301, 0, "guard-breach", DigFillWhyKind.Other, "동료 돕기 기지 벽 돌파", placed: true);
            long t0 = d.Items[0].CreatedUnix;
            // Re-registering same cell preserves original CreatedUnix.
            nowUnix += 120;
            d.Add(10, 20, 300, 0, "guard-breach", DigFillWhyKind.Other, "갱신", placed: true);
            C(d.Items[0].CreatedUnix == t0 && d.Items[0].Obj == 300, "WB-TTL1: re-registering cell keeps original CreatedUnix");

            // MarkTold triggers OnChanged and persists in serialized form.
            int beforeTold = changeCount;
            d.MarkTold(d.Items[0]);
            C(changeCount == beforeTold + 1 && d.Items[0].Told, "WB-TTL2: MarkTold fires OnChanged");
            string json = DigFillDebtBookData.FromLive().Write();
            C(DigFillDebtBookData.TryRead(json, out var parsed) == AIBasePlanSet.ReadResult.Ok && parsed.Count == 1 && parsed.All()[0].Told && parsed.All()[0].CreatedUnix == t0,
                "WB-TTL2: Told and CreatedUnix round-trip cleanly");

            // Load-time expiry preserves remaining 900s from CreatedUnix and returns owner member id.
            DigFillDebt.ClearAll();
            DigFillDebt.SyncWorld("w1");
            DigFillDebt.MergeLoaded(parsed.ToLiveItems());
            var expBefore = DigFillDebt.PruneExpiredAll(t0 + (long)DigFillRules.DebtSeconds);
            C(expBefore.Count == 0 && DigFillDebt.Of("claude").Count == 1, "WB-TTL3: still valid at exactly DebtSeconds");
            var expAfter = DigFillDebt.PruneExpiredAll(t0 + (long)DigFillRules.DebtSeconds + 1);
            C(expAfter.Count == 1 && expAfter[0].who == "claude" && DigFillDebt.Of("claude").Count == 0, "WB-TTL3: expires at DebtSeconds+1 with owning member id");

            // Memory wins on same key -> MergeLoaded returns true so caller schedules persistence.
            DigFillDebt.ClearAll();
            DigFillDebt.SyncWorld("w1");
            nowUnix = 70000;
            DigFillDebt.Of("claude").Add(3, 4, 301, 0, "guard-breach", DigFillWhyKind.Other, "newer-mem", placed: true);
            bool memWon = DigFillDebt.MergeLoaded(new[] { ("claude", new DigFillDebt.Item { X = 3, Y = 4, Obj = 300, CreatedUnix = 69000 }) });
            C(memWon && DigFillDebt.Of("claude").Items[0].Obj == 301 && DigFillDebt.Of("claude").Items[0].CreatedUnix == 70000,
                "WB-TTL4: memory winning same-key merge returns changed=true");

            // CreatedUnix <= 0 row normalized once on load; KeepCounts reserves 0 for 901s expired row.
            DigFillDebt.ClearAll();
            DigFillDebt.SyncWorld("w1");
            DigFillDebt.MergeLoaded(new[] { ("claude", new DigFillDebt.Item { X = 9, Y = 9, Obj = 301, CreatedUnix = 0 }) });
            int normalized = DigFillDebt.NormalizeMissingCreatedUnix(80000);
            C(normalized == 1 && DigFillDebt.Of("claude").Items[0].CreatedUnix == 80000, "WB-TTL5: CreatedUnix<=0 normalized once on load");
            nowUnix = 80000 + (long)DigFillRules.DebtSeconds + 1;
            var keepExp = DigFillDebt.Of("claude").KeepCounts(new[] { (301, 5) });
            C(keepExp.Count == 0, "WB-TTL6: KeepCounts reserves 0 blocks for 901s expired row");
        }
        finally
        {
            DigFillDebt.UnixNow = prevClock;
            DigFillDebt.OnChanged = prevChanged;
            DigFillDebt.ClearAll();
        }
    }

    // K12 & Item 7 behavioral tests on verbatim AIDigFillDebtBook, AITunnelSkill.Owe, AIShare.Tidy debtKeep, PendingBaseWallBook, and hosted=false leave.
    static void DebtBookBehavioralContracts()
    {
        var prevClock = DigFillDebt.UnixNow;
        DigFillDebt.UnixNow = () => 100000;
        string tmpRoot = Path.Combine(Path.GetTempPath(), "ck-debt-book-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpRoot);
        try
        {
            // (1) Origin-world isolation (real disk files): debt started in world A settled/flushed across A->B switch
            //     is written ONLY to world A's file, never to world B's file; late Owe from origin A while in B is deferred!
            {
                DebtBookScene.SceneReset.Reset(tmpRoot);
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wA";
                DebtBookScene.UnityEngine.Time.realtimeSinceStartup = 10f;
                bool loadedA = DebtBookScene.AIDigFillDebtBook.EnsureWorld("wA", 10f);
                DebtBookScene.AIDigFillDebtBook.StoreForTest.QueueOverride = _ => { };
                // Record a debt in world A via TunnelOweProbe (origin = wA) and leave it pending (not yet flushed)
                var probeA = new DebtBookScene.TunnelOweProbe { _originWorld = "wA", _who = "ai" };
                probeA.RunOwe(new DigFillCell { X = 3, Y = 4, Obj = 301, Depth = 0, Placed = true }, DigFillWhyKind.Other, "worldA-dig");
                // Also enqueue a PendingBaseWallBook entry for world A
                DebtBookScene.PendingBaseWallBook.Enqueue("wA", "ai", 1, 7, 8, 301, 10f);
                // Switch to world B -> EnsureWorld("wB") flushes A to A's file and opens B cleanly
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wB";
                DebtBookScene.UnityEngine.Time.realtimeSinceStartup = 12f;
                bool loadedB = DebtBookScene.AIDigFillDebtBook.EnsureWorld("wB", 12f);
                // Drain PendingBaseWallBook in world B -> world A entry must be dropped without writing to B
                DebtBookScene.PendingBaseWallBook.Drain(new DebtBookScene.Unity.Entities.World(), 12.1f);
                // Late Owe from a tunnel that started in world A while world B is active -> MUST NOT enter B, instead deferred for A!
                probeA.RunOwe(new DigFillCell { X = 9, Y = 9, Obj = 301, Depth = 0, Placed = true }, DigFillWhyKind.Other, "late-A-in-B");
                DebtBookScene.AIDigFillDebtBook.FlushForLeaving("end-check", clearAfter: false);

                string pathA = DebtBookScene.AIDigFillDebtBook.PathOf("wA");
                string pathB = DebtBookScene.AIDigFillDebtBook.PathOf("wB");
                string textB = File.Exists(pathB) ? File.ReadAllText(pathB) : "";
                bool bHasNoA = (!File.Exists(pathB) || (!textB.Contains("[\"ai\",3,4,") && !textB.Contains("[\"ai\",7,8,") && !textB.Contains("[\"ai\",9,9,")))
                    && DigFillDebt.Of("ai").Count == 0 && DebtBookScene.PendingBaseWallBook.Count == 0
                    && probeA.OwedN == 1 && DigFillDebt.DeferredCount == 1;

                // Re-enter origin world A -> deferred (9,9) is automatically recorded into world A's book & file, and OwedN becomes 2!
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wA";
                DebtBookScene.UnityEngine.Time.realtimeSinceStartup = 14f;
                bool reloadedA = DebtBookScene.AIDigFillDebtBook.EnsureWorld("wA", 14f);
                DebtBookScene.AIDigFillDebtBook.FlushForLeaving("return-A-check", clearAfter: false);
                string textA = File.Exists(pathA) ? File.ReadAllText(pathA) : "";
                string textBAfter = File.Exists(pathB) ? File.ReadAllText(pathB) : "";
                bool aHasAllA = File.Exists(pathA) && textA.Contains("[\"ai\",3,4,") && textA.Contains("[\"ai\",9,9,")
                    && probeA.OwedN == 2 && DigFillDebt.DeferredCount == 0
                    && (!File.Exists(pathB) || (!textBAfter.Contains("[\"ai\",3,4,") && !textBAfter.Contains("[\"ai\",9,9,")));
                C(loadedA && loadedB && reloadedA && aHasAllA && bHasNoA,
                    $"WB-K12 (1)/N5: origin-world A debts (including late A Owe deferred during B) persist strictly in wA file (3,4 & 9,9), never in wB file (aOk={aHasAllA} bOk={bHasNoA})");
            }

            // (2) Item 7 duplicate-flush guard on world switch failure:
            //     Switching wFailA -> wFailB while wFailA write fails must invoke FlushWorld("wFailA") ONCE on frame 1 (NOT twice),
            //     then retry once on frame 2 and persist wFailA without wiping wFailB's live debt.
            {
                bool failA = false;
                int writeAttemptsA = 0;
                var disk = AIPlacedWalls.DiskFiles(null);
                AIBaseAreaFiles CountedFiles() => new AIBaseAreaFiles
                {
                    Exists = disk.Exists,
                    Read = disk.Read,
                    Write = (p, s) =>
                    {
                        if (p.Contains("wFailA"))
                        {
                            writeAttemptsA++;
                            if (failA) throw new IOException("simulated disk failure on wFailA");
                        }
                        disk.Write(p, s);
                    },
                    Replace = disk.Replace,
                    Move = disk.Move,
                    Log = disk.Log,
                };
                DebtBookScene.SceneReset.Reset(tmpRoot, CountedFiles);
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wFailA";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wFailA", 1f);
                DebtBookScene.AIDigFillDebtBook.StoreForTest.QueueOverride = _ => { };
                DigFillDebt.Of("ai").Add(1, 1, 301, 0, "guard-breach", DigFillWhyKind.Other, "a-debt", placed: true);

                // Frame 1: switch to wFailB while wFailA write fails -> exactly 1 write attempt on wFailA, NOT 2!
                failA = true;
                writeAttemptsA = 0;
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wFailB";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wFailB", 2f);
                bool singleAttemptFrame1 = writeAttemptsA == 1 && DebtBookScene.AIDigFillDebtBook.HasFailedWorldForTest("wFailA");
                // Record a debt in wFailB while wFailA retry is still pending
                DigFillDebt.Of("ai").Add(2, 2, 301, 0, "guard-breach", DigFillWhyKind.Other, "b-debt", placed: true);

                // Frame 2: unblock wFailA -> next EnsureWorld("wFailB") kicks non-blocking retry for wFailA once, succeeds, AND preserves wFailB's live debt!
                failA = false;
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wFailB", 3f);
                SpinWait.SpinUntil(() => !DebtBookScene.AIDigFillDebtBook.HasFailedWorldForTest("wFailA"), 1000);
                string textFailA = File.Exists(DebtBookScene.AIDigFillDebtBook.PathOf("wFailA")) ? File.ReadAllText(DebtBookScene.AIDigFillDebtBook.PathOf("wFailA")) : "";
                bool retryOk = writeAttemptsA == 2 && !DebtBookScene.AIDigFillDebtBook.HasFailedWorldForTest("wFailA")
                    && textFailA.Contains("[\"ai\",1,1,")
                    && DigFillDebt.Of("ai").Has(2, 2);
                C(singleAttemptFrame1 && retryOk,
                    $"WB-Item7 duplicate-flush guard: failed switch calls FlushWorld once on frame 1 (attempts={writeAttemptsA - 1}), async retry succeeds on frame 2 and keeps wFailB debt (f1={singleAttemptFrame1} f2={retryOk})");
            }

            // (2b) N5(a): Consecutive A & B last-delete save failures + cross/reverse re-entry (A->B->A->B):
            //      neither A's nor B's deleted last row resurrects in memory or on disk, AND normal B tick does NOT block on A's slow I/O (<200ms)!
            {
                bool failA = false, failB = false;
                var blockSlowA = new ManualResetEventSlim(true);
                var slowAEntered = new ManualResetEventSlim(false);
                bool slowNextA = false;
                var disk = AIPlacedWalls.DiskFiles(null);
                AIBaseAreaFiles ConsecFiles() => new AIBaseAreaFiles
                {
                    Exists = disk.Exists,
                    Read = disk.Read,
                    Write = (p, s) =>
                    {
                        if (p.Contains("wConsecA"))
                        {
                            if (slowNextA) { slowAEntered.Set(); blockSlowA.Wait(3000); }
                            if (failA) throw new IOException("fail wConsecA");
                        }
                        if (p.Contains("wConsecB") && failB) throw new IOException("fail wConsecB");
                        disk.Write(p, s);
                    },
                    Replace = disk.Replace,
                    Move = disk.Move,
                    Log = disk.Log,
                };
                DebtBookScene.SceneReset.Reset(tmpRoot, ConsecFiles);

                // Seed A with (1,1) flushed to disk, then delete (1,1)
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wConsecA";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wConsecA", 1f);
                DebtBookScene.AIDigFillDebtBook.StoreForTest.QueueOverride = _ => { };
                DigFillDebt.Of("ai").Add(1, 1, 301, 0, "guard-breach", DigFillWhyKind.Other, "a1", placed: true);
                bool seedAOk = DebtBookScene.AIDigFillDebtBook.FlushForLeaving("seedA", clearAfter: false);
                DigFillDebt.Of("ai").Remove(1, 1);

                // Leave A -> B while A write fails!
                failA = true;
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wConsecB";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wConsecB", 2f);
                bool aFailedKept = DebtBookScene.AIDigFillDebtBook.HasFailedWorldForTest("wConsecA");

                // Seed B with (2,2) flushed to disk, then delete (2,2)
                DigFillDebt.Of("ai").Add(2, 2, 301, 0, "guard-breach", DigFillWhyKind.Other, "b1", placed: true);
                bool seedBOk = DebtBookScene.AIDigFillDebtBook.FlushForLeaving("seedB", clearAfter: false);
                DigFillDebt.Of("ai").Remove(2, 2);

                // Normal B tick while A's retry write is artificially blocked for up to 3s -> MUST return in <200ms (non-blocking)!
                slowNextA = true;
                blockSlowA.Reset();
                var swB = Stopwatch.StartNew();
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wConsecB", 3.5f);
                swB.Stop();
                bool bTickFast = swB.ElapsedMilliseconds < 200;
                slowAEntered.Wait(500);
                slowNextA = false;
                blockSlowA.Set();
                Thread.Sleep(30); // let failed async attempt finish

                // Now fail B as well and re-enter A (A failed -> B failed -> re-enter A)!
                failB = true;
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wConsecA";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wConsecA", 5f);
                bool bothFailedHeld = DebtBookScene.AIDigFillDebtBook.HasFailedWorldForTest("wConsecA")
                    && DebtBookScene.AIDigFillDebtBook.HasFailedWorldForTest("wConsecB");
                bool aNoResurrectMem = DigFillDebt.Of("ai").Count == 0;

                // Unblock both disks, switch back to B (flushing A's empty delete to disk), and check B does NOT resurrect (2,2)!
                failA = false; failB = false;
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wConsecB";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wConsecB", 6.5f);
                bool bNoResurrectMem = DigFillDebt.Of("ai").Count == 0;
                bool flushFinalOk = DebtBookScene.AIDigFillDebtBook.FlushForLeaving("final", clearAfter: true);
                DigFillDebt.ClearAll();

                // Reload both A and B fresh from disk -> both files and memory must have 0 rows!
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wConsecA";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wConsecA", 8f);
                int reloadACount = DigFillDebt.Of("ai").Count;
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wConsecB";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wConsecB", 9f);
                int reloadBCount = DigFillDebt.Of("ai").Count;
                string txtA = File.ReadAllText(DebtBookScene.AIDigFillDebtBook.PathOf("wConsecA"));
                string txtB = File.ReadAllText(DebtBookScene.AIDigFillDebtBook.PathOf("wConsecB"));
                bool filesClean = txtA.Contains("\"debts\":[]") && txtB.Contains("\"debts\":[]")
                    && reloadACount == 0 && reloadBCount == 0
                    && DebtBookScene.AIDigFillDebtBook.FailedWorldCountForTest == 0;

                C(seedAOk && seedBOk && aFailedKept && bTickFast && bothFailedHeld && aNoResurrectMem && bNoResurrectMem && flushFinalOk && filesClean,
                    $"WB-N5a consecutive A/B failures: fastB={bTickFast}({swB.ElapsedMilliseconds}ms) bothHeld={bothFailedHeld} memNoRes={aNoResurrectMem}/{bNoResurrectMem} filesClean={filesClean}");
            }

            // (3) Re-entry read count: 1 read on initial load, 0 redundant reads while staying in world, exactly 1 read on re-entry.
            {
                int readCalls = 0;
                var disk = AIPlacedWalls.DiskFiles(null);
                AIBaseAreaFiles ReadCountFiles() => new AIBaseAreaFiles
                {
                    Exists = disk.Exists,
                    Read = p => { readCalls++; return disk.Read(p); },
                    Write = disk.Write,
                    Replace = disk.Replace,
                    Move = disk.Move,
                    Log = disk.Log,
                };
                // Seed file for wRead
                string seedPath = Path.Combine(tmpRoot, DigFillDebtBookData.RelPath("wRead"));
                Directory.CreateDirectory(Path.GetDirectoryName(seedPath));
                var seedData = new DigFillDebtBookData();
                seedData.Put(new DigFillDebtRow { Who = "ai", X = 4, Y = 5, Obj = 301, CreatedUnix = 99900, Placed = true });
                File.WriteAllText(seedPath, seedData.Write());

                DebtBookScene.SceneReset.Reset(tmpRoot, ReadCountFiles);
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wRead";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wRead", 10f);
                int afterFirst = readCalls;
                for (int i = 0; i < 6; i++) DebtBookScene.AIDigFillDebtBook.EnsureWorld("wRead", 11f + i);
                int afterStay = readCalls;
                // Leave and re-enter same world
                DebtBookScene.AIDigFillDebtBook.FlushForLeaving("left", clearAfter: true);
                DigFillDebt.ClearAll();
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wRead", 20f);
                int afterReenter = readCalls;
                for (int i = 0; i < 4; i++) DebtBookScene.AIDigFillDebtBook.EnsureWorld("wRead", 21f + i);
                int afterReenterStay = readCalls;
                C(afterFirst == 1 && afterStay == 1 && afterReenter == 2 && afterReenterStay == 2 && DigFillDebt.Of("ai").Has(4, 5),
                    $"WB-K12 (2): read counts exact — first={afterFirst}, stay={afterStay}, re-enter={afterReenter}, stay2={afterReenterStay}");
            }

            // (4) hosted=false leave clears PendingBaseWallBook remaining reservations to 0 via verbatim AIPlayerSpikeMod block.
            {
                DebtBookScene.SceneReset.Reset(tmpRoot);
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wHost";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wHost", 1f);
                DebtBookScene.AIDigFillDebtBook.StoreForTest.QueueOverride = _ => { };
                DigFillDebt.Of("ai").Add(6, 7, 301, 0, "guard-breach", DigFillWhyKind.Other, "h", placed: true);
                DebtBookScene.PendingBaseWallBook.Enqueue("wHost", "ai", 1, 10, 11, 301, 1f);
                DebtBookScene.PendingBaseWallBook.Enqueue("wHost", "ai", 1, 12, 13, 301, 1.1f);
                DebtBookScene.AIBrain.ActiveReserved = 2;
                DebtBookScene.HostedLeaveProbe._wasHostedForDebt = true;
                bool beforeOk = DebtBookScene.PendingBaseWallBook.Count == 2 && DebtBookScene.AIBrain.ActiveReserved == 2;
                DebtBookScene.HostedLeaveProbe.Step(hosted: false);
                string hostText = File.Exists(DebtBookScene.AIDigFillDebtBook.PathOf("wHost")) ? File.ReadAllText(DebtBookScene.AIDigFillDebtBook.PathOf("wHost")) : "";
                C(beforeOk && DebtBookScene.PendingBaseWallBook.Count == 0 && DebtBookScene.AIBrain.ActiveReserved == 0
                    && DigFillDebt.CaptureAll().Count == 0 && hostText.Contains("[\"ai\",6,7,"),
                    "WB-K12 (3): hosted=false flushes debts to disk and leaves 0 remaining PendingBaseWallBook reservations");
            }

            // (5) Unloaded states (Pending / Future / Unreadable): Owe deferred (0 live rows) & Tidy holds ALL wall blocks;
            //     positive control (loaded & writable): Owe records debt & Tidy reserves only KeepCounts for owed blocks.
            {
                var wallBag = new List<(int id, int n)> { (301, 12), (300, 8) };

                // (a) Pending (unconfirmed empty WorldIdNow)
                DebtBookScene.SceneReset.Reset(tmpRoot);
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "";
                var pPend = new DebtBookScene.TunnelOweProbe { _originWorld = "wP", _who = "ai" };
                // Ensure hook is wired
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wDummy", 0.5f);
                DebtBookScene.AIDigFillDebtBook.FlushForLeaving("reset", clearAfter: true);
                DigFillDebt.ClearAll();
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "";
                pPend.RunOwe(new DigFillCell { X = 1, Y = 2, Obj = 301, Placed = true }, DigFillWhyKind.Other, "pending");
                var keepPend = DebtBookScene.TidyDebtKeepProbe.Compute(wallBag);
                bool pendOk = DigFillDebt.Of("ai").Count == 0 && keepPend.TryGetValue(301, out int kp301) && kp301 == 12 && keepPend.TryGetValue(300, out int kp300) && kp300 == 8;

                // (b) Future (v99 file on disk)
                string futPath = Path.Combine(tmpRoot, DigFillDebtBookData.RelPath("wFut"));
                Directory.CreateDirectory(Path.GetDirectoryName(futPath));
                File.WriteAllText(futPath, "{\"v\":99,\"debts\":[]}");
                DebtBookScene.SceneReset.Reset(tmpRoot);
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wFut";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wFut", 5f);
                var pFut = new DebtBookScene.TunnelOweProbe { _originWorld = "wFut", _who = "ai" };
                pFut.RunOwe(new DigFillCell { X = 1, Y = 2, Obj = 301, Placed = true }, DigFillWhyKind.Other, "future");
                var keepFut = DebtBookScene.TidyDebtKeepProbe.Compute(wallBag);
                bool futOk = DebtBookScene.AIDigFillDebtBook.StoreForTest.LastLoad == AIBasePlanStore.Load.Future
                    && DigFillDebt.Of("ai").Count == 0 && File.ReadAllText(futPath).Contains("\"v\":99")
                    && keepFut.TryGetValue(301, out int kf301) && kf301 == 12 && keepFut.TryGetValue(300, out int kf300) && kf300 == 8;

                // (c) Unreadable (IOException on read) -> Owe deferred (0 live, OwedN==0, DeferredCount==1) -> after 5s read succeeds, deferred debt auto-applies with OwedN==1!
                string unrPath = Path.Combine(tmpRoot, DigFillDebtBookData.RelPath("wUnr"));
                Directory.CreateDirectory(Path.GetDirectoryName(unrPath));
                File.WriteAllText(unrPath, "{\"v\":1,\"debts\":[]}");
                bool unrFailRead = true;
                var disk = AIPlacedWalls.DiskFiles(null);
                DebtBookScene.SceneReset.Reset(tmpRoot, () => new AIBaseAreaFiles
                {
                    Exists = disk.Exists,
                    Read = p => unrFailRead ? throw new IOException("locked") : disk.Read(p),
                    Write = disk.Write,
                    Replace = disk.Replace,
                    Move = disk.Move,
                    Log = disk.Log,
                });
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wUnr";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wUnr", 5f);
                var pUnr = new DebtBookScene.TunnelOweProbe { _originWorld = "wUnr", _who = "ai" };
                pUnr.RunOwe(new DigFillCell { X = 1, Y = 2, Obj = 301, Placed = true }, DigFillWhyKind.Other, "unreadable");
                var keepUnr = DebtBookScene.TidyDebtKeepProbe.Compute(wallBag);
                bool unrWhileBlocked = DebtBookScene.AIDigFillDebtBook.StoreForTest.LastLoad == AIBasePlanStore.Load.Unreadable
                    && DigFillDebt.Of("ai").Count == 0 && pUnr.OwedN == 0 && DigFillDebt.DeferredCount == 1
                    && keepUnr.TryGetValue(301, out int ku301) && ku301 == 12 && keepUnr.TryGetValue(300, out int ku300) && ku300 == 8;
                // Now read recovers at +5s -> EnsureWorld loads wUnr and automatically records deferred (1,2) & increments OwedN to 1!
                unrFailRead = false;
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wUnr", 10.5f);
                DebtBookScene.AIDigFillDebtBook.FlushForLeaving("unr-recovered", clearAfter: false);
                string unrDisk = File.Exists(unrPath) ? File.ReadAllText(unrPath) : "";
                bool unrRecoveredOk = DigFillDebt.Of("ai").Has(1, 2) && pUnr.OwedN == 1 && DigFillDebt.DeferredCount == 0
                    && unrDisk.Contains("[\"ai\",1,2,");
                bool unrOk = unrWhileBlocked && unrRecoveredOk;

                // (c2) N5(b) Null hook (OnEnsureWorldFor == null before first EnsureWorld): Owe defers cleanly instead of bypassing check, then applies on origin load!
                DebtBookScene.SceneReset.Reset(tmpRoot);
                var pNull = new DebtBookScene.TunnelOweProbe { _originWorld = "wNullHook", _who = "ai" };
                pNull.RunOwe(new DigFillCell { X = 11, Y = 12, Obj = 301, Placed = true }, DigFillWhyKind.Other, "null-hook");
                bool nullHookDeferred = DigFillDebt.OnEnsureWorldFor == null && DigFillDebt.Of("ai").Count == 0 && pNull.OwedN == 0 && DigFillDebt.DeferredCount == 1;
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wNullHook";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wNullHook", 15f);
                DebtBookScene.AIDigFillDebtBook.FlushForLeaving("null-hook-flushed", clearAfter: false);
                string nullDisk = File.Exists(DebtBookScene.AIDigFillDebtBook.PathOf("wNullHook")) ? File.ReadAllText(DebtBookScene.AIDigFillDebtBook.PathOf("wNullHook")) : "";
                bool nullHookApplied = DigFillDebt.Of("ai").Has(11, 12) && pNull.OwedN == 1 && DigFillDebt.DeferredCount == 0 && nullDisk.Contains("[\"ai\",11,12,");

                // (d) Positive control (loaded & writable): Owe records 1 debt (301), Tidy keeps ONLY 1 of 301 and 0 of 300
                DebtBookScene.SceneReset.Reset(tmpRoot);
                DebtBookScene.AIPlayerSpikeMod.WorldIdNow = "wOk";
                DebtBookScene.AIDigFillDebtBook.EnsureWorld("wOk", 5f);
                DebtBookScene.AIDigFillDebtBook.StoreForTest.QueueOverride = _ => { };
                var pOk = new DebtBookScene.TunnelOweProbe { _originWorld = "wOk", _who = "ai" };
                pOk.RunOwe(new DigFillCell { X = 1, Y = 2, Obj = 301, Placed = true }, DigFillWhyKind.Other, "ok");
                var keepOk = DebtBookScene.TidyDebtKeepProbe.Compute(wallBag);
                bool posOk = DigFillDebt.Of("ai").Count == 1 && pOk.OwedN == 1
                    && keepOk.TryGetValue(301, out int ko301) && ko301 == 1 && !keepOk.ContainsKey(300);

                C(pendOk && futOk && unrOk && nullHookDeferred && nullHookApplied && posOk,
                    $"WB-K12 (4)/N5b: unloaded/null-hook states defer Owe (OwedN=0) & apply on origin load with matching OwedN=1 (pend={pendOk} fut={futOk} unr={unrOk} nullHook={nullHookDeferred}/{nullHookApplied} pos={posOk})");
            }
        }
        finally
        {
            DebtBookScene.AIDigFillDebtBook.ResetForTest();
            DebtBookScene.PendingBaseWallBook.ClearAll("cleanup");
            DigFillDebt.UnixNow = prevClock;
            DigFillDebt.ClearAll();
            try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); } catch { }
        }
    }

    static void GameWiring()
    {
        string mod = Src("AIPlayerSpikeMod.cs");
        string step = Src("AIBrain.StepScript.cs");
        string tidy = Src("AIShare.Tidy.cs");
        string tunnel = Src("AITunnelSkill.cs");
        string bw = Src("AIBrain.BaseWalls.cs");
        string book = Src("AIDigFillDebtBook.cs");

        C(step.Contains("if (!AIDigFillDebtBook.EnsureWorld(AIPlayerSpikeMod.WorldIdNow, UnityEngine.Time.realtimeSinceStartup)) return false;"),
            "WB-Wire1: DebtWorkReady loads confirmed WorldIdNow before checking Count==0");
        C(tidy.Contains("AIDigFillDebtBook.EnsureWorld(widNow, UnityEngine.Time.realtimeSinceStartup)") && tidy.Contains("AIPlayerSpikeMod.WorldIdNow"),
            "WB-Wire2: AIShare.Tidy ensures confirmed WorldIdNow before KeepCounts");
        C(tunnel.Contains("DigFillDebt.OnEnsureWorldFor == null || !DigFillDebt.OnEnsureWorldFor(_originWorld)") && tunnel.Contains("DigFillDebt.Defer(") && book.Contains("DigFillDebt.OnEnsureWorldFor = origin => EnsureWorldForOrigin(origin, Time.realtimeSinceStartup);"),
            "WB-Wire3: AITunnelSkill.Owe verifies origin world via OnEnsureWorldFor and defers on null/false");
        int idxDisposeAll = mod.IndexOf("internal static void DisposeAll(", StringComparison.Ordinal);
        int idxFlush = idxDisposeAll >= 0 ? mod.IndexOf("AIDigFillDebtBook.FlushForLeaving(reason, clearAfter: true);", idxDisposeAll, StringComparison.Ordinal) : -1;
        int idxPending = idxFlush >= 0 ? mod.IndexOf("PendingBaseWallBook.ClearAll(reason);", idxFlush, StringComparison.Ordinal) : -1;
        int idxClear = idxPending >= 0 ? mod.IndexOf("DigFillDebt.ClearAll();", idxPending, StringComparison.Ordinal) : -1;
        C(idxDisposeAll >= 0 && idxFlush > idxDisposeAll && idxPending > idxFlush && idxClear > idxPending
            && mod.Contains("PendingBaseWallBook.ClearAll(\"left the hosted game\");")
            && mod.Contains("DisposeThinWorld(\"playerGuid mismatch\");") && mod.Contains("AIDigFillDebtBook.FlushForLeaving(\"playerGuid mismatch\", clearAfter: false);")
            && mod.Contains("DisposeThinWorld(\"turned off by host (/ai off)\");") && mod.Contains("AIDigFillDebtBook.FlushForLeaving(\"turned off by host (/ai off)\", clearAfter: false);")
            && tidy.Contains("bool debtReady = !string.IsNullOrEmpty(widNow) && AIDigFillDebtBook.EnsureWorld("),
            "WB-Wire4: DisposeAll (non-negative ordered indices), hosted->false (with Pending.ClearAll), playerGuid mismatch, /ai off, and Tidy hold-on-unloaded wired");
        C(bw.Contains("!classify(new int2(c.x, c.y), ObjectID.None).InScope && !AIEdge.IsProtectedWall(new int2(c.x, c.y))")
            && bw.Contains("AIEdge.NoteSharedEscape(new int2(x, y), MbWho, refilled: true, detail: \"debt-filled\");")
            && bw.Contains("internal static void ReportExpiredDebt(string who, DigFillDebt.Item it)")
            && bw.Contains("using (AIAgent.Enter(owner))"),
            "WB-Wire5: BaseWalls protects boundary debt, syncs NoteSharedEscape(refilled:true), and routes load-expiry to owning member");
        C(book.Contains("if (ok)") && book.Contains("_store.ResetLoadedState();") && book.Contains("AIPlacedWalls.DiskFiles(null)"),
            "WB-Wire6: AIDigFillDebtBook uses main-thread-safe DiskFiles(null), logs flushed only on ok, and retains failed leave path");
    }
}
