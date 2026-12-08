using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Unity.Mathematics;
using Random = System.Random;

// Core/AIViewRect — the tiles AIVision.CanSee
// sees are exactly one rectangle (V1), its size (V2), and every view scan of the mod goes through it (V3, by the source text).
public static class ViewRectTests
{
    static string Scripts => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static string Src(string name) => File.ReadAllText(Path.Combine(Scripts, name)).Replace("\r\n", "\n");

    static int Width(int lo, int hi) => hi < lo ? 0 : hi - lo + 1;

    // every tile t of a box well past the view: rect.Contains(t) == Sees(at, t, h); the rectangle's width and height
    static bool Same(float2 at, float2 h, out AIViewRect r)
    {
        r = AIViewRect.Of(at, h);
        int2 c = new int2((int)math.round(at.x), (int)math.round(at.y));
        int rx = (int)math.ceil(h.x) + 3, ry = (int)math.ceil(h.y) + 3;
        for (int x = c.x - rx; x <= c.x + rx; x++)
            for (int y = c.y - ry; y <= c.y + ry; y++)
            {
                var t = new int2(x, y);
                if (r.Contains(t) != AIViewRect.Sees(at, (float2)t, h)) return false;
            }
        return true;
    }

    static bool SizeOk(AIViewRect r, float2 h)
    {
        int w = Width(r.X0, r.X1), ht = Width(r.Y0, r.Y1);
        int fw = (int)math.floor(2f * h.x), fh = (int)math.floor(2f * h.y);
        return (w == fw || w == fw + 1) && (ht == fh || ht == fh + 1) && r.Count == (w == 0 || ht == 0 ? 0 : w * ht);
    }

