// 가방상자 실기 4판 (bagfix3 7b11756e, 2026-11-11, analysis-4.md): on the actual AIInventoryMenu / AIInventory.
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    // 결함 4 (walled t1132.8 'kept entry withheld after 6 empty looks' → t1153.6 one explore → t1160.1 the entry kept again, 5 more
    // program closes): a body action between the looks set the kept loops back to 0 while the hold went on
    static void Bagfix5KeptBody()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds(); b[9] = Item(ObjectID.Wood, 10); Remember(new int2(3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10 }); AIPlayerSpikeMod.Lines.Clear();
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        UnityEngine.Time.realtimeSinceStartup = 2747f;
        int offered = 0;
        for (int i = 0; i < 12; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            var enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"); if (enter == null) break;
            offered++; Go(w, p, enter); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        Check(offered == MenuRepeatHold.KeptLoops, $"실기4 결함 4: setup — the kept entry is withheld after {offered} empty looks");
        AIInventoryMenu.BodyAction();   // one explore chosen (AIExpedition.Choosing)
        UnityEngine.Time.realtimeSinceStartup += 1f;
        Check(Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter") == null, "실기4 결함 4: a body action after the kept entry was withheld does not bring the entry back while the hold goes on");
        // a body action before the kept loops are used up does not start them over either
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[9] = Item(ObjectID.Wood, 10); Remember(new int2(3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10 });
        offered = 0;
        for (int i = 0; i < 16; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            var enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"); if (enter == null) break;
            offered++; Go(w, p, enter); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
            if (i >= 3) AIInventoryMenu.BodyAction();
        }
        Check(offered == MenuRepeatHold.KeptLoops, $"실기4 결함 4: with a body action after each look of the hold the entry is still withheld after KeptLoops looks ({offered})");
        // the hold over (MaxSeconds): the entry is offered again and the count starts over
        UnityEngine.Time.realtimeSinceStartup += MenuRepeatHold.MaxSeconds + 1f;
        Check(Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter") != null, "실기4 결함 4: after the hold ends the entry is offered again");
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
    // 결함 5 (3d t1165-1285: 175 of 210 decisions inside the bag menu, 'chest:-47,13 → 뒤로' 70 + 69 times): a take goal naming a
    // chest with no known way
    static void Bagfix5GoalChestNoWay()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds(); Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 4)); Remember(new int2(-3, 0), false, 60, 30, (ObjectID.Wood, 1)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        UnityEngine.Time.realtimeSinceStartup = 3747f; AIApproach.TestNoRoute = true;
        try
        {
            // (b) the goal's chest says the fact on its own line
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
            var chests = AIInventoryMenu.Candidates(w, p, o, "");
            var goalLine = Pick(chests, "chest:3:0"); var otherLine = Pick(chests, "chest:-3:0");
            Check(goalLine != null && goalLine.desc.Contains("현재 목표 상자") && goalLine.desc.Contains("아는 길 없음") && otherLine != null && !otherLine.desc.Contains("아는 길 없음"),
                "실기4 결함 5b: the goal's chest line says no way to it is known (the other chests' lines as before) — " + Line(chests));
            // (c) into the leafless chest step and back, again and again: the program closes the menu after MaxNavsWithoutLeaf
            int navs = 2;
            for (int i = 0; i < 20 && AIInventoryMenu.Active; i++)
            {
                var step = AIInventoryMenu.Candidates(w, p, o, "");
                Go(w, p, Pick(step, "chest:3:0") ?? Pick(step, "back")); navs++;
            }
            Check(!AIInventoryMenu.Active && navs <= 2 + ListBrowseMemory.MaxNavsWithoutLeaf + 2, $"실기4 결함 5c: going into the chest step that offers nothing and back is counted — the menu is closed after {navs} decisions");
            // (a) the entry is not kept as the goal's way: after RepeatLimit empty looks it is withheld (the repeat hold's own rule)
            AIInventoryMenu.Reset(); SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
            int offered = 0;
            for (int i = 0; i < 12; i++)
            {
                UnityEngine.Time.realtimeSinceStartup += 1f;
                var enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"); if (enter == null) break;
                offered++; Go(w, p, enter); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
            }
            Check(offered == ListBrowseMemory.RepeatLimit, $"실기4 결함 5a: a take goal whose chest has no known way does not keep the entry as the goal's way (withheld after {offered} empty looks)");
        }
        finally { AIApproach.TestNoRoute = false; }
        // with a way: the line has no such fact and the entry is kept as before
        AIInventoryMenu.Reset(); SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        var withWay = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chest:3:0");
        Check(withWay != null && withWay.desc.Contains("현재 목표 상자") && !withWay.desc.Contains("아는 길 없음"), "실기4 결함 5b: with a known way the goal's chest line is as before — " + withWay?.desc);
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
    // 검수 2 재검수 작은 것 2: the direct store errand of a goal chest that has no room (seen, or remembered full) is not offered again
    static void Bagfix5FullGoalChest()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds(); b[9] = Item(ObjectID.Wood, 10);
        var full = new (ObjectID, int)[36]; for (int i = 0; i < 36; i++) full[i] = (ObjectID.IronSword, 1);
        TreeChest(w, 43, new int2(1, 0), full); Remember(new int2(1, 0), false, 60, 0, (ObjectID.IronSword, 36)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "chest:1,0" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        UnityEngine.Time.realtimeSinceStartup = 4747f;
        for (int i = 0; i < 3; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        UnityEngine.Time.realtimeSinceStartup += 1f;
        var root = AIInventoryMenu.Candidates(w, p, o, "");
        Check(Pick(root, "enter") != null && !root.Exists(c => c.inventory != null && c.inventory.mode == "errand_store"), "실기4 작은 것: a goal chest in view with no room gets no direct store errand beside the kept entry — " + Line(root));
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
    // 결함 6 (3c: chest (-47,13) with walls on all eight tiles round it — '설 수 있는 아는 칸이 없음', no dig tried): a chest with
    // no walkable tile round it is reached through one of the walls round it — the errand is offered with its way, and its walk
    // digs that wall away (TunnelSkill, target wall)
    static void Bagfix5WalledChest()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds(); Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 5)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 5, where = "chest:3,0" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) }; var memory = AIBase.OwnChests().Find(m => m.tile.x == 3);
        AICraft.TestNoStands = true; AICraft.TestWallStands = null; AIBase.TestOutOfView = true;
        try
        {
            AIInventory.ErrandRoute(w, p, memory, out int none);
            Check(none < 0, "실기4 결함 6: setup — no walkable tile and no known wall round the chest: no way");
            AICraft.TestWallStands = new List<int2> { new int2(2, 0), new int2(3, 1) }; AIApproach.TestWalls = 1;
            string route = AIInventory.ErrandRoute(w, p, memory, out int steps);
            Check(steps >= 0 && route.Contains("부술"), "실기4 결함 6: a chest closed in by walls has a way through a wall round it — " + route);
            // read by reflection so the checks fail (not just do not compile) before the fix
            var chestStands = typeof(AIInventory).GetMethod("ChestStands", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            List<int2> Stands(out bool isWall) { isWall = false; if (chestStands == null) return new List<int2>(); var a = new object[] { w, p, memory, false }; var r = (List<int2>)chestStands.Invoke(null, a); isWall = (bool)a[3]; return r; }
            var stands = Stands(out bool wall);
            Check(wall && stands.Count == 2 && stands[0].Equals(new int2(2, 0)), "실기4 결함 6: its stands are the wall tiles round it (marked as walls)");
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chest:3:0"));
            var item = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chestitem:" + (int)ObjectID.Wood);
            Check(item != null, "실기4 결함 6: the chest step offers its items (the errand has a way) — " + Line(AIInventoryMenu.Candidates(w, p, o, "")));
            if (item != null)
            {
                Go(w, p, item); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "quantity:5"));
                var leaf = AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
                Check(leaf != null && leaf.desc.Contains("부술"), "실기4 결함 6: the take leaf says the way with the wall to break — " + leaf?.desc);
                if (leaf != null)
                {
                    TunnelSkill.LastWall = false; TunnelSkill.LastTarget = default; Run(w, p, leaf);
                    Check(TunnelSkill.LastWall && TunnelSkill.LastTarget.Equals(new int2(2, 0)), $"실기4 결함 6: the errand's walk targets that wall as a wall to dig away (target {TunnelSkill.LastTarget.x},{TunnelSkill.LastTarget.y}, wall {TunnelSkill.LastWall})");
                }
            }
            // a chest with a walkable tile round it: as before (no wall target)
            AIInventoryMenu.Reset(); AICraft.TestNoStands = false;
            var plain = Stands(out wall);
            Check(chestStands != null && plain.Count > 0 && !wall, "실기4 결함 6: a chest with a walkable tile round it keeps its walkable stands");
        }
        finally { AICraft.TestNoStands = false; AICraft.TestWallStands = null; AIBase.TestOutOfView = false; AIApproach.TestWalls = 0; }
    }
    // 실기5 고칠 것 4 (e5 #42 '보관 IronHelm chest:-37,4', 3b #66: no store choice among 13, the store five decisions behind the
    // entries): a store / take goal naming its chest gets the chest's errand from the first decision, before the menu entry
    static void Bagfix5DirectFromStart()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[9] = Item(ObjectID.IronSword); Remember(new int2(3, 0), false, 60, 30); Remember(new int2(-3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.IronSword, count = 1, where = "chest:3,0" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        UnityEngine.Time.realtimeSinceStartup = 5747f;
        var isDirect = typeof(AIInventoryMenu).GetMethod("IsGoalChestDirect");   // read by reflection so the checks fail (not just do not compile) before the fix
        System.Func<AICandidate, bool> direct = c => isDirect != null && (bool)isDirect.Invoke(null, new object[] { c });
        var root = AIInventoryMenu.Candidates(w, p, o, "");
        Check(root.Count > 0 && direct(root[0]) && root[0].inventory.mode == "errand_store" && root[0].inventory.count == 1 && root[0].progress && root[0].desc.Contains("현재 목표 바로 실행") && root[0].desc.Contains("chest:3,0") && Pick(root, "enter") != null,
            "실기5 고칠 것 4: a store goal naming its chest gets the chest's store errand at the first decision, before the menu entry — " + Line(root));
        Check(root.Count > 0 && AIInventoryMenu.Stale(w, p, root[0]) == null, "실기5 고칠 것 4: the leaf is current (it can be chosen)");
        // take: the remembered amount up to the remainder
        (w, p, b) = Setup(); AIBase.ClearNeeds(); Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 4)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
        root = AIInventoryMenu.Candidates(w, p, o, "");
        Check(root.Count > 0 && direct(root[0]) && root[0].inventory.mode == "errand_take" && root[0].inventory.count == 2, "실기5 고칠 것 4: a take goal naming its chest gets the take errand at the first decision — " + Line(root));
        // the entry held after three empty looks: the leaf stays, once
        for (int i = 0; i < 4; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            var enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"); if (enter == null) break;
            Go(w, p, enter); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        UnityEngine.Time.realtimeSinceStartup += 1f;
        root = AIInventoryMenu.Candidates(w, p, o, "");
        Check(root.FindAll(c => direct(c)).Count == 1 && root.FindAll(c => c.inventory != null).Count == 1, "실기5 고칠 것 4: under the repeat hold the leaf is still offered, once — " + Line(root));
        // none: no known way; a goal naming no chest; a chest with no room; a hold goal (as before: beside the kept entry only)
        AIInventoryMenu.Reset(); SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
        AIApproach.TestNoRoute = true;
        try { root = AIInventoryMenu.Candidates(w, p, o, ""); Check(isDirect != null && !root.Exists(c => direct(c)) && Pick(root, "enter") != null, "실기5 고칠 것 4: a goal chest with no known way gets no direct errand (the entry as before) — " + Line(root)); }
        finally { AIApproach.TestNoRoute = false; }
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[9] = Item(ObjectID.Wood, 10); Remember(new int2(3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10 });
        root = AIInventoryMenu.Candidates(w, p, o, "");
        Check(isDirect != null && root.Count == 1 && Pick(root, "enter") != null, "실기5 고칠 것 4: a store goal naming no chest is as before (the entry only) — " + Line(root));
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[9] = Item(ObjectID.Wood, 10);
        var full = new (ObjectID, int)[36]; for (int i = 0; i < 36; i++) full[i] = (ObjectID.IronSword, 1);
        TreeChest(w, 44, new int2(1, 0), full); Remember(new int2(1, 0), false, 60, 0, (ObjectID.IronSword, 36)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "chest:1,0" });
        root = AIInventoryMenu.Candidates(w, p, o, "");
        Check(isDirect != null && !root.Exists(c => direct(c)), "실기5 고칠 것 4: a goal chest with no room gets no direct errand — " + Line(root));
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[16] = Item(ObjectID.IronSword); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.IronSword, count = 1, where = "hand" });
        root = AIInventoryMenu.Candidates(w, p, o, "");
        Check(isDirect != null && root.Count == 1 && Pick(root, "enter") != null, "실기5 고칠 것 4: a hold goal is as before (no direct leaf at the first decision) — " + Line(root));
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
    // 실기5 고칠 것 6 (noway #286: only the leaf of chest (-47,4) said it was outside the goal's place; #564: under where=area the
    // area's chest W had no no-way words; the entry said 'Wood … 기억한 상자 1곳에 있음' of a chest with no way)
    static void Bagfix5PlaceMarks()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 4)); Remember(new int2(-3, 0), false, 60, 30, (ObjectID.Wood, 1)); Remember(new int2(5, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        var step = AIInventoryMenu.Candidates(w, p, o, "");
        string goalLine = Pick(step, "chest:3:0")?.desc ?? "", a = Pick(step, "chest:-3:0")?.desc ?? "", c5 = Pick(step, "chest:5:0")?.desc ?? "";
        Check(!goalLine.Contains("목표 장소 밖") && a.Contains("목표 장소 밖") && c5.Contains("목표 장소 밖"), "실기5 고칠 것 6 (나): under a take goal naming chest:3,0 the other chests' lines say they are outside the goal's place — " + Line(step));
        Check((a.Contains("목표 진척에 안 셈") ? 1 : 0) + (c5.Contains("목표 진척에 안 셈") ? 1 : 0) == 1, "실기5 고칠 것 6 (나): what that means is said once in the step, not on every line");
        // an area goal: the chest inside the area says so, and that no way to it is known
        AIInventoryMenu.Reset(); b[9] = Item(ObjectID.Wood, 5);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 5, where = "area:2,-1,3" });
        AIApproach.TestNoRoute = true;
        try
        {
            var enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
            Go(w, p, enter); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "category:재료·기타"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:9")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "operation:store"));
            step = AIInventoryMenu.Candidates(w, p, o, "");
            string inArea = Pick(step, "chest:3:0")?.desc ?? "", outArea = Pick(step, "chest:-3:0")?.desc ?? "";
            Check(inArea.Contains("목표 구역 안") && inArea.Contains("아는 길 없음") && outArea.Contains("목표 장소 밖") && !outArea.Contains("목표 구역 안"), "실기5 고칠 것 6 (가): under a store goal naming an area the area's chest line says it is in the goal's area and that no way to it is known — " + Line(step));
            // (다) the entry: the one chest remembered to hold the goal item has no known way
            AIInventoryMenu.Reset(); SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
            enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
            Check(enter != null && enter.desc.Contains("기억한 상자 1곳에 있음(그 상자로 가는 아는 길 없음)"), "실기5 고칠 것 6 (다): the entry says the one chest holding the goal item has no known way — " + enter?.desc);
        }
        finally { AIApproach.TestNoRoute = false; }
        AIInventoryMenu.Reset();
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        step = AIInventoryMenu.Candidates(w, p, o, "");
        Check(!(Pick(step, "chest:3:0")?.desc ?? "").Contains("아는 길 없음"), "실기5 고칠 것 6: with a known way no line says otherwise");
        // no goal place: no marks. And the size: 40 chests under a chest goal — each other line grows by the short mark only
        AIInventoryMenu.Reset(); SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2 });
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        step = AIInventoryMenu.Candidates(w, p, o, "");
        Check(!step.Exists(c => c.desc.Contains("목표 장소 밖") || c.desc.Contains("목표 구역 안")), "실기5 고칠 것 6: a goal naming no place marks no chest line");
        for (int i = 0; i < 37; i++) Remember(new int2(10 + 2 * i, 4), false, 60, 30);
        int Len() { AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests")); int n = 0; foreach (var c in AIInventoryMenu.Candidates(w, p, o, "")) n += c.desc.Length; return n; }
        int plain = Len(); SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" }); int marked = Len();
        System.Console.WriteLine($"INFO 실기5 고칠 것 6: 40-chest step text {plain} -> {marked} chars (+{marked - plain})");
        Check(marked - plain <= 40 * 10 + 80, $"실기5 고칠 것 6: a 40-chest step grows by the short marks only ({plain} → {marked} characters)");
    }
}
