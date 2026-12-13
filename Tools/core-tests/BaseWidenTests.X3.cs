// BASEWIDENSTEP (X3): 기지 넓히기 1차 X3 (plan-6 3.1 · 3.3 · 3.4 · 3.12 · 4.2 X3; AIBaseWidenSteps.cs, Core/AIBaseWidenSeal.cs) — the game's
// seal run on Core: the build's steps (seal; door · edge · store not yet → done, 4.2 하4), the test command's hand-over (put_back → opened ·
// area, whatever SealFlow), a start failure as a fail kind (the mod refusing counts; a person standing there does not), the placing hook's
// tiles (spots, pulls, the last R, door_wait), S4's hooks (a job after its dig paused stays out of the edge fill; the walls into the edge),
// the wiring (dig.off does not stop the seal, no Ctx after the dig, the step skill runs as the dig skill, inside stands only, EdgeFillSkill
// untouched).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX3() { X3Built(); X3TestSeal(); X3Miss(); X3NoPlace(); X3S4(); X3Wired(); }

    static void X3Built()
    {
        var s = new WidenState();
        var keep = new List<string>(AIBaseWiden.Built); AIBaseWiden.Built.Clear(); AIBaseWiden.Built.Add(AIBaseWiden.PhSeal);   // the X3 build's table
        var a = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); a.Phase = AIBaseWiden.PhSeal;
        string st = AIBaseWiden.NextStep(a, s, true, U);
        AIBaseWiden.Advance(a, AIBaseWiden.After(a, AIBaseWiden.PhSeal, false), U + 10);
        string after = AIBaseWiden.NextStep(a, s, true, U + 11);
        AIBaseWiden.Built.Clear(); AIBaseWiden.Built.UnionWith(keep);
        Program.Check(keep.Contains(AIBaseWiden.PhSeal) && st == AIBaseWiden.PhSeal && after == AIBaseWiden.Done && a.State == BasePlanDig.Done,
            "BASEWIDENSTEP X3 build (4.2 하4): seal is carried out; after the seal the door · edge · store steps not built yet → done (the one temporary table, the open door spots told)");
    }

    static void X3TestSeal()
    {
        var T = Rect(3, -1, 5, 1).ToList();
        var d = MadeJob(T, null, out _); d.Phase = AIBaseWiden.PhDig; d.State = BasePlanDig.Doing;
        d.Dug.Clear(); d.Dug.AddRange(AIBasePlanRules.ToRuns(T.Take(3))); d.Todo.Clear(); d.Todo.AddRange(AIBasePlanRules.ToRuns(T.Skip(3)));
        d.PutBack.Add(new BasePlanPutBack { X = 6, Y = 0, Item = "WallDirtBlock" });
        var s = new WidenState();
        string ok = "";
        Flag(false, () => ok = AIBaseWiden.TestSeal(d, s, U + 5));
        var op = AIBaseWiden.Tiles(d.Opened).ToList(); var area = AIBaseWiden.Tiles(d.Area).ToList();
        Program.Check(ok == "" && d.Phase == AIBaseWiden.PhSeal && d.Open && d.PutBack.Count == 0 && op.SequenceEqual(new[] { (6, 0) }) && area.Contains((6, 0)) && d.Todo.Count == 0 && d.Skip.Count == 6 && d.PhaseUnix == U + 5,
            "BASEWIDENSTEP '/ai baseplan widen seal' (X3, flag off): an open job digging with dug tiles goes to seal — its put_back tile to opened and area (T), the todo to skip; the switch not asked");
        var none = Job(Rect(1, 1, 1, 1)); none.State = BasePlanDig.Doing;
        Program.Check(AIBaseWiden.TestSeal(null, s, U) != "" && AIBaseWiden.TestSeal(d, s, U) != "" && AIBaseWiden.TestSeal(none, s, U) != "" && none.Phase == AIBaseWiden.PhDig,
            "BASEWIDENSTEP the test command refuses no job, a job after its dig, a job with no dug tile");
    }

    static void X3Miss()
    {
        var m = new[] { "WallDirtBlock 놓을 칸 (3,4)에 이미 물건이 있음", "놓을 칸 (3,4)에 Mushroom(3.0,4.0)의 몸이 겹침 — 게임은 …", "놓을 칸 (1,2)에 5초째 멈춰 선 사람(1.0,2.0)의 몸이 겹침 — …",
                        "WallDirtBlock 놓을 칸 (3,4) 옆(4방향)에 놓을 칸을 지나지 않고 갈 수 있는 설 칸이 없음", "WallDirtBlock 놓을 칸 (3,4)은 안쪽 (2,4)에서만 놓는데 그 칸으로 갈 수 없음", "가방에 WallDirtBlock이(가) 없음" }
            .Select(AIBaseWiden.SealMissOf).ToArray();
        Program.Check(m.SequenceEqual(new[] { SealMiss.ModRefused, SealMiss.ModRefused, SealMiss.Mob, SealMiss.NoStand, SealMiss.NoStand, SealMiss.NoBlocks }),
            "BASEWIDENSTEP a PlaceSkill start failure as a fail kind (꼭2): the mod refusing (an object there, a body over the tile) counts, no stand counts, a person standing on it does not (a mob / a person), no block is P4's");
    }

    static void X3NoPlace()
    {
        var r = new BasePlanRecord { BaseId = "base" }; var s = new WidenState();
        var a = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); a.Phase = AIBaseWiden.PhSeal; a.State = BasePlanDig.Paused;
        a.LostDoors.Add(new WidenLostDoor { HasSpot = true, SX = 0, SY = 10 }); a.Pulls.Add(new WidenPull { UX = 11, UY = 1, NX = 12, NY = 1 });
        var p = new SealPlan(); p.R.Add((13, 0)); p.Walls.Add((13, 0)); AIBaseWiden.SealCounted(s, a, p);
        var dg = Job(Rect(20, 0, 20, 0)); dg.Id = "d2"; dg.State = BasePlanDig.Doing; dg.LostDoors.Add(new WidenLostDoor { HasSpot = true, SX = 30, SY = 30 });
        r.Digs.Add(a); r.Digs.Add(dg); r.DoorWait.Add(new WidenDoorWait { X = -5, Y = 9 });
        var l = AIBaseWiden.NoPlaceTiles(r, s);
        Program.Check(l.SetEquals(new[] { (0, 10), (11, 1), (13, 0), (-5, 9) }) && s.SealLeft["d1"] == 1,
            "BASEWIDENSTEP the placing hook (3.12 하8): a job after its dig keeps its door spots, pull tiles and last counted R free of other placing, and the record's door_wait spots (a job still digging: its todo as before)");
        string plan = BasePlanSources.Widen;
        Program.Check(plan.Contains("var after = AIBaseWiden.NoPlaceTiles(rec, _widen);"), "BASEWIDENSTEP DigTodo (the placing hook) adds those tiles");
    }

    static void X3S4()
    {
        var set = new AIBasePlanSet(); var r = new BasePlanRecord { BaseId = "base" }; set.Bases.Add(r);
        var a = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); a.Phase = AIBaseWiden.PhSeal; a.State = BasePlanDig.Paused;
        var b = Dug(Rect(12, 0, 12, 0), Rect(13, 0, 13, 0)); b.Id = "d2"; b.State = BasePlanDig.Paused;
        r.Digs.Add(a); r.Digs.Add(b);
        var od = set.OpenDigs("base");
        Program.Check(od.Count == 1 && od[0].Id == "d1", "BASEWIDENSTEP S4 OpenDigs (3.1): a job after its dig, paused too, keeps its tiles out of the edge fill; a paused job still digging gives nothing as before");
        var range = new AreaRange(); foreach (var t in Rect(0, 0, 2, 0)) range.Inside.Add(t);
        var live = new Dictionary<(int, int), char> { [(3, 0)] = '.' };
        AIBaseAreaRules.Edges(range, (x, y) => live.TryGetValue((x, y), out var c) ? c : '#');
        bool before = range.Edge.Contains((3, 0));
        live[(3, 0)] = '#';
        AIBaseAreaRules.Reedge(range, new[] { (3, 0) }, (x, y) => live.TryGetValue((x, y), out var c) ? c : '#');
        Program.Check(!before && range.Edge.Contains((3, 0)) && range.Edge.Contains((1, 1)), "BASEWIDENSTEP S4 Reedge (3.3 '막은 뒤 S4'): a wall the seal placed is in the range's edge after; the other edge tiles kept");
    }

    static void X3Wired()
    {
        string run = NoComments(Src("AIBaseWidenRun.cs")), steps = NoComments(Src("AIBaseWidenSteps.cs")), plan = BasePlanSources.Commands;
        string owns = Body(run, "public static bool Owns(World server, Entity player, float now)");
        int gate = owns.IndexOf("if (d.Phase == AIBaseWiden.PhDig && !AIBasePlan.DigOn) return waitOk && AIBaseWidenDoorRun.WaitLook(server, player, rec, now);", StringComparison.Ordinal);
        int after = owns.IndexOf("if (d.Phase != AIBaseWiden.PhDig) return After(server, player, rec, d, now, unix)", StringComparison.Ordinal), ctx = owns.IndexOf("var c = Ctx(server, player, d, now);", StringComparison.Ordinal);
        Program.Check(gate > 0 && after > gate && ctx > after && owns.Contains("mine = running && (cur is BaseDigSkill || cur is BaseStepSkill);") && owns.Contains("Blocks = d?.Phase == AIBaseWiden.PhSeal ? AIBaseWidenSteps.BlocksOf(server, player) : 0,") && owns.Contains("if (down || combat || danger || running || moving) return false;"),
            "BASEWIDENSTEP Owns (3.1 결정 7): baseplan-dig.off stops the dig only; after the dig no Ctx (the step look and Pick on the saved fields); the step skills run as the dig skill; each member's blocks for seal_short");
        string edgeSkills = NoComments(Src("AIEdgeSkills.cs"));
        string edgeFillNow = edgeSkills.Substring(0, edgeSkills.IndexOf("public class DoorPassSkill", StringComparison.Ordinal));
        Program.Check(steps.Contains("Key = \"basedig:\" + jobId + \":\" + step;") && steps.Contains(": base(jobId, \"seal\", \"넓힌 곳 막기\")") && steps.Contains("new PlaceSkill(block, p, false, stand, true)")
                      && steps.Contains("AIBaseWiden.SealFailed(d, t, why)") && steps.Contains("AIBaseWiden.JudgeDoors(d, r0, AIBasePlan.WidenBaseNow(), Live(server, player)") && steps.Contains("new BreakSkill(ob.e)")
                      && edgeFillNow.Contains("public class EdgeFillSkill : AISkill")
                      && edgeFillNow.Contains("new PlaceSkill(pickId, t, false, stand, closing)")
                      && edgeFillNow.Contains("Carry(r, $\"막힘: ({tt.x},{tt.y}) \", $\"; {_done}칸 메운 뒤\", \"막힘: (#,#) \", \"; #칸 메운 뒤\", $\"({tt.x},{tt.y})\")")
                      && !edgeFillNow.Contains("basedig")
                      && edgeSkills.Contains("private readonly AIWalkStep _walk = new AIWalkStep();")
                      && edgeSkills.Contains("FinishWalkFail(_walk, $\"문 앞 칸 ({_front.x},{_front.y})으로 못 감: \", \"\", \"문 앞 칸 (#,#)으로 못 감: \", \"\", $\"({_front.x},{_front.y})\")"),
            "BASEWIDENSTEP the seal skill: its key in the basedig family (never an edgerepair key), the wall from an inside stand only, every failure through Core's count, the doors judged once at the start, a natural object broken first (Q5); EdgeFillSkill isolated and DoorPassSkill uses AIWalkStep and FinishWalkFail");
        int cmd = plan.IndexOf("case \"widen\":", StringComparison.Ordinal), tst = plan.IndexOf("public static void TestCommand", StringComparison.Ordinal);
        Program.Check(cmd > 0 && plan.Contains("string no = AIBaseWiden.TestSeal(wj, _widen, UnixSec);") && plan.IndexOf("case \"dig\":", StringComparison.Ordinal) < cmd,
            "BASEWIDENSTEP '/ai baseplan widen seal <id>' is one of the test commands (beside 'dig', behind testcmds.on)");
    }
}
