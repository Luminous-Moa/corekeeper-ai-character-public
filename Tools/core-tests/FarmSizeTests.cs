using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using Random = System.Random;

// farmflow C4 (2026-11-15, work/2026-11/2026-11-14-밭일구기멈춤/farmrange-design-34.md 2.6 / 3.1-3.5 / 7절 C4;
// farmflow-c4-impl.md): the size of each press on the flow — the mod's Core (AIFarmSizer, AIFarmRange.Judge, AIToolSize,
// AIRotateGate) on the fake game's rules (FakeFarmGame: the decompile's hoe targets, PlacementCD) and the sender's model.
// - FF12 a floor at the area's edge -> a smaller size (2x2 -> 1x1, 3x3 -> 2x2 by two turns); FF13 open ground -> the
//   largest; FF14 the request's left is never passed (goal 3 with 2x2, goal 4 / 9 with 3x3); FF15 an unripe plant beside
//   -> smaller, a decorated target over dug ground -> skipped; FF16 the area changed between the plan and the press ->
//   held, planned again (and the recheck's wait / hold / skip on the sizer itself); FF42 random worlds (the property
//   checks, first round); FF43 the FarmSkill wiring (source pins).
public static class FarmSizeTests
{
    public static void Run() { FF12(); FF13(); FF14(); FF15(); FF16(); FF42(); FF43(); FF44(); FF45(); }

    // FF44 (farmflow C4 review M-1, L-3): the extras read's queries — (a) the diggable objects by the new query (its None
    // components left out, positions copied, then HoeTakesObject on the area's entities) are those of the C4 read (every
    // entity's position read, then TileCD / PlantCD / GrowingCD / DestructibleObjectCD / RootPlantCD / the surface priority
    // looked at), on random entity sets and areas; each None component alone makes HoeTakesObject false (leaving it out in
    // the query loses nothing); (b) the source: the None list, ToComponentDataArray, no per-entity LocalTransform read, the
    // HITCH sections farm.size / farm.recheck around the plan's and the recheck's reads, IM only on the size's reads (L-3)
    sealed class Ent { public int2 t; public bool dig, tile, plant, growing, destructible, root, hasSp; public int sp; }
    static void FF44()
    {
        const int ground = 100;
        var r = new Random(44); bool same = true; int sets = 0, found = 0;
        for (int n = 0; n < 300; n++)
        {
            var ents = new List<Ent>();
            int count = r.Next(200);
            for (int i = 0; i < count; i++)
                ents.Add(new Ent { t = new int2(r.Next(-10, 10), r.Next(-10, 10)), dig = r.Next(4) != 0, tile = r.Next(3) == 0, plant = r.Next(5) == 0, growing = r.Next(6) == 0,
                    destructible = r.Next(5) == 0, root = r.Next(8) == 0, hasSp = r.Next(2) == 0, sp = r.Next(200) });
            var s = new int2(r.Next(-6, 4), r.Next(-6, 4)); int k = 1 + r.Next(5);
            bool In(int2 t) => t.x >= s.x && t.x < s.x + k && t.y >= s.y && t.y < s.y + k;
            var old = new HashSet<int2>(); var neu = new HashSet<int2>();
            foreach (var e in ents)   // C4 (badbfc04): every DiggableCD entity, its position first
            {
                if (!e.dig) continue;
                if (!In(e.t) || e.tile || e.plant || e.growing) continue;
                if (e.destructible || e.root) continue;
                if (e.hasSp && e.sp < ground) continue;
                old.Add(e.t);
            }
            foreach (var e in ents)   // review M-1: the query All DiggableCD, None the five; HoeTakesObject on the rest in the area
            {
                if (!e.dig || e.tile || e.plant || e.growing || e.destructible || e.root) continue;
                if (!In(e.t)) continue;
                if (AIFarmRange.HoeTakesObject(false, false, false, false, false, e.hasSp, e.hasSp ? e.sp : 0, ground)) neu.Add(e.t);
            }
            same &= old.SetEquals(neu); sets++; found += old.Count;
        }
        bool lossless = true;
        for (int m = 0; m < 128; m++)
        {
            bool tile = (m & 1) != 0, plant = (m & 2) != 0, growing = (m & 4) != 0, des = (m & 8) != 0, root = (m & 16) != 0, hasSp = (m & 32) != 0; int sp = (m & 64) != 0 ? ground : ground - 1;
            bool excluded = tile || plant || growing || des || root;
            bool f = AIFarmRange.HoeTakesObject(tile, plant, growing, des, root, hasSp, sp, ground);
            lossless &= !excluded || !f;
            lossless &= f == (!excluded && (!hasSp || sp >= ground));
        }
        string tr = Src("AITileReader.cs"), src = Src("AIFarm.cs"), skills = Src("AIFarm.Skills.cs");
        int a = tr.IndexOf("public static class AIFarmCellRead", StringComparison.Ordinal);
        string cell = a >= 0 ? tr.Substring(a) : "";
        bool code = cell.Contains("static readonly ComponentType[] DigQueryNone = { ComponentType.ReadOnly<TileCD>(), ComponentType.ReadOnly<PlantCD>(), ComponentType.ReadOnly<GrowingCD>(), ComponentType.ReadOnly<DestructibleObjectCD>(), ComponentType.ReadOnly<RootPlantCD>() };")
            && cell.Contains("All = new[] { ComponentType.ReadOnly<DiggableCD>(), ComponentType.ReadOnly<LocalTransform>() }, None = DigQueryNone")
            && Count(new List<string>(cell.Split('\n')), "q.ToComponentDataArray<LocalTransform>(Allocator.Temp)") == 4 && !cell.Contains("GetComponentData<LocalTransform>")
            && skills.Contains("using (AIFrameProf.S(\"farm.size\")) return PressRead(server, player, s, k);") && skills.Contains("using (AIFrameProf.S(\"farm.size\")) return PressCtx(server, player, t, ht.Max);")
            && skills.Contains("using (AIFrameProf.S(\"farm.recheck\")) return cells = PressRead(server, player, plan.S, plan.K);") && skills.Contains("using (AIFrameProf.S(\"farm.recheck\")) return PressCtx(server, player, t, ht.Max);")
            && src.Contains("if (ex != null) { cell.Immune = c.HasImmune;") && !src.Contains("            cell.Immune = c.HasImmune;\n");
        Program.Check(same && lossless && code, $"FF44. review M-1: the diggable objects by the filtered query = the C4 read's ({sets} random sets, {found} found) {same}; each left-out component alone makes HoeTakesObject false {lossless}; source: None list, positions by ToComponentDataArray, no per-entity LocalTransform read, farm.size / farm.recheck sections, IM only on the size's reads (L-3) {code}");
    }

