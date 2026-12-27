using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Performance Stage 3B (P3B-2 AIJournal KeepRevs pruning + P3B-5 AIReadAheadFiles product helpers & lifecycle wiring).
public static class PerfStage3BTests
{
    public static void Run()
    {
        JournalBulkBoundedLeak();
        JournalSmallOracleParity();
        ReadAheadRealFiles();
        LifecycleWiring();
    }

    // R-2 (1): Large-scale churn (3,000+ keys created/updated/deleted + new-key-only revs) stays bounded under KeepRevs=64.
    private static void JournalBulkBoundedLeak()
    {
        var live = new AIJournal { KeepRevs = 64 };
        live.Reset(0);
        long rev = 0;
        // Phase 1: create and delete 3,000 ephemeral keys across 120 revisions
        for (int batch = 0; batch < 60; batch++)
        {
            rev++;
            for (int k = 0; k < 50; k++) live.Apply(rev, $"s:offer|{batch}_{k}", "v1");
            rev++;
            for (int k = 0; k < 50; k++) live.Apply(rev, $"s:offer|{batch}_{k}", null);
        }
        long peakHist = live.HistoryEntries;
        // Phase 2: advance past KeepRevs=64 using ONLY new-key insertions (tests P3B-D2 early-return prune path)
        for (int i = 0; i < 80; i++)
        {
            rev++;
            live.Apply(rev, $"s:fresh|{i}", "ok");
        }
        long afterNewKeyAdvance = live.HistoryEntries;
        Program.Check(peakHist > 0 && afterNewKeyAdvance == 0 && live.Count == 80,
            $"P3B-2a: bulk dead-key churn pruned to 0 via new-key-only revisions (peakHist={peakHist}, after={afterNewKeyAdvance}, liveCount={live.Count})");

        // Phase 3: live keys modified once then left untouched past 2*KeepRevs (guaranteed prune boundary) also drop from _hist while staying in _now
        rev++;
        for (int k = 0; k < 40; k++) live.Apply(rev, $"s:fresh|{k}", "v2");
        long histModified = live.HistoryEntries;
        for (int i = 0; i < 130; i++)
        {
            rev++;
            live.Apply(rev, $"s:fresh2|{i}", "z");
        }
        Program.Check(histModified == 80 && live.HistoryEntries == 0 && live.Current("s:fresh|0") == "v2" && live.At("s:fresh|0", live.MinKnown) == "v2",
            $"P3B-2b: untouched modified live keys drop stale _hist while Current/At keep value (histBefore={histModified}, after={live.HistoryEntries})");
    }

