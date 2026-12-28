using System;
using System.Collections.Generic;
using System.Text;
using Scratch = AITunnelSearch.FindJob.Scratch;

// The single route search on pooled tables (AITunnelSearch.FindJob / FindAvoidingEdgeJob, pooled: true).
//   SP1  pooled = new tables on random graphs: route, flags, cost and edge calls in order, every distance and parent; two pooled jobs
//        stepped alternately with random budgets, right after other jobs used the tables (one of them dropped mid-way)
//   SP2  Release gives the tables back once; a read or a step on them after it throws; the result, flags and counts stay
//   SP3  the pool is bounded, tables grown past KeepMaxTiles are not kept, a filled table comes back empty
//   SP4  a two-pass search of the whole 81x81 window allocates at most 50 KB from the second on
public static class SearchPoolTests
{
    sealed class Graph
    {
        public int W, H, Guard = AITunnelSearch.GuardMax;
        public int[,] Cost; public bool[,] Edge; public bool Strict;
        public (int x, int y) Start, Target;
        public readonly List<string> Calls = new List<string>();
        public int Ask(int x, int y) { Calls.Add($"c{x},{y}"); return Cost[x, y]; }
        public bool Opens(int x, int y) { Calls.Add($"e{x},{y}"); return Edge[x, y]; }
    }

    static Graph AnyGraph(Random r)
    {
        var g = new Graph { W = 6 + r.Next(50), H = 6 + r.Next(50), Strict = r.Next(5) == 0 };
        g.Cost = new int[g.W, g.H]; g.Edge = new bool[g.W, g.H];
        double walls = 0.05 + 0.4 * r.NextDouble(), edges = r.Next(3) == 0 ? 0 : 0.25 * r.NextDouble();
        for (int x = 0; x < g.W; x++) for (int y = 0; y < g.H; y++) { g.Cost[x, y] = r.NextDouble() < walls ? -1 : 1 + r.Next(9); g.Edge[x, y] = r.NextDouble() < edges; }
        g.Start = (r.Next(g.W), r.Next(g.H)); g.Target = (r.Next(g.W), r.Next(g.H));
        if (r.Next(5) == 0) g.Guard = 5 + r.Next(300);
        return g;
    }

    static AITunnelSearch.FindAvoidingEdgeJob Job(Graph g, bool pooled)
    {
        g.Calls.Clear();
        return new AITunnelSearch.FindAvoidingEdgeJob(g.Start, g.Target, (0, 0), (g.W - 1, g.H - 1), g.Ask, g.Opens, g.Guard, g.Strict, pooled);
    }

    // everything a finished job answers, as text
    static string Answers(AITunnelSearch.FindAvoidingEdgeJob job, Graph g)
    {
        var sb = new StringBuilder();
        sb.Append($"passes {job.Passes} edge {job.UsedEdge} closed {job.EdgeClosed} capped {job.FirstCapped}/{job.AllCapped} route ");
        Route(sb, job.Result);
        foreach (var c in g.Calls) sb.Append(c).Append(' ');
        Tables(sb, job.FirstSearch, g);
        if (job.SecondSearch != null) Tables(sb, job.SecondSearch, g);
        return sb.ToString();
    }
    static void Route(StringBuilder sb, List<(int x, int y)> route)
    {
        if (route == null) { sb.Append("none "); return; }
        foreach (var t in route) sb.Append(t.x).Append(',').Append(t.y).Append(' ');
    }
    static void Tables(StringBuilder sb, AITunnelSearch.FindJob s, Graph g)
    {
        sb.Append("| ");
        for (int x = 0; x < g.W; x++)
            for (int y = 0; y < g.H; y++)
            {
                if (s.TryDistance(x, y, out long d)) sb.Append($"d{x},{y}={d} ");
                if (!s.TrySettledDistance(x, y, out long f)) continue;
                sb.Append($"s{x},{y}={f}");
                if ((x, y) != g.Start) sb.Append($"<{s.ParentOf((x, y))}");
                sb.Append(' ');
            }
    }

