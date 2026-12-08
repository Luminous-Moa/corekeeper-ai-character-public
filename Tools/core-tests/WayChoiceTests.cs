// WCM — the failure memory read for the decision model's candidates (Core/AIWayMemory.Choices.cs): a walk or an act failed once keeps
// the candidate with its fact, twice leaves it out (WC1); the judged states leave it out at once (WC2); a target that moves within
// two tiles is one record (WC3); a Choice record is not met by an exit or a tile ask of the move rules, the gather script or the
// chest facts (WC4); the numbers of a reason aside (WC5); a key done lets its walk and act failures go (WC6); which candidates are
// asked (WC7); a named candidate is never left out (WC8); a chest errand's key read for its chest and its Choice key (WC14); a failed
// end's words kept whole (WC15).
using System;
using System.Collections.Generic;
using System.Reflection;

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
        DesignatedNoSkip(); FollowGuard(); SkippedNotePropagation();
        ChoiceMultiPlanNoneOverOnce(); ChoiceMultiSubTwoOverOne(); ChoiceNamedAndChestConsistency();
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
        asks.Add(new WayChoiceAsk { Kind = "attack", Key = "attack:9", NoSkip = true });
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
        string stats = NoProgressTests.Src("AIWayLayer.Memory.cs");
        Check(allUse && empty.Asks == 0 && empty.QuickUse == asks.Count && a.Asks == before && stats.Contains("asks={h.Mem.Asks - h.Asks0} quick={h.Mem.QuickUse - h.Quick0}"),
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
        string ch = NoProgressTests.Src("AIWayLayer.Choices.cs");
        int lineStart = ch.IndexOf("static string Line(", StringComparison.Ordinal);
        int lineEnd = lineStart >= 0 ? ch.IndexOf("}", lineStart, StringComparison.Ordinal) : -1;
        string lineMethod = lineStart >= 0 && lineEnd > lineStart ? ch.Substring(lineStart, lineEnd - lineStart + 1) : "";
        bool wired = lineMethod.Contains("string at = WayNotes.ChoiceSayKey(c.kind, c.key, c.hasTile, c.tx, c.ty);")
            && lineMethod.Contains("AIChoiceHead.HasCellKey(at)")
            && lineMethod.Contains("AIChoiceHead.Short(c.kind, at, c.mode, c.item, c.label, c.hasTile, c.tx, c.ty)")
            && lineMethod.Contains("WayNotes.LeftOut(at, v.Rec, v.ReleaseIn, head)")
            && !lineMethod.Contains("c.desc")
            && ch.Contains("WayNotes.ChoiceSayKey(kind, key, true, x, y).StartsWith(\"exit:\"");
        Check(at == "exit:19,-3" && line == "출구 (19,-3): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름" && turn == "출구 (-69,51)" && dig == "파기 칸 (5,5)" && craft == "craft:CopperBar:v0" && wired,
            $"TX4 an exploration through an exit left out is named as its exit: '{line}'; a travel turn '{turn}'; a dig '{dig}'; a key with no cell as it is; the ask and the line read one key ({wired})");
    }

    // WC15: a failed end's words are kept whole — its head (longer than 80) in the record's evidence, the decision model's candidate fact,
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
        string src = NoProgressTests.Src("AIWayLayer.Memory.cs"), run = NoProgressTests.Src("Core/AIMoveRun.cs"), mem = NoProgressTests.Src("Core/AIWayMemory.cs");
        int at = src.IndexOf("internal static void FromEnd(", StringComparison.Ordinal);
        string end = at < 0 ? "" : src.Substring(at, Math.Min(src.Length - at, 3000));
        Check(end.Contains("var ev = WayNotes.EndEvidence(e);") && end.Contains("\"실패: \" + (e.Reason ?? \"\")") && !end.Contains("Cut(e.FailHead") && !end.Contains("Cut(e.Reason")
              && run.Contains("string words = \"실패: \" + reason;") && run.Contains("DropHead(\"탐험이 실패함: \" + reason, now, true, P);") && !run.Contains("Cut(reason")
              && mem.Contains("sub = sub ?? \"\"; words = words ?? \"\";") && run.Contains("var why = WayReason.Failed; string sub = WayNotes.Shape(Cut(e.FailKey ?? \"\", 80));")
              && NoProgressTests.Src("Core/AIGatherScript.cs").Contains("if (status == 1 && cat == CatExplore) DropHead(\"탐험이 실패함: \" + (reason ?? \"\"), now, true, P);")
              && NoProgressTests.Src("AIBrain.MoveScript.cs").Contains("f.DestWhy = AIGoalFeatures.StallNote(server, player, Goal.kind) ?? \"\";")
              && run.Contains("Why = f.DestWhy ?? \"\"") && run.Contains("까지 아는 길 없음{(st.Why != \"\" ? \"(\" + st.Why + \")\" : \"\")}.") && run.Contains("WayReason.NoPath, \"\", ev, \"아는 길 없음\", now);")
              && run.Split(new[] { "f.DestWhy" }, StringSplitOptions.None).Length - 1 == 1,
            "WC15 wiring: the entrance notes the end's head and reason whole (EndEvidence, no cut), the move rules their words and head drop whole, the gather script its head drop whole, the destination's no-way words (DestWhy) whole in the stall head and not in the NoPath record, the memory's Note keeps the words; the sub keys stay at most 80");
    }

    // GC5 (the craft materials and the chest items): a chest found with no way lately is never skipped there — counted and taken after
    // the chests with a way; the base room count (a new chest's place) still leaves it out (the code's own choice)
    static void MaterialsOrder()
    {
        string pm = NoProgressTests.Src("Core/AIPlanMaterials.cs"), cs = NoProgressTests.Src("Core/AIChestSort.cs"), bse = NoProgressTests.Src("AIBase.cs");
        Check(!pm.Contains("{ noRoute.Add(NoWayAt(c, item)); return; }") && !pm.Contains("r.NoRoute.Add(NoWayAt(c, row.Item)); continue; }") && pm.Contains("foreach (var c in later) { if (got >= want) break; From(c, true); }")
              && pm.Contains("foreach (var c in w.Chests) if (w.ChestRoute != null && !w.ChestRoute(c)) wayFirst.Add(c);") && cs.Contains("for (int pass = 0; pass < 2; pass++)")
              && bse.Contains("!AIChestWay.Of(c.tile).NoWay && (c.openedUnix == 0 || c.free > 0)"),
            "GC5 the craft materials and the chest items: a chest found with no way lately is counted and taken after the others, never skipped; the base room count keeps leaving it out");
    }

    // TX1 · TX2 · TX3: the facts the code left out said in the policy's form — where in game words (no inner key), what blocked, what lets it
    // go (every reason has its words); goal_stalled carries the decision model's left-out candidates; the edge facts of a left-out dig found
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
        string goals = NoProgressTests.Src("AIGoals.cs"), cand = NoProgressTests.Src("AIBrain.Candidates.cs"), loop = NoProgressTests.Src("AIBrain.Loop.cs"), xp = NoProgressTests.Src("AIExpedition.cs");
        bool tx2 = goals.Contains("blocked = AIStallText.WithSkipped(AIGoalFeatures.StallNote(server, player, Goal.kind), facts.SkippedNote);")
            && goals.Contains("지난 실패로 뺀 후보: {facts.SkippedNote}")
            && goals.Contains("blocked = AIStallText.WithSkipped($\"새 탐색 후보 없음. {facts.ExploreFrontierNote} {facts.BlockNote}\", facts.SkippedNote);")
            && goals.Contains("else if (AIGoalKinds.Of(Goal.kind)?.Completion == GoalCompletion.FollowTimeout && !string.IsNullOrEmpty(facts.SkippedNote))")
            && goals.Contains("blocked = AIStallText.WithSkipped(\"따라가기 진행 후보 없음.\", facts.SkippedNote);");
        bool tx3 = cand.Contains("skippedKeys.IndexOf(ac.key)") && !cand.Contains("StartsWith(ac.key + \"(\")") && cand.Contains("AIWayLayer.Choices.Mark(alist, StepScriptDecides(prefetch), tnow, S._left, out skippedKeys);");
        bool xpOk = xp.Contains("UntilSep + WayNotes.UntilSay(rec.Reason, AIWayLayer.Memory.ReleaseIn(rec))") && xp.Contains("const string UntilSep = \" — \";");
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
        string fightProdLabel = AICombatMode.FightName("Caveling", FightMode.Back, false);
        string moveProdLabel = AICombatMode.MoveName(MoveDir.Back);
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
            ("maintain-abandon", "maintain", "maintain:abandon:1.1:p3", "abandon", "WoodSword", "", false, 0, 0, "정비 포기 WoodSword"),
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
        var nonSurfaceKinds = new HashSet<string>(StringComparer.Ordinal) { "continue", "stop_action", "request_plan", "inventory_menu", "life_nav", "expedition_nav" };
        var labelOnlyKinds = new HashSet<string>(StringComparer.Ordinal) { "fight", "move", "step", "combo" };
        var unmappedKinds = new List<string>();
        foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string s = System.IO.File.ReadAllText(f);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, @"new\s+AICandidate\s*\{[^}]*\bkind\s*=\s*""([^""]+)"""))
            {
                string k = m.Groups[1].Value;
                if (nonSurfaceKinds.Contains(k) || labelOnlyKinds.Contains(k)) continue;
                if (AIChoiceHead.Verb(k, "") == "대상" && !unmappedKinds.Contains(k)) unmappedKinds.Add(k);
            }
        }
        var unmappedModes = new List<string>();
        void CheckModes(string kind, string fallback, IEnumerable<string> modes)
        {
            foreach (var mo in modes) if (AIChoiceHead.Verb(kind, mo) == fallback) unmappedModes.Add($"{kind}:{mo}");
        }
        CheckModes("farm", "농사", new[] { "hoe", "water", "plant", "harvest", "fill" });
        CheckModes("maintain", "정비", new[] { "repair", "salvage", "upgrade", "recover", "abandon", "salvage_return" });
        CheckModes("smelt", "가공", new[] { "put", "take", "clear" });
        CheckModes("cook", "요리", new[] { "put", "fill", "take", "clear", "clearout" });
        CheckModes("attack", "공격", new[] { "secondary", "summon" });
        CheckModes("away", "물러나기", new[] { "near", "far" });
        var invModes = new HashSet<string>(StringComparer.Ordinal) { "equip", "unequip", "hold", "use", "move", "store", "take", "drop", "give", "inspect" };
        foreach (string f in new[] { "AIInventory.cs", "AIInventoryMenu.cs" })
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(NoProgressTests.Src(f), @"\bmode\s*=\s*""([^""]+)""|case\s*""(errand_[^""]+)"""))
                invModes.Add(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        CheckModes("inventory", "가방 조작", invModes);
        // Chest errand held lines show structured name + chest coord, while left-out keeps "상자 (5,2)".
        var errandOff = new List<(string, string, string, string)> { ("c3", "inventory", "inventory:errand_take:5,2:102:-1:-1:1", "errand_take") };
        string errandHeld = AIHeldLine.Text("inventory", "inventory:errand_take:5,2:102:-1:-1:1", "errand_take", "ignored", "CopperOre", "", false, 0, 0, errandOff, "errand_take");
        bool errandHeldOk = errandHeld.Contains("선택지 c3(상자 꺼내기 CopperOre (5,2))을(를)");
        bool cellKeyOk = AIChoiceHead.HasCellKey("exit:19,-3") && AIChoiceHead.HasCellKey("dig:5,5")
            && !AIChoiceHead.HasCellKey("inventory:errand_take:2,-12:7:0:1:1")
            && !AIChoiceHead.HasCellKey("craft:CopperBar:v0") && !AIChoiceHead.HasCellKey("edgefill:0:5,6:out")
            && !AIChoiceHead.HasCellKey("edgerepair:5,6:out") && !AIChoiceHead.HasCellKey("place:WoodenDoor@5,6:out");
        string combatOptSrc = NoProgressTests.Src("AICombatOptions.cs");
        int combatOptLabels = System.Text.RegularExpressions.Regex.Matches(combatOptSrc, @"targetLabel\s*=\s*enemy\.id\.ToString\(\)").Count;
        bool noCandHead = !NoProgressTests.Src("Core/AIWayNotes.cs").Contains("CandHead")
            && NoProgressTests.Src("AIBrain.Candidates.Gather.cs").Contains("kind = \"break\", key = \"break:\" + b.e.Index, entity = b.e, tile = bt, targetLabel = b.id.ToString(),")
            && NoProgressTests.Src("AIFarm.cs").Contains("kind = \"break\", key = k, entity = x.c.e, tile = AIBody.TileOf(x.p), targetLabel = x.c.id.ToString(),")
            && NoProgressTests.Src("AIBrain.Candidates.Combat.cs").Contains("kind = \"attack\", key = k, entity = e.entity, tile = et, targetLabel = e.id.ToString(),")
            && NoProgressTests.Src("AIBrain.Candidates.Combat.cs").Contains("kind = \"attacknow\", key = \"attacknow:\" + e.entity.Index, entity = e.entity, tile = et, targetLabel = e.id.ToString(),")
            && NoProgressTests.Src("AIBrain.Candidates.Follow.cs").Contains("kind = \"attack\", key = \"attack:\" + ne.entity.Index, entity = ne.entity, tile = AIEdge.EnemyTile(server, ne.pos), targetLabel = ne.id.ToString(),")
            && combatOptLabels >= 3;
        Check(keyOnlyOk && cellPlaceSayOk && headDiff.Count == 0 && unmappedKinds.Count == 0 && unmappedModes.Count == 0 && errandHeldOk && cellKeyOk && noCandHead,
            $"TX1b structural choice heads ({prodCases.Length} cases): keyOnly={keyOnlyOk}, cellPlaceSay={cellPlaceSayOk}, errandHeld={errandHeldOk}, cellKey={cellKeyOk}, noCandHead={noCandHead}(opts={combatOptLabels}), unmappedKinds=[{string.Join(",", unmappedKinds)}], unmappedModes=[{string.Join(",", unmappedModes)}], diff={string.Join(" | ", headDiff)}");
        Check(bad.Count == 0 && exit == "출구 (12,3): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름"
              && dig == "기억한 광석 CopperOre (85,23): 길 못 찾음: 벽 — 지도가 바뀌거나(파기·놓기·새로 봄) 더 센 곡괭이를 쥐면 다시 재 보고 길이 나오면 다시 고름, 늦어도 142초 뒤"
              && WayNotes.PlaceSay("dig:5,5") == "파기 칸 (5,5)" && WayNotes.PlaceSay("inventory:errand_take:2,-12:7:0:1:1") == "상자 (2,-12)" && !WayNotes.PlaceSay("follow:9").Contains(":")
              && tx2 && tx3 && xpOk && loop.Contains("지난 실패로 잠시 후보에서 뺀 대상: {_skippedNote}"),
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
        string menu = NoProgressTests.Src("AIInventoryMenu.cs"), share = NoProgressTests.Src("AIShare.Deposits.cs") + NoProgressTests.Src("AIShare.StoreRoute.cs");
        bool wired = menu.Contains("int r = AIWayLayer.Memory.ChestRank(a.tile).CompareTo(AIWayLayer.Memory.ChestRank(b.tile));") && share.Contains("return PickByWay(") && share.Contains("pick = PickByWay(")
            && !menu.Contains("ChestRank(m.tile) > 0) continue") && !share.Contains("if (rank[s] > 0) continue");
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
        string inv = NoProgressTests.Src("AIInventory.cs"), cs = NoProgressTests.Src("AIBrain.CraftScript.cs"), bse = NoProgressTests.Src("AIBase.cs"), sh = NoProgressTests.Src("AIShare.OwedStore.cs");
        int tried = cs.IndexOf("string TriedChestNote(", StringComparison.Ordinal);
        string body = tried < 0 ? "" : cs.Substring(tried, Math.Max(0, cs.IndexOf("// a store naming no place:", tried, StringComparison.Ordinal) - tried));
        Check(inv.Contains("if (AIInventory.Errand(_move.mode)) _errandGoal = AIGoals.Goal;") && bse.Contains("ReferenceEquals(S.errandFailGoal, g)")
              && cs.Contains("f.ErrandFailed = AIBase.ErrandFailedFor(Goal);") && cs.Contains("f.ChestNote = TriedChestNote(server, player, Goal.kind == GoalKind.Store);")
              && body.Contains("AIPlanner.StoreStepKind(Goal.source)") && body.Contains("AIShare.OwedHostIs(") && body.Contains("지목한 상자만 시도함") && body.Contains("아직 안 가 본 역할·넘침 상자")
              && !body.Contains("SetGoal") && sh.Contains("_owedBook.HostRouted(AIAgent.Cur.Name, st.Item, spot.Key);"),
            "CS-1 · CT-G4 · CT-J1 · OS3 wiring: the errand's goal taken at its start, its failed end kept for that goal; one place makes the tried chest's words by the step's kind; no goal set again by code");
    }

    // the brain's own failure counts are gone (the failure memory is the one record): no counts, no leave-out window, no words read
    // back for a missing way, nothing of them in the assembly record
    static void BrainCountsGone()
    {
        string brain = NoProgressTests.Src("AIBrain.cs"), asm = NoProgressTests.Src("Core/AICandidateAssembler.cs"), loop = NoProgressTests.Src("AIBrain.Loop.cs"), w = NoProgressTests.Src("Core/AIWFields.cs");
        var left = new List<string>();
        foreach (var n in new[] { "_fails", "_failKeys", "_failTiles", "_wayFails", "FailMemorySeconds" }) if (brain.Contains(n) || loop.Contains(n)) left.Add("AIBrain " + n);
        foreach (var n in new[] { "LeaveOutAfter", "FailNote", "RecordFailure", "WayFailure", "TerrainKey", "ReleaseAfterTerrainChange", "MovedTiles", "그 뒤 대상이 옮겨감" }) if (asm.Contains(n)) left.Add("AICandidateAssembler " + n);
        if (loop.Contains("\\\"failMemory\\\"") || loop.Contains("\\\"fails\\\"")) left.Add("ASM-IN fails");
        foreach (var n in new[] { "AIBrain.State._fails	", "AIBrain.State._failTiles	", "AIBrain.State._wayFails	" }) if (w.Contains(n)) left.Add("AIWFields " + n.Trim());
        Check(left.Count == 0, $"the brain's own failure counts are gone (one record: the member's failure memory): {string.Join(", ", left)}");
    }

    // WC10: a step script's build — the memory leaves nothing out, the facts only; the build handed to the decision model after all
    // leaves them out then (the game side: AIWayLayer.Choices.Mark and LeaveOutLate)
    static void ScriptBuild()
    {
        string ch = NoProgressTests.Src("AIWayLayer.Choices.cs"), cand = NoProgressTests.Src("AIBrain.Candidates.cs"), loop = NoProgressTests.Src("AIBrain.Loop.Cycle.cs");
        int pick = loop.IndexOf("if (StepScriptDecides(prefetch) && StepScriptPickSafe(server, player, now, prepared, o, cands)) yield break;", StringComparison.Ordinal);
        int late = loop.IndexOf("_skippedNote = AIWayLayer.Choices.LeaveOutLate(cands, _skippedNote);", StringComparison.Ordinal);
        int send = loop.IndexOf("if (string.IsNullOrEmpty(key)) { _needCall = true; yield break; }", StringComparison.Ordinal);
        Check(cand.Contains("skipped = AIWayLayer.Choices.Mark(alist, StepScriptDecides(prefetch), tnow, S._left, out skippedKeys);") && ch.Contains("if (v.Skip && !decides) { skipped.Add(") && ch.Contains("if (v.Skip) late.Add(")
              && pick > 0 && late > pick && send > late && !cand.Contains("AICandidateAssembler.Mark(alist, tnow, _fails"),
            "WC10 a step script's build: the memory's leave-outs held, the facts only; a build handed to the decision model leaves them out then");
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

    // WC12: a way not found the gather script noted leaves the decision model's dig of that cell out
    static void GatherPlanNone()
    {
        var me = new WayMemoryTests.Me { B = (0, 0) }; var m = new AIWayMemory();
        m.NotePlanNone(me, 85, 23, "목표 쪽으로 아는 땅에서 더 가까워질 길 없음", "dig:85,23", null, true, 1);
        var v = m.AskChoice(WayChooser.Code, Dig(85, 23), me);
        Check(v.Skip && v.Rec.Reason == WayReason.PlanNone, $"WC12 the gather script's way not found leaves the decision model's dig out ({v.Kind})");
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
    // the brain's own failure counts are not read for the leave-outs any more (the D16 cells, the blind dig's ends, the map verdict's digs,
    // the input line)
    static void BrainWiring()
    {
        string ch = NoProgressTests.Src("AIWayLayer.Choices.cs"), ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), fo = NoProgressTests.Src("AIBrain.Candidates.Follow.cs"), loop = NoProgressTests.Src("AIBrain.Loop.Input.cs");
        string mem = NoProgressTests.Src("Core/AIWayNotes.cs");
        int kp = mem.IndexOf("public static WayPlace KeyPlace(", StringComparison.Ordinal);
        Check(ch.Contains("else if (WayNotes.ErrandChestTile(key, out int cx, out int cy)) { a.HasTile = true; a.X = cx; a.Y = cy; }") && kp > 0 && mem.IndexOf("if (ErrandChestTile(key, out int x, out int y)) return WayPlace.Tile(", kp, StringComparison.Ordinal) > kp
              && !ex.Contains("_fails") && !fo.Contains("_fails") && !fo.Contains("_wayFails") && ex.Contains("if (AIWayLayer.Choices.BlindNear(e.t.x, e.t.y))")
              && loop.Contains("지난 실패로 잠시 후보에서 뺀 대상: {_skippedNote}") && !loop.Contains("최근 두 번 실패해"),
            "WC14 wiring: the direct errand asked by its chest's cell (one function with the entrance); the D16 cells, the blind ends and the verdict digs read the failure memory, not the brain's counts; the input line");
    }

    // WC4b: the entrance notes an act that is not a walk (a mine, a dig, a break) and a walk the blast filter held at the key's Choice
    // place: the move rules' dig row, the gather script's dig and mine rows and the blind dig at the same cell do not meet it (3a · 3b as
    // they were — the gather script's own act failed once leaves its row in); the decision model's ask sees it
    static void ActsAtTheEntrance()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        var rowAsk = (WayAskFor)typeof(MoveRunState).GetField("RowAsk", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var gatherAsk = (WayAskFor)typeof(GatherScriptState).GetField("GatherAsk", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var notes = new List<string>();
        foreach (var (key, walk, blast) in new[] { ("mine:5,5", false, false), ("dig:5,5", true, true), ("break:5,5", false, false) })
        {
            var e = new WalkEnd { Status = WalkEndStatus.Failed, ChoiceKey = key, RunKey = key, FailKey = "캐지 못함", FailHead = "캐지 못함" };
            var why = WayNotes.OfEnd(e, walk, false, blast, false);
            var place = WayNotes.PlaceOfEnd(e, why == WayReason.ActFailed);
            var r = m.Note(place, why, WayNotes.Shape(e.FailKey), new WayEvidence { Blocks = e.FailHead }, WayNotes.ActGather, "실패: 캐지 못함", me.T, me.Unix);
            notes.Add($"{why} {r.Place.Text}");
        }
        bool choice = notes.TrueForAll(n => n.StartsWith("ActFailed choice(") && n.EndsWith("@5,5)"));
        bool row = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5), me, rowAsk).Skip;
        bool gather = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5), me, gatherAsk).Skip;
        bool blind = !m.Ask(WayChooser.Code, WayPlace.Tile(5, 5, 0f, true), me, new WayAskFor { Reasons = w => w != WayReason.ZeroStep }).Skip;
        var v = m.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "mine", Key = "mine:5,5", HasTile = true, X = 5, Y = 5 }, me);
        Check(choice && row && gather && blind && v.Kind == WayVerdictKind.UseWithFact && v.Rec.Reason == WayReason.ActFailed,
            $"WC4b the acts that are not walks at their Choice place ({string.Join(", ", notes)}); the move rules' row ({row}), the gather script's ({gather}), the blind dig ({blind}) do not meet them; the decision model's ask sees one ({v.Kind})");
    }

    // WM10 (the game side): the entrance notes every failure of a key at its place (an act at its Choice place), its sub key the
    // failure key with the numbers aside and whether its end said no way; a key done lets its walk and act failures go — no failure
    // without a place is dropped there any more
    static void EntranceWiring()
    {
        string src = NoProgressTests.Src("AIWayLayer.Memory.cs");
        int at = src.IndexOf("internal static void FromEnd(", StringComparison.Ordinal);
        string end = at < 0 ? "" : src.Substring(at, Math.Min(src.Length - at, 3000));
        Check(end.Contains("WayNotes.PlaceOfEnd(e, why == WayReason.ActFailed)") && end.Contains("var ev = WayNotes.EndEvidence(e);") && end.Contains("WayNotes.Shape(Cut(e.FailKey, 80))")
              && end.Contains("if (e.Status == WalkEndStatus.Done) { Done(e, notWalk, now); return; }") && end.Contains("h.Mem.ReleaseDone(key, "),
            "WM10 wiring: the entrance (AIWayLayer.Memory.FromEnd) notes an act at its Choice place, the failure key's shape and the end's no way; a key done lets its failures go");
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
    // by the chest facts; the decision model's ask sees it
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
            $"WC4 kind for kind: a Choice record is not met by the move rules' tile / exit ask ({row}), the gather script's ({gather}), the blind dig's ({skip}), the chest facts ({chest}); the decision model's ask sees it ({v.Kind})");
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

    // WC7: continue · wait are not asked; the fight options and the healing eat are asked and never left out; any other is asked
    static void Asked()
    {
        var me = new WayMemoryTests.Me(); var m = new AIWayMemory();
        N(m, me, WayPlace.Choice("attack:9", null), WayReason.ActFailed, "k"); N(m, me, WayPlace.Choice("attack:9", null), WayReason.ActFailed, "k");
        var kinds = new[] { ("continue", "dig:1,1"), ("wait", "wait"), ("attack", "attack:9"), ("away", "away:9"), ("retreat", "retreat:9"), (AIFieldChoices.HealKind, "eat:Heal"), ("dig", "dig:1,1"), ("follow", "follow:1") };
        var got = new List<string>(); foreach (var (k, key) in kinds) got.Add(AIWayMemory.ChoiceKindOf(k, key).ToString());
        var v = m.AskChoice(WayChooser.Code, new WayChoiceAsk { Kind = "attack", Key = "attack:9", NoSkip = true }, me);
        Check(string.Join(" ", got) == "Skip Skip FactOnly FactOnly FactOnly FactOnly Ask Ask" && v.Kind == WayVerdictKind.UseWithFact && v.Rec.Count == 2,
            $"WC7 which candidates are asked: {string.Join(" ", got)}; a fight option failed twice kept with its fact ({v.Kind})");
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

        string ch = NoProgressTests.Src("AIWayLayer.Choices.cs"), cand = NoProgressTests.Src("AIBrain.Candidates.cs"), coreCh = NoProgressTests.Src("Core/AIWayMemory.Choices.cs");
        int CountOf(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }
        bool noKoreanLabels = !coreCh.Contains("기억한 상자 ") && !coreCh.Contains("기억한 정비 시설") && !coreCh.Contains("요리 솥") && !coreCh.Contains("기억한 제작대 ");
        bool tagSites = CountOf(NoProgressTests.Src("AIBase.cs"), "WalkTargetKind.Chest") == 2
            && CountOf(NoProgressTests.Src("AIMaintenance.cs"), "WalkTargetKind.Maintenance") == 2
            && CountOf(NoProgressTests.Src("AICook.cs"), "WalkTargetKind.CookPot") == 1
            && CountOf(NoProgressTests.Src("AICraft.cs"), "WalkTargetKind.CraftStation") == 1
            && CountOf(NoProgressTests.Src("AIBrain.Prep.cs"), "WalkTargetKind.CraftStation") == 1;
        bool wired = ch.Contains("bool factOnly = kind == WayChoiceKind.FactOnly || c.noSkip;")
            && ch.Contains("var chooser = factOnly ? WayChooser.Named : WayChooser.Code;")
            && ch.Contains("mem.AskChoice(chooser, AskOf(c.kind, c.key, c.hasTile, c.tx, c.ty, factOnly), me)")
            && ch.Contains("mem.ChoiceNote(v.Rec, chooser, me.Unix)")
            && cand.Contains("ty = c.tile.y, noSkip = AIWayMemory.IsGoalDesignated(Goal.kind, Goal.where,")
            && cand.Contains("c.walkTarget)")
            && noKoreanLabels && tagSites;
        Check(t1 && t2 && vn.Kind == WayVerdictKind.UseWithFact && !vn.Skip && vf.Kind == WayVerdictKind.UseWithFact && !vf.Skip
              && !namedNote.Contains("45초 동안 후보에서 빠짐") && namedNote.Contains("그 뒤 바뀐 것 없음") && wired,
            $"DesignatedNoSkip: designated ({t1}), code-picked counterexamples ({t2}), PlanNone/Failedx2 kept with Named note ({vn.Kind}/{vf.Kind}), wired ({wired}, noKorean={noKoreanLabels}, sites={tagSites})");
    }

    // Host follow retry guard: paces near-instant failures, notifies planner once per goal revision, resets on Done or new revision.
    static void FollowGuard()
    {
        var g = new FollowRetryGuard();
        var r1 = g.NoteFailed(10, 0.1f);
        var r2 = g.NoteFailed(10, 0.1f);
        var r3 = g.NoteFailed(10, 0.1f);
        var r4 = g.NoteFailed(10, 3.0f);
        var rNew = g.NoteFailed(11, 0.1f);
        var rNew2 = g.NoteFailed(11, 0.1f);
        g.Reset();
        var rDone = g.NoteFailed(11, 0.1f);

        bool logic = !r1.backoff && !r1.replan && r1.count == 1
            && r2.backoff && r2.replan && r2.count == 2
            && r3.backoff && !r3.replan && r3.count == 3
            && !r4.backoff && !r4.replan && r4.count == 4
            && !rNew.backoff && !rNew.replan && rNew.count == 1
            && rNew2.backoff && rNew2.replan && rNew2.count == 2
            && !rDone.backoff && !rDone.replan && rDone.count == 1;

        string fo = NoProgressTests.Src("AIBrain.Candidates.Follow.cs"), br = NoProgressTests.Src("AIBrain.cs");
        bool wired = fo.Contains("ConditionalWeakTable<State, FollowRetryGuard>")
            && fo.Contains("if (Goal.kind != GoalKind.Follow || !(s is FollowSkill)) return;")
            && fo.Contains("if (s.Status != SkillStatus.Failed || s.End == SkillEnd.Down) return;")
            && fo.Contains("if (backoff && !_inCombat) _retryAt = math.max(_retryAt, now + Settings().waitSeconds);")
            && fo.Contains("if (replan && AIGoalCountSources.Current(out var server, out var player))")
            && br.Contains("FollowRetryEnded(s, now);");
        Check(logic && wired, $"FollowGuard: logic ({logic}), wired ({wired})");
    }

    // SkippedNote propagates through AIStallText.WithSkipped to Feature, Inventory, Explore, and FollowTimeout stall notes.
    static void SkippedNotePropagation()
    {
        string skip = "파기 칸 (5,5): 길 막힘 — 그 둘레가 바뀌면 다시 고름";
        string feat = AIStallText.WithSkipped("농장 작업 후보 없음.   ", skip);
        string empty = AIStallText.WithSkipped("", skip);
        string noSkip = AIStallText.WithSkipped("농장 작업 후보 없음.   ", "");
        string dedup = AIStallText.WithSkipped(feat, skip);
        string parsed = AIStallText.Facts(feat, "목표 대상", "", "");

        bool ok = feat == "농장 작업 후보 없음." + AIStallText.SkippedLabel + skip
            && empty == "진행 후보 없음." + AIStallText.SkippedLabel + skip
            && noSkip == "농장 작업 후보 없음."
            && dedup == feat
            && parsed.Contains(AIStallText.SkippedLabel.Trim()) && parsed.Contains("파기 칸 (5,5): 길 막힘");
        Check(ok, $"SkippedNotePropagation: WithSkipped trim/dedup/empty/Facts ({ok})");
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
}
