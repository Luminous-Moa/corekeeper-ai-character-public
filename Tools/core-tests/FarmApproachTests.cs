using System;
using System.IO;

// farmrange 6 (2026-11-14, work/2026-11/2026-11-14-밭일구기멈춤/farmrange-impl-3.md): Core/AIFarmApproach — the walk and
// the aim clock of FarmSkill. base-20261114e live run (evidence-live14e/seg-k-fw1.log): the body stood 1.41 tiles from
// the water tile; each tick it walked again (1.41 > Reach 1.2), the navigator arrived at once (the stand tile within its
// 0.45 tolerance), and the 0.25 s aim clock was reset on each arrival: no press in 320 s. The tick loop of FarmSkill is
// replayed here with the navigator's answer given (Arrived at once / Moving then Arrived).
public static class FarmApproachTests
{
    // one tile's ticks: off (distance in tiles, cmax), the navigator arrives at once when movingTicks = 0; returns the
    // time of the press (-1 = none within secs) and how many walks were started
    static float Replay(float off, int movingTicks, float arriveOff, float secs, out int walks, bool oldRule = false)
    {
        var a = new AIFarmApproach(); a.NewTile();
        float tileAt = 0f, dt = 1f / 60f; walks = 0; bool navOn = false; int moving = 0;
        for (float now = 0f; now < secs; now += dt)
        {
            bool need = oldRule ? off > AIFarmApproach.Reach : a.NeedWalk(off);
            if (need)
            {
                if (!navOn) { navOn = true; walks++; moving = movingTicks; }
                if (moving > 0) { moving--; a.Moving(); continue; }   // Moving: this tick walks
                navOn = false; off = arriveOff;
                bool ok = a.Arrive(off, out bool reAim);
                if (!ok) return -2f;
                if (oldRule || reAim) tileAt = now;   // farmrange 5 reset the clock on every arrival
            }
            else if (navOn) { navOn = false; if (a.Arrive(off, out bool r2) && r2) tileAt = now; }
            if (now - tileAt < 0.25f) continue;
            return now;   // the press
        }
        return -1f;
    }

    public static void Run()
    {
        // FA1: the live loop — 1.41 tiles away, the navigator arrives at once: one walk, the press at 0.25 s
        float t1 = Replay(1.41f, 0, 1.41f, 10f, out int w1);
        float told = Replay(1.41f, 0, 1.41f, 10f, out int wOld, oldRule: true);
        Program.Check(t1 >= 0.24f && t1 <= 0.27f && w1 == 1 && told < 0f && wOld > 500,
            $"FA1. 1.41 tiles away, arrival at once: pressed at {t1:F2}s after {w1} walk (farmrange 5's rule: no press in 10 s, {wOld} walks)");
        // FA2: a real walk (Moving 60 ticks) then arrival 1.0 away: the aim is held again once, the press 0.25 s after
        float t2 = Replay(5f, 60, 1.0f, 10f, out int w2);
        Program.Check(t2 >= 1.0f + 0.24f && t2 <= 1.0f + 0.30f && w2 == 1, $"FA2. a walk that moved, then arrival: pressed {t2:F2}s (arrival ~1.0s + 0.25s), 1 walk");
        // FA3: arrival still too far (1.6 > 1.5): the tile is given up, as before
        Program.Check(Replay(5f, 10, 1.6f, 10f, out _) == -2f, "FA3. arrival more than Reach + 0.3 away: not reached (the tile is skipped)");
        // FA4: thresholds: before an arrival Reach, after it Reach + Slack; a new tile starts again
        var a = new AIFarmApproach();
        bool b0 = a.NeedWalk(1.21f) && !a.NeedWalk(1.2f);
        a.Arrive(1.3f, out bool r0);
        bool b1 = !r0 && !a.NeedWalk(1.5f) && a.NeedWalk(1.51f) && a.Reached;
        a.NewTile();
        bool b2 = a.NeedWalk(1.21f) && !a.Reached && !a.Walked;
        // farmfix A: a tool's per-axis overloads are the cmax rule above
        var a2 = new AIFarmApproach();
        bool b3 = a2.NeedWalk(new Unity.Mathematics.float2(1.21f, 0.3f), false) && !a2.NeedWalk(new Unity.Mathematics.float2(1.2f, 1.2f), false)
            && a2.Arrive(new Unity.Mathematics.float2(1.41f, 1.0f), false, out _) && !a2.NeedWalk(new Unity.Mathematics.float2(1.5f, 1.5f), false);
        Program.Check(b0 && b1 && b2 && b3, "FA4. NeedWalk: > 1.2 before an arrival, > 1.5 after it; NewTile resets; an arrival without a move does not re-aim; the tool's per-axis overloads = cmax");
        // FA5: the mod's side by its source text
        string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs");
        string src = File.Exists(f) ? File.ReadAllText(f) : "";
        // farmfix A (2026-11-14): the walk takes the per-axis offset and whether this tile is hit (a tool keeps the cmax rule)
        // farmflow C1 (2026-11-15): the order moved unchanged into Core/AIFarmFlow.cs (FarmFlowTests run it); FarmSkill
        // reads the body again after a walk (IFarmGame.Off) and turns the walk act into the same BodyInput
        string fl = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIFarmFlow.cs");
        string flow = File.Exists(fl) ? File.ReadAllText(fl) : "";
        bool ok5 = flow.Contains("bool needWalk = _approach.NeedWalk(off, hit);") && flow.Contains("if (needWalk || NavOn)") && flow.Contains("if (st == FarmNav.Moving) { _approach.Moving(); return FarmAct.Walk(wi); }")
            && flow.Contains("if (!_approach.Arrive(g.Off(true), hit, out bool reAim) && needWalk)") && flow.Contains("if (reAim) TileAt = now;")
            && flow.Contains("TileAt = now; _approach.NewTile();") && !flow.Contains("else if (NavOn) { g.StopWalk(); NavOn = false; TileAt = now; }")
            && flow.Contains("case FarmActKind.Walk: return new FarmOut { Input = new FarmInput { move = a.Move, face = a.Face, usePress = a.UsePress, nudge = a.Nudge, slot = -1 } };") && src.Contains("if (reread) _me = AIBody.Pos(server, player);")
            && src.Contains("return math.abs((float2)t - _me.xz);");
        Program.Check(ok5, "FA5. AIFarm.cs: FarmSkill walks by AIFarmApproach, re-aims only after a walk that moved, resets it per tile");
    }
}
