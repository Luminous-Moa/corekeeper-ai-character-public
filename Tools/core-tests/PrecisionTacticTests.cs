using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Unity.Mathematics;

public static class PrecisionTacticTests
{
    private const string Tactic = "{\"intent\":\"한 발 유인\",\"codes\":[\"poke_lure\"],\"anchor\":\"tile:-4,2\"}";
    private static PlanAnswer Answer(string decision, string value = null) =>
        AIPlanProtocol.Read("{\"answer\":{\"decision\":\"" + decision + "\"" + (value == null ? "" : ",\"tactic\":" + value) + "}}").Answer;

    public static void Run()
    {
        var all = PrecisionCodesMask.Available(true, true, true);
        var mask = PrecisionCodesMask.Read(all.Cast<object>().ToList());
        var set = Answer("set", Tactic);
        Program.Check(all.Count == 11 && PrecisionCodesMask.Codes(mask).SequenceEqual(all)
            && PrecisionCodesMask.Available(false, false, false).Count == 5
            && PrecisionCodesMask.Available(false, true, false).Count == 9
            && PrecisionCodesMask.Available(true, false, true).Count == 9
            && PrecisionCodesMask.Has(PrecisionCodesMask.EffectiveOf(set.Tactic), PrecisionCode.MoveSpot)
            && !PrecisionCodesMask.Has(set.Tactic.CodesMask, PrecisionCode.MoveSpot), "PT-1 equipment, wire mask and runtime-only lure return");

        var store = new PrecisionTacticStore();
        store.Apply(set, true, "p", true, 1, 1);
        var fact = store.CachedReportFact;
        var g = new GoalFacts { Text = "없음", Tactic = fact };
        string report = AIReportFourZone.Render(new FourZoneInput { Goal = g, Trigger = "periodic" }).ReportJson;
        using var doc = JsonDocument.Parse(report);
        var active = doc.RootElement.GetProperty("state").GetProperty("work").GetProperty("tactic");
        Program.Check(active.GetProperty("anchor").GetString() == "tile:-4,2" && active.GetProperty("codes").GetArrayLength() == 1
            && Answer("keep", Tactic).HasTactic && Answer("hold", Tactic).HasTactic
            && Answer("hold", "{}").TacticClear && Answer("keep", "null").TacticClear && !Answer("keep").HasTactic,
            "PT-2 optional patch, clear and original active codes");
        var w = new ReportWorldFacts();
        foreach (bool ready in new[] { false, true })
        {
            w.CanDo.Tactic = ready ? all : null;
            using var obj = JsonDocument.Parse(AIReportWorld.CanDoObject4Zone(w, false, s => s));
            using var field = JsonDocument.Parse("{" + AIReportWorld.CanDoField(w, false, s => s).TrimEnd(',') + "}");
            foreach (var cd in new[] { obj.RootElement, field.RootElement.GetProperty("can_do") })
                Program.Check(cd.EnumerateObject().Last().Name == "sleep" && cd.TryGetProperty("tactic", out _) == ready,
                    "PT-2 can_do.sleep remains last, equipment present=" + ready);
        }

        store.Apply(Answer("keep"), false, "p", false, 1, 1);
        store.Apply(Answer("hold"), false, "p", false, 1, 1);
        store.OnGoalChanged("p:1", true, true, "p");
        store.OnGoalChanged("p:2", false, true, "p");
        store.TickBaseLatch(true);
        Program.Check(store.CachedReportFact == fact && store.OwnerSource == "p", "PT-3 keep, refusal and plan transitions preserve the binding");
        store.OnPlanEnded("p");
        Program.Check(store.Active == null, "PT-3 plan end");
        store.Apply(Answer("hold", Tactic), true, "llm:hold#3", true, 1, 1);
        store.TickBaseLatch(false);
        store.TickBaseLatch(true);
        Program.Check(store.Active == null, "PT-3 return to base clears waiting tactic");
        store.Apply(Answer("keep", Tactic), false, "p", false, 1, 1);
        store.Apply(Answer("keep", "null"), false, "p", false, 1, 1);
        Program.Check(store.Active == null, "PT-3 explicit clear");
        store.Apply(set, true, "p", false, 1, 1);
        store.Apply(Answer("set"), true, "q", false, 1, 1);
        Program.Check(store.Active == null, "PT-3 replacement without patch");
        store.Apply(set, true, "p", false, 1, 1);
        store.Clear();
        store.Apply(set, true, "p", false, 2, 1);
        Program.Check(store.Active == null, "PT-3 delayed pre-down reply ignored");

        store.Apply(Answer("hold", Tactic), true, "llm:hold#4", false, 2, 2);
        store.OnGoalChanged("old", true, false, null);
        store.OnPlanEnded("old");
        Program.Check(store.OwnerSource == "llm:hold#4", "PT-3 old plan cannot release a new hold");
        store.OnGoalChanged("host", false, false, null);
        Program.Check(store.Active == null && store.CachedReportFact == null, "PT-3 host goal replaces a hold");
        store.Apply(Answer("keep", Tactic), false, "goal", false, 2, 2);
        store.OnGoalChanged("goal", true, false, null);
        Program.Check(store.Active == null, "PT-3 standalone goal completion clears its tactic");
        Program.Check(AIPlanProtocol.Read("{\"precision_tactic\":true}").PrecisionTacticReady
            && !AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\"}}").PrecisionTacticReady, "PT-3 absent readiness means off");

