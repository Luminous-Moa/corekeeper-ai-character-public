// BF5 — 가방상자 실기 4판 (bagfix3 7b11756e, 2026-11-11, work/2026-11/2026-11-10-가방상자-실기2/analysis-4.md): the Unity-free
// rules and the wiring of the fixes. The menus run in Tools/inventory-menu-tests (Bagfix5*), the life page in
// Tools/life-craft-tests (Bagfix5Life*).
using System;
using System.IO;

public static class Bagfix5Tests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    public static void Run()
    {
        CloseNotice7();
        ConnectDown8();
        RecoverySlot9();
        PlaceArea3();
        KeptEndWords();
        FullVerdictEdge();
        AreaMemoryLasting();
        BodyDidSomething();
        DirectLeads();
    }

    // 실기5 고칠 것 4: the goal chest's direct errand leads the choice list (wiring; the leaf itself runs in
    // Tools/inventory-menu-tests Bagfix5DirectFromStart)
    static void DirectLeads()
    {
        string loop = Src("AIBrain.Loop.cs"), menu = Src("AIInventoryMenu.cs");
        int add = loop.IndexOf("ordinary.AddRange(menu);", StringComparison.Ordinal), lead = loop.IndexOf("AIFieldChoices.LeadAfterCombat(ordinary, AIInventoryMenu.IsGoalChestDirect,", StringComparison.Ordinal),
            val = loop.IndexOf("for (int i = 0; i < ordinary.Count; i++) ordinary[i].value = AIRequestText.Value(i);", add < 0 ? 0 : add, StringComparison.Ordinal);
        int last = loop.IndexOf("AIFieldChoices.LeadAfterCombat(candidates, AIInventoryMenu.IsGoalChestDirect,", StringComparison.Ordinal), exits = loop.IndexOf("AIFieldChoices.ExitsFirst(candidates,", StringComparison.Ordinal);
        Program.Check(add > 0 && lead > add && val > lead && last > 0 && exits > last && loop.Contains("|| c.kind == \"continue\" || AIInventoryMenu.IsGoalChestDirect(c));"),
            "BF5 B4a. wiring: the goal chest's direct errand is led (after the combat options) where the bag choices are added and again just before the exits are placed, and the exits stay behind it");
        // 검수 B-1: the order on real lists with the build's own predicates — combat options or none × a waiting corridor run's exits or none
        var leadRule = typeof(AIFieldChoices).GetMethod("LeadAfterCombat");
        Func<string[], string> order = kinds =>
        {
            var rows = new System.Collections.Generic.List<(string kind, string key)>();
            foreach (var k in kinds) rows.Add(k == "exit" ? ("travel_turn", "travel:turn:1") : k == "restart" ? ("explore", "travel:restart:1:0,1") : k == "leaf" ? ("inventory", "LEAF") : (k, k));
            Func<(string kind, string key), bool> isLeaf = r => r.key == "LEAF", isCombat = r => AIFieldChoices.IsCombat(r.kind, r.key);
            if (leadRule != null) leadRule.MakeGenericMethod(typeof((string kind, string key))).Invoke(null, new object[] { rows, isLeaf, isCombat });
            else { int i = rows.FindIndex(r => isLeaf(r)); if (i > 0) { var l = rows[i]; rows.RemoveAt(i); rows.Insert(0, l); } }   // the first fix (index 0), to show what fails
            AIFieldChoices.ExitsFirst(rows, r => AIFieldChoices.IsExitChoice(r.kind, r.key), r => isCombat(r) || r.kind == "continue" || leadRule != null && isLeaf(r));
            return string.Join(" ", rows.ConvertAll(r => r.key == "LEAF" ? "leaf" : r.kind == "travel_turn" ? "exit" : r.key.StartsWith("travel:restart") ? "restart" : r.kind));
        };
        string a1 = order(new[] { "attack", "retreat", "continue", "eat", "exit", "exit", "explore", "inventory_menu", "leaf" }),
            a2 = order(new[] { "continue", "eat", "exit", "restart", "inventory_menu", "leaf" }),
            a3 = order(new[] { "attack", "continue", "eat", "explore", "inventory_menu", "leaf" }),
            a4 = order(new[] { "life", "explore", "explore", "inventory_menu", "leaf" });
        Program.Check(a1 == "attack retreat leaf continue exit exit eat explore inventory_menu", "BF5 B4c. combat options and a waiting corridor run: combat, the leaf, continue, the exits, the rest — " + a1);
        Program.Check(a2 == "leaf continue exit restart eat inventory_menu", "BF5 B4d. no combat, a waiting corridor run: the leaf first, continue, the exits, the rest — " + a2);
        Program.Check(a3 == "attack leaf continue eat explore inventory_menu", "BF5 B4e. combat options, no exits: the leaf right after them — " + a3);
        // 검수 작은 것 5: a direct errand that failed on its way ('가지 못함' — no memory change) led the next decision again; the
        // recent-failure rule (left out after 2 same-reason failures in the window) did not see it. Read by reflection.
        var failNote = typeof(AICandidateAssembler).GetMethod("FailNote");
        var fails = new System.Collections.Generic.Dictionary<string, (int count, float last, string reason)>();
        Func<string, float, (string note, bool outNow)> fn = (key, now) => { if (failNote == null) return ("", false); var args = new object[] { fails, key, now, 30f, false }; string n = (string)failNote.Invoke(null, args); return (n, (bool)args[4]); };
        fails["inventory:errand_store:3,0:5:0:9:1"] = AICandidateAssembler.RecordFailure(false, default, 100f, "기억한 상자 chest:3,0로 가지 못함: 길 막힘", 30f);
        var once = fn("inventory:errand_store:3,0:5:0:9:1", 101f);
        fails["inventory:errand_store:3,0:5:0:9:1"] = AICandidateAssembler.RecordFailure(true, fails["inventory:errand_store:3,0:5:0:9:1"], 102f, "기억한 상자 chest:3,0로 가지 못함: 길 막힘", 30f);
        var twice = fn("inventory:errand_store:3,0:5:0:9:1", 103f); var later = fn("inventory:errand_store:3,0:5:0:9:1", 140f); var other = fn("inventory:errand_store:5,0:5:0:9:1", 103f);
        Program.Check(failNote != null && once.note.Contains("실패 1회") && !once.outNow && twice.outNow && !later.outNow && later.note == "" && other.note == "" && !other.outNow,
            "BF5 B4g. the direct errand takes the recent-failure rule: noted after one failure, left out after two same-reason failures, offered again when the window is over");
        Program.Check(loop.Contains("string failNote = AICandidateAssembler.FailNote(_fails, menu[i].key, Time.realtimeSinceStartup, FailMemorySeconds, out bool leaveOut);") && loop.IndexOf("if (leaveOut) {", StringComparison.Ordinal) < loop.IndexOf("ordinary.AddRange(menu);", StringComparison.Ordinal),
            "BF5 B4h. wiring: the choice surface asks it for the direct errand before the bag choices are added");
        Program.Check(a4 == "leaf life explore explore inventory_menu", "BF5 B4f. corridor starts only (e5 #42): the leaf is the first choice — " + a4);
        Program.Check(menu.Contains("var chestDirect = GoalChestDirect(world, player, observation, currentKey);") && menu.IndexOf("if (chestDirect != null) result.Add(chestDirect);", StringComparison.Ordinal) < menu.IndexOf("if (repeatHeld && !goalWay) return result;", StringComparison.Ordinal)
            && menu.Contains("if (goalWay && chestDirect == null) {"), "BF5 B4b. wiring: the bag menu offers it before the entry's hold is applied, and not twice beside a kept entry");
    }

    // 실기5 고칠 것 3 (noway: bag menu empty looks at t1011.4, 1016.2, 1025.8, 1098.0 … with a 0-cell corridor start between
    // them — '몸 행동 없이 3번' held only at t1108.1): a chosen action starts the empty looks over only once it did something.
    // The watch is read by reflection so this fails before the fix.
    static void BodyDidSomething()
    {
        var type = Type.GetType("BodyActionWatch");
        Program.Check(type != null, "BF5 A3a. the body action watch exists");
        if (type == null) return;
        object w = Activator.CreateInstance(type);
        // (the first form took rounded tiles: with it these calls throw, and the checks below fail)
        Func<string, object[], object> call = (name, args) => { try { return type.GetMethod(name).Invoke(w, args); } catch (Exception) { return false; } };
        Action<float, float> chosen = (x, y) => call("Chosen", new object[] { x, y });
        Func<float, float, bool> moved = (x, y) => (bool)call("Moved", new object[] { x, y });
        Func<bool, float, float, bool> ended = (d, x, y) => (bool)call("Ended", new object[] { d, x, y });
        // the live loop: three empty looks, a corridor start that halted after 0 cells and was stopped between each
        var m = new ListBrowseMemory(); float t = 0;
        for (int i = 0; i < 3; i++)
        {
            m.Opened(t += 1f, "A"); m.Closed(t += 0.5f);
            chosen(-46, 6);                                  // '북쪽 통로로 출발' chosen on (-46,6)
            if (moved(-46, 6)) m.BodyAction();               // the next build: still on (-46,6)
            if (ended(false, -46, 6)) m.BodyAction();        // '지금 동작 중단': the run ends cancelled, 0 cells
        }
        Program.Check(m.Repeated && m.EmptyCloses == 3, "BF5 A3b. an action that went nowhere and did not finish between the looks leaves the empty looks counted (3 in a row, " + m.EmptyCloses + ")");
        // an action that walked: the looks start over, once
        chosen(-46, 6);
        Program.Check(!moved(-46, 6) && moved(-46, 7) && !moved(-46, 8), "BF5 A3c. once the body is a tile from where the action was chosen the looks start over (once)");
        // an action that ended done without moving (a craft, a chest errand in reach): done counts; failed / stopped does not
        chosen(0, 0); bool done = ended(true, 0, 0); chosen(0, 0); bool failed = ended(false, 0, 0); chosen(0, 0); bool failedFar = ended(false, 3, 0);
        Program.Check(done && !failed && failedFar && !ended(true, 0, 0), "BF5 A3d. an action that ended done counts, a failed / stopped one only when the body moved; nothing waits after it ended");
        // 검수 작은 것 3: a body near a tile's border nudged over it has not moved a tile (the live run stood at y = 5.52)
        chosen(-45.99f, 5.52f);
        Program.Check(!moved(-45.99f, 5.49f) && !moved(-45.6f, 5.2f) && moved(-45.99f, 6.53f), "BF5 A3f. 'moved' is a tile's distance from where the action was chosen — a nudge over a tile border (y 5.52 → 5.49) is not, a step of one tile is");
        string exp = Src("AIExpedition.cs");
        // 검수 작은 것 2: choosing must not start the looks over by itself — in Choosing the only BodyDid is the one behind 'moved'
        int c0 = exp.IndexOf("public static void Choosing(", StringComparison.Ordinal), c1 = c0 < 0 ? -1 : exp.IndexOf("if (SameExploration(c) || !Travel(c)) return;", c0, StringComparison.Ordinal);
        string choosing = c0 >= 0 && c1 > c0 ? exp.Substring(c0, c1 - c0) : "";
        Program.Check(choosing != "" && choosing.Split(new[] { "BodyDid(" }, StringSplitOptions.None).Length - 1 == 1 && choosing.Contains("if (s.Body.Moved(at.x, at.z)) BodyDid(s);") && !choosing.Contains(".BodyAction()"),
            "BF5 A3g. wiring: Choosing itself never starts the looks over — its one BodyDid is behind 'the waiting action moved' (an unconditional one is the old behaviour)");
        Program.Check(exp.Contains("if (s.Body.Moved(at.x, at.z)) BodyDid(s);") && exp.Contains("s.Body.Chosen(at.x, at.z); s.BodyBefore = AIBody.Current;")
            && exp.Contains("private static void BodyDid(State s) { s.Browse.BodyAction(); AIInventoryMenu.BodyAction(); AILife.BodyAction(); }")
            && exp.Contains("if (ReferenceEquals(skill, s.BodyBefore)) s.BodyBefore = null;") && exp.Contains("else if (s.Body.Ended(skill.Status == SkillStatus.Done,")
            && exp.Contains("if (s.Server != null && s.Body.Moved(s.LastX, s.LastY)) BodyDid(s);")
            && exp.Split(new[] { ".BodyAction()" }, StringSplitOptions.None).Length - 1 == 3,
            "BF5 A3e. wiring: choosing an action only makes it wait; the three lists' looks (gather / move list, bag menu, life list) start over together when it moved (at the choice, at a build) or ended done — the replaced action's end is not the new one's");
    }

    // 검수 1 작은 것 4: a critter's tile or a stuck-walk mark seen in the area stayed in the area memory as an object once out of
    // view ('물건으로 찬 칸' one too many, a stand lost). Read by reflection.
    static void AreaMemoryLasting()
    {
        var m = typeof(AIPlaces).GetMethod("LastingObject");
        System.Func<bool, bool, bool, bool> f = (o, c, st) => m != null && (bool)m.Invoke(null, new object[] { o, c, st });
        Program.Check(m != null && f(true, false, false) && !f(true, true, false) && !f(true, false, true) && !f(false, false, false), "BF5 R4a. the area memory keeps an object's tile, not a critter-only tile nor a stuck-mark-only tile");
        // with the memory: such a tile seen in view is not remembered occupied once out of view
        var seen = new AIPlaces.AreaSeen(); seen.For((0, 0), 3f);
        seen.Note((1, 0), true, f(true, true, false), "YellowFirefly"); seen.Note((2, 0), true, f(true, false, false), "InventoryChest");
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
        Program.Check(p.Contains("AIPlaceSpot.SearchR, (x, y) => s.Area.Holds((x, y), out _)))) { s.FullWhy = s.LastWhy; s.FullKey = fullKey; s.FullFilled = filled; } else s.FullWhy = \"\";"), "BF5 R3b. wiring: a verdict made with part of the area beyond the look is not kept (and clears an older one)");
    }

    // 검수 1 작은 것 1: the kept entry is withheld after KeptLoops looks of the hold counted across body actions — its report said
    // '몸 행동 없이 6번' (MenuRepeatHold.Text). Read by reflection so this fails before the fix.
    static void KeptEndWords()
    {
        var m = typeof(MenuRepeatHold).GetMethod("KeptEndText");
        string text = m == null ? "" : (string)m.Invoke(null, new object[] { "가방 메뉴", 6, "1초 전 분류 목록 — 고른 것 없이 닫음" });
        Program.Check(text.Contains("6번 열고 고른 것 없이 닫음") && !text.Contains("몸 행동 없이 6번") && text.Contains("입구를 내지 않음"), "BF5 R1a. the withheld kept entry's report does not claim the looks had no body action between them: " + text);
        string menu = Src("AIInventoryMenu.cs");
        Program.Check(menu.Contains("look.stallReport = MenuRepeatHold.KeptEndText(\"가방 메뉴\", heldLooks,") && !menu.Contains("MenuRepeatHold.Text(\"가방 메뉴\", heldLooks,"), "BF5 R1b. wiring: the bag menu uses those words when it withholds the kept entry");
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
        Program.Check(p.Contains("seen.Note((p.x, p.y), inView, AIPlaces.LastingObject(occupied, AIObjects.CritterOnly(player, p), AIObjects.StuckOnly(player, p)), k);") && p.Contains("if (seen.Holds((p.x, p.y), out k) || known.TryGetValue(p, out k)) { occupied = true; occ.Add(p);")
            && p.Contains("if (AIPlaces.KeepFull(true, s.FullFilled, filledNow)) { s.LastWhy = s.FullWhy;") && p.Contains("{ s.FullWhy = s.LastWhy; s.FullKey = fullKey; s.FullFilled = filled; }")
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
        string Body(string signature)
        {
            int start = m.IndexOf(signature, StringComparison.Ordinal);
            int end = start < 0 ? -1 : m.IndexOf("\n    }\n", start, StringComparison.Ordinal);
            return end < 0 ? "" : m.Substring(start, end - start);
        }
        Program.Check(Body("private static int RecoveryDestination(").Contains("AIMaintenanceRules.RecoverySlot(source, sourceMain,"), "BF5 9c. wiring: the maintenance recovery destination asks the rule with the original slot");
        const string destination = "RecoveryDestination(world, player, request.SourceSlot, p.Current, out int room)";
        Program.Check(Body("internal static AIInventoryMove Take(").Contains(destination) && Body("internal static bool ReturnTake(").Contains(destination),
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

    // 결함 7 (#179: no '현재 경로' line in the input after the program closed the life list): T_cut dropped the closed life root
    // line whole, and the program's close notice with it
    static void CloseNotice7()
    {
        string nav = "현재 경로 생활/ (닫힘, 페이지 1). 목록은 조회이며 몸 행동과 목표를 바꾸지 않음. 생활 목록 안에서 6번 오가며 실행을 고르지 않아 프로그램이 생활 목록을 닫음(고른 것 없이 닫음으로 셈). 목표/몸 동작 유지. 목표 count=5, mode=, second=, where=chest:-47,13.  ";
        string cut = AIChoiceTails.Cut("목표: Wood 5개 꺼내기\n" + nav + "\n다른 줄");
        Program.Check(cut.Contains("프로그램이 생활 목록을 닫음") && cut.Contains("6번 오가며") && !cut.Contains("현재 경로 생활/") && !cut.Contains("목표 count="),
            "BF5 7a. the program's close of the life list stays in the decision input as one line (the rest of the closed root line is cut): " + cut.Replace("\n", " / "));
        string fail = "현재 경로 생활/ (닫힘, 페이지 1). 목록은 조회이며 몸 행동과 목표를 바꾸지 않음. 고른 생활 실행이 진척 없이 실패해 프로그램이 생활 목록을 닫음(같은 선택을 바로 다시 고르지 않게). 목표 유지. 목표 count=2, mode=, second=, where=.  ";
        cut = AIChoiceTails.Cut("목표: Wood 2개 꺼내기\n" + fail + "\n다른 줄");
        Program.Check(cut.Contains("생활 목록: 고른 생활 실행이 진척 없이 실패해 프로그램이 생활 목록을 닫음"), "BF5 7b. the close after a failed execution too: " + cut.Replace("\n", " / "));
        string plain = "현재 경로 생활/ (닫힘, 페이지 1). 목록은 조회이며 몸 행동과 목표를 바꾸지 않음. 목표 count=2, mode=, second=, where=.  ";
        cut = AIChoiceTails.Cut("목표: Wood 2개 꺼내기\n" + plain + "\n다른 줄");
        Program.Check(cut == "목표: Wood 2개 꺼내기\n다른 줄", "BF5 7c. a closed life root line without a notice is cut as before");
        // the words Cut looks for are the words AILife says
        string life = Src("AILife.cs");
        int n = life.Split(new[] { "프로그램이 생활 목록을 닫음" }, StringSplitOptions.None).Length - 1;
        Program.Check(n >= 2, "BF5 7d. AILife's two program-close notices use the words T_cut keeps (" + n + ")");
    }
}
