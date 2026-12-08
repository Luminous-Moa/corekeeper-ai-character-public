using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

// Unreachable far fields are remembered in AIWayMemory (PlanNone): code-chosen farm walks skip repeat searches until time,
// movement, or a better tool lets them go; designated coordinate walks still search directly and update the record.
public static class FarmRouteTests
{
    static string Src(string rel) { string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(f) ? File.ReadAllText(f) : ""; }
    sealed class Plan { }
    public static void Run() { FR1(); FR2(); FR3(); FR4(); }

    static Plan Go(AIWayMemory mem, FarmTestNow me, int2 to, bool designated, bool anyStand, Func<Plan> search, out bool skipped)
    {
        skipped = !designated && mem.PlanNoneOut(me, to.x, to.y, false, out _);
        if (skipped) return null;
        var p = anyStand ? search() : null;
        if (p != null) mem.Planned(me, to.x, to.y, WayPlanSays.Found, "", $"farm:go:{to.x},{to.y}", 0);
        else if (anyStand) mem.Planned(me, to.x, to.y, WayPlanSays.None, "벽 막힘", $"farm:go:{to.x},{to.y}", 0);
        return p;
    }

    static int Judgements(AIWayMemory mem, float start, int n, float step, (int x, int y) body, int tool, int2 field, Func<Plan> search, List<float> at)
    {
        int noRouteLines = 0;
        var me = new FarmTestNow { B = body, ToolV = tool };
        for (int j = 0; j < n; j++)
        {
            me.T = start + j * step;
            foreach (var act in new[] { "harvest", "plant", "plant", "water" })
            {
                var plan = Go(mem, me, field, false, true, () => { at.Add(me.T); return search(); }, out bool skipped);
                if (!skipped && plan == null) noRouteLines++;
            }
        }
        return noRouteLines;
    }

    static void FR1()
    {
        var area = new List<int2>(); var seen = new List<bool>();
        for (int x = -90; x <= -88; x++) for (int y = 53; y <= 55; y++) { area.Add(new int2(x, y)); seen.Add(false); }
        bool fieldOk = AIFarmPlotOrder.FieldToWalk(area, seen, out int2 field);
        var mem = new AIWayMemory(); var calls = new List<float>(); var body = (60, 0);
        int lines = Judgements(mem, 1083f, 54, 1.5f, body, 20, field, () => null, calls);
        Program.Check(fieldOk && calls.Count == 1 && lines == 1 && calls[0] == 1083f,
            $"FR1a. far unreachable field ({field.x},{field.y}), 54 judgements x 4 acts in 80 s: tunnel searches {calls.Count}, 'no route' lines {lines}");
        var mem2 = new AIWayMemory(); var calls2 = new List<float>();
        Judgements(mem2, 1000f, 260, 1.5f, body, 20, field, () => null, calls2);
        bool window = calls2.Count == 3 && calls2[0] == 1000f
            && calls2[1] - calls2[0] >= mem2.P.PlanNoneSeconds && calls2[1] - calls2[0] < mem2.P.PlanNoneSeconds + 1.6f
            && calls2[2] - calls2[1] >= mem2.P.PlanNoneSeconds;
        Program.Check(window, $"FR1b. 390 s of judgements: searches at [{string.Join(" ", calls2.ConvertAll(t => t.ToString("F1")))}] — once per {mem2.P.PlanNoneSeconds:F0} s");
    }

    static void FR2()
    {
        var f = new int2(-88, 55); var body = (60, 0);
        var mem = new AIWayMemory(); int n = 0;
        var me = new FarmTestNow { B = body, ToolV = 20, T = 0f };
        Go(mem, me, f, false, true, () => { n++; return null; }, out _);
        me.T = 5f; me.B = (70, 5);
        Go(mem, me, f, false, true, () => { n++; return null; }, out bool s1);
        bool small = s1 && n == 1;
        me.T = 6f; me.B = body; me.ToolV = 35;
        bool toolRecheck = mem.PlanNoneToolRecheck(me, f.x, f.y);
        me.T = 7f; me.B = (60, 30);
        Go(mem, me, f, false, true, () => { n++; return null; }, out bool s3);
        bool moved = !s3 && n == 2;
        me.T = 8f;
        Go(mem, me, new int2(-60, 40), false, true, () => { n++; return null; }, out bool s4);
        bool other = !s4 && n == 3;
        Program.Check(small && toolRecheck && moved && other, $"FR2. searched again: better tool recheck ({toolRecheck}), moved far ({moved}), another target ({other}); not after a short step ({small}); searches {n}");
    }

    static void FR3()
    {
        var f = new int2(-88, 55); var body = (60, 0); var mem = new AIWayMemory(); int n = 0;
        var me = new FarmTestNow { B = body, ToolV = 20, T = 0f };
        Go(mem, me, f, false, true, () => { n++; return null; }, out _);
        // designated walk searches directly even while PlanNone is live
        me.T = 1f;
        var pd = Go(mem, me, f, true, true, () => { n++; return null; }, out bool skd);
        bool namedRuns = pd == null && !skd && n == 2;
        // designated walk finds a route -> releases PlanNone so code walk also runs
        me.T = 2f;
        var p = Go(mem, me, f, true, true, () => { n++; return new Plan(); }, out bool sk1);
        me.T = 3f;
        var p2 = Go(mem, me, f, false, true, () => { n++; return new Plan(); }, out bool sk2);
        bool found = p != null && !sk1 && p2 != null && !sk2 && n == 4 && mem.Live.Count == 0;
        Program.Check(namedRuns && found, $"FR3a. designated walk never skipped ({namedRuns}); found route releases PlanNone (searches {n}, live {mem.Live.Count})");
        var c = new AIWayMemory();
        Go(c, new FarmTestNow { B = body, ToolV = 20, T = 0f }, f, false, false, () => null, out _);
        Program.Check(c.Live.Count == 0, "FR3b. no stand to search from notes no PlanNone");
    }

    static void FR4()
    {
        string farm = Src("AIFarm.cs");
        int i = farm.IndexOf("private static bool GoOption(World server, Entity player, float3 me, int2 at, string what, string why, string curKey, out AICandidate c, out bool running, bool designated = false)", StringComparison.Ordinal);
        int e = i < 0 ? -1 : farm.IndexOf("return true;", i, StringComparison.Ordinal);
        string go = i >= 0 && e > i ? farm.Substring(i, e - i) : "";
        int skip = go.IndexOf("if (!designated && AIWayLayer.Memory.PlanNoneOut(at, false)) return false;", StringComparison.Ordinal);
        int line = go.IndexOf("FARM: no route to", StringComparison.Ordinal);
        bool wired = skip >= 0 && line > skip
            && go.Contains("AIWayLayer.Memory.Planned(at, WayPlanSays.Found,")
            && go.Contains("AIWayLayer.Memory.Planned(at, WayPlanSays.None,")
            && !farm.Contains("FarmRouteBook") && !farm.Contains("RouteTool");
        int searches = 0; for (int k = farm.IndexOf("AIApproach.FirstImmediate(", StringComparison.Ordinal); k >= 0; k = farm.IndexOf("AIApproach.FirstImmediate(", k + 1, StringComparison.Ordinal)) searches++;
        bool one = searches == 1 && !farm.Contains("AITunnel.Plan(");
        Program.Check(wired && one, $"FR4. AIFarm.GoOption uses AIWayMemory PlanNoneOut/Planned (code skips, designated runs), FirstImmediate {searches} in AIFarm, no FarmRouteBook (wired {wired})");
    }
}