    // R-2 (2): Small exhaustive oracle parity (KeepRevs=4 vs KeepRevs=0) across create/update/delete/re-add/new-key-only/empty-rev/Reset.
    private static void JournalSmallOracleParity()
    {
        var live = new AIJournal { KeepRevs = 4 };
        var oracle = new AIJournal { KeepRevs = 0 };
        string[] keys = { "a", "b", "c", "d", "e", "f" };
        var rng = new Random(20261220);
        bool allOk = true;

        void VerifyAllKnown(long rev, string tag)
        {
            long minK = live.MinKnown;
            if (live.ContentHash != oracle.ContentHash)
            {
                allOk = false;
                Program.Check(false, $"P3B-2c {tag} rev={rev}: ContentHash mismatch");
                return;
            }
            for (long r = minK; r <= rev; r++)
            {
                bool okLiveHash = live.HashAt(r, out ulong lh);
                bool okOracHash = oracle.HashAt(r, out ulong oh);
                if (!okLiveHash || !okOracHash || lh != oh)
                {
                    allOk = false;
                    Program.Check(false, $"P3B-2c {tag} rev={rev} r={r}: HashAt mismatch (live={okLiveHash}:{lh:x16}, oracle={okOracHash}:{oh:x16})");
                    return;
                }
                for (int i = 0; i < keys.Length; i++)
                {
                    string lv = live.At(keys[i], r), ov = oracle.At(keys[i], r);
                    if (lv != ov)
                    {
                        allOk = false;
                        Program.Check(false, $"P3B-2c {tag} rev={rev} r={r} k={keys[i]}: At mismatch (live='{lv}', oracle='{ov}')");
                        return;
                    }
                }
                var le = live.EntriesAt(r);
                var oe = oracle.EntriesAt(r);
                if (le.Count != oe.Count)
                {
                    allOk = false;
                    Program.Check(false, $"P3B-2c {tag} rev={rev} r={r}: EntriesAt count mismatch ({le.Count} vs {oe.Count})");
                    return;
                }
                for (int i = 0; i < le.Count; i++)
                {
                    if (le[i].Key != oe[i].Key || le[i].Value != oe[i].Value)
                    {
                        allOk = false;
                        Program.Check(false, $"P3B-2c {tag} rev={rev} r={r}: EntriesAt[{i}] mismatch ({le[i].Key}={le[i].Value} vs {oe[i].Key}={oe[i].Value})");
                        return;
                    }
                }
            }
        }

        live.Reset(0); oracle.Reset(0);
        long rev = 0;
        for (int step = 1; step <= 40; step++)
        {
            rev++;
            if (step % 11 == 0)
            {
                var empty = new AIJournal.Line { Kind = "state", Agent = "a", Rev = rev };
                empty.ApplyTo(live);
                empty.ApplyTo(oracle);
            }
            else if (step % 7 == 0)
            {
                string nk = "n" + step;
                live.Apply(rev, nk, "v" + step);
                oracle.Apply(rev, nk, "v" + step);
            }
            else
            {
                int ops = 1 + rng.Next(3);
                for (int o = 0; o < ops; o++)
                {
                    string k = keys[rng.Next(keys.Length)];
                    int mode = rng.Next(3);
                    string val = mode == 0 ? null : "val" + rng.Next(4);
                    live.Apply(rev, k, val);
                    oracle.Apply(rev, k, val);
                }
            }
            VerifyAllKnown(rev, "walk");
        }
        rev++;
        live.Reset(rev); oracle.Reset(rev);
        VerifyAllKnown(rev, "post-reset");
        for (int step = 1; step <= 10; step++)
        {
            rev++;
            string k = keys[step % keys.Length];
            string v = step % 2 == 0 ? null : "r" + step;
            live.Apply(rev, k, v);
            oracle.Apply(rev, k, v);
            VerifyAllKnown(rev, "after-reset");
        }
        Program.Check(allOk, "P3B-2c: exhaustive KeepRevs=4 vs KeepRevs=0 parity across 51 revisions (create/update/delete/re-add/new-key/empty-rev/reset)");
    }

