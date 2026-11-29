// GVB: G-1 (채집이동합본실기 2026-11-16, investigate-g1.md; 고침 3: 사용자 결정 "기지는 다 공통으로 쓰는 거라 내 벽·네 벽 개념이
// 없다", "기지에서 나갈 길이 벽뿐인 경우는 그냥 파고 나가야지"; 기지범위 S6). 재실기 B′7: Claude가 Gemini 기지 둘레 안에서 바닥
// 구리를 주우러 R6a(보이는 대상)로 흙 고리를 뚫음 — 손 규칙 줄 bw는 기억한 대상만 물었음. 이제 손 규칙이 켜 있으면(gatherhand.off면
// 예전 그대로, K3 단계는 줄 bw처럼 늘) 보이는 대상의 파기 줄과 그 재개 줄이 기지 벽을 부수면(GatherRow.BaseWalls > 0: 줄 bw의 수 —
// 누구의 둘레 계획이든 넘음, 기지 반경 안 지은 벽, 내가 놓은 벽) 또는 대상 칸·서서 캘 칸·묶음 칸이 기지 둘레 칸이면
// (GatherRow.BaseCell > 0, BasePlanMap.PerimeterCell: 기둥 아님) 뺌 (Core/AIGatherHand.cs HandBaseOut). 위쪽에는 묻지 않음.
// 기지 안이고 걸어서 나갈 길이 없으면(GatherFacts.BaseTrapped) 빼지 않고 파고 나감.
//   cross     기지 벽을 부수는 보이는 대상은 몇 번을 봐도 고르지 않음, 다른 대상을 고름, 기록 한 번(base=1), 위쪽 요청 0
//   alone     그 대상뿐이고 기지 안이며 걸어서 나갈 길이 있음 / 기지 밖: 고르지 않고 탐험, 위쪽 요청 0, K3 끝 없음
//   trapped   기지 안이고 걸어서 나갈 길이 없음: 그 대상을 골라 파고 나감(trapped=1 기록), 위쪽 요청 0; 기억한 대상의 줄 bw도 풂
//   same      기지 벽을 부수지 않는 길(0)은 값을 읽지 않은 줄(-1)과 고르는 것이 같음
//   off       gatherhand 끔이면 예전처럼 고름(PreMoveGather.cs와 차이 0), 기록 없음
//   run       하던 보이는 대상의 길이 기지 벽을 부수게 되면 놓음
//   resume    재개 줄의 길이 기지 벽을 부수면 다시 잇지 않음(갇히면 이음)
//   record    0이 된 뒤 다시 부수면 기록이 다시 나옴
//   mine      서서 캐기·묶음·Q2 목표 밖 광석의 칸이 기지 둘레 칸이면 고르지 않음(갇히면 고름)
//   cells     PerimeterCell: 홑겹 고리 칸·안쪽 고리 칸은 둘레, 바깥 고리 칸·기둥(1칸, 3×3)·안쪽은 아님; 내 계획이든 남의 계획이든 같음
//   wayout    고침 4: WayOut · Trapped on a seen map — a ring with no door trapped; a ring cell dug open (no plan edge), a door off the
//             plan's door spot, the plan's gap open: not; a double ring with the inner ring broken: still trapped (held over new ground)
//   held      고침 4: a trapped dig-out is held over a look that sees new ground through the broken wall, ends on a walk out
//   wiring    채움(AIBrain.BaseWalls.cs)과 훅(Core/AIGatherScript.cs), 이동 쪽 '걸어서 나갈 길' 판정 부르기
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

