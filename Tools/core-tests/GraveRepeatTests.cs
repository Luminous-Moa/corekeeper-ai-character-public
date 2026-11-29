// GRR: 무덤 회수 되풀이 (2026-11-16 user decision via dev-1b; L8 g2 Gemini: 7 downs to MushroomBrute while the upper LLM's
// recover_grave tile:-106,27 went on). Downs while the step goes to a grave are counted on that grave's lost_on_down record
// (whatever the enemy, across goal changes); 2 → a fact line in the report ('가'), 3 → refused for the upper LLM; the host's
// 무덤 sets it back to 0; a gone grave takes its count with it. Core/AIDownLoss + the AIGrave / AIVitals / AIGoals wiring.
using System.Collections.Generic;
using System.IO;

public static class GraveRepeatTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static DownLoss Grave(int down, int x, int z) => new DownLoss { Down = down, At = down * 10f, X = x, Z = z, GraveFound = true, GraveX = x, GraveZ = z, Items = { ["CopperBar"] = 18 } };

    public static void Run()
    {
        // L8's shape: the grave at (-106,27), later downs leave graves around it (some within 3 tiles)
        var list = new List<DownLoss>();
        AIDownLossRules.Add(list, Grave(1, -106, 27));
        var g1 = list[0];
        Program.Check(AIDownLossRules.CountRecoverDown(list, -106, 27, "MushroomBrute") == g1 && g1.RecoverDowns == 1, "count: a down during the step counts on that grave");
        AIDownLossRules.Add(list, Grave(2, -102, 22));
        // the goal changed (craft first) and recover_grave was set again: the count is on the record, it goes on
        AIDownLossRules.CountRecoverDown(list, -106, 27, "Caveling");
        Program.Check(g1.RecoverDowns == 2 && AIDownLossRules.CausesText(g1.RecoverBy) == "Caveling 1, MushroomBrute 1", "count: carried over a goal change, any enemy");
        Program.Check(AIDownLossRules.CountRecoverDown(list, 40, 40, "MushroomBrute") == null && g1.RecoverDowns == 2, "count: a step at a tile with no tracked grave counts nothing");

        // 2: the fact line ('가'), not refused yet
        string note2 = AIDownLossRules.RecoverNote(g1);
        Program.Check(note2.Contains("2번 쓰러짐") && !note2.Contains("계획하지 않는다") && AIDownLossRules.RecoverRefusal(list, -106, 27) == null, "2 downs: a fact line, the step is still taken");
        string j2 = AIDownLossRules.Json(list, 100f, s => s);
        Program.Check(j2.Contains("\"recover_downs\":2") && j2.Contains("\"recover_note\":\"이 무덤을 열려다 2번"), "2 downs: lost_on_down's grave carries recover_downs and recover_note");
        Program.Check(AIDownLossRules.RecoverNote(new DownLoss { GraveFound = true, RecoverDowns = 1 }) == ""
            && !AIDownLossRules.Json(new List<DownLoss> { Grave(9, 1, 1) }, 100f, s => s).Contains("recover_"), "under 2: the report is as before");

        // (라) 2026-11-16: 3 is no refusal — the fact (count, by whom) only, the brief's rule leaves it to the upper LLM
        AIDownLossRules.Add(list, Grave(3, -105, 29));
        AIDownLossRules.CountRecoverDown(list, -106, 27, "MushroomBrute");
        Program.Check(AIDownLossRules.RecoverRefusal(list, -106, 27) == null && AIDownLossRules.RecoverNote(g1) == "이 무덤을 열려다 3번 쓰러짐(MushroomBrute 2, Caveling 1)"
            && AIDownLossRules.LatestHelpGrave(list) == list[2], "3 downs ((라)): not refused; the fact line is the count and by whom only; the help grave is the newest record at that place (the new grave beside it)");
        // 6: refused (the stop for a loop that runs on), at the grave and at a tile beside it (a new grave next to it is the same place)
        for (int i = 0; i < 3; i++) AIDownLossRules.CountRecoverDown(list, -106, 27, "MushroomBrute");
        string why = AIDownLossRules.RecoverRefusal(list, -106, 27);
        Program.Check(why != null && why.Contains("6번 넘게 되풀이된 recover_grave는 거절함") && why.Contains("MushroomBrute 5") && why.Contains("say로 호스트에게 도움을 청한다(호스트가 '무덤'이라 하면 다시 됨)") && !why.Contains("\"help\""), "6 downs: refused, with the count, the causes, the help way and the host's way (no help mark since 2026-11-23: the yes/no model judges the say)");
        Program.Check(AIDownLossRules.RecoverRefusal(list, -105, 28) != null && AIDownLossRules.RecoverRefusal(list, -102, 22) == null, "6 downs: a where beside it is refused too; a grave 5 tiles off is not");
        Program.Check(AIDownLossRules.RecoverNote(g1).Contains("recover_grave는 거절됨") && AIDownLossRules.Json(list, 100f, s => s).Contains("6번 넘게 되풀이돼"), "6 downs: the report says it is refused");

        // eviction keeps the counted grave (L8: nine downs pushed it out after five)
        for (int d = 4; d <= 9; d++) AIDownLossRules.Add(list, Grave(d, -90 + d * 4, 30));
        Program.Check(list.Count == AIDownLossRules.Keep && list.Contains(g1) && AIDownLossRules.RecoverRefusal(list, -106, 27) != null, "keep: the grave with recovery downs stays while others go");

        // the host's 무덤: back to 0, taken
        Program.Check(AIDownLossRules.Lift(list, -106, 27) >= 1 && g1.RecoverDowns == 0 && g1.RecoverBy.Count == 0 && AIDownLossRules.RecoverRefusal(list, -106, 27) == null, "host: set back to 0, the step is taken again");

        // gone: the record no longer counts; a different grave at another place is unrelated
        for (int i = 0; i < 6; i++) AIDownLossRules.CountRecoverDown(list, -106, 27, "MushroomBrute");
        Program.Check(AIDownLossRules.RecoverRefusal(list, -106, 27) != null, "again 6 after the host's reset: refused again");
        g1.Gone = true; g1.GoneAt = 100f;
        Program.Check(AIDownLossRules.RecoverRefusal(list, -106, 27) == null && AIDownLossRules.CountRecoverDown(list, -106, 27, "x") == null, "gone: the opened grave's count is no refusal, nothing more is counted on it");
        var other = new List<DownLoss> { Grave(1, 10, 10) };
        Program.Check(AIDownLossRules.RecoverRefusal(other, 10, 10) == null, "another grave: no count, no refusal");

        // review-grave must-1 (2026-11-16 HEAD): a count split between the grave and a new grave beside it is the place's sum
        var sp = new List<DownLoss>();
        AIDownLossRules.Add(sp, Grave(1, -106, 27));
        AIDownLossRules.Add(sp, Grave(2, -105, 29));   // a down beside it left a new grave 2.2 tiles off
        var a = sp[0]; var b = sp[1];
        AIDownLossRules.CountRecoverDown(sp, -106, 27, "MushroomBrute"); AIDownLossRules.CountRecoverDown(sp, -106, 27, "MushroomBrute");
        AIDownLossRules.CountRecoverDown(sp, -105, 29, "MushroomBrute"); AIDownLossRules.CountRecoverDown(sp, -105, 29, "Caveling");   // a re-plan without where went to the newest
        Program.Check(a.RecoverDowns == 2 && b.RecoverDowns == 2 && AIDownLossRules.RecoverSum(sp, -106, 27) == 4 && AIDownLossRules.RecoverSum(sp, -105, 29) == 4,
            "split 2+2: each record has 2, the place sums 4");
        string spWhy = AIDownLossRules.RecoverRefusal(sp, -106, 27);
        Program.Check(spWhy == null && AIDownLossRules.LatestHelpGrave(sp) == b, "split 2+2 ((라)): the sum 4 is the help grave (the newest), no refusal under 6");
        string spJ = AIDownLossRules.Json(sp, 100f, s => s);
        Program.Check(spJ.Contains("\"recover_downs\":4") && spJ.Contains("4번 쓰러짐(MushroomBrute 3, Caveling 1)") && !spJ.Contains("\"recover_downs\":2"), "split 2+2: the report's note is the place's sum on both graves");
        AIDownLossRules.CountRecoverDown(sp, -106, 27, "MushroomBrute"); AIDownLossRules.CountRecoverDown(sp, -105, 29, "MushroomBrute");
        string sp6 = AIDownLossRules.RecoverRefusal(sp, -106, 27);
        Program.Check(sp6 != null && sp6.Contains("6번 쓰러짐") && AIDownLossRules.RecoverRefusal(sp, -105, 29) != null, "split 3+3: refused at either grave, with the sum and the causes together");
        var sp1 = new List<DownLoss>(); AIDownLossRules.Add(sp1, Grave(1, -106, 27)); AIDownLossRules.Add(sp1, Grave(2, -105, 29));
        AIDownLossRules.CountRecoverDown(sp1, -106, 27, "x"); AIDownLossRules.CountRecoverDown(sp1, -105, 29, "x");
        Program.Check(AIDownLossRules.Json(sp1, 100f, s => s).Contains("\"recover_note\":\"이 무덤을 열려다 2번"), "split 1+1: the notice ('가') from the sum 2");
        AIDownLossRules.Add(sp, Grave(3, -101, 27));   // 5 tiles off: another place
        sp[2].RecoverDowns = 2;
        Program.Check(AIDownLossRules.RecoverSum(sp, -106, 27) == 6 && AIDownLossRules.RecoverSum(sp, -101, 27) == 2 && AIDownLossRules.RecoverRefusal(sp, -101, 27) == null,
            "a grave more than 3 tiles off is not in the sum");
        Program.Check(AIDownLossRules.Lift(sp, -106, 27) == 2 && AIDownLossRules.RecoverSum(sp, -106, 27) == 0 && AIDownLossRules.RecoverSum(sp, -105, 29) == 0
            && sp[2].RecoverDowns == 2 && AIDownLossRules.RecoverRefusal(sp, -105, 29) == null, "host: every record within 3 tiles back to 0, the sum is 0, the far one stays");

        // review-grave check: the host's 무덤 without where goes to the latest blocked grave, not merely the latest one
        var hb = new List<DownLoss>();
        AIDownLossRules.Add(hb, Grave(1, -106, 27)); AIDownLossRules.Add(hb, Grave(2, 20, 20));
        Program.Check(AIDownLossRules.LatestBlockedWhere(hb) == null, "no blocked grave: no where (the latest grave as before)");
        for (int i = 0; i < 2; i++) AIDownLossRules.CountRecoverDown(hb, -106, 27, "MushroomBrute");
        Program.Check(AIDownLossRules.LatestBlockedWhere(hb) == null, "2 downs: under RecoverHelp, the host's 무덤 without where goes to the latest grave as before");
        AIDownLossRules.CountRecoverDown(hb, -106, 27, "MushroomBrute");
        Program.Check(AIDownLossRules.LatestBlockedWhere(hb) == "tile:-106,27", "(라) review fix: 3 downs (the help grave) — the host's 무덤 without where goes there, not the newer one");
        for (int i = 0; i < 3; i++) AIDownLossRules.CountRecoverDown(hb, -106, 27, "MushroomBrute");
        Program.Check(AIDownLossRules.LatestBlockedWhere(hb) == "tile:-106,27", "host without where: the blocked grave's tile, not the newer unblocked one");
        hb[0].Gone = true;
        Program.Check(AIDownLossRules.LatestBlockedWhere(hb) == null, "a blocked grave that is gone is not picked");

        // review-grave nice: a gone grave keeps no "don't plan" note while it is still shown
        var gn = new List<DownLoss> { Grave(1, 5, 5) };
        gn[0].RecoverDowns = 6; gn[0].RecoverBy.AddRange(new[] { "x", "x", "x", "x", "x", "x" });
        Program.Check(AIDownLossRules.Json(gn, 100f, s => s).Contains("recover_grave는 거절됨"), "gone note: shown while the grave is there");
        gn[0].Gone = true; gn[0].GoneAt = 99f;
        Program.Check(!AIDownLossRules.Json(gn, 100f, s => s).Contains("recover_") && AIDownLossRules.RecoverNote(gn[0]) == "", "gone note: dropped once the grave is gone");

        // wiring (text checks; the Unity side is not compiled here)
        string vit = Src("AICombat.cs"), grave = Src("AIGrave.cs"), goals = Src("AIGoals.cs");
        Program.Check(vit.Contains("S._lastDown = info;\r\n        try { AIGrave.OnDown(AIDownCause.FirstName(by));") || vit.Contains("S._lastDown = info;\n        try { AIGrave.OnDown(AIDownCause.FirstName(by));"),
            "wiring: every down tells AIGrave (before the stand-up adds the new grave)");
        Program.Check(grave.Contains("AIGoals.Goal.kind != GoalKind.Grave) return;") && grave.Contains("AIVitals.RecoverDown(s.Target.x, s.Target.y, by)"), "wiring: only a down under recover_grave counts, on the step's target tile");
        Program.Check(grave.Contains("string gate = RecoverGate(r.X, r.Y, fromHost);") && grave.Contains("return RecoverGate(known[li].X, known[li].Y, fromHost);")
            && grave.Contains("return AIVitals.RecoverRefusal(x, z);") && grave.Contains("AIVitals.RecoverLift(x, z)"), "wiring: CheckGoal refuses the upper LLM's step, the host's lifts it (with and without where)");
        Program.Check(goals.Contains("AIGrave.CheckGoal(server, player, wh, true)"), "wiring: the host's /ai goal 무덤 is fromHost");
        Program.Check(goals.Contains("if (wh == null) wh = AIVitals.RecoverBlockedWhere();\r\n            string bad = AIGrave.CheckGoal(server, player, wh, true);")
            || goals.Contains("if (wh == null) wh = AIVitals.RecoverBlockedWhere();\n            string bad = AIGrave.CheckGoal(server, player, wh, true);"),
            "wiring: the host's 무덤 without where takes the blocked grave before the check");
        Program.Check(grave.Contains("AIGoals.Goal.source != \"host\" ? AIVitals.RecoverRefusal(s.Target.x, s.Target.y) : null")
            && grave.Contains("if (blocked != null) { s.LastWhy = blocked; return res; }"), "wiring: a kept upper-LLM step at a refused grave stops (stall note says why), a host's step goes on");
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(brief.Contains("쓰러진 목표도 위험을 가늠해 다시 고를 수 있다. 예외: 한 무덤을 열려다 3번 이상 쓰러졌으면(grave.recover_downs) 그대로 다시 recover_grave하지 않는다 — 장비를 갖추거나, 다른 일을 하거나, say로 호스트에게 도움을 청한다(")
            && brief.Contains("recover_downs·recover_note") && brief.Contains("6번이면 recover_grave가 거절됨") && !brief.Contains("회수 3번 실패"),
            "brief ((라)): the exception next to the down rule (3 downs → gear, other work or the host's help), the grave fields' 6");
    }
}
