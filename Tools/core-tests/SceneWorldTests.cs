// Preparation key kinds and values, calculation records and the install marker.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using K = AIWorldKeys.Common;

public static class SceneWorldTests
{
    public static void Run()
    {
        Window();
        LiveWindow();
        Calc();
        InstallMark();
    }

    static void Window()
    {
        Program.Check(K.All.Where(k => k != K.SkillProgress).All(k => AIWorldKeys.Kind(k) == AIWorldKeyKind.Snapshot) && AIWorldKeys.Kind("ecs.someChest") == AIWorldKeyKind.Ecs
            && AIWorldKeys.All(AIWorldKeyKind.Snapshot).SequenceEqual(K.All.Where(k => k != K.SkillProgress).OrderBy(x => x, StringComparer.Ordinal)),
            "SCENE window: the common keys are snapshot keys (pinned at the observation); an unknown key is an ECS read (first read)");
        // S0 user play: the running action's progress (a route search for a dig run) is read when first asked, not at the observation
        Program.Check(AIWorldKeys.Kind(K.SkillProgress) == AIWorldKeyKind.Ecs && !AIWorldKeys.All(AIWorldKeyKind.Snapshot).Contains(K.SkillProgress),
            "SCENE window: skill.progress is a first-read key (its Progress() runs only where a \"continue\" asks it)");
        var r = new AIWorldRecord { MemRev = 7 };
        r.Obs[K.SkillOn] = "1"; r.Obs[K.TimeObs] = AIW.Text(100.4f);
        r.Reads.Add(new KeyValuePair<string, string>("ecs.chest:3", "a"));
        r.Reads.Add(new KeyValuePair<string, string>("ecs.chest:3", "b"));
        r.Calc.Add(new AICalcRef { Id = "frontier-3", Age = 1.5f, Moved = 2.25f });
        var sb = new StringBuilder(); r.WriteJson(sb);
        var back = AIWorldRecord.FromJson((Dictionary<string, object>)AISceneJson.Parse(sb.ToString()));
        var sb2 = new StringBuilder(); back.WriteJson(sb2);
        Program.Check(sb.ToString() == sb2.ToString() && back.MemRev == 7 && back.Calc[0].Moved == 2.25f && back.Reads.Count == 2,
            "SCENE window: the W record (obs, reads, calc references, memRev) round-trips through scene JSON");
        Program.Check(back.Obs[K.SkillOn] == "1" && AIFmt.ParseRaw(back.Obs[K.TimeObs]) == 100.4f
            && back.Reads.SequenceEqual(r.Reads) && !back.Obs.ContainsKey("ecs.none"),
            "SCENE window: snapshot values, repeated reads in order and absent keys survive serialization");
    }

    // Compile the live read window with the game's tile journal and memory lookup. Only the engine and frame data are supplied here.
    static void LiveWindow()
    {
        var tiles = RoslynScene.Parse("AIWCapture.cs").DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "AIWTiles").ToFullString();
        string driver = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Unity.Entities;
using K = AIWorldKeys.Common;

public class AIAgent { }
public static class AIPlayerSpikeMod { public static void LogError(string message, Exception e) { } }
public class AITileReader
{
    public static int Reads;
    public AITileReader(World server) { }
    public IEnumerable<(int tileType, int tileset)> Layers(Unity.Mathematics.int2 pos)
    {
        yield return (5, ++Reads);
    }
}
public class AIWCapture
{
    public int X0, Y0, X1, Y1;
    public long TileRev, MemRev;
    public string Agent;
    public bool Ready;
    public bool WaitProcessed(int ms) => Ready;
    public string Obs(string key) => throw new NotSupportedException();
    public string StateText(string key) => throw new NotSupportedException();
    " + RoslynScene.Method("AIWCapture.cs", "AIWCapture", "TileKey", 2) + @"
}
" + tiles + @"
public static class AIWState
{
    " + RoslynScene.Field("AIWState.cs", "AIWState", "KeepRevs") + @"
    " + RoslynScene.Field("AIWState.cs", "AIWState", "_bg") + @"
    " + RoslynScene.Field("AIWState.cs", "AIWState", "_bgAgents") + @"
    sealed class BgAgent { " + RoslynScene.Field("AIWState.cs", "BgAgent", "Mem") + @" }
    " + RoslynScene.Method("AIWState.cs", "AIWState", "BgOf", 1) + @"
    " + RoslynScene.Method("AIWState.cs", "AIWState", "MemAt", 3) + @"

