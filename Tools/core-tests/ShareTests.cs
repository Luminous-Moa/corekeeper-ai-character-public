// SHARE · DRAW · TIDY — 공용생활 claims, the draw check before a button and the tidy plan (Core/AIShareClaims.cs,
// Core/AIShareRules.cs; 2026-11-12 공용생활 설계 design.md 7-1, §11 N-2 · N-4). The production rules are linked; nothing is copied.
using System;
using System.Collections.Generic;
using System.IO;

public static class ShareTests
{
    // 기지범위-판정-통일 (2026-11-26): DepositChest's radius overload is gone (tests only) — these tests give the radius round the base point
    // themselves (a plain radius, no shared hook read)
    internal static Func<int, int, bool> Around(int bx, int by, float r) => (x, y) => AIShareRules.InRadius(x, y, bx, by, r);
    static PlanStep St(string d, string item, int n = 0, string where = null, string mode = null, string countIs = null) { var s = new PlanStep(d, item, n, where, mode: mode); s.CountIs = countIs; return s; }
    static ShareStock Stock(int chest, int stationNow = 0, int coming = 0) => new ShareStock { ChestNow = chest, StationNow = stationNow, StationComing = coming };
    static SharePublish Pub(string member, int index, string source, params (string item, int n)[] claims)
    {
        var p = new SharePublish { Member = member, Index = index, Source = source, ProgressSig = "s" };
        foreach (var c in claims) p.Claims.Add(new ShareClaim { Item = c.item, Count = c.n });
        return p;
    }
    const string Fur = "station:Furnace@-1,-3";

