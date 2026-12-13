// CLK: verify that game timers use the server simulation clock. World time advances ahead of it after long frames.
// Wiring checks on the Unity sources (read as text), in the style of DetonateTests G1. 검수 반영 S1: the sweep covers the whole
// Scripts tree (not a hand list), reads nested parentheses, includes IsTimerElapsed and compares with an explicit site list.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class ClockFixTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string Src(string name) => File.ReadAllText(Path.Combine(Scripts, name)).Replace("\r\n", "\n");

    // the new combat script files keep their own game clock (AICombatSense / Core AICombatMeasure) and are not swept
    static bool Excluded(string rel)
    {
        string n = Path.GetFileName(rel);
        return n.StartsWith("AICombat", StringComparison.Ordinal) && n.Contains("Script") || rel == "AICombatSense.cs" || rel == "AIJumpRead.cs" || rel == "AIRangeRead.cs"   // P2: the jump read is the sense's (its clock st.T); R 몸: the range read too
            || rel.StartsWith("Core/AICombat", StringComparison.Ordinal);
    }

    // every game timer evaluated against a time in the swept tree: file, the call, its argument (exactly)
    static readonly (string file, string call, string arg)[] Allowed =
    {
        ("AIChargeWatch.cs", "GetRemainingTime", "simNow"),   // Sample: SimNow read once a frame in Frame
        ("AIDetonate.cs", "GetRemainingTime", "simNow"),      // fix13 AIBlastWatch.Update
        ("AIRangeProbe.cs", "GetRemainingTime", "simNow"),    // TEST ONLY 원거리 R0 측정: an enemy's attack cooldown on AIBlastWatch.SimNow
    };

    /// <summary>The source with // and /* */ comments removed (strings kept).</summary>
    public static string NoComments(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool str = false, verb = false, chr = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (str)
            {
                sb.Append(c);
                if (verb) { if (c == '"' && i + 1 < s.Length && s[i + 1] == '"') { sb.Append('"'); i++; } else if (c == '"') str = false; }
                else if (c == '\\' && i + 1 < s.Length) sb.Append(s[++i]);
                else if (c == '"') str = false;
                continue;
            }
            if (chr) { sb.Append(c); if (c == '\\' && i + 1 < s.Length) sb.Append(s[++i]); else if (c == '\'') chr = false; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; sb.Append('\n'); continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*') { i += 2; while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/')) i++; i++; continue; }
            if (c == '"') { str = true; verb = i > 0 && (s[i - 1] == '@' || (s[i - 1] == '$' && i > 1 && s[i - 2] == '@')); }
            else if (c == '\'') chr = true;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Each call of a timer API in code: (call, the whole argument text up to its matching parenthesis, trimmed).</summary>
    public static List<(string call, string arg)> TimerCalls(string code)
    {
        var l = new List<(string, string)>();
        foreach (Match m in Regex.Matches(code, @"\b(GetRemainingTime|IsTimerElapsed)\s*\("))
        {
            int open = m.Index + m.Length - 1, depth = 0, i = open;
            for (; i < code.Length; i++) { if (code[i] == '(') depth++; else if (code[i] == ')' && --depth == 0) break; }
            string arg = i < code.Length ? code.Substring(open + 1, i - open - 1) : code.Substring(open + 1);
            l.Add((m.Groups[1].Value, Regex.Replace(arg, @"\s+", " ").Trim()));
        }
        return l;
    }

    static string Key((string file, string call, string arg) x) => $"{x.file} {x.call}({x.arg})";

    public static void Run()
    {
        // the sweep's own reader: nested parentheses, both APIs, comments left out
        var probe = TimerCalls(NoComments("x = t.GetRemainingTime(AIBlastWatch.Now(server)); // GetRemainingTime(c)\ny = t.IsTimerElapsed( em.World.Time.ElapsedTime );"));
        Program.Check(probe.Count == 2 && probe[0] == ("GetRemainingTime", "AIBlastWatch.Now(server)") && probe[1] == ("IsTimerElapsed", "em.World.Time.ElapsedTime"),
            "CLK 0: the sweep reads a whole argument with nested parentheses, IsTimerElapsed too, and skips comments");

        // CLK 3 (S1): every timer evaluation in the Scripts tree (outside the new combat script files) is one of the listed sites
        var found = new List<string>(); int files = 0; var world = new List<string>();
        foreach (var f in Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
        {
            string rel = Path.GetRelativePath(Scripts, f).Replace('\\', '/');
            if (Excluded(rel)) continue;
            files++;
            string code = NoComments(File.ReadAllText(f).Replace("\r\n", "\n"));
            foreach (var c in TimerCalls(code)) found.Add(Key((rel, c.call, c.arg)));
            foreach (Match m in Regex.Matches(code, @"Time\s*\.\s*ElapsedTime\b")) world.Add(rel);
        }
        var want = Allowed.Select(Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
        found.Sort(StringComparer.Ordinal);
        var extra = found.Except(want).ToList(); var missing = want.Except(found).ToList();
        Program.Check(files > 100 && found.SequenceEqual(want),
            $"CLK 3: the game timers in {files} script files are read only at the listed SimNow-fed sites ({found.Count} found){(extra.Count > 0 ? "; NOT LISTED: " + string.Join(" | ", extra) : "")}{(missing.Count > 0 ? "; gone: " + string.Join(" | ", missing) : "")}");
        Program.Check(world.Count == 1 && world[0] == "AIDetonate.cs" && Src("AIDetonate.cs").Contains("public static double Now(World server) { try { return server.Time.ElapsedTime; }"),
            $"CLK 3: World.Time.ElapsedTime is read only by AIBlastWatch.Now (the watch's own spans, fix13) (found in: {string.Join(", ", world)})");

        // CLK 2: AIChargeWatch: the charger's cooldown left with SimNow, read once a frame and handed to Sample
        string charge = Src("AIChargeWatch.cs");
        Program.Check(charge.Contains("double simNow = AIBlastWatch.SimNow(server, out string clock);") && charge.Contains("Sample(em, b, tick, now, simNow, clock, lag);")
            && charge.Contains("private static void Sample(EntityManager em, Brute b, uint tick, float now, double simNow, string clock, float lag)")
            && charge.Contains("c.cooldownTimer.GetRemainingTime(simNow)"),
            "CLK 2: AIChargeWatch reads cooldownTimer with SimNow (once a frame in Frame, passed to Sample), not the world clock");

        // CLK 5 (S2): the clock path is visible in the existing lines — CHARGE (phase change) and COMBAT-CHOICE (the tell note)
        Program.Check(charge.Contains("float lag = (float)(AIBlastWatch.Now(server) - simNow);") && charge.Contains("Log(em, b, old, ph, c, hp, now, clock, lag);")
            && charge.Contains("\" cd=\" + AIFmt.F(b.cdLeft, 2) : \"\")} clock={clock} lag={AIFmt.F(lag, 2)}\");")
            && charge.IndexOf("b.cdLeft = c.cooldownTimer.GetRemainingTime(simNow)") < charge.IndexOf("Log(em, b, old, ph, c, hp, now, clock, lag);"),
            "CLK 5: the CHARGE phase line names the cooldown left (read before it), the clock path (net | tick | world) and world − simulation");

        // CLK 4: SimNow itself is fix13's (unchanged: net, else tick / rate, else the world clock)
        string det = Src("AIDetonate.cs");
        Program.Check(det.Contains("public static double SimNow(World server, out string how)") && det.Contains("GetField(\"ElapsedNetworkTime\""),
            "CLK 4: the clock is AIBlastWatch.SimNow (ElapsedNetworkTime, else tick / rate, else world)");
    }
}
