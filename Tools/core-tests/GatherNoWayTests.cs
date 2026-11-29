// GNW: 채집 NoWay 읽기 (gathernoway 2026-11-16; Core/AIGatherNoWay.cs, its calls in Core/AIGatherScript.cs · AIGatherMore.Script.cs ·
// AIGatherHand.cs and the wiring AIBrain.GatherNoWay.cs). The gather script reads the move-common marks of its build (movecommon.on).
//   GNW0  GatherNoWay.Of: goal ores told by the key's tile (every dig key is "dig:x,y"), othersWall only, the digout group mark
//   GNW1  a put-off goal ore and no target: the look waits (R5-길찾기기다림) instead of R6p / exploring / R5's request, the running
//         action kept; NoWayMaxWaits looks in a row, then as before; a look that does not come to the wait starts the streak over;
//         a visible target is taken as before; the self-recovery's request waits too
//   GNW2  the keep-going (gathermore): waits (M-길찾기기다림) instead of its end, then ends; its 'slow' waits too
//   GNW3  an ore past walls someone else made: left out a while with the fact (the pick's note once, the request's 'left out')
//   GNW4  the watch's way out only past such walls: the hand rules say it upward once (with a request of the look: its tail)
//   GNW5  off: GatherFacts.NoWay null and an empty mark (nothing marked) pick exactly the same over the scenes above
//   GNW6  the wiring: one call behind AIBrain.MoveRulesGather, the only writer of GatherFacts.NoWay, the marks it reads
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class GatherNoWayTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        var watch = StepScriptState.TestWatch; StepScriptState.TestWatch = null;   // the looks with marks differ from the old copies on purpose
        try { Of(); Waits(); More(); Others(); DigOut(); Off(); Wiring(); Review(); }
        finally { StepScriptState.TestWatch = watch; }
    }

    static GatherRow Row(string kind, string key, bool progress, float dist, int x, int y)
        => new GatherRow { Kind = kind, Key = key, Progress = progress, Dist = dist, X = x, Y = y, HasPos = kind != "wait" && kind != "continue", ExKey = GatherScriptState.ExKeyOf(kind, key, "Wood", x, y) };
    static GatherRow Mine(int x, float d) => Row("mine", $"mine:{x},0", true, d, x, 0);
    static GatherRow Exit(int x) { var r = Row("explore", $"travel:area:1:{x},0", false, 3f, x, 0); r.ExitMark = AIExploreJudge.ExitNew; r.Path = 5; return r; }
    static GatherRow Prep() => new GatherRow { Kind = "craft", Key = "craft:CopperPick", ExKey = "craft:CopperPick", Progress = true };
    static GatherRow Rem(int x, int walk) { var r = Row("dig", $"dig:{x},9", true, walk, x, 9); r.Remembered = true; r.Walk = walk; return r; }
    static GatherRow Wait() => new GatherRow { Kind = "wait", Key = "wait", ExKey = "wait" };
    static GatherRow Cont(string key) => new GatherRow { Kind = "continue", Key = key, ExKey = key };
    static GatherFacts F(float now, GatherNoWay w, bool more = false, string running = "", bool hand = false)
        => new GatherFacts { Now = now, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, More = more, RunningKey = running, Hand = hand, NoWay = w };
    static GatherNoWay Later(int n) => new GatherNoWay { LaterOres = n };
    static GatherNoWay Others(params string[] keys) { var w = new GatherNoWay(); w.OthersOres.AddRange(keys); return w; }
    static string Pick(IList<GatherRow> rows, GatherPick p) => (p.Index < 0 ? "none" : rows[p.Index].Key) + " " + p.Rule;

    // ---------------------------------------------------------------- GNW0
    static void Of()
    {
        var ores = new HashSet<string> { "dig:1,1", "dig:2,2", "dig:3,3" };
        var noWay = new Dictionary<string, string>
        {
            ["dig:2,2"] = MoveStepRules.NoWayOthersWall, ["dig:1,1"] = MoveStepRules.NoWayOthersWall, ["dig:3,3"] = MoveStepRules.NoWayBlocked,
            ["dig:9,9"] = MoveStepRules.NoWayOthersWall, [MoveStepRules.NoWayDigOut] = MoveStepRules.NoWayOthersWall,
        };
        var w = GatherNoWay.Of(noWay, new[] { "dig:1,1", "dig:8,8", "dig:3,3" }, ores.Contains);
        var none = GatherNoWay.Of(new Dictionary<string, string> { ["dig:1,1"] = MoveStepRules.NoWayBlocked }, new string[0], ores.Contains);
        var nul = GatherNoWay.Of(null, null, ores.Contains);
        Program.Check(w.LaterOres == 2 && string.Join(" ", w.OthersOres) == "dig:1,1 dig:2,2"
            && none.LaterOres == 0 && none.OthersOres.Count == 0 && nul.LaterOres == 0 && nul.OthersOres.Count == 0,
            $"GNW0. Of: put-off goal ores {w.LaterOres} (not the frontier end dig:8,8), othersWall goal ores sorted ({string.Join(" ", w.OthersOres)}; not blocked, not a non-ore), the digout group key not read (G-1 고침 3); nothing marked: empty");
    }

    // ---------------------------------------------------------------- GNW1
    static void Waits()
    {
        // 1. a preparation step and new ground, no target: off R6p; with a put-off ore 3 waits, then R6p
        var rows = new List<GatherRow> { Prep(), Exit(9), Wait() };
        var off = new GatherScriptState(7).Decide(rows, F(1f, null), P);
        var s = new GatherScriptState(7); var seq = new List<string>(); bool replan = false;
        for (int i = 0; i < 5; i++) { var p = s.Decide(rows, F(1f + i, Later(1)), P); seq.Add(p.Rule); replan |= p.Replan; }
        Program.Check(off.Rule.StartsWith("R6p", StringComparison.Ordinal) && seq.Take(3).All(r => r == "R5-길찾기기다림") && seq[3].StartsWith("R6p", StringComparison.Ordinal) && !replan
            && rows[s.Decide(rows, F(9f, Later(1)), P).Index].Kind != "wait",
            $"GNW1 1. no target, a put-off ore: wait {GatherNoWay.NoWayMaxWaits} looks instead of R6p ({string.Join(", ", seq)}; off {off.Rule}), no request upward");
        // 2. only new ground: the wait instead of exploring; nothing at all: no request upward while waiting, then R5's request
        var ex = new List<GatherRow> { Exit(9), Wait() };
        var pe0 = new GatherScriptState(3).Decide(ex, F(1f, null), P); var pe = new GatherScriptState(3).Decide(ex, F(1f, Later(2)), P);
        var bare = new List<GatherRow> { Wait() };
        var pn0 = new GatherScriptState(3).Decide(bare, F(1f, null), P);
        var sn = new GatherScriptState(3); var n = new List<GatherPick>(); for (int i = 0; i < 4; i++) n.Add(sn.Decide(bare, F(1f + i, Later(1)), P));
        Program.Check(pe0.Rule.StartsWith("R6c", StringComparison.Ordinal) && Pick(ex, pe) == "wait R5-길찾기기다림" && pn0.Replan && pn0.Nothing
            && n.Take(3).All(p => !p.Replan && !p.Nothing && p.Rule == "R5-길찾기기다림") && n[3].Replan && n[3].Nothing,
            $"GNW1 2. new ground only: {Pick(ex, pe)} (off {pe0.Rule}); nothing: no request while waiting ({string.Join(", ", n.Select(p => p.Rule + (p.Replan ? "+ask" : "")))}; off {pn0.Rule}{(pn0.Replan ? "+ask" : "")})");
        // 3. the running action is kept while waiting
        var run = new List<GatherRow> { Exit(9), Cont("goto:4,4"), Wait() };
        var pr = new GatherScriptState(5).Decide(run, F(1f, Later(1), running: "goto:4,4"), P);
        Program.Check(Pick(run, pr) == "goto:4,4 R5-길찾기기다림", $"GNW1 3. the running action goes on while waiting ({Pick(run, pr)})");
        // 4. a look with a visible target breaks the streak: three more waits after it; a visible target is taken as before
        var tgt = new List<GatherRow> { Mine(3, 2f), Prep(), Wait() };
        var st = new GatherScriptState(9); var r4 = new List<string>();
        for (int i = 0; i < 3; i++) r4.Add(st.Decide(rows, F(1f + i, Later(1)), P).Rule);
        var pt = st.Decide(tgt, F(4f, Later(1)), P); r4.Add(pt.Rule); st.NoteEnd("mine:3,0", 2, "", 4.5f, P);
        for (int i = 0; i < 4; i++) r4.Add(st.Decide(rows, F(5f + i, Later(1)), P).Rule);
        Program.Check(pt.Rule == "R6a-보이는대상" && r4.Count(r => r == "R5-길찾기기다림") == 6 && r4[7].StartsWith("R6p", StringComparison.Ordinal),
            $"GNW1 4. a visible target is taken ({pt.Rule}) and the streak starts over after it ({string.Join(", ", r4)})");
        // 5. the self-recovery used up: no request upward while waiting (off: asked)
        var su = new GatherScriptState(6); su.StallSteps = P.MaxSelfSteps + 1; var pu = su.Decide(ex, F(1f, Later(1)), P);
        var su0 = new GatherScriptState(6); su0.StallSteps = P.MaxSelfSteps + 1; var pu0 = su0.Decide(ex, F(1f, null), P);
        Program.Check(!pu.Replan && pu.Rule == "R5-길찾기기다림" && pu0.Replan, $"GNW1 5. self-recovery used up: no request while waiting ({pu.Rule}); off: asked ({pu0.Rule})");
        // 6. targets resting after failures: no wait (the put-off ore would not be taken either)
        var sr = new GatherScriptState(4); sr.SkipTargetsUntil = 100f; var prs = sr.Decide(ex, F(1f, Later(1)), P);
        Program.Check(prs.Rule != "R5-길찾기기다림", $"GNW1 6. while the targets rest no wait ({prs.Rule})");
    }

    // ---------------------------------------------------------------- GNW2
    static void More()
    {
        var rows = new List<GatherRow> { Prep(), Exit(9), Wait() };
        var s0 = new GatherScriptState(7); var p0 = s0.Decide(rows, F(1f, null, more: true), P);
        var s = new GatherScriptState(7); var seq = new List<string>(); var done = new List<string>();
        for (int i = 0; i < 4; i++) { seq.Add(s.Decide(rows, F(1f + i, Later(1), more: true), P).Rule); done.Add(s.MoreDone); }
        Program.Check(p0.Rule == "M-이어캐기끝" && s0.MoreDone == "none" && seq.Take(3).All(r => r == "M-길찾기기다림") && done.Take(3).All(d => d == "") && seq[3] == "M-이어캐기끝" && done[3] == "none",
            $"GNW2 1. the keep-going waits for a put-off ore's way ({string.Join(", ", seq)}; verdicts '{string.Join("','", done)}'), then ends; off: {p0.Rule} at once");
        var su = new GatherScriptState(6); su.StallSteps = P.MaxSelfSteps + 1; var pu = su.Decide(rows, F(1f, Later(1), more: true), P);
        var su0 = new GatherScriptState(6); su0.StallSteps = P.MaxSelfSteps + 1; su0.Decide(rows, F(1f, null, more: true), P);
        Program.Check(pu.Rule == "M-길찾기기다림" && su.MoreDone == "" && !pu.Replan && su0.MoreDone == "none",
            $"GNW2 2. self-recovery used up while waiting: no verdict (not 'slow': '{su.MoreDone}'), no request; off: ends at once ({su0.MoreDone})");
    }

    // ---------------------------------------------------------------- GNW3
    static void Others()
    {
        var rows = new List<GatherRow> { Rem(1, 20), Exit(9), Wait() };
        var p0 = new GatherScriptState(2).Decide(rows, F(1f, null), P);
        var s = new GatherScriptState(2);
        var p1 = s.Decide(rows, F(1f, Others("dig:1,9")), P); var p2 = s.Decide(rows, F(2f, Others("dig:1,9")), P);
        bool outNow = s.Excluded("dig:1,9", 2f), outLater = s.Excluded("dig:1,9", 2f + P.FailExcludeSeconds + 1f);
        var p3 = s.Decide(rows, F(2f + P.FailExcludeSeconds + 1f, new GatherNoWay()), P);
        Program.Check(Pick(rows, p0) == "dig:1,9 R6b-기억한대상" && p1.Index != 0 && p2.Index != 0 && outNow && !outLater && Pick(rows, p3) == "dig:1,9 R6b-기억한대상"
            && p1.Why.Contains(GatherNoWay.OthersWhy) && p1.Why.Contains("dig:1,9") && !p2.Why.Contains(GatherNoWay.OthersWhy) && s.ExcludedText(2f).Contains(GatherNoWay.OthersWhy),
            $"GNW3 1. an ore past walls someone else made is left out {P.FailExcludeSeconds:F0} s (not picked: {p1.Rule}, {p2.Rule}; back after the mark went: {Pick(rows, p3)}; off {Pick(rows, p0)}), the fact once in the pick's why and in the left-out list ({s.ExcludedText(2f)})");
        // the request upward says it
        var bare = new List<GatherRow> { Wait() }; var sb = new GatherScriptState(3); var pb = sb.Decide(bare, F(1f, Others("dig:5,5")), P);
        Program.Check(pb.Replan && pb.ReplanReason.Contains("dig:5,5(" + GatherNoWay.OthersWhy), $"GNW3 2. the request upward lists it: {pb.ReplanReason}");
    }

    // ---------------------------------------------------------------- GNW4
    static void DigOut()
    {
        // G-1 고침 3 (2026-11-16, 사용자 결정 2 '기지에서 나갈 길이 벽뿐이면 파고 나감'): the move side no longer sets NoWay["digout"]
        // (movefix-trapped: trapped in a base it offers the dig ways out) and the gather side no longer reads it — a mark that still
        // came is no goal ore and says nothing upward (before: GNW4 said '남의 벽에 막혀 나갈 길 없음' once)
        var rows = new List<GatherRow> { Mine(3, 2f), Wait() };
        GatherNoWay D() => GatherNoWay.Of(new Dictionary<string, string> { [MoveStepRules.NoWayDigOut] = MoveStepRules.NoWayOthersWall }, null, k => GatherScriptState.KeyTile(k, out _, out _));   // the brain's goal-ore test reads a dig key's tile (GoalOres)
        var s = new GatherScriptState(1);
        var p1 = s.Decide(rows, F(1f, D(), hand: true), P); var p2 = s.Decide(rows, F(200f, D(), hand: true), P);
        var pw = new GatherScriptState(2).Decide(new List<GatherRow> { Wait() }, F(1f, D(), hand: true), P);
        const string say = "남의 벽에 막혀 나갈 길 없음";
        Program.Check(D().OthersOres.Count == 0 && D().LaterOres == 0 && p1.Rule == "R6a-보이는대상" && !p1.Replan && !p2.Replan && pw.Replan && pw.Nothing && !pw.ReplanReason.Contains(say),
            $"GNW4 (G-1 고침 3). a digout group mark is not read: no goal ore from it, no word upward ({p1.Rule}, asked {p1.Replan}/{p2.Replan}); R5's own request has no way-out word ({pw.ReplanReason})");
    }

    // ---------------------------------------------------------------- GNW5
    static void Off()
    {
        // every scene above with NoWay null and with an empty mark: the same picks, requests, verdicts and left-out lists
        var scenes = new List<(List<GatherRow> rows, bool more, bool hand, string running, int stall)>
        {
            (new List<GatherRow> { Prep(), Exit(9), Wait() }, false, false, "", 0),
            (new List<GatherRow> { Exit(9), Wait() }, false, true, "", 0),
            (new List<GatherRow> { Wait() }, false, true, "", 0),
            (new List<GatherRow> { Exit(9), Cont("goto:4,4"), Wait() }, false, false, "goto:4,4", 0),
            (new List<GatherRow> { Mine(3, 2f), Prep(), Wait() }, false, true, "", 0),
            (new List<GatherRow> { Exit(9), Wait() }, false, false, "", P.MaxSelfSteps + 1),
            (new List<GatherRow> { Prep(), Exit(9), Wait() }, true, true, "", 0),
            (new List<GatherRow> { Prep(), Exit(9), Wait() }, true, false, "", P.MaxSelfSteps + 1),
            (new List<GatherRow> { Rem(1, 20), Exit(9), Wait() }, false, true, "", 0),
        };
        int looks = 0, diff = 0; var first = "";
        for (int k = 0; k < scenes.Count; k++)
        {
            var sc = scenes[k];
            var a = new GatherScriptState((uint)(k + 11)); var b = new GatherScriptState((uint)(k + 11)); a.StallSteps = b.StallSteps = sc.stall;
            for (int i = 0; i < 6; i++)
            {
                float now = 1f + 40f * i;
                var pa = a.Decide(sc.rows, F(now, null, sc.more, sc.running, sc.hand), P); var pb = b.Decide(sc.rows, F(now, new GatherNoWay(), sc.more, sc.running, sc.hand), P);
                looks++;
                string ta = $"{pa.Index} {pa.Rule} {pa.Why} {pa.Replan} {pa.ReplanReason} {pa.Nothing} {a.MoreDone} {a.ExcludedText(now)} {a.StallSteps} {a.Draws}";
                string tb = $"{pb.Index} {pb.Rule} {pb.Why} {pb.Replan} {pb.ReplanReason} {pb.Nothing} {b.MoreDone} {b.ExcludedText(now)} {b.StallSteps} {b.Draws}";
                if (ta != tb) { diff++; if (first == "") first = $" — scene {k} look {i}: '{ta}' vs '{tb}'"; }
            }
        }
        Program.Check(diff == 0 && looks == scenes.Count * 6, $"GNW5. off: no marks (null) and an empty mark pick the same over {looks} looks of {scenes.Count} scenes (differences {diff}){first}");
    }

    // ---------------------------------------------------------------- GNW6
    static void Wiring()
    {
        string gs = Src("AIBrain.GatherScript.cs"), fill = Src("AIBrain.GatherNoWay.cs");
        int calls = Regex.Matches(gs, @"GatherNoWayFill\(").Count;
        bool call = gs.Contains("        if (MoveRulesGather) GatherNoWayFill(prepared, f);   //");
        int at = gs.IndexOf("GatherNoWayFill(prepared, f)", StringComparison.Ordinal), dec = gs.IndexOf("var d = st.Decide(rows, f, P);", StringComparison.Ordinal);
        // the only writers of GatherFacts.NoWay outside the tests: the fill (its value and null after a failure)
        var dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var writers = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).SelectMany(p => File.ReadAllLines(p).Select(l => (p, l)))
            .Where(x => Regex.IsMatch(x.l, @"\bf\.NoWay\s*=[^=]") || Regex.IsMatch(x.l, @"\bNoWay\s*=\s*GatherNoWay")).Select(x => Path.GetFileName(x.p)).Distinct().ToList();
        Program.Check(calls == 1 && call && at >= 0 && at < dec && writers.Count == 1 && writers[0] == "AIBrain.GatherNoWay.cs"
            && fill.Contains("f.NoWay = GatherNoWay.Of(ctx.NoWay, ctx.Later, goalOre);") && fill.Contains("GatherNoWay.GoalOres((x, y) => AIMemory.OreAt(new int2(x, y), out var ore) ? (true, (int)ore.ore) : (false, 0), want);") && fill.Contains("foreach (var w in S._wantedNow) want.Add((int)w);") && fill.Contains("want.Add((int)Goal.item);"),
            $"GNW6. the wiring: one call behind MoveRulesGather before Decide ({calls}), GatherFacts.NoWay written only by AIBrain.GatherNoWay.cs ({string.Join(",", writers)}), from the build's NoWay / Later with goal ores by their tile");
        // the calls in the script read the marks only behind GatherFacts.NoWay
        string sc = Src("Core/AIGatherScript.cs"), mo = Src("Core/AIGatherMore.Script.cs"), ha = Src("Core/AIGatherHand.cs");
        var uses = new[] { sc, mo, ha }.SelectMany(t => t.Split('\n')).Where(l => Regex.IsMatch(l, @"NoWay(Look|Wait|Held|DigOutSay)\b") && !l.TrimStart().StartsWith("//")).Select(l => l.Trim()).ToList();
        Program.Check(uses.Count == 5 && uses.All(l => l.StartsWith("if (f.NoWay != null", StringComparison.Ordinal)),   // G-1 고침 3: the digout word (NoWayDigOutSay) is gone — five
            $"GNW6. the five calls in the script are behind GatherFacts.NoWay ({uses.Count}): " + string.Join(" | ", uses.Where(l => !l.StartsWith("if (f.NoWay != null", StringComparison.Ordinal))));
    }
}
