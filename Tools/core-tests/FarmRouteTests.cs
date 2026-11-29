using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

// farmroute (2026-11-16, work/2026-11/2026-11-16-먼밭길다시셈/impl.md; live-result-c3c4.md 6절·7절 D-a): the c3c4 live run
// P1 t=1083~1162, a farm goal without a mode or a where searched the tunnel to the old own field (-88,55) once per act at
// every judgement (4 'FARM: no route to 내 밭' lines a judgement, ~1 s frames). Core FarmRouteBook: a target with no way
// lately is not searched again until its seconds pass, the body moves or the tool changes; the game side (AIFarm.GoOption)
// is pinned by its source text.
public static class FarmRouteTests
{
    static string Src(string rel) { string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(f) ? File.ReadAllText(f) : ""; }
    sealed class Plan { }
    public static void Run() { FR1(); FR2(); FR3(); FR4(); }

    // the live scene: 9 own plots far away, none in view; per judgement the acts harvest, plant x2 (two seeds), water each
    // walk to FieldToWalk's field; the search always fails (tool-short walls). n judgements step seconds apart.
    static int Judgements(FarmRouteBook book, float start, int n, float step, float2 me, int tool, int2 field, Func<Plan> search, List<float> at)
    {
        int noRouteLines = 0;
        for (int j = 0; j < n; j++)
        {
            float now = start + j * step;
            foreach (var act in new[] { "harvest", "plant", "plant", "water" })
            {
                var plan = book.Search(field, now, me, tool, true, () => { at.Add(now); return search(); }, out bool skipped);
                if (!skipped && plan == null) noRouteLines++;   // GoOption logs 'FARM: no route to' only for a search that ran
            }
        }
        return noRouteLines;
    }

    static void FR1()
    {
        var area = new List<int2>(); var seen = new List<bool>();
        for (int x = -90; x <= -88; x++) for (int y = 53; y <= 55; y++) { area.Add(new int2(x, y)); seen.Add(false); }
        bool fieldOk = AIFarmPlotOrder.FieldToWalk(area, seen, out int2 field);
        var book = new FarmRouteBook(); var calls = new List<float>(); var me = new float2(60f, 0f);
        // 54 judgements over t=1083..1162.5 (the hitch window): one search, one line
        int lines = Judgements(book, 1083f, 54, 1.5f, me, 20, field, () => null, calls);
        Program.Check(fieldOk && calls.Count == 1 && lines == 1 && calls[0] == 1083f,
            $"FR1a. far unreachable field ({field.x},{field.y}), 54 judgements x 4 acts in 80 s: tunnel searches {calls.Count} (was 216), 'no route' lines {lines}");
        // over a longer run: once per NoRouteSeconds window
        var book2 = new FarmRouteBook(); var calls2 = new List<float>();
        Judgements(book2, 1000f, 200, 1.5f, me, 20, field, () => null, calls2);   // 300 s
        bool window = calls2.Count == 3 && calls2[0] == 1000f && calls2[1] - calls2[0] >= FarmRouteBook.NoRouteSeconds && calls2[1] - calls2[0] < FarmRouteBook.NoRouteSeconds + 1.6f
            && calls2[2] - calls2[1] >= FarmRouteBook.NoRouteSeconds;
        Program.Check(window, $"FR1b. 300 s of judgements: searches at [{string.Join(" ", calls2.ConvertAll(t => t.ToString("F1")))}] — once per {FarmRouteBook.NoRouteSeconds:F0} s");
    }

    // what makes it search again before the window ends: a better tool, the body moved, another target (the field set
    // changed: another centre); not: a small step with the same tool
    static void FR2()
    {
        var f = new int2(-88, 55); var me = new float2(60f, 0f);
        var b = new FarmRouteBook(); int n = 0;
        b.Search<Plan>(f, 0f, me, 20, true, () => { n++; return null; }, out _);
        b.Search<Plan>(f, 5f, me + new float2(10f, 5f), 20, true, () => { n++; return null; }, out bool s1);   // 11.2 tiles
        bool small = s1 && n == 1;
        b.Search<Plan>(f, 6f, me, 35, true, () => { n++; return null; }, out bool s2);   // a better pick
        bool tool = !s2 && n == 2;
        b.Search<Plan>(f, 7f, me + new float2(0f, 16f), 35, true, () => { n++; return null; }, out bool s3);   // moved 16
        bool moved = !s3 && n == 3;
        b.Search<Plan>(new int2(-60, 40), 8f, me + new float2(0f, 16f), 35, true, () => { n++; return null; }, out bool s4);
        bool other = !s4 && n == 4;
        Program.Check(small && tool && moved && other, $"FR2. searched again: another tool ({tool}), moved {FarmRouteBook.MovedTiles:F0} tiles ({moved}), another target ({other}); not after an 11-tile step ({small}); searches {n}");
    }

