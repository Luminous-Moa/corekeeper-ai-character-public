// The walk's own plan (AITunnel.BeginBodyPlan with closeWall and banFill: always a single search) over the whole decision window.
// AllocBench prints its bytes with the preparation batches' (run.sh alloc, --compare-alloc) and SearchPoolCheck holds its limit.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Mathematics;
using Random = System.Random;

public static class BodyPlanBench
{
    internal static readonly Func<int2, ObjectID, bool> CloseNone = (t, o) => false;
    internal static readonly Func<int2, FillKind, bool> BanNone = (t, k) => false;
    internal static readonly (string name, bool walledIn, bool edge)[] Cases =
    {
        ("body plan, a way to the window's corner", false, false),
        ("body plan, no way", true, false),
        ("body plan, no way, two passes", true, true),
    };

    // 120x120 with the start in the middle; the target is the window's corner (40, 40) away. Returns it.
    internal static int2 Build(bool walledIn, bool edge)
    {
        AllocBench.ResetSim();
        Program.Open(new Random(7), 120, 0.12);
        var target = new int2(100, 100);
        if (walledIn) Program.Box(target, 3); else Open(target);
        Sim.EdgeActive = edge;
        if (edge)
            for (int x = 0; x < 120; x++)
                for (int y = 0; y < 120; y++)
                {
                    var t = new int2(x, y); var c = Sim.Map[t];
                    if (c.Kind == K.Wall && c.Tileset == 1 && (x * 7 + y) % 5 == 0) { c.Edge = true; Sim.Map[t] = c; }
                }
        return target;
    }

    internal static void Open(int2 t) => Sim.Map[t] = Sim.Observe(new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapWalk });

    internal static AITunnel.PlanJob Begin(int2 target) =>
        AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, target, closeWall: CloseNone, banFill: BanNone);

    internal static long Bytes(int2 target, out AITunnel.PlanJob job)
    {
        Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear();
        long b0 = GC.GetAllocatedBytesForCurrentThread();
        job = Begin(target);
        while (!job.Step(32)) { }
        return GC.GetAllocatedBytesForCurrentThread() - b0;
    }

    // a finished plan as text, without the asked tiles (they go back to the pool)
    internal static string Line(AITunnel.PlanJob job)
    {
        var sb = new StringBuilder();
        sb.Append($"reason '{job.Reason}' cost {job.PathCost} capped {job.AllCapped} block {job.BlockKind} unseen {job.UnseenBlocked} short {job.ConfirmedToolShort} ");
        if (job.ConfirmedToolShortTiles != null) foreach (var t in job.ConfirmedToolShortTiles) sb.Append(t.x).Append(',').Append(t.y).Append(' ');
        Whole(sb, job.Result); sb.Append(" inner "); Whole(sb, Program.InnerPlan(job));
        return sb.ToString();
    }
    static void Whole(StringBuilder sb, TunnelPlan p)
    {
        Program.Plan(sb, p);
        if (p == null) return;
        sb.Append($" partial {p.partial} gate {p.gate.x},{p.gate.y} rest {p.estRestTiles} front '{p.frontWords}' drift {p.planDrift} noFill {p.noFill} note '{p.fillNote}' fills[");
        foreach (var f in p.fills) sb.Append($"{f.p.x},{f.p.y}:{f.kind} ");
        sb.Append(']');
        if (p.edgeLeg != null) { sb.Append(" edgeLeg "); Whole(sb, p.edgeLeg); }
    }

    public static void Run(List<string> lines)
    {
        Program.KeepVisited(false);
        try
        {
            foreach (var (name, walledIn, edge) in Cases)
            {
                var target = Build(walledIn, edge);
                var bytes = new List<long>(); int tiles = 0;
                for (int rep = 0; rep < 6; rep++)
                {
                    bytes.Add(Bytes(target, out var job));
                    tiles = job.Batch.CapturedTileCount;
                    lines.Add(Line(job));
                }
                Console.WriteLine($"ALLOC {name}: tiles {tiles} first {bytes[0]} B, then at most {bytes.Skip(1).Max()} B");
            }
        }
        finally { Program.KeepVisited(true); Sim.EdgeActive = false; }
    }
}
