// Unit tests for Unity-free base hub policy store, monotonic rev sync, auto-release,
// personal expedition skip exceptions, Mode 2 yield/client spot rules, protocol, and world_facts.hub JSON.
using System;
using System.Collections.Generic;

public static class HubPolicyTests
{
    private static void Check(bool ok, string what) => Program.Check(ok, "HUB-POLICY " + what);

    public static void Run()
    {
        StoreRoundTripAndGuards();
        BridgeApplyMonotonicAndKeepSkip();
        AutoReleaseStampAndLatch();
        ShouldSkipPersonalExceptions();
        DropsThatComeIn();
        Mode2YieldAndClientSpotRules();
        ProtocolAndWorldFactsJson();
    }

    private static void StoreRoundTripAndGuards()
    {
        var emptyRes = HubPolicyStore.LoadPolicy("", out var emptyState);
        Check(emptyRes == HubPolicyLoadResult.None && emptyState.Rev == 0 && !emptyState.InitialHubOn,
            "HP01 empty/missing hub-policy.json loads as rev=0 with InitialHubOn=false");

        var st = new HubPolicyState();
        bool applied = st.ApplyBridge(3, new[]
        {
            new HubSkipRule { Item = "DirtBlock", ResumeBelow = 300 },
            new HubSkipRule { Item = "CopperOre", ResumeBelow = 80 },
            new HubSkipRule { Item = "CavelingHood", ResumeBelow = 2 },
        }, keepSkip: false);
        st.Released.Add("CopperOre");

        string json = HubPolicyStore.WriteJson(st);
        var loadRes = HubPolicyStore.LoadPolicy(json, out var loaded);
        Check(applied
            && loadRes == HubPolicyLoadResult.Ok
            && loaded.Rev == 3
            && loaded.InitialHubOn
            && loaded.SkipOrder.Count == 3
            && loaded.Skip["DirtBlock"].ResumeBelow == 300
            && loaded.Skip["CavelingHood"].ResumeBelow == 2
            && loaded.Released.Contains("CopperOre")
            && loaded.IsSkippedItem(true, "DirtBlock")
            && !loaded.IsSkippedItem(true, "CopperOre")
            && !loaded.IsSkippedItem(false, "DirtBlock"),
            "HP02 v1 round-trip preserves rev, skip rules, released latch, and rev>0 InitialHubOn");

        var zeroJson = HubPolicyStore.WriteJson(new HubPolicyState());
        var zeroRes = HubPolicyStore.LoadPolicy(zeroJson, out var zeroLoaded);
        Check(zeroRes == HubPolicyLoadResult.Ok && zeroLoaded.Rev == 0 && !zeroLoaded.InitialHubOn && !zeroLoaded.HasActiveSkip(true),
            "HP03 rev=0 file loads with InitialHubOn=false and no active skip");

        var corrupt1 = HubPolicyStore.LoadPolicy("{bad json", out _);
        var corrupt2 = HubPolicyStore.LoadPolicy("{\"v\":0,\"rev\":1}", out _);
        var corrupt3 = HubPolicyStore.LoadPolicy("{\"v\":1,\"rev\":-1}", out _);
        var corrupt4 = HubPolicyStore.LoadPolicy("{\"v\":1,\"rev\":1,\"skip\":\"not-array\"}", out _);
        var future = HubPolicyStore.LoadPolicy("{\"v\":2,\"rev\":5,\"skip\":[]}", out var futureState);
        Check(corrupt1 == HubPolicyLoadResult.Corrupt
            && corrupt2 == HubPolicyLoadResult.Corrupt
            && corrupt3 == HubPolicyLoadResult.Corrupt
            && corrupt4 == HubPolicyLoadResult.Corrupt
            && future == HubPolicyLoadResult.FutureVersion
            && futureState.Rev == 0,
            "HP04 corrupt inputs and future schema versions are safely rejected");
    }

