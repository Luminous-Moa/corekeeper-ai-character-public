// SHL (공용생활 5-2 T2 잠깐 나감, 사용자 결정 2026-11-13 '그럼 규칙 넓혀'): before a step that leaves the main base the T2 tidy goes in
// only on a long leave. Two facts, counted in code (AIPlanShare.Leave): the trip's guess (the K1 round trip, AIPlanShare.TripGuess)
// and the later steps done in the base. Short ⇔ a base step after it and the guess ≤ ShortLeaveSeconds (300) → the deposit only.
// The K1 / K3 lines of their own are gone; the deposit, follow / host answers and once per step object stay as they were.
// Behaviour on made-up queues as ShareBeforeStep runs them, the 14 live scenes of the Celeris test, and the wiring.
using System;
using System.Collections.Generic;
using System.IO;

public static class ShareLeaveTests
{
    static PlanStep S(string d, string item, int n = 0, string where = null, string mode = null) => new PlanStep(d, item, n, where, mode: mode);
    static readonly float R = AIShareRules.TidyRadius;

    // a K1LaterWorld as the planner builds it for the guess (ShareLeave): me at (0, 0), the nearest remembered ore given
    static K1LaterWorld W(double? ore, string oreItem = "CopperOre", Dictionary<string, int> bag = null)
        => new K1LaterWorld { Bag = bag ?? new Dictionary<string, int>(), MeX = 0, MeY = 0,
            NearestSource = item => ore.HasValue && item == oreItem ? ((double, string)?)(ore.Value, "기억한 " + oreItem + " 광맥") : null };

    // what ShareBeforeStep (AIPlanner.Share.cs) does at the main base (0, 0): the once-per-step check, the facts, the deposit at the
    // step now and the tidy right before the step. Returns the kinds from the plan's Index on ("" when nothing was looked at).
    static string Before(AIPlanQueue q, PlanStep st, K1LaterWorld w, ISet<PlanStep> seen, out AIPlanShare.LeaveFacts lf, bool host = false, bool leavesMain = true)
    {
        lf = null;
        if (!AIPlanShare.BeforeStep(st, q.KindOf(st), host, seen)) return "";
        var all = q.Steps(); int at = all.IndexOf(st);
        bool leaves = leavesMain && AIPlanShare.LeavesBase(st, 0, 0, R);
        if (leaves) lf = AIPlanShare.Leave(st, all.GetRange(at + 1, all.Count - at - 1), q.KindOf, 0, 0, R, s => AIPlanShare.TripGuess(s, w));
        var put = AIPlanShare.Before(false, leaves, lf != null && lf.Short);
        if (put.deposit) q.InsertBefore(q.Index, new List<PlanStep> { S("store", "Wood", 3, "chest:1,1") }, AIPlanShare.Deposit);
        if (put.tidy) q.InsertBefore(q.IndexOf(st), new List<PlanStep> { S("store", "Stone", 0, "chest:2,2") }, AIPlanShare.Tidy);
        return string.Join(",", q.Steps().GetRange(q.Index, q.Count - q.Index).ConvertAll(s => q.KindOf(s) ?? "answer"));
    }
    static string Plan(K1LaterWorld w, out AIPlanShare.LeaveFacts lf, params PlanStep[] steps)
    {
        var q = new AIPlanQueue(); q.Set("llm:claude#1", new List<PlanStep>(steps));
        return Before(q, q.Current, w, new HashSet<PlanStep>(), out lf);
    }

    static AIPlanShare.LeaveFacts Plan2(K1LaterWorld w) { Plan(w, out var lf, S("gather", "CopperOre", 8), S("craft", "Torch", 4)); return lf; }

