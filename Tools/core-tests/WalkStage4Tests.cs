// W4 — walk stage 4 tests (설계-4단계.md §4 W4-1..W4-10):
//   W4-1: StepDeferTable basics, expiry, 256/257 pruning, Excluding hook, ReleaseDefer, goal-generation reset
//   W4-2: Gather fight-spot restore X3 5 cases + consecutive 2 ticks + enemy/fight co-proximity + HeadKey hook
//   W4-3: Gather R1 7 boundary cases + F2 cross-activity sharing + combat interruption + K3 + record-level Ignore + AST wayId binding
//   W4-4: Cook 3 branches + byte-exact wording comparisons + chest 7-field keys + judged == _lastKey
//   W4-5: PlanEndRecord pure entrance + CatDest comparison + MoveRunState.NoteEnd zero dup + K1/K2 + AST dest argument binding
//   W4-6: LeftOut counterexample (same WayFail.Id blocking 2 candidates) + defer-first / caps / gather vs move tails
//   W4-7: RestNotifyGate and live MoveRunState consumption
//   W4-8: FarmScriptState + NoneIssueState StepDefer migration
//   W4-9: BaseDig SuppressFailureReport Roslyn AST wiring and suppression log
//   W4-10: Permanent structural guards (Roslyn AST allowlist)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class WalkStage4Tests
{
    static string ScriptsRoot => Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
    static void Check(bool ok, string what) => Program.Check(ok, what);

    public static void Run()
    {
        W4_1_StepDeferTableBasicsHookPruningAndGeneration();
        W4_2_GatherFightRestoreX3FiveCasesAndHeadKey();
        W4_3_GatherR1BoundariesAndF2CrossActivity();
        W4_4_CookThreeBranchesByteExactWordingAndChest7Fields();
        W4_5_PlanEndRecordCatDestZeroDupAndAstWiring();
        W4_6_LeftOutCounterexampleAndFormatting();
        W4_7_RestNotifyGate();
        W4_8_FarmAndNoneIssueStepDefer();
        W4_9_BaseDigSuppressFailureReportAndAst();
        W4_10_PermanentStructuralGuardsAst();
    }

    sealed class ProbeDeferState : StepScriptState
    {
        public readonly List<string> HookKeys = new List<string>();
        public ProbeDeferState(uint seed = 1) : base(seed) { }
        public void SetDefer(string exKey, float until, DeferKind kind, string why, string reason = null)
            => Defer(exKey, until, kind, why, reason);
        public bool TryGet(string exKey, float now, out StepDeferEntry entry)
            => TryGetDefer(exKey, now, out entry);
        public bool TryGetRawEntry(string exKey, out StepDeferEntry entry)
            => _defer.TryGetRaw(exKey, out entry);
        protected override void Excluding(string exKey) => HookKeys.Add(exKey);
    }

    static GatherRow GatherMine(int x, int y, float dist = 3f, bool remembered = false)
        => new GatherRow { Kind = "mine", Key = $"mine:{x},{y}", ExKey = $"mine:{x},{y}", Progress = true, Remembered = remembered, HasPos = true, X = x, Y = y, Dist = dist };

    static GatherRow GatherDig(int x, int y, float dist = 5f, bool remembered = true, bool blind = false)
        => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, Remembered = remembered, HasPos = true, X = x, Y = y, Dist = dist, Blind = blind };

    static GatherRow GatherExit(int x, int y, int dir, int path = 10, bool isNew = true, float fx = 20f, float fy = 0f, string tag = "1")
    {
        string key = $"travel:area:{tag}:{x},{y}";
        return new GatherRow
        {
            Kind = "explore", Key = key, ExKey = GatherScriptState.ExKeyOf("explore", key, "", x, y),
            X = x, Y = y, Dist = 3f, GateSteps = 3, Path = path,
            ExitMark = isNew ? AIExploreJudge.ExitNew : AIExploreJudge.ExitKnown,
            HasFrontier = isNew, FX = fx, FY = fy,
            Mouth = dir >= -1 ? new[] { (x, y, dir) } : null,
        };
    }

    static GatherRow GatherWait() => new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };

    static GatherFacts GatherF(float now, AIWayMemory way = null, IWayNow me = null, int hp = 100, int maxHp = 100, int goalCount = 0, bool stallObjects = false)
        => new GatherFacts { Now = now, Hp = hp, MaxHp = maxHp, Hunger = 80, SeenCells = 100, GoalCount = goalCount, StallObjects = stallObjects, Way = way ?? new AIWayMemory(), WayNow = me };

    static MoveRunRow MoveEx(int gx, int gy, int dir, string head = "travel:area:1:", bool known = false, int fx = 0, int fy = 30)
    {
        var r = new MoveRunRow
        {
            Kind = "explore", Key = head + gx + "," + gy, ExKey = "exit:" + gx + "," + gy,
            Dist = 3, X = gx, Y = gy, GateSteps = 3, Path = 20,
            ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew,
            Mouth = new[] { (gx, gy, dir) },
        };
        if (!known) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }

    static MoveRunRow MoveDest(int x, int y, int steps = 20, int walls = 1)
        => new MoveRunRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", X = x, Y = y, Dist = steps, Progress = true, Dest = true, DestSteps = steps, DestWalls = walls };

    static MoveRunRow MoveCtl(string kind) => new MoveRunRow { Kind = kind, Key = kind, ExKey = kind };

    static string PickKey<TRow>(IList<TRow> rows, StepPick p) where TRow : StepRow
        => p != null && p.Index >= 0 && p.Index < rows.Count ? rows[p.Index].Key : "";

    // W4-1: StepDeferTable basics, expiry, 256/257 pruning, hook semantics, ReleaseDefer, and goal-generation reset.
    static void W4_1_StepDeferTableBasicsHookPruningAndGeneration()
    {
        // 1) 256 kept vs 257 pruned at (until - 600f) boundary.
        var tbl = new StepDeferTable();
        tbl.Set("k_below", 399.99f, DeferKind.FailRest, "below");
        tbl.Set("k_exact", 400.00f, DeferKind.FailRest, "exact");
        tbl.Set("k_above", 400.01f, DeferKind.FailRest, "above");
        for (int i = 0; i < 253; i++)
            tbl.Set("k_" + i, 900f, DeferKind.FailRest, "keep");

        // At 256 entries, even k_below (399.99f) is still retained.
        bool keptAt256 = tbl.TryGetRaw("k_below", out _) && tbl.TryGetRaw("k_exact", out _) && tbl.TryGetRaw("k_above", out _);

        // 257th entry with until=1000f prunes entries strictly < 400f (1000f - 600f).
        bool added257 = tbl.Set("k_257", 1000f, DeferKind.Stall, "trigger");
        bool prunedBelow = !tbl.TryGetRaw("k_below", out _);
        bool keptExact = tbl.TryGetRaw("k_exact", out _);
        bool keptAbove = tbl.TryGetRaw("k_above", out _);
        bool expiryEdge = tbl.ContainsActive("k_257", 999.99f) && !tbl.ContainsActive("k_257", 1000f);
        bool pruneOk = keptAt256 && added257 && prunedBelow && keptExact && keptAbove && expiryEdge;

        // 2) Hook semantics: later-expiry rejection = 0 hook; equal-expiry different-kind overwrite = 1 hook + updated kind/why/reason.
        var st = new ProbeDeferState(1);
        st.SetDefer("", 100f, DeferKind.FailRest, "empty");
        bool emptyIgnored = st.HookKeys.Count == 0 && st.ExcludedCount(0f) == 0;

        st.SetDefer("dig:1,1", 100f, DeferKind.FailRest, "실패: 막힘", "막힘");
        int hooksAfterSet = st.HookKeys.Count;

        // Shorter deadline rejected -> 0 hook, original entry intact.
        st.SetDefer("dig:1,1", 99.9f, DeferKind.HardFail, "실패: 도구 부족", "도구 부족");
        bool rejectOk = st.HookKeys.Count == hooksAfterSet
            && st.TryGet("dig:1,1", 50f, out var eAfterReject)
            && eAfterReject.Kind == DeferKind.FailRest
            && eAfterReject.Why == "실패: 막힘"
            && eAfterReject.Reason == "막힘";

        // Tie deadline overwrites -> +1 hook, kind/why/reason updated.
        st.SetDefer("dig:1,1", 100f, DeferKind.HardFail, "실패: 도구 부족", "도구 부족");
        bool tieOk = st.HookKeys.Count == hooksAfterSet + 1
            && st.TryGet("dig:1,1", 50f, out var eAfterTie)
            && eAfterTie.Kind == DeferKind.HardFail
            && eAfterTie.Why == "실패: 도구 부족"
            && eAfterTie.Reason == "도구 부족";

        // 3) ReleaseDefer early release -> 0 hook, immediately non-excluded.
        int hooksBeforeRelease = st.HookKeys.Count;
        bool relTrue = st.ReleaseDefer("dig:1,1");
        bool relAgain = st.ReleaseDefer("dig:1,1");
        bool relEmpty = st.ReleaseDefer("");
        bool releaseOk = relTrue && !relAgain && !relEmpty
            && st.HookKeys.Count == hooksBeforeRelease
            && !st.Excluded("dig:1,1", 50f)
            && !st.TryGetRawEntry("dig:1,1", out _)
            && st.ExcludedCount(50f) == 0;

        // 4) New state (goal generation replacement) resets immediately at the same `now`.
        st.SetDefer("dig:2,2", 200f, DeferKind.FailRest, "실패: 막힘", "막힘");
        var nextGen = new ProbeDeferState(1);
        bool genResetOk = st.Excluded("dig:2,2", 50f) && !nextGen.Excluded("dig:2,2", 50f) && nextGen.ExcludedCount(50f) == 0;

        Check(pruneOk && emptyIgnored && rejectOk && tieOk && releaseOk && genResetOk,
            $"W4-1. StepDeferTable basics/pruning/hook/release/gen (prune={pruneOk} empty={emptyIgnored} reject={rejectOk} tie={tieOk} release={releaseOk} gen={genResetOk})");
    }

    // W4-2: Gather fight-spot restore X3 5 cases + consecutive 2 ticks + enemy/fight co-proximity + HeadKey hook.
    static void W4_2_GatherFightRestoreX3FiveCasesAndHeadKey()
    {
        var P = GatherScriptParams.Default;

        // Helper to run one Careful or Recovered tick on given rows.
        void Tick(GatherScriptState st, float now, int hp, params GatherRow[] rows)
        {
            var list = new List<GatherRow>(rows);
            list.Add(GatherWait());
            st.Decide(list, GatherF(now, hp: hp, maxHp: 100), P);
        }

        // Case 1a: originally absent -> removed on recovery, HeadKey preserved (0 hook on restore/release).
        var s1a = new GatherScriptState(1);
        var r1a = GatherMine(1, 0); r1a.FightDist = 3f;
        s1a.HeadKey = r1a.ExKey;
        Tick(s1a, 100f, 30, r1a);
        bool c1aHookWrite = s1a.HeadKey == "" && s1a.Careful && s1a.Excluded(r1a.ExKey, 159.9f) && !s1a.Excluded(r1a.ExKey, 160f);
        s1a.HeadKey = r1a.ExKey;
        var r1aClr = GatherMine(1, 0);
        Tick(s1a, 110f, 60, r1aClr);
        bool c1aOk = c1aHookWrite && !s1a.Careful && !s1a.Excluded(r1a.ExKey, 110f) && s1a.HeadKey == r1a.ExKey;

        // Case 1b: originally expired (until=95 < now=100) -> removed on recovery, 0 hook.
        var s1b = new GatherScriptState(2);
        var r1b = GatherMine(2, 0); r1b.FightDist = 3f;
        s1b.Leave(r1b.ExKey, 5f, "옛 사유", 90f); // expires 95
        Tick(s1b, 100f, 30, r1b);
        s1b.HeadKey = r1b.ExKey;
        Tick(s1b, 110f, 60, GatherMine(2, 0));
        bool c1bOk = !s1b.Excluded(r1b.ExKey, 110f) && s1b.HeadKey == r1b.ExKey;

        // Case 1c: tie expiry at recovery time (backup until=110 == recovery now=110) -> removed on recovery, 0 hook.
        var s1c = new GatherScriptState(3);
        var r1c = GatherMine(3, 0); r1c.FightDist = 3f;
        s1c.Leave(r1c.ExKey, 20f, "동률 만료", 90f); // expires 110 (active at 100, expired at 110)
        Tick(s1c, 100f, 30, r1c);
        s1c.HeadKey = r1c.ExKey;
        Tick(s1c, 110f, 60, GatherMine(3, 0));
        bool c1cOk = !s1c.Excluded(r1c.ExKey, 110f) && s1c.HeadKey == r1c.ExKey;

        // Case 2: active prior entry -> restored with original why and deadline, 0 hook.
        var s2 = new GatherScriptState(4);
        var r2 = GatherMine(4, 0); r2.FightDist = 3f;
        s2.Leave(r2.ExKey, 30f, "원래 사유", 90f); // expires 120
        Tick(s2, 100f, 30, r2);
        bool c2Overwrote = s2.Excluded(r2.ExKey, 159.9f) && s2.ExcludedText(100f).Contains("방금 싸운 자리 근처");
        s2.HeadKey = r2.ExKey;
        Tick(s2, 110f, 60, GatherMine(4, 0));
        bool c2Ok = c2Overwrote
            && s2.Excluded(r2.ExKey, 119.9f) && !s2.Excluded(r2.ExKey, 120f)
            && s2.ExcludedText(110f).Contains("원래 사유") && !s2.ExcludedText(110f).Contains("방금 싸운 자리 근처")
            && s2.HeadKey == r2.ExKey;

        // Case 3a: overwritten by later own failure (120+45=165 > 160) -> failure kept after recovery.
        var s3a = new GatherScriptState(5);
        var r3a = GatherDig(5, 0); r3a.FightDist = 3f;
        Tick(s3a, 100f, 30, r3a); // FightNear until 160
        s3a.CommitKey = r3a.ExKey; s3a.CommitRunKey = r3a.Key; s3a.CommitCat = GatherScriptState.CatTarget;
        s3a.HeadKey = r3a.ExKey;
        s3a.NoteEnd(r3a.Key, 1, "도구 부족(구리 곡괭이)", 120f, P); // HardFail until 165 -> valid write clears HeadKey
        bool c3aHook = s3a.HeadKey == "";
        Tick(s3a, 130f, 60, GatherDig(5, 0));
        bool c3aOk = c3aHook && s3a.Excluded(r3a.ExKey, 164.9f) && !s3a.Excluded(r3a.ExKey, 165f)
            && s3a.ExcludedText(130f).Contains("도구 부족");

        // Case 3b: overwritten by equal-deadline own failure (115+45=160 == 160) -> failure kept after recovery.
        var s3b = new GatherScriptState(6);
        var r3b = GatherDig(6, 0); r3b.FightDist = 3f;
        Tick(s3b, 100f, 30, r3b); // FightNear until 160
        s3b.CommitKey = r3b.ExKey; s3b.CommitRunKey = r3b.Key; s3b.CommitCat = GatherScriptState.CatTarget;
        s3b.HeadKey = r3b.ExKey;
        s3b.NoteEnd(r3b.Key, 1, "도구 부족(철 곡괭이)", 115f, P); // HardFail until 160 == 160 -> overwrites & clears HeadKey
        bool c3bHook = s3b.HeadKey == "";
        Tick(s3b, 120f, 60, GatherDig(6, 0));
        bool c3bOk = c3bHook && s3b.Excluded(r3b.ExKey, 159.9f) && !s3b.Excluded(r3b.ExKey, 160f)
            && s3b.ExcludedText(120f).Contains("도구 부족");

        // Case 4a & 4b: shorter mid-failure rejected (105+45=150 < 160) -> HeadKey kept on rejection; recovery removes (4a) / restores initial backup (4b).
        var s4a = new GatherScriptState(7);
        var r4a = GatherDig(7, 0); r4a.FightDist = 3f;
        Tick(s4a, 100f, 30, r4a); // FightNear until 160
        s4a.CommitKey = r4a.ExKey; s4a.CommitRunKey = r4a.Key; s4a.CommitCat = GatherScriptState.CatTarget;
        s4a.HeadKey = r4a.ExKey;
        s4a.NoteEnd(r4a.Key, 1, "도구 부족", 105f, P); // 150 < 160 rejected -> HeadKey stays
        bool c4aRejectHook = s4a.HeadKey == r4a.ExKey;
        Tick(s4a, 110f, 60, GatherDig(7, 0));
        bool c4aOk = c4aRejectHook && !s4a.Excluded(r4a.ExKey, 110f);

        var s4b = new GatherScriptState(8);
        var r4b = GatherDig(8, 0); r4b.FightDist = 3f;
        s4b.Leave(r4b.ExKey, 30f, "초기 백업", 90f); // expires 120
        Tick(s4b, 100f, 30, r4b); // FightNear until 160
        s4b.CommitKey = r4b.ExKey; s4b.CommitRunKey = r4b.Key; s4b.CommitCat = GatherScriptState.CatTarget;
        s4b.HeadKey = r4b.ExKey;
        s4b.NoteEnd(r4b.Key, 1, "도구 부족", 105f, P); // 150 < 160 rejected
        bool c4bRejectHook = s4b.HeadKey == r4b.ExKey;
        Tick(s4b, 110f, 60, GatherDig(8, 0));
        bool c4bOk = c4bRejectHook && s4b.Excluded(r4b.ExKey, 119.9f) && !s4b.Excluded(r4b.ExKey, 120f)
            && s4b.ExcludedText(110f).Contains("초기 백업");

        // Case 5: existing longer exclusion rejects FightNear (105+60=165 < 190) -> HeadKey preserved, original entry kept after recovery.
        var s5 = new GatherScriptState(9);
        var r5 = GatherDig(9, 0); r5.FightDist = 3f;
        s5.Leave(r5.ExKey, 90f, "긴 기존 제외", 100f); // expires 190
        s5.HeadKey = r5.ExKey;
        Tick(s5, 105f, 30, r5); // FightNear 165 < 190 rejected
        bool c5RejectHook = s5.HeadKey == r5.ExKey && s5.ExcludedText(105f).Contains("긴 기존 제외");
        Tick(s5, 110f, 60, GatherDig(9, 0));
        bool c5Ok = c5RejectHook && s5.Excluded(r5.ExKey, 189.9f) && !s5.Excluded(r5.ExKey, 190f)
            && s5.ExcludedText(110f).Contains("긴 기존 제외");

        // Extra 1: consecutive 2 ticks under danger extend FightNear deadline (160 -> 170), trigger HeadKey hook on 2nd write,
        // and still restore the FIRST backup (125, NOT 160) on recovery.
        var sExt = new GatherScriptState(10);
        var rExt = GatherMine(10, 0); rExt.FightDist = 3f;
        sExt.Leave(rExt.ExKey, 35f, "최초 백업", 90f); // expires 125
        Tick(sExt, 100f, 30, rExt); // FightNear until 160
        sExt.HeadKey = rExt.ExKey;
        Tick(sExt, 110f, 30, rExt); // FightNear extended to 170; backup must stay at 125; HeadKey cleared
        bool extWritten = sExt.HeadKey == "" && sExt.Excluded(rExt.ExKey, 169.9f) && !sExt.Excluded(rExt.ExKey, 170f);
        sExt.HeadKey = rExt.ExKey;
        Tick(sExt, 120f, 60, GatherMine(10, 0));
        bool extOk = extWritten && sExt.HeadKey == rExt.ExKey
            && sExt.Excluded(rExt.ExKey, 124.9f) && !sExt.Excluded(rExt.ExKey, 125f)
            && sExt.ExcludedText(120f).Contains("최초 백업");

        // Extra 2: simultaneous enemy + fight proximity prioritizes EnemyNear (stays excluded after recovery).
        var sBoth = new GatherScriptState(11);
        var rBoth = GatherMine(11, 0); rBoth.EnemyDist = 3f; rBoth.FightDist = 3f;
        Tick(sBoth, 100f, 30, rBoth);
        bool bothEnemy = sBoth.ExcludedText(100f).Contains("적 근처") && !sBoth.ExcludedText(100f).Contains("방금 싸운 자리 근처");
        Tick(sBoth, 110f, 60, GatherMine(11, 0));
        bool bothOk = bothEnemy && sBoth.Excluded(rBoth.ExKey, 159.9f) && !sBoth.Excluded(rBoth.ExKey, 160f)
            && sBoth.ExcludedText(110f).Contains("적 근처");
        // Extra 3: a target inside the main base is left out only while the enemy is near it.
        var sHome = new GatherScriptState(12);
        var rHome = GatherMine(12, 0); rHome.EnemyDist = 3f; rHome.InBase = true;
        Tick(sHome, 100f, 30, rHome);
        bothOk &= sHome.Excluded(rHome.ExKey, 100f) && !sHome.Excluded(rHome.ExKey, 100.1f);

        Check(c1aOk && c1bOk && c1cOk && c2Ok && c3aOk && c3bOk && c4aOk && c4bOk && c5Ok && extOk && bothOk,
            $"W4-2. Gather fight-spot restore X3 (1a={c1aOk} 1b={c1bOk} 1c={c1cOk} 2={c2Ok} 3a={c3aOk} 3b={c3bOk} 4a={c4aOk} 4b={c4bOk} 5={c5Ok} ext2={extOk} enemyPrio={bothOk})");
    }

    // W4-3: Gather R1 7 boundary cases + F2 cross-activity sharing + combat interruption + K3.
    static void W4_3_GatherR1BoundariesAndF2CrossActivity()
    {
        var P = GatherScriptParams.Default;

        // R1-1: A -> B -> A general failures (1 -> 1 -> 1): A is still pickable on 3rd turn, then 3rd failure triggers SkipTargetsUntil (+20s).
        var s1 = new GatherScriptState(1);
        var a1 = GatherMine(1, 0, dist: 2f);
        var b1 = GatherMine(2, 0, dist: 3f);
        var ex1 = GatherExit(10, 0, 0);
        var p1a = s1.Decide(new[] { a1, ex1, GatherWait() }, GatherF(10f), P);
        s1.NoteEnd(a1.Key, 1, "막힘", 11f, P);
        var p1b = s1.Decide(new[] { b1, ex1, GatherWait() }, GatherF(12f), P);
        s1.NoteEnd(b1.Key, 1, "막힘", 13f, P);
        bool before3rd = s1.FailsInRow == 2 && s1.SkipTargetsUntil == 0f && !s1.Excluded(a1.ExKey, 14f);
        var p1a2 = s1.Decide(new[] { a1, ex1, GatherWait() }, GatherF(14f), P); // A still selectable!
        s1.NoteEnd(a1.Key, 1, "막힘", 15f, P); // 3rd consecutive target fail -> SkipTargetsUntil = 35f, A still not individually excluded
        var p1Cool = s1.Decide(new[] { a1, ex1, GatherWait() }, GatherF(20f), P);
        var p1AfterCool = s1.Decide(new[] { a1, ex1, GatherWait() }, GatherF(35f), P);
        bool r1_1 = before3rd && p1a.Index == 0 && p1b.Index == 0 && p1a2.Index == 0
            && s1.FailsInRow == 0 && !s1.Excluded(a1.ExKey, 20f)
            && Math.Abs(s1.SkipTargetsUntil - 35f) < 0.01f
            && p1Cool.Index == 1 && p1AfterCool.Index == 0;

        // R1-2: A fails twice with different reasons -> 2nd failure defers 45s.
        var s2 = new GatherScriptState(2);
        var a2 = GatherMine(1, 0, dist: 2f);
        var rows2 = new[] { a2, GatherExit(10, 0, 0), GatherWait() };
        s2.Decide(rows2, GatherF(10f), P);
        s2.NoteEnd(a2.Key, 1, "사유A", 11f, P);
        bool r2After1 = !s2.Excluded(a2.ExKey, 12f);
        var p2Second = s2.Decide(rows2, GatherF(12f), P);
        s2.NoteEnd(a2.Key, 1, "사유B", 13f, P);
        bool r1_2 = r2After1 && p2Second.Index == 0
            && s2.Excluded(a2.ExKey, 13f + 44.9f) && !s2.Excluded(a2.ExKey, 13f + 45f)
            && s2.ExcludedText(14f).Contains("실패: 사유B");

        // R1-3: A fail -> A done -> next Pick1 no-gain verdict (single key same -> deferred; group vs object key different -> 1st try only).
        var s3a = new GatherScriptState(3);
        var a3 = GatherMine(1, 0, dist: 2f);
        var rows3a = new[] { a3, GatherExit(10, 0, 0), GatherWait() };
        s3a.Decide(rows3a, GatherF(10f, goalCount: 0), P);
        s3a.NoteEnd(a3.Key, 1, "막힘", 11f, P); // _tryKey = "mine:1,0", _tryN = 1
        s3a.Decide(rows3a, GatherF(12f, goalCount: 0), P);
        s3a.NoteEnd(a3.Key, 0, "", 13f, P); // sets _doneKey = "mine:1,0"
        var p3a = s3a.Decide(rows3a, GatherF(14f, goalCount: 0), P); // Pick1 sees no gain, _tryN=2 -> DoneNoGain 45s
        bool r3Single = p3a.Index == 1 && s3a.Excluded(a3.ExKey, 14f + 44.9f) && !s3a.Excluded(a3.ExKey, 14f + 45f)
            && s3a.ExcludedText(15f).Contains("끝났지만 얻은 것 없음");

        var s3b = new GatherScriptState(4);
        var grp3 = new GatherRow
        {
            Kind = "gather_group", Key = "gather:mine:1,0|mine:2,0", ExKey = "group:Copper@1,0",
            Progress = true, HasPos = true, X = 1, Y = 0, Dist = 2f, Group = 2,
        };
        var rows3b = new[] { grp3, GatherExit(10, 0, 0), GatherWait() };
        var f3b1 = GatherF(10f, goalCount: 0, stallObjects: true);
        s3b.Decide(rows3b, f3b1, P);
        var f3bRun = GatherF(11f, goalCount: 0, stallObjects: true); f3bRun.RunningKey = grp3.Key; f3bRun.RunObject = "mine:1,0";
        s3b.Decide(rows3b, f3bRun, P); // records _runObject = "mine:1,0"
        s3b.NoteEnd(grp3.Key, 1, "막힘", 12f, P); // obj = "mine:1,0" -> _tryKey = "mine:1,0", _tryN = 1
        s3b.Decide(rows3b, GatherF(13f, goalCount: 0, stallObjects: true), P);
        s3b.NoteEnd(grp3.Key, 0, "", 14f, P); // _doneKey = "group:Copper@1,0" != "mine:1,0"
        var p3b = s3b.Decide(rows3b, GatherF(15f, goalCount: 0, stallObjects: true), P); // _tryN resets to 1 -> NOT deferred!
        bool r1_3 = r3Single && !s3b.Excluded(grp3.ExKey, 15f) && p3b.Index == 0;

        // R1-4: Gain resets _tryN=0, FailsInRow=0, clears SkipTargetsUntil, preserves already-set individual deferrals.
        var s4 = new GatherScriptState(5);
        var b4 = GatherMine(9, 9, dist: 2f);
        var a4 = GatherMine(1, 0, dist: 3f);
        var rows4 = new[] { b4, a4, GatherExit(10, 0, 0), GatherWait() };
        s4.Decide(rows4, GatherF(10f, goalCount: 0), P); s4.NoteEnd(b4.Key, 1, "막힘", 11f, P); // b4 fail 1
        s4.Decide(rows4, GatherF(12f, goalCount: 0), P); s4.NoteEnd(b4.Key, 1, "막힘", 13f, P); // b4 fail 2 -> excluded until 58f
        s4.Decide(rows4, GatherF(14f, goalCount: 0), P); s4.NoteEnd(a4.Key, 1, "막힘", 15f, P); // a4 fail 1 -> 3rd fail -> SkipTargetsUntil=35f, _tryKey=a4, _tryN=1
        bool preGain = s4.Excluded(b4.ExKey, 16f) && s4.SkipTargetsUntil == 35f && !s4.Excluded(a4.ExKey, 16f);
        // Gain at t=16 (goalCount 0 -> 1): clears SkipTargetsUntil and _tryN=0, keeps b4 excluded until 58f.
        var p4Gain = s4.Decide(rows4, GatherF(16f, goalCount: 1), P);
        s4.NoteEnd(a4.Key, 1, "막힘", 17f, P); // _tryN becomes 1 (proves _tryN was reset to 0!), FailsInRow becomes 1
        bool afterFail1 = s4.FailsInRow == 1 && !s4.Excluded(a4.ExKey, 18f);
        // Second gain at t=18 (goalCount 1 -> 2) clears FailsInRow to 0 while b4 stays excluded until 58f.
        s4.Decide(rows4, GatherF(18f, goalCount: 2), P);
        bool r1_4 = preGain && p4Gain.Index == 1 && s4.SkipTargetsUntil == 0f
            && afterFail1 && s4.FailsInRow == 0
            && s4.Excluded(b4.ExKey, 57.9f) && !s4.Excluded(b4.ExKey, 58f);

        // R1-5: HardFail (tool short / explosive wall) -> 1st fail immediate 45s + PullCell excluded vs general noHit -> 1st fail 45s + PullCell NOT excluded (reason != head, Stale tool-text contrast).
        bool PullsWith(GatherRow target, string failReason, string failHead, string staleWhy, bool stallObj)
        {
            var st = new GatherScriptState(6);
            if (failReason != null)
            {
                st.Decide(new[] { target, GatherWait() }, GatherF(8f, stallObjects: stallObj), P);
                st.NoteEnd(target.Key, 1, failReason, 9f, P, head: failHead);
            }
            else if (staleWhy != null)
            {
                st.Leave(target.ExKey, 45f, staleWhy, 9f);
            }
            bool exc45 = st.Excluded(target.ExKey, 9f + 44.9f) && !st.Excluded(target.ExKey, 9f + 45f);
            var rows = new[]
            {
                target,
                GatherExit(3, 0, 0, path: 20, isNew: true, fx: 20f, fy: 0f, tag: "e"),
                GatherExit(-3, 0, 1, path: 18, isNew: true, fx: -20f, fy: 0f, tag: "w"),
                GatherWait(),
            };
            var pick = st.Decide(rows, GatherF(10f, stallObjects: stallObj), P);
            if (!exc45) throw new InvalidOperationException("expected 45s deferral");
            return pick.Why.Contains("기억한 목표 대상 쪽");
        }
        bool pullHardTool = PullsWith(GatherDig(60, 0, dist: 100f, remembered: true), "도구 부족(구리 곡괭이 필요)", "짧은 사유", null, false);
        bool pullHardExp = PullsWith(GatherDig(60, 0, dist: 100f, remembered: true), AIExploreJudge.ExplosiveStopText, "막힘", null, false);
        bool pullNoHit = PullsWith(GatherMine(60, 0, dist: 100f, remembered: true), AIBreakStand.NoHitMark, "헛스윙", null, true);
        bool pullStaleTool = PullsWith(GatherDig(60, 0, dist: 100f, remembered: true), null, null, "실패: 도구 부족(구리 곡괭이 필요)", false);
        bool r1_5 = !pullHardTool && !pullHardExp && pullNoHit && pullStaleTool;

        // R1-6: Stall 60s + StallObjects/CatTarget (not recorded in AIWayMemory) + OffOreStall (not in MemberStalled).
        var mem6 = new AIWayMemory();
        var s6 = new GatherScriptState(7);
        var grp6 = new GatherRow
        {
            Kind = "gather_group", Key = "gather:mine:5,5|mine:6,5", ExKey = "group:Copper@5,5",
            Progress = true, HasPos = true, X = 5, Y = 5, Dist = 2f, Group = 2,
        };
        var digSameCell = GatherDig(5, 5, dist: 3f, remembered: false);
        var contRow = new GatherRow { Kind = "continue", Key = "continue", ExKey = "continue" };
        s6.Decide(new[] { grp6, GatherWait() }, GatherF(10f, mem6, stallObjects: true), P);
        float stallAt = 10f + P.StallSeconds;
        for (float t = 15f; t < stallAt; t += 5f)
        {
            var fMid = GatherF(t, mem6, stallObjects: true); fMid.RunningKey = grp6.Key; fMid.RunObject = "mine:5,5";
            s6.Decide(new[] { grp6, contRow, GatherWait() }, fMid, P);
        }
        var f6Stall = GatherF(stallAt, mem6, stallObjects: true);
        f6Stall.RunningKey = grp6.Key; f6Stall.RunObject = "mine:5,5";
        s6.Decide(new[] { grp6, digSameCell, contRow, GatherWait() }, f6Stall, P);
        bool stallObjOk = s6.Excluded(grp6.ExKey, stallAt + 59.9f) && !s6.Excluded(grp6.ExKey, stallAt + 60f)
            && s6.Excluded("mine:5,5", stallAt + 59.9f) && !s6.Excluded("mine:6,5", stallAt + 1f)
            && s6.Excluded("cell:5,5", stallAt + 59.9f)
            && mem6.Live.Count == 0;
        // Same-cell dig row is blocked by CellStalled even though dig:5,5 itself is not directly in _defer.
        var p6Cell = s6.Decide(new[] { digSameCell, GatherWait() }, GatherF(stallAt + 2f, mem6, stallObjects: true), P);
        bool cellBlocked = !s6.Excluded("dig:5,5", stallAt + 2f) && p6Cell.Index == 1;

        // OffOreStall: excluded 60s as OffOreStall, NOT blocking a group via MemberStalled!
        var s6Off = new GatherScriptState(8);
        var offRow = new GatherRow
        {
            Kind = "mine", Key = "mine:7,7", ExKey = "mine:7,7",
            OffOre = true, Item = "TinOre", OreSeen = 3, HasPos = true, X = 7, Y = 7, Dist = 2f,
        };
        var f6OffStart = GatherF(10f, stallObjects: true);
        f6OffStart.HandQ2 = true; f6OffStart.BagEmpty = 5; f6OffStart.GoalMissing = 1;
        var p6OffStart = s6Off.Decide(new[] { offRow, GatherWait() }, f6OffStart, P);
        float offStallAt = 10f + P.MinHoldSeconds + 1f;
        var f6OffStall = GatherF(offStallAt, stallObjects: true);
        f6OffStall.HandQ2 = true; f6OffStall.BagEmpty = 5; f6OffStall.GoalMissing = 1;
        f6OffStall.RunningKey = offRow.Key; f6OffStall.WatchStalled = true;
        s6Off.Decide(new[] { offRow, contRow, GatherWait() }, f6OffStall, P);
        var grpWithOff = new GatherRow
        {
            Kind = "gather_group", Key = "gather:mine:7,7|mine:8,7", ExKey = "group:Tin@7,7",
            Progress = true, HasPos = true, X = 7, Y = 7, Dist = 2f, Group = 2,
        };
        var p6Grp = s6Off.Decide(new[] { grpWithOff, GatherWait() }, GatherF(offStallAt + 1f, stallObjects: true), P);
        bool offOreOk = p6OffStart.Rule == "R6o-목표밖광석"
            && s6Off.Excluded("mine:7,7", offStallAt + 59.9f) && !s6Off.Excluded("mine:7,7", offStallAt + 60f)
            && p6Grp.Index == 0;
        bool r1_6 = stallObjOk && cellBlocked && offOreOk;

        // R1-7 + K3: IsGoneOther after 1 prior failure preserves _tryN==1 and FailsInRow==1 and does NOT record wayId in _ownWayFails.
        var me7 = new GatherWayTests.Here();
        var mem7 = new AIWayMemory();
        var s7 = new GatherScriptState(9);
        var brk7 = new GatherRow { Kind = "break", Key = "break:100", ExKey = "break:100", Progress = true, HasPos = true, X = 4, Y = 0, Dist = 2f };
        var dig7 = GatherDig(4, 0, dist: 3f, remembered: true);
        s7.Decide(new[] { brk7, GatherWait() }, GatherF(10f, mem7, me7, stallObjects: true), P);
        s7.NoteEnd(brk7.Key, 1, "막힘", 11f, P); // _tryN=1, FailsInRow=1
        var rGoneRec = mem7.Note(WayPlace.Tile(4, 0, 0f, false, "dig:4,0"), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActOther, "실패: 막힘", 12f, me7.M.Unix);
        s7.Decide(new[] { brk7, GatherWait() }, GatherF(12f, mem7, me7, stallObjects: true), P);
        s7.NoteEnd(brk7.Key, 1, AIBreakStand.GoneOtherMark + ": 남이 깸", 13f, P, wayId: rGoneRec.Id);
        bool afterGone = s7.FailsInRow == 1 && !s7.Excluded(brk7.ExKey, 13.5f);
        // K3: rGoneRec.Id was NOT registered as own -> dig:4,0 is skipped!
        var p7Dig = s7.Decide(new[] { dig7, GatherWait() }, GatherF(14f, mem7, me7, stallObjects: true), P);
        bool k3Skipped = p7Dig.Index == 1 && p7Dig.MemSkips.Any(x => x.key == "dig:4,0");
        // Next real failure on brk7 makes _tryN=2 (excluded!) and FailsInRow=2 -> proves _tryN stayed 1 across IsGoneOther!
        s7.Decide(new[] { brk7, GatherWait() }, GatherF(15f, mem7, me7, stallObjects: true), P);
        s7.NoteEnd(brk7.Key, 1, "막힘2", 16f, P);
        bool r1_7 = afterGone && k3Skipped && s7.FailsInRow == 2 && s7.Excluded(brk7.ExKey, 17f);

        // F2 + combat interruption + different sub 2 own failures + mixed merge (Count==2, myN==1) + other acts / previous goal.
        var meF2 = new GatherWayTests.Here();

        // (a) Combat interruption (Away / InCharge==false): own WayId 1 fail still allows retry.
        var memCombat = new AIWayMemory();
        var stCombat = new GatherScriptState(10);
        var digC = GatherDig(3, 0, dist: 3f, remembered: true);
        var rowsC = new[] { digC, GatherExit(20, 0, 0), GatherWait() };
        stCombat.Decide(rowsC, GatherF(1f, memCombat, meF2), P);
        stCombat.Away(); // combat took over (InCharge == false)
        var rCombat = memCombat.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k1", new WayEvidence(), WayNotes.ActOther, "실패: 막힘", 2f, meF2.M.Unix);
        stCombat.NoteEnd(digC.Key, 1, "막힘", 2f, P, wayId: rCombat.Id);
        var pCombat = stCombat.Decide(rowsC, GatherF(3f, memCombat, meF2), P);
        bool f2CombatOk = PickKey(rowsC, pCombat) == "dig:3,0" && pCombat.MemSkips.Count == 0;

        // (b) Same tile, 2 own failures with DIFFERENT sub (distinct WayFail IDs): both tracked in _ownWayFails!
        var memSub = new AIWayMemory();
        var stSub = new GatherScriptState(11);
        var digSubA = GatherDig(3, 0, dist: 2f, remembered: true);
        var digSubB = GatherDig(4, 0, dist: 3f, remembered: true);
        var exSub = GatherExit(20, 0, 0);
        stSub.Decide(new[] { digSubA, exSub, GatherWait() }, GatherF(1f, memSub, meF2), P);
        var rSub1 = memSub.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "subA", new WayEvidence(), WayNotes.ActOther, "실패: A", 2f, meF2.M.Unix);
        stSub.NoteEnd(digSubA.Key, 1, "A", 2f, P, wayId: rSub1.Id);
        // Fail B once so A->B->A keeps A out of StepDefer
        stSub.Decide(new[] { digSubB, exSub, GatherWait() }, GatherF(3f, memSub, meF2), P);
        var rSubB = memSub.Note(WayPlace.Tile(4, 0, 0f, false, "dig:4,0"), WayReason.Failed, "subB", new WayEvidence(), WayNotes.ActOther, "실패: B", 4f, meF2.M.Unix);
        stSub.NoteEnd(digSubB.Key, 1, "B", 4f, P, wayId: rSubB.Id);
        // Pick A again and fail with a DIFFERENT sub -> distinct ID rSub2!
        var pSubMid = stSub.Decide(new[] { digSubA, exSub, GatherWait() }, GatherF(5f, memSub, meF2), P);
        var rSub2 = memSub.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "subC", new WayEvidence(), WayNotes.ActOther, "실패: C", 6f, meF2.M.Unix);
        stSub.NoteEnd(digSubA.Key, 1, "C", 6f, P, wayId: rSub2.Id); // 3rd fail -> TargetCoolSeconds (20s) until 26f
        // At t=27f (after 20s cool, still within 45s of rSub1 & rSub2), rSub1.Id != rSub2.Id and own count matches -> A is STILL pickable!
        var pSubAfter = stSub.Decide(new[] { digSubA, exSub, GatherWait() }, GatherF(27f, memSub, meF2), P);
        bool f2DiffSubOk = rSub1.Id != rSub2.Id && pSubMid.Index == 0 && pSubAfter.Index == 0 && pSubAfter.MemSkips.Count == 0;

        // (c) Own fail 1 merged with another activity fail 1 (Count==2, myN==1 -> skipped!).
        var memMix = new AIWayMemory();
        var stMix = new GatherScriptState(12);
        stMix.Decide(rowsC, GatherF(1f, memMix, meF2), P);
        var rMix = memMix.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActOther, "실패: 막힘", 2f, meF2.M.Unix);
        stMix.NoteEnd(digC.Key, 1, "막힘", 2f, P, wayId: rMix.Id);
        memMix.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k", new WayEvidence(), WayNotes.ActExplore, "실패: 막힘", 3f, meF2.M.Unix);
        var pMix = stMix.Decide(rowsC, GatherF(4f, memMix, meF2), P);
        bool f2MixedOk = rMix.Count == 2 && PickKey(rowsC, pMix) != "dig:3,0" && pMix.MemSkips.Any(x => x.key == "dig:3,0");

        // (d) Other activities (ActExplore, ActOther, Acts==0) and previous-goal failure skip immediately.
        bool f2OtherOk = true;
        foreach (int act in new[] { WayNotes.ActExplore, WayNotes.ActOther, 0 })
        {
            var mo = new AIWayMemory();
            mo.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "k", new WayEvidence(), act, "실패: 막힘", 1f, meF2.M.Unix);
            var so = new GatherScriptState(13);
            var po = so.Decide(rowsC, GatherF(2f, mo, meF2), P);
            f2OtherOk &= PickKey(rowsC, po) != "dig:3,0" && po.MemSkips.Any(x => x.key == "dig:3,0");
        }
        // Previous goal's own failure (memCombat has rCombat owned by stCombat): new GatherScriptState skips immediately!
        var stNextGoal = new GatherScriptState(14);
        var pPrevGoal = stNextGoal.Decide(rowsC, GatherF(4f, memCombat, meF2), P);
        bool f2PrevGoalOk = PickKey(rowsC, pPrevGoal) != "dig:3,0" && pPrevGoal.MemSkips.Any(x => x.key == "dig:3,0");

        // (e) Record-level Ignore before candidate selection & expiry:
        // 1) Coexisting other-activity Failed (sub A, t=1) + newer own gather Failed (sub B, t=2, distinct ID) on dig:3,0
        //    -> own B is filtered out per record, so A still blocks dig:3,0 and MemSkips keeps 1 entry referencing A.
        var memCoexist = new AIWayMemory();
        var stCoexist = new GatherScriptState(15);
        var rOtherA = memCoexist.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "subA", new WayEvidence(), WayNotes.ActExplore, "실패: 타활동A", 1f, meF2.M.Unix);
        stCoexist.CommitKey = digC.ExKey; stCoexist.CommitRunKey = digC.Key; stCoexist.CommitCat = GatherScriptState.CatTarget;
        var rOwnB = memCoexist.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "subB", new WayEvidence(), WayNotes.ActOther, "실패: 자기B", 2f, meF2.M.Unix);
        stCoexist.NoteEnd(digC.Key, 1, "자기B", 2f, P, wayId: rOwnB.Id);
        var pCoexist = stCoexist.Decide(rowsC, GatherF(3f, memCoexist, meF2), P);
        bool f2CoexistOk = rOtherA.Id != rOwnB.Id
            && PickKey(rowsC, pCoexist) != "dig:3,0"
            && pCoexist.MemSkips.Count == 1
            && pCoexist.MemSkips[0].key == "dig:3,0"
            && pCoexist.MemSkips[0].rec.Id == rOtherA.Id
            && stCoexist.TakeOwnRetryLog() == null;

        // 2) Contrast with ONLY own record (B) -> retry opens (dig:3,0 selected, MemSkips 0, own-way retry log emitted).
        var memOwnOnly = new AIWayMemory();
        var stOwnOnly = new GatherScriptState(16);
        stOwnOnly.CommitKey = digC.ExKey; stOwnOnly.CommitRunKey = digC.Key; stOwnOnly.CommitCat = GatherScriptState.CatTarget;
        var rOnlyB = memOwnOnly.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "subB", new WayEvidence(), WayNotes.ActOther, "실패: 자기B", 2f, meF2.M.Unix);
        stOwnOnly.NoteEnd(digC.Key, 1, "자기B", 2f, P, wayId: rOnlyB.Id);
        var pOwnOnly = stOwnOnly.Decide(rowsC, GatherF(3f, memOwnOnly, meF2), P);
        string retryLog = stOwnOnly.TakeOwnRetryLog();
        bool f2OwnOnlyOk = PickKey(rowsC, pOwnOnly) == "dig:3,0"
            && pOwnOnly.MemSkips.Count == 0
            && retryLog != null && retryLog.Contains($"own-way retry id={rOnlyB.Id} count=1");

        // 3) Expired own record ONLY (age >= 45s) queried by gather -> Ignore skips before LetsGoCore, so no premature Let:
        //    r.Live unchanged, mem.ChestVer unchanged, Released callback count == 0.
        var memExpOwn = new AIWayMemory();
        int expReleased = 0;
        memExpOwn.Released = _ => expReleased++;
        var stExpOwn = new GatherScriptState(17);
        stExpOwn.CommitKey = digC.ExKey; stExpOwn.CommitRunKey = digC.Key; stExpOwn.CommitCat = GatherScriptState.CatTarget;
        var rExpOwn = memExpOwn.Note(WayPlace.Tile(3, 0, 0f, false, "dig:3,0"), WayReason.Failed, "subExp", new WayEvidence(), WayNotes.ActOther, "실패: 만료자기", 1f, meF2.M.Unix);
        stExpOwn.NoteEnd(digC.Key, 1, "만료자기", 1f, P, wayId: rExpOwn.Id);
        int chestVerBefore = memExpOwn.ChestVer;
        var pExpOwn = stExpOwn.Decide(rowsC, GatherF(50f, memExpOwn, meF2), P); // age = 49 >= 45s Cap
        bool f2ExpiredNoLetOk = rExpOwn.Live
            && memExpOwn.ChestVer == chestVerBefore
            && expReleased == 0
            && PickKey(rowsC, pExpOwn) == "dig:3,0"
            && pExpOwn.MemSkips.Count == 0;

        // (f) AST wiring: AIBrain.GatherScript.cs GatherScriptEnded passes s.EndValue?.WayId ?? -1 as 8th arg (index 7) to run.St.NoteEnd.
        var gsTree = RoslynRules.Parse("AIBrain.GatherScript.cs");
        var gsEnded = RoslynRules.FindMethod(gsTree, "GatherScriptEnded", "AIBrain");
        bool astGatherWayId = RoslynRules.CountCalls(gsEnded, "run.St.NoteEnd") == 1
            && RoslynRules.HasCallWithArg(gsEnded, "run.St.NoteEnd", 7, "s.EndValue?.WayId ?? -1");

        Check(r1_1 && r1_2 && r1_3 && r1_4 && r1_5 && r1_6 && r1_7
            && f2CombatOk && f2DiffSubOk && f2MixedOk && f2OtherOk && f2PrevGoalOk
            && f2CoexistOk && f2OwnOnlyOk && f2ExpiredNoLetOk && astGatherWayId,
            $"W4-3. Gather R1 7 boundaries (1={r1_1} 2={r1_2} 3={r1_3} 4={r1_4} 5={r1_5} 6={r1_6} 7={r1_7}) + F2 (combat={f2CombatOk} diffSub={f2DiffSubOk} mixed={f2MixedOk} other={f2OtherOk} prevGoal={f2PrevGoalOk} coexist={f2CoexistOk} ownOnly={f2OwnOnlyOk} expNoLet={f2ExpiredNoLetOk} astWayId={astGatherWayId})");
    }

    // W4-4: Cook 3 branches + byte-exact wording comparisons + chest 7-field keys + judged == _lastKey.
    static void W4_4_CookThreeBranchesByteExactWordingAndChest7Fields()
    {
        var CP = CraftScriptParams.Default;
        var GP = GatherScriptParams.Default;
        var FP = FarmScriptParams.Default;

        // 1) Cook Stale entry whose Why starts with "실패: 함정" -> MUST branch to C9-잠시뺀줄기다림 (never C-막힘!).
        var scTrap = new CraftScriptState(1);
        var cookPut = new CraftRow { Kind = "cook", Key = "cook:put:1", ExKey = "cook:put:1", Role = CraftRole.CookPut };
        scTrap.Leave("cook:put:1", 10f, "실패: 함정", 10f); // DeferKind.Stale
        var pTrap = scTrap.Decide(new[] { cookPut }, new CraftFacts { Now = 12f, Step = GoalKind.Cook, Mode = "put", StepKey = "c1", Hp = 100, MaxHp = 100 }, CP);
        bool staleTrapOk = !pTrap.Blocked && pTrap.Rule == "C9-잠시뺀줄기다림"
            && pTrap.Why == "고를 줄을 잠시 뺌 — cook:put:1(실패: 함정, 8초); 풀리면 다시 고름";

        // 2) CookWait + other role both Stalled -> CookWait has highest priority even when other role is first in rows.
        var scPrio = new CraftScriptState(2);
        var rPut = new CraftRow { Kind = "cook", Key = "cook:put:1", ExKey = "cook:put:1", Role = CraftRole.CookPut };
        var rWait = new CraftRow { Kind = "cook", Key = "cook:wait:1", ExKey = "cook:wait:1", Role = CraftRole.CookWait };
        var rCont = new CraftRow { Kind = "continue", Key = "continue", ExKey = "continue" };
        scPrio.Decide(new[] { rPut, rWait }, new CraftFacts { Now = 0f, Step = GoalKind.Cook, Mode = "", StepKey = "cp", Hp = 100, MaxHp = 100 }, CP); // commits cook:put:1
        // Keep ticks within AwaySeconds (15s) until 30s cook clock fires at t=31.
        for (float t = 10f; t < 31f; t += 10f)
            scPrio.Decide(new[] { rPut, rWait, rCont }, new CraftFacts { Now = t, Step = GoalKind.Cook, Mode = "", StepKey = "cp", Hp = 100, MaxHp = 100, RunningKey = "cook:put:1" }, CP);
        var pPrio1 = scPrio.Decide(new[] { rPut, rWait, rCont }, new CraftFacts { Now = 31f, Step = GoalKind.Cook, Mode = "", StepKey = "cp", Hp = 100, MaxHp = 100, RunningKey = "cook:put:1" }, CP);
        // Keep ticks within AwaySeconds until cook:wait:1 stalls at t=62 (while cook:put:1 is still excluded until 91).
        for (float t = 41f; t < 62f; t += 10f)
            scPrio.Decide(new[] { rPut, rWait, rCont }, new CraftFacts { Now = t, Step = GoalKind.Cook, Mode = "", StepKey = "cp", Hp = 100, MaxHp = 100, RunningKey = "cook:wait:1" }, CP);
        var pPrio2 = scPrio.Decide(new[] { rPut, rWait, rCont }, new CraftFacts { Now = 62f, Step = GoalKind.Cook, Mode = "", StepKey = "cp", Hp = 100, MaxHp = 100, RunningKey = "cook:wait:1" }, CP);
        bool cookWaitPrioOk = pPrio1.Rule == CraftScriptState.CookWaitRule
            && pPrio2.Blocked && pPrio2.BlockedKind == StepWhy.Stalled
            && pPrio2.BlockedWhy == "요리 정체: 솥이 요리 중으로 보이나 30초 동안 출력도 남은 시간도 그대로";

        // 3) Skill ended Done -> CommitKey == "" -> clock still judges _lastKey!
        var scLast = new CraftScriptState(3);
        scLast.Decide(new[] { rPut }, new CraftFacts { Now = 10f, Step = GoalKind.Cook, Mode = "put", StepKey = "cl", Hp = 100, MaxHp = 100 }, CP);
        scLast.NoteEnd(rPut.Key, 0, "", false, 15f, CP); // Done clears CommitKey, keeps _lastKey == "cook:put:1"
        bool commitCleared = scLast.CommitKey == "";
        // Tick with empty rows at t=20, t=30 so AwaySeconds is not exceeded while _lastKey stays "cook:put:1".
        scLast.Decide(new CraftRow[0], new CraftFacts { Now = 20f, Step = GoalKind.Cook, Mode = "put", StepKey = "cl", Hp = 100, MaxHp = 100 }, CP);
        scLast.Decide(new CraftRow[0], new CraftFacts { Now = 30f, Step = GoalKind.Cook, Mode = "put", StepKey = "cl", Hp = 100, MaxHp = 100 }, CP);
        var pLast = scLast.Decide(new[] { rPut }, new CraftFacts { Now = 41f, Step = GoalKind.Cook, Mode = "put", StepKey = "cl", Hp = 100, MaxHp = 100 }, CP);
        bool lastKeyStallOk = commitCleared
            && scLast.Excluded("cook:put:1", 100.9f) && !scLast.Excluded("cook:put:1", 101f)
            && pLast.Blocked && pLast.BlockedKind == StepWhy.Stalled
            && pLast.BlockedWhy == "넣기가 30초 동안 진척 없음(확인된 수가 늘지 않음)";

        // 4) Row-missing fallback (_lastFailWhy) matches row-present reason byte-for-byte (UF-5: "실패: 막힘" kept 1-layer).
        var scFall = new CraftScriptState(4);
        var exactRow = new CraftRow { Kind = "craft", Key = "craft:1", ExKey = "craft:1", Role = CraftRole.Exact };
        scFall.Decide(new[] { exactRow }, new CraftFacts { Now = 10f, Step = GoalKind.Craft, StepKey = "cf", Hp = 100, MaxHp = 100 }, CP);
        scFall.NoteEnd(exactRow.Key, 1, "raw", false, 12f, CP, head: "  실패: 막힘  ");
        var pRowPresent = scFall.Decide(new[] { exactRow }, new CraftFacts { Now = 13f, Step = GoalKind.Craft, StepKey = "cf", Hp = 100, MaxHp = 100 }, CP);
        var pRowMissing = scFall.Decide(new CraftRow[0], new CraftFacts { Now = 14f, Step = GoalKind.Craft, StepKey = "cf", Hp = 100, MaxHp = 100 }, CP);
        const string wantCraftBlock = "막힌 때 고를 제작 실행이 없었음(이 품목을 만드는 선택지·제작대로 가기·제작대 놓기 모두 없음) — 실패: 막힘";
        bool fallbackOk = pRowPresent.Blocked && pRowMissing.Blocked
            && pRowPresent.BlockedWhy == wantCraftBlock
            && pRowMissing.BlockedWhy == wantCraftBlock;

        // 5) Byte-exact wording matrix across ExcludedText, LeftOutWalk, Cook body, Gather LeftOutWords, Farm "변화 없음", OffOreStall.
        // Helper for Craft/Smelt/Cook checks:
        (string exText, string walkBlock, string cookBlock) RunCraftWords(string reason, string head)
        {
            // Smelt take with StationWalk dig:3,4
            var sw = new CraftScriptState(20);
            var walkRow = new CraftRow { Kind = "dig", Key = "dig:3,4", ExKey = "dig:3,4", Role = CraftRole.StationWalk };
            sw.Decide(new[] { walkRow }, new CraftFacts { Now = 10f, Step = GoalKind.Smelt, Mode = "take", StepKey = "s1", Hp = 100, MaxHp = 100 }, CP);
            sw.NoteEnd(walkRow.Key, 1, reason, false, 10f, CP, head: head);
            string exT = sw.ExcludedText(10f);
            var pw = sw.Decide(new[] { walkRow }, new CraftFacts { Now = 10f, Step = GoalKind.Smelt, Mode = "take", StepKey = "s1", Hp = 100, MaxHp = 100 }, CP);

            // Cook put with cook:put:1
            var sk = new CraftScriptState(21);
            var ckRow = new CraftRow { Kind = "cook", Key = "cook:put:1", ExKey = "cook:put:1", Role = CraftRole.CookPut };
            sk.Decide(new[] { ckRow }, new CraftFacts { Now = 10f, Step = GoalKind.Cook, Mode = "put", StepKey = "k1", Hp = 100, MaxHp = 100 }, CP);
            sk.NoteEnd(ckRow.Key, 1, reason, false, 10f, CP, head: head);
            var pk = sk.Decide(new[] { ckRow }, new CraftFacts { Now = 10f, Step = GoalKind.Cook, Mode = "put", StepKey = "k1", Hp = 100, MaxHp = 100 }, CP);
            return (exT, pw.BlockedWhy, pk.BlockedWhy);
        }

        // 5a: Empty reason ("") -> Why == "실패: ", Reason == ""
        var wEmpty = RunCraftWords("", null);
        bool bytesEmpty = wEmpty.exText == "파기 칸 (3,4): 실패:  — 45초 뒤 다시 고름"
            && wEmpty.walkBlock == "꺼낼 것도 기다릴 가공도 없음: 시설 곁 자리 (3,4)로 가기를 잠시 뺌(실패:  — 45초 뒤 다시 고름)"
            && wEmpty.cookBlock == "넣기 후보 없음(빈 솥 또는 같은 재료 요리 중 솥·맞는 재료 짝·출력 종류를 지금 관측에서 충족하지 못함)";

        // 5b: Empty head ("") + non-empty reason ("상세 사유") vs null head + non-empty reason
        var wEmptyHead = RunCraftWords("상세 사유", "");
        var wNullHead = RunCraftWords("상세 사유", null);
        bool bytesEmptyHead = wEmptyHead.exText == "파기 칸 (3,4): 실패:  — 45초 뒤 다시 고름"
            && wEmptyHead.walkBlock == "꺼낼 것도 기다릴 가공도 없음: 시설 곁 자리 (3,4)로 가기를 잠시 뺌(실패:  — 45초 뒤 다시 고름)"
            && wEmptyHead.cookBlock == "넣기 후보 없음(빈 솥 또는 같은 재료 요리 중 솥·맞는 재료 짝·출력 종류를 지금 관측에서 충족하지 못함)"
            && wNullHead.exText == "파기 칸 (3,4): 실패: 상세 사유 — 45초 뒤 다시 고름"
            && wNullHead.cookBlock == "요리 실행 실패 — 상세 사유";

        // 5c: Input already prefixed ("실패: 막힘")
        var wPrefixed = RunCraftWords("raw", "실패: 막힘");
        bool bytesPrefixed = wPrefixed.exText == "파기 칸 (3,4): 실패: 실패: 막힘 — 45초 뒤 다시 고름"
            && wPrefixed.walkBlock == "꺼낼 것도 기다릴 가공도 없음: 시설 곁 자리 (3,4)로 가기를 잠시 뺌(실패: 실패: 막힘 — 45초 뒤 다시 고름)"
            && wPrefixed.cookBlock == "요리 실행 실패 — 실패: 막힘";

        // 5d: Leading/trailing whitespace ("  길 막힘  ") + Gather LeftOutWords exact check
        var wSpaces = RunCraftWords("raw", "  길 막힘  ");
        var sgSp = new GatherScriptState(22);
        var digSp = GatherDig(1, 2, dist: 3f, remembered: false);
        sgSp.Decide(new[] { digSp, GatherWait() }, GatherF(10f), GP);
        sgSp.NoteEnd(digSp.Key, 1, "도구 부족", 10f, GP, head: "  길 막힘  "); // HardFail immediate 45s with head="  길 막힘  "
        string gSpEx = sgSp.ExcludedText(10f);
        var gSpPick = sgSp.Decide(new[] { GatherWait() }, GatherF(11f), GP);
        bool bytesSpaces = wSpaces.exText == "파기 칸 (3,4): 실패:   길 막힘   — 45초 뒤 다시 고름"
            && wSpaces.walkBlock == "꺼낼 것도 기다릴 가공도 없음: 시설 곁 자리 (3,4)로 가기를 잠시 뺌(실패:   길 막힘   — 45초 뒤 다시 고름)"
            && wSpaces.cookBlock == "요리 실행 실패 — 길 막힘"
            && gSpEx == "파기 칸 (1,2): 실패:   길 막힘   — 45초 뒤 다시 고름"
            && gSpPick.Replan && gSpPick.ReplanReason.Contains("잠시 뺀 것 1개: 파기 칸 (1,2): 실패:   길 막힘   — 44초 뒤 다시 고름.");

        // 5e: Farm "변화 없음"
        var sfNoGain = new FarmScriptState(23);
        var fRow = new FarmRow { Kind = "farm", Key = "dig:5,6", ExKey = "dig:5,6", Role = FarmRole.Plant };
        sfNoGain.Decide(new[] { fRow }, new FarmScriptFacts { Now = 10f, StepKey = "fm", Mode = "plant", Hp = 100, MaxHp = 100 }, FP);
        sfNoGain.NoteEnd(fRow.Key, 0, "", noGain: true, 10f, FP);
        bool bytesFarm = sfNoGain.ExcludedText(10f) == "파기 칸 (5,6): 변화 없음 — 60초 뒤 다시 고름";

        // 5f: OffOreStall wording in ExcludedText and Gather LeftOutWords
        var sgOff = new GatherScriptState(24);
        var offR = new GatherRow { Kind = "mine", Key = "mine:7,8", ExKey = "mine:7,8", OffOre = true, Item = "TinOre", OreSeen = 3, HasPos = true, X = 7, Y = 8, Dist = 2f };
        var fOff0 = GatherF(10f); fOff0.X = 5f; fOff0.Y = 6f; fOff0.HandQ2 = true; fOff0.BagEmpty = 5; fOff0.GoalMissing = 1;
        sgOff.Decide(new[] { offR, GatherWait() }, fOff0, GP);
        float offAt = 10f + GP.MinHoldSeconds + 1f;
        var fOff1 = GatherF(offAt); fOff1.X = 5f; fOff1.Y = 6f; fOff1.HandQ2 = true; fOff1.BagEmpty = 5; fOff1.GoalMissing = 1; fOff1.RunningKey = offR.Key; fOff1.WatchStalled = true;
        var pOff1 = sgOff.Decide(new[] { GatherWait() }, fOff1, GP);
        bool bytesOffOre = sgOff.ExcludedText(offAt) == "캐기 칸 (7,8): 진척 없음(목표 밖 광석) — 60초 뒤 다시 고름"
            && pOff1.Replan && pOff1.ReplanReason.Contains("잠시 뺀 것 1개: 캐기 칸 (7,8): 진척 없음(목표 밖 광석) — 60초 뒤 다시 고름.");

        // 6) Chest 7-field raw keys (same chest + item, different from/count) expire independently in StepDefer,
        // while WayNotes.ChoiceKey normalizes both to the same 4-field key for AIWayMemory.
        const string chestK1 = "inventory:errand_store:10,20:101:0:1:5";
        const string chestK2 = "inventory:errand_store:10,20:101:0:2:3";
        var scChest = new CraftScriptState(25);
        var cr1 = new CraftRow { Kind = "inventory", Key = chestK1, ExKey = chestK1, Role = CraftRole.Chest };
        var cr2 = new CraftRow { Kind = "inventory", Key = chestK2, ExKey = chestK2, Role = CraftRole.Chest };
        scChest.Decide(new[] { cr1, cr2 }, new CraftFacts { Now = 10f, Step = GoalKind.Store, StepKey = "st1", Hp = 100, MaxHp = 100 }, CP);
        scChest.NoteEnd(chestK1, 1, "막힘1", false, 10f, CP); // expires at 55f
        bool chestMid = scChest.Excluded(chestK1, 20f) && !scChest.Excluded(chestK2, 20f);
        var pChest2 = scChest.Decide(new[] { cr1, cr2 }, new CraftFacts { Now = 25f, Step = GoalKind.Store, StepKey = "st1", Hp = 100, MaxHp = 100 }, CP);
        scChest.NoteEnd(chestK2, 1, "막힘2", false, 25f, CP); // expires at 70f
        bool chestIndep = chestMid && pChest2.Index == 1
            && !scChest.Excluded(chestK1, 56f) && scChest.Excluded(chestK2, 56f)
            && !scChest.Excluded(chestK2, 70f)
            && WayNotes.ChoiceKey(chestK1) == "inventory:errand_store:10,20:101"
            && WayNotes.ChoiceKey(chestK2) == "inventory:errand_store:10,20:101";

        Check(staleTrapOk && cookWaitPrioOk && lastKeyStallOk && fallbackOk
            && bytesEmpty && bytesEmptyHead && bytesPrefixed && bytesSpaces && bytesFarm && bytesOffOre && chestIndep,
            $"W4-4. Cook 3 branches & wording (trap={staleTrapOk} waitPrio={cookWaitPrioOk} lastKey={lastKeyStallOk} fallback={fallbackOk} empty={bytesEmpty} emptyHead={bytesEmptyHead} prefix={bytesPrefixed} spaces={bytesSpaces} farm={bytesFarm} offOre={bytesOffOre} chest7={chestIndep})");
    }

    // W4-5: PlanEndRecord pure entrance + CatDest comparison + MoveRunState.NoteEnd zero dup + K1/K2 + AST wiring.
    static void W4_5_PlanEndRecordCatDestZeroDupAndAstWiring()
    {
        var MP = MoveRunParams.Default;
        var me = new WayMemoryTests.Me { T = 10f };
        var mem = new AIWayMemory();

        // Setup Goto where approach tile (10,20) != destination tile (50,60).
        var st = new MoveRunState(1);
        var destRow = MoveDest(10, 20);
        var gotoFacts = new MoveRunFacts
        {
            Now = 1f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100,
            Step = GoalKind.Goto, HasDest = true, DestX = 50f, DestY = 60f, DestLabel = "목표지점",
            Way = mem, WayNow = me,
        };
        st.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, gotoFacts, MP);
        bool hasDestInfo = st.TryGetDestInfo("dig:10,20", out int dx, out int dy, out string dk)
            && dx == 50 && dy == 60 && dk == "dig:10,20";

        // 1) Walk failure: PlanEndRecord -> Tile(50,60, dk), Failed, Blocks, NoWayEnd, FromRoom==0 (K2); Count +1 then MoveRunState.NoteEnd -> Count +0.
        var eWalk = new WalkEnd
        {
            RunKey = "dig:10,20", ChoiceKey = "dig:10,20",
            Status = WalkEndStatus.Failed, End = SkillEnd.NoPath,
            At = (1, 2), AtKnown = true, Room = 77,
            FailHead = "보이는 벽 (15,20)", Reason = "길 없음", FailKey = "길 없음",
        };
        bool plannedWalk = WayNotes.PlanEndRecord(eWalk, walk: true, notWalk: false, blastHeld: false, (dx, dy, dk), out var whyW, out var placeW, out var evW);
        int liveBefore = mem.Live.Count;
        var recW = mem.Note(placeW, whyW, WayNotes.Shape(eWalk.FailKey), evW, WayNotes.ActDest, "실패: " + eWalk.Reason, 10f, me.Unix + 10);
        eWalk.WayId = recW != null ? recW.Id : -1;
        int liveAfterEntrance = mem.Live.Count;
        int countAfterEntrance = recW != null ? recW.Count : 0;

        st.NoteEnd(eWalk, 1, 10f, MP);
        int liveAfterNoteEnd = mem.Live.Count;
        int countAfterNoteEnd = recW != null ? recW.Count : 0;

        bool walkFailOk = hasDestInfo && plannedWalk
            && whyW == WayReason.Failed
            && placeW.Kind == WayPlaceKind.Tile && placeW.X == 50 && placeW.Y == 60 && placeW.Key == dk
            && evW.Blocks == "보이는 벽 (15,20)" && evW.NoWayEnd && evW.FromKnown && evW.From == (1, 2)
            && evW.FromRoom == 0 // K2
            && liveAfterEntrance - liveBefore == 1 && countAfterEntrance == 1
            && liveAfterNoteEnd == liveAfterEntrance && countAfterNoteEnd == 1 // zero dup!
            && mem.Find(WayPlace.Tile(10, 20), new WayNowAt(me, 11f)) == null
            && st.Excluded("dig:10,20", 11f);

        // Explore commit with e.WayId == -1 must NOT record any WayReason.Failed into AIWayMemory inside MoveRunState.NoteEnd (no fallback).
        var memExp = new AIWayMemory();
        var stExp = new MoveRunState(2);
        var exRow = MoveEx(10, 0, 0);
        stExp.Decide(new MoveRow[] { exRow, MoveCtl("wait") }, new MoveRunFacts { Now = 1f, Hp = 100, MaxHp = 100, Way = memExp, WayNow = me }, MP);
        stExp.NoteEnd(new WalkEnd { RunKey = exRow.Key, ChoiceKey = exRow.ExKey, Status = WalkEndStatus.Failed, Reason = "막힘", WayId = -1 }, 1, 5f, MP);
        bool noFallbackOk = !memExp.Live.Any(r => r.Reason == WayReason.Failed)
            && memExp.Live.All(r => r.Reason == WayReason.HeadLost);

        // 2) Non-walk failure (walk: false, or blastHeld: true) -> Choice/ActFailed (not Tile(50,60)).
        var eAct = new WalkEnd { RunKey = "dig:10,20", ChoiceKey = "dig:10,20", Status = WalkEndStatus.Failed, Reason = "무덤 열기 실패", FailKey = "무덤 열기 실패" };
        bool plannedAct = WayNotes.PlanEndRecord(eAct, walk: false, notWalk: false, blastHeld: false, (50, 60, "dig:10,20"), out var whyA, out var placeA, out _);
        bool plannedBlast = WayNotes.PlanEndRecord(eWalk, walk: true, notWalk: false, blastHeld: true, (50, 60, "dig:10,20"), out var whyB, out var placeB, out _);
        bool nonWalkOk = plannedAct && whyA == WayReason.ActFailed && placeA.Kind == WayPlaceKind.Choice
            && plannedBlast && whyB == WayReason.ActFailed && placeB.Kind == WayPlaceKind.Choice;

        // 3) _destT == false -> TryGetDestInfo returns false (dest == null), PlanEndRecord never synthesizes Tile(0,0).
        var stNoDest = new MoveRunState(3);
        var noDestFacts = new MoveRunFacts { Now = 1f, Hp = 100, MaxHp = 100, Step = GoalKind.Grave, HasDest = false, Way = new AIWayMemory(), WayNow = me };
        stNoDest.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, noDestFacts, MP);
        bool noDestInfo = !stNoDest.TryGetDestInfo("dig:10,20", out _, out _, out _);
        var eNoCoord = new WalkEnd { RunKey = "grave:open", ChoiceKey = "grave:open", Status = WalkEndStatus.Failed, Reason = "실패", FailKey = "실패" };
        bool plannedNoCoord = WayNotes.PlanEndRecord(eNoCoord, walk: true, notWalk: false, blastHeld: false, null, out var whyNC, out var placeNC, out _);
        bool plannedNoDestTile = WayNotes.PlanEndRecord(eWalk, walk: true, notWalk: false, blastHeld: false, null, out _, out var placeND, out _);
        bool noZeroTileOk = noDestInfo
            && plannedNoCoord && whyNC == WayReason.Failed && placeNC.Kind == WayPlaceKind.Choice
            && plannedNoDestTile && placeND.Kind == WayPlaceKind.Tile && placeND.X == 10 && placeND.Y == 20;

        // 4) K1: ReleaseDone with destTile releases destination Tile record when approach tile != destination tile.
        int relWithoutDest = mem.ReleaseDone("dig:10,20", (10, 20), 20f, me.Unix + 20);
        bool stillLiveWithoutDest = recW.Live && relWithoutDest == 0;
        int relWithDest = mem.ReleaseDone("dig:10,20", (10, 20), 21f, me.Unix + 21, destTile: (50, 60));
        bool k1ReleaseOk = stillLiveWithoutDest && relWithDest == 1 && !recW.Live && recW.ReleasedBy == "done";

        // 5) Roslyn AST wiring checks: exact argument expression binding across all 4 dest hops.
        var brainTree = RoslynRules.Parse("AIBrain.cs");
        var onSkillEnded = RoslynRules.FindMethod(brainTree, "OnSkillEnded", "AIBrain");
        var wayLayerTree = RoslynRules.Parse("AIWayLayer.cs");
        var wayEnded = RoslynRules.FindMethod(wayLayerTree, "Ended", "AIWayLayer", paramCount: 4);
        var wlMem = RoslynRules.Parse("AIWayLayer.Memory.cs");
        var fromEnd = RoslynRules.FindMethod(wlMem, "FromEnd", "Memory");
        var doneMethod = RoslynRules.FindMethod(wlMem, "Done", "Memory");
        var moveRunTree = RoslynRules.Parse("Core/AIMoveRun.cs");
        var moveNoteEnd = RoslynRules.FindMethod(moveRunTree, "NoteEnd", "MoveRunState");

        bool astBrainEnded = RoslynRules.CountCalls(onSkillEnded, "AIWayLayer.Ended") == 1
            && RoslynRules.HasCallWithArg(onSkillEnded, "AIWayLayer.Ended", 3, "MoveScriptDestInfo(s.Key)");
        bool astWayLayerFromEnd = RoslynRules.CountCalls(wayEnded, "Memory.FromEnd") == 1
            && RoslynRules.HasCallWithArg(wayEnded, "Memory.FromEnd", 4, "dest");
        bool astFromEnd = RoslynRules.CountCalls(fromEnd, "WayNotes.PlanEndRecord") == 1
            && RoslynRules.HasCallWithArg(fromEnd, "WayNotes.PlanEndRecord", 4, "dest")
            && RoslynRules.CountCalls(fromEnd, "Done") == 1
            && RoslynRules.HasCallWithArg(fromEnd, "Done", 3, "dest");
        bool astDoneDest = RoslynRules.CountCalls(doneMethod, "ReleaseDone") == 1
            && RoslynRules.HasCallWithArg(doneMethod, "ReleaseDone", 4, "destTile");
        bool astMoveZeroNoteWay = RoslynRules.CountCalls(moveNoteEnd, "NoteWay") == 0;
        bool astNoOwnSymbols = !RoslynRules.HasIdentifier(wlMem, "GatherScriptOwnRun")
            && !RoslynRules.HasIdentifier(wlMem, "MoveScriptOwnDest");

        Check(walkFailOk && noFallbackOk && nonWalkOk && noZeroTileOk && k1ReleaseOk
            && astBrainEnded && astWayLayerFromEnd && astFromEnd && astDoneDest && astMoveZeroNoteWay && astNoOwnSymbols,
            $"W4-5. PlanEndRecord/CatDest/K1/K2/AST (walk={walkFailOk} noFallback={noFallbackOk} nonWalk={nonWalkOk} noZeroTile={noZeroTileOk} K1={k1ReleaseOk} astBrain={astBrainEnded} astLayer={astWayLayerFromEnd} astFromEnd={astFromEnd} astDone={astDoneDest} astZeroNoteWay={astMoveZeroNoteWay} astNoOwn={astNoOwnSymbols})");
    }

    // W4-6: LeftOut counterexample (same WayFail.Id blocking 2 independent candidates) + defer-first / caps / gather vs move tails.
    static void W4_6_LeftOutCounterexampleAndFormatting()
    {
        var me = new GatherWayTests.Here();
        var GP = GatherScriptParams.Default;
        var MP = MoveRunParams.Default;

        // 1) Counterexample: ONE WayFail record (same WayFail.Id) blocking TWO independent candidates -> reported as 2 items.
        var memShared = new AIWayMemory();
        var sharedRec = memShared.Note(
            WayPlace.Exit(new[] { (5, 0, 0), (6, 0, 0) }, "exit:5,0"),
            WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 0f, me.M.Unix);

        var gShared = new GatherScriptState(1);
        var gRowsShared = new[] { GatherExit(5, 0, 0, isNew: false), GatherExit(6, 0, 0, isNew: false), GatherWait() };
        var gPickShared = gShared.Decide(gRowsShared, GatherF(10f, memShared, me), GP);
        const string wantSharedPair = "잠시 뺀 것 2개: 출구 (5,0): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름, 출구 (6,0): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름.";
        bool gatherTwoFromOne = gPickShared.Replan
            && gPickShared.MemSkips.Count == 2
            && gPickShared.MemSkips[0].rec.Id == sharedRec.Id
            && gPickShared.MemSkips[1].rec.Id == sharedRec.Id
            && gPickShared.ReplanReason.Contains(wantSharedPair);

        var mShared = new MoveRunState(1);
        var mRowsShared = new MoveRow[] { MoveEx(5, 0, 0, known: true), MoveEx(6, 0, 0, known: true), MoveCtl("wait") };
        var mPickShared = mShared.Decide(mRowsShared, new MoveRunFacts { Now = 10f, Hp = 100, MaxHp = 100, Way = memShared, WayNow = me }, MP);
        bool moveTwoFromOne = mPickShared.Replan
            && mPickShared.MemSkips.Count == 2
            && mPickShared.MemSkips[0].rec.Id == sharedRec.Id
            && mPickShared.MemSkips[1].rec.Id == sharedRec.Id
            && mPickShared.ReplanReason.Contains(wantSharedPair);

        // 2) Gather: 3 defer + 2 MemSkips (capped to 4: 3 defer FIRST + 1 MemSkip) + 4 TargetSkips (capped to 3 nearest) -> total 9, shown 7 -> " 외 2개".
        var memG = new AIWayMemory();
        me.M.B = (0, 0); me.M.T = 10f;
        memG.Note(WayPlace.Gate(20, 0, 0, "exit:20,0"), WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 0f, me.M.Unix);
        memG.Note(WayPlace.Gate(21, 0, 0, "exit:21,0"), WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 0f, me.M.Unix);
        memG.NotePlanNone(me, 5, 0, "벽A", "dig:5,0", null, true, 1);
        memG.NotePlanNone(me, 10, 0, "벽B", "dig:10,0", null, true, 1);
        memG.NotePlanNone(me, 15, 0, "벽C", "dig:15,0", null, true, 1);
        memG.NotePlanNone(me, 25, 0, "벽D", "dig:25,0", null, true, 1);

        var sg = new GatherScriptState(2);
        sg.Leave("mine:1,0", 50f, "사유1", 10f);
        sg.Leave("mine:2,0", 50f, "사유2", 10f);
        sg.Leave("mine:3,0", 50f, "사유3", 10f);
        var fg = GatherF(10f, memG, me);
        fg.LeftTargets = new List<(string, int, int)>
        {
            ("dig:25,0", 25, 0), ("dig:15,0", 15, 0), ("dig:10,0", 10, 0), ("dig:5,0", 5, 0),
        };
        var pg = sg.Decide(new[] { GatherExit(20, 0, 0, isNew: false), GatherExit(21, 0, 0, isNew: false), GatherWait() }, fg, GP);
        string wantGatherLeftOut =
            "잠시 뺀 것 9개: "
            + "캐기 칸 (1,0): 사유1 — 50초 뒤 다시 고름, "
            + "캐기 칸 (2,0): 사유2 — 50초 뒤 다시 고름, "
            + "캐기 칸 (3,0): 사유3 — 50초 뒤 다시 고름, "
            + "출구 (20,0): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름, "
            + "파기 칸 (5,0): 길 못 찾음: 벽A — 지도가 바뀌거나(파기·놓기·새로 봄) 더 센 캐는 도구를 쥐면 다시 재 보고 길이 나오면 다시 고름, 늦어도 180초 뒤, "
            + "파기 칸 (10,0): 길 못 찾음: 벽B — 지도가 바뀌거나(파기·놓기·새로 봄) 더 센 캐는 도구를 쥐면 다시 재 보고 길이 나오면 다시 고름, 늦어도 180초 뒤, "
            + "파기 칸 (15,0): 길 못 찾음: 벽C — 지도가 바뀌거나(파기·놓기·새로 봄) 더 센 캐는 도구를 쥐면 다시 재 보고 길이 나오면 다시 고름, 늦어도 180초 뒤"
            + " 외 2개.";
        bool gatherFullOk = pg.Replan && pg.TargetSkips.Count == 4 && pg.ReplanReason.Contains(wantGatherLeftOut);

        // 3) Move: 3 defer + 3 MemSkips -> total 6, capped to 4 (3 defer FIRST + 1 MemSkip), NO " 외 N개" suffix!
        var memM = new AIWayMemory();
        memM.Note(WayPlace.Gate(30, 0, 0, "exit:30,0"), WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 0f, me.M.Unix);
        memM.Note(WayPlace.Gate(31, 0, 0, "exit:31,0"), WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 0f, me.M.Unix);
        memM.Note(WayPlace.Gate(32, 0, 0, "exit:32,0"), WayReason.DeadEnd, "", new WayEvidence(), WayNotes.ActExplore, "막다른 길", 0f, me.M.Unix);
        var sm = new MoveRunState(3);
        sm.Leave("exit:1,0", 50f, "사유1", 10f);
        sm.Leave("exit:2,0", 50f, "사유2", 10f);
        sm.Leave("exit:3,0", 50f, "사유3", 10f);
        var pm = sm.Decide(
            new MoveRow[] { MoveEx(30, 0, 0, known: true), MoveEx(31, 0, 0, known: true), MoveEx(32, 0, 0, known: true), MoveCtl("wait") },
            new MoveRunFacts { Now = 10f, Hp = 100, MaxHp = 100, Way = memM, WayNow = me }, MP);
        string wantMoveLeftOut =
            "잠시 뺀 것 6개: "
            + "출구 (1,0): 사유1 — 50초 뒤 다시 고름, "
            + "출구 (2,0): 사유2 — 50초 뒤 다시 고름, "
            + "출구 (3,0): 사유3 — 50초 뒤 다시 고름, "
            + "출구 (30,0): 막다른 길 — 그 통로 둘레가 바뀌면(파거나 새로 보면) 다시 고름.";
        bool moveFullOk = pm.Replan && pm.ReplanReason.Contains(wantMoveLeftOut) && !pm.ReplanReason.Contains(" 외 ");

        Check(gatherTwoFromOne && moveTwoFromOne && gatherFullOk && moveFullOk,
            $"W4-6. LeftOut counterexample & full strings (gather2={gatherTwoFromOne} move2={moveTwoFromOne} gatherFull={gatherFullOk} moveFull={moveFullOk})");
    }

    // W4-7: RestNotifyGate and live MoveRunState consumption.
    static void W4_7_RestNotifyGate()
    {
        // 1) RestNotifyGate unit boundary: 0.01f tolerance + key difference.
        var gate = new RestNotifyGate();
        bool gInit = gate.ShouldNotify("dig:5,5", 100f);
        gate.MarkNotified("dig:5,5", 100f);
        bool gInside = !gate.ShouldNotify("dig:5,5", 100.009f) && !gate.ShouldNotify("dig:5,5", 99.991f);
        bool gOutside = gate.ShouldNotify("dig:5,5", 100.011f) && gate.ShouldNotify("dig:5,5", 99.989f) && gate.ShouldNotify("dig:6,6", 100f);
        bool gateUnitOk = gInit && gInside && gOutside;

        // 2) Live MoveRunState consumption:
        // (a) Tick delayed by ReplanGapSeconds does NOT consume RestNotifyGate -> consumed on next tick once gap elapses.
        var mp = new MoveRunParams { ReplanGapSeconds = 10f, FailExcludeSeconds = 45f };
        var stGap = new MoveRunState(1);
        var destRow = MoveDest(0, 50);
        MoveRunFacts GotoAt(float now, float x = 0f, float y = 0f)
            => new MoveRunFacts { Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Step = GoalKind.Goto, HasDest = true, DestX = 0f, DestY = 50f, DestLabel = "목표", Way = new AIWayMemory() };

        stGap.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, GotoAt(10f), mp);
        stGap.NoteEnd(new WalkEnd { RunKey = destRow.Key, ChoiceKey = destRow.Key, Status = WalkEndStatus.Failed, Reason = "막힘" }, 1, 10f, mp); // excluded until 55f
        stGap.LastReplanAt = 10f; // simulate recent replan at t=10 -> blocked until t=20
        var pDelayed = stGap.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, GotoAt(15f), mp); // inside ReplanGap -> no replan, NOT consumed
        var pFired = stGap.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, GotoAt(21f), mp);   // gap elapsed -> fires & consumes!
        var pSuppressed = stGap.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, GotoAt(32f), mp); // gap elapsed again, same rest window -> suppressed!
        bool gapConsumeOk = pDelayed.DestRestWait && !pDelayed.Replan
            && pFired.DestRestWait && pFired.Replan && pFired.ReplanReason.Contains("잠시 쉬는 중")
            && pSuppressed.DestRestWait && !pSuppressed.Replan;

        // (b) Tick where another reason (driftSay) occupies the replan head does NOT consume RestNotifyGate -> consumed on next tick when rest is in body.
        var mp2 = new MoveRunParams { ReplanGapSeconds = 5f, FailExcludeSeconds = 45f, DriftTiles = 10f };
        var stOther = new MoveRunState(2);
        stOther.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, GotoAt(10f, 0f, 40f), mp2); // _nearLine = 10
        stOther.NoteEnd(new WalkEnd { RunKey = destRow.Key, ChoiceKey = destRow.Key, Status = WalkEndStatus.Failed, Reason = "막힘" }, 1, 10f, mp2); // excluded until 55f
        // Body drifts to (0, 25) -> line=25 > nearLine(10) + DriftTiles(10) = 20 -> driftSay wins head, rest NOT in body, NOT consumed!
        var pDrift = stOther.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, GotoAt(12f, 0f, 25f), mp2);
        // At t=18 (gap 5s elapsed, driftSay already cleared), destRestHead fires & consumes!
        var pRestAfterDrift = stOther.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, GotoAt(18f, 0f, 25f), mp2);
        // At t=24 (gap 5s elapsed again), same rest window is now consumed -> no replan!
        var pRestAgain = stOther.Decide(new MoveRow[] { destRow, MoveCtl("wait") }, GotoAt(24f, 0f, 25f), mp2);
        bool otherHeadOk = pDrift.Replan && pDrift.ReplanReason.Contains("멀어짐") && !pDrift.ReplanReason.Contains("잠시 쉬는 중")
            && pRestAfterDrift.Replan && pRestAfterDrift.ReplanReason.Contains("잠시 쉬는 중")
            && pRestAgain.DestRestWait && !pRestAgain.Replan;

        Check(gateUnitOk && gapConsumeOk && otherHeadOk,
            $"W4-7. RestNotifyGate (gateUnit={gateUnitOk} gap={gapConsumeOk} otherHead={otherHeadOk})");
    }

    // W4-8: FarmScriptState + NoneIssueState StepDefer migration.
    static void W4_8_FarmAndNoneIssueStepDefer()
    {
        // 1) FarmScriptState: excluded eligible row + excluded ineligible row (shorter remaining) -> only eligible row drives minRemaining & F-제외만료대기.
        var FP = FarmScriptParams.Default;
        var fs = new FarmScriptState(1);
        var ineligWater = new FarmRow { Kind = "farm", Key = "water:1,1", ExKey = "water:1,1", Role = FarmRole.Water };
        var eligPlant = new FarmRow { Kind = "farm", Key = "plant:2,2", ExKey = "plant:2,2", Role = FarmRole.Plant };
        var fPlant = new FarmScriptFacts { Now = 10f, StepKey = "f1", Mode = "plant", Hp = 100, MaxHp = 100 };

        // Exclude ineligible water for 2s (until 12f) and eligible plant for 10s (until 20f).
        fs.Leave(ineligWater.ExKey, 2f, "stale-water", 10f);
        fs.Leave(eligPlant.ExKey, 10f, "stale-plant", 10f);
        var pFarmWait = fs.Decide(new[] { ineligWater, eligPlant }, fPlant, FP);
        bool farmEligOnly = pFarmWait.Rule == "F-제외만료대기"
            && pFarmWait.Kind == FarmPickKind.StandRetry
            && Math.Abs(pFarmWait.RetrySeconds - FP.ExcludedRetryCapSeconds) < 0.01f
            && pFarmWait.Why.Contains("10초 남음");

        // Add a second eligible row with 2.2s remaining (< cap 3s) -> RetrySeconds tracks 2.2s.
        var eligPlant2 = new FarmRow { Kind = "farm", Key = "plant:3,3", ExKey = "plant:3,3", Role = FarmRole.Plant };
        fs.Leave(eligPlant2.ExKey, 2.2f, "stale-plant2", 10f);
        var pFarmMin = fs.Decide(new[] { ineligWater, eligPlant, eligPlant2 }, new FarmScriptFacts { Now = 10f, StepKey = "f1", Mode = "plant", Hp = 100, MaxHp = 100 }, FP);
        bool farmMinCap = pFarmMin.Rule == "F-제외만료대기" && Math.Abs(pFarmMin.RetrySeconds - 2.2f) < 0.05f;

        // Only ineligible excluded row present -> NOT F-제외만료대기 (resolves via FarmEndRule).
        var fsIneligOnly = new FarmScriptState(2);
        fsIneligOnly.Leave(ineligWater.ExKey, 5f, "stale-water", 10f);
        var pIneligOnly = fsIneligOnly.Decide(new[] { ineligWater }, fPlant, FP);
        bool farmIneligIgnored = pIneligOnly.Rule != "F-제외만료대기";

        // 2) NoneIssueState: FailRest, Down, CatEat repeat-done exception, RepeatDoneLimit, EnemyNear, Stale expiry before/after.
        var NP = NoneScriptParams.Default;
        NoneFacts NF(float now, int hp = 100, int maxHp = 100, int hunger = 80)
            => new NoneFacts { Now = now, Hp = hp, MaxHp = maxHp, Hunger = hunger };

        // 2a: FailRest (45s) before/after expiry.
        var ns1 = new NoneIssueState(1);
        var edge1 = new NoneRow { Kind = "place", Key = "edge:1,1", ExKey = "edge:1,1", EdgeRepair = true, Dist = 2f };
        var pN1 = ns1.DecideReflex(new[] { edge1 }, NF(10f), NP);
        ns1.NoteEnd(edge1.Key, 1, isDown: false, 10f, NP);
        bool nFailRest = pN1 != null && pN1.Rule == "N-둘레보수"
            && ns1.Excluded("edge:1,1", 54.9f) && !ns1.Excluded("edge:1,1", 55f)
            && ns1.ExcludedText(10f).Contains("실패")
            && ns1.DecideReflex(new[] { edge1 }, NF(20f), NP) == null
            && ns1.DecideReflex(new[] { edge1 }, NF(55f), NP) != null;

        // 2b: Down (isDown: true) -> NOT excluded.
        var ns2 = new NoneIssueState(2);
        ns2.DecideReflex(new[] { edge1 }, NF(10f), NP);
        ns2.NoteEnd(edge1.Key, 1, isDown: true, 10f, NP);
        bool nDown = !ns2.Excluded("edge:1,1", 10f) && ns2.DecideReflex(new[] { edge1 }, NF(11f), NP) != null;

        // 2c: CatEat repeat-done exception (2 completions within 30s -> NOT excluded).
        var ns3 = new NoneIssueState(3);
        var food = new NoneRow { Kind = "eat", Key = "eat:berry", ExKey = "eat:berry", HungerAdd = 10, EffectSeconds = 0, Heal = false };
        var pEat1 = ns3.DecideReflex(new[] { food }, NF(10f, hunger: 10), NP);
        ns3.NoteEnd(food.Key, 0, isDown: false, 11f, NP);
        var pEat2 = ns3.DecideReflex(new[] { food }, NF(15f, hunger: 10), NP);
        ns3.NoteEnd(food.Key, 0, isDown: false, 16f, NP);
        bool nCatEat = pEat1 != null && pEat1.Rule == "R4-배고파먹음"
            && pEat2 != null && pEat2.Rule == "R4-배고파먹음"
            && !ns3.Excluded("eat:berry", 16f);

        // 2d: RepeatDoneLimit (2 completions of edge repair within 30s -> deferred 45s, re-selectable after expiry).
        var ns4 = new NoneIssueState(4);
        ns4.DecideReflex(new[] { edge1 }, NF(10f), NP);
        ns4.NoteEnd(edge1.Key, 0, isDown: false, 12f, NP);
        bool notYet = !ns4.Excluded("edge:1,1", 12f);
        ns4.DecideReflex(new[] { edge1 }, NF(15f), NP);
        ns4.NoteEnd(edge1.Key, 0, isDown: false, 17f, NP);
        bool nRepeatLimit = notYet
            && ns4.Excluded("edge:1,1", 17f + 44.9f) && !ns4.Excluded("edge:1,1", 17f + 45f)
            && ns4.ExcludedText(18f).Contains("연속 완료 제한")
            && ns4.DecideReflex(new[] { edge1 }, NF(30f), NP) == null
            && ns4.DecideReflex(new[] { edge1 }, NF(62f), NP) != null;

        // 2e: EnemyNear (60s) before/after expiry.
        var ns5 = new NoneIssueState(5);
        var hotGrave = new NoneRow { Kind = "grave", Key = "grave:3,3", ExKey = "grave:3,3", OwnGrave = true, Dist = 3f, EnemyDist = 4f, OneHitEnemy = true };
        var safeGrave = new NoneRow { Kind = "grave", Key = "grave:3,3", ExKey = "grave:3,3", OwnGrave = true, Dist = 3f, EnemyDist = -1f };
        ns5.DecideReflex(new[] { hotGrave }, NF(10f), NP);
        bool nEnemyNear = ns5.Excluded("grave:3,3", 69.9f) && !ns5.Excluded("grave:3,3", 70f)
            && ns5.ExcludedText(10f).Contains("적 근처")
            && ns5.DecideReflex(new[] { safeGrave }, NF(50f), NP) == null
            && ns5.DecideReflex(new[] { safeGrave }, NF(70f), NP) != null;
        // inside the main base: left out while the enemy is in view, nothing kept once it is gone
        var nsHome = new NoneIssueState(51); hotGrave.InBase = true;
        bool homeOut = nsHome.DecideReflex(new[] { hotGrave }, NF(10f), NP) == null && nsHome.Excluded("grave:3,3", 10f);
        nEnemyNear &= homeOut && !nsHome.Excluded("grave:3,3", 10.1f) && nsHome.DecideReflex(new[] { safeGrave }, NF(11f), NP) != null;

        // 2f: Stale via Leave (5s, e.g. idle/tidy reflex) clears CommitKey and expires cleanly at now + 5f.
        var ns6 = new NoneIssueState(6);
        ns6.DecideReflex(new[] { edge1 }, NF(10f), NP);
        ns6.Leave(edge1.ExKey, 5f, "시작 전 조건 변경", 10f);
        bool nStale = ns6.CommitKey == ""
            && ns6.Excluded("edge:1,1", 14.9f) && !ns6.Excluded("edge:1,1", 15f)
            && ns6.DecideReflex(new[] { edge1 }, NF(12f), NP) == null
            && ns6.DecideReflex(new[] { edge1 }, NF(15f), NP) != null;

        Check(farmEligOnly && farmMinCap && farmIneligIgnored
            && nFailRest && nDown && nCatEat && nRepeatLimit && nEnemyNear && nStale,
            $"W4-8. Farm & NoneIssue StepDefer (farmElig={farmEligOnly} farmMin={farmMinCap} farmInelig={farmIneligIgnored} fail={nFailRest} down={nDown} eat={nCatEat} rep={nRepeatLimit} enemy={nEnemyNear} stale={nStale})");
    }

    // W4-9: BaseDig SuppressFailureReport Roslyn AST wiring and live suppression log.
    static void W4_9_BaseDigSuppressFailureReportAndAst()
    {
        // Roslyn AST wiring: AIBaseWidenRun.cs + AIBrain.cs.
        var widenTree = RoslynRules.Parse("AIBaseWidenRun.cs");
        var baseDigCls = widenTree.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "BaseDigSkill");

        // Property: public override bool SuppressFailureReport => _reportedTileFailure;
        var suppressProp = baseDigCls.Members.OfType<PropertyDeclarationSyntax>()
            .SingleOrDefault(p => p.Identifier.ValueText == "SuppressFailureReport");
        bool propOk = suppressProp != null
            && suppressProp.Modifiers.Any(m => m.IsKind(SyntaxKind.PublicKeyword))
            && suppressProp.Modifiers.Any(m => m.IsKind(SyntaxKind.OverrideKeyword))
            && suppressProp.Type.ToString() == "bool"
            && suppressProp.ExpressionBody != null
            && RoslynRules.Compact(suppressProp.ExpressionBody.Expression) == "_reportedTileFailure";

        // Exactly 3 AIPlanner.RecordFailure call statements inside BaseDigSkill, each immediately followed by `_reportedTileFailure = true;`.
        var recCalls = baseDigCls.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "AIPlanner.RecordFailure")).ToList();
        int followedByFlag = 0;
        foreach (var inv in recCalls)
        {
            var stmt = inv.Ancestors().OfType<StatementSyntax>().FirstOrDefault();
            if (stmt?.Parent is BlockSyntax blk)
            {
                int idx = blk.Statements.IndexOf(stmt);
                if (idx >= 0 && idx + 1 < blk.Statements.Count
                    && RoslynRules.Compact(blk.Statements[idx + 1]) == "_reportedTileFailure=true;")
                    followedByFlag++;
            }
        }
        int totalFlagAssigns = RoslynRules.CountAssignmentsTo(baseDigCls, "_reportedTileFailure");
        bool threeSitesOk = recCalls.Count == 3 && followedByFlag == 3 && totalFlagAssigns == 3;

        // AIBrain.OnSkillEnded guards AIPlanner.RecordFailure with s.SuppressFailureReport and logs suppressed BaseDig job failures.
        var brainTree = RoslynRules.Parse("AIBrain.cs");
        var onEnd = RoslynRules.FindMethod(brainTree, "OnSkillEnded", "AIBrain");
        bool brainGuardOk = RoslynRules.HasMemberAccess(onEnd, "s.SuppressFailureReport")
            && RoslynRules.OrderOk(onEnd,
                n => RoslynRules.MemberAccessSpan(n, "s.SuppressFailureReport"),
                n => RoslynRules.CallSpan(n, "AIPlanner.RecordFailure"))
            && RoslynRules.HasStringLiteral(onEnd, "SKILL-FAIL-SUPPRESSED");

        Check(propOk && threeSitesOk && brainGuardOk,
            $"W4-9. BaseDig SuppressFailureReport AST (prop={propOk} sites={recCalls.Count}/{followedByFlag}/{totalFlagAssigns} brainGuard={brainGuardOk})");
    }

    // W4-10: Permanent structural guards across Assets/AIPlayerSpike/Scripts/ (Roslyn AST allowlist).
    static void W4_10_PermanentStructuralGuardsAst()
    {
        var retiredNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "_excl", "OwnActs", "ActGather", "GatherScriptOwnRun", "MoveScriptOwnDest", "CleanFailText",
        };
        var retiredHits = new List<string>();
        var deferStringHits = new List<string>();

        foreach (var file in Directory.GetFiles(ScriptsRoot, "*.cs", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(ScriptsRoot, file).Replace('\\', '/');
            var root = RoslynRules.ParseFullPath(file);

            foreach (var tok in root.DescendantTokens())
            {
                if (tok.IsKind(SyntaxKind.IdentifierToken) && retiredNames.Contains(tok.ValueText))
                {
                    int line = tok.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    retiredHits.Add($"{rel}:{line}:{tok.ValueText}");
                }
            }

            if (!string.Equals(rel, "Core/AIStepDefer.cs", StringComparison.OrdinalIgnoreCase))
                CollectDeferWhyReasonChecks(root, rel, deferStringHits);
        }

        // StepScriptState must have 0 Exclude methods (string-only overload deleted permanently).
        var stepScript = RoslynRules.Parse("Core/AIStepScript.cs");
        var stepStateCls = stepScript.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "StepScriptState");
        int excludeMethods = stepStateCls.Members.OfType<MethodDeclarationSyntax>()
            .Count(m => m.Identifier.ValueText == "Exclude");

        // Self-check allowlist detector non-vacuity and precision on synthetic offending + allowed patterns.
        var synthetic = CSharpSyntaxTree.ParseText(@"
class Probe {
    System.Collections.Generic.Dictionary<string, StepDeferEntry> _m;
    static bool HardFail(string x) => false;
    string M() {
        if (TryGetDefer(""k"", 0f, out var ex)) {
            bool a = ex.Why == ""x"";
            bool b = ex.Reason != ""y"";
            bool c = ex.Why.StartsWith(""실패:"");
            bool d = ex.Reason.Contains(""도구"");
            int e = ex.Why.IndexOf(""z"");
            bool f = HardFail(ex.Why);
            switch (ex.Why) { case ""x"": break; }
            bool g = ex.Why is ""x"";
            bool h = string.Equals(ex.Reason, ""y"");
            string s = ex.Why;
            if (s.StartsWith(""실패:"")) {}
            // Allowed usages must produce 0 hits:
            string ok1 = $""{ex.Why}"";
            string ok2 = ""prefix: "" + ex.Reason;
            string ok3 = ex.Reason.Trim();
            if (!string.IsNullOrEmpty(ok3)) return ok3;
            string ok4 = """";
            ok4 = ex.Reason;
            if (ok4 != """") AIPlayerSpikeMod.Log($""msg {ok4}"");
        }
        foreach (var kv in _m) {
            if (kv.Value.Why == ""fight"") {}
        }
        return """";
    }
}").GetCompilationUnitRoot();
        var probeHits = new List<string>();
        CollectDeferWhyReasonChecks(synthetic, "<synthetic>", probeHits);
        bool detectorProven = probeHits.Count == 11;

        Check(retiredHits.Count == 0 && excludeMethods == 0 && deferStringHits.Count == 0 && detectorProven,
            $"W4-10. Permanent AST guards (retired={retiredHits.Count}[{string.Join(",", retiredHits)}] excludeOverloads={excludeMethods} deferStrChecks={deferStringHits.Count}[{string.Join(",", deferStringHits)}] detector={detectorProven}:{probeHits.Count}[{string.Join(",", probeHits)}])");
    }

    // Allowlist guard for StepDeferEntry.Why / .Reason (including local/field alias propagation) outside Core/AIStepDefer.cs.
    // Permits only interpolation, '+' concatenation, assignment/return/constructor forwarding, Trim*, emptiness checks, and log/format args.
    static void CollectDeferWhyReasonChecks(CompilationUnitSyntax root, string rel, List<string> hits)
    {
        var entryDicts = new HashSet<string>(StringComparer.Ordinal);
        var entryVars = new HashSet<string>(StringComparer.Ordinal);

        // 1) Collect fields/locals/parameters of StepDeferEntry or Dictionary<*, StepDeferEntry>.
        foreach (var vd in root.DescendantNodes().OfType<VariableDeclarationSyntax>())
        {
            string typeText = RoslynRules.Compact(vd.Type);
            if (typeText == "StepDeferEntry")
            {
                foreach (var v in vd.Variables) entryVars.Add(v.Identifier.ValueText);
            }
            else if (typeText.Contains("StepDeferEntry"))
            {
                foreach (var v in vd.Variables) entryDicts.Add(v.Identifier.ValueText);
            }
        }
        foreach (var pr in root.DescendantNodes().OfType<ParameterSyntax>())
        {
            string typeText = pr.Type != null ? RoslynRules.Compact(pr.Type) : "";
            if (typeText == "StepDeferEntry") entryVars.Add(pr.Identifier.ValueText);
            else if (typeText.Contains("StepDeferEntry")) entryDicts.Add(pr.Identifier.ValueText);
        }

        // 2) Collect out variables from TryGetDefer / _defer.TryGet / _defer.TryGetRaw.
        foreach (var inv in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            bool isDeferGet = RoslynRules.MatchesCall(inv, "TryGetDefer")
                || RoslynRules.MatchesCall(inv, "_defer.TryGet")
                || RoslynRules.MatchesCall(inv, "_defer.TryGetRaw")
                || (inv.Expression is MemberAccessExpressionSyntax ma
                    && (ma.Name.Identifier.ValueText == "TryGet" || ma.Name.Identifier.ValueText == "TryGetRaw")
                    && RoslynRules.Compact(ma.Expression).IndexOf("defer", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!isDeferGet) continue;
            foreach (var arg in inv.ArgumentList.Arguments)
            {
                if (!arg.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)) continue;
                if (arg.Expression is DeclarationExpressionSyntax decl && decl.Designation is SingleVariableDesignationSyntax svd)
                    entryVars.Add(svd.Identifier.ValueText);
                else if (arg.Expression is IdentifierNameSyntax id)
                    entryVars.Add(id.Identifier.ValueText);
            }
        }

        // 3) Collect foreach loop variables over StepDeferEntry dictionaries/collections.
        var dictLoopVars = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fe in root.DescendantNodes().OfType<ForEachStatementSyntax>())
        {
            string expr = RoslynRules.Compact(fe.Expression);
            if (entryDicts.Contains(expr))
                dictLoopVars.Add(fe.Identifier.ValueText);
        }

        bool IsDeferEntryExpr(ExpressionSyntax expr)
        {
            if (expr is ParenthesizedExpressionSyntax pe) return IsDeferEntryExpr(pe.Expression);
            if (expr is IdentifierNameSyntax id) return entryVars.Contains(id.Identifier.ValueText);
            if (expr is MemberAccessExpressionSyntax ma
                && ma.Name.Identifier.ValueText == "Value"
                && ma.Expression is IdentifierNameSyntax kv
                && dictLoopVars.Contains(kv.Identifier.ValueText))
                return true;
            if (expr is ElementAccessExpressionSyntax ea && entryDicts.Contains(RoslynRules.Compact(ea.Expression)))
                return true;
            return false;
        }

        // Propagate StepDeferEntry variable aliases (e.g. var copy = ex;).
        bool entryAdded;
        do
        {
            entryAdded = false;
            foreach (var v in root.DescendantNodes().OfType<VariableDeclaratorSyntax>())
            {
                if (v.Initializer != null && IsDeferEntryExpr(v.Initializer.Value))
                    entryAdded |= entryVars.Add(v.Identifier.ValueText);
            }
        } while (entryAdded);

        static SyntaxNode UnwrapTransparent(SyntaxNode node)
        {
            SyntaxNode cur = node;
            while (true)
            {
                if (cur.Parent is ParenthesizedExpressionSyntax p) { cur = p; continue; }
                if (cur.Parent is MemberAccessExpressionSyntax trimMa
                    && trimMa.Expression == cur
                    && (trimMa.Name.Identifier.ValueText == "Trim" || trimMa.Name.Identifier.ValueText == "TrimStart" || trimMa.Name.Identifier.ValueText == "TrimEnd")
                    && trimMa.Parent is InvocationExpressionSyntax trimInv && trimInv.Expression == trimMa)
                {
                    cur = trimInv;
                    continue;
                }
                if (cur.Parent is BinaryExpressionSyntax coal && coal.IsKind(SyntaxKind.CoalesceExpression))
                {
                    cur = coal;
                    continue;
                }
                if (cur.Parent is ConditionalExpressionSyntax cond && (cond.WhenTrue == cur || cond.WhenFalse == cur))
                {
                    cur = cond;
                    continue;
                }
                break;
            }
            return cur;
        }

        static bool IsEmptyOrNullLiteral(ExpressionSyntax expr)
        {
            while (expr is ParenthesizedExpressionSyntax pe) expr = pe.Expression;
            if (expr is LiteralExpressionSyntax lit)
            {
                if (lit.IsKind(SyntaxKind.NullLiteralExpression)) return true;
                if (lit.IsKind(SyntaxKind.StringLiteralExpression) && lit.Token.ValueText == "") return true;
            }
            string c = RoslynRules.Compact(expr);
            return c == "string.Empty" || c == "String.Empty";
        }

        static bool IsAllowedInvocation(InvocationExpressionSyntax inv)
        {
            string call = RoslynRules.Compact(inv.Expression);
            if (call == "string.IsNullOrEmpty" || call == "String.IsNullOrEmpty"
                || call == "string.IsNullOrWhiteSpace" || call == "String.IsNullOrWhiteSpace"
                || call == "string.Format" || call == "String.Format"
                || call == "string.Concat" || call == "String.Concat"
                || call == "string.Join" || call == "String.Join"
                || call == "AIPlayerSpikeMod.Log" || call == "AITestSwitches.Write")
                return true;
            if (inv.Expression is MemberAccessExpressionSyntax ma)
            {
                string m = ma.Name.Identifier.ValueText;
                if (m == "Append" || m == "AppendLine") return true;
            }
            return false;
        }

        static bool IsValueRead(IdentifierNameSyntax id)
        {
            if (id.Parent is MemberAccessExpressionSyntax ma && ma.Name == id) return false;
            if (id.Parent is NameColonSyntax nc && nc.Name == id) return false;
            if (id.Parent is AssignmentExpressionSyntax assign && assign.Left == id
                && assign.IsKind(SyntaxKind.SimpleAssignmentExpression)) return false;
            if (id.Parent is ArgumentSyntax arg && arg.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)) return false;
            if (id.Parent is TypeSyntax || id.Parent is QualifiedNameSyntax) return false;
            return true;
        }

        static bool IsAllowedUsage(SyntaxNode cur, out string violation)
        {
            violation = null;
            var parent = cur.Parent;

            if (parent is InterpolationSyntax) return true;
            if (parent is BinaryExpressionSyntax addBin && addBin.IsKind(SyntaxKind.AddExpression)) return true;
            if (parent is EqualsValueClauseSyntax eq && eq.Value == cur && eq.Parent is VariableDeclaratorSyntax) return true;
            if (parent is AssignmentExpressionSyntax assign && assign.Right == cur
                && (assign.IsKind(SyntaxKind.SimpleAssignmentExpression) || assign.IsKind(SyntaxKind.AddAssignmentExpression)))
                return true;
            if (parent is ReturnStatementSyntax || parent is ArrowExpressionClauseSyntax || parent is YieldStatementSyntax) return true;
            if (parent is InitializerExpressionSyntax) return true;
            if (parent is ArgumentSyntax tupArg && tupArg.Parent is TupleExpressionSyntax) return true;
            if (parent is ArgumentSyntax ctorArg && ctorArg.Parent is ArgumentListSyntax ctorAl && ctorAl.Parent is ObjectCreationExpressionSyntax) return true;

            if (parent is ArgumentSyntax callArg && callArg.Parent is ArgumentListSyntax callAl && callAl.Parent is InvocationExpressionSyntax inv)
            {
                if (IsAllowedInvocation(inv)) return true;
                violation = "call:" + RoslynRules.Compact(inv.Expression);
                return false;
            }

            if (parent is BinaryExpressionSyntax eqBin
                && (eqBin.IsKind(SyntaxKind.EqualsExpression) || eqBin.IsKind(SyntaxKind.NotEqualsExpression)))
            {
                var other = eqBin.Left == cur ? eqBin.Right : eqBin.Left;
                if (IsEmptyOrNullLiteral(other)) return true;
                violation = eqBin.OperatorToken.ValueText;
                return false;
            }

            if (parent is IsPatternExpressionSyntax) { violation = "is"; return false; }
            if (parent is SwitchStatementSyntax || parent is SwitchExpressionSyntax) { violation = "switch"; return false; }
            if (parent is MemberAccessExpressionSyntax callMa && callMa.Expression == cur)
            {
                violation = callMa.Name.Identifier.ValueText;
                return false;
            }

            violation = parent != null ? parent.Kind().ToString() : "unknown";
            return false;
        }

        // 4) Analyze each executable scope (methods, constructors, accessors, expression-bodied properties) with local/field alias propagation.
        foreach (var typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            var fieldNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in typeDecl.Members.OfType<FieldDeclarationSyntax>())
                foreach (var v in f.Declaration.Variables) fieldNames.Add(v.Identifier.ValueText);

            var scopes = new List<SyntaxNode>();
            foreach (var m in typeDecl.Members)
            {
                if (m is BaseMethodDeclarationSyntax) scopes.Add(m);
                else if (m is PropertyDeclarationSyntax prop)
                {
                    if (prop.ExpressionBody != null) scopes.Add(prop);
                    else if (prop.AccessorList != null)
                        foreach (var acc in prop.AccessorList.Accessors) scopes.Add(acc);
                }
            }

            var taintedFields = new HashSet<string>(StringComparer.Ordinal);
            bool fieldAdded;
            var scopeLocals = new Dictionary<SyntaxNode, HashSet<string>>();
            foreach (var sc in scopes) scopeLocals[sc] = new HashSet<string>(StringComparer.Ordinal);

            do
            {
                fieldAdded = false;
                foreach (var sc in scopes)
                {
                    var locals = scopeLocals[sc];
                    bool localAdded;
                    do
                    {
                        localAdded = false;
                        foreach (var node in sc.DescendantNodes())
                        {
                            bool isSeed = node is MemberAccessExpressionSyntax ma
                                && (ma.Name.Identifier.ValueText == "Why" || ma.Name.Identifier.ValueText == "Reason")
                                && IsDeferEntryExpr(ma.Expression);
                            bool isAlias = !isSeed && node is IdentifierNameSyntax id
                                && (locals.Contains(id.Identifier.ValueText) || taintedFields.Contains(id.Identifier.ValueText))
                                && IsValueRead(id);
                            if (!isSeed && !isAlias) continue;

                            var cur = UnwrapTransparent(node);
                            if (cur.Parent is EqualsValueClauseSyntax eq && eq.Value == cur && eq.Parent is VariableDeclaratorSyntax vd)
                                localAdded |= locals.Add(vd.Identifier.ValueText);
                            else if (cur.Parent is AssignmentExpressionSyntax assign && assign.Right == cur && assign.IsKind(SyntaxKind.SimpleAssignmentExpression))
                            {
                                if (assign.Left is IdentifierNameSyntax lhsId)
                                {
                                    string name = lhsId.Identifier.ValueText;
                                    if (fieldNames.Contains(name)) fieldAdded |= taintedFields.Add(name);
                                    else localAdded |= locals.Add(name);
                                }
                                else if (assign.Left is MemberAccessExpressionSyntax lhsMa && lhsMa.Expression is ThisExpressionSyntax)
                                {
                                    fieldAdded |= taintedFields.Add(lhsMa.Name.Identifier.ValueText);
                                }
                            }
                        }
                    } while (localAdded);
                }
            } while (fieldAdded);

            foreach (var sc in scopes)
            {
                var locals = scopeLocals[sc];
                foreach (var node in sc.DescendantNodes())
                {
                    bool isSeed = node is MemberAccessExpressionSyntax ma
                        && (ma.Name.Identifier.ValueText == "Why" || ma.Name.Identifier.ValueText == "Reason")
                        && IsDeferEntryExpr(ma.Expression);
                    bool isAlias = !isSeed && node is IdentifierNameSyntax id
                        && (locals.Contains(id.Identifier.ValueText) || taintedFields.Contains(id.Identifier.ValueText))
                        && IsValueRead(id);
                    if (!isSeed && !isAlias) continue;

                    var cur = UnwrapTransparent(node);
                    if (!IsAllowedUsage(cur, out string violation))
                    {
                        int line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                        hits.Add($"{rel}:{line}:{RoslynRules.Compact(node)}({violation})");
                    }
                }
            }
        }
    }
}
