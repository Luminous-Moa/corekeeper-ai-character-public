// BASEWIDEN: 기지 넓히기 W1 (plan 2026-11-17-기지넓히기 plan.md 2.1 · 2.2 · 2.4 · 2.7 · 2.9; Core/AIBaseWiden.cs, the 'digging' slots of
// Core/AIBasePlanSlots.cs, the start notice of AIBasePlanFlow.Done). Synthetic: BasePlanMapTests.Room (the base room x -10..10, y -8..8
// in dirt rock), a dig job east of it. The job's clock (2 min · 30 min edges, digging off), the worker pick (a waiting member first, the
// nearest after 2 min, who is left out), the worker's next tile, a tile's failures, dug, the end (done · tools · skipped), the prune,
// a worker's failed starts, the host stop, the words; a slot on a tile still to dig is waited on (no busy, no bad, the 3 min counted
// again while tiles are dug); the host line when a widen answer makes a job.
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;

public static partial class BaseWidenTests
{
    public static void Run() { Clock(); PickWorker(); NextTile(); Tiles(); EndStates(); Prune(); WorkerFails(); HostStop(); Words(); SlotDigging(); QueuedSlotProgress(); RedesignDigs(); SlotSignalDigs(); StartNotice(); NewJobs(); Wired(); SignalsFlow(); SignalsWired(); BreachScan(); WordsWired(); }

