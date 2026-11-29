// Rebuilding a scene's request with this code (scene replay 설계 3판 3.1 round trip, 3.2 shadow, 6 verify / rebuild).
// 1. The recorded W answers through AIReplayWorld (the pinned values of that preparation).
// 2. Every recorded call of a moved function (C.gen) runs again: Gen + Render → its outputs; with the scene's own code
//    and the default options they must equal what the game function made (the shadow; per function and branch).
// 3. A sent choice that came from such a call (same kind and key, the call's text is the start of the sent text) gets
//    the new text plus the recorded rest (the part later code appended: a legacy tail until that code moves too);
//    a choice the new code no longer makes is dropped (the values are numbered again); one it newly makes is reported
//    as appeared (its place in the list belongs to the assembly, not moved yet).
// 4. The body = the Core request frame (AIRequestText) of the legacy input, values and texts.
// S0 code review:
//  F2  a sent choice whose kind and key a moved call made but whose text does not start with that call's text (later
//      code put words in front: the close-fight assembly's "싸움을 끊고 목표 계속하기 — …") is uncovered(fn): a variant
//      cannot change it, so the scene is marked and a variant run leaves it out instead of reporting it unchanged.
//  F3/F4/F9  with the play's journals: journal-gap(X) when a journal does not cover the scene's revision (lines lost),
//      wjournal(X) when the journal's hash there is not the hash the game had (W.hash); calc-missing(id) /
//      calc-inexact(kind) for a calculation record the scene used that is not in the file / not exact (F8).
using System;
using System.Collections.Generic;
using System.Globalization;

public sealed class AIRebuildResult
{
    public bool Ok;                  // the rebuilt body equals the sent body
    public string Why = "";          // "" when Ok; else body-hash / frame-version / gen(...) / differs@n
    public string Body = "";
    public int Calls, CallsSame, Covered, Tails;
    public readonly List<string> GenDiffs = new List<string>();     // "fn#i out j: <diff>"
    public readonly List<string> Appeared = new List<string>();     // "kind key" made now, not then (unplaced)
    public readonly List<string> Disappeared = new List<string>();  // "kind key" made then, not now (dropped)
    public readonly List<string> UnknownFns = new List<string>();
    public readonly List<string> Missing = new List<string>();      // keys the record has no value for
    public readonly List<string> Uncovered = new List<string>();    // F2: "fn kind key" sent from a moved call but not as its text
    public readonly List<string> Marks = new List<string>();        // F2/F3/F8/F9: uncovered(fn), journal-gap(X), wjournal(X), calc-…
    /// <summary>Why a variant run must leave this scene out ("" when it can use it): the first of uncovered, missing, journal marks.</summary>
    public string Exclude
    {
        get
        {
            if (UnknownFns.Count > 0) return "unknown-fn";
            if (Uncovered.Count > 0) return "uncovered";
            if (Missing.Count > 0) return "missing";
            foreach (var m in Marks) if (m.StartsWith("journal-gap", StringComparison.Ordinal) || m.StartsWith("wjournal", StringComparison.Ordinal) || m.StartsWith("calc-missing", StringComparison.Ordinal)) return m;
            return "";
        }
    }
    /// <summary>Per function and branch: (compared, mismatched).</summary>
    public readonly SortedDictionary<string, int[]> Branches = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
    public bool Renumbered;
}

public static class AISceneRebuild
{
    /// <summary>The journal marks of a scene against the play's journals (nothing without journals or a wide W).</summary>
    public static void JournalMarks(AIScene s, AIJournals journals, List<string> into)
    {
        var w = s.W;
        if (journals == null || w == null) return;
        void Check(string name, AIJournal j, long rev)
        {
            if (rev < 0) return;
            if (j == null || !j.KnownAt(rev)) { into.Add("journal-gap(" + name + ")"); return; }
            if (w.Hashes.TryGetValue(name, out var want) && want != "" && (!j.HashAt(rev, out var h) || AIJournal.HashText(h) != want)) into.Add("wjournal(" + name + ")");
        }
        journals.Mem.TryGetValue(s.Agent ?? "", out var mem);
        journals.State.TryGetValue(s.Agent ?? "", out var st);
        Check("mem", mem, w.MemRev);
        Check("state", st, w.StateRev);
        if (w.TileRev >= 0) { Check("tile", journals.Tiles, w.TileRev); Check("tileEnd", journals.Tiles, w.TileRevEnd); }
        foreach (var c in w.Calc)
        {
            if (!journals.Calcs.TryGetValue(c.Id, out var rec)) { into.Add("calc-missing(" + c.Id + ")"); continue; }
            if (rec.Args.TryGetValue("exact", out var ex) && ex == "0") { string mk = "calc-inexact(" + rec.Kind + ")"; if (!into.Contains(mk)) into.Add(mk); }
        }
    }