        var foe = new PrecisionTargetKey(new CombatEntityKey(41, 2));
        var reused = new PrecisionTargetKey(new CombatEntityKey(41, 3));
        var floor = new PrecisionTargetKey(PrecisionTargetKind.TileCluster, new int2(0, 0));
        var spot = new PrecisionTargetKey(PrecisionTargetKind.SpotTile, new int2(0, 0));
        AIPrecisionClaimLedger.Claim("a", "Gemini", foe, 0);
        AIPrecisionClaimLedger.Claim("b", "B", floor, 0);
        AIPrecisionClaimLedger.Claim("c", "C", spot, 0);
        string Other(PrecisionTargetKey t) => AIPrecisionClaimLedger.Suffix("d", t, 1);
        Program.Check(Other(foe).Contains("[전담 아군: Gemini]") && Other(reused) == "" && AIPrecisionClaimLedger.Suffix("a", foe, 1) == ""
            && Other(new PrecisionTargetKey(floor.Kind, new int2(2, 0))) != ""
            && Other(new PrecisionTargetKey(spot.Kind, new int2(1, 0))) != ""
            && Other(new PrecisionTargetKey(spot.Kind, new int2(2, 0))) == "", "PT-4 identity and claim radii");
        AIPrecisionClaimLedger.Claim("a", "Gemini", foe, 2);
        AIPrecisionClaimLedger.ReleaseMember("c");
        Program.Check(Other(spot) == "" && AIPrecisionClaimLedger.Suffix("d", floor, 3.5f) == ""
            && AIPrecisionClaimLedger.Suffix("d", foe, 4) != "" && AIPrecisionClaimLedger.Suffix("d", foe, 5.5f) == "",
            "PT-4 release, renewal and expiry");