    const long U = 1_794_700_000;
    static IEnumerable<(int x, int y)> Rect(int x0, int y0, int x1, int y1) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) yield return (x, y); }
    static BasePlanDig Job(IEnumerable<(int x, int y)> tiles, string state = BasePlanDig.Planned)
    {
        var d = new BasePlanDig { Id = "d1", For = "craft", State = state, Unix = U };
        d.Todo.AddRange(AIBasePlanRules.ToRuns(tiles));
        return d;
    }
    static BaseDigFacts Facts() => new BaseDigFacts
    {
        WallData = ts => ts == "Dirt" ? (50, 0) : ts == "Stone" ? (100, 30) : ((int, int)?)null,
        Explosive = ts => false, BestDamage = 25, Ledger = new AIPlacedWalls(), MadeTileset = ts => false,
    };
    static WidenMember M(string name, float x, float y, bool waiting = false, int pick = 20) => new WidenMember { Name = name, InBase = true, X = x, Y = y, Waiting = waiting, Pick = pick };

    static void Clock()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1));
        Program.Check(AIBaseWiden.Clock(d, s, U + 100) == "" && d.State == BasePlanDig.Planned, "BASEWIDEN clock: a job nobody took stays planned");
        AIBaseWiden.Claim(d, s, "Claude", U + 100);
        AIBaseWiden.Release(d, s);
        string at159 = AIBaseWiden.Clock(d, s, U + 100 + 119), st159 = d.State;
        string at201 = AIBaseWiden.Clock(d, s, U + 100 + 121);
        Program.Check(st159 == BasePlanDig.Doing && at159 == "" && at201 == "paused" && d.State == BasePlanDig.Paused && d.Open,
            "BASEWIDEN clock (6A.6): claimed → doing; let go and nothing for 1:59 → still doing, 2:01 → paused (open)");
        var w = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(w, s, "Gemini", U); AIBaseWiden.Touch(w, s, U + 400);
        bool kept = AIBaseWiden.Clock(w, s, U + 500) == "" && w.State == BasePlanDig.Doing && s.Worker("d1") == "Gemini";
        var idle = Job(Rect(11, -1, 12, 1)); var si = new WidenState(); AIBaseWiden.Claim(idle, si, "Gemini", U);
        Program.Check(kept && AIBaseWiden.Clock(idle, si, U + 119) == "" && AIBaseWiden.Clock(idle, si, U + 121) == "paused" && si.Worker("d1") == null,
            "BASEWIDEN clock: a worker at it (touched) keeps the job doing past 2 min; a worker that claimed and went off — paused at 2:01 and let go");
        var n = Job(Rect(11, -1, 12, 1));
        string a = AIBaseWiden.Clock(n, s, U + 1799); string b = AIBaseWiden.Clock(n, s, U + 1801);
        Program.Check(a == "" && b == "stopped no_worker" && n.State == BasePlanDig.Stopped && n.StopWhy == BasePlanDig.NoWorker && !n.Tried,
            "BASEWIDEN clock (6A.6): no tile dug for 29:59 → open; 30:01 → stopped no_worker, no try of the widening");
        var g = Job(Rect(11, -1, 12, 1)); g.LastDugUnix = U + 1000;
        Program.Check(AIBaseWiden.Clock(g, s, U + 2799) == "" && AIBaseWiden.Clock(g, s, U + 2801) == "stopped no_worker", "BASEWIDEN clock: the 30 min count from the last dug tile");
        var off = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(off, s, "Claude", U); AIBaseWiden.Touch(off, s, U);
        string o1 = AIBaseWiden.Clock(off, s, U + 121, digOn: false); string o2 = AIBaseWiden.Clock(off, s, U + 7200, digOn: false);
        Program.Check(o1 == "paused" && o2 == "" && off.State == BasePlanDig.Paused && s.Worker("d1") == null,
            "BASEWIDEN clock (HEAD H5): baseplan-dig.off while digging — the worker let go, the job paused and left open (never stopped by the clock)");
        var r = Job(Rect(11, -1, 12, 1));
        Program.Check(AIBaseWiden.Clock(r, s, U + 9000, since: U + 8000) == "" && r.Open && AIBaseWiden.Clock(r, s, U + 9801, since: U + 8000) == "stopped no_worker",
            "BASEWIDEN clock (D5 이어 가기): the game off for hours — the 30 min counted from the session's first look, not from the job's age");
    }

    static void PickWorker()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1));
        var near = M("Gemini", 10, 0); var wait = M("Claude", -9, 0, waiting: true);
        var ms = new List<WidenMember> { near, wait };
        Program.Check(AIBaseWiden.Pick(d, s, ms, 0, U, 11.5f, 0) == "Claude", "BASEWIDEN pick (H1): the member waiting for the job's key first, even when another is nearer");
        AIBaseWiden.Claim(d, s, "Claude", U);
        Program.Check(AIBaseWiden.Pick(d, s, ms, 0, U + 1, 11.5f, 0) == "Claude" && AIBaseWiden.Pick(d, s, new List<WidenMember> { near, M("Claude", 0, 0) }, 0, U + 2, 11.5f, 0) == "Claude",
            "BASEWIDEN pick (H2): one worker a job — its worker kept while it is in the world");
        var gone = M("Claude", 0, 0); gone.InWorld = false;
        var s2 = new WidenState(); AIBaseWiden.Claim(d, s2, "Claude", U);
        string after = AIBaseWiden.Pick(d, s2, new List<WidenMember> { near, gone }, 0, U + 1, 11.5f, 0);
        Program.Check(after == null && s2.Worker("d1") == null, "BASEWIDEN pick: the worker left the world — let go; no waiting member: nobody yet (2 min)");
        // the waiting member cannot take it: a fight, danger, down, another skill, a wall limit, out of the base, a weak pickaxe, resting
        foreach (var (why, set) in new (string, Action<WidenMember>)[] { ("combat", m => m.Combat = true), ("danger", m => m.Danger = true), ("down", m => m.Down = true), ("busy", m => m.Busy = true), ("limit", m => m.Limit = true), ("out", m => m.InBase = false), ("pick", m => m.Pick = 30) })
        {
            var s3 = new WidenState(); var w3 = M("Claude", -9, 0, waiting: true); set(w3);
            var l3 = new List<WidenMember> { M("Gemini", 10, 0), w3 };
            string t0 = AIBaseWiden.Pick(d, s3, l3, 30, U, 11.5f, 0), t119 = AIBaseWiden.Pick(d, s3, l3, 30, U + 119, 11.5f, 0), t121 = AIBaseWiden.Pick(d, s3, new List<WidenMember> { M("Gemini", 10, 0, pick: 40), w3 }, 30, U + 121, 11.5f, 0);
            Program.Check(t0 == null && t119 == null && t121 == "Gemini", $"BASEWIDEN pick (H1, {why}): the waiting member cannot take it — nobody for 1:59, then at 2:01 the nearest member in the base that can");
        }
        var s4 = new WidenState();
        var weak = new List<WidenMember> { M("Gemini", 11, 0, pick: 20), M("Grok", 0, 0, pick: 40) };
        AIBaseWiden.Pick(d, s4, weak, 30, U, 11.5f, 0);
        Program.Check(AIBaseWiden.Pick(d, s4, weak, 30, U + 121, 11.5f, 0) == "Grok", "BASEWIDEN pick (2.1 거르기): the nearest member whose pickaxe breaks a tile of the job (a weaker nearer one passed over)");
        var s5 = new WidenState(); for (int i = 0; i < 4; i++) AIBaseWiden.WorkerFailed(s5, "Claude", "no stand", U);
        Program.Check(AIBaseWiden.Pick(d, s5, new List<WidenMember> { M("Claude", 0, 0, waiting: true) }, 0, U + 10, 11.5f, 0) == null, "BASEWIDEN pick: a resting member is not picked");
    }

    static void NextTile()
    {
        var input = BasePlanMapTests.Room(); var c = AIBaseDigRules.Context(input, Facts());
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1));
        Func<int, int, int?> red = (x, y) => y == -1 ? 30 : 0;   // the row y -1 is stone (reduction 30)
        var a = AIBaseWiden.NextFor(c, d, s, "Claude", 10, -1, 20, red, U, 0f);
        var b = AIBaseWiden.NextFor(c, d, s, "Claude", 10, -1, 40, red, U, 0f);
        Program.Check(a == (11, 0) && b == (11, -1), $"BASEWIDEN next (2.3): a tile this worker's pickaxe cannot break is not given to it ({a}, {b})");
        s.Claims.Claim((11, 0), "Gemini", 0f);
        var c1 = AIBaseWiden.NextFor(c, d, s, "Claude", 10, 0, 20, red, U, 1f);
        AIBaseWiden.TileFailed(d, s, (11, 1), "6초 무진척", U);
        var c2 = AIBaseWiden.NextFor(c, d, s, "Claude", 10, 0, 20, red, U + 1, 1f);
        var c3 = AIBaseWiden.NextFor(c, d, s, "Claude", 10, 0, 20, red, U + 181, 1f);
        Program.Check(c1 == (11, 1) && c2 == null && c3 == (11, 1), $"BASEWIDEN next: another's claimed tile passed over; a failed tile left out 3 min ({c1}, {c2}, {c3})");
    }

    static void Tiles()
    {
        var s = new WidenState(); var d = Job(Rect(11, -1, 12, 1));
        bool ok = AIBaseWiden.Dug(d, s, (11, 0), "Claude", U + 50) & AIBaseWiden.Dug(d, s, (12, 0), "Claude", U + 60) & AIBaseWiden.Dug(d, s, (11, 1), "Gemini", U + 70);
        bool again = AIBaseWiden.Dug(d, s, (11, 0), "Claude", U + 80);
        var p = AIBaseWiden.Progress(d);
        Program.Check(ok && !again && d.State == BasePlanDig.Doing && d.LastDugUnix == U + 70 && d.ByMember["Claude"] == 2 && d.ByMember["Gemini"] == 1
                      && d.Dug.SequenceEqual(new[] { (0, 11, 12), (1, 11, 11) }) && AIBaseWiden.Tiles(d.Todo).Count() == 3 && p == (3, 6),
            "BASEWIDEN dug (2.2 5): a tile gone → out of todo into dug (rows joined), the member's count, the last dug time, doing; the same tile twice counts once");
        var t1 = AIBaseWiden.TileFailed(d, s, (12, 1), "6초 무진척", U);
        var t2 = AIBaseWiden.TileFailed(d, s, (12, 1), "6초 무진척", U + 200);
        Program.Check(t1 == AIBaseWiden.TileOut.Out && t2 == AIBaseWiden.TileOut.Skip && d.Skip.Exists(k => k.X == 12 && k.Y == 1 && k.Why == "6초 무진척 (두 번)") && !AIBaseWiden.Tiles(d.Todo).Contains((12, 1)),
            "BASEWIDEN tile fails (2.9): the first 6 s no progress → out 3 min, the second → skipped with its reason");
        AIBaseWiden.Skip(d, (11, -1), "캐면 뚫림: 기지 밖 열린 칸 옆(뚫림)");
        Program.Check(d.Skip.Count == 2 && AIBaseWiden.Tiles(d.Todo).Count() == 1, "BASEWIDEN skip (2.9 Recheck): a Recheck failure skips the tile at once");
    }

    static void EndStates()
    {
        var s = new WidenState();
        var d = Job(new[] { (11, 0) }); AIBaseWiden.Dug(d, s, (11, 0), "Claude", U);
        Program.Check(AIBaseWiden.Clock(d, s, U + 1) == "done" && d.State == BasePlanDig.Done && d.Tried, "BASEWIDEN end: todo empty with a tile dug → done (a try of the widening when the signal still stands)");
        var t = Job(new[] { (11, 0), (12, 0) }); AIBaseWiden.Skip(t, (11, 0), "도구 부족: 멤버 최고 피해 20 ≤ 감소 30"); AIBaseWiden.Skip(t, (12, 0), "도구 부족: 멤버 최고 피해 20 ≤ 감소 30");
        Program.Check(AIBaseWiden.Finish(t) == "stopped tools" && t.StopWhy == BasePlanDig.Tools && t.Tried, "BASEWIDEN end (2.9): every tile skipped for the pickaxe → stopped tools (a try)");
        var k = Job(new[] { (11, 0), (12, 0) }); AIBaseWiden.Skip(k, (11, 0), "도구 부족: x"); AIBaseWiden.Skip(k, (12, 0), "레일 옆");
        Program.Check(AIBaseWiden.Finish(k) == "stopped skipped" && k.StopWhy == BasePlanDig.AllSkipped && k.Tried && AIBaseWiden.Finish(Job(new[] { (1, 1) })) == "",
            "BASEWIDEN end (2.9): every tile skipped (not all for the pickaxe) → stopped skipped (a try); todo left → nothing");
    }

    static void Prune()
    {
        var input = BasePlanMapTests.Room(); var c = AIBaseDigRules.Context(input, Facts());
        var d = Job(Rect(11, -1, 13, 1));
        var said = AIBaseWiden.Prune(c, d, 25, (x, y) => x == 11 && y == 0 ? 30 : 0);
        var left = AIBaseWiden.Tiles(d.Todo).ToList();
        Program.Check(said.Count == 1 && d.Skip.Exists(k => k.X == 11 && k.Y == 0 && k.Why.StartsWith("도구 부족")) && left.Count == 8,
            "BASEWIDEN prune (2.3): a tile no member's pickaxe breaks is skipped (도구 부족); the others stay");
        var e = Job(new[] { (11, 0), (12, 0), (13, 0) });
        AIBaseWiden.Prune(c, e, 25, (x, y) => x == 11 ? 30 : 0);
        Program.Check(e.Todo.Count == 0 && e.Skip.Count(k => k.Why == "기지 안 열린 칸에서 이어 닿지 않음") == 2 && AIBaseWiden.Finish(e) == "stopped skipped",
            "BASEWIDEN prune: tiles behind a skipped one are no longer reached from the base — skipped too, the job ends");
    }

    static void WorkerFails()
    {
        var s = new WidenState();
        var o1 = AIBaseWiden.WorkerFailed(s, "Claude", "no stand", U); bool r1 = s.Resting("Claude", U + 59), f1 = s.Resting("Claude", U + 60);
        var o2 = AIBaseWiden.WorkerFailed(s, "Claude", "no stand", U + 60); bool r2 = s.Resting("Claude", U + 239), f2 = s.Resting("Claude", U + 240);
        var o3 = AIBaseWiden.WorkerFailed(s, "Claude", "no stand", U + 240); bool r3 = s.Resting("Claude", U + 839), f3 = s.Resting("Claude", U + 840);
        var o4 = AIBaseWiden.WorkerFailed(s, "Claude", "no stand", U + 840); bool r4 = s.Resting("Claude", U + 840 + 1799), f4 = s.Resting("Claude", U + 840 + 1800);
        Program.Check(o1 == AIBaseWiden.WorkerOut.Again && o2 == AIBaseWiden.WorkerOut.Again && o3 == AIBaseWiden.WorkerOut.Again && o4 == AIBaseWiden.WorkerOut.Rest
                      && r1 && !f1 && r2 && !f2 && r3 && !f3 && r4 && !f4,
            "BASEWIDEN worker fails (2.9): the same reason three times — tried again after 1 · 3 · 10 min, the fourth: it rests 30 min");
        var t = new WidenState(); AIBaseWiden.WorkerFailed(t, "Claude", "no stand", U); AIBaseWiden.WorkerFailed(t, "Claude", "walk", U + 60); var x = AIBaseWiden.WorkerFailed(t, "Claude", "walk", U + 120);
        AIBaseWiden.WorkerOk(t, "Claude");
        Program.Check(x == AIBaseWiden.WorkerOut.Again && !t.Resting("Claude", U + 121), "BASEWIDEN worker fails: another reason counts from one; a tile dug forgets them");
    }

    static void HostStop()
    {
        var s = new WidenState(); var r = new BasePlanRecord();
        var a = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Claim(a, s, "Claude", U); AIBaseWiden.Dug(a, s, (11, 0), "Claude", U + 1);
        var done = Job(new[] { (20, 0) }); done.Id = "d0"; done.State = BasePlanDig.Done; done.Dug.Add((0, 20, 20)); done.Todo.Clear();
        r.Digs.Add(done); r.Digs.Add(a);
        var ids = AIBaseWiden.HostStop(r, s);
        Program.Check(ids.SequenceEqual(new[] { "d1" }) && a.State == BasePlanDig.Stopped && a.StopWhy == BasePlanDig.ByHost && !a.Tried && s.Worker("d1") == null && done.State == BasePlanDig.Done
                      && AIBaseWiden.DugAll(r) == 2 && a.Dug.Count == 1 && AIBaseWiden.Job(r) == null,
            "BASEWIDEN host stop (2.8): every open job stopped host (no try), its worker let go; the dug tiles stay; no open job after");
    }

    static void Words()
    {
        Program.Check(AIBaseWiden.Dir(0, 0, Rect(11, -1, 13, 1)) == "동" && AIBaseWiden.Dir(0, 0, Rect(5, 5, 7, 7)) == "북동" && AIBaseWiden.Dir(0, 0, new[] { (-3, -9) }) == "남" && AIBaseWiden.Dir(0, 0, new[] { (-6, 6) }) == "북서" && AIBaseWiden.Dir(3, 3, new[] { (3, 3) }) == "가운데",
            "BASEWIDEN words: the direction of the tiles' middle from the base point (+y north)");
        Program.Check(AIBaseWiden.StartText("slot:station2x2", "북동", 32) == "[기지 설계] 시설 2x2 자리를 내려고 북동쪽 벽 32칸을 캐낼게. 멈추려면 /ai base 캐기 멈춤"
                      && AIBaseWiden.StartText("farm", "동", 9) == "[기지 설계] 밭을 넓히려고 동쪽 벽 9칸을 캐낼게. 멈추려면 /ai base 캐기 멈춤"
                      && AIBaseWiden.StartText("", "서", 4) == "[기지 설계] 기지를 넓히려고 서쪽 벽 4칸을 캐낼게. 멈추려면 /ai base 캐기 멈춤",
            "BASEWIDEN words (2.7): the start line — what for, the direction, the tiles, the stop command (fixed)");
        var d = Job(Rect(11, -1, 12, 1)); AIBaseWiden.Dug(d, new WidenState(), (11, 0), "Claude", U);
        Program.Check(AIBaseWiden.Line(d) == "기지 넓히기 캐는 중 1/6칸", "BASEWIDEN words (W4): the worker's progress line");
    }

    static void SlotDigging()
    {
        var slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { Id = "s1", Item = "station", X = 11, Y = 0, W = 2, H = 2 },
            new BasePlanSlot { Id = "s2", Item = "station", X = 3, Y = 3, W = 2, H = 2 },
        };
        var dig = new HashSet<(int x, int y)>(Rect(11, -1, 12, 1));
        var h = new PlanSlotHolds();
        var before = AIBasePlanSlots.Ordered(slots, "Workbench", 2, 2, "Claude", 0, h).Select(s => s.Id).ToList();
        var during = AIBasePlanSlots.Ordered(slots, "Workbench", 2, 2, "Claude", 0, h, dig: dig).Select(s => s.Id).ToList();
        slots[1].State = BasePlanSlot.Placed;
        var only = AIBasePlanSlots.Pick(slots, "Workbench", 2, 2, "Claude", 0, h, dig: dig);
        Program.Check(before.SequenceEqual(new[] { "s1", "s2" }) && during.SequenceEqual(new[] { "s2" }) && only == null && AIBasePlanSlots.Digging(slots[0], dig) && !AIBasePlanSlots.Digging(slots[0], null),
            "BASEWIDEN slots (2.4 캐기 전 자리): a slot whose footprint lies on a tile still to dig is not picked while the job is open (no dig set: as before)");
        var ask = new PlanPlaceAsk { On = true, BaseItem = true, InMainBase = true, HasPlan = true, Item = "Workbench", W = 2, H = 2, Digging = true, DigDug = 3, DigAll = 9, WaitedMs = 179_000 };
        var a1 = AIBasePlanSlots.Decide(ask); ask.WaitedMs = 180_000; var a2 = AIBasePlanSlots.Decide(ask);
        Program.Check(a1.Act == PlanPlaceAct.Wait && a1.Why == "Workbench 계획 자리 — 기지 넓히기 굴착·봉쇄 대기 3/9칸(진척 후 179/180초)" && a1.Key == "slot:station2x2"
                      && a2.Act == PlanPlaceAct.Defer && a2.Why.Contains("기지 넓히기 굴착·봉쇄가 3분 동안 진척 없음(3/9칸)"),
            "BASEWIDEN slots (2.4): the dig wait — 'caught digging n/m' words; 3 min with no tile dug → deferred (3판: Stop is Defer)");
        long w0 = h.DigWaited("Claude", "Workbench", 3, 1000), w1 = h.DigWaited("Claude", "Workbench", 3, 171_000), w2 = h.DigWaited("Claude", "Workbench", 4, 175_000), w3 = h.DigWaited("Claude", "Workbench", 4, 300_000);
        Program.Check(w0 == 0 && w1 == 170_000 && w2 == 0 && w3 == 125_000, "BASEWIDEN slots (2.4 '한도'): the dig wait counted again each time a tile is dug (no limit while it digs on)");
        var bs = new List<BasePlanSlot> { new BasePlanSlot { Id = "s1", Item = "station", X = 11, Y = 0, W = 2, H = 2 } };
        var hb = new PlanSlotHolds();
        int counted = 0;
        for (int i = 0; i < 3; i++) { hb.NoWay("s1", "Claude", i * 10, slotSide: true); counted += hb.CountBusy(bs, "Workbench", 2, 2, "Claude", i * 10 + 1, i * 10, dig: dig).Count; }
        Program.Check(counted == 0 && bs[0].State == BasePlanSlot.Free && AIBasePlanSlots.BusyOn(bs, "Workbench", 2, 2, "Claude", 1, hb).Count == 1,
            "BASEWIDEN slots (2.4): a slot still to dig is never counted busy and never goes bad (without the dig set it would be)");
    }

    static void QueuedSlotProgress()
    {
        var rec = new BasePlanRecord();
        var first = Job(Rect(0, 0, 22, 0), BasePlanDig.Doing);
        var second = Job(Rect(30, 0, 37, 0)); second.Id = "d2";
        var later = Job(Rect(50, 0, 54, 0)); later.Id = "d3"; later.For = "farm";
        rec.Digs.AddRange(new[] { first, second, later });
        var slots = new[] { new BasePlanSlot { Id = "s1", X = 30, Item = "station" } };
        var state = new WidenState();
        var holds = new PlanSlotHolds();
        bool showsSecond = true;
        long Waited(long now)
        {
            var p = AIBaseWiden.SlotDigProgress(rec, state, slots);
            showsSecond &= p.dug == 0 && p.all == 8;
            return holds.DigWaited("Claude", "Furnace", p.progress, now);
        }
        long start = Waited(1000);
        foreach (var tile in Rect(0, 0, 22, 0)) AIBaseWiden.Dug(first, state, tile, "Gemini", U);
        long dug = Waited(175_000);
        first.Phase = AIBaseWiden.PhSeal;
        foreach (var tile in Rect(0, 1, 16, 1)) state.SealWalled(first.Id, tile);
        long walled = Waited(340_000);
        state.SealWalled(first.Id, (1, 1)); // already counted
        first.State = BasePlanDig.Done;
        state.SealEnded(first.Id, U);
        AIBaseWiden.Dug(later, state, (50, 0), "Grok", U);
        long stalled = Waited(520_000);
        var ans = AIBasePlanSlots.Decide(new PlanPlaceAsk { On = true, BaseItem = true, InMainBase = true, HasPlan = true,
            Item = "Furnace", Digging = true, DigAll = 8, WaitedMs = stalled });
        Program.Check(showsSecond && start == 0 && dug == 0 && walled == 0 && stalled == 180_000 && ans.Act == PlanPlaceAct.Defer,
            "BASEWIDEN queue: physical predecessor progress extends the slot wait; repeated observations and later jobs do not extend it");
        state.SealWallsNow(U + AIBaseWiden.SealWallKeepSeconds + 1);
        AIBaseWiden.Dug(second, state, (31, 0), "Claude", U);
        var resumed = AIBaseWiden.SlotDigProgress(rec, state, slots);
        Program.Check(state.SealWallCount(first.Id) == 0 && resumed == (1, 8, 41) && holds.DigWaited("Claude", "Furnace", resumed.progress, 525_000) == 0,
            "BASEWIDEN queue: expired pathfinding data does not hide new digging progress");

        var access = new BasePlanRecord();
        var opening = Job(Rect(10, 0, 12, 0));
        access.Digs.Add(opening);
        var slot = new BasePlanSlot { X = 12, Item = "station" };
        AIBaseWiden.Dug(opening, state, (12, 0), "Claude", U);
        var stands = new[] { slot };
        var footprintClear = AIBaseWiden.SlotDigProgress(access, state, stands);
        var accessWait = AIBaseWiden.SlotDigProgress(access, state, stands, stands);
        opening.For = "farm";
        var farm = AIBaseWiden.SlotDigProgress(access, state, stands, stands);
        opening.For = "craft";
        opening.Todo.Clear();
        var finished = AIBaseWiden.SlotDigProgress(access, state, stands, stands);
        Program.Check(footprintClear == (0, 0, 0) && accessWait.dug == 1 && accessWait.all == 3 && farm == (0, 0, 0) && finished == (0, 0, 0),
            "BASEWIDEN queue: a cleared slot waits on remaining access work in its excavation only when a stand cannot be reached");
    }

    static void RedesignDigs()
    {
        var prev = new BasePlanRecord { BaseX = 0, BaseY = 0 };
        var oldCraft = new BasePlanZone { Id = "craft", Kind = "craft" }; oldCraft.Rects.Add((1, 0, 5, 0));
        prev.Zones.Add(oldCraft);
        var sealing = Job(Rect(10, 0, 10, 0), BasePlanDig.Doing); sealing.Dug.Add((0, 6, 6)); sealing.Phase = AIBaseWiden.PhSeal;
        var pending = Job(Rect(1, 0, 3, 0)); pending.Id = "d2";
        var obsolete = Job(Rect(4, 0, 5, 0)); obsolete.Id = "d3";
        prev.Digs.AddRange(new[] { sealing, pending, obsolete });
        var verdict = new BasePlanVerdict();
        var newCraft = new BasePlanZone { Id = "craft", Kind = "craft" }; newCraft.Rects.Add((3, 0, 3, 0));
        verdict.Zones.Add(newCraft);
        verdict.Digs.Add(("craft", new List<(int x, int y)> { (3, 0), (6, 0), (7, 0) }));
        var next = AIBasePlanFlow.Apply(prev, new JudgeJob { Kind = AIBasePlanFlow.BasePlan, BaseId = "base" }, verdict, null, U, "", out string id);
        Program.Check(sealing.Open && sealing.Phase == AIBaseWiden.PhSeal && pending.Open && AIBaseWiden.Tiles(pending.Todo).SequenceEqual(new[] { (3, 0) }) &&
                      obsolete.State == BasePlanDig.Stopped && obsolete.StopWhy == BasePlanDig.Redesigned && !obsolete.Tried &&
                      id == "d4" && AIBaseWiden.Tiles(next.Dig(id).Todo).SequenceEqual(new[] { (6, 0), (7, 0) }),
            "BASEWIDEN queue: keep active jobs and wanted queued tiles, retire obsolete work, and retain newly requested walls even on an earlier job's dug tiles");
    }

    static void SlotSignalDigs()
    {
        var w = new BasePlanFlowTests.W("llm");
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        var farm = Job(Rect(11, 0, 13, 0)); farm.For = "farm";
        rec.Digs.Add(farm);
        const string key = "slot:chest1x1";
        rec.Signals.Add(new BasePlanSignal { Key = key, Wait = farm.Id, Judged = true });
        var called = w.B.Signals(rec, w.Look, new[] { SignalNow.Slot("WoodenChest", 1, 1, true) }, w.Now, w.Unix);
        Program.Check(called.SequenceEqual(new[] { key }) && rec.Signal(key).Wait == "" && rec.Signal(key).Tries == 0,
            "BASEWIDEN queue: an unrelated farm job in an old signal wait cannot defer a chest P3 or count as a failed attempt");

        var w2 = new BasePlanFlowTests.W("llm");
        var supplied = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        var store = Job(Rect(11, 0, 13, 0)); store.For = "store";
        supplied.Digs.Add(store);
        supplied.Slots.Add(new BasePlanSlot { Id = "c1", Item = "chest", X = 11, Y = 0 });
        w2.B.Judged(supplied, key, new BasePlanVerdict { SignalSolved = true }, "");
        var duplicate = w2.B.Signals(supplied, w2.Look, new[] { SignalNow.Slot("WoodenChest", 1, 1, true) }, w2.Now, w2.Unix);
        Program.Check(supplied.Signal(key).Wait == store.Id && duplicate.Count == 0,
            "BASEWIDEN queue: a judged slot that uses a compatible existing dig waits on that job without a duplicate P3");
    }

    static void StartNotice()
    {
        var w = new BasePlanFlowTests.W("llm");
        w.B.Look(null, w.Look, w.Now); w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer()), w.Look, w.Unix);
        int before = w.B.Notices.Count;
        w.Pass(60_000);
        w.B.Signals(w.Rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, true) }, w.Now, w.Unix);
        var r = w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer(digs: "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]")), w.Look, w.Unix);
        var job = r?.Digs.LastOrDefault();
        var n = w.B.Notices.Skip(before).ToList();
        Program.Check(job != null && n.Count == 1 && n[0].Key == "dig:" + job.Id && n[0].Text == $"[기지 설계] 시설 1x1 자리를 내려고 동쪽 벽 {AIBaseWiden.Progress(job).all}칸을 캐낼게. 멈추려면 /ai base 캐기 멈춤",
            "BASEWIDEN notice (2.7): a widen answer with dig tiles — one host line (what for, the direction, the tiles, the stop command), no consent waited for");
        var x = new BasePlanFlowTests.W("llm");
        x.B.Look(null, x.Look, x.Now); x.B.Done(x.Set, BasePlanFlowTests.Judge(x, BasePlanFlowTests.Answer()), x.Look, x.Unix);
        Program.Check(!x.B.Notices.Exists(k => k.Key.StartsWith("dig:")), "BASEWIDEN notice: an answer with no dig tile says nothing of digging");
    }

    // W3 (B13, 4.3) on a fake clock: the S-slot P3 at once; its job worked by the clock — paused: no call, no try; stopped no_worker: no
    // try (a new P3, the key still stands); done with the key still standing: tries 1; tries 2: stuck and one notice
    static void SignalsFlow()
    {
        const string east = "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]";
        var w = new BasePlanFlowTests.W("llm"); w.B.SlotP3 = true;
        w.B.Look(null, w.Look, w.Now); w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer()), w.Look, w.Unix);
        w.Pass(60_000);
        var slot = new[] { SignalNow.Slot("Workbench", 1, 1, true) };
        var c1 = w.B.Signals(w.Rec, w.Look, slot, w.Now, w.Unix);
        var job = w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer(digs: east)), w.Look, w.Unix)?.Digs.LastOrDefault();
        BasePlanSignal Sig() => w.Rec.Signal("slot:station1x1");
        var ws = new WidenState(); long u = w.Unix;
        AIBaseWiden.Claim(job, ws, "Claude", u);
        string p = AIBaseWiden.Clock(job, ws, u + 121);
        w.Pass(60_000); var c2 = w.B.Signals(w.Rec, w.Look, slot, w.Now, u + 130);
        Program.Check(c1.SequenceEqual(new[] { "slot:station1x1" }) && job != null && Sig().Wait == job.Id && p == "paused" && c2.Count == 0 && Sig().Tries == 0,
            "BASEWIDEN signals (B13): an S-slot P3 at once (no 20 min gap); its job claimed and left — paused: no call, no try");
        string st = AIBaseWiden.Clock(job, ws, u + 1801);
        w.Pass(60_000); var c3 = w.B.Signals(w.Rec, w.Look, slot, w.Now, u + 1810);
        Program.Check(st == "stopped no_worker" && Sig().Tries == 0 && !Sig().Stuck && c3.SequenceEqual(new[] { "slot:station1x1" }),
            "BASEWIDEN signals (B13, N3): no tile dug for 30 min — stopped no_worker, no try; the key still stands: a new P3");
        var job2 = w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer(digs: east)), w.Look, u + 1900)?.Digs.LastOrDefault();
        foreach (var t in AIBaseWiden.Tiles(job2.Todo).ToList()) AIBaseWiden.Dug(job2, ws, t, "Claude", u + 2000);
        string fin = AIBaseWiden.Clock(job2, ws, u + 2001);
        w.Pass(60_000); var c4 = w.B.Signals(w.Rec, w.Look, slot, w.Now, u + 2010);
        Program.Check(job2 != null && job2.Id != job.Id && fin == "done" && Sig().Tries == 1 && !Sig().Stuck && c4.SequenceEqual(new[] { "slot:station1x1" }),
            "BASEWIDEN signals (4.3): the job dug to the end — done; the key still stands → tries 1 and P3 again");
        w.Pass(60 * 60_000);   // 3판 2.1: base_plan sends 4 an hour — the next widening an hour on
        int before = w.B.Notices.Count(n => n.Key == "slot:station1x1");
        var job3 = w.B.Done(w.Set, BasePlanFlowTests.Judge(w, BasePlanFlowTests.Answer(digs: east)), w.Look, u + 2100)?.Digs.LastOrDefault();
        foreach (var t in AIBaseWiden.Tiles(job3.Todo).ToList()) AIBaseWiden.Skip(job3, t, "도구 부족: 멤버 최고 피해 20 ≤ 감소 30");
        string fin3 = AIBaseWiden.Clock(job3, ws, u + 2200);
        w.Pass(60_000); var c5 = w.B.Signals(w.Rec, w.Look, slot, w.Now, u + 2210);
        w.Pass(60_000); var c6 = w.B.Signals(w.Rec, w.Look, slot, w.Now, u + 2270);
        Program.Check(fin3 == "stopped tools" && Sig().Tries == 2 && Sig().Stuck && c5.Count == 0 && c6.Count == 0 && w.B.Notices.Count(n => n.Key == "slot:station1x1") == before + 1,
            "BASEWIDEN signals (4.3): every tile skipped for the pickaxe — stopped tools (a try): tries 2 → stuck, one notice, no more P3");
    }

    // W3 (B13): the game's count — SlotP3 on where it is wired, every 60 s and an S-slot at once, a slot being dug changes nothing, S-farm with a waiting farm worker
    static void SignalsWired()
    {
        string plan = BasePlanSources.Placement, place = NoComments(Src("AIBasePlanPlace.cs"));
        string frame = Body(BasePlanSources.World, "public static void Frame(World server, JudgeFlow flow)"), note = Body(plan, "public static void NoteSlot(string key, bool stands, bool digging = false)");
        string sl = Body(plan, "static void SignalLook(World server, BasePlanRecord rec, BasePlanLook l, string only)"), fs = Body(plan, "static SignalNow FarmSignal(World server, BasePlanRecord rec)");
        int look = frame.IndexOf("_brain.Look(rec, l, NowMs);", StringComparison.Ordinal), cnt = frame.IndexOf("if (now >= _signalAt) { _signalAt = now + SignalSec; SignalLook(server, rec, l, null); }", StringComparison.Ordinal);
        Program.Check(Regex.Matches(BasePlanSources.AllCode, @"SlotP3\s*=").Count == 1
                      && look > 0 && cnt > look && plan.Contains("const float SignalSec = 60f;")
                      && note.Contains("if (!On || _brain == null || _set == null || digging) return;") && note.Contains("if (stands && (!had || !was)) SignalLook(null, rec, l, key);")
                      && sl.Contains("var called = _brain.Signals(rec, l, now, NowMs, UnixSec);") && Regex.Matches(BasePlanSources.AllCode, @"_brain\.Signals\(").Count == 1
                      && fs.Contains("if (who == null || !waiting) return null;") && fs.Contains("return SignalNow.Farm(rec.Farm.Total, facts.FarmRoom, true);")
                      && place.Contains("AIBasePlan.NoteSlot(key, ask.Slot == null && !ask.SlotsBusy && !ask.Digging, ask.Digging);"),
            "BASEWIDEN signals wired (B13): SlotP3 on in Enter (the one place); the count every 60 s after the look, an S-slot that newly stands at once (NoteSlot), a slot being dug changes nothing; S-farm only with a waiting farm worker and the room known; dropped with the world");
    }

    // W4 (3.2): the edge plan's breach scan — a room x 0..4, y 0..4, its edge the ring; the widening dug (-1,2), a hole at (-1,3) beside it
    static void BreachScan()
    {
        var ins = new List<(int x, int y)>(); for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) ins.Add((x, y));
        var shape = AIBaseGuard.Shape(ins, new List<(int x, int y)>());
        Func<(int x, int y), EdgeNow> now = t => t == (-1, 2) || t == (-1, 3) ? EdgeNow.Open : EdgeNow.Closed;
        BreachScan Scan() => AIBaseGuard.Breaches(shape, new List<(int, int)>(), new List<(int, int)>(), now);
        var dug = new HashSet<(int x, int y)> { (-1, 2) };
        var a = Scan(); int n0 = a.list.Count;
        int outN = AIBaseWiden.DugOut(a, t => dug.Contains(t));
        var b = Scan(); int none = AIBaseWiden.DugOut(b, t => false) + AIBaseWiden.DugOut(b, null);
        Program.Check(n0 == 2 && outN == 1 && a.list.Count == 1 && a.list[0].tile == (-1, 3) && none == 0 && b.list.Count == 2
                      && AIBaseGuard.BreachTrigger(new AIBaseGuard.BreachWatch(), 1, a.list) is string tr && tr.Contains("(-1,3)") && !tr.Contains("(-1,2)"),
            "BASEWIDEN breach (W4, 3.2): a tile the widening dug is no breach (no '둘레 뚫림' trigger for it); the edge tile opened beside it still is; nothing exempt → the scan as it was");
    }

    // W4: the words — the breach scan's line in the game, the worker's report line, the farm line, show
    static void WordsWired()
    {
        string guard = NoComments(Src("AIEdge.Guard.cs")), run = NoComments(Src("AIBaseWidenRun.cs")), plan = BasePlanSources.Farm;
        string bn = Body(guard, "public static BreachScan BreachesNow(World server, Entity player, out BaseShape shape)");
        int scan = bn.IndexOf("var scan = AIBaseGuard.Breaches(shape, walls, ds, Now, s.edgeSeen);", StringComparison.Ordinal), outAt = bn.IndexOf("int dugOut = AIBaseWiden.DugOut(scan, t => AIBaseArea.FillExempt(new int2(t.x, t.y)));", StringComparison.Ordinal), logAt = bn.IndexOf("string log = ", StringComparison.Ordinal);
        Program.Check(scan > 0 && outAt > scan && logAt > outAt && bn.Contains("{(dugOut > 0 ? $\", dig tiles left out {dugOut}\" : \"\")}") && Regex.Matches(guard, @"AIBaseWiden\.").Count == 1,
            "BASEWIDEN breach wired (W4): BreachesNow takes S4's FillExempt tiles out of the scan before its log, the trigger (NewBreach) and the repair read it; the log line as before when none is left out");
        Program.Check(Body(run, "public override string Progress(World server, Entity player)").Contains("$\"{AIBaseWiden.Line(d)}, 지금 ({_t.x},{_t.y})")
                      && Body(plan, "public static string FarmWidenLine(Unity.Mathematics.int2 me)").Contains("AIBaseWiden.Line(wj)") && !BasePlanSources.AllCode.Contains("캐기 동작은 아직 없음")
                      && Body(BasePlanSources.Widen, "static string WidenShow(BasePlanRecord rec)").Contains("$\"({j.Id} {j.State} {AIBaseWiden.Line(j)}") && Body(BasePlanSources.Commands, "static string Summary(BasePlanRecord rec, BasePlanLook l)").Contains("캐기 일감 {rec.Digs.Count}{WidenShow(rec)}"),
            "BASEWIDEN words (W4): the worker's report (its skill's progress) says '기지 넓히기 캐는 중 n/m칸, 지금 (x,y) …'; the farm line says the job's progress (not 'no digging yet'); show and the host's summary carry the open job");
    }

    // W2: the test command's job (H8) and the host stop's rest (2.8)
    static void NewJobs()
    {
        var r = new BasePlanRecord { Gen = 3 };
        r.Digs.Add(new BasePlanDig { Id = "d2" }); r.Digs.Add(new BasePlanDig { Id = "x9" }); r.Digs.Add(new BasePlanDig { Id = "d10", State = BasePlanDig.Done });
        var d = AIBaseWiden.NewJob(r, "test", U);
        AIBaseWiden.SetTodo(d, new[] { (12, 0), (11, 0), (11, 1) });
        Program.Check(d.Id == "d11" && d.For == "test" && d.Gen == 3 && d.Unix == U && d.State == BasePlanDig.Planned && d.Todo.SequenceEqual(new[] { (0, 11, 12), (1, 11, 11) }) && !r.Digs.Contains(d),
            "BASEWIDEN new job (H8 test command): the next free d<n> id, the record's generation, planned, its todo as joined rows — not added by itself");
        var s = new WidenState(); AIBaseWiden.Rest(s, "Claude", U);
        Program.Check(s.Resting("Claude", U + 1799) && !s.Resting("Claude", U + 1800) && AIBaseWiden.Pick(Job(new[] { (11, 0) }), s, new List<WidenMember> { M("Claude", 0, 0, waiting: true) }, 0, U + 10, 11, 0) == null,
            "BASEWIDEN a resting member (the third failed start's 30 min; no longer the host's '/ai <멤버> stop' — 고침1): not picked meanwhile");
    }

    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }
    // 레일 보호 R 검수 H1 (rail-20261115 228d3b89, 합본 rail-merge-20261121): its three lines in MineSkill.Start (an explosive wall
    // with a rail in its blast reach is not mined) are another branch's, pinned by RailTests; read as absent, so basewiden still
    // leaves MineSkill as 0ba68494 had it. 허공 곡괭이질 (2026-11-23) is read as absent the same way (below)
    static string WithoutOtherBranches(string s) => s
        .Replace("        // 레일 보호 검수 H1: an explosive wall with a rail in its blast reach is not mined (it would blow up)\n", "")
        .Replace("        string railBlast = AIDetonate.MineRail(server, _target, now);\n", "")
        .Replace("        if (railBlast != null) { AIPlayerSpikeMod.Log($\"SKILL 캐기: {railBlast}\"); Status = SkillStatus.Failed; Reason = railBlast; return false; }\n", "")
        // 허공 곡괭이질 (2026-11-23): the aimed swing and the 0.35 step back are another branch's, pinned by MineAimTests (MAIM);
        // read as absent, so basewiden still sees MineSkill as 0ba68494 had it
        .Replace("_nav.Start(server, player, _stand, AIMineAim.Arrive, now);", "_nav.Start(server, player, _stand, 0.3f, now);")
        .Replace("                // 허공 곡괭이질 (2026-11-23, Core/AIMineAim.cs): every mining swing aims along the facing — the hit is 0.95\n                // ahead, not 0.6, so a body a little behind the stand's centre hits the wall and not its own ground cell\n", "")
        .Replace("primary = true, aim = true };", "primary = true };")
        .Replace("if (AIMineAim.NeedStepBack(pos.x, pos.z, _stand.x, _stand.y)) move = AIBody.DirTo(pos, (float2)_stand); // pushed away: step back (0.35, was 0.45: the aimed hit keeps 0.1 of room)",
                 "if (math.distance(pos.xz, (float2)_stand) > 0.45f) move = AIBody.DirTo(pos, (float2)_stand); // pushed away: step back")
        .Replace("primary = handReady, aim = true };", "primary = handReady };")
        // 보고 중복 1단계 (2026-11-29): the walk's failure words made with their no-way key (AINavigator.FailWords: the same words); read as
        // the old line, so basewiden still sees MineSkill as 0ba68494 had it
        .Replace("if (st == NavStatus.Failed) return Finish(SkillStatus.Failed, _nav.FailWords(this, \"다가가기 실패: \"));", "if (st == NavStatus.Failed) return Finish(SkillStatus.Failed, \"다가가기 실패: \" + _nav.FailReason);")
        // 기지 범위 바로 넓힘: the mined wall's mark for the base range's grow round is another branch's (BASEAREAGROW pins it)
        .Replace("            AIBaseAreaGrowMarks.Add(_target.x, _target.y, \"ai\", now);\n", "");
    static string GitShow(string rev, string path)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git", $"show {rev}:{path}") { RedirectStandardOutput = true, UseShellExecute = false, WorkingDirectory = Repo.Root, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        try { using (var p = System.Diagnostics.Process.Start(psi)) { string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return o.Replace("\r\n", "\n"); } } catch { return null; }
    }

    // W2 (2.1 · 2.2 · 2.8 · 3.1): the brain line, the hook, the skill, the commands, the tables — from the sources
    static void Wired()
    {
        string loop = NoComments(Src("AIBrain.Loop.cs")), run = NoComments(Src("AIBaseWidenRun.cs")), plan = BasePlanSources.Commands;
        int cs = loop.IndexOf("if (AITestSwitches.CombatScript && CombatScriptTick(server, player, now)) return;", StringComparison.Ordinal);
        int tidy = loop.IndexOf("if (AIBaseTidyRun.Owns(server, player, now)) return;", StringComparison.Ordinal), widen = loop.IndexOf("if (AIBaseWidenRun.Owns(server, player, now)) return;", StringComparison.Ordinal);
        Program.Check(cs > 0 && tidy > cs && widen > tidy && loop.Substring(tidy, widen - tidy).Split('\n').Length == 2 && Regex.Matches(loop, @"AIBaseWidenRun\.").Count == 1,
            "BASEWIDEN wired (2.1): one brain line, right after the move's (after the self-defence, down, emergency, goal end and combat script lines)");
        string owns = Body(run, "public static bool Owns(World server, Entity player, float now)");
        int first = owns.IndexOf("if (!mine && d == null && (rec == null || rec.DoorWait.Count == 0 && rec.DoorStore.Count == 0)) return false;", StringComparison.Ordinal), danger = owns.IndexOf("AIBaseTidyRun.Danger(server, player, now)", StringComparison.Ordinal);
        int gate = owns.IndexOf("if (d.Phase == AIBaseWiden.PhDig && !AIBasePlan.DigOn) return waitOk && AIBaseWidenDoorRun.WaitLook(server, player, rec, now);", StringComparison.Ordinal), pick = owns.IndexOf("string who = AIBaseWiden.Pick(d, ws, members, minRed, unix, mid.x, mid.y);", StringComparison.Ordinal);   // 고침1: the members held for the nobody-picked line
        int me = owns.IndexOf("if (who != Me) return waitOk && AIBaseWidenDoorRun.WaitLook(server, player, rec, now);", StringComparison.Ordinal), claim = owns.IndexOf("AIBaseWiden.Claim(d, ws, Me, unix);", StringComparison.Ordinal);
        Program.Check(first > 0 && danger > first && gate > danger && pick > gate && me > pick && claim > me
                      && owns.Contains("AIBody.Stop(server, player, now, \"기지 넓히기 잠시 멈춤(\"") && Regex.Matches(owns, @"if \(myJob\) AIBaseWiden\.TurnEnd\(d, ws, Me, AIBasePlan\.Unix\);").Count == 2   /* 고침4: a fight in the dig a turn's end too (3.2-4) */
                      && run.Contains("static readonly Dictionary<string, float> _nextLook") && run.Contains("var rec = AIBasePlan.WidenRecord();"),
            "BASEWIDEN hook (2.1 · 2.9 · H5): no open job → nothing read; a fight, down or danger lets the skill go (the job kept); no new claim in a fight, danger, another skill, a move or with digging off; Core's Pick names the worker, then the claim");
        string tick = Body(run, "public override BodyInput Tick(World server, Entity player, float now)"), next = Body(run, "bool Next(World server, Entity player, float now, out string why)");   // R 고침 2: the body behind the depth cap
        int ended = tick.IndexOf("if (d == null || !d.Open || d.Phase != AIBaseWiden.PhDig) { Subs(server); return Finish(SkillStatus.Cancelled,", StringComparison.Ordinal), sw = tick.IndexOf("switch (_ph)", StringComparison.Ordinal);
        int rc = next.IndexOf("AIBaseDigRules.Recheck(c, (x, y) => AIBaseWidenRun.Live(tr, x, y), t.x, t.y, jobTiles)", StringComparison.Ordinal), stand = next.IndexOf("StandFor(server, player, tr, p, pos, out _stand)", StringComparison.Ordinal);
        string dug = Body(run, "void DugTile(World server, BasePlanDig d, (int x, int y) t, string how)");
        int dg = dug.IndexOf("AIBaseWiden.Dug(d, ws, t, Me, AIBasePlan.Unix)", StringComparison.Ordinal), pin = dug.IndexOf("AIBasePlan.PinDug(d, new List<(int y, int x0, int x1)> { (t.y, t.x, t.x) });", StringComparison.Ordinal), ch = dug.IndexOf("progress: true", StringComparison.Ordinal);
        Program.Check(ended > 0 && sw > ended && rc > 0 && stand > rc && next.Contains("if (!AIBasePlan.DigOn) {") && dg > 0 && pin > dg && ch > pin
                      && run.Contains("_mine = new MineSkill(new int2(_t.x, _t.y), false)") && !run.Contains("BandGuard") && Regex.Matches(run, @"new MineSkill\(").Count == 1
                      && Body(run, "internal static DigContext Ctx(World server, Entity player, BasePlanDig d, float now)").Contains("c.UserWalls = AIBaseDigRules.JobUserWalls(d);")
                      && !Src("AIMineSkill.cs").Contains("BandGuard"),
            "BASEWIDEN skill (2.2 · 3.1): every tick reads the job first (the host's stop: stops at once); a tile read again on the live codes with the job's user_walls before the walk; MineSkill wrapped without BandGuard; a dug tile into the job, then S4 (PinDug), saved as progress");
        string body = NoComments(Src("AIBody.Commands.cs")), ab = NoComments(Src("AIBase.cs")), actions = NoComments(Src("AIActions.cs"));
        int ts = body.IndexOf("AIBaseTidyRun.HostStop();", StringComparison.Ordinal), wsStop = body.IndexOf("AIBaseWidenRun.HostStop();", StringComparison.Ordinal);
        string cmd = Body(plan, "public static void Command(World server, Entity player, string[] parts)"), dhc = Body(BasePlanSources.Widen, "public static void DigHostCommand(World server, Entity player, string[] parts)");
        Program.Check(ts > 0 && wsStop > ts && wsStop - ts < 200 && Regex.Matches(body, @"AIBaseWidenRun\.").Count == 1
                      && ab.Contains("if (a == \"캐기\" && AIBasePlan.On) { AIBasePlan.DigHostCommand(server, player, parts); return; }") && Regex.Matches(ab, @"AIBasePlan\.DigHostCommand\(").Count == 1
                      && dhc.Contains("var ids = AIBaseWiden.HostStop(rec, _widen, UnixSec, sealedNow);") && dhc.Contains("WidenEnded(rec.Dig(id));")
                      && plan.Contains("public const string Usage = \"[시험용] 사용법: /ai baseplan judge [멤버] | show | clear | reload | clock +25h | ore <x> <y> [품목] [수] | move <x> <y> [구역] | dig <x1> <y1> <x2> <y2> | widen seal <일감 id> | groundpit <x> <y> <바닥>\";")
                      && cmd.Contains("\"move\", \"dig\", \"widen\", \"groundpit\" }, sub)") && cmd.Contains("case \"dig\":") && cmd.Contains("if (!DigOn) {") && cmd.Contains("AIBaseWidenRun.TestJob(server, player, rec, dx1, dy1, dx2, dy2, out var dj);")
                      && actions.Contains("[\"basedig\"] = new AIAction { Make = c => new BaseDigSkill(c.key.Substring(\"basedig:\".Length)) },") && Array.IndexOf(AICombatMode.SkippedInCombat, "basedig") >= 0
                      && AIPostExit.WalkKind("basedig") && NoComments(Src("Core/AICandidateAssembler.cs")).Contains("case \"basedig\": return \"기지 넓히기\";"),
            "BASEWIDEN commands (2.8 · H8): '/ai stop' lets this member's hold go (after the move's); '/ai base 캐기 [멈춤]' behind the switch stops every open job; the test command dig (testcmds.on: under /ai baseplan; digging off: none); the four tables name 'basedig'");
        string frame = Body(BasePlanSources.World, "public static void Frame(World server, JudgeFlow flow)"), look = Body(BasePlanSources.Widen, "static void WidenLook(BasePlanRecord rec, BasePlanLook l)");
        Program.Check(frame.Contains("WidenLook(rec, l);") && look.Contains("string ch = AIBaseWiden.Clock(job, _widen, unix, DigOn, _widenSince, rec);") && look.Contains("foreach (var d in rec.Digs) PinDug(d, d.Dug);")
                      && Body(BasePlanSources.Judge, "static void Apply(JudgeDo d)").Contains("if (ended) RememberJudgedDig(rec, read);"),
            "BASEWIDEN state (2.9 · 6A.7): each look the job's clock (digging on or off, the session's first look); the dug tiles pinned again once a session; the answer's map and facts kept for its job; all dropped with the world");
    }
}
