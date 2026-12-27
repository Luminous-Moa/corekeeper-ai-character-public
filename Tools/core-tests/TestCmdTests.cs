// TC: the Unity-free parts of the TEST ONLY commands (치트모드-전투보완 2026-11-10, Core/AITestRules): wall placing around
// players and the ring form, give / equip arguments, the command script lines and waits, the scene mark line.
using System;
using System.Collections.Generic;

public static class TestCmdTests
{
    public static void Run()
    {
        Walls();
        Gear();
        Upper();
        Keep();
        NoDeath();
        Return();
        Marks();
        Script();
        Maintain();
        Samples();
        Review();
        Live1();
    }

    // 검수 반영 (4-검수.md G1·G2 and the small ones): the grave of this down, the frame state of the return, the brain
    // gate, body-blocking tiles, fill clear, lvl=, dropped host words, "/ai all" script lines.
    static void Review()
    {
        var known = new HashSet<long> { 7 };
        Program.Check(AITestRules.PickGrave(new List<(long, float)> { (7, 1f), (9, 0.2f) }, known, out int gi) == AITestRules.GravePick.One && gi == 1,
            "TC120. return G1: of an earlier grave and this down's grave side by side only the new one is picked");
        Program.Check(AITestRules.PickGrave(new List<(long, float)> { (7, 0.5f) }, known, out gi) == AITestRules.GravePick.None && gi == -1
            && AITestRules.PickGrave(new List<(long, float)>(), known, out gi) == AITestRules.GravePick.None
            && AITestRules.PickGrave(new List<(long, float)> { (9, 3.5f) }, known, out gi) == AITestRules.GravePick.None && gi == -1,
            "TC121. return G1: only a grave known from before, no grave, or a new one farther than 3 tiles = none picked");
        Program.Check(AITestRules.PickGrave(new List<(long, float)> { (9, 0.2f) }, null, out gi) == AITestRules.GravePick.Unknown && gi == -1
            && AITestRules.PickGrave(new List<(long, float)>(), null, out gi) == AITestRules.GravePick.None
            && AITestRules.PickGrave(new List<(long, float)> { (9, 0.2f), (10, 1f) }, known, out gi) == AITestRules.GravePick.Many && gi == -1
            && AITestRules.PickGrave(new List<(long, float)> { (9, 0.2f) }, new HashSet<long>(), out gi) == AITestRules.GravePick.One && gi == 0,
            "TC122. return G1: the graves before the down never read = unknown, two new graves = many (nothing picked); none known and one new = that one");

        // one down: alive, health 0 (Death), health back while Death still runs, Death over
        var f = new AITestRules.ReturnFlags();
        var e0 = AITestRules.ReturnFrame(ref f, false, false);
        var e1 = AITestRules.ReturnFrame(ref f, true, false);
        var e2 = AITestRules.ReturnFrame(ref f, true, true);
        bool mid = f.HpDown && f.Down && !f.Pending;
        var e3 = AITestRules.ReturnFrame(ref f, false, true);
        bool back = !f.HpDown && f.Down && !f.Pending;
        var e4 = AITestRules.ReturnFrame(ref f, false, true);
        var e5 = AITestRules.ReturnFrame(ref f, false, false);
        var e6 = AITestRules.ReturnFrame(ref f, false, false);
        Program.Check(e0.Alive && !e0.Fell && !e0.Restore && !e0.Up
            && e1.Fell && !e1.Alive && !e1.Restore && !e2.Fell && !e2.Alive && mid
            && e3.Restore && e3.Alive && !e3.Up && back && !e4.Restore && e4.Alive && !e4.Up
            && e5.Up && !e5.Restore && f.Pending && !f.Down && !e6.Up && f.Pending,
            "TC123. return: a down = fell once (no bag read at health 0), restore once when the health is back, up once when the Death state ends");
        var g = new AITestRules.ReturnFlags();
        var s1 = AITestRules.ReturnFrame(ref g, false, true);
        bool stuckDown = g.Down;
        var s2 = AITestRules.ReturnFrame(ref g, false, false);
        Program.Check(!s1.Fell && !s1.Restore && s1.Alive && stuckDown && !g.Down && s2.Up && !s2.Restore && g.Pending,
            "TC124. return: a stuck death (Death state without health 0) has no restore and still starts the way back");

        Program.Check(AITestRules.ReturnBlocksBrain(true, true, false, true, false) && AITestRules.ReturnBlocksBrain(true, true, false, false, true),
            "TC125. return G2: the brain is blocked from the health coming back (Death state still on) and on the way back");
        Program.Check(!AITestRules.ReturnBlocksBrain(true, true, true, true, false) && !AITestRules.ReturnBlocksBrain(true, true, false, false, false),
            "TC126. return G2: at health 0 the brain's own down stop runs (not this gate), and nothing blocks when neither down nor on the way");
        Program.Check(!AITestRules.ReturnBlocksBrain(false, true, false, true, true) && !AITestRules.ReturnBlocksBrain(true, false, false, true, true),
            "TC127. return G2: without testcmds.on or with arena return off nothing is blocked (left-over flags)");

        bool blocks = true; foreach (string t in new[] { "wall", "thinWall", "greatWall", "bigRoot", "fence", "water", "pit" }) blocks &= AITestRules.TileBlocksBody(t);
        bool free = true; foreach (string t in new[] { "ground", "floor", "bridge", "rug", "rail", "litFloor", "roofHole", "none", "", null, "Wall" }) free &= !AITestRules.TileBlocksBody(t);
        Program.Check(blocks && free, "TC128. walls: every tile kind with a collider the player's body meets is kept off the players' tiles; floors are not");

        Program.Check(AITestRules.FillClearLeft(5, 1, 5, 1, true) == 0 && AITestRules.FillClearLeft(5, 50, 5, 1, true) == 49 && AITestRules.FillClearLeft(5, 3, 5, 5, true) == 0,
            "TC129. fill clear: a stack that grew keeps what was added (only the filled amount goes); the same or less = emptied");
        Program.Check(AITestRules.FillClearLeft(6, 1, 5, 1, true) == -1 && AITestRules.FillClearLeft(0, 0, 5, 1, true) == -1
            && AITestRules.FillClearLeft(5, 40, 5, 100, false) == 0 && AITestRules.FillClearLeft(5, 100, 5, 100, false) == 0,
            "TC130. fill clear: another item or an empty slot is left alone; an unstackable filled item goes whole (its amount is durability)");

        AITestRules.ParseItemArgs(new[] { "Wood", "5", "lvl=3" }, true, out var st, out _);
        AITestRules.ParseItemArgs(new[] { "IronSword", "lvl=3", "dur=1" }, true, out var un, out _);
        AITestRules.ParseItemArgs(new[] { "IronSword", "lvl=99" }, false, out var hi, out _);
        AITestRules.ParseItemArgs(new[] { "Wood", "5" }, true, out var plain, out _);
        AITestRules.ParseItemArgs(new[] { "Wood", "dur=3" }, true, out var sd, out _);
        Program.Check(AITestRules.ItemArgsProblem(true, st, 20) != null && AITestRules.ItemArgsProblem(true, sd, 20) != null
            && AITestRules.ItemArgsProblem(false, hi, 20) != null && AITestRules.ItemArgsProblem(false, un, 20) == null
            && AITestRules.ItemArgsProblem(true, plain, 20) == null && AITestRules.ItemArgsProblem(false, hi, 99) == null,
            "TC131. give/equip: lvl= and dur= are refused on a stackable item and lvl above the game's max level is refused");

        var orders = new AIHostOrders();
        orders.Add(new HostOrder { Id = 1, Text = "나무 캐", State = "따름", Source = "host" }, null);
        orders.Add(new HostOrder { Id = 2, Text = "이리 와", State = "받음" }, null);
        orders.Add(new HostOrder { Id = 3, Text = "뭐 해?", State = "받음" }, null);
        var gone = new List<int>();
        int n = orders.DropReceived(o => gone.Add(o.Id));
        string rep = AIReportFourZone.Render(new FourZoneInput { Trigger = "periodic", NowT = 10f, Unix = 1000L, Goal = new GoalFacts { NowT = 10f, Unix = 1000L, Orders = orders }, Esc = x => x }).ReportJson;
        Program.Check(n == 2 && gone.Count == 2 && gone.Contains(2) && gone.Contains(3) && orders.Count == 1 && orders.Latest.Id == 1
            && !rep.Contains("이리 와") && !rep.Contains("뭐 해?") && rep.Contains("나무 캐") && orders.DropReceived() == 0,
            "TC132. upper off: the host's unanswered words (받음) leave the list, the latest too, and no report field carries them; a followed one stays");

        Program.Check(AITestScriptRules.AllMembersLine("/ai all hold on") && AITestScriptRules.AllMembersLine("/ai 모두 arena return on") && AITestScriptRules.AllMembersLine("  /AI  ALL\tstop"),
            "TC133. script: a '/ai all <command>' line is known as one for the members in the world");
        Program.Check(!AITestScriptRules.AllMembersLine("/ai all on") && !AITestScriptRules.AllMembersLine("/ai off all") && !AITestScriptRules.AllMembersLine("/ai all 끄기")
            && !AITestScriptRules.AllMembersLine("/ai gemini hold on") && !AITestScriptRules.AllMembersLine("/ai upper off") && !AITestScriptRules.AllMembersLine("/ai all")
            && !AITestScriptRules.AllMembersLine("wait 1") && !AITestScriptRules.AllMembersLine(null),
            "TC134. script: on / off for all, a member's line, a memberless line and '/ai all' alone are not");
    }

