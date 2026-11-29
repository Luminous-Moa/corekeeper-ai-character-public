// BWH: 기지벽손 (2026-11-15, 원정기지벽 조사 방향 A; Core/AIGatherHand.cs Q1 줄 bw). 채집 손 규칙 Q1이 기억한 대상 행의
// BaseWalls > 0(길이 기지 벽을 부숨: 멤버 둘레 계획 경계 · 내가 놓은 벽 · 반경 안 레시피 벽, AIBrain.BaseWalls.cs)을 줄 1처럼
// 그 대상만 뺍니다(줄 2 '가까움'보다 앞). 모두 빠지면 아니오 — G-1 고침 3(2026-11-16, 사용자 결정 2)부터 줄 bw만으로는 위쪽에 묻지 않고 K3 단계도 끝내지 않음(줄 1이 섞이면 예전대로).
//   rule    Q1Rule: bw가 줄 2 · 4 · C · 5 앞, 줄 1 뒤; -1 · 0은 예전과 같음; 원정 중(held)에도
//   skip    bw 행은 빠지고 다음 싼 행이 '예'(가까운 bw 행보다 먼 행); 줄 1과 bw가 섞여도 남은 행
//   all     모두 bw → 아니오 줄 bw, R6b 없음, 탐험이 그 대상 쪽으로 끌리지 않음, 위쪽 요청 0번, K3 단계는 끝나지 않음(고침 3)
//   mixed   줄 1과 bw로 모두 빠짐 → 아니오(가장 싼 행의 줄), 사실 문장에 두 까닭
//   held    가던 원정의 길이 기지 벽을 부수게 되면 놓음; 다른 대상이 있으면 그쪽으로, 없으면 아니오(고침 3: K3 끝 없음)
//   off     gatherhand 끔(GatherFacts.Hand false)이면 bw 행도 예전처럼 고름, 기록 없음(PreMoveGather.cs와 차이 0)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

