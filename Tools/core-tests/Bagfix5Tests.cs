// BF5 — 가방상자 실기 4판 (bagfix3 7b11756e, 2026-11-11, work/2026-11/2026-11-10-가방상자-실기2/analysis-4.md): the Unity-free
// rules and the wiring of the fixes. The direct inventory rows run in Tools/inventory-menu-tests (DirectRowCases), the life page in
// Tools/life-craft-tests (Bagfix5Life*).
using System;
using System.IO;

public static class Bagfix5Tests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i, StringComparison.Ordinal); return j < 0 ? "" : s.Substring(i, j - i); }
    public static void Run()
    {
        LifeResultAttribution();
        ConnectDown8();
        RecoverySlot9();
        PlaceArea3();
        FullVerdictEdge();
        AreaMemoryLasting();
        BodyDidSomething();
        DirectLeads();
    }

    // 실기5 고칠 것 4: the goal chest's direct errand leads the choice list (wiring; the errand itself runs in
    // Tools/inventory-menu-tests DirectFirstSupply)
    static void DirectLeads()
    {
        string loop = Src("AIBrain.Loop.cs"), menu = Src("AIInventoryMenu.cs");
        int add = loop.IndexOf("ordinary.Add(first);", StringComparison.Ordinal), lead = loop.IndexOf("AIFieldChoices.LeadAfterCombat(ordinary, AIInventoryMenu.IsGoalChestDirect,", StringComparison.Ordinal),
            done = loop.IndexOf("return ordinary;", add < 0 ? 0 : add, StringComparison.Ordinal);
        int last = loop.IndexOf("AIFieldChoices.LeadAfterCombat(candidates, AIInventoryMenu.IsGoalChestDirect,", StringComparison.Ordinal), exits = loop.IndexOf("AIFieldChoices.ExitsFirst(candidates,", StringComparison.Ordinal);
        Program.Check(add > 0 && lead > add && done > lead && last > 0 && exits > last && loop.Contains("|| c.kind == \"continue\" || AIInventoryMenu.IsGoalChestDirect(c));"),
            "BF5 B4a. wiring: the goal chest's direct errand is led (after the combat options) where it is added and again just before the exits are placed, and the exits stay behind it");
        // 검수 B-1: the order on real lists with the build's own predicates — combat options or none × a waiting corridor run's exits or none
        Func<string[], string> order = kinds =>
        {
            var rows = new System.Collections.Generic.List<(string kind, string key)>();
            foreach (var k in kinds) rows.Add(k == "exit" ? ("travel_turn", "travel:turn:1") : k == "restart" ? ("explore", "travel:restart:1:0,1") : k == "leaf" ? ("inventory", "LEAF") : (k, k));
            Func<(string kind, string key), bool> isLeaf = r => r.key == "LEAF", isCombat = r => AIFieldChoices.IsCombat(r.kind, r.key);
            AIFieldChoices.LeadAfterCombat(rows, isLeaf, isCombat);
            AIFieldChoices.ExitsFirst(rows, r => AIFieldChoices.IsExitChoice(r.kind, r.key), r => isCombat(r) || r.kind == "continue" || isLeaf(r));
            return string.Join(" ", rows.ConvertAll(r => r.key == "LEAF" ? "leaf" : r.kind == "travel_turn" ? "exit" : r.key.StartsWith("travel:restart") ? "restart" : r.kind));
        };
        string a1 = order(new[] { "away", "retreat", "continue", "eat", "exit", "exit", "explore", "wait", "leaf" }),
            a2 = order(new[] { "continue", "eat", "exit", "restart", "wait", "leaf" }),
            a3 = order(new[] { "retreat", "continue", "eat", "explore", "wait", "leaf" }),
            a4 = order(new[] { "life", "explore", "explore", "wait", "leaf" });
        Program.Check(a1 == "away retreat leaf continue exit exit eat explore wait", "BF5 B4c. safety rows, the leaf, continue, the exits and the rest — " + a1);
        Program.Check(a2 == "leaf continue exit restart eat wait", "BF5 B4d. no combat, a waiting corridor run: the leaf first, continue, the exits, the rest — " + a2);
        Program.Check(a3 == "retreat leaf continue eat explore wait", "BF5 B4e. without exits the leaf follows retreat — " + a3);
        // 검수 작은 것 5: a direct errand that failed on its way ('가지 못함' — no memory change) led the next decision again. The
        // failure memory reads it by its chest's cell (the walk failures the entrance notes there): the goal chest named, it is never
        // left out — its failures are said; another chest's errand has none; 45 s on, none
        var me = new WayMemoryTests.Me(); var mem = new AIWayMemory();
        void Walk(float t) { me.T = t; mem.Note(WayPlace.Tile(3, 0, 0f, false, "inventory:errand_store:3,0:5:0:9:1"), WayReason.Failed, WayNotes.Shape("기억한 상자 chest:3,0로 가지 못함: 길 막힘"), new WayEvidence { Blocks = "기억한 상자 chest:3,0로 가지 못함: 길 막힘" }, 1, "실패: 길 막힘", t, me.Unix); }
        WayVerdict Ask(string key, float t) { me.T = t; return mem.AskChoice(WayChooser.Named, new WayChoiceAsk { Kind = "inventory", Key = key, HasTile = WayNotes.ErrandChestTile(key, out int x, out int y), X = x, Y = y }, me); }
        Walk(100f); var once = Ask("inventory:errand_store:3,0:5:0:9:1", 101f); string onceNote = mem.ChoiceNote(once.Rec, WayChooser.Named, me.Unix);
        Walk(102f); var twice = Ask("inventory:errand_store:3,0:5:0:9:1", 103f); var later = Ask("inventory:errand_store:3,0:5:0:9:1", 148f); var other = Ask("inventory:errand_store:5,0:5:0:9:1", 103f);
        Program.Check(typeof(AICandidateAssembler).GetMethod("FailNote") == null && once.Kind == WayVerdictKind.UseWithFact && onceNote.Contains("실패 1회")
                      && twice.Kind == WayVerdictKind.UseWithFact && twice.Rec.Count == 2 && later.Kind == WayVerdictKind.Use && other.Kind == WayVerdictKind.Use,
            "BF5 B4g. the direct errand on the failure memory: its chest's walk failures said after one and after two (named: never left out), none 45 s on or for another chest");
        string named = "AIWayLayer.Choices.AskNamed(first.kind, first.key);";
        Program.Check(loop.Contains(named) && loop.IndexOf(named, StringComparison.Ordinal) < loop.IndexOf("ordinary.Add(first);", StringComparison.Ordinal) && !loop.Contains("goal chest direct errand left out"),
            "BF5 B4h. wiring: the choice surface asks the failure memory for the direct errand as named (never left out) before it is added");
        Program.Check(a4 == "leaf life explore explore wait", "BF5 B4f. corridor starts only (e5 #42): the leaf is the first choice — " + a4);
        string first = Between(menu, "internal static AICandidate GoalChestFirst(", "private static ObjectID GoalItem()"),
            direct = Between(menu, "private static AICandidate GoalChestDirect(", "public static bool IsGoalChestDirect(");
        string surface = Between(loop, "private static List<AICandidate> InventoryChoiceSurface(", "return ordinary;\n    }\n");
        Program.Check(first.Contains("if (!Readable(world, player)) return null;") && first.Contains("var direct = GoalChestDirect(world, player, observation, currentKey, blocks);") && first.Contains("if (direct != null) direct.goalChestDirect = true;")
            && menu.Split(new[] { "GoalChestDirect(world, player, observation, currentKey, blocks)" }, StringSplitOptions.None).Length == 2
            && direct.Contains("if (direct == null) direct = ScriptChestErrand(world, player, observation, currentKey, blocks: blocks);")
            && menu.Contains("public static bool IsGoalChestDirect(AICandidate c) => c != null && c.goalChestDirect && c.inventory != null && AIInventory.Errand(c.inventory.mode);")
            && surface.Contains("first = AIInventoryMenu.GoalChestFirst(server, player, observation, AIBody.Current?.Key ?? \"\", _buildingJob?.ChestBlocks);")
            && surface.Split(new[] { "AIInventoryMenu.GoalChestFirst(" }, StringSplitOptions.None).Length == 2 && !surface.Contains("ScriptChestErrand(")
            && surface.IndexOf("ordinary.RemoveAll(", StringComparison.Ordinal) < surface.IndexOf("AIInventoryMenu.GoalChestFirst(", StringComparison.Ordinal),
            "BF5 B4b. wiring: the first supply is asked once by the build after the inventory row filter and marks what it gives (named or not); the mark, not the words, is the direct errand; ScriptChestErrand is reached through GoalChestDirect, not the build");
    }

    // the gather/move list is gone: choosing, a build and an ended skill keep no list look memory
    static void BodyDidSomething()
    {
        string exp = Src("AIExpedition.cs");
        Program.Check(!exp.Contains("BodyDid(") && !exp.Contains("BodyActionWatch") && !exp.Contains(".BodyAction()") && !exp.Contains("BodyBefore") && !exp.Contains("s.Browse"),
            "BF5 A3e. wiring: the expedition keeps no list look memory (no BodyDid / BodyActionWatch / BodyBefore / Browse)");
    }

    // A critter's tile seen in the area must not stay in the area memory as an object once out of view.
    static void AreaMemoryLasting()
    {
        var m = typeof(AIPlaces).GetMethod("LastingObject");
        System.Func<bool, bool, bool> f = (o, c) => m != null && (bool)m.Invoke(null, new object[] { o, c });
        Program.Check(m != null && f(true, false) && !f(true, true) && !f(false, false), "BF5 R4a. the area memory keeps an object's tile, not a critter-only tile");
        // with the memory: such a tile seen in view is not remembered occupied once out of view
        var seen = new AIPlaces.AreaSeen(); seen.For((0, 0), 3f);
        seen.Note((1, 0), true, f(true, true), "YellowFirefly"); seen.Note((2, 0), true, f(true, false), "InventoryChest");
        Program.Check(m != null && !seen.Holds((1, 0), out _) && seen.Holds((2, 0), out string kind) && kind == "InventoryChest", "BF5 R4b. a firefly's tile is not kept as an object of the area; a chest's is");
    }

    // 검수 1 작은 것 3: '놓을 빈자리가 없음' made at the area's edge, part of the area beyond the look, was kept away from the area
    // as if the whole area had been seen full (no walk back into it until a filled tile was seen gone). Read by reflection.
    static void FullVerdictEdge()
    {
        var m = typeof(AIPlaces).GetMethod("FullVerdictLasts");
        Program.Check(m != null && (bool)m.Invoke(null, new object[] { false }) && !(bool)m.Invoke(null, new object[] { true }), "BF5 R3a. the in-area 'no spot' verdict lasts away from the area only when the whole area lay within the look");
        // the part beyond the look: all of it objects (seen / remembered) = the whole area is accounted for; one tile there
        // that may be free = not
        var bf = typeof(AIPlaces).GetMethod("AreaBeyondLookFree");
        System.Func<System.Func<int, int, bool>, bool> free = occ => bf != null && (bool)bf.Invoke(null, new object[] { -41, 13, -38, 13, 3f, 5, occ });
        Program.Check(bf != null && !free((x, y) => true) && free((x, y) => false) && free((x, y) => !(x == -35 && y == 13)) && !free((x, y) => x == -35),
            "BF5 R3c. from the west edge of (-38,13) radius 3 (look 5) only the tile (-35,13) lies beyond the look: the verdict lasts when that tile holds an object, not when it may be free");
        string p = Src("AIPlaces.cs");
        Program.Check(p.Contains("AIPlaceSpot.SearchR, (x, y) => s.Area.Holds((x, y), out _)))) { s.FullWhy = s.LastWhy.Detail; s.FullKey = fullKey; s.FullFilled = filled; } else s.FullWhy = \"\";"), "BF5 R3b. wiring: a verdict made with part of the area beyond the look is not kept (and clears an older one)");
    }

    // 결함 3 (placefull t1423-1480, (-38,13) radius 3: 24 own chests out of view read as free — "빈 칸 29곳 중 가까운 6곳에 아는 길이
    // 없음" 72 times, PREP unsliced=6 on every build). The rules are read by reflection so this fails before the fix.
    static void PlaceArea3()
    {
        var seenType = Type.GetType("AIPlaces+AreaSeen");
        var keep = typeof(AIPlaces).GetMethod("KeepFull"); var reuse = typeof(AIPlaces).GetMethod("ReuseNoWalk");
        Program.Check(seenType != null && keep != null && reuse != null, "BF5 3a. the area memory and its two rules exist");
        if (seenType == null || keep == null || reuse == null) return;
        object seen = Activator.CreateInstance(seenType);
        Action<int, int, float> area = (x, y, r) => seenType.GetMethod("For").Invoke(seen, new object[] { (x, y), r });
        Action<int, int, bool, bool, string> note = (x, y, view, occ, kind) => seenType.GetMethod("Note").Invoke(seen, new object[] { (x, y), view, occ, kind });
        Func<int, int, string> holds = (x, y) => { var a = new object[] { (x, y), null }; return (bool)seenType.GetMethod("Holds").Invoke(seen, a) ? (string)a[1] : null; };
        area(-38, 13, 3f);
        // standing in the area: 24 chests seen
        int n = 0;
        for (int dx = -3; dx <= 3; dx++) for (int dy = -3; dy <= 3; dy++) if (Math.Sqrt(dx * dx + dy * dy) <= 3f) { bool chest = n < 24; n++; note(-38 + dx, 13 + dy, true, chest, chest ? "InventoryChest" : null); }
        Program.Check(n == 29 && (int)seenType.GetProperty("Count").GetValue(seen) == 24, "BF5 3b. in view the area's 24 occupied tiles of 29 are noted");
        // away from it: nothing of it is in view and the object list holds none — the memory still says occupied
        int still = 0;
        for (int dx = -3; dx <= 3; dx++) for (int dy = -3; dy <= 3; dy++) if (Math.Sqrt(dx * dx + dy * dy) <= 3f) { note(-38 + dx, 13 + dy, false, false, null); if (holds(-38 + dx, 13 + dy) == "InventoryChest") still++; }
        Program.Check(still == 24, "BF5 3c. out of view the tiles stay as last seen (24 chests, not 0)");
        // the walk-in stands with the remembered tiles counted as objects: the 5 free tiles at most, never a chest tile
        Func<int, int, bool> free = (x, y) => holds(x, y) == null;
        var stands = AIPlaces.AreaGoStands((-32, 29), -32f, 29f, (-38, 13), 3f, free, (x, y) => true, out int freeTiles, out _, out _, out _, 24);
        Program.Check(freeTiles == 5 && stands.TrueForAll(p => holds(p.x, p.y) == null), $"BF5 3d. with the memory the area has 5 free tiles (not 29) and no stand on a remembered chest ({freeTiles}, {stands.Count} stands)");
        // seen again with the object gone: forgotten; another area: nothing of the last one
        note(-38, 13, true, false, null);
        Program.Check(holds(-38, 13) == null, "BF5 3e. a tile seen empty again is no longer remembered as occupied");
        area(0, 0, 3f);
        Program.Check((int)seenType.GetProperty("Count").GetValue(seen) == 0, "BF5 3f. another area starts with no memory");
        Func<bool, int, int, bool> kf = (a, b, c) => (bool)keep.Invoke(null, new object[] { a, b, c });
        Program.Check(kf(true, 24, 24) && kf(true, 24, 25) && !kf(true, 24, 23) && !kf(false, 24, 24), "BF5 3g. the in-area 'no spot' verdict stays while at least as many tiles are filled (seen + remembered), and goes when one is gone");
        Func<bool, float, int, bool> ru = (a, b, c) => (bool)reuse.Invoke(null, new object[] { a, b, c });
        Program.Check(ru(true, 0.55f, 0) && ru(true, 9.9f, 2) && !ru(true, 10.1f, 0) && !ru(true, 1f, 3) && !ru(false, 1f, 0), "BF5 3h. a walk-in that found no way is not planned again for the same stands within 10 s and 2 tiles");
        string p = Src("AIPlaces.cs");
        Program.Check(p.Contains("seen.Note((p.x, p.y), inView, AIPlaces.LastingObject(occupied, AIObjects.CritterOnly(player, p)), k);") && p.Contains("if (seen.Holds((p.x, p.y), out k) || known.TryGetValue(p, out k)) { occupied = true; occ.Add(p);")
            && p.Contains("if (AIPlaces.KeepFull(true, s.FullFilled, filledNow)) { s.LastWhy = new PlaceNoChoiceFact(false, PlaceNoChoiceKind.NoSpot, s.FullWhy);") && p.Contains("{ s.FullWhy = s.LastWhy.Detail; s.FullKey = fullKey; s.FullFilled = filled; }")
            && p.Contains("if (AIPlaces.ReuseNoWalk(st.NoWalkAsk == ask.ToString(), nowT - st.NoWalkAt,"),
            "BF5 3i. wiring: the area count reads the memory for tiles out of view, the full verdict is kept away from the area, and a failed walk-in is reused");
    }

    // 결함 9 (정비 B: bag 13 → 11, C: 14 → 10): the recovered item went to the first empty main slot, not the slot it came from.
    // Read by reflection so this fails before the fix.
    static void RecoverySlot9()
    {
        var rule = Type.GetType("AIMaintenanceRules")?.GetMethod("RecoverySlot");
        Func<int, bool, bool, bool, int, int> slot = rule == null ? (Func<int, bool, bool, bool, int, int>)null : (s, main, empty, allows, first) => (int)rule.Invoke(null, new object[] { s, main, empty, allows, first });
        Program.Check(slot != null && slot(13, true, true, true, 11) == 13, "BF5 9a. the recovered item goes back to its own slot (13) when that is empty, not the first empty slot (11)");
        Program.Check(slot != null && slot(13, true, false, true, 11) == 11 && slot(13, true, true, false, 11) == 11 && slot(51, false, true, true, 11) == 11 && slot(-1, false, false, false, 11) == 11 && slot(13, true, false, true, -1) == -1,
            "BF5 9b. its own slot taken meanwhile, not allowed for it, or no main bag slot (a worn slot): the first fitting main slot as before (none: none)");
        string m = Src("AIMaintenance.cs").Replace("\r\n", "\n");
        string ms = Src("AIMaintenance.Salvage.cs").Replace("\r\n", "\n");
        string Body(string text, string signature)
        {
            int start = text.IndexOf(signature, StringComparison.Ordinal);
            int end = start < 0 ? -1 : text.IndexOf("\n    }\n", start, StringComparison.Ordinal);
            return end < 0 ? "" : text.Substring(start, end - start);
        }
        Program.Check(Body(m, "private static int RecoveryDestination(").Contains("AIMaintenanceRules.RecoverySlot(source, sourceMain,"), "BF5 9c. wiring: the maintenance recovery destination asks the rule with the original slot");
        const string destination = "RecoveryDestination(world, player, request.SourceSlot, p.Current, out int room)";
        Program.Check(Body(m, "internal static AIInventoryMove Take(").Contains(destination) && Body(ms, "internal static bool ReturnTake(").Contains(destination),
            "BF5 9d. wiring: both recovery moves — the upgrade slot's (Take) and the salvage station's (ReturnTake) — ask the rule");
    }

    // 결함 8 (t143.6 health 0 at the connect → '쓰러짐(체력 0, 그때 하던 기술 없음) → 코어에서 다시 일어남' in #1~#73): a health of 0
    // read before the body was ever read alive is no down. The rule is read by reflection so this fails before the fix.
    static void ConnectDown8()
    {
        var rule = Type.GetType("AIDownWatch")?.GetMethod("Down");
        Func<int, bool, bool> down = rule == null ? (Func<int, bool, bool>)null : (hp, seen) => (bool)rule.Invoke(null, new object[] { hp, seen });
        Program.Check(down != null && !down(0, false) && down(0, true) && !down(102, true) && !down(102, false),
            "BF5 8a. health 0 is a down only after this body's health was read above 0 (the connect's unset 0 is none)");
        string loop = Src("AIBrain.Loop.cs");
        int alive = loop.IndexOf("if (hpNow > 0) _aliveBody = player;", StringComparison.Ordinal), gate = loop.IndexOf("else if (!AIDownWatch.Down(hpNow, _aliveBody == player)) return;", StringComparison.Ordinal), was = loop.IndexOf("if (!_wasDown)", StringComparison.Ordinal);
        Program.Check(alive > 0 && gate > alive && was > gate, "BF5 8b. wiring: the brain reads the rule before it marks a down (no down / stand-up line from the connect's 0)");
    }

    static void LifeResultAttribution()
    {
        const string reason = "상자에서 꺼내기 실패";
        var fact = new LifeResultFact("inventory", "take", true, 2, 2, 0, 0, 2, "", LifeResultOutcome.AllFailed, reason);
        var same = new LifeObsFact(fact, 42, 1000, 7);
        var nextRun = new LifeObsFact(fact, 43, 1010, 7);
        var nextGoal = new LifeObsFact(fact, 42, 1020, 8);
        ExecutionObsFact Execution(int currentRev)
            => new ExecutionObsFact(reason, "꺼내기", "chest:3,0", true, 7, "Wood 2개 꺼내기", 42, 1000,
                currentRev, -1, "", 0, "", null);
        Program.Check(AIReportObs.ExecutionField(Execution(7), same, s => s) == "\"execution_observation\":\"없음\","
            && AIReportObs.ExecutionField(Execution(7), nextRun, s => s) == "\"execution_observation\":\"상자에서 꺼내기 실패\","
            && AIReportObs.ExecutionField(Execution(7), nextGoal, s => s) == "\"execution_observation\":\"상자에서 꺼내기 실패\",",
            "BF5 7a. a life result suppresses only the execution with the same starting goal revision and run");
        const string prior = "\"execution_observation\":\"앞 목표 'Wood 2개 꺼내기' 실행 결과: 상자에서 꺼내기 실패\",";
        Program.Check(AIReportObs.ExecutionField(Execution(8), same, s => s) == prior
            && AIReportObs.ExecutionField(Execution(8), nextGoal, s => s) == prior
            && AIReportObs.LifeField(LifeObsFact.Empty, s => s) == "",
            "BF5 7b. a delayed result names its original goal and no menu-only life observation is emitted");
        string life = Src("AILife.cs"), brain = Src("AIBrain.cs");
        Program.Check(life.Contains("var binding = candidate.life.Copy();") && life.Contains("s.Runs[skill] = (binding, candidate.itemId);")
            && life.Contains("s.ResultRun = skill.Run;") && life.Contains("s.ResultGoalRev = binding.GoalRevision;")
            && brain.Contains("oldLife ? s.ObservationGoalText :") && brain.Contains("oldLife ? s.ObservationGoalRevision : -1"),
            "BF5 7c. life results use the start binding, and late failures keep the original goal in the failure ledger");
    }
}
