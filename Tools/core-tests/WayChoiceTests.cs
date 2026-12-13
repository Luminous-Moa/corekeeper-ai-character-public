// WCM — the failure memory read for script candidates (Core/AIWayMemory.Choices.cs): a walk or an act failed once keeps
// the candidate with its fact, twice leaves it out (WC1); the judged states leave it out at once (WC2); a target that moves within
// two tiles is one record (WC3); a Choice record is not met by an exit or a tile ask of the move rules, the gather script or the
// chest facts (WC4); the numbers of a reason aside (WC5); a key done lets its walk and act failures go (WC6); which candidates are
// asked (WC7); a named candidate is never left out (WC8); a chest errand's key read for its chest and its Choice key (WC14); a failed
// end's words kept whole (WC15).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class WayChoiceTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "WCM " + what);
    static WayChoiceAsk Dig(int x, int y) => new WayChoiceAsk { Kind = "dig", Key = $"dig:{x},{y}", HasTile = true, X = x, Y = y };
    static WayFail N(AIWayMemory m, WayMemoryTests.Me me, in WayPlace at, WayReason why, string sub = "", string blocks = "막힘")
        => m.Note(at, why, sub, new WayEvidence { Blocks = blocks }, WayNotes.ActOther, why.ToString(), me.T, me.Unix);

    public static void Run()
    {
        OnceTwice(); Judged(); Moving(); KindForKind(); SameReason(); Done(); Asked(); Named(); ErrandKey(); ActsAtTheEntrance(); EntranceWiring();
        ScriptBuild(); FollowWay(); GatherPlanNone(); FollowCode(); BrainWiring(); BrainCountsGone();
        ChestOrder(); ChestWords(); TriedOnceWiring(); LeftOutWords(); ExitLeftOut(); MaterialsOrder(); WholeWords(); QuickUse();
        DesignatedNoSkip(); FollowTimeout(); SkippedNotePropagation();
        ChoiceMultiPlanNoneOverOnce(); ChoiceMultiSubTwoOverOne(); ChoiceNamedAndChestConsistency();
        OfferTilesAndMarkAdded();
        RunChoicesScene();
    }

    // WC16: a choice ask with no record indexed where it looks (the mouth's cells, the tile's cell and 16-cell block, the Choice key) is
    // answered Use before any search (QuickUse, not Asks); every verdict is the one the full ask gives (its search and judgement, read here
    // through the memory's own ChoiceReasons and JudgeRecord on a twin memory); WAY-STATS says both counts
    static void QuickUse()
    {
        var me = new WayMemoryTests.Me { B = (0, 0) };
        string craft = "craft:CopperBar:v0:12.3:r0:1:1", errand = "inventory:errand_take:2,-12:7:0:1:1";
        AIWayMemory Fill()
        {
            var m = new AIWayMemory();
            N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, "k"); N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, "k");
            N(m, me, WayPlace.Exit(new[] { (19, -3, -1) }), WayReason.DeadEnd);
            N(m, me, WayPlace.Tile(40, 40, 3f), WayReason.Failed, "r"); N(m, me, WayPlace.Tile(40, 40, 3f), WayReason.Failed, "r");
            N(m, me, WayPlace.Choice(WayNotes.ChoiceKey(craft), null), WayReason.ActFailed, "a"); N(m, me, WayPlace.Choice(WayNotes.ChoiceKey(craft), null), WayReason.ActFailed, "a");
            N(m, me, WayPlace.Tile(2, -12, 0f, false, errand), WayReason.Failed, "e");
            N(m, me, WayPlace.Choice("dig:30,30", (30, 30)), WayReason.ActFailed, "d");
            return m;
        }
        var asks = new List<WayChoiceAsk>();
        for (int x = -10; x <= 60; x += 3) for (int y = -15; y <= 50; y += 3) asks.Add(Dig(x, y));
        foreach (var (x, y) in new[] { (5, 5), (41, 41), (43, 37), (30, 30), (2, -12), (31, 31) }) asks.Add(Dig(x, y));
        asks.Add(new WayChoiceAsk { Kind = "explore", Key = "goto:19,-3", Mouth = new[] { (19, -3, -1) } });
        asks.Add(new WayChoiceAsk { Kind = "explore", Key = "goto:30,30", Mouth = new[] { (30, 30, -1) } });
        asks.Add(new WayChoiceAsk { Kind = "craft", Key = craft }); asks.Add(new WayChoiceAsk { Kind = "craft", Key = "craft:Wood:v0" });
        asks.Add(new WayChoiceAsk { Kind = "inventory", Key = errand, HasTile = true, X = 2, Y = -12 });
        asks.Add(new WayChoiceAsk { Kind = "away", Key = "away:far", NoSkip = true });
        var a = Fill(); var b = Fill();
        var reasons = (Func<WayReason, bool>)typeof(AIWayMemory).GetField("ChoiceReasons", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var judge = typeof(AIWayMemory).GetMethod("JudgeRecord", BindingFlags.NonPublic | BindingFlags.Instance);
        WayVerdict Full(AIWayMemory m, WayChooser who, WayChoiceAsk c)
        {
            var ask = new WayAskFor { Reasons = reasons }; WayFail best = null;
            if (c.Mouth != null && c.Mouth.Length > 0) best = m.Find(WayPlace.Exit(c.Mouth), me, ask);
            else if (c.HasTile) best = m.Find(WayPlace.Tile(c.X, c.Y), me, ask);
            if (!string.IsNullOrEmpty(c.Key))
            {
                var k = m.Find(WayPlace.Choice(WayNotes.ChoiceKey(c.Key), c.HasTile ? (c.X, c.Y) : ((int x, int y)?)null), me, ask);
                if (k != null && (best == null || k.At > best.At || k.At == best.At && k.Id > best.Id)) best = k;
            }
            return (WayVerdict)judge.Invoke(m, new object[] { who, best, me, m.P.ChoiceMinFails, c.NoSkip });
        }
        var diff = new List<string>(); int skips = 0, facts = 0;
        foreach (var who in new[] { WayChooser.Code, WayChooser.Named })
            foreach (var c in asks)
            {
                var got = a.AskChoice(who, c, me); var want = Full(b, who, c);
                if (got.Kind != want.Kind || got.Rec?.Id != want.Rec?.Id) diff.Add($"{who} {c.Key}: {got.Kind}/{got.Rec?.Id} vs {want.Kind}/{want.Rec?.Id}");
                if (got.Kind == WayVerdictKind.Skip) skips++; else if (got.Kind == WayVerdictKind.UseWithFact) facts++;
            }
        Check(diff.Count == 0 && skips >= 5 && facts >= 3 && a.QuickUse > 0 && a.Asks > 0 && a.Asks + a.QuickUse == 2 * asks.Count && a.Asks < asks.Count,
            $"WC16 the same verdicts as the full ask on {2 * asks.Count} asks (skip {skips}, with a fact {facts}; asked {a.Asks}, answered before any search {a.QuickUse}): {string.Join(" | ", diff)}");
        var empty = new AIWayMemory(); bool allUse = true;
        foreach (var c in asks) allUse &= empty.AskChoice(WayChooser.Code, c, me).Kind == WayVerdictKind.Use;
        int before = a.Asks; a.AskChoice(WayChooser.Code, Dig(200, 200), me);
        var memLayer = RoslynRules.Parse("AIWayLayer.Memory.cs");
        bool statsOk = RoslynRules.HasStringLiteral(memLayer, "asks=") && RoslynRules.HasStringLiteral(memLayer, "quick=");
        Check(allUse && empty.Asks == 0 && empty.QuickUse == asks.Count && a.Asks == before && statsOk,
            $"WC16 no record where it looks: no search (an empty memory: asked {empty.Asks}, answered before any search {empty.QuickUse}; a far tile on a full one: asked {a.Asks - before}); WAY-STATS says asks and quick apart");
    }

    // TX4: an exploration candidate through an exit (kind explore, key goto:x,y) left out by a dead end at its mouth is named as the exit
    // it was asked as ('출구 (19,-3)', not '대상 (19,-3)'); a travel turn the same; a tile candidate and a key with no cell keep their words
    static void ExitLeftOut()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        string at = WayNotes.ChoiceSayKey("explore", "goto:19,-3", true, 19, -3);
        var r = N(m, me, WayPlace.Exit(new[] { (19, -3, -1) }), WayReason.DeadEnd, "", "막다른 길"); r.Words = "막다른 길";
        var v = m.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "explore", Key = "goto:19,-3", Mouth = new[] { (19, -3, -1) } }, me);
        string line = v.Skip ? WayNotes.LeftOut(at, v.Rec, v.ReleaseIn, AIChoiceHead.HasCellKey(at) ? null : AIChoiceHead.Short("explore", at, "", "", "", true, 19, -3)) : "";
        string turn = WayNotes.PlaceSay(WayNotes.ChoiceSayKey("travel_turn", "travel:explore:-69,50:-69,51", true, -69, 51));
        string dig = WayNotes.PlaceSay(WayNotes.ChoiceSayKey("dig", "dig:5,5", true, 5, 5)), craft = WayNotes.ChoiceSayKey("craft", "craft:CopperBar:v0", false, 0, 0);
        // AIWayLayer.Choices.Line & AskOf runtime behavior is verified directly in RunChoicesScene()
        var chLine = RoslynRules.FindMethod(RoslynRules.Parse("AIWayLayer.Choices.cs"), "Line", "Choices");
        bool wired = !RoslynRules.HasMemberAccess(chLine, "c.desc");
        Check(at == "exit:19,-3" && line == "출구 (19,-3): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름" && turn == "출구 (-69,51)" && dig == "파기 칸 (5,5)" && craft == "craft:CopperBar:v0" && wired,
            $"TX4 an exploration through an exit left out is named as its exit: '{line}'; a travel turn '{turn}'; a dig '{dig}'; a key with no cell as it is; Line never reads c.desc ({wired})");
    }

    // WC15: a failed end's words are kept whole — its head (longer than 80) in the record's evidence, the candidate fact,
    // the chest's way (team.base's tail); its reason (longer than 120) in the record's words, the left-out line, the log line and the
    // move rules' leave-out table; the entrance and the move rules note them as they are, only the sub key (the failure key's shape) at
    // most 80
    static void WholeWords()
    {
        var me = new WayMemoryTests.Me { B = (1, -3) }; var m = new AIWayMemory();
        string head = "기억한 상자 chest:2,-12로 가지 못함: 길 없음(막는 것: 벽) — 도구 부족 벽 7개(WallExcavationBorderBlock) (3,4) (3,5) (3,6) 외 4칸 · 벽 WallDirtBlock 8칸 (2,-10) (2,-11) (2,-13) 외 5칸";
        string reason = head + " · 내가 보거나 지나간 칸으로는 (1,-3)까지 갈 수 있고, 거기서 목적지 (2,-12)까지 직선 9칸. 목적지 쪽을 막는 것: 벽 WallDirtBlock 8칸";
        var e = new WalkEnd { Status = WalkEndStatus.Failed, ChoiceKey = "inventory:errand_take:2,-12:7:0:1:1", RunKey = "inventory:errand_take:2,-12:7:0:1:1", At = (1, -3), AtKnown = true,
            End = SkillEnd.NoPath, Reason = reason, FailKey = "기억한 상자 chest:2,-12로 가지 못함: 길 없음[막힘]", FailHead = head };
        var ev = WayNotes.EndEvidence(e);
        var r = m.Note(WayPlace.Tile(2, -12, 0f, false, "chest:2,-12"), WayReason.Failed, WayNotes.Shape(e.FailKey), ev, WayNotes.ActOther, "실패: " + e.Reason, me.T, me.Unix);
        string note = m.ChoiceNote(r, WayChooser.Code, me.Unix), tail = AIStockWords.WayWords(WayNotes.ChestWayOf(r), me.Unix, true);
        string left = WayNotes.LeftOut("chest:2,-12", r, 30f), line = WayNotes.Line("m", r, true);
        var words = new AIWayMemory(); var rw = words.Note(WayPlace.Choice("craft:CopperBar:v0:12.3:r0:1:1", null), WayReason.ActFailed, "", new WayEvidence(), WayNotes.ActOther, "실패: " + reason, me.T, me.Unix);
        string noteW = words.ChoiceNote(rw, WayChooser.Code, me.Unix);
        var move = new MoveRunState(1) { CommitKey = "key", CommitRunKey = "run" }; move.NoteEnd("run", 1, reason, 1, new MoveRunParams { FailExcludeSeconds = 10 });
        Check(head.Length > 100 && reason.Length > 120 && ev.Blocks == head && ev.FromKnown && ev.From == (1, -3) && ev.NoWayEnd && r.Ev.Blocks == head && r.Words == "실패: " + reason
              && note.Contains(": " + head + ". ") && tail.Contains("(" + head + ")") && left.Contains(": 실패: " + reason + " — ") && line.EndsWith(" words=실패: " + reason)
              && noteW.Contains(": 실패: " + reason + ". ") && move.ExcludedText(2).Contains("실패: " + reason + " — "),
            $"WC15 a failure's words kept whole: the head ({head.Length} chars) in the evidence, the candidate fact, the chest's way ('{tail}'); the reason ({reason.Length} chars) in the words ('{left}'), the log line, the leave-out table");
        var memLayer = RoslynRules.Parse("AIWayLayer.Memory.cs");
        var fromEnd = RoslynRules.FindMethod(memLayer, "FromEnd", "Memory");
        var moveRun = RoslynRules.Parse("Core/AIMoveRun.cs");
        var gatherScr = RoslynRules.Parse("Core/AIGatherScript.cs");
        var moveScr = RoslynRules.Parse("AIBrain.MoveScript.cs");
        bool HasCutOn(SyntaxNode root, string firstArg)
            => root.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(inv => RoslynRules.MatchesCall(inv, "Cut") && inv.ArgumentList.Arguments.Count > 0
                    && RoslynRules.Compact(inv.ArgumentList.Arguments[0].Expression) == firstArg);
        var planEndRecord = RoslynRules.FindMethod(RoslynRules.Parse("Core/AIWayNotes.cs"), "PlanEndRecord", "WayNotes");
        bool endWhole = RoslynRules.HasCall(fromEnd, "WayNotes.PlanEndRecord") && RoslynRules.HasCall(planEndRecord, "EndEvidence")
            && !HasCutOn(fromEnd, "e.FailHead") && !HasCutOn(fromEnd, "e.Reason");
        bool runWhole = !HasCutOn(moveRun, "reason") && RoslynRules.HasCall(moveRun, "DropHead")
            && RoslynRules.CountMemberAccess(moveRun, "f.DestWhy") == 1;
        bool gatherWhole = RoslynRules.HasCall(gatherScr, "DropHead");
        bool moveDestWhy = RoslynRules.HasCall(moveScr, "AIGoalFeatures.StallNote") && RoslynRules.HasAssignmentTo(moveScr, "f.DestWhy");
        Check(endWhole && runWhole && gatherWhole && moveDestWhy,
            $"WC15 AST wiring: FromEnd whole ({endWhole}), MoveRun no Cut(reason) & single f.DestWhy ({runWhole}), GatherScript DropHead ({gatherWhole}), MoveScript DestWhy ({moveDestWhy})");
    }

    // GC5 (the craft materials and the chest items): a chest found with no way lately is never skipped there — counted and taken after
    // the chests with a way; the base room count (a new chest's place) still leaves it out (the code's own choice)
    static void MaterialsOrder()
    {
        var pm = RoslynRules.Parse("Core/AIPlanMaterials.cs");
        var cs = RoslynRules.Parse("Core/AIChestSort.cs");
        var bse = RoslynRules.Parse("AIBase.cs");
        Check(RoslynRules.HasCall(pm, "w.ChestRoute") && RoslynRules.HasIdentifier(pm, "wayFirst")
              && cs.DescendantNodes().OfType<ForStatementSyntax>().Any(fs => RoslynRules.Compact(fs.Condition).Contains("<2"))
              && RoslynRules.HasCall(bse, "AIChestWay.Of"),
            "GC5 AST: AIPlanMaterials/AIChestSort order no-way chests after reachable ones; AIBase room count checks AIChestWay.Of");
    }

    // TX1 · TX2 · TX3: the facts the code left out said in the policy's form — where in game words (no inner key), what blocked, what lets it
    // go (every reason has its words); goal_stalled carries left-out candidates; the edge facts of a left-out dig found
    // by its key, not by the line's head
    static void LeftOutWords()
    {
        var bad = new List<string>();
        foreach (WayReason w in Enum.GetValues(typeof(WayReason)))
        {
            if (w == WayReason.None) continue;
            string until = WayNotes.UntilSay(w, 30f);
            if (string.IsNullOrEmpty(until) || until.Contains("초 남음")) bad.Add(w.ToString());
        }
        var r = new WayFail { Reason = WayReason.DeadEnd, Words = "막다른 길" };
        string exit = WayNotes.LeftOut("exit:12,3", r, float.PositiveInfinity), dig = WayNotes.LeftOut("dig:85,23", new WayFail { Reason = WayReason.PlanNone, Words = "길 못 찾음: 벽" }, 142f, "기억한 광석 CopperOre");
        var goalsRoot = RoslynRules.Parse("AIGoals.cs");
        var candRoot = RoslynRules.Parse("AIBrain.Candidates.cs");
        var afterBuild = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.Loop.Cycle.cs"), "CheckGoalAfterBuild");
        var xpRoot = RoslynRules.Parse("AIExpedition.cs");
        var obsCore = RoslynRules.Parse("Core/AIReportObs.cs");
        bool tx2 = RoslynRules.HasMemberAccess(goalsRoot, "GoalBlockedKind.FeatureStall")
            && RoslynRules.HasMemberAccess(goalsRoot, "GoalBlockedKind.Inventory")
            && RoslynRules.HasMemberAccess(goalsRoot, "GoalBlockedKind.Explore")
            && RoslynRules.HasMemberAccess(afterBuild, "S._skippedCandidates")
            && RoslynRules.HasMemberAccess(goalsRoot, "GoalCompletion.FollowTimeout")
            && RoslynRules.HasMemberAccess(obsCore, "AIStallText.SkippedLabel");
        bool tx3 = RoslynRules.HasCall(candRoot, "skippedKeys.IndexOf") && RoslynRules.HasCall(candRoot, "AIWayLayer.Choices.Mark");
        bool xpOk = RoslynRules.HasCall(xpRoot, "WayNotes.UntilSay") && RoslynRules.HasIdentifier(xpRoot, "UntilSep");
        // Structural short names for non-cell keys built from actual production candidate fields (no desc re-parsing).
        string craftKey = "craft:CopperBar:v0:12.3:r0:1:1";
        var keyOnly = new[]
        {
            WayNotes.PlaceSay(craftKey), WayNotes.PlaceSay("station:Furnace@6,-7"), WayNotes.PlaceSay("eat:Mushroom"), WayNotes.PlaceSay("break:123"),
            WayNotes.PlaceSay("smelt:put:7:1:0:4"), WayNotes.PlaceSay("smelt:take:7:1:4"), WayNotes.PlaceSay("smelt:clear:7:1:0:2"),
            WayNotes.PlaceSay("attack:55:secondary"), WayNotes.PlaceSay("attack:55:summon"),
            WayNotes.PlaceSay("inventory:inspect:42.1"), WayNotes.PlaceSay("inventory:sort_bag:0.0:0"),
            WayNotes.PlaceSay("away:near"), WayNotes.PlaceSay("away:far"),
        };
        bool keyOnlyOk = keyOnly[0] == "제작 CopperBar" && keyOnly[1] == "시설 Furnace (6,-7)" && keyOnly[2] == "먹기 Mushroom" && keyOnly[3] == "부수기"
            && keyOnly[4] == "가공 넣기" && keyOnly[5] == "가공 꺼내기" && keyOnly[6] == "가공 비우기"
            && keyOnly[7] == "보조 공격" && keyOnly[8] == "소환 공격"
            && keyOnly[9] == "상자 살펴보기" && keyOnly[10] == "가방 정렬"
            && keyOnly[11] == "거리 벌리기" && keyOnly[12] == "멀리 벗어나기";
        // Cell keys keep baseline PlaceSay unchanged (including farm:fill, farmwait, edgerepair, doorclose, groundfix, retreat).
        bool cellPlaceSayOk = WayNotes.PlaceSay("farm:fill:8,9") == "대상 (8,9)"
            && WayNotes.PlaceSay("farmwait:8,9") == "대상 (8,9)"
            && WayNotes.PlaceSay("edgerepair:8,9") == "대상 (8,9)"
            && WayNotes.PlaceSay("edgefill:0:8,9") == "대상 (8,9)"
            && WayNotes.PlaceSay("doorclose:8,9") == "대상 (8,9)"
            && WayNotes.PlaceSay("groundfix:8,9") == "대상 (8,9)"
            && WayNotes.PlaceSay("retreat:8,9") == "대상 (8,9)"
            && WayNotes.PlaceSay("dig:5,5") == "파기 칸 (5,5)"
            && WayNotes.PlaceSay("inventory:errand_take:5,2:7:-1:-1:1") == "상자 (5,2)";
        // Labels in older records still have to be readable without the former action factories.
        const string fightProdLabel = "조금씩 물러나며 적 Caveling 계속 치기";
        const string moveProdLabel = "뒤(적 반대쪽)로 걷기(치지 않음)";
        var prodCases = new (string name, string kind, string key, string mode, string item, string label, bool hasTile, int tx, int ty, string want)[]
        {
            ("craft-hand", "craft", "craft:CopperBar:v0:1.1:r0:1:1", "", "CopperBar", "hand", false, 0, 0, "제작 CopperBar"),
            ("craft-station", "craft", "craft:IronSword:v0:2.7:r1:1:1", "", "IronSword", "station:IronAnvil@6,-7", false, 0, 0, "제작 IronSword"),
            ("place-basefill", "place", "place:DirtWall@3,4", "", "DirtWall", "basefill", true, 3, 4, "놓기 DirtWall (3,4)"),
            ("place-station", "place", "place:WoodenWorkBench@6,-7", "", "WoodenWorkBench", "", true, 6, -7, "놓기 WoodenWorkBench (6,-7)"),
            ("place-door-out", "place", "place:WoodenDoor@5,6:out", "", "WoodenDoor", "", true, 5, 6, "놓기 WoodenDoor (5,6) 바깥"),
            ("placetiles", "placetiles", "placetiles:DirtWall@3,4", "", "DirtWall", "", false, 0, 0, "여러 칸 놓기 DirtWall (3,4)"),
            ("edgefill-out", "edgefill", "edgefill:0:5,6:out", "", "", "", false, 0, 0, "둘레 메우기 (5,6) 바깥"),
            ("edgerepair-out", "edgerepair", "edgerepair:5,6:out", "", "", "", false, 0, 0, "둘레 수리 (5,6) 바깥"),
            ("take-regular", "take", "take:42:CopperOre", "", "CopperOre", "", true, 5, 2, "꺼내기 CopperOre (5,2)"),
            ("take-stored-chest", "take", "take:42:Chest", "", "Chest", "넣어 둔 상자 꺼내기", true, 5, 2, "꺼내기 Chest (5,2)"),
            ("store-item", "store", "store:42", "", "CopperOre", "", true, 5, 2, "넣기 CopperOre (5,2)"),
            ("store-any", "store", "store:42", "", "", "", true, 5, 2, "넣기 (5,2)"),
            ("eat", "eat", "eat:Mushroom", "", "Mushroom", "", false, 0, 0, "먹기 Mushroom"),
            ("break-obj", "break", "break:88", "", "", "Pot", true, 12, -3, "부수기 Pot (12,-3)"),
            ("break-wild-crop", "break", "break:91", "", "", "HeartBerryPlant", true, 4, 2, "부수기 HeartBerryPlant (4,2)"),
            ("smelt-put", "smelt", "smelt:put:7:1:0:4", "put", "CopperOre", "", true, 6, -7, "가공 넣기 CopperOre (6,-7)"),
            ("smelt-take", "smelt", "smelt:take:7:1:4", "take", "CopperBar", "", true, 6, -7, "가공 꺼내기 CopperBar (6,-7)"),
            ("smelt-clear", "smelt", "smelt:clear:7:1:0:2", "clear", "TinBar", "", true, 6, -7, "가공 비우기 TinBar (6,-7)"),
            ("smeltwait", "smeltwait", "smeltwait:pickupwait:7:1", "", "", "", true, 6, -7, "가공 대기 (6,-7)"),
            ("cook-put", "cook", "cook:put:3:1:10:0:0:11:0:1:20:0:0:4", "put", "Mushroom", "", true, 2, 3, "요리 넣기 Mushroom (2,3)"),
            ("cook-fill", "cook", "cook:fill:3:1:10:0:0:11:0:1:20:0:1:4", "fill", "Mushroom", "", true, 2, 3, "요리 넣기 Mushroom (2,3)"),
            ("cook-take", "cook", "cook:take:3:1:0:0:-1:0:0:-1:20:0:2:4", "take", "HeartBerryPudding", "", true, 2, 3, "요리 꺼내기 HeartBerryPudding (2,3)"),
            ("cook-clear", "cook", "cook:clear:3:1:10:0:0:0:0:-1:10:0:0:2", "clear", "Mushroom", "", true, 2, 3, "요리 비우기 Mushroom (2,3)"),
            ("cook-clearout", "cook", "cook:clearout:3:1:0:0:-1:0:0:-1:20:0:2:2", "clearout", "HeartBerryPudding", "", true, 2, 3, "요리 비우기 HeartBerryPudding (2,3)"),
            ("cookwait", "cookwait", "cookwait:3:1", "wait", "", "", true, 2, 3, "요리 대기 (2,3)"),
            ("farm-hoe", "farm", "farm:hoe:WoodHoe#v0:s0:a0:v0:n2:8,9;8,10:src0=0,1,0", "hoe", "WoodHoe", "", true, 8, 9, "밭 갈기 (8,9)"),
            ("farm-water", "farm", "farm:water:WateringCan#v0:s1:a0:v0:n2:8,9;8,10:src1=0,5,0", "water", "WateringCan", "", true, 8, 9, "물 주기 (8,9)"),
            ("farm-fill", "farm", "farm:fill:WateringCan#v0:s1:a0:v0:n1:8,9:src1=0,0,0", "fill", "WateringCan", "", true, 8, 9, "물 채우기 (8,9)"),
            ("farm-plant", "farm", "farm:plant:seeder:WoodHoe#v0:s0:seedHeartBerrySeed#v0:n2:8,9;8,10:seed2=4", "plant", "HeartBerrySeed", "", true, 8, 9, "심기 HeartBerrySeed (8,9)"),
            ("farm-harvest", "farm", "farm:harvest:attack:n2:8,9;8,10", "harvest", "", "", true, 8, 9, "수확 (8,9)"),
            ("maintain-repair", "maintain", "maintain:repair:1.1:s12:WoodSword:2.1:i0:max100:one", "repair", "WoodSword", "", true, -81, 33, "수리 WoodSword (-81,33)"),
            ("maintain-salvage", "maintain", "maintain:salvage:1.1:s12:WoodSword:2.1:i0:one", "salvage", "WoodSword", "", true, -81, 33, "분해 WoodSword (-81,33)"),
            ("maintain-upgrade", "maintain", "maintain:upgrade:1.1:s12:WoodSword:2.1:i0:level1>2:one", "upgrade", "WoodSword", "", true, -81, 33, "강화 WoodSword (-81,33)"),
            ("maintain-recover", "maintain", "maintain:recover:1.1:p3:WoodSword:2.1:i0:level1>2:one", "recover", "WoodSword", "", true, -81, 33, "정비 회수 WoodSword (-81,33)"),
            ("maintain-salvage-return", "maintain", "maintain:salvage_return:1.1:p3", "salvage_return", "WoodSword", "", true, -81, 33, "분해대 회수 WoodSword (-81,33)"),
            ("inv-equip", "inventory", "inventory:equip:10:40", "equip", "CopperSword", "", false, 0, 0, "장착 CopperSword"),
            ("inv-unequip", "inventory", "inventory:unequip:40:10", "unequip", "CopperSword", "", false, 0, 0, "해제 CopperSword"),
            ("inv-hold", "inventory", "inventory:hold:3:3", "hold", "CopperPickaxe", "", false, 0, 0, "손에 들기 CopperPickaxe"),
            ("inv-use", "inventory", "inventory:use:1:10:1:5:1:100:0:0:1:0", "use", "HealthPotion", "", false, 0, 0, "사용 HealthPotion"),
            ("inv-move", "inventory", "inventory:move:1:10:1:15:1:100:0:0:1:0", "move", "CopperOre", "", false, 0, 0, "칸 옮기기 CopperOre"),
            ("inv-store", "inventory", "inventory:store:42.1:10:CopperOre:v0:0:0:0:4", "store", "CopperOre", "", false, 0, 0, "보관 CopperOre"),
            ("inv-take", "inventory", "inventory:take:42.1:0:CopperOre:v0:0:0:10:4", "take", "CopperOre", "", false, 0, 0, "꺼내기 CopperOre"),
            ("inv-drop", "inventory", "inventory:drop:10:4", "drop", "CopperSword", "", false, 0, 0, "버리기 CopperSword"),
            ("inv-give", "inventory", "inventory:give:10:4:Host", "give", "CopperSword", "", false, 0, 0, "건네기 CopperSword"),
            ("inv-inspect", "inventory", "inventory:inspect:42.1", "inspect", "", "", false, 0, 0, "상자 살펴보기"),
            ("inv-sort-bag", "inventory", "inventory:sort_bag:0.0:0", "sort_bag", "", "", false, 0, 0, "가방 정렬"),
            ("inv-quickstack-nearby", "inventory", "inventory:quickstack_nearby:0.0:0", "quickstack_nearby", "", "", false, 0, 0, "근처 상자 빠른 쌓기"),
            ("inv-sort-chest", "inventory", "inventory:sort_chest:42.1:0", "sort_chest", "", "", false, 0, 0, "열린 상자 정렬"),
            ("inv-quickstack-chest", "inventory", "inventory:quickstack_chest:42.1:0", "quickstack_chest", "", "", false, 0, 0, "열린 상자 빠른 쌓기"),
            ("inv-preset-2", "inventory", "inventory:preset:0.0:1", "preset", "", "", false, 0, 0, "프리셋 2 전환"),
            ("inv-errand-take", "inventory", "inventory:errand_take:5,2:102:-1:-1:1", "errand_take", "CopperOre", "", false, 0, 0, "상자 꺼내기 CopperOre (5,2)"),
            ("inv-errand-store", "inventory", "inventory:errand_store:5,2:102:0:10:4", "errand_store", "CopperOre", "", false, 0, 0, "상자 보관 CopperOre (5,2)"),
            ("inv-errand-equip", "inventory", "inventory:errand_equip:5,2:105:-1:-1:1", "errand_equip", "CopperSword", "", false, 0, 0, "상자 장착 CopperSword (5,2)"),
            ("inv-errand-hold", "inventory", "inventory:errand_hold:5,2:106:-1:-1:1", "errand_hold", "CopperPickaxe", "", false, 0, 0, "상자 들기 CopperPickaxe (5,2)"),
            ("inv-errand-sort", "inventory", "inventory:errand_sort:5,2:0:-1:-1:1", "errand_sort", "", "", false, 0, 0, "상자 정렬 (5,2)"),
            ("inv-errand-stack", "inventory", "inventory:errand_stack:5,2:0:-1:-1:1", "errand_stack", "", "", false, 0, 0, "상자 빠른 쌓기 (5,2)"),
            ("inv-errand-look", "inventory", "inventory:errand_look:5,2:0:-1:-1:1", "errand_look", "", "", false, 0, 0, "상자 살펴보기 (5,2)"),
            ("attack-base", "attack", "attack:55", "", "", "Caveling", true, 1, 2, "공격 Caveling"),
            ("attack-secondary", "attack", "attack:55:secondary", "secondary", "", "Caveling", false, 0, 0, "보조 공격 Caveling"),
            ("attack-summon", "attack", "attack:55:summon", "summon", "", "Caveling", false, 0, 0, "소환 공격 Caveling"),
            ("attacknow", "attacknow", "attacknow:55", "", "", "Caveling", true, 1, 2, "지금 치기 Caveling"),
            ("wield", "wield", "wield:inventory:hold:3:3", "", "CopperSword", "", false, 0, 0, "무기 들기 CopperSword"),
            ("fight-prod", "fight", "fight:55:back", "", "", fightProdLabel, true, 1, 2, "조금씩 물러나며 적 Caveling 계속 치기"),
            ("move-prod", "move", "move:back", "", "", moveProdLabel, false, 0, 0, "뒤(적 반대쪽)로 걷기(치지 않음)"),
            ("follow", "follow", "follow:7", "", "", "Host", true, 3, 4, "따라가기 Host"),
            ("sleep", "sleep", "sleep:11:1", "", "", "", true, 1, 2, "잠자기 (1,2)"),
            ("grave", "grave", "grave:9", "", "", "내 무덤", true, 4, 5, "회수 내 무덤 (4,5)"),
            ("away-near", "away", "away:near", "", "", "", true, 4, 5, "거리 벌리기"),
            ("away-far", "away", "away:far", "", "", "", true, 4, 5, "멀리 벗어나기"),
            ("wait", "wait", "wait", "", "", "", false, 0, 0, "기다리기"),
            ("expedition-resume", "expedition_resume", "expedition_resume", "", "", "", false, 0, 0, "원작업 재개"),
            ("gather-group", "gather_group", "gather:break:1|break:2", "", "CopperOre", "보이는 채집 묶음", true, 4, 5, "묶음 채집 CopperOre (4,5)"),
        };
        var headDiff = new List<string>();
        foreach (var c in prodCases)
        {
            string got = AIChoiceHead.Short(c.kind, c.key, c.mode, c.item, c.label, c.hasTile, c.tx, c.ty);
            if (got != c.want) headDiff.Add($"{c.name}: got '{got}' want '{c.want}'");
        }
        // Source-extracted coverage: every production AICandidate kind (except explicit non-surface control kinds) and every mode is mapped by AIChoiceHead.Verb.
        var nonSurfaceKinds = new HashSet<string>(StringComparer.Ordinal) { "continue", "stop_action", "inventory_menu", "life_nav", "expedition_nav" };
        var unmappedKinds = new List<string>();
        foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string s = System.IO.File.ReadAllText(f);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, @"new\s+AICandidate\s*\{[^}]*\bkind\s*=\s*""([^""]+)"""))
            {
                string k = m.Groups[1].Value;
                if (nonSurfaceKinds.Contains(k)) continue;
                if (AIChoiceHead.Verb(k, "") == "대상" && !unmappedKinds.Contains(k)) unmappedKinds.Add(k);
            }
        }
        var unmappedModes = new List<string>();
        void CheckModes(string kind, string fallback, IEnumerable<string> modes)
        {
            foreach (var mo in modes) if (AIChoiceHead.Verb(kind, mo) == fallback) unmappedModes.Add($"{kind}:{mo}");
        }
        CheckModes("farm", "농사", new[] { "hoe", "water", "plant", "harvest", "fill" });
        CheckModes("maintain", "정비", new[] { "repair", "salvage", "upgrade", "recover", "salvage_return" });
        CheckModes("smelt", "가공", new[] { "put", "take", "clear" });
        CheckModes("cook", "요리", new[] { "put", "fill", "take", "clear", "clearout" });
        CheckModes("attack", "공격", new[] { "secondary", "summon" });
        CheckModes("away", "물러나기", new[] { "near", "far" });
        var invModes = new HashSet<string>(StringComparer.Ordinal) { "equip", "unequip", "hold", "use", "move", "store", "take", "drop", "give", "inspect" };
        foreach (string f in new[] { "AIInventory.cs", "AIInventoryMenu.cs" })
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(NoProgressTests.Src(f), @"\bmode\s*=\s*""([^""]+)""|case\s*""(errand_[^""]+)"""))
                invModes.Add(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        CheckModes("inventory", "가방 조작", invModes);
        bool cellKeyOk = AIChoiceHead.HasCellKey("exit:19,-3") && AIChoiceHead.HasCellKey("dig:5,5")
            && !AIChoiceHead.HasCellKey("inventory:errand_take:2,-12:7:0:1:1")
            && !AIChoiceHead.HasCellKey("craft:CopperBar:v0") && !AIChoiceHead.HasCellKey("edgefill:0:5,6:out")
            && !AIChoiceHead.HasCellKey("edgerepair:5,6:out") && !AIChoiceHead.HasCellKey("place:WoodenDoor@5,6:out");
        bool noCandHead = !RoslynRules.HasIdentifier(RoslynRules.Parse("Core/AIWayNotes.cs"), "CandHead")
            && RoslynRules.HasAssignmentTo(RoslynRules.Parse("AIBrain.Candidates.Gather.cs"), "targetLabel")
            && RoslynRules.HasAssignmentTo(RoslynRules.Parse("AIFarm.cs"), "targetLabel")
            && RoslynRules.HasAssignmentTo(RoslynRules.Parse("AIBrain.Candidates.Combat.cs"), "targetLabel")
            && RoslynRules.HasAssignmentTo(RoslynRules.Parse("AIBrain.Candidates.Follow.cs"), "targetLabel");
        Check(keyOnlyOk && cellPlaceSayOk && headDiff.Count == 0 && unmappedKinds.Count == 0 && unmappedModes.Count == 0 && cellKeyOk && noCandHead,
            $"TX1b structural choice heads ({prodCases.Length} cases): keyOnly={keyOnlyOk}, cellPlaceSay={cellPlaceSayOk}, cellKey={cellKeyOk}, noCandHead={noCandHead}, unmappedKinds=[{string.Join(",", unmappedKinds)}], unmappedModes=[{string.Join(",", unmappedModes)}], diff={string.Join(" | ", headDiff)}");
        Check(bad.Count == 0 && exit == "출구 (12,3): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름"
              && dig == "기억한 광석 CopperOre (85,23): 길 못 찾음: 벽 — 지도가 바뀌거나(파기·놓기·새로 봄) 더 센 곡괭이를 쥐면 다시 재 보고 길이 나오면 다시 고름, 늦어도 142초 뒤"
              && WayNotes.PlaceSay("dig:5,5") == "파기 칸 (5,5)" && WayNotes.PlaceSay("inventory:errand_take:2,-12:7:0:1:1") == "상자 (2,-12)" && !WayNotes.PlaceSay("follow:9").Contains(":")
              && tx2 && tx3 && xpOk && RoslynRules.HasCall(afterBuild, "AIGoals.CheckAfterBuild"),
            $"TX1 · TX2 · TX3 the left-out facts in the policy's form ('{exit}', '{dig}'), every reason with what lets it go ({string.Join(" ", bad)}); goal_stalled carries them ({tx2}); the edge facts by the key ({tx3}); the expedition's left-out goal ways ({xpOk})");
    }

    // GC5: the order the chests of an asked store / take are tried in — no record, a walk failed there, a way not found; the chest record read
    // wherever the body stands (a past failure only orders: the pickers never skip a chest for it)
    static void ChestOrder()
    {
        var me = new WayMemoryTests.Me { B = (0, 0) }; var m = new AIWayMemory();
        m.NotePlanNone(me, 9, 9, "길 없음", "chest:9,9", null, true, 1);
        N(m, me, WayPlace.Tile(5, 5, 0f, false, "inventory:errand_store:5,5:7:0:1:1"), WayReason.Failed, "k");
        me.B = (200, 200);
        bool table = WayChestOrder.Rank(WayReason.None) == 0 && WayChestOrder.Rank(WayReason.Failed) == 1 && WayChestOrder.Rank(WayReason.PlanNone) == 2;
        bool read = m.ChestRec(me, 1, 1) == WayReason.None && m.ChestRec(me, 5, 5) == WayReason.Failed && m.ChestRec(me, 9, 9) == WayReason.PlanNone;
        var menuRoot = RoslynRules.Parse("AIInventoryMenu.cs");
        var depRoot = RoslynRules.Parse("AIShare.Deposits.cs");
        var srRoot = RoslynRules.Parse("AIShare.StoreRoute.cs");
        bool wired = RoslynRules.HasCall(menuRoot, "AIWayLayer.Memory.ChestRank")
            && (RoslynRules.HasCall(depRoot, "PickByWay") || RoslynRules.HasCall(srRoot, "PickByWay"))
            && !menuRoot.DescendantNodes().OfType<IfStatementSyntax>().Any(i => RoslynRules.HasCall(i.Condition, "ChestRank") && i.Statement.DescendantNodesAndSelf().OfType<ContinueStatementSyntax>().Any());
        Check(table && read && wired, $"GC5 the asked chests' order: no record < a walk failed < a way not found ({table}), read wherever the body stands ({read}); the pickers order by it, none skipped ({wired})");
    }

    // CT-B1 · CT-B2 · CT-G1 · CT-G2: the words — a fact known before any walk (the chest, when it was seen before the block, what lets it go), the
    // chest tried once and why, the chests not gone to yet (4 and '외 n곳'), a where-less take that saw the item nowhere
    static void ChestWords()
    {
        string named = CraftScriptState.NamedStoreNote("chest:2,-12", true, "", "", "막힘 12분 전");
        string known = AIStockWords.KnownFactWords("아는 상자 5곳 모두 빈 칸 없다고 봄", new List<(int x, int y, string seen)> { (2, -12, "막힘 12분 전 봄"), (8, -4, "막힘 3분 전 봄"), (1, 1, ""), (3, 3, ""), (4, 4, "") }, "빈 칸이 생기거나 새 상자를 놓으면 넣을 수 있음");
        string walk = AIStockWords.TriedChestWords(2, -12, "Wood", false, "기억한 상자 chest:2,-12로 가지 못함: 길 막힘", ErrandFailKind.WalkBlocked);
        string shortOf = AIStockWords.TriedChestWords(2, -12, "Wood", false, "열어 보니 기억과 다름: Wood 기억 3개 → 지금 0개(꺼내려던 3개). 꺼내지 않음 — 지금 상자 …", ErrandFailKind.MissingItem);
        string room = AIStockWords.TriedChestWords(2, -12, "CopperBar", true, "열어 보니 CopperBar 5개가 다 들어가지 않음(지금 넣을 수 있는 양 2개). 넣지 않음 — 지금 상자 …", ErrandFailKind.ChestFull);
        // a long walk failure is said whole (the words are never cut)
        string longWhy = "기억한 상자 chest:2,-12로 가지 못함: " + string.Join(" · ", new[] { "(0,-3)에서 길 못 찾음", "둘레 벽 12개", "물 3칸", "용암 2칸", "막은 생물 슬라임", "문 닫힘", "곡괭이 약함", "어두운 끝", "다시 재 봐도 같음", "기지 설계 막음", "45초 전 실패", "그 뒤 바뀐 것 없음" });
        string walkLong = AIStockWords.TriedChestWords(2, -12, "Wood", false, longWhy, ErrandFailKind.WalkBlocked);
        Check(longWhy.Length > 120 && walkLong.Contains("(" + longWhy + ")") && !walkLong.Contains("…"), "TriedChestWords: a walk failure longer than 120 is said whole (" + longWhy.Length + " chars): " + walkLong);
        var six = new List<(int x, int y, string seen)>(); for (int i = 0; i < 6; i++) six.Add((i, i, i == 0 ? "Wood 3 있다고 봄, 막힘 5분 전 봄" : "안을 모름"));
        string others = AIStockWords.OtherChestsWords(six);
        string seenW = AIStockWords.SeenWords(true, 1000, false, 0, "Wood", 3, 1000 + 300, "막힘") + " / " + AIStockWords.SeenWords(false, 0, true, 0, "Wood", 0, 0, "막힘");
        string take = AIStockWords.TakeBlockNote("꺼낼 상자", 0, "Wood", false, false, null, null, null, seen: new List<(int x, int y, long seenUnix)> { (2, -12, 1000), (8, -4, 1000 - 540) }, nowUnix: 1000 + 180);
        Check(named == "지목한 상자 chest:2,-12는 막힘 12분 전 열어 봤을 때 빈 칸 없음 — 그 상자에 빈 칸이 생기거나 다시 열어 보면 넣을 수 있음"
              && known == "아는 상자 5곳 모두 빈 칸 없다고 봄 — (2,-12) 막힘 12분 전 봄 · (8,-4) 막힘 3분 전 봄 · (1,1) · (3,3) · 외 1곳. 빈 칸이 생기거나 새 상자를 놓으면 넣을 수 있음"
              && walk == "상자 (2,-12)에 Wood 꺼내러 갔으나 가는 길에서 막힘(기억한 상자 chest:2,-12로 가지 못함: 길 막힘) — 길이 열리면(막은 것이 비키거나 파이면) 꺼낼 수 있음"
              && shortOf.EndsWith("— 그 상자에 Wood이(가) 들어오면 꺼낼 수 있음") && room.EndsWith("— 그 상자에 빈 칸이 생기면 넣을 수 있음") && !walk.Contains("다시 고름") && !room.Contains("다시 고름")
              && others == "아직 안 가 본 상자: (0,0)(Wood 3 있다고 봄, 막힘 5분 전 봄) · (1,1)(안을 모름) · (2,2)(안을 모름) · (3,3)(안을 모름) · 외 2곳"
              && seenW == "Wood 3 있다고 봄, 막힘 5분 전 봄 / 안을 모름"
              && take == "꺼낼 상자 0개에 Wood 없음 — 아는 상자 가운데 Wood이(가) 있다고 본 곳 없음. 마지막으로 본 내용: 상자 (2,-12) 막힘 3분 전 열어 봄 · 상자 (8,-4) 막힘 12분 전 열어 봄. 상자를 새로 열어 보거나 Wood이(가) 상자에 들어오거나 Wood을(를) 구하면 꺼낼 수 있음",
            $"CT-B1 · B2 · G1 · G2 the words: '{named}' / '{known}' / '{walk}' / '{others}' / '{take}'");
    }

    // CS-1 · CT-G4 · CT-J1 · OS3 (the game side): the errand's goal taken at its start; its failed end kept for that goal (a new goal tries anew,
    // a cut while it looked is words only); the ① rules make the tried chest's words in one place, by the kind of step; no code sets the goal
    // again (the upper model decides)
    static void TriedOnceWiring()
    {
        RunErrandFailedScene();
        // C3 call-site wiring: AIInventory captures _errandGoal, CraftScript feeds ErrandFailedFor into CraftFacts & TriedChestNote
        var inv = RoslynRules.Parse("AIInventory.cs");
        var cs = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var sh = RoslynRules.Parse("AIShare.OwedStore.cs");
        SyntaxNode triedMethod = cs.DescendantNodes().OfType<LocalFunctionStatementSyntax>()
            .Single(lf => lf.Identifier.ValueText == "TriedChestNote");
        bool errandFailedAssign = cs.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Any(a => RoslynRules.Compact(a.Left) == "f.ErrandFailed" && RoslynRules.HasCall(a.Right, "AIBase.ErrandFailedFor"));
        Check(RoslynRules.HasCall(inv, "AIInventory.Errand") && RoslynRules.HasAssignmentTo(inv, "_errandGoal")
              && errandFailedAssign && RoslynRules.HasCall(cs, "TriedChestNote")
              && RoslynRules.HasCall(triedMethod, "AIPlanner.StoreStepKind") && RoslynRules.HasCall(triedMethod, "AIShare.OwedHostIs")
              && RoslynRules.HasStringLiteral(triedMethod, "지목한 상자만 시도함") && RoslynRules.HasStringLiteral(triedMethod, "아직 안 가 본 역할·넘침 상자")
              && !RoslynRules.HasCall(triedMethod, "SetGoal") && RoslynRules.HasCall(sh, "_owedBook.HostRouted"),
            "CS-1 · CT-G4 · CT-J1 · OS3 AST wiring: errand goal captured, CraftScript assigns f.ErrandFailed = AIBase.ErrandFailedFor(...) -> TriedChestNote, no SetGoal in TriedChestNote");
    }

    // the brain's own failure counts are gone (C1-2 owner files + C2 string literals)
    static void BrainCountsGone()
    {
        var brainFiles = new[]
        {
            "AIBrain.cs", "AIBrain.Loop.cs", "AIBrain.Loop.Build.cs", "AIBrain.Loop.Cycle.cs",
            "AIBrain.Loop.Motion.cs", "AIBrain.Candidates.cs",
            "AIBrain.Candidates.Combat.cs", "AIBrain.Candidates.Explore.cs"
        };
        var asm = RoslynRules.Parse("Core/AICandidateAssembler.cs");
        var w = RoslynRules.Parse("Core/AIWFields.cs");
        var left = new List<string>();
        foreach (var bf in brainFiles)
        {
            var r = RoslynRules.Parse(bf);
            foreach (var n in new[] { "_fails", "_failKeys", "_failTiles", "_wayFails", "FailMemorySeconds" })
                if (RoslynRules.HasIdentifier(r, n)) left.Add($"{bf} {n}");
        }
        foreach (var n in new[] { "LeaveOutAfter", "FailNote", "RecordFailure", "WayFailure", "TerrainKey", "ReleaseAfterTerrainChange", "MovedTiles" })
            if (RoslynRules.HasIdentifier(asm, n)) left.Add("AICandidateAssembler " + n);
        if (RoslynRules.HasStringLiteral(asm, "그 뒤 대상이 옮겨감")) left.Add("AICandidateAssembler lit:그 뒤 대상이 옮겨감");
        foreach (var n in new[] { "AIBrain.State._fails\t", "AIBrain.State._failTiles\t", "AIBrain.State._wayFails\t" })
            if (RoslynRules.HasStringLiteral(w, n)) left.Add("AIWFields " + n.Trim());
        Check(left.Count == 0, $"the brain's own failure counts are gone (owner-scoped AST + string literals): {string.Join(", ", left)}");
    }

    // WC10: Mark and MarkAdded preserve the owning script’s rows until selection.
    static void ScriptBuild()
    {
        var cand = RoslynRules.Parse("AIBrain.Candidates.cs");
        var complete = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.Loop.Cycle.cs"), "CompletePreparationSteps");
        bool orderOk = RoslynRules.OrderOk(complete,
            n => RoslynRules.CallSpan(n, "StepScriptPickSafe"),
            n => RoslynRules.CallSpan(n, "StepScriptSuppressAfterBuildCheck"),
            n => RoslynRules.CallSpan(n, "CheckGoalAfterBuild"));
        bool markOwned = cand.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Any(inv => RoslynRules.MatchesCall(inv, "AIWayLayer.Choices.Mark") && RoslynRules.HasCall(inv.ArgumentList, "StepScriptInCharge"));
        Check(markOwned && !RoslynRules.HasIdentifier(cand, "_fails") && orderOk,
            $"WC10 script ownership at Mark ({markOwned}), selection precedes the goal check ({orderOk})");
    }

    // WC11: the follow goal's way failed for want of a path — by the end's own value (NoWayEnd), not by its words; an act failed too
    static void FollowWay()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        m.Note(WayPlace.Choice("follow:7", (10, 10)), WayReason.Failed, "k", new WayEvidence { Blocks = "길 없음", NoWayEnd = false }, 1, "실패: 길 없음", me.T, me.Unix);
        bool words = m.LastByKey("follow:7", r => r.Ev.NoWayEnd, me) == null;
        m.Note(WayPlace.Choice("follow:8", (10, 10)), WayReason.ActFailed, "k", new WayEvidence { Blocks = "막힘", NoWayEnd = true }, 1, "실패", me.T, me.Unix);
        bool act = m.LastByKey("follow:8", r => r.Ev.NoWayEnd, me) != null;
        m.Note(WayPlace.Choice("follow:9", (10, 10)), WayReason.Failed, "k", new WayEvidence { Blocks = "막힘", NoWayEnd = true }, 1, "실패", me.T, me.Unix);
        bool end = m.LastByKey("follow:9", r => r.Ev.NoWayEnd, me) != null;
        me.T = 46f; bool gone = m.LastByKey("follow:9", r => r.Ev.NoWayEnd, me) == null;
        Check(words && act && end && gone, $"WC11 D16: the end's value says no way ({end}), words alone do not ({words}); an act failed too ({act}); past 45 s none ({gone})");
    }

    // WC12: a way not found the gather script noted leaves the automatic dig of that cell out
    static void GatherPlanNone()
    {
        var me = new WayMemoryTests.Me { B = (0, 0) }; var m = new AIWayMemory();
        m.NotePlanNone(me, 85, 23, "목표 쪽으로 아는 땅에서 더 가까워질 길 없음", "dig:85,23", null, true, 1);
        var v = m.AskChoice(WayChooser.Code, Dig(85, 23), me);
        Check(v.Skip && v.Rec.Reason == WayReason.PlanNone, $"WC12 the gather script's way not found leaves the automatic dig out ({v.Kind})");
    }

    // WC13: the follow goal's host candidate is the code's (as D5 was): one failure kept with its fact, a second (the host a tile on)
    // left out 45 s, the host three tiles on — another target, 46 s on — kept
    static void FollowCode()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        WayChoiceAsk F(int x) => new WayChoiceAsk { Kind = "follow", Key = "follow:7", HasTile = true, X = x, Y = 10 };
        void Fail(int x) => m.Note(WayPlace.Choice("follow:7", (x, 10)), WayReason.Failed, WayNotes.Shape("길 없음(0.0초)"), new WayEvidence { Blocks = "길 없음" }, 1, "실패: 길 없음", me.T, me.Unix);
        Fail(10); var v1 = m.AskChoice(WayChooser.Code, F(10), me); string note = m.ChoiceNote(v1.Rec, WayChooser.Code, me.Unix);
        Fail(11); var v2 = m.AskChoice(WayChooser.Code, F(11), me);
        var v3 = m.AskChoice(WayChooser.Code, F(14), me);
        me.T = 46f; var v4 = m.AskChoice(WayChooser.Code, F(11), me);
        Check(v1.Kind == WayVerdictKind.UseWithFact && note.Contains("한 번 더 실패하면 45초 동안 후보에서 빠짐") && v2.Skip && v3.Kind == WayVerdictKind.Use && v4.Kind == WayVerdictKind.Use,
            $"WC13 follow: once kept with its fact ({v1.Kind}), twice left out ({v2.Kind}), the host three tiles on another ({v3.Kind}), 46 s on kept ({v4.Kind})");
    }

    // WC14 (the game side): the direct errand asked by its chest's cell (ErrandChestTile, the same function the entrance's KeyPlace calls);
    // Explore and Follow query the shared failure memory.
    static void BrainWiring()
    {
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var fo = RoslynRules.Parse("AIBrain.Candidates.Follow.cs");
        var keyPlace = RoslynRules.FindMethod(RoslynRules.Parse("Core/AIWayNotes.cs"), "KeyPlace", "WayNotes");
        Check(RoslynRules.HasCall(keyPlace, "ErrandChestTile")
              && !RoslynRules.HasIdentifier(ex, "_fails") && !RoslynRules.HasIdentifier(fo, "_fails") && !RoslynRules.HasIdentifier(fo, "_wayFails")
              && RoslynRules.HasCall(ex, "AIWayLayer.Choices.BlindNear"),
            "WC14 AST wiring: KeyPlace calls ErrandChestTile; Explore/Follow have no _fails/_wayFails; Explore calls BlindNear");
    }

    // WC4b: the entrance notes an act that is not a walk (a mine, a dig, a break) and a walk the blast filter held at the key's Choice
    // place: the move rules' dig row, the gather script's dig and mine rows and the blind dig at the same cell do not meet it (3a · 3b as
    // they were — the gather script's own act failed once leaves its row in); the candidate query sees it
    static void ActsAtTheEntrance()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var rowAsk = (WayAskFor)typeof(MoveRunState).GetField("RowAsk", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var gatherAsk = (WayAskFor)typeof(GatherScriptState).GetField("GatherAsk", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var notes = new List<string>();
        foreach (var (key, walk, blast) in new[] { ("mine:5,5", false, false), ("dig:5,5", true, true), ("break:5,5", false, false) })
        {
            var e = new WalkEnd { Status = WalkEndStatus.Failed, ChoiceKey = key, RunKey = key, FailKey = "캐지 못함", FailHead = "캐지 못함" };
            var why = WayNotes.OfEnd(e, walk, false, blast);
            var place = WayNotes.PlaceOfEnd(e, why == WayReason.ActFailed);
            var r = m.Note(place, why, WayNotes.Shape(e.FailKey), new WayEvidence { Blocks = e.FailHead }, WayNotes.ActOther, "실패: 캐지 못함", me.T, me.Unix);
            notes.Add($"{why} {r.Place.Text}");
        }
        bool choice = notes.TrueForAll(n => n.StartsWith("ActFailed choice(") && n.EndsWith("@5,5)"));
        bool row = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5), me, rowAsk).Skip;
        bool gather = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5), me, gatherAsk).Skip;
        bool blind = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5, 0f, true), me, new WayAskFor { Reasons = w => w != WayReason.ZeroStep }).Skip;
        var v = m.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "mine", Key = "mine:5,5", HasTile = true, X = 5, Y = 5 }, me);
        Check(choice && row && gather && blind && v.Kind == WayVerdictKind.UseWithFact && v.Rec.Reason == WayReason.ActFailed,
            $"WC4b the acts that are not walks at their Choice place ({string.Join(", ", notes)}); the move rules' row ({row}), the gather script's ({gather}), the blind dig ({blind}) do not meet them; the candidate query sees one ({v.Kind})");
    }

    // WM10 (the game side): the entrance notes every failure of a key at its place (an act at its Choice place), its sub key the
    // failure key with the numbers aside and whether its end said no way; a key done lets its walk and act failures go — no failure
    // without a place is dropped there any more
    // WM10 (A3: AIWayLayer.Memory execution scene deferred to phase 2; AST wiring checked here)
    static void EntranceWiring()
    {
        var mem = RoslynRules.Parse("AIWayLayer.Memory.cs");
        var fromEnd = RoslynRules.FindMethod(mem, "FromEnd", "Memory");
        var done = RoslynRules.FindMethod(mem, "Done", "Memory");
        Check(RoslynRules.HasCall(fromEnd, "WayNotes.PlanEndRecord")
              && RoslynRules.HasCall(fromEnd, "WayNotes.Shape") && RoslynRules.HasCall(fromEnd, "Done")
              && RoslynRules.HasCall(done, "h.Mem.ReleaseDone"),
            "WM10 AST wiring: AIWayLayer.Memory.FromEnd calls PlanEndRecord/Shape/Done; Done calls ReleaseDone");
    }

    // WC1: a walk failed once — kept with its fact (what lets it go); twice — left out; past 45 s — kept again. Named: kept at nine
    static void OnceTwice()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        N(m, me, WayPlace.Tile(5, 5, 0f, false, "dig:5,5"), WayReason.Failed, "막힘(#,#에서 #초)", "벽에 막힘");
        me.T = 12f; var v1 = m.AskChoice(WayChooser.Code, Dig(5, 5), me);
        string note = m.ChoiceNote(v1.Rec, WayChooser.Code, me.Unix);
        N(m, me, WayPlace.Tile(5, 5, 0f, false, "dig:5,5"), WayReason.Failed, "막힘(#,#에서 #초)", "벽에 막힘");
        var v2 = m.AskChoice(WayChooser.Code, Dig(5, 5), me);
        me.T = 12f + 46f; var v3 = m.AskChoice(WayChooser.Code, Dig(5, 5), me);
        var mn = new AIWayMemory(); me.T = 0f;
        for (int i = 0; i < 9; i++) N(mn, me, WayPlace.Tile(5, 5), WayReason.Failed, "k");
        var vn = mn.AskChoice(WayChooser.Named, Dig(5, 5), me);
        Check(v1.Kind == WayVerdictKind.UseWithFact && note.Contains("최근 이 대상에서 실패 1회(12초 전): 벽에 막힘.") && note.Contains("같은 까닭으로 45초 안에 한 번 더 실패하면 45초 동안 후보에서 빠짐")
              && v2.Skip && v2.Rec.Count == 2 && v3.Kind == WayVerdictKind.Use && vn.Kind == WayVerdictKind.UseWithFact && vn.Rec.Count == 9,
            $"WC1 a walk failed once: kept with its fact ({v1.Kind}, '{note}'); twice: left out ({v2.Kind}); 46 s on: kept ({v3.Kind}); named nine times: kept ({vn.Kind})");
    }

    // WC2: the judged states leave a choice the code made out at the first; the reasons the candidates are not asked about do not
    static void Judged()
    {
        var me = new WayMemoryTests.Me { B = (0, 0) }; var bad = new List<string>();
        var a = new AIWayMemory(); a.NotePlanNone(me, 5, 5, "길 없음", "dig:5,5", null, true, 1);
        if (!a.AskChoice(WayChooser.Code, Dig(5, 5), me).Skip) bad.Add("PlanNone");
        var b = new AIWayMemory(); b.NoteTripStop(me, (5, 5), (3, 3), (4, 4), 2, "멈춤", "dig:5,5");
        if (!b.AskChoice(WayChooser.Code, Dig(5, 5), me).Skip) bad.Add("TripStop");
        var c = new AIWayMemory(); N(c, me, WayPlace.Tile(5, 5), WayReason.NoPath);
        if (!c.AskChoice(WayChooser.Code, Dig(5, 5), me).Skip) bad.Add("NoPath");
        var d = new AIWayMemory(); N(d, me, WayPlace.Gate(5, 5, 0), WayReason.DeadEnd);
        if (!d.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "explore", Key = "exit:5,5", Mouth = new[] { (5, 5, -1) } }, me).Skip) bad.Add("DeadEnd");
        var e = new AIWayMemory(); N(e, me, WayPlace.Gate(5, 5, 0), WayReason.ZeroStep);
        if (e.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "explore", Key = "exit:5,5", Mouth = new[] { (5, 5, -1) } }, me).Kind != WayVerdictKind.Use) bad.Add("ZeroStep");
        var f = new AIWayMemory(); N(f, me, WayPlace.Tile(5, 5), WayReason.Fled);
        if (f.AskChoice(WayChooser.Code, Dig(5, 5), me).Kind != WayVerdictKind.Use) bad.Add("Fled");
        var g = new AIWayMemory(); g.NoteFill(me, 5, 5, FillKind.Water, "x", false);
        if (g.AskChoice(WayChooser.Code, Dig(5, 5), me).Kind != WayVerdictKind.Use) bad.Add("FillFailed");
        Check(bad.Count == 0, $"WC2 PlanNone · TripStop · NoPath · DeadEnd leave a choice the code made out at the first; ZeroStep · Fled · FillFailed are not asked: {string.Join(" ", bad)}");
    }

    // WC3: a moving target (the host followed): two failures a tile apart are one record (Count 2, left out); asked three tiles from
    // its last cell it is another target; a failure three tiles off is a new record
    static void Moving()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var r1 = N(m, me, WayPlace.Choice("follow:7", (10, 10)), WayReason.Failed, "길 없음");
        var r2 = N(m, me, WayPlace.Choice("follow:7", (11, 10)), WayReason.Failed, "길 없음");
        WayChoiceAsk F(int x) => new WayChoiceAsk { Kind = "follow", Key = "follow:7", HasTile = true, X = x, Y = 10 };
        bool one = ReferenceEquals(r1, r2) && r2.Count == 2 && r2.Place.X == 11;
        bool near = m.AskChoice(WayChooser.Code, F(13), me).Skip;
        bool far = m.AskChoice(WayChooser.Code, F(14), me).Kind == WayVerdictKind.Use;
        var r3 = N(m, me, WayPlace.Choice("follow:7", (14, 10)), WayReason.Failed, "길 없음");
        Check(one && near && far && !ReferenceEquals(r3, r2) && r3.Count == 1,
            $"WC3 a moving target: a tile apart one record ({r2.Count} at {r2.Place.X}), two tiles from its last cell the same ({near}), three another ({far}); a failure three tiles off a new record ({r3.Count})");
    }

    // WC4: a Choice record (an act failed at a dig's cell) is not met by the move rules' or the gather script's tile and exit asks, nor
    // by the chest facts; the candidate query sees it
    static void KindForKind()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        N(m, me, WayPlace.Choice("dig:5,5", (5, 5)), WayReason.ActFailed, "k");
        N(m, me, WayPlace.Choice("inventory:errand_store:2,-12:7", (2, -12)), WayReason.ActFailed, "k");
        var rowAsk = (WayAskFor)typeof(MoveRunState).GetField("RowAsk", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
        var gatherAsk = (WayAskFor)typeof(GatherScriptState).GetField("GatherAsk", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
        bool row = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5), me, rowAsk).Skip && !m.Ask(WayChooser.Code, WayPlace.Gate(5, 5, -1), me, rowAsk).Skip;
        bool gather = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5), me, gatherAsk).Skip;
        bool skip = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5, 0f, false), me, new WayAskFor { Reasons = w => w != WayReason.ZeroStep }).Skip;
        bool chest = !m.ChestWayAt(me, 2, -12).NoWay;
        var v = m.AskChoice(WayChooser.Code, Dig(5, 5), me);
        Check(rowAsk.Reasons != null && gatherAsk.Reasons != null && row && gather && skip && chest && v.Kind == WayVerdictKind.UseWithFact && v.Rec.Reason == WayReason.ActFailed,
            $"WC4 kind for kind: a Choice record is not met by the move rules' tile / exit ask ({row}), the gather script's ({gather}), the blind dig's ({skip}), the chest facts ({chest}); the candidate query sees it ({v.Kind})");
    }

    // WC5: a reason's numbers aside — one record; another reason — another record
    static void SameReason()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var a = N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, WayNotes.Shape("막힘(3,4에서 0.0초)"));
        var b = N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, WayNotes.Shape("막힘(3,4에서 0.4초)"));
        var c = N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, WayNotes.Shape("도구 부족"));
        Check(ReferenceEquals(a, b) && b.Count == 2 && !ReferenceEquals(c, b) && WayNotes.Shape("막힘(3,4에서 0.0초)") == "막힘(#,#에서 #초)",
            $"WC5 the same reason, numbers aside: one record ({b.Count}); another reason another record");
    }

    // WC6: the key done lets its walk and act failures go (by=done); its way not found stays
    static void Done()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var f = N(m, me, WayPlace.Tile(5, 5, 0f, false, "dig:5,5"), WayReason.Failed, "k");
        var a = N(m, me, WayPlace.Choice("dig:5,5", (5, 5)), WayReason.ActFailed, "k");
        var p = m.NotePlanNone(me, 5, 5, "x", "dig:5,5", null, true, 1);
        var e = N(m, me, WayPlace.Tile(2, -12), WayReason.Failed, "k");
        int n = m.ReleaseDone("dig:5,5", null, 1f, me.Unix);
        int n2 = m.ReleaseDone("inventory:errand_take:2,-12:7:0:18:5", null, 1f, me.Unix);
        Check(n == 2 && f.ReleasedBy == "done" && a.ReleasedBy == "done" && p.Live && n2 == 1 && e.ReleasedBy == "done" && WayNotes.ChangedSay("done") == "그 대상을 해냄",
            $"WC6 the key done: its walk and act failures let go by=done ({n}), its way not found stays ({p.Live}); a chest errand done lets the chest's walk failure go ({n2})");
    }

    // WC7: continue and wait bypass failure memory. Safety actions retain their facts.
    static void Asked()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        N(m, me, WayPlace.Choice("away:far", null), WayReason.ActFailed, "k"); N(m, me, WayPlace.Choice("away:far", null), WayReason.ActFailed, "k");
        var kinds = new[] { ("continue", "dig:1,1"), ("wait", "wait"), ("away", "away:near"), ("away", "away:far"), ("retreat", "retreat:8,9"), ("dig", "dig:1,1"), ("follow", "follow:1") };
        var got = new List<string>(); foreach (var (k, key) in kinds) got.Add(AIWayMemory.ChoiceKindOf(k, key).ToString());
        var v = m.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "away", Key = "away:far", NoSkip = true }, me);
        Check(string.Join(" ", got) == "Skip Skip FactOnly FactOnly FactOnly Ask Ask" && v.Kind == WayVerdictKind.UseWithFact && v.Rec.Count == 2,
            $"WC7 which candidates are asked: {string.Join(" ", got)}; a safety option failed twice kept with its fact ({v.Kind})");
    }

    // WC8: every reason × a named candidate: never left out
    static void Named()
    {
        var bad = new List<string>();
        foreach (WayReason w in Enum.GetValues(typeof(WayReason)))
        {
            if (w == WayReason.None) continue;
            var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
            N(m, me, WayPlace.Tile(5, 5), w); N(m, me, WayPlace.Choice("dig:5,5", (5, 5)), w);
            if (m.AskChoice(WayChooser.Named, Dig(5, 5), me).Skip) bad.Add(w.ToString());
        }
        Check(bad.Count == 0, $"WC8 a named candidate is never left out, whatever the reason: {string.Join(" ", bad)}");
    }

    // WC14: a chest errand's key read for its chest (the one function the entrance and the ask both call); its Choice key without the
    // count, the variation and the slot it came from
    static void ErrandKey()
    {
        bool tile = WayNotes.ErrandChestTile("inventory:errand_take:2,-12:7:0:18:5", out int x, out int y) && x == 2 && y == -12;
        bool not = !WayNotes.ErrandChestTile("dig:2,-12", out _, out _) && !WayNotes.ErrandChestTile("inventory:hold:3:3", out _, out _);
        string k1 = WayNotes.ChoiceKey("inventory:errand_store:2,-12:7:0:18:5"), k2 = WayNotes.ChoiceKey("inventory:errand_store:2,-12:7:0:20:3");
        bool same = k1 == k2 && k1 == "inventory:errand_store:2,-12:7" && WayNotes.ChoiceKey("inventory:errand_store:2,-12:8:0:18:5") != k1
                    && WayNotes.ChoiceKey("inventory:errand_store:3,-12:7:0:18:5") != k1 && WayNotes.ChoiceKey("follow:7") == "follow:7";
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        N(m, me, WayPlace.Tile(2, -12, 0f, false, "inventory:errand_take:2,-12:7:0:18:5"), WayReason.Failed, "k"); N(m, me, WayPlace.Tile(2, -12), WayReason.Failed, "k");
        var v = m.AskChoice(WayChooser.Named, new WayChoiceAsk { Kind = "inventory", Key = "inventory:errand_take:2,-12:7:0:18:5", HasTile = true, X = 2, Y = -12 }, me);
        var place = WayNotes.KeyPlace("inventory:errand_take:2,-12:7:0:18:5", null);
        Check(tile && not && same && v.Kind == WayVerdictKind.UseWithFact && v.Rec?.Count == 2 && place.Kind == WayPlaceKind.Tile && place.X == 2 && place.Y == -12,
            $"WC14 a chest errand's key: its chest ({tile}), not another key's ({not}); its Choice key without count and slot ({k1} = {k2}); the chest's walk failures asked by it, named: kept with Count 2 ({v.Kind} {v.Rec?.Count})");
    }

    // Goal-designated targets stay in the candidate list (NoSkip / Named) while code-picked options remain subject to skip rules.
    static void DesignatedNoSkip()
    {
        bool t1 = AIWayMemory.IsGoalDesignated(GoalKind.Farm, "tile:5,5", "farm", "farm:5,5", true, false, 0, false, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Farm, "rect:1,1,4,4", "dig", "dig:2,2", true, false, 0, false, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Farm, "region:2,2", "farmwait", "farmwait:2,2", true, false, 0, false, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Maintenance, "station:UpgradeForge@5,5", "maintain", "maintain:5,5", true, false, 0, false, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Maintenance, "station:UpgradeForge@5,5", "dig", "dig:5,5", false, false, 0, true, WalkTargetKind.Maintenance)
            && AIWayMemory.IsGoalDesignated(GoalKind.Cook, "pot:CookingPot@5,5", "cookwait", "cookwait:5,5", false, false, 0, true, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Cook, "pot:CookingPot@5,5", "dig", "dig:5,5", false, false, 0, true, WalkTargetKind.CookPot)
            && AIWayMemory.IsGoalDesignated(GoalKind.Craft, "station:CopperWorkbench@5,5", "dig", "dig:5,5", false, false, 0, true, WalkTargetKind.CraftStation)
            && AIWayMemory.IsGoalDesignated(GoalKind.Place, "plan:s1", "place", "place:s1", true, false, 0, false, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Goto, "tile:5,5", "dig", "dig:5,5", true, false, 0, false, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Home, "", "dig", "dig:0,0", true, false, 0, false, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Grave, "tile:5,5", "grave", "grave:1", true, false, 0, false, WalkTargetKind.None)
            && AIWayMemory.IsGoalDesignated(GoalKind.Follow, "", "follow", "follow:7", true, false, 0, false, WalkTargetKind.None);

        bool t2 = !AIWayMemory.IsGoalDesignated(GoalKind.Farm, "farm", "farm", "farm:5,5", true, false, 0, false, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Farm, "", "farm", "farm:5,5", true, false, 0, false, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Farm, "tile:5,5", "dig", "dig:2,2", true, false, 0, false, WalkTargetKind.Chest)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Explore, "", "explore", "goto:9,9", true, false, 0, false, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Goto, "tile:5,5", "dig", "dig:5,5", true, true, 0, false, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Goto, "tile:5,5", "dig", "dig:5,5", true, false, 1, false, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Maintenance, "station:UpgradeForge@5,5", "dig", "dig:2,2", false, false, 0, true, WalkTargetKind.Chest)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Maintenance, "station:UpgradeForge@5,5", "dig", "dig:2,2", false, false, 0, true, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Cook, "pot:CookingPot@5,5", "dig", "dig:2,2", false, false, 0, true, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Craft, "station:CopperWorkbench@5,5", "dig", "dig:2,2", false, false, 0, true, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Explore, "", "follow", "follow:7", false, false, 0, false, WalkTargetKind.None)
            && !AIWayMemory.IsGoalDesignated(GoalKind.Craft, "", "craft", "craft:Wood", true, false, 0, true, WalkTargetKind.None);

        var me = new WayMemoryTests.Me { B = (0, 0) }; var m = new AIWayMemory();
        m.NotePlanNone(me, 5, 5, "길 없음", "dig:5,5", null, true, 1);
        var vn = m.AskChoice(WayChooser.Named, new WayChoiceAsk { Kind = "dig", Key = "dig:5,5", HasTile = true, X = 5, Y = 5, NoSkip = true }, me);
        N(m, me, WayPlace.Choice("follow:7", (10, 10)), WayReason.Failed, "k");
        string namedNote = m.ChoiceNote(m.AskChoice(WayChooser.Named, new WayChoiceAsk { Kind = "follow", Key = "follow:7", HasTile = true, X = 10, Y = 10, NoSkip = true }, me).Rec, WayChooser.Named, me.Unix);
        N(m, me, WayPlace.Choice("follow:7", (10, 10)), WayReason.Failed, "k");
        var vf = m.AskChoice(WayChooser.Named, new WayChoiceAsk { Kind = "follow", Key = "follow:7", HasTile = true, X = 10, Y = 10, NoSkip = true }, me);

        // C3 call-site wiring (AIWayLayer.Choices noSkip runtime behavior is verified in RunChoicesScene)
        var cand = RoslynRules.Parse("AIBrain.Candidates.cs");
        var coreCh = RoslynRules.Parse("Core/AIWayMemory.Choices.cs");
        bool noKoreanLabels = !RoslynRules.HasStringLiteral(coreCh, "기억한 상자 ")
            && !RoslynRules.HasStringLiteral(coreCh, "기억한 정비 시설")
            && !RoslynRules.HasStringLiteral(coreCh, "요리 솥")
            && !RoslynRules.HasStringLiteral(coreCh, "기억한 제작대 ");
        bool tagSites = RoslynRules.CountMemberAccess(RoslynRules.Parse("AIBase.cs"), "WalkTargetKind.Chest") == 2
            && RoslynRules.CountMemberAccess(RoslynRules.Parse("AIMaintenance.cs"), "WalkTargetKind.Maintenance")
                + RoslynRules.CountMemberAccess(RoslynRules.Parse("AIMaintenance.Salvage.cs"), "WalkTargetKind.Maintenance") == 2
            && RoslynRules.CountMemberAccess(RoslynRules.Parse("AICook.cs"), "WalkTargetKind.CookPot") == 1
            && RoslynRules.CountMemberAccess(RoslynRules.Parse("AICraft.cs"), "WalkTargetKind.CraftStation") == 1
            && RoslynRules.CountMemberAccess(RoslynRules.Parse("AIBrain.Prep.cs"), "WalkTargetKind.CraftStation") == 1;
        bool noSkipAssign = cand.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Any(a => RoslynRules.Compact(a.Left) == "noSkip"
                && RoslynRules.HasCall(a.Right, "AIWayMemory.IsGoalDesignated")
                && RoslynRules.HasMemberAccess(a.Right, "c.walkTarget"));
        bool wired = noSkipAssign && noKoreanLabels && tagSites;
        Check(t1 && t2 && vn.Kind == WayVerdictKind.UseWithFact && !vn.Skip && vf.Kind == WayVerdictKind.UseWithFact && !vf.Skip
              && !namedNote.Contains("45초 동안 후보에서 빠짐") && namedNote.Contains("그 뒤 바뀐 것 없음") && wired,
            $"DesignatedNoSkip: designated ({t1}), code-picked counterexamples ({t2}), PlanNone/Failedx2 kept with Named note ({vn.Kind}/{vf.Kind}), wired ({wired}, noKorean={noKoreanLabels}, sites={tagSites})");
    }

    // Use the product's completion branch and upper report with an independent clock.
    static void FollowTimeout()
    {
        var refresh = RoslynRules.FindMethod(RoslynRules.Parse("AIGoals.cs"), "RefreshCompletion");
        var branch = refresh.DescendantNodes().OfType<IfStatementSyntax>()
            .Single(i => RoslynRules.HasMemberAccess(i.Condition, "GoalCompletion.FollowTimeout"));
        string driver = @"
public static class FollowTimeoutScene
{
    public static string Observe(GoalKind kind, float now)
    {
        var Goal = new { kind, startTime = 10f };
        var completion = AIGoalKinds.Of(Goal.kind)?.Completion;
        var nextFact = GoalCompletionFact.Empty;
        " + branch.WithElse(null).ToFullString() + @"
        return AIReportObs.RenderGoalCompletion(nextFact);
    }
}";
        var asm = RoslynScene.Compile("FollowTimeoutScene", driver);
        var observe = (Func<GoalKind, float, string>)asm.GetType("FollowTimeoutScene").GetMethod("Observe")
            .CreateDelegate(typeof(Func<GoalKind, float, string>));
        Check(observe(GoalKind.Follow, 189.99f) == "" && observe(GoalKind.Explore, 190f) == ""
              && observe(GoalKind.Follow, 190f) == "따르기를 3분 이상 이어 감. 계속 따를지는 위쪽 LLM이 정함",
            "Follow completion starts at 180 seconds and only applies to following");
    }

    // Skipped candidates propagate through the structured goal observation to the upper report.
    static void SkippedNotePropagation()
    {
        string skip = "파기 칸 (5,5): 길 막힘 — 그 둘레가 바뀌면 다시 고름";
        GoalBlockedFact Blocked(string note, params string[] skipped)
            => new GoalBlockedFact(GoalBlockedKind.FeatureStall, domainNote: note, skippedCandidates: skipped);
        var blocked = Blocked("농장 작업 후보 없음.   ", skip);
        string feat = AIReportObs.RenderGoalBlocked(blocked);
        string empty = AIReportObs.RenderGoalBlocked(Blocked("", skip));
        string noSkip = AIReportObs.RenderGoalBlocked(Blocked("농장 작업 후보 없음.   "));
        string dedup = AIReportObs.RenderGoalBlocked(Blocked(feat, skip));
        var obs = new GoalObsFact(GoalCompletionFact.Empty, blocked, PlaceNoChoiceFact.Empty);
        string parsed = AIReportObs.GoalSources(obs)[1];

        bool ok = feat == "농장 작업 후보 없음." + AIStallText.SkippedLabel + skip
            && empty == "진행 후보 없음." + AIStallText.SkippedLabel + skip
            && noSkip == "농장 작업 후보 없음."
            && dedup == feat
            && parsed == feat && GoalBlockedFact.ValueEquals(blocked, Blocked("농장 작업 후보 없음.   ", skip))
            && !GoalBlockedFact.ValueEquals(blocked, Blocked("농장 작업 후보 없음.   "));
        Check(ok, $"SkippedNotePropagation: upper report trim/dedup/empty and blocked fact equality ({ok})");
    }

    // AskChoice keeps a live PlanNone skip even when a newer single Failed or Choice ActFailed is added at the same target.
    static void ChoiceMultiPlanNoneOverOnce()
    {
        var me = new WayMemoryTests.Me { B = (0, 0), T = 0f };
        var mTile = new AIWayMemory();
        mTile.NotePlanNone(me, 5, 5, "길 없음", "dig:5,5", null, true, 1);
        me.T = 10f;
        N(mTile, me, WayPlace.Tile(5, 5), WayReason.Failed, "once");
        var vTile = mTile.AskChoice(WayChooser.Code, Dig(5, 5), me);

        var mAct = new AIWayMemory(); me.T = 0f;
        mAct.NotePlanNone(me, 5, 5, "길 없음", "dig:5,5", null, true, 1);
        me.T = 10f;
        N(mAct, me, WayPlace.Choice("dig:5,5", (5, 5)), WayReason.ActFailed, "act");
        var vAct = mAct.AskChoice(WayChooser.Code, Dig(5, 5), me);

        Check(vTile.Skip && vTile.Rec?.Reason == WayReason.PlanNone && vAct.Skip && vAct.Rec?.Reason == WayReason.PlanNone,
            $"WC17 PlanNone beats newer 1x failure: tile={vTile.Kind}/{vTile.Rec?.Reason}, choiceAct={vAct.Kind}/{vAct.Rec?.Reason}");
    }

    // AskChoice keeps a 2-count Failed skip when a newer 1-count Failed with a different sub key is recorded on the same tile.
    static void ChoiceMultiSubTwoOverOne()
    {
        var me = new WayMemoryTests.Me { B = (0, 0), T = 0f }; var m = new AIWayMemory();
        N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, "a");
        N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, "a");
        me.T = 10f;
        N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, "b");
        var v = m.AskChoice(WayChooser.Code, Dig(5, 5), me);
        Check(v.Skip && v.Rec != null && v.Rec.Sub == "a" && v.Rec.Count == 2,
            $"WC18 2x Failed sub='a' beats newer 1x sub='b': {v.Kind}, sub='{v.Rec?.Sub}', count={v.Rec?.Count}");
    }

    // ChestRec and ChestWayAt agree on PlanNone over Failed regardless of shorter remaining time; Named AskChoice surfaces the strongest fact.
    static void ChoiceNamedAndChestConsistency()
    {
        var me = new WayMemoryTests.Me { B = (0, 0), T = 0f }; var m = new AIWayMemory();
        m.NotePlanNone(me, 9, 9, "길 없음", "chest:9,9", null, true, 1);
        me.T = 170f;
        N(m, me, WayPlace.Tile(9, 9), WayReason.Failed, "walk", "걸음 실패");
        var rec = m.ChestRec(me, 9, 9);
        var way = m.ChestWayAt(me, 9, 9);

        var m2 = new AIWayMemory(); me.T = 0f;
        N(m2, me, WayPlace.Tile(5, 5), WayReason.NoPath, "", "아는 길 없음");
        me.T = 10f;
        N(m2, me, WayPlace.Tile(5, 5), WayReason.Failed, "walk", "걸음 실패");
        var vn = m2.AskChoice(WayChooser.Named, Dig(5, 5), me);

        Check(rec == WayReason.PlanNone && way.NoWay && way.Why == "길 없음"
              && vn.Kind == WayVerdictKind.UseWithFact && vn.Rec?.Reason == WayReason.NoPath,
            $"WC19 chest rank consistency ({rec}, '{way.Why}') and Named strongest fact ({vn.Kind}/{vn.Rec?.Reason})");
    }

    static void OfferTilesAndMarkAdded()
    {
        // OfferTiles single-cap behavior at 3999 / 4000 / 4001 boundaries.
        bool CheckCap(int preCount, bool expectClearedOld)
        {
            var offer = new Dictionary<string, (int x, int y)>(StringComparer.Ordinal);
            for (int i = 0; i < preCount; i++) offer["old:" + i] = (i, 0);
            var asmList = new List<AsmCand> { new AsmCand { key = "dig:1,1", hasTile = true, tx = 1, ty = 1 } };
            AICandidateAssembler.OfferTiles(asmList, offer);
            var added = new List<(string key, int x, int y)> { ("travel:area:1:2,2", 2, 2) };
            AICandidateAssembler.OfferTiles(added, offer, checkCap: false);
            bool hasCurrent = offer.TryGetValue("dig:1,1", out var d) && d == (1, 1)
                && offer.TryGetValue("travel:area:1:2,2", out var e) && e == (2, 2);
            bool oldMatch = expectClearedOld ? !offer.ContainsKey("old:0") && offer.Count == 2 : offer.ContainsKey("old:0") && offer.Count == preCount + 2;
            return hasCurrent && oldMatch;
        }
        bool cap3999 = CheckCap(3999, false);
        bool cap4000 = CheckCap(4000, false);
        bool cap4001 = CheckCap(4001, true);
        Check(cap3999 && cap4000 && cap4001,
            $"OfferTiles single-cap: 3999({cap3999}), 4000({cap4000}), 4001({cap4001}) preserve earlier and incremental tiles of the same build");

        var build = RoslynRules.Parse("AIBrain.Loop.Build.cs");
        bool buildOrder = RoslynRules.OrderOk(build,
            n => RoslynRules.CallSpan(n, "AITravel.Compose"),
            n => RoslynRules.CallSpan(n, "AICandidateAssembler.OfferTiles"),
            n => RoslynRules.CallSpan(n, "AIWayLayer.Choices.MarkAdded"));
        bool owned = build.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Any(inv => RoslynRules.MatchesCall(inv, "AIWayLayer.Choices.MarkAdded") && RoslynRules.HasCall(inv.ArgumentList, "StepScriptInCharge"));
        Check(buildOrder && owned,
            $"Travel rows are composed, indexed and marked in order ({buildOrder}) with current script ownership ({owned})");
    }

    // Exercise the product's choice marking against real failure memory for initial and appended rows.
    static void RunChoicesScene()
    {
        var choicesRoot = RoslynRules.Parse("AIWayLayer.Choices.cs");
        var choicesCls = choicesRoot.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "Choices");
        string choicesSrc = choicesCls.ToFullString();

        string driver = @"