public static class BaseWallHandTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;

    public static void Run() { Rule(); Skip(); All(); Mixed(); Held(); Off(); }

    static GatherRow Rem(int x, int y, int walk, int walls, int hits, int bw = -1) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, Remembered = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = hits, Dist = walk, Seen = "1분_전", BaseWalls = bw, BaseAnyWalls = bw < 0 ? -1 : bw + 3, BasePlanWalls = bw, BaseWallBy = bw > 0 ? $"plan{bw}.made0.mine0" : "" };
    static GatherRow Exit(int gx, int gy, int gateSteps, int path, float fx, float fy, string id = null) => new GatherRow { Kind = "explore", Key = $"travel:area:{id ?? "1"}:{gx},{gy}", ExKey = $"exit:{gx},{gy}",
        Dist = gateSteps, X = gx, Y = gy, GateSteps = gateSteps, Path = path, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = fx, FY = fy, Visits = 0, Rec = "미탐색" };
    static GatherRow Ctl(string kind) => new GatherRow { Kind = kind, Key = kind, ExKey = kind };
    static GatherFacts F(float now, float x, float y, int hp = 100, int pick = 400, string running = "", int goal = 0, bool hand = true, bool above = false) => new GatherFacts { Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = 80,
        PickDur = pick, PickSpare = 0, BagEmpty = 20, Hand = hand, HandQ2 = hand && !above, RunningKey = running, GoalCount = goal, GoalLeft = 5, FromAbove = above };

    // ---- Q1Rule itself
    static void Rule()
    {
        HandAnswer Q(int bw, float cost = 10f, bool held = false, bool above = false, int pick = -1, int hits = 10, float hp = 1f) =>
            AIGatherHand.Q1Rule(new GatherQ1Facts { PickDur = pick, Hits = hits, Cost = cost, HpFrac = hp, Held = held, BaseWalls = bw }, P, above);
        var near = Q(1); var far = Q(2, cost: 80f); var held = Q(1, held: true); var above = Q(1, cost: 80f, above: true); var low = Q(1, cost: 80f, hp: 0.2f);
        var both = Q(1, pick: 5, hits: 10);
        bool same = true;
        foreach (float cost in new[] { 10f, 80f }) foreach (bool h in new[] { false, true }) foreach (bool ab in new[] { false, true }) foreach (float hp in new[] { 1f, 0.2f })
        {
            var d = Q(-1, cost, h, ab, hp: hp); var z = Q(0, cost, h, ab, hp: hp);
            var old = AIGatherHand.Q1Rule(new GatherQ1Facts { PickDur = -1, Hits = 10, Cost = cost, HpFrac = hp, Held = h }, P, ab);
            if (d.Yes != old.Yes || d.Line != old.Line || z.Yes != old.Yes || z.Line != old.Line) same = false;
        }
        Program.Check(!near.Yes && near.Line == "bw" && !far.Yes && far.Line == "bw" && !held.Yes && held.Line == "bw" && !above.Yes && above.Line == "bw" && low.Line == "bw" && both.Line == "1" && same && new GatherQ1Facts().BaseWalls == -1,
            $"BWH-rule: base walls > 0 is no by line bw before line 2 (cost 10: {near}), 4 ({low}), C ({above}) and on a trip held ({held}); line 1 first ({both}); -1 / 0 answer as before on 16 fact sets ({same})");
        // the K3 read's way (GatherWayFact.Q1 carries BaseWalls; K3Rule.Final screens it before as 'basewall')
        var w = new GatherWayFact { Found = true, Cost = 28f, Hits = 6, Durability = 300, BaseWalls = 1 };
        var a1 = AIGatherHand.Q1Rule(w.Q1(100, 100), P, fromAbove: true); w.BaseWalls = 0; var a0 = AIGatherHand.Q1Rule(w.Q1(100, 100), P, fromAbove: true);
        Program.Check(!a1.Yes && a1.Line == "bw" && a0.Yes && a0.Line == "2", $"BWH-rule: GatherWayFact.Q1 carries BaseWalls (1: {a1}; 0: {a0})");
    }

    // ---- the cheapest target breaks a base wall → the next one is taken
    static void Skip()
    {
        foreach (bool above in new[] { false, true })
        {
            var st = new GatherScriptState(401); var near = Rem(-90, 33, 20, 3, 6, bw: 2); var far = Rem(-40, 33, 60, 2, 4, bw: 0);
            var p = st.Decide(new List<GatherRow> { near, far, Ctl("wait") }, F(10f, -80f, 33f, above: above), P);
            var recs = st.TakeHandRecords(); var r = recs.FirstOrDefault(x => x.Q == "Q1");
            Program.Check(p.Rule == "R6b-기억한대상" && st.CommitKey == far.ExKey && r != null && r.Key == far.ExKey && r.Ans == "yes" && p.Why.Contains("기지 벽을 부수는 길이라 뺀 대상 1개") && st.TakeHandEnd() == null && !recs.Any(x => x.Key == near.ExKey),
                $"BWH-skip ({(above ? "K3 step" : "own gather")}): the near target (cost 23 ≤ 40) whose way breaks 2 base walls is passed over for the farther one — {p.Rule} {st.CommitKey}, Q1 {r?.Ans} line {r?.Line}: '{Cut(p.Why)}'");
        }
        // line 1 and bw on two targets, a third goes
        var st2 = new GatherScriptState(402);
        var p2 = st2.Decide(new List<GatherRow> { Rem(-90, 33, 15, 3, 600), Rem(-88, 30, 18, 3, 6, bw: 1), Rem(-30, 33, 70, 4, 8, bw: 0), Ctl("wait") }, F(10f, -80f, 33f), P);
        Program.Check(p2.Rule == "R6b-기억한대상" && st2.CommitKey == "dig:-30,33" && p2.Why.Contains("곡괭이 내구로 뺀 대상 1개") && p2.Why.Contains("기지 벽을 부수는 길이라 뺀 대상 1개"),
            $"BWH-skip: a target the pick cannot finish and one through a base wall are both passed over — {p2.Rule} {st2.CommitKey}");
    }

    // ---- every target breaks a base wall → no trip
    static void All()
    {
        // own gather: no R6b in 120 looks, the exploration is not pulled toward the targets, told upward once with the fact
        // (the body walks on along new ground all the time, as GHR-ask-once: only the hand rules' request is asked)
        var st = new GatherScriptState(411); int b = 0, asked = 0; float at = -1f; string why = null, first = null; HandRecord r0 = null;
        for (int k = 0; k <= 200; k++)
        {
            var rows = new List<GatherRow> { Rem(-60, 90, 28, 17, 40, bw: 2), Rem(-60, -90, 40, 12, 30, bw: 1), Exit(k + 3, 0, 3, 10, k + 20f, 0f, "a" + k), Exit(k - 3, 0, 3, 12, k - 20f, 0f, "w" + k), Ctl("wait") };
            var f = F(10f + k, k, 0f); f.SeenCells = k;
            var p = st.Decide(rows, f, P);
            if (k == 0) first = p.Why;
            if (p.Rule.StartsWith("R6b", StringComparison.Ordinal)) b++;
            if (p.Replan) { asked++; why = p.ReplanReason; if (at < 0f) at = k; }
            var rec = st.TakeHandRecords().FirstOrDefault(x => x.Q == "Q1"); if (r0 == null) r0 = rec;
        }
        // the same look without base walls: line 3 (new ground 3 steps away) and the targets pull the exploration
        var ctl = new GatherScriptState(411).Decide(new List<GatherRow> { Rem(-60, 90, 28, 17, 40, bw: 0), Rem(-60, -90, 40, 12, 30, bw: 0), Exit(3, 0, 3, 10, 20f, 0f, "a0"), Exit(-3, 0, 3, 12, -20f, 0f, "w0"), Ctl("wait") }, F(10f, 0f, 0f), P).Why;
        Program.Check(ctl.Contains("기억한 목표 대상 쪽"), $"BWH-all (control): without base walls the same look's exploration is pulled toward the targets ('{Cut(ctl)}')");
        // G-1 고침 3 (2026-11-16, 사용자 결정 2 '기지에서 나갈 길이 벽뿐이면 파고 나감'): line bw alone says nothing upward — before:
        // told upward once 60 s in ('기억한 목표 대상 2곳: 가는 길이 모두 기지 벽을 부숨 …'); now asked 0, the put-off clock runs (no R6b)
        Program.Check(b == 0 && r0 != null && r0.Ans == "no" && r0.Line == "bw" && r0.Get("bwall") == "2" && r0.Text().Contains(" line=bw ") && !first.Contains("기억한 목표 대상 쪽") && asked == 0
            && st.TakeHandEnd() == null && st.HandStatsText().Contains("bw:0/1"),
            $"BWH-all (own gather): both remembered targets break base walls — R6b {b} times in 201 looks, {r0?.Text()}; the exploration not pulled ('{Cut(first)}'); told upward {asked} times (G-1 고침 3: none) '{Cut(why)}'; {st.HandStatsText()}");
        // a K3 step: G-1 고침 3 — goes on (before: ended at once with the words, K5)
        var s3 = new GatherScriptState(412);
        var p3 = s3.Decide(new List<GatherRow> { Rem(-102, 35, 28, 17, 40, bw: 2), Exit(-79, 40, 3, 20, -80f, 60f), Ctl("wait") }, F(10f, -80f, 33f, above: true), P);
        string end = s3.TakeHandEnd();
        Program.Check(p3.Rule != "R6b-기억한대상" && end == null,
            $"BWH-all (K3 step): the only target breaks base walls — {p3.Rule}, not taken; the step does not end (G-1 고침 3; end {(end == null ? "none" : end)})");
    }
    static string K3Rules_EndOf(string why) => K3Rule.EndOf(true, why);

    // ---- line 1 and bw together hold every target
    static void Mixed()
    {
        var st = new GatherScriptState(421);
        var p = st.Decide(new List<GatherRow> { Rem(-102, 35, 28, 17, 40, bw: 2), Rem(-60, 33, 30, 5, 600), Ctl("wait") }, F(10f, -80f, 33f, above: true), P);
        var r = st.TakeHandRecords().FirstOrDefault(x => x.Q == "Q1"); string end = st.TakeHandEnd();
        var st2 = new GatherScriptState(422);
        var p2 = st2.Decide(new List<GatherRow> { Rem(-102, 35, 10, 2, 40, bw: 2), Rem(-60, 33, 30, 5, 600), Ctl("wait") }, F(10f, -80f, 33f, above: true), P);
        var r2 = st2.TakeHandRecords().FirstOrDefault(x => x.Q == "Q1"); string end2 = st2.TakeHandEnd();
        Program.Check(p.Rule != "R6b-기억한대상" && p2.Rule != "R6b-기억한대상" && r?.Line == "1" && end != null && end.Contains("곡괭이 내구") && end.Contains("그 밖의 1곳은 가는 길이 기지 벽을 부숨")
            && r2?.Line == "bw" && end2 != null && end2.Contains("가는 길이 기지 벽을 부수거나 곡괭이 내구가 모자람(1곳)"),
            $"BWH-mixed: one target the pick cannot finish, one through base walls — no trip either way; the cheapest one's line answers and its words say both (검수 하3; line 1 first: {r?.Line} '{Cut(end)}'; bw cheapest: {r2?.Line} '{Cut(end2)}')");
        // 검수 하1: own gather — the request upward asks for both a pick and another way than through the base's walls
        string w1 = AskWhy(423, () => new List<GatherRow> { Rem(-60, 90, 28, 17, 40, bw: 2), Rem(-60, -90, 30, 5, 600) }, out int n1);
        string w2 = AskWhy(424, () => new List<GatherRow> { Rem(-60, 90, 10, 2, 40, bw: 2), Rem(-60, -90, 30, 5, 600) }, out int n2);
        string w4 = AskWhy(425, () => new List<GatherRow> { Rem(-60, 90, 28, 17, 600) }, out int n4);   // line 1 alone: as before
        string mixedAsk = GatherScriptState.AskTailOf("1", true);
        Program.Check(n1 == 1 && n2 == 1 && n4 == 1 && w1.Contains("곡괭이 내구 400 < 칠 횟수 600") && w1.Contains(mixedAsk) && w2.Contains("가는 길이 기지 벽을 부수거나") && w2.Contains(mixedAsk)
            && w4.Contains("곡괭이 교체·회복 같은 준비가 필요하면 계획을 바꿔 주기 바람") && !w4.Contains("기지 벽"),
            $"BWH-mixed (own gather): the request's ask — line 1 cheapest '{Cut(w1)}'; bw cheapest '{Cut(w2)}'; line 1 alone as before '{Cut(w4)}'");
    }
    // the request upward of 200 looks walking on along new ground (as BWH-all): its words, how many
    static string AskWhy(int seed, Func<List<GatherRow>> targets, out int asked)
    {
        var st = new GatherScriptState((uint)seed); asked = 0; string why = "";
        for (int k = 0; k <= 200; k++)
        {
            var rows = targets(); rows.Add(Exit(k + 3, 0, 3, 10, k + 20f, 0f, "a" + k)); rows.Add(Exit(k - 3, 0, 3, 12, k - 20f, 0f, "w" + k)); rows.Add(Ctl("wait"));
            var f = F(10f + k, k, 0f); f.SeenCells = k;
            var p = st.Decide(rows, f, P);
            if (p.Replan) { asked++; why = p.ReplanReason; }
        }
        return why;
    }

    // ---- a trip that runs and whose way now breaks a base wall is let go
    static void Held()
    {
        foreach (bool other in new[] { true, false })
        {
            var st = new GatherScriptState(431); var t0 = Rem(-102, 35, 28, 17, 40, bw: 0);
            var o = Rem(-40, 33, 60, 2, 4, bw: 0);
            var rows0 = other ? new List<GatherRow> { t0, Rem(-40, 33, 200, 2, 4, bw: 0), Ctl("wait") } : new List<GatherRow> { t0, Ctl("wait") };
            var p0 = st.Decide(rows0, F(0f, -80f, 33f, above: true), P);
            var p1 = st.Decide(new List<GatherRow> { t0, Ctl("continue"), Ctl("wait") }, F(3f, -81f, 33f, running: t0.Key, above: true), P);
            var t1 = Rem(-102, 35, 26, 17, 40, bw: 1);   // the way planned again crosses a member's edge
            var rows2 = other ? new List<GatherRow> { t1, o, Ctl("continue"), Ctl("wait") } : new List<GatherRow> { t1, Ctl("continue"), Ctl("wait") };
            var p2 = st.Decide(rows2, F(5f, -82f, 33f, running: t0.Key, above: true), P);
            var recs = st.TakeHandRecords(); string end = st.TakeHandEnd();
            bool letGo = recs.Any(r => r.Q == "Q1-hold" && r.Ans == "no" && r.Line == "bw") && recs.Any(r => r.Out && r.Get("end") == "left");
            bool ok = p0.Rule == "R6b-기억한대상" && p1.Rule == "R6-하던채집계속" && letGo
                && (other ? p2.Rule == "R6b-기억한대상" && st.CommitKey == o.ExKey && end == null
                          : p2.Rule != "R6b-기억한대상" && p2.Rule != "R6-하던채집계속" && end == null);   // G-1 고침 3: no K3 end by line bw (before: end with "기지 벽")
            Program.Check(ok, $"BWH-held ({(other ? "another target left" : "no other target")}): the running trip's way now breaks a base wall — let go (Q1-hold no bw), then {p2.Rule} {st.CommitKey}; K3 end '{Cut(end)}' — {string.Join(" | ", recs.Select(r => r.Q + " " + r.Key + " " + r.Ans + " " + r.Line + (r.Out ? " out " + r.Get("end") : "")))}");
        }
    }

    // ---- gatherhand off: the bw rows are picked as before (PreMoveGather.cs), no record
    static T Conv<T>(object n) where T : new()
    {
        var o = new T();
        foreach (var fn in n.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var fo = typeof(T).GetField(fn.Name, BindingFlags.Public | BindingFlags.Instance);
            if (fo != null && !fo.IsInitOnly && fo.FieldType.IsAssignableFrom(fn.FieldType)) fo.SetValue(o, fn.GetValue(n));
        }
        return o;
    }
    static void Off()
    {
        var a = new GatherScriptState(441); var b = new PreMove.GatherScriptState(441); var Po = new PreMove.GatherScriptParams();
        int diff = 0, picked = 0; string first = "";
        var near = Rem(-90, 33, 20, 3, 6, bw: 2); var far = Rem(-102, 35, 28, 17, 40, bw: 1);
        for (int k = 0; k < 80; k++)
        {
            var rows = new List<GatherRow> { near, far, k % 9 == 0 ? Exit(-80 + k, 40, 3, 20, -80f, 60f, "o" + k) : Ctl("continue"), Ctl("wait") };
            var f = F(10f + k, -80f, 33f, running: k % 9 == 0 ? "" : near.Key, hand: false);
            var pa = a.Decide(rows, f, P); var pb = b.Decide(rows.Select(r => Conv<PreMove.GatherRow>(r)).ToList(), Conv<PreMove.GatherFacts>(f), Po);
            if (pa.Rule == "R6b-기억한대상" && a.CommitKey == near.ExKey) picked++;
            if (pa.Rule != pb.Rule || pa.Index != pb.Index || pa.Why != pb.Why || pa.Replan != pb.Replan) { diff++; if (first == "") first = $"#{k} {pa.Rule}/{pb.Rule}"; }
            if (k % 13 == 5) { a.NoteEnd(near.Key, 1, "막힘", 10.5f + k, P); b.NoteEnd(near.Key, 1, "막힘", 10.5f + k, Po); }
        }
        Program.Check(diff == 0 && picked >= 1 && a.TakeHandRecords().Count == 0 && a.TakeHandEnd() == null,
            $"BWH-off: with gatherhand off (GatherFacts.Hand false) targets through base walls are picked as before (the bw target taken by R6b {picked} times; 80 looks against PreMoveGather.cs: differences {diff}{(first != "" ? ", first " + first : "")}), no record");
    }

    static string Cut(string s) => s == null ? "" : s.Length <= 220 ? s : s.Substring(0, 220) + "…";
}