    static FakeFarmGame Game(string act, int max, float2 body, params int2[] tiles)
    {
        var g = new FakeFarmGame { Act = act, ToolMax = max, Body = body, Sender = new InputSenderModel { Lead = 2 } };
        g.Tiles.AddRange(tiles);
        return g;
    }
    static FarmAct Run(FakeFarmGame g, float fps = 60f, float secs = 20f, Random jitter = null) => g.Run(new FlowView(g.Tiles.Count), fps, secs, jitter);
    static bool Has(List<string> l, string part) => l.Exists(s => s.Contains(part));
    static int Count(List<string> l, string part) => l.FindAll(s => s.Contains(part)).Count;
    static string Info(FakeFarmGame g) => $"plans [{string.Join(" | ", g.SizePlans)}] events [{string.Join(" | ", g.GameEvents)}] turned [{string.Join(", ", g.Turned)}] log [{string.Join(" | ", g.Log.FindAll(s => s.StartsWith("FARM", StringComparison.Ordinal)))}] fails [{string.Join("; ", g.Fails)}]";
    static int DugIn(FakeFarmGame g, int2 lo, int2 hi) { int n = 0; for (int x = lo.x; x <= hi.x; x++) for (int y = lo.y; y <= hi.y; y++) if (g.At(new int2(x, y)).Top == FakeFarmGame.Top.Dug) n++; return n; }

