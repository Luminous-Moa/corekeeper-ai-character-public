// GRW: 무덤 회수 착각 (2026-11-22 analysis, 사용자 결정 2026-11-23 ①②③⑤). The grave's items reach the bag a few seconds after
// it goes; the grave skill waits for them (AIGraveRules.PickupWaitOver), the step counts from the bag right before the hit
// and only what overlaps the down's lost items (Recovered / Missing / Done), the report says recovered / missing
// (AIDownLossRules.Json), and the PlayerGrave item is not listed storable / placeable (ReportListed).
using System.Collections.Generic;
using System.IO;

public static class GraveRecoverWaitTests
{
    static Dictionary<string, int> D(params (string k, int v)[] xs) { var d = new Dictionary<string, int>(); foreach (var x in xs) d[x.k] = x.v; return d; }
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        // the live case (2026-11-22 t=1300.7 / 1514.3): lost TinOre 11, WallSand 11, …; at the grave's going only a CopperOre
        // picked up on the way had come
        var lost = D(("TinOre", 11), ("WallSandBlock", 11), ("WallClayBlock", 10), ("WallDirtBlock", 6), ("WallMeadowBlock", 5), ("Fiber", 2));
        var beforeHit = D(("CopperOre", 0), ("Wood", 1), ("Fiber", 2));
        var early = D(("CopperOre", 1), ("Wood", 1), ("Fiber", 2));
        Program.Check(AIGraveRules.Recovered(lost, beforeHit, early).Count == 0 && !AIGraveRules.Done(true, true, lost, beforeHit, early, out _),
            "② a pickup that is no lost item is no recovery: not done while only CopperOre came");
        Program.Check(AIGraveRules.Done(true, true, beforeHit, early, out _), "the old overload (no lost items) still counts every gain");

        var all = D(("CopperOre", 1), ("Wood", 1), ("Fiber", 4), ("TinOre", 11), ("WallSandBlock", 11), ("WallClayBlock", 10), ("WallDirtBlock", 8), ("WallMeadowBlock", 5), (AIGraveRules.GraveItem, 1));
        var rec = AIGraveRules.Recovered(lost, beforeHit, all);
        Program.Check(rec.Count == 6 && rec["TinOre"] == 11 && rec["Fiber"] == 2 && rec["WallDirtBlock"] == 6 && !rec.ContainsKey("CopperOre") && !rec.ContainsKey(AIGraveRules.GraveItem),
            "② recovered: the gain of each lost item, at most what was lost (WallDirt +8 counts 6), no CopperOre, no PlayerGrave: " + AIGraveRules.CountText(rec));
        bool d1 = AIGraveRules.Done(true, true, lost, beforeHit, all, out string n1);
        Program.Check(AIGraveRules.Missing(lost, rec).Count == 0 && d1 && n1.Contains("다 돌아옴") && n1.Contains("TinOre 11"),
            "done: every lost item back: " + n1);

        var part = D(("CopperOre", 1), ("Wood", 1), ("Fiber", 2), ("TinOre", 11), ("WallSandBlock", 4));
        var recP = AIGraveRules.Recovered(lost, beforeHit, part);
        var missP = AIGraveRules.Missing(lost, recP);
        bool d2 = AIGraveRules.Done(true, true, lost, beforeHit, part, out string n2);
        Program.Check(d2 && n2.Contains("돌아옴: TinOre 11, WallSandBlock 4") && n2.Contains("안 돌아옴: Fiber 2, WallClayBlock 10, WallDirtBlock 6, WallMeadowBlock 5, WallSandBlock 7")
            && missP["WallSandBlock"] == 7, "done: part back says what came and what did not: " + n2);
        Program.Check(AIGraveRules.Recovered(null, beforeHit, all).ContainsKey("CopperOre") && !AIGraveRules.Recovered(null, beforeHit, all).ContainsKey(AIGraveRules.GraveItem)
            && AIGraveRules.Recovered(new Dictionary<string, int>(), beforeHit, early).ContainsKey("CopperOre") && AIGraveRules.Missing(null, rec).Count == 0,
            "no down record (null) or nothing lost: every gain counts (PlayerGrave aside), nothing missing");
        Program.Check(AIGraveRules.GoneNothingText(-96, 89, lost).Contains("잃은 물건(Fiber 2, TinOre 11") && AIGraveRules.GoneNothingText(1, 2, null) == "(1,2)의 내 무덤이 사라졌으나 가방이 늘지 않음",
            "gone, nothing back: the lost items said; unknown loss as before");

