// CRF2: 실행층 정비 ① 반영 확인 뒤 (impl-2-review.md '반영 확인') — A: a done end is no progress without the step's own count /
// distance (looks every 3 s, so AwaySeconds never starts the clocks over: the scene the N3 mutation hid behind); C: a where-less
// craft's block keeps its shortage fact; 3: the give-first's give waits while its recipient is out of view for a moment; N9 · N13:
// the brain's records as values.
using System;
using System.Collections.Generic;
using System.IO;

public static class CraftReviewFix2Tests
{
    static readonly CraftScriptParams P = CraftScriptParams.Default;
    static CraftRow R(string role, string key, string kind = "x") => new CraftRow { Kind = kind, Key = key, ExKey = key, Role = role };
    static CraftFacts F(GoalKind step, float now, string running = "", int done = 0, float dist = -1f, bool going = false)
        => new CraftFacts { Step = step, Now = now, RunningKey = running, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80, Done = done, TargetDist = dist, Going = going };
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        // ---- A: one row that ends 'done' every 3 s without the step gaining anything (Done and distance the same)
        foreach (var step in new[] { GoalKind.Craft, GoalKind.Place, GoalKind.Take })
        {
            var st = new CraftScriptState(1);
            string role = step == GoalKind.Craft ? CraftRole.StationWalk : step == GoalKind.Place ? CraftRole.PlaceTile : CraftRole.Chest;
            var rows = new List<CraftRow> { R(role, "row:a", "dig"), R(role, "row:b", "dig"), R(role, "row:c", "dig"), R(role, "row:d", "dig"), R(role, "row:e", "dig") };
            int picks = 0, firstStep = -1; bool blocked = false;
            for (int t = 0; t <= 300 && !blocked; t += 3)
            {
                var p = st.Decide(rows, F(step, t, dist: 8f, going: true), P);
                if (p.Blocked) { blocked = true; break; }
                if (st.StallSteps > 0 && firstStep < 0) firstStep = t;
                picks++;
                st.NoteEnd(st.CommitRunKey, 0, "", false, t + 1f, P);   // ended done, nothing gained
            }
            Program.Check(firstStep > 0 && firstStep <= 36 && blocked, $"A ({step}): a row that ends done every 3 s with nothing gained is still no progress — a self-recovery step by {firstStep} s and blocked after the limit ({picks} picks); a done end alone does not start the clock over");
        }
        // … a done end that did gain (Done up) is progress
        var g = new CraftScriptState(1); var tiles = new List<CraftRow> { R(CraftRole.PlaceTile, "place:a", "place") };
        int stepsSeen = 0;
        for (int t = 0, done = 0; t <= 120; t += 3) { g.Decide(tiles, F(GoalKind.Place, t, done: done), P); stepsSeen = Math.Max(stepsSeen, g.StallSteps); g.NoteEnd(g.CommitRunKey, 0, "", false, t + 1f, P); done++; }
        Program.Check(stepsSeen == 0, "A: done ends that each placed a tile (Done up) are progress — no self-recovery in 120 s");

        // ---- C: a where-less craft (chests unknown) blocked for want of any row keeps the shortage fact
        var f = F(GoalKind.Craft, 0); f.MaterialShort = true; f.ChestUnknown = true; f.ShortText = "CopperBar 2/5(가방 2, 제작대 곁 상자 0)";
        var pc = new CraftScriptState(1).Decide(new List<CraftRow>(), f, P);
        Program.Check(pc.Blocked && pc.BlockedWhy.EndsWith(" — 재료 부족: CopperBar 2/5(가방 2, 제작대 곁 상자 0)"), "C: the block of a where-less craft says the shortage too: " + pc.BlockedWhy);

