// BASEPLANV3: 기지 설계 3판 (2026-11-22 기지-설계-3판.md 6.3) — the base_plan of the third design: ForMainBase (the facts only, no
// code layout), the rows laid tile by tile (4.0), the row kind, when turn 2 is asked (2.2-3), the two turns end to end on the runner
// (a part taken at turn 1, the end's work once, Close), the turn-1 placings kept over turn 2, the first design on its way (N3), the
// deferrals (N5 · N6a · N6c · N6d), the time limits (2.1), the prompt (information only: the word scan of 3.4), the space table and
// the result map, an older record, keep:true, the conditional must-zones (C9b) and the farm room (C4b).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class BasePlanV3Tests
{
    public static void Run() { MainBase(); Rows(); RowKinds(); Turn2When(); BasePlanFlowTests.OnlyClaude(Turns); KeepPlaced(); BasePlanFlowTests.OnlyClaude(FirstComing); ScopeDefer(); Defers(); DefersRelease(); FirstNoDig(); Times(); Prompt(); Space(); OldRecord(); Keep(); MustZones(); FarmCount(); PrevRowFilledNoTurn2(); }

    static BasePlanVerdict Check(BasePlanInput i, string raw, BasePlanAsk ask = null) => AIBasePlanRules.Check(AIBasePlanMap.Build(i), raw, ask);
    static string R(string zone, string kind, int x0, int y0, int x1, int y1, char f) => BasePlanMapTests.Row(zone, kind, x0, y0, x1, y1, f);
    static string Ans(string rows, string craft = "[[-9,2,-2,7]]", string store = "[[2,2,9,7]]", string extra = "", string digs = "[]", string farm = "[[-9,-7,9,-3]]") =>
        "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":" + craft + "},{\"id\":\"store\",\"kind\":\"store\",\"rects\":" + store + "},{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":" + farm + "}," +
        "{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-10,0,10,1],[0,-2,0,8]]}" + extra + "],\"rows\":" + rows + ",\"slots\":[],\"digs\":" + digs + ",\"keep\":false,\"why\":\"t\"}";
    static string Good => Ans(BasePlanMapTests.StdRows);
    static string Src(string f) => BagTidyTests.Src(f);
    static string NoComments(string s) => Regex.Replace(s.Replace("\r\n", "\n"), @"//[^\n]*", "");

    // 2.3: ForMainBase — the facts only (the access line), no code layout; pendingDig and the old-object stands are no longer tied to it
    static void MainBase()
    {
        var a = BasePlanMapTests.Room(); a.FacilityDemand.Add("Furnace smelt (Claude 가방)");
        var b = BasePlanMapTests.Room(); b.ForMainBase = true;
        var fa = AIBasePlanMap.Facts(AIBasePlanMap.Build(a)); var fb = AIBasePlanMap.Facts(AIBasePlanMap.Build(b));
        var vb = Check(b, Ans("[]"));
        Program.Check(fa.Contains("시설 수요: Furnace smelt (Claude 가방)") && !fa.Exists(l => l.StartsWith("기지 지점 둘레의 열린 접근")) && fb.Exists(l => l.StartsWith("기지 지점 둘레의 열린 접근: "))
                      && vb.Result == BasePlanVerdict.Kind.Accept && vb.Slots.Count == 0 && !Regex.IsMatch(NoComments(Src("Core/AIBasePlanRules.cs")), @"\bStarter\b"),
            "BASEPLANV3 ForMainBase (2.3): the access line for the main base only, the facility facts as read; an answer with no rows gets no slot (no code-made layout, no Starter)");
        // pendingDig (R:297, always): an open dig job's tiles count as inside for a zone, whatever the judgement
        var p = BasePlanMapTests.Room();
        p.Previous = new BasePlanRecord { BaseId = "base" };
        var job = new BasePlanDig { Id = "d1", For = "craft", State = BasePlanDig.Planned }; job.Todo.Add((9, -4, 4)); p.Previous.Digs.Add(job);
        var vp = Check(p, Ans("[]", craft: "[[-9,2,-2,7],[-4,9,4,9]]"));
        Program.Check(vp.ZoneTiles["craft"].Contains((0, 9)) && vp.ZoneTiles["craft"].Contains((-4, 9)),
            "BASEPLANV3 pendingDig (always): an open dig job's todo tiles are the zone's, not cut as outside the range");
        // R:1097-1102 gone (C7c B): rows over an old chest's last stands are laid, warned as the old object's (no turn 2 from it)
        var o = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(o.Area, "WoodenChest", "chest", 10, 8);
        var vo = Check(o, Ans("[" + R("store", "chest", 9, 8, 9, 8, 'S') + "," + R("store", "chest", 10, 7, 10, 7, 'W') + "]", store: "[[2,2,10,8]]"));
        string old = vo.Warnings.Find(w => w.StartsWith("있던 물건 WoodenChest (10,8)"));
        Program.Check(old != null && vo.Old.Contains(old) && vo.Slots.Exists(s => s.X == 9 && s.Y == 8 && s.By == "llm") && vo.Slots.Exists(s => s.X == 10 && s.Y == 7 && s.By == "llm") && !vo.NeedsTurn2,
            $"BASEPLANV3 C7c (B): rows covering an old chest's last stand tiles are laid; warned as the old object's (no turn 2) — {string.Join(" | ", vo.Warnings)}");
    }

    // 4.0: each line of the table, rows in the four directions
    static void Rows()
    {
        var input = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(input.Area, "Statue", "statue", -5, 5);
        BasePlanMapTests.Fill(input.Area, 11, 4, 13, 4, '.');   // open, out of the range: 'x'
        string rows = "[" + string.Join(",",
            R("craft", "make", -12, 7, -8, 7, 'S'),       // 1: (-12,7) (-11,7) walls → cut
            R("craft", "make", -6, 5, -4, 5, 'S'),        // 2: (-5,5) the statue → cut
            R("craft", "station", -1, 0, 1, 0, 'N'),      // 3: the base point and its 4 → all cut
            R("store", "chest", 10, 4, 13, 4, 'S'),       // 4: (11..13,4) out of the range → cut; (10,4) outside the store zone (B)
            R("store", "chest", 4, 1, 5, 1, 'N'),         // 5: on the path zone (B)
            R("store", "chest", 6, 7, 8, 7, 'S'),         // 6: its aisle y = 6
            R("store", "chest", 6, 6, 7, 6, 'S'),         // 7: on row 6's aisle (B), and row 6's fronts blocked by it
            R("store", "chest", 8, 7, 8, 5, 'W')) + "]";  // 8: (8,7) row 6's already (B); vertical, front W
        var v = Check(input, Ans(rows));
        bool Cut(int x, int y, string why) => v.Cuts.Exists(c => c.x == x && c.y == y && c.why.StartsWith(why));
        bool Slot(int x, int y) => v.Slots.Exists(s => s.By == "llm" && s.X == x && s.Y == y);
        Program.Check(Cut(-12, 7, "놓을 수 없는 칸") && Cut(-11, 7, "놓을 수 없는 칸") && Slot(-10, 7) && Slot(-8, 7) && Cut(-5, 5, "이미 물건이 있는 칸") && Slot(-6, 5) && Slot(-4, 5)
                      && Cut(-1, 0, "기지 지점·그 4방") && Cut(0, 0, "기지 지점·그 4방") && Cut(1, 0, "기지 지점·그 4방") && Cut(11, 4, "기지 범위 밖") && Cut(13, 4, "기지 범위 밖") && Slot(10, 4),
            $"BASEPLANV3 rows (4.0 A): a wall, an object, the base point and its 4, out of the range — cut there; the rest of the row laid ({v.Cuts.Count} cut)");
        Program.Check(v.Warnings.Exists(w => w.StartsWith("줄 4(store chest)") && w.Contains("구역 밖 1칸")) && Slot(4, 1) && v.Warnings.Exists(w => w.StartsWith("줄 5(store chest)") && w.Contains("path 위 2칸"))
                      && Slot(6, 6) && v.Warnings.Exists(w => w.StartsWith("줄 7(store chest)") && w.Contains("줄 6의 앞 통로 위 2칸")) && v.Warnings.Exists(w => w.StartsWith("줄 6(store chest): 앞 칸이 막힌 자리 3칸"))
                      && v.Warnings.Exists(w => w.StartsWith("줄 8(store chest)") && w.Contains("줄 6과 같은 칸(앞 줄이 가짐) 1칸")) && Slot(8, 6) && Slot(8, 5) && v.Slots.Count(s => s.X == 8 && s.Y == 7) == 1 && v.NeedsTurn2,
            $"BASEPLANV3 rows (4.0 B): outside its zone, on a path, on another row's aisle, its own front blocked, an earlier row's tile — laid (or the earlier row keeps it) with a warning — {string.Join(" | ", v.Warnings)}");
        var vr = new BasePlanRow { X0 = 8, Y0 = 7, X1 = 8, Y1 = 5, Front = 'W' };
        var hr = new BasePlanRow { X0 = 2, Y0 = 3, X1 = 4, Y1 = 3, Front = 'N' };
        var er = new BasePlanRow { X0 = 2, Y0 = 3, X1 = 2, Y1 = 5, Front = 'E' };
        var sr = new BasePlanRow { X0 = 4, Y0 = 3, X1 = 2, Y1 = 3, Front = 'S' };
        Program.Check(vr.Tiles().SequenceEqual(new[] { (8, 7), (8, 6), (8, 5) }) && vr.AisleAt(7, 6) && !vr.AisleAt(9, 6) && hr.AisleAt(3, 4) && er.AisleAt(3, 5) && sr.Tiles()[0] == (4, 3) && sr.AisleAt(2, 2)
                      && v.Slots.Find(s => s.X == -10 && s.Y == 7).Use == "make" && v.Slots.Find(s => s.X == 4 && s.Y == 1).Item == "chest" && v.Slots.Find(s => s.X == 4 && s.Y == 1).Use == "",
            "BASEPLANV3 rows: from → to either way, a horizontal row's front N / S and a vertical one's E / W (its aisle the front tile of each); a station slot's use is the row's kind, a chest's none");
        var bad = Check(BasePlanMapTests.Room(), Ans("[" + R("craft", "make", -6, 7, -3, 6, 'S') + "," + R("craft", "make", -6, 7, -4, 7, 'E') + "," + R("craft", "weird", -6, 4, -4, 4, 'N') + "," + "{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-6,3]}" + "]"));
        Program.Check(bad.Warnings.Exists(w => w.StartsWith("줄 1(craft make) 버림: 가로(같은 y)나 세로(같은 x) 한 줄이 아님")) && bad.Warnings.Exists(w => w.StartsWith("줄 2(craft make): front가 줄과 나란함")) && bad.Slots.Count(s => s.Y == 7) == 3
                      && bad.Warnings.Exists(w => w.Contains("kind 'weird'를 모름")) && bad.Warnings.Exists(w => w.StartsWith("줄 4(craft make) 버림: from·to")) && bad.Result == BasePlanVerdict.Kind.Accept,
            "BASEPLANV3 rows: not straight, a kind not known, no from · to — that row left out (A); a front along the row laid with a warning (B)");
    }

    // 2.5: one row kind — a pot cook, a process station smelt, WorkBench · Anvil · Repair make, else station; the game's own reader used
    static void RowKinds()
    {
        string K(string i) => AIBasePlanRules.RowKindByName(i);
        Program.Check(K("Carpenter") == "station" && K("AlchemyTable") == "station" && K("WoodenWorkBench") == "make" && K("Workbench") == "make" && K("SolariteAnvil") == "make" && K("SalvageAndRepairStation") == "make"
                      && K("Furnace") == "smelt" && K("SmelterKiln") == "smelt" && K("CookingPot") == "cook" && K("InventoryChest") == "chest" && K(null) == "station",
            "BASEPLANV3 row kind (2.5): carpentry · alchemy → station; workbench · anvil · repair → make; furnace · smelter → smelt; cooking pot → cook; a chest → chest");
        string plan = BasePlanSources.Placement, judge = BasePlanSources.Judge;
        Program.Check(plan.Contains("AICook.IsPotItem(server, id)") && plan.Contains("AISmelt.IsProcessStation(server, id)") && plan.Contains("AIFacilityRules.RowKindFor(")
                      && judge.Contains("string use = chest ? \"store\" : RowKindOf(item, server);") && Body(plan, "public static string PlaceUse(World server, Entity player, ObjectID item)").Contains("RowKindOf(item.ToString(), server)"),
            "BASEPLANV3 row kind (2.5 · S8): the game's RowKindOf (pot · process · electrical station from the game data via AIFacilityRules.RowKindFor) for the hook's slot order and the facts' 시설 수요 line");
        var input = BasePlanMapTests.Room(); input.ToPlace.Add(("GlassMaker", 1, 1)); input.ToPlace.Add(("Furnace", 1, 1));
        var v = Check(input, Ans("[" + R("craft", "make", -6, 7, -3, 7, 'S') + "," + R("craft", "smelt", -6, 4, -4, 4, 'N') + "]"), new BasePlanAsk { RowKindOf = i => i == "GlassMaker" ? "smelt" : null });
        Program.Check(v.Slots.Find(s => s.X == -6 && s.Y == 4).Item == "GlassMaker" && v.Slots.Find(s => s.X == -5 && s.Y == 4).Item == "Furnace" && v.Slots.Find(s => s.X == -6 && s.Y == 7).Item == "station",
            "BASEPLANV3 ToPlace (2.5): each station to place named on the first free tile of its kind's row (the game's kind first, then by name)");
    }

    static string Body(string src, string head) { int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return ""; int b = src.IndexOf('{', i), d = 0; for (int j = b; j < src.Length; j++) { if (src[j] == '{') d++; else if (src[j] == '}' && --d == 0) return src.Substring(i, j - i + 1); } return src.Substring(i); }

    // 2.2-3: turn 2 for this answer's warnings and cut row tiles only
    static void Turn2When()
    {
        var good = Check(BasePlanMapTests.Room(), Good);
        var oldN2 = BasePlanMapTests.Room(); BasePlanMapTests.Obj(oldN2.Area, "Anvil", "station", -9, -1);
        var vn = Check(oldN2, Ans("[" + R("store", "chest", 6, 7, 8, 7, 'S') + "]", craft: "[[-9,2,-7,3]]"));
        var noFacts = BasePlanMapTests.Room(); noFacts.DigFacts = null;
        var vm = Check(noFacts, Good);
        var cut = Check(BasePlanMapTests.Room(), Ans("[" + R("craft", "make", -12, 7, -8, 7, 'S') + "," + R("store", "chest", 2, 7, 6, 7, 'S') + "]"));
        var mine = Check(BasePlanMapTests.Room(), Ans(BasePlanMapTests.StdRows, craft: "[[-14,2,-2,7]]"));
        Program.Check(!good.NeedsTurn2 && good.Warnings.Count == 0 && vn.Warnings.Exists(w => w.StartsWith("N2: 있던 Anvil")) && vn.Warnings.TrueForAll(w => !vn.Mine(w)) && !vn.NeedsTurn2
                      && vm.Warnings.Count > 0 && !vm.NeedsTurn2 && cut.NeedsTurn2 && cut.Cuts.Count == 2 && mine.NeedsTurn2 && mine.Warnings.Exists(w => w.StartsWith("craft: 창·기지 범위 밖")),
            "BASEPLANV3 turn 2 when (2.2-3): no warning → no turn 2; an old station's N2 (shown as the old object's) or the map's own → no turn 2; a cut row tile or this answer's warning → turn 2");
        // 4.1 N2 (B): this answer's own station row with no chest within 10 tiles — laid, warned as this answer's (turn 2), NearUnmet
        var far = Check(BasePlanMapTests.Room(), Ans("[" + R("craft", "make", -10, 7, -8, 7, 'S') + "," + R("store", "chest", 6, 7, 8, 7, 'S') + "]"));
        string n2 = far.Warnings.Find(w => w.StartsWith("N2: ") && !w.StartsWith("N2: 있던"));
        Program.Check(far.Result == BasePlanVerdict.Kind.Accept && n2 != null && far.Mine(n2) && far.NearUnmet.Count == 3 && far.NeedsTurn2 && far.Slots.Count(s => s.By == "llm" && s.Y == 7 && s.X <= -8) == 3,
            $"BASEPLANV3 N2 (4.1 B): the answer's stations 14+ tiles from its chests are laid, warned as this answer's (turn 2) — {string.Join(" | ", far.Warnings)}");
    }

    // 2.2: the two turns on the runner — a part taken at turn 1, the end's work once (the dig job, its notice, the signal's try), Close
    static void Turns()
    {
        const string dig = "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]";
        string warned = Ans(BasePlanMapTests.StdRows, craft: "[[-14,2,-2,7],[11,-2,12,2]]", digs: dig);   // a cut to the range: a warning of its own
        string fixedAns = Ans(BasePlanMapTests.StdRows, craft: "[[-9,2,-2,7],[11,-2,12,2]]", digs: dig);
        // no warning: Accept once, no second send
        var a = new BasePlanFlowTests.W("llm"); a.B.Look(null, a.Look, a.Now);
        var sa = BasePlanFlowTests.ReadSend(a); a.Pass(5000); a.F.Replied(sa, BasePlanFlowTests.Ok(sa, Good), a.Now);
        var da = a.Tick(); a.B.Done(a.Set, da, a.Look, a.Unix); var after = a.Until(10_000);
        Program.Check(da.Act == JudgeAct.Accept && da.Final && !da.Partial && a.Rec != null && after.Act == JudgeAct.None && !a.B.Pending(AIBasePlanFlow.BasePlan, "base"),
            "BASEPLANV3 turns (2.2-2): no warning of its own → taken whole at once (Accept, final), no turn 2");
        // warned: the part (zones · rows · slots), turn 2 asked with its words after the turn-1 text, confirm → Close → the end's work
        var w = new BasePlanFlowTests.W("llm"); w.B.Look(null, w.Look, w.Now);
        var s1 = BasePlanFlowTests.ReadSend(w); w.Pass(5000); w.F.Replied(s1, BasePlanFlowTests.Ok(s1, warned), w.Now);
        var part = w.Tick(); var r1 = w.B.Done(w.Set, part, w.Look, w.Unix);
        bool partOk = part.Act == JudgeAct.Accept && part.Partial && !part.Final && r1 != null && r1.Rows.Count == 2 && r1.Slots.Count > 0 && r1.Digs.Count == 0 && !w.B.Notices.Exists(n => n.Key.StartsWith("dig:"));
        var t2 = w.Tick();
        string body = t2.Send != null ? AIBasePlanFlow.Body(t2.Send, "w", "TURN1") : "";
        Program.Check(partOk && t2.Act == JudgeAct.Send && t2.Send.What == "review" && body.Contains("TURN1\\n=====\\n[2턴]") && body.Contains("[결과 지도]") && body.Contains("(대상: 이번 답)") && body.Contains("[1턴에 네가 낸 답]"),
            "BASEPLANV3 turns (2.2-4): warned → zones · rows · slots taken at once (no dig job, no notice yet), turn 2 sent next with the result map after the turn-1 text");
        w.Pass(5000); w.F.Replied(t2.Send, BasePlanFlowTests.Ok(t2.Send, "그대로 좋아요 {\"confirm\":true}"), w.Now);
        var close = w.Tick(); var r2 = w.B.Done(w.Set, close, w.Look, w.Unix);
        Program.Check(close.Act == JudgeAct.Close && close.Final && r2 != null && r2.Digs.Count == 1 && w.B.Notices.Count(n => n.Key.StartsWith("dig:")) == 1 && w.B.Notices.Where(n => n.Key.StartsWith("dig:")).All(n => n.NoUpper == "") && r2.Slots.Count == r1.Slots.Count && !w.B.Pending(AIBasePlanFlow.BasePlan, "base") && w.Logged("turn 1 kept"),
            "BASEPLANV3 turns (2.2-5 · 6 · 7): {\"confirm\":true} (read before Check) → Close: turn 1 kept, the dig job and its notice once at the end");
        // fixed at turn 2: Accept, the dig notice once
        var f = new BasePlanFlowTests.W("llm"); f.B.Look(null, f.Look, f.Now);
        var fs1 = BasePlanFlowTests.ReadSend(f); f.Pass(5000); f.F.Replied(fs1, BasePlanFlowTests.Ok(fs1, warned), f.Now); f.B.Done(f.Set, f.Tick(), f.Look, f.Unix);
        var ft2 = f.Tick(); f.Pass(5000); f.F.Replied(ft2.Send, BasePlanFlowTests.Ok(ft2.Send, fixedAns), f.Now);
        var fd = f.Tick(); var fr = f.B.Done(f.Set, fd, f.Look, f.Unix);
        Program.Check(fd.Act == JudgeAct.Accept && fd.Final && fr.Digs.Count == 1 && f.B.Notices.Count(n => n.Key.StartsWith("dig:")) == 1 && fr.Zones.Find(z => z.Id == "craft").Rects.TrueForAll(r => r.x1 >= -9),
            "BASEPLANV3 turns (2.2-5): a fixed answer at turn 2 → Accept (the fixed design), its dig notice once");
        // turn 2 unreadable → Close (no ask again); turn 2 call failed → Close (no stand-in, no retry)
        var u = new BasePlanFlowTests.W("llm"); u.B.Look(null, u.Look, u.Now);
        var us = BasePlanFlowTests.ReadSend(u); u.Pass(5000); u.F.Replied(us, BasePlanFlowTests.Ok(us, warned), u.Now); u.B.Done(u.Set, u.Tick(), u.Look, u.Unix);
        var ut = u.Tick(); u.Pass(5000); u.F.Replied(ut.Send, BasePlanFlowTests.Ok(ut.Send, "모르겠다"), u.Now);
        var uc = u.Tick(); u.B.Done(u.Set, uc, u.Look, u.Unix);
        var e = new BasePlanFlowTests.W("llm"); e.B.Look(null, e.Look, e.Now);
        var es = BasePlanFlowTests.ReadSend(e); e.Pass(5000); e.F.Replied(es, BasePlanFlowTests.Ok(es, warned), e.Now); e.B.Done(e.Set, e.Tick(), e.Look, e.Unix);
        var et = e.Tick(); e.Pass(5000); e.F.Replied(et.Send, BasePlanFlowTests.Err(429, "limit"), e.Now);
        var ec = e.Tick(); e.B.Done(e.Set, ec, e.Look, e.Unix); var eNext = e.Until(5 * 60_000);
        Program.Check(uc.Act == JudgeAct.Close && u.Rec.Digs.Count == 1 && !u.B.Pending(AIBasePlanFlow.BasePlan, "base") && ec.Act == JudgeAct.Close && ec.Final && e.Rec.Digs.Count == 1 && eNext.Act == JudgeAct.None
                      && !e.B.Pending(AIBasePlanFlow.BasePlan, "base") && !e.B.Notices.Exists(n => n.Key.StartsWith("judgefail:")),
            "BASEPLANV3 turns (2.2-5 · 6): turn 2 unreadable → Close (no ask again); turn 2's call failed → Close at once (no stand-in, no retry, no failure notice), turn 1's end work done");
        // the sends of the hour used up: turn 2 not sent → Close (turn 1 kept)
        var c = new BasePlanFlowTests.W("llm");
        for (int i = 0; i < AIBasePlanFlow.HourJudges - 1; i++)
        {
            c.B.Host(c.Rec, c.Look, c.Now, test: true, member: "claude");
            var ts = BasePlanFlowTests.ReadSend(c);
            if (ts != null) { c.Pass(1000); c.F.Replied(ts, BasePlanFlowTests.Ok(ts, Good), c.Now); c.B.Done(c.Set, c.Tick(), c.Look, c.Unix); }
            c.Pass(1000);
        }
        c.Set.Bases.Clear();
        c.Pass(AIBasePlanFlow.AutoGapMs + 1000);
        c.B.Look(null, c.Look, c.Now);
        var cs = BasePlanFlowTests.ReadSend(c);
        if (cs != null) { c.Pass(5000); c.F.Replied(cs, BasePlanFlowTests.Ok(cs, warned), c.Now); }
        var cp = c.Tick(); c.B.Done(c.Set, cp, c.Look, c.Unix);
        var cc = c.Tick(); var crec = c.B.Done(c.Set, cc, c.Look, c.Unix);
        Program.Check(cs != null && cp.Partial && cc.Act == JudgeAct.Close && cc.Why == "2턴 보냄 한도" && crec?.Digs.Count == 1 && c.F.SendsInHour("base_plan", c.Now) == AIBasePlanFlow.HourJudges,
            $"BASEPLANV3 turns (2.1 · 2.2-6): turn 2 past the hour's {AIBasePlanFlow.HourJudges} base_plan sends → Close at once, turn 1 kept (its end work done)");
        // a P3 judgement whose two turns both leave the signal standing → one try
        var p = new BasePlanFlowTests.W("llm");
        p.B.Look(null, p.Look, p.Now); p.B.Done(p.Set, BasePlanFlowTests.Judge(p, Good), p.Look, p.Unix);
        p.Pass(61 * 60_000);
        var big = new[] { SignalNow.Slot("Workbench", 9, 9, true) };
        p.B.Signals(p.Rec, p.Look, big, p.Now, p.Unix);
        var ps = BasePlanFlowTests.ReadSend(p); p.Pass(5000); p.F.Replied(ps, BasePlanFlowTests.Ok(ps, fixedAns), p.Now);
        var pp = p.Tick(); p.B.Done(p.Set, pp, p.Look, p.Unix);
        var sig = p.Rec.Signal("slot:station9x9");
        int triesPart = sig?.Tries ?? -1;
        var pt = p.Tick(); p.Pass(5000); p.F.Replied(pt.Send, BasePlanFlowTests.Ok(pt.Send, fixedAns), p.Now);
        p.B.Done(p.Set, p.Tick(), p.Look, p.Unix);
        sig = p.Rec.Signal("slot:station9x9");
        Program.Check(pp.Partial && triesPart == 0 && sig != null && sig.Tries == 1 && !sig.Judged,
            $"BASEPLANV3 turns (2.2-7): a P3 judgement whose turn 1 and turn 2 both leave the signal standing counts one try ({triesPart} → {sig?.Tries})");
        Program.Check(AIBasePlanRules.Confirm("{\"confirm\":true}") && AIBasePlanRules.Confirm("좋아요\n{\"confirm\": true}") && !AIBasePlanRules.Confirm("{\"confirm\":true,\"zones\":[]}") && !AIBasePlanRules.Confirm("{\"confirm\":false}")
                      && Check(BasePlanMapTests.Room(), "{\"confirm\":true}").Result != BasePlanVerdict.Kind.Accept,
            "BASEPLANV3 confirm (2.2-5): {\"confirm\":true} with no zones is filtered before Check (Check alone would refuse it as C0)");
    }

    // 2.2-8: the turn-1 slots placed before turn 2 is taken stay (seen, placed; a turn-2 row tile on them cut); the holds move over
    static void KeepPlaced()
    {
        const string dig = "[{\"for\":\"craft\",\"rects\":[[11,-2,12,2]]}]";
        string warned = Ans(BasePlanMapTests.StdRows, craft: "[[-14,2,-2,7],[11,-2,12,2]]", digs: dig);
        string other = Ans("[" + R("craft", "make", -7, 7, -3, 7, 'S') + "," + R("store", "chest", 2, 7, 6, 7, 'S') + "]");
        var w = new BasePlanFlowTests.W("llm"); w.B.Look(null, w.Look, w.Now);
        var s1 = BasePlanFlowTests.ReadSend(w); w.Pass(5000); w.F.Replied(s1, BasePlanFlowTests.Ok(s1, warned), w.Now);
        var r1 = w.B.Done(w.Set, w.Tick(), w.Look, w.Unix);
        var placed = r1.Slots.Find(s => s.X == -6 && s.Y == 7); placed.State = BasePlanSlot.Placed; placed.Seen = "WoodenWorkBench"; placed.PlacedBy = "Claude";
        var t2 = w.Tick(); w.Pass(5000); w.F.Replied(t2.Send, BasePlanFlowTests.Ok(t2.Send, other), w.Now);
        var d2 = w.Tick(); var r2 = w.B.Done(w.Set, d2, w.Look, w.Unix);
        var kept = r2?.Slots.Find(s => s.X == -6 && s.Y == 7);
        Program.Check(d2.Act == JudgeAct.Accept && kept != null && kept.By == "seen" && kept.State == BasePlanSlot.Placed && kept.Item == "WoodenWorkBench" && kept.PlacedBy == "Claude"
                      && r2.Slots.Count(s => s.Covers(-6, 7)) == 1 && ((BasePlanVerdict)d2.Verdict).Cuts.Exists(c => c.x == -6 && c.y == 7 && c.why.StartsWith("이미 물건")) && r2.JudgeId == r1.JudgeId,
            "BASEPLANV3 keep (2.2-8): a turn-1 slot placed before turn 2 is taken stays as a seen slot (placed); the turn-2 row tile on it is cut (an object there)");
        var h = new PlanSlotHolds();
        var a = new List<BasePlanSlot> { new BasePlanSlot { Id = "s1", Item = "station", X = -6, Y = 7 }, new BasePlanSlot { Id = "s2", Item = "chest", X = 2, Y = 7 } };
        var b = new List<BasePlanSlot> { new BasePlanSlot { Id = "s5", Item = "station", X = -6, Y = 7 }, new BasePlanSlot { Id = "s6", Item = "station", X = 2, Y = 7 } };
        var c = new List<BasePlanSlot> { new BasePlanSlot { Id = "s1", Item = "station", X = -6, Y = 7 } };
        h.NewDesign(a, 5); h.Hold("s1", "Claude", 0); h.Hold("s2", "Grok", 0);
        h.NewDesign(b, 5);
        string claude = h.HeldBy("Claude", 1), grok = h.HeldBy("Grok", 1);
        h.NewDesign(c, 6);
        Program.Check(claude == "s5" && grok == null && h.HeldBy("Claude", 1) == null,
            "BASEPLANV3 holds (2.2-8): the same judgement's turn 2 moves a hold to the new slot of the same tile and kind (another kind there: let go); another judgement lets every hold go");
    }

    // 2.4-1 (N3): the first design on its way — base_area judging or S4 loading, base_plan pending; not while claude is down, not after
    // two unreadable answers (asked again a minute after); the wait's clock and line a generation
    static void FirstComing()
    {
        var flow = new JudgeFlow(); var ba = AIBaseAreaFlow.BaseArea(); flow.Register(ba);
        var brain = new BasePlanBrain(flow);
        var notReady = new BasePlanLook { On = true, BaseId = "base", AreaOn = true, AreaSource = null };
        bool none0 = brain.FirstComing(null, notReady), loading = brain.FirstComing(null, notReady, true);
        flow.Trigger(ba, "base", 0, 0, JudgeWhy.First, 1000);
        bool area = brain.FirstComing(null, notReady);
        var w = new BasePlanFlowTests.W("llm");
        var x = new BasePlanFlowTests.W("llm");
        bool due = x.B.FirstComing(null, x.Look);
        x.B.Look(null, x.Look, x.Now);
        bool pending = x.B.FirstComing(null, x.Look);
        var xs = BasePlanFlowTests.ReadSend(x); x.F.Replied(xs, BasePlanFlowTests.Err(503, "login"), x.Now); x.B.Done(x.Set, x.Tick(), x.Look, x.Unix);
        bool down = x.B.FirstComing(null, x.Look);
        var here = new BasePlanRecord { BaseId = "base" };
        Program.Check(!none0 && loading && area && due && pending && !down && !w.B.FirstComing(here, w.Look),
            $"BASEPLANV3 first coming (N3): the range not ready and base_area judging or S4 loading → coming; base_plan due or pending → coming; the judge down or a design there → not ({none0} {loading} {area} {due} {pending} {down})");
        // two unreadable answers: the notice, not coming, asked again a minute after (not the 20 min auto gap)
        var u = new BasePlanFlowTests.W("llm"); u.B.Look(null, u.Look, u.Now);
        var end = BasePlanFlowTests.Judge(u, "모르겠다", "아직 모르겠다");
        u.B.Done(u.Set, end, u.Look, u.Unix);
        bool coming = u.B.FirstComing(null, u.Look);
        var early = u.B.Look(null, u.Look, u.Now + 1000);
        u.Now += 30_000; var mid = u.B.Look(null, u.Look, u.Now);
        u.Now += 32_000; var again = u.B.Look(null, u.Look, u.Now);
        Program.Check(end.Act == JudgeAct.StandIn && end.Final && u.B.Notices.Exists(n => n.Key == "judgefail:unreadable" && n.Text == AIBasePlanFlow.UnreadableText) && !coming && early == null && mid == null && again == JudgeTrig.Queued,
            $"BASEPLANV3 first design failed (2.4-6 · 2.1): two unreadable answers → the member says so at once, not coming (deferred), asked again a minute after ({again})");
        string hook = NoComments(Src("AIBasePlanPlace.cs")), plan = BasePlanSources.Placement;
        Program.Check(AIBasePlanSlots.FirstWaitText("WoodenWorkBench") == "기지 배치를 정하는 중이라 1분쯤 기다릴게요. 정해지면 작업대를 그 자리에 놓을게요." && AIBasePlanSlots.FirstWaitMs == 3 * 60_000
                      && hook.Contains("string gk = AIBasePlan.FirstWaitKey();") && hook.Contains("ask.FirstOver = ask.WaitedMs >= AIBasePlanSlots.FirstWaitMs;")
                      && hook.Contains("if (slots == null && _firstSaid.Add(AIBasePlan.FirstWaitKey())) AIPlanner.SayFor(AIAgent.Cur, AIBasePlanSlots.FirstWaitText(item.ToString()));")
                      && Body(plan, "public static string FirstWaitKey()").Contains("_brain.Flow.Gen(AIBasePlanFlow.BasePlan.Name, l.BaseId)") && !Body(plan, "public static string FirstWaitKey()").Contains("GoalRevision"),
            "BASEPLANV3 first wait (N6b): 3 min a world · base point · design generation (not a goal's), its line said once a generation by the first member who waits");
        var b = new BasePlanFlowTests.W("llm");
        b.B.Look(null, new BasePlanLook { On = true, BaseId = "base", AreaOn = true, AreaSource = "llm", AreaRev = 1, InRange = (xx, yy) => true }, b.Now);
        var bd = b.Until(30_000);
        b.F.MapRead(bd.Job, new JudgeMap { CanJudge = false, Why = "기지 지점 구역 없음(S1 지도)" }, b.Now);
        b.B.Look(null, b.Look, b.Now + 1000); b.B.Look(null, b.Look, b.Now + 2000);
        Program.Check(b.B.Notices.Count(n => n.Key == "judgefail:area" && n.Text == AIBasePlanFlow.AreaNeverText) == 1 && !b.B.FirstComing(null, b.Look),
            $"BASEPLANV3 no range (2.4-6): the base range never ready (no base-point zone on the S1 map) — said once, not coming ({bd.Act} {string.Join(" | ", b.B.Notices.Select(n => n.Key))} {b.B.FirstComing(null, b.Look)})");
    }

    // 2.4-5: a base item with no target made ready outside the main base while a design is there (or coming) — deferred, not placed there
    static void ScopeDefer()
    {
        Program.Check(AIBasePlanSlots.Scope(false, false, false, false, false, true) == PlanScope.Defer && AIBasePlanSlots.Scope(false, false, false, false, false, false) == PlanScope.Old
                      && AIBasePlanSlots.Scope(false, false, true, false, false, true) == PlanScope.Hook && AIBasePlanSlots.Scope(true, false, false, false, false, true) == PlanScope.Old
                      && AIBasePlanSlots.Scope(true, true, false, false, false, true) == PlanScope.WalkBack,
            "BASEPLANV3 scope (2.4-5): no target, outside the main base, a design there or coming → Defer; none and none coming → Old; in the base → the hook; a target outside → as before");
        Program.Check(BaseUnifyTests.MainAtOk(out string mainWhy),   // 기지범위-판정-통일: the rule is the shared AIShareBases.MainAt now
            "BASEPLANV3 main base (2.6): the range when there is one (no 20 tiles then), else 20 tiles of the base point — " + mainWhy);
    }

    // 2.4-4: the deferrals — their release by why, the S-slot count, can_do.place by item, the line once a world · slot key
    static void Defers()
    {
        var d = new PlanDefers();
        Func<string, string, bool> busyNo = (id, m) => false, busyYes = (id, m) => true;
        d.Note("Claude", "WoodenWorkBench", 1, 1, "slot:station1x1", PlanPlaceAnswer.NoSlot, 1000);
        d.Note("Claude", "WoodenChest", 1, 1, "", PlanPlaceAnswer.Busy, 1000, new[] { "s4" });
        d.Note("Grok", "Furnace", 1, 1, "slot:station1x1", PlanPlaceAnswer.Outside, 1000);
        bool wb = d.Deferred("Claude", "WoodenWorkBench", 2000, busyYes), fu = d.Deferred("Claude", "Furnace", 2000, busyYes), chest = d.Deferred("Claude", "WoodenChest", 2000, busyYes);
        var keys = d.NoSlotKeys(2000, busyYes);
        bool chestGone = !d.Deferred("Claude", "WoodenChest", 3000, busyNo);
        var back = d.Recheck((item, w, h) => item == "WoodenWorkBench", false);
        bool wbGone = !d.Deferred("Claude", "WoodenWorkBench", 4000, busyNo);
        bool furExpired = d.Deferred("Grok", "Furnace", 1000 + AIBasePlanSlots.DeferMs - 1, busyNo) && !d.Deferred("Grok", "Furnace", 1000 + AIBasePlanSlots.DeferMs, busyNo);
        Program.Check(wb && !fu && chest && keys.SetEquals(new[] { "slot:station1x1" }) && chestGone && back.Count == 1 && wbGone && furExpired,
            "BASEPLANV3 deferrals (N6c · N6a · 20 min): the item deferred alone (another 1×1 station not); a busy one back when its slots' holds end; a no-slot one keeps its key in the S-slot count and is back when a usable slot comes; 20 min at most");
        d.Note("Claude", "WoodenWorkBench", 1, 1, "slot:station1x1", PlanPlaceAnswer.NoSlot, 5000);
        bool say1 = d.Say("slot:station1x1"), say2 = d.Say("slot:station1x1");
        d.Placed("Claude", "WoodenWorkBench");
        bool placedGone = !d.Deferred("Claude", "WoodenWorkBench", 6000, busyNo);
        d.Note("Claude", "WoodenWorkBench", 1, 1, "slot:station1x1", PlanPlaceAnswer.NoSlot, 6000);
        bool say3 = d.Say("slot:station1x1");
        d.Recheck((i, w, h) => false, true);
        bool say4 = d.Say("slot:station1x1");
        Program.Check(say1 && !say2 && placedGone && !say3 && say4 && AIBasePlanSlots.NoSlotText("WoodenWorkBench") == "작업대 놓을 설계 자리가 없어서 기지 설계를 다시 요청했어요. 자리가 생기면 놓을게요.",
            "BASEPLANV3 deferral line (N6d): once a world · slot key (not again on a later deferral), again after a new design; the item placed ends its deferral");
        var slots = new List<BasePlanSlot> { new BasePlanSlot { Id = "s1", Item = "station", X = 0, Y = 5 }, new BasePlanSlot { Id = "s2", Item = "chest", X = 1, Y = 5 } };
        bool free = PlanDefers.Stands(slots, "slot:station1x1", null) == false;
        slots[0].State = BasePlanSlot.Placed;
        bool none = PlanDefers.Stands(slots, "slot:station1x1", null) == true;
        slots.Add(new BasePlanSlot { Id = "s3", Item = "station", X = 3, Y = 9 });
        bool dug = PlanDefers.Stands(slots, "slot:station1x1", new HashSet<(int x, int y)> { (3, 9) }) == null;
        var w = new BasePlanFlowTests.W("llm"); var rec = new BasePlanRecord { BaseId = "base" }; rec.Signals.Add(new BasePlanSignal { Key = "slot:station1x1", N = 3, Judged = true });
        var called = w.B.Signals(rec, w.Look, new[] { SignalNow.Slot("Workbench", 1, 1, false) }, w.Now, w.Unix);
        Program.Check(free && none && dug && called.Count == 0 && rec.Signal("slot:station1x1") == null,
            "BASEPLANV3 S-slot standing (N5): worked out again from the record — a free slot of the size → not standing (the key dropped, no try, no P3); none → standing; only on tiles still dug → left as it is");
        RunDeferralWiringScenes();
    }

    // 원문: AIPlaces.BagPlaceableEntries, AIBaseWidenRun.Members (+SelfFresh/_self), AIBasePlan.SignalLook (+SlotWaited/SlotWaitedByHook/_slotNow)
    // 드라이버: AIBody·AIBasePlanPlace·AIAgent·AIPlayerSpikeMod·DigTodo·Save 스텁 (PlanDefers·BasePlanBrain은 Core 실물)
    static void RunDeferralWiringScenes()
    {
        string bagSrc = RoslynScene.Method("AIPlaces.cs", "AIPlaceGoal", "BagPlaceableEntries", 2);
        string membersSrc = RoslynScene.Method("AIBaseWidenRun.cs", "AIBaseWidenRun", "Members", 2);
        string selfFreshSrc = RoslynScene.Field("AIBaseWidenRun.cs", "AIBaseWidenRun", "SelfFresh");
        string selfDictSrc = RoslynScene.Field("AIBaseWidenRun.cs", "AIBaseWidenRun", "_self");
        string sigLookSrc = RoslynScene.Method("AIBasePlan.Placement.cs", "AIBasePlan", "SignalLook", 4);
        string slotWaitedSrc = RoslynScene.Method("AIBasePlan.Placement.cs", "AIBasePlan", "SlotWaited", 1);
        string slotWaitedHookSrc = RoslynScene.Method("AIBasePlan.Placement.cs", "AIBasePlan", "SlotWaitedByHook", 1);
        string slotNowSrc = RoslynScene.Field("AIBasePlan.Placement.cs", "AIBasePlan", "_slotNow");

        string driver = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace BasePlanDeferSceneNS
{
    public class World { }
    public struct Entity { }
    public enum ObjectID { WoodenWorkBench = 1, InventoryChest = 2 }
    public class Agent { public string Name; public bool Joined = true; }
    public static class AIAgent { public static List<Agent> All = new List<Agent>(); }
    public static class AIPlayerSpikeMod { public static bool IsJoined(Agent a) => a.Joined; }
    public static class AIBody
    {
        public static Dictionary<ObjectID, int> Bag = new Dictionary<ObjectID, int>();
        public static float3 Pos(World w, Entity p) => float3.zero;
        public static int2 TileOf(float3 f) => int2.zero;
        public static Dictionary<ObjectID, int> InventoryCounts(World w, Entity p) => Bag;
    }
    public static class AIBasePlanPlace
    {
        public static int RefreshCalls;
        public static HashSet<ObjectID> DeferredItems = new HashSet<ObjectID>();
        public static Dictionary<string, string> WaitByMember = new Dictionary<string, string>(StringComparer.Ordinal);
        public static Dictionary<string, string> DeferByMember = new Dictionary<string, string>(StringComparer.Ordinal);
        public static HashSet<string> ActiveDeferKeys = new HashSet<string>(StringComparer.Ordinal);
        public static bool InMain(int2 t) => true;
        public static void Refresh(World w, Entity p) { RefreshCalls++; }
        public static bool PlaceStopped(World w, ObjectID id) => false;
        public static bool Deferred(ObjectID id) => DeferredItems.Contains(id);
        public static string WaitKey(string member, bool judgementOnly = false) => WaitByMember.TryGetValue(member, out var k) ? k : """";
        public static bool DefersKey(string member, string key) => DeferByMember.TryGetValue(member, out var k) && k == key;
        public static HashSet<string> DeferKeys() => new HashSet<string>(ActiveDeferKeys, StringComparer.Ordinal);
    }

    public static class AIPlaceGoal
    {
        static bool IsPlaceable(World w, ObjectID id, out string why) { why = null; return true; }
        " + bagSrc + @"
    }

    public static class AIBaseWidenRun
    {
        " + selfFreshSrc + @"
        " + selfDictSrc + @"
        " + membersSrc + @"
        public static List<WidenMember> CallMembers(float now, string key) => Members(now, key);
    }

    public static class AIBasePlan
    {
        public static bool On = true;
        public static HashSet<string> FarmWaiters = new HashSet<string>(StringComparer.Ordinal);
        public static bool FarmWaiting(string name) => FarmWaiters.Contains(name);
        public static BasePlanBrain _brain;
        public static long NowMs = 10_000, UnixSec = 1_700_000_000;
        public static HashSet<(int x, int y)> DigTodoTiles;
        public static int SaveCalls;
        static HashSet<(int x, int y)> DigTodo() => DigTodoTiles;
        static SignalNow FarmSignal(World server, BasePlanRecord rec) => null;
        static void Log(string msg) { }
        static void Save(string path) { SaveCalls++; }
        " + slotNowSrc + @"
        " + sigLookSrc + @"
        " + slotWaitedSrc + @"
        " + slotWaitedHookSrc + @"
        public static void CallSignalLook(BasePlanRecord rec, BasePlanLook l, string only) => SignalLook(null, rec, l, only);
        public static bool TryGetSlotNow(string k, out bool v) => _slotNow.TryGetValue(k, out v);
        public static void ClearSlotNow() => _slotNow.Clear();
    }

    public static class Harness
    {
        public static bool Run(out string detail)
        {
            // 1. BagPlaceableEntries: Refresh called, deferred item excluded, non-deferred included (positive control)
            AIBody.Bag = new Dictionary<ObjectID, int> { [ObjectID.WoodenWorkBench] = 1, [ObjectID.InventoryChest] = 2 };
            AIBasePlanPlace.DeferredItems = new HashSet<ObjectID> { ObjectID.WoodenWorkBench };
            AIBasePlanPlace.RefreshCalls = 0;
            var entries = AIPlaceGoal.BagPlaceableEntries(null, default(Entity));
            if (AIBasePlanPlace.RefreshCalls != 1 || entries.Count != 1 || entries[0].id != ObjectID.InventoryChest || entries[0].count != 2)
            {
                detail = $""BagPlaceableEntries failed: refresh={AIBasePlanPlace.RefreshCalls} count={entries.Count}"";
                return false;
            }
            AIBasePlanPlace.DeferredItems.Clear();
            var entriesPos = AIPlaceGoal.BagPlaceableEntries(null, default(Entity));
            if (entriesPos.Count != 2) { detail = $""BagPlaceableEntries positive control failed: count={entriesPos.Count}""; return false; }

            // 2. AIBaseWidenRun.Members: WaitKey==key, DefersKey==true, unrelated false, FarmKey branch
            AIAgent.All = new List<Agent> { new Agent { Name = ""A"" }, new Agent { Name = ""B"" }, new Agent { Name = ""C"" } };
            AIBasePlanPlace.WaitByMember = new Dictionary<string, string> { [""A""] = ""slot:station1x1"" };
            AIBasePlanPlace.DeferByMember = new Dictionary<string, string> { [""B""] = ""slot:station1x1"" };
            AIBasePlan.FarmWaiters = new HashSet<string> { ""C"" };
            var mSlot = AIBaseWidenRun.CallMembers(10f, ""slot:station1x1"");
            var mFarm = AIBaseWidenRun.CallMembers(10f, AIBaseWiden.FarmKey);
            bool slotOk = mSlot.Count == 3 && mSlot[0].Waiting && mSlot[1].Waiting && !mSlot[2].Waiting;
            bool farmOk = mFarm.Count == 3 && !mFarm[0].Waiting && !mFarm[1].Waiting && mFarm[2].Waiting;
            if (!slotOk || !farmOk) { detail = $""Members failed: slotOk={slotOk} farmOk={farmOk}""; return false; }

            // 3. AIBasePlan.SignalLook: PlanDefers.Stands false (free slot -> removed), true (none -> kept), null (dug -> unchanged)
            AIBasePlan.ClearSlotNow();
            AIBasePlanPlace.WaitByMember.Clear();
            AIBasePlanPlace.ActiveDeferKeys = new HashSet<string> { ""slot:station1x1"" };
            AIBasePlan._brain = new BasePlanBrain(new JudgeFlow());
            var look = new BasePlanLook { X = 0, Y = 0 };
            var rec = new BasePlanRecord { BaseId = ""base"" };
            rec.Slots.Add(new BasePlanSlot { Id = ""s1"", Item = ""station"", X = 0, Y = 5, State = BasePlanSlot.Placed });
            AIBasePlan.DigTodoTiles = null;
            // (a) no free slot -> Stands == true -> _slotNow has true
            AIBasePlan.CallSignalLook(rec, look, null);
            bool standsTrue = AIBasePlan.TryGetSlotNow(""slot:station1x1"", out bool vTrue) && vTrue;
            // (b) free slot only on dug tiles -> Stands == null -> _slotNow unchanged (stays true)
            rec.Slots.Add(new BasePlanSlot { Id = ""s2"", Item = ""station"", X = 3, Y = 9, State = BasePlanSlot.Free });
            AIBasePlan.DigTodoTiles = new HashSet<(int x, int y)> { (3, 9) };
            AIBasePlan.CallSignalLook(rec, look, null);
            bool standsNull = AIBasePlan.TryGetSlotNow(""slot:station1x1"", out bool vNull) && vNull;
            // (c) free slot not being dug -> Stands == false -> removed from _slotNow
            AIBasePlan.DigTodoTiles = null;
            AIBasePlan.CallSignalLook(rec, look, null);
            bool standsFalse = !AIBasePlan.TryGetSlotNow(""slot:station1x1"", out _);
            if (!standsTrue || !standsNull || !standsFalse)
            {
                detail = $""SignalLook failed: true={standsTrue} null={standsNull} false={standsFalse}"";
                return false;
            }

            detail = ""BagPlaceableEntries(1/2), Members(slot+farm), SignalLook(true->null->false)"";
            return true;
        }
    }
}
";
        var asm = RoslynScene.Compile("BasePlanDeferScene", driver);
        var mi = asm.GetType("BasePlanDeferSceneNS.Harness").GetMethod("Run", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        var args = new object[] { null };
        bool ok = (bool)mi.Invoke(null, args);
        Program.Check(ok, $"BASEPLANV3 deferral scenes: BagPlaceableEntries · Members · SignalLook ({args[0]})");
    }

    // 검수 중요 1 · 2 (A안): when a deferral ends — by behaviour, with the hook's own usable rule (a free slot of the kind and size, Ordered)
    static void DefersRelease()
    {
        Func<string, string, bool> busyNo = (id, m) => false;
        const string Wb = "WoodenWorkBench", Key = "slot:station1x1";
        Func<string, int, int, bool> UsableIn(List<BasePlanSlot> l) => (item, w, h) => AIBasePlanSlots.Ordered(l, item, w, h, null, 0, null).Count > 0;
        List<BasePlanSlot> Design(string state) => new List<BasePlanSlot> { new BasePlanSlot { Id = "s1", Item = "station", X = 0, Y = 5, State = state }, new BasePlanSlot { Id = "s2", Item = "chest", X = 1, Y = 5 } };

        // (a) deferred with no design → a design taken (the slots list seen by can_do / the hook) → back; the same list again changes nothing
        var d = new PlanDefers();
        d.Note("Claude", Wb, 1, 1, Key, PlanPlaceAnswer.NoDesign, 1000);
        bool noneYet = d.Design(null, UsableIn(null)).Count == 0 && d.Deferred("Claude", Wb, 2000, busyNo);
        var first = Design(BasePlanSlot.Free);
        var backA = d.Design(first, UsableIn(first));
        bool aBack = backA.Count == 1 && backA[0].Item == Wb && !d.Deferred("Claude", Wb, 3000, busyNo);
        d.Note("Claude", Wb, 1, 1, Key, PlanPlaceAnswer.NoSlot, 3000);
        bool said = d.Say(Key);
        bool same = d.Design(first, UsableIn(first)).Count == 0 && d.Deferred("Claude", Wb, 4000, busyNo) && !d.Say(Key);
        var second = Design(BasePlanSlot.Free);
        bool newList = d.Design(second, UsableIn(second)).Count == 1 && !d.Deferred("Claude", Wb, 5000, busyNo);
        Program.Check(noneYet && aBack && said && same && newList,
            "BASEPLANV3 deferral (검수 중요 1 a): a design taken → the deferred item is back at the next can_do (Deferred false); the same slots list seen again → nothing rechecked (the line not said again); another list → rechecked");

        // (b) no slot of the size (the one there placed) → its object gone, the slot free again (SlotChanged freed → Recheck) → back
        d = new PlanDefers();
        var placed = Design(BasePlanSlot.Placed);
        d.Design(placed, UsableIn(placed));
        d.Note("Claude", Wb, 1, 1, Key, PlanPlaceAnswer.NoSlot, 1000);
        bool stays = d.Recheck(UsableIn(placed), false).Count == 0 && d.Deferred("Claude", Wb, 2000, busyNo);
        placed[0].State = BasePlanSlot.Free;
        bool sameList = d.Design(placed, UsableIn(placed)).Count == 0 && d.Deferred("Claude", Wb, 2500, busyNo);   // the list is the same object: only the freed recheck sees it
        bool bBack = d.Recheck(UsableIn(placed), false).Count == 1 && !d.Deferred("Claude", Wb, 3000, busyNo);
        var dug = Design(BasePlanSlot.Free);
        d.Note("Claude", Wb, 1, 1, Key, PlanPlaceAnswer.Digging, 3000);
        bool digStays = d.Recheck((item, w, h) => AIBasePlanSlots.Ordered(dug, item, w, h, null, 0, null, dig: new HashSet<(int x, int y)> { (0, 5) }).Count > 0, false).Count == 0 && d.Deferred("Claude", Wb, 3500, busyNo);
        bool digBack = d.Recheck(UsableIn(dug), false).Count == 1 && !d.Deferred("Claude", Wb, 4000, busyNo);
        Program.Check(stays && sameList && bBack && digStays && digBack,
            "BASEPLANV3 deferral (검수 중요 1 b): no slot → the slot free again (freed recheck) → back; a slot on a tile still dug keeps it deferred, the dig done → back");

        // (c) outside the main base → a slot there or a new design does not end it (the member still out there); the member in the main base → back
        d = new PlanDefers();
        var ok = Design(BasePlanSlot.Free);
        d.Note("Grok", Wb, 1, 1, Key, PlanPlaceAnswer.Outside, 1000);
        d.Note("Claude", Wb, 1, 1, Key, PlanPlaceAnswer.Outside, 1000);
        bool outStays = d.Design(ok, UsableIn(ok)).Count == 0 && d.Recheck(UsableIn(ok), false).Count == 0 && d.Deferred("Grok", Wb, 2000, busyNo);
        bool otherIn = d.Entered("Claude").Count == 1 && d.Deferred("Grok", Wb, 2000, busyNo) && !d.Deferred("Claude", Wb, 2000, busyNo);
        bool cBack = d.Entered("Grok").Count == 1 && !d.Deferred("Grok", Wb, 2000, busyNo) && d.Entered("Grok").Count == 0;
        d.Note("Grok", Wb, 1, 1, Key, PlanPlaceAnswer.NoSlot, 2000);
        bool noSlotKept = d.Entered("Grok").Count == 0 && d.Deferred("Grok", Wb, 2500, busyNo);   // only outside ones end by coming in
        Program.Check(outStays && otherIn && cBack && noSlotKept,
            "BASEPLANV3 deferral (검수 중요 1 c): an outside deferral is not ended by a slot or a new design; the member itself in the main base → back (another member's coming in does not); a no-slot one is not ended by coming in");

        // (d) A안: while an outside deferral of the workbench lasts, the crafts made by placing it leave the member's crafts outside the main
        // base (the craft check's rule); in the base they are there again, and after it ended (the member came in) too
        d = new PlanDefers();
        d.Note("Grok", Wb, 1, 1, Key, PlanPlaceAnswer.Outside, 1000);
        var crafts = new List<(string item, string station)> { ("WoodenPickaxe", Wb), ("Torch", ""), ("CopperBar", "Furnace") };
        List<string> Open(string member, bool memberIn, long now) => crafts.FindAll(c => !d.HoldsCraft(member, c.station, memberIn, now, busyNo)).ConvertAll(c => c.item);
        var outside = Open("Grok", false, 2000);
        var inside = Open("Grok", true, 2000);
        var other = Open("Claude", false, 2000);
        bool any = d.AnyOutside("Grok", 2000, busyNo) && !d.AnyOutside("Claude", 2000, busyNo);
        d.Note("Claude", Wb, 1, 1, Key, PlanPlaceAnswer.NoSlot, 2000);
        bool noSlotNoHold = Open("Claude", false, 2500).Count == 3;   // a no-slot deferral holds no craft (only the outside one does)
        d.Entered("Grok");
        var after = Open("Grok", false, 3000);
        d.Note("Grok", Wb, 1, 1, Key, PlanPlaceAnswer.Outside, 3000);
        bool expired = Open("Grok", false, 3000 + AIBasePlanSlots.DeferMs).Count == 3;
        string why = PlanDefers.CraftHeldText("WoodenPickaxe", Wb), outWhy = AIBasePlanSlots.OutsideWhy(Wb);
        Program.Check(outside.SequenceEqual(new[] { "Torch", "CopperBar" }) && inside.Count == 3 && other.Count == 3 && any && noSlotNoHold && after.Count == 3 && expired
                      && why.Contains("본 기지에 돌아가면") && outWhy.Contains("본 기지 밖이라 여기에는 놓지 않음") && outWhy.Contains("본 기지에 돌아가면 기지 설계 자리에 놓음") && !outWhy.Contains("기지로 돌아가 놓음")
                      && why.Contains("여기에 놓으려면 place로 자리를 정함") && outWhy.Contains("여기에 놓으려면 place로 자리를 정함"),
            "BASEPLANV3 outside hold (검수 중요 2, A안): an outside-deferred workbench takes the crafts made by placing it out of the member's crafts outside the main base (not another member's, not other stations'); in the base they are back, and after the deferral ends or its 20 min; the why says it is placed when the member is back in the main base");
    }

    // 사용자 결정 2026-11-22 "초반에는 확장 없이 설계하게 하자": the main base's first design — no digs in the asking, its digs not taken (turn 2
    // too), a row on a wall cut (the cut warning asks turn 2); a widening design after it digs as before
    static void FirstNoDig()
    {
        BasePlanInput Input(bool first)
        {
            var i = BasePlanMapTests.Room(); i.ForMainBase = true; i.DigFacts = BasePlanMapTests.Ready();
            BasePlanMapTests.Fill(i.Area, 20, -5, 30, 5, '.');
            if (!first) { i.Signal = "farm"; i.Previous = new BasePlanRecord { BaseId = "base" }; }
            i.FirstDesign = AIBasePlanFlow.FirstDesign(i);
            return i;
        }
        var fi = Input(true); var li = Input(false);
        var withPrev = BasePlanMapTests.Room(); withPrev.ForMainBase = true; withPrev.Previous = new BasePlanRecord { BaseId = "base" };
        var notMain = BasePlanMapTests.Room();
        bool rule = fi.FirstDesign && !li.FirstDesign && !AIBasePlanFlow.FirstDesign(withPrev) && !AIBasePlanFlow.FirstDesign(notMain);
        var fg = AIBasePlanMap.Build(fi); var lg = AIBasePlanMap.Build(li);
        string fp = AIBasePlanMap.Prompt(fg), lp = AIBasePlanMap.Prompt(lg);
        bool askFirst = !fp.Contains("- digs:") && !fp.Contains("\"digs\"") && fp.Contains(AIBasePlanMap.FirstDesignFact.TrimEnd('\n')) && !fp.Contains("- 캐기:") && !fp.Contains("캐도 되는") && Scan(fp).Count == 0;
        bool askLater = lp.Contains(AIBasePlanMap.DigsForm.TrimEnd('\n')) && lp.Contains("\"digs\":[]") && lp.Contains("- 캐기:") && !lp.Contains(AIBasePlanMap.FirstDesignFact.TrimEnd('\n'))
                        && AIBasePlanMap.InputHash(fg) != AIBasePlanMap.InputHash(AIBasePlanMap.Build(NotFirst()));
        BasePlanInput NotFirst() { var x = Input(true); x.FirstDesign = false; return x; }
        Program.Check(rule && askFirst && askLater,
            "BASEPLANV3 first design (사용자 결정 11-22): the main base with no design before and no signal is a first design; its asking has no digs line nor digs in the example, the open-tiles-only fact instead (no must word); a widening's asking has digs as before; the flag is in the input hash");

        // the answer: a farm dug east through the wall, a chest row on the wall
        string answer = Ans("[{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[12,0],\"to\":[15,0],\"front\":\"N\"}]", store: "[[2,2,9,7],[12,-1,15,1]]", farm: "[[-9,-7,9,-3],[11,-3,19,3]]",
            digs: "[{\"for\":\"farm1\",\"rects\":[[11,-3,19,3]],\"user_walls\":false}]");
        var fv = AIBasePlanRules.Check(fg, answer);
        var f2 = AIBasePlanRules.Check(fg, answer, new BasePlanAsk { Asked = AIBasePlanRules.AskMax });   // turn 2 reads the same input
        var lv = AIBasePlanRules.Check(lg, answer);
        string t2 = AIBasePlanMap.Turn2Text(fg, fv, answer);
        bool firstTaken = fv.Result == BasePlanVerdict.Kind.Accept && fv.DigTiles == 0 && fv.Digs.Count == 0 && fv.Warnings.Exists(w => w.StartsWith("digs 1개 버림: 이번 설계는 지금 열린 칸만 씀"))
                          && fv.Cuts.Exists(c => c.x >= 12 && c.x <= 15 && c.y == 0) && fv.NeedsTurn2 && !fv.DigOff && Scan(t2).Count == 0;
        bool turn2 = f2.Result == BasePlanVerdict.Kind.Accept && f2.DigTiles == 0 && f2.Cuts.Count > 0;
        bool laterDug = lv.Result == BasePlanVerdict.Kind.Accept && lv.DigTiles > 0 && !lv.Warnings.Exists(w => w.Contains("이번 설계는 지금 열린 칸만"));
        Program.Check(firstTaken && turn2 && laterDug,
            $"BASEPLANV3 first design (사용자 결정 11-22): its digs not taken (warned), the chest row on the wall cut → turn 2 asked (no must word), turn 2 digs nothing either; a widening's digs dug as before ({lv.DigTiles} tiles; first cuts {fv.Cuts.Count})");
    }

    // 2.1: bridge < mod request < runner — base_plan 240 < 260 < 280 s, the other kinds 150 < 160 < 180 s
    static void Times()
    {
        var bp = AIBasePlanFlow.BasePlan; var ba = AIBaseAreaFlow.BaseArea();
        string judge = BasePlanSources.Judge;
        Program.Check(AIBasePlanFlow.BasePlanBridgeSec == 240 && AIBasePlanFlow.BasePlanRequestSec == 260 && bp.LostMs == 280_000 && ba.LostMs == JudgeFlow.LostMs && JudgeFlow.LostMs == 180_000
                      && AIBasePlanFlow.FarmPlan.LostMs == AIBasePlanFlow.BasePlanLostMs && judge.Contains("_req.timeout = (d.Send.Kind == AIBasePlanFlow.BasePlan.Name || d.Send.Kind == AIBasePlanFlow.FarmPlan.Name) ? (int)AIBasePlanFlow.BasePlanRequestSec : 160;")
                      && bp.RetryMs.SequenceEqual(new[] { 60_000L, 60_000L, 120_000L, 300_000L }) && bp.RetryForever && bp.HourSends == 50 && AIBasePlanFlow.HourJudges == 50 && JudgeFlow.HourCalls == 50 && AIBasePlanFlow.DownRetryMs == 60_000,
            "BASEPLANV3 times (2.1): base_plan and farm_plan 240 < 260 < 280 s (the runner's lost by its kind), base_area 150 < 160 < 180 s; base_plan retried 1 → 1 → 2 → 5 min, 50 sends an hour");
        var w = new BasePlanFlowTests.W("llm"); w.B.Look(null, w.Look, w.Now);
        var s = BasePlanFlowTests.ReadSend(w);
        w.Pass(200_000); w.Tick(); bool alive = w.F.InFlight == s;
        w.Pass(81_000); w.Tick(); bool lost = w.F.InFlight == null && w.Logged("lost #");
        Program.Check(alive && lost, "BASEPLANV3 times: a base_plan send unanswered for 200 s is still on its way; past 280 s lost (a failed call)");
    }

    // 3.4: information only — the word scan over turn 1 · turn 2 · the ask again (the [사실] frame included; the legend, maps and the
    // space table left out), the sentences of game facts allowed by name
    static readonly string[] Banned = { "않는다", "말고", "금지", "꼭", "반드시", "해야", "마라", "확보" };
    static readonly string[] Allowed =
    {
        "시설·상자 자리는 땅(. , g)·깐 바닥(=) 칸에 생긴다. 기지 지점과 그 4방, 일군 땅(d p)·물·용암·레일·스폰 받침(N)·벽·물체 칸에는 생기지 않는다.",
        "괭이질은 둘레 칸까지 한 번에 눌러 그 안의 레일·깐 바닥을 캐내므로, 레일(r)·깐 바닥(=)에서 2칸 안 칸은 스크립트가 일구지 않는다.",
        "H·S·f는 캐지지 않는다.",
        "?·지도 끝, 기지 밖 바닥·물건·밭과 맞닿은 한 겹, 레일 옆·물·용암 옆 벽, 문·레일·깐 바닥·물체는 캐지지 않는다.",
        "바깥 열린 칸·?·지도 끝과 맞닿은 한 겹, 레일 옆·물·용암 옆 벽, 문·레일·깐 바닥·물체는 캐지지 않는다.",
        "'옮길 수 없음'이 붙은 물건은 옮겨지지 않는다.",
        "- 이번에는 캐지 않는다(digs는 읽지 않는다).",
        "- 이미 있는 물건은 옮겨지지 않는다.",
        "- keep: 앞 설계를 그대로 쓸 때 true(이번 답의 다른 칸은 쓰지 않는다).",
    };
    static readonly string[] SkipHeads = { "[지도]", "[결과 지도]", "[넓힐 쪽 띠]", "[공간 표]", "[1턴에 네가 낸 답]" };
    internal static List<string> Scan(string text)
    {
        var bad = new List<string>();
        bool skip = false;
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("[범례]") || line.StartsWith("[재료 벽]") || line.StartsWith("[결과 지도 범례]") || line.StartsWith("               빈 땅")) continue;
            if (Array.Exists(SkipHeads, h => line.StartsWith(h))) { skip = true; continue; }
            if (skip) { if (line.StartsWith("[") || line.StartsWith("=====") || line.StartsWith("그대로면")) skip = false; else continue; }
            string rest = line;
            foreach (var a in Allowed) rest = rest.Replace(a.StartsWith("- ") ? a.Substring(2) : a, "");
            foreach (var w in Banned) if (rest.Contains(w)) { bad.Add($"{w}: {line}"); break; }
        }
        return bad;
    }

    // a read with every fact line a design can have: things to place, demand, field facilities, a design before with rows, a farm plan,
    // host notes, the move switch with objects, a widen signal
    static BasePlanInput RoomAll()
    {
        var i = BasePlanMapTests.Room(); i.ForMainBase = true; i.Move = true; i.Now = 1794800000; i.Signal = "farm"; i.Redesign = true;
        i.ToPlace.Add(("Furnace", 1, 1)); i.FacilityDemand.Add("Furnace smelt (Claude 가방)"); i.TemporaryFacilities.Add("WoodenWorkBench (30,30) Claude");
        i.FarmLines.Add("밭 계획 합계 24칸: HeartBerrySeed 24칸 (심는 바닥: 일군 Dirt)"); i.HostNotes.Add("동쪽에 밭");
        BasePlanMapTests.Obj(i.Area, "WoodenChest", "chest", 9, 5); BasePlanMapTests.Obj(i.Area, "Anvil", "station", -9, -1);
        i.Ledger = new AIPlacedObjects();
        i.Previous = new BasePlanRecord { BaseId = "base" };
        var z = new BasePlanZone { Id = "craft", Kind = "craft" }; z.Rects.Add((-9, 2, -2, 7)); i.Previous.Zones.Add(z);
        i.Previous.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -3, Y1 = 7, Front = 'S' });
        return i;
    }
    static void Prompt()
    {
        var full = RoomAll();
        var g = AIBasePlanMap.Build(full);
        string p1 = AIBasePlanMap.Prompt(g);
        var v = AIBasePlanRules.Check(g, Ans("[" + R("craft", "make", -12, 7, -8, 7, 'S') + "]", craft: "[[-14,2,-2,7]]"));
        string p2 = AIBasePlanMap.Turn2Text(g, v, "{\"zones\":[]}");
        string retry = AIBasePlanRules.RetryText("JSON 객체가 아님");
        var noDig = RoomAll(); noDig.NoDig = true; noDig.Move = false;
        string p3 = AIBasePlanMap.Prompt(AIBasePlanMap.Build(noDig));
        var bad = Scan(p1).Concat(Scan(p2)).Concat(Scan(retry)).Concat(Scan(p3)).ToList();
        Program.Check(bad.Count == 0 && p1.Contains("[사실]") && p1.Contains("[상황]") && p1.Contains("앞 설계 줄: ") && p2.Contains("[경고]") && p3.Contains("- 이번에는 캐지 않는다(digs는 읽지 않는다)."),
            $"BASEPLANV3 prompt (3.4 S5): no must / must-not word in turn 1, turn 2, the ask again (the [사실] frame too; the legend, the maps and the space table left out) — {string.Join(" | ", bad)}");
        Program.Check(retry == "[앞 답을 읽지 못함: JSON 객체가 아님] [답 형식]대로 JSON 하나만 쓴다." && AIBasePlanMap.PromptRev == 4
                      && !p1.Contains("4개까지") && !p1.Contains("80칸까지") && !p1.Contains("3개까지") && !p1.Contains("꼭 둘") && !p1.Contains("20칸 안") && !p1.Contains("쓰기 편하게")
                      && p1.Contains(AIBasePlanMap.NearFact) && p3.Contains(AIBasePlanMap.NearFact) && p1.Contains("캘 칸이 많을수록 공사가 오래 걸린다(80칸에 약 10분).") && p1.Contains("10칸 안에 있는 상자의 재료를 쓸 수 있다."),
            "BASEPLANV3 prompt (3.2 · 3.3 · 3.4): rev 4; the ask again in words of the answer form only; no 4 rects, 80 tiles, 3 moves, must zones, store 20 or 'easy to use' line; the used-together line always; the dig time and the 10-tile chest as facts");
        var first = BasePlanMapTests.Room(); first.Signal = SignalNow.FirstFarmKey;
        var ff = AIBasePlanMap.Facts(AIBasePlanMap.Build(first));
        Program.Check(ff.Contains("넓힐 까닭: 씨앗을 처음 심을 수 있는 밭이 아직 없음.") && !string.Join("\n", ff).Contains("확보"),
            "BASEPLANV3 facts (3.4): the first field's widen reason as a fact (no '먼저 확보')");
    }

    // 5 · 3.1-7: the space table in the prompt (the text words, no door share for F) and the result map of turn 2
    static void Space()
    {
        string dir = Path.Combine(Repo.Root, "Tools", "vision-sim", "cases", "real-1122-first");
        bool read = AreaInput.TryRead(File.ReadAllText(Path.Combine(dir, "area-input.json")), out var a, out _);
        var input = new BasePlanInput { Area = a, Members = 4, DigFacts = BasePlanMapTests.Ready() };
        var g = AIBasePlanMap.Build(input);
        var sp = AIBasePlanSpace.Read(g);
        string t = sp.Table();
        Program.Check(read && t.StartsWith("[공간 표] 좌표는 월드 칸 좌표다.\n열린 공간(R):") && t.Contains("벽면 줄(L, 등 뒤가 벽이고 앞이 열린 곧은 칸 줄):") && sp.Rooms.Count > 0 && AIBasePlanMap.Prompt(g).EndsWith(t),
            "BASEPLANV3 space table (5 · 3.1-7): read from the map, the text words (no picture), at the end of the turn-1 text");
        var room = BasePlanMapTests.Room(); BasePlanMapTests.Obj(room.Area, "WoodDoor", "door", -10, -5);
        var rs = AIBasePlanSpace.Read(AIBasePlanMap.Build(room));
        Program.Check(rs.Farms.Exists(f => f.X0 <= -9 && f.Y1 >= -5 && f.Y0 <= -5), "BASEPLANV3 space table (3.4): a farm flat beside a door (no door share in F)");
        var gm = AIBasePlanMap.Build(BasePlanMapTests.Room());
        var v = AIBasePlanRules.Check(gm, Ans("[" + R("craft", "make", -12, 7, -8, 7, 'S') + "," + R("store", "chest", 2, 7, 6, 7, 'S') + "]"));
        string map = AIBasePlanMap.ResultMap(gm, v);
        char At(int x, int y) { var line = map.Split('\n').FirstOrDefault(l => l.StartsWith(y.ToString().PadLeft(5) + " ")); return line == null ? '\0' : line[6 + x - gm.Main.x0]; }
        Program.Check(At(-12, 7) == 'X' && At(-10, 7) == 'M' && At(-10, 6) == ':' && At(2, 7) == 'V' && At(2, 6) == ':' && At(-5, 4) == '+' && At(5, 4) == '&' && At(0, -5) == '"' && At(5, 0) == '_',
            "BASEPLANV3 result map (2.2): the turn-1 answer laid on the map — M · V slots, ':' aisles, X cut row tiles, + & \" _ zones on free ground");
    }

    // 2.7: an older record — '?' read as an open chest slot, no rows written when none; rows round trip
    static void OldRecord()
    {
        string old = "{\"v\":1,\"bases\":[{\"base\":{\"id\":\"base\",\"x\":0,\"y\":0},\"zones\":[],\"slots\":[{\"id\":\"s2\",\"item\":\"chest\",\"x\":1,\"y\":1,\"use\":\"?\",\"pair\":\"s1\"}]}]}";
        bool okRead = AIBasePlanSet.TryRead(old, out var set) == AIBasePlanSet.ReadResult.Ok;
        var r = set.Find("base");
        string w0 = set.Write();
        r.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -3, Y1 = 7, Front = 'S' });
        string w1 = set.Write();
        AIBasePlanSet.TryRead(w1, out var back);
        var row = back.Find("base").Rows.Single();
        Program.Check(okRead && r.Slots[0].Use == "" && r.Rows.Count == 1 && !w0.Contains("\"rows\"") && w1.Contains("\"rows\":[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-6,7],\"to\":[-3,7],\"front\":\"S\"}]")
                      && row.Kind == "make" && row.X1 == -3 && row.Front == 'S' && back.Find("base").KeepsOpen(-5, 6) && !back.Find("base").KeepsOpen(-5, 5),
            "BASEPLANV3 record (2.7): an older '?' chest slot read as an open chest slot; rows written only when there are (round trip); a row's aisle kept open (G5)");
    }

    // 2.7 (J9 · S7): keep:true — the design before as it is; none before → asked again (the fact said)
    static void Keep()
    {
        var input = BasePlanMapTests.Room();
        var prev = new BasePlanRecord { BaseId = "base" };
        var z = new BasePlanZone { Id = "craft", Kind = "craft" }; z.Rects.Add((-9, 2, -2, 7)); z.Inside = AIBasePlanRules.ToRuns(new[] { (-9, 2), (-8, 2) }); prev.Zones.Add(z);
        prev.Slots.Add(new BasePlanSlot { Id = "s1", Item = "WoodenWorkBench", X = -6, Y = 7, State = BasePlanSlot.Placed, By = "llm", Use = "make" });
        prev.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -3, Y1 = 7, Front = 'S' });
        input.Previous = prev;
        var v = Check(input, "{\"zones\":[{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]}],\"rows\":[],\"keep\":true,\"why\":\"그대로\"}");
        var none = Check(BasePlanMapTests.Room(), "{\"zones\":[],\"keep\":true,\"why\":\"그대로\"}");
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Keep && v.Zones.Count == 1 && v.Zones[0].Id == "craft" && v.ZoneTiles["craft"].Count == 2 && v.Slots.Single().State == BasePlanSlot.Placed && v.Rows.Count == 1
                      && none.Result == BasePlanVerdict.Kind.AskAgain && none.Error == "keep:true인데 앞 설계가 없다" && none.RetryNote.Contains("앞 설계가 없다"),
            "BASEPLANV3 keep (2.7): keep:true takes the design before as it is (its zones, slots with their state, rows; the answer's zones not used); none before → asked again saying so");
    }

    // C9b (B, conditional): a station / chest to place with no free row tile of its kind, a farm plan with no farm zone — warned; else nothing
    static void MustZones()
    {
        var s = BasePlanMapTests.Room(); s.ToPlace.Add(("WoodenWorkBench", 1, 1)); s.ToPlace.Add(("InventoryChest", 1, 1));
        var v = Check(s, Ans("[]"));
        var ok = Check(s, Ans("[" + R("craft", "make", -6, 7, -3, 7, 'S') + "," + R("store", "chest", 2, 7, 6, 7, 'S') + "]"));
        var plain = Check(BasePlanMapTests.Room(), Ans("[]", farm: "[[-9,-7,-8,-6]]"));
        Program.Check(v.Warnings.Contains("놓을 시설이 있는데 시설을 놓을 빈 자리(줄·slots)가 없음") && v.Warnings.Contains("놓을 상자가 있는데 상자를 놓을 빈 자리(줄·slots)가 없음") && v.Result == BasePlanVerdict.Kind.Accept
                      && !ok.Warnings.Exists(w => w.StartsWith("놓을 ")) && ok.Slots.Exists(x => x.Item == "WoodenWorkBench") && ok.Slots.Exists(x => x.Item == "InventoryChest") && !plain.Warnings.Exists(w => w.StartsWith("놓을 ") || w.Contains("farm 구역이 없음")),
            "BASEPLANV3 C9b (B, conditional): things to place with no free row tile of their kind → warned (taken); with rows → named on them; nothing to place → no must-zone warning");
    }

    // C4b: the farm room counts no tile within 2 of rail or laid floor (the check's S-farm and the game's fit)
    static void FarmCount()
    {
        var input = BasePlanMapTests.Room(); input.Signal = "farm";
        input.Area.Set(0, -5, '=');
        var v = Check(input, Good, new BasePlanAsk { FarmTotal = 71 });
        var fit = new FarmFit { Known = true, ZoneKnown = true };
        fit.Zone.Add(new FarmZoneTile { X = 0, Y = 0, Code = '.' }); fit.Zone.Add(new FarmZoneTile { X = 1, Y = 0, Code = 'd', NearRail = true }); fit.Zone.Add(new FarmZoneTile { X = 2, Y = 0, Code = ',' });
        Program.Check(!v.SignalSolved && v.SignalWhy.StartsWith("밭 자리 70칸") && v.ZoneTiles["farm1"].Count == 94 && AIFarmPlanFacts.Room(fit, true) == 1 && BasePlanSources.Farm.Contains("NearRail = hard.Count > 0 && NearHard(p)"),
            $"BASEPLANV3 C4b (farm room): the zone keeps the tiles within 2 of laid floor (94) but the room counts them out (70 < 71); the game's fit the same ({v.SignalWhy})");
    }

    static void PrevRowFilledNoTurn2()
    {
        // 1) Re-echoing previous rows whose tiles are partially or fully filled by objects causes no Cut and no Turn 2.
        var okIn = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(okIn.Area, "Anvil", "station", -6, 7);
        BasePlanMapTests.Obj(okIn.Area, "Furnace", "station", -5, 7);
        for (int x = 2; x <= 5; x++) BasePlanMapTests.Obj(okIn.Area, "WoodenChest", "chest", x, 7);
        okIn.Previous = new BasePlanRecord { BaseId = "base" };
        okIn.Previous.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -3, Y1 = 7, Front = 'S' });
        okIn.Previous.Rows.Add(new BasePlanRow { Zone = "store", Kind = "chest", X0 = 2, Y0 = 7, X1 = 5, Y1 = 7, Front = 'S' });
        string okRows = "[" + string.Join(",",
            R("craft", "make", -6, 7, -3, 7, 'S'),
            R("store", "chest", 2, 7, 5, 7, 'S'),
            R("store", "chest", 2, 4, 5, 4, 'S')) + "]";
        var vOk = Check(okIn, Ans(okRows));
        Program.Check(vOk.Result == BasePlanVerdict.Kind.Accept && vOk.Cuts.Count == 0 && !vOk.NeedsTurn2
            && vOk.Slots.Exists(s => s.By == "llm" && s.X == -4 && s.Y == 7)
            && vOk.Slots.Exists(s => s.By == "llm" && s.X == 2 && s.Y == 4),
            $"BASEPLANV3 PrevRowFilled: filled tiles of previous rows skip silently without Cut or Turn 2 — cuts={vOk.Cuts.Count} warn={string.Join(" | ", vOk.Warnings)}");

        // 2) Overlapping an existing object NOT in Previous.Rows still produces Cut("이미 물건이 있는 칸") and NeedsTurn2.
        var newObjIn = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(newObjIn.Area, "Statue", "statue", -5, 5);
        newObjIn.Previous = new BasePlanRecord { BaseId = "base" };
        newObjIn.Previous.Rows.Add(new BasePlanRow { Zone = "craft", Kind = "make", X0 = -6, Y0 = 7, X1 = -3, Y1 = 7, Front = 'S' });
        var vNew = Check(newObjIn, Ans("[" + R("craft", "make", -6, 5, -4, 5, 'S') + "]"));
        Program.Check(vNew.Cuts.Exists(c => c.x == -5 && c.y == 5 && c.why == "이미 물건이 있는 칸") && vNew.NeedsTurn2,
            $"BASEPLANV3 PrevRowFilled new overlap: object outside previous rows still triggers Cut and Turn 2 — {string.Join(" | ", vNew.Warnings)}");

        // 3) Echoing only a fully filled previous row without satisfying Signal / ToPlace still triggers C12 and C9b warnings + Turn 2.
        var unmetIn = BasePlanMapTests.Room();
        for (int x = 2; x <= 4; x++) BasePlanMapTests.Obj(unmetIn.Area, "WoodenChest", "chest", x, 7);
        unmetIn.Previous = new BasePlanRecord { BaseId = "base" };
        unmetIn.Previous.Rows.Add(new BasePlanRow { Zone = "store", Kind = "chest", X0 = 2, Y0 = 7, X1 = 4, Y1 = 7, Front = 'S' });
        unmetIn.Signal = "slot:chest1x1";
        unmetIn.ToPlace.Add(("WoodenChest", 1, 1));
        var vUnmet = Check(unmetIn, Ans("[" + R("store", "chest", 2, 7, 4, 7, 'S') + "]"));
        Program.Check(vUnmet.Cuts.Count == 0 && !vUnmet.SignalSolved && vUnmet.Unplaced.Count == 1 && vUnmet.NeedsTurn2,
            $"BASEPLANV3 PrevRowFilled unmet: C12/C9b still warn and request Turn 2 when only filled prev rows are returned — {string.Join(" | ", vUnmet.Warnings)}");

        // 4) Overlapping a filled previous row tile with a DIFFERENT row Kind still produces Cut("이미 물건이 있는 칸") and NeedsTurn2 (map object and turn-2 Placed).
        var diffKindIn = BasePlanMapTests.Room();
        BasePlanMapTests.Obj(diffKindIn.Area, "WoodenChest", "chest", 2, 7);
        diffKindIn.Previous = new BasePlanRecord { BaseId = "base" };
        diffKindIn.Previous.Rows.Add(new BasePlanRow { Zone = "store", Kind = "chest", X0 = 2, Y0 = 7, X1 = 4, Y1 = 7, Front = 'S' });
        var vDiffMap = Check(diffKindIn, Ans("[" + R("craft", "make", 2, 7, 4, 7, 'S') + "]"));
        var placedAsk = new BasePlanAsk
        {
            Placed = () => new[] { new BasePlanSlot { Zone = "store", Item = "WoodenChest", X = 3, Y = 7, W = 1, H = 1, State = BasePlanSlot.Placed, Seen = "WoodenChest" } },
        };
        var vDiffPlaced = Check(diffKindIn, Ans("[" + R("craft", "make", 3, 7, 4, 7, 'S') + "]"), placedAsk);
        Program.Check(vDiffMap.Cuts.Exists(c => c.x == 2 && c.y == 7 && c.why == "이미 물건이 있는 칸") && vDiffMap.NeedsTurn2
            && vDiffPlaced.Cuts.Exists(c => c.x == 3 && c.y == 7 && c.why == "이미 물건이 있는 칸") && vDiffPlaced.NeedsTurn2,
            $"BASEPLANV3 PrevRowFilled different Kind: cross-Kind overlap still produces Cut and Turn 2 — map={string.Join(" | ", vDiffMap.Warnings)} placed={string.Join(" | ", vDiffPlaced.Warnings)}");
    }
}
