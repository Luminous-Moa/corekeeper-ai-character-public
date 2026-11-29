using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

internal static class BasePersistenceTests
{
    internal static void WorldBases()
    {
        float now = 0;
        var disk = new Dictionary<string, string>();
        var log = new List<string>();
        var reads = new List<(string world, bool strict)>();
        var writes = new List<string>();
        bool readLocked = true, writeLocked = true;
        var cache = new AIWorldBaseCache((world, strict) =>
        {
            reads.Add((world, strict));
            if (readLocked) return null;
            return disk.TryGetValue(world, out var bytes) && AIWorldBaseSet.TryRead(bytes, out var set) ? set : new AIWorldBaseSet();
        }, (world, set) =>
        {
            writes.Add(world);
            if (writeLocked) return false;
            disk[world] = set.Write();
            return true;
        }, () => now, log.Add);

        var fallback = cache.Ensure(null);
        bool noWorld = reads.Count == 0 && !cache.IsLoaded(null);
        for (int i = 0; i < 6; i++)
        {
            now = 5 * i;
            noWorld &= ReferenceEquals(cache.Ensure("A"), fallback);
            now += 4.9f;
            noWorld &= ReferenceEquals(cache.Ensure("A"), fallback) && !cache.IsLoaded("A");
        }
        now = 30;
        readLocked = false;
        var first = cache.Ensure("A");
        Program.Check(noWorld && cache.IsLoaded("A") && reads.Count == 7 && reads.Take(6).All(r => r == ("A", true)) && reads[6] == ("A", false),
            "world base queries: no world has no IO; six failed strict reads (5 s apart) share the core fallback; the seventh may skip an unreadable member");
        first.SetMain(-4, 8, 17, "호스트");
        cache.SaveChange("A", first);
        now = 34.9f;
        bool shared = ReferenceEquals(cache.Ensure("A"), first) && writes.Count == 1 && !disk.ContainsKey("A");
        now = 35;
        cache.Ensure("A");   // still locked; reschedule from this failed attempt
        writeLocked = false;
        now = 39.9f;
        cache.Ensure("A");
        bool waiting = writes.Count == 2;
        now = 40;
        cache.Ensure("");
        bool noWorldIO = writes.Count == 2;
        cache.Ensure("A"); cache.Ensure("A");
        string saved = first.Write();
        Program.Check(shared && waiting && noWorldIO && reads.Count == 7 && writes.SequenceEqual(new[] { "A", "A", "A" }) && disk["A"] == saved
            && log.SequenceEqual(new[] { "BASE: world bases changed in memory but not saved — saved again in 5 s", "BASE: world bases saved on a retry: " + first.Text() }),
            "world base save retry: two members can see the unsaved edit; only a world query retries at the deadline, preserving the bytes and the two log lines");

        writeLocked = true;
        first.SetMain(90, 90, 18, "호스트");
        cache.SaveChange("A", first);
        now += 10;
        var secondWorld = cache.Ensure("B");
        writeLocked = false;
        var returned = cache.Ensure("A");
        Program.Check(reads.Count == 9 && reads[7] == ("B", true) && reads[8] == ("A", true) && secondWorld.MainBase().x == 0 && returned.Write() == saved
            && writes.Count == 4 && !disk.ContainsKey("B") && !ReferenceEquals(first, returned),
            "world base switch: an old dirty edit does not write during entry into another world; return loads the last saved bytes, with a fresh strict-read budget");
    }

    internal static void PlanWrites()
    {
        var disk = new Dictionary<string, string>();
        var committed = new List<string>();
        var log = new List<string>();
        var errors = new List<string>();
        var fileErrors = new List<string>();
        using var release = new ManualResetEventSlim(false);
        const string a = "A/base-plan.json", b = "B/base-plan.json", map = "A/base-plan-input-base.json";
        var io = new AIBaseAreaFiles
        {
            Exists = disk.ContainsKey,
            Write = (path, text) =>
            {
                if ((text == "first" || text == "before reload") && !release.Wait(10000)) throw new TimeoutException();
                if (text == "locked map") throw new IOException("locked");
                disk[path] = text;
            },
            Move = Commit, Replace = Commit, Log = fileErrors.Add,
        };
        void Commit(string tmp, string path)
        {
            disk[path] = disk[tmp];
            disk.Remove(tmp);
            committed.Add(path + "=" + disk[path]);
        }
        var writes = new AIBasePlanWrites(() => io, log.Add, (msg, ex) => errors.Add(msg));
        bool Drain()
        {
            bool done = SpinWait.SpinUntil(() => { writes.Pump(); return writes.Settled; }, 10000);
            writes.Pump();
            return done;
        }
        writes.Save(null, null, a, "first");
        writes.Save(null, null, a, "superseded");
        writes.Save(map, "map snapshot", a, "latest");
        bool waiting = !writes.Settled;
        writes.FlushPending();  // leave A while its first write is still active
        writes.Save(null, null, b, "new world");
        release.Set();
        Program.Check(Drain() && waiting && committed.SequenceEqual(new[] { a + "=first", map + "=map snapshot", a + "=latest", b + "=new world" })
            && log.SequenceEqual(new[] { "saving " + a, "saving " + a + " (the map file base-plan-input-base.json first)", "saving " + b }),
            "base plan writes: leaving flushes only the last pending snapshot after the active write; its map and record keep world A's paths, then world B is pumped");

        writes.Save(map, "locked map", a, "must not replace");
        bool failed = Drain() && disk[a] == "latest" && disk[map] == "map snapshot"
            && fileErrors.SequenceEqual(new[] { "BASEPLAN: not saved to " + map + " (IOException: locked)" })
            && errors.SequenceEqual(new[] { "baseplan: base-plan.json not saved" });
        Program.Check(failed, "base plan writes: failure of the map write preserves both files and reports the disk and frame errors");

        release.Reset();
        writes.Save(null, null, b, "before reload");
        writes.Save(null, null, b, "discard on reload");
        release.Set();
        writes.BeforeReload();
        Program.Check(Drain() && disk[b] == "before reload" && committed.Count == 5,
            "base plan writes: reload waits for the active write and discards the pending one");
    }
}
