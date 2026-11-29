// GHW: a held head is followed only through an exit on the way to it (실기 10판 B3, 2026-11-13; Core/AIGatherHead.cs OnWay).
// Ground: evidence-live10/seg-on-gs1-b3-try2.log 1120.6~1128.7 — spaces 164 (big) and 500 (a junction) touch, and a
// two-cell corridor (19,38)-(20,38) joins them too. The head (34,29) lies past 500's south exit (21,34). That exit was not
// usable (left out: the careful state, an enemy within DangerTiles; the look's excluded count went 8 → 9 on entering 500),
// so in 500 the head-keep took the corridor back into 164 ('출구까지 3 + 갈래 끝까지 23칸': its 23 walked back through 500
// itself), and in 164 the contact into 500 ('1 + 22') again: 18 answers in 6 s, until the wander watch.
// The steps are those of the log and of the observed map at the end of the run (evidence-live10/ai-records, the
// reconstruction in impl-1.md): the body's own way from (19,36) 22, from (19,37) 23; the corridor's gate (20,38) without
// 500 29.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class HeadWayTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    // the rule off: every exit is on the way (the script as it was)
    static readonly GatherScriptParams Off = new GatherScriptParams { HeadDetourTiles = 100000f };
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));

    static GatherRow Exit(int gx, int gy, int gateSteps, int path, int fx, int fy, int toHead = -1, int toHeadOut = -1, bool entrance = false, float enemy = -1f)
    {
        string key = $"travel:turn:169:1#{gx}#{gy}:{gx},{gy}";
        return new GatherRow { Kind = "travel_turn", Key = key, Dist = gateSteps, ExKey = GatherScriptState.ExKeyOf("travel_turn", key, "TinOre", gx, gy), X = gx, Y = gy,
            ExitMark = AIExploreJudge.ExitNew, Path = path, GateSteps = gateSteps, ToHead = toHead, ToHeadOut = toHeadOut, Visits = 0, Entrance = entrance,
            FX = fx, FY = fy, HasFrontier = true, EnemyDist = enemy };
    }
    static GatherFacts F(float now, float x, float y, int hp, int headWalk = -1)
        => new GatherFacts { Now = now, X = x, Y = y, Hp = hp, MaxHp = 107, Hunger = 98, EnemyDist = 10.2f, GoalCount = 0, SeenCells = 100, HeadWalk = headWalk };
    static string Gate(List<GatherRow> rows, GatherPick p) => p.Index < 0 ? "none" : $"{rows[p.Index].X},{rows[p.Index].Y}";

    public static void Run() { B3Live10(); OnTheWay(); RankWithoutSpace(); NotMeasured(); StepsAvoiding(); Wiring(); B3Live11(); HeadMoved(); MovedEveryLook(); Live12(); WayIn(); }

    // ---- 실기 12판 (evidence-live12; impl-3.md): in normal exploration the head went on 4-6 tiles between two let-goes and the
    // second was counted as 'the same ground' (HeadMatchTiles 8) — 120 s given up in gd1 2706.9, B2r 3522.3, B3 1차 3696.1. The same
    // ground is now within HeadAgainTiles (3). Each look: rows (gate, steps to it, the new ground through it, its way there
    // without the space, the body's own way); a let-go when the head moved (no exit on the way measured to where it was), a
    // head-keep pick that follows it, or a 'not offered' let-go (no exit leads within 8 of it)
    static GatherRow W(int gx, int gy, int gs, int fx, int fy, int toOut) => Exit(gx, gy, gs, gs + 20, fx, fy, toHead: toOut, toHeadOut: toOut);
    static bool Scene12(GatherScriptParams prm, (float x, float y)[] body, List<GatherRow>[] looks, int[] walk, out string why)
    {
        var st = new GatherScriptState(3023559897); why = "";
        for (int i = 0; i < looks.Length; i++) { var p = st.Decide(looks[i], F(100f + i * 1.2f, body[i].x, body[i].y, 107, st.HeadOn ? walk[i] : -1), prm); why = p.Why; }
        return why.Contains("전에도 같은 갈래를 이렇게 놓음");
    }
    static void Live12()
    {
        var old = new GatherScriptParams { HeadAgainTiles = 8f };
        // gd1 1차 2703.7~2706.9: head (-80,47) → kept to (-82,48) → moved to (-88,48), let go, set (-89,46) → moved to (-94,47), let go
        var gdB = new (float, float)[] { (-70, 44), (-74, 46), (-78, 47), (-84, 47) };
        List<GatherRow>[] Gd() => new[] {
            new List<GatherRow> { W(-80, 47, 8, -80, 47, -1), W(-60, 30, 9, -50, 20, -1) },
            new List<GatherRow> { W(-82, 48, 6, -82, 48, 1) },
            new List<GatherRow> { W(-89, 46, 9, -88, 48, 40) },
            new List<GatherRow> { W(-96, 28, 12, -94, 47, 40), W(-96, 40, 13, -112, 27, 40) } };
        int[] gdW = { -1, 10, 6, 6 };
        bool gdOld = Scene12(old, gdB, Gd(), gdW, out _), gdNew = Scene12(P, gdB, Gd(), gdW, out string gdWhy);
        // B2r 3519.2~3522.3: moved to (-11,51), let go, set again → kept (-11,52) → (-12,55) → not offered at (-12,55)
        var b2B = new (float, float)[] { (-15, 40), (-13, 40), (-15, 44), (-14, 45), (-13, 46) };
        List<GatherRow>[] B2() => new[] {
            new List<GatherRow> { W(-8, 39, 4, -6, 48, -1) },
            new List<GatherRow> { W(-13, 40, 2, -11, 51, 40) },
            new List<GatherRow> { W(-15, 44, 2, -11, 52, 9) },
            new List<GatherRow> { W(-14, 45, 1, -12, 55, 10) },
            new List<GatherRow> { W(-13, 46, 1, 1, 51, 20) } };
        int[] b2W = { -1, 10, 9, 10, 10 };
        bool b2Old = Scene12(old, b2B, B2(), b2W, out _), b2New = Scene12(P, b2B, B2(), b2W, out string b2Why);
        // B3 1차 3691.9~3696.1: head (-46,4) → moved to (-47,-3), let go, set (-48,-3) → kept (-49,-7) → (-49,-9) → not offered
        var b3B = new (float, float)[] { (-49, 12), (-50, 8), (-52, 4), (-51, 2), (-51, -1), (-52, 1) };
        List<GatherRow>[] B3() => new[] {
            new List<GatherRow> { W(-49, 10, 2, -46, 4, -1) },
            new List<GatherRow> { W(-49, 10, 2, -46, 4, 6) },
            new List<GatherRow> { W(-52, 4, 3, -47, -3, 40) },
            new List<GatherRow> { W(-51, 2, 2, -49, -7, 9) },
            new List<GatherRow> { W(-51, -1, 2, -49, -9, 8) },
            new List<GatherRow> { W(-52, 1, 1, -35, 2, 20) } };
        int[] b3W = { -1, 8, 7, 9, 8, 10 };
        bool b3Old = Scene12(old, b3B, B3(), b3W, out _), b3New = Scene12(P, b3B, B3(), b3W, out string b3Why);
        Program.Check(gdOld && b2Old && b3Old, $"GHW 12판 (before, HeadAgainTiles 8): the head that went on 4-6 tiles is given up as 'the same ground' in gd1 {gdOld}, B2r {b2Old}, B3 {b3Old}");
        Program.Check(!gdNew && !b2New && !b3New, $"GHW 12판: a head that went on 4-6 tiles between two let-goes is not given up (gd1 / B2r / B3): {gdWhy} | {b2Why} | {b3Why}");
    }

    // ---- 실기 11판 B3 1차 (evidence-live11/seg-on-gs1-b3-try1.log 972.8~977.2): in 224 the exit into 235 (-22,-47) leads to the
    // new ground (-3,-52) — the score sets it as the head; in 235 its one exit back (-23,-48) leads elsewhere, so the head is
    // 'not offered' and let go (no give-up); back in 224 the score sets the same ground again: 18 picks in 4.4 s. Now the second
    // such let-go of the ground within HeadAgainSeconds gives it up, and 224 takes its other exit.
    // impl-2-review 고치면 좋음 3: the ground as the log and the end map have it — 224's other exit (-21,-44) and 235's one exit back
    // lead only to (2,-32), given up at 920.0 (#342), so both carry + 포기한 갈래 근처 as in the log
    static List<GatherRow> In224() => new List<GatherRow> { Exit(-22, -47, 1, 38, -3, -52), Exit(-21, -44, 2, 51, 2, -32) };
    static List<GatherRow> In235() => new List<GatherRow> { Exit(-23, -48, 1, 57, 2, -32) };
    static List<string> Run11(GatherScriptParams prm, out GatherScriptState st, out List<GatherPick> picks)
    {
        st = new GatherScriptState(2190740761); var seq = new List<string>(); picks = new List<GatherPick>(); float t = 972.8f;
        // 920.0 #342: (2,-32) given up (its only exit reached it back through the space: 4 + 29, the body 25)
        st.Decide(new List<GatherRow> { Exit(-14, -31, 4, 33, 2, -32) }, F(919.0f, -14f, -27f, 100), prm);
        st.Decide(new List<GatherRow> { Exit(-14, -31, 4, 33, 2, -32, toHead: 29, toHeadOut: 29) }, F(920.0f, -14f, -27f, 100, headWalk: 15), prm);
        for (int i = 0; i < 8; i++)
        {
            bool in224 = i % 2 == 0; var rows = in224 ? In224() : In235();
            var p = st.Decide(rows, F(t, in224 ? -22f : -23f, in224 ? -45f : -48f, 100), prm);
            seq.Add(Gate(rows, p)); picks.Add(p); t += 0.25f;
            if (Gate(rows, p) == "-21,-44") break;   // left the two spaces
        }
        return seq;
    }
    static void B3Live11()
    {
        var before = Run11(new GatherScriptParams { HeadAgainSeconds = 0f }, out _, out _);
        Program.Check(before.Take(6).SequenceEqual(new[] { "-22,-47", "-23,-48", "-22,-47", "-23,-48", "-22,-47", "-23,-48" }),
            "GHW B3 11판 (before, HeadAgainSeconds 0): 224 sets the head again each time 235 lets it go — the two spaces in turn: " + string.Join(" ", before));
        var after = Run11(P, out var st, out var ps);
        Program.Check(st.GaveUpNear(2f, -32f, 974f, P) && ps[1].Why.Contains("포기한 갈래 근처")
            && after.SequenceEqual(new[] { "-22,-47", "-23,-48", "-22,-47", "-23,-48", "-21,-44" }) && ps[3].Why.Contains("초 전에도 같은 갈래를 이렇게 놓음") && st.GaveUpNear(-3f, -52f, 974f, P),
            "GHW B3 11판: the second let-go of (-3,-52) within 20 s gives it up and 224 takes its other exit: " + string.Join(" ", after) + " / " + ps[3].Why);
    }

    // ---- 실기 11판 (impl-1-review 고치면 좋음 4): the head moved this look more than HeadArriveTiles (B2r #212 (-6,48)→(-11,51)) —
    // ToHeadOut / HeadWalk were measured to where it was, so no exit is left out as not on the way; a head that stayed is
    // given up as before
    static void HeadMoved()
    {
        var r0 = new List<GatherRow> { Exit(0, 0, 2, 30, 0, 30), Exit(-5, 0, 5, 60, -40, 0) };
        var st = new GatherScriptState(3); st.Decide(r0, F(10f, 0f, 0f, 100), P);
        var moved = new List<GatherRow> { Exit(2, 1, 11, 34, 5, 33, toHead: 23, toHeadOut: 23) };
        var p = st.Decide(moved, F(11f, 0f, 5f, 100, headWalk: 10), P);
        Program.Check(st.HeadOn && st.HeadX == 5 && st.HeadY == 33 && !st.GaveUpNear(5f, 33f, 11.5f, P) && p.Why.Contains("옮겨 가 옛 자리로 잰 값"),
            $"GHW head moved (review 4): the head moved (0,30)→(5,33) this look; 11 + 23 against 10 measured to the old place is only let go, nothing given up (the score sets it again): {p.Rule} head ({st.HeadX},{st.HeadY}) / {p.Why}");
        // impl-2-review 고치면 좋음 1: the head goes to and fro, (5,33)→(1,30)→(5,33): the let-go at (5,33) again within
        // HeadAgainSeconds and HeadAgainTiles → given up (a head that only went on, (5,33)→(1,30), is not: 실기 12판)
        var on = new List<GatherRow> { Exit(2, 1, 11, 34, 1, 30, toHead: 23, toHeadOut: 23) };
        var po = st.Decide(on, F(12f, 0f, 5f, 100, headWalk: 10), P);
        var back = new List<GatherRow> { Exit(2, 1, 11, 34, 5, 33, toHead: 23, toHeadOut: 23) };
        var pa = st.Decide(back, F(13f, 0f, 5f, 100, headWalk: 10), P);
        Program.Check(!po.Why.Contains("전에도 같은 갈래") && st.GaveUpNear(5f, 33f, 13.5f, P) && pa.Why.Contains("초 전에도 같은 갈래를 이렇게 놓음"),
            "GHW head moved (review 2-1): went on (1,30) — let go only; back at (5,33) within 20 s — given up: " + po.Why + " | " + pa.Why);
        var st2 = new GatherScriptState(3); st2.Decide(r0, F(10f, 0f, 0f, 100), P);
        var stayed = new List<GatherRow> { Exit(2, 1, 11, 34, 1, 31, toHead: 23, toHeadOut: 23) };
        var p2 = st2.Decide(stayed, F(11f, 0f, 5f, 100, headWalk: 10), P);
        Program.Check(!st2.HeadOn && p2.Why.Contains("이어 가는 출구가 빠졌거나 없음"), "GHW head moved (review 4): a head that moved a tile only is given up as before: " + p2.Why);
    }

    // impl-2-review 고치면 좋음 1 (the reviewer's probe 4): the 10판 B3 numbers, but 500's exit tells the same ground 3+ cells away
    // ((31,32) against 164's (34,29)) — the head moves every look. Skipping OnWay on each moved look brought the R6c-갈래유지
    // to-and-fro back; now a moved look with no exit on the way lets the head go and counts it, and the second such let-go in
    // 500 gives the ground up
    static void MovedEveryLook()
    {
        var st = new GatherScriptState(1634996169); var seq = new List<string>();
        st.Decide(In476(), F(1118.9f, 17f, 34f, 25), P);
        float t = 1120.6f; bool gave = false;
        for (int i = 0; i < 6; i++)
        {
            bool in500 = i % 2 == 0;
            var rows = in500 ? In500(st.HeadOn) : In164(st.HeadOn);
            if (in500) foreach (var r in rows) { r.FX = 31; r.FY = 32; }
            var p = st.Decide(rows, F(t, 19f, in500 ? 36f : 37f, 42, st.HeadOn ? (in500 ? 22 : 23) : -1), P);
            seq.Add(Gate(rows, p) + (p.Rule == "R6c-갈래유지" ? "*" : ""));
            if (st.GaveUpNear(31f, 32f, t + 0.1f, P)) gave = true;
            t += 0.7f;
            if (Gate(rows, p) == "11,34") break;
        }
        Program.Check(gave && seq.Count(s => s == "20,38*") == 0 && seq.Contains("11,34"),
            "GHW moved every look (review 2-1): 500 never takes the corridor back by the head-keep, the ground is given up and 164 goes elsewhere: " + string.Join(" ", seq));
    }

    // the looks of the log: 476 sets the head, 183/164 and 500 in turn
    static List<GatherRow> In476() => new List<GatherRow> { Exit(17, 35, 2, 29, 34, 29), Exit(14, 32, 9, 60, 3, 44) };
    // 164 at (19,37): the contact into 500 (1 + 22, also without 164), the corridor it came in by, a way west to other new ground
    static List<GatherRow> In164(bool headOn) => new List<GatherRow> {
        Exit(19, 38, 1, 25, 34, 29, headOn ? 24 : -1, headOn ? 24 : -1, entrance: true),
        Exit(19, 36, 1, 23, 34, 29, headOn ? 22 : -1, headOn ? 22 : -1),
        Exit(11, 34, 9, 40, 3, 44, headOn ? 28 : -1, headOn ? 28 : -1) };
    // 500 at (19,36): the contact back into 164 (the way in), the corridor back into 164 (3 + 23; 29 without 500), the south
    // exit that goes on (4 + 18) — beside an enemy (5 tiles) in the careful state
    static List<GatherRow> In500(bool headOn) => new List<GatherRow> {
        Exit(18, 36, 1, 38, 34, 29, headOn ? 23 : -1, headOn ? 25 : -1, entrance: true),
        Exit(20, 38, 3, 32, 34, 29, headOn ? 23 : -1, headOn ? 29 : -1),
        Exit(21, 34, 4, 22, 34, 29, headOn ? 18 : -1, headOn ? 18 : -1, enemy: 5f) };

    static (List<string> seq, GatherScriptState st, List<GatherPick> picks) Run10(GatherScriptParams prm, int looks = 6)
    {
        var st = new GatherScriptState(1634996169); var seq = new List<string>(); var picks = new List<GatherPick>();
        // health 25/107 (after the fight at 1112): the careful state starts
        var r0 = In476(); var p0 = st.Decide(r0, F(1118.9f, 17f, 34f, 25), prm); seq.Add(Gate(r0, p0)); picks.Add(p0);
        float t = 1120.6f;
        for (int i = 0; i < looks; i++)
        {
            bool in500 = i % 2 == 0;
            var rows = in500 ? In500(st.HeadOn) : In164(st.HeadOn);
            var p = st.Decide(rows, F(t, 19f, in500 ? 36f : 37f, 42, st.HeadOn ? (in500 ? 22 : 23) : -1), prm);
            seq.Add(Gate(rows, p)); picks.Add(p);
            t += 0.7f;
        }
        return (seq, st, picks);
    }

    static void B3Live10()
    {
        var (before, _, bp) = Run10(Off);
        int flips = 0; for (int i = 3; i < before.Count; i++) if (before[i] == before[i - 2] && before[i] != before[i - 1]) flips++;
        Program.Check(before[0] == "17,35" && before.Skip(1).Take(4).SequenceEqual(new[] { "20,38", "19,36", "20,38", "19,36" }) && bp[1].Rule == "R6c-갈래유지" && bp[2].Rule == "R6c-갈래유지",
            "GHW B3 (before, the rule off): with the south exit left out near the enemy, 500 takes the corridor back and 164 the contact into 500, in turn: " + string.Join(" ", before));

        var (after, st, ap) = Run10(P, 2);   // 500, then 164 (from there the body goes west, not back)
        bool backTo500 = after[2] == "19,36";
        Program.Check(after[1] == "20,38" && ap[1].Why.Contains("이어 가는 출구가 빠졌거나 없음") && ap[1].Why.Contains("몸에서 바로 22칸") && ap[1].Why.Contains("갈래로 정하지 않음")
            && st.GaveUpNear(34f, 29f, 1121f, P),
            "GHW B3: in 500 no usable exit is on the way to (34,29) (the corridor back: 3 + 29 against 22 from the body) — the head is given up, the corridor walked without a head: " + ap[1].Rule + " / " + ap[1].Why);
        Program.Check(!backTo500 && after[2] == "11,34",
            "GHW B3: back in 164 the contact into 500 is not set out for again — the way to other new ground is taken: " + string.Join(" ", after));

        // what is left (impl-1.md 남은 위험): when every exit of 164 leads only to the given-up ground, no head is held but the
        // exits are still walked (an exit that only leads to a given-up ground is walked without setting it as the head,
        // Core/AIGatherHead.cs) — the to-and-fro goes on by score until the wander watch ends it
        var st2 = new GatherScriptState(1634996169); var seq2 = new List<string>(); int watch = -1;
        st2.Decide(In476(), F(1118.9f, 17f, 34f, 25), P);
        float t = 1120.6f;
        for (int i = 0; i < 10; i++)
        {
            bool in500 = i % 2 == 0;
            var rows = in500 ? In500(st2.HeadOn) : In164(st2.HeadOn).Take(2).ToList();
            var p = st2.Decide(rows, F(t, 19f, in500 ? 36f : 37f, 42, st2.HeadOn ? (in500 ? 22 : 23) : -1), P);
            seq2.Add(Gate(rows, p) + (p.Rule == "R6c-갈래유지" ? "*" : ""));
            if (watch < 0 && (p.Why ?? "").Contains("자체 복구")) watch = i;
            t += 0.7f;
        }
        Program.Check(!seq2.Skip(1).Any(s => s.EndsWith("*")) && watch >= 0 && watch <= P.LoopPicks + 1,
            $"GHW B3 (nothing else to go to): after the give-up no exit is taken by the head-keep (*); the wander watch ends the to-and-fro at look {watch}: {string.Join(" ", seq2)}");
    }

    // a held head: the exit back through the space reads shorter unmeasured (3 + 17 = 20) than the way on (4 + 18 = 22) — only
    // the way on is on the way (the back exit is 3 + 29 without the space, the body's own way 20)
    static void OnTheWay()
    {
        var st = new GatherScriptState(3);
        var r0 = new List<GatherRow> { Exit(0, 0, 2, 30, 30, 0), Exit(-5, 0, 5, 60, -40, 0) };
        st.Decide(r0, F(10f, 0f, 0f, 100), P);
        var rows = new List<GatherRow> { Exit(2, 1, 3, 32, 30, 0, toHead: 17, toHeadOut: 29), Exit(3, -1, 4, 22, 30, 0, toHead: 18, toHeadOut: 18) };
        var p = st.Decide(rows, F(11f, 1f, 0f, 100, headWalk: 20), P);
        var pOld = new GatherScriptState(3); pOld.Decide(r0, F(10f, 0f, 0f, 100), Off);
        var q = pOld.Decide(new List<GatherRow> { Exit(2, 1, 3, 32, 30, 0, toHead: 17), Exit(3, -1, 4, 22, 30, 0, toHead: 18) }, F(11f, 1f, 0f, 100), Off);   // as it was: no ToHeadOut, no HeadWalk
        Program.Check(Gate(rows, p) == "3,-1" && p.Rule == "R6c-갈래유지" && st.HeadOn && q.Index == 0,
            $"GHW on the way: the held head goes on through the exit on the way (4 + 18), not the one that reaches it back through the space (3 + 17, 29 without it); rule off: {(q.Index == 0 ? "2,1" : "3,-1")}");
        // within HeadDetourTiles of the body's way: still on the way (a gate a few steps off the shortest line)
        var st2 = new GatherScriptState(3); st2.Decide(r0, F(10f, 0f, 0f, 100), P);
        var rows2 = new List<GatherRow> { Exit(2, 1, 3, 32, 30, 0, toHead: 23, toHeadOut: 23) };
        var p2 = st2.Decide(rows2, F(11f, 1f, 0f, 100, headWalk: 20), P);
        Program.Check(p2.Rule == "R6c-갈래유지" && st2.HeadOn, $"GHW on the way: an exit {3 + 23 - 20} steps longer than the body's own way (at most {P.HeadDetourTiles}) keeps the head: {p2.Rule}");
        // no way without the space (-2): not on the way
        var st3 = new GatherScriptState(3); st3.Decide(r0, F(10f, 0f, 0f, 100), P);
        var rows3 = new List<GatherRow> { Exit(2, 1, 3, 32, 30, 0, toHead: 17, toHeadOut: -2) };
        var p3 = st3.Decide(rows3, F(11f, 1f, 0f, 100, headWalk: 20), P);
        Program.Check(!st3.HeadOn && p3.Why.Contains("길 없음") && st3.GaveUpNear(30f, 0f, 12f, P), "GHW on the way: an exit that reaches the head only back through the space (no way without it) gives the head up: " + p3.Why);
    }

    // 검수 1-1 (impl-1-review.md 고치면 좋음 1, the reviewer's probe 2 A): two exits both on the way — one reaches the head back
    // through the space (1 + 17 free, 1 + 26 without the space: 27 ≤ 22 + 6), the other goes on (4 + 18 = 22). The rank is by
    // the way without the space: the one that goes on (it was 1 + 17 first before)
    static void RankWithoutSpace()
    {
        var r0 = new List<GatherRow> { Exit(0, 0, 2, 30, 30, 0), Exit(-5, 0, 5, 60, -40, 0) };
        var st = new GatherScriptState(3); st.Decide(r0, F(10f, 0f, 0f, 100), P);
        var rows = new List<GatherRow> { Exit(2, 1, 1, 30, 30, 0, toHead: 17, toHeadOut: 26), Exit(3, -1, 4, 22, 30, 0, toHead: 18, toHeadOut: 18) };
        var p = st.Decide(rows, F(11f, 1f, 0f, 100, headWalk: 22), P);
        Program.Check(Gate(rows, p) == "3,-1" && p.Rule == "R6c-갈래유지" && p.Why.Contains("출구까지 4 + 갈래 끝까지 18칸"),
            "GHW rank (review 1-1): of two exits on the way the one that goes on (4 + 18) ranks before the one back through the space (1 + 17 free, 1 + 26 without it): " + Gate(rows, p) + " / " + p.Why);
        var st2 = new GatherScriptState(3); st2.Decide(r0, F(10f, 0f, 0f, 100), P);
        var rows2 = new List<GatherRow> { Exit(2, 1, 3, 32, 30, 0, toHead: 17, toHeadOut: 19) };
        var p2 = st2.Decide(rows2, F(11f, 1f, 0f, 100, headWalk: 20), P);
        Program.Check(p2.Why.Contains("출구까지 3 + 갈래 끝까지 19칸"), "GHW rank (review 1-1): the reason says the way without the space: " + p2.Why);
    }

    // rows without the new measure (ToHeadOut -1) or without the body's way (HeadWalk -1): as before
    static void NotMeasured()
    {
        var st = new GatherScriptState(3);
        st.Decide(new List<GatherRow> { Exit(0, 0, 2, 30, 30, 0), Exit(-5, 0, 5, 60, -40, 0) }, F(10f, 0f, 0f, 100), P);
        var rows = new List<GatherRow> { Exit(2, 1, 3, 32, 30, 0, toHead: 17), Exit(3, -1, 4, 22, 30, 0, toHead: 18) };
        var p = st.Decide(rows, F(11f, 1f, 0f, 100), P);
        Program.Check(Gate(rows, p) == "2,1" && st.HeadOn, "GHW not measured: without ToHeadOut / HeadWalk the shortest ViaHead is taken as before: " + Gate(rows, p));
    }

    // AIExploreJudge.Look.StepsBetween with a forbidden set: the way round instead of through
    static void StepsAvoiding()
    {
        string[] map = {
            "?????????",
            "?...#...?",
            "?.@.....?",
            "?...#...?",
            "?.......?",
            "?????????" };
        int H = map.Length;
        int St(AITravelRules.Cell c) { int r = H - 1 - c.Y; if (r < 0 || r >= H || c.X < 0 || c.X >= map[r].Length) return -1; char ch = map[r][c.X]; return ch == '?' ? -1 : ch == '#' ? 0 : 1; }
        var look = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 3), St, 16);
        var a = new AITravelRules.Cell(2, 3); var b = new AITravelRules.Cell(6, 3);
        int free = look.StepsBetween(a, b), round = look.StepsBetween(a, b, c => c.Equals(new AITravelRules.Cell(4, 3))), none = look.StepsBetween(a, b, c => c.X == 4);
        int toForbidden = look.StepsBetween(a, b, c => c.Equals(b));
        Program.Check(free == 4 && round == 8 && none == -1 && toForbidden == 4, $"GHW: steps between two cells avoiding a forbidden set (the gap 4, round the wall 8, all of x=4 -1, the target itself may be forbidden 4): {free} {round} {none} {toForbidden}");
        var here = new AITravelRules.Cell(4, 3);
        var fromGap = AIExploreJudge.LookFrom(here, St, 16);
        var st = new GatherScriptState(5);
        st.Decide(new List<GatherRow> { Exit(a.X, a.Y, 2, 6, b.X, b.Y) }, F(1, here.X, here.Y, 107), P);
        int headWalk = -2;
        var row = new GatherRow();
        row.ReadExit(fromGap, fromGap.Exit(a, c => c.Equals(here)), a, here, null, st, ref headWalk);
        Program.Check(st.HeadOn && row.GateSteps == 2 && row.ToHead == 4 && row.ToHeadOut == 8 && headWalk == 2,
            "GHW: the gather exit records the detour around the body separately from its direct way to the held head");
    }

    static void Wiring()
    {
        string h = Src(Path.Combine("Core", "AIGatherHead.cs"));
        Program.Check(h.Contains("foreach (int i in cands) { if (!OnWay(rows[i], f, P)) continue; float c = ViaHead(rows[i]); if (c < bc) { bc = c; best = i; } }")
            && h.Contains("이어 가는 출구가 빠졌거나 없음") && h.Contains("now, true, P);"),
            "GHW wiring: the head-keep takes only an exit on the way; none → the head is given up");
    }

    // ---- 들어온 길 뒤 갈래 (손규칙기본켬 2026-11-15; 채집실기16 pingpong-gd1-h.md 3절 방향 2; Core/AIGatherHead.cs WayInBehind).
    // Ground: 판 C seg-h-gd1.log t=388.1~392.3 — head (-32,61) set by #118; #120 in 494 took (-52,51) 2 + 30; in 202 (#123) the
    // way in (-47,43) was a SCRIPT-ENTRANCE row (not a candidate) and read 5 + 33 at #125, so the head-keep took the south exit
    // (-48,38) 6 + 57 into 191 and #124 turned back through the side corridor. With MoveFacts.WayInHead (gatherentrance.on)
    // the head (followed onto (-33,60), the south exit's ground) is given up there ('갈래 끝이 들어온 길 뒤'); without it (gatherentrance.off) the pick is the old one.
    // ahead: the way in is the switch's own mark (SCRIPT-ENTRANCE: MoveRow.EntranceAhead); false: AITravel's '(들어온 길)' only (검수 반영 중4)
    static List<GatherRow> Look202(int wayInOut, bool west, bool ahead = true)
    {
        var wi = Exit(-47, 43, 5, 38, -32, 61, toHead: wayInOut < 0 ? 33 : wayInOut, toHeadOut: wayInOut, entrance: true); wi.EntranceAhead = ahead;
        var l = new List<GatherRow> { Exit(-48, 38, 6, 63, -33, 60, toHead: 57, toHeadOut: 57), wi };
        if (west) l.Add(Exit(-55, 40, 4, 30, -70, 40, toHead: 80, toHeadOut: 80));   // another exit to other new ground (far from the head)
        return l;
    }
    static GatherPick Run202(GatherScriptState st, List<GatherRow> rows, bool wayIn, out GatherPick first)
    {
        var r0 = new List<GatherRow> { Exit(-52, 51, 2, 32, -32, 61), Exit(-60, 40, 5, 90, -80, 20) };
        first = st.Decide(r0, F(386.9f, -50f, 50f, 100), P);
        var f = F(390.3f, -47f, 41f, 100); f.WayInHead = wayIn;
        return st.Decide(rows, f, P);
    }
    static void WayIn()
    {
        // off: as before — the south exit by the head-keep, the head held, the why without the numbers (this one runs under
        // MVD2's watch: the same looks to the copy of the script before the move, every field equal)
        var off = new GatherScriptState(16); var rOff = Look202(33, false); var pOff = Run202(off, rOff, false, out var f0);
        Program.Check(f0.Rule == "R6c-걸어서새곳" && Gate(rOff, pOff) == "-48,38" && pOff.Rule == "R6c-갈래유지" && off.HeadOn && !pOff.Why.Contains("HeadWalk") && !pOff.Why.Contains("들어온 길"),
            $"GHW way in off (gatherentrance.off): the head-keep walks the south exit 6 + 57 as before, the why as it was: {Gate(rOff, pOff)} {pOff.Rule} / {pOff.Why}");
        // the looks with the switch on change the picks on purpose: not under MVD2's watch
        var saved = StepScriptState.TestWatch; StepScriptState.TestWatch = null;
        try { WayInOn(); } finally { StepScriptState.TestWatch = saved; }
    }
    static void WayInOn()
    {
        // on: the way in reaches the head 38 against 63 (25 > HeadDetourTiles) — the head is given up; the only exit left leads near
        // that ground, so it is walked without a head (검수 1-2, as after every give-up) and the why says why
        var on = new GatherScriptState(16); var rOn = Look202(33, false); var pOn = Run202(on, rOn, true, out _);
        Program.Check(!on.HeadOn && on.GaveUpNear(-32f, 61f, 391f, P) && pOn.Rule == "R6c-걸어서새곳" && pOn.Why.Contains("갈래 끝(-33,60)이 들어온 길 뒤") && pOn.Why.Contains("들어온 길(출구 -47,43: 5 + 33칸)")
            && pOn.Why.Contains("(-48,38: 6 + 57칸)보다 25칸 짧음") && pOn.Why.Contains("몸에서 바로 안 잼") && pOn.Why.Contains("포기한 갈래 끝 근처로만"),
            $"GHW way in on: a head behind the way in (5 + 33 against 6 + 57) is given up for {P.HeadDropSeconds:F0} s, not followed the long way: {Gate(rOn, pOn)} {pOn.Rule} / {pOn.Why}");
        // on, with another exit to other new ground: the score leaves the given-up ground (+ GiveUpTiles) and takes it
        var onW = new GatherScriptState(16); var rW = Look202(33, true); var pW = Run202(onW, rW, true, out _);
        var offW = new GatherScriptState(16); var rW0 = Look202(33, true); var pW0 = Run202(offW, rW0, false, out _);
        Program.Check(Gate(rW, pW) == "-55,40" && pW.Rule == "R6c-걸어서새곳" && Gate(rW0, pW0) == "-48,38" && pW0.Rule == "R6c-갈래유지",
            $"GHW way in on (another exit): the south exit toward the given-up head is not walked, the other new ground is ({Gate(rW, pW)}; off: {Gate(rW0, pW0)} {pW0.Rule})");
        // on, within HeadDetourTiles (5 + 52 = 57 against 63: 6) or no way through the way in without the space (-2): kept, and
        // the head-keep's why tells HeadWalk / ToHeadOut and the way in's numbers
        var near = new GatherScriptState(16); var rN = Look202(52, false); var pN = Run202(near, rN, true, out _);
        var back = new GatherScriptState(16); var rB = Look202(-2, false); var pB = Run202(back, rB, true, out _);
        Program.Check(pN.Rule == "R6c-갈래유지" && near.HeadOn && Gate(rN, pN) == "-48,38" && pB.Rule == "R6c-갈래유지" && back.HeadOn
            && pN.Why.Contains("[HeadWalk 몸에서 바로 안 잼, ToHeadOut 출구 너머 57칸, 들어온 길(출구 -47,43) 5 + 52칸]") && pB.Why.Contains("들어온 길(출구 -47,43) 5 + 이 공간을 되돌아야만 닿음"),
            $"GHW way in on (kept): {6} steps shorter is not 'behind' (at most HeadDetourTiles {P.HeadDetourTiles}), a way in that reaches the head only back through the space neither; the why: {pN.Why}");
        // the body's own way measured: HeadWalk in the why
        var hw = new GatherScriptState(16); var rH = Look202(52, false);
        hw.Decide(new List<GatherRow> { Exit(-52, 51, 2, 32, -32, 61) }, F(386.9f, -50f, 50f, 100), P);
        var fh = F(390.3f, -47f, 41f, 100, headWalk: 60); fh.WayInHead = true; var pH = hw.Decide(rH, fh, P);
        Program.Check(pH.Rule == "R6c-갈래유지" && pH.Why.Contains("HeadWalk 몸에서 바로 60칸"), "GHW way in on: the head-keep's why carries the body's own way: " + pH.Why);
        // 검수 반영 중4: a way in only AITravel marked ('(들어온 길)': a border flicker turns it round) is not read — the head is kept
        var trav = new GatherScriptState(16); var rT = Look202(33, false, ahead: false); var pT = Run202(trav, rT, true, out _);
        Program.Check(pT.Rule == "R6c-갈래유지" && trav.HeadOn && Gate(rT, pT) == "-48,38" && !pT.Why.Contains("들어온 길"),
            $"GHW way in on (AITravel's mark only, 검수 중4): no give-up, no way-in numbers: {pT.Rule} / {pT.Why}");
        // 검수 반영 하4: two way-in rows the switch marked — both are read, the shorter way decides (here the second one)
        var two = new GatherScriptState(16); var r2 = Look202(-2, false);
        var wi2 = Exit(-49, 44, 4, 30, -32, 61, toHead: 30, toHeadOut: 30, entrance: true); wi2.EntranceAhead = true; r2.Add(wi2);
        var p2 = Run202(two, r2, true, out _);
        var twoK = new GatherScriptState(16); var r2k = Look202(52, false);
        var wi2k = Exit(-49, 44, 4, 60, -32, 61, toHead: 60, toHeadOut: 60, entrance: true); wi2k.EntranceAhead = true; r2k.Add(wi2k);
        var p2k = Run202(twoK, r2k, true, out _);
        Program.Check(!two.HeadOn && p2.Why.Contains("들어온 길(출구 -49,44: 4 + 30칸)") && p2k.Rule == "R6c-갈래유지" && p2k.Why.Contains("들어온 길(출구 -47,43) 5 + 52칸, 들어온 길(출구 -49,44) 4 + 60칸]"),
            $"GHW way in on (two way-in rows, 검수 하4): the first's -2 does not hide the second's 4 + 30; kept, the why tells both: {p2.Why} | {p2k.Why}");
        // wiring: the mark only behind gatherentrance.on; ExploreStep hands the switch's way-in rows over only with it
        string g = Src("AIBrain.GatherScript.cs"), ms = Src(Path.Combine("Core", "AIMoveScript.cs")), h = Src(Path.Combine("Core", "AIGatherHead.cs"));
        int setters = Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories).Sum(p => File.ReadAllLines(p).Count(l => (l.Contains("WayInHead = ") || l.Contains("EntranceAhead = ")) && !l.Trim().StartsWith("//")));
        Program.Check(g.Contains("if (AITestSwitches.GatherEntrance) f.WayInHead = true;") && g.Contains("if (wayInAhead) r.EntranceAhead = true;") && setters == 2
            && ms.Contains("if (r.Entrance) { if (entrance < 0) entrance = i; if (f.WayInHead && r.EntranceAhead) _wayIn.Add(i); }") && ms.Contains("_backOnly = false; _wayIn.Clear();")
            && h.Contains("else if (WayInBehind(rows, best, bc, f, P, out string wayWhy)) DropHead(wayWhy, now, true, P);") && h.Contains("{(f.WayInHead ? HeadNumbers(rows, best, f) : \"\")}"),
            $"GHW way in wiring: MoveFacts.WayInHead and MoveRow.EntranceAhead are each set in one line, behind gatherentrance.on ({setters}); ExploreStep hands only the switch's way-in rows over and only with it; the head-keep gives up and tells the numbers only with it");
    }
}
