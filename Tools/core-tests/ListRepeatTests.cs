// LR9: the fixes after the 2026-11-09 relive run (재실기 analysis.md N3, N5, N13).
using System.Collections.Generic;
using System.IO;

public static class ListRepeatTests
{
    public static void Run()
    {
        N13();
        N3Memory();
        N3LifeScene();
        N3GoalPath();
        N3Wiring();
        F1GoalWay();
        N5Reach();
    }

    // N5 (재실기 t724-775, run #116): the point (26.58,-16.34) beside the wall tiles (26,-16), (27,-17), (26,-17)
    static void N5Reach()
    {
        var walls = new HashSet<(int, int)> { (26, -16), (27, -17), (26, -17) };
        System.Func<int, int, bool> blocked = (x, y) => walls.Contains((x, y));
        Program.Check(AIStepReach.Unreachable(26.58f, -16.34f, blocked, out var touching) && touching[0].x == 26 && touching[0].y == -16 && touching.Count == 3,
            "N5: the run #116 point is out of the body's reach; the nearest blocking tile is (26,-16)");
        Program.Check(!AIStepReach.Unreachable(27.0f, -16.0f, blocked, out var none) && none.Count == 0, "N5: the tile centre next to them is reachable");
        Program.Check(!AIStepReach.Unreachable(26.75f, -16.0f, blocked, out var near) && near.Count == 1,
            "N5: a point 0.25 from one wall is reachable (a spot 0.05 further is clear): a wall nearby alone never fails a step");
        Program.Check(!AIStepReach.Unreachable(26.58f, -16.34f, (x, y) => false, out _), "N5: with no blocked tile nothing is unreachable");
        string fail = AIStepReach.FailText(26.58f, -16.34f, touching, 1.0f, 0.34f);
        Program.Check(fail == "도착할 수 없음: 도착점 (26.6,-16.3)이 막힌 칸 (26,-16) 0.1칸, (27,-17) 0.2칸, (26,-17) 0.2칸에 붙어 몸이 들어가지 못함 — 같은 자리에서 1.0초째 진척 없음(남은 0.3칸)", "N5: the failure sentence — " + fail);
        Program.Check(AIStepReach.StallText(0.3f, 0.34f, touching) == "" && AIStepReach.StallText(2.0f, 0.34f, new List<(int, int, float)>()).Contains("막힌 칸은 보이지 않음"),
            "N5 (2안): the continue text says nothing for a short pause and says when no wall is seen");
    }

    // N13 (재실기 #1 t89.1, #588 t1413.5): "선택지에 있음(선택지 참조): None 1곳, WallDirtBlock 36곳, YellowFirefly 1곳"
    static void N13()
    {
        var opportunities = new List<string> { "None@15,1", "WallDirtBlock@1,1", "YellowFirefly@10,1", "None@20,2" };
        var inChoices = new HashSet<string> { "None@15,1", "WallDirtBlock@1,1", "YellowFirefly@10,1" };
        string text = ExpeditionFieldText.Compact(inChoices, opportunities, new HashSet<string>());
        Program.Check(!text.Contains("None") && text.Contains("선택지에 있음(선택지 참조): WallDirtBlock 1곳, YellowFirefly 1곳, 종류 모름 1곳")
            && text.Contains("지금 선택지에 없음(목표와 무관해 뺐거나 메뉴가 열림 등): 종류 모름 @20,2"),
            "N13: a resource whose item is unknown is said as '종류 모름', never 'None 1곳' — " + text);
    }

