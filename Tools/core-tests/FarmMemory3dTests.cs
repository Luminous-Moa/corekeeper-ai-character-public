using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

internal sealed class FarmTestNow : IWayNow, IWayBodyKnown
{
    public float T;
    public long U = 1700000000;
    public (int x, int y) B;
    public int R = 0;
    public bool Known = true;
    public int ToolV = -1;
    public readonly Dictionary<(int, int), byte> Map = new Dictionary<(int, int), byte>();
    public readonly Dictionary<(int, int), int> Grounds = new Dictionary<(int, int), int>();
    public readonly Dictionary<(int, int), byte> Tiles = new Dictionary<(int, int), byte>();

    public bool BodyKnown => Known;
    public float Now => T;
    public long Unix => U + (long)T;
    public (int x, int y) Body => B;
    public int Room => R;
    public bool InRange(int x, int y) => Math.Max(Math.Abs(x - B.x), Math.Abs(y - B.y)) <= AIWindowLeg.Radius;
    public byte MapCell(int x, int y) => Map.TryGetValue((x, y), out var v) ? v : WayRing.Unseen;
    public byte MapWhy(int x, int y) => AIMapWhy.Wall;
    public int Tool => ToolV;
    public long Layer(int x, int y) => 0;
    public int GroundAt(int x, int y) => Grounds.TryGetValue((x, y), out var g) ? g : -1;
    public byte TileState(int x, int y) => Tiles.TryGetValue((x, y), out var s) ? s : (byte)255;
}

