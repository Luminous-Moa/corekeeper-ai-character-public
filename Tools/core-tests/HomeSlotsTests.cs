using System;
using System.Collections.Generic;
using System.IO;

// 모드성능 검수 2 M1·M2·L2·L3 (work/2026-11/2026-11-23-모드성능-설계/review-2.md; HEAD 결정 M1): Core/AIHomeSlots.cs — a member's far map
// (toward the far origin, not where it stands) and near map; a new origin built beside and swapped in when complete (a warm map is
// never dropped in place); an ask for a point no map has gets a near map; every map gets every change; and the AIHomePath wiring
// (the shared change list, no final "unreachable" while changes wait, the first take of the walk map not a reload).
public static class HomeSlotsTests
{
    static int[,] _c;
    static int Cost(int x, int y) => x < 0 || y < 0 || x >= 200 || y >= 200 ? -1 : _c[x, y];
    static AIHomeMap Fresh((int x, int y) o, int max = AIHomeMap.DefaultMaxTiles) { var m = new AIHomeMap(Cost, max); m.Begin(o); while (!m.Step(4096)) { } return m; }
    static bool Same(AIHomeMap a, AIHomeMap b) { for (int x = 0; x < 200; x++) for (int y = 0; y < 200; y++) if (a.DistAt(x, y) != b.DistAt(x, y)) return false; return a.Tiles == b.Tiles; }
    static void Run(AIHomeSlots s) { while (!s.Step(256)) { } }
    public static void Run()
    {
        _c = new int[200, 200];
        var r = new Random(1124);
        for (int x = 0; x < 200; x++) for (int y = 0; y < 200; y++) _c[x, y] = r.NextDouble() < 0.1 ? -1 : 1;
        (int x, int y) S = (100, 100), S2 = (104, 100), P1 = (120, 100), far = (10, 10), near = (125, 104);
        foreach (var t in new[] { S, S2, P1, far, near }) _c[t.x, t.y] = 1;
        // ---------------------------------------------------------------- HS1 a new far origin is built beside; the warm map answers until the swap
        {
            var s = new AIHomeSlots(Cost);
            s.SetFar(S, "first"); Run(s);
            var warm = s.Far.Map;
            s.SetFar(S2, "moved");
            bool kept = ReferenceEquals(s.Far.Map, warm) && s.Far.Fresh != null && s.Far.Fresh.Source == S2;
            var oldAsk = s.For(far, S, out bool f1);           // the old origin: the warm map
            var newAsk = s.For(far, S2, out bool f2);          // the new one: the fresh map (its final tiles)
            bool during = ReferenceEquals(oldAsk, warm) && f1 && ReferenceEquals(newAsk, s.Far.Fresh) && f2 && warm.Leg(far, 31, null, out _, out _) == AIHomeMap.Answer.Ready;
            Run(s);
            bool swapped = s.Far.Map.Source == S2 && s.Far.Fresh == null && s.Swaps == 1 && Same(s.Far.Map, Fresh(S2));
            Program.Check(kept && during && swapped, $"HS1. the far origin moved: the warm map stays and answers its own origin, the new one is built beside (asks for it read its final tiles) and swapped in when complete (kept {kept}, during {during}, swapped = a fresh build {swapped})");
        }
        // ---------------------------------------------------------------- HS2 an ask for another point: a near map, the far one kept; a far ask near the far origin
        {
            var s = new AIHomeSlots(Cost);
            s.SetFar(S, "first"); Run(s);
            var warm = s.Far.Map;
            var m = s.Ask(near, P1, out bool f);               // near the base's entrance
            bool nearMap = !f && ReferenceEquals(m, s.Near.Map) && s.Near.Source == P1 && ReferenceEquals(s.Far.Map, warm);
            Run(s);
            bool nearDone = Same(s.Near.Map, Fresh(P1, AIHomeSlots.NearMaxTiles)) && ReferenceEquals(s.Far.Map, warm);
            // another near point: built beside the warm near map
            var warmNear = s.Near.Map;
            var m2 = s.Ask(near, (121, 101), out _);
            bool nearBeside = ReferenceEquals(s.Near.Map, warmNear) && ReferenceEquals(m2, s.Near.Fresh) && ReferenceEquals(s.Far.Map, warm);
            // from far away, a point within 4 tiles of the far origin (the pad's ring) is answered by the far map
            var m3 = s.Ask(far, S2, out bool f3);
            var m4 = s.Ask((99, 99), S2, out bool f4);         // near it: a map of its own
            Program.Check(nearMap && nearDone && nearBeside && ReferenceEquals(m3, warm) && f3 && !ReferenceEquals(m4, warm) && !f4,
                $"HS2. an ask for a point no map has: a near map begun, the far map never dropped (near {nearMap}, = fresh {nearDone}, another near point beside the warm near map {nearBeside}); a far ask within 4 tiles of the far origin takes the far map, a near one its own");
        }
        // ---------------------------------------------------------------- HS3 every map gets every change, sliced; = fresh builds after
        {
            var s = new AIHomeSlots(Cost, AIHomeMap.DefaultMaxTiles, AIHomeMap.DefaultMaxTiles);   // (no near cap here: a capped map holds the tiles its own order reached)
            s.SetFar(S, "first"); Run(s); s.SetNear(P1, "ahead"); Run(s); s.SetFar(S2, "moved");   // a fresh far map building
            int told = 0;
            for (int k = 0; k < 40; k++)
            {
                int x = 90 + r.Next(40), y = 90 + r.Next(20);
                if ((x, y) == S || (x, y) == S2 || (x, y) == P1) continue;
                _c[x, y] = _c[x, y] < 0 ? 1 : -1;
                if (s.TileChanged(x, y)) told++;
                s.Step(64);
            }
            bool waiting = s.Repairing || !s.Idle;
            Run(s);
            bool same = Same(s.Far.Map, Fresh(S2)) && Same(s.Near.Map, Fresh(P1));
            Program.Check(told > 10 && waiting && same, $"HS3. {told} cost changes told to the warm and the fresh maps, repaired in Step's units: after, every map = a fresh build ({same})");
        }
        // ---------------------------------------------------------------- HS4 memory per member (the far map on a 200×200 known land, the near map)
        {
            var s = new AIHomeSlots(Cost);
            s.SetFar(S, "first"); s.SetNear(P1, "ahead"); Run(s);
            long farKb = s.FarBytes >> 10, nearKb = s.NearBytes >> 10;
            Program.Check(farKb > 0 && nearKb > 0 && s.Near.Map.Tiles <= AIHomeSlots.NearMaxTiles,
                $"HS4. memory: far map {s.Far.Map.Tiles} tiles {farKb} KB, near map {s.Near.Map.Tiles} tiles (cap {AIHomeSlots.NearMaxTiles}) {nearKb} KB; while one is rebuilt beside, that slot twice");
        }
        // ---------------------------------------------------------------- HS5 wiring (AIHomePath)
        {
            string hp = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIHomePath.cs"));
            bool m1 = hp.Contains("int2 far = AIBaseInside.FarRetreatPoint(server);") && hp.Contains("var map = s.Slots.Ask((me.x, me.y), (rp.x, rp.y), out bool far);") && !hp.Contains("Begin(s, rp, s.HasSource ? \"moved\" : \"first\")");
            bool m2 = hp.Contains("else foreach (var t in s.Changes) _shared.Add(t);") && hp.Contains("var t = _shared[(int)(q - _sharedBase)];");
            bool l2 = hp.Contains("if ((a == AIHomeMap.Answer.Unreachable || a == AIHomeMap.Answer.Capped) && ChangesWaiting(s)) a = AIHomeMap.Answer.NotReady;");
            bool l3 = hp.Contains("s.Changes.Clear(); AITravel.TakeHomeChanges(ref s.TravelGen, s.Changes); s.Changes.Clear();");
            Program.Check(m1 && m2 && l2 && l3, $"HS5. wiring: the worker builds the far map toward FarRetreatPoint and asks go through the slots, no map dropped on a moved point ({m1}); every member's changes into the shared list read by every member's maps ({m2}); no final unreachable while changes wait ({l2}); the first walk-map take is not a reload ({l3})");
        }
    }
}
