using System;
using System.Collections.Generic;
using System.IO;

// 기지 자원 동기화 K2a (2026-11-14, design.md 개정 1 R7 · 4-4 #43~47): every base test calls AIShareBases.InBase, and the results are
// the ones before. BSTB-same compares each function with a copy of its code at the base commit 8b68029a (below, Old*) on grids
// round overlapping bases; BSTB-wiring pins the call sites.
public static class BaseJudgeTests
{
    // ---- the code at 8b68029a (Core/AIShareRules.cs:350-398, Core/AIShareClaims.cs:724-740, Core/AIWorldBases.cs:103-109, AIShare.cs:316-319)
    static int OldIndexAt(IList<ShareBase> bases, float x, float y, float r = AIShareBases.R)
    {
        int best = -1; float bd = 0f;
        if (bases == null) return -1;
        for (int i = 0; i < bases.Count; i++)
        {
            var b = bases[i];
            float d = (x - b.X) * (x - b.X) + (y - b.Y) * (y - b.Y);
            if (d > r * r) continue;
            if (best < 0 || d < bd || d == bd && b.Main && !bases[best].Main) { best = i; bd = d; }
        }
        return best;
    }
    static bool OldInMain(IList<ShareBase> bases, float x, float y, float r = AIShareBases.R) { var m = AIShareBases.Main(bases); return AIShareRules.InRadius(x, y, m.X, m.Y, r); }
    static ShareBase OldStanding(IList<ShareBase> bases, float x, float y) { int i = OldIndexAt(bases, x, y); return i >= 0 ? bases[i] : AIShareBases.Main(bases); }
    static bool OldDepositBase(IList<ShareBase> bases, bool hasStation, int sx, int sy, float mx, float my, out ShareBase b)
    {
        int i = hasStation ? OldIndexAt(bases, sx, sy) : -1;
        if (i < 0) i = OldIndexAt(bases, mx, my);
        b = i >= 0 ? bases[i] : default;
        return i >= 0;
    }
    static float Dist(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
    static bool OldInAnyBase(AIWorldBaseSet s, float px, float py, float r)
    {
        var mb = s.MainBase();
        if (Dist(px, py, mb.x, mb.y) <= r) return true;
        foreach (var o in s.Outposts) if (Dist(px, py, o.X, o.Y) <= r) return true;
        return false;
    }
    // AIShare.MemberRow: d = (int)Math.Round(math.distance(pos.xz, base)); "기지 N칸" while d <= BaseChestRadius
    static bool OldWordsInBase(float x, float y, int bx, int by)
    {
        float dx = x - bx, dy = y - by;
        int d = (int)Math.Round((float)Math.Sqrt(dx * dx + dy * dy));
        return d <= AIShareRules.BaseChestRadius;
    }

    public static void Run()
    {
        var sets = new List<List<ShareBase>>
        {
            new List<ShareBase> { new ShareBase("base", true, 0, 0), new ShareBase("tile:25,5", false, 25, 5), new ShareBase("tile:-10,30", false, -10, 30), new ShareBase("tile:30,0", false, 30, 0) },   // overlapping
            new List<ShareBase> { new ShareBase("tile:20,0", false, 20, 0), new ShareBase("base", true, 0, 0) },   // a tie: main first though listed second
            new List<ShareBase> { new ShareBase("tile:5,5", false, 5, 5) },   // no main listed: Main() is the core
            new List<ShareBase>(),
        };
        int n = 0, bad = 0; var first = new List<string>();
        void Same(bool ok, string what) { n++; if (!ok) { bad++; if (first.Count < 6) first.Add(what); } }
        foreach (var bases in sets)
            for (float x = -45f; x <= 65f; x += 0.5f)
                for (float y = -35f; y <= 60f; y += 0.5f)
                {
                    int i = AIShareBases.IndexAt(bases, x, y), oi = OldIndexAt(bases, x, y);
                    Same(i == oi, $"IndexAt ({x},{y}) {i} vs {oi}");
                    Same(AIShareBases.IndexAt(bases, x, y, 12f) == OldIndexAt(bases, x, y, 12f), $"IndexAt r12 ({x},{y})");
                    Same(AIShareBases.InAny(bases, x, y) == oi >= 0, $"InAny ({x},{y})");
                    Same(AIShareBases.At(bases, x, y, out var b1) == oi >= 0 && (oi < 0 || b1.Id == bases[oi].Id), $"At ({x},{y})");
                    Same(AIShareBases.InMain(bases, x, y) == OldInMain(bases, x, y) && AIShareBases.InMain(bases, x, y, 12f) == OldInMain(bases, x, y, 12f), $"InMain ({x},{y})");
                    Same(AIShareBases.Standing(bases, x, y).Id == OldStanding(bases, x, y).Id, $"Standing ({x},{y})");
                    Same(AIShareBases.SameBase(bases, x, y, 3f, 4f) == (oi >= 0 && oi == OldIndexAt(bases, 3f, 4f)), $"SameBase ({x},{y})");
                    int sx = (int)Math.Floor(x), sy = (int)Math.Floor(y);
                    bool nb = AIShareBases.DepositBase(bases, true, sx, sy, y, x, out var db), ob = OldDepositBase(bases, true, sx, sy, y, x, out var odb);
                    Same(nb == ob && (!nb || db.Id == odb.Id), $"DepositBase ({sx},{sy})");
                    var m = AIShareBases.Main(bases);
                    Same(AIShareBases.InBase(m, x, y, AIShareBases.WordsRadius) == OldWordsInBase(x, y, m.X, m.Y), $"MemberRow words ({x},{y})");
                }
        // the deposit chest: the radius overload (as before) = the base's own judgement, on random chest spots
        var rnd = new Random(20261114);
        foreach (var bases in sets)
            foreach (var b in bases)
                for (int k = 0; k < 300; k++)
                {
                    var spots = new List<ShareChestSpot>();
                    for (int j = 0; j < 6; j++)
                    {
                        int cx = b.X + rnd.Next(-26, 27), cy = b.Y + rnd.Next(-26, 27);
                        spots.Add(new ShareChestSpot { Key = $"chest:{cx},{cy}", X = cx, Y = cy, Known = rnd.Next(5) > 0, Route = rnd.Next(5) > 0, Opened = rnd.Next(2) == 0, Free = rnd.Next(4), Slots = 18, HasItem = rnd.Next(3) == 0 ? rnd.Next(1, 40) : 0 });
                    }
                    float fx = b.X + rnd.Next(-15, 16), fy = b.Y + rnd.Next(-15, 16);
                    var a = AIShareClaims.DepositChest(spots, (x, y) => AIShareRules.InRadius(x, y, b.X, b.Y, AIShareRules.BaseChestRadius), fx, fy, 20);   // the base commit's radius (its overload gone, 기지범위-판정-통일)
                    var c = AIShareClaims.DepositChest(spots, (x, y) => AIShareBases.InBase(b, x, y), fx, fy, 20);
                    Same(a?.Key == c?.Key, $"DepositChest {b.Id} #{k} {a?.Key} vs {c?.Key}");
                }
        // the memory side: AIWorldBaseSet.InAnyBase (the base chests of AIBase.BaseChests: tiles; floats too)
        var ws = new AIWorldBaseSet { MainSet = true };
        ws.Main.X = -3; ws.Main.Y = 4; ws.Outposts.Add(new WorldBaseEntry { X = 18, Y = 9 }); ws.Outposts.Add(new WorldBaseEntry { X = -30, Y = -25 });
        var unset = new AIWorldBaseSet(); unset.Outposts.Add(new WorldBaseEntry { X = 40, Y = 40 });
        foreach (var s in new[] { ws, unset })
            for (float x = -60f; x <= 65f; x += 0.25f)
                for (float y = -50f; y <= 65f; y += 1f)
                {
                    Same(s.InAnyBase(x, y, AIShareRules.BaseChestRadius) == OldInAnyBase(s, x, y, AIShareRules.BaseChestRadius), $"InAnyBase ({x},{y})");
                    Same(s.InAnyBase(x, y, 7f) == OldInAnyBase(s, x, y, 7f), $"InAnyBase r7 ({x},{y})");
                }
        Program.Check(bad == 0 && n > 300000, $"BSTB-same. the one judgement (AIShareBases.InBase) gives the base commit's results: IndexAt (r 20 / 12) · InAny · At · InMain · Standing · SameBase · DepositBase · the members row's words · DepositChest · AIWorldBaseSet.InAnyBase on {n} cases, overlapping bases, a tie, no main listed, none{(bad > 0 ? $" — {bad} differ: {string.Join(" | ", first)}" : "")}");

        // BSTB-wiring: the call sites go through InBase
        string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p) : ""; }
        string rules = Src("Core/AIShareRules.cs"), claims = Src("Core/AIShareClaims.cs"), world = Src("Core/AIWorldBases.cs"), share = Src("AIShare.WorldBoard.cs"), stock = Src("Core/AIBaseStock.cs");
        Program.Check(rules.Contains("public static int IndexAt(IList<ShareBase> bases, float x, float y, float r = R) => IndexAt(bases, x, y, r, Area);") && rules.Contains("if (!(area?.Invoke(b, x, y) ?? AIShareRules.InRadius(x, y, b.X, b.Y, r))) continue;") && rules.Contains("public static bool InMain(IList<ShareBase> bases, float x, float y, float r = R) => InBase(Main(bases), x, y, r);")
            && !claims.Contains("float baseX, float baseY, float radius") && claims.Contains("!inBase(c.X, c.Y)")
            && world.Contains("if (AIShareBases.InBase(new ShareBase(MainId, true, mb.x, mb.y), px, py, r)) return true;")
            && Src("AIShare.Deposits.cs").Contains("AIShareClaims.DepositChest(spots, (x, y) => AIShareBases.InBase(b, x, y), fromX, fromY, StackOf(item), full)")
            && share.Contains("AIShareBases.InBase(AIShareBases.Main(SharedBases()), pos.x, pos.z, AIShareBases.WordsRadius)") && !share.Contains("d <= AIShareRules.BaseChestRadius ?")
            && stock.Contains("int i = area == null ? AIShareBases.IndexAt(bases, x, y, r)"),
            "BSTB-wiring. IndexAt · InMain · DepositChest (the base's judgement at DepositChestIn) · InAnyBase · the members row · AIBaseStock.BaseOf call InBase");
    }
}