public static class FarmMemory3dTests
{
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel));

    public static void Run()
    {
        PartA();
        PartB();
        PartC();
    }

    static void PartA()
    {
        // 1. Per-tile GroundMismatch: -1 (out of view) keeps all 6 live; 1 tile turning Dirt releases ONLY that 1 tile.
        {
            var mem = new AIWayMemory();
            var me = new FarmTestNow { T = 10f };
            for (int x = 0; x < 6; x++)
                mem.NoteFarmGroundMismatch(me, x, 0, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt, Turf");

            // Out of view / unloaded (-1): nothing releases even after CheckSeconds
            me.T = 20f;
            var liveOut = mem.LiveWhere(r => r.Reason == WayReason.GroundMismatch, me);
            bool keptOutOfView = liveOut.Count == 6 && mem.Tombs.Count == 0;

            // Observe all 6 tiles: only (2,0) changed from Crystal(13) to Dirt(1)
            for (int x = 0; x < 6; x++) me.Grounds[(x, 0)] = x == 2 ? 1 : 13;
            me.T = 30f;
            var liveAfter = mem.LiveWhere(r => r.Reason == WayReason.GroundMismatch, me);
            bool partialRelease = liveAfter.Count == 5 && mem.Tombs.Count == 1
                && mem.Tombs[0].Place.X == 2 && mem.Tombs[0].Place.Y == 0 && mem.Tombs[0].ReleasedBy == "ground"
                && !liveAfter.Exists(r => r.Place.X == 2 && r.Place.Y == 0);
            Program.Check(keptOutOfView && partialRelease,
                $"FM1. per-tile GroundMismatch: -1 keeps 6 live ({keptOutOfView}), 1 of 6 changed to Dirt releases only that 1 by ground (live {liveAfter.Count}, tombs {mem.Tombs.Count})");
        }

        // 2. Short farm reasons: 120s first, 600s second, TileState bit change releases by "farm"
        {
            var mem = new AIWayMemory();
            var me = new FarmTestNow { T = 0f };
            me.Tiles[(5, 5)] = 1; // dug only
            var r1 = mem.NoteFarmTile(me, 5, 5, WayReason.FarmNoChange, "plant", 1, "눌러도 칸 상태가 바뀌지 않음", "6회 변화 없음");
            bool c1 = mem.Cap(r1) == 120f && mem.FarmTileHeld("plant", 5, 5, me) && !mem.FarmTileHeld("water", 5, 5, me);
            // Named chooser never skips
            var named = mem.AskFarmTile(WayChooser.Named, 5, 5, "plant", me);
            bool namedOk = named.Kind == WayVerdictKind.UseWithFact && !named.Skip && named.Rec == r1;
            // Time expiry + second failure => 600s
            me.T = 125f;
            bool expired = !mem.FarmTileHeld("plant", 5, 5, me) && r1.ReleasedBy == "time";
            var r2 = mem.NoteFarmTile(me, 5, 5, WayReason.FarmNoChange, "plant", 1, "눌러도 칸 상태가 바뀌지 않음", "다시 변화 없음");
            bool c2 = r2.Count == 2 && mem.Cap(r2) == 600f;
            // TileState bit change (e.g. watered bit 2 set => 3) releases by "farm"
            me.Tiles[(5, 5)] = 3;
            me.T = 135f;
            bool relFarm = !mem.FarmTileHeld("plant", 5, 5, me) && r2.ReleasedBy == "farm";
            Program.Check(c1 && namedOk && expired && c2 && relFarm,
                $"FM2. FarmNoChange: 120s ({c1}), Named never skips ({namedOk}), 2nd fail 600s ({c2}), TileState bit flip releases by farm ({relFarm})");
        }

        // 3. NoStand persistent (Reloads=true) and releases by "map" when surrounding ring changes
        {
            var mem = new AIWayMemory();
            var me = new FarmTestNow { T = 0f };
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) me.Map[(10 + dx, 10 + dy)] = WayRing.Blocked;
            var ev = WayRing.Of(me, new[] { (10, 10) }, 1, false);
            var ns = mem.NoteFarmTile(me, 10, 10, WayReason.NoStand, "hoe", 255, "옆에 설 칸 없음", "옆에 설 칸 없음", ev);
            var rows = mem.ToRows();
            var reloaded = new AIWayMemory();
            reloaded.FromRows(rows, 50f);
            me.T = 56f;
            bool stillHeld = reloaded.FarmTileHeld("plant", 10, 10, me); // NoStand sub="" applies across farm acts
            me.Map[(11, 10)] = WayRing.Walk;
            me.T = 65f;
            bool relMap = !reloaded.FarmTileHeld("plant", 10, 10, me) && reloaded.Tombs.Count == 1 && reloaded.Tombs[0].ReleasedBy == "map";
            Program.Check(AIWayMemory.Reloads(WayReason.NoStand) && ns != null && stillHeld && relMap,
                $"FM3. NoStand persists across reload ({stillHeld}) and releases by map when neighbor opens ({relMap})");
        }

        // 4. ChoiceReasons excludes GroundMismatch & NoStand so non-farm candidates are not falsely skipped; IsGoalDesignated includes "root"
        {
            var mem = new AIWayMemory();
            var me = new FarmTestNow { T = 0f };
            mem.NoteFarmGroundMismatch(me, 3, 4, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
            mem.NoteFarmTile(me, 7, 8, WayReason.NoStand, "plant", 255, "옆에 설 칸 없음", "옆에 설 칸 없음", WayRing.Of(me, new[] { (7, 8) }, 1, false));
            var vDig = mem.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "dig", Key = "dig:3,4", HasTile = true, X = 3, Y = 4 }, me);
            var vMine = mem.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "mine", Key = "mine:7,8", HasTile = true, X = 7, Y = 8 }, me);
            var vRoot = mem.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "root", Key = "root:3,4", HasTile = true, X = 3, Y = 4 }, me);
            bool noFalseSkip = vDig.Kind == WayVerdictKind.Use && vMine.Kind == WayVerdictKind.Use && vRoot.Kind == WayVerdictKind.Use;
            bool rootDesig = AIWayMemory.IsGoalDesignated(GoalKind.Farm, "rect:0,0,2,2", "root", "root:1,1", true, false, 0, true, WalkTargetKind.None)
                && !AIWayMemory.IsGoalDesignated(GoalKind.Farm, "farm", "root", "root:1,1", true, false, 0, true, WalkTargetKind.None);
            Program.Check(noFalseSkip && rootDesig,
                $"FM4. ChoiceReasons ignores GroundMismatch/NoStand for dig/mine/root ({noFalseSkip}); IsGoalDesignated Farm covers root ({rootDesig})");
        }

        {
            var tile = new int2(-4, -6);
            var plan = new FarmPlanView();
            const string rock = "CarrockSeed", berry = "HeartBerrySeed", last = "BombPepperSeed";
            var grounds = new Dictionary<string, string> { [rock] = "Stone", [berry] = "Dirt", [last] = "Dirt" };
            int GroundCut(string item, string where, string patch)
            {
                plan.SeedOf[(tile.x, tile.y)] = patch;
                var groups = AIFarmPlotOrder.GroundChecks(plan, new[] { tile }, item, last, AIWayMemory.HasFarmCoordWhere(where));
                int count = 0;
                foreach (var group in groups)
                    if (grounds[group.Key] != "Stone") count += group.Value.Count;
                return count;
            }
            Program.Check(GroundCut("", "farm", rock) == 0 && GroundCut("", "farm", berry) == 1,
                "Itemless planting checks each Stone tile against its patch, even after BombPepper");
            foreach (string where in new[] { "", "farm" })
                Program.Check(GroundCut(berry, where, rock) == 0 && GroundCut(berry, where, berry) == 1
                    && GroundCut(berry, where, FarmPlanView.NoPatch) == 1 && GroundCut(berry, where, "") == 1,
                    $"Named seed on Stone excludes only another crop's patch in '{where}'");
            foreach (string where in new[] { "rect:-4,-6,0,-6", "tile:-4,-6" })
                Program.Check(GroundCut(berry, where, rock) == 1, $"Named seed checks even another crop's Stone at {where}");
            var input = new FarmPlanViewInput { Farm = new BasePlanFarm() };
            input.Farm.Crops.Add(new BasePlanCrop { Seed = rock, Tiles = 1 });
            input.Tiles.Add(new FarmPlanTile { X = tile.x, Y = tile.y, Seed = rock, Fix = true, Tilled = true, Mine = true, InView = true });
            var fixing = FarmPlanView.Make(input);
            var unnamed = AIFarmPlotOrder.GroundChecks(fixing, new[] { tile }, "", last, false);
            var general = AIFarmPlotOrder.GroundChecks(fixing, new[] { tile }, berry, last, false);
            var targeted = AIFarmPlotOrder.GroundChecks(fixing, new[] { tile }, berry, last, true);
            Program.Check(!fixing.SeedOf.ContainsKey((tile.x, tile.y)) && !fixing.PlantOn((tile.x, tile.y), null)
                && fixing.GroundFixLeft == 1 && fixing.Empty.Count == 0 && fixing.Tilled == 0
                && unnamed.Count == 1 && unnamed[rock].Contains(tile) && general.Count == 0
                && targeted.Count == 1 && targeted[berry].Contains(tile),
                "Pending ground fixes retain their assigned crop for diagnosis and stay out of planting candidates");
            plan.SeedOf[(-4, -6)] = rock;
            plan.SeedOf[(-3, -6)] = berry;
            plan.SeedOf[(-2, -6)] = FarmPlanView.NoPatch;
            var mixed = AIFarmPlotOrder.GroundChecks(plan, new[] { tile, new int2(-3,-6), new int2(-2,-6) }, "", last, false);
            Program.Check(mixed.Count == 3 && mixed[rock][0].x == -4 && mixed[berry][0].x == -3 && mixed[last][0].x == -2
                && AIFarmPlotOrder.GroundChecks(null, new[] { tile }, "", last, false)[last].Count == 1
                && AIFarmPlotOrder.GroundChecks(null, new[] { tile }, berry, last, false)[berry].Count == 1,
                "Mixed patches keep their own seeds. NoPatch and unplanned fields retain the fallback");
        }

        // 5. WayNotes.Say and UntilSay cover all 6 farm reasons
        {
            var reasons = new[] { WayReason.GroundMismatch, WayReason.NoStand, WayReason.FarmNoChange, WayReason.FarmHarm, WayReason.FarmSize, WayReason.FarmHold };
            bool sayOk = true, untilOk = true;
            foreach (var r in reasons)
            {
                if (WayNotes.Say(r) == r.ToString()) sayOk = false;
                string u = WayNotes.UntilSay(r, 90f);
                if (u == "90초 뒤 다시 고름" || u == "근거가 바뀌면 다시 고름") untilOk = false;
            }
            Program.Check(sayOk && untilOk, $"FM5. WayNotes.Say and UntilSay define Korean words for all 6 farm reasons (say={sayOk}, until={untilOk})");
        }

        // 6. Game-side wiring checks for Part A
        {
            string layer = Src("AIWayLayer.Memory.cs");
            string fmem = Src("AIFarm.Memory.cs");
            string farm = Src("AIFarm.cs");
            bool ok = layer.Contains("AIFarm.GroundAtNow(B, K, x, y)") && layer.Contains("AIFarm.TileStateNow(B, K, x, y)")
                && fmem.Contains("ConditionalWeakTable<AIAgent, MemBox>")
                && fmem.Contains("AIWayLayer.Memory.SaveNow()")
                && farm.Contains("RefreshPersistentFarmInView();")
                && farm.Contains("if (designated && snap.held.TryGetValue(\"plant\", out var plantHeld))")
                && farm.Contains("NewPlotTiles(w, p, me, count, out var hoeHeld, snap, designated)")
                && !farm.Contains("AIFarmAvoid") && !farm.Contains("FarmRouteBook") && !farm.Contains("NoteBadTile");
            Program.Check(ok, "FM6. Game-side wiring: GameNow delegates, ConditionalWeakTable MemBox, SaveNow, Observe refresh, designated snap.held restore, single-pass hoe filter, legacy books removed");

            // 7. Held + ground-mismatch overlap: SortPlot places held empty tile into bare (not empty); inspecting bare prevents false completion
            var empty = new List<int2>(); var bare = new List<int2>(); var ripe = new List<int2>(); var growing = new List<int2>(); var dry = new List<int2>();
            var tCrystal = new int2(3, 3);
            AIFarmPlotOrder.SortPlot(tCrystal, false, false, false, (act, t) => act == "plant" && t.Equals(tCrystal), empty, bare, ripe, growing, dry);
            var cutFromEmpty = new List<(int x, int y, string ground)>();
            foreach (var t in empty) cutFromEmpty.Add((t.x, t.y, "Crystal"));
            var cutFromBare = new List<(int x, int y, string ground)>();
            foreach (var t in bare) cutFromBare.Add((t.x, t.y, "Crystal"));
            var vEmpty = AIAreaVerdict.Of(0, cutFromEmpty, null, (x, y) => x == 3 && y == 3);
            var vBare = AIAreaVerdict.Of(0, cutFromBare, null, (x, y) => x == 3 && y == 3);
            var resBare = AIStepResult.Decide(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, DoneN = vBare.DoneN, GroundCut = vBare.Ground.Count, CutTiles = vBare.Ground });
            var farmRoot = RoslynRules.Parse("AIFarm.cs");
            var areaJudge = RoslynRules.FindMethod(farmRoot, "AreaJudge");
            var range = RoslynRules.FindMethod(farmRoot, "BareInWhereForScript");
            var steps = RoslynRules.Parse("AIFarm.StepResult.cs");
            var groundRead = RoslynRules.FindMethod(steps, "ReadGroundCuts");
            bool bareWiring = RoslynRules.HasMemberAccess(areaJudge, ".bare") && RoslynRules.HasMemberAccess(range, ".bare")
                && RoslynRules.HasCall(areaJudge, "ReadGroundCuts") && RoslynRules.HasCall(areaJudge, "NoteGroundMismatch")
                && RoslynRules.HasCall(groundRead, "AIFarmPlotOrder.GroundChecks") && RoslynRules.HasCall(groundRead, "AIFarmSeedGround.Cut")
                && RoslynRules.HasCall(RoslynRules.FindMethod(steps, "AreaVerdictNote"), "AIAreaVerdict.Of");
            Program.Check(empty.Count == 0 && bare.Count == 1 && vEmpty.NotDone == 0 && vBare.NotDone == 1
                && resBare.Outcome == "blocked" && resBare.Cls == "ground_mismatch" && bareWiring,
                $"FM7. Held+GroundMismatch overlap uses snap.bare (empty=0, bare=1, verdict={resBare.Outcome}/{resBare.Cls}, wiring={bareWiring})");

            // 8. Ground-mismatch attempt gate: same (GoalRevision, AttemptSeq, key) records once (Count == 1); next attempt or revision records again (Count == 2)
            var mem = new AIWayMemory();
            var gate = new FarmGroundGate();
            var me = new FarmTestNow { U = 1700000000, T = 0f };
            void TryEmptyNote(int rev, int attempt, string key, float t)
            {
                me.T = t;
                if (!gate.TryMark(rev, attempt, key)) return;
                mem.NoteFarmGroundMismatch(me, 3, 3, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
            }
            TryEmptyNote(10, 0, "HeartBerrySeed:3,3", 0f);
            TryEmptyNote(10, 0, "HeartBerrySeed:3,3", 5f);
            int cSame = mem.Live.Count == 1 ? mem.Live[0].Count : -1;
            TryEmptyNote(10, 1, "HeartBerrySeed:3,3", 10f);
            int cNextAttempt = mem.Live.Count == 1 ? mem.Live[0].Count : -1;
            TryEmptyNote(11, 0, "HeartBerrySeed:3,3", 15f);
            int cNextRev = mem.Live.Count == 1 ? mem.Live[0].Count : -1;
            bool gateWiring = fmem.Contains("public readonly FarmGroundGate GroundGate = new FarmGroundGate();")
                && fmem.Contains("box.GroundGate.TryMark(rev, box.AttemptSeq, $\"{seedName}:{c.x},{c.y}\")");
            Program.Check(cSame == 1 && cNextAttempt == 2 && cNextRev == 3 && gateWiring,
                $"FM8. GroundMismatch attempt gate deduplicates within same (rev, attempt, tile) (same={cSame}, nextAttempt={cNextAttempt}, nextRev={cNextRev}, wiring={gateWiring})");
        }
    }

    static void PartB()
    {
        // 1. WayNotes.WhereTile 6 prefixes + rejections
        {
            bool ok = WayNotes.WhereTile("tile:3,-4", out int x1, out int y1) && x1 == 3 && y1 == -4
                && WayNotes.WhereTile("chest:-87,55", out int x2, out int y2) && x2 == -87 && y2 == 55
                && WayNotes.WhereTile("ore:12,34", out int x3, out int y3) && x3 == 12 && y3 == 34
                && WayNotes.WhereTile("water:-1,2", out int x4, out int y4) && x4 == -1 && y4 == 2
                && WayNotes.WhereTile("station:CopperWorkbench@4,-7", out int x5, out int y5) && x5 == 4 && y5 == -7
                && WayNotes.WhereTile("pot:CookingPot@10,-2", out int x6, out int y6) && x6 == 10 && y6 == -2
                && !WayNotes.WhereTile("rect:0,0,2,2", out _, out _)
                && !WayNotes.WhereTile("farm", out _, out _)
                && !WayNotes.WhereTile("region:1,1;2,2", out _, out _)
                && !WayNotes.WhereTile("", out _, out _);
            Program.Check(ok, "FM-B1. WayNotes.WhereTile parses all 6 supported prefixes and rejects non-tile selectors");
        }

        // 2. StepBasisWay AreaEnd GroundMismatch aggregation (min FirstUnix, max Count, single Crystal SR-D8) + HeldTiles
        {
            var mem = new AIWayMemory();
            var basis = new StepBasisWay(() => mem);
            long baseUnix = 1700000000;
            var me = new FarmTestNow { U = baseUnix, T = 0f };
            var cut = new List<(int x, int y, string ground)>();
            for (int x = 0; x < 6; x++)
            {
                me.T = x * 10f;
                mem.NoteFarmGroundMismatch(me, x, 0, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
                if (x == 3)
                {
                    me.T = 100f;
                    mem.NoteFarmGroundMismatch(me, x, 0, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
                    me.T = 110f;
                    mem.NoteFarmGroundMismatch(me, x, 0, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");
                }
                cut.Add((x, 0, "Crystal"));
            }
            string judgeBasis = "범위 다 봄 — mode plant, rect:0,0,5,0 지금 할 칸 0, 빈 칸 6칸은 Crystal — HeartBerrySeed는 Dirt에서만 자람";
            var xin = new StepEndIn
            {
                Path = StepPath.AreaEnd, AreaStep = true, GoalDo = "farm", DoneN = 0, GroundCut = 6,
                CutTiles = cut, Basis = judgeBasis, Unix = baseUnix + 180,
                Ended = new EndedGoal { Do = "farm", Mode = "plant", Item = "HeartBerrySeed" }
            };
            var b = basis.Of(xin);
            int crystalCount = 0;
            for (int idx = 0; (idx = b.Words.IndexOf("Crystal", idx, StringComparison.Ordinal)) >= 0; idx++) crystalCount++;
            bool groundOk = b.SinceUnix == baseUnix && b.Count == 3 && b.Reason == "GroundMismatch"
                && b.Words.StartsWith(judgeBasis + " (실패 기억 6칸, 최대 3회", StringComparison.Ordinal)
                && crystalCount == 1;

            // Empty x.Basis fallback
            xin.Basis = "";
            var bEmpty = basis.Of(xin);
            bool fallbackOk = bEmpty.Words.Contains("땅이 씨앗과 안 맞음 6칸") && bEmpty.Words.Contains("최대 3회");

            // HeldTiles aggregation
            me.T = 200f;
            mem.NoteFarmTile(me, 9, 9, WayReason.FarmNoChange, "water", 1, "눌러도 칸 상태가 바뀌지 않음", "변화 없음");
            var xHeld = new StepEndIn
            {
                Path = StepPath.AreaEnd, AreaStep = true, GoalDo = "farm", DoneN = 0, GroundCut = 0, HeldCut = 1,
                HeldTiles = new List<(int x, int y)> { (9, 9) }, Basis = "범위 다 봄 — mode water", Unix = baseUnix + 260,
            };
            var bHeld = basis.Of(xHeld);
            bool heldOk = bHeld.Count == 1 && bHeld.Words.Contains("실패 기억 1칸, 최대 1회");
            Program.Check(groundOk && fallbackOk && heldOk && mem.Asks == 0 && mem.Checks == 0 && mem.Tombs.Count == 0,
                $"FM-B2. StepBasisWay AreaEnd aggregates GroundMismatch ({groundOk}, Crystal x{crystalCount}) & HeldTiles ({heldOk}), zero Ask/LetsGo calls (asks={mem.Asks})");
        }

        // 3. Chest (PlanNone > Failed), Expedition (TripStop > PlanNone), MaterialShort / craft (empty), Finished (no query)
        {
            var mem = new AIWayMemory();
            var basis = new StepBasisWay(() => mem);
            long u0 = 1700001000;
            var me = new FarmTestNow { U = u0, T = 0f, B = (0, 0) };
            // Chest at (4,-7): both Failed and PlanNone -> PlanNone wins
            mem.Note(WayPlace.Tile(4, -7), WayReason.Failed, "", new WayEvidence { Blocks = "걸음 막힘" }, 0, "걸음 실패", 0f, u0);
            me.T = 10f;
            mem.NotePlanNone(me, 4, -7, "벽으로 막힘", "chest:4,-7", (0, 0), true, 1);
            var bChest = basis.Of(new StepEndIn { Path = StepPath.ExecBlocked, GoalDo = "store", Where = "chest:4,-7", Detail = "상자 못 감", Unix = u0 + 70 });
            bool chestOk = bChest.Reason == "PlanNone" && bChest.Words.Contains("길을 못 찾음 1회") && bChest.Words.Contains("벽으로 막힘");
            // Detail already contains blocks -> no duplicate blocks tail
            var bDedup = basis.Of(new StepEndIn { Path = StepPath.ExecBlocked, GoalDo = "take", Where = "chest:4,-7", Detail = "상자 못 감: 벽으로 막힘", Unix = u0 + 70 });
            bool dedupOk = bDedup.Reason == "PlanNone" && !bDedup.Words.Contains(" — 벽으로 막힘");

            // Expedition at (50,20): both PlanNone and TripStop -> TripStop wins
            me.T = 20f;
            mem.NotePlanNone(me, 50, 20, "길 없음", "dig:50,20", (0, 0), true, 1);
            me.T = 30f;
            mem.NoteTripStop(me, (50, 20), (20, 10), (25, 10), 25, "용암으로 막힘", "dig:50,20");
            var bExp = basis.Of(new StepEndIn { Path = StepPath.ExecBlocked, GoalDo = "goto", Where = "tile:50,20", Detail = "이동 멈춤", Unix = u0 + 90 });
            bool expOk = bExp.Reason == "TripStop" && bExp.Words.Contains("먼 길 구간 이동이 멈춤 1회") && bExp.Words.Contains("용암으로 막힘");

            // D-12: MaterialShort & craft/smelt always empty even when memory has PlanNone at that tile
            var bMatShort = basis.Of(new StepEndIn { Path = StepPath.ExecBlocked, Why = StepWhy.MaterialShort, GoalDo = "store", Where = "chest:4,-7", Detail = "재료 부족", Unix = u0 + 100 });
            var bCraft = basis.Of(new StepEndIn { Path = StepPath.ExecBlocked, GoalDo = "craft", Where = "station:Workbench@4,-7", Detail = "재료 부족", Unix = u0 + 100 });
            bool d12Ok = string.IsNullOrEmpty(bMatShort.Words) && bMatShort.Count == 0 && string.IsNullOrEmpty(bCraft.Words) && bCraft.Count == 0;

            // Finished path never queries memory
            var bFin = basis.Of(new StepEndIn { Path = StepPath.Finished, GoalDo = "store", Where = "chest:4,-7", Basis = "완료 근거", Unix = u0 + 100 });
            bool finOk = bFin.Words == "완료 근거" && bFin.Reason == null;

            Program.Check(chestOk && dedupOk && expOk && d12Ok && finOk && mem.Asks == 0 && mem.Checks == 0 && mem.Tombs.Count == 0,
                $"FM-B3. StepBasisWay chest ({chestOk}, dedup={dedupOk}), goto ({expOk}), D-12 empty ({d12Ok}), Finished ({finOk}), read-only (asks={mem.Asks})");
        }

        // 4. Game-side wiring checks for Part B
        {
            string sr = Src("AIPlanner.StepResult.cs");
            string goals = Src("AIGoals.cs");
            string planner = Src("AIPlanner.cs");
            bool ok = sr.Contains("internal static IStepBasis Basis = new StepBasisWay(AIWayLayer.Memory.Of);")
                && goals.Contains("Where = Goal.where,")
                && planner.Contains("Where = st.Where,");
            Program.Check(ok, "FM-B4. StepBasisWay wired in AIPlanner.StepResult, Where passed from AIGoals.EndIn and AIPlanner.StepCannotStart");
        }

        // 5. AreaHeldBasis filters by mode and AggregateArea counts unique tiles (not records)
        {
            var mem = new AIWayMemory();
            var basis = new StepBasisWay(() => mem);
            long u0 = 1700002000;
            var me = new FarmTestNow { U = u0, T = 0f };
            // Water failure (Count=3) on (9,9) must be excluded when Ended.Mode == "plant"
            mem.NoteFarmTile(me, 9, 9, WayReason.FarmNoChange, "water", 1, "물 변화 없음", "물 실패");
            me.T = 5f; mem.NoteFarmTile(me, 9, 9, WayReason.FarmNoChange, "water", 1, "물 변화 없음", "물 실패");
            me.T = 10f; mem.NoteFarmTile(me, 9, 9, WayReason.FarmNoChange, "water", 1, "물 변화 없음", "물 실패");
            // Same tile (9,9) has both plant FarmHold (Count=2) and mode-agnostic NoStand (Count=1)
            me.T = 15f; mem.NoteFarmTile(me, 9, 9, WayReason.FarmHold, "plant", 1, "심기 보류", "심기 보류");
            me.T = 20f; mem.NoteFarmTile(me, 9, 9, WayReason.FarmHold, "plant", 1, "심기 보류", "심기 보류");
            me.T = 25f; mem.NoteFarmTile(me, 9, 9, WayReason.NoStand, "plant", 255, "옆에 설 칸 없음", "설 칸 없음");

            var xin = new StepEndIn
            {
                Path = StepPath.AreaEnd, AreaStep = true, GoalDo = "farm", DoneN = 0, GroundCut = 0, HeldCut = 1,
                HeldTiles = new List<(int x, int y)> { (9, 9) }, Basis = "범위 다 봄 — mode plant", Unix = u0 + 85,
                Ended = new EndedGoal { Do = "farm", Mode = "plant", Item = "HeartBerrySeed" }
            };
            var b = basis.Of(xin);
            bool modeOk = !b.Blocks.Contains("물 변화 없음") && b.Blocks.Contains("심기 보류") && b.Blocks.Contains("옆에 설 칸 없음") && b.Count == 2;
            bool tileCountOk = b.Words.Contains("실패 기억 1칸, 최대 2회") && !b.Words.Contains("실패 기억 2칸");
            xin.Basis = "";
            var bFallback = basis.Of(xin);
            bool fallbackTileOk = bFallback.Words.StartsWith("보류 칸 1칸(", StringComparison.Ordinal);
            Program.Check(modeOk && tileCountOk && fallbackTileOk && mem.Asks == 0,
                $"FM-B5. AreaHeldBasis excludes other mode (modeOk={modeOk}) and counts unique tiles across NoStand+FarmHold (tileCountOk={tileCountOk}, fallback={fallbackTileOk})");
        }
    }

    static void PartC()
    {
        // 1. AIAreaVerdict.Of deduplicates Ground -> Held -> Root and counts Root in NotDone / DoneM (M3 mutation target)
        {
            Func<int, int, bool> inRect = (x, y) => x >= 0 && x <= 3 && y == 0;
            var v = AIAreaVerdict.Of(
                doneN: 2,
                ground: new[] { (0, 0, "Crystal") },
                held: new[] { (0, 0), (1, 0) },
                inArea: inRect,
                root: new[] { (0, 0), (1, 0), (2, 0), (9, 9) }
            );
            bool dedup = v.Ground.Count == 1 && v.Held.Count == 1 && v.Root.Count == 1 && v.Root[0] == (2, 0)
                && v.NotDone == 3 && v.DoneM == 5;

            // Root-only blocked verdict prevents false completion (4/4 -> blocked 4/5 cls=root_covered)
            var rootOnly = AIAreaVerdict.Of(4, null, null, inRect, new[] { (3, 0) });
            var res = AIStepResult.Decide(new StepEndIn
            {
                Path = StepPath.AreaEnd, AreaStep = true, DoneN = rootOnly.DoneN,
                GroundCut = rootOnly.Ground.Count, HeldCut = rootOnly.Held.Count, RootCut = rootOnly.Root.Count,
                RootTiles = rootOnly.Root,
            });
            bool blocked = rootOnly.NotDone == 1 && rootOnly.DoneM == 5
                && res.Outcome == "blocked" && res.Holds && res.Trigger == "goal_stalled"
                && res.DoneN == 4 && res.DoneM == 5 && res.Cls == "root_covered" && res.PlaceBound
                && AIStepResult.PlaceBoundCls("root_covered") && res.Where == "안 된 칸 (3,0)"
                && ExpReport.ClsKo("root_covered") == "큰 뿌리가 덮여 있음";
            Program.Check(dedup && blocked,
                $"FM-C1. AIAreaVerdict Root dedup & NotDone ({dedup}); root-only blocked 4/5 cls=root_covered ({blocked})");
        }

        // 2. Mode-specific range root coverage rules (plant, water all/ground vs specific crop, hoe, harvest/fill)
        {
            bool plant = AIFarmRootRule.RangeCovers("plant", "HeartBerrySeed", true, true, true, true, false, false, false, false, true)
                && !AIFarmRootRule.RangeCovers("plant", "HeartBerrySeed", true, true, true, true, true, false, false, false, true);
            bool water = AIFarmRootRule.RangeCovers("water", "", true, true, true, true, false, false, false, false, true)
                && AIFarmRootRule.RangeCovers("water", "all", true, true, true, true, false, false, false, false, true)
                && AIFarmRootRule.RangeCovers("water", "ground", true, true, true, true, false, false, false, false, true)
                && !AIFarmRootRule.RangeCovers("water", "ground", true, true, true, true, false, true, false, false, true)
                && !AIFarmRootRule.RangeCovers("water", "HeartBerrySeed", true, true, true, true, false, false, false, false, true);
            bool hoe = AIFarmRootRule.RangeCovers("hoe", "", true, true, false, false, false, false, false, true, true)
                && !AIFarmRootRule.RangeCovers("hoe", "", true, true, true, true, false, false, false, true, true)
                && !AIFarmRootRule.RangeCovers("hoe", "", true, true, false, false, false, false, false, false, true);
            bool other = !AIFarmRootRule.RangeCovers("harvest", "", true, true, true, true, false, false, false, false, true)
                && !AIFarmRootRule.RangeCovers("fill", "", true, true, false, false, false, false, false, true, true);
            Program.Check(plant && water && hoe && other,
                $"FM-C2. AIFarmRootRule.RangeCovers mode split: plant={plant}, water={water}, hoe={hoe}, harvest/fill={other}");
        }

        // 3. AreaDone with worked == 0 && rootLeft > 0 returns DoneHeld (not Empty), RangeBlocked wording, and AreaJudge held.Count > 0 guard
        {
            bool doneHeld = AIFarmPlotOrder.AreaDone(false, 4, 4, 0, 0, worked: 0, waitSec: 0, rootLeft: 1) == AIFarmPlotOrder.AreaEnd.DoneHeld
                && AIFarmPlotOrder.AreaDone(false, 4, 4, 0, 0, worked: 0, waitSec: 0, rootLeft: 0) == AIFarmPlotOrder.AreaEnd.Empty
                && AIFarmPlotOrder.AreaDone(false, 4, 4, 0, 0, worked: 4, waitSec: 0, rootLeft: 1) == AIFarmPlotOrder.AreaEnd.DoneHeld;
            string words = FarmRootWords.RangeBlocked(new[] { (new int2(16, -5), "캐기 못 함(곡괭이 없음)") });
            bool wordsOk = words == ", 큰 뿌리 못 캔 칸 (16,-5) 캐기 못 함(곡괭이 없음)" && !words.Contains("셈에서 뺌");
            string farm = Src("AIFarm.cs");
            string roots = Src("AIFarmRoots.cs");
            string obsCore = Src("Core/AIReportObs.cs");
            bool wiring = farm.Contains("string heldDetail = held.Count > 0 ?")
                && obsCore.Contains("if (f.HeldTiles.Length > 0)")
                && farm.Contains("if (rootToCut.Count > 0 || HasCuttableObstacleRoots(")
                && Src("AIBrain.FarmScript.cs").Contains("var covered = AIFarm.RangeRootsForScript(server, player, o.pos, mode, request.Item, request.Where, snap, out string rNoHand);")
                && Src("AIBrain.FarmScript.cs").Contains("AIFarmRoots.ScriptCandidatesFor(server, player, o, curKey, resolvedRoots, rootNoHand, rootCands);")
                && roots.Contains("public static void Sort(IEnumerable<int2> covered, string noHand, List<int2> cut, List<(int2 t, string why)> left)");
            Program.Check(doneHeld && wordsOk && wiring,
                $"FM-C3. AreaDone rootLeft->DoneHeld ({doneHeld}), RangeBlocked wording ({wordsOk}), AreaJudge held.Count>0 & wiring ({wiring})");
        }

        // 4. Selective farm access hold release after root cut: releases only linked NoStand/BlockTiles access holds, preserves unrelated nearby holds and harm/no_hand/ground-mismatch.
        {
            var mem = new AIWayMemory();
            var me = new FarmTestNow { T = 10f };
            var rAdjNoStand = mem.NoteFarmTile(me, 2, 2, WayReason.NoStand, "harvest", 255, "옆에 설 칸 없음", "옆에 설 칸 없음");
            var rLinkedNav = mem.NoteFarmTile(me, 10, 2, WayReason.FarmHold, "harvest", 1, "가지 못함", "길 막힘", accessFail: true, blocking: new[] { (3, 2) });
            var rUnrelatedNav = mem.NoteFarmTile(me, 6, 2, WayReason.FarmHold, "harvest", 1, "가지 못함", "벽 막힘", accessFail: true, blocking: new[] { (6, 1) });
            var rNoHand = mem.NoteFarmTile(me, 3, 3, WayReason.FarmHold, "plant", 1, "손 칸 없음", "손 칸 없음", accessFail: false);
            var rHarm = mem.NoteFarmTile(me, 3, 1, WayReason.FarmHarm, "hoe", 1, "작물 해침", "작물 해침");
            var rGround = mem.NoteFarmGroundMismatch(me, 2, 3, "HeartBerrySeed", 8001, 13, "Crystal", "Dirt");

            bool classifyOk = AIWayMemory.IsFarmAccessHold(rAdjNoStand)
                && AIWayMemory.IsFarmAccessHold(rLinkedNav)
                && AIWayMemory.IsFarmAccessHold(rUnrelatedNav)
                && !AIWayMemory.IsFarmAccessHold(rNoHand)
                && !AIWayMemory.IsFarmAccessHold(rHarm)
                && !AIWayMemory.IsFarmAccessHold(rGround);

            me.T = 15f;
            int released = mem.ReleaseFarmAccessHoldsForRoot(me, 3, 2, "root_cut");
            bool releaseOk = released == 2
                && !rAdjNoStand.Live && rAdjNoStand.ReleasedBy == "root_cut"
                && !rLinkedNav.Live && rLinkedNav.ReleasedBy == "root_cut"
                && rUnrelatedNav.Live && rNoHand.Live && rHarm.Live && rGround.Live;
            bool tunnelWireOk = Src("AITunnelSkill.cs").Contains("if (c is RootSkill && c.Status == SkillStatus.Done) AIFarm.ReleaseAccessHoldsAfterRootCut(_childTarget);");

            Program.Check(classifyOk && releaseOk && tunnelWireOk,
                $"FM-C4. ReleaseFarmAccessHoldsForRoot releases linked NoStand+BlockTiles holds only ({released} released), preserving unrelated nearby hold & no_hand/harm/ground, tunnel wired={tunnelWireOk}");
        }
    }
}
