// GRW (part): 여러 번 회수 (사용자 결정 2026-11-23 A안) and the merged live run 18147729 defects 3 · 4 · 5.
using System.Collections.Generic;
using System.IO;

public static class GraveAgainTests
{
    static Dictionary<string, int> D(params (string k, int v)[] xs) { var d = new Dictionary<string, int>(); foreach (var x in xs) d[x.k] = x.v; return d; }
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, f));

    public static void Run(Dictionary<string, int> lost, Dictionary<string, int> none, string bs, string gr)
    {
        // A: a ground-left record says how to go back; the visit's wait by the same rule, no second sort (tidied)
        var l = new DownLoss { Down = 5, Items = D(("WoodHelm", 1), ("WoodPantsArmor", 1), ("Wood", 30)), GraveFound = true, GraveX = -17, GraveZ = 0, Gone = true, GoneAt = 100f };
        AIDownLossRules.NoteOpened(l, D(("Wood", 30)), D(("WoodHelm", 1), ("WoodPantsArmor", 1)), "tile:-17,0");
        string j = AIDownLossRules.Json(new List<DownLoss> { l }, 150f, s => s);
        Program.Check(j.Contains("\"missing_on_ground_near\":\"tile:-17,0\"") && !j.Contains("pick_up_with"), "A: a ground-left record marks missing_on_ground_near without pick_up_with prose: " + j);
        var start = new Dictionary<string, int>(l.Missing);
        Program.Check(AIGraveRules.PickupNext(start, none, true, true, 1f, 1f, out _) == AIGraveRules.PickupStep.Wait
            && AIGraveRules.PickupNext(start, D(("WoodHelm", 1), ("WoodPantsArmor", 1)), true, true, 0.2f, 0f, out string w1) == AIGraveRules.PickupStep.Over && w1 == "잃은 물건이 다 돌아옴"
            && AIGraveRules.PickupNext(start, none, false, true, 0f, 0f, out string w2) == AIGraveRules.PickupStep.Over && w2 == AIGraveRules.BagFullWhy
            && AIGraveRules.PickupNext(start, none, true, true, AIGraveRules.PickupMaxSeconds, 0f, out _) == AIGraveRules.PickupStep.Over,
            "A: the visit waits as the opening does — all back ends it, a full bag ends it at once (no second sort), the cap ends it");
        Program.Check(AIGraveRules.GroundDoneText(-17, 0, D(("WoodHelm", 1), ("WoodPantsArmor", 1)), none, "잃은 물건이 다 돌아옴").StartsWith("바닥에 남은 내 물건 회수 — 다 돌아옴(이번에 주운 것: WoodHelm 1, WoodPantsArmor 1)")
            && AIGraveRules.GroundDoneText(-17, 0, D(("WoodHelm", 1)), D(("WoodPantsArmor", 1)), "x").Contains("일부만 돌아옴, 다 회수 아님(이번에 주운 것: WoodHelm 1 / 아직 tile:-17,0 근처 바닥: WoodPantsArmor 1)")
            && AIGraveRules.GroundDoneText(-17, 0, none, D(("WoodPantsArmor", 1)), AIGraveRules.GroundFullWhy).Contains("하나도 못 들어옴(아직 tile:-17,0 근처 바닥: WoodPantsArmor 1) — 가방 꽉 참(자리 없음) — 가방을 비우고 다시"),
            "A: the step's end says all / a part / none, and where the rest lies");
        Program.Check(AIGraveRules.GroundArriveTiles == 1f, "A: the wait starts within a tile (the auto pickup reached ~1 tile, 2 tiles took nothing: live 18147729 A6)");
        Program.Check(gr.Contains("if (GroundRecordAt(true, r.X, r.Y) != null) return null;") && gr.Contains("if (li < 0 && GroundRecordAt(false, 0, 0) != null) return null;")
            && gr.Contains("|| GroundRecordAt(false, 0, 0) != null; } catch") && gr.Contains("s.GroundMode = true; s.GroundRec = gl;")
            && gr.Contains("if (s.GroundMode) { s.LastWhy = GroundPhase(") && gr.Contains("var step = AIGraveRules.PickupNext(_start, visit, room, true, now - _from, now - _riseAt, out string why);")
            && Src("Assets/AIPlayerSpike/Scripts/AIActions.cs").Contains("new GroundWaitSkill(c.key)"),
            "wiring A: recover_grave takes a ground-left tile (where or the latest), can_do true meanwhile, the step walks there and a visit row starts the wait");

        // 결함 3: nothing came back (a full bag after the sort) — the step ends, the report says none
        var l3 = new DownLoss { Items = D(("CopperOre", 7)), GraveFound = true };
        AIDownLossRules.NoteOpened(l3, none, D(("CopperOre", 7)), "tile:-17,0");
        Program.Check(AIDownLossRules.RecoveryText(l3).StartsWith("하나도 못 들어옴 — 못 들어온 것: CopperOre 7(바닥 tile:-17,0 근처)") && AIGraveRules.NoneBackText(D(("CopperOre", 7), (AIGraveRules.GraveItem, 1))) == "내 무덤 회수 — 무덤이 사라졌으나 잃은 물건이 하나도 못 들어옴(안 돌아옴: CopperOre 7)"
            && gr.Contains("if (!done && settled && AIGraveRules.LostKnown(lost)) { done = true; note = AIGraveRules.NoneBackText(lost); }"),
            "결함 3: none back is said as none (not '일부') and the step ends (live 2900)");

        // 결함 4: a gain while an opening waits is that grave's only (live 4321–4322)
        Program.Check(gr.Contains("if (AIGroundPool.CreditHeld(AIBody.Current is BreakSkill bk && bk.Status == SkillStatus.Running && bk.IsGrave, AIGoals.Goal?.kind == GoalKind.Grave, s.GoneAt >= 0f && !s.PickupOver)) return;") && bs.Contains("public bool IsGrave => _grave;"),
            "결함 4: GroundTick credits nothing to an old ground record while a grave's opening (or its handed-over wait) runs");

        // 결함 5: one swing broke two graves (live #2 and #3 at (-17,0)): the gain shared by lost items, the step's first
        var split = AIGraveRules.SplitRecovered(new List<IDictionary<string, int>> { D(("Wood", 20), ("WoodHelm", 1)), D(("CopperOre", 5), ("Wood", 5)), null },
            D(("Wood", 22), ("WoodHelm", 1), ("CopperOre", 5), (AIGraveRules.GraveItem, 2)));
        Program.Check(split.Count == 3 && split[0]["Wood"] == 20 && split[0]["WoodHelm"] == 1 && split[1]["CopperOre"] == 5 && split[1]["Wood"] == 2 && split[2].Count == 0 && !split[0].ContainsKey(AIGraveRules.GraveItem),
            "결함 5: the gain shared out — the step's record takes its lost first, the second the rest of its lost, unknown loss nothing");
        Program.Check(gr.Contains("var co = CoBroken(tracked, grave, l, tile, goneAt,") && gr.Contains("shares = AIGraveRules.SplitRecovered(losts, AIGraveRules.Recovered(null, beforeHit, now));")
            && gr.Contains("if (CoAlive == null) return res;") && bs.Contains("AIGrave.SetWorld(server);"),
            "wiring 결함 5: the records of the other graves the swing broke get their share (gone now, not noted yet, within CoBrokenSeconds)");

        Review4(none);

        // 되돌림: the room-making is gone; the bridge and brief as on d6a4d4f7
        Program.Check(!gr.Contains("grave_room") && !gr.Contains("GraveDropSkill") && !Src("Tools/ai-bridge/recall-loop.mjs").Contains("grave_room") && !File.Exists(Path.Combine(Repo.Root, "Tools", "core-tests", "GraveRoomTests.cs")),
            "되돌림: no grave_room, no drop before the opening, no bridge line");
    }

    // 검수4 중요 1~3: the failing scenes replayed on the pool rules (AIGroundPool), not on the source text
    static DownLoss Ground(int down, float at, int x, int z, Dictionary<string, int> lost, Dictionary<string, int> missing)
    {
        var l = new DownLoss { Down = down, At = at, Items = new Dictionary<string, int>(lost), GraveFound = true, GraveX = x, GraveZ = z, Gone = true, GoneAt = at + 1f };
        var rec = new Dictionary<string, int>(lost); foreach (var kv in missing) { rec[kv.Key] -= kv.Value; if (rec[kv.Key] <= 0) rec.Remove(kv.Key); }
        AIDownLossRules.NoteOpened(l, rec, missing, AIPlaces.TileId(x, z));
        return l;
    }
    static void Review4(Dictionary<string, int> none)
    {
        // 중요1 (가): two ground records at one tile (#4 older, #5 newer); the visit is for #5 (where left out: the latest)
        var g4 = Ground(4, 10f, -17, 0, D(("Wood", 30), ("WoodHelm", 1)), D(("WoodHelm", 1)));
        var g5 = Ground(5, 20f, -17, 0, D(("Wood", 30), ("WoodHelm", 1)), D(("WoodHelm", 1)));
        var list = new List<DownLoss> { g4, g5 };
        var pool = AIGroundPool.At(list, -17, 0);
        var start = AIGroundPool.Missing(pool);
        var moved = AIGroundPool.Credit(list, -17f, 0f, D(("WoodHelm", 1)), AIGraveRules.GroundPickupTiles);   // one WoodHelm picked up standing there
        var now = AIGroundPool.Missing(pool);
        var visit = new Dictionary<string, int>(); foreach (var kv in start) { int left = now.TryGetValue(kv.Key, out int c) ? c : 0; if (kv.Value > left) visit[kv.Key] = kv.Value - left; }
        Program.Check(pool.Count == 2 && start["WoodHelm"] == 2 && moved.Count == 1 && moved[0].l == g4 && visit["WoodHelm"] == 1
            && AIGraveRules.GroundDoneText(-17, 0, visit, now, "x").Contains("일부만 돌아옴") && g5.Missing.ContainsKey("WoodHelm"),
            "검수4 중요1 (가): the pickup went to the older #4, the visit counts the whole place — '일부만' (was: #5 alone → '하나도 못 들어옴')");
        // 중요1 (나): #4 at (-17,0), #5 at (-15,0); standing at #5's tile the gain is #5's (nearest), not #4's 2 tiles away
        var h4 = Ground(4, 10f, -17, 0, D(("Wood", 5)), D(("Wood", 5))); var h5 = Ground(5, 20f, -15, 0, D(("Wood", 5)), D(("Wood", 5)));
        var m2 = AIGroundPool.Credit(new List<DownLoss> { h4, h5 }, -15f, 0f, D(("Wood", 5)), AIGraveRules.GroundPickupTiles);
        Program.Check(m2.Count == 1 && m2[0].l == h5 && h4.Missing["Wood"] == 5 && !AIDownLossRules.GroundLeft(h5), "검수4 중요1 (나): nearest record first — #5 at the body's tile gets it, #4 two tiles off keeps its missing");

        // 중요2 A: #5's items on the ground at (-17,0); a new grave #6 there is opened and #5's items come in with it
        var f5 = Ground(5, 10f, -17, 0, D(("Wood", 30), ("WoodHelm", 1), ("WoodPantsArmor", 1)), D(("WoodHelm", 1), ("WoodPantsArmor", 1)));
        var lost6 = D(("Wood", 30)); var before = D(("Torch", 5)); var after = D(("Torch", 5), ("Wood", 30), ("WoodHelm", 1), ("WoodPantsArmor", 1));
        var rec6 = AIGraveRules.Recovered(lost6, before, after);
        var left2 = AIGraveRules.Recovered(null, before, after); foreach (var kv in rec6) left2[kv.Key] -= kv.Value;
        var lo = AIGroundPool.CreditLeftover(new List<DownLoss> { f5 }, -17, 0, left2, null);
        Program.Check(rec6["Wood"] == 30 && lo.Count == 1 && f5.Missing.Count == 0 && !AIDownLossRules.GroundLeft(f5) && f5.Recovered["WoodHelm"] == 1,
            "검수4 중요2 A: what the opening of #6 left goes to #5's ground record — no '아직 바닥' left behind (no 600 s of fruitless visits)");
        // 중요2 B: a cut wait left behind under another goal does not hold the ground credit back
        Program.Check(!AIGroundPool.CreditHeld(false, false, true) && AIGroundPool.CreditHeld(false, true, true) && AIGroundPool.CreditHeld(true, false, false) && !AIGroundPool.CreditHeld(false, true, false),
            "검수4 중요2 B: held only while a grave skill waits or the grave step's own wait runs (home after a cut wait: credited)");

        // 중요3 (가): #3 broken by the same swing, seen gone 0.5 s after the step's grave; the opening ends 20 s later (sort + wait)
        float goneAt = 880.9f;
        var c3 = new DownLoss { Down = 3, At = 800f, Items = D(("CopperOre", 5)), GraveFound = true, GraveX = -17, GraveZ = 0, Gone = true, GoneAt = goneAt + 0.5f };
        Program.Check(AIGroundPool.CoBroken(c3, null, true, false, -17, 0, goneAt, false) && !AIGroundPool.CoBroken(new DownLoss { GraveX = -17, Gone = true, GoneAt = goneAt - 30f }, null, true, false, -17, 0, goneAt, false)
            && !AIGroundPool.CoBroken(c3, null, true, true, -17, 0, goneAt, false),
            "검수4 중요3 (가): the window runs from the step's grave going, not the wait's end (a grave gone long before, or alive, is not co-broken)");
        // 중요3 (나): the step's items all came, #3's CopperOre did not (bag full) — #3 gets the ground note, and is picked up later
        var shares = AIGraveRules.SplitRecovered(new List<IDictionary<string, int>> { D(("Wood", 20)), c3.Items }, D(("Wood", 20)));
        var cm = AIGraveRules.Missing(c3.Items, shares[1]);
        AIDownLossRules.NoteOpened(c3, shares[1], cm, cm.Count > 0 ? "tile:-17,0" : null, AIGroundPool.CoMissingWhy);
        string c3j = AIDownLossRules.Json(new List<DownLoss> { c3 }, 900f, x => x);
        Program.Check(AIDownLossRules.GroundLeft(c3) && c3.MissingWhy == AIGroundPool.CoMissingWhy && c3j.Contains("\"missing_on_ground_near\":\"tile:-17,0\"") && !c3j.Contains("pick_up_with"),
            "검수4 중요3 (나): a co-broken record's share that did not come is ground-left (missing_on_ground_near without pick_up_with)");
        AIGroundPool.Credit(new List<DownLoss> { c3 }, -17f, 0f, D(("CopperOre", 5)), AIGraveRules.GroundPickupTiles);
        Program.Check(c3.Missing.Count == 0 && c3.Recovered["CopperOre"] == 5, "검수4 중요3 (나): its items picked up later near the tile are credited to it");
        // 중요3 (다): noted provisionally by this opening (a cut wait) it is taken again at the final note
        Program.Check(AIGroundPool.CoBroken(c3, null, true, false, -17, 0, goneAt, true) && !AIGroundPool.CoBroken(c3, null, true, false, -17, 0, goneAt, false),
            "검수4 중요3 (다): a record this opening noted at a cut gets its share again at the end; one noted by another opening does not");

        // 확인실기 9377b6a7 4항 (3820): old #2 still says WoodSword 3 on the ground (picked up already); a visit with room picks up nothing
        var o2 = Ground(2, 5f, -17, 0, D(("WoodSword", 3)), D(("WoodSword", 3)));
        var o3 = Ground(3, 6f, -17, 0, D(("Wood", 4)), D(("Wood", 4)));
        var vpool = AIGroundPool.At(new List<DownLoss> { o2, o3 }, -17, 0);
        Program.Check(AIGroundPool.VisitEmpty(vpool, 0, true) == 0 && AIDownLossRules.GroundLeft(o2), "확인실기: a full-bag visit keeps the ground notes");
        Program.Check(AIGroundPool.VisitEmpty(vpool, 1, false) == 0 && AIDownLossRules.GroundLeft(o3), "확인실기: a visit that picked something up keeps what still lies there");
        int clr = AIGroundPool.VisitEmpty(vpool, 0, false);
        string jo = AIDownLossRules.Json(new List<DownLoss> { o2, o3 }, 50f, x => x);
        Program.Check(clr == 2 && !AIDownLossRules.GroundLeft(o2) && !AIDownLossRules.GroundLeft(o3) && !jo.Contains("pick_up_with") && !jo.Contains("missing_on_ground_near") && jo.Contains("\"missing\":{\"WoodSword\":3}")
            && AIGroundPool.At(new List<DownLoss> { o2, o3 }, -17, 0).Count == 0,
            "확인실기: room and nothing picked up — the place's ground notes go after that one visit (missing stays as not come): " + jo);
        string gt = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIGoalText.cs"));
        Program.Check(gt.Contains("g.kind == GoalKind.Grave && g.groundVisit ? $\"바닥에 남은 내 물건 줍기") && gt.IndexOf("g.groundVisit") < gt.IndexOf("내 무덤 열기")
            && File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIGrave.cs")).Contains("g.groundVisit = true;"),
            "확인실기: the ground visit's goal text says '바닥에 남은 내 물건 줍기' (not '내 무덤 열기 — 가서 휘둘러 맞힘')");
    }
}
