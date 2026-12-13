// S0 실기 중단판 2차 수정 (S0-중단판분석.md 2차 수정): each check failed on the code before it (f092aacd) and passes now.
//  - a state field longer than 32 KB was cut there and the replay answered the cut text (verify could not see it, the
//    game's window answered the same cut text): a split field must replay as its whole text, at every revision
//  - the shapes compose to the text AIWText.Of writes (dictionary rows by key, set elements with their counts, list
//    items by index, object fields by name)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

public static class SceneSplitTests
{
    public static void Run()
    {
        SplitJournal();
        Shapes();
        TruncatedMark();
    }

    static AIJournal.Line L(string agent, long rev, bool reset, IEnumerable<KeyValuePair<string, string>> ch)
    {
        var l = new AIJournal.Line { Kind = "state", Agent = agent, Rev = rev, Reset = reset };
        l.Changes.AddRange(ch);
        return l;
    }

    // the text AIWText.Of writes for Dictionary<string, (int x, int y)>: [[key, {"Item1":x,"Item2":y}], …] by key
    static string DictText(SortedDictionary<string, (int x, int y)> d)
    {
        var sb = new StringBuilder("[");
        bool first = true;
        foreach (var kv in d)
        {
            if (!first) sb.Append(','); first = false;
            sb.Append('[').Append(AISceneJson.Str(kv.Key)).Append(",{\"Item1\":").Append(kv.Value.x).Append(",\"Item2\":").Append(kv.Value.y).Append("}]");
        }
        return sb.Append(']').ToString();
    }

    static IEnumerable<KeyValuePair<string, string>> Entries(string key, SortedDictionary<string, (int x, int y)> d)
    {
        yield return new KeyValuePair<string, string>(key, AIWStateParts.Dict);
        foreach (var kv in d)
            yield return new KeyValuePair<string, string>(AIWStateParts.EntryKey(key, AISceneJson.Str(kv.Key)), "{\"Item1\":" + kv.Value.x + ",\"Item2\":" + kv.Value.y + "}");
    }

    // the 32 KB cut: AIBrain.State._offerTiles (121 of 169 scenes in the live run)
    static void SplitJournal()
    {
        const string key = "s:AIBrain.State._offerTiles";
        var d = new SortedDictionary<string, (int x, int y)>(StringComparer.Ordinal);
        for (int i = 0; i < 2500; i++) d["tile:" + i.ToString("D5")] = (i, -i);
        string whole1 = DictText(d);
        var first = L("ai1", 1, true, Entries(key, d)).ToJson();
        // revision 2: one entry changed, one gone, one new (only those go into the line)
        d["tile:00007"] = (70, 70); d.Remove("tile:00008"); d["tile:99999"] = (9, 9);
        string whole2 = DictText(d);
        var second = L("ai1", 2, false, new[]
        {
            new KeyValuePair<string, string>(AIWStateParts.EntryKey(key, AISceneJson.Str("tile:00007")), "{\"Item1\":70,\"Item2\":70}"),
            new KeyValuePair<string, string>(AIWStateParts.EntryKey(key, AISceneJson.Str("tile:00008")), null),
            new KeyValuePair<string, string>(AIWStateParts.EntryKey(key, AISceneJson.Str("tile:99999")), "{\"Item1\":9,\"Item2\":9}"),
        }).ToJson();
        var play = AIScenePlay.Read(new[] { first, second });
        var state = play.Journals.StateOf("ai1");
        string prefix = key + "|";
        string Compose(long rev) => AIWStateParts.Compose(state.At(key, rev), state.EntriesAt(rev, prefix)
            .Select(kv => new KeyValuePair<string, string>(kv.Key.Substring(prefix.Length), kv.Value)).ToList());
        var at1 = Compose(1);
        var at2 = Compose(2);
        Program.Check(play.Errors.Count == 0 && state.KnownAt(1) && whole1.Length > AIWStateParts.BigText && at1 == whole1,
            $"SCENE-SPLIT: a state field longer than 32 KB reassembles as its whole text from its entries ({whole1.Length} chars; got {(at1 == null ? "null" : at1.Length + " chars" + (at1.Length <= 4 ? " '" + at1 + "'" : ""))})");
        Program.Check(state.KnownAt(2) && at2 == whole2 && at1 != at2, "SCENE-SPLIT: each revision uses its own entries (changed, removed, added entry)");
        Program.Check(state.EntriesAt(2, prefix).Count == 2500, "SCENE-SPLIT: the journal finds a split field's entries by its field (2500 at revision 2)");
    }

    static List<KeyValuePair<string, string>> E(params (string k, string v)[] e) => e.Select(x => new KeyValuePair<string, string>(x.k, x.v)).ToList();

    static void Shapes()
    {
        Program.Check(AIWStateParts.Compose(AIWStateParts.Dict, E(("\"b\"", "2"), ("\"a\"", "1"))) == "[[\"a\",1],[\"b\",2]]", "SCENE-SPLIT shape #d: rows in ordinal key order");
        Program.Check(AIWStateParts.Compose(AIWStateParts.Dict, E(("1.5", "\"y\""), (AIWStateParts.DupEntry("1.5", 2), "\"x\""))) == "[[1.5,\"x\"],[1.5,\"y\"]]", "SCENE-SPLIT shape #d: two keys with the same text both come back (by value)");
        Program.Check(AIWStateParts.Compose(AIWStateParts.Set, E(("[2,1]", "1"), ("[1,1]", "2"))) == "[[1,1],[1,1],[2,1]]", "SCENE-SPLIT shape #s: elements in ordinal order, each as many times as counted");
        Program.Check(AIWStateParts.Compose(AIWStateParts.List, E(("#10", "\"k\""), ("#2", "\"c\""), ("#0", "\"a\""), ("#1", "\"b\""))) == "[\"a\",\"b\",\"c\",\"k\"]", "SCENE-SPLIT shape #l: items by index number (#10 after #2)");
        Program.Check(AIWStateParts.Compose(AIWStateParts.Obj, E(("zeta", "1"), ("Alpha", "[]"))) == "{\"Alpha\":[],\"zeta\":1}", "SCENE-SPLIT shape #o: fields by ordinal name");
        Program.Check(AIWStateParts.IsMarker("#d") && !AIWStateParts.IsMarker("\"#d\"") && !AIWStateParts.IsMarker("[]"), "SCENE-SPLIT: a marker is never a whole field text");
    }

    static void TruncatedMark()
    {
        var src = Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIWState.cs"));
        Program.Check(src.Contains("AIWText.StateParts(f.S[i], entries, out b.SMarker[i], out b.STrunc[i])")
            && src.Contains("if (b.STrunc[i]) { d.Marks.Add(\"truncated(\" + a.Key + \")\"); Interlocked.Increment(ref Truncated); }"),
            "SCENE-SPLIT: the writer marks and counts a field cut at the hard cap");
    }
}