        // ① the pickup wait
        string why = "";
        Program.Check(!AIGraveRules.PickupWaitOver(lost, new Dictionary<string, int>(), 0f, 0f, out _) && !AIGraveRules.PickupWaitOver(lost, new Dictionary<string, int>(), 5f, 5f, out _),
            "① nothing back yet: waits (also past the quiet time, under the cap)");
        Program.Check(AIGraveRules.PickupWaitOver(lost, rec, 0f, 0f, out why) && why == "잃은 물건이 다 돌아옴", "① every lost item back: over at once");
        Program.Check(!AIGraveRules.PickupWaitOver(lost, recP, 3f, AIGraveRules.PickupQuietSeconds - 0.1f, out _) && AIGraveRules.PickupWaitOver(lost, recP, 3f, AIGraveRules.PickupQuietSeconds, out why) && why.Contains("더 들어오지 않음"),
            "① part back: over once no rise for the quiet time");
        Program.Check(AIGraveRules.PickupWaitOver(lost, new Dictionary<string, int>(), AIGraveRules.PickupMaxSeconds, 0f, out why) && why.Contains("10초"), "① the cap: over at PickupMaxSeconds");
        Program.Check(AIGraveRules.PickupWaitOver(null, D(("Wood", 1)), 2f, AIGraveRules.PickupQuietSeconds, out _) && !AIGraveRules.PickupWaitOver(null, new Dictionary<string, int>(), 9f, 9f, out _),
            "① no down record: a gain then quiet ends it; nothing waits to the cap");
        Program.Check(AIGraveRules.PickupQuietSeconds == 2f && AIGraveRules.PickupMaxSeconds == 10f, "① the wait's values: quiet 2 s, cap 10 s");

        // ③ the report's lost_on_down
        var l = new DownLoss { Down = 1, At = 10f, X = -96, Z = 89, Items = new Dictionary<string, int>(lost), GraveFound = true, GraveX = -96, GraveZ = 89, GraveSeen = 90f };
        var list = new List<DownLoss> { l };
        Program.Check(!AIDownLossRules.Json(list, 100f, s => s).Contains("recovered"), "③ not opened: the report as before");
        AIDownLossRules.NoteOpened(l, recP, missP);
        string j = AIDownLossRules.Json(list, 100f, s => s);
        Program.Check(j.Contains("\"recovered\":{\"TinOre\":11,\"WallSandBlock\":4},\"missing\":{\"Fiber\":2,\"WallClayBlock\":10,\"WallDirtBlock\":6,\"WallMeadowBlock\":5,\"WallSandBlock\":7},\"recovery\":\"일부만 돌아옴 — 다 회수 아님, 못 들어온 것: Fiber 2, WallClayBlock 10, WallDirtBlock 6, WallMeadowBlock 5, WallSandBlock 7\",\"grave\":"),
            "③ opened: recovered and missing beside items: " + j);
        AIDownLossRules.NoteOpened(l, rec, new Dictionary<string, int>());
        Program.Check(AIDownLossRules.Json(list, 100f, s => s).Contains("\"missing\":{}"), "③ all back: missing {}");
        AIDownLossRules.NoteOpened(null, rec, null);   // no record: nothing (no throw)

        // ⑤ the PlayerGrave item is not listed
        Program.Check(!AIGraveRules.ReportListed("PlayerGrave") && AIGraveRules.ReportListed("TinOre"), "⑤ PlayerGrave left out of the report lists");

