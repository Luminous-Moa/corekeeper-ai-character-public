// BASEWIDENFLOW (X6): 기지 넓히기 1차 X6 (plan-6 3.1 · 3.2 · 3.11 · 3.13 · 4.2 X6) — the switch on: every end of the dig to seal (X1's
// table now the build's), the one layer kept only for floor · objects · crops out of the base (a cave or a passage beside is dug: P1), the
// map's legend and rule line, an older put_back read into opened, a dug tile open to the outside into opened (told once), the turn end at 6
// tiles, the words (start notice, a dig ended midway, the two-step stop, the show line), the put-back code gone.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BaseWidenTests
{
    public static void RunX6() { X6Flag(); X6Rim(); X6Map(); X6Opened(); X6Words(); X6Wired(); }

    static BaseDigFacts DigFacts() => new BaseDigFacts { WallData = ts => ts == "Dirt" ? (50, 0) : ((int, int)?)null, Explosive = ts => false, BestDamage = 25, Ledger = new AIPlacedWalls(), MadeTileset = ts => false };

    static void X6Flag()
    {
        var s = new WidenState();
        var a = Dug(new (int, int)[0], Rect(11, -1, 11, 1));
        var b = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); AIBaseWiden.Claim(b, s, "Claude", U);
        Program.Check(AIBaseWiden.SealFlow && AIBaseWiden.Finish(a, U) == AIBaseWiden.PhSeal && a.Open && AIBaseWiden.Clock(b, s, U + 1801) == AIBaseWiden.PhSeal && AIBaseWiden.DigEndWhy(b) == BasePlanDig.NoWorker,
            "BASEWIDENFLOW the switch on (X6): todo empty with dug tiles → seal (open); 30 min without a worker → seal, its why read back from the skips (the midway line)");
    }

    static void X6Rim()
    {
        // the room x -10..10; a cave x 15..18 beside the job's east end (x 11..14), floor laid at (13,4) north of the job
        var input = BasePlanMapTests.Room();
        BasePlanMapTests.Fill(input.Area, 15, -2, 18, 2, '.');
        input.Area.Set(12, 3, '=');
        var sk = new List<BasePlanSkip>();
        var cx = AIBaseDigRules.Context(input, DigFacts()); cx.UserWalls = (x, y) => true;   // user_walls on (the default): evidence 5 lifted — the rim alone keeps the floor's layer
        var keep = AIBaseDigRules.Check(cx, Rect(11, -2, 14, 2), sk);
        string why = sk.Find(k => k.X == 12 && k.Y == 2)?.Why ?? "";
        var skOff = new List<BasePlanSkip>(); List<(int x, int y)> keepOff = null;
        Flag(false, () => keepOff = AIBaseDigRules.Check(AIBaseDigRules.Context(input, DigFacts()), Rect(11, -2, 14, 2), skOff));
        Program.Check(keep.Contains((14, 0)) && keep.Contains((14, 2)) && !keep.Contains((12, 2)) && why == "한 겹 남김: 기지 밖 바닥·물건·밭 옆" && keep.Contains((11, 2)) && !keepOff.Contains((14, 0)),
            $"BASEWIDENFLOW the one layer (plan-6 3.2-2, P1): a wall beside the cave out of the base is dug now (sealed after the dig); one 4-next to laid floor out of the base is kept ('{why}'); diagonal floor does not keep it; with the switch off the cave rim stays as before");
        var c = AIBaseDigRules.Context(input, DigFacts());
        string live = AIBaseDigRules.Recheck(c, (x, y) => (x, y) == (20, 0) ? '.' : input.Area.At(x, y), 18, 3, new HashSet<(int x, int y)>(Rect(11, -2, 14, 2)));
        Program.Check(AIBaseDigRules.Recheck(c, (x, y) => (x, y) == (15, 3) ? '.' : input.Area.At(x, y), 14, 3, new HashSet<(int x, int y)>(Rect(11, 3, 14, 3))) == null,
            "BASEWIDENFLOW Recheck (the same Rim): a cave opened live beside the next tile no longer stops the hit");
    }

    static void X6Map()
    {
        var input = BasePlanMapTests.Room();
        var g = AIBasePlanMap.Build(input);
        string map = AIBasePlanMap.Prompt(g);
        string off = ""; Flag(false, () => off = AIBasePlanMap.Prompt(AIBasePlanMap.Build(input)));
        Program.Check(map.Contains(AIBasePlanMap.LegendH) && map.Contains("기지 밖 바닥·물건·밭과 맞닿은 한 겹") && map.Contains("다 캔 뒤 넓힌 범위 둘레는 스크립트가 막는다.") && !map.Contains("바깥 열린 칸·?·지도 끝과 맞닿은 한 겹")
                      && off.Contains("바깥 열린 칸·?·지도 끝과 맞닿은 한 겹") && !off.Contains("다 캔 뒤 넓힌 범위 둘레") && !off.Contains(AIBasePlanMap.LegendH),
            "BASEWIDENFLOW the map's legend and the dig fact (3.2-2 · 3판 3.2-6): H says floor · objects out of the base; the rim kept is the one to the outside's floor · objects · fields, sealed after the dig; the switch off: the outside's open tiles, no seal");
    }

    static void X6Opened()
    {
        var d = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1)); d.PutBack.Add(new BasePlanPutBack { X = 13, Y = 0 });
        string t = Text(Rec(d));
        var on = Read(t).Find("base").Dig("d1");
        BasePlanDig offJob = null; Flag(false, () => offJob = Read(t).Find("base").Dig("d1"));
        Program.Check(on.PutBack.Count == 0 && AIBaseWiden.Tiles(on.Opened).SequenceEqual(new[] { (13, 0) }) && !Text(Rec(on)).Contains("put_back") && offJob.PutBack.Count == 1,
            "BASEWIDENFLOW an older put_back read once into opened (3.1): the tile open to the outside is sealed after the dig, put_back not written again; the switch off reads it as before");
        var e = Dug(Rect(12, -1, 12, 1), Rect(11, -1, 11, 1));
        bool f1 = AIBaseWiden.OpenedTile(e, (11, 1)), f2 = AIBaseWiden.OpenedTile(e, (11, 0)), f3 = AIBaseWiden.OpenedTile(e, (11, 1));
        Program.Check(f1 && !f2 && !f3 && AIBaseWiden.Tiles(e.Opened).Count() == 2 && AIBaseWiden.OpenedText((12, 1)).Contains("다 캔 뒤 막을게"),
            "BASEWIDENFLOW a dug tile open to the outside (3.2-1): into opened, never put back — the first one told once ('다 캔 뒤 막을게 — 그동안 몹이 들어오면 싸울게')");
    }

    static void X6Words()
    {
        var input = DoorScene();
        var todo = Rect(5, 1, 5, 2).Concat(Rect(11, -1, 12, 1)).ToList();
        var d = Job(todo); AIBaseWiden.Snapshot(d, input.Area, AIBaseDigRules.Context(input, null).Base);
        string more = AIBaseWiden.StartMore(d), moreOff = ""; Flag(false, () => moreOff = AIBaseWiden.StartMore(d));
        Program.Check(more.Contains("다 캔 뒤 넓힌 곳 둘레를 막을게") && more.Contains("방 사이 문 (5,0)") && more.Contains("약 1칸도 막을") && moreOff == "",
            $"BASEWIDENFLOW the start notice (3.11): the seal after the dig, about k tiles open to the outside, a partition door whose side wall is dug — '{more}'; the switch off: nothing added");
        string mid = AIBaseWiden.DigEndText(BasePlanDig.NoWorker, 7);
        string s1 = AIBaseWiden.StopText(9, new[] { "d1" }, new string[0], 0, null), s2 = AIBaseWiden.StopText(9, new string[0], new[] { "d1" }, 5, new[] { (1, 1), (2, 1), (3, 1), (4, 1), (5, 1) }), s0 = AIBaseWiden.StopText(0, new string[0], new string[0], 0, null);
        Program.Check(mid.Contains("일꾼이 30분 없어서") && mid.Contains("열린 곳은 막고 끝낼게") && s1.Contains("막기도 멈추려면 한 번 더") && s2.Contains("막기도 멈췄어") && s2.Contains("5칸") && s2.Contains("…") && s0.Contains("없음"),
            "BASEWIDENFLOW the words (3.11, P3): the dig ended midway (why, the seal goes on); the first stop seals ('한 번 더'), the second stops the seal and tells the tiles still open");
        var r = new BasePlanRecord { BaseId = "base" }; var j = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); j.Phase = AIBaseWiden.PhSeal; j.Pulls.Add(new WidenPull()); r.Digs.Add(j);
        j.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Fell, State = WidenLostDoor.Hung }); j.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Inside });
        r.DoorWait.Add(new WidenDoorWait { NextUnix = U + 600 });
        string show = AIBaseWiden.ShowLine(j, r, 4, "Claude", U);
        Program.Check(show.Contains("막기") && show.Contains("막을 칸 4칸 남음(물림 1, 열어 둠 0)") && show.Contains("문 1/2") && show.Contains("일꾼 Claude") && show.Contains("열어 둔 출구 1곳(다음 전체 보기 10분 뒤)"),
            $"BASEWIDENFLOW the show line (3.11): the step, the tiles still to wall, the doors hung, the worker, the record's open exits and the next full look — '{show}'");
    }

    static void X6Wired()
    {
        string run = NoComments(Src("AIBaseWidenRun.cs")), core = NoComments(Src("Core/AIBaseWiden.cs")), plan = BasePlanSources.Widen;
        Program.Check(!run.Contains("PutBack") && !run.Contains("BreachStop") && !core.Contains("PutBackStart") && !core.Contains("HasWork(") && run.Contains("Breach(server, tr, c, d, _t, out var at)) Opened(d, _t, at);")
                      && run.Contains("AIBaseWiden.TurnEnd(d, ws, Me, unix);") && run.Contains("if (AIBaseWiden.FactsMissing(d, ws, unix) == AIBaseWiden.PhSeal)") && run.Contains("internal static void Ended(BasePlanDig d) { if (d != null && !d.Open) AIBasePlan.WidenEnded(d); }")
                      && !Regex.IsMatch(run, @"if \(AIBaseWiden\.Finish\(d[^)]*\) != """"\) AIBasePlan\.WidenEnded\(d\)"),
            "BASEWIDENFLOW the game (3.13): the put-back gone, a breach is opened; 6 tiles end the turn (the worker before); Ctx null 2 min → seal; a Finish that went on to seal keeps the job open (WidenEnded only when it ended)");
        Program.Check(plan.Contains("var ids = AIBaseWiden.HostStop(rec, _widen, UnixSec, sealedNow);") && plan.Contains("AIBaseWiden.StopText(") && plan.Contains("AIBaseWidenRun.DigEnded(job, why);")
                      && BasePlanSources.Commands.Contains("pg.all, AIBaseWiden.StartMore(dj))") && NoComments(Src("Core/AIBasePlanFlow.cs")).Contains(".all, AIBaseWiden.StartMore(made)))") && plan.Contains("AIBaseWiden.ShowLine(job, rec,"),
            "BASEWIDENFLOW the host's words wired: the two-step stop (the sealed ones not ended), the midway line on the clock, the start notice's lines, the show line");
    }
}
