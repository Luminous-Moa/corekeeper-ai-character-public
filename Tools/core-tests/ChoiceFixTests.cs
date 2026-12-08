// CF9: the choice-refinement fixes after the 2026-11-09 live runs (analysis.md D5, D6, D10, D11, D12, D15, D16, D17).
using System.Collections.Generic;

public static class ChoiceFixTests
{
    public static void Run()
    {
        D12();
        D6();
        D10();
        D5();
        D16();
        D11();
        D15();
    }

    // D12: a skill end makes the next completion check run at once (1st run #25: take done at t340.11, call at t340.27).
    static void D12()
    {
        Program.Check(!AIRunGate.GoalCheckDue(340.27f, 340.00f), "D12: within 0.5 s of the last check the periodic check waits");
        Program.Check(AIRunGate.GoalCheckDue(340.27f, AIRunGate.GoalCheckNow), "D12: after a skill end (GoalCheckNow) the next tick checks before the call");
        Program.Check(AIRunGate.GoalCheckDue(340.50f, 340.00f), "D12: the periodic 0.5 s check is unchanged");
    }

    static FieldChoice C(string kind, string key, params string[] products)
    {
        var c = new FieldChoice { kind = kind, key = key, desc = kind + " " + key, visible = kind != "dig" };
        c.products.AddRange(products);
        return c;
    }

    // D6: a smelt put short of ore (1st run #174/#177: put CopperBar, CopperOre 0 in the bag) gathers it like a craft step
    static void D6()
    {
        Program.Check(AIFieldChoices.StepGathers(GoalKind.Smelt) && AIFieldChoices.StepGathers(GoalKind.Gather) && AIFieldChoices.StepGathers(GoalKind.Craft)
            && !AIFieldChoices.StepGathers(GoalKind.Follow) && !AIFieldChoices.StepGathers(GoalKind.Explore), "D6: gather, craft and smelt steps gather their missing items directly");
        var g = new FieldGoal { kind = GoalKind.Smelt, item = "CopperBar" }; g.wanted.Add("CopperOre");
        var l = new List<FieldChoice> { C("dig", "dig:56,10", "CopperOre"), C("gather_group", "gather:mine:1", "WallDirtBlock"), C("explore", "travel:explore:a"), C("smeltwait", "smeltwait:1") };
        AIFieldChoices.Refine(l, g);
        Program.Check(!l[0].removed && l[0].desc.EndsWith(" (주요 목표 재료 CopperOre 나옴)"), "D6: the remembered ore of a short smelt put stays, tagged as the step material");
        Program.Check(l[1].removed && !l[3].removed, "D6: unrelated walls go, the smelt wait stays");
        var g2 = new FieldGoal { kind = GoalKind.Smelt, item = "CopperBar" }; g2.wanted.Add("CopperOre");
        var l2 = new List<FieldChoice> { C("explore", "travel:explore:a") };
        AIFieldChoices.Refine(l2, g2);
        Program.Check(l2[0].desc.Contains("화면에 목표 CopperOre 없음"), "D6: with no ore in view the explore choice is the search for the short material");
        var g3 = new FieldGoal { kind = GoalKind.Smelt, item = "CopperBar" };   // enough material: nothing wanted, no search note
        var l3 = new List<FieldChoice> { C("explore", "travel:explore:a") };
        AIFieldChoices.Refine(l3, g3);
        Program.Check(!l3[0].desc.Contains("화면에 목표"), "D6: a smelt step with enough material is unchanged");
    }

    // D10: the root source of 1st run #198 ("관찰 91번: Wood 88번, CopperOre 1번, GlowingTulipSeed 1번, RootSeed 1번, WallDirtBlock 1번")
    static void D10()
    {
        var stat = new (string item, int times)[] { ("Wood", 88), ("CopperOre", 1), ("GlowingTulipSeed", 1), ("RootSeed", 1), ("WallDirtBlock", 1) };
        var likely = new List<string>();
        foreach (var x in stat) if (AIFieldChoices.LikelyDrop(x.times, 91)) likely.Add(x.item);
        Program.Check(likely.Count == 1 && likely[0] == "Wood", "D10: of 91 root breaks only Wood (88) counts; the 1-in-91 drops do not");
        Program.Check(AIFieldChoices.LikelyDrop(1, 1) && AIFieldChoices.LikelyDrop(1, 5) && !AIFieldChoices.LikelyDrop(1, 6) && AIFieldChoices.LikelyDrop(2, 10) && !AIFieldChoices.LikelyDrop(0, 3),
            "D10: 20 % of the breaks: one in five counts, one in six does not; few observations keep what was seen");
        var g = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" }; g.wanted.Add("CopperOre");
        var root = C("root", "root:3,4"); root.products.AddRange(likely);
        var ore = C("mine", "mine:5,5", "CopperOre");
        var l = new List<FieldChoice> { root, ore };
        AIFieldChoices.Refine(l, g);
        Program.Check(root.removed && !root.desc.Contains("주요 목표 CopperOre") && !ore.removed, "D10: the root is no longer kept as main-goal CopperOre gathering; the copper wall stays");
    }

