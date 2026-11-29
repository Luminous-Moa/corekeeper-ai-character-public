// C5 상자 기억 (base14b 실기, work/2026-11/2026-11-14-C5상자기억/fix.md): the live log scenes put into numbers and run on the Core the game
// uses — before (the old rule, written out here as it was) and after the fix.
using System;
using System.Collections.Generic;

public static class C5ChestMemTests
{
    const long U0 = 1_800_000_000;   // the log's t (seconds) as the unix seconds of the scene
    static long U(double t) => U0 + (long)Math.Floor(t);
    static readonly CraftScriptParams P = CraftScriptParams.Default;

    // ---- 결함 1 (seg-k-sp-l1b t=2302.1~2337.9): Claude took CopperBar 7 (mine 4, to deposit 3) and stored the 3 in chest:-80,37 at t=2304.2
    // (then EarPlate, Fiber, Mushroom, ScrapPart; its last opening t=2306.2: "든 것 Mushroom 19, CopperBar 3, EarPlate 1, Fiber 2, ScrapPart 4").
    // Gemini had opened that chest last at t=2273.3 ("든 것 Mushroom 6"). Its plan 'smelt take 2 → gather Wood 4 → craft CopperMiningPick 1
    // station:CopperWorkbench@-84,36' took 1 bar (t=2320.9), gathered Wood 30 tiles away, and at t=2337.9 the craft step (the workbench out of
    // view) counted its own memory of the chests beside it: '재료 부족: CopperBar 1/2(가방 1, 제작대 곁 상자 0)' → C5 'no way to fill' → stop.
    public static void Run1()
    {
        const string Bench = "station:CopperWorkbench@-84,36";
        long myOpened = U(2273.3), boardMs = U(2306.2) * 1000;
        var mine = new Dictionary<string, int> { ["Mushroom"] = 6 };
        var board = new Dictionary<string, int> { ["Mushroom"] = 19, ["CopperBar"] = 3, ["EarPlate"] = 1, ["Fiber"] = 2, ["ScrapPart"] = 4 };
        int Mine(string it) => mine.TryGetValue(it, out int n) ? n : 0;
        int Board(string it) => board.TryGetValue(it, out int n) ? n : 0;
        // the chest is 4.1 tiles from the workbench (the button's 10)
        Program.Check(Math.Sqrt(4 * 4 + 1 * 1) <= AISmeltRules.ChestRange, "C5M-1 scene: chest:-80,37 lies within the button's 10 tiles of CopperWorkbench@-84,36");

        // the count beside the workbench: before — my memory (openedUnix != 0 → its items); after — ChestNewest
        int before = myOpened != 0 ? Mine("CopperBar") : 0;
        int after = ChestNewest.Count(myOpened, Mine("CopperBar"), true, boardMs, Board("CopperBar"), out bool known, out bool fromBoard);
        Program.Check(before == 0 && after == 3 && known && fromBoard,
            $"C5M-1 count: CopperBar beside the workbench — before {before} (Gemini's look of t=2273), after {after} (Claude's opening of t=2306 on the board, 33 s later)");

        // ① rules (AIBrain.CraftMaterialFacts → AICraftScript.Decide): bag 1, need 2; the remembered workbench out of view (StationWalk row)
        CraftPick Decide(int chest)
        {
            var f = new CraftFacts { Step = GoalKind.Craft, Now = 0, StepKey = "s1", Hp = 127, MaxHp = 127, Hunger = 80 };
            int bag = 1, need = 2;
            if (bag + chest < need) { f.MaterialShort = true; f.ShortItem = "CopperBar"; f.ShortText = $"CopperBar {bag + chest}/{need}(가방 {bag}, 제작대 곁 상자 {chest})"; }
            var rows = new List<CraftRow> { new CraftRow { Kind = "walk", Key = "walk:" + Bench, ExKey = "walk:" + Bench, Role = CraftRole.StationWalk } };
            return new CraftScriptState(1).Decide(rows, f, P);
        }
        var pb = Decide(before); var pa = Decide(after);
        Program.Check(pb.Blocked && pb.BlockedWhy == "재료 부족: CopperBar 1/2(가방 1, 제작대 곁 상자 0)" && pb.Rule == "C-막힘",
            $"C5M-1 before (① rules): blocked '{pb.BlockedWhy}' — the live log's words at t=2337.9");
        Program.Check(!pa.Blocked && pa.Index == 0 && pa.Rule == "C3-제작대로",
            $"C5M-1 after (① rules): not short (1 + 3 ≥ 2) → {pa.Rule} (walks to the workbench; the button takes the bar from chest:-80,37 there)");

        // the plan walk / C5 from the craft step (AIPlanner.C5Fill → AIPlanMaterials.Fill): the same count beside the workbench
        PlanFillResult Walk(int near, out bool filled, out PlanStep craft)
        {
            craft = new PlanStep("craft", "CopperMiningPick", 1, Bench);
            var plan = new List<PlanStep> { craft };
            var w = new PlanWorld();
            foreach (var kv in new Dictionary<string, int> { ["CopperBar"] = 1, ["Wood"] = 5 }) { w.BagMaterial[kv.Key] = kv.Value; w.BagTotal[kv.Key] = kv.Value; }
            w.Craft = (item, where) => item == "CopperMiningPick" ? new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 2), ("Wood", 4) } } : null;
            w.Smelt = (output, where) => null;   // no ore left in the bag (the furnace's 4 bars were taken: Claude 7 incl. 3 to deposit, Gemini 1)
            w.NearStation[Bench + "|CopperBar"] = near; w.NearStation[Bench + "|Wood"] = 0;
            var pc = new PlanChest { Key = "-80,37", X = -80, Y = 37 }; foreach (var kv in mine) pc.Items[kv.Key] = kv.Value; w.Chests.Add(pc);   // takes still go by my memory
            var f = AIPlanMaterials.Fill(plan, w);
            AIPlanReceive.C5Inserts(f, craft, out filled);
            return f;
        }
        var fb = Walk(before, out bool filledB, out _); var fa = Walk(after, out bool filledA, out _);
        string lb = AIPlanMaterials.LogLine(fb), la = AIPlanMaterials.LogLine(fa);
        Program.Check(!filledB && fb.Inserts.Count == 0 && fb.Before.Direct.Count == 1 && fb.Before.Direct[0].Item == "CopperBar" && fb.Before.Direct[0].Missing == 1 && lb.Contains("가방 1, 제작대 곁 상자 0"),
            $"C5M-1 before (C5 walk): short CopperBar 1, nothing to put in — 'no way to fill — {lb}'");
        Program.Check(!fa.Before.Short && fa.Inserts.Count == 0,
            $"C5M-1 after (C5 walk): the craft is covered (bag 1 + beside the workbench 1 of 3) — no shortage ({la})");
    }

    // the rule's numbers: whose opening counts
    public static void RunRule()
    {
        long me = U(100);
        int a = ChestNewest.Count(me, 5, true, U(90) * 1000, 2, out bool ka, out bool ba);      // mine newer
        int b = ChestNewest.Count(me, 5, true, U(100) * 1000, 2, out bool kb, out bool bb);     // the same second → mine
        int c = ChestNewest.Count(0, 0, true, U(90) * 1000, 2, out bool kc, out bool bc);       // never opened by me, a member did
        int d = ChestNewest.Count(0, 0, false, 0, 0, out bool kd, out bool bd);                 // no one ever saw inside
        int e = ChestNewest.Count(me, 5, false, U(120) * 1000, 9, out bool ke, out bool be);     // the board row was never opened
        int g = ChestNewest.Count(me, 5, true, U(120) * 1000, 0, out bool kg, out bool bg);     // emptied by another later
        Program.Check(a == 5 && ka && !ba && b == 5 && kb && !bb && c == 2 && kc && bc && d == 0 && !kd && !bd && e == 5 && ke && !be && g == 0 && kg && bg,
            $"C5M rule: my later look stands ({a}); the same second → mine ({b}); a chest only another opened → known, its count ({c}); never seen inside → unknown ({kd}); an unopened board row → mine ({e}); emptied by another later → 0 ({g})");
    }

    // ---- 검수 M1: the L1b scene with the 3 bars beside the workbench held by another plan (all in the shared base's chest). Out of view the
    // ① rules now make the share check the in-view press makes (AICraft.ShareDrawShortAt → AIPlanShare.Need + AIShareRules.ChestDrawCheck):
    // my usable part of them 0 → short for sure (no walk); 1 → enough (walks to the workbench)
    public static void RunM1()
    {
        const string Head = "공용: 남의 계획 몫이라 쓰지 않음 — ";   // AICraft.ShareShortHead
        int bag = 1, need = 2, near = 3, nearShared = 3;
        CraftPick Decide(int usable, bool check, out string text)
        {
            var f = new CraftFacts { Step = GoalKind.Craft, Now = 0, StepKey = "s1", Hp = 127, MaxHp = 127, Hunger = 80 };
            text = "";
            if (bag + near < need) f.MaterialShort = true;   // the counts alone: 1 + 3 ≥ 2 → not short
            if (!f.MaterialShort && check)
            {
                var needs = new List<DrawNeed> { AIPlanShare.Need("CopperBar", need, bag, 0, near, near - nearShared) };
                var s = AIShareRules.ChestDrawCheck(needs, _ => new ShareCount { UsableNow = usable });
                if (s.Count > 0) { f.MaterialShort = true; f.ShortText = text = Head + AIShareRules.DrawShortText(s); f.ShortItem = "CopperBar"; }
            }
            var rows = new List<CraftRow> { new CraftRow { Kind = "walk", Key = "walk:wb", ExKey = "walk:wb", Role = CraftRole.StationWalk } };
            return new CraftScriptState(1).Decide(rows, f, P);
        }
        var before = Decide(0, false, out _);
        var none = Decide(0, true, out string t0);
        var one = Decide(1, true, out string t1);
        Program.Check(before.Rule == "C3-제작대로" && !before.Blocked, $"C5M-M1 before: the board's 3 held by another plan, my share 0 → still {before.Rule} (the walk for nothing)");
        Program.Check(none.Blocked && none.Rule == "C-막힘" && t0.StartsWith(Head) && none.BlockedWhy.Contains(Head),
            $"C5M-M1 after, my share 0: short for sure, no walk — '{none.BlockedWhy}'");
        Program.Check(!one.Blocked && one.Rule == "C3-제작대로" && t1 == "", $"C5M-M1 after, my share 1: bag 1 + 1 of the 3 = 2 → {one.Rule}");
    }

    // ---- 결함 2 (base14b: 'the record of … ended — seen with none of it' 5 lines, all 'expected out already'): the line only while some of it
    // should still come out
    public static void Run2()
    {
        SmeltLoad L(int expected, int taken, double ready) => new SmeltLoad { Key = "station:Furnace@-83,29", Output = "CopperBar", Input = "CopperOre", Expected = expected, Taken = taken, ReadyUnix = U(ready) };
        // the five live lines (t, expected, taken; the expected end already passed: 'already')
        var live = new List<(string who, double t, SmeltLoad l)>
        {
            ("Grok", 1146.0, L(4, 4, 1140)), ("Grok", 1512.1, L(4, 4, 1500)), ("Claude", 2321.8, L(4, 7, 2306)),
            ("Claude", 4686.2, L(10, 0, 4600)), ("Claude", 4817.2, L(5, 5, 4800)),
        };
        int oldSaid = live.Count;   // before: every LoadOver end was said
        int newSaid = live.FindAll(x => AISmeltRules.EndedEarly(x.l, U(x.t))).Count;
        Program.Check(oldSaid == 5 && newSaid == 0,
            $"C5M-2 live lines: before {oldSaid} said (4 taken ≥ expected, 1 an old record taken 0 — all past their end), after {newSaid}");
        // the false 'empty' this line is for (K3 결함 R2, k1w2 t=2094: 12 put at 2093.9, 7 s a bar, the record ended at once with 0 taken)
        var k1w2 = L(12, 0, 2093.9 + 12 * 7);
        bool early = AISmeltRules.EndedEarly(k1w2, U(2098.0)), partly = AISmeltRules.EndedEarly(L(4, 1, 2330), U(2320)), allTaken = AISmeltRules.EndedEarly(L(4, 4, 2330), U(2320));
        Program.Check(early && partly && !allTaken && !AISmeltRules.EndedEarly(null, U(0)),
            $"C5M-2 still said: a record ended {U(2093.9 + 12 * 7) - U(2098.0)}s before its end with 0 of 12 taken ({early}); 1 of 4 taken with 10 s left ({partly}); all of mine taken → silent ({allTaken})");
    }

    // the places read from the sources
    public static void RunWiring()
    {
        string Src(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }
        string facts = Between(Src("AIBrain.CraftScript.cs"), "private static void CraftMaterialFacts(", "\n    }\n");
        string craftOf = Between(Src("AIPlanner.Materials.cs"), "PlanCraftCost CraftOf(string item, string where)", "crafts[k] = c; return c;");
        string sm = Src("AISmelt.cs"), mats = Between(sm, "internal static void Materials(World w, Entity p, Known k, ObjectID id,", "\n    }\n");
        string helper = Between(Src("AICraft.cs"), "internal static int NewestChestCount(", "\n    }\n");
        Program.Check(facts.Contains("int n = AICraft.NewestChestCount(c, x.id, out bool known);") && facts.Contains("if (!known) { f.ChestUnknown = true; continue; }") && !facts.Contains("c.openedUnix == 0"),
            "C5M-1 wiring: the ① rules count the chests beside a remembered station by their latest opening (unknown only when no one saw inside)");
        Program.Check(craftOf.Contains("near += AICraft.NewestChestCount(ch, cid, out _);") && mats.Contains("chests += AICraft.NewestChestCount(c, id, out _);"),
            "C5M-1 wiring: the plan walk (P1 / C5 / the share walk) and the smelt put's chests beside a station out of view count the same");
        Program.Check(helper.Contains("AIShare.Board.Chests.TryGetValue(key, out var bc)") && helper.Contains("ChestNewest.Count(c.openedUnix, mine, bOpened, bMs, bn, out known, out bool fromBoard)") && helper.Contains("CHEST-NEWEST"),
            "C5M-1 wiring: the helper reads the shared board's row of that chest (read only) and says once when it counted from it");
        Program.Check(Between(Src("AIPlanner.Materials.cs"), "foreach (var ch in AIBase.KnownChests())", "w.Craft = ").Contains("if (ch.openedUnix == 0 || ch.items == null) continue;"),   // 기지 자원 동기화 K3 #5: KnownChests = OwnChests while basestock.on is off
            "C5M-1 wiring: the chests a C5 take may come from stay my own memory (the take's errand lists what my memory holds)");
        string atShare = Between(Src("AICraft.cs"), "internal static string ShareDrawShortAt(", "\n    }\n");
        Program.Check(facts.Contains("string share = AICraft.ShareDrawShortAt(memTile.Value, counted);") && facts.IndexOf("if (!f.MaterialShort && remembered)") > facts.IndexOf("string share = AICraft.ShareDrawShort(server, player, sel);")
            && atShare.Contains("AIPlanShare.Need(h.item, h.need, h.bag, owed, h.chests, h.chests - AIShare.NearShared(h.item, tile.x, tile.y, h.chests))") && atShare.Contains("AIShare.ChestDrawCheck(needs)") && atShare.Contains("if (!AITestSwitches.CraftScript"),
            "C5M-M1 wiring: out of view the ① rules make the in-view share check on the remembered counts (read-only share API), after the in-view one");
        Program.Check(helper.IndexOf("if (!AITestSwitches.CraftScript) { known = c.openedUnix > 0; return known ? mine : 0; }") > 0 && helper.IndexOf("if (!AITestSwitches.CraftScript)") < helper.IndexOf("AIShare.Board"),
            "C5M-I4 wiring: with craftscript.off the count is my memory alone (the base's), before any board read");
        string obs = Between(sm,"public static void Observe(World server, Entity player, float3 pos, long unix)", "\n    }\n");
        Program.Check(obs.IndexOf("if (AISmeltRules.EndedEarly(l, unix))") > 0 && obs.IndexOf("if (AISmeltRules.EndedEarly(l, unix))") < obs.IndexOf("seen with none of it") && obs.Contains("expected out in {l.ReadyUnix - unix}s)"),
            "C5M-2 wiring: the 'seen with none of it' line is said only when the record ended early");
    }
}
