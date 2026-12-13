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
    public static void Run() { Decide(); Due(); Order(); Block(); Depth(); Debt(); WalkRules(); WalkState(); Walk(); Others(); Review2(); Review3(); Review4(); Review6(); Review7(); Review8(); Review9(); Review10(); }
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));

    // 검수 1 중5: the walk's own choices as Core functions, run as behaviour (not source text)
    static void WalkRules()
    {
        // 하1: the open way is planned only when the closed way was held by the band and could be more than N longer than any open way
        C(DigFillRules.PlanOpen(true, false, true, -1, 10), "DGF plan-open: no closed way and it asked the band → the open way is planned");
        C(!DigFillRules.PlanOpen(true, false, true, 28, 10), "DGF plan-open (하1): closed 28, straight 10 (18 ≤ N) → no second plan");
        C(DigFillRules.PlanOpen(true, false, true, 31, 10), "DGF plan-open: closed 31, straight 10 → the open way is planned");
        C(!DigFillRules.PlanOpen(true, false, false, -1, 10), "DGF plan-open: the closed planning asked no band cell → none");
        C(!DigFillRules.PlanOpen(false, false, true, -1, 10)
            && !DigFillRules.PlanOpen(true, true, true, -1, 10),
            "DGF plan-open: not a fill walk or already in fill mode → none");
        C(DigFillRules.LowerBound(0, 0, 3, -7) == 7, "DGF plan-open: the straight lower bound (Chebyshev)");
        var sw = DigFillRules.Switch(-1, 12, false, true, true);
        C(!sw.Dig && sw.Why.Contains("깨지 않음"), "DGF switch: an open way that breaks no band cell decides nothing");
        C(DigFillRules.Switch(-1, 12, true, true, false).Dig && !DigFillRules.Switch(30, 12, true, true, true).Dig, "DGF switch: else Decide (none → dig; 18 longer → closed)");
        // M6 (검수 변이): the way left
        var path = new List<(int x, int y)> { (0, 0), (0, -1), (0, -2), (0, -3), (0, -4) };
        var left = DigFillRules.WayLeft(path, 0f, -1.1f);
        C(left.Count == 3 && left.Contains((0, -2)) && !left.Contains((0, -1)) && !left.Contains((0, 0)), "DGF way-left: the tiles after the one nearest the body");
        // 중1·중2: what a mined cell is
        C(DigFillRules.OnMined(true, true, true, false, false) == DigFillRules.Mined.Fill, "DGF mined: a band cell in fill mode → filled once past");
        C(DigFillRules.OnMined(true, true, true, true, false) == DigFillRules.Mined.Owe, "DGF mined (중1): a way-opens walk → owed, not filled (the way stays open for the walk after)");
        C(DigFillRules.OnMined(true, true, true, false, true) == DigFillRules.Mined.Owe, "DGF mined (중2): the target cell itself (a band ore) → owed");
        C(DigFillRules.OnMined(true, true, false, true, false) == DigFillRules.Mined.Owe, "DGF mined (중1): trapped way-opens walk (no fill mode, band let open) → owed");
        C(DigFillRules.OnMined(true, false, true, false, false) == DigFillRules.Mined.None && DigFillRules.OnMined(false, true, true, false, false) == DigFillRules.Mined.None,
            "DGF mined: not a band cell, or not a fill walk → nothing noted");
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
        // A trapped walk fills on the way out using the same walk state.
        var wg = W(fillOn: true);
        bool tg = wg.StartTrapped(true);
        wg.Mined(7, -1, 9, 1, true, false);
        bool ng = wg.NextFill(7f, -3f, new List<(int, int)> { (7, 0), (7, -1), (7, -2), (7, -3) }, false, bag, null, out var cg, out _);
        C(tg && wg.FillMode && wg.Fenced && ng && cg.Y == -1, "DGF trapped: a walk that starts trapped digs out and fills the cell once out (the same walk state)");
        C(!W(oie: true).StartTrapped(true), "DGF trapped: a way-opens walk that starts trapped does not fill (owed instead)");
    }

    static void Walk()
    {
        string tn = Src("AITunnelSkill.cs"), bw = Src("AIBrain.BaseWalls.cs"), br = Src("AIBrain.cs"), pol = Src("AIWayLayer.Policy.cs");
        C(tn.Contains("if (!TryPlan(server, player, out var plan, out string why))") && tn.Contains("if (!TryPlan(server, player, out plan, out string why)) return true;") && tn.Contains("plan = PlanWay(server, player, out why, t, _pendingAsk0);"), "DGF walk: Start and every replan plan through PlanWay");
        C(tn.Contains("got = _fw.Plan(closed, () => _fw.Asked, DigFillRules.LowerBound(me.x, me.y, _target.x, _target.y),"), "DGF walk: PlanWay delegates to DigFillWalk.Plan");
        C(tn.Contains("if (_fw.OpenedNow)") && tn.Contains("if (_fw.RecloseAfterMine())") && !tn.Contains("PermitWall"), "DGF walk: normal walk opens placed walls and re-closes immediately after mining one cell");
        C(tn.Contains("_fw.FillOn = policy.FillOn && _placedWall != null;") && tn.Contains("if (policy.StartTrapped && _fw.StartTrapped(true))")
            && tn.Contains("CloseWall = _fw.TrappedCloser(_preClose, _placedWall);") && tn.Contains("CloseWall = _fw.CountOthers(_placedWall, _preClose);"),
            "DGF walk: walk state takes WalkPolicy flags, uses 2-arg TrappedCloser when trapped, and CountOthers otherwise");
        C(tn.Contains("_placedWall = policy.ClosePlaced;") && pol.Contains("var closer = PlacedWallCloser(server, player);") && tn.Contains("if (_fw.Interrupt(true, now, bp.x, bp.z, PathNow))"), "DGF walk: WalkPolicy supplies PlacedWallCloser and walking interrupt uses DigFillWalk.Interrupt");
        C(tn.Contains("if (TryFill(server, player, now, true)) return true;") && tn.Contains("if (TryFill(server, player, now, false)) return true;"), "DGF walk: fills after a mine (past) and before the walk ends (walk over)");
        C(tn.Contains("bool next = _fw.NextFill(pos.x, pos.z, PathNow(), walkOver, bag, owe, out var cell, out int block);") && tn.Contains("new PlaceSkill((ObjectID)block, t) { Key = $\"digfill:{cell.X},{cell.Y}\" }"), "DGF walk: the next fill is the walk state's, placed by the existing PlaceSkill");
        C(tn.Contains("_childMine = !brk && _fw.FillOn && IsFillCell(w.p, w.obj);") && tn.Contains("var k = _fw.Mined(_childTarget.x, _childTarget.y, (int)_childObj, 1, true, _targetIsWall && math.all(_childTarget == _target), true);"),
            "DGF walk: every placed fill cell mined goes to DigFillWalk.Mined");
        C(tn.Contains("DigFillRules.Line(\"opened\"") && tn.Contains("DigFillRules.Line(\"filled\"") && tn.Contains("DigFillRules.Line(\"left-open\""), "DGF walk: log lines opened / filled / left-open");
        int cl = tn.IndexOf("public override void Cleanup(World server)", tn.IndexOf("public class TunnelSkill", StringComparison.Ordinal), StringComparison.Ordinal);
        int ow = tn.IndexOf("        if (_fw.AnyOpen)\n", cl, StringComparison.Ordinal);
        C(cl > 0 && ow > cl && tn.IndexOf("foreach (var c in _fw.EndOwes()) Owe(c, whyKind, whyDetail);", cl, StringComparison.Ordinal) > ow,
            "DGF debt walk: Cleanup owes every open cell whatever the end (no status condition)");
        C(tn.Contains("DigFillDebt.Of(_who).Add(c.X, c.Y, c.Obj, c.Depth, Key, whyKind, whyDetail, c.Placed);"), "DGF debt walk: owed per character (its id at Start)");
        C(tn.Contains("if (place is PlaceSkill ps && ps.TileFault && !DigFillRules.IsOverlapStale(place.Reason))") && tn.Contains("AIPlanner.AddEventRecord(EventRecord.BaseWorldDigFillDropped(c.X, c.Y, DigFillDropKind.PlaceFailed, detail: place.Reason), force: false);"), "DGF walk: a non-overlap tile fault fill is not owed, told upward once");
        string cand = Src("AIBrain.Candidates.cs");
        C(cand.Contains("            try { AddEdge(AIBrain.DigFillRows(server, player, guardBlocks)); }"), "DGF debt rows: each preparation offers the owed cells after the base keeping's rows");
        C(bw.Contains("int gone = d.Settle(c => AIWallData.TryReadLoadedWall(server, new int2(c.x, c.y), out bool loaded, out bool hasWall, out _) && loaded && hasWall);") && bw.Contains("kind = \"place\", key = $\"place:{id}@{t.x},{t.y}\", itemId = id, tile = t, placeAt = true, placeDebtFill = true, progress = false, targetLabel = DigFillDebt.RowTag,")
            && bw.Contains("desc = DigFillDebt.RowDesc(t.x, t.y, id.ToString(), r.it.WhyKind, r.it.WhyDetail, r.it.Placed),"), "DGF debt rows: settled wall dropped; place row tagged basefill");
        C(bw.Contains("if (!it.Told) { d.MarkTold(it); AIPlanner.AddEventRecord(EventRecord.BaseWorldDigFillNoBlock(it.X, it.Y, it.WhyKind, it.WhyDetail), force: true);"), "DGF debt rows: no wall block told upward once (MarkTold persisted, force: true), kept for later");
        C(bw.Contains("foreach (var it in expired) DigFillDrop(it.X, it.Y, it.Obj,") && br.Contains("DigFillDebtEnded(s);") && bw.Contains("bool tileFault = ps.TileFault && !DigFillRules.IsOverlapStale(s.Reason);") && bw.Contains("if (d.Failed(x, y, tileFault))"),
            "DGF debt rows: expired items and failed debt places are dropped and told");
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
        var g = DigFillDebt.Of("g");
        g.Add(3, -1, 9, 2, "gather", "밖에서 넘긴 칸");
        C(g.Count == 1 && g.Items[0].Source == "gather" && g.Items[0].Obj == 9 && g.Items[0].Depth == 2, "DGF debt: cell and block added to member debt");
        C(DigFillDebt.RowDesc(3, -1, "흙 블록", "").StartsWith("놓인 벽 (3,-1) 메우기"), "DGF debt: the row says 놓인 벽 (x,y) 메우기");
        g.Add(4, -1, 9, 2, "gather", "광석 캔 칸");
        var g4 = g.Items.First(i => i.X == 4);
        C(g4.Why == "광석 캔 칸" && DigFillDebt.RowDesc(4, -1, "x", g4.Why).Contains("광석 캔 칸") && DigFillDebt.RowTag == "basefill", "DGF debt: row sentence (why) and basefill row tag preserved");
        // 검수 1 중3: tries and expiry
        var t = DigFillDebt.Of("t"); t.Add(1, 1, 9, 1, "walk", "x");
        C(!t.Failed(1, 1, false) && !t.Failed(1, 1, false) && t.Failed(1, 1, false) && t.Count == 0, "DGF debt (중3): dropped at the third failed place (DebtTries)");
        t.Add(2, 2, 9, 1, "walk", "x");
        C(t.Failed(2, 2, true) && t.Count == 0, "DGF debt (중3): a place the tile cannot take (object, water, no stand) drops it at once");
        C(!t.Failed(9, 9, true), "DGF debt: not an owed cell → nothing");
        long fakeUnix = 100000;
        var prevClock = DigFillDebt.UnixNow;
        DigFillDebt.UnixNow = () => fakeUnix;
        try
        {
            t.Add(3, 3, 9, 1, "walk", "x");
            t.Rows(new List<(int, int)> { (9, 1) }, 100f, out _, out var ex0);
            fakeUnix += (long)DigFillRules.DebtSeconds + 1;
            var rr = t.Rows(new List<(int, int)> { (9, 1) }, 100f + DigFillRules.DebtSeconds + 1f, out _, out var ex1);
            C(ex0.Count == 0 && ex1.Count == 1 && rr.Count == 0 && t.Count == 0, "DGF debt (중3): expired DebtSeconds after creation (Unix clock) — no row, given to the caller to tell");
        }
        finally { DigFillDebt.UnixNow = prevClock; }
        DigFillDebt.ClearAll();
    }

    static void Others()
    {
        MoveRunRow Row(int others) => new MoveRunRow { Kind = "dig", Key = "dig:0,50", ExKey = "dig:0,50", X = 0, Y = 50, Dist = 30, Progress = true, Dest = true, DestSteps = 30, DestWalls = 2,
            OthersWalls = others, OthersAt = others > 0 ? "(0,40)" : "" };
        MoveRunFacts F() => new MoveRunFacts { Step = GoalKind.Home, Now = 0f, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f, RunningKey = "", SeenCells = 100,
            HasDest = true, DestX = 0f, DestY = 52f, DestLabel = "시험 장소" };
        var P = MoveRunParams.Default;
        var two = new MoveRunState(401).Decide(new List<MoveRow> { Row(2), new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" } }, F(), P);
        var one = new MoveRunState(402).Decide(new List<MoveRow> { Row(1), new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" } }, F(), P);
        C(two.Index == 0 && two.Rule == "M-목적지로" && two.Why.Contains("놓인 벽을 파고 지나간 뒤 메우는 선택지") && one.Rule == "M-목적지로",
            $"DGF others: a way past placed walls is picked ({two.Rule}/{one.Rule})");
        string tn = Src("AITunnelSkill.cs"), pol = Src("AIWayLayer.Policy.cs"), ms = Src("AIBrain.MoveScript.cs");
        C(tn.Contains("var policy = AIWayLayer.WalkPolicy(server, player, this, preClose, _allowEdge);") && tn.Contains("_placedWall = policy.ClosePlaced;")
            && tn.Contains("private bool IsFillCell(int2 p, ObjectID obj) => _placedWall != null && _placedWall(p, obj);"),
            "DGF others wiring: TunnelSkill uses WalkPolicy ClosePlaced as unified fill closer");
        C(!ms.Contains("MoveScriptOthersWall") && pol.Contains("var closer = PlacedWallCloser(server, player);") && !ms.Contains("OthersFillFor"),
            "DGF others wiring: WalkPolicy delegates to PlacedWallCloser");
    }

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
    static (bool trapped, int picked) Verdict(bool ownBase)
    {
        bool Wall((int x, int y) c) => Ring(c.x, c.y) == 1 || Ring(c.x, c.y) > 8;
        var lk = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), c => Ring(c.X, c.Y) > 8 ? -1 : Wall((c.X, c.Y)) ? 0 : 1, 24);
        bool edgeRule = true;
        Func<AITravelRules.Cell, int> hits = c =>
        {
            if (!Wall((c.X, c.Y))) return 0;
            if (edgeRule && ownBase && Ring(c.X, c.Y) == 1) return 0;
            return 1;
        };
        var digs = lk.Digs(hits, 1); bool trapped = false;
        if (ownBase && digs.Count == 0 && AIWayRules.Trapped(lk, c => !Wall(c)).IsTrapped)
        {
            trapped = true;
            edgeRule = false;
            var w0 = lk.Digs(hits, MoveStepRules.JudgeKeyTrapped(1));
            if (w0.Count > 0) digs = w0;
        }
        return (trapped, AIExploreJudge.Pick(digs, false, lk.Walk.New).Count);
    }
    static (bool trapped, int picked) VerdictThick(int wallThickness)
    {
        bool Wall((int x, int y) c) { int r = Ring(c.x, c.y); return (r >= 1 && r <= wallThickness) || r > wallThickness + 6; }
        var lk = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), c => Ring(c.X, c.Y) > wallThickness + 6 ? -1 : Wall((c.X, c.Y)) ? 0 : 1, 24);
        bool edgeRule = true;
        Func<AITravelRules.Cell, int> hits = c =>
        {
            if (!Wall((c.X, c.Y))) return 0;
            if (edgeRule && Ring(c.X, c.Y) == 1) return 0;
            return 1;
        };
        var digs = lk.Digs(hits, 1); bool trapped = false;
        if (digs.Count == 0 && AIWayRules.Trapped(lk, c => !Wall(c)).IsTrapped)
        {
            trapped = true;
            edgeRule = false;
            var w0 = lk.Digs(hits, MoveStepRules.JudgeKeyTrapped(1));
            if (w0.Count > 0) digs = w0;
        }
        return (trapped, AIExploreJudge.Pick(digs, false, lk.Walk.New).Count);
    }
    static void Review2()
    {
        var own = Verdict(true); var brick = Verdict(false);
        var thick = VerdictThick(5);
        C(own.trapped && own.picked > 0, $"DGF review2 own base: sealed in — trapped, dig out offered ({own.picked})");
        C(thick.trapped && thick.picked == 0, $"DGF review2 thick base enclosure: sealed in behind 5+ walls — trapped propagates even when JudgeDigs finds 0 digs ({thick.picked})");
        C(brick.picked > 0, $"DGF review2 placed wall ring: dig out offered ({brick.picked})");
        string ex = Src("AIBrain.Candidates.Explore.cs");
        var exAst = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var jdAst = RoslynRules.FindMethod(exAst, "JudgeDigs", "CandBuild");
        string jdText = jdAst.ToFullString();
        int idxTrappedIf = jdText.IndexOf("if (trappedVerdict.IsTrapped)", StringComparison.Ordinal);
        int idxTrappedTrue = jdText.IndexOf("trapped = true;", StringComparison.Ordinal);
        int idxTrappedTrueLast = jdText.LastIndexOf("trapped = true;", StringComparison.Ordinal);
        int idxWithoutDigsIf = jdText.IndexOf("if (withoutDigs.Count > 0)", StringComparison.Ordinal);
        C(ex.Contains("if (AIEdge.AnyPlanActive && digs.Count == 0)")
            && ex.Contains("trappedVerdict = AIWayLayer.Trapped(server, player, look, protectOwnEdge: true, tr: tr, miningDamage: dmg);")
            && ex.Contains("if (trappedVerdict.IsTrapped)")
            && ex.Contains("if (edgeRule && AIEdge.AnyPlanActive && AIEdge.OpensEdge(t)) return default;")
            && idxTrappedIf > 0 && idxTrappedTrue > idxTrappedIf && idxTrappedTrue < idxWithoutDigsIf && idxTrappedTrue == idxTrappedTrueLast,
            "DGF review2 wiring: JudgeDigs relaxes own-base edge when PlanActive and enclosed, and sets trapped=true once right inside trappedVerdict.IsTrapped before withoutDigs");
        Func<(int x, int y), bool> ring = c => Ring(c.x, c.y) == 1;
        Func<(int x, int y), object, bool> placedW = (c, o) => ring(c);
        var w = new DigFillWalk { FillOn = true };
        var before = w.CountOthers(placedW, null);
        bool startT = w.StartTrapped(true);
        var closer = w.TrappedCloser(null, placedW);
        C(startT && !Reach((2, 2), (2, 8), c => before(c, null)) && Reach((2, 2), (2, 8), c => closer(c, null)),
            "DGF review2 walk: trapped in placed wall ring — StartTrapped opens placed walls until out");
        w.Mined(2, 5, 9, 1, true, false, placed: true);
        bool nf = w.NextFill(2f, 7f, new List<(int x, int y)> { (2, 4), (2, 5), (2, 6), (2, 7), (2, 8) }, false, new List<(int, int)> { (9, 3) }, null, out var fc, out _);
        C(nf && fc.Y == 5 && fc.Placed, "DGF review2 walk: mined placed wall is filled once past");
        var pre = w.TrappedCloser<(int x, int y), object>((c, o) => c == (2, 5), null);
        C(pre != null && pre((2, 5), null) && !pre((0, -1), null), "DGF review2 walk: pre-closed walls stay closed");
        var wk = new DigFillWalk { FillOn = true }; int opened = 0;
        var ck = wk.CountOthers(placedW, null);
        var got = wk.Plan(() => { Reach((2, 2), (2, 8), c => ck(c, null)); return (string)null; }, () => wk.Asked, 6, () => { opened++; return "open"; }, p => 10, p => true, () => true, p => true, null);
        C(wk.Asked > 0 && opened == 1 && got == "open" && wk.FillMode, $"DGF review2 K: closed planning held by placed walls — asks counted ({wk.Asked}), open way planned and taken");
        var we = new DigFillWalk { FillOn = true };
        C(we.Mined(3, 5, 9, 1, true, false, placed: true) == DigFillRules.Mined.Owe && we.EndOwes().Exists(c => c.Placed && c.Y == 5), "DGF review2: placed wall dug outside fill mode is owed at end");
        C(DigFillRules.KeepPlain(-1, 12) && DigFillRules.KeepPlain(40, 12) && !DigFillRules.KeepPlain(30, 12),
            "DGF review2 KeepPlain: no round way or > N longer keeps plain; within N keeps round");
        var wm = new DigFillWalk { FillOn = true, FillMode = true }; wm.Mined(0, -1, 9, 1, true, false);
        var mp = new List<(int x, int y)> { (0, 0), (0, -1), (0, -2), (0, -3), (0, -4) };
        bool m1 = wm.Interrupt(true, 1f, 0f, -3f, () => mp), m2 = wm.Interrupt(true, 1.1f, 0f, -3f, () => mp), m3 = wm.Interrupt(false, 2f, 0f, -3f, () => mp);
        C(m1 && !m2 && !m3, "DGF review2 M: walking 2 past a dug cell cuts walk for fill (once per 0.25 s; not when not walking)");
        C(DigFillDebt.RowDesc(1, 2, "x", "", true).StartsWith("놓인 벽 (1,2) 메우기") && DigFillDebt.RowDesc(1, 2, "x", "").StartsWith("놓인 벽 (1,2)")
            && DigFillDebt.NoBlockEvent(1, 2, "", true).StartsWith("놓인 벽") && DigFillDebt.DropEvent(1, 2, "", true).StartsWith("놓인 벽")
            && !DigFillRules.Decide(-1, 3, true, true, false).Why.Contains("기지") && DigFillRules.WallWord() == "놓인 벽",
            "DGF words: unified 놓인 벽 across rows, events, and WallWord");
        string tn = Src("AITunnelSkill.cs");
        C(tn.Contains("$\" · {DigFillRules.WallWord()} {_fw.DugN}칸 파고") && tn.Contains("string DigFillWhyText => string.IsNullOrEmpty(_fw.Why) || _fw.Opened ? \"\" : $\" · {DigFillRules.WallWord()}: {_fw.Why}\";"),
            "DGF review2 words wiring: walk end sentence and failure reason use unified WallWord");
    }

    static void Review3()
    {
        Func<(int x, int y), object, bool> bricks = (c, o) => Ring(c.x, c.y) == 1;
        Func<(int x, int y), object, bool> fence = (c, o) => c.y == 7 && Math.Abs(c.x) <= 8;
        var w1 = new DigFillWalk { FillOn = true };
        bool t1 = w1.StartTrapped(true);
        var c1 = w1.TrappedCloser<(int x, int y), object>(null, bricks);
        bool out1 = Reach((2, 2), (2, 6), c => c1 != null && c1(c, null));
        w1.Mined(2, 5, 9, 1, true, false, placed: true);
        var owe1 = new List<DigFillCell>();
        bool n1 = w1.NextFill(2f, 6.9f, new List<(int x, int y)> { (2, 5), (2, 6) }, false, new List<(int, int)>(), owe1, out _, out _);
        C(t1 && out1 && !n1 && owe1.Count == 1 && owe1[0].Placed && DigFillRules.Decide(-1, 10, false, false, true).Dig,
            "DGF review3: trapped with no block and no bag room — dug out anyway, wall owed");
        var w2 = new DigFillWalk { FillOn = true };
        w2.StartTrapped(true);
        var c2 = w2.TrappedCloser<(int x, int y), object>(null, (c, o) => bricks(c, o) || fence(c, o));
        bool inside = Reach((2, 2), (2, 8), c => c2(c, null));
        bool esc = w2.Escape();
        bool fenceClosed = c2((2, 7), null) && w2.Asked > 0;
        int opened = 0;
        var near = w2.Plan(() => { w2.Asked++; return "door"; }, () => w2.Asked, 2, () => { opened++; return "open"; }, p => p == "door" ? 12 : 4, p => p == "open", () => true, p => true, null);
        var w2b = new DigFillWalk { FillOn = true }; w2b.StartTrapped(true); w2b.Escape();
        var far = w2b.Plan(() => { w2b.Asked++; return (string)null; }, () => w2b.Asked, 2, () => { opened++; return "open"; }, p => 4, p => true, () => true, p => true, null);
        C(inside && esc && fenceClosed && near == "door" && !w2.Opened && far == "open" && w2b.Opened && w2b.FillMode,
            "DGF review3: trapped walk escapes and restores placed walls to closed with normal 20-tile rule");
        C(!new DigFillWalk { FillOn = true }.Escape(), "DGF review3: a walk not started trapped has nothing to escape");
        string ms = Src("AIBrain.MoveScript.cs");
        C(ms.Contains("if (DigFillRules.KeepPlain(rd.Plan != null ? rd.Plan.TotalEst : -1, way.TotalEst, rd.Plan != null && rd.Plan.partial, way.partial)) return;"),
            "DGF review3 pin: MoveOthersRound asks KeepPlain with TotalEst and partial flags");
    }

    static void Review4()
    {
        var w = new DigFillWalk { FillOn = true };
        w.StartTrapped(true);
        bool opener = false; int planNo = 0; var log = new List<string>();
        Func<(int x, int y), object, bool> fence = (c, o) => c.y == 7;
        var trapped = w.TrappedCloser<(int x, int y), object>(null, fence);
        string Closed()
        {
            if (planNo == 2 && !w.Escaped) w.Escape();
            if (opener) return "open-walk";
            return Reach((2, 9), (2, 5), c => trapped(c, null)) ? "closed" : null;
        }
        string Plan()
        {
            planNo++;
            var got = w.Plan(Closed, () => w.Asked, 4, () => "open-walk", p => 6, p => p == "open-walk", () => true, p => true, l => log.Add(l));
            if (w.OpenedNow) opener = true;
            return got;
        }
        string p1 = Plan();
        opener = false;
        string p2 = Plan(); bool now2 = w.OpenedNow;
        string p3 = Plan(); bool now3 = w.OpenedNow;
        C(p2 == "open-walk" && now2 && opener && p3 == "open-walk" && w.Escaped && w.Opened,
            $"DGF review4: escape inside closed planning — plan 2 opens (OpenedNow), plan 3 keeps open ({p1}, {p2}, {p3})");
        C(!now3, "DGF review4: plan after opening one has OpenedNow false");
        var w5 = new DigFillWalk { FillOn = true }; w5.StartTrapped(true); int open5 = 0;
        var g5 = w5.Plan(() => { w5.Escape(); w5.Asked++; return "door"; }, () => w5.Asked, 4, () => { open5++; return "open"; }, p => p == "door" ? 30 : 6, p => p == "open", () => true, p => true, null);
        bool now5 = w5.OpenedNow;
        var g5b = w5.Plan(() => { w5.Asked++; return "door"; }, () => w5.Asked, 4, () => { open5++; return "open"; }, p => p == "door" ? 30 : 6, p => p == "open", () => true, p => true, null);
        C(g5 == "open" && now5 && w5.Opened && w5.FillMode && w5.Escaped && open5 == 1 && !w5.OpenedNow && g5b == "door",
            "DGF review4: escaped with far door opens once and does not reopen on next plan");
        var w5n = new DigFillWalk { FillOn = true }; w5n.StartTrapped(true);
        var g5n = w5n.Plan(() => { w5n.Escape(); w5n.Asked++; return "door"; }, () => w5n.Asked, 4, () => "open", p => p == "door" ? 30 : 6, p => p == "open", () => false, p => false, null);
        C(g5n == "door" && !w5n.OpenedNow && !w5n.Opened && w5n.Why.Contains("파지 않음"),
            "DGF review4: escaped with far door and no block/room refused by normal rule");
        var w2 = new DigFillWalk { FillOn = true }; w2.StartTrapped(true);
        var g2 = w2.Plan(() => { w2.Escape(); w2.Asked++; return "door"; }, () => w2.Asked, 4, () => "open", p => p == "door" ? 10 : 6, p => true, () => true, p => true, null);
        C(g2 == "door" && !w2.OpenedNow && !w2.Opened, "DGF review4: escaped with near closed way keeps closed way");
        var w3 = new DigFillWalk { FillOn = true }; w3.StartTrapped(true);
        string why0 = w3.Why;
        var c3 = w3.TrappedCloser<(int x, int y), object>(null, (c, o) => c.y == 7);
        w3.Escape(); c3((0, 7), null);
        C(why0.Contains("갇힘") && w3.Why == "" && w3.Asked == 1,
            "DGF review4: out of trap clears trapped sentence and counts placed wall asks");
        string tn = Src("AITunnelSkill.cs");
        C(tn.Contains("if (_fw.OpenedNow)") && !tn.Contains("bool was = _fw.Opened;"), "DGF review4 wiring: PlanWay opens closers on OpenedNow");
    }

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
    sealed class FenceWalk
    {
        public readonly DigFillWalk W = new DigFillWalk { FillOn = true };
        public Func<(int x, int y), object, bool> Close, Others;
        public (int x, int y) Body = (2, 2), To = (2, 8);
        public Func<TrappedVerdict> WalkNew; public bool Have, Room; public int Looks; public readonly List<string> Log = new List<string>();
        public FenceWalk(Func<(int x, int y), object, bool> others, Func<TrappedVerdict> walkNew)
        {
            Others = others; WalkNew = walkNew == null ? null : (Func<TrappedVerdict>)(() => { Looks++; return walkNew(); });
            Close = W.CountOthers(others, null);
        }
        public P Plan()
        {
            var got = W.Plan(() => { int s = Steps(Body, To, c => Close(c, null)); return s < 0 ? null : new P { Tiles = s, Name = "closed" }; },
                () => W.Asked, DigFillRules.LowerBound(Body.x, Body.y, To.x, To.y),
                () => { int s = Steps(Body, To, null); return s < 0 ? null : new P { Tiles = s, Band = true, Name = "open" }; },
                p => p.Tiles, p => p.Band, () => Have, p => Room, l => Log.Add(l), WalkNew);
            if (W.OpenedNow)
            {
                Close = (c, o) => false;
                if (W.Fenced && !W.Escaped) Close = W.TrappedCloser(null, Others);
            }
            return got;
        }
    }
    static void Review6()
    {
        var dug = new HashSet<(int x, int y)>();
        Func<(int x, int y), object, bool> fence = (c, o) => Ring(c.x, c.y) == 1 && !dug.Contains(c);
        Func<(int x, int y), bool> unseen = c => false;
        Func<AITravelRules.Cell, int> st = c => Ring(c.X, c.Y) > 8 || unseen((c.X, c.Y)) ? -1 : fence((c.X, c.Y), null) ? 0 : 1;
        Func<TrappedVerdict> look = () => AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), st, 24), c => !fence(c, null));
        C(look().IsTrapped, "DGF 6차 scene: the fence cage seen whole — the body has no way out without breaking a placed wall");

        var a = new FenceWalk(fence, look);
        var a1 = a.Plan();
        C(a1 != null && a1.Name == "open" && a.W.Fenced && a.W.FillMode && a.W.OpenedNow && a.W.Why == DigFillRules.FenceWhy && a.Log.Exists(l => l.StartsWith("dig-fill on: 놓인 벽에 갇힘")),
            $"DGF 6차 A: fenced in with no block and no bag room — read trapped, dug out ({a.W.Why})");
        var a2 = a.Plan();
        C(a2 != null && a.W.Opened && !a.W.Escaped && !a.W.OpenedNow && a.Close((2, 5), null) == false,
            "DGF 6차 A: the next plan before the dig — still fenced, placed walls open, nothing opened again");
        dug.Add((2, 5)); a.Body = (2, 4);
        var kA = a.W.Mined(2, 5, 9, 1, true, false, placed: true);
        var a3 = a.Plan();
        C(kA == DigFillRules.Mined.Fill && a.W.Escaped && !a.W.Opened && a.W.FillMode && a3 != null && a3.Name == "closed" && a.Close((0, 5), null) && a.Log.Exists(l => l.StartsWith("dig-fill: out of the walls")),
            "DGF 6차 A: dug through — out: placed walls closed again, closed way taken, fill mode kept");
        a.Body = (2, 7);
        var oweA = new List<DigFillCell>();
        bool nA = a.W.NextFill(2f, 7f, new List<(int x, int y)> { (2, 6), (2, 7), (2, 8) }, false, new List<(int, int)>(), oweA, out _, out _);
        var debt = DigFillDebt.Of("dgf6"); foreach (var c in oweA) debt.Add(c.X, c.Y, c.Obj, c.Depth, "dig:2,8", "걸음 안에서 메울 블록이 없음", c.Placed);
        var rowsA = debt.Rows(new List<(int, int)>(), 0f, out var noBlockA, out _);
        C(!nA && oweA.Count == 1 && oweA[0].Placed && rowsA.Count == 0 && noBlockA.Count == 1 && DigFillDebt.NoBlockEvent(noBlockA[0].X, noBlockA[0].Y, noBlockA[0].Why, noBlockA[0].Placed).StartsWith("놓인 벽 (2,5)를 파고 지나간 뒤 메우지 못함"),
            "DGF 6차 A: past the hole with no block — owed and told upward (NoBlockEvent 놓인 벽)");
        debt.Remove(2, 5);
        dug.Clear();
        var ctl = new FenceWalk(fence, null);
        C(ctl.Plan() == null && !ctl.W.Fenced && !ctl.W.FillMode && ctl.W.Why.Contains("파지 않음"), "DGF 6차 A control: no look read — refused");

        unseen = c => c == (4, 4);
        C(look().Status == TrappedKind.No, "DGF 6차 B scene: unseen corner — way out");
        var b = new FenceWalk(fence, look);
        var b1 = b.Plan();
        C(b1 == null && !b.W.Fenced && !b.W.FillMode && !b.W.OpenedNow && b.W.Why.Contains("파지 않음") && b.Looks == 1,
            "DGF 6차 B: new ground on foot — not trapped, refused");
        var bh = new FenceWalk(fence, look) { Have = true };
        var bh1 = bh.Plan();
        C(bh1 != null && bh1.Name == "open" && !bh.W.Fenced && bh.W.FillMode && bh.W.Why.Contains("닫은 길 없음"), "DGF 6차 B: with a block — usual dig");
        unseen = c => false;

        var door = (x: 5, y: 3);
        var cN = new FenceWalk((c, o) => fence(c, o) && c != door, look);
        var cN1 = cN.Plan();
        C(cN1 != null && cN1.Name == "closed" && !cN.W.Fenced && !cN.W.FillMode && cN.Looks == 0, "DGF 6차 C: door near — closed way, no look");
        var wf = new DigFillWalk { FillOn = true }; int looksF = 0;
        var gf = wf.Plan(() => { wf.Asked++; return "door"; }, () => wf.Asked, 6, () => "open", p => p == "door" ? 40 : 6, p => p == "open", () => false, p => false, null, () => { looksF++; return new TrappedVerdict(TrappedKind.Yes, TrappedReason.Enclosed); });
        C(gf == "door" && !wf.Fenced && !wf.FillMode && wf.Why.Contains("파지 않음") && looksF == 0,
            "DGF 6차 C: far door with no block/room — refused, door walked");

        var u = new FenceWalk(fence, () => TrappedVerdict.Unavailable);
        C(u.Plan() == null && !u.W.Fenced && !u.W.FillMode, "DGF 6차: unknown look — not trapped");
        C(AIWayRules.Trapped(null, c => true).IsUnknown, "DGF 8차: no look — unknown");
        var wo = new FenceWalk(fence, look); wo.W.WalkOnly = true;
        C(wo.Plan() == null && !wo.W.Fenced && !wo.W.FillMode && wo.W.Why.Contains("부수지 않는"), "DGF 6차: WalkOnly fenced — never dug");
        var vYes = new TrappedVerdict(TrappedKind.Yes, TrappedReason.Enclosed);
        var vNo = new TrappedVerdict(TrappedKind.No, TrappedReason.UnseenGround);
        C(!DigFillRules.FenceTrapped(-1, true, TrappedVerdict.Unavailable) && !DigFillRules.FenceTrapped(-1, true, vNo)
            && !DigFillRules.FenceTrapped(5, true, vYes) && DigFillRules.FenceTrapped(-1, true, vYes)
            && !DigFillRules.FenceTrapped(-1, false, vYes),
            "DGF 6차: FenceTrapped checks closedTiles < 0, placedAsked, and verdict.IsTrapped");

        string tn = Src("AITunnelSkill.cs"), pol = Src("AIWayLayer.Policy.cs");
        C(tn.Contains("() => AIWayLayer.Trapped(server, player, placedWall: _placedWall, protectOwnEdge: !_initAllowEdge),")
            && pol.Contains("using (AIFrameProf.S(\"way.trapped\"))")
            && pol.Contains("return AIWayRules.Trapped(")
            && pol.Contains("if (AIEdge.PassDoorTile(t)) return AIWayRules.CanPassOnEscape(true, false, false, false, 0, false);")
            && pol.Contains("bool walkableNow = cell.Walkable && !(cell.HasWater && !cell.HasBridge);")
            && pol.Contains("return AIWayRules.CanPassOnEscape(false, true, false, false, w.hits, isProtected);"),
            "DGF 6차·8차 wiring: PlanWay delegates trapped check to AIWayLayer.Trapped -> AIWayRules.Trapped");
        C(tn.Contains("CloseWall = _fw.Fenced && !_fw.Escaped ? _fw.TrappedCloser(_preClose, _placedWall) : _preClose;"),
            "DGF 6차 wiring: fenced walk uses 2-arg TrappedCloser");
    }

    static void Review7()
    {
        bool Mine((int x, int y) c) => c.y == 6;
        Func<(int x, int y), object, bool> mineOn = (c, o) => Mine(c);
        var vNo = new TrappedVerdict(TrappedKind.No, TrappedReason.UnseenGround);
        var w1 = new FenceWalk(mineOn, () => vNo) { Have = true, Room = true };
        var p1 = w1.Plan();
        var k1 = w1.W.Mined(2, 6, 9, 2, mineOn((2, 6), null), false, placed: true);
        bool n1 = w1.W.NextFill(2f, 8f, new List<(int x, int y)> { (2, 7), (2, 8) }, false, new List<(int, int)> { (9, 1) }, null, out var c1, out int b1);
        C(p1 != null && p1.Name == "open" && w1.W.Asked > 0 && !w1.W.Fenced && w1.W.FillMode && k1 == DigFillRules.Mined.Fill && n1 && c1.Y == 6 && c1.Placed && b1 == 9,
            "DGF 7차: walk past own placed wall — closed first, dug and filled once past");
        var w2 = new FenceWalk(mineOn, () => vNo) { Room = true };
        var p2 = w2.Plan(); w2.W.Mined(2, 6, 9, 2, mineOn((2, 6), null), false, placed: true);
        var owe2 = new List<DigFillCell>();
        bool n2 = w2.W.NextFill(2f, 8f, new List<(int x, int y)> { (2, 7), (2, 8) }, false, new List<(int, int)>(), owe2, out _, out _);
        C(p2 != null && w2.W.FillMode && !n2 && owe2.Count == 1 && owe2[0].Placed && DigFillDebt.NoBlockEvent(2, 6, "", owe2[0].Placed).StartsWith("놓인 벽 (2,6)"),
            "DGF 7차: no wall block — dug and owed as 놓인 벽");
        var w3 = new FenceWalk((c, o) => mineOn(c, o) && c.x != 4, () => vNo) { Have = true };
        var p3 = w3.Plan();
        C(p3 != null && p3.Name == "closed" && !w3.W.FillMode, "DGF 7차: gap near — closed way round");
        var dug = new HashSet<(int x, int y)>();
        Func<(int x, int y), object, bool> ownFence = (c, o) => Ring(c.x, c.y) == 1 && !dug.Contains(c);
        Func<AITravelRules.Cell, int> st = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 1 && !dug.Contains((c.X, c.Y)) ? 0 : 1;
        Func<TrappedVerdict> look = () => AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), st, 24), c => !ownFence(c, null));
        var f = new FenceWalk(ownFence, look);
        var f1 = f.Plan(); string why1 = f.W.Why;
        dug.Add((2, 5)); f.Body = (2, 4); f.W.Mined(2, 5, 9, 1, true, false, placed: true);
        var f2 = f.Plan();
        var oweF = new List<DigFillCell>();
        bool nF = f.W.NextFill(2f, 7f, new List<(int x, int y)> { (2, 6), (2, 7), (2, 8) }, false, new List<(int, int)>(), oweF, out _, out _);
        C(f1 != null && f1.Name == "open" && why1 == DigFillRules.FenceWhy && f.W.Escaped && f2 != null && f2.Name == "closed" && !nF && oweF.Count == 1 && oweF[0].Placed,
            "DGF 7차 + 6차: fenced by own placed walls, no block — trapped, dug out, owed");
        dug.Clear();
        string ms = Src("AIBrain.MoveScript.cs"), pol = Src("AIWayLayer.Policy.cs");
        C(pol.Contains("var closer = PlacedWallCloser(server, player);")
            && ms.Contains("var close = AIWayLayer.PlacedWallCloser(server, player);")
            && ms.Contains("if (!way.breaks.ContainsKey(w.p) && placed(w.p, w.obj)) { if (r.OthersWalls++ == 0)"),
            "DGF 7차 wiring: MoveScript and WalkPolicy both classify placed walls through AIWayLayer.PlacedWallCloser");
    }

    static void Review8()
    {
        Func<(int x, int y), object, bool> fence = (c, o) => Ring(c.x, c.y) == 1;
        bool natural = true;
        Func<AITravelRules.Cell, int> st = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 6 || fence((c.X, c.Y), null) ? 0 : 1;
        Func<TrappedVerdict> look = () => AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 7), st, 24), c => natural && Ring(c.x, c.y) == 6);
        var lk0 = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 7), st, 24);
        C(!lk0.Walk.New && lk0.WalkComplete && look().Status == TrappedKind.No, "DGF 8차 scene: pocket seen whole — body has way out through natural wall");
        var r = new FenceWalk(fence, look) { Body = (2, 7), To = (2, 2) };
        var r1 = r.Plan();
        C(r1 == null && !r.W.Fenced && !r.W.FillMode && r.W.Why.Contains("파지 않음") && r.Looks == 1,
            "DGF 8차: target inside placed ring, body free — not trapped, refused");
        natural = false;
        var r2 = new FenceWalk(fence, look) { Body = (2, 7), To = (2, 2) };
        var g2 = r2.Plan();
        C(g2 != null && g2.Name == "open" && r2.W.Fenced && r2.W.Why == DigFillRules.FenceWhy, "DGF 8차: pocket unbreakable — body trapped, dug");
        var inner = (x: 3, y: 3);
        Func<AITravelRules.Cell, int> stIn = c => Ring(c.X, c.Y) > 8 ? -1 : fence((c.X, c.Y), null) || (c.X, c.Y) == inner ? 0 : 1;
        Func<TrappedVerdict> lookIn = () => AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stIn, 24), c => c == inner);
        var ri = new FenceWalk(fence, lookIn);
        var gi = ri.Plan();
        C(lookIn().IsTrapped && gi != null && ri.W.Fenced, "DGF 8차: natural wall inside cage — still trapped");
        var edgeV = AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(0, 0), c => 1, 3), c => false);
        C(edgeV.Status == TrappedKind.Unknown && edgeV.Reason == TrappedReason.WindowEdge && edgeV.HitEdge && !edgeV.IsTrapped,
            "DGF 8차: body walk leaves look window — Unknown(WindowEdge), not trapped");

        var dug = new HashSet<(int x, int y)>();
        Func<(int x, int y), object, bool> two = (c, o) => (Ring(c.x, c.y) == 1 || Ring(c.x, c.y) == 6) && !dug.Contains(c);
        Func<AITravelRules.Cell, int> st2 = c => Ring(c.X, c.Y) > 8 ? -1 : two((c.X, c.Y), null) ? 0 : 1;
        Func<TrappedVerdict> look2 = () => AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), st2, 24), c => false);
        var w = new FenceWalk(two, look2);
        var p1 = w.Plan();
        int asked1 = w.W.Asked;
        var p2 = w.Plan();
        C(p1 != null && w.W.Fenced && p2 != null && !w.W.Escaped && w.W.Asked == asked1,
            $"DGF 8차: fenced plan before dig restores out-read asks (Asked {asked1} -> {w.W.Asked})");
        dug.Add((2, 5)); w.Body = (2, 4); w.W.Mined(2, 5, 9, 1, true, false, placed: true);
        var p3 = w.Plan();
        C(look2().IsTrapped && w.W.Escaped && !w.W.Opened && p3 != null && p3.Name == "closed",
            "DGF 8차: dug through inner ring — out by closed way alone");
    }

    static void Review9()
    {
        C(AIWayRules.CanPassOnEscape(true, true, false, false, 0, true) && AIWayRules.CanPassOnEscape(false, false, true, false, 0, false) && AIWayRules.CanPassOnEscape(false, false, false, true, 0, false)
            && !AIWayRules.CanPassOnEscape(false, false, false, false, 0, false) && AIWayRules.CanPassOnEscape(false, true, false, false, 3, false) && !AIWayRules.CanPassOnEscape(false, true, false, false, 3, true)
            && !AIWayRules.CanPassOnEscape(false, true, false, false, 0, false) && !AIWayRules.CanPassOnEscape(false, true, true, true, 0, false),
            "DGF 9차 CanPassOnEscape: door, walkable, root, breakable non-protected wall");
        Func<int, int, int> Ring2 = (x, y) => Ring(x - 7, y);
        var door = (x: 9, y: 5);
        Func<(int x, int y), object, bool> others = (c, o) => Ring(c.x, c.y) == 1 || (Ring2(c.x, c.y) == 1 && c != door);
        Func<AITravelRules.Cell, int> st = c => Ring(c.X, c.Y) > 8 && Ring2(c.X, c.Y) > 8 ? -1 : (others((c.X, c.Y), null) || (c.X, c.Y) == door) ? 0 : 1;
        bool doorPass = true;
        Func<(int x, int y), bool> pass = c => AIWayRules.CanPassOnEscape(doorPass && c == door, c != door, false, false, 1, others(c, null));
        Func<TrappedVerdict> look = () => AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(9, 2), st, 24), pass);
        var f = new FenceWalk(others, look) { Body = (9, 2), To = (2, 2) };
        var g = f.Plan();
        C(look().Status == TrappedKind.No && g == null && !f.W.Fenced && !f.W.FillMode && f.W.Why.Contains("파지 않음"),
            $"DGF 9차: host room with passable door — not trapped, refused ({f.W.Why})");
        doorPass = false;
        var fc = new FenceWalk(others, look) { Body = (9, 2), To = (2, 2) };
        var gc = fc.Plan();
        C(gc != null && fc.W.Fenced, "DGF 9차 control: door shut — read trapped");
        var gap = (x: 2, y: 5); bool gapWalk = true;
        Func<AITravelRules.Cell, int> stG = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 1 ? 0 : 1;
        Func<(int x, int y), bool> passG = c => c == gap ? AIWayRules.CanPassOnEscape(false, false, gapWalk, false, 0, false) : AIWayRules.CanPassOnEscape(false, true, false, false, 1, true);
        Func<TrappedVerdict> lookG = () => AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stG, 24), passG);
        DigFillWalk WG() => new DigFillWalk { FillOn = true };
        var wg = WG(); var gw = wg.Plan(() => { wg.Asked++; return (string)null; }, () => wg.Asked, 6, () => "open", p => 6, p => true, () => false, p => false, null, lookG);
        gapWalk = false;
        var wn = WG(); var gn = wn.Plan(() => { wn.Asked++; return (string)null; }, () => wn.Asked, 6, () => "open", p => 6, p => true, () => false, p => false, null, lookG);
        C(gw == null && !wg.Fenced && gn == "open" && wn.Fenced, "DGF 9차: walkable gap is way out; water gap is trapped");
        var dug = new HashSet<(int x, int y)>();
        Func<(int x, int y), object, bool> two = (c, o) => (Ring(c.x, c.y) == 1 || Ring2(c.x, c.y) == 1) && !dug.Contains(c);
        Func<AITravelRules.Cell, int> st2 = c => Ring(c.X, c.Y) > 8 && Ring2(c.X, c.Y) > 8 ? -1 : two((c.X, c.Y), null) ? 0 : 1;
        FenceWalk w = null;
        Func<TrappedVerdict> look2 = () => AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(w.Body.x, w.Body.y), st2, 24), c => AIWayRules.CanPassOnEscape(false, true, false, false, 1, two(c, null)));
        w = new FenceWalk(two, look2) { To = (9, 2) };
        var p1 = w.Plan();
        bool fenced1 = w.W.Fenced && p1 != null;
        dug.Add((-1, 2)); w.W.Mined(-1, 2, 9, 1, true, false, placed: true); w.Body = (-2, 2);
        var p2 = w.Plan();
        C(fenced1 && w.W.Escaped && !w.W.Opened && p2 == null && w.W.Why.Contains("파지 않음") && w.Close((5, 2), null) && w.Log.Exists(l => l.Contains("the body's way out")),
            "DGF 9차: out on foot with target still sealed — escaped by body's way out");
        int mode = 0;
        Func<AITravelRules.Cell, int> stC = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 1 ? 0 : 1;
        Func<TrappedVerdict> lookN = () => mode == 0 ? AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stC, 24), c => false) : TrappedVerdict.Unavailable;
        var wN = new FenceWalk((c, o) => Ring(c.x, c.y) == 1, lookN);
        wN.Plan(); bool fN = wN.W.Fenced; mode = 1; wN.Plan();
        C(fN && wN.W.Escaped && !wN.W.Opened, "DGF 9차: unknown body way-out while fenced — out");
        var cage = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stC, 24);
        var b1 = AIWayRules.Trapped(cage, c => false);
        var b2 = AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), c => 1, 5), c => false);
        var b3 = AIWayRules.Trapped(cage, c => false);
        var b4 = AIWayRules.Trapped(cage, c => false);
        C(b1.IsTrapped && b2.Status == TrappedKind.Unknown && b2.Reason == TrappedReason.WindowEdge && b3.IsTrapped && b4.IsTrapped, "DGF 9차: Trapped reuses marks consistently");
        string co = Src(Path.Combine("Core", "AIWayRules.Trapped.cs"));
        int bo = co.IndexOf("static TrappedVerdict TrappedRun(", StringComparison.Ordinal), be = bo < 0 ? -1 : co.IndexOf("\n    }\n", bo, StringComparison.Ordinal);
        string body = bo < 0 || be < 0 ? "" : co.Substring(bo, be - bo);
        C(body.Length > 0 && !body.Contains("HashSet") && !body.Contains("new[]") && !body.Contains("Queue<") && body.Contains("if (_trMark == null || _trMark.Length < n) { _trMark = new int[n]; _trQueue = new int[n]; _trStamp = 0; }"),
            "DGF 9차: TrappedRun allocates marks once");
    }

    static void Review10()
    {
        Func<int, int, int> R3 = (x, y) => Ring(x - 8, y);
        var dug = new HashSet<(int x, int y)>(); int mode = 0;
        Func<(int x, int y), object, bool> two = (c, o) => (Ring(c.x, c.y) == 1 || R3(c.x, c.y) == 1) && !dug.Contains(c);
        Func<AITravelRules.Cell, int> st2 = c => Ring(c.X, c.Y) > 8 && R3(c.X, c.Y) > 8 ? -1 : two((c.X, c.Y), null) ? 0 : 1;
        FenceWalk w = null;
        Func<TrappedVerdict> look2 = () => mode == 1 ? TrappedVerdict.Unavailable : AIWayRules.Trapped(AIExploreJudge.LookFrom(new AITravelRules.Cell(w.Body.x, w.Body.y), st2, 24), c => AIWayRules.CanPassOnEscape(false, true, false, false, 1, two(c, null)));
        w = new FenceWalk(two, look2) { Body = (2, 2), To = (9, 2) };
        var p1 = w.Plan(); bool f1 = w.W.Fenced && !w.W.Escaped;
        mode = 1; var p2 = w.Plan(); bool out2 = w.W.Escaped && !w.W.Opened && p2 == null;
        mode = 0; var p3 = w.Plan(); bool again3 = w.W.Fenced && !w.W.Escaped && w.W.Opened && w.W.OpenedNow && p3 != null && w.Close((7, 2), null) == false && w.W.Why == DigFillRules.FenceWhy;
        int asked3 = w.W.Asked;
        var p3b = w.Plan();
        int asked3b = w.W.Asked; bool kept3b = !w.W.Escaped && asked3b == asked3 && p3b != null;
        dug.Add((5, 2)); w.W.Mined(5, 2, 9, 1, true, false, placed: true); w.Body = (6, 2);
        var p4 = w.Plan();
        C(p1 != null && f1 && out2 && again3 && kept3b,
            $"DGF 10차: trapped -> unknown read -> trapped again re-enters trapped state cleanly ({asked3} -> {asked3b})");
        C(p4 == null && w.W.Escaped && !w.W.Opened && w.Close((7, 2), null) && w.W.Why.Contains("파지 않음") && w.W.FillMode,
            $"DGF 10차: out of ring again — target ring closed and refused ({w.W.Why})");
        Func<AITravelRules.Cell, int> stC = c => Ring(c.X, c.Y) > 8 ? -1 : Ring(c.X, c.Y) == 1 ? 0 : 1;
        var cage = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 2), stC, 24);
        var inner = new List<TrappedVerdict>(); TrappedVerdict outer = default, after = default; string err = "";
        try { outer = AIWayRules.Trapped(cage, c => { inner.Add(AIWayRules.Trapped(cage, d => false)); return false; }); after = AIWayRules.Trapped(cage, c => false); }
        catch (Exception e) { err = e.GetType().Name; }
        C(err == "" && outer.IsTrapped && inner.Count > 0 && inner.TrueForAll(v => v.Status == TrappedKind.Unknown && v.Reason == TrappedReason.Unavailable) && after.IsTrapped && !DigFillRules.FenceTrapped(-1, true, TrappedVerdict.Unavailable),
            "DGF 10차: Trapped re-entry returns Unknown(Unavailable) without disturbing outer call");
    }
}