public static class GatherVisibleBwTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;

    public static void Run() { Cross(); Alone(); Trapped(); Held(); Same(); Off(); RunLetGo(); Resume(); RecordAgain(); Mine(); Cells(); WayOut(); Wiring(); }

    // a visible dig target (B′7's copper at the ring tile (−72,26)); bw: GatherRow.BaseWalls (line bw's count), cell: BaseCell
    static GatherRow Vis(int x, int y, int walk, int walls, int bw = -1, int cell = -1) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = walls * 2, Dist = walk, BaseWalls = bw, BaseAnyWalls = bw, BasePlanWalls = bw, BaseWallBy = bw > 0 ? $"plan{bw}.made0.mine0" : "", BaseCell = cell };
    static GatherRow Rem(int x, int y, int walk, int walls, int bw) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, Remembered = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = walls * 2, Dist = walk, Seen = "1분_전", BaseWalls = bw, BaseAnyWalls = bw, BasePlanWalls = bw, BaseWallBy = bw > 0 ? $"plan{bw}.made0.mine0" : "" };
    static GatherRow Resume(int x, int y, int bw) => new GatherRow { Kind = "expedition_resume", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, HasPos = true, X = x, Y = y, Walk = 12, Walls = 2, Dist = 12, BaseWalls = bw, BaseCell = 0 };
    static GatherRow MineRow(int x, int y, int cell, string kind = "mine") => new GatherRow { Kind = kind, Key = $"{kind}:{x},{y}", ExKey = $"{kind}:{x},{y}", Progress = true, HasPos = true, X = x, Y = y, Dist = 2, BaseCell = cell, Group = kind == "gather_group" ? 3 : 1 };
    static GatherRow Exit(int gx, int gy, int gateSteps, int path, float fx, float fy, string id) => new GatherRow { Kind = "explore", Key = $"travel:area:{id}:{gx},{gy}", ExKey = $"exit:{gx},{gy}",
        Dist = gateSteps, X = gx, Y = gy, GateSteps = gateSteps, Path = path, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = fx, FY = fy, Visits = 0, Rec = "미탐색" };
    static GatherRow Ctl(string kind) => new GatherRow { Kind = kind, Key = kind, ExKey = kind };
    static GatherFacts F(float now, float x, float y, bool hand = true, bool above = false, bool inBase = false, bool trapped = false, string running = "") => new GatherFacts { Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80,
        PickDur = 400, PickSpare = 0, BagEmpty = 20, Hand = hand, HandQ2 = hand && !above, FromAbove = above, InBase = inBase || trapped, BaseTrapped = trapped, BaseWayOut = trapped ? "none" : inBase ? "walkout" : "", RunningKey = running, GoalLeft = 3 };

    // ---- cross: the near target past a base ring is passed over for a farther one, look after look; nothing said upward
    static void Cross()
    {
        foreach (bool inBase in new[] { true, false })
        {
            var st = new GatherScriptState(501); int heldPicks = 0, farPicks = 0, asked = 0; string first = "";
            var near = Vis(-72, 26, 15, 2, bw: 1, cell: 0); var far = Vis(-82, 45, 30, 3, bw: 0, cell: 0);
            for (int k = 0; k < 40; k++)
            {
                var p = st.Decide(new List<GatherRow> { near, far, Ctl("wait") }, F(10f + k, -82f, 31f, inBase: inBase), P);
                if (k == 0) first = p.Rule + " " + p.Why;
                if (p.Index == 0) heldPicks++;
                if (p.Rule == "R6a-보이는대상" && p.Index == 1) farPicks++;
                if (p.Replan) asked++;
                if (k % 7 == 3) st.NoteEnd(far.Key, 1, "막힘", 10.5f + k, P);
            }
            var recs = st.TakeHandRecords().Where(r => r.Q == "Q1-visible").ToList();
            Program.Check(heldPicks == 0 && farPicks >= 1 && asked == 0 && first.StartsWith("R6a-보이는대상", StringComparison.Ordinal) && first.Contains("기지 벽을 부수거나 기지 둘레 칸인 보이는 대상 1개 뺌")
                && recs.Count == 1 && recs[0].Key == near.ExKey && recs[0].Line == "bw" && recs[0].Get("base") == "1" && recs[0].Get("trapped") == "0" && recs[0].Get("bwall") == "1"
                && recs[0].Text().StartsWith("SCRIPT-HAND q=Q1-visible key=dig:-72,26 ans=no line=bw", StringComparison.Ordinal),
                $"GVB-cross ({(inBase ? "in a base, a way out on foot" : "outside a base")}): a visible target whose way breaks a base wall is never picked in 40 looks ({heldPicks}), the other one is (R6a {farPicks}); asked {asked}; one record — {recs.FirstOrDefault()?.Text()}");
        }
    }

    // ---- alone: the only target; in a base with a way out on foot or outside — not picked, the body explores, nothing upward
    static void Alone()
    {
        foreach (bool inBase in new[] { true, false })
        {
            var st = new GatherScriptState(511); int held = 0, asked = 0; string why = "";
            for (int k = 0; k <= 200; k++)
            {
                var rows = new List<GatherRow> { Vis(-72, 26, 15, 2, bw: 1, cell: 1), Exit(k + 3, 0, 3, 10, k + 20f, 0f, "a" + k), Exit(k - 3, 0, 3, 12, k - 20f, 0f, "w" + k), Ctl("wait") };
                var f = F(10f + k, k, 0f, inBase: inBase); f.SeenCells = k;
                var p = st.Decide(rows, f, P);
                if (p.Index == 0) held++;
                if (p.Replan) { asked++; why = p.ReplanReason; }
            }
            var s3 = new GatherScriptState(512);
            var p3 = s3.Decide(new List<GatherRow> { Vis(-72, 26, 15, 2, bw: 2, cell: 0), Exit(-79, 40, 3, 20, -80f, 60f, "k"), Ctl("wait") }, F(10f, -82f, 31f, above: true, inBase: inBase), P);
            string end = s3.TakeHandEnd();
            Program.Check(held == 0 && asked == 0 && st.TakeHandEnd() == null && p3.Index != 0 && end == null,
                $"GVB-alone ({(inBase ? "in a base, a way out on foot" : "outside a base")}): the only visible target breaking a base wall is left out 201 looks ({held} picks), nothing said upward ({asked}: '{Cut(why)}'); a K3 step goes on ({p3.Rule}, end {(end == null ? "none" : end)})");
        }
    }

    // ---- trapped: in a base with no way out on foot — the target is dug to (the filter lifted), recorded trapped=1, nothing upward
    static void Trapped()
    {
        var st = new GatherScriptState(521); int picked = 0, asked = 0; string first = "";
        for (int k = 0; k <= 10; k++)
        {
            var rows = new List<GatherRow> { Vis(-72, 26, 15, 2, bw: 1, cell: 1), k % 5 == 0 ? Ctl("wait") : Ctl("continue"), Ctl("wait") };
            var p = st.Decide(rows, F(10f + k, -82f + k * 0.5f, 31f, trapped: true, running: k % 5 == 0 ? "" : "dig:-72,26"), P);
            if (k == 0) first = p.Rule + " " + p.Why;
            if (p.Index == 0 && p.Rule == "R6a-보이는대상" || p.Rule == "R6-하던채집계속") picked++;
            if (p.Replan) asked++;
        }
        var recs = st.TakeHandRecords().Where(r => r.Q == "Q1-visible").ToList();
        var s3 = new GatherScriptState(522);
        var p3 = s3.Decide(new List<GatherRow> { Vis(-72, 26, 15, 2, bw: 2, cell: 1), Ctl("wait") }, F(10f, -82f, 31f, above: true, trapped: true), P);
        string end = s3.TakeHandEnd();
        Program.Check(first.StartsWith("R6a-보이는대상", StringComparison.Ordinal) && first.Contains("걸어서 나갈 길이 없어 기지 벽을 파고 나감") && picked == 11 && asked == 0
            && recs.Count == 1 && recs[0].Ans == "yes" && recs[0].Line == "trapped" && recs[0].Get("trapped") == "1" && recs[0].Get("base") == "0" && recs[0].Get("out") == "none"
            && p3.Index == 0 && end == null,
            $"GVB-trapped: in a base with no way out on foot the target past the ring is dug to ({first.Substring(0, Math.Min(60, first.Length))}…, {picked}/11 looks, walking), asked {asked}; record {recs.FirstOrDefault()?.Text()}; K3 {p3.Rule}, end {(end == null ? "none" : end)}");
        // line bw of the remembered targets: lifted while trapped (R6b), held otherwise and — 사용자 결정 2 — said nowhere upward
        var r1 = new GatherScriptState(523).Decide(new List<GatherRow> { Rem(-102, 35, 28, 17, 2), Ctl("wait") }, F(10f, -82f, 31f, trapped: true), P);
        var s2 = new GatherScriptState(524);
        var r2 = s2.Decide(new List<GatherRow> { Rem(-102, 35, 28, 17, 2), Exit(-79, 40, 3, 20, -80f, 60f, "k"), Ctl("wait") }, F(10f, -82f, 31f, above: true, inBase: true), P);
        string end2 = s2.TakeHandEnd(); var q2 = s2.TakeHandRecords().FirstOrDefault(r => r.Q == "Q1");
        Program.Check(r1.Rule == "R6b-기억한대상" && r2.Rule != "R6b-기억한대상" && end2 == null && q2 != null && q2.Line == "bw" && q2.Ans == "no",
            $"GVB-trapped (line bw): trapped, the remembered target past base walls is taken ({r1.Rule}); not trapped it is held by line bw ({q2?.Line}) and a K3 step does not end ({r2.Rule}, end {(end2 == null ? "none" : end2)})");
    }

    // ---- held (고침 4, review-g1-3 D2): a trapped dig-out goes on over a look that sees new ground through the broken wall
    // (BaseWayOut "walknew", the wiring's BaseTrapped false), and ends when a cell out of the base is reached on foot ("walkout")
    static void Held()
    {
        GatherFacts W(float now, float x, string way) { var f = F(now, x, 31f, inBase: true); f.BaseWayOut = way; f.BaseTrapped = way == "none"; return f; }
        List<GatherRow> Rows() => new List<GatherRow> { Vis(-72, 26, 15, 2, bw: 1, cell: 1), Ctl("continue"), Ctl("wait") };
        var st = new GatherScriptState(601);
        var p0 = st.Decide(Rows(), W(10f, -82f, "none"), P);
        var p1 = st.Decide(Rows(), W(11f, -81f, "walknew"), P);
        var p2 = st.Decide(Rows(), W(12f, -80f, "walknew"), P);
        var p3 = st.Decide(Rows(), W(13f, -79f, "walkout"), P);
        var recs = st.TakeHandRecords().Where(r => r.Q == "Q1-visible").Select(r => r.Line + ":" + r.Get("out")).ToList();
        var fresh = new GatherScriptState(602).Decide(Rows(), W(10f, -82f, "walknew"), P);
        Program.Check(p0.Index == 0 && p1.Index == 0 && p2.Index == 0 && p3.Index != 0 && fresh.Index != 0 && string.Join(" ", recs) == "trapped:none bw:walkout",
            $"GVB-held (D2): trapped dig-out {p0.Rule} → new ground through the wall {p1.Rule}, {p2.Rule} (held) → a cell out reached {p3.Rule} (ends); new ground with nothing held {fresh.Rule}; records {string.Join(" ", recs)}");
    }

    // ---- same: a way that breaks no base wall (0) reads as the value not read (-1), in a base or not
    static void Same()
    {
        int diff = 0, picked = 0; string first = "";
        foreach (bool inBase in new[] { false, true })
        {
            var a = new GatherScriptState(531); var b = new GatherScriptState(531);
            for (int k = 0; k < 80; k++)
            {
                var ra = new List<GatherRow> { Vis(-72, 26, 15, 2, bw: 0, cell: 0), Vis(-50, 26, 35, 1, bw: 0, cell: 0), k % 9 == 0 ? Exit(-80 + k, 40, 3, 20, -80f, 60f, "o" + k) : Ctl("continue"), Ctl("wait") };
                var rb = new List<GatherRow> { Vis(-72, 26, 15, 2), Vis(-50, 26, 35, 1), k % 9 == 0 ? Exit(-80 + k, 40, 3, 20, -80f, 60f, "o" + k) : Ctl("continue"), Ctl("wait") };
                string run = k % 9 == 0 ? "" : "dig:-72,26";
                var pa = a.Decide(ra, F(10f + k, -82f, 31f, inBase: inBase, running: run), P); var pb = b.Decide(rb, F(10f + k, -82f, 31f, inBase: inBase, running: run), P);
                if (pa.Rule.StartsWith("R6a", StringComparison.Ordinal) && pa.Index == 0) picked++;
                if (pa.Rule != pb.Rule || pa.Index != pb.Index || pa.Why != pb.Why || pa.Replan != pb.Replan) { diff++; if (first == "") first = $"#{k} {pa.Rule}/{pb.Rule}"; }
                if (k % 13 == 5) { a.NoteEnd("dig:-72,26", 1, "막힘", 10.5f + k, P); b.NoteEnd("dig:-72,26", 1, "막힘", 10.5f + k, P); }
            }
            if (a.TakeHandRecords().Any(r => r.Q == "Q1-visible")) diff++;
        }
        Program.Check(diff == 0 && picked >= 2,
            $"GVB-same: a way that breaks no base wall (0) is picked as with the value not read (R6a {picked} times; 2×80 looks, differences {diff}{(first != "" ? ", first " + first : "")}), no record");
    }

    // ---- off: gatherhand off — the target through base walls is picked as before (PreMoveGather.cs), no record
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
        var a = new GatherScriptState(541); var b = new PreMove.GatherScriptState(541); var Po = new PreMove.GatherScriptParams();
        int diff = 0, picked = 0; string first = "";
        for (int k = 0; k < 80; k++)
        {
            var rows = new List<GatherRow> { Vis(-72, 26, 15, 2, bw: 1, cell: 1), Vis(-82, 45, 30, 3, bw: 0, cell: 0), MineRow(-73, 31, 1), k % 9 == 0 ? Exit(-80 + k, 40, 3, 20, -80f, 60f, "o" + k) : Ctl("continue"), Ctl("wait") };
            var f = F(10f + k, -82f, 31f, hand: false, inBase: true, running: k % 9 == 0 ? "" : "dig:-72,26");
            var pa = a.Decide(rows, f, P); var pb = b.Decide(rows.Select(r => Conv<PreMove.GatherRow>(r)).ToList(), Conv<PreMove.GatherFacts>(f), Po);
            if (pa.Rule.StartsWith("R6a", StringComparison.Ordinal) && (pa.Index == 0 || pa.Index == 2)) picked++;
            if (pa.Rule != pb.Rule || pa.Index != pb.Index || pa.Why != pb.Why || pa.Replan != pb.Replan) { diff++; if (first == "") first = $"#{k} {pa.Rule}/{pb.Rule}"; }
            if (k % 13 == 5) { a.NoteEnd("dig:-72,26", 1, "막힘", 10.5f + k, P); b.NoteEnd("dig:-72,26", 1, "막힘", 10.5f + k, Po); }
        }
        Program.Check(diff == 0 && picked >= 1 && a.TakeHandRecords().Count == 0 && a.TakeHandEnd() == null,
            $"GVB-off: with gatherhand off (GatherFacts.Hand false) targets through / on base walls are picked as before (R6a {picked} times; 80 looks against PreMoveGather.cs: differences {diff}{(first != "" ? ", first " + first : "")}), no record");
    }

    // ---- run: a visible target taken while its way broke nothing; its way now breaks a base wall — let go (trapped: goes on)
    static void RunLetGo()
    {
        GatherPick Third(int bw, bool trapped, out GatherScriptState st)
        {
            st = new GatherScriptState(551);
            var t0 = Vis(-72, 26, 15, 2, bw: 0, cell: 0); var o = Vis(-82, 45, 30, 3, bw: 0, cell: 0);
            st.Decide(new List<GatherRow> { t0, o, Ctl("wait") }, F(0f, -82f, 31f, trapped: trapped), P);
            st.Decide(new List<GatherRow> { t0, o, Ctl("continue"), Ctl("wait") }, F(3f, -81f, 31f, trapped: trapped, running: t0.Key), P);
            return st.Decide(new List<GatherRow> { Vis(-72, 26, 14, 2, bw: bw, cell: 0), o, Ctl("continue"), Ctl("wait") }, F(5f, -80f, 31f, trapped: trapped, running: t0.Key), P);
        }
        var p = Third(1, false, out var s1); var pc = Third(0, false, out _); var pt = Third(1, true, out _);
        Program.Check(p.Rule == "R6a-보이는대상" && p.Index == 1 && s1.CommitKey == "dig:-82,45" && p.Why.Contains("하던 채집(dig:-72,26)을 놓음") && pc.Rule == "R6-하던채집계속" && pt.Rule == "R6-하던채집계속",
            $"GVB-run: the running visible target's way now breaks a base wall — let go, the other one taken ({p.Rule} {s1.CommitKey}); 0: goes on ({pc.Rule}); trapped: goes on ({pt.Rule})");
    }

    // ---- resume: a stopped visible dig (eaten / backed off) whose way breaks a base wall is not resumed; trapped it is
    static void Resume()
    {
        GatherPick Look(int bw, bool inBase, bool trapped, bool above, out GatherScriptState st)
        {
            st = new GatherScriptState(561);
            return st.Decide(new List<GatherRow> { Resume(-72, 26, bw), Ctl("wait") }, F(10f, -82f, 31f, above: above, inBase: inBase, trapped: trapped), P);
        }
        var p1 = Look(1, true, false, false, out var s1); var r1 = s1.TakeHandRecords().FirstOrDefault(r => r.Q == "Q1-visible");
        var p0 = Look(0, true, false, false, out _);
        var pt = Look(1, true, true, false, out _);
        var pk = Look(1, true, false, true, out var sk); string endK = sk.TakeHandEnd();
        Program.Check(p1.Rule != "R6-하던채집재개" && p1.Why.Contains("멈췄던 채집(dig:-72,26)을 다시 잇지 않음") && r1 != null && r1.Get("base") == "1" && !(p1.ReplanReason ?? "").StartsWith("채집 스크립트 손 규칙", StringComparison.Ordinal)
            && p0.Rule == "R6-하던채집재개" && pt.Rule == "R6-하던채집재개" && pk.Rule != "R6-하던채집재개" && endK == null,
            $"GVB-resume: a stopped visible dig whose way breaks a base wall is not resumed ({p1.Rule}, asked {p1.Replan}; 0: {p0.Rule}; trapped: {pt.Rule}); a K3 step does not end ({pk.Rule}, end {(endK == null ? "none" : endK)})");
    }

    // ---- record: written once while it breaks base walls, again after a look where it broke none
    static void RecordAgain()
    {
        int Recs(int[] seq)
        {
            var st = new GatherScriptState(572); int n = 0;
            for (int k = 0; k < seq.Length; k++)
            {
                st.Decide(new List<GatherRow> { Vis(-72, 26, 15, 2, bw: seq[k], cell: 0), Vis(-82, 45, 30, 3, bw: 0, cell: 0), Ctl("wait") }, F(10f + k, -82f, 31f), P);
                n += st.TakeHandRecords().Count(r => r.Q == "Q1-visible" && r.Key == "dig:-72,26");
            }
            return n;
        }
        int again = Recs(new[] { 1, 0, 1 }), held = Recs(new[] { 1, 1, 1 });
        Program.Check(again == 2 && held == 1, $"GVB-record: breaking, not, breaking again — written {again} times (want 2); breaking three looks — {held} (want 1)");
    }

    // ---- mine: a standing mine / a gather group / an off-goal ore on a base perimeter cell (a dirt goal on a dirt ring)
    static void Mine()
    {
        GatherPick Look(GatherRow t, bool trapped, bool above, out string end, out HandRecord rec)
        {
            var st = new GatherScriptState(581);
            var p = st.Decide(new List<GatherRow> { t, Exit(-79, 40, 3, 20, -80f, 60f, "k"), Ctl("wait") }, F(10f, -74f, 31f, above: above, inBase: true, trapped: trapped), P);
            end = st.TakeHandEnd(); rec = st.TakeHandRecords().FirstOrDefault(r => r.Q == "Q1-visible"); return p;
        }
        var pIn = Look(MineRow(-73, 31, 1), false, true, out string eIn, out var rIn);
        var pT = Look(MineRow(-73, 31, 1), true, false, out _, out var rT);
        var pNo = Look(MineRow(-73, 31, 0), false, true, out _, out var rNo);
        var pGrp = Look(MineRow(-73, 31, 2, "gather_group"), false, false, out _, out var rGrp);
        var pGrp0 = Look(MineRow(-73, 31, 0, "gather_group"), false, false, out _, out _);
        Program.Check(pIn.Index != 0 && eIn == null && rIn != null && rIn.Key == "mine:-73,31" && rIn.Get("bcell") == "1" && pT.Index == 0 && rT?.Get("trapped") == "1"
            && pNo.Index == 0 && pNo.Rule.StartsWith("R6a", StringComparison.Ordinal) && rNo == null && pGrp.Index != 0 && rGrp != null && pGrp0.Index == 0,
            $"GVB-mine: a standing mine on a base ring cell is not mined, the K3 step goes on ({pIn.Rule}, end {(eIn == null ? "none" : eIn)}); trapped it is ({pT.Rule}); a cell on no perimeter as before ({pNo.Rule}); a group with ring cells left out ({pGrp.Rule}; 0: {pGrp0.Rule})");
        GatherPick Off(int cell, bool trapped)
        {
            var st = new GatherScriptState(582);
            var ore = new GatherRow { Kind = "mine", Key = "mine:-80,32", ExKey = "mine:-80,32", HasPos = true, X = -80, Y = 32, Dist = 1, OffOre = true, Item = "TinOre", OreSeen = 1, BaseCell = cell };
            return st.Decide(new List<GatherRow> { ore, Exit(-79, 40, 3, 20, -80f, 60f, "k"), Ctl("wait") }, F(10f, -81f, 32f, trapped: trapped), P);
        }
        var q0 = Off(0, false); var q1 = Off(1, false); var qt = Off(1, true);
        Program.Check(q0.Rule == "R6o-목표밖광석" && q1.Rule != "R6o-목표밖광석" && qt.Rule == "R6o-목표밖광석", $"GVB-mine (Q2): an off-goal ore on a base ring cell is not taken on the way ({q1.Rule}; 0: {q0.Rule}; trapped: {qt.Rule})");
    }

    // ---- cells: BasePlanMap.PerimeterCell / PerimeterCount — whoever's plan; no pillar
    static void Cells()
    {
        // a room x −86..−74, y 26..38 with a 1×1 pillar at (−80,32) and a 3×3 pillar −84..−82 × 34..36 (not inside); a double ring
        // −73 (inner) and −72 (outer) east of it
        var ins = new List<(int x, int y)>();
        for (int x = -86; x <= -74; x++) for (int y = 26; y <= 38; y++)
            if (!(x == -80 && y == 32) && !(x >= -84 && x <= -82 && y >= 34 && y <= 36)) ins.Add((x, y));
        var gem = new List<BasePlanMap> { BasePlanMap.From(ins, new[] { (-90, 30) }, null, (-80, 39), "gemini") };
        var own = new List<BasePlanMap> { BasePlanMap.From(ins, null, null, null, "claude") };
        // 고침 5 (HEAD 결정 11-16): the fill reads the base wall band (BaseWallCell, isWall: the double ring −87..−73 × 25..39 and
        // −88..−72 × 24..40, the pillars) — the outer ring and the corner are base walls now (were 0: impl-g1.md 270 '바깥 고리 아님');
        // without isWall the perimeter cell as before (outerOld, cornerOld)
        var wall = new HashSet<(int x, int y)>();
        for (int x = -88; x <= -72; x++) for (int y = 24; y <= 40; y++) wall.Add((x, y));
        foreach (var t in ins) wall.Remove(t);
        Func<(int x, int y), bool> isWall = wall.Contains;
        int C(IList<BasePlanMap> pl, int x, int y) => BasePlanMap.PerimeterCount(new[] { (x, y) }, pl, isWall);
        int inner = C(gem, -73, 31), outer = C(gem, -72, 31), innerOwn = C(own, -73, 31), corner = C(gem, -73, 25), top = C(gem, -80, 39), gap = C(gem, -90, 30);
        int pillar = C(gem, -80, 32), big = C(gem, -83, 35), bigSide = C(gem, -84, 34), inside = C(gem, -78, 31), far = C(gem, -60, 31);
        int outerOld = BasePlanMap.PerimeterCount(new[] { (-72, 31) }, gem), cornerOld = BasePlanMap.PerimeterCount(new[] { (-73, 25) }, gem);
        int group = BasePlanMap.PerimeterCount(BasePlanMap.GroupCells(new[] { "WallDirtBlock@-73,31", "WallDirtBlock@-73,32", "WallDirtBlock@-80,32", "bad", "X@1" }), own, isWall);
        Program.Check(inner == 1 && innerOwn == 1 && outer == 1 && corner == 1 && top == 1 && gap == 1 && pillar == 0 && big == 0 && bigSide == 0 && inside == 0 && far == 0 && group == 2 && outerOld == 0 && cornerOld == 0,
            $"GVB-cells: the ring next to the room is a base wall (Gemini's {inner}, own {innerOwn}), the door spot {top}, a gap {gap}, the outer ring {outer}, the corner {corner} (고침 5; perimeter cell only: {outerOld}, {cornerOld}); a pillar {pillar}, a 3×3 pillar's middle {big} / side {bigSide}, inside {inside}, far {far} are not; group cells on the own plan's ring {group}");
        // a single ring: the item on the ring cell itself is perimeter (the crossing count reads that way as a wall-face ore: 0)
        var path = new List<(int x, int y, bool wall)>(); for (int x = -81; x <= -74; x++) path.Add((x, 31, false)); path.Add((-73, 31, true));
        var cross = BasePlanMap.PlanWalls(own, -82, 31, path);
        Program.Check(cross != null && cross.Count == 0 && C(own, -73, 31) == 1, $"GVB-cells (single ring): the way ending on the ring cell crosses nothing ({cross?.Count}), the target cell is perimeter — BaseCell 1 (the own plan too)");
    }

    // ---- wayout (고침 4, review-g1-3 D1 · D2 · D5): BasePlanMap.WayOut / Trapped on a small seen map — the room x −86..−74,
    // y 26..38 (Gemini's plan, a gap spot at (−87,30) in its edge), a dirt ring around it (x −87 / −73, y 25 / 39), seen open
    // ground around that (x −100..−60, y 15..50, every cell seen: no new ground). reached: 4-way walk over open cells from (−80,31)
    static (string way, bool trapped) Scene(Action<HashSet<(int x, int y)>> walls, bool walkNew = false, IEnumerable<(int x, int y)> doors = null, bool held = false, bool doubleRing = false)
    {
        var ins = new List<(int x, int y)>(); for (int x = -86; x <= -74; x++) for (int y = 26; y <= 38; y++) ins.Add((x, y));
        var plans = new List<BasePlanMap> { BasePlanMap.From(ins, new[] { (-87, 30) }, null, null, "gemini") };
        var wall = new HashSet<(int x, int y)>();
        void Ring(int x0, int y0, int x1, int y1) { for (int x = x0; x <= x1; x++) { wall.Add((x, y0)); wall.Add((x, y1)); } for (int y = y0; y <= y1; y++) { wall.Add((x0, y)); wall.Add((x1, y)); } }
        Ring(-87, 25, -73, 39); if (doubleRing) Ring(-88, 24, -72, 40);
        walls?.Invoke(wall);
        bool Open((int x, int y) c) => c.x >= -100 && c.x <= -60 && c.y >= 15 && c.y <= 50 && !wall.Contains(c);
        var seen = new HashSet<(int x, int y)> { (-80, 31) }; var q = new Queue<(int x, int y)>(); q.Enqueue((-80, 31));
        while (q.Count > 0) { var c = q.Dequeue(); foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) }) if (Open(n) && seen.Add(n)) q.Enqueue(n); }
        string way = BasePlanMap.WayOut(plans, -80, 31, walkNew, c => seen.Contains(c), Open, doors ?? new List<(int x, int y)>());
        return (way, BasePlanMap.Trapped(way, held));
    }
    static void WayOut()
    {
        var shut = Scene(null);                                                       // a ring with no door, no gap open
        var dug = Scene(w => w.Remove((-73, 31)));                                    // D1 ①: a ring cell that is no plan edge dug open
        var owned = Scene(w => w.Remove((-80, 39)));                                  // D1 ②: an owned door off the plan's door spot (the map walks through it)
        var team = Scene(null, doors: new[] { (-80, 39) });                            // a door the map does not walk through, its far side open, out of the base
        var gap = Scene(w => w.Remove((-87, 30)));                                    // the plan's gap open
        var inner = Scene(w => w.Remove((-73, 31)), doubleRing: true);                 // D2: the inner ring broken, the outer ring left
        var innerNew = Scene(w => w.Remove((-73, 31)), walkNew: true, doubleRing: true, held: true);   // D2: new ground seen through it, the dig-out held
        var newOnly = Scene(null, walkNew: true);                                      // new ground on foot inside the base, nothing held
        var outer = Scene(w => { w.Remove((-73, 31)); w.Remove((-72, 31)); }, doubleRing: true, held: true);   // both rings broken: out
        var outside = BasePlanMap.WayOut(new List<BasePlanMap> { BasePlanMap.From(new[] { (-80, 31) }, null, null, null, "gemini") }, -60, 31, false, c => true, c => true, null);
        Program.Check(shut.way == "none" && shut.trapped, $"GVB-wayout (D5, a ring with no door): trapped — {shut}");
        Program.Check(dug.way == "walkout" && !dug.trapped, $"GVB-wayout (D1 ①, a ring cell dug open that is no plan edge): not trapped — {dug}");
        Program.Check(owned.way == "walkout" && !owned.trapped && team.way == "door" && !team.trapped, $"GVB-wayout (D1 ②, a door off the plan's door spot): not trapped — walked through {owned}, a door the map does not walk {team}");
        Program.Check(gap.way == "walkout" && !gap.trapped, $"GVB-wayout (D5, the plan's gap open): not trapped — {gap}");
        Program.Check(inner.way == "none" && inner.trapped && innerNew.way == "walknew" && innerNew.trapped && newOnly.way == "walknew" && !newOnly.trapped && outer.way == "walkout" && !outer.trapped && outside == "",
            $"GVB-wayout (D2, a double ring): the inner ring broken is no way out {inner}; new ground through it while held {innerNew}; new ground not held {newOnly}; both broken {outer}; outside a base '{outside}'");
    }

    // ---- wiring: the fill (AIBrain.BaseWalls.cs) and the script's hook before Q1; the way out read from the move side, not changed
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static void Wiring()
    {
        string bw = Src("AIBrain.BaseWalls.cs"), gh = Src("AIBrain.GatherHand.cs"), sc = Src("Core/AIGatherScript.cs"), hd = Src("Core/AIGatherHand.cs");
        int fill = bw.IndexOf("private static void GatherBaseWallFill(", StringComparison.Ordinal);
        bool fills = fill >= 0
            && bw.IndexOf("rows[i].BaseCell = BasePlanMap.PerimeterCount(t.kind == \"mine\" ? new List<(int x, int y)> { (t.tile.x, t.tile.y) } : BasePlanMap.GroupCells(t.resources), plans, isWall); }", fill, StringComparison.Ordinal) > fill   // 고침 5: the base wall band (one wall read per fill)
            && bw.IndexOf("bases = BaseWallBases(); plans = AIEdge.BasePlans(); isWall = BaseWallReader(server);", fill, StringComparison.Ordinal) > fill
            // 제작K3-기지벽 (2026-11-16): a dig row's facts are one function now (DigRowBase), the craft side's K3 reads its ores in view by it too
            && bw.IndexOf("DigRowBase(server, player, plan, t.tile, bases, plans, rows[i], isWall);", fill, StringComparison.Ordinal) > fill
            && bw.IndexOf("row.BaseCell = targetWall ? Math.Min(1, BasePlanMap.PerimeterCount(new List<(int x, int y)> { (tile.x, tile.y) }, plans, isWall)) : 0; }", fill, StringComparison.Ordinal) > fill
            && bw.IndexOf("GatherBaseTrapped(server, player, plans, f);", fill, StringComparison.Ordinal) > fill
            && bw.IndexOf("if (t.kind == \"mine\" || t.kind == \"gather_group\")", fill, StringComparison.Ordinal) is int fm && fm > fill && bw.IndexOf("if (t.kind != \"dig\") continue;", fill, StringComparison.Ordinal) > fm
            && !bw.Contains("PlanOf(") && !bw.Replace("bool held = _gsRuns.TryGetValue(AIAgent.Cur.Id ?? \"\", out var r)", "").Replace("private static string MbWho => AIAgent.Cur?.Id ?? \"\";", "").Contains("AIAgent.Cur");   // 이동기지벽: the move side's held (its trapped key) and the frame cache's owner   // whoever's plan: no character's plan is left out (고침 5 B: the one read of this character's held dig-out, GMR-wiring)
        bool wayOut = bw.Contains("if (!BasePlanMap.InAnyReach(plans, me.x, me.y)) { f.InBase = false; f.BaseWayOut = \"\"; f.BaseTrapped = false; return; }")   // 고침 5b (중1): the band's reach
            && bw.Contains("var look = AITravel.Judge(AITravel.Cell(me));")
            && bw.Contains("Func<(int x, int y), bool> reached = c => look.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, open = c => look.State(new AITravelRules.Cell(c.x, c.y)) == 1;")
            && bw.Contains("foreach (var dt in AIDoorFacts.InWindowLastByTile(server, me, AIExploreJudge.Radius).Keys) if (AIEdge.PassDoorTile(dt)) doors.Add((dt.x, dt.y));")
            && bw.Contains("f.BaseWayOut = BasePlanMap.WayOut(plans, me.x, me.y, look.Walk.New, reached, open, doors, isWall ?? BaseWallReader(server));") && bw.Contains("f.BaseTrapped = BasePlanMap.Trapped(f.BaseWayOut, false);");
        bool call = gh.Contains("try { GatherBaseWallFill(server, player, prepared, cands, rows, f); }");
        int hook = sc.IndexOf("        if (hand) stepNote += HandBaseOut(rows, f, P, visible, ref resume, ref own);", StringComparison.Ordinal);
        int q1 = sc.IndexOf("        if (hand) { stepNote += HandQ1(", StringComparison.Ordinal), more = sc.IndexOf("if (f.More) MoreLists(", StringComparison.Ordinal);
        bool order = hook > 0 && q1 > hook && more > 0 && more < hook && sc.Substring(hook, q1 - hook).Count(c => c == '\n') == 1;
        bool noAsk = !hd.Contains("HandNo(new HandAnswer(false, \"bw\")") && hd.Contains("if (a.Line != \"1\" && a.Line != \"4\" && (a.Line != \"bw\" || only1 == 0)) return;") && !hd.Contains("NoWayDigOutSay");
        Program.Check(fills && wayOut && call && order && noAsk,
            $"GVB-wiring: the fill gives the dig / mine / group rows their perimeter cells on every plan ({fills}), the way out on foot is the move side's look and doors read by BasePlanMap.WayOut ({wayOut}), GatherHandFill hands the facts ({call}), the hook reads it right before Q1 after the keep-going lists ({order}), nothing asks upward ({noAsk})");
    }

    static string Cut(string s) => s == null ? "" : s.Length <= 240 ? s : s.Substring(0, 240) + "…";
}
