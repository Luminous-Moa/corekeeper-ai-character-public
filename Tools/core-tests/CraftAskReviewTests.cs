// K1R (제작 Celeris K1 독립 검수 review-1.md 반영, 2026-11-13): the findings caught by behaviour — Core parts run with made-up
// plans, takes and answers (not the source words).
using System;
using System.Collections.Generic;

public static class CraftAskReviewTests
{
    static PlanStep Take(string where = "station:Furnace@0,0") => new PlanStep("smelt", "CopperBar", 12, where, mode: "take");

    // B1: the take's progress held while a step is done first, given back to the same take only
    public static void RunB1()
    {
        var c = new K1TakeCarry();
        var h = new K1TakeHeld { Key = "take|CopperBar|station:Furnace@0,0", PutUnits = 0, Received = 4 };
        h.OwedBatches.Add(new OwedBatchSnap("CopperBar", 2, new[] { new OwedPartSnap("Claude", 2, false, false) }));
        h.Cleared.Add(("TinBar", 1)); h.OwedItems.Add(("CopperBar", 2));
        Program.Check(c.Hold(h) && c.Holding, "K1R B1: a take with 4 of 12 taken is held when a later step goes first");
        int put = 9, rec = 0; var owed = new List<OwedBatchSnap>(); var cleared = new List<(string item, int n)> { ("x", 9) }; var owedItems = new List<(string item, int n)>();
        var back = c.Take("take|CopperBar|station:Furnace@0,0");
        back?.CopyTo(ref put, ref rec, cleared, owed, owedItems);
        Program.Check(back != null && rec == 4 && put == 0 && AISmeltRules.FormatOwedBatches(owed) == "CopperBar 2(Claude 2)" && cleared.Count == 1 && cleared[0].item == "TinBar" && owedItems.Count == 1 && !c.Holding,
            "K1R B1: the same take set again gets took 4, what it took out first and what it made owed back (not 0)");
        c.Hold(h);
        Program.Check(c.Take("put|CopperBar|station:Furnace@0,0") == null && c.Take("take|CopperBar|station:Furnace@0,0") == null, "K1R B1: another smelt goal set first drops the hold (never given to a later take)");
        c.Hold(h); c.Drop(); Program.Check(c.Take(h.Key) == null, "K1R B1: a set / stop / clear of the plan drops it");
        Program.Check(!c.Hold(new K1TakeHeld { Key = "k" }) && !c.Hold(new K1TakeHeld { Key = "", Received = 3 }), "K1R B1: nothing to hold without progress or key");
    }
    // B2: a take step that names no station — the station the take works is kept and used
    public static void RunB2()
    {
        var q = new AIPlanQueue();
        PlanStep put = new PlanStep("smelt", "CopperBar", 12, null, mode: "put"), take = Take(null), x = new PlanStep("craft", "WoodSword", 1);
        q.Set("llm:t#1", new List<PlanStep> { put, take, x }); q.Advance();
        q.MoveToCurrent(x, "station:Furnace@1,2|CopperBar|5", "K", 1f, 60f, "station:Furnace@1,2", "CopperBar");
        Program.Check(q.FirstTakeStation == "station:Furnace@1,2" && q.Interleave.TakeOutput == "CopperBar", "K1R B2: no where in the take step — the station the take works is the one a step is done first for (no smelt_ready for it)");
        q.Advance(); var e = q.TakeEnded();
        Program.Check(q.FirstTakeStation == null && e.TakeStation == "station:Furnace@1,2", "K1R B2: back at the take nothing is held; the note reads the station found");
        var f = K1Rule.Base(take, "station:Furnace@1,2", "CopperBar", 61.6f, 0);
        f.Later = new List<K1Row>(); f.Bag = new List<KeyValuePair<string, int>>(); f.StepNow = "2/3";
        string text = K1Text.Render(f);
        Program.Check(f.Station == "station:Furnace@1,2" && text.Contains("가공: station:Furnace@1,2에서 CopperBar") && !text.Contains("가공: 에서") && f.Left == 62 && f.TakeWantN == 12
            && f.Trigger == "꺼내기 단계에서 가공이 덜 끝나 시설 곁에서 기다리기 시작했다(남은 약 62초).",
            "K1R B2: the words name the station found (never '가공: 에서'), left 61.6 → 62 s, the take's count");
        var g = K1Rule.Base(Take(), null, "CopperBar", 40f, 1);
        Program.Check(g.Station == "station:Furnace@0,0" && g.Trigger.StartsWith("꺼내기 단계에서 남은 가공 시간이 약 40초다", StringComparison.Ordinal), "K1R B2: no station found → the step's where; a later round says the again-sentence");
    }
    // G1 · G2: the candidate and key steady while an enemy comes and goes; no code step; a refused step is passed over
    public static void RunG12()
    {
        var q = new AIPlanQueue();
        PlanStep take = Take(), a = new PlanStep("craft", "CopperHelm", 1), b = new PlanStep("farm", null, 3), c = new PlanStep("craft", "Torch", 1);
        q.Set("llm:t#1", new List<PlanStep> { take, a, b, c });
        var dep = new PlanStep("craft", "WoodSword", 1); q.InsertBefore(1, new List<PlanStep> { dep }, AIPlanCode.Prep);   // a code step right after the take
        K1Row R(PlanStep s, double? rt) => new K1Row { Step = s.Text, Kind = s.Do, CanNow = true, RoundTrip = rt, Dist = rt, Ref = s };
        K1Facts F(int enemies) => new K1Facts { Left = 90, Output = "CopperBar", Enemies = enemies, Hp = 100, HpMax = 100, Later = new List<K1Row> { R(dep, 1), R(a, 2), R(b, null), R(c, 1) } };
        var st = new K1State(); st.Reset("T");
        Func<PlanStep, bool> order = x => x != a;   // a would take what a step before it needs
        int notes = 0, closed = 0, asks = 0; var keys = new HashSet<string>(); var cands = new HashSet<string>();
        for (int i = 0; i < 30; i++)
        {
            var f = F(i % 2);   // the enemy comes and goes every tick
            var cand = K1Flow.Candidate(f, q, take, st, order);
            K1Rule.Target(f, cand);
            var sc = K1Rule.Screen(f, cand);
            string key = K1Rule.Key("T", st.Round, cand, f.TargetNo);
            keys.Add(key); cands.Add(cand?.Step);
            K1Flow.Next(st, "T", sc, key, 0, i * 2f, (y, w) => notes++, (k, w) => closed++, out _);
        }
        Program.Check(cands.Count == 1 && cands.Contains(b.Text) && keys.Count == 1, $"K1R G1: an enemy coming and going for 30 ticks — one candidate ('{b.Text}': the code step and the step failing the order check passed over), one key");
        Program.Check(notes <= 2 && closed == 0, $"K1R G1: so the record does not grow per tick — notes {notes} (a decision change at most), waits closed {closed}");
        st.Refused.Add(b);
        var f2 = F(0);
        Program.Check(K1Flow.Candidate(f2, q, take, st, order) == f2.Later.Find(r => r.Ref == c), "K1R G2: a step the queue refused to move is not tried again — the next candidate");
        Program.Check(!q.MoveToCurrent(dep, "T", "K", 1f, 90f), "K1R G2: (the queue never moves a code step — so it is never a candidate)");
        st.Reset("T2"); Program.Check(st.Refused.Count == 0, "K1R G2: a new take forgets the refused steps");
    }
    // G3: the same take, round, plan, bag and tile → the rows and order checks are used again (the walks once per candidate)
    public static void RunG3()
    {
        var plan = new List<PlanStep> { Take(), new PlanStep("craft", "CopperHelm", 1), new PlanStep("farm", null, 3) };
        var bag = new Dictionary<string, int> { { "CopperBar", 6 }, { "Wood", 3 } };
        var c = new K1Cache();
        string s0 = K1Cache.Signature("T", 0, plan, 0, bag, 1, 2);
        int walks = 0; Func<PlanStep, (bool, string)> check = x => { walks++; return (x.Do != "craft", "모자람"); };
        bool first = c.Use(s0, 10f); c.Later = new List<K1Row>();
        for (int t = 1; t <= 9; t++) { c.Use(s0, 10f + 2 * t); c.Order(plan[1], check, out _); c.Order(plan[2], check, out _); }
        Program.Check(!first && c.Hits == 9 && walks == 2 && c.Later != null, $"K1R G3: 9 more ticks of the same take — rows used again, the order walks {walks} (once per candidate)");
        Program.Check(!c.Order(plan[1], check, out string why) && why == "모자람", "K1R G3: a cached order check keeps its answer and why");
        var bag2 = new Dictionary<string, int>(bag) { ["Wood"] = 1 };
        Program.Check(!c.Use(K1Cache.Signature("T", 0, plan, 0, bag2, 1, 2), 30f) && c.Later == null, "K1R G3: the bag changed → counted again");
        string s1 = K1Cache.Signature("T", 0, plan, 0, bag2, 1, 2); c.Use(s1, 30f);
        Program.Check(!c.Use(s1, 30f + K1Params.CacheSeconds), "K1R G3: older than CacheSeconds → counted again");
        Program.Check(K1Cache.Signature("T", 1, plan, 0, bag, 1, 2) != s0 && K1Cache.Signature("T", 0, plan, 0, bag, 2, 2) != s0, "K1R G3: another round or tile is another signature");
        plan[2].Count = 2; Program.Check(K1Cache.Signature("T", 0, plan, 0, bag, 1, 2) != s0, "K1R G3: a step's words changed (its count) → another signature");
    }
    // G4 · G5 · R1 · R3 (R2, the ask's reuse, went with the ask: 손 규칙 2026-11-13)
    public static void RunG45R()
    {
        // G4: a count_is=more X put back with what is left
        {
            var q = new AIPlanQueue(); PlanStep take = Take(), x = new PlanStep("gather", "Wood", 20) { CountIs = "more" }, b = new PlanStep("craft", "Torch", 1);
            q.Set("llm:t#1", new List<PlanStep> { take, x, b });
            q.MoveToCurrent(x, "T", "K", 0f, 40f);
            q.MoveBack("budget", "오래", K1Rule.MoreLeft(x.Count, 12));
            var e = q.TakeEnded();
            Program.Check(x.Count == 8 && x.Text.StartsWith("gather Wood 8", StringComparison.Ordinal) && e.CountWas == 20 && q.Rest().Contains(x),
                "K1R G4: gather Wood 20 count_is=more that got 12 goes back as 8 (its own turn does not gather 20 again)");
            Program.Check(K1Rule.MoreLeft(20, 25) == 1 && K1Rule.MoreLeft(5, 0) == 5, "K1R G4: what is left is at least 1; nothing got → the count as it was");
        }
        // G5: the budget from X's own start (a deposit before it does not count)
        {
            var it = new PlanInterleave { At = 0f, LeftAtStart = 40f };
            bool depositRunning = it.Budget(false, 200f), firstSeen = it.Budget(true, 200f), at100 = it.Budget(true, 300f), over = it.Budget(true, 300.5f);
            Program.Check(!depositRunning && !firstSeen && it.StartedAt == 200f && !at100 && over,
                "K1R G5: 200 s of a deposit before X → X is not put back on its first tick; the budget max(40,30)+60 runs from X's start");
        }
        // R1: X ended well — done at once, a stop before the next step does not put it back
        {
            var q = new AIPlanQueue(); PlanStep take = Take(), a = new PlanStep("craft", "CopperHelm", 1), x = new PlanStep("craft", "WoodSword", 1);
            q.Set("llm:t#1", new List<PlanStep> { take, a, x });
            q.MoveToCurrent(x, "T", "K", 0f, 40f);
            q.FirstDone();
            var e = q.TakeEnded();
            q.Stop("hold");
            Program.Check(e.End == "done" && q.Interleave == null && ReferenceEquals(q.StoppedAt, x) && !q.StoppedRest.Contains(x) && q.StoppedRest.Count == 2 && q.TakeEnded() == null,
                "K1R R1: X ended well, then a stop before the take starts — X stays where it ran (not put back into left, not done twice)");
            var q2 = new AIPlanQueue(); PlanStep t2 = Take(), x2 = new PlanStep("craft", "WoodSword", 1);
            q2.Set("llm:t#1", new List<PlanStep> { t2, x2 }); q2.MoveToCurrent(x2, "T", "K", 0f, 40f); q2.FirstDone(); q2.TakeEnded();
            Program.Check(ReferenceEquals(q2.Advance(), t2) && q2.TakeEnded() == null && q2.EarlyDone(t2).Count == 1, "K1R R1: then the take as before, noted once");
        }
        // R3
        Program.Check(K1Rule.WaitEnd(true) == "가공 끝" && K1Rule.WaitEnd(false) == "단계 바뀜", "K1R R3: an open wait ends as '가공 끝' only while the take is still the step");
    }
    // 공용 5-2: a step done first gets the owed deposit, once as such (its own turn again if put back). Whether the T2 tidy goes in is
    // the two facts' (사용자 결정 2026-11-13 '그럼 규칙 넓혀': the K1 line of its own is gone) — a near trip back to the take: deposit only
    public static void RunT2()
    {
        var seen = new HashSet<PlanStep>(); var seenFirst = new HashSet<PlanStep>();
        PlanStep take = Take(), x = new PlanStep("gather", "CopperOre", 5), b = new PlanStep("craft", "Torch", 1);
        var dep = new List<PlanStep> { new PlanStep("store", "Wood", 3, "chest:1,1") }; var tidy = new List<PlanStep> { new PlanStep("store", "Stone", 0, "chest:2,2") };
        double ore = 40;   // the nearest known CopperOre (tiles from where the member stands)
        // what ShareBeforeStep does with the rules' answers (AIPlanner.Share.cs): deposit at the step now, tidy right before the step
        void Before(AIPlanQueue q, PlanStep st, bool doneFirst)
        {
            if (!AIPlanShare.BeforeStep(st, q.KindOf(st), false, AIPlanShare.SeenFor(doneFirst, seen, seenFirst))) return;
            var all = q.Steps(); int at = all.IndexOf(st);
            var w = new K1LaterWorld { Bag = new Dictionary<string, int>(), MeX = 0, MeY = 0, NearestSource = item => item == "CopperOre" ? ((double, string)?)(ore, "기억한 CopperOre 광맥") : null };
            var lf = AIPlanShare.Leave(st, all.GetRange(at + 1, all.Count - at - 1), q.KindOf, 0, 0, AIShareRules.TidyRadius, s => AIPlanShare.TripGuess(s, w));
            var put = AIPlanShare.Before(true, true, lf.Short);   // x leaves the main base (gather: its ore is out there)
            if (!put.deposit) return;
            q.InsertBefore(q.Index, new List<PlanStep>(dep), AIPlanShare.Deposit);
            if (put.tidy) q.InsertBefore(q.IndexOf(st), new List<PlanStep>(tidy), AIPlanShare.Tidy);
        }
        var q1 = new AIPlanQueue(); q1.Set("llm:t#1", new List<PlanStep> { take, x, b });
        q1.MoveToCurrent(x, "T", "K", 0f, 90f);
        Before(q1, q1.Current, q1.IsFirst(q1.Current));
        var kinds = q1.Steps().ConvertAll(s => q1.KindOf(s) ?? "answer");
        Program.Check(string.Join(",", kinds) == "deposit,answer,answer,answer" && ReferenceEquals(q1.Steps()[1], x), "K1R T2: a step done first that leaves the base on a near trip (71 s) with the take after it: the owed deposit only — no T2 tidy (deposit > X > take > …)");
        Before(q1, x, true);
        Program.Check(q1.Count == 4, "K1R T2: looked at once as a step done first (no second deposit when X starts after it)");
        // X put back: in its own turn later it is looked at again as any step that leaves the base (a far trip now: deposit + tidy)
        q1.Advance(); q1.MoveBack("budget"); q1.Advance();
        Program.Check(ReferenceEquals(q1.Current, x) && !q1.IsFirst(x), "K1R T2: (X put back runs in its own turn)");
        ore = 700;
        Before(q1, x, false);
        var k2 = q1.Steps().GetRange(q1.Index, q1.Count - q1.Index).ConvertAll(s => q1.KindOf(s) ?? "answer");
        Program.Check(string.Join(",", k2) == "deposit,tidy,answer,answer", "K1R T2: in its own turn the step that leaves the base is looked at again — a long trip (401 s): the deposit and the T2 tidy");
        var q2 = new AIPlanQueue(); PlanStep x2 = new PlanStep("gather", "CopperOre", 5); q2.Set("llm:t#1", new List<PlanStep> { x2 }); seen.Clear(); ore = 40;
        Before(q2, x2, false);
        Program.Check(string.Join(",", q2.Steps().ConvertAll(s => q2.KindOf(s) ?? "answer")) == "deposit,tidy,answer" && AIPlanShare.Before(false, true, false).tidy && !AIPlanShare.Before(true, false, false).tidy,
            "K1R T2: a plan's last step (no base step after it): deposit and T2 tidy as before (the tidy only when it leaves the main base)");
    }
    // N1 (review-2): the held take progress goes back only to the same plan's take
    public static void RunN1()
    {
        var c = new K1TakeCarry();
        K1TakeHeld H() => new K1TakeHeld { Key = "take|CopperBar|station:Furnace@0,0", Source = "llm:claude#12", Received = 4 };
        c.Hold(H());
        Program.Check(c.Take("take|CopperBar|station:Furnace@0,0", "llm:claude#15") == null && !c.Holding,
            "K1R N1: the take restarted could not start, the plan stopped, the upper LLM's new plan (#15) sets the same take — it gets nothing (not took 4) and the hold is gone");
        c.Hold(H());
        var back = c.Take("take|CopperBar|station:Furnace@0,0", "llm:claude#12");
        Program.Check(back != null && back.Received == 4, "K1R N1: the same plan's take still gets its progress back");
    }
    // N2 (review-2): the same plan words set again (a new source) are other step objects — the cache does not give the old ones
    public static void RunN2()
    {
        List<PlanStep> Plan() => new List<PlanStep> { Take(), new PlanStep("craft", "CopperHelm", 1), new PlanStep("farm", null, 3) };
        var bag = new Dictionary<string, int> { { "CopperBar", 6 } };
        var p1 = Plan(); var c = new K1Cache();
        c.Use(K1Cache.Signature("T", 0, p1, 0, bag, 1, 2, "llm:claude#12"), 10f);
        c.Later = new List<K1Row> { new K1Row { Step = p1[2].Text, Kind = "farm", CanNow = true, Ref = p1[2] } };
        var p2 = Plan();   // the upper LLM set the same words again (report #13)
        bool hit = c.Use(K1Cache.Signature("T", 0, p2, 0, bag, 1, 2, "llm:claude#13"), 12f);
        var q = new AIPlanQueue(); q.Set("llm:claude#13", p2); q.Advance();
        Program.Check(!hit && c.Later == null, "K1R N2: the same plan words set again by another answer → counted again (the rows of the old plan's step objects are dropped)");
        var old = new K1Facts { Output = "CopperBar", Later = new List<K1Row> { new K1Row { Step = p1[2].Text, Kind = "farm", CanNow = true, Ref = p1[2] } } };
        Program.Check(!q.MoveToCurrent(p1[2], "T", "K", 0f, 90f), "K1R N2: (an old plan's step object would not move — the queue holds the new ones)");
        Program.Check(c.Use(K1Cache.Signature("T", 0, p2, 0, bag, 1, 2, "llm:claude#13"), 14f), "K1R N2: the same source again → used again as before");
    }

