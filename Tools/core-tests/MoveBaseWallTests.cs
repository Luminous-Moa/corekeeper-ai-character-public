// MBW: Verifies unified placed-wall walk policy, move-row handling, and own-edge trapped handoff.
using System;
using System.Collections.Generic;
using System.IO;

public static class MoveBaseWallTests
{
    public static void Run() { Rows(); OwnEdge(); Wiring(); }

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));

    static MoveRunRow DestRow(int others)
        => new MoveRunRow
        {
            Kind = "dig", Key = "dig:0,50", ExKey = "dig:0,50", X = 0, Y = 50, Dist = 30,
            Progress = true, Dest = true, DestSteps = 30, DestWalls = 1,
            OthersWalls = others, OthersAt = others > 0 ? "(0,40)" : "",
        };
    static MoveRunFacts Home(float now) => new MoveRunFacts
    {
        Step = GoalKind.Home, Now = now, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80,
        EnemyDist = -1f, RunningKey = "", SeenCells = 100, HasDest = true, DestX = 0f, DestY = 52f, DestLabel = "시험 장소",
    };
    static List<MoveRow> MakeRows(params MoveRow[] r) => new List<MoveRow>(r);
    static MoveRow Wait() => new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" };

    static void Rows()
    {
        var P = MoveRunParams.Default;
        var pick = new MoveRunState(303).Decide(MakeRows(DestRow(1), Wait()), Home(0f), P);
        Program.Check(pick.Index == 0 && pick.Rule == "M-목적지로" && pick.Why.Contains("놓인 벽을 파고 지나간 뒤 메우는 선택지 1개"),
            $"MBW-rows: destination row past placed walls stays pickable with unified wording ({pick.Rule}: {pick.Why})");

        var st = new MoveRunState(305);
        var p0 = st.Decide(MakeRows(DestRow(0), Wait()), Home(0f), P);
        st.NoteEnd(new WalkEnd { RunKey = st.CommitRunKey, Status = WalkEndStatus.Failed, Reason = "길 없음" }, 1, 1f, P);
        var p1 = st.Decide(MakeRows(DestRow(0), Wait()), Home(1f + P.FailExcludeSeconds + 5f), P);
        Program.Check(p0.Index == 0 && p1.Index == 0,
            $"MBW-end: failed walk uses standard FailExcludeSeconds ({p0.Index} -> {p1.Index})");
    }

    static void OwnEdge()
    {
        string tn = Src("AITunnelSkill.cs"), pol = Src("AIWayLayer.Policy.cs"), bw = Src("AIBrain.BaseWalls.cs"), ex = Src("AIBrain.Candidates.Explore.cs");
        bool wired = tn.Contains("_initAllowEdge = _allowEdge;")
            && tn.Contains("_initEdgeOk = EdgeOk;")
            && tn.IndexOf("_initAllowEdge = _allowEdge;", StringComparison.Ordinal) < tn.IndexOf("if (policy.OpenOwnEdge)", StringComparison.Ordinal)
            && pol.Contains("bool openOwnEdge = !allowEdge && AIBrain.MoveTrappedEdge(server, player, walk);")
            && pol.Contains("bool startTrapped = AIBrain.MoveTrappedOpen(walk);")
            && bw.Contains("=> sk != null && !sk.UserCommand && AIEdge.AnyPlanActive && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);")
            && !bw.Contains("MoveScriptInCharge")
            && ex.Contains("AITravel.ObserveView(server, player, AIBrain.JudgeViewMoved(me));")
            && ex.Contains("if (AIEdge.AnyPlanActive && digs.Count == 0)")
            && ex.Contains("trappedVerdict = AIWayLayer.Trapped(server, player, look, protectOwnEdge: true, tr: tr, miningDamage: dmg);");
        Program.Check(wired, "MBW-own-edge: _initAllowEdge saved before OpenOwnEdge, MoveTrappedEdge drops MoveScriptInCharge, JudgeDigs checks own-edge trapped");
    }

    static void Wiring()
    {
        string ms = Src("AIBrain.MoveScript.cs"), cb = Src("AIBrain.Candidates.Combat.cs"), ac = Src("AIActions.cs"), nav = Src("AINavigator.cs");
        Program.Check(
            ms.Contains("var close = AIWayLayer.PlacedWallCloser(server, player);")
            && ms.Contains("DigFillRules.KeepPlain(rd.Plan != null ? rd.Plan.TotalEst : -1, way.TotalEst, rd.Plan != null && rd.Plan.partial, way.partial)")
            && !ms.Contains("MoveBaseBand") && !ms.Contains("MoveBaseStop") && !ms.Contains("MoveScriptCloseWall"),
            "MBW-movescript: MoveScript uses PlacedWallCloser and TotalEst/partial KeepPlain with no band or base-stop remnants");
        Program.Check(
            !cb.Contains("WalkBandAt") && !ac.Contains("BandGuard")
            && nav.Contains("AIWayLayer.PlacedWallCloser(server, player)") && !nav.Contains("BasePlanMap"),
            "MBW-clean: Combat, Actions, and Navigator no longer reference band guards or BasePlanMap");
    }
}
