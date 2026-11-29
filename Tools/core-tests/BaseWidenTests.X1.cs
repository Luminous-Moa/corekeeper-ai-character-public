// BASEWIDEN2: 기지 넓히기 1차 X1 (plan-6 3.1 · 3.2-4 · 4.2 X1; Core/AIBaseWiden.cs, Core/AIBaseWidenData.cs). The saved fields of the steps after
// the dig (an old file reads and writes back the same bytes, put_back as it was; the new fields round trip; one out of shape kept and the job
// Broken), the job's snapshot (area · base0 · rim0 · exits0 · parts0) and an old job's stand-ins, the switch SealFlow (off: Finish · Clock ·
// HostStop as before; on: every end of the dig → seal when tiles were dug), the clock after the dig (no Finish, seal 30 min notice, door 30 min
// → open + door_wait and partition doors left, edge 5 min, store 10 min → door_store), Pick's turn (the worker before, seal short of blocks,
// no pickaxe after the dig), NextStep (a step not built yet → done; seal_fail after 30 min not counted, cleared once counted), the wiring.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX1() { X1Data(); X1Snapshot(); X1Flag(); X1After(); X1Pick(); X1NextStep(); X1Wired(); }

    static void Flag(bool on, Action a) { bool was = AIBaseWiden.SealFlow; AIBaseWiden.SealFlow = on; try { a(); } finally { AIBaseWiden.SealFlow = was; } }
    /// <summary>1차 X6: a group of the W era run with SealFlow off (what the switch off still does; the switch on: BASEWIDENFLOW).</summary>
    public static void Off(Action a) => Flag(false, a);
    static BasePlanRecord Rec(params BasePlanDig[] digs) { var r = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, Gen = 1 }; r.Digs.AddRange(digs); return r; }
    static string Text(BasePlanRecord r) { var s = new AIBasePlanSet(); s.Bases.Add(r); return s.Write(); }
    static AIBasePlanSet Read(string t, List<string> w = null) { AIBasePlanSet.TryRead(t, out var s, w); return s; }
    static BasePlanDig Dug(IEnumerable<(int x, int y)> todo, IEnumerable<(int x, int y)> dug, string state = BasePlanDig.Doing)
    {
        var d = Job(todo, state);
        d.Dug.AddRange(AIBasePlanRules.ToRuns(dug)); d.LastDugUnix = U;
        return d;
    }

    static void X1Data()
    {
        Program.Check(AIBaseWiden.SealFlow, "BASEWIDEN2 SealFlow on from X6 (off until X5; the steps built: BASEWIDENSTEP · DOOR · STORE)");
        // an old file (no new field, a put_back pending): read and written back the same bytes, nothing new in it (X1~X5: the switch off)
        Flag(false, () => {
        var old = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1));
        old.PutBack.Add(new BasePlanPutBack { X = 11, Y = 0, Item = "Dirt", Said = true });
        string t1 = Text(Rec(old));
        var back = Read(t1).Find("base").Dig("d1");
        string t2 = Text(Read(t1).Find("base"));
        bool none = WidenJson.DigKeys.All(k => !t1.Contains("\"" + k + "\"")) && !t1.Contains("door_wait") && !t1.Contains("door_store");
        Program.Check(t1 == t2 && none && back.Phase == AIBaseWiden.PhDig && !back.Snap && !back.DoorsSnap && !back.Broken && back.PutBack.Count == 1 && back.PutBack[0].Said,
            "BASEWIDEN2 old file (flag off): no new field — read and written back the same bytes, phase dig, put_back read and written as it was (not turned into opened)");
        });
        // every new field round trips
        var d = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1));
        d.Phase = AIBaseWiden.PhDoor; d.PhaseUnix = U + 5; d.PhaseSaid = true; d.Snap = true; d.Area.AddRange(AIBasePlanRules.ToRuns(Rect(11, -1, 12, 1))); d.Base0.AddRange(AIBasePlanRules.ToRuns(Rect(-10, -8, 10, 8))); d.Rim0.Add((0, 13, 13));
        d.DoorsSnap = true; d.Exits0.Add(new WidenDoor { X = 0, Y = 9, EW = false, AX = 0, AY = 8, OX = 0, OY = 10, Owner = "host", Item = "WoodDoor" });
        d.Opened.Add((0, 11, 11)); d.SealShort = 4; d.HasBlockChest = true; d.BlockChestX = 3; d.BlockChestY = 4;
        d.LostDoors.Add(new WidenLostDoor { EX = 0, EY = 9, Kind = WidenLostDoor.Fell, State = WidenLostDoor.Pending, HasSpot = true, SX = 0, SY = 10, SpotEW = false, AX = 0, AY = 9, OX = 0, OY = 11, Src = "fell_pick", Fails = 2, Holder = "Claude" });
        d.LostDoors.Add(new WidenLostDoor { EX = 5, EY = 9, Kind = WidenLostDoor.Side, State = WidenLostDoor.Kept, HasKeep = true, KX = 5, KY = 10 });
        d.PartDoors.Add(new WidenPartDoor { X = 5, Y = 0, Item = "WoodDoor", State = WidenPartDoor.Used, HasUsedAt = true, UX = 0, UY = 10, Holder = "Gemini" });
        d.DoorStart = U + 5; d.DoorTried.Add((3, 4)); d.Pulls.Add(new WidenPull { UX = 11, UY = 1, NX = 12, NY = 2 }); d.LeftOpen.Add(new WidenLeftOpen { X = 13, Y = 0, Why = "물" });
        d.Fails.Add(new WidenFail { X = 13, Y = 1, N = 2 }); d.Reseal.Add((2, 12, 12)); d.Resealed = true; d.FailUnix = U + 9;
        var r = Rec(d);
        r.DoorWait.Add(new WidenDoorWait { X = 0, Y = 10, AX = 0, AY = 9, OX = 0, OY = 11, Item = "WoodDoor", Dig = "d0", Unix = U, NextUnix = U + 60, Step = 1, Fails = 1, LookStart = U + 2, Holder = "Claude", Skip = { "chest:3,4", "craft" }, Tried = { (3, 4) } });
        r.DoorStore.Add(new WidenDoorStore { Member = "Gemini", Item = "WoodDoor", N = 2, Dig = "d0", Unix = U });
        string n1 = Text(r);
        var rr = Read(n1).Find("base"); var g = rr.Dig("d1");
        string n2 = Text(rr);
        Program.Check(n1 == n2 && g.Phase == AIBaseWiden.PhDoor && g.PhaseUnix == U + 5 && g.PhaseSaid && g.Snap && g.Rim0.Count == 1 && g.DoorsSnap && g.Exits0[0].OY == 10 && g.Exits0[0].Owner == "host" && g.Exits0[0].Item == "WoodDoor"
                      && g.Opened.Count == 1 && g.SealShort == 4 && g.HasBlockChest && g.BlockChestY == 4 && g.LostDoors.Count == 2 && g.LostDoors[0].HasSpot && g.LostDoors[0].OY == 11 && g.LostDoors[0].Holder == "Claude" && g.LostDoors[0].Fails == 2
                      && g.LostDoors[1].HasKeep && g.LostDoors[1].KY == 10 && g.PartDoors[0].HasUsedAt && g.PartDoors[0].Holder == "Gemini" && g.DoorStart == U + 5 && g.DoorTried.Count == 1 && g.Pulls[0].NY == 2
                      && g.LeftOpen[0].Why == "물" && g.Fails[0].N == 2 && g.Reseal.Count == 1 && g.Resealed && g.FailUnix == U + 9 && !g.Broken
                      && rr.DoorWait.Count == 1 && rr.DoorWait[0].Skip.Count == 2 && rr.DoorWait[0].Tried.Count == 1 && rr.DoorWait[0].Holder == "Claude" && rr.DoorStore.Count == 1 && rr.DoorStore[0].N == 2,
            "BASEWIDEN2 new fields (plan-6 3.1): phase · snapshot · opened · seal_short · block_chest · lost_doors (spot · keep · holder) · part_doors · door_start · door_tried · pulls · left_open · fails · reseal · fail_unix and the record's door_wait (skip · tried · holder) · door_store — written, read, written again the same");
        // a new field out of shape: the job kept, the field kept as read (written back), Broken; an unknown phase: after the dig
        string bad = n1.Replace("\"seal_short\":4", "\"seal_short\":\"x\"").Replace("\"phase\":\"door\"", "\"phase\":\"zzz\"");
        var bd = Read(bad).Find("base").Dig("d1"); string bt = Text(Read(bad).Find("base"));
        Program.Check(bd != null && bd.Broken && bd.Phase == AIBaseWiden.PhSeal && bt.Contains("\"seal_short\":\"x\"") && bt.Contains("\"phase\":\"zzz\"") && bd.LostDoors.Count == 2,
            "BASEWIDEN2 a new field out of shape (seal_short a string, an unknown phase): the job kept with its other fields, the bad ones written back as read, Broken (not counted), an unknown phase taken as after the dig — never finished as a dig");
        var w = new List<string>();
        string badWait = n1.Replace("\"door_wait\":[{", "\"door_wait\":[{\"spot\":\"x\"},{");
        var bw = Read(badWait, w).Find("base");
        Program.Check(bw.DoorWait.Count == 1 && w.Exists(x => x.Contains("door_wait 한 칸이 틀림")), "BASEWIDEN2 door_wait: an element out of shape dropped alone with a warning, the other kept");
        // an old build keeps the fields it does not know: the job reader's Extra (the same lines in 531d87a8)
        string digSrc = Src("Core/AIBasePlanData.cs");
        Program.Check(digSrc.Contains("Extra = BPJson.Unknown(d, \"id\", \"for\", \"gen\", \"unix\", \"state\", \"todo\", \"dug\", \"skip\", \"by_member\", \"last_dug_unix\", \"keep_user_walls\", \"stop_why\", \"put_back\") };")
                      && GitShow("531d87a8", "Assets/AIPlayerSpike/Scripts/Core/AIBasePlanData.cs").Contains("Extra = BPJson.Unknown(d, \"id\", \"for\", \"gen\", \"unix\", \"state\", \"todo\", \"dug\", \"skip\", \"by_member\", \"last_dug_unix\", \"keep_user_walls\", \"stop_why\", \"put_back\") };")
                      && GitShow("531d87a8", "Assets/AIPlayerSpike/Scripts/Core/AIBasePlanData.cs").Contains("Extra = BPJson.Unknown(b, RecordKeys)"),
            "BASEWIDEN2 an old build (531d87a8) reading a new file keeps the new fields: a job's and a record's unknown fields go to Extra and are written back (plan-6 3.1 [추정] → 확인)");
    }

    // the scene: the room x -10..10, y -8..8; a host exit door north (0,9) to (0,10); a member's door west (-11,0) to (-12,0); a partition
    // wall x = 5 with doors (5,0) (its side (5,1) dug) and (5,-4) (sides not dug); the job: (5,1) · (5,2) and x 11..12, y -1..1; (13,0) open
    static BasePlanInput DoorScene()
    {
        var input = BasePlanMapTests.Room();
        var a = input.Area;
        BasePlanMapTests.Fill(a, 5, -8, 5, 8, '#', "Dirt");
        foreach (var (x, y, kind) in new[] { (0, 9, "door"), (-11, 0, "owndoor"), (5, 0, "door"), (5, -4, "door") })
        {
            a.Set(x, y, 'D');
            var o = new AreaObject { id = "WoodDoor", kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o);
        }
        a.Set(0, 10, '.'); a.Set(-12, 0, '.'); a.Set(13, 0, '.');
        return input;
    }

    static void X1Snapshot()
    {
        var input = DoorScene();
        var todo = Rect(5, 1, 5, 2).Concat(Rect(11, -1, 12, 1)).ToList();
        var d = Job(todo);
        var baseNow = AIBaseDigRules.Context(input, null).Base;
        AIBaseWiden.Snapshot(d, input.Area, baseNow);
        var area = new HashSet<(int x, int y)>(AIBaseWiden.Tiles(d.Area)); var b0 = new HashSet<(int x, int y)>(AIBaseWiden.Tiles(d.Base0)); var rim = new HashSet<(int x, int y)>(AIBaseWiden.Tiles(d.Rim0));
        var north = d.Exits0.Find(e => e.X == 0 && e.Y == 9); var west = d.Exits0.Find(e => e.X == -11);
        Program.Check(d.Snap && d.DoorsSnap && area.SetEquals(todo) && !b0.Contains((5, 1)) && b0.Contains((0, 0)) && b0.Contains((4, 0)) && d.Exits0.Count == 2
                      && north != null && !north.EW && north.AY == 8 && north.OY == 10 && north.Owner == "host" && north.Item == "WoodDoor"
                      && west != null && west.EW && west.AX == -10 && west.OX == -12 && west.Owner == "ai",
            "BASEWIDEN2 snapshot (plan-6 3.1): area = the todo, base0 = the base now − area, exits0 = the doors between an open B0 tile (a) and an open tile out of B0 (o) — axis, owner (owndoor: ai) and item kept");
        Program.Check(d.Parts0.Count == 1 && d.Parts0[0].X == 5 && d.Parts0[0].Y == 0 && d.Parts0[0].EW,
            "BASEWIDEN2 snapshot (plan-6 3.6): parts0 = a door inside B0 whose side wall is in T — (5,0) with its side (5,1) dug; (5,-4) whose sides stay is not one");
        Program.Check(rim.Contains((13, 0)) && rim.Contains((0, 10)) && rim.Contains((-12, 0)) && !rim.Contains((13, 1)) && !rim.Contains((10, 0)) && !rim.Contains((12, 0)),
            "BASEWIDEN2 snapshot rim0: the open (or door) tiles out of J = B0 ∪ T beside T or an exit door — (13,0) beside the dig, the exits' outside tiles; a wall, a base tile, a dug tile are not");
        // an old job (no snapshot): its stand-ins; OldDoors only for a job still digging with no doors seen
        var oj = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); oj.Skip.Add(new BasePlanSkip { X = 5, Y = 2, Why = "t" }); oj.PutBack.Add(new BasePlanPutBack { X = 5, Y = 1 });
        var oa = AIBaseWiden.AreaOf(oj); var ob = AIBaseWiden.Base0Of(oj, baseNow);
        bool took = AIBaseWiden.OldDoors(oj, input);
        var sealJob = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); sealJob.Phase = AIBaseWiden.PhSeal;
        var ended = Dug(new (int, int)[0], Rect(11, -1, 11, 1));
        Program.Check(oa.SetEquals(Rect(11, -1, 12, 1).Concat(new[] { (5, 2), (5, 1) })) && !ob.Contains((5, 1)) && ob.Contains((0, 0)) && took && oj.DoorsSnap && oj.Exits0.Count == 2 && oj.Parts0.Count == 1 && !oj.Snap
                      && !AIBaseWiden.OldDoors(oj, input) && !AIBaseWiden.OldDoors(sealJob, input) && !AIBaseWiden.OldDoors(ended, input),
            "BASEWIDEN2 an old job (plan-6 3.1 '옛 파일일 때'): area = dug ∪ todo ∪ skip ∪ put_back, base0 = the base now − area; a job still digging takes the doors standing now once (not a job after its dig, not one with no todo)");
    }

    static void X1Flag()
    {
        // flag off: as before
        Flag(false, () =>
        {
            var s = new WidenState();
            var a = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); string fa = AIBaseWiden.Finish(a);
            var b = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); b.Opened.Add((0, 11, 11)); string cb = AIBaseWiden.Clock(b, s, U + 1801);
            var c = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); c.Opened.Add((0, 11, 11)); AIBaseWiden.Claim(c, s, "Claude", U); string cc = AIBaseWiden.Clock(c, s, U + 7200, digOn: false);
            var h = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); var hs = new List<string>(); var ids = AIBaseWiden.HostStop(Rec(h), s, U, hs);
            var f = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); f.Opened.Add((0, 11, 11)); string nf = AIBaseWiden.FactsMissing(f, s, U); string nf2 = AIBaseWiden.FactsMissing(f, s, U + 200);
            Program.Check(fa == "done" && a.State == BasePlanDig.Done && cb == "stopped no_worker" && b.Phase == AIBaseWiden.PhDig && cc == "paused" && c.State == BasePlanDig.Paused && c.Phase == AIBaseWiden.PhDig
                          && ids.Count == 1 && h.StopWhy == BasePlanDig.ByHost && hs.Count == 0 && nf == "" && nf2 == "" && f.Phase == AIBaseWiden.PhDig,
                "BASEWIDEN2 flag off (X1~X5): todo empty → done; 30 min → stopped no_worker; dig.off with opened tiles → paused and open; the host stop → stopped host; Ctx null 2 min → nothing — every end of the dig as before");
        });
        Flag(true, () =>
        {
            var s = new WidenState();
            var a = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); AIBaseWiden.Claim(a, s, "Claude", U);
            string ca = AIBaseWiden.Clock(a, s, U + 1801);
            Program.Check(ca == AIBaseWiden.PhSeal && a.Phase == AIBaseWiden.PhSeal && a.Open && a.Todo.Count == 0 && a.Skip.Count == 3 && a.Skip.All(k => k.Why.Contains("일꾼 없음")) && a.PhaseUnix == U + 1801 && s.Worker("d1") == null,
                "BASEWIDEN2 flag on: dug tiles + 30 min without a tile → seal (open, the todo left into skip as '일꾼 없음' — 결정 6), the worker let go");
            var z = Job(Rect(11, -1, 12, 1));
            Program.Check(AIBaseWiden.Clock(z, s, U + 1801) == "stopped no_worker" && z.State == BasePlanDig.Stopped && z.Phase == AIBaseWiden.PhDig,
                "BASEWIDEN2 flag on: none dug + 30 min → stopped no_worker as before");
            var f = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); f.Opened.Add((0, 11, 11));
            string f0 = AIBaseWiden.FactsMissing(f, s, U), f1 = AIBaseWiden.FactsMissing(f, s, U + 119), f2 = AIBaseWiden.FactsMissing(f, s, U + 121);
            var g = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); g.Opened.Add((0, 11, 11));
            AIBaseWiden.FactsMissing(g, s, U); AIBaseWiden.FactsSeen(g, s); string g1 = AIBaseWiden.FactsMissing(g, s, U + 121), g2 = AIBaseWiden.FactsMissing(g, s, U + 200);
            var n = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); AIBaseWiden.FactsMissing(n, s, U); string n1 = AIBaseWiden.FactsMissing(n, s, U + 500);
            Program.Check(f0 == "" && f1 == "" && f2 == AIBaseWiden.PhSeal && f.Phase == AIBaseWiden.PhSeal && f.Skip.All(k => k.Why.Contains("판단 지도")) && g1 == "" && g2 == "" && g.Phase == AIBaseWiden.PhDig && n1 == "" && n.Phase == AIBaseWiden.PhDig,
                "BASEWIDEN2 flag on: Ctx null 2 min with opened tiles → seal (1:59 not); the facts read between → counted again from the next miss; no opened tile → waits as before");
            var o = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); o.Opened.Add((0, 11, 11));
            var p = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); AIBaseWiden.Claim(p, s, "Gemini", U);
            Program.Check(AIBaseWiden.Clock(o, s, U + 10, digOn: false) == AIBaseWiden.PhSeal && o.Skip.All(k => k.Why.Contains("캐기 꺼짐")) && AIBaseWiden.Clock(p, s, U + 7200, digOn: false) == "paused" && p.Phase == AIBaseWiden.PhDig,
                "BASEWIDEN2 flag on (plan-6 하2): baseplan-dig.off with opened tiles → the Clock sends it to seal; with none → paused and open as before");
            var e = Dug(new (int, int)[0], Rect(11, -1, 11, 1));
            string e1 = AIBaseWiden.Finish(e, U + 50), e2 = AIBaseWiden.EndDig(e, s, BasePlanDig.NoWorker, U + 60), e3 = AIBaseWiden.Finish(e, U + 70);
            var t0 = Job(new (int, int)[0]); t0.Skip.Add(new BasePlanSkip { X = 1, Y = 1, Why = "도구 부족: x" });
            Program.Check(e1 == AIBaseWiden.PhSeal && e.PhaseUnix == U + 50 && e2 == "" && e3 == "" && e.Phase == AIBaseWiden.PhSeal && e.PhaseUnix == U + 50 && AIBaseWiden.Finish(t0, U) == "stopped tools",
                "BASEWIDEN2 flag on: todo empty with dug tiles → Finish goes to seal; EndDig / Finish again on it do nothing (called twice the same); none dug → stopped tools / skipped as before");
            var hd = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); var hz = Job(Rect(20, 0, 20, 0)); hz.Id = "d2"; var hp = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); hp.Id = "d3"; hp.Phase = AIBaseWiden.PhDoor;
            var sealed_ = new List<string>(); var stopped = AIBaseWiden.HostStop(Rec(hd, hz, hp), s, U + 9, sealed_);
            Program.Check(sealed_.SequenceEqual(new[] { "d1" }) && hd.Phase == AIBaseWiden.PhSeal && hd.Open && stopped.SequenceEqual(new[] { "d2", "d3" }) && hz.StopWhy == BasePlanDig.ByHost && hp.State == BasePlanDig.Stopped && hp.StopWhy == BasePlanDig.ByHost,
                "BASEWIDEN2 flag on (P3): the host stop — a job digging with dug tiles ends its dig and seals (open), none dug → stopped host, a job after its dig → stopped host (the second stop)");
            var mv = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); mv.Phase = AIBaseWiden.PhSeal;
            var ms = AIBasePlanFlow.StopMovedDigs(Rec(mv));
            Program.Check(ms.Count == 1 && mv.State == BasePlanDig.Stopped && mv.StopWhy == BasePlanDig.Moved, "BASEWIDEN2 the base moved: a job after its dig (seal) is stopped moved as before");
        });
    }

    static void X1After()
    {
        var s = new WidenState();
        // the clock never finishes a job after its dig
        var a = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); a.Phase = AIBaseWiden.PhSeal; a.PhaseUnix = U;
        AIBaseWiden.Claim(a, s, "Claude", U);
        string a1 = AIBaseWiden.Clock(a, s, U + 10), fin = AIBaseWiden.Finish(a, U + 10);
        string a2 = AIBaseWiden.Clock(a, s, U + 121);
        string a3 = AIBaseWiden.Clock(a, s, U + 1799), a4 = AIBaseWiden.Clock(a, s, U + 1801), a5 = AIBaseWiden.Clock(a, s, U + 9000);
        Program.Check(a1 == "" && fin == "" && a2 == "paused" && a.State == BasePlanDig.Paused && s.Worker("d1") == null && a3 == "" && a4 == "seal 30min" && a.PhaseSaid && a5 == "" && a.Open && a.Phase == AIBaseWiden.PhSeal,
            "BASEWIDEN2 after the dig (plan-6 하1): todo empty in seal — the Clock lets nothing Finish it (Finish too gives \"\"); 2 min untouched → paused (let go); 30 min → one notice, never stopped by the clock");
        // door 30 min: the exits not hung → open + door_wait, the partition doors pending → left; then store (no edge plan) or edge
        var r = new BasePlanRecord { BaseId = "base" };
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhDoor; d.PhaseUnix = U; d.DoorStart = U; d.State = BasePlanDig.Paused; r.Digs.Add(d);
        d.Exits0.Add(new WidenDoor { X = 0, Y = 9, Item = "WoodDoor" });
        d.LostDoors.Add(new WidenLostDoor { EX = 0, EY = 9, Kind = WidenLostDoor.Fell, HasSpot = true, SX = 0, SY = 10, AX = 0, AY = 9, OX = 0, OY = 11, Holder = "Gemini" });
        d.LostDoors.Add(new WidenLostDoor { EX = 3, EY = 9, Kind = WidenLostDoor.Inside, State = WidenLostDoor.Hung, HasSpot = true, SX = 3, SY = 11 });
        d.PartDoors.Add(new WidenPartDoor { X = 5, Y = 0, Item = "WoodDoor" }); d.PartDoors.Add(new WidenPartDoor { X = 5, Y = -4, Item = "WoodDoor", State = WidenPartDoor.Picked, Holder = "Claude" });
        string d1 = AIBaseWiden.Clock(d, s, U + 1799, rec: r), d2 = AIBaseWiden.Clock(d, s, U + 1801, rec: r);
        var dw = r.DoorWait.SingleOrDefault();
        Program.Check(d1 == "" && d2 == "door timeout" && d.LostDoors[0].State == WidenLostDoor.Open && d.LostDoors[0].Holder == "" && d.LostDoors[1].State == WidenLostDoor.Hung
                      && dw != null && dw.X == 0 && dw.Y == 10 && dw.OY == 11 && dw.Item == "WoodDoor" && dw.Dig == "d1" && dw.Holder == "Gemini" && dw.NextUnix == U + 1801 + 60
                      && d.PartDoors[0].State == WidenPartDoor.Left && d.PartDoors[1].State == WidenPartDoor.Picked && d.Phase == AIBaseWiden.PhStore && d.PhaseUnix == U + 1801 && d.Open,
            "BASEWIDEN2 door 30 min (plan-6 꼭1): the exit not hung → open, its spot to the record's door_wait (item, job, its door's holder, the first full look in 1 min); a hung one stays; a pending partition door → left, a picked one stays; then store");
        var de = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); de.Phase = AIBaseWiden.PhDoor; de.DoorStart = U; de.State = BasePlanDig.Paused; var se = new WidenState { EdgePlans = true };
        Program.Check(AIBaseWiden.Clock(de, se, U + 1801) == "door timeout" && de.Phase == AIBaseWiden.PhEdge, "BASEWIDEN2 door 30 min with a member's edge plan → edge");
        // edge 5 min → store; with new gaps once → seal (resealed), the seal after → store
        var ed = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); ed.Phase = AIBaseWiden.PhEdge; ed.PhaseUnix = U; ed.State = BasePlanDig.Paused;
        var er = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); er.Phase = AIBaseWiden.PhEdge; er.PhaseUnix = U; er.Reseal.Add((2, 12, 12));
        string e1 = AIBaseWiden.Clock(ed, s, U + 299), e2 = AIBaseWiden.Clock(ed, s, U + 301), e3 = AIBaseWiden.Clock(er, s, U + 301);
        Program.Check(e1 == "" && e2 == "edge timeout" && ed.Phase == AIBaseWiden.PhStore && e3 == "edge timeout" && er.Phase == AIBaseWiden.PhSeal && er.Resealed
                      && AIBaseWiden.After(er, AIBaseWiden.PhSeal, false) == AIBaseWiden.PhStore && AIBaseWiden.After(er, AIBaseWiden.PhEdge, true) == AIBaseWiden.PhStore,
            "BASEWIDEN2 edge 5 min (plan-6 하7): → store; new gaps found → seal once (resealed saved), that seal goes straight to store and no second reseal");
        // store 10 min: the leftover doors still held → door_store by holder, done
        var r2 = new BasePlanRecord { BaseId = "base" };
        var st = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); st.Phase = AIBaseWiden.PhStore; st.PhaseUnix = U; st.State = BasePlanDig.Paused; r2.Digs.Add(st);
        st.Exits0.Add(new WidenDoor { X = 0, Y = 9, Item = "WoodDoor" }); st.Exits0.Add(new WidenDoor { X = 3, Y = 9, Item = "IronDoor" });
        st.LostDoors.Add(new WidenLostDoor { EX = 0, EY = 9, State = WidenLostDoor.Open, Holder = "Claude" }); st.LostDoors.Add(new WidenLostDoor { EX = 3, EY = 9, State = WidenLostDoor.Hung });
        st.PartDoors.Add(new WidenPartDoor { X = 5, Y = 0, Item = "WoodDoor", State = WidenPartDoor.Picked, Holder = "Claude" }); st.PartDoors.Add(new WidenPartDoor { X = 5, Y = -4, Item = "WoodDoor", State = WidenPartDoor.Stored, Holder = "Gemini" });
        string s1 = AIBaseWiden.Clock(st, s, U + 599, rec: r2), s2 = AIBaseWiden.Clock(st, s, U + 601, rec: r2);
        Program.Check(s1 == "" && s2 == "done" && st.State == BasePlanDig.Done && st.Tried && r2.DoorStore.Count == 1 && r2.DoorStore[0].Member == "Claude" && r2.DoorStore[0].N == 2 && r2.DoorStore[0].Item == "WoodDoor" && r2.DoorStore[0].Dig == "d1"
                      && st.LostDoors[0].Holder == "" && st.PartDoors[0].Holder == "",
            "BASEWIDEN2 store 10 min (plan-6 하1): the doors got but not hung and the partition doors picked but not stored go to door_store by holder (two WoodDoor for Claude); a stored one not; the job done (the widen's try counted once at done)");
    }

    static void X1Pick()
    {
        // the worker before: not for 3 s after its turn, then first (over a waiting member) up to 2 min
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1));
        var ms = new List<WidenMember> { M("Claude", 0, 0), M("Gemini", -9, 0, waiting: true) };
        AIBaseWiden.Claim(d, s, "Claude", U); AIBaseWiden.TurnEnd(d, s, "Claude", U);
        string p2 = AIBaseWiden.Pick(d, s, ms, 0, U + 2, 11.5f, 0), p4 = AIBaseWiden.Pick(d, s, ms, 0, U + 4, 11.5f, 0);
        var s2 = new WidenState(); AIBaseWiden.TurnEnd(d, s2, "Claude", U);
        string late = AIBaseWiden.Pick(d, s2, ms, 0, U + 121, 11.5f, 0);
        var s3 = new WidenState(); AIBaseWiden.TurnEnd(d, s3, "Claude", U); var busy = M("Claude", 0, 0); busy.Busy = true;
        string other = AIBaseWiden.Pick(d, s3, new List<WidenMember> { busy, M("Gemini", -9, 0, waiting: true) }, 0, U + 5, 11.5f, 0);
        Program.Check(p2 == null && p4 == "Claude" && late == "Gemini" && other == "Gemini",
            "BASEWIDEN2 pick (plan-6 3.2-3 · 4): the worker before — nobody for 3 s after its turn, then it first even over a waiting member; after 2 min the waiting member; the worker before busy (another skill) → the waiting member takes it");
        // after the dig: no pickaxe asked; a member resting (/ai stop) left out
        var sd = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); sd.Phase = AIBaseWiden.PhSeal;
        var s4 = new WidenState(); var weak = M("Claude", 0, 0, waiting: true, pick: 20);
        string np = AIBaseWiden.Pick(sd, s4, new List<WidenMember> { weak }, 100, U, 11.5f, 0);
        var s5 = new WidenState(); AIBaseWiden.Rest(s5, "Claude", U);
        string rested = AIBaseWiden.Pick(sd, s5, new List<WidenMember> { M("Claude", 0, 0, waiting: true), M("Gemini", 9, 0, waiting: true) }, 0, U + 10, 11.5f, 0);
        Program.Check(np == "Claude" && rested == "Gemini", "BASEWIDEN2 pick after the dig: no pickaxe asked (seal: minReduction left out); a member resting after /ai stop is left out (결정 1 · 9)");
        // seal short of blocks (P4): nobody without them (no 2 min wait for one with them), one with them first over the worker before
        var sh = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); sh.Phase = AIBaseWiden.PhSeal; sh.SealShort = 6;
        var s6 = new WidenState();
        var poor = M("Claude", 0, 0); poor.Blocks = 2; var rich = M("Gemini", 9, 0); rich.Blocks = 8;
        string none = AIBaseWiden.Pick(sh, s6, new List<WidenMember> { poor }, 0, U + 600, 11.5f, 0);
        AIBaseWiden.TurnEnd(sh, s6, "Claude", U + 600);
        string rich1 = AIBaseWiden.Pick(sh, s6, new List<WidenMember> { poor, rich }, 0, U + 610, 11.5f, 0);
        var s7 = new WidenState(); AIBaseWiden.Claim(sh, s7, "Claude", U);
        string letGo = AIBaseWiden.Pick(sh, s7, new List<WidenMember> { poor }, 0, U + 1, 11.5f, 0);
        Program.Check(none == null && rich1 == "Gemini" && letGo == null && s7.Worker("d1") == null,
            "BASEWIDEN2 pick (plan-6 3.2-4 · P4 seal_short): no member with the blocks short → nobody (no failed start); the one with them first over the worker before, without the 2 min wait; a worker without them is let go");
    }

    static void X1NextStep()
    {
        var s = new WidenState();
        var built = new List<string>(AIBaseWiden.Built); AIBaseWiden.Built.Clear();   // the X1 build's table (no step after the dig built)
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhSeal; d.PhaseUnix = U;
        string none = AIBaseWiden.NextStep(d, s, true, U + 1);
        AIBaseWiden.Built.UnionWith(built);
        Program.Check(none == AIBaseWiden.Done && d.State == BasePlanDig.Done && AIBaseWiden.NextStep(Job(Rect(1, 1, 1, 1)), s, true, U) == "",
            "BASEWIDEN2 NextStep (plan-6 4.2 하4): the X1 build carries out no step after the dig — a job in seal goes on to done (the one temporary table); a job digging gives \"\"");
        var keep = new List<string>(AIBaseWiden.Built); AIBaseWiden.Built.Clear(); AIBaseWiden.Built.Add(AIBaseWiden.PhSeal);   // a seal-only build (the X3 table)
        try
        {
            var a = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); a.Phase = AIBaseWiden.PhSeal;
            string ok = AIBaseWiden.NextStep(a, s, true, U);
            string f1 = AIBaseWiden.NextStep(a, s, false, U + 10); long fu = a.FailUnix;
            string f2 = AIBaseWiden.NextStep(a, s, false, U + 10 + 1799); bool openAt2 = a.Open;
            string back = AIBaseWiden.NextStep(a, s, true, U + 1900); long cleared = a.FailUnix;
            string f3 = AIBaseWiden.NextStep(a, s, false, U + 2000), f4 = AIBaseWiden.NextStep(a, s, false, U + 2000 + 1801);
            var b = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); b.Phase = AIBaseWiden.PhSeal; b.Broken = true;
            AIBaseWiden.NextStep(b, s, true, U); string bb = AIBaseWiden.NextStep(b, s, true, U + 1801);
            var dd = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); dd.Phase = AIBaseWiden.PhDoor;
            string skip = AIBaseWiden.NextStep(dd, s, true, U);
            Program.Check(ok == AIBaseWiden.PhSeal && f1 == "" && fu == U + 10 && f2 == "" && openAt2 && back == AIBaseWiden.PhSeal && cleared == 0 && f3 == "" && f4 == "stopped seal_fail" && a.StopWhy == AIBaseWiden.SealFail
                          && bb == "stopped seal_fail" && skip == AIBaseWiden.Done,
                "BASEWIDEN2 NextStep (plan-6 3.1): a built step → its name; not counted (no record, a field broken) → wait, fail_unix kept; counted once → cleared; 30 min not counted → stopped seal_fail; a step not built (door in a seal-only build) → done");
        }
        finally { AIBaseWiden.Built.Clear(); AIBaseWiden.Built.UnionWith(keep); }
    }

    static void X1Wired()
    {
        string flow = Src("Core/AIBasePlanFlow.cs"), run = Src("AIBaseWidenRun.cs"), plan = Src("AIBasePlan.Widen.cs"), core = Src("Core/AIBaseWiden.cs");
        Program.Check(flow.Contains("AIBaseWiden.Snapshot(job2, read.Input.Area, AIBaseDigRules.Context(read.Input, null).Base);") && run.Contains("AIBaseWiden.Snapshot(d, input.Area, c.Base);")
                      && plan.Contains("AIBaseWiden.OldDoors(d, input)") && core.Contains("public static bool SealFlow = true;"),
            "BASEWIDEN2 wiring (X1): a widen answer's job and the test command's job keep their snapshot when made; an old job still digging takes its doors when its input is read; the switch is off in this build");
    }
}
