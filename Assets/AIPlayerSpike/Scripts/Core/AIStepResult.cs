// AIStepResult — the result of a plan step or a goal that ended, decided in one place (Decide) from the facts the end path gives
// (StepEndIn), with the order the planner applies it in (SettleSteps) and the words every report field takes from it (WhyEnded,
// EventLine, StoppedWhy, DroppedWhy, OrderNote). Unity-free (Tools/core-tests). The planner applies it (AIPlanner.StepResult.cs).
//  - The reason in full goes to why_ended only; events, plan.stopped, host_order and experience carry the result word and the time.
//    An end an answer made: its reason is that answer's why, which last_decision carries — why_ended points to it (AnswerPointer).
//  - A range farm step always carries "(된 칸 n/m)": n done this step, m = n + the tiles not done (ground that does not fit the
//    seed, tiles held out after a failure). One tile not done or more: blocked (goal_stalled), the plan held at that step.
//  - A blocked step holds the plan (Holds); a step the code put in (soft) or a code-made end (empty take, deferred take) goes on.
using System;
using System.Collections.Generic;
using System.Text;

// Cleared: a goal that ended outside Settle (AIStepResult.Cleared: a replace, a hold, /ai stop, a code restart, a new plan's first step)
public enum StepPath { Finished, UpperStop, ExecBlocked, Unconfirmed, CannotStart, Orphaned, AreaEnd, SoftFail, EmptyPass, Defer, Cleared }
public enum StepHandling { None = 0, SoftSkipped, EmptyPassed, K1PutBack, RetriedOtherChest }
public enum StepWhy { None, MaterialShort, NoChestRoom, NotInChest, NoRecipient, NotTaken, NoSpot, NoItem, Stalled,
                      NothingToDo, RuleGap, GroundMismatch, HeldTiles, GoalLost, Unconfirmed, WrongWhere, RootCovered }

// The facts an end path fills in (values only)
public struct StepEndIn
{
    public StepPath Path; public StepWhy Why;
    public string Step, Source, GoalDo, Where;     // the step's text (PlanStep.Text or the goal's text), the goal's source, its wire do and where
    public bool InPlan, ByCode, Soft; public int PlanAt, PlanOf;   // step k of n (a goal on its own: 0 of 0)
    public bool AreaStep;                          // a range farm step (n/m always)
    public string Detail;                          // the end's words: completion basis / block reason / the goal check's refusal
    public string EndWhy;                          // the goal end's sentence (logs, the experience record's cause); null: by the path
    public string ClearedOutcome, ClearedCls;      // Orphaned: the values of the goal's end when it was cleared
    public EndBy ClearedBy;                        // Orphaned: who ended that goal (GoalEnd.By)
    public bool FromGoal; public string GoalStep;  // the end of the goal running now (AIGoals.EndIn): the plan step it ran (AIGoal.stepText, "" outside a plan)
    public int[] GoalOrders, Carried;              // the host orders the goal was set with (AIGoals.EndIn) and the ones its source follows at the end (DecideNow)
    public EndedGoal Ended;                     // the ended goal's or step's values (do, item, mode, slot: body goal_facts.last); null: not known
    public string Shown;                           // a plan step that ended without its goal (cannot start, already met): its words with the code's mark; null: Step
    public int DoneN, GroundCut, HeldCut, RootCut; // AreaEnd: done tiles, ground mismatch, held tiles, unremovable root tiles (-1 none)
    public List<(int x, int y, string ground)> CutTiles; public List<(int x, int y)> HeldTiles, RootTiles;
    public (string tiles, string layers) AreaGround;   // AreaEnd: observed coordinates and their ground in the same order
    public string Basis;                           // the basis words (StepBasis)
    public string BasisReason;                     // the basis failure-memory reason code (StepBasis.Reason)
    public bool MoveBlocked;                       // structured movement/access block signal from execution or refusal
    public List<string> RelatedItems;              // structured English ObjectIDs related to this step end
    public int AgainN; public string AgainWords;   // the same step and shortage blocked again within 30 min (BlockRepeat): n and its words
    public long Done;                              // work already done on the ending goal before ClearGoal (take/store/smelt/gather more/craft more)
    public int GoalRev;                            // goal revision of the ending execution (0 for steps that never started a goal run: CannotStart, StepMet, SoftSkip)
    public int AnswerReport;                       // report id of the answer that caused this end (0: none)
    public float At; public long Unix;
}