    // a found route keeps nothing (the walk is searched and offered at every judgement as before); once the tool makes the
    // field reachable the walk comes back at once; no stand to search from is not noted; the book stays small
    static void FR3()
    {
        var f = new int2(-88, 55); var me = new float2(60f, 0f); var b = new FarmRouteBook(); int n = 0;
        b.Search<Plan>(f, 0f, me, 20, true, () => { n++; return null; }, out _);
        var p = b.Search(f, 1f, me, 40, true, () => { n++; return new Plan(); }, out bool sk1);   // the better pick: a way
        var p2 = b.Search(f, 2f, me, 40, true, () => { n++; return new Plan(); }, out bool sk2);
        bool found = p != null && !sk1 && p2 != null && !sk2 && n == 3 && b.Count == 0;
        Program.Check(found, $"FR3a. a better pick finds the way at once, a found route is searched (offered) every judgement, nothing kept (searches {n}, kept {b.Count})");
        var c = new FarmRouteBook();
        c.Search<Plan>(f, 0f, me, 20, false, () => null, out _);
        bool noStand = c.Count == 0 && !c.Recent(f, 1f, me, 20);
        for (int i = 0; i < FarmRouteBook.MaxKept + 5; i++) c.NoRoute(new int2(i, 0), 0f, me, 20);
        Program.Check(noStand && c.Count <= FarmRouteBook.MaxKept, $"FR3b. no stand to search from is not noted; the book keeps at most {FarmRouteBook.MaxKept} ({c.Count})");
        // a clock that went back is no reason to skip
        var d = new FarmRouteBook(); d.NoRoute(f, 500f, me, 20);
        Program.Check(!d.Recent(f, 10f, me, 20) && d.Recent(f, 619f, me, 20) && !d.Recent(f, 620f, me, 20), "FR3c. Recent only within [at, at + 120 s)");
    }

    // the game side: GoOption searches only through the book, the one tunnel search of AIFarm; the log line is the same
    static void FR4()
    {
        string farm = Src("AIFarm.cs");
        int i = farm.IndexOf("private static bool GoOption(World server, Entity player, float3 me, int2 at, string what, string why, string curKey, out AICandidate c, out bool running)", StringComparison.Ordinal);
        int e = i < 0 ? -1 : farm.IndexOf("return true;", i, StringComparison.Ordinal);
        string go = i >= 0 && e > i ? farm.Substring(i, e - i) : "";
        int skip = go.IndexOf("if (skipped) return false;", StringComparison.Ordinal), line = go.IndexOf("FARM: no route to", StringComparison.Ordinal);
        bool wired = go.Contains("S.routes.Search(at, Time.realtimeSinceStartup, me.xz, RouteTool(server, player), stands.Count > 0, () => AIApproach.FirstImmediate(server, player, stands, out st, out w), out bool skipped)")
            && skip >= 0 && line > skip
            && go.Contains("AIPlayerSpikeMod.Log($\"FARM: no route to {what} ({at.x},{at.y}): {w}\")");
        int searches = 0; for (int k = farm.IndexOf("AIApproach.FirstImmediate(", StringComparison.Ordinal); k >= 0; k = farm.IndexOf("AIApproach.FirstImmediate(", k + 1, StringComparison.Ordinal)) searches++;
        bool one = searches == 1 && !farm.Contains("AITunnel.Plan(");
        bool state = farm.Contains("public readonly FarmRouteBook routes = new FarmRouteBook();") && farm.Contains("AITunnel.PlannedDamage(server, player, out _, out _)")
            && farm.Contains("AITunnel.PlannedBreakDamage(server, player, root, out _)");
        Program.Check(wired && one && state, $"FR4. AIFarm.GoOption searches through S.routes (skipped -> no line), FirstImmediate {searches} in AIFarm, no direct AITunnel.Plan, RouteTool = planned damages (wired {wired}, state {state})");
    }
}