    // 손 규칙 (사용자 결정 2026-11-13): no Celeris — a later step whose time is not known gets a round trip guessed from its place
    public static void RunHand()
    {
        var w = new K1LaterWorld
        {
            Bag = new Dictionary<string, int> { { "CopperMiningPick", 1 } }, Output = "CopperBar", Station = "station:Furnace@0,0", MeX = 0, MeY = 0,
            Mines = id => id.EndsWith("MiningPick", StringComparison.Ordinal),
            NearestSource = item => item == "CopperOre" ? ((double, string)?)(20.0, "기억한 CopperOre 광맥(보고 0초 전 기준)") : null,
            FarmAt = st => (6, 8),
        };
        var later = new List<PlanStep> { new PlanStep("farm", null, 3), new PlanStep("gather", "CopperOre", 5), new PlanStep("gather", "Wood", 5), new PlanStep("explore", null, 0) };
        var rows = K1Later.Rows(later, w);
        Program.Check(rows[0].Place == "밭 6,8" && rows[0].Dist == 10 && rows[0].RoundTrip == null && rows[0].Guess == 6, "K1R 손: farm → the nearest own plot 10 tiles, guessed round trip 2×10÷4+1 = 6 s (the known round trip stays empty)");
        Program.Check(rows[1].Dist == 20 && rows[1].Guess == 11 && rows[1].Pick == true, "K1R 손: an ore gather → the nearest known vein 20 tiles, guessed 11 s");
        Program.Check(rows[2].Dist == null && rows[2].Guess == null && rows[3].Guess == null, "K1R 손: no known source (Wood) → no guess; explore never guessed");
        var f = new K1Facts { Left = 30, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = rows };
        var c = K1Rule.Pick(f); K1Rule.Target(f, c); var sc = K1Rule.Screen(f, c);
        Program.Check(c == rows[0] && sc.Verdict == K1Verdict.Do && sc.Why.Contains("왕복 어림 6초"), $"K1R 손: 30 s left ≥ 2 × 6 → do the farm step first ({sc.Why})");
        var f2 = new K1Facts { Left = 30, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { rows[2] } };
        Program.Check(K1Rule.Screen(f2, K1Rule.Pick(f2)).Verdict == K1Verdict.Wait, "K1R 손: a candidate with no guess → wait (never asked)");
        var f3 = new K1Facts { Left = 20, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { rows[1] } };
        Program.Check(K1Rule.Screen(f3, K1Rule.Pick(f3)).Verdict == K1Verdict.Wait, "K1R 손: the 30 s floor holds before the guess");
        Program.Check(K1Guess.RoundTrip(new K1Row { Kind = "craft", CanNow = true, Dist = 5 }) == null && K1Guess.RoundTrip(new K1Row { Kind = "store", CanNow = true, RoundTrip = 4 }) == 4,
            "K1R 손: only farm / gather are guessed (a craft at an unknown station is not); a known round trip is used as it is");
        var sb = new System.Text.StringBuilder(); K1Json.Row(sb, rows[0]);
        Program.Check(sb.ToString().Contains("\"어림초\":6") && sb.ToString().Contains("\"예상초\":null"), "K1R 손: the record row keeps 예상초 empty and says 어림초");
    }

