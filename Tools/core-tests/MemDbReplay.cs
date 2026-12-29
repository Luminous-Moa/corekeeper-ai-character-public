// 기억 SQLite B6 (2026-11-23; design work/2026-11/2026-11-16-기억조회이전/design-v3.md 4.1 B6, design-v2.md 4.5-1, -6): a world's
// record folder replayed into a memory database through the writer's own paths, then its rows counted against the files
// and their order checked —
//   - <member>/events-*.jsonl (rotated, by name) then events.jsonl — the files the bridge's MemIndex reads, in its order
//     (기억 SQLite B7, E1's rotation case): every line as AIMemFeed.ExpEvent (the line's id, sess, t, play, kind, run, ents, src and d as
//     written) — the database's exp events are the file's lines in the file's order (a line repeated with the same sess and
//     id is one row, as the writer keeps it);
//   - <member>/memory.json and avoid-zones.json: the attach snapshot path (W12, AIMemSnapshot: ores, water, plots,
//     stations, pots, chests with their last contents; the zones) — what the game would hold right after loading them;
//   - <member>/known.json: the kinds seen / held, the tiles and drops as grants (AIMemFeed.Known at their own times) — the
//     game feeds these by its hooks as it meets them; the replay puts the file's whole set in;
//   - <world>/chat.jsonl: every line as the W9 path (AIChatFile.ToUtterance — the file's text as written, its notice kind,
//     tile and plays). Who was running then (the game's Live, N1: its clock ran) is read as the bridge reads it (묶음④ review
//     중요-1): a member of plays whose play there agrees with its own events.jsonl time line (HeardPresent = memderive.mjs
//     heardRow, the small fix's rule; a member turned off by /ai off keeps a stopped play and is away). So the audience the
//     replay writes is the (line, member) pairs the file path shows (Tools/ai-bridge/test/replay-heard.test.mjs checks it).
// goals.jsonl is not replayed (the goal runs are not part of B6). Object kind names come from the knowledge graph's
// o:<ObjectID> nodes (graph.json; the same names the game's ObjectID gives) — without it "ObjectID:<n>".
//   dotnet run -c Release --project Tools/core-tests -- --memdb-replay <world folder> <new database path> [graph.json]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

public static class MemDbReplay
{
    private static Dictionary<int, string> _names = new Dictionary<int, string>();
    private static string Name(long id) => id == 0 ? null : _names.TryGetValue((int)id, out var n) ? n : "ObjectID:" + id.ToString(CultureInfo.InvariantCulture);
    private static object Get(object o, string k) => o is Dictionary<string, object> d && d.TryGetValue(k, out var v) ? v : null;
    private static List<object> Arr(object o, string k) => Get(o, k) as List<object> ?? new List<object>();
    private static long L(object v) => v is double d ? (long)d : v is string s && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : 0;
    private static string Str(object v) => v as string;
    private static double D(object v, double dflt = -1) => v is double d ? d : dflt;