    // N3: the common memory (kinds, not counts)
    static void N3Memory()
    {
        Program.Check(ListBrowseMemory.Signature(new[] { "WallTurfBlock", "WallDirtBlock", "WallDirtBlock" }) == ListBrowseMemory.Signature(new[] { "WallDirtBlock", "WallTurfBlock" }),
            "N3: the signature is the set of kinds (order and repeats do not matter)");
        // 재실기 t1222-1230: 'branch:item=count' changed with every short step; kinds do not
        string before = ExpeditionBrowseMemory.Signature(Rows(("gather", "WallDirtBlock", 34), ("gather", "WallTurfBlock", 36)));
        string after = ExpeditionBrowseMemory.Signature(Rows(("gather", "WallDirtBlock", 29), ("gather", "WallTurfBlock", 36)));
        Program.Check(before == after, "N3 (t1226.0): WallDirtBlock 34 -> 29 is the same catalog");
        string ore = ExpeditionBrowseMemory.Signature(Rows(("gather", "WallDirtBlock", 29), ("gather", "WallTurfBlock", 36), ("gather", "CopperOre", 1), ("travel", "dig", 2)));
        Program.Check(ListBrowseMemory.Change(before, ore) == "새로 생김 이동 벽을 캐며 가는 길·채집 CopperOre", "N3: the change names the new kinds in words — " + ListBrowseMemory.Change(before, ore));
        Program.Check(ListBrowseMemory.Change(ore, before) == "없어짐 이동 벽을 캐며 가는 길·채집 CopperOre", "N3: and the kinds gone");
        var m = new ListBrowseMemory();
        m.Opened(10f, "A|B"); m.Saw("x"); m.Used(); m.Closed(11f);
        m.ForOpen(11.2f, "A|B", out bool hold, out string note);
        Program.Check(!hold && note == "", "N3: a look that led to an action is not held and says nothing");
        m.Opened(20f, "A|B"); m.Closed(20.3f);
        m.ForOpen(20.5f, "A|B", out hold, out note);
        Program.Check(hold, "N3: a look closed with nothing chosen holds the same contents");
        m.ForOpen(21f, "A|B|C", out hold, out note);
        Program.Check(!hold && note == " 최근 1초 전에 펼쳐 봄: 첫 단계만 보고 더 들어가지 않음 — 고른 것 없이 닫음, 그 뒤 바뀜(새로 생김 C).", "N3: a new kind is offered at once with the note — " + note);
        m.ForOpen(50.3f, "A|B", out hold, out note);
        Program.Check(!hold && note.EndsWith("— 고른 것 없이 닫음, 그 뒤 내용 같음."), "N3: after HoldSeconds the same contents come back with the note");
    }
    static IEnumerable<(string, string)> Rows(params (string branch, string item, int count)[] kinds)
    {
        foreach (var k in kinds) for (int i = 0; i < k.count; i++) yield return (k.branch, k.item);
    }

    // N3 (재실기 t1319.4-1328.6, #506-#536): the life list loop under "기지 상자에 CopperBar 보관", replayed on the memory
    // the life list keeps: open (#506) -> branch:inventory (#507) -> close (#508) -> open (#509) ... 31 times in 9.2 s.
    static void N3LifeScene()
    {
        var m = new ListBrowseMemory("생활 루트만 보고 갈래를 고르지 않음");
        string bag = ListBrowseMemory.Signature(new[] { "CopperBar", "CopperOre", "Mushroom", "상자 -32,30", "상자 37,-12" });
        int offered = 0; float t = 1319.4f;
        for (int i = 0; i < 31; i++, t += 0.9f)
        {
            m.ForOpen(t, bag, out bool hold, out _);
            if (hold) continue;
            offered++;
            m.Opened(t, bag); m.Saw("생활 루트(요리·제작·농사·보관/꺼내기·장비 정비·휴식)"); m.Saw("보관/꺼내기 갈래(보관·꺼내기)"); m.Closed(t + 0.6f);
        }
        Program.Check(offered == 1, "N3 (t1319.4-1328.6): the life list is offered once in those 9 s, not 31 times (" + offered + ")");
        m.ForOpen(1351f, bag, out bool later, out string note);
        Program.Check(!later && note.Contains("펼쳐 봄: 생활 루트(요리·제작·농사·보관/꺼내기·장비 정비·휴식), 보관/꺼내기 갈래(보관·꺼내기) — 고른 것 없이 닫음"),
            "N3: 30 s later 'open' says the last look went into 보관/꺼내기 and chose nothing — " + note);
    }

