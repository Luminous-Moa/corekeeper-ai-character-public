// BASEWIDENFIX4 (고침4, 2026-11-20 ⑨′ 334df588 실기): the seal walls as dig-fill cells of a walk (d7: a member's own walk broke its seal
// wall 10 times — on ⑪-2, 사용자 결정 (가): TunnelSkill.WidenSealWalls from WidenState, open jobs and 30 min after the end, a fill source:
// the closed way first, opened only when it holds it, then filled), the words (the stop's
// dug tiles of that job, the seal's end with the tiles walled), the worker before after a step's end, a pause and a fight in the dig (② at
// once, no 2 min wait — plan-6 3.2-4 '싸움 뒤도 ②').
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BaseWidenTests
{
    public static void RunFix4() { Fix4SealWalls(); Fix4Words(); Fix4Prev(); Fix4Wired(); Fix4Review(); Fix4DigFill(); Fix4Fenced(); }

    static void Fix4SealWalls()
    {
        var s = new WidenState();
        s.SealWalled("d7", (-64, 29)); s.SealWalled("d7", (-64, 30)); s.SealWalled("d7", (-64, 30));
        s.SealWalled("d6", (-66, 28));
        var open = s.SealWallsNow(U);
        s.SealEnded("d7", U + 10);
        var soon = s.SealWallsNow(U + 10 + AIBaseWiden.SealWallKeepSeconds - 1);
        var late = s.SealWallsNow(U + 10 + AIBaseWiden.SealWallKeepSeconds);
        Program.Check(open.SetEquals(new[] { (-64, 29), (-64, 30), (-66, 28) }) && s.SealWallCount("d7") == 0 && s.SealWallCount("d6") == 1
                      && soon.Count == 3 && late.SetEquals(new[] { (-66, 28) }) && AIBaseWiden.SealWallKeepSeconds == 1800,
            "BASEWIDENFIX4 d7: the seal walls a walk takes as dig-fill cells — an open job's walls (a tile walled again counted once), an ended job's for 30 min, then forgotten");
        var c = new WidenState(); c.SealWalled("d1", (1, 1)); int before = c.SealWallCount("d1"); c.SealEnded("d1", U); c.SealWalled("d1", (2, 1));
        var again = c.SealWallsNow(U + AIBaseWiden.SealWallKeepSeconds + 5); c.Clear();
        Program.Check(before == 1 && again.Count == 2 && c.SealWallsNow(U).Count == 0 && c.SealWallCount("d1") == 0 && new WidenState().SealWallsNow(U).Count == 0,
            "BASEWIDENFIX4 d7: a job walled again after its end (a reseal) is open again; the state cleared forgets them; none: an empty set (every walk as before)");
    }

    static void Fix4Words()
    {
        var r = new BasePlanRecord();
        var a = Dug(Rect(1, 0, 1, 1), Rect(2, 0, 2, 1)); a.Id = "d9"; var b = Dug(new (int, int)[0], Rect(5, 0, 9, 0)); b.Id = "d10"; r.Digs.Add(a); r.Digs.Add(b);
        int one = AIBaseWiden.DugOf(r, new[] { "d10" }), both = AIBaseWiden.DugOf(r, new[] { "d9", "d10", "d10" });
        string first = AIBaseWiden.StopText(one, new[] { "d10" }, new string[0], 0, null);
        Program.Check(one == 5 && both == AIBaseWiden.Progress(a).dug + 5 && AIBaseWiden.DugOf(r, new[] { "x" }) == 0 && AIBaseWiden.DugOf(null, new[] { "d9" }) == 0 && first.Contains("캔 칸 5칸") && AIBaseWiden.DugAll(r) > 5,
            $"BASEWIDENFIX4 12-2: the first stop's '캔 칸 n칸' counts the jobs it touched, not every job of the record — '{first}'");
        string w3 = AIBaseWiden.SealDoneText(3, 0), w2p = AIBaseWiden.SealDoneText(2, 1), w0 = AIBaseWiden.SealDoneText(0, 0), w0p = AIBaseWiden.SealDoneText(0, 2);
        Program.Check(w3 == "[기지 설계] 넓힌 곳 둘레를 막았어(3칸)." && w2p == "[기지 설계] 넓힌 곳 둘레를 막았어(2칸, 안쪽 한 칸에 막은 곳 1칸(바닥·물건·밭 옆))."
                      && w0 == "[기지 설계] 넓힌 곳 둘레를 막았어." && w0p == "[기지 설계] 넓힌 곳 둘레를 막았어(안쪽 한 칸에 막은 곳 2칸(바닥·물건·밭 옆)).",
            "BASEWIDENFIX4 12-3: the seal's end says the tiles walled (never '0칸'; none known after a restart: no count)");
    }

    // 12-4: the worker before after a step's end (d5: dig → seal R0 0 → door → store), a pause (d6) and a fight in the dig (d10)
    static void Fix4Prev()
    {
        var ms = new List<WidenMember> { M("Claude", 11, 0), M("Grok", 30, 0) };
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(d, s, "Claude", U); d.Phase = AIBaseWiden.PhSeal;
        AIBaseWiden.StepEnd(d, s, U + 1); d.Phase = AIBaseWiden.PhDoor;   // the seal counted nothing: → door (its look)
        AIBaseWiden.StepEnd(d, s, U + 1); d.Phase = AIBaseWiden.PhStore;  // doors done: → store, no worker now
        string gap = AIBaseWiden.Pick(d, s, ms, 0, U + 2, 11, 0), store = AIBaseWiden.Pick(d, s, ms, 0, U + 1 + AIBaseWiden.TurnGapSeconds, 11, 0);
        Program.Check(s.Prev(d.Id).member == "Claude" && gap == null && store == "Claude",
            "BASEWIDENFIX4 12-4 (d5): the step's worker the worker before at a step's end (a step with no worker keeps it) — the store takes it up by ② after 3 s, no 2 min wait");
        var p = new WidenState(); var dp = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(dp, p, "Claude", U); dp.State = BasePlanDig.Doing;
        string ch = AIBaseWiden.Clock(dp, p, U + AIBaseWiden.PauseSeconds + 1);
        string back = AIBaseWiden.Pick(dp, p, ms, 0, U + AIBaseWiden.PauseSeconds + 60, 11, 0);
        Program.Check(ch == "paused" && dp.State == BasePlanDig.Paused && p.Worker(dp.Id) == null && p.Prev(dp.Id).member == "Claude" && back == "Claude",
            "BASEWIDENFIX4 12-4 (d6): a pause (2 min untouched) keeps its worker as the worker before — taken up again by ② within 2 min, no new wait");
        var f = new WidenState(); var df = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(df, f, "Gemini", U);
        AIBaseWiden.TurnEnd(df, f, "Gemini", U);   // the fight / danger branch, dig phase too (Owns)
        var gm = new List<WidenMember> { M("Claude", 11, 0), M("Gemini", 20, 0) };
        Program.Check(AIBaseWiden.Pick(df, f, gm, 0, U + 30, 11, 0) == "Gemini",
            "BASEWIDENFIX4 12-4 (d10): let go for danger in the dig — the worker before: once ok it is taken up by ② (not the nearest after a 2 min wait)");
    }

    static void Fix4Wired()
    {
        string tn = NoComments(Src("AITunnel.cs")), plan = BasePlanSources.Widen, steps = NoComments(Src("AIBaseWidenSteps.cs")), run = NoComments(Src("AIBaseWidenRun.cs"));
        string start = Body(tn, "public override bool Start(World server, Entity player, float now)");
        // on ⑪-2 (사용자 결정 (가)): the seal walls are dig-fill cells — read at Start only for a walk that fills, a fill source of _fw.FillOn, closed first
        // by CountOthers after the others' (their asks counted), opened by the open way and filled (IsFillCell); no separate closer, no SealOpen
        int read = start.IndexOf("try { if (FillOn && DigFillRules.On) seal = WidenSealWalls?.Invoke(); }", StringComparison.Ordinal);
        int fill = start.IndexOf("_fw.FillOn = FillOn && DigFillRules.On && (FillBand != null || _othersFill != null || _sealFill != null);", StringComparison.Ordinal);
        int others = start.IndexOf("if (_fw.FillOn && _othersWall != null) CloseWall = _fw.CountOthers(_othersWall, CloseWall);", StringComparison.Ordinal);
        int sealc = start.IndexOf("if (_fw.FillOn && _sealFill != null) CloseWall = _fw.CountOthers(_sealFill, CloseWall);", StringComparison.Ordinal);
        int trap = start.IndexOf("if (_fw.StartTrapped(FillTrapped))", StringComparison.Ordinal), plan0 = start.IndexOf("if (!TryPlan(server, player, out var plan, out string why))", StringComparison.Ordinal);   // 모드성능 S5: through PlanWay
        Program.Check(tn.Contains("public static Func<HashSet<(int x, int y)>> WidenSealWalls;") && start.IndexOf("BaseCloseFor?.Invoke", StringComparison.Ordinal) < read
                      && read > 0 && fill > read && others > fill && sealc > others && trap > sealc && plan0 > trap
                      && tn.Contains("private bool IsFillCell(int2 p, ObjectID obj) => IsBandCell(p) || _othersFill != null && _othersFill(p, obj) || _sealFill != null && _sealFill(p, obj);")
                      && !tn.Contains("SealOpen(") && !tn.Contains("_sealClosed") && !tn.Contains("_beforeSeal") && !tn.Contains("SealWrap("),
            "BASEWIDENFIX4 d7 wired (on ⑪-2, 사용자 결정 (가)): the seal walls are dig-fill cells of a walk that fills (read at Start after the hook set FillOn) — closed first with their asks counted (the open way only when they hold the closed one), opened and filled once past; no separate protection");
        Program.Check(plan.Contains("TunnelSkill.WidenSealWalls = SealWallsHook;") && plan.Contains("TunnelSkill.WidenSealWalls = null;")
                      && plan.Contains("static HashSet<(int x, int y)> SealWallsHook() => _set != null && _world == AIPlayerSpikeMod.WorldId ? _widen.SealWallsNow(UnixSec, id => _set.Find(Main)?.Dig(id)?.Open == true) : null;")
                      && Body(plan, "internal static void WidenEnded(BasePlanDig d)").Contains("_widen.SealEnded(d.Id, UnixSec);")
                      && steps.Contains("_done++; _walled.Add(_t); AIBasePlan.Widen.SealWalled(d.Id, _t);")
                      && steps.Contains("AIBaseTidyRun.Tell(AIBaseWiden.SealDoneText(AIBasePlan.Widen.SealWallCount(d.Id), d.Pulls.Count));") && !steps.Contains("둘레를 막았어({p.R.Count}칸")
                      && plan.Contains("AIBaseWiden.StopText(AIBaseWiden.DugOf(rec, sealedNow) + AIBaseWiden.DugOf(rec, ids), sealedNow, ids,"),
            "BASEWIDENFIX4 wired: the hook with the state (this world only), a job's end starts its 30 min, each wall the seal puts up recorded; the two words");
        Program.Check(Regex.Matches(steps, @"AIBaseWiden\.StepEnd\(d, (ws|AIBasePlan\.Widen), unix\);").Count == 3
                      && run.Contains("if (myJob) AIBaseWiden.TurnEnd(d, ws, Me, AIBasePlan.Unix);") && !run.Contains("else if (myJob) AIBaseWiden.Release(d, ws);")
                      && Regex.Matches(NoComments(Src("Core/AIBaseWiden.cs")), @"StepEnd\(d, s, unix\);").Count == 5,   /* 검수 중1: the seal step's pause and the todo emptied too */
            "BASEWIDENFIX4 12-4 wired: the seal's, the door's and the edge's end, the door / edge clock and the pause keep the worker before; a fight or danger in the dig too");
    }

    // 고침4 검수 (HEAD): 중1 the seal step's pause and the todo emptied by failures keep the worker before; 중2 the last wall of a raced seal
    // recorded at its end; 하1 a job closed by any way starts its 30 min; 하4 a user's walk closes none
    static void Fix4Review()
    {
        var ms = new List<WidenMember> { M("Claude", 11, 0), M("Grok", 30, 0) };
        var s = new WidenState(); var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhSeal; d.State = BasePlanDig.Doing; d.PhaseUnix = U;
        AIBaseWiden.Claim(d, s, "Claude", U);
        string ch = AIBaseWiden.Clock(d, s, U + AIBaseWiden.PauseSeconds + 1);
        string back = AIBaseWiden.Pick(d, s, ms, 0, U + AIBaseWiden.PauseSeconds + 5, 11, 0);
        Program.Check(ch == "paused" && d.Phase == AIBaseWiden.PhSeal && s.Worker(d.Id) == null && s.Prev(d.Id).member == "Claude" && back == "Claude",
            "BASEWIDENFIX4 검수 중1 (⑨′ d6, the seal step): a pause 2 min untouched keeps its worker as the worker before — the seal taken up again by ② at once (no 2 min wait)");
        var t = new WidenState(); var dt = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); dt.State = BasePlanDig.Doing;
        AIBaseWiden.Claim(dt, t, "Claude", U);
        string end = AIBaseWiden.Clock(dt, t, U + 5);
        string seal = AIBaseWiden.Pick(dt, t, ms, 0, U + 5 + AIBaseWiden.TurnGapSeconds, 11, 0);
        Program.Check(dt.Phase == AIBaseWiden.PhSeal && t.Prev(dt.Id).member == "Claude" && seal == "Claude",
            $"BASEWIDENFIX4 검수 중1 (Clock: the todo emptied by its failures): the dig ends into seal with its worker the worker before — ② takes the seal (clock '{end}')");

        // 중2: the worker's last wall told for one tile, the other placed while another look saw R = 0 (12-7: d1's third wall)
        var r = new WidenState(); var dr = Job(Rect(11, -1, 12, 1)); dr.Id = "d1"; dr.Phase = AIBaseWiden.PhSeal;
        var p1 = new SealPlan();
        p1.Walls.AddRange(new[] { (13, -1), (13, 0), (13, 1) });
        p1.R.AddRange(p1.Walls);
        p1.R.Add((13, 2)); p1.LeftOpen.Add(((13, 2), AIBaseWiden.KeepOpenWhy));
        AIBaseWiden.SealCounted(r, dr, p1);
        r.SealWalled("d1", (13, -1)); r.SealWalled("d1", (13, 0));   // two told by the skill
        var p2 = new SealPlan(); p2.R.Add((13, 1)); p2.Walls.Add((13, 1)); AIBaseWiden.SealCounted(r, dr, p2);   // the third in the last count before it was placed
        var p3 = new SealPlan(); AIBaseWiden.SealCounted(r, dr, p3);                      // another look: R = 0 → sealed
        Func<int, int, SealCell> cell = (x, y) => SealCell.Of(x == 13 ? 'B' : '.');
        int added = AIBaseWiden.SealDoneWalls(r, dr, cell);
        Program.Check(added == 1 && r.SealWallCount("d1") == 3 && r.SealWallsNow(U).Contains((13, 1)) && !r.SealTargets.ContainsKey("d1")
                      && AIBaseWiden.SealDoneText(r.SealWallCount("d1"), 0) == "[기지 설계] 넓힌 곳 둘레를 막았어(3칸)."
                      && AIBaseWiden.SealDoneWalls(new WidenState(), dr, (x, y) => SealCell.Of('.')) == 0,
            "BASEWIDENFIX4: the seal moved on before its worker told its last wall; the end records the third targeted wall and excludes the opening walled independently");

        // 하1: a job closed by a way that told no end (the base moved, a look, Apply)
        var o = new WidenState(); o.SealWalled("d3", (5, 5));
        var stillOpen = o.SealWallsNow(U, j => true);
        var marked = o.SealWallsNow(U + 10, j => false);
        var after = o.SealWallsNow(U + 10 + AIBaseWiden.SealWallKeepSeconds, j => false);
        Program.Check(stillOpen.Count == 1 && marked.Count == 1 && after.Count == 0 && o.SealWallCount("d3") == 0,
            "BASEWIDENFIX4 검수 하1: a job no longer open with no end told (the base moved) starts its 30 min when the walls are next read, then is forgotten");

        string tn = NoComments(Src("AITunnel.cs")), plan = BasePlanSources.World, steps = NoComments(Src("AIBaseWidenSteps.cs"));
        Program.Check(Body(tn, "public override bool Start(World server, Entity player, float now)").Contains("try { if (FillOn && DigFillRules.On) seal = WidenSealWalls?.Invoke(); }") && Src("AIBrain.BaseWalls.cs").Contains("bool move = BasePlanMap.MoveWalkCloseOn(WalkBandOn, sk != null && sk.UserCommand);")   /* on ⑪-2: a user's /ai dig fills nothing (the dig-fill's own rule), so no seal wall either */
                      && BasePlanSources.Widen.Contains("_widen.SealWallsNow(UnixSec, id => _set.Find(Main)?.Dig(id)?.Open == true)")
                      && plan.IndexOf("int ended = _brain.Moved(rec, Main, UnixSec);", StringComparison.Ordinal) is int mv && mv > 0
                      && plan.IndexOf("if (rec != null) foreach (var md in rec.Digs) if (!md.Open) _widen.SealEnded(md.Id, UnixSec);", StringComparison.Ordinal) > mv
                      && steps.IndexOf("int lastWalls = AIBaseWiden.SealDoneWalls(AIBasePlan.Widen, d, Live(server, player));", StringComparison.Ordinal) is int sw && sw > 0
                      && sw < steps.IndexOf("AIBaseTidyRun.Tell(AIBaseWiden.SealDoneText(", StringComparison.Ordinal),
            "BASEWIDENFIX4 검수 wired: a user's walk (/ai dig) fills nothing, so no seal wall is closed (하4, the dig-fill's user rule); the hook says which jobs are open, the move ends its jobs' walls (하1); the walls recorded at the seal's end before its notice (중2)");
    }

    // on ⑪-2 (사용자 결정 (가)): a seal wall is a dig-fill cell — the closed way first (round it when there is one), else the open way breaks it
    // and fills it once past (the walk state's own rules: DigFillWalk.CountOthers · Plan · Mined · NextFill)
    static void Fix4DigFill()
    {
        var s = new WidenState(); s.SealWalled("d7", (-64, 29)); s.SealWalled("d7", (-64, 30));
        var seal = s.SealWallsNow(U);
        Func<(int x, int y), object, bool> sealFill = (c, o) => seal.Contains(c);
        // d7: (-64,28) still open — the closed way goes round it
        var w = new DigFillWalk { FillOn = true }; int opened = 0;
        var ck = w.CountOthers(sealFill, null);
        string got = w.Plan(() => ck((-64, 30), null) ? "round" : "through", () => w.Asked, 6, () => { opened++; return "open"; }, p => p == "round" ? 8 : 4, p => p == "open", () => true, p => true, null);
        Program.Check(got == "round" && opened == 0 && !w.FillMode && w.Asked == 1 && !ck((-63, 30), null),
            "BASEWIDENFIX4 on ⑪-2: a seal wall closed first (its ask counted) — with a way round it the walk goes round, nothing opened (d7's (-64,28))");
        // shut in by the seal: no closed way — the open way breaks the seal wall and fills it once past
        var w2 = new DigFillWalk { FillOn = true }; int opened2 = 0;
        var ck2 = w2.CountOthers(sealFill, null);
        string got2 = w2.Plan(() => { ck2((-64, 29), null); ck2((-64, 30), null); return (string)null; }, () => w2.Asked, 4, () => { opened2++; return "open"; }, p => 6, p => true, () => true, p => true, null);
        var mined = w2.Mined(-64, 30, 9, 0, true, false, placed: true);
        bool nf = w2.NextFill(-66f, 30f, new List<(int x, int y)> { (-63, 30), (-64, 30), (-65, 30), (-66, 30) }, false, new List<(int, int)> { (9, 3) }, null, out var fc, out _);
        Program.Check(got2 == "open" && opened2 == 1 && w2.FillMode && w2.Asked == 2 && mined == DigFillRules.Mined.Fill && nf && fc.X == -64 && fc.Y == 30 && fc.Placed,
            "BASEWIDENFIX4 on ⑪-2: no way but through the seal — the open way taken (fill mode), the seal wall dug is filled once past (a placed cell)");
        var off = new DigFillWalk { FillOn = false };
        Program.Check(off.Mined(-64, 30, 9, 0, true, false, placed: true) == DigFillRules.Mined.None && !DigFillRules.WalkFillOn(true, false, false, false),
            "BASEWIDENFIX4 on ⑪-2: a walk that does not fill (a user's /ai dig: move false) — no seal wall read, nothing filled (the dig-fill's own rule)");
    }

    // on ⑪-2 검수 하1: a member shut in by seal walls only (a fenced / trapped walk) — the seal walls are TrappedCloser's others with someone else's:
    // open while shut in, and the out read plans with them closed, so it is not read out at once (no early 'out of the walls' line); once out, closed
    static void Fix4Fenced()
    {
        var seal = new HashSet<(int x, int y)> { (-64, 29), (-64, 30) };
        Func<(int x, int y), object, bool> sealFill = (c, o) => seal.Contains(c);
        // the walk's closed planning: the only way out is through (-64,30)
        Func<Func<(int x, int y), object, bool>, string> plan = close => close != null && close((-64, 30), null) ? null : "through";
        DigFillWalk Shut(Func<(int x, int y), object, bool> others, out Func<(int x, int y), object, bool> cw)
        {
            var w = new DigFillWalk { FillOn = true, Fenced = true, FillMode = true, Opened = true };
            cw = w.TrappedCloser<(int x, int y), object>(null, null, others);
            return w;
        }
        var now = Shut(sealFill, out var cw); var logs = new List<string>();
        string p1 = now.Plan(() => plan(cw), () => now.Asked, 4, () => "open", p => 6, p => true, () => true, p => true, l => logs.Add(l), () => false);
        bool openWhileShut = cw((-64, 30), null) == false;
        var old = Shut(null, out var cwOld); var logsOld = new List<string>();
        old.Plan(() => plan(cwOld), () => old.Asked, 4, () => "open", p => 6, p => true, () => true, p => true, l => logsOld.Add(l), () => false);
        Program.Check(!now.Escaped && !logs.Exists(l => l.Contains("out of the walls")) && openWhileShut && p1 != null
                      && old.Escaped && logsOld.Exists(l => l.Contains("out of the walls")),
            "BASEWIDENFIX4 on ⑪-2 검수 하1: shut in by seal walls only — the out read plans with the seal walls closed, so no early 'out' (before: read out at once); the walk still digs through while shut in");
        now.Escaped = true; int a0 = now.Asked;
        Program.Check(cw((-64, 30), null) && now.Asked == a0 + 1 && !cw((-63, 30), null),
            "BASEWIDENFIX4 on ⑪-2 검수 하1: once out, the seal walls are closed again (asked, counted) like someone else's walls");
        string tn = NoComments(Src("AITunnel.cs"));
        Program.Check(tn.Contains("private Func<int2, ObjectID, bool> OthersOrSeal => _sealFill == null ? _othersFill : _othersFill == null ? _sealFill : (p, o) => _othersFill(p, o) || _sealFill(p, o);")
                      && tn.Contains("CloseWall = _fw.TrappedCloser(baseClose, _preClose, OthersOrSeal);") && tn.Contains("if (_fw.Fenced && !_fw.Escaped) CloseWall = _fw.TrappedCloser(_bandClose, _preClose, OthersOrSeal);")
                      && !tn.Contains("TrappedCloser(baseClose, _preClose, _othersFill)") && !tn.Contains("TrappedCloser(_bandClose, _preClose, _othersFill)"),
            "BASEWIDENFIX4 on ⑪-2 검수 하1 wired: the trapped start and the fenced open way give TrappedCloser someone else's and the seal walls together");
    }
}
