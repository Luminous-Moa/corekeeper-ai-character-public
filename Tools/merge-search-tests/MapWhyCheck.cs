// merge-search-tests `crossfill` C11 — out-of-view tile memory and zero out-of-view tr.Read checks.
// Built only when AIMapWhy defines UnknownTileset (MergeSearchTests.csproj).
//   C11a: out-of-view planning and validation make 0 tr.Read calls (verified via Sim.OnTileRead guard).
//   C11b: when live server tiles change behind the AI's back out of view, planning follows AITravel memory:
//         Wall (known tileset) -> wall dig cost; Root (known tileset) -> root cut cost;
//         Water/Pit/Lava -> fill cost (or shut in base / without block / walkOnly);
//         WaterOverGround -> blocked with "바닥 위 물" reason;
//         Wall/Root with UnknownTileset (v5 legacy) -> WallOk=false, cost -1 (shut);
//         Object/Unknown -> shut.
//   C11c: entering view reads live tile layers immediately and reflects the changed open terrain.
//   C11d: out-of-view server tile mutation does not spuriously cancel validation; in-view mutation does.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;

public static partial class CrossFillCheck
{
    internal static void Corridor(byte why, byte memTileset = 1, bool unknownTileset = false, bool overGround = false, K liveKind = K.Open, K sideKind = K.Wall)
    {
        Band(K.Open, 0, 0);
        Sim.Walls[1] = (true, 20, 0, ObjectID.DirtWall);
        Sim.Walls[4] = (true, 80, 40, ObjectID.IronWall);
        Sim.Roots[1] = (true, 20, 0, ObjectID.BigRoot);
        Sim.ViewRadius = 6f; Sim.TileReads = 0;
        for (int x = -10; x <= 30; x++)
            for (int y = -45; y <= 45; y++)
                if (y != 0)
                {
                    var c = Sim.Map[new int2(x, y)];
                    c.Kind = sideKind; c.Tileset = sideKind == K.Wall ? 9 : 0;
                    Sim.Map[new int2(x, y)] = Sim.Observe(c);
                }
        var st = Sim.Map[new int2(20, 0)];
        st.Kind = liveKind;
        st.Tileset = liveKind == K.Wall || liveKind == K.Root ? memTileset : 0;
        st.Map = overGround ? AITravel.MapWalk : AITravel.MapBlocked;
        st.Why = overGround ? AIMapWhy.Walk : why;
        st.HasMemTileset = !unknownTileset && AIMapWhy.HasTileset(why);
        st.MemTileset = memTileset;
        st.MemTilesetUnknown = unknownTileset;
        st.OverGround = overGround;
        Sim.Map[new int2(20, 0)] = st;
    }

