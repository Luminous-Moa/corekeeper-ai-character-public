// WM — the member's failure memory (Core/AIWayMemory.cs): one record per place, reason and sub key (WM1), whatever activity
// noted it (WM2), the chooser's answer (WM3), each reason's letting go (WM4), a no-way judged in range seen from far (WM5), the
// way out of an exit (WM6), the index against a plain search (WM7), the saved form (WM8), the seed from the exit records (WM9),
// the entrance's table (WM10), kind for kind (WM11), the zero-step record (WM12).
using System;
using System.Collections.Generic;

public static class WayMemoryTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "WM " + what);

    // what the asker knows: a map of cells (unseen when absent), their blocked reasons, the body, the plans, the tool …
    internal sealed class Me : IWayNow
    {
        public float T; public long U = 1000000; public (int x, int y) B; public int R; public int Radius = 40;
        public readonly Dictionary<(int, int), byte> Map = new Dictionary<(int, int), byte>(); public readonly Dictionary<(int, int), byte> Why = new Dictionary<(int, int), byte>();
        public int ToolV = -1; public readonly Dictionary<(int, int), long> Layers = new Dictionary<(int, int), long>(); public readonly Dictionary<(int, int), int> Grounds = new Dictionary<(int, int), int>();
        public readonly Dictionary<(int, int), byte> Tiles = new Dictionary<(int, int), byte>();
        public float Now => T; public long Unix => U + (long)T; public (int x, int y) Body => B; public int Room => R;
        public bool InRange(int x, int y) => Math.Max(Math.Abs(x - B.x), Math.Abs(y - B.y)) <= Radius;
        public byte MapCell(int x, int y) => Map.TryGetValue((x, y), out var s) ? s : WayRing.Unseen;
        public byte MapWhy(int x, int y) => Why.TryGetValue((x, y), out var s) ? s : AIMapWhy.Unknown;
        public int Tool => ToolV;
        public long Layer(int x, int y) => Layers.TryGetValue((x, y), out var l) ? l : 0; public int GroundAt(int x, int y) => Grounds.TryGetValue((x, y), out var g) ? g : -1;
        public byte TileState(int x, int y) => Tiles.TryGetValue((x, y), out var t) ? t : (byte)255;
        public void Fill(int x0, int y0, int x1, int y1, byte s, byte why = AIMapWhy.Wall) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) { Map[(x, y)] = s; if (s == WayRing.Blocked) Why[(x, y)] = why; else Why.Remove((x, y)); } }
    }
    // a corridor running east from (x0,y) to (x1,y), walls on both sides
    internal static (int x, int y)[] Corridor(Me me, int x0, int x1, int y, byte side = AIMapWhy.Wall)
    {
        me.Fill(x0 - 1, y - 1, x1 + 1, y + 1, WayRing.Blocked, side);
        var c = new List<(int x, int y)>(); for (int x = x0; x <= x1; x++) { me.Map[(x, y)] = WayRing.Walk; me.Why.Remove((x, y)); c.Add((x, y)); }
        return c.ToArray();
    }
    static WayPlace Gate(int x, int y, int dir) => WayPlace.Gate(x, y, dir, $"exit:{x},{y}");
    static WayFail N(AIWayMemory m, Me me, in WayPlace at, WayReason why, string sub = "", WayEvidence ev = null, int act = 1) => m.Note(at, why, sub, ev, act, why.ToString(), me.T, me.Unix);
    static WayVerdict A(AIWayMemory m, Me me, in WayPlace at, WayChooser who = WayChooser.Code, WayAskFor extra = default) => m.Ask(who, at, me, extra);

    public static void Run()
    {
        SameKey(); AnyActivity(); Chooser(); LettingGo(); FarNoPath(); LiveNoPath(); PeerBaseLiveCapture(); WayOut(); IndexSearch(); Saved(); LegacyEnumDeserialization(); SeedRows(); Entrance(); EndPlace(); HaltWayOut(); KindForKind(); ZeroStep(); Wiring();
        ScaledRule(); TripStops(); TripStopRingClosestOnly(); PlanNoneCells(); Fills();
        MultiStrongestVerdict(); MultiInfiniteCapPriority(); MultiExpiredAndTieBreak();
    }

    // WM16: a fill failed at a cell (FillFailed, the kind its sub) and a kind turned off (FillKindOff) — 600 s, the cell sooner when its
    // layers change; neither saved
    static void Fills()
    {
        var me = new Me(); me.Layers[(3, 4)] = 11; var m = new AIWayMemory();
        m.NoteFill(me, 3, 4, FillKind.Water, "게임 거절", false); m.NoteFill(me, 3, 4, FillKind.Lava, "게임 거절", false);
        int recs = 0; foreach (var r in m.Live) if (r.Reason == WayReason.FillFailed) recs++;
        bool banned = m.FillBans(me).Cells.Contains((3, 4));
        me.T = 10f; bool same = A(m, me, WayPlace.Tile(3, 4), extra: new WayAskFor { Reasons = w => w == WayReason.FillFailed }).Skip;
        me.Layers[(3, 4)] = 0; me.T = 20f; bool unknown = A(m, me, WayPlace.Tile(3, 4)).Skip;
        bool saved = Array.IndexOf(m.ToRows().reason, (int)WayReason.FillFailed) < 0;
        me.T = 599f; bool held = A(m, me, WayPlace.Tile(3, 4)).Skip; me.T = 601f; bool time = !A(m, me, WayPlace.Tile(3, 4)).Skip;
        var m2 = new AIWayMemory(); me.T = 0f; me.Layers[(3, 4)] = 11; m2.NoteFill(me, 3, 4, FillKind.Water, "x", false);
        me.Layers[(3, 4)] = 12; me.T = 3f; bool soon = A(m2, me, WayPlace.Tile(3, 4)).Skip; me.T = 6f; bool layer = !A(m2, me, WayPlace.Tile(3, 4)).Skip && m2.Tombs[m2.Tombs.Count - 1].ReleasedBy == "layer";
        var m3 = new AIWayMemory(); me.T = 0f; m3.NoteFill(me, 5, 5, FillKind.Lava, "x", true);
        me.T = 599f; var k1 = m3.FillBans(me).Kinds; me.T = 601f; var k2 = m3.FillBans(me).Kinds;
        // Out-of-view FillBans does not read live layers (Layer returns 0); moving back into view detects layer change and releases the ban.
        var visMe = new ViewGuardedMe { B = (3, 4), ViewRange = 5 };
        visMe.ServerLayers[(3, 4)] = 11;
        var m4 = new AIWayMemory();
        m4.NoteFill(visMe, 3, 4, FillKind.Water, "게임 거절", false);
        int readsAfterNote = visMe.LiveReads;
        visMe.B = (40, 0);
        visMe.ServerLayers[(3, 4)] = 12;
        visMe.T = 10f;
        bool oovHeld = m4.FillBans(visMe).Cells.Contains((3, 4)) && visMe.LiveReads == readsAfterNote;
        visMe.B = (3, 4);
        visMe.T = 20f;
        bool inViewReleased = !m4.FillBans(visMe).Cells.Contains((3, 4))
            && m4.Tombs.Count > 0 && m4.Tombs[m4.Tombs.Count - 1].ReleasedBy == "layer"
            && visMe.LiveReads == readsAfterNote + 1;
        Check(recs == 2 && banned && same && unknown && saved && held && time && soon && layer && k1.Contains(FillKind.Lava) && !k1.Contains(FillKind.Water) && k2.Count == 0 && oovHeld && inViewReleased,
            $"WM16 FillFailed: water and lava at one cell two records ({recs}), its cell banned ({banned}); the same layers held, layers not read held ({same} {unknown}); not saved ({saved}); 599 s held, 601 s let go ({held} {time}); its layers changed: let go at the 5 s check ({soon} {layer}); FillKindOff the kind only, 600 s; out-of-view ban held with 0 live reads ({oovHeld}) and released on re-entering view ({inViewReleased})");
    }

    sealed class ViewGuardedMe : IWayNow, IWayBodyKnown
    {
        public float T; public long U = 1000000; public (int x, int y) B; public int ViewRange = 5; public bool KnownBody = true;
        public int LiveReads;
        public readonly Dictionary<(int, int), long> ServerLayers = new Dictionary<(int, int), long>();
        public bool BodyKnown => KnownBody;
        public float Now => T; public long Unix => U + (long)T; public (int x, int y) Body => B; public int Room => 0;
        public bool InRange(int x, int y) => Math.Max(Math.Abs(x - B.x), Math.Abs(y - B.y)) <= 40;
        public byte MapCell(int x, int y) => WayRing.Unseen;
        public byte MapWhy(int x, int y) => AIMapWhy.Unknown;
        public int Tool => -1;
        public int GroundAt(int x, int y) => -1;
        public byte TileState(int x, int y) => 255;
        public long Layer(int x, int y)
        {
            if (!KnownBody) return 0;
            bool inView = Math.Max(Math.Abs(x - B.x), Math.Abs(y - B.y)) <= ViewRange;
            if (!inView) return 0;
            LiveReads++;
            return ServerLayers.TryGetValue((x, y), out var l) ? l : 0;
        }
    }

    // WM15: a far walk's stop (TripStop) — 600 s; the member's seen map round where it was blocked changed (5 s apart), a better
    // tool, the target reached let it go; the body moving off does not; its fact on the option; not saved
    static void TripStops()
    {
        var me = new Me { B = (0, 0), ToolV = 30 }; me.Fill(-20, -20, 60, 20, WayRing.Walk);
        var m = new AIWayMemory();
        var r = m.NoteTripStop(me, (200, 0), (12, 5), (29, 0), 171, "구간 4개를 갔으나 가까워지지 않음", "dig:200,0");
        bool Out(AIWayMemory mm, float t) { me.T = t; return mm.PlanNoneOut(me, 200, 0, true, out _); }
        me.B = (150, 0); bool far = Out(m, 30f); me.B = (0, 0);
        string note = m.TripNote(me, 200, 0);
        bool time = Out(m, 599f) && !Out(m, 601f) && r.ReleasedBy == "time";
        var m2 = new AIWayMemory(); me.T = 0f; var r2 = m2.NoteTripStop(me, (200, 0), (12, 5), (29, 0), 171, "x", "k");
        me.Map[(50, 10)] = WayRing.Blocked; bool outside = Out(m2, 10f);
        me.Map[(31, 0)] = WayRing.Blocked; bool soon = Out(m2, 12f); bool map = !Out(m2, 16f) && r2.ReleasedBy == "map";
        me.Map.Remove((31, 0)); me.Map[(31, 0)] = WayRing.Walk; me.Map[(50, 10)] = WayRing.Walk;
        var m3 = new AIWayMemory(); me.T = 0f; me.ToolV = 30; var r3 = m3.NoteTripStop(me, (200, 0), (12, 5), (29, 0), 171, "x", "k");
        me.ToolV = 40; bool tool = !Out(m3, 1f) && r3.ReleasedBy == "tool"; me.ToolV = 30;
        var m4 = new AIWayMemory(); me.T = 0f; var r4 = m4.NoteTripStop(me, (200, 0), (12, 5), (29, 0), 171, "x", "k");
        m4.NotePlanNone(me, 300, 0, "y", "dig:300,0", null, true, 1); var p4 = m4.NotePlanNone(me, 200, 0, "z", "dig:200,0", null, true, 1);
        bool arrived = m4.Arrived(me, 200, 0) == 2 && r4.ReleasedBy == "arrived" && p4.ReleasedBy == "arrived" && m4.TripNote(me, 300, 0) == "";
        bool saved = Array.IndexOf(m4.ToRows().reason, (int)WayReason.TripStop) < 0;
        Check(far && note.StartsWith(" 지난 구간 이동 기록: 30초 전 (12,5)에서 멈춤 — 구간 4개를 갔으나") && note.Contains("가장 가까웠던 (29,0) 8칸 안") && !note.Contains("멈춘 자리") && !note.Contains("멤버 공용")
            && time && outside && soon && map && tool && arrived && saved,
            $"WM15 TripStop: held with the body far ({far}); its fact '{note}'; 599 s held, 601 s let go ({time}); a cell changed off the ring held ({outside}), next to the block let go by map at the 5 s check ({soon} {map}); a better tool at once ({tool}); reached — its way not found too ({arrived}); not saved ({saved})");
    }

    // TripStop watches the map ring around closest only: unrelated changes near stopAt do not release by=map early.
    static void TripStopRingClosestOnly()
    {
        var me = new Me { B = (0, 0), ToolV = 30 }; me.Fill(-20, -20, 60, 20, WayRing.Walk);
        var m = new AIWayMemory();
        var r = m.NoteTripStop(me, (200, 0), (0, 0), (30, 0), 170, "먼 목표 (200,0) 멈춤", "dig:200,0");
        bool ringClosestOnly = r.Ev.RingAt != null && r.Ev.RingAt.Length == 1 && r.Ev.RingAt[0] == (30, 0);
        // Edit near stopAt (0,0) -> (2,0) is 28 tiles away from closest (30,0): must NOT release even after 15s
        me.Map[(2, 0)] = WayRing.Blocked;
        me.T = 15f;
        bool heldAfterStopAtEdit = m.PlanNoneOut(me, 200, 0, true, out _) && r.Live;
        // Edit near closest (30,0) -> (32,0) within SideRing (8): releases with by=map after 5s check interval
        me.Map[(32, 0)] = WayRing.Blocked;
        me.T = 21f;
        bool releasedByClosest = !m.PlanNoneOut(me, 200, 0, true, out _) && !r.Live && r.ReleasedBy == "map";
        Check(ringClosestOnly && heldAfterStopAtEdit && releasedByClosest,
            $"WM15c TripStop ring watches closest only ({ringClosestOnly}): stopAt edit keeps block ({heldAfterStopAtEdit}), closest edit releases by=map ({releasedByClosest})");
    }

    // WM15b: the cells the code's choosing leaves out (PlanNone from about here, TripStop), and a better tool than a PlanNone's plan
    static void PlanNoneCells()
    {
        var me = new Me { B = (0, 0), ToolV = 30 }; var m = new AIWayMemory();
        m.NotePlanNone(me, 80, 0, "x", "dig:80,0", null, true, 1); m.NoteTripStop(me, (200, 0), (12, 5), (29, 0), 171, "y", "k");
        var all = m.PlanNoneTiles(me, true); var only = m.PlanNoneTiles(me, false);
        me.B = (20, 0); var off = m.PlanNoneTiles(me, true);
        bool tool0 = m.PlanNoneToolRecheck(me, 80, 0); me.ToolV = 40; bool tool1 = m.PlanNoneToolRecheck(me, 80, 0);
        Check(all.SetEquals(new[] { (80, 0), (200, 0) }) && only.SetEquals(new[] { (80, 0) }) && off.SetEquals(new[] { (200, 0) }) && !tool0 && tool1,
            "WM15b PlanNoneTiles: a way not found and a far walk's stop; the body past the distance rule: the stop only; a better tool than the plan's: a plan again is due");
    }

    // WM14: the Scaled distance rule is the distance alone — max(6, an eighth of the way from where it was judged to the place)
    static void ScaledRule()
    {
        var me = new Me { B = (0, 0), R = 3 }; var m = new AIWayMemory(); var at = WayPlace.Tile(80, 0);
        N(m, me, at, WayReason.NoPath, ev: new WayEvidence { From = (0, 0), FromKnown = true, FromRoom = 3, FromRule = FromRule.Scaled, InRange = false });
        me.B = (9, 0); bool near = A(m, me, at).Skip;
        me.B = (11, 0); bool off = !A(m, me, at).Skip;   // the same space: off by the distance alone
        var m2 = new AIWayMemory(); me.B = (0, 0);
        N(m2, me, WayPlace.Tile(20, 0), WayReason.NoPath, ev: new WayEvidence { From = (0, 0), FromKnown = true, FromRoom = 3, FromRule = FromRule.Scaled, InRange = false });
        me.B = (5, 0); bool floor = A(m2, me, WayPlace.Tile(20, 0)).Skip; me.B = (7, 0); bool past = !A(m2, me, WayPlace.Tile(20, 0)).Skip;
        Check(near && off && floor && past, $"WM14 Scaled: 80 tiles off — held 9 tiles from where judged, not that place's at 11 in the same space; 20 tiles off — the floor 6 ({near} {off} {floor} {past})");
    }

    // WM1
    static void SameKey()
    {
        var me = new Me(); var m = new AIWayMemory();
        var ev1 = new WayEvidence(); var ev2 = new WayEvidence();
        var a = N(m, me, Gate(5, 5, 0), WayReason.DeadEnd, ev: ev1); var b = N(m, me, Gate(5, 5, 0), WayReason.DeadEnd, ev: ev2);
        Check(a == b && m.Live.Count == 1 && a.Count == 2 && a.Ev == ev2, "WM1 the same exit, reason and way out twice: one record, Count 2, the new evidence");
        N(m, me, Gate(5, 5, 0), WayReason.Loop);
        Check(m.Live.Count == 2, "WM1 the same place, another reason: another record");
        N(m, me, Gate(5, 5, 1), WayReason.DeadEnd);
        Check(m.Live.Count == 3, "WM1 a dead end the other way out of the cell: another record");
        var f1 = N(m, me, Gate(7, 7, 0), WayReason.Failed, "k1"); var f2 = N(m, me, Gate(7, 7, 1), WayReason.Failed, "k1");
        Check(f1 == f2 && m.Live.Count == 4, "WM1 a walk failure the other way out of the cell: the same record (the whole gate)");
        N(m, me, Gate(7, 7, 0), WayReason.Failed, "k2");
        Check(m.Live.Count == 5, "WM1 [M-9] the same cell, another failure key: another record");
        var x1 = N(m, me, WayPlace.Exit(new[] { (1, 1, 0), (1, 2, 0) }), WayReason.DeadEnd); var x2 = N(m, me, WayPlace.Exit(new[] { (1, 2, 0), (1, 3, 0) }), WayReason.DeadEnd);
        Check(x1 == x2 && x1.Place.Mouth.Length == 3 && A(m, me, Gate(1, 3, 0)).Skip, "WM1 [M-1] two exits whose mouth cells meet: one record, its mouth grown");
        var g1 = N(m, me, WayPlace.Ground(40, 40, 8f), WayReason.HeadLost); var g2 = N(m, me, WayPlace.Ground(43, 40, 8f), WayReason.HeadLost); var g3 = N(m, me, WayPlace.Ground(47, 40, 8f), WayReason.HeadLost);
        Check(g1 == g2 && g3 != g1, "WM1 ground within 3 tiles is the same ground, 4 tiles off another");
        // overflow: the time-capped ones whose time passed go first, then the earliest
        var small = new AIWayMemory(new WayMemoryParams { MaxLive = 4 }); var t = new Me();
        N(small, t, WayPlace.Tile(0, 0), WayReason.Failed); N(small, t, WayPlace.Tile(1, 0), WayReason.Failed);
        t.T = 50f; N(small, t, WayPlace.Tile(2, 0), WayReason.DeadEnd); N(small, t, WayPlace.Tile(3, 0), WayReason.DeadEnd);
        t.T = 60f; N(small, t, WayPlace.Tile(4, 0), WayReason.DeadEnd);
        bool swept = small.Live.Count == 3 && small.Tombs.Count == 2 && small.Tombs[0].ReleasedBy == "time";
        t.T = 70f; N(small, t, WayPlace.Tile(5, 0), WayReason.DeadEnd); N(small, t, WayPlace.Tile(6, 0), WayReason.DeadEnd);
        Check(swept && small.Live.Count == 4 && small.Find(WayPlace.Tile(2, 0), t) == null && small.Find(WayPlace.Tile(3, 0), t) != null && small.Tombs[small.Tombs.Count - 1].ReleasedBy == "over",
            "WM1 [S-6] past MaxLive: the records whose time passed are swept first, then the earliest is let go");
    }

    // WM2
    static void AnyActivity()
    {
        var me = new Me(); var m = new AIWayMemory();
        var a = N(m, me, Gate(3, 3, 2), WayReason.DeadEnd, act: WayNotes.ActExplore); var b = N(m, me, Gate(3, 3, 2), WayReason.DeadEnd, act: WayNotes.ActDest);
        Check(a == b && a.Count == 2 && a.Acts == (WayNotes.ActExplore | WayNotes.ActDest), "WM2 a dead end noted by the exploration and by a goto: one record, both activities");
    }

    static WayPlace PlaceFor(WayReason w, int i)
    {
        if (w == WayReason.HeadLost || w == WayReason.SideNone && i % 2 == 0) return WayPlace.Ground(i * 30, 100, 8f);
        if (w == WayReason.FillKindOff) return WayPlace.NoPlace("kind");
        if (AIWayMemory.BlindOnly(w)) return WayPlace.Tile(i * 30, 200, 6f, true);
        if (w == WayReason.GroundMismatch) return WayPlace.Tile(i * 30, 300);
        if (AIWayMemory.Directional(w) || w == WayReason.ExitGone || w == WayReason.Relost || w == WayReason.ArrivedNothing || w == WayReason.NavFailed || w == WayReason.DarkEnd) return Gate(i * 30, 0, 0);
        return WayPlace.Tile(i * 30, 400);
    }
    // WM3
    static void Chooser()
    {
        var me = new Me(); var bad = new List<string>(); int namedSkip = 0, n = 0;
        foreach (WayReason w in Enum.GetValues(typeof(WayReason)))
        {
            if (w == WayReason.None || w == WayReason.Fled) continue;
            var m = new AIWayMemory(); var at = PlaceFor(w, n++); var x = new WayAskFor { Sub = w == WayReason.FillKindOff ? "s" : null };
            if (A(m, me, at, WayChooser.Code, x).Kind != WayVerdictKind.Use || A(m, me, at, WayChooser.Named, x).Kind != WayVerdictKind.Use) bad.Add(w + ":none");
            var r = N(m, me, at, w, w == WayReason.FillKindOff ? "s" : "");
            var c = A(m, me, at, WayChooser.Code, x); var nm = A(m, me, at, WayChooser.Named, x);
            if (nm.Kind == WayVerdictKind.Skip) namedSkip++;
            if (c.Kind != WayVerdictKind.Skip || c.Rec != r || nm.Kind != WayVerdictKind.UseWithFact || nm.Rec != r) bad.Add(w + ":live");
            m.Release(r, "clear", me.T, me.Unix);
            if (A(m, me, at, WayChooser.Code, x).Kind != WayVerdictKind.Use || A(m, me, at, WayChooser.Named, x).Kind != WayVerdictKind.Use) bad.Add(w + ":released");
        }
        Check(bad.Count == 0 && namedSkip == 0 && n >= 25, $"WM3 every reason ({n}): none → Use; live → Code Skip, Named UseWithFact (never Skip); released → Use: {string.Join(" ", bad)}");
    }

    // WM4
    static void LettingGo()
    {
        // the ring reasons: same → Skip a day later; a cell of the ring flips → Use and a tombstone by map
        foreach (var w in new[] { WayReason.DeadEnd, WayReason.Loop, WayReason.BlindDigFail, WayReason.NoStand, WayReason.NoPath })
        {
            var me = new Me(); var m = new AIWayMemory(); var cor = Corridor(me, 10, 15, 0);
            var at = w == WayReason.BlindDigFail ? WayPlace.Tile(12, 0, 6f, true) : w == WayReason.NoStand || w == WayReason.NoPath ? WayPlace.Tile(12, 0) : Gate(10, 0, 0);
            var r = N(m, me, at, w, ev: WayRing.Of(me, cor, 1, false));
            me.T = 86400f; bool held = A(m, me, at).Skip;
            me.Map[(12, 1)] = WayRing.Walk; me.T += 6f;   // a side wall dug
            var v = A(m, me, at);
            Check(held && !v.Skip && !r.Live && r.ReleasedBy == "map", $"WM4 {w}: the same ring a day later held; a wall beside the corridor dug → let go by map ({r.ReleasedBy})");
        }
        {   // [s-7] a critter walking by the corridor is no change; a new cell past the ring is none either; a corridor cell blocked → change
            var me = new Me(); var m = new AIWayMemory(); var cor = Corridor(me, 10, 15, 0);
            var r = N(m, me, Gate(10, 0, 0), WayReason.DeadEnd, ev: WayRing.Of(me, cor, 1, false));
            me.T = 10f; me.Map[(13, 0)] = WayRing.Blocked; me.Why[(13, 0)] = AIMapWhy.Critter; me.Map[(30, 30)] = WayRing.Walk;
            bool held = A(m, me, Gate(10, 0, 0)).Skip;
            me.T = 20f; me.Why[(13, 0)] = AIMapWhy.Wall;
            Check(held && !A(m, me, Gate(10, 0, 0)).Skip && r.ReleasedBy == "map", "WM4 [R13][s-7] a critter in the corridor or a new cell past the ring: held; a corridor cell walled: let go");
        }
        // the time-only reasons: the ring changes, still held until their time
        foreach (var (w, sec) in new[] { (WayReason.ExitGone, 45f), (WayReason.Relost, 45f), (WayReason.ArrivedNothing, 45f), (WayReason.NavFailed, 45f), (WayReason.DeadEndByThing, 120f), (WayReason.Failed, 45f), (WayReason.Stall, 60f), (WayReason.HeadLost, 120f), (WayReason.BlindDigNear, 90f), (WayReason.ZeroStep, 120f), (WayReason.FillKindOff, 600f) })
        {
            var me = new Me(); var m = new AIWayMemory(); var cor = Corridor(me, 10, 15, 0);
            var at = w == WayReason.HeadLost ? WayPlace.Ground(12, 0, 8f) : w == WayReason.BlindDigNear ? WayPlace.Tile(12, 0, 6f, true) : w == WayReason.FillKindOff ? WayPlace.NoPlace("k") : Gate(10, 0, 0);
            var x = new WayAskFor { Sub = w == WayReason.FillKindOff ? "k" : null };
            var r = N(m, me, at, w, w == WayReason.FillKindOff ? "k" : "", WayRing.Of(me, cor, 1, false));
            me.Fill(9, -1, 16, 1, WayRing.Walk); me.T = sec - 1f;
            bool held = A(m, me, at, WayChooser.Code, x).Skip; float left = A(m, me, at, WayChooser.Code, x).ReleaseIn;
            me.T = sec + 0.01f;
            Check(held && Math.Abs(left - 1f) < 0.01f && !A(m, me, at, WayChooser.Code, x).Skip && r.ReleasedBy == "time", $"WM4 [N-2] {w}: the ring changed, held {sec - 1:F0} s ({left:F1} s left), let go by time at {sec:F0} s");
        }
        foreach (var w in new[] { WayReason.SideNone, WayReason.DarkEnd })
        {   // [N-3] the floor: 119 s held whatever is seen; after it more than SeenGain new cells let it go, fewer do not; a flip does
            var me = new Me(); var m = new AIWayMemory(); me.Fill(-8, -8, 8, 0, WayRing.Walk);
            var at = Gate(0, 0, 2);
            var r = N(m, me, at, w, ev: WayRing.Of(me, new[] { (0, 0) }, 8, true));
            me.Fill(-8, 1, 8, 8, WayRing.Walk); me.T = 119f;
            bool floor = A(m, me, at).Skip && Math.Abs(A(m, me, at).ReleaseIn - 1f) < 0.01f;
            var m2 = new AIWayMemory(); var me2 = new Me(); me2.Fill(-8, -8, 8, 0, WayRing.Walk);
            N(m2, me2, at, w, ev: WayRing.Of(me2, new[] { (0, 0) }, 8, true));
            me2.Fill(0, 1, 2, 1, WayRing.Walk); me2.T = 130f; bool three = A(m2, me2, at).Skip && float.IsPositiveInfinity(A(m2, me2, at).ReleaseIn);
            me2.Fill(3, 1, 4, 1, WayRing.Walk); me2.T = 140f; bool five = !A(m2, me2, at).Skip;
            var m3 = new AIWayMemory(); var me3 = new Me(); me3.Fill(-8, -8, 8, 0, WayRing.Walk);
            N(m3, me3, at, w, ev: WayRing.Of(me3, new[] { (0, 0) }, 8, true));
            me3.Map[(4, -4)] = WayRing.Blocked; me3.T = 125f; bool flip = !A(m3, me3, at).Skip;
            Check(floor && three && five && flip, $"WM4 [N-3] {w}: held through the floor (119 s) whatever is seen; after it +3 cells held (by evidence only), +5 let go, one cell flipped let go");
        }
        {   // a ground given up for SideNone: the floor too
            var me = new Me(); var m = new AIWayMemory(); var at = WayPlace.Ground(20, 20, 8f);
            N(m, me, at, WayReason.SideNone, ev: WayRing.Of(me, new[] { (20, 20) }, 8, true));
            me.Fill(12, 12, 28, 28, WayRing.Walk); me.T = 100f; bool floor = A(m, me, at).Skip; me.T = 121f;
            Check(floor && !A(m, me, at).Skip, "WM4 [N-5] ground given up for SideNone: held through the floor, then let go when its ring was seen");
        }
        {   // the tool, the layer, the ground, a farm cell — each held while not known now, let go when known and different
            var me = new Me(); var m = new AIWayMemory();
            var np = N(m, me, WayPlace.Tile(2, 2), WayReason.NoPath, ev: new WayEvidence { Tool = 2 });
            var gm = N(m, me, WayPlace.Tile(10, 10, 1f), WayReason.GroundMismatch, "seed", new WayEvidence { Grounds = new[] { (10, 10, 4) }, Seed = 9 });
            var fa = N(m, me, WayPlace.Tile(4, 4), WayReason.FarmHarm, "hoe", new WayEvidence { TileState = 1 });
            me.T = 86400f;
            bool held = A(m, me, WayPlace.Tile(2, 2)).Skip && A(m, me, WayPlace.Tile(10, 10)).Skip;
            me.ToolV = 3; me.Grounds[(10, 10)] = 5; me.T += 6f;
            bool farmTime = !A(m, me, WayPlace.Tile(4, 4)).Skip && fa.ReleasedBy == "time";
            // a fill failed at a cell: FillFailedSeconds, sooner when the cell's layers change (5 s apart)
            var mf = new AIWayMemory(); var mef = new Me();
            var fl = N(mf, mef, WayPlace.Tile(3, 3), WayReason.FillFailed, "dirt", new WayEvidence { Layer = 5, LayerKnown = true });
            mef.T = 599f; bool fillHeld = A(mf, mef, WayPlace.Tile(3, 3)).Skip; mef.Layers[(3, 3)] = 6; mef.T = 602f; bool fillTime = !A(mf, mef, WayPlace.Tile(3, 3)).Skip;
            var fl2 = N(mf, mef, WayPlace.Tile(3, 3), WayReason.FillFailed, "dirt", new WayEvidence { Layer = 6, LayerKnown = true }); mef.Layers[(3, 3)] = 7; mef.T = 610f;
            bool fillLayer = !A(mf, mef, WayPlace.Tile(3, 3)).Skip && fl2.ReleasedBy == "layer" && fl.ReleasedBy == "time";
            Check(held && !A(m, me, WayPlace.Tile(2, 2)).Skip && np.ReleasedBy == "tool" && !A(m, me, WayPlace.Tile(10, 10)).Skip && gm.ReleasedBy == "ground" && farmTime && fillHeld && fillTime && fillLayer,
                $"WM4 [M-4] tool -1, ground -1 now: held a day; a better tool, another ground let go; a farm cell's 120 s; a cell not filled held 599 s, let go by time at 600, its layers changed let go 5 s on ({fillHeld} {fillTime} {fillLayer})");
            var me2 = new Me(); var m2 = new AIWayMemory();
            var f1 = N(m2, me2, WayPlace.Tile(4, 4), WayReason.FarmHarm, "hoe", new WayEvidence { TileState = 1 }); N(m2, me2, WayPlace.Tile(4, 4), WayReason.FarmHarm, "hoe", new WayEvidence { TileState = 1 });
            me2.T = 130f; bool again = A(m2, me2, WayPlace.Tile(4, 4)).Skip; me2.Tiles[(4, 4)] = 3; me2.T = 140f;
            Check(again && !A(m2, me2, WayPlace.Tile(4, 4)).Skip && f1.ReleasedBy == "farm", "WM4 a farm cell's second failure holds 600 s, its state changed lets it go");
        }
    }

    // WM5
    static void LiveNoPath()
    {
        var m = new AIWayMemory(); var me = new Me { ToolV = 3 };
        var tile = WayPlace.Tile(40, 0);
        var ev = WayRing.Of(me, new[] { (40, 0) }, m.P.DestRing, false);
        ev.FromKnown = true; ev.From = (0, 0); ev.FromRoom = 1; ev.InRange = true; ev.Tool = 3;
        var r = N(m, me, tile, WayReason.NoPath, ev: ev);
        int version = m.Ver, high = m.ToolHigh; bool dirty = m.Dirty;
        bool Live(int x, int room)
        {
            me.B = (x, 0); me.R = room;
            var paths = AIWayMemory.CaptureNoPaths(m, me);
            return paths.errors == null && paths.live.Count == 1 && paths.live[0] == (r.Id, 40, 0);
        }
        Check(Live(0, 1) && Live(-1, 1) && Live(-60, 2), "live at 40, 41 and farther away in a different room");
        Check(Live(12, 2) && !Live(13, 2) && Live(13, 0) && Live(13, 1) && Live(0, 1), "moved only beyond 12 in another known room with target in range");
        me.Map[(40, 0)] = WayRing.Walk; me.T = 4.9f;
        Check(Live(0, 1), "map comparison waits five seconds");
        me.T = 5;
        Check(!Live(0, 1), "changed map releases at comparison");
        me.Map.Clear(); me.ToolV = 4;
        Check(!Live(0, 1) && r.Live && r.CheckedAt == 0 && m.Ver == version && m.ToolHigh == high && m.Dirty == dirty && m.Asks == 0 && m.Checks == 0,
            "tool and map checks do not mutate memory");

        me.ToolV = 3;
        var other = N(m, me, WayPlace.Tile(-3, 7), WayReason.NoPath,
            ev: WayRing.Of(me, new[] { (-3, 7) }, m.P.DestRing, false));
        N(m, me, WayPlace.Tile(2, 0), WayReason.NoPath, ev: new WayEvidence { MapRingKnown = true });
        N(m, me, WayPlace.Tile(3, 0), WayReason.NoPath, ev: WayRing.Of(me, new[] { (4, 0) }, m.P.DestRing, false));
        var bad = WayRing.Of(me, new[] { (5, 0) }, m.P.DestRing, false);
        bad.RingTiles = m.P.DestRing + 1;
        N(m, me, WayPlace.Tile(5, 0), WayReason.NoPath, ev: bad);
        me.T += 5;
        var (live, errors) = AIWayMemory.CaptureNoPaths(m, me);
        Check(errors == null && live.Count == 2 && other.Id != r.Id && live.Contains((r.Id, 40, 0)) && live.Contains((other.Id, -3, 7)),
            "only intact destination rings keep their own ID and tile");
        var json = AIReportWorld.BridgeJson(new ReportWorldFacts { NoPathLive = live }, s => s);
        Check(json.Contains($"[{r.Id},40,0]") && json.Contains($"[{other.Id},-3,7]"), "both live identities reach the report");
    }

    static void FarNoPath()
    {
        var me = new Me { B = (0, 0), R = 3 }; var m = new AIWayMemory(); var at = WayPlace.Tile(20, 0);
        N(m, me, at, WayReason.NoPath, ev: new WayEvidence { From = (0, 0), FromKnown = true, FromRoom = 3, InRange = true });
        bool here = A(m, me, at).Skip;
        me.B = (-40, 0); me.R = 9;   // 40 tiles off, another space: the target out of range
        bool outIn = A(m, me, at).Skip;
        me.B = (10, 0); me.R = 9; me.Radius = 40;   // 10 tiles off: within the 12 — still that place
        bool near = A(m, me, at).Skip;
        me.B = (-15, 0);   // 15 off, another space, the target in range
        bool inRange = !A(m, me, at).Skip;
        me.R = 0; bool corridor = A(m, me, at).Skip;   // a corridor (0) is no other space
        var m2 = new AIWayMemory(); var me2 = new Me { B = (0, 0), R = 3 };
        N(m2, me2, at, WayReason.NoPath, ev: new WayEvidence { From = (0, 0), FromKnown = true, FromRoom = 3, InRange = false });
        me2.B = (-40, 0); me2.R = 9; bool notJudged = !A(m2, me2, at).Skip;
        Check(here && outIn && near && inRange && corridor && notJudged,
            $"WM5 [R3][M-4] a no-way judged in range: at its place held; far in another space, the target out of range: held (⑤); 12 tiles off still that place; another space with the target in range: not that place's (kept); a corridor is no other space; judged out of range and far: not held ({here} {outIn} {near} {inRange} {corridor} {notJudged})");
    }

    // WM6
    static void WayOut()
    {
        var me = new Me(); var m = new AIWayMemory();
        N(m, me, WayPlace.Exit(new[] { (5, 5, 0), (5, 6, 0) }), WayReason.DeadEnd); N(m, me, Gate(9, 9, 0), WayReason.Failed);
        Check(A(m, me, Gate(5, 5, 0)).Skip && !A(m, me, Gate(5, 5, 1)).Skip && A(m, me, Gate(5, 5, -1)).Skip && A(m, me, Gate(9, 9, 1)).Skip
              && A(m, me, WayPlace.Exit(new[] { (5, 7, 0), (5, 6, 0) })).Skip && !A(m, me, WayPlace.Exit(new[] { (5, 7, 0), (5, 6, 1) })).Skip,
            "WM6 [M-1] a dead end the same way out: left out; the other way out: not; the way not known: left out; a failure: the whole gate; another mouth of the same exit (a cell in the record) the same way: left out");
    }

    // WM7
    static void IndexSearch()
    {
        var rnd = new Random(7); var me = new Me(); var m = new AIWayMemory(new WayMemoryParams { MaxLive = 600 });
        var kinds = new[] { WayReason.DeadEnd, WayReason.Loop, WayReason.NoPath, WayReason.BlindDigFail };
        for (int i = 0; i < 500; i++)
        {
            me.T = i * 0.01f; int x = rnd.Next(-60, 60), y = rnd.Next(-60, 60);
            switch (rnd.Next(4))
            {
                case 0: N(m, me, WayPlace.Exit(new[] { (x, y, rnd.Next(-1, 4)), (x + 1, y, rnd.Next(-1, 4)) }), kinds[rnd.Next(2)]); break;
                case 1: N(m, me, WayPlace.Tile(x, y, rnd.Next(0, 9), rnd.Next(2) == 0), rnd.Next(2) == 0 ? WayReason.NoPath : WayReason.BlindDigFail); break;
                case 2: N(m, me, WayPlace.Ground(x, y, 8f), WayReason.DarkEnd, ev: null); break;
                default: N(m, me, WayPlace.Tile(x, y), WayReason.GroundMismatch); break;
            }
        }
        me.T = 1000f; int diff = 0, hits = 0;
        for (int q = 0; q < 3000; q++)
        {
            int x = rnd.Next(-70, 70), y = rnd.Next(-70, 70);
            WayPlace at;
            switch (q % 4) { case 0: at = WayPlace.Exit(new[] { (x, y, rnd.Next(-1, 4)) }); break; case 1: at = WayPlace.Tile(x, y, 0f, rnd.Next(2) == 0); break; case 2: at = WayPlace.Ground(x, y, 0f); break; default: at = WayPlace.Tile(x, y); break; }
            var got = m.Find(at, me);
            WayFail want = null; foreach (var r in m.Live) if (AIWayMemory.PlaceMeets(r, at) && r.Reason != WayReason.Fled && (want == null || r.At > want.At || r.At == want.At && r.Id > want.Id)) want = r;
            if (got != want) diff++; if (got != null) hits++;
        }
        Check(diff == 0 && hits > 200, $"WM7 the index's answer = the plain search's over 500 records and 3000 asks ({hits} found, {diff} differ)");
    }

    // WM8
    static void Saved()
    {
        var me = new Me(); var m = new AIWayMemory(); var other = new AIWayMemory(); var cor = Corridor(me, 0, 3, 0);
        int n = 0; var kept = new List<WayReason>();
        foreach (WayReason w in Enum.GetValues(typeof(WayReason)))
        {
            if (w == WayReason.None) continue;
            var ev = WayRing.Of(me, cor, 1, w == WayReason.SideNone); ev.EndWhy = WayRing.EndWhy(me, cor);
            if (w == WayReason.NoPath) { ev.From = (1, 2); ev.FromKnown = true; ev.FromRoom = 5; ev.InRange = true; }
            N(m, me, w == WayReason.DeadEnd ? WayPlace.Exit(new[] { (n * 10, 0, 2), (n * 10, 1, 3) }) : PlaceFor(w, n), w, "", ev);
            n++; if (AIWayMemory.Reloads(w)) kept.Add(w);
        }
        var gone = N(m, me, WayPlace.Tile(800, 800), WayReason.DeadEnd); m.Release(gone, "map", me.T, me.Unix);
        N(other, me, Gate(1, 1, 0), WayReason.DeadEnd);
        var json = System.Text.Json.JsonSerializer.Serialize(m.ToRows(), new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        var back = new AIWayMemory(); back.FromRows(System.Text.Json.JsonSerializer.Deserialize<WayMemoryRows>(json, new System.Text.Json.JsonSerializerOptions { IncludeFields = true }), 5f);
        var got = new List<WayReason>(); foreach (var r in back.Live) got.Add(r.Reason);
        var de = back.Find(Gate(0, 1, 3), me);
        var de0 = m.Find(Gate(0, 1, 3), me);
        bool same = de != null && de0 != null && de.Id == de0.Id && de.Place.Mouth.Length == 2 && de.Place.Mouth[1] == (de0.Place.Mouth[1]) && de.Ev.RingAt.Length == cor.Length && de.Ev.MapRing == de0.Ev.MapRing && de.Ev.EndWhy[AIMapWhy.Wall] == de0.Ev.EndWhy[AIMapWhy.Wall];
        var sn = back.Live.Count > 0 ? new List<WayFail>(back.Live).Find(r => r.Reason == WayReason.SideNone) : null;
        bool tomb = back.Tombs.Count == 1 && back.Tombs[0].ReleasedBy == "map";
        Check(got.Count == kept.Count && kept.TrueForAll(got.Contains) && !got.Contains(WayReason.DeadEndByThing) && back.NextId == m.NextId && same && tomb
              && sn != null && sn.Ev.RingState != null && sn.Ev.RingState.Length > 0 && back.Live.Count == kept.Count && other.ToRows().id.Length == 1,
            $"WM8 [R8][s-8] saved and read back: only the reasons let go by evidence ({string.Join(",", got)}), the tombstone, the next id, the mouth, the ring, the dead end's reasons, the ring states; two members' memories apart");
    }

    // Legacy saved rows with removed reason id 13 or removed place kind 4 skip cleanly after consuming all five parallel arrays so subsequent rows stay aligned.
    static void LegacyEnumDeserialization()
    {
        Check((int)WayReason.Stall == 14 && (int)WayReason.GroundMismatch == 22 && (int)WayReason.NoStand == 23 && (int)WayPlaceKind.Choice == 5,
            $"WM8b enum ids pinned: Stall={(int)WayReason.Stall}, GroundMismatch={(int)WayReason.GroundMismatch}, NoStand={(int)WayReason.NoStand}, Choice={(int)WayPlaceKind.Choice}");
        var rows = new WayMemoryRows
        {
            nextId = 10,
            id = new[] { 1, 2, 3 },
            kind = new[] { (int)WayPlaceKind.Tile, (int)WayPlaceKind.Tile, (int)WayPlaceKind.Tile },
            x = new[] { 5, 10, 30 },
            y = new[] { 6, 11, 31 },
            r = new[] { 0f, 0f, 0f },
            blind = new[] { false, false, false },
            key = new[] { "dig:5,6", "farm:10,11", "dig:30,31" },
            mouthN = new[] { 0, 0, 0 },
            mouth = new int[0],
            reason = new[] { 13, 22, 23 },
            sub = new[] { "", "seedA", "" },
            words = new[] { "legacy13", "ground22", "nostand23" },
            firstUnix = new[] { 100L, 200L, 300L },
            lastUnix = new[] { 101L, 201L, 301L },
            count = new[] { 1, 2, 3 },
            acts = new[] { 1, 1, 1 },
            ring = new[] { 0L, 0L, 999L },
            ringKnown = new[] { false, false, true },
            ringTiles = new[] { 1, 0, 1 },
            ringN = new[] { 1, 0, 2 },
            ringAt = new[] { 5, 6, 30, 31, 31, 31 },
            stateN = new[] { 2, 0, 0 },
            state = new[] { 1, 2 },
            seenAt = new[] { 2, -1, -1 },
            whyN = new[] { 0, 0, 0 },
            why = new int[0],
            fromX = new[] { 0, 0, 0 },
            fromY = new[] { 0, 0, 0 },
            fromKnown = new[] { false, false, false },
            fromRoom = new[] { 0, 0, 0 },
            fromRule = new[] { 0, 0, 0 },
            placeRoom = new[] { 0, 0, 0 },
            inRange = new[] { false, false, true },
            tool = new[] { -1, -1, 40 },
            layer = new[] { 0L, 0L, 0L },
            layerKnown = new[] { false, false, false },
            groundN = new[] { 1, 1, 0 },
            ground = new[] { 5, 6, 9, 10, 11, 4 },
            seed = new[] { -1, 77, -1 },
            tileState = new[] { 255, 255, 255 },
            blocks = new[] { "", "", "" },
            released = new[] { false, false, false },
            releasedUnix = new[] { 0L, 0L, 0L },
            releasedBy = new[] { "", "", "" },
        };
        var m = new AIWayMemory();
        m.FromRows(rows, 10f);
        var list = new List<WayFail>(m.Live);
        var g22 = list.Find(f => f.Id == 2);
        var n23 = list.Find(f => f.Id == 3);
        bool ok22 = g22 != null && g22.Reason == WayReason.GroundMismatch && g22.Sub == "seedA" && g22.Ev.Seed == 77
            && g22.Ev.Grounds != null && g22.Ev.Grounds.Length == 1 && g22.Ev.Grounds[0] == (10, 11, 4);
        bool ok23 = n23 != null && n23.Reason == WayReason.NoStand && n23.Place.X == 30 && n23.Ev.Tool == 40
            && n23.Ev.RingAt != null && n23.Ev.RingAt.Length == 2 && n23.Ev.RingAt[0] == (30, 31) && n23.Ev.RingAt[1] == (31, 31);
        Check(list.Count == 2 && ok22 && ok23,
            $"WM8b legacy 13/22/23 deserialization: count={list.Count}, ok22={ok22}, ok23={ok23}");

        // A removed kind=4 row inserted between two valid rows must advance mouth/ringAt/state/why/ground before skipping so the trailing row keeps its own evidence.
        var midRows = new WayMemoryRows
        {
            nextId = 20,
            id = new[] { 11, 12, 13 },
            kind = new[] { (int)WayPlaceKind.Exit, 4, (int)WayPlaceKind.Exit },
            x = new[] { 1, 20, 50 },
            y = new[] { 2, 21, 51 },
            r = new[] { 0f, 0f, 0f },
            blind = new[] { false, false, false },
            key = new[] { "exit:1,2", "legacy:20,21", "exit:50,51" },
            mouthN = new[] { 1, 2, 1 },
            mouth = new[] { 1, 2, 0,   20, 21, 1, 22, 23, 2,   50, 51, 3 },
            reason = new[] { (int)WayReason.DeadEnd, (int)WayReason.GroundMismatch, (int)WayReason.SideNone },
            sub = new[] { "", "legacyArea", "" },
            words = new[] { "first", "removedKind4", "third" },
            firstUnix = new[] { 10L, 20L, 30L },
            lastUnix = new[] { 11L, 21L, 31L },
            count = new[] { 1, 1, 1 },
            acts = new[] { 1, 1, 1 },
            ring = new[] { 111L, 222L, 333L },
            ringKnown = new[] { true, true, true },
            ringTiles = new[] { 1, 2, 8 },
            ringN = new[] { 1, 2, 1 },
            ringAt = new[] { 1, 2,   20, 21, 22, 23,   50, 51 },
            stateN = new[] { 1, 3, 2 },
            state = new[] { 1,   2, 0, 1,   2, 1 },
            seenAt = new[] { 1, 2, 2 },
            whyN = new[] { 2, 3, 2 },
            why = new[] { 10, 11,   20, 21, 22,   30, 31 },
            fromX = new[] { 0, 0, 0 },
            fromY = new[] { 0, 0, 0 },
            fromKnown = new[] { false, false, false },
            fromRoom = new[] { 0, 0, 0 },
            fromRule = new[] { 0, 0, 0 },
            placeRoom = new[] { 0, 0, 0 },
            inRange = new[] { false, false, false },
            tool = new[] { -1, -1, -1 },
            layer = new[] { 0L, 0L, 0L },
            layerKnown = new[] { false, false, false },
            groundN = new[] { 1, 2, 1 },
            ground = new[] { 1, 2, 7,   20, 21, 8, 22, 23, 9,   50, 51, 42 },
            seed = new[] { -1, 5, -1 },
            tileState = new[] { 255, 255, 255 },
            blocks = new[] { "", "", "" },
            released = new[] { false, false, false },
            releasedUnix = new[] { 0L, 0L, 0L },
            releasedBy = new[] { "", "", "" },
        };
        var m2 = new AIWayMemory();
        int loaded = m2.FromRows(midRows, 10f);
        var r11 = m2.ById(11);
        var r12 = m2.ById(12);
        var r13 = m2.ById(13);
        bool aligned13 = r13 != null
            && r13.Place.Mouth != null && r13.Place.Mouth.Length == 1 && r13.Place.Mouth[0] == (50, 51, 3)
            && r13.Ev.RingAt != null && r13.Ev.RingAt.Length == 1 && r13.Ev.RingAt[0] == (50, 51)
            && r13.Ev.RingState != null && r13.Ev.RingState.Length == 2 && r13.Ev.RingState[0] == 2 && r13.Ev.RingState[1] == 1
            && r13.Ev.EndWhy != null && r13.Ev.EndWhy.Length == 2 && r13.Ev.EndWhy[0] == 30 && r13.Ev.EndWhy[1] == 31
            && r13.Ev.Grounds != null && r13.Ev.Grounds.Length == 1 && r13.Ev.Grounds[0] == (50, 51, 42);
        Check(loaded == 2 && r11 != null && r12 == null && aligned13,
            $"WM8b legacy kind=4 skipped after parallel array advance: loaded={loaded}, r12Null={r12 == null}, aligned13={aligned13}");
    }

    // WM9
    static void SeedRows()
    {
        var me = new Me { B = (0, 0) };
        var walls = Corridor(me, 10, 15, 0);                     // walls on both sides
        var critter = Corridor(me, 10, 15, 10); me.Map[(13, 11)] = WayRing.Blocked; me.Why[(13, 11)] = AIMapWhy.Critter;   // a critter beside the middle
        var obj = Corridor(me, 10, 15, 20); me.Why[(15, 21)] = AIMapWhy.Object;
        var unknown = Corridor(me, 10, 15, 30); me.Why.Remove((12, 29));
        var loop = Corridor(me, 10, 15, 40);
        var cor = new Dictionary<(int, int, int), (int x, int y)[]> { [(10, 0, 0)] = walls, [(10, 10, 0)] = critter, [(10, 20, 0)] = obj, [(10, 30, 0)] = unknown, [(10, 40, 0)] = loop };
        var exits = new List<(string, ExitOutcome, string)> { ("g:10,0:E", ExitOutcome.DeadEnd, "막다른 길(통로 끝 또는 막힘)"), ("g:10,10:E", ExitOutcome.DeadEnd, ""), ("g:10,20:E", ExitOutcome.DeadEnd, ""), ("g:10,30:E", ExitOutcome.DeadEnd, ""),
            ("g:10,40:E", ExitOutcome.Loop, ""), ("g:10,50:E", ExitOutcome.DeadEnd, ""), ("g:10,60:E", ExitOutcome.Loop, ""), ("g:10,70:E", ExitOutcome.Passed, "") };
        var m = new AIWayMemory();
        var (n, thing, left0) = WayNotes.Seed(m, exits, (x, y, d) => cor.TryGetValue((x, y, d), out var c) ? c : null, me);
        WayReason R(int y) { var r = m.Find(Gate(10, y, 0), me); return r?.Reason ?? WayReason.None; }
        Check(n == 6 && thing == 3 && R(0) == WayReason.DeadEnd && R(10) == WayReason.DeadEndByThing && R(20) == WayReason.DeadEndByThing && R(30) == WayReason.DeadEnd && R(40) == WayReason.Loop
              && R(50) == WayReason.DeadEndByThing && R(60) == WayReason.None && R(70) == WayReason.None && m.Find(Gate(10, 0, 1), me) == null && m.Find(Gate(10, 0, 0), me).Words.StartsWith("막다른 길", StringComparison.Ordinal),
            $"WM9 [R5][N-1] the seed: walls on both sides, or a blocked cell with no reason kept (an old map) → DeadEnd; a critter, an object, or the corridor not found → DeadEndByThing; a loop → Loop, not found → none; the way out kept ({n}, {thing})");
        // a round past its analyses: the records not looked at are kept for the next round (not held by a thing), and put in then
        var m2 = new AIWayMemory(); bool capped = true;
        var (n1, _, left1) = WayNotes.Seed(m2, exits, (x, y, d) => y == 0 && capped ? WayNotes.NotLooked : cor.TryGetValue((x, y, d), out var c) ? c : null, me);
        bool first = m2.Find(Gate(10, 0, 0), me) == null && left1.Count == 1 && left1[0].key == "g:10,0:E" && n1 == 5;
        // a halt's own reading is unchanged: a reason not known beside the corridor holds it by a thing
        bool haltUnknown = WayNotes.OfHalt(MoveHalt.DeadEnd, WayRing.EndWhy(me, unknown)) == WayReason.DeadEndByThing;
        capped = false; var (n2, _, left2) = WayNotes.Seed(m2, left1, (x, y, d) => cor.TryGetValue((x, y, d), out var c) ? c : null, me);
        Check(left0.Count == 0 && first && haltUnknown && n2 == 1 && left2.Count == 0 && m2.Find(Gate(10, 0, 0), me)?.Reason == WayReason.DeadEnd,
            $"WM9 the seed in rounds: a record past the round's analyses is not noted (not as held by a thing) but kept, and judged the next round ({first} {n2})");
    }

    // WM10
    static void Entrance()
    {
        var bad = new List<string>();
        foreach (MoveHalt h in Enum.GetValues(typeof(MoveHalt)))
        {
            var w = WayNotes.OfHalt(h, new byte[10]);
            if ((h == MoveHalt.DeadEnd) != (w == WayReason.DeadEnd) || (h == MoveHalt.Loop) != (w == WayReason.Loop) || h != MoveHalt.DeadEnd && h != MoveHalt.Loop && w != WayReason.None) bad.Add(h + "→" + w);
        }
        var thing = new byte[10]; thing[AIMapWhy.Critter] = 1;
        WalkEnd F(WalkStop stop = WalkStop.None, SkillEnd end = SkillEnd.None) => new WalkEnd { Status = WalkEndStatus.Failed, Stop = stop, End = end, FailKey = "길 없음" };
        bool ends = WayNotes.OfEnd(F(), true, false, false) == WayReason.Failed
            && WayNotes.OfEnd(F(), false, false, false) == WayReason.None && WayNotes.OfEnd(F(), true, true, false) == WayReason.None && WayNotes.OfEnd(F(), true, false, true) == WayReason.None
            && WayNotes.OfEnd(F(end: SkillEnd.Down), true, false, false) == WayReason.None
            && WayNotes.OfEnd(new WalkEnd { Status = WalkEndStatus.Done }, true, false, false) == WayReason.None && WayNotes.OfEnd(new WalkEnd { Status = WalkEndStatus.Cancelled }, true, false, false) == WayReason.None;
        // an act failed (a key, not a walk skill's own failure; a walk the blast filter held): ActFailed — not wait, a short action, a fall
        WalkEnd K(string key, SkillEnd end = SkillEnd.None) => new WalkEnd { Status = WalkEndStatus.Failed, ChoiceKey = key, RunKey = key, End = end, FailKey = "실패" };
        bool acts = WayNotes.OfEnd(K("mine:5,5"), false, false, false) == WayReason.ActFailed && WayNotes.OfEnd(K("dig:5,5"), true, false, true) == WayReason.ActFailed
            && WayNotes.OfEnd(K("wait"), false, false, false) == WayReason.None && WayNotes.OfEnd(K("wait:host:10"), false, false, false) == WayReason.None
            && WayNotes.IsWaitKey("wait") && WayNotes.IsWaitKey("wait:host:10") && !WayNotes.IsWaitKey("waiter")
            && AIWayMemory.ChoiceKindOf("wait", "wait:host:10") == WayChoiceKind.Skip && AIWayMemory.ChoiceKindOf("other", "wait:host:10") == WayChoiceKind.Skip
            && WayNotes.OfEnd(K("step:left:2"), false, true, false) == WayReason.None
            && WayNotes.OfEnd(K("mine:5,5", SkillEnd.Down), false, false, false) == WayReason.None;
        var p1 = WayNotes.PlaceOfEnd(new WalkEnd { ChoiceKey = "exit:4,5", RunKey = "travel:area:1:4,5" }); var p2 = WayNotes.PlaceOfEnd(new WalkEnd { ChoiceKey = "dig:7,8", RunKey = "dig:7,8" });
        var p3 = WayNotes.PlaceOfEnd(new WalkEnd { ChoiceKey = "goto:x", RunKey = "goto:x", Place = new WalkPlace { Kind = WalkPlaceKind.Tile, X = 1, Y = 2 } });
        var p4 = WayNotes.PlaceOfEnd(new WalkEnd { ChoiceKey = "inventory:errand_store:2,-12:7:0:18:5", RunKey = "inventory:errand_store:2,-12:7:0:18:5" });
        var p5 = WayNotes.PlaceOfEnd(new WalkEnd { ChoiceKey = "dig:7,8", RunKey = "dig:7,8" }, act: true);
        var p6 = WayNotes.PlaceOfEnd(new WalkEnd { ChoiceKey = "inventory:errand_store:2,-12:7:0:18:5", RunKey = "inventory:errand_store:2,-12:7:0:18:5" }, act: true);
        Check(bad.Count == 0 && WayNotes.OfHalt(MoveHalt.DeadEnd, thing) == WayReason.DeadEndByThing && WayNotes.OfHalt(MoveHalt.DeadEnd, null) == WayReason.DeadEndByThing && ends && acts
              && p1.Kind == WayPlaceKind.Exit && p1.Mouth[0] == (4, 5, -1) && p2.Kind == WayPlaceKind.Tile && p2.X == 7 && p2.Y == 8
              && p3.Kind == WayPlaceKind.Choice && p3.Key == "goto:x" && p3.HasCell && p3.X == 1 && p3.Y == 2
              && p4.Kind == WayPlaceKind.Tile && p4.X == 2 && p4.Y == -12
              && p5.Kind == WayPlaceKind.Choice && p5.Key == "dig:7,8" && p5.X == 7 && p6.Kind == WayPlaceKind.Choice && p6.Key == "inventory:errand_store:2,-12:7" && p6.X == 2 && p6.Y == -12,
            $"WM10 [M-8][M-9] the entrance: a halt only a dead end (ground / a thing) or a loop; an end a failed walk skill's own failure (base walls closed: BaseClosed) or any other failed act of a key (ActFailed: {acts}), not wait, a short action / look / bag, a fall or the rules' own destination walk; the place of an end: an exit, a key's cell, a chest errand's chest, else the key's Choice place ({p3.Text}); an act always its Choice place ({p5.Text} {p6.Text}): {string.Join(" ", bad)}");
    }

    // WM10c: an end's place — its key's cell before the tile it carries; a take's chest is the tile it carries, (0,0) too (an offer with
    // no tile carries none); a key with no cell its Choice place, with the tile it carried when one. A failure at a key's cell is not a
    // fact of (0,0)
    static void EndPlace()
    {
        var me = new Me(); var m = new AIWayMemory();
        WalkEnd F(string key, int px, int py) => new WalkEnd { Status = WalkEndStatus.Failed, RunKey = key, ChoiceKey = key, Place = new WalkPlace { Kind = WalkPlaceKind.Tile, X = px, Y = py } };
        var dig = WayNotes.PlaceOfEnd(F("dig:-122,46", 0, 0)); var none = WayNotes.PlaceOfEnd(new WalkEnd { Status = WalkEndStatus.Failed, RunKey = "mine:Ore", ChoiceKey = "mine:Ore" });
        var tile = WayNotes.PlaceOfEnd(F("mine:Ore", 5, 6)); var zero = WayNotes.PlaceOfEnd(F("take:12:CopperBar", 0, 0));
        var nokey = WayNotes.PlaceOfEnd(new WalkEnd { Status = WalkEndStatus.Failed, Place = new WalkPlace { Kind = WalkPlaceKind.Tile, X = 5, Y = 6 } });
        m.Note(dig, WayReason.Failed, "k", new WayEvidence(), 1, "실패", 0f, me.Unix);
        Check(dig.Kind == WayPlaceKind.Tile && dig.X == -122 && dig.Y == 46 && none.Kind == WayPlaceKind.Choice && !none.HasCell && tile.Kind == WayPlaceKind.Choice && tile.HasCell && tile.X == 5
              && zero.Kind == WayPlaceKind.Tile && zero.X == 0 && zero.Y == 0 && !nokey.Some
              && m.Facts(WayPlace.Tile(0, 0), me).Count == 0 && m.Facts(WayPlace.Tile(-122, 46), me).Count == 1,
            $"WM10c an end's place: a dig key's cell over the tile it carried; a key with no cell its Choice place ({none.Text}, {tile.Text}); no key — not noted; a take's tile (0,0) carried is its place ({zero.Kind} {zero.X},{zero.Y}); nothing of the dig at (0,0)");
        var cut = new WayFail { Words = "실패: 목표 쪽은 아직 본 것이며 ", Reason = WayReason.Failed, Count = 1, ReleasedBy = "time", LastUnix = me.Unix };
        string line = WayNotes.FactLine(new List<WayFail> { cut }, me.Unix + 60);
        Check(line == "1분 전 실패: 목표 쪽은 아직 본 것이며, 그 뒤 시간이 지남" && WayNotes.LeftOut("k", cut, 5f) == "대상: 실패: 목표 쪽은 아직 본 것이며 — 그 대상을 해내면 바로, 아니면 5초 뒤 다시 고름",
            $"WM10c words cut short leave no space before the next part: '{line}'");
    }

    // WM10b: a dead end halt whose way out is not known takes it from the corridor cell beside the gate; with no corridor it is
    // time-capped (one record for every way out must not hold the way back out for good)
    static void HaltWayOut()
    {
        var me = new Me(); var cor = Corridor(me, 11, 16, 0); var m = new AIWayMemory();
        var e = new WalkEnd { Halt = MoveHalt.DeadEnd, Status = WalkEndStatus.Halted, Place = new WalkPlace { Kind = WalkPlaceKind.Exit, X = 10, Y = 0, Dir = -1 }, Corridor = cor };
        var r = WayNotes.NoteHalt(m, e, me, 1);
        var m2 = new AIWayMemory(); var e2 = new WalkEnd { Halt = MoveHalt.Loop, Status = WalkEndStatus.Halted, Place = new WalkPlace { Kind = WalkPlaceKind.Exit, X = 10, Y = 0, Dir = -1 } };
        var r2 = WayNotes.NoteHalt(m2, e2, me, 1);
        Check(r.Reason == WayReason.DeadEnd && r.Place.Mouth[0].dir == 0 && e.WayId == r.Id && !A(m, me, Gate(10, 0, 1)).Skip && A(m, me, Gate(10, 0, 0)).Skip && r2.Reason == WayReason.DeadEndByThing && r2.Sub == "loop",
            $"WM10b a dead end's way out not known: from the corridor beside the gate (east, {r.Place.Mouth[0].dir}) — the way back free; a loop with neither: time-capped ({r2.Reason}, sub='{r2.Sub}')");

        // A loop halt with a known exit direction but an empty corridor must downgrade to time-capped DeadEndByThing with sub="loop",
        // never save permanently, omit the creature/object blocker tail, and stay separate from a regular object-blocked record at the same gate.
        var m3 = new AIWayMemory();
        var eLoopEmpty = new WalkEnd { Halt = MoveHalt.Loop, Status = WalkEndStatus.Halted, Place = new WalkPlace { Kind = WalkPlaceKind.Exit, X = 10, Y = 0, Dir = 0 }, Corridor = null };
        var rLoop = WayNotes.NoteHalt(m3, eLoopEmpty, me, 1);
        var eObj = new WalkEnd { Halt = MoveHalt.DeadEnd, Status = WalkEndStatus.Halted, Place = new WalkPlace { Kind = WalkPlaceKind.Exit, X = 10, Y = 0, Dir = 0 }, Corridor = null };
        var rObj = WayNotes.NoteHalt(m3, eObj, me, 1);
        string loopLine = WayNotes.LeftOut("exit:10,0", rLoop, 120f);
        string objLine = WayNotes.LeftOut("exit:10,0", rObj, 120f);
        bool loopGuard = rLoop.Reason == WayReason.DeadEndByThing && rLoop.Sub == "loop"
            && m3.ToRows().id.Length == 0
            && !loopLine.Contains("막은 생물·물체가 비킬 수 있음") && loopLine.Contains("120초 뒤 다시 고름")
            && rObj.Reason == WayReason.DeadEndByThing && rObj.Sub == ""
            && objLine.Contains("막은 생물·물체가 비킬 수 있음")
            && m3.Live.Count == 2 && rLoop.Id != rObj.Id;
        Check(loopGuard,
            $"WM10b empty-corridor loop fallback & wording: loop='{loopLine}', obj='{objLine}', live={m3.Live.Count}, saved={m3.ToRows().id.Length}");
    }

    // WM11
    static void KindForKind()
    {
        var me = new Me(); var m = new AIWayMemory();
        N(m, me, WayPlace.Ground(10, 10, 8f), WayReason.HeadLost); N(m, me, WayPlace.Tile(20, 20, 6f, true), WayReason.BlindDigFail); N(m, me, Gate(30, 30, 0), WayReason.DeadEnd);
        Check(!A(m, me, Gate(12, 10, 0)).Skip && !A(m, me, Gate(22, 20, 0)).Skip && !A(m, me, WayPlace.Tile(20, 20)).Skip && A(m, me, WayPlace.Tile(23, 24, 0f, true)).Skip && !A(m, me, WayPlace.Tile(30, 30)).Skip && A(m, me, WayPlace.Ground(14, 14, 0f)).Skip,
            "WM11 [B1][R14] kind for kind: ground given up does not leave out an exit 2 tiles off; a blind dig's failure leaves out a blind dig within 6, not an exit there or a dig not blind; a dead end exit does not leave out the dig at its gate");
    }

    // WM12
    static void ZeroStep()
    {
        var me = new Me(); var m = new AIWayMemory();
        var r = N(m, me, Gate(5, 5, 2), WayReason.ZeroStep, ev: new WayEvidence { From = (4, 5), FromKnown = true });
        m.BodyAt((4, 5), 1f, me.Unix); bool held = A(m, me, Gate(5, 5, 2)).Skip && !A(m, me, Gate(5, 5, 0)).Skip;
        m.BodyAt((4, 6), 2f, me.Unix); bool gone = !A(m, me, Gate(5, 5, 2)).Skip && r.ReleasedBy == "body";
        m.BodyAt((4, 5), 3f, me.Unix); bool stays = !A(m, me, Gate(5, 5, 2)).Skip;
        var r2 = N(m, me, Gate(5, 5, 2), WayReason.ZeroStep, ev: new WayEvidence { From = (4, 5), FromKnown = true });
        int let = m.Release(Gate(5, 5, 2), x => x.Reason == WayReason.ZeroStep, "other", 4f, me.Unix);
        var r3 = N(m, me, Gate(5, 5, 2), WayReason.ZeroStep, ev: new WayEvidence { From = (4, 5), FromKnown = true }); me.T = 120.1f;
        Check(held && gone && stays && let == 1 && !r2.Live && !A(m, me, Gate(5, 5, 2)).Skip && r3.ReleasedBy == "time",
            "WM12 [S-4] a zero-step record: held for the way out while the body stands there; another cell once → let go (back on the cell it stays let go); another result → let go; 120 s");
    }

    // WM13: the game side reads the evidence from the member's saved map only (water over ground read in view is not saved: a tile
    // must read the same after the memory is read back)
    static void Wiring()
    {
        string mem = NoProgressTests.Src("AIWayLayer.Memory.cs"), tr = NoProgressTests.Src("AITravel.cs");
        string saved = System.Array.Find(tr.Split('\n'), l => l.Contains("internal static byte MapStateSaved(int2 p)")) ?? "";
        Check(mem.Contains("public byte MapCell(int x, int y) => AITravel.MapStateSaved(new int2(x, y));") && !mem.Contains("AITravel.MapState(") && saved != "" && !saved.Contains("OverGround"),
            "WM13 the memory's map cells are the saved map's (AITravel.MapStateSaved, no water over ground): the same value after a reload");
    }

    // Multiple live records at one tile: Ask keeps the strongest verdict (Skip over UseWithFact) and PlanNoneFact prefers the longer block.
    static void MultiStrongestVerdict()
    {
        var me = new Me { B = (0, 0), T = 0f }; var m = new AIWayMemory();
        m.NotePlanNone(me, 5, 5, "길 없음", "dig:5,5", null, true, 1);
        me.T = 10f;
        N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, "once");
        var v = A(m, me, WayPlace.Tile(5, 5), WayChooser.Code, new WayAskFor { MinFails = 2 });
        var m2 = new AIWayMemory(); me.T = 0f;
        m2.NoteTripStop(me, (8, 8), (3, 3), (4, 4), 5, "멈춤", "dig:8,8");
        me.T = 10f;
        m2.NotePlanNone(me, 8, 8, "길 없음", "dig:8,8", null, true, 1);
        var fact = m2.PlanNoneFact(me, 8, 8, true);
        Check(v.Skip && v.Rec != null && v.Rec.Reason == WayReason.PlanNone && fact != null && fact.Reason == WayReason.TripStop,
            $"WM17 Ask strongest verdict: {v.Kind}/{v.Rec?.Reason}, PlanNoneFact={fact?.Reason}");
    }

    // Evidence-based infinite-cap records take priority over finite time-capped records, including during SideNone's 120s floor window.
    static void MultiInfiniteCapPriority()
    {
        var me = new Me { T = 0f }; var m = new AIWayMemory();
        N(m, me, Gate(10, 0, 0), WayReason.DeadEnd);
        me.T = 10f;
        N(m, me, Gate(10, 0, 0), WayReason.NavFailed);
        var vDead = A(m, me, Gate(10, 0, 0));

        var m2 = new AIWayMemory(); me.T = 0f;
        N(m2, me, Gate(20, 0, 0), WayReason.SideNone);
        me.T = 100f;
        N(m2, me, Gate(20, 0, 0), WayReason.NavFailed);
        var vSide = A(m2, me, Gate(20, 0, 0));
        Check(vDead.Skip && vDead.Rec?.Reason == WayReason.DeadEnd && float.IsPositiveInfinity(vDead.ReleaseIn)
              && vSide.Skip && vSide.Rec?.Reason == WayReason.SideNone && float.IsPositiveInfinity(m2.Cap(vSide.Rec)),
            $"WM18 infinite-cap priority: deadEnd={vDead.Rec?.Reason}/{vDead.ReleaseIn}, sideNoneFloor={vSide.Rec?.Reason}/cap={m2.Cap(vSide.Rec)}/left={vSide.ReleaseIn}");
    }

    // Expired records are tombstoned and skipped during aggregation; equal-strength ties prefer newer At and larger Id.
    static void MultiExpiredAndTieBreak()
    {
        var me = new Me { B = (0, 0), T = 0f }; var m = new AIWayMemory();
        var plan = m.NotePlanNone(me, 5, 5, "길 없음", "dig:5,5", null, true, 1);
        me.T = 170f;
        var once = N(m, me, WayPlace.Tile(5, 5), WayReason.Failed, "once");
        me.T = 181f;
        var v = A(m, me, WayPlace.Tile(5, 5), WayChooser.Code, new WayAskFor { MinFails = 2 });

        var m2 = new AIWayMemory(); me.T = 0f;
        N(m2, me, Gate(10, 0, 0), WayReason.DeadEnd);
        me.T = 5f;
        var loop = N(m2, me, Gate(10, 0, 0), WayReason.Loop);
        var vAt = A(m2, me, Gate(10, 0, 0));
        var loop2 = N(m2, me, Gate(10, 0, 0), WayReason.Loop, "second");
        var vId = A(m2, me, Gate(10, 0, 0));

        Check(!plan.Live && plan.ReleasedBy == "time" && v.Kind == WayVerdictKind.UseWithFact && v.Rec == once
              && vAt.Rec == loop && vId.Rec == loop2,
            $"WM19 expired skipped & tie-break: plan={plan.ReleasedBy}, live={v.Kind}/{v.Rec?.Reason}, tieAt={vAt.Rec?.Reason}, tieId={vId.Rec?.Sub}");
    }

    sealed class PeerNowProbe : IWayNow, IWayBodyKnown
    {
        public float T;
        public long U = 1000000;
        public (int x, int y) B;
        public int R;
        public int Radius = 40;
        public int ToolV = -1;
        public bool BodyKnownFlag;
        public int MapCellReads;
        public int GroundAtReads;
        public readonly Dictionary<(int, int), byte> Map = new Dictionary<(int, int), byte>();
        public readonly Dictionary<(int, int), byte> Why = new Dictionary<(int, int), byte>();
        public readonly Dictionary<(int, int), int> Grounds = new Dictionary<(int, int), int>();
        public bool BodyKnown => BodyKnownFlag;
        public float Now => T;
        public long Unix => U + (long)T;
        public (int x, int y) Body => B;
        public int Room => R;
        public bool InRange(int x, int y) => Math.Max(Math.Abs(x - B.x), Math.Abs(y - B.y)) <= Radius;
        public byte MapCell(int x, int y) { MapCellReads++; return Map.TryGetValue((x, y), out var s) ? s : WayRing.Unseen; }
        public byte MapWhy(int x, int y) => Why.TryGetValue((x, y), out var s) ? s : AIMapWhy.Unknown;
        public int Tool => ToolV;
        public long Layer(int x, int y) => 0;
        public int GroundAt(int x, int y) { GroundAtReads++; return Grounds.TryGetValue((x, y), out var g) ? g : -1; }
        public byte TileState(int x, int y) => 255;
    }

    static void PeerBaseLiveCapture()
    {
        int BaseIdx(int x, int y)
        {
            if (x >= -20 && x <= 20 && y >= -20 && y <= 20) return 0;
            if (x >= 80 && x <= 120 && y >= -20 && y <= 20) return 1;
            return -1;
        }

        // 1) Base prefilter & multi-base baseIdx across NoPath, GroundMismatch, NoStand
        var me = new Me { ToolV = 3 };
        var m = new AIWayMemory();
        var npBase0 = N(m, me, WayPlace.Tile(10, -2), WayReason.NoPath,
            ev: WayRing.Of(me, new[] { (10, -2) }, m.P.DestRing, false));
        var npBase1 = N(m, me, WayPlace.Tile(95, 4), WayReason.NoPath,
            ev: WayRing.Of(me, new[] { (95, 4) }, m.P.DestRing, false));
        N(m, me, WayPlace.Tile(200, 200), WayReason.NoPath,
            ev: WayRing.Of(me, new[] { (200, 200) }, m.P.DestRing, false));

        m.NoteFarmGroundMismatch(me, 15, -6, "HeartBerrySeed#v0", 10, 7, "CrystalGround", "Dirt");
        m.NoteFarmGroundMismatch(me, 102, 1, "GlowTulipSeed", 11, 9, "StoneGround", "Dirt");
        var gmOut = m.NoteFarmGroundMismatch(me, 250, 250, "HeartBerrySeed", 10, 7, "CrystalGround", "Dirt");
        var gmRel = m.NoteFarmGroundMismatch(me, 16, -6, "HeartBerrySeed", 10, 7, "CrystalGround", "Dirt");
        m.Release(gmRel, "ground", 1f, me.Unix + 1);

        var nsEv0 = WayRing.Of(me, new[] { (14, -5) }, 1, false);
        m.NoteFarmTile(me, 14, -5, WayReason.NoStand, "plant", 255, "옆에 설 칸 없음", "막힘", nsEv0);
        var nsEv1 = WayRing.Of(me, new[] { (105, -2) }, 1, false);
        m.NoteFarmTile(me, 105, -2, WayReason.NoStand, "water", 255, "옆에 설 칸 없음", "막힘", nsEv1);
        var nsEvOut = WayRing.Of(me, new[] { (260, 260) }, 1, false);
        m.NoteFarmTile(me, 260, 260, WayReason.NoStand, "hoe", 255, "옆에 설 칸 없음", "막힘", nsEvOut);

        var probe = new PeerNowProbe { ToolV = 3, BodyKnownFlag = false, T = 5f };
        probe.Grounds[(15, -6)] = 99;
        var (live, errors) = AIWayMemory.CaptureBaseLive(m, probe, BaseIdx, s => { int k = s.IndexOf('#'); return k >= 0 ? s.Substring(0, k) : s; });
        Check(errors == null
            && live.NoPath.Count == 2 && live.NoPath.Contains((npBase0.Id, 10, -2)) && live.NoPath.Contains((npBase1.Id, 95, 4))
            && live.FarmGm.Count == 2 && live.FarmGm.Contains((15, -6, "HeartBerrySeed", 0, 7)) && live.FarmGm.Contains((102, 1, "GlowTulipSeed", 1, 9))
            && live.FarmNs.Count == 2 && live.FarmNs.Contains((14, -5, 0)) && live.FarmNs.Contains((105, -2, 1))
            && probe.MapCellReads > 0 && probe.GroundAtReads == 0 && gmOut.Live,
            $"WM20 CaptureBaseLive extracts in-base NoPath/FarmGm/FarmNs with baseIdx, normalizes seed, skips released/outside and GroundMismatch PeekAsk at T>=CheckSeconds (np={live.NoPath.Count}, gm={live.FarmGm.Count}, ns={live.FarmNs.Count}, mapReads={probe.MapCellReads}, groundReads={probe.GroundAtReads})");

        // Outside-only memory must read 0 MapCells at T >= CheckSeconds (prefilter runs before PeekAsk),
        // contrasted with an in-base positive control at the same T = 5f reading MapCells > 0.
        var mOut = new AIWayMemory();
        N(mOut, me, WayPlace.Tile(300, 300), WayReason.NoPath,
            ev: WayRing.Of(me, new[] { (300, 300) }, mOut.P.DestRing, false));
        mOut.NoteFarmTile(me, 301, 301, WayReason.NoStand, "plant", 255, "옆에 설 칸 없음", "막힘",
            WayRing.Of(me, new[] { (301, 301) }, 1, false));
        mOut.NoteFarmGroundMismatch(me, 302, 302, "HeartBerrySeed", 10, 7, "CrystalGround", "Dirt");
        var outProbe = new PeerNowProbe { ToolV = 3, BodyKnownFlag = false, T = 5f };
        outProbe.Grounds[(302, 302)] = 99;
        var (outLive, outErr) = AIWayMemory.CaptureBaseLive(mOut, outProbe, BaseIdx);
        var inProbe = new PeerNowProbe { ToolV = 3, BodyKnownFlag = false, T = 5f };
        var (inLive, inErr) = AIWayMemory.CaptureBaseLive(m, inProbe, BaseIdx);
        Check(outErr == null && outLive.Empty && outProbe.MapCellReads == 0 && outProbe.GroundAtReads == 0
            && inErr == null && !inLive.Empty && inProbe.MapCellReads > 0 && inProbe.GroundAtReads == 0,
            $"WM20b CaptureBaseLive prefilters outside tiles with 0 MapCell reads at T=5f vs in-base positive control (outReads={outProbe.MapCellReads}, inReads={inProbe.MapCellReads})");

        // 2) bodyKnown=false movement stability, MapRing/ToolRose/Release reactions, and strict memory immutability
        var mMove = new AIWayMemory();
        var evMove = WayRing.Of(me, new[] { (12, -3) }, mMove.P.DestRing, false);
        evMove.FromKnown = true; evMove.From = (0, 0); evMove.FromRoom = 1; evMove.InRange = true; evMove.Tool = 3;
        var rMove = N(mMove, me, WayPlace.Tile(12, -3), WayReason.NoPath, ev: evMove);
        int ver0 = mMove.Ver, high0 = mMove.ToolHigh; bool dirty0 = mMove.Dirty;
        var moveProbe = new PeerNowProbe { ToolV = 3, BodyKnownFlag = false, B = (30, 0), R = 2 };
        var (lMoved, _) = AIWayMemory.CaptureBaseLive(mMove, moveProbe, BaseIdx);
        moveProbe.Map[(12, -3)] = WayRing.Walk; moveProbe.T = 5f;
        var (lMapChanged, _) = AIWayMemory.CaptureBaseLive(mMove, moveProbe, BaseIdx);
        moveProbe.Map.Clear(); moveProbe.ToolV = 4;
        var (lToolRose, _) = AIWayMemory.CaptureBaseLive(mMove, moveProbe, BaseIdx);
        bool unchanged = rMove.Live && rMove.CheckedAt == 0f && mMove.Ver == ver0 && mMove.ToolHigh == high0
            && mMove.Dirty == dirty0 && mMove.Asks == 0 && mMove.Checks == 0;
        moveProbe.ToolV = 3;
        mMove.Release(rMove, "arrived", 6f, me.Unix + 6);
        var (lReleased, _) = AIWayMemory.CaptureBaseLive(mMove, moveProbe, BaseIdx);
        Check(lMoved.NoPath.Count == 1 && lMapChanged.NoPath.Count == 0 && lToolRose.NoPath.Count == 0
            && lReleased.NoPath.Count == 0 && unchanged,
            "WM20c CaptureBaseLive stays stable across rooms when bodyKnown=false, clears on MapRing/ToolRose/Release, and never mutates memory");

        // 3) NoStand MapRing change release
        var nsProbe = new PeerNowProbe { ToolV = 3, BodyKnownFlag = false, T = 5f };
        var (nsBefore, _) = AIWayMemory.CaptureBaseLive(m, nsProbe, BaseIdx);
        nsProbe.Map[(15, -5)] = WayRing.Walk;
        var (nsAfter, _) = AIWayMemory.CaptureBaseLive(m, nsProbe, BaseIdx);
        Check(nsBefore.FarmNs.Contains((14, -5, 0)) && !nsAfter.FarmNs.Contains((14, -5, 0)) && nsAfter.FarmNs.Contains((105, -2, 1)),
            "WM20d CaptureBaseLive drops NoStand when adjacent ring cell becomes walkable");
    }
}
