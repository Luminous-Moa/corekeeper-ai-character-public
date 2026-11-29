// BASEWIDENREVIEW2 (X8 ~): 기지 넓히기 1차 — the second independent review (review-impl1.md) fixed: the edge repick holds the widen's door places
// and never takes them for the AI's own edge doors (꼭1), the reseal counts its failures and ends (꼭2), a seal short of blocks counts the
// blocks it can really take and does not spin (꼭3), a stop or seal_fail names the door spots still open (꼭4), the store step waits for the
// host's chest without its 10 min end (꼭5), and the smaller ones taken (하).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX8() { X8Edge(); X8Wired(); X9Reseal(); X10Short(); X11Open(); X12Store(); X13Small(); X14Make(); X15Craft(); }

    // X15 (HEAD 2026-11-19 door_wait): one full look (6 chests at most), then a craft goal through the preparation path — or never, told once; cheap checks go on
    static void X15Craft()
    {
        var w = new WidenDoorWait { X = 4, Y = 10, Item = "WoodDoor", NextUnix = U + 60 };
        AIBaseWiden.DoorWaitLook(w, U + 60); AIBaseWiden.DoorWaitAfterLook(w, U + 300);
        bool noMore = !AIBaseWiden.DoorWaitDue(w, U + 365L * 24 * 3600) && w.Craft == "judge" && w.LookStart == 0;
        var fresh = AIBaseWiden.DoorWaitFresh(w, new[] { AIBaseWiden.SourceBag("Claude") });
        var r = Rec(); r.DoorWait.Add(w); var back = Read(Text(r)).Bases[0].DoorWait[0];
        Program.Check(noMore && fresh.Count == 1 && back.Craft == "judge" && back.NextUnix == long.MaxValue && AIBaseWiden.ShowLine(Dug(new (int, int)[0], Rect(11, -1, 11, 1)), r, 0, "", U).Contains("문·재료가 생기면 닮"),
            "BASEWIDENREVIEW2 X15: a door spot left open gets one full look only (no 1·3·10·30·60 min chest opening after it) — the craft judged next (saved: craft), the cheap check (a bag, a known chest) goes on");
        var noBench = AIBaseWiden.DoorCraftJudge(false, null);
        var noFurnace = AIBaseWiden.DoorCraftJudge(true, new[] { ("Wood", false, false), ("CopperBar", true, false) });
        var can = AIBaseWiden.DoorCraftJudge(true, new[] { ("Wood", false, false), ("CopperBar", true, true) });
        Program.Check(noBench == ("never", "작업대") && noFurnace.craft == "never" && noFurnace.why.Contains("CopperBar") && can == ("want", ""),
            "BASEWIDENREVIEW2 X15: never only when a door can never be made — no bench in the base (not built: 결정) or a smelt-only material (copper bar) with no furnace known; wood short or ore to smelt: a member makes it");
        var s = new WidenState(); AIBaseWiden.Rest(s, "Rester", U);
        var ms = new List<WidenMember> { new WidenMember { Name = "Busy", InBase = true, Idle = false, X = 4, Y = 10 }, new WidenMember { Name = "Rester", InBase = true, Idle = true, X = 4, Y = 9 },
                                         new WidenMember { Name = "Far", InBase = true, Idle = true, X = 40, Y = 40 }, new WidenMember { Name = "Near", InBase = true, Idle = true, X = 6, Y = 10 } };
        Program.Check(AIBaseWiden.CraftMember(ms, s, U + 5, 4, 10) == "Near" && AIBaseWiden.CraftMember(ms.Take(2).ToList(), s, U + 5, 4, 10) == null,
            "BASEWIDENREVIEW2 X15: the craft goal goes to the nearest member that can take work and has no goal (never over a member's goal; none now: asked again)");
        string door = NoComments(Src("AIBaseWidenDoorRun.cs")), run = NoComments(Src("AIBaseWidenRun.cs"));
        Program.Check(door.Contains("AIGoals.SetGoal(server, player, GoalKind.Craft, item, item.ToString(), 1, AIBaseWiden.CraftSourceOf(w.X, w.Y), null, -1, -1, countIs: AIBaseWiden.CraftCountIs);") && door.Contains("if (w.Craft != \"\" && w.Craft != AIBaseWiden.CraftGaveUp) { if (CraftTurn(server, player, rec, w, now)) return true; }")
                      && door.Contains("_wait.Tried.Count < AIBaseWiden.DoorLookMax ?") && door.Contains("if (_full) AIBaseWiden.DoorWaitAfterLook(_wait, unix); else AIBaseWiden.DoorWaitSkip(_wait, _source);")
                      && run.Contains("Idle = (AIBrain.Goal == null || AIBrain.Goal.kind == GoalKind.None) && !AIPlanner.PlanActive,"),
            "BASEWIDENREVIEW2 X15 wiring: the one full look (6 chests) then the craft judged; the chosen member sets itself the craft goal (the existing preparation path: gather, smelt, make), its own cheap check hangs the door");
    }

    // X14 (HEAD 2026-11-19 '문 달 자리가 아예 없는 출구'): a spot made one door wide by walling its sides, then the door; a pull side → the next / open
    static void X14Make()
    {
        var r0 = new HashSet<(int x, int y)> { (0, 4) }; var u = new HashSet<(int x, int y)>(); var inside = new HashSet<(int x, int y)> { (0, 3) };
        var m = new LiveMap(); m.Set(0, 3, '.'); m.Set(0, 4, '.'); m.Set(0, 5, '.'); m.Set(-1, 4, '.'); m.Set(1, 4, 'm');
        bool exitOk = AIBaseWiden.ExitSpotOk((0, 4), false, r0, u, inside, m.Cell, out _, out _);
        var make = AIBaseWiden.SpotMake((0, 4), false, r0, u, inside, m.Cell, out var a, out var o);
        m.Set(1, 4, '#'); var one = AIBaseWiden.SpotMake((0, 4), false, r0, u, inside, m.Cell, out _, out _);
        m.Set(1, 4, '='); var floor = AIBaseWiden.SpotMake((0, 4), false, r0, u, inside, m.Cell, out _, out _);
        m.Set(1, 4, '.'); inside.Add((1, 4)); var baseTile = AIBaseWiden.SpotMake((0, 4), false, r0, u, inside, m.Cell, out _, out _);
        Program.Check(!exitOk && make != null && make.SequenceEqual(new[] { (-1, 4), (1, 4) }) && a == (0, 3) && o == (0, 5) && one.SequenceEqual(new[] { (-1, 4) }) && floor == null && baseTile == null,
            "BASEWIDENREVIEW2 X14: no tile between two walls — a spot is made by walling its open side tiles (ground, a mushroom broken first); a floor side (a pull kind) or a base tile never: the next candidate");
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhSeal;
        var e = new WidenLostDoor { Kind = WidenLostDoor.Fell, HasSpot = true, SX = 21, SY = 20, AX = 21, AY = 19, OX = 21, OY = 21 }; e.Make.AddRange(new[] { (20, 20), (22, 20) }); d.LostDoors.Add(e);
        var lm = new LiveMap(); lm.Fill(Rect(11, -1, 11, 1), '.'); lm.Set(20, 20, '.'); lm.Set(22, 20, 'm');
        var p = AIBaseWiden.SealTiles(d, new (int, int)[0], null, lm.Cell);
        var text = Text(Rec(d)); var back = Read(text).Bases[0].Digs[0].LostDoors[0];
        Program.Check(p.Walls.Contains((20, 20)) && p.Walls.Contains((22, 20)) && p.Breaks.Contains((22, 20)) && !p.Done && back.Make.SequenceEqual(new[] { (20, 20), (22, 20) }) && text.Contains("\"make\""),
            "BASEWIDENREVIEW2 X14: the seal walls a made spot's side tiles before the door step (saved with the item: make)");
        lm.Set(20, 20, '#'); for (int i = 0; i < 3; i++) AIBaseWiden.SealFailed(d, (22, 20), SealMiss.ModRefused);
        var p2 = AIBaseWiden.SealTiles(d, new (int, int)[0], null, lm.Cell); var said = AIBaseWiden.SealNote(d, p2);
        Program.Check(p2.MakeFailed.SequenceEqual(new[] { (21, 20) }) && e.State == WidenLostDoor.Open && said.Exists(x => x.n == (21, 20)) && d.LeftOpen.Exists(x => x.X == 21 && x.Y == 20) && AIBaseWiden.SealTiles(d, new (int, int)[0], null, lm.Cell).Done,
            "BASEWIDENREVIEW2 X14: a side wall that cannot stand (three failures) — the spot left open and told, as before (직접 막아 줘), and the seal ends");
    }

    // 하1 · 하3 · 하7 · 하8 · 하12 · 하13 · 하14
    static void X13Small()
    {
        var s = new WidenState(); AIBaseWiden.Rest(s, "Rester", U);
        var ms = new List<WidenMember> { new WidenMember { Name = "Rester", InBase = true, Doors = 1, X = 1 }, new WidenMember { Name = "Far", InBase = false, Doors = 2, X = 2 },
                                         new WidenMember { Name = "Me", InBase = true, Busy = true, Doors = 1, X = 9 }, new WidenMember { Name = "Free", InBase = true, Doors = 1, X = 5 } };
        var bags = AIBaseWiden.DoorBags(ms, "Me", s, U + 10, 0, 0);
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhDoor; var e = new WidenLostDoor { HasSpot = true, SX = 0, SY = 10 };
        var f = new DoorFacts { Worker = "Me" }; f.Bags.AddRange(AIBaseWiden.DoorBags(ms.Take(2).ToList(), "Me", s, U + 10, 0, 0)); f.BaseChests.Add((3, 3));
        var src = AIBaseWiden.DoorSource(d, e, f);
        Program.Check(bags.SequenceEqual(new[] { ("Free", 1), ("Me", 1) }) && src.src == AIBaseWiden.SrcLook,
            "BASEWIDENREVIEW2 하1: ③ only bags of members that can take the work now (and the worker's own) — a resting or far member's door never ③, ④ ~ ⑥ go on (no 2 min empty turns for 30 min)");
        var j = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); var es = new WidenState();
        bool due0 = AIBaseWiden.EdgeDue(es, j, "A", U), far1 = AIBaseWiden.EdgeFar(es, j, "A", U), due10 = AIBaseWiden.EdgeDue(es, j, "A", U + 10), far2 = AIBaseWiden.EdgeFar(es, j, "A", U + 30), due30 = AIBaseWiden.EdgeDue(es, j, "A", U + 60);
        bool t0 = AIBaseWiden.EdgeTableDue(es, j, U), t4 = AIBaseWiden.EdgeTableDue(es, j, U + 4), t5 = AIBaseWiden.EdgeTableDue(es, j, U + 5);
        Program.Check(due0 && far1 && !due10 && !far2 && due30 && !t0 && !t4 && t5,
            "BASEWIDENREVIEW2 하3 · 하12: a far member in the edge table tries again every 30 s, logged once (no log nor save each second); a restart's edge table made 5 s after the first look");
        var allow = new ChestPlaceDecision { Checked = true, Allow = true }; var spare = new ChestPlaceDecision { Checked = true, Allow = false, Assign = "chest:2,1" };
        Program.Check(AIBaseWiden.StoreTakes(allow, (AIBaseWiden.StoreMake, "")) && !AIBaseWiden.StoreTakes(allow, (AIBaseWiden.StoreChest, "chest:1,1")) && AIBaseWiden.StoreTakes(spare, (AIBaseWiden.StoreChest, "chest:2,1"))
                      && !AIBaseWiden.StoreTakes(spare, (AIBaseWiden.StoreBag, "")) && !AIBaseWiden.StoreTakes(new ChestPlaceDecision(), (AIBaseWiden.StoreMake, "")),
            "BASEWIDENREVIEW2 하7: the chest decision taken ('놓는 중', a spare's [블록]) only when the pick uses it — judging each block kind takes nothing");
        var walk = new HashSet<(int x, int y)> { (-1, 0), (1, 0) };   // a corridor 1 wide along x
        var room = new HashSet<(int x, int y)>(Rect(-1, -1, 1, 1)); room.Remove((0, 0));
        var end = new HashSet<(int x, int y)> { (-1, 0) };
        Program.Check(!AIBaseWiden.ChestSpotLocalOk((0, 0), walk.Contains) && AIBaseWiden.ChestSpotLocalOk((0, 0), room.Contains) && AIBaseWiden.ChestSpotLocalOk((0, 0), end.Contains),
            "BASEWIDENREVIEW2 하8: a new block chest never cuts a corridor 1 wide (its walkable sides joined round it), in a room or at a dead end it may stand");
        string a = AIBaseWiden.NoDoorText(1, 2, "작업대가 없어"), b = AIBaseWiden.NoDoorText(1, 2, "재료(Wood 4)"), c = AIBaseWiden.NoDoorText(1, 2, "");
        Program.Check(a.Contains("만들 작업대도 없어서") && !a.Contains("없어도") && b.Contains("만들 재료(Wood 4)도 모자라서") && c.Contains("만들 재료도 없어서"),
            "BASEWIDENREVIEW2 하13: the open exit's line says what is short (재료(…) · 작업대) in plain words");
        int left = -1; int k1 = AIBaseWiden.KeepShare(30, 20, ref left), k2 = AIBaseWiden.KeepShare(30, 20, ref left), k3 = AIBaseWiden.KeepShare(0, 5, ref left);
        Program.Check(k1 == 20 && k2 == 10 && k3 == 0,
            "BASEWIDENREVIEW2 하14: KeepFor is one count over every natural wall block kind (20 dirt + 10 stone of 30), not the whole count for each kind");
        string share = NoComments(Src("AIShare.Tidy.cs")), door = NoComments(Src("AIBaseWidenDoorRun.cs")), store = NoComments(Src("AIBaseWidenStoreRun.cs")), sort = NoComments(Src("AIShare.ChestSort.cs"));
        Program.Check(share.Contains("keepWiden: trigger == \"T1\"") && door.Contains("f.Bags.AddRange(AIBaseWiden.DoorBags(members, Me,") && door.Contains("var r = AIBase.StoredRow(id, x, y, n, false);") && door.Contains("if (!AIChestSort.StoredOk(r)) return;") && Src("AIBase.cs").Contains("if (r.MayTake > 0) r.HostUsing = AIHostUse.Using(AIBaseTidyRun.HostUse(), x, y, 1, 1);")   /* 가방 남김 후속 review.md 중요-1: the host check moved into the shared StoredRow / StoredOk */
                      && door.Contains("_back = new TakeSkill(_chest, _item, put - _n)") && door.Contains("AIBaseTidyRun.Tell(AIBaseWiden.NoDoorText(_e.SX, _e.SY, why));")
                      && store.Contains("PathOk = t => AIBaseWiden.ChestSpotLocalOk(") && !Body(sort, "public static ChestPlaceDecision WidenChestCheck(").Contains("ChestTaken("),
            "BASEWIDENREVIEW2 하 wiring: T1 only keeps (14), ③ filtered (1), ④ skips the host's open chest (2), door_store takes the member's own doors back (5), the open line (13), the chest spot's local path rule (8), the widen check takes nothing by itself (7)");
    }

    // 꼭5 (A8 · D19): the store step's 10 min end held while the host has the chest open; 30 min of it → put in; the start forgotten when not using
    static void X12Store()
    {
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhStore; d.PhaseUnix = U; d.State = BasePlanDig.Doing; var rec = Rec(d); var s = new WidenState();
        var since = new Dictionary<string, long>();
        bool w0 = AIBaseWiden.StoreHostWait(since, "k", true, U + 60);          // the host opens it at 1 min
        s.StoreWaitAt[d.Id] = U + 600; s.Touch(d.Id, U + 600);
        string at10 = AIBaseWiden.Clock(d, s, U + 600, true, 0, rec);
        bool w29 = AIBaseWiden.StoreHostWait(since, "k", true, U + 60 + 29 * 60), w30 = AIBaseWiden.StoreHostWait(since, "k", true, U + 60 + 30 * 60);
        s.StoreWaitAt[d.Id] = U + 29 * 60; s.Touch(d.Id, U + 29 * 60);
        string at29 = AIBaseWiden.Clock(d, s, U + 29 * 60, true, 0, rec);
        Program.Check(!w0 && at10 == "" && d.Open && !w29 && w30 && at29 == "" && d.Open,
            "BASEWIDENREVIEW2 꼭5: the host has the block chest open — the store step's 10 min end is not counted while its skill waits; 30 min of the host using it → put in anyway (A8 first, D19)");
        bool free = AIBaseWiden.StoreHostWait(since, "k", false, U + 40 * 60), again = AIBaseWiden.StoreHostWait(since, "k", true, U + 41 * 60);
        Program.Check(free && !again && since["k"] == U + 41 * 60,
            "BASEWIDENREVIEW2 꼭5: the host closed the chest — its start forgotten; opened again later it counts from then (never at once '30분째')");
        var d2 = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d2.Phase = AIBaseWiden.PhStore; d2.PhaseUnix = U; var s2 = new WidenState();
        s2.StoreWaitAt[d2.Id] = U + 100;   // a stale mark (the skill went off)
        string stale = AIBaseWiden.Clock(d2, s2, U + 600, true, 0, Rec(d2));
        var d3 = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d3.Phase = AIBaseWiden.PhStore; d3.PhaseUnix = U; var s3 = new WidenState();
        s3.StoreWaitAt[d3.Id] = U + 43 * 60;
        string cap = AIBaseWiden.Clock(d3, s3, U + 43 * 60, true, 0, Rec(d3));
        Program.Check(stale == "done" && cap == "done",
            "BASEWIDENREVIEW2 꼭5: no fresh wait mark (the skill is not waiting) → the 10 min end as before; a hard cap at 10 + 30 + 2 min after the step's start");
    }

    // 꼭4 · 하10: a job stopped after its dig (the second stop, seal_fail, the move) names the door spots still open, not only its last R
    static void X11Open()
    {
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhDoor; var rec = Rec(d); var s = new WidenState();
        s.LastR[d.Id] = new List<(int x, int y)>();   // the seal is over: its R empty (the stop said "0칸" before)
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, State = WidenLostDoor.Pending, HasSpot = true, SX = 0, SY = 10 });
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, State = WidenLostDoor.Hung, HasSpot = true, SX = 1, SY = 10 });
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Inside, State = WidenLostDoor.Open, HasSpot = true, SX = 2, SY = 10 });
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Inside, State = WidenLostDoor.Open, HasSpot = true, SX = 3, SY = 10 });
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Side, State = WidenLostDoor.Pending, HasKeep = true, KX = 5, KY = 10 });
        rec.DoorWait.Add(new WidenDoorWait { X = 2, Y = 10 });
        var openAt = AIBaseWiden.OpenAtStop(rec, s);
        var other = new BasePlanDig { Id = "other", State = BasePlanDig.Doing, Phase = AIBaseWiden.PhDoor };
        var digging = new BasePlanDig { Id = "digging", State = BasePlanDig.Doing, Phase = AIBaseWiden.PhDig };
        var closed = new BasePlanDig { Id = "closed", State = BasePlanDig.Stopped, Phase = AIBaseWiden.PhDoor };
        var mixed = new BasePlanRecord();
        mixed.Digs.AddRange(new[] { digging, d, closed, other });
        mixed.DoorWait.AddRange(rec.DoorWait);
        s.LastR[other.Id] = new List<(int, int)> { (3, 10), (6, 10) };
        s.LastR[digging.Id] = s.LastR[closed.Id] = new List<(int, int)> { (9, 10) };
        Program.Check(AIBaseWiden.OpenAtStop(null, s).Count == 0 &&
            AIBaseWiden.OpenAtStop(mixed, s).SequenceEqual(new[] { (0, 10), (3, 10), (5, 10), (6, 10) }),
            "Host stop and base move report each opening once in job order, skipping closed jobs and jobs still digging");
        var ids = AIBaseWiden.HostStop(rec, s, U);
        string said = AIBaseWiden.StopText(0, new List<string>(), ids, openAt.Count, openAt), moved = AIBaseWiden.MovedText(openAt);
        Program.Check(openAt.SequenceEqual(new[] { (0, 10), (3, 10), (5, 10) }) && ids.SequenceEqual(new[] { d.Id }) && said.Contains("3칸") && said.Contains("(0,10)") && said.Contains("직접 막아 줘") && moved.Contains("(0,10)") && AIBaseWiden.MovedText(new List<(int x, int y)>()) == "",
            "BASEWIDENREVIEW2 꼭4 · 하10: the second stop in the door step names the exit spot with no door yet (and a side's kept tile, a spot left open no door_wait looks after) — never '열린 곳 0칸' over a hole; the base move says the same");
    }

    // 꼭3 · 하2: the blocks a member may take (one filter for Pick and the take), the shortage written once, nobody picked without them
    static void X10Short()
    {
        var mem = new[] { (1, 1, "DirtBlock", 20), (2, 2, "StoneBlock", 10), (3, 3, "DirtBlock", 30), (4, 4, "DirtBlock", 5) };
        var rows = AIBaseWiden.BlocksTakeable(mem, t => t != (2, 2), t => t == (3, 3), (item, x, y, n) => x == 1 ? 0 : n);
        Program.Check(rows.Count == 1 && rows[0] == (4, 4, "DirtBlock", 5),
            "BASEWIDENREVIEW2 꼭3 · 하2: the chest blocks counted only as the seal can take them — not the host's share (0 allowed), not a chest gone (remembered only), not one the host has open (another chest first)");
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhSeal;
        bool first = AIBaseWiden.SealShortSet(d, 12), again = AIBaseWiden.SealShortSet(d, 12), more = AIBaseWiden.SealShortSet(d, 9);
        var s = new WidenState();
        var who = AIBaseWiden.Pick(d, s, new List<WidenMember> { new WidenMember { Name = "Claude", InBase = true, Blocks = rows.Sum(r => r.may) } }, 0, U, 0, 0);
        AIBaseWiden.Claim(d, s, "Claude", U); AIBaseWiden.TurnEnd(d, s, "Claude", U);
        var after = AIBaseWiden.Pick(d, s, new List<WidenMember> { new WidenMember { Name = "Claude", InBase = true, Blocks = 0 } }, 0, U + 5, 0, 0);
        Program.Check(first && !again && more && d.SealShort == 9 && who == null && s.Worker(d.Id) == null && after == null,
            "BASEWIDENREVIEW2 꼭3: the shortage written once (the same one again: no log, no save — a new number: once more); the worker let go at the shortage; a member whose takeable blocks are short is never picked again (no 1 s loop)");
    }

    // 꼭2 · 하11: the reseal counts its failures (three → left open, told), breaks a natural object, leaves a pull open with its why, keeps the way in — and ends
    static void X9Reseal()
    {
        var T = Rect(3, -1, 5, 1).ToList();
        var d = MadeJob(T, a => { a.Set(3, 2, '.'); a.Set(5, 2, '.'); }, out var b0);
        d.Resealed = true;
        d.Reseal.AddRange(AIBasePlanRules.ToRuns(new[] { (3, 2), (5, 2), (6, -1), (6, 0), (6, 1) }));
        var m = Room(); m.Fill(T, '.'); m.Set(3, 2, '.'); m.Set(5, 2, '.'); m.Set(6, -1, '.'); m.Set(6, 0, 'm'); m.Set(6, 1, '=');
        for (int i = 0; i < 3; i++) AIBaseWiden.SealFailed(d, (6, -1), SealMiss.GameRefused);
        bool notCounted = AIBaseWiden.SealFailed(d, (5, 2), SealMiss.Mob) == 0;
        var p = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(notCounted && p.Walls.SequenceEqual(new[] { (6, 0), (5, 2) }) && p.Breaks.SequenceEqual(new[] { (6, 0) }) && !p.R.Contains((3, 2))
                      && p.LeftOpen.Exists(l => l.n == (6, -1) && l.why == "세 번 막지 못함") && p.LeftOpen.Exists(l => l.n == (6, 1) && l.why == "깐 바닥"),
            "BASEWIDENREVIEW2 꼭2 · 하11: the seal after the edge — three failures at a tile leave it open, a pull kind (floor) is left open with its why, a mushroom broken first, the original way in (rim0 beside the room) never walled");
        var said = AIBaseWiden.SealNote(d, p);
        m.Set(6, 0, '#'); m.Set(5, 2, '#');
        var p2 = AIBaseWiden.SealTiles(d, b0, null, m.Cell);
        Program.Check(said.Count == 2 && d.LeftOpen.Count == 2 && p2.Done && AIBaseWiden.After(d, AIBaseWiden.PhSeal, true) == AIBaseWiden.PhStore,
            "BASEWIDENREVIEW2 꼭2: the tiles left open told once and written (left_open), the rest walled → the reseal is done and goes on to store (it never presses the same tile every 3 min forever)");
    }

    // 꼭1: the keeps (hung · shared · open spots, a kept exit — a host's door too —, door_wait), the repick's split, the guard's pickup
    static void X8Edge()
    {
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhEdge;
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, State = WidenLostDoor.Hung, HasSpot = true, SX = 1, SY = 10 });
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Inside, State = WidenLostDoor.Open, HasSpot = true, SX = 2, SY = 10 });
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Side, State = WidenLostDoor.Kept, EX = 3, EY = 9, HasKeep = true, KX = 3, KY = 10 });
        d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, State = WidenLostDoor.Pending, HasSpot = true, SX = 7, SY = 10 });
        var keep = AIBaseWiden.EdgeKeeps(d, new[] { (4, 10) });
        Program.Check(keep.SetEquals(new[] { (1, 10), (2, 10), (3, 9), (4, 10) }),
            "BASEWIDENREVIEW2 꼭1: the widen's door places on the edge — hung and open spots, a kept exit's door (the host's too), the door_wait spots; never a pending one");
        var gaps = new[] { (0, 10), (1, 10), (2, 10), (3, 9), (4, 10), (5, 10) };
        var own = new HashSet<(int x, int y)> { (1, 10) };
        var r = AIBaseWiden.RepickKeeps(gaps, keep, t => own.Contains(t));
        var none = AIBaseWiden.RepickKeeps(gaps, new HashSet<(int x, int y)> { (3, 9), (2, 10) }, t => own.Contains(t));
        Program.Check(r.held.SequenceEqual(new[] { (1, 10), (2, 10), (3, 9), (4, 10) }) && r.door == (1, 10) && none.held.Count == 2 && none.door == null,
            "BASEWIDENREVIEW2 꼭1: the repick holds every widen place on the new gaps; the plan's door (old one inside) is only an own door the pick adopted — a host's door or an empty spot never");
        var widen = new HashSet<(int x, int y)>(r.held);
        Program.Check(!AIBaseEdgeCore.OffPlanDoor((1, 10), (9, 9), widen) && !AIBaseEdgeCore.OffPlanDoor((9, 9), (9, 9), widen) && AIBaseEdgeCore.OffPlanDoor((8, 8), (9, 9), widen),
            "BASEWIDENREVIEW2 꼭1: the guard's 'own door off the plan's door tile → move / pick up' never names a widen door place (nor the plan's door); another own door still");
    }

    static void X8Wired()
    {
        string edge = NoComments(Src("AIEdge.cs")), guard = NoComments(Src("AIEdge.Guard.cs")), mem = NoComments(Src("AIMemory.cs"));
        string repick = Body(edge, "public static string WidenRepick(");
        Program.Check(!repick.Contains("s.doors[") && repick.Contains("var keeps = AIBaseWiden.RepickKeeps(newGaps, keepDoors, t => s.doors.ContainsKey(new int2(t.x, t.y)));") && repick.Contains("foreach (var t in keeps.held) s.widen.Add(new int2(t.x, t.y));")
                      && edge.Contains("!s.walls.ContainsKey(t) && !s.widen.Contains(t)) gap.tiles.Add((t.x, t.y));") && edge.Contains("s.door = null; s.doorSidesEW = null; s.widen.Clear();")
                      && edge.Contains("d.edgeWiden = wd.ToArray();") && edge.Contains("s.widen.Add(new int2(d.edgeWiden[i], d.edgeWiden[i + 1]));") && mem.Contains("public int[] edgeWiden = new int[0];")
                      && guard.Contains("if (!AIBaseEdgeCore.OffPlanDoor((d.x, d.y),") && guard.Contains("dugOut += AIBaseGuard.WidenOut(scan, t => s.widen.Contains(new int2(t.x, t.y))"),
            "BASEWIDENREVIEW2 꼭1 wiring: WidenRepick writes no edge door (the host's door stays a host door, owndoor never), the widen places held (saved in memory.json), never filled, no breach, never an own door to move");
        string steps = NoComments(Src("AIBaseWidenSteps.cs"));
        Program.Check(steps.Contains("foreach (var r in BlockRows(server, player)) n += r.may;") && Body(steps, "internal static (Entity chest, ObjectID item, int n)? BlockChest(").Contains("foreach (var r in BlockRows(server, player))")
                      && steps.Contains("t => AIHostUse.Using(use, t.x, t.y, 1, 1)") && steps.Contains("if (!AIBaseWiden.SealShortSet(d, need)) return;")
                      && steps.IndexOf("AIBaseWiden.TurnEnd(d, AIBasePlan.Widen, Me, AIBasePlan.Unix);", steps.IndexOf("Short(d, left);", StringComparison.Ordinal), StringComparison.Ordinal) > 0,
            "BASEWIDENREVIEW2 꼭3 wiring: BlocksOf and BlockChest on one filter (BlockRows), the host's open chest skipped, the shortage logged and saved once, the worker let go at it");
        Program.Check(Body(steps, "static void Ended(BasePlanDig d, string why)").Contains("var left = AIBaseWiden.OpenLeft(d, AIBasePlan.Widen, AIBasePlan.WidenRecord());"),
            "BASEWIDENREVIEW2 꼭4 · 하10 wiring: seal_fail reads the open tiles with the door spots");
    }
}
