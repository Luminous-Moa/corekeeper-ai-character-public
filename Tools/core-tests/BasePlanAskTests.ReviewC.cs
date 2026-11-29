// BASEPLANASK review-C (2026-11-17, HEAD 결정 C꼭2 · C확인4 · C확인7): the answer read conservatively — a yes only by number, a no or
// leave-out word near a number never a yes, a line mixing yes and no where the number meant is not clear: no yes (asked again), a question
// in its words; the words said back only for what was really set; the release only of one object of the name with no no-word in the line.
// Every sentence of review-C's table is here.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BasePlanAskTests
{
    static BasePlanRecord RecOf(params string[] items)
    {
        var r = new BasePlanRecord { BaseId = "base" };
        var z = new BasePlanZone { Id = "craft", Kind = "craft" }; z.Rects.Add((-9, 2, -2, 7)); r.Zones.Add(z);
        for (int i = 0; i < items.Length; i++)
        {
            r.Slots.Add(new BasePlanSlot { Id = "s" + (i + 1), Zone = "craft", Item = items[i].Contains("Chest") ? "chest" : "station", X = -8 + i, Y = 3, ForMove = "m" + (i + 1) });
            r.Moves.Add(new BasePlanMove { Id = "m" + (i + 1), Item = items[i], EntX = 3 + i, EntY = 0, ToZone = "craft", To = "s" + (i + 1), Owner = "unknown", Origin = "unknown", State = "planned" });
        }
        return r;
    }

    static void ReviewC()
    {
        // ① 화로 ② 상자 ③ 상자 (review-C 꼭2's table)
        var r = RecOf("Furnace", "InventoryChest", "WoodenChest"); var q = AIBasePlanAsk.Open(r, "gemini", Now, true);
        MoveHeard C(string s) => AIBasePlanAsk.Classify(s, q, r.Moves);
        int Yes(MoveHeard h) => h.Verdicts.Count(kv => kv.Value);
        string V(MoveHeard h) => string.Join(",", h.Verdicts.OrderBy(kv => kv.Key).Select(kv => kv.Key + (kv.Value ? "+" : "-")));
        var wrong = new List<string>();
        foreach (var s in new[] { "1번은 옮겨 주지 마", "1번 그래도 안 돼", "1번 좋아하는 자리라 안 돼", "1번 된다고 안 했어", "다 돼, 1번은 빼고", "상자 옮겨", "1번 돼냐", "1번 돼?", "안 돼 1번",
                                  "1,2 그대로", "1, 2번 그대로", "다 돼 1번 말고", "1번 못 옮겨", "2번 돼, 2번 안 돼", "화로 돼", "1번 돼나", "1번 될까", "1번 안 돼 다 돼" })
        { var h = C(s); if (Yes(h) > 0) wrong.Add($"'{s}' → {V(h)}"); }
        Program.Check(wrong.Count == 0, "BASEPLANASK review-C 꼭2: no yes from a no or leave-out word near a number, a mixed line, a name alone, a question in words — " + (wrong.Count == 0 ? "none taken" : string.Join(" | ", wrong)));
        var mix = C("다 돼, 1번은 빼고"); var mix2 = C("안 돼 1번"); var ask = C("1번 돼냐");
        Program.Check(mix.Kind == MoveHeardKind.Mixed && mix.Verdicts.Count == 0 && mix2.Kind == MoveHeardKind.Mixed && ask.Kind == MoveHeardKind.Question
                      && V(C("1번은 옮겨 주지 마")) == "m1-" && V(C("1번 좋아하는 자리라 안 돼")) == "m1-" && C("1번 된다고 안 했어").Kind == MoveHeardKind.Other,
            $"BASEPLANASK review-C 꼭2: '다 돼, 1번은 빼고' and '안 돼 1번' — which number is meant not clear: no yes at all, asked again by number ({mix.Kind}, {mix2.Kind}); '돼냐' a question; a leave-out word after a number is its no");
        var keep = new[] { ("1번 돼", "m1+"), ("1번 돼 2번 안 돼", "m1+,m2-"), ("다 돼", "m1+,m2+,m3+"), ("다 그대로", "m1-,m2-,m3-"), ("1번만 돼", "m1+"), ("1번만 안 돼", "m1-"),
                           ("1번이랑 2번 돼", "m1+,m2+"), ("①② 좋아", "m1+,m2+"), ("1번, 2번 돼", "m1+,m2+"), ("2번 돼, 1번 안 돼", "m1-,m2+"), ("@Gemini 둘째 돼", "m2+") };
        var bad = keep.Where(k => V(C(k.Item1)) != k.Item2).Select(k => $"'{k.Item1}' → {V(C(k.Item1))} (want {k.Item2})").ToList();
        Program.Check(bad.Count == 0 && C("1번만 돼").Only, "BASEPLANASK review-C 꼭2: the plain answers still read — " + (bad.Count == 0 ? "all" : string.Join(" | ", bad)));
        // ① 작업대 ② 분해 작업대: a name is no yes, the shorter inside the longer neither
        var r2 = RecOf("WoodenWorkBench", "SalvageAndRepairStation"); var q2 = AIBasePlanAsk.Open(r2, "gemini", Now, true);
        var nm = AIBasePlanAsk.Classify("분해 작업대 옮겨", q2, r2.Moves);
        Program.Check(nm.Verdicts.Count == 0 && nm.Kind == MoveHeardKind.NoPoint, $"BASEPLANASK review-C 꼭2: '분해 작업대 옮겨' with a workbench and a salvage station asked — no yes, asked which number ({nm.Kind})");

        // 확인4: the words said back only for what the answer really set
        var r3 = RecOf("Furnace", "CookingPot"); var q3 = AIBasePlanAsk.Open(r3, "gemini", Now, true);
        r3.Moves[1].State = "dropped"; r3.Moves[1].Fail = "redesign";   // a new design took ② away, the question stays for ①
        var h3 = AIBasePlanAsk.Classify("1번 2번 돼", q3, r3.Moves);
        var done3 = AIBasePlanAsk.Apply(r3, q3, h3, Now + 5);
        string said = AIBasePlanAsk.Received(q3, h3, r3, done3);
        Program.Check(done3.SequenceEqual(new[] { "m1" }) && said.Contains("1번 옮길게요") && !said.Contains("2번 옮길게요") && said.Contains("2번은 설계가 바뀌어"),
            $"BASEPLANASK review-C 확인4: '옮길게요' only for the moves the answer set ({said})");

        // 확인7: the release — one object of the name, no no-word, not a question
        var rr = new BasePlanRecord();
        rr.AskedObjects.Add(new AskedObject { X = 3, Y = 0, Item = "Furnace", Answer = "no" }); rr.AskedObjects.Add(new AskedObject { X = 9, Y = 0, Item = "Furnace", Answer = "none" });
        rr.AskedObjects.Add(new AskedObject { X = 0, Y = 3, Item = "CookingPot", Answer = "no" });
        rr.AskedObjects.Add(new AskedObject { X = 5, Y = 5, Item = "WoodenWorkBench", Answer = "no" }); rr.AskedObjects.Add(new AskedObject { X = 6, Y = 5, Item = "SalvageAndRepairStation", Answer = "no" });
        var two = AIBasePlanAsk.ReleaseOf("@Gemini 화로 옮겨도 돼", rr);
        var negd = AIBasePlanAsk.ReleaseOf("@Gemini 솥 옮겨도 된다고 안 했어", rr);
        var but = AIBasePlanAsk.ReleaseOf("@Gemini 솥 옮겨도 돼, 화로는 말고", rr);
        var pot = AIBasePlanAsk.ReleaseOf("@Gemini 솥 옮겨도 돼", rr);
        var salv = AIBasePlanAsk.ReleaseOf("@Gemini 분해 작업대 옮겨도 돼", rr);
        Program.Check(two == null && negd == null && but == null && pot != null && pot.X == 0 && pot.Y == 3 && salv?.Item == "SalvageAndRepairStation",
            "BASEPLANASK review-C 확인7: '옮겨도 돼' releases one asked object only — two furnaces: none; a no-word in the line ('된다고 안 했어', '화로는 말고'): none; '분해 작업대' is not '작업대'");
        int n = AIBasePlanMove.Release(rr, pot.Item, Now, pot.X, pot.Y);
        Program.Check(n == 1 && rr.AskedObjects.Count(o => o.Answer == "free") == 1 && rr.AskedObjects.Find(o => o.Item == "CookingPot").Answer == "free" && AIBasePlanMove.Release(rr, "Furnace", Now) == 0,
            "BASEPLANASK review-C 확인7: the release frees that one row (its tile and item) only; a name of two rows frees none");

        // the game's lines (확인8 · 확인10 · 확인2)
        string plan = BasePlanSources.Moves, chat = NoComments(Src("AIPlayerSpikeMod.Chat.cs")), place = NoComments(Src("AIBasePlanPlace.cs"));
        string saidB = Body(plan, "public static string HostSaid(World server, Entity player, AIAgent a, string text, bool all = false)"), heard = Body(plan, "static string Heard(BasePlanRecord rec, BasePlanMoveAsk q, string text, long unix, bool named)");
        int line = chat.IndexOf("if (ids.Count == 0) { try { AIBasePlan.HostLine(text); }", StringComparison.Ordinal), note = chat.IndexOf("if (ids.Count == 0) { NoteHostLine(text, speaker); return; }", StringComparison.Ordinal);
        Program.Check(saidB.Contains("var q = rec.Asks.Find(x => x.State == BasePlanMoveAsk.Open);") && !saidB.Contains("x.By == a.Id") && heard.Contains("AIBasePlanAsk.Received(q, h, rec, done)")
                      && heard.Contains("case MoveHeardKind.Mixed:") && line > 0 && note > line && Body(plan, "public static void HostLine(string text)").Contains("Heard(rec, q, text, UnixSec, false);"),
            "BASEPLANASK review-C 확인10 (game): the host's line answers the base's open question whichever member it names (or none: HostLine before the world-chat note); said back by what Apply set; a mixed line asked again");
        Program.Check(!Body(place, "static void Seen(World server, Entity player, float3 me, BasePlanSlot s, ObjectID item)").Contains("AIBasePlanNear.Open("),
            "BASEPLANASK review-C 확인8 · 확인2 (game, 3판 F6 gone): a station seen on a slot opens no '?' chest slot (there are none)");
    }
}
