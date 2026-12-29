using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;

// The core-tests project links the complete AIBrain.StepPick.cs; these stand in for its game boundary.
namespace Unity.Entities
{
    public class World { }
    public struct Entity { }
}

public static partial class AIBrain
{
    private class AICandidate { public string kind, key; }
    // the pick's short line, as AIBrain.Summary makes it from the row's structural fields
    private static string Summary(AICandidate c) => AIChoiceHead.Summary(c.kind, c.key, "", "", "", false, 0, 0);
    private static readonly List<string> PickCalls = new List<string>();
    private static string rejection, _needReason;
    private static bool failObservation, _needCall;

    private static class AIBody { public static (float x, float z) Pos(World w, Entity p) => (2f, 4f); }
    private static string NpFacts(World w, Entity p) => "facts";
    private static class NpWatch
    {
        public static void Note(float now, float x, float z, string kind, string key, string facts)
        {
            PickCalls.Add($"watch {kind} {key}");
            if (failObservation) throw new InvalidOperationException("observer");
        }
    }
    private static class AIPlayerSpikeMod
    {
        public static void Log(string msg) => PickCalls.Add(msg);
        public static void LogError(string msg, Exception e) => PickCalls.Add(msg + ": " + e.Message);
    }
    private static class AIExpedition { public static void LowerAnswered(AICandidate c, float now) => PickCalls.Add("answered " + c.key); }
    private static string Trim(string text, int size) => text?.Substring(0, Math.Min(text.Length, size));
    private static string StaleReason(World w, Entity p, AICandidate c, int rev)
    {
        PickCalls.Add($"recheck {c.key} rev={rev}");
        return rejection;
    }
    private static void Apply(World w, Entity p, float now, AICandidate c) => PickCalls.Add("apply " + c.key);
    private static AnswerOutcome ApplyOrHold(World w, Entity p, float now, AICandidate c, string head)
    {
        PickCalls.Add("apply-or-hold " + head);
        return AnswerOutcome.ApplyNow;
    }

    internal static void CheckScriptPicks(string area)
    {
        var c = new AICandidate { kind = "mine", key = "ore" };
        var row = new StepRow { ExKey = "tile:1" };
        var move = new WalkingPickRun<MoveRunState>(MovePickWords) { St = new MoveRunState(1), Id = 4, Rev = 9 };
        var gather = new WalkingPickRun<GatherScriptState>(GatherPickWords) { St = new GatherScriptState(1), Id = 4, Rev = 9 };
        var craft = new StepPickRun<CraftScriptState>(CraftPickWords) { St = new CraftScriptState(1), Id = 4, Rev = 9 };
        string suffix = area == "gather" ? "" : " area=" + area;
        string prefix = area == "move" ? "이동탐험 스크립트" : area == "gather" ? "스크립트" : "① 실행기";
        string error = area == "move" ? "move rules" : area == "gather" ? "gather script" : "① rules";
        StepScriptState state = area == "move" ? (StepScriptState)move.St : area == "gather" ? gather.St : (StepScriptState)craft.St;
        void Pick()
        {
            PickCalls.Clear(); _needCall = false; _needReason = null;
            if (area == "move") move.ApplyPick(null, default, 20f, c, row, "R");
            else if (area == "gather") gather.ApplyPick(null, default, 20f, c, row, "R");
            else if (craft.Recheck(null, default, 20f, c, row)) PickCalls.Add(craft.ResultLine(c, "R"));
        }

        failObservation = true; rejection = "gone";
        var previous = StepScriptState.TestWatch;
        try
        {
            StepScriptState.TestWatch = (st, op, args, after, result) => { if (st == state && op == "Leave" && after) PickCalls.Add("excluded " + args[0]); };
            Pick();
        }
        finally { StepScriptState.TestWatch = previous; failObservation = false; }
        Program.Check(PickCalls.SequenceEqual(new[] { "watch mine ore", error + ": no-progress note failed: observer", "answered ore", "recheck ore rev=9",
            "excluded tile:1", "DECISION #4 SCRIPT DISCARD: gone (left out 5s)" + suffix })
            && _needCall && _needReason == prefix + " 선택 버림(gone)"
            && state.Excluded("tile:1", 24.999f) && !state.Excluded("tile:1", 25f) && !state.Excluded("ore", 21f),
            area + ": observer failure still notifies the expedition, checks the captured revision, excludes only the selected row for exactly 5 seconds, records the discard and requests a new choice");

        rejection = null;
        foreach (string kind in new[] { "mine", "travel_turn" })
        {
            c.kind = kind; move.IdleSince = gather.IdleSince = 12;
            Pick();
            // the line names the pick by its kind's word (no free description): "캐기 칸" for mine, "탐험 출구" for travel_turn
            string head = "DECISION #4 SCRIPT RESULT rule=R (" + AIChoiceHead.Verb(kind, "") + ")" + suffix;
            var expected = new List<string> { "watch " + kind + " ore", "answered ore", "recheck ore rev=9" };
            if (area == "craft") expected.Add(head);
            else if (kind == "travel_turn") expected.AddRange(new[] { head + " TURN", "apply ore" });
            else expected.Add("apply-or-hold " + head);
            Program.Check(PickCalls.SequenceEqual(expected) && !_needCall
                && (area != "move" || move.IdleSince == -1f) && (area != "gather" || gather.IdleSince == -1f),
                area + ": accepted " + kind + " follows its ordinary result path after observation and validation");
        }

        if (area == "move")
        {
            var mv = new MoveRunState(1);
            var exRun = new WalkingPickRun<MoveRunState>(MovePickWords) { St = mv, Id = 5, Rev = 9 };
            var exRow = new MoveRow { Kind = "explore", Key = "travel:1,0", ExKey = "exit:1,0", ExitMark = AIExploreJudge.ExitNew, Path = 3, X = 1, Y = 0 };
            mv.Decide(new[] { exRow }, new MoveRunFacts { Step = GoalKind.Explore, Now = 30f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100 }, new MoveRunParams());
            bool beforeRollback = mv.HasUnappliedExitPick && mv.RepeatPickCount == 1 && mv.LoopPickCount == 1;
            rejection = "gone";
            bool recheckOk = exRun.Recheck(null, default, 30.5f, new AICandidate { kind = "explore", key = "travel:1,0" }, exRow);
            rejection = null;
            Program.Check(beforeRollback && !recheckOk && !mv.HasUnappliedExitPick && mv.RepeatPickCount == 0 && mv.LoopPickCount == 0,
                "move: stale Recheck rolls back unapplied exit pick (_repN and _loop restored)");
        }
    }
}
