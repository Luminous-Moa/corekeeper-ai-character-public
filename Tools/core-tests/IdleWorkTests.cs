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
    static IdleWorkState Started(params IdleGive[] gives) { var st = new IdleWorkState(); st.Start("계획 4/8단계에서 막힘", 0f, gives); return st; }
    static IdleGive G(string item, int n, string who = "Luminous") => new IdleGive { Item = item, Count = n, Recipient = who };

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
            Program.Check(reads == 2 && !csIdle.Contains("InBuiltBase(tile.x, tile.y, out bool shaped); f.BaseShaped") && !coreIdle.Contains("BaseRadiusTiles") && !coreIdle.Contains("BaseShaped"),
                $"IDLE 기지범위-판정-통일 wiring: the idle work and the tidy wait read the shared judgement (AIShare.InMainBase) — {reads} of 2; no shape / 15-tile rule left");
        }
        // 4-2 inside: give when the recipient is in view and the item in the bag, else stand
        var st = Started(G("CopperHelm", 1), G("CopperSword", 1));
        var f = new IdleFacts { InBase = true, RecipientVisible = n => n == "Luminous", InBag = i => i == "CopperSword" ? 1 : 0, WaitRow = 2 };
        var d = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "give" && d.Give.Item == "CopperSword" && d.InBase && d.Line == "IDLE inbase=y by=base action=give CopperSword",
            "inside: a give left whose recipient is in view and whose item is in the bag is given (the helm not in the bag is passed): " + d.Line);
        f.RecipientVisible = n => false;
        d = AIIdleWork.Decide(st, f, P);
        Program.Check(d.Action == "wait" && d.Row == 2 && d.Line == "IDLE inbase=y by=base action=wait", "inside: the recipient out of view → stand (no search, HEAD 결정): " + d.Line);
        f.Ores.Add((5, "CopperOre", false));
        Program.Check(AIIdleWork.Decide(st, f, P).Action == "wait", "inside: no gathering inside the base (4-2)");
        // a give that failed rests; a confirmed one is off the list
        f.RecipientVisible = n => true; f.InBag = i => 1;
        d = AIIdleWork.Decide(st, f, P); st.Running = d.Give; st.GiveEnded(false, 10f, P);
        f.Now = 20f; var d2 = AIIdleWork.Decide(st, f, P);
        st.Running = d2.Give; st.GiveEnded(true, 21f, P);
        Program.Check(d.Give.Item == "CopperHelm" && d2.Give.Item == "CopperSword" && st.Gives.Count == 1 && st.Gives[0].Item == "CopperHelm" && st.Gives[0].RestUntil == 10f + P.GiveFailRestSeconds,
            "gives: a failed give rests 45 s (the next one is tried), a confirmed one is off the list: " + st.GivesText());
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
        st = Started(G("CopperHelm", 1));
        bool k = st.Answer("keep"), a = st.Answer("ask");
        Program.Check(!k && !a && st.Active && st.Answer("set") && !st.Active && st.Gives.Count == 0, "answers: keep and ask leave the idle work going; set ends it at once");
        st = Started(); Program.Check(st.Answer("hold") && !st.Active && AIIdleWork.Decide(st, new IdleFacts { InBase = true }, P).Action == "wait", "answers: hold ends it; an ended idle work picks nothing");

        // wiring
        string pl = Src("AIPlanner.cs"), cs = Src("AIBrain.CraftScript.cs"), core = Src("Core/AIIdleWork.cs");
        int i0 = cs.IndexOf("private static void IdlePick("), i1 = cs.IndexOf("private static void IdleApply("), i2 = cs.LastIndexOf('}');
        string idle = i0 >= 0 && i1 > i0 ? cs.Substring(i0, i2 - i0) : "";
        Program.Check(idle != "" && !idle.Contains("SetGoal") && !idle.Contains("AIGoals.Goal =") && !idle.Contains("Goal = ") && cs.Contains("internal static bool IdleInCharge => AITestSwitches.CraftScript && !Goal.IsReal && AIPlanner.Idle.Active"),
            "4-0: the idle work sets no goal (the goal revision stays, so the answer to the stop report is not dropped as stale) and runs only with no goal");
        Program.Check(pl.Contains("if (!AITestSwitches.CraftScript) return;") && pl.Contains("if (S.Plan.Active || AIBrain.Goal.IsReal) return;")
            && pl.Contains("IdleStart(server, player, $\"{goalText}: {why}\");") && pl.Contains("IdleStart(server, player, $\"{st.Text}: 시작할 수 없음\");") && pl.Contains("IdleStart(server, player, $\"{at}: 목표가 계획 밖에서 지워짐\");")
            && pl.Contains("if (cutWhy == null) { IdleStart(server, player, S.Plan.StoppedWhy ?? \"계획이 멈춤\"); if (_pendingTrigger == trigger) _pendingTrigger = null; Report(server, player, trigger); return; }"),
            "start: the three stops (a failed step, a step that cannot start, a goal cleared) and the end of the gives first start it — only with craftscript on");
        Program.Check(pl.Contains("if (S.Idle.Answer(\"hold\"))") && pl.Contains("if (S.Idle.Answer(\"set\"))") && pl.Contains("S.Idle.Stop(\"호스트가 멈춤\");") && pl.Contains("S.Idle.Stop(\"초기화\");")
            && cs.Contains("if (AIPlanner.Idle.Active && (Goal.IsReal || AIPlanner.PlanActive)) { AIPlanner.Idle.Stop(\"목표가 생김\");"),
            "end: a set or hold answer, /ai stop, a reset, a goal or a plan that comes end it; keep / ask leave it (no call there)");
        Program.Check(core.Contains("public string Line => $\"IDLE inbase={(InBase ? \"y\" : \"n\")} by={By} action={Action}"), "record: IDLE inbase=<y|n> by=base action=<give|wait|gather> (설계 8장)");
    }
}