    public static void Run()
    {
        MemberRequests();
        // ---- S1: the walk's shared draws → one claim per item (first step), scope UntilNextUse by default
        var steps = new List<PlanStep> { St("take", "CopperBar", 4), St("smelt", "CopperBar", 0, Fur, "take"), St("craft", "CopperHelmet", 1), St("take", "Wood", 5), St("craft", "WoodenWorkBench", 1) };
        var w = new ShareWalk();
        w.Add(0, "CopperBar", 4, ShareDraw.Chest, "chest:-2,1");
        w.Add(1, "CopperBar", 2, ShareDraw.Station, Fur);
        w.Add(2, "CopperBar", 3, ShareDraw.Near, "station:CopperAnvil@-4,-1");
        w.Add(3, "Wood", 5, ShareDraw.Chest, "chest:-2,1");
        var cl = AIShareClaims.Derive("Grok", "llm:grok#12", w, steps, 0, ClaimScopeKind.UntilNextUse, 3, null);
        Program.Check(AIShareRules.Scope == ClaimScopeKind.UntilNextUse && cl.Count == 1 && cl[0].Item == "CopperBar" && cl[0].Count == 9 && cl[0].Step == 0 && cl[0].StepText == "take CopperBar 4" && cl[0].Source == "llm:grok#12",
            "S1. shared draws from the walk → claims per item: CopperBar 4+2+3 up to the first craft (default UntilNextUse); Wood after it is out of scope");
        // ---- S2 / S3b: a take of what the plan's own put added is no claim, and nothing is claimed before the put either
        var w2 = new ShareWalk(); w2.Add(1, "CopperBar", 6, ShareDraw.Station, Fur, planAdded: true);
        var steps2 = new List<PlanStep> { St("smelt", "CopperBar", 6, Fur, "put"), St("smelt", "CopperBar", 0, Fur, "take"), St("craft", "CopperHelmet", 1) };
        var cl2 = AIShareClaims.Derive("Claude", "llm:claude#3", w2, steps2, 0, ClaimScopeKind.WholePlan, 3, null);
        var r2 = new ShareRegistry(); r2.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:claude#3", Claims = cl2 }, 1000);
        Program.Check(cl2.Count == 0 && w2.StepTake(1, "CopperBar") == 6, "S2. a take of what the plan's own put added: no claim (outside the budget), still the step's take (N-1 need)");
        Program.Check(r2.Count("Grok", "CopperBar", Stock(4), 1000).UsableNow == 4, "S3b. before the put the plan-added take does not lower another's UsableNow (chest 4 → Grok 4)");
        // ---- S3: my put-backed share at that station covers the station draw
        var w3 = new ShareWalk(); w3.Add(0, "CopperBar", 6, ShareDraw.Station, Fur);
        var steps3 = new List<PlanStep> { St("smelt", "CopperBar", 6, Fur, "take"), St("craft", "CopperHelmet", 1) };
        var cl3 = AIShareClaims.Derive("Claude", "s", w3, steps3, 0, ClaimScopeKind.UntilNextUse, 3, new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = Fur, Count = 4, Now = 2 } });
        var cl3b = AIShareClaims.Derive("Claude", "s", w3, steps3, 0, ClaimScopeKind.UntilNextUse, 3, new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = "station:Furnace@2,1", Count = 4 } });
        Program.Check(cl3.Count == 1 && cl3[0].Count == 2 && cl3b[0].Count == 6, "S3. my SmeltLoad-backed 4 at that station covers 4 of the draw 6 (claim 2); a backed share at another station does not");
        Program.Check(AIShareClaims.BackedLeft(10, 3, 2, 4, true) == 6 && AIShareClaims.BackedLeft(10, 3, 20, 0, true) == 7 && AIShareClaims.BackedLeft(10, 0, 5, 5, false) == 0,
            "S3. backed left = min(Expected − Taken, out + coming); none while the plan has no take of it (합의 2)");
        // ---- S4: stock 8, A (earlier) 6, B 6 → A 8, B 2
        var r4 = new ShareRegistry();
        r4.Publish(Pub("A", 1, "a", ("CopperBar", 6)), 1000);
        r4.Publish(Pub("B", 0, "b", ("CopperBar", 6)), 2000);
        var a4 = r4.Count("A", "CopperBar", Stock(8), 2000); var b4 = r4.Count("B", "CopperBar", Stock(8), 2000);
        Program.Check(a4.UsableNow == 8 && b4.UsableNow == 2 && b4.OthersClaim == 6 && a4.OthersClaim == 0, $"S4. stock 8, A earlier 6, B 6 → A may use 8, B 2 (A {a4.UsableNow}, B {b4.UsableNow})");
        var r4b = new ShareRegistry();
        r4b.Publish(Pub("A", 1, "a", ("CopperBar", 6)), 1000); r4b.Publish(Pub("B", 0, "b", ("CopperBar", 6)), 1000);
        Program.Check(r4b.Count("B", "CopperBar", Stock(8), 1000).UsableNow == 8 && r4b.Count("A", "CopperBar", Stock(8), 1000).UsableNow == 2, "S4. the same SinceMs: the smaller member index first");
        Program.Check(r4.Count("C", "CopperBar", Stock(8), 2000).UsableNow == 0, "S4. a member with no claim on the item leaves every other claim (8 − 6 − 6 → 0)");
        // ---- S7b: B's backed 4 is ahead of A's earlier, larger claim
        var r7b = new ShareRegistry();
        r7b.Publish(Pub("A", 0, "a", ("CopperBar", 21)), 1000);
        var pb = Pub("B", 1, "b"); pb.Backed.Add(new ShareBacked { Item = "CopperBar", Where = Fur, Count = 4, Now = 4, Why = "내가 넣은 CopperOre 20의 결과" }); r7b.Publish(pb, 5000);
        var bb = r7b.Count("B", "CopperBar", Stock(0, 4), 5000); var ab = r7b.Count("A", "CopperBar", Stock(0, 4), 5000);
        Program.Check(bb.MineNow == 4 && bb.UsableNow == 0 && ab.UsableNow == 0 && ab.OthersBacked == 4, "S7b. B's put results 4 (backed) come before A's earlier claim 21: B may take 4, A 0");
        // ---- S5: carried on keeps SinceMs; a new plan source gets a new one
        var r5 = new ShareRegistry();
        r5.Publish(Pub("A", 0, "a#1", ("CopperBar", 6)), 1000);
        r5.Publish(Pub("A", 0, "a#1", ("CopperBar", 4)), 3000);
        long s5a = r5.Get("A").Claims[0].SinceMs;
        r5.Publish(Pub("A", 0, "a#2", ("CopperBar", 4)), 4000);
        Program.Check(s5a == 1000 && r5.Get("A").Claims[0].Count == 4 && r5.Get("A").Claims[0].SinceMs == 4000, "S5. the same plan carried on keeps SinceMs 1000; a new plan (source) claims anew at 4000");
        r5.Publish(Pub("A", 0, ""), 5000);
        Program.Check(r5.Get("A").Claims.Count == 0, "S5. plan ended (no source, no claims): the next publish leaves nothing claimed");
        // ---- S6 / S7: TTL (not for a held member) and Withdraw
        var r6 = new ShareRegistry();
        r6.Publish(Pub("A", 0, "a", ("CopperBar", 6)), 1000);
        var ph = Pub("H", 1, "h", ("CopperBar", 3)); ph.Held = true; r6.Publish(ph, 1000);
        var gone6 = r6.Expire(1000 + 10_001);
        Program.Check(gone6.Count == 1 && gone6[0] == "A" && r6.Get("A") == null && r6.Get("H") != null && r6.Expire(1000 + 9_000_000).Count == 0,
            "S6. a member not publishing for 10 s goes; a held member (/ai hold, M6) has no TTL");
        r6.AddOwed("H", "CopperBar", 2, "A", "", "", 1000);
        r6.Withdraw("H");
        Program.Check(r6.Get("H") == null && r6.OwedCount("H", "CopperBar") == 0 && r6.Count("X", "CopperBar", Stock(5), 2000).UsableNow == 5, "S7. Withdraw (the member left): its claims, backed shares and owed go at once");
        // ---- S8: 10 minutes without progress releases the unbacked claims; each kind of progress counts; a release then progress claims anew
        var r8 = new ShareRegistry();
        string Sig(int step, long prog, string sm = "") => AIShareRules.ProgressSig("g#1", step, prog, sm);
        var p8 = Pub("G", 0, "g#1", ("CopperBar", 6)); p8.ProgressSig = Sig(1, 0); p8.Backed.Add(new ShareBacked { Item = "CopperBar", Where = Fur, Count = 2, Now = 2 });
        r8.Publish(p8, 0);
        string e8a = r8.Publish(p8, 599_000);
        string e8 = r8.Publish(p8, 600_000);
        Program.Check(e8a == null && e8 != null && e8.Contains("G 계획 몫 풀림: 10분 진척 없음") && r8.Get("G").Claims.Count == 0 && r8.Get("G").Backed.Count == 1 && r8.Publish(p8, 601_000) == null,
            "S8. 10 minutes without progress: the unbacked claims go, once, with the event; the backed share stays: " + e8);
        p8.ProgressSig = Sig(1, 3); r8.Publish(p8, 700_000);
        Program.Check(r8.Get("G").Claims.Count == 1 && r8.Get("G").Claims[0].SinceMs == 700_000, "S8. progress after the release: claimed again with a new SinceMs");
        var pr = new ShareProgress(); pr.Note(Sig(1, 0), 0, 0, 0);
        bool stepMoved = pr.Note(Sig(2, 0), 0, 0, 1); bool progMoved = pr.Note(Sig(2, 1), 0, 0, 2); bool smMoved = pr.Note(Sig(2, 1, "out 3 left 40"), 0, 0, 3);
        bool near = pr.Note(Sig(2, 1, "out 3 left 40"), 2, 0, 4); bool far = pr.Note(Sig(2, 1, "out 3 left 40"), 2, 3, 5);
        bool src = pr.Note(AIShareRules.ProgressSig("g#2", 2, 1, "out 3 left 40"), 2, 3, 6);
        Program.Check(stepMoved && progMoved && smMoved && !near && far && src, "S8. progress = a new step number, step progress, the take station's output/time, 3 tiles moved, a new plan source (2 tiles is not)");
        // ---- S9: in flight
        var r9 = new ShareRegistry();
        r9.NoteSent("A", "CopperBar", Fur, 3, 1000);
        Program.Check(r9.Count("B", "CopperBar", Stock(0, 5), 2000).UsableNow == 2 && r9.Count("A", "CopperBar", Stock(0, 5), 2000).UsableNow == 5, "S9. A's take sent and not confirmed: others count 3 less, A does not");
        Program.Check(r9.InFlightOthers("B", "CopperBar", 11_001) == 0, "S9. it counts 10 s at most");
        r9.NoteSent("A", "CopperBar", Fur, 3, 20_000); r9.Confirmed("A", Fur);
        Program.Check(r9.InFlightOthers("B", "CopperBar", 20_001) == 0, "S9. confirmed: gone at once");
        // ---- S10: owed — only a confirmed store into a base chest lowers it, never time; others count it as coming; bag − owed
        var r10 = new ShareRegistry();
        r10.AddOwed("Grok", "CopperBar", 4, "Claude", "chest:-2,1", "Claude 몫", 1000);
        r10.AddOwed("Grok", "CopperBar", 1, "", "chest:-2,1", "남는 것", 1000);
        r10.Expire(99_999_999);
        Program.Check(r10.OwedCount("Grok", "CopperBar") == 5, "S10. owed does not go with time");
        Program.Check(r10.Count("Gemini", "CopperBar", Stock(2), 1000).Coming == 5 && r10.Count("Gemini", "CopperBar", Stock(2), 1000).StockNow == 2 && r10.Count("Grok", "CopperBar", Stock(2), 1000).Coming == 0,
            "S10. another's owed is coming (on its way to a chest, I3), not stock; one's own owed is not");
        Program.Check(r10.BagLessOwed("Grok", "CopperBar", 7) == 3 && r10.OwedCount("Grok", "CopperBar") == 5 && r10.OwedForOthers("Grok", "CopperBar") == 4,
            "S10 (impl-5-share-review K6). the bag counts less what is another's share (7 − Claude 4); the surplus 1 is mine to use too (only deposited when it can be)");
        Program.Check(r10.StoreConfirmed("Grok", "CopperBar", 5, "chest:40,40", false, 2000) == 0 && r10.OwedCount("Grok", "CopperBar") == 5, "S10. a store into a chest outside the shared base is no deposit");
        int got10 = r10.StoreConfirmed("Grok", "CopperBar", 3, "chest:-2,1", true, 2000);
        Program.Check(got10 == 3 && r10.OwedCount("Grok", "CopperBar") == 2 && r10.Owed("Grok").Exists(o => o.ForMember == "Claude" && o.Count == 1) && r10.Owed("Grok").Exists(o => o.ForMember == "" && o.Count == 1),
            "S10. a confirmed store of 3: another's share first (Claude 4 → 1), surplus last");
        // ---- S11: the deposit backs the owner's share; it goes when the owner's draws and own put-backed share are 0 (the cycle case)
        var dep = r10.DepositFor("Claude");
        Program.Check(dep.Count == 1 && dep[0].Count == 3 && dep[0].Chest == "chest:-2,1" && dep[0].By == "Grok", "S11. what was Claude's became DepositFor(Claude) 3 in chest:-2,1");
        var cC = r10.Count("Claude", "CopperBar", Stock(3), 2000); var cG = r10.Count("Gemini", "CopperBar", Stock(3), 2000);
        Program.Check(cC.MyBacked == 4 && cC.MineNow == 3 && cG.UsableNow == 0 && cG.OthersBacked == 4, "S11. the deposit backs Claude's share (Claude 3 now, Gemini 0 of the chest's 3); 검수 impl-1 B2: the 1 Grok still carries for Claude is Claude's backed share to come (4 in all)");
        // the cycle: Claude's walk draws the deposited 3 (its budget starts at Usable + MyBacked, N-4) and Derive does not claim them again
        var bud = r10.Budget("Claude", new[] { "CopperBar" }, _ => Stock(3), 2000);
        var wC = new ShareWalk(); wC.Add(0, "CopperBar", bud.Take("CopperBar", 3, ShareSource.Now), ShareDraw.Chest, "chest:-2,1");
        var stepsC = new List<PlanStep> { St("take", "CopperBar", 3), St("craft", "CopperMiningPick", 1) };
        var bC = new List<ShareBacked>(); foreach (var d in r10.DepositFor("Claude")) bC.Add(new ShareBacked { Item = d.Item, Where = d.Chest, Count = d.Count, Now = d.Count });
        var clC = AIShareClaims.Derive("Claude", "c#1", wC, stepsC, 0, ClaimScopeKind.UntilNextUse, 3, bC);
        var pC = new SharePublish { Member = "Claude", Index = 0, Source = "c#1", Claims = clC }; pC.RawDraw["CopperBar"] = wC.RawDraw("CopperBar", 0);
        r10.Publish(pC, 2500);
        Program.Check(wC.Draws.Count == 1 && wC.Draws[0].N == 3 && clC.Count == 0 && r10.DepositFor("Claude").Count == 1,
            "S11. cycle: the owner's walk draws its deposit (budget Usable 0 + MyBacked 3), no claim on top, and the deposit stays while the plan draws it");
        var pC2 = new SharePublish { Member = "Claude", Index = 0, Source = "c#2" };
        r10.Publish(pC2, 3000);
        Program.Check(r10.DepositFor("Claude").Count == 0, "S11. the owner's plan no longer draws it and backs nothing of it: the deposit goes (the DepositFor itself does not keep it, N-4)");
        r10.StoreConfirmed("Grok", "CopperBar", 1, "chest:-2,1", true, 4000);
        var pC3 = new SharePublish { Member = "Claude", Index = 0, Source = "c#3" }; pC3.RawDraw["CopperBar"] = 1; r10.Publish(pC3, 4100);
        r10.NoteUsed("Claude", "CopperBar");
        Program.Check(r10.DepositFor("Claude").Count == 0, "S11. the owner seen using the item (craft · put · give confirmed): its deposit goes");
        // ---- S12: two pockets, Copy independent
        var b12 = new ShareBudget(new Dictionary<string, int> { ["CopperBar"] = 4 }, new Dictionary<string, int> { ["CopperBar"] = 10 });
        var c12 = b12.Copy();
        int t1 = b12.Take("CopperBar", 3, ShareSource.Now), t2 = b12.Take("CopperBar", 5, ShareSource.Station), t3 = b12.Take("CopperBar", 5, ShareSource.Now);
        Program.Check(t1 == 3 && t2 == 5 && t3 == 1 && b12.Left("CopperBar", ShareSource.Station) == 1 && b12.Left("CopperBar", ShareSource.Now) == 0,
            "S12. Now 4 / Station 10: Now 3 (both pockets), Station 5 (Now no higher than Station), then Now 1 left");
        Program.Check(c12.Left("CopperBar", ShareSource.Now) == 4 && c12.Left("CopperBar", ShareSource.Station) == 10, "S12. a copy is independent");
        var r12 = new ShareRegistry(); var p12 = Pub("A", 0, "a"); p12.Backed.Add(new ShareBacked { Item = "CopperBar", Where = Fur, Count = 6, Now = 2 }); r12.Publish(p12, 0);
        var bud12 = r12.Budget("A", new[] { "CopperBar" }, _ => Stock(3, 2, 4), 0);
        Program.Check(bud12.Left("CopperBar", ShareSource.Now) == 3 && bud12.Left("CopperBar", ShareSource.Station) == 9, "S12 (N-4, 검수 A3). starts at Usable + MyBacked: Now = 3 + 0 (my backed 2 is in the furnace, not a chest), Station = (3+2+4 − 6) + 6");
        // 검수 impl-1 A4: the walk record fits only the plan it was made for
        var wf = new ShareWalk(); var pf = new List<PlanStep> { St("take", "CopperBar", 2), St("craft", "CopperMiningPick", 1) };
        wf.Stamp("a#1", pf, 0);
        var pf2 = new List<PlanStep>(pf); pf2.Insert(0, St("gather", "Wood", 5));
        Program.Check(wf.Fits("a#1", pf, 0) && !wf.Fits("a#2", pf, 0) && !wf.Fits("a#1", pf, 1) && !wf.Fits("a#1", pf2, 0) && !wf.Fits("a#1", new List<PlanStep> { St("take", "CopperBar", 3), St("craft", "CopperMiningPick", 1) }, 0),
            "S18 (A4). a walk record fits only its plan: another source, another running step, a step put in, a step changed → no fit (no claims until the next PublishWalk)");
        // 검수 impl-1 B6: walking a new plan, my claims of the old one give no place in the order
        var r18 = new ShareRegistry();
        r18.Publish(Pub("A", 0, "a#1", ("CopperBar", 6)), 1000); r18.Publish(Pub("B", 1, "b#1", ("CopperBar", 6)), 2000);
        Program.Check(r18.Count("A", "CopperBar", Stock(8), 3000).UsableNow == 8 && r18.Count("A", "CopperBar", Stock(8), 3000, "a#2").UsableNow == 2 && r18.Budget("A", new[] { "CopperBar" }, _ => Stock(8), 3000, "a#2").Left("CopperBar", ShareSource.Now) == 2,
            "S19 (B6). A walks a new plan a#2: its a#1 claim does not put it first (8 − B 6 = 2)");
        // 검수 impl-1 B8: hold is no stall
        var r19 = new ShareRegistry(); var ph8 = Pub("H", 0, "h#1", ("CopperBar", 6)); ph8.Held = true;
        r19.Publish(ph8, 0); string eh = r19.Publish(ph8, 900_000); ph8.Held = false; string eh2 = r19.Publish(ph8, 901_000);
        Program.Check(eh == null && eh2 == null && r19.Get("H").Claims.Count == 1 && r19.Publish(ph8, 901_000 + 600_000) != null,
            "S20 (B8). 15 minutes held: claims stay (L7); released only after 10 minutes without progress once not held");
        // ---- S13: SplitTake
        var s13 = AIShareClaims.SplitTake(10, 20, 2, 4, true, 6, 0, true, 8);
        Program.Check(s13.Mine == 6 && s13.Finishes && s13.Deposit == 4 && s13.Total == 10, "S13. mine = this step 2 + my later craft 4 (R4); it finishes the step, so the rest 4 is deposited");
        var s13b = AIShareClaims.SplitTake(10, 20, 8, 0, true, 3, 5, true, 8);
        Program.Check(s13b.Mine == 3 && !s13b.Finishes && s13b.Deposit == 0 && s13b.Total == 3, "S13. not finishing (3 of 8, more coming): no deposit");
        var s13c = AIShareClaims.SplitTake(10, 20, 2, 0, true, 6, 0, false, 8);
        Program.Check(s13c.Mine == 2 && s13c.Deposit == 0, "S13. a goal outside a plan: no deposit (dep 0, M1)");
        var s13d = AIShareClaims.SplitTake(10, 20, 2, 0, true, 0, 0, true, 8);
        var s13e = AIShareClaims.SplitTake(10, 3, 2, 4, true, 6, 0, true, 8);
        var s13f = AIShareClaims.SplitTake(10, 20, 0, 0, false, 0, 0, true, 8);
        Program.Check(s13d.Total == 0 && s13d.Mine == 0 && !s13d.Finishes && s13e.Total == 3 && s13e.Mine == 3 && s13f.Finishes && s13f.Mine == 0 && s13f.Deposit == 0 && s13f.Total == 0,
            "S13. total 0: a counted step with nothing of mine does not finish (no deposit, no take); the bag room caps the take (3); 검수 impl-1 B5: a count-less take whose need is met takes nothing — no take that only deposits");
        // 검수 impl-1 B5 (N-5 '막음'): the deposit never reaches another's backed share there now
        var s13g = AIShareClaims.SplitTake(10, 20, 2, 0, true, 2, 0, true, 9999, 6);
        var s13h = AIShareClaims.SplitTake(10, 20, 2, 0, true, 0, 0, true, 9999, 10);
        Program.Check(s13g.Mine == 2 && s13g.Deposit == 2 && s13g.Total == 4 && s13h.Total == 0 && s13h.Deposit == 0,
            "S13 (B5). output 10 with 6 backed by another: mine 2 + deposit 2 (the free rest), the 6 stay; all 10 backed by another and nothing mine: no take at all");
        Program.Check(AIShareClaims.SplitAgain(s13g, 8, 0, 20, 6).Total == 0 && AIShareClaims.SplitAgain(s13g, 7, 2, 20, 6).Deposit == 0 && AIShareClaims.SplitAgain(s13g, 9, 2, 20, 6).Deposit == 1,
            "S14 (B5). split again: nothing mine left → no deposit-only take; the deposit shrinks to output − others' backed − mine (7 → 0, 9 → 1)");
        // ---- S14: right before sending
        var s14 = AIShareClaims.SplitAgain(s13, 7, 6, 20);
        var s14b = AIShareClaims.SplitAgain(s13, 4, 4, 20);
        Program.Check(s14.Mine == 6 && s14.Deposit == 1 && s14b.Mine == 4 && s14b.Deposit == 0 && AIShareClaims.SplitAgain(s13, 0, 0, 20).Total == 0, "S14. the slot shrank: the deposit goes first (10 → 7: deposit 1), then mine; 0 left → total 0");
        // ---- S15: the deposit chest
        var ch = new List<ShareChestSpot>
        {
            new ShareChestSpot { Key = "chest:-2,1", X = -2, Y = 1, Known = true, Route = true, Opened = true, Free = 4, Slots = 11 },
            new ShareChestSpot { Key = "chest:-2,-1", X = -2, Y = -1, Known = true, Route = true, Opened = false },
            new ShareChestSpot { Key = "chest:3,3", X = 3, Y = 3, Known = true, Route = true, Opened = true, Free = 0, HasItem = 6 },
            new ShareChestSpot { Key = "chest:1,0", X = 1, Y = 0, Known = false, Route = true, Opened = true, Free = 9, HasItem = 2 },
            new ShareChestSpot { Key = "chest:0,2", X = 0, Y = 2, Known = true, Route = false, Opened = true, Free = 9, HasItem = 2 },
            new ShareChestSpot { Key = "chest:40,0", X = 40, Y = 0, Known = true, Route = true, Opened = true, Free = 9, HasItem = 9 },
            new ShareChestSpot { Key = "chest:0,-1", X = 0, Y = -1, Known = true, Route = true, Opened = true, Free = 0, HasItem = 0 },
        };
        Program.Check(AIShareClaims.DepositChest(ch, Around(0, 0, 20), -1, -3)?.Key == "chest:3,3", "S15. ① a chest of my memory with a known way, in the base, that holds the item (chests not in memory / no way / outside the radius are not candidates)");
        ch.RemoveAt(2);
        Program.Check(AIShareClaims.DepositChest(ch, Around(0, 0, 20), -1, -3)?.Key == "chest:-2,1", "S15. ② then an opened chest with a free slot");
        ch.RemoveAt(0);
        Program.Check(AIShareClaims.DepositChest(ch, Around(0, 0, 20), -1, -3)?.Key == "chest:-2,-1" && AIShareClaims.DepositChest(new List<ShareChestSpot> { ch[ch.Count - 1] }, Around(0, 0, 20), 0, 0) == null,
            "S15. ③ then a chest not yet opened; an opened full chest without the item is none");
        var two = new List<ShareChestSpot> { new ShareChestSpot { Key = "chest:5,0", X = 5, Y = 0, Known = true, Route = true, Opened = true, Free = 9 }, new ShareChestSpot { Key = "chest:-1,-4", X = -1, Y = -4, Known = true, Route = true, Opened = true, Free = 1 } };
        var same = new List<ShareChestSpot> { new ShareChestSpot { Key = "chest:1,1", X = 1, Y = 1, Known = true, Route = true, Opened = true, Free = 2 }, new ShareChestSpot { Key = "chest:-1,-1", X = -1, Y = -1, Known = true, Route = true, Opened = true, Free = 5 } };
        Program.Check(AIShareClaims.DepositChest(two, Around(0, 0, 20), -1, -3)?.Key == "chest:-1,-4" && AIShareClaims.DepositChest(same, Around(0, 0, 20), 0, 0)?.Key == "chest:-1,-1", "S15. ④ nearer the station, ⑤ more free slots");
        // ---- S16: the scope knob; backed shares whatever it is
        var st16 = new List<PlanStep> { St("take", "CopperBar", 2), St("craft", "CopperMiningPick", 1), St("take", "CopperBar", 4), St("gather", "Wood", 10), St("craft", "CopperHelmet", 1) };
        var w16 = new ShareWalk(); w16.Add(0, "CopperBar", 2, ShareDraw.Chest, "chest:-2,1"); w16.Add(2, "CopperBar", 4, ShareDraw.Chest, "chest:-2,1");
        int Sum(List<ShareClaim> l) { int n = 0; foreach (var c in l) n += c.Count; return n; }
        Program.Check(Sum(AIShareClaims.Derive("A", "a", w16, st16, 0, ClaimScopeKind.UntilNextUse, 3, null)) == 2 && Sum(AIShareClaims.Derive("A", "a", w16, st16, 0, ClaimScopeKind.WholePlan, 3, null)) == 6
            && Sum(AIShareClaims.Derive("A", "a", w16, st16, 0, ClaimScopeKind.NextSteps, 2, null)) == 2 && Sum(AIShareClaims.Derive("A", "a", w16, st16, 0, ClaimScopeKind.NextSteps, 3, null)) == 6
            && Sum(AIShareClaims.Derive("A", "a", w16, st16, 2, ClaimScopeKind.UntilNextUse, 3, null)) == 4,
            "S16. UntilNextUse: up to the first consuming step (2); WholePlan 6; NextSteps K=2 → 2, K=3 → 6; from step 3 the next draw comes into scope (4)");
        Program.Check(AIShareRules.IsUseStep(St("smelt", "CopperBar", 5, Fur, "put")) && !AIShareRules.IsUseStep(St("smelt", "CopperBar", 0, Fur, "take")) && AIShareRules.IsUseStep(St("give", "Wood", 1)) && !AIShareRules.IsUseStep(St("store", "Wood")) && !AIShareRules.IsUseStep(St("gather", "Wood", 3)),
            "S16. consuming steps: craft, smelt put, give, drop, place, maintain, cook (not take, store, gather)");
        var r16 = new ShareRegistry(); var p16 = Pub("A", 0, "a"); p16.Backed.Add(new ShareBacked { Item = "CopperBar", Where = Fur, Count = 5, Now = 5 }); r16.Publish(p16, 0);
        Program.Check(r16.Count("B", "CopperBar", Stock(0, 5), 0).UsableNow == 0, "S16. a backed share holds with no claim in scope (the knob is for unbacked claims)");
        // ---- S17: the shared base — since §11 여러 기지 (2026-11-13) the world's bases, not the members' memory (BASES: ShareBasesTests)
        RunCommit6();
        RunPlace();


    }

    public static void RunDraw()
    {
        // D1: n and m. Stock 6 in the chests beside the anvil, Claude claims 6 earlier; Grok needs 6, bag 0 → short 6, held by others 6
        var r = new ShareRegistry();
        r.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "c", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 6 } } }, 1000);
        Func<string, ShareCount> usable = it => r.Count("Grok", it, new ShareStock { ChestNow = 6 }, 2000);
        var d1 = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 6, Bag = 0, NearChests = 6 } }, usable);
        Program.Check(d1.Count == 1 && d1[0].Short == 6 && d1[0].OthersHeld == 6 && d1[0].UsableNow == 0, "D1. L13: the chests beside hold 6, all Claude's share → short 6, held by another's plan 6 (do not press)");
        var d1b = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 6, Bag = 2, NearChests = 3 } }, it => r.Count("Grok", it, new ShareStock { ChestNow = 8 }, 2000));
        Program.Check(d1b.Count == 1 && d1b[0].Short == 2 && d1b[0].OthersHeld == 1, "D1. bag 2, need 6 → draw 4; near 3, usable 2 → short 2, others hold 1 of the 3 near");
        // 검수 impl-1 A3: my backed output in a furnace is not in the chests beside the button
        var ra3 = new ShareRegistry();
        ra3.Publish(new SharePublish { Member = "Gemini", Index = 2, Source = "g", Claims = new List<ShareClaim> { new ShareClaim { Item = "CopperBar", Count = 6 } } }, 1000);
        var pa3 = new SharePublish { Member = "Claude", Index = 0, Source = "c" }; pa3.Backed.Add(new ShareBacked { Item = "CopperBar", Where = "station:Furnace@2,1", Count = 6, Now = 6 }); ra3.Publish(pa3, 2000);
        var ca3 = ra3.Count("Claude", "CopperBar", new ShareStock { ChestNow = 6, StationNow = 6 }, 2000);
        var da3 = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 6, Bag = 0, NearChests = 6 } }, it => ra3.Count("Claude", it, new ShareStock { ChestNow = 6, StationNow = 6 }, 2000));
        var ba3 = ra3.Budget("Claude", new[] { "CopperBar" }, _ => new ShareStock { ChestNow = 6, StationNow = 6 }, 2000);
        Program.Check(da3.Count == 1 && da3[0].Short == 6 && da3[0].OthersHeld == 6 && ca3.MineNow == 6 && ca3.MineChestNow == 0 && ba3.Left("CopperBar", ShareSource.Now) == 0 && ba3.Left("CopperBar", ShareSource.Station) == 6,
            "D4 (A3). chests beside hold 6, all Gemini's; Claude's own 6 are in its furnace: the press is short 6 (not Gemini's to take), Now pocket 0, the furnace take (Station) 6");
        // D2: the bag alone is enough → empty (press); §11 N-2 the caller's Bag is less owed
        var d2 = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 4, Bag = 5, NearChests = 0 } }, usable);
        r.AddOwed("Grok", "CopperBar", 3, "Claude", "", "", 1000);
        var d2b = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 4, Bag = r.BagLessOwed("Grok", "CopperBar", 5), NearChests = 6 } }, usable);
        Program.Check(d2.Count == 0 && d2b.Count == 1 && d2b[0].Short == 2, "D2. the bag alone covers it: empty list (press); with 3 owed in the bag (Bag' = 5 − 3) the same press is short 2 (N-2, L11)");
        var d2c = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "Wood", Need = 10, Bag = 4, NearChests = 20 } }, it => r.Count("Grok", it, new ShareStock { ChestNow = 20 }, 2000));
        Program.Check(d2c.Count == 0, "D2. what nobody claims is drawn freely (near 20, need 6 more)");
        // D3: the words
        string t = AIShareRules.DrawShortText(d1);
        Program.Check(t == "CopperBar 모자람 6(곁 상자 6 중 남의 계획 몫으로 잡힌 수 6)" && AIShareRules.DrawShortText(new List<DrawShort>()) == "", "D3. the words: " + t);
        // D5 (impl-5-share-review S1 · K7, 커밋 7): near units outside the shares (a chest nobody opened, a workbench outside the base) are always usable
        var d5 = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 4, Bag = 0, NearChests = 4, NearOutside = 4 } }, usable);
        var d5b = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 8, Bag = 0, NearChests = 16, NearOutside = 10 } }, usable);
        var d5c = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 14, Bag = 0, NearChests = 16, NearOutside = 10 } }, usable);
        Program.Check(d5.Count == 0 && d5b.Count == 0 && d5c.Count == 1 && d5c[0].Short == 4 && d5c[0].OthersHeld == 4,
            "D5 (S1). the workbench outside the base (all 4 outside): press though Claude holds the base's 6; near 16 = 10 outside + 6 shared all Claude's: need 8 → press, need 14 → short 4 (held 4)");
        var c5 = r.Count("Grok", "CopperBar", new ShareStock { ChestNow = 6 }, 2000);
        Program.Check(AIShareRules.DrawAvailable(new DrawNeed { Item = "CopperBar", Bag = 3, NearChests = 16, NearOutside = 10 }, c5) == 13 && AIShareRules.DrawAvailable(new DrawNeed { Item = "CopperBar", Bag = 3, NearChests = 6 }, c5) == 3,
            "D6 (커밋 7). a smelt press may use bag 3 + outside 10 + shared 0 = 13; with no outside part only the bag 3");
        string inv7 = Src("AIInventory.cs"), sm7 = Src("AISmelt.cs"), menu7 = Src("AIInventoryMenu.cs");
        Program.Check(inv7.Contains("if (!storing) count = ShareTakeCap(world, chest.entity, item.objectID, count);") && inv7.Contains("if (m.mode == \"take\" && fromChest && ShareTakeCap(world, m.chest, m.beforeFrom.objectID, m.count) < m.count)")
            && menu7.Contains("count = AIInventory.ShareTakeCap(memory.tile, it, unseen >= 0 ? count : seen, count); if (count <= 0) return null;")
            && sm7.Contains("long avail = PutAvailable(k, r.Input, bag, chests,") && sm7.Contains("if (stale == null) stale = AISmelt.PressShareShort(w, p, _x, _x.Presses[_press] * _x.Recipe.PerOutput);"),
            "D7 wiring (커밋 7). a chest take (direct row, errand row, Stale) and a smelt put (candidate, every press) count no more than I may use");
    }

    // 공용생활 커밋 6 + 검수 impl-1 B1–B5: the take split's ledger, backed shares from puts and deposits
    static void RunCommit6()
    {
        const string F2 = "station:Furnace@2,1";
        // ---- S21 (B1): what is still to come here backed by another is not mine to wait for
        Program.Check(AIShareClaims.ComingMine(10, 0, 10, 0, 10) == 0 && AIShareClaims.ComingMine(10, 0, 10, 0, 6) == 4 && AIShareClaims.ComingMine(10, 0, 10, 3, 6) == 4 && AIShareClaims.ComingMine(10, 0, 10, 0) == 10,
            "S21 (B1). furnace A: 10 coming all Claude's → Grok 0 (Empty, not a wait); 6 of it Claude's → 4; mine 3 + others 6 → free 1 + mine 3; no backed → as before");
        Program.Check(AISmeltRules.TakeOutcome(0, 0, -1, true, AIShareClaims.TakeableMine(0, 0, 0, 0), AIShareClaims.ComingMine(10, 0, 10, 0, 10), "", out _) == TakeEnd.Empty,
            "S21 (B1). Grok's take at a furnace whose coming is all Claude's backed → Empty");
        // ---- S22 (B2): what Grok carries for Claude (owed, ForMember) is Claude's backed share still to come
        var r22 = new ShareRegistry();
        r22.Publish(Pub("Claude", 0, "c"), 0); r22.Publish(Pub("Grok", 1, "g"), 0); r22.Publish(Pub("Gemini", 2, "m"), 0);
        r22.AddOwed("Grok", "CopperBar", 4, "Claude", "chest:-2,1", "", 0);
        var gem22 = r22.Count("Gemini", "CopperBar", Stock(0), 0); var cl22 = r22.Count("Claude", "CopperBar", Stock(0), 0);
        Program.Check(gem22.Coming == 4 && gem22.MineWithComing == 0 && gem22.OthersBacked == 4 && cl22.MyBacked == 4 && cl22.MineWithComing == 4 && cl22.MineNow == 0,
            "S22 (B2). Grok carries CopperBar 4 for Claude: Gemini sees it coming but not usable (was 4); Claude's coming backed 4 (none now)");
        r22.AddOwed("Grok", "CopperBar", 2, "", "", "", 0);
        Program.Check(r22.Count("Gemini", "CopperBar", Stock(0), 0).MineWithComing == 2, "S22 (B2). surplus Grok carries (no owner) stays free coming (2)");
        // ---- S23 (B3): a deposit counts no higher than its chest; the owner's take uses it; a dropped owner's deposits go
        var r23 = new ShareRegistry();
        r23.Publish(Pub("Claude", 0, "c"), 0); r23.Publish(Pub("Grok", 1, "g"), 0);
        r23.AddOwed("Grok", "CopperBar", 6, "Claude", "", "", 0);
        r23.StoreConfirmed("Grok", "CopperBar", 6, "chest:Chest@-2,1", true, 0);
        var st23 = Stock(3); st23.ChestsKnown = true; st23.InChest["chest:Chest@-2,1"] = 3;
        var c23 = r23.Count("Claude", "CopperBar", st23, 0); var g23 = r23.Count("Grok", "CopperBar", st23, 0);
        Program.Check(c23.MyBackedChestNow == 3 && c23.MineChestNow == 3 && g23.UsableNow == 0 && g23.OthersBacked == 3 && r23.Count("Claude", "CopperBar", Stock(6), 0).MyBackedChestNow == 6,
            "S23 (B3). deposited 6 for Claude, the chest holds 3 now: Claude's backed 3 (not 6), Grok usable 0; a caller not knowing the chests counts it whole");
        int cut23 = r23.TakeConfirmed("Claude", "CopperBar", 4, "chest:Chest@-2,1");
        Program.Check(cut23 == 4 && r23.DepositFor("Claude")[0].Count == 2 && r23.TakeConfirmed("Grok", "CopperBar", 2, "chest:Chest@-2,1") == 0,
            "S23 (B3). Claude takes 4 out: its deposit shrinks 6 → 2; another's take does not touch it");
        r23.AddOwed("Grok", "CopperBar", 1, "Claude", "", "", 0); r23.AddOwed("Grok", "CopperBar", 2, "", "", "", 0);
        var p23 = Pub("Grok", 1, "g"); r23.Publish(p23, 20_000);
        var gone23 = r23.Expire(20_000);
        Program.Check(gone23.Contains("Claude") && r23.DepositFor("Claude").Count == 0 && r23.Owed("Grok").Count == 1 && r23.Owed("Grok")[0].ForMember == "" && r23.OwedCount("Grok", "CopperBar") == 3,
            "S23 (B3). Claude dropped by TTL: its deposits go, Grok's owed for it becomes surplus (merged: 3)");
        // ---- S24 (B4): what was deposited for me covers my station draw (no double count with my claim)
        var w24 = new ShareWalk(); w24.Add(0, "CopperBar", 6, ShareDraw.Station, F2);
        var steps24 = new List<PlanStep> { St("smelt", "CopperBar", 6, F2, "take"), St("craft", "CopperHelmet", 1) };
        var r24 = new ShareRegistry(); r24.Publish(Pub("Grok", 1, "g"), 0); r24.Publish(Pub("Claude", 0, "c"), 0);
        r24.AddOwed("Grok", "CopperBar", 4, "Claude", "", "", 0); r24.StoreConfirmed("Grok", "CopperBar", 4, "chest:Chest@-2,1", true, 0);
        var cl24 = AIShareClaims.Derive("Claude", "c", w24, steps24, 0, ClaimScopeKind.UntilNextUse, 3, r24.DepositBacked("Claude"));
        var cl24b = AIShareClaims.Derive("Claude", "c", w24, steps24, 0, ClaimScopeKind.UntilNextUse, 3, new List<ShareBacked> { new ShareBacked { Item = "CopperBar", Where = F2, Count = 1 }, new ShareBacked { Item = "CopperBar", Where = "chest:Chest@-2,1", Count = 4 } });
        Program.Check(cl24.Count == 1 && cl24[0].Count == 2 && cl24b[0].Count == 1 && r24.DepositBacked("Claude")[0].Where == "chest:Chest@-2,1",
            "S24 (B4). L1b: Claude's furnace draw 6, 4 deposited for it → claim 2 (not 6 + 4 held); the station's own backed first (1), then the deposit (4) → 1");
        // ---- S25 (2-2): whose a take's rest is — the other with more backed first, then the claim order, each up to its claim; the rest surplus
        var r25 = new ShareRegistry();
        r25.Publish(Pub("Claude", 0, "c", ("CopperBar", 3)), 1000);
        var pg = Pub("Gemini", 2, "m", ("CopperBar", 2)); pg.Backed.Add(new ShareBacked { Item = "CopperBar", Where = "station:Furnace@9,9", Count = 1, Now = 1 }); r25.Publish(pg, 2000);
        r25.Publish(Pub("Grok", 1, "g", ("CopperBar", 2)), 500);
        var o25 = r25.DepositOwners("Grok", "CopperBar", 6, F2, false);
        Program.Check(o25.Count == 3 && o25[0] == ("Gemini", 2) && o25[1] == ("Claude", 3) && o25[2] == ("", 1),
            "S25. Grok's take rest 6: Gemini 2 (it has backed shares), Claude 3, surplus 1 — Grok's own claim is not an owner");
        r25.AddOwed("Grok", "CopperBar", 2, "Claude", "", "", 0);
        Program.Check(r25.DepositOwners("Grok", "CopperBar", 3, F2, false)[1] == ("Claude", 1), "S25. what is already owed for Claude counts against its claim (3 − 2 → 1)");
        var pc = Pub("Claude", 0, "c"); pc.Backed.Add(new ShareBacked { Item = "CopperBar", Where = F2, Count = 4, Now = 4 }); r25.Publish(pc, 3000);
        var o25c = r25.DepositOwners("Grok", "CopperBar", 5, F2, true);
        Program.Check(o25c[0] == ("Claude", 4), "S25 (I7). a clear: the others' backed share at that station first (Claude 4)");
        // ---- S26: the owed ledger no higher than the bag
        var r26 = new ShareRegistry(); r26.AddOwed("Grok", "CopperBar", 3, "Claude", "", "", 0); r26.AddOwed("Grok", "CopperBar", 2, "", "", "", 0);
        Program.Check(r26.CapOwed("Grok", "CopperBar", 4) == 1 && r26.OwedCount("Grok", "CopperBar") == 4 && r26.CapOwed("Grok", "CopperBar", 1) == 3 && r26.Owed("Grok").Count == 1 && r26.Owed("Grok")[0].ForMember == "Claude" && r26.CapOwed("Grok", "CopperBar", 9) == 0,
            "S26. owed 5 with the bag 4: cut 1 (surplus first); bag 1: Claude's 1 left; a bigger bag cuts nothing");
        // ---- S27 (L1, 2-2 · N-5): Claude's furnace output 6 all Claude's backed; Grok needs 2 → takes none there (Empty → R5's chest take), nothing deposited
        var r27 = new ShareRegistry();
        var pc27 = Pub("Claude", 0, "c"); pc27.Backed.Add(new ShareBacked { Item = "CopperBar", Where = F2, Count = 10, Now = 6 }); r27.Publish(pc27, 0); r27.Publish(Pub("Grok", 1, "g", ("CopperBar", 2)), 100);
        var g27 = r27.Count("Grok", "CopperBar", Stock(4, 6, 4), 100);
        r27.BackedAt("Grok", "CopperBar", F2, out int my27, out int myc27, out int on27, out int oc27);
        int tk27 = AIShareClaims.TakeableMine(6, on27, g27.UsableNow, my27), cm27 = AIShareClaims.ComingMine(4, g27.UsableNow, g27.UsableWithComing, myc27, oc27);
        var sp27 = AIShareClaims.SplitTake(6, 20, 2, 0, true, tk27, cm27, true, 9999, on27);
        Program.Check(on27 == 6 && oc27 == 4 && g27.UsableNow == 4 && tk27 == 0 && cm27 == 0 && sp27.Total == 0 && g27.MineChestNow == 4,
            "S27 (L1). Grok at Claude's furnace (out 6 + coming 4, all Claude's): takeable 0, coming 0, no take (Empty → R5); the chest's 4 stay Grok's to take (MineChestNow 4)");
        // Claude's own take there: all 6 now mine to the bag, nothing to the chest (SM-E6 with backed shares)
        r27.BackedAt("Claude", "CopperBar", F2, out int cmy, out int cmyc, out int con, out _);
        var c27 = r27.Count("Claude", "CopperBar", Stock(4, 6, 4), 100);
        var csp = AIShareClaims.SplitTake(6, 20, 10, 0, false, AIShareClaims.TakeableMine(6, con, c27.UsableNow, cmy), AIShareClaims.ComingMine(4, c27.UsableNow, c27.UsableWithComing, cmyc), true, 9999, con);
        Program.Check(csp.Mine == 6 && csp.Deposit == 0 && !csp.Finishes, "S27 (L1). Claude's count-less take of its own output: 6 to the bag, none deposited, more coming (not finished)");
        // ---- S29 (impl-5-share-review K1): the station pocket per station — a furnace whose output and coming are Claude's backed
        // share gives Grok's walk a take of 0 there, whatever the base chests hold
        var st29 = Stock(4, 6, 4); st29.AtStation[F2] = 10; st29.AtStation["station:Furnace@5,5"] = 3;
        var b29 = r27.Budget("Grok", new[] { "CopperBar" }, _ => st29, 100);
        Program.Check(b29.Left("CopperBar", ShareSource.Station) == 4 && b29.Left("CopperBar", ShareSource.Station, F2) == 0 && b29.Take("CopperBar", 2, ShareSource.Station, F2) == 0
            && b29.Left("CopperBar", ShareSource.Station, "station:Furnace@5,5") == 3 && b29.Take("CopperBar", 5, ShareSource.Station, "station:Furnace@5,5") == 3 && b29.Left("CopperBar", ShareSource.Station) == 1
            && b29.Copy().Left("CopperBar", ShareSource.Station, "station:Furnace@5,5") == 0 && b29.Take("CopperBar", 1, ShareSource.Station, "station:Furnace@9,9") == 1,
            "S29 (K1). Claude's furnace (10, all its backed): Grok's take there 0 though the item pocket is 4; another furnace 3 → takes 3 (pocket 4 → 1); a copy keeps the station caps; a station the board does not know: the item pocket only");
        // ---- S30 (S1 · K7): a draw from a place outside the shares makes no claim
        var w30 = new ShareWalk(); w30.Add(0, "CopperBar", 4, ShareDraw.Chest, "chest:40,0"); w30.Add(0, "CopperBar", 2, ShareDraw.Chest, "chest:-2,1");
        var st30 = new List<PlanStep> { St("take", "CopperBar", 6), St("craft", "CopperMiningPick", 1) };
        var cl30 = AIShareClaims.Derive("Claude", "c", w30, st30, 0, ClaimScopeKind.UntilNextUse, 3, null, d => d.Where == "chest:-2,1");
        Program.Check(cl30.Count == 1 && cl30[0].Count == 2 && AIShareClaims.Derive("Claude", "c", w30, st30, 0, ClaimScopeKind.UntilNextUse, 3, null)[0].Count == 6,
            "S30 (S1 · K7). a chest draw outside the base (or a chest no one opened) makes no claim: 2 of 6 claimed; without the test every draw counts (6)");
        // ---- S31 (review 8, 검수 impl-2 A1): a confirmed give hands over only the receiver's own share; the rest of the ledger is only
        // kept no higher than the bag after (a drop: that alone)
        var r31 = new ShareRegistry(); r31.AddOwed("Grok", "CopperBar", 4, "Claude", "", "", 0);
        // the review's case: bag 10, 4 of them Claude's; Grok gives 4 to the host → bag 6 ≥ 4: the ledger stays
        Program.Check(r31.GaveAway("Grok", "CopperBar", 4, "Host", 6) == 0 && r31.OwedForOthers("Grok", "CopperBar") == 4,
            "S31 (A1). give to a third party: bag 10 (Claude 4) → host 4, bag 6: Claude's 4 stay owed (the giver did not take them)");
        // a give to a third party that leaves the bag below the ledger: cut to the bag (bag 6 → give 3 → 3: Claude's owed 3)
        Program.Check(r31.GaveAway("Grok", "CopperBar", 3, "Host", 3) == 1 && r31.OwedForOthers("Grok", "CopperBar") == 3,
            "S31 (A1). give to a third party past the free part: the ledger no higher than the bag after (4 → 3)");
        // a give to the owner hands its share over (case of the name ignored): 3 owed, give 2 to claude, bag 1 → 1 left
        Program.Check(r31.GaveAway("Grok", "CopperBar", 2, "claude", 1) == 2 && r31.OwedForOthers("Grok", "CopperBar") == 1,
            "S31 (A1). give to the owner: its share shrinks by what it got (3 → 1)");
        var r31b = new ShareRegistry(); r31b.AddOwed("Grok", "CopperBar", 3, "", "", "", 0); r31b.AddOwed("Grok", "CopperBar", 2, "Claude", "", "", 0); r31b.AddOwed("Grok", "CopperBar", 2, "Gemini", "", "", 0);
        // owner Claude gets 5: only its 2 go; bag 10 → 5 holds the other 5 (surplus 3, Gemini 2): nothing else cut
        Program.Check(r31b.GaveAway("Grok", "CopperBar", 5, "Claude", 5) == 2 && r31b.OwedForOthers("Grok", "CopperBar") == 2 && r31b.OwedCount("Grok", "CopperBar") == 5,
            "S31 (A1). give 5 to the owner Claude (owed 2): Claude's 2 handed over, Gemini's 2 and surplus 3 stay (bag 5)");
        // a drop of 4 from bag 5 → 1: CapOwed only — surplus first (3 → 0), then Gemini 2 → 1
        Program.Check(r31b.GaveAway("Grok", "CopperBar", 4, "", 1) == 4 && r31b.OwedForOthers("Grok", "CopperBar") == 1 && r31b.OwedCount("Grok", "CopperBar") == 1 && r31b.GaveAway("Grok", "Wood", 4, "Claude", 0) == 0,
            "S31 (A1). a drop is CapOwed only: bag 1 → surplus 3 cut first, Gemini 2 → 1; an item with no owed: 0");
        // ---- S32 (검수 impl-2 B-5): a publish whose walk does not fit the plan now keeps the owner's DepositFor
        var r32 = new ShareRegistry(); r32.Publish(Pub("Claude", 0, "c"), 0); r32.AddOwed("Grok", "CopperBar", 3, "Claude", "", "", 0); r32.StoreConfirmed("Grok", "CopperBar", 3, "chest:-2,1", true, 0);
        var p32 = Pub("Claude", 0, "c"); p32.DrawsKnown = false; r32.Publish(p32, 100);
        int kept32 = r32.DepositFor("Claude").Count == 1 ? r32.DepositFor("Claude")[0].Count : -1;
        r32.Publish(Pub("Claude", 0, "c"), 200);
        Program.Check(kept32 == 3 && r32.DepositFor("Claude").Count == 0,
            "S32 (B-5). Claude's walk does not fit (draws not known): DepositFor 3 stays; a fitting walk with no draw of it: it goes (N-4)");
        // ---- S33 (검수 impl-2 B-3): a chest take — what the chest holds beyond the board's count there is outside the shares
        var none33 = new ShareCount(); var one33 = new ShareCount { UsableNow = 1 };
        int a33 = AIShareRules.ChestTakeCap("CopperBar", 6, 10, 6, none33, out var s33), b33 = AIShareRules.ChestTakeCap("CopperBar", 6, 10, 6, one33, out _);
        int c33 = AIShareRules.ChestTakeCap("CopperBar", 6, 6, 6, none33, out _), d33 = AIShareRules.ChestTakeCap("CopperBar", 3, 10, 6, none33, out var t33);
        Program.Check(a33 == 4 && s33 != null && s33.Short == 2 && b33 == 5 && c33 == 0 && d33 == 3 && t33 == null,
            $"S33 (B-3). chest 10, board 6 all others' (mine 0): take 6 → 4 (the 4 the board does not know), mine 1 more → 5; chest = board 6 → 0; take 3 → 3 uncut ({a33},{b33},{c33},{d33})");
        // ---- S34 (검수 impl-2 B-4): the walk's take of a step counts for the executor only at the station the walk took it at
        var w34 = new ShareWalk(); w34.Add(0, "CopperBar", 4, ShareDraw.Station, F2); w34.Add(0, "CopperBar", 2, ShareDraw.Station, F2, planAdded: true); w34.Add(1, "CopperBar", 3, ShareDraw.Station, "station:Furnace@5,5");
        bool here34 = w34.StepTakeAt(0, "CopperBar", F2, false, out int n34), other34 = w34.StepTakeAt(0, "CopperBar", "station:Furnace@5,5", false, out int m34);
        bool none34 = w34.StepTakeAt(2, "CopperBar", F2, false, out int z34), named34 = w34.StepTakeAt(2, "CopperBar", F2, true, out int y34), mixed34 = w34.StepTakeAt(1, "CopperBar", F2, true, out int x34);
        Program.Check(here34 && n34 == 6 && !other34 && m34 == 0 && !none34 && z34 == 0 && named34 && y34 == 0 && !mixed34 && x34 == 0,
            "S34 (B-4). walk took 6 at F2: the executor at F2 uses 6; at another furnace: not used (unknown, as before); no draw: used only when the step names the station (0 left there); the walk took it elsewhere though the step names F2: not used");
        string sm34 = Src("AISmelt.cs");
        Program.Check(sm34.Contains("AIShare.WalkNeed(output, k.key, out int walkTake, out later, out bool walkHere)") && sm34.Contains("t.NeedLeft = AISmeltRules.WalkTakeNeed(counted, true, walkHere, walkTake, later, ref stepLeft);")
            && sm34.Contains("if (StepOwedAfter(x)) s.owedItems.Add((x.Output, owed));") && sm34.Contains("return AISmeltRules.TryStationTile(x.Key, out int sx, out int sy) && AIShare.InSharedBase(sx, sy);"),
            "S34 wiring (B-4 · B-6). TakeShareOf uses the walk's take only at its own station; a clear outside the shared base marks no step owed (no deposit right after)");
        // ---- S35 (검수 impl-2 L12): a deposit chest is one with room for the item as last seen; none with room → dep 0 at the take
        var full35 = new ShareChestSpot { Key = "chest:1,1", X = 1, Y = 1, Known = true, Route = true, Opened = true, Free = 0, HasItem = 9999 };
        var two35 = new ShareChestSpot { Key = "chest:2,2", X = 2, Y = 2, Known = true, Route = true, Opened = true, Free = 0, HasItem = 19995 };
        var free35 = new ShareChestSpot { Key = "chest:9,9", X = 9, Y = 9, Known = true, Route = true, Opened = true, Free = 2 };
        var shut35 = new ShareChestSpot { Key = "chest:8,8", X = 8, Y = 8, Known = true, Route = true, Opened = false };
        Program.Check(AIShareClaims.Room(full35) == 0 && AIShareClaims.Room(two35) == 3 && AIShareClaims.Room(free35) == 9999 && AIShareClaims.Room(free35, 1) == 2 && AIShareClaims.Room(shut35) == AIShareClaims.RoomUnknown
            && AIShareClaims.Room(new ShareChestSpot { Opened = true, Free = 1, HasItem = 6 }) == 9999,
            "S35 (L12). room as last seen: full slots with a full stack 0; two stacks 19995 → 3 on them; 2 free slots (not stacking: 2); not opened: unknown; capped at one take's 9999");
        Program.Check(AIShareClaims.DepositChest(new List<ShareChestSpot> { full35, free35 }, Around(0, 0, 20), 0, 0)?.Key == "chest:9,9" && AIShareClaims.DepositChest(new List<ShareChestSpot> { full35 }, Around(0, 0, 20), 0, 0) == null
            && AIShareClaims.DepositChest(new List<ShareChestSpot> { free35 }, Around(0, 0, 20), 0, 0, 1)?.Key == "chest:9,9" && AIShareClaims.DepositChest(new List<ShareChestSpot> { new ShareChestSpot { Key = "chest:3,0", X = 3, Y = 0, Known = true, Route = true, Opened = true, Free = 0, HasItem = 1 } }, Around(0, 0, 20), 0, 0, 1) == null,
            "S35 (L12). a full chest holding the item at full stacks is not picked (before: rank ①); none with room → null; a non-stacking item needs a free slot");
        var sp35 = AIShareClaims.SplitTake(10, 20, 4, 0, true, 10, 0, true, 0);
        var sq35 = AIShareClaims.SplitTake(10, 20, 4, 0, true, 10, 0, true, 3);
        Program.Check(sp35.Mine == 4 && sp35.Deposit == 0 && sp35.Total == 4 && sq35.Deposit == 3 && sq35.Total == 7,
            "S35 (L12). no chest with room (room 0): only mine 4 is taken, the 6 stay in the furnace; a chest with room 3: deposit 3");
        string sm35 = Src("AISmelt.cs"), sh35 = Src("AIShare.Deposits.cs");
        Program.Check(sm35.Contains("if (chest != null && depRoom < t.Split.Deposit) t.Split = AIShareClaims.SplitTake(") && sh35.Contains("n = Math.Min(n, DepositRoom(spot, id));") && sh35.Contains("AIShareClaims.DepositChest(spots, (x, y) => AIShareBases.InBase(b, x, y), fromX, fromY, StackOf(item))"),
            "S35 wiring (L12). the take's deposit and the deposit step no more than the chest's room; the chest pick knows the item's stack");
        // ---- S36 (검수 impl-2 B-1): a deposit step passed with nothing stored lets the surplus go (not put at every plan's front again)
        var r36 = new ShareRegistry(); r36.AddOwed("Grok", "CopperBar", 5, "", "", "", 0); r36.AddOwed("Grok", "CopperBar", 2, "Claude", "", "", 0);
        var wa36 = new ShareDepositWatch(); var dA = St("store", "CopperBar", 7, "chest:-2,1"); var x36 = St("smelt", "CopperBar", 0, F2, "take");
        var plan36 = new List<PlanStep> { dA, x36 };
        wa36.Offered(dA, "CopperBar", 0);
        var p0 = wa36.Resolve(o => plan36.IndexOf((PlanStep)o), 0, 10);   // the deposit is running
        var p1 = wa36.Resolve(o => plan36.IndexOf((PlanStep)o), 1, 20);   // passed over (chest full): nothing stored
        int let36 = p1.Count == 1 ? r36.DropSurplus("Grok", p1[0]) : -1;
        Program.Check(p0.Count == 0 && p1.Count == 1 && p1[0] == "CopperBar" && let36 == 5 && r36.OwedCount("Grok", "CopperBar") == 2 && r36.OwedForOthers("Grok", "CopperBar") == 2 && wa36.Count == 0,
            "S36 (B-1). the deposit at the plan's front passed with nothing stored: surplus 5 let go, Claude's 2 stay owed; the watch is empty");
        // a deposit that stored → nothing let go; a plan replaced before it ran → nothing; a list never put in a plan → forgotten after 60 s
        var dB = St("store", "CopperBar", 2, "chest:-2,1"); var planB = new List<PlanStep> { dB, x36 };
        wa36.Offered(dB, "CopperBar", 0); wa36.Resolve(o => planB.IndexOf((PlanStep)o), 0, 1); wa36.Stored("CopperBar", 2);
        var q1 = wa36.Resolve(o => planB.IndexOf((PlanStep)o), 1, 2);
        var dC = St("store", "CopperBar", 2, "chest:-2,1"); wa36.Offered(dC, "CopperBar", 0); wa36.Resolve(o => o == dC ? 0 : -1, 0, 1);
        var q2 = wa36.Resolve(o => -1, int.MaxValue, 2);
        wa36.Offered(St("store", "CopperBar", 2, "chest:-2,1"), "CopperBar", 0);
        var q3 = wa36.Resolve(o => -1, int.MaxValue, 30000); int left36 = wa36.Count; var q4 = wa36.Resolve(o => -1, int.MaxValue, 60001);
        Program.Check(q1.Count == 0 && q2.Count == 0 && q3.Count == 0 && left36 == 1 && q4.Count == 0 && wa36.Count == 0,
            "S36 (B-1). stored since handed out → kept; the plan dropped it before it ran → nothing let go; a list never put in → forgotten after 60 s");
        Program.Check(sh35.Contains("m.Deposits.Watch.Offered(res[res.Count - 1], kv.Key, NowMs);") && Src("AIShare.cs").Contains("DepositsPassed(st, a.Name, ms);") && sh35.Contains("if (inBase) M.Deposits.Watch.Stored(item.ToString(), n);"),
            "S36 wiring (B-1). DepositSteps hands its steps to the watch; Tick resolves them; a confirmed store into a base chest counts");
        // ---- S37 (검수 impl-2 B-2): the button draws the bag first — no press that reaches into another's share I carry
        Program.Check(AIShareRules.MustDepositBeforeUse(8, 10, 4) && !AIShareRules.MustDepositBeforeUse(6, 10, 4) && !AIShareRules.MustDepositBeforeUse(8, 10, 0) && AIShareRules.MustDepositBeforeUse(1, 4, 4),
            "S37 (B-2). bag 10 (Claude's 4): need 8 → deposit first (the button would take 2 of Claude's); need 6 → press; nothing owed → press; bag all owed → deposit first");
        Program.Check(AIShareRules.ResultsBeforeDeposit(4, 2, 10, 4) == 3 && AIShareRules.ResultsBeforeDeposit(2, 2, 10, 4) == 2 && AIShareRules.ResultsBeforeDeposit(1, 2, 5, 4) == 0 && AIShareRules.ResultsBeforeDeposit(9, 2, 10, 0) == 9,
            "S37 (B-2). smelt put of 4 (8 ore) from bag 10 with 4 owed: 3 pressed (6 free ore); 2 → 2; bag 5 with 4 owed, 2 per → 0 (deposit first); nothing owed → as asked");
        string sm37 = Src("AISmelt.cs"), sh37 = Src("AIShare.Deposits.cs");
        Program.Check(sm37.Contains("n = DepositFirstCap(r, bag, n, out string depFirst);") && sm37.Contains("if (AIShare.MustDepositBeforeUse(x.Recipe.Input, want, bag)) return")
            && sh37.Contains("public static bool MustDepositBeforeUse(string item, int need, int bag)") && sh37.Contains("public static bool DepositFirstWanted(out string item)"),
            "S37 wiring (B-2). the smelt put presses only the bag's free part (else deposit first, marked), checked again before each press; the predicate for the craft button");
        // ---- S38 (HEAD 결정 2026-11-13): "at the base" for the deposits and the tidy is the one shared base radius (20, was 12)
        Program.Check(AIShareRules.TidyRadius == AIShareRules.BaseChestRadius && AIShareRules.BaseChestRadius == 20f && AIShareRules.InRadius(15, 0, 0, 0, AIShareRules.TidyRadius) && !AIShareRules.InRadius(21, 0, 0, 0, AIShareRules.TidyRadius)
            && !AIPlanShare.LeavesBase(St("gather", "Wood", 10, "tile:15,0"), 0, 0, AIShareRules.TidyRadius) && AIPlanShare.LeavesBase(St("gather", "Wood", 10, "tile:21,0"), 0, 0, AIShareRules.TidyRadius)
            && sh35.Contains("if (!AIShareBases.DepositBase(SharedBases(), hasStation, stx, sty, m.X, m.Y, out var dbase)) return res;") && AIShareBases.R == AIShareRules.BaseChestRadius,
            "S38. one radius: TidyRadius = BaseChestRadius = 20 — a member 15 tiles out is at the base (deposits, T1 · T2), 21 is not; a gather at 15 tiles does not leave the base, at 21 it does");
        // ---- wiring (Unity files): the store hook covers goal-less errands; the take split runs before sending; the API dev-3a asked for
        string inv = Src("AIInventory.cs"), sm = Src("AISmelt.cs"), sh = Src("AIShare.Deposits.cs");
        int comp = inv.IndexOf("internal static void Completed(", StringComparison.Ordinal);
        int goalIf = comp < 0 ? -1 : inv.IndexOf("if (move.goal != null && ReferenceEquals(move.goal, AIGoals.Goal)", comp, StringComparison.Ordinal);
        int hook = comp < 0 ? -1 : inv.IndexOf("AIShare.NoteStored(world, move.chest", comp, StringComparison.Ordinal);
        Program.Check(comp > 0 && hook > comp && hook < goalIf, "S28 wiring. AIInventory.Completed notes a confirmed store before the goal check (a goal-less errand empties the owed ledger too — dev-3a 알림 2)");
        Program.Check(sm.Contains("AISmelt.SplitBeforeSend(w, p, _x, live)") && sm.Contains("public static bool TakeFactsForMe(out int takeableMine, out int comingMine)") && sm.Contains("public static string OwedAfterStep(string source, string goalText)")
            && Src("AIShare.Shares.cs").Contains("public static bool HeldByOthers(string item)") && sh.Contains("res.Add(new PlanStep(\"store\", kv.Key, n, spot.Key));"),
            "S28 wiring. split again right before sending; TakeFactsForMe / OwedAfterStep; AIShare.HeldByOthers; deposit steps are store <item> <n> chest:x,y");
        Program.Check(sm.Contains("AIShare.MarkStepOwed(so.owedItems, k?.key)") && inv.Contains("AIShare.NoteGaveAway(world, player, move.beforeFrom.objectID, moved, move.mode == \"give\" ? move.recipientName : \"\")") && sh.Contains("Registry.OwedForOthers(AIAgent.Cur.Name, item)"),
            "S28 wiring (K2 · K6 · 8). DepositSteps(false) only the owed the step that just ended made; a confirmed give / drop cuts the owed; AIShare.OwedCount = another's share only");
    }
    static void MemberRequests()
    {
        var requests = new ShareDepositState();
        requests.MarkStep(new[] { ("CopperBar", 2), ("Wood", 0), ("CopperBar", 3) }, Fur, 100);
        var owed = requests.TakeStep(5100);
        Program.Check(owed.Count == 1 && owed["CopperBar"] == 5 && requests.Station == Fur && requests.TakeStep(5100) == null,
            "Only the most recent step's positive shares are deposited, once, at its station up to the five-second boundary");
        requests.MarkStep(new[] { ("Wood", 1) }, null, 200);
        Program.Check(requests.TakeStep(5201) == null && requests.Station == null,
            "An expired step never sends an old deposit to the next step's station");
        Program.Check(requests.FirstItem == null && !requests.FirstActive(0), "Each member starts without a deposit-first request");
        requests.DepositFirst("Wood", 10);
        Program.Check(requests.FirstItem == "Wood" && requests.FirstActive(10010) && !requests.FirstActive(10011),
            "A press-site request stays current through the ten-second boundary");

        var cut = new ShareTakeCut();
        cut.Note("Wood", "chest:1,2", new DrawShort { OthersHeld = 4 }, 12);
        cut.Note("Wood", "chest:2,1", null, 13);
        Program.Check(cut.Since("Wood", 12, out string where, out int others) && where == "chest:1,2" && others == 4
            && !cut.Since("Wood", 13, out _, out _) && !cut.Since("TinBar", 0, out _, out _),
            "Only a cut at or after the inventory step began counts. An unlimited take at another chest keeps its record");
        cut.Note("Wood", "chest:1,2", null, 14);
        Program.Check(!cut.Since("Wood", 0, out where, out others) && where == null && others == 0,
            "An unlimited take at the same chest clears that item's cut");
    }

    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    // 공용생활 커밋 8: the place check (design.md 3, §11) — L4 / L5 in pure form and its wiring
    static void RunPlace()
    {
        var shown = new List<string> { "station:Furnace@-1,-3" };
        var gem = new BoardStation { Key = "station:Furnace@2,1", Kind = "Furnace", X = 2, Y = 1, PlacedBy = "Gemini", Process = true, StateKnown = true };
        var old = new BoardStation { Key = "station:Furnace@-1,-3", Kind = "Furnace", X = -1, Y = -3, Process = true, StateKnown = true };
        var d4 = AIShareBoard.PlaceCheck("Furnace", 1, true, false, true, 12, shown, new List<BoardStation> { old, gem });
        Program.Check(!d4.Go && d4.Count == 0 && d4.Text.StartsWith("place Furnace 건너뜀 — 정한 보고 #12 때 기지 Furnace 1개(@-1,-3)였는데 그 뒤 Furnace@2,1을(를) 놓았고 지금 비어 있음"),
            "P8-L4. decided on report #12 (one furnace @-1,-3), Gemini placed @2,1 since and it is idle → skipped: " + d4.Text);
        var busy = new BoardStation { Key = "station:Furnace@2,1", Kind = "Furnace", X = 2, Y = 1, Process = true, StateKnown = true, Coming = 4, Left = 30 };
        Program.Check(AIShareBoard.PlaceCheck("Furnace", 1, true, false, true, 12, shown, new List<BoardStation> { old, busy }).Go && AIShareBoard.PlaceCheck("Furnace", 1, true, false, true, 12, null, new List<BoardStation> { gem }).Go
            && AIShareBoard.PlaceCheck("Furnace", 1, true, true, true, 12, shown, new List<BoardStation> { gem }).Go && AIShareBoard.PlaceCheck("Furnace", 2, true, false, true, 12, shown, new List<BoardStation> { gem }).Count == 1,
            "P8-L5. the new one busy → go; no snapshot → go; a host goal → go; place 2 with one new idle → 1");
        string pl = Src("AIPlaces.cs");
        int gd = pl.IndexOf("public static bool GoalDone(", StringComparison.Ordinal), sk = pl.IndexOf("string skip = ShareSkip(server, player, g, t);", gd, StringComparison.Ordinal), cnt = pl.IndexOf("AIBody.InventoryCounts(server, player).TryGetValue(g.item, out int have);", gd, StringComparison.Ordinal);
        Program.Check(gd > 0 && sk > gd && sk < cnt && pl.Contains("if (!AITestSwitches.CraftScript || g == null || t == null || t.Shape != null) return null;") && pl.Contains("foreach (var p in s.Placed) if (p.item == g.item && p.t >= s.Start) return null;   // already placing: decided")
            && pl.Contains("AIShare.StationsOfKind(kind).FindAll(b => AIShare.SameBase(b.X, b.Y, t.Center.x, t.Center.y))"),
            "P8 wiring. AIPlaceGoal.GoalDone asks the place check before the first one goes down (craftscript on, not a shape, only stations in the shared base)");
    }

    public static void RunTidy()
    {
        var bag = new List<TidyItem>
        {
            new TidyItem { Item = "Wood", Kind = ShareKind.Material, Bag = 30, PlanNeed = 4 },
            new TidyItem { Item = "CopperBar", Kind = ShareKind.Material, Bag = 10, PlanNeed = 0, Owed = 3 },
            new TidyItem { Item = "ScrapPart", Kind = ShareKind.Material, Bag = 8, NeedUnknown = true },
            new TidyItem { Item = "Carrot", Kind = ShareKind.Food, Bag = 8 },
            new TidyItem { Item = "Torch", Kind = ShareKind.Torch, Bag = 6 },
            new TidyItem { Item = "CopperMiningPick", Kind = ShareKind.Tool, Bag = 1 },
        };
        var p = AIShareRules.TidyPlan(bag, null);
        string Txt(List<TidyPut> l) => string.Join(",", l.ConvertAll(x => $"{x.Item}:{x.Put}/keep{x.Keep}"));
        Program.Check(Txt(p) == "Carrot:3/keep5,CopperBar:7/keep3,Wood:26/keep4", "T1. the table: material over the plan's need, food over 5; torch ≤ 10, tools, an unknown-cost item stay; owed is not tidied (deposited apart): " + Txt(p));
        AIShareRules.KeepInBag[ShareKind.Food] = -1;
        var p2 = AIShareRules.TidyPlan(bag, null);
        AIShareRules.KeepInBag[ShareKind.Food] = 5;
        Program.Check(Txt(p2) == "CopperBar:7/keep3,Wood:26/keep4", "T2. one cell of the table changed (Food -1 = all in the bag): the result changes: " + Txt(p2));
        var rest = new List<PlanStep> { St("craft", "WoodenWorkBench", 1), St("gather", "Wood", 40), St("craft", "Torch", 10, countIs: "more") };
        Program.Check(AIShareRules.PlanNeed("Wood", 4, rest) == 40 && AIShareRules.PlanNeed("Wood", 50, rest) == 50 && AIShareRules.PlanNeed("Torch", 0, rest) == 0,
            "T3. planNeed = max(later bag use, a later total gather/craft target); a more step adds no target");
        Program.Check(AIShareRules.Surplus(ShareKind.Material, 10, 2, 3, false) == 5 && AIShareRules.Surplus(ShareKind.Material, 10, 2, 3, true) == 0 && AIShareRules.Surplus(ShareKind.Tool, 3, 0, 0, false) == 0,
            "T4. surplus = bag − owed − planNeed − keep; unknown need → 0; a kind kept (-1) → 0");
        var g = new ShareTidyGate();
        Program.Check(g.T1(true, true, "craft") && !g.T1(true, true, ShareTidyGate.TidyKind) && !g.T1(true, false, "craft") && !g.T1(false, true, "craft"), "T5. T1 at the base after a done last step, never again after the tidy step (M5)");
        var leave = St("gather", "CopperOre", 20);
        Program.Check(g.T2(leave, true, true) && !g.T2(leave, true, true) && g.T2(St("gather", "CopperOre", 20), true, true) && !g.T2(St("goto", null), false, true), "T6. T2 once per step object (the same object again: no), a step that does not leave: no");
        g.Failed("llm:a#1", "Wood");
        var p3 = AIShareRules.TidyPlan(bag, g.FailedFor("llm:a#1"));
        Program.Check(Txt(p3) == "Carrot:3/keep5,CopperBar:7/keep3" && g.FailedFor("llm:a#2").Count == 0, "T7. an item whose store failed is out of this plan's tidy (M5); a new plan starts clean");
        // T8 (커밋 9): TidySteps fills the queue's tidy hooks — store <item> keep=<…> chest:x,y per surplus item, T2 only with this plan's walk record
        string sh9 = Src("AIShare.Tidy.cs");
        Program.Check(sh9.Contains("res.Add(new PlanStep(\"store\", t.Item, 0, spot.Key, keep: t.Keep));") && sh9.Contains("if (trigger == \"T2\" && walk == null)"),
            "T8 wiring (커밋 9). TidySteps: the one surplus table over the bag, owed kept for the deposit, failed items left out, a chest per item, T2 needs the walk record");
        Program.Check(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Contains("(코드 단계로 plan에 '(코드: 맡기기/정리)'라고 보인다)"), "T8. the brief says the code steps (맡기기/정리) now that they exist");
    }
}