        // 가방 꽉 참 (사용자 결정 2026-11-23): no room for a missing item → one bag sort, then the wait again; still full → over
        var none = new Dictionary<string, int>();
        // (가) full → the sort frees a slot → everything comes in
        Program.Check(AIGraveRules.PickupNext(lost, none, false, false, 0f, 0f, out why) == AIGraveRules.PickupStep.Tidy && why.Contains("정리"),
            "full (가): missing and no room, not sorted yet → the bag sort at once (not the 10 s cap)");
        Program.Check(AIGraveRules.PickupNext(lost, none, true, true, 0.5f, 0.5f, out _) == AIGraveRules.PickupStep.Wait
            && AIGraveRules.PickupNext(lost, rec, true, true, 0.6f, 0f, out why) == AIGraveRules.PickupStep.Over && why == "잃은 물건이 다 돌아옴",
            "full (가): after the sort with room the wait runs again (① as it is) and ends when everything came");
        // (나) still full after the sort → over, the report says why and where
        Program.Check(AIGraveRules.PickupNext(lost, recP, false, true, 0.1f, 0.1f, out why) == AIGraveRules.PickupStep.Over && why == AIGraveRules.BagFullWhy,
            "full (나): still no room after the one sort → over at once with the full-bag reason");
        Program.Check(AIGraveRules.PickupNext(lost, recP, true, true, 1f, 1f, out _) == AIGraveRules.PickupStep.Wait
            && AIGraveRules.PickupNext(lost, recP, false, true, 1.5f, 1.5f, out why) == AIGraveRules.PickupStep.Over && why == AIGraveRules.BagFullWhy,
            "full (나): room after the sort, the bag fills again while waiting → over full (the sort only once)");
        var lf = new DownLoss { Down = 2, At = 10f, X = -96, Z = 89, Items = new Dictionary<string, int>(lost), GraveFound = true, GraveX = -96, GraveZ = 89, GraveSeen = 90f };
        AIDownLossRules.NoteOpened(lf, recP, missP, "tile:-96,89");
        string jf = AIDownLossRules.Json(new List<DownLoss> { lf }, 100f, s => s);
        Program.Check(jf.Contains("\"missing\":{\"Fiber\":2,\"WallClayBlock\":10,\"WallDirtBlock\":6,\"WallMeadowBlock\":5,\"WallSandBlock\":7},\"recovery\":\"일부만 돌아옴 — 다 회수 아님, 못 들어온 것: Fiber 2, WallClayBlock 10, WallDirtBlock 6, WallMeadowBlock 5, WallSandBlock 7(바닥 tile:-96,89 근처)\",\"missing_why\":\"가방 꽉 참(정리 한 번 뒤에도 자리 없음)\",\"missing_on_ground_near\":\"tile:-96,89\",\"grave\":") && !jf.Contains("pick_up_with"),
            "full (나): lost_on_down says missing, the full bag and the grave tile it lies near: " + jf);
        AIDownLossRules.NoteOpened(lf, rec, none, "tile:-96,89");
        Program.Check(!AIDownLossRules.Json(new List<DownLoss> { lf }, 100f, s => s).Contains("missing_why") && !j.Contains("missing_why"),
            "full: nothing missing, or not ended full → no full-bag fields");
        // (다) room from the start but late → the ① rule as it is (no sort)
        Program.Check(AIGraveRules.PickupNext(lost, none, true, false, 5f, 5f, out _) == AIGraveRules.PickupStep.Wait
            && AIGraveRules.PickupNext(lost, recP, true, false, 3f, AIGraveRules.PickupQuietSeconds, out why) == AIGraveRules.PickupStep.Over && why.Contains("더 들어오지 않음")
            && AIGraveRules.PickupNext(lost, none, true, false, AIGraveRules.PickupMaxSeconds, 0f, out why) == AIGraveRules.PickupStep.Over && why.Contains("10초"),
            "room but late (다): no sort; quiet 2 s / cap 10 s as before");
        Program.Check(AIGraveRules.PickupNext(null, none, false, false, 0f, 0f, out why) == AIGraveRules.PickupStep.Over && why.Contains("쓰러짐 기록 없음"), "no down record: no sort and no wait (실기 c4787e5b 결함 3: over when the grave goes)");

        // wiring (the game side, read as text)
        string bs = Src("AIBreakSkills.cs"), gr = Src("AIGrave.cs"), bf = Src("AIBase.Facts.cs"), rwf = Src("AIReportWorld.Facts.cs"), pl = Src("AIPlaces.cs");
        Program.Check(bs.Contains("AIGraveRules.PickupNext(_lost, rec, room, _tidied, now - _waitFrom, now - _riseAt, out string waitWhy)") && bs.Contains("if (_grave && AIGraveRules.BeforeLook(_beforeFrozen)) _before = AIBody.InventoryCounts(server, player);")
            && bs.Contains("AIGrave.Opened(_target, _lastTp, _lost, _before, after, waitWhy, full, _tidyEnd, _goneAt)") && !bs.Contains("if (_grave) return Finish(SkillStatus.Done, $\"내 무덤 열림 · 가방 {diff}\");"),
            "wiring ①②: the grave skill waits by PickupWaitOver, its base is the bag looked at while the grave stood, its end notes the opening");
        Program.Check(gr.Contains("b.PickupWaitOf(s.Grave)) { note = \"무덤이 열림 — 물건이 가방에 들어오기를 기다림\"; return false; }")
            && gr.Contains("AIGraveRules.Done(s.Found, gone, lost, before,") && gr.Contains("AIDownLossRules.NoteOpened(l, rec, miss"),
            "wiring ①②③: the step's end waits for the grave skill, counts from before the hit against the lost items, the record takes recovered / missing");
        Program.Check(bf.Contains("storable.RemoveAll(x => !AIGraveRules.ReportListed(x.id.ToString()));") && pl.Contains("AIGraveRules.ReportListed(kv.Key.ToString()) && IsPlaceable"),
            "wiring ⑤: bag_storable and can_do.place leave PlayerGrave out");
        Program.Check(bs.Contains("_tidy = new BagTidySkill(AIGoals.GoalRevision);") && bs.Contains("_tidied = true;") && bs.Contains("_waitFrom = now; _riseAt = -1f;   // the wait again")
            && gr.Contains("AIBody.BagHasRoomFor(server, player, id)") && gr.Contains("AIDownLossRules.NoteOpened(l, rec, miss, near, fullWhy)"),
            "wiring 가방 꽉 참: the existing BagTidySkill once inside the grave skill, the wait again from its end, room by BagHasRoomFor, the record takes the tile");