// The values of a goal or plan step that ended (StepResult.Ended), as body goal_facts.last says them: its kind's wire word, its item
// ("" for none), its mode and its slot (-1 none). Of a plan step: EndedGoal.Of (Core/AIReportGoal.cs)
public sealed partial class EndedGoal
{
    public string Do = "", Item = "", Mode = "";
    public int Slot = -1;
    public int[] Slots;
    public bool All;
}

public sealed class StepResult
{
    public StepPath Path; public string Outcome;   // completed | blocked | unknown | system | cancelled | empty (the ExpRun words)
    public string Word;                            // the result word
    public string Trigger;                         // goal_done | goal_stalled | plan_step_failed | null (no call of its own)
    public bool GoesOn, Holds;                     // the plan goes on to its next step / is held at this step
    public string Cls = ""; public bool PlaceBound;
    public string Step, Source, GoalDo; public bool InPlan; public int PlanAt, PlanOf;
    public string Shown = "";                     // the step as the reports show it (Step: the end path's words, which other modules compare):
                                                  // a plan step's goal: the step's words with the code's mark (as plan.now), else Step
    public EndBy By;                               // who ended a goal outside Settle (Cleared; an Orphaned result takes it from that end)
    public int[] Orders = new int[0];              // the host orders the ended goal followed: those it was set with and those its source followed just before the end (OrdersOf)
    public bool SameAgain;                         // Cleared: a replace by the same goal (its words' values the same: AIGoals.SameAim)
    public EndedGoal Ended;                        // the ended goal's or step's values (body goal_facts.last); null: not known
    // an end an answer made (a hold, an answer's set over a running goal, a new plan whose first step cannot start): that answer's report
    // number and its why. The why's place is last_decision: why_ended points to it while last_decision is that answer (WhyEnded)
    public int Answer; public string AnswerWhy;
    public int StopAnswerReport;                   // report number of the step.stop answer that ended this step (0: none; populates EventRecord.AnswerReport without altering why_ended or host_order.note)
    public int GoalRev;                            // goal revision of the ending execution (0 when no goal run started)
    public int DoneN = -1, DoneM = -1;
    public string What = "", Where = "", Change = "", Basis = "";   // the reason: what, where, what change would undo it, the basis
    public List<(int x, int y, string ground)> CutTiles;
    public (string tiles, string layers) AreaGround;
    public string EndWhy;
    public int AgainN; public string AgainWords;
    public float At; public long Unix;
    public int Nth = 1;                            // the n-th block of the held step's line (the planner fills it)
    public int AcceptedBy;                         // the report number of the answer that accepted it (0: none)
    public StepHandling Handling;
    public long Done;                              // work already done on the ending goal when it ended (carried into PlanHeld)
    public bool MoveBlocked;                       // whether this step ended due to a movement or route access block
    public List<string> RelatedItems = new List<string>();   // structured English ObjectIDs related to this end (never null)

    // The value ClearGoal takes: the sentence (logs, the experience record's cause), the outcome and class as values, this result
    public GoalEnd ToGoalEnd() => new GoalEnd(EndWhy ?? AIStepResult.DefaultEndWhy(this), Outcome, Cls) { Result = this };
    // Deep copy of this result and its mutable reference fields (Orders, Ended, CutTiles).
    public StepResult Copy() => CopyOf(this);

