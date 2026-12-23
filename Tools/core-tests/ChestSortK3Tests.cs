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
    static ChestPlaceFacts Facts(bool otherPlacing, ChestStepKind step = ChestStepKind.Place) =>
        new ChestPlaceFacts { IsChest = true, InBase = true, BaseId = "base", Step = step, Placing = otherPlacing ? 1 : 0 };
    // the base of a place step for a member standing in `stands` (AIShare.ChestPlaceBase): tile:200,0 the outpost, here / base where it stands, else none
    static string BaseOf(PlanStep st, string stands) => st.Where == "tile:200,0" ? "out" : st.Where == null || st.Where == "here" || st.Where == "base" ? stands : "";
    static string BaseOf(PlanStep st) => BaseOf(st, "base");
    // the gate of step i for member Me standing in the main base: a craft judged at the base of its place, on the board at nowMs (AIShare.ChestCraftCheck)
    static AIChestSortPlan.GateDo Gate(IList<PlanStep> l, int i, ChestPlacingBoard board, long nowMs = 1000, int bag = 0, List<string> asked = null) =>
        AIChestSortPlan.Gate(l, i, KindOf, () => bag, place =>
        {
            string b = BaseOf(place); asked?.Add(b);
            return AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = b != "", BaseId = b, Step = ChestStepKind.Craft, Placing = board.Others(b, "Me", nowMs) });
        }, out _);
    // a place goal's own check at its start, for a member standing in `stands` (AIPlaces.ShareSkip)
    static bool PlaceGoes(PlanStep st, ChestPlacingBoard board, string stands) => AIChestSort.PlaceAllowed(Facts(board.Others(BaseOf(st, stands), "Me", 1000) > 0)).Allow;
    static ChestPlacingBoard Busy(string baseId) { var b = new ChestPlacingBoard(); if (baseId != null) b.Begin(baseId, "Other", -1, 0); return b; }
    static string Marks(IList<PlanStep> l) => string.Join(" ", new List<PlanStep>(l).ConvertAll(s => s.ChestSkip == null ? "-" : s.ChestSkip.IsSilent ? "skip" : "SKIP"));

    public static void Run()
    {
        const AIChestSortPlan.GateDo Go = AIChestSortPlan.GateDo.Run, Skip = AIChestSortPlan.GateDo.Skip;
        // ---- 8-1 20 (#116 form, 검수 B1): take Wood → craft chest 2 → place chest 2 base, another member placing at the base when the craft starts
        var p20 = new List<PlanStep> { S("take", "Wood", 10, "chest:-2,0"), S("craft", "InventoryChest", 2), S("place", "InventoryChest", 2, "base") };
        var asked = new List<string>();
        var w20 = Gate(p20, 0, Busy("base"), asked: asked); var g20 = Gate(p20, 1, Busy("base"), asked: asked);
        Check(w20 == Go && g20 == Skip && asked.Count == 1 && asked[0] == "base", $"20 judged once, when the craft starts, at the base of its place ({string.Join(",", asked)})");
        Check(Marks(p20) == "- SKIP -" && p20[1].ChestSkip.Step == ChestStepKind.Craft
              && AIChestSort.FormatPlace(p20[1].ChestSkip) == "craft InventoryChest 건너뜀 — 다른 멤버가 이 기지에 상자를 놓는 중. 재료는 그대로 둠", $"20 the craft alone is passed over, with its words ({Marks(p20)})");
        Check(!AIChestSortPlan.OutOfWalk(p20[0], true) && AIChestSortPlan.OutOfWalk(p20[1], true) && !AIChestSortPlan.OutOfWalk(p20[2], true) && !AIChestSortPlan.OutOfWalk(p20[1], false),
            "20 재검수 B'10: the marked step is out of the material walk, the others stay (only when active)");
        Check(Gate(p20, 1, Busy(null)) == Skip && AIChestSortPlan.After(true) == AIPlanShare.SoftNext.NextStep && AIChestSortPlan.After(false) != AIPlanShare.SoftNext.NextStep,
            "22 a marked step is passed over by its mark (not judged again): the next step, and at the last one the plan's done end");
        Check(Gate(p20, 2, Busy(null)) == Skip && p20[2].ChestSkip.IsSilent && AIChestSort.FormatPlace(p20[2].ChestSkip) == "", $"22 its place starts with no chest in the bag: passed over without words ({Marks(p20)})");

        // ---- 8-1 21: nobody else placing → the plan as given: every step runs, no count changed
        var p21 = new List<PlanStep> { S("craft", "InventoryChest", 3), S("place", "InventoryChest", 2, "base"), S("place", "InventoryChest", 1, "tile:3,3"), S("store", "Wood", 0, "base") };
        bool all21 = true; for (int i = 0; i < p21.Count; i++) all21 &= Gate(p21, i, Busy(null)) == Go;
        Check(all21 && Marks(p21) == "- - - -" && p21[0].Count == 3 && p21[1].Count == 2 && p21[2].Count == 1, $"21 allowed: craft 3 and both places as given ({Marks(p21)})");

        // ---- a place held back at the main base leaves the outpost's place alone
        var pTwo = new List<PlanStep> { S("place", "InventoryChest", 1, "base"), S("goto", null, 1, "tile:200,0"), S("place", "InventoryChest", 1, "here") };
        var mainBusy = Busy("base");
        Check(Gate(pTwo, 0, mainBusy) == Go && Gate(pTwo, 2, mainBusy) == Go && Marks(pTwo) == "- - -" && !PlaceGoes(pTwo[0], mainBusy, "base") && PlaceGoes(pTwo[2], mainBusy, "out"),
            "a place passed over at the main base marks no other step: the outpost's place runs");

        // ---- judged when the step starts, not when the plan came
        var pLate = new List<PlanStep> { S("gather", "Wood", 10), S("craft", "InventoryChest", 1), S("place", "InventoryChest", 1, "base") };
        var late = Busy("base");
        Check(late.Others("base", "Me", 1000) == 1 && Marks(pLate) == "- - -" && Gate(pLate, 1, late, AIChestSort.PlacingMs + 1) == Go && Marks(pLate) == "- - -",
            "another member was placing when the plan came, the base is free when the craft starts: the craft and its place run");

        // ---- a craft held back: each place looks at the bag when it starts
        var pb = new List<PlanStep> { S("craft", "InventoryChest", 2), S("place", "InventoryChest", 1, "base"), S("goto", null, 1, "tile:200,0"), S("place", "InventoryChest", 1, "here") };
        bool b0 = Gate(pb, 0, mainBusy, bag: 1) == Skip, b1 = Gate(pb, 1, mainBusy, bag: 1) == Go && !PlaceGoes(pb[1], mainBusy, "base"), b3 = Gate(pb, 3, mainBusy, bag: 1) == Go && PlaceGoes(pb[3], mainBusy, "out");
        Check(b0 && b1 && b3 && Marks(pb) == "SKIP - - -", $"a chest in the bag, the craft and the main base's place held back: the outpost's place runs with it ({Marks(pb)})");
        var pc = new List<PlanStep> { S("craft", "InventoryChest", 1), S("place", "InventoryChest", 1, "base"), S("craft", "InventoryChest", 1), S("place", "InventoryChest", 1, "tile:200,0") };
        bool c0 = Gate(pc, 0, mainBusy) == Skip, c1 = Gate(pc, 1, mainBusy) == Skip, c2 = Gate(pc, 2, mainBusy) == Go, c3 = Gate(pc, 3, mainBusy) == Go;
        Check(c0 && c1 && c2 && c3 && Marks(pc) == "SKIP skip - -", $"a craft held back with none in the bag: its place goes without words, the next craft and its place run ({Marks(pc)})");

        // ---- a craft is held back only when the base of its place is known
        var pHere = new List<PlanStep> { S("craft", "InventoryChest", 1), S("goto", null, 1, "tile:200,0"), S("place", "InventoryChest", 1, "here") };
        var pBase = new List<PlanStep> { S("craft", "InventoryChest", 1), S("goto", null, 1, "tile:200,0"), S("place", "InventoryChest", 1, "base") };
        var pTile = new List<PlanStep> { S("craft", "InventoryChest", 1), S("goto", null, 1, "tile:200,0"), S("place", "InventoryChest", 1, "tile:200,0") };
        var pStay = new List<PlanStep> { S("craft", "InventoryChest", 1), S("craft", "WoodTable", 1), S("place", "InventoryChest", 1, "here") };
        var pOnly = new List<PlanStep> { S("craft", "InventoryChest", 1), S("place", "WoodTable", 1, "base") };
        var known = new List<string>();
        bool k1 = Gate(pHere, 0, mainBusy, asked: known) == Go && Gate(pBase, 0, mainBusy, asked: known) == Go && Gate(pOnly, 0, mainBusy, asked: known) == Go && known.Count == 0;
        bool k2 = Gate(pTile, 0, mainBusy, asked: known) == Go && Gate(pTile, 0, Busy("out"), asked: known) == Skip && Gate(pStay, 0, mainBusy, asked: known) == Skip;
        Check(k1 && k2 && string.Join(",", known) == "out,out,base", $"here / base after a move, or no place: the craft is not judged; a tile, or here with no move between: judged at that base ({string.Join(",", known)})");

        // ---- a take is no chest step: it runs, its place is judged by its own check
        var pt = new List<PlanStep> { S("take", "InventoryChest", 1, "base"), S("place", "InventoryChest", 1, "base") };
        Check(Gate(pt, 0, mainBusy) == Go && Gate(pt, 1, mainBusy, bag: 1) == Go && Marks(pt) == "- -" && !PlaceGoes(pt[1], mainBusy, "base"), "a take before a held-back place runs; the chest stays in the bag");

        // ---- 8-1 23: another item's craft, a step outside every base
        var p23 = new List<PlanStep> { S("craft", "WoodTable", 1), S("place", "WoodTable", 1, "base") }; var asked23 = new List<string>();
        Check(Gate(p23, 0, Busy("base"), asked: asked23) == Go && asked23.Count == 0 && Marks(p23) == "- -", "23 another item's craft / place: not asked, nothing marked");
        var p23b = new List<PlanStep> { S("craft", "InventoryChest", 2), S("place", "InventoryChest", 2, "tile:300,300") };
        Check(Gate(p23b, 0, Busy("base")) == Go && Marks(p23b) == "- -" && p23b[0].Count == 2, "23 outside every base: unchecked, nothing marked, the counts as given");

        Placing();

        // ---- 검수 C7: the repeat count at one base within 30 minutes
        var rep = new ChestSkipRepeat();
        int r1 = rep.Note("base", 0), r2 = rep.Note("base", 60000), r3 = rep.Note("out", 60000), r4 = rep.Note("base", AIChestSortPlan.RepeatMs + 1000);
        var skipBase = new ChestSkipNote(ChestPlaceEventKind.Skipped, step: ChestStepKind.Craft, item: "InventoryChest");
        string w4 = AIChestSort.FormatPlace(skipBase.WithRepeat(4));
        string w1 = AIChestSort.FormatPlace(skipBase.WithRepeat(1));
        Check(r1 == 1 && r2 == 2 && r3 == 1 && r4 == 2 && w4.StartsWith("craft InventoryChest 건너뜀(이 기지에서 30분 안 4번째) — 다른 멤버가", StringComparison.Ordinal)
              && w1.StartsWith("craft InventoryChest 건너뜀 — 다른 멤버가", StringComparison.Ordinal), $"C7 repeats counted per base in 30 min ({r1},{r2},{r3},{r4}); the words: '{w4}'");

        Review34();
        Wiring();
    }

    // ---- 2-3 how long a member's '놓는 중' holds the base
    static void Placing()
    {
        // two chests in one goal: the mark goes on after the first, ends with the last
        var b = new ChestPlacingBoard(); b.Begin("base", "A", -1, 0);
        int first = b.Placed("base", "A", 50_000, more: true);
        bool held = !b.Begin("base", "B", -1, 61_000) && b.Others("base", "B", 109_000) == 1;
        b.Placed("base", "A", 100_000);
        Check(first == -1 && held && b.Begin("base", "B", -1, 100_001), "2-3 one of two chests placed: no other member gets in between, 60 s from that one; after the last the base is free");
        var lost = AIChestSortPlan.PlacingLost(AIChestSort.PlaceAllowed(Facts(false)), "InventoryChest", false, 1, 2);
        Check(lost.Why == "place InventoryChest 건너뜀(2개 중 1개 놓음) — 다른 멤버가 이 기지에 상자를 놓는 중. 가방의 InventoryChest는 그대로 둠", $"2-3 a skip after some are down says how many: '{lost.Why}'");

        // between the goals: the mark goes on while the plan's next chest step is a place at that base
        var plan = new List<PlanStep> { S("craft", "InventoryChest", 1), S("take", "Wood", 1, "base"), S("place", "InventoryChest", 1, "base"), S("craft", "InventoryChest", 1), S("place", "InventoryChest", 1, "tile:200,0") };
        bool Next(int from, IList<PlanStep> l = null) => AIChestSortPlan.PlacesNextAt("base", l ?? plan, from, KindOf, BaseOf);
        Check(Next(1) && Next(2) && !Next(3) && !Next(4) && !Next(0, new List<PlanStep>()),
            "2-3 kept on the way from the craft to its place; ended with no chest placed there next (another craft or base first, the plan over, held or replaced)");
        var e = new ChestPlacingBoard(); e.Begin("base", "A", -1, 0);
        string at0 = e.BaseOf("A", 1000); bool none = e.End("B"), still = e.Others("base", "B", 1000) == 1, ended = e.End("A");
        Check(at0 == "base" && !none && still && ended && e.BaseOf("A", 1000) == null && e.Begin("base", "B", -1, 1000), "2-3 a mark ended with no chest placed frees the base at once; only its own member's goes");
        e.Begin("out", "B", -1, 2000);
        Check(e.BaseOf("B", 2000) == "out" && e.Others("base", "A", 2000) == 0, "2-3 one member places at one base: its mark moves with it");
        Check(Body(Src("AIShare.cs"), "public static void Withdraw(string member)").Contains("ChestPlacingEnd(member);") && Body(Src("AIShare.ChestSort.cs"), "internal static void ChestPlacingEnd(string member)").Contains("ChestPlacingBoard.Shared.End(member)"),
            "2-3 a member that leaves the world takes its mark with it (AIShare.Withdraw)");
    }

    // 검수 review-k34 (tmp-rev34\probe scenes P1 · P3 and B3)
    static void Review34()
    {
        // A1: only a judged decision is held — an unchecked one (outside every base) is asked again
        var hold = new ChestPlaceHold(); object goal = new object(); int asked = 0;
        var p1 = hold.Ask(goal, () => { asked++; return new ChestPlaceDecision(); });
        var p2 = hold.Ask(goal, () => { asked++; return AIChestSort.PlaceAllowed(Facts(true)); });
        var p3 = hold.Ask(goal, () => { asked++; return AIChestSort.PlaceAllowed(Facts(false)); });
        Check(!p1.Checked && asked == 2 && !p2.Allow && p2.Checked && ReferenceEquals(p2, p3), $"A1 an unchecked decision is asked again (asked {asked}); the judged skip is then held for the goal: '{p2.Why}'");

        // A2 (probe P3): a held Allow renews the base's '놓는 중' — B is skipped at 61 s; a mark lost to another member turns the held go into a skip
        var board = new ChestPlacingBoard();
        var da = AIChestSort.PlaceAllowed(Facts(false));
        board.Begin("base", "A", -1, 0);
        for (long t = 2000; t <= 60000; t += 2000) board.Begin("base", "A", -1, t);   // A's 2 s rechecks while it walks
        var db = AIChestSort.PlaceAllowed(Facts(board.Others("base", "B", 61000) > 0));
        Check(da.Allow && !db.Allow, $"A2 A's held go renews its mark every 2 s: B at 61 s is skipped ('{db.Why}')");
        var board2 = new ChestPlacingBoard();
        board2.Begin("base", "A", -1, 0);
        bool bBegan = board2.Begin("base", "B", -1, 61000);   // A's mark ran out (it did not renew); B's go took the base
        bool aRenew = board2.Begin("base", "A", -1, 62000);
        var lost = AIChestSortPlan.PlacingLost(da, "InventoryChest", false);
        var h2 = new ChestPlaceHold(); object g2 = new object(); h2.Ask(g2, () => da); h2.Put(g2, lost);
        Check(bBegan && !aRenew && !lost.Allow && lost.Checked && lost.BaseId == "base" && ReferenceEquals(h2.Held(g2), lost)
              && lost.Why == "place InventoryChest 건너뜀 — 다른 멤버가 이 기지에 상자를 놓는 중. 가방의 InventoryChest는 그대로 둠",
            $"A2 the renew finds B's mark → the held go becomes a skip: '{lost.Why}'");

        // D-K5b: T1 PlanTaken keeps taken Wood out of TidyPlan
        var ended = new List<PlanStep> { S("take", "Wood", 30, "chest:-2,0"), S("craft", "WoodTable", 1) };
        var taken = AIShareRules.PlanTaken(ended); var none = new List<PlanStep>();
        var protectedRow = new TidyBagNeeds(none, null, taken).Row("Wood", ShareKind.Block, 30, 0, out _);
        var unprotectedRow = new TidyBagNeeds(none, null, null).Row("Wood", ShareKind.Block, 30, 0, out _);
        var withKeep = AIShareRules.TidyPlan(new List<TidyItem> { protectedRow }, null);
        var noKeep = AIShareRules.TidyPlan(new List<TidyItem> { unprotectedRow }, null);
        Check(withKeep.Count == 0 && noKeep.Count == 1, "D-K5b: PlanTaken keeps the Wood a plan took out of TidyPlan");
    }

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
            "public static ChestPlaceDecision ChestPlaceCheckAt(", "public static void ChestPlaced(",
            "public static void ChestTaken(", "public static bool ChestPrepPlaceOk(", "public static bool ChestPrepPlaceTaken(", "public static bool ChestPrepCraftOk(", "private static ChestPlaceDecision Judge(" })
        {
            string b = Body(share, head);
            Check(b.Length > 0 && b.IndexOf("ChestSortActive", StringComparison.Ordinal) >= 0 && b.IndexOf("ChestSortActive", StringComparison.Ordinal) < 400, $"42 {head.Trim()} … returns as before when not active");
        }
        foreach (var head in new[] { "private static bool ChestStepBlocked(", "private static bool ChestFirstSkip(", "private static void TickChestPlacing(" })
        {
            string b = Body(plan, head);
            Check(b.Length > 0 && b.IndexOf("AITestSwitches.ChestSortActive", StringComparison.Ordinal) >= 0 && b.IndexOf("AITestSwitches.ChestSortActive", StringComparison.Ordinal) < 400, $"42 {head.Trim()} … nothing when not active");
        }
        // the call sites
        string skip = Body(places, "private static string ShareSkip("), chestSkip = Body(places, "private static string ChestSkip(");
        int csAt = skip.IndexOf("if (chestSort) { string cs = ChestSkip(server, player, g, t);", StringComparison.Ordinal);
        Check(skip.Contains("bool chestSort = AITestSwitches.ChestSortActive;") && skip.Contains("if (g == null || t == null || t.Shape != null) return null;")
              && skip.Contains("if (chestSort && g != null && t != null && t.Shape != null) return ChestSkip(")
              && csAt > 0 && csAt < skip.IndexOf("AIShareBoard.PlaceCheck(", StringComparison.Ordinal) && skip.Contains("AIShareBoard.PlaceCheck(kind, s.ShareCount0, IsSharedBaseFacility(server, g.item), host,")
              && chestSkip.Contains("s.ChestHold.Ask(g, () => AIShare.ChestPlaceCheck(server, g, t.Center.x, t.Center.y))"),
            "3-2 · 3-5 ShareSkip: the chest check before the station check (B9: Target → ChestPlaceCheck → PlaceCheck), held per goal, a shape too — all behind chestSort; the old lines as they were");
        Check(chestSkip.Contains("if (held == null || now - s.ChestAskAt >= 2f)") && chestSkip.Contains("else if (cd.Allow && ChestsLeft(server, player, g, t) && !AIShare.ChestPlacingRenew(cd))")
              && chestSkip.Contains("s.ChestHold.Put(g, cd);") && !chestSkip.Contains("g.count =") && !skip.Contains("ChestHold.CountBack(")
              && places.Contains("if (ChestSkip(server, player, g, t) != null) return res;") && !places.Contains("order.GetRange(0, 1)"),
            "review-k34 A1 · A2 wiring: asked again every 2 s; a held go renews its mark while chests are left and turns into a skip when it is lost; the count and a shape's tiles stay as asked");
        // review-k34b N1: the place goal's chest skill start renews the held go's mark once more; lost → the skill fails, the held decision is that skip
        string skStart = Body(place, "public override bool Start(World server, Entity player, float now)"), css = Body(places, "internal static bool ChestSkillStart(out string why)");
        Check(skStart.Contains("if (!Judged && AITestSwitches.ChestSortActive && AIBrain.Goal.kind == GoalKind.Place && AIBase.IsChestItem(server, _item) && !AIPlaceGoal.ChestSkillStart(out string renewWhy)) { Status = SkillStatus.Failed; Reason = renewWhy; return false; }")
              && skStart.IndexOf("AIPlaceGoal.ChestSkillStart(", StringComparison.Ordinal) > skStart.IndexOf("if (!Pick(server, player, out string why))", StringComparison.Ordinal)
              && css.Contains("if (held == null || !held.Checked || !held.Allow || AIShare.ChestPlacingRenew(held)) return true;") && css.Contains("s.ChestHold.Put(g, lost);") && css.Contains("why = lost.Why;"),
            "review-k34b N1: a place goal's chest skill start renews the base's mark (a long skill keeps it); lost to another member → the skill fails, the goal ends skipped");
        string apply = Body(planner, "private static void Apply("), blocked = Body(plan, "private static bool ChestStepBlocked(");
        int firstAt = apply.IndexOf("if (ChestFirstSkip(server, player, now))", StringComparison.Ordinal);
        Check(firstAt > apply.IndexOf("if (deferFirst)", StringComparison.Ordinal) && firstAt > apply.IndexOf("ReceiveFill(server, player, first,", StringComparison.Ordinal)
              && firstAt < apply.IndexOf("if (AIPlanReceive.After(recheck) == AIPlanReceive.Branch.Hold)", StringComparison.Ordinal) && firstAt < apply.IndexOf("SetGoalFrom(", StringComparison.Ordinal)
              && !apply.Contains("ChestTaken(") && Body(plan, "private static bool ChestFirstSkip(").Contains("!ChestStepBlocked(server, player, c)"),
            "3-6 Apply: a received plan is not judged; the step that starts at once (after P1 · P2) is, before the hold branch and before its goal is set; a locked first step at its own start");
        Check(blocked.Contains("AIChestSortPlan.Gate(") && blocked.Contains("AIShare.ChestTaken(d);") && Body(plan, "private static bool ChestStepGate(").Contains("if (!ChestStepBlocked(server, player, st)) return false;"),
            "3-6 2 the same check at every start; a go takes the base's placing mark there");
        string tick = Body(planner, "public static void Tick(World server, Entity player, float now)"), tickPlacing = Body(plan, "private static void TickChestPlacing(");
        int endCalls = 0; foreach (var path in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories))
            endCalls += File.ReadAllText(path).Split(new[] { "AIShare.ChestPlacingEnd(" }, StringSplitOptions.None).Length - 1;
        Check(tick.IndexOf("TickChestPlacing(server, player);", StringComparison.Ordinal) > tick.IndexOf("StartCurrentStep(server, player, now);", StringComparison.Ordinal)
              && tickPlacing.Contains("ChestWorkNow(server, out string workBase) ? workBase == null || workBase == at") && tickPlacing.Contains("AIChestSortPlan.PlacesNextAt(at, S.Plan.Steps(),") && tickPlacing.Contains("AIShare.ChestPlacingEnd(AIAgent.Cur.Name);") && endCalls == 1,
            $"2-3 a mark with no chest placed ends in one place while the member plays: the planner's tick, after the steps started; a running chest goal decides alone (no plan copied) ({endCalls})");
        Check(PlannerStartScene.Run("next", "chest") == "advance share defer-store chest-store"
              && PlannerStartScene.Run("moved", "chest") == "share defer-store chest-store"
              && PlannerStartScene.Run("current", "chest") == "chest-store",
            "3-6 2 the chest gate at all three starts runs before the goal check; new and moved steps apply the leave deposit first");
        Check(Body(pshare, "private static List<PlanStep> WalkSteps(").Contains("AIChestSortPlan.OutOfWalk(st, chestSort)") && pshare.Contains("bool chestSort = AITestSwitches.ChestSortActive;"),
            "재검수 B'10: WalkSteps leaves the marked steps out (only when active)");
        Check(goals.Contains("if (AITestSwitches.ChestSortActive && !HostChestOk(server, player, item, true, null)) return;")
              && goals.Contains("if (AITestSwitches.ChestSortActive && !HostChestOk(server, player, item, false, wh)) return;"),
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
        Check(offer.Length > 0 && !offer.Contains("ChestTaken(") && craftT.Length > 0 && !craftT.Contains("ChestTaken(")
              && taken.Contains("ChestTaken(d);") && taken.Contains("return d.Allow;") && taken.Contains("why = d.Why;")
              && pstart.Contains("if (!Judged && AITestSwitches.ChestSortActive && AIBrain.Goal.kind == GoalKind.Store && !AIShare.ChestPrepPlaceTaken(") && takenAt > 0
              && takenAt > pstart.IndexOf("if (!Pick(server, player, out string why))", StringComparison.Ordinal) && pstart.Contains("{ Status = SkillStatus.Failed; Reason = chestWhy; return false; }"),
            "3-7 2 the chest path's place line: offering it checks only (no placing mark); taken (PlaceSkill.Start under a store goal) it is asked again — allowed: the mark begins, skipped: the skill fails with the words");
        // the Core side of it: a check alone leaves the board free for another member; only Begin holds the base
        var board = new ChestPlacingBoard();
        var dOffer = AIChestSort.PlaceAllowed(Facts(board.Others("base", "Gemini", 0) > 0));
        bool freeAfterOffer = board.Others("base", "Gemini", 1000) == 0;
        board.Begin("base", "Claude", -1, 2000);
        var dOther = AIChestSort.PlaceAllowed(Facts(board.Others("base", "Gemini", 3000) > 0));
        Check(dOffer.Allow && freeAfterOffer && !dOther.Allow,
            $"3-7 2 · 검수 B8: an offered line (a check) leaves another member's place free; the taken one (Begin) holds another member in the same base back: '{dOther.Why}'");
        string modAll = Body(Src("AIPlayerSpikeMod.cs"), "internal static void DisposeAll(");
        Check(modAll.Contains("AIShare.Clear();") && modAll.Contains("AIShare.ChestSortClear();")
              && modAll.IndexOf("AIShare.Clear();", StringComparison.Ordinal) < modAll.IndexOf("AIShare.ChestSortClear();", StringComparison.Ordinal)
              && modAll.IndexOf("AIShare.ChestSortClear();", StringComparison.Ordinal) < modAll.IndexOf("LeaveGroupEnd(reason);", StringComparison.Ordinal)
              && Body(share, "public static void ChestSortClear(").Contains("ChestPlacingBoard.Shared.Clear(); ChestSkipRepeat.Shared.Clear();"),
            "leaving the world clears the static tables (placing marks, skip repeats) beside AIShare.Clear before LeaveGroupEnd");
        Check(place.Contains("if (ch != null && AITestSwitches.ChestSortActive) { var ct = AIBody.TileOf(ch.pos); AIShare.ChestPlaced(ct.x, ct.y, !Judged && AIPlaceGoal.ChestsLeftAfterOne(server, player, _item)); }"),
            "2-3 the goal's last chest ends the base's placing mark, one before it does not (only when active)");
        Check(chat.Contains("case \"상자\":") && chat.Contains("if (!AITestSwitches.ChestSortActive) goto default;"), "/ai 상자 놓기: a host command; off: the default branch as before (no new words)");
        // the basestock reads in one thin helper (a rebase on the changed basestock conflicts there only)
        bool thin = helper.Contains("AIShare.BaseAt(") && helper.Contains("AIShare.BaseChestRows()") && helper.Contains("AIBaseStockReader.State.Get(");
        foreach (var s in new[] { share, plan, Src("Core/AIChestSortPlan.cs") })
            if (s.Contains("BaseChestRows(") || s.Contains("AIBaseStockReader") || s.Contains("KnownChests(") || s.Contains("AIShareBases.InBase(") || s.Contains("BaseAt(") && !s.Contains("AIChestSortBase.BaseAt(")) thin = false;
        Check(thin, "the base stock reads (InBase, the table's rows, Live / Stale) only in AIChestSortBase");
        // the brief and the report builders are not touched (6장: K6's; the LLM reads the same text when off)
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Check(!Src("AIShare.Tidy.cs").Contains("RuleLine(") && !share.Contains("RuleLine(") && !Src("Core/AIChestSort.cs").Contains("RuleLine(") && !brief.Contains("chestsort"),
            "6장 K3 adds no report rule line and brief.md names no internal switch (rules live in brief.md)");
    }
}
