using System;
using System.Collections.Generic;
using System.Linq;

// WM-D: the one door of the places in danger (Core/AIWayMemory.Danger.cs) — none is kept inside the main base whoever notes it, one the base
// grows over is let go, and outside the base the far exploration and the gathering hold what they held with memories of their own.
public static class DangerMemoryTests
{
    static readonly FightSpotParams F = FightSpotParams.Default;

    public static void Run() { InsideIsNeverKept(); BaseGrows(); PushedAsBefore(); FightAsBefore(); Told(); MainBoundary(); OneDoor(); }

    static void InsideIsNeverKept()
    {
        var m = new AIWayMemory { InMain = (x, y) => x < 20f };
        bool none = m.NoteFlight(5f, 0f, CombatFleeCause.Boss, 1f, F) == null && m.NoteDown(6f, 0f, 2f, F) == null && m.NotePushed(7, 0, 2, null, 3f, 0) == null;
        m.NoteFight(4f, 8f, 0f);
        Program.Check(none && m.FledSpots.Count == 0 && m.Pushed(4f).Count == 0 && !m.FightPlace(4f, 15f, -99f, out _, out _) && !m.HasSay,
            "WM-D a flight, a down, a push back and a fight inside the main base: none is kept, whoever notes it");
    }

    static void BaseGrows()
    {
        float edge = 20f; int let = 0;
        var m = new AIWayMemory { InMain = (x, y) => x < edge, Released = r => { if (r.ReleasedBy == "base") let++; } };
        m.NoteFlight(30f, 0f, CombatFleeCause.Boss, 1f, F); m.NoteDown(60f, 0f, 1f, F); m.NotePushed(31, 0, 2, null, 1f, 0); m.NotePushed(61, 0, 2, null, 1f, 0); m.NoteFight(2f, 32f, 0f);
        bool kept = m.FledSpots.Count == 2 && m.Pushed(2f).Count == 2 && m.FightPlace(3f, 15f, -99f, out _, out _);
        edge = 40f; m.ExpireFled(3f, F);
        Program.Check(kept && let == 1 && m.FledSpots.Count == 1 && m.FledSpots[0].Ev.Fled.X == 60f && m.Pushed(3f).Count == 1 && !m.FightPlace(3f, 15f, -99f, out _, out _),
            "WM-D the base grows over kept places: those are let go, the ones still outside stay");
        edge = 20f; Program.Check(m.FledSpots.Count == 1 && m.Pushed(3f).Count == 1 && !m.FightPlace(3f, 15f, -99f, out _, out _), "WM-D let go for good: they do not come back when the base shrinks");
        m.DropTimeCapped();
        Program.Check(m.FledSpots.Count == 0 && m.Pushed(3f).Count == 0, "WM-D the member leaves the world: nothing of it is carried over");
    }

    // the pushes back and the blocked spots in two lists grow, hold and are told as in the one list before
    static void PushedAsBefore()
    {
        var rnd = new Random(7); bool same = true; int steps = 0;
        for (int round = 0; round < 200; round++)
        {
            var one = new List<FarBlock>(); var walls = new List<FarBlock>(); var m = new AIWayMemory(); float now = 100f;
            for (int i = 0; i < 12; i++)
            {
                now += (float)rnd.NextDouble() * (rnd.Next(5) == 0 ? 900f : 40f); int x = rnd.Next(-90, 90), y = rnd.Next(-20, 20), dir = rnd.Next(8); bool fled = rnd.Next(2) == 0;
                var a = FarExploreRules.AddBlock(one, x, y, dir, fled, now, i);
                var b = fled ? m.NotePushed(x, y, dir, walls, now, i) : FarExploreRules.AddBlock(walls, x, y, dir, false, now, i, m.Pushed(now));
                var both = walls.Concat(m.Pushed(now)).ToList(); FarExploreRules.Forget(both, now);
                string S(IEnumerable<FarBlock> l) => string.Join(" ", l.Where(s => now < s.Until).Select(s => $"{s.X},{s.Y},{s.Mult},{s.Until:F2},{s.Fled}").OrderBy(s => s, StringComparer.Ordinal));
                string X(IReadOnlyList<FarBlock> l) => string.Join(" ", FarExploreRules.Experience((0, 0), new (int x, int y, long unix, string by)[0], l).Select(e => $"{e.Dir}:{e.FledN},{e.BlockN},{e.FledAt},{e.BlockAt}"));
                var end = new[] { new FarEnd(x + 9, y, 5), new FarEnd(300, 0, 50) };
                same &= a.Mult == b.Mult && a.Until == b.Until && b.Fled == fled && S(one) == S(both) && X(one) == X(both)
                    && FarExploreRules.Settle(end, 0, false, new FarZone[0], null, one, now).Left.Count == FarExploreRules.Settle(end, 0, false, new FarZone[0], null, both, now).Left.Count;
                steps++;
            }
        }
        Program.Check(same && steps == 2400, "WM-D outside the base a push back kept here holds as before: how far it grows with the blocked spots about it, the ends it leaves out, what is told of its direction");
        var p = new AIWayMemory(); p.NotePushed(0, 9, 2, null, 0f, 0);
        var zone = p.Pushed(1f).Select(b => new FarZone(b.X, b.Y, FarExploreRules.BlockTiles, FarZoneKind.Block)).ToArray();
        var up = FarExploreRules.Settle(new FarEnd[0], 0, false, zone, null, p.Pushed(1f), 1f);
        Program.Check(up.Kind == FarSettleKind.SearchAgain && up.Level == 1 && FarExploreRules.ZonesAt(zone, 1).Length == 0 && p.FledSpots.Count == 0,
            "WM-D no end left because of a push back alone: its zone is the first given up; the other walks do not keep out of it");
    }

