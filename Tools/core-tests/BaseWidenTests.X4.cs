// BASEWIDENDOOR (X4): 기지 넓히기 1차 X4 (plan-6 3.5 · 3.6 · 3.7 · 3.8 · 4.2 X4; Core/AIBaseWidenDoor.cs, AIBaseWidenDoorRun.cs, AIEdge.WidenRepick)
// — the door step's end and its exits (a spot-less one open at once, a side one the seal's), a door hung (a partition door used for it: Q6),
// left open (the spot to door_wait with its holder), the pickups (picked · gone · left after three — X0-8②), who carries the door, door_wait
// dropped (the holder's door to door_store) and door_store done, the base moved, the edge step's table (a far member stays) and the reseal
// once, the build's steps (store not yet → done), the wiring (door_wait before 'no open job', with dig.off, not while a job takes the member;
// ⑤ tried as picked; one craft a step; the host's open chest skipped; the door from the inside; the edge repick keeping s.door).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX4() { X4Steps(); X4HungOpen(); X4Picks(); X4Member(); X4Wait(); X4Edge(); X4Built(); X4Wired(); }

    static BasePlanDig DoorJob()
    {
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhDoor; d.State = BasePlanDig.Paused; d.DoorStart = U;
        d.Exits0.Add(new WidenDoor { X = 0, Y = 9, Item = "WoodDoor" }); d.Exits0.Add(new WidenDoor { X = 5, Y = 9, Item = "IronDoor" });
        return d;
    }

    static void X4Steps()
    {
        var d = DoorJob(); var r = Rec(d);
        d.LostDoors.Add(new WidenLostDoor { EX = 5, EY = 9, Kind = WidenLostDoor.Side, HasKeep = true, KX = 5, KY = 10 });   // side, still pending (the seal's)
        d.LostDoors.Add(new WidenLostDoor { EX = 3, EY = 9, Kind = WidenLostDoor.Fell });   // no spot
        d.LostDoors.Add(new WidenLostDoor { EX = 0, EY = 9, Kind = WidenLostDoor.Fell, HasSpot = true, SX = 0, SY = 10, AX = 0, AY = 9, OX = 0, OY = 11 });
        d.PartDoors.Add(new WidenPartDoor { X = 5, Y = 0, Item = "WoodDoor", State = WidenPartDoor.Picked, Holder = "Claude" });
        var e = AIBaseWiden.NextDoor(d, r, U);
        bool notDone = !AIBaseWiden.DoorsDone(d);
        AIBaseWiden.Hung(d, e, -1);
        bool sidePending = d.LostDoors[0].State == WidenLostDoor.Pending && !AIBaseWiden.DoorsDone(d);
        d.LostDoors[0].State = WidenLostDoor.Kept;
        Program.Check(sidePending && e != null && (e.EX, e.EY) == (0, 9) && d.LostDoors[1].State == WidenLostDoor.Open && r.DoorWait.Count == 0 && notDone && AIBaseWiden.DoorsDone(d) && AIBaseWiden.NextDoor(d, r, U) == null,
            "BASEWIDENDOOR the door step (3.5): a side item is the seal's (kept), a pending exit with no spot is left open at once (no door_wait: no spot), the next is the one with a spot; all hung · kept · open and the partition doors picked → the step is done");
    }

    static void X4HungOpen()
    {
        var d = DoorJob(); var r = Rec(d);
        var a = new WidenLostDoor { EX = 0, EY = 9, Kind = WidenLostDoor.Fell, HasSpot = true, SX = 0, SY = 10, AX = 0, AY = 9, OX = 0, OY = 11, Holder = "Gemini", Fails = 2 };
        d.LostDoors.Add(a); d.PartDoors.Add(new WidenPartDoor { X = 5, Y = 0, Item = "WoodDoor", State = WidenPartDoor.Picked, Holder = "Gemini" });
        AIBaseWiden.Hung(d, a, 0);
        var p = d.PartDoors[0];
        Program.Check(a.State == WidenLostDoor.Hung && a.Holder == "" && a.Fails == 0 && p.State == WidenPartDoor.Used && p.HasUsedAt && (p.UX, p.UY) == (0, 10) && p.Holder == "",
            "BASEWIDENDOOR Q6: a picked partition door hung on the exit's spot — used, used_at the spot, no holder (not a leftover door)");
        var d2 = DoorJob(); var r2 = Rec(d2);
        var b = new WidenLostDoor { EX = 5, EY = 9, Kind = WidenLostDoor.Inside, HasSpot = true, SX = 5, SY = 11, AX = 5, AY = 10, OX = 5, OY = 12, Holder = "Claude" };
        d2.LostDoors.Add(b);
        AIBaseWiden.Open(d2, b, r2, U + 5); AIBaseWiden.Open(d2, b, r2, U + 9);
        var w = r2.DoorWait.SingleOrDefault();
        Program.Check(b.State == WidenLostDoor.Open && b.Holder == "" && w != null && (w.X, w.Y) == (5, 11) && (w.AX, w.AY) == (5, 10) && w.Item == "IronDoor" && w.Holder == "Claude" && w.NextUnix == U + 65 && w.Dig == "d1" && AIBaseWiden.DoorsDone(d2),
            "BASEWIDENDOOR ⑦ / three failures: the exit open — its spot to door_wait once (the item, the door's holder, the first full look in 1 min) and the door step can end");
    }

    static void X4Picks()
    {
        var e = new WidenLostDoor { Kind = WidenLostDoor.Fell }; var none = new WidenLostDoor { Kind = WidenLostDoor.Fell };
        AIBaseWiden.PickedExit(e, "Claude"); AIBaseWiden.PickedExit(none, "");
        var p = new WidenPartDoor(); var g = new WidenPartDoor(); var l = new WidenPartDoor();
        string s1 = AIBaseWiden.PickedPart(p, "Gemini", false, 0), s2 = AIBaseWiden.PickedPart(g, "", true, 0), s3 = AIBaseWiden.PickedPart(l, "", false, 2), s4 = AIBaseWiden.PickedPart(l, "", false, 3);
        var d = DoorJob(); d.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, HasSpot = true }); bool left1 = AIBaseWiden.PicksLeft(d); d.LostDoors[0].Src = AIBaseWiden.SrcFellNone; bool left2 = AIBaseWiden.PicksLeft(d);
        Program.Check(e.Src == AIBaseWiden.SrcFellPick && e.Holder == "Claude" && none.Src == AIBaseWiden.SrcFellNone && none.Holder == "" && s1 == WidenPartDoor.Picked && p.Holder == "Gemini" && s2 == WidenPartDoor.Gone
                      && s3 == WidenPartDoor.Pending && s4 == WidenPartDoor.Left && left1 && !left2,
            "BASEWIDENDOOR pickups (3.5 ① · 3.6, X0-1 the door's item stays, X0-8② a full bag leaves it): the fallen door picked → ① (holder); not found → ① empty; a partition door picked / not found → gone / three failures → left (told)");
    }

    static void X4Member()
    {
        Program.Check(AIBaseWiden.DoorMember(AIBaseWiden.SrcFellPick, "Gemini") == "Gemini" && AIBaseWiden.DoorMember(AIBaseWiden.SrcPart, "Gemini") == "Gemini" && AIBaseWiden.DoorMember(AIBaseWiden.SrcBag, "Gemini") == "Gemini"
                      && AIBaseWiden.DoorMember(AIBaseWiden.SrcChest, "Claude") == "" && AIBaseWiden.DoorMember(AIBaseWiden.SrcLook, "Claude") == "" && AIBaseWiden.DoorMember(AIBaseWiden.SrcCraft, "Claude") == "",
            "BASEWIDENDOOR who carries the door (3.5 '맡는 멤버'): ① ② ③ the member that has it (another member's door: that member hangs it); ④ ⑤ ⑥ any free member");
    }

    static void X4Wait()
    {
        var r = new BasePlanRecord { BaseId = "base" };
        var w = Spot(); w.Holder = "Gemini"; var w2 = Spot(); w2.X = 3; w2.Holder = "Gemini"; var w3 = Spot(); w3.X = 6;
        r.DoorWait.AddRange(new[] { w, w2, w3 });
        bool a = AIBaseWiden.WaitDrop(r, w, U), b = AIBaseWiden.WaitDrop(r, w2, U), c = AIBaseWiden.WaitDrop(r, w3, U), again = AIBaseWiden.WaitDrop(r, w, U);
        var st = r.DoorStore.SingleOrDefault();
        Program.Check(a && b && c && !again && r.DoorWait.Count == 0 && st != null && st.Member == "Gemini" && st.N == 2 && st.Item == "WoodDoor",
            "BASEWIDENDOOR door_wait dropped (3.7: blocked · a door there · widened · cut · three failures): the holder's door goes to door_store (one item for the member and item, counted)");
        AIBaseWiden.StoreDone(r, st, 1); int left = st.N; AIBaseWiden.StoreDone(r, st, 1);
        Program.Check(left == 1 && r.DoorStore.Count == 0, "BASEWIDENDOOR door_store (3.9 하1): each door put in counts off; none left → off the list");
        r.DoorWait.Add(Spot()); r.DoorWait.Add(Spot());
        Program.Check(AIBaseWiden.WaitMoved(r) == 2 && r.DoorWait.Count == 0, "BASEWIDENDOOR the base moved (3.7): the old record's door_wait forgotten (told once)");
    }

    static void X4Edge()
    {
        var s = new WidenState(); var d = DoorJob(); d.Phase = AIBaseWiden.PhEdge;
        AIBaseWiden.EdgeStart(s, d, new[] { "Claude", "Gemini", "" });
        bool w1 = AIBaseWiden.EdgeWants(s, d, "Gemini"), far = AIBaseWiden.EdgeDone(s, d, "Gemini", stays: true), w2 = AIBaseWiden.EdgeWants(s, d, "Gemini");
        bool one = AIBaseWiden.EdgeDone(s, d, "Claude", false), none = AIBaseWiden.EdgeDone(s, d, "Gemini", false);
        Program.Check(w1 && far && w2 && one && !none && !AIBaseWiden.EdgeWants(s, d, "Claude"),
            "BASEWIDENDOOR the edge step's table (3.8 하7): every member with an edge plan repicks; one whose window is not read (far) stays and tries again; repicked or read with no option → off; empty → the step ends");
        AIBaseWiden.Reseal(d, new[] { (1, 1), (2, 1) }, new[] { (2, 1), (3, 1), (4, 1) }, t => t != (4, 1));
        var rs = AIBaseWiden.Tiles(d.Reseal).ToList();
        d.Resealed = true; AIBaseWiden.Reseal(d, new (int, int)[0], new[] { (9, 9) }, null);
        var m = new LiveMap(); m.Set(3, 1, '.'); m.Set(2, 1, '#');
        d.Reseal.Add((1, 2, 3));
        var p = AIBaseWiden.SealTiles(d, new (int, int)[0], null, m.Cell);
        Program.Check(rs.SequenceEqual(new[] { (3, 1) }) && !AIBaseWiden.Tiles(d.Reseal).Contains((9, 9)) && p.Walls.SequenceEqual(new[] { (3, 1) }),
            "BASEWIDENDOOR reseal (3.8): the new plan's open gap tiles that were no old gap tiles, once (resealed: no more); the seal after the edge walls those still open only, then store");
    }

    static void X4Built()
    {
        var s = new WidenState();
        var keep = new List<string>(AIBaseWiden.Built); AIBaseWiden.Built.Clear(); AIBaseWiden.Built.UnionWith(new[] { AIBaseWiden.PhSeal, AIBaseWiden.PhDoor, AIBaseWiden.PhEdge });   // the X4 build's table
        var a = DoorJob(); a.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, State = WidenLostDoor.Hung });
        string st = AIBaseWiden.NextStep(a, s, true, U);
        AIBaseWiden.Advance(a, AIBaseWiden.After(a, AIBaseWiden.PhDoor, false), U + 1);
        string after = AIBaseWiden.NextStep(a, s, true, U + 2);
        var b = DoorJob(); b.Phase = AIBaseWiden.PhEdge;
        string e = AIBaseWiden.NextStep(b, new WidenState(), true, U);
        AIBaseWiden.Built.Clear(); AIBaseWiden.Built.UnionWith(keep);
        Program.Check(keep.Contains(AIBaseWiden.PhDoor) && st == AIBaseWiden.PhDoor && after == AIBaseWiden.Done && a.State == BasePlanDig.Done && e == AIBaseWiden.PhEdge,
            "BASEWIDENDOOR X4 build (4.2 하4): seal · door · edge carried out; after the door (no edge plan) or the edge the store not built yet → done (the leftover doors stay in the bag)");
    }

    static void X4Wired()
    {
        string run = NoComments(Src("AIBaseWidenRun.cs")), door = NoComments(Src("AIBaseWidenDoorRun.cs")), steps = NoComments(Src("AIBaseWidenSteps.cs")), edge = NoComments(Src("AIEdge.cs"));
        string owns = Body(run, "public static bool Owns(World server, Entity player, float now)");
        int none = owns.IndexOf("if (!mine && d == null && (rec == null || rec.DoorWait.Count == 0 && rec.DoorStore.Count == 0)) return false;", StringComparison.Ordinal);
        int w0 = owns.IndexOf("if (d == null) return waitOk && AIBaseWidenDoorRun.WaitLook(server, player, rec, now);", StringComparison.Ordinal);
        int w1 = owns.IndexOf("if (d.Phase == AIBaseWiden.PhDig && !AIBasePlan.DigOn) return waitOk && AIBaseWidenDoorRun.WaitLook(server, player, rec, now);", StringComparison.Ordinal);
        Program.Check(none > 0 && w0 > none && w1 > w0 && owns.Contains("return After(server, player, rec, d, now, unix) || ws.Worker(d.Id) != Me && waitOk && AIBaseWidenDoorRun.WaitLook(server, player, rec, now);")
                      && owns.Contains("if (who != Me) return waitOk && AIBaseWidenDoorRun.WaitLook(server, player, rec, now);"),
            "BASEWIDENDOOR door_wait in Owns (3.7 하2 · 하4): before 'no open job', with dig.off too, when the open job does not take this member (the job first)");
        string wait = Body(door, "internal static bool WaitLook(World server, Entity player, BasePlanRecord rec, float now)");
        Program.Check(wait.Contains("AIBaseWiden.WaitDrop(rec, w, unix);") && wait.Contains("if (ok == AIBaseWiden.WaitSpot.Widened) AIBaseTidyRun.Tell(") && wait.Contains("AIBaseWiden.DoorWaitLook(w, unix);")
                      && wait.Contains("AIBaseWiden.DoorWaitSources(w, f)") && wait.Contains("_cheapAt[cheap] = unix + 60;") && wait.Contains("new BaseDoorSkill(w, true, \"\")"),
            "BASEWIDENDOOR WaitLook: a spot no longer one door's place dropped (widened told), the full look when due, the cheap check once a minute on the same filter's sources not in skip");
        Program.Check(door.Contains("if (!Tried.Contains(c)) Tried.Add(c);") && door.IndexOf("if (!Tried.Contains(c)) Tried.Add(c);", StringComparison.Ordinal) < door.IndexOf("new TakeSkill(ent[0].entity, item, 1)", StringComparison.Ordinal)
                      && door.Contains("AIBasePlan.Widen.CraftTried.Add(_id);") && door.Contains("if (AIHostUse.Using(AIBaseTidyRun.HostUse(), ct.x, ct.y, 1, 1)) continue;") && door.Contains("new PlaceSkill(_door, spot, false, stand, true)")
                      && door.Contains("if (_full) AIBaseWiden.DoorWaitNext(_wait, unix); else AIBaseWiden.DoorWaitSkip(_wait, _source);") && door.Contains("plan = AIBaseWiden.CraftNeed(per, 1, bag, held ? null : bench, others, held);"),
            "BASEWIDENDOOR the door skill: ⑤ a chest into tried as it is picked (before the walk — 꼭1), one craft a door step, the chest the host has open skipped (3.10), the door hung from the inside, a door_wait turn that hung nothing skips its source / steps the look (꼭2), the materials by CraftNeed (X0-9 · 하3)");
        Program.Check(Body(door, "BodyInput Ended(World server, Entity player, BasePlanRecord rec, AISkill s, bool ok, float now)")
                      .Contains("if (s is TakeSkill mat && mat.Received < mat.Asked) return NoDoor(rec, $\"재료를 모자라게 꺼냄: {mat.Received}/{mat.Asked}개\");")
                      && door.Contains("if (_back.Received < _back.Asked) Log($\"door_store {Me}: own {_item} {_back.Asked - _back.Received}개 not taken back\");"),
            "BASEWIDENDOOR a door material taken short (3 of 5) ends that door try; own doors taken back short are logged");
        Program.Check(run.Contains("string want = AIBaseWidenSteps.DoorWant(d, members);") && steps.Contains("string r = AIEdge.WidenRepick(server, player, dug, keep, out var oldGaps, out var newGaps);")
                      && edge.Contains("if (door.HasValue && s.inside.Contains(door.Value)) { s.door = firstKeep; s.doorSidesEW = null; }") && edge.Contains("else { s.door = door; s.doorSidesEW = sides; }")
                      && edge.Contains("if (math.distance(me.xz, (float2)s.seed) > Window) return \"far\";"),
            "BASEWIDENDOOR the door's member carries it; the edge repicked round the dug tiles keeping the widen doors, s.door kept unless it went inside (then the first widen door), a far member stays in the table");
    }
}