    // N3 (재실기 #507/#508): which life entries keep the cursor on the goal "기지 상자에 CopperBar 보관" (Store, item CopperBar)
    static void N3GoalPath()
    {
        var root = new LifeCursor("gemini", 28) { Open = true };
        bool Fits(LifeCursor c, string op, string value) => LifeGoalPath.Fits(LifeGoalPath.After(c, op, value), "inventory", "store", "CopperBar", null, -1);
        Program.Check(Fits(root, "branch", "inventory") && !Fits(root, "branch", "cook") && !Fits(root, "branch", "craft"),
            "N3 (#507): at the root only 보관/꺼내기 fits the store goal");
        var inv = new LifeCursor("gemini", 28) { Open = true };
        inv.Apply(new LifeNav("gemini", 28, inv.Revision, "branch", "inventory"), "gemini", 28);
        Program.Check(Fits(inv, "mode", "store") && !Fits(inv, "mode", "take"), "N3 (#508): under 보관/꺼내기 'mode:store' fits, 'mode:take' does not");
        Program.Check(LifeGoalPath.After(inv, "back", "") == null && LifeGoalPath.After(inv, "close", "") == null, "N3: back/root/close select nothing (no fact)");
        Program.Check(LifeGoalPath.Selector("CopperBar#v0", "CopperBar") && LifeGoalPath.Selector("", "CopperBar") && !LifeGoalPath.Selector("TinBar", "CopperBar"),
            "N3: the selector rule is the one AILife.Matches uses (variation suffix aside, empty = unspecified)");
    }

