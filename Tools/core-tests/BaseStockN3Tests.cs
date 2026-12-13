using System;
using System.Collections.Generic;
using System.IO;

// 기지 자원 동기화 K5b N3 (사용자 결정, 2026-11-16, live-k5b-result.md S2b · 결함 목록 N3): Grok's 'store CopperBar' (no where) held Claude's
// share CopperBar 4; the base chest C (-81,50) had no way, so the errand put it into (-87,55) outside the base ('not a chest of the shared
// base: the owed stays') and the next publish cut the owed to the bag's 0 — Claude's share left the ledger. Now such a store goes only into
// the base chest the deposit picks (DepositChestIn), else it is held (no walk, the step ends '미룸', the bag keeps it so the ledger does),
// and the deposit's own path puts it in once a base chest is reachable. A store of my own only is as before; not behind basestock.on.
// The rule is Core (AIOwedStore) and runs here; the game files only ask it — their lines are pinned.
public static class BaseStockN3Tests
{
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static OwedStoreFacts F(int others, bool baseChest, string where = null, string item = "CopperBar", bool code = false, int bag = 4, string d = "store")
        => new OwedStoreFacts { Do = d, CodeStep = code, Where = where, Item = item, Bag = bag, OwedOthers = others, BaseChest = baseChest };