    static void FightAsBefore()
    {
        var m = new AIWayMemory { InMain = (x, y) => x < 0f };
        m.NoteFight(10f, 5f, 6f); m.NoteFight(9f, 7f, 7f); m.NoteFight(10f, 8f, 8f);
        bool first = m.FightPlace(24.9f, 15f, -99f, out float x, out float y) && x == 5f && y == 6f;
        bool over = !m.FightPlace(25f, 15f, -99f, out _, out _), won = !m.FightPlace(11f, 15f, 9.5f, out _, out _);
        m.NoteFight(12f, 1f, 2f); bool later = m.FightPlace(13f, 15f, -99f, out x, out y) && x == 1f && y == 2f;
        m.NoteFight(14f, -3f, 0f); bool home = !m.FightPlace(14f, 15f, -99f, out _, out _);
        Program.Check(first && over && won && later && home, "WM-D the place of a fight: the later note wins, 15 s, none once every foe was seen dead, none when it went on into the main base");
    }

    static void Told()
    {
        var e = new[] { new FarEvent { Kind = "pick", X = 1 }, new FarEvent { Kind = "fled", X = 2 }, new FarEvent { Kind = "down", X = 3 }, new FarEvent { Kind = "fled", X = 30 }, new FarEvent { Kind = "blocked", X = 4 } };
        Program.Check(string.Join(" ", FarExploreRules.Told(e, (x, y) => x < 20).Select(v => v.Kind + v.X)) == "pick1 fled30 blocked4", "WM-D the direction's model is not told of a flight or a down inside the main base");
    }

    // a memory of danger with a range check of its own is how one was missed (the far exploration's pushes back, 2026-12-27)
    static void MainBoundary()
    {
        var bases = new[] { new ShareBase("base", true, 0, 0) };
        bool? Area(ShareBase b, float x, float y) => x <= 40;
        bool? Within(ShareBase b, float x, float y, int m) => x <= 40 + m;
        bool InRange(float x, float y, int m) => AIShareBases.InMainWithin(bases, x, y, m, 20f, Area, Within);
        var mem = new AIWayMemory { InMainWithin = InRange };
        Program.Check(mem.NearBase(48, 0, 8) && !mem.NearBase(49, 0, 8)
            && AIShareBases.CanTidyAt(bases, 48, 0, 8, 20f, Area, Within)
            && !AIShareBases.CanTidyAt(bases, 49, 0, 8, 20f, Area, Within),
            "WM-D main range margin agrees with bag tidy at 8 and 9 tiles");
        Program.Check(AIShareBases.InMainWithin(bases, 28, 0, 8, 20f, null, null)
            && !AIShareBases.InMainWithin(bases, 29, 0, 8, 20f, null, null)
            && !new AIWayMemory { InMain = (x, y) => true }.NearBase(0, 0, 8),
            "WM-D circular fallback uses R+8 only when the shared range is unavailable");
    }

    static void OneDoor()
    {
        string Src(string f) => NoProgressTests.Src(f);
        var own = new[] { "AIFarExplore.cs", "AIBrain.GatherScript.cs", "AIBrain.MoveScript.cs", "AIBrain.NoneScript.cs", "AIBrain.StepScript.cs", "AIBrain.CombatScript.cs", "Core/AIFarExplore.cs", "Core/AIGatherScript.cs", "Core/AIMoveRun.cs", "Core/AINoneScript.cs" }
            .Where(f => Src(f).Contains("InMainBase(")).ToList();
        Program.Check(own.Count == 0, "WM-D whether a place in danger is in the main base is asked of the danger memory (AIWayLayer.Memory.InBase / Home), not by each activity: note the place through Core/AIWayMemory.Danger.cs instead — " + string.Join(", ", own));
        string fe = Src("AIFarExplore.cs"), gs = Src("AIBrain.GatherScript.cs"), way = Src("AIWayLayer.Memory.cs");
        Program.Check(way.Contains("internal static bool InBase(float x, float y) => AIShare.InMainBase(x, y);") && fe.Contains("way.NotePushed(me.x, me.y, dir, s.Book.Blocks, now, Unix)") && !fe.Contains("AddBlock(s.Book.Blocks, x, y, dir, true")
            && gs.Contains("AIWayLayer.Memory.Of()?.FightPlace(now, 15f, AICombatChoices.AllKilledAt, out fight.x, out fight.y) ?? false;"),
            "WM-D wiring: the pushes back and the fight's place are noted to and read from the danger memory");
        Program.Check(new[] { "Core/AIGatherScript.cs", "Core/AIMoveRun.cs", "Core/AINoneScript.cs" }.All(f => Src(f).Contains("LeaveOutNearEnemy(r, now, P.AvoidSeconds)") && !Src(f).Contains("P.AvoidSeconds, DeferKind.EnemyNear")),
            "WM-D wiring: a target near an enemy is left out through the one function that keeps nothing inside the main base");
    }
}