    public static StepResult CopyOf(StepResult src)
    {
        if (src == null) return null;
        var copy = new StepResult();
        copy.Path = src.Path;
        copy.Outcome = src.Outcome;
        copy.Word = src.Word;
        copy.Trigger = src.Trigger;
        copy.GoesOn = src.GoesOn;
        copy.Holds = src.Holds;
        copy.Cls = src.Cls;
        copy.PlaceBound = src.PlaceBound;
        copy.Step = src.Step;
        copy.Source = src.Source;
        copy.GoalDo = src.GoalDo;
        copy.InPlan = src.InPlan;
        copy.PlanAt = src.PlanAt;
        copy.PlanOf = src.PlanOf;
        copy.Shown = src.Shown;
        copy.By = src.By;
        if (src.Orders != null)
        {
            var orders = new int[src.Orders.Length];
            for (int i = 0; i < src.Orders.Length; i++) orders[i] = src.Orders[i];
            copy.Orders = orders;
        }
        else
        {
            copy.Orders = null;
        }
        copy.SameAgain = src.SameAgain;
        if (src.Ended != null)
        {
            var ended = new EndedGoal();
            ended.Do = src.Ended.Do;
            ended.Item = src.Ended.Item;
            ended.Mode = src.Ended.Mode;
            ended.Slot = src.Ended.Slot;
            ended.Slots = CopyInts(src.Ended.Slots);
            ended.All = src.Ended.All;
            copy.Ended = ended;
        }
        copy.Answer = src.Answer;
        copy.AnswerWhy = src.AnswerWhy;
        copy.StopAnswerReport = src.StopAnswerReport;
        copy.GoalRev = src.GoalRev;
        copy.DoneN = src.DoneN;
        copy.DoneM = src.DoneM;
        copy.What = src.What;
        copy.Where = src.Where;
        copy.Change = src.Change;
        copy.Basis = src.Basis;
        if (src.CutTiles != null)
        {
            var tiles = new List<(int x, int y, string ground)>(src.CutTiles.Count);
            for (int i = 0; i < src.CutTiles.Count; i++) tiles.Add(src.CutTiles[i]);
            copy.CutTiles = tiles;
        }
        copy.AreaGround = src.AreaGround;
        copy.EndWhy = src.EndWhy;
        copy.AgainN = src.AgainN;
        copy.AgainWords = src.AgainWords;
        copy.At = src.At;
        copy.Unix = src.Unix;
        copy.Nth = src.Nth;
        copy.AcceptedBy = src.AcceptedBy;
        copy.Handling = src.Handling;
        copy.Done = src.Done;
        copy.MoveBlocked = src.MoveBlocked;
        copy.RelatedItems = src.RelatedItems == null ? new List<string>() : new List<string>(src.RelatedItems);
        return copy;
    }

    private static int[] CopyInts(int[] src)
    {
        if (src == null) return null;
        var dst = new int[src.Length];
        for (int i = 0; i < src.Length; i++) dst[i] = src[i];
        return dst;
    }
}

// What a step check's refusal is, beside its words (the planner reads the mark, not the sentence; cleared before a plan step's check,
// and Take clears it as it reads it, so no later check reads a mark it did not set)
//  - Met: the step's aim already holds (a goto or home where it stands) — the step is done, not blocked.
//  - WhereBound: the step's where is the cause (a farm range outside the farm room, a where of a wrong form, a place not known) — a
//    place-bound block (the same item elsewhere is not blocked by it).
public static class AIStepRefusal
{
    public struct Mark
    {
        public bool Met, WhereBound;
        public List<string> RelatedItems;
    }
    public static bool Met { get; private set; }
    public static bool WhereBound { get; private set; }
    private static List<string> _relatedItems;
    public static IReadOnlyList<string> RelatedItems => _relatedItems;
    public static void Clear() { Met = false; WhereBound = false; _relatedItems = null; }
    public static string MetWords(string words) { Met = true; return words; }
    public static string WhereWords(string words) { if (words != null) WhereBound = true; return words; }
    public static string ItemWords(string words, params string[] items)
    {
        if (words != null) AddItems(items);
        return words;
    }
    public static void AddItem(string item)
    {
        if (string.IsNullOrEmpty(item)) return;
        if (_relatedItems == null) _relatedItems = new List<string>();
        _relatedItems.Add(item);
    }
    public static void AddItems(IEnumerable<string> items)
    {
        if (items == null) return;
        foreach (var item in items) AddItem(item);
    }
    // the reader's one read: the marks as they are, then cleared
    public static Mark Take()
    {
        var m = new Mark
        {
            Met = Met,
            WhereBound = WhereBound,
            RelatedItems = _relatedItems == null ? new List<string>() : new List<string>(_relatedItems),
        };
        Clear();
        return m;
    }
}

// The order the planner applies a result in (SettleSteps)
public enum SettleStep { RecordLast, CodeHandled, K3Decide, Hold, TidyHeld, OrderNote, EventLine, IdleOrK3Side, Report, Advance, PlanEnd, K3SideEnd, IdleStart, None }

// Where a result's basis is read from (one place: AIPlanner.StepResult Basis)
public interface IStepBasis { StepBasis Of(in StepEndIn x); }
public struct StepBasis { public string Words; public string Blocks; public long SinceUnix; public int Count; public string Reason; }

public static partial class AIStepResult
{
    public const string HeldHead = "붙잡힘 — ";
    public const string DroppedHead = "버림(";
    public const int WhereTiles = 3;

