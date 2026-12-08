// BASEPLANMOVE: 기지 설계 ②단계 N3 (design.md 2026-11-16-기지설계-2단계 2.4 · 2.5 · 2.8 N3~N7 · 3.2; Core/AIBasePlanMove.cs, the moves
// read in AIBasePlanRules.Check): who an object belongs to (origin first, the ledger, the slot, the board alone is no evidence, another
// item's evidence dropped), the numbered objects (not fitting first, what keeps one), the answer's moves kept or dropped one by one,
// their targets (for_move for a person's), and nothing of it with the move switch off. N6 adds the move flow to this group.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BasePlanMoveTests
{
    public static void Run() { Owner(); Objects(); Read(); Dropped(); Off(); ApplyFlow(); Steps(); SearchResume(); AskedOnce(); EndAllP2(); P7AndRev(); MovedOriginRule(); RecentBySlot(); KeepAcross(); InjectTest(); ReviewC(); ReviewD(); ReviewCD2(); R1(); R2(); R3(); HostUse(); HostUse2(); OutsideCap(); WayCut(); Gone(); }

    const long Now = 1794800000;

    static BasePlanRecord Prev()
    {
        var r = new BasePlanRecord { BaseId = "base" };
        void Z(string id, string kind, params (int, int, int, int)[] rects) { var z = new BasePlanZone { Id = id, Kind = kind }; z.Rects.AddRange(rects); r.Zones.Add(z); }
        Z("craft", "craft", (-9, 2, -2, 7)); Z("store", "store", (2, 2, 9, 7)); Z("farm1", "farm", (-9, -7, 9, -3)); Z("path1", "path", (-10, 0, 10, 1), (0, -2, 0, 8));
        return r;
    }
    static readonly (int x, int y)[] Bases = { (0, 0) };
    const string Ans = "{\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-9,2,-2,7]]},{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]}," +
                       "{\"id\":\"farm1\",\"kind\":\"farm\",\"rects\":[[-9,-7,9,-3]]},{\"id\":\"path1\",\"kind\":\"path\",\"rects\":[[-10,0,10,1],[0,-2,0,8]]}],\"rows\":" + Rows + ",\"slots\":[],\"digs\":[],\"keep\":false,\"why\":\"t\"";
    // 3판 V6: a move's target is a row tile of its kind in its zone — a make row, a smelt row, a chest row
    const string Rows = "[{\"zone\":\"craft\",\"kind\":\"make\",\"from\":[-6,7],\"to\":[-3,7],\"front\":\"S\"},{\"zone\":\"craft\",\"kind\":\"smelt\",\"from\":[-9,4],\"to\":[-7,4],\"front\":\"N\"},{\"zone\":\"store\",\"kind\":\"chest\",\"from\":[2,7],\"to\":[6,7],\"front\":\"S\"}]";
    static string With(string moves) => Ans + (moves == null ? "" : ",\"moves\":" + moves) + "}";

    // the room with: a furnace on the path (a person's or not known), a workbench on the path (an AI's: the ledger), a full chest and an empty
    // chest on the path, a pot inside the craft zone (fits), a furnace moved an hour ago (the ledger)
    static BasePlanInput Room(bool move = true)
    {
        var input = BasePlanMapTests.Room();
        input.Move = move; input.Now = Now; input.Previous = Prev();
        var a = input.Area;
        BasePlanMapTests.Obj(a, "Furnace", "station", 3, 0);
        BasePlanMapTests.Obj(a, "WoodenWorkBench", "station", 6, 0);
        BasePlanMapTests.Obj(a, "InventoryChest", "chest", -4, 0);
        BasePlanMapTests.Obj(a, "WoodenChest", "chest", -7, 0);
        BasePlanMapTests.Obj(a, "CookingPot", "pot", -6, 5);
        BasePlanMapTests.Obj(a, "Anvil", "station", 8, 1);
        var led = new AIPlacedObjects();
        led.Note(6, 0, "WoodenWorkBench", "Gemini", "ai", Now - 9000, 0, Bases);
        led.Note(8, 1, "Anvil", "Claude", "ai", Now - 9000, Now - 3600, Bases);
        input.Ledger = led;
        input.ObjFacts[(-4, 0)] = new PlanObjectFact { InnerKnown = true, Inner = 3 };
        input.ObjFacts[(-7, 0)] = new PlanObjectFact { InnerKnown = true, Inner = 0 };
        return input;
    }

    static void Owner()
    {
        var led = new AIPlacedObjects();
        led.Note(1, 1, "Furnace", "Gemini", "unknown", 5, 5, Bases);   // a person's, moved with a yes
        led.Note(2, 1, "Furnace", "Gemini", "ai", 5, 0, Bases);
        led.Note(3, 1, "Furnace", "Gemini", "ai", 5, 0, Bases);        // another item stands there now
        var slots = new List<BasePlanSlot>
        {
            new BasePlanSlot { X = 1, Y = 1, Item = "Furnace", State = BasePlanSlot.Placed, PlacedBy = "Claude" },
            new BasePlanSlot { X = 4, Y = 1, Item = "station", Seen = "Furnace", State = BasePlanSlot.Placed, PlacedBy = "Claude" },
            new BasePlanSlot { X = 5, Y = 1, Item = "Furnace", State = BasePlanSlot.Placed, PlacedBy = "Claude", Origin = "user" },
            new BasePlanSlot { X = 6, Y = 1, Item = "Anvil", State = BasePlanSlot.Placed, PlacedBy = "Claude" },
        };
        var o1 = AIBasePlanMove.Owner("Furnace", 1, 1, led, slots, "Grok");
        var o2 = AIBasePlanMove.Owner("Furnace", 2, 1, led, slots, null);
        var o3 = AIBasePlanMove.Owner("Anvil", 3, 1, led, slots, null);
        var o4 = AIBasePlanMove.Owner("Furnace", 4, 1, null, slots, null);
        var o5 = AIBasePlanMove.Owner("Furnace", 5, 1, led, slots, null);
        var o6 = AIBasePlanMove.Owner("Furnace", 6, 1, led, slots, null);
        var o7 = AIBasePlanMove.Owner("Furnace", 7, 1, led, slots, "Grok");
        Program.Check(o1.owner == "unknown" && o1.origin == "unknown" && o1.text == "사람(승낙 옮김)" && o5.owner == "unknown" && o5.text == "사람(승낙 옮김)",
            "BASEPLANMOVE owner (꼭1): origin first — the ledger's 'unknown' row or a slot's origin user is a person's (moved with a yes), whatever the slot's placed_by says");
        Program.Check(o2.owner == "ai" && o2.by == "Gemini" && o2.text == "AI(Gemini)" && o4.owner == "ai" && o4.by == "Claude",
            "BASEPLANMOVE owner: the ledger's member (origin ai) → AI; no ledger row → the design slot's placed_by (its seen item) → AI");
        Program.Check(o3.owner == "unknown" && o3.text.StartsWith("사람 또는 모름") && o6.owner == "unknown",
            "BASEPLANMOVE owner (꼭1 비슷한 길): a ledger row or a slot naming another item than the one standing there is not used → not known (asked)");
        Program.Check(o7.owner == "unknown" && o7.text.Contains("게시판엔 Grok가 놓음, 장부 없음") && o7.text.StartsWith("사람 또는 모름(묻고 옮길 수 있음)"),
            "BASEPLANMOVE owner (고침 2 확인1): the shared board's PlacedBy alone is no AI evidence — not known, asked; the board's member only in the words");
    }

    static void Objects()
    {
        var input = Room();
        input.Previous.AskedObjects.Add(new AskedObject { X = 3, Y = 0, Item = "Furnace", Unix = Now - 50, Answer = AskedObject.No });
        var g = AIBasePlanMap.Build(input);
        var objs = AIBasePlanMove.Objects(g);
        PlanMoveObject O(string id) => objs.Find(o => o.Obj.id == id);
        var fur = O("Furnace"); var wb = O("WoodenWorkBench"); var full = O("InventoryChest"); var empty = O("WoodenChest"); var pot = O("CookingPot"); var anvil = O("Anvil");
        Program.Check(objs.Count == 6 && pot.N == 6 && objs.Take(5).All(o => o.Misfit.Count > 0) && fur.Misfit.Contains("path 구역 위") && pot.Misfit.Count == 0,
            "BASEPLANMOVE objects (2.4, 확인4): numbered with the ones that do not fit the design first (on the path zone …), the pot inside the craft zone last");
        Program.Check(full.Blocked == "물건 있음(옮길 수 없음)" && empty.Movable && anvil.Movable && anvil.Recent && AIBasePlanMove.Line(anvil).Contains("최근 옮김(24시간 안)") && fur.Blocked == "한 번 물었음(호스트) — 옮길 수 없음" && wb.Movable && wb.Owner == "ai",
            "BASEPLANMOVE objects (3판 V3 B): a chest with items (Q2) and a host's object asked once (고침 4) may not move; one moved within 24 h may (its line says so); an empty chest and an AI's workbench may");
        var input2 = Room(); input2.ObjFacts.Remove((-7, 0));
        BasePlanMapTests.Obj(input2.Area, "Torch", "light", -8, 0); BasePlanMapTests.Obj(input2.Area, "Torch", "light", -6, 0);   // the empty chest walled in left and right
        var g2 = AIBasePlanMap.Build(input2);
        var objs2 = AIBasePlanMove.Objects(g2);
        Program.Check(objs2.Find(o => o.Obj.id == "WoodenChest").Blocked == "안을 모름(옮길 수 없음)" && objs2.Find(o => o.Obj.id == "Furnace").Movable,
            "BASEPLANMOVE objects: a chest whose inside is not read may not move; the host's furnace not asked before may");
        string line = AIBasePlanMove.Line(fur);
        Program.Check(line.StartsWith($"{"①②③④⑤⑥"[fur.N - 1]}Furnace (3,0) 1×1 — 사람 또는 모름(묻고 옮길 수 있음) · path 구역 위") && line.EndsWith("한 번 물었음(호스트) — 옮길 수 없음")
                      && AIBasePlanMove.Line(wb).Contains("AI(Gemini)"),
            "BASEPLANMOVE objects: the fact line — number, item, tile, size, owner, what does not fit, what keeps it — " + line);
        var many = Room();
        for (int i = 0; i < 8; i++) BasePlanMapTests.Obj(many.Area, "WoodenChest", "chest", -9 + 2 * i, -1);
        Program.Check(AIBasePlanMove.Objects(AIBasePlanMap.Build(many)).Count == 10, "BASEPLANMOVE objects: ten at most (as ①'s object lines)");
    }

    static void Read()
    {
        var input = Room();
        var g = AIBasePlanMap.Build(input);
        var objs = AIBasePlanMove.Objects(g);
        int N(string id) => objs.Find(o => o.Obj.id == id).N;
        string moves = $"[{{\"n\":{N("Furnace")},\"to\":\"craft\",\"why\":\"광물 상자 곁으로\"}},{{\"n\":{N("WoodenWorkBench")},\"why\":\"제작 구역으로\"}},{{\"n\":{N("WoodenChest")},\"to\":\"craft\",\"why\":\"창고로\"}}]";
        var v = AIBasePlanRules.Check(g, With(moves), new BasePlanAsk());
        var mf = v.Moves.Find(m => m.Item == "Furnace"); var mw = v.Moves.Find(m => m.Item == "WoodenWorkBench"); var mc = v.Moves.Find(m => m.Item == "WoodenChest");
        BasePlanSlot T(BasePlanMove m) => v.Slots.Find(s => s.Id == m?.To);
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Moves.Count == 3 && mf.Owner == "unknown" && mf.FromX == 3 && mf.EntX == 3 && mf.ToZone == "craft" && T(mf)?.Item == "Furnace" && T(mf).ForMove == mf.Id
                      && mw.Owner == "ai" && mw.ToZone == "craft" && T(mw)?.ForMove == mw.Id && mc.ToZone == "store" && T(mc)?.Zone == "store" && mf.State == "planned" && mf.Why == "광물 상자 곁으로" && mf.By == "llm",
            $"BASEPLANMOVE read (2.5): moves kept with a target slot in their zone (to, else the first of the kind: a chest goes to store); a person's target kept for its move (for_move), an AI's too (review-D 확인6) — {string.Join(" | ", v.Warnings)}");
        Program.Check(v.Moves.Select(m => m.Id).SequenceEqual(new[] { "m1", "m2", "m3" }) && T(mf).Zone == "craft" && v.Slots.Count(s => s.Item == "Furnace") == 1,
            "BASEPLANMOVE read: the move ids m1…, one target slot each");
    }

    static void Dropped()
    {
        var input = Room();
        var g = AIBasePlanMap.Build(input);
        var objs = AIBasePlanMove.Objects(g);
        int N(string id) => objs.Find(o => o.Obj.id == id).N;
        string moves = $"[{{\"n\":{N("InventoryChest")}}},{{\"n\":{N("Anvil")}}},{{\"n\":99}},{{\"x\":1}},{{\"n\":{N("WoodenWorkBench")}}},{{\"n\":{N("WoodenWorkBench")}}},{{\"n\":{N("Furnace")}}},{{\"n\":{N("WoodenChest")}}},{{\"n\":{N("CookingPot")}}}]";
        var v = AIBasePlanRules.Check(g, With(moves), new BasePlanAsk());
        var w = v.Warnings;
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Moves.Count == 4 && v.Moves.Select(m => m.Item).SequenceEqual(new[] { "Anvil", "WoodenWorkBench", "Furnace", "WoodenChest" })
                      && w.Exists(x => x.Contains("물건 있음(옮길 수 없음)")) && w.Exists(x => x.Contains("Anvil는 24시간 안에 옮긴 물건")) && w.Exists(x => x.Contains("사실 줄 물건 번호가 아님")) && w.Exists(x => x.Contains("{n, to, why} 꼴이 아님"))
                      && w.Exists(x => x.Contains("같은 번호가 둘")) && w.Exists(x => x.Contains("한 답에 3개 넘게 옮김")) && w.Exists(x => x.Contains("CookingPot의 kind가 맞는 줄 빈 칸이 없음")),
            $"BASEPLANMOVE read (N3 · N6 · 3판 V1 · V3 · V6): a full chest, no such number, out of shape, a number twice — dropped alone (A); one moved within 24 h and past three kept with a warning (B); the pot with no cook row tile dropped (V6) — {string.Join(" | ", w)}");
        // N7: the empty chest walled in on its four sides → no stand reached → dropped and its target taken out
        var input2 = Room();
        BasePlanMapTests.Obj(input2.Area, "Statue", "statue", -8, 0); BasePlanMapTests.Obj(input2.Area, "Statue", "statue", -6, 0); BasePlanMapTests.Obj(input2.Area, "Statue", "statue", -7, 1);
        BasePlanMapTests.Fill(input2.Area, -7, -1, -7, -1, '#');
        var g2 = AIBasePlanMap.Build(input2);
        var o2 = AIBasePlanMove.Objects(g2);
        var ch = o2.Find(o => o.Obj.id == "WoodenChest");
        var v2 = AIBasePlanRules.Check(g2, With($"[{{\"n\":{ch.N}}}]"), new BasePlanAsk());
        Program.Check(ch.Blocked == "칠 자리 없음(옮길 수 없음)" && v2.Moves.Count == 0 && v2.Warnings.Exists(x => x.Contains("칠 자리 없음")),
            "BASEPLANMOVE read (N7): an object with no stand tile beside it is marked in the facts and its move is dropped");
        // no zone of its kind: a chest move with no store zone
        var v3 = AIBasePlanRules.Check(g, Ans.Replace("{\"id\":\"store\",\"kind\":\"store\",\"rects\":[[2,2,9,7]]},", "") + ",\"moves\":[{\"n\":" + N("WoodenChest") + "}]}", new BasePlanAsk { Asked = 2 });
        Program.Check(!v3.Moves.Exists(m => m.Item == "WoodenChest"), "BASEPLANMOVE read: a move with no zone of its kind is not kept");
    }

    // the move switch off: no numbers in the facts, the moves of an answer not read (none kept, no warning about them), the ledger not read
    static void Off()
    {
        var on = Room(true); var off = Room(false);
        var gOff = AIBasePlanMap.Build(off);
        var factsOff = AIBasePlanMap.Facts(gOff);
        var plain = Room(false); plain.Ledger = null; plain.ObjFacts.Clear();
        Program.Check(string.Join("\n", factsOff) == string.Join("\n", AIBasePlanMap.Facts(AIBasePlanMap.Build(plain))) && factsOff.Exists(l => l.Contains("지금 기지 안 물건(옮기기 꺼짐 — 옮기지 않음):")) && !factsOff.Exists(l => l.Contains("①")),
            "BASEPLANMOVE off: the facts with the move switch off are ①'s (the ledger and the objects read not used)");
        var v = AIBasePlanRules.Check(gOff, With("[{\"n\":1},{\"n\":2}]"), new BasePlanAsk());
        Program.Check(v.Result == BasePlanVerdict.Kind.Accept && v.Moves.Count == 0 && !v.Warnings.Exists(w => w.StartsWith("moves")) && !v.Slots.Exists(s => s.ForMove != ""),
            "BASEPLANMOVE off: an answer's moves are not read (nothing kept, nothing said of them)");
        var fOn = AIBasePlanMap.Facts(AIBasePlanMap.Build(on));
        Program.Check(fOn.Exists(l => l.StartsWith("지금 기지 안 물건(번호")) && fOn.Exists(l => l.TrimStart().StartsWith("①")),
            "BASEPLANMOVE on: the facts number the objects");
    }

    // ------------------------------------------------------------------ N6 (4.3~4.7 · 3.3-2 · P2 · P7)

    static BasePlanVerdict Judged(BasePlanInput input)
    {
        var g = AIBasePlanMap.Build(input);
        var objs = AIBasePlanMove.Objects(g);
        int N(string id) => objs.Find(o => o.Obj.id == id).N;
        return AIBasePlanRules.Check(g, With($"[{{\"n\":{N("Furnace")},\"to\":\"craft\"}},{{\"n\":{N("WoodenWorkBench")}}},{{\"n\":{N("WoodenChest")}}}]"), new BasePlanAsk());
    }
    static BasePlanRecord Applied(BasePlanRecord prev, BasePlanVerdict v, long unix) =>
        AIBasePlanFlow.Apply(prev, new JudgeJob { Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 0, Y = 0, MapHash = "h" }, v, null, unix, "", out _);

    // 4.7: a design's moves into the record — by owner (AI ok: told only; a person's planned: asked; released by the host ok), ids after the
    // record's; a redesign keeps the moves going on, inherits a question / yes for the same object and target, drops the rest, closes a
    // question none of whose moves comes again (shown → asked once: none)
    static void ApplyFlow()
    {
        var r1 = Applied(null, Judged(Room()), Now);
        BasePlanMove M(BasePlanRecord r, string item) => r.Moves.FindLast(m => m.Item == item);
        var f1 = M(r1, "Furnace"); var w1 = M(r1, "WoodenWorkBench"); var c1 = M(r1, "WoodenChest");
        Program.Check(r1.Moves.Count == 3 && f1.State == "planned" && w1.State == "ok" && c1.State == "planned" && r1.Slots.Find(s => s.Id == f1.To)?.ForMove == f1.Id && r1.Slots.Find(s => s.Id == w1.To)?.ForMove == w1.Id
                      && r1.Moves.Select(m => m.Id).SequenceEqual(new[] { "m1", "m2", "m3" }),
            "BASEPLANMOVE apply (4.7): AI's move ok (told only), a person's planned (asked) with its target kept (for_move) — ids m1…");
        // the furnace asked (q1 shown), the workbench claimed and carried, the chest asked in q2 shown
        var q1 = new BasePlanMoveAsk { Id = "q1", By = "Gemini", Unix = Now, Shown = true }; q1.Moves.Add(f1.Id); r1.Asks.Add(q1); f1.State = "asked"; f1.Ask = "q1"; f1.Times = 1;
        var q2 = new BasePlanMoveAsk { Id = "q2", By = "Gemini", Unix = Now, Shown = true }; q2.Moves.Add(c1.Id); r1.Asks.Add(q2); c1.State = "asked"; c1.Ask = "q2"; c1.Times = 1;
        AIBasePlanMove.Claim(w1, "Gemini", Now); AIBasePlanMove.Picked(w1, "Gemini", Now);
        // the redesign: the same answer, but the chest's old target one tile off (not the same pair any more)
        r1.Slots.Find(s => s.Id == c1.To).X += 1;
        var r2 = Applied(r1, Judged(Room()), Now + 100);
        var f2 = r2.Moves.FindLast(m => m.Item == "Furnace"); var keptW = r2.Moves.Find(m => m.Id == w1.Id); var oldC = r2.Moves.Find(m => m.Id == c1.Id); var newC = r2.Moves.FindLast(m => m.Item == "WoodenChest");
        Program.Check(f2.Id != f1.Id && f2.State == "asked" && f2.Ask == "q1" && r2.Asks.Find(q => q.Id == "q1").State == "open" && r2.Asks.Find(q => q.Id == "q1").Moves[0] == f2.Id
                      && keptW != null && keptW.State == "carry" && r2.Slots.Exists(s => s.Id == keptW.To)
                      && oldC.State == "dropped" && oldC.Fail == "redesign" && newC.State == "planned" && newC.Id != c1.Id && r2.Asks.Find(q => q.Id == "q2").State == "closed"
                      && r2.AskedObjects.Exists(o => o.Item == "WoodenChest" && o.Answer == "none"),
            $"BASEPLANMOVE redesign (4.7 · 확인3): the carried move goes on (its target kept), the asked furnace with the same target keeps q1 ({f1.Id}→{f2.Id}); the chest's target changed — its move dropped, q2 closed (shown: asked once, none)");
        // released by the host (3.3-2 풀림): the next design moves it without asking
        var r3 = new BasePlanRecord(); r3.AskedObjects.Add(new AskedObject { X = 3, Y = 0, Item = "Furnace", Answer = "free", Unix = Now });
        var r3b = Applied(r3, Judged(Room()), Now + 200);
        Program.Check(r3b.Moves.FindLast(m => m.Item == "Furnace").State == "ok", "BASEPLANMOVE apply (H27): a host's object released ('옮겨도 돼') is moved without asking (ok)");
    }

    // 4.3 · 4.4 · 4.5: claim (a person's yes: the first try in 60 min, later ok_kept), the recheck's five, the stand tiles, a neighbour hit, carry,
    // place (a person's stays a person's: origin user · moved), put back (a person's: dropped, asked again once; an AI's: failed), fail, lost, pause
    static void Steps()
    {
        var m = new BasePlanMove { Id = "m1", Item = "Furnace", EntX = 3, EntY = 0, Owner = "unknown", Origin = "unknown", State = "ok", OkUnix = Now };
        string late = AIBasePlanMove.Claim(new BasePlanMove { Item = "Furnace", Owner = "unknown", State = "ok", OkUnix = Now - 3601 }, "G", Now);
        var kept = new BasePlanMove { Item = "Furnace", Owner = "unknown", State = "ok_kept", OkUnix = Now - 9999 };
        Program.Check(AIBasePlanMove.Claim(m, "Gemini", Now + 10) == "" && m.State == "doing" && m.Phase == "check" && m.Worker == "Gemini" && m.Tries == 1 && late.StartsWith("ok expired")
                      && AIBasePlanMove.Claim(kept, "G", Now) == "" && kept.State == "doing" && AIBasePlanMove.Claim(new BasePlanMove { State = "asked" }, "G", Now) != "",
            "BASEPLANMOVE claim (꼭3 · H27): ok → doing; a person's yes past 60 min before its first try → ok_kept (not asked again); ok_kept claimed later; asked not claimed");
        MoveSight S(string item = "Furnace", bool seen = true, bool known = true, int inner = 0, bool mine = true) => new MoveSight { EntSeen = seen, ItemThere = item, InnerKnown = known, Inner = inner, TargetMine = mine };
        var noYes = new BasePlanMove { Item = "Furnace", Owner = "unknown", State = "doing" };
        Program.Check(AIBasePlanMove.Recheck(m, S(), Now) == "" && AIBasePlanMove.Recheck(m, S(seen: false), Now) == "tile" && AIBasePlanMove.Recheck(m, S("InventoryChest"), Now) == "id Furnace≠InventoryChest"
                      && AIBasePlanMove.Recheck(m, S(known: false), Now) == "inner_unread" && AIBasePlanMove.Recheck(m, S(inner: 3), Now) == "inner 3" && AIBasePlanMove.Recheck(m, S(mine: false), Now) == "target"
                      && AIBasePlanMove.Recheck(noYes, S(), Now) == "no yes",
            "BASEPLANMOVE recheck (꼭3, 4.4): each of the five fails alone — the tile, the item, the yes, the inside (not read or not empty), the target");
        var reach = new HashSet<(int, int)> { (3, -1), (4, 0) };
        var st = AIBasePlanMove.Stands(m, (x, y) => reach.Contains((x, y)));
        Program.Check(st.Count == 2 && st[0] == (3, -1, "N") && st[1] == (4, 0, "W") && AIBasePlanMove.Stands(m, (x, y) => false).Count == 0,
            "BASEPLANMOVE stands (H28 kept): the reached tiles of the four sides with the way to face; none → none (the move fails: no stand)");
        var before = new Dictionary<(int x, int y), int> { [(2, 0)] = 2, [(4, 0)] = 2 };
        Program.Check(AIBasePlanMove.NeighborHit(before, new Dictionary<(int x, int y), int> { [(2, 0)] = 2, [(4, 0)] = 2 }) == null
                      && AIBasePlanMove.NeighborHit(before, new Dictionary<(int x, int y), int> { [(2, 0)] = 1, [(4, 0)] = 2 }) == (2, 0)
                      && AIBasePlanMove.NeighborHit(before, new Dictionary<(int x, int y), int> { [(2, 0)] = 2 }) == (4, 0),
            "BASEPLANMOVE neighbour (H28 kept): a neighbour's hp falling (or gone) stops the move; the same hp goes on");
        var r = new BasePlanRecord();
        r.Slots.Add(new BasePlanSlot { Id = "s1", Item = "Furnace", X = -6, Y = 3, ForMove = "m1", PlacedBy = "x" });
        r.Slots.Add(new BasePlanSlot { Id = "s2", Item = "WoodenWorkBench", X = -8, Y = 3, PlacedBy = "Gemini" });
        m.To = "s1"; r.Moves.Add(m);
        AIBasePlanMove.Picked(m, "Gemini", Now + 20);
        bool carry = m.State == "carry" && m.Phase == "place" && m.Carrier == "Gemini";
        AIBasePlanMove.Placed(r, m, Now + 30);
        var ai = new BasePlanMove { Id = "m2", Item = "WoodenWorkBench", Owner = "ai", Origin = "ai", State = "carry", To = "s2" }; r.Moves.Add(ai);
        AIBasePlanMove.Placed(r, ai, Now + 31);
        Program.Check(carry && m.State == "done" && r.Slots[0].State == "placed" && r.Slots[0].Origin == "user" && r.Slots[0].Moved == Now + 30 && r.Slots[0].PlacedBy == "" && r.Slots[0].ForMove == ""
                      && ai.State == "done" && r.Slots[1].Origin == "" && r.Slots[1].PlacedBy == "Gemini",
            "BASEPLANMOVE carry · place (4.3 · 4.5 꼭1): a person's object placed stays a person's (origin user, moved, no placed_by), the mark cleared; an AI's keeps its placer");
        var p = new BasePlanMove { Id = "m3", Owner = "unknown", Origin = "unknown", State = "carry", Phase = "restore" }; var q = new BasePlanMove { Id = "m4", Owner = "ai", State = "carry", Phase = "restore" };
        AIBasePlanMove.Restored(r, p, "target", Now); AIBasePlanMove.Restored(r, q, "", Now);
        var fl = new BasePlanMove { Id = "m5", State = "doing" }; AIBasePlanMove.Failed(r, fl, "object changed", Now);
        var lo = new BasePlanMove { Id = "m6", State = "carry" }; AIBasePlanMove.Lost(r, lo, Now);
        var pa = new BasePlanMove { Id = "m7", State = "paused", Unix = Now - 1000 }; r.Slots.Add(new BasePlanSlot { Id = "s7", ForMove = "m7" }); r.Moves.Add(pa);
        bool early = AIBasePlanMove.PauseIfLong(r, pa, Now); pa.Unix = Now - 1801;
        Program.Check(p.State == "dropped" && p.Fail == "target" && q.State == "failed" && fl.State == "failed" && fl.Fail == "object changed" && lo.State == "lost"
                      && !early && AIBasePlanMove.PauseIfLong(r, pa, Now) && pa.State == "dropped" && r.Slots.Find(s => s.Id == "s7").ForMove == "" && !AIBasePlanMove.PauseIfLong(r, new BasePlanMove { State = "ok", Unix = 1 }, Now),
            "BASEPLANMOVE ends (4.3 · H8 · H27 · 3.4 · review-C 확인3): put back — a person's dropped (asked again once), an AI's failed; failed; lost; paused 30 min → cancelled, its target mark let go");
    }

    static void SearchResume()
    {
        var s = AIBasePlanMove.Search(new MoveSearchSight { OnGround = true, MemberWithIt = "ChatGPT" }, 0);
        var s2 = AIBasePlanMove.Search(new MoveSearchSight { MemberWithIt = "ChatGPT", ChestWithIt = "chest:1,2" }, 40);
        var s3 = AIBasePlanMove.Search(new MoveSearchSight { ChestWithIt = "chest:1,2" }, 40);
        var s4 = AIBasePlanMove.Search(new MoveSearchSight(), 10); var s5 = AIBasePlanMove.Search(new MoveSearchSight(), 31); var s6 = AIBasePlanMove.Search(new MoveSearchSight { HostHasIt = true }, 31);
        Program.Check(s.act == AIBasePlanMove.SearchAct.Ground && s2 == (AIBasePlanMove.SearchAct.Member, "ChatGPT") && s3 == (AIBasePlanMove.SearchAct.Chest, "chest:1,2") && s4.act == AIBasePlanMove.SearchAct.Wait
                      && s5 == (AIBasePlanMove.SearchAct.Lost, "") && s6 == (AIBasePlanMove.SearchAct.Lost, "host"),
            "BASEPLANMOVE search (4.6 꼭5): the ground → another member's bag → a chest; nothing for 30 s → lost (the host's bag told)");
        BasePlanMove G(string state, string phase) => new BasePlanMove { State = state, Phase = phase };
        Program.Check(AIBasePlanMove.Resume(G("carry", "place"), true, false) == AIBasePlanMove.ResumeAct.Place && AIBasePlanMove.Resume(G("carry", "place"), true, true) == AIBasePlanMove.ResumeAct.Duplicate
                      && AIBasePlanMove.Resume(G("doing", "break"), false, false) == AIBasePlanMove.ResumeAct.Search && AIBasePlanMove.Resume(G("doing", "break"), false, true) == AIBasePlanMove.ResumeAct.None
                      && AIBasePlanMove.Resume(G("doing", "walk"), false, true) == AIBasePlanMove.ResumeAct.None && AIBasePlanMove.Resume(G("carry", "restore"), true, false) == AIBasePlanMove.ResumeAct.Restore
                      && AIBasePlanMove.Resume(G("done", ""), true, false) == AIBasePlanMove.ResumeAct.None,
            "BASEPLANMOVE resume (4.6 확인11): carried and in the bag → place; back on its tile too → a duplicate (told); struck, in neither → search; not struck → nothing lost; restore → put back");
    }

    // 3.3-2 (고침 4, H26 · H27): asked once — no → kept (asked_objects no), shown with no answer → none, yielded or not shown → not asked
    // (times back), the answer yes → ok (asked_objects ok); released by item or all
    static void AskedOnce()
    {
        BasePlanRecord R(out BasePlanMove a, out BasePlanMove b, bool shown)
        {
            var r = new BasePlanRecord();
            a = new BasePlanMove { Id = "m1", Item = "Furnace", EntX = 3, EntY = 0, State = "asked", Ask = "q1", Times = 1 };
            b = new BasePlanMove { Id = "m2", Item = "CookingPot", EntX = 0, EntY = 1, State = "asked", Ask = "q1", Times = 1 };
            r.Moves.Add(a); r.Moves.Add(b);
            r.Slots.Add(new BasePlanSlot { Id = "s1", ForMove = "m1" }); r.Slots.Add(new BasePlanSlot { Id = "s2", ForMove = "m2" });
            var q = new BasePlanMoveAsk { Id = "q1", Shown = shown, Unix = Now }; q.Moves.Add("m1"); q.Moves.Add("m2"); r.Asks.Add(q);
            return r;
        }
        var r1 = R(out var a1, out var b1, true);
        AIBasePlanMove.Answered(r1, a1, true, Now + 5); AIBasePlanMove.Answered(r1, b1, false, Now + 5);
        Program.Check(a1.State == "ok" && a1.OkUnix == Now + 5 && b1.State == "kept" && r1.AskedObjects.Exists(o => o.Item == "Furnace" && o.Answer == "ok") && r1.AskedObjects.Exists(o => o.Item == "CookingPot" && o.Answer == "no")
                      && r1.Slots[1].ForMove == "" && r1.Slots[0].ForMove == "m1",
            "BASEPLANMOVE asked once: yes → ok (its 60 min from now) and an ok row; no → kept, a no row, its target mark cleared");
        var r2 = R(out var a2, out var b2, true); AIBasePlanMove.Answered(r2, a2, true, Now);
        AIBasePlanMove.Close(r2, r2.Asks[0], AIBasePlanMove.Stale, Now + 86400);
        Program.Check(r2.Asks[0].State == "closed" && r2.Asks[0].Why == "stale" && b2.State == "dropped" && r2.AskedObjects.Exists(o => o.Item == "CookingPot" && o.Answer == "none") && a2.State == "ok" && r2.Slots[1].ForMove == "",
            "BASEPLANMOVE asked once ('1번만' · a day): the rest of a shown question → none (not asked again), dropped, its mark cleared; the yes stays");
        var r3 = R(out var a3, out _, true); AIBasePlanMove.Close(r3, r3.Asks[0], AIBasePlanMove.Yielded, Now);
        var r4 = R(out var a4, out _, false); AIBasePlanMove.Close(r4, r4.Asks[0], AIBasePlanMove.SessionEnd, Now);
        Program.Check(r3.AskedObjects.Count == 0 && a3.State == "dropped" && a3.Times == 0 && r4.AskedObjects.Count == 0 && a4.Times == 0 && r3.Slots.TrueForAll(s => s.ForMove == ""),
            "BASEPLANMOVE asked once (H26): yielded to the base area question or never shown (no host) → not asked (no row, times back), dropped, marks cleared");
        var r5 = new BasePlanRecord();
        r5.AskedObjects.Add(new AskedObject { X = 3, Y = 0, Item = "Furnace", Answer = "no" }); r5.AskedObjects.Add(new AskedObject { X = 9, Y = 9, Item = "Furnace", Answer = "none" }); r5.AskedObjects.Add(new AskedObject { X = 1, Y = 1, Item = "CookingPot", Answer = "ok" });
        int one = AIBasePlanMove.Release(r5, "furnace", Now, 3, 0);
        int all = AIBasePlanMove.Release(r5, null, Now);
        Program.Check(one == 1 && all == 1 && r5.AskedObjects.Count == 2 && r5.AskedObjects[0].Answer == "free" && r5.AskedObjects[1].Answer == "ok",
            "BASEPLANMOVE release (3.3-2 · review-C 꼭1): '@멤버 화로 옮겨도 돼' turns that object's row free; '/ai base 옮기기 다시' drops every no · none row (ok · free stay)");
    }

    // P2 · the switch off (4.6 · 5.1): open moves dropped, questions closed, a doing move not struck dropped, a struck or carried one put back
    static void EndAllP2()
    {
        var r = new BasePlanRecord();
        foreach (var (id, state, phase) in new[] { ("m1", "planned", ""), ("m2", "asked", ""), ("m3", "ok_kept", ""), ("m4", "doing", "walk"), ("m5", "doing", "break"), ("m6", "carry", "place"), ("m7", "done", "") })
        { r.Moves.Add(new BasePlanMove { Id = id, State = state, Phase = phase, Item = "Furnace" }); r.Slots.Add(new BasePlanSlot { Id = "s" + id, ForMove = id }); }
        var q = new BasePlanMoveAsk { Id = "q1", Shown = true }; q.Moves.Add("m2"); r.Asks.Add(q);
        var ids = AIBasePlanMove.BaseMoved(r, Now);
        BasePlanMove M(string id) => r.Moves.Find(x => x.Id == id);
        Program.Check(M("m1").State == "dropped" && M("m2").State == "dropped" && M("m3").State == "dropped" && M("m4").State == "dropped" && M("m5").Phase == "restore" && M("m5").State == "doing"
                      && M("m6").Phase == "restore" && M("m6").State == "carry" && M("m7").State == "done" && q.State == "closed" && q.Why == "moved" && r.Slots.TrueForAll(s => s.ForMove == "" || s.ForMove == "m7") && ids.Count == 6,   // m2 ended by its question (TPC R2: counted)
            "BASEPLANMOVE P2 (base moved): open moves dropped, the question closed (moved), a move walking dropped, one struck or carried put back to its tile; ended ones stay");
        var r2 = new BasePlanRecord(); r2.Moves.Add(new BasePlanMove { Id = "m1", State = "carry", Phase = "place" });
        AIBasePlanMove.SwitchOff(r2, Now);
        Program.Check(r2.Moves[0].Phase == "restore" && r2.Moves[0].Fail == "switch", "BASEPLANMOVE switch off (5.1): a carried object is put back to its tile, new work stops");
    }

    // P7 (3.1 확인4) once; an old design (prompt_rev 2) is not judged again by itself (Q4 (나): P6 none)
    static void P7AndRev()
    {
        var w = new BasePlanFlowTests.W("llm");
        var rec = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, PromptRev = 2, AreaRev = 1, AreaSource = "llm", Unix = 1 };
        w.Set.Put(rec);
        var none = w.B.Look(rec, w.Look, w.Now);
        rec.Moves.Add(new BasePlanMove { Id = "m1", State = "done", Unix = 2 }); rec.Moves.Add(new BasePlanMove { Id = "m2", State = "kept", Unix = 2 }); rec.MovesLeft = 2;
        Program.Check(AIBasePlanMove.P7Due(rec) && !AIBasePlanMove.P7Due(new BasePlanRecord { MovesLeft = 2 }), "BASEPLANMOVE P7: due when every move ended and objects not fitting were left out");
        var t7 = w.B.Look(rec, w.Look, w.Now + 1000);
        int sends = w.L.Count(l => l.Contains("P7 moves ended"));
        w.B.Look(rec, w.Look, w.Now + 2000);
        Program.Check(none == null && !w.Logged("P1 ") && t7 != null && rec.P7 && sends >= 1 && w.L.Count(l => l.Contains("P7 moves ended")) == sends && !AIBasePlanMove.P7Due(rec),
            $"BASEPLANMOVE P7 · Q4 (나): an old design (rev 2) at the point is not judged again by itself; P7 starts once when the moves ended ({t7})");
    }

    static void MovedOriginRule()
    {
        var r = new BasePlanRecord();
        r.Slots.Add(new BasePlanSlot { Id = "s1", X = -6, Y = 3 });
        r.Moves.Add(new BasePlanMove { Id = "m1", Item = "Furnace", EntX = 3, EntY = 0, Origin = "unknown", Owner = "unknown", State = "carry", Phase = "place", To = "s1" });
        r.Moves.Add(new BasePlanMove { Id = "m2", Item = "CookingPot", EntX = 0, EntY = 1, Origin = "unknown", Owner = "unknown", State = "carry", Phase = "restore" });
        r.Moves.Add(new BasePlanMove { Id = "m3", Item = "Anvil", EntX = 8, EntY = 1, Origin = "ai", Owner = "ai", State = "carry", Phase = "place", To = "s1" });
        Program.Check(AIBasePlanMove.MovedOrigin(r, -6, 3, "Furnace") && !AIBasePlanMove.MovedOrigin(r, -5, 3, "Furnace") && !AIBasePlanMove.MovedOrigin(r, -6, 3, "WoodenWorkBench")
                      && AIBasePlanMove.MovedOrigin(r, 0, 1, "CookingPot") && !AIBasePlanMove.MovedOrigin(r, -6, 3, "Anvil") && !AIBasePlanMove.MovedOrigin(r, 3, 0, "Furnace"),
            "BASEPLANMOVE MovedOrigin (고침 2 확인4 · H25): tile + ObjectID — the place target or the restore tile of a person's object; another tile, another item, an AI's object → no");
    }

    // review-B 확인5: 24 h by the design slot's moved alone (no ledger row) — a person's furnace moved an hour ago may not move again
    static void RecentBySlot()
    {
        var input = Room(); input.Ledger = new AIPlacedObjects();
        input.Previous.Slots.Add(new BasePlanSlot { Id = "s9", Item = "Furnace", X = 3, Y = 0, State = BasePlanSlot.Placed, Origin = "user", Moved = Now - 3600 });
        var o = AIBasePlanMove.Objects(AIBasePlanMap.Build(input)).Find(x => x.Obj.id == "Furnace");
        var input2 = Room(); input2.Ledger = new AIPlacedObjects();
        input2.Previous.Slots.Add(new BasePlanSlot { Id = "s9", Item = "Furnace", X = 3, Y = 0, State = BasePlanSlot.Placed, Origin = "user", Moved = Now - 90000 });
        var o2 = AIBasePlanMove.Objects(AIBasePlanMap.Build(input2)).Find(x => x.Obj.id == "Furnace");
        Program.Check(o.Movable && o.Recent && o.OwnerText == "사람(승낙 옮김)" && o2.Movable && !o2.Recent,
            "BASEPLANMOVE 24 h (확인1, review-B 확인5 · 3판 V3 B): the design slot's moved alone marks an object moved within a day (movable, warned); a day later not marked");
    }

    // review-B 확인3: a new design (twice) keeps asked_objects, the open question whose move comes again and the moves going on
    static void KeepAcross()
    {
        var r1 = Applied(null, Judged(Room()), Now);
        r1.AskedObjects.Add(new AskedObject { X = 0, Y = 1, Item = "CookingPot", Answer = "no", Unix = Now });
        var f1 = r1.Moves.Find(m => m.Item == "Furnace");
        var q = new BasePlanMoveAsk { Id = "q1", Shown = true, Unix = Now }; q.Moves.Add(f1.Id); r1.Asks.Add(q); f1.State = "asked"; f1.Ask = "q1";
        var w1 = r1.Moves.Find(m => m.Item == "WoodenWorkBench"); AIBasePlanMove.Claim(w1, "Gemini", Now); AIBasePlanMove.Picked(w1, "Gemini", Now);
        var r2 = Applied(r1, Judged(Room()), Now + 10);
        var r3 = Applied(r2, Judged(Room()), Now + 20);
        Program.Check(r3.AskedObjects.Exists(o => o.Item == "CookingPot" && o.Answer == "no") && r3.Asks.Exists(x => x.Id == "q1" && x.State == "open") && r3.Moves.Exists(m => m.Id == w1.Id && m.State == "carry")
                      && r3.Moves.Exists(m => m.Item == "Furnace" && m.State == "asked" && m.Ask == "q1"),
            "BASEPLANMOVE across designs (review-B 확인3): after two new designs the asked objects, the open question (its move inherited) and the carried move are all still there");
    }

    // ②단계 N9 test command 'move' (HEAD 결정 2): a move put in by hand — owner by the record, the target a free fitting slot of its zone, an
    // AI's ok, a person's planned with its target kept; no slot → why; the same object twice → refused
    static void InjectTest()
    {
        var r = Applied(null, Judged(Room()), Now);
        var led = new AIPlacedObjects(); led.Note(8, 1, "Anvil", "Claude", "ai", Now - 9000, 0, Bases);
        var ai = AIBasePlanMove.Inject(r, "Anvil", 8, 1, 1, 1, "craft", led, Now, out string w1);
        var person = AIBasePlanMove.Inject(r, "CookingPot", -6, 5, 1, 1, null, led, Now, out string w2);
        var again = AIBasePlanMove.Inject(r, "CookingPot", -6, 5, 1, 1, null, led, Now, out string w3);
        var none = AIBasePlanMove.Inject(new BasePlanRecord(), "Furnace", 1, 1, 1, 1, null, null, Now, out string w4);
        Program.Check(ai != null && ai.State == "ok" && ai.Owner == "ai" && ai.ToZone == "craft" && r.Slots.Find(s => s.Id == ai.To)?.ForMove == ai.Id
                      && person != null && person.State == "planned" && person.Owner == "unknown" && r.Slots.Find(s => s.Id == person.To)?.ForMove == person.Id && person.Id != ai.Id
                      && again == null && w3 == "이미 옮기는 중" && none == null && w4.Contains("빈 자리가 없음"),
            $"BASEPLANMOVE inject (test command move): an AI's object ok, a person's planned with its target kept; twice refused; no slot → why ({w1}{w2})");
    }
}
