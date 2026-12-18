// Collection cache, world changes, journal gaps, hash integrity and bounded history.
using System;
using System.Collections.Generic;
using System.Reflection;

public static class SceneFixTests
{
    public static void Run()
    {
        TextCache();
        WorldChanges();
        JournalGap();
        StateRevUncovered();
        JournalHash();
        History();
        Stats();
        StatsReachLog();
    }

    // S0 formal run: the play's SCENE-STATS was only in the play file, never in the Player.log — the writer's messages
    // were pumped by the brain loop, which no longer runs once the last AI has left (Close does not wait there). The
    // mod's per-frame Update pumps them now.
    static void StatsReachLog()
    {
        string src = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlayerSpikeMod.cs"));
        int at = src.IndexOf("public void Update()", StringComparison.Ordinal);
        int body = at < 0 ? -1 : src.IndexOf("foreach (var a in AIAgent.All)", at, StringComparison.Ordinal);
        Program.Check(at >= 0 && body > at && src.IndexOf("AISceneLog.Pump()", at, StringComparison.Ordinal) is int p && p > at && p < body,
            "SCENE-FIX formal run: the mod's Update pumps the scene writer's messages before the agents' loop (SCENE-STATS reaches the Player.log after the last AI left)");
    }

    // The writer's clock starts with the play. Every observation contributes independently.
    static void Stats()
    {
        var st = new AISceneStats();
        st.Busy(10);                  // the writer worked before this play (an earlier play's tail, the mod's start)
        st.StartPlay();               // the play file opens
        st.Observation(0.3); st.Observation(0.5);
        st.HooksAllMs = 12.5;
        string l = st.Line();
        Program.Check(l.Contains("writerBusy=0.00% (0 ms of "), "SCENE-FIX N4: writerBusy counts from the play's start (StartPlay), not the busy time before it: " + Between(l, "writerBusy=", " gcMB"));
        Program.Check(l.Contains("obsRecMs(n p50/p95/max)=2 0.500/0.500/0.500") && l.Contains("hooksAllMs=12.5 ("),
            "SCENE-FIX N4: SCENE-STATS keeps every observation and the play's hook time");
    }

