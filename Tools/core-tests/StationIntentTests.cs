// SI — 시설 계획 겹침 (Core/AIStationIntent.cs): which steps are targets, the filter on (a) stations new since the report and (b) other
// members' rows, the words, the repeat keys and the call limit, the row's life, builds in team.members, the place check's credit, and
// the game wiring read from the sources (AIPlanner.StationIntent.cs and its hooks).
using System;
using System.Collections.Generic;
using System.IO;

public static class StationIntentTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Brief() => File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Replace("\r\n", "\n");
    static void Check(bool ok, string what) => Program.Check(ok, what);

    static readonly HashSet<string> Stations = new HashSet<string> { "WoodenWorkBench", "CopperAnvil", "CopperWorkbench", "Furnace", "TinWorkbench" };
    // the game side's IsCraftStation: chests, pots and the repair table are not crafting stations
    static string Kind(string item) => Stations.Contains(item ?? "") ? item : null;
    static readonly SiBase Main = new SiBase { Id = "base", Label = "" };
    static readonly SiBase Outpost = new SiBase { Id = "tile:100,0", Label = "전초기지 tile:100,0" };
    static SiBase BaseAt(int x, int y) => Math.Abs(x) <= 20 && Math.Abs(y) <= 20 ? Main : Math.Abs(x - 100) <= 20 && Math.Abs(y) <= 20 ? Outpost : null;
    static SiBase PB(PlanStep s) => StationIntentRules.BaseOfWhere(s.Where, BaseAt, Main, Main);
    static PlanStep St(string d, string item, int n = 1, string where = null) => new PlanStep(d, item, n, where);
    static List<PlanStep> Plan(params PlanStep[] s) => new List<PlanStep>(s);
    static string Text(List<PlanStep> s) => string.Join(" → ", s.ConvertAll(x => x.Text));
    static BoardStation Sta(string kind, int x, int y, string by = "") => new BoardStation { Key = $"station:{kind}@{x},{y}", Kind = kind, X = x, Y = y, PlacedBy = by, SeenMs = 1 };

    static SiInput In(StationPlanBoard board, string me, int report, long now, Func<string, ICollection<string>> shown = null, List<BoardStation> stations = null, Func<string, bool> held = null, string source = null)
        => new SiInput
        {
            Me = me, Source = source ?? $"llm:{me.ToLowerInvariant()}#{report}", NowMs = now, StationKind = Kind, PlaceBase = PB, Main = Main,
            Shown = shown ?? (k => new List<string>()), NowOfKind = k => (stations ?? new List<BoardStation>()).FindAll(s => s.Kind == k),
            BaseIdAt = (x, y) => BaseAt(x, y)?.Id, Board = board, Held = held,
        };
    // a member's row as the game side builds it (bag: that kind in its bag)
    static StationPlanRow Row(string me, string source, List<PlanStep> steps, int index, long now, int bag = 0, List<SiPlaced> placed = null)
        => StationIntentRules.PlanRow(me, source, steps, index, steps == null ? null : StationIntentRules.Targets(steps, Kind, PB, Main), k => bag, placed, now);

    public static void Run()
    {
        Scene1128();
        Scene1129();
        Targets();
        CountAndCredit();
        Words();
        Repeat();
        RowLife();
        Builds();
        WaitingPlace();
        Placed();
        Calls();
        Wiring();
    }

    // a place that ends its step at once: the record is taken when the station goes down, so the row keeps it after the plan moves on
    static void Placed()
    {
        var steps = Plan(St("craft", "Furnace"), St("place", "Furnace", 1, "base"), St("gather", "Wood", 5));
        var placing = Row("Claude", "llm:claude#1", steps, 1, 1000);
        var old = Sta("Furnace", 4, -2);   // a furnace already there, two tiles off
        var rec = StationIntentRules.OnPlaced(placing, "llm:claude#1", 1, "Furnace", 3, -2, 1100, new List<BoardStation> { old });
        var placed = new List<SiPlaced>(); if (rec != null) placed.Add(rec);
        var next = Row("Claude", "llm:claude#1", steps, 2, 1200, 0, placed);
        Check(rec != null && rec.BaseId == "base" && next.Items.Count == 1 && next.Items[0].State == StationIntentParams.Placed && next.Items[0].X == 3,
            "SI placed: the record taken when the station went down keeps it on the row after the step moved on");
        Check(StationIntentRules.OnPlaced(placing, "llm:claude#1", 2, "Furnace", 3, -2, 1100, null) == null && StationIntentRules.OnPlaced(placing, "llm:claude#9", 1, "Furnace", 3, -2, 1100, null) == null
            && StationIntentRules.OnPlaced(placing, "llm:claude#1", 1, "CopperAnvil", 3, -2, 1100, null) == null,
            "SI placed: only for the step my row has placing (the same plan, step and kind)");
        Check(!StationIntentRules.SeenOnBoard(rec, new List<BoardStation> { old }) && StationIntentRules.SeenOnBoard(rec, new List<BoardStation> { old, Sta("Furnace", 3, -2) }),
            "SI placed: a station of the kind that stood near before does not end the record; the new one does");
        var two = Plan(St("place", "Furnace", 2, "base"));
        var half = Row("Claude", "llm:claude#1", two, 0, 1000, 0, new List<SiPlaced> { new SiPlaced { Kind = "Furnace", BaseId = "base", Source = "llm:claude#1", StepIndex = 0, X = 3, Y = -2, AtMs = 900 } });
        Check(half.Items.Count == 2 && half.Items[0].State == StationIntentParams.Placing && half.Items[0].Count == 1 && half.Items[1].State == StationIntentParams.Placed,
            "SI placed: a place of 2 with one down — placing 1 and placed 1");
        // (b) counts an item's count; the credit is per kind and base
        var board = new StationPlanBoard();
        board.Put(Row("Claude", "llm:claude#1", Plan(St("craft", "Furnace", 2), St("place", "Furnace", 2, "base")), 0, 1000));
        var mine = Plan(St("craft", "Furnace", 3), St("place", "Furnace", 3, "base"));
        var p = StationIntentRules.Filter(mine, In(board, "Gemini", 3, 2000));
        Check(p != null && p.Hits[0].N == 2 && mine[0].Count == 1 && mine[1].Count == 1 && p.Credit.TryGetValue("Furnace|base", out int d) && d == 2 && !p.Credit.ContainsKey("Furnace|tile:100,0"),
            "SI another member's craft 2 → place 2 counts 2; the credit is kept as Furnace|base");
    }

    // station_taken is the lowest trigger: a plan_step_failed (or any other) of the same answer goes over it
    static void Calls()
    {
        var ib = new PlanInbox();
        ib.Put(new PlanTrigger(StationIntentParams.Trigger)); ib.Put(new PlanTrigger("plan_step_failed"));
        var ib2 = new PlanInbox();
        ib2.Put(new PlanTrigger("retry")); ib2.Put(new PlanTrigger(StationIntentParams.Trigger));
        Check(PlanInbox.Priority(StationIntentParams.Trigger) < PlanInbox.Priority("plan_step_failed") && PlanInbox.Priority(StationIntentParams.Trigger) == PlanInbox.Priority("smelt_overlap")
            && ib.Pending.Kind == "plan_step_failed" && ib2.Pending.Kind == "retry",
            "SI station_taken below plan_step_failed and retry (as smelt_overlap): the other trigger is sent, the words ride in last_answer_rejected");
    }

    // 5-1 ① 11-28 (Player-82e660.log L769 · L992 · L1219 · L1717): four first answers, every report with no base station
    static void Scene1128()
    {
        var board = new StationPlanBoard();
        long t0 = 71_800;
        var claude = Plan(St("gather", "Wood", 20), St("craft", "WoodMiningPick"), St("craft", "WoodenWorkBench"), St("gather", "CopperOre", 10));
        var claudeAsGiven = Text(claude);
        Check(StationIntentRules.Filter(claude, In(board, "Claude", 1, t0)) == null && Text(claude) == claudeAsGiven, "SI1 11-28 Claude #1 (t=71.8): no row on the board — taken as given");
        board.Put(Row("Claude", "llm:claude#1", claude, 0, t0));
        Check(board.Row("Claude").Items.Count == 1 && board.Row("Claude").Items[0].State == StationIntentParams.Making && board.Row("Claude").Items[0].StepIndex == 2,
            "SI1 Claude's row at its set: WoodenWorkBench making (step 3/4)");
        Check(StationIntentRules.Filter(Plan(St("craft", "WoodenWorkBench")), In(board, "Claude", 2, t0 + 1000)) == null, "SI1 a member's own row never takes its own steps out");
        int filtered = 0, calls = 0;
        var known = new Dictionary<string, HashSet<string>>(); var callLog = new Dictionary<string, List<double>>();
        void Told(string me, SiPending p, long now)
        {
            if (!known.TryGetValue(me, out var k)) known[me] = k = new HashSet<string>();
            if (!callLog.TryGetValue(me, out var c)) callLog[me] = c = new List<double>();
            filtered++;
            if (!StationIntentRules.AgainSame(p, k) && StationIntentRules.CallAllowed(c, now / 1000.0)) { calls++; StationIntentRules.NoteCall(c, now / 1000.0); }
            foreach (var key in p.Keys) k.Add(key);
        }
        // ChatGPT #1 t=85.9: Claude is at step 1–2, its row says making
        long t1 = 85_900;
        board.Put(Row("Claude", "llm:claude#1", claude, 1, t1));
        var gpt = Plan(St("gather", "Wood", 20), St("craft", "WoodMiningPick"), St("craft", "WoodenWorkBench"), St("place", "WoodenWorkBench", 1, "base"));
        var pg = StationIntentRules.Filter(gpt, In(board, "ChatGPT", 1, t1));
        Check(pg != null && !pg.AllDropped && Text(gpt) == "gather Wood 20 → craft WoodMiningPick 1" && pg.Hits.Count == 1 && pg.Hits[0].ClaimMembers.Count == 1 && pg.Hits[0].ClaimMembers[0] == "Claude"
            && pg.Keys.Contains("Claude#WoodenWorkBench#base") && pg.Hits[0].Removed.Count == 2,
            "SI1 ChatGPT #1: craft and place WoodenWorkBench out (Claude's row, b) — gather Wood 20 → craft WoodMiningPick 1 left: " + Text(gpt));
        Told("ChatGPT", pg, t1);
        Check(Row("ChatGPT", "llm:chatgpt#1", gpt, 0, t1).Items.Count == 0, "SI1 ChatGPT's plan has no station left: no item (the game side takes its row off)");
        // Gemini #1 t=93.6: Claude made the bench at 89.0 and gathers copper (step 4/4) — made, in its bag
        long t2 = 93_600;
        board.Put(Row("Claude", "llm:claude#1", claude, 3, t2, bag: 1));
        Check(board.Row("Claude").Items.Count == 1 && board.Row("Claude").Items[0].State == StationIntentParams.Made, "SI1 Claude's row after the craft: WoodenWorkBench made, in the bag (no place after it)");
        var gem = Plan(St("gather", "Wood", 13), St("craft", "WoodMiningPick"), St("craft", "WoodenWorkBench"));
        var pm = StationIntentRules.Filter(gem, In(board, "Gemini", 1, t2));
        string gemNote = StationIntentRules.Note(pm, gem, null, null, null);
        Check(pm != null && Text(gem) == "gather Wood 13 → craft WoodMiningPick 1" && gemNote.Contains("계획에서 'craft WoodenWorkBench 1'을 뺐음 — Claude가 먼저 WoodenWorkBench를 맡음(만듦·Claude 가방, team.members의 builds)")
            && gemNote.Contains("나머지 단계(gather Wood 13 → craft WoodMiningPick 1)는 받음") && gemNote.Contains("Claude와 나눠 정함") && gemNote.EndsWith(StationIntentRules.SayMayDiffer),
            "SI1 Gemini #1: craft WoodenWorkBench out (Claude's made bench): " + gemNote);
        Told("Gemini", pm, t2);
        // Grok #1 t=113.6: the same plan as ChatGPT's
        long t3 = 113_600;
        board.Put(Row("Claude", "llm:claude#1", claude, 3, t3, bag: 1));
        var grok = Plan(St("gather", "Wood", 20), St("craft", "WoodMiningPick"), St("craft", "WoodenWorkBench"), St("place", "WoodenWorkBench", 1, "base"));
        var pk = StationIntentRules.Filter(grok, In(board, "Grok", 1, t3));
        Check(pk != null && Text(grok) == "gather Wood 20 → craft WoodMiningPick 1", "SI1 Grok #1: the same as ChatGPT");
        Told("Grok", pk, t3);
        Check(filtered == 3 && calls == 3, $"SI1 three filtered, three station_taken (one each): {filtered}, {calls}");
    }

    // 5-1 ② ③ 11-29 Grok: report #13 showed the bench @4,-7, no anvil; at the answer the anvil @1,-10 (Grok put it at 1283.3)
    static void Scene1129()
    {
        var board = new StationPlanBoard();
        var shown = new Dictionary<string, List<string>> { ["WoodenWorkBench"] = new List<string> { "station:WoodenWorkBench@4,-7" } };
        var now = new List<BoardStation> { Sta("WoodenWorkBench", 4, -7, "Claude"), Sta("CopperAnvil", 1, -10, "Grok") };
        var steps = Plan(St("craft", "CopperAnvil"), St("place", "CopperAnvil", 1, "base"), St("craft", "CopperWorkbench"), St("place", "CopperWorkbench", 1, "base"), St("craft", "WoodenWorkBench"), St("place", "WoodenWorkBench", 1, "base"));
        var p = StationIntentRules.Filter(steps, In(board, "Grok", 13, 1_332_300, k => shown.TryGetValue(k, out var l) ? l : new List<string>(), now));
        string note = p == null ? "" : StationIntentRules.Note(p, steps, null, null, null);
        Check(p != null && Text(steps) == "craft CopperWorkbench 1 → place CopperWorkbench 1 base → craft WoodenWorkBench 1 → place WoodenWorkBench 1 base"
            && note.StartsWith("계획에서 'craft CopperAnvil 1'·'place CopperAnvil 1 base'를 뺐음 — 답을 기다리는 동안 기지에 CopperAnvil이 생김(@1,-10, Grok이 놓음)")
            && note.Contains("더 필요하면 이번 team.base를 보고 다시 정함") && p.Keys.Count == 1 && p.Keys[0] == "CopperAnvil@1,-10",
            "SI2 the anvil's two steps out by (a); the bench the report showed passes (SI3, the 11-12 rule): " + note);
    }

    // 5-1 ⑥ ⑦: which steps are targets
    static void Targets()
    {
        var board = new StationPlanBoard();
        board.Put(new StationPlanRow { Member = "Claude", Source = "llm:claude#1", PutMs = 1000, Items = { new StationPlanItem { Kind = "Furnace", BaseId = "base", State = StationIntentParams.Making, StepIndex = 0, StepTotal = 2 },
            new StationPlanItem { Kind = "WoodenWorkBench", BaseId = "base", State = StationIntentParams.Making, StepIndex = 1, StepTotal = 2 } } });
        SiPending F(List<PlanStep> s, List<BoardStation> st = null) => StationIntentRules.Filter(s, In(board, "Gemini", 3, 2000, null, st));
        Check(F(Plan(St("craft", "Furnace"), St("place", "Furnace", 1, "tile:60,0"))) == null, "SI6 a craft whose place is outside every base: neither step is a target");
        Check(F(Plan(St("place", "WoodenWorkBench", 1, "rect:0,0,2,0"))) == null, "SI6 a shape place: not a target");
        Check(F(Plan(St("craft", "WoodenChest"), St("place", "WoodenChest", 1, "base"))) == null && F(Plan(St("craft", "CookingPot"))) == null && F(Plan(St("craft", "RepairBench"))) == null,
            "SI6 chests, the pot, the repair table: not crafting stations");
        Check(F(Plan(St("craft", "WoodenWorkBench"), St("give", "WoodenWorkBench", 1, "host"))) == null && F(Plan(St("craft", "Furnace"), St("store", "Furnace"))) == null,
            "SI6 a craft for a give or a store: not for the base");
        var host = Plan(St("craft", "WoodenWorkBench"));
        Check(StationIntentRules.Filter(host, In(board, "Gemini", 3, 2000, source: "host")) == null && host.Count == 1, "SI5 a host goal (not llm:) is never filtered");
        // an outpost place: against that base
        var ob = new StationPlanBoard();
        ob.Put(new StationPlanRow { Member = "Claude", Source = "llm:claude#1", PutMs = 1000, Items = { new StationPlanItem { Kind = "Furnace", BaseId = "tile:100,0", BaseLabel = "전초기지 tile:100,0", State = StationIntentParams.Placing, StepIndex = 0, StepTotal = 1 } } });
        var o1 = Plan(St("place", "Furnace", 1, "tile:101,2"), St("gather", "Wood", 5));
        var o2 = Plan(St("place", "Furnace", 1, "base"), St("gather", "Wood", 5));
        Check(StationIntentRules.Filter(o1, In(ob, "Gemini", 3, 2000)) != null && o1.Count == 1 && StationIntentRules.Filter(o2, In(ob, "Gemini", 3, 2000)) == null && o2.Count == 2,
            "SI6 a place inside the outpost is checked against the outpost's claims; one at the main base is not");
        // 5-1 ⑦: a busy furnace new since the report is not counted
        var empty = new StationPlanBoard();
        var busy = Sta("Furnace", 3, 2); busy.Process = true; busy.StateKnown = true; busy.Coming = 4;
        var idle = Sta("Furnace", 5, 2); idle.Process = true; idle.StateKnown = true;
        var b1 = Plan(St("place", "Furnace", 1, "base"), St("gather", "Wood", 5));
        var b2 = Plan(St("place", "Furnace", 1, "base"), St("gather", "Wood", 5));
        Check(StationIntentRules.Filter(b1, In(empty, "Gemini", 3, 2000, null, new List<BoardStation> { busy })) == null && b1.Count == 2
            && StationIntentRules.Filter(b2, In(empty, "Gemini", 3, 2000, null, new List<BoardStation> { idle })) != null && b2.Count == 1,
            "SI7 a new furnace that is busy is not counted by (a); an idle one is");
        Check(StationIntentRules.Filter(Plan(St("place", "Furnace", 1, "base")), In(empty, "Gemini", 3, 2000, k => null, new List<BoardStation> { idle })) == null,
            "SI7 no report snapshot: (a) is not looked at");
    }

    // 5-1 ⑧ ⑩ ⑪ ⑬(same tile once): the counts, the credit, the first step, every step out
    static void CountAndCredit()
    {
        var empty = new StationPlanBoard();
        var idle = Sta("Furnace", 5, 2); idle.Process = true; idle.StateKnown = true;
        var two = Plan(St("craft", "Furnace", 2), St("place", "Furnace", 2, "base"));
        var p = StationIntentRules.Filter(two, In(empty, "Gemini", 3, 2000, null, new List<BoardStation> { idle }));
        Check(p != null && two.Count == 2 && two[0].Count == 1 && two[1].Count == 1 && p.Credit.TryGetValue("Furnace|base", out int d) && d == 1,
            "SI8 count 2, one new: the pair cut to 1, the credit 1");
        var shown = new List<string>();
        var go = AIShareBoard.PlaceCheck("Furnace", 1, true, false, true, 3, shown, new List<BoardStation> { idle }, 1);
        var skip = AIShareBoard.PlaceCheck("Furnace", 1, true, false, true, 3, shown, new List<BoardStation> { idle });
        Check(go.Go && go.Count == 1 && !skip.Go, "SI8 the place check with the credit 1 places one (without it the same station would be counted twice)");
        // ⑩ the first step out: the next step is step 1 now (CheckReason checks it against the world)
        var board = new StationPlanBoard();
        board.Put(new StationPlanRow { Member = "Claude", Source = "llm:claude#1", PutMs = 1000, Items = { new StationPlanItem { Kind = "WoodenWorkBench", BaseId = "base", State = StationIntentParams.Making, StepIndex = 0, StepTotal = 1 } } });
        var first = Plan(St("craft", "WoodenWorkBench"), St("gather", "Wood", 10), St("craft", "WoodenTable"));
        Check(StationIntentRules.Filter(first, In(board, "Gemini", 3, 2000)) != null && first[0].Text == "gather Wood 10" && first.Count == 2, "SI10 the first step out: the list starts with the next one");
        // ⑪ every step out: nothing changed, the refusal's why
        var all = Plan(St("craft", "WoodenWorkBench"), St("place", "WoodenWorkBench", 1, "base"));
        var pa = StationIntentRules.Filter(all, In(board, "Gemini", 3, 2000));
        string why = pa == null ? "" : StationIntentRules.AllDroppedWhy(pa);
        string note = AIPlanRules.RefusedNote(all, 0, why);
        Check(pa != null && pa.AllDropped && all.Count == 2 && pa.Credit.Count == 0 && why.StartsWith("남은 단계가 없음(모든 단계가 시설 단계라 빠짐) — ") && why.Contains("하던 일은 그대로 이어짐")
            && note.StartsWith("계획을 받지 않음(목표는 그대로): 1단계 'craft WoodenWorkBench 1' — 남은 단계가 없음"),
            "SI11 every step out: the list as given, cut 0 with the why: " + note);
        Check(AIPlanRules.RefusedAskAgain(0, true, true, false, false, true) && !AIPlanRules.RefusedAskAgain(0, true, true, false, false, false) && AIPlanRules.RefusedAskAgain(0, false, false, false, false, false),
            "SI11 refused for the host's request: asked again at once even under a goal; else only when nothing runs");
        // ⑬ the same member, kind and tile in (a) and (b): one
        var b2 = new StationPlanBoard();
        b2.Put(new StationPlanRow { Member = "Claude", Source = "llm:claude#1", PutMs = 1000, Items = { new StationPlanItem { Kind = "Furnace", BaseId = "base", State = StationIntentParams.Placed, HasTile = true, X = 5, Y = 2 } } });
        var twoP = Plan(St("place", "Furnace", 2, "base"), St("gather", "Wood", 5));
        var pc = StationIntentRules.Filter(twoP, In(b2, "Gemini", 3, 2000, null, new List<BoardStation> { idle }));
        Check(pc != null && pc.Hits[0].N == 1 && twoP[0].Count == 1, "SI13 a station both new (a) and placed in Claude's row (b) counts once");
        // ④ (b) whatever the report showed: the station of Claude's placed item is in the snapshot, the claim still counts
        var pd = StationIntentRules.Filter(Plan(St("place", "Furnace", 1, "base"), St("gather", "Wood", 5)), In(b2, "Gemini", 3, 2000, k => new List<string> { "station:Furnace@5,2" }, new List<BoardStation> { idle }));
        Check(pd != null && pd.Hits[0].N == 1 && pd.Hits[0].NewAt.Count == 0 && pd.Hits[0].ClaimMembers.Contains("Claude"), "SI4 another member's claim counts even when the report showed it");
    }

    // 5-1 ⑨ ⑤: the later step that needs the station, the host's row
    static void Words()
    {
        var board = new StationPlanBoard();
        board.Put(new StationPlanRow { Member = "Claude", Source = "llm:claude#1", PutMs = 1000, Items = { new StationPlanItem { Kind = "WoodenWorkBench", BaseId = "base", State = StationIntentParams.Making, StepIndex = 2, StepTotal = 4 } } });
        var steps = Plan(St("craft", "WoodenWorkBench"), St("gather", "Wood", 10), St("craft", "WoodenTable"));
        var p = StationIntentRules.Filter(steps, In(board, "Gemini", 3, 2000));
        string note = StationIntentRules.Note(p, steps, null, (item, k) => item == "WoodenTable" && k == "WoodenWorkBench", (k, b) => false);
        Check(steps.Count == 2 && steps[1].Text == "craft WoodenTable 1" && note.Contains("뒤 단계 'craft WoodenTable 1'은 WoodenWorkBench에서 만드는 것인데 기지에 아직 WoodenWorkBench가 없음") && note.Contains("기다릴지 바꿀지 정함")
            && note.Contains("만들기 단계 3/4"),
            "SI9 the later craft that needs the bench stays, said in the words: " + note);
        string has = StationIntentRules.Note(p, steps, null, (item, k) => true, (k, b) => true);
        Check(!has.Contains("뒤 단계"), "SI9 the base has the station now: no word about the later step");
        string refused = StationIntentRules.Note(p, null, "나머지 단계도 이번에는 받지 않음.", null, null);
        Check(refused.Contains("나머지 단계도 이번에는 받지 않음.") && !refused.Contains("는 받음"), "SI not set — the words say so, never what would have been taken");
        // ⑤ a host goal's row filters the others' answers; its builds say so
        var hb = new StationPlanBoard();
        var hostRow = Row("Claude", "host", Plan(St("place", "Furnace", 1, "base")), 0, 1000);
        hb.Put(hostRow);
        var g = Plan(St("place", "Furnace", 1, "base"), St("gather", "Wood", 5));
        Check(StationIntentRules.Filter(g, In(hb, "Gemini", 3, 2000)) != null && g.Count == 1 && StationIntentRules.Builds(hostRow)[0] == "Furnace 놓기(1/1단계)(호스트 지시)",
            "SI5 the host's goal row takes the step out of another member's answer");
        var ev = StationIntentRules.EventText(StationIntentRules.Filter(Plan(St("place", "Furnace", 1, "base"), St("gather", "Wood", 5)), In(hb, "Gemini", 3, 2000)));
        Check(ev.StartsWith("시설 단계 뺌: place Furnace 1 base(Claude 먼저 맡음)"), "SI the event words: " + ev);
    }

    // 5-1 ⑫ ⑮: the repeat keys and the limit
    static void Repeat()
    {
        var board = new StationPlanBoard();
        board.Put(new StationPlanRow { Member = "Claude", Source = "llm:claude#1", PutMs = 1000, Items = { new StationPlanItem { Kind = "WoodenWorkBench", BaseId = "base", State = StationIntentParams.Making, StepIndex = 0, StepTotal = 1 } } });
        var known = new HashSet<string>();
        var p1 = StationIntentRules.Filter(Plan(St("craft", "WoodenWorkBench"), St("gather", "Wood", 3)), In(board, "Gemini", 3, 2000));
        bool first = StationIntentRules.AgainSame(p1, known);
        foreach (var k in p1.Keys) known.Add(k);
        // the station_taken answer puts the same bench in again: taken out, words kept, no call
        var p2 = StationIntentRules.Filter(Plan(St("gather", "Wood", 3), St("craft", "WoodenWorkBench")), In(board, "Gemini", 4, 3000));
        Check(!first && StationIntentRules.AgainSame(p2, known) && StationIntentRules.Note(p2, Plan(St("gather", "Wood", 3)), null, null, null) != null,
            "SI12 the same fact again: taken out and told, not called again (again-same)");
        // Claude's row leaves the board (its plan ended): the key goes at the next tick; the same kind may call again
        board.Remove("Claude");
        int gone = StationIntentRules.Forget(known, board, 4000, null, (k, x, y) => false);
        board.Put(new StationPlanRow { Member = "Claude", Source = "llm:claude#2", PutMs = 5000, Items = { new StationPlanItem { Kind = "WoodenWorkBench", BaseId = "base", State = StationIntentParams.Placing, StepIndex = 0, StepTotal = 1 } } });
        var p3 = StationIntentRules.Filter(Plan(St("craft", "WoodenWorkBench"), St("gather", "Wood", 3)), In(board, "Gemini", 5, 5500));
        Check(gone == 1 && known.Count == 0 && !StationIntentRules.AgainSame(p3, known), "SI12 the fact gone: its key goes, a new claim of the same kind calls again");
        // SI15: the key carries no source — Claude's new plan is the same fact
        Check(p1.Keys[0] == p3.Keys[0] && p3.Keys[0] == "Claude#WoodenWorkBench#base", "SI15 the claim key has no plan source");
        var kept = new HashSet<string> { "Claude#WoodenWorkBench#base", "CopperAnvil@1,-10" };
        Check(StationIntentRules.Forget(kept, board, 5500, null, (k, x, y) => k == "CopperAnvil" && x == 1 && y == -10) == 0 && kept.Count == 2
            && StationIntentRules.Forget(kept, board, 5500, null, (k, x, y) => false) == 1 && !kept.Contains("CopperAnvil@1,-10"),
            "SI12 a new-station key stays while that station is on the board");
        var calls = new List<double>();
        bool c1 = StationIntentRules.CallAllowed(calls, 100); StationIntentRules.NoteCall(calls, 100);
        bool c2 = StationIntentRules.CallAllowed(calls, 200); StationIntentRules.NoteCall(calls, 200);
        Check(c1 && c2 && !StationIntentRules.CallAllowed(calls, 300) && StationIntentRules.CallAllowed(calls, 401), "SI12 two station_taken in 300 s, the third not; after the window again");
    }

    // 5-1 ⑬: the row's life
    static void RowLife()
    {
        var steps = Plan(St("gather", "Wood", 10), St("craft", "Furnace"), St("place", "Furnace", 1, "base"));
        var placed = new List<SiPlaced> { new SiPlaced { Kind = "Furnace", BaseId = "base", Source = "llm:claude#1", StepIndex = 2, X = 3, Y = -2, AtMs = 10_000 } };
        var running = Row("Claude", "llm:claude#1", steps, 2, 10_500, 0, placed);
        Check(running.Items.Count == 1 && running.Items[0].State == StationIntentParams.Placed && running.Items[0].HasTile, "SI13 the place running has placed: placed only (not placing too)");
        var after = Row("Claude", "", null, -1, 12_000, 0, placed);
        Check(after.Items.Count == 1 && StationIntentRules.Builds(after)[0] == "Furnace 놓았음 @3,-2", "SI13 the plan ended: the placed item stays");
        StationIntentRules.KeepPlaced(placed, 15_000, q => false);
        bool kept = placed.Count == 1;
        StationIntentRules.KeepPlaced(placed, 15_000, q => StationIntentRules.SeenOnBoard(q, new List<BoardStation> { Sta("Furnace", 3, -2) }));
        var p2 = new List<SiPlaced> { new SiPlaced { Kind = "Furnace", BaseId = "base", X = 3, Y = -2, AtMs = 10_000 } };
        StationIntentRules.KeepPlaced(p2, 20_001, q => false);
        Check(kept && placed.Count == 0 && p2.Count == 0, "SI13 the placed item goes when the board shows the station there, or after 10 s");
        var skipped = Row("Claude", "llm:claude#1", steps, 3, 12_000);
        Check(skipped.Items.Count == 0, "SI13 a place passed over (PLACE-SKIP, failed): no item at once");
        var board = new StationPlanBoard();
        board.Put(Row("Claude", "llm:claude#1", steps, 1, 1000));
        board.Put(Row("Gemini", "llm:gemini#1", Plan(St("craft", "TinWorkbench")), 0, 1000));
        Check(board.Others("Grok", 11_000, null).Count == 2 && board.Others("Grok", 11_001, null).Count == 0 && board.Others("Grok", 20_000, m => m == "Claude").Count == 1,
            "SI13 a row older than 10 s is not read; a held member's row is");
        board.Remove("Claude");
        bool removed = board.Count == 1;
        board.Clear();
        Check(removed && board.Count == 0, "SI13 Remove (Reset, Withdraw) and Clear (the world left)");
        var st = new StationIntentState();
        st.SetCredit("llm:claude#1", new Dictionary<string, int> { [StationIntentState.CreditKey("Furnace", "base")] = 1 });
        bool c1 = st.CreditFor("llm:claude#1", "Furnace", "base") == 1 && st.CreditFor("llm:claude#2", "Furnace", "base") == 0;
        st.KeepCredit("llm:claude#2");
        Check(c1 && st.CreditFor("llm:claude#1", "Furnace", "base") == 0, "SI8 the credit is for the plan it was counted for only");
    }

    // 5-1 ⑭: builds
    static void Builds()
    {
        var r = Row("Claude", "llm:claude#1", Plan(St("craft", "WoodenWorkBench"), St("gather", "Wood", 5), St("craft", "CopperAnvil"), St("place", "CopperAnvil", 1, "base"), St("place", "Furnace", 1, "tile:101,0")), 0, 1000);
        var b = StationIntentRules.Builds(r);
        Check(b.Count == 3 && b[0] == "WoodenWorkBench 만들기(1/5단계)" && b[1] == "CopperAnvil 만들기(3/5단계)" && b[2] == "Furnace 놓기(5/5단계) [전초기지 tile:100,0]",
            "SI14 builds: one item per station: " + string.Join(" | ", b));
        var made = Row("Claude", "llm:claude#1", Plan(St("craft", "WoodenWorkBench"), St("gather", "CopperOre", 10)), 1, 1000, bag: 1);
        Check(StationIntentRules.Builds(made)[0] == "WoodenWorkBench 만듦·가방(놓는 단계 없음)", "SI14 made, in the bag");
        var sb = new ShareBoard();
        sb.PutMember(new BoardMember { Name = "Claude", Index = 0, Goal = "g", Now = "n", Where = "기지 1칸" });
        var t = AIShareBoard.BuildTeam(sb, "Gemini", null, new List<ShareBase> { AIShareBases.Core }, 0, 0, null, null, null, 1, null, m => m == "Claude" ? b : null);
        string j = AIShareBoard.RenderTeamJson(t, x => x);
        Check(t.Members[0].Builds.Count == 3 && j.Contains("\"builds\":\"WoodenWorkBench 만들기(1/5단계) · CopperAnvil 만들기(3/5단계) · ") && !j.Contains("\"next\""),
            "SI14 team.members[].builds in the report, no next: " + j);
    }

    static void WaitingPlace()
    {
        // 1. Craft station (Claim=true) deferred in main base with bag > 0: shown in builds (no 호스트 지시) & blocks main-base duplicate, passes outpost
        var defStation = new List<SiDeferred> { new SiDeferred { Kind = "TinWorkbench", Claim = true } };
        var rowNoPlan = StationIntentRules.PlanRow("Grok", "", null, -1, null, k => k == "TinWorkbench" ? 1 : 0, null, 1000, Main, defStation);
        var b1 = StationIntentRules.Builds(rowNoPlan);
        var rowMulti = StationIntentRules.PlanRow("Grok", "host", null, -1, null, k => k == "TinWorkbench" ? 2 : 0, null, 1000, Main, defStation);
        var b2 = StationIntentRules.Builds(rowMulti);
        var board = new StationPlanBoard();
        board.Put(rowNoPlan);
        var mainPlan = Plan(St("craft", "TinWorkbench"), St("place", "TinWorkbench", 1, "base"), St("gather", "Wood", 5));
        var pMain = StationIntentRules.Filter(mainPlan, In(board, "Claude", 5, 2000));
        string mainNote = pMain == null ? "" : StationIntentRules.Note(pMain, mainPlan, null, null, null);
        var outpostPlan = Plan(St("place", "TinWorkbench", 1, "tile:101,2"), St("gather", "Wood", 5));
        var pOutpost = StationIntentRules.Filter(outpostPlan, In(board, "Claude", 6, 2000));
        Check(rowNoPlan.Items.Count == 1 && rowNoPlan.Items[0].State == StationIntentParams.WaitingPlace && rowNoPlan.Items[0].Claim
              && b1.Count == 1 && b1[0] == "TinWorkbench 배치 대기·가방"
              && b2.Count == 1 && b2[0] == "TinWorkbench×2 배치 대기·가방"
              && board.HasClaim("Grok", "TinWorkbench", "base", 2000, null)
              && pMain != null && mainPlan.Count == 1 && mainNote.Contains("배치 대기·Grok 가방")
              && pOutpost == null && outpostPlan.Count == 2,
            $"SI WaitingPlace craft station: b1={string.Join("|", b1)} b2={string.Join("|", b2)} note={mainNote}");

        // 2. Non-craft facility / chest (Claim=false): shown for reference only, never blocks or registers HasClaim
        var defChest = new List<SiDeferred>
        {
            new SiDeferred { Kind = "InventoryChest", Claim = false },
            new SiDeferred { Kind = "TinWorkbench", Claim = false },
        };
        var rowRef = StationIntentRules.PlanRow("Grok", "", null, -1, null, k => k == "InventoryChest" ? 2 : 1, null, 1000, Main, defChest);
        var bRef = StationIntentRules.Builds(rowRef);
        var refBoard = new StationPlanBoard();
        refBoard.Put(rowRef);
        var otherCraft = Plan(St("craft", "TinWorkbench"), St("place", "TinWorkbench", 1, "base"));
        var pRef = StationIntentRules.Filter(otherCraft, In(refBoard, "Claude", 7, 2000));
        Check(rowRef.Items.Count == 2 && !rowRef.Items[0].Claim && !rowRef.Items[1].Claim
              && bRef[0] == "InventoryChest×2 배치 대기·가방(참고·자동 제외 안 함)"
              && bRef[1] == "TinWorkbench 배치 대기·가방(참고·자동 제외 안 함)"
              && !refBoard.HasClaim("Grok", "InventoryChest", "base", 2000, null)
              && !refBoard.HasClaim("Grok", "TinWorkbench", "base", 2000, null)
              && pRef == null && otherCraft.Count == 2,
            $"SI WaitingPlace non-claim reference: builds={string.Join(" | ", bRef)}");

        // 3. Bag 0 excluded; active plan Making/Placing/Made deduplicated; Placed-only still allows WaitingPlace
        var rowEmptyBag = StationIntentRules.PlanRow("Grok", "", null, -1, null, k => 0, null, 1000, Main, defStation);
        var activeSteps = Plan(St("craft", "TinWorkbench"), St("place", "TinWorkbench", 1, "base"));
        var activeTargets = StationIntentRules.Targets(activeSteps, Kind, PB, Main);
        var rowActive = StationIntentRules.PlanRow("Grok", "llm:grok#1", activeSteps, 0, activeTargets, k => 1, null, 1000, Main, defStation);
        var placedOnly = new List<SiPlaced> { new SiPlaced { Kind = "TinWorkbench", BaseId = "base", Source = "llm:grok#1", StepIndex = 1, X = 2, Y = 2, AtMs = 900 } };
        var rowPlaced = StationIntentRules.PlanRow("Grok", "", null, -1, null, k => 1, placedOnly, 1000, Main, defStation);
        Check(rowEmptyBag.Items.Count == 0
              && rowActive.Items.Count == 1 && rowActive.Items[0].State == StationIntentParams.Making
              && rowPlaced.Items.Count == 2 && rowPlaced.Items[0].State == StationIntentParams.Placed && rowPlaced.Items[1].State == StationIntentParams.WaitingPlace,
            $"SI WaitingPlace dedup & bag=0: empty={rowEmptyBag.Items.Count} active={rowActive.Items.Count} placed={rowPlaced.Items.Count}");
    }

    static void Wiring()
    {
        string pl = Src("AIPlanner.cs"), si = Src("AIPlanner.StationIntent.cs");
        int clear = pl.IndexOf("        AIStepShort.Clear();\n        if (StationIntentFilter(server, player, steps, staleWhy != null, out cutWhy)) { cut = 0; return null; }", StringComparison.Ordinal);
        Check(clear > 0 && clear < pl.IndexOf("var errs = new List<string> { CheckGoal(server, player, steps[0]", StringComparison.Ordinal) && clear > pl.IndexOf("if (steps == null || steps.Count == 0) return \"set에 goal이나 plan이 없음\";", StringComparison.Ordinal),
            "SI wiring: the filter after the answer's form, after the short mark is cleared, before step 1 is checked (CheckGoal)");
        int refused = pl.IndexOf("StationIntentTaken(server, player, now, SiAt.Refused, ref cutNote);", StringComparison.Ordinal);
        Check(refused > pl.IndexOf("        if (refusedAll)\n", StringComparison.Ordinal) && refused < pl.IndexOf("AIPlanRules.RefusedAskAgain(cut,", StringComparison.Ordinal)
            && pl.Contains("StationIntentTaken(server, player, now, retryQueued ? SiAt.LimitAsk : SiAt.LimitStop);") && pl.Contains("StationIntentTaken(server, player, now, SiAt.OverlapKeep);")
            && pl.IndexOf("StationIntentTaken(server, player, now, SiAt.Set, ref cutNote);", StringComparison.Ordinal) > pl.IndexOf("S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;", StringComparison.Ordinal),
            "SI wiring: the words in every path the answer ends (refused, plan-limit retry or stop, overlap keep, set after Plan.Set)");
        Check(pl.Contains("        TickStationIntent(server, player, now);") && pl.Contains("        StationIntentReset();")
            && pl.Contains("public readonly StationIntentState SI = new StationIntentState();"),
            "SI wiring: the tick, the reset, the one State field");
        Check(Src("AIShare.cs").Contains("AIPlanner.StationBoard.Remove(member);") && Src("AIPlayerSpikeMod.cs").Contains("AIPlanner.StationBoard.Clear();")
            && Src("AIPlaces.cs").Contains("shown, nowOfKind, AIPlanner.StationIntentCredit(g.source, kind, t.Center.x, t.Center.y));") && Src("AIShare.WorldBoard.cs").Contains("AIPlanner.StationBuildsFor, AIChestStock.Parts(), baseFurnaces, coop);")
            && !Src("AIShare.WorldBoard.cs").Contains("r.Next"),
            "SI wiring: Withdraw, the world's clear, the place check's credit, builds into the team field, no next");
        Check(si.Contains("allWhy = null; S.SI.Pending = null;") && si.Contains("var si = S.SI; var p = si.Pending; si.Pending = null;") && si.Contains("else if (!PendingFree)") && si.Contains("else if (S._down != null)")
            && si.Contains("if (same) call = \"again-same\";") && Src("AIDecisions.cs").Contains("Path.Combine(Dir, StationIntentParams.OffSwitch)"),
            "SI wiring: the pending answer cleared at the filter and taken once; no call while down or another report waits; again-same; the switch");
        string places = Src("AIPlaces.cs");
        int note = places.IndexOf("public static void NotePlaced(ObjectID item, int2 at)", StringComparison.Ordinal);
        Check(note > 0 && places.IndexOf("AIPlanner.StationIntentPlaced(item, at);", note, StringComparison.Ordinal) > note && places.IndexOf("AIPlanner.StationIntentPlaced(item, at);", note, StringComparison.Ordinal) < places.IndexOf("\n    }\n", note, StringComparison.Ordinal)
            && si.Contains("|{S.SI.Placed.Count}\";") && si.Contains("var p = StationIntentRules.OnPlaced(StationBoard.Row(me), source, index, kind, at.x, at.y, SiNowMs, AIShare.StationsOfKind(kind));"),
            "SI wiring: the place record is taken in NotePlaced, and the place count in the row's signature puts the row again on the next tick");
        Check(pl.Contains("private static bool PendingFree => _pendingTrigger == null || _pendingTrigger == SmeltOverlap.Trigger || _pendingTrigger == StationIntentParams.Trigger || _pendingTrigger == CoopTrigger || _pendingTrigger == GravePickupTrigger || _pendingTrigger == ItemReceivedTrigger || _pendingTrigger == ChatWakeTrigger;")
            && si.Contains("si.CallQueued = true;") && si.Contains("bool sent = HasWaitingRequest && S.Delivery.Trigger == StationIntentParams.Trigger;") && si.Contains("if (sent) StationIntentRules.NoteCall(si.Calls, ms / 1000.0);"),
            "SI wiring: a waiting station_taken leaves the inbox free; a call is counted when it is sent, not when another trigger took its place");
        Check(!si.Contains("EntityManager") && !si.Contains("AIBody."), "SI wiring: no direct ECS read in the partial (the position from AIShare, the bag through BagCount)");
        Check(si.Contains("AIBasePlanPlace.DeferredSigFor(AIAgent.Cur.Name)") && si.Contains("AIBasePlanPlace.DeferredItemsFor(me)"),
            "SI wiring: DeferredSigFor in SiSig and DeferredItemsFor in StationIntentRow");
        string br = Brief();
        Check(br.Contains("station_taken 직전 답 시설 단계 제외(timeline my_decision.effects/answer_rejected; 남은 단계 있으면 그 계획 실행, 다 빠졌으면 하던 일 유지)") && br.Contains("builds(선점 시설, '(호스트 지시)'가 붙은 것도 맡음이다)")
            && !br.Contains("next(계획의 다음 단계)") && br.Contains("(/ai goal 직접 지시만 예외, 채팅 부탁은 제외됨 — 그 멤버에게 맡기거나 호스트 안내)") && !br.Contains("(호스트 목표는 예외)"),
            "SI brief: the trigger, builds instead of next, the rule");
    }
}
