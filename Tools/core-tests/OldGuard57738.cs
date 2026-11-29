using System;
using System.Collections.Generic;

// 할당줄이기 alloc1 A5 (impl-5.md): AIBaseGuard.Bfs / Spread as they were at 57738b56 (Queue<int>, an array per border row), copied
// as they are (only the class around them is new), to compare with the FIFO-array ones on the same grids (AllocTests AL6).
public static class OldGuard57738
{
    private static readonly int[] Dx = { 1, -1, 0, 0 }, Dy = { 0, 0, 1, -1 };
    public static int[] BfsOld(GuardGrid g, (int x, int y) from, Func<GuardCell, bool> ok, int[] via, out bool border) => Bfs(g, from, ok, via, out border);
    public static bool[] SpreadOld(GuardGrid g, (int x, int y) from, Func<GuardCell, bool> ok, Func<int, bool> noBorder = null) => Spread(g, from, ok, noBorder);
    // 4-way BFS from `from` (its own cell always counts); via (optional) = the first OwnDoor cell on the path
    private static int[] Bfs(GuardGrid g, (int x, int y) from, Func<GuardCell, bool> ok, int[] via, out bool border)
    {
        int n = g.n, T = n * n;
        var d = new int[T];
        for (int i = 0; i < T; i++) { d[i] = -1; if (via != null) via[i] = -1; }
        border = false;
        if (!g.In(from.x, from.y)) return d;
        var q = new Queue<int>();
        int s = g.Idx(from.x, from.y); d[s] = 0; q.Enqueue(s);
        while (q.Count > 0)
        {
            int i = q.Dequeue(); int x = g.loX + i / n, y = g.loY + i % n;
            for (int k = 0; k < 4; k++)
            {
                int nx = x + Dx[k], ny = y + Dy[k];
                if (!g.In(nx, ny)) { border = true; continue; }
                int j = g.Idx(nx, ny);
                if (d[j] >= 0 || !ok(g.cell[j])) continue;
                d[j] = d[i] + 1;
                if (via != null) via[j] = via[i] >= 0 ? via[i] : (g.cell[j] == GuardCell.OwnDoor ? j : -1);
                q.Enqueue(j);
            }
        }
        return d;
    }

    // reachable cells where a way may also leave the window and come back (the window's border is one place outside);
    // noBorder (live-run fix 1): cells (the remembered base) that neither leave by nor come back through the border
    private static bool[] Spread(GuardGrid g, (int x, int y) from, Func<GuardCell, bool> ok, Func<int, bool> noBorder = null)
    {
        int n = g.n, T = n * n;
        var r = new bool[T];
        if (!g.In(from.x, from.y)) return r;
        var q = new Queue<int>();
        int s = g.Idx(from.x, from.y); r[s] = true; q.Enqueue(s);
        bool borderDone = false;
        while (q.Count > 0)
        {
            int i = q.Dequeue(); int x = g.loX + i / n, y = g.loY + i % n;
            bool atBorder = false;
            for (int k = 0; k < 4; k++)
            {
                int nx = x + Dx[k], ny = y + Dy[k];
                if (!g.In(nx, ny)) { atBorder = true; continue; }
                int j = g.Idx(nx, ny);
                if (r[j] || !ok(g.cell[j])) continue;
                r[j] = true; q.Enqueue(j);
            }
            if (atBorder && !borderDone && (noBorder == null || !noBorder(i)))
            {
                borderDone = true;
                for (int a = 0; a < n; a++)
                    foreach (var (bx, by) in new[] { (a, 0), (a, n - 1), (0, a), (n - 1, a) })
                    {
                        int j = bx * n + by;
                        if (!r[j] && ok(g.cell[j]) && (noBorder == null || !noBorder(j))) { r[j] = true; q.Enqueue(j); }
                    }
            }
        }
        return r;
    }

}