    public static StepResult Decide(in StepEndIn x)
    {
        var r = new StepResult
        {
            Path = x.Path, Step = x.Step ?? "", Shown = x.FromGoal && !string.IsNullOrEmpty(x.GoalStep) ? x.GoalStep : x.Shown ?? x.Step ?? "", Source = x.Source ?? "", GoalDo = x.GoalDo ?? "", InPlan = x.InPlan, PlanAt = x.PlanAt, PlanOf = x.PlanOf,
            At = x.At, Unix = x.Unix, Basis = x.Basis ?? "", AreaGround = x.AreaGround, EndWhy = x.EndWhy, AgainN = x.AgainN, AgainWords = x.AgainWords, What = x.Detail ?? "",
            Orders = OrdersOf(x.GoalOrders, x.Carried), Ended = x.Ended, Done = x.Done > 0 ? x.Done : 0, GoalRev = x.GoalRev, StopAnswerReport = x.AnswerReport,
            RelatedItems = CleanRelatedItems(x.RelatedItems),
        };
        var path = x.Path;
        if (x.Soft && (path == StepPath.ExecBlocked || path == StepPath.CannotStart || path == StepPath.Orphaned || path == StepPath.Unconfirmed)) path = StepPath.SoftFail;
        switch (path)
        {
            case StepPath.Finished: Set(r, "completed", "완료", "goal_done", true); break;
            case StepPath.UpperStop: Set(r, "completed", "완료(위쪽이 끝냄)", "goal_done", true); break;
            case StepPath.AreaEnd:
            {
                int ground = Math.Max(0, x.GroundCut), held = Math.Max(0, x.HeldCut), root = Math.Max(0, x.RootCut), done = Math.Max(0, x.DoneN);
                r.DoneN = done; r.DoneM = done + ground + held + root; r.What = "";
                if (ground + held + root == 0) { Set(r, "completed", "완료", "goal_done", true); break; }
                Set(r, "blocked", "막힘", "goal_stalled", false);
                r.Cls = ground > 0 ? ClsOf(StepWhy.GroundMismatch) : held > 0 ? ClsOf(StepWhy.HeldTiles) : ClsOf(StepWhy.RootCovered);
                r.PlaceBound = true;
                r.CutTiles = x.CutTiles;
                r.Where = TilesWords(x.CutTiles, x.HeldTiles, x.RootTiles, ground + held + root);
                break;
            }
            case StepPath.ExecBlocked: Set(r, "blocked", "막힘", "goal_stalled", false); r.Cls = ClsOf(x.Why); break;
            case StepPath.Unconfirmed: Set(r, "unknown", "결과 모름", "goal_stalled", false); break;
            case StepPath.CannotStart:   // its where the cause: a place-bound block; else by its kind
                Set(r, "blocked", "막힘", "plan_step_failed", false); r.Cls = x.Why == StepWhy.WrongWhere ? ClsOf(x.Why) : ClsOfDo(x.GoalDo); r.PlaceBound = PlaceBoundCls(r.Cls); break;
            case StepPath.Orphaned:
            {
                string o = string.IsNullOrEmpty(x.ClearedOutcome) ? "blocked" : x.ClearedOutcome;
                Set(r, o, OutcomeWord(o, x.ClearedBy), "plan_step_failed", false);
                r.Cls = x.ClearedCls ?? "";
                break;
            }
            case StepPath.SoftFail: Set(r, "blocked", "막힘", null, true); r.Handling = StepHandling.SoftSkipped; r.Cls = x.Path == StepPath.CannotStart ? ClsOfDo(x.GoalDo) : x.Path == StepPath.Orphaned ? x.ClearedCls ?? "" : ClsOf(x.Why); break;
            case StepPath.EmptyPass: Set(r, "empty", OutcomeWord("empty", EndBy.None), null, true); r.Handling = StepHandling.EmptyPassed; break;
            case StepPath.Defer: Set(r, "cancelled", OutcomeWord("cancelled", EndBy.None), null, true); break;
        }
        r.Path = path;
        if (r.Outcome == "blocked" && (x.Path == StepPath.ExecBlocked || x.Path == StepPath.CannotStart))
            r.MoveBlocked = x.MoveBlocked || IsMoveBasisReason(x.BasisReason, x.Path, x.Why) || IsMoveStepWhy(x.Path, x.Why, x.GoalDo);
        if (x.AreaStep && r.DoneM < 0 && path == StepPath.Finished) { r.DoneN = Math.Max(0, x.DoneN); r.DoneM = r.DoneN; }
        return r;
    }