    // P3B-5: exercises production AIReadAheadFiles.ReadPrimaryOrTmp + TryTakeFor directly with real files.
    private static void ReadAheadRealFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), "ck-test-tmp", "p3b5-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var writer = new AIRecordWriter(true);

            // 1. Normal finds-told.json via production ReadPrimaryOrTmp + TryTakeFor
            string fp = Path.Combine(root, AIFindTold.FileName);
            var sampleFinds = new AIFindTold();
            sampleFinds.Begin(2203, new Unity.Mathematics.int2(-189, 19));
            sampleFinds.Done(new[] { (2203, -189, 19) }, 1797735392);
            File.WriteAllText(fp, sampleFinds.ToJson(), Encoding.UTF8);
            var fSlot = AIReadAhead<AIFindTold>.StartWork(writer, "w1", fp,
                () => AIFindTold.Parse(AIReadAheadFiles.ReadPrimaryOrTmp(fp, AICharLoad.LooksWhole)), run: act => act());
            // World and path mismatch must reject without consuming the handle
            bool rejectWorld = !AIReadAheadFiles.TryTakeFor(ref fSlot, writer, "w2", fp, out _, out _) && fSlot != null;
            bool rejectPath = !AIReadAheadFiles.TryTakeFor(ref fSlot, writer, "w1", fp + ".other", out _, out _) && fSlot != null;
            bool takeMatch = AIReadAheadFiles.TryTakeFor(ref fSlot, writer, "w1", fp, out var fv, out _)
                && fSlot == null && fv != null && fv.Count == 1 && fv.Told(2203, new Unity.Mathematics.int2(-189, 19));
            Program.Check(rejectWorld && rejectPath && takeMatch,
                "P3B-5a: AIReadAheadFiles.TryTakeFor rejects world/path mismatch, consumes once, and loads finds-told.json non-blocking");

            // 2. .tmp fallback for finds-told.json
            File.Delete(fp);
            File.WriteAllText(fp + ".tmp", sampleFinds.ToJson(), Encoding.UTF8);
            var fTmp = AIReadAhead<AIFindTold>.StartWork(writer, "w1", fp,
                () => AIFindTold.Parse(AIReadAheadFiles.ReadPrimaryOrTmp(fp, AICharLoad.LooksWhole)), run: act => act());
            Program.Check(AIReadAheadFiles.TryTakeFor(ref fTmp, writer, "w1", fp, out var ftv, out _) && ftv != null && ftv.Told(2203, new Unity.Mathematics.int2(-189, 19)),
                "P3B-5b: AIReadAheadFiles.ReadPrimaryOrTmp recovers whole finds-told.json.tmp when primary missing");

            // 3. .old only: read from it
            File.Delete(fp + ".tmp");
            File.WriteAllText(fp + ".old", sampleFinds.ToJson(), Encoding.UTF8);
            var fOld = AIReadAhead<AIFindTold>.StartWork(writer, "w1", fp,
                () => AIFindTold.Parse(AIReadAheadFiles.ReadPrimaryOrTmp(fp, AICharLoad.LooksWhole)), run: act => act());
            Program.Check(AIReadAheadFiles.TryTakeFor(ref fOld, writer, "w1", fp, out var fov, out _) && fOld == null && fov != null && fov.ToJson() == sampleFinds.ToJson(),
                "P3B-5c: finds-told.json left only as .old is read from it");

            // 4. Non-empty unused-gear.json verified by identifiable entry + .tmp recovery + foreign format null (MemoryOnly)
            string up = Path.Combine(root, GearJudged.FileName);
            var gj = new GearJudged();
            var piece = new GearPiece { At = GearAt.Bag, Owner = "Claude", Slot = 3, Item = "CopperSword", Variation = 0, Kind = "MeleeWeapon", Amount = 100 };
            gj.Answer(piece, Judge.Unused, 50, "Claude", 1797735392);
            File.WriteAllText(up, gj.Write(), Encoding.UTF8);
            var uSlot = AIReadAhead<GearJudged>.StartWork(writer, "w1", up,
                () => GearJudged.Parse(AIReadAheadFiles.ReadPrimaryOrTmp(up, AICharLoad.LooksWhole, "")), run: act => act());
            Program.Check(AIReadAheadFiles.TryTakeFor(ref uSlot, writer, "w1", up, out var uv, out _)
                && uv != null && uv.Count == 1 && uv.Get(piece.Key)?.Value == Judge.Unused,
                "P3B-5d: AIReadAhead<GearJudged> loads non-empty unused-gear.json and preserves judged entry");

            File.Delete(up);
            File.WriteAllText(up + ".tmp", gj.Write(), Encoding.UTF8);
            var uTmp = AIReadAhead<GearJudged>.StartWork(writer, "w1", up,
                () => GearJudged.Parse(AIReadAheadFiles.ReadPrimaryOrTmp(up, AICharLoad.LooksWhole, "")), run: act => act());
            Program.Check(AIReadAheadFiles.TryTakeFor(ref uTmp, writer, "w1", up, out var utv, out _)
                && utv != null && utv.Count == 1 && utv.Get(piece.Key)?.Value == Judge.Unused,
                "P3B-5d2: AIReadAhead<GearJudged> recovers whole unused-gear.json.tmp when primary missing");

            File.Delete(up + ".tmp");
            File.WriteAllText(up, "{not-valid-gear-ledger", Encoding.UTF8);
            var uBad = AIReadAhead<GearJudged>.StartWork(writer, "w1", up,
                () => GearJudged.Parse(AIReadAheadFiles.ReadPrimaryOrTmp(up, AICharLoad.LooksWhole, "")), run: act => act());
            Program.Check(AIReadAheadFiles.TryTakeFor(ref uBad, writer, "w1", up, out var ubv, out _) && ubv == null,
                "P3B-5e: AIReadAhead<GearJudged> returns TryTakeFor=true with null value on foreign format (MemoryOnly)");

            // 5. .old only for unused-gear.json
            File.Delete(up);
            File.WriteAllText(up + ".old", gj.Write(), Encoding.UTF8);
            var uOld = AIReadAhead<GearJudged>.StartWork(writer, "w1", up,
                () => GearJudged.Parse(AIReadAheadFiles.ReadPrimaryOrTmp(up, AICharLoad.LooksWhole, "")), run: act => act());
            Program.Check(AIReadAheadFiles.TryTakeFor(ref uOld, writer, "w1", up, out var uov, out _) && uOld == null && uov != null && uov.Count == 1,
                "P3B-5f: unused-gear.json left only as .old is read from it");

            // 6. Unfinished work: false at once, and it stays to be taken later
            Action deferred = null;
            var uPending = AIReadAhead<GearJudged>.StartWork(writer, "w1", up,
                () => GearJudged.Parse(AIReadAheadFiles.ReadPrimaryOrTmp(up, AICharLoad.LooksWhole, "")), run: act => deferred = act);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool tookPending = AIReadAheadFiles.TryTakeFor(ref uPending, writer, "w1", up, out _, out _);
            sw.Stop();
            Program.Check(!tookPending && uPending != null && sw.Elapsed.TotalMilliseconds < 100.0 && deferred != null,
                $"P3B-5g: an unfinished read is not waited for and stays ({sw.Elapsed.TotalMilliseconds:F2} ms)");
            var uFail = AIReadAhead<GearJudged>.StartWork(writer, "w1", up, () => throw new IOException("sharing violation"), run: act => act());
            bool first = AIReadAheadFiles.TryTakeFor(ref uFail, writer, "w1", up, out _, out _), again = AIReadAheadFiles.TryTakeFor(ref uFail, writer, "w1", up, out var none, out var failed);
            Program.Check(!first && again && uFail == null && none == null && failed is IOException, "P3B-5g2: a read that fails is read once more in the background, then given with what stopped it");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    private static string MethodSlice(string src, string sig)
    {
        int i = src.IndexOf(sig, StringComparison.Ordinal);
        if (i < 0) return "";
        int brace = src.IndexOf('{', i);
        if (brace < 0) return "";
        int depth = 0;
        for (int p = brace; p < src.Length; p++)
        {
            if (src[p] == '{') depth++;
            else if (src[p] == '}' && --depth == 0) return src.Substring(brace, p - brace + 1);
        }
        return "";
    }

    // Minimal unique wiring checks scoped to each method body.
    private static void LifecycleWiring()
    {
        string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel));
        string mod = Src("AIPlayerSpikeMod.cs");
        string step1 = MethodSlice(mod, "private static void Step1_CreateThinWorld(");
        string disposeThin = MethodSlice(mod, "internal static void DisposeThinWorld(");
        string disposeAll = MethodSlice(mod, "internal static void DisposeAll(");
        int guidCheck = step1.IndexOf("if (guid != AiPlayerGuid)", StringComparison.Ordinal);
        int plannerAhead = step1.IndexOf("AIPlanner.ReadAhead();", StringComparison.Ordinal);
        int setCreated = step1.IndexOf("SetStage(Stage.ThinWorldCreated);", StringComparison.Ordinal);
        Program.Check(guidCheck > 0 && plannerAhead > guidCheck && setCreated > plannerAhead
            && disposeThin.Contains("if (!OtherAgentInWorld()) AIPlanner.DropReadAhead();")
            && disposeAll.Contains("AIPlanner.DropReadAhead();"),
            "P3B-5h: Step1 starts AIPlanner.ReadAhead after thin-world guid verification; DisposeThinWorld (last AI) and DisposeAll each drop it");

        string pl = Src("AIPlanner.cs"), unused = Src("AIPlanner.Unused.cs");
        Program.Check(pl.Contains("AIReadAheadFiles.ReadPrimaryOrTmp(") && pl.Contains("AIReadAheadFiles.TryTakeFor(ref _findToldAhead")
            && unused.Contains("AIReadAheadFiles.ReadPrimaryOrTmp(") && unused.Contains("AIReadAheadFiles.TryTakeFor(ref _unusedAhead")
            && pl.Contains("if (AITestSwitches.ChestSortActiveFromFiles()) UnusedReadAhead(w);") && !unused.Contains("AIRecords.WaitPath(") && !unused.Contains("ReadAllText("),
            "P3B-4/5i: product loaders share AIReadAheadFiles helpers, none is read on the main thread, the join reads the gear ledger only with the chest sort on");
    }
}
