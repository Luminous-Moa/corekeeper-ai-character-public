// BASEWIDENREVIEW (X7): 기지 넓히기 1차 X7 — the independent review's findings fixed (impl-phase1.md X7): the clock gets the record (the door /
// store time-outs write door_wait · door_store), an exit with no door spot is left open and told, the reseal keeps the tiles left open on
// purpose, the time-outs and the base move told, the wiring of the game-side fixes (door_wait only for a free member, one member a spot, a
// failed door_store waits, a door_wait skill lets go of no job, a member in the edge table repicks after the step, nothing workable → nobody
// picked, a broken plant's tile read again, wild plants only broken).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX7() { X7Texts(); X7Judged(); X7Reseal(); X7Wired(); }

    static void X7Texts()
    {
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhDoor;
        d.LostDoors.Add(new WidenLostDoor { State = WidenLostDoor.Open, HasSpot = true, SX = 0, SY = 10 }); d.PartDoors.Add(new WidenPartDoor { X = 5, Y = 0, State = WidenPartDoor.Left });
        string door = AIBaseWiden.ClockText(d, "door timeout"), seal = AIBaseWiden.ClockText(d, "seal 30min"), edge = AIBaseWiden.ClockText(d, "edge timeout");
        Program.Check(door.Contains("(0,10)") && door.Contains("방 사이 문 (5,0)") && seal.Contains("30분째") && edge == "",
            "BASEWIDENREVIEW 하11 (plan-6 3.11): the door step's time-out tells the exits left open and the partition doors left where they fell; the seal's 30 min notice; the edge's time-out a log only");
    }

    static void X7Judged()
    {
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1));
        d.LostDoors.Add(new WidenLostDoor { State = WidenLostDoor.Open, HasSpot = true, SX = 0, SY = 10 }); d.LostDoors.Add(new WidenLostDoor { State = WidenLostDoor.Pending, HasSpot = true, SX = 3, SY = 10 });
        var a = AIBaseWiden.JudgedOpen(d); var b = AIBaseWiden.JudgedOpen(d);
        Program.Check(a.SequenceEqual(new[] { (0, 10) }) && b.Count == 0 && d.LeftOpen.Single().Why == "문 자리가 없어",
            "BASEWIDENREVIEW 꼭2: an exit judged with no door spot anywhere is left open on record (left_open) and told once — never a silent hole");
    }

    static void X7Reseal()
    {
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhSeal; d.Resealed = true;
        d.Reseal.AddRange(AIBasePlanRules.ToRuns(new[] { (1, 5), (2, 5), (3, 5), (4, 5) }));
        d.LostDoors.Add(new WidenLostDoor { State = WidenLostDoor.Open, HasSpot = true, SX = 2, SY = 5 }); d.LeftOpen.Add(new WidenLeftOpen { X = 3, Y = 5 });
        var m = new LiveMap(); foreach (var x in new[] { 1, 2, 3, 4 }) m.Set(x, 5, '.');
        var p = AIBaseWiden.SealTiles(d, new (int, int)[0], new[] { (4, 5) }, m.Cell);
        Program.Check(p.Walls.SequenceEqual(new[] { (1, 5) }), "BASEWIDENREVIEW 하9: the seal after the edge never walls a door spot (open too), a tile left open, the record's door_wait spot — only the new gap tiles");
    }

    static void X7Wired()
    {
        string plan = BasePlanSources.Widen, run = NoComments(Src("AIBaseWidenRun.cs")), steps = NoComments(Src("AIBaseWidenSteps.cs")), door = NoComments(Src("AIBaseWidenDoorRun.cs"));
        Program.Check(plan.Contains("AIBaseWiden.Clock(job, _widen, unix, DigOn, _widenSince, rec);") && plan.Contains("string tell = AIBaseWiden.ClockText(job, ch);") && BasePlanSources.World.Contains("int waits = AIBaseWiden.WaitMoved(rec);"),
            "BASEWIDENREVIEW 꼭1 · 하11 · 하12: the clock writes door_wait · door_store on its time-outs (the record given) and tells them; the base moved forgets the old door_wait, told");
        Program.Check(run.Contains("bool waitOk = !ws.Resting(Me, unix) && !host && AIBasePlanPlace.InMain(tile) && AIExpedition.ActiveLimits().Count == 0;")   /* 고침2: nor on the host's work */ && !run.Contains("return AIBaseWidenDoorRun.WaitLook(")
                      && run.Contains("bool myJob = d != null && ws.Worker(d.Id) == Me;") && run.Contains("if (kv.Value.Contains(Me)) { var ej = rec.Dig(kv.Key);"),
            "BASEWIDENREVIEW 꼭3 · 꼭4 · 하5: door_wait only for a member that could take a job; a door_wait skill in a fight lets go of no job; a member left in an edge table repicks after the step");
        Program.Check(door.Contains("if (_spotOwner.TryGetValue(key, out var ow) && ow.member != Me && now < ow.until) continue;") && door.Contains("if (_storeNext.TryGetValue(Me + \"|\" + s.Item, out long nx) && AIBasePlan.Unix < nx) return false;")
                      && steps.Contains("if (!p.Done) return p.Targets().Exists(t => !AIBasePlan.Widen.TileOut(d.Id, t, unix));") && steps.Contains("_broke = true; _ph = Ph.Settle;")
                      && steps.Contains("AIObjects.CraftableComplete && WildPlant(id) ? \"natural\" : \"person\"") && steps.Contains("foreach (var o in AIBaseWiden.JudgedOpen(d))")
                      && steps.Contains("m.Doors > 0 && AIBaseWiden.FreeNow(m, ws, unix)"),
            "BASEWIDENREVIEW 꼭4 · 하6 · 하7 · 하8 · 하10 · 하13: one member a door_wait spot; a failed door_store waits 3 min; nothing workable now → nobody picked; a broken plant's tile read again after its drop; only wild plants broken (Q5); an exit with no spot told; the door's member one that can take it");
    }
}