    public static AIRebuildResult Run(AIScene s, AIRenderOptions opt = null, IDictionary<string, string> set = null, AIJournals journals = null)
    {
        opt = opt ?? AIRenderOptions.Default;
        var r = new AIRebuildResult();
        if (!string.IsNullOrEmpty(s.BodySha) && AIScene.Sha256(s.Body) != s.BodySha) { r.Why = "body-hash"; return r; }
        if (s.Frame != AIRequestText.Version) { r.Why = "frame-version(" + s.Frame.ToString(CultureInfo.InvariantCulture) + ")"; return r; }
        if (s.LegacyValues.Count != s.LegacyDescs.Count) { r.Why = "legacy-choices"; return r; }
        var values = new List<string>(s.LegacyValues);
        var descs = new List<string>(s.LegacyDescs);
        var keep = new List<bool>();
        for (int i = 0; i < descs.Count; i++) keep.Add(true);
        JournalMarks(s, journals, r.Marks);

        if (s.Gen.Count > 0)
        {
            var world = new AIReplayWorld(s.W, journals, s.Agent);
            if (set != null) foreach (var kv in set) world.Set[kv.Key] = kv.Value;
            var news = new List<List<AIGenOut>>();
            for (int ci = 0; ci < s.Gen.Count; ci++)
            {
                var call = s.Gen[ci];
                r.Calls++;
                var now = AIGen.Outputs(call.Fn, world, call.Args, opt, out string branch);
                news.Add(now);
                if (now == null) { if (!r.UnknownFns.Contains(call.Fn)) r.UnknownFns.Add(call.Fn); continue; }
                string bk = call.Fn + "/" + branch;
                if (!r.Branches.TryGetValue(bk, out var cnt)) r.Branches[bk] = cnt = new int[2];
                cnt[0]++;
                bool same = now.Count == call.Out.Count;
                for (int j = 0; j < Math.Max(now.Count, call.Out.Count); j++)
                {
                    var a = j < call.Out.Count ? call.Out[j] : null;
                    var b = j < now.Count ? now[j] : null;
                    string d = a == null ? "appeared " + b.Kind + " " + b.Key : a.DiffWith(b);
                    if (d != "") { same = false; if (r.GenDiffs.Count < 20) r.GenDiffs.Add(call.Fn + "#" + ci.ToString(CultureInfo.InvariantCulture) + " out " + j.ToString(CultureInfo.InvariantCulture) + ": " + d); }
                }
                if (same) r.CallsSame++; else cnt[1]++;
                foreach (var b in now)
                    if (!call.Out.Exists(a => a.Kind == b.Kind && a.Key == b.Key)) r.Appeared.Add(b.Kind + " " + b.Key);
            }
            r.Missing.AddRange(world.Missing);

            // the sent choices that came from a moved call: the last call whose output text starts the sent text
            for (int i = 0; i < descs.Count; i++)
            {
                string kind = i < s.Sent.Count ? s.Sent[i].Kind : "", key = i < s.Sent.Count ? s.Sent[i].Key : "";
                int coveredBefore = r.Covered;
                for (int ci = s.Gen.Count - 1; ci >= 0; ci--)
                {
                    var call = s.Gen[ci];
                    var old = call.Out.FindLast(a => a.Kind == kind && a.Key == key && descs[i].StartsWith(a.Desc, StringComparison.Ordinal));
                    if (old == null) continue;
                    var now = news[ci];
                    if (now == null) break;   // unknown function: the sent text stays as recorded
                    string tail = descs[i].Substring(old.Desc.Length);
                    var nw = now.FindLast(b => b.Kind == kind && b.Key == key);
                    r.Covered++;
                    if (tail != "") r.Tails++;
                    if (nw == null) { keep[i] = false; r.Disappeared.Add(kind + " " + key); }
                    else descs[i] = nw.Desc + tail;
                    break;
                }
                if (r.Covered != coveredBefore) continue;
                // F2: a moved call made this kind and key, but the sent text is not its text with a tail: uncovered
                for (int ci = s.Gen.Count - 1; ci >= 0; ci--)
                {
                    if (!s.Gen[ci].Out.Exists(a => a.Kind == kind && a.Key == key)) continue;
                    r.Uncovered.Add(s.Gen[ci].Fn + " " + kind + " " + key);
                    string mk = "uncovered(" + s.Gen[ci].Fn + ")";
                    if (!r.Marks.Contains(mk)) r.Marks.Add(mk);
                    break;
                }
            }
        }
        if (keep.Contains(false))
        {
            var v2 = new List<string>(); var d2 = new List<string>();
            for (int i = 0; i < descs.Count; i++) if (keep[i]) { v2.Add(AIRequestText.Value(v2.Count)); d2.Add(descs[i]); }
            values = v2; descs = d2; r.Renumbered = true;
        }
        r.Body = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, values, descs);
        if (r.UnknownFns.Count > 0) { r.Why = "gen-unknown(" + string.Join(",", r.UnknownFns) + ")"; return r; }
        if (r.Body == s.Body) { r.Ok = true; return r; }
        r.Why = r.GenDiffs.Count > 0 ? "gen(" + r.GenDiffs[0] + ")" : "differs@" + AIScene.FirstDiff(r.Body, s.Body).ToString(CultureInfo.InvariantCulture);
        return r;
    }
}