        // 검수1 중요1: the grave skill cut in its wait (a fight, another action) — the wait's state is handed over and the step's
        // end goes on by the same rule. The handed state (skill: grave gone at 0, nothing by the cut at 1 s): TinOre at 3 s.
        float waitFrom = 0f, riseAt = 0f; int units = 0;
        var at3 = AIGraveRules.Recovered(lost, beforeHit, part);
        if (AIGraveRules.Units(at3) > units) { units = AIGraveRules.Units(at3); riseAt = 3f; }
        Program.Check(AIGraveRules.PickupNext(lost, none, true, false, 1f - waitFrom, 1f - riseAt, out _) == AIGraveRules.PickupStep.Wait
            && AIGraveRules.PickupNext(lost, at3, true, false, 4f - waitFrom, 4f - riseAt, out _) == AIGraveRules.PickupStep.Wait
            && AIGraveRules.PickupNext(lost, at3, true, false, 5f - waitFrom, 5f - riseAt, out why) == AIGraveRules.PickupStep.Over && why.Contains("더 들어오지 않음"),
            "중요1: after the cut the step waits on with the handed state (no end at the cut; quiet 2 s after the last rise)");
        Program.Check(AIGraveRules.PickupNext(lost, none, false, false, 1f, 1f, out _) == AIGraveRules.PickupStep.Tidy && AIGraveRules.PickupNext(lost, none, false, true, 1f, 1f, out why) == AIGraveRules.PickupStep.Over && why == AIGraveRules.BagFullWhy,
            "중요1: a cut wait with a full bag asks the one sort (when not fighting), then full ends it with the reason");
        Program.Check(bs.Contains("if (_grave) AIGrave.GraveGone(_target, _lastTp, _lost, _before, now);")
            && bs.Contains("if (_grave && _goneAt > 0f && !_opened && _player != Entity.Null)") && bs.Contains("AIGrave.SkillCut(server, _player, _target, _lastTp, _lost, _before,")
            && bs.Contains("_tidied && !sortCut"),
            "wiring 중요1: the grave skill hands the base over when the grave goes, and a cut after that notes what came (a sort cut unfinished is not counted)");
        Program.Check(gr.Contains("!s.PickupOver && !PendingWait(server, player, s, out note)) return false;")
            && gr.Contains("if (AIBrain.InCombatNow) { note += \" (가방에 자리 없음 — 싸움 뒤 가방 정리)\"; return false; }")
            && gr.Contains("Opened(s.Grave, s.GravePos, s.Lost, s.BagBeforeHit, bag, why, why == AIGraveRules.BagFullWhy, s.TidyEnd, true, null, s.GoneAt);")
            && gr.Contains("\"기술이 끊김(그때까지)\", fullDown, tidyEnd ?? \"\", final,"),
            "wiring 중요1: GoalDone runs the same wait after a cut (no sort in a fight), the record takes the final result; the cut's note is provisional for the step");
        string ms = Src("AIBrain.MoveScript.cs"), gvr = Src(Path.Combine("Core", "AIGraveRules.cs"));
        int holdsAt = ms.IndexOf("internal static bool MoveScriptGraveTidyHolds(", System.StringComparison.Ordinal);
        int holdsEnd = holdsAt >= 0 ? ms.IndexOf("private static bool MoveTidyOwed(", holdsAt, System.StringComparison.Ordinal) : -1;
        string holdsSrc = holdsAt >= 0 && holdsEnd > holdsAt ? ms.Substring(holdsAt, holdsEnd - holdsAt) : "";
        Program.Check(holdsSrc.Length > 0
            && !bs.Contains("_autoTidyTried") && !bs.Contains("_bagTidyRunning")
            && !gr.Contains("_autoTidyTried") && !gr.Contains("_bagTidyRunning")
            && !gvr.Contains("_autoTidyTried") && !gvr.Contains("_bagTidyRunning")
            && !holdsSrc.Contains("_autoTidyTried") && !holdsSrc.Contains("_bagTidyRunning")
            && !holdsSrc.Contains("AutoBagTidyPending"),
            "wiring 자동 정렬 분리: BreakSkill.PickupNext, AIGrave.PendingWait, AIGraveRules and MoveScriptGraveTidyHolds do not read auto-tidy flags");
        int tidyClassAt = ms.IndexOf("public sealed class BagTidySkill", System.StringComparison.Ordinal);
        string tidySrc = tidyClassAt >= 0 ? ms.Substring(tidyClassAt) : "";
        Program.Check(tidySrc.Contains("AIBrain.NoteBagTidyStart(server, player, _knownFull);")
            && tidySrc.Contains("AIBrain.NoteBagTidyEnd();")
            && tidySrc.Contains("public override bool SuppressFailureReport => IsAuto;")
            && tidySrc.Contains("if (!IsAuto) AIPlanner.RecordFailure(")
            && System.Text.RegularExpressions.Regex.Matches(tidySrc, @"(?<!AIPlanner\.)\bRecordFailure\(").Count == 6,
            "wiring BagTidySkill: marks start/end, suppresses auto failure reports, and routes all 5 parent RecordFailure sites through !IsAuto gate");

