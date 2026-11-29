// MVF: 이동탐험 커밋 7 (2026-11-13-이동탐험-설계 6장) — the MOVE-FORK / MOVE-FORK-OUT record lines (Core/AIMoveFork.cs) and
// their wiring (AIBrain.MoveFork.cs, the two hooks).
//   the line shapes: MOVE-FORK (head, keys in order, facts{…}, options[… | …] with cost{walk=,walls=,sec=} and info{…}),
//     MOVE-FORK-OUT; the kinds and when each is written (digin once per dig target per 30 s, halt once per halt, known on the
//     edge / a new room / 30 s, fold on the edge and every 60 s), the options (the ones not picked too) and picked
//   the result line: 60 s after, end=replan at once when the step changes, again=, the samples (new, moved, hpmin, downs)
//   off = as before (source text): nothing is read, written or decided without AIPlayers/movefork.on; the two hooks
//     reuse the existing analysis
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class MoveForkTests
{
    const int New = AIExploreJudge.ExitNew, Kn = AIExploreJudge.ExitKnown;
    static MoveForkRow Exit(int i, int gx, int gy, int mark, int path, int gate, bool entrance = false, int visits = 0, int[] to = null, string head = "travel:area:441:")
        => new MoveForkRow { Index = i, Value = "c" + (i + 1), Kind = "explore", Key = head + gx + "," + gy, ExitMark = mark, Path = path, GateSteps = gate, Entrance = entrance, Visits = visits, ToRooms = to,
            Text = mark == New ? $"공간 출구 ({gx},{gy}) — 걸어서 갈 수 있는 새 곳 — 안 본 영역까지 경로 {path}칸." : $"공간 출구 ({gx},{gy}) — 가 본 곳으로 돌아감 — 이 길로 걸어서 닿는 새 곳은 없음. {visits}번 감." };
    static MoveForkRow Dig(int i, int x, int y, bool nw, int walls, int steps)
        => new MoveForkRow { Index = i, Value = "c" + (i + 1), Kind = "dig", Key = $"dig:{x},{y}", DigMark = nw ? AIExploreJudge.DigNew : AIExploreJudge.DigOut,
            Text = nw ? $"벽을 파서 새 곳으로 나아가기 — 동쪽 벽 {walls}칸 뒤 안 본 영역으로 이어지는 땅 ({x},{y}), 여기서 {steps}칸." : $"벽을 파서 이곳에서 나가기 — 서쪽 벽 {walls}칸 뒤 이미 본 땅 ({x},{y}), 여기서 {steps}칸. 걸어서는 못 감." };
    static MoveForkRow Ctl(int i, string kind, string text) => new MoveForkRow { Index = i, Value = "c" + (i + 1), Kind = kind, Key = kind, Text = text };
    static MoveForkFacts Facts() => new MoveForkFacts { Hp = 80, MaxHp = 100, Hunger = 60, FoodHeal = 2, FoodOther = 3, BagFree = 5, PickNow = 180, PickMax = 500, BaseSet = true, BaseX = 0, BaseY = 0, BaseDist = 42, Since = 42.7f, New60 = 18, Room = 441, RoomCells = 120, RoomVisit = 2, Watch = 0, Enemies = 1 };
    static MoveForkLook Look(float now, int req, bool script = false) => new MoveForkLook { Now = now, ReqId = req, Room = 441, PrevRoom = 440, ByScript = script };

    static readonly Regex ForkRx = new Regex(@"^MOVE-FORK id=\d+ kind=(fold|digin|halt|known) step=\w+ picked=(\d+|-|\?) rule=\S+ by=(script|model) cause=\S+ req=#\d+ pick=\[[^\]]*\] facts\{hp=(\d+/\d+|\?) hunger=(\d+|\?) food=(heal\d+/other\d+|\?) bagfree=(\d+|\?) pick=(\d+/\d+|\?) base=(-?\d+,-?\d+|\?) basedist=(\d+|\?) since=(\d+|\?) new60=(-?\d+|\?) room=(0|\d+,(\d+|\?),(\d+|\?)) watch=(y|n|\?) enemies=(\d+|\?)\} options\[.*\]$");
    static readonly Regex OptRx = new Regex(@"^(\d+):(c\d+ \[[^\]]*\] [^|{}]*|[^|{}]+ — (\(줄 없음\)|c\d+ \[[^\]]*\] [^|{}]*))( cost\{walk=(\d+|\?),walls=(\d+|\?),sec=(\d+|\?)\})?( info\{[^{}|]*\})?$");
    static readonly Regex OutRx = new Regex(@"^MOVE-FORK-OUT id=\d+ kind=(fold|digin|halt|known) after=\d+ new=(-?\d+|\?) moved=\d+ hpmin=(\d+|\?) downs=\d+ end=(arrived|noway|halt:\w+|replan|handoff|running|cut|none) again=(\d+|-)$");

    static List<string> Options(string line)
    {
        int a = line.IndexOf(" options[", StringComparison.Ordinal);
        string body = line.Substring(a + 9, line.Length - a - 10);
        return body.Split(new[] { " | " }, StringSplitOptions.None).ToList();
    }

    public static void Run()
    {
        Shapes(); Digin(); Halt(); Known(); Fold(); ModelPick(); Out(); New60(); Wiring();
    }

    static void Shapes()
    {
        var log = new MoveForkLog();
        var rows = new List<MoveForkRow> { Exit(0, 5, 1, New, 12, 4), Exit(1, -3, 0, New, 8, 2, entrance: true), Dig(2, 12, 5, true, 2, 6), Dig(3, -4, 2, false, 3, 9), Ctl(4, "wait", "잠시 기다리기"), Ctl(5, "request_plan", "위쪽에 계획을 다시 물음") };
        var k = Look(100f, 57, script: true); k.Rule = "M-파서새곳";
        var made = log.Moments(rows, k, Facts(), 3);
        Program.Check(made.Count == 1 && made[0].Kind == "digin" && made[0].Cause == "dig-offered", "MVF digin: a build with map-verdict digs gives one digin fork (no fold: the step just began, nothing to fold for)");
        var said = log.Pick(57, 2, false, "dig", "dig:12,5", "M-파서새곳", "script");
        string line = said.Count == 1 ? said[0].Line : "";
        Console.WriteLine("    e.g. " + line);
        Program.Check(ForkRx.IsMatch(line), "MVF line: MOVE-FORK head, keys in order, facts{…} with every 설계 6장 fact, options[…]: " + line);
        Program.Check(line.Contains(" picked=2 rule=M-파서새곳 by=script cause=dig-offered req=#57 pick=[dig dig:12,5] ")
            && line.Contains("facts{hp=80/100 hunger=60 food=heal2/other3 bagfree=5 pick=180/500 base=0,0 basedist=42 since=42 new60=18 room=441,120,2 watch=n enemies=1}"),
            "MVF line: the pick is the option number (the dig to new ground is option 2), the rule and who picked; the facts as given");
        var opts = Options(line);
        Program.Check(opts.Count == 3 && opts.All(o => OptRx.IsMatch(o)), "MVF digin options: every walking exit to new ground but the way in, then every map-verdict dig — each one shaped n:c<i> [kind key] text cost{…} info{…}: " + string.Join(" || ", opts));
        Program.Check(opts[0].StartsWith("1:c1 [explore travel:area:441:5,1] ") && opts[0].Contains("cost{walk=12,walls=0,sec=?}") && opts[0].EndsWith("info{verdict=new visits=0 dead=n in=n back=n}"),
            "MVF digin option of an exit: its steps to new ground, no walls, seconds unknown; the verdict, visits, dead end, way in, back into the room before");
        Program.Check(opts[1].Contains("cost{walk=6,walls=2,sec=?} info{mark=new ratio=1.00}") && opts[2].Contains("cost{walk=9,walls=3,sec=?} info{mark=out ratio=0.67}"),
            "MVF digin ratio (설계 6장): the nearest walk to new ground ÷ (the dig's way + broken cells × 3) — 12 / (6 + 2×3) = 1.00, 12 / (9 + 3×3) = 0.67");
        // a dig without a walk to new ground: ratio '-'; a planned dig's own seconds are read from its words
        var r2 = new List<MoveForkRow> { Dig(0, 1, 1, true, 1, 4), new MoveForkRow { Index = 1, Value = "c2", Kind = "dig", Key = "dig:9,9", DigOut = true, Text = "기억한 탐색 끝으로 파서 나가기 — 아는 길 21칸, 부술 벽 3개(WallDirtBlock 3), 예상 약 14초." } };
        var l2 = new MoveForkLog();
        var m2 = l2.Moments(r2, Look(10f, 1), Facts(), 1);
        string line2 = l2.Pick(1, 1, false, "dig", "dig:9,9", "model", "model").Select(f => f.Line).FirstOrDefault() ?? "";
        Program.Check(m2.Count == 1 && line2.Contains("info{mark=new ratio=-}") && line2.Contains(" picked=- rule=model by=model ") && !line2.Contains("dig:9,9] 기억한"),
            "MVF digin: no walk to new ground → ratio '-'; a pick that is not one of the options (the planned dig-out) is picked='-' with pick=[…]: " + line2);
        Program.Check(MoveForkLog.Cost(r2[1]) == "cost{walk=?,walls=3,sec=14}", "MVF cost: a planned dig's broken walls and seconds from its own words (" + MoveForkLog.Cost(r2[1]) + ")");
        // unknown facts are '?'
        string unk = new MoveForkFacts().Text();
        Program.Check(unk == "facts{hp=? hunger=? food=? bagfree=? pick=? base=? basedist=? since=? new60=? room=0 watch=? enemies=?}", "MVF facts: what could not be had is '?' (" + unk + ")");
        // option text: no ' | ' or braces inside (the line stays one shape)
        var r3 = new List<MoveForkRow> { Dig(0, 1, 1, true, 1, 4) }; r3[0].Text += " a | b {c}";
        var l3 = new MoveForkLog(); l3.Moments(r3, Look(1f, 1), Facts(), 1);
        string line3 = l3.Pick(1, 0, false, "dig", "dig:1,1", "model", "model")[0].Line;
        Program.Check(Options(line3).Count == 1 && line3.Contains("a / b (c)"), "MVF option text: a '|' or a brace in a choice's words does not break the line's shape");
    }

    static void Digin()
    {
        var log = new MoveForkLog();
        var rows = new List<MoveForkRow> { Exit(0, 5, 1, New, 12, 4), Dig(1, 12, 5, true, 2, 6) };
        int n0 = log.Moments(rows, Look(100f, 1), Facts(), 3).Count(f => f.Kind == "digin");
        int n1 = log.Moments(rows, Look(110f, 2), Facts(), 3).Count(f => f.Kind == "digin");
        var rowsB = new List<MoveForkRow> { Exit(0, 5, 1, New, 12, 4), Dig(1, 12, 5, true, 2, 6), Dig(2, 3, 9, true, 1, 5) };
        int n2 = log.Moments(rowsB, Look(115f, 3), Facts(), 3).Count(f => f.Kind == "digin");
        int n3 = log.Moments(rows, Look(131f, 4), Facts(), 3).Count(f => f.Kind == "digin");
        int n4 = log.Moments(rows, Look(146f, 5), Facts(), 3).Count(f => f.Kind == "digin");
        Program.Check(n0 == 1 && n1 == 0 && n2 == 1 && n3 == 0 && n4 == 1, $"MVF digin: the same dig target once per 30 s (100 yes, 110 no, a new target at 115 yes, 131 no — the first target was said again at 115, 146 yes): {n0}{n1}{n2}{n3}{n4}");
        int n5 = log.Moments(new List<MoveForkRow> { Exit(0, 5, 1, New, 12, 4) }, Look(200f, 6), Facts(), 3).Count(f => f.Kind == "digin");
        Program.Check(n5 == 0, "MVF digin: no map-verdict dig in the build, no digin line");
    }

    static void Halt()
    {
        var log = new MoveForkLog();
        var rows = new List<MoveForkRow> { Exit(0, 5, 1, Kn, -1, 3, visits: 2, head: "travel:restart:7:"), Exit(1, -3, 0, New, 15, 6, head: "travel:restart:7:"), Exit(2, 9, 9, New, 20, 9), Ctl(3, "wait", "잠시 기다리기") };
        rows[0].DeadEnd = true;
        var k = Look(50f, 9); k.HaltId = "7:end:5,1"; k.HaltWhy = "DeadEnd";
        var made = log.Moments(rows, k, Facts(), 2);
        var h = made.FirstOrDefault(f => f.Kind == "halt");
        string line = h != null ? log.Pick(9, 1, false, "explore", rows[1].Key, "model", "model").First(f => f.Kind == "halt").Line : "";
        var opts = line == "" ? new List<string>() : Options(line);
        Program.Check(h != null && h.Cause == "halt:DeadEnd" && !made.Any(f => f.Kind == "known") && opts.Count == 2 && opts[0].Contains("[explore travel:restart:7:5,1]") && opts[0].EndsWith("info{verdict=known visits=2 dead=y in=n back=n}")
            && opts[1].Contains("info{verdict=new visits=0 dead=n in=n back=n}") && line.Contains(" picked=2 "),
            "MVF halt: once at the halt, the options are every restart (each with its visits, its own record's dead end, the verdict), not the other rows; no known line beside it: " + line);
        var k2 = Look(55f, 10); k2.HaltId = "7:end:5,1"; k2.HaltWhy = "DeadEnd";
        var k3 = Look(58f, 11); k3.HaltId = "7:fork:9,9"; k3.HaltWhy = "Fork";
        Program.Check(log.Moments(rows, k2, Facts(), 2).Count(f => f.Kind == "halt") == 0 && log.Moments(rows, k3, Facts(), 2).Count(f => f.Kind == "halt") == 1,
            "MVF halt: the same halt is said once; the next halt of the run again");
    }

    static void Known()
    {
        var log = new MoveForkLog();
        var rows = new List<MoveForkRow> { Exit(0, 5, 1, Kn, -1, 3, visits: 1, to: new[] { 440 }), Exit(1, -3, 0, New, 8, 2, entrance: true), Exit(2, 0, 9, Kn, -1, 7, visits: 0, to: new[] { 450 }),
            Dig(3, -4, 2, false, 3, 9), Ctl(4, "wait", "잠시 기다리기"), Ctl(5, "request_plan", "위쪽에 계획을 다시 물음") };
        var made = log.Moments(rows, Look(10f, 1), Facts(), 5);
        var kf = made.FirstOrDefault(f => f.Kind == "known");
        string line = kf != null ? log.Pick(1, 2, false, "explore", rows[2].Key, "model", "model").First(f => f.Kind == "known").Line : "";
        var opts = line == "" ? new List<string>() : Options(line);
        Program.Check(kf != null && kf.Cause == "no-new-exit" && opts.Count == 6 && opts[0].EndsWith("back=y}") && opts[1].Contains("in=y") && opts[2].EndsWith("back=n}") && opts[3].Contains("info{mark=out ratio=-}")
            && opts[4].StartsWith("5:c5 [wait wait]") && opts[5].StartsWith("6:c6 [request_plan request_plan]") && line.Contains(" picked=3 "),
            "MVF known: walking exits only to known ground (the way in does not count as new) — every exit (back into the room before marked), the digs, stay, ask upward: " + line);
        int a = log.Moments(rows, Look(20f, 2), Facts(), 5).Count(f => f.Kind == "known");
        var kRoom = Look(25f, 3); kRoom.Room = 450; kRoom.PrevRoom = 441;
        int b = log.Moments(rows, kRoom, Facts(), 5).Count(f => f.Kind == "known");
        var kSame = Look(40f, 4); kSame.Room = 450;
        int c = log.Moments(rows, kSame, Facts(), 5).Count(f => f.Kind == "known");
        var kLate = Look(56f, 5); kLate.Room = 450;
        int d = log.Moments(rows, kLate, Facts(), 5).Count(f => f.Kind == "known");
        Program.Check(a == 0 && b == 1 && c == 0 && d == 1, $"MVF known: on the edge, again in a new room, then once every 30 s while it lasts: {a}{b}{c}{d}");
        var moving = Look(60f, 6); moving.TravelMoving = true;
        Program.Check(log.Moments(new List<MoveForkRow> { Ctl(0, "continue", "계속") }, moving, Facts(), 5).Count(f => f.Kind == "known") == 0,
            "MVF known: not while the exploration walks (its builds carry no exits)");
        var lr = new MoveForkLog();
        var kr = Look(5f, 1, script: true); kr.Rule = "M-걸어서새곳"; kr.Why = "새 곳 출구 … [M-포기한땅뿐: (5,1)은 직전 방으로 돌아가는 포기한 땅]";
        var mk = lr.Moments(new List<MoveForkRow> { Exit(0, 5, 1, New, 12, 4, to: new[] { 440 }) }, kr, Facts(), 1).FirstOrDefault(f => f.Kind == "known");
        Program.Check(mk != null && mk.Cause == "rules:M-포기한땅뿐", "MVF known: the move rules holding a new-ground exit back (M-포기한땅뿐) is that moment too (cause rules:M-포기한땅뿐)");
    }

    static void Fold()
    {
        var log = new MoveForkLog();
        var none = new List<MoveForkRow> { Ctl(0, "wait", "잠시 기다리기"), Ctl(1, "request_plan", "위쪽에 계획을 다시 물음") };
        var walk = new List<MoveForkRow> { Exit(0, 5, 1, New, 12, 4), Ctl(1, "wait", "잠시 기다리기") };
        int p0 = log.Moments(walk, Look(0f, 1), Facts(), 7).Count(f => f.Kind == "fold");
        int p1 = log.Moments(walk, Look(59f, 2), Facts(), 7).Count(f => f.Kind == "fold");
        var at60 = log.Moments(walk, Look(60f, 3), Facts(), 7).FirstOrDefault(f => f.Kind == "fold");
        Program.Check(p0 == 0 && p1 == 0 && at60 != null && at60.Cause == "60s", "MVF fold: once every 60 s of the step without a reason (none at 0 s and 59 s, one at 60 s, cause 60s)");
        var edge = log.Moments(none, Look(70f, 4), Facts(), 7).FirstOrDefault(f => f.Kind == "fold");
        string line = edge != null ? log.Pick(4, 1, false, "request_plan", "request_plan", "model", "model").First(f => f.Kind == "fold").Line : "";
        var opts = line == "" ? new List<string>() : Options(line);
        Program.Check(edge != null && edge.Cause == "nothing-to-go" && opts.Count == 4 && opts[0] == "1:계속 탐험 — (줄 없음)" && opts[1] == "2:파기 — (줄 없음)" && opts[2].StartsWith("3:제자리 — c1 [wait wait]")
            && opts[3].StartsWith("4:알리고 대기 — c2 [request_plan request_plan]") && line.Contains(" picked=4 "),
            "MVF fold: nothing to walk to or dig to → on the edge; four options (go on / dig / stay / say it and wait), an empty one as (줄 없음); the model's ask upward is 4: " + line);
        int e1 = log.Moments(none, Look(80f, 5), Facts(), 7).Count(f => f.Kind == "fold");
        var e2 = log.Moments(none, Look(130f, 6), Facts(), 7).FirstOrDefault(f => f.Kind == "fold");
        Program.Check(e1 == 0 && e2 != null && e2.Cause == "nothing-to-go,60s", "MVF fold: while the reason lasts, once every 60 s (cause nothing-to-go,60s)");
        // the move rules: nothing / asked upward; the rules' upward is option 4 whatever row they stood with
        var lr = new MoveForkLog();
        var kr = Look(5f, 1, script: true); kr.Rule = "M-기다림"; kr.RulesReplan = true;
        var mr = lr.Moments(walk, kr, Facts(), 1).FirstOrDefault(f => f.Kind == "fold");
        string lineR = mr != null ? lr.Pick(1, 1, true, "wait", "wait", "M-기다림", "script").First(f => f.Kind == "fold").Line : "";
        Program.Check(mr != null && mr.Cause == "rules:upward" && lineR.Contains(" picked=4 rule=M-기다림 by=script cause=rules:upward ") && Options(lineR)[0].Contains("cost{walk=12,walls=0,sec=?}"),
            "MVF fold: the move rules asking upward is a fold moment, picked 4 (say it and wait); option 1 is the best walk to new ground: " + lineR);
        var lh = new MoveForkLog(); var kh = Look(5f, 1); kh.LowHpNoHeal = true;
        Program.Check(lh.Moments(walk, kh, Facts(), 1).Any(f => f.Kind == "fold" && f.Cause == "hp-no-heal"), "MVF fold: low health without healing food is a reason (2-4-1)");
    }

    static void ModelPick()
    {
        var log = new MoveForkLog();
        var rows = new List<MoveForkRow> { Exit(0, 5, 1, New, 12, 4), Dig(1, 12, 5, true, 2, 6) };
        log.Moments(rows, Look(10f, 20), Facts(), 4);
        Program.Check(!log.Due(11f, 4) && log.Open.All(f => !f.Said), "MVF model: the fork waits for the model's answer (no line yet)");
        var gone = log.Unanswered(21, 12f, 4);
        Program.Check(gone.Count == 1 && gone[0].Line.Contains(" picked=? rule=model by=model ") && gone[0].Line.Contains(" pick=[none] "), "MVF model: a decision whose answer never came (a newer decision) is said with picked=? pick=[none]");
        var log2 = new MoveForkLog(); log2.Moments(rows, Look(10f, 20), Facts(), 4);
        Program.Check(log2.Due(70f, 4) && log2.Unanswered(20, 70f, 4).Count == 1, "MVF model: … or 60 s on with no answer");
        var log3 = new MoveForkLog(); log3.Moments(rows, Look(10f, 20), Facts(), 4);
        Program.Check(log3.Due(12f, 5) && log3.Unanswered(20, 12f, 5).Count == 1, "MVF model: … or when the step changed first");
        var log4 = new MoveForkLog(); log4.Moments(rows, Look(10f, 20), Facts(), 4);
        var said = log4.Pick(20, 0, false, "explore", "travel:area:441:5,1", "model", "model");
        Program.Check(said.Count == 1 && said[0].Line.Contains(" picked=1 rule=model by=model ") && log4.Pick(20, 1, false, "dig", "dig:12,5", "model", "model").Count == 0, "MVF model: the answer gives picked (the walk is option 1); a fork is said once");
    }

    static void Out()
    {
        var log = new MoveForkLog();
        var rows = new List<MoveForkRow> { Exit(0, 5, 1, New, 12, 4), Dig(1, 12, 5, true, 2, 6) };
        log.Moments(rows, Look(100f, 1), Facts(), 3);
        log.Pick(1, 1, false, "dig", "dig:12,5", "M-파서새곳", "script");
        var f0 = log.Open[0];
        var o1 = log.Frame(100f, 0f, 0f, 90, 500, 3, false, true, "");
        f0.SkillState = 0;
        var o2 = log.Frame(130f, 3f, 4f, 0, 510, 3, false, true, "");
        var o3 = log.Frame(131f, 3f, 4f, 40, 515, 3, false, true, "");
        // a second digin 31 s later (another target)
        log.Moments(new List<MoveForkRow> { Dig(0, 30, 30, true, 1, 3) }, Look(131f, 2), Facts(), 3);
        log.Pick(2, 0, false, "dig", "dig:30,30", "M-파서새곳", "script");
        f0.SkillState = 1;
        var o4 = log.Frame(159.9f, 6f, 8f, 70, 530, 3, false, false, "");
        var o5 = log.Frame(160f, 6f, 8f, 70, 532, 3, false, false, "");
        string outl = o5.Count == 1 ? o5[0].OutLine : "";
        Console.WriteLine("    e.g. " + outl);
        Program.Check(o1.Count == 0 && o2.Count == 0 && o3.Count == 0 && o4.Count == 0 && OutRx.IsMatch(outl), "MVF out: one result line 60 s after the fork, shaped MOVE-FORK-OUT …: " + outl);
        Program.Check(outl == "MOVE-FORK-OUT id=1 kind=digin after=60 new=32 moved=10 hpmin=0 downs=1 end=arrived again=31",
            "MVF out: new cells since the fork, tiles moved, lowest health, downs, how the picked action ended (done → arrived), seconds to the next fork of the kind");
        var o6 = log.Frame(175f, 6f, 8f, 70, 532, 4, false, false, "");
        Program.Check(o6.Count == 1 && o6[0].OutLine.Contains("after=44") && o6[0].OutLine.Contains("end=replan") && o6[0].OutLine.EndsWith("again=-"),
            "MVF out: the step changed before 60 s — the result at once with end=replan; no next fork of the kind: again=- (" + (o6.Count == 1 ? o6[0].OutLine : "") + ")");
        Program.Check(log.Open.Count == 0, "MVF out: every fork has its one result line");
        // a fork whose line is not written yet gets no result line before it
        var l2 = new MoveForkLog(); l2.Moments(rows, Look(0f, 1), Facts(), 1);
        Program.Check(l2.Frame(61f, 0f, 0f, 50, 10, 1, false, false, "").Count == 0, "MVF out: the result waits for the fork's own line (an answer not yet come)");
        l2.Unanswered(1, 61f, 1);
        Program.Check(l2.Frame(61.1f, 0f, 0f, 50, 10, 1, false, false, "").Count == 1, "MVF out: … and follows it");
        // the ends
        var f = new MoveFork();
        string e0 = MoveForkLog.End(f, false, ""), e1 = MoveForkLog.End(f, true, ""), e2 = MoveForkLog.End(f, true, "DeadEnd");
        f.SkillState = 2; string e3 = MoveForkLog.End(f, false, "");
        f.SkillState = 3; string e4 = MoveForkLog.End(f, false, ""); f.CombatSeen = true; string e5 = MoveForkLog.End(f, false, "");
        f.SkillState = 0; f.SkillHalt = "Fork"; string e6 = MoveForkLog.End(f, true, "Fork");
        f.SkillState = -1; string e7 = MoveForkLog.End(f, false, "");
        Program.Check(e0 == "none" && e1 == "running" && e2 == "halt:DeadEnd" && e3 == "noway" && e4 == "cut" && e5 == "handoff" && e6 == "halt:Fork" && e7 == "handoff",
            $"MVF out end: nothing started → what stands now (none / running / halt:<why>); failed → noway; cut → cut, by a fight → handoff; a halted exploration → halt:<why> ({e0} {e1} {e2} {e3} {e4} {e5} {e6} {e7})");
    }

    static void New60()
    {
        var log = new MoveForkLog();
        for (int t = 0; t <= 59; t++) log.Frame(t, 0f, 0f, 100, 100 + t * 2, 1, false, false, "");
        int a = log.New60(59.5f, 220);
        log.Frame(60f, 0f, 0f, 100, 220, 1, false, false, "");
        log.Frame(61f, 0f, 0f, 100, 230, 1, false, false, "");
        int b = log.New60(61f, 230);
        Program.Check(a == -1 && b == 128, $"MVF new60: unknown until a sample is 60 s old, then the cells seen since (a {a}, b {b})");
    }

    static string Src(string name) => NoProgressTests.Src(name);
    static void Wiring()
    {
        string w = Src("AIBrain.MoveFork.cs"), mod = Src("AIPlayerSpikeMod.cs"), np = Src("AIBrain.NoProgress.cs"), travel = Src("AITravel.cs");
        string tick = Body(w, "internal static void MoveForkTick("), ans = Body(w, "private static void MoveForkAnswered(");
        var tickLines = Code(tick);
        Program.Check(tickLines.Count > 3 && tickLines[1] == "{" && tickLines[2] == "MoveForkRefresh(now);" && tickLines[3] == "if (!_mfSwitch.On) return;",
            "MVF off: the tick reads the switch file first and returns before anything else without movefork.on");
        Program.Check(Code(ans).Count > 2 && Code(ans)[2].StartsWith("if (!_mfSwitch.On || ", StringComparison.Ordinal), "MVF off: the answer hook returns at once without movefork.on");
        string refresh = Body(w, "private static void MoveForkRefresh(");
        Program.Check(w.Contains("private sealed class MoveForkSwitch { public bool On; public float Last = -10f; }") && refresh.Contains("if (now - _mfSwitch.Last < 1f) return;")
            && refresh.Contains("try { mfOn = AIFileFlags.Exists(Path.Combine(Application.persistentDataPath, \"AIPlayers\", \"movefork.on\")); } catch { }")
            && refresh.Contains("if (mfOn != _mfSwitch.On) { _mfSwitch.On = mfOn; AIPlayerSpikeMod.Log($\"SWITCH-FILE move fork: "),
            "MVF switch: movefork.on read once a second like analysisms.on — off at first, a SWITCH-FILE line only when the file appears or goes");
        // every line written / scene event is behind the switch: in the tick after its check, in the answer hook, or the switch's own line
        var logs = Code(w).Where(l => l.Contains("AIPlayerSpikeMod.Log(") || l.Contains("SceneEvent(")).ToList();
        Program.Check(logs.Count == 5 && logs.Count(l => l.Contains("SWITCH-FILE move fork")) == 1 && Code(Body(w, "private static void MoveForkSay(")).Count(l => l.Contains("AIPlayerSpikeMod.Log(f.Line)") || l.StartsWith("SceneEvent(\"movefork\"")) == 2
            && tick.Contains("AIPlayerSpikeMod.Log(f.OutLine);") && tick.Contains("SceneEvent(\"movefork_out\""),
            "MVF off: the file writes five places — the switch line, the fork line and its event (MoveForkSay: called from the tick and the answer hook only), the result line and its event (in the tick)");
        Program.Check(Code(w).Count(l => l.Contains("MoveForkSay(f)")) == 4 && !Code(w).Any(l => l.Contains("MoveForkMoments(") && !l.Contains("private static") && !tick.Contains(l)),
            "MVF off: the fork lines are said only from the tick and the answer hook");
        // the record decides nothing: no brain state is written, no action started or stopped, no analysis made again
        var bad = new[] { "_needCall", "_needReason", "Apply(", "AIBody.Stop", ".Start(", "StartSkill(", ".Exclude(", ".Leave(", "RequestReplan", "AITravel.Areas(", "AIFrameProf", "_retryAt", "Goal =" };
        var hits = Code(w).Where(l => bad.Any(b => l.Contains(b))).ToList();
        Program.Check(hits.Count == 0, "MVF off: the record decides nothing (no brain state written, nothing started or stopped, no analysis made again, no profiler section): " + string.Join(" | ", hits));
        Program.Check(travel.Contains("internal static AIAreaRules.Map KeptAreas => Ensure().Analysis;") && Regex.Matches(travel, @"\bKeptAreas\b").Count == 1,
            "MVF off: AITravel gives the kept analysis read only (one line, read only by the record)");
        // the two hooks
        var modCalls = Code(mod).Where(l => l.Contains("MoveFork")).ToList();
        Program.Check(modCalls.Count == 1 && modCalls[0] == "try { AIBrain.MoveForkTick(server, _serverPlayer, now); }" && mod.IndexOf("AIBrain.MoveForkTick(", StringComparison.Ordinal) > mod.IndexOf("AIBrain.Tick(server, _serverPlayer, now);", StringComparison.Ordinal),
            "MVF hook: the tick runs after every brain tick (one line, in its own try)");
        string note = Body(np, "private static void NoProgressNote(");
        var noteLines = Code(note);
        Program.Check(noteLines.Count > 3 && noteLines[2] == "MoveForkAnswered(chosen);" && noteLines[3] == "if (chosen == null) return;" && Code(np).Count(l => l.Contains("MoveFork")) == 1,
            "MVF hook: the model's answer is heard where every usable answer is noted (first line of NoProgressNote, null too)");
        // nothing else names the record
        var scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var others = new List<string>();
        foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(file);
            if (name == "AIBrain.MoveFork.cs" || name == "AIMoveFork.cs" || name == "AIPlayerSpikeMod.cs" || name == "AIBrain.NoProgress.cs") continue;
            if (Code(File.ReadAllText(file)).Any(l => Regex.IsMatch(l, @"MoveFork|KeptAreas") && !(name == "AITravel.cs" && l.StartsWith("internal static AIAreaRules.Map KeptAreas => ", StringComparison.Ordinal)))) others.Add(name);
        }
        Program.Check(others.Count == 0, "MVF hook: no other file calls the record (" + string.Join(", ", others) + ")");
        // the steps: the conditions of MoveScriptInCharge without the switch
        Program.Check(w.Contains("private static bool MoveForkStep => Goal.IsReal && MoveStepRules.It.Owns(Goal.kind) && !S._cmOn && !S._inCombat && !AIInventoryMenu.Active && !AILife.Cursor.Open && !AITestControl.Held && !AITestSwitches.MinSet;")
            && Src("AIBrain.MoveScript.cs").Contains("internal static bool MoveScriptInCharge => MoveScriptGoal && !S._cmOn && !S._inCombat && !AIInventoryMenu.Active && !AILife.Cursor.Open && !AITestControl.Held && !AITestSwitches.MinSet;"),
            "MVF steps: written at the move rules' steps under the same conditions as MoveScriptInCharge, with the move script off too (movescript.off: the decision model's side)");
    }
    // the body of the member starting at 'head' (to its closing brace), and its code lines (trimmed, comments and blanks left out)
    static string Body(string src, string head)
    {
        int a = src.IndexOf(head, StringComparison.Ordinal); if (a < 0) return "";
        int b = src.IndexOf('{', a), depth = 0;
        for (int i = b; i < src.Length; i++) { if (src[i] == '{') depth++; else if (src[i] == '}' && --depth == 0) return src.Substring(a, i - a + 1); }
        return "";
    }
    static List<string> Code(string src) => src.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("//", StringComparison.Ordinal)).Select(l => { int c = l.IndexOf("   // ", StringComparison.Ordinal); return c > 0 ? l.Substring(0, c).TrimEnd() : l; }).ToList();
}
