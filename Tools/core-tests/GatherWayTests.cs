// GWM — the gather script on the member's failure memory (Core/AIGatherScript.cs WayAsk, Core/AIGatherHead.cs ground given up)
// and the memory's target reads (Core/AIWayMemory.Targets.cs): an exit's dead end per way out (GWM1), the script's own walk
// failures kept by it (GWM2), ground given up outliving the state (GWM3), a way not found (GWM4), the words said upward (GWM5;
// GWM10 the goal targets the build left out for the memory),
// rows without a place not asked (GWM6), the tombstones of the saved reasons kept (GWM7), the game side's delegation (GWM-wire).
// GWM-P: what a plan says of its way (AIWayMemory.PlanSays: a whole way, a first leg, no way — a pocket's first leg with no edge leg is
// no way) and what it notes (Planned), wired in the five places the code plans a way to a target.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class GatherWayTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "GWM " + what);
    static readonly GatherScriptParams P = new GatherScriptParams();

    // what the asker knows, the body read or not
    internal sealed class Here : IWayNow, IWayBodyKnown
    {
        public readonly WayMemoryTests.Me M = new WayMemoryTests.Me(); public bool Known = true;
        public bool BodyKnown => Known;
        public float Now => M.Now; public long Unix => M.Unix; public (int x, int y) Body => M.Body; public int Room => M.Room;
        public bool InRange(int x, int y) => M.InRange(x, y); public byte MapCell(int x, int y) => M.MapCell(x, y); public byte MapWhy(int x, int y) => M.MapWhy(x, y);
        public int Tool => M.Tool;
        public long Layer(int x, int y) => M.Layer(x, y); public int GroundAt(int x, int y) => M.GroundAt(x, y); public byte TileState(int x, int y) => M.TileState(x, y);
    }

    static GatherRow Exit(int x, int y, int dir, int path = 5, bool isNew = true, string kind = "explore")
    {
        string key = $"travel:area:1:{x},{y}";
        return new GatherRow { Kind = kind, Key = key, ExKey = GatherScriptState.ExKeyOf(kind, key, "", x, y), X = x, Y = y, Dist = 3f, Path = path, GateSteps = 3,
            ExitMark = isNew ? AIExploreJudge.ExitNew : AIExploreJudge.ExitKnown, Mouth = dir >= -1 ? new[] { (x, y, dir) } : null };
    }
    static GatherRow Dig(int x, int y, float dist = 6f, bool remembered = true, bool hasPos = true)
        => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = remembered, Remembered = remembered, Dist = dist, X = x, Y = y, HasPos = hasPos };
    static GatherRow Wait() => new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };
    static GatherFacts F(float now, AIWayMemory way, IWayNow me, float x = 0f, float y = 0f, Func<int, int, int> roomAt = null)
        => new GatherFacts { Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = way, WayNow = me, RoomAt = roomAt };
    static string Pk(List<GatherRow> rows, GatherPick p) => p.Index < 0 ? "none" : rows[p.Index].Key;

    public static void Run()
    {
        DeadEndWay(); OwnFailures(); GroundOutlives(); PlanNone(); Said(); LeftTargets(); LeftTargetInTable(); LeftTargetsWire(); NoPlace(); Tombs(); Wire();
        RecheckPicks(); RecheckResults(); RecheckWire();
        PlanSaysTable(); PlanSaysMemory(); PlanSaysWire();
    }

    // GWM8: the recheck's choosing — live PlanNone records within the window whose map revision or best tool moved on, the longest
    // not rechecked first (equal: the nearest), maxRecords; a round every RecheckSeconds; the body not known: none
    static void RecheckPicks()
    {
        var me = new Here(); me.M.B = (0, 0); var m = new AIWayMemory();
        var a = m.NotePlanNone(me, 10, 0, "x", "dig:10,0", null, true, 1); var b = m.NotePlanNone(me, 20, 0, "x", "dig:20,0", null, true, 1); var c = m.NotePlanNone(me, 30, 0, "x", "dig:30,0", null, true, 1);
        m.NotePlanNone(me, 60, 0, "x", "dig:60,0", null, true, 1); m.NotePlanNone(me, 0, 90, "x", "dig:0,90", null, true, 1);
        m.Note(WayPlace.Tile(5, 5), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActOther, "실패", 0f, me.Unix);
        int same = m.RecheckPick(me, 1, 10).Count;
        var moved = m.RecheckPick(me, 2, 10);
        bool inWin = moved.Count == 3 && moved[0] == a && moved[1] == b && moved[2] == c;
        m.RecheckMark(a, me, 2, 1f); var after = m.RecheckPick(me, 3, 2);   // a marked at rev 2, the map moved on to 3: a was rechecked last
        bool order = after.Count == 2 && after[0] == b && after[1] == c;
        var marked = m.RecheckPick(me, 2, 10); bool markHolds = marked.Count == 2 && !marked.Contains(a);
        bool round = m.RecheckRound(10f) && !m.RecheckRound(12f) && m.RecheckRound(15.1f);
        me.M.ToolV = 50; var tool = m.RecheckPick(me, 1, 10); bool toolAll = tool.Count == 3;
        me.Known = false; bool unknown = m.RecheckPick(me, 9, 10).Count == 0;
        Check(same == 0 && inWin && order && markHolds && round && toolAll && unknown,
            $"GWM8 recheck picks: the same map and tool none ({same}); the map moved on: the three in the window, not the far ones nor a walk failure, the nearest first ({inWin}); the one rechecked last goes last, maxRecords ({order}); a marked one holds while nothing moved since ({markHolds}); a round every 5 s ({round}); a better tool: all in the window ({toolAll}); the body not known: none ({unknown})");
    }

    // GWM9: only a way found lets go — no way or a first leg leaves the record and its clock (the time cap from the failure noted)
    static void RecheckResults()
    {
        var me = new Here(); me.M.B = (0, 0); var m = new AIWayMemory();
        var r = m.NotePlanNone(me, 10, 0, "x", "dig:10,0", null, true, 1);
        me.M.T = 50f; m.RecheckMark(r, me, 2, 50f); bool none = !m.RecheckResult(r, false, me) && r.Live && r.At == 0f;
        me.M.T = 100f; bool held = m.PlanNoneOut(me, 10, 0, false, out _);
        bool found = m.RecheckResult(r, true, me) && !r.Live && r.ReleasedBy == "recheck" && !m.PlanNoneOut(me, 10, 0, false, out _);
        var r2 = m.NotePlanNone(me, 20, 0, "x", "dig:20,0", null, true, 1); m.RecheckResult(r2, false, me); me.M.T = 100f + 181f; bool cap = !m.PlanNoneOut(me, 20, 0, false, out _) && r2.ReleasedBy == "time";
        Check(none && held && found && cap, $"GWM9 recheck result: no way — the record and its clock as they were ({none} {held}); a way — let go by recheck ({found}); the time cap from the failure noted ({cap})");
    }

    // GWM-wire′: the build step only plans and counts (the choosing is the Core's) — verified via Roslyn AST
    static void RecheckWire()
    {
        var w = RoslynRules.Parse("AIBrain.WayRecheck.cs");
        var c = RoslynRules.Parse("AIBrain.Candidates.cs");
        bool trimOnly = !RoslynRules.HasIdentifier(w, "Trimmed")
            && !RoslynRules.HasIdentifier(w, "AIInventoryMenu")
            && !RoslynRules.HasIdentifier(w, "AILife");

        var pickLoop = w.DescendantNodes().OfType<ForEachStatementSyntax>()
            .FirstOrDefault(fe => RoslynRules.HasCall(fe.Expression, "mem.RecheckPick"));
        var cellLoop = w.DescendantNodes().OfType<ForEachStatementSyntax>()
            .FirstOrDefault(fe => fe.Identifier.ValueText == "cell");
        bool capInPickLoop = pickLoop != null && pickLoop.Statement.DescendantNodes().OfType<IfStatementSyntax>()
            .Any(i => RoslynRules.Compact(i.Condition).Contains("searches>=max")
                && i.SpanStart < (cellLoop?.SpanStart ?? int.MaxValue));
        bool capInCellLoop = cellLoop != null && RoslynRules.OrderOk(cellLoop,
            n =>
            {
                var brk = n.DescendantNodes().OfType<IfStatementSyntax>()
                    .FirstOrDefault(i => RoslynRules.Compact(i.Condition).Contains("searches>=max"));
                return brk == null ? -1 : brk.SpanStart;
            },
            n =>
            {
                var inc = n.DescendantNodes().OfType<PostfixUnaryExpressionSyntax>()
                    .FirstOrDefault(u => u.IsKind(SyntaxKind.PostIncrementExpression) && RoslynRules.Compact(u.Operand) == "searches");
                return inc == null ? -1 : inc.SpanStart;
            });

        bool plans = RoslynRules.HasCall(w, "PreparePlan") && RoslynRules.HasCall(w, "PlanC")
            && RoslynRules.HasCall(w, "AIChestWay.Reaches") && RoslynRules.HasCall(w, "mem.RecheckResult")
            && RoslynRules.HasCall(w, "ForgetPlan") && RoslynRules.HasMemberAccess(w, "mem.P.RecheckSearches")
            && RoslynRules.HasCall(w, "mem.RecheckCellDone") && RoslynRules.HasCall(w, "mem.RecheckCellNote")
            && RoslynRules.HasCall(w, "mem.RecheckMark") && RoslynRules.HasCall(w, "AIInventory.ChestStands")
            && capInPickLoop && capInCellLoop;

        var catches = w.DescendantNodes().OfType<CatchClauseSyntax>().ToList();
        bool errors = catches.Any(cc => cc.Declaration?.Type.ToString() == "PreparationChanged"
                && cc.Block.DescendantNodes().OfType<ThrowStatementSyntax>().Any())
            && catches.Any(cc => cc.Declaration?.Type.ToString() == "Exception"
                && RoslynRules.HasCall(cc.Block, "AIPlayerSpikeMod.LogError"));
        bool noStatic = !w.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Any(f => f.Modifiers.Any(SyntaxKind.StaticKeyword));
        bool called = RoslynRules.CountCalls(c, "WayRecheckSteps") == 1;
        Check(trimOnly && plans && errors && noStatic && called,
            $"GWM-wire′ AST AIBrain.WayRecheck.cs: trimOnly={trimOnly}, plans={plans}, errors={errors}, noStatic={noStatic}, calledOnce={called}");
    }

    // GWM1: a dead end of the exit's way out east is the member's (the move rules noted it): the script does not take that way
    // out; the way out west of the same gate it takes; the map's dead-end shape alone is left out 120 s
    static void DeadEndWay()
    {
        var me = new Here(); var mem = new AIWayMemory();
        mem.Note(WayPlace.Gate(5, 0, 0, "exit:5,0"), WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 0f, me.Unix);
        var st = new GatherScriptState(3);
        var rows = new List<GatherRow> { Exit(5, 0, 0, path: 3), Exit(20, 0, 0, path: 9), Wait() };
        var p = st.Decide(rows, F(1f, mem, me), P);
        bool east = Pk(rows, p) == rows[1].Key && p.MemSkips.Any(s => s.key == "exit:5,0" && s.rec.Reason == WayReason.DeadEnd);
        var st2 = new GatherScriptState(3);
        var west = new List<GatherRow> { Exit(5, 0, 1, path: 3), Exit(20, 0, 0, path: 9), Wait() };
        var p2 = st2.Decide(west, F(2f, mem, me), P);
        var st3 = new GatherScriptState(3);
        var shape = new List<GatherRow> { Exit(30, 0, 0, path: 3), Exit(40, 0, 0, path: 9), Wait() }; shape[0].DeadEnd = true;
        var p3 = st3.Decide(shape, F(3f, mem, me), P);
        Check(east && Pk(west, p2) == west[0].Key && p2.MemSkips.Count == 0 && Pk(shape, p3) == shape[1].Key && st3.Excluded("exit:30,0", 3f + P.LoopExcludeSeconds - 1f) && !st3.Excluded("exit:30,0", 3f + P.LoopExcludeSeconds + 1f) && st3.ExcludedText(4f).Contains("막다른 길"),
            $"GWM1 a dead end east of (5,0) in the memory: the way east not taken (in MemSkips), the way west taken; the map's dead-end shape left out {P.LoopExcludeSeconds:F0} s ({Pk(rows, p)} / {Pk(west, p2)} / {Pk(shape, p3)})");
    }

    // GWM2: a walk failure recorded by the script's own run (tracked by WayId) allows one retry, then defers 45 s on
    // the second failure; failures from other activities (or merged with other activities) skip immediately.
    static void OwnFailures()
    {
        var me = new Here(); var mem = new AIWayMemory();
        var st = new GatherScriptState(5);
        var rows = new List<GatherRow> { Dig(3, 0), Exit(20, 0, 0, path: 9), Wait() };
        var p1 = st.Decide(rows, F(1f, mem, me), P); string a = Pk(rows, p1);
        var r1 = mem.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActOther, "실패: 막힘", 2f, me.Unix);
        st.NoteEnd(rows[0].Key, 1, "막힘", 2f, P, wayId: r1.Id);
        var p2 = st.Decide(rows, F(3f, mem, me), P); string b = Pk(rows, p2);
        var r2 = mem.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActOther, "실패: 막힘", 4f, me.Unix);
        st.NoteEnd(rows[0].Key, 1, "막힘", 4f, P, wayId: r2.Id);
        var p3 = st.Decide(rows, F(5f, mem, me), P); string c = Pk(rows, p3);
        bool own = a == "dig:3,0" && b == "dig:3,0" && p2.MemSkips.Count == 0 && c != "dig:3,0" && st.Excluded("dig:3,0", 5f + P.FailExcludeSeconds - 2f);

        bool others = true;
        foreach (int act in new[] { WayNotes.ActExplore, WayNotes.ActOther, 0 })
        {
            var mo = new AIWayMemory(); mo.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k", new WayEvidence(), act, "실패: 막힘", 0f, me.Unix);
            var so = new GatherScriptState(5); var po = so.Decide(rows, F(1f, mo, me), P);
            others &= Pk(rows, po) != "dig:3,0" && po.MemSkips.Any(s => s.key == "dig:3,0");
        }
        // Mixed failure (own 1 + other activity 1 merged into same record -> Count=2 != myN=1): skipped immediately.
        var mm = new AIWayMemory();
        var sm = new GatherScriptState(5);
        sm.Decide(rows, F(1f, mm, me), P);
        var rm = mm.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActOther, "실패: 막힘", 2f, me.Unix);
        sm.NoteEnd(rows[0].Key, 1, "막힘", 2f, P, wayId: rm.Id);
        mm.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActExplore, "실패: 막힘", 2.5f, me.Unix);
        var pm = sm.Decide(rows, F(3f, mm, me), P);
        others &= Pk(rows, pm) != "dig:3,0" && pm.MemSkips.Any(s => s.key == "dig:3,0");

        Check(own && others, $"GWM2 Failed: own WayId allows one retry then defers 45 s ({a} {b} {c}); other or mixed failures skip immediately ({others})");

        var wl = RoslynRules.Parse("AIWayLayer.Memory.cs");
        var gs = RoslynRules.Parse("AIBrain.GatherScript.cs");
        var wm = RoslynRules.Parse("Core/AIWayMemory.cs");
        var wn = RoslynRules.Parse("Core/AIWayNotes.cs");
        var gcore = RoslynRules.Parse("Core/AIGatherScript.cs");
        var gsEnded = RoslynRules.FindMethod(gs, "GatherScriptEnded", "AIBrain");
        Check(!RoslynRules.HasIdentifier(wm, "OwnActs")
            && !RoslynRules.HasIdentifier(gcore, "OwnActs")
            && !RoslynRules.HasIdentifier(wn, "ActGather")
            && !RoslynRules.HasIdentifier(wl, "ActGather")
            && !RoslynRules.HasIdentifier(gcore, "ActGather")
            && !RoslynRules.HasIdentifier(wl, "GatherScriptOwnRun")
            && !RoslynRules.HasIdentifier(gs, "GatherScriptOwnRun")
            && RoslynRules.HasIdentifier(gsEnded, "WayId"),
            "GWM2 AST wiring: OwnActs/ActGather/GatherScriptOwnRun removed; GatherScriptEnded passes WayId to NoteEnd");
    }

    // GWM3: ground the script gave up is the member's: a new state (another goal) reads it — not set out for (+GiveUpTiles), the
    // move rules' ground given up for SideNone too; the script's record carries the space the ground lies in and its activity
    static void GroundOutlives()
    {
        var me = new Here(); var mem = new AIWayMemory();
        var st = new GatherScriptState(7);
        var e1 = new List<GatherRow> { Exit(-2, 0, -2, path: 30), Wait() }; e1[0].FX = -30; e1[0].FY = 0; e1[0].HasFrontier = true;
        var p = st.Decide(e1, F(10f, mem, me, roomAt: (x, y) => x < -20 ? 77 : 1), P);
        st.NoteEnd(e1[p.Index].Key, 1, "길이 막힘", 12f, P);
        var rec = mem.Live.FirstOrDefault(r => r.Place.Kind == WayPlaceKind.Ground);
        var nu = new GatherScriptState(8); nu.Way = mem;
        bool reads = nu.GaveUpNear(-30f, 0f, 13f, P);
        var e2 = new List<GatherRow> { Exit(0, -3, -2, path: 25), Exit(2, 0, -2, path: 40), Wait() };
        e2[0].FX = -29; e2[0].FY = 1; e2[0].HasFrontier = true; e2[1].FX = 30; e2[1].FY = 0; e2[1].HasFrontier = true;
        var p2 = nu.Decide(e2, F(13f, mem, me), P);
        var ev = WayRing.Of(me, new[] { (60, 60) }, mem.P.SideRing, true);
        mem.Note(WayPlace.Ground(60, 60, P.HeadMatchTiles, "head:60,60"), WayReason.SideNone, "", ev, WayNotes.ActExplore, "고른 쪽 끝", 13f, me.Unix);
        var other = new GatherScriptState(9); other.Way = mem;
        bool noted = rec != null && rec.Reason == WayReason.HeadLost && rec.Ev.PlaceRoom == 77 && rec.Acts == WayNotes.ActOther;
        bool side = other.GaveUpNear(61f, 61f, 14f, P), gone = !other.GaveUpNear(-30f, 0f, 12f + mem.P.HeadLostSeconds + 1f, P);
        Check(noted && reads && Pk(e2, p2) == e2[1].Key && side && gone,
            $"GWM3 ground given up by the script: in the memory (HeadLost, space 77, the gather activity: {noted}); a new state reads it ({reads}) and scores the way there +{P.GiveUpTiles:F0} ({Pk(e2, p2)}: {p2.Why}); the move rules' SideNone ground too ({side}); HeadLostSeconds only ({gone})");
    }

    // GWM4: a way not found (PlanNone) at T from F, 80 tiles: the distance rule max(6, 80/8) = 10
    static void PlanNone()
    {
        var me = new Here(); me.M.B = (0, 0); var mem = new AIWayMemory(); mem.SeeTool(54); me.M.ToolV = 60;
        var r = mem.NotePlanNone(me, 80, 0, "도구 부족 벽 43개(감소 54)", "dig:80,0", null, true, 7);
        bool noted = r.Reason == WayReason.PlanNone && r.Ev.FromKnown && r.Ev.From == (0, 0) && r.Words == "길 못 찾음: 도구 부족 벽 43개(감소 54)" && r.Ev.Blocks == "도구 부족 벽 43개(감소 54)"
            && r.RecheckRev == 7 && r.RecheckTool == 60 && r.Ev.Tool == 60 && r.Ev.FromRule == FromRule.Scaled;
        bool Out(float t) { me.M.T = t; return mem.PlanNoneOut(me, 80, 0, false, out _); }
        // the body moves: 9 tiles held, 11 not this place's (the record lives), back held; not known far: held
        me.M.B = (9, 0); bool at9 = Out(1f); me.M.B = (11, 0); bool at11 = !Out(2f) && r.Live; me.M.B = (0, 0); bool back = Out(3f);
        me.M.B = (60, 0); me.Known = false; bool unknown = Out(4f); me.Known = true; me.M.B = (0, 0);
        // the map round it changes, a better tool: held (a recheck's due, not a release)
        me.M.Fill(70, -5, 90, 5, WayRing.Walk); me.M.ToolV = 90; bool held = Out(30f) && r.Live;
        bool time = Out(179f) && !Out(181f) && r.ReleasedBy == "time";
        // a way found lets it go
        var m2 = new AIWayMemory(); me.M.T = 0f; me.M.ToolV = -1; var f1 = m2.NotePlanNone(me, 80, 0, "x", "dig:80,0", null, true, 1);
        int found = m2.FoundWay(me, 80, 0); me.M.T = 1f; bool foundUse = found == 1 && !m2.PlanNoneOut(me, 80, 0, false, out _) && f1.ReleasedBy == "found";
        // noted again: within 5 s and the rule — nothing changes; within 5 s past the rule — the new place and clock; after 5 s — again
        var m3 = new AIWayMemory(); me.M.T = 0f; me.M.B = (0, 0); var a = m3.NotePlanNone(me, 80, 0, "x", "dig:80,0", null, true, 1);
        me.M.T = 2f; me.M.B = (5, 0); m3.NotePlanNone(me, 80, 0, "y", "dig:80,0", null, true, 1); bool same = a.Count == 1 && a.Ev.From == (0, 0) && a.At == 0f;
        me.M.T = 3f; me.M.B = (20, 0); m3.NotePlanNone(me, 80, 0, "z", "dig:80,0", null, true, 1); bool moved = a.Count == 2 && a.Ev.From == (20, 0) && a.At == 3f && a.Ev.Blocks == "z";
        me.M.T = 9f; me.M.B = (21, 0); m3.NotePlanNone(me, 80, 0, "w", "dig:80,0", null, true, 1); bool later = a.Count == 3 && a.At == 9f;
        bool rows = !m3.ToRows().reason.Contains((int)WayReason.PlanNone);
        Check(noted && at9 && at11 && back && unknown && held && time && foundUse && same && moved && later && rows,
            $"GWM4 PlanNone: noted with the body, the words, the best tool (54 → 60 read), the map revision ({noted}); 9 tiles held, 11 not this place's, back held, not known held ({at9} {at11} {back} {unknown}); the map / a better tool hold ({held}); 179 s held, 181 s let go ({time}); a way found lets go ({foundUse}); again within 5 s same / moved / after 5 s ({same} {moved} {later}); not saved ({rows})");
    }

    // GWM5: the words upward: the leave-out table's and the memory's rows
    static void Said()
    {
        var me = new Here(); me.M.B = (0, 0); var mem = new AIWayMemory();
        mem.Note(WayPlace.Gate(5, 0, 0, "exit:5,0"), WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 0f, me.Unix);
        mem.NotePlanNone(me, 12, 0, "도구 부족 벽 43개(감소 54)", "dig:12,0", null, true, 1);
        var st = new GatherScriptState(11);
        var rows = new List<GatherRow> { Exit(5, 0, 0, path: 3, isNew: false), Dig(12, 0), Dig(9, 9), Wait() };
        st.Leave("dig:9,9", 300f, "진척 없음", 30f);
        GatherPick p = null;
        for (int i = 0; i < 6 && (p == null || !p.Replan); i++) { p = st.Decide(rows, F(31f + i * 10f, mem, me), P); if (p.Index >= 0) st.NoteEnd(rows[p.Index].Key, 2, "", 31.5f + i * 10f, P); }
        string w = p?.ReplanReason ?? "";
        Check(p != null && p.Replan && w.Contains("잠시 뺀 것 3개: 파기 칸 (9,9): 진척 없음 — ") && w.Contains("출구 (5,0): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름")
              && Regex.IsMatch(w, @"파기 칸 \(12,0\): 길 못 찾음: 도구 부족 벽 43개\(감소 54\) — 지도가 바뀌거나\(파기·놓기·새로 봄\) 더 센 캐는 도구를 쥐면 다시 재 보고 길이 나오면 다시 고름, 늦어도 1\d\d초 뒤") && !w.Contains("dig:") && !w.Contains("exit:"),
            "GWM5 · TX1 '잠시 뺀 것': the leave-out table's, then the memory's rows — where in game words, what blocked, what lets it go (no inner key) — " + w);
    }

    // GWM10: a goal target the build left out for the memory (GatherFacts.LeftTargets — no row stands for it) is said in '잠시 뺀 것'
    // with its record's words and seconds left (180 s), after the leave-out table's four, and counted; one whose record no longer
    // leaves it out from here (noted elsewhere) and one with no record are not said; the nearest first, at most SaidTargets
    static void LeftTargets()
    {
        var me = new Here(); me.M.B = (0, 0); var mem = new AIWayMemory();
        mem.NotePlanNone(me, 12, 0, "도구 부족 벽 43개(감소 54)", "dig:12,0", null, true, 1);
        mem.NotePlanNone(me, 9, 3, "가는 길 없음", "dig:9,3", null, true, 1);
        me.M.B = (40, 40); mem.NotePlanNone(me, 90, 40, "멀리서 못 찾음", "dig:90,40", null, true, 1);
        me.M.B = (0, 0);
        var st = new GatherScriptState(17);
        for (int i = 0; i < 5; i++) st.Leave($"mine:{i},9", 300f, "진척 없음", 30f);
        var rows = new List<GatherRow> { Wait() };
        GatherPick p = null;
        for (int i = 0; i < 6 && (p == null || !p.Replan); i++)
        {
            var f = F(31f + i * 10f, mem, me);
            f.LeftTargets = new List<(string, int, int)> { ("dig:90,40", 90, 40), ("dig:12,0", 12, 0), ("dig:30,0", 30, 0), ("dig:9,3", 9, 3) };
            p = st.Decide(rows, f, P);
        }
        string w = p?.ReplanReason ?? "";
        bool said = Regex.IsMatch(w, @"파기 칸 \(12,0\): 길 못 찾음: 도구 부족 벽 43개\(감소 54\) — [^,]+, 늦어도 1\d\d초 뒤") && Regex.IsMatch(w, @"파기 칸 \(9,3\): 길 못 찾음: 가는 길 없음 — [^,]+, 늦어도 1\d\d초 뒤");
        bool order = w.IndexOf("파기 칸 (9,3)", StringComparison.Ordinal) < w.IndexOf("파기 칸 (12,0)", StringComparison.Ordinal) && w.IndexOf("캐기 칸", StringComparison.Ordinal) < w.IndexOf("파기 칸 (9,3)", StringComparison.Ordinal);
        bool notSaid = !w.Contains("(30,0)") && !w.Contains("(90,40)");
        Check(p != null && p.Replan && w.Contains("잠시 뺀 것 7개: ") && w.Contains("초 뒤 외 1개.") && p.TargetsSaid.Count == 2 && said && order && notSaid && p.TargetSkips.Count == 2,
            $"GWM10 a goal target left out for the memory (no row): said in '잠시 뺀 것' with its words and seconds left after the table's four, counted, the nearest first ({said} {order}); not the one noted elsewhere nor one without a record ({notSaid}) — " + w);
    }

    // GWM11: a left-out goal target whose key is in the script's own leave-out table too (a dig that failed, then its way not found)
    // is said once, by the table's line, and counted once
    static void LeftTargetInTable()
    {
        var me = new Here(); me.M.B = (0, 0); var mem = new AIWayMemory();
        mem.NotePlanNone(me, 12, 0, "도구 부족 벽 43개(감소 54)", "dig:12,0", null, true, 1);
        var st = new GatherScriptState(19);
        st.Leave("dig:12,0", 45f, "실패: 뚫을 수 있는 길 없음", 30f);
        var rows = new List<GatherRow> { Wait() };
        GatherPick p = null;
        for (int i = 0; i < 6 && (p == null || !p.Replan); i++)
        {
            var f = F(31f + i * 2f, mem, me); f.LeftTargets = new List<(string, int, int)> { ("dig:12,0", 12, 0) };
            p = st.Decide(rows, f, P);
        }
        string w = p?.ReplanReason ?? "";
        int said = Regex.Matches(w, @"파기 칸 \(12,0\)").Count;
        Check(p != null && p.Replan && w.Contains("잠시 뺀 것 1개: 파기 칸 (12,0): 실패: 뚫을 수 있는 길 없음 — ") && said == 1 && !w.Contains(" 외 ") && p.TargetSkips.Count == 0 && p.TargetsSaid.Contains("dig:12,0"),
            $"GWM11 a left-out target also in the leave-out table: said once by the table's line, counted once ({said}) — " + w);
    }

    // GWM10-wire: the targets of the left-out goal ways' line the build said go to the facts before the pick (AIExpedition.LeftOutGoalCells, the
    // line's parts kept on the query), and the request upward's "갈 수 없는 대상" is the pick's — that line without the targets '잠시 뺀 것' counts
    static void LeftTargetsWire()
    {
        var gs = RoslynRules.Parse("AIBrain.GatherScript.cs");
        var ex = RoslynRules.Parse("AIExpedition.cs");
        var replanEv = RoslynRules.Parse("Core/AIReportEvents.Replan.cs");
        bool facts = RoslynRules.OrderOk(gs,
            n => RoslynRules.CallSpan(n, "AIExpedition.LeftOutGoalCells"),
            n => RoslynRules.CallSpan(n, "st.Decide"));
        bool blocked = RoslynRules.HasAssignmentTo(gs, "run.Blocked")
            && RoslynRules.HasCall(gs, "AIExpedition.BlockNoteWithout")
            && RoslynRules.HasCall(gs, "AIStallText.SplitTargets")
            && RoslynRules.HasCall(replanEv, "AIStallText.Targets")
            && !gs.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(inv => RoslynRules.MatchesCall(inv, "Trim") && inv.ArgumentList.Arguments.Count > 0
                    && RoslynRules.Compact(inv.ArgumentList.Arguments[0].Expression) == "_blockNote");
        bool oneSet = RoslynRules.HasAssignmentTo(ex, "q.LeftOut") && RoslynRules.HasAssignmentTo(ex, "q.LeftOutNote");
        Check(facts && blocked && oneSet,
            $"GWM10-wire AST: LeftOutGoalCells before Decide ({facts}), BlockNoteWithout+Targets without Trim(_blockNote) ({blocked}), q.LeftOut/LeftOutNote ({oneSet})");
    }

    // GWM6: a dig without a place (HasPos false) and the other rows are not asked
    static void NoPlace()
    {
        var me = new Here(); var mem = new AIWayMemory();
        mem.Note(WayPlace.Tile(0, 0, 0f, false, "dig:0,0"), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActOther, "실패", 0f, me.Unix);
        var st = new GatherScriptState(13);
        var rows = new List<GatherRow> { Dig(0, 0, remembered: true, hasPos: false), Wait() };
        var p = st.Decide(rows, F(1f, mem, me), P);
        var st2 = new GatherScriptState(13);
        var rows2 = new List<GatherRow> { Dig(0, 0, remembered: true, hasPos: true), Wait() };
        var p2 = st2.Decide(rows2, F(1f, mem, me), P);
        Check(Pk(rows, p) == "dig:0,0" && p.MemSkips.Count == 0 && Pk(rows2, p2) != "dig:0,0" && p2.MemSkips.Count == 1, $"GWM6 a dig with no place is not asked (a (0,0) record does not meet it); with its place it is ({Pk(rows, p)} / {Pk(rows2, p2)})");
    }

    // GWM7: past MaxReleased the tombstones of the reasons not loaded again go first
    static void Tombs()
    {
        var me = new Here(); var mem = new AIWayMemory();
        for (int i = 0; i < 10; i++) { var r = mem.Note(WayPlace.Gate(i, 100, 0), WayReason.DeadEnd, "", new WayEvidence(), 1, "막다른 길", 0f, me.Unix); mem.Release(r, "map", 1f, me.Unix); }
        for (int i = 0; i < 300; i++) { mem.NotePlanNone(me, i, 0, "x", $"dig:{i},0", null, false, 1); mem.FoundWay(me, i, 0); }
        Check(mem.Tombs.Count == mem.P.MaxReleased && mem.Tombs.Count(r => r.Reason == WayReason.DeadEnd) == 10, $"GWM7 10 DeadEnd and 300 PlanNone tombstones: the 10 DeadEnd kept ({mem.Tombs.Count(r => r.Reason == WayReason.DeadEnd)} of {mem.Tombs.Count})");
    }

    // GWM-wire: AIWayLayer.Targets.cs holds no static underscore fields; NowHere caches by frame in holder; SkipTile asks via NowHere
    static void Wire()
    {
        var t = RoslynRules.Parse("AIWayLayer.Targets.cs");
        var m = RoslynRules.Parse("AIWayLayer.Memory.cs");
        int methods = t.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Count(md => md.Modifiers.Any(SyntaxKind.InternalKeyword) && md.Modifiers.Any(SyntaxKind.StaticKeyword));
        bool noStatic = !t.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Any(f => f.Modifiers.Any(SyntaxKind.StaticKeyword)
                && f.Declaration.Variables.Any(v => v.Identifier.ValueText.StartsWith("_", StringComparison.Ordinal)));
        var skipTile = RoslynRules.FindMethod(m, "SkipTile", "Memory");
        var gameNow = m.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(cls => cls.Identifier.ValueText == "GameNow");
        bool gameNowBases = gameNow.BaseList != null
            && gameNow.BaseList.Types.Any(bt => bt.ToString() == "IWayNow")
            && gameNow.BaseList.Types.Any(bt => bt.ToString() == "IWayBodyKnown");
        Check(methods >= 4 && noStatic && RoslynRules.HasMemberAccess(t, "Time.frameCount")
            && RoslynRules.HasIdentifier(m, "HereFrame") && RoslynRules.HasCall(skipTile, "NowHere")
            && gameNowBases && RoslynRules.HasMemberAccess(gameNow, "AIBrain.PlanDamageNow"),
            $"GWM-wire AST: Targets methods={methods}, noStatic={noStatic}, frameCount cache, SkipTile uses NowHere, GameNow implements IWayNow/IWayBodyKnown + PlanDamageNow");
    }

    // GWM-P1: the five cases of a plan
    static void PlanSaysTable()
    {
        bool none = AIWayMemory.PlanSays(false, false, false, false) == WayPlanSays.None, whole = AIWayMemory.PlanSays(true, false, false, false) == WayPlanSays.Found;
        bool leg = AIWayMemory.PlanSays(true, true, false, false) == WayPlanSays.Leg, pocket = AIWayMemory.PlanSays(true, true, true, false) == WayPlanSays.None;
        bool edgeOut = AIWayMemory.PlanSays(true, true, true, true) == WayPlanSays.Leg;
        string words = AIWayMemory.EnclosedWords("목표 쪽 도구 부족 벽 28개");
        Check(none && whole && leg && pocket && edgeOut && words == "목표 쪽으로 아는 땅에서 더 가까워질 길 없음(목표 쪽 도구 부족 벽 28개)",
            $"GWM-P1 what a plan says: none — no way ({none}); a whole way — found ({whole}); a first leg — a leg ({leg}); a first leg ending in a pocket with no old edge leg — no way ({pocket}); with one — a leg ({edgeOut}); the pocket's words '{words}'");
    }

    // GWM-P2: the walk to nowhere — no way from A; from B past the distance rule a pocket's first leg is no way again (the record stays,
    // noted from B, no candidate); an open first leg lets nothing go and is a candidate; only a whole way lets the record go (by=found)
    static void PlanSaysMemory()
    {
        var me = new Here(); var mem = new AIWayMemory(); me.M.T = 0f; me.M.B = (0, 0);
        mem.Planned(me, 80, 0, AIWayMemory.PlanSays(false, false, false, false), "뚫을 수 있는 길 없음: 목표 쪽 도구 부족 벽 28개", "dig:80,0", 1);
        var r = mem.PlanNoneFact(me, 80, 0, false);
        bool atA = r != null && r.Ev.From == (0, 0) && mem.PlanNoneOut(me, 80, 0, false, out _);
        me.M.T = 2f; me.M.B = (20, 0);
        var saysB = AIWayMemory.PlanSays(true, true, true, false);
        mem.Planned(me, 80, 0, saysB, AIWayMemory.EnclosedWords("목표 쪽 도구 부족 벽 28개"), "dig:80,0", 1);
        bool atB = saysB == WayPlanSays.None && r.Live && r.Count == 2 && r.Ev.From == (20, 0) && r.Ev.Blocks.StartsWith("목표 쪽으로 아는 땅에서 더 가까워질 길 없음(", StringComparison.Ordinal);
        int candB = saysB != WayPlanSays.None ? 1 : 0;
        me.M.T = 9f; me.M.B = (21, 0);
        var saysC = AIWayMemory.PlanSays(true, true, false, false);
        mem.Planned(me, 80, 0, saysC, "", "dig:80,0", 1);
        bool atC = saysC == WayPlanSays.Leg && r.Live && r.Count == 2;
        int candC = saysC != WayPlanSays.None ? 1 : 0;
        me.M.T = 10f;
        mem.Planned(me, 80, 0, AIWayMemory.PlanSays(true, false, false, false), "", "dig:80,0", 1);
        bool whole = !r.Live && r.ReleasedBy == "found";
        Check(atA && atB && candB == 0 && atC && candC == 1 && whole,
            $"GWM-P2 the walk to nowhere: no way from A noted ({atA}); from B past the rule a pocket's first leg — the record stays, from B, with its words, no candidate ({atB} {candB}); an open first leg — nothing let go, a candidate ({atC} {candC}); a whole way — let go by found ({whole})");
    }

    // GWM-wire-P: PlanResult execution scene + AST call-site checks across the 5 planning sites (no legacy FoundWay/NotePlanNone)
    static void PlanSaysWire()
    {
        RunPlanResultScene();

        var gat = RoslynRules.Parse("AIBrain.Candidates.Gather.cs");
        var cand = RoslynRules.Parse("AIBrain.Candidates.cs");
        var exp = RoslynRules.Parse("AIExpedition.cs");
        var gw = RoslynRules.Parse("AIBrain.GatherWays.cs");
        var bas = RoslynRules.Parse("AIBase.cs");
        var inv = RoslynRules.Parse("AIInventory.cs");
        var t = RoslynRules.Parse("AIWayLayer.Targets.cs");

        bool gather = RoslynRules.HasCall(gat, "AIWayLayer.Memory.PlanResult")
            && RoslynRules.HasCall(gat, "AIWayLayer.Memory.Planned")
            && RoslynRules.HasCall(gat, "CompleteRoute");
        bool route = RoslynRules.HasCall(cand, "AIWayLayer.Memory.PlanResult")
            && RoslynRules.HasCall(cand, "AIExpedition.RouteResult")
            && RoslynRules.HasMemberAccess(cand, "AITunnel.LastToolShortRed")
            && RoslynRules.HasCall(exp, "AIWayLayer.Memory.Planned");
        bool craft = RoslynRules.HasCall(gw, "AIWayLayer.Memory.PlanResult")
            && RoslynRules.HasCall(gw, "RememberedWayJob.EndOf")
            && RoslynRules.HasCall(gw, "AIWayLayer.Memory.Planned");
        bool chests = RoslynRules.CountCalls(bas, "AIWayLayer.Memory.PlanResult") >= 2
            && RoslynRules.HasCall(bas, "AIChestWay.NotFound")
            && RoslynRules.OrderOk(RoslynRules.FindMethod(inv, "ErrandRoute", "AIInventory", 7),
                n => RoslynRules.CallSpan(n, "AIWayLayer.Memory.PlanResult"),
                n => RoslynRules.CallSpan(n, "AIChestWay.Reaches"));
        bool one = !t.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Any(md => md.Identifier.ValueText == "FoundWay" || md.Identifier.ValueText == "NotePlanNone");

        var old = new List<string>();
        foreach (var f in Directory.GetFiles(RoslynScene.ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            var r = RoslynRules.ParseFullPath(f);
            if (RoslynRules.HasCall(r, "Memory.FoundWay") || RoslynRules.HasCall(r, "Memory.NotePlanNone"))
                old.Add(Path.GetFileName(f));
        }
        Check(gather && route && craft && chests && one && old.Count == 0,
            $"GWM-wire-P AST: gather={gather}, route={route}, craft={craft}, chests={chests}, noLegacyMethods={one}, legacyCalls=[{string.Join(", ", old)}]");
    }

    // 원문: AIWayLayer.Targets.cs PlanResult(int2, TunnelPlan, string, ref string) / 드라이버: TunnelPlan·AIAgent·AIPlaceGoal 스텁 (AIWayMemory.PlanSays·EnclosedWords는 Core 실물)
    static void RunPlanResultScene()
    {
        string planResultSrc = RoslynScene.Method("AIWayLayer.Targets.cs", "Memory", "PlanResult", 4);
        string driver = @"
using System;
using Unity.Mathematics;

namespace PlanResultSceneNS
{
    public class TunnelPlan { public bool partial; public bool ShutLeg; public object edgeLeg; public string frontWords = """"; }
    public class Agent { public string Id = ""m1""; }
    public static class AIAgent { public static Agent InScope = new Agent(); }
    public static class AIPlaceGoal
    {
        public static string LastKey, LastVal, LastMsg;
        public static void LogChangedBy(string k, string v, string msg) { LastKey = k; LastVal = v; LastMsg = msg; }
    }

    public static class Memory
    {
        " + planResultSrc + @"
    }

    public static class Harness
    {
        public static bool Run(out string detail)
        {
            var t = new int2(10, 20);
            string w1 = ""no path"";
            var sNone = Memory.PlanResult(t, null, ""k1"", ref w1);

            string w2 = ""orig"";
            var sFound = Memory.PlanResult(t, new TunnelPlan { partial = false }, ""k2"", ref w2);

            string w3 = ""orig"";
            var sLeg = Memory.PlanResult(t, new TunnelPlan { partial = true, ShutLeg = false }, ""k3"", ref w3);

            string w4 = ""orig"";
            var sPocket = Memory.PlanResult(t, new TunnelPlan { partial = true, ShutLeg = true, edgeLeg = null, frontWords = ""벽 28개"" }, ""k4"", ref w4);

            string w5 = ""orig"";
            var sEdge = Memory.PlanResult(t, new TunnelPlan { partial = true, ShutLeg = true, edgeLeg = new object() }, ""k5"", ref w5);

            bool ok = sNone == WayPlanSays.None && w1 == ""no path""
                && sFound == WayPlanSays.Found && w2 == ""orig""
                && sLeg == WayPlanSays.Leg && w3 == ""orig""
                && sPocket == WayPlanSays.None && w4 == AIWayMemory.EnclosedWords(""벽 28개"")
                && sEdge == WayPlanSays.Leg && w5 == ""orig"";
            detail = $""none={sNone} found={sFound} leg={sLeg} pocket={sPocket}('{w4}') edge={sEdge}"";
            return ok;
        }
    }
}
";
        var asm = RoslynScene.Compile("PlanResultScene", driver);
        var mi = asm.GetType("PlanResultSceneNS.Harness").GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
        var args = new object[] { null };
        bool ok = (bool)mi.Invoke(null, args);
        Check(ok, $"GWM-wire-P scene AIWayLayer.Memory.PlanResult: {args[0]}");
    }
}