    public static void Run()
    {
        var halves = new[]
        {
            new float2(14.95f, 11.9f), new float2(14.999f, 11.99f), new float2(15f, 12f), new float2(15.0001f, 12.0001f), new float2(15f, 8.5f),
            new float2(14.3f, 8.01f), new float2(20.75f, 11.5f), new float2(1f, 1f), new float2(0.3f, 0.3f), new float2(0f, 0f),
        };
        var whole = new[] { new int2(61, 81), new int2(-81, -36), new int2(0, -1), new int2(1000, -1000), new int2(-1000, 1000) };
        var rq = new Random(1203);
        var fracs = new List<float> { 0f, 0.05f, -0.05f, 0.0499f, -0.0499f, 0.1f, -0.1f, 0.22f, -0.22f, 0.45f, -0.45f, 0.5f, -0.5f };
        for (int k = 0; k < 4; k++) fracs.Add((float)rq.NextDouble() - 0.5f);

        // V1: the rectangle = the tiles CanSee's rule sees, every half × position (whole part × fraction on each axis)
        int cases = 0, same = 0, sized = 0; string firstBad = null;
        foreach (var h in halves)
            foreach (var w in whole)
                foreach (var fx in fracs)
                    foreach (var fy in fracs)
                    {
                        var at = new float2(w.x + fx, w.y + fy);
                        cases++;
                        bool s = Same(at, h, out var r);
                        if (s) same++; else firstBad = firstBad ?? $"half ({h.x},{h.y}) at ({at.x:R},{at.y:R}) rect {r.X0}..{r.X1} x {r.Y0}..{r.Y1}";
                        if (SizeOk(r, h)) sized++; else firstBad = firstBad ?? $"size: half ({h.x},{h.y}) at ({at.x:R},{at.y:R}) rect {r.X0}..{r.X1} x {r.Y0}..{r.Y1}";
                    }
        // five halves × 40 positions round (-81, 36), the tile centre and the round-half-to-even edge first
        var rf = new Random(36);
        foreach (var h in new[] { new float2(15f, 8.5f), new float2(15f, 9f), new float2(14.3f, 8.01f), new float2(20.75f, 11.5f), new float2(1f, 1f) })
            for (int k = 0; k < 40; k++)
            {
                var at = new float2(-81f + (float)rf.NextDouble() * 3f - 1.5f, 36f + (float)rf.NextDouble() * 3f - 1.5f);
                if (k == 0) at = new float2(-81f, 36f);
                if (k == 1) at = new float2(-80.5f, 36.5f);
                cases++;
                bool s = Same(at, h, out var r);
                if (s) same++; else firstBad = firstBad ?? $"half ({h.x},{h.y}) at ({at.x:R},{at.y:R}) rect {r.X0}..{r.X1} x {r.Y0}..{r.Y1}";
                if (SizeOk(r, h)) sized++; else firstBad = firstBad ?? $"size: half ({h.x},{h.y}) at ({at.x:R},{at.y:R})";
            }
        Program.Check(same == cases, $"VR1. AIViewRect.Of = the tiles Sees (CanSee's rule) sees, on a box 3 tiles past the view: {same}/{cases} positions × halves{(firstBad != null ? "; first off: " + firstBad : "")}");

        // V2: the size by the half only: width floor(2hx) or floor(2hx)+1, height the same by hy
        Program.Check(sized == cases, $"VR2a. width ∈ {{floor(2hx), floor(2hx)+1}}, height the same, Count = width × height: {sized}/{cases}");
        {
            var h = new float2(14.95f, 11.9f);
            int whole0 = AIViewRect.Of(new float2(61f, 81f), h).Count, half0 = AIViewRect.Of(new float2(61.5f, 81.5f), h).Count;
            var counts = new HashSet<int>(); bool inSet = true;
            foreach (var w in whole) foreach (var fx in fracs) foreach (var fy in fracs)
                    {
                        int n = AIViewRect.Of(new float2(w.x + fx, w.y + fy), h).Count; counts.Add(n);
                        if (n != 667 && n != 690 && n != 696 && n != 720) inSet = false;
                    }
            Program.Check(whole0 == 667 && half0 == 720 && inSet,
                $"VR2b. half (14.95, 11.9): a whole position sees 667 tiles (29 × 23), a position on .5 720 (30 × 24), every other one of {{667, 690, 696, 720}} (seen: {string.Join(" ", counts)})");
        }
        {
            var empty = AIViewRect.Of(new float2(3.5f, -2.5f), new float2(0.3f, 0.3f));
            var zero = AIViewRect.Of(new float2(3f, -2f), new float2(0f, 0f));
            Program.Check(empty.Empty && empty.Count == 0 && !empty.Contains(new int2(3, -2)) && !empty.Contains(new int2(4, -3))
                && zero.Count == 1 && zero.Contains(new int2(3, -2)) && AIViewRect.Of(new float2(0f, 0f), new float2(-1f, 1f)).Count == 0,
                $"VR2c. half 0.3 on a .5 position sees no tile (rect {empty.X0}..{empty.X1}); half 0 on a whole position sees its own tile only; a negative half sees nothing");
        }
        {
            // half 14.3, body x 61.45: a floor box round(x) ± floor(h) = 47..75
            // listed column 47, which CanSee does not see (|47 - 61.45| = 14.45 > 14.3)
            var at = new float2(61.45f, 81f); var h = new float2(14.3f, 8.01f);
            var r = AIViewRect.Of(at, h);
            int oldX0 = 61 - 14;
            Program.Check(oldX0 == 47 && !AIViewRect.Sees(at, new float2(47f, 81f), h) && !r.Contains(new int2(47, 81)) && r.X0 == 48 && r.X1 == 75,
                $"VR2d. half 14.3 at x 61.45: column 47 (in the old floor box) is not seen and not in the rectangle (x {r.X0}..{r.X1})");
        }
        {
            var r1 = AIViewRect.Of(new float2(0f, 0f), new float2(float.PositiveInfinity, 10f));
            var r2 = AIViewRect.Of(new float2(0f, 0f), new float2(10f, float.PositiveInfinity));
            var r3 = AIViewRect.Of(new float2(0f, 0f), new float2(float.NegativeInfinity, 10f));
            var r4 = AIViewRect.Of(new float2(0f, 0f), new float2(float.NaN, 10f));
            var r5 = AIViewRect.Of(new float2(float.PositiveInfinity, 0f), new float2(10f, 10f));
            var r6 = AIViewRect.Of(new float2(0f, float.NaN), new float2(10f, 10f));
            Program.Check(r1.Empty && r1.Count == 0 && r2.Empty && r2.Count == 0 && r3.Empty && r3.Count == 0
                && r4.Empty && r4.Count == 0 && r5.Empty && r5.Count == 0 && r6.Empty && r6.Count == 0,
                "VR2e. non-finite half extents or center (+Inf/-Inf/NaN) return an empty rectangle immediately without looping");
        }

        // V3: one place for the rule, by the source text
        {
            string vision = Src("AIVision.cs");
            bool one = vision.Contains("internal static bool CanSee(float3 aiPos, float2 point, float2 h) => AIViewRect.Sees(aiPos.xz, point, h);")
                && vision.Contains("public static bool CanSee(float3 aiPos, float2 point) => CanSee(aiPos, point, HalfExtents());")
                && vision.Contains("public static AIViewRect ViewRect(float3 pos, float2 half) => AIViewRect.Of(pos.xz, half);")
                && vision.Contains("public static AIViewRect ViewRect(float3 pos) => ViewRect(pos, HalfExtents());")
                && !vision.Contains("math.abs(");
            Program.Check(one, "VR3a. AIVision.CanSee/3 is Core's AIViewRect.Sees, CanSee/2 goes through it, ViewRect(pos[, half]) is AIViewRect.Of; AIVision has no arithmetic of its own");

            // a rounding (floor, ceil, Ceiling, round, (int)) and the view's half on one line of code is a view box of its own;
            // only the 4x4 cell counts of AIMemory (cell centres judged by CanSee: not a tile scan) may do it
            var allowed = new Dictionary<string, string>
            {
                ["AIMemory.cs|int2 c0 = CellOf(new int2((int)math.floor(pos.x - half.x), (int)math.floor(pos.z - half.y)));"] = "AIMemory.Observe's cells in view",
                ["AIMemory.cs|int2 c1 = CellOf(new int2((int)math.ceil(pos.x + half.x), (int)math.ceil(pos.z + half.y)));"] = "AIMemory.Observe's cells in view",
                ["AIMemory.cs|int2 c0 = CellOf(new int2((int)math.floor(t.x - half.x), (int)math.floor(t.y - half.y)));"] = "AIMemory.Novelty's cells",
                ["AIMemory.cs|int2 c1 = CellOf(new int2((int)math.ceil(t.x + half.x), (int)math.ceil(t.y + half.y)));"] = "AIMemory.Novelty's cells",
            };
            var round = new Regex(@"(?<![A-Za-z])([Ff]loor|[Cc]eil|[Rr]ound)|\(int\)");
            var halfRe = new Regex(@"[Hh]alf");
            var found = new List<string>(); var allowSeen = new HashSet<string>();
            foreach (var f in Directory.GetFiles(Scripts, "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(Scripts, f).Replace('\\', '/');
                var lines = File.ReadAllText(f).Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = lines[i]; int cm = code.IndexOf("//", StringComparison.Ordinal); if (cm >= 0) code = code.Substring(0, cm);
                    if (!round.IsMatch(code) || !halfRe.IsMatch(code)) continue;
                    string key = name + "|" + code.Trim();
                    if (allowed.ContainsKey(key)) { allowSeen.Add(key); continue; }
                    found.Add($"{name}:{i + 1}");
                }
            }
            Program.Check(found.Count == 0 && allowSeen.Count == allowed.Count,
                $"VR3b. no view box of its own (a rounding with the half on one line) outside the {allowed.Count} named cell lines of AIMemory ({allowSeen.Count} found): {(found.Count == 0 ? "none" : string.Join(", ", found))}");

            string obs = Src("AIObservation.cs"), cap = Src("AIWCapture.cs");
            Program.Check(obs.Contains("var view = AIVision.ViewRect(o.pos, o.half);") && cap.Contains("var view = AIVision.ViewRect(o.pos, o.half);")
                && cap.Contains("c.X0 = view.X0; c.X1 = view.X1; c.Y0 = view.Y0; c.Y1 = view.Y1;") && !After(obs, "var view = AIVision.ViewRect(o.pos, o.half);", "o.grid?.Add((p, gs, o.gridLayers.Count - gs));").Contains("AIVision.CanSee(o.pos, p)"),
                "VR3c. the observation's scan and the scene's rectangle are the same AIVision.ViewRect(o.pos, o.half) (the half read once, before the scan; no second look at the half inside it)");
        }
    }

    // the text from a to b (a missing a or b: "")
    static string After(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal), j = i < 0 ? -1 : s.IndexOf(b, i, StringComparison.Ordinal); return i < 0 || j < 0 ? "" : s.Substring(i, j - i); }
}