    public static void Run()
    {
        // ---- the rule itself
        Program.Check(AIPlanShare.ShortLeaveSeconds == 300f && AIPlanShare.ShortLeave(21, 1) && AIPlanShare.ShortLeave(300, 3) && !AIPlanShare.ShortLeave(300.1, 1)
            && !AIPlanShare.ShortLeave(null, 2) && !AIPlanShare.ShortLeave(21, 0) && !AIPlanShare.ShortLeave(0, 0),
            "SHL rule: short ⇔ a base step after it and the trip guess ≤ 300 s (one constant); a guess not known or no base step after it → long");
        Program.Check(AIPlanShare.Before(false, true, true) == (true, false) && AIPlanShare.Before(false, true, false) == (true, true) && AIPlanShare.Before(true, false, false) == (true, false)
            && AIPlanShare.Before(true, false, true) == (true, false) && AIPlanShare.Before(false, false, false) == (false, false),
            "SHL rule: the deposit whenever it leaves a base (as before); the T2 tidy only leaving the main base on a long leave");

        // ---- base steps after it (the LeavesBase measure, r 20 around the main base)
        Program.Check(AIPlanShare.InBaseStep(S("smelt", "CopperBar", 4, "station:Furnace@2,1", "take"), 0, 0, R) && AIPlanShare.InBaseStep(S("craft", "Torch", 4), 0, 0, R)
            && AIPlanShare.InBaseStep(S("store", "CopperBar"), 0, 0, R) && AIPlanShare.InBaseStep(S("take", "Wood", 5, "chest:3,3"), 0, 0, R) && AIPlanShare.InBaseStep(S("goto", null, 0, "tile:5,5"), 0, 0, R)
            && !AIPlanShare.InBaseStep(S("craft", "CopperHelm", 1, "station:CopperAnvil@40,0"), 0, 0, R) && !AIPlanShare.InBaseStep(S("gather", "Wood", 5), 0, 0, R)
            && !AIPlanShare.InBaseStep(S("explore", null), 0, 0, R) && !AIPlanShare.InBaseStep(S("equip", "CopperHelm", 1), 0, 0, R) && !AIPlanShare.InBaseStep(S("give", "Wood", 3, "host"), 0, 0, R)
            && !AIPlanShare.InBaseStep(S("follow", null), 0, 0, R) && !AIPlanShare.InBaseStep(S("home", null), 0, 0, R) && AIPlanShare.InBaseStep(S("gather", "Wood", 5, "tile:3,4"), 0, 0, R),
            "SHL base steps: a take / craft / store / smelt / place / cook with no where, or any step whose where tile is inside; never one that leaves, nor equip / give / follow / home, nor a station outside");

        // ---- the trip guess: the K1 round trip (2 × tiles ÷ 4 + 1, + per item 0)
        var held = new Dictionary<string, int> { { "CopperOre", 10 } };
        var gTotal = S("gather", "CopperOre", 5); gTotal.CountIs = "total";
        Program.Check(AIPlanShare.TripGuess(S("gather", "CopperOre", 8), W(40)) == 101 && AIPlanShare.TripGuess(S("gather", "CopperOre", 8), W(700)) == 431
            && AIPlanShare.TripGuess(S("gather", "Wood", 5, "tile:100,0"), W(null)) == 71 && AIPlanShare.TripGuess(S("goto", null, 0, "tile:0,100"), W(null)) == 51
            && AIPlanShare.TripGuess(S("recover_grave", null, 0, "tile:60,80"), W(null)) == 51 && AIPlanShare.TripGuess(gTotal, W(40, bag: held)) == 0,
            "SHL guess: the walk as K1's round trip from where I stand (to the nearest known source / the where tile) + the items still to gather × seconds per item; a total already held: 0 s");
        Program.Check(AIPlanShare.TripGuess(S("explore", null), W(40)) == null && AIPlanShare.TripGuess(S("gather", "Wood", 5), W(40)) == null && AIPlanShare.TripGuess(S("gather", "CopperOre", 5), W(null)) == null
            && AIPlanShare.TripGuess(S("recover_grave", null), W(40)) == null && AIPlanShare.TripGuess(S("goto", null, 0, "host"), W(40)) == null
            && AIPlanShare.TripGuess(S("gather", "CopperOre", 5), new K1LaterWorld { Bag = new Dictionary<string, int>(), NearestSource = i => (10.0, "x") }) == null,
            "SHL guess 모름: explore, a gather whose source the code knows nowhere (no default walk), a grave with no where, a goto to a person, where I stand not known");
        // 개당 시간 (HEAD 결정): ore 10 s, any other 4 s, in one place; the count less what the bag holds (a total), the count (a more / bag not known)
        var wTotal = S("gather", "Wood", 8); wTotal.CountIs = "total"; var wMore = S("gather", "Wood", 8); wMore.CountIs = "more";
        var bag3 = new Dictionary<string, int> { { "Wood", 3 } };
        Program.Check(AIPlanShare.OreSecondsPerItem == 10f && AIPlanShare.OtherSecondsPerItem == 4f && AIPlanShare.SecondsPerItem("TinOre") == 10f && AIPlanShare.SecondsPerItem("Mushroom") == 4f && AIPlanShare.SecondsPerItem(null) == 4f
            && AIPlanShare.StillToGather(wTotal, W(null, bag: bag3)) == 5 && AIPlanShare.StillToGather(wMore, W(null, bag: bag3)) == 8
            && AIPlanShare.StillToGather(wTotal, new K1LaterWorld { MeX = 0, MeY = 0 }) == 8 && AIPlanShare.StillToGather(S("gather", "Wood", 0), W(null)) == 0,
            "SHL per item: ore 10 s, other 4 s (one place); still to gather = a total's count less the bag's, a more's count, the count when the bag is not known");
        Program.Check(AIPlanShare.TripGuess(wTotal, W(1.0, "Wood", bag3)) == 21.5 && AIPlanShare.TripGuess(wMore, W(1.0, "Wood", bag3)) == 33.5
            && AIPlanShare.TripGuess(S("gather", "HeartBerry", 3), W(8, "HeartBerry")) == 17,
            "SHL guess: a non-ore source the code knows (a root / plant in view) gives a guess — Wood 5 left 1 tile off 21.5 s, 8 more 33.5 s; HeartBerry 3 at 8 tiles 17 s");
        Program.Check(K1Params.GatherSecondsPerItem == 0f && K1Guess.RoundTrip(new K1Row { Kind = "gather", Dist = 40, CanNow = true, Ref = S("gather", "CopperOre", 8) }) == 21,
            "SHL per item: K1's own guess is not changed (GatherSecondsPerItem 0, a gather 40 tiles off 21 s whatever its count)");

        // ---- short → the deposit only
        string k = Plan(W(40), out var lf, S("gather", "CopperOre", 8), S("smelt", "CopperBar", 8, "station:Furnace@2,1", "put"), S("smelt", "CopperBar", 8, "station:Furnace@2,1", "take"), S("craft", "CopperHelm", 1));
        Program.Check(k == "deposit,answer,answer,answer,answer" && lf.Seconds == 101 && lf.BaseAfter == 3 && lf.Short,
            $"SHL short: a gather of 8 ore 40 tiles off (101 s) with the smelt and craft after it at the base — the deposit only, no T2 tidy ({k})");
        k = Plan(W(null), out lf, S("goto", null, 0, "tile:0,100"), S("craft", "Torch", 4));
        Program.Check(k == "deposit,answer,answer" && lf.Seconds == 51 && lf.Short, $"SHL short: a goto 100 tiles off with a craft after it — the deposit only ({k})");
        k = Plan(W(40), out lf, S("gather", "CopperOre", 8), S("gather", "TinOre", 6, "tile:200,0"), S("craft", "Torch", 4));
        Program.Check(k == "deposit,answer,answer,answer" && lf.Seconds == 262 && lf.TripSteps == 2 && lf.BaseAfter == 1,
            $"SHL short: the steps right after it that leave too are the same trip, their guesses summed (101 + 161 s) ({k})");

        // ---- long → deposit + tidy
        k = Plan(W(700), out lf, S("gather", "CopperOre", 8), S("craft", "CopperHelm", 1));
        Program.Check(k == "deposit,tidy,answer,answer" && lf.Seconds == 431 && !lf.Short, $"SHL long: the guess over 300 s (431) — deposit and T2 tidy ({k})");
        k = Plan(W(40), out lf, S("explore", null), S("store", "CopperOre", 0, "chest:1,1"));
        Program.Check(k == "deposit,tidy,answer,answer" && lf.Seconds == null && lf.BaseAfter == 1 && lf.Why.Contains("explore"), $"SHL long: explore (no end) with a base step after it ({k})");
        k = Plan(W(40), out lf, S("gather", "Wood", 8), S("craft", "WoodSword", 1));
        Program.Check(k == "deposit,tidy,answer,answer" && lf.Seconds == null && lf.BaseAfter == 1 && lf.Why.Contains("not guessed"), $"SHL long: the guess not known (Wood: no source known anywhere) ({k})");
        k = Plan(W(40), out lf, S("gather", "CopperOre", 8));
        Program.Check(k == "deposit,tidy,answer" && lf.Seconds == 101 && lf.BaseAfter == 0, $"SHL long: no base step after it (the plan's last step), however near ({k})");
        k = Plan(W(40), out lf, S("gather", "CopperOre", 8), S("equip", "CopperMiningPick", 1), S("give", "CopperOre", 4, "host"));
        Program.Check(k == "deposit,tidy,answer,answer,answer" && lf.BaseAfter == 0, $"SHL long: only steps that count nowhere after it (equip, give) ({k})");
        k = Plan(W(40), out lf, S("gather", "CopperOre", 8), S("explore", null), S("craft", "Torch", 4));
        Program.Check(k == "deposit,tidy,answer,answer,answer" && lf.Seconds == null && lf.TripSteps == 2 && lf.Why.Contains("explore after"), $"SHL long: an explore right after it makes the trip not known ({k})");
        k = Plan(W(40), out lf, S("gather", "CopperOre", 8), S("gather", "TinOre", 6, "tile:600,0"), S("craft", "Torch", 4));
        Program.Check(k == "deposit,tidy,answer,answer,answer" && lf.Seconds == 462, $"SHL long: a near gather and a far one right after it — 101 + 361 s > 300 ({k})");
        // 검수 review-1 (1): a step that counts nowhere (equip, give) does not end the trip — an explore / a gather not known behind it is still in it
        k = Plan(W(40), out lf, S("gather", "CopperOre", 8), S("equip", "CopperMiningPick", 1), S("explore", null), S("craft", "Torch", 4));
        Program.Check(k == "deposit,tidy,answer,answer,answer,answer" && lf.Seconds == null && lf.TripSteps == 2 && lf.BaseAfter == 1 && lf.Why.Contains("explore after"),
            $"SHL long (review-1): gather → equip → explore → craft — the explore behind the equip is the same trip: not known ({k})");
        k = Plan(W(40), out lf, S("gather", "CopperOre", 8), S("give", "CopperOre", 4, "host"), S("gather", "TinOre", 6), S("craft", "Torch", 4));
        Program.Check(k == "deposit,tidy,answer,answer,answer,answer" && lf.Seconds == null && lf.TripSteps == 2 && lf.BaseAfter == 1 && lf.Why.Contains("TinOre"),
            $"SHL long (review-1): gather → give host → gather TinOre (no source known) → craft — not known ({k})");
        k = Plan(W(40), out lf, S("gather", "CopperOre", 8), S("craft", "Torch", 4), S("explore", null), S("smelt", "CopperBar", 4, "station:Furnace@2,1", "take"));
        Program.Check(k == "deposit,answer,answer,answer,answer" && lf.Seconds == 101 && lf.TripSteps == 1 && lf.BaseAfter == 2,
            $"SHL short: a later trip after a base step (craft → explore) is not this trip; the base steps after both count ({k})");
        // 검수 review-1 (2): counting the facts failed → a long leave (deposit + T2 tidy), the error passed on once
        Exception seenErr = null; int calls = 0;
        bool sl = AIPlanShare.ShortOrLong(() => { calls++; throw new InvalidOperationException("probe"); }, e => seenErr = e);
        var put2 = AIPlanShare.Before(false, true, sl);
        Program.Check(!sl && calls == 1 && seenErr is InvalidOperationException && put2 == (true, true)
            && AIPlanShare.ShortOrLong(() => Plan2(W(40)), null) && !AIPlanShare.ShortOrLong(() => null, null),
            "SHL (review-1): the facts throwing → long: the deposit stays and the T2 tidy goes in, the error is logged; a short count still short");
        // the code's own deposit / tidy steps after it are not the plan's base work
        var qc = new AIPlanQueue(); var gc = S("gather", "CopperOre", 8); qc.Set("llm:claude#2", new List<PlanStep> { gc });
        qc.InsertBefore(1, new List<PlanStep> { S("store", "CopperOre", 0, "chest:1,1") }, AIPlanShare.Tidy);
        k = Before(qc, gc, W(40), new HashSet<PlanStep>(), out lf);
        Program.Check(k == "deposit,tidy,answer,tidy" && lf.BaseAfter == 0, $"SHL long: a code tidy (T1) after it is no base step of the plan ({k})");

        // ---- K1: a step done first goes by the same two facts (the take after it is a base step)
        var take = S("smelt", "CopperBar", 12, "station:Furnace@0,0", "take"); var x = S("gather", "CopperOre", 5); var b = S("craft", "Torch", 1);
        var q1 = new AIPlanQueue(); q1.Set("llm:t#1", new List<PlanStep> { take, x, b }); q1.MoveToCurrent(x, "T", "K", 0f, 90f);
        var seen = new HashSet<PlanStep>(); var seenFirst = new HashSet<PlanStep>();
        k = Before(q1, q1.Current, W(40), AIPlanShare.SeenFor(q1.IsFirst(q1.Current), seen, seenFirst), out lf);
        Program.Check(q1.IsFirst(x) && k == "deposit,answer,answer,answer" && lf.BaseAfter == 2 && lf.Seconds == 71,
            $"SHL K1: a step done first 71 s off with the take and the craft after it — short: the deposit only ({k})");
        string again = Before(q1, x, W(40), AIPlanShare.SeenFor(true, seen, seenFirst), out _);
        Program.Check(again == "" && q1.Count == 4, "SHL K1: once per step object (no second look when X starts after its deposit)");
        var take2 = S("smelt", "CopperBar", 12, "station:Furnace@0,0", "take"); var x2 = S("gather", "CopperOre", 5);
        var q2 = new AIPlanQueue(); q2.Set("llm:t#2", new List<PlanStep> { take2, x2 }); q2.MoveToCurrent(x2, "T", "K", 0f, 900f);
        k = Before(q2, q2.Current, W(700), AIPlanShare.SeenFor(true, new HashSet<PlanStep>(), new HashSet<PlanStep>()), out lf);
        Program.Check(q2.IsFirst(x2) && k == "deposit,tidy,answer,answer" && lf.BaseAfter == 1 && lf.Seconds == 401,
            $"SHL K1: a step done first on a long trip (401 s) is a long leave — deposit and T2 tidy (the K1 line of its own is gone) ({k})");

        // ---- follow and a host answer: nothing before them (as before)
        var qf = new AIPlanQueue(); var fo = S("follow", null); qf.Set("llm:claude#3", new List<PlanStep> { fo, S("craft", "Torch", 1) });
        var qh = new AIPlanQueue(); var gh = S("gather", "CopperOre", 8); qh.Set("host:said#4", new List<PlanStep> { gh });
        Program.Check(Before(qf, fo, W(40), new HashSet<PlanStep>(), out var lff) == "" && lff == null && qf.Count == 2
            && Before(qh, gh, W(700), new HashSet<PlanStep>(), out var lfh, host: true) == "" && lfh == null && qh.Count == 1,
            "SHL: follow and a plan answering the host's own words get nothing before them, and their facts are never counted");
        // outside the main base (an outpost): the deposit as before, no facts, no tidy
        var qo = new AIPlanQueue(); var go = S("gather", "CopperOre", 8); qo.Set("llm:claude#5", new List<PlanStep> { go });
        k = Before(qo, go, W(40), new HashSet<PlanStep>(), out var lfo, leavesMain: false);
        Program.Check(k == "answer" && lfo == null, $"SHL: not leaving the main base — no facts counted, no tidy ({k}; the outpost deposit is leavesHere's)");

        // ---- the SHARE-LEAVE line
        Plan(W(40), out lf, S("gather", "CopperOre", 8), S("craft", "Torch", 4));
        string l1 = lf.Line("Claude", "gather CopperOre 8", true);
        Plan(W(40), out var lf2, S("explore", null), S("craft", "Torch", 4));
        string l2 = lf2.Line("Grok", "explore", false);
        Plan(W(40), out var lf3, S("gather", "CopperOre", 8));
        lf3.Source = "CopperOre: 기억한 CopperOre 광맥 40.0칸";
        string l3 = lf3.Line("Gemini", "gather CopperOre 8", false);
        Program.Check(l1 == "SHARE-LEAVE Claude: 'gather CopperOre 8' (done first) trip=101s base_after=1 → short (≤300s, a base step after): deposit only, no T2 tidy"
            && l2 == "SHARE-LEAVE Grok: 'explore' trip=? (explore: no end) base_after=1 → long (trip not known): deposit + T2 tidy"
            && l3 == "SHARE-LEAVE Gemini: 'gather CopperOre 8' trip=101s [source CopperOre: 기억한 CopperOre 광맥 40.0칸] base_after=0 → long (no base step after): deposit + T2 tidy",
            $"SHL line: the guess seconds, the base steps after it and short / long on one line\n  {l1}\n  {l2}\n  {l3}");

        RunLive();
        RunWiring();
    }