    // N3: the life list and the bag menu keep their look memories (their Compose / navigation run only in game builds or
    // the menu harness; the full AILife compose has no offline harness, so its wiring is checked in the source here)
    static void N3Wiring()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string life = File.ReadAllText(Path.Combine(scripts, "AILife.cs")).Replace("\r\n", "\n");
        Program.Check(life.Contains("look.Memory.ForOpen(Now, look.Signature, out bool hold, out string seenNote);")
            && life.Contains("var open = Nav(s, \"open\", \"\", \"생활 선택지 열기\" + seenNote + LifeGoalPath.EntryGoalNote(goal?.Text, goalBranch == \"\" ? \"\" : BranchWord(goalBranch)), true);")   // 가방상자 실기결함 2
            && life.Contains("open.heldOpen = hold; open.listFitsGoal = goal != null && Branch(goal) != \"\";")
            && life.Contains("if (why == null && nav.Op == \"open\") L.Memory.Opened(Now, L.Signature);")
            && life.Contains("else if (why == null && nav.Op == \"close\") L.Memory.Closed(Now);")
            && life.Contains("if (Cursor.Open) L.Memory.Used();")
            && life.Contains("result.Add(Nav(s, e.Op, e.Id, e.Text + GoalFit(s.Cursor, e.Op, e.Id, s.Goal)));"),
            "N3: the life list holds/notes 'open', records open/close/use and says the goal fit on its entries");
        string menu = File.ReadAllText(Path.Combine(scripts, "AIInventoryMenu.cs")).Replace("\r\n", "\n");
        Program.Check(menu.Contains("look.memory.ForOpen(Now, look.signature, out bool hold, out string seenNote);")
            && menu.Contains("if (token.action == \"enter\") L.memory.Opened(Now, L.signature);")
            && menu.Contains("L.memory.Used();"),
            "N3: the bag menu holds/notes 'enter' and records enter/cancel/leaf (behaviour: inventory-menu-tests)");
        // F1: the held entries go to one goal rule over the whole offered set, after the bag menu joins it and before the
        // goal refinement
        string loop = Repo.Read(Path.Combine(scripts, "AIBrain.Loop.Build.cs")).Replace("\r\n", "\n");
        int surface = loop.IndexOf("        candidates = InventoryChoiceSurface(server, player, o, candidates);\n"), holds = loop.IndexOf("        candidates = ListOpenHolds(server, player, candidates);"),
            refine = loop.IndexOf("        candidates = RefineForGoal(server, player, candidates);");
        Program.Check(surface > 0 && holds > surface && refine > holds
            && loop.Contains("string log = ListBrowseMemory.Apply(rows, Goal.IsReal, out bool[] keep);")
            && loop.Contains("expFit = AIExpedition.GoalWayInList && !AIExpedition.GoalLookedAndLeft;")   // 3차 실기 (B)
            && loop.Contains("try { list = ListOpenHolds(server, player, InventoryChoiceSurface(server, player, o, list)); }")
            && menu.Contains("enter.heldOpen = hold || goalWay; enter.listFitsGoal = fits && !goalWay;"),   // 가방상자 실기2 [6]: a repeat-held entry on the goal's way stays marked held
            "F1: the held 'open' entries are judged by ListBrowseMemory.Apply between the bag menu and the goal refinement (and in the minimal set)");
    }

    // F1 (독립 검수 2026-11-09): the hold must not shut the only way to the goal.
    static void F1GoalWay()
    {
        // ForOpen still says the last look while it holds (the note a kept entry carries)
        var m = new ListBrowseMemory("생활 루트만 보고 갈래를 고르지 않음");
        m.Opened(1319.4f, "A"); m.Saw("보관/꺼내기 갈래(보관·꺼내기)"); m.Closed(1320.0f);
        m.ForOpen(1321.0f, "A", out bool hold, out string note);
        Program.Check(hold && note == " 최근 1초 전에 펼쳐 봄: 보관/꺼내기 갈래(보관·꺼내기) — 고른 것 없이 닫음, 그 뒤 내용 같음.",
            "F1: a held look still gives its note (said by an entry the goal rule keeps) — " + note);
        // 재실기 #506 (t1319.21, goal '기지 상자에 CopperBar 보관', CopperBar 26 in the bag): c1/c2 eat, c3 life open, c4-c7 explore
        // (not progress under a store goal), c8 gather/move open, c9 bag enter — with the life list and the bag menu held
        var scene = new List<(bool held, bool fitsGoal, bool progress, string name)>
        {
            (false, false, false, "eat"), (false, false, false, "eat"), (true, true, false, "생활 목록"),
            (false, false, false, "explore"), (false, false, false, "explore"), (false, false, false, "explore"), (false, false, false, "explore"),
            (false, false, false, "expedition_nav"), (true, true, false, "가방 메뉴"),
        };
        string log = ListBrowseMemory.Apply(scene, true, out bool[] keep);
        Program.Check(System.Array.TrueForAll(keep, k => k) && log == "kept 생활 목록(목표에 맞는 갈래 있음), 가방 메뉴(목표에 맞는 갈래 있음)",
            "F1 (#506): under the store goal the held life list and bag menu stay (they hold the goal's way) — " + log);
        // the same lists without a goal fit and nothing else moving the goal: kept (the only ways left)
        var noWay = new List<(bool, bool, bool, string)> { (false, false, false, "eat"), (true, false, false, "가방 메뉴"), (false, false, false, "explore") };
        log = ListBrowseMemory.Apply(noWay, true, out keep);
        Program.Check(keep[1] && log == "kept 가방 메뉴(다른 목표 진척 선택지 없음)", "F1: with no other choice moving the goal a held list stays — " + log);
        // a goal-unrelated list while the goal is moved by another choice (a gather goal with its ore in view): held
        var unrelated = new List<(bool, bool, bool, string)> { (false, false, true, "mine"), (true, false, false, "가방 메뉴"), (true, false, false, "생활 목록"), (false, false, false, "explore") };
        log = ListBrowseMemory.Apply(unrelated, true, out keep);
        Program.Check(keep[0] && !keep[1] && !keep[2] && keep[3] && log == "held 가방 메뉴, 생활 목록",
            "F1: lists unrelated to the goal stay held while another choice moves it (N3 kept) — " + log);
        // "continue" of a goal run counts as progress (its progress is the run's start choice's)
        var running = new List<(bool, bool, bool, string)> { (false, false, true, "continue"), (true, false, false, "채집·이동 목록") };
        ListBrowseMemory.Apply(running, true, out keep);
        Program.Check(!keep[1], "F1: a goal run going on ('continue' with progress) keeps a goal-unrelated list held");
        // no goal: browsing only, the hold applies
        ListBrowseMemory.Apply(noWay, false, out keep);
        Program.Check(!keep[1], "F1: without a goal the hold applies as before");
        Program.Check(ListBrowseMemory.HoldApplies(true, false, true) && !ListBrowseMemory.HoldApplies(true, true, true) && !ListBrowseMemory.HoldApplies(true, false, false) && ListBrowseMemory.HoldApplies(false, true, false),
            "F1: HoldApplies = no goal, or no goal way in the list and another choice moves the goal");
        // the gather/move list's goal way is the visible goal targets only inside it (the refinement's set)
        var g = new FieldGoal { kind = GoalKind.Craft, item = "CopperBar" }; g.wanted.Add("CopperOre");
        g.hiddenVisible.Add("WallDirtBlock");
        Program.Check(AIFieldChoices.HiddenGoal(g).Count == 0, "F1: dirt walls in the gather/move list are no way to a CopperBar craft");
        g.hiddenVisible.Add("CopperOre");
        Program.Check(AIFieldChoices.HiddenGoal(g).Count == 1, "F1: a CopperOre only in the list is the craft's way (missing material)");
    }
}