    public static void Run(Action<bool, string> check)
    {
        int run = 7, progress = 0, errors = 0;
        AILiveWorld.Provide(K.SkillRun, c => AIW.Text(run));
        AILiveWorld.Provide(K.SkillProgress, c => AIW.Text(++progress));
        AILiveWorld.Provide(""ecs.failed"", c => { errors++; throw new FormatException(); });
        var first = AILiveWorld.Observe(null, default, 10f);
        run = 8;
        check(progress == 0 && first.I(K.SkillRun) == 7 && first.Get(K.SkillProgress) == ""1""
            && first.Get(K.SkillProgress) == ""1"" && progress == 1 && first.Record.Reads.Count == 1,
            ""SCENE window: snapshot values and first reads stay pinned without a capture"");
        int caught = 0;
        for (int i = 0; i < 2; i++)
            try { first.Get(""ecs.failed""); } catch (InvalidOperationException e) when (e.InnerException is FormatException) { caught++; }
        check(errors == 1 && caught == 2 && first.Record.Marks.Contains(""read-fail(ecs.failed)""),
            ""SCENE window: a failing provider runs once and both reads report its error"");

        var w = AILiveWorld.Observe(null, default, 11f);
        AIWTiles.SetLayers(0, 0, new List<(int, int)> { (1, 2), (7, 2) }, 0, 2);
        long rev = AIWTiles.Close(out var original);
        var mem = BgOf(""ai1"").Mem;
        mem.Reset(1); mem.Apply(1, ""F|a"", ""old"");
        w.Capture = new AIWCapture { Agent = ""ai1"", MemRev = 1, TileRev = rev };
        run = 9;
        check(w.I(K.SkillRun) == 8 && w.Get(K.SkillProgress) == ""2"" && w.Get(K.SkillProgress) == ""2"" && progress == 2,
            ""SCENE window: the next preparation observes fresh values and pins them with a capture"");
        AIWTiles.Set(0, 0, ""1.2"");
        AIWTiles.Close(out var changed);
        check(original.Reset && !changed.Reset && w.Get(""tile:0,0"") == ""1.2,7.2"" && AIWTiles.Current(0, 0) == ""1.2""
            && w.Get(""tile:15,0"") == ""5.1"" && w.Get(""tile:15,0"") == ""5.1"" && AITileReader.Reads == 1,
            ""SCENE window: visible tiles use the observation revision and outside tiles are read once"");
        mem.Apply(2, ""F|a"", ""new"");
        check(w.Get(""mem:F|a"") == null, ""SCENE window: a pending writer cannot leak current memory"");
        w.Capture.Ready = true;
        check(w.Get(""mem:F|a"") == ""old"" && w.Get(""mem:F|absent"") == """",
            ""SCENE window: the completed observation distinguishes an earlier value from a missing entry"");
        w.Capture.Agent = ""ai2"";
        check(w.Get(""mem:F|a"") == null, ""SCENE window: another agent cannot use the first agent's journal"");
        AIWTiles.Reset();
        AIWTiles.Set(2, 2, ""4.1"");
        AIWTiles.Close(out var next);
        check(next.Reset && next.Changes.Count == 1 && AIWTiles.Current(0, 0) == null && AIWTiles.HashAt(rev) == """",
            ""SCENE window: a world reset forgets earlier values and hashes and starts with a full tile line"");
    }
}";
        var assembly = RoslynScene.Compile("ObservationWindow", RoslynScene.Parse("AILiveWorld.cs").ToFullString(), driver);
        assembly.GetType("AIWState").GetMethod("Run").Invoke(null, new object[] { (Action<bool, string>)Program.Check });
    }

    static void Calc()
    {
        var c = new AICalcRecord { Id = "frontier-ai2-3", Kind = "explore.frontier", Agent = "ai2", TStart = 55.5f, MemRev = 12 };
        c.World.MemRev = c.MemRev;
        c.Args["budget"] = "30000";
        c.World.Reads.Add(new KeyValuePair<string, string>("ecs.tile:4,5", "w"));
        string line = c.ToJson();
        var back = AICalcRecord.FromJson(line);
        Program.Check(back.ToJson() == line && back.MemRev == 12 && back.World.MemRev == 12 && back.SnapshotOf == "" && back.Args["budget"] == "30000" && back.World.Reads.Count == 1,
            "SCENE calc: a standalone calculation retains its memory revision, arguments and reads");
    }

    static void InstallMark()
    {
        string dir = Path.Combine(Path.GetTempPath(), "scene-mark-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        try
        {
            string scripts = Path.Combine(dir, "Scripts", "Scripts");
            Directory.CreateDirectory(Path.Combine(scripts, "Core"));
            File.WriteAllText(Path.Combine(scripts, "A.cs"), "class A {}\n");
            File.WriteAllText(Path.Combine(scripts, "Core", "B.cs"), "class B {}\n");
            Program.Check(AIInstallMark.Check(dir) == "unmarked", "SCENE mark: no marker → unmarked");
            string h = AIInstallMark.SourcesHash(scripts);
            File.WriteAllText(Path.Combine(dir, AIInstallMark.FileName), AIInstallMark.Json("0123456789abcdef0123", "scene-s0-20261109", true, "2026-11-09T20:00:00", h));
            string ok = AIInstallMark.Check(dir);
            File.WriteAllText(Path.Combine(scripts, "A.cs"), "class A { int x; }\n");
            string stale = AIInstallMark.Check(dir);
            Program.Check(h.EndsWith(":2") && ok == "0123456789ab+dirty@scene-s0-20261109" && stale == "stale:0123456789ab+dirty@scene-s0-20261109",
                $"SCENE mark: the marker's hash of the installed scripts gives the code ({ok}); a changed script makes it stale");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        string Body(string path, string begin)
        {
            string t = File.ReadAllText(path).Replace("\r\n", "\n");
            int a = t.IndexOf(begin, StringComparison.Ordinal); a = t.IndexOf('\n', a) + 1;
            int b = t.IndexOf("    // ---- SourcesHash END", a, StringComparison.Ordinal);
            return a > 0 && b > a ? t.Substring(a, b - a) : "?";
        }
        string core = Body(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIInstallMark.cs"), "    // ---- SourcesHash BEGIN");
        string sdk = Body(Path.Combine(Repo.Root, "Assets", "HeadlessTools", "Editor", "HeadlessSdk.cs"), "    // ---- SourcesHash BEGIN");
        string hs = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "HeadlessTools", "Editor", "HeadlessSdk.cs"));
        Program.Check(core == sdk && core.Length > 200 && hs.Contains("WriteInstallMark(Path.Combine(modsPath, ModName));") && hs.Contains("\"install-mark.json\""),
            "SCENE mark: the install (HeadlessSdk.BuildAndInstall) writes the marker with the same SourcesHash as the game's check");
    }
}
