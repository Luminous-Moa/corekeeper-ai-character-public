// BOARD — 공용생활 team board: merge and gone marks, busy, waiting plans, the report number of a source, the place check,
// the smelt station ranking, FitTeam with the §11 N-3 identifier rule (Core/AIShareBoard.cs; design.md 3 · 4, 7-1).
using System;
using System.Collections.Generic;

public static class ShareBoardTests
{
    static BoardStation Fur(int x, int y, string by, long ms, int coming = 0, int outN = 0, bool known = true, string placed = "")
        => new BoardStation { Key = $"station:Furnace@{x},{y}", Kind = "Furnace", X = x, Y = y, SeenBy = by, SeenMs = ms, Process = true, StateKnown = known, InputItem = coming > 0 ? "CopperOre" : "", InputN = coming * 5, OutputItem = outN > 0 ? "CopperBar" : "", OutputN = outN, Coming = coming, Left = coming * 4f, PlacedBy = placed };
    static BoardStation Bench(int x, int y) => new BoardStation { Key = $"station:WoodenWorkBench@{x},{y}", Kind = "WoodenWorkBench", X = x, Y = y, SeenMs = 1 };

    static void ReportHistoryAndStock()
    {
        var history = new ShareReportHistory();
        var station = new Dictionary<string, List<string>> { ["Furnace"] = new List<string> { "station:Furnace@1,0" } };
        history.Note(2, station);
        history.Bind("llm:a#2");
        for (int report = 3; report <= 10; report++) history.Note(report, null);
        history.Bind("llm:a#2");
        Program.Check(history.ShownFor("llm:a#2", "Furnace").Contains("station:Furnace@1,0")
            && history.ShownFor("llm:b#2", "Furnace") == null && history.ShownFor("llm:b#10", "Furnace").Count == 0,
            "The running plan retains its bound report after eviction. Other plans can read only the eight retained reports");
        history.Bind("host");
        Program.Check(history.ShownFor("llm:a#2", "Furnace") == null && history.ShownFor(null, "Furnace") == null,
            "Changing plans releases the evicted report. A source without a report has no snapshot");

        var board = new ShareBoard();
        var chest = new BoardChest { Key = "chest:1,1", X = 1, Y = 1, Opened = true };
        chest.Items["CopperBar"] = 5;
        board.PutChest(chest);
        board.PutChest(new BoardChest { Key = "chest:2,1", X = 2, Y = 1 });
        board.PutChest(new BoardChest { Key = "chest:20,1", X = 20, Y = 1, Opened = true, Items = chest.Items });
        var furnace = Fur(1, 0, "Grok", 1, coming: 2, outN: 3);
        board.PutStation(furnace);
        board.PutStation(Fur(20, 0, "Grok", 1, coming: 6, outN: 9));
        var stock = board.StockOf("CopperBar", (x, y) => x < 10);
        Program.Check(board.OpenedAt(1, 1) == chest && board.OpenedAt(2, 1) == null
            && stock.ChestsKnown && stock.InChest.Count == 1 && stock.ChestNow == 5 && stock.StationNow == 3
            && stock.StationComing == 2 && stock.AtStation[furnace.Key] == 5 && stock.StationOut[furnace.Key] == 3
            && stock.Detail == "chest:1,1 5·Furnace@1,0 3",
            "Board stock counts opened base chests and known furnace output in the base; coming output is kept separately");
    }

