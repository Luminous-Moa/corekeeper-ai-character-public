// DGF: 기지 벽 파고 메우기 (2026-11-17, scope.md 4-2 커밋 1; 사용자: "벽 못파게 바꾸지 말고 파고 메우게", "기지는 다 공통", "나갈 길이
// 벽뿐이면 그냥 파고 나가야지"). Core/AIDigFill.cs:
//   decide    the closed way none / N tiles longer → dig and fill; within N → the closed way; no block and no bag room → not dug;
//             trapped → dug whatever; no way even open → nothing; N = int.MaxValue → only when no closed way
//   due       past 1.5 and off the way left; the walk over: the body off the cell
//   order     every cell filled; blocks short → the inner ring first
//   block     the broken wall's own block first, else any wall block in the bag, else none
//   debt      one item per cell, settle by walls, rows spend the bag inner first, no block → noBlock; the outside entry
//   walk      (커밋 2) the dig walk: closed first, Decide on the open plan, the band cells mined noted, filled past them by a child
//             PlaceSkill (inner first), owed when not; the move branch only (the gather branch behind GatherWalksOn); not a walk that ends
//             when the way opens (a fight's dig, B4 as before)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class DigFillTests
{
    static void C(bool ok, string what) => Program.Check(ok, what);
    public static void Run() { Decide(); Due(); Order(); Block(); Depth(); Debt(); WalkRules(); WalkState(); Walk(); Others(); Common(); Review2(); Review3(); Review4(); Review6(); Review7(); Review8(); Review9(); Review10(); }
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));

    // 검수 1 중5: the walk's own choices as Core functions, run as behaviour (not source text)
    static void WalkRules()
    {
        // 하1: the open way is planned only when the closed way was held by the band and could be more than N longer than any open way
        C(DigFillRules.PlanOpen(true, true, false, false, true, -1, 10), "DGF plan-open: no closed way and it asked the band → the open way is planned");
        C(!DigFillRules.PlanOpen(true, true, false, false, true, 28, 10), "DGF plan-open (하1): closed 28, straight 10 (18 ≤ N) → no second plan");
        C(DigFillRules.PlanOpen(true, true, false, false, true, 31, 10), "DGF plan-open: closed 31, straight 10 → the open way is planned");
        C(!DigFillRules.PlanOpen(true, true, false, false, false, -1, 10), "DGF plan-open: the closed planning asked no band cell → none");
        C(!DigFillRules.PlanOpen(false, true, false, false, true, -1, 10) && !DigFillRules.PlanOpen(true, false, false, false, true, -1, 10)
            && !DigFillRules.PlanOpen(true, true, false, true, true, -1, 10) && !DigFillRules.PlanOpen(true, true, true, false, true, -1, 10),
            "DGF plan-open: off (digfill.off), not a fill walk, a way-opens walk, already in fill mode → none");
        C(DigFillRules.LowerBound(0, 0, 3, -7) == 7, "DGF plan-open: the straight lower bound (Chebyshev)");
        var sw = DigFillRules.Switch(-1, 12, false, true, true);
        C(!sw.Dig && sw.Why.Contains("깨지 않음"), "DGF switch: an open way that breaks no band cell decides nothing");
        C(DigFillRules.Switch(-1, 12, true, true, false).Dig && !DigFillRules.Switch(30, 12, true, true, true).Dig, "DGF switch: else Decide (none → dig; 18 longer → closed)");
        // M6 (검수 변이): the way left
        var path = new List<(int x, int y)> { (0, 0), (0, -1), (0, -2), (0, -3), (0, -4) };
        var left = DigFillRules.WayLeft(path, 0f, -1.1f);
        C(left.Count == 3 && left.Contains((0, -2)) && !left.Contains((0, -1)) && !left.Contains((0, 0)), "DGF way-left: the tiles after the one nearest the body");
        // 중1·중2: what a mined cell is
        C(DigFillRules.OnMined(true, true, true, true, false, false) == DigFillRules.Mined.Fill, "DGF mined: a band cell in fill mode → filled once past");
        C(DigFillRules.OnMined(true, true, true, true, true, false) == DigFillRules.Mined.Owe, "DGF mined (중1): a way-opens walk → owed, not filled (the way stays open for the walk after)");
        C(DigFillRules.OnMined(true, true, true, true, false, true) == DigFillRules.Mined.Owe, "DGF mined (중2): the target cell itself (a band ore) → owed");
        C(DigFillRules.OnMined(true, true, true, false, true, false) == DigFillRules.Mined.Owe, "DGF mined (중1): trapped way-opens walk (no fill mode, band let open) → owed");
        C(DigFillRules.OnMined(true, true, false, true, false, false) == DigFillRules.Mined.None && DigFillRules.OnMined(false, true, true, true, false, false) == DigFillRules.Mined.None,
            "DGF mined: not a band cell, or digfill.off → nothing noted");
        // 중3 (순서): farthest from the body first
        var due = new[] { new DigFillCell { X = 0, Y = -1, Depth = 1, Order = 1 }, new DigFillCell { X = 0, Y = -2, Depth = 2, Order = 2 } };
        var outFirst = DigFillRules.FillOrder(due, -1, 0f, -4f, out _);
        var inFirst = DigFillRules.FillOrder(due, -1, 0f, 1f, out _);
        C(outFirst[0].Y == -1 && outFirst[1].Y == -2 && inFirst[0].Y == -2 && inFirst[1].Y == -1,
            "DGF order (중3): going out the inner cell first (placed from the outer hole), going in the outer cell first (placed from the inner hole)");
        var one = DigFillRules.FillOrder(due, 1, 0f, 1f, out var lo);
        C(one.Count == 1 && one[0].Y == -1 && lo.Count == 1, "DGF order: blocks short → the inner ring still first");
        // HEAD 요청: a walk that breaks no wall never digs
        C(!DigFillRules.Decide(-1, 12, true, true, false, walkOnly: true).Dig && !DigFillRules.Decide(-1, 12, true, true, true, walkOnly: true).Dig,
            "DGF decide walkOnly: a walk that breaks no wall never digs and fills, trapped or not");
    }

    sealed class P { public int Tiles; public bool Band; public string Name; }
    static void WalkState()
    {
        int asked = 0; int opened = 0; string log = "";
        P closedP = null; var openP = new P { Tiles = 12, Band = true, Name = "open" };
        DigFillWalk W(bool fillOn = true, bool oie = false) => new DigFillWalk { FillOn = fillOn, OpenIsEnough = oie };
        P Plan(DigFillWalk w, P closed, int askInc, int lb = 5, bool have = true, bool room = true)
            => w.Plan(() => { asked += askInc; return closed; }, () => asked, lb, () => { opened++; return openP; }, p => p.Tiles, p => p.Band, () => have, p => room, l => log = l);
        // M3 (검수 변이): the switch only when Decide says dig
        var w1 = W(); var r = Plan(w1, null, 1);
        C(r == openP && w1.FillMode && log.Contains("dig-fill on"), "DGF walk-state: no closed way → the open plan, fill mode on");
        var w2 = W(); closedP = new P { Tiles = 30, Name = "closed" }; opened = 0; r = Plan(w2, closedP, 1);
        C(r == closedP && !w2.FillMode && opened == 1 && w2.Why.Contains("닫은 길로 감"), "DGF walk-state (M3): closed 30 vs open 12 (18 ≤ N) → the closed plan, no fill mode");
        var w3 = W(); opened = 0; r = Plan(w3, new P { Tiles = 20 }, 1, lb: 10);
        C(r.Tiles == 20 && opened == 0, "DGF walk-state (하1): closed near the straight line → the open way not planned");
        var w4 = W(); opened = 0; r = Plan(w4, null, 0);
        C(r == null && opened == 0 && !w4.FillMode, "DGF walk-state: the closed planning asked no band cell → as before (no second plan)");
        var w5 = W(); r = Plan(w5, null, 1, have: false, room: false);
        C(r == null && !w5.FillMode && w5.Why.Contains("파지 않음"), "DGF walk-state: no block, no bag room → refused, the closed result (none)");
        // 중4: off = as 3dfeb954 — the closed plan only, nothing noted
        DigFillRules.On = false;
        var w6 = W(); opened = 0; r = Plan(w6, null, 1);
        var k6 = w6.Mined(0, -1, 9, 1, true, false);
        bool t6 = w6.StartTrapped(true);
        DigFillRules.On = true;
        C(r == null && opened == 0 && !w6.FillMode && k6 == DigFillRules.Mined.None && !t6 && !w6.AnyOpen,
            "DGF off (중4, digfill.off): the closed plan only (no open plan, no fill mode), no cell noted, trapped not turned into fill — the walk as 3dfeb954");
        // the cells: noted, due past them off the way left (M6), filled farthest first, owed at the end (M4)
        var w7 = W(); Plan(w7, null, 1);
        w7.Mined(0, -1, 9, 1, true, false); w7.Mined(0, -2, 9, 2, true, false);
        var path = new List<(int x, int y)> { (0, 0), (0, -1), (0, -2), (0, -3), (0, -4), (0, -5) };
        var bag = new List<(int id, int n)> { (9, 5) };
        C(w7.Due(0f, -2.0f, path, false).Count == 0, "DGF walk-state: on the cell's next tile → nothing due yet");
        var back = new List<(int x, int y)> { (0, -3), (0, -2), (0, -1), (0, 0) };   // the way goes back through them
        C(w7.Due(0f, -3.6f, back, false).Count == 0, "DGF walk-state (M6): cells on the way left are not filled (walked through again)");
        var owe = new List<DigFillCell>();
        bool n1 = w7.NextFill(0f, -3.6f, path, false, bag, owe, out var c1, out int b1);
        C(n1 && c1.Y == -1 && b1 == 9 && w7.Filling && w7.Dug.Count == 1, "DGF walk-state: past both going out → the inner cell first (from the outer hole), its own block");
        w7.FillEnded(true);
        C(w7.FilledN == 1 && !w7.Filling, "DGF walk-state: a fill done is counted");
        bool n2 = w7.NextFill(0f, -3.6f, path, false, new List<(int, int)>(), owe, out _, out _);
        C(!n2 && owe.Count == 1 && owe[0].Y == -2 && w7.Dug.Count == 0, "DGF walk-state: no block left → the outer cell owed");
        var w8 = W(); Plan(w8, null, 1);
        w8.Mined(3, -1, 9, 1, true, false); w8.Mined(3, -2, 9, 2, true, true);   // the second is the target cell: owed
        w8.NextFill(3f, -5f, null, true, bag, null, out _, out _);   // a fill running when the walk is cut
        var end = w8.EndOwes();
        C(end.Count == 2 && end.Exists(e => e.Y == -1) && end.Exists(e => e.Y == -2) && !w8.AnyOpen,
            "DGF walk-state (M4, 중2): at the end every open cell is owed — the fill running and the target cell, whatever the end");
        var w9 = W(oie: true); w9.Mined(5, -1, 9, 1, true, false);
        C(w9.Due(5f, -9f, null, true).Count == 0 && w9.EndOwes().Count == 1, "DGF walk-state (중1): a way-opens walk fills nothing in the walk, owes its cell");
        // 채집 대화 요청 3: a trapped walk fills on the way out in the same place — a gather walk too once its flag turns FillOn on
        bool was = DigFillRules.GatherWalksOn; DigFillRules.GatherWalksOn = true;
        var wg = W(fillOn: DigFillRules.GatherWalksOn);
        bool tg = wg.StartTrapped(true);
        wg.Mined(7, -1, 9, 1, true, false);
        bool ng = wg.NextFill(7f, -3f, new List<(int, int)> { (7, 0), (7, -1), (7, -2), (7, -3) }, false, bag, null, out var cg, out _);
        DigFillRules.GatherWalksOn = was;
        C(tg && wg.FillMode && ng && cg.Y == -1, "DGF trapped (채집 요청 3): with the gather flag on, a gather walk that starts trapped digs out and fills the cell once out (the same walk state)");
        C(!W(oie: true).StartTrapped(true), "DGF trapped: a way-opens walk that starts trapped does not fill (owed instead)");
    }

    static void Walk()
    {
        string tn = Src("AITunnel.cs"), bw = Src("AIBrain.BaseWalls.cs"), br = Src("AIBrain.cs"), dec = Src("AIDecisions.cs");
        C(tn.Contains("if (!TryPlan(server, player, out var plan, out string why))") && tn.Contains("if (!TryPlan(server, player, out plan, out string why)) return true;") && tn.Contains("plan = PlanWay(server, player, out why, t, _pendingAsk0);"), "DGF walk: Start and every replan plan through PlanWay (closed first; 모드성능 S5: via TryPlan, the closed plan searched on the path worker)");
        C(tn.Contains("got = _fw.Plan(closed, () => _baseHits + _fw.Asked, DigFillRules.LowerBound(me.x, me.y, _target.x, _target.y),"), "DGF walk: PlanWay is the Core walk state's Plan (the choices tested above)");
        C(tn.Contains("if (_fw.OpenedNow)   // 검수 4 중1") && tn.Contains("CloseWall = OpenClose; _allowEdge = true; EdgeOk = null;"), "DGF walk: fill mode opens the band for the rest of the walk");
        C(tn.Contains("_fw.FillOn = FillOn && DigFillRules.On && (FillBand != null || _othersFill != null || _sealFill != null); _fw.OpenIsEnough = _openIsEnough;") && tn.Contains("if (_fw.StartTrapped(FillTrapped))")
            && tn.Contains("CloseWall = _fw.TrappedCloser(baseClose, _preClose, OthersOrSeal);")   /* 기지 넓히기 고침4 on ⑪-2 검수 하1: the seal walls with someone else's */ && tn.Contains("if (_fw.FillOn && _othersWall != null) CloseWall = _fw.CountOthers(_othersWall, CloseWall);"),
            "DGF walk: the walk state takes the hook's flags; trapped through StartTrapped (its closer TrappedCloser); someone else's walls counted by CountOthers");
        C(tn.Contains("_othersFill = _othersWall ?? OthersFillFor?.Invoke(server, player);") && tn.Contains("if (_fw.Interrupt(true, now, bp.x, bp.z, PathNow))"), "DGF walk (검수 2 중1·M): someone else's walls are fill cells of every filling walk; the walking cut is the walk state's");
        C(tn.Contains("if (TryFill(server, player, now, true)) return true;") && tn.Contains("if (TryFill(server, player, now, false)) return true;"), "DGF walk: fills after a mine (past) and before the walk ends (walk over)");
        C(tn.Contains("bool next = _fw.NextFill(pos.x, pos.z, PathNow(), walkOver, bag, owe, out var cell, out int block);") && tn.Contains("new PlaceSkill((ObjectID)block, t) { Key = $\"digfill:{cell.X},{cell.Y}\" }"), "DGF walk: the next fill is the walk state's, placed by the existing PlaceSkill");
        C(tn.Contains("_childMine = !brk && _fw.FillOn && IsFillCell(w.p, w.obj); _childPlaced = _childMine && !IsBandCell(w.p);") && tn.Contains("var k = _fw.Mined(_childTarget.x, _childTarget.y, (int)_childObj, DigFillRules.Depth(FillPlans, _childTarget.x, _childTarget.y), true, _targetIsWall && math.all(_childTarget == _target), _childPlaced);"),
            "DGF walk (중1·중2): every band cell mined goes to the walk state (the target and a way-opens walk too)");
        C(tn.Contains("DigFillRules.Line(\"opened\"") && tn.Contains("DigFillRules.Line(\"filled\"") && tn.Contains("DigFillRules.Line(\"left-open\""), "DGF walk: log lines opened / filled / left-open");
        int cl = tn.IndexOf("public override void Cleanup(World server)", tn.IndexOf("public class TunnelSkill", StringComparison.Ordinal), StringComparison.Ordinal);
        int ow = tn.IndexOf("        if (_fw.AnyOpen)\n", cl, StringComparison.Ordinal);
        C(cl > 0 && ow > cl && tn.IndexOf("foreach (var c in _fw.EndOwes()) Owe(c, why);", cl, StringComparison.Ordinal) > ow,
            "DGF debt walk (M4): Cleanup owes every open cell whatever the end (no status condition)");
        C(tn.Contains("DigFillDebt.Of(_who).Add(c.X, c.Y, c.Obj, c.Depth, Key, why, c.Placed);"), "DGF debt walk: owed per character (its id at Start)");
        C(tn.Contains("if (place is PlaceSkill ps && ps.TileFault)") && tn.Contains("AIPlanner.AddEvent(DigFillDebt.DropEvent(c.X, c.Y,"), "DGF walk (중3): a fill the tile cannot take is not owed, told upward once");
        C(bw.Contains("sk.FillOn = DigFillRules.WalkFillOn(DigFillRules.On, GatherScriptInCharge, DigFillRules.GatherWalksOn, move);") && bw.Contains("sk.FillTrapped = DigFillRules.HookTrapped(sk.FillOn, trapped);") && !DigFillRules.GatherWalksOn, "DGF walk: the move branch only, none with digfill.off; the gather script's walks wait for GatherWalksOn (off)");
        C(bw.Contains("\"AIPlayers\", \"digfill.off\")") && bw.Contains("DigFillRules.On = !off;") && bw.Contains("        DigFillSwitchRead();   // 기지벽 파고메우기 검수 1 중4\n        bool move = ") && DigFillRules.On, "DGF off (중4): AIPlayers/digfill.off sets DigFillRules.On false (default on)");
        // 커밋 3: the debt and its rows
        string cand = Src("AIBrain.Candidates.cs");
        C(cand.Contains("if (!combatPrep && !menuReuse) { try { AddEdge(AIBrain.DigFillRows(server, player, guardBlocks)); }"), "DGF debt rows: every build (not a combat prep) offers the owed cells after the base keeping's rows");
        C(bw.Contains("if (d.Count == 0 || !DigFillRules.On) return res;"), "DGF debt rows: none with digfill.off");
        C(bw.Contains("int gone = d.Settle(c => tr.HasWall(new int2(c.x, c.y), out _, out _, out _));") && bw.Contains("kind = \"place\", key = $\"place:{id}@{t.x},{t.y}\", itemId = id, tile = t, placeAt = true, progress = false, targetLabel = DigFillDebt.RowTag,")
            && bw.Contains("desc = DigFillDebt.RowDesc(t.x, t.y, id.ToString(), r.it.Why, r.it.Placed),"), "DGF debt rows: a cell a wall again dropped; a place row on the tile (the existing PlaceSkill) saying 기지 벽 / 놓인 벽 (x,y) 메우기, tagged basefill");
        C(bw.Contains("if (!it.Told) { it.Told = true; AIPlanner.AddEvent(DigFillDebt.NoBlockEvent(it.X, it.Y, it.Why, it.Placed));"), "DGF debt rows: no wall block → told upward once (AIPlanner.AddEvent), kept for later");
        C(bw.Contains("foreach (var it in expired) DigFillDrop(it.X, it.Y, it.Obj,") && br.Contains("DigFillDebtEnded(s);") && bw.Contains("if (d.Failed(x, y, ps.TileFault)) DigFillDrop("),
            "DGF debt rows (중3): expired items and a debt place that failed at its limit or on the tile are dropped and told");
    }

    static void Decide()
    {
        var v = DigFillRules.Decide(-1, 12, true, false, false);
        C(v.Dig && !v.Refused && v.Why.Contains("닫은 길 없음"), $"DGF decide: no closed way, a block → dig and fill ({v.Why})");
        v = DigFillRules.Decide(40, 12, false, true, false);
        C(v.Dig && v.Why.Contains("28칸 김"), $"DGF decide: closed 40 vs open 12 (28 > 20), bag room → dig ({v.Why})");
        v = DigFillRules.Decide(32, 12, true, true, false);
        C(!v.Dig && !v.Refused && v.Why.Contains("닫은 길로 감"), $"DGF decide: closed 32 vs open 12 (20, not more than N) → the closed way ({v.Why})");
        v = DigFillRules.Decide(33, 12, true, true, false);
        C(v.Dig, "DGF decide: 21 longer → dig");
        v = DigFillRules.Decide(-1, 12, false, false, false);
        C(!v.Dig && v.Refused && v.Why.Contains("파지 않음"), $"DGF decide: no block, no bag room → not dug ({v.Why})");
        v = DigFillRules.Decide(-1, 12, false, false, true);
        C(v.Dig && v.Why.Contains("갇힘"), $"DGF decide: trapped → dug whatever the blocks ({v.Why})");
        v = DigFillRules.Decide(5, 12, false, false, true);
        C(v.Dig, "DGF decide: trapped with a (stale) closed way → dug");
        v = DigFillRules.Decide(-1, -1, true, true, false);
        C(!v.Dig && !v.Refused, "DGF decide: no way even with the band open → nothing");
        v = DigFillRules.Decide(500, 12, true, true, false, int.MaxValue);
        C(!v.Dig, "DGF decide: N = int.MaxValue — a closed way however long is taken");
        v = DigFillRules.Decide(-1, 12, true, true, false, int.MaxValue);
        C(v.Dig, "DGF decide: N = int.MaxValue — no closed way → dig");
        C(DigFillRules.LongerTiles == 20, "DGF decide: N defaults to 20");
    }

    static void Due()
    {
        var left = new HashSet<(int x, int y)> { (5, 5), (5, 6) };
        C(!DigFillRules.Due(5, 4, 5f, 5f, left, false), "DGF due: 1 tile past → not yet");
        C(DigFillRules.Due(5, 3, 5f, 4.6f, null, false), "DGF due: 1.6 past → due");
        C(!DigFillRules.Due(5, 6, 5f, 3f, left, false), "DGF due: on the way left → not filled (walked through again)");
        C(DigFillRules.Due(5, 4, 5f, 5f, left, true), "DGF due: walk over, body one tile off → due");
        C(!DigFillRules.Due(5, 4, 5.2f, 4.3f, left, true), "DGF due: walk over, body in the cell → not");
    }

    static void Order()
    {
        var cells = new[] { new DigFillCell { X = 0, Y = -2, Depth = 2, Order = 1 }, new DigFillCell { X = 0, Y = -1, Depth = 1, Order = 0 }, new DigFillCell { X = 1, Y = -2, Depth = 2, Order = 2 } };
        var f = DigFillRules.FillOrder(cells, -1, out var open);
        C(f.Count == 3 && open.Count == 0 && f[0].Y == -1, "DGF order: every dug cell filled, the inner one first");
        f = DigFillRules.FillOrder(cells, 1, out open);
        C(f.Count == 1 && f[0].Y == -1 && open.Count == 2, "DGF order: one block → the inner cell, the outer two left open");
        f = DigFillRules.FillOrder(cells, 0, out open);
        C(f.Count == 0 && open.Count == 3, "DGF order: no block → all left open");
    }

    static void Block()
    {
        var bag = new List<(int id, int n)> { (7, 3), (9, 2) };
        C(DigFillRules.PickBlock(9, bag) == 9, "DGF block: the broken wall's own block first");
        C(DigFillRules.PickBlock(11, bag) == 7, "DGF block: else any wall block in the bag");
        C(DigFillRules.PickBlock(9, new List<(int, int)> { (9, 0) }) == -1, "DGF block: none");
        C(DigFillRules.Blocks(bag) == 5, "DGF block: the count of wall blocks");
    }

    static void Depth()
    {
        var inside = new List<(int, int)>(); for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) inside.Add((x, y));
        var plans = new List<BasePlanMap> { BasePlanMap.From(inside, null, null, null) };
        C(DigFillRules.Depth(plans, 2, -1) == 1 && DigFillRules.Depth(plans, 2, -2) == 2 && DigFillRules.Depth(plans, -1, -1) == 2, "DGF depth: the ring next to the room is inner (1), the outer ring and the corner 2");
        string l = DigFillRules.Line("filled", 2, -1, "WallDirtBlock", "");
        C(l == "base wall (2,-1) filled block=WallDirtBlock", $"DGF line: {l}");
    }

    static void Debt()
    {
        DigFillDebt.ClearAll();
        var d = DigFillDebt.Of("a");
        d.Add(1, -2, 9, 2, "walk", "싸움으로 끊김"); d.Add(1, -1, 9, 1, "walk", "싸움으로 끊김"); d.Add(1, -2, 7, 2, "walk", "again");
        C(d.Count == 2 && d.Items.First(i => i.Y == -2).Obj == 7, "DGF debt: one item per cell (the later block kept)");
        C(DigFillDebt.Of("b").Count == 0, "DGF debt: per character");
        var rows = d.Rows(new List<(int, int)> { (9, 1) }, 0f, out var nb, out _);
        C(rows.Count == 1 && rows[0].it.Y == -1 && rows[0].block == 9 && nb.Count == 1 && nb[0].Y == -2, "DGF debt: one block → the inner cell's row; the outer in noBlock");
        rows = d.Rows(new List<(int, int)> { (9, 1), (7, 4) }, 0f, out nb, out _);
        C(rows.Count == 2 && nb.Count == 0 && rows.First(r => r.it.Y == -2).block == 7, "DGF debt: own block per cell when there");
        int gone = d.Settle(c => c == (1, -1));
        C(gone == 1 && d.Count == 1 && !d.Has(1, -1), "DGF debt: a cell found a wall again is dropped");
        C(d.Remove(1, -2) && d.Count == 0, "DGF debt: remove");
        DigFillDebt.AddFromOutside("g", 3, -1, 9, "gather");
        var g = DigFillDebt.Of("g");
        C(g.Count == 1 && g.Items[0].Source == "gather" && g.Items[0].Obj == 9 && g.Items[0].Depth == 2, "DGF debt: the outside entry (cell and block) owes the cell");
        C(DigFillDebt.RowDesc(3, -1, "흙 블록", "").StartsWith("기지 벽 (3,-1) 메우기"), "DGF debt: the row says 기지 벽 (x,y) 메우기");
        // 채집 대화 요청 2 (모양): why and the row tag
        DigFillDebt.AddFromOutside("g", 4, -1, 9, "gather", "광석 캔 칸");
        var g4 = g.Items.First(i => i.X == 4);
        C(g4.Why == "광석 캔 칸" && DigFillDebt.RowDesc(4, -1, "x", g4.Why).Contains("광석 캔 칸") && DigFillDebt.RowTag == "basefill", "DGF debt: AddFromOutside takes the row's sentence (why); every debt row is tagged basefill");
        // 검수 1 중3: tries and expiry
        var t = DigFillDebt.Of("t"); t.Add(1, 1, 9, 1, "walk", "x");
        C(!t.Failed(1, 1, false) && !t.Failed(1, 1, false) && t.Failed(1, 1, false) && t.Count == 0, "DGF debt (중3): dropped at the third failed place (DebtTries)");
        t.Add(2, 2, 9, 1, "walk", "x");
        C(t.Failed(2, 2, true) && t.Count == 0, "DGF debt (중3): a place the tile cannot take (object, water, no stand) drops it at once");
        C(!t.Failed(9, 9, true), "DGF debt: not an owed cell → nothing");
        t.Add(3, 3, 9, 1, "walk", "x");
        t.Rows(new List<(int, int)> { (9, 1) }, 100f, out _, out var ex0);
        var rr = t.Rows(new List<(int, int)> { (9, 1) }, 100f + DigFillRules.DebtSeconds + 1f, out _, out var ex1);
        C(ex0.Count == 0 && ex1.Count == 1 && rr.Count == 0 && t.Count == 0, "DGF debt (중3): expired DebtSeconds after first offered — no row, given to the caller to tell");
        DigFillDebt.ClearAll();
    }

    // 커밋 5 (사용자 결정: 기지 밖에 놓인 벽도 같은 규칙): the move rules pick a way past someone else's walls (the walk digs and fills them); the
    // one-wall place-back rule is not run; digfill.off: as before (MVG runs with it)
    static void Others()
    {
        MoveRunRow Row(int others, int band) => new MoveRunRow { Kind = "dig", Key = "dig:0,50", ExKey = "dig:0,50", X = 0, Y = 50, Dist = 30, Progress = true, Dest = true, DestSteps = 30, DestWalls = 2,
            OthersWalls = others, OthersAt = others > 0 ? "(0,40)" : "", OthersCanClose = true, OthersObj = 1234, BandWalls = band, BandAt = band > 0 ? "(0,41)" : "" };
        MoveRunFacts F() => new MoveRunFacts { Step = GoalKind.Home, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f, RunningKey = "", SeenCells = 100,
            HasDest = true, DestX = 0f, DestY = 52f, DestLabel = "시험 장소", BlocksInBag = 10 };
        var P = MoveRunParams.Default;
        var two = new MoveRunState(401).Decide(new List<MoveRow> { Row(2, 1), new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" } }, F(), P);
        var one = new MoveRunState(402).Decide(new List<MoveRow> { Row(1, 0), new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" } }, F(), P);
        C(two.Index == 0 && two.Rule == "M-목적지로" && two.Why.Contains("남이 지은 벽을 파고 지나간 뒤 메우는 선택지") && one.Rule == "M-목적지로" && !one.PlaceBack,
            $"DGF others (커밋 5): a way past two walls someone else made and a base wall is picked ({two.Rule}); one such wall — the walk's own fill, not the old place-back rule ({one.Rule})");
        DigFillRules.On = false;
        var off = new MoveRunState(402).Decide(new List<MoveRow> { Row(1, 0), new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" } }, F(), P);
        DigFillRules.On = true;
        C(off.Rule == "M-남의벽지나다시막음", $"DGF others: digfill.off — the old one-wall rule as before ({off.Rule})");
        string tn = Src("AITunnel.cs"), ms = Src("AIBrain.MoveScript.cs"), bw = Src("AIBrain.BaseWalls.cs");
        C(tn.Contains("_preClose = preClose; _othersWall = CloseWall != preClose ? CloseWall : null;") && tn.Contains("private bool IsFillCell(int2 p, ObjectID obj) => IsBandCell(p) || _othersFill != null && _othersFill(p, obj) || _sealFill != null && _sealFill(p, obj);")   /* 기지 넓히기 고침4 on ⑪-2: the seal walls a fill source too */
            && tn.Contains("private Func<int2, ObjectID, bool> OpenClose => _othersWall != null ? _preClose : _otherClose;"), "DGF others wiring: the move rules' walls someone else made are fill cells of the walk; the open way opens them (a step script's own walls stay closed)");
        C(ms.Contains("internal static bool MoveScriptOthersWall(World server, Entity player, int2 p, int tileset)\n    {\n        if (DigFillRules.On) return false;") && bw.Contains("if (sk != null) sk.FillOn = DigFillRules.WalkFillOn(DigFillRules.On, GatherScriptInCharge, DigFillRules.GatherWalksOn, move);")
            && ms.Contains("TunnelSkill.OthersFillFor = (s, p) => MoveOthersCloser(s, p, null);"),
            "DGF others wiring: the map verdict and the blind check refuse no such wall with digfill on; a walk fills with no base plan too");
    }

    // C1 (공용): the gather dig way (AIBrain.MoveCommonDigWay) from the walk's own verdict; no baseWall mark
    static void Common()
    {
        var dig = DigFillRules.Decide(-1, 12, true, true, false); var near = DigFillRules.Decide(20, 12, true, true, false); var refused = DigFillRules.Decide(-1, 12, false, false, false);
        C(DigFillRules.CommonWay(dig, false) == MoveStepRules.DigWay.Open && DigFillRules.CommonTag(dig, false, true) == null, "DGF C1: no closed way, a block → the build's plan (the walk digs and fills), no mark");
        C(DigFillRules.CommonWay(near, true) == MoveStepRules.DigWay.Closed && DigFillRules.CommonTag(near, true, true) == null, "DGF C1: a closed way within N → the closed way");
        C(DigFillRules.CommonWay(refused, false) == MoveStepRules.DigWay.None && DigFillRules.CommonTag(refused, false, true) == null && DigFillRules.CommonTag(refused, false, false) == MoveStepRules.NoWayOthersWall,
            "DGF C1: refused → none; the baseWall mark gone, othersWall kept past someone else's wall only");
        string ms = Src("AIBrain.MoveScript.cs");
        C(ms.Contains("if (DigFillRules.WalkFillOn(DigFillRules.On, GatherScriptInCharge, DigFillRules.GatherWalksOn, BasePlanMap.MoveWalkCloseOn(WalkBandOn, false))) DigFillCommonWay(server, player, plan, rp, rwhy, at, baseOn, ref pick, ref tag, ref why);") && ms.Contains("var v = DigFillRules.Decide(rp != null ? rp.path.Count : -1, plan.path.Count, have, room, false);")
            && ms.Contains("var way = pick == MoveStepRules.DigWay.Closed ? rp : pick == MoveStepRules.DigWay.Open ? plan : null;"), "DGF C1 wiring: MoveCommonDigWay asks DigFillRules.Decide with digfill on (off: as before)");
    }

    // 검수 2 (review-2.md): 상1 trapped scenes, 중1 someone else's walls in every filling walk, 중2 one fill condition, 중4 words, 중5 the game
    // wiring's choices as Core behaviour (I B9, K the asks of someone else's walls, M the walking cut, P the dig rows, R the hook's trapped)
    static int Ring(int x, int y) { int dx = Math.Max(0 - x, x - 4), dy = Math.Max(0 - y, y - 4); return Math.Max(Math.Max(dx, dy), 0); }   // a room 0..4, its ring at 1
    static bool Reach((int x, int y) from, (int x, int y) to, Func<(int x, int y), bool> closed)
    {
        var seen = new HashSet<(int x, int y)> { from }; var q = new Queue<(int x, int y)>(); q.Enqueue(from);
        while (q.Count > 0)
        {
            var c = q.Dequeue(); if (c == to) return true;
            foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) })
            {
                if (Ring(n.Item1, n.Item2) > 8 || seen.Contains(n) || closed != null && closed(n)) continue;
                seen.Add(n); q.Enqueue(n);
            }
        }
        return false;
    }
    // the map verdict's cell rule as AIBrain.Candidates.Explore.cs JudgeDigs has it (the lines pinned below): own edge, someone else's wall (off only), band (off only)
    static (bool trapped, int picked) Verdict(bool ownBase, bool others, bool on)
    {
        var inside = new List<(int, int)>(); for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) inside.Add((x, y));
        var plan = BasePlanMap.From(inside, null, null, null, ownBase ? "claude" : "host"); var plans = new List<BasePlanMap> { plan };
        bool Wall((int x, int y) c) => Ring(c.x, c.y) == 1 || Ring(c.x, c.y) > 8;
        var lk = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), c => Ring(c.X, c.Y) > 8 ? -1 : Wall((c.X, c.Y)) ? 0 : 1, 24);
        bool planFilter = true, edgeRule = true, moveOthers = true;
        Func<AITravelRules.Cell, int> hits = c =>
        {
            if (!Wall((c.X, c.Y))) return 0;
            if (edgeRule && ownBase && plan.Near(c.X, c.Y)) return 0;
            if (moveOthers && others && !DigFillRules.On && Ring(c.X, c.Y) == 1) return 0;   // MoveScriptOthersWall: false with digfill on
            if (planFilter && !DigFillRules.On && BasePlanMap.InAnyBaseWall(plans, c.X, c.Y, Wall)) return 0;
            return 1;
        };
        bool was = DigFillRules.On; DigFillRules.On = on;
        try
        {
            var digs = lk.Digs(hits, 1); bool trapped = false;
            if (planFilter && digs.Count == 0 && BasePlanMap.InAnyReach(plans, 2, 2))
            {
                planFilter = false; moveOthers = false; edgeRule = false;
                var w0 = lk.Digs(hits, 2);
                string way = w0.Count > 0 ? BasePlanMap.WayOut(plans, 2, 2, lk.Walk.New, c => lk.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, c => lk.State(new AITravelRules.Cell(c.x, c.y)) == 1, new List<(int x, int y)>(), Wall) : "";
                trapped = w0.Count > 0 && BasePlanMap.Trapped(way, false);
                if (trapped) digs = MoveStepRules.JudgeDigsOffered(digs, w0, trapped);
            }
            return (trapped, AIExploreJudge.Pick(digs, false, lk.Walk.New).Count);
        }
        finally { DigFillRules.On = was; }
    }
    static void Review2()
    {
        // ---- 상1 (a): the map verdict, digfill on — sealed in the own base: the trapped look lets go of the own edge and offers the dig out;
        // sealed in a stone brick base (someone else's walls): its ring costs as any wall, the dig out offered
        var own = Verdict(true, false, true); var brick = Verdict(false, true, true); var ownOff = Verdict(true, false, false);
        C(own.trapped && own.picked > 0, $"DGF 검수2 상1 own base (on): sealed in — trapped, the dig out offered ({own.picked})");
        C(brick.picked > 0, $"DGF 검수2 상1 stone brick base (on): the dig out through the bricks offered ({brick.picked})");
        C(ownOff.trapped && ownOff.picked > 0, "DGF 검수2 상1 own base (off): as before — trapped, offered");
        string ex = Src("AIBrain.Candidates.Explore.cs");
        C(ex.Contains("if (AIBrain.WalkBandOn) { try { basePlans = AIEdge.BasePlans(); if (basePlans.Count > 0) bandWall = AIBrain.MoveWallReader(server); }") && ex.Contains("if (planFilter && !DigFillRules.On && BasePlanMap.InAnyBaseWall(basePlans, t.x, t.y, bandWall)) return 0;")
            && ex.Contains("if (planFilter && digs.Count == 0 && BasePlanMap.InAnyReach(basePlans, me.x, me.y))") && ex.Contains("if (edgeRule && AIEdge.PlanActive && AIEdge.OpensEdge(t)) return 0;"),
            "DGF 검수2 상1 wiring: the verdict's lines the scene above follows (plans read whenever the walk gate is on, the band costs as any wall with digfill on, the trapped look kept)");
        // ---- 상1 (b): the walk — trapped in the stone brick base: the hook's flags, trapped start, the closer opens someone else's walls
        Func<(int x, int y), bool> ring = c => Ring(c.x, c.y) == 1;
        Func<(int x, int y), object, bool> othersW = (c, o) => ring(c), bandOpen = null;   // the hook's band closer while trapped: open (TrappedWalkCloser until out)
        bool fillOn = DigFillRules.WalkFillOn(true, false, false, true);
        bool fillTrapped = DigFillRules.HookTrapped(fillOn, true);   // R
        var w = new DigFillWalk { FillOn = fillOn };
        var before = w.CountOthers(othersW, bandOpen);   // the closer before the trapped start: someone else's walls closed
        bool startT = w.StartTrapped(fillTrapped);
        var closer = w.TrappedCloser(bandOpen, null);
        C(fillOn && fillTrapped && startT && !Reach((2, 2), (2, 8), c => before(c, null)) && closer == null && Reach((2, 2), (2, 8), c => closer != null && closer(c, null)),
            "DGF 검수2 상1 walk (R): trapped in a stone brick base — the hook passes trapped, the walk starts in fill mode and plans with the bricks open: a way out (closed: none)");
        var ownBand = w.TrappedCloser<(int x, int y), object>((c, o) => false, null);   // own base: the band closer open (TrappedWalkCloser), no walls someone else made
        C(Reach((2, 2), (2, 8), c => ownBand(c, null)), "DGF 검수2 상1 walk: trapped in the own base — the band open, a way out");
        w.Mined(2, 5, 9, 1, true, false, placed: true);
        bool nf = w.NextFill(2f, 7f, new List<(int x, int y)> { (2, 4), (2, 5), (2, 6), (2, 7), (2, 8) }, false, new List<(int, int)> { (9, 3) }, null, out var fc, out _);
        C(nf && fc.Y == 5 && fc.Placed, "DGF 검수2 상1 walk: the brick dug on the way out is filled once out (a placed wall)");
        var pre = w.TrappedCloser<(int x, int y), object>(null, (c, o) => c == (2, 5));
        C(pre != null && pre((2, 5), null) && !pre((0, -1), null), "DGF 검수2 상1 walk: a step script's own closed walls stay closed");
        // ---- K: the asks of someone else's walls are counted (the open way's trigger) — the closed planning holding only bricks
        var wk = new DigFillWalk { FillOn = true }; int opened = 0;
        var ck = wk.CountOthers(othersW, null);
        var got = wk.Plan(() => { Reach((2, 2), (2, 8), c => ck(c, null)); return (string)null; }, () => wk.Asked, 6, () => { opened++; return "open"; }, p => 10, p => true, () => true, p => true, null);
        C(wk.Asked > 0 && opened == 1 && got == "open" && wk.FillMode, $"DGF 검수2 K: the closed planning held by someone else's walls only — asks counted ({wk.Asked}), the open way planned and taken");
        // ---- 중1: a walk the move rules do not close (an errand, a fight, movescript.off, a trapped walk): its bricks dug are owed (not in fill mode)
        var we = new DigFillWalk { FillOn = true };
        C(we.Mined(3, 5, 9, 1, true, false, placed: true) == DigFillRules.Mined.Owe && we.EndOwes().Exists(c => c.Placed && c.Y == 5), "DGF 검수2 중1: a brick dug by a walk not in fill mode is owed at its end (as a band cell)");
        // ---- 중2: one fill condition for the walk's hook and C1
        C(!DigFillRules.WalkFillOn(true, true, false, true) && DigFillRules.WalkFillOn(true, true, true, false) && DigFillRules.WalkFillOn(true, false, false, true) && !DigFillRules.WalkFillOn(false, false, false, true) && !DigFillRules.WalkFillOn(true, false, false, false),
            "DGF 검수2 중2: WalkFillOn — a gather script's walk only with GatherWalksOn (C1 then off: rows as the walk), the move branch otherwise, none off");
        C(!DigFillRules.HookTrapped(false, true) && !DigFillRules.HookTrapped(true, false), "DGF 검수2 R: trapped passed only for a walk that fills");
        // ---- I: B9 — the plain way kept only when the walk would dig
        C(DigFillRules.KeepPlain(true, -1, 12) && DigFillRules.KeepPlain(true, 40, 12) && !DigFillRules.KeepPlain(true, 30, 12) && !DigFillRules.KeepPlain(false, -1, 12),
            "DGF 검수2 I: B9 — no way round or one more than N longer: the plain way stays the row's; within N: the way round; off: as before");
        // ---- P: the dig rows
        C(DigFillRules.BandRowOf(true, 2, false) == DigFillRules.BandRow.Fact && DigFillRules.BandRowOf(false, 2, false) == DigFillRules.BandRow.Out && DigFillRules.BandRowOf(true, 0, false) == DigFillRules.BandRow.Keep
            && DigFillRules.BandRowOf(true, 1, true) == DigFillRules.BandRow.Out && DigFillRules.BandRowOf(true, 0, true) == DigFillRules.BandRow.Out,
            "DGF 검수2 P: a dig row past band cells kept with its fact (on), left out (off); its target a band ore — left out (commit 6 bundle)");
        // ---- M: the walking cut
        var wm = new DigFillWalk { FillOn = true, FillMode = true }; wm.Mined(0, -1, 9, 1, true, false);
        var mp = new List<(int x, int y)> { (0, 0), (0, -1), (0, -2), (0, -3), (0, -4) };
        bool m1 = wm.Interrupt(true, 1f, 0f, -3f, () => mp), m2 = wm.Interrupt(true, 1.1f, 0f, -3f, () => mp), m3 = wm.Interrupt(false, 2f, 0f, -3f, () => mp);
        C(m1 && !m2 && !m3, "DGF 검수2 M: walking 2 past a dug cell — the walk is cut for its fill (once per 0.25 s; not when not walking)");
        // ---- 중4: the words
        C(DigFillDebt.RowDesc(1, 2, "x", "", true).StartsWith("놓인 벽 (1,2) 메우기") && DigFillDebt.RowDesc(1, 2, "x", "").StartsWith("기지 벽 (1,2)") && DigFillDebt.NoBlockEvent(1, 2, "", true).StartsWith("놓인 벽")
            && DigFillDebt.DropEvent(1, 2, "", true).StartsWith("놓인 벽") && !DigFillRules.Decide(-1, 3, true, true, false).Why.Contains("기지") && DigFillRules.WallWords(true, true) == "기지 벽·놓인 벽",
            "DGF 검수2 중4: someone else's wall is said 놓인 벽 (rows, events), a band cell 기지 벽; the verdict's sentence names neither (the caller prefixes it)");
        string tn = Src("AITunnel.cs"), bw = Src("AIBrain.BaseWalls.cs");
        C(tn.Contains("$\" · {DigFillRules.WallWords(_dugBand || !_dugPlaced, _dugPlaced)} {_fw.DugN}칸 파고") && tn.Contains("string w = _whyWord ?? DigFillRules.AskWords(_baseHits > 0 || _fw.BandAsked > 0, _fw.Asked > _fw.BandAsked);") && bw.Contains("internal static bool MoveDetourOff(World server, Entity player) => WalkBandOn && MoveBaseBand(server, player) != null;"),
            "DGF 검수2 중4·중3 wiring: the walk's end sentence and failure reason by the cells' words; MoveDetourOff as 3dfeb954");
    }

    // 검수 3 (review-3.md, 관리 결정: 하1~하4 고침)
    static void Review3()
    {
        Func<(int x, int y), object, bool> bricks = (c, o) => Ring(c.x, c.y) == 1;          // the room's ring: walls someone else made
        Func<(int x, int y), object, bool> fence = (c, o) => c.y == 7 && Math.Abs(c.x) <= 8;    // a fence out of the base, across the way to (2,8)
        // ---- 하1: trapped (a base plan's way-out read) with no wall block and no bag room — dug whatever (D3), the cells owed, the walk does not fail
        var w1 = new DigFillWalk { FillOn = true };
        bool t1 = w1.StartTrapped(DigFillRules.HookTrapped(true, true));
        var c1 = w1.TrappedCloser<(int x, int y), object>(null, null, bricks);
        bool out1 = Reach((2, 2), (2, 6), c => c1 != null && c1(c, null));
        w1.Mined(2, 5, 9, 1, true, false, placed: true);
        var owe1 = new List<DigFillCell>();
        bool n1 = w1.NextFill(2f, 6.9f, new List<(int x, int y)> { (2, 5), (2, 6) }, false, new List<(int, int)>(), owe1, out _, out _);
        C(t1 && out1 && !n1 && owe1.Count == 1 && owe1[0].Placed && DigFillRules.Decide(-1, 10, false, false, true).Dig,
            "DGF 검수3 하1: trapped with no block and no bag room — dug out anyway (no refusal: the next build is not the same failure again), the brick owed (told by the debt rows)");
        // ---- 하2: a trapped walk out of the base it started in — someone else's walls closed again, the usual rule (closed way first, open only N longer)
        var w2 = new DigFillWalk { FillOn = true };
        w2.StartTrapped(true);
        var c2 = w2.TrappedCloser<(int x, int y), object>(null, null, (c, o) => bricks(c, o) || fence(c, o));
        bool inside = Reach((2, 2), (2, 8), c => c2(c, null));   // still inside: bricks and the fence open
        bool esc = w2.Escape();
        bool fenceClosed = c2((2, 7), null) && w2.Asked > 0;
        int opened = 0;
        var near = w2.Plan(() => { w2.Asked++; return "door"; }, () => w2.Asked, 2, () => { opened++; return "open"; }, p => p == "door" ? 12 : 4, p => p == "open", () => true, p => true, null);   // closed 12 vs straight 2: no open plan (≤ N)
        var w2b = new DigFillWalk { FillOn = true }; w2b.StartTrapped(true); w2b.Escape();
        int askB = 0; var far = w2b.Plan(() => { askB++; w2b.Asked++; return (string)null; }, () => w2b.Asked, 2, () => { opened++; return "open"; }, p => 4, p => true, () => true, p => true, null);
        C(inside && esc && fenceClosed && near == "door" && !w2.Opened && far == "open" && w2b.Opened && w2b.FillMode,
            "DGF 검수3 하2: trapped walk — inside, the walls someone else made open; once out (Escape) the fence is closed again and the usual rule picks (a near closed way kept; none → dug and filled)");
        C(!new DigFillWalk { FillOn = true }.Escape(), "DGF 검수3 하2: a walk not started trapped has nothing to escape");
        // ---- 하3: the failure's word by what held the closed planning
        C(DigFillRules.AskWords(true, false) == "기지 벽" && DigFillRules.AskWords(false, true) == "놓인 벽" && DigFillRules.AskWords(true, true) == "기지 벽·놓인 벽" && DigFillRules.AskWords(false, false) == "",
            "DGF 검수3 하3: the failure's word — band asks 기지 벽, someone else's walls 놓인 벽, both, else none");
        // ---- 하4: the dig row's kind from its inputs (Z8: the target band ore read must count)
        int reads = 0; Func<bool> ore = () => { reads++; return true; };
        C(DigFillRules.DigRowOf(true, 1, true, true, ore) == DigFillRules.BandRow.Out && DigFillRules.DigRowOf(true, 1, true, false, ore) == DigFillRules.BandRow.Fact
            && DigFillRules.DigRowOf(true, 1, false, true, ore) == DigFillRules.BandRow.Fact && DigFillRules.DigRowOf(true, 1, true, true, () => false) == DigFillRules.BandRow.Fact && reads == 1,
            "DGF 검수3 하4 (Z8): a dig row whose target wall is a band ore stays out with digfill on (the ore read only for a wall target on the band); a plain band wall target — kept with its fact");
        string bw = Src("AIBrain.BaseWalls.cs"), ms = Src("AIBrain.MoveScript.cs");
        C(bw.Contains("            var kind = DigFillRules.DigRowOf(DigFillRules.On, bw, c.digWall, band((c.tile.x, c.tile.y)), () => { try { return new AITileReader(server).HasWall(c.tile, out _, out bool ore, out _) && ore; } catch { return false; } });"),
            "DGF 검수3 하4 (Z8) pin: DigBandOut hands the row's target, its band read and the ore read to DigRowOf");
        string walkFill = "if (sk != null) sk.FillOn = DigFillRules.WalkFillOn(DigFillRules.On, GatherScriptInCharge, DigFillRules.GatherWalksOn, move);";
        int fillAt = bw.IndexOf(walkFill, StringComparison.Ordinal);
        C(fillAt >= 0 && bw.IndexOf("if (!move && !BasePlanMap.GatherWalkCloseOn(", StringComparison.Ordinal) > fillAt
            && bw.Split(new[] { "sk.FillOn =" }, StringSplitOptions.None).Length == 2
            && bw.Contains("sk.FillTrapped = DigFillRules.HookTrapped(sk.FillOn, trapped);"),
            "DGF walk: decide FillOn once before the close-wall gate, including walks without a base plan, and use it for FillTrapped");
        C(ms.Contains("        if (DigFillRules.KeepPlain(DigFillRules.On, rd.Plan != null ? rd.Plan.path.Count : -1, way.path.Count)) { if (rd.Plan != null) r.OthersRoundLong = rd.Plan.path.Count; }")
            && !ms.Contains("false && DigFillRules.KeepPlain"),
            "DGF 검수3 하4 (Z7) pin: MoveOthersRound asks KeepPlain first (B9)");
        string tn = Src("AITunnel.cs");
        C(tn.Contains("sk?.TrappedOut(); });") == false && bw.Contains("sk?.TrappedOut(); });") && tn.Contains("internal void TrappedOut() { if (_fw.Escape())"),
            "DGF 검수3 하2 wiring: the hook's out-of-every-base read (TrappedWalkCloser onOut) tells the walk (Escape)");
    }

    // 검수 4 (review-4.md): 중1 the escape inside the closed planning, then the open way kept; 하1 the words after the escape
    static void Review4()
    {
        // the walk as TunnelSkill.PlanWay wires it: the closer is the trapped one until a plan opens it (OpenedNow → CloseWall = OpenClose)
        var w = new DigFillWalk { FillOn = true };
        w.StartTrapped(true);
        bool opener = false; int planNo = 0; var log = new List<string>();
        Func<(int x, int y), object, bool> fence = (c, o) => c.y == 7;
        var trapped = w.TrappedCloser<(int x, int y), object>((c, o) => false, null, fence);
        string Closed()
        {
            // the hook's band closer reads the body out of the base on this plan's first ask (onOut → Escape), as BasePlanMap.TrappedWalkCloser does
            if (planNo == 2 && !w.Escaped) w.Escape();
            if (opener) return "open-walk";                                     // the closers opened: the fence dug and filled
            return Reach((2, 9), (2, 5), c => trapped(c, null)) ? "closed" : null;   // the fence closed: no way (no door)
        }
        string Plan()
        {
            planNo++;
            var got = w.Plan(Closed, () => w.Asked, 4, () => "open-walk", p => 6, p => p == "open-walk", () => true, p => true, l => log.Add(l));
            if (w.OpenedNow) opener = true;   // AITunnel.cs PlanWay: if (_fw.OpenedNow) CloseWall = OpenClose
            return got;
        }
        string p1 = Plan();                    // still inside: trapped, open (the trapped closer opens all)
        opener = false;                         // inside, the trapped closer is the walk's (not the open one)
        string p2 = Plan(); bool now2 = w.OpenedNow;   // out: the escape inside the closed planning — the fence asked, no closed way → the open way, opened now
        string p3 = Plan(); bool now3 = w.OpenedNow;   // the next step: the open closer kept
        C(p2 == "open-walk" && now2 && opener && p3 == "open-walk" && w.Escaped && w.Opened,
            $"DGF 검수4 중1: the escape inside the closed planning — plan 2 opens (OpenedNow), plan 3 keeps the open way ({p1}, {p2}, {p3})");
        // review-5 하1 (M5): OpenedNow is this plan's only — the plan after the one that opened says nothing opened (PlanWay does not open again,
        // no dig-fill fact piled up, EdgeOk not cleared again)
        C(!now3, "DGF 검수5 하1 (M5): the plan after the opening one — OpenedNow false again");
        // review-5 하1: escaped, the door more than N longer than the straight line — the open way planned, dug (blocks or bag room) and opened
        var w5 = new DigFillWalk { FillOn = true }; w5.StartTrapped(true); int open5 = 0;
        var g5 = w5.Plan(() => { w5.Escape(); w5.Asked++; return "door"; }, () => w5.Asked, 4, () => { open5++; return "open"; }, p => p == "door" ? 30 : 6, p => p == "open", () => true, p => true, null);
        bool now5 = w5.OpenedNow;
        var g5b = w5.Plan(() => { w5.Asked++; return "door"; }, () => w5.Asked, 4, () => { open5++; return "open"; }, p => p == "door" ? 30 : 6, p => p == "open", () => true, p => true, null);
        C(g5 == "open" && now5 && w5.Opened && w5.FillMode && w5.Escaped && open5 == 1 && !w5.OpenedNow && g5b == "door",
            "DGF 검수5 하1: escaped with the door 30 tiles (straight 4: 26 > N) — the open way planned and opened (OpenedNow); the next plan opens nothing again");
        var w5n = new DigFillWalk { FillOn = true }; w5n.StartTrapped(true);
        var g5n = w5n.Plan(() => { w5n.Escape(); w5n.Asked++; return "door"; }, () => w5n.Asked, 4, () => "open", p => p == "door" ? 30 : 6, p => p == "open", () => false, p => false, null);
        C(g5n == "door" && !w5n.OpenedNow && !w5n.Opened && w5n.Why.Contains("파지 않음"),
            "DGF 검수5 하1: escaped, the door far but no block and no bag room — refused by the usual rule (the trapped pass is over), the door way walked");
        // a near door after the escape: the closed way kept, nothing opened
        var w2 = new DigFillWalk { FillOn = true }; w2.StartTrapped(true);
        var g2 = w2.Plan(() => { w2.Escape(); w2.Asked++; return "door"; }, () => w2.Asked, 4, () => "open", p => p == "door" ? 10 : 6, p => true, () => true, p => true, null);
        C(g2 == "door" && !w2.OpenedNow && !w2.Opened, "DGF 검수4 중1: escaped with a near closed way (≤ N) — the closed way, nothing opened");
        // 하1: after the escape the band's asks say 기지 벽, and the trapped sentence is gone
        var w3 = new DigFillWalk { FillOn = true }; w3.StartTrapped(true);
        string why0 = w3.Why;
        var c3 = w3.TrappedCloser<(int x, int y), object>((c, o) => c.y == 7, null, null);
        w3.Escape(); c3((0, 7), null);
        C(why0.Contains("갇힘") && w3.Why == "" && w3.BandAsked == 1 && w3.Asked == 1 && DigFillRules.AskWords(w3.BandAsked > 0, w3.Asked > w3.BandAsked) == "기지 벽",
            "DGF 검수4 하1: out of the trap the band's asks read 기지 벽 (not 놓인 벽) and the trapped sentence is cleared");
        string tn = Src("AITunnel.cs");
        C(tn.Contains("if (_fw.OpenedNow)   // 검수 4 중1") && !tn.Contains("bool was = _fw.Opened;"), "DGF 검수4 중1 wiring: PlanWay opens its closers on OpenedNow (after the plan)");
    }

    // 6차 (사용자 결정 11-19 후보 (a), "나갈 길이 벽뿐이면 파고 나가야지"): walls someone else placed all round with no base plan — the closed way none
    // and no new ground on foot (the look's Walk.New): trapped, dug out whatever the blocks, the cells owed; out, the usual rule
    static int Steps((int x, int y) from, (int x, int y) to, Func<(int x, int y), bool> closed)
    {
        var dist = new Dictionary<(int x, int y), int> { [from] = 0 }; var q = new Queue<(int x, int y)>(); q.Enqueue(from);
        while (q.Count > 0)
        {
            var c = q.Dequeue(); if (c == to) return dist[c];
            foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) })
            {
                if (Ring(n.Item1, n.Item2) > 8 || dist.ContainsKey(n) || closed != null && closed(n)) continue;
                dist[n] = dist[c] + 1; q.Enqueue(n);
            }
        }
        return -1;
    }
    // the dig walk as TunnelSkill wires it: CloseWall = CountOthers(someone else's walls, the counted band) at Start; PlanWay hands Plan the look
    // (walkNew) and on OpenedNow opens its closer (OpenClose: no step script walls here) — fenced: TrappedCloser(band, pre, someone else's walls)
    sealed class FenceWalk
    {
        public readonly DigFillWalk W = new DigFillWalk { FillOn = true };
        public Func<(int x, int y), object, bool> Close, Others, Band;
        public (int x, int y) Body = (2, 2), To = (2, 8);
        public Func<bool?> WalkNew; public bool Have, Room; public int BandHits, Looks; public readonly List<string> Log = new List<string>();
        public FenceWalk(Func<(int x, int y), object, bool> others, Func<(int x, int y), object, bool> band, Func<bool?> walkNew)
        {
            Others = others; Band = band; WalkNew = walkNew == null ? null : (Func<bool?>)(() => { Looks++; return walkNew(); });
            Close = W.CountOthers(others, (c, o) => { if (band != null && band(c, o)) { BandHits++; return true; } return false; });
        }
        public P Plan()
        {
            var got = W.Plan(() => { int s = Steps(Body, To, c => Close(c, null)); return s < 0 ? null : new P { Tiles = s, Name = "closed" }; },
                () => BandHits + W.Asked, DigFillRules.LowerBound(Body.x, Body.y, To.x, To.y),
                () => { int s = Steps(Body, To, null); return s < 0 ? null : new P { Tiles = s, Band = true, Name = "open" }; },
                p => p.Tiles, p => p.Band, () => Have, p => Room, l => Log.Add(l), WalkNew);
            if (W.OpenedNow)
            {
                Close = (c, o) => false;   // OpenClose (_preClose: none here)
                if (W.Fenced && !W.Escaped) Close = W.TrappedCloser(Band, null, Others);
            }
            return got;
        }
    }
    static void Review6()
    {
        var dug = new HashSet<(int x, int y)>();
        Func<(int x, int y), object, bool> fence = (c, o) => Ring(c.x, c.y) == 1 && !dug.Contains(c);   // walls someone else placed round the room 0..4, no base plan
        Func<(int x, int y), bool> unseen = c => false;
        Func<AITravelRules.Cell, int> st = c => Ring(c.X, c.Y) > 8 || unseen((c.X, c.Y)) ? -1 : fence((c.X, c.Y), null) ? 0 : 1;
        // 8차: the body's way out (DigFillRules.BodyOut) — the only blocked cells here are the fence (no natural wall to dig)
        Func<bool?> look = () => DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), st, 24), c => !fence(c, null));
        C(look() == false, "DGF 6차 scene: the fence cage seen whole — the body has no way out without breaking a placed wall");

        // ---- 장면 A: the fence cage, no block, no bag room — read trapped, dug out, the brick owed; out, the usual rule
        var a = new FenceWalk(fence, null, look);
        var a1 = a.Plan();
        C(a1 != null && a1.Name == "open" && a.W.Fenced && a.W.FillMode && a.W.OpenedNow && a.W.Why == DigFillRules.FenceWhy && a.Log.Exists(l => l.StartsWith("dig-fill on: 놓인 벽에 갇힘")),
            $"DGF 6차 A: fenced in with no block and no bag room — read trapped (closed way none, no new ground on foot), dug out ({a.W.Why})");
        var a2 = a.Plan();   // not dug yet: still fenced (the closed planning with the walls closed again finds none)
        C(a2 != null && a.W.Opened && !a.W.Escaped && !a.W.OpenedNow && a.Close((2, 5), null) == false,
            "DGF 6차 A: the next plan before the dig — still fenced, someone else's walls open, nothing opened again");
        dug.Add((2, 5)); a.Body = (2, 4);
        var kA = a.W.Mined(2, 5, 9, 1, true, false, placed: true);
        var a3 = a.Plan();   // dug: a closed way through the hole — out
        C(kA == DigFillRules.Mined.Fill && a.W.Escaped && !a.W.Opened && a.W.FillMode && a3 != null && a3.Name == "closed" && a.Close((0, 5), null) && a.Log.Exists(l => l.StartsWith("dig-fill: out of the walls")),
            "DGF 6차 A: dug through — out (a closed way through the hole): someone else's walls closed again, the usual rule (the closed way), fill mode kept for the cell");
        a.Body = (2, 7);
        var oweA = new List<DigFillCell>();
        bool nA = a.W.NextFill(2f, 7f, new List<(int x, int y)> { (2, 6), (2, 7), (2, 8) }, false, new List<(int, int)>(), oweA, out _, out _);
        var debt = DigFillDebt.Of("dgf6"); foreach (var c in oweA) debt.Add(c.X, c.Y, c.Obj, c.Depth, "dig:2,8", "걸음 안에서 메울 블록이 없음", c.Placed);
        var rowsA = debt.Rows(new List<(int, int)>(), 0f, out var noBlockA, out _);
        C(!nA && oweA.Count == 1 && oweA[0].Placed && rowsA.Count == 0 && noBlockA.Count == 1 && DigFillDebt.NoBlockEvent(noBlockA[0].X, noBlockA[0].Y, noBlockA[0].Why, noBlockA[0].Placed).StartsWith("놓인 벽 (2,5)를 파고 지나간 뒤 메우지 못함"),
            "DGF 6차 A: past the hole with no block — the brick owed (빚), told upward by the debt rows (NoBlockEvent 놓인 벽)");
        debt.Remove(2, 5);
        dug.Clear();
        var ctl = new FenceWalk(fence, null, null);   // the same cage without the look (as before 6차): the usual rule refuses
        C(ctl.Plan() == null && !ctl.W.Fenced && !ctl.W.FillMode && ctl.W.Why.Contains("파지 않음"), "DGF 6차 A control: the same cage with no look read — refused as before (the look is the new input)");

        // ---- 장면 B: the same fence, new ground on foot inside it (a corner not seen) — not trapped, the usual rule (refused: no block, no room)
        unseen = c => c == (4, 4);
        C(look() == true, "DGF 6차 B scene: a corner of the cage never seen — new ground on foot (a way out)");
        var b = new FenceWalk(fence, null, look);
        var b1 = b.Plan();
        C(b1 == null && !b.W.Fenced && !b.W.FillMode && !b.W.OpenedNow && b.W.Why.Contains("파지 않음") && b.Looks == 1,
            "DGF 6차 B: new ground on foot — not trapped, not dug (Refused by the usual rule)");
        var bh = new FenceWalk(fence, null, look) { Have = true };
        var bh1 = bh.Plan();
        C(bh1 != null && bh1.Name == "open" && !bh.W.Fenced && bh.W.FillMode && bh.W.Why.Contains("닫은 길 없음"), "DGF 6차 B: with a block — the usual rule's dig (not the trapped one)");
        unseen = c => false;

        // ---- 장면 C: a closed way (a door) — not trapped. Near: the door; far (more than N longer) with no block: refused by the usual rule, the door
        var door = (x: 5, y: 3);
        var cN = new FenceWalk((c, o) => fence(c, o) && c != door, null, look);
        var cN1 = cN.Plan();
        C(cN1 != null && cN1.Name == "closed" && !cN.W.Fenced && !cN.W.FillMode && cN.Looks == 0, "DGF 6차 C: a door near — the closed way, no look read, not trapped");
        var wf = new DigFillWalk { FillOn = true }; int looksF = 0;
        var gf = wf.Plan(() => { wf.Asked++; return "door"; }, () => wf.Asked, 6, () => "open", p => p == "door" ? 40 : 6, p => p == "open", () => false, p => false, null, () => { looksF++; return false; });
        C(gf == "door" && !wf.Fenced && !wf.FillMode && wf.Why.Contains("파지 않음") && looksF == 0,
            "DGF 6차 C: a door 40 tiles (34 > N), no block, no room, no new ground — not trapped (a closed way): refused by the usual rule, the door walked");

        // ---- the reading's other lines: a band ask too (mixed: 결정 필요 — the usual rule), the band only, the look not known, WalkOnly, off
        var wm = new DigFillWalk { FillOn = true }; int bandM = 0;
        var gm = wm.Plan(() => { bandM++; wm.Asked++; return (string)null; }, () => bandM + wm.Asked, 6, () => "open", p => 6, p => true, () => false, p => false, null, () => false);
        C(gm == null && !wm.Fenced && !wm.FillMode, "DGF 6차: a cage of someone else's walls and a base band together — not this reading (결정 필요), the usual rule (refused)");
        var wb = new DigFillWalk { FillOn = true }; int bandB = 0;
        var gb = wb.Plan(() => { bandB++; return (string)null; }, () => bandB + wb.Asked, 6, () => "open", p => 6, p => true, () => false, p => false, null, () => false);
        C(gb == null && !wb.Fenced && !wb.FillMode, "DGF 6차: held by a base band only (no walls someone else made) — not the fence reading (the hook's base reading only)");
        var u = new FenceWalk(fence, null, () => null);
        C(u.Plan() == null && !u.W.Fenced && !u.W.FillMode, "DGF 6차: the look not known (its walk left the window, or the read failed) — not trapped, the usual rule");
        C(DigFillRules.BodyOut(null, c => true) == null, "DGF 8차: no look — not known (not trapped)");
        var wo = new FenceWalk(fence, null, look); wo.W.WalkOnly = true;
        C(wo.Plan() == null && !wo.W.Fenced && !wo.W.FillMode && wo.W.Why.Contains("부수지 않는"), "DGF 6차: a WalkOnly walk fenced in — never dug");
        DigFillRules.On = false;
        try
        {
            var off = new FenceWalk(fence, null, look);
            C(off.Plan() == null && !off.W.Fenced && !off.W.FillMode && off.Looks == 0 && !off.W.OpenedNow, "DGF 6차 off (digfill.off): the fenced walk plans closed only — no look read, not dug (as 3dfeb954)");
        }
        finally { DigFillRules.On = true; }
        C(!DigFillRules.FenceTrapped(-1, true, false, null) && !DigFillRules.FenceTrapped(5, true, false, () => false) && DigFillRules.FenceTrapped(-1, true, false, () => false)
            && !DigFillRules.FenceTrapped(-1, false, false, () => false) && !DigFillRules.FenceTrapped(-1, true, true, () => false),
            "DGF 6차: FenceTrapped — no look given: no; a closed way: no; held by no wall someone else made: no; a band ask too: no; none and no new ground: yes");

        string tn = Src("AITunnel.cs");
        C(tn.Contains("line => AIPlayerSpikeMod.Log($\"SKILL 파들어가기: {Key} {line}\"), BodyOutHere(server, player));")
            && tn.Contains("return DigFillRules.BodyOut(lk, c => DigOutCell(server, tr, dmg, byTileset, new int2(c.x, c.y)));")
            && tn.Contains("        if (AIEdge.PassDoorTile(t)) return DigFillRules.PassOut(true, false, false, false, 0, false);\n        tr.Read(t, out var cell);\n        if (!cell.HasWall) return DigFillRules.PassOut(false, false, cell.Walkable, cell.HasRoot, 0, false);")
            && tn.Contains("        return DigFillRules.PassOut(false, true, false, false, w.hits, IsFillCell(t, w.obj));")
            && tn.Contains("using (AIFrameProf.S(\"digfill.bodyout\")) return DigFillRules.BodyOut(lk, c => DigOutCell(server, tr, dmg, byTileset, new int2(c.x, c.y)));"),
            "DGF 6차·8차 wiring: PlanWay hands Plan the body's way out from the cell it stands on (AITravel look, BodyOut over the natural walls the tool breaks, no fill cell)");
        C(tn.Contains("            CloseWall = OpenClose; _allowEdge = true; EdgeOk = null;   // the band (and the own edge) open for the rest of the walk\n            if (_fw.Fenced && !_fw.Escaped) CloseWall = _fw.TrappedCloser(_bandClose, _preClose, OthersOrSeal);")
            && tn.Contains("        _bandClose = baseClose;"),
            "DGF 6차 wiring: a fenced walk's closer is TrappedCloser (someone else's walls open until out, the band and step script walls kept)");
    }

    // 7차 (사용자 결정 11-19): E2 this character's own placed walls are placed walls too ("내 벽 네 벽 개념이 없는데"); E1 a band ore target only with a
    // wall block to fill it ("블록 있을때만 캐게 해")
    static void Review7()
    {
        // ---- E2: the placed wall judgment (MovePlacedWall reads it)
        C(DigFillRules.PlacedWall(true, true, false, false) && !DigFillRules.PlacedWall(true, true, true, false) && !DigFillRules.PlacedWall(false, true, false, true)
            && DigFillRules.PlacedWall(true, false, false, true) && DigFillRules.PlacedWall(false, false, false, true) && !DigFillRules.PlacedWall(true, false, false, false),
            "DGF 7차 E2: an own placed wall off every band is a placed wall (on); on a band it stays the band's; off: not (as before); someone else's as before");
        bool Mine((int x, int y) c) => c.y == 6;   // a line of walls this character placed across the way to (2,8), no base plan, no door
        Func<(int x, int y), object, bool> mineOn = (c, o) => Mine(c) && DigFillRules.PlacedWall(DigFillRules.On, true, false, false);
        // the walk past its own wall, a block in the bag: closed first (none), dug and filled once past
        var w1 = new FenceWalk(mineOn, null, () => true) { Have = true, Room = true };
        var p1 = w1.Plan();
        var k1 = w1.W.Mined(2, 6, 9, 2, mineOn((2, 6), null), false, placed: true);
        bool n1 = w1.W.NextFill(2f, 8f, new List<(int x, int y)> { (2, 7), (2, 8) }, false, new List<(int, int)> { (9, 1) }, null, out var c1, out int b1);
        C(p1 != null && p1.Name == "open" && w1.W.Asked > 0 && !w1.W.Fenced && w1.W.FillMode && k1 == DigFillRules.Mined.Fill && n1 && c1.Y == 6 && c1.Placed && b1 == 9,
            "DGF 7차 E2: a walk past its own placed wall — closed first (asked, none), dug by the usual rule, filled once past (a placed wall)");
        // no block (bag room only): dug, the cell owed — the debt row says 놓인 벽
        var w2 = new FenceWalk(mineOn, null, () => true) { Room = true };
        var p2 = w2.Plan(); w2.W.Mined(2, 6, 9, 2, mineOn((2, 6), null), false, placed: true);
        var owe2 = new List<DigFillCell>();
        bool n2 = w2.W.NextFill(2f, 8f, new List<(int x, int y)> { (2, 7), (2, 8) }, false, new List<(int, int)>(), owe2, out _, out _);
        C(p2 != null && w2.W.FillMode && !n2 && owe2.Count == 1 && owe2[0].Placed && DigFillDebt.NoBlockEvent(2, 6, "", owe2[0].Placed).StartsWith("놓인 벽 (2,6)"),
            "DGF 7차 E2: no wall block — the own wall dug, its cell owed (빚), told as 놓인 벽");
        // a near way round the own wall: the closed way (as someone else's)
        var w3 = new FenceWalk((c, o) => mineOn(c, o) && c.x != 4, null, () => true) { Have = true };
        var p3 = w3.Plan();
        C(p3 != null && p3.Name == "closed" && !w3.W.FillMode, "DGF 7차 E2: a gap in the own wall near — the closed way round, not dug");
        // off: its own walls are no fill cells — dug as any wall, nothing noted (as 3dfeb954)
        DigFillRules.On = false;
        try
        {
            var w4 = new FenceWalk(mineOn, null, () => true) { Have = true };
            var p4 = w4.Plan(); var k4 = w4.W.Mined(2, 6, 9, 2, mineOn((2, 6), null), false, placed: true);
            C(p4 != null && p4.Name == "closed" && w4.W.Asked == 0 && !w4.W.FillMode && k4 == DigFillRules.Mined.None, "DGF 7차 E2 off: the own wall not closed, dug as any wall, nothing noted (as before)");
        }
        finally { DigFillRules.On = true; }
        // the 6차 fence scene with the fence its own walls: the same (trapped, dug out with no block, out by the hole, owed)
        var dug = new HashSet<(int x, int y)>();
        Func<(int x, int y), object, bool> ownFence = (c, o) => Ring(c.x, c.y) == 1 && !dug.Contains(c) && DigFillRules.PlacedWall(DigFillRules.On, true, false, false);
        Func<AITravelRules.Cell, int> st = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 1 && !dug.Contains((c.X, c.Y)) ? 0 : 1;
        Func<bool?> look = () => DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), st, 24), c => !ownFence(c, null));   // 8차: its own walls are no way out (fill cells)
        var f = new FenceWalk(ownFence, null, look);
        var f1 = f.Plan(); string why1 = f.W.Why;
        dug.Add((2, 5)); f.Body = (2, 4); f.W.Mined(2, 5, 9, 1, true, false, placed: true);
        var f2 = f.Plan();
        var oweF = new List<DigFillCell>();
        bool nF = f.W.NextFill(2f, 7f, new List<(int x, int y)> { (2, 6), (2, 7), (2, 8) }, false, new List<(int, int)>(), oweF, out _, out _);
        C(f1 != null && f1.Name == "open" && why1 == DigFillRules.FenceWhy && f.W.Escaped && f2 != null && f2.Name == "closed" && !nF && oweF.Count == 1 && oweF[0].Placed,
            "DGF 7차 E2 + 6차: fenced in by its own placed walls, no block — read trapped, dug out, out by the hole, the cell owed (as someone else's fence)");
        dug.Clear();
        DigFillRules.On = false;
        try
        {
            var fo = new FenceWalk(ownFence, null, look);
            C(fo.Plan() != null && !fo.W.Fenced && fo.W.Asked == 0 && fo.Looks == 0, "DGF 7차 E2 + 6차 off: its own fence not closed — dug through as any wall (as before), no look read");
        }
        finally { DigFillRules.On = true; }
        string ms = Src("AIBrain.MoveScript.cs");
        C(ms.Contains("        if (AIEdge.RememberedWall(p)) return DigFillRules.PlacedWall(DigFillRules.On, true, DigFillRules.On && MoveOnAnyBand(server, p), false);\n        return DigFillRules.PlacedWall(DigFillRules.On, false, false, MoveOthersWall(server, player, p, obj, ref craftable));")
            && ms.Contains("p.y == allow.Value.y) && MovePlacedWall(server, player, p, obj, ref craftable);") && ms.Contains("TunnelSkill.OthersFillFor = (s, p) => MoveOthersCloser(s, p, null);")
            && ms.Contains("if (!way.breaks.ContainsKey(w.p) && MovePlacedWall(server, player, w.p, w.obj, ref craftable)) { if (r.OthersWalls++ == 0)")
            && ms.Contains("band((w.p.x, w.p.y)) || MovePlacedWall(server, player, w.p, w.obj, ref craftable))) { obj = w.obj; break; }")
            && ms.Contains("foreach (var w in plan.walls) if (!plan.breaks.ContainsKey(w.p) && MovePlacedWall(server, player, w.p, w.obj, ref craftable)) return $\"({w.p.x},{w.p.y})\";")
            && ms.Contains("if (MoveOthersWall(server, player, w.p, w.obj, ref craftable)) r.EdgeOthers++;")
            && System.Text.RegularExpressions.Regex.Matches(ms, @"MoveOthersWall\(server, player").Count == 3,
            "DGF 7차 E2 wiring: the move rules' closer (CloseWallFor), OthersFillFor, the round, the row facts, C1 and the closed-at read all judge by MovePlacedWall; only the edge shortcut's count and the off-only map check keep MoveOthersWall");

        // ---- E1: a band ore target only with a wall block and bag room (one condition with the gather side's 'cell')
        C(DigFillRules.BandOreOk(1, true) && !DigFillRules.BandOreOk(0, true) && !DigFillRules.BandOreOk(3, false) && !DigFillRules.BandOreOk(-1, true),
            "DGF 7차 E1: BandOreOk — a wall block (wallBlocks > 0) and bag room for the cell's own block; else not mined");
        int asks = 0; Func<bool> ok = () => { asks++; return true; }, no = () => { asks++; return false; };
        C(DigFillRules.DigRowOf(true, 1, true, true, () => true, ok) == DigFillRules.BandRow.Fact && DigFillRules.DigRowOf(true, 1, true, true, () => true, no) == DigFillRules.BandRow.Out
            && DigFillRules.DigRowOf(false, 1, true, true, () => true, ok) == DigFillRules.BandRow.Out && DigFillRules.DigRowOf(true, 1, true, true, () => true) == DigFillRules.BandRow.Out
            && DigFillRules.DigRowOf(true, 1, true, false, () => true, no) == DigFillRules.BandRow.Fact && asks == 2,
            "DGF 7차 E1: DigRowOf — a band ore target kept (Fact) only on with oreFillOk; no block / off / not given (the branch's caller, before the patch): out; asked only for a band ore target");
    }

    // 8차 (review-6 중 1·하 1; HEAD 결정 11-19: 갇힘은 몸 기준 — "나갈 길이 벽뿐이면"은 몸이 있는 곳에서 나갈 길): the fence reading is the body's — a
    // target closed in by someone else's walls is not the body trapped
    static void Review8()
    {
        Func<(int x, int y), object, bool> fence = (c, o) => Ring(c.x, c.y) == 1;
        // ---- 중 1 (검수자 장면): the target (2,2) inside someone else's ring; the body (2,7) in a pocket of natural walls (Ring 6, the tool breaks them),
        // the pocket seen whole, no block, no bag room — not trapped (the body digs out through the natural wall): the usual rule, refused
        bool natural = true;
        Func<AITravelRules.Cell, int> st = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 6 || fence((c.X, c.Y), null) ? 0 : 1;
        Func<bool?> look = () => DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 7), st, 24), c => natural && Ring(c.x, c.y) == 6);
        var lk0 = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 7), st, 24);
        C(!lk0.Walk.New && lk0.WalkComplete && look() == true, "DGF 8차 중1 scene: the pocket seen whole (no new ground on foot) — but the body has a way out through the natural wall");
        var r = new FenceWalk(fence, null, look) { Body = (2, 7), To = (2, 2) };
        var r1 = r.Plan();
        C(r1 == null && !r.W.Fenced && !r.W.FillMode && r.W.Why.Contains("파지 않음") && r.Looks == 1,
            "DGF 8차 중1: the target inside someone else's ring, the body free (a natural wall to dig out) — not trapped, no block and no room: refused (not dug into the ring)");
        // the same pocket, its walls ones the tool cannot break: the body is trapped (placed and unbreakable walls only) — dug, blocks or not
        natural = false;
        var r2 = new FenceWalk(fence, null, look) { Body = (2, 7), To = (2, 2) };
        var g2 = r2.Plan();
        C(g2 != null && g2.Name == "open" && r2.W.Fenced && r2.W.Why == DigFillRules.FenceWhy, "DGF 8차 중1: the pocket's walls unbreakable — the body trapped (only placed and unbreakable walls round it): dug");
        // a natural wall inside the cage (it leads only into the cage): still trapped — not the walked cells' boundary alone
        var inner = (x: 3, y: 3);
        Func<AITravelRules.Cell, int> stIn = c => Ring(c.X, c.Y) > 8 ? -1 : fence((c.X, c.Y), null) || (c.X, c.Y) == inner ? 0 : 1;
        Func<bool?> lookIn = () => DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stIn, 24), c => c == inner);
        var ri = new FenceWalk(fence, null, lookIn);
        var gi = ri.Plan();
        C(lookIn() == false && gi != null && ri.W.Fenced, "DGF 8차 중1: a natural wall inside the cage — no way out through it (it leads into the cage): still trapped");
        C(DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(0, 0), c => 1, 3), c => false) == true, "DGF 8차: the body's walk leaves the look's window — a way out (not known: not trapped)");

        // ---- 하 1 R1: out by the closed way only — the body's way out stays none (an outer ring of placed walls, all seen), the hole gives a closed way
        var dug = new HashSet<(int x, int y)>();
        Func<(int x, int y), object, bool> two = (c, o) => (Ring(c.x, c.y) == 1 || Ring(c.x, c.y) == 6) && !dug.Contains(c);
        Func<AITravelRules.Cell, int> st2 = c => Ring(c.X, c.Y) > 8 ? -1 : two((c.X, c.Y), null) ? 0 : 1;
        Func<bool?> look2 = () => DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), st2, 24), c => false);
        var w = new FenceWalk(two, null, look2);
        var p1 = w.Plan();
        int asked1 = w.W.Asked, band1 = w.W.BandAsked;
        var p2 = w.Plan();   // not dug: still fenced — the out read's asks given back (R2)
        C(p1 != null && w.W.Fenced && p2 != null && !w.W.Escaped && w.W.Asked == asked1 && w.W.BandAsked == band1,
            $"DGF 8차 하1 (R2): fenced, a plan before the dig — the out read's asks are given back (Asked {asked1} → {w.W.Asked})");
        dug.Add((2, 5)); w.Body = (2, 4); w.W.Mined(2, 5, 9, 1, true, false, placed: true);
        var p3 = w.Plan();
        C(look2() == false && w.W.Escaped && !w.W.Opened && p3 != null && p3.Name == "closed",
            "DGF 8차 하1 (R1): dug through the inner ring — out by the closed way alone (the body's way out still none: the outer ring), the usual rule from now");
    }

    // 9차 (review-7 중 1·하 1·하 2·하 3; HEAD 결정 11-19): the body's way out passes a door the walks pass and a non-wall cell walkable now; a way
    // out not known while fenced is out; BodyOut without allocation
    static void Review9()
    {
        // ---- PassOut: the blocked cells the body may pass
        C(DigFillRules.PassOut(true, true, false, false, 0, true) && DigFillRules.PassOut(false, false, true, false, 0, false) && DigFillRules.PassOut(false, false, false, true, 0, false)
            && !DigFillRules.PassOut(false, false, false, false, 0, false) && DigFillRules.PassOut(false, true, false, false, 3, false) && !DigFillRules.PassOut(false, true, false, false, 3, true)
            && !DigFillRules.PassOut(false, true, false, false, 0, false) && !DigFillRules.PassOut(false, true, true, true, 0, false),
            "DGF 9차 PassOut: a door the walks pass; not a wall — walkable now or a big root (water, a pit: not); a wall — the tool breaks it and it is no fill cell");
        // ---- 중 1 (검수자 장면): the body (9,2) in a host room with a host door (9,5); the target (2,2) in the sealed host room beside (two walls between),
        // no block, no bag room — the body walks out by the door: not trapped, refused (not dug through the two walls)
        Func<int, int, int> Ring2 = (x, y) => Ring(x - 7, y);
        var door = (x: 9, y: 5);
        Func<(int x, int y), object, bool> others = (c, o) => Ring(c.x, c.y) == 1 || (Ring2(c.x, c.y) == 1 && c != door);
        Func<AITravelRules.Cell, int> st = c => Ring(c.X, c.Y) > 8 && Ring2(c.X, c.Y) > 8 ? -1 : (others((c.X, c.Y), null) || (c.X, c.Y) == door) ? 0 : 1;   // a host door: 0 on the observed map
        bool doorPass = true;
        Func<(int x, int y), bool> pass = c => DigFillRules.PassOut(doorPass && c == door, c != door, false, false, 1, others(c, null));
        Func<bool?> look = () => DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(9, 2), st, 24), pass);
        var f = new FenceWalk(others, null, look) { Body = (9, 2), To = (2, 2) };
        var g = f.Plan();
        C(look() == true && g == null && !f.W.Fenced && !f.W.FillMode && f.W.Why.Contains("파지 않음"),
            $"DGF 9차 중1: in a host room with a door the walks pass, the target in the sealed room beside — not trapped (out by the door), refused ({f.W.Why})");
        doorPass = false;
        var fc = new FenceWalk(others, null, look) { Body = (9, 2), To = (2, 2) };
        var gc = fc.Plan();
        C(gc != null && fc.W.Fenced, "DGF 9차 중1 control: the same room with the door read shut (as 8차) — read trapped");
        // ---- 하 1: the cage's one gap blocked on the observed map but walkable now (a stale map cell, a critter, a placed object) — not trapped;
        // the gap water (not walkable) — trapped
        var gap = (x: 2, y: 5); bool gapWalk = true;
        Func<AITravelRules.Cell, int> stG = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 1 ? 0 : 1;
        Func<(int x, int y), bool> passG = c => c == gap ? DigFillRules.PassOut(false, false, gapWalk, false, 0, false) : DigFillRules.PassOut(false, true, false, false, 1, true);
        Func<bool?> lookG = () => DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stG, 24), passG);
        DigFillWalk WG() => new DigFillWalk { FillOn = true };
        var wg = WG(); var gw = wg.Plan(() => { wg.Asked++; return (string)null; }, () => wg.Asked, 6, () => "open", p => 6, p => true, () => false, p => false, null, lookG);
        gapWalk = false;
        var wn = WG(); var gn = wn.Plan(() => { wn.Asked++; return (string)null; }, () => wn.Asked, 6, () => "open", p => 6, p => true, () => false, p => false, null, lookG);
        C(gw == null && !wg.Fenced && gn == "open" && wn.Fenced, "DGF 9차 하1: the cage's gap walkable now (map stale, a critter, a placed object) — a way out, not trapped; the gap water — trapped");
        // ---- 하 2 (N2): out by the body's way out alone — the cage dug, the body out, the target in another sealed ring (no closed way): Escaped,
        // someone else's walls closed again, the usual rule (refused: no block)
        var dug = new HashSet<(int x, int y)>();
        Func<(int x, int y), object, bool> two = (c, o) => (Ring(c.x, c.y) == 1 || Ring2(c.x, c.y) == 1) && !dug.Contains(c);
        Func<AITravelRules.Cell, int> st2 = c => Ring(c.X, c.Y) > 8 && Ring2(c.X, c.Y) > 8 ? -1 : two((c.X, c.Y), null) ? 0 : 1;
        FenceWalk w = null;
        Func<bool?> look2 = () => DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(w.Body.x, w.Body.y), st2, 24), c => DigFillRules.PassOut(false, true, false, false, 1, two(c, null)));
        w = new FenceWalk(two, null, look2) { To = (9, 2) };
        var p1 = w.Plan();
        bool fenced1 = w.W.Fenced && p1 != null;
        dug.Add((-1, 2)); w.W.Mined(-1, 2, 9, 1, true, false, placed: true); w.Body = (-2, 2);
        var p2 = w.Plan();
        C(fenced1 && w.W.Escaped && !w.W.Opened && p2 == null && w.W.Why.Contains("파지 않음") && w.Close((5, 2), null) && w.Log.Exists(l => l.Contains("the body's way out")),
            "DGF 9차 하2 (N2): out of the cage on foot, the target still sealed (no closed way) — out by the body's way out alone: someone else's walls closed again, refused by the usual rule");
        // ---- 하 2 (N1, HEAD 결정): fenced, then the body's way out not known (a failed read) — out ('모르면 갇힘 아님')
        int mode = 0;
        Func<AITravelRules.Cell, int> stC = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 1 ? 0 : 1;
        Func<bool?> lookN = () => mode == 0 ? DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stC, 24), c => false) : null;
        var wN = new FenceWalk((c, o) => Ring(c.x, c.y) == 1, null, lookN);
        wN.Plan(); bool fN = wN.W.Fenced; mode = 1; wN.Plan();
        C(fN && wN.W.Escaped && !wN.W.Opened, "DGF 9차 하2 (N1): fenced, the body's way out not known now — out (the usual rule)");
        // ---- 하 3: BodyOut keeps no state between calls (its marks are reused): the cage, an open field, a smaller window, the cage again
        var cage = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stC, 24);
        bool? b1 = DigFillRules.BodyOut(cage, c => false), b2 = DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), c => 1, 5), c => false), b3 = DigFillRules.BodyOut(cage, c => false), b4 = DigFillRules.BodyOut(cage, c => false);
        C(b1 == false && b2 == true && b3 == false && b4 == false, "DGF 9차 하3: BodyOut over reused marks — the same answers call after call, whatever window came between");
        string co = Src(Path.Combine("Core", "AIDigFill.cs"));
        int bo = co.IndexOf("static bool? BodyOutRun(", StringComparison.Ordinal), be = bo < 0 ? -1 : co.IndexOf("\n    }\n", bo, StringComparison.Ordinal);
        string body = bo < 0 || be < 0 ? "" : co.Substring(bo, be - bo);
        C(body.Length > 0 && !body.Contains("HashSet") && !body.Contains("new[]") && !body.Contains("Queue<") && body.Contains("if (_boMark == null || _boMark.Length < n) { _boMark = new int[n]; _boQueue = new int[n]; _boStamp = 0; }"),
            "DGF 9차 하3: BodyOut allocates nothing per call but its marks once (no HashSet, no neighbour array)");
    }

    // 10차 (review-8 중 1·하 1): read trapped again after an out — trapped as the first time (Escaped back to false, the out read again); BodyOut
    // not re-entered
    static void Review10()
    {
        // ---- 중 1 (검수자 RV8 B): the body (2,2) in someone else's ring (0..4), the target (9,2) in another sealed ring (8..12), open ground at x=6
        // between, no block, no bag room. Fenced → a null read: out → false again: trapped again → the ring dug, the body out → out again, the
        // target ring closed again, refused
        Func<int, int, int> R3 = (x, y) => Ring(x - 8, y);
        var dug = new HashSet<(int x, int y)>(); int mode = 0;
        Func<(int x, int y), object, bool> two = (c, o) => (Ring(c.x, c.y) == 1 || R3(c.x, c.y) == 1) && !dug.Contains(c);
        Func<AITravelRules.Cell, int> st2 = c => Ring(c.X, c.Y) > 8 && R3(c.X, c.Y) > 8 ? -1 : two((c.X, c.Y), null) ? 0 : 1;
        FenceWalk w = null;
        Func<bool?> look2 = () => mode == 1 ? (bool?)null : DigFillRules.BodyOut(AIExploreJudge.LookFrom(new AITravelRules.Cell(w.Body.x, w.Body.y), st2, 24), c => DigFillRules.PassOut(false, true, false, false, 1, two(c, null)));
        w = new FenceWalk(two, null, look2) { Body = (2, 2), To = (9, 2) };
        var p1 = w.Plan(); bool f1 = w.W.Fenced && !w.W.Escaped;
        mode = 1; var p2 = w.Plan(); bool out2 = w.W.Escaped && !w.W.Opened && p2 == null;
        mode = 0; var p3 = w.Plan(); bool again3 = w.W.Fenced && !w.W.Escaped && w.W.Opened && w.W.OpenedNow && p3 != null && w.Close((7, 2), null) == false && w.W.Why == DigFillRules.FenceWhy;
        int asked3 = w.W.Asked, band3 = w.W.BandAsked;
        var p3b = w.Plan();   // still trapped (not dug yet): the out read's asks given back
        int asked3b = w.W.Asked; bool kept3b = !w.W.Escaped && asked3b == asked3 && w.W.BandAsked == band3 && p3b != null;
        dug.Add((5, 2)); w.W.Mined(5, 2, 9, 1, true, false, placed: true); w.Body = (6, 2);
        var p4 = w.Plan();
        C(p1 != null && f1 && out2 && again3 && kept3b,
            $"DGF 10차 중1: trapped → a null read (out, refused) → false again — trapped again as the first time (Escaped false, TrappedCloser: the target ring (7,2) open until out), the out read's asks given back ({asked3} → {asked3b})");
        C(p4 == null && w.W.Escaped && !w.W.Opened && w.Close((7, 2), null) && w.W.Why.Contains("파지 않음") && w.W.FillMode,
            $"DGF 10차 중1: out of the ring again (the body's way out) — someone else's walls closed again, the target ring not dug without a block: refused ({w.W.Why})");
        // ---- 하 1: a pass that asks BodyOut again on the same thread gets null (not known: not trapped); the outer call is not disturbed
        Func<AITravelRules.Cell, int> stC = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 1 ? 0 : 1;
        var cage = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stC, 24);
        var inner = new List<bool?>(); bool? outer = null, after = null; string err = "";
        try { outer = DigFillRules.BodyOut(cage, c => { inner.Add(DigFillRules.BodyOut(cage, d => false)); return false; }); after = DigFillRules.BodyOut(cage, c => false); }
        catch (Exception e) { err = e.GetType().Name; }
        C(err == "" && outer == false && inner.Count > 0 && inner.TrueForAll(v => v == null) && after == false && !DigFillRules.FenceTrapped(-1, true, false, () => null),
            "DGF 10차 하1: BodyOut asked again inside its pass — null (not known: not trapped), the outer answer unchanged, the next call as before");
    }
}