    static void Walls()
    {
        var players = new List<(int x, int z)> { (5, 5), (-3, 0) };
        Program.Check(AITestRules.NearPlayer(5, 5, players) && AITestRules.NearPlayer(6, 6, players) && AITestRules.NearPlayer(4, 5, players) && AITestRules.NearPlayer(-4, -1, players),
            "TC1. wall: a player's tile and the eight around it are skipped (every player)");
        Program.Check(!AITestRules.NearPlayer(7, 5, players) && !AITestRules.NearPlayer(5, 3, players) && !AITestRules.NearPlayer(0, 0, players) && !AITestRules.NearPlayer(5, 5, new List<(int x, int z)>()),
            "TC2. wall: two tiles away is placed; no players, nothing skipped");
        Program.Check(AITestRules.OnRing(0, 0, 0, 0, 4, 3) && AITestRules.OnRing(4, 3, 0, 0, 4, 3) && AITestRules.OnRing(2, 0, 0, 0, 4, 3) && AITestRules.OnRing(0, 2, 0, 0, 4, 3) && AITestRules.OnRing(4, 1, 0, 0, 4, 3) && AITestRules.OnRing(3, 3, 0, 0, 4, 3),
            "TC3. ring: corners and the four sides are on the outline");
        Program.Check(!AITestRules.OnRing(1, 1, 0, 0, 4, 3) && !AITestRules.OnRing(3, 2, 0, 0, 4, 3) && !AITestRules.OnRing(5, 0, 0, 0, 4, 3) && !AITestRules.OnRing(-1, 2, 0, 0, 4, 3),
            "TC4. ring: the inside and the outside are not");
        int n = 0; for (int x = -2; x <= 6; x++) for (int z = -2; z <= 6; z++) if (AITestRules.OnRing(x, z, 0, 0, 4, 3)) n++;
        Program.Check(n == 14 && AITestRules.RingTiles(0, 0, 4, 3) == 14 && AITestRules.RingTiles(0, 0, 0, 0) == 1 && AITestRules.RingTiles(0, 0, 1, 5) == 12 && AITestRules.RingTiles(0, 0, 5, 1) == 12
            && AITestRules.RingTiles(-1000000, -1000000, 1000000, 1000000) == 8000000L,
            "TC5. ring: the tile count is the outline's (5x4 -> 14; thin rectangles whole; no overflow at the coordinate limit)");
    }