    // ---- the 14 live scenes of the Celeris test (2026-11-13 공용-잠깐나감-celeris-시험 yn/common/scenes.json, set real; both labellers
    // agreed on each). The trip guess is the scene's own (its 어림 칸: the walk not known in the log → 40 s, plus seconds per item);
    // the base steps after it are counted here by InBaseStep from the scene's later step words. So this is the decision on the
    // scene's facts, not the game's own guess (that one for R-01 ~ R-05 below, from what the log shows).
    static readonly (string id, int bx, int by, string step, double est, string[] later, string ex, bool shortLabel)[] Live =
    {
        ("R-01", -81, 32, "gather Wood 8 count_is=total", 72, new[] { "smelt CopperBar station:Furnace@-83,29 mode=take", "craft CopperMiningPick 2 station:CopperWorkbench@-84,36 count_is=more" }, null, true),
        ("R-02", -81, 32, "gather Wood 5 count_is=total", 60, new[] { "craft WoodSword 1 station:CopperWorkbench@-84,36" }, null, true),
        ("R-03", -80, 33, "gather Wood 8 count_is=total", 72, new[] { "smelt CopperBar 4 station:Furnace@-83,29 mode=take", "craft CopperMiningPick 2 station:CopperWorkbench@-84,36 count_is=more" }, null, true),
        ("R-04", -80, 33, "gather Wood 4 count_is=total", 56, new[] { "craft CopperMiningPick 1 station:CopperWorkbench@-84,36" }, null, true),
        ("R-05", -80, 33, "gather Mushroom 6 count_is=total", 64, new[] { "smelt CopperBar 6 station:Furnace@-83,29 mode=take", "craft CopperSword 1 station:CopperAnvil@-75,36", "store CopperBar" }, null, true),
        ("R-06", -80, 33, "gather Wood 20 count_is=total", 120, new string[0], null, false),
        ("R-07", -80, 33, "gather CopperOre 14 count_is=total", 180, new[] { "smelt CopperBar 14 station:Furnace@-83,29 mode=put", "smelt CopperBar 14 station:Furnace@-83,29 mode=take", "craft CopperHelm 1 station:CopperAnvil@-75,36", "craft CopperBreastArmor 1 station:CopperAnvil@-75,36" }, null, true),
        ("R-08", -80, 33, "gather CopperOre 8 count_is=more", 120, new[] { "smelt CopperBar 8 station:Furnace@-83,29 mode=put", "smelt CopperBar 8 station:Furnace@-83,29 mode=take", "craft CopperBreastArmor 1 station:CopperAnvil@-75,36" }, null, true),
        ("R-09", -80, 33, "gather CopperOre 4 count_is=total", 80, new[] { "smelt CopperBar 4 station:Furnace@-83,29 mode=put", "smelt CopperBar 4 station:Furnace@-83,29 mode=take", "craft CopperBreastArmor 1 station:CopperAnvil@-75,36" }, null, true),
        ("R-10", -80, 33, "gather HeartBerry 3 count_is=total", 52, new string[0], null, false),
        ("R-11", -80, 33, "gather CopperOre 8 count_is=more", 120, new string[0], null, false),
        ("R-12", -80, 33, "gather CopperOre 12 count_is=more", 160, new[] { "smelt CopperBar 12 station:Furnace@-83,29 mode=put", "smelt CopperBar 12 station:Furnace@-83,29 mode=take", "store CopperBar chest:-80,37" }, null, true),
        ("R-13", -80, 33, "gather CopperOre 10 count_is=total", 140, new string[0], null, false),
        ("R-14", -80, 33, "gather CopperOre 3 count_is=more", 70, new[] { "smelt CopperBar station:Furnace@-83,29 mode=take" }, "K1", true),
    };
    // the plan step words as the log writes them: do item [count] [where] [mode=…] [count_is=…]
    static PlanStep Parse(string text)
    {
        var t = text.Split(' '); string item = null, where = null, mode = null, countIs = null; int n = 0;
        for (int i = 1; i < t.Length; i++)
        {
            string w = t[i];
            if (w.StartsWith("station:") || w.StartsWith("chest:") || w.StartsWith("tile:")) where = w;
            else if (w.StartsWith("mode=")) mode = w.Substring(5);
            else if (w.StartsWith("count_is=")) countIs = w.Substring(9);
            else if (int.TryParse(w, out int c)) n = c;
            else if (item == null) item = w;
        }
        var s = new PlanStep(t[0], item, n, where, mode: mode); s.CountIs = countIs; return s;
    }
    static void RunLive()
    {
        int right = 0; var rows = new List<string>();
        foreach (var sc in Live)
        {
            var st = Parse(sc.step); var later = new List<PlanStep>(); foreach (var l in sc.later) later.Add(Parse(l));
            Program.Check(st.Text == sc.step && later.TrueForAll(p => Array.IndexOf(sc.later, p.Text) >= 0), $"SHL live {sc.id}: the step words read back as the log wrote them");
            bool leaves = AIPlanShare.LeavesBase(st, sc.bx, sc.by, R);
            var f = AIPlanShare.Leave(st, later, null, sc.bx, sc.by, R, s => ReferenceEquals(s, st) ? sc.est : (double?)null);
            bool ok = leaves && f.Short == sc.shortLabel; if (ok) right++;
            rows.Add($"{sc.id} {(sc.ex ?? "-")} est={sc.est} base_after={f.BaseAfter} → {(f.Short ? "잠깐" : "오래")} (정답 {(sc.shortLabel ? "잠깐" : "아님")}){(ok ? "" : " ✗")}");
        }
        Console.WriteLine("  SHL live 14:\n    " + string.Join("\n    ", rows));
        Program.Check(right == 14, $"SHL live: the 14 live scenes of the Celeris test decided by the two facts as both labellers said — {right}/14");

        // R-01 ~ R-05 with the game code's own guess, from what the log shows at the step's start (HEAD 결정: a non-ore source the code
        // knows): the gather's first decision named the nearest visible Wood target (R6a-보이는대상 'N칸 직선 거리', big roots), R-04 none
        // ('캘 대상이 없어' → dig: no source in view → 모름), R-05 held 14 Mushroom of a total 6 (GOAL set 'have=14'). Bag Wood 0 (have=0).
        var game = new (string id, double? srcTiles, int have)[] { ("R-01", 3.4, 0), ("R-02", 0.9, 0), ("R-03", 4.0, 0), ("R-04", null, 0), ("R-05", null, 14) };
        var grows = new List<string>(); int gshort = 0;
        foreach (var g in game)
        {
            var sc = Array.Find(Live, l => l.id == g.id);
            var st = Parse(sc.step); var later = new List<PlanStep>(); foreach (var l in sc.later) later.Add(Parse(l));
            var w = new K1LaterWorld { Bag = new Dictionary<string, int> { { st.Item, g.have } }, MeX = 0, MeY = 0,
                NearestSource = item => g.srcTiles.HasValue ? ((double, string)?)(g.srcTiles.Value, "보이는 큰 뿌리") : null };
            var f = AIPlanShare.Leave(st, later, null, sc.bx, sc.by, R, s => AIPlanShare.TripGuess(s, w));
            if (f.Short) gshort++;
            grows.Add($"{g.id} source={(g.srcTiles.HasValue ? g.srcTiles.Value + "칸" : "-")} have={g.have} trip={(f.Seconds.HasValue ? K1Fmt.Num(f.Seconds.Value) + "s" : "?")} base_after={f.BaseAfter} → {(f.Short ? "잠깐" : "오래")}");
        }
        Console.WriteLine("  SHL live R-01~05 (game guess):\n    " + string.Join("\n    ", grows));
        Program.Check(gshort == 4 && grows[3].EndsWith("오래"),
            $"SHL live: with the game's own guess R-01 · R-02 · R-03 (a big root in view) and R-05 (held already) are short; R-04 (no Wood source in view) stays long — {gshort}/5");
    }