        // 검수1 중요2: nothing came for a full bag — the step's note and stall say the reason and the place as lost_on_down does
        string goneFull = AIGraveRules.GoneNothingText(-96, 89, lost) + AIGraveRules.FullSuffix("tile:-96,89");
        Program.Check(goneFull.Contains("돌아오지 않음 — 가방 꽉 참(정리 한 번 뒤에도 자리 없음), 못 들어온 것은 tile:-96,89 근처 바닥") && AIGraveRules.FullSuffix(null) == "",
            "중요2: gone, nothing back, full: the reason and the tile on the note: " + goneFull);
        Program.Check(AIGraveRules.OpenedStallText(false, goneFull).StartsWith("내 무덤은 열렸으나 회수가 끝나지 않음 — ") && AIGraveRules.OpenedStallText(false, goneFull).Contains("tile:-96,89 근처 바닥")
            && AIGraveRules.OpenedStallText(true, "").Contains("기다림") && !AIGraveRules.OpenedStallText(false, goneFull).Contains("열 방법이 없음"),
            "중요2: the stall after the opening says it was opened (not '열 방법이 없음'), with the reason and place, or the wait");
        Program.Check(gr.Contains("note = AIGraveRules.GoneNothingText(s.Target.x, s.Target.y, lost) + full;") && gr.Contains("AIGraveRules.GoneNothingText(s.Target.x, s.Target.y, lost) + AIGraveRules.FullSuffix(s.FullNear)")
            && gr.Contains("return AIGraveRules.OpenedStallText(!s.PickupOver, s.LastWhy);"),
            "wiring 중요2: GoalDone's not-done note, LastWhy and StallNote carry the full-bag reason and place");

        // can_do.store derives from BagStorable, which filters out PlayerGrave via AIGraveRules.ReportListed
        Program.Check(bf.Contains("storable.RemoveAll(x => !AIGraveRules.ReportListed(x.id.ToString()));")
            && bf.Contains("stock.BagStorable.Add(new StockBagStorable")
            && rwf.Contains("bool canStore = f.Stock != null && f.Stock.BagStorable != null && f.Stock.BagStorable.Count > 0;")
            && rwf.Contains("CanStore = canStore,"),
            "wiring 사소2: can_do.store leaves PlayerGrave out via BagStorable");

        // 검수2 중요A: a down in the wait ends it with the result up to the down; the bag after it (lost again) is not counted
        Program.Check(AIGraveRules.CutFinal(true, true) && AIGraveRules.CutFinal(true, false) && !AIGraveRules.CutFinal(false, true) && AIGraveRules.CutFinal(false, false),
            "중요A: a down's cut is final (step grave or not); another cut of the step's grave waits on");
        var afterDown = D(("CopperOre", 0), ("Wood", 1));   // the second down took TinOre, WallSand … and Fiber again
        bool dd = AIGraveRules.DoneFrom(lost, recP, out string nd);
        Program.Check(AIGraveRules.Recovered(lost, beforeHit, afterDown).Count == 0 && dd && nd.Contains("돌아옴: TinOre 11, WallSandBlock 4"),
            "중요A: counted from the bag after the down nothing came back; the settled result (up to the down) keeps TinOre 11, WallSand 4: " + nd);
        bool dOld = AIGraveRules.Done(true, true, null, beforeHit, all, out string nOld);
        bool dNew = AIGraveRules.DoneFrom(null, AIGraveRules.Recovered(null, beforeHit, all), out string nNew);
        Program.Check(dOld && dNew && nOld == nNew && !AIGraveRules.DoneFrom(lost, none, out _) && !AIGraveRules.DoneFrom(lost, null, out _),
            "중요A: DoneFrom says what Done says (unknown loss too); nothing settled is not done");
        Program.Check(bs.Contains("if (_grave) _lastAfter = after;") && bs.Contains("_tidyEnd, End == SkillEnd.Down, _lastAfter, _noRoom, _goneAt);")
            && gr.Contains("bool final = AIGraveRules.CutFinal(down, step);") && gr.Contains("var bag = down && lastBag != null ? lastBag : AIBody.InventoryCounts(server, player);")
            && gr.Contains("if (final) { s.PickupOver = true; s.FinalRec = rec; }") && gr.Contains("bool done = settled ? AIGraveRules.DoneFrom(lost, s.FinalRec, out note)"),
            "wiring 중요A: a down's cut notes the bag of the wait's last look as final; the step's end counts the settled result, not the bag now");