    static bool Args(string line, bool give, out AITestRules.ItemArgs a, out string err) => AITestRules.ParseItemArgs(line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), give, out a, out err);

    static void Gear()
    {
        Program.Check(Args("IronSword", true, out var a, out _) && a.Item == "IronSword" && a.Plain && a.Count == 1 && a.Slot == -1 && a.Level == -1 && a.Durability == -1,
            "TC10. give: the item alone is the plain form (as before)");
        Program.Check(Args("Wood 30", true, out a, out _) && a.Item == "Wood" && a.HasCount && a.Count == 30 && !a.Plain && a.Slot == -1,
            "TC11. give: a bare number is the count");
        Program.Check(Args("IronSword slot=3 lvl=5 dur=1", true, out a, out _) && a.Slot == 3 && a.Level == 5 && a.Durability == 1 && !a.HasCount
            && Args("IronSword DUR=0 2 Slot=12", true, out a, out _) && a.Durability == 0 && a.Count == 2 && a.Slot == 12,
            "TC12. give: slot= lvl= dur= in any order, key case ignored, dur=0 (broken) allowed");
        Program.Check(!Args("", true, out _, out _) && !Args("IronSword slot=-1", true, out _, out _) && !Args("IronSword lvl=x", true, out _, out _)
            && !Args("IronSword 2 3", true, out _, out _) && !Args("IronSword slot=1 slot=2", true, out _, out _) && !Args("IronSword hp=3", true, out _, out string e1) && e1.Contains("hp=3")
            && !Args("IronSword abc", true, out _, out _) && !Args("slot=3", true, out _, out _),
            "TC13. give: no item, a negative or non-number value, two counts, a key twice, an unknown key or word are refused (the word is named)");
        Program.Check(Args("IronHelm lvl=3 dur=40", false, out a, out _) && a.Item == "IronHelm" && a.Level == 3 && a.Durability == 40
            && !Args("IronHelm 2", false, out _, out _) && !Args("IronHelm slot=4", false, out _, out _),
            "TC14. equip: lvl= and dur= only (no count, no slot=)");

        Program.Check(AITestRules.HpTarget("full", 107, out int hp) && hp == 107 && AITestRules.HpTarget("FULL", 100, out hp) && hp == 100 && AITestRules.HpTarget("가득", 100, out hp) && hp == 100,
            "TC15. hp full = the max with conditions");
        Program.Check(AITestRules.HpTarget("105", 107, out hp) && hp == 105 && AITestRules.HpTarget("999", 107, out hp) && hp == 107 && AITestRules.HpTarget("0", 107, out hp) && hp == 1
            && AITestRules.HpTarget("-5", 107, out hp) && hp == 1 && !AITestRules.HpTarget("abc", 107, out _) && !AITestRules.HpTarget("", 107, out _),
            "TC16. hp N is held between 1 and the max with conditions (107, not the base 100); a non-number is refused");
        Program.Check(AITestRules.HpTarget("down", 107, out hp) && hp == 0 && AITestRules.HpTarget("DOWN", 107, out hp) && hp == 0 && AITestRules.HpTarget("쓰러짐", 107, out hp) && hp == 0
            && AITestRules.IsHpDown("down") && !AITestRules.IsHpDown("0") && !AITestRules.IsHpDown("full") && AITestRules.HpTarget("0", 107, out hp) && hp == 1,
            "TC16a. hp down / 쓰러짐 = 0 (the game's own death path); hp 0 is still held at 1");
        Program.Check(AITestRules.HpDownRefusal(true, false, 50).Contains("nodeath") && AITestRules.HpDownRefusal(false, true, 50).Contains("invincible")
            && AITestRules.HpDownRefusal(true, true, 50).Contains("nodeath") && AITestRules.HpDownRefusal(false, false, 0) != null && AITestRules.HpDownRefusal(false, false, 1) == null,
            "TC16b. hp down is refused under nodeath or invincible and when already down (health 0); otherwise allowed");
        {
            string cmds = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBody.Commands.cs"));
            int hc = cmds.IndexOf("case \"hp\":", StringComparison.Ordinal), rf = cmds.IndexOf("HpDownRefusal(AIAgent.Cur.NoDeath, AIAgent.Cur.Invincible, before)", StringComparison.Ordinal),
                set = cmds.IndexOf("h.health = hpv;", StringComparison.Ordinal);
            Program.Check(hc >= 0 && rf > hc && set > rf && cmds.Contains("/ai hp down\"") && System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBody.cs")).Contains("\"heals\", \"give\", \"hp\", \"bridge\""),
                "TC16c. the hp case asks the refusal before it writes the health, the usage names hp down, and hp stays a test command (testcmds.on)");
        }

        var gear = new List<(string name, string type, bool empty)>
        {
            ("head", "Helm", true), ("chest", "BreastArmor", false), ("ring1", "Ring", false), ("ring2", "Ring", true), ("offhand", "Offhand", true),
            ("bag", "Bag", false), ("pouch1", "Pouch", false), ("pouch2", "Pouch", false), ("vanity_head", "Helm", true),
        };
        Program.Check(AITestRules.EquipSlot("Helm", gear) == 0 && AITestRules.EquipSlot("BreastArmor", gear) == 1 && AITestRules.EquipSlot("Ring", gear) == 3 && AITestRules.EquipSlot("Pouch", gear) == 6,
            "TC17. equip slot: the first empty slot of the kind (ring2 when ring1 is worn), else the first of the kind");
        Program.Check(AITestRules.EquipSlot("MeleeWeapon", gear) == -1 && AITestRules.EquipSlot("Helm", new List<(string name, string type, bool empty)> { ("vanity_head", "Helm", true) }) == -1
            && AITestRules.EquipSlot("Necklace", gear) == -1,
            "TC18. equip slot: a weapon has none; a vanity slot is never taken; a kind without a slot has none");
        Program.Check(AITestRules.EquipWritesSlot("head") && AITestRules.EquipWritesSlot("chest") && AITestRules.EquipWritesSlot("legs") && AITestRules.EquipWritesSlot("necklace")
            && AITestRules.EquipWritesSlot("ring1") && AITestRules.EquipWritesSlot("ring2") && AITestRules.EquipWritesSlot("offhand")
            && !AITestRules.EquipWritesSlot("bag") && !AITestRules.EquipWritesSlot("pouch3") && !AITestRules.EquipWritesSlot("lantern") && !AITestRules.EquipWritesSlot("pet") && !AITestRules.EquipWritesSlot("vanity_head"),
            "TC19. equip: armor, accessories and the off hand are written; bag, pouch, lantern, pet go by the swap request");
    }

    static void Upper()
    {
        Program.Check(AITestRules.UpperOff(true, true, false) && AITestRules.UpperOff(true, false, true) && AITestRules.UpperOff(true, true, true) && !AITestRules.UpperOff(true, false, false),
            "TC20. upper: off when the command or the file says off, on when neither does");
        Program.Check(!AITestRules.UpperOff(false, true, true) && !AITestRules.UpperOff(false, true, false) && !AITestRules.UpperOff(false, false, true),
            "TC21. upper: without testcmds.on it is on whatever was left");
    }

    static void Keep()
    {
        Program.Check(AITestRules.KeepRemoves(false, false, 10f, 25f) && AITestRules.KeepRemoves(false, false, 25f, 25f),
            "TC30. keep: an enemy the test did not make, inside the radius, is removed");
        Program.Check(!AITestRules.KeepRemoves(true, false, 3f, 25f) && !AITestRules.KeepRemoves(false, true, 3f, 25f) && !AITestRules.KeepRemoves(false, false, 25.1f, 25f),
            "TC31. keep: a test-made enemy, a boss and an enemy outside the radius stay");
        Program.Check(AITestRules.ParseKeep(new[] { "on" }, out bool on, out float r) && on && r == 25f && AITestRules.ParseKeep(new[] { "ON", "30" }, out on, out r) && on && r == 30f
            && AITestRules.ParseKeep(new[] { "off" }, out on, out _) && !on && AITestRules.ParseKeep(new[] { "켬", "12.5" }, out on, out r) && on && r == 12.5f,
            "TC32. keep: on (radius 25), on <radius>, off");
        Program.Check(!AITestRules.ParseKeep(new string[0], out _, out _) && !AITestRules.ParseKeep(new[] { "on", "0" }, out _, out _) && !AITestRules.ParseKeep(new[] { "on", "201" }, out _, out _)
            && !AITestRules.ParseKeep(new[] { "on", "x" }, out _, out _) && !AITestRules.ParseKeep(new[] { "off", "30" }, out _, out _) && !AITestRules.ParseKeep(new[] { "maybe" }, out _, out _)
            && !AITestRules.ParseKeep(new[] { "on", "30", "40" }, out _, out _),
            "TC33. keep: no word, a radius outside 1..200 or not a number, words after off, an unknown word are refused");
        Program.Check(AITestRules.Radius(null, out r) && r == 25f && AITestRules.Radius("40", out r) && r == 40f && !AITestRules.Radius("-1", out _) && !AITestRules.Radius("NaN", out _),
            "TC34. clear: the radius word (none = 25)");
    }

    static void NoDeath()
    {
        Program.Check(AITestRules.OnOff("on", out bool on) && on && AITestRules.OnOff("OFF", out on) && !on && AITestRules.OnOff("켬", out on) && on && AITestRules.OnOff("끔", out on) && !on,
            "TC40. on/off words (on, off, 켬, 끔; case ignored)");
        Program.Check(!AITestRules.OnOff("", out _) && !AITestRules.OnOff(null, out _) && !AITestRules.OnOff("toggle", out _) && !AITestRules.OnOff("1", out _),
            "TC41. on/off: no word or another word is refused (never a toggle)");
        Program.Check(AITestRules.RefreshDue(-10f, 0f) && AITestRules.RefreshDue(5f, 6f) && !AITestRules.RefreshDue(5f, 5.5f) && AITestRules.RefreshDue(5f, 5.5f, 0.5f),
            "TC42. nodeath: the condition is given again once the interval passed");
        Program.Check(AITestRules.NoDeathValue == 100 && AITestRules.NoDeathSeconds > 0f && AITestRules.NoDeathSeconds >= 2f * AITestRules.NoDeathRefresh && AITestRules.NoDeathSeconds <= 10f,
            "TC43. nodeath: value 100, a duration that is never 0 (not kept in a save), at least two refresh intervals long and at most 10 s");
    }

    static void Return()
    {
        Program.Check(AITestRules.ReturnNext(false, false, 0f, true) == AITestRules.ReturnStep.Ask && AITestRules.ReturnNext(false, false, 19.9f, true) == AITestRules.ReturnStep.Ask,
            "TC50. return: not teleporting and not there, the request is asked when the retry time has come");
        Program.Check(AITestRules.ReturnNext(false, false, 3f, false) == AITestRules.ReturnStep.Wait && AITestRules.ReturnNext(true, false, 3f, true) == AITestRules.ReturnStep.Wait
            && AITestRules.ReturnNext(true, true, 3f, true) == AITestRules.ReturnStep.Wait && AITestRules.ReturnNext(true, false, 25f, true) == AITestRules.ReturnStep.Wait,
            "TC51. return: between retries, and while the teleport runs (also past 20 s), it waits");
        Program.Check(AITestRules.ReturnNext(false, true, 7f, false) == AITestRules.ReturnStep.Arrived && AITestRules.ReturnNext(false, true, 30f, true) == AITestRules.ReturnStep.Arrived,
            "TC52. return: at the target with the teleport over = arrived");
        Program.Check(AITestRules.ReturnNext(false, false, 20.1f, true) == AITestRules.ReturnStep.GaveUp && AITestRules.ReturnNext(false, false, 20.1f, false) == AITestRules.ReturnStep.GaveUp
            && AITestRules.ReturnNext(true, false, 40.1f, false) == AITestRules.ReturnStep.GaveUp,
            "TC53. return: the request not taken within 20 s, or no arrival within 40 s, is given up");
        Program.Check(AITestRules.ReturnRestoresBag(true, true) && !AITestRules.ReturnRestoresBag(false, true) && !AITestRules.ReturnRestoresBag(true, false) && AITestRules.ReturnBagFrom == 10,
            "TC54. return: the bag (slots 10..) is put back only with the grave found and a snapshot taken alive");
    }

    static void Marks()
    {
        Program.Check(AITestRules.ValidSceneName("melee-1v1") && AITestRules.ValidSceneName("a") && AITestRules.ValidSceneName("근접_2.b") && AITestRules.ValidSceneName(new string('x', 40)),
            "TC60. scene name: letters (Korean too), digits, _ - . up to 40");
        Program.Check(!AITestRules.ValidSceneName("") && !AITestRules.ValidSceneName(null) && !AITestRules.ValidSceneName("a b") && !AITestRules.ValidSceneName("a=b")
            && !AITestRules.ValidSceneName("a'b") && !AITestRules.ValidSceneName(new string('x', 41)),
            "TC61. scene name: empty, a space, '=', a quote or more than 40 is refused");
        Program.Check(AITestRules.ParseMark(new[] { "begin", "melee-1v1" }, out bool b, out string n) && b && n == "melee-1v1" && AITestRules.ParseMark(new[] { "END", "s1" }, out b, out n) && !b && n == "s1"
            && AITestRules.ParseMark(new[] { "시작", "s1" }, out b, out _) && b && AITestRules.ParseMark(new[] { "끝", "s1" }, out b, out _) && !b,
            "TC62. mark: begin|end <name> (시작, 끝 too)");
        Program.Check(!AITestRules.ParseMark(new[] { "begin" }, out _, out _) && !AITestRules.ParseMark(new[] { "begin", "a", "b" }, out _, out _) && !AITestRules.ParseMark(new[] { "start", "a" }, out _, out _)
            && !AITestRules.ParseMark(new[] { "end", "a b" }, out _, out _) && !AITestRules.ParseMark(new string[0], out _, out _),
            "TC63. mark: no name, two names, another word, a bad name are refused");
        var wall = new DateTime(2026, 11, 10, 21, 5, 9);
        Program.Check(AITestRules.SceneLine(true, "melee-1v1", wall, 123456, 0f) == "TEST-ONLY scene begin name=melee-1v1 wall=2026-11-10T21:05:09 tick=123456",
            "TC64. scene line: begin name= wall= tick=");
        Program.Check(AITestRules.SceneLine(false, "melee-1v1", wall, 124000, 27.26f) == "TEST-ONLY scene end name=melee-1v1 wall=2026-11-10T21:05:09 tick=124000 dur=27.3"
            && AITestRules.SceneLine(false, "x", wall, -1, -1f) == "TEST-ONLY scene end name=x wall=2026-11-10T21:05:09 tick=-1 dur=-1.0",
            "TC65. scene line: end adds dur= (one decimal; -1.0 without a begin; tick -1 when not read)");
    }

    // A script host for the checks: records what the run did; the waits answer from its fields.
    sealed class FakeHost : ITestScriptHost
    {
        public readonly List<string> Did = new List<string>(), Logs = new List<string>();
        public bool Teleporting, CommandOk = true; public int EnemyCount; public bool Full; public string UnknownMember = "nobody";
        public bool Command(string text) { Did.Add(text); return CommandOk; }
        public void Mark(bool begin, string name) { Did.Add($"mark {(begin ? "begin" : "end")} {name}"); }
        public TestWait TpArrived(string member, out string why) { why = null; if (member == UnknownMember) { why = "멤버를 모름"; return TestWait.Error; } return Teleporting ? TestWait.NotYet : TestWait.Met; }
        public int Enemies() => EnemyCount;
        public TestWait HpFull(string member, out string why) { why = null; if (member == UnknownMember) { why = "멤버를 모름"; return TestWait.Error; } return Full ? TestWait.Met : TestWait.NotYet; }
        public TestWait OneHit(string member, string kind, bool first, float now, out string why) { why = null; if (member == UnknownMember) { why = "멤버를 모름"; return TestWait.Error; } return Full ? TestWait.Met : TestWait.NotYet; }
        public void Log(string line) { Logs.Add(line); }
    }

    static List<TestLine> Lines(string text) { Program.Check(AITestScriptRules.Parse(text, out var l, out string e), "TC7x. (setup) script parses" + (e != null ? ": " + e : "")); return l; }

    static string TooLong() { var sb = new System.Text.StringBuilder(); for (int i = 0; i <= AITestScriptRules.MaxLines; i++) sb.Append("/ai where\n"); return sb.ToString(); }

    static void Script()
    {
        string text = "# 근접 1대1\r\n\r\n/ai upper off\r\n  /ai gemini arena go -32 32 keep  \r\nwait tp gemini 20\r\nwait 2.5\r\nwait enemies>=4 10\r\nwait hp gemini full 10\r\nmark begin melee-1v1\r\nMARK end melee-1v1\r\n";
        bool ok = AITestScriptRules.Parse(text, out var lines, out string err);
        Program.Check(ok && err == null && lines.Count == 8 && lines[0].Kind == TestLineKind.Command && lines[0].Text == "/ai upper off" && lines[0].Number == 3
            && lines[1].Text == "/ai gemini arena go -32 32 keep" && lines[1].Number == 4,
            "TC70. script: comments and blank lines are skipped, /ai lines kept as they are (trimmed), with their file line numbers");
        Program.Check(ok && lines[2].Kind == TestLineKind.WaitTp && lines[2].Member == "gemini" && lines[2].Seconds == 20f && lines[3].Kind == TestLineKind.WaitSeconds && lines[3].Seconds == 2.5f
            && lines[4].Kind == TestLineKind.WaitEnemies && lines[4].Count == 4 && lines[4].Seconds == 10f && lines[5].Kind == TestLineKind.WaitHp && lines[5].Member == "gemini" && lines[5].Seconds == 10f,
            "TC71. script: wait <s>, wait tp <member> <limit>, wait enemies>=<N> <limit>, wait hp <member> full <limit>");
        Program.Check(ok && lines[6].Kind == TestLineKind.Mark && lines[6].Begin && lines[6].Name == "melee-1v1" && lines[7].Kind == TestLineKind.Mark && !lines[7].Begin && lines[7].Number == 10,
            "TC72. script: mark begin|end <name>");
        string[] bad =
        {
            "/ai run other", "/ai gemini run other", "/ai all RUN x", "hello", "wait", "wait -1", "wait x", "wait 601", "wait tp gemini", "wait tp gemini 0", "wait tp gemini 601",
            "wait enemies>=x 10", "wait enemies>=4", "wait enemies=4 10", "wait enemies>=-1 5", "wait hp gemini 10", "wait hp gemini half 10", "mark begin", "mark start a", "mark begin a b", "ai upper off", "/aix on",
        };
        bool allBad = true; string firstOk = null;
        foreach (var b in bad) if (AITestScriptRules.Parse("/ai upper off\n" + b, out _, out string e) || e == null || !e.Contains("2번 줄")) { allBad = false; firstOk = firstOk ?? b; }
        Program.Check(allBad, "TC73. script: a run line, an unknown line and malformed wait / mark lines are refused with the line number" + (firstOk != null ? " — accepted: " + firstOk : ""));
        Program.Check(!AITestScriptRules.Parse("", out _, out string e0) && e0 != null && !AITestScriptRules.Parse("# only\n\n", out _, out _)
            && !AITestScriptRules.Parse(TooLong(), out _, out string e9) && e9 != null,
            "TC74. script: an empty file, a file of comments only and more than 500 lines are refused");
        Program.Check(AITestScriptRules.ValidName("melee-1v1") && AITestScriptRules.ValidName("a_b.2") && !AITestScriptRules.ValidName("stop") && !AITestScriptRules.ValidName("../x") && !AITestScriptRules.ValidName("a/b")
            && !AITestScriptRules.ValidName("a\\b") && !AITestScriptRules.ValidName("") && !AITestScriptRules.ValidName("a b") && !AITestScriptRules.ValidName("..") && !AITestScriptRules.ValidName("x.txt."),
            "TC75. script name: one plain word (no path parts, not 'stop', no dot at an end)");

        // the run: lines without a wait go in the same frame; a wait holds the rest
        var h = new FakeHost { Teleporting = true };
        var run = new AITestScriptRun("t", Lines("/ai a\n/ai b\nwait tp gemini 20\n/ai c\nwait 2\nmark begin s\n/ai d"), 100f);
        run.Tick(100f, h);
        Program.Check(h.Did.Count == 2 && h.Did[0] == "/ai a" && h.Did[1] == "/ai b" && !run.Done && run.Failed == null && run.Line == 3,
            "TC76. run: the lines before the first wait go in one frame, in order; the wait holds the rest");
        run.Tick(105f, h);
        Program.Check(h.Did.Count == 2 && !run.Done, "TC77. run: while the condition is not met nothing more runs");
        h.Teleporting = false; run.Tick(106f, h);
        Program.Check(h.Did.Count == 3 && h.Did[2] == "/ai c" && run.Line == 5 && !run.Done, "TC78. run: the frame the condition is met the next lines go, up to the next wait");
        run.Tick(107.9f, h);
        Program.Check(h.Did.Count == 3, "TC79. run: wait <s> counts from the frame it was reached");
        run.Tick(108f, h);
        Program.Check(run.Done && run.Failed == null && h.Did.Count == 5 && h.Did[3] == "mark begin s" && h.Did[4] == "/ai d", "TC80. run: after the seconds the rest runs (mark lines too) and the run is done");
        Program.Check(h.Logs.Exists(l => l.StartsWith("TEST-ONLY run line=1 ")) && h.Logs.Exists(l => l.StartsWith("TEST-ONLY run wait line=3 ")) && h.Logs.Exists(l => l.StartsWith("TEST-ONLY run waited line=3 seconds=6.0"))
            && h.Logs.Exists(l => l.StartsWith("TEST-ONLY run done name=t lines=7 seconds=8.0")),
            "TC81. run: each line, each wait and the end are logged (TEST-ONLY run …)");

        // a condition met at once does not cost a frame; the limit ends the run with the line number
        h = new FakeHost { EnemyCount = 4, Full = true };
        run = new AITestScriptRun("t", Lines("wait enemies>=4 10\nwait hp gemini full 5\nwait 0\n/ai x"), 0f);
        run.Tick(0f, h);
        Program.Check(run.Done && h.Did.Count == 1, "TC82. run: conditions already met (and wait 0) pass in the same frame");
        h = new FakeHost { EnemyCount = 3 };
        run = new AITestScriptRun("t", Lines("/ai a\n# c\nwait enemies>=4 10\n/ai never"), 0f);
        run.Tick(0f, h); run.Tick(10f, h);
        Program.Check(!run.Done && run.Failed == null, "TC83. run: at the limit itself it still waits");
        run.Tick(10.1f, h);
        Program.Check(run.Failed != null && run.Failed.Contains("3번 줄") && run.Failed.Contains("wait enemies>=4 10") && !run.Done && h.Did.Count == 1
            && h.Logs.Exists(l => l.StartsWith("TEST-ONLY run failed name=t line=3 ")),
            "TC84. run: past the limit the run stops with the line number and the line; the rest never runs");
        run.Tick(11f, h);
        Program.Check(h.Did.Count == 1, "TC85. run: a stopped run does nothing more");

        // errors: an unknown member in a wait, a line the command handler did not take
        h = new FakeHost();
        run = new AITestScriptRun("t", Lines("wait tp nobody 20\n/ai x"), 0f);
        run.Tick(0f, h);
        Program.Check(run.Failed != null && run.Failed.Contains("1번 줄") && run.Failed.Contains("멤버를 모름") && h.Did.Count == 0, "TC86. run: a wait that can never be met (unknown member) stops the run at once");
        h = new FakeHost { CommandOk = false };
        run = new AITestScriptRun("t", Lines("/ai x\n/ai y"), 0f);
        run.Tick(0f, h);
        Program.Check(run.Failed != null && run.Failed.Contains("1번 줄") && h.Did.Count == 1, "TC87. run: a line the command handler does not take stops the run");
        h = new FakeHost { Teleporting = true };
        run = new AITestScriptRun("t", Lines("wait tp gemini 20\n/ai x"), 0f);
        run.Tick(0f, h); run.Stop("/ai run stop", h); run.Tick(1f, h);
        Program.Check(run.Failed != null && !run.Done && h.Did.Count == 0 && h.Logs.Exists(l => l.StartsWith("TEST-ONLY run stop name=t line=1 ")), "TC88. run: stop ends it where it is");

        Program.Check(AITestScriptRules.TpArrived(false, true, 1.5f) && AITestScriptRules.TpArrived(false, false, 99f) && !AITestScriptRules.TpArrived(true, true, 0f) && !AITestScriptRules.TpArrived(false, true, 2.1f),
            "TC89. wait tp: not teleporting any more and within 2 tiles of the target (no target asked: only not teleporting)");
        Program.Check(AITestScriptRules.HpFull(107, 107) && AITestScriptRules.HpFull(110, 107) && !AITestScriptRules.HpFull(106, 107) && !AITestScriptRules.HpFull(0, 0),
            "TC90. wait hp full: the health reaches the max with conditions (a down character is never full)");
    }

    // 실기 1판 반영 (6-실기판정.md D1·D4·D5, 5-재검수.md R1·R3·R6)
    static void Live1()
    {
        // a 7x7 room of floor around (0,0); everything else is wall
        Func<int, int, bool> open = (x, z) => Math.Abs(x) <= 3 && Math.Abs(z) <= 3;
        var at = AITestRules.NearestWalkable(open, 1, 2, 3, false, out bool found);
        Program.Check(found && at == (1, 2), "TC140. hostto / tp D1: a walkable tile is taken as it is");
        at = AITestRules.NearestWalkable(open, 5, 0, 3, false, out found);
        Program.Check(found && open(at.x, at.z) && Math.Max(Math.Abs(at.x - 5), Math.Abs(at.z)) == 2,
            "TC141. hostto / tp D1: a wall tile 2 from the room goes to a walkable tile of the nearest ring");
        at = AITestRules.NearestWalkable(open, 7, 7, 3, false, out found);
        Program.Check(!found && at == (7, 7), "TC142. hostto / tp D1: no walkable tile within 3 = refused (not found, the aim given back)");
        at = AITestRules.NearestWalkable(open, 6, 6, 3, false, out found);
        Program.Check(found && at == (3, 3), "TC143. hostto / tp D1: the corner tile exactly 3 away is still found");
        at = AITestRules.NearestWalkable(open, 0, 0, 3, true, out found);
        Program.Check(found && at != (0, 0) && Math.Max(Math.Abs(at.x), Math.Abs(at.z)) == 1, "TC144. tp host: with skipCenter the tile itself is left out");
        at = AITestRules.NearestWalkable(null, 4, 4, 3, false, out found);
        Program.Check(!found && at == (4, 4) && AITestRules.NearestWalkable(open, 0, 0, 3, false, out found) == (0, 0) && found, "TC145. hostto / tp D1: no tile reader = not found");

        var tally = new AITestRules.ChestScanTally();
        tally.Container(); tally.Chest(false, false);     // never seen: new
        tally.Container(); tally.Chest(true, false);      // seen, contents never read: updated, first read
        tally.Container(); tally.Chest(true, true);       // opened before: updated
        tally.Container();                                // a station with an inventory: not a chest
        Program.Check(tally.Found == 4 && tally.Chests == 3 && tally.New == 1 && tally.Updated == 2 && tally.FirstRead == 1,
            "TC146. chestscan D4: found / chests / newly remembered / already remembered and read again / of those read for the first time");
        Program.Check(tally.LogText == "containers=4 chests=3 new=1 updated=2 firstread=1" && tally.ReplyText.Contains("찾은 4") && tally.ReplyText.Contains("새로 기억 1") && tally.ReplyText.Contains("갱신 2"),
            "TC147. chestscan D4: the log fields and the reply say the three counts apart: " + tally.LogText + " / " + tally.ReplyText);

        Program.Check(AITestRules.ParseHand(new[] { "3" }, out int hs, out bool hw) && hs == 3 && !hw
            && AITestRules.ParseHand(new[] { "0", "weapon" }, out hs, out hw) && hs == 0 && hw
            && AITestRules.ParseHand(new[] { "9", "WEAPON" }, out hs, out hw) && hs == 9 && hw
            && AITestRules.ParseHand(new[] { "2", "무기" }, out hs, out hw) && hs == 2 && hw,
            "TC148. hand D5: hand <0~9> as before, the last word weapon / 무기 makes it the chosen weapon too");
        Program.Check(!AITestRules.ParseHand(new string[0], out _, out _) && !AITestRules.ParseHand(new[] { "10" }, out _, out _) && !AITestRules.ParseHand(new[] { "-1" }, out _, out _)
            && !AITestRules.ParseHand(new[] { "weapon" }, out _, out _) && !AITestRules.ParseHand(new[] { "3", "sword" }, out _, out _) && !AITestRules.ParseHand(new[] { "3", "weapon", "x" }, out _, out _)
            && AITestRules.ParseHand(new[] { "3" }, out _, out _),
            "TC149. hand D5: no slot, a slot outside 0~9, another last word, extra words are refused");
        Program.Check(AITestRules.HandWeaponProblem(false, true, false) == null && AITestRules.HandWeaponProblem(true, false, false) != null
            && AITestRules.HandWeaponProblem(false, false, false) != null && AITestRules.HandWeaponProblem(false, true, true) != null,
            "TC150. hand D5: only a working weapon in the slot becomes the chosen weapon (empty, not a weapon, broken are refused)");

        Program.Check(AITestRules.ReturnHoldsReport(true, true, true, false, false) && AITestRules.ReturnHoldsReport(true, true, false, true, false) && AITestRules.ReturnHoldsReport(true, true, false, false, true),
            "TC151. return R1: at health 0, while coming back up and on the way to the arena the upper report waits");
        Program.Check(!AITestRules.ReturnHoldsReport(true, true, false, false, false) && !AITestRules.ReturnHoldsReport(false, true, true, true, true) && !AITestRules.ReturnHoldsReport(true, false, true, true, true)
            && AITestRules.ReturnHoldsReport(true, true, true, true, true),
            "TC152. return R1: alive at the arena, without testcmds.on, or with arena return off nothing waits");

        var before = new HashSet<long> { 7 };
        Program.Check(AITestRules.EarlierGrave(true, true, before, 7) && !AITestRules.EarlierGrave(true, true, before, 9),
            "TC153. return R3: a grave read while alive is an earlier one, a grave that was not there is not");
        Program.Check(!AITestRules.EarlierGrave(true, true, null, 7) && !AITestRules.EarlierGrave(false, true, before, 7) && !AITestRules.EarlierGrave(true, false, before, 7)
            && AITestRules.EarlierGrave(true, true, before, 7),
            "TC154. return R3: no list read alive, no testcmds.on, arena return off = the loss record is as without the test");

        // merge of ai-character 4c9c6173: the goal 정비 words pass the maintenance form — upgrade requires both item and slot
        bool formOk = true;
        foreach (string wv in new[] { "where=station:UpgradeForge@-46,16", "where=station:UpgradeForge", null })
        {
            var mw = new List<string> { "upgrade", "IronPick", "slot=12" }; if (wv != null) mw.Add(wv);
            formOk &= AITestRules.ParseMaintain(mw, out string fm, out string fi, out int fs, out string fw, out _) && AIMaintenanceRules.Check(new PlanStep("maintain", fi, 1, fw, -1, fs, fm)) == null;
        }
        bool upgradeNoItemRefused = AITestRules.ParseMaintain(new[] { "upgrade", "slot=12" }, out string um, out string ui, out int us, out string uw, out _)
            && AIMaintenanceRules.Check(new PlanStep("maintain", ui, 1, uw, -1, us, um)) != null;
        Program.Check(formOk && upgradeNoItemRefused && AITestRules.ParseMaintain(new[] { "upgrade", "IronPick", "slot=12", "where=chest:1,2" }, out string bm, out string bi, out int bs, out string bw, out _) && AIMaintenanceRules.Check(new PlanStep("maintain", bi, 1, bw, -1, bs, bm)) != null,
            "TC157. goal 정비: upgrade with item+slot accepts station@x,y / bare station / omitted where, refuses omitted item and non-station where");

        var fill = new List<(int slot, int item, int amount)>();
        AITestRules.FillRemember(fill, 12, 5, 1); AITestRules.FillRemember(fill, 13, 5, 1); AITestRules.FillRemember(fill, 12, 5, 1);
        Program.Check(fill.Count == 2 && fill.Exists(f => f.slot == 12 && f.amount == 1) && fill.Exists(f => f.slot == 13), "TC155. fill R6: a slot filled twice is remembered once (fill clear takes 1 from it, not 2)");
        AITestRules.FillRemember(fill, 12, 9, 350);
        Program.Check(fill.Count == 2 && fill.Exists(f => f.slot == 12 && f.item == 9 && f.amount == 350), "TC156. fill R6: the later fill of a slot is the one remembered");
    }

    static void Maintain()
    {
        Program.Check(AITestRules.IsMaintainWord("정비") && AITestRules.IsMaintainWord("maintain") && !AITestRules.IsMaintainWord("보관") && !AITestRules.IsMaintainWord("") && !AITestRules.IsMaintainWord(null),
            "TC100. goal 정비: the host words 정비 / maintain");
        Program.Check(AITestRules.ParseMaintain(new[] { "upgrade", "slot=12", "where=station:UpgradeForge@-46,16" }, out string mode, out string item, out int slot, out string where, out string err)
            && mode == "upgrade" && item == null && slot == 12 && where == "station:UpgradeForge@-46,16" && err == null,
            "TC101. goal 정비 upgrade slot=N where=station:UpgradeForge@x,y");
        Program.Check(AITestRules.ParseMaintain(new[] { "REPAIR", "IronSword" }, out mode, out item, out slot, out where, out _) && mode == "repair" && item == "IronSword" && slot == -1 && where == null
            && AITestRules.ParseMaintain(new[] { "recover" }, out mode, out item, out slot, out where, out _) && mode == "recover" && item == null
            && AITestRules.ParseMaintain(new[] { "upgrade", "where=station:UpgradeForge@1,2", "IronHelm", "slot=3" }, out mode, out item, out slot, out where, out _) && item == "IronHelm" && slot == 3,
            "TC102. goal 정비: an item word, any order after the mode, mode case ignored, slot and where optional");
        Program.Check(!AITestRules.ParseMaintain(new string[0], out _, out _, out _, out _, out string e1) && e1 != null && !AITestRules.ParseMaintain(new[] { "slot=3" }, out _, out _, out _, out _, out _)
            && !AITestRules.ParseMaintain(new[] { "polish" }, out _, out _, out _, out _, out _) && !AITestRules.ParseMaintain(new[] { "upgrade", "slot=x" }, out _, out _, out _, out _, out _)
            && !AITestRules.ParseMaintain(new[] { "upgrade", "slot=-1" }, out _, out _, out _, out _, out _) && !AITestRules.ParseMaintain(new[] { "upgrade", "A", "B" }, out _, out _, out _, out _, out _)
            && !AITestRules.ParseMaintain(new[] { "upgrade", "slot=1", "slot=2" }, out _, out _, out _, out _, out _) && !AITestRules.ParseMaintain(new[] { "upgrade", "where=" }, out _, out _, out _, out _, out _)
            && !AITestRules.ParseMaintain(new[] { "upgrade", "count=2" }, out _, out _, out _, out _, out _),
            "TC103. goal 정비: no mode, an unknown mode, a bad slot, two items, a key twice, an empty where, another key are refused");
        Program.Check(AITestRules.ParseMaintCost(new[] { "12" }, out slot, out mode) && slot == 12 && mode == "upgrade" && AITestRules.ParseMaintCost(new[] { "3", "Repair" }, out slot, out mode) && slot == 3 && mode == "repair"
            && AITestRules.ParseMaintCost(new[] { "3", "reinforce" }, out slot, out mode) && slot == 3 && mode == "reinforce",
            "TC104. maintcost <slot> [repair|reinforce|upgrade] (default upgrade)");
        Program.Check(!AITestRules.ParseMaintCost(new string[0], out _, out _) && !AITestRules.ParseMaintCost(new[] { "x" }, out _, out _) && !AITestRules.ParseMaintCost(new[] { "-1" }, out _, out _)
            && !AITestRules.ParseMaintCost(new[] { "3", "recover" }, out _, out _) && !AITestRules.ParseMaintCost(new[] { "3", "upgrade", "x" }, out _, out _),
            "TC105. maintcost: no slot, a bad slot, recover (it has no cost) and extra words are refused");
    }

    // The sample scripts under Tools/test-scripts are what the parser accepts (a typo there would only show in the game).
    static void Samples()
    {
        string dir = System.IO.Path.Combine(Repo.Root, "Tools", "test-scripts");
        foreach (string name in new[] { "melee-1v1", "melee-corner" })
        {
            string path = System.IO.Path.Combine(dir, name + ".txt");
            bool there = System.IO.File.Exists(path);
            string err = null; List<TestLine> lines = null;
            bool ok = there && AITestScriptRules.Parse(System.IO.File.ReadAllText(path), out lines, out err);
            Program.Check(ok && AITestScriptRules.ValidName(name) && lines.Exists(l => l.Kind == TestLineKind.Mark && l.Begin && l.Name == name) && lines.Exists(l => l.Kind == TestLineKind.Mark && !l.Begin && l.Name == name)
                && lines.Exists(l => l.Text == "/ai upper off") && lines.Exists(l => l.Kind == TestLineKind.WaitTp) && lines.Exists(l => l.Kind == TestLineKind.WaitEnemies),
                $"TC110. sample script {name}.txt parses and marks its scene by its own name" + (there ? err != null ? ": " + err : "" : ": file missing"));
            // 검수 반영 (시험의 질): the give / equip lines of the samples are what the argument parser takes
            int items = 0; string bad = null;
            foreach (var l in lines ?? new List<TestLine>())
            {
                string[] w = l.Text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (l.Kind != TestLineKind.Command || w.Length < 4 || w[2] != "give" && w[2] != "equip") continue;
                items++;
                if (!AITestRules.ParseItemArgs(new List<string>(w).GetRange(3, w.Length - 3), w[2] == "give", out var ia, out string ie) || AITestRules.ItemArgsProblem(false, ia, 20) != null) bad = l.Text + (ie != null ? ": " + ie : "");
            }
            Program.Check(items >= 4 && bad == null, $"TC111. sample script {name}.txt: its give / equip lines pass the argument parser" + (bad != null ? ": " + bad : ""));
            string head = there ? System.IO.File.ReadAllText(path) : "";
            Program.Check(head.Contains("덮어써 없앤다"), $"TC112. sample script {name}.txt says in its head that equip / give slot= replace what is there");
        }
    }
}
