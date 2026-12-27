// SP*: 공용생활 — the craft executor's side (dev-3a): the plan queue's code step kinds and soft failure (SPQ), the share walk
// (SPW), the empty take R5 (SPE), the station ranking B② and C4 (SPR), the draw check M4 (SPM), the idle work's words (SPI)
// (실행층 정비 share-design-craft-review R1 · R3 · R4 · R5 · R7 · R8 · G1 · G2 · G5 · G7, 공용생활 design.md 10절 · 11절).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class SharePlanTests
{
    static PlanStep S(string d, string item, int n = 0, string where = null, string mode = null) => new PlanStep(d, item, n, where, mode: mode);
    static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    // ---- SPF: impl-5-share-review fixes on the walk / Fill (S1 · S2 · K1 · K3 · G2 · G7) and the live chest with no way (craftbase-1 s7)
    public static void RunFix()
    {
        var crafts = new Dictionary<string, PlanCraftCost> { ["CopperHelm"] = Bars(4), ["CopperBreastArmor"] = Bars(2), ["Torch"] = new PlanCraftCost { Costs = new List<(string, int)> { ("Wood", 3) } }, ["A"] = new PlanCraftCost { Costs = new List<(string, int)> { ("Wood", 4) } } };
        var reg = new ShareRegistry();
        reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "c", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 4 } } }, 1000);
        reg.Publish(new SharePublish { Member = "Grok", Index = 1, Source = "g" }, 2000);
        // S1: the anvil's chests hold 4; Claude holds the base's 4 — near chests outside the shared places (not on the board / outside the
        // base) are always usable; only the board-known base chests are bounded
        var plan = new List<PlanStep> { S("craft", "CopperHelm", 1, Anvil) };
        PlanWorld W(int nearShared) { var w = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 0 }, crafts); w.NearStation[Anvil + "|CopperBar"] = 4; Share(w, reg, "Grok", new ShareStock { ChestNow = 4 }, "g", "CopperBar"); w.NearShared = (it, where, n) => Math.Min(n, nearShared); return w; }
        var outside = AIPlanMaterials.Walk(plan, W(0)); var inside = AIPlanMaterials.Walk(plan, W(4));
        Program.Check(!outside.Short && outside.ShareWalk.Draws.Count == 1 && outside.ShareWalk.Draws[0].Source == PlanDrawSource.Outside && outside.ShareWalk.Draws[0].Where == "" && outside.ShareWalk.StepTake(0, "CopperBar") == 4
            && inside.Short && inside.DirectByItem["CopperBar"] == 4,
            "SPF S1: the anvil outside the base (or chests the board does not know) — Claude's base claim does not stop it (drawn as 'outside', no claim place); the same 4 in the board's base chests are Claude's: short 4");
        var mixed = AIPlanMaterials.Walk(plan, W(2));
        Program.Check(mixed.Short && mixed.DirectByItem["CopperBar"] == 2 && AIPlanMaterials.ShortText(mixed).Contains("2/4 — 가방 0, 제작대 10칸 안 상자 4(그중 남의 계획 몫 2)"),
            "SPF S1: 2 of the 4 outside the shares, 2 in a base chest that is Claude's — usable 2: " + AIPlanMaterials.ShortText(mixed));
        var wc = World(new Dictionary<string, int> { ["CopperBar"] = 0 }, crafts); wc.Chests.Add(new PlanChest { Key = "60,0", X = 60, Y = 0, Items = { ["CopperBar"] = 4 } });
        Share(wc, reg, "Grok", new ShareStock { ChestNow = 4 }, "g", "CopperBar"); wc.SharedPlace = p => p != "chest:60,0";
        Program.Check(!AIPlanMaterials.Walk(new List<PlanStep> { S("take", "CopperBar", 4, "chest:60,0") }, wc).Short, "SPF S1: a take from a chest outside the shared places is not bounded by the others' claims");
        // S2 (C, 1003.4): [smelt take all @F → craft Helm(4) → craft BreastArmor(2)], F holds 4 — the take-all takes them; Fill does not put in
        // a take of F for the armour (it would not start) — alone, nobody else holding anything
        var s2 = new List<PlanStep> { S("smelt", "CopperBar", 0, Furnace, "take"), S("craft", "CopperHelm", 1, Anvil), S("craft", "CopperBreastArmor", 1, Anvil) };
        var w2 = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 0 }, crafts); w2.StationShare[Furnace + "|CopperBar"] = 4;
        var f2 = AIPlanMaterials.Fill(s2, w2);
        var w2b = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 2 }, crafts); w2b.StationShare[Furnace + "|CopperBar"] = 4;
        var f2b = AIPlanMaterials.Fill(s2, w2b);
        Program.Check(!f2.Inserted && f2.After.DirectByItem["CopperBar"] == 2 && f2.Before.StationRest[Furnace + "|CopperBar"] == 0
            && f2b.Inserts.Count == 1 && f2b.Inserts[0].steps.Count == 2 && f2b.Inserts[0].steps[0].Mode == "put" && !f2b.After.Short,
            "SPF S2 (1003.4 · 1040.7): the plan's own take-all leaves F empty — no 'smelt take 2 @F' that could not start; with ore at hand a put + take of its own");
        var s2c = new List<PlanStep> { S("smelt", "CopperBar", 2, Furnace, "take"), S("craft", "CopperHelm", 1, Anvil) };
        var w2c = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 0 }, crafts); w2c.StationShare[Furnace + "|CopperBar"] = 4;
        var f2c = AIPlanMaterials.Fill(s2c, w2c);
        Program.Check(f2c.Inserts.Count == 1 && f2c.Inserts[0].steps[0].Text == "smelt CopperBar 2 station:Furnace@-1,-3 mode=take" && !f2c.After.Short,
            "SPF S2: what the plan's own take leaves (4 − 2) is still taken for the craft");
        // K1: the station pocket — Claude's backed output at F; the item pocket 4 is the chest's — the walk counts no take at F
        var w3 = World(new Dictionary<string, int> { ["CopperBar"] = 0 }, crafts); w3.StationShare[Furnace + "|CopperBar"] = 6;
        w3.Share = new ShareBudget(new Dictionary<string, int> { ["CopperBar"] = 4 }, new Dictionary<string, int> { ["CopperBar"] = 4 }, new Dictionary<string, int> { [ShareBudget.StationKey(Furnace, "CopperBar")] = 0 }); w3.ShareHeld = it => it == "CopperBar";
        var r3 = AIPlanMaterials.Walk(new List<PlanStep> { S("smelt", "CopperBar", 2, Furnace, "take") }, w3);
        Program.Check(r3.DirectByItem["CopperBar"] == 2, "SPF K1: a take at a furnace whose output is all another's backed share — 0/2 even with 4 free bars in a chest (the station's own pocket)");
        // K1 · R5: the emptied station is 0 for the later steps; the chest fills the craft; once per consumer step
        var w4 = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 0 }, crafts); w4.StationShare[Furnace + "|CopperBar"] = 6; w4.StationShare[Furnace + "|CopperBar"] = 0;
        w4.Chests.Add(new PlanChest { Key = "10,10", X = 10, Y = 10, Items = { ["CopperBar"] = 4 } });
        var rest4 = new List<PlanStep> { S("craft", "CopperHelm", 1, Anvil) };
        var f4 = AIPlanMaterials.Fill(rest4, w4, 0, 1, "CopperBar");
        Program.Check(f4.Inserts.Count == 1 && f4.Inserts[0].steps[0].Do == "take" && AIPlanShare.FirstShortStep("CopperBar", AIPlanMaterials.Walk(rest4, w4, 1), rest4) == rest4[0],
            "SPF K1 (L1): R5 zeroes the furnace the take found empty — the craft is filled from the chest, never by another take at that furnace; the consumer step is the key of R5's once");
        // G7: R5's Fill fills only the result's rows (a Wood shortage before it is not filled)
        var g7 = new List<PlanStep> { S("craft", "A", 1, Bench), S("craft", "CopperHelm", 1, Anvil) };
        var w5 = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["Wood"] = 0 }, crafts);
        w5.Chests.Add(new PlanChest { Key = "10,10", X = 10, Y = 10, Items = { ["CopperBar"] = 4, ["Wood"] = 4 } });
        var f5 = AIPlanMaterials.Fill(g7, w5, 0, 0, "CopperBar"); var f5all = AIPlanMaterials.Fill(g7, w5);
        Program.Check(f5.Inserts.Count == 1 && f5.Inserts[0].steps[0].Item == "CopperBar" && f5all.Inserts.Count == 2, "SPF G7: R5's Fill puts in only the result's take (the Wood row is left as it is)");
        // 실기 craftbase-1 s7: Torch (hand) short of Wood 2, Wood 4 in remembered chest (-32,30) with no known way — no take put in, said
        var t7 = new List<PlanStep> { S("craft", "Torch", 1, "hand") };
        var w7 = World(new Dictionary<string, int> { ["Wood"] = 1 }, crafts); w7.Chests.Add(new PlanChest { Key = "-32,30", X = -32, Y = 30, Items = { ["Wood"] = 4 } }); w7.ChestRoute = c => c.Key != "-32,30";
        var f7 = AIPlanMaterials.Fill(t7, w7);
        var w7b = World(new Dictionary<string, int> { ["Wood"] = 1 }, crafts); w7b.Chests.Add(new PlanChest { Key = "-32,30", X = -32, Y = 30, Items = { ["Wood"] = 4 } });
        // GC1 (이동 재구축 3c-3): a past failure only orders — the take from it is put in (after the chests with a way: none here), its words
        // say it is from a chest found with no way lately; the take step tries it once and ends blocked if it fails
        bool put7 = f7.Inserted && f7.Inserts.Exists(x => x.steps.Exists(y => y.Do == "take" && y.Item == "Wood" && y.Where == "chest:-32,30"));
        Program.Check(put7 && f7.NoRoute.Count == 1 && f7.NoRoute[0].Text == "가는 길 없는 상자 (-32,30)에 Wood 4" && AIPlanMaterials.Fill(t7, w7b).Inserted,
            "SPF 실기 s7 · GC1: a remembered chest found with no way lately gets its 'take Wood chest:-32,30' too (after the chests with a way), said as such; with a way, as before");
        var w7c = World(new Dictionary<string, int> { ["Wood"] = 1 }, crafts); w7c.Chests.Add(new PlanChest { Key = "-32,30", X = -32, Y = 30, Items = { ["Wood"] = 4 } }); w7c.Chests.Add(new PlanChest { Key = "5,5", X = 5, Y = 5, Items = { ["Wood"] = 4 } }); w7c.ChestRoute = c => c.Key != "-32,30";
        var f7c = AIPlanMaterials.Fill(t7, w7c);
        bool first = f7c.Inserted && f7c.Inserts[0].steps.Exists(y => y.Where == "chest:5,5") && !f7c.Inserts[0].steps.Exists(y => y.Where == "chest:-32,30") && f7c.NoRoute.Count == 0;
        Program.Check(first, "SPF GC1: a chest with a way first — the one found with no way lately is not taken from while the other gives enough");
        var tk = AIPlanMaterials.Walk(new List<PlanStep> { S("take", "Wood", 2, "chest:-32,30") }, w7);
        Program.Check(!tk.Short, "SPF 실기 s7 · GC1: the upper LLM's own take from that chest counts its Wood (no shortage: the take tries it)");
        // G2: a smelt put's progress (ore units) → results (the source converts before Remaining)
        Program.Check(AIPlanShare.Remaining(S("smelt", "CopperBar", 4, Furnace, "put"), 10 / 5, false).Count == 2, "SPF G2: put 4 (per 5) with 10 ore put → 2 results put, 2 left");
        var ps = RoslynRules.Parse("AIPlanner.Share.cs");
        var pm = RoslynRules.Parse("AIPlanner.Materials.cs");
        Program.Check(RoslynRules.HasCall(ps, "w.Smelt") && RoslynRules.HasMemberAccess(ps, "AIPlanShare.Deposit") && RoslynRules.HasCall(ps, "OwedOf")
            && RoslynRules.CountCalls(pm, "PlanFrom") >= 2 && RoslynRules.HasCall(ps, "PlanFrom") && RoslynRules.HasCall(ps, "WalkSteps")
            && RoslynRules.HasMemberAccess(ps, "w.StationShare") && RoslynRules.HasCall(ps, "S._emptyConsumer.Add") && RoslynRules.HasCall(ps, "AIPlanMaterials.Fill")
            && RoslynRules.HasAssignmentTo(ps, "w.NearShared") && RoslynRules.HasCall(ps, "AIShare.NearShared")
            && RoslynRules.HasCall(ps, "AIShare.HeldByOthers") && !RoslynRules.HasCall(ps, "AIPlanShare.HeldByOthers"),
            "SPF AST wiring: G2 put units, K3 deposit/OwedOf, PlanFrom/WalkSteps, K1 StationShare/_emptyConsumer, G7 Fill, S1 NearShared, HeldByOthers via AIShare");
    }

    // ---- SPG: impl-5-share-review K2 · G6 · M4(S1) · R6 · G1 · G3 · G4 · G5 and the live take block / idle ore (craftbase-1 s7 · s1)
    public static void RunReview()
    {
        // M4 S1: the 4 beside the bench are outside the shared places (not the board's base chests) — Claude's base claim does not stop the press
        var reg = new ShareRegistry();
        reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "c", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 4 } } }, 1000);
        reg.Publish(new SharePublish { Member = "Grok", Index = 1, Source = "g" }, 2000);
        Func<string, ShareCount> usable = it => reg.Count("Grok", it, new ShareStock { ChestNow = 4 }, 3000);
        var outside = AIShareRules.ChestDrawCheck(new List<DrawNeed> { AIPlanShare.Need("CopperBar", 4, 0, 0, 4, 4) }, usable);
        var inside = AIShareRules.ChestDrawCheck(new List<DrawNeed> { AIPlanShare.Need("CopperBar", 4, 0, 0, 4, 0) }, usable);
        Program.Check(outside.Count == 0 && inside.Count == 1 && inside[0].Short == 4 && AIPlanShare.Need("CopperBar", 4, 0, 0, 4, 9).NearOutside == 4,
            "SPG M4 S1: a bench outside the base / chests the board does not know — pressed (NearOutside); the same 4 in the base's board chests are Claude's — not pressed");
        // live s7: the ① rules' take block names the chest with no way (not 'no known chest holds it')
        var P = CraftScriptParams.Default;
        var f = new CraftFacts { Step = GoalKind.Take, Now = 0f, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80, ChestFailure = new ChestBlock(StepWhy.ChestNoWay, "상자 (-32,30)에 Wood 4 있으나 길 없음", true) };
        var p = new CraftScriptState(1).Decide(new List<CraftRow>(), f, P);
        f.ChestFailure = null; var p0 = new CraftScriptState(1).Decide(new List<CraftRow>(), f, P);
        Program.Check(p.Blocked && p.BlockedWhy == "상자 (-32,30)에 Wood 4 있으나 길 없음" && p.MoveBlocked && p0.BlockedKind == StepWhy.ChestUnknown,
            "SPG 실기 s7: the take's block says the chest has no way (the upper LLM no longer gives the same plan again and again); without such a chest as before: " + p.BlockedWhy);
        // live s1: ore walls two tiles apart make no group — each one's own 'mine' row is an ore for the idle work outside the base
        var rows = new List<IdleRow> { new IdleRow { Kind = "mine", Key = "mine:-73,32", Item = "CopperOre", Members = 1, OreWalls = 1, Dist = 7f }, new IdleRow { Kind = "mine", Key = "mine:-73,31", Item = "WallDirtBlock", Members = 0, OreWalls = 0, Dist = 6f }, new IdleRow { Kind = "wait", Key = "wait" } };
        var st = new IdleWorkState(); st.Start("멈춤", 0f);
        var ores = AIIdleWork.OreRows(rows, st, 0f);
        var fi = new IdleFacts { InBase = false, InBag = i => 0, WaitRow = 2 }; foreach (var o in ores) fi.Ores.Add(o);
        var d = AIIdleWork.Decide(st, fi, IdleWorkParams.Default);
        Program.Check(ores.Count == 1 && ores[0].row == 0 && d.Action == "gather" && d.Item == "CopperOre" && d.Row == 0,
            "SPG 실기 s1: a single ore wall's own row (CopperOre) is mined outside the base — a plain dirt wall is not: " + d.Line);
        // G3: the ranking by the distance from me — two idle furnaces in the base, the one near me first
        var a = new BoardStation { Key = "station:Furnace@-10,0", Kind = "Furnace", X = -10, Y = 0, Process = true, StateKnown = true };
        var b = new BoardStation { Key = "station:Furnace@10,0", Kind = "Furnace", X = 10, Y = 0, Process = true, StateKnown = true };
        Program.Check(AIShareBoard.RankForSmelt("CopperBar", "CopperOre", new List<BoardStation> { a, b }, _ => 0, 9, 0)[0] == b, "SPG G3: ranked from my position (9,0) — the furnace beside me first, not the base centre's");
        var ps = RoslynRules.Parse("AIPlanner.Share.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var bc = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var ac = RoslynRules.Parse("AICraft.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        Program.Check(RoslynRules.HasCall(ps, "AIPlanShare.DepositAfter") && RoslynRules.HasCall(ps, "AISmelt.OwedAfterStep") && RoslynRules.HasCall(sr, "ShareAfterDone"),
            "SPG K2 · R6 AST: DepositAfter, OwedAfterStep, ShareAfterDone wired");
        bool frontOrder = RoslynRules.OrderOk(pl,
            n => RoslynRules.CallSpan(n, "ReceiveFill"),
            n => RoslynRules.CallSpan(n, "ReceiveFailed"),
            n => RoslynRules.CallSpan(n, "ShareSetFront"));
        var setFront = RoslynRules.FindMethod(ps, "ShareSetFront", "AIPlanner");
        Program.Check(frontOrder && RoslynRules.HasCall(setFront, "AIPlanRules.IsHostTrigger") && RoslynRules.HasCall(setFront, "AtAnyBase"),
            "SPG G6 AST: ReceiveFill -> ReceiveFailed -> ShareSetFront, guarded by IsHostTrigger and AtAnyBase");
        Program.Check(RoslynRules.HasCall(ac, "AIPlanShare.Need") && RoslynRules.HasCall(ac, "AIShare.NearShared") && RoslynRules.HasCall(ac, "AIShare.HeldByOthers")
            && RoslynRules.HasCall(bc, "AISmelt.TakeFactsForMe") && RoslynRules.HasCall(bc, "AIShare.StationsOfKind")
            && RoslynRules.HasMemberAccess(bc, "CraftRole.TeamStation") && RoslynRules.HasStringLiteral(bc, "mine")
            && RoslynRules.HasCall(bc, "CandidateChestBlock") && RoslynRules.HasCall(RoslynRules.Parse("AIInventoryMenu.cs"), "AIChestStock.NoWayAt"),
            "SPG AST wiring: shared materials, team stations, chest candidate route evidence, idle mine");
        Program.Check(RoslynRules.HasCall(ps, "AIShare.SameBase") && RoslynRules.HasCall(ps, "AIShareBoard.RankForSmelt")
            && ps.DescendantNodes().OfType<FinallyClauseSyntax>().Any(f => RoslynRules.HasAssignmentTo(f, "S._shareWalkDirty"))
            && RoslynRules.HasAssignmentTo(ps, "S._shareWalkFailed") && RoslynRules.HasCall(ps, "AIPlanShare.DrawsShared"),
            "SPG G3 · G1 · G5 AST: SameBase + RankForSmelt, finally resets _shareWalkDirty, _shareWalkFailed, DrawsShared");
    }

    // ---- SPI: the idle work's words for the team board (§11 팀 현황 대기 작업)
    public static void RunIdle()
    {
        var P = IdleWorkParams.Default;
        var st = new IdleWorkState();
        Program.Check(st.NowText() == "", "SPI: no idle work — no words (members.now as before)");
        st.Start("계획 2/3단계에서 막힘", 0f);
        Program.Check(st.NowText() == "기다림", "SPI: started, nothing picked yet — '기다림'");
        var f = new IdleFacts { InBase = true, InBag = i => 1, WaitRow = 0 };
        st.Note(AIIdleWork.Decide(st, f, P));
        string inWait = st.NowText();
        f.UnusedTake = () => new IdleUnusedPick { Item = "TinSword", From = "chest:1,1", Slot = 2 };
        st.Note(AIIdleWork.Decide(st, f, P));
        string unused = st.NowText();
        st.Note(new IdleDecision { Action = "keep", InBase = true }); string kept = st.NowText();
        var st2 = new IdleWorkState(); st2.Start("멈춤", 0f);
        var fo = new IdleFacts { InBase = false, InBag = i => 0, WaitRow = 0 }; fo.Ores.Add((3, "CopperOre", false));
        st2.Note(AIIdleWork.Decide(st2, fo, P)); string ore = st2.NowText();
        fo.Ores.Clear(); st2.Note(AIIdleWork.Decide(st2, fo, P)); string outWait = st2.NowText();
        var st3 = new IdleWorkState(); st3.Start("멈춤", 0f);
        var fd = new IdleFacts { InBase = true, InBag = i => 6 }; fd.Deposits.Add(("CopperBar", 4, "chest:-2,1", -1));
        st3.Note(AIIdleWork.Decide(st3, fd, P)); string dep = st3.NowText();
        Program.Check(inWait == "기지 안 기다림" && unused == "안 쓰는 장비 모으기" && kept == unused && ore == "기지 밖 CopperOre 캐는 중" && outWait == "기지 밖 기다림" && dep == "맡기기 CopperBar→공용 상자",
            $"SPI: the words — '{inWait}' / '{unused}' (kept while it goes on: '{kept}') / '{ore}' / '{outWait}' / '{dep}'");
        Program.Check(AIShareBoard.NowText(-1, 0, "", unused) == "대기 작업: 안 쓰는 장비 모으기" && AIShareBoard.NowText(0, 2, "craft CopperHelm 1", unused) == "1/2 craft CopperHelm 1",
            "SPI: team.members.now — '대기 작업: …' only with no plan step");
        st.Stop("답: set");
        Program.Check(st.NowText() == "", "SPI: the idle work ended (a set answer) — no words");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var ps = RoslynRules.Parse("AIPlanner.Share.cs");
        var bc = RoslynRules.Parse("AIBrain.CraftScript.cs");
        Program.Check(RoslynRules.HasAssignmentTo(pl, "AIShare.IdleWorkNow") && RoslynRules.HasCall(ps, "S.Idle.NowText") && RoslynRules.HasCall(bc, "st.Note"),
            "SPI AST wiring: IdleWorkNow bound, IdleNowText reads S.Idle.NowText, CraftScript calls st.Note");
    }

    // ---- SPM: the draw check before the craft button (M4, §11 N-2)
    public static void RunDraw()
    {
        // L13: the chests beside the workbench hold 6 bars, all Claude's claim; Grok's craft needs 6 with an empty bag → not pressed
        var reg = new ShareRegistry();
        reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:claude#3", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 6 } } }, 1000);
        reg.Publish(new SharePublish { Member = "Grok", Index = 1, Source = "llm:grok#5" }, 2000);
        Func<string, ShareCount> usable = it => reg.Count("Grok", it, new ShareStock { ChestNow = 6 }, 3000);
        var s = AIShareRules.ChestDrawCheck(new List<DrawNeed> { AIPlanShare.Need("CopperBar", 6, 0, 0, 6) }, usable);
        string text = AIShareRules.DrawShortText(s);
        Program.Check(s.Count == 1 && s[0].Short == 6 && s[0].OthersHeld == 6 && text == "CopperBar 모자람 6(곁 상자 6 중 남의 계획 몫으로 잡힌 수 6)" && AIPlanShare.FirstItem(AICraft_ShareHead + text, new[] { "Wood", "CopperBar" }) == "CopperBar",
            "SPM L13: the chests beside the bench hold only Claude's share — the craft is not pressed, the words name the share (and its item for the repeat words): " + text);
        // the bag first: 6 in Grok's own bag → pressed (the chests are not drawn)
        Program.Check(AIShareRules.ChestDrawCheck(new List<DrawNeed> { AIPlanShare.Need("CopperBar", 6, 6, 0, 6) }, usable).Count == 0, "SPM: the bag covers the need — pressed (nothing drawn from the chests)");
        // N-2: 6 in the bag of which 4 are owed to Claude, no chest → short 4 (the owed are not mine to use)
        var o = AIShareRules.ChestDrawCheck(new List<DrawNeed> { AIPlanShare.Need("CopperBar", 6, 6, 4, 0) }, it => reg.Count("Grok", it, new ShareStock(), 3000));
        Program.Check(o.Count == 1 && o[0].Bag == 2 && o[0].Short == 4, "SPM N-2: the bag less what is owed — 6 in the bag, 4 owed to Claude: short 4, not pressed");
        // nobody else holding: the item is not checked at all (the wiring skips it) — and an earlier claim of mine leaves the chests to me
        var reg2 = new ShareRegistry(); reg2.Publish(new SharePublish { Member = "Grok", Index = 1, Source = "g", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 6 } } }, 1000);
        Program.Check(!AIPlanShare.HeldByOthers(reg2, "Grok", "CopperBar", 2000) && AIShareRules.ChestDrawCheck(new List<DrawNeed> { AIPlanShare.Need("CopperBar", 6, 0, 0, 6) }, it => reg2.Count("Grok", it, new ShareStock { ChestNow = 6 }, 2000)).Count == 0,
            "SPM: my own claim is no one else's — pressed");
        var ac = RoslynRules.Parse("AICraft.cs");
        var bc = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var exactCand = RoslynRules.FindMethod(ac, "ExactCandidate", "AICraft", 6);
        var staleMethod = ac.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "Stale" && m.ParameterList.Parameters.Count == 3 && m.ParameterList.Parameters[2].Type.ToString() == "AICraftSelection");
        var readRecipe = RoslynRules.FindMethod(ac, "ReadRecipe", "AICraft");
        var shareDrawShort = RoslynRules.FindMethod(ac, "ShareDrawShort", "AICraft");
        bool exactOrder = RoslynRules.OrderOk(exactCand,
            n => RoslynRules.CallSpan(n, "ReadRecipe"),
            n => RoslynRules.CallSpan(n, "ShareDrawShort"));
        bool staleOrder = RoslynRules.OrderOk(staleMethod,
            n => RoslynRules.CallSpan(n, "ReadRecipe"),
            n => RoslynRules.CallSpan(n, "ShareDrawShort"));
        Program.Check(exactOrder && staleOrder && !RoslynRules.HasCall(readRecipe, "ShareDrawShort")
            && !RoslynRules.HasMemberAccess(shareDrawShort, "AITestSwitches.CraftScript")
            && RoslynRules.HasCall(shareDrawShort, "AIShare.HeldByOthers")
            && RoslynRules.HasCall(shareDrawShort, "AIPlanShare.Need")
            && RoslynRules.HasCall(shareDrawShort, "AIShare.ChestDrawCheck")
            && RoslynRules.HasStringLiteral(ac, AICraft_ShareHead),
            "SPM AST wiring: ExactCandidate & Stale call ShareDrawShort after ReadRecipe (never inside ReadRecipe); ShareDrawShort checks CraftScript/HeldByOthers/Need/ChestDrawCheck");
        Program.Check(RoslynRules.HasCall(bc, "AICraft.ShareDrawShort") && RoslynRules.HasAssignmentTo(bc, "f.MaterialShort") && RoslynRules.HasAssignmentTo(bc, "f.ShortText"),
            "SPM AST wiring: CraftScript feeds AICraft.ShareDrawShort into f.MaterialShort/f.ShortText");
    }
    const string AICraft_ShareHead = "공용: 남의 계획 몫이라 쓰지 않음 — ";

    // ---- SPR: the station ranking B② (G7) and C4
    public static void RunRank()
    {
        var reg = new ShareRegistry(); reg.Publish(new SharePublish { Member = "Grok", Index = 1, Source = "g" }, 1000);
        Program.Check(!AIPlanShare.TeamOn(reg, "Grok") && !AIPlanShare.TeamOn(new ShareRegistry(), "Grok"), "SPR: alone in the registry — no team (every pick as before)");
        reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "c" }, 1000);
        Program.Check(AIPlanShare.TeamOn(reg, "Grok"), "SPR: another AI member published — the team's ranking may change a pick");
        // B②: the shared furnace near me cooks Claude's ore (busy, a plan waits) — a farther idle furnace I know comes first
        var near = new BoardStation { Key = "station:Furnace@-1,-3", Kind = "Furnace", X = -1, Y = -3, Process = true, StateKnown = true, InputItem = "CopperOre", InputN = 6, OutputItem = "CopperBar", OutputN = 2, Coming = 6, Left = 40f };
        var idle = new BoardStation { Key = "station:Furnace@6,2", Kind = "Furnace", X = 6, Y = 2, Process = true, StateKnown = true };
        var unknown = new BoardStation { Key = "station:Furnace@3,9", Kind = "Furnace", X = 3, Y = 9, Process = true, StateKnown = true };
        var ranked = AIShareBoard.RankForSmelt("CopperBar", "CopperOre", new List<BoardStation> { near, idle, unknown }, k => k == near.Key ? 1 : 0, 0, 0).ConvertAll(b => b.Key);
        var mine = new HashSet<string> { near.Key, idle.Key };
        Program.Check(ranked[0] == idle.Key && ranked[ranked.Count - 1] == near.Key && AIPlanShare.PickSmeltStation(ranked, near.Key, mine.Contains) == idle.Key,
            "SPR B②: the nearest furnace is busy with Claude's ore (a plan waits) — P2's put / take go to the idle furnace I know: " + string.Join(", ", ranked));
        Program.Check(AIPlanShare.PickSmeltStation(new[] { unknown.Key, near.Key, idle.Key }, near.Key, mine.Contains) == null && AIPlanShare.PickSmeltStation(new[] { near.Key, idle.Key }, near.Key, mine.Contains) == null && AIPlanShare.PickSmeltStation(null, near.Key, mine.Contains) == null,
            "SPR B②: a better station I do not know is passed (the executor could not go there); the nearest ranked first → the old pick");
        // C4: a base workbench of the kind to place that another member saw (not mine) → walk to see it; mine / outside the base → none
        var benchTeam = new BoardStation { Key = "station:CopperWorkbench@2,5", Kind = "CopperWorkbench", X = 2, Y = 5, SeenBy = "Claude" };
        var benchFar = new BoardStation { Key = "station:CopperWorkbench@60,0", Kind = "CopperWorkbench", X = 60, Y = 0, SeenBy = "Claude" };
        Program.Check(AIPlanShare.TeamStationToSee(new List<BoardStation> { benchFar, benchTeam }, new HashSet<string>(), 0, 0, 20, 1, 1) == benchTeam
            && AIPlanShare.TeamStationToSee(new List<BoardStation> { benchTeam }, new HashSet<string> { benchTeam.Key }, 0, 0, 20, 1, 1) == null
            && AIPlanShare.TeamStationToSee(new List<BoardStation> { benchFar }, new HashSet<string>(), 0, 0, 20, 1, 1) == null,
            "SPR C4: a base workbench another member saw (not in my memory) is the one to see; my own or one outside the shared base is not");
        var P = CraftScriptParams.Default;
        var rows = new List<CraftRow> { new CraftRow { Kind = "place", Key = "place:CopperWorkbench@1,0", ExKey = "place:CopperWorkbench@1,0", Role = CraftRole.PlaceStation, Score = 5f },
            new CraftRow { Kind = "dig", Key = "walk:team", ExKey = "walk:team", Role = CraftRole.TeamStation } };
        var f = new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80 };
        var pick = new CraftScriptState(1).Decide(rows, f, P);
        var pick2 = new CraftScriptState(1).Decide(rows.GetRange(0, 1), f, P);
        Program.Check(pick.Index == 1 && pick.Rule == "C4-공용제작대로" && pick2.Rule == "C4-제작대놓기",
            "SPR C4: with the team's workbench loaded the craft walks to see it instead of placing one more; without it the place as before");
        var bc = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var ps = RoslynRules.Parse("AIPlanner.Share.cs");
        var pm = RoslynRules.Parse("AIPlanner.Materials.cs");
        var smeltRanked = RoslynRules.FindMethod(ps, "SmeltRanked", "AIPlanner");
        Program.Check(RoslynRules.HasCall(bc, "TeamStationWalk") && RoslynRules.HasCall(bc, "AIPlanShare.TeamOn") && RoslynRules.HasCall(bc, "AIShare.StationsOfKind")
            && RoslynRules.HasCall(pm, "SmeltRanked") && RoslynRules.HasCall(smeltRanked, "AIShareBoard.RankForSmelt")
            && !RoslynRules.HasMemberAccess(smeltRanked, "AITestSwitches.CraftScript") && RoslynRules.HasCall(smeltRanked, "AIPlanShare.TeamOn"),
            "SPR AST wiring: C4 TeamStationWalk uses TeamOn/StationsOfKind; Materials calls SmeltRanked guarded by CraftScript/TeamOn");
    }

    // ---- SPW: the share walk (R7 · R8 · R4 · R3 3)
    const string Anvil = "station:CopperAnvil@-4,-1", Bench = "station:CopperWorkbench@-4,1", Furnace = "station:Furnace@-1,-3";
    static PlanWorld World(Dictionary<string, int> bag, Dictionary<string, PlanCraftCost> crafts)
    {
        var w = new PlanWorld();
        foreach (var kv in bag) { w.BagMaterial[kv.Key] = kv.Value; w.BagTotal[kv.Key] = kv.Value; }
        w.Craft = (item, where) => crafts.TryGetValue(item, out var c) ? c : null;
        w.Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = Furnace, Input = "CopperOre", Per = 1, Seconds = 7f } : null;
        return w;
    }
    static PlanCraftCost Bars(int n) => new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", n) } };
    // the member me's walk world from a registry: its budget (as AIShare.Budget) and the items another member holds
    static void Share(PlanWorld w, ShareRegistry reg, string me, ShareStock stock, string source, params string[] items)
    {
        w.Share = reg.Budget(me, items, _ => stock, 5000, source);
        w.ShareHeld = it => Array.IndexOf(items, it) >= 0 && AIPlanShare.HeldByOthers(reg, me, it, 5000);
    }
    public static void RunWalk()
    {
        var crafts = new Dictionary<string, PlanCraftCost> { ["CopperHelm"] = Bars(8), ["CopperMiningPick"] = Bars(2), ["A"] = Bars(4), ["B"] = Bars(4) };
        // R7: a craft whose chests beside the anvil hold 4 (Claude's earlier claim 4) and a far chest 4 — shared stock 8, Grok may use 4
        var reg = new ShareRegistry();
        reg.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:claude#3", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 4 } } }, 1000);
        reg.Publish(new SharePublish { Member = "Grok", Index = 1, Source = "llm:grok#5" }, 2000);
        var plan = new List<PlanStep> { S("craft", "CopperHelm", 1, Anvil) };
        PlanWorld Helm() { var x = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 0 }, crafts); x.NearStation[Anvil + "|CopperBar"] = 4; x.Chests.Add(new PlanChest { Key = "20,20", X = 20, Y = 20, Items = { ["CopperBar"] = 4 } }); return x; }
        var w0 = Helm(); var free = AIPlanMaterials.Fill(plan, w0);
        var w1 = Helm(); Share(w1, reg, "Grok", new ShareStock { ChestNow = 8 }, "llm:grok#5", "CopperBar", "CopperOre");
        var held = AIPlanMaterials.Fill(plan, w1);
        string ht = AIPlanMaterials.ShortText(held.After);
        Program.Check(!free.After.Short && free.Inserts.Count == 1 && free.Inserts[0].steps[0].Text == "take CopperBar 4 chest:20,20"
            && held.Inserts.Count == 0 && held.After.Short && held.After.DirectByItem["CopperBar"] == 4 && ht.Contains("4/8 — 가방 0, 제작대 10칸 안 상자 4"),
            "SPW R7: with no one else holding it the far chest's 4 are taken and nothing is short (as before); with Claude's earlier claim 4 of the shared 8, Grok has only 4 usable (< 8 needed) so no wasted take is inserted and it stays short 4: " + ht);
        // When Grok holds 4 own CopperBar in bag + 4 shared budget in far chest (with near 4 committed to Claude), the far 4 cover the call and spend the budget
        var w1Cover = Helm(); w1Cover.BagMaterial["CopperBar"] = 4; w1Cover.NearStation.Clear(); Share(w1Cover, reg, "Grok", new ShareStock { ChestNow = 8 }, "llm:grok#5", "CopperBar", "CopperOre");
        var covered = AIPlanMaterials.Fill(plan, w1Cover);
        Program.Check(!covered.After.Short && covered.Inserts.Count == 1 && covered.After.ShareWalk.Draws.Count == 1 && covered.After.ShareWalk.Draws[0].Source == ShareDraw.Chest && covered.After.ShareWalk.Draws[0].N == 4 && covered.After.ShareWalk.Draws[0].Where == "chest:20,20" && covered.After.ShareLeft.Left("CopperBar", ShareSource.Now) == 0
            && held.Before.ShareWalk.Draws.Count == 0 && held.After.ShareWalk.Draws.Count == 0,
            "SPW R7: a covered far take records its chest draw (4) and spends the budget (Now 0 left); a craft that cannot make one call draws nothing");
        // the walk's budget is a copy per walk: walking again gives the same
        var again = AIPlanMaterials.Walk(plan, w1);
        Program.Check(again.DirectByItem["CopperBar"] == 4 && w1.Share.Left("CopperBar", ShareSource.Now) == 4, "SPW: each walk spends its own copy of the budget (Fill walks many times; the world's budget is untouched)");
        // with a near chest holding more than the budget, the words say how much is another's
        var w1b = Helm(); w1b.NearStation[Anvil + "|CopperBar"] = 8; w1b.Chests.Clear(); Share(w1b, reg, "Grok", new ShareStock { ChestNow = 8 }, "llm:grok#5", "CopperBar");
        string hb = AIPlanMaterials.ShortText(AIPlanMaterials.Walk(plan, w1b));
        Program.Check(hb.Contains("4/8 — 가방 0, 제작대 10칸 안 상자 8(그중 남의 계획 몫 4)"), "SPW R7: the shortage words name the part of the chests beside the anvil another plan holds: " + hb);

        // R7 · M3: the plan's own put — its take comes from what the put added (planAdded, outside the budget, no claim), even with Claude's backed output there
        var reg2 = new ShareRegistry();
        reg2.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:claude#3", Backed = new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = Furnace, Count = 6, Now = 6 } } }, 1000);
        var own = new List<PlanStep> { S("smelt", "CopperBar", 5, Furnace, "put"), S("smelt", "CopperBar", 5, Furnace, "take"), S("craft", "A", 1, Bench) };
        var w2 = World(new Dictionary<string, int> { ["CopperOre"] = 5, ["CopperBar"] = 0 }, crafts); w2.StationShare[Furnace + "|CopperBar"] = 6;
        Share(w2, reg2, "Grok", new ShareStock { StationNow = 6 }, "llm:grok#5", "CopperBar", "CopperOre");
        var r2 = AIPlanMaterials.Walk(own, w2);
        var claims2 = AIShareClaims.Derive("Grok", "llm:grok#5", r2.ShareWalk, own, 0, ClaimScopeKind.WholePlan, 3, null);
        Program.Check(!r2.Short && r2.ShareWalk.Draws.Count == 1 && r2.ShareWalk.Draws[0].PlanAdded && r2.ShareWalk.Draws[0].N == 5 && r2.ShareWalk.StepTake(1, "CopperBar") == 5 && claims2.Count == 0,
            "SPW R7 · M3: put 5 → take 5 takes what the put added (planAdded, outside the budget) — no claim, Claude's backed 6 untouched");
        var takeOnly = new List<PlanStep> { S("smelt", "CopperBar", 2, Furnace, "take"), S("craft", "CopperMiningPick", 1, Bench) };
        var w2b = World(new Dictionary<string, int> { ["CopperBar"] = 0 }, crafts); w2b.StationShare[Furnace + "|CopperBar"] = 6;
        Share(w2b, reg2, "Grok", new ShareStock { StationNow = 6 }, "llm:grok#5", "CopperBar");
        string t571 = AIPlanMaterials.ShortText(AIPlanMaterials.Walk(takeOnly, w2b));
        Program.Check(t571 != null && t571.Contains("1단계 smelt CopperBar 2 station:Furnace@-1,-3 mode=take: 0/2 — 시설 안 6(그중 남의 계획 몫 6)"),
            "SPW 2부 t≈571 (Grok): a take at the furnace whose whole output is Claude's backed share says 0/2 — the output is another plan's (no more 'nothing short'): " + t571);
        // R4: a plan that takes one furnace's output in two steps — my later steps' share is seen (LaterDraw), each step's take (StepTake)
        var two = new List<PlanStep> { S("smelt", "CopperBar", 4, Furnace, "take"), S("craft", "A", 1, Bench), S("smelt", "CopperBar", 4, Furnace, "take"), S("craft", "B", 1, Bench) };
        var w3 = World(new Dictionary<string, int> { ["CopperBar"] = 0 }, crafts); w3.StationShare[Furnace + "|CopperBar"] = 8;
        var r3 = AIPlanMaterials.Walk(two, w3);
        Program.Check(!r3.Short && r3.ShareWalk.StepTake(0, "CopperBar") == 4 && r3.ShareWalk.LaterDraw("CopperBar", 0) == 4 && r3.ShareWalk.LaterDraw("CopperBar", 2) == 0 && r3.ShareWalk.LaterBagUse["CopperBar"] == 8,
            "SPW R4: two takes of one furnace — the first step's take 4, my later steps' share 4 (LaterDraw), what the steps take from the bag 8 (LaterBagUse)");
        // R8: the share walk walks from the running step (plan step numbers) on its remainder
        var r3b = AIPlanMaterials.Walk(new List<PlanStep> { AIPlanShare.Remaining(two[2], 3, false), two[3] }, w3, 2);
        Program.Check(r3b.ShareWalk.Draws.Count == 1 && r3b.ShareWalk.Draws[0].Step == 2 && r3b.ShareWalk.Draws[0].N == 1,
            "SPW R8: walked from step 3 of a take 4 that received 3 — the draw is step 3's remainder 1 (plan step numbers kept)");
        var rm = AIPlanShare.Remaining(S("smelt", "CopperBar", 6, Furnace, "take"), 4, false);
        Program.Check(rm.Count == 2 && rm.Mode == "take" && rm.Where == Furnace && AIPlanShare.Remaining(S("smelt", "CopperBar", 6, Furnace, "take"), 6, false) == null
            && AIPlanShare.Remaining(S("smelt", "CopperBar", 0, Furnace, "take"), 4, false).Count == 0 && AIPlanShare.Remaining(S("craft", "CopperHelm", 1, Anvil), 0, true).Count == 1
            && AIPlanShare.Remaining(S("gather", "CopperOre", 10), 4, true).Count == 10 && AIPlanShare.Remaining(S("gather", "CopperOre", 10), 4, false).Count == 6,
            "SPW R8: the remainder — a take 6 that received 4 is 2, all received: nothing left; take all stays; a total step stays (the bag counts it); a more gather counts what it acquired");
        Program.Check(AIPlanShare.DrawsShared(S("smelt", "CopperBar", 2, Furnace, "take")) && AIPlanShare.DrawsShared(S("take", "CopperBar", 2)) && AIPlanShare.DrawsShared(S("craft", "A", 1)) && !AIPlanShare.DrawsShared(S("gather", "Wood", 10)) && !AIPlanShare.DrawsShared(null),
            "SPW A4: the running step's progress republishes the walk only for a step that draws shared stock itself (smelt, chest take, craft) — a gather's does not change the draws");
        // R3 3: the bag less what I owe
        var w4 = World(new Dictionary<string, int> { ["CopperBar"] = 6 }, crafts); w4.Owed["CopperBar"] = 4;
        var r4 = AIPlanMaterials.Walk(new List<PlanStep> { S("craft", "A", 1, Bench) }, w4);
        Program.Check(r4.DirectByItem["CopperBar"] == 2 && r4.Direct[0].HaveText.StartsWith("가방 2"), "SPW R3 3: 6 in the bag of which 4 are owed to Claude — the craft of 4 sees 2 (short 2)");
        // no one else holding: a budget changes nothing (the same words as with none)
        var w5 = Helm(); w5.Share = new ShareBudget(new Dictionary<string, int> { ["CopperBar"] = 0 }, null); w5.ShareHeld = _ => false;
        Program.Check(AIPlanMaterials.ShortText(AIPlanMaterials.Fill(plan, w5).After) == AIPlanMaterials.ShortText(free.After) && AIPlanMaterials.Fill(plan, w5).Inserts.Count == 1,
            "SPW: an item no other member holds is not limited — a zero budget changes nothing (공용 쪽이 빈 채면 지금과 같음)");
        // Derive reads the walk from the running step: the claims of the share walk (UntilNextUse: the take and the craft right after)
        var cl = AIShareClaims.Derive("Grok", "llm:grok#5", r3.ShareWalk, two, 0, AIShareRules.Scope, AIShareRules.ScopeSteps, null);
        Program.Check(cl.Count == 1 && cl[0].Item == "CopperBar" && cl[0].Count == 4 && cl[0].Step == 0, "SPW: the claims derived from the walk — UntilNextUse reaches the first craft: CopperBar 4");
        Program.Check(AIPlanMaterials.Walk(new List<PlanStep> { S("cook", "Carrot", 2), S("maintain", "CopperHelm") }, World(new Dictionary<string, int>(), crafts)).ShareWalk.UnknownNeed.SetEquals(new[] { "Carrot", "CopperHelm" }),
            "SPW I5: a cook / maintain step's item is marked unknown need (kept out of the tidy)");
        // HeldByOthers: claim, backed, deposit for, in flight — never my own
        var reg6 = new ShareRegistry(); reg6.Publish(new SharePublish { Member = "Grok", Index = 1, Source = "g", Claims = new List<ShareClaim> { new ShareClaim { Item = "Wood", Count = 3 } } }, 1000);
        reg6.NoteSent("Claude", "CopperBar", Furnace, 2, 1000);
        Program.Check(AIPlanShare.HeldByOthers(reg6, "Claude", "Wood", 2000) && !AIPlanShare.HeldByOthers(reg6, "Grok", "Wood", 2000) && AIPlanShare.HeldByOthers(reg6, "Grok", "CopperBar", 2000) && !AIPlanShare.HeldByOthers(reg6, "Grok", "CopperBar", 20000) && !AIPlanShare.HeldByOthers(reg6, "Claude", "CopperBar", 2000),
            "SPW: what another member holds (a claim, a take on its way while it counts) — never my own");
        // the wiring (AST)
        var pm = RoslynRules.Parse("AIPlanner.Materials.cs");
        var ps = RoslynRules.Parse("AIPlanner.Share.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        Program.Check(RoslynRules.HasCall(pm, "ShareWorld") && RoslynRules.CountCalls(pm, "PublishShareWalk") >= 2
            && RoslynRules.OrderOk(ps, n => RoslynRules.CallSpan(n, "r.ShareWalk.Stamp"), n => RoslynRules.CallSpan(n, "AIShare.PublishWalk"))
            && RoslynRules.HasCall(ps, "AIShare.Budget") && RoslynRules.HasCall(ps, "AIShare.OwedCount")
            && RoslynRules.CountCalls(pl, "ShareWalkTick") >= 2,
            "SPW AST wiring: ShareWorld & PublishShareWalk in Materials, Stamp->PublishWalk/Budget/OwedCount in Share, ShareWalkTick in AIPlanner");
    }

    // ---- SPE: the empty take R5 (share.empty on)
    public static void RunEmpty()
    {
        var crafts = new Dictionary<string, PlanCraftCost> { ["CopperMiningPick"] = Bars(2) };
        // the scene: Grok [smelt take CopperBar 2 @Furnace → craft CopperMiningPick]; Claude took the furnace's output first — the take is empty
        var take = S("smelt", "CopperBar", 2, Furnace, "take"); var craft = S("craft", "CopperMiningPick", 1, Bench);
        var plan = new List<PlanStep> { take, craft };
        var rest = plan.GetRange(1, 1);
        // ① enough without it (2 in the bag already)
        var wA = World(new Dictionary<string, int> { ["CopperBar"] = 2 }, crafts);
        Program.Check(AIPlanShare.EmptyTake("CopperBar", AIPlanMaterials.Walk(rest, wA, 1)) == AIPlanShare.EmptyNext.Enough,
            "SPE R5 ①: the craft after the empty take has its 2 in the bag — the take is passed over empty (not done), the craft starts");
        // ② short; a chest in the base holds 4 (out of the bench's range) → a take before the craft (the step that uses the result), the empty take passed over
        var wB = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 0 }, crafts); wB.Chests.Add(new PlanChest { Key = "10,10", X = 10, Y = 10, Items = { ["CopperBar"] = 4 } });
        var walkB = AIPlanMaterials.Walk(rest, wB, 1);
        var fB = AIPlanMaterials.Fill(rest, wB, 0, 1);
        Program.Check(AIPlanShare.EmptyTake("CopperBar", walkB) == AIPlanShare.EmptyNext.Short && AIPlanShare.EmptyFilled("CopperBar", fB) && fB.Inserts.Count == 1 && ReferenceEquals(fB.Inserts[0].before, craft) && fB.Inserts[0].steps[0].Text == "take CopperBar 2 chest:10,10",
            "SPE R5 ②: short of the bars — P2 puts 'take CopperBar 2 chest:10,10' before the craft (not before the take, so the empty take is not run again)");
        var q = new AIPlanQueue(); q.Set("llm:grok#40", plan);
        foreach (var ins in fB.Inserts) q.InsertBefore(q.IndexOf(ins.before), ins.steps, AIPlanShare.Prep);
        var nx = q.Advance();
        Program.Check(q.Index == 1 && nx.Text == "take CopperBar 2 chest:10,10" && q.KindOf(nx) == "prep" && ReferenceEquals(q.Rest()[0], craft),
            "SPE R5 ②: in the queue — the take passed over, the chest take next, then the craft");
        // ③ nothing fills it → blocked (P3 with the empty words)
        var wC = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 0 }, crafts);
        var fC = AIPlanMaterials.Fill(rest, wC, 0, 1);
        Program.Check(AIPlanShare.EmptyTake("CopperBar", AIPlanMaterials.Walk(rest, wC, 1)) == AIPlanShare.EmptyNext.Short && !AIPlanShare.EmptyFilled("CopperBar", fC),
            "SPE R5 ③: no bars, no ore, no chest — not filled: the step ends blocked and goes to P3 with the empty words");
        // ore at hand → put + take before the craft (a smelt pair of its own)
        var wD = World(new Dictionary<string, int> { ["CopperBar"] = 0, ["CopperOre"] = 5 }, crafts);
        var fD = AIPlanMaterials.Fill(rest, wD, 0, 1);
        Program.Check(AIPlanShare.EmptyFilled("CopperBar", fD) && fD.Inserts[0].steps.Count == 2 && fD.Inserts[0].steps[0].Mode == "put" && ReferenceEquals(fD.Inserts[0].before, craft),
            "SPE R5 ②: ore in the bag — smelt put + take of its own go before the craft");
        // no later step uses the result: the take was the point → blocked as it is
        Program.Check(AIPlanShare.EmptyTake("CopperBar", AIPlanMaterials.Walk(new List<PlanStep> { S("gather", "Wood", 10) }, wA, 1)) == AIPlanShare.EmptyNext.NoUse
            && AIPlanShare.EmptyTake("CopperBar", AIPlanMaterials.Walk(new List<PlanStep>(), wA, 1)) == AIPlanShare.EmptyNext.NoUse,
            "SPE R5: no later step uses the result (or the take was last) — no pass-over, blocked as it is");
        // a take with no count goes the same way (the later step's use decides)
        Program.Check(AIPlanShare.EmptyTake("CopperBar", AIPlanMaterials.Walk(rest, wA, 1)) == AIPlanShare.EmptyNext.Enough, "SPE R5: a take with no count — the same (the later step's use decides)");
        // the wiring (AST): R5 before C5 before EndBlocked; craftscript & share.empty guards
        var ps = RoslynRules.Parse("AIPlanner.Share.cs");
        var bc = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        bool blkOrder = RoslynRules.OrderOk(bc,
            n => RoslynRules.CallSpan(n, "AIPlanner.EmptyTakeRecheck"),
            n => RoslynRules.CallSpan(n, "AIPlanner.BlockedRecheck"),
            n => RoslynRules.CallSpan(n, "AIGoals.EndBlocked"));
        Program.Check(blkOrder && !RoslynRules.HasMemberAccess(bc, "AISmeltRules.TakeEmptyHead"),
            "SPE AST wiring: blocked path orders EmptyTakeRecheck -> BlockedRecheck -> EndBlocked without TakeEmptyHead");
        var emptyRecheck = RoslynRules.FindMethod(ps, "EmptyTakeRecheck", "AIPlanner");
        Program.Check(!RoslynRules.HasMemberAccess(emptyRecheck, "AITestSwitches.CraftScript")
            && RoslynRules.HasMemberAccess(emptyRecheck, "AITestSwitches.ShareEmpty")
            && RoslynRules.HasCall(emptyRecheck, "S._emptyUsed.Add")
            && RoslynRules.HasCall(emptyRecheck, "AIGoals.EndIn")
            && RoslynRules.HasMemberAccess(emptyRecheck, "StepPath.EmptyPass")
            && RoslynRules.HasCall(emptyRecheck, "S.Plan.InsertFill")
            && RoslynRules.HasMemberAccess(sr, "StepPath.EmptyPass"),
            "SPE AST wiring: EmptyTakeRecheck checks CraftScript/ShareEmpty/_emptyUsed, calls EndIn(EmptyPass) and InsertFill; StepResult marks _shareWalkDirty on EmptyPass");
    }

    // ---- SPQ: the queue commit (R1 · R3 hooks, G1 · G2 · G5)
    public static void RunQueue()
    {
        // G2: the kinds of the steps code put in; the old InsertBefore is prep; Set / Clear / ForgetStopped empty them
        var q = new AIPlanQueue();
        var take = S("smelt", "CopperBar", 0, "station:Furnace@2,1", "take"); var craft = S("craft", "CopperMiningPick", 1, "station:CopperWorkbench@3,0");
        q.Set("llm:grok#12", new List<PlanStep> { take, craft });
        var prep = S("take", "CopperBar", 2, "chest:-2,1"); var dep = S("store", "CopperBar", 3, "chest:-2,1"); var tidy = S("store", "Wood", 0, "chest:-2,1");
        q.InsertBefore(0, new List<PlanStep> { prep });
        q.InsertBefore(q.IndexOf(take) + 1, new List<PlanStep> { dep }, AIPlanShare.Deposit);
        q.InsertBefore(q.Count, new List<PlanStep> { tidy }, AIPlanShare.Tidy);
        Program.Check(q.KindOf(prep) == "prep" && q.KindOf(dep) == "deposit" && q.KindOf(tidy) == "tidy" && q.KindOf(take) == null && q.ByCode.Count == 3 && q.Index == 0 && ReferenceEquals(q.Current, prep),
            "SPQ G2: code steps carry their kind (prep as before for the old InsertBefore, deposit, tidy); the answer's own have none; ByCode keeps them all");
        string rep = q.ReportJson(Esc);
        Program.Check(rep.Contains("\"now\":\"take CopperBar 2 chest:-2,1\"") && rep.Contains("\"store CopperBar 3 chest:-2,1 (코드: 맡기기)\"") && rep.Contains("\"store Wood chest:-2,1 (코드: 정리)\"") && rep.Contains("\"craft CopperMiningPick 1 station:CopperWorkbench@3,0\""),
            "SPQ G2 · N6: the report marks a deposit / tidy step '(코드: 맡기기|정리)'; prep and the answer's steps as before: " + rep);
        var q0 = new AIPlanQueue(); q0.Set("llm:grok#12", new List<PlanStep> { S("smelt", "CopperBar", 0, "station:Furnace@2,1", "take"), S("craft", "CopperMiningPick", 1, "station:CopperWorkbench@3,0") });
        Program.Check(q0.ReportJson(Esc) == "{\"step\":1,\"of\":2,\"now\":\"smelt CopperBar station:Furnace@2,1 mode=take\",\"next\":[\"craft CopperMiningPick 1 station:CopperWorkbench@3,0\"]}",
            "SPQ: a plan with no code step reports the same bytes as before: " + q0.ReportJson(Esc));
        q.Stop("멈춤");
        Program.Check(q.ReportJson(Esc).Contains("(코드: 맡기기)") && q.KindOf(dep) == "deposit", "SPQ: a stopped plan's left steps keep their marks (stopped.left), the kinds kept with the objects");
        q.ForgetStopped();
        Program.Check(q.CodeKind.Count == 0 && q.ByCode.Count == 0, "SPQ: ForgetStopped takes the stopped plan's kinds out with ByCode");
        q.Set("llm:grok#13", new List<PlanStep> { S("gather", "Wood", 10) }); q.InsertBefore(1, new List<PlanStep> { S("store", "Wood", 0) }, AIPlanShare.Tidy);
        q.Set("llm:grok#14", new List<PlanStep> { S("gather", "Wood", 10) });
        Program.Check(q.CodeKind.Count == 0, "SPQ: Set empties the kinds (a new plan starts with none)");

        // R1: soft failure — the step only is passed over (never C5, never P3); the last one ends the plan as done
        Program.Check(AIPlanShare.Soft("deposit") && AIPlanShare.Soft("tidy") && !AIPlanShare.Soft("prep") && !AIPlanShare.Soft(null)
            && AIPlanShare.AfterSoft(true) == AIPlanShare.SoftNext.NextStep && AIPlanShare.AfterSoft(false) == AIPlanShare.SoftNext.PlanDone,
            "SPQ R1: deposit / tidy are soft (prep keeps C5 / P3); a soft failure goes on to the next step, or ends the plan as done when it was the last");
        var softR = AIStepResult.Decide(new StepEndIn { Path = StepPath.SoftFail, Step = "store CopperBar 3 chest:-2,1" + AIPlanShare.ReportMark("deposit"), InPlan = true, PlanAt = 2, PlanOf = 3, Detail = "맡기기 건너뜀 — 시작할 수 없음 — 상자 chest:-2,1에 빈 칸 없음" });
        string ev = AIStepResult.EventLine(softR, false);
        Program.Check(ev == "계획 2/3단계 막힘 · 건너뜀: store CopperBar 3 chest:-2,1 (코드: 맡기기)" && softR.GoesOn && softR.Trigger == null && AIStepResult.WhyEnded(softR, 0).Contains("빈 칸 없음"),
            "SPQ G6: a soft step passed over: one event line (막힘 · 건너뜀, the code mark; no trigger, the plan goes on), its reason in why_ended: " + ev);
        // the real scene (맡기기 store 실패): [smelt take → (deposit) → craft] — the deposit fails to start, the craft goes on
        var p = new AIPlanQueue(); var t1 = S("smelt", "CopperBar", 2, "station:Furnace@-1,-3", "take"); var c1 = S("craft", "CopperMiningPick", 1, "station:CopperWorkbench@-4,-1");
        p.Set("llm:grok#30", new List<PlanStep> { t1, c1 });
        if (AIPlanShare.DepositAfter(true, p.KindOf(p.Current))) p.InsertBefore(p.Index + 1, new List<PlanStep> { S("store", "CopperBar", 4, "chest:-2,1") }, AIPlanShare.Deposit);
        var dStep = p.Advance(); bool soft = AIPlanShare.Soft(p.KindOf(dStep));
        var next = soft && AIPlanShare.AfterSoft(p.HasNext) == AIPlanShare.SoftNext.NextStep ? p.Advance() : null;
        Program.Check(soft && ReferenceEquals(next, c1) && p.Active && p.StoppedWhy == null,
            "SPQ R1 scene: take 2 → deposit store (Claude's 4) cannot start (chest full) → passed over, the craft starts; the plan never stops for a step the upper LLM did not write");
        var p2 = new AIPlanQueue(); var g2 = S("craft", "CopperHelm", 1, "station:CopperAnvil@-4,-1"); p2.Set("llm:claude#7", new List<PlanStep> { g2 });
        bool t1ok = AIPlanShare.T1(true, p2.HasNext, true, p2.KindOf(p2.Current));
        Program.Check(t1ok && p2.Count == 1 && AIPlanShare.T1(true, false, true, AIPlanShare.Tidy)
            && !AIPlanShare.T1(true, false, false, null) && !AIPlanShare.T1(false, false, true, null) && !AIPlanShare.T1(true, true, true, null),
            "SPQ T1: final steps at base trigger gear review, including an explicit tidy");
        Program.Check(!AIPlanShare.DepositAfter(true, "deposit") && !AIPlanShare.DepositAfter(true, "tidy") && AIPlanShare.DepositAfter(true, "prep") && AIPlanShare.DepositAfter(true, null) && !AIPlanShare.DepositAfter(false, null),
            "SPQ G1: the deposit goes after a step that ended well, never after a deposit / tidy itself (no loop on a ledger it could not empty)");
        // G5 · R3 2a: before a step that leaves the base, once per step object; not before follow, a code deposit / tidy, nor in a host-answer plan
        var seen = new HashSet<PlanStep>(); var gather = S("gather", "CopperOre", 20); var follow = S("follow", null);
        Program.Check(AIPlanShare.BeforeStep(gather, null, false, seen) && !AIPlanShare.BeforeStep(gather, null, false, seen) && !AIPlanShare.BeforeStep(follow, null, false, seen)
            && !AIPlanShare.BeforeStep(S("gather", "Wood", 5), null, true, seen) && !AIPlanShare.BeforeStep(S("store", "Wood"), "tidy", false, seen) && !AIPlanShare.BeforeStep(S("store", "Wood"), "deposit", false, seen),
            "SPQ G5: the T2 / owed deposit before a step — once per step object (M5), never before follow, a code deposit / tidy, or in a plan answering the host's own words");
        Program.Check(AIPlanShare.LeavesBase(S("explore", null), 0, 0, 12) && AIPlanShare.LeavesBase(S("gather", "CopperOre", 10), 0, 0, 12) && !AIPlanShare.LeavesBase(S("gather", "Wood", 10, "tile:3,4"), 0, 0, 12)
            && AIPlanShare.LeavesBase(S("goto", null, 0, "tile:40,2"), 0, 0, 12) && !AIPlanShare.LeavesBase(S("goto", null, 0, "station:Furnace@2,1"), 0, 0, 12) && !AIPlanShare.LeavesBase(S("goto", null, 0, "host"), 0, 0, 12)
            && AIPlanShare.LeavesBase(S("recover_grave", null), 0, 0, 12) && !AIPlanShare.LeavesBase(S("craft", "CopperHelm", 1, "station:CopperAnvil@40,0"), 0, 0, 12),
            "SPQ T2: what leaves the base — explore, a gather unless its where is inside, a goto / grave outside; a craft / store never");
        Program.Check(AIPlanShare.TileOf("station:Furnace@-1,-3", out int x, out int y) && x == -1 && y == -3 && AIPlanShare.TileOf("chest:-2,1", out x, out y) && x == -2 && y == 1 && AIPlanShare.TileOf("3,4", out x, out y) && !AIPlanShare.TileOf("host", out x, out y),
            "SPQ: the tile a where names (station@, chest:, tile:, x,y)");

        // R3 2b: the idle work's owed deposit at the base goes first; outside none; a failed one rests
        var P = IdleWorkParams.Default;
        var st = new IdleWorkState(); st.Start("멈춤", 0f);
        var f = new IdleFacts { InBase = true, InBag = i => i == "CopperBar" ? 6 : 1, WaitRow = 1 };
        f.Deposits.Add(("CopperBar", 4, "chest:-2,1", -1));
        var d = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "deposit" && d.Item == "CopperBar" && d.DepositCount == 4 && d.DepositWhere == "chest:-2,1" && d.Line == "IDLE inbase=y by=base action=deposit CopperBar",
            "SPQ R3 2b: at the base the owed deposit goes first: " + d.Line);
        st.DepositRunning = true;
        Program.Check(AIIdleWork.Decide(st, f, P).Action == "wait", "SPQ R3 2b: a deposit in flight is not picked again");
        st.DepositEnded(false, 10f, P); f.Now = 20f;
        var dr = AIIdleWork.Decide(st, f, P); f.Now = 10f + P.GiveFailRestSeconds;
        Program.Check(dr.Action == "wait" && AIIdleWork.Decide(st, f, P).Action == "deposit", "SPQ R3 2b: a failed deposit rests 45 s (the ledger keeps it), then it is tried again");
        f.InBase = false;
        Program.Check(AIIdleWork.Decide(st, f, P).Action != "deposit", "SPQ R3 2b: outside the base no deposit (the planner gives none there either)");

        // the wiring (AIPlanner, AST): where each hook sits
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var pm = RoslynRules.Parse("AIPlanner.Materials.cs");
        var ps = RoslynRules.Parse("AIPlanner.Share.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var settle = RoslynRules.FindMethod(sr, "Settle", "AIPlanner");
        bool settleOrder = RoslynRules.OrderOk(settle,
            n => RoslynRules.CallSpan(n, "AIShare.OwedStoreEnded"),
            n => RoslynRules.CallSpan(n, "DoneSide"),
            n => RoslynRules.CallSpan(n, "RunSteps"));
        Program.Check(settleOrder && RoslynRules.HasCall(sr, "ShareAfterDone"), "SPQ G1 AST wiring: OwedStoreEnded -> DoneSide -> RunSteps in Settle, ShareAfterDone wired");
        bool softOrder = RoslynRules.OrderOk(sr,
            n => RoslynRules.CallSpan(n, "SoftSide"),
            n => RoslynRules.CallSpan(n, "HoldNow"));
        Program.Check(softOrder && AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Soft = true }).Path == StepPath.SoftFail,
            "SPQ R1 AST wiring: SoftSide before HoldNow in StepResult");
        const string beforeGoal = "advance share defer-store chest-store route-store owed-store check-store-dirty ";
        Program.Check(PlannerStartScene.Run("next", "soft") == beforeGoal + "skip-store"
            && PlannerStartScene.Run("next", "reject") == beforeGoal + "fill-unavailable fail-unavailable",
            "SPQ G5 · R1: a soft rejection skips the step, a hard rejection attempts C5 before reporting failure");
        Program.Check(PlannerStartScene.Run("current", "soft") == "chest-store route-store owed-store check-store-clean skip-store"
            && RoslynRules.HasCall(RoslynRules.FindMethod(pm, "BlockedRecheck", "AIPlanner"), "AIPlanShare.Soft"),
            "SPQ R1 AST wiring: StartCurrentStep fails a soft step softly; BlockedRecheck checks AIPlanShare.Soft");
        bool setOrder = RoslynRules.OrderOk(pl,
            n => RoslynRules.CallSpan(n, "S.Plan.Set"),
            n => RoslynRules.CallSpan(n, "AIShare.BindShown"),
            n => RoslynRules.CallSpan(n, "ReceiveFill"),
            n => RoslynRules.CallSpan(n, "ShareSetFront"));
        Program.Check(setOrder, "SPQ AST wiring: S.Plan.Set -> AIShare.BindShown -> ReceiveFill -> ShareSetFront");
        var shareAfterDone = RoslynRules.FindMethod(ps, "ShareAfterDone", "AIPlanner");
        var shareSetFront = RoslynRules.FindMethod(ps, "ShareSetFront", "AIPlanner");
        Program.Check(RoslynRules.HasCall(ps, "AIShare.TidyFailed") && RoslynRules.HasMemberAccess(ps, "StepPath.SoftFail")
            && RoslynRules.HasMemberAccess(shareAfterDone, "AIPlanShare.Tidy") && RoslynRules.HasMemberAccess(shareAfterDone, "AIPlanShare.Deposit")
            && !RoslynRules.HasMemberAccess(shareAfterDone, "AITestSwitches.CraftScript")
            && !RoslynRules.HasMemberAccess(shareSetFront, "AITestSwitches.CraftScript"),
            "SPQ AST wiring: TidyFailed, SoftFail, tidy result and deposit insert in ShareAfterDone, not gated by CraftScript (G8)");
    }

    // ---- SPD: impl-6 — the craft button draws the bag first (공용 검수 impl-2 B-2): deposit first, and the queue hook
    // the press site's material list as AICraft.DepositFirstCalls builds it: owed only when AIShare.MustDepositBeforeUse says the press reaches it
    static List<(string item, int need, long bag, int owed)> Costs(ShareRegistry reg, string me, params (string item, int need, long bag)[] xs)
    {
        var l = new List<(string, int, long, int)>();
        foreach (var x in xs) { int o = reg.OwedForOthers(me, x.item); l.Add((x.item, x.need, x.bag, AIShareRules.MustDepositBeforeUse(x.need, (int)x.bag, o) ? o : 0)); }
        return l;
    }
    public static void RunDepositFirst()
    {
        // the scene: Grok took 6 CopperBar out of the furnace, 4 of them Claude's (owed to Claude, to go to the shared chest); Grok's
        // plan crafts at the anvil — the button takes the bag first, so any press past the bag's free 2 uses Claude's bars
        var reg = new ShareRegistry();
        reg.AddOwed("Grok", "CopperBar", 4, "Claude", "chest:-2,1", "Claude 몫", 1000);
        int helm = AIPlanShare.CraftCallsBeforeDeposit(1, Costs(reg, "Grok", ("CopperBar", 4, 6)), out string helmItem);
        string text = AIPlanShare.CraftDepositFirstText("CopperBar", 6, 4);
        Program.Check(helm == 0 && helmItem == "CopperBar" && text.StartsWith("공용: 가방의 CopperBar 6개 중 4개는 남의 몫(맡길 것)") && AIPlanShare.FirstItem(text, new[] { "Wood", "CopperBar" }) == "CopperBar",
            "SPD B-2 scene: CopperHelm needs 4 bars, the bag 6 of which 4 are Claude's — not pressed, deposit first: " + text);
        // a press of 8 calls of 1 bar each: the bag's free 2 make 2 calls (the rest after the deposit)
        int wire = AIPlanShare.CraftCallsBeforeDeposit(8, Costs(reg, "Grok", ("CopperBar", 8, 6)), out string wireItem);
        Program.Check(wire == 2 && wireItem == "CopperBar", "SPD B-2: 8 calls of 1 bar, the bag's free part 2 — 2 calls pressed: " + wire);
        // the free part covers the press: as before (no cut); a material nobody's share is in: as before; the least over the materials
        int ok = AIPlanShare.CraftCallsBeforeDeposit(2, Costs(reg, "Grok", ("CopperBar", 2, 6), ("Wood", 4, 4)), out string okItem);
        reg.AddOwed("Grok", "Wood", 5, "Claude", "", "", 1000);
        int two = AIPlanShare.CraftCallsBeforeDeposit(4, Costs(reg, "Grok", ("CopperBar", 4, 6), ("Wood", 8, 8)), out string twoItem);
        Program.Check(ok == 2 && okItem == null && two == 1 && twoItem == "Wood",
            $"SPD B-2: the bag's free part covers the press — pressed as it was; two materials: the fewest calls (bars 2 of 4, wood 1 of 4 — wood): {two} {twoItem}");
        // alone (no other AI member: nothing owed to another) — every count as before; surplus I carry (no owner) is mine to use
        var alone = new ShareRegistry(); alone.AddOwed("Grok", "CopperBar", 3, "", "chest:-2,1", "남는 것", 1000);
        int a = AIPlanShare.CraftCallsBeforeDeposit(5, Costs(alone, "Grok", ("CopperBar", 5, 5)), out string aItem);
        Program.Check(a == 5 && aItem == null && AIPlanShare.CraftCallsBeforeDeposit(3, null, out _) == 3 && AIPlanShare.CraftCallsBeforeDeposit(0, Costs(reg, "Grok", ("CopperBar", 4, 6)), out _) == 0,
            "SPD B-2 alone: nothing owed to another (surplus only) — the press as before");
        // AST wiring: ExactCandidate & Stale order ReadRecipe -> DepositFirstCalls -> ShareDrawShort; CraftMaterialFacts blocks on DepositFirstCalls
        var ac = RoslynRules.Parse("AICraft.cs");
        var bc = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var exactCand = RoslynRules.FindMethod(ac, "ExactCandidate", "AICraft", 6);
        var staleMethod = ac.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "Stale" && m.ParameterList.Parameters.Count == 3 && m.ParameterList.Parameters[2].Type.ToString() == "AICraftSelection");
        var depCallsMethod = RoslynRules.FindMethod(ac, "DepositFirstCalls", "AICraft");
        bool exactDepOrder = RoslynRules.OrderOk(exactCand,
            n => RoslynRules.CallSpan(n, "ReadRecipe"),
            n => RoslynRules.CallSpan(n, "DepositFirstCalls"),
            n => RoslynRules.CallSpan(n, "ShareDrawShort"));
        bool staleDepOrder = RoslynRules.OrderOk(staleMethod,
            n => RoslynRules.CallSpan(n, "ReadRecipe"),
            n => RoslynRules.CallSpan(n, "DepositFirstCalls"),
            n => RoslynRules.CallSpan(n, "ShareDrawShort"));
        Program.Check(exactDepOrder && staleDepOrder
            && RoslynRules.HasCall(depCallsMethod, "AIShare.MustDepositBeforeUse")
            && RoslynRules.HasCall(depCallsMethod, "AIShare.DepositFirst")
            && !RoslynRules.HasMemberAccess(depCallsMethod, "AITestSwitches.CraftScript")
            && RoslynRules.HasCall(bc, "AICraft.DepositFirstCalls"),
            "SPD B-2 AST wiring: ExactCandidate & Stale order ReadRecipe->DepositFirstCalls->ShareDrawShort; DepositFirstCalls checks MustDepositBeforeUse/DepositFirst (no switch); CraftScript calls DepositFirstCalls");

        // the queue hook, the scene: [smelt take 6 → craft CopperHelm] — the craft runs, its press stops for Claude's 4 in the bag
        // (deposit first wanted) → the owed deposit goes in before the running craft, then the craft starts again (the same step)
        var q = new AIPlanQueue(); var take = S("smelt", "CopperBar", 6, Furnace, "take"); var craft = S("craft", "CopperHelm", 1, Anvil);
        q.Set("llm:grok#40", new List<PlanStep> { take, craft }); q.Advance();
        var used = new HashSet<PlanStep>();
        bool go = AIPlanShare.DepositFirstBefore(true, q.Current, q.KindOf(q.Current), false, used);
        var dep = S("store", "CopperBar", 4, "chest:-2,1");
        if (go) { used.Add(q.Current); q.InsertBefore(q.Index, new List<PlanStep> { dep }, AIPlanShare.Deposit); }
        var running = q.Current; string rep = q.ReportJson(Esc);
        var after = q.Advance();
        Program.Check(go && ReferenceEquals(running, dep) && q.KindOf(dep) == "deposit" && rep.Contains("\"now\":\"store CopperBar 4 chest:-2,1 (코드: 맡기기)\"") && ReferenceEquals(after, craft) && q.Active
            && !AIPlanShare.DepositFirstBefore(true, craft, q.KindOf(craft), false, used),
            "SPD queue scene: the deposit (kind deposit, marked in the report) goes before the running craft; after it the craft starts again — once per step (no second insert)");
        // a deposit that cannot start fails softly (the craft goes on: its own block path then); not before a code deposit / tidy, during
        // the give-first or a pause, nor when nothing is wanted
        Program.Check(AIPlanShare.Soft(q.KindOf(dep)) && AIPlanShare.AfterSoft(true) == AIPlanShare.SoftNext.NextStep
            && !AIPlanShare.DepositFirstBefore(true, dep, "deposit", false, null) && !AIPlanShare.DepositFirstBefore(true, take, "tidy", false, null)
            && !AIPlanShare.DepositFirstBefore(true, take, null, true, null)
            && !AIPlanShare.DepositFirstBefore(false, take, null, false, null) && AIPlanShare.DepositFirstBefore(true, take, null, false, null),
            "SPD queue: a deposit failing softly passes on to the step; no hook before a code step, in the give-first, in a pause, or with nothing wanted");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var ps = RoslynRules.Parse("AIPlanner.Share.cs");
        var depRecheck = RoslynRules.FindMethod(ps, "DepositFirstRecheck", "AIPlanner");
        var depStep = RoslynRules.FindMethod(ps, "DepositFirstStep", "AIPlanner");
        var plannerTick = RoslynRules.FindMethod(pl, "Tick", "AIPlanner");
        bool tickOrder = RoslynRules.OrderOk(plannerTick,
            n => RoslynRules.CallSpan(n, "StartCurrentStep"),
            n => RoslynRules.CallSpan(n, "DepositFirstRecheck"),
            n => RoslynRules.CallSpan(n, "AIPlanRules.PlanOrphaned"));
        bool blkDepOrder = RoslynRules.OrderOk(bc,
            n => RoslynRules.CallSpan(n, "AIGoals.CheckDone"),
            n => RoslynRules.CallSpan(n, "AIPlanner.DepositFirstRecheck"),
            n => RoslynRules.CallSpan(n, "AIPlanner.EmptyTakeRecheck"));
        Program.Check(tickOrder && blkDepOrder
            && RoslynRules.HasCall(depRecheck, "AIShare.DepositFirstWanted") && RoslynRules.HasCall(depRecheck, "AtAnyBase")
            && RoslynRules.HasCall(depRecheck, "AIShare.DepositSteps") && RoslynRules.HasCall(depRecheck, "S.Plan.InsertBefore")
            && RoslynRules.HasCall(depRecheck, "StartCurrentStep") && RoslynRules.HasCall(depRecheck, "DepositFirstStep") && RoslynRules.HasCall(depStep, "AIPlanShare.DepositFirstBefore")
            && RoslynRules.CountCalls(pl, "S._depFirstUsed.Clear") >= 2,
            "SPD queue AST wiring: tick & blocked hook order, DepositFirstRecheck calls Wanted/AtAnyBase/DepositSteps/InsertBefore/StartCurrentStep, _depFirstUsed cleared on new plan");

        // 검수 7-5 (combat): the scene — Grok steps into the base swinging at a slime while the craft's deposit first is wanted. The tick's
        // hook waits (it would cut the goal and stop the body mid-swing); the once-per-step is not used up, so after the fight it goes in
        var used2 = new HashSet<PlanStep>(); var craft2 = S("craft", "CopperHelm", 1, Anvil);
        bool fightTick = AIPlanShare.DepositFirstBefore(true, craft2, null, false, used2) && !AIPlanShare.DepositFirstDefer(AIPlanShare.FromTick, true);
        bool afterFight = AIPlanShare.DepositFirstBefore(true, craft2, null, false, used2) && !AIPlanShare.DepositFirstDefer(AIPlanShare.FromTick, false);
        Program.Check(!fightTick && afterFight && used2.Count == 0 && !AIPlanShare.DepositFirstDefer(AIPlanShare.FromBlocked, true) && AIPlanShare.FromTick == "tick" && AIPlanShare.FromBlocked == "blocked",
            "SPD 검수 7-5 combat: in a fight the tick's hook waits (once per step not used up) and goes in after it; the ① blocked branch is not deferred");
        bool deferOrder = RoslynRules.OrderOk(depRecheck,
            n => RoslynRules.CallSpan(n, "DepositFirstStep"),
            n => RoslynRules.CallSpan(n, "AIPlanShare.DepositFirstDefer"),
            n =>
            {
                var a = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(x => RoslynRules.Compact(x.Left) == "S._depFirstAt");
                return a == null ? -1 : a.SpanStart;
            },
            n => RoslynRules.CallSpan(n, "S._depFirstUsed.Add"));
        Program.Check(deferOrder, "SPD 검수 7-5 AST wiring: DepositFirstStep (DepositFirstBefore) -> DepositFirstDefer -> S._depFirstAt -> S._depFirstUsed.Add");

        // 검수 7-5 (the facts mark)
        var reg3 = new ShareRegistry(); reg3.AddOwed("Grok", "CopperBar", 4, "Claude", "chest:-2,1", "Claude 몫", 1000);
        bool wholeShort = 6 + 0 < 12, oneByCount = 6 + 0 >= 4;
        int oneCall = AIPlanShare.CraftCallsBeforeDeposit(1, Costs(reg3, "Grok", ("CopperBar", 4, 6)), out string oneItem);
        var matFacts = RoslynRules.FindMethod(bc, "CraftMaterialFacts", "AIBrain");
        bool markNotDisabled = !matFacts.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Any(inv => RoslynRules.MatchesCall(inv, "AICraft.DepositFirstCalls") && inv.ArgumentList.Arguments.Count >= 3
                && RoslynRules.Compact(inv.ArgumentList.Arguments[2].Expression) == "false");
        Program.Check(wholeShort && oneByCount && oneCall == 0 && oneItem == "CopperBar"
            && RoslynRules.HasCall(matFacts, "AICraft.DepositFirstCalls") && markNotDisabled
            && RoslynRules.HasCall(depCallsMethod, "AIShare.DepositFirst"),
            "SPD 검수 7-5 facts AST: CraftMaterialFacts calls DepositFirstCalls with mark enabled");
    }

    // ---- SPK: impl-6 — the reach of things: one chest range (6-5 3), B② outside the base (R-a), the idle work's ore range (R-b)
    public static void RunReach()
    {
        // 6-5 3: the craft button's chests and the shared side's NearShared are one constant (a change of one cannot split them)
        var ac = RoslynRules.Parse("AICraft.cs");
        var sh = RoslynRules.Parse("AIShare.WorldBoard.cs");
        var rangeDecl = ac.DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.ValueText == "CraftChestRange");
        bool rangeMatch = rangeDecl?.Initializer?.Value != null && RoslynRules.HasMemberAccess(rangeDecl.Initializer.Value, "AISmeltRules.ChestRange");
        Program.Check(rangeMatch && RoslynRules.HasCall(sh, "AIShareRules.InRadius") && RoslynRules.HasMemberAccess(sh, "AISmeltRules.ChestRange") && AISmeltRules.ChestRange == 10f,
            "SPK 6-5 3 AST: AICraft.CraftChestRange and AIShare.WorldBoard.InRadius share AISmeltRules.ChestRange (10 tiles)");

        // R-a, the scene: Grok works at an outpost 60 tiles out; the nearest furnace it knows is there (empty, share 0). The team's
        // ranking has only base furnaces — an idle one I know would come first and P2's put / take would go there and back
        Func<int, int, bool> inBase = (x, y) => AIShareRules.InRadius(x, y, 0, 0, AIShareRules.BaseChestRadius);
        string outpost = "station:Furnace@60,2", baseIdle = "station:Furnace@6,2", baseBusy = "station:Furnace@-1,-3";
        var mine = new HashSet<string> { outpost, baseIdle, baseBusy };
        var ranked = new List<string> { baseIdle, baseBusy };   // RankForSmelt's order of the base stations (the outpost is not a candidate)
        bool outRank = AIPlanShare.RankFromNearest(outpost, inBase);
        string outPick = outRank ? AIPlanShare.PickSmeltStation(ranked, outpost, mine.Contains) : null;
        Program.Check(!outRank && outPick == null && AIPlanShare.PickSmeltStation(ranked, outpost, mine.Contains) == baseIdle,
            "SPK R-a scene: the nearest furnace is the outpost's (outside the shared base) — kept (no round trip to the base furnace the ranking alone would pick)");
        Program.Check(AIPlanShare.RankFromNearest(baseBusy, inBase) && AIPlanShare.PickSmeltStation(ranked, baseBusy, mine.Contains) == baseIdle && AIPlanShare.RankFromNearest("host", inBase) && AIPlanShare.RankFromNearest(outpost, null),
            "SPK R-a: the nearest known furnace in the base — the ranking as before (the busy one gives way to the idle one); a key with no tile as before");
        var smeltRanked = RoslynRules.FindMethod(RoslynRules.Parse("AIPlanner.Share.cs"), "SmeltRanked", "AIPlanner");
        bool rankOrder = RoslynRules.OrderOk(smeltRanked,
            n => RoslynRules.CallSpan(n, "AIPlanShare.TeamOn"),
            n => RoslynRules.CallSpan(n, "AIPlanShare.RankFromNearest"),
            n => RoslynRules.CallSpan(n, "AIShareBoard.RankForSmelt"));
        Program.Check(rankOrder, "SPK R-a AST wiring: SmeltRanked orders TeamOn -> RankFromNearest -> RankForSmelt");

        // R-b, the scene (craftbase-1 s1 kind): the plan stopped at (-79,33) outside the base; single ore walls along the tunnel. The
        // idle work mines the near one; standing farther on, the next nearest ore lies 14 tiles from where it started — not picked (it stands)
        var P = IdleWorkParams.Default;
        IdleRow Ore(int x, int y, float dist) => new IdleRow { Kind = "mine", Key = $"mine:{x},{y}", Item = "CopperOre", Members = 1, OreWalls = 1, Dist = dist, HasTile = true, X = x, Y = y };
        var st = new IdleWorkState(); st.Start("멈춤", 0f);
        st.NoteHome(-79, 33); st.NoteHome(-60, 33);   // the first look only
        var rows1 = new List<IdleRow> { Ore(-74, 33, 5f), Ore(-64, 33, 15f), new IdleRow { Kind = "wait", Key = "wait" } };
        var f1 = new IdleFacts { InBase = false, InBag = i => 0, WaitRow = 2, Now = 1f }; foreach (var o in AIIdleWork.OreRows(rows1, st, 1f, P)) f1.Ores.Add(o);
        var d1 = AIIdleWork.Decide(st, f1, P); int far1 = st.FarOres;
        // after mining on to (-72,33): the ores in view now are 14 and 17 tiles from the start
        var rows2 = new List<IdleRow> { Ore(-65, 33, 7f), Ore(-62, 33, 10f), new IdleRow { Kind = "wait", Key = "wait" } };
        var f2 = new IdleFacts { InBase = false, InBag = i => 0, WaitRow = 2, Now = 30f }; foreach (var o in AIIdleWork.OreRows(rows2, st, 30f, P)) f2.Ores.Add(o);
        var d2 = AIIdleWork.Decide(st, f2, P);
        Program.Check(P.OreRangeTiles == 12f && st.HasHome && st.HomeX == -79 && d1.Action == "gather" && d1.Row == 0 && far1 == 1 && d2.Action == "wait" && d2.Row == 2 && st.FarOres == 2,
            $"SPK R-b scene: ores within 12 tiles of where the idle work started are mined; farther on (14, 17 tiles from the start) it stands: {d1.Line} / {d2.Line}");
        // no start noted (a look that did not note it) or a row with no tile: not limited; Start forgets the old start; OreRows without P as before
        var st2 = new IdleWorkState(); st2.NoteHome(0, 0); st2.Start("멈춤", 0f);
        var noTile = new List<IdleRow> { new IdleRow { Kind = "mine", Key = "mine:x", Item = "CopperOre", Members = 1, OreWalls = 1, Dist = 30f } };
        st.Start("다시 멈춤", 40f);
        Program.Check(!st2.HasHome && AIIdleWork.OreRows(rows2, st2, 0f, P).Count == 2 && !st.HasHome && AIIdleWork.OreRows(rows2, st, 41f, P).Count == 2
            && AIIdleWork.OreRows(noTile, st, 41f, P).Count == 1 && AIIdleWork.OreRows(rows1, null, 0f, P).Count == 2,
            "SPK R-b: no start noted (or noted before Start: not kept), a new Start, a row with no tile — not limited");
        var bc = RoslynRules.Parse("AIBrain.CraftScript.cs");
        bool idleOrder = RoslynRules.OrderOk(bc,
            n => RoslynRules.CallSpan(n, "st.NoteHome"),
            n => RoslynRules.CallSpan(n, "AIIdleWork.OreRows"));
        Program.Check(idleOrder && RoslynRules.HasAssignmentTo(bc, "HasTile"),
            "SPK R-b AST wiring: idle pick orders st.NoteHome -> AIIdleWork.OreRows and sets HasTile");

        // Craft far-chest P2 rules: anchor tile excludes 10-tile chests, CraftChestAllowed blocks outside-base return,
        // CraftBagFits blocks takes with no room for output, partial <1 call inserts 0 takes, multi-call inserts maxCalls.
        var torchCost = new PlanCraftCost { Costs = { ("Wood", 3) }, OutPerCall = 3 };
        var pickCost = new PlanCraftCost { Costs = { ("Wood", 2), ("CopperBar", 3) }, OutPerCall = 1 };
        var wAnchor = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "Torch" ? torchCost : it == "CopperMiningPick" ? pickCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (_, __) => (0, 0),
        };
        wAnchor.BagMaterial["Wood"] = 0; wAnchor.BagTotal["Wood"] = 0;
        wAnchor.Chests.Add(new PlanChest { Key = "5,0", X = 5, Y = 0, Items = { ["Wood"] = 9 } });
        var fNearOnly = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "Torch", 3, null) }, wAnchor);
        Program.Check(!fNearOnly.Inserted, "SPF craft far-chest: CraftAnchorTile excludes chests within 10 tiles when where is omitted");

        var wOutBase = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "Torch" ? torchCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (_, __) => (50, 50),
            CraftChestAllowed = (_, __) => false,
        };
        wOutBase.BagMaterial["Wood"] = 0; wOutBase.BagTotal["Wood"] = 0;
        wOutBase.Chests.Add(new PlanChest { Key = "0,0", X = 0, Y = 0, Items = { ["Wood"] = 9 } });
        var fOutBase = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "Torch", 3, "hand") }, wOutBase);
        Program.Check(!fOutBase.Inserted, "SPF craft far-chest: CraftChestAllowed blocks long-range base return when outside base");

        var wUnderOne = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "CopperMiningPick" ? pickCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (_, __) => (0, 0),
        };
        wUnderOne.BagMaterial["Wood"] = 0; wUnderOne.BagMaterial["CopperBar"] = 0;
        wUnderOne.Chests.Add(new PlanChest { Key = "15,0", X = 15, Y = 0, Items = { ["Wood"] = 2, ["CopperBar"] = 2 } });
        var fUnderOne = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "CopperMiningPick", 1, null) }, wUnderOne);
        Program.Check(!fUnderOne.Inserted, "SPF craft far-chest: missing 1 unit of a multi-material call inserts 0 takes (no wasted walk)");

        var wBagNoRoom = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "Torch" ? torchCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (_, __) => (0, 0),
            CraftBagFits = (_, __, ___) => false,
        };
        wBagNoRoom.BagMaterial["Wood"] = 0;
        wBagNoRoom.Chests.Add(new PlanChest { Key = "15,0", X = 15, Y = 0, Items = { ["Wood"] = 9 } });
        var fNoRoom = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "Torch", 3, null) }, wBagNoRoom);
        Program.Check(!fNoRoom.Inserted, "SPF craft far-chest: CraftBagFits=false blocks takes when bag lacks room for output");

        int observedOutCount = -1;
        var wMulti = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "Torch" ? torchCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (_, __) => (0, 0),
            CraftBagFits = (_, __, outCnt) => { observedOutCount = outCnt; return true; },
        };
        wMulti.BagMaterial["Wood"] = 0;
        wMulti.Chests.Add(new PlanChest { Key = "15,0", X = 15, Y = 0, Items = { ["Wood"] = 7 } });
        var fMultiShort = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "Torch", 9, null) }, wMulti);
        Program.Check(!fMultiShort.Inserted,
            "SPF craft far-chest: multi-call craft (3 calls wanted, 7 Wood in far chest) inserts 0 takes when full remaining calls cannot be met");
        wMulti.Chests[0].Items["Wood"] = 9;
        var fMultiFull = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "Torch", 9, null) }, wMulti);
        Program.Check(fMultiFull.Inserts.Count == 1 && fMultiFull.Inserts[0].steps.Count == 1 && fMultiFull.Inserts[0].steps[0].Do == "take" && fMultiFull.Inserts[0].steps[0].Count == 9 && observedOutCount == 9,
            $"SPF craft far-chest: multi-call craft inserts full 9 Wood take and passes total output count ({observedOutCount}) to CraftBagFits");

        // Mixed smelt (CopperOre -> CopperBar) + far-chest (Wood) craft succeeds end-to-end.
        var smeltBar = new PlanSmeltCost { Station = "station:Furnace@0,0", Input = "CopperOre", Per = 5, Seconds = 6f };
        var wMixed = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "CopperMiningPick" ? pickCost : null,
            Smelt = (outItem, _) => outItem == "CopperBar" ? smeltBar : null,
            CraftAnchorTile = (_, __) => (0, 0),
            CraftChestAllowed = (_, __) => true,
            CraftBagFits = (_, __, ___) => true,
        };
        wMixed.BagMaterial["Wood"] = 0; wMixed.BagMaterial["CopperBar"] = 0; wMixed.BagMaterial["CopperOre"] = 15;
        wMixed.Chests.Add(new PlanChest { Key = "15,0", X = 15, Y = 0, Items = { ["Wood"] = 2 } });
        var fMixed = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "CopperMiningPick", 1, "station:Workbench@0,0") }, wMixed);
        Program.Check(fMixed.Inserted && !fMixed.After.Short
            && fMixed.Steps.Exists(x => x.Do == "take" && x.Item == "Wood" && x.Count == 2)
            && fMixed.Steps.Exists(x => x.Do == "smelt" && x.Mode == "put" && x.Item == "CopperBar" && x.Count == 3)
            && fMixed.Steps.Exists(x => x.Do == "smelt" && x.Mode == "take" && x.Item == "CopperBar" && x.Count == 3),
            "SPF craft mixed smelt + far-chest: inserts both Wood take and CopperBar smelt put/take when combined stock meets full call");

        // Partial smelt + blocked/short far chest must not insert far-chest takes or bypass CraftChestAllowed.
        var wPartBlocked = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "CopperMiningPick" ? pickCost : null,
            Smelt = (outItem, _) => outItem == "CopperBar" ? smeltBar : null,
            CraftAnchorTile = (_, __) => (0, 0),
            CraftChestAllowed = (_, __) => false,
            CraftBagFits = (_, __, ___) => true,
        };
        wPartBlocked.BagMaterial["Wood"] = 0; wPartBlocked.BagMaterial["CopperBar"] = 0; wPartBlocked.BagMaterial["CopperOre"] = 5;
        wPartBlocked.Chests.Add(new PlanChest { Key = "15,0", X = 15, Y = 0, Items = { ["Wood"] = 2, ["CopperBar"] = 2 } });
        var fPartBlocked = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "CopperMiningPick", 1, "station:Workbench@0,0") }, wPartBlocked);
        Program.Check(!fPartBlocked.Steps.Exists(x => x.Do == "take"),
            "SPF craft partial smelt + disallowed far chest: emits zero far-chest takes (never falls through to legacy take)");

        // Prior take drains chest stock (walk.ChestRest), and uncommitted near shared budget prevents double counting.
        var wDrain = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "Torch" ? torchCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (_, __) => (0, 0),
            CraftBagFits = (_, __, ___) => true,
        };
        wDrain.BagMaterial["Wood"] = 0;
        wDrain.Chests.Add(new PlanChest { Key = "15,0", X = 15, Y = 0, Items = { ["Wood"] = 2 } });
        var fDrain = AIPlanMaterials.Fill(new List<PlanStep> { S("take", "Wood", 2, "chest:15,0"), S("craft", "Torch", 3, null) }, wDrain);
        Program.Check(!fDrain.Inserted,
            "SPF craft ChestRest: prior take emptying chest 15,0 leaves 0 Wood for subsequent craft (no duplicate take)");

        var wShareDbl = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "Torch" ? torchCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (_, __) => (0, 0),
            Share = new ShareBudget(new Dictionary<string, int> { ["Wood"] = 2 }, new Dictionary<string, int> { ["Wood"] = 2 }),
            ShareHeld = it => it == "Wood",
            CraftBagFits = (_, __, ___) => true,
        };
        wShareDbl.BagMaterial["Wood"] = 0;
        wShareDbl.NearStation["station:Workbench@0,0|Wood"] = 2;
        wShareDbl.Chests.Add(new PlanChest { Key = "15,0", X = 15, Y = 0, Items = { ["Wood"] = 2 } });
        var fShareDbl = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "Torch", 3, "station:Workbench@0,0") }, wShareDbl);
        Program.Check(!fShareDbl.Inserted,
            "SPF craft uncommitted near share: 2 near shared + 2 far shared with total budget 2 inserts 0 takes (no double counting)");

        // Hand craft walking to a far chest loses initial 10-tile near chests and must cover full bag shortfall from far chests.
        var wHandWalk = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "Torch" ? torchCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (_, __) => (0, 0),
            CraftIsHand = (_, __) => true,
            CraftBagFits = (_, __, ___) => true,
        };
        wHandWalk.BagMaterial["Wood"] = 0;
        wHandWalk.NearStation["tile:0,0|Wood"] = 2;
        wHandWalk.Chests.Add(new PlanChest { Key = "15,0", X = 15, Y = 0, Items = { ["Wood"] = 1 } });
        var fHandShort = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "Torch", 3, "hand") }, wHandWalk);
        wHandWalk.Chests[0].Items["Wood"] = 3;
        var fHandFull = AIPlanMaterials.Fill(new List<PlanStep> { S("craft", "Torch", 3, "hand") }, wHandWalk);
        Program.Check(!fHandShort.Inserted
            && fHandFull.Inserts.Count == 1 && fHandFull.Inserts[0].steps[0].Count == 3,
            "SPF hand craft far-chest: ignores initial 10-tile chest when walking to far chest (1 short -> 0 takes; 3 available -> take 3)");

        // Two omitted-where crafts at distinct anchor tiles keep separate tile:x,y near-station keys without overwriting.
        var wTwoOmit = new PlanWorld
        {
            ChestRange = 10f,
            Craft = (it, _) => it == "Torch" ? torchCost : it == "CopperMiningPick" ? pickCost : null,
            Smelt = (_, __) => null,
            CraftAnchorTile = (it, _) => it == "Torch" ? ((int, int)?)(0, 0) : ((int, int)?)(20, 20),
        };
        wTwoOmit.NearStation["tile:0,0|Wood"] = 3;
        wTwoOmit.NearStation["tile:20,20|Wood"] = 2;
        wTwoOmit.NearStation["tile:20,20|CopperBar"] = 3;
        var wTwoWalk = AIPlanMaterials.Walk(new List<PlanStep> { S("craft", "Torch", 3, null), S("craft", "CopperMiningPick", 1, null) }, wTwoOmit);
        Program.Check(!wTwoWalk.Short
            && wTwoWalk.ShareWalk.Draws.Exists(d => d.Where == "tile:0,0" && d.Item == "Wood" && d.N == 3)
            && wTwoWalk.ShareWalk.Draws.Exists(d => d.Where == "tile:20,20" && d.Item == "Wood" && d.N == 2),
            "SPF omitted-where NearStation keys: distinct CraftAnchorTile keys tile:0,0 and tile:20,20 stay isolated and publish tile-scoped Near draws");
    }
}