    private static void BridgeApplyMonotonicAndKeepSkip()
    {
        var st = new HubPolicyState();
        bool r1 = st.ApplyBridge(2, new[]
        {
            new HubSkipRule { Item = "DirtBlock", ResumeBelow = 250 },
            new HubSkipRule { Item = "CopperOre", ResumeBelow = 60 },
        }, keepSkip: false);
        st.Released.Add("CopperOre");

        bool dup = st.ApplyBridge(2, new[] { new HubSkipRule { Item = "StoneBlock", ResumeBelow = 100 } }, keepSkip: false);
        bool older = st.ApplyBridge(1, new[] { new HubSkipRule { Item = "StoneBlock", ResumeBelow = 100 } }, keepSkip: false);
        Check(r1 && !dup && !older && st.Rev == 2 && st.Skip.ContainsKey("DirtBlock") && st.Released.Contains("CopperOre"),
            "HP05 ApplyBridge enforces monotonic rev > state.Rev idempotency");

        // keep_skip: true without resending rules preserves existing Skip and Released
        bool keepNoArray = st.ApplyBridge(3, null, keepSkip: true);
        Check(keepNoArray && st.Rev == 3 && st.Skip.Count == 2 && st.Released.Contains("CopperOre") && !st.IsSkippedItem(true, "CopperOre"),
            "HP06 keep_skip=true with omitted skip array preserves existing rules and in-flight released latch");

        // keep_skip: true with full skip array echoed by bridge also preserves existing Released intersection
        bool keepWithArray = st.ApplyBridge(4, new[]
        {
            new HubSkipRule { Item = "DirtBlock", ResumeBelow = 250 },
            new HubSkipRule { Item = "CopperOre", ResumeBelow = 60 },
        }, keepSkip: true);
        Check(keepWithArray && st.Rev == 4 && st.Released.Contains("CopperOre") && st.IsSkippedItem(true, "DirtBlock"),
            "HP07 keep_skip=true with echoed skip array preserves in-flight released intersection");

        // keep_skip: false resets Released
        bool replace = st.ApplyBridge(5, new[]
        {
            new HubSkipRule { Item = "DirtBlock", ResumeBelow = 400 },
            new HubSkipRule { Item = "CopperOre", ResumeBelow = 60 },
        }, keepSkip: false);
        Check(replace && st.Rev == 5 && st.Released.Count == 0 && st.IsSkippedItem(true, "CopperOre") && st.Skip["DirtBlock"].ResumeBelow == 400,
            "HP08 keep_skip=false replaces skip rules and clears released latches");

        bool clearAll = st.ApplyBridge(6, new HubSkipRule[0], keepSkip: false);
        Check(clearAll && st.Rev == 6 && st.Skip.Count == 0 && !st.HasActiveSkip(true),
            "HP09 explicit empty skip array clears all active skips");
    }

