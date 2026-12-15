using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class FollowScriptTests
{
    static readonly MoveRunParams P = MoveRunParams.Default;

    static MoveRunRow FollowRow(string key = "follow:2", bool host = true, bool wayLost = false, float dist = 12f)
        => new MoveRunRow { Kind = "follow", Key = key, ExKey = key, FollowHost = host, Progress = host, WayLost = wayLost, Dist = dist };

    static MoveRunRow BlockerRow(string key = "mine:4,0", float dist = 4f)
        => new MoveRunRow { Kind = "mine", Key = key, ExKey = key, PathBlocker = true, Dist = dist };

    static MoveRunRow GraveRow(string key = "grave:5,0", float dist = 5f)
        => new MoveRunRow { Kind = "grave", Key = key, ExKey = key, OwnGrave = true, Dist = dist };

    static MoveRunRow OreRow(string key = "mine:3,0", float dist = 3f)
        => new MoveRunRow { Kind = "mine", Key = key, ExKey = key, Dist = dist };

    static MoveRunRow HostWaitRow(string key = "wait:host:2")
        => new MoveRunRow { Kind = "wait", Key = key, ExKey = key, HostWatchWait = true };

    static MoveRunRow Ctl(string kind, string key = null)
        => new MoveRunRow { Kind = kind, Key = key ?? kind, ExKey = key ?? kind };

    static MoveRunRow ExitRow(int gx, int gy, int path, int fx, int fy, bool isNew = true, string keyHead = "travel:area:1:")
        => new MoveRunRow
        {
            Kind = "explore",
            Key = $"{keyHead}{gx},{gy}",
            ExKey = MoveRunState.ExKeyOf("explore", "", gx, gy),
            ExitMark = isNew ? AIExploreJudge.ExitNew : AIExploreJudge.ExitKnown,
            Path = path,
            GateSteps = path / 2,
            X = gx,
            Y = gy,
            FX = fx,
            FY = fy,
            HasFrontier = isNew,
            Dist = (float)Math.Sqrt(gx * gx + gy * gy),
        };

    static MoveRunRow DigRow(int tx, int ty, int digMark, bool blind = false, float estSec = 3f)
        => new MoveRunRow
        {
            Kind = "dig",
            Key = $"dig:{tx},{ty}",
            ExKey = $"dig:{tx},{ty}",
            X = tx,
            Y = ty,
            DigMark = digMark,
            DigOut = digMark == AIExploreJudge.DigOut,
            Blind = blind,
            EstSeconds = estSec,
            Dist = (float)Math.Sqrt(tx * tx + ty * ty),
        };

    static MoveRunFacts Facts(float now, float x, float y, bool hostKnown = true, bool hostVisible = false,
        bool hostAlive = true, bool hostNear = false, float hx = 20f, float hy = 0f,
        string hostKey = "follow:2", string hostLabel = "Luminous", string runningKey = "",
        bool runningHostWatch = false, bool runningIsDig = false, int seen = 100)
        => new MoveRunFacts
        {
            Step = GoalKind.Follow,
            Now = now,
            X = x,
            Y = y,
            Hp = 100,
            MaxHp = 100,
            Hunger = 80,
            SeenCells = seen,
            RunningKey = runningKey,
            HostKnown = hostKnown,
            HostVisible = hostVisible,
            HostAlive = hostAlive,
            HostNear = hostNear,
            HostKey = hostKey,
            HostLabel = hostLabel,
            HostX = hx,
            HostY = hy,
            RunningHostWatch = runningHostWatch,
            RunningIsDig = runningIsDig,
        };

    static List<MoveRow> Rows(params MoveRow[] r) => new List<MoveRow>(r);
    static string KeyOf(List<MoveRow> rows, MovePick p) => p.Index < 0 ? "none" : rows[p.Index].Key;

    // the follow step's progress from one look to a later one by the state's own judgement (MoveRunState.FollowProgress), the
    // first look as the anchor and as the nearest line so far
    static bool FollowProgressed(MoveRunFacts first, MoveRunFacts later)
    {
        float line = (float)Math.Sqrt((first.X - first.HostX) * (first.X - first.HostX) + (first.Y - first.HostY) * (first.Y - first.HostY));
        return MoveRunState.FollowProgress(first.X, first.Y, line, line, later.X, later.Y, later.HostX, later.HostY, later.HostKnown, later.HostNear, P, out _, out _);
    }

    public static void Run()
    {
        RegistryAndFollowDigs();
        FarNoDigPathsAndTail();
        FiniteReplanAndVisibleGuard();
        HostIdentityAndWaitKey();
        HostDirectedDigAndOrder();
        ProgressAndCounterexample78();
        GraveAndWiringAst();
    }

    static void RegistryAndFollowDigs()
    {
        bool regOk = MoveStepRules.It.Owns(GoalKind.Follow)
            && StepAreaWiringTests.OwnerOf(GoalKind.Follow) == "move"
            && !MoveRunState.IsDest(GoalKind.Follow)
            && MoveRunState.StepWord(GoalKind.Follow) == "따라가기";

        bool digsOpen = MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, 30f, 50f, false, false, false, false)
            && MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, 50f, 50f, false, false, false, false)
            && MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, 30f, 50f, false, true, true, true);
        bool digsClosed = !MoveStepRules.FollowDigs(false, GoalKind.Follow, true, false, false, 30f, 50f, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Explore, true, false, false, 30f, 50f, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, false, false, false, 30f, 50f, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, true, false, 10f, 50f, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, true, 2f, 50f, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, 50.1f, 50f, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, 30f, 50f, true, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, 30f, 50f, false, true, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, 30f, 50f, false, false, true, false);

        Program.Check(regOk && digsOpen && digsClosed,
            $"FLW-1 registry & FollowDigs boundary: reg={regOk} open={digsOpen} closed={digsClosed}");
    }

    static void FarNoDigPathsAndTail()
    {
        // Path 3: D16 PathBlocker selected at <=50 tiles, skipped at >50 tiles; running CatFollowBlock aborted on 49 -> 51 transition.
        var st3 = new MoveRunState(101);
        var rNear = Rows(BlockerRow("mine:4,0"), Ctl("wait"));
        var pNear = st3.Decide(rNear, Facts(0f, 0f, 0f, hostVisible: false, hx: 49f, hy: 0f), P);
        bool pickedBlockAt49 = pNear.Rule == "M-따라가기막힘뚫기" && KeyOf(rNear, pNear) == "mine:4,0";

        var rCross = Rows(Ctl("continue", "mine:4,0"), Ctl("stop_action", "control:stop:1"), Ctl("wait"));
        var pCross = st3.Decide(rCross, Facts(3f, 0f, 0f, hostVisible: false, hx: 51f, hy: 0f, runningKey: "mine:4,0"), P);
        bool abortedBlockAt51 = pCross.Rule == "M-탐색멈춤" && KeyOf(rCross, pCross) == "control:stop:1";

        var st3b = new MoveRunState(102);
        var rFar = Rows(BlockerRow("mine:4,0"), DigRow(6, 0, AIExploreJudge.DigNew), DigRow(8, 0, 0, blind: true), Ctl("wait"));
        var pFar = st3b.Decide(rFar, Facts(0f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f), P);
        bool farBlocksD16AndDig = pFar.Rule == "M-기다림" && pFar.FollowFarNoDig && pFar.Nothing && pFar.Replan
            && pFar.ReplanReason.StartsWith("따라가기:", StringComparison.Ordinal) && pFar.ReplanReason.Contains("50칸 초과 파기 생략");

        // Path 4: running CatExplore dig (owned and unowned) aborted when host moves 49 -> 51 tiles.
        var st4 = new MoveRunState(103);
        var rDigStart = Rows(DigRow(6, 0, AIExploreJudge.DigNew), Ctl("wait"));
        var pDigStart = st4.Decide(rDigStart, Facts(0f, 0f, 0f, hostVisible: false, hx: 49f, hy: 0f), P);
        bool startedDig49 = pDigStart.Rule == "M-호스트쪽파기" && KeyOf(rDigStart, pDigStart) == "dig:6,0";
        var rDigCross = Rows(Ctl("continue", "dig:6,0"), Ctl("stop_action", "control:stop:2"), Ctl("wait"));
        var pDigCross = st4.Decide(rDigCross, Facts(3f, 0f, 0f, hostVisible: false, hx: 51f, hy: 0f, runningKey: "dig:6,0", runningIsDig: true), P);
        bool abortedOwnDig51 = pDigCross.Rule == "M-탐색멈춤" && KeyOf(rDigCross, pDigCross) == "control:stop:2";

        var st4Unowned = new MoveRunState(104);
        var pUnownedDig51 = st4Unowned.Decide(rDigCross, Facts(0f, 0f, 0f, hostVisible: false, hx: 55f, hy: 0f, runningKey: "dig:6,0", runningIsDig: true), P);
        bool abortedUnownedDig51 = pUnownedDig51.Rule == "M-탐색멈춤" && KeyOf(rDigCross, pUnownedDig51) == "control:stop:2";

        // Open walking exit is allowed at >50 tiles without FollowFarNoDig.
        var stWalk = new MoveRunState(105);
        var rWalkFar = Rows(ExitRow(8, 0, 10, 18, 0, isNew: true), DigRow(4, 0, AIExploreJudge.DigNew), Ctl("wait"));
        var pWalkFar = stWalk.Decide(rWalkFar, Facts(0f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f), P);
        bool farWalkAllowed = pWalkFar.Rule == "M-호스트쪽탐험" && !pWalkFar.FollowFarNoDig && !pWalkFar.Replan;

        // Tail check: when ExploreStep returns null (KnownExitPicks exhausted) yet a known exit remains walkable,
        // M-기다리며걸음 is picked without setting FollowFarNoDig / Nothing / Replan.
        var stTail = new MoveRunState(106);
        stTail.KnownExitPicks = P.KnownExitTries;
        var rTailKnown = Rows(ExitRow(8, 0, 10, 0, 0, isNew: false), DigRow(4, 0, AIExploreJudge.DigNew), Ctl("wait"));
        var pTailKnown = stTail.Decide(rTailKnown, Facts(0f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f), P);
        bool tailWalkNoContradict = pTailKnown.Rule == "M-기다리며걸음"
            && KeyOf(rTailKnown, pTailKnown) == rTailKnown[0].Key
            && !pTailKnown.FollowFarNoDig && !pTailKnown.Nothing && !pTailKnown.Replan;

        // Within 50 tiles (30 tiles): when KnownExitPicks is exhausted yet a known exit remains walkable,
        // M-기다리며걸음 is picked with Nothing=false and Replan=false (no contradictory blocked report).
        var stTail30 = new MoveRunState(108);
        stTail30.KnownExitPicks = P.KnownExitTries;
        var rTail30 = Rows(ExitRow(8, 0, 10, 0, 0, isNew: false), Ctl("wait"));
        var pTail30 = stTail30.Decide(rTail30, Facts(0f, 0f, 0f, hostVisible: false, hx: 30f, hy: 0f), P);
        bool tail30NoContradict = pTail30.Rule == "M-기다리며걸음"
            && KeyOf(rTail30, pTail30) == rTail30[0].Key
            && !pTail30.FollowFarNoDig && !pTail30.Nothing && !pTail30.Replan && string.IsNullOrEmpty(pTail30.ReplanReason);

        // Contrast: when no walkable exit remains at >50 tiles (even if FollowHost is FollowFail-deferred), falls to M-기다림 with FollowFarNoDig=true and Replan=true.
        var stTailStand = new MoveRunState(107);
        var rF = Rows(FollowRow("follow:2", dist: 60f), Ctl("wait"));
        stTailStand.Decide(rF, Facts(0f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f), P);
        stTailStand.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "Luminous이(가) 60칸 밖에 있어 벽을 파지 않음", End = SkillEnd.NoPath }, 1, 1f, P);
        var pTailStand = stTailStand.Decide(rF, Facts(2f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f), P);
        bool tailStandReports = pTailStand.Rule == "M-기다림" && pTailStand.FollowFarNoDig && pTailStand.Nothing && pTailStand.Replan;

        Program.Check(pickedBlockAt49 && abortedBlockAt51 && farBlocksD16AndDig && startedDig49 && abortedOwnDig51 && abortedUnownedDig51
            && farWalkAllowed && tailWalkNoContradict && tail30NoContradict && tailStandReports,
            $"FLW-2 >50 tiles 4-path no-dig & tail: block49={pickedBlockAt49} block51Abort={abortedBlockAt51} farNoDig={farBlocksD16AndDig} dig49={startedDig49} ownDig51={abortedOwnDig51} unownedDig51={abortedUnownedDig51} farWalk={farWalkAllowed} tailKnown={tailWalkNoContradict} tail30={tail30NoContradict} tailStand={tailStandReports}");
    }

    static void FiniteReplanAndVisibleGuard()
    {
        bool CheckFinite240s(string name, Func<float, MoveRunFacts> makeFacts, Func<List<MoveRow>> makeRows)
        {
            var st = new MoveRunState(201);
            var p1 = st.Decide(makeRows(), makeFacts(10f), P);
            if (!p1.Replan || string.IsNullOrEmpty(p1.FollowReportKey)) return false;
            // Apply cancelled before send -> first report must survive on retry 5s later.
            st.CancelPendingReplan();
            var pRetry = st.Decide(makeRows(), makeFacts(15f), P);
            if (!pRetry.Replan || pRetry.FollowReportKey != p1.FollowReportKey) return false;
            // Apply sends report and records key.
            st.MarkFollowReported(pRetry.FollowReportKey);
            // 240s+ elapsed (t=140, t=260, t=380): 0 additional replans.
            var p140 = st.Decide(makeRows(), makeFacts(140f), P);
            var p260 = st.Decide(makeRows(), makeFacts(260f), P);
            var p380 = st.Decide(makeRows(), makeFacts(380f), P);
            return !p140.Replan && !p260.Replan && !p380.Replan;
        }

        bool finUnknown = CheckFinite240s("unknown",
            t => Facts(t, 0f, 0f, hostKnown: false, hostVisible: false, hostAlive: true, hostKey: "", hostLabel: ""),
            () => Rows(Ctl("wait")));
        bool finDown = CheckFinite240s("down",
            t => Facts(t, 0f, 0f, hostKnown: false, hostVisible: true, hostAlive: false, hostKey: "follow:2", hostLabel: "Luminous"),
            () => Rows(Ctl("wait")));
        bool finFarNoDig = CheckFinite240s("far_nodig",
            t => Facts(t, 0f, 0f, hostKnown: true, hostVisible: false, hx: 60f, hy: 0f),
            () => Rows(DigRow(4, 0, AIExploreJudge.DigNew), Ctl("wait")));

        // Visible host 2-fail guard: after 2 failures, Rule 7 stays blocked even after 15s FollowFail expires,
        // and reports only once over 240s+; host moving >= 3 tiles or CatFollowBlock done releases it.
        var stVis = new MoveRunState(202);
        var rVis = Rows(FollowRow("follow:2", dist: 10f), ExitRow(5, 0, 6, 12, 0, isNew: true), Ctl("wait"));
        var pv1 = stVis.Decide(rVis, Facts(0f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        stVis.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "길 막힘", End = SkillEnd.NoPath }, 1, 4f, P);
        // During 1st rest (t=6): waits without entering explore and without reporting yet.
        var pvRest = stVis.Decide(rVis, Facts(6f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        bool firstRestWaits = pv1.Rule == "M-호스트따라가기" && pvRest.Rule == "M-기다림" && !pvRest.Nothing && !pvRest.Replan;
        // After 15s rest (t=20): 2nd try, then fails again -> _followVisibleFails == 2.
        var pv2 = stVis.Decide(rVis, Facts(20f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        stVis.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "길 막힘", End = SkillEnd.NoPath }, 1, 24f, P);
        // After 2nd rest expires (t=45): Rule 7 must NOT retry! Reports once, and stays silent at t=170 and t=300.
        var pvBlocked1 = stVis.Decide(rVis, Facts(45f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        stVis.MarkFollowReported(pvBlocked1.FollowReportKey);
        var pvBlocked170 = stVis.Decide(rVis, Facts(170f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        var pvBlocked300 = stVis.Decide(rVis, Facts(300f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        bool visBlocked240 = pv2.Rule == "M-호스트따라가기"
            && pvBlocked1.Rule == "M-기다림" && pvBlocked1.Nothing && pvBlocked1.Replan && pvBlocked1.ReplanReason.Contains("화면의 호스트")
            && pvBlocked170.Rule == "M-기다림" && !pvBlocked170.Replan
            && pvBlocked300.Rule == "M-기다림" && !pvBlocked300.Replan;
        // Host moves >= 3 tiles (10,0 -> 13.5,0) -> releases visible guard AND WayLost (45s memory) and resumes FollowHost immediately.
        var memMove = new AIWayMemory();
        var meMove = new WayMemoryTests.Me { T = 305f };
        memMove.Note(WayPlace.Choice("follow:2", null), WayReason.Failed, "", new WayEvidence { NoWayEnd = true }, WayNotes.ActOther, "막힘", 300f, 300);
        stVis.Way = memMove;
        var fMoved = Facts(305f, 0f, 0f, hostVisible: true, hx: 13.5f, hy: 0f);
        fMoved.Way = memMove;
        var rVisWayLost = Rows(FollowRow("follow:2", dist: 13.5f, wayLost: true), ExitRow(5, 0, 6, 12, 0, isNew: true), Ctl("wait"));
        var pvMoved = stVis.Decide(rVisWayLost, fMoved, P);
        bool hostMoveReleases = pvMoved.Rule == "M-호스트따라가기"
            && memMove.LastByKey("follow:2", r => r.Ev.NoWayEnd, meMove) == null;

        // ReleaseFollowDefer only releases FollowFail, never EnemyNear.
        var stDef = new MoveRunState(203);
        var rEnemy = Rows(new MoveRunRow { Kind = "mine", Key = "mine:2,0", ExKey = "mine:2,0", EnemyDist = 2f, OneHitEnemy = true }, Ctl("wait"));
        stDef.Decide(rEnemy, Facts(0f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        bool enemyPreserved = stDef.Excluded("mine:2,0", 1f) && !stDef.ReleaseFollowDefer("mine:2,0", 1f) && stDef.Excluded("mine:2,0", 1f);

        // CatFollowBlock done releases FollowFail defer, clears live WayLost memory, and resumes FollowHost immediately even with WayLost=true on row.
        var stBlk = new MoveRunState(204);
        var memBlk = new AIWayMemory();
        stBlk.Way = memBlk;
        var rBlk = Rows(FollowRow("follow:2", dist: 10f), BlockerRow("mine:4,0"), Ctl("wait"));
        var fBlk0 = Facts(0f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f);
        fBlk0.Way = memBlk;
        stBlk.Decide(rBlk, fBlk0, P);
        stBlk.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "막힘", End = SkillEnd.NoPath }, 1, 4f, P);
        memBlk.Note(WayPlace.Choice("follow:2", null), WayReason.Failed, "", new WayEvidence { NoWayEnd = true }, WayNotes.ActOther, "막힘", 4f, 4);
        var fBlk5 = Facts(5f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f);
        fBlk5.Way = memBlk;
        var pbPick = stBlk.Decide(Rows(FollowRow("follow:2", dist: 10f, wayLost: true), BlockerRow("mine:4,0"), Ctl("wait")), fBlk5, P);
        stBlk.NoteEnd(new WalkEnd { RunKey = "mine:4,0", Reason = "완료" }, 0, 8f, P);
        var fBlk9 = Facts(9f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f);
        fBlk9.Way = memBlk;
        var pbResume = stBlk.Decide(Rows(FollowRow("follow:2", dist: 10f, wayLost: true), BlockerRow("mine:4,0"), Ctl("wait")), fBlk9, P);
        bool blockDoneReleases = pbPick.Rule == "M-따라가기막힘뚫기" && !stBlk.Excluded("follow:2", 9f)
            && pbResume.Rule == "M-호스트따라가기"
            && memBlk.LastByKey("follow:2", r => r.Ev.NoWayEnd, new WayMemoryTests.Me { T = 9f }) == null;

        // Pre-existing WayLost=true (no prior FollowFail in this state): host moving >= 3 tiles also unlocks immediately.
        var stPreWL = new MoveRunState(205);
        var rPreWL = Rows(FollowRow("follow:2", dist: 10f, wayLost: true), Ctl("wait"));
        var pPre0 = stPreWL.Decide(rPreWL, Facts(0f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        var pPreMoved = stPreWL.Decide(rPreWL, Facts(2f, 0f, 0f, hostVisible: true, hx: 13.5f, hy: 0f), P);
        bool preWayLostMoveOk = pPre0.Rule == "M-기다림" && pPreMoved.Rule == "M-호스트따라가기";

        Program.Check(finUnknown && finDown && finFarNoDig && firstRestWaits && visBlocked240 && hostMoveReleases && enemyPreserved && blockDoneReleases && preWayLostMoveOk,
            $"FLW-3 finite replan 240s+ & visible guard: unk={finUnknown} down={finDown} far={finFarNoDig} rest1={firstRestWaits} vis240={visBlocked240} moveRel={hostMoveReleases} enemyKeep={enemyPreserved} blkDone={blockDoneReleases} preWLMove={preWayLostMoveOk}");
    }

    static void HostIdentityAndWaitKey()
    {
        // Running AI teammate follow:99 must NOT be continued when HostKey is follow:2 (neither in follow block nor in shared tail when host row is excluded).
        var st = new MoveRunState(301);
        var rMate = Rows(Ctl("continue", "follow:99"), FollowRow("follow:2", host: true), Ctl("wait"));
        var pSwitch = st.Decide(rMate, Facts(0f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f, hostKey: "follow:2", runningKey: "follow:99"), P);
        bool noMateTakeover = pSwitch.Rule == "M-호스트따라가기" && KeyOf(rMate, pSwitch) == "follow:2";

        var stTailMate = new MoveRunState(305);
        var rTailMate = Rows(Ctl("continue", "follow:99"), FollowRow("follow:2", host: true, wayLost: true), Ctl("wait"));
        var pTailMate = stTailMate.Decide(rTailMate, Facts(0f, 0f, 0f, hostVisible: false, hx: 25f, hy: 0f, hostKey: "follow:2", runningKey: "follow:99"), P);
        bool noMateTailCont = pTailMate.Rule == "M-기다림" && KeyOf(rTailMate, pTailMate) == "wait";

        bool waitChoiceSkip = AIWayMemory.ChoiceKindOf("other", "wait") == WayChoiceKind.Skip
            && AIWayMemory.ChoiceKindOf("other", "wait:host:10") == WayChoiceKind.Skip;

        // WayLost on FollowHost row makes it unusable (skips Rule 7, falls through to blocker / explore).
        var stWL = new MoveRunState(302);
        var rWL = Rows(FollowRow("follow:2", host: true, wayLost: true), BlockerRow("mine:4,0"), Ctl("wait"));
        var pWL = stWL.Decide(rWL, Facts(0f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f, hostKey: "follow:2"), P);
        bool wayLostSkipped = pWL.Rule == "M-따라가기막힘뚫기" && KeyOf(rWL, pWL) == "mine:4,0";

        // Down host does not pick FollowHost and reports down reason.
        var stDown = new MoveRunState(303);
        var rDown = Rows(FollowRow("follow:2", host: true), Ctl("wait"));
        var pDown = stDown.Decide(rDown, Facts(0f, 0f, 0f, hostKnown: false, hostVisible: true, hostAlive: false, hostKey: "follow:2", hostLabel: "Luminous"), P);
        bool downBlocked = pDown.Rule == "M-기다림" && pDown.Replan && pDown.ReplanReason.Contains("쓰러져 따라갈 수 없음");

        // HostWatch key separation: WaitSkill ("wait") -> HostWatch(A) ("wait:host:10") -> HostWatch(B) ("wait:host:20")
        // transitions via ApplyNow at motion boundary and Hold mid-motion; same host continues.
        var waitToA_boundary = AIRunGate.Decide("wait", "wait:host:10", 0, true, 1, "wait", atBoundary: true, emergency: false);
        var waitToA_mid = AIRunGate.Decide("wait", "wait:host:10", 0, true, 1, "wait", atBoundary: false, emergency: false);
        var aToB_boundary = AIRunGate.Decide("wait", "wait:host:20", 0, true, 2, "wait:host:10", atBoundary: true, emergency: false);
        var aToB_mid = AIRunGate.Decide("wait", "wait:host:20", 0, true, 2, "wait:host:10", atBoundary: false, emergency: false);
        var aToA_same = AIRunGate.Decide("wait", "wait:host:10", 0, true, 2, "wait:host:10", atBoundary: false, emergency: false);
        bool gateOk = waitToA_boundary == AnswerOutcome.ApplyNow
            && waitToA_mid == AnswerOutcome.Hold
            && aToB_boundary == AnswerOutcome.ApplyNow
            && aToB_mid == AnswerOutcome.Hold
            && aToA_same == AnswerOutcome.Continue;

        // Near host picks HostWatchWait row and keeps RunningHostWatch.
        var stNear = new MoveRunState(304);
        var rNear = Rows(HostWaitRow("wait:host:10"), Ctl("wait"));
        var pNear1 = stNear.Decide(rNear, Facts(0f, 0f, 0f, hostVisible: true, hostNear: true, hx: 1.5f, hy: 0f, hostKey: "follow:10"), P);
        var rNearCont = Rows(Ctl("continue", "wait:host:10"), HostWaitRow("wait:host:10"));
        var pNear2 = stNear.Decide(rNearCont, Facts(2f, 0f, 0f, hostVisible: true, hostNear: true, hx: 1.5f, hy: 0f, hostKey: "follow:10", runningKey: "wait:host:10", runningHostWatch: true), P);
        bool nearWatchOk = pNear1.Rule == "M-호스트곁대기" && KeyOf(rNear, pNear1) == "wait:host:10"
            && pNear2.Rule == "M-호스트곁대기계속" && KeyOf(rNearCont, pNear2) == "wait:host:10";

        Program.Check(noMateTakeover && noMateTailCont && waitChoiceSkip && wayLostSkipped && downBlocked && gateOk && nearWatchOk,
            $"FLW-4 identity & wait:host key: noMate={noMateTakeover} noMateTail={noMateTailCont} waitSkip={waitChoiceSkip} wayLost={wayLostSkipped} down={downBlocked} gate={gateOk} nearWatch={nearWatchOk}");
    }

    static void HostDirectedDigAndOrder()
    {
        // 3 candidates: 2 cheap opposite-side 1-wall digs (-5,0) & (-6,0) + 1 host-side 2-wall dig (12,0) toward host (20,0).
        // AIExploreJudge.Pick with toward must keep (12,0) before cutting to DigChoices=2.
        var digs = new List<AIExploreJudge.Dig>
        {
            new AIExploreJudge.Dig { Target = new AITravelRules.Cell(-5, 0), Walls = 1, Steps = 5, New = true },
            new AIExploreJudge.Dig { Target = new AITravelRules.Cell(-6, 0), Walls = 1, Steps = 6, New = true },
            new AIExploreJudge.Dig { Target = new AITravelRules.Cell(12, 0), Walls = 2, Steps = 12, New = true },
        };
        var pickedDefault = AIExploreJudge.Pick(digs, wayOut: false, walkNew: false);
        var pickedToward = AIExploreJudge.Pick(digs, wayOut: false, walkNew: false, toward: (20, 0));
        bool judgeOrderOk = pickedDefault.Count == 2 && pickedDefault[0].Target.X == -5
            && pickedToward.Count == 2 && pickedToward[0].Target.X == 12;

        // MoveRunState selects M-호스트쪽파기 for the host-directed observed dig.
        var stDir = new MoveRunState(401);
        var rDir = Rows(DigRow(-5, 0, AIExploreJudge.DigNew), DigRow(12, 0, AIExploreJudge.DigNew), Ctl("wait"));
        var pDir = stDir.Decide(rDir, Facts(0f, 0f, 0f, hostVisible: false, hx: 20f, hy: 0f), P);
        bool pickHostDig = pDir.Rule == "M-호스트쪽파기" && KeyOf(rDir, pDir) == "dig:12,0";

        // Mixed observed digNew vs closer blind dig: observed digNew MUST win over blind.
        var stMix1 = new MoveRunState(402);
        var rMix1 = Rows(DigRow(18, 0, 0, blind: true), DigRow(10, 0, AIExploreJudge.DigNew, blind: false), Ctl("wait"));
        var pMix1 = stMix1.Decide(rMix1, Facts(0f, 0f, 0f, hostVisible: false, hx: 20f, hy: 0f), P);
        bool digNewBeatsBlind = pMix1.Rule == "M-호스트쪽파기" && KeyOf(rMix1, pMix1) == "dig:10,0";

        // Mixed observed digOut vs closer blind dig (no digNew): observed digOut MUST win over blind.
        var stMix2 = new MoveRunState(403);
        var rMix2 = Rows(DigRow(18, 0, 0, blind: true), DigRow(10, 0, AIExploreJudge.DigOut, blind: false), Ctl("wait"));
        var pMix2 = stMix2.Decide(rMix2, Facts(0f, 0f, 0f, hostVisible: false, hx: 20f, hy: 0f), P);
        bool digOutBeatsBlind = pMix2.Rule == "M-호스트쪽파기" && KeyOf(rMix2, pMix2) == "dig:10,0";

        // Blind only: picks nearer blind dig as M-못본곳파기.
        var stBlind = new MoveRunState(404);
        var rBlind = Rows(DigRow(-10, 0, 0, blind: true), DigRow(15, 0, 0, blind: true), Ctl("wait"));
        var pBlind = stBlind.Decide(rBlind, Facts(0f, 0f, 0f, hostVisible: false, hx: 20f, hy: 0f), P);
        bool blindNearer = pBlind.Rule == "M-못본곳파기" && KeyOf(rBlind, pBlind) == "dig:15,0";

        // EndNote SideNone & NavFail(2x) must NOT set PreferDig when Follow has visible host or >50-tile host.
        bool EndNoteBlocksPreferDig(bool visible, float hx)
        {
            var stE = new MoveRunState(405);
            var rE = Rows(ExitRow(5, 0, 6, 12, 0, isNew: true), Ctl("wait"));
            stE.Decide(rE, Facts(0f, 0f, 0f, hostVisible: false, hx: 30f, hy: 0f), P); // commits travel:area:1:5,0
            stE.Take(new WalkEnd { Status = WalkEndStatus.Halted, Halt = MoveHalt.SideNone, HaltId = "h1", RunKey = "travel:area:1:5,0", At = (0, 0), Time = 1f }, 1f, P);
            stE.Take(new WalkEnd { Status = WalkEndStatus.Halted, Halt = MoveHalt.NavFail, HaltId = "h2", RunKey = "travel:area:1:5,0", At = (0, 0), Time = 2f }, 2f, P);
            stE.Take(new WalkEnd { Status = WalkEndStatus.Halted, Halt = MoveHalt.NavFail, HaltId = "h3", RunKey = "travel:area:1:5,0", At = (0, 0), Time = 3f }, 3f, P);
            stE.Decide(Rows(Ctl("wait")), Facts(4f, 0f, 0f, hostVisible: visible, hx: hx, hy: 0f), P);
            return !stE.PreferDig;
        }
        bool noPreferDigVis = EndNoteBlocksPreferDig(true, 10f);
        bool noPreferDigFar = EndNoteBlocksPreferDig(false, 60f);

        Program.Check(judgeOrderOk && pickHostDig && digNewBeatsBlind && digOutBeatsBlind && blindNearer && noPreferDigVis && noPreferDigFar,
            $"FLW-5 host-directed dig & priority: judge={judgeOrderOk} hostDig={pickHostDig} new>blind={digNewBeatsBlind} out>blind={digOutBeatsBlind} blind={blindNearer} noPrefVis={noPreferDigVis} noPrefFar={noPreferDigFar}");
    }

    static void ProgressAndCounterexample78()
    {
        // Case 1: HostNear wait for 200s -> StallSteps == 0, Replan == false, Progress == true.
        var stNear = new MoveRunState(501);
        var fNear0 = Facts(0f, 0f, 0f, hostVisible: true, hostNear: true, hx: 1.5f, hy: 0f);
        stNear.Decide(Rows(HostWaitRow("wait:host:2")), fNear0, P);
        bool nearOk = true;
        for (int t = 10; t <= 220; t += 10)
        {
            var ft = Facts(t, 0f, 0f, hostVisible: true, hostNear: true, hx: 1.5f, hy: 0f);
            var pk = stNear.Decide(Rows(HostWaitRow("wait:host:2")), ft, P);
            if (stNear.StallSteps != 0 || pk.Replan || stNear.NewProgressAt != t || !FollowProgressed(fNear0, ft)) nearOk = false;
        }
        nearOk = nearOk && Math.Abs(stNear.NewProgressAt - 220f) < 0.01f;

        // Case 2: 2/2 same-speed tracking (AI +2, Host +2 every 5s) -> progress every 3rd tick, no stall over 200s, matches public Progress.
        var st22 = new MoveRunState(502);
        var f22_0 = Facts(0f, 0f, 0f, hostVisible: true, hx: 20f, hy: 0f);
        st22.Decide(Rows(FollowRow(), Ctl("wait")), f22_0, P);
        bool ok22 = true;
        float prevNew22 = 0f;
        for (int step = 1; step <= 40; step++)
        {
            float t = step * 5f;
            var ft = Facts(t, step * 2f, 0f, hostVisible: true, hx: 20f + step * 2f, hy: 0f, runningKey: "follow:2");
            var pk = st22.Decide(Rows(Ctl("continue", "follow:2"), Ctl("wait")), ft, P);
            if (step == 3)
                ok22 &= st22.NewProgressAt == t && FollowProgressed(f22_0, ft);
            if (pk.Replan) ok22 = false;
            prevNew22 = st22.NewProgressAt;
        }
        ok22 &= prevNew22 >= 180f;

        // Case 3: 2/3 slowly drifting apart (AI +2, Host +3 every 5s) -> no progress, matches public Progress == false, stalls and replans.
        var st23 = new MoveRunState(503);
        var f23_0 = Facts(0f, 0f, 0f, hostVisible: true, hx: 20f, hy: 0f);
        st23.Decide(Rows(FollowRow(), Ctl("wait")), f23_0, P);
        bool replanned23 = false, prog23Match = true;
        for (int step = 1; step <= 40; step++)
        {
            float t = step * 5f;
            var ft = Facts(t, step * 2f, 0f, hostVisible: true, hx: 20f + step * 3f, hy: 0f, runningKey: "follow:2");
            if (step >= 3 && FollowProgressed(f23_0, ft)) prog23Match = false;
            var pk = st23.Decide(Rows(Ctl("continue", "follow:2"), Ctl("wait")), ft, P);
            if (pk.Replan && pk.ReplanReason.Contains("진척 없이")) replanned23 = true;
        }
        bool ok23 = prog23Match && st23.NewProgressAt == 0f && replanned23;

        // Case 4: 7/8 counterexample (AI +7, Host +8 every 10s; dist 20 -> 21 -> 22 -> 23 -> 24...) ->
        // cumulative distance against anchor exceeds ArriveGainTiles on tick 3, so progress stops at t=20 and stall reports.
        var st78 = new MoveRunState(504);
        var f78_0 = Facts(0f, 0f, 0f, hostVisible: true, hx: 20f, hy: 0f);
        st78.Decide(Rows(FollowRow(), Ctl("wait")), f78_0, P);
        bool prog78Match = true, replanned78 = false;
        for (int step = 1; step <= 22; step++)
        {
            float t = step * 10f;
            var ft = Facts(t, step * 7f, 0f, hostVisible: true, hx: 20f + step * 8f, hy: 0f, runningKey: "follow:2");
            bool pub = FollowProgressed(f78_0, ft);
            if (step <= 2 && !pub) prog78Match = false;
            if (step >= 3 && pub) prog78Match = false;
            var pk = st78.Decide(Rows(Ctl("continue", "follow:2"), Ctl("wait")), ft, P);
            if (pk.Replan && pk.ReplanReason.Contains("진척 없이")) replanned78 = true;
        }
        bool ok78 = prog78Match && Math.Abs(st78.NewProgressAt - 20f) < 0.01f && replanned78;

        // Case 5: Stationary AI while host approaches (dist 20 -> 17 -> 14) -> progress accepted & matches public Progress.
        var stApp = new MoveRunState(505);
        var fApp0 = Facts(0f, 0f, 0f, hostVisible: true, hx: 20f, hy: 0f);
        stApp.Decide(Rows(FollowRow(), Ctl("wait")), fApp0, P);
        var fApp1 = Facts(5f, 0f, 0f, hostVisible: true, hx: 17f, hy: 0f, runningKey: "follow:2");
        stApp.Decide(Rows(Ctl("continue", "follow:2"), Ctl("wait")), fApp1, P);
        bool okApp = Math.Abs(stApp.NewProgressAt - 5f) < 0.01f && FollowProgressed(fApp0, fApp1);

        // DeferCommit preserves CatFollow, CatFollowBlock, CatFollowGrave when a fled spot is deferred.
        bool PreservesOnFled(MoveRunRow startRow, string expectCat)
        {
            var stF = new MoveRunState(506);
            var mem = new AIWayMemory();
            stF.Way = mem;
            var f0 = Facts(0f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f);
            f0.Way = mem;
            stF.Decide(Rows(startRow, Ctl("wait")), f0, P);
            if (stF.CommitCat != expectCat) return false;
            mem.NoteFled(new CombatReleased { Fled = true, FlightX = 5f, FlightY = 0f, FlightKind = CombatFleeCause.Boss, Why = CombatReleaseWhy.Escaped, At = 1f }, FightSpotParams.Default, 1);
            var f1 = Facts(2f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f, runningKey: startRow.Key);
            f1.Way = mem;
            stF.Decide(Rows(Ctl("continue", startRow.Key), Ctl("wait")), f1, P);
            return stF.CommitCat == expectCat && stF.CommitRunKey == startRow.Key;
        }
        bool deferPreserved = PreservesOnFled(FollowRow("follow:2"), MoveRunState.CatFollow)
            && PreservesOnFled(BlockerRow("mine:4,0"), MoveRunState.CatFollowBlock)
            && PreservesOnFled(GraveRow("grave:5,0"), MoveRunState.CatFollowGrave);

        // CatFollowBlock running > StallSeconds (35s) is NOT dropped by self-recovery and keeps M-따라가기막힘뚫기계속.
        var stBlkHold = new MoveRunState(507);
        stBlkHold.Decide(Rows(BlockerRow("mine:4,0"), Ctl("wait")), Facts(0f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        var pBlk35 = stBlkHold.Decide(Rows(Ctl("continue", "mine:4,0"), Ctl("wait")), Facts(35f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f, runningKey: "mine:4,0"), P);
        bool blkProtected = pBlk35.Rule == "M-따라가기막힘뚫기계속" && stBlkHold.CommitCat == MoveRunState.CatFollowBlock && stBlkHold.StallSteps == 0;

        Program.Check(nearOk && ok22 && ok23 && ok78 && okApp && deferPreserved && blkProtected,
            $"FLW-6 progress 4-cases & 7/8 & protection: near200={nearOk} track22={ok22} drift23={ok23} counter78={ok78} approach={okApp} deferKeep={deferPreserved} blk35s={blkProtected}");
    }

    // The tick scene supplies the actual terminal key and failure facts of the followed host.
    internal static bool RestAfterFailedTick(WalkEnd end, float at)
    {
        if (end.Status != WalkEndStatus.Failed || end.End != SkillEnd.NoPath) return false;
        var state = new MoveRunState(604);
        var rows = Rows(FollowRow(dist: 10f), Ctl("wait"));
        MoveRunPick Pick(float now) => state.Decide(rows, Facts(now, 0, 0, hostVisible: true, hx: 10), P);
        var start = Pick(0f);
        state.NoteEnd(end, 1, at, P);
        var resting = Pick(at + 14.99f);
        var resumed = Pick(at + 15f);
        return start.Rule == "M-호스트따라가기" && KeyOf(rows, start) == end.RunKey
            && resting.Rule == "M-기다림" && !resting.Replan && !resting.Nothing
            && resumed.Rule == "M-호스트따라가기" && KeyOf(rows, resumed) == end.RunKey && !resumed.Replan;
    }

    static void GraveAndWiringAst()
    {
        // Visible own grave opened when safe, continued until done, skipped when Careful or OneHitNear; ordinary ore never picked.
        var stG = new MoveRunState(601);
        var rG = Rows(GraveRow("grave:5,0"), FollowRow("follow:2"), OreRow("mine:3,0"), Ctl("wait"));
        var pG1 = stG.Decide(rG, Facts(0f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f), P);
        var rGCont = Rows(Ctl("continue", "grave:5,0"), FollowRow("follow:2"), Ctl("wait"));
        var pG2 = stG.Decide(rGCont, Facts(2f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f, runningKey: "grave:5,0"), P);
        var stDanger = new MoveRunState(602);
        var fDanger = Facts(0f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f);
        fDanger.OneHitNear = true;
        var pDanger = stDanger.Decide(rG, fDanger, P);
        var stOre = new MoveRunState(603);
        var rOreOnly = Rows(OreRow("mine:3,0"), Ctl("wait"));
        var pOre = stOre.Decide(rOreOnly, Facts(0f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f), P);
        bool graveAndNoOre = pG1.Rule == "M-내무덤열기" && KeyOf(rG, pG1) == "grave:5,0"
            && pG2.Rule == "M-내무덤열기계속"
            && pDanger.Rule == "M-호스트따라가기"
            && pOre.Rule == "M-기다림";

        // AST checks on Brain/Skill wiring.
        var msTree = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var pickSafe = RoslynRules.FindMethod(msTree, "MoveScriptPickSafe");
        int pickSafeReturnFalse = pickSafe.DescendantNodes().OfType<ReturnStatementSyntax>()
            .Count(r => r.Expression is LiteralExpressionSyntax lit && lit.Kind() == SyntaxKind.FalseLiteralExpression);
        bool pickSafeSnapshot = pickSafeReturnFalse == 0
            && RoslynRules.HasCall(pickSafe, "SaveCommit")
            && RoslynRules.HasCall(pickSafe, "RestoreCommit")
            && RoslynRules.HasCall(pickSafe, "CancelPendingReplan");

        var msPick = RoslynRules.FindMethod(msTree, "MoveScriptPick");
        bool singleSourceHost = !RoslynRules.HasCall(msPick, "AITeammates.Visible")
            && !RoslynRules.HasCall(msPick, "ResolveFollowHost")
            && RoslynRules.HasMemberAccess(msPick, "prepared.FollowHost")
            && RoslynRules.HasMemberAccess(msPick, "hw.Target")
            && msPick.ToFullString().Contains("bool followStep = moveStep == GoalKind.Follow;");

        var msFollowDigs = RoslynRules.FindMethod(msTree, "MoveScriptFollowDigs");
        bool directBlockerMatch = RoslynRules.HasMemberAccess(msFollowDigs, "S._pathBlockers")
            && RoslynRules.HasCall(msFollowDigs, "AIFieldChoices.BlockerKind")
            && RoslynRules.HasCall(msFollowDigs, "AIFieldChoices.BlockerIndex")
            && RoslynRules.HasCall(msFollowDigs, "MoveStepRules.FollowDigs")
            && msFollowDigs.ToFullString().Contains("fs.Key == host.Key");

        var tunnelTree = RoslynRules.Parse("AITunnelSkill.cs");
        string tunnelText = tunnelTree.ToFullString();
        var tunnelNextStep = RoslynRules.FindMethod(tunnelTree, "NextStep");
        bool tunnelGuardsOk = tunnelText.Contains("public override bool IsDigTunnel => !IsFastWalk && !WalkOnly;")
            && tunnelText.Contains("public void HaltNewDig(")
            && RoslynRules.OrderOk(tunnelNextStep,
                n => n.ToFullString().IndexOf("if (NoNewDig)", StringComparison.Ordinal),
                n => n.ToFullString().IndexOf("new MineSkill(", StringComparison.Ordinal));

        var choicesMemTree = RoslynRules.Parse(Path.Combine("Core", "AIWayMemory.Choices.cs"));
        var choiceKindMethod = RoslynRules.FindMethod(choicesMemTree, "ChoiceKindOf");
        bool choicesWaitKey = RoslynRules.HasCall(choiceKindMethod, "WayNotes.IsWaitKey");

        var msApply = RoslynRules.FindMethod(msTree, "MoveScriptApply");
        bool applyMarksReport = RoslynRules.OrderOk(msApply,
            n => RoslynRules.CallSpan(n, "EventRecord.ReplanMoveScriptStall"),
            n => RoslynRules.CallSpan(n, "AIPlanner.RequestReplan"),
            n => RoslynRules.CallSpan(n, "MarkFollowReported"));
        var dropBeforeApply = msApply.DescendantNodes().OfType<IfStatementSyntax>()
            .Where(i => RoslynRules.HasIdentifier(i.Condition, "Revision") || RoslynRules.HasIdentifier(i.Condition, "StepScriptBlockedByCombat"))
            .Where(i => i.SpanStart < RoslynRules.CallSpan(msApply, "AIPlanner.RequestReplan"))
            .Where(i => RoslynRules.HasIdentifier(i.Statement, "CancelPendingReplan")
                && RoslynRules.HasCall(i.Statement, "ClearUnappliedCommit")
                && i.Statement.DescendantNodes().OfType<ReturnStatementSyntax>().Any()).ToList();
        bool cancelOnChange = dropBeforeApply.Any(i => RoslynRules.HasIdentifier(i.Condition, "Revision"))
            && dropBeforeApply.Any(i => RoslynRules.HasIdentifier(i.Condition, "StepScriptBlockedByCombat"));

        var decTree = RoslynRules.Parse("AIDecisions.cs");
        var hwClass = decTree.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "HostWatchSkill");
        string hwText = hwClass.ToFullString();
        bool hostWatchKey = hwText.Contains("\"wait:host:\" + host.Index") && hwText.Contains("internal Entity Target => _host;");

        var memTree = RoslynRules.Parse("AIWayLayer.Memory.cs");
        var memDone = RoslynRules.FindMethod(memTree, "Done");
        bool memWaitPrefix = RoslynRules.HasCall(memDone, "WayNotes.IsWaitKey");

        var stepTree = RoslynRules.Parse("AIBrain.StepScript.cs");
        bool suppressFollowAfterBuild = stepTree.ToFullString().Contains("SuppressAfterBuildCheck = () => Goal.kind == GoalKind.Follow");
        var ended = RoslynRules.FindMethod(RoslynRules.Parse("AIBrain.cs"), "OnSkillEnded");
        var moveEnded = RoslynRules.FindMethod(msTree, "MoveScriptEnded");
        bool scriptEnd = RoslynRules.OrderOk(ended,
                n => RoslynRules.CallSpan(n, "AIWayLayer.Ended"),
                n => RoslynRules.CallSpan(n, "StepScriptEnded"),
                n => RoslynRules.CallSpan(n, "ConsumeSuppressGuardEndCall"))
            && RoslynRules.HasIdentifier(stepTree, "MoveScriptEnded")
            && RoslynRules.HasCall(moveEnded, "AIWayLayer.EndOf") && RoslynRules.HasCall(moveEnded, "run.St.NoteEnd");

        Program.Check(graveAndNoOre && scriptEnd && pickSafeSnapshot && singleSourceHost && directBlockerMatch && tunnelGuardsOk && choicesWaitKey && applyMarksReport && cancelOnChange && hostWatchKey && memWaitPrefix && suppressFollowAfterBuild,
            $"FLW-7 grave & wiring AST: grave={graveAndNoOre} ended={scriptEnd} safe={pickSafeSnapshot} host={singleSourceHost} blocker={directBlockerMatch} tunnel={tunnelGuardsOk} chWait={choicesWaitKey} apply={applyMarksReport} cancel={cancelOnChange} hwKey={hostWatchKey} memWait={memWaitPrefix} sup={suppressFollowAfterBuild}");
    }
}