    static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }

    // a window-sized open graph whose target is walled in and which holds one edge wall: both passes run over all of it
    static Graph Window(int size)
    {
        var g = new Graph { W = size, H = size, Cost = new int[size, size], Edge = new bool[size, size], Start = (size / 2, size / 2), Target = (size - 1, size - 1) };
        for (int x = 0; x < size; x++) for (int y = 0; y < size; y++) g.Cost[x, y] = 1 + (x * 7 + y * 3) % 4;
        g.Cost[size - 2, size - 1] = -1; g.Cost[size - 1, size - 2] = -1;
        g.Edge[3, 3] = true;
        return g;
    }

    public static void Run()
    {
        Scratch.ClearPool();
        var r = new Random(20261227);

        int same = 0, total = 0, twoPass = 0, found = 0;
        for (int k = 0; k < 150; k++)
        {
            var a = AnyGraph(r); var b = AnyGraph(r);
            var ja = Job(a, false); ja.Step(int.MaxValue); string freshA = Answers(ja, a);
            var jb = Job(b, false); while (!jb.Step(1 + r.Next(60))) { } string freshB = Answers(jb, b);
            for (int o = 0; o < 3; o++)
            {
                var other = AnyGraph(r); var jo = Job(other, true);
                if (o == 2) jo.Step(1 + r.Next(200)); else while (!jo.Step(100)) { }
                jo.Release();
            }
            var pa = Job(a, true); var pb = Job(b, true);
            while (!pa.IsCompleted || !pb.IsCompleted) (r.Next(2) == 0 ? pa : pb).Step(1 + r.Next(40));
            string pooledA = Answers(pa, a), pooledB = Answers(pb, b);
            pa.Release(); pb.Release();
            total += 2;
            if (pooledA == freshA) same++;
            if (pooledB == freshB) same++;
            if (pa.Passes == 2) twoPass++;
            if (pa.Result != null) found++;
        }
        Program.Check(same == total && twoPass > 5 && found > 40,
            $"SP1. two pooled searches stepped alternately on used tables = each alone on new tables: route, flags, call order, distances, parents ({same}/{total}; two passes {twoPass}, routes {found})");

        {
            Scratch.ClearPool();
            var g = Window(41);
            var job = Job(g, true); while (!job.Step(64)) { }
            int closed = job.EdgeClosed;
            bool out0 = Scratch.Pooled == 0 && job.Passes == 2 && closed == 1;
            job.Release(); int once = Scratch.Pooled; job.Release();
            bool finished = once == 2 && Scratch.Pooled == 2 && job.EdgeClosed == closed && job.Passes == 2 && job.Result == null
                && Throws(() => job.FirstSearch.ParentOf((5, 5))) && Throws(() => job.SecondSearch.ParentOf((5, 5)))
                && Throws(() => job.SecondSearch.TryDistance(5, 5, out _));

            Scratch.ClearPool();
            var mid = Job(g, true); mid.Step(50); mid.Release(); mid.Release();
            bool dropped = Scratch.Pooled == 1 && Throws(() => mid.Step(1));

            Scratch.ClearPool();
            var one = new AITunnelSearch.FindJob((0, 0), (5, 5), (0, 0), (9, 9), (x, y) => 1, pooled: true);
            while (!one.Step(7)) { }
            one.Release(); one.Release();
            bool single = Scratch.Pooled == 1 && one.Result != null && one.Result.Count == 10 && Throws(() => one.TrySettledDistance(5, 5, out _));

            var plain = Job(g, false); while (!plain.Step(64)) { }
            plain.Release();
            bool unpooled = Scratch.Pooled == 1 && plain.SecondSearch.TryDistance(5, 5, out _);
            Program.Check(out0 && finished && dropped && single && unpooled,
                $"SP2. Release returns each table once and a read after it throws: two passes ({out0}, {finished}), dropped mid-way ({dropped}), one search ({single}); a job on new tables keeps them ({unpooled})");
        }

        {
            Scratch.ClearPool();
            var g = Window(21);
            var live = new List<AITunnelSearch.FindAvoidingEdgeJob>();
            for (int i = 0; i < 12; i++) { var j = Job(g, true); j.Step(30); live.Add(j); }
            foreach (var j in live) j.Release();
            bool bounded = Scratch.Pooled == Scratch.PoolMax;

            Scratch.ClearPool();
            var big = Window(150); var bj = Job(big, true); while (!bj.Step(int.MaxValue)) { }
            bj.Release();
            bool bigDropped = Scratch.Pooled == 0;

            var junk = Scratch.Take();
            for (int i = 0; i < 50; i++) { var t = (i % 21, i / 21); junk.G[t] = 0; junk.Came[t] = t; junk.Settled.Add(t); junk.Heap.Push(0, t); junk.Closed.Add(t); junk.EdgeMemo[t] = true; }
            Scratch.Give(junk);
            bool empty = Scratch.Pooled == 1 && junk.G.Count == 0 && junk.Came.Count == 0 && junk.Settled.Count == 0 && junk.Heap.Count == 0 && junk.Closed.Count == 0 && junk.EdgeMemo.Count == 0;
            var fresh = Job(g, false); fresh.Step(int.MaxValue); string f = Answers(fresh, g);
            var reused = Job(g, true); reused.Step(int.MaxValue); string p = Answers(reused, g);
            reused.Release();
            Program.Check(bounded && bigDropped && empty && f == p,
                $"SP3. at most {Scratch.PoolMax} idle tables ({bounded}), one past {Scratch.KeepMaxTiles} tiles is not kept ({bigDropped}), a filled one comes back empty ({empty}, same answers {f == p})");
        }

        {
            Scratch.ClearPool();
            var g = Window(81);
            Func<int, int, int> cost = (x, y) => g.Cost[x, y];
            Func<int, int, bool> opens = (x, y) => g.Edge[x, y];
            long Bytes(bool pooled)
            {
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                var j = new AITunnelSearch.FindAvoidingEdgeJob(g.Start, g.Target, (0, 0), (80, 80), cost, opens, pooled: pooled);
                while (!j.Step(32)) { }
                j.Release();
                return GC.GetAllocatedBytesForCurrentThread() - b0;
            }
            long fresh = Bytes(false), first = Bytes(true), worst = 0;
            for (int i = 0; i < 5; i++) worst = Math.Max(worst, Bytes(true));
            Program.Check(worst <= 50 * 1024 && worst * 10 < fresh,
                $"SP4. two passes over the 81x81 window: new tables {fresh} B, pooled first {first} B, then at most {worst} B (limit {50 * 1024})");
        }
        Scratch.ClearPool();
    }
}