        // 실기 c4787e5b 결함 1 — the live order replayed (scene D, out\pollD.txt): room in the bag; the items are back in their slots
        // in the hit's tick while the grave entity still stands, the grave gone the tick after.
        var liveLost = D(("CopperOre", 7), ("GlowingTulipFlower", 4), ("Wood", 30), ("WoodHelm", 1), ("WoodPantsArmor", 1));
        var b0 = D(("Torch", 23));   // walking up, then the first swing
        var b1 = D(("Torch", 23), ("CopperOre", 7), ("GlowingTulipFlower", 4), ("Wood", 30), ("WoodHelm", 1), ("WoodPantsArmor", 1), (AIGraveRules.GraveItem, 1));   // the hit's tick, grave still there
        var ticks = new[] { (bag: b0, swing: false), (bag: b0, swing: true), (bag: b1, swing: true) };   // grave standing on all three
        Dictionary<string, int> baseNew = null, baseOld = null; bool frozen = false;
        foreach (var t in ticks)
        {
            baseOld = t.bag;   // the old rule: a look on every tick while the grave stands
            if (AIGraveRules.BeforeLook(frozen)) baseNew = t.bag;
            frozen = AIGraveRules.FreezeBefore(frozen, t.swing);
        }
        Program.Check(AIGraveRules.Recovered(liveLost, baseOld, b1).Count == 0, "결함 1 (재현): the old every-tick look took the returned items in — recovered 없음 (live 2060·2109)");
        var recLive = AIGraveRules.Recovered(liveLost, baseNew, b1); string nLive = "", nPg = "", nNone = "";
        Program.Check(baseNew == b0 && AIGraveRules.Units(recLive) == 43 && AIGraveRules.PickupNext(liveLost, recLive, true, false, 0f, 0f, out why) == AIGraveRules.PickupStep.Over && why == "잃은 물건이 다 돌아옴"
            && AIGraveRules.Done(true, true, liveLost, baseNew, b1, out nLive) && nLive.Contains("다 돌아옴"),
            "결함 1: the base frozen at the first swing — every lost item counted, over at the grave's going (no 10 s), done: " + nLive);
        Program.Check(!AIGraveRules.FreezeBefore(false, false) && AIGraveRules.FreezeBefore(false, true) && AIGraveRules.FreezeBefore(true, false) && AIGraveRules.BeforeLook(false) && !AIGraveRules.BeforeLook(true),
            "결함 1: looks until the first swing input, then never again");
        Program.Check(bs.Contains("if (_grave && !_beforeFrozen && AIGraveRules.FreezeBefore(_beforeFrozen, press)) { _beforeFrozen = true;"),
            "wiring 결함 1: the grave skill freezes its base at the first swing press (the cut / down / handover paths all take this _before)");

        // 결함 2: a PlayerGrave item in the lost list (picked up from the ground before the down, live 3679·3745)
        var lostPg = D(("Wood", 30), ("CopperOre", 14), (AIGraveRules.GraveItem, 1));
        var recPg = AIGraveRules.Recovered(lostPg, D(), D(("Wood", 30), ("CopperOre", 14), (AIGraveRules.GraveItem, 2)));
        Program.Check(!recPg.ContainsKey(AIGraveRules.GraveItem) && AIGraveRules.Missing(lostPg, recPg).Count == 0
            && AIGraveRules.PickupNext(lostPg, recPg, true, false, 0f, 0f, out why) == AIGraveRules.PickupStep.Over && why == "잃은 물건이 다 돌아옴"
            && AIGraveRules.Done(true, true, lostPg, D(), D(("Wood", 30), ("CopperOre", 14)), out nPg) && nPg.Contains("다 돌아옴"),
            "결함 2: PlayerGrave in lost is never counted nor missing; the rest back is 다 돌아옴: " + nPg);
        Program.Check(!AIGraveRules.Missing(lostPg, null).ContainsKey(AIGraveRules.GraveItem) && !AIGraveRules.GoneNothingText(1, 2, lostPg).Contains(AIGraveRules.GraveItem),
            "결함 2: missing and the gone-nothing text leave PlayerGrave out");

        // 결함 3: nothing lost (items {}, only PlayerGrave) or no down record — over at the grave's going, the step done
        Program.Check(AIGraveRules.PickupNext(new Dictionary<string, int>(), none, true, false, 0f, 0f, out why) == AIGraveRules.PickupStep.Over && why.Contains("잃은 물건 없음")
            && AIGraveRules.PickupNext(D((AIGraveRules.GraveItem, 1)), none, false, false, 0f, 0f, out _) == AIGraveRules.PickupStep.Over,
            "결함 3: items {} (live 972) or only PlayerGrave — no wait, no sort");
        Program.Check(AIGraveRules.Done(true, true, new Dictionary<string, int>(), b0, D(("Torch", 23), (AIGraveRules.GraveItem, 1)), out nNone) && nNone.Contains("잃은 물건 없음")
            && AIGraveRules.LostNothing(new Dictionary<string, int>()) && !AIGraveRules.LostNothing(null) && !AIGraveRules.Done(true, false, new Dictionary<string, int>(), b0, b0, out _),
            "결함 3: a nothing-lost grave gone is the step's end (not '가방이 늘지 않음'); no record keeps the gain rule: " + nNone);

