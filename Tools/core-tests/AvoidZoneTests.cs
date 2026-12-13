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
        string log = AIAvoidRules.Apply(rows, z);
        Program.Check(rows[0].removed && !rows[1].removed && rows[2].removed && rows[1].note == "", "rule: ore and explore inside the zone go while a goal ore outside remains: " + log);
        bool combatKept = true; for (int i = 3; i < rows.Count; i++) combatKept &= !rows[i].removed && rows[i].note == "";
        Program.Check(combatKept, "rule: attack, retreat, the walk to an enemy, eat, continue and wait are not judged");

        // field rule 2: the zone holds the only goal option -> it stays with the fact; a non-goal walk inside still goes
        rows = new List<AvoidRow> { Row("dig", 56, 10, true, "기억한 광석 CopperOre"), Row("explore", 30, 30), Row("dig", 57, 6, false, "기억한 상자 Chest") };
        AIAvoidRules.Apply(rows, z);
        Program.Check(!rows[0].removed && rows[0].note == " (상위가 피하라고 한 곳: 브루트에게 두 번 쓰러짐 — tile:54,5 반경 6칸 안)" && !rows[1].removed && rows[2].removed,
            "rule: the only goal option stays with '상위가 피하라고 한 곳: why'; the non-goal chest walk inside goes (explore outside remains): " + rows[0].note);

        // field rule 3: nowhere else to go at all -> every option inside stays with the fact (the work does not vanish)
        rows = new List<AvoidRow> { Row("explore", 55, 7), Row("dig", 54, 9, false, "기억한 제작대 Furnace"), Row("attack", 0, 0) };
        AIAvoidRules.Apply(rows, z);
        Program.Check(!rows[0].removed && !rows[1].removed && rows[0].note.Contains("상위가 피하라고 한 곳: 브루트에게 두 번 쓰러짐") && rows[1].note != "",
            "rule: no move option outside the zones -> the ones inside stay, each with the zone's why");

        // the edge of the radius (Euclidean, inclusive) and no zones
        rows = new List<AvoidRow> { Row("mine", 60, 5), Row("mine", 61, 5), Row("grave", 54, 11, true) };
        AIAvoidRules.Apply(rows, z);
        Program.Check(rows[0].removed && !rows[1].removed && rows[2].note != "" && !rows[2].removed, "rule: radius 6 holds (60,5), not (61,5); the own grave inside stays as the only goal option");
        rows = new List<AvoidRow> { Row("dig", 56, 10, true) };
        Program.Check(AIAvoidRules.Apply(rows, new List<AvoidZone>()) == "" && !rows[0].removed && rows[0].note == "", "rule: no zones -> nothing changes");
        AfterFilter(z);
    }

    // 검수 작은 것 5: "another way outside" counts only the options the goal filter keeps (the avoid rule runs after it):
    // an unrelated dirt-wall group outside the zone that the goal refinement leaves out does not drop the goal ore inside
    static void AfterFilter(List<AvoidZone> z)
    {
        var g = new FieldGoal { kind = GoalKind.Gather, item = "CopperOre" }; g.wanted.Add("CopperOre");
        var fl = new List<FieldChoice>
        {
            new FieldChoice { kind = "mine", key = "mine:55,6", desc = "mine CopperOre", visible = true, products = { "CopperOre" } },          // the goal ore, inside the zone
            new FieldChoice { kind = "gather_group", key = "gather:mine:30,30", desc = "dirt walls", visible = true, products = { "WallDirtBlock" } },   // unrelated, outside
        };
        var avoid = new List<AvoidRow> { Row("mine", 55, 6), Row("gather_group", 30, 30) };
        AIFieldChoices.Refine(fl, g);
        var rows = new List<AvoidRow>(); for (int i = 0; i < fl.Count; i++) if (!fl[i].removed) rows.Add(avoid[i]);
        AIAvoidRules.Apply(rows, z);
        Program.Check(rows.Count == 1 && rows[0].kind == "mine" && !rows[0].removed && rows[0].note != "",
            "rule (검수 작은 것 5): the goal filter left out the only option outside, so the goal ore inside the zone stays with the fact");
        var before = new List<AvoidRow> { Row("mine", 55, 6), Row("gather_group", 30, 30) };
        AIAvoidRules.Apply(before, z);
        Program.Check(before[0].removed, "rule (검수 작은 것 5): judged before the goal filter, the unrelated group outside would have dropped it");
        var filter = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.Loop.Build.cs"), "FilterCandidateChoices", "AIBrain");
        Program.Check(RoslynRules.OrderOk(filter, n => RoslynRules.CallSpan(n, "RefineForGoal"), n => RoslynRules.CallSpan(n, "InstantDoneHold"), n => RoslynRules.CallSpan(n, "AvoidZones")),
            "wiring (검수 작은 것 5): the avoid rule runs on the options left after the goal refinement and the instant-done hold");
    }
}
