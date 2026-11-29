// Scene replay S0 code review fixes (S0-코드검수.md): each silent fault gets a check that failed on the reviewed code
// and passes now (M1 text cache, F5 scene ids, F3/F4 journal gaps, F9 journal hashes, F2 uncovered choices, F6 history).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

public static class SceneFixTests
{
    public static void Run()
    {
        TextCache();
        SceneIds();
        JournalGap();
        StateRevUncovered();
        JournalHash();
        History();
        Uncovered();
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

    // re-check N4 / S-h: the play's numbers — the writer's busy time over the play's own length (not since the mod
    // loaded), every observation's recording cost and a sent decision's with its cancelled observations, the hooks
    // of the whole play, one count for calc-missing whatever the calculation id
    static void Stats()
    {
        var st = new AISceneStats();
        st.Busy(10);                  // the writer worked before this play (an earlier play's tail, the mod's start)
        st.StartPlay();               // the play file opens
        st.Observation(0.3); st.Observation(0.5);   // a cancelled preparation's observation, then the sent one's
        st.PrepAll(0.9);
        st.HooksAllMs = 12.5;
        st.Mark(new[] { "calc-missing(c1)", "calc-missing(c2)", "prose(2)" });
        string l = st.Line();
        Program.Check(l.Contains("writerBusy=0.00% (0 ms of "), "SCENE-FIX N4: writerBusy counts from the play's start (StartPlay), not the busy time before it: " + Between(l, "writerBusy=", " gcMB"));
        Program.Check(l.Contains("obsRecMs(n p50/p95/max)=2 ") && l.Contains("prepAllMs(p50/p95/max)=0.900/0.900/0.900") && l.Contains("hooksAllMs=12.5 ("),
            "SCENE-FIX N4: every observation's recording cost (obsRecMs), a sent decision's with its cancelled ones (prepAllMs) and the play's hooks (hooksAllMs) are in SCENE-STATS");
        Program.Check(l.Contains("calc-missing=2") && !l.Contains("calc-missing(c1)"), "SCENE-FIX S-h: calc-missing counts as one mark, not one per calculation id");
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

    // F3: a lost journal line (the writer's queue was full) — the scenes after it must not replay an older value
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
        var w = new AIWorldRecord { StateRev = 4, MemRev = 3, TileRev = 3, TileRevEnd = 3, X0 = -1, Y0 = -1, X1 = 1, Y1 = 1 };
        var rw = new AIReplayWorld(w, js, "ai1");
        string x = rw.Get("s:A.State.x"), seen = rw.Get("mem:AIMemory.State._seen|[1,1]"), tile = rw.Get("tile:0,0");
        Program.Check(x == null && seen == null && tile == null && rw.Missing.Count == 3,
            $"SCENE-FIX F3: after a lost line the state, memory and tile journals answer missing, not an older value (got {x ?? "missing"} / {seen ?? "missing"} / {tile ?? "missing"})");
        var ok = new AIReplayWorld(new AIWorldRecord { StateRev = 2, MemRev = 1, TileRev = 1, TileRevEnd = 1 }, js, "ai1");
        Program.Check(ok.Get("s:A.State.x") == "\"b\"" && ok.Get("mem:AIMemory.State._seen|[1,1]") == "1" && ok.Get("tile:0,0") == "1.2",
            "SCENE-FIX F3: the revisions before the lost line still answer");
        var s = new AIScene { Agent = "ai1", W = w };
        var marks = new List<string>(); AISceneRebuild.JournalMarks(s, js, marks);
        Program.Check(marks.Contains("journal-gap(state)") && marks.Contains("journal-gap(mem)") && marks.Contains("journal-gap(tile)"),
            "SCENE-FIX F3: the scene is marked journal-gap(state / mem / tile): " + string.Join(" ", marks));
        js.Apply(L("state", "ai1", 5, true, ("s:A.State.x", "\"r\"")));   // the game's resync after a drop: a reset line
        var after = new AIReplayWorld(new AIWorldRecord { StateRev = 5 }, js, "ai1");
        Program.Check(after.Get("s:A.State.x") == "\"r\"", "SCENE-FIX F3: the reset line after a drop makes the journal known again");
        var fresh = new AIJournals();
        fresh.Apply(L("mem", "ai9", 7, false, ("k|1", "1")));
        Program.Check(!fresh.MemOf("ai9").KnownAt(7), "SCENE-FIX F3: a journal that did not start with a reset knows nothing (its earlier entries are not there)");
    }

    // F4: the state journal does not cover the scene's revision — not the field's default
    static void StateRevUncovered()
    {
        var js = new AIJournals();
        js.SDef.Apply(0, "s:A.State.x", "0");
        js.Apply(L("state", "ai1", 1, true, ("s:A.State.y", "2")));
        var rw = new AIReplayWorld(new AIWorldRecord { StateRev = 6 }, js, "ai1");   // the file has nothing past revision 1
        string v = rw.Get("s:A.State.x");
        Program.Check(v == null && rw.Missing.Contains("s:A.State.x"), $"SCENE-FIX F4: a state revision the journal does not cover is missing, not the default (got {v ?? "missing"})");
        var at1 = new AIReplayWorld(new AIWorldRecord { StateRev = 1 }, js, "ai1");
        Program.Check(at1.Get("s:A.State.x") == "0" && at1.Get("s:A.State.y") == "2", "SCENE-FIX F4: at a covered revision a field not there has its default");
        var none = new AIReplayWorld(new AIWorldRecord { StateRev = 1 }, js, "ai2");
        Program.Check(none.Get("s:A.State.x") == null, "SCENE-FIX F4: an agent without a state journal in the file answers missing");
    }

    // F9: the game's journal (changes applied as they happen, revision closed later) and the file's (lines) hash the same
    static void JournalHash()
    {
        var game = new AIJournal();
        game.Reset(1); game.Apply(1, "a|1", "1"); game.Apply(1, "b|1", "x");
        game.Apply(2, "a|1", "2"); game.Apply(2, "c|1", "c"); game.Apply(2, "c|1", null);
        game.Apply(3, "b|1", "y");
        var file = new AIJournal();
        L("mem", "ai1", 1, true, ("a|1", "1"), ("b|1", "x")).ApplyTo(file);
        L("mem", "ai1", 2, false, ("a|1", "2"), ("c|1", null)).ApplyTo(file);
        L("mem", "ai1", 3, false, ("b|1", "y")).ApplyTo(file);
        bool same = true;
        for (long r = 1; r <= 3; r++) { game.HashAt(r, out var g); file.HashAt(r, out var f); same &= g == f; }
        Program.Check(same && game.ContentHash == file.ContentHash && game.ContentHash != 0, "SCENE-FIX F9: the game's journal and the one read from the file have the same hash at every revision");
        var js = new AIJournals();
        js.Mem["ai1"] = file;
        game.HashAt(2, out var h2);
        var s = new AIScene { Agent = "ai1", W = new AIWorldRecord { MemRev = 2 } };
        s.W.Hashes["mem"] = AIJournal.HashText(h2);
        var m = new List<string>(); AISceneRebuild.JournalMarks(s, js, m);
        s.W.Hashes["mem"] = "0000000000000001";
        var bad = new List<string>(); AISceneRebuild.JournalMarks(s, js, bad);
        Program.Check(m.Count == 0 && bad.Contains("wjournal(mem)"), "SCENE-FIX F9: a scene whose W.hash differs from the file's journal is marked wjournal(mem)");
        var sb = new System.Text.StringBuilder(); s.W.WriteJson(sb);
        Program.Check(AIWorldRecord.FromJson((Dictionary<string, object>)AISceneJson.Parse(sb.ToString())).Hashes["mem"] == "0000000000000001", "SCENE-FIX F9: W.hash round-trips");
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

    // F2: the close-fight assembly puts words before the continue text — a variant cannot change it; not "unchanged"
    static void Uncovered()
    {
        var w = new AIWorldRecord();
        var kv = new Dictionary<string, string>
        {
            [AIWorldKeys.Common.Prefetch] = "0", [AIWorldKeys.Common.TimeObs] = AIW.Text(100.4f), [AIWorldKeys.Common.SkillOn] = "1", [AIWorldKeys.Common.SkillRun] = "17",
            [AIWorldKeys.Common.SkillKey] = "goto:5,-2", [AIWorldKeys.Common.SkillName] = "걷기", [AIWorldKeys.Common.SkillTag] = "explore:동", [AIWorldKeys.Common.SkillStart] = AIW.Text(100f),
            [AIWorldKeys.Common.SkillProgress] = "3/8칸", [AIWorldKeys.Common.SkillTravelWaitExit] = "0", [AIWorldKeys.Common.SkillTravelHalted] = "0", [AIWorldKeys.Common.SkillStep] = "0",
            [AIWorldKeys.Common.SkillStill] = "0", [AIWorldKeys.Common.MotionAtBoundary] = "0", [AIWorldKeys.Common.MotionMid] = "", [AIWorldKeys.Common.DoorStepNote] = "",
            [AIWorldKeys.Common.RunKey] = "goto:5,-2", [AIWorldKeys.Common.RunProgress] = "0", [AIWorldKeys.Common.GoalReal] = "1", [AIWorldKeys.Common.ReplanPending] = "0",
            [AIWorldKeys.Common.BuildFails] = "0", [AIWorldKeys.Common.BuildFailWhy] = "", [AIWorldKeys.Common.WaitSeconds] = AIW.Text(2f),
        };
        foreach (var p in kv) w.Obs[p.Key] = p.Value;
        var s = new AIScene { Id = "ai2-1-x", Agent = "ai2", Name = "ai2", Model = "celeris-1", LegacyInput = "목표: 탐험", W = w };
        s.Wired.Add("common");
        var call = new AIGenCall { Fn = AIGen.CommonContinue };
        call.Out.AddRange(AIGen.Outputs(AIGen.CommonContinue, new AIReplayWorld(w), new Dictionary<string, string>(), AIRenderOptions.Default, out _));
        s.Gen.Add(call);
        var o = call.Out[0];
        // AICandidateAssembler: the goal side's continue becomes "싸움을 끊고 목표 계속하기 — {keep.desc} …"
        string sent = "싸움을 끊고 목표 계속하기 — " + o.Desc + " 적은 뒤에 남음.";
        s.Sent.Add(new AIScene.SentChoice { Value = AIRequestText.Value(0), Kind = o.Kind, Key = o.Key });
        s.LegacyValues.Add(AIRequestText.Value(0)); s.LegacyDescs.Add(sent);
        s.Body = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, s.LegacyValues, s.LegacyDescs); s.Seal();
        var same = AISceneRebuild.Run(s);
        var v = AISceneRebuild.Run(s, AIRenderOptions.Parse("no-continue-cost", null));
        Program.Check(same.Ok && v.Uncovered.Count == 1 && v.Marks.Contains("uncovered(" + AIGen.CommonContinue + ")") && v.Exclude == "uncovered" && v.Covered == 0,
            $"SCENE-FIX F2: a continue sent under the close-fight words is uncovered (marked, left out of a variant run) instead of unchanged (uncovered {v.Uncovered.Count}, exclude [{v.Exclude}])");
        Program.Check(s.Marks().Contains("pre-wire(combat)") && !s.Marks().Contains("pre-wire(common)"), "SCENE-FIX F8: a scene marks the areas its code had not wired (pre-wire), not the wired ones");
        var back = AISceneReader.Read(s.ToJson(), out _);
        Program.Check(back.Wired.SequenceEqual(new[] { "common" }) && back.ToJson() == s.ToJson(), "SCENE-FIX F8: hdr.wired and hdr.game round-trip");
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

    // F5: the request number starts again at 1 in a world entered again; the play part of the id must be new
    static void SceneIds()
    {
        var ids = new AISceneIds();
        var t0 = new DateTime(2026, 11, 9, 20, 0, 0);
        ids.Before("w1", t0);
        string a1 = ids.Id("ai1", 1);
        ids.SetLast("ai1", a1);
        ids.Before("w1", t0.AddSeconds(5));
        Program.Check(ids.Id("ai1", 2).EndsWith(ids.Session, StringComparison.Ordinal) && ids.Session == a1.Substring("ai1-1-".Length) && ids.Last("ai1") == a1,
            "SCENE-FIX F5: within a play the play part stays and the last scene id is kept");
        ids.EndPlay();                     // leaving the world (Close)
        // re-check N1: events between the end of a play and the first scene of the next one point at no scene
        Program.Check(ids.Last("ai1") == "", "SCENE-FIX N1: after EndPlay, before the next play's first scene, no last scene id (events do not point into the play that ended)");
        ids.Before("w1", t0);              // the same world again, even within the same second
        string b1 = ids.Id("ai1", 1);
        Program.Check(b1 != a1 && ids.Last("ai1") == "", $"SCENE-FIX F5: the same world entered again gives new ids (request 1 again: {a1} → {b1}) and no last scene id from the play before");
        ids.SetLast("ai1", b1);
        ids.Before("w2", t0);
        Program.Check(ids.Id("ai1", 1) != b1 && ids.Id("ai1", 1) != a1 && ids.Last("ai1") == "", "SCENE-FIX F5: another world is a new play too");
    }
}
