using System;
using System.Collections.Generic;
using Cell = AITravelRules.Cell;

// A plain breadth-first search over observed cells: the reference the walk's searches (Core/AIWalkSearch.cs) are compared with.
public static class BfsWay
{
    // Finite observed map, no distance or route-length ceiling. Unknown geometry is not an edge.
    // 이동 문 고침 M1 (2026-11-16): openToo — an observed cell the map holds as blocked that this search may still walk (a closed
    // door the walk opens and passes that is not written walkable in the stored map: a team door, a host-book door; K6). Only a
    // cell observed at all (unknown is still no edge); also as the goal itself. null: the search as before
    public static List<Cell> KnownPath(Cell start, Cell goal, IDictionary<Cell, bool> observed, Func<Cell, bool> allowed = null, float tolerance = 0f, Func<Cell, bool> openToo = null)
        => KnownPathCapped(start, goal, observed, allowed, tolerance, openToo, int.MaxValue, out _, out _);

    // Capped BFS over observed cells with optional openToo overrides.
    public static List<Cell> KnownPathCapped(Cell start, Cell goal, IDictionary<Cell, bool> observed, Func<Cell, bool> allowed, float tolerance, Func<Cell, bool> openToo, int maxCells, out bool capped, out int dequeued)
    {
        capped = false; dequeued = 0;
        if (maxCells <= 0) { capped = true; return null; }
        if (!AITravelRules.HasReachableApproach(goal, tolerance, observed, allowed, openToo)) return null;
        var queue = new Queue<Cell>();
        var previous = new Dictionary<Cell, Cell>();
        var seen = new HashSet<Cell> { start };
        queue.Enqueue(start);
        while (queue.Count != 0)
        {
            if (dequeued >= maxCells) { capped = true; return null; }
            var at = queue.Dequeue(); dequeued++;
            if (AITravelRules.Approach(at, goal, tolerance, observed, allowed)
                || (openToo != null && at.Equals(goal) && observed.TryGetValue(at, out bool go) && (go || openToo(at)) && (allowed == null || allowed(at))))
            {
                var path = new List<Cell>();
                while (!at.Equals(start)) { path.Add(at); at = previous[at]; }
                path.Reverse(); return path;
            }
            for (int di = 0; di < AITravelRules.Directions.Length; di++)
            {
                var d = AITravelRules.Directions[di];
                if ((d.X > 0 && at.X == int.MaxValue) || (d.X < 0 && at.X == int.MinValue) ||
                    (d.Y > 0 && at.Y == int.MaxValue) || (d.Y < 0 && at.Y == int.MinValue)) continue;
                var n = new Cell(at.X + d.X, at.Y + d.Y);
                if (observed.TryGetValue(n, out bool no) && (no || (openToo != null && openToo(n))) && (allowed == null || allowed(n)) && seen.Add(n))
                {
                    previous[n] = at; queue.Enqueue(n);
                }
            }
        }
        return null;
    }
}