using System;
using System.Collections.Generic;

namespace WayChoicesSceneNS
{
    public struct Tile2 { public int x, y; public Tile2(int x, int y) { this.x = x; this.y = y; } }
    public class AICandidate
    {
        public string kind, key, desc, actionMode, targetLabel;
        public bool hasTile;
        public Tile2 tile;
        public int[] exploreMouth;
    }
    internal static partial class AIWayLayer
    {
        internal static class Memory
        {
            public static AIWayMemory Mem;
            public static IWayNow Now;
            public static AIWayMemory Of() => Mem;
            public static IWayNow NowHere() => Now;
            public static bool SkipTile(int x, int y, bool named) => false;
        }
        " + choicesSrc + @"
    }

    public static class Harness
    {
        public static bool Run(IWayNow w, out string detail)
        {
            var m = new AIWayMemory();
            AIWayLayer.Memory.Mem = m;
            AIWayLayer.Memory.Now = w;

            // 1. ExitLeftOut: explore goto:19,-3 with DeadEnd at (19,-3) -> skipped with '출구 (19,-3)'
            var dead = m.Note(WayPlace.Exit(new[] { (19, -3, -1) }), WayReason.DeadEnd, """", new WayEvidence { Blocks = ""막다른 길"" }, WayNotes.ActOther, ""막다른 길"", w.Now, w.Unix);
            dead.Words = ""막다른 길"";
            var list1 = new List<AsmCand>
            {
                new AsmCand { kind = ""explore"", key = ""goto:19,-3"", hasTile = true, tx = 19, ty = -3, desc = ""탐험"" }
            };
            var left = new List<(string key, float t)>();
            var skip1 = AIWayLayer.Choices.Mark(list1, decides: false, tnow: 10f, left, out var keys1);
            bool exitOk = list1.Count == 0 && skip1.Count == 1 && skip1[0].StartsWith(""출구 (19,-3): 막다른 길"") && keys1.Count == 1 && keys1[0] == ""goto:19,-3"";

            // 2. A script keeps the candidate and the failure note.
            var list2 = new List<AsmCand>
            {
                new AsmCand { kind = ""explore"", key = ""goto:19,-3"", hasTile = true, tx = 19, ty = -3, desc = ""탐험"" }
            };
            var skip2 = AIWayLayer.Choices.Mark(list2, decides: true, tnow: 10f, left, out var keys2);
            bool heldOk = list2.Count == 1 && skip2.Count == 0 && keys2.Count == 0
                && list2[0].key == ""goto:19,-3"" && list2[0].desc.Contains(""막다른 길"");

            // 3. DesignatedNoSkip: PlanNone tile with noSkip=true stays with ChoiceNote; positive control noSkip=false is skipped
            m.NotePlanNone(w, 5, 5, ""길 없음"", ""dig:5,5"", null, true, 1);
            var listNoSkip = new List<AsmCand>
            {
                new AsmCand { kind = ""dig"", key = ""dig:5,5"", hasTile = true, tx = 5, ty = 5, noSkip = true, desc = ""파기"" }
            };
            var skipNoSkip = AIWayLayer.Choices.Mark(listNoSkip, decides: false, tnow: 10f, left, out _);
            bool noSkipOk = listNoSkip.Count == 1 && skipNoSkip.Count == 0 && listNoSkip[0].desc.Contains(""길 없음"");

            var listCtrl = new List<AsmCand>
            {
                new AsmCand { kind = ""dig"", key = ""dig:5,5"", hasTile = true, tx = 5, ty = 5, noSkip = false, desc = ""파기"" }
            };
            var skipCtrl = AIWayLayer.Choices.Mark(listCtrl, decides: false, tnow: 10f, left, out _);
            bool ctrlOk = listCtrl.Count == 0 && skipCtrl.Count == 1;

            // 4. ErrandChestTile + NamedNote: chest errand key without hasTile resolves chest tile (2,-12)
            m.Note(WayPlace.Tile(2, -12), WayReason.Failed, ""k"", new WayEvidence { Blocks = ""벽 막힘"" }, WayNotes.ActOther, ""실패"", w.Now, w.Unix);
            string namedNote = AIWayLayer.Choices.NamedNote(""inventory"", ""inventory:errand_take:2,-12:7:0:18:5"");
            bool errandOk = namedNote.Contains(""벽 막힘"");

            // 5. Appended travel rows and original rows both keep their own failure notes.
            var s5Asm = new List<AsmCand> { new AsmCand { kind = ""dig"", key = ""dig:5,5"", hasTile = true, tx = 5, ty = 5, desc = ""파기"" } };
            AIWayLayer.Choices.Mark(s5Asm, decides: true, tnow: 10f, left, out _);
            var s5Cands = new List<AICandidate>
            {
                new AICandidate { kind = ""dig"", key = ""dig:5,5"", hasTile = true, tile = new Tile2(5, 5), desc = s5Asm[0].desc },
                new AICandidate { kind = ""explore"", key = ""travel:area:1:19,-3"", hasTile = true, tile = new Tile2(19, -3), desc = ""출구"" }
            };
            var s5Skip = AIWayLayer.Choices.MarkAdded(s5Cands, fromIndex: 1, decides: true, tnow: 10f, left);
            bool s5Ok = s5Skip.Count == 0 && s5Cands.Count == 2
                && s5Cands[0].key == ""dig:5,5"" && s5Cands[0].desc == s5Asm[0].desc && s5Cands[0].desc.Contains(""길 없음"")
                && s5Cands[1].key == ""travel:area:1:19,-3"" && s5Cands[1].desc.Contains(""막다른 길"");

            // 6. Original-key failure (1st fact, 2nd skip) and multi-cell mouth (2nd cell matches, opposite dir does not)
            string kOrig = ""travel:area:7:30,0"";
            m.Note(WayPlace.Choice(WayNotes.ChoiceKey(kOrig), (30, 0)), WayReason.Failed, ""s"", new WayEvidence { Blocks = ""원래키막힘"" }, WayNotes.ActOther, ""실패"", w.Now, w.Unix);
            var s6Once = new List<AICandidate> { new AICandidate { kind = ""explore"", key = kOrig, hasTile = true, tile = new Tile2(30, 0), desc = ""출구"" } };
            var s6Skip1 = AIWayLayer.Choices.MarkAdded(s6Once, 0, decides: false, tnow: 10f, left);
            bool s6OnceOk = s6Skip1.Count == 0 && s6Once.Count == 1 && s6Once[0].desc.Contains(""원래키막힘"") && s6Once[0].desc.Contains(""실패 1회"");
            m.Note(WayPlace.Choice(WayNotes.ChoiceKey(kOrig), (30, 0)), WayReason.Failed, ""s"", new WayEvidence { Blocks = ""원래키막힘"" }, WayNotes.ActOther, ""실패"", w.Now + 1f, w.Unix + 1);
            var s6Twice = new List<AICandidate> { new AICandidate { kind = ""explore"", key = kOrig, hasTile = true, tile = new Tile2(30, 0), desc = ""출구"" } };
            var s6Skip2 = AIWayLayer.Choices.MarkAdded(s6Twice, 0, decides: false, tnow: 10f, left);
            bool s6TwiceOk = s6Skip2.Count == 1 && s6Twice.Count == 0;
            var dm = m.Note(WayPlace.Exit(new[] { (40, 2, 0) }), WayReason.DeadEnd, """", new WayEvidence { Blocks = ""동쪽막다른길"" }, WayNotes.ActOther, ""동쪽막다른길"", w.Now, w.Unix);
            dm.Words = ""동쪽막다른길"";
            var s6Mouth = new List<AICandidate>
            {
                new AICandidate { kind = ""explore"", key = ""travel:area:8:40,1"", hasTile = true, tile = new Tile2(40, 1), exploreMouth = new[] { 40, 1, 0, 40, 2, 0 }, desc = ""동"" },
                new AICandidate { kind = ""explore"", key = ""travel:area:8:40,1:w"", hasTile = true, tile = new Tile2(40, 1), exploreMouth = new[] { 40, 1, 1, 40, 2, 1 }, desc = ""서"" }
            };
            var s6MouthSkip = AIWayLayer.Choices.MarkAdded(s6Mouth, 0, decides: false, tnow: 10f, left);
            bool s6MouthOk = s6MouthSkip.Count == 1 && s6Mouth.Count == 1 && s6Mouth[0].key == ""travel:area:8:40,1:w"";
            bool s6Ok = s6OnceOk && s6TwiceOk && s6MouthOk;

            // 7. decides=true no double-skip and 3s LeftNote applies only to fromIndex..end without duplicating earlier items
            var left7 = new List<(string key, float t)> { (""dig:99,99"", 9.0f), (""travel:area:9:50,0"", 8.8f) };
            string prevDesc = ""앞"" + AICandidateAssembler.LeftNote(""dig"", ""dig:99,99"", 10f, left7);
            var s7 = new List<AICandidate>
            {
                new AICandidate { kind = ""dig"", key = ""dig:99,99"", hasTile = true, tile = new Tile2(99, 99), desc = prevDesc },
                new AICandidate { kind = ""explore"", key = ""travel:area:9:50,0"", hasTile = true, tile = new Tile2(50, 0), desc = ""출구50"" },
                new AICandidate { kind = ""explore"", key = ""travel:area:9:19,-3"", hasTile = true, tile = new Tile2(19, -3), desc = ""출구19"" }
            };
            var s7Skip = AIWayLayer.Choices.MarkAdded(s7, fromIndex: 1, decides: true, tnow: 10f, left7);
            bool s7PrevUntouched = s7[0].desc == prevDesc;
            bool s7LeftOnce = s7[1].desc.Contains(""1.2초 전에 하다가 그만둔 것"") && s7[1].desc.IndexOf(""그만둔 것"", StringComparison.Ordinal) == s7[1].desc.LastIndexOf(""그만둔 것"", StringComparison.Ordinal);
            bool s7Ok = s7Skip.Count == 0 && s7PrevUntouched && s7LeftOnce && s7.Count == 3
                && s7[2].key == ""travel:area:9:19,-3"" && s7[2].desc.Contains(""막다른 길"");

            if (!exitOk || !heldOk || !noSkipOk || !ctrlOk || !errandOk || !s5Ok || !s6Ok || !s7Ok)
            {
                detail = $""exit={exitOk} held={heldOk} noSkip={noSkipOk} ctrl={ctrlOk} errand={errandOk} s5={s5Ok} s6={s6Ok}({s6OnceOk}/{s6TwiceOk}/{s6MouthOk}) s7={s7Ok}"";
                return false;
            }
            detail = ""ExitLeftOut+ScriptBuild+DesignatedNoSkip(+ctrl)+ErrandNamedNote+MarkAdded(Key/Mouth/LeftNote)"";
            return true;
        }
    }
}
";
        var asm = RoslynScene.Compile("WayChoicesScene", driver);
        var mi = asm.GetType("WayChoicesSceneNS.Harness").GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        var args = new object[] { new WayMemoryTests.Me { B = (0, 0), T = 0f }, null };
        bool ok = (bool)mi.Invoke(null, args);
        Check(ok, $"scene AIWayLayer.Choices: {args[1]}");
    }

    // 원문: AIBase.cs ErrandEnded·ErrandFailedFor·ErrandFailTile·ErrandFailWords·ErrandFailKind / 드라이버: AIBase.State·AIGoal 스텁
    static void RunErrandFailedScene()
    {
        string endedSrc = RoslynScene.Method("AIBase.cs", "AIBase", "ErrandEnded", 7);
        string failedForSrc = RoslynScene.Method("AIBase.cs", "AIBase", "ErrandFailedFor", 1);
        string failTileSrc = RoslynScene.Property("AIBase.cs", "AIBase", "ErrandFailTile");
        string failWordsSrc = RoslynScene.Property("AIBase.cs", "AIBase", "ErrandFailWords");
        string failKindSrc = RoslynScene.Property("AIBase.cs", "AIBase", "ErrandFailKind");
        string failKeySrc = RoslynScene.Property("AIBase.cs", "AIBase", "ErrandFailKey");
        string failUnseenSrc = RoslynScene.Property("AIBase.cs", "AIBase", "ErrandFailUnseen");
        string matchUnseenSrc = RoslynScene.Method("AIBase.cs", "AIBase", "TryMatchErrandUnseenFail", 3);
        string clearFailSrc = RoslynScene.Method("AIBase.cs", "AIBase", "ClearErrandFailFor", 2);

        string driver = @"
using System;
using Unity.Mathematics;

namespace ErrandFailedSceneNS
{
    public class AIGoal { public string Name; }
    public class BaseState
    {
        public bool errandFailHas;
        public int2 errandFailTile;
        public string errandFailWhy = """";
        public string errandFailKey = """";
        public AIGoal errandFailGoal;
        public bool errandFailed;
        public bool errandFailUnseen;
        public ErrandFailKind errandFailKind;
    }

    public static class AIBase
    {
        public static BaseState S = new BaseState();
        " + endedSrc + @"
        " + failedForSrc + @"
        " + failTileSrc + @"
        " + failWordsSrc + @"
        " + failKindSrc + @"
        " + failKeySrc + @"
        " + failUnseenSrc + @"
        " + matchUnseenSrc + @"
        " + clearFailSrc + @"
    }

    public static class Harness
    {
        public static bool Run(out string detail)
        {
            var g1 = new AIGoal { Name = ""g1"" };
            var g2 = new AIGoal { Name = ""g2"" };
            var t = new int2(2, -12);
            var other = new int2(9, 9);

            AIBase.ErrandEnded(t, ""길 막힘"", g1, true, ErrandFailKind.WalkBlocked, ""inv:chest:2,-12"", true);
            bool f1 = AIBase.ErrandFailedFor(g1) && !AIBase.ErrandFailedFor(g2) && !AIBase.ErrandFailedFor(null)
                && AIBase.ErrandFailTile.Equals(t) && AIBase.ErrandFailWords == ""길 막힘"" && AIBase.ErrandFailKind == ErrandFailKind.WalkBlocked
                && AIBase.ErrandFailUnseen && AIBase.TryMatchErrandUnseenFail(g1, t, out string fk) && fk == ""inv:chest:2,-12""
                && !AIBase.TryMatchErrandUnseenFail(g1, other, out _) && !AIBase.TryMatchErrandUnseenFail(g2, t, out _);

            bool cleared = !AIBase.ClearErrandFailFor(g1, other) && AIBase.ClearErrandFailFor(g1, t) && !AIBase.ErrandFailedFor(g1);

            AIBase.ErrandEnded(t, ""상자 가득 참"", g1, true, ErrandFailKind.ChestFull, ""inv:chest:2,-12"", true);
            bool nonWalkNotUnseen = AIBase.ErrandFailedFor(g1) && !AIBase.ErrandFailUnseen && !AIBase.TryMatchErrandUnseenFail(g1, t, out _);

            AIBase.ErrandEnded(t, ""도중 끊김"", g1, false, ErrandFailKind.WalkBlocked);
            bool f2 = !AIBase.ErrandFailedFor(g1) && AIBase.ErrandFailWords == ""도중 끊김"" && AIBase.ErrandFailKind == ErrandFailKind.None && !AIBase.ErrandFailUnseen;

            if (!f1 || !cleared || !nonWalkNotUnseen || !f2) { detail = $""f1={f1} cleared={cleared} nonWalk={nonWalkNotUnseen} f2={f2}""; return false; }
            detail = ""failed(sameGoal/otherGoal/null/kind/unseen/clear) + cut(wordsOnly/None)"";
            return true;
        }
    }
}
";
        var asm = RoslynScene.Compile("ErrandFailedScene", driver);
        var mi = asm.GetType("ErrandFailedSceneNS.Harness").GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        var args = new object[] { null };
        bool ok = (bool)mi.Invoke(null, args);
        Check(ok, $"scene AIBase.ErrandEnded/ErrandFailedFor: {args[0]}");
    }
}
