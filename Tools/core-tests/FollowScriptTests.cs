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

    static MoveRunRow DestRow(int tx, int ty, int steps = 10, int walls = 0)
        => new MoveRunRow
        {
            Kind = "dig",
            Key = $"dig:{tx},{ty}",
            ExKey = $"dig:{tx},{ty}",
            X = tx,
            Y = ty,
            Dest = true,
            Progress = true,
            DestSteps = steps,
            DestWalls = walls,
            Dist = (float)Math.Sqrt(tx * tx + ty * ty),
        };

    static MoveRunFacts Facts(float now, float x, float y, bool hostKnown = true, bool hostVisible = false,
        bool hostAlive = true, bool hostNear = false, float hx = 20f, float hy = 0f,
        string hostKey = "follow:2", string hostLabel = "Luminous", string runningKey = "",
        bool runningHostWatch = false, int seen = 100)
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
            HasDest = hostKnown && !hostNear,
            DestX = hx,
            DestY = hy,
            DestLabel = hostLabel,
            HostKnown = hostKnown,
            HostVisible = hostVisible,
            HostAlive = hostAlive,
            HostNear = hostNear,
            HostKey = hostKey,
            HostLabel = hostLabel,
            HostX = hx,
            HostY = hy,
            RunningHostWatch = runningHostWatch,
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
        SharedDestApproachAndTail();
        FiniteReplanAndVisibleGuard();
        HostIdentityAndWaitKey();
        HostDirectedDigAndOrder();
        ProgressAndCounterexample78();
        GraveAndWiringAst();
        MovingFollowDestResetsAndTransitions();
        CoopFollowDangerAndHostStill();
        FollowFledDetours();
        FollowExploreGate();
        CoopMultiHumanHostStill();
        LeaderBossHuntFollowStand();
        PeerGraveWaitRules();
        FollowOwnGraveHazardAndDeferCommit();
    }

    static void RegistryAndFollowDigs()
    {
        bool regOk = MoveStepRules.It.Owns(GoalKind.Follow)
            && StepAreaWiringTests.OwnerOf(GoalKind.Follow) == "move"
            && !MoveRunState.IsDest(GoalKind.Follow)
            && MoveRunState.StepWord(GoalKind.Follow) == "따라가기";

        bool digsOpen = MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, false, false, false, false)
            && MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, true, true, true, true);
        bool digsClosed = !MoveStepRules.FollowDigs(false, GoalKind.Follow, true, false, false, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Explore, true, false, false, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, false, false, false, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, true, false, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, true, false, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, true, false, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, false, true, false, false)
            && !MoveStepRules.FollowDigs(true, GoalKind.Follow, true, false, false, false, false, true, false);

        Program.Check(regOk && digsOpen && digsClosed,
            $"FLW-1 registry & FollowDigs boundary: reg={regOk} open={digsOpen} closed={digsClosed}");
    }

    static void SharedDestApproachAndTail()
    {
        // Far (80 tiles) off-screen follow picks shared Dest row via M-목적지로.
        var stDest = new MoveRunState(101);
        var rDest = Rows(DestRow(80, 0, steps: 20, walls: 2), Ctl("wait"));
        var pDest = stDest.Decide(rDest, Facts(0f, 0f, 0f, hostVisible: false, hx: 80f, hy: 0f), P);
        bool pickedDest80 = pDest.Rule == "M-목적지로" && KeyOf(rDest, pDest) == "dig:80,0" && !pDest.Replan;

        // Dest row exceeding BreakMaxWalls (4) yields to an in-fence new exit first (DestStateKind.Held).
        var stHeld = new MoveRunState(102);
        var rHeld = Rows(DestRow(80, 0, steps: 25, walls: 6), ExitRow(8, 0, 10, 18, 0, isNew: true), Ctl("wait"));
        var pHeld = stHeld.Decide(rHeld, Facts(0f, 0f, 0f, hostVisible: false, hx: 80f, hy: 0f), P);
        bool heldForExit = pHeld.Rule == "M-목적지쪽탐험" && pHeld.DestState != null && pHeld.DestState.Kind == DestStateKind.Held;

        // Without Dest row at 80 tiles: uses 16-tile fence, allows >50-tile digs and fence fallback.
        var stDig = new MoveRunState(103);
        var rDig80 = Rows(DigRow(6, 0, AIExploreJudge.DigNew), Ctl("wait"));
        var pDig80 = stDig.Decide(rDig80, Facts(0f, 0f, 0f, hostVisible: false, hx: 80f, hy: 0f), P);
        bool dig80Allowed = pDig80.Rule == "M-목적지쪽파기" && KeyOf(rDig80, pDig80) == "dig:6,0" && !pDig80.Replan;

        var stFence = new MoveRunState(104);
        // Host at (80,0), body at (0,0) -> nearest=80, fence limit=96. Exit (-30,0) has dist=110 (>96, fenced); exit (10,0) is in fence.
        var rFence = Rows(ExitRow(-30, 0, 8, -30, 0, isNew: true), ExitRow(10, 0, 14, 15, 0, isNew: true), Ctl("wait"));
        var pFence = stFence.Decide(rFence, Facts(0f, 0f, 0f, hostVisible: false, hx: 80f, hy: 0f), P);
        bool fencePrefersIn = pFence.Rule == "M-목적지쪽탐험" && KeyOf(rFence, pFence) == "travel:area:1:10,0";

        // When only an outside-fence exit exists, fence fallback picks it.
        var stFb = new MoveRunState(105);
        var rFb = Rows(ExitRow(-30, 0, 8, -30, 0, isNew: true), Ctl("wait"));
        var pFb = stFb.Decide(rFb, Facts(0f, 0f, 0f, hostVisible: false, hx: 80f, hy: 0f), P);
        bool fenceFallbackOk = pFb.Rule == "M-목적지쪽탐험" && KeyOf(rFb, pFb) == "travel:area:1:-30,0";

        // Beyond 50 tiles: PathBlocker and blind digs are allowed without 50-tile cutoff.
        var stBlk60 = new MoveRunState(106);
        var rBlk60 = Rows(BlockerRow("mine:4,0"), Ctl("wait"));
        var pBlk60 = stBlk60.Decide(rBlk60, Facts(0f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f), P);
        bool blk60Allowed = pBlk60.Rule == "M-따라가기막힘뚫기" && KeyOf(rBlk60, pBlk60) == "mine:4,0";

        var stBlind80 = new MoveRunState(107);
        var rBlind80 = Rows(DigRow(8, 0, 0, blind: true), Ctl("wait"));
        var pBlind80 = stBlind80.Decide(rBlind80, Facts(0f, 0f, 0f, hostVisible: false, hx: 80f, hy: 0f), P);
        bool blind80Allowed = pBlind80.Rule == "M-못본곳파기" && KeyOf(rBlind80, pBlind80) == "dig:8,0";

        // Exhausted KnownExitPicks with walkable known exit still uses M-기다리며걸음 without Nothing/Replan.
        var stTail = new MoveRunState(108);
        stTail.KnownExitPicks = P.KnownExitTries;
        var rTail = Rows(ExitRow(8, 0, 10, 0, 0, isNew: false), Ctl("wait"));
        var pTail = stTail.Decide(rTail, Facts(0f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f), P);
        bool tailKnownOk = pTail.Rule == "M-기다리며걸음" && KeyOf(rTail, pTail) == rTail[0].Key
            && !pTail.Nothing && !pTail.Replan && string.IsNullOrEmpty(pTail.ReplanReason);

        Program.Check(pickedDest80 && heldForExit && dig80Allowed && fencePrefersIn && fenceFallbackOk && blk60Allowed && blind80Allowed && tailKnownOk,
            $"FLW-2 shared dest approach & tail: dest80={pickedDest80} held={heldForExit} dig80={dig80Allowed} fence={fencePrefersIn} fb={fenceFallbackOk} blk60={blk60Allowed} blind80={blind80Allowed} tailKnown={tailKnownOk}");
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

        // 80-tile no_way: finite 1 report over 240s+ and never records permanent WayReason.NoPath on a moving target tile.
        var memNoWay = new AIWayMemory();
        var stNoWay = new MoveRunState(2011) { Way = memNoWay };
        MoveRunFacts NoWayFacts(float t)
        {
            var fn = Facts(t, 0f, 0f, hostKnown: true, hostVisible: false, hx: 80f, hy: 0f);
            fn.Way = memNoWay;
            fn.DestJudged = true;
            return fn;
        }
        var pnw1 = stNoWay.Decide(Rows(Ctl("wait")), NoWayFacts(10f), P);
        stNoWay.MarkFollowReported(pnw1.FollowReportKey);
        var pnw260 = stNoWay.Decide(Rows(Ctl("wait")), NoWayFacts(260f), P);
        bool finNoWay = pnw1.Replan && pnw1.FollowReportKey == "follow:2|no_way" && !pnw1.NoPathJudged
            && !pnw260.Replan && memNoWay.Facts(WayPlace.Tile(80, 0), new WayMemoryTests.Me { T = 260f }).Count == 0;

        // Visible host 2-fail guard: after 1st failure waits 15s; after 2nd failure falls through to shared dest (ExitRow/DestRow)
        // when available, and reports visible_blocked once over 240s+ when no fallback candidate exists.
        var stVisFb = new MoveRunState(2020);
        var rVisFb = Rows(FollowRow("follow:2", dist: 10f), ExitRow(5, 0, 6, 12, 0, isNew: true), Ctl("wait"));
        var pvf1 = stVisFb.Decide(rVisFb, Facts(0f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        stVisFb.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "길 막힘", End = SkillEnd.NoPath }, 1, 4f, P);
        var pvfRest = stVisFb.Decide(rVisFb, Facts(6f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        bool firstRestWaits = pvf1.Rule == "M-호스트따라가기" && pvfRest.Rule == "M-기다림" && !pvfRest.Nothing && !pvfRest.Replan;
        var pvf2 = stVisFb.Decide(rVisFb, Facts(20f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        stVisFb.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "길 막힘", End = SkillEnd.NoPath }, 1, 24f, P);
        var pvfFallback = stVisFb.Decide(rVisFb, Facts(45f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        var pvfDest = stVisFb.Decide(Rows(FollowRow("follow:2", dist: 10f), DestRow(10, 0, steps: 12, walls: 1), Ctl("wait")),
            Facts(46f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        bool visFallsToSharedDest = pvf2.Rule == "M-호스트따라가기"
            && pvfFallback.Rule == "M-목적지쪽탐험" && !pvfFallback.Replan
            && pvfDest.Rule == "M-목적지로" && !pvfDest.Replan;

        var stVis = new MoveRunState(202);
        var rVisNoFb = Rows(FollowRow("follow:2", dist: 10f), Ctl("wait"));
        stVis.Decide(rVisNoFb, Facts(0f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        stVis.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "길 막힘", End = SkillEnd.NoPath }, 1, 4f, P);
        stVis.Decide(rVisNoFb, Facts(20f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        stVis.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "길 막힘", End = SkillEnd.NoPath }, 1, 24f, P);
        var pvBlocked1 = stVis.Decide(rVisNoFb, Facts(45f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        stVis.MarkFollowReported(pvBlocked1.FollowReportKey);
        var pvBlocked170 = stVis.Decide(rVisNoFb, Facts(170f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        var pvBlocked300 = stVis.Decide(rVisNoFb, Facts(300f, 0f, 0f, hostVisible: true, hx: 10f, hy: 0f), P);
        bool visBlocked240 = pvBlocked1.Rule == "M-기다림" && pvBlocked1.Nothing && pvBlocked1.Replan && pvBlocked1.ReplanReason.Contains("화면의 호스트")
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

        Program.Check(finUnknown && finDown && finNoWay && firstRestWaits && visFallsToSharedDest && visBlocked240 && hostMoveReleases && enemyPreserved && blockDoneReleases && preWayLostMoveOk,
            $"FLW-3 finite replan 240s+ & visible guard: unk={finUnknown} down={finDown} noWay={finNoWay} rest1={firstRestWaits} visFb={visFallsToSharedDest} vis240={visBlocked240} moveRel={hostMoveReleases} enemyKeep={enemyPreserved} blkDone={blockDoneReleases} preWLMove={preWayLostMoveOk}");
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

        // MoveRunState uses destination dig ordering for follow observed digs (M-목적지쪽파기, DestDigOrder=true -> dig:12,0 closer to host (20,0)).
        var stDir = new MoveRunState(401);
        var rDir = Rows(DigRow(4, 0, AIExploreJudge.DigNew), DigRow(12, 0, AIExploreJudge.DigNew), Ctl("wait"));
        var pDir = stDir.Decide(rDir, Facts(0f, 0f, 0f, hostVisible: false, hx: 20f, hy: 0f), P);
        bool pickHostDig = pDir.Rule == "M-목적지쪽파기" && KeyOf(rDir, pDir) == "dig:12,0";

        // Mixed observed digNew vs closer blind dig: observed digNew beats blind when both are in fence.
        var stMix1 = new MoveRunState(402);
        var rMix1 = Rows(DigRow(18, 0, 0, blind: true, estSec: 5f), DigRow(10, 0, AIExploreJudge.DigNew, blind: false, estSec: 3f), Ctl("wait"));
        var pMix1 = stMix1.Decide(rMix1, Facts(0f, 0f, 0f, hostVisible: false, hx: 20f, hy: 0f), P);
        bool digNewBeatsBlind = pMix1.Rule == "M-목적지쪽파기" && KeyOf(rMix1, pMix1) == "dig:10,0";

        // Mixed observed digOut vs blind dig under fence fallback (DestDigOrder=true): observed digOut wins over blind.
        var stMix2 = new MoveRunState(403);
        var rMix2 = Rows(DigRow(-25, 0, 0, blind: true), DigRow(-22, 0, AIExploreJudge.DigOut, blind: false), Ctl("wait"));
        var pMix2 = stMix2.Decide(rMix2, Facts(0f, 0f, 0f, hostVisible: false, hx: 20f, hy: 0f), P);
        bool digOutBeatsBlind = pMix2.Rule == "M-목적지쪽파기" && KeyOf(rMix2, pMix2) == "dig:-22,0";

        // Blind only: 16-tile fence excludes (-20,0) (dist 40 > 36) and picks in-fence (15,0) as M-못본곳파기.
        var stBlind = new MoveRunState(404);
        var rBlind = Rows(DigRow(-20, 0, 0, blind: true), DigRow(15, 0, 0, blind: true), Ctl("wait"));
        var pBlind = stBlind.Decide(rBlind, Facts(0f, 0f, 0f, hostVisible: false, hx: 20f, hy: 0f), P);
        bool blindNearer = pBlind.Rule == "M-못본곳파기" && KeyOf(rBlind, pBlind) == "dig:15,0";

        // EndNote SideNone & NavFail(2x): blocked for visible host, allowed for 60-tile off-screen host.
        bool EndNoteSetsPreferDig(bool visible, float hx)
        {
            var stE = new MoveRunState(405);
            var rE = Rows(ExitRow(5, 0, 6, 12, 0, isNew: true), Ctl("wait"));
            stE.Decide(rE, Facts(0f, 0f, 0f, hostVisible: false, hx: 30f, hy: 0f), P);
            stE.Take(new WalkEnd { Status = WalkEndStatus.Halted, Halt = MoveHalt.SideNone, HaltId = "h1", RunKey = "travel:area:1:5,0", At = (0, 0), Time = 1f }, 1f, P);
            stE.Take(new WalkEnd { Status = WalkEndStatus.Halted, Halt = MoveHalt.NavFail, HaltId = "h2", RunKey = "travel:area:1:5,0", At = (0, 0), Time = 2f }, 2f, P);
            stE.Take(new WalkEnd { Status = WalkEndStatus.Halted, Halt = MoveHalt.NavFail, HaltId = "h3", RunKey = "travel:area:1:5,0", At = (0, 0), Time = 3f }, 3f, P);
            stE.Decide(Rows(Ctl("wait")), Facts(4f, 0f, 0f, hostVisible: visible, hx: hx, hy: 0f), P);
            return stE.PreferDig;
        }
        bool noPreferDigVis = !EndNoteSetsPreferDig(true, 10f);
        bool preferDigFarOk = EndNoteSetsPreferDig(false, 60f);

        Program.Check(judgeOrderOk && pickHostDig && digNewBeatsBlind && digOutBeatsBlind && blindNearer && noPreferDigVis && preferDigFarOk,
            $"FLW-5 shared dest dig & priority: judge={judgeOrderOk} hostDig={pickHostDig} new>blind={digNewBeatsBlind} out>blind={digOutBeatsBlind} blind={blindNearer} noPrefVis={noPreferDigVis} prefFar={preferDigFarOk}");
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
            mem.NoteFled(new CombatReleased { Fled = true, FlightX = 50f, FlightY = 50f, FlightKind = CombatFleeCause.Boss, Why = CombatReleaseWhy.Escaped, At = 1f }, FightSpotParams.Default, 1);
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
        bool tunnelGuardsOk = tunnelText.Contains("public override bool IsDigTunnel => !IsFastWalk && !WalkOnly;");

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

    static void MovingFollowDestResetsAndTransitions()
    {
        // 1) Moving target 8-tile tolerance: <8 tiles keeps M-가던길계속 & NearLine, >=8 tiles switches to new M-목적지로.
        var stShift = new MoveRunState(701);
        stShift.Decide(Rows(DestRow(40, 0), Ctl("wait")), Facts(0f, 0f, 0f, hostVisible: false, hx: 40f, hy: 0f), P);
        float near0 = stShift.NearLine;
        var pSmall = stShift.Decide(Rows(Ctl("continue", "dig:40,0"), DestRow(45, 0), Ctl("wait")),
            Facts(5f, 0f, 0f, hostVisible: false, hx: 45f, hy: 0f, runningKey: "dig:40,0"), P);
        bool keepSmallShift = pSmall.Rule == "M-가던길계속" && Math.Abs(stShift.NearLine - near0) < 0.01f;
        var pBig = stShift.Decide(Rows(Ctl("continue", "dig:40,0"), DestRow(49, 0), Ctl("wait")),
            Facts(10f, 0f, 0f, hostVisible: false, hx: 49f, hy: 0f, runningKey: "dig:40,0"), P);
        bool switchBigShift = pBig.Rule == "M-목적지로" && pBig.Index >= 0 && stShift.CommitKey == "dig:49,0";

        // 1b) Moving target shifts >=8 tiles with NO new DestRow available -> drops M-가던길계속 and falls back to exploration toward new dest.
        var stShiftNoDest = new MoveRunState(7011);
        stShiftNoDest.Decide(Rows(DestRow(40, 0), Ctl("wait")), Facts(0f, 0f, 0f, hostVisible: false, hx: 40f, hy: 0f), P);
        var rNoDest = Rows(Ctl("continue", "dig:40,0"), ExitRow(10, 0, 8, 20, 0, isNew: true), Ctl("wait"));
        var pShiftNoDest = stShiftNoDest.Decide(rNoDest,
            Facts(10f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f, runningKey: "dig:40,0"), P);
        bool shiftNoDestFallback = pShiftNoDest.Rule == "M-목적지쪽탐험" && KeyOf(rNoDest, pShiftNoDest) == "travel:area:1:10,0";

        // 1c) Visible follow that started CatDest while FollowHost is resting keeps M-가던길계속 even when WalkTo skips recreating the running dig row.
        var stVisKeep = new MoveRunState(7012);
        stVisKeep.Decide(Rows(FollowRow("follow:2", dist: 12f), Ctl("wait")), Facts(0f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f), P);
        stVisKeep.NoteEnd(new WalkEnd { RunKey = "follow:2", Reason = "길 없음", End = SkillEnd.NoPath }, 1, 1f, P);
        var pVisStartDest = stVisKeep.Decide(Rows(FollowRow("follow:2", dist: 12f), DestRow(12, 0), Ctl("wait")),
            Facts(2f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f), P);
        var pVisContDest = stVisKeep.Decide(Rows(Ctl("continue", "dig:12,0"), FollowRow("follow:2", dist: 12f), Ctl("wait")),
            Facts(6f, 2f, 0f, hostVisible: true, hx: 12f, hy: 0f, runningKey: "dig:12,0"), P);
        bool visKeepsRunningDest = pVisStartDest.Rule == "M-목적지로"
            && (pVisContDest.Rule == "M-가던길계속" || pVisContDest.Rule == "M-최소유지");

        // 2) Baseline reset on >=8-tile shift (20 -> 80 -> 40 tiles): no false stall over 30s while closing from 80 to 40.
        var stReset = new MoveRunState(702);
        stReset.Decide(Rows(DestRow(80, 0), Ctl("wait")), Facts(0f, 0f, 0f, hostVisible: false, hx: 80f, hy: 0f), P);
        // Approach to 20 tiles away (x=60, host=80)
        stReset.Decide(Rows(Ctl("continue", "dig:80,0"), Ctl("wait")), Facts(5f, 60f, 0f, hostVisible: false, hx: 80f, hy: 0f, runningKey: "dig:80,0"), P);
        // Host jumps 60 tiles away to x=140 (now 80 tiles away)
        var pJump = stReset.Decide(Rows(Ctl("continue", "dig:80,0"), DestRow(140, 0), Ctl("wait")),
            Facts(10f, 60f, 0f, hostVisible: false, hx: 140f, hy: 0f, runningKey: "dig:80,0"), P);
        // AI advances 60 -> 100 over 30s (dist 80 -> 40, still > previous 20!): reset baselines prevent false stall.
        bool noFalseStall = pJump.Rule == "M-목적지로";
        for (int step = 1; step <= 4; step++)
        {
            float t = 10f + step * 8f;
            float ax = 60f + step * 10f;
            var pk = stReset.Decide(Rows(Ctl("continue", "dig:140,0"), Ctl("wait")),
                Facts(t, ax, 0f, hostVisible: false, hx: 140f, hy: 0f, runningKey: "dig:140,0"), P);
            if (stReset.StallSteps != 0 || pk.Replan) noFalseStall = false;
        }

        // 3) Off-screen FollowSkill must NOT be continued via M-따라가기계속 or M-하던일유지.
        var stOff = new MoveRunState(703);
        var rOffStop = Rows(Ctl("continue", "follow:2"), Ctl("stop_action", "control:stop:1"), Ctl("wait"));
        var pOffStop = stOff.Decide(rOffStop, Facts(0f, 0f, 0f, hostVisible: false, hx: 40f, hy: 0f, hostKey: "follow:2", runningKey: "follow:2"), P);
        var rOffDest = Rows(Ctl("continue", "follow:2"), DestRow(40, 0), Ctl("stop_action", "control:stop:1"), Ctl("wait"));
        var pOffDest = new MoveRunState(704).Decide(rOffDest, Facts(0f, 0f, 0f, hostVisible: false, hx: 40f, hy: 0f, hostKey: "follow:2", runningKey: "follow:2"), P);
        bool offScreenStopsFollow = pOffStop.Rule == "M-탐색멈춤" && KeyOf(rOffStop, pOffStop) == "control:stop:1"
            && pOffDest.Rule == "M-목적지로" && KeyOf(rOffDest, pOffDest) == "dig:40,0";

        // 4) Folding tail M-기다리며걸음 uses KnownExitNearest when dest && HasDest.
        var stNearest = new MoveRunState(705);
        stNearest.KnownExitPicks = P.KnownExitTries;
        var rNearExits = Rows(ExitRow(-10, 0, 6, 0, 0, isNew: false), ExitRow(10, 0, 6, 0, 0, isNew: false), Ctl("wait"));
        var pNearest = stNearest.Decide(rNearExits, Facts(0f, 0f, 0f, hostVisible: false, hx: 60f, hy: 0f), P);
        bool tailNearestOk = pNearest.Rule == "M-기다리며걸음" && KeyOf(rNearExits, pNearest) == "travel:area:1:10,0";

        // 5) FollowMoveReleaseTiles=3f does not release off-screen CatDest defer, and entering view switches to M-호스트따라가기 / M-호스트곁대기.
        var stIso = new MoveRunState(706);
        stIso.Decide(Rows(DestRow(40, 0), Ctl("wait")), Facts(0f, 0f, 0f, hostVisible: false, hx: 40f, hy: 0f), P);
        stIso.NoteEnd(new WalkEnd { RunKey = "dig:40,0", Reason = "길 실패", End = SkillEnd.NoPath }, 1, 2f, P);
        // Host moves 4 tiles while still off-screen -> CatDest defer on dig:40,0 stays intact.
        stIso.Decide(Rows(DestRow(40, 0), Ctl("wait")), Facts(3f, 0f, 0f, hostVisible: false, hx: 44f, hy: 0f), P);
        bool destDeferKept = stIso.Excluded("dig:40,0", 3f);
        // Host enters view -> switches immediately to M-호스트따라가기, then near -> M-호스트곁대기.
        var pEnterVis = stIso.Decide(Rows(FollowRow("follow:2", dist: 10f), DestRow(44, 0), Ctl("wait")),
            Facts(4f, 34f, 0f, hostVisible: true, hx: 44f, hy: 0f), P);
        var pEnterNear = stIso.Decide(Rows(HostWaitRow("wait:host:2"), Ctl("wait")),
            Facts(5f, 42f, 0f, hostVisible: true, hostNear: true, hx: 44f, hy: 0f), P);
        bool viewTransitionOk = pEnterVis.Rule == "M-호스트따라가기" && pEnterNear.Rule == "M-호스트곁대기";

        Program.Check(keepSmallShift && switchBigShift && shiftNoDestFallback && visKeepsRunningDest && noFalseStall && offScreenStopsFollow && tailNearestOk && destDeferKept && viewTransitionOk,
            $"FLW-8 moving dest resets & transitions: small={keepSmallShift} big={switchBigShift} shiftNoDest={shiftNoDestFallback} visKeepDest={visKeepsRunningDest} noStall={noFalseStall} offStop={offScreenStopsFollow} nearest={tailNearestOk} deferIso={destDeferKept} viewTrans={viewTransitionOk}");
    }

    static void FollowExploreGate()
    {
        var mem = new AIWayMemory();
        var fp = FightSpotParams.Default;
        var spot = mem.NoteFlight(10, 0, CombatFleeCause.Health, 1, fp);
        var exit = ExitRow(12, 0, 12, 15, 0);
        var dig = DigRow(12, 0, AIExploreJudge.DigOut, blind: true);
        dig.Progress = true;
        var food = new MoveRunRow { Kind = "eat", Key = "eat:ration", ExKey = "eat:ration", Heal = true, HealHp = 60 };
        MoveRunPick Pick(MoveRunRow path, int hp, float ally, bool eat = false)
        {
            var f = Facts(20, 0, 0, hx: ally);
            f.Way = mem; f.Hp = hp;
            var rows = eat ? Rows(path, food, Ctl("wait")) : Rows(path, Ctl("wait"));
            return new MoveRunState(9010).Decide(rows, f, P);
        }
        Program.Check(Pick(exit, 49, 40).Index != 0 && Pick(dig, 49, 40).Index != 0
            && Pick(exit, 100, 40).Index == 0 && Pick(dig, 70, 40, true).Rule == "M-돌아가기전먹기"
            && spot.Ev.Fled.AteOnReturn, "FLW distant exits and blind digs use the recovery gate and eat before returning");
        var exempt = mem.NoteFlight(32, 0, CombatFleeCause.Health, 2, fp);
        var beside = ExitRow(33, 0, 33, 37, 0);
        beside.Route = new List<Unity.Mathematics.int2> { new Unity.Mathematics.int2(0, 12),
            new Unity.Mathematics.int2(33, 12), new Unity.Mathematics.int2(33, 0) };
        Program.Check(Pick(beside, 70, 40, true).Index == 0 && !exempt.Ev.Fled.AteOnReturn
            && Pick(exit, 49, 20).Index == 0, "FLW ally exemptions also bypass return food and closed gates");
    }

    static void FollowFledDetours()
    {
        var mem = new AIWayMemory();
        var spot = mem.NoteFlight(10, 0, CombatFleeCause.Unwinnable, 1, FightSpotParams.Default);
        var facts = Facts(5, 0, 0, hx: 40, runningKey: "dig:39,0");
        facts.Way = mem;
        var cont = Ctl("continue", facts.RunningKey);
        cont.InHotZone = true; cont.HotZoneSpotId = spot.Id; cont.HotZoneWhy = "도주 구역";
        var blocked = new MoveRunState(9001);
        var wait = blocked.Decide(Rows(cont, DestRow(40, 0), Ctl("wait")), facts, P);
        var local = DestRow(40, 0, 64);
        local.Route = new List<Unity.Mathematics.int2> { new Unity.Mathematics.int2(0, 12),
            new Unity.Mathematics.int2(40, 12), new Unity.Mathematics.int2(40, 0) };
        var around = new MoveRunState(9002).Decide(Rows(cont, local, Ctl("wait")), facts, P);
        var globalRow = new MoveRunRow { Kind = "destfarwalk", Key = "destfar:40,0", ExKey = "destfar:40,0",
            X = 40, DestFar = true, DestFarGoalX = 40, DestSteps = 64, Route = local.Route, Progress = true };
        var far = new MoveRunState(9003).Decide(Rows(cont, globalRow, Ctl("wait")), facts, P);
        Program.Check(wait.Rule == MoveRunState.RuleDangerWait && !wait.FollowDangerWait && blocked.LastDangerSpotId == spot.Id
            && around.Rule == "M-목적지로" && far.Rule == "M-먼목적지로",
            $"FLW remembered spot waits or switches routes {wait.Rule}/{around.Rule}/{far.Rule}");

        var zoneFacts = Facts(5, 0, 0, hx: 40);
        zoneFacts.Way = mem;
        zoneFacts.DestFar = new DestGlobalFacts { Kind = DestGlobalKind.ZoneShut, ZoneShutSpotId = spot.Id };
        var zoneState = new MoveRunState(9006);
        var shut = zoneState.Decide(Rows(Ctl("wait")), zoneFacts, P);
        Program.Check(shut.Rule == MoveRunState.RuleDangerWait && zoneState.LastDangerSpotId == spot.Id,
            "FLW a blocked global route retains the spot for long-wait reporting");

        var side = ExitRow(0, 12, 12, 0, 15);
        var sideState = new MoveRunState(9007);
        var sidePick = sideState.Decide(Rows(side, Ctl("wait")), zoneFacts, P);
        var travel = Ctl("continue", side.Key);
        travel.X = 0; travel.Y = 12;
        var moving = Facts(10, 0, 0, hx: 40, runningKey: side.Key);
        moving.Way = mem; moving.DestFar = zoneFacts.DestFar;
        var kept = sideState.Decide(Rows(travel, DestRow(40, 0), Ctl("wait")), moving, P);
        travel.X = 12; travel.Y = 0;
        var crossed = new MoveRunState(9008).Decide(Rows(travel, Ctl("wait")), moving, P);
        Program.Check(sidePick.Index == 0 && kept.Index == 0 && kept.Rule != MoveRunState.RuleDangerWait
            && crossed.Rule == MoveRunState.RuleDangerWait,
            $"FLW ZoneShut still permits the actual side exit, checks travel toward its gate {sidePick.Rule}/{kept.Rule}/{crossed.Rule}");

        MoveRunPick Go(float dist, bool mutate = true)
        {
            var f = Facts(6, 0, 0, hx: dist);
            f.Way = mem;
            return new MoveRunState(9004).Decide(Rows(DestRow((int)dist, 0), Ctl("wait")), f, P, mutate);
        }
        Go(20, false);
        Program.Check(Go(24).Rule == MoveRunState.RuleDangerWait && Go(20).Rule == "M-목적지로"
            && Go(24).Rule == "M-목적지로" && Go(25).Rule == MoveRunState.RuleDangerWait,
            "FLW preview does not enter close mode and only a live decision latches it");

        mem.NoteFlight(10, 0, CombatFleeCause.Health, 7, FightSpotParams.Default);
        facts.Now = 8; facts.FollowTargetOneHitEnemy = true;
        facts.ActiveMoveTacticBlock = MoveTacticBlock.FledWait; facts.MoveTacticFledSpotId = spot.Id;
        var live = new MoveRunState(9005).Decide(Rows(cont, local, Ctl("wait")), facts, P);
        Program.Check(live.Rule == "M-따라가기위험대기" && live.FollowDangerWait && !live.Replan && mem.HasSay,
            "FLW live one-hit danger precedes remembered detours without consuming speech");
    }

    static void CoopFollowDangerAndHostStill()
    {
        // 1) AIGoalText for GoalKind.Follow with empty vs teammate where
        var gHost = new GoalRefFact(GoalKind.Follow, "", false, "", 0, -1, -1, -1, -1, null, false, "", "", "", false);
        var gMate = new GoalRefFact(GoalKind.Follow, "", false, "", 0, -1, -1, -1, -1, null, false, "Claude", "", "", false);
        bool goalTextOk = AIGoalText.Format(gHost) == "호스트 따라가기" && AIGoalText.Format(gMate) == "Claude 따라가기";

        // 2) Close follow ignores past Unwinnable and Boss spots, while live InHotZone still guards follow
        var mem = new AIWayMemory();
        mem.NoteFlight(10f, 0f, CombatFleeCause.Unwinnable, 10f, FightSpotParams.Default);
        var st = new MoveRunState(801) { Way = mem };
        var rStart = Rows(FollowRow("follow:2", dist: 12f), Ctl("wait"));
        var fPastFled = Facts(11f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f);
        fPastFled.Way = mem;
        var pPastFled = st.Decide(rStart, fPastFled, P);

        var memBoss = new AIWayMemory();
        memBoss.NoteFlight(10f, 0f, CombatFleeCause.Boss, 11f, FightSpotParams.Default);
        var stBlk = new MoveRunState(802) { Way = memBoss };
        var rBlkRun = Rows(Ctl("continue", "mine:4,0"), Ctl("stop_action", "control:stop:2"), FollowRow("follow:2", dist: 12f), Ctl("wait"));
        var fBlk0 = Facts(10f, 0f, 0f, hostVisible: false, hx: 12f, hy: 0f);
        fBlk0.Way = memBoss;
        var pBlkStart = stBlk.Decide(Rows(BlockerRow("mine:4,0"), Ctl("wait")), fBlk0, P);
        var fBlkCont = Facts(12f, 0f, 0f, hostVisible: false, hx: 12f, hy: 0f, runningKey: "mine:4,0");
        fBlkCont.Way = memBoss;
        var pBlkCont = stBlk.Decide(rBlkRun, fBlkCont, P);

        // Live InHotZone (unguarded ranged line of fire) still blocks follow via SpotOut (both FollowHost and off-screen DestRow)
        var hotFollowRow = FollowRow("follow:2", dist: 12f);
        hotFollowRow.InHotZone = true;
        hotFollowRow.HotZoneWhy = "원거리 적 사선";
        var pHotLine = new MoveRunState(807).Decide(Rows(hotFollowRow, Ctl("wait")), Facts(15f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f), P);
        var hotDestRow = DestRow(40, 0, steps: 15, walls: 0);
        hotDestRow.InHotZone = true;
        hotDestRow.HotZoneWhy = "원거리 적 사선";
        var pHotDest = new MoveRunState(8071).Decide(Rows(hotDestRow, ExitRow(10, 0, 8, 20, 0, isNew: true), Ctl("wait")),
            Facts(15f, 0f, 0f, hostVisible: false, hx: 40f, hy: 0f), P);

        bool pastFledExemptOk = pPastFled.Rule == "M-호스트따라가기" && !pPastFled.FollowDangerWait && !pPastFled.Replan
            && pBlkStart.Rule == "M-따라가기막힘뚫기" && pBlkCont.Rule == "M-따라가기막힘뚫기계속" && !pBlkCont.Replan
            && pHotLine.Rule == "M-따라가기위험대기"
            && pHotDest.Rule == MoveRunState.RuleDangerWait && !pHotDest.Replan;

        // 3) Live OneHitEnemy waits quietly (Replan=false, preserves Way.HasSay unconsumed, suppresses HostAfkNotify) and resumes immediately when cleared
        var memSay = new AIWayMemory();
        memSay.NoteFlight(50f, 50f, CombatFleeCause.Health, 1f, FightSpotParams.Default);
        memSay.NoteFlight(50f, 50f, CombatFleeCause.Health, 5f, FightSpotParams.Default);
        bool hadSayBefore = memSay.HasSay;
        var stOneHit = new MoveRunState(803) { Way = memSay };
        var rOneHit = Rows(new MoveRunRow { Kind = "follow", Key = "follow:2", ExKey = "follow:2", FollowHost = true, Progress = true, Dist = 12f, EnemyDist = 2f, OneHitEnemy = true }, Ctl("wait"));
        var fOh1 = Facts(10f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f);
        fOh1.Way = memSay;
        fOh1.HostStillSince = 0f; fOh1.HostStillSeconds = 200f;
        var pOh1 = stOneHit.Decide(rOneHit, fOh1, P);
        bool sayPreserved = hadSayBefore && memSay.HasSay;
        var fOh2 = Facts(11f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f);
        fOh2.Way = memSay;
        var pOh2 = stOneHit.Decide(rOneHit, fOh2, P);
        var rSafeNow = Rows(FollowRow("follow:2", dist: 12f), Ctl("wait"));
        var fOhClear = Facts(12f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f);
        fOhClear.Way = memSay;
        var pOhClear = stOneHit.Decide(rSafeNow, fOhClear, P);
        // Ranged hazard + live OneHitEnemy together also sets FollowDangerWait=true and preserves Way.HasSay
        var memBoth = new AIWayMemory();
        memBoth.NoteFlight(50f, 50f, CombatFleeCause.Health, 1f, FightSpotParams.Default);
        memBoth.NoteFlight(50f, 50f, CombatFleeCause.Health, 5f, FightSpotParams.Default);
        var fBoth = Facts(10f, 0f, 0f, hostVisible: true, hx: 12f, hy: 0f);
        fBoth.Way = memBoth;
        fBoth.FollowTargetRangedHazard = true;
        fBoth.FollowTargetRangedWhy = "원거리 적 사선";
        fBoth.FollowTargetOneHitEnemy = true;
        var pBoth = new MoveRunState(808) { Way = memBoth }.Decide(rSafeNow, fBoth, P);
        bool bothQuietOk = pBoth.Rule == "M-따라가기위험대기" && pBoth.FollowDangerWait && !pBoth.Replan && memBoth.HasSay;

        bool oneHitOk = pOh1.Rule == "M-따라가기위험대기" && pOh1.FollowDangerWait
            && !pOh1.Replan && !pOh1.HostAfkNotify && sayPreserved
            && pOh2.Rule == "M-따라가기위험대기" && !pOh2.Replan
            && !stOneHit.Excluded("follow:2", 12f)
            && pOhClear.Rule == "M-호스트따라가기" && !pOhClear.FollowDangerWait
            && bothQuietOk;

        // 4) HostStillTracker: 1s sampling, < 30s omitted, >= 30s reported, 1.5-tile move & Reset clear
        var tracker = new HostStillTracker();
        tracker.Sample(2, 0f, 0f, 100f);
        bool subSecIgnored = !tracker.SampleDue(100.5f);
        tracker.Sample(2, 50f, 0f, 100.5f); // ignored due to 1s interval
        bool under30Omitted = tracker.SampleDue(101f) && tracker.ReportStillSeconds(129.9f) == 0;
        bool at30Reported = tracker.ReportStillSeconds(130f) == 30 && tracker.ReportStillSeconds(145.9f) == 45;
        tracker.Sample(2, 1.0f, 0f, 146f); // < 1.5 tiles -> still stays anchored at 100f
        bool smallMoveKept = Math.Abs(tracker.StillSince - 100f) < 1e-3f;
        tracker.Sample(2, 1.5f, 0f, 147f); // >= 1.5 tiles -> resets
        bool moveCleared = Math.Abs(tracker.StillSince - 147f) < 1e-3f && tracker.ReportStillSeconds(147f) == 0;
        tracker.Reset(200f);
        bool resetCleared = Math.Abs(tracker.StillSince - 200f) < 1e-3f && tracker.ReportStillSeconds(205f) == 0;
        tracker.Clear();
        bool clearOk = !tracker.HasSample && tracker.StillSince < 0f;
        bool trackerOk = subSecIgnored && under30Omitted && at30Reported && smallMoveKept && moveCleared && resetCleared && clearOk;

        // 5) 180s 1-shot HostAfkNotify in AIMoveRun without cancelling follow (host-only)
        var stAfk = new MoveRunState(804);
        var rHw = Rows(HostWaitRow("wait:host:2"), Ctl("wait"));
        var fAfk179 = Facts(279f, 0f, 0f, hostVisible: true, hostNear: true, hx: 1.5f, hy: 0f);
        fAfk179.HostStillSince = 100f; fAfk179.HostStillSeconds = 179f;
        var pAfk179 = stAfk.Decide(rHw, fAfk179, P);

        var fAfk180 = Facts(280f, 0f, 0f, hostVisible: true, hostNear: true, hx: 1.5f, hy: 0f);
        fAfk180.HostStillSince = 100f; fAfk180.HostStillSeconds = 180f;
        var pAfk180 = stAfk.Decide(rHw, fAfk180, P);

        var fAfk220 = Facts(320f, 0f, 0f, hostVisible: true, hostNear: true, hx: 1.5f, hy: 0f);
        fAfk220.HostStillSince = 100f; fAfk220.HostStillSeconds = 220f;
        fAfk220.NotifiedHostStillSince = pAfk180.HostAfkStillSince;
        var pAfk220 = new MoveRunState(806).Decide(rHw, fAfk220, P);

        var fAiMate = Facts(320f, 0f, 0f, hostVisible: true, hostNear: true, hx: 1.5f, hy: 0f);
        fAiMate.HostIsAi = true; fAiMate.HostStillSince = 100f; fAiMate.HostStillSeconds = 220f;
        var pAiMate = new MoveRunState(805).Decide(rHw, fAiMate, P);

        bool afkOk = pAfk179.Rule == "M-호스트곁대기" && !pAfk179.HostAfkNotify && !pAfk179.Replan
            && pAfk180.Rule == "M-호스트곁대기" && pAfk180.HostAfkNotify && Math.Abs(pAfk180.HostAfkStillSince - 100f) < 1e-3f && pAfk180.Replan
            && pAfk220.Rule == "M-호스트곁대기" && !pAfk220.HostAfkNotify && !pAfk220.Replan
            && pAiMate.Rule == "M-호스트곁대기" && !pAiMate.HostAfkNotify && !pAiMate.Replan;

        Program.Check(goalTextOk && pastFledExemptOk && oneHitOk && trackerOk && afkOk,
            $"FLW-8 follow where, past-fled exemption, quiet OneHit wait & HostStillTracker: text={goalTextOk} pastExempt={pastFledExemptOk} oneHit={oneHitOk} tracker={trackerOk} afk={afkOk}");
    }

    static void CoopMultiHumanHostStill()
    {
        // 1) Multi-human HostStillTracker stability: only the single canonical host updates _hostStill; other human players are ignored.
        var world = new TeammateScene.Unity.Entities.World();
        var em = world.EntityManager;
        TeammateScene.Unity.Entities.Entity AddHuman(string name, float x)
        {
            var e = em.New();
            em.Put(e, new TeammateScene.PlayerGhost { onlineName = name });
            em.Put(e, new TeammateScene.Unity.Transforms.LocalTransform { Position = new Unity.Mathematics.float3(x, 0, 0) });
            em.Put(e, new TeammateScene.HealthCD { health = 10, maxHealth = 10 });
            return e;
        }
        var prevCur = TeammateScene.AIAgent.Cur;
        var prevAll = TeammateScene.AIAgent.All;
        var prevAi = TeammateScene.AIPlayerSpikeMod.AI;
        float prevTime = TeammateScene.UnityEngine.Time.realtimeSinceStartup;
        float prevOrtho = TeammateScene.Manager.camera.gameCamera.orthographicSize;
        try
        {
            TeammateScene.AITeammates.ResetHostStill();
            var selfAgent = new TeammateScene.AIAgent();
            var selfEnt = AddHuman("self_ai", 0f);
            TeammateScene.AIPlayerSpikeMod.StateOf(selfAgent)._serverPlayer = selfEnt;
            TeammateScene.AIAgent.Cur = selfAgent;
            TeammateScene.AIAgent.All = new[] { selfAgent };
            TeammateScene.AIPlayerSpikeMod.AI = TeammateScene.Unity.Entities.Entity.Null;
            TeammateScene.Manager.camera.gameCamera.orthographicSize = 25f;

            var hostA = AddHuman("HostA", 2f);
            var humanB = AddHuman("HumanB", 5f);

            TeammateScene.UnityEngine.Time.realtimeSinceStartup = 100f;
            TeammateScene.AITeammates.Visible(world, selfEnt);
            bool anchorAt100 = Math.Abs(TeammateScene.AITeammates.HostStillSince - 100f) < 1e-3f;

            // HumanB moves far away across multiple ticks; Visible, SampleWorldHost, and SampleHostStill(humanB) must NOT reset HostA's anchor.
            bool multiHumanStable = anchorAt100;
            for (int step = 1; step <= 4; step++)
            {
                float t = 100f + step * 10f;
                var bPos = new Unity.Mathematics.float3(5f + step * 3f, 0, 0);
                em.Put(humanB, new TeammateScene.Unity.Transforms.LocalTransform { Position = bPos });
                TeammateScene.UnityEngine.Time.realtimeSinceStartup = t;
                TeammateScene.AITeammates.Visible(world, selfEnt);
                TeammateScene.AITeammates.SampleWorldHost(world, selfEnt, t);
                TeammateScene.AITeammates.SampleHostStill(world, humanB, bPos, t);
                if (Math.Abs(TeammateScene.AITeammates.HostStillSince - 100f) >= 1e-3f) multiHumanStable = false;
            }
            bool reported40s = TeammateScene.AITeammates.HostStillReportSeconds(140f) == 40;

            // Moving canonical HostA >= 1.5 tiles resets the anchor.
            em.Put(hostA, new TeammateScene.Unity.Transforms.LocalTransform { Position = new Unity.Mathematics.float3(4f, 0, 0) });
            TeammateScene.UnityEngine.Time.realtimeSinceStartup = 142f;
            TeammateScene.AITeammates.SampleWorldHost(world, selfEnt, 142f);
            bool hostAMoveResets = Math.Abs(TeammateScene.AITeammates.HostStillSince - 142f) < 1e-3f
                && TeammateScene.AITeammates.HostStillReportSeconds(142f) == 0;

            TeammateScene.AITeammates.ResetHostStill();

            // 2) AST check: /ai goal 따라와 validates via AIPlanner.CheckFollowGoal before SetGoal.
            var goalsTree = RoslynRules.Parse("AIGoals.cs");
            var cmdMethod = RoslynRules.FindMethod(goalsTree, "HandleGoalCommand");
            bool cmdValidatesFollow = RoslynRules.HasCall(cmdMethod, "AIPlanner.CheckFollowGoal");

            Program.Check(multiHumanStable && reported40s && hostAMoveResets && cmdValidatesFollow,
                $"FLW-9 multi-human HostStill & /ai goal follow check: multi={multiHumanStable} rep40={reported40s} resetA={hostAMoveResets} cmdFollow={cmdValidatesFollow}");
        }
        finally
        {
            TeammateScene.AITeammates.ResetHostStill();
            TeammateScene.AIAgent.Cur = prevCur;
            TeammateScene.AIAgent.All = prevAll;
            TeammateScene.AIPlayerSpikeMod.AI = prevAi;
            TeammateScene.UnityEngine.Time.realtimeSinceStartup = prevTime;
            TeammateScene.Manager.camera.gameCamera.orthographicSize = prevOrtho;
        }
    }

    static void LeaderBossHuntFollowStand()
    {
        // 1a) Leader hunting a boss I cannot assist while I stand 2 tiles beside leader (danger zone) -> steps to outer escape tile first
        var stNoAssistEsc = new MoveRunState(901);
        var escRow = new MoveRunRow { Kind = "dig", Key = "dig:212,0", ExKey = "dig:212,0", Progress = true, WalkOnly = true, X = 212f, Y = 0f, Dist = 10f };
        var fNoAssistDanger = Facts(0f, 202f, 0f, hostVisible: true, hostNear: true, hx: 200f, hy: 0f, hostKey: "follow:10");
        fNoAssistDanger.HostIsAi = true; fNoAssistDanger.HostHuntBoss = true; fNoAssistDanger.HostHuntMobile = true;
        fNoAssistDanger.HostHuntAssistAllowed = false; fNoAssistDanger.HostHuntSafeStand = false; fNoAssistDanger.HostHuntStandKey = "dig:212,0";
        var rNoAssistDanger = Rows(escRow, HostWaitRow("wait:host:10"), Ctl("wait"));
        var pNoAssistStep = stNoAssistEsc.Decide(rNoAssistDanger, fNoAssistDanger, P);
        foreach (bool pending in new[] { false, true })
        {
            var boss = Facts(1, 202, 0, hx: 240);
            boss.HostHuntBoss = true; boss.HostHuntStandKey = escRow.Key;
            boss.MoveTacticInFlight = pending;
            boss.ActiveMoveTacticBlock = pending ? MoveTacticBlock.None : MoveTacticBlock.FledWait;
            var escape = new MoveRunState(9011).Decide(rNoAssistDanger, boss, P);
            boss.HostHuntSafeStand = true; boss.HostHuntMobile = true;
            boss.HostHuntAssistAllowed = true; boss.HostHuntWaiting = true;
            var hold = new MoveRunState(9012).Decide(Rows(Ctl("wait")), boss, P);
            Program.Check(escape.Rule == "M-보스동행자리이동" && hold.Rule == "M-보스동행안전대기",
                $"FLW boss safety precedes fled_wait and pending arbitration {pending}: {escape.Rule}/{hold.Rule}");
        }
        var fNoAssistMoving = Facts(1f, 206f, 0f, hostVisible: true, hostNear: false, hx: 200f, hy: 0f, hostKey: "follow:10", runningKey: "dig:212,0");
        fNoAssistMoving.HostIsAi = true; fNoAssistMoving.HostHuntBoss = true; fNoAssistMoving.HostHuntMobile = true;
        fNoAssistMoving.HostHuntAssistAllowed = false; fNoAssistMoving.HostHuntSafeStand = false; fNoAssistMoving.HostHuntStandKey = "dig:212,0";
        var pNoAssistCont = stNoAssistEsc.Decide(Rows(Ctl("continue", "dig:212,0"), Ctl("wait")), fNoAssistMoving, P);
        // 1b) Once outside danger zone (HostHuntSafeStand=true) -> DangerWait holds cleanly
        var fNoAssistSafe = Facts(3f, 212f, 0f, hostVisible: true, hostNear: false, hx: 200f, hy: 0f, hostKey: "follow:10");
        fNoAssistSafe.HostIsAi = true; fNoAssistSafe.HostHuntBoss = true; fNoAssistSafe.HostHuntMobile = true;
        fNoAssistSafe.HostHuntAssistAllowed = false; fNoAssistSafe.HostHuntSafeStand = true;
        var pNoAssistWait = stNoAssistEsc.Decide(Rows(FollowRow("follow:10", host: true), Ctl("wait")), fNoAssistSafe, P);
        bool noAssistOk = pNoAssistStep.Rule == "M-보스동행자리이동" && KeyOf(rNoAssistDanger, pNoAssistStep) == "dig:212,0"
            && pNoAssistCont.Rule == "M-보스동행자리이동계속"
            && pNoAssistWait.Rule == "M-따라가기위험대기" && !pNoAssistWait.Replan;

        // 2) Leader hunting mobile boss (Ghorm) + too close -> moves to lateral stand candidate, continues it, then holds M-보스동행안전대기
        var stMobile = new MoveRunState(902);
        var standRow = new MoveRunRow { Kind = "dig", Key = "dig:207,0", ExKey = "dig:207,0", Progress = true, WalkOnly = true, X = 207f, Y = 0f, Dist = 6f };
        var fTooClose = Facts(0f, 201f, 0f, hostVisible: true, hostNear: true, hx: 200f, hy: 0f, hostKey: "follow:10");
        fTooClose.HostIsAi = true; fTooClose.HostHuntBoss = true; fTooClose.HostHuntMobile = true;
        fTooClose.HostHuntWaiting = true; fTooClose.HostHuntAssistAllowed = true; fTooClose.HostHuntSafeStand = false;
        fTooClose.HostHuntStandKey = "dig:207,0";
        var rTooClose = Rows(standRow, HostWaitRow("wait:host:10"), Ctl("wait"));
        var pStepAside = stMobile.Decide(rTooClose, fTooClose, P);

        var fMoving = Facts(1f, 203f, 0f, hostVisible: true, hostNear: false, hx: 200f, hy: 0f, hostKey: "follow:10", runningKey: "dig:207,0");
        fMoving.HostIsAi = true; fMoving.HostHuntBoss = true; fMoving.HostHuntMobile = true;
        fMoving.HostHuntWaiting = true; fMoving.HostHuntAssistAllowed = true; fMoving.HostHuntSafeStand = false;
        fMoving.HostHuntStandKey = "dig:207,0";
        var pContStand = stMobile.Decide(Rows(Ctl("continue", "dig:207,0"), Ctl("wait")), fMoving, P);

        // Arrived at safe stand (7 tiles away): holds M-보스동행안전대기 even across 200s ambush wait with zero replan
        bool safeWaitLongOk = true;
        foreach (float t in new[] { 5f, 60f, 150f, 205f })
        {
            var fSafe = Facts(t, 207f, 0f, hostVisible: true, hostNear: false, hx: 200f, hy: 0f, hostKey: "follow:10");
            fSafe.HostIsAi = true; fSafe.HostHuntBoss = true; fSafe.HostHuntMobile = true;
            fSafe.HostHuntWaiting = true; fSafe.HostHuntAssistAllowed = true; fSafe.HostHuntSafeStand = true;
            var pSafe = stMobile.Decide(Rows(FollowRow("follow:10", host: true), Ctl("wait")), fSafe, P);
            if (pSafe.Rule != "M-보스동행안전대기" || pSafe.Replan || stMobile.StallSteps != 0)
            {
                safeWaitLongOk = false;
                break;
            }
        }

        // 3) Running FollowSkill entering safe stand band while leader is waiting stops moving closer and switches to M-보스동행안전대기
        var stStopApproach = new MoveRunState(903);
        var fEnterSafe = Facts(10f, 208f, 0f, hostVisible: true, hostNear: false, hx: 200f, hy: 0f, hostKey: "follow:10", runningKey: "follow:10");
        fEnterSafe.HostIsAi = true; fEnterSafe.HostHuntBoss = true; fEnterSafe.HostHuntMobile = true;
        fEnterSafe.HostHuntWaiting = true; fEnterSafe.HostHuntAssistAllowed = true; fEnterSafe.HostHuntSafeStand = true;
        var rEnterSafe = Rows(Ctl("continue", "follow:10"), Ctl("stop_action"), Ctl("wait"));
        var pStopApproach = stStopApproach.Decide(rEnterSafe, fEnterSafe, P);
        bool stopApproachOk = pStopApproach.Rule == "M-보스동행안전대기" && KeyOf(rEnterSafe, pStopApproach) == "stop_action";

        // 4) Leader still traveling to mobile-boss spot (HostHuntWaiting=false) -> normal follow without safe-stand jitter
        var stTravel = new MoveRunState(906);
        var fTravel = Facts(0f, 160f, 0f, hostVisible: true, hostNear: false, hx: 170f, hy: 0f, hostKey: "follow:10");
        fTravel.HostIsAi = true; fTravel.HostHuntBoss = true; fTravel.HostHuntMobile = true;
        fTravel.HostHuntWaiting = false; fTravel.HostHuntAssistAllowed = true; fTravel.HostHuntSafeStand = false;
        var pTravel = stTravel.Decide(Rows(FollowRow("follow:10", host: true), Ctl("wait")), fTravel, P);
        bool travelFollowOk = pTravel.Rule == "M-호스트따라가기";

        // 5) Stationary boss hunt (SlimeBoss) with assist allowed keeps normal follow approach; non-hunt follow keeps M-호스트곁대기
        var stStat = new MoveRunState(904);
        var fStat = Facts(0f, 0f, 0f, hostVisible: true, hostNear: false, hx: 12f, hy: 0f, hostKey: "follow:10");
        fStat.HostIsAi = true; fStat.HostHuntBoss = true; fStat.HostHuntMobile = false; fStat.HostHuntAssistAllowed = true;
        var pStat = stStat.Decide(Rows(FollowRow("follow:10", host: true), Ctl("wait")), fStat, P);
        bool stationaryFollowOk = pStat.Rule == "M-호스트따라가기";

        var stPlain = new MoveRunState(905);
        var fPlain = Facts(0f, 0f, 0f, hostVisible: true, hostNear: true, hx: 2f, hy: 0f, hostKey: "follow:10");
        fPlain.HostIsAi = true; fPlain.HostHuntBoss = false;
        var pPlain = stPlain.Decide(Rows(HostWaitRow("wait:host:10"), Ctl("wait")), fPlain, P);
        bool plainUnchanged = pPlain.Rule == "M-호스트곁대기";

        Program.Check(noAssistOk
            && pStepAside.Rule == "M-보스동행자리이동" && KeyOf(rTooClose, pStepAside) == "dig:207,0"
            && pContStand.Rule == "M-보스동행자리이동계속"
            && safeWaitLongOk && stopApproachOk && travelFollowOk && stationaryFollowOk && plainUnchanged,
            $"FLW-10 leader boss hunt follow stand: noAssist={noAssistOk} aside={pStepAside.Rule} cont={pContStand.Rule} longSafe={safeWaitLongOk} stopApp={stopApproachOk} travel={travelFollowOk} stat={stationaryFollowOk} plain={plainUnchanged}");

        // FLW-11: Inside active danger zone (followHot / CheckTargetDanger) + valid boss escape candidate -> escapes FIRST before DangerWait,
        // and falls back to backup BossStand candidate when primary HostHuntStandKey is locally excluded.
        var hotMem = new AIWayMemory();
        hotMem.NoteDown(200f, 0f, 10f, FightSpotParams.Default);
        var stHotEsc = new MoveRunState(907) { Way = hotMem };
        var hotEscRow = new MoveRunRow { Kind = "dig", Key = "dig:212,0", ExKey = "dig:212,0", Progress = true, WalkOnly = true, BossStand = true, X = 212f, Y = 0f, Dist = 10f };
        var fHotDanger = Facts(12f, 202f, 0f, hostVisible: true, hostNear: true, hx: 200f, hy: 0f, hostKey: "follow:10");
        fHotDanger.Way = hotMem; fHotDanger.HostIsAi = true; fHotDanger.HostHuntBoss = true; fHotDanger.HostHuntMobile = true;
        fHotDanger.HostHuntAssistAllowed = false; fHotDanger.HostHuntSafeStand = false; fHotDanger.HostHuntStandKey = "dig:212,0";
        var rHotDanger = Rows(hotEscRow, FollowRow("follow:10", host: true), Ctl("wait"));
        var pHotEsc = stHotEsc.Decide(rHotDanger, fHotDanger, P);

        var fHotCont = Facts(13f, 205f, 0f, hostVisible: true, hostNear: false, hx: 200f, hy: 0f, hostKey: "follow:10", runningKey: "dig:212,0");
        fHotCont.Way = hotMem; fHotCont.HostIsAi = true; fHotCont.HostHuntBoss = true; fHotCont.HostHuntMobile = true;
        fHotCont.HostHuntAssistAllowed = false; fHotCont.HostHuntSafeStand = false; fHotCont.HostHuntStandKey = "dig:212,0";
        var pHotCont = stHotEsc.Decide(Rows(Ctl("continue", "dig:212,0"), Ctl("stop_action"), Ctl("wait")), fHotCont, P);

        var fHotArrived = Facts(15f, 212f, 0f, hostVisible: true, hostNear: false, hx: 200f, hy: 0f, hostKey: "follow:10");
        fHotArrived.Way = hotMem; fHotArrived.HostIsAi = true; fHotArrived.HostHuntBoss = true; fHotArrived.HostHuntMobile = true;
        fHotArrived.HostHuntAssistAllowed = false; fHotArrived.HostHuntSafeStand = true;
        var pHotArrived = stHotEsc.Decide(Rows(FollowRow("follow:10", host: true), Ctl("wait")), fHotArrived, P);

        // Primary stand deferred locally -> backup BossStand candidate picked instead of stalling in DangerWait
        var stFallback = new MoveRunState(908);
        var primaryStand = new MoveRunRow { Kind = "dig", Key = "dig:212,0", ExKey = "dig:212,0", Progress = true, WalkOnly = true, BossStand = true, X = 212f, Y = 0f, Dist = 10f };
        var backupStand = new MoveRunRow { Kind = "dig", Key = "dig:188,0", ExKey = "dig:188,0", Progress = true, WalkOnly = true, BossStand = true, X = 188f, Y = 0f, Dist = 14f };
        var fFb0 = Facts(20f, 202f, 0f, hostVisible: true, hostNear: true, hx: 200f, hy: 0f, hostKey: "follow:10");
        fFb0.HostIsAi = true; fFb0.HostHuntBoss = true; fFb0.HostHuntMobile = true;
        fFb0.HostHuntAssistAllowed = false; fFb0.HostHuntSafeStand = false; fFb0.HostHuntStandKey = "dig:212,0";
        var rFb = Rows(primaryStand, backupStand, Ctl("wait"));
        var pFb0 = stFallback.Decide(rFb, fFb0, P);
        stFallback.NoteEnd(new WalkEnd { RunKey = "dig:212,0", Reason = "blocked", End = SkillEnd.Stuck }, status: 1, now: 21f, P: P);
        var fFb1 = Facts(22f, 202f, 0f, hostVisible: true, hostNear: true, hx: 200f, hy: 0f, hostKey: "follow:10");
        fFb1.HostIsAi = true; fFb1.HostHuntBoss = true; fFb1.HostHuntMobile = true;
        fFb1.HostHuntAssistAllowed = false; fFb1.HostHuntSafeStand = false; fFb1.HostHuntStandKey = "dig:212,0";
        var pFb1 = stFallback.Decide(rFb, fFb1, P);

        Program.Check(
            pHotEsc.Rule == "M-보스동행자리이동" && KeyOf(rHotDanger, pHotEsc) == "dig:212,0"
            && pHotCont.Rule == "M-보스동행자리이동계속"
            && pHotArrived.Rule == "M-따라가기위험대기"
            && pFb0.Rule == "M-보스동행자리이동" && KeyOf(rFb, pFb0) == "dig:212,0"
            && pFb1.Rule == "M-보스동행자리이동" && KeyOf(rFb, pFb1) == "dig:188,0",
            $"FLW-11 hot-zone boss escape priority & backup BossStand fallback: esc={pHotEsc.Rule} cont={pHotCont.Rule} arrived={pHotArrived.Rule} fb0={KeyOf(rFb, pFb0)} fb1={KeyOf(rFb, pFb1)}");
    }

    static void PeerGraveWaitRules()
    {
        var destRow = new MoveRunRow { Kind = "dig", Key = "dig:30,0", ExKey = "dig:30,0", Dest = true, Progress = true, X = 30f, Y = 0f, Dist = 30f, Way = AIWayRules.FromKnown(30, default, 0f, 0, 0f, 0f) };
        var rMove = Rows(destRow, Ctl("wait"));
        var rRun = Rows(Ctl("continue", "dig:30,0"), Ctl("stop_action", "control:stop:1"), destRow, Ctl("wait"));

        MoveRunFacts GotoFacts(float now, bool peerBusy = false, string peerLabel = "Bob",
            string runningKey = "", bool selfOpening = false, bool oneHitNear = false, int hp = 100, bool watchStalled = false)
            => new MoveRunFacts
            {
                Step = GoalKind.Goto,
                HasDest = true,
                DestX = 30f,
                DestY = 0f,
                DestLabel = "목적지",
                Now = now,
                X = 0f,
                Y = 0f,
                Hp = hp,
                MaxHp = 100,
                Hunger = 80,
                SeenCells = 100,
                RunningKey = runningKey,
                PeerGraveBusy = peerBusy,
                PeerGraveLabel = peerLabel,
                SelfOpeningOwnGrave = selfOpening,
                OneHitNear = oneHitNear,
                WatchStalled = watchStalled,
            };

        // 1) Leader stops for peer opening own grave, preserves commit & StallSteps == 0 across wait, resumes on completion
        var st = new MoveRunState(950);
        var p0 = st.Decide(rMove, GotoFacts(0f), P);
        var pStop = st.Decide(rRun, GotoFacts(2f, peerBusy: true, runningKey: "dig:30,0"), P);
        var pWait16 = st.Decide(rMove, GotoFacts(16f, peerBusy: true, watchStalled: true), P);
        bool stallZero = st.StallSteps == 0 && !st.Excluded("dig:30,0", 16f);
        var pDoneResume = st.Decide(rMove, GotoFacts(17f, peerBusy: false), P);

        // 2) Single 18s chain cap + 60s cooldown across peer switches
        var stCap = new MoveRunState(951);
        var c0 = stCap.Decide(rMove, GotoFacts(100f, peerBusy: true), P);
        var cSwitch = stCap.Decide(rMove, GotoFacts(110f, peerBusy: true, peerLabel: "Carol"), P);
        var cExpired = stCap.Decide(rMove, GotoFacts(118f, peerBusy: true, peerLabel: "Carol"), P);
        var cCoolSame = stCap.Decide(rMove, GotoFacts(120f, peerBusy: true, peerLabel: "Carol"), P);
        var cCoolOther = stCap.Decide(rMove, GotoFacts(120f, peerBusy: true, peerLabel: "Dave"), P);
        var cAfterCool = stCap.Decide(rMove, GotoFacts(179f, peerBusy: true, peerLabel: "Carol"), P);

        // 3) Immediate release / no-trigger on Careful, OneHitNear, R1 retreat, or SelfOpeningOwnGrave
        var stSafe = new MoveRunState(952);
        var sCareful = stSafe.Decide(rMove, GotoFacts(10f, peerBusy: true, hp: 20), P);
        var sOneHit = new MoveRunState(953).Decide(rMove, GotoFacts(10f, peerBusy: true, oneHitNear: true), P);
        var sSelf = new MoveRunState(954).Decide(rMove, GotoFacts(10f, peerBusy: true, selfOpening: true), P);
        var retreatRow = new MoveRunRow { Kind = "retreat", Key = "retreat:1", ExKey = "retreat:1" };
        var fR1 = GotoFacts(10f, peerBusy: true, oneHitNear: true);
        fR1.EnemyDist = 2f;
        var sR1 = new MoveRunState(955).Decide(Rows(retreatRow, destRow, Ctl("wait")), fR1, P);

        Program.Check(
            p0.Rule == "M-목적지로"
            && pStop.Rule == "M-동행무덤대기" && pStop.PeerGraveWait && KeyOf(rRun, pStop) == "control:stop:1"
            && pWait16.Rule == "M-동행무덤대기" && pWait16.PeerGraveWait && stallZero
            && pDoneResume.Rule == "M-목적지로" && !pDoneResume.PeerGraveWait
            && c0.Rule == "M-동행무덤대기" && cSwitch.Rule == "M-동행무덤대기"
            && cExpired.Rule == "M-목적지로" && !cExpired.PeerGraveWait
            && cCoolSame.Rule == "M-목적지로" && cCoolOther.Rule == "M-목적지로"
            && cAfterCool.Rule == "M-동행무덤대기" && cAfterCool.PeerGraveWait
            && sCareful.Rule != "M-동행무덤대기" && sOneHit.Rule != "M-동행무덤대기"
            && sSelf.Rule != "M-동행무덤대기" && sR1.Rule.StartsWith("R1", StringComparison.Ordinal),
            $"FLW-12 leader M-동행무덤대기: stop={pStop.Rule} wait16={pWait16.Rule} stallZero={stallZero} resume={pDoneResume.Rule} chainExp={cExpired.Rule} coolSame={cCoolSame.Rule} coolOther={cCoolOther.Rule} afterCool={cAfterCool.Rule} careful={sCareful.Rule} oneHit={sOneHit.Rule} self={sSelf.Rule} r1={sR1.Rule}");
    }

    static void FollowOwnGraveHazardAndDeferCommit()
    {
        // 1) follow: GraveHazard == true defers own grave and continues following
        var stHaz = new MoveRunState(960);
        var grHaz = GraveRow("grave:5,0", dist: 5f); grHaz.GraveHazard = true;
        var rHaz = Rows(FollowRow(), grHaz, Ctl("wait"));
        var pHaz = stHaz.Decide(rHaz, Facts(0f, 0f, 0f, hostVisible: true), P);

        // 2) follow: GraveHazard == false at 12 tiles (> MoveGraveMaxDist=8) still opens own grave
        var stFar = new MoveRunState(961);
        var grFar = GraveRow("grave:12,0", dist: 12f);
        var rFar = Rows(FollowRow(), grFar, Ctl("wait"));
        var pFar = stFar.Decide(rFar, Facts(0f, 0f, 0f, hostVisible: true), P);

        // 3) CatFollowGrave DeferCommit on newly deferred fled spot (under non-follow Goto where DeferCommit runs) preserves grave commit
        var stDef = new MoveRunState(962);
        var memDef = new AIWayMemory();
        var rStart = Rows(DestRow(40, 0), GraveRow("grave:6,0", dist: 6f), Ctl("wait"));
        var fStart = new MoveRunFacts { Step = GoalKind.Goto, HasDest = true, DestX = 40f, DestY = 0f, DestLabel = "목적지", Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, Way = memDef };
        var pStart = stDef.Decide(rStart, fStart, P);
        var fledSpot = memDef.NoteFlight(30f, 0f, CombatFleeCause.Unwinnable, 1f, FightSpotParams.Default);
        var fCont = new MoveRunFacts { Step = GoalKind.Goto, HasDest = true, DestX = 40f, DestY = 0f, DestLabel = "목적지", Now = 2f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = "grave:6,0", Way = memDef };
        var pCont = stDef.Decide(Rows(Ctl("continue", "grave:6,0"), Ctl("wait")), fCont, P);
        bool keptAcrossDefer = fledSpot.Ev.Fled.CommitCut
            && stDef.CommitCat == MoveRunState.CatFollowGrave
            && stDef.CommitKey == "grave:6,0"
            && !stDef.Excluded("grave:6,0", 2f)
            && pCont.Rule == "M-내무덤열기계속";

        Program.Check(pHaz.Rule != "M-내무덤열기" && KeyOf(rHaz, pHaz) == "follow:2"
            && pFar.Rule == "M-내무덤열기" && stFar.CommitCat == MoveRunState.CatFollowGrave
            && pStart.Rule == "M-내무덤열기" && keptAcrossDefer,
            $"FLW-13 follow grave hazard & DeferCommit: haz={pHaz.Rule}/{KeyOf(rHaz, pHaz)}, far12={pFar.Rule}, keptAcrossDefer={keptAcrossDefer} ({pCont.Rule})");
    }
}