    static partial void MapWhyMemory()
    {
        var t = new int2(28, 0);
        var one = new List<Program.Ask> { new Program.Ask { T = t, Damage = -1 } };
        var walkOnly = new List<Program.Ask> { new Program.Ask { T = t, Damage = -1, WalkOnly = true } };
        var allBlocks = Caps(null, Dirt200, Lava3);

        void AssertNoOutOfViewReads(Action run, string tag, Action<int2> onRead = null)
        {
            Sim.TileReads = 0;
            Sim.OnTileRead = p =>
            {
                if (!Sim.IsInView(Sim.Pos, p))
                    throw new InvalidOperationException($"{tag}: out-of-view tr.Read at ({p.x},{p.y}) from ({Sim.Pos.x},{Sim.Pos.z})");
                onRead?.Invoke(p);
            };
            try { run(); }
            finally { Sim.OnTileRead = null; }
        }

        // Baseline open walk cost (20,0 remembered walkable)
        Corridor(AIMapWhy.Unknown);
        { var st = Sim.Map[new int2(20, 0)]; st.Map = AITravel.MapWalk; st.Why = AIMapWhy.Walk; Sim.Map[new int2(20, 0)] = st; }
        long walkCost = 0;
        AssertNoOutOfViewReads(() => { walkCost = Plans(one, allBlocks, true, false, out _)[0].cost; }, "C11a-base");

        // C11b-1: Remembered Wall (tileset 1, hp=20, dmg=20 -> 1 hit, cost=3) while live tile is K.Open
        Corridor(AIMapWhy.Wall, memTileset: 1, liveKind: K.Open);
        AssertNoOutOfViewReads(() =>
        {
            var p = Plans(one, allBlocks, true, false, out _)[0];
            var b = Body(t, allBlocks);
            var w = Plans(walkOnly, allBlocks, true, false, out _)[0];
            int wallStepCost = AIPathBreak.Cost(true, 20, 0, 20);
            bool ok = p.plan != null && p.plan.walls.Count == 1 && math.all(p.plan.walls[0].p == new int2(20, 0))
                && p.plan.walls[0].obj == ObjectID.DirtWall && p.cost == walkCost + (wallStepCost - 1)
                && b.Result != null && b.Result.walls.Count == 1 && w.plan == null;
            if (!ok) Fail($"C11b wall memory: plan {(p.plan == null ? "none" : $"walls {p.plan.walls.Count} cost {p.cost} (want {walkCost + wallStepCost - 1})")}, walkOnly {(w.plan == null ? "none" : "way")}");
        }, "C11b-wall");

        // C11b-2: Remembered Root (tileset 1, hp=20, dmg=20 -> 1 hit, cost=3) while live tile is K.Open
        Corridor(AIMapWhy.Root, memTileset: 1, liveKind: K.Open);
        AssertNoOutOfViewReads(() =>
        {
            var p = Plans(one, allBlocks, true, false, out _)[0];
            var b = Body(t, allBlocks);
            int rootStepCost = AIPathBreak.Cost(true, 20, 0, 20);
            bool ok = p.plan != null && p.plan.walls.Count == 1 && p.plan.breaks.TryGetValue(new int2(20, 0), out var bk) && bk.kind == PathBreak.RootTile
                && p.cost == walkCost + (rootStepCost - 1) && b.Result != null && b.Result.breaks.ContainsKey(new int2(20, 0));
            if (!ok) Fail($"C11b root memory: plan {(p.plan == null ? "none" : $"walls {p.plan.walls.Count} breaks {p.plan.breaks.Count} cost {p.cost}")}");
        }, "C11b-root");

        // C11b-3: Remembered Water / Pit / Lava while live tile is K.Open -> filled at FillCost outside base, shut in base and walkOnly
        foreach (var (why, fk) in new[] { (AIMapWhy.Water, FillKind.Water), (AIMapWhy.Pit, FillKind.Pit), (AIMapWhy.Lava, FillKind.Lava) })
        {
            Corridor(why, liveKind: K.Open);
            AssertNoOutOfViewReads(() =>
            {
                var p = Plans(one, allBlocks, true, false, out _)[0];
                var b = Body(t, allBlocks);
                var w = Plans(walkOnly, allBlocks, true, false, out _)[0];
                var inBase = Plans(one, Caps((x, y) => x == 20 && y == 0, Dirt200, Lava3), true, false, out _)[0];
                bool ok = p.plan != null && p.plan.fills.Count == 1 && math.all(p.plan.fills[0].p == new int2(20, 0)) && p.plan.fills[0].kind == fk
                    && p.cost == walkCost + (AIFillCross.FillCost - 1) && !p.plan.Open
                    && b.Result != null && b.Result.fills.Count == 1 && w.plan == null && inBase.plan == null;
                if (!ok) Fail($"C11b fill memory {fk}: plan {(p.plan == null ? "none" : $"fills {p.plan.fills.Count} cost {p.cost}")}, walkOnly {(w.plan == null ? "none" : "way")}, inBase {(inBase.plan == null ? "none" : "way")}");
            }, $"C11b-{fk}");
        }

        // C11b-4: Remembered WaterOverGround while live tile is K.Open -> blocked with "바닥 위 물", 0 out-of-view tr.Read
        Corridor(AIMapWhy.Walk, overGround: true, liveKind: K.Open);
        AssertNoOutOfViewReads(() =>
        {
            var p = Plans(one, allBlocks, true, false, out _)[0];
            var b = Body(t, allBlocks);
            bool ok = p.plan == null && b.Result == null && b.Reason.Contains("바닥 위 물");
            if (!ok) Fail($"C11b water-over-ground memory: plan {(p.plan == null ? "none" : "way")}, body '{b.Reason}'");
        }, "C11b-waterground");

        // C11b-5: Legacy v5 Wall / Root with UnknownTileset(255) -> treated as unconfirmed (never ToolShort);
        // far from the tile yields a partial leg stopping before it to re-observe; close or unbounded fails as unseen without "도구 부족".
        foreach (var why in new[] { AIMapWhy.Wall, AIMapWhy.Root })
        {
            Corridor(why, memTileset: AIMapWhy.UnknownTileset, unknownTileset: true, liveKind: K.Open, sideKind: K.Obj);
            AssertNoOutOfViewReads(() =>
            {
                var p = Plans(one, allBlocks, true, false, out _)[0];
                var b = Body(t, allBlocks);
                bool legOk = p.plan != null && p.plan.partial && p.plan.nearFront && math.all(p.plan.gate == new int2(19, 0)) && p.plan.walls.Count == 0
                    && b.Result != null && b.Result.partial && b.Result.nearFront && math.all(b.Result.gate == new int2(19, 0)) && b.Result.walls.Count == 0;
                if (!legOk) Fail($"C11b legacy unknown tileset why={AIMapWhy.Letter(why)} approach leg: expected partial leg to (19,0) without digging");

                Sim.Pos = new float3(17, 0, 0); Sim.ViewRadius = 2f;
                var pClose = Plans(one, allBlocks, true, false, out _)[0];
                var bClose = Body(t, allBlocks);
                bool closeOk = pClose.plan == null && bClose.Result == null
                    && !pClose.job.Reason.Contains("도구 부족") && !bClose.Reason.Contains("도구 부족")
                    && pClose.job.UnseenBlocked && bClose.UnseenBlocked;
                if (!closeOk) Fail($"C11b legacy unknown tileset why={AIMapWhy.Letter(why)} close: plan={(pClose.plan == null ? "none" : "way")}, body='{bClose.Reason}', unseen={bClose.UnseenBlocked}");

                Sim.Pos = new float3(0, 0, 0); Sim.ViewRadius = 6f;
                AITunnel.PlanBatch.WindowOff = true;
                try
                {
                    var pUnb = Plans(one, allBlocks, true, false, out _)[0];
                    var bUnb = Body(t, allBlocks);
                    bool unbOk = pUnb.plan == null && bUnb.Result == null
                        && !pUnb.job.Reason.Contains("도구 부족") && !bUnb.Reason.Contains("도구 부족")
                        && pUnb.job.UnseenBlocked && bUnb.UnseenBlocked;
                    if (!unbOk) Fail($"C11b legacy unknown tileset why={AIMapWhy.Letter(why)} unbounded: body='{bUnb.Reason}', merged='{pUnb.job.Reason}'");
                }
                finally { AITunnel.PlanBatch.WindowOff = false; }
            }, $"C11b-unknown-ts-{why}");
        }
        // Positive control: known tool-short wall (IronWall, reduction 40 > damage 20) still reports "도구 부족"
        {
            Corridor(AIMapWhy.Wall, memTileset: 4, liveKind: K.Open, sideKind: K.Obj);
            Sim.Pos = new float3(17, 0, 0); Sim.ViewRadius = 2f;
            AssertNoOutOfViewReads(() =>
            {
                var bHard = Body(t, allBlocks);
                if (bHard.Result != null || !bHard.Reason.Contains("도구 부족"))
                    Fail($"C11b tool-short control: expected '도구 부족', got '{bHard.Reason}'");
            }, "C11b-toolshort-control");
        }

        // C11b-6: Remembered Object / Unknown -> shut out of view
        foreach (var why in new[] { AIMapWhy.Object, AIMapWhy.Unknown })
        {
            Corridor(why, liveKind: K.Open);
            AssertNoOutOfViewReads(() =>
            {
                var p = Plans(one, allBlocks, true, false, out _)[0];
                var b = Body(t, allBlocks);
                if (p.plan != null || b.Result != null) Fail($"C11b shut memory why={AIMapWhy.Letter(why)}: expected shut");
            }, $"C11b-shut-{why}");
        }

        // C11c: Moving into view reads live K.Open terrain immediately (overriding stale Wall memory)
        Corridor(AIMapWhy.Wall, memTileset: 1, liveKind: K.Open);
        Sim.Pos = new float3(18, 0, 0);
        bool read20 = false;
        AssertNoOutOfViewReads(() =>
        {
            var p = Plans(one, allBlocks, true, false, out _)[0];
            bool ok = p.plan != null && p.plan.Open && p.plan.walls.Count == 0 && p.plan.fills.Count == 0 && read20;
            if (!ok) Fail($"C11c in-view live override: plan {(p.plan == null ? "none" : $"open={p.plan.Open} walls={p.plan.walls.Count}")}, read20={read20}");
        }, "C11c-inview", p => { if (math.all(p == new int2(20, 0))) read20 = true; });

        // C11d: Out-of-view server tile mutation does not cancel validation; in-view mutation does
        Corridor(AIMapWhy.Wall, memTileset: 1, liveKind: K.Wall);
        Sim.Pos = new float3(0, 0, 0);
        AssertNoOutOfViewReads(() =>
        {
            var batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
            while (!batch.StepCapture(32)) { }
            var job = Program.Begin(batch, one[0]);
            while (!job.Step(32)) { }
            // Mutate out-of-view live tile (20,0) -> validation must not read tr or fail
            var c = Sim.Map[new int2(20, 0)]; c.Kind = K.Open; Sim.Map[new int2(20, 0)] = c;
            batch.BeginValidation();
            while (!batch.StepValidation(32)) { }
            bool oovOk = !batch.Changed;
            // Mutate in-view live tile (2,0) -> validation must detect the change
            var cIn = Sim.Map[new int2(2, 0)]; cIn.Kind = K.Wall; cIn.Tileset = 1; Sim.Map[new int2(2, 0)] = cIn;
            batch.BeginValidation();
            while (!batch.StepValidation(32)) { }
            bool inViewOk = batch.Changed;
            Program.ReleaseBatch(batch);
            if (!oovOk || !inViewOk) Fail($"C11d validation: oovUnchanged={oovOk}, inViewChanged={inViewOk}");
        }, "C11d-validation");

        // C11e: Protected perimeter big root is blocked across pass 1 and pass 2 when allowEdge==false (merged, separate, shared, body), and opened only when allowEdge==true.
        Corridor(AIMapWhy.Root, memTileset: 1, liveKind: K.Root);
        Sim.Pos = new float3(0, 0, 0);
        Sim.EdgeActive = true;
        {
            var rCell = Sim.Map[new int2(20, 0)];
            rCell.Edge = true;
            Sim.Map[new int2(20, 0)] = rCell;
            // Also place a pass-1-closing edge wall beside the corridor so pass 2 is actually triggered, verifying pass 2 still blocks the protected root.
            var wCell = Sim.Map[new int2(19, 1)];
            wCell.Kind = K.Wall; wCell.Tileset = 1; wCell.Edge = true;
            Sim.Map[new int2(19, 1)] = Sim.Observe(wCell);
            var askClosed = new List<Program.Ask> { new Program.Ask { T = t, Damage = -1, AllowEdge = false } };
            var askOpen = new List<Program.Ask> { new Program.Ask { T = t, Damage = -1, AllowEdge = true } };
            var pMergedClosed = Plans(askClosed, allBlocks, true, false, out _)[0];
            bool prevMergeOff = AITunnel.PlanBatch.MergeOff;
            (string line, TunnelPlan plan, long cost, AITunnel.PlanJob job) pSepClosed;
            try
            {
                AITunnel.PlanBatch.MergeOff = true;
                pSepClosed = Plans(askClosed, allBlocks, true, false, out _)[0];
            }
            finally { AITunnel.PlanBatch.MergeOff = prevMergeOff; }
            var pBodyClosed = Body(t, allBlocks);
            var pMergedOpen = Plans(askOpen, allBlocks, true, false, out _)[0];
            var sb = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
            while (!sb.StepCapture(32)) { }
            var shClosed = sb.BeginPlan(t, -1, allowEdge: false);
            while (!shClosed.Step(64)) { }
            var shOpen = sb.BeginPlan(t, -1, allowEdge: true);
            while (!shOpen.Step(64)) { }
            bool sharedClosedOk = shClosed.Result == null && shOpen.Result != null;
            Program.ReleaseBatch(sb);
            Sim.EdgeActive = false;
            if (pMergedClosed.plan != null || pSepClosed.plan != null || pBodyClosed.Result != null || pMergedOpen.plan == null || !sharedClosedOk)
                Fail($"C11e protected perimeter root: mergedClosed={pMergedClosed.plan != null}, sepClosed={pSepClosed.plan != null}, bodyClosed={pBodyClosed.Result != null}, mergedOpen={pMergedOpen.plan != null}, shared={sharedClosedOk}");
        }

        // C11f: ImmuneWall (in-view & out-of-view) blocks without ToolShort, detours around when open, protected floor stays walkable, and in-view immunity lift restores digging
        Corridor(AIMapWhy.ImmuneWall, memTileset: 1, liveKind: K.Open, sideKind: K.Obj);
        Sim.Pos = new float3(0, 0, 0);
        AssertNoOutOfViewReads(() =>
        {
            var p = Plans(one, allBlocks, true, false, out _)[0];
            var b = Body(t, allBlocks);
            bool ok = p.plan == null && !p.job.ConfirmedToolShort && AITunnel.LastToolShortRed == 0
                && p.job.Reason.Contains("피해 면역(보호) 벽") && !p.job.Reason.Contains("도구 부족")
                && b.Result == null && !b.ConfirmedToolShort;
            if (!ok) Fail($"C11f oov immune wall: plan={p.plan != null}, confTS={p.job.ConfirmedToolShort}, red={AITunnel.LastToolShortRed}, why='{p.job.Reason}'");
        }, "C11f-oov-immune");
        // Open a 1-tile detour around the immune wall at (20,0) -> path detours around (20,0) and crosses protected floor at (19,1)
        {
            foreach (var dp in new[] { new int2(19, 1), new int2(20, 1), new int2(21, 1) })
            {
                var c = Sim.Map[dp]; c.Kind = dp.x == 19 ? K.ImmuneFloor : K.Open;
                Sim.Map[dp] = Sim.Observe(c);
            }
            var det = Plans(one, allBlocks, true, false, out _)[0];
            bool ok = det.plan != null && det.plan.walls.Count == 0 && det.plan.path.Exists(q => math.all(q == new int2(19, 1))) && !det.plan.path.Exists(q => math.all(q == new int2(20, 0)));
            if (!ok) Fail($"C11f immune detour + protected floor: plan={det.plan != null}, walls={det.plan?.walls.Count}");
        }
        // In-view live K.ImmuneWall overrides stale Wall memory, blocks without ToolShort, and detours when open
        Corridor(AIMapWhy.Wall, memTileset: 1, liveKind: K.ImmuneWall, sideKind: K.Obj);
        Sim.Pos = new float3(18, 0, 0);
        {
            var liveImm = Plans(one, allBlocks, true, false, out _)[0];
            var liveBody = Body(t, allBlocks);
            bool blockOk = liveImm.plan == null && !liveImm.job.ConfirmedToolShort && AITunnel.LastToolShortRed == 0
                && liveImm.job.Reason.Contains("피해 면역(보호) 벽") && !liveImm.job.Reason.Contains("도구 부족")
                && liveBody.Result == null && !liveBody.ConfirmedToolShort;
            if (!blockOk) Fail($"C11f in-view live immune wall: plan={liveImm.plan != null}, confTS={liveImm.job.ConfirmedToolShort}, red={AITunnel.LastToolShortRed}, why='{liveImm.job.Reason}'");
            foreach (var dp in new[] { new int2(19, 1), new int2(20, 1), new int2(21, 1) })
            {
                var c = Sim.Map[dp]; c.Kind = dp.x == 19 ? K.ImmuneFloor : K.Open;
                Sim.Map[dp] = Sim.Observe(c);
            }
            var liveDet = Plans(one, allBlocks, true, false, out _)[0];
            bool detOk = liveDet.plan != null && liveDet.plan.walls.Count == 0 && liveDet.plan.path.Exists(q => math.all(q == new int2(19, 1))) && !liveDet.plan.path.Exists(q => math.all(q == new int2(20, 0)));
            if (!detOk) Fail($"C11f in-view live immune detour: plan={liveDet.plan != null}, walls={liveDet.plan?.walls.Count}");
        }
        // In-view immune wall lifted -> immediately diggable again
        Corridor(AIMapWhy.ImmuneWall, memTileset: 1, liveKind: K.Wall, sideKind: K.Obj);
        Sim.Pos = new float3(18, 0, 0);
        {
            var lifted = Plans(one, allBlocks, true, false, out _)[0];
            bool ok = lifted.plan != null && lifted.plan.walls.Count == 1 && math.all(lifted.plan.walls[0].p == new int2(20, 0));
            if (!ok) Fail($"C11f in-view immunity lifted: plan={lifted.plan != null}, walls={lifted.plan?.walls.Count}");
        }

        // C11g: 4-combination mixed-path checks (immune-only, tool-short-only, front-immune+side-toolshort, front-toolshort+side-immune) across merged, separate, shared
        {
            Sim.Pos = new float3(0, 0, 0);
            Sim.ViewRadius = 6f;
            void RunCombo(string name, byte frontWhy, byte frontTs, byte sideWhy, byte sideTs, bool expectToolShort, bool expectImmuneWords, bool expectSideToolShortObserved, bool expectSideImmuneObserved)
            {
                Corridor(frontWhy, memTileset: frontTs, liveKind: K.Open, sideKind: K.Obj);
                // Side dead-end wall at (-2,0) behind start (in view so live Kind is actually observed by all 3 searches, not toward target (28,0))
                var sc = Sim.Map[new int2(-2, 0)];
                sc.Kind = sideWhy == AIMapWhy.ImmuneWall ? K.ImmuneWall : sideWhy == AIMapWhy.Wall ? K.Wall : K.Obj;
                sc.Tileset = sideTs;
                sc.Map = AITravel.MapBlocked; sc.Why = sideWhy; sc.HasMemTileset = AIMapWhy.HasTileset(sideWhy); sc.MemTileset = sideTs; sc.MemTilesetUnknown = false; sc.OverGround = false;
                Sim.Map[new int2(-2, 0)] = sc;
                var mergedP = Plans(one, allBlocks, true, false, out _)[0];
                int mergedRed = AITunnel.LastToolShortRed;
                bool prevMergeOff = AITunnel.PlanBatch.MergeOff;
                (string line, TunnelPlan plan, long cost, AITunnel.PlanJob job) sepP;
                int sepRed;
                try { AITunnel.PlanBatch.MergeOff = true; sepP = Plans(one, allBlocks, true, false, out _)[0]; sepRed = AITunnel.LastToolShortRed; }
                finally { AITunnel.PlanBatch.MergeOff = prevMergeOff; }
                var sb = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
                while (!sb.StepCapture(32)) { }
                while (!sb.StepSearches(64)) { }
                var sh = sb.BeginPlan(t);
                while (!sh.Step(64)) { }
                int shRed = AITunnel.LastToolShortRed;
                Program.ReleaseBatch(sb);
                bool sideTsOk = !expectSideToolShortObserved || (mergedP.job.Reason.Contains("그 밖에 본") && sepP.job.Reason.Contains("그 밖에 본") && sh.Reason.Contains("그 밖에 본"));
                bool sideImmOk = !expectSideImmuneObserved ? (expectImmuneWords || (mergedP.job.ImmuneWallCount == 0 && sepP.job.ImmuneWallCount == 0 && sh.ImmuneWallCount == 0))
                    : (mergedP.job.ImmuneWallCount > 0 && sepP.job.ImmuneWallCount > 0 && sh.ImmuneWallCount > 0);
                bool ok = mergedP.plan == null && sepP.plan == null && sh.Result == null
                    && mergedP.job.ConfirmedToolShort == expectToolShort && sepP.job.ConfirmedToolShort == expectToolShort && sh.ConfirmedToolShort == expectToolShort
                    && (expectToolShort ? (mergedRed > 0 && sepRed > 0 && shRed > 0) : (mergedRed == 0 && sepRed == 0 && shRed == 0))
                    && (!expectImmuneWords || (mergedP.job.Reason.Contains("피해 면역(보호) 벽") && sepP.job.Reason.Contains("피해 면역(보호) 벽") && sh.Reason.Contains("피해 면역(보호) 벽")))
                    && (!expectToolShort ? (!mergedP.job.Reason.Contains("도구 부족") && !sepP.job.Reason.Contains("도구 부족") && !sh.Reason.Contains("도구 부족")) : (mergedP.job.Reason.Contains("도구 부족") && sepP.job.Reason.Contains("도구 부족") && sh.Reason.Contains("도구 부족")))
                    && sideTsOk && sideImmOk;
                if (!ok) Fail($"C11g {name}: m=({mergedP.job.ConfirmedToolShort},{mergedRed},imm={mergedP.job.ImmuneWallCount},'{mergedP.job.Reason}') s=({sepP.job.ConfirmedToolShort},{sepRed},imm={sepP.job.ImmuneWallCount},'{sepP.job.Reason}') sh=({sh.ConfirmedToolShort},{shRed},imm={sh.ImmuneWallCount},'{sh.Reason}')");
            }
            RunCombo("immune-only", AIMapWhy.ImmuneWall, 1, AIMapWhy.Object, 0, false, true, false, false);
            RunCombo("toolshort-only", AIMapWhy.Wall, 4, AIMapWhy.Object, 0, true, false, false, false);
            RunCombo("front-immune+side-toolshort", AIMapWhy.ImmuneWall, 1, AIMapWhy.Wall, 4, false, true, true, false);
            RunCombo("front-toolshort+side-immune", AIMapWhy.Wall, 4, AIMapWhy.ImmuneWall, 1, true, false, false, true);

            // Unbounded (!frontRun) search with immune wall present must clear LastToolShortRed and keep ConfirmedToolShort false
            Corridor(AIMapWhy.ImmuneWall, memTileset: 1, liveKind: K.Open, sideKind: K.Obj);
            {
                var sc = Sim.Map[new int2(-2, 0)];
                sc.Kind = K.Wall; sc.Tileset = 4; sc.Map = AITravel.MapBlocked; sc.Why = AIMapWhy.Wall; sc.HasMemTileset = true; sc.MemTileset = 4; sc.MemTilesetUnknown = false; sc.OverGround = false;
                Sim.Map[new int2(-2, 0)] = sc;
                AITunnel.PlanBatch.WindowOff = true;
                try
                {
                    var unb = Plans(one, allBlocks, true, false, out _)[0];
                    int unbRed = AITunnel.LastToolShortRed;
                    var unbBody = Body(t, allBlocks);
                    int unbBodyRed = AITunnel.LastToolShortRed;
                    bool unbOk = unb.plan == null && !unb.job.ConfirmedToolShort && unbRed == 0 && unb.job.ImmuneWallCount > 0
                        && unbBody.Result == null && !unbBody.ConfirmedToolShort && unbBodyRed == 0 && unbBody.ImmuneWallCount > 0;
                    if (!unbOk) Fail($"C11g unbounded mixed immune+toolshort: m=({unb.job.ConfirmedToolShort},{unbRed},imm={unb.job.ImmuneWallCount},'{unb.job.Reason}') body=({unbBody.ConfirmedToolShort},{unbBodyRed},imm={unbBody.ImmuneWallCount},'{unbBody.Reason}')");
                }
                finally { AITunnel.PlanBatch.WindowOff = false; }
            }
        }

        Console.WriteLine("C11 out-of-view memory: 0 out-of-view tr.Read across Wall/Root/Water/Pit/Lava/WaterOverGround/LegacyUnknown/Object/ImmuneWall, live in-view override, validation, protected root 2-pass guard, and 4-combo immune/tool-short parity OK");
    }
}