    // B11 review 중요-1 (HEAD 2026-11-24): the attach snapshot's talk part on an existing database, as each member's attach would
    // post it (AIMemFeed.TalkSnapshot: the writer reads the world's chat.jsonl and the member's event files) —
    //   dotnet run -c Release --project Tools/core-tests -- --memdb-talk-snapshot <world folder> <database>
    public static int TalkSnapshot(string worldDir, string db)
    {
        string world = Path.GetFileName(worldDir.TrimEnd('/', '\\'));
        if (!File.Exists(db)) { Console.WriteLine($"TALK: {db} missing"); return 2; }
        var w = new AIMemWriter(db, world) { RetryDelaysMs = new[] { 20 } };
        var feeds = new Dictionary<string, AIMemFeed>();
        foreach (var dir in Directory.GetDirectories(worldDir).Where(d => File.Exists(Path.Combine(d, "events.jsonl"))).OrderBy(d => d, StringComparer.Ordinal))
            { string cp = Path.Combine(worldDir, AIChatFile.FileName); var f = feeds[Path.GetFileName(dir)] = new AIMemFeed(w, Path.GetFileName(dir)); f.TalkSnapshot(cp, dir, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), File.Exists(cp) ? new FileInfo(cp).Length : 0); }
        // chatinc: a long file is read in chunks — each next chunk posted from its ACK, as the game's Pump does
        var until = Stopwatch.StartNew(); bool more = true;
        while (more && until.ElapsedMilliseconds < 600000)
        {
            more = false;
            w.Flush(120000);
            w.Pump(null, a => { if (a.Member != null && feeds.TryGetValue(a.Member, out var f) && f.TalkAgain(a)) more = true; });
        }
        bool ok = w.Flush(120000) && w.Rejected == 0;
        Console.WriteLine($"TALK {world}: flushed {ok} ({w.StatusLine()})");
        w.Stop(5000);
        using (var r = AISqlite.Open(db, create: false, readOnly: true))
            foreach (var x in r.Rows("SELECT member_id, json_extract(payload_json, '$.written') FROM events WHERE kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'talk' ORDER BY event_id"))
                Console.WriteLine($"  {x[0]}: {x[1]}");
        Console.WriteLine(ok ? "TALK OK" : "TALK DIFFERENT");
        return ok ? 0 : 1;
    }

    // Simulates attach ExpBackfill + part=memory + part=travel + chunked CellsSnapshot + part=avoid on an existing database copy.
    public static int AttachRecover(string worldDir, string db)
    {
        string world = Path.GetFileName(worldDir.TrimEnd('/', '\\'));
        if (!File.Exists(db)) { Console.WriteLine($"ATTACH-RECOVER: {db} missing"); return 2; }
        _names.Clear();
        using (var ro = AISqlite.Open(db, create: false, readOnly: true))
        {
            foreach (var r in ro.Rows("SELECT source_id, json_extract(static_json, '$.object_id') FROM entities WHERE kind = 'object_kind' AND scope = 'game' AND catalog_id = '' AND static_json IS NOT NULL ORDER BY entity_id"))
                if (!string.IsNullOrEmpty(r[0]) && !string.IsNullOrEmpty(r[1]) && int.TryParse(r[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int oid) && !_names.ContainsKey(oid))
                    _names[oid] = r[0];
            foreach (var r in ro.Rows(@"SELECT n.object_id, COALESCE((SELECT e.source_id FROM entities e WHERE e.entity_id = n.kind_entity), n.name)
FROM catalog_nodes n WHERE n.catalog_id = (SELECT active_catalog FROM database_meta WHERE id = 1) AND n.node_type = 'o' AND n.object_id IS NOT NULL AND COALESCE(n.name, '') <> ''"))
                if (!string.IsNullOrEmpty(r[0]) && !string.IsNullOrEmpty(r[1]) && int.TryParse(r[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int oid) && !_names.ContainsKey(oid))
                    _names[oid] = r[1];
        }
        var memberDirs = Directory.GetDirectories(worldDir).Where(d => File.Exists(Path.Combine(d, "events.jsonl"))).OrderBy(d => d, StringComparer.Ordinal).ToList();
        if (memberDirs.Count == 0) { Console.WriteLine($"ATTACH-RECOVER: no member folders with events.jsonl in {worldDir}"); return 2; }
        var w = new AIMemWriter(db, world) { RetryDelaysMs = new[] { 20 } };
        var feeds = new Dictionary<string, AIMemFeed>();
        var sw = Stopwatch.StartNew();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (var dir in memberDirs)
        {
            string m = Path.GetFileName(dir);
            var f = feeds[m] = new AIMemFeed(w, m);
            f.ExpBackfill(dir, now);
            string mp = Path.Combine(dir, "memory.json");
            if (File.Exists(mp))
            {
                string mtext = File.ReadAllText(mp);
                var ms = Memory(AIMemRules.Js.Parse(mtext), DateTimeOffset.FromUnixTimeSeconds(now).UtcDateTime);
                ms.FindsKept = AIRareFinds.HasArrays(mtext);
                f.Snapshot(ms);
            }
            string tp = Path.Combine(dir, "travel-memory.json");
            if (File.Exists(tp))
            {
                var td = AIMemRules.Js.Parse(File.ReadAllText(tp));
                var keys = Arr(td, "exitKeys"); var outs = Arr(td, "exitOutcomes"); var steps = Arr(td, "exitSteps"); var vis = Arr(td, "exitVisits"); var sq = Arr(td, "exitSeq");
                var xy = Arr(td, "xy"); var walk = Arr(td, "walk");
                var s = new AIMemSnapshot { Part = "travel", Utc = now, CellSize = 1 };
                for (int i = 0; i < keys.Count; i++)
                {
                    if (!(keys[i] is string k) || !System.Text.RegularExpressions.Regex.IsMatch(k, @"^g:-?\d+,-?\d+:[EWNS]$")) continue;
                    var x = new AIMemSnapshot.ExitSnap { Key = k, Outcome = i < outs.Count ? Str(outs[i]) ?? "" : "", Steps = i < steps.Count ? (int)L(steps[i]) : 0, Visits = i < vis.Count ? (int)L(vis[i]) : 0, Seq = i < sq.Count ? (int)L(sq[i]) : 0 };
                    s.Exits.Add(x); s.ExitSeq = Math.Max(s.ExitSeq, x.Seq);
                }
                int nCells = Math.Min(walk.Count, xy.Count / 2);
                s.HeldSeenCells = nCells;
                f.Snapshot(s);
                if (nCells > 0)
                {
                    var arr = new int[nCells * 2];
                    for (int i = 0; i < nCells; i++) { arr[i * 2] = (int)L(xy[i * 2]); arr[i * 2 + 1] = (int)L(xy[i * 2 + 1]); }
                    f.CellsSnapshot(arr, now, 1);
                }
            }
            string ap = Path.Combine(dir, AvoidStore.FileName);
            if (File.Exists(ap))
                f.Snapshot(AvoidStore.Snapshot(File.ReadAllText(ap), now));
        }
        bool more = true, flushed = true;
        while (more && sw.ElapsedMilliseconds < 120000)
        {
            more = false;
            if (!w.Flush(60000)) { flushed = false; break; }
            w.Pump(l => Console.WriteLine("  " + l), a =>
            {
                if (a.More && a.Member != null && feeds.TryGetValue(a.Member, out var f))
                {
                    if (a.Kind == "cells_sync" && f.CellsAgain(a)) more = true;
                    else if (a.Kind == "exp_backfill" && f.BackfillAgain(a)) more = true;
                }
            });
        }
        bool ok = flushed && !more && w.Flush(60000) && w.Rejected == 0 && w.Dropped == 0;
        long totalMs = sw.ElapsedMilliseconds;
        w.Stop(5000);
        Console.WriteLine($"ATTACH-RECOVER {world}: ok={ok} elapsed={totalMs} ms ({w.StatusLine()})");
        return ok ? 0 : 1;
    }

    // chatinc (memsql 읽기 기본 켬 준비 2.8 시간 재기): the attach of every member of a world folder on an existing database the
    // way the game does it now — the writer thread, the talk part in chunks (chunkLines; 0: one batch, the whole read at once as
    // before), the next chunk posted from the ACK at the Pump (a main-thread loop here), and a probe: a small batch of another
    // member every probeMs, its wait until its ACK (what the other members' records wait behind the talk part). Prints each talk
    // batch's note (lines, bytes, ms), the probes' wait (n, p50, p95, max) and the wall time until every talk part is done.
    //   dotnet run -c Release --project Tools/core-tests -- --memdb-talk-measure <world folder> <database> [chunkLines] [probeMs]
    public static int TalkMeasure(string worldDir, string db, int chunkLines, int probeMs)
    {
        string world = Path.GetFileName(worldDir.TrimEnd('/', '\\'));
        if (!File.Exists(db)) { Console.WriteLine($"TALK MEASURE: {db} missing"); return 2; }
        var w = new AIMemWriter(db, world) { RetryDelaysMs = new[] { 20 }, TalkChunkLines = chunkLines > 0 ? chunkLines : int.MaxValue, TalkChunkBytes = chunkLines > 0 ? AIMemDb.TalkChunkBytesDefault : long.MaxValue };
        string cp = Path.Combine(worldDir, AIChatFile.FileName);
        long size = File.Exists(cp) ? new FileInfo(cp).Length : 0;
        var feeds = new Dictionary<string, AIMemFeed>();
        var probe = new AIMemFeed(w, "zz-probe");
        probe.Session("probe", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 0);
        w.Flush(10000);   // the database open, the probe's member row there
        var sw = Stopwatch.StartNew();
        foreach (var dir in Directory.GetDirectories(worldDir).Where(d => File.Exists(Path.Combine(d, "events.jsonl"))).OrderBy(d => d, StringComparer.Ordinal))
        {
            string m = Path.GetFileName(dir);
            feeds[m] = new AIMemFeed(w, m);
            feeds[m].TalkSnapshot(cp, dir, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), size);
        }
        var sent = new Dictionary<long, double>(); var waits = new List<double>(); var notes = new List<string>();
        int chunks = 0, talkAcks = 0, open = feeds.Count; double nextProbe = 0, lastTalk = 0; long pid = 1;
        while (sw.Elapsed.TotalSeconds < 600)
        {
            w.Pump(n => notes.Add($"{sw.Elapsed.TotalMilliseconds:F0} ms  {n}"), a =>
            {
                if (sent.TryGetValue(a.SourceSeq, out double t0)) { waits.Add(sw.Elapsed.TotalMilliseconds - t0); sent.Remove(a.SourceSeq); return; }
                if (a.Kind != "snapshot" || a.Member == null || !feeds.ContainsKey(a.Member)) return;
                talkAcks++; lastTalk = sw.Elapsed.TotalMilliseconds;
                if (feeds[a.Member].TalkAgain(a)) chunks++; else open--;
            });
            if (open <= 0 && sent.Count == 0) break;
            if (open > 0 && sw.Elapsed.TotalMilliseconds >= nextProbe)
            {
                probe.ExpEvent(pid++, "probe", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 0, "tick", null, null, "game", "{}");
                sent[w.Accepted] = sw.Elapsed.TotalMilliseconds;
                nextProbe = sw.Elapsed.TotalMilliseconds + probeMs;
            }
            Thread.Sleep(1);
        }
        w.Flush(60000);
        w.Stop(5000);
        foreach (var n in notes.Where(n => n.Contains("talk part"))) Console.WriteLine("  " + n);
        waits.Sort();
        double P(double q) => waits.Count == 0 ? 0 : waits[Math.Min(waits.Count - 1, (int)Math.Floor(q * waits.Count))];
        var ms = notes.Select(n => System.Text.RegularExpressions.Regex.Match(n, @"the batch (\d+) ms")).Where(x => x.Success).Select(x => int.Parse(x.Groups[1].Value)).ToList();
        Console.WriteLine($"TALK MEASURE {world}: chat {size} bytes, chunk {(chunkLines > 0 ? chunkLines.ToString() : "whole")}, members {feeds.Count}: talk batches {talkAcks} (posted again {chunks}), talk done at {lastTalk:F0} ms; "
            + $"batch ms (with its commit) max {(ms.Count > 0 ? ms.Max() : 0)} sum {ms.Sum()}; probe waits n {waits.Count} p50 {P(0.5):F0} p95 {P(0.95):F0} max {(waits.Count > 0 ? waits[waits.Count - 1] : 0):F0} ms ({w.StatusLine()})");
        return w.Rejected == 0 && w.Dropped == 0 ? 0 : 1;
    }

    public static int Run(string worldDir, string db, string graph)
    {
        if (string.IsNullOrEmpty(graph)) { string kg = Environment.GetEnvironmentVariable("KG_DATA"); if (kg != null && File.Exists(Path.Combine(kg, "current.txt"))) graph = Path.Combine(kg, File.ReadAllText(Path.Combine(kg, "current.txt")).Trim(), "graph.json"); }
        if (!string.IsNullOrEmpty(graph) && File.Exists(graph))
            foreach (var kv in (Dictionary<string, object>)Get(AIMemRules.Js.Parse(File.ReadAllText(graph)), "nodes"))
                if (kv.Key.StartsWith("o:") && int.TryParse(kv.Key.Substring(2), out int n) && Str(Get(kv.Value, "name")) is string nm) _names[n] = nm;
        string world = Path.GetFileName(worldDir.TrimEnd('/', '\\'));
        if (File.Exists(db)) { Console.WriteLine($"REPLAY: {db} exists; give a new path"); return 2; }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(db)));
        var w = new AIMemWriter(db, world) { RetryDelaysMs = new[] { 20 } };
        var sw = Stopwatch.StartNew();
        var members = Directory.GetDirectories(worldDir).Where(d => File.Exists(Path.Combine(d, "events.jsonl")) || File.Exists(Path.Combine(d, "memory.json")) || File.Exists(Path.Combine(d, "travel-memory.json"))).OrderBy(d => d, StringComparer.Ordinal).ToList();
        var want = new Dictionary<string, (List<(string sess, long id)> ev, int ore, int water, int farm, int stations, int chests, int zones, int grants, int finds, int noDmg, int exits, HashSet<(int, int)> seen)>();
        var lines = new Dictionary<string, List<(double t, double play)>>();   // each member's time line (heardRow's)
        var zoneAt = new Dictionary<string, List<AvoidZone>>();
        foreach (var dir in members)
        {
            string m = Path.GetFileName(dir);
            var feed = new AIMemFeed(w, m);
            var eventFiles = EventFiles(dir);
            lines[m] = TimeLine(eventFiles);
            var evs = new List<(string, long)>(); var seenIds = new HashSet<(string, long)>();
            foreach (string ep in eventFiles)
                foreach (var line in File.ReadLines(ep))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    object e; try { e = AIMemRules.Js.Parse(line); } catch { continue; }
                    long id = L(Get(e, "id")); string sess = Str(Get(e, "sess"));
                    int src = line.IndexOf("\"src\":", StringComparison.Ordinal), dAt = src < 0 ? -1 : line.IndexOf(",\"d\":", src, StringComparison.Ordinal);
                    string d = dAt < 0 ? "{}" : line.Substring(dAt + 5, line.LastIndexOf('}') - dAt - 5);
                    var ents = Arr(e, "ents").Select(x => x as string).Where(x => x != null).ToList();
                    feed.ExpEvent(id, sess, L(Get(e, "t")), D(Get(e, "play")), Str(Get(e, "kind")), Str(Get(e, "run")), ents, Str(Get(e, "src")) ?? "game", d);
                    if (seenIds.Add((sess, id))) evs.Add((sess, id));
                }
            int ore = 0, water = 0, farm = 0, stations = 0, chests = 0, zones = 0, grants = 0, finds = 0, noDmg = 0, exits = 0;
            var seenSet = new HashSet<(int, int)>();
            string mp = Path.Combine(dir, "memory.json");
            if (File.Exists(mp))
            {
                string mtext = File.ReadAllText(mp);
                var s = Memory(AIMemRules.Js.Parse(mtext), File.GetLastWriteTimeUtc(mp));
                s.FindsKept = AIRareFinds.HasArrays(mtext);   // B11 (design 2.2-c): memory.json has the finds' arrays
                ore = s.Tiles.Where(t => t.Mark == "ore").Select(t => (t.X, t.Y)).Distinct().Count(); water = s.Tiles.Where(t => t.Mark == "water").Select(t => (t.X, t.Y)).Distinct().Count();
                farm = s.Tiles.Where(t => t.Mark == "farm").Select(t => (t.X, t.Y)).Distinct().Count();
                stations = s.Things.Count(t => t.Object == "station"); chests = s.Things.Count(t => t.Object == "chest");
                finds = s.Finds.Count; noDmg = s.NoDamage.Count;
                feed.Snapshot(s);
            }
            // B11 (HEAD: H2 / H3 / H4 removed): travel-memory.json's exit records as the attach snapshot's part travel — each
            // exitKeys entry of the form g:x,y:D as the bridge's FileStore reads it, its outcome / steps / visits / seq
            string tp = Path.Combine(dir, "travel-memory.json");   // AITravel.FileName (AITravel is not in the core tests)
            if (File.Exists(tp))
            {
                var td = AIMemRules.Js.Parse(File.ReadAllText(tp));
                var keys = Arr(td, "exitKeys"); var outs = Arr(td, "exitOutcomes"); var steps = Arr(td, "exitSteps"); var vis = Arr(td, "exitVisits"); var sq = Arr(td, "exitSeq");
                var xy = Arr(td, "xy"); var walk = Arr(td, "walk");
                var s = new AIMemSnapshot { Part = "travel", Utc = new DateTimeOffset(File.GetLastWriteTimeUtc(tp)).ToUnixTimeSeconds(), CellSize = 1 };
                for (int i = 0; i < keys.Count; i++)
                {
                    if (!(keys[i] is string k) || !System.Text.RegularExpressions.Regex.IsMatch(k, @"^g:-?\d+,-?\d+:[EWNS]$")) continue;
                    var x = new AIMemSnapshot.ExitSnap { Key = k, Outcome = i < outs.Count ? Str(outs[i]) ?? "" : "", Steps = i < steps.Count ? (int)L(steps[i]) : 0, Visits = i < vis.Count ? (int)L(vis[i]) : 0, Seq = i < sq.Count ? (int)L(sq[i]) : 0 };
                    s.Exits.Add(x); s.ExitSeq = Math.Max(s.ExitSeq, x.Seq);
                }
                for (int i = 0; i < walk.Count && i * 2 + 1 < xy.Count; i++)
                {
                    int cx = (int)L(xy[i * 2]), cy = (int)L(xy[i * 2 + 1]);
                    s.Seen.Add(cx); s.Seen.Add(cy);
                    seenSet.Add((cx, cy));
                }
                exits = s.Exits.Count;
                feed.Snapshot(s);
            }
            string ap = Path.Combine(dir, AvoidStore.FileName);
            if (File.Exists(ap) && AvoidStore.TryRead(File.ReadAllText(ap), out var zs))
            {
                var s = new AIMemSnapshot { Part = "avoid", Utc = new DateTimeOffset(File.GetLastWriteTimeUtc(ap)).ToUnixTimeSeconds() };
                foreach (var z in zs) s.Zones.Add(new AIMemSnapshot.Zone { At = z.At, X = z.X, Y = z.Y, HasTile = AIPlaces.Parse(z.At, out var pr, out _) && pr.HasTile, R = z.R, Why = z.Why, Set = z.SetUnix });
                zones = s.Zones.Count; zoneAt[m] = zs;
                feed.Snapshot(s);
            }
            string kp = Path.Combine(dir, "known.json");
            if (File.Exists(kp)) grants = Known(feed, AIMemRules.Js.Parse(File.ReadAllText(kp)));
            want[m] = (evs, ore, water, farm, stations, chests, zones, grants, finds, noDmg, exits, seenSet);
        }
        var chat = new List<string>();
        var lineOf = new Dictionary<string, string>();   // B11: an utterance's first file line (line_json)
        string cp = Path.Combine(worldDir, AIChatFile.FileName);
        int audWant = 0;
        if (File.Exists(cp))
        {
            var wf = new AIMemFeed(w, null);
            var attached = new HashSet<string>(want.Keys);
            // B13 fix (the live W9 path): MEMDB_REPLAY_LIVE=<json> {"lines": {"<line id>": {"<member>": "held" | "off"}}} — the
            // game's state of each member when each line was written (a member not named: in the world, not held); the audience is
            // then the live one (AIChatReplay.ClockRuns, what AIExperience.ChatExtra gives the mod), not the time line rule
            Func<string, string, (bool inWorld, bool held)?> liveState = null;
            string lp = Environment.GetEnvironmentVariable("MEMDB_REPLAY_LIVE");
            if (!string.IsNullOrEmpty(lp) && File.Exists(lp))
            {
                var ld = Get(AIMemRules.Js.Parse(File.ReadAllText(lp)), "lines") as Dictionary<string, object> ?? new Dictionary<string, object>();
                liveState = (lid, m) => { string st = lid != null && ld.TryGetValue(lid, out var o) ? Str(Get(o, m)) : null; return (st != "off", st == "held"); };
                Console.WriteLine($"REPLAY: chat audience by the live path (W9 ClockRuns) from {lp}");
            }
            foreach (var line in File.ReadLines(cp))
            {
                // the line as the bridge reads it, its audience by the time line rule (Core/AIChatReplay.cs, shared with the attach
                // snapshot's talk part); line_json = the file's line as read
                var u = AIChatReplay.FromFileLine(line, attached.Contains, m => lines.TryGetValue(m, out var tl) ? tl : null, out var live, liveState);
                if (u == null) continue;
                string id = u.UtteranceId;
                if (!lineOf.ContainsKey(id)) audWant += live.Count;   // a line of an id already written adds no row (B11 E1: the same id twice)
                wf.Utter(u);
                chat.Add(id);
                if (!lineOf.ContainsKey(id)) lineOf[id] = line;
            }
        }
        bool flushed = w.Flush(120000);
        double ms = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"REPLAY {world}: {members.Count} members, flushed={flushed} in {ms:F0} ms ({w.StatusLine()})");
        w.Stop(5000);
        int bad = flushed && w.Rejected == 0 ? 0 : 1;
        using (var r = AISqlite.Open(db, create: false, readOnly: true))
        {
            foreach (var kv in want)
            {
                string m = kv.Key; var x = kv.Value;
                var got = r.Rows("SELECT session_id, source_event_id FROM events WHERE member_id = ? AND source = 'exp' ORDER BY event_id", m).Select(z => (z[0], long.Parse(z[1], CultureInfo.InvariantCulture))).ToList();
                bool order = got.SequenceEqual(x.ev);
                long Cnt(string sql) => r.ScalarLong(sql, -1, m);
                long ore = Cnt("SELECT COUNT(*) FROM tile_marks WHERE member_id = ? AND mark = 'ore'"), water = Cnt("SELECT COUNT(*) FROM tile_marks WHERE member_id = ? AND mark = 'water'"), farm = Cnt("SELECT COUNT(*) FROM tile_marks WHERE member_id = ? AND mark = 'farm'");
                long st = Cnt("SELECT COUNT(*) FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE o.member_id = ? AND e.kind = 'station' AND o.via = 'attach_snapshot'");
                long ch = Cnt("SELECT COUNT(DISTINCT o.entity_id) FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE o.member_id = ? AND e.kind = 'chest' AND o.via = 'attach_snapshot'");   // B11: an opened chest may have two looks
                // a zone of the file is in force in the database: its newest zone event (an exp one replayed from events.jsonl, or
                // the snapshot's) is an avoid_set of the same radius
                long zn = 0;
                foreach (var z in zoneAt.TryGetValue(m, out var zl) ? zl : new List<AvoidZone>())
                    if (r.ScalarLong(@"SELECT COUNT(*) FROM (SELECT e.kind, json_extract(e.payload_json, '$.r') AS rr FROM event_entities ee JOIN events e ON e.event_id = ee.event_id JOIN entities en ON en.entity_id = ee.entity_id
WHERE ee.role = 'zone' AND e.member_id = ? AND en.kind = 'avoid_zone' AND en.source_id = ? ORDER BY e.event_id DESC LIMIT 1) WHERE kind = 'avoid_set' AND rr = ?", -1, m, z.At, z.R) == 1) zn++;
                long znSnap = Cnt("SELECT COUNT(*) FROM events WHERE member_id = ? AND source = 'mem' AND kind = 'avoid_set'");
                long gr = Cnt("SELECT COUNT(*) FROM knowledge_grants WHERE member_id = ?");
                long snaps = Cnt("SELECT COUNT(*) FROM events WHERE member_id = ? AND kind = 'state_snapshot'");
                // B11: the finds now (a presence the newest look of each find node), the no-damage events, the exits of the travel snapshot
                long fd = Cnt(@"SELECT COUNT(*) FROM (SELECT o.aspect FROM observations o JOIN entities e ON e.entity_id = o.entity_id AND e.kind = 'find' WHERE o.member_id = ?1
  AND o.observation_id = (SELECT MAX(p.observation_id) FROM observations p WHERE p.member_id = ?1 AND p.entity_id = o.entity_id)) WHERE aspect = 'presence'");
                long nd = Cnt("SELECT COUNT(*) FROM events WHERE member_id = ? AND kind = 'no_damage'");
                long ex = Cnt("SELECT COALESCE((SELECT json_array_length(payload_json, '$.exits') FROM events WHERE member_id = ? AND kind = 'state_snapshot' AND json_extract(payload_json, '$.part') = 'travel' ORDER BY event_id DESC LIMIT 1), 0)");
                var dbSeen = new HashSet<(int, int)>(r.Rows("SELECT cx, cy FROM spatial_cells WHERE member_id = ? AND coord_sys = 'world' AND cell_size = 1 AND state = 'seen'", m).Select(z => (int.Parse(z[0], CultureInfo.InvariantCulture), int.Parse(z[1], CultureInfo.InvariantCulture))));
                long visited1 = Cnt("SELECT COUNT(*) FROM spatial_cells WHERE member_id = ? AND cell_size = 1 AND state = 'visited'");
                bool seenOk = dbSeen.SetEquals(x.seen) && visited1 == 0;
                bool ok = order && ore == x.ore && water == x.water && farm == x.farm && st == x.stations && ch == x.chests && zn == x.zones && gr == x.grants && fd == x.finds && nd == x.noDmg && ex == x.exits && seenOk;
                if (!ok) bad++;
                Console.WriteLine($"  {m}: exp events {got.Count}/{x.ev.Count} in the file's order={order}; snapshot {snaps} event(s): ore {ore}/{x.ore}, water {water}/{x.water}, farm {farm}/{x.farm}, stations {st}/{x.stations}, chests {ch}/{x.chests}, zones in force {zn}/{x.zones} (the snapshot set {znSnap}); grants {gr}/{x.grants}; finds {fd}/{x.finds}, no-damage {nd}/{x.noDmg}, exits {ex}/{x.exits}, seen {dbSeen.Count}/{x.seen.Count} (visited1={visited1}) {(ok ? "OK" : "DIFFERENT")}");
            }
            var utt = r.Rows("SELECT utterance_id FROM utterances ORDER BY committed_sequence").Select(z => z[0]).ToList();
            long aud = r.ScalarLong("SELECT COUNT(*) FROM utterance_audience", -1);
            // B11 (schema 5): each utterance's line_json is its file line byte for byte
            int ljBad = 0;
            foreach (var z in r.Rows("SELECT utterance_id, line_json FROM utterances")) if (!lineOf.TryGetValue(z[0], out var fl) || fl != z[1]) ljBad++;
            bool cok = utt.SequenceEqual(chat.Distinct()) && aud == audWant && ljBad == 0;
            if (!cok) bad++;
            Console.WriteLine($"  chat.jsonl: utterances {utt.Count}/{chat.Count} lines in the file's order={utt.SequenceEqual(chat.Distinct())}; audience rows {aud}/{audWant} (replayed members whose play then agrees with their time line); line_json = the file line {utt.Count - ljBad}/{utt.Count} {(cok ? "OK" : "DIFFERENT")}");
            foreach (var t in new[] { "events", "event_entities", "event_places", "tile_marks", "observations", "observation_items", "entity_links", "knowledge_grants", "utterances", "utterance_audience", "entities" })
                Console.Write($"{(t == "events" ? "  rows:" : ",")} {t} {r.ScalarLong("SELECT COUNT(*) FROM " + t, -1)}");
            Console.WriteLine();
        }
        Console.WriteLine(bad == 0 ? "REPLAY OK" : $"REPLAY DIFFERENT ({bad})");
        return bad;
    }

    // ------------------------------------------------------------------ the time line rule (memderive.mjs heardRow, D2)

    // A member's time line as the bridge's FileStore keeps it (memstore.mjs MemIndex.add, timeline()): its events.jsonl lines
    // that parse with a numeric id, the first of an id only, the join-end ones left out (session_end; an order closed by the
    // join's end: d.trigger session_end or d.now 접속끝 — FileStore's default), t = +t || 0, play = +play || 0, an old meal
    // line (eat with d.play0 in (0, play]) late; then those with t > 0 and not late, in t order (stable: the file's order on a tie).
    // the member's event files as MemIndex.refresh reads them: events-*.jsonl sorted by name (ordinal: JS sort), then events.jsonl
    internal static List<string> EventFiles(string dir) => AIChatReplay.EventFiles(dir);
    internal static List<(double t, double play)> TimeLine(string eventsPath) => TimeLine(new List<string> { eventsPath });
    internal static List<(double t, double play)> TimeLine(List<string> eventFiles) => AIChatReplay.TimeLine(eventFiles);
    // (B11 review 중요-1: the rule lives in Core/AIChatReplay.cs, shared with the attach snapshot talk part)
    internal static bool HeardPresent(List<(double t, double play)> tl, double t, double? pm) => AIChatReplay.HeardPresent(tl, t, pm);

    // memory.json (AIMemory.Data, the JSON JsonUtility writes) -> the attach snapshot's memory part, as AIMemSql.MemorySnapshot
    // makes it from the memories that loaded it
    internal static AIMemSnapshot Memory(object d, DateTime mtime)
    {
        var s = new AIMemSnapshot { Part = "memory", Utc = new DateTimeOffset(mtime).ToUnixTimeSeconds() };
        var xy = Arr(d, "oreXY"); var id = Arr(d, "oreId"); var ts = Arr(d, "oreTs"); var sn = Arr(d, "oreSeen");
        var ores = new Dictionary<(int, int), AIMemSnapshot.Tile>();
        for (int i = 0; i < id.Count && 2 * i + 1 < xy.Count && i < ts.Count && i < sn.Count; i++)
            ores[((int)L(xy[2 * i]), (int)L(xy[2 * i + 1]))] = new AIMemSnapshot.Tile { Mark = "ore", X = (int)L(xy[2 * i]), Y = (int)L(xy[2 * i + 1]), What = Name(L(id[i])), WhatId = (int)L(id[i]), Tileset = (int)L(ts[i]), Seen = L(sn[i]) };
        s.Tiles.AddRange(ores.Values);
        xy = Arr(d, "waterXY"); sn = Arr(d, "waterSeen");
        var water = new Dictionary<(int, int), long>();
        for (int i = 0; 2 * i + 1 < xy.Count; i++) water[((int)L(xy[2 * i]), (int)L(xy[2 * i + 1]))] = i < sn.Count ? L(sn[i]) : 0;
        foreach (var kv in water) s.Tiles.Add(new AIMemSnapshot.Tile { Mark = "water", X = kv.Key.Item1, Y = kv.Key.Item2, Seen = kv.Value });
        xy = Arr(d, "farmXY"); sn = Arr(d, "farmSince");
        for (int i = 0; 2 * i + 1 < xy.Count; i++) s.Tiles.Add(new AIMemSnapshot.Tile { Mark = "farm", X = (int)L(xy[2 * i]), Y = (int)L(xy[2 * i + 1]), Seen = i < sn.Count ? L(sn[i]) : 0 });
        var stations = new Dictionary<(int, int), AIMemSnapshot.Thing>();
        id = Arr(d, "stationId"); xy = Arr(d, "stationXY"); sn = Arr(d, "stationSeen"); var pl = Arr(d, "stationPlaced");
        for (int i = 0; i < id.Count && 2 * i + 1 < xy.Count && i < sn.Count; i++)
            stations[((int)L(xy[2 * i]), (int)L(xy[2 * i + 1]))] = new AIMemSnapshot.Thing { Object = "station", KindName = Name(L(id[i])), KindId = (int)L(id[i]), X = (int)L(xy[2 * i]), Y = (int)L(xy[2 * i + 1]), Seen = L(sn[i]), Placed = i < pl.Count && L(pl[i]) != 0 };
        var seen = new HashSet<(int, int, int)>();
        foreach (var t in stations.Values) if (seen.Add((t.X, t.Y, t.KindId))) s.Things.Add(t);
        id = Arr(d, "potId"); xy = Arr(d, "potXY"); sn = Arr(d, "potSeen");
        for (int i = 0; i < id.Count && 2 * i + 1 < xy.Count; i++)
            if (seen.Add(((int)L(xy[2 * i]), (int)L(xy[2 * i + 1]), (int)L(id[i]))))
                s.Things.Add(new AIMemSnapshot.Thing { Object = "station", KindName = Name(L(id[i])), KindId = (int)L(id[i]), X = (int)L(xy[2 * i]), Y = (int)L(xy[2 * i + 1]), Seen = i < sn.Count ? L(sn[i]) : 0 });
            else   // B11: seen at the later of the two (as AIMemSql.MemorySnapshot and the bridge's memSpatial)
                foreach (var t in s.Things) if (t.Object == "station" && t.X == (int)L(xy[2 * i]) && t.Y == (int)L(xy[2 * i + 1]) && t.KindId == (int)L(id[i]) && i < sn.Count && L(sn[i]) > t.Seen) t.Seen = L(sn[i]);
        id = Arr(d, "chestId"); xy = Arr(d, "chestXY"); sn = Arr(d, "chestSeen"); pl = Arr(d, "chestPlaced"); var op = Arr(d, "chestOpened"); var slots = Arr(d, "chestSlots"); var items = Arr(d, "chestItems");
        var list = new List<AIMemSnapshot.Thing>(); var byTile = new Dictionary<(int, int), AIMemSnapshot.Thing>();
        for (int i = 0; i < id.Count && 2 * i + 1 < xy.Count; i++)
        {
            var c = new AIMemSnapshot.Thing { Object = "chest", KindName = Name(L(id[i])), KindId = (int)L(id[i]), X = (int)L(xy[2 * i]), Y = (int)L(xy[2 * i + 1]), Seen = i < sn.Count ? L(sn[i]) : 0,
                Placed = i < pl.Count && L(pl[i]) != 0, Opened = i < op.Count ? L(op[i]) : 0 };
            if (2 * i + 1 < slots.Count) { c.Slots = (int)L(slots[2 * i]); c.Free = (int)L(slots[2 * i + 1]); }
            list.Add(c); byTile[(c.X, c.Y)] = c;   // AIBase.Import: the last of a tile stands
        }
        var contents = new Dictionary<AIMemSnapshot.Thing, SortedDictionary<int, int>>();
        for (int i = 0; i + 2 < items.Count; i += 3)
        {
            int ci = (int)L(items[i]); if (ci < 0 || ci >= list.Count) continue;
            if (!contents.TryGetValue(list[ci], out var bag)) contents[list[ci]] = bag = new SortedDictionary<int, int>();
            bag[(int)L(items[i + 1])] = (int)L(items[i + 2]);
        }
        foreach (var c in byTile.Values)
        {
            if (c.Opened > 0 && contents.TryGetValue(c, out var bag)) foreach (var kv in bag) { c.Items.Add(new KeyValuePair<string, int>(Name(kv.Key), kv.Value)); c.ItemIds.Add(kv.Key); }
            s.Things.Add(c);
        }
        // B11 (design 2.2, 3.2; HEAD decision 2): the rare finds as AIRareFindBook.Import reads them (an entry short of any of
        // findId / findXY / findFirst / findSeen left out, no size 1x1; the last of a place stands), the no-damage records as
        // AIMemory.Load reads them (the last of an (id, tile) stands), the seen / visited cells
        id = Arr(d, "findId"); xy = Arr(d, "findXY"); var wh = Arr(d, "findWH"); var ff = Arr(d, "findFirst"); var fs = Arr(d, "findSeen");
        var finds = new Dictionary<(int, int, int), AIMemSnapshot.FindSnap>();
        var order = new List<(int, int, int)>();
        for (int i = 0; i < id.Count && 2 * i + 1 < xy.Count && i < ff.Count && i < fs.Count; i++)
        {
            int k = (int)L(id[i]), x = (int)L(xy[2 * i]), y = (int)L(xy[2 * i + 1]);
            bool size = 2 * i + 1 < wh.Count;
            var f = new AIMemSnapshot.FindSnap { KindName = Name(k), KindId = k, X = x, Y = y, W = size ? Math.Max(1, (int)L(wh[2 * i])) : 1, H = size ? Math.Max(1, (int)L(wh[2 * i + 1])) : 1, First = L(ff[i]), Seen = L(fs[i]) };
            if (!finds.ContainsKey((k, x, y))) order.Add((k, x, y));
            finds[(k, x, y)] = f;
        }
        foreach (var k in order) if (finds[k].KindName != null && finds[k].KindId > 0) s.Finds.Add(finds[k]);
        id = Arr(d, "noDmgId"); xy = Arr(d, "noDmgXY"); sn = Arr(d, "noDmgSeen");
        var nd = new Dictionary<(int, int, int), long>(); var ndOrder = new List<(int, int, int)>();
        for (int i = 0; i < id.Count && 2 * i + 1 < xy.Count && i < sn.Count; i++)
        {
            var k = ((int)L(id[i]), (int)L(xy[2 * i]), (int)L(xy[2 * i + 1]));
            if (!nd.ContainsKey(k)) ndOrder.Add(k);
            nd[k] = L(sn[i]);
        }
        foreach (var k in ndOrder) if (k.Item1 > 0) s.NoDamage.Add(new AIMemSnapshot.NoDamageSnap { KindName = Name(k.Item1), KindId = k.Item1, X = k.Item2, Y = k.Item3, Seen = nd[k] });
        return s;
    }

    // known.json -> grants at their own times (seen / held kinds; tiles as tile_kind; drops as drop_pair)
    private static int Known(AIMemFeed f, object k)
    {
        int n = 0;
        void Kinds(string type, string ids, string ats)
        {
            var id = Arr(k, ids); var at = Arr(k, ats);
            foreach (var g in Enumerable.Range(0, id.Count).GroupBy(i => i < at.Count ? L(at[i]) : 0).OrderBy(g => g.Key))
            {
                var names = new List<string>(); var nums = new List<int>();
                foreach (int i in g) { names.Add(Name(L(id[i]))); nums.Add((int)L(id[i])); }
                f.Known(type, names, nums, g.Key); n += names.Count;
            }
        }
        Kinds("seen", "seenId", "seenAt"); Kinds("held", "heldId", "heldAt"); Kinds("fought", "foughtId", "foughtAt");
        void StrKeys(string type, string targetKind, string keys, string ats)
        {
            var ks = Arr(k, keys); var at = Arr(k, ats);
            foreach (var g in Enumerable.Range(0, ks.Count).GroupBy(i => i < at.Count ? L(at[i]) : 0).OrderBy(g => g.Key))
            {
                var l = g.Select(i => ks[i] as string).Where(x => !string.IsNullOrEmpty(x)).ToList();
                if (l.Count > 0) { f.Known(type, l, null, g.Key, targetKind); n += l.Count; }
            }
        }
        StrKeys("tile", "tile_kind", "tiles", "tilesAt");
        StrKeys("pattern", "creature_pattern", "patterns", "patternsAt");
        StrKeys("variant", "creature_variant", "variants", "variantsAt");
        var ds = Arr(k, "dropSrc"); var di = Arr(k, "dropItem");
        var drops = Enumerable.Range(0, Math.Min(ds.Count, di.Count)).Select(i => L(ds[i]).ToString(CultureInfo.InvariantCulture) + ":" + L(di[i]).ToString(CultureInfo.InvariantCulture)).Distinct().ToList();
        if (drops.Count > 0) { f.Known("drop", drops, null, L(Get(k, "updated")), "drop_pair"); n += drops.Count; }
        return n;
    }
}
