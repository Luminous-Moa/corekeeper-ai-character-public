// ToolShortCheck — the real AITunnel.PlannedDamage on the tool HandSlot would take (AIBody.PlannedMiningTool, set by the stub's
// PlanTool), and the tool-short reduction a failed plan publishes (AITunnel.LastToolShortRed): a search stopped at its cap gives
// none, a search that ran out keeps the walls it met (standalone and shared tree alike).
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using static Program;

public static class ToolShortCheck
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("[FAIL] " + what); } }

    public static int Run()
    {
        fails = 0;
        try { Damage(); Reduction(); }
        finally
        {
            AIBody.PlanTool = null; AITunnel.ExtraDataMiningBonus = null; AITunnel.ToolBonus.Clear();
            Sim.Effect = 0; Sim.Map.Clear(); Sim.Gen = null; Sim.Walls.Remove(4);
            WindowOffField.SetValue(null, false);
        }
        Console.WriteLine(fails == 0 ? "TOOL SHORT CHECKS OK" : $"TOOL SHORT CHECKS FAILED ({fails})");
        return fails;
    }

    static int Planned(string tool, ObjectID id, int variation, bool held, bool broken, int lasting, out string named, out string note)
    {
        AIBody.PlanTool = (tool, id, variation, held, broken, lasting);
        return AITunnel.PlannedDamage(Server, Player, out _, out note, out named);
    }

    // Bare 20. Pot's game-data bonus 10 (variation 0) / 30 (variation 5); Crate has no game data. Lasting bonus 7.
    static void Damage()
    {
        AITunnel.ToolBonus.Clear();
        AITunnel.ExtraDataMiningBonus = (w, id, v) => id == ObjectID.Pot ? (v == 5 ? 30 : 10) : (int?)null;
        int carried0 = Planned("Pot", ObjectID.Pot, 0, false, false, 7, out string n0, out _);
        int carried5 = Planned("Pot", ObjectID.Pot, 5, false, false, 7, out _, out _);
        Check(carried0 == 37 && n0 == "Pot" && carried5 == 57,
            $"PlannedDamage: a carried tool is base + its variation's game-data bonus + the lasting bonus (var 0: {carried0}, var 5: {carried5}, tool {n0})");
        Sim.Effect = 17;   // held: the game's summed effect (its bonus 10 + the lasting 7)
        int held = Planned("Pot", ObjectID.Pot, 0, true, false, 7, out _, out _);
        Check(held == 37 && held == carried0, $"PlannedDamage: the same tool held ({held}) or carried ({carried0}) is priced the same");
        int broken = Planned("Pot(부서짐, 내구도 0)", ObjectID.Pot, 0, false, true, 7, out string nb, out string noteB);
        int bare = Planned("맨손", ObjectID.None, 0, false, false, 7, out string nh, out _);
        Check(broken == 27 && nb == "맨손" && noteB.Contains("부서짐") && bare == 27 && nh == "맨손",
            $"PlannedDamage: a broken tool is bare hands with the lasting bonus, said broken ({broken} {nb} '{noteB}'); bare hands {bare} {nh}");
        AITunnel.ToolBonus[ObjectID.Crate] = 22;   // measured while held: the lasting bonus is in it
        int remembered = Planned("Crate", ObjectID.Crate, 0, false, false, 7, out _, out _);
        AITunnel.ToolBonus.Clear();
        int unknown = Planned("Crate", ObjectID.Crate, 0, false, false, 7, out _, out string noteU);
        Check(remembered == 42 && unknown == 27 && noteU.Contains("캐기 보너스 모름"),
            $"PlannedDamage: no game data — the effect remembered while held ({remembered}), else bare hands with the lasting bonus ({unknown} '{noteU}')");
        AIBody.PlanTool = null; AITunnel.ExtraDataMiningBonus = null; Sim.Effect = 0;
    }

    static void Open()
    {
        AITunnel.PlanBatch.FillCapsFor = null;
        Sim.Map.Clear(); Sim.Walls.Clear(); Sim.Breakables.Clear(); Sim.Explosive.Clear();
        Sim.Pos = new float3(0, 0, 0); Sim.ViewRadius = 1e6f; Sim.EdgeActive = false; Sim.Effect = 0; Sim.ThrowAt = null;
        Sim.Walls[4] = (true, 80, 40, ObjectID.IronWall);   // reduction 40 > the damage 20: tool-short
        AIObjects.FrameBreakables = new Dictionary<int2, AIObjects.Breakable>();
        AIObjects.FrameBlocked = AIObjects.BlockedInViewAt(Server, Player, Sim.Pos, AIObjects.FrameBreakables);
    }
    static void Ring(int2 c) { for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (dx != 0 || dy != 0) Sim.Map[c + new int2(dx, dy)] = new SimCell { Kind = K.Wall, Tileset = 4 }; }

    static (int red, string why, bool found) Standalone(int2 t)
    {
        AITunnel.LastToolShortRed = 77;
        var job = AITunnel.BeginPlan(Server, Player, t);
        job.RunUntilDone();
        return (AITunnel.LastToolShortRed, job.Reason, job.Result != null);
    }
    static (int red, string why, bool found) Shared(int2 t)
    {
        AITunnel.LastToolShortRed = 77;
        var batch = AITunnel.BeginBatch(Server, Player, Sim.Pos);
        while (!batch.StepCapture(4096)) { }
        while (!batch.StepSearches(4096)) { }
        var job = batch.BeginPlan(t);
        while (!job.Step(4096)) { }
        var r = (AITunnel.LastToolShortRed, job.Reason, job.Result != null);
        ReleaseBatch(batch);
        return r;
    }

    // the target walled in by tool-short walls (reduction 40); the window off (the searches unbounded)
    static void Reduction()
    {
        WindowOffField.SetValue(null, true);
        var t = new int2(10, 0);
        // an open field with no end: the search stops at its cap — the walls it met are not known to be on the way
        Open(); Sim.Gen = c => new SimCell { Kind = K.Open }; Ring(t);
        var sc = Standalone(t); var shc = Shared(t);
        Check(!sc.found && sc.red == 0 && sc.why.Contains("탐색 상한") && !shc.found && shc.red == 0 && shc.why.Contains("상한"),
            $"capped searches give no tool-short reduction: standalone {sc.red} '{sc.why}'; shared tree {shc.red} '{shc.why}'");
        // the same walls in a closed room (unknown-data walls around it): the search runs out — the reduction 40 is the way's
        Open(); Sim.Gen = c => math.abs(c.x) > 20 || math.abs(c.y) > 20 ? new SimCell { Kind = K.Wall, Tileset = 9 } : new SimCell { Kind = K.Open }; Ring(t);
        var so = Standalone(t); var sho = Shared(t);
        Check(!so.found && so.red == 40 && so.why.Contains("도구 부족") && !sho.found && sho.red == 40 && sho.why.Contains("도구 부족"),
            $"a search that runs out keeps the reduction of the tool-short walls it met: standalone {so.red} '{so.why}'; shared tree {sho.red} '{sho.why}'");
        Sim.Gen = null;
    }
}