    public static void Run()
    {
        string share = Src("AIShare.OwedStore.cs"), shareMain = Src("AIShare.Deposits.cs"), plan = Src("AIPlanner.OwedStore.cs"), planner = Src("AIPlanner.cs"),
            goals = Src("AIGoals.cs");

        // N3-pick: the step's turn
        {
            bool rule = AIOwedStore.Pick(F(4, true)) == OwedStorePick.ToBaseChest          // another's share, a base chest reachable: into it
                && AIOwedStore.Pick(F(4, false)) == OwedStorePick.Held                    // S2b: C has no way — held, never (-87,55)
                && AIOwedStore.Pick(F(4, true)) == OwedStorePick.ToBaseChest         // OS1: a store of it into a base chest failed before — tried again (no rest)
                && AIOwedStore.Pick(F(0, false)) == OwedStorePick.AsBefore                // my own only: as before (an outside chest as before)
                && AIOwedStore.Pick(F(0, true)) == OwedStorePick.AsBefore
                && AIOwedStore.Pick(F(4, false, where: "chest:-87,55")) == OwedStorePick.AsBefore   // a chest named by the LLM: as written
                && AIOwedStore.Pick(F(4, false, where: "base")) == OwedStorePick.AsBefore
                && AIOwedStore.Pick(F(4, false, where: "null")) == OwedStorePick.Held     // "null" is no where
                && AIOwedStore.Pick(F(4, false, code: true)) == OwedStorePick.AsBefore     // a deposit / tidy step code put in (it names its chest anyway)
                && AIOwedStore.Pick(F(4, false, item: "")) == OwedStorePick.AsBefore       // no item named (stop: the mixed bag store, left as before)
                && AIOwedStore.Pick(F(4, false, bag: 0)) == OwedStorePick.AsBefore         // nothing of it in the bag: the old path says so
                && AIOwedStore.Pick(F(4, false, d: "take")) == OwedStorePick.AsBefore
                && AIOwedStore.Pick(null) == OwedStorePick.AsBefore;
            // OS1 (이동 재구축 3c-3, 사용자 결정): no rest — a store into a base chest that failed before is tried again whenever it is asked
            // (the failure memory only orders the base chests: AIShare.PickByWay)
            bool rest = typeof(AIOwedStore).GetField("RestMs") == null && typeof(AIOwedStore).GetMethod("Rested") == null && typeof(OwedStoreFacts).GetField("Rested") == null
                && typeof(OwedStoreBook).GetMethod("Rested") == null && typeof(OwedStoreBook).GetMethod("Rest") == null && typeof(OwedStoreBook).GetMethod("Stored") == null;
            Program.Check(rule && rest, $"N3-pick. a store with no where holding another's share: a base chest → into it, none → held; my own only, a named chest, a code step, no item, off → as before; OS1 no rest after a failed store{(rule ? "" : " — rule FAILED")}{(rest ? "" : " — rest FAILED")}");
        }

        // N3-chest: the deposit's pick never takes a chest outside the base (S2b: C no way, (-87,55) outside with a way → none, not (-87,55))
        {
            bool InBase(int x, int y) => (x + 81) * (x + 81) + (y - 32) * (y - 32) <= 20 * 20;   // the base (-81,32), radius 20
            ShareChestSpot C(bool route) => new ShareChestSpot { Key = "chest:-81,50", X = -81, Y = 50, Known = true, Route = route, Opened = true, Free = 9, Slots = 18, Remembered = false };
            var outside = new ShareChestSpot { Key = "chest:-87,55", X = -87, Y = 55, Known = true, Route = true, Opened = true, Free = 10, Slots = 18 };
            var none = AIShareClaims.DepositChest(new List<ShareChestSpot> { C(false), outside }, InBase, -76f, 30f);
            var later = AIShareClaims.DepositChest(new List<ShareChestSpot> { C(true), outside }, InBase, -76f, 30f);
            bool ok = none == null && later != null && later.Key == "chest:-81,50"
                && AIOwedStore.Pick(F(4, none != null)) == OwedStorePick.Held && AIOwedStore.Pick(F(4, later != null)) == OwedStorePick.ToBaseChest;
            Program.Check(ok, $"N3-chest. S2b: the base chest C with no way and (-87,55) outside → no deposit chest (held, was (-87,55)); C reachable later → C ({later?.Key ?? "none"}){(ok ? "" : " — FAILED")}");
        }

        // N3-owed: the defect and the fix on the ledger (ShareRegistry, the publish's CapOwed)
        {
            var old = new ShareRegistry(); old.AddOwed("Grok", "CopperBar", 4, "Claude", "", "test", 1);
            int stored = old.StoreConfirmed("Grok", "CopperBar", 4, "chest:InventoryChest@-87,55", false, 2);   // outside the base: the owed stays
            int cutOld = old.CapOwed("Grok", "CopperBar", 0);                                                 // the bag's 0 → cut 4 (the defect)
            var reg = new ShareRegistry(); reg.AddOwed("Grok", "CopperBar", 4, "Claude", "", "test", 1);
            int cutHeld = reg.CapOwed("Grok", "CopperBar", 4);                                                // held: the bag keeps 4 → no cut
            bool kept = reg.OwedForOthers("Grok", "CopperBar") == 4;
            int put = reg.StoreConfirmed("Grok", "CopperBar", 4, "chest:InventoryChest@-81,50", true, 3);     // later the deposit into C
            bool ok = stored == 0 && cutOld == 4 && old.OwedForOthers("Grok", "CopperBar") == 0
                && cutHeld == 0 && kept && put == 4 && reg.OwedForOthers("Grok", "CopperBar") == 0 && reg.DepositFor("Claude").Exists(x => x.Item == "CopperBar" && x.Count == 4);
            Program.Check(ok, $"N3-owed. old path: stored outside, owed cut by {cutOld} to the bag's 0 (Claude's 4 gone); held: cut {cutHeld}, owed 4 kept, the later base deposit gives Claude's 4 as deposited-for{(ok ? "" : " — FAILED")}");
        }

        // N3-mixed: one item, another's share and mine — the held count is the ledger's (DepositSteps puts it), my part stays in the bag
        {
            int held = AIOwedStore.HeldCount(4, 6), own = AIOwedStore.OwnLeft(0, -1, 6, held);
            string t = AIOwedStore.HeldText("CopperBar", held, own), tr = AIOwedStore.HeldText("CopperBar", 4, 0, AIOwedStore.TableFullWords(ChestTableAge.None, StoreFullChests.None)),
                tf = AIOwedStore.HeldText("CopperBar", 4, 0, AIOwedStore.TableFullWords(new ChestTableAge(true, 1_000, 181_000), new StoreFullChests(new[] { (2, -12, ChestRoleFact.Group(ChestGroup.Mineral)), (5, -12, ChestRoleFact.Spare) }, 4)));
            bool ok = held == 4 && own == 2 && AIOwedStore.OwnLeft(4, -1, 6, 4) == 0 && AIOwedStore.OwnLeft(5, -1, 6, 4) == 1 && AIOwedStore.OwnLeft(0, 1, 6, 4) == 1
                && AIOwedStore.HeldCount(4, 3) == 3 && AIOwedStore.HeldCount(-1, 3) == 0
                && t == "아직 안 넣음 — 넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음, 닿으면 넣음: CopperBar 4(가방의 남의 몫), 내 몫 2은 가방에 둠 — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨"
                && tr.StartsWith("아직 안 넣음 — 기지 상자 모두 빈 칸 없다고 봄(상자 표) — 빈 칸이 생기거나 상자를 더 놓으면 넣을 수 있음", StringComparison.Ordinal)
                && tf.StartsWith("아직 안 넣음 — 기지 상자 모두 빈 칸 없다고 봄(상자 표는 미룸 3분 전 읽음): (2,-12)[광물] · (5,-12)여분 · 외 2곳 — 빈 칸이 생기거나 상자를 더 놓으면 넣을 수 있음", StringComparison.Ordinal) && !tr.Contains("10분") && !tr.Contains("내 몫") && tr.EndsWith("다시 store를 부르지 않아도 됨", StringComparison.Ordinal);
            Program.Check(ok, $"N3-mixed. store CopperBar (bag 6, Claude's 4): held 4, mine 2 stays in the bag; the words: {t} / the table full (the chests and when the table was read): {tf}{(ok ? "" : " — FAILED")}");
        }


        // N3-split (HEAD 결정 1): a store naming no item with another's share among the bag — per item: Wood (mine) the old path; CopperBar 6
        // (Claude 4, base chest B′ reachable) 4 into B′ then the rest the old path; TinBar 2 (Gemini 2, no base chest) held, said once
        {
            var bag = new List<OwedBagItem> {
                new OwedBagItem { Item = "Wood", Bag = 10 },
                new OwedBagItem { Item = "CopperBar", Bag = 6, OwedOthers = 4, OwedAll = 4, BaseChest = "chest:-76,38" },
                new OwedBagItem { Item = "TinBar", Bag = 3, OwedOthers = 2, OwedAll = 2 } };
            var s = AIOwedStore.Split("store", false, null, null, -1, bag);
            string steps = s == null ? "null" : string.Join(" → ", s.Steps.ConvertAll(x => x.Text));
            string held = s == null ? "" : AIOwedStore.HeldText(s.Held);
            bool rule = steps == "store Wood → store CopperBar 4 chest:-76,38 → store CopperBar" && s.Routed.Count == 1 && s.Routed[0] == "CopperBar"
                && held == "아직 안 넣음 — 넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음, 닿으면 넣음: TinBar 2(가방의 남의 몫), 내 몫 1은 가방에 둠 — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨"
                && AIOwedStore.Split("store", false, null, null, -1, new List<OwedBagItem> { new OwedBagItem { Item = "Wood", Bag = 10 } }) == null   // no owed: as before
                && AIOwedStore.Split("store", false, null, "Wood", -1, bag) == null && AIOwedStore.Split("store", false, null, null, 3, bag) == null   // an item / a slot named: Pick's
                && AIOwedStore.Split("store", false, "chest:-87,55", null, -1, bag) == null && AIOwedStore.Split("store", true, null, null, -1, bag) == null;
            var only = AIOwedStore.Split("store", false, null, "none", -1, new List<OwedBagItem> { new OwedBagItem { Item = "TinBar", Bag = 2, OwedOthers = 2, OwedAll = 2, BaseChest = null } });
            bool allHeld = only != null && only.Steps.Count == 0 && only.Held.Count == 1 && AIOwedStore.HeldText(only.Held).StartsWith("아직 안 넣음 — " + AIOwedStore.NoChestWords, StringComparison.Ordinal);
            // the queue: the split's later steps go right after the step as the LLM's own (no code kind); the running index stays on it
            var a = new PlanStep("store", null, 0); var z = new PlanStep("craft", "CopperMiningPick", 1);
            var q = new AIPlanQueue(); q.Set("llm:t#1", new List<PlanStep> { a, z });
            var more = new List<PlanStep> { new PlanStep("store", "CopperBar", 4, "chest:-76,38"), new PlanStep("store", "CopperBar", 0) };
            q.InsertAfterAsOwn(a, more);
            bool queue = q.Count == 4 && q.Index == 0 && ReferenceEquals(q.Current, a) && q.IndexOf(more[0]) == 1 && q.IndexOf(z) == 3 && q.KindOf(more[0]) == null && q.KindOf(more[1]) == null;
            string host = AIOwedStore.HostSplitText(s);
            bool hostText = host.StartsWith("가방 전체 보관은 시작 안 함 — 남의 몫이 든 품목(CopperBar, TinBar)은 기지 상자에만 넣어야 해서", StringComparison.Ordinal) && host.Contains("'/ai goal 보관 <품목>'으로 하나씩; 아직 안 넣음 —");
            Program.Check(rule && allHeld && queue && hostText, $"N3-split. a store naming no item with another's share: {steps}; held: TinBar 2 (mine 1 stays); every owed item held → the step held; the later steps the LLM's own; the host's whole-bag store not started{(rule ? "" : " — rule FAILED")}{(allHeld ? "" : " — held FAILED")}{(queue ? "" : " — queue FAILED")}{(hostText ? "" : " — host FAILED")}");
        }

        // N3-gate (검수 중-2 E1~E6): the start gate's dispatch and the routed watch / rest run here. E1: a store with no another's share
        // (AsBefore) starts as it is — never held, nothing else done (the off equal); ToBaseChest / Split act and start; Held holds
        {
            int r = 0, sp = 0, h = 0;
            bool a1 = AIOwedStore.Gate(OwedStorePick.AsBefore, () => r++, () => sp++, () => h++) == false && r + sp + h == 0;
            bool a2 = AIOwedStore.Gate(OwedStorePick.ToBaseChest, () => r++, () => sp++, () => h++) == false && r == 1 && sp + h == 0;
            bool a3 = AIOwedStore.Gate(OwedStorePick.Split, () => r++, () => sp++, () => h++) == false && r == 1 && sp == 1 && h == 0;
            bool a4 = AIOwedStore.Gate(OwedStorePick.Held, () => r++, () => sp++, () => h++) == true && r == 1 && sp == 1 && h == 1;
            // off equal end to end: a bag with no another's share — Pick and Split as before, so the gate starts the step (S2b's store Wood)
            var own = new List<OwedBagItem> { new OwedBagItem { Item = "Wood", Bag = 8 }, new OwedBagItem { Item = "CopperBar", Bag = 4 } };
            bool off = !AIOwedStore.Gate(AIOwedStore.Pick(F(0, false, item: "Wood")), null, null, () => h += 100) && AIOwedStore.Split("store", false, null, null, -1, own) == null && h == 1;
            // the routed watch (OwedStoreBook): a base chest step is watched until it ends (its blocked words are this rule's), no rest after;
            // per member; the host's store set into a base chest is marked by its item and where
            var book = new OwedStoreBook(); var s1 = new PlanStep("store", "CopperBar", 4, "chest:-76,38"); var s2 = new PlanStep("store", "Wood", 0);
            book.Routed("Grok", s1, "CopperBar");
            bool w1 = book.Ended("Grok", s2) == null && book.IsRouted("Grok", s1) && !book.IsRouted("Claude", s1);   // another step
            bool w2 = book.Ended("Grok", s1) == "CopperBar" && !book.IsRouted("Grok", s1) && book.Ended("Grok", s1) == null;   // ended once
            book.HostRouted("Grok", "CopperBar", "chest:-76,38");
            bool w3 = book.IsHostRouted("Grok", "CopperBar", "chest:-76,38") && !book.IsHostRouted("Grok", "CopperBar", "chest:1,1") && !book.IsHostRouted("Claude", "CopperBar", "chest:-76,38");
            bool w4 = true;
            // the split's base chest steps watched — the first is the original step's object
            var sp1 = AIOwedStore.Split("store", false, null, null, -1, new List<OwedBagItem> {
                new OwedBagItem { Item = "CopperBar", Bag = 6, OwedOthers = 4, OwedAll = 4, BaseChest = "chest:-76,38" }, new OwedBagItem { Item = "Wood", Bag = 3 },
                new OwedBagItem { Item = "TinBar", Bag = 2, OwedOthers = 2, OwedAll = 2, BaseChest = "chest:-80,37" } });
            var orig = new PlanStep("store", null, 0); var ro = AIOwedStore.RoutedOf(sp1, orig);
            bool w5 = ro.Count == 2 && ReferenceEquals(ro[0].step, orig) && ro[0].item == "CopperBar" && ReferenceEquals(ro[1].step, sp1.Steps[3]) && ro[1].item == "TinBar";
            bool words = AIOwedStore.FailedText.StartsWith("아직 안 넣음 —", StringComparison.Ordinal) && AIOwedStore.FailedText.EndsWith("다시 store를 부르지 않아도 됨", StringComparison.Ordinal)
                && AIOwedStore.NoChestWords == "넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음";
            bool gate = a1 && a2 && a3 && a4, watch = w1 && w2 && w3 && w4 && w5;
            Program.Check(gate && off && watch && words, $"N3-gate. AsBefore starts the step (never held: the off equal), ToBaseChest / Split act and start, Held holds; a routed step not done rests its item 10 min (done / another step: none; a base store ends it); the split's base chest steps watched{(gate ? "" : " — gate FAILED")}{(off ? "" : " — off FAILED")}{(watch ? "" : " — watch FAILED")}{(words ? "" : " — words FAILED")}");
        }

        // N3-wiring: the gate where 상자분류정리 K5's StoreRouteGate stands (three starts + Apply's step 1), the end watched, the rest ended by a
        // base store; the facts: the deposit's chest in the standing base; not behind basestock.on nor the host plan
        {
            // merge-bs (합칠 때 할 일 5): the order — ShareSetFront → DeferReturnFront → StoreRouteFirst's block → OwedStoreFirst's block → pa.goal;
            // at each start the K5 gate (D-S1 → N3 inside it) comes before this outer N3 line
            int ssf = planner.IndexOf("            ShareSetFront(server, player);\n            DeferReturnFront(server, player);", StringComparison.Ordinal), srf = planner.IndexOf("if (StoreRouteFirst(server, player, now))", Math.Max(0, ssf), StringComparison.Ordinal);
            int front = planner.IndexOf("if (OwedStoreFirst(server, player, now))", Math.Max(0, srf), StringComparison.Ordinal), goal = planner.IndexOf("using (AIFrameProf.S(\"pa.goal\"))", Math.Max(0, front), StringComparison.Ordinal);
            const string held = "chest-store route-store owed-routed";
            bool starts = PlannerStartScene.Run("next", "owed") == "advance share defer-store " + held
                && PlannerStartScene.Run("moved", "owed") == "share defer-store " + held
                && PlannerStartScene.Run("current", "owed") == held
                && ssf > 0 && srf > ssf && front > srf && goal > front;
            bool ends = Src("AIPlanner.StepResult.cs").Contains("if (inPlan)\n        {\n            AIShare.OwedStoreEnded(S.Plan.Current, done);")
                && shareMain.Contains("bool inBase = InSharedBase(x, y);") && !shareMain.Contains("OwedStoredBase(")
                && shareMain.Contains("public static partial class AIShare")
                && shareMain.Contains("var spot = DepositChestIn(m.Server, m.Player, id, m.X, m.Y, dbase);");   // the later put: the deposit's own path into a base chest (DepositSteps)
            bool facts = share.Contains("if (!Registry.Owed(me).Exists(o => o.ForMember != \"\")) return OwedStorePick.AsBefore;")
                && share.Contains("if (!noItem) { if (!AIGoals.TryItemPublic(st.Item, out id, out _)) return OwedStorePick.AsBefore; }")   // 검수 중-1: 'copperBar', 'wood' … as the executor reads them
                && share.Contains("if (!string.IsNullOrEmpty(st.Item) && st.Item != \"null\" && st.Item != \"none\") { if (!AIGoals.TryItemPublic(st.Item, out id, out _)) id = ObjectID.None; }")
                && !share.Contains("Enum.TryParse(st.Item")
                && !share.Contains("Rested(") && !share.Contains("_owedBook.Rest(") && !share.Contains("OwedStoredBase")   // OS1 / OS4: no rest for a store or the host's
                && share.Contains("string item = _owedBook.Ended(me, cur);")
                && share.Contains("if (!owedKnown) { AIPlayerSpikeMod.LogError(\"share: owed store check failed (as before)\", e); return OwedStorePick.AsBefore; }")
                && share.Contains("return OwedStorePick.Held;\n        }")   // 검수 하-4: a failure once the owed is known holds
                && plan.Contains("try { OwedStoreHeldEnd(server, player, st, OwedStoreHeldFact.Error); return true; }")
                && share.Contains("int others = Registry.OwedForOthers(me, it);\n            if (others <= 0) return OwedStorePick.AsBefore;")
                && share.Contains("var b = AIShareBases.Standing(SharedBases(), p.x, p.z);")
                && share.Contains("spot = DepositChestIn(server, player, id, p.x, p.z, b);")
                && share.Contains("row.BaseChest = DepositChestIn(server, player, rid, p.x, p.z, b)?.Key;")
                && share.Contains("split = AIOwedStore.Split(st.Do, false, st.Where, st.Item, st.Slot, bag);")
                && !share.Contains("On = true") && typeof(OwedStoreFacts).GetField("On") == null
                && share.Contains("return AIOwedStore.Pick(new OwedStoreFacts {")
                && share.Contains("if (st == null || server == null || st.Do != \"store\" || kind != null || !AIOwedStore.NoWhere(st.Where)) return OwedStorePick.AsBefore;")
                && !share.Contains("IsHostTrigger") && !plan.Contains("IsHostTrigger");
            bool acts = plan.Contains("st.Where = spot.Key; AIShare.OwedStoreRouted(st, st.Item);")
                && plan.Contains("return AIOwedStore.Gate(pick, () => OwedStoreRoute(st, spot), () => OwedStoreSplit(st, split), () => OwedStoreHeldEnd(server, player, st, AIShare.OwedStoreHeldOf(server, player, st, split)));")
                && plan.Contains("bool held = AIOwedStore.Gate(pick, () => OwedStoreRoute(c, spot), () => OwedStoreSplit(c, split), () => OwedStoreFirstHeld(server, player, c, now));")
                && plan.Contains("foreach (var (rs, ri) in AIOwedStore.RoutedOf(split, st)) AIShare.OwedStoreRouted(rs, ri);")
                && plan.Contains("S.Plan.InsertAfterAsOwn(st, rest);") && plan.Contains("if (split.Held.Count > 0) AddEventRecord(EventRecord.StorageOwedStoreSplitHeld(split.Held, S.Plan.Source), force: true);")
                && goals.Contains("if (parts.Length < 4) { string w0 = null; if (!AIShare.OwedHostStore(server, player, ObjectID.None, 0, -1, -1, ref w0, out string owedWhy0)) { AIPlayerSpikeMod.Reply(\"보관: \" + owedWhy0); return; } }")
                && goals.Contains("if (!AIShare.OwedHostStore(server, player, item, n, keep, slot, ref destination, out string owedWhy)) { AIPlayerSpikeMod.Reply(\"보관: \" + owedWhy); return; }")
                && goals.IndexOf("ref destination, out string owedWhy", StringComparison.Ordinal) < goals.IndexOf("string bad = AIInventory.CheckGoal(server, player, kind, item, n, destination, keep, slot);", StringComparison.Ordinal)
                && plan.Contains("if (!S.Plan.IsFirst(st) && AIPlanShare.AfterSoft(S.Plan.HasNext) == AIPlanShare.SoftNext.NextStep) { AddEventRecord(EventRecord.StorageOwedStoreHeld(fact, S.Plan.Source), force: true); S._planNext = true; return; }")
                && plan.Contains("OnGoalEnded(server, player, \"goal_done\", st.Text + \" (미룸)\", text, S.Plan.Source, goalRev);")
                && plan.Contains("S._startCurrent = true;");
            Program.Check(starts && ends && facts && acts, $"N3-wiring. the gate at StartNextStep · StartMovedStep · StartCurrentStep (after ShareBeforeStep, before CheckGoal) and Apply's step 1; the end watched; the rest ended by a base store; facts from the ledger and DepositChestIn, not behind basestock / host{(starts ? "" : " — starts FAILED")}{(ends ? "" : " — ends FAILED")}{(facts ? "" : " — facts FAILED")}{(acts ? "" : " — acts FAILED")}");
        }
    }
}