    // Distinguishes current execution movement blocks from historical failure-memory records attached to non-movement blocks
    // (such as full chests, missing chest items, or pre-start refusals).
    private static bool IsMoveBasisReason(string basisReason, StepPath path, StepWhy why)
    {
        if (path != StepPath.ExecBlocked) return false;
        if (why != StepWhy.None && why != StepWhy.Stalled) return false;
        return basisReason == "PlanNone" || basisReason == "TripStop";
    }

    private static bool IsMoveStepWhy(StepPath path, StepWhy why, string goalDo)
        => path == StepPath.ExecBlocked && why == StepWhy.Stalled
           && (goalDo == "goto" || goalDo == "explore" || goalDo == "home" || goalDo == "recover_grave");

    public static List<string> CleanRelatedItems(IEnumerable<string> items)
    {
        var outList = new List<string>();
        if (items == null) return outList;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in items)
        {
            if (!IsEnglishObjectId(raw)) continue;
            if (seen.Add(raw)) outList.Add(raw);
        }
        return outList;
    }

    private static bool IsEnglishObjectId(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        char c0 = s[0];
        if (c0 < 'A' || c0 > 'Z') return false;
        for (int i = 1; i < s.Length; i++)
        {
            char c = s[i];
            bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
            if (!ok) return false;
        }
        return true;
    }

    private static void Set(StepResult r, string outcome, string word, string trigger, bool goesOn)
    {
        r.Outcome = outcome; r.Word = word; r.Trigger = trigger; r.GoesOn = goesOn; r.Holds = !goesOn;
    }

    // "안 된 칸 (3,3) (3,4) (3,5) 외 6칸": the ground tiles first, then the held ones
    private static string TilesWords(List<(int x, int y, string ground)> cut, List<(int x, int y)> held, List<(int x, int y)> root, int total)
    {
        var all = new List<string>();
        if (cut != null) foreach (var t in cut) all.Add($"({t.x},{t.y})");
        if (held != null) foreach (var t in held) { string s = $"({t.x},{t.y})"; if (!all.Contains(s)) all.Add(s); }
        if (root != null) foreach (var t in root) { string s = $"({t.x},{t.y})"; if (!all.Contains(s)) all.Add(s); }
        if (all.Count == 0) return "";
        int shown = Math.Min(WhereTiles, all.Count);
        int more = Math.Max(total, all.Count) - shown;
        return "안 된 칸 " + string.Join(" ", all.GetRange(0, shown)) + (more > 0 ? $" 외 {more}칸" : "");
    }

    // The experience class of a blocked step (by the ① rules' reason)
    public static string ClsOf(StepWhy w)
    {
        switch (w)
        {
            case StepWhy.MaterialShort: return "cannot_craft";
            case StepWhy.NoChestRoom: return "no_place";
            case StepWhy.NotInChest: return "no_source";
            case StepWhy.NoRecipient: case StepWhy.NotTaken: return "no_target";
            case StepWhy.NoSpot: return "no_spot";
            case StepWhy.NoItem: return "no_item";
            case StepWhy.Stalled: return "stalled";
            case StepWhy.NothingToDo: return "only_wait";
            case StepWhy.GroundMismatch: return "ground_mismatch";
            case StepWhy.HeldTiles: return "held_tiles";
            case StepWhy.WrongWhere: return "wrong_where";
            case StepWhy.RootCovered: return "root_covered";
            default: return "";
        }
    }

    // The class of a step that could not start, by its kind
    public static string ClsOfDo(string d)
    {
        switch (d ?? "")
        {
            case "store": case "home": return "no_place";
            case "take": return "no_source";
            case "craft": case "smelt": return "cannot_craft";
            case "give": return "no_target";
            case "place": return "no_spot";
            default: return "";
        }
    }

    public static bool PlaceBoundCls(string cls) => cls == "ground_mismatch" || cls == "held_tiles" || cls == "wrong_where" || cls == "root_covered";

    // A goal that ended outside Settle (AIPlanner.NoteCleared): its end as a result of its own — no trigger, no plan going on or
    // held (Settle does not run for it), the end's sentence in full as the reason. shown: the plan step it ran (the step's words with
    // the code's mark) or the goal's words.
    public static StepResult Cleared(string outcome, EndBy by, string why, string shown, string source, float at, long unix, int[] orders, int goalRev = 0)
    {
        string o = string.IsNullOrEmpty(outcome) ? "cancelled" : outcome;
        var r = new StepResult
        {
            Path = StepPath.Cleared, Step = shown ?? "", Shown = shown ?? "", Source = source ?? "", At = at, Unix = unix,
            What = why ?? "", EndWhy = why, By = by, Orders = OrdersOf(orders), GoalRev = goalRev,
        };
        Set(r, o, OutcomeWord(o, by), null, false);
        r.Holds = false;
        return r;
    }

    // The host orders an ended goal followed (StepResult.Orders): every id of the lists given (the ones the goal was set with, the
    // ones its source followed just before the end, the ones the ending place read before it closed them), once each, the oldest first
    public static int[] OrdersOf(params int[][] lists)
    {
        var all = new SortedSet<int>();
        if (lists != null) foreach (var l in lists) if (l != null) foreach (int id in l) all.Add(id);
        var r = new int[all.Count]; all.CopyTo(r);
        return r;
    }

    // An Orphaned result (a plan step's goal cleared outside the plan) of the end that was cleared (its Cleared result): it is made as
    // before (its path, reason, word, trigger, hold) and takes only what the report shows of that end — the step's words, who ended it,
    // the orders it carried — so one end is shown once.
    public static void TakeCleared(StepResult orphaned, StepResult cleared)
    {
        if (orphaned == null || cleared == null) return;
        orphaned.Shown = cleared.Shown; orphaned.By = cleared.By; orphaned.Orders = cleared.Orders; orphaned.Ended = cleared.Ended ?? orphaned.Ended;
        orphaned.GoalRev = cleared.GoalRev;
    }

    // The result words of every report field (the bridge's OUT_KO is the same table: memrender.mjs). cancelled by who ended it.
    public static string OutcomeWord(string outcome, EndBy by)
    {
        switch (outcome ?? "")
        {
            case "completed": return "완료";
            case "blocked": return "막힘";
            case "exhausted": return "탐험할 곳 없음";
            case "replaced": return "다른 목표로 바뀜";
            case "system": return "실행 장애";
            case "unknown": return "결과 모름";
            case "empty": return "빈손 꺼내기(완료 아님)";
            case "cancelled": return by == EndBy.Host ? "호스트가 취소" : by == EndBy.Hold ? "내려놓음(hold)" : "코드가 바꿈";
            default: return outcome ?? "";
        }
    }

    public static string DefaultEndWhy(StepResult r)
    {
        switch (r.Path)
        {
            case StepPath.Finished: return ExpRun.ProgramCompletedWhy;
            case StepPath.UpperStop: return ExpRun.UpperStopWhy;
            case StepPath.AreaEnd: return r.Outcome == "completed" ? ExpRun.ProgramCompletedWhy : $"밭 범위 막힘(된 칸 {r.DoneN}/{r.DoneM})";
            default: return r.What ?? "";
        }
    }

    public static string HandlingWord(StepHandling handling)
    {
        switch (handling)
        {
            case StepHandling.SoftSkipped: return "건너뜀";
            case StepHandling.EmptyPassed: return "빈손 넘김";
            case StepHandling.K1PutBack: return "제자리로 되돌림";
            case StepHandling.RetriedOtherChest: return "다른 상자로 다시";
            default: return "";
        }
    }

    // "막힘(된 칸 0/9)"
    public static string Head(StepResult r) => r == null ? "" : r.Word + (r.DoneM >= 0 ? $"(된 칸 {r.DoneN}/{r.DoneM})" : "");

    // Shared formatter for WhyEnded, WhyEndedIn, and WhyEndedPointer.
    // When answerClause is non-empty, ptrPre + answerClause + ptrPost equals the exact rendered string.
    private static string FormatWhyEnded(StepResult r, long unixNow, string answerClause, out string ptrPre, out string ptrPost)
    {
        ptrPre = "";
        ptrPost = "";
        if (r == null) return "";
        var head = new StringBuilder(Head(r));
        string handling = HandlingWord(r.Handling);
        if (!string.IsNullOrEmpty(handling)) head.Append(" · ").Append(handling);
        if (r.AcceptedBy > 0) head.Append($" · 받아들임(보고 #{r.AcceptedBy})");
        string when = AIClockWords.Rel(r.Unix, unixNow);
        if (when != "") head.Append(" · ").Append(when);

        string what = r.What ?? "";
        string again = r.Nth < 2 && !string.IsNullOrEmpty(r.AgainWords) ? r.AgainWords : "";
        var tail = new List<string>();
        if (again != "") tail.Add(again);
        if (!string.IsNullOrEmpty(r.Where)) tail.Add(r.Where);
        if (!string.IsNullOrEmpty(r.Change)) tail.Add(r.Change);
        if (!string.IsNullOrEmpty(r.Basis)) tail.Add("근거: " + r.Basis);

        if (string.IsNullOrEmpty(answerClause))
        {
            var parts = new List<string>();
            if (what != "") parts.Add(what);
            parts.AddRange(tail);
            if (parts.Count > 0) head.Append(" — ").Append(string.Join(" · ", parts));
            return head.ToString();
        }

        head.Append(" — ");
        if (what != "") head.Append(what).Append(" · ");
        ptrPre = head.ToString();
        ptrPost = tail.Count > 0 ? " · " + string.Join(" · ", tail) : "";
        return ptrPre + answerClause + ptrPost;
    }

    // why_ended: "{Word}{(된 칸 n/m)}{ · Handling}{ · 받아들임(보고 #k)} · {때} — {What}{ · Where}{ · Change}{ · 근거: Basis}" (empty parts left out)
    public static string WhyEnded(StepResult r, long unixNow)
        => FormatWhyEnded(r, unixNow, "", out _, out _);

    // why_ended as a report shows it: an end an answer made has its reason after the end's own words — "까닭은 last_decision(보고 #k 답)"
    // when lastDecisionReport (the report's last_decision) is that answer's report, else that answer's why
    public static string WhyEndedIn(StepResult r, long unixNow, int lastDecisionReport)
    {
        if (r == null || r.Answer <= 0) return WhyEnded(r, unixNow);
        string answer = r.Answer == lastDecisionReport
            ? AnswerPointer(r.Answer)
            : !string.IsNullOrEmpty(r.AnswerWhy) ? $"네 지난 답(보고 #{r.Answer})의 까닭: {r.AnswerWhy}" : "";
        return FormatWhyEnded(r, unixNow, answer, out _, out _);
    }

    // the words that point to an answer's why where last_decision carries it (why_ended, plan.stopped.why, the events' order line)
    public static string AnswerPointer(int report) => $"까닭은 last_decision(보고 #{report} 답)";

    // Splits the rendered WhyEndedIn string around AnswerPointer when the pointer is actually emitted; returns 0 otherwise.
    public static int WhyEndedPointer(StepResult r, long unixNow, int lastDecisionReport, out string ptrPre, out string ptrPost)
    {
        ptrPre = "";
        ptrPost = "";
        if (r == null || r.Answer <= 0 || r.Answer != lastDecisionReport) return 0;
        FormatWhyEnded(r, unixNow, AnswerPointer(r.Answer), out ptrPre, out ptrPost);
        return r.Answer;
    }

    // events: "계획 2/7단계 막힘: {단계} (된 칸 0/9)" / "목표 완료: {목표}"; detailed (a result pushed out before its report went):
    // the reason or the completion basis after " — "
    public static string EventLine(StepResult r, bool detailed)
    {
        if (r == null) return "";
        string handling = HandlingWord(r.Handling);
        string word = r.Word + (string.IsNullOrEmpty(handling) ? "" : " · " + handling);
        string head = r.InPlan && r.PlanOf > 0 ? $"계획 {r.PlanAt}/{r.PlanOf}단계 {word}: {r.Shown}" : $"목표 {word}: {r.Shown}";
        if (r.DoneM >= 0) head += $" (된 칸 {r.DoneN}/{r.DoneM})";
        if (!detailed) return head;
        string more = !string.IsNullOrEmpty(r.What) ? r.What : !string.IsNullOrEmpty(r.Where) ? r.Where : r.Basis;
        return string.IsNullOrEmpty(more) ? head : head + " — " + more;
    }

    // plan.stopped.why of a held plan: "붙잡힘 — 막힘(된 칸 0/9), 까닭은 why_ended · 같은 단계 2번째 막힘". When why_ended
    // shows another result now, the held result in the why_ended form.
    public static string StoppedWhy(StepResult r, bool pointsToWhyEnded, long unixNow = 0)
    {
        if (r == null) return "붙잡힘";
        string body = pointsToWhyEnded ? Head(r) + ", 까닭은 why_ended" : WhyEnded(r, unixNow);
        return HeldHead + body + (r.Path != StepPath.Unconfirmed && r.Nth >= 2 ? $" · 같은 단계 {r.Nth}번째 막힘" : "");
    }

    // plan.stopped.why of a plan the answer or the host let go while it was held: "버림(hold) — 막힘(된 칸 0/9)"
    public static string DroppedWhy(string by, StepResult r) => DroppedHead + by + ")" + (r == null ? "" : " — " + Head(r));

    // host_order.note: "{단계} 막힘(계획 4/7단계)"
    public static string OrderNote(StepResult r)
    {
        if (r == null) return "";
        return $"{r.Shown} {r.Word}" + (r.InPlan && r.PlanOf > 0 ? $"(계획 {r.PlanAt}/{r.PlanOf}단계)" : "");
    }

    // The order a result is applied in. inPlan: a step of the plan; lastStep: no step after it; codeHandled: a block the code
    // handles (a step done first put back, a route tried with another chest, a soft step passed over); k3Asks: the K3 rule
    // looks at this block (a craft step short of materials); k3Side: the K3 raw gather that ran while the plan was held ended.
    public static List<SettleStep> SettleSteps(StepResult r, bool inPlan, bool lastStep, bool codeHandled, bool k3Asks, bool k3Side = false)
    {
        var s = new List<SettleStep>();
        if (k3Side) { s.Add(SettleStep.K3SideEnd); s.Add(SettleStep.EventLine); s.Add(SettleStep.IdleStart); return s; }
        s.Add(SettleStep.RecordLast);
        if (r == null) return s;
        if (!inPlan) { s.Add(SettleStep.OrderNote); s.Add(SettleStep.EventLine); s.Add(SettleStep.IdleStart); s.Add(SettleStep.Report); return s; }
        if (r.Holds)
        {
            if (codeHandled) { s.Add(SettleStep.CodeHandled); return s; }
            if (k3Asks) s.Add(SettleStep.K3Decide);
            s.Add(SettleStep.Hold); s.Add(SettleStep.TidyHeld); s.Add(SettleStep.OrderNote); s.Add(SettleStep.EventLine);
            s.Add(SettleStep.Report); s.Add(SettleStep.IdleOrK3Side);
            return s;
        }
        if (!lastStep) { s.Add(SettleStep.EventLine); s.Add(SettleStep.Advance); return s; }
        s.Add(SettleStep.PlanEnd); s.Add(SettleStep.OrderNote); s.Add(SettleStep.EventLine); s.Add(SettleStep.IdleStart); s.Add(SettleStep.Report);
        return s;
    }
}