        // merge (grave-gone 6b520c59, 2026-11-23): one rule for "the record holds something" — AIDownLossRules.HoldsSomething
        // calls AIGraveRules.LostKnown; a record without a bag sample holds something and its items are not known to the recovery
        foreach (var items in new[] { D(), D((AIGraveRules.GraveItem, 1)), D(("Wood", 1)), D(("Wood", 1), (AIGraveRules.GraveItem, 1)), D(("Wood", 0)) })
            Program.Check(AIDownLossRules.HoldsSomething(new DownLoss { Items = items }) == AIGraveRules.LostKnown(items) && AIGraveRules.LostNothing(items) == !AIGraveRules.LostKnown(items),
                "merge: HoldsSomething = LostKnown, LostNothing its opposite: " + AIGraveRules.CountText(items));
        var unk = new DownLoss { Items = D(), BagUnknown = true };
        Program.Check(AIDownLossRules.HoldsSomething(unk) && AIDownLossRules.KnownItems(unk) == null && AIDownLossRules.KnownItems(new DownLoss { Items = D(("Wood", 1)) })["Wood"] == 1
            && AIDownLossRules.GraveItem == AIGraveRules.GraveItem && AIGraveRules.PickupNext(AIDownLossRules.KnownItems(unk), none, true, false, 0f, 0f, out why) == AIGraveRules.PickupStep.Over && why.Contains("쓰러짐 기록 없음"),
            "merge: a record without a bag sample holds something (a request stays) and is 'not known' to the recovery (the gain rule, not '잃은 것 없음')");
        Program.Check(gr.Contains("lost = AIDownLossRules.KnownItems(l);") && gr.Contains("var items = AIDownLossRules.KnownItems(l);") && gr.Contains("AIGraveRules.LostText(AIDownLossRules.KnownItems(")
            && Src("Core/AIDownLoss.cs").Contains("public static bool HoldsSomething(DownLoss l) => l != null && (l.BagUnknown || AIGraveRules.LostKnown(l.Items));") && !Src("Core/AIDownLoss.cs").Contains("TODO at the merge"),
            "wiring merge: the recovery reads a record's items through KnownItems; HoldsSomething is the one rule; the TODO is gone");

        // 사용자 결정 2026-11-23: items a full bag left on the ground — the code does not fetch them; the record stays in the report
        // (GroundShownFor) so the upper LLM can decide (live c4787e5b: dropped after 120 s, reports #11–#13 only)
        DownLoss Gone(int down, float goneAt, bool ground)
        {
            var g = new DownLoss { Down = down, At = 0f, Items = D(("Wood", 30)), GraveFound = true, GraveX = -17, GraveZ = 0, Gone = true, GoneAt = goneAt };
            if (ground) AIDownLossRules.NoteOpened(g, none, D(("Wood", 30)), "tile:-17,0"); else AIDownLossRules.NoteOpened(g, D(("Wood", 30)), none);
            return g;
        }
        var pg = new List<DownLoss> { Gone(7, 1049.5f, true), Gone(6, 1049.5f, false) };
        AIDownLossRules.Prune(pg, 1049.5f + 121f);
        Program.Check(pg.Count == 1 && pg[0].Down == 7 && AIDownLossRules.Json(pg, 1049.5f + 121f, s => s).Contains("\"missing_on_ground_near\":\"tile:-17,0\""),
            "ground: past 120 s the record with items on the ground stays (and says where); the plain gone one goes");
        AIDownLossRules.Prune(pg, 1049.5f + 599f);
        Program.Check(pg.Count == 1, "ground: still reported under GroundShownFor");
        AIDownLossRules.Prune(pg, 1049.5f + 601f);
        Program.Check(pg.Count == 0 && AIDownLossRules.GroundShownFor == 600f && AIDownLossRules.GoneShownFor == 120f, "ground: dropped after 600 s (about twice the 297 s seen on the ground)");
        var full0 = Gone(8, 0f, true); full0.Missing.Clear();
        Program.Check(!AIDownLossRules.GroundLeft(full0) && !AIDownLossRules.GroundLeft(Gone(9, 0f, false)) && AIDownLossRules.GroundLeft(Gone(10, 0f, true)), "ground: only a record with missing items and the ground tile");
        var kl = new List<DownLoss> { Gone(1, 0f, true) };
        for (int dn = 2; dn <= 6; dn++) AIDownLossRules.Add(kl, new DownLoss { Down = dn, Items = D(("Wood", 1)), GraveFound = true });
        Program.Check(kl.Count == AIDownLossRules.Keep && kl.Exists(x => x.Down == 1) && !kl.Exists(x => x.Down == 2),
            "ground: the record with items on the ground is not the one the 5-record limit pushes out");

