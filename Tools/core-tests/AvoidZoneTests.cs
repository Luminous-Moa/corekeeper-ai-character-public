// AV: the upper LLM's avoid zones (실기 D7, 2026-11-09 user decision; Core/AIAvoidZones, AIPlanProtocol "avoid").
// Kept until changed (no expiry), [] clears, reported with set_ago_s and why; on disk per character and world. Field rule:
// a move / goal option into a zone goes while another way remains, else it stays with the zone's why. Combat untouched.
using System;
using System.Collections.Generic;

public static class AvoidZoneTests
{
    static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    static AvoidRow Row(string kind, int x, int y, bool progress = false, string label = "")
        => new AvoidRow { kind = kind, label = label, hasTile = true, x = x, y = y, progress = progress };

    public static void Run()
    {
        // parser: the whole list; bad entries kept for the planner to name; missing = null (unchanged), [] = clear
        var a = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"avoid\":[{\"at\":\"tile:54,5\",\"r\":6,\"why\":\"브루트에게 두 번 쓰러짐\"},{\"at\":\"tile:1,1\",\"r\":0},{\"at\":\"tile:2,2\"},7]}}").Answer;
        Program.Check(a.Avoid != null && a.Avoid.Count == 4 && a.Avoid[0].At == "tile:54,5" && a.Avoid[0].R == 6 && a.Avoid[0].Why == "브루트에게 두 번 쓰러짐"
            && a.Avoid[1].R == -2 && a.Avoid[2].R == -1 && a.Avoid[2].Why == "" && a.Avoid[3].At == null && a.Avoid[3].R == -2, "parse: avoid entries (bad r -2, missing r -1, non-object kept empty)");
        Program.Check(AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\"}}").Answer.Avoid == null, "parse: no avoid field = null (unchanged)");
        var c = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"avoid\":[]}}").Answer;
        Program.Check(c.Avoid != null && c.Avoid.Count == 0, "parse: avoid [] = clear");
        Program.Check(AIPlanProtocol.Read("{\"answer\":{\"decision\":\"keep\",\"avoid\":{\"at\":\"tile:1,1\",\"r\":2}}}").Answer.Avoid == null, "parse: avoid that is not an array = null");

        // validation: places with a tile (and core), positive r, the first of a place given twice
        var ok = AIAvoidList.Valid(new List<AvoidInput>
        {
            new AvoidInput { At = "tile:54,5", R = 6, Why = "브루트" },
            new AvoidInput { At = " ore:CopperOre@56,10 ", R = 4 },
            new AvoidInput { At = "core", R = 3 },
            new AvoidInput { At = "base", R = 3 },
            new AvoidInput { At = "rect:1,1,2,2", R = 3 },
            new AvoidInput { At = "tile:x,1", R = 3 },
            new AvoidInput { At = "tile:9,9", R = -2 },
            new AvoidInput { At = "tile:54,5", R = 2 },
            null,
        }, out var drops);
        string dropped = AIAvoidList.DropText(drops);
        Program.Check(ok.Count == 3 && ok[0].At == "tile:54,5" && ok[0].X == 54 && ok[0].Y == 5 && ok[0].R == 6 && ok[0].Why == "브루트"
            && ok[1].At == "ore:CopperOre@56,10" && ok[1].X == 56 && ok[1].Y == 10 && ok[2].At == "core" && ok[2].X == 0 && ok[2].Y == 0,
            "valid: tile / ore / core kept with their tile, normalised");
        Program.Check(dropped.Contains("base(") && dropped.Contains("rect:1,1,2,2(") && dropped.Contains("tile:x,1(") && dropped.Contains("tile:9,9(r은 양의 정수)")
            && dropped.Contains("tile:54,5(중복)") && dropped.Contains("?(at 없음)"), "valid: base, a shape, a bad form, bad r, a duplicate and a null entry named: " + dropped);
        Program.Check(drops.Count == 6 && drops[0].Kind == AvoidDropKind.NoTile && drops[0].At == "base" && drops[1].Kind == AvoidDropKind.NoTile
            && drops[2].Kind == AvoidDropKind.Place && drops[2].PlaceError.Kind == PlaceErrorKind.NotXY && drops[2].At == "tile:x,1"
            && drops[3].Kind == AvoidDropKind.BadRadius && drops[3].R == -2 && drops[4].Kind == AvoidDropKind.Duplicate && drops[5].Kind == AvoidDropKind.NoAt
            && dropped == "base(칸이 있는 장소가 아님: tile:x,y·ore:/station:/chest:/pot:<ID>@x,y·water:x,y·core), rect:1,1,2,2(칸이 있는 장소가 아님: tile:x,y·ore:/station:/chest:/pot:<ID>@x,y·water:x,y·core), tile:x,1('tile:x,1' — tile:x,y 꼴이 아님), tile:9,9(r은 양의 정수), tile:54,5(중복), ?(at 없음)",
            "valid: the entries left out are values in the answer's order (place as written, why, r, the place error); their words as before");

        // replace: the whole list; the same zone keeps its set time; [] clears; no expiry with time
        var list = new AIAvoidList();
        string ch = list.Replace(new List<AvoidZone> { new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 6, Why = "브루트" } }, 1000);
        Program.Check(list.Count == 1 && list.Zones[0].SetUnix == 1000 && ch == "없음 -> tile:54,5 r6 (브루트)", "replace: set at 1000: " + ch);
        ch = list.Replace(new List<AvoidZone> { new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 6, Why = "브루트" }, new AvoidZone { At = "tile:1,1", X = 1, Y = 1, R = 2, Why = "" } }, 5000);
        Program.Check(list.Count == 2 && list.Zones[0].SetUnix == 1000 && list.Zones[1].SetUnix == 5000, "replace: a zone sent again unchanged keeps its first set time");
        string json = list.ReportJson(1000 + 86400 * 30, Esc);
        Program.Check(json == "[{\"at\":\"tile:54,5\",\"r\":6,\"why\":\"브루트\",\"set_ago_s\":2592000},{\"at\":\"tile:1,1\",\"r\":2,\"why\":\"\",\"set_ago_s\":2588000}]",
            "report: every zone with set_ago_s and why, still there 30 days later (no expiry): " + json);
        list.Replace(new List<AvoidZone> { new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 8, Why = "브루트" } }, 6000);
        Program.Check(list.Count == 1 && list.Zones[0].SetUnix == 6000 && list.Zones[0].R == 8, "replace: a changed radius is a new decision (new set time)");
        ch = list.Replace(new List<AvoidZone>(), 7000);
        Program.Check(list.Count == 0 && list.ReportJson(7000, Esc) == "[]" && ch.EndsWith("-> 없음"), "replace: [] clears; the report says []");

        // disk: round trip; broken / other-version files are not used
        var zones = new List<AvoidZone> { new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 6, Why = "브루트 \"둘\"", SetUnix = 1762650000 }, new AvoidZone { At = "core", R = 3, SetUnix = 5 } };
        string file = AvoidStore.Write(zones);
        Program.Check(AvoidStore.TryRead(file, out var back) && back.Count == 2 && back[0].At == "tile:54,5" && back[0].X == 54 && back[0].R == 6 && back[0].Why == "브루트 \"둘\"" && back[0].SetUnix == 1762650000
            && back[1].At == "core" && back[1].SetUnix == 5, "store: round trip (why escaped, set time kept): " + file);
        Program.Check(AvoidStore.TryRead("{\"version\":1,\"zones\":[]}", out var none) && none.Count == 0
            && !AvoidStore.TryRead("", out _) && !AvoidStore.TryRead("{\"version\":2,\"zones\":[]}", out _)
            && !AvoidStore.TryRead("{\"version\":1,\"zones\":[{\"at\":\"tile:1,1\",\"r\":0}]}", out var bad0) && bad0.Count == 0
            && !AvoidStore.TryRead("{\"version\":1,\"zones\":[{\"at\":\"tile:1,1\",\"r\":2}", out _), "store: empty list; empty, other-version, bad-r and torn files are not used");

        var z = new List<AvoidZone> { new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 6, Why = "브루트에게 두 번 쓰러짐" } };

        // field rule 1: the remembered ore inside the zone goes when a goal ore outside remains (1차-4: (56,10) next to (54,5))
        var rows = new List<AvoidRow>
        {
            Row("dig", 56, 10, true, "기억한 광석 CopperOre"),
            Row("dig", 20, 20, true, "기억한 광석 CopperOre"),
            Row("explore", 58, 5),
            Row("attack", 55, 5),                 // combat: never judged
            Row("retreat", 55, 6),
            Row("dig", 55, 5, false, "적 MushroomBrute"),   // the walk to an enemy is combat
            Row("eat", 55, 5), Row("continue", 55, 5), Row("wait", 55, 5),
        };
        string log = AIAvoidRules.Apply(rows, z, 20f, 20f, false);
        Program.Check(rows[0].removed && !rows[1].removed && rows[2].removed && rows[1].note == "", "rule: ore and explore inside the zone go while a goal ore outside remains: " + log);
        bool combatKept = true; for (int i = 3; i < rows.Count; i++) combatKept &= !rows[i].removed && rows[i].note == "";
        Program.Check(combatKept, "rule: attack, retreat, the walk to an enemy, eat, continue and wait are not judged");

        // field rule 2: explicit dest step — the zone holds the only goal option (inside the zone) -> stays with the fact; a non-goal walk inside still goes
        rows = new List<AvoidRow> { Row("dig", 56, 10, true, "기억한 광석 CopperOre"), Row("explore", 30, 30), Row("dig", 57, 6, false, "기억한 상자 Chest") };
        AIAvoidRules.Apply(rows, z, 30f, 30f, true);
        Program.Check(!rows[0].removed && rows[0].note == " (상위가 피하라고 한 곳: 브루트에게 두 번 쓰러짐 — tile:54,5 반경 6칸 안)" && !rows[1].removed && rows[2].removed,
            "rule: the only goal option inside zone stays with '상위가 피하라고 한 곳: why'; the non-goal chest walk inside goes: " + rows[0].note);

        // field rule 3: non-dest options inside zone are dropped even with no outside alternative; combat untouched
        rows = new List<AvoidRow> { Row("explore", 55, 7), Row("dig", 54, 9, false, "기억한 제작대 Furnace"), Row("attack", 0, 0) };
        AIAvoidRules.Apply(rows, z, 30f, 30f, false);
        Program.Check(rows[0].removed && rows[1].removed && !rows[2].removed,
            "rule: non-dest move options inside zone are dropped even with no outside option; combat untouched");

        // the edge of the radius (Euclidean, inclusive) and no zones
        rows = new List<AvoidRow> { Row("mine", 60, 5), Row("mine", 61, 5), Row("grave", 54, 11, true) };
        AIAvoidRules.Apply(rows, z, 65f, 5f, true);
        Program.Check(rows[0].removed && !rows[1].removed && rows[2].note != "" && !rows[2].removed, "rule: radius 6 holds (60,5), not (61,5); the own grave inside stays as the only goal option");
        // the grave being headed to stays on a follow step too; another grave and an ore in the zone still go
        rows = new List<AvoidRow> { Row("grave", 54, 8), Row("grave", 52, 3), Row("dig", 55, 6, false, "기억한 광석 CopperOre"), Row("explore", 30, 30) };
        rows[0].headedGrave = true;
        AIAvoidRules.Apply(rows, z, 53f, 9f, false);
        Program.Check(!rows[0].removed && rows[0].note != "" && rows[1].removed && rows[2].removed, "rule: following inside the zone keeps only the grave being headed to");
        rows = new List<AvoidRow> { Row("dig", 56, 10, true) };
        Program.Check(AIAvoidRules.Apply(rows, new List<AvoidZone>(), 0f, 0f, false) == "" && !rows[0].removed && rows[0].note == "", "rule: no zones -> nothing changes");
        AfterFilter(z);
        NewRules();
    }

    // 검수 작은 것 5: "another way outside" counts only the options the goal filter keeps (the avoid rule runs after it):
    // an unrelated dirt-wall group outside the zone that the goal refinement leaves out does not drop the goal ore inside
    static void AfterFilter(List<AvoidZone> z)
    {
        var g = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" }; g.wanted.Add("CopperOre");
        var fl = new List<FieldChoice>
        {
            new FieldChoice { kind = "mine", key = "mine:55,6", visible = true, products = { "CopperOre" } },          // the goal ore, inside the zone
            new FieldChoice { kind = "gather_group", key = "gather:mine:30,30", visible = true, products = { "WallDirtBlock" } },   // unrelated, outside
        };
        var avoid = new List<AvoidRow> { Row("mine", 55, 6, true), Row("gather_group", 30, 30, true) };
        AIFieldChoices.Refine(fl, g);
        var rows = new List<AvoidRow>(); for (int i = 0; i < fl.Count; i++) if (!fl[i].removed) rows.Add(avoid[i]);
        AIAvoidRules.Apply(rows, z, 30f, 30f, true);
        Program.Check(rows.Count == 1 && rows[0].kind == "mine" && !rows[0].removed && rows[0].note != "",
            "rule (검수 작은 것 5): the goal filter left out the only option outside, so the goal ore inside the zone stays with the fact");
        var before = new List<AvoidRow> { Row("mine", 55, 6, true), Row("gather_group", 30, 30, true) };
        AIAvoidRules.Apply(before, z, 30f, 30f, true);
        Program.Check(before[0].removed, "rule (검수 작은 것 5): judged before the goal filter, the unrelated group outside would have dropped it");
        var filter = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.Loop.Build.cs"), "FilterCandidateChoices", "AIBrain");
        Program.Check(RoslynRules.OrderOk(filter, n => RoslynRules.CallSpan(n, "RefineForGoal"), n => RoslynRules.CallSpan(n, "InstantDoneHold"), n => RoslynRules.CallSpan(n, "AvoidZones")),
            "wiring (검수 작은 것 5): the avoid rule runs on the options left after the goal refinement and the instant-done hold");
    }

    static void NewRules()
    {
        // InBase rejection for main-base coordinates and core
        Func<int, int, bool> inBase = (x, y) => x * x + y * y <= 20 * 20;
        var okBase = AIAvoidList.Valid(new List<AvoidInput>
        {
            new AvoidInput { At = "core", R = 6, Why = "기지" },
            new AvoidInput { At = "tile:-2,0", R = 8, Why = "코어" },
            new AvoidInput { At = "tile:54,5", R = 6, Why = "유적" },
        }, out var baseDrops, inBase);
        string baseDropText = AIAvoidList.DropText(baseDrops);
        Program.Check(okBase.Count == 1 && okBase[0].At == "tile:54,5"
            && baseDrops.Count == 2 && baseDrops[0].Kind == AvoidDropKind.InBase && baseDrops[1].Kind == AvoidDropKind.InBase
            && baseDropText.Contains("core(본 기지 안쪽은 피할 곳으로 지정할 수 없음)")
            && baseDropText.Contains("tile:-2,0(본 기지 안쪽은 피할 곳으로 지정할 수 없음)"),
            "in-base reject: main-base coords and core dropped with InBase: " + baseDropText);

        // Replace preserves SetUnix when only Why changes, refreshes when R changes
        var list = new AIAvoidList();
        list.Replace(new List<AvoidZone> { new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 6, Why = "첫 이유" } }, 1000);
        list.Replace(new List<AvoidZone> { new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 6, Why = "바뀐 이유" } }, 2000);
        Program.Check(list.Count == 1 && list.Zones[0].SetUnix == 1000 && list.Zones[0].Why == "바뀐 이유",
            "replace: changing only why preserves original SetUnix");
        list.Replace(new List<AvoidZone> { new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 9, Why = "바뀐 이유" } }, 2500);
        Program.Check(list.Count == 1 && list.Zones[0].SetUnix == 2500 && list.Zones[0].R == 9,
            "replace: changing radius refreshes SetUnix");

        // PruneExpired (30 min = 1800s) and PruneWhere (legacy main-base cleanup)
        var plist = new AIAvoidList();
        plist.Load(new[]
        {
            new AvoidZone { At = "tile:54,5", X = 54, Y = 5, R = 6, Why = "old", SetUnix = 1000 },
            new AvoidZone { At = "tile:80,5", X = 80, Y = 5, R = 6, Why = "fresh", SetUnix = 2000 },
            new AvoidZone { At = "tile:-2,0", X = -2, Y = 0, R = 6, Why = "base", SetUnix = 2500 },
        });
        var expBefore = plist.PruneExpired(1000 + AIAvoidList.ExpireSeconds - 1);
        var expAt = plist.PruneExpired(1000 + AIAvoidList.ExpireSeconds);
        var prunedBase = plist.PruneWhere(z => inBase(z.X, z.Y));
        Program.Check(AIAvoidList.ExpireSeconds == 1800L && expBefore.Count == 0
            && expAt.Count == 1 && expAt[0].At == "tile:54,5"
            && prunedBase.Count == 1 && prunedBase[0].At == "tile:-2,0"
            && plist.Count == 1 && plist.Zones[0].At == "tile:80,5",
            "prune: 1800s expiry and legacy main-base PruneWhere");

        // R-2: SetUnix == 0 legacy entries expire on PruneExpired and get refreshed on Replace
        var zeroList = new AIAvoidList();
        zeroList.Load(new[] { new AvoidZone { At = "tile:40,0", X = 40, Y = 0, R = 5, Why = "legacy", SetUnix = 0 } });
        zeroList.Replace(new List<AvoidZone> { new AvoidZone { At = "tile:40,0", X = 40, Y = 0, R = 5, Why = "legacy" } }, 5000);
        var zeroPrune = new AIAvoidList();
        zeroPrune.Load(new[] { new AvoidZone { At = "tile:40,0", X = 40, Y = 0, R = 5, Why = "legacy", SetUnix = 0 } });
        var expZero = zeroPrune.PruneExpired(5000);
        Program.Check(zeroList.Zones[0].SetUnix == 5000 && expZero.Count == 1 && zeroPrune.Count == 0,
            "R-2: SetUnix == 0 refreshes on Replace and expires on PruneExpired");

        // AIWayRules.AvoidTilePenalty (MAF-S1): outside 0, inside 200, escaping outward from inside 0, moving deeper from inside 200
        var zlist = new List<AvoidZone> { new AvoidZone { At = "tile:50,0", X = 50, Y = 0, R = 6, Why = "유적" } };
        int pOut = AIWayRules.AvoidTilePenalty(50, 0, 6, 60, 0, 30f, 0f);
        int pIn = AIWayRules.AvoidTilePenalty(50, 0, 6, 50, 3, 30f, 0f);
        int pEscOut = AIWayRules.AvoidTilePenalty(50, 0, 6, 55, 0, 52f, 0f);
        int pEscIn = AIWayRules.AvoidTilePenalty(50, 0, 6, 51, 0, 52f, 0f);
        Program.Check(pOut == 0 && pIn == AIAvoidRules.AvoidDetourCost && pEscOut == 0 && pEscIn == AIAvoidRules.AvoidDetourCost,
            $"AvoidTilePenalty: out={pOut} in={pIn} escOut={pEscOut} escIn={pEscIn}");

        // CrossedZone + Apply with mePos: general margin (+3), polyline crossing vs detour, escape, and hard drop for non-dest
        var detourRoute = new List<(int x, int y)> { (35, 0), (40, 12), (50, 12), (60, 12), (70, 0) };
        Program.Check(AIAvoidRules.CrossedZone(zlist, 30f, 0f, 70, 0, AIAvoidRules.GeneralMarginTiles) != null
            && AIAvoidRules.CrossedZone(zlist, 30f, 0f, 70, 0, AIAvoidRules.GeneralMarginTiles, detourRoute) == null
            && AIAvoidRules.CrossedZone(zlist, 65f, 0f, 58, 0, AIAvoidRules.GeneralMarginTiles) != null
            && AIAvoidRules.CrossedZone(zlist, 65f, 0f, 58, 0, 0) == null
            && AIAvoidRules.CrossedZone(zlist, 65f, 0f, 60, 0, AIAvoidRules.GeneralMarginTiles) == null,
            "CrossedZone: straight crossing blocked, detour polyline allowed, +3 margin blocks dist 8 for general but not dest");

        // Escape when already inside zone (including MAF-3 ① straight line through center from edge blocked)
        var escRoute = new List<(int x, int y)> { (53, 0), (56, 0), (62, 0) };
        var dipRoute = new List<(int x, int y)> { (51, 0), (56, 0), (62, 0) };
        Program.Check(AIAvoidRules.CrossedZone(zlist, 52.5f, 0f, 62, 0, AIAvoidRules.GeneralMarginTiles, escRoute) == null
            && AIAvoidRules.CrossedZone(zlist, 52.5f, 0f, 62, 0, AIAvoidRules.GeneralMarginTiles, dipRoute) != null
            && AIAvoidRules.CrossedZone(zlist, 52.5f, 0f, 51, 0, AIAvoidRules.GeneralMarginTiles) != null
            && AIAvoidRules.CrossedZone(zlist, 42f, 0f, 62, 0, AIAvoidRules.GeneralMarginTiles) != null
            && AIAvoidRules.CrossedZone(zlist, 42f, 0f, 35, 0, AIAvoidRules.GeneralMarginTiles) == null,
            "CrossedZone escape (MAF-3 ①): strictly outward allowed; dipping deeper, moving inward, or straight crossing through center from inside blocked");

        // Non-dest Apply drops all crossed rows even when no outside alternative exists
        var nonDestRows = new List<AvoidRow> { Row("explore", 70, 0), Row("mine", 58, 0, true), Row("attack", 50, 0) };
        AIAvoidRules.Apply(nonDestRows, zlist, 30f, 0f, false);
        Program.Check(nonDestRows[0].removed && nonDestRows[1].removed && !nonDestRows[2].removed,
            "Apply (non-dest): all crossed/margin options dropped even with zero outside options; combat untouched");

        // Explicit dest Apply (MAF-3 ②): keeps destination progress ONLY when tile itself is inside zone, NOT when tile is outside and route crosses
        var destRows = new List<AvoidRow> { Row("dig", 51, 0, true), Row("explore", 70, 0, false) };
        AIAvoidRules.Apply(destRows, zlist, 30f, 0f, true);
        var destCrossOutside = new List<AvoidRow> { Row("dig", 70, 0, true) };
        AIAvoidRules.Apply(destCrossOutside, zlist, 30f, 0f, true);
        Program.Check(!destRows[0].removed && destRows[0].note.Contains("상위가 피하라고 한 곳") && destRows[1].removed
            && destCrossOutside[0].removed,
            "Apply (dest, MAF-3 ②): destination inside zone stays with note when no outside progress exists; outside destination crossing zone is removed");

        // MAF-3 ③: MoveBlindRules.AvoidZoneBlocked and BuildQueue enforce avoid zones even when me is inside effR
        var blindZones = new List<(float x, float y, float r)> { (50f, 0f, 9f) };
        var blindEnds = new List<(int x, int y, int novelty, int cost)>
        {
            (48, 0, 20, 4),   // deeper inside (dEnd=2 <= dMe=8) -> blocked
            (62, 0, 25, 4),   // far side straight through center (SegDist=0 < 7) -> blocked
            (38, 0, 15, 4),   // strictly outward (dEnd=12 > 8, SegDist=8) -> allowed
        };
        var bqIn = MoveBlindRules.BuildQueue(blindEnds, 42, 0, MoveRunParams.Default, null, false, 0f, 0f, -1f, 0, null, blindZones, 42f, 0f);
        int bqFirst = bqIn.Next(), bqSecond = bqIn.Next();
        Program.Check(MoveBlindRules.AvoidZoneBlocked(30f, 0f, 52, 0, blindZones)
            && !MoveBlindRules.AvoidZoneBlocked(30f, 0f, 70, 0, blindZones)
            && MoveBlindRules.AvoidZoneBlocked(42f, 0f, 48, 0, blindZones)
            && MoveBlindRules.AvoidZoneBlocked(42f, 0f, 62, 0, blindZones)
            && !MoveBlindRules.AvoidZoneBlocked(42f, 0f, 38, 0, blindZones)
            && bqFirst == 2 && bqSecond == -1,
            $"BlindDig avoid filter (MAF-3 ③): inside effR excludes inward & through-center ends, keeps outward escape (picked={bqFirst},{bqSecond})");

        // MAF-2: AITravelRules.KnownPathAvoiding detours around avoid zone on open grid, escapes outward from inside, and falls back when target is inside
        var grid = new Dictionary<AITravelRules.Cell, bool>();
        for (int gx = -2; gx <= 32; gx++)
            for (int gy = -12; gy <= 12; gy++)
                grid[new AITravelRules.Cell(gx, gy)] = true;
        var azArr = new[] { (15, 0, 5) };
        var detourPath = AITravelRules.KnownPathAvoiding(new AITravelRules.Cell(0, 0), new AITravelRules.Cell(30, 0), grid, null, 0f, null, azArr, out bool fbDetour);
        int insideDetour = 0;
        if (detourPath != null)
            foreach (var c in detourPath)
                if ((c.X - 15) * (c.X - 15) + c.Y * c.Y <= 25) insideDetour++;
        var escPath = AITravelRules.KnownPathAvoiding(new AITravelRules.Cell(15, 0), new AITravelRules.Cell(30, 0), grid, null, 0f, null, azArr, out bool fbEsc);
        var gravePath = AITravelRules.KnownPathAvoiding(new AITravelRules.Cell(0, 0), new AITravelRules.Cell(15, 0), grid, null, 0f, null, azArr, out bool fbGrave);
        Program.Check(detourPath != null && !fbDetour && insideDetour == 0 && detourPath[detourPath.Count - 1].Equals(new AITravelRules.Cell(30, 0))
            && escPath != null && !fbEsc && escPath[escPath.Count - 1].Equals(new AITravelRules.Cell(30, 0))
            && gravePath != null && fbGrave && gravePath[gravePath.Count - 1].Equals(new AITravelRules.Cell(15, 0)),
            $"KnownPathAvoiding (MAF-2): detour inside={insideDetour} fb={fbDetour}, escape len={escPath?.Count} fb={fbEsc}, target-inside len={gravePath?.Count} fb={fbGrave}");

        // Wiring checks (MAF-2, MAF-4, MAF-S1, R-1)
        var planner = RoslynRules.Parse("AIPlanner.cs");
        var batch = RoslynRules.Parse("AITunnel.Batch.cs");
        var blind = RoslynRules.Parse("AIBrain.BlindDig.cs");
        var build = RoslynRules.Parse("AIBrain.Loop.Build.cs");
        var walkStep = RoslynRules.Parse("AIWalkStep.cs");
        var decisions = RoslynRules.Parse("AIDecisions.cs");
        var avoidCore = RoslynRules.Parse("Core/AIAvoidZones.cs");
        var applyAvoid = RoslynRules.FindMethod(planner, "ApplyAvoid");
        var stepInner = RoslynRules.FindMethod(walkStep, "StepInner");
        Program.Check(RoslynRules.HasCall(planner, "PruneAvoid") && RoslynRules.HasIdentifier(planner, "AvoidInMainBase")
            && RoslynRules.HasCall(planner, "AIBase.BasesLoaded")
            && RoslynRules.OrderOk(applyAvoid, n => RoslynRules.CallSpan(n, "PruneAvoid"), n => RoslynRules.CallSpan(n, "Replace"))
            && RoslynRules.HasIdentifier(batch, "AvoidZonesFor") && RoslynRules.HasCall(batch, "AvoidPenalty")
            && RoslynRules.HasCall(blind, "AIPlanner.AvoidZonesNow") && RoslynRules.HasCall(blind, "AvoidZoneBlocked")
            && RoslynRules.HasCall(build, "AvoidCandidateRoute")
            && RoslynRules.OrderOk(stepInner, n => RoslynRules.CallSpan(n, "AITravel.KnownPathAvoiding"), n => RoslynRules.CallSpan(n, "AITravel.KnownPath"))
            && RoslynRules.HasMemberAccess(decisions, "AIWalkStep.AvoidZonesFor")
            && !RoslynRules.HasIdentifier(avoidCore, "TilePenalty")
            && !RoslynRules.HasIdentifier(avoidCore, "ZoneOf")
            && !RoslynRules.HasIdentifier(avoidCore, "hasMe"),
            "wiring (MAF-2/3/4/S1/R-1): AIPlanner BasesLoaded+PruneAvoid-before-Replace, AIWalkStep KnownPathAvoiding before KnownPath, BlindDig AvoidZoneBlocked, legacy TilePenalty/ZoneOf removed");
    }
}
