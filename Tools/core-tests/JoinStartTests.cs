// Core/AIJoinStart.cs — a member that joined starts on its own: the owed mark, the rule (settle time, the off file, the key,
// auto on already, a report on the way or sent already) and the wiring in the mod (pinned by its source text: the mark is set
// as the stage becomes Walking, the planner's tick decides it, "/ai stop" and Reset drop it, no chat reply on this path).
using System;
using System.IO;

public static class JoinStartTests
{
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }

    public static void Run()
    {
        // ---- JS1 the mark
        var m = new AIJoinStart.Mark();
        Program.Check(!m.Owed && AIJoinStart.Decide(m, 100f, true, false, false, false, false, out _) == AIJoinStart.Go.None && AIJoinStart.Decide(null, 100f, true, false, false, false, false, out _) == AIJoinStart.Go.None,
            "JS1a. nothing owed: nothing is done");
        m.Set(100f);
        Program.Check(m.Owed && m.At == 100f, "JS1b. set as the stage becomes Walking: owed since then");
        m.Clear();
        Program.Check(!m.Owed, "JS1c. cleared: not owed");
        m.Set(-5f);
        Program.Check(m.Owed && m.At == 0f, "JS1d. a time before 0 still owes the start");

        // ---- JS2 the rule
        m = new AIJoinStart.Mark(); m.Set(100f);
        float early = 100f + AIJoinStart.SettleSeconds - 0.1f, due = 100f + AIJoinStart.SettleSeconds;
        Program.Check(AIJoinStart.Decide(m, early, true, false, false, false, false, out _) == AIJoinStart.Go.Wait
            && AIJoinStart.Decide(m, early, false, true, true, true, true, out _) == AIJoinStart.Go.Wait && m.Owed,
            "JS2a. before the join has settled it waits whatever else is so, and stays owed");
        Program.Check(AIJoinStart.Decide(m, due, true, false, false, false, false, out string w0) == AIJoinStart.Go.OnAndReport && w0 == "",
            "JS2b. settled, the switch on, the key there, auto off, no report yet: auto on and the report");
        Program.Check(AIJoinStart.Decide(m, due, false, false, false, false, false, out string w1) == AIJoinStart.Go.Skip && w1 == AIJoinStart.OffFile,
            "JS2c. joinstart.off: no start (the reason names the file)");
        Program.Check(AIJoinStart.Decide(m, due, true, true, false, false, false, out string w2) == AIJoinStart.Go.Skip && w2.Contains("key"),
            "JS2d. the decision model's key is missing: no start, as /ai goal 알아서 is refused");
        Program.Check(AIJoinStart.Decide(m, due, true, false, true, false, false, out string w3) == AIJoinStart.Go.Skip && w3.Contains("auto"),
            "JS2e. the host's command turned auto on first: nothing more");
        Program.Check(AIJoinStart.Decide(m, due, true, false, false, true, false, out string w4) == AIJoinStart.Go.On && w4.Contains("on the way")
            && AIJoinStart.Decide(m, due, true, false, false, false, true, out string w5) == AIJoinStart.Go.On && w5.Contains("sent already"),
            "JS2f. the host spoke or set a goal first (a report on the way / sent this join): auto on, no second report");
        Program.Check(AIJoinStart.Decide(m, due, false, true, false, true, true, out string w6) == AIJoinStart.Go.Skip && w6 == AIJoinStart.OffFile
            && AIJoinStart.Decide(m, due, true, true, true, true, true, out string w7) == AIJoinStart.Go.Skip && w7.Contains("key"),
            "JS2g. the off file first, then the key, then auto on already");
        Program.Check(AIJoinStart.Trigger == "auto_on" && AIJoinStart.Why == "join" && AIJoinStart.Event.Length > 0 && !AIJoinStart.Event.Contains("\""),
            "JS2h. the report's trigger is the command's (auto_on); the Player.log reason is join; the event has no quote");

        // ---- JS3 the switch
        string dir = Path.Combine(Path.GetTempPath(), "ck-joinstart-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Program.Check(AIJoinStart.SwitchOn(dir, File.Exists) && AIJoinStart.OffPath(dir) == Path.Combine(dir, "joinstart.off"), "JS3a. no file: on");
            File.WriteAllText(AIJoinStart.OffPath(dir), "");
            Program.Check(!AIJoinStart.SwitchOn(dir, File.Exists), "JS3b. AIPlayers/joinstart.off: off");
            Program.Check(!AIJoinStart.SwitchOn(dir, p => throw new IOException("x")), "JS3c. a look that throws: off");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        // ---- JS4 the wiring (source text)
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string pl = File.ReadAllText(Path.Combine(scripts, "AIPlanner.cs")), js = File.ReadAllText(Path.Combine(scripts, "AIPlanner.JoinStart.cs")), mod = File.ReadAllText(Path.Combine(scripts, "AIPlayerSpikeMod.cs"));
        int joined = mod.IndexOf("AIPlanner.MarkJoined();", StringComparison.Ordinal), owed = mod.IndexOf("AIPlanner.JoinStartOwed();", StringComparison.Ordinal);
        Program.Check(joined > 0 && owed > joined && mod.IndexOf("SetStage(Stage.Walking);", owed, StringComparison.Ordinal) > owed
            && mod.Split(new[] { "AIPlanner.JoinStartOwed();" }, StringSplitOptions.None).Length == 2,
            "JS4a. the start is owed once, as the stage becomes Walking (next to the joined mark)");
        string tick = Between(pl, "public static void Tick(World server, Entity player, float now)", "bool watching = Watching;");
        Program.Check(tick.Contains("JoinStartTick(server, player, now);") && pl.Split(new[] { "JoinStartTick(server, player, now);" }, StringSplitOptions.None).Length == 2
            && tick.IndexOf("JoinStartTick(server, player, now);", StringComparison.Ordinal) > tick.IndexOf("AIExperience.Tick(server, player, now);", StringComparison.Ordinal),
            "JS4b. the planner's tick decides it, after the experience tick and before the tick's reports");
        string reset = Between(pl, "public static void Reset(string why", "S.Orders.Clear();"), disable = Between(pl, "public static void Disable(string why", "AIPlayerSpikeMod.Log($\"PLANNER: auto off ({why})\");");
        Program.Check(reset.Contains("Auto = false; S.JoinStart.Clear();") && disable.Contains("S.JoinStart.Clear();")
            && disable.IndexOf("S.JoinStart.Clear();", StringComparison.Ordinal) < disable.IndexOf("if (!Auto && _req == null) return;", StringComparison.Ordinal),
            "JS4c. Reset and Disable (/ai stop, /ai goal 없음 — before its early return) drop an owed start");
        string body = Between(js, "private static void JoinStartTick(", "\n    }");
        Program.Check(body.Contains("if (!mark.Owed || now - mark.At < AIJoinStart.SettleSeconds) return;")
            && body.Contains("AIJoinStart.Decide(mark, now, JoinStartOn, keyMissing, Auto, _req != null, S._lastPlanAt >= 0f, out string why);")
            && body.IndexOf("mark.Clear();", StringComparison.Ordinal) > body.IndexOf("AIJoinStart.Decide(", StringComparison.Ordinal)
            && body.IndexOf("TurnOn(AIJoinStart.Why);", StringComparison.Ordinal) > body.IndexOf("if (go == AIJoinStart.Go.Skip)", StringComparison.Ordinal)
            && body.IndexOf("Report(server, player, AIJoinStart.Trigger);", StringComparison.Ordinal) > body.IndexOf("AddEvent(AIJoinStart.Event, true);", StringComparison.Ordinal)
            && body.IndexOf("AddEvent(AIJoinStart.Event, true);", StringComparison.Ordinal) > body.IndexOf("TurnOn(AIJoinStart.Why);", StringComparison.Ordinal),
            "JS4d. JoinStartTick: nothing before the settle time, the rule's answer decides it once, auto on, then the event, then the report");
        Program.Check(!js.Contains("AIPlayerSpikeMod.Reply(") && !js.Contains("Enable(") && js.Contains("AIJoinStart.SwitchOn(JoinStartDir, AIFileFlags.Exists)")
            && pl.Contains("public readonly AIJoinStart.Mark JoinStart = new AIJoinStart.Mark();"),
            "JS4e. no chat reply on this path (Enable's reply answers the host's command); the switch is the file poll's snapshot; the mark is per member");
    }
}