    // ---- the wiring (source words)
    static void RunWiring()
    {
        string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
        string ps = Src("AIPlanner.Share.cs"), ca = Src("AIPlanner.CraftAsk.cs"), sh = Src("Core/AIPlanShare.cs");
        int a = ps.IndexOf("private static PlanStep ShareBeforeStep("), z = ps.IndexOf("// R3 2a (Apply, right after Set");
        string body = a >= 0 && z > a ? ps.Substring(a, z - a) : "";
        Program.Check(body.Contains("bool shortLeave = leavesMain && AIPlanShare.ShortOrLong(() => ShareLeave(server, player, st, me, mx, my, doneFirst),") && body.Contains("if (item.EndsWith(\"Ore\", StringComparison.Ordinal)) return K1NearestSource(me, item);") && body.Contains("if (view[0] == null) view[0] = ShareSourcesInView(server, player, me);") && body.Split(new[] { "AIFoodSource.Visible(" }, StringSplitOptions.None).Length == 2 && body.Contains("var put = AIPlanShare.Before(leavesHere, leavesMain, shortLeave);")
            && body.Contains("AIPlanShare.SeenFor(doneFirst, S._shareBefore, S._shareBeforeFirst)") && body.Contains("var tidy = put.tidy ? AIShare.TidySteps(rest, \"T2\") : null;")
            && body.Contains("var f = AIPlanShare.Leave(st, after, S.Plan.KindOf, bx, by, AIShareRules.TidyRadius, x => AIPlanShare.TripGuess(x, w));")
            && body.Contains("AIPlayerSpikeMod.Log(f.Line(AIAgent.Cur.Name, st.Text, doneFirst));") && body.Contains("var r = ShareSource(server, player, me, item, view);") && body.Contains("AIFoodSource.Visible(server, player, me, 32)") && body.Contains("foreach (var g in AIDrops.Likely((int)ob.id)) Near(g, ob.dist,")
            && body.Contains("e => AIPlayerSpikeMod.LogError($\"planner: the share leave facts of '{st.Text}' failed — a long leave (deposit + T2 tidy)\", e));")
            && ca.Contains("NearestSource = item => K1NearestSource(me, item),"),
            "SHL wiring: ShareBeforeStep counts the two facts only when it leaves the main base, logs one SHARE-LEAVE line, and the tidy follows them; the guess uses the remembered ores (K1NearestSource) and the sources in view");
        Program.Check(body.Length > 0 && !body.Contains("AIYesNo") && !body.Contains("Celeris") && !body.Contains("AIBridge") && !body.Contains("Report(")
            && !sh.Contains("leavesMain && !doneFirst") && sh.Contains("public const float ShortLeaveSeconds = 300f;") && sh.Split(new[] { "300" }, StringSplitOptions.None).Length == 2,
            "SHL wiring: no outside judgment (no yes/no, no bridge, no report) in the decision; the K1 line of its own is gone; 300 is in one place");
        Program.Check(PlannerStartScene.Run("next", "chest", first: true) == "advance share-first defer-store chest-store"
            && PlannerStartScene.Run("moved", "chest", first: true) == "share-first defer-store chest-store",
            "SHL wiring: StartNextStep and the K1 moved step still pass whether the step is done first (the once-per-step set only)");
    }
}