    // 검수 review-3 H1: an ore gather needs a pickaxe in the bag (설계 3-3)
    public static void RunH1()
    {
        K1LaterWorld W(bool pick) => new K1LaterWorld { Bag = pick ? new Dictionary<string, int> { { "CopperMiningPick", 1 } } : new Dictionary<string, int> { { "Wood", 2 } },
            Output = "CopperBar", MeX = 0, MeY = 0, Mines = id => id.EndsWith("MiningPick", StringComparison.Ordinal), NearestSource = item => ((double, string)?)(12.0, "기억한 TinOre 광맥(보고 0초 전 기준)") };
        var later = new List<PlanStep> { new PlanStep("gather", "TinOre", 10) };
        var none = K1Later.Rows(later, W(false)); var has = K1Later.Rows(later, W(true));
        var f = new K1Facts { Left = 40, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = none };
        Program.Check(none[0].HasPick && none[0].Pick == false && !K1Rule.Allowed(none[0], "CopperBar") && K1Rule.Pick(f) == null && K1Rule.Screen(f, null).Verdict == K1Verdict.Wait,
            "K1R H1: no pickaxe in the bag — the ore gather is no candidate (wait; it would walk to the vein and be blocked)");
        var g = new K1Facts { Left = 40, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = has };
        Program.Check(K1Rule.Allowed(has[0], "CopperBar") && K1Rule.Screen(g, K1Rule.Pick(g)).Verdict == K1Verdict.Do, "K1R H1: with a pickaxe it is (40 s ≥ 2 × 7 s)");
        Program.Check(K1Rule.Allowed(new K1Row { Kind = "gather", Item = "Wood", CanNow = true }, "CopperBar"), "K1R H1: a gather that is not of an ore says nothing of a pickaxe — allowed as before");
        var sledge = K1Later.Rows(later, new K1LaterWorld { Bag = new Dictionary<string, int> { { "SledgeHammer", 1 }, { "Wood", 2 } }, Output = "CopperBar", MeX = 0, MeY = 0,
            Mines = id => id == "SledgeHammer", NearestSource = item => ((double, string)?)(12.0, "기억한 TinOre 광맥(보고 0초 전 기준)") });
        Program.Check(sledge[0].HasPick && sledge[0].Pick == true && K1Rule.Allowed(sledge[0], "CopperBar"),
            "K1R H1: a mining tool by game data (Mines: SledgeHammer yes, Wood no) counts as the tool for an ore gather");
    }
}