// A count-less range farm step found done (AIFarm AreaJudge): its done tiles n and the range's tiles not done — empty plots whose
// ground does not fit the seed, then tiles held out after a failure (a tile in both counts once, as ground). Tiles outside the
// range are not counted. m = n + not done.
public sealed class AIAreaVerdict
{
    public int DoneN;
    public List<(int x, int y, string ground)> Ground = new List<(int x, int y, string ground)>();
    public List<(int x, int y)> Held = new List<(int x, int y)>();
    public List<(int x, int y)> Root = new List<(int x, int y)>();
    public int NotDone => Ground.Count + Held.Count + Root.Count;
    public int DoneM => DoneN + NotDone;

    public static AIAreaVerdict Of(int doneN, IEnumerable<(int x, int y, string ground)> ground, IEnumerable<(int x, int y)> held, Func<int, int, bool> inArea, IEnumerable<(int x, int y)> root = null)
    {
        var v = new AIAreaVerdict { DoneN = Math.Max(0, doneN) };
        var seen = new HashSet<(int, int)>();
        if (ground != null) foreach (var t in ground) if ((inArea == null || inArea(t.x, t.y)) && seen.Add((t.x, t.y))) v.Ground.Add(t);
        if (held != null) foreach (var t in held) if ((inArea == null || inArea(t.x, t.y)) && seen.Add((t.x, t.y))) v.Held.Add(t);
        if (root != null) foreach (var t in root) if ((inArea == null || inArea(t.x, t.y)) && seen.Add((t.x, t.y))) v.Root.Add(t);
        return v;
    }

    // Compare the observed coordinates first. Which tiles count as not done can change while their ground stays the same.
    public static (string tiles, string layers) GroundSign(IEnumerable<(int x, int y, string ground)> range)
    {
        if (range == null) return default;
        var ordered = new List<(int x, int y, string ground)>(range);
        if (ordered.Count == 0) return default;
        ordered.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        var tiles = new StringBuilder();
        var layers = new StringBuilder();
        foreach (var t in ordered)
        {
            tiles.Append(t.x).Append(',').Append(t.y).Append(';');
            layers.Append(t.ground).Append(';');
        }
        return (tiles.ToString(), layers.ToString());
    }
    public static (string tiles, string layers) Sign(StepResult r) => r == null ? default : r.AreaGround;
}