    static string Between(string s, string a, string b)
    {
        int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return "";
        int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal);
        return j < 0 ? s.Substring(i) : s.Substring(i, j - i);
    }

    static AIJournal.Line L(string kind, string agent, long rev, bool reset, params (string k, string v)[] ch)
    {
        var l = new AIJournal.Line { Kind = kind, Agent = agent, Rev = rev, Reset = reset };
        foreach (var c in ch) l.Changes.Add(new KeyValuePair<string, string>(c.k, c.v));
        return l;
    }

    // F3: a hole invalidates subsequent revisions until the writer resynchronizes.
    static void JournalGap()
    {
        var js = new AIJournals();
        js.Apply(L("state", "ai1", 1, true, ("s:A.State.x", "\"a\"")));
        js.Apply(L("state", "ai1", 2, false, ("s:A.State.x", "\"b\"")));
        // revision 3 (x = "z") was lost
        js.Apply(L("state", "ai1", 4, false, ("s:A.State.y", "1")));
        js.Apply(L("mem", "ai1", 1, true, ("AIMemory.State._seen|[1,1]", "1")));
        js.Apply(L("mem", "ai1", 3, false, ("AIMemory.State._seen|[2,2]", "1")));   // 2 lost
        js.Apply(L("tile", "", 1, true, ("0,0", "1.2")));
        js.Apply(L("tile", "", 3, false, ("0,0", "5.5")));                          // 2 lost
        var state = js.StateOf("ai1");
        var mem = js.MemOf("ai1");
        Program.Check(state.GapFrom == 3 && mem.GapFrom == 2 && js.Tiles.GapFrom == 2
            && !state.KnownAt(4) && !mem.KnownAt(3) && !js.Tiles.KnownAt(3)
            && !state.HashAt(4, out _) && !mem.HashAt(3, out _) && !js.Tiles.HashAt(3, out _),
            "SCENE-FIX F3: after a lost revision all three journals report missing coverage and hashes");
        Program.Check(state.KnownAt(2) && state.At("s:A.State.x", 2) == "\"b\"" && mem.KnownAt(1)
            && mem.At("AIMemory.State._seen|[1,1]", 1) == "1" && js.Tiles.KnownAt(1) && js.Tiles.At("0,0", 1) == "1.2",
            "SCENE-FIX F3: the revisions before the lost line still answer");
        js.Apply(L("state", "ai1", 5, true, ("s:A.State.x", "\"r\"")));
        js.Apply(L("mem", "ai1", 4, true, ("AIMemory.State._seen|[2,2]", "1")));
        js.Apply(L("tile", "", 4, true, ("0,0", "1.3")));
        Program.Check(state.KnownAt(5) && state.At("s:A.State.x", 5) == "\"r\"" && !state.KnownAt(4) && state.KnownAt(2)
            && mem.KnownAt(4) && mem.At("AIMemory.State._seen|[1,1]", 4) == null && !mem.KnownAt(3)
            && js.Tiles.KnownAt(4) && js.Tiles.At("0,0", 4) == "1.3" && !js.Tiles.KnownAt(3),
            "SCENE-FIX F3: a reset restores each journal without filling earlier holes");
        var fresh = new AIJournals();
        fresh.Apply(L("mem", "ai9", 7, false, ("k|1", "1")));
        Program.Check(!fresh.MemOf("ai9").KnownAt(7), "SCENE-FIX F3: a journal that did not start with a reset knows nothing (its earlier entries are not there)");
    }

    // F4: state coverage and field defaults are stored independently.
    static void StateRevUncovered()
    {
        var js = new AIJournals();
        js.SDef.Apply(0, "s:A.State.x", "0");
        js.Apply(L("state", "ai1", 1, true, ("s:A.State.y", "2")));
        var state = js.StateOf("ai1");
        Program.Check(!state.KnownAt(6) && !state.HashAt(6, out _), "SCENE-FIX F4: defaults cannot extend the recorded range");
        Program.Check(state.KnownAt(1) && state.At("s:A.State.x", 1) == null && js.SDef.Current("s:A.State.x") == "0" && state.At("s:A.State.y", 1) == "2",
            "SCENE-FIX F4: a covered revision contains changed fields and keeps defaults separately");
        Program.Check(!js.State.ContainsKey("ai2"), "SCENE-FIX F4: a missing agent has no state journal");
    }

    // F9: the game's journal (changes applied as they happen, revision closed later) and the file's (lines) hash the same
    static void JournalHash()
    {
        var game = new AIJournal();
        game.Reset(1); game.Apply(1, "a|1", "1"); game.Apply(1, "b|1", "x");
        game.Apply(2, "a|1", "2"); game.Apply(2, "c|1", "c"); game.Apply(2, "c|1", null);
        game.Apply(3, "b|1", "y");
        var lines = new[]
        {
            L("mem", "ai1", 1, true, ("a|1", "1"), ("b|1", "x")).ToJson(),
            L("mem", "ai1", 2, false, ("a|1", "2"), ("c|1", null)).ToJson(),
            L("mem", "ai1", 3, false, ("b|1", "y")).ToJson(),
        };
        var play = AIScenePlay.Read(lines);
        var file = play.Journals.MemOf("ai1");
        bool same = true;
        for (long r = 1; r <= 3; r++) same &= game.HashAt(r, out var g) && file.HashAt(r, out var f) && g == f;
        Program.Check(play.Errors.Count == 0 && same && game.ContentHash == file.ContentHash && game.ContentHash != 0,
            "SCENE-FIX F9: the game's journal and the one read from the file have the same hash at every revision");
        lines[1] = L("mem", "ai1", 2, false, ("a|1", "3"), ("c|1", null)).ToJson();
        var changed = AIScenePlay.Read(lines).Journals.MemOf("ai1");
        Program.Check(game.HashAt(2, out var h2) && changed.HashAt(2, out var wrong) && h2 != wrong
            && AIJournal.Hash(game.EntriesAt(2)) != AIJournal.Hash(changed.EntriesAt(2)),
            "SCENE-FIX F9: changing one memory entry changes both the revision hash and the completeness hash");
        var w = new AIWorldRecord { MemRev = 2 };
        w.Hashes["mem"] = AIJournal.HashText(h2);
        var sb = new System.Text.StringBuilder(); w.WriteJson(sb);
        var back = AIWorldRecord.FromJson((Dictionary<string, object>)AISceneJson.Parse(sb.ToString()));
        Program.Check(file.HashAt(back.MemRev, out var actual) && back.Hashes["mem"] == AIJournal.HashText(actual),
            "SCENE-FIX F9: the serialized hash matches the file at the recorded revision");
    }

    // F6: the live journals keep only the history an open window can ask for
    static void History()
    {
        var j = new AIJournal { KeepRevs = 8 };
        j.Reset(1);
        for (long r = 1; r <= 2000; r++) { j.Apply(r, "ore|1", "seen " + r); if (r % 3 == 0) j.Apply(r, "k" + (r % 50), "v" + r); }
        Program.Check(j.HistoryEntries < 50 * 4 + 20 && j.At("ore|1", 1995) == "seen 1995" && j.At("ore|1", 1993) == "seen 1993" && j.KnownAt(1992) && !j.KnownAt(1990),
            $"SCENE-FIX F6: a key changing every revision keeps a bounded history ({j.HistoryEntries} entries for 2,000 revisions); the kept revisions answer, older ones are not known");
        Program.Check(j.HashAt(1999, out _) && !j.HashAt(100, out _), "SCENE-FIX F6: the hash history is bounded the same way");
        var all = new AIJournal();
        for (long r = 1; r <= 100; r++) all.Apply(r, "a", "v" + r);
        Program.Check(all.At("a", 1) == "v1" && all.KnownAt(1), "SCENE-FIX F6: the replay (KeepRevs 0) keeps everything");
    }

    static int Version(object c)
    {
        var f = c.GetType().GetField("_version", BindingFlags.Instance | BindingFlags.NonPublic) ?? c.GetType().GetField("version", BindingFlags.Instance | BindingFlags.NonPublic);
        return f == null ? -999 : (int)f.GetValue(c);
    }

    // M1: S._wantedNow = new List<ObjectID>(wanted) every build — a copy-constructed list starts at version 0 whatever it holds
    static void TextCache()
    {
        var a = new List<int> { 1, 2, 3 };
        var first = new List<int>(a);
        var second = new List<int>(new List<int> { 9 });
        Program.Check(Version(first) == Version(second) && Version(first) != -999,
            $"SCENE-FIX M1 runtime: two copy-constructed lists with different contents have the same version ({Version(first)} {Version(second)}) — the counter alone cannot tell them apart");
        var cache = new AIWTextCache<string>();
        cache.Put("ai1", first, Version(first), "[1,2,3]");
        bool stale = cache.TryGet("ai1", second, Version(second), out var t);
        Program.Check(!stale, $"SCENE-FIX M1: a new collection in the field is written again, not the old text{(stale ? " (got " + t + ")" : "")}");
        Program.Check(cache.TryGet("ai1", first, Version(first), out t) && t == "[1,2,3]", "SCENE-FIX M1: the same unchanged collection keeps its text (no enumeration)");
        first.Add(4);
        Program.Check(!cache.TryGet("ai1", first, Version(first), out _), "SCENE-FIX M1: the same collection changed (its version moved) is written again");
        first[0] = 7;   // an indexer write moves the version too
        cache.Put("ai1", first, Version(first), "x");
        first[0] = 8;
        Program.Check(!cache.TryGet("ai1", first, Version(first), out _) && !cache.TryGet("ai2", first, Version(first), out _),
            "SCENE-FIX M1: an element overwritten is a change; another agent has its own entry");
    }

    static void WorldChanges()
    {
        string log = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AISceneLog.cs"));
        Program.Check(log.Contains("if (_lastWorld != wid)") && log.Contains("if (_lastWorld != null) { AIWState.ResetAll(); AIWTiles.Reset(); }")
            && log.Contains("if (_mirrorWorld != world) { _mirror = new AIJournalMirror();") && log.Contains("_mirrorWorld = world; _calcOrder.Clear();"),
            "SCENE-FIX F5: a new world resets the live journals, writer mirror and calculation order");
        Program.Check(log.Contains("if (_file != null) CloseFile(\"world changed\");") && log.Contains("for (int n = 2; File.Exists(path); n++)")
            && log.Contains("FileMode.CreateNew") && log.Contains("Retain();"),
            "SCENE-FIX F5: reopening in the same second creates a distinct file and checks retention");
    }
}