        // 실기 c972ecc8 결함 1: the items left on the ground picked up again near the grave (live 1107.5: WoodHelm, WoodPantsArmor
        // into the bag; reports #16 #17 still said missing → "못 챙겼어", 3677)
        var gl = new DownLoss { Down = 7, Items = D(("CopperOre", 7), ("Wood", 30), ("WoodHelm", 1), ("WoodPantsArmor", 1)), GraveFound = true, GraveX = -17, GraveZ = 0, Gone = true, GoneAt = 717.8f };
        AIDownLossRules.NoteOpened(gl, D(("CopperOre", 7), ("Wood", 30)), D(("WoodHelm", 1), ("WoodPantsArmor", 1)), "tile:-17,0");
        var gainFar = D(("WoodHelm", 1));   // the caller gives a gain only near the grave; a gain far away never reaches GroundPickup
        var gainNear = AIGraveRules.Recovered(null, D(("Wood", 30)), D(("Wood", 31), ("WoodHelm", 1), (AIGraveRules.GraveItem, 1)));
        var mv = AIDownLossRules.GroundPickup(gl, gainNear);
        Program.Check(mv.Count == 1 && mv["WoodHelm"] == 1 && gl.Recovered["WoodHelm"] == 1 && !gl.Missing.ContainsKey("WoodHelm") && gl.Missing["WoodPantsArmor"] == 1 && gl.MissingFullNear == "tile:-17,0"
            && gainNear["WoodHelm"] == 0 && gl.Recovered["Wood"] == 30,
            "결함 1: a missing item gained near the grave moves to recovered (Wood not missing: not taken), the ground note stays while something is missing");
        AIDownLossRules.GroundPickup(gl, D(("WoodPantsArmor", 3)));
        string jg = AIDownLossRules.Json(new List<DownLoss> { gl }, 1110f, s => s);
        Program.Check(gl.Missing.Count == 0 && gl.Recovered["WoodPantsArmor"] == 1 && gl.MissingFullNear == null && !AIDownLossRules.GroundLeft(gl) && !jg.Contains("missing_on_ground_near") && jg.Contains("\"recovery\":\"다 돌아옴\""),
            "결함 1: all picked up → missing {}, the ground note cleared, recovery 다 돌아옴 (and the 120 s rule again): " + jg);
        var pz = new List<DownLoss> { gl }; AIDownLossRules.Prune(pz, 717.8f + 121f);
        Program.Check(pz.Count == 0 && AIDownLossRules.GroundPickup(gl, gainFar).Count == 0, "결함 1: once all back the record goes by the 120 s rule; nothing more is moved");
        Program.Check(AIGraveRules.GroundPickupTiles == 3f && gr.Contains("AIGroundPool.Credit(ground, me.x, me.y, gain, AIGraveRules.GroundPickupTiles)") && gr.Contains("var gain = AIGraveRules.Recovered(null, prev, bag);")
            && Src("AIBody.cs").Contains("if (myHp > 0) { try { AIGrave.GroundTick(server, player, now); }"),
            "wiring 결함 1: every 0.25 s while alive, a gain counts only within 3 tiles of that record's grave tile (a gain far away is not counted)");

        // 결함 2: a part back is said as a part (#11 2826, #15 3579 read it as '다 회수')
        bool dpart = AIGraveRules.Done(true, true, lost, beforeHit, part, out string npart);
        Program.Check(dpart && npart.Contains("일부만 돌아옴, 다 회수 아님(안 돌아옴: Fiber 2") && AIDownLossRules.RecoveryText(new DownLoss { Recovered = D(("Wood", 1)), Missing = D(("Fiber", 2)) }) == "일부만 돌아옴 — 다 회수 아님, 못 들어온 것: Fiber 2"
            && Src("Core/AIGoalText.cs").Contains("잃은 물건이 다 돌아오거나 더 들어오지 않으면 끝 — 못 들어온 것은 lost_on_down의 missing") && !Src("Core/AIGoalText.cs").Contains("가방이 늘면 끝"),
            "결함 2: the completion note, lost_on_down's recovery and the goal text say a part is not all: " + npart);

        // 결함 3: the wait cut by a down while the bag had no room (live 4116) — the ground fields too
        var ld = new DownLoss { Down = 9, Items = D(("CopperOre", 7), ("Wood", 30)), GraveFound = true, GraveX = -17, GraveZ = 0 };
        AIDownLossRules.NoteOpened(ld, D(("Wood", 30)), D(("CopperOre", 7)), "tile:-17,0", AIGraveRules.DownFullWhy(false));
        string jd = AIDownLossRules.Json(new List<DownLoss> { ld }, 10f, s => s);
        Program.Check(jd.Contains("\"missing_why\":\"가방 꽉 참(정리 전) 중 쓰러져 끊김\",\"missing_on_ground_near\":\"tile:-17,0\"") && AIDownLossRules.GroundLeft(ld)
            && AIGraveRules.DownFullWhy(true).Contains("정리 뒤에도"),
            "결함 3: a down in a full-bag wait says why and where (stays as ground left): " + jd);
        Program.Check(bs.Contains("_noRoom = !room;") && gr.Contains("bool fullDown = down && fullAtCut;") && gr.Contains("fullDown ? AIGraveRules.DownFullWhy(tidied) : null, goneAt);"),
            "wiring 결함 3: the skill's last look's room goes with a down's cut; a full one notes the ground");
        GraveAgainTests.Run(lost, none, bs, gr);
    }
}
