using System;
using System.Collections.Generic;
using Unity.Mathematics;

// Core truth-table and production-cut tests for designated order behavior.
public static class DesignatedOrderTests
{
    static void C(bool ok, string what) => Program.Check(ok, "DESIG " + what);

    public static void RunC1()
    {
        TestNamedTakeNoFillReplacement();
        TestFreshAndConfirmedTableTruthTable();
        TestUnconfirmedPartialTakeRules();
        TestTakeBlockNoteConfirmedBoundary();
    }

    // Direct-named take (chest:A) never gets replacement prep from another chest or smelting;
    // where-less take and code-inserted take keep their normal behavior.
    static void TestNamedTakeNoFillReplacement()
    {
        PlanWorld WorldWith(int aCount, int bCount, int shareBudget = -1, Func<PlanStep, bool> byCode = null)
        {
            var w = new PlanWorld
            {
                TakeLabel = AIStockScope.TakeLabel,
                ByCode = byCode,
                Smelt = (output, _) => output == "CopperBar" ? new PlanSmeltCost { Station = "station:Furnace@0,0", Input = "CopperOre", Per = 1, Seconds = 5f } : null,
            };
            w.BagMaterial["CopperOre"] = 20;
            w.Chests.Add(new PlanChest { Key = "-5,0", X = -5, Y = 0, Items = { ["CopperBar"] = aCount } });
            w.Chests.Add(new PlanChest { Key = "5,0", X = 5, Y = 0, Items = { ["CopperBar"] = bCount } });
            if (shareBudget >= 0)
            {
                w.Share = new ShareBudget(new Dictionary<string, int> { ["CopperBar"] = shareBudget }, null);
                w.ShareHeld = it => it == "CopperBar";
            }
            return w;
        }

        // 1) A=0, B=10, furnace has ore -> direct-named take stays short with 0 inserts
        var fZero = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("take", "CopperBar", 5, "chest:-5,0") }, WorldWith(0, 10));
        C(fZero.Before.Short && fZero.Before.Direct[0].Have == 0 && !fZero.Inserted && fZero.Steps.Count == 1 && fZero.Covered.Count == 0,
            "C1-A3 named take A=0: 0 prep inserts from B or smelt, stays short at A");

        // 2) A=6 but all 6 held by another member's share (budget=0), B=10 -> 0 inserts
        var fShare = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("take", "CopperBar", 5, "chest:-5,0") }, WorldWith(6, 10, shareBudget: 0));
        C(fShare.Before.Short && fShare.Before.Direct[0].Have == 0 && !fShare.Inserted && fShare.Steps.Count == 1,
            "C1-A3 named take A=others' share: 0 prep inserts, stays short at A");

        // 3) A=3 partial, want 5, B=10 -> 0 inserts, missing 2
        var fPart = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("take", "CopperBar", 5, "chest:-5,0") }, WorldWith(3, 10));
        C(fPart.Before.Short && fPart.Before.Direct[0].Have == 3 && fPart.Before.Direct[0].Missing == 2 && !fPart.Inserted && fPart.Steps.Count == 1,
            "C1-A3 named take A=partial(3/5): 0 prep inserts from B, missing 2");

        // 4) Control: where-less take draws from B without shortage
        var fAny = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("take", "CopperBar", 5, null) }, WorldWith(0, 10));
        C(!fAny.Before.Short && !fAny.Inserted, "C1-A3 control: where-less take uses B normally");

        // 5) Control: code-inserted take (ByCode=true) is still eligible for Fill
        var codeStep = new PlanStep("take", "CopperBar", 5, "chest:-5,0");
        var fCode = AIPlanMaterials.Fill(new List<PlanStep> { codeStep }, WorldWith(0, 10, byCode: s => ReferenceEquals(s.Origin, codeStep)));
        C(fCode.Before.Short && fCode.Inserted && fCode.Steps.Count > 1,
            "C1-M8 control: ByCode take still allows Fill preparation");

        // 6) Unconfirmed named chest in w.Unseen: direct-named skips shortage; ByCode does not
        var wUnseen = WorldWith(0, 10);
        wUnseen.Unseen.Add("-5,0");
        var fDirectUnseen = AIPlanMaterials.Fill(new List<PlanStep> { new PlanStep("take", "CopperBar", 5, "chest:-5,0") }, wUnseen);
        var codeUnseen = new PlanStep("take", "CopperBar", 5, "chest:-5,0");
        var wCodeUnseen = WorldWith(0, 10, byCode: s => ReferenceEquals(s.Origin, codeUnseen));
        wCodeUnseen.Unseen.Add("-5,0");
        var fCodeUnseen = AIPlanMaterials.Fill(new List<PlanStep> { codeUnseen }, wCodeUnseen);
        C(!fDirectUnseen.Before.Short && !fDirectUnseen.Inserted && fCodeUnseen.Before.Short,
            "unseen named chest: direct-named skips shortage to go open, ByCode does not");

        // 7) Six short direct-named takes before a normal step do not consume Fill's MaxInserts budget
        var wBudget = WorldWith(0, 10);
        wBudget.Chests[1].Items["Wood"] = 10;
        var plan7 = new List<PlanStep>();
        for (int i = 0; i < AIPlanMaterials.MaxInserts; i++)
            plan7.Add(new PlanStep("take", "CopperBar", 5, "chest:-5,0"));
        plan7.Add(new PlanStep("give", "Wood", 5, "host"));
        var fAfterSix = AIPlanMaterials.Fill(plan7, wBudget);
        C(fAfterSix.Inserted && fAfterSix.Inserts.Count == 1 && ReferenceEquals(fAfterSix.Inserts[0].before, plan7[AIPlanMaterials.MaxInserts])
            && fAfterSix.Inserts[0].steps.Exists(s => s.Do == "take" && s.Item == "Wood" && s.Where == "chest:5,0"),
            "Fill skips direct-named takes without burning MaxInserts rounds so later steps still get prep");

        // 8) WhereByCode propagates through AIOwedStore.Split, AIPlanShare.Copy, and planner/host wiring
        var split = AIOwedStore.Split("store", false, null, null, -1, new List<OwedBagItem>
        {
            new OwedBagItem { Item = "Wood", Bag = 5, OwedOthers = 0, OwedAll = 0 },
            new OwedBagItem { Item = "CopperBar", Bag = 6, OwedOthers = 4, OwedAll = 4, BaseChest = "chest:-5,0" },
        });
        var copiedRouted = AIPlanShare.Copy(split.Steps[1], 2);
        var copiedOwn = AIPlanShare.Copy(split.Steps[0], 3);
        string owedPlan = NoProgressTests.Src("AIPlanner.OwedStore.cs");
        string goalsSrc = NoProgressTests.Src("AIGoals.cs");
        string craftAskSrc = NoProgressTests.Src("AIPlanner.CraftAsk.cs");
        string plannerSrc = NoProgressTests.Src("AIPlanner.cs");
        bool whereByCodeOk = split != null && split.Steps.Count == 3
            && !split.Steps[0].WhereByCode && split.Steps[1].WhereByCode && !split.Steps[2].WhereByCode
            && copiedRouted.WhereByCode && !copiedOwn.WhereByCode
            && owedPlan.Contains("st.WhereByCode = true;")
            && owedPlan.Contains("x.WhereByCode = true;")
            && goalsSrc.Contains("if (!string.IsNullOrEmpty(destination) && !string.Equals(named, destination, StringComparison.Ordinal)) Goal.byCode = true;")
            && craftAskSrc.Contains("ApplyStepExtras(st);")
            && plannerSrc.Contains("g.byCode = S.Plan.ByCode.Contains(st) || st.WhereByCode;");
        C(whereByCodeOk, "WhereByCode set on code-chosen store chests, preserved by Copy, and wired into Goal.byCode");
    }

    // Truth table for BaseStockRowView.Fresh and AIBaseStockTake.ConfirmedTable across all base read states.
    static void TestFreshAndConfirmedTableTruthTable()
    {
        var bases = new List<ShareBase> { new ShareBase("base", true, 0, 0) };
        string BaseOf(int x, int y) => AIBaseStock.BaseOf(bases, null, x, y);
        BoardChest Make(string key, int x, int y, int wood)
        {
            var c = new BoardChest { Key = key, X = x, Y = y, Opened = true, Free = 10, Slots = 18 };
            if (wood > 0) c.Items["Wood"] = wood;
            return c;
        }

        var b = new ShareBoard();
        var st = new BaseStockState();
        const string A = "chest:InventoryChest@2,2", B = "chest:InventoryChest@4,2", D = "chest:InventoryChest@6,2";

        // Seeded before first read -> Fresh == false
        AIBaseStock.Seed(b, st, "base", new[] { Make(A, 2, 2, 0) }, BaseOf);
        var seededRows = AIBaseStock.Rows(b, st, BaseOf);
        bool seedNotFresh = seededRows.Count == 1 && !seededRows[0].Fresh && !AIBaseStockTake.ConfirmedTable(true, seededRows[0].Fresh, 100);

        // Full read of A, B, D at T=1000 -> all three Fresh == true
        AIBaseStock.Apply(b, st, "base", new[] { Make(A, 2, 2, 0), Make(B, 4, 2, 0), Make(D, 6, 2, 0) }, true, null, BaseOf, 1000);
        var r1 = AIBaseStock.Rows(b, st, BaseOf);
        bool allFresh = r1.Count == 3 && r1.TrueForAll(x => x.Fresh && AIBaseStockTake.ConfirmedTable(true, x.Fresh, 100));

        // Second read at T=5000: only A is read; B's tile is unloaded (kept with ReadMs=1000); D's tile is loaded (Missed=1)
        AIBaseStock.Apply(b, st, "base", new[] { Make(A, 2, 2, 0) }, true, (x, y) => x != 4, BaseOf, 5000);
        var r2 = AIBaseStock.Rows(b, st, BaseOf);
        var vA = r2.Find(x => x.Row.Key == A);
        var vB = r2.Find(x => x.Row.Key == B);
        var vD = r2.Find(x => x.Row.Key == D);
        bool splitFresh = vA != null && vA.Fresh && AIBaseStockTake.ConfirmedTable(true, vA.Fresh, 100)
            && vB != null && vB.Live && vB.Missed == 0 && !vB.Stale && !vB.Fresh && !AIBaseStockTake.ConfirmedTable(true, vB.Fresh, 100)
            && vD != null && vD.Live && vD.Missed == 1 && !vD.Fresh && !AIBaseStockTake.ConfirmedTable(true, vD.Fresh, 100);

        // Base unloaded at T=9000 -> Stale == true, none Fresh
        AIBaseStock.Apply(b, st, "base", new List<BoardChest>(), false, null, BaseOf, 9000);
        var r3 = AIBaseStock.Rows(b, st, BaseOf);
        bool staleNoneFresh = r3.Count == 3 && r3.TrueForAll(x => x.Stale && !x.Fresh && !AIBaseStockTake.ConfirmedTable(true, x.Fresh, 100));

        // Outside base / unopened chest -> never confirmed
        bool outsideUnopened = !AIBaseStockTake.ConfirmedTable(false, true, 100)
            && !AIBaseStockTake.ConfirmedTable(true, true, 0);

        C(seedNotFresh && allFresh && splitFresh && staleNoneFresh && outsideUnopened,
            $"C1-K4/M2 Fresh/ConfirmedTable truth table: seed={!seedNotFresh} all={allFresh} split={splitFresh} stale={staleNoneFresh} outside={outsideUnopened}");
    }

    static void TestUnconfirmedPartialTakeRules()
    {
        // Unconfirmed named chest with 0 remembered -> asks for remainder (or 1 when count==0)
        bool unseen = AIBaseStockTake.UnseenNamedTakeCount(true, false, 10, 0) == 10
            && AIBaseStockTake.UnseenNamedTakeCount(true, false, 10, 4) == 6
            && AIBaseStockTake.UnseenNamedTakeCount(true, false, 0, 0) == 1
            && AIBaseStockTake.UnseenNamedTakeCount(true, false, 5, 5) == 0
            && AIBaseStockTake.UnseenNamedTakeCount(true, true, 10, 0) == -1
            && AIBaseStockTake.UnseenNamedTakeCount(false, false, 10, 0) == -1;
        // Partial take from remembered > 0 stays capped by min(left, seen)
        bool partial = AIBaseStockTake.ErrandTakeCount(true, 10, 0, 5) == 5
            && AIBaseStockTake.ErrandTakeCount(true, 10, 7, 5) == 3
            && AIBaseStockTake.ErrandTakeCount(true, 10, 10, 5) == 0;
        C(unseen && partial, "C1-K4/M3 UnseenNamedTakeCount & partial ErrandTakeCount rules");
    }

    // Production cut TakeNoteCut: confirmed 0-item note omits "다시 열어 보면" and uses TakeOthersWords;
    // unconfirmed out-of-view chest does not hit the confirmed 0-item branch.
    static void TestTakeBlockNoteConfirmedBoundary()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        void Prep()
        {
            TakeScene.AIBase.Known.Clear();
            TakeScene.AIChestWay.NoWay.Clear();
            TakeScene.AIChestWay.CheckNone.Clear();
            TakeScene.AIInventory.VisibleChests.Clear();
            TakeScene.AIInventory.HasNamed = true;
            TakeScene.AIInventory.Named = new int2(10, 10);
            TakeScene.AIGoals.Goal = new TakeScene.AIGoal { item = TakeScene.ObjectID.Wood, where = "chest:10,10", count = 5 };
        }

        // 1) Confirmed fresh table chest at (10,10) with 0 Wood; holding chest (20,20) and unseen (30,30)
        Prep();
        TakeScene.AIBase.Known.Add(new TakeScene.AIBase.ChestMem { tile = new int2(10, 10), openedUnix = now - 60, fromTable = true, tableFresh = true });
        var other = new TakeScene.AIBase.ChestMem { tile = new int2(20, 20), openedUnix = now - 60, fromTable = true, tableFresh = true };
        other.items[TakeScene.ObjectID.Wood] = 8;
        TakeScene.AIBase.Known.Add(other);
        TakeScene.AIBase.Known.Add(new TakeScene.AIBase.ChestMem { tile = new int2(30, 30), openedUnix = 0 });
        var f1 = new CraftFacts();
        TakeScene.TakeNoteCut.Run(new TakeScene.World(), new TakeScene.Entity(), f1);
        string n1 = f1.ChestNote ?? "";
        C(n1.Contains("지목한 상자 (10,10)") && n1.Contains("Wood 0개") && !n1.Contains("다시 열어 보면")
            && n1.Contains("다른 상자: (20,20)(Wood 8 있다고 봄") && n1.Contains("안을 모르는 상자 1개((30,30))"),
            "C1-A6 confirmed fresh table 0-item note omits '다시 열어 보면' and separates holding/unseen: " + n1);

        // 2) Visible live chest at (10,10) with 0 Wood (even though !fromTable / !tableFresh)
        Prep();
        TakeScene.AIBase.Known.Add(new TakeScene.AIBase.ChestMem { tile = new int2(10, 10), openedUnix = now - 60, fromTable = false, tableFresh = false });
        TakeScene.AIInventory.VisibleChests[new int2(10, 10)] = (new TakeScene.Entity { Index = 7 }, new Dictionary<TakeScene.ObjectID, int>());
        var f2 = new CraftFacts();
        TakeScene.TakeNoteCut.Run(new TakeScene.World(), new TakeScene.Entity(), f2);
        string n2 = f2.ChestNote ?? "";
        C(n2.Contains("지금 확인한 결과 Wood 0개") && !n2.Contains("다시 열어 보면"),
            "C1-M2 visible live 0-item note confirms immediately: " + n2);

        // 3) Out-of-view unconfirmed chest (!tableFresh) with remembered 0 Wood -> does not use confirmed 0-item branch
        Prep();
        TakeScene.AIBase.Known.Add(new TakeScene.AIBase.ChestMem { tile = new int2(10, 10), openedUnix = now - 60, fromTable = true, tableFresh = false });
        var f3 = new CraftFacts();
        TakeScene.TakeNoteCut.Run(new TakeScene.World(), new TakeScene.Entity(), f3);
        string n3 = f3.ChestNote ?? "";
        C(!n3.Contains("지목한 상자 (10,10)는 ") && n3.Contains("다른 상자"),
            "C1-M2/A3 unconfirmed table chest skips confirmed 0-item branch and still appends other chests: " + n3);
    }

    public static void RunC2()
    {
        TestDestApproachLatchAndHandback();
        TestDestApproachWorkContractExhaustion();
        TestDestApproachFormatBlockReason();
        TestDestApproachNoProgressAndWiring();
    }

    static DestApproachProbe MakeChestProbe(bool eligible, int x, int y, int routeSteps)
        => new DestApproachProbe
        {
            Eligible = eligible,
            DirectNamed = true,
            HasAlternative = false,
            CanActNow = false,
            RouteSteps = routeSteps,
            X = x,
            Y = y,
            Prefix = "지목 상자 접근",
            TargetLabel = $"지목 상자 ({x},{y})",
            TargetKey = $"chest:{x},{y}",
        };

    static void TestDestApproachLatchAndHandback()
    {
        var st = new DestApproachState();
        st.Clear();

        // First valid build on new take A (goalRev=1, routeSteps=-1) activates immediately
        var pA = MakeChestProbe(true, 12, -8, -1);
        bool onA = AIDestApproachRules.BeginBuild(st, 1, "craft", in pA, 20f, out bool enteredA, out bool handbackA, out bool reentryExA);
        C(onA && enteredA && !handbackA && !reentryExA && st.Active && st.GoalRev == 1 && st.X == 12 && st.Y == -8 && st.TargetLabel == "지목 상자 (12,-8)",
            "C2-M4 first valid build on take A activates approach immediately");

        // Immediately switched to store B (goalRev=2, routeSteps=-1) clears A and activates B on first build
        var pB = MakeChestProbe(true, -30, 40, -1);
        bool onB = AIDestApproachRules.BeginBuild(st, 2, "craft", in pB, 30f, out bool enteredB, out _, out _);
        C(onB && enteredB && st.Active && st.GoalRev == 2 && st.X == -30 && st.Y == 40 && st.TargetLabel == "지목 상자 (-30,40)",
            "C2-M4 immediate switch to store B activates B on its first valid build");

        // Still no route on next build -> stays active
        bool stayB = AIDestApproachRules.BeginBuild(st, 2, "craft", in pB, 29f, out bool enteredStay, out _, out _);
        C(stayB && !enteredStay && st.Active, "C2-A4 stays active while routeSteps < 0");

        // Handback occurs when routeSteps >= 0 (including 0)
        var pBRoute = MakeChestProbe(true, -30, 40, 6);
        bool handback = AIDestApproachRules.BeginBuild(st, 2, "craft", in pBRoute, 28f, out _, out bool handedBackB, out _);
        C(!handback && handedBackB && !st.Active && st.GoalRev == 2, "C2-A4 hands back to chest errand when routeSteps >= 0");

        var pZero = MakeChestProbe(true, 5, 5, 0);
        bool handbackZero = AIDestApproachRules.BeginBuild(st, 3, "craft", in pZero, 5f, out _, out _, out _);
        C(!handbackZero && !st.Active, "C2-A4 routeSteps == 0 hands back immediately without activating approach");

        // Ineligible (ByCode, confirmed empty/full, running InventorySkill) never activates and clears active latch
        var p4On = MakeChestProbe(true, 1, 2, -1);
        var p4Off = MakeChestProbe(false, 1, 2, -1);
        AIDestApproachRules.BeginBuild(st, 4, "craft", in p4On, 10f, out _, out _, out _);
        bool blockedIneligible = AIDestApproachRules.BeginBuild(st, 4, "craft", in p4Off, 10f, out _, out _, out _);
        C(!blockedIneligible && !st.Active, "C2-M8/A3 ineligible goal deactivates approach");
    }

    static void TestDestApproachWorkContractExhaustion()
    {
        var P = MoveRunParams.Default;
        var waitOnly = new List<MoveRow> { new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" } };

        // Partial build with nothing -> must NOT exhaust or replan
        var stPartial = new MoveRunState(1);
        var pPartial = stPartial.Decide(waitOnly, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, Partial = true,
            HasDest = true, DestX = 12f, DestY = -8f, DestLabel = "지목 상자 (12,-8)",
            Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);

        // Full build with nothing -> immediate exhaustion with WorkCause=Nothing
        var stFull = new MoveRunState(1);
        var pFull = stFull.Decide(waitOnly, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true, Partial = false,
            HasDest = true, DestX = 12f, DestY = -8f, DestLabel = "지목 상자 (12,-8)", DestJudged = true,
            Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);

        // Active walk row -> not exhausted, no replan
        var walkRows = new List<MoveRow>
        {
            new MoveRow { Kind = "explore", Key = "travel:area:1:2,0", ExKey = "exit:2,0", ExitMark = AIExploreJudge.ExitNew, Path = 4, X = 2, Y = 0, FX = 4, FY = 0, HasFrontier = true },
            new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" },
        };
        var stWalk = new MoveRunState(1);
        var pWalk = stWalk.Decide(walkRows, new MoveRunFacts
        {
            Step = GoalKind.Goto, WorkApproach = true,
            HasDest = true, DestX = 12f, DestY = -8f, DestLabel = "지목 상자 (12,-8)",
            Now = 10f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 50,
        }, P);

        C(!pPartial.Replan && pPartial.WorkCause == DestApproachCause.None
            && pFull.Replan && pFull.WorkCause == DestApproachCause.Nothing
            && !pWalk.Replan && pWalk.WorkCause == DestApproachCause.None,
            "C2-M4 WorkApproach contract: partial suppressed, full nothing exhausts immediately, active walk continues");
    }

    static void TestDestApproachFormatBlockReason()
    {
        string raw = "가기: 지목 상자 (12,-8)까지 아는 길 없음. 목적지 쪽 탐험 2번, 파기 1번 해 봄. 스크립트는 답을 기다리는 동안 서 있음.";
        string formatted = AIDestApproachRules.FormatBlockReason("지목 상자 접근", raw, "지목 상자 (12,-8)", 12, -8, "문 (5,-3)");
        C(formatted.StartsWith("지목 상자 접근:", StringComparison.Ordinal)
            && !formatted.Contains("가기:")
            && !formatted.Contains("답을 기다리는 동안")
            && formatted.Contains("지목 상자 (12,-8)까지 아는 길 없음")
            && formatted.EndsWith(" 갈 수 없는 곳: 문 (5,-3)", StringComparison.Ordinal),
            "C2-A2 FormatBlockReason strips waiting tail first, rewrites '가기:', and preserves blockedTargets: " + formatted);

        string empty = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "", "지목 상자 (7,-3)", 7, -3);
        string noSpace = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "가기:막힘", "지목 상자 (7,-3)", 7, -3);
        string spaced = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "  가기: 막힘  ", "지목 상자 (7,-3)", 7, -3);
        string already = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "지목 상자 접근: 이미 붙음", "지목 상자 (7,-3)", 7, -3);
        string tailed = AIDestApproachRules.FormatBlockReason("지목 상자 접근", "가기: 막힘. 스크립트는 답을 기다리는 동안 서 있음.", "지목 상자 (7,-3)", 7, -3);
        C(empty == "지목 상자 접근: 지목 상자 (7,-3)까지 갈 길을 찾지 못함"
            && noSpace == "지목 상자 접근:막힘"
            && spaced == "지목 상자 접근: 막힘"
            && already == "지목 상자 접근: 이미 붙음"
            && tailed == "지목 상자 접근: 막힘.",
            "C2-A2 FormatBlockReason 5-input UTF-8 byte parity");
    }

    static void TestDestApproachNoProgressAndWiring()
    {
        var stalled = new NoProgressVerdict { Stalled = true };
        stalled.Shapes.Add(new KeyValuePair<string, int>("dig:#,#", 8));
        C(!AINoProgress.MoveGoal(GoalKind.Take) && AINoProgress.MoveGoal(GoalKind.Take, destApproach: true)
            && !AINoProgress.DigOutWanted(stalled, GoalKind.Take) && AINoProgress.DigOutWanted(stalled, GoalKind.Take, destApproach: true),
            "C2-A5 AINoProgress treats active destination approach as a movement goal for DigOutWanted");

        string da = NoProgressTests.Src("AIBrain.DestApproach.cs");
        string ms = NoProgressTests.Src("AIBrain.MoveScript.cs");
        string cs = NoProgressTests.Src("AIBrain.CraftScript.cs");
        string br = NoProgressTests.Src("AIBrain.cs");
        string gl = NoProgressTests.Src("AIGoals.cs");
        string sr = NoProgressTests.Src("AIPlanner.StoreRoute.cs");
        C(da.Contains("!Goal.byCode") && da.Contains("IsRunningCraftWorkSkill()") && da.Contains("cur is InventorySkill")
            && da.Contains("AIInventoryMenu.ProbeStoreApproach(") && da.Contains("AIInventoryMenu.ProbeTakeApproach(")
            && da.Contains("AICraft.EvaluateCraftApproach(") && da.Contains("AISmelt.EvaluateSmeltApproach(")
            && da.Contains("AIPlaceGoal.EvaluatePlaceApproach(") && da.Contains("AICook.EvaluateCookApproach(")
            && ms.Contains("DispatchDestApproachBlocked(") && ms.Contains("f.WorkApproach = DestApproachOn;")
            && cs.Contains("internal static void CraftScriptBlockFromApproach(")
            && cs.Contains("run.ShortItem = Goal != null && Goal.item != ObjectID.None ? Goal.item.ToString() : \"\";")
            && br.Contains("DestApproachClear();") && gl.Contains("AIBrain.DestApproachClear();")
            && gl.Contains("&& !AIBrain.DestApproachOn")
            && gl.Contains("if (!string.IsNullOrEmpty(destination) && !string.Equals(named, destination, StringComparison.Ordinal)) Goal.byCode = true;")
            && sr.Contains("AIGoals.Goal.byCode = true;"),
            "dest approach wiring: ByCode guard (including host store shares), running work-skill guard, 6-area shared probes, CraftScript block handoff + ShortItem reset, Reset/ClearGoal reset, goal_observation guard");
    }

    public static void RunC3()
    {
        TestExactTileAndAutoStationRules();
        TestC3Wiring();
        TestStationNotMade();
    }

    static void TestExactTileAndAutoStationRules()
    {
        bool exact = AIPlaces.IsExactTile("tile", 1)
            && !AIPlaces.IsExactTile("tile", 2)
            && !AIPlaces.IsExactTile("tile", 0)
            && !AIPlaces.IsExactTile("base", 1)
            && !AIPlaces.IsExactTile("here", 1)
            && !AIPlaces.IsExactTile("rect", 1)
            && !AIPlaces.IsExactTile("plan", 1);
        var P = CraftScriptParams.Default;
        var fBagStation = new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "bh1", Hp = 100, MaxHp = 100, Hunger = 80, StationKnown = false, BagStation = true, StationNote = "막힌 때 IronSword을(를) 만드는 제작대를 보지도 기억하지도 않았음 — " + AIReportObs.RenderStationNeedsSpot("IronWorkbench") };
        var bBag = new CraftScriptState(1).Decide(new List<CraftRow>(), fBagStation, P);
        var fNoStation = new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "bh2", Hp = 100, MaxHp = 100, Hunger = 80, StationKnown = false, BagStation = false, StationNote = "막힌 때 IronSword을(를) 만드는 제작대를 보지도 기억하지도 않았음" };
        var bNone = new CraftScriptState(1).Decide(new List<CraftRow>(), fNoStation, P);
        bool bagMsg = bBag.Blocked && bBag.BlockedWhy.Contains("place로 자리를 정해야 함") && !bBag.BlockedWhy.Contains("가방에 놓을 제작대도 없었음")
            && bNone.Blocked && bNone.BlockedWhy.Contains("가방에 놓을 제작대도 없었음");
        C(exact && bagMsg, $"craft/place pure rules: IsExactTile={exact}, bag station not placed (BagStation) has no 'no bag station' tail={bagMsg}");
    }

    static void TestC3Wiring()
    {
        string place = NoProgressTests.Src("AIPlace.cs");
        string places = NoProgressTests.Src("AIPlaces.cs");
        string prep = NoProgressTests.Src("AIBrain.Prep.cs");
        string cs = NoProgressTests.Src("AIBrain.CraftScript.cs");
        string pl = NoProgressTests.Src("AIPlanner.cs");

        bool placeOk = place.Contains("public static AICandidate ExactTileCandidate(")
            && place.Contains("ForTile(server, player, item, tile, false, null, null, out Spot spot, out string note, out noStand)")
            && place.Contains("placeAt = true") && place.Contains("placeStand = spot.stand");
        bool placesOk = places.Contains("s.ExactTile = g.kind == GoalKind.Place && r != null && AIPlaces.IsExactTile(r.Kind, math.max(1, g.count));")
            && places.Contains("if (t.Ref.Kind == \"plan\" || t.ExactTile) return math.all(at == t.Center);")
            && places.Contains("if (AIPlaces.IsExactTile(r.Kind, placeCount))")
            && places.Contains("if (!AIVision.CanSee(me, (float2)(t.Center + new int2(fx, fy)))) allVisible = false;")
            && places.Contains("if (t.ExactTile)")
            && places.Contains("AIPlaceSpot.ExactTileCandidate(");
        bool prepOk = prep.Contains("bool pinnedWhere = currentItem && !string.IsNullOrEmpty(Goal.where);")
            && prep.Contains("S._craftExactWhy = exactWhy ?? \"\";")
            && prep.Contains("if (!hasWhere && pinnedWhere)")
            && prep.Contains("List<AICandidate> PlaceBagStation(ObjectID sid, List<CraftPrepMaterialFact> mats)")
            && prep.Contains("AIBasePlanPlace.Options(server, player, sid, \"놓기\", \"\", tg.forGoal, false, out string none)")
            && prep.Contains("S._craftBlockedStationNote = AIReportObs.RenderStationNeedsSpot(sid.ToString()); S._craftBlockedStationKind = sid;")
            && prep.Contains("AIPlaceSpot.AddUnique(craft, PlaceBagStation(ks.id,") && prep.Contains("AIPlaceSpot.AddUnique(craft, PlaceBagStation(bag,")
            && prep.Contains("&& !goalHasPinnedWhere");
        bool csOk = cs.Contains("if (!string.IsNullOrEmpty(Goal.where)) return null;")
            && cs.Contains("S._craftBlockedStationKind")
            && cs.Contains("S._craftExactWhy")
            && cs.Contains("S._craftBlockedStationNote");
        bool plOk = pl.Contains("string heldOut = string.IsNullOrEmpty(craftAt) ? AIBasePlanPlace.CraftHeld(server, player, cid) : null;");

        C(placeOk && placesOk && prepOk && csOk && plOk,
            $"C3 wiring: place={placeOk} places={placesOk} prep={prepOk} cs={csOk} pl={plOk}");
    }

    // no station is made for a craft; a bag station goes on the base design's slot; the bridge's words say the same
    static void TestStationNotMade()
    {
        string scripts = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var left = new List<string>();
        var stationFor = new System.Text.RegularExpressions.Regex(@"(?<![A-Za-z0-9_])StationFor\(");
        foreach (var file in System.IO.Directory.GetFiles(scripts, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string name = System.IO.Path.GetFileName(file), text = System.IO.File.ReadAllText(file);
            if (stationFor.IsMatch(text)) left.Add(name + ": StationFor(");
            foreach (var w in new[] { "AutoStationAllowed", "상위 제작대라 자동 놓기", "StationPlaceBlockedNote" }) if (text.Contains(w)) left.Add(name + ": " + w);
            if (text.Contains("PrefabRecipes(server, ObjectID.WoodenWorkBench)") && name != "AIBase.cs") left.Add(name + ": the wooden workbench's recipes");
        }
        C(left.Count == 0, "M4 no station made by the script (StationFor · AutoStationAllowed · upper-station words · wooden workbench recipes; AIBase's chest prep apart): " + string.Join(", ", left));

        string bridge = System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge");
        string brief = System.IO.File.ReadAllText(System.IO.Path.Combine(bridge, "brief.md")), select = System.IO.File.ReadAllText(System.IO.Path.Combine(bridge, "brief-select.md"));
        bool oldGone = !(brief + select).Contains("게임 쪽이 작업대를 만들어 놓고") && !(brief + select).Contains("자동 놓기 하지 않") && !(brief + select).Contains("게임 쪽이 만들어 놓고 진행")
            && !brief.Contains("새 제작대 준비") && !brief.Contains("상위 제작대 place 필요");
        bool newSaid = brief.Contains("게임 쪽은 제작대·도구를 대신 만들지 않음")
            && brief.Contains("가방 제작대는 기지 설계 있으면 설계 자리에 자동 배치(기지 밖이면 기지로 이동하므로 현장에 놓으려면 place; 설계 없으면 place 필수).")
            && brief.Contains("가방 제작대(기지 설계 자리에 배치, 기지 밖이면 기지로 이동; 설계 없으면 place 필수).")
            && select.Contains("(미대신제작 — 없으면 막힘+제작 사슬; 가방 제작대는 기지 설계 자리에 게임 쪽이 자동 배치, 설계 없으면 place)");
        C(oldGone && newSaid, $"M4 the bridge's words: the old sentences gone ({oldGone}), the three new ones say the bag station rule (base design slot, outside → at the base or place here, no design → place) ({newSaid})");
    }

    public static void RunC4()
    {
        TestC4FailureReasonPropagation();
        TestC4CookAndFarmEmptyRules();
        TestC4Wiring();
    }

    static void TestC4FailureReasonPropagation()
    {
        var P = CraftScriptParams.Default;

        // 1) Craft failure reason preserved both while excluded and after the row disappears, with no internal key or remaining seconds
        var craftRow = new List<CraftRow> { new CraftRow { Kind = "dig", Key = "dig:-82,34", ExKey = "dig:-82,34", Role = CraftRole.StationWalk } };
        var stCraft = new CraftScriptState(1);
        var fc = new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "c1", Hp = 100, MaxHp = 100, Hunger = 80 };
        stCraft.Decide(craftRow, fc, P);
        stCraft.NoteEnd(stCraft.CommitRunKey, 1, "파들어가기 길 없음", false, 1f, P);
        fc.Now = 2f;
        var cb1 = stCraft.Decide(craftRow, fc, P);
        var cb2 = stCraft.Decide(new List<CraftRow>(), fc, P);
        C(cb1.Blocked && cb1.BlockedWhy.Contains("파들어가기 길 없음") && !cb1.BlockedWhy.Contains("dig:") && !cb1.BlockedWhy.Contains("초")
            && cb2.Blocked && cb2.BlockedWhy.Contains("파들어가기 길 없음") && !cb2.BlockedWhy.Contains("dig:"),
            "C4-F9/A13 craft failure reason propagated even when failed row disappears, without internal keys or remaining seconds");

        // 2) Place: PlaceWhy takes priority; fallback to LeftOutReason
        var stPlace = new CraftScriptState(1);
        var fp = new CraftFacts { Step = GoalKind.Place, Now = 0f, StepKey = "p1", Hp = 100, MaxHp = 100, Hunger = 80, PlaceWhy = "Torch 놓을 칸 (10,5)에 이미 벽이 있음" };
        var pb1 = stPlace.Decide(new List<CraftRow>(), fp, P);
        var placeRow = new List<CraftRow> { new CraftRow { Kind = "place", Key = "place:Torch@10,5", ExKey = "place:Torch@10,5", Role = CraftRole.PlaceTile } };
        var stPlace2 = new CraftScriptState(1);
        var fp2 = new CraftFacts { Step = GoalKind.Place, Now = 0f, StepKey = "p2", Hp = 100, MaxHp = 100, Hunger = 80 };
        stPlace2.Decide(placeRow, fp2, P);
        stPlace2.NoteEnd(stPlace2.CommitRunKey, 1, "게임이 놓기를 거절함", true, 1f, P);
        fp2.Now = 2f;
        var pb2 = stPlace2.Decide(placeRow, fp2, P);
        C(pb1.Blocked && pb1.BlockedWhy == "놓을 칸 후보 없음 — Torch 놓을 칸 (10,5)에 이미 벽이 있음"
            && pb2.Blocked && pb2.BlockedWhy == "놓을 칸 후보 없음 — 게임이 놓기를 거절함" && !pb2.BlockedWhy.Contains("place:"),
            "C4-F9 place propagates PlaceWhy and LeftOutReason cleanly");

        // 3) Smelt put: SmeltWhy first, else LeftOutReason, else base wording
        var smeltRow = new List<CraftRow> { new CraftRow { Kind = "smelt", Key = "smelt:put:1", ExKey = "smelt:put:1", Role = CraftRole.SmeltPut } };
        var stSmelt = new CraftScriptState(1);
        var fs = new CraftFacts { Step = GoalKind.Smelt, Mode = "put", Now = 0f, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80 };
        stSmelt.Decide(smeltRow, fs, P);
        stSmelt.NoteEnd(stSmelt.CommitRunKey, 1, "시설이 멀어짐", false, 1f, P);
        fs.Now = 2f;
        var sb1 = stSmelt.Decide(new List<CraftRow>(), fs, P);
        fs.SmeltWhy = "재료 CopperOre 부족";
        var sb2 = stSmelt.Decide(new List<CraftRow>(), fs, P);
        C(sb1.Blocked && sb1.BlockedWhy == "넣기 후보 없음: 시설이 멀어짐"
            && sb2.Blocked && sb2.BlockedWhy == "넣기 후보 없음: 재료 CopperOre 부족",
            "C4-F10 smelt put propagates SmeltWhy and LeftOutReason");

        // 4) Equip / Hold / Drop attach LeftOutReason cleanly
        var directRow = new List<CraftRow> { new CraftRow { Kind = "inventory", Key = "inventory:equip:3", ExKey = "inventory:equip:3", Role = CraftRole.Direct } };
        var stEq = new CraftScriptState(1);
        var fe = new CraftFacts { Step = GoalKind.Equip, Now = 0f, StepKey = "e1", Hp = 100, MaxHp = 100, Hunger = 80 };
        stEq.Decide(directRow, fe, P);
        stEq.NoteEnd(stEq.CommitRunKey, 1, "장비 슬롯 교체 실패", false, 1f, P);
        fe.Now = 2f;
        var eb = stEq.Decide(new List<CraftRow>(), fe, P);
        C(eb.Blocked && eb.BlockedWhy == "착용·들기 바로 줄 없음 — 장비 슬롯 교체 실패" && !eb.BlockedWhy.Contains("inventory:"),
            "C4-F11 equip/hold propagates failure reason without internal key");
    }

    static void TestC4CookAndFarmEmptyRules()
    {
        var P = CraftScriptParams.Default;

        // CookWalk stall wording separated from CookTake / CookPut (A14)
        var walkRows = new List<CraftRow> { new CraftRow { Kind = "dig", Key = "dig:10,20", ExKey = "dig:10,20", Role = CraftRole.CookWalk } };
        var stCook = new CraftScriptState(1);
        var fk = new CraftFacts { Step = GoalKind.Cook, Mode = "", Now = 0f, StepKey = "k1", Hp = 100, MaxHp = 100, Hunger = 80 };
        CraftPick kb = null;
        for (float t = 0f; t <= P.CookClockSeconds + 10f; t += 5f)
        {
            fk.Now = t;
            kb = stCook.Decide(walkRows, fk, P);
            if (kb.Blocked) break;
        }
        C(kb != null && kb.Blocked && kb.BlockedWhy.StartsWith("솥으로 걷기가 ") && kb.BlockedWhy.Contains("진척 없음"),
            "C4-A14 CookWalk stall wording says '솥으로 걷기가': " + (kb?.BlockedWhy ?? "<null>"));

        // Cook with named where does not auto-place bag pot before walking to designated pot (A15)
        var cookRows = new List<CraftRow>
        {
            new CraftRow { Kind = "place", Key = "place:CookingPot@1,1", ExKey = "place:CookingPot@1,1", Role = CraftRole.PlaceStation, Score = 10f },
            new CraftRow { Kind = "dig", Key = "dig:50,50", ExKey = "dig:50,50", Role = CraftRole.CookWalk },
        };
        var fNamed = new CraftFacts { Step = GoalKind.Cook, Mode = "", CookNamedWhere = true, Now = 0f, StepKey = "k2", Hp = 100, MaxHp = 100, Hunger = 80 };
        var pickNamed = new CraftScriptState(1).Decide(cookRows, fNamed, P);
        var fUnnamed = new CraftFacts { Step = GoalKind.Cook, Mode = "", CookNamedWhere = false, Now = 0f, StepKey = "k3", Hp = 100, MaxHp = 100, Hunger = 80 };
        var pickUnnamed = new CraftScriptState(1).Decide(cookRows, fUnnamed, P);
        C(pickNamed.Index == 1 && pickNamed.Rule == "C9-솥으로" && pickUnnamed.Index == 0 && pickUnnamed.Rule == "C9-솥놓기",
            "named cook pot walks to designated pot instead of auto-placing bag pot");
    }

    static void TestC4Wiring()
    {
        string maint = NoProgressTests.Src("AIMaintenance.cs");
        string maintSalvage = NoProgressTests.Src("AIMaintenance.Salvage.cs");
        string farm = NoProgressTests.Src("AIFarm.cs");
        string farmMem = NoProgressTests.Src("AIFarm.Memory.cs");
        string farmScript = NoProgressTests.Src("AIBrain.FarmScript.cs");
        string cook = NoProgressTests.Src("AICook.cs");

        bool maintOk = maint.Contains("out int2 stand, out string routeWhy);")
            && maint.Contains("if (route == null) { s.LastResult = $\"{chosen.Where}로 가는 길 없음({routeWhy})\"; return null; }")
            && maintSalvage.Contains("out int2 stand, out string routeWhy);")
            && maintSalvage.Contains("if (route == null) { s.LastResult = $\"{chosen.Where}로 가는 길 없음({routeWhy})\"; return null; }");
        bool farmOk = farmScript.Contains("var unseenHoe = AIFarm.DesignatedHoeUnseenForScript(o.pos, curKey, request, out bool alreadyWalk);")
            && farmScript.Contains("LoadDesignatedHoeWalks(server, player, o.pos, unseenHoe, curKey, ref searchBudget, box, IsExcl, AddCand);")
            && farm.Contains("bool hoeAway = DesignatedHoeEmpty(request, out string hoeAwayWhy);")
            && !farmMem.Contains("static bool DesignatedHoeWalk(") && !farm.Contains("DesignatedHoeWalk(w, p,")
            && farmMem.Contains("internal static List<int2> DesignatedHoeUnseenForScript(")
            && farmMem.Contains("box.HoeWalked.Add(tile);")
            && farmMem.Contains("if (box != null && (box.HoeWalked.Contains(t) || box.HoeNoRoute.Contains(t))) continue;")
            && farmMem.Contains("static bool DesignatedHoeEmpty(")
            && !farmMem.Contains("HoeFailTile");
        bool cookOk = cook.Contains("bool namedAny = where != \"\" && mode == \"\";")
            && cook.Contains("KnownPotsInView(w, p, selection.Where)")
            && cook.Contains("if (string.IsNullOrEmpty(selection.Where) && !KnowsAnyPot()) result.AddRange(PlaceCandidates(w, p, o));");

        C(maintOk && farmOk && cookOk, $"life wiring: maint={maintOk} farm={farmOk} cook={cookOk}");
    }
}