    public static void Run()
    {
        ReportHistoryAndStock();
        // merge: the latest observation of a key wins; a sighting without slot state keeps the known state
        var b = new ShareBoard();
        b.PutStation(Fur(2, 1, "Gemini", 1000, coming: 2));
        b.PutStation(Fur(2, 1, "Claude", 900, outN: 9));
        Program.Check(b.Stations["station:Furnace@2,1"].SeenBy == "Gemini" && b.Stations["station:Furnace@2,1"].Coming == 2, "BOARD1. per key the latest observation wins (Gemini 1000 over Claude 900)");
        b.PutStation(Fur(2, 1, "Grok", 2000, known: false));
        Program.Check(b.Stations["station:Furnace@2,1"].Coming == 2 && b.Stations["station:Furnace@2,1"].SeenMs == 2000 && b.Stations["station:Furnace@2,1"].SeenBy == "Grok", "BOARD1. a newer sighting without slot state keeps the last known state");
        // gone marks
        b.MarkGone("station:Furnace@2,1", 2500);
        b.PutStation(Fur(2, 1, "Claude", 2400, coming: 1));
        Program.Check(!b.Stations.ContainsKey("station:Furnace@2,1"), "BOARD2. seen gone: out, and an older sighting does not bring it back");
        b.PutStation(Fur(2, 1, "Claude", 3000));
        Program.Check(b.Stations.ContainsKey("station:Furnace@2,1"), "BOARD2. a newer sighting (placed again) brings it back");
        b.PutChest(new BoardChest { Key = "chest:-2,1", X = -2, Y = 1, Opened = true, Free = 4, Slots = 11, Items = new Dictionary<string, int> { ["CopperBar"] = 6 }, SeenBy = "Claude", SeenMs = 100, OpenedMs = 100 });
        b.PutChest(new BoardChest { Key = "chest:-2,1", X = -2, Y = 1, Opened = false, SeenBy = "Grok", SeenMs = 500 });
        Program.Check(b.Chests["chest:-2,1"].Opened && b.Chests["chest:-2,1"].Items["CopperBar"] == 6 && b.Chests["chest:-2,1"].SeenMs == 500, "BOARD2. a chest's contents: the latest opening wins over a later look from outside");
        b.MarkGone("chest:-2,1", 600);
        Program.Check(!b.Chests.ContainsKey("chest:-2,1"), "BOARD2. a chest seen gone goes");
        // busy
        Program.Check(AIShareBoard.Busy(Fur(0, 0, "", 1, coming: 2)) && !AIShareBoard.Busy(Fur(0, 0, "", 1, outN: 5)) && !AIShareBoard.Busy(Bench(0, 0)) && !AIShareBoard.Busy(Fur(0, 0, "", 1, coming: 2, known: false))
            && AIShareBoard.Busy(new BoardStation { Pot = true, Cooking = true }) && !AIShareBoard.Busy(new BoardStation { Process = true, StateKnown = true, Coming = 3, Stalled = true }),
            "BOARD3. busy: a furnace with something coming (not stopped, state seen), a pot cooking; a button station never; output only is not busy");
        // waiting plans
        b.PutMember(new BoardMember { Name = "Claude", Index = 0, Wheres = new List<string> { "station:Furnace@2,1", "station:WoodenWorkBench@2,-1" } });
        b.PutMember(new BoardMember { Name = "Gemini", Index = 2, GoalWhere = "station:Furnace@2,1" });
        b.PutMember(new BoardMember { Name = "Grok", Index = 3, Wheres = new List<string> { "station:Furnace@-1,-3" } });
        var wait = b.WaitingFor("station:Furnace@2,1");
        Program.Check(wait.Count == 2 && wait[0] == "Claude" && wait[1] == "Gemini", "BOARD4. waiting plans at a station: steps left there + the running goal's where (Claude · Gemini)");
        // ReportOf
        Program.Check(AIShareBoard.ReportOf("llm:grok#12") == 12 && AIShareBoard.ReportOf("host") == -1 && AIShareBoard.ReportOf("llm:claude") == -1 && AIShareBoard.ReportOf(null) == -1 && AIShareBoard.ReportOf("llm:a#b#7") == 7,
            "BOARD5. the report number of a plan source llm:{id}#{n}");
        // PlaceCheck
        var shown = new List<string> { "station:Furnace@-1,-3" };
        var now = new List<BoardStation> { Fur(-1, -3, "", 1, coming: 2), Fur(2, 1, "Gemini", 1, placed: "Gemini") };
        var p1 = AIShareBoard.PlaceCheck("Furnace", 1, true, false, true, 12, null, now);
        Program.Check(p1.Go && p1.Log == "PLACE-CHECK no snapshot", "BOARD6. no snapshot → Go (a false skip would break 합의 4), logged");
        Program.Check(AIShareBoard.PlaceCheck("Furnace", 1, true, false, false, 12, shown, now).Go && AIShareBoard.PlaceCheck("Furnace", 1, true, true, true, 12, shown, now).Go && AIShareBoard.PlaceCheck("Torch", 1, false, false, true, 12, shown, now).Go,
            "BOARD6. outside the shared base, a host goal, not a crafting station → Go");
        var p3 = AIShareBoard.PlaceCheck("Furnace", 1, true, false, true, 12, shown, now);
        Program.Check(!p3.Go && p3.NewIdle.Count == 1 && p3.Text.StartsWith("place Furnace 건너뜀 — 정한 보고 #12 때 기지 Furnace 1개(@-1,-3)였는데 그 뒤 Furnace@2,1을(를) 놓았고 지금 비어 있음") && p3.Log.StartsWith("PLACE-SKIP"),
            "BOARD6. a new idle Furnace since report #12 → Skip, said: " + p3.Text);
        var busyNew = new List<BoardStation> { Fur(-1, -3, "", 1), Fur(2, 1, "Gemini", 1, coming: 3) };
        Program.Check(AIShareBoard.PlaceCheck("Furnace", 1, true, false, true, 12, shown, busyNew).Go, "BOARD6. the new ones are all busy → Go");
        var p5 = AIShareBoard.PlaceCheck("Furnace", 2, true, false, true, 12, shown, now);
        Program.Check(p5.Go && p5.Count == 1, "BOARD6. count 2 with one new idle → place 1");
        // RankForSmelt
        var st = new List<BoardStation> { Fur(10, 0, "", 1, coming: 3), Fur(20, 0, "", 1), Fur(1, 0, "", 1, outN: 4), new BoardStation { Key = "station:Furnace@2,0", Kind = "Furnace", X = 2, Y = 0, Process = true, StateKnown = true, OutputItem = "TinBar", OutputN = 2 } };
        var rank = AIShareBoard.RankForSmelt("CopperBar", "CopperOre", st, k => k == "station:Furnace@20,0" ? 2 : 0, 0, 0);
        Program.Check(string.Join(",", rank.ConvertAll(s => s.Key)) == "station:Furnace@1,0,station:Furnace@20,0,station:Furnace@10,0,station:Furnace@2,0",
            "BOARD7. RankForSmelt: not busy first (same output ok), fewer waiting plans, busy after, another result in the output last: " + string.Join(",", rank.ConvertAll(s => s.Key)));
        // FitTeam and the N-3 identifier rule
        var bb = new ShareBoard();
        bb.PutStation(Fur(2, 1, "Gemini", 1, coming: 2, outN: 2));
        bb.PutStation(Fur(-1, -3, "Claude", 1)); bb.Stations["station:Furnace@-1,-3"].Visible = true;
        bb.PutStation(Fur(60, 0, "Claude", 1));   // outside the shared base
        foreach (var (x, y) in new[] { (2, -1), (3, 0), (-3, 0), (0, -2) }) bb.PutStation(Bench(x, y));
        bb.PutChest(new BoardChest { Key = "chest:-2,1", X = -2, Y = 1, Opened = true, Free = 4, Slots = 11, Items = new Dictionary<string, int> { ["CopperBar"] = 6, ["Wood"] = 40 }, SeenBy = "Claude", SeenMs = 5, OpenedMs = 5 });
        bb.PutChest(new BoardChest { Key = "chest:-2,-1", X = -2, Y = -1, SeenBy = "Gemini", SeenMs = 5 });
        bb.PutMember(new BoardMember { Name = "Gemini", Index = 2, GoalWhere = "station:Furnace@2,1" });
        var mine = new HashSet<string> { "station:Furnace@-1,-3", "station:Furnace@60,0", "station:WoodenWorkBench@2,-1", "station:WoodenWorkBench@3,0", "station:WoodenWorkBench@-3,0", "station:WoodenWorkBench@0,-2", "chest:-2,1" };
        var rows = AIShareBoard.BaseRows(bb, mine, new List<ShareBase> { AIShareBases.Core }, 0, 0, ms => "3분 전", "Claude", 2);
        var t = AIShareBoard.FitTeamFacts(new List<BoardMember>(), rows, new List<TeamSharedRow>(), null);
        var tBase = AIShareBoard.RenderBaseLines(t);
        string all = string.Join(" | ", tBase);
        Program.Check(tBase.Count == 3 && tBase[0] == "Furnace 2개: station:Furnace@-1,-3 빔 · @2,1 가공 중(CopperOre 10→CopperBar, 약 8초, 출력 2), 화면 밖 — 3분 전 관측 기준 추정 기다리는 계획 1(Gemini) (Gemini가 봄, 내 기억엔 없음 — 가서 보면 씀)"
            && tBase[1] == "WoodenWorkBench 4개 바로 씀: station:WoodenWorkBench@-3,0 · station:WoodenWorkBench@0,-2 · station:WoodenWorkBench@2,-1 · station:WoodenWorkBench@3,0"
            && tBase[2] == "공용 상자 2개(기억 값 — 아직 못 읽음) · 남은 칸 4: 본 기지 상자 합(상자 1개) CopperBar 6·Wood 40 · 안을 모르는 상자 1개((-2,-1))",
            "BOARD8. team.base: base chests render one summary line with free slots, sum and unseen tail; the board-only Furnace@2,1 has no identifier; outside the base (60,0) not in team.base: " + all);
        Program.Check(t.HasShownId("station:Furnace@-1,-3") && !t.HasShownId("station:Furnace@2,1") && !t.HasShownId("station:Furnace@60,0") && t.HasShownId("chest:-2,1") && t.HasShownId("chest:-2,-1") && t.HasShownId("station:WoodenWorkBench@3,0"),
            "BOARD8. the identifiers team.base carried = my-memory stations and base table chests");
        var placeLines = new List<PlaceLine>
        {
            new PlaceLine { Group = "other", Sub = "station", Key = "station:Furnace@-1,-3", Text = "station:Furnace@-1,-3 제작대, 3칸, 기지 안" },
            new PlaceLine { Group = "other", Sub = "station", Key = "station:Furnace@60,0", Text = "station:Furnace@60,0 제작대, 60칸" },
            new PlaceLine { Group = "ore", Sub = "CopperOre", Text = "ore:CopperOre@5,5 광석 벽, 7칸" },
            new PlaceLine { Group = "other", Sub = "chest", Key = "chest:-2,-1", IsChestArea = false, Text = "chest:-2,-1 공용 상자, 2칸" },
            new PlaceLine { Group = "other", Sub = "chest", Key = "chest:-2,-1", IsChestArea = true, Text = "chest:-2,-1 공용 상자, 2칸 — area:0,0,32 구역의 상자 50개 중 가장 가까운 것" },
        };
        placeLines.RemoveAll(l => (l.Sub == "station" || l.Sub == "chest" && !l.IsChestArea) && !string.IsNullOrEmpty(l.Key) && t.HasShownId(l.Key));
        Program.Check(placeLines.Count == 3 && placeLines.Exists(l => l.Key == "station:Furnace@60,0") && placeLines.Exists(l => l.Group == "ore") && placeLines.Exists(l => l.IsChestArea),
            "BOARD8. places filter removes shown station/non-area chest lines by PlaceLine.Key and IsChestArea while keeping outside-base and chest-area lines");
        // budgets and the drop order
        var members = new List<BoardMember>();
        for (int i = 0; i < 3; i++) members.Add(new BoardMember { Name = "M" + i, Index = i, Goal = "구리 투구 만들기", Now = $"2/4 smelt take CopperBar 6 station:Furnace@2,{i}", Builds = new List<string> { new string('a', 48), new string('b', 48), new string('c', 48) }, Claims = new string('c', 200), Waiting = "CopperBar 6 — Furnace@2,1 약 40초", Where = "기지 3칸" });
        var sharedRows = new List<TeamSharedRow>();
        for (int i = 0; i < 5; i++) sharedRows.Add(new TeamSharedRow { Item = "Item" + i, Related = i % 2 == 0, Text = "Item" + i + " — " + new string('s', 160) });
        var t2 = AIShareBoard.FitTeamFacts(members, AIShareBoard.BaseRows(bb, mine, new List<ShareBase> { AIShareBases.Core }, 0, 0, ms => "3분 전", "Claude"), sharedRows, null, out var m2, 900, 600);
        var t2Shared = AIShareBoard.RenderSharedLines(t2);
        var t2Dropped = new List<string>(t2.Dropped);
        Program.Check(m2.SharedChars <= 600 && t2Shared.Count == 3 && t2Shared.TrueForAll(s => s.StartsWith("Item0") || s.StartsWith("Item2") || s.StartsWith("Item4")) && t2Dropped.Contains("shared:Item3") && t2Dropped.Contains("shared:Item1"),
            "BOARD9. shared over 600: the items no other member is in go first (Item1, Item3)");
        var t2Members = new List<BoardMember>(t2.Members);
        Program.Check(m2.MembersChars <= 900 && t2Members.TrueForAll(m => m.Claims == "") && t2.Members[2].Builds.Count == 0 && t2.Members[1].Builds.Count == 3 && t2.Members[0].Builds.Count == 3
            && t2Dropped.IndexOf("members.claims:M0") >= 0 && t2Dropped.IndexOf("members.claims:M0") < t2Dropped.IndexOf("members.builds:M2") && !t2Dropped.Exists(d => d.StartsWith("members.waiting:") || d.StartsWith("members.now:") || d.StartsWith("members.goal:"))
            && t2.Members[2].Omitted.Contains("builds") && t2.Members[0].Omitted.Contains("claims") && !t2.Members[0].Omitted.Contains("builds"),
            $"BOARD9. members over 900: claims go first (from the last member), then builds item by item from the end; builds are never cut, each member says what it left out ({m2.MembersChars} chars; builds {string.Join("·", t2Members.ConvertAll(m => m.Builds.Count))}; dropped {string.Join(",", t2Dropped)})");
        string tj9 = AIShareBoard.RenderTeamJson(t2, x => x);
        Program.Check(tj9.Contains("\"where\":\"기지 3칸\",\"omitted\":\"builds,claims\"}") && tj9.Contains("\"builds\":\"" + new string('a', 48) + " · " + new string('b', 48) + " · " + new string('c', 48) + "\"") && !tj9.Contains("\"next\""),
            "BOARD9. team.members carries builds (joined with ' · ') and no next: " + tj9);
        var many = new ShareBoard();
        for (int i = 0; i < 40; i++) many.PutStation(new BoardStation { Key = $"station:WoodenWorkBench@{i},{-i}", Kind = "WoodenWorkBench", X = i % 10, Y = -(i / 10), SeenMs = 1 });
        for (int i = 0; i < 6; i++) many.PutStation(Fur(i, 5, "Claude", 1, coming: 1));
        var mineMany = new HashSet<string>(); foreach (var k in many.Stations.Keys) mineMany.Add(k);
        var t3 = AIShareBoard.FitTeamFacts(null, AIShareBoard.BaseRows(many, mineMany, new List<ShareBase> { AIShareBases.Core }, 0, 0, null, "Claude"), null, null, 900, 600);
        var t3Base = AIShareBoard.RenderBaseLines(t3);
        var t3Dropped = new List<string>(t3.Dropped);
        Program.Check(!t3Dropped.Contains("base.coords:WoodenWorkBench") && !t3Base.Exists(l => l.Contains("좌표는 places")) && t3.HasShownId("station:WoodenWorkBench@3,-3")
            && t3Base[0].Contains("station:Furnace@0,5") && t3Base[0].Contains("station:Furnace@5,5") && t3.HasShownId("station:Furnace@5,5"),
            "BOARD9. base rows are never budget-cut: all button and process station keys stay shown: " + t3Base[0]);
        // Base chests render one summary line with total free slots, item sum, and capped unseen tail; all chest keys stay in ShownIds
        var cb = new ShareBoard(); var cmine = new HashSet<string>();
        for (int i = 0; i < 30; i++)
        {
            var bc = new BoardChest { Key = $"chest:InventoryChest@{i % 10},{i / 10}", X = i % 10, Y = i / 10, SeenBy = "Claude", SeenMs = 5 };
            if (i < 15) { bc.Opened = true; bc.OpenedMs = 5; bc.Free = 3; bc.Slots = 18; bc.Items["Carrot"] = 4; bc.Items["Wood"] = 20 + i; }
            cb.PutChest(bc); cmine.Add(bc.Key);
        }
        var tc = AIShareBoard.FitTeamFacts(null, AIShareBoard.BaseRows(cb, cmine, new List<ShareBase> { AIShareBases.Core }, 0, 0, ms => "1분 전", "Claude", 10), null, null, 900, 600);
        string cl = string.Join(" | ", AIShareBoard.RenderBaseLines(tc));
        bool allShown = true;
        foreach (var k in cmine) if (!tc.HasShownId(k)) allShown = false;
        Program.Check(tc.Dropped.Count == 0 && allShown && cl.Contains("· 남은 칸 45: 본 기지 상자 합(상자 15개)") && cl.Contains("안을 모르는 상자 15개(") && cl.Contains("외 12개") && cl.Contains("Carrot 60") && !cl.Contains("chest:InventoryChest@"),
            "BOARD15. 30 base chests render one summary line with total free slots, base sum, and unseen tail without per-chest identifiers in text while keeping all keys in ShownIds: " + cl.Substring(0, Math.Min(200, cl.Length)));
        // 검수 impl-1 A2: the station words of StateText — output stopped, timer not seen, seen now / out of view and when
        var sv = new SmeltView { Key = "station:Furnace@3,0", Station = "Furnace", InputItem = "CopperOre", InputN = 10, OutputItem = "TinBar", OutputN = 2, Visible = true, SeenUnix = 1000 };
        var sr = new SmeltRecipe("CopperBar", "CopperOre", 5, 4f);
        string why = AISmeltRules.OutputBlockedWhy(sv, sr);
        var blk = new BoardStation { Key = sv.Key, Kind = "Furnace", Process = true, StateKnown = true, InputItem = "CopperOre", InputN = 10, OutputItem = "TinBar", OutputN = 2, Coming = 2, Blocked = why != null, BlockedWhy = why ?? "", Visible = true, SeenBy = "Claude", SeenMs = 1000_000 };
        string w1 = AIShareBoard.StationState(blk, 1000_500, ms => "0초 전", "Claude");
        blk.SeenBy = "Gemini"; string w2 = AIShareBoard.StationState(blk, 1000_500, ms => "0초 전", "Claude");
        string w3 = AIShareBoard.StationState(blk, 1200_000, ms => "3분 전", "Claude");
        var th = new BoardStation { Key = "k", Kind = "Furnace", Process = true, StateKnown = true, InputItem = "CopperOre", InputN = 10, Coming = 2, TimerHidden = true, Visible = true, SeenMs = 5 };
        Program.Check(AISmeltRules.StateText(sv, sr, null, 1000).Contains("출력이 막혀 멈춤 — 출력을 꺼내면 이어짐(" + why + ")") && w1 == "출력이 막혀 멈춤 — 출력을 꺼내면 이어짐(출력 칸의 TinBar 때문에 CopperBar이(가) 나올 자리 없음)(입력 CopperOre 10, 출력 TinBar 2)"
            && w2.EndsWith(", Gemini가 지금 봄") && w3.EndsWith(", 화면 밖 — 3분 전 관측 기준 추정") && AIShareBoard.StationState(th, 6, null, "") == "재료는 있으나 가공 타이머가 보이지 않음(멈췄을 수 있음)(입력 CopperOre 10)",
            "BOARD16 (A2). team.base says what smelt_stations said: the output stops it (not processing), the timer not seen, seen now by whom / out of view since when: " + w1 + " | " + w3);

        // members.now and the idle work hook
        Program.Check(AIShareBoard.NowText(1, 4, "smelt take CopperBar 6", "기지 안 기다림") == "2/4 smelt take CopperBar 6" && AIShareBoard.NowText(-1, 0, "", "기지 밖 CopperOre 캐는 중") == "대기 작업: 기지 밖 CopperOre 캐는 중" && AIShareBoard.NowText(-1, 0, "", "") == "",
            "BOARD10. members.now: the plan step, else the idle work's state (§11), else nothing");
        // shared text and the team JSON
        var c = new ShareCount { StockNow = 8, Coming = 8, UsableNow = 0, UsableWithComing = 2, MyBacked = 0 };
        string sh = AIShareBoard.SharedText("CopperBar", c, "chest:-2,1 6·Furnace@2,1 2", "Claude가 넣은 것 4, Gemini 6(먼저)", 4);
        string shErr = AIShareBoard.SharedText("CopperBar", c, "chest:-2,1 6·Furnace@2,1 2", "Claude가 넣은 것 4", 4, 0, shareError: true);
        Program.Check(sh == "CopperBar — 지금 8(chest:-2,1 6·Furnace@2,1 2), 나올 것 8 | 남의 몫: Claude가 넣은 것 4, Gemini 6(먼저) | 내가 쓸 수 있는 수 지금 0·다 나오면 2 | 내 몫 4"
            && shErr.Contains("내가 쓸 수 있는 수 확정 못 함(몫 계산 오류)") && !shErr.Contains("지금 0·다 나오면"),
            "BOARD11. a shared line (and shareError omits fake 0 usable): " + sh);
        string json = AIShareBoard.RenderTeamJson(new TeamFacts(
            members: new[] { new BoardMember { Name = "Gemini", Goal = "구리 투구", Now = "2/4", Where = "기지 3칸" } },
            headLines: new[] { new TeamChestHeadFact { Fill = new ChestFill { Chests = 1, Slots = 18, Free = 18, Empty = 1 }, HostEvent = true } },
            mineOwed: new[] { new TeamOwedFact { Item = "Cop\"perBar", Count = 3, ForMember = "Claude" } }), s => s.Replace("\"", "\\\""));
        Program.Check(json == "\"team\":{\"members\":[{\"name\":\"Gemini\",\"goal\":\"구리 투구\",\"now\":\"2/4\",\"where\":\"기지 3칸\"}],\"base\":[\"본 기지 상자 1개: 18칸 중 0칸 참(0%) · 빈칸 18 · 통째로 빈 상자 1개 · 호스트 요청 변경 있음\"],\"shared\":[],\"mine_owed\":\"가방에 남의 몫 Cop\\\"perBar 3(Claude) — 기지 공용 상자에 맡길 것\"}" && ExpJson.Parse("{" + json + "}") != null,
            "BOARD12. the team JSON (empty parts left out of a member): " + json);
        var tb = new ShareBoard();
        tb.PutMember(new BoardMember { Name = "Grok", Index = 3, Goal = "g", Now = "" }); tb.PutMember(new BoardMember { Name = "Claude", Index = 0, Goal = "g" }); tb.PutMember(new BoardMember { Name = "Gemini", Index = 2, Goal = "g" });
        tb.PutStation(Fur(2, 1, "Gemini", 1)); tb.PutStation(new BoardStation { Key = "station:CookingPot@1,1", Kind = "CookingPot", X = 1, Y = 1, Pot = true, Cooking = true, SeenMs = 1 });
        var team = AIShareBoard.BuildTeam(tb, "Claude", new HashSet<string>(), 0, 0, new List<TeamSharedRow>(), null, null);
        string tj = AIShareBoard.RenderTeamJson(team, s => s);
        Program.Check(team.Members.Count == 2 && team.Members[0].Name == "Gemini" && team.Members[1].Name == "Grok" && tj.Contains("{\"name\":\"Grok\",\"goal\":\"g\",\"where\":\"\"}"),
            "BOARD13. team.members: the other members by index, not me; an empty now is left out: " + tj);
        Program.Check(team.ShownIds.Count == 0 && team.ShownByKind.TryGetValue("Furnace", out var sk) && sk.Count == 1 && sk[0] == "station:Furnace@2,1" && !team.ShownByKind.ContainsKey("CookingPot") && !string.Join("|", AIShareBoard.RenderBaseLines(team)).Contains("CookingPot"),
            "BOARD13. the place check's snapshot has every station key team.base showed (also without identifier); pots are not in team.base yet (9절 #7, places keeps them)");
        Program.Check(!AIShareBoard.HasTeam(AIShareBoard.BuildTeam(new ShareBoard(), "Claude", null, 0, 0, null, null, null)) && AIShareBoard.HasTeam(team),
            "BOARD13. nothing to say (no member, no base row, nothing shared or owed): no team field — the report is as before");
        Program.Check(AIShareBoard.SmeltLoadOnly("station:Furnace@2,1", "CopperBar", 17) == "station:Furnace@2,1: 내가 넣은 기록 CopperBar 17개분"
            && AIShareBoard.StationKey("Furnace", -1, -3) == "station:Furnace@-1,-3" && AIShareBoard.ChestKey("InventoryChest", -2, 1) == "chest:InventoryChest@-2,1",
            "BOARD13. smelt_stations keeps only the put record of a station team.base carried; the keys are the places identifiers");
        var r0 = ExpJson.Parse("{\"a\":\"x\\\"y\\n\",\"b\":[1,2.5,true,null],\"c\":{\"d\":\"한글\"}}");
        Program.Check(ShareR0Tool.Json(r0) == "{\"a\":\"x\\\"y\\n\",\"b\":[1,2.5,true,null],\"c\":{\"d\":\"한글\"}}", "BOARD14. the R0 tool writes JSON as JSON.stringify does (both forms go through it): " + ShareR0Tool.Json(r0));

        // Shared ore-gone tracking, immune flag, duplicate-key version stability, and Clear reset.
        var ob = new ShareBoard();
        int v0 = ob.OreGoneVersion;
        ob.MarkOreGone("ore:TinOre@159,47", 5000, immune: false);
        int v1 = ob.OreGoneVersion;
        Program.Check(ob.HasOreGone && v1 == v0 + 1 && !ob.IsOreImmuneGone("ore:TinOre@159,47")
            && ob.IsGoneAfter("ore:TinOre@159,47", 4000) && ob.IsGoneAfter("ore:TinOre@159,47", 5000) && !ob.IsGoneAfter("ore:TinOre@159,47", 6000),
            $"BOARD-ORE1. MarkOreGone marks gone, bumps version once, and respects timestamp boundary (v={v0}->{v1})");

        ob.MarkOreGone("ore:TinOre@159,47", 6000, immune: true);
        int v2 = ob.OreGoneVersion;
        Program.Check(v2 == v1 && ob.IsOreImmuneGone("ore:TinOre@159,47") && ob.Gone["ore:TinOre@159,47"] == 6000,
            $"BOARD-ORE2. repeating same ore key keeps OreGoneVersion unchanged while updating timestamp and immune flag (v={v1}->{v2})");

        ob.MarkGone("station:Furnace@1,1", 5000);
        int v3 = ob.OreGoneVersion;
        ob.Clear();
        int v4 = ob.OreGoneVersion;
        Program.Check(v3 == v2 && !ob.HasOreGone && ob.ImmuneOres.Count == 0 && v4 == v3 + 1,
            $"BOARD-ORE3. non-ore MarkGone leaves OreGoneVersion unchanged and Clear resets ore-gone state (v={v2}->{v3}->{v4})");

        ob.MarkOreGone("ore:IronOre@10,20", 1000, immune: true);
        int vi1 = ob.OreGoneVersion;
        ob.MarkOreGone("ore:IronOre@10,20", 2000, immune: true);
        int vi2 = ob.OreGoneVersion;
        ob.MarkOreGone("ore:IronOre@10,20", 3000, immune: false);
        int vi3 = ob.OreGoneVersion;
        bool cleared = ob.ClearOreGone("ore:IronOre@10,20");
        bool afterClearHas = ob.HasOreGone;
        ob.MarkOreGone("ore:IronOre@10,20", 4000, immune: false);
        int vi4 = ob.OreGoneVersion;
        Program.Check(vi2 == vi1 && vi3 == vi1 + 1 && !ob.IsOreImmuneGone("ore:IronOre@10,20")
            && cleared && !afterClearHas && ob.HasOreGone && vi4 == vi3 + 1,
            $"BOARD-ORE4. immune repeat keeps version, immune->gone bumps version, and ClearOreGone allows re-loss propagation (v={vi1}->{vi2}->{vi3}->{vi4}, cleared={cleared}, hasAfterClear={afterClearHas})");

        // E18-2: FormatMemberWhere & BuildTeam append viewer distance when HasPos=true and keep byte parity when HasPos=false.
        string wOut = AIShareBoard.FormatMemberWhere("기지 밖 23칸", true, 23f, 0f, -1f, 0f);
        string wBase = AIShareBoard.FormatMemberWhere("기지 5칸", true, 5f, 0f, -3f, 0f);
        string wOutpost = AIShareBoard.FormatMemberWhere("전초기지 tile:100,0 4칸", true, 102f, 0f, 0f, 0f);
        string wNoPos = AIShareBoard.FormatMemberWhere("기지 3칸", false, 10f, 0f, 0f, 0f);
        string wNan = AIShareBoard.FormatMemberWhere("기지 3칸", true, 10f, 0f, float.NaN, 0f);
        string wEmpty = AIShareBoard.FormatMemberWhere("", true, 10f, 0f, 0f, 0f);
        var wb = new ShareBoard();
        wb.PutMember(new BoardMember { Name = "ChatGPT", Index = 1, Goal = "g", Where = "기지 밖 23칸", X = 23f, Y = 0f, HasPos = true });
        wb.PutMember(new BoardMember { Name = "Gemini", Index = 2, Goal = "g", Where = "기지 3칸" });
        var wTeam = AIShareBoard.BuildTeam(wb, "Claude", new HashSet<string>(),
            new[] { new ShareBase("base", true, 0, 0) }, -20f, 0f, new List<TeamSharedRow>(), null, null);
        Program.Check(wOut == "기지 밖 23칸(나와 24칸)" && wBase == "기지 5칸(나와 8칸)"
            && wOutpost == "전초기지 tile:100,0 4칸(나와 102칸)" && wNoPos == "기지 3칸" && wNan == "기지 3칸" && wEmpty == ""
            && wTeam.Members.Count == 2 && wTeam.Members[0].Where == "기지 밖 23칸(나와 43칸)" && wTeam.Members[1].Where == "기지 3칸",
            $"BOARD-WHERE1. FormatMemberWhere & BuildTeam viewer distance: out={wOut} base={wBase} outpost={wOutpost} m0={wTeam.Members[0].Where} m1={wTeam.Members[1].Where}");
    }
}
