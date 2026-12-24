// FIRSTREPAIR: 수리대 챙기기 (2026-11-20, 설계 work/2026-11/2026-11-20-수리대-설계.md 5.2, 검수 -설계-검수.md 6절): Core/AIFirstRepairRules.cs —
// the conditions ①~⑥, the lock (a)(b)(c) and its releases, the form order (Fb > Fc > F), the place-fail rest (blocked · exhausted only:
// 하-A, the outcome table), the first's record and notice (a base's reach, a person's moved: 중-4), the note (하-6), the words' bytes (재생
// 시뮬 6-1), the world change (하-2); the ledger's firsts (PLACEDOBJ part: read / write / kept / old files / rows → first), the design's
// ToPlace (S2: the name slot, Unplaced, N2 asked again 0/1 — 하-7), the slot order near a workbench / anvil (S1: other items as before);
// firstrepair.off: no field, the ledger's bytes, the design input's bytes; the wiring read from the sources (중-A: a place goal's end reaches
// the fail count through AIGoals.ClearGoal, not RecordEnded).
using System;
using System.Collections.Generic;
using System.Linq;

public static class FirstRepairTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "FIRSTREPAIR " + what);
    const string S = AIFirstRepairRules.Item;

    static List<FirstRepairMat> Mats(int woodBag, int woodShared, int barBag, int barShared) => new List<FirstRepairMat>
    {
        new FirstRepairMat { Item = "Wood", Need = 5, Bag = woodBag, Shared = woodShared },
        new FirstRepairMat { Item = "CopperBar", Need = 5, Bag = barBag, Shared = barShared },
    };
    // a member that should get F: the ledger known with no first, no host work, plan_done, near the main base, materials there
    static FirstRepairFacts Ready() => new FirstRepairFacts { LedgerKnown = true, Trigger = "plan_done", BaseSet = true, Near = true, Mats = Mats(0, 30, 0, 20) };
    static FirstRepairFacts With(Action<FirstRepairFacts> a) { var f = Ready(); a(f); return f; }
    static char Form(FirstRepairFacts f) => AIFirstRepairRules.Decide(f).Form;

    public static void Run()
    {
        Conditions();
        Locks();
        Forms();
        Fails();
        FirstRecord();
        Note();
        Words();
        Ledger();
        Design();
        Off();
        Wiring();
    }

    // ①~⑥
    static void Conditions()
    {
        Check(Form(Ready()) == 'F', "the ready member gets F (first_repair_station)");
        // ①
        Check(Form(With(f => f.LedgerKnown = false)) == '\0' && AIFirstRepairRules.Decide(With(f => f.LedgerKnown = false)).Why.StartsWith("장부 모름"), "① the ledger not known (not read / broken): nothing (no field, no note)");
        Check(Form(With(f => f.EverPlaced = true)) != 'F' && Form(With(f => { f.EverPlaced = true; f.BoardStationInBase = true; })) == '\0', "① placed once: no first field (the note only while none stands in a base's reach)");
        // ② bag + shared, bars only
        Check(Form(With(f => f.Mats = Mats(5, 0, 5, 0))) == 'F' && Form(With(f => f.Mats = Mats(0, 5, 0, 5))) == 'F' && Form(With(f => f.Mats = Mats(0, 5, 2, 3))) == 'F',
            "② 5 each: bag only, shared only, mixed (CopperBar bag 2 + shared 3: E2) → F");
        Check(Form(With(f => f.Mats = Mats(4, 0, 5, 0))) == '\0' && Form(With(f => f.Mats = Mats(5, 0, 2, 2))) == '\0' && Form(With(f => f.Mats = Mats(30, 0, 0, 0))) == '\0',
            "② 4 Wood, 4 CopperBar (another's share left out of shared), no bars at all (ore only: ore is not counted) → no field");
        Check(!AIFirstRepairRules.MatsReady(null) && !AIFirstRepairRules.MatsReady(new List<FirstRepairMat>()), "② no recipe: not ready");
        // ③
        Check(AIFirstRepairRules.HostBusy(new[] { "받음" }, false) && AIFirstRepairRules.HostBusy(new[] { "끝남", "따름" }, false) && AIFirstRepairRules.HostBusy(new string[0], true),
            "③ a 받음 or 따름 order, or the host's goal → busy");
        Check(!AIFirstRepairRules.HostBusy(new[] { "미룸" }, false) && !AIFirstRepairRules.HostBusy(new[] { "막힘" }, false) && !AIFirstRepairRules.HostBusy(new[] { "멈춤", "끝남", "포기", "답함", "밀려남" }, false) && !AIFirstRepairRules.HostBusy(null, false),
            "③ 미룸 only / 막힘 only / closed ones only → not busy");
        // 중-1: 따름 open + plan_done with no plan (HostWorkOf would say no: the plan is not running) — still busy (by the states only; the rule
        // has no time, so a '받음 181 s later' case is the same as 받음 and is not repeated: 구현 검수 하-4)
        Check(Form(With(f => { f.HostBusy = AIFirstRepairRules.HostBusy(new[] { "따름" }, false); f.Trigger = "plan_done"; f.PlanActive = false; })) == '\0' && AIFirstRepairRules.Decide(With(f => f.HostBusy = true)).Why.StartsWith("호스트 지시"),
            "③ 중-1 a 따름 order open + plan_done with no plan running → no field, why '호스트 지시'");
        // ⑤
        var far = AIFirstRepairRules.Decide(With(f => f.Near = false));
        Check(far.Form == '\0' && far.Why == "멀리 있음(기지 근처 아님)", $"⑤ 하-B not near the main base: no field, the log's why '멀리 있음' — '{far.Why}'");
        Check(AIFirstRepairRules.Decide(With(f => { f.BaseSet = false; f.Near = true; })).Why == "월드 기지 없음", "⑤ no world base: no field");
        Check(BaseUnifyTests.MainAtOk(out string mainWhy),   // 기지범위-판정-통일: InMain is the shared AIShareBases.MainAt now
            "⑤ InMain: the main base within 20 tiles; no range: the radius only; out of the range → out — " + mainWhy);
        // ⑥
        Check(AIFirstRepairRules.CarryTrigger("plan_done", true, false) && AIFirstRepairRules.CarryTrigger("goal_done", false, true) && AIFirstRepairRules.CarryTrigger("periodic", false, false) && AIFirstRepairRules.CarryTrigger("auto_on", false, false),
            "⑥ plan_done · goal_done · a report with no goal and no plan (idle) → carried");
        Check(!AIFirstRepairRules.CarryTrigger("periodic", false, true) && !AIFirstRepairRules.CarryTrigger("action_replan", true, true) && !AIFirstRepairRules.CarryTrigger("host_said", true, false) && Form(With(f => { f.Trigger = "periodic"; f.PlanActive = true; })) == '\0',
            "⑥ periodic · action_replan · host_said while a goal or plan runs → not carried");
    }

    // ④ the lock: (a) a report that carried it waits on its answer, (b) a plan / goal of the station, (c) a station in another's bag
    static void Locks()
    {
        var st = new FirstRepairState(); st.Sync("w1");
        Func<string, bool> all = _ => true;
        st.Sent("claude", 7, 100f, true);
        Check(st.OtherWaiting("gpt", 105f, all) && !st.OtherWaiting("claude", 105f, all), "(a) A's report carried it (waiting): B is locked, A itself not");
        Check(Form(With(f => f.OtherWaiting = true)) == '\0' && AIFirstRepairRules.Decide(With(f => f.OtherWaiting = true)).Why.StartsWith("잠금"), "(a) B's report while A waits: no field, why '잠금'");
        var s2 = new FirstRepairState(); s2.Sync("w1"); s2.Sent("claude", 7, 100f, true); s2.Answered("claude");
        var s3 = new FirstRepairState(); s3.Sync("w1"); s3.Sent("claude", 7, 100f, true); s3.Sent("claude", 8, 120f, false);
        var s4 = new FirstRepairState(); s4.Sync("w1"); s4.Sent("claude", 7, 100f, true);
        var s5 = new FirstRepairState(); s5.Sync("w1"); s5.Sent("claude", 7, 100f, true);
        var s6 = new FirstRepairState(); s6.Sync("w1"); s6.Sent("claude", 7, 100f, true); s6.Sync("w2");
        Check(!s2.OtherWaiting("gpt", 105f, all) && !s3.OtherWaiting("gpt", 121f, all) && s4.OtherWaiting("gpt", 279.9f, all) && !s4.OtherWaiting("gpt", 280f, all)
              && !s5.OtherWaiting("gpt", 105f, id => id != "claude") && !s6.OtherWaiting("gpt", 105f, all),
            "(a) released by: A's answer (applied or not), A's next report not carrying it, 180 s, A out of the world, another world");
        Check(AIFirstRepairRules.PlansStation("", "", new List<PlanStep> { new PlanStep("take", "Wood", 5, null), new PlanStep("craft", S, 1, null), new PlanStep("place", S, 1, "base") }, 0)
              && AIFirstRepairRules.PlansStation("place", S, null, -1) && AIFirstRepairRules.PlansStation("", "", new List<PlanStep> { new PlanStep("craft", S, 1, null), new PlanStep("place", S, 1, "base") }, 1),
            "(b) another's plan (steps from the running one) or goal (craft / place the station) → it plans one; place left after craft done still counts");
        Check(!AIFirstRepairRules.PlansStation("", "", new List<PlanStep> { new PlanStep("craft", S, 1, null), new PlanStep("store", "Wood", 5, null) }, 1) && !AIFirstRepairRules.PlansStation("craft", "WoodenWorkBench", null, -1)
              && !AIFirstRepairRules.PlansStation("", "", null, -1),
            "(b) released when the plan has passed its station steps, another item, no plan (no state kept)");
        Check(Form(With(f => f.OtherPlans = true)) == '\0' && Form(With(f => f.StationInOtherBag = true)) == '\0' && Form(With(f => { f.StationInOtherBag = true; f.StationInMyBag = true; })) == 'b',
            "(b) another plans one → no field; (c) another carries one → no F (only that member gets Fb)");
        // both planned already: the lock does not take a plan back (no such rule) — a member mid-plan gets nothing new (⑥) and the second station
        // is the accepted cost (HEAD 결정)
        Check(Form(With(f => { f.OtherPlans = true; f.Trigger = "periodic"; f.PlanActive = true; })) == '\0' && typeof(AIFirstRepairRules).GetMethods().All(m => !m.Name.Contains("Cancel") && !m.Name.Contains("Drop")),
            "both planned already: nothing undoes the second plan (the accepted cost, fixed as the expected value)");
    }

    static void Forms()
    {
        // 구현 검수 하-3: the chest Fc names — the first holding one this member may take (another's share passed over)
        var pick = AIFirstRepairRules.PickChest(new List<(string key, int seen, int may)> { ("chest:WoodenChest@1,1", 1, 0), ("chest:WoodenChest@5,5", 1, 1) });
        var none = AIFirstRepairRules.PickChest(new List<(string key, int seen, int may)> { ("chest:WoodenChest@1,1", 1, 0) });
        var two = AIFirstRepairRules.PickChest(new List<(string key, int seen, int may)> { ("chest:WoodenChest@1,1", 0, 0), ("chest:WoodenChest@2,2", 2, 1), ("chest:WoodenChest@3,3", 1, 1) });
        Check(pick == ("chest:WoodenChest@5,5", 1, true) && none == ("", 0, true) && two == ("chest:WoodenChest@2,2", 1, true) && AIFirstRepairRules.PickChest(null) == ("", 0, false),
            "하-3 Fc's chest: the first chest's station is another's share → the next chest where it may take one; only another's: no Fc (F still to no one); the count it may take there");
        Check(Form(With(f => { f.ChestKey = none.key; f.ChestN = none.n; f.StationInChestAny = none.any; })) == '\0', "하-3 only another's share in chests: no field");
        Check(Form(With(f => f.StationInMyBag = true)) == 'b' && Form(With(f => { f.StationInMyBag = true; f.Mats = Mats(0, 0, 0, 0); })) == 'b', "Fb: this member carries one (materials not looked at)");
        Check(Form(With(f => { f.ChestKey = "chest:WoodenChest@-80,30"; f.ChestN = 1; f.StationInChestAny = true; })) == 'c' && Form(With(f => { f.StationInMyBag = true; f.ChestKey = "chest:WoodenChest@-80,30"; })) == 'b',
            "Fc: a shared chest holds one this member may take; Fb before Fc");
        Check(Form(With(f => f.StationInChestAny = true)) == '\0' && AIFirstRepairRules.Decide(With(f => f.StationInChestAny = true)).Why.StartsWith("공용 상자에 수리대"),
            "a chest holds one (another's share): F to no one (one more is not made)");
    }

    // 중-5 · 하-A: the place fails and the outcome table
    static void Fails()
    {
        string[] outcomes = { "completed", "blocked", "exhausted", "cancelled", "system", "unknown" };
        var rows = new List<string>(); bool table = true;
        foreach (var o in outcomes)
        {
            var st = new FirstRepairState(); st.Sync("w");
            st.Ended("gpt", true, o, 10f); st.Ended("gpt", true, o, 20f);
            bool rest = st.Resting("gpt", 21f), want = o == "blocked" || o == "exhausted";
            rows.Add($"{o}:{(rest ? "rest" : "-")}");
            table &= rest == want && AIFirstRepairRules.CountsAsFail(o) == want;
        }
        Check(table, "하-A the outcome table — two place ends of each: only blocked · exhausted rest (cancelled · system · completed · unknown do not count): " + string.Join(" ", rows));
        var s = new FirstRepairState(); s.Sync("w");
        string l1 = s.Ended("gpt", true, "blocked", 10f);
        Check(l1 != null && !s.Resting("gpt", 11f) && s.FailsOf("gpt") == 1, "중-5 one failed place: counted 1, no rest");
        string l2 = s.Ended("gpt", true, "exhausted", 20f);
        Check(l2 != null && l2.Contains("rest 30 min") && s.Resting("gpt", 20f + 1799f) && !s.Resting("gpt", 20f + 1800f) && s.FailsOf("gpt") == 0 && !s.Resting("claude", 30f),
            "중-5 the second: Fb · Fc rest 30 min for that member only, the count starts again; after 30 min again");
        Check(Form(With(f => { f.StationInMyBag = true; f.Resting = true; })) == '\0' && Form(With(f => { f.ChestKey = "chest:WoodenChest@1,1"; f.Resting = true; })) == '\0',
            "중-5 resting: no Fb, no Fc");
        Check(s.Ended("gpt", false, "blocked", 30f) == null && s.FailsOf("gpt") == 0 && s.Ended("", true, "blocked", 30f) == null, "a goal that is no place of the station (or no member) counts nothing");
        var w = new FirstRepairState(); w.Sync("w1"); w.Ended("gpt", true, "blocked", 1f); w.Ended("gpt", true, "blocked", 2f); w.Sent("gpt", 3, 3f, true); w.WhyChanged("gpt", "x");
        bool changed = w.Sync("w2");
        Check(changed && !w.Resting("gpt", 3f) && w.FailsOf("gpt") == 0 && w.WaitingCount == 0 && w.WhyChanged("gpt", "x") && !w.Sync("w2"),
            "하-2 another world: the waits, the fail counts and rests, the log state start again (the same world: kept)");
    }

    // 중-4: the first's record and the notice
    static void FirstRecord()
    {
        Check(AIFirstRepairRules.Placed(true, true, false, false) == (true, true), "an AI places it in a base's reach, no first yet: recorded and told once");
        Check(AIFirstRepairRules.Placed(true, true, false, true) == (false, false), "a second placing (a first there): nothing, no notice");
        Check(AIFirstRepairRules.Placed(true, false, false, false) == (false, false), "outside every base's reach: no first, no notice");
        Check(AIFirstRepairRules.Placed(true, true, true, false) == (true, false), "a person's station moved here with the host's yes (mo): recorded, no notice");
        Check(AIFirstRepairRules.Placed(false, true, false, false) == (false, false), "하-3 the ledger not known (broken): no first, no notice");
        var bases = new[] { (0, 0) };
        Check(AIPlacedWalls.NearAny(100, 0, bases) && !AIPlacedWalls.NearAny(129, 0, bases), "a base's reach = the ledger's NearBase (128 tiles), as Seen and Placed use it");
        Check(AIFirstRepairRules.Notice("북동") == "기지 북동쪽에 분해 및 수리 작업대를 놓았어요. 닳은 장비는 여기서 고칠 수 있어요." && AIFirstRepairRules.Notice("가운데").StartsWith("기지 가운데에 ")
              && AIBaseWiden.Dir(0, 0, new[] { (5, 5) }) == "북동",
            "the notice: a direction word (HEAD 결정 1), no tiles");
    }

    // 하-6: the note
    static void Note()
    {
        var n = AIFirstRepairRules.Decide(With(f => { f.EverPlaced = true; f.Mats = Mats(1, 2, 3, 4); }));
        Check(n.Form == 'N' && n.Field == "repair_station_note" && !n.Carry, "placed once, none of the board in a base's reach (a station out at an outpost far off does not count), none in the bag → the note");
        Check(Form(With(f => { f.EverPlaced = true; f.LineOpen = true; })) == '\0' && Form(With(f => f.LineOpen = true)) == '\0', "a repair station that stood in a base has its line in state.world.base_gone: no note and no first field beside it");
        Check(Form(With(f => { f.EverPlaced = true; f.StationInMyBag = true; })) == '\0' && Form(With(f => { f.EverPlaced = true; f.BoardStationInBase = true; })) == '\0', "the note: not with one in the bag, not with one standing in a base's reach");
        Check(Form(With(f => { f.EverPlaced = true; f.Near = false; f.Trigger = "periodic"; f.PlanActive = true; f.HostBusy = true; f.OtherWaiting = true; })) == 'N',
            "the note: every member's every report (no lock, ⑤, ⑥ or ③)");
        // 구현 검수 중-1 (HEAD): the plan_done report made in the same frame as the placing — the first is in, the board has not caught up (its
        // upload runs after the planner, every 2 s), this member's memory has it (AIMemory.NotePlaced at once): no note. Played on the rule's
        // inputs (the game order cannot run here): the state marks the placing, the report reads JustPlaced at the same time
        var st = new FirstRepairState(); st.Sync("w");
        float t = 500f; st.NotePlaced(t);
        var sameFrame = With(f => { f.EverPlaced = true; f.Trigger = "plan_done"; f.BoardStationInBase = false; f.MemoryStationInBase = false; f.JustPlaced = st.JustPlaced(t); });
        var memOnly = With(f => { f.EverPlaced = true; f.Trigger = "plan_done"; f.BoardStationInBase = false; f.MemoryStationInBase = true; f.JustPlaced = false; });
        var p1 = AIFirstRepairRules.Decide(sameFrame);
        Check(p1.Form == '\0' && p1.Why.Contains("방금 놓음") && AIFirstRepairRules.Json(p1, x => x) == "" && Form(memOnly) == '\0',
            $"중-1 the plan_done report of the same frame as the placing (first in, board not yet): no repair_station_note — '{p1.Why}'; this member's memory has it, board not yet: no note");
        Check(st.JustPlaced(t + 9.9f) && !st.JustPlaced(t + 10f) && Form(With(f => { f.EverPlaced = true; f.JustPlaced = st.JustPlaced(t + 10f); })) == 'N' && AIFirstRepairRules.NoteQuietSeconds == 10f,
            "중-1 the quiet lasts 10 s after the placing; then, with neither the board nor the memory holding one, the note again (it was taken away)");
        var st2 = new FirstRepairState(); st2.Sync("w"); st2.NotePlaced(5f); st2.Sync("w2");
        Check(!st2.JustPlaced(6f), "중-1 another world: the quiet is not carried over");
    }

    // the bytes (재생 시뮬 6-1 with a b c d filled)
    static void Words()
    {
        string f = AIFirstRepairRules.TextF(Mats(1, 2, 3, 4));
        Check(f == "월드에 수리대(분해 및 수리 작업대, SalvageAndRepairStation)를 아직 놓은 적 없음. 재료가 모였음: Wood 5(가방 1·공용 상자 2)·CopperBar 5(가방 3·공용 상자 4)", "F bytes: " + f);
        Check(AIFirstRepairRules.TextFb == "월드에 수리대(분해 및 수리 작업대, SalvageAndRepairStation)를 아직 놓은 적 없음. 수리대가 가방에 있음", "Fb bytes");
        Check(AIFirstRepairRules.TextFc("chest:WoodenChest@-80,30", 1) == "월드에 수리대(분해 및 수리 작업대, SalvageAndRepairStation)를 아직 놓은 적 없음. 공용 상자 chest:WoodenChest@-80,30에 수리대 1", "Fc bytes");
        Check(AIFirstRepairRules.TextN(Mats(1, 2, 3, 4)) == "기지에 분해 및 수리 작업대(SalvageAndRepairStation)가 없음(전에 놓은 것이 보이지 않음). 있으면 닳은 장비를 폐품 조각으로 수리·분해할 수 있음. 기본 작업대에서 Wood 5(가방 1·공용 2)·CopperBar 5(가방 3·공용 4)", "N bytes");
        var p = AIFirstRepairRules.Decide(Ready());
        Check(AIFirstRepairRules.Json(p, x => x.Replace("\"", "\\\"")) == "\"first_repair_station\":\"" + p.Text + "\"," && AIFirstRepairRules.Json(new FirstRepairPick(), x => x) == "",
            "the field: \"first_repair_station\":\"…\", after base; none: \"\"");
    }

    // PLACEDOBJ part: the ledger's firsts
    static void Ledger()
    {
        string old = "{\"v\":1,\"objects\":[\n[-82,32,\"Furnace\",\"Gemini\",\"ai\",1794000000,0]\n],\"note\":\"x\"}\n";
        Check(AIPlacedObjects.TryRead(old, out var b) == AIBasePlanSet.ReadResult.Ok && b.First(S) == 0 && b.Write() == old, "PLACEDOBJ an old file (no firsts, an unknown field): no first, written back byte for byte");
        Check(b.NoteFirst(S, 1794000100) && !b.NoteFirst(S, 1794000200) && b.First(S) == 1794000100, "PLACEDOBJ NoteFirst: put once, the first kept (a later one is no first)");
        string w = b.Write();
        Check(w == "{\"v\":1,\"objects\":[\n[-82,32,\"Furnace\",\"Gemini\",\"ai\",1794000000,0]\n],\"note\":\"x\",\"firsts\":{\"SalvageAndRepairStation\":1794000100}}\n", "PLACEDOBJ firsts written after objects (and the kept fields): " + w);
        Check(AIPlacedObjects.TryRead(w, out var b2) == AIBasePlanSet.ReadResult.Ok && b2.First(S) == 1794000100 && b2.Write() == w, "PLACEDOBJ firsts read back, the file the same bytes again (also read and written with firstrepair.off: kept as read)");
        var rows = new AIPlacedObjects(); rows.Note(-80, 30, S, "Claude", AIPlacedObjects.Ai, 1794000500, 0, new[] { (-82, 32) }); rows.Note(-70, 30, S, "Claude", AIPlacedObjects.Ai, 1794000400, 0, new[] { (-82, 32) });
        Check(rows.FirstFromRows(S) && rows.First(S) == 1794000400 && !rows.FirstFromRows(S) && !new AIPlacedObjects().FirstFromRows(S), "하-4 rows of the station (kept in a base's reach) and no first: the first from the oldest row; none: nothing");
        var m = new AIPlacedObjects(); m.Merge(b2);
        Check(m.First(S) == 1794000100, "PLACEDOBJ Merge carries the firsts it has not");
        // 하-3: a broken session gives no ledger (Ledger null), so no first is put and no notice — the game side reads only Ledger
        string book = BagTidyTests.Src("AIPlacedObjectBook.cs");
        int ev = book.IndexOf("public static bool EverPlaced(", StringComparison.Ordinal), nf = book.IndexOf("public static bool NoteFirst(", StringComparison.Ordinal);
        Check(ev > 0 && nf > ev && book.Substring(ev, nf - ev).Contains("var b = Ledger(w);") && book.Substring(nf, 400).Contains("var b = Ledger(w);") && book.Contains("return _read && !_broken ? b : null;"),
            "하-3 wiring: EverPlaced and NoteFirst read the ledger through Ledger (null while not read or broken: no first, no notice)");
    }

    // 3판 2.5: the answer lays a make row; the station to place is named on its first tile (no code-made slot)
    static string Answer(string craft = "[[-9,2,-2,7]]", string store = "[[2,2,9,7]]", string rows = "[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-8,6],\"to\":[-4,6],\"front\":\"S\"},{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[3,6],\"to\":[6,6],\"front\":\"S\"}]") =>
        "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":" + craft + "},{\"id\":\"store\",\"kind\":\"store\",\"rects\":" + store + "}," +
        "{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-9,-7,9,-3]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-10,0,10,1],[0,-2,0,8]]}],\"rows\":" + rows + ",\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"t\"}";

    // S2 · S1
    static void Design()
    {
        var input = BasePlanMapTests.Room(); input.ToPlace.Add((S, 1, 1));
        var g = AIBasePlanMap.Build(input);
        string prompt = AIBasePlanMap.Prompt(g);
        var v = AIBasePlanRules.Check(g, Answer(), new BasePlanAsk());
        Check(prompt.Contains("앞으로 놓을 시설: SalvageAndRepairStation 1×1") && v.Result == BasePlanVerdict.Kind.Accept && v.Slots.Exists(s => s.Item == S && s.By == "llm" && s.Zone == "craft" && s.Use == "make" && s.X == -8 && s.Y == 6),
            "S2 ToPlace SalvageAndRepairStation: the input line, its name on the make row's first tile (3판: the answer's row, no code slot)");
        var full = BasePlanMapTests.Room(); full.ToPlace.Add(("WoodenWorkBench", 1, 1)); full.ToPlace.Add((S, 1, 1));
        var vu = AIBasePlanRules.Check(AIBasePlanMap.Build(full), Answer(rows: "[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-8,6],\"to\":[-8,6],\"front\":\"S\"}]"), new BasePlanAsk());
        Check(vu.Unplaced.Contains(S + " 1×1") && vu.Warnings.Exists(x => x.StartsWith("앞으로 놓을 " + S)) && vu.NeedsTurn2, $"S2 no row tile for it: Unplaced, warned (turn 2) — {string.Join(" | ", vu.Warnings)}");
        // S1: the order of the generic slots — a repair station nearest the workbench / anvil within its Fits · Pref group; other items as before
        var slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "s1", Item = "station", X = 0, Y = 0, Zone = "craft" },
            new BasePlanSlot { Id = "s2", Item = "station", X = 10, Y = 0, Zone = "craft" },
            new BasePlanSlot { Id = "s3", Item = "WoodenWorkBench", X = 12, Y = 0, Zone = "craft", State = BasePlanSlot.Placed },
            new BasePlanSlot { Id = "s4", Item = "CopperAnvil", X = 30, Y = 30, Zone = "craft", By = "seen", State = BasePlanSlot.Placed },
            new BasePlanSlot { Id = "s5", Item = S, X = 40, Y = 40, Zone = "craft" },
        };
        var near = AIFirstRepairRules.NearSlots(slots);
        var plain = AIBasePlanSlots.Ordered(slots, S, 1, 1, "Claude", 0, null).ConvertAll(s => s.Id);
        var byNear = AIBasePlanSlots.Ordered(slots, S, 1, 1, "Claude", 0, null, near: near).ConvertAll(s => s.Id);
        Check(near.Count == 2 && string.Join(",", plain) == "s5,s1,s2" && string.Join(",", byNear) == "s5,s2,s1",
            $"S1 its name slot first; then the generic slot nearest the workbench / anvil (before: the design's order) — {string.Join(",", plain)} → {string.Join(",", byNear)}");
        slots.RemoveAt(4);
        Check(string.Join(",", AIBasePlanSlots.Ordered(slots, S, 1, 1, "Claude", 0, null, near: near).ConvertAll(s => s.Id)) == "s2,s1"
              && string.Join(",", AIBasePlanSlots.Ordered(slots, "Furnace", 1, 1, "Claude", 0, null, near: null).ConvertAll(s => s.Id)) == string.Join(",", AIBasePlanSlots.Ordered(slots, "Furnace", 1, 1, "Claude", 0, null).ConvertAll(s => s.Id))
              && string.Join(",", AIBasePlanSlots.Ordered(slots, S, 1, 1, "Claude", 0, null, near: new List<(int x, int y)>()).ConvertAll(s => s.Id)) == "s1,s2",
            "S1 no name slot (a design made before): the one beside the workbench; near null or empty: the order as before (other items byte for byte)");
    }

    // firstrepair.off: the field "", the design input's bytes, the ledger's bytes
    static void Off()
    {
        var off = AIFirstRepairRules.Decide(With(f => f.On = false));
        var offNote = AIFirstRepairRules.Decide(With(f => { f.On = false; f.EverPlaced = true; }));
        Check(off.Form == '\0' && offNote.Form == '\0' && AIFirstRepairRules.Json(off, x => x) == "" && AIFirstRepairRules.Json(offNote, x => x) == "", "off: no first_repair_station, no repair_station_note (the report's bytes as before)");
        // 구현 검수 하-4: through PlanInput itself — off, placed once, the ledger not known, an outpost: the input untouched, its prompt and hash the
        // same bytes as one PlanInput never saw; on (main, none placed, known): the line (another prompt)
        const string main = AIWorldBaseSet.MainId;
        var plain = BasePlanMapTests.Room();
        string P(BasePlanInput i) => AIBasePlanMap.Prompt(AIBasePlanMap.Build(i)); string H(BasePlanInput i) => AIBasePlanMap.InputHash(AIBasePlanMap.Build(i));
        var cases = new (string name, bool on, bool known, bool ever, string baseId)[] { ("off", false, true, false, main), ("placed once", true, true, true, main), ("ledger not known", true, false, false, main), ("an outpost", true, true, false, "outpost1") };
        var same = new List<string>();
        foreach (var c in cases)
        {
            var i = BasePlanMapTests.Room();
            bool put = AIFirstRepairRules.PlanInput(i.ToPlace, c.baseId, main, c.on, c.known, c.ever, 1, 1);
            if (!put && i.ToPlace.Count == 0 && P(i) == P(plain) && H(i) == H(plain)) same.Add(c.name);
        }
        var onIn = BasePlanMapTests.Room();
        bool onPut = AIFirstRepairRules.PlanInput(onIn.ToPlace, main, main, true, true, false, 1, 1);
        bool again = AIFirstRepairRules.PlanInput(onIn.ToPlace, main, main, true, true, false, 1, 1);
        Check(same.Count == cases.Length && onPut && !again && onIn.ToPlace.Count == 1 && P(onIn).Contains("앞으로 놓을 시설: SalvageAndRepairStation 1×1") && P(onIn) != P(plain),
            $"off / ① false through PlanInput: the design input, its prompt and hash byte for byte as before ({string.Join(", ", same)}); on: the line once (the prompt changes; ToPlace is not in the map hash)");
        // The repair station keeps its own off switch. Other visible facility demand is collected separately.
        string fr = BagTidyTests.Src("AIFirstRepair.cs");
        var entries = new[] { "public static FirstRepairSnapshot ReportGather(", "public static void Answered()", "public static void GoalEnding(", "public static void Placed(", "public static void Seen(", "public static void PlanInput(", "public static IList<(int x, int y)> NearSlots(" };
        var unguarded = new List<string>();
        foreach (var e in entries)
        {
            int at = fr.IndexOf(e, StringComparison.Ordinal);
            string body = at < 0 ? "" : fr.Substring(at, Math.Min(400, fr.Length - at));
            if (at < 0 || !(body.Contains("if (!On) return") || body.Contains("if (!On ||") || body.Contains("|| !On)") || body.Contains("{ if (!On) return;"))) unguarded.Add(e);
        }
        Check(unguarded.Count == 0, $"off wiring: the {entries.Length} entries return at once with firstrepair.off{(unguarded.Count == 0 ? "" : ": " + string.Join(", ", unguarded))}");
        var fillers = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
            if (System.IO.File.ReadAllText(f).Contains("ToPlace.Add(") || System.IO.File.ReadAllText(f).Contains("toPlace.Add(")) fillers.Add(System.IO.Path.GetFileName(f));
        int pi = fr.IndexOf("public static void PlanInput(", StringComparison.Ordinal);
        string judge = BasePlanSources.Judge;
        int demand = judge.IndexOf("static void FacilityFacts(", StringComparison.Ordinal);
        int excluded = judge.IndexOf("if (d.item == AIFirstRepair.Station ||", StringComparison.Ordinal);
        int add = judge.IndexOf("input.ToPlace.Add((item, size.x, size.y));", StringComparison.Ordinal);
        Check(fillers.Count == 2 && fillers.Contains("AIFirstRepairRules.cs") && fillers.Contains("AIBasePlan.Judge.cs") &&
              demand >= 0 && excluded > demand && add > excluded && pi > 0 &&
              fr.Substring(pi, 900).Contains("AIFirstRepairRules.PlanInput(toPlace, baseId, AIWorldBaseSet.MainId, true, known, ever, size.x, size.y)"),
            "off wiring: ordinary placement demand excludes the repair station, which is added through the existing off guard");
        Check(fr.Contains("AIFirstRepairRules.OffFile") && AIFirstRepairRules.OffFile == "firstrepair.off" && fr.Contains("\"AIPlayers\""), "the switch: AIPlayers/firstrepair.off (default on)");
    }

    // the hooks read from the sources
    static void Wiring()
    {
        string goals = BagTidyTests.Src("AIGoals.cs"), fr = BagTidyTests.Src("AIFirstRepair.cs");
        int cg = goals.IndexOf("public static void ClearGoal(GoalEnd e)", StringComparison.Ordinal), re = goals.IndexOf("private static void RecordEnded(", StringComparison.Ordinal);
        string clear = cg < 0 ? "" : goals.Substring(cg, goals.IndexOf("\n    }\n", cg, StringComparison.Ordinal) - cg);
        string rec = re < 0 ? "" : goals.Substring(re, 300);
        int gEnd = fr.IndexOf("public static void GoalEnding(", StringComparison.Ordinal);
        string fEnd = gEnd < 0 ? "" : fr.Substring(gEnd, fr.IndexOf("\n    }\n", gEnd, StringComparison.Ordinal) - gEnd);
        // 중-A: the place goal's end reaches the fail count — ClearGoal (every kind) calls it beside AIExperience.GoalEnding, not inside RecordEnded
        // (which returns for any kind but gather / craft), and it counts a Place of SalvageAndRepairStation with the end's outcome
        Check(clear.Contains("if (real) AIExperience.GoalEnding(Goal, e);   // experience memory") && clear.Contains("if (real) AIFirstRepair.GoalEnding(Goal, e);")
              && clear.IndexOf("AIFirstRepair.GoalEnding", StringComparison.Ordinal) < clear.IndexOf("Goal = new AIGoal();", StringComparison.Ordinal)
              && rec.Contains("g.kind != GoalKind.Gather && g.kind != GoalKind.Craft)) return;") && !goals.Substring(re).Split(new[] { "\n    }\n" }, StringSplitOptions.None)[0].Contains("AIFirstRepair")
              && fEnd.Contains("St.Ended(me?.Id, g.kind == GoalKind.Place && g.item == Station, e.Outcome, Time.realtimeSinceStartup)"),
            "중-A wiring: a place SalvageAndRepairStation goal's end reaches the fail count — AIGoals.ClearGoal (every kind) beside AIExperience.GoalEnding, before the goal is cleared, not through RecordEnded (gather / craft only)");
        string rep = BagTidyTests.Src("AIPlanReport.cs"), fz = BagTidyTests.Src("Core/AIReportFourZone.cs");
        string gat = BagTidyTests.Src("AIReportGather.cs");
        int gChests = gat.IndexOf("F.StockSnap = AIChestStock.SnapForReport(", StringComparison.Ordinal);
        Check(rep.Contains("AIReportFourZone.Render(input)")
            && fz.Contains("string firstRepair = TrimTrailingComma(AIReportGear.FirstRepairField(input.Gear, esc));")
            && fz.Contains("if (!string.IsNullOrEmpty(firstRepair)) parts.Add(firstRepair);")
            && gChests > 0 && gat.IndexOf("F.FirstRepair = AIFirstRepair.ReportGather(server, player, trigger, F.ReportId, AIBrain.Goal.IsReal, S.Plan.Active, S.Orders, F.RepairStation);", StringComparison.Ordinal) > gChests,
            "wiring: 4-zone state.body appends FirstRepairField only when non-empty after gather");
        string place = BagTidyTests.Src("AIPlace.cs"), share = BagTidyTests.Src("AIShare.WorldBoard.cs"), exp = BagTidyTests.Src("AIExpedition.cs"), bp = BagTidyTests.Src("AIBasePlan.Judge.cs"), bpp = BagTidyTests.Src("AIBasePlanPlace.cs");
        int pl = place.IndexOf("            if (st != null && _item == ObjectID.SalvageAndRepairStation) AIFirstRepair.Placed(st.pos);", StringComparison.Ordinal);
        Check(pl > 0 && place.Substring(pl).Split('\n')[1].StartsWith("            if (st != null) { bool mo = AIBasePlan.MovedOrigin(AIBody.TileOf(st.pos), _item);", StringComparison.Ordinal), "wiring: PlaceSkill's station confirm → Placed with mo (중-4), on its own line before the confirm's ledger note");
        int up = share.IndexOf("private static void UploadMemory(", StringComparison.Ordinal);
        Check(up > 0 && share.Substring(up, 3000).Contains("if (s.id == ObjectID.SalvageAndRepairStation) AIFirstRepair.Seen(s.tile.x, s.tile.y);") && fr.Contains("St.Sync(AIPlayerSpikeMod.WorldId)"),
            "wiring: AIShare.UploadMemory → Seen (a remembered standing station); another world id starts the state again (하-2: no hook in AIShare.Clear)");
        int ua = exp.IndexOf("public static void UpperAnswered(int reportId)", StringComparison.Ordinal);
        Check(ua > 0 && exp.Substring(ua, 600).Contains("AIFirstRepair.Answered();"), "wiring: an answer (AIExpedition.UpperAnswered) releases the member's wait (lock (a))");
        int io = bp.IndexOf("static BasePlanInput InputOf(", StringComparison.Ordinal), na = bp.IndexOf("static Func<string, string> RowKinds(", StringComparison.Ordinal);
        Check(io > 0 && bp.Substring(io, bp.IndexOf("return input;", io, StringComparison.Ordinal) - io).Contains("AIFirstRepair.PlanInput(input.ToPlace, job.BaseId);")
              && na > 0 && bp.Substring(na, 1200).Contains("if (input != null) foreach (var p in input.ToPlace) items.Add(p.item);"),
            "wiring: AIBasePlan.InputOf → PlanInput (S2, main base only), the row kinds' items take ToPlace (하-7, 3판 2.5)");
        Check(bpp.Contains("near: NearSlotsFor(server, item, slots))") && bpp.Contains("var repair = AIFirstRepair.NearSlots(item, slots);") && fr.Contains("if (item != Station || slots == null || !On) return null;"), "wiring: the place hook's slot order takes NearSlots via NearSlotsFor (S1; null for any other item)");
        // 합본 ⑪ 실기 (수리대 자리 안 씀): the hook's first filter BaseItem takes the repair station (no recipe, not IsCraftStation) only while
        // firstrepair is on — else the hook returned null before S1 · S2; the hook and PlaceStopped both read this one BaseItem
        string bpc = ClockFixTests.NoComments(bpp);
        int bi = bpc.IndexOf("public static bool BaseItem(World server, ObjectID id) =>", StringComparison.Ordinal);
        string biLine = bi < 0 ? "" : bpc.Substring(bi, bpc.IndexOf('\n', bi) - bi);
        Check(biLine.Contains("|| (id == AIFirstRepair.Station && AIFirstRepair.On))") && biLine.Contains("AIPlaceGoal.IsCraftStation(server, id)")
              && bpc.Contains("if (!BaseItem(server, item)) return null;") && bpc.Contains("if (!AIBasePlan.On || !BaseItem(server, item)) return false;"),
            "wiring: the place hook's BaseItem takes SalvageAndRepairStation while firstrepair is on (firstrepair.off: as before) — S1 · S2 reached");
        Check(fr.Contains("baseId != AIWorldBaseSet.MainId") && fr.Contains("AIPlacedObjectBook.EverPlaced(Item, out bool known, false)") && fr.Contains("AIBaseTidyRun.Tell(AIFirstRepairRules.Notice("),
            "wiring: ToPlace for the main base only; Placed reads the first without filling it from the rows (the row of this very placing is there); the notice by AIBaseTidyRun.Tell");
    }
}
