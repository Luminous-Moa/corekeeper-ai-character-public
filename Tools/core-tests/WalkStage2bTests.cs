using System;
using System.Collections.Generic;

public static class WalkStage2bTests
{
    static FillItem Block(int id, int n, bool w, bool p, bool l, bool bridge = false)
        => new FillItem(id, n, bridge, w, p, l);

    static FillCaps CapsOf(params FillItem[] items)
    {
        var c = new FillCaps();
        c.Items.AddRange(items);
        return c;
    }

    sealed class PeekProbeMoveState : MoveScriptState
    {
        public PeekProbeMoveState(uint seed) : base(seed) { }
        public int ProbePeek(IList<MoveRow> rows, MoveFacts f, MoveScriptParams P, ExploreAsk ask)
            => PeekWalkNewPath(rows, f, P, ask);
        public MovePick ProbeExplore(IList<MoveRow> rows, MoveFacts f, MoveScriptParams P, ExploreAsk ask, out List<int> known)
            => ExploreStep(rows, f, P, ask, new MovePick { Seed = Seed }, out known);
        public void ProbeWayLook(MoveFacts f) => WayLook(f);
        public void ProbeGiveUp(float x, float y, float now, MoveScriptParams P)
            => GiveUpGround(x, y, WayReason.HeadLost, "probe", now, P);
    }

    public static void Run()
    {
        TestFillKindsWord();
        TestJudgeDigsFill();
        TestJudgeSortNonCyclicAndBlockedStart();
        TestBlindRulesAndFillSig();
        TestExploreStepTiming();
        TestCommitBlindHysteresis();
        TestPeekWalkNewConsistency();
        TestReviewFixesAndWiring();
    }

    static void TestFillKindsWord()
    {
        Program.Check(AIFillCross.FillKindsWord(false, false, false) == ""
            && AIFillCross.FillKindsWordObj(false, false, false) == ""
            && AIFillCross.FillKindsWordObj(true, false, false) == "물을"
            && AIFillCross.FillKindsWordObj(false, true, false) == "구덩이를"
            && AIFillCross.FillKindsWordObj(false, false, true) == "용암을"
            && AIFillCross.FillKindsWordObj(true, true, false) == "물·구덩이를"
            && AIFillCross.FillKindsWordObj(true, false, true) == "물·용암을"
            && AIFillCross.FillKindsWordObj(false, true, true) == "구덩이·용암을"
            && AIFillCross.FillKindsWordObj(true, true, true) == "물·구덩이·용암을",
            "W2B-1 FillKindsWordObj: all 7 kind combinations produce exact Korean particles");
    }

    static void TestJudgeDigsFill()
    {
        var at = new AITravelRules.Cell(0, 0);
        // River of width 3 (x = 1..3), observed walkable land at (4,0), unseen at (5,0)
        int MapRiver(AITravelRules.Cell c)
        {
            if (c.Y == 0 && c.X == 0) return 1;
            if (c.Y == 0 && c.X >= 1 && c.X <= 3) return 0;
            if (c.Y == 0 && c.X == 4) return 1;
            return -1;
        }
        var look = AIExploreJudge.LookFrom(at, MapRiver, 8);
        var caps = CapsOf(Block(1, 50, true, true, true));
        var digsWater = look.Digs(c => c.Y == 0 && c.X >= 1 && c.X <= 3 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillWater) : default, caps, key: 10);
        Program.Check(digsWater.Count == 1 && digsWater[0].WaterFills == 3 && digsWater[0].TotalFills == 3 && digsWater[0].Walls == 0
            && digsWater[0].Obstacles == 3 && digsWater[0].Steps == 4 && digsWater[0].New
            && Math.Abs(digsWater[0].EstimatedSeconds - AIMoveEstimate.Seconds(4 + 3 * (AIFillCross.FillCost - 1), 0)) < 0.001f,
            "W2B-2 JudgeDigs water 3 tiles: fills/obstacles/steps/estimatedSeconds");

