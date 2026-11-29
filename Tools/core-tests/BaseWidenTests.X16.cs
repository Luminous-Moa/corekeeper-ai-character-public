// BASEWIDENREVIEW3 (X16 ~): 기지 넓히기 1차 — the narrow re-review (review-impl2.md) fixed: every pick holds the widen places of the whole record
// (꼭1′, an older build's memory moved: 하H), a widen door gone is a breach again (꼭A), the door craft goal counts what it makes (꼭B), the craft
// goal given again a few times (꼭C), and the smaller ones (하).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX16() { X16Keeps(); X17Breach(); X18Count(); X19Again(); X20MakeOff(); }

    // 하A: a made spot's wall never stands on another way out (a door_wait spot's outside, another exit's outside, the way in left)
    static void X20MakeOff()
    {
        var d = ExitJob(new[] { (1, 3) }, out var b0);
        var m = ExitMap(false); m.Set(1, 3, '.'); m.Set(-1, 4, '.');
        var r0 = AIBaseWiden.SealTiles(d, b0, null, m.Cell, raw: true);
        var free = AIBaseWiden.LostDoors(d, r0, b0, m.Cell).SingleOrDefault();
        var held = AIBaseWiden.LostDoors(d, r0, b0, m.Cell, new[] { (-1, 4) }).SingleOrDefault();
        var r = Rec(); r.DoorWait.Add(new WidenDoorWait { X = -2, Y = 5, AX = -2, AY = 4, OX = -1, OY = 4 });
        var viaRec = AIBaseWiden.LostDoors(d, r0, b0, m.Cell, AIBaseWiden.WaitTiles(r)).SingleOrDefault();
        Program.Check(free != null && free.Make.Contains((-1, 4)) && held != null && !held.Make.Contains((-1, 4)) && viaRec != null && !viaRec.Make.Contains((-1, 4))
                      && AIBaseWiden.WaitTiles(r).SequenceEqual(new[] { (-2, 5), (-2, 4), (-1, 4) }),
            "BASEWIDENREVIEW3 하A: a spot made by walls never walls another exit's outside tile (a door_wait spot's a · o, an old exit's o, the way in left) — that exit would face a wall");
        string seal = NoComments(Src("Core/AIBaseWidenSeal.cs")), steps = NoComments(Src("AIBaseWidenSteps.cs"));
        string sf = Body(seal, "static void SpotFor(");
        Program.Check(sf.Contains("if (m == null || MadeOn(o) || m.Exists(Taken)) return null;") && sf.Contains("before.Exists(b => b.Make.Contains(o))")
                      && Body(seal, "public static List<WidenLostDoor> LostDoors(").Contains("foreach (var e in d.Exits0) { noWall.Add((e.X, e.Y)); noWall.Add((e.OX, e.OY)); }")
                      && steps.Contains("AIBaseWiden.JudgeDoors(d, r0, AIBasePlan.WidenBaseNow(), Live(server, player), AIBaseWiden.WaitTiles(rec));"),
            "BASEWIDENREVIEW3 하A wiring: the made walls kept off the exits, their outside tiles, the spots judged before, the door_wait tiles, the way in left; a later spot never faces a made wall");
    }

    // 꼭C (사용자 답 2026-11-19): the craft goal given again 30 min after it was seen gone, 3 at most then told once; a never judged again (a station built: again)
    static void X19Again()
    {
        var w = new WidenDoorWait { X = 4, Y = 10, Item = "WoodDoor", Craft = "want" };
        AIBaseWiden.CraftGiven(w, "Near", U);
        bool on = AIBaseWiden.CraftWatch(w, U + 4000, m => m == "Near") == "" && w.Craft == "goal:Near";
        string gone = AIBaseWiden.CraftWatch(w, U + 100, m => false); bool goneState = w.Craft == AIBaseWiden.CraftAgain;
        string wait = AIBaseWiden.CraftWatch(w, U + 100 + 1799, null); string again = AIBaseWiden.CraftWatch(w, U + 100 + 1800, null);
        Program.Check(on && gone == "gone" && goneState && wait == "" && again == "want" && w.Craft == "want" && w.CraftN == 1,
            "BASEWIDENREVIEW3 꼭C 답1: the member still on its door goal is left alone (however long); the goal gone (the LLM changed it, it failed, its member left) → given again 30 min later");
        AIBaseWiden.CraftGiven(w, "Near", U + 2000); AIBaseWiden.CraftWatch(w, U + 2100, m => false); AIBaseWiden.CraftWatch(w, U + 4000, null);
        AIBaseWiden.CraftGiven(w, "Far", U + 4000); AIBaseWiden.CraftWatch(w, U + 4100, m => false);
        string up = AIBaseWiden.CraftWatch(w, U + 6000, null); string after = AIBaseWiden.CraftWatch(w, U + 99999, null);
        string said = AIBaseWiden.CraftText("gaveup", 4, 10, "", "Near", "WoodDoor", null);
        Program.Check(w.CraftN == 3 && up == "gaveup" && w.Craft == AIBaseWiden.CraftGaveUp && after == "" && said.Contains("3번") && said.Contains("열어 둘게"),
            "BASEWIDENREVIEW3 꼭C 답1: 3 goals at most (the first included) — then left open and told once; nothing after (the cheap check only)");
        var old = new WidenDoorWait { X = 4, Y = 10, Craft = "goal:Gemini" };
        bool oldNow = AIBaseWiden.CraftWatch(old, U, m => true) == "want" && old.CraftN == 1;
        var r = Rec(); var w2 = new WidenDoorWait { X = 4, Y = 10, Item = "WoodDoor", Craft = "goal:Near", CraftAt = U + 5, CraftN = 2 }; r.DoorWait.Add(w2);
        var text = Text(r); var back = Read(text).Bases[0].DoorWait[0];
        var r0 = Rec(); r0.DoorWait.Add(new WidenDoorWait { X = 4, Y = 10, Craft = "want" }); var back0 = Read(Text(r0)).Bases[0].DoorWait[0];
        Program.Check(oldNow && back.CraftAt == U + 5 && back.CraftN == 2 && text.Contains("\"craft_at\"") && text.Contains("\"craft_n\":2") && back0.CraftAt == 0 && back0.CraftN == 0 && !Text(r0).Contains("craft_at"),
            "BASEWIDENREVIEW3 꼭C: craft_at · craft_n saved (an older file: 0 — a goal: with no craft_at is taken up at once, counted as given once)");
        var nv = new WidenDoorWait { X = 4, Y = 10, Craft = "judge" };
        string t1 = AIBaseWiden.CraftJudged(nv, "never", U);
        string quiet = AIBaseWiden.CraftWatch(nv, U + 299, null); string rj = AIBaseWiden.CraftWatch(nv, U + 300, null);
        string still = AIBaseWiden.CraftJudged(nv, "never", U + 300);
        nv.CraftN = 3; AIBaseWiden.CraftWatch(nv, U + 600, null); string back2 = AIBaseWiden.CraftJudged(nv, "want", U + 600);
        var first = new WidenDoorWait { Craft = "judge" }; string f = AIBaseWiden.CraftJudged(first, "want", U);
        Program.Check(t1 == "never" && quiet == "" && rj == "rejudge" && still == "" && nv.Craft == "want" && back2 == "again" && nv.CraftN == 0 && f == "" && first.Craft == "want",
            "BASEWIDENREVIEW3 꼭C 답2: a never (no bench, no furnace known) told once, judged again every 5 min quietly; a station built later → made again, the goals counted from 0 (told once)");
        var ms = new List<WidenMember> { new WidenMember { Name = "A", Stations = new HashSet<string> { "WoodenWorkBench" } }, new WidenMember { Name = "B", Stations = new HashSet<string> { "Furnace" } }, new WidenMember { Name = "C" } };
        Program.Check(AIBaseWiden.StationKnown(new[] { "Furnace" }, ms) && !AIBaseWiden.StationKnown(new[] { "Furnace" }, ms.Take(1)) && !AIBaseWiden.StationKnown(new[] { "SmelterKiln" }, ms),
            "BASEWIDENREVIEW3 하C: 'no furnace known' is judged on every member's memory (B knows one: the door can be made), not the one member looking");
        Func<string, string> ko = s => s == "WoodDoor" ? "나무 문" : s == "CopperBar" ? "구리 주괴" : s;
        string nb = AIBaseWiden.CraftText("never", 4, 10, "작업대", "Near", "WoodDoor", ko), nf = AIBaseWiden.CraftText("never", 4, 10, AIBaseWiden.DoorCraftJudge(true, new[] { ("CopperBar", true, false) }).why, "Near", "WoodDoor", ko);
        string gv = AIBaseWiden.CraftText("give", 4, 10, "", "Claude", "WoodDoor", ko);
        Program.Check(nb.Contains("작업대가 기지에 없어서") && !nb.Contains("만들 만들") && nf.Contains("구리 주괴를 만들 화로를 아무도 몰라서") && !nf.Contains("CopperBar") && gv.Contains("Claude가 나무 문을 만들게") && !gv.Contains("WoodDoor")
                      && AIBaseWiden.CraftNote(4, 10).Contains("기지 출구 (4,10)에 달 문 만들기") && AIBaseWiden.CraftSourceOf(4, 10).Contains("출구 (4,10)에 달 문 만들기") && AIBaseWiden.IsCraftSource(AIBaseWiden.CraftSourceOf(4, 10)) && AIBaseWiden.CraftSourceOf(4, 10) != "host" && !AIBaseWiden.CraftSourceOf(4, 10).StartsWith("llm") && !AIBaseWiden.IsCraftSource("llm:Claude#3"),
            "BASEWIDENREVIEW3 하D · 꼭C 답3: the words name the items by their Korean names, no doubled '만들'; the upper LLM sees what the goal is for in words (note), no code word");
        string door = NoComments(Src("AIBaseWidenDoorRun.cs")), turn = Body(door, "static bool CraftTurn("), report = NoComments(Src("AIPlanReport.cs")), run = NoComments(Src("AIBaseWidenRun.cs"));
        Program.Check(turn.Contains("string what = AIBaseWiden.CraftWatch(w, unix, m => m == Me ? AIBrain.Goal != null && AIBrain.Goal.IsReal && AIBaseWiden.IsCraftSource(AIBrain.Goal.source) : Array.Exists(AIAgent.All,")
                      && turn.Contains("if (w.Craft == \"judge\" || what == \"rejudge\")") && turn.Contains("AIBaseWiden.StationKnown(kinds.ConvertAll(k => k.ToString()), members)")
                      && turn.Contains("if (AIBrain.Goal != null && AIBrain.Goal.IsReal || AIPlanner.PlanActive) return false;") && turn.Contains("AIBrain.Goal.note = AIBaseWiden.CraftNote(w.X, w.Y);")
                      && turn.Contains("AIBaseWiden.CraftGiven(w, Me, unix);") && turn.Contains("if (w.CraftN == 1) AIBaseTidyRun.Tell(")
                      && turn.Contains("1, AIBaseWiden.CraftSourceOf(w.X, w.Y), null, -1, -1, countIs: AIBaseWiden.CraftCountIs);") && run.Contains("Stations = rec.DoorWait.Exists(x => x.Craft == \"judge\" || x.Craft == \"never\") ? StationsNow(server, player, now) : null,"),
            "BASEWIDENREVIEW3 꼭C wiring: the holder looks at its own goal, a never judged again on every member's stations, given only when no goal and no plan run now (never cut), the LLM sees what it is for in words (the source as goal_now.by, the note), told once");
    }

    // 꼭B: the craft goal counts more (one door made from now); a door in a bag or a known chest is hung first (no goal)
    static void X18Count()
    {
        var w = new WidenDoorWait { X = 4, Y = 10, Item = "WoodDoor", Craft = "want" };
        var none = new DoorFacts(); var bag = new DoorFacts(); bag.Bags.Add(("Near", 1));
        var chest = new DoorFacts(); chest.KnownChests.Add((3, 4, 1));
        var skipped = new DoorFacts(); skipped.KnownChests.Add((3, 4, 1)); var ws = new WidenDoorWait { X = 4, Y = 10, Skip = { "chest:3,4", "bag:Near" } };
        var craftOnly = new DoorFacts { CanCraft = true };
        Program.Check(AIBaseWiden.CraftCountIs == AIGoalCount.More && AIGoalCount.Resolve(AIBaseWiden.CraftCountIs, false) == AIGoalCount.More
                      && AIBaseWiden.CraftGive(w, none) && !AIBaseWiden.CraftGive(w, bag) && !AIBaseWiden.CraftGive(w, chest) && AIBaseWiden.CraftGive(ws, skipped) && !AIBaseWiden.CraftGive(ws, bag) && AIBaseWiden.CraftGive(w, craftOnly),
            "BASEWIDENREVIEW3 꼭B: two door_wait spots, a free member with one door — the craft goal counts more (a door made from now, not a total of one that ends at once), and no goal while a bag or a known chest holds a door (the cheap check hangs it); a chest refused this round counts as none");
        string door = NoComments(Src("AIBaseWidenDoorRun.cs")); string turn = Body(door, "static bool CraftTurn(");
        Program.Check(turn.IndexOf("string held = AIBaseWiden.CraftHeld(w, Facts(server, player, null, members, (w.X, w.Y), w.Item, false));", StringComparison.Ordinal) > 0
                      && turn.IndexOf("CraftHeld(", StringComparison.Ordinal) < turn.IndexOf("AIGoals.SetGoal(", StringComparison.Ordinal) && turn.Contains("countIs: AIBaseWiden.CraftCountIs"),
            "BASEWIDENREVIEW3 꼭B wiring: the bags and known chests looked at before the goal, the goal set with count_is more");
    }

    // 꼭A: a widen door the AI keeps as an edge door that is gone again is a breach (DoorGone); a widen place with no edge door is left out
    static void X17Breach()
    {
        var sh = new BaseShape();
        foreach (var t in new[] { (1, 10), (2, 10), (3, 10) }) { sh.edge.Add(t); sh.edgeSet.Add(EdgeGrid.Key(t.Item1, t.Item2)); sh.gap.Add(EdgeGrid.Key(t.Item1, t.Item2)); }
        sh.edge.Add((4, 10)); sh.edgeSet.Add(EdgeGrid.Key(4, 10));
        var widen = new HashSet<(int x, int y)> { (1, 10), (2, 10), (4, 10) }; var doors = new List<(int x, int y)> { (1, 10) };
        var scan = AIBaseGuard.Breaches(sh, new List<(int x, int y)>(), doors, t => EdgeNow.Open);
        int before = scan.list.Count; int notBuilt = scan.notBuilt;
        int out1 = AIBaseGuard.WidenOut(scan, t => widen.Contains(t), t => doors.Contains(t));
        Program.Check(before == 2 && notBuilt == 2 && out1 == 1 && scan.list.Count == 1 && scan.list[0].kind == BreachKind.DoorGone && scan.list[0].tile == (1, 10),
            "BASEWIDENREVIEW3 꼭A: a door the widening hung, held as a widen place and kept as an edge door, gone now → one DoorGone breach (repaired, said: no silent hole); an empty widen spot is a gap not built, a widen place's other breach left out");
        string guard = NoComments(Src("AIEdge.Guard.cs"));
        Program.Check(guard.Contains("dugOut += AIBaseGuard.WidenOut(scan, t => s.widen.Contains(new int2(t.x, t.y)), t => s.doors.ContainsKey(new int2(t.x, t.y)));") && !guard.Contains("scan.list.RemoveAll(b => s.widen.Contains("),
            "BASEWIDENREVIEW3 꼭A wiring: the breach scan leaves out widen places only where no edge door is kept");
    }

    // 꼭1′: a job before this one keeps its door places on any later pick; 하H: an X1 ~ X7 memory's widen places out of the edge doors
    static void X16Keeps()
    {
        var d1 = Dug(new (int, int)[0], Rect(11, -1, 11, 1), BasePlanDig.Done); d1.Id = "d1"; d1.Phase = AIBaseWiden.Done;
        d1.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, State = WidenLostDoor.Hung, HasSpot = true, SX = 1, SY = 10 });
        d1.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Side, State = WidenLostDoor.Kept, EX = 3, EY = 9, HasKeep = true, KX = 3, KY = 10 });
        d1.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Inside, State = WidenLostDoor.Open, HasSpot = true, SX = 2, SY = 10 });
        var d2 = Dug(new (int, int)[0], Rect(13, -1, 13, 1)); d2.Id = "d2"; d2.Phase = AIBaseWiden.PhEdge;
        d2.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, State = WidenLostDoor.Hung, HasSpot = true, SX = 5, SY = 10 });
        var r = Rec(d1, d2); r.DoorWait.Add(new WidenDoorWait { X = 6, Y = 10, Item = "WoodDoor", Dig = "d1" });
        var places = AIBaseWiden.WidenPlaces(r);
        var thisJob = AIBaseWiden.EdgeKeeps(d2, r.DoorWait.ConvertAll(w => (w.X, w.Y)));
        var gaps = new[] { (0, 10), (1, 10), (2, 10), (3, 9), (5, 10), (6, 10), (7, 10) };
        var held = new HashSet<(int x, int y)>(AIBaseWiden.RepickKeeps(gaps, places, null).held);
        Program.Check(places.SetEquals(new[] { (1, 10), (2, 10), (3, 9), (5, 10), (6, 10) }) && !thisJob.Contains((1, 10)) && held.SetEquals(places)
                      && !AIBaseEdgeCore.OffPlanDoor((1, 10), (9, 9), held) && AIBaseWiden.WidenPlaces(null).Count == 0,
            "BASEWIDENREVIEW3 꼭1′: a second widen's repick (or the host's '/ai edge') holds the first job's door places too — its hung door is never an own door to move, its kept host door never a tile to fill");
        var doors = new List<(int x, int y)> { (1, 10), (2, 10), (3, 9), (6, 10), (8, 8) };
        var m = AIBaseWiden.WidenMigrate(r, doors, new HashSet<(int x, int y)> { (6, 10) });
        Program.Check(m.widen.SequenceEqual(new[] { (1, 10), (2, 10), (3, 9), (6, 10) }) && m.drop.SequenceEqual(new[] { (2, 10), (3, 9) })
                      && AIBaseWiden.WidenMigrate(r, new List<(int x, int y)>(), null).widen.Count == 0,
            "BASEWIDENREVIEW3 하H: an X1 ~ X7 memory's widen places in the edge doors are held as widen places; a kept host door and an empty (open / door_wait) spot leave the edge doors, a hung door (or one the AI remembers placing) stays");
        string edge = NoComments(Src("AIEdge.cs")), steps = NoComments(Src("AIBaseWidenSteps.cs")), run = NoComments(Src("AIBaseWidenRun.cs"));
        string pick = Body(edge, "public static string Pick(");
        Program.Check(pick.IndexOf("s.widen.Clear();", StringComparison.Ordinal) < pick.IndexOf("AIBaseWiden.RepickKeeps(newGapTiles, AIBaseWiden.WidenPlaces(AIBasePlan.WidenRecord()), null).held) s.widen.Add(", StringComparison.Ordinal)
                      && Body(steps, "internal static bool EdgeTurn(").Contains("keep.UnionWith(AIBaseWiden.WidenPlaces(wr));")
                      && run.Contains("AIEdge.WidenMigrate();") && Body(edge, "public static void Import(").Contains("s.widenMoved = AIBaseWiden.WidenMovedAlready(")
                      && Body(edge, "public static void WidenMigrate(").Contains("foreach (var t in m.drop) s.doors.Remove(new int2(t.x, t.y));"),
            "BASEWIDENREVIEW3 꼭1′ · 하H wiring: every pick holds the record's widen places on its new gaps; the edge step's repick adds them; a memory read is moved once at the next widen look");
    }
}