    // D5 on the member's failure memory (Core/AIWayMemory.Choices.cs, the decision model's ask): the 2nd run's follow (#269-#276:
    // "걷기 실패: 길 없음(…)" after 0.0 s, 8 times) and the 1st run's dig:-31,29 (chosen again after 1-4 failures)
    static void D5()
    {
        const string noWay = "걷기 실패: 길 없음: 내가 보거나 지나간 칸으로는 (30,-11)까지 갈 수 있고, 거기서 목적지 (34,-11)까지 직선 4칸. 목적지 쪽을 막는 것: 아";
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        WayFail Fail(string key, (int x, int y)? at, float t, string why, WayReason r = WayReason.Failed)
        {
            me.T = t;
            var e = new WalkEnd { Status = WalkEndStatus.Failed, ChoiceKey = key, RunKey = key, Place = at.HasValue ? new WalkPlace { Kind = WalkPlaceKind.Tile, X = at.Value.x, Y = at.Value.y } : default };
            return m.Note(WayNotes.PlaceOfEnd(e, r == WayReason.ActFailed), r, WayNotes.Shape(why), new WayEvidence { Blocks = why }, WayNotes.ActOther, "실패: " + why, t, me.Unix);
        }
        WayChoiceAsk Follow(int x, int y) => new WayChoiceAsk { Kind = "follow", Key = "follow:90583", HasTile = true, X = x, Y = y };
        Fail("follow:90583", (34, -11), 773.50f, noWay);
        me.T = 774.56f; var v1 = m.AskChoice(WayChooser.Code, Follow(34, -11), me);
        Program.Check(v1.Kind == WayVerdictKind.UseWithFact && m.ChoiceNote(v1.Rec, WayChooser.Code, me.Unix).Contains("최근 이 대상에서 실패 1회"), "D5: after one failure the choice stays with its failure note (#270)");
        Fail("follow:90583", (34, -11), 774.79f, noWay);
        me.T = 775.84f; var v2 = m.AskChoice(WayChooser.Code, Follow(34, -11), me);
        Program.Check(v2.Skip && v2.Rec.Count == 2 && v2.Rec.Ev.Blocks.StartsWith("걷기 실패: 길 없음"),
            "D5: a second same-reason failure leaves the follow out with its words (#271 on: six more 0.0 s failures avoided)");
        me.T = 774.79f + 46f;
        Program.Check(m.AskChoice(WayChooser.Code, Follow(34, -11), me).Kind == WayVerdictKind.Use, "D5: 45 s after the last failure it is offered again");
        me.T = 776f;
        Program.Check(m.AskChoice(WayChooser.Code, Follow(38, -11), me).Kind == WayVerdictKind.Use, "D5: the host walked more than 2 tiles on: another target, offered at once");
        // different reasons do not add up; numbers in the reason do not make it different
        Program.Check(WayNotes.Shape("막힘(3,4에서 0.0초)") == WayNotes.Shape("막힘(3,4에서 0.4초)"), "D5: the same reason with other numbers counts on");
        var other = new AIWayMemory(); me.T = 10f;
        var a1 = other.Note(WayPlace.Tile(1, 1), WayReason.Failed, WayNotes.Shape("길 없음"), new WayEvidence(), 1, "x", 10f, me.Unix);
        var a2 = other.Note(WayPlace.Tile(1, 1), WayReason.Failed, WayNotes.Shape("도구 부족"), new WayEvidence(), 1, "x", 12f, me.Unix);
        var a3 = other.Note(WayPlace.Tile(1, 1), WayReason.Failed, WayNotes.Shape("길 없음"), new WayEvidence(), 1, "x", 56f, me.Unix);
        Program.Check(!ReferenceEquals(a1, a2) && a2.Count == 1, "D5: another reason starts the count again");
        Program.Check(!ReferenceEquals(a1, a3) && a3.Count == 1, "D5: a failure after the 45 s starts the count again");
        // the 1st run's dig:-31,29 (D4 reason) twice -> left out; combat options and continue keep their place
        var f2 = new AIWayMemory();
        WayFail Note2(in WayPlace at, WayReason r, string why) => f2.Note(at, r, WayNotes.Shape(why), new WayEvidence { Blocks = why }, 1, "실패: " + why, 100f, me.Unix);
        Note2(WayPlace.Tile(-31, 29), WayReason.Failed, "goto … 목표 칸의 통행 가능성을 직접 관측한 정확한 기억이 없음"); Note2(WayPlace.Tile(-31, 29), WayReason.Failed, "goto … 목표 칸의 통행 가능성을 직접 관측한 정확한 기억이 없음");
        for (int i = 0; i < 3; i++) Note2(WayPlace.Choice("attack:5", null), WayReason.ActFailed, "막힘");
        me.T = 105f;
        var dig = f2.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "dig", Key = "dig:-31,29", HasTile = true, X = -31, Y = 29 }, me);
        var atk = f2.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "attack", Key = "attack:5", NoSkip = AIWayMemory.ChoiceKindOf("attack", "attack:5") == WayChoiceKind.FactOnly }, me);
        Program.Check(dig.Skip && atk.Kind == WayVerdictKind.UseWithFact && atk.Rec.Count == 3 && AIWayMemory.ChoiceKindOf("continue", "continue") == WayChoiceKind.Skip,
            "D5: the twice-failed dig is left out; combat options (out of scope) only carry the note; continue is not asked");
        // a body's dig done lets only its own key's failures go — a way failure elsewhere stays (no early let-go on a terrain change)
        var f3 = new AIWayMemory(); me.T = 100f;
        var fol = f3.Note(WayPlace.Choice("follow:1", (5, 5)), WayReason.Failed, "k", new WayEvidence { NoWayEnd = true }, 1, "x", 100f, me.Unix);
        f3.Note(WayPlace.Tile(3, 4, 0f, false, "mine:3,4"), WayReason.Failed, "k", new WayEvidence(), 1, "x", 100f, me.Unix);
        int let = f3.ReleaseDone("mine:3,4", null, 101f, me.Unix);
        Program.Check(let == 1 && fol.Live, "D5/D16: a mine done lets its own failure go; the follow's way failure stays (the old terrain-change release is gone)");
    }

    // D16: the 2nd run #269 — follow failed "길 없음", the dirt group and a break were left out as unrelated gathering
    static void D16()
    {
        var route = new List<(int x, int y)> { (31, -7), (32, -8), (32, -9), (33, -10) };   // the dig route's walls toward the host, in order
        Program.Check(AIFieldChoices.BlockerIndex(route, 32, -8) == 2 && AIFieldChoices.BlockerIndex(route, 40, 40) == 0 && AIFieldChoices.BlockerIndex(route, 31, -7) == 1,
            "D16: a choice blocks the way when its tile is one of the route's blocked cells (its place in route order)");
        Program.Check(AIFieldChoices.BlockerKind("mine") && AIFieldChoices.BlockerKind("break") && AIFieldChoices.BlockerKind("root")
            && !AIFieldChoices.BlockerKind("gather_group") && !AIFieldChoices.BlockerKind("pickup") && !AIFieldChoices.BlockerKind("dig"),
            "D16 (검수 작은 것 4): only single mine / break / root choices can be way blockers; a gather group never");
        var g = new FieldGoal { kind = GoalKind.Follow };
        var cell = C("mine", "mine:31,-7", "WallDirtBlock"); cell.blocker = true;
        cell.desc += AIFieldChoices.BlockerFact("따라가기", 1, route.Count, "");
        var group = C("gather_group", "gather:mine:31,-7|mine:29,-6", "WallDirtBlock"); group.blocker = true;   // even if marked by mistake
        var other = C("gather_group", "gather:mine:50,50|mine:50,51", "WallDirtBlock");
        var brk = C("break", "break:9", "Wood");
        var wait = C("wait", "wait");
        var l = new List<FieldChoice> { C("follow", "follow:90583"), cell, group, other, brk, wait };
        string log = AIFieldChoices.Refine(l, g);
        Program.Check(!cell.removed && cell.desc.Contains("따라가기 길을 막고 있음") && cell.desc.Contains("막힌 칸 4개 중 1번째(가장 가까운 칸)"),
            "D16: the single mine on the nearest blocked cell stays and says it blocks the follow way");
        Program.Check(group.removed && other.removed && brk.removed && !wait.removed && log.Contains("목표와 무관한 채집 gather_group 2"),
            "D16 (검수 작은 것 4): the dirt groups (even one holding a blocked cell) follow the usual rule and are left out; the follow goal keeps wait");
        string cand = Repo.Read(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        Program.Check(cand.Contains("if (!AIFieldChoices.BlockerKind(c.kind)) continue;") && cand.Contains("AIFieldChoices.BlockerIndex(b, c.tile.x, c.tile.y);"),
            "D16 (검수 작은 것 4): the mod marks only single mine / break / root choices as way blockers");
    }

    // D11: the 1st run's follow goal, host "북쪽 1.0칸, 서 있음": 51 two-second waits in 136 s
    static void D11()
    {
        Program.Check(AIRunGate.HostWatch(true, true, 1.0f) && !AIRunGate.HostWatch(true, true, 13.2f) && !AIRunGate.HostWatch(false, true, 1.0f) && !AIRunGate.HostWatch(true, false, 1.0f),
            "D11: waiting is a host watch only under a follow goal with the host seen within the follow distance");
        Program.Check(AIRunGate.HostWatchEnd(true, 0.2f, 0.1f, 2.0f) == null && AIRunGate.HostWatchEnd(true, 0.2f, 0.1f, 9.9f) == null,
            "D11: a standing host keeps the watch (no call every 2 s)");
        Program.Check((AIRunGate.HostWatchEnd(true, 1.2f, 1.2f, 0.8f) ?? "").StartsWith("호스트가 움직임"), "D11: the host moving 1.7 tiles ends the watch at once");
        Program.Check((AIRunGate.HostWatchEnd(false, 0f, 0f, 0.3f) ?? "") == "호스트가 보이지 않음" && (AIRunGate.HostWatchEnd(true, 0f, 0f, 10f) ?? "").StartsWith("10초 기다림"),
            "D11: a host gone ends it; at most 10 s");
    }

    // D15: the 2nd run #139 (the corridor run waits for an exit; its exits stood behind eat and stop, "open" was chosen)
    static void D15()
    {
        var rows = new List<(string kind, string key)>
        {
            ("eat", "eat:Mushroom"), ("stop_action", "control:stop:67"), ("travel_turn", "travel:turn:67:62#67#2:-1,7"), ("travel_turn", "travel:turn:67:62#67#2:-3,8"),
            ("travel_turn", "travel:turn:67:62#67#2:-5,8"), ("travel_turn", "travel:turn:67:62#67#2:-4,4"), ("expedition_nav", "expedition_nav:0:open:"),
        };
        AIFieldChoices.ExitsFirst(rows, r => AIFieldChoices.IsExitChoice(r.kind, r.key), r => AIFieldChoices.IsCombat(r.kind, r.key) || r.kind == "continue");
        Program.Check(rows[0].kind == "travel_turn" && rows[3].kind == "travel_turn" && rows[4].kind == "eat" && rows[6].kind == "expedition_nav",
            "D15: the waiting run's exit choices come first (#139: they were c3-c6 behind eat and stop)");
        var fight = new List<(string kind, string key)> { ("attack", "attack:1"), ("continue", "travel:area:1:-3,6"), ("eat", "eat:x"), ("explore", "travel:restart:67:3,4") };
        AIFieldChoices.ExitsFirst(fight, r => AIFieldChoices.IsExitChoice(r.kind, r.key), r => AIFieldChoices.IsCombat(r.kind, r.key) || r.kind == "continue");
        Program.Check(fight[0].kind == "attack" && fight[1].kind == "continue" && fight[2].key.StartsWith("travel:restart:") && fight[3].kind == "eat",
            "D15: combat options and continue keep their place in front (combat order untouched); a stopped run's restart follows them");
        Program.Check(ExpeditionQuery.ItemRowText("travel", "dig", 1).StartsWith("목록에서 벽을 캐며 가는 길 1곳 살펴보기") && ExpeditionQuery.ItemRowText("gather", "CopperOre", 3) == "목록에서 CopperOre 3곳 살펴보기",
            "D15: list kind rows are words with counts (travel 'dig' is a walk mining through walls)");
        var m = new ExpeditionBrowseMemory();
        string sig = ExpeditionBrowseMemory.Signature(new[] { ("travel", "dig") });
        m.Opened(649.2f, sig); m.Saw("통로·목적지 갈래(벽을 캐며 가는 길)"); m.Closed(649.5f);
        m.ForOpen(649.9f, sig, out bool hold, out _);
        Program.Check(hold, "D15: #142 would not get 'open' again 0.4 s after the empty look (the 74-call loop)");
        m.ForOpen(690f, sig, out hold, out string note);
        Program.Check(!hold && note.Contains("펼쳐 봄: 통로·목적지 갈래(벽을 캐며 가는 길)"), "D15: after the hold the open choice carries the last look");
    }
}
