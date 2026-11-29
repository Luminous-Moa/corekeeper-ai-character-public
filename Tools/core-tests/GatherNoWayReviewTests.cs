// GNW7: 채집 NoWay 읽기 검수 (work/2026-11/2026-11-16-채집NoWay읽기/review.md 결함 1 · 2 · 3 · 4 · 7) — the wait's conditions
// (rest, a drop by itself, a resume row, the keep-going's resting targets, an exit asked for, a let-go trip), Held being
// this look's only (the request upward comes back), the request past the cap, the left-out renewed while the mark stays and
// its fact once per mark, the way-out word not while line 4 rests, the hand bundle held within the cap, the goal-ore test.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class GatherNoWayTests
{
    static GatherRow FarRem(int hits) => new GatherRow { Kind = "dig", Key = "dig:0,90", ExKey = "dig:0,90", Progress = true, Remembered = true, HasPos = true, X = 0, Y = 90, Walk = 100, Walls = 10, Hits = hits, Dist = 100, Seen = "1분_전" };
    static GatherRow NearExit() => new GatherRow { Kind = "explore", Key = "travel:area:a:3,0", ExKey = "exit:3,0", Dist = 3, X = 3, Y = 0, GateSteps = 3, Path = 35, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = 35f, FY = 0f, Rec = "미탐색" };
    static GatherFacts H(float now, GatherNoWay w, int hp = 100, int pick = 400, string running = "")
        => new GatherFacts { Now = now, Hp = hp, MaxHp = 100, Hunger = 80, SeenCells = 100, PickDur = pick, PickSpare = 0, BagEmpty = 20, Hand = true, HandQ2 = true, RunningKey = running, GoalLeft = 2, NoWay = w };
    static string Rules(IEnumerable<GatherPick> ps) => string.Join(", ", ps.Select(p => p.Rule + (p.Replan ? "+ask" : "")));

    static void Review()
    {
        // A. line 4's rest (health 30 %, a far remembered target): the rest picks, not the wait
        var restRows = new List<GatherRow> { FarRem(20), NearExit(), Wait() };
        var pa0 = new GatherScriptState(1531).Decide(restRows, H(10f, null, hp: 30), P);
        var pa = new GatherScriptState(1531).Decide(restRows, H(10f, Later(1), hp: 30), P);
        Program.Check(pa0.Rule == "R5-체력기다림" && pa.Rule == pa0.Rule, $"GNW7 A. line 4's rest is not the wait ({pa.Rule}; off {pa0.Rule})");

        // B. only a drop that comes by itself; C. a resume row — taken as before
        var drop = Row("pickup", "pickup:2,0", true, 1f, 2, 0); drop.ComesByItself = true;
        var pb = new GatherScriptState(3).Decide(new List<GatherRow> { drop, Wait() }, F(1f, Later(1)), P);
        var res = new GatherRow { Kind = "expedition_resume", Key = "resume:mine:4,0", ExKey = "resume:mine:4,0", Progress = true };
        var pc = new GatherScriptState(3).Decide(new List<GatherRow> { res, Wait() }, F(1f, Later(1)), P);
        Program.Check(pb.Rule == "R6a-저절로들어올것" && pc.Rule == "R6-하던채집재개", $"GNW7 B·C. a drop coming by itself ({pb.Rule}) and a resume row ({pc.Rule}) are taken, not waited over");

        // H. the keep-going while its targets rest: no wait
        var sh = new GatherScriptState(4); sh.SkipTargetsUntil = 100f;
        var ph = sh.Decide(new List<GatherRow> { Prep(), Exit(9), Wait() }, F(1f, Later(1), more: true), P);
        Program.Check(ph.Rule != "M-길찾기기다림", $"GNW7 H. the keep-going does not wait while its targets rest ({ph.Rule})");

        // M. one wait, then no put-off ore: the self-recovery's request goes again (Held is that look's only)
        var sm = new GatherScriptState(6); sm.StallSteps = P.MaxSelfSteps + 1;
        var m1 = sm.Decide(new List<GatherRow> { Exit(9), Wait() }, F(1f, Later(1)), P);
        var m2 = sm.Decide(new List<GatherRow> { Mine(3, 2f), Wait() }, F(2f, new GatherNoWay()), P);
        Program.Check(m1.Rule == "R5-길찾기기다림" && !m1.Replan && m2.Replan, $"GNW7 M. after a wait the next look without a put-off ore asks upward (self-recovery used up: {m1.Rule} → {m2.Rule}, asked {m2.Replan})");

        // G. past the cap, the put-off ore still there: the self-recovery's request goes
        var sg = new GatherScriptState(6); sg.StallSteps = P.MaxSelfSteps + 1; var gs = new List<GatherPick>();
        for (int i = 0; i < 4; i++) gs.Add(sg.Decide(new List<GatherRow> { Exit(9), Wait() }, F(1f + i, Later(1)), P));
        Program.Check(gs.Take(3).All(p => !p.Replan) && gs[3].Replan && !gs[3].Rule.StartsWith("R5-길", StringComparison.Ordinal), $"GNW7 G. past the cap the self-recovery's request goes ({Rules(gs)})");

        // D. a mark that stays 80 s keeps the ore out (renewed every look); its fact once
        var dRows = new List<GatherRow> { Rem(1, 20), Exit(9), Wait() }; var sd = new GatherScriptState(2); var ds = new List<GatherPick>();
        foreach (float t in new[] { 1f, 40f, 80f }) ds.Add(sd.Decide(dRows, F(t, Others("dig:1,9")), P));
        Program.Check(ds.All(p => p.Index != 0) && sd.Excluded("dig:1,9", 80f) && ds.Count(p => p.Why.Contains(GatherNoWay.OthersWhy)) == 1,
            $"GNW7 D. a mark 80 s long keeps the ore out ({Rules(ds)}), its fact once");

        // 결함 2: a key left out longer for another reason — the fact at the mark's first look only; the mark gone and back: once more
        var s2 = new GatherScriptState(2); s2.Leave("dig:1,9", 120f, "진척 없음", 1f); int facts = 0;
        for (int i = 0; i < 6; i++) if (s2.Decide(dRows, F(2f + i, Others("dig:1,9")), P).Why.Contains(GatherNoWay.OthersWhy)) facts++;
        s2.Decide(dRows, F(9f, new GatherNoWay()), P);
        bool again = s2.Decide(dRows, F(10f, Others("dig:1,9")), P).Why.Contains(GatherNoWay.OthersWhy);
        Program.Check(facts == 1 && again, $"GNW7 결함 2. left out longer before: the fact at the mark's first look only ({facts} of 6), again when the mark comes back ({again})");

        // E. (G-1 고침 3) no way-out word at all: the digout mark is no longer read — none while line 4 rests, none at full health
        GatherNoWay Dg() => GatherNoWay.Of(new Dictionary<string, string> { [MoveStepRules.NoWayDigOut] = MoveStepRules.NoWayOthersWall }, null, k => false);
        var pe = new GatherScriptState(1531).Decide(restRows, H(10f, Dg(), hp: 30), P);
        var pe1 = new GatherScriptState(1531).Decide(restRows, H(10f, Dg(), hp: 100), P);
        Program.Check(pe.Rule == "R5-체력기다림" && !pe.Replan && !(pe1.ReplanReason ?? "").Contains("남의 벽에 막혀"), $"GNW7 E (G-1 고침 3). no way-out word: resting ({pe.Rule}, asked {pe.Replan}); at full health the request (if any) says none ({pe1.Rule}: {pe1.ReplanReason})");

        // I. a trip the hand rules let go still runs: the wait takes the wait row, not 'continue'
        var si = new GatherScriptState(5);
        var hand = typeof(GatherScriptState).GetField("_hand", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(si);
        hand.GetType().GetField("LetGoRun").SetValue(hand, "goto:4,4");
        var iRows = new List<GatherRow> { Exit(9), Cont("goto:4,4"), Wait() };
        var pi = si.Decide(iRows, F(1f, Later(1), running: "goto:4,4", hand: true), P);
        Program.Check(Pick(iRows, pi) == "wait R5-길찾기기다림", $"GNW7 I. a let-go trip is not kept going by the wait ({Pick(iRows, pi)})");

        // 결함 3: a corridor run asking for an exit (travel_turn) is answered as before, not kept going by the wait
        var turn = Row("travel_turn", "turn:5,0", false, 3f, 5, 0); turn.ExitMark = AIExploreJudge.ExitNew; turn.Path = 5;
        var tRows = new List<GatherRow> { turn, Cont("travel:area:1:9,0"), Wait() };
        var pt0 = new GatherScriptState(8).Decide(tRows, F(1f, null, running: "travel:area:1:9,0"), P);
        var pt = new GatherScriptState(8).Decide(tRows, F(1f, Later(1), running: "travel:area:1:9,0"), P);
        Program.Check(Pick(tRows, pt) == Pick(tRows, pt0) && pt.Rule != "R5-길찾기기다림", $"GNW7 결함 3. an exit asked for is answered ({Pick(tRows, pt)}; off {Pick(tRows, pt0)})");

        // 결함 4: line 1's bundle (pick 20 < hits 60, GHR-ask-once's scene: a look a second, something new seen all the time) —
        // off it is asked at T; on, with a put-off ore from T on, it is held the three waits and asked at the look past the cap
        GatherPick Look(GatherScriptState st, int k, GatherNoWay w)
        {
            var ex = new GatherRow { Kind = "explore", Key = $"travel:area:a{k}:{k + 3},0", ExKey = $"exit:{k + 3},0", Dist = 3, X = k + 3, Y = 0, GateSteps = 3, Path = 10, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = k + 20f, FY = 0f, Rec = "미탐색" };
            var f = H(10f + k, w, pick: 20); f.X = k; f.SeenCells = k;
            return st.Decide(new List<GatherRow> { FarRem(60), ex, Wait() }, f, P);
        }
        var so = new GatherScriptState(91); int askT = -1; string offWhy = "";
        for (int k = 0; k <= 100 && askT < 0; k++) { var p = Look(so, k, new GatherNoWay()); if (p.Replan) { askT = k; offWhy = p.ReplanReason; } }
        var sn = new GatherScriptState(91); var on = new List<GatherPick>(); bool early = false;
        for (int k = 0; k <= askT + 3 && askT >= 0; k++) { var p = Look(sn, k, k >= askT ? Later(1) : new GatherNoWay()); if (k < askT) early |= p.Replan; else on.Add(p); }
        Program.Check(askT >= 0 && offWhy.StartsWith("채집 스크립트 손 규칙", StringComparison.Ordinal) && !early && on.Count == 4
            && on.Take(3).All(p => !p.Replan && p.Rule == "R5-길찾기기다림") && on[3].Replan && on[3].ReplanReason.StartsWith("채집 스크립트 손 규칙", StringComparison.Ordinal),
            $"GNW7 결함 4. the hand bundle (off: asked {askT} s in) waits within the cap ({Rules(on)})");

        // 결함 7: the goal-ore test — a remembered ore of a wanted item only
        var mem = new Dictionary<(int, int), int> { [(1, 1)] = 5, [(2, 2)] = 6 };
        var go = GatherNoWay.GoalOres((x, y) => mem.TryGetValue((x, y), out int it) ? (true, it) : (false, 0), new HashSet<int> { 5 });
        Program.Check(go("dig:1,1") && !go("dig:2,2") && !go("dig:3,3") && !go(MoveStepRules.NoWayDigOut) && !go(null) && !GatherNoWay.GoalOres(null, new HashSet<int> { 5 })("dig:1,1"),
            "GNW7 결함 7. GoalOres: a remembered ore of a wanted item (dig:1,1) only — not another item's, not a tile without one, not the group key");
    }
}
