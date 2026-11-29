// GF15: 채집결함고침 (실기 15판 결함 1 · 2 · 4 → 이 작업의 묶음 1 · 2 · 3; live-result-15.md '새 결함 후보')
//   1  line 1 reads the pick the plan mines with plus the spare picks a swap reaches (AIGatherHand.PickDurability)
//   2  Q2's off-goal ore rows survive the goal refinement (FieldChoice.handOffOre; AIBrain.GatherHandOffMark behind gatherhand.on)
//   3  while line 4 holds (health low, waiting to heal) the gather script rests instead of exploring (HandRest / HandRestPick)
// Everything here is behind the hand rules (GatherFacts.Hand / gatherhand.on): the 'off' scenes check the script as before.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class GatherFix15Tests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run() { Pick(); K3Off(); PickScript(); OffOreRefine(); OffOreWiring(); OffOreRecord(); Rest(); RestStop(); RestKnownExit(); RestOff(); RestEat(); RestGiveUp(); RestAgain(); RestKeep(); RestQ2(); RestAsk(); RestFall(); RestAside(); }

    static GatherRow Rem(int x, int y, int walk, int walls, int hits) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, Remembered = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = hits, Dist = walk, Seen = "1분_전" };
    static GatherRow Exit(int gx, int gy, int gateSteps, int path, float fx, float fy, string id, bool known = false) => new GatherRow { Kind = "explore", Key = $"travel:area:{id}:{gx},{gy}", ExKey = $"exit:{gx},{gy}",
        Dist = gateSteps, X = gx, Y = gy, GateSteps = gateSteps, Path = path, ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, HasFrontier = !known, FX = fx, FY = fy, Visits = known ? 1 : 0, Rec = known ? "가봄" : "미탐색" };
    static GatherRow Off(int x, int y, string item, int seen) => new GatherRow { Kind = "mine", Key = $"mine:{x},{y}", ExKey = $"mine:{x},{y}", OffOre = true, Item = item, OreSeen = seen, HasPos = true, X = x, Y = y, Dist = (float)Math.Sqrt(x * x + y * y) };
    static GatherRow Eat() => new GatherRow { Kind = "eat", Key = "eat:Heal", ExKey = "eat:Heal", Heal = true };
    static GatherRow Ctl(string kind) => new GatherRow { Kind = kind, Key = kind == "stop_action" ? "control:stop" : kind, ExKey = kind };
    static GatherFacts F(float now, float x, float y, int hp = 100, int pick = 400, string running = "", bool hand = true) => new GatherFacts { Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = 80,
        PickDur = pick, PickSpare = 0, BagEmpty = 20, Hand = hand, HandQ2 = hand, RunningKey = running, GoalCount = 0, GoalLeft = 2 };

    // ---- 1: the durability line 1 reads (실기 15 B1: WoodMiningPick 122 held, CopperMiningPick 400 in the bag, hits 123)
    static void Pick()
    {
        var gear = new List<GearItem>
        {
            new GearItem(0, "WoodMiningPick", 0, GearRole.Pick, 122, 200, held: true),
            new GearItem(12, "CopperMiningPick", 0, GearRole.Pick, 400, 400),
            new GearItem(13, "WoodMiningPick", 0, GearRole.Pick, 0, 200),        // broken: nothing to swap in
            new GearItem(45, "TinMiningPick", 0, GearRole.Pick, 500, 500),       // beyond the main inventory (a pouch): never swapped in
            new GearItem(2, "WoodSword", 0, GearRole.Melee, 50, 100),            // not a pick
            new GearItem(3, "LaserDrillTool", 0, GearRole.MiningWeapon, 30, 100) // a mining weapon: ChooseSlot / BagTool take it for a wall
        };
        int total = AIGatherHand.PickDurability(gear, "WoodMiningPick", 40, out int held, out int spare, out int max);
        Program.Check(total == 552 && held == 122 && spare == 430 && max == 200,
            $"GF15-pick: the held WoodMiningPick 122 + the bag's CopperMiningPick 400 + the hotbar's LaserDrillTool 30 = {total} (held {held}, spare {spare}, max {max}); broken, pouch and sword not counted");
        int bare = AIGatherHand.PickDurability(gear, "맨손", 40, out int h2, out int s2, out _);
        Program.Check(bare == -1 && h2 == -1 && s2 == 0, $"GF15-pick: bare hands → -1 (line 1 skipped as before) — {bare}/{h2}/{s2}");
        // CanHold names the bag pick when the held one is broken: that one is 'held', the rest spare
        var g2 = new List<GearItem> { new GearItem(0, "WoodMiningPick", 0, GearRole.Pick, 0, 200, held: true), new GearItem(12, "CopperMiningPick", 0, GearRole.Pick, 400, 400) };
        int t2 = AIGatherHand.PickDurability(g2, "CopperMiningPick", 40, out int h3, out int s3, out _);
        Program.Check(t2 == 400 && h3 == 400 && s3 == 0, $"GF15-pick: a broken held pick and the bag's pick CanHold names → {t2} (held {h3}, spare {s3})");
        // 개정 1 (검수 좋음 3): a weaker spare counts by its mining damage (h2: copper 30 held with 1 left, wood 20 with 116 → 77);
        // a stronger one at its amount; a chosen hand record (no swap) → the held pick alone
        var g3 = new List<GearItem> { new GearItem(0, "CopperMiningPick", 0, GearRole.Pick, 1, 400, held: true, mineDamage: 30), new GearItem(12, "WoodMiningPick", 0, GearRole.Pick, 116, 200, mineDamage: 20) };
        int t3 = AIGatherHand.PickDurability(g3, "CopperMiningPick", 40, out _, out int s4, out _);
        var g4 = new List<GearItem> { new GearItem(0, "WoodMiningPick", 0, GearRole.Pick, 122, 200, held: true, mineDamage: 20), new GearItem(12, "CopperMiningPick", 0, GearRole.Pick, 400, 400, mineDamage: 30) };
        int t4 = AIGatherHand.PickDurability(g4, "WoodMiningPick", 40, out _, out int s5, out _);
        int t5 = AIGatherHand.PickDurability(g4, "WoodMiningPick", 40, out int h5, out int s6, out _, swaps: false);
        Program.Check(t3 == 78 && s4 == 77 && t4 == 522 && s5 == 400 && t5 == 122 && h5 == 122 && s6 == 0,
            $"GF15-pick damage: weaker spare 116 × 20/30 → {s4} (total {t3}); stronger spare at its amount → {t4}; chosen hand (no swap) → {t5} (spare {s6})");
        // the wiring: the gather script's read goes through it (a chosen hand record: no swap)
        string gh = Src("AIBrain.GatherHand.cs");
        Program.Check(gh.Contains("bool swaps = !AIInventory.TryChosenHand(server, player, true, out _, out _, out _);") && gh.Contains("dur = AIGatherHand.PickDurability(gear, what, mainEnd, out held, out spare, out max, swaps);"),
            "GF15-pick wiring: GatherPickDurability = AIGatherHand.PickDurability, no spare with a chosen hand record");
    }

    // 개정 1 (검수 M1, HEAD 결정): without gatherhand.on the craft side's K3 reads the held pick alone, as before 채집결함고침 1 —
    // the summed value only with the switch. The read (AIBrain.GatherWays.cs BeginRememberedWay) and K3's line 1 on it:
    static void K3Off()
    {
        string gw = Src("AIBrain.GatherWays.cs");
        int read = gw.IndexOf("GatherPickDurability(server, player, out int dur, out _, out _, out _, out int held);", StringComparison.Ordinal);
        int off = gw.IndexOf("if (!AITestSwitches.GatherHand) dur = held;", StringComparison.Ordinal);
        int job = gw.IndexOf("return new RememberedWayJob(cands, dur,", StringComparison.Ordinal);
        Program.Check(read > 0 && off > read && job > off, "GF15-K3 off: BeginRememberedWay gives K3 the held pick alone without gatherhand.on (the sum only with it)");
        // B1's numbers through K3's line 1: held 122 (switch off) → no (line 1, as before); summed 522 (switch on) → past line 1
        var w = new GatherWayFact { Found = true, Walk = 85, Walls = 41, Hits = 123, Cost = 126, Durability = 122 };
        var off1 = AIGatherHand.Q1Rule(w.Q1(127, 127), P, fromAbove: true); w.Durability = 522; var on1 = AIGatherHand.Q1Rule(w.Q1(127, 127), P, fromAbove: true);
        Program.Check(!off1.Yes && off1.Line == "1" && on1.Line != "1", $"GF15-K3 off: K3 line 1 with the held 122 → {off1} (as before); with the sum 522 → {on1}");
    }

    // the B1 scene through the script: 5 remembered targets, hits 123; held 122 alone → line 1 holds all; with the bag's 400 → a trip
    static void PickScript()
    {
        List<GatherRow> Rows() => new List<GatherRow> { Rem(-46, 89, 85, 41, 123), Rem(45, 75, 118, 33, 150), Rem(-94, -18, 123, 8, 130), Ctl("wait") };
        var old = new GatherScriptState(1501).Decide(Rows(), F(10f, 0f, 0f, pick: 122), P);
        var st = new GatherScriptState(1501); var now = st.Decide(Rows(), F(10f, 0f, 0f, pick: 522), P);
        var recs = st.TakeHandRecords();
        Program.Check(old.Rule != "R6b-기억한대상" && now.Rule == "R6b-기억한대상" && !recs.Any(r => r.Line == "1"),
            $"GF15-pick B1: pick 122 + spare 400 against 123 hits → {now.Rule} (no line 1; the held pick alone gave {old.Rule})");
    }

    // ---- 2: Refine keeps the hand rules' off-goal ore row, drops any other unrelated gathering as before
    static void OffOreRefine()
    {
        var g = new FieldGoal { kind = GoalKind.Gather, item = "TinOre" }; g.wanted.Add("TinOre");
        FieldChoice M(string key, bool off) { var c = new FieldChoice { kind = "mine", key = key, desc = "mine " + key, visible = true, handOffOre = off }; c.products.Add("CopperOre"); return c; }
        var list = new List<FieldChoice> { M("mine:1,0", true), M("mine:2,0", false), new FieldChoice { kind = "explore", key = "travel:explore:a", desc = "explore" } };
        string log = AIFieldChoices.Refine(list, g);
        Program.Check(!list[0].removed && list[1].removed && log.Contains("목표와 무관한 채집 mine 1"),
            $"GF15-q2 refine: the marked off-goal ore mine stays, the unmarked one goes as before ('{log}')");
        var l2 = new List<FieldChoice> { M("mine:1,0", false), M("mine:2,0", false) };
        string log2 = AIFieldChoices.Refine(l2, g);
        Program.Check(l2.All(c => c.removed) && log2.Contains("목표와 무관한 채집 mine 2"), $"GF15-q2 refine: without a mark (gatherhand.on off) both go as in 15 q2a ('{log2}')");
    }

    // the brain: the mark is made behind gatherhand.on while the gather script decides, from Compose's own nearest-off-ore pick
    static void OffOreWiring()
    {
        string loop = Src("AIBrain.Loop.cs"), gh = Src("AIBrain.GatherHand.cs");
        int at = loop.IndexOf("string removed = AIFieldChoices.Refine(fl, g);", StringComparison.Ordinal);
        int mark = loop.IndexOf("if (AITestSwitches.GatherHand) GatherHandOffMark(server, player, candidates, fl);", StringComparison.Ordinal);
        Program.Check(at > 0 && mark > 0 && mark < at && gh.Contains("var keep = GatherHandOffOres(server, candidates, c => c.entity == Entity.Null, pos.x, pos.z);") && gh.Contains("fl[i].handOffOre = true;"),
            "GF15-q2 wiring: RefineForGoal marks the off-ore rows (GatherHandOffOres, the same nearest DirectOffOres) before Refine, behind gatherhand.on");
    }

    // ---- 3: line 4 — a far remembered target (cost 110 > 40), new ground 3 tiles away, health 30 %: no exploration, it rests
    static void Rest()
    {
        var st = new GatherScriptState(1531);
        var target = Rem(0, 90, 100, 10, 20); var exit = Exit(3, 0, 3, 35, 35f, 0f, "a");
        var a = st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 30), P);
        var b = st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(12f, 0f, 0f, hp: 45), P);   // still below Q1HpBack (50 %)
        var c = st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(14f, 0f, 0f, hp: 55), P);   // back: line 3 → explore (as before)
        Program.Check(a.Rule == "R5-체력기다림" && a.Index < 0 && a.Nothing && b.Rule == "R5-체력기다림" && c.Rule.StartsWith("R6c", StringComparison.Ordinal),
            $"GF15-rest: 30 % → {a.Rule} (stands, idx {a.Index}), 45 % → {b.Rule}, 55 % → {c.Rule} (line 3: new ground near, explores as before)");
        // with a wait row it takes the wait
        var st2 = new GatherScriptState(1532);
        var w = st2.Decide(new List<GatherRow> { target, exit, Ctl("wait") }, F(10f, 0f, 0f, hp: 30), P);
        Program.Check(w.Rule == "R5-체력기다림" && w.Index == 2, $"GF15-rest: with a wait row → {w.Rule} row {w.Index}");
    }

    // an exploration running when health falls under line 4 (15 h5l: R6c on to 5/103 health) is stopped, then the body stands
    static void RestStop()
    {
        var st = new GatherScriptState(1533);
        var target = Rem(0, 90, 100, 10, 20); var exit = Exit(3, 0, 3, 35, 35f, 0f, "a");
        var p0 = st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(10f, 0f, 0f), P);   // full health: line 3 → R6c
        var p1 = st.Decide(new List<GatherRow> { target, Ctl("continue"), Ctl("stop_action") }, F(14f, 2f, 0f, running: exit.Key), P);
        var p2 = st.Decide(new List<GatherRow> { target, Ctl("continue"), Ctl("stop_action") }, F(16f, 3f, 0f, hp: 30, running: exit.Key), P);
        var p3 = st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(17f, 3f, 0f, hp: 31), P);
        Program.Check(p0.Rule.StartsWith("R6c", StringComparison.Ordinal) && p1.Rule == "R6-탐험계속" && p2.Rule == "R5-체력기다림" && p2.Index == 2 && p2.Why.Contains("멈춤")
            && p3.Rule == "R5-체력기다림" && p3.Index < 0,
            $"GF15-rest stop: {p0.Rule} → {p1.Rule} → health 30 %: {p2.Rule} (row {p2.Index}: stop_action) → {p3.Rule} (stands)");
    }

    // 15 h3 822 · h5l 3179: R5-기다리며탐험 drew a known exit anew at every area — under line 4 it is not offered at all now,
    // also on a look where the remembered targets are left out (no Q1 asked: line 4 still holds until health is back)
    static void RestKnownExit()
    {
        var st = new GatherScriptState(1534);
        var target = Rem(0, 90, 100, 10, 20);
        var p0 = st.Decide(new List<GatherRow> { target, Exit(3, 0, 3, 35, 35f, 0f, "a", known: true), Exit(-3, 0, 3, 35, -35f, 0f, "b", known: true) }, F(10f, 0f, 0f, hp: 30), P);
        var p1 = st.Decide(new List<GatherRow> { Exit(3, 0, 3, 35, 35f, 0f, "a", known: true), Exit(-3, 0, 3, 35, -35f, 0f, "b", known: true) }, F(12f, 0f, 0f, hp: 20), P);
        Program.Check(p0.Rule == "R5-체력기다림" && p1.Rule == "R5-체력기다림",
            $"GF15-rest known exits: line 4 with two known exits → {p0.Rule}; next look without the target (left out) → {p1.Rule} (before: R6f / R5-기다리며탐험)");
    }

    // without the hand rules nothing changes: the same scenes explore (R6c / R6f / R5-기다리며탐험) or take the trip as before
    static void RestOff()
    {
        var target = Rem(0, 90, 100, 10, 20); var exit = Exit(3, 0, 3, 35, 35f, 0f, "a");
        var a = new GatherScriptState(1535).Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 30, hand: false), P);
        var b = new GatherScriptState(1536).Decide(new List<GatherRow> { Exit(3, 0, 3, 35, 35f, 0f, "a", known: true), Ctl("stop_action") }, F(10f, 0f, 0f, hp: 30, hand: false), P);
        Program.Check(a.Rule == "R6b-기억한대상" && b.Rule != "R5-체력기다림" && b.Index == 0,
            $"GF15-rest off: without the hand rules health 30 % still goes on the trip ({a.Rule}) / walks the known exit ({b.Rule})");
    }

    // a row marked OffOre (GatherHandFillQ2 on the row Refine kept) is asked Q2 and recorded (q=Q2), then R6o
    static void OffOreRecord()
    {
        var st = new GatherScriptState(1541);
        var p = st.Decide(new List<GatherRow> { Off(2, 0, "CopperOre", 1), Ctl("wait") }, F(10f, 0f, 0f), P);
        var recs = st.TakeHandRecords();
        Program.Check(p.Rule == "R6o-목표밖광석" && recs.Any(r => r.Q == "Q2" && r.Ans == "yes"), $"GF15-q2 record: the marked off-ore row → {p.Rule}, q=Q2 yes recorded ({recs.Count(r => r.Q == "Q2")})");
    }

    // ---- 개정 1 (검수 M2): eating while resting — 33 % with a healing food: eaten (the frame alone waits for 30 %)
    static void RestEat()
    {
        var target = Rem(0, 90, 100, 10, 20); var exit = Exit(3, 0, 3, 35, 35f, 0f, "a");
        var st = new GatherScriptState(1551);
        var a = st.Decide(new List<GatherRow> { target, exit, Eat(), Ctl("stop_action") }, F(10f, 0f, 0f, hp: 33), P);
        var st2 = new GatherScriptState(1552);
        var b = st2.Decide(new List<GatherRow> { target, exit, Eat(), Ctl("stop_action") }, F(10f, 0f, 0f, hp: 40), P);   // HpLow only after a fall below 35: not resting
        var c = new GatherScriptState(1553).Decide(new List<GatherRow> { target, exit, Eat(), Ctl("stop_action") }, F(10f, 0f, 0f, hp: 33, hand: false), P);
        Program.Check(a.Rule == "R3-쉼중먹음" && a.Index == 2 && b.Rule != "R3-쉼중먹음" && !c.Rule.StartsWith("R3", StringComparison.Ordinal),
            $"GF15-rest eat: line 4 at 33 % with a healing food → {a.Rule}; 40 % without a fall → {b.Rule}; hand rules off at 33 % → {c.Rule} (as before)");
        // 개정 2 (재검수 좋음 1): while it rests the food is eaten up to Q1HpBack (50 %), not past it
        var st3 = new GatherScriptState(1561);
        st3.Decide(new List<GatherRow> { target, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 32), P);   // rests, no food (above the frame's 30 %)
        var d = st3.Decide(new List<GatherRow> { target, Eat(), Ctl("stop_action") }, F(20f, 0f, 0f, hp: 45), P);
        var e = st3.Decide(new List<GatherRow> { target, Eat(), Ctl("stop_action") }, F(40f, 0f, 0f, hp: 52), P);
        Program.Check(d.Rule == "R3-쉼중먹음" && e.Rule != "R3-쉼중먹음" && !e.Rule.StartsWith("R3", StringComparison.Ordinal),
            $"GF15-rest eat 50: resting at 45 % with food → {d.Rule}; at 52 % (rest over) → {e.Rule}, no R3 either (체력 먹기 2026-11-25: the frame keeps no healing state; a food of unknown heal is eaten by the frame only at 30 %)");
        // 체력 먹기 검수 고침 (the user): no food fits → the one that wastes least (not the first); a heal over time running → it waits;
        // potions and foods that lower health are never eaten
        GatherRow Food(string id, int heal, bool hot = false) => new GatherRow { Kind = "eat", Key = "eat:" + id, ExKey = "eat:" + id, Heal = true, HealHp = heal, HealsOverTime = hot, HungerAdd = 10 };
        var st4 = new GatherScriptState(1571);
        st4.Decide(new List<GatherRow> { target, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 32), P);   // rests
        var foods = new List<GatherRow> { target, Food("Big", 100), Food("Mid", 90, true), Ctl("stop_action") };
        var g = st4.Decide(foods, F(20f, 0f, 0f, hp: 45), P);   // missing 55: neither fits (0.85 × 90 = 76.5)
        Program.Check(g.Rule == "R3-쉼중먹음" && foods[g.Index].Key == "eat:Mid" && g.Why.Contains("넘치는 35"), $"GF15-rest eat waste: nothing fits → the least waste (90 over 55: 35, not the first, 100): {g.Rule} {(g.Index >= 0 ? foods[g.Index].Key : "-")} / {g.Why}");
        var st5 = new GatherScriptState(1572);
        st5.Decide(new List<GatherRow> { target, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 32), P);
        var fh = F(20f, 0f, 0f, hp: 45); fh.HotPending = 20; fh.HotLeft = 8f;
        var h = st5.Decide(foods, fh, P);
        Program.Check(h.Rule != "R3-쉼중먹음" && !h.Rule.StartsWith("R3", StringComparison.Ordinal), "GF15-rest eat hot: a heal over time running → the rest waits for it (no eat): " + h.Rule);
        var st6 = new GatherScriptState(1573);
        st6.Decide(new List<GatherRow> { target, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 32), P);
        var bad = new List<GatherRow> { target, new GatherRow { Kind = "eat", Key = "eat:HealingPotion", ExKey = "eat:HealingPotion", Heal = true, HealHp = 30, Medicine = true, HungerAdd = 0 },
            new GatherRow { Kind = "eat", Key = "eat:Odd", ExKey = "eat:Odd", Heal = true, HealHp = 40, Hurts = true }, Ctl("stop_action") };
        var bd = st6.Decide(bad, F(20f, 0f, 0f, hp: 45), P);
        Program.Check(!bd.Rule.StartsWith("R3", StringComparison.Ordinal), "GF15-rest eat: a potion and a food that lowers health are never the rest's: " + bd.Rule);
    }

    // health that does not rise for 60 s ends the rest (the script explores again) and says so upward once
    static void RestGiveUp()
    {
        var st = new GatherScriptState(1554); var target = Rem(0, 90, 100, 10, 20);
        var rules = new List<(float t, string rule)>(); int told = 0; float toldAt = -1f;
        for (int k = 0; k <= 200; k++)
        {
            var f = F(10f + k, 0f, 0f, hp: 30); f.SeenCells = k;
            var p = st.Decide(new List<GatherRow> { target, Exit(3 + k, 0, 3, 35, 35f + k, 0f, "a" + k), Ctl("stop_action") }, f, P);
            rules.Add((10f + k, p.Rule));
            if (p.Replan && (p.ReplanReason ?? "").Contains("늘지 않아")) { told++; if (toldAt < 0f) toldAt = 10f + k; }
        }
        bool restFirst = rules.Where(r => r.t < 69f).All(r => r.rule == "R5-체력기다림");
        bool exploreAfter = rules.Where(r => r.t >= 71f).All(r => r.rule != "R5-체력기다림") && rules.Any(r => r.t >= 71f && r.rule.StartsWith("R6c", StringComparison.Ordinal));
        Program.Check(restFirst && exploreAfter && told == 1 && toldAt >= 70f,
            $"GF15-rest give-up: health 30 % for 200 s — rests to 60 s, then explores ({rules.First(r => r.t >= 71f).rule}); told upward once at {toldAt} s, {told}×");
        // health that rises keeps the rest
        var st2 = new GatherScriptState(1555); bool kept = true;
        for (int k = 0; k <= 150; k++) { var p = st2.Decide(new List<GatherRow> { target, Exit(3, 0, 3, 35, 35f, 0f, "a"), Ctl("stop_action") }, F(10f + k, 0f, 0f, hp: 30 + k / 50), P); if (p.Rule != "R5-체력기다림") kept = false; }
        Program.Check(kept, "GF15-rest give-up: health rising (1 a 50 s) keeps the rest for 150 s");
    }

    // 검수 좋음 4 (intended): back at 50 % without a new Q1 (no remembered target), a fall below 35 % rests again at once
    static void RestAgain()
    {
        var st = new GatherScriptState(1556); var target = Rem(0, 90, 100, 10, 20); var exit = Exit(3, 0, 3, 35, 35f, 0f, "a");
        var a = st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 30), P);
        var b = st.Decide(new List<GatherRow> { exit, Ctl("stop_action") }, F(20f, 0f, 0f, hp: 55), P);
        var c = st.Decide(new List<GatherRow> { exit, Ctl("stop_action") }, F(30f, 0f, 0f, hp: 30), P);
        Program.Check(a.Rule == "R5-체력기다림" && b.Rule.StartsWith("R6c", StringComparison.Ordinal) && c.Rule == "R5-체력기다림",
            $"GF15-rest again: {a.Rule} → back at 55 % {b.Rule} → 30 % again, no Q1 asked → {c.Rule}");
    }

    // while resting: another action that runs is kept (R5-하던일유지); a dig that runs (R6d's room wall) is stopped (검수 좋음 2)
    static void RestKeep()
    {
        var target = Rem(0, 90, 100, 10, 20);
        var st = new GatherScriptState(1557);
        st.Decide(new List<GatherRow> { target, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 30), P);
        var a = st.Decide(new List<GatherRow> { target, Ctl("continue"), Ctl("stop_action") }, F(11f, 0f, 0f, hp: 30, running: "mine:9,9"), P);
        var b = st.Decide(new List<GatherRow> { target, Ctl("continue"), Ctl("stop_action") }, F(12f, 0f, 0f, hp: 30, running: "dig:4,0"), P);
        Program.Check(a.Rule == "R5-하던일유지" && a.Index == 1 && b.Rule == "R5-체력기다림" && b.Index == 2,
            $"GF15-rest keep: a mine that runs → {a.Rule}; a dig that runs → {b.Rule} (row {b.Index}: stop_action)");
    }

    // while resting at 45 % (Q2's own health line is 40 %) no Q2 is asked: no R6o, no q=Q2 record
    static void RestQ2()
    {
        var st = new GatherScriptState(1558); var target = Rem(0, 90, 100, 10, 20);
        st.Decide(new List<GatherRow> { target, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 30), P); st.TakeHandRecords();
        var p = st.Decide(new List<GatherRow> { target, Off(2, 0, "CopperOre", 1), Ctl("stop_action") }, F(12f, 0f, 0f, hp: 45), P);
        var recs = st.TakeHandRecords();
        var q = new GatherScriptState(1559).Decide(new List<GatherRow> { target, Off(2, 0, "CopperOre", 1), Ctl("stop_action") }, F(12f, 0f, 0f, hp: 45), P);   // 45 % without a fall: Q2 as before
        Program.Check(p.Rule == "R5-체력기다림" && !recs.Any(r => r.Q == "Q2") && q.Rule == "R6o-목표밖광석",
            $"GF15-rest q2: resting at 45 % → {p.Rule}, q=Q2 records {recs.Count(r => r.Q == "Q2")}; not resting at 45 % → {q.Rule}");
    }

    // 손규칙기본켬 검수 반영 중3 (review.md; 판 C h3 t=1237.0 #722: SCRIPT-REPLAN '지금 할 수 있는 채집·탐험이 없음' at the rest's
    // start, again every ReplanGapSeconds): the rest is the body waiting to heal — no request upward while it rests (not the R5
    // one, not the self-recovery one of GlobalStallSeconds, not the line 4 bundle), its start goes once as a fact of the next
    // report (TakeRestNote). Before: 2-4 requests in 400 s (gap ≥ ReplanGapSeconds). Health rising slowly, so no give-up
    static void RestAsk()
    {
        var st = new GatherScriptState(1560); var target = Rem(0, 90, 100, 10, 20); var at = new List<float>(); var notes = new List<string>(); int rests = 0;
        for (int k = 0; k <= 400; k++)
        {
            var p = st.Decide(new List<GatherRow> { target, Ctl("stop_action") }, F(10f + k, 0f, 0f, hp: 20 + k / 50), P);
            if (p.Replan) at.Add(10f + k); if (p.Rule == "R5-체력기다림") rests++;
            string n = st.TakeRestNote(); if (n != null) notes.Add(n);
        }
        Program.Check(at.Count == 0 && rests == 401 && notes.Count == 1 && notes[0].Contains("체력 회복을 기다리는 중") && notes[0].Contains("20/100(20%)이 50%로 돌아올 때까지") && notes[0].Contains("재계획 요청 아님"),
            $"GF15-rest ask (검수 중3): {at.Count} requests upward in 400 s of rest ({rests} rest looks); the start told once as a fact: {(notes.Count > 0 ? notes[0] : "-")} ({notes.Count}×)");
        // the rest's seconds are not 'no progress': once health is back (Q1 yes, the trip) no self-recovery request at once
        var st2 = new GatherScriptState(1561); var trip = Rem(0, 90, 100, 10, 20); bool restAll = true; GatherPick after = null;
        for (int k = 0; k <= 200; k++) { var p = st2.Decide(new List<GatherRow> { trip, Ctl("stop_action") }, F(10f + k, 0f, 0f, hp: 20 + k / 8), P); if (p.Rule != "R5-체력기다림") restAll = false; }
        after = st2.Decide(new List<GatherRow> { trip, Ctl("stop_action") }, F(211.5f, 0f, 0f, hp: 60), P);
        Program.Check(restAll && !after.Replan && !(after.Why ?? "").Contains("자체 복구 한도"),
            $"GF15-rest ask (검수 중3): 200 s of rest (no gain, no new cell) do not count toward GlobalStallSeconds — after it: {after.Rule}, replan {after.Replan} / {after.Why}");
    }

    // 개정 2 (재검수 좋음 2): health that falls during the rest (a hit) starts the 60 s count again from the health now
    static void RestFall()
    {
        var st = new GatherScriptState(1562); var target = Rem(0, 90, 100, 10, 20); var exit = Exit(3, 0, 3, 35, 35f, 0f, "a");
        string at100 = "", at120 = "";
        for (int k = 0; k <= 120; k++)
        {
            int hp = k < 45 ? 30 : 20;   // hit at t=55
            var p = st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(10f + k, 0f, 0f, hp: hp), P);
            if (k == 90) at100 = p.Rule; if (k == 110) at120 = p.Rule;
        }
        Program.Check(at100 == "R5-체력기다림" && at120 != "R5-체력기다림",
            $"GF15-rest fall: 30 % from t=10, hit to 20 % at t=55 → still resting at t=100 ({at100}; before: given up at t=70), given up 60 s after the hit (t=120: {at120})");
    }

    // looks decided before the rest (here R1 retreat with an enemy 5 tiles off) do not leave a stale clock: the rest is not
    // given up at once when it decides again
    static void RestAside()
    {
        var st = new GatherScriptState(1563); var target = Rem(0, 90, 100, 10, 20); var exit = Exit(3, 0, 3, 35, 35f, 0f, "a");
        var retreat = new GatherRow { Kind = "retreat", Key = "retreat:0,-2", ExKey = "retreat:0,-2" };
        for (int k = 0; k <= 30; k++) st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(10f + k, 0f, 0f, hp: 30), P);
        string mid = "";
        for (int k = 31; k <= 80; k++) { var f = F(10f + k, 0f, 0f, hp: 30); f.EnemyDist = 5f; var p = st.Decide(new List<GatherRow> { target, exit, retreat, Ctl("stop_action") }, f, P); if (k == 50) mid = p.Rule; }
        var back = st.Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(91f, 0f, 0f, hp: 30), P);
        Program.Check(mid.StartsWith("R1", StringComparison.Ordinal) && back.Rule == "R5-체력기다림",
            $"GF15-rest aside: rest 30 s, then 50 s of {mid} → back to the rest at t=91 ({back.Rule}; before: given up at once on the clock of t=40)");
    }
}