    // FF12 (design C4 row): a floor at the edge — a 2x2 CopperHoe with a floor at (1,1) of the target's area: k2 refused,
    // one turn to 1x1, the target dug, the floor kept; a 3x3 TinHoe with a floor at (-1,0): k3 refused, two turns
    // (3 -> 1 -> 2), the 2x2 area dug
    static void FF12()
    {
        var a = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0));
        a.At(new int2(1, 1)).Top = FakeFarmGame.Top.Floor;
        var ea = Run(a);
        bool okA = ea.End == FarmEnd.Done && a.SizePlans.Count == 1 && a.SizePlans[0] == "size plan k1 (k2 refused: DigUp floor (1,1))" && a.Turned.Count == 1
            && Has(a.GameEvents, "hoe (0,0) k1 Hoe") && a.FloorDugUp == 0 && a.At(new int2(1, 1)).Top == FakeFarmGame.Top.Floor && DugIn(a, new int2(-1, -1), new int2(2, 2)) == 1;
        var b = Game("hoe", 3, new float2(1f, -1f), new int2(0, 0));
        b.At(new int2(-1, 0)).Top = FakeFarmGame.Top.Floor;
        var eb = Run(b);
        bool okB = eb.End == FarmEnd.Done && b.SizePlans.Count == 1 && b.SizePlans[0] == "size plan k2 (k3 refused: DigUp floor (-1,0))" && b.Turned.Count == 2
            && Has(b.GameEvents, "hoe (0,0) k2 Hoe") && b.FloorDugUp == 0 && DugIn(b, new int2(-2, -2), new int2(2, 2)) == 4 && !Has(b.Log, "size odd");
        if (!okA || !okB) Console.WriteLine($"  FF12 debug: a {Info(a)}\n  b {Info(b)}");
        Program.Check(okA && okB, $"FF12. a floor at the area's edge: 2x2 -> '{(a.SizePlans.Count > 0 ? a.SizePlans[0] : "-")}', {a.Turned.Count} turn, 1 tile {okA}; 3x3 -> '{(b.SizePlans.Count > 0 ? b.SizePlans[0] : "-")}', {b.Turned.Count} turns, 4 tiles {okB}; floor kept");
    }

    // FF13: open ground — a 3x3 hoe plans its largest size (no turn: the first size of a held tool is its largest) and
    // digs 9 tiles in one press
    static void FF13()
    {
        var g = Game("hoe", 3, new float2(1f, -1f), new int2(0, 0));
        var e = Run(g);
        bool ok = e.End == FarmEnd.Done && g.SizePlans.Count == 1 && g.SizePlans[0] == "size plan k3" && g.Turned.Count == 0 && g.PressTimes.Count == 1
            && Has(g.GameEvents, "hoe (-1,-1) k3 Hoe") && DugIn(g, new int2(-2, -2), new int2(2, 2)) == 9;
        if (!ok) Console.WriteLine($"  FF13 debug: {Info(g)}");
        Program.Check(ok, $"FF13. open ground: 3x3 '{(g.SizePlans.Count > 0 ? g.SizePlans[0] : "-")}', no turn, one press, 9 tiles");
    }

    // FF14 (user 2026-11-14 Q3: a big hoe digs only up to the goal's count): goal 3 with a 2x2 hoe -> 1x1 presses, 3 tiles;
    // goal 4 with a 3x3 -> one 2x2 press (k3 refused: 9 new > 4 left); goal 9 with a 3x3 -> one 3x3 press
    static void FF14()
    {
        var a = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0), new int2(3, 0), new int2(6, 0)); a.Request = 3;
        var ea = Run(a);
        int dugA = DugIn(a, new int2(-3, -3), new int2(9, 3));
        bool okA = ea.End == FarmEnd.Done && ea.Stop == FarmStop.AllTiles && dugA == 3 && a.Done == 3 && a.SizePlans.Count == 3
            && a.SizePlans[0] == "size plan k1 (k2 refused: 4 new > 3 left)" && a.SizePlans[2] == "size plan k1 (k2 refused: 4 new > 1 left)";
        var b = Game("hoe", 3, new float2(1f, -1f), new int2(0, 0), new int2(4, 0)); b.Request = 4;
        var eb = Run(b);
        int dugB = DugIn(b, new int2(-3, -3), new int2(7, 3));
        bool okB = eb.Stop == FarmStop.Requested && dugB == 4 && b.PressTimes.Count == 1 && b.SizePlans.Count == 1 && b.SizePlans[0] == "size plan k2 (k3 refused: 9 new > 4 left)" && b.Turned.Count == 2;
        var c = Game("hoe", 3, new float2(1f, -1f), new int2(0, 0), new int2(4, 0)); c.Request = 9;
        var ec = Run(c);
        bool okC = ec.Stop == FarmStop.Requested && DugIn(c, new int2(-3, -3), new int2(7, 3)) == 9 && c.PressTimes.Count == 1 && c.SizePlans.Count == 1 && c.SizePlans[0] == "size plan k3";
        if (!okA || !okB || !okC) Console.WriteLine($"  FF14 debug: a {Info(a)}\n  b {Info(b)}\n  c {Info(c)}");
        Program.Check(okA && okB && okC, $"FF14. never past the request: goal 3 + 2x2 -> {dugA} tiles by 1x1 presses {okA}; goal 4 + 3x3 -> {dugB} tiles by one 2x2 {okB}; goal 9 + 3x3 -> one 3x3 {okC}");
    }

    // FF15: an unripe plant beside the target -> 1x1 (the plant stays); a decorated target among dug tiles: k2 flattens in
    // the narrow reading, k1 has no target in it -> the tile skipped (FARM HOLD size plan none), nothing flattened
    static void FF15()
    {
        var a = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0));
        a.Crop(new int2(1, 1), false);
        var ea = Run(a);
        bool okA = ea.End == FarmEnd.Done && a.SizePlans.Count == 1 && a.SizePlans[0] == "size plan k1 (k2 refused: UnripeHarm unripe (1,1))"
            && a.At(new int2(1, 1)).Crop != 0 && a.UnripeDestroyedByTool == 0 && a.At(new int2(0, 0)).Top == FakeFarmGame.Top.Dug;
        var b = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0), new int2(4, 0));
        b.At(new int2(0, 0)).Decor = true;
        foreach (var p in new[] { new int2(1, 0), new int2(0, 1), new int2(1, 1) }) b.At(p).Top = FakeFarmGame.Top.Dug;
        var eb = Run(b);
        bool okB = Has(b.Log, "FARM HOLD: hoe at (0,0) [1/2] size plan none (k2 refused: Flatten (no ground to hoe) if the decoration at (0,0) is no target, k1 refused: None (no target) if the decoration at (0,0) is no target) — not pressed, tile skipped")
            && b.Flattened == 0 && !Has(b.GameEvents, "hoe (0,0)") && Has(b.GameEvents, "hoe (4,0) k2 Hoe") && b.Fails.Exists(f => f.StartsWith("(0,0) size", StringComparison.Ordinal));
        if (!okA || !okB) Console.WriteLine($"  FF15 debug: a {Info(a)}\n  b {Info(b)}");
        Program.Check(okA && okB, $"FF15. an unripe plant beside: '{(a.SizePlans.Count > 0 ? a.SizePlans[0] : "-")}', the plant kept {okA}; a decorated target over dug ground skipped, nothing flattened {okB}");
    }

    // FF16 (design 3.5): the area changes between the plan and the press —
    // (a) a 2x2 harvest of two ripe plants: another harvests the neighbour and sows it again first: held (Harvest ->
    //     unripe, Q2 a), planned again at 1x1, the target harvested, the seed kept (the target itself taken by another is
    //     the flow's own per-frame check: needs nothing, FF24-);
    // (b) a 2x2 hoe where a seed is planted at (1,1) first: held (HoeGround -> UnripeHarm), planned again at 1x1, a turn,
    //     the target dug, the plant kept, the tile not skipped;
    // (c) the sizer's recheck: the game's start elsewhere waits StartWait then holds; HoldMax holds skip; a size not the
    //     plan's holds; all right -> press
    static void FF16()
    {
        var a = Game("harvest", 2, new float2(-1f, 0f), new int2(0, 0));
        a.Crop(new int2(0, 0), true); a.Crop(new int2(1, 1), true);
        foreach (var p in new[] { new int2(1, 0), new int2(0, 1) }) a.At(p).Top = FakeFarmGame.Top.Dug;
        a.Events.Add((0.15f, x => x.Crop(new int2(1, 1), false)));
        var ea = Run(a);
        bool okA = ea.End == FarmEnd.Done && Has(a.Log, "FARM PRESS #1 harvest at (0,0) [1/1] R (0,0) k2 hold (recheck: Harvest -> unripe (1,1)) — not pressed, size planned again")
            && a.SizePlans.Count == 1 && a.SizePlans[0] == "size plan k1 (k2 refused: unripe (1,1))" && Has(a.GameEvents, "hoe (0,0) k1 Harvest")
            && a.At(new int2(0, 0)).Crop == 0 && a.At(new int2(1, 1)).Crop != 0 && a.UnripeDestroyedByTool == 0 && a.Flattened == 0;
        var b = Game("hoe", 2, new float2(-1f, 0f), new int2(0, 0));
        b.At(new int2(1, 1)).Top = FakeFarmGame.Top.Dug;
        b.Events.Add((0.15f, x => x.Crop(new int2(1, 1), false)));
        var eb = Run(b);
        bool okB = eb.End == FarmEnd.Done && Has(b.Log, "hold (recheck: HoeGround -> UnripeHarm unripe (1,1)) — not pressed, size planned again")
            && b.SizePlans.Count == 1 && b.SizePlans[0] == "size plan k1 (k2 refused: UnripeHarm unripe (1,1))" && b.Turned.Count == 1 && Has(b.GameEvents, "hoe (0,0) k1 Hoe")
            && b.At(new int2(1, 1)).Crop != 0 && b.UnripeDestroyedByTool == 0 && b.Fails.Count == 0;
        // (c)
        var sz = new AIFarmSizer(AIFarmRange.Purpose.Hoe);
        var tool = new AIFarmSizer.Tool { Read = true, Max = 2, Resizable = true, Var = 1, K = 2 };
        Func<int2, int, AIFarmRange.Cell[]> read = (s, k) => { var c = new AIFarmRange.Cell[k * k]; for (int i = 0; i < c.Length; i++) c[i] = new AIFarmRange.Cell { Ground = true }; return c; };
        Func<AIFarmRange.JudgeCtx> ctx = () => new AIFarmRange.JudgeCtx { Left = -1 };
        Func<AIToolSize.Turner.Obs> obs = () => default;
        var t = new int2(0, 0);
        bool c1 = sz.Size(t, tool, read, ctx, obs).Size == FarmSize.Ready && sz.HasPlan && sz.Current.K == 2;
        var r2 = read(sz.Current.S, 2);
        string w1, w2, w3, w4;
        var k1 = sz.Recheck(1.0f, tool, () => r2, ctx, true, new int2(5, 5), true, out w1); int h1 = sz.Holds;
        var k2 = sz.Recheck(1.3f, tool, () => r2, ctx, true, new int2(5, 5), true, out _);
        var k3 = sz.Recheck(1.55f, tool, () => r2, ctx, true, new int2(5, 5), true, out w2);
        bool c2 = k1 == FarmCheck.Wait && h1 == 0 && k2 == FarmCheck.Wait && k3 == FarmCheck.Hold && sz.Holds == 1 && !sz.HasPlan;
        sz.Size(t, tool, read, ctx, obs);
        bool c3 = sz.Recheck(2f, new AIFarmSizer.Tool { Read = true, Max = 2, Resizable = true, Var = 0, K = 1 }, () => r2, ctx, true, sz.Current.S, true, out w3) == FarmCheck.Hold && sz.Holds == 2;
        sz.Size(t, tool, read, ctx, obs);
        var k4 = sz.Recheck(3f, tool, () => r2, ctx, true, sz.Current.S, true, out _); int h4 = sz.Holds;
        var k5 = sz.Recheck(3f, tool, () => r2, ctx, true, sz.Current.S, false, out _);
        var k6 = sz.Recheck(3.6f, tool, () => r2, ctx, true, sz.Current.S, false, out w4);
        bool c4 = k4 == FarmCheck.Press && h4 == 2 && k5 == FarmCheck.Wait && k6 == FarmCheck.Skip && sz.Holds == 3;
        var fixedTool = new AIFarmSizer.Tool { Read = true, Max = 1, Resizable = false, Var = 254, K = 1 };
        var sf = new AIFarmSizer(AIFarmRange.Purpose.Hoe);
        bool c5 = sf.Size(t, fixedTool, read, ctx, obs).Size == FarmSize.Ready && !sf.HasPlan && sf.Recheck(0f, fixedTool, () => null, ctx, true, new int2(9, 9), false, out _) == FarmCheck.Press;
        bool okC = c1 && c2 && c3 && c4 && c5;
        if (!okA || !okB || !okC) Console.WriteLine($"  FF16 debug: a {Info(a)}\n  b {Info(b)}\n  c {c1} {c2} {c3} {c4} {c5} '{w1}' '{w2}' '{w3}' '{w4}'");
        Program.Check(okA && okB && okC, $"FF16. recheck: (a) the neighbour harvested and sown again by another first -> held, planned again 1x1, the target harvested, the seed kept {okA}; (b) a seed planted beside -> held, planned again 1x1, dug, the plant kept {okB}; (c) the sizer: start elsewhere waits {AIFmt.F(AIFarmSizer.StartWait, 1)}s then holds ('{w2}'), the size not the plan's holds, {AIFarmSizer.HoldMax} holds skip, a 1x1 tool as before {okC}");
    }

    // FF42 (design 6.2, first round of the property checks): random small worlds (floors, rails, decorations, objects,
    // diggable objects, doors, unripe and ripe plants, dug ground) x hoes of size 2-5 x hoe / harvest x 20 / 60 / 144 fps,
    // the decoration and object readings of the fake both ways: no rail, floor or diggable object taken, no unripe plant
    // destroyed, nothing flattened, no tile by a door dug, no more dug than the request, no turn seen odd, every press at
    // its plan's size, every run ended
    static void FF42()
    {
        int scenes = 400, ended = 0, harm = 0, doorDug = 0, over = 0, odd = 0, wrongK = 0, pressed = 0, turned = 0, smaller = 0, skipped = 0, holds = 0;
        string first = null;
        float[] fps = { 20f, 60f, 144f };
        for (int seed = 1; seed <= scenes; seed++)
        {
            var r = new Random(seed * 31 + 7);
            string act = r.Next(3) == 0 ? "harvest" : "hoe";
            int max = 2 + r.Next(4);
            var g = new FakeFarmGame { Act = act, ToolMax = max, Sender = new InputSenderModel { Lead = 2 }, DecorIgnored = r.Next(2) == 0, ObjectIgnored = r.Next(2) == 0 };
            var targets = new List<int2>();
            for (int x = -4; x <= 4; x++) for (int y = -4; y <= 4; y++)
            {
                var p = new int2(x, y); var c = g.At(p); int k = r.Next(100);
                if (k < 8) c.Top = FakeFarmGame.Top.Floor;
                else if (k < 13) c.Top = FakeFarmGame.Top.Rail;
                else if (k < 25) c.Top = FakeFarmGame.Top.Dug;
                else if (k < 32) g.Crop(p, false);
                else if (k < 40) g.Crop(p, true);
                if (c.Top == FakeFarmGame.Top.Ground || c.Top == FakeFarmGame.Top.Dug)
                {
                    int e = r.Next(100);
                    if (e < 6) c.Decor = true;
                    else if (e < 9) { c.Object = true; g.Blocked.Add(p); }
                    else if (e < 11) c.DigObject = true;
                }
            }
            if (r.Next(2) == 0) { var d = new int2(r.Next(-3, 4), r.Next(-3, 4)); g.Doors.Add(d); g.At(d).Object = true; g.Blocked.Add(d); }
            for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++)
            {
                var p = new int2(x, y); var c = g.At(p);
                bool want = act == "hoe" ? c.Top == FakeFarmGame.Top.Ground && c.Crop == 0 && !c.Object : c.Crop != 0 && c.Ripe && !c.Root;
                if (want && targets.Count < 4) targets.Add(p);
            }
            if (targets.Count == 0) { targets.Add(new int2(0, 0)); var c0 = g.At(new int2(0, 0)); c0.Top = FakeFarmGame.Top.Ground; c0.Crop = 0; c0.Ripe = false; c0.Object = false; c0.Decor = false; c0.DigObject = false; g.Blocked.Remove(new int2(0, 0)); if (act == "harvest") g.Crop(new int2(0, 0), true); }
            g.Tiles.AddRange(targets);
            if (act == "hoe" && r.Next(2) == 0) g.Request = 1 + r.Next(8);
            g.Body = (float2)targets[0] + new float2(r.Next(2) == 0 ? -1f : 1f, 0f);
            var before = new Dictionary<int2, FakeFarmGame.Tile>();
            for (int x = -8; x <= 8; x++) for (int y = -8; y <= 8; y++) before[new int2(x, y)] = g.At(new int2(x, y)).Copy();
            var end = g.Run(new FlowView(g.Tiles.Count), fps[seed % 3], 40f, seed % 5 == 0 ? new Random(seed) : null);
            if (end.Kind == FarmActKind.Finish) ended++;
            int sceneHarm = g.FloorDugUp + g.RailTakenUp + g.DigObjectBroken + g.UnripeDestroyedByTool + g.Flattened;
            harm += sceneHarm;
            int dug = 0, byDoor = 0;
            foreach (var kv in before)
            {
                var now = g.At(kv.Key);
                if (kv.Value.Top != FakeFarmGame.Top.Ground || now.Top != FakeFarmGame.Top.Dug) continue;
                dug++;
                foreach (var d in g.Doors) if (math.abs(kv.Key.x - d.x) <= 1 && math.abs(kv.Key.y - d.y) <= 1) byDoor++;
            }
            doorDug += byDoor;
            if (g.Request > 0 && dug > g.Request) over++;
            if (Has(g.Log, "size odd")) odd++;
            foreach (var pk in g.PressK) if (pk.k != pk.plan) wrongK++;
            if (g.PressTimes.Count > 0) pressed++;
            if (g.Turned.Count > 0) turned++;
            if (g.SizePlans.Exists(s => s.Contains("refused"))) smaller++;
            if (Has(g.Log, "size plan none")) skipped++;
            if (Has(g.Log, "hold (recheck")) holds++;
            if (first == null && (sceneHarm > 0 || byDoor > 0 || g.Request > 0 && dug > g.Request || end.Kind != FarmActKind.Finish || g.PressK.Exists(pk => pk.k != pk.plan)))
                first = $"seed {seed} {act} max {max} request {g.Request} decorIgnored {g.DecorIgnored} objectIgnored {g.ObjectIgnored} harm {sceneHarm} byDoor {byDoor} dug {dug} end {end}: {Info(g)}";
        }
        Console.WriteLine($"  FF42 info: {scenes} scenes — ended {ended}, pressed {pressed}, turned {turned}, a smaller size {smaller}, no size (skipped) {skipped}, held at the recheck {holds}");
        if (first != null) Console.WriteLine($"  FF42 first bad: {first}");
        bool covered = pressed > 100 && turned > 20 && smaller > 20 && skipped > 0;
        Program.Check(ended == scenes && harm == 0 && doorDug == 0 && over == 0 && odd == 0 && wrongK == 0 && covered,
            $"FF42. random worlds (sizes 2-5, hoe / harvest, both readings): harm {harm} (rail / floor / object / unripe / flatten), dug by a door {doorDug}, over the request {over}, odd turns {odd}, presses off their plan's size {wrongK}, ended {ended}/{scenes}; covered {covered}");
    }

    // FF43: the FarmSkill wiring (source pins, short) — the size stage through AIFarmSizer with the extras read, the turns
    // through AIFarmTurn, the recheck before the hold-back, the plan on the press line, the rail read's one place
    static void FF43()
    {
        string src = Src("AIFarm.cs"), skills = Src("AIFarm.Skills.cs"), fl = Src("Core/AIFarmFlow.cs"), cmd = Src("AIBody.Commands.cs"), tr = Src("AITileReader.cs");
        bool flow = fl.Contains("var check = g.Recheck(now);\n        if (check == FarmCheck.Wait) return FarmAct.Aimed(false);\n        if (check == FarmCheck.Hold) { TileAt = now; return FarmAct.Aimed(false); }\n        if (check == FarmCheck.Skip) return Next(g, now);\n        // farmfix B")
            && fl.Contains("if (g.HoldBack()) return Next(g, now);\n        Presses++;");
        bool skill = skills.Contains("var st = sz.Size(t, ht, (s, k) => { using (AIFrameProf.S(\"farm.size\")) return PressRead(server, player, s, k); }, () => { using (AIFrameProf.S(\"farm.size\")) return PressCtx(server, player, t, ht.Max); }, () => AIFarmTurn.Obs(server, sz.Asked, now, _lastPressAt));") && skills.Contains("try { return AIFarm.ReadRange(server, player, s, k, PressRemovable, true); }")
            && skills.Contains("if (st.Drop) AIFarmTurn.Drop(\"크기가 이미 맞음\", now);")
            && skills.Contains("c = _sizer.Recheck(now, ht, read, () => { using (AIFrameProf.S(\"farm.recheck\")) return PressCtx(server, player, t, ht.Max); }, r.GameStartRead, r.GameStart, r.GameCanPlace, out why);")
            && skills.Contains("if (_sizer != null && _sizer.HasPlan && _rangeExact) _rangeNote += $\" | {_sizer.Current.Note}\";")
            && skills.Contains("if (_flow.PressAt >= 0f) _lastPressAt = _flow.PressAt;")
            && skills.Contains("if (_sizer != null && _sizer.Turning) AIFarmTurn.Drop(\"다음 칸으로 감\", _now);\n        _sizer?.NewTile();")
            && skills.Contains("if (!RangeAct) return FarmSize.Ready;   // a hit, planting by hand: no area");
        bool reads = src.Contains("cell.Rail = top.tileType == TileType.rail;") && src.Contains("cell.Immune = c.HasImmune;")
            && src.Contains("var ex = extras ? AIFarmCellRead.Read(w, p, s, k) : null;")
            && src.Contains("return new AIFarmSpotField(new FallbackField(AIFarmCellRead.Doors(w, s, k), AIFarmCellRead.Objects(w, p, s, k)), AIFarmPlotBook.Spots(w, p, AIBody.TileOf(AIBody.Pos(w, p))));")
            && cmd.Contains("public static class AIFarmTurn") && tr.Contains("public static class AIFarmCellRead") && tr.IndexOf("public static class AIFarmCellRead", StringComparison.Ordinal) > tr.IndexOf("public static class AIWallData", StringComparison.Ordinal);
        Program.Check(flow && skill && reads, $"FF43. wiring: the flow's recheck before the hold-back {flow}; FarmSkill's size stage = AIFarmSizer (extras read, AIFarmTurn, the plan on the press line) {skill}; the reads (RL / IM in ReadRange, the extras and doors in AIFarmCellRead after AIWallData, the field rule) {reads}");
    }

    // FF45 (12-20 live run): fixed 1x1 tool start guard prevents pressing onto stale previous tile (DIFFERS),
    // and ExcludePeerClaimed splits farm tiles across concurrent AIs without breaking explicit fallback.
    static void FF45()
    {
        var guard = new AIFarmFixedStartGuard();
        var target = new int2(-4, -8);
        var stale = new int2(-3, -7);
        bool g0 = guard.Check(1.0f, target, false, stale, false, out _) == FarmCheck.Press;
        bool g1 = guard.Check(1.0f, target, true, stale, true, out _) == FarmCheck.Wait && guard.Holds == 0;
        bool g2 = guard.Check(1.3f, target, true, stale, true, out _) == FarmCheck.Wait && guard.Holds == 0;
        bool g3 = guard.Check(1.55f, target, true, stale, true, out string w1) == FarmCheck.Hold && guard.Holds == 1 && !string.IsNullOrEmpty(w1);
        bool gMatch = guard.Check(2.0f, target, true, target, true, out _) == FarmCheck.Press;
        bool gCan0Wait = guard.Check(2.0f, target, true, target, false, out _) == FarmCheck.Wait;
        bool gCan0Hold = guard.Check(2.6f, target, true, target, false, out _) == FarmCheck.Hold && guard.Holds == 2;
        bool gSkipWait = guard.Check(3.0f, target, true, stale, true, out _) == FarmCheck.Wait;
        bool gSkip = guard.Check(3.6f, target, true, stale, true, out _) == FarmCheck.Skip && guard.Holds == 3;
        guard.NewTile();
        bool gReset = guard.Holds == 0 && guard.Check(4.0f, target, true, target, true, out _) == FarmCheck.Press;

        var all = new List<int2> { new int2(-4, -7), new int2(-4, -6), new int2(-4, -8), new int2(-2, -5) };
        var peer = new HashSet<int2> { new int2(-4, -7), new int2(-4, -6), new int2(-4, -8) };
        var split = AIFarmPlotOrder.ExcludePeerClaimed(all, peer, allowAllExcluded: false);
        var only3 = new List<int2> { new int2(-4, -7), new int2(-4, -6), new int2(-4, -8) };
        var autoEmpty = AIFarmPlotOrder.ExcludePeerClaimed(only3, peer, allowAllExcluded: true);
        var explicitFallback = AIFarmPlotOrder.ExcludePeerClaimed(only3, peer, allowAllExcluded: false);
        var singleAi = AIFarmPlotOrder.ExcludePeerClaimed(all, null, allowAllExcluded: true);
        bool peerOk = split.Count == 1 && split[0].Equals(new int2(-2, -5))
            && autoEmpty.Count == 0
            && explicitFallback.Count == 3
            && singleAi.Count == 4;

        string skills = Src("AIFarm.Skills.cs"), farm = Src("AIFarm.cs");
        bool wire = skills.Contains("_fixedGuard.Check(now, logStart, fr.GameStartRead, fr.GameStart, fr.GameCanPlace, out why)")
            && skills.Contains("_fixedGuard.NewTile();")
            && skills.Contains("AIFarm.RegisterActiveSkill(AIAgent.Cur?.Id, this);")
            && skills.Contains("AIFarm.UnregisterActiveSkill(this);")
            && farm.Contains("AIFarmHoeRule.SameForMode(RuleStamp(a), RuleStamp(b), mode)")
            && farm.Contains("ExcludePeerClaimedForMe(");

        Program.Check(g0 && g1 && g2 && g3 && gMatch && gCan0Wait && gCan0Hold && gSkipWait && gSkip && gReset && peerOk && wire,
            $"FF45. fixed-start guard (g0={g0},wait={g1}/{g2},hold={g3},match={gMatch},can0={gCan0Wait}/{gCan0Hold},skip={gSkipWait}/{gSkip},reset={gReset}), peer claims ({peerOk}), wiring ({wire})");
    }
    static string Src(string file) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", file); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
}
