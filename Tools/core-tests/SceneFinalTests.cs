// S0 final review (S0-최종검수.md) fixes:
//  F1  a first read's provider time (the game's calculation the read stands for, e.g. the dig-in Progress() path search
//      behind skill.progress) is not the recording's: it leaves readMs and the sums built on it (prepAllMs, prepTotalMs,
//      the scenes-off windowMs) and is shown alone (liveCalcMs).
//  F2  an agent's whole capture (a reset) is warmed up over the frames before it (AIWState.Warm): S / plain M fields
//      into the last-copy cache, each hooked M field frozen whole with its hooks noted from then on (PostNotes, applied
//      after the copy), the view's tiles into the tile journal; until done the capture is left out (noCapture(warm)).
//      The copy-then-notes rule is checked here on a journal: a copy taken at any moment after the notes began, followed
//      by every note since, is the field as it is at the capture.
//  S1, S2, S3, S4, S6 small fixes (sources).
// The game side is Unity code: these read its sources where the Core parts cannot run it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class SceneFinalTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string Src(string name) => File.ReadAllText(Path.Combine(Scripts, name));

    public static void Run()
    {
        LiveCalc();
        WarmRule();
        WarmSources();
        Small();
    }

    // ---- F1
    static void LiveCalc()
    {
        var st = new AISceneStats();
        st.Window(1, 2, 10);
        string line = st.Line();
        Program.Check(line.Contains(" windowMs(p50/p95/max)=3.000/3.000/3.000") && line.Contains(" liveCalcMs(p50/p95/max)=10.000/10.000/10.000"),
            "SCENE-FINAL F1: the providers' own time is shown alone (liveCalcMs), not in the window's cost (windowMs = snapshot + reads)");
        var off = new AISceneOffStats();
        off.Add(1, 2, 10);
        string ol = off.Line("t");
        Program.Check(ol.Contains("windowMs(p50/p95/max)=3.000/3.000/3.000") && ol.Contains("liveCalcMs(p50/p95/max)=10.000/10.000/10.000"),
            "SCENE-FINAL F1: the scenes-off line's windowMs leaves the providers' time out (liveCalcMs apart): " + ol);

        string w = Src("AILiveWorld.cs");
        int get = w.IndexOf("public string Get(string key)", StringComparison.Ordinal);
        int getEnd = get < 0 ? -1 : w.IndexOf("public void RecordCall(", get, StringComparison.Ordinal);
        string body = get < 0 || getEnd < 0 ? "" : w.Substring(get, getEnd - get);
        Program.Check(body.Contains("string lv = LiveTimed(key);") && body.Contains("v = LiveTimed(key);") && body.Contains("Live(key, sample: true)")
                && !System.Text.RegularExpressions.Regex.IsMatch(body.Replace("Live(key, sample: true)", ""), @"[^d]Live\(key\)"),
            "SCENE-FINAL F1: the first read and pin.off reads are timed apart (LiveTimed); the pin-diff sample stays the recording's (Live, sample)");
        Program.Check(w.Contains("public double ReadMs => Ms(Math.Max(0, _readTicks - _liveTicks));") && w.Contains("st.Window(SnapMs + (Capture?.Ms ?? 0), ReadMs, LiveCalcMs);"),
            "SCENE-FINAL F1: ReadMs is the window's reads without the providers' time; the stats get both");
        string log = Src("AISceneLog.cs");
        Program.Check(log.Contains("_offStats.Add(window.SnapMs, window.ReadMs, window.LiveCalcMs)") && log.Contains("_stats.PrepAll(obs + (window?.ReadMs ?? 0) + mainMs)")
                && !log.Contains("LiveCalcMs + mainMs") && !log.Contains("LiveCalcMs) + mainMs"),
            "SCENE-FINAL F1: prepAllMs, prepTotalMs and the scenes-off windowMs are made of ReadMs (without the providers' time)");
    }

    // ---- F2: the copy-then-notes rule
    static void WarmRule()
    {
        var rnd = new Random(7);
        int bad = 0, badWithout = 0, runs = 300;
        for (int run = 0; run < runs; run++)
        {
            // a hooked field (a set of cells / a map of tile → value) changing over 12 frames; the hooks note every change
            // with its absolute value (null: removed), as AIWState.Note does
            var live = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < 20; i++) live["k" + i] = "v0";
            int copyAt = rnd.Next(0, 10), captureAt = copyAt + rnd.Next(1, 3);
            Dictionary<string, string> copy = null;
            var notes = new List<KeyValuePair<string, string>>();
            for (int frame = 0; frame <= captureAt; frame++)
            {
                if (frame == copyAt) copy = new Dictionary<string, string>(live, StringComparer.Ordinal);   // the warm-up's whole copy (notes begin now)
                if (frame == captureAt) break;
                for (int c = 0; c < rnd.Next(0, 6); c++)
                {
                    string k = "k" + rnd.Next(0, 30);
                    string v = rnd.Next(0, 4) == 0 ? null : "v" + rnd.Next(0, 5);
                    if (v == null) live.Remove(k); else live[k] = v;
                    if (frame >= copyAt) notes.Add(new KeyValuePair<string, string>(k, v));
                }
            }
            string Rebuilt(bool withNotes)
            {
                // AIWState.Process: a reset, the field's entries from the copy (Diff), then the post notes in order (Set)
                var j = new AIJournal();
                j.Reset(1);
                foreach (var kv in copy) j.Apply(1, "f|" + kv.Key, kv.Value);
                if (withNotes) foreach (var n in notes) j.Apply(1, "f|" + n.Key, n.Value);
                return AIJournal.HashText(j.ContentHash);
            }
            var truth = new AIJournal();
            truth.Reset(1);
            foreach (var kv in live) truth.Apply(1, "f|" + kv.Key, kv.Value);
            string want = AIJournal.HashText(truth.ContentHash);
            if (Rebuilt(true) != want) bad++;
            if (Rebuilt(false) != want) badWithout++;
        }
        Program.Check(bad == 0, $"SCENE-FINAL F2: a warm-up copy followed by every note since it is the field at the capture ({runs} random runs, {bad} wrong)");
        Program.Check(badWithout > runs / 2, $"SCENE-FINAL F2: (the check bites) the copy alone is not the field at the capture in {badWithout} of {runs} runs");
    }

    static void WarmSources()
    {
        string st = Src("AIWState.cs");
        Program.Check(st.Contains("ReferenceEquals(warm.PreRef[i], v)") && st.Contains("f.M[i] = warm.PreWhole[i]; f.MKind[i] = 4;"),
            "SCENE-FINAL F2: a hooked field is sent from its warm-up copy only when its collection is still the same object (else frozen whole now)");
        Program.Check(st.Contains("foreach (var n in warm.PostNotes) if (warmUsed.Contains(n.Field)) f.PostNotes.Add(n);"),
            "SCENE-FINAL F2: only the notes of the fields sent from their warm-up copies follow them");
        int note = st.IndexOf("public static void Note(", StringComparison.Ordinal);
        string noteBody = note < 0 ? "" : st.Substring(note, Math.Min(1500, st.Length - note));
        Program.Check(noteBody.Contains("w.PreSynced[hi]") && noteBody.Contains("w.PostNotes.Add("),
            "SCENE-FINAL F2: while the agent is not synced, a hook notes a field the warm-up already froze whole (from that moment on)");
        int proc = st.IndexOf("public static Done Process(Frame f)", StringComparison.Ordinal);
        string procBody = proc < 0 ? "" : st.Substring(proc);
        int diffAt = procBody.IndexOf("Diff(b, a.Key, _tmp);", StringComparison.Ordinal);
        int postAt = procBody.IndexOf("if (f.Reset && f.PostNotes != null) foreach (var n in f.PostNotes) b.Set(n.Field, n.Key, n.Value);", StringComparison.Ordinal);
        int lineAt = procBody.IndexOf("d.MemLine = new AIJournal.Line", StringComparison.Ordinal);
        Program.Check(diffAt >= 0 && postAt > diffAt && lineAt > postAt,
            "SCENE-FINAL F2: the writer applies the post notes after the fields' copies and before the memory line is made");
        Program.Check(st.Contains("public const double WarmFrameMs = 1.5;") && st.Contains("while (_warmUsed + El() < WarmFrameMs);"),
            "SCENE-FINAL F2: the warm-up uses at most WarmFrameMs a frame (all agents together)");
        foreach (var reset in new[] { "public static void ResetAll()", "public static void Unsync(", "public static void Forget(", "static void TakeNeedReset(" })
        {
            int at = st.IndexOf(reset, StringComparison.Ordinal);
            string b = at < 0 ? "" : st.Substring(at, Math.Min(400, st.Length - at));
            Program.Check(b.Contains("Warm = null"), "SCENE-FINAL F2: " + reset.TrimEnd('(') + " drops a warm-up (its copies belong to the old state)");
        }
        string cap = Src("AIWCapture.cs");
        Program.Check(cap.Contains("bool warming = agent != null && !AIWState.Ready(agent);") && cap.Contains("c.Marks.Add(\"noCapture(warm)\")")
                && cap.Contains("if (agent != null && !warming)"),
            "SCENE-FINAL F2: until the warm-up is done a capture is left out and its scene says noCapture(warm)");
        string loop = Src("AIBrain.Loop.cs");
        Program.Check(loop.Contains("AIWState.Warm(AIAgent.Cur, server, player)"), "SCENE-FINAL F2: the brain tick runs the warm-up's slice");
        // nothing the warm-up does goes into a decision: it only reads (the S / M fields, the tiles) and fills the recording's caches
        int warm = st.IndexOf("public static void Warm(", StringComparison.Ordinal);
        int warmEnd = warm < 0 ? -1 : st.IndexOf("static readonly List<(int type, int set)> _warmLayers", warm, StringComparison.Ordinal);
        string warmBody = warm < 0 || warmEnd < 0 ? "" : st.Substring(warm, warmEnd - warm);
        Program.Check(warmBody.Length > 0 && !warmBody.Contains("S.") && !warmBody.Contains("_needCall") && !warmBody.Contains("Goal."),
            "SCENE-FINAL F2: the warm-up touches no brain state");
    }

    static void Small()
    {
        string obs = Src("AIObservation.cs"), cap = Src("AIWCapture.cs");
        Program.Check(obs.Contains("o.grid = _poolGrid ?? new List<(int2, int, int)>(1024)") && cap.Contains("AIObservation.ReleaseGrid(o);"),
            "SCENE-FINAL S3: the view grid's lists are used again (the capture gives them back)");
        string w = Src("AILiveWorld.cs"), ex = Src("AIBrain.Candidates.Explore.cs");
        Program.Check(w.Contains("Record.Marks.Add(\"missing(calc:\" + (kind ?? \"?\") + \")\")") && ex.Contains("UseCalc(st._frontierCalc?.Id, age, moved, \"explore.frontier\")"),
            "SCENE-FINAL S1: a frontier result in use with no calculation record marks its scene missing(calc:explore.frontier)");
        string log = Src("AISceneLog.cs");
        Program.Check(log.Contains("if (window.Capture == null) s.W.Marks.Add(\"noCapture\");"), "SCENE-FINAL S6: a scene with no wide capture says noCapture");
        string cands = Src("AIBrain.Candidates.cs"), loop = Src("AIBrain.Loop.cs");
        Program.Check(cands.Contains("var win = Window(server, player, prefetch);") && cands.Contains("win.Pre = pre;")
                && loop.Contains("var prose = AISceneLog.On ? new List<KeyValuePair<string, string>>() : null;"),
            "SCENE-FINAL S2: the pre-assembly list and the prose list are made only while scenes are recorded (the window is asked for as before)");
        string replay = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "decision-replay", "Program.cs"));
        Program.Check(replay.Contains("files cut short (scenes after the cut are not in the count)"), "SCENE-FINAL S4: verify names a play file cut short");
    }
}
