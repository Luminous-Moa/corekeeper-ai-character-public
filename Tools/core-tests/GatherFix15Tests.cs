// GF15: 채집결함고침 (실기 15판 결함 1 · 2 · 4 → 이 작업의 묶음 1 · 2 · 3; live-result-15.md '새 결함 후보')
//   1  line 1 reads the pick the plan mines with plus the spare picks a swap reaches (AIGatherHand.PickDurability)
//   2  Q2's off-goal ore rows survive the goal refinement (FieldChoice.handOffOre; AIBrain.GatherHandOffMark behind gatherhand.on)
//   3  (2026-11-28, the user: "쉬는건 빼자") line 4 no longer rests: it still refuses the far trip, the body goes on as with any 'no' (NoRest)
// Hand rules are always on during gather script decisions.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class GatherFix15Tests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run() { Pick(); K3Off(); PickScript(); OffOreRefine(); OffOreWiring(); OffOreRecord(); NoRest(); }

    static GatherRow Rem(int x, int y, int walk, int walls, int hits) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, Remembered = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = hits, Dist = walk, Seen = "1분_전" };
    static GatherRow Exit(int gx, int gy, int gateSteps, int path, float fx, float fy, string id, bool known = false) => new GatherRow { Kind = "explore", Key = $"travel:area:{id}:{gx},{gy}", ExKey = $"exit:{gx},{gy}",
        Dist = gateSteps, X = gx, Y = gy, GateSteps = gateSteps, Path = path, ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, HasFrontier = !known, FX = fx, FY = fy, Visits = known ? 1 : 0, Rec = known ? "가봄" : "미탐색" };
    static GatherRow Off(int x, int y, string item, int seen) => new GatherRow { Kind = "mine", Key = $"mine:{x},{y}", ExKey = $"mine:{x},{y}", OffOre = true, Item = item, OreSeen = seen, HasPos = true, X = x, Y = y, Dist = (float)Math.Sqrt(x * x + y * y) };
    static GatherRow Eat() => new GatherRow { Kind = "eat", Key = "eat:Heal", ExKey = "eat:Heal", Heal = true };
    static GatherRow Ctl(string kind) => new GatherRow { Kind = kind, Key = kind == "stop_action" ? "control:stop" : kind, ExKey = kind };
    static GatherFacts F(float now, float x, float y, int hp = 100, int pick = 400, string running = "", bool handQ2 = true) => new GatherFacts { Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = 80,
        PickDur = pick, PickSpare = 0, BagEmpty = 20, HandQ2 = handQ2, RunningKey = running, GoalCount = 0, GoalLeft = 2 };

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

    // 개정 1 (검수 M1, HEAD 결정): the craft side's K3 reads the summed value (held and spare picks). The read (AIBrain.GatherWays.cs
    // BeginRememberedWay) and K3's line 1 on it:
    static void K3Off()
    {
        string gw = Src("AIBrain.GatherWays.cs");
        int read = gw.IndexOf("GatherPickDurability(server, player, out int dur, out _, out _, out _, out _);", StringComparison.Ordinal);
        int job = gw.IndexOf("return new RememberedWayJob(cands, dur,", StringComparison.Ordinal);
        Program.Check(read > 0 && job > read && !gw.Contains("dur = held"), "GF15-K3: BeginRememberedWay gives K3 the summed value (held and spare picks)");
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

    // the brain: the mark is made while the gather script decides, from Compose's own nearest-off-ore pick
    static void OffOreWiring()
    {
        string loop = Src("AIBrain.Loop.Build.cs"), gh = Src("AIBrain.GatherHand.cs");
        int at = loop.IndexOf("string removed = AIFieldChoices.Refine(fl, g);", StringComparison.Ordinal);
        int mark = loop.IndexOf("            GatherHandOffMark(server, player, candidates, fl);", StringComparison.Ordinal);
        Program.Check(at > 0 && mark > 0 && mark < at && gh.Contains("var keep = GatherHandOffOres(server, candidates, c => c.entity == Entity.Null, pos.x, pos.z);") && gh.Contains("fl[i].handOffOre = true;"),
            "GF15-q2 wiring: RefineForGoal marks the off-ore rows (GatherHandOffOres, the same nearest DirectOffOres) before Refine");
    }

    static void OffOreRecord()
    {
        var st = new GatherScriptState(1541);
        var p = st.Decide(new List<GatherRow> { Off(2, 0, "CopperOre", 1), Ctl("wait") }, F(10f, 0f, 0f), P);
        var recs = st.TakeHandRecords();
        Program.Check(p.Rule == "R6o-목표밖광석" && recs.Any(r => r.Q == "Q2" && r.Ans == "yes"), $"GF15-q2 record: the marked off-ore row → {p.Rule}, q=Q2 yes recorded ({recs.Count(r => r.Q == "Q2")})");
    }

    // line 4 without the rest (2026-11-28): a far remembered target (cost 110 > 40), new ground 3 tiles away, health 30 % — line 4
    // still refuses the trip (no R6b), and the body is not held standing (no R5 wait): it goes on as with any 'no'
    static void NoRest()
    {
        var target = Rem(0, 90, 100, 10, 20); var exit = Exit(3, 0, 3, 35, 35f, 0f, "a");
        var a = new GatherScriptState(1531).Decide(new List<GatherRow> { target, exit, Ctl("stop_action") }, F(10f, 0f, 0f, hp: 30), P);
        var w = new GatherScriptState(1532).Decide(new List<GatherRow> { target, exit, Ctl("wait") }, F(10f, 0f, 0f, hp: 30), P);
        Program.Check(a.Rule != "R6b-기억한대상" && !a.Rule.StartsWith("R5", StringComparison.Ordinal) && a.Index >= 0 && !w.Rule.StartsWith("R5", StringComparison.Ordinal),
            $"GF15-norest: 30 % with a far remembered target → {a.Rule} (no trip by line 4, no standing rest); with a wait row → {w.Rule}");
        Program.Check(!Src("Core/AIGatherHand.cs").Contains("HandRest") && !Src("Core/AIGatherScript.cs").Contains("HandRest") && !Src("Core/AIStepScript.cs").Contains("StepRestEat"),
            "GF15-norest: the rest, its eat and its clocks are gone from the code");
    }
}