        // Cache key isolation between breakHits overload and stepOf overload with the same key
        var digsNoFillSameKey = look.Digs(c => 0, key: 10);
        var digsWaterAgain = look.Digs(c => c.Y == 0 && c.X >= 1 && c.X <= 3 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillWater) : default, caps, key: 10);
        Program.Check(digsNoFillSameKey.Count == 0 && digsWaterAgain.Count == 1,
            "W2B-3 JudgeDigs cache isolation: breakHits and stepOf overloads do not collide on identical key");

        // Insufficient bag blocks water crossing
        var shortCaps = CapsOf(Block(1, 2, true, false, false));
        var digsShort = look.Digs(c => c.Y == 0 && c.X >= 1 && c.X <= 3 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillWater) : default, shortCaps, key: 11);
        Program.Check(digsShort.Count == 0, "W2B-4 JudgeDigs Enough guard: 2 blocks cannot cross 3 water tiles");

        // Over DigMaxWalls (5 water tiles) is blocked
        int MapWide(AITravelRules.Cell c)
        {
            if (c.Y == 0 && c.X == 0) return 1;
            if (c.Y == 0 && c.X >= 1 && c.X <= 5) return 0;
            if (c.Y == 0 && c.X == 6) return 1;
            return -1;
        }
        var lookWide = AIExploreJudge.LookFrom(at, MapWide, 8);
        var digsWide = lookWide.Digs(c => c.Y == 0 && c.X >= 1 && c.X <= 5 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillWater) : default, caps, key: 12);
        Program.Check(digsWide.Count == 0, "W2B-5 JudgeDigs cap: 5 water tiles exceeds DigMaxWalls=4");

        // Lava / pit / mixed headings and fresh fillBag parameter (not cached on Dig)
        var digsLava = look.Digs(c => c.Y == 0 && c.X >= 1 && c.X <= 3 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillLava) : default, caps, key: 13);
        var chLava = AIExploreJudge.ChoiceOf(digsLava[0], at, false, true);
        string lava50 = AIExploreJudge.DigText(digsLava[0], at, false, 50), lava12 = AIExploreJudge.DigText(digsLava[0], at, false, 12);
        Program.Check(chLava.HasFill && chLava.EstSeconds > 0f
            && lava50.StartsWith("용암을 메워 새 곳으로 나아가기 — 동쪽 용암 3칸 뒤 안 본 영역으로 이어지는 땅 (4,0), 여기서 4칸.", StringComparison.Ordinal)
            && lava50.Contains("가방 50개") && lava12.Contains("가방 12개"),
            "W2B-6 JudgeDigs lava heading and current fillBag parameter");

        var digsMix = look.Digs(c =>
        {
            if (c.Y == 0 && c.X == 1) return new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 2);
            if (c.Y == 0 && c.X == 2) return new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillWater);
            if (c.Y == 0 && c.X == 3) return new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillPit);
            return default;
        }, caps, key: 14);
        string mixText = digsMix.Count == 1 ? AIExploreJudge.DigText(digsMix[0], at, false, 30) : "";
        Program.Check(digsMix.Count == 1 && digsMix[0].Walls == 1 && digsMix[0].WaterFills == 1 && digsMix[0].PitFills == 1 && digsMix[0].TotalHits == 2
            && mixText.StartsWith("벽을 파고 물·구덩이를 메워 새 곳으로 나아가기 — 동쪽 벽 1칸·물 1칸·구덩이 1칸 뒤 안 본 영역으로 이어지는 땅 (4,0), 여기서 4칸.", StringComparison.Ordinal),
            "W2B-7 JudgeDigs mixed wall+water+pit heading and obstacle summary");

        // Wall-only sorting preserves exact step order (does not reorder by hits/EstimatedSeconds when TotalFills == 0)
        int MapTwoWalls(AITravelRules.Cell c)
        {
            if (c.X == 0 && c.Y == 0) return 1;
            // East: 1 hard wall at (1,0), land at (2,0) -> Steps=2, Hits=8
            if (c.Y == 0 && c.X == 1) return 0;
            if (c.Y == 0 && c.X == 2) return 1;
            // West: walkable (-1,0),(-2,0), 1 soft wall at (-3,0), land at (-4,0) -> Steps=4, Hits=1
            if (c.Y == 0 && (c.X == -1 || c.X == -2)) return 1;
            if (c.Y == 0 && c.X == -3) return 0;
            if (c.Y == 0 && c.X == -4) return 1;
            return -1;
        }
        var lookWalls = AIExploreJudge.LookFrom(at, MapTwoWalls, 8);
        var wallOnly = lookWalls.Digs(c => c.X == 1 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 8) : c.X == -3 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 1) : default, caps, key: 20);
        var wallAndFill = lookWalls.Digs(c => c.X == 1 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 8) : c.X == -3 ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillWater) : default, caps, key: 21);
        Program.Check(wallOnly.Count == 2 && wallOnly[0].Target.X == 2 && wallOnly[1].Target.X == -4
            && wallAndFill.Count == 2 && wallAndFill[0].Target.X == -4 && wallAndFill[1].Target.X == 2,
            "W2B-8 JudgeDigs sort: wall-only preserves step order; fill-mixed compares EstimatedSeconds");
    }

    static void TestJudgeSortNonCyclicAndBlockedStart()
    {
        // B3: 3 candidates in Obstacles=1 bucket (A: wall 2 steps/8 hits=4.35s, B: wall 4 steps/1 hit=1.20s, C: water 6 steps=1.58s)
        // must always produce top-2 [B, C] across all 6 corridor permutations, while wall-only [A, B] keeps steps order [A, B].
        var at = new AITravelRules.Cell(0, 0);
        var caps = CapsOf(Block(10, 50, true, true, false));
        int[][] perms =
        {
            new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 },
            new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 },
        };
        bool allPermsSame = true;
        foreach (var perm in perms)
        {
            int[] stepLens = { 2, 4, 6 };
            var kindByCorridor = new int[3];
            for (int k = 0; k < 3; k++) kindByCorridor[perm[k]] = k;
            var walkCells = new HashSet<AITravelRules.Cell> { at };
            var obsKind = new Dictionary<AITravelRules.Cell, int>();
            var targetTag = new Dictionary<AITravelRules.Cell, int>();
            (int dx, int dy)[] dirs = { (1, 0), (-1, 0), (0, 1) };
            for (int cid = 0; cid < 3; cid++)
            {
                int who = kindByCorridor[cid];
                int len = stepLens[who];
                var (dx, dy) = dirs[cid];
                for (int s = 1; s <= len - 2; s++) walkCells.Add(new AITravelRules.Cell(dx * s, dy * s));
                var ob = new AITravelRules.Cell(dx * (len - 1), dy * (len - 1));
                obsKind[ob] = who;
                var tg = new AITravelRules.Cell(dx * len, dy * len);
                walkCells.Add(tg);
                targetTag[tg] = who;
            }
            int StateAt(AITravelRules.Cell c)
            {
                if (walkCells.Contains(c)) return 1;
                if (obsKind.ContainsKey(c)) return 0;
                foreach (var kv in targetTag)
                    if (Math.Abs(c.X - kv.Key.X) + Math.Abs(c.Y - kv.Key.Y) == 1 && !obsKind.ContainsKey(c) && !walkCells.Contains(c))
                        return -1;
                return 0;
            }
            var look = AIExploreJudge.LookFrom(at, StateAt, radius: 12);
            var digs = look.Digs(c =>
            {
                if (!obsKind.TryGetValue(c, out int who)) return default;
                if (who == 0) return new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 8);
                if (who == 1) return new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 1);
                return new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.FillWater);
            }, caps, key: 1);
            if (digs.Count != 3 || targetTag[digs[0].Target] != 1 || targetTag[digs[1].Target] != 2 || targetTag[digs[2].Target] != 0)
                allPermsSame = false;
        }
        int WallOnlyState(AITravelRules.Cell c)
        {
            if (c.Y == 0 && (c.X == 0 || c.X == 2 || c.X == -1 || c.X == -2 || c.X == -4)) return 1;
            if (c.Y == 0 && (c.X == 3 || c.X == -5)) return -1;
            return 0;
        }
        var lookWall = AIExploreJudge.LookFrom(at, WallOnlyState, radius: 10);
        var wallDigs = lookWall.Digs(c =>
        {
            if (c.Y == 0 && c.X == 1) return new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 8);
            if (c.Y == 0 && c.X == -3) return new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 1);
            return default;
        }, caps, key: 2);
        bool wallOnlyOrder = wallDigs.Count == 2 && wallDigs[0].Target.X == 2 && wallDigs[1].Target.X == -4;
        Program.Check(allPermsSame && wallOnlyOrder,
            $"W2B-8b JudgeDigs non-cyclic bucket sort: all6PermsTop2BC={allPermsSame}, wallOnlyKeepsStepsOrder={wallOnlyOrder}");

        // B5: blocked start cell must not be counted as an obstacle by legacy Digs(breakHits) or new Digs(stepOf)
        int BlockedStartState(AITravelRules.Cell c)
        {
            if (c.X == 0 && c.Y == 0) return 0;
            if (c.Y == 0 && (c.X == 1 || c.X == 3)) return 1;
            if (c.Y == 0 && c.X == 4) return -1;
            return 0;
        }
        var lookBlk = AIExploreJudge.LookFrom(at, BlockedStartState, radius: 8);
        var legBlk = lookBlk.Digs(c => (c.X == 0 && c.Y == 0) || (c.X == 2 && c.Y == 0) ? 3 : 0, key: 1);
        var newBlk = lookBlk.Digs(c => (c.X == 0 && c.Y == 0) || (c.X == 2 && c.Y == 0) ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall, 3) : default, caps, key: 1);
        bool blkOk = legBlk.Count == 1 && legBlk[0].Walls == 1 && legBlk[0].TotalHits == 3
            && newBlk.Count == 1 && newBlk[0].Walls == 1 && newBlk[0].TotalHits == 3
            && AIExploreJudge.DigText(legBlk[0], at) == AIExploreJudge.DigText(newBlk[0], at)
            && AIExploreJudge.DigText(legBlk[0], at).Contains("벽 1칸");
        Program.Check(blkOk,
            $"W2B-8c Blocked start cell not counted as obstacle: legacyWalls={(legBlk.Count > 0 ? legBlk[0].Walls : -1)}, newWalls={(newBlk.Count > 0 ? newBlk[0].Walls : -1)}");
    }

    static void TestBlindRulesAndFillSig()
    {
        // FillSig distinguishes dual-purpose block combinations with identical Can/Count/Total
        // Bag A: 2 water+pit blocks + 1 lava-only block -> Total=3, Count(W)=2, Count(P)=2, Count(L)=1, Enough(2,2,0)=false
        // Bag B: 1 water-only + 1 pit-only + 1 water+pit+lava block -> Total=3, Count(W)=2, Count(P)=2, Count(L)=1, Enough(2,2,0)=true? Wait:
        // Let's make exact same Can/Count/Total:
        // Bag A: 2 W-only, 2 P-only, 2 L-only (Total=6, W=2, P=2, L=2, W|P=4)
        // Bag B: 2 W+P+L, 4 none -> no, Total counts usable items:
        // Bag A: 2 (W+P), 2 (L) -> Total=4, W=2, P=2, L=2, subset(W|P)=2
        // Bag B: 1 (W+L), 1 (P+L), 1 (W), 1 (P) -> Total=4, W=2, P=2, L=2, subset(W|P)=4!
        var bagA = CapsOf(Block(1, 2, true, true, false), Block(2, 2, false, false, true));
        var bagB = CapsOf(Block(1, 1, true, false, true), Block(2, 1, false, true, true), Block(3, 1, true, false, false), Block(4, 1, false, true, false));
        Program.Check(bagA.Total == bagB.Total && bagA.Count(FillKind.Water) == bagB.Count(FillKind.Water)
            && bagA.Count(FillKind.Pit) == bagB.Count(FillKind.Pit) && bagA.Count(FillKind.Lava) == bagB.Count(FillKind.Lava)
            && MoveBlindRules.FillSig(bagA, 16, 0) != MoveBlindRules.FillSig(bagB, 16, 0),
            "W2B-9 FillSig: distinguishes 7-subset supply differences even when Total and per-kind Count match");

        // FillSig saturates at maxFills + 1 (17..200 produce identical signature)
        var bag17 = CapsOf(Block(1, 17, true, true, false));
        var bag200 = CapsOf(Block(1, 200, true, true, false));
        var bag16 = CapsOf(Block(1, 16, true, true, false));
        Program.Check(MoveBlindRules.FillSig(bag17, 16, 0) == MoveBlindRules.FillSig(bag200, 16, 0)
            && MoveBlindRules.FillSig(bag16, 16, 0) != MoveBlindRules.FillSig(bag17, 16, 0)
            && MoveBlindRules.FillSig(null, 16, 0) == 0 && MoveBlindRules.FillSig(bag200, 0, 0) == 0,
            "W2B-10 FillSig: saturates at cap+1 so 17..200 share one signature");

        // FillBanHash is order-independent
        int bh1 = MoveBlindRules.FillBanHash(new[] { (3, 4), (-1, 9) }, new[] { FillKind.Water, FillKind.Lava });
        int bh2 = MoveBlindRules.FillBanHash(new[] { (-1, 9), (3, 4) }, new[] { FillKind.Lava, FillKind.Water });
        int bh3 = MoveBlindRules.FillBanHash(new[] { (3, 4) }, new[] { FillKind.Water, FillKind.Lava });
        Program.Check(bh1 == bh2 && bh1 != bh3, "W2B-11 FillBanHash: order-independent and sensitive to changes");

        // WayNo 4-arg and negative normalization, Reachable fillAvail
        var p = new MoveRunParams();
        var neg = new MoveRunParams { DigBlindMaxWalls = -3, DigBlindMaxFills = -2, DigBlindMaxWalkTiles = -5 };
        Program.Check(MoveBlindRules.WayNo(16, 16, 112, p) == null
            && MoveBlindRules.WayNo(16, 17, 40, p) == "메울 칸 17개(한도 16)"
            && MoveBlindRules.WayNo(10, 10, 101, p) == "걷는 길 81칸(한도 80)"
            && MoveBlindRules.WayNo(1, 0, 1, neg) == "부술 벽 1개(한도 0)"
            && MoveBlindRules.WayNo(0, 1, 1, neg) == "메울 칸 1개(한도 0)"
            && MoveBlindRules.WayNo(0, 0, 1, neg) == "걷는 길 1칸(한도 0)",
            "W2B-12 WayNo: separates walls/fills/walked tiles and clamps negative limits to 0");

        Program.Check(MoveBlindRules.Reachable(0, 0, 96, 0, p, 0) && !MoveBlindRules.Reachable(0, 0, 97, 0, p, 0)
            && MoveBlindRules.Reachable(0, 0, 101, 0, p, 5) && !MoveBlindRules.Reachable(0, 0, 102, 0, p, 5)
            && MoveBlindRules.Reachable(0, 0, 112, 0, p, 50) && !MoveBlindRules.Reachable(0, 0, 113, 0, p, 50),
            "W2B-13 Reachable: expands by min(DigBlindMaxFills, fillAvail) only");

        // EffectiveParams independent watch recovery
        var fillsZero = new MoveRunParams { DigBlindMaxWalls = 10, DigBlindMaxFills = 0, DigBlindMaxWalkTiles = 50 };
        var effFills = MoveBlindRules.EffectiveParams(fillsZero, fromWatch: true);
        var effBoth = MoveBlindRules.EffectiveParams(new MoveRunParams { DigBlindMaxWalls = 0, DigBlindMaxFills = 0, DigBlindMaxWalkTiles = 0 }, fromWatch: true);
        Program.Check(effFills.DigBlindMaxWalls == 10 && effFills.DigBlindMaxFills == MoveRunParams.DefaultDigBlindMaxFills && effFills.DigBlindMaxWalkTiles == 50
            && effBoth.DigBlindMaxWalls == MoveRunParams.DefaultDigBlindMaxWalls && effBoth.DigBlindMaxFills == MoveRunParams.DefaultDigBlindMaxFills && effBoth.DigBlindMaxWalkTiles == MoveRunParams.DefaultDigBlindMaxWalkTiles,
            "W2B-14 EffectiveParams: restores wall and fill limits independently on watch");

        // FormatDigOutDesc 3 headings (wall-only, fill-only with lava, wall+fill mixed)
        string dLava = MoveBlindRules.FormatDigOutDesc("열린 길 밖의 안 본 땅으로 뚫고 나아감", "동", 14, 0, 14f, 14, 0, "", 6, "용암 6칸", false, false, true, 5f, 64, false, "");
        string dMix = MoveBlindRules.FormatDigOutDesc("열린 길 밖의 안 본 땅으로 뚫고 나아감", "동", 14, 0, 14f, 14, 2, "흙 벽 2", 3, "물 3칸", true, false, false, 6f, 20, false, "");
        Program.Check(dLava.StartsWith("용암을 메워 안 본 땅으로 — 열린 길 밖의 안 본 땅으로 뚫고 나아감. 동쪽 (14,0) 14칸. 아는 길 14칸, 메울 칸 6개(용암 6칸), 예상 약 5초. 너머 안 본 땅 64칸+.", StringComparison.Ordinal)
            && dMix.StartsWith("벽을 파고 메워 안 본 땅으로 — 열린 길 밖의 안 본 땅으로 뚫고 나아감. 동쪽 (14,0) 14칸. 아는 길 14칸, 부술 벽 2개(흙 벽 2), 메울 칸 3개(물 3칸), 예상 약 6초. 너머 안 본 땅 20칸.", StringComparison.Ordinal),
            "W2B-15 FormatDigOutDesc: lava fill-only heading and wall+fill mixed heading");

        // NoOfferNote 6 categories and ReportedTotal consistency
        var rc = new MoveBlindRules.BlindRejectCounts { WallLimit = 1, Explosive = 1, BaseEdge = 1, OutOfRange = 1, FillLimit = 2, FillShort = 3 };
        string note6 = MoveBlindRules.NoOfferNote(0, true, in rc);
        Program.Check(rc.ReportedTotal == 9
            && note6 == "안 본 땅으로 파 나갈 길 없음(살핀 9곳: 벽 한도 초과 1곳, 폭발 벽 1곳, 기지 둘레 1곳, 거리 초과 1곳, 메우기 한도 초과 2곳, 메우기 블록 부족 3곳)"
            && MoveBlindRules.FromPlanBlock(AITunnelSearch.PlanBlockKind.FillLimit) == MoveBlindRules.BlindRejectKind.FillLimit
            && MoveBlindRules.FrontierJobStale(1, 1, false, false, 10, 11)
            && !MoveBlindRules.FrontierCacheValid(true, 1, 1, false, false, 10, 11),
            "W2B-16 NoOfferNote 6-category sum, FillLimit mapping, and FillSig staleness");
    }

    static void TestExploreStepTiming()
    {
        var P = new MoveRunParams();
        var f = new MoveRunFacts { Step = GoalKind.Explore, Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100 };

        // Walk 50 tiles (~8.77s) vs dig 2.5s -> dig wins (margin 1.5s)
        var exit50 = new MoveRunRow { Kind = "explore", Key = "travel:area:1:5,0", ExKey = "exit:5,0", X = 5, Y = 0, Path = 50, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 50, FY = 0 };
        var digFast = new MoveRunRow { Kind = "dig", Key = "dig:3,0", ExKey = "dig:3,0", X = 3, Y = 0, DigMark = AIExploreJudge.DigNew, EstSeconds = 2.5f, HasFill = true };
        var st1 = new MoveRunState(1);
        var p1 = st1.Decide(new List<MoveRow> { exit50, digFast }, f, P);
        Program.Check(p1.Index == 1 && p1.Rule == "M-파서새곳" && p1.Why.Contains("보다 파기·메우기(2.5초)가 빨라 새 곳으로"),
            $"W2B-17 ExploreStep digFaster: chooses faster dig/fill over long walk ({p1.Rule}: {p1.Why})");

        // Close margin: walk 26 tiles (~4.56s) vs dig 3.5s -> diff 1.06s < 1.5s -> walk wins
        var exit26 = new MoveRunRow { Kind = "explore", Key = "travel:area:1:5,0", ExKey = "exit:5,0", X = 5, Y = 0, Path = 26, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 26, FY = 0 };
        var digClose = new MoveRunRow { Kind = "dig", Key = "dig:3,0", ExKey = "dig:3,0", X = 3, Y = 0, DigMark = AIExploreJudge.DigNew, EstSeconds = 3.5f };
        var p2 = new MoveRunState(2).Decide(new List<MoveRow> { exit26, digClose }, f, P);
        Program.Check(p2.Index == 0 && p2.Rule == "M-걸어서새곳",
            $"W2B-18 ExploreStep margin: keeps open walk when dig is faster by less than 1.5s ({p2.Rule})");

        // DigOut never competes with walkNew even if faster
        var digOutFast = new MoveRunRow { Kind = "dig", Key = "dig:2,0", ExKey = "dig:2,0", X = 2, Y = 0, DigMark = AIExploreJudge.DigOut, DigOut = true, EstSeconds = 1.0f };
        var p3 = new MoveRunState(3).Decide(new List<MoveRow> { exit50, digOutFast }, f, P);
        Program.Check(p3.Index == 0 && p3.Rule == "M-걸어서새곳",
            $"W2B-19 ExploreStep DigOut guard: DigOut never beats walkNew ({p3.Rule})");

        // Dest step (ask.Dest != null) does NOT apply time comparison
        var fDest = new MoveRunFacts { Step = GoalKind.Goto, Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, HasDest = true, DestX = 60f, DestY = 0f };
        var p4 = new MoveRunState(4).Decide(new List<MoveRow> { exit50, digFast }, fDest, P);
        Program.Check(p4.Index == 0 && p4.Rule == "M-목적지쪽탐험",
            $"W2B-20 ExploreStep dest scope: does not trigger digFaster when ask.Dest != null ({p4.Rule})");

        // EstSeconds == -1f fallback keeps open walk
        var digNoEst = new MoveRunRow { Kind = "dig", Key = "dig:3,0", ExKey = "dig:3,0", X = 3, Y = 0, DigMark = AIExploreJudge.DigNew, EstSeconds = -1f };
        var p5 = new MoveRunState(5).Decide(new List<MoveRow> { exit50, digNoEst }, f, P);
        Program.Check(p5.Index == 0 && p5.Rule == "M-걸어서새곳",
            $"W2B-21 ExploreStep -1f compat: unknown EstSeconds keeps open walk ({p5.Rule})");

        // Blind dig with HasFill sets fill reason on Take
        var blindFill = new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, DigOut = true, Blind = true, HasFill = true, EstSeconds = 4.0f };
        var p6 = new MoveRunState(6).Decide(new List<MoveRow> { exit50, blindFill }, f, P);
        Program.Check(p6.Index == 1 && p6.Rule == "M-못본곳파기" && p6.Why.Contains("못 본 곳으로 파고·메우며 나아감"),
            $"W2B-22 Blind fill fast win: picks faster blind fill and uses fill Take wording ({p6.Rule}: {p6.Why})");

        // GatherScriptState also uses ExploreStep timing comparison
        var gp = new GatherScriptParams();
        var gf = new GatherFacts { Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100 };
        var gExit = new GatherRow { Kind = "explore", Key = "travel:area:1:5,0", ExKey = "exit:5,0", X = 5, Y = 0, Path = 50, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 50, FY = 0 };
        var gDig = new GatherRow { Kind = "dig", Key = "dig:3,0", ExKey = "dig:3,0", X = 3, Y = 0, DigMark = AIExploreJudge.DigNew, EstSeconds = 2.0f, HasFill = true };
        var gpPick = new GatherScriptState(7).Decide(new List<GatherRow> { gExit, gDig }, gf, gp);
        Program.Check(gpPick.Index == 1 && gpPick.Rule == "R6d-파서새곳" && gpPick.Why.Contains("보다 파기·메우기(2.0초)가 빨라 새 곳으로"),
            $"W2B-23 GatherScript ExploreStep timing: faster dig/fill beats long walk ({gpPick.Rule})");
    }

    static void TestCommitBlindHysteresis()
    {
        var P = new MoveRunParams();
        MoveRunRow BlindRow(float est) => new MoveRunRow { Kind = "dig", Key = "dig:12,0", ExKey = "dig:12,0", X = 12, Y = 0, DigOut = true, Blind = true, EstSeconds = est };
        MoveRunRow Cont() => new MoveRunRow { Kind = "continue", Key = "continue", ExKey = "continue" };
        MoveRunRow ExitRow(int path) => new MoveRunRow { Kind = "explore", Key = "travel:area:1:4,0", ExKey = "exit:4,0", X = 4, Y = 0, Path = path, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 4 + path, FY = 0 };
        MoveRunFacts Facts(float now, string running) => new MoveRunFacts { Step = GoalKind.Explore, Now = now, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = running };

        // 1) Unknown remaining time (EstSeconds = -1f) -> NEVER switches even after MinHold
        var stUnk = new MoveRunState(10);
        stUnk.Decide(new List<MoveRow> { BlindRow(-1f) }, Facts(0f, ""), P);
        var pUnk = stUnk.Decide(new List<MoveRow> { Cont(), ExitRow(3) }, Facts(5f, "dig:12,0"), P);
        Program.Check(pUnk.Rule == "M-탐험계속", $"W2B-24 _commitBlind unknown est: never switches ({pUnk.Rule})");

        // 2) Early (< MinHoldSeconds=2s) -> M-최소유지 even with very close exit
        var st = new MoveRunState(11);
        st.Decide(new List<MoveRow> { BlindRow(10f) }, Facts(0f, ""), P);
        var pEarly = st.Decide(new List<MoveRow> { Cont(), ExitRow(3) }, Facts(1f, "dig:12,0"), P);
        // 3) Mid with far walk (path=50 -> ~8.8s; rem=7.0s -> 8.8 + 1.5 >= 7.0) -> stays
        var pMidFar = st.Decide(new List<MoveRow> { Cont(), ExitRow(50) }, Facts(3f, "dig:12,0"), P);
        // 4) Late (t=9.0 -> rem=1.0s; close exit path=3 -> ~0.53s, 0.53 + 1.5 >= 1.0) -> stays
        var pLate = st.Decide(new List<MoveRow> { Cont(), ExitRow(3) }, Facts(9f, "dig:12,0"), P);
        Program.Check(pEarly.Rule == "M-최소유지" && pMidFar.Rule == "M-탐험계속" && pLate.Rule == "M-탐험계속",
            $"W2B-25 _commitBlind hysteresis: early={pEarly.Rule}, midFar={pMidFar.Rule}, late={pLate.Rule}");

        // 5) Mid with newly opened close room (t=3.0 -> rem=7.0s; exit path=6 -> ~1.05s, 1.05 + 1.5 < 7.0) -> switches
        var stSw = new MoveRunState(12);
        stSw.Decide(new List<MoveRow> { BlindRow(10f) }, Facts(0f, ""), P);
        var pSw = stSw.Decide(new List<MoveRow> { Cont(), ExitRow(6) }, Facts(3f, "dig:12,0"), P);
        Program.Check(pSw.Index == 1 && pSw.Rule == "M-걸어서새곳" && pSw.Why.Contains(" [못 본 곳 파기 'dig:12,0' 중 더 가까운 열린 길(1.1초 < 남은 7.0초)이 보여 보통 탐험으로]"),
            $"W2B-26 _commitBlind switch: closer walk beats remaining time by margin ({pSw.Rule}: {pSw.Why})");

        // 6) Destination step (Goto with resolved & unresolved coordinates): skips time-dig override, and releases _commitBlind immediately
        //    on any pickable open exit (even within MinHoldSeconds and even when the exit is slower than remaining blind time)
        var gotoRows = new List<MoveRow>
        {
            new MoveRunRow { Kind = "explore", Key = "travel:area:1:4,0", ExKey = "exit:4,0", X = 4, Y = 0, Path = 40, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 44, FY = 0 },
            new MoveRunRow { Kind = "dig", Key = "dig:3,0", ExKey = "dig:3,0", X = 3, Y = 0, DigMark = AIExploreJudge.DigNew, EstSeconds = 1.5f, HasFill = true }
        };
        var fGotoResolved = new MoveRunFacts { Step = GoalKind.Goto, HasDest = true, DestX = 60, DestY = 0, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100 };
        var fGotoUnresolved = new MoveRunFacts { Step = GoalKind.Goto, HasDest = false, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100 };
        var pGotoRes = new MoveRunState(13).Decide(gotoRows, fGotoResolved, P);
        var pGotoUnres = new MoveRunState(14).Decide(gotoRows, fGotoUnresolved, P);
        // Slow exit (path=80 -> ~14.0s) vs short blind dig remaining (~4.0s at t=1f < MinHoldSeconds=2f):
        // both resolved and unresolved Goto release _commitBlind immediately without time comparison.
        var stGotoBlindRes = new MoveRunState(15);
        stGotoBlindRes.Decide(new List<MoveRow> { BlindRow(5f) }, fGotoResolved, P);
        var fGotoResRun = new MoveRunFacts { Step = GoalKind.Goto, HasDest = true, DestX = 60, DestY = 0, Now = 1f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = "dig:12,0" };
        var pGotoRelRes = stGotoBlindRes.Decide(new List<MoveRow> { Cont(), ExitRow(80) }, fGotoResRun, P);
        var stGotoBlindUnres = new MoveRunState(17);
        stGotoBlindUnres.Decide(new List<MoveRow> { BlindRow(5f) }, fGotoUnresolved, P);
        var fGotoUnresRun = new MoveRunFacts { Step = GoalKind.Goto, HasDest = false, Now = 1f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = "dig:12,0" };
        var pGotoRelUnres = stGotoBlindUnres.Decide(new List<MoveRow> { Cont(), ExitRow(80) }, fGotoUnresRun, P);
        Program.Check(pGotoRes.Index == 0 && pGotoRes.Rule == "M-목적지쪽탐험"
            && pGotoUnres.Index == 0 && pGotoUnres.Rule == "M-목적지쪽탐험"
            && pGotoRelRes.Index == 1 && pGotoRelRes.Rule == "M-목적지쪽탐험" && pGotoRelRes.Why.Contains(" [못 본 곳 파기 'dig:12,0'로 걸어서 갈 새 곳이 보여 보통 탐험으로]")
            && pGotoRelUnres.Index == 1 && pGotoRelUnres.Rule == "M-목적지쪽탐험" && pGotoRelUnres.Why.Contains(" [못 본 곳 파기 'dig:12,0'로 걸어서 갈 새 곳이 보여 보통 탐험으로]"),
            $"W2B-26b Goto (resolved & unresolved) skips time-dig override and releases blind on slower exit before MinHold: res={pGotoRes.Rule}/{pGotoRelRes.Rule}, unres={pGotoUnres.Rule}/{pGotoRelUnres.Rule}");

        // 7) Blind-only dig must NOT set pick.DigNew=true or emit '지도 판정 ... 파서 갈 새 곳 있음' in ReplanReason
        var stBlindOnly = new MoveRunState(16);
        var pShort = new MoveRunParams { GlobalStallSeconds = 10f };
        var fEx0 = new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100 };
        stBlindOnly.Decide(new List<MoveRow> { BlindRow(5f) }, fEx0, pShort);
        var fExLate = new MoveRunFacts { Step = GoalKind.Explore, Now = 15f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100 };
        var pBlindOnly = stBlindOnly.Decide(new List<MoveRow> { BlindRow(5f) }, fExLate, pShort);
        Program.Check(!pBlindOnly.DigNew && pBlindOnly.Replan && pBlindOnly.ReplanReason.Contains("파서 갈 새 곳 없음"),
            $"W2B-26c Blind-only row keeps pick.DigNew=false and ReplanReason accurate: digNew={pBlindOnly.DigNew}, reason='{pBlindOnly.ReplanReason}'");
    }

    static void TestPeekWalkNewConsistency()
    {
        var P = new MoveRunParams();
        ExploreAsk MakeAsk(Func<int, string, string, string, string, MovePick> take, bool givenUpOnly = true) => new ExploreAsk
        {
            Usable = r => true, MoveNames = true, GivenUpOnly = givenUpOnly, Take = take
        };

        // Case 0: Head + Visits + GivenUpOnly baseline consistency
        {
            var stPeek = new PeekProbeMoveState(30);
            var stReal = new PeekProbeMoveState(30);
            var f0 = new MoveFacts { Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100 };
            stPeek.ProbeWayLook(f0); stReal.ProbeWayLook(f0);
            stPeek.NoteRoom(10); stPeek.NoteRoom(20);
            stReal.NoteRoom(10); stReal.NoteRoom(20);
            stPeek.ProbeGiveUp(-10f, 0f, 0f, P);
            stReal.ProbeGiveUp(-10f, 0f, 0f, P);
            var initRows = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "travel:area:20:2,0", ExKey = "exit:2,0", X = 2, Y = 0, Path = 20, GateSteps = 2, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 30, FY = 0 }
            };
            stPeek.ProbeExplore(initRows, f0, P, MakeAsk((i, r, w, c, t) => new MovePick { Index = i, Rule = r }), out _);
            stReal.ProbeExplore(initRows, f0, P, MakeAsk((i, r, w, c, t) => new MovePick { Index = i, Rule = r }), out _);

            var f1 = new MoveFacts { Now = 5f, X = 1f, Y = 0f, Hp = 100, MaxHp = 100, HeadWalk = 20 };
            stPeek.ProbeWayLook(f1); stReal.ProbeWayLook(f1);
            var rows = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "travel:area:20:-1,0", ExKey = "exit:-1,0", X = -1, Y = 0, Path = 4, GateSteps = 2, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = -10, FY = 0, ToRooms = new[] { 10 } },
                new MoveRow { Kind = "explore", Key = "travel:area:20:0,2", ExKey = "exit:0,2", X = 0, Y = 2, Path = 15, GateSteps = 2, Visits = 3, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 0, FY = 16, ToHeadOut = 40 },
                new MoveRow { Kind = "explore", Key = "travel:area:20:3,0", ExKey = "exit:3,0", X = 3, Y = 0, Path = 22, GateSteps = 2, Visits = 0, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 31, FY = 0, ToHeadOut = 18 },
            };
            bool headOnBefore = stPeek.HeadOn; float hxBefore = stPeek.HeadX, hyBefore = stPeek.HeadY; int turnsBefore = stPeek.HeadTurns;
            int peekedPath = stPeek.ProbePeek(rows, f1, P, MakeAsk(null));
            bool noMutation = stPeek.HeadOn == headOnBefore && stPeek.HeadX == hxBefore && stPeek.HeadY == hyBefore && stPeek.HeadTurns == turnsBefore;
            var picked = stReal.ProbeExplore(rows, f1, P, MakeAsk((i, r, w, c, t) => new MovePick { Index = i, Rule = r }), out _);
            Program.Check(noMutation && picked != null && picked.Index == 2 && peekedPath == rows[picked.Index].Path,
                $"W2B-27a PeekWalkNewPath matches ExploreStep with Head/Visits/GivenUpOnly: peek={peekedPath}, pickIdx={picked?.Index}, noMut={noMutation}");
        }

        // Case 1: Visits difference alone flips winner (Path 8 + Visits 3*4 = 20 > Path 11 + Visits 0 = 11)
        {
            var stP = new PeekProbeMoveState(31); var stR = new PeekProbeMoveState(31);
            var f = new MoveFacts { Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100 };
            stP.ProbeWayLook(f); stR.ProbeWayLook(f);
            var rows = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "travel:area:1:2,0", ExKey = "exit:2,0", X = 2, Y = 0, Path = 8, Visits = 3, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 10, FY = 0 },
                new MoveRow { Kind = "explore", Key = "travel:area:1:0,2", ExKey = "exit:0,2", X = 0, Y = 2, Path = 11, Visits = 0, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 0, FY = 11 },
            };
            int p = stP.ProbePeek(rows, f, P, MakeAsk(null));
            var r = stR.ProbeExplore(rows, f, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            Program.Check(r != null && r.Index == 1 && p == 11, $"W2B-27b PeekWalkNewPath visits-only winner flip: peek={p}, pickIdx={r?.Index}");
        }

        // Case 2: Same-turn give-up counterexample — held head drops via OnWay failure and BackToGivenUp rejects the only exit
        {
            var stP = new PeekProbeMoveState(32); var stR = new PeekProbeMoveState(32);
            var f0 = new MoveFacts { Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100 };
            stP.ProbeWayLook(f0); stR.ProbeWayLook(f0);
            stP.NoteRoom(10); stP.NoteRoom(20);
            stR.NoteRoom(10); stR.NoteRoom(20);
            var init = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "travel:area:20:2,0", ExKey = "exit:2,0", X = 2, Y = 0, Path = 10, GateSteps = 2, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 12, FY = 0 }
            };
            stP.ProbeExplore(init, f0, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            stR.ProbeExplore(init, f0, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            var f1 = new MoveFacts { Now = 5f, X = 1f, Y = 0f, Hp = 100, MaxHp = 100, HeadWalk = 10 };
            stP.ProbeWayLook(f1); stR.ProbeWayLook(f1);
            var rows = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "travel:area:20:-1,0", ExKey = "exit:-1,0", X = -1, Y = 0, Path = 6, GateSteps = 2, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 12, FY = 0, ToHeadOut = -2, ToRooms = new[] { 10 } }
            };
            int p = stP.ProbePeek(rows, f1, P, MakeAsk(null));
            var r = stR.ProbeExplore(rows, f1, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            Program.Check(p == -1 && r == null && stP.HeadOn,
                $"W2B-27c PeekWalkNewPath same-turn give-up matches BackToGivenUp filter (both none): peek={p}, pick={(r == null ? "null" : r.Index.ToString())}, headStillOn={stP.HeadOn}");
        }

        // Case 3: Expired record + MoveRunState early-switch peek repeated twice leaves Head, Way, Ver, Asks, Checks, Released, MemSkips untouched
        {
            var stP = new PeekProbeMoveState(33);
            var mem = new AIWayMemory();
            int releasedCount = 0;
            mem.Released += _ => releasedCount++;
            var f0 = new MoveFacts { Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Way = mem };
            stP.ProbeWayLook(f0);
            stP.NoteRoom(10); stP.NoteRoom(20);
            stP.ProbeGiveUp(-10f, 0f, 0f, P);
            int asks0 = mem.Asks, checks0 = mem.Checks, ver0 = mem.Ver, live0 = mem.Live.Count, rel0 = releasedCount, tool0 = mem.ToolHigh;
            var fExp = new MoveFacts { Now = 500f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Way = mem };
            stP.ProbeWayLook(fExp);
            var rows = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "travel:area:20:-1,0", ExKey = "exit:-1,0", X = -1, Y = 0, Path = 5, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = -10, FY = 0, ToRooms = new[] { 10 } }
            };
            int p1 = stP.ProbePeek(rows, fExp, P, MakeAsk(null));
            int p2 = stP.ProbePeek(rows, fExp, P, MakeAsk(null));
            bool pureWay = p1 == 5 && p2 == 5 && mem.Asks == asks0 && mem.Checks == checks0 && mem.Ver == ver0 && mem.Live.Count == live0 && releasedCount == rel0 && mem.ToolHigh == tool0;

            var stRun = new MoveRunState(34);
            var memRun = new AIWayMemory();
            int runReleased = 0;
            memRun.Released += _ => runReleased++;
            var blindRow = new MoveRunRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", X = 20, Y = 0, DigOut = true, Blind = true, EstSeconds = 10f };
            stRun.Decide(new List<MoveRow> { blindRow }, new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = memRun }, P);
            memRun.Note(WayPlace.Exit(new[] { (4, 0, -1) }, "exit:4,0"), WayReason.Stall, "", new WayEvidence(), WayNotes.ActExplore, "old", 0f, 1L);
            int rAsks0 = memRun.Asks, rChecks0 = memRun.Checks, rVer0 = memRun.Ver, rLive0 = memRun.Live.Count;
            var farExit = new MoveRunRow { Kind = "explore", Key = "travel:area:1:4,0", ExKey = "exit:4,0", X = 4, Y = 0, Path = 50, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 54, FY = 0 };
            var contRow = new MoveRunRow { Kind = "continue", Key = "continue", ExKey = "continue" };
            var fStay = new MoveRunFacts { Step = GoalKind.Explore, Now = 3f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = "dig:20,0", Way = memRun };
            var pk1 = stRun.Decide(new List<MoveRow> { contRow, farExit }, fStay, P);
            var pk2 = stRun.Decide(new List<MoveRow> { contRow, farExit }, fStay, P);
            bool pureRun = pk1.Rule == "M-탐험계속" && pk2.Rule == "M-탐험계속" && pk1.MemSkips.Count == 0 && pk2.MemSkips.Count == 0
                && memRun.Asks == rAsks0 && memRun.Checks == rChecks0 && memRun.Ver == rVer0 && memRun.Live.Count == rLive0 && runReleased == 0;
            Program.Check(pureWay && pureRun,
                $"W2B-27d Double peek with expired/live WayMemory mutates nothing: pureWay={pureWay}, pureRun={pureRun}");
        }

        // Case 4: Post-arrival direction bonus — body arrives at east head (10,0), so east exit (Path=11) beats west exit (Path=9)
        {
            var stP = new PeekProbeMoveState(35); var stR = new PeekProbeMoveState(35);
            var f0 = new MoveFacts { Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100 };
            stP.ProbeWayLook(f0); stR.ProbeWayLook(f0);
            var init = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "travel:area:1:2,0", ExKey = "exit:2,0", X = 2, Y = 0, Path = 10, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 10, FY = 0 }
            };
            stP.ProbeExplore(init, f0, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            stR.ProbeExplore(init, f0, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            var fArr = new MoveFacts { Now = 4f, X = 10f, Y = 0f, Hp = 100, MaxHp = 100 };
            stP.ProbeWayLook(fArr); stR.ProbeWayLook(fArr);
            var rows = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "travel:area:1:8,0", ExKey = "exit:8,0", X = 8, Y = 0, Path = 9, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = -5, FY = 0 },
                new MoveRow { Kind = "explore", Key = "travel:area:1:12,0", ExKey = "exit:12,0", X = 12, Y = 0, Path = 11, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 25, FY = 0 },
            };
            int p = stP.ProbePeek(rows, fArr, P, MakeAsk(null));
            var r = stR.ProbeExplore(rows, fArr, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            Program.Check(r != null && r.Index == 1 && p == 11 && stP.HeadOn,
                $"W2B-27e Post-arrival direction bonus agrees in peek & real: peek={p}, pickIdx={r?.Index}");
        }

        // Case 5: Twice let-go within HeadAgainSeconds (20s) -> second drop gives up ground and BackToGivenUp filters it identically
        {
            var stP = new PeekProbeMoveState(36); var stR = new PeekProbeMoveState(36);
            void SetupTwiceDrop(PeekProbeMoveState st)
            {
                var f0 = new MoveFacts { Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100 };
                st.ProbeWayLook(f0);
                st.NoteRoom(10); st.NoteRoom(20);
                st.ProbeExplore(new List<MoveRow> { new MoveRow { Kind = "explore", Key = "e1", ExKey = "e1", X = 2, Y = 0, Path = 10, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 20, FY = 0 } },
                    f0, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
                var f5 = new MoveFacts { Now = 5f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100 };
                st.ProbeWayLook(f5);
                st.ProbeExplore(new List<MoveRow> { new MoveRow { Kind = "explore", Key = "e2", ExKey = "e2", X = 0, Y = 2, Path = 10, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 0, FY = 30 } },
                    f5, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
                var f10 = new MoveFacts { Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100 };
                st.ProbeWayLook(f10);
                st.ProbeExplore(new List<MoveRow> { new MoveRow { Kind = "explore", Key = "e1", ExKey = "e1", X = 2, Y = 0, Path = 10, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 20, FY = 0 } },
                    f10, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            }
            SetupTwiceDrop(stP); SetupTwiceDrop(stR);
            var f15 = new MoveFacts { Now = 15f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, HeadWalk = 10 };
            stP.ProbeWayLook(f15); stR.ProbeWayLook(f15);
            var rows = new List<MoveRow>
            {
                new MoveRow { Kind = "explore", Key = "eBack", ExKey = "eBack", X = -1, Y = 0, Path = 6, GateSteps = 2, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 23, FY = 0, ToHeadOut = -2, ToRooms = new[] { 10 } }
            };
            int p = stP.ProbePeek(rows, f15, P, MakeAsk(null));
            var r = stR.ProbeExplore(rows, f15, P, MakeAsk((i, ru, w, c, t) => new MovePick { Index = i, Rule = ru }), out _);
            Program.Check(p == -1 && r == null && stP.HeadOn,
                $"W2B-27f Twice let-go within 20s gives up and filters identically in peek & real: peek={p}, pick={(r == null ? "null" : r.Index.ToString())}");
        }

        // Case 6: Fled-spot read-only peek leaves Asks, QuickUse, and GateWasOpen unchanged across 2 peeks (both direct PeekFled and UsablePeek path)
        {
            var mem = new AIWayMemory();
            var fp = FightSpotParams.Default;
            var spot = mem.NoteFlight(4f, 0f, CombatFleeCause.Health, 0f, fp);
            int asks0 = mem.Asks, quick0 = mem.QuickUse;
            bool gateOpen0 = spot.Ev.Fled.GateWasOpen;
            var v1 = mem.PeekFled(WayChooser.Code, false, 0f, 0f, 8f, 0f, gate: true, now: 5f, fp, out string w1);
            var v2 = mem.PeekFled(WayChooser.Code, false, 0f, 0f, 8f, 0f, gate: true, now: 5f, fp, out string w2);
            var vNamed1 = mem.PeekFled(WayChooser.Named, false, 0f, 0f, 8f, 0f, gate: true, now: 5f, fp, out _);
            var vNamed2 = mem.PeekFled(WayChooser.Named, false, 0f, 0f, 8f, 0f, gate: true, now: 5f, fp, out _);
            bool directPure = !v1.Skip && !v2.Skip && w1 == "" && w2 == "" && !vNamed1.Skip && !vNamed2.Skip
                && mem.Asks == asks0 && mem.QuickUse == quick0 && spot.Ev.Fled.GateWasOpen == gateOpen0;

            // Compare MoveRunState._commitBlind staying on blind dig with vs without fled peek: UsablePeek must add 0 Asks
            var memWithPeek = new AIWayMemory();
            memWithPeek.NoteFlight(4f, 0f, CombatFleeCause.Health, 0f, fp);
            var stWithPeek = new MoveRunState(37);
            var blindWithEst = new MoveRunRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", X = 20, Y = 0, DigOut = true, Blind = true, EstSeconds = 10f };
            stWithPeek.Decide(new List<MoveRow> { blindWithEst }, new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = memWithPeek }, P);

            var memNoPeek = new AIWayMemory();
            memNoPeek.NoteFlight(4f, 0f, CombatFleeCause.Health, 0f, fp);
            var stNoPeek = new MoveRunState(37);
            var blindNoEst = new MoveRunRow { Kind = "dig", Key = "dig:20,0", ExKey = "dig:20,0", X = 20, Y = 0, DigOut = true, Blind = true, EstSeconds = -1f };
            stNoPeek.Decide(new List<MoveRow> { blindNoEst }, new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = memNoPeek }, P);

            var farExit = new MoveRunRow { Kind = "explore", Key = "travel:area:1:8,0", ExKey = "exit:8,0", X = 8, Y = 0, Path = 50, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 58, FY = 0 };
            var contRow = new MoveRunRow { Kind = "continue", Key = "continue", ExKey = "continue" };
            int aBeforeWith = memWithPeek.Asks, qBeforeWith = memWithPeek.QuickUse;
            int aBeforeNo = memNoPeek.Asks, qBeforeNo = memNoPeek.QuickUse;
            var pkWith = stWithPeek.Decide(new List<MoveRow> { contRow, farExit }, new MoveRunFacts { Step = GoalKind.Explore, Now = 3f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = "dig:20,0", Way = memWithPeek }, P);
            var pkNo = stNoPeek.Decide(new List<MoveRow> { contRow, farExit }, new MoveRunFacts { Step = GoalKind.Explore, Now = 3f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = "dig:20,0", Way = memNoPeek }, P);
            bool runPeekPure = pkWith.Rule == "M-탐험계속" && pkNo.Rule == "M-탐험계속"
                && (memWithPeek.Asks - aBeforeWith) == (memNoPeek.Asks - aBeforeNo)
                && (memWithPeek.QuickUse - qBeforeWith) == (memNoPeek.QuickUse - qBeforeNo);
            Program.Check(directPure && runPeekPure,
                $"W2B-27g PeekFled & UsablePeek leave Asks/QuickUse/GateWasOpen untouched: directPure={directPure}, runPeekPure={runPeekPure}");
        }
    }

    static void TestReviewFixesAndWiring()
    {
        // J1: same target queried alternately with maxFills=16, maxFills=4, and unlimited(-1) stays strictly isolated in cache
        long raw = ((long)24 << 32) ^ unchecked((uint)(-17));
        long blindBase = raw ^ unchecked((long)0x0800000000000000L);
        long kUnlim = MoveBlindRules.PlanKeyWithFills(blindBase, -1);
        long k16 = MoveBlindRules.PlanKeyWithFills(blindBase, 16);
        long k4 = MoveBlindRules.PlanKeyWithFills(blindBase, 4);
        long k0 = MoveBlindRules.PlanKeyWithFills(blindBase, 0);
        var cache = new Dictionary<long, string>();
        cache[kUnlim] = "unlimited";
        cache[k16] = "cap16";
        cache[k4] = "cap4";
        cache[k0] = "cap0";
        Program.Check(kUnlim == blindBase
            && kUnlim != k16 && k16 != k4 && k4 != k0 && kUnlim != k0
            && cache[MoveBlindRules.PlanKeyWithFills(blindBase, 16)] == "cap16"
            && cache[MoveBlindRules.PlanKeyWithFills(blindBase, -1)] == "unlimited"
            && cache[MoveBlindRules.PlanKeyWithFills(blindBase, 4)] == "cap4"
            && cache[MoveBlindRules.PlanKeyWithFills(blindBase, 0)] == "cap0",
            "W2B-28 J1 PlanKeyWithFills: unlimited(-1) and finite caps (16, 4, 0) stay strictly isolated for identical tile/policy");

        // B1: ShouldSetFrontierPending truth table
        bool fpTable = MoveBlindRules.ShouldSetFrontierPending(false, false)
            && !MoveBlindRules.ShouldSetFrontierPending(true, false)
            && !MoveBlindRules.ShouldSetFrontierPending(false, true)
            && !MoveBlindRules.ShouldSetFrontierPending(true, true);
        Program.Check(fpTable, "W2B-29 B1 ShouldSetFrontierPending: true only when neither open walk nor layer-2a dig exists");

        // B8: Cumulative execution fill budget pure functions (0, cap-1, cap, cap+1, cap=0, unlimited=-1)
        bool budgetOk = MoveBlindRules.RemainingFillBudget(16, 0) == 16 && !MoveBlindRules.FillBudgetReached(16, 0)
            && MoveBlindRules.RemainingFillBudget(16, 15) == 1 && !MoveBlindRules.FillBudgetReached(16, 15)
            && MoveBlindRules.RemainingFillBudget(16, 16) == 0 && MoveBlindRules.FillBudgetReached(16, 16)
            && MoveBlindRules.RemainingFillBudget(16, 20) == 0 && MoveBlindRules.FillBudgetReached(16, 20)
            && MoveBlindRules.RemainingFillBudget(0, 0) == 0 && MoveBlindRules.FillBudgetReached(0, 0)
            && MoveBlindRules.RemainingFillBudget(-1, 0) == -1 && !MoveBlindRules.FillBudgetReached(-1, 0)
            && MoveBlindRules.RemainingFillBudget(-1, 100) == -1 && !MoveBlindRules.FillBudgetReached(-1, 100);
        Program.Check(budgetOk, "W2B-30 B8 RemainingFillBudget & FillBudgetReached: 0, cap-1, cap, cap+1, zero-cap, unlimited");

        // B8: J2 blocks suppression pure truth table + all 3 rejection branches simulation
        bool suppressTable = !MoveBlindRules.ShouldSuppressBlindBlocks(false, false, false)
            && MoveBlindRules.ShouldSuppressBlindBlocks(false, true, false)
            && MoveBlindRules.ShouldSuppressBlindBlocks(false, false, true)
            && MoveBlindRules.ShouldSuppressBlindBlocks(false, true, true)
            && !MoveBlindRules.ShouldSuppressBlindBlocks(true, false, false)
            && !MoveBlindRules.ShouldSuppressBlindBlocks(true, true, false)
            && !MoveBlindRules.ShouldSuppressBlindBlocks(true, false, true)
            && !MoveBlindRules.ShouldSuppressBlindBlocks(true, true, true);
        List<string> SimThreeRejects(bool fromWatch, bool hasWalk, bool hasJudge)
        {
            var blocks = new List<string>();
            bool sup = MoveBlindRules.ShouldSuppressBlindBlocks(fromWatch, hasWalk, hasJudge);
            if (!sup) blocks.Add("null-plan");
            if (MoveBlindRules.RejectZeroWalkEnd(fromWatch || hasWalk, 0, 0, false, true) && !sup) blocks.Add("zero-walk");
            if (MoveBlindRules.WayNo(20, 0, 25, new MoveRunParams()) != null && !sup) blocks.Add("way-no");
            return blocks;
        }
        var bCoexist = SimThreeRejects(false, true, false);
        var bJudge = SimThreeRejects(false, false, true);
        var bWatch = SimThreeRejects(true, true, false);
        var bAlone = SimThreeRejects(false, false, false);
        Program.Check(suppressTable && bCoexist.Count == 0 && bJudge.Count == 0 && bWatch.Count == 3 && bAlone.Count == 2,
            $"W2B-31 B8 ShouldSuppressBlindBlocks & 3 rejection branches: table={suppressTable}, coexist={bCoexist.Count}, judge={bJudge.Count}, watch={bWatch.Count}, alone={bAlone.Count}");

        string prep = NoProgressTests.Src("AIBrain.Preparation.cs");
        string gather = NoProgressTests.Src("AIBrain.GatherScript.cs");
        string explore = NoProgressTests.Src("AIBrain.Candidates.Explore.cs");
        string tunnelSkill = NoProgressTests.Src("AITunnelSkill.cs");
        string actions = NoProgressTests.Src("AIActions.cs");
        string batch = NoProgressTests.Src("AITunnel.Batch.cs");
        int CountOf(string src, string needle)
        {
            int n = 0, idx = 0;
            while ((idx = src.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0) { n++; idx += needle.Length; }
            return n;
        }
        int skillMaxFillsSites = CountOf(tunnelSkill, "maxFills: RemainingMaxFills");
        int exploreBlockGuards = CountOf(explore, "if (!suppressBlocks) blocks.Add(");
        Program.Check(prep.Contains("MoveBlindRules.PlanKeyWithFills(")
            && prep.Contains("TryBlindCachedPlan(Dictionary<long, (float at, int2 from, TunnelPlan plan, string why, int mapRev)> plans, int2 target, bool trapped, out TunnelPlan plan, int maxFills = -1)")
            && gather.Contains("TryBlindCachedPlan(prepared.Context.Plans, t.tile, prepared.Context.Trapped, out var blindPlan, t.digMaxFills)"),
            "W2B-32 J1 wiring: PlanC/PrewarmKey/TryBlindCachedPlan and GatherScript isolate cache keys by maxFills");
        Program.Check(exploreBlockGuards == 3
            && explore.Contains("MoveBlindRules.ShouldSuppressBlindBlocks(fromWatch, JudgeWalk.New, hasJudgeDig)")
            && explore.Contains("if (MoveBlindRules.ShouldSetFrontierPending(JudgeWalk.New, hasJudgeDig, digMode)) st._fPending = true;")
            && explore.Contains("BRAIN: frontier search start")
            && explore.Contains("BRAIN: frontier search discard reason="),
            $"W2B-33 B1/J2/Scene7 wiring: blockGuards={exploreBlockGuards} (expected 3), ShouldSetFrontierPending & frontier start/discard logs wired");
        Program.Check(skillMaxFillsSites == 4
            && tunnelSkill.Contains("MoveBlindRules.RemainingFillBudget(MaxFills, _crossFilled)")
            && tunnelSkill.Contains("MoveBlindRules.FillBudgetReached(MaxFills, _crossFilled)")
            && actions.Contains("MaxFills = c.digMaxFills")
            && batch.Contains("if (existingFillCaps != null) b.FillCaps = existingFillCaps;")
            && !batch.Contains("WithoutStaleWhy"),
            $"W2B-34 B8/D2/H2 wiring: TunnelSkill maxFills sites={skillMaxFillsSites} (expected 4), budget helpers & direct existingFillCaps reuse wired");

        // Open-walk frontier cache freshness / usability boundaries
        bool freshOk = !MoveBlindRules.FrontierCacheFresh(false, 0f, 0, false)
            && !MoveBlindRules.FrontierCacheFresh(false, 0f, 0, true)
            && MoveBlindRules.FrontierCacheFresh(true, 19f, 10, false)
            && !MoveBlindRules.FrontierCacheFresh(true, 20f, 0, false)
            && !MoveBlindRules.FrontierCacheFresh(true, 5f, 11, false)
            && MoveBlindRules.FrontierCacheFresh(true, 19f, 100, true)
            && MoveBlindRules.FrontierCacheFresh(true, 20f, 40, true)
            && MoveBlindRules.FrontierCacheFresh(true, 39f, 40, true)
            && !MoveBlindRules.FrontierCacheFresh(true, 20f, 41, true)
            && !MoveBlindRules.FrontierCacheFresh(true, 40f, 0, true);
        bool usableOk = !MoveBlindRules.FrontierCacheUsable(false, 0f, 0, false)
            && !MoveBlindRules.FrontierCacheUsable(false, 0f, 0, true)
            && MoveBlindRules.FrontierCacheUsable(true, 59f, 20, false)
            && !MoveBlindRules.FrontierCacheUsable(true, 60f, 0, false)
            && !MoveBlindRules.FrontierCacheUsable(true, 5f, 21, false)
            && MoveBlindRules.FrontierCacheUsable(true, 59f, 48, true)
            && !MoveBlindRules.FrontierCacheUsable(true, 60f, 0, true)
            && !MoveBlindRules.FrontierCacheUsable(true, 5f, 49, true);
        Program.Check(freshOk && usableOk,
            $"W2B-35 FrontierCacheFresh & FrontierCacheUsable boundaries: fresh={freshOk}, usable={usableOk}");

        // Shared per-frame frontier step budget (urgent solo/overlap, 1..4 background members, cap exhaustion)
        int used = 0, bgSum = 0;
        bool bgFourOk = true;
        for (int m = 0; m < 4; m++)
        {
            int b = MoveBlindRules.FrontierStepBudget(used, urgent: false);
            if (b != 100) bgFourOk = false;
            used += b; bgSum += b;
        }
        int bg5 = MoveBlindRules.FrontierStepBudget(used, urgent: false);
        bool stepBudgetOk = MoveBlindRules.FrontierStepBudget(0, urgent: true) == 400
            && MoveBlindRules.FrontierStepBudget(250, urgent: true) == 150
            && MoveBlindRules.FrontierStepBudget(350, urgent: true) == 100
            && MoveBlindRules.FrontierStepBudget(400, urgent: true) == 100
            && MoveBlindRules.FrontierStepBudget(500, urgent: true) == 100
            && bgFourOk && bgSum == 400 && bg5 == 0
            && MoveBlindRules.FrontierStepBudget(350, urgent: false) == 50
            && MoveBlindRules.FrontierStepBudget(450, urgent: false) == 0;
        string loop = NoProgressTests.Src("AIBrain.Loop.cs");
        Program.Check(stepBudgetOk
            && explore.Contains("MoveBlindRules.FrontierCacheFresh(have, age, moved, JudgeWalk.New)")
            && explore.Contains("MoveBlindRules.FrontierCacheUsable(have, age, moved, JudgeWalk.New)")
            && explore.Contains("openWalk={JudgeWalk.New}")
            && loop.Contains("MoveBlindRules.FrontierStepBudget(_frontierFrameBudgetUsed, S._fPending, FrontierTilesPerFrame)"),
            $"W2B-36 FrontierStepBudget & loop/explore wiring: budget={stepBudgetOk}, bgSum={bgSum}, bg5={bg5}");
    }
}
