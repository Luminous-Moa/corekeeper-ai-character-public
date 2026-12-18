// 기지 공용 상자 분류 정리 K3 (2026-11-15, work/2026-11/2026-11-15-상자분류정리/design.md 8-1 SORT 10 · 17a · 18 · 20~23 · 42): the plan side
// of the chest place / craft check (Core/AIChestSortPlan.cs) on made-up plans with the real Core PlaceAllowed, and the wiring read from
// the sources — every hook behind AITestSwitches.ChestSortActive (chestsort.on + basestock.on + craftscript), the basestock reads in one
// thin helper (AIChestSortBase), the brief untouched.
using System;
using System.Collections.Generic;
using System.IO;

public static class ChestSortK3Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "SORT K3 " + what);

    static PlanStep S(string d, string item, int n, string where = null) => new PlanStep(d, item, n, where);
    // the game side's kind: a craft / place of InventoryChest is a chest step (AIShare.ChestStepOf)
    static ChestStepKind KindOf(PlanStep st) => st == null || st.Item != "InventoryChest" ? ChestStepKind.None
        : st.Do == "craft" ? ChestStepKind.Craft : st.Do == "place" ? ChestStepKind.Place : ChestStepKind.None;
    static SortChest Chest(string key, int free, params (string item, int n)[] items)
    {
        var c = new SortChest { Key = key, Slots = 18, Free = free };
        foreach (var (item, n) in items) c.Items[item] = n;
        return c;
    }
    // a base with an empty chest (skip), and one whose chests are all full (one chest may go)
    static ChestPlaceFacts Facts(bool empty, bool craft, int count)
    {
        var rows = new List<SortChest> { Chest("chest:InventoryChest@0,1", 0, ("Wood", 9999)) };
        if (empty) rows.Add(Chest("chest:InventoryChest@2,1", 18));
        return new ChestPlaceFacts { IsChest = true, InBase = true, TableLive = true, BaseId = "base", Craft = craft, Count = count, Chests = rows,
            Want = new List<ChestWant> { new ChestWant { Item = "CopperOre", N = 12, Group = ChestGroup.Mineral, Stack = 9999 } } };
    }
    static Func<PlanStep, ChestStepKind, IList<PlanStep>, ChestPlaceDecision> Judge(bool empty, List<string> asked = null) =>
        (st, k, places) => { asked?.Add($"{st.Do}:{places.Count}"); return AIChestSort.PlaceAllowed(Facts(empty, k == ChestStepKind.Craft, Math.Max(1, st.Count))); };
    static string Marks(IList<PlanStep> l) => string.Join(" ", new List<PlanStep>(l).ConvertAll(s => s.ChestSkip == null ? "-" : s.ChestSkip.IsSilent ? "skip" : "SKIP"));

    public static void Run()
    {
        // ---- 8-1 10: not a chest / outside every base → as before (allowed unchecked, the count kept)
        var n1 = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = false, InBase = true, Count = 2 });
        var n2 = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = false, Count = 2 });
        Check(n1.Allow && !n1.Checked && n1.Count == 2 && n2.Allow && !n2.Checked && n2.Count == 2 && n2.BaseId == "", "10 not a chest / outside every base: allowed unchecked, count 2 kept, no base");

        // ---- 8-1 20 (#116 form, 검수 B1): take Wood → craft chest 2 → place chest 2 base, an empty chest at the base
        var p20 = new List<PlanStep> { S("take", "Wood", 10, "chest:-2,0"), S("craft", "InventoryChest", 2), S("place", "InventoryChest", 2, "base") };
        var asked = new List<string>();
        var d20 = AIChestSortPlan.Mark(p20, KindOf, Judge(true, asked));
        Check(d20 != null && d20.Checked && !d20.Allow && d20.BaseId == "base" && asked.Count == 1 && asked[0] == "craft:1", $"20 judged once, at the craft, with its one later place ({string.Join(",", asked)})");
        Check(p20[0].ChestSkip == null && p20[1].ChestSkip != null && AIChestSort.FormatPlace(p20[1].ChestSkip).StartsWith("craft InventoryChest 건너뜀 — 이 기지 상자 ", StringComparison.Ordinal)
              && AIChestSort.FormatPlace(p20[1].ChestSkip).Contains("재료를 쓰지 않음") && p20[2].ChestSkip != null && p20[2].ChestSkip.IsSilent,
            $"20 the take Wood as it is, the craft marked with the skip note, the place passed over silently ({Marks(p20)}): '{AIChestSort.FormatPlace(p20[1].ChestSkip)}'");
        // Paired take of the same chest item before a skipped place is also skipped silently, unless a later unskipped step uses it.
        var pTakeSkip = new List<PlanStep> { S("take", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base") };
        AIChestSortPlan.Mark(pTakeSkip, KindOf, Judge(true));
        var pTakeKeep = new List<PlanStep> { S("take", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base"), S("give", "InventoryChest", 1) };
        AIChestSortPlan.Mark(pTakeKeep, KindOf, Judge(true));
        var pTakeGo = new List<PlanStep> { S("take", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base") };
        AIChestSortPlan.Mark(pTakeGo, KindOf, Judge(false));
        var pTakeMid = new List<PlanStep> { S("place", "InventoryChest", 1, "base"), S("take", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base") };
        AIChestSortPlan.Mark(pTakeMid, KindOf, Judge(true));
        Check(Marks(pTakeSkip) == "skip SKIP" && Marks(pTakeKeep) == "- SKIP -" && Marks(pTakeGo) == "- -" && Marks(pTakeMid) == "SKIP skip skip",
            $"20 paired chest take skip: skipped place skips unused preceding take ({Marks(pTakeSkip)}), keeps take used later ({Marks(pTakeKeep)}), keeps take when allowed ({Marks(pTakeGo)}), skips take after step-0 chest ({Marks(pTakeMid)})");
        Check(AIChestSortPlan.OutOfWalk(p20[1], true) && AIChestSortPlan.OutOfWalk(p20[2], true) && !AIChestSortPlan.OutOfWalk(p20[0], true) && !AIChestSortPlan.OutOfWalk(p20[1], false),
            "20 재검수 B'10: the marked craft / place are out of the P1 · P2 walk (its wood is not spent, P2 puts in no preparation for it); off: walked");
        Check(p20[1].Count == 2 && p20[1].Text == "craft InventoryChest 2", "20 a mark is not in the step's text (the plan line the LLM reads is the same)");

        // ---- 8-1 21 (#120 form, 검수 B2): place chest 1 base → place chest 1 base
        var p21 = new List<PlanStep> { S("place", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base") };
        AIChestSortPlan.Mark(p21, KindOf, Judge(true));
        Check(p21[0].ChestSkip != null && AIChestSort.FormatPlace(p21[0].ChestSkip).StartsWith("place InventoryChest 건너뜀", StringComparison.Ordinal) && p21[1].ChestSkip != null && p21[1].ChestSkip.IsSilent,
            $"21 skipped: both places marked (the second never meets 'not in the bag' at its start check) ({Marks(p21)})");
        var p21b = new List<PlanStep> { S("place", "InventoryChest", 2, "base"), S("place", "InventoryChest", 1, "base") };
        var d21b = AIChestSortPlan.Mark(p21b, KindOf, Judge(false));
        Check(d21b.Allow && d21b.Count == 1 && p21b[0].ChestSkip == null && p21b[0].Count == 1 && p21b[1].ChestSkip != null && p21b[1].ChestSkip.IsSilent, $"21 allowed: the first place 1 (was 2), the second passed over ({Marks(p21b)})");
        var p21c = new List<PlanStep> { S("craft", "InventoryChest", 2), S("place", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base"), S("craft", "InventoryChest", 1) };
        var d21c = AIChestSortPlan.Mark(p21c, KindOf, Judge(false));
        Check(d21c.Allow && p21c[0].Count == 1 && p21c[0].ChestSkip == null && p21c[1].ChestSkip == null && p21c[1].Count == 1 && p21c[2].ChestSkip != null && p21c[2].ChestSkip.IsSilent && p21c[3].ChestSkip != null && p21c[3].ChestSkip.IsSilent,
            $"18 · 21 allowed after a craft: craft 1, the first later place 1, the other place and the second craft passed over ({Marks(p21c)})");
        Check(d21c.Why.StartsWith("InventoryChest 1개 만듦 — 여유 있는 분류 없는 상자 없음(기준 70%)", StringComparison.Ordinal), $"18 the allowed words: '{d21c.Why}'");

        // ---- 8-1 22 (검수 A3 · 재검수 새5): step 1 a chest craft — the goal that ran ends in ReceiveFailed's order, then the start helper
        Check(PlannerStartScene.DeferFirst(true) == "end-cancelled cancel stop-True next-tick ended=True"
              && PlannerStartScene.DeferFirst(false) == "next-tick ended=False",
            "22 a goal running: EndGoal → CancelChoices → StopBody, then step 1 to the start helper next tick; none running: the start helper only (never the cannot-start branch)");
        var p22 = new List<PlanStep> { S("craft", "InventoryChest", 2), S("place", "InventoryChest", 2, "base") };
        AIChestSortPlan.Mark(p22, KindOf, Judge(true));
        Check(AIChestSortPlan.FirstPassed(p22, true) && !AIChestSortPlan.FirstPassed(p22, false) && !AIChestSortPlan.FirstPassed(p20, true),
            "22 step 1 marked: not checked against the world when the plan comes (no cut, no P1 · P2 recheck); off or step 1 unmarked: checked as before");
        // the start helper on step 1 then step 2: both passed over; the last one ends the plan as done (SoftSkip's end: T1, plan_done)
        var g1 = AIChestSortPlan.Gate(p22[0], ChestStepKind.Craft, new List<PlanStep> { p22[1] }, KindOf, () => throw new Exception("not asked"), out var gd1);
        var g2 = AIChestSortPlan.Gate(p22[1], ChestStepKind.Place, new List<PlanStep>(), KindOf, () => throw new Exception("not asked"), out var gd2);
        Check(g1 == AIChestSortPlan.GateDo.Skip && g2 == AIChestSortPlan.GateDo.Skip && gd1 == null && gd2 == null
              && AIChestSortPlan.After(true) == AIPlanShare.SoftNext.NextStep && AIChestSortPlan.After(false) != AIPlanShare.SoftNext.NextStep,
            "22 every step left passed over by its mark (not judged again): the next step, and at the last one the plan's done end");

        // ---- 3-6 2 the start helper on unmarked steps
        var asks = 0;
        var pp = S("place", "InventoryChest", 1, "base");
        Check(AIChestSortPlan.Gate(pp, ChestStepKind.Place, new List<PlanStep>(), KindOf, () => { asks++; return null; }, out _) == AIChestSortPlan.GateDo.Run && asks == 0,
            "gate: an unmarked place runs unjudged here (its place goal's own check judges it: AIPlaces.ShareSkip)");
        var pc = new List<PlanStep> { S("craft", "InventoryChest", 1), S("place", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base") };
        var gs = AIChestSortPlan.Gate(pc[0], ChestStepKind.Craft, new List<PlanStep> { pc[1], pc[2] }, KindOf, () => AIChestSort.PlaceAllowed(Facts(true, true, 1)), out var gsd);
        Check(gs == AIChestSortPlan.GateDo.Skip && gsd != null && !gsd.Allow && pc[0].ChestSkip != null && pc[0].ChestSkip.IsCraft && pc[1].ChestSkip != null && pc[1].ChestSkip.IsSilent && pc[2].ChestSkip != null && pc[2].ChestSkip.IsSilent,
            $"gate: an unmarked craft judged again — an empty chest now: skipped, every later place marked ({Marks(pc)})");
        var pg = new List<PlanStep> { S("craft", "InventoryChest", 3), S("place", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base") };
        pg[1].ChestSkip = ChestSkipNote.Silent; pg[2].ChestSkip = ChestSkipNote.Silent;   // marked when the plan came; the base is full now
        var ga = AIChestSortPlan.Gate(pg[0], ChestStepKind.Craft, new List<PlanStep> { pg[1], pg[2] }, KindOf, () => AIChestSort.PlaceAllowed(Facts(false, true, 3)), out _);
        Check(ga == AIChestSortPlan.GateDo.Run && pg[0].Count == 1 && pg[1].ChestSkip == null && pg[2].ChestSkip != null && pg[2].ChestSkip.IsSilent, $"gate: judged again and allowed — craft 1, the later places re-marked: the first runs ({Marks(pg)})");

        // ---- 8-1 23: another item's craft, a step outside every base, the table not Live (17a)
        var p23 = new List<PlanStep> { S("craft", "WoodTable", 1), S("place", "WoodTable", 1, "base") };
        Check(AIChestSortPlan.Mark(p23, KindOf, Judge(true)) == null && Marks(p23) == "- -", "23 another item's craft / place: not asked, nothing marked");
        var p23b = new List<PlanStep> { S("craft", "InventoryChest", 2), S("place", "InventoryChest", 2, "tile:300,300") };
        var d23 = AIChestSortPlan.Mark(p23b, KindOf, (st, k, pl) => AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = false, Count = 2 }));
        Check(d23 != null && !d23.Checked && Marks(p23b) == "- -" && p23b[0].Count == 2, "23 outside every base: unchecked, nothing marked, the counts as given");
        var p17 = new List<PlanStep> { S("craft", "InventoryChest", 2), S("place", "InventoryChest", 2, "base") };
        var d17 = AIChestSortPlan.Mark(p17, KindOf, (st, k, pl) => { var f = Facts(true, true, 2); f.TableLive = false; return AIChestSort.PlaceAllowed(f); });
        Check(d17.Pass && !d17.Checked && Marks(p17) == "- -" && p17[0].Count == 2 && d17.Log.StartsWith("CHEST-PASS base:", StringComparison.Ordinal), "17a the table not Live: passed unchecked, nothing marked, CHEST-PASS words");
        var passLog = new ChestPassLog();
        Check(passLog.Pass("base") && !passLog.Pass("base") && passLog.Pass("out") && Once(passLog), "17a CHEST-PASS once per base until its table is Live, then armed again");

        // ---- 검수 C7: the repeat count at one base within 30 minutes
        var rep = new ChestSkipRepeat();
        int r1 = rep.Note("base", 0), r2 = rep.Note("base", 60000), r3 = rep.Note("out", 60000), r4 = rep.Note("base", AIChestSortPlan.RepeatMs + 1000);
        var skipBase = new ChestSkipNote(ChestPlaceEventKind.Skipped, isCraft: true, item: "InventoryChest", skipKind: ChestSkipKind.HasEmpty, emptyTotal: 8, emptyCoords: new[] { (0, 1) });
        string w4 = AIChestSort.FormatPlace(skipBase.WithRepeat(4));
        string w1 = AIChestSort.FormatPlace(skipBase.WithRepeat(1));
        Check(r1 == 1 && r2 == 2 && r3 == 1 && r4 == 2 && w4.StartsWith("craft InventoryChest 건너뜀(이 기지에서 30분 안 4번째) — 기지에 빈 상자 8개", StringComparison.Ordinal)
              && w1.StartsWith("craft InventoryChest 건너뜀 — 기지에 빈 상자 8개", StringComparison.Ordinal), $"C7 repeats counted per base in 30 min ({r1},{r2},{r3},{r4}); the words: '{w4}'");

        // ---- 8-1 15 host / test: the same skip, marked in the words
        var fh = Facts(true, false, 1); fh.Host = true; var dh = AIChestSort.PlaceAllowed(fh);
        Check(!dh.Allow && dh.Why.StartsWith("호스트 요청 — place InventoryChest 건너뜀", StringComparison.Ordinal) && dh.BaseId == "base", $"15 a host goal skipped the same, '호스트 요청': '{dh.Why}'");

        Review34();
        Wiring();
    }

    // 검수 review-k34 (tmp-rev34\probe scenes P1 · P3 and B3)
    static void Review34()
    {
        // A1 (probe P1): a Pass (the table not Live) is not held — the same goal asks again once the table is Live (one empty chest: skipped)
        var hold = new ChestPlaceHold(); object goal = new object(); int asked = 0;
        var fp = Facts(true, false, 2); fp.TableLive = false;
        var p1 = hold.Ask(goal, () => { asked++; return AIChestSort.PlaceAllowed(fp); });
        int backPass = hold.CountBack(goal, 2);
        var p2 = hold.Ask(goal, () => { asked++; return AIChestSort.PlaceAllowed(Facts(true, false, 2)); });
        var p3 = hold.Ask(goal, () => { asked++; return AIChestSort.PlaceAllowed(Facts(false, false, 2)); });
        Check(p1.Pass && !p1.Checked && backPass == 2 && asked == 2 && !p2.Allow && p2.Checked && ReferenceEquals(p2, p3) && hold.CountBack(goal, 2) == 0,
            $"A1 a Pass is asked again (asked {asked}); the judged skip is then held for the goal, the count back 0: '{p2.Why}'");

        // A2 (probe P3): a held Allow renews the base's '놓는 중' — B is skipped at 61 s; a mark lost to another member turns the held go into a skip
        var board = new ChestPlacingBoard();
        var fa = Facts(false, false, 1); var da = AIChestSort.PlaceAllowed(fa);
        board.Begin("base", "A", da.Group, 0);
        for (long t = 2000; t <= 60000; t += 2000) board.Begin("base", "A", da.Group, t);   // A's 2 s rechecks while it walks
        var fb = Facts(false, false, 1); fb.Placing = board.Others("base", "B", 61000); var db = AIChestSort.PlaceAllowed(fb);
        Check(da.Allow && !db.Allow && db.Why.Contains("다른 멤버가 이 기지에 상자 1개를 놓는 중"), $"A2 A's held go renews its mark every 2 s: B at 61 s is skipped ('{db.Why}')");
        var board2 = new ChestPlacingBoard();
        board2.Begin("base", "A", da.Group, 0);
        bool bBegan = board2.Begin("base", "B", -1, 61000);   // A's mark ran out (it did not renew); B's go took the base
        bool aRenew = board2.Begin("base", "A", da.Group, 62000);
        var lost = AIChestSortPlan.PlacingLost(da, "InventoryChest", false);
        var h2 = new ChestPlaceHold(); object g2 = new object(); h2.Ask(g2, () => da); h2.Put(g2, lost);
        Check(bBegan && !aRenew && !lost.Allow && lost.Checked && lost.Count == 0 && lost.BaseId == "base" && ReferenceEquals(h2.Held(g2), lost) && h2.CountBack(g2, 1) == 0
              && lost.Why == "place InventoryChest 건너뜀 — 다른 멤버가 이 기지에 상자를 놓는 중. 가방의 InventoryChest는 그대로 둠",
            $"A2 the renew finds B's mark → the held go becomes a skip (count 0): '{lost.Why}'");

        // D-K5b: T1 PlanTaken still keeps taken Wood out of TidyPlan; chest placement check itself is bag-independent (allows when full regardless of bag).
        var ended = new List<PlanStep> { S("take", "Wood", 30, "chest:-2,0"), S("craft", "WoodTable", 1) };
        var taken = AIShareRules.PlanTaken(ended); var none = new List<PlanStep>();
        var protectedRow = new TidyBagNeeds(none, null, taken).Row("Wood", ShareKind.Block, 30, 0, out _);
        var unprotectedRow = new TidyBagNeeds(none, null, null).Row("Wood", ShareKind.Block, 30, 0, out _);
        var withKeep = AIShareRules.TidyPlan(new List<TidyItem> { protectedRow }, null);
        var noKeep = AIShareRules.TidyPlan(new List<TidyItem> { unprotectedRow }, null);
        var fullWood = new List<SortChest> { Chest("chest:InventoryChest@0,1", 0, ("Wood", 9999)) };
        ChestPlaceDecision Want(List<TidyPut> puts) => AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = true, TableLive = true, BaseId = "base", Count = 1, Chests = fullWood,
            Want = AIChestSort.WantOf(null, puts.ConvertAll(p => new ChestWant { Item = p.Item, N = p.Put, Group = ChestGroup.Block, Stack = 9999 })) });
        var dKeep = Want(withKeep); var dNo = Want(noKeep);
        Check(withKeep.Count == 0 && noKeep.Count == 1 && dKeep.Allow && dNo.Allow
              && Src("AIPlanner.ChestSort.cs").Contains("AIShare.ChestCraftCheck(server, player, st, places, rest, true) : AIShare.ChestPlaceStepCheck(server, player, st, rest, true)"),
            "D-K5b: PlanTaken still protects taken Wood from TidyPlan; chest place check is bag-independent and allows when all unclassified chests are full");

        // B3: a shape of chests allowed → one tile; the goal ends once one is down
        var pass = AIChestSort.PlaceAllowed(fp);
        Check(AIChestSortPlan.ShapeOne(da) && !AIChestSortPlan.ShapeOne(pass) && !AIChestSortPlan.ShapeOne(db) && !AIChestSortPlan.ShapeOne(null)
              && AIChestSortPlan.OneOfShape("InventoryChest") == "InventoryChest 1개 놓음 — 상자는 한 목표에 1개만(모양의 나머지 칸은 놓지 않음)",
            "B3 a shape of chests: one tile only when a judged go is held (a Pass or a skip: as before / skipped)");
    }
    static bool Once(ChestPassLog pl) { pl.Live("base"); return pl.Pass("base"); }

    // ---- 8-1 42 · 7-1 (끔 동등): every hook behind ChestSortActive, read from the sources
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j >= 0 && j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }
    static void Wiring()
    {
        string dec = Src("AIDecisions.cs"), share = Src("AIShare.ChestSort.cs"), plan = Src("AIPlanner.ChestSort.cs"), places = Src("AIPlaces.cs"), planner = Src("AIPlanner.cs"),
            goals = Src("AIGoals.cs"), cmds = Src("AIBody.Commands.cs"), abase = Src("AIBase.cs"), place = Src("AIPlace.cs"), pshare = Src("AIPlanner.Share.cs"),
            chat = Src("AIPlayerSpikeMod.Chat.cs"), helper = Src("AIChestSortBase.cs");
        // 2026-11-17 기본 켬(사용자 결정, 합본): the switch is chestsort.off — no file = on, the off file wins (was chestsort.on, default off)
        Check(dec.Contains("public static bool ChestSortActive => ChestSort;") && dec.Contains("File.Exists(Path.Combine(Dir, ChestSortOffFile))")
              && dec.Contains("ChestSortOffFile = \"chestsort.off\"") && dec.Contains("bool chsOn = !chsOff;") && !dec.Contains("\"chestsort.on\"")
              && dec.Contains("!chsOn ? (_chestSortSaid == null ? null") && dec.Contains("return !File.Exists(Path.Combine(Dir, ChestSortOffFile));"),
            "7-1 the switch: chestsort.off (기본 켬); the same switch controls the first file read and subsequent snapshots");
        // every public entry of the game side returns 'as before' first when not active
        foreach (var head in new[] { "public static ChestSortScope SortScope(", "public static ChestPlaceDecision ChestPlaceCheck(", "public static ChestPlaceDecision ChestCraftCheck(",
            "public static ChestPlaceDecision ChestPlaceStepCheck(", "public static ChestPlaceDecision ChestPlaceCheckAt(", "public static void ChestPlacingBegin(", "public static void ChestPlaced(",
            "public static void ChestTaken(", "public static bool ChestPlacingRenew(", "public static bool ChestPrepPlaceOk(", "public static bool ChestPrepPlaceTaken(", "public static bool ChestPrepCraftOk(", "private static ChestPlaceDecision Judge(" })
        {
            string b = Body(share, head);
            Check(b.Length > 0 && b.IndexOf("ChestSortActive", StringComparison.Ordinal) >= 0 && b.IndexOf("ChestSortActive", StringComparison.Ordinal) < 400, $"42 {head.Trim()} … returns as before when not active");
        }
        foreach (var head in new[] { "private static ChestPlaceDecision ChestMarkPlan(", "private static void ChestMarkTaken(", "private static bool ChestStepGate(", "private static bool ChestFirstSkip(" })
        {
            string b = Body(plan, head);
            Check(b.Length > 0 && b.IndexOf("AITestSwitches.ChestSortActive", StringComparison.Ordinal) >= 0 && b.IndexOf("AITestSwitches.ChestSortActive", StringComparison.Ordinal) < 400, $"42 {head.Trim()} … nothing when not active");
        }
        // the call sites
        string skip = Body(places, "private static string ShareSkip("), chestSkip = Body(places, "private static string ChestSkip(");
        int csAt = skip.IndexOf("if (chestSort) { string cs = ChestSkip(server, player, g, t);", StringComparison.Ordinal);
        Check(skip.Contains("bool chestSort = AITestSwitches.ChestSortActive;") && skip.Contains("if (g == null || t == null || t.Shape != null) return null;")
              && skip.Contains("if (chestSort && g != null && t != null && t.Shape != null) return ChestSkip(")
              && csAt > 0 && csAt < skip.IndexOf("AIShareBoard.PlaceCheck(", StringComparison.Ordinal) && skip.Contains("if (chestSort && t != null) { int cb = s.ChestHold.CountBack(g, s.ShareCount0); if (cb >= 1 && g.count > cb) g.count = cb; }") && skip.Contains("AIShareBoard.PlaceCheck(kind, s.ShareCount0, IsSharedBaseFacility(server, g.item), host,")
              && chestSkip.Contains("s.ChestHold.Ask(g, () => AIShare.ChestPlaceCheck(server, player, g, t.Center.x, t.Center.y))"),
            "3-2 · 3-5 ShareSkip: the chest check before the station check (B9: Target → ChestPlaceCheck → PlaceCheck), held per goal, a shape too — all behind chestSort; the old lines as they were");
        Check(chestSkip.Contains("if (held == null || now - s.ChestAskAt >= 2f)") && chestSkip.Contains("else if (!placedAny && !AIShare.ChestPlacingRenew(cd))")
              && chestSkip.Contains("s.ChestHold.Put(g, lost);") && chestSkip.Contains("return placedAny ? AIChestSortPlan.OneOfShape(g.item.ToString()) : null;")
              && places.Contains("if (ChestSkip(server, player, g, t) != null) return res;") && places.Contains("if (AIChestSortPlan.ShapeOne(s.ChestHold.Held(g)) && order.Count > 1) order = order.GetRange(0, 1);"),
            "review-k34 A1 · A2 · B3 wiring: a Pass asked again every 2 s; a held go renews its mark and turns into a skip when it is lost; a chest shape: one tile, then the goal ends");
        // review-k34b N1: the place goal's chest skill start renews the held go's mark once more; lost → the skill fails, the held decision is that skip
        string skStart = Body(place, "public override bool Start(World server, Entity player, float now)"), css = Body(places, "internal static bool ChestSkillStart(out string why)");
        Check(skStart.Contains("if (!Judged && AITestSwitches.ChestSortActive && AIBrain.Goal.kind == GoalKind.Place && AIBase.IsChestItem(server, _item) && !AIPlaceGoal.ChestSkillStart(out string renewWhy)) { Status = SkillStatus.Failed; Reason = renewWhy; return false; }")
              && skStart.IndexOf("AIPlaceGoal.ChestSkillStart(", StringComparison.Ordinal) > skStart.IndexOf("if (!Pick(server, player, out string why))", StringComparison.Ordinal)
              && css.Contains("if (held == null || !held.Checked || !held.Allow || AIShare.ChestPlacingRenew(held)) return true;") && css.Contains("s.ChestHold.Put(g, lost);") && css.Contains("why = lost.Why;"),
            "review-k34b N1: a place goal's chest skill start renews the base's mark (a long skill keeps it); lost to another member → the skill fails, the goal ends skipped");
        Check(planner.Contains("var chestMarks = steps != null ? ChestMarkPlan(server, player, steps) : null;") && planner.IndexOf("ChestMarkTaken(chestMarks);", StringComparison.Ordinal) > planner.IndexOf("S.Plan.Set(src, steps);", StringComparison.Ordinal) && planner.IndexOf("ChestMarkPlan(server, player, steps)", StringComparison.Ordinal) < planner.IndexOf("reject = CheckReason(", StringComparison.Ordinal)
              && planner.Contains("AIChestSortPlan.FirstPassed(steps, AITestSwitches.ChestSortActive) ? null : CheckGoal(server, player, steps[0], steps[0].Count)")
              && planner.IndexOf("if (ChestFirstSkip(server, player, now))", StringComparison.Ordinal) < planner.IndexOf("if (AIPlanReceive.After(recheck) == AIPlanReceive.Branch.Hold)", StringComparison.Ordinal)
              && planner.IndexOf("if (ChestFirstSkip(server, player, now))", StringComparison.Ordinal) > planner.IndexOf("if (deferFirst)", StringComparison.Ordinal),
            "3-6 Apply: marks before CheckReason · P1 · P2, a marked step 1 not checked, its skip after the lock branch and before the salvage branch");
        Check(PlannerStartScene.Run("next", "chest") == "advance share defer-store chest-store"
              && PlannerStartScene.Run("moved", "chest") == "share defer-store chest-store"
              && PlannerStartScene.Run("current", "chest") == "chest-store",
            "3-6 2 the chest gate at all three starts runs before the goal check; new and moved steps apply the leave deposit first");
        Check(Body(pshare, "private static List<PlanStep> WalkSteps(").Contains("AIChestSortPlan.OutOfWalk(st, chestSort)") && pshare.Contains("bool chestSort = AITestSwitches.ChestSortActive;"),
            "재검수 B'10: WalkSteps leaves the marked steps out (only when active)");
        Check(goals.Contains("if (AITestSwitches.ChestSortActive && !HostChestOk(server, player, item, ref n, true, null)) return;")
              && goals.Contains("if (AITestSwitches.ChestSortActive && !HostChestOk(server, player, item, ref n, false, wh)) return;"),
            "N2 the host's /ai goal 만들기 · place of a chest: checked only when active");
        Check(cmds.Contains("if (AITestSwitches.ChestSortActive && !TestChestOk(server, player, cid, true, null)) break;") && cmds.Contains("if (AITestSwitches.ChestSortActive && !TestChestOk(server, player, pid, false,"),
            "3-2 the test commands /ai craft · /ai place: checked only when active");
        Check(abase.Contains("if (AIShare.ChestPrepPlaceOk(server, player, ci))   // 상자분류정리 K3 3-7 2") && abase.Contains("if (AITestSwitches.ChestSortActive && !AIShare.ChestPrepCraftOk(server, player, ci, AIBrain.Goal.where)) return ObjectID.None;"),
            "3-7 the store goal's chest path: the place line and the craft target asked (true / as before when not active)");
        // 3-7 2 (HEAD 지시 2026-11-15): offering the chest path's place line (or keeping its craft target) only checks — the '놓는 중 1개' mark
        // begins only when the line is taken (the place skill's start under a store goal), asked again there; skipped then: the skill fails
        string offer = Body(share, "public static bool ChestPrepPlaceOk("), craftT = Body(share, "public static bool ChestPrepCraftOk("), taken = Body(share, "public static bool ChestPrepPlaceTaken(");
        string pstart = Body(place, "public override bool Start(World server, Entity player, float now)");
        int takenAt = pstart.IndexOf("AIShare.ChestPrepPlaceTaken(server, player, _item, out string chestWhy)", StringComparison.Ordinal);
        Check(offer.Length > 0 && !offer.Contains("ChestPlacingBegin(") && craftT.Length > 0 && !craftT.Contains("ChestPlacingBegin(")
              && taken.Contains("ChestTaken(d);") && taken.Contains("if (d.Allow) return true;") && taken.Contains("why = d.Why;")
              && pstart.Contains("if (!Judged && AITestSwitches.ChestSortActive && AIBrain.Goal.kind == GoalKind.Store && !AIShare.ChestPrepPlaceTaken(") && takenAt > 0
              && takenAt > pstart.IndexOf("if (!Pick(server, player, out string why))", StringComparison.Ordinal) && pstart.Contains("{ Status = SkillStatus.Failed; Reason = chestWhy; return false; }"),
            "3-7 2 the chest path's place line: offering it checks only (no placing mark); taken (PlaceSkill.Start under a store goal) it is asked again — allowed: the mark begins, skipped: the skill fails with the words");
        // the Core side of it: a check alone leaves the board free for another member; only Begin holds the base
        var board = new ChestPlacingBoard();
        var fOffer = Facts(false, false, 1); fOffer.Placing = board.Others("base", "Gemini", 0);
        var dOffer = AIChestSort.PlaceAllowed(fOffer);
        bool freeAfterOffer = board.Others("base", "Gemini", 1000) == 0;
        board.Begin("base", "Claude", dOffer.Group, 2000);
        var fOther = Facts(false, false, 1); fOther.Placing = board.Others("base", "Gemini", 3000);
        var dOther = AIChestSort.PlaceAllowed(fOther);
        Check(dOffer.Allow && freeAfterOffer && !dOther.Allow && dOther.Empty == 1 && dOther.Why.Contains("다른 멤버가 이 기지에 상자 1개를 놓는 중"),
            $"3-7 2 · 검수 B8: an offered line (a check) leaves another member's place free; the taken one (Begin) blocks another member in the same base: '{dOther.Why}'");
        string modAll = Body(Src("AIPlayerSpikeMod.cs"), "internal static void DisposeAll(");
        Check(modAll.Contains("AIShare.Clear();") && modAll.Contains("AIShare.ChestSortClear();")
              && modAll.IndexOf("AIShare.Clear();", StringComparison.Ordinal) < modAll.IndexOf("AIShare.ChestSortClear();", StringComparison.Ordinal)
              && modAll.IndexOf("AIShare.ChestSortClear();", StringComparison.Ordinal) < modAll.IndexOf("LeaveGroupEnd(reason);", StringComparison.Ordinal)
              && Body(share, "public static void ChestSortClear(").Contains("ChestPlacingBoard.Shared.Clear(); ChestSkipRepeat.Shared.Clear(); ChestPassLog.Shared.Clear();"),
            "leaving the world clears the static tables (placing marks, skip repeats, CHEST-PASS) beside AIShare.Clear before LeaveGroupEnd");
        Check(place.Contains("if (ch != null && AITestSwitches.ChestSortActive) { var ct = AIBody.TileOf(ch.pos); AIShare.ChestPlaced(ct.x, ct.y); }"), "2-3 the placed chest ends the base's placing mark (only when active)");
        Check(chat.Contains("case \"상자\":") && chat.Contains("if (!AITestSwitches.ChestSortActive) goto default;"), "/ai 상자 놓기: a host command; off: the default branch as before (no new words)");
        // the basestock reads in one thin helper (a rebase on the changed basestock conflicts there only)
        bool thin = helper.Contains("AIShare.BaseAt(") && helper.Contains("AIShare.BaseChestRows()") && helper.Contains("AIBaseStockReader.State.Get(");
        foreach (var s in new[] { share, plan, Src("Core/AIChestSortPlan.cs") })
            if (s.Contains("BaseChestRows(") || s.Contains("AIBaseStockReader") || s.Contains("KnownChests(") || s.Contains("AIShareBases.InBase(") || s.Contains("BaseAt(") && !s.Contains("AIChestSortBase.BaseAt(")) thin = false;
        Check(thin, "the base stock reads (InBase, the table's rows, Live / Stale) only in AIChestSortBase");
        // the brief and the report builders are not touched (6장: K6's; the LLM reads the same text when off)
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Check(!Src("AIShare.Tidy.cs").Contains("AIChestSort.") && !share.Contains("RuleLine(") && !Src("Core/AIChestSort.cs").Contains("RuleLine(") && !brief.Contains("chestsort"),
            "6장 K3 adds no report rule line and brief.md names no internal switch (rules live in brief.md)");
    }
}