        foreach (var kind in new[] { PrecisionTargetKind.Step, PrecisionTargetKind.SpotTile, PrecisionTargetKind.TileCluster })
        {
            var code = kind == PrecisionTargetKind.Step ? PrecisionCode.StepGap
                : kind == PrecisionTargetKind.SpotTile ? PrecisionCode.SpreadAlly : PrecisionCode.HoeHazard;
            PrecisionChoice At(int x, int y) => new PrecisionChoice(code, new PrecisionTargetKey(kind, new int2(x, y)), "tile");
            var old = At(0, 0);
            var near = At(2, 1);
            var options = new List<PrecisionChoice> { At(2, 2), new PrecisionChoice(PrecisionCode.SlipPast, near.Target, "other") };
            Program.Check(PrecisionTacticBook.RevalidateChoice(old, options).Code == PrecisionCode.None, "PT-5 reject distant or other code");
            options.Add(near);
            Program.Check(PrecisionTacticBook.RevalidateChoice(old, options).Same(near), "PT-5 refresh a nearby tile");
            options.Add(old);
            Program.Check(PrecisionTacticBook.RevalidateChoice(old, options).Same(old), "PT-5 prefer exact tile");
        }
        var book = new PrecisionTacticBook();
        var choices = new List<PrecisionChoice>();
        Program.Check(!book.Evaluate(choices, 0, 0) && !book.HasPending, "PT-5 empty pass");
        choices.Add(new PrecisionChoice(PrecisionCode.PokeLure, foe, "유인"));
        Program.Check(!book.Evaluate(choices, 1, 0) && book.HasActiveLatch(1.49f) && !book.HasPending, "PT-5 local singleton");
        choices.Add(new PrecisionChoice(PrecisionCode.MoveSpot, spot, "복귀"));
        Program.Check(book.Evaluate(choices, 2, 0.1f), "PT-5 increased threats");
        void Begin(float now) => book.BeginRequest("w", 2, 3, 4, choices, now);
        PrecisionTacticBook.ReplyOutcome Reply(float now, string error = "") =>
            book.CompleteReply("w", book.AskId, 2, 3, 4, 0, "poke_lure", error, choices, now);
        Begin(1);
        using var wire = JsonDocument.Parse(PrecisionTacticJson.SerializeRequest("w", "a", book.AskId, 2, 3, fact, "위협", choices));
        Program.Check(wire.RootElement.GetProperty("choices")[1].GetProperty("id").GetString() == "c2"
            && Reply(1.1f) == PrecisionTacticBook.ReplyOutcome.Applied && book.HasActiveLatch(3.89f) && !book.HasActiveLatch(3.91f),
            "PT-5 reply latch and wire ids");
        book.Expire(1.2f);
        Program.Check(!book.Evaluate(choices, 2, 1.3f) && book.Evaluate(choices, 2, 1.66f), "PT-5 shot expiry respects minimum interval");
        book.LastActionNote = "유인";
        Program.Check(!book.Done(true, 0) && !book.Done(false, 1) && !book.Done(true, 2) && !book.Done(true, 3.4f)
            && book.Done(true, 3.5f), "PT-5 completion needs 1.5 continuous seconds clear after acting");
        Begin(1.7f);
        Reply(1.8f);
        book.Expire(1.81f, targetGone: true);
        Program.Check(!book.Evaluate(choices, 2, 2f) && book.Evaluate(choices, 2, 2.02f), "PT-5 lost target shortens cooldown");
        for (int i = 0; i < 5; i++)
        {
            Begin(2 + i);
            var outcome = book.CompleteReply(i == 0 ? "x" : "w", i == 1 ? -1 : book.AskId, i == 2 ? -1 : 2,
                i == 3 ? -1 : 3, i == 4 ? -1 : 4, 0, "poke_lure", "", choices, 2.1f + i);
            Program.Check(outcome == PrecisionTacticBook.ReplyOutcome.IgnoredStale, "PT-5 stale field " + i);
        }
        Begin(7);
        choices[0] = new PrecisionChoice(PrecisionCode.PokeLure, reused, "다른 적");
        Program.Check(Reply(7.1f) == PrecisionTacticBook.ReplyOutcome.IgnoredStale, "PT-5 closed target version");
        Begin(8);
        Program.Check(Reply(8.1f, "busy") == PrecisionTacticBook.ReplyOutcome.IgnoredStale, "PT-5 busy is stale");
        for (int i = 0; i < 3; i++) { Begin(9 + i); Reply(9.1f + i, "timeout"); }
        Program.Check(book.InBackoff(26) && !book.InBackoff(26.2f), "PT-5 three failures and 15s backoff");
        book.PlanSuccess();
        Begin(12);
        Program.Check(!book.InBackoff(12) && Reply(12.1f, "not_ready") == PrecisionTacticBook.ReplyOutcome.NotReady, "PT-5 plan success and missing key");
    }
}
