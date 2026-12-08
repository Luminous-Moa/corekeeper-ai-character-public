// Recording off (S0 user play, 기록 끄기; S0-사용자플레이분석.md): AIPlayers/scenes.off is the one switch. While off the
// recording (capture, freeze, texts, journals, writer, shadow, round trip) does not run; the replay structure (the read
// window with its value pinning, Core Gen / Render) stays on the normal path, so what the game sends and does is the same
// with recording on or off. The game side is Unity code; these checks read its sources (each use of the switch must be
// a recording-only one) and run the Core parts (the scenes-off stats line).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class SceneOffTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");

    // every place the game asks the switch, and what it guards (all recording-only); a new use needs a line here
    static readonly (string file, string mark, string why)[] Uses =
    {
        ("AIBrain.Preparation.cs", "AIObservation.Take(server, player, true, AISceneLog.On)", "the view grid: only AIWCapture reads it"),
        ("AIBrain.Preparation.cs", "if (AISceneLog.On) AISceneLog.ObservationCost(", "the recording's cost statistic"),
        ("AIBrain.Preparation.cs", "if (AISceneLog.On && obsMs > 5 && ++_slowLogged <= 20)", "the SCENE-SLOW log line"),
        ("AIBrain.Window.cs", "if (o != null && AISceneLog.On) w.Capture = AIWCapture.Take(", "the wide capture (freeze, tiles, journals)"),
        ("AIKnowledge.cs", "if (AISceneLog.On) AIWState.Note(", "a memory journal hook"),
        ("AIMemory.cs", "if (AISceneLog.On) AIWState.Note(", "a memory journal hook"),
        ("AITravel.cs", "if (AISceneLog.On) AIWState.Note(", "a memory journal hook"),
        ("AIPlayerSpikeMod.cs", "if (AISceneLog.On) AIWState.Prewarm();", "the capture's warm-up"),
        ("AIWState.cs", "if (!AISceneLog.On) return;", "a memory journal hook (Note)"),
        ("AILiveWorld.cs", "if (++_snapReads % 8 == 1 && AISceneLog.On)", "the pin-diff sample (a statistic; the pinned value is answered either way)"),
        ("AILiveWorld.cs", "if (!AISceneLog.On) return;   // recording off (scenes.off): the call goes only into a scene", "the moved functions' call record (C.gen)"),
        ("AIWCapture.cs", "if (!AISceneLog.On) return null;", "a calculation record"),
        ("AIWState.cs", "if (agent == null || !AISceneLog.On) return;", "the recording's warm-up (S0 final review F2)"),
        ("AIBrain.Candidates.cs", "if (AISceneLog.On)", "the pre-assembly list C.pre (S0 final review S2; the window is asked for either way)"),
        ("AIBrain.Loop.Cycle.cs", "var prose = AISceneLog.On ? new List<KeyValuePair<string, string>>() : null;", "the scene's prose list (S0 final review S2)"),
    };

    public static void Run()
    {
        Sources();
        Pinning();
        OffLine();
    }

    static void Sources()
    {
        var found = new List<(string file, string line)>();
        foreach (var path in Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories))
        {
            if (path.Replace('\\', '/').EndsWith("/AISceneLog.cs", StringComparison.Ordinal)) continue;   // the switch itself
            string name = Path.GetFileName(path);
            foreach (var l in File.ReadAllLines(path))
                if (l.Contains("AISceneLog.On")) found.Add((name, l.Trim()));
        }
        var unknown = found.Where(f => !Uses.Any(u => u.file == f.file && f.line.Contains(u.mark))).ToList();
        Program.Check(unknown.Count == 0, "SCENE-OFF: every use of the recording switch is a recording-only one"
            + (unknown.Count == 0 ? "" : " — not listed: " + string.Join(" | ", unknown.Select(u => u.file + ": " + u.line))));
        var unused = Uses.Where(u => !found.Any(f => f.file == u.file && f.line.Contains(u.mark))).ToList();
        Program.Check(unused.Count == 0, "SCENE-OFF: the listed uses are still in the code"
            + (unused.Count == 0 ? "" : " — gone: " + string.Join(" | ", unused.Select(u => u.file + ": " + u.mark))));
        // the observation's view grid is read by the capture only (so the grid flag does not change a decision)
        var gridReaders = new List<string>();
        foreach (var path in Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(path);
            if (name == "AIObservation.cs" || name == "AIWCapture.cs") continue;
            foreach (var l in File.ReadAllLines(path))
                if (Regex.IsMatch(l, @"\bo\.grid\b|\.gridLayers\b|observation\.grid\b|Observation\.grid\b")) gridReaders.Add(name + ": " + l.Trim());
        }
        Program.Check(gridReaders.Count == 0, "SCENE-OFF: the observation's view grid (made only while recording) is read by the capture only"
            + (gridReaders.Count == 0 ? "" : " — " + string.Join(" | ", gridReaders)));
        // the scene log's entry points return at once while off (nothing queued for the writer)
        string log = File.ReadAllText(Path.Combine(Scripts, "AISceneLog.cs"));
        foreach (var entry in new[] { "public static void Journal(", "public static void CaptureState(", "public static void Calc(", "public static void Event(", "public static void ObservationCost(" })
        {
            int at = log.IndexOf(entry, StringComparison.Ordinal);
            int brace = at < 0 ? -1 : log.IndexOf('{', at);
            string head = brace < 0 ? "" : log.Substring(brace, Math.Min(160, log.Length - brace));
            Program.Check(at >= 0 && head.Contains("if (_off"), "SCENE-OFF: AISceneLog." + entry.Substring(entry.IndexOf("void ", StringComparison.Ordinal) + 5).TrimEnd('(') + " returns while recording is off");
        }
        int cap = log.IndexOf("public static string Capture(", StringComparison.Ordinal);
        string capHead = cap < 0 ? "" : log.Substring(cap, Math.Min(1400, log.Length - cap));
        Program.Check(capHead.Contains("if (_off)") && capHead.Contains("_offStats.Add(window.SnapMs, window.ReadMs, window.LiveCalcMs)") && capHead.Contains("return \"\";"),
            "SCENE-OFF: the send's capture only counts the read window's cost while off (no scene)");
        Program.Check(log.Contains("File.Exists(Path.Combine(_root, \"scenes.off\"))") && Regex.Matches(log, "scenes\\.off\"").Count >= 2
            && !Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories).Where(p => !p.EndsWith("AISceneLog.cs", StringComparison.Ordinal))
                .Any(p => File.ReadAllText(p).Contains("scenes.off\"")),
            "SCENE-OFF: AIPlayers/scenes.off is the one switch (read only by AISceneLog)");
    }

    // the value pinning does not depend on recording: the window's observation snapshot and its pinned answers
    static void Pinning()
    {
        string lw = File.ReadAllText(Path.Combine(Scripts, "AILiveWorld.cs"));
        int obs = lw.IndexOf("public static AILiveWorld Observe(", StringComparison.Ordinal);
        int obsEnd = obs < 0 ? -1 : lw.IndexOf("\n    }", obs, StringComparison.Ordinal);
        string observe = obs < 0 || obsEnd < 0 ? "" : lw.Substring(obs, obsEnd - obs);
        Program.Check(observe.Contains("AIWorldKeys.All(AIWorldKeyKind.Snapshot)") && !observe.Contains("AISceneLog"),
            "SCENE-OFF: the window's snapshot keys are pinned at the observation whether or not recording is on");
        int get = lw.IndexOf("public string Get(string key)", StringComparison.Ordinal);
        int getEnd = get < 0 ? -1 : lw.IndexOf("finally { _readTicks", get, StringComparison.Ordinal);
        string g = get < 0 || getEnd < 0 ? "" : lw.Substring(get, getEnd - get);
        var onLines = g.Split('\n').Where(l => l.Contains("AISceneLog")).ToList();
        Program.Check(g.Contains("if (Record.Obs.TryGetValue(key, out var v))") && g.Contains("return v;") && g.Contains("_first[key] = v;")
            && onLines.Count == 1 && onLines[0].Contains("_snapReads % 8 == 1"),
            "SCENE-OFF: the window answers its pinned value (snapshot / first read) the same with recording off; only the pin-diff sample asks the switch");
        string win = File.ReadAllText(Path.Combine(Scripts, "AIBrain.Window.cs"));
        Program.Check(win.Contains("var w = AILiveWorld.Observe(server, player, prefetch, tObs);") && win.Contains("if (o != null && AISceneLog.On) w.Capture"),
            "SCENE-OFF: every preparation still observes its read window; only the wide capture needs recording on");
        // the game's common controls are built from the window in both cases (the Core Gen shadow runs in the writer only)
        string cands = Repo.Read(Path.Combine(Scripts, "AIBrain.Candidates.cs"));
        // (S0 final review S2: the one use of the switch makes the scene's pre-assembly list C.pre, which no choice reads)
        var candOn = cands.Split('\n').Select((l, i) => (l, i)).Where(x => x.l.Contains("AISceneLog.On")).ToList();
        var candLines = cands.Split('\n');
        bool onlyPre = candOn.Count == 1 && candOn[0].l.Trim() == "if (AISceneLog.On)"
            && candLines.Skip(candOn[0].i).Take(8).Any(l => l.Contains("win.Pre = pre;"))
            && candLines.Skip(Math.Max(0, candOn[0].i - 2)).Take(2).Any(l => l.Contains("var win = Window(server, player, prefetch);"));
        Program.Check(cands.Contains("var w = Window(server, player, prefetch);") && cands.Contains("ContinueFrom(w);") && onlyPre,
            "SCENE-OFF: the choices are built the same way with recording on or off (the switch makes only the scene's C.pre list)");
    }

    static void OffLine()
    {
        var s = new AISceneOffStats();
        s.Add(0.04, 0.01); s.Add(0.06, 0.02); s.Add(0.05, 0.0);
        string line = s.Line("leaving");
        Program.Check(line.StartsWith("SCENE-STATS scenes off (leaving) decisions=3 recording(freezes/queued)=0/0 windowMs(p50/p95/max)=", StringComparison.Ordinal)
            && line.Contains(" snapMs(p50/p95/max)=0.050/0.060/0.060") && line.Contains(" readMs(p50/p95/max)=0.010/0.020/0.020"),
            "SCENE-OFF: the scenes-off line says the decisions, that nothing was recorded, and the read window's cost: " + line);
        s.Freezes = 1;
        Program.Check(s.Line("x").Contains("recording(freezes/queued)=1/0"), "SCENE-OFF: a freeze while off shows in the line");
        s.Clear();
        Program.Check(s.Decisions == 0 && s.Line("x").Contains("decisions=0") && s.Line("x").Contains("windowMs(p50/p95/max)=-/-/-"), "SCENE-OFF: the line starts again after it is written");
    }
}