        // ---- 3: the give-first's give, recipient out of view for a moment (no give row in the build then)
        var fg = F(GoalKind.Give, 0); fg.GiveGrace = true;
        var wait = new List<CraftRow> { new CraftRow { Kind = "wait", Key = "wait", ExKey = "wait" } };
        var pg = new CraftScriptState(1).Decide(wait, fg, P); var pn = new CraftScriptState(1).Decide(new List<CraftRow>(), fg, P);
        fg.GiveGrace = false;
        var pb = new CraftScriptState(1).Decide(wait, fg, P);
        Program.Check(!pg.Blocked && pg.Rule == "C7-받는사람기다림" && pg.Index == 0 && !pn.Blocked && pn.Index < 0 && pb.Blocked,
            "3: within the 3 s grace the give-first's give waits (the wait row, or stands) instead of '건네기 줄 없음'; after it, blocked as before");
        string pl = Src("AIPlanner.cs"), cs = Src("AIBrain.CraftScript.cs");
        Program.Check(pl.Contains("internal static bool SalvageUnseenGrace(float now) => SalvagingGoal(AIGoals.Goal) && (S._salvUnseenAt < 0f || now - S._salvUnseenAt < AIPlanQueue.UnseenSeconds);")
            && cs.Contains("f.GiveGrace = Goal.kind == GoalKind.Give && AIPlanner.SalvageUnseenGrace(now);"), "3 (wiring): the grace is the planner's UnseenSeconds of the give-first");

        // ---- N9: the record of what the rules started
        var walk = StepPickMemo.Of("dig", "dig:30,4", 30, 4, false, false, 0, 0);
        bool tw = walk.Target("dig:30,4", 0f, 4f, out float dw);
        var cont = StepPickMemo.After(walk, "continue", StepPickMemo.Of("continue", "dig:30,4", 0, 0, false, false, 0, 0));
        bool tc = cont.Target("dig:30,4", 10f, 4f, out float dc);
        var errand = StepPickMemo.Of("inventory", "inventory:errand_take:1", 0, 0, false, true, 12, -7);
        bool te = errand.Target("inventory:errand_take:1", 12f, 0f, out float de);
        var menu = StepPickMemo.Of("inventory_menu", "menu:1", 0, 0, false, false, 0, 0);
        bool tm = menu.Target("menu:1", 3f, 3f, out _);
        bool other = walk.Target("mine:1,1", 0f, 0f, out _);
        Program.Check(tw && Math.Abs(dw - 30f) < 0.01f && walk.Walk && tc && Math.Abs(dc - 20f) < 0.01f && te && Math.Abs(de - 7f) < 0.01f && errand.Walk && !tm && !other,
            "N9: the started row's own tile (a walk: walking; a 'continue' keeps the memo; a chest errand: its chest tile); no tile → no distance; another skill → not this memo");
        Program.Check(cs.Contains("run.Pick0 = StepPickMemo.After(run.Pick0, c.kind, StepPickMemo.Of(") && cs.Contains("if (run.Pick0.Target(cur.Key, o.pos.x, o.pos.z, out float pd))"), "N9 (wiring): the brain records and reads the memo as these values");
        // ---- N13: the idle work's started skill
        string k1 = AIIdleWork.RunKeyAfter("give", "inventory", "inventory:give:3:1:9", "");
        string k2 = AIIdleWork.RunKeyAfter("keep", "continue", "inventory:give:3:1:9", k1);
        string k3 = AIIdleWork.RunKeyAfter("wait", "wait", "wait", k2);
        string k4 = AIIdleWork.RunKeyAfter("gather", "mine", "mine:4,4", k3);
        Program.Check(k1 == "inventory:give:3:1:9" && k2 == k1 && k3 == "" && k4 == "mine:4,4" && AIIdleWork.RunningOwn("mine:4,4", k4) && !AIIdleWork.RunningOwn("mine:5,5", k4) && !AIIdleWork.RunningOwn("", "") && !AIIdleWork.RunningOwn("mine:4,4", ""),
            "N13: a give / an ore is the idle work's own run (kept over keep), a wait starts none; 'own' only for that very skill");
        Program.Check(cs.Contains("run.IdleRunKey = AIIdleWork.RunKeyAfter(d.Action, c.kind, c.key, run.IdleRunKey);") && cs.Contains("f.RunningOwn = AIIdleWork.RunningOwn(running?.Key, run.IdleRunKey);"), "N13 (wiring): the brain keeps the run key by these values");
    }
}