    private static void AutoReleaseStampAndLatch()
    {
        var s0 = new HubAutoReleaseStamp { HubOn = true, StockVer = 10, PolicyRev = 2, UnopenedMainCount = 0, OpenedMainCount = 2, NoWayStamp = 7 };
        bool firstMustRun = !AIHubPolicy.CanSkipAutoReleaseTick(in s0, in s0, hasLast: false);
        bool exactSameSkips = AIHubPolicy.CanSkipAutoReleaseTick(in s0, in s0, hasLast: true);

        var stockChanged = s0; stockChanged.StockVer = 11;
        var revChanged = s0; revChanged.PolicyRev = 3;
        var unopenedChanged = s0; unopenedChanged.UnopenedMainCount = 1;
        var openedChanged = s0; openedChanged.OpenedMainCount = 3;
        var hubOnChanged = s0; hubOnChanged.HubOn = false;
        var noWayChanged = s0; noWayChanged.NoWayStamp = 8;

        Check(firstMustRun
            && exactSameSkips
            && !AIHubPolicy.CanSkipAutoReleaseTick(in stockChanged, in s0, hasLast: true)
            && !AIHubPolicy.CanSkipAutoReleaseTick(in revChanged, in s0, hasLast: true)
            && !AIHubPolicy.CanSkipAutoReleaseTick(in unopenedChanged, in s0, hasLast: true)
            && !AIHubPolicy.CanSkipAutoReleaseTick(in openedChanged, in s0, hasLast: true)
            && !AIHubPolicy.CanSkipAutoReleaseTick(in hubOnChanged, in s0, hasLast: true)
            && !AIHubPolicy.CanSkipAutoReleaseTick(in noWayChanged, in s0, hasLast: true),
            "HP10 CanSkipAutoReleaseTick skips only when all stamp fields match (stock Ver-only change triggers evaluation)");

        var zeroChestsBase = new BaseStockBase { Id = "base", ReadMs = 1000, Rows = 0, OldRows = 0, NoneFound = false };
        var oneChestBase = new BaseStockBase { Id = "base", ReadMs = 1000, Rows = 1, OldRows = 0, NoneFound = false };
        var unreadBase = new BaseStockBase { Id = "base", ReadMs = 0, Rows = 1, OldRows = 0, NoneFound = false };
        var oldRowsBase = new BaseStockBase { Id = "base", ReadMs = 1000, Rows = 1, OldRows = 1, NoneFound = false };
        var noneFoundBase = new BaseStockBase { Id = "base", ReadMs = 1000, Rows = 1, OldRows = 0, NoneFound = true };
        Check(!AIHubPolicy.IsStockReady(true, zeroChestsBase, 0, 0)
            && !AIHubPolicy.IsStockReady(true, zeroChestsBase, 0)
            && AIHubPolicy.IsStockReady(true, oneChestBase, 0, 1)
            && !AIHubPolicy.IsStockReady(true, oneChestBase, 0, 0)
            && !AIHubPolicy.IsStockReady(true, oneChestBase, 1, 1)
            && !AIHubPolicy.IsStockReady(false, oneChestBase, 0, 1)
            && !AIHubPolicy.IsStockReady(true, unreadBase, 0, 1)
            && !AIHubPolicy.IsStockReady(true, oldRowsBase, 0, 1)
            && !AIHubPolicy.IsStockReady(true, noneFoundBase, 0, 1),
            "HP10b IsStockReady requires basesLoaded, Read, !NoneFound, Rows > 0 (at least 1 opened main chest), OldRows == 0, and unopenedMainCount == 0");

        var st = new HubPolicyState();
        st.ApplyBridge(2, new[]
        {
            new HubSkipRule { Item = "DirtBlock", ResumeBelow = 300 },
            new HubSkipRule { Item = "CopperOre", ResumeBelow = 80 },
        }, keepSkip: false);

        var emptyStock = new Dictionary<string, int>(StringComparer.Ordinal);
        bool unreadyNoRelease = AIHubPolicy.EvaluateAutoRelease(st, hubOn: true, stockReady: false, emptyStock);
        Check(!unreadyNoRelease && st.Released.Count == 0,
            "HP11 !stockReady prevents false auto-release when main chests are unread or unopened");

        var stock1 = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["DirtBlock"] = 300,
            ["CopperOre"] = 79,
        };
        var newly = new List<(string Item, int Current, int ResumeBelow)>();
        bool fired1 = AIHubPolicy.EvaluateAutoRelease(st, hubOn: true, stockReady: true, stock1, newly);
        bool firedAgain = AIHubPolicy.EvaluateAutoRelease(st, hubOn: true, stockReady: true, stock1, newly);
        Check(fired1
            && !firedAgain
            && newly.Count == 1
            && newly[0].Item == "CopperOre"
            && newly[0].Current == 79
            && newly[0].ResumeBelow == 80
            && st.Released.Contains("CopperOre")
            && !st.Released.Contains("DirtBlock"),
            "HP12 stock < resume_below latches release once while stock == resume_below remains skipped");
    }

    private static HubSkipCheckInput BaseSkipInput() => new HubSkipCheckInput
    {
        ValidContext = true,
        IsActiveSkip = true,
        ItemName = "DirtBlock",
        DropX = 120f,
        DropZ = -40f,
    };

    // the wait for a broken wall's drops ends at once when none of those seen can come in (12-27 play: 3 s at every wall with the bag full)
    private static void DropsThatComeIn()
    {
        bool None(out bool skipped, out bool other, params (bool skip, bool room)[] seen) => AIHubPolicy.NoDropComesIn(seen, d => d.skip, d => d.room, out skipped, out other);
        Check(None(out bool s1, out bool o1, (false, false), (false, false)) && !s1 && o1
            && None(out bool s2, out bool o2, (true, true), (false, false)) && s2 && o2
            && None(out bool s3, out bool o3, (true, true)) && s3 && !o3,
            "HP-drops each drop seen is left by the policy or has no room in the bag: nothing to wait for");
        Check(!None(out _, out _, (false, false), (false, true)) && !None(out _, out _, (true, false), (false, true)) && !None(out bool s4, out bool o4) && !s4 && !o4,
            "HP-drops one that has room, or no drop seen yet: waited for as before");
        // the room is counted in units: a stack at its limit takes none, one of another variation is not its stack
        AIRootFast.Slot Stack(int id, int amount) => new AIRootFast.Slot { Id = id, Amount = amount };
        bool NoneOf(int variation, params AIRootFast.Slot[] bag) => AIHubPolicy.NoDropComesIn(new[] { (id: 7, variation) }, d => false,
            d => AIRootFast.UnitsRoom(AIRootFast.RoomUnits(bag, d.id, d.variation, true), () => true), out _, out _);
        Check(NoneOf(0, Stack(7, AIRootFast.Stack), Stack(8, 1)) && !NoneOf(0, Stack(7, AIRootFast.Stack - 1), Stack(8, 1)) && NoneOf(1, Stack(7, 5))
            && BagTidyTests.Src("AIHubPolicyGame.cs").Contains("AIRootFast.UnitsRoom(RootPull.RoomUnits(server, player, d.id, d.variation)"),
            "HP-drops a full bag whose stack of the drop is at 9999: nothing to wait for; one unit left: waited for");
    }

    private static void ShouldSkipPersonalExceptions()
    {
        var baseIn = BaseSkipInput();
        Check(AIHubPolicy.ShouldSkipPure(in baseIn),
            "HP13 active skip outside main base with no personal exception suppresses item");

        var inMainAgent = BaseSkipInput(); inMainAgent.AgentInMainBase = true;
        var inMainDrop = BaseSkipInput(); inMainDrop.DropInMainBase = true;
        var giveDrop = BaseSkipInput(); giveDrop.IsActiveGiveToMe = true;
        var ownGraveOrig = BaseSkipInput(); ownGraveOrig.IsOwnGraveOriginDrop = true;
        var notSkipped = BaseSkipInput(); notSkipped.IsActiveSkip = false;
        Check(!AIHubPolicy.ShouldSkipPure(in inMainAgent)
            && !AIHubPolicy.ShouldSkipPure(in inMainDrop)
            && !AIHubPolicy.ShouldSkipPure(in giveDrop)
            && !AIHubPolicy.ShouldSkipPure(in ownGraveOrig)
            && !AIHubPolicy.ShouldSkipPure(in notSkipped),
            "HP14 main base, active give, own grave origin, and non-skipped items are never suppressed");

        // Pickup goal: item match or <= 3.5 tiles allowed; unrelated item > 3.5 tiles away suppressed
        bool tileParsed = AIHubPolicy.ParseGoalTile("tile:100,-40", out int pgx, out int pgy);
        var pickupNear = BaseSkipInput();
        pickupNear.HasRealGoal = true; pickupNear.GoalKind = GoalKind.Pickup;
        pickupNear.GoalHasTile = tileParsed; pickupNear.GoalX = pgx; pickupNear.GoalY = pgy;
        pickupNear.DropX = 103.4f; pickupNear.DropZ = -40f;

        var pickupFarOther = pickupNear;
        pickupFarOther.DropX = 103.6f;

        var pickupNamedFar = pickupFarOther;
        pickupNamedFar.GoalItem = "DirtBlock";

        Check(tileParsed
            && !AIHubPolicy.ShouldSkipPure(in pickupNear)
            && AIHubPolicy.ShouldSkipPure(in pickupFarOther)
            && !AIHubPolicy.ShouldSkipPure(in pickupNamedFar),
            "HP15 GoalKind.Pickup allows named item or drops within 3.5 tiles, but suppresses unrelated drops en route");

        // Grave goal and TrackedGraves within 3.0 tiles
        var graveNear = BaseSkipInput();
        graveNear.HasRealGoal = true; graveNear.GoalKind = GoalKind.Grave;
        graveNear.GoalHasTile = true; graveNear.GoalX = 120; graveNear.GoalY = -40;
        graveNear.DropX = 122.9f; graveNear.DropZ = -40f;

        var graveFar = graveNear;
        graveFar.DropX = 123.2f;

        var loss = new DownLoss { GraveFound = true, GraveX = 120, GraveZ = -40 };
        loss.Items["DirtBlock"] = 15;
        bool trackedHit = AIHubPolicy.TrackedGraveDropProtected(loss, "DirtBlock", 121.5f, -41f);
        bool trackedOtherItem = AIHubPolicy.TrackedGraveDropProtected(loss, "StoneBlock", 121.5f, -41f);
        bool trackedFar = AIHubPolicy.TrackedGraveDropProtected(loss, "DirtBlock", 125f, -40f);
        loss.Gone = true;
        bool trackedGoneNoGround = AIHubPolicy.TrackedGraveDropProtected(loss, "DirtBlock", 121.5f, -41f);
        AIDownLossRules.NoteOpened(loss, new Dictionary<string, int>(), new Dictionary<string, int> { ["DirtBlock"] = 5 }, "tile:120,-40", AIGraveRules.BagFullWhy);
        bool trackedGroundLeft = AIHubPolicy.TrackedGraveDropProtected(loss, "DirtBlock", 121.5f, -41f);

        Check(!AIHubPolicy.ShouldSkipPure(in graveNear)
            && AIHubPolicy.ShouldSkipPure(in graveFar)
            && trackedHit
            && !trackedOtherItem
            && !trackedFar
            && !trackedGoneNoGround
            && trackedGroundLeft,
            "HP16 grave goal and TrackedGraves protect own lost items within 3 tiles including full-bag ground leftovers");

        // KeepsSteps including HeldStep (not just HeldRest)
        var plan = new AIPlanQueue();
        plan.Set("llm:claude#5", new List<PlanStep>
        {
            new PlanStep("gather", "Wood", 10),
            new PlanStep("craft", "DirtBlock", 20),
            new PlanStep("cook", "Mushroom", 1, second: "HeartBerry"),
        });
        plan.Advance(); // index 1 (DirtBlock)
        var heldRes = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "craft DirtBlock 20", Source = "llm:claude#5", DoneN = -1, GroundCut = -1, HeldCut = -1 });
        plan.Hold(heldRes, 50f);

        bool doneStepProtected = AIHubPolicy.KeepsPlanUsesItem(plan, "Wood");
        bool heldStepProtected = AIHubPolicy.KeepsPlanUsesItem(plan, "DirtBlock");
        bool heldRestSecondProtected = AIHubPolicy.KeepsPlanUsesItem(plan, "HeartBerry");

        var heldPlanIn = BaseSkipInput();
        heldPlanIn.IsInKeepsPlan = heldStepProtected;

        Check(!doneStepProtected && heldStepProtected && heldRestSecondProtected && !AIHubPolicy.ShouldSkipPure(in heldPlanIn),
            "HP17 KeepsPlanUsesItem protects current HeldStep and remaining Second items while excluding finished steps");

        // WantedNow, AIBase.Missing, goal direct, extra, limit, followed order, lock, gear_sets, hunger food
        var wantedIn = BaseSkipInput(); wantedIn.IsWantedNow = true;
        var missingIn = BaseSkipInput(); missingIn.IsBaseMissing = true;
        var goalDirect = BaseSkipInput(); goalDirect.HasRealGoal = true; goalDirect.GoalKind = GoalKind.Craft; goalDirect.GoalItem = "DirtBlock";
        var goalSecond = BaseSkipInput(); goalSecond.HasRealGoal = true; goalSecond.GoalKind = GoalKind.Cook; goalSecond.GoalSecond = "DirtBlock";
        var extraIn = BaseSkipInput(); extraIn.IsUnfilledExtraGoal = true;
        var limitIn = BaseSkipInput(); limitIn.IsUnderActiveLimit = true;
        var orderIn = BaseSkipInput(); orderIn.IsFollowedHostOrderItem = true;
        var lockIn = BaseSkipInput(); lockIn.IsBagLocked = true;
        var gearIn = BaseSkipInput(); gearIn.AgentNeedsGearSetItem = true;
        var hungryFood = BaseSkipInput(); hungryFood.NeedsHungerFoodNow = true; hungryFood.IsEdibleHungerFood = true;
        var hungryNonFood = BaseSkipInput(); hungryNonFood.NeedsHungerFoodNow = true; hungryNonFood.IsEdibleHungerFood = false;

        Check(!AIHubPolicy.ShouldSkipPure(in wantedIn)
            && !AIHubPolicy.ShouldSkipPure(in missingIn)
            && !AIHubPolicy.ShouldSkipPure(in goalDirect)
            && !AIHubPolicy.ShouldSkipPure(in goalSecond)
            && !AIHubPolicy.ShouldSkipPure(in extraIn)
            && !AIHubPolicy.ShouldSkipPure(in limitIn)
            && !AIHubPolicy.ShouldSkipPure(in orderIn)
            && !AIHubPolicy.ShouldSkipPure(in lockIn)
            && !AIHubPolicy.ShouldSkipPure(in gearIn)
            && !AIHubPolicy.ShouldSkipPure(in hungryFood)
            && AIHubPolicy.ShouldSkipPure(in hungryNonFood),
            "HP18 _wantedNow, AIBase.Missing, direct goal, extra, limit, followed order, lock, gear_sets, and hunger food exceptions work");

        var extras = new List<ExtraGoalView>
        {
            new ExtraGoalView { Item = "DirtBlock", Filled = true },
            new ExtraGoalView { Item = "StoneBlock", Filled = false },
        };
        var limits = new List<ExpeditionLimit>
        {
            new ExpeditionLimit { Item = "DirtBlock", Acquired = 10, Maximum = 10 },
            new ExpeditionLimit { Item = "StoneBlock", Acquired = 9, Maximum = 10 },
        };
        var orders = new AIHostOrders();
        orders.Add(new HostOrder { Id = 1, Text = "흙", State = "미룸", Goal = new OrderGoal { Do = "gather", Item = "DirtBlock", Count = 10 } }, null);
        orders.Add(new HostOrder { Id = 2, Text = "돌", State = "따름", Goal = new OrderGoal { Do = "gather", Item = "StoneBlock", Count = 10 } }, null);
        Check(!AIHubPolicy.HasUnfilledExtraGoal(extras, "DirtBlock")
            && AIHubPolicy.HasUnfilledExtraGoal(extras, "StoneBlock")
            && !AIHubPolicy.IsUnderActiveLimit(limits, "DirtBlock")
            && AIHubPolicy.IsUnderActiveLimit(limits, "StoneBlock")
            && !AIHubPolicy.HasFollowedHostOrderItem(orders, "DirtBlock")
            && AIHubPolicy.HasFollowedHostOrderItem(orders, "StoneBlock"),
            "HP18b pure collection helpers feed ShouldSkipPure as single exception decision owner");
    }

    private static void Mode2YieldAndClientSpotRules()
    {
        // Host/non-suppressed teammate at distSq=1.8 (inside 1.96 radius), AI closer at distSq=0.4:
        // Mode 2 non-DigFill yields completely; Mode 1 and DigFill do not yield when AI is closer.
        bool mode2YieldsWhenHostFurtherInRadius = FacilityPickupRules.ShouldYieldToNonSuppressedRule(
            SuppressMode.ExpeditionSkip, isDigFill: false, otherDistSq: 1.8f, bestAiDistSq: 0.4f, otherOrigDistSq: 1.96f);
        bool mode2NoYieldOutsideHostRadius = !FacilityPickupRules.ShouldYieldToNonSuppressedRule(
            SuppressMode.ExpeditionSkip, isDigFill: false, otherDistSq: 2.1f, bestAiDistSq: 0.4f, otherOrigDistSq: 1.96f);
        bool mode2DigFillKeepsCloserAi = !FacilityPickupRules.ShouldYieldToNonSuppressedRule(
            SuppressMode.ExpeditionSkip, isDigFill: true, otherDistSq: 1.8f, bestAiDistSq: 0.4f, otherOrigDistSq: 1.96f);
        bool mode1KeepsCloserAi = !FacilityPickupRules.ShouldYieldToNonSuppressedRule(
            SuppressMode.FacilityRecovery, isDigFill: false, otherDistSq: 1.8f, bestAiDistSq: 0.4f, otherOrigDistSq: 1.96f);
        bool mode1YieldsWhenHostCloser = FacilityPickupRules.ShouldYieldToNonSuppressedRule(
            SuppressMode.FacilityRecovery, isDigFill: false, otherDistSq: 0.3f, bestAiDistSq: 0.9f, otherOrigDistSq: 1.96f);

        Check(mode2YieldsWhenHostFurtherInRadius
            && mode2NoYieldOutsideHostRadius
            && mode2DigFillKeepsCloserAi
            && mode1KeepsCloserAi
            && mode1YieldsWhenHostCloser,
            "HP19 Mode 2 non-DigFill yields unconditionally to any non-suppressed player within pickup radius");

        bool spotHit = FacilityPickupRules.IsWithinClientAllowedSpot(10.4f, -5.3f, 10.0f, -5.0f);
        bool spotMiss = !FacilityPickupRules.IsWithinClientAllowedSpot(10.8f, -5.0f, 10.0f, -5.0f);
        bool dropperBlockedAtFeet = FacilityPickupRules.IsDropperBlockedThisTick(SelfDropBlockState.Start, 0.1f, 1.4f);
        bool dropperBlockedAway = FacilityPickupRules.IsDropperBlockedThisTick(SelfDropBlockState.HasMovedAway, 2.5f, 2.0f);
        bool dropperUnblockedOnReEnter = !FacilityPickupRules.IsDropperBlockedThisTick(SelfDropBlockState.HasMovedAway, 0.5f, 1.4f);
        Check(spotHit && spotMiss && dropperBlockedAtFeet && dropperBlockedAway && dropperUnblockedOnReEnter,
            "HP20 ClientAllowedDropSpotRadius (0.75f) and ReEnter dropper block rules match vanilla PickUpItemSystem");
    }

    private static void ProtocolAndWorldFactsJson()
    {
        var offReply = AIPlanProtocol.Read("{\"ok\":true,\"hub\":{\"on\":false}}");
        var onReply = AIPlanProtocol.Read("{\"ok\":true,\"hub\":{\"on\":true,\"rev\":4,\"keep_skip\":false,\"skip\":[{\"item\":\"DirtBlock\",\"resume_below\":300},{\"item\":\"CavelingHood\",\"resume_below\":2}],\"farm_request\":{\"at\":1798400000123,\"why\":\"방어 요리 작물 확대\"}}}");
        var errReply = AIPlanProtocol.Read("{\"ok\":false,\"error\":\"timeout\",\"detail\":\"cli timed out\",\"hub\":{\"on\":true,\"rev\":5,\"keep_skip\":true}}");

        Check(offReply.Hub != null && !offReply.Hub.On
            && onReply.Hub != null && onReply.Hub.On && onReply.Hub.Rev == 4 && !onReply.Hub.KeepSkip && onReply.Hub.HasSkip
            && onReply.Hub.Skip.Count == 2 && onReply.Hub.Skip[0].Item == "DirtBlock" && onReply.Hub.Skip[0].ResumeBelow == 300
            && onReply.Hub.FarmReqAt == 1798400000123L && onReply.Hub.FarmReqWhy == "방어 요리 작물 확대"
            && errReply.Hub != null && errReply.Hub.On && errReply.Hub.Rev == 5 && errReply.Hub.KeepSkip && errReply.Hub.HasSkip
            && errReply.ErrorRaw == "timeout",
            "HP21 AIPlanProtocol.Read parses HubReply on normal, off, and surface error envelopes");

        var wfReady = new ReportWorldFacts
        {
            Hub = new WorldHubFacts
            {
                AppliedRev = 3,
                Released = new List<string> { "TinOre", "CopperOre" },
                StockReady = true,
                SharedStock = new Dictionary<string, int> { ["DirtBlock"] = 950, ["CopperOre"] = 85 },
                GearNeeded = new List<string> { "IronHelm", "CopperBreastArmor" },
                MainStations = new List<string> { "CookingPot", "AlchemyTable", "CookingPot" },
            },
        };
        string jReady = AIReportWorld.BridgeJson(wfReady, ExpJson.Esc);

        var wfNotReady = new ReportWorldFacts
        {
            Hub = new WorldHubFacts
            {
                AppliedRev = 3,
                Released = new List<string>(),
                StockReady = false,
                SharedStock = new Dictionary<string, int> { ["DirtBlock"] = 950 },
                GearNeeded = new List<string>(),
                MainStations = null,
            },
        };
        string jNotReady = AIReportWorld.BridgeJson(wfNotReady, ExpJson.Esc);

        Check(jReady.Contains("\"hub\":{\"applied_rev\":3,\"released\":[\"CopperOre\",\"TinOre\"],\"stock_ready\":true,\"shared_stock\":{\"CopperOre\":85,\"DirtBlock\":950},\"gear_needed\":[\"CopperBreastArmor\",\"IronHelm\"],\"main_stations\":[\"AlchemyTable\",\"CookingPot\"]}")
            && jNotReady.Contains("\"hub\":{\"applied_rev\":3,\"released\":[],\"stock_ready\":false,\"shared_stock\":{},\"gear_needed\":[],\"main_stations\":[]}"),
            "HP22 AIReportWorld.BridgeJson serializes world_facts.hub with sorted keys, main_stations, and empty shared_stock when !stock_ready");

        var hostOrders = new AIHostOrders();
        hostOrders.Add(new HostOrder { Id = 1, State = "따름", Text = "다 같이 구리 캐자", At = 10f, Unix = 1700000010L, Line = "chat#7" }, null);
        hostOrders.Add(new HostOrder { Id = 2, State = "받음", Text = "잠깐 대기", At = 12f, Unix = 1700000012L, Line = "" }, null);
        var gf = new GoalFacts { SideOrders = AIReportGoal.OrdersOf(hostOrders, 15f) };
        string goalJson = AIReportGoal.BridgeJson(gf, AIReportStock.Esc, new FourZoneExposure());
        Check(goalJson.Contains("\"id\":1,\"state\":\"따름\",\"text\":\"다 같이 구리 캐자\",\"is_cmd\":false,\"ago_s\":5,\"unix\":1700000010,\"goal\":null,\"line\":\"chat#7\"}")
            && goalJson.Contains("\"id\":2,\"state\":\"받음\",\"text\":\"잠깐 대기\",\"is_cmd\":false,\"ago_s\":3,\"unix\":1700000012,\"goal\":null}"),
            "HP23 AIReportGoal.BridgeJson emits optional orders[].line when non-empty and omits it when empty");
    }
}
