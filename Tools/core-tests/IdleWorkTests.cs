// IDLE: 실행층 정비 ① 커밋 6 — the idle work while the answer to a stopped plan is awaited (design 4장, Core/AIIdleWork.cs):
// no goal, inside the base the gives left whose recipient is in view, outside a visible ore (a short raw material first),
// set / hold answers end it, keep / ask leave it; and the wiring (no goal is ever set, the stop sites start it).
using System;
using System.Collections.Generic;
using System.IO;

public static class IdleWorkTests
{
    static readonly IdleWorkParams P = IdleWorkParams.Default;
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));
    static IdleWorkState Started() { var st = new IdleWorkState(); st.Start("계획 4/8단계에서 막힘", 0f); return st; }

    public static void Run()
    {
        // 4-1 inside / outside
        // 기지범위-판정-통일 (2026-11-26, 사용자 결정): inside is the shared base judgement the game reads (AIShare.InMainBase — the main base's
        // judged range with its moat, else 20 tiles); the built shape and the 15 tiles are gone
        Program.Check(AIIdleWork.InBase(new IdleFacts { InBase = true }, P, out string by) && by == "base" && !AIIdleWork.InBase(new IdleFacts { InBase = false }, P, out by) && by == "base"
                      && !AIIdleWork.InBase(new IdleFacts(), P, out by),
            "inside the base (4-1, 기지범위-판정-통일): the shared judgement's answer as read (by=base); unread: outside");
        {
            string csIdle = Src("AIBrain.CraftScript.cs"), coreIdle = Src("Core/AIIdleWork.cs");
            int reads = System.Text.RegularExpressions.Regex.Matches(csIdle, @"f\.InBase = AIShare\.InMainBase\(o\.pos\.x, o\.pos\.z\);").Count;
            Program.Check(reads == 1 && !csIdle.Contains("InBuiltBase(tile.x, tile.y, out bool shaped); f.BaseShaped") && !coreIdle.Contains("BaseRadiusTiles") && !coreIdle.Contains("BaseShaped")
                && RoslynRules.HasCall(RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.CraftScript.cs"), "IdlePick"), "AIShare.InMainBase"),
                $"IDLE 기지범위-판정-통일 wiring: idle work alone reads the shared judgement (AIShare.InMainBase) — {reads} of 1; no shape / 15-tile rule left");
        }
        // 4-2 inside: nothing to deposit, tidy or sort → stand; a held plan's gives stay in the plan, never the idle work's
        var st = Started();
        var f = new IdleFacts { InBase = true, InBag = i => 1, WaitRow = 2 };
        var d = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "wait" && d.Row == 2 && d.InBase && d.Line == "IDLE inbase=y by=base action=wait", "inside: nothing to deposit, tidy or sort → stand (no gives): " + d.Line);
        f.Ores.Add((5, "CopperOre", false));
        Program.Check(AIIdleWork.Decide(st, f, P).Action == "wait", "inside: no gathering inside the base (4-2)");
        Program.Check(!Src("Core/AIIdleWork.cs").Contains("class IdleGive") && !Src("AIPlanner.cs").Contains("IdleGive"), "the idle work has no give path (nothing puts a give in it)");
        // inside: the deposits (each its bag slot, -1 by name), then the marked chest gear; neither while a deposit runs
        f.Ores.Clear(); f.Deposits.Add(("CopperSword", 1, "chest:5,3", 15)); f.UnusedTake = () => new IdleUnusedPick { Item = "TinSword", From = "chest:1,1", Slot = 2 };
        d = AIIdleWork.Decide(st, f, P); f.Deposits.Clear(); var take = AIIdleWork.Decide(st, f, P);
        st.DepositRunning = true; var busy = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "deposit" && d.DepositSlot == 15 && take.Action == "unused" && take.Unused.Slot == 2 && take.Line == "IDLE inbase=y by=base action=unused TinSword" && busy.Action == "wait",
            "inside: deposit → the marked chest gear → stand: " + take.Line);
        // 4-3 outside: a short raw material's ore first, else another visible ore, never a remembered one, else stand
        st = Started(); st.ShortRaw.Add("TinOre");
        f = new IdleFacts { InBase = false, WaitRow = 0 };
        f.Ores.Add((3, "CopperOre", false)); f.Ores.Add((4, "TinOre", true)); f.Ores.Add((6, "TinOre", false));
        d = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "gather" && d.Row == 6 && d.Line == "IDLE inbase=n by=base action=gather TinOre", "outside: the visible ore of a short raw material first (not the remembered one): " + d.Line);
        st.ShortRaw.Clear();
        Program.Check(AIIdleWork.Decide(st, f, P).Row == 3, "outside: no short raw material in view → the nearest other visible ore");
        f.Ores.Clear(); f.Ores.Add((4, "TinOre", true));
        d = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "wait" && d.Row == 0, "outside: only a remembered ore → stand (no walking to remembered ores, no exploring, 4-3)");
        // answers (4-0): set / hold end it at once, keep / ask leave it going
        st = Started();
        bool k = st.Answer("keep"), a = st.Answer("ask");
        Program.Check(!k && !a && st.Active && st.Answer("set") && !st.Active, "answers: keep and ask leave the idle work going; set ends it at once");
        st = Started(); Program.Check(st.Answer("hold") && !st.Active && AIIdleWork.Decide(st, new IdleFacts { InBase = true }, P).Action == "wait", "answers: hold ends it; an ended idle work picks nothing");

        // wiring
        string pl = Src("AIPlanner.cs"), cs = Src("AIBrain.CraftScript.cs"), core = Src("Core/AIIdleWork.cs");
        int i0 = cs.IndexOf("private static void IdlePick("), i1 = cs.IndexOf("private static void IdleApply("), i2 = cs.LastIndexOf('}');
        string idle = i0 >= 0 && i1 > i0 ? cs.Substring(i0, i2 - i0) : "";
        Program.Check(idle != "" && !idle.Contains("SetGoal") && !idle.Contains("AIGoals.Goal =") && !idle.Contains("Goal = ") && cs.Contains("internal static bool IdleInCharge => !Goal.IsReal && AIPlanner.Idle.Active"),
            "4-0: the idle work sets no goal (the goal revision stays, so the answer to the stop report is not dropped as stale) and runs only with no goal");
        Program.Check(pl.Contains("if (S.Plan.Active || AIBrain.Goal.IsReal) return;")
            && Src("AIPlanner.StepResult.cs").Contains("if (c.InPlan && r.Holds) IdleStart(server, player, $\"{r.Step}: {r.Word}\");") && pl.Contains("Path = StepPath.CannotStart") && pl.Contains("Path = StepPath.Orphaned"),
            "start: the three holds (a failed step, a step that cannot start, a goal cleared) start idle work without replacing a running goal");
        Program.Check(pl.Contains("if (S.Idle.Answer(\"hold\"))") && pl.Contains("if (S.Idle.Answer(\"set\"))") && pl.Contains("S.Idle.Stop(\"호스트가 멈춤\");") && pl.Contains("S.Idle.Stop(\"초기화\");")
            && cs.Contains("if (AIPlanner.Idle.Active && (Goal.IsReal || AIPlanner.PlanActive)) { AIPlanner.Idle.Stop(\"목표가 생김\");"),
            "end: a set or hold answer, /ai stop, a reset, a goal or a plan that comes end it; keep / ask leave it (no call there)");
        Program.Check(core.Contains("public string Line => $\"IDLE inbase={(InBase ? \"y\" : \"n\")} by={By} action={Action}"), "record: IDLE inbase=<y|n> by=base action=<wait|gather|…> (설계 8장)");
    }
}
