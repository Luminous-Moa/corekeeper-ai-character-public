using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static class HoeFloorTests
{
    private sealed class TestWayNow : IWayNow
    {
        public float T;
        public long U;
        public float Now => T;
        public long Unix => U;
        public (int x, int y) Body => (0, 0);
        public int Room => 0;
        public bool InRange(int x, int y) => true;
        public byte MapCell(int x, int y) => WayRing.Walk;
        public byte MapWhy(int x, int y) => 0;
        public int Tool => -1;
        public long Layer(int x, int y) => 0;
        public int GroundAt(int x, int y) => -1;
        public byte TileState(int x, int y) => 255;
    }

    private static AIFarmRange.Cell NatSlime(int itemId = 101)
        => new AIFarmRange.Cell { NonGround = true, Slime = true, FloorItemId = itemId };

    private static AIFarmRange.Cell NatChrysalis(int itemId = 201)
        => new AIFarmRange.Cell { NonGround = true, Chrysalis = true, FloorItemId = itemId };

    private static AIFarmRange.Cell ArtificialFloor()
        => new AIFarmRange.Cell { NonGround = true };

    private static AIFarmRange.Cell[] FillBox(int2 boxStart, int boxSide, Func<int2, AIFarmRange.Cell> cellAt)
    {
        var tiles = AIFarmRange.Tiles(boxStart, boxSide);
        var cells = new AIFarmRange.Cell[tiles.Count];
        for (int i = 0; i < tiles.Count; i++) cells[i] = cellAt(tiles[i]);
        return cells;
    }

    public static void Run()
    {
        // HF1: IsNaturalFloor vs IsArtificialFloor and AIFarmRange.Floor(chrysalis) unchanged
        {
            var slime = NatSlime();
            var chrys = NatChrysalis();
            var art = ArtificialFloor();
            var rail = new AIFarmRange.Cell { NonGround = true, Rail = true };
            bool ok = AIHoeFloorRules.IsNaturalFloor(slime)
                && AIHoeFloorRules.IsNaturalFloor(chrys)
                && !AIHoeFloorRules.IsNaturalFloor(art)
                && !AIHoeFloorRules.IsNaturalFloor(rail)
                && !AIHoeFloorRules.IsArtificialFloor(slime)
                && !AIHoeFloorRules.IsArtificialFloor(chrys)
                && AIHoeFloorRules.IsArtificialFloor(art)
                && !AIHoeFloorRules.IsArtificialFloor(rail)
                && AIFarmRange.Floor(chrys);
            Program.Check(ok, "HF1. IsNaturalFloor/IsArtificialFloor separation preserves AIFarmRange.Floor(chrysalis)");
        }

        // HF2: JudgePress protection blocks
        {
            var target = new int2(5, 5);
            var ctx = new HoeFloorPressCtx { FilterItemId = 0, MaxGain = -1, InArea = null };
            var start = AIFarmRange.Start((float2)target, 3);

            HoeFloorPressVerdict EvalWith(int2 blockerTile, AIFarmRange.Cell blocker)
            {
                var c = FillBox(start, 3, t => t.Equals(blockerTile) ? blocker : NatSlime());
                return AIHoeFloorRules.JudgePress(c, start, 3, target, ctx);
            }

            var vOriginImm = EvalWith(start, new AIFarmRange.Cell { NonGround = true, Slime = true, Immune = true, FloorItemId = 101 });
            var vInnerImm = EvalWith(new int2(6, 6), new AIFarmRange.Cell { NonGround = true, Slime = true, Immune = true, FloorItemId = 101 });
            var vRipe = EvalWith(new int2(6, 5), new AIFarmRange.Cell { HasCrop = true, Ripe = true, Dug = true });
            var vUnripe = EvalWith(new int2(6, 5), new AIFarmRange.Cell { HasCrop = true, Ripe = false, Dug = true });
            var vRootPlant = EvalWith(new int2(6, 5), new AIFarmRange.Cell { HasCrop = true, Ripe = false, RootPlant = true, Dug = true });
            var vRail = EvalWith(new int2(6, 5), new AIFarmRange.Cell { NonGround = true, Rail = true });
            var vArt = EvalWith(new int2(6, 5), ArtificialFloor());
            var vDigObj = EvalWith(new int2(6, 5), new AIFarmRange.Cell { DigObject = true });
            var vObj = EvalWith(new int2(6, 5), new AIFarmRange.Cell { Object = true, Ground = true });
            var vUnknown = EvalWith(new int2(6, 5), new AIFarmRange.Cell { Unknown = true });

            bool ok = !vOriginImm.Ok && vOriginImm.BlockTag == "immune"
                && !vInnerImm.Ok && vInnerImm.BlockTag == "immune"
                && !vRipe.Ok && vRipe.BlockTag == "ripe"
                && !vUnripe.Ok && vUnripe.BlockTag == "unripe"
                && !vRootPlant.Ok && vRootPlant.BlockTag == "unripe"
                && !vRail.Ok && vRail.BlockTag == "rail"
                && !vArt.Ok && vArt.BlockTag == "artificial_floor"
                && !vDigObj.Ok && vDigObj.BlockTag == "dig_object"
                && !vObj.Ok && vObj.BlockTag == "object"
                && !vUnknown.Ok && vUnknown.BlockTag == "unknown";
            Program.Check(ok, "HF2. JudgePress blocks immune, ripe/unripe/RootPlant crops, rail, artificial floor, dig_object, object, unknown");
        }

        // HF3: ChoosePress auto-reduction 5x5 -> 3x3 -> 2x2 -> 1x1 and non-resizable
        {
            var target = new int2(10, 10);
            AIFarmSizer.Box(target, 5, out var boxStart, out int boxSide);
            var ctx = new HoeFloorPressCtx { FilterItemId = 101, MaxGain = -1, InArea = t => t.x >= 9 && t.x <= 11 && t.y >= 9 && t.y <= 11 };

            // Outer tile (12,10) is outside InArea -> 5x5 rejected, 3x3 (9..11) accepted
            var box3 = FillBox(boxStart, boxSide, t => NatSlime(101));
            var c3 = AIHoeFloorRules.ChoosePress(box3, boxStart, boxSide, target, 5, true, ctx);

            // Tile (11,11) has another natural floor (201) -> 3x3 rejected, 2x2 (Start(10,10,2)=(10,10)->10..11? Wait: Even(9.5)=10 -> 10..11)
            // Let's place blocker at (9,9) which is inside 3x3 (9..11) but outside 2x2 (10..11)
            var box2 = FillBox(boxStart, boxSide, t => t.Equals(new int2(9, 9)) ? NatChrysalis(201) : NatSlime(101));
            var c2 = AIHoeFloorRules.ChoosePress(box2, boxStart, boxSide, target, 5, true, ctx);

            // Place blocker at (11,10) which is inside 2x2 (10..11) -> shrinks to 1x1
            var box1 = FillBox(boxStart, boxSide, t => t.Equals(new int2(11, 10)) ? new AIFarmRange.Cell { Object = true } : NatSlime(101));
            var c1 = AIHoeFloorRules.ChoosePress(box1, boxStart, boxSide, target, 5, true, ctx);

            // Non-resizable 2x2 with blocker at (11,10) -> Found=false immediately
            var cFixed = AIHoeFloorRules.ChoosePress(box1, boxStart, boxSide, target, 2, false, ctx);

            // 1x1 blocked by immune on target -> Found=false + BlockTag="immune"
            var boxImm = FillBox(boxStart, boxSide, t => t.Equals(target) ? new AIFarmRange.Cell { NonGround = true, Slime = true, Immune = true, FloorItemId = 101 } : NatSlime(101));
            var cImm = AIHoeFloorRules.ChoosePress(boxImm, boxStart, boxSide, target, 3, true, ctx);

            bool ok = c3.Found && c3.Size == 3 && c3.Gain == 9
                && c2.Found && c2.Size == 2 && c2.Gain == 4
                && c1.Found && c1.Size == 1 && c1.Gain == 1
                && !cFixed.Found && cFixed.BlockTag == "object"
                && !cImm.Found && cImm.BlockTag == "immune";
            Program.Check(ok, $"HF3. ChoosePress auto-shrink (3={c3.Size}, 2={c2.Size}, 1={c1.Size}, fixed={cFixed.Found}/{cFixed.BlockTag}, imm={cImm.Found}/{cImm.BlockTag})");
        }

        // HF4: MaxGain limit contract (-1 unlimited, 0 denied, 2 shrinks 3x3 with 5 tiles to <=2)
        {
            var target = new int2(4, 4);
            AIFarmSizer.Box(target, 3, out var boxStart, out int boxSide);
            // 5 natural floor tiles in cross shape around (4,4): (4,4),(3,4),(5,4),(4,3),(4,5)
            bool IsCross(int2 t) => t.Equals(target) || t.Equals(new int2(3, 4)) || t.Equals(new int2(5, 4)) || t.Equals(new int2(4, 3)) || t.Equals(new int2(4, 5));
            var box = FillBox(boxStart, boxSide, t => IsCross(t) ? NatSlime(101) : new AIFarmRange.Cell { Ground = true });

            var cUnlim = AIHoeFloorRules.ChoosePress(box, boxStart, boxSide, target, 3, true, new HoeFloorPressCtx { MaxGain = -1 });
            var cZero = AIHoeFloorRules.ChoosePress(box, boxStart, boxSide, target, 3, true, new HoeFloorPressCtx { MaxGain = 0 });
            var cCap2 = AIHoeFloorRules.ChoosePress(box, boxStart, boxSide, target, 3, true, new HoeFloorPressCtx { MaxGain = 2 });

            bool ok = cUnlim.Found && cUnlim.Size == 3 && cUnlim.Gain == 5
                && !cZero.Found && cZero.BlockTag == "max_gain"
                && cCap2.Found && cCap2.Size <= 2 && cCap2.Gain <= 2;
            Program.Check(ok, $"HF4. MaxGain contract (unlim={cUnlim.Size}/{cUnlim.Gain}, zero={cZero.Found}/{cZero.BlockTag}, cap2={cCap2.Size}/{cCap2.Gain})");
        }

        // HF5: OrderStands and OrderTargetsSafeFirst
        {
            var stands = new List<StandOption>
            {
                new StandOption { Tile = new int2(0, 0), IsUnsafeFloor = false, IsTarget = true, DistFromMe = 0.5f, Diagonal = false },
                new StandOption { Tile = new int2(1, 0), IsUnsafeFloor = true, IsTarget = false, DistFromMe = 0.2f, Diagonal = false },
                new StandOption { Tile = new int2(1, 1), IsUnsafeFloor = false, IsTarget = false, DistFromMe = 1.5f, Diagonal = true },
                new StandOption { Tile = new int2(0, 1), IsUnsafeFloor = false, IsTarget = false, DistFromMe = 1.5f, Diagonal = false },
            };
            var approach = new[] { new int2(1, 0), new int2(2, 0), new int2(3, 0) };
            Program.Check(!AIHoeFloorRules.CanApproach(approach, t => t.x == 2)
                && AIHoeFloorRules.CanApproach(approach, t => t.x == 4),
                "a dry stand beyond an unsafe intermediate tile is not a safe approach");
            var ordered = AIHoeFloorRules.OrderStands(stands);
            bool standsOk = ordered[0].Tile.Equals(new int2(0, 1))
                && ordered[1].Tile.Equals(new int2(1, 1))
                && ordered[2].Tile.Equals(new int2(0, 0))
                && ordered[3].Tile.Equals(new int2(1, 0));

            var unsafeOnly = AIHoeFloorRules.OrderStands(new List<StandOption>
            {
                new StandOption { Tile = new int2(2, 0), IsUnsafeFloor = true, IsTarget = false, DistFromMe = 2f, Diagonal = false },
                new StandOption { Tile = new int2(1, 0), IsUnsafeFloor = true, IsTarget = false, DistFromMe = 1f, Diagonal = false },
            });
            bool fallbackOk = unsafeOnly.Count == 2 && unsafeOnly[0].Tile.Equals(new int2(1, 0));

            var targets = new List<int2> { new int2(1, 0), new int2(3, 0), new int2(2, 0) };
            var orderedTargets = AIHoeFloorRules.OrderTargetsSafeFirst(targets, t => t.x == 3, new float2(0, 0));
            bool targetOk = orderedTargets[0].Equals(new int2(3, 0)) && orderedTargets[1].Equals(new int2(1, 0)) && orderedTargets[2].Equals(new int2(2, 0));

            Program.Check(standsOk && fallbackOk && targetOk, "HF5. OrderStands avoids unsafe floors and prefers non-target orthogonal; OrderTargetsSafeFirst puts outer safe-stand targets first");
        }

        // HF6: AIAreaVerdict.Of + AIStepResult + StepBasisWay isolation
        {
            var verdict = AIAreaVerdict.Of(2, null, new[] { (1, 1), (9, 9) }, (x, y) => x >= 0 && x <= 2 && y >= 0 && y <= 2);
            bool vOk = verdict.DoneN == 2 && verdict.Held.Count == 1 && verdict.NotDone == 1;

            var cfDone = AIStepResult.Decide(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, GoalDo = "clear_floor", DoneN = 3, GroundCut = 0, HeldCut = 0, RootCut = 0 });
            var cfPart = AIStepResult.Decide(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, GoalDo = "clear_floor", DoneN = 2, GroundCut = 0, HeldCut = 1, RootCut = 0, HeldTiles = new List<(int, int)> { (1, 1) } });
            var farmPart = AIStepResult.Decide(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, GoalDo = "farm", DoneN = 2, GroundCut = 0, HeldCut = 1, RootCut = 0, HeldTiles = new List<(int, int)> { (1, 1) } });
            var wrongWhere = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, GoalDo = "clear_floor", Why = StepWhy.WrongWhere, Detail = "지정 구역에 치울 자연 바닥이 없음" });

            var mem = new AIWayMemory();
            var basis = new StepBasisWay(() => mem);
            var now = new TestWayNow { T = 10f, U = 1700000000 };
            mem.NoteFarmTile(now, 1, 1, WayReason.FarmHold, "hoe", 1, "농사 보류", "농사 보류");
            var cfBasis = basis.Of(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, GoalDo = "clear_floor", DoneN = 2, HeldCut = 1, HeldTiles = new List<(int, int)> { (1, 1) }, Basis = "면역 칸 (1,1)", Unix = 1700000050 });
            var farmBasis = basis.Of(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, GoalDo = "farm", DoneN = 2, HeldCut = 1, HeldTiles = new List<(int, int)> { (1, 1) }, Basis = "범위 다 봄", Unix = 1700000050 });

            bool ok = vOk
                && cfDone.Outcome == "completed"
                && cfPart.Outcome == "blocked" && cfPart.PlaceBound && AIStepResult.DefaultEndWhy(cfPart) == "바닥 청소 범위 막힘(된 칸 2/3)"
                && farmPart.Outcome == "blocked" && AIStepResult.DefaultEndWhy(farmPart) == "밭 범위 막힘(된 칸 2/3)"
                && wrongWhere.Outcome == "blocked" && wrongWhere.Cls == "wrong_where" && wrongWhere.PlaceBound
                && cfBasis.Count == 0 && cfBasis.Words == "면역 칸 (1,1)"
                && farmBasis.Count == 1;
            Program.Check(ok, "HF6. clear_floor AreaEnd/ExecBlocked PlaceBound, DefaultEndWhy, and StepBasisWay farm-memory isolation");
        }

        // HF7: AIGatherScript, AIAvoidRules, AIFieldChoices hoe_tile support and HoeShort block
        {
            var objKeys = GatherScriptState.ObjectKeys(null, "hoe_tile:3,4");
            bool setsOk = objKeys.Count == 1 && objKeys[0] == "hoe_tile:3,4"
                && Array.IndexOf(AIAvoidRules.MoveKinds, "hoe_tile") >= 0
                && Array.IndexOf(AIFieldChoices.GatherKinds, "hoe_tile") >= 0;

            var st = new GatherScriptState(1);
            var facts = new GatherFacts { Now = 10f, Hp = 100, MaxHp = 100, Hunger = 100, HoeShort = true };
            var rows = new List<GatherRow> { new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" } };
            var pick = st.Decide(rows, facts, GatherScriptParams.Default);
            bool blockOk = pick.Blocked && pick.HoeMissing && pick.BlockWhy == StepWhy.NoItem;
            Program.Check(setsOk && blockOk, "HF7. hoe_tile registered in GatherScript/AvoidRules/FieldChoices and HoeShort blocks with NoItem");
        }

        // HF8: AIReportGoalGround clear_floor spec and Tile.Cover formatting
        {
            var spTile = AIReportGoalGround.TryResolveSpec("clear_floor", "tile:1,2");
            var spRect = AIReportGoalGround.TryResolveSpec("clear_floor", "rect:0,0,2,2");
            var spLine = AIReportGoalGround.TryResolveSpec("clear_floor", "line:0,0,3,0");
            var spBase = AIReportGoalGround.TryResolveSpec("clear_floor", "base");
            var tile = new AIReportGoalGround.Tile { Ground = "GroundDirt", Cover = "GroundSlime" };
            var sum = AIReportGoalGround.Summarize(1, 0, new[] { tile }, "clear_floor", null);
            bool ok = spTile != null && spRect != null && spLine != null && spBase == null
                && sum != null && sum.Ground != null && sum.Ground.Contains("덮개 GroundSlime");
            Program.Check(ok, $"HF8. AIReportGoalGround supports clear_floor shapes and renders Tile.Cover ({sum?.Ground})");
        }

        {
            var g = new CombatGround(4);
            bool Trigger(out int2 tile, BossAction action = BossAction.OrbitAttack, bool hard = false,
                bool eat = false, bool invuln = false, bool locked = false, float hp = 1f, float until = 0f)
                => AIHoeFloorRules.CanTriggerCombatHoe(g, float2.zero, new float2(1, 0), action,
                    hard, eat, invuln, locked, 10f, until, hp, 0.35f, out tile);
            g.Build(0, 0, 1, (int x, int y, out byte cell, out bool slow, out bool shut, out bool damage, out bool natural) =>
            {
                cell = CombatGround.Open;
                slow = shut = damage = false;
                natural = y == 0 || y == 1;
            });
            bool ok = g.NaturalFloorCount == 18 && g.DamageFloorCount == 0 && Trigger(out var under, locked: true)
                && under.Equals(int2.zero) && !Trigger(out _, hard: true) && !Trigger(out _, eat: true)
                && !Trigger(out _, invuln: true) && !Trigger(out _, hp: 0.35f) && !Trigger(out _, until: 11f)
                && !Trigger(out _, BossAction.EvadeAndHeal) && !Trigger(out _, BossAction.Retreat);
            foreach (var floor in new[] { NatSlime(), NatChrysalis() })
            {
                g.Build(0, 0, 2, (x, y) => CombatGround.Open,
                    naturalFloor: (x, y) => x == 0 && y == 0 && AIHoeFloorRules.IsNaturalFloor(floor));
                ok &= Trigger(out _) && g.NaturalFloorCount == 1;
            }
            g.Build(0, 0, 3, (x, y) => CombatGround.Open, damageFloor: (x, y) => true);
            ok &= g.DamageFloorCount > 0 && g.NaturalFloorCount == 0 && !Trigger(out _);
            g.Build(0, 0, 4, (x, y) => x == 0 ? CombatGround.Object : CombatGround.Open,
                naturalFloor: (x, y) => y == 0 && (x == 0 || x == 1));
            ok &= g.NaturalFloorCount == 1 && !Trigger(out _, locked: true)
                && Trigger(out var ahead, BossAction.AttackPriority) && ahead.Equals(new int2(1, 0));
            g.Invalidate();
            ok &= !g.Built && g.ReadDue(0f, 0f, 4f, 0.25f) && !Trigger(out _);
            Program.Check(ok, "HF9. Natural floor trigger, foot vs path, health, input ownership and invalidation");
        }
        {
            var target = new int2(5, 5);
            var origin = new int2(3, 3);
            var torch = new int2(4, 4);
            bool ok = AIHoeFloorRules.IsStartInHoeBounds(new float2(1.25f, -1.25f), int2.zero, 1)
                && !AIHoeFloorRules.IsStartInHoeBounds(new float2(1.30f, 0f), int2.zero, 1);
            var blockers = new[]
            {
                new AIFarmRange.Cell { Object = true }, new AIFarmRange.Cell { Immune = true },
                new AIFarmRange.Cell { HasCrop = true, Ripe = true }, ArtificialFloor(),
                new AIFarmRange.Cell { Rail = true }, new AIFarmRange.Cell { DigObject = true },
            };
            foreach (var blocker in blockers)
            {
                var box = FillBox(origin, 5, t => t.Equals(torch) ? blocker
                    : t.Equals(target) || t.Equals(new int2(7, 7)) || t.Equals(new int2(7, 6)) ? NatSlime() : default);
                var c = AIHoeFloorRules.PickCombatStart(box, origin, 5, target, (float2)target, 3);
                ok &= c.Found && c.Gain == 3 && c.Start.Equals(target) && !AIFarmRange.Inside(c.Start, 3, torch);
                var blocked = FillBox(origin, 5, t => t.Equals(target) ? NatChrysalis() : blocker);
                ok &= !AIHoeFloorRules.PickCombatStart(blocked, origin, 5, target, (float2)target, 3).Found;
            }
            var plain = FillBox(origin, 5, t => NatSlime());
            ok &= AIHoeFloorRules.PickCombatStart(plain, origin, 5, target, (float2)target, 3).Start.Equals(torch);
            Program.Check(ok, "HF10. Unclamped reach, protected offsets, maximum gain and centered tie");
        }
    }
}
