// AIDigFill — 기지 벽 파고 메우기 (2026-11-17, 사용자: "벽 못파게 바꾸지 말고 파고 메우게 바꾸는게 낫지 않아?", "애초에 기지는 다
// 공통으로 쓰는거라 내 벽 네 벽 개념이 없는데", "기지에서 나갈 길이 벽뿐인 경우가 발생할수가 없어. 그런경우는 그냥 파고 나가야지";
// 범위 조사 scope.md 3-1·4-2 커밋 1). Unity-free judgments, read by the dig walk (AITunnel.cs TunnelSkill) and — the same function, so a
// row and its walk never disagree — later by the rows that pick a dig (MoveCommonDigWay, the gather hand rules G2~G4):
//   DigFillRules.Decide    whether a walk breaks the base wall band and fills it again (the closed way none or N tiles longer; a block or
//                          bag room; trapped: always)
//   DigFillRules.Due       when a dug band cell is filled (past it PassTiles and not on the way left; the walk over: the body off it)
//   DigFillRules.FillOrder which due cells are filled with the blocks there are (every one; short: the inner cells first)
//   DigFillRules.PickBlock the block a cell is filled with (the broken wall's own block first, else any wall block in the bag)
//   DigFillDebt            the cells left open (a walk cut by a fight, a goal change, a failure; no block) — the next build offers
//                          "기지 벽 (x,y) 메우기" rows from it. AddFromOutside: the one entry for cells dug elsewhere (the gather groups'
//                          band ore, AIGathering — not called yet)
using System;
using System.Collections.Generic;

public struct DigFillVerdict
{
    public bool Dig;       // break the band on this walk and fill each cell again once past it
    public bool Refused;   // the band way would be taken (no closed way, or too long) but there is no block and no bag room: not dug
    public string Why;
}

public struct DigFillCell
{
    public int X, Y, Obj;  // the cell and the wall block it held (an ObjectID as int)
    public int Depth;      // 1: next to a room (the inner ring), 2: farther (the outer ring of a double ring)
    public int Order;      // the order it was dug in
    public bool Placed;    // 검수 2 중4: a wall someone else placed (not a base wall band cell) — said "놓인 벽", a band cell "기지 벽"
}

public static class DigFillRules
{
    // N: the closed way (the band kept closed: round by a door) may be this many tiles longer than the open way; longer, the walk digs
    // through and fills. The one line to change — int.MaxValue: only when there is no closed way (사용자 답 대기; scope.md 3-3 1, 추천 20)
    public const int LongerTiles = 20;
    // past a dug cell this far (Euclidean, tiles) and the cell not on the way left: filled (the same distance as the existing place back,
    // MoveRunParams.ReclosePassTiles)
    public const float PassTiles = 1.5f;
    // the walk over (arrived, or the target mined): a cell the body does not stand in is filled
    public const float StandOffTiles = 0.8f;
    // the gather script's walks (AIBrain.BaseWalls.cs, the gather branch G5): off — the gather conversation turns it on
    public static bool GatherWalksOn = false;
    // 검수 1 중4: the switch of this change — false while AIPlayers/digfill.off exists (AITestSwitches.Refresh). Off: no walk digs and fills
    // (TunnelSkill plans the closed way only, as 3dfeb954), nothing is noted or owed, no debt row, and the move side's filters as before
    public static bool On = true;
    // 검수 1 중3: an owed cell is given up after DebtTries failed places or DebtSeconds after it was first offered (told upward once)
    public const int DebtTries = 3;
    public const float DebtSeconds = 900f;

    // 검수 1 하1: the open way is planned only when the closed way was held by a fill cell (it asked one) and either found none or is longer
    // than the open way could ever be shorter by N — the open way's lower bound is the straight distance (Chebyshev: a way of 4- or 8-way
    // steps is never shorter). A walk inside a base whose closed way is near the straight line plans once, as before
    public static bool PlanOpen(bool on, bool fillOn, bool fillMode, bool openIsEnough, bool closedAskedFill, int closedTiles, int lowerBound, int longer = LongerTiles)
        => on && fillOn && !fillMode && !openIsEnough && closedAskedFill && (closedTiles < 0 || (long)closedTiles - lowerBound > longer);
    public static int LowerBound(int fx, int fy, int tx, int ty) => Math.Max(Math.Abs(tx - fx), Math.Abs(ty - fy));
    // the open plan's verdict: an open way that breaks no fill cell decides nothing (the closed way kept); else Decide
    public static DigFillVerdict Switch(int closedTiles, int openTiles, bool openBreaksFill, bool haveBlock, bool bagRoom)
        => openTiles >= 0 && !openBreaksFill ? new DigFillVerdict { Why = "연 길도 메울 벽을 깨지 않음 — 닫은 길로 감" } : Decide(closedTiles, openTiles, haveBlock, bagRoom, false);
    // 검수 1 중5: the way left of a path for the body at (bx, by) — the tiles after the one nearest the body
    public static HashSet<(int x, int y)> WayLeft(IList<(int x, int y)> path, float bx, float by)
    {
        var left = new HashSet<(int x, int y)>();
        if (path == null || path.Count == 0) return left;
        int near = 0; float best = float.MaxValue;
        for (int i = 0; i < path.Count; i++) { float dx = path[i].x - bx, dy = path[i].y - by; float d = dx * dx + dy * dy; if (d < best) { best = d; near = i; } }
        for (int i = near + 1; i < path.Count; i++) left.Add(path[i]);
        return left;
    }
    // 검수 1 중3 (순서): which due cells are filled — the inner ring first when the blocks are short — and in what order: the cell farthest
    // from the body first. Going out the inner cell is placed standing in the outer hole, then the outer from outside; going in the outer
    // is placed standing in the inner hole, then the inner from the room. So a stand is never closed off by the fill before
    public static List<DigFillCell> FillOrder(IEnumerable<DigFillCell> due, int blocks, float bx, float by, out List<DigFillCell> leftOpen)
    {
        var l = FillOrder(due, blocks, out leftOpen);
        float D(DigFillCell c) { float dx = c.X - bx, dy = c.Y - by; return dx * dx + dy * dy; }
        l.Sort((a, b) => D(b).CompareTo(D(a)) != 0 ? D(b).CompareTo(D(a)) : a.Order.CompareTo(b.Order));
        return l;
    }
    // 검수 1 중1·중2: what a mined cell is to the walk. None: not a fill cell (or off). Fill: noted, filled once past. Owe: noted, not filled
    // in the walk, owed at its end — a walk that ends when the way opens (the hole is its purpose: a fight's dig, a breakable's side; the
    // debt row fills it after), the walk's target cell itself (a band ore: mined, not passed through), or a fill cell the walk was let
    // through without fill mode (trapped with the way-opens end)
    public enum Mined { None, Fill, Owe }
    public static Mined OnMined(bool on, bool fillOn, bool fillCell, bool fillMode, bool openIsEnough, bool targetCell)
        => !on || !fillOn || !fillCell ? Mined.None : openIsEnough || targetCell || !fillMode ? Mined.Owe : Mined.Fill;

    // closedTiles / openTiles: the way's tiles with the band closed / open (-1: no such way). haveBlock: a wall block to fill with in the
    // bag; bagRoom: room for the broken wall's block. trapped: no way out of the base without breaking a base wall — dug whatever the blocks
    // 검수 1 (HEAD 요청, 모양 바뀜): walkOnly — a walk that breaks no wall at all (the base plan side's TunnelSkill.WalkOnly, joined later):
    // never dig and fill, trapped or not
    public static DigFillVerdict Decide(int closedTiles, int openTiles, bool haveBlock, bool bagRoom, bool trapped, int longer = LongerTiles, bool walkOnly = false)
    {
        if (walkOnly) return new DigFillVerdict { Why = "벽을 부수지 않는 걸음 — 파지 않음" };
        if (openTiles < 0) return new DigFillVerdict { Why = "벽을 열어도 길 없음" };
        if (trapped) return new DigFillVerdict { Dig = true, Why = "갇힘 — 파고 나간 뒤 메움" };
        if (closedTiles >= 0 && (long)closedTiles - openTiles <= longer)
            return new DigFillVerdict { Why = $"닫은 길 {closedTiles}칸(연 길 {openTiles}칸보다 {Math.Max(0, closedTiles - openTiles)}칸 김, {LongerText(longer)} 이내) — 닫은 길로 감" };
        string way = closedTiles < 0 ? "닫은 길 없음" : $"닫은 길 {closedTiles}칸이 연 길 {openTiles}칸보다 {closedTiles - openTiles}칸 김";
        if (!haveBlock && !bagRoom) return new DigFillVerdict { Refused = true, Why = $"{way} — 메울 블록도 가방 자리도 없어 파지 않음" };
        return new DigFillVerdict { Dig = true, Why = $"{way} — 파고 지나간 뒤 메움" };
    }
    static string LongerText(int longer) => longer == int.MaxValue ? "제한 없음" : $"{longer}칸";

    // a dug cell is due: the walk over — the body off the cell; walking — PassTiles past it and the cell not on the way left
    public static bool Due(int cx, int cy, float bx, float by, ICollection<(int x, int y)> wayLeft, bool walkOver)
    {
        float dx = bx - cx, dy = by - cy; float d = (float)Math.Sqrt(dx * dx + dy * dy);
        if (walkOver) return d >= StandOffTiles;
        return d >= PassTiles && (wayLeft == null || !wayLeft.Contains((cx, cy)));
    }

    // the due cells in the order they are filled — the inner cells first (Depth), then as dug — and with blocks (-1: no limit) only that
    // many; the rest left open
    public static List<DigFillCell> FillOrder(IEnumerable<DigFillCell> due, int blocks, out List<DigFillCell> leftOpen)
    {
        var l = new List<DigFillCell>(); leftOpen = new List<DigFillCell>();
        if (due == null) return l;
        var all = new List<DigFillCell>(due);
        all.Sort((a, b) => a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth) : a.Order.CompareTo(b.Order));
        foreach (var c in all) if (blocks < 0 || l.Count < blocks) l.Add(c); else leftOpen.Add(c);
        return l;
    }

    // the block a cell is filled with: its own block when the bag holds one, else the first wall block the bag holds (bag: the wall
    // blocks in the bag with counts, in the caller's order), else -1
    public static int PickBlock(int sameObj, IList<(int id, int n)> bag)
    {
        if (bag == null) return -1;
        foreach (var b in bag) if (b.id == sameObj && b.n > 0) return sameObj;
        foreach (var b in bag) if (b.n > 0) return b.id;
        return -1;
    }
    // the wall blocks there are for fills (every count summed)
    public static int Blocks(IList<(int id, int n)> bag) { int n = 0; if (bag != null) foreach (var b in bag) if (b.n > 0) n += b.n; return n; }

    // the depth of a band cell: 1 next to a room of any plan (4-way, the inner ring), else 2
    public static int Depth(IList<BasePlanMap> plans, int x, int y)
    {
        if (plans != null) foreach (var p in plans) if (p != null && !p.Empty && p.Near(x, y)) return 1;
        return 2;
    }

    // 커밋 4 (B1, pol.explore-dig-by-model): the fact a row past base walls says — the walk goes round when the closed way is near, else digs and
    // fills (blocks: the wall blocks in the bag; -1 unknown)
    public static string RowFact(int walls, string at, int blocks)
        => $" · 길이 기지 벽 {walls}칸{(string.IsNullOrEmpty(at) ? "" : $"({at}{(walls > 1 ? " 등" : "")})")}을 지남 — 닫은 길이 없거나 {LongerTiles}칸 넘게 멀면 파고 지나간 뒤 메움{(blocks >= 0 ? $"(가진 벽 블록 {blocks}개)" : "")}";
    // C1 (공용, MoveCommonDigWay): the gather dig way from the verdict — dig: the build's plan (Open), else the closed way when there is one, else
    // none; the NoWay mark — no baseWall any more (a base wall is dug and filled); a refusal past someone else's wall only keeps othersWall
    public static MoveStepRules.DigWay CommonWay(DigFillVerdict v, bool closedWay) => v.Dig ? MoveStepRules.DigWay.Open : closedWay ? MoveStepRules.DigWay.Closed : MoveStepRules.DigWay.None;
    public static string CommonTag(DigFillVerdict v, bool closedWay, bool baseOn) => v.Dig || closedWay || baseOn ? null : MoveStepRules.NoWayOthersWall;
    // 검수 2 중4: the words for a cell — a base wall band cell "기지 벽", a wall someone else placed "놓인 벽"; a way with both "기지 벽·놓인 벽"
    public static string WallWord(bool placed) => placed ? "놓인 벽" : "기지 벽";
    public static string WallWords(bool band, bool placed) => band && placed ? "기지 벽·놓인 벽" : placed ? "놓인 벽" : "기지 벽";
    // 검수 2 중2: whether a walk fills — the one condition the walk's hook (AIBrain.BaseWalls.cs) and the gather dig way (C1, AIBrain.MoveScript.cs
    // DigFillCommonWay) both read, so a row and its walk never decide apart: the gather script's walks with GatherWalksOn, the others the move branch
    public static bool WalkFillOn(bool on, bool gatherInCharge, bool gatherWalksOn, bool move) => on && (gatherInCharge ? gatherWalksOn : move);
    // 검수 2 중5 (R): the hook's flags for a walk — fills (WalkFillOn), and starts trapped (only a walk that fills)
    public static bool HookTrapped(bool fillOn, bool trapped) => fillOn && trapped;
    // 검수 2 중5 (I) · 커밋 4·5 B9: a destination row past base walls or walls someone else made — the plain way stays the row's (its walls a fact)
    // when the walk would dig (no way round, or the way round more than N longer); false: the way round is the row's (as before)
    public static bool KeepPlain(bool on, int roundTiles, int plainTiles) => on && (roundTiles < 0 || Decide(roundTiles, plainTiles, true, true, false).Dig);
    // 검수 2 중5 (P) · 커밋 4 B1 · 검수 2 범위 밖 2: a model dig row whose planned way breaks base wall band cells — Out (left out, as before: off,
    // or its target cell itself a band ore — 띠 광석 is the commit 6 bundle's), Fact (kept, a fact said: the walk digs and fills), Keep (no band)
    public enum BandRow { Keep, Fact, Out }
    public static BandRow BandRowOf(bool on, int bandWalls, bool targetBandOre) => bandWalls <= 0 && !targetBandOre ? BandRow.Keep : !on || targetBandOre ? BandRow.Out : BandRow.Fact;
    // 검수 3 하3: the word before a failure's verdict when no open way broke a fill cell — by what the closed planning was held by (band asks,
    // walls someone else made); neither: "" (no word)
    public static string AskWords(bool band, bool placed) => band || placed ? WallWords(band, placed) : "";
    // 검수 3 하4: a model dig row — the band walls on its way, and whether its target cell itself is a band ore (read only for a wall target on the
    // band: targetOre) — the row's kind (BandRowOf)
    // 7차 E1 (모양 바뀜, 기본값은 예전과 같음): oreFillOk — a band ore target is kept (Fact: its walk mines and owes the cell) when digfill is on and
    // this says so (BandOreOk: a wall block and bag room); null or false: left out as before. Read only for a band ore target with digfill on.
    // The caller (AIBrain.BaseWalls.cs DigBandOut) passes it only in commit6-dig-bandore.patch (the commit 6 bundle)
    public static BandRow DigRowOf(bool on, int bandWalls, bool targetWall, bool targetBand, Func<bool> targetOre, Func<bool> oreFillOk = null)
    {
        bool bandOre = targetWall && targetBand && targetOre != null && targetOre();
        return bandOre && on && oreFillOk != null && oreFillOk() ? BandRow.Fact : BandRowOf(on, bandWalls, bandOre);
    }
    // 6차 (사용자 결정 11-19 후보 (a), "나갈 길이 벽뿐이면 파고 나가야지"): trapped with no base plan's read — walls someone else made (a placed
    // wall, a fence) all round: the closed way none, held by those walls only (a band ask too — a cage mixed with a base band — is not this
    // reading: 결정 필요, the usual rule), and 8차 (HEAD 결정 11-19: 갇힘은 몸 기준) the body itself has no way out (bodyOut false: BodyOut). bodyOut
    // null (not known: the look failed) — not trapped, the usual rule. Read lazily: the body's way out only when the rest holds
    public static bool FenceTrapped(int closedTiles, bool othersAsked, bool bandAsked, Func<bool?> bodyOut)
        => closedTiles < 0 && othersAsked && !bandAsked && bodyOut != null && bodyOut() == false;
    // 8차 (review-6 중 1; HEAD 결정 '몸 기준', 사용자 "나갈 길이 벽뿐이면"): the body's way out without breaking a placed wall — from the cell the body
    // stands on (the look's At) over the cells walked (state 1) and the blocked cells it may pass (state 0 and pass: PassOut — a door the walks
    // pass, a cell walkable now, a natural wall the tool breaks; not a fill cell — a placed wall, a band cell — nor a wall it cannot break). Reaching
    // a cell never seen or out of the look's window (state -1): a way out (true: new ground on foot, or ground past a dug natural wall, or not known —
    // not trapped). Bounded by placed / unbreakable walls: false. No look: null. (Not only the walked cells' boundary: a natural wall inside the cage
    // leads nowhere but into the cage)
    // 9차 (review-7 하3): no allocation per call — the marks and the queue are arrays over the look's window (129×129 in the game), kept per thread
    [ThreadStatic] static int[] _boMark, _boQueue;
    [ThreadStatic] static int _boStamp;
    // 10차 (review-8 하 1): not re-entered — a pass that asks BodyOut again on this thread (none does now) gets null (not known: not trapped), the
    // outer call's marks and queue kept
    [ThreadStatic] static bool _boBusy;
    public static bool? BodyOut(AIExploreJudge.Look lk, Func<(int x, int y), bool> pass)
    {
        if (lk == null || _boBusy) return null;
        _boBusy = true;
        try { return BodyOutRun(lk, pass); }
        finally { _boBusy = false; }
    }
    static bool? BodyOutRun(AIExploreJudge.Look lk, Func<(int x, int y), bool> pass)
    {
        int w = lk.W, n = w * w;
        if (_boMark == null || _boMark.Length < n) { _boMark = new int[n]; _boQueue = new int[n]; _boStamp = 0; }
        if (_boStamp > int.MaxValue - 4) { Array.Clear(_boMark, 0, _boMark.Length); _boStamp = 0; }
        _boStamp += 2; int seen = _boStamp, shut = _boStamp + 1;
        int sx = lk.At.X - lk.Ox, sy = lk.At.Y - lk.Oy;
        if (sx < 0 || sy < 0 || sx >= w || sy >= w) return true;
        int head = 0, tail = 0, s0 = sy * w + sx; _boMark[s0] = seen; _boQueue[tail++] = s0;
        while (head < tail)
        {
            int i = _boQueue[head++], x = i % w, y = i / w;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (nx < 0 || ny < 0 || nx >= w || ny >= w) return true;   // out of the window: not known
                int ni = ny * w + nx;
                if (_boMark[ni] == seen || _boMark[ni] == shut) continue;
                int gx = lk.Ox + nx, gy = lk.Oy + ny;
                int s = lk.State(new AITravelRules.Cell(gx, gy));
                if (s < 0) return true;
                if (s == 0 && (pass == null || !pass((gx, gy)))) { _boMark[ni] = shut; continue; }
                _boMark[ni] = seen; _boQueue[tail++] = ni;
            }
        }
        return false;
    }
    // 9차 (review-7 중 1·하 1): a blocked cell (on the observed map) the body may pass on its way out — a door the walks pass (AIEdge.PassDoorTile:
    // its own, a team's, a host's seen; 사용자 결정 11-15/16), else not a wall: walkable now (HEAD 결정: a stale map cell, a critter, a placed object
    // — the careful side, no blockless dig) or a big root (cut); a wall: one the tool breaks (hits > 0) that is no fill cell of the walk
    public static bool PassOut(bool door, bool wall, bool walkable, bool root, int hits, bool fillCell)
        => door || (!wall ? walkable || root : hits > 0 && !fillCell);
    public const string FenceWhy = "놓인 벽에 갇힘(닫은 길도, 놓인 벽을 깨지 않고 나갈 길도 없음) — 파고 나간 뒤 메움";
    // 7차 E2 (사용자 결정 11-19, "내 벽 네 벽 개념이 없는데"): a placed wall of the walks — someone else's (a recipe's wall item, not remembered)
    // and, digfill on, one this character remembers placing (AIEdge.RememberedWall) off every base wall band (a band cell stays the band's: closed,
    // counted and said 기지 벽 as before). Closed first, dug and filled by the same rule. Off: its own walls are not (as before)
    public static bool PlacedWall(bool on, bool mine, bool onBand, bool craftable) => mine ? on && !onBand : craftable;
    // 7차 E1 (사용자 결정 11-19, "블록 있을때만 캐게 해"): a band ore cell is mined only with a wall block to fill it (wallBlocks: the wall blocks in
    // the bag, AIEdge.WallBlocks summed) and bag room for the cell's own block (what the mine picks up) — the one condition of the move side's dig
    // rows (commit6-dig-bandore.patch) and the gather side's 'cell' (AIGatherDigFill)
    public static bool BandOreOk(int wallBlocks, bool cellRoom) => wallBlocks > 0 && cellRoom;
    // the log line's body (the caller writes "SKILL 파들어가기: " before it): state opened / filled / left-open
    public static string Line(string state, int x, int y, string block, string why)
        => $"base wall ({x},{y}) {state}{(string.IsNullOrEmpty(block) ? "" : " block=" + block)}{(string.IsNullOrEmpty(why) ? "" : " — " + why)}";
}

// 검수 1 중5: one dig walk's fill state and choices (TunnelSkill holds one and only wires the game reads to it): the plan step (closed first,
// the open way only by PlanOpen, fill mode only by Switch), the cells mined (OnMined), the due cells and the next fill (Due / FillOrder /
// PickBlock), and the cells owed at its end (every cell still open: noted to fill, noted to owe, the fill running)
public sealed class DigFillWalk
{
    public bool FillOn, FillMode, OpenIsEnough;
    // 검수 3 하2: Opened — the closers are open now (fill mode by the verdict, or trapped); a trapped walk that got out (Escape) is closed again
    // and plans by the usual rule (the closed way first, the open one only more than N longer), its fill mode kept for the cells dug inside
    public bool Opened, Escaped;
    // 검수 4 중1: OpenedNow — this Plan call opened the closers (read after the plan: an Escape inside the closed planning is already in); the
    // caller opens its closers on it. BandAsked: the band's asks among Asked (검수 4 하1: the failure's word)
    public bool OpenedNow; public int BandAsked;
    // 6차: Fenced — this walk was read trapped by walls someone else made (DigFillRules.FenceTrapped) and digs out as a trapped walk (blocks or not);
    // the caller's closer is then TrappedCloser (someone else's walls open until out). Out: every plan while fenced first asks the closed planning
    // with them closed again (Escaped for that ask) — a way, or (8차·9차) the body's way out (DigFillRules.BodyOut: true, or not known), and the walk
    // is out (Escape: the usual rule from then on, 하2).
    // WalkOnly: a walk that breaks no wall (the base plan side's TunnelSkill.WalkOnly, joined later) — never read trapped into digging
    public bool Fenced, WalkOnly;
    public string Why = "";
    public readonly List<DigFillCell> Dug = new List<DigFillCell>();        // to fill once past
    public readonly List<DigFillCell> OweAtEnd = new List<DigFillCell>();   // owed at the end, not filled in the walk
    public int DugN, FilledN, OwedN;
    public int Asked;   // 검수 2 중5 (K): the asks of walls someone else made that the closed planning held (with the band's, the open way's trigger)
    public bool Filling; public DigFillCell FillCell;
    string _lastLog;

    // closed: the plan with the fill cells closed (as before); asked: how many fill cells the closed planning asked so far; lowerBound: the
    // straight distance; open: the plan with them open; tiles / breaksFill / room(plan): the plan's tiles, whether it breaks a fill cell,
    // bag room for its first fill cell's block; have: a wall block in the bag. Returns the plan to walk; FillMode turns on here only
    // 6차 (모양 바뀜) · 8차 (이름 바뀜): bodyOut — the body's way out for the fence reading (DigFillRules.BodyOut; null: not given — no fence reading)
    public T Plan<T>(Func<T> closed, Func<int> asked, int lowerBound, Func<T> open, Func<T, int> tiles, Func<T, bool> breaksFill, Func<bool> have, Func<T, bool> room, Action<string> log, Func<bool?> bodyOut = null) where T : class
    {
        OpenedNow = false;
        if (Fenced && !Escaped)
        {
            // 6차: still fenced? the closed planning with someone else's walls closed again (the caller's closer is TrappedCloser: it reads Escaped)
            int a = Asked, b = BandAsked;
            // 9차 (review-7 하2, HEAD 결정): the body's way out not known (a failed read: null) is out too — '모르면 갇힘 아님', as the reading in
            Escaped = true; bool free = closed() != null || bodyOut?.Invoke() != false; Escaped = false; Asked = a; BandAsked = b;
            if (free && Escape()) log?.Invoke("dig-fill: out of the walls it was trapped in (a closed way, or the body's way out without breaking a placed wall) — someone else's walls closed again, the usual rule from now");
        }
        int h0 = asked(), a0 = Asked;
        var c = closed();
        int ct = c != null ? tiles(c) : -1;
        if (!DigFillRules.PlanOpen(DigFillRules.On, FillOn, Opened, OpenIsEnough, asked() > h0, ct, lowerBound)) return c;
        int dAll = asked() - h0, dOthers = Asked - a0;
        var o = open();
        bool brk = o != null && breaksFill(o);
        bool fence = brk && DigFillRules.FenceTrapped(ct, dOthers > 0, dAll > dOthers, bodyOut);   // 6차: no base plan's read, walls someone else made all round
        var v = fence ? DigFillRules.Decide(ct, o != null ? tiles(o) : -1, brk && have(), brk && room(o), true, walkOnly: WalkOnly) : DigFillRules.Switch(ct, o != null ? tiles(o) : -1, brk, brk && have(), brk && room(o));
        if (fence && v.Dig) v.Why = DigFillRules.FenceWhy;
        Why = v.Why;
        string line = $"dig-fill {(v.Dig ? "on" : "off")}: {v.Why}";
        if (line != _lastLog) { _lastLog = line; log?.Invoke(line); }   // 하1: said when it changes, not at every step
        if (!v.Dig) return c;
        FillMode = true; Opened = true; OpenedNow = true;
        if (fence) { Fenced = true; Escaped = false; }   // 10차 (review-8 중 1): read trapped again after an out (a null read, then false) — trapped as the first time: the caller's TrappedCloser again (someone else's walls open until out), the out read again
        return o;
    }
    // a mined cell: noted to fill or to owe (DigFillRules.OnMined); the kind returned
    public DigFillRules.Mined Mined(int x, int y, int obj, int depth, bool fillCell, bool targetCell, bool placed = false)
    {
        var k = DigFillRules.OnMined(DigFillRules.On, FillOn, fillCell, FillMode, OpenIsEnough, targetCell);
        if (k == DigFillRules.Mined.None) return k;
        var c = new DigFillCell { X = x, Y = y, Obj = obj, Depth = depth, Order = ++DugN, Placed = placed };
        (k == DigFillRules.Mined.Fill ? Dug : OweAtEnd).Add(c);
        return k;
    }
    public List<DigFillCell> Due(float bx, float by, IList<(int x, int y)> path, bool walkOver)
    {
        var due = new List<DigFillCell>();
        if (!FillMode || Dug.Count == 0) return due;
        var left = walkOver ? null : DigFillRules.WayLeft(path, bx, by);
        foreach (var c in Dug) if (DigFillRules.Due(c.X, c.Y, bx, by, left, walkOver)) due.Add(c);
        return due;
    }
    // the next fill: the due cells in FillOrder; those with no block left go to owe (out of Dug). True with the cell and its block (out of
    // Dug, Filling on)
    public bool NextFill(float bx, float by, IList<(int x, int y)> path, bool walkOver, IList<(int id, int n)> bag, List<DigFillCell> owe, out DigFillCell cell, out int block)
    {
        cell = default; block = -1;
        var due = Due(bx, by, path, walkOver);
        if (due.Count == 0) return false;
        var fill = DigFillRules.FillOrder(due, DigFillRules.Blocks(bag), bx, by, out var leftOpen);
        foreach (var c in leftOpen) { Take(c); owe?.Add(c); }
        foreach (var c in fill)
        {
            Take(c);
            int b = DigFillRules.PickBlock(c.Obj, bag);
            if (b < 0) { owe?.Add(c); continue; }
            cell = c; block = b; Filling = true; FillCell = c;
            return true;
        }
        return false;
    }
    void Take(DigFillCell c) => Dug.RemoveAll(d => d.X == c.X && d.Y == c.Y);
    public void FillEnded(bool done) { if (Filling && done) FilledN++; Filling = false; }
    // every cell still open at the walk's end (the fill running, noted to fill, noted to owe); cleared
    public List<DigFillCell> EndOwes()
    {
        var l = new List<DigFillCell>();
        if (Filling) { l.Add(FillCell); Filling = false; }
        l.AddRange(Dug); l.AddRange(OweAtEnd); Dug.Clear(); OweAtEnd.Clear();
        return l;
    }
    public bool AnyOpen => Filling || Dug.Count > 0 || OweAtEnd.Count > 0;
    // 검수 2 중5 (K) · 커밋 5: the closed planning's closer — a wall someone else made is closed and its ask counted (Asked), else the rest
    public Func<TP, TO, bool> CountOthers<TP, TO>(Func<TP, TO, bool> others, Func<TP, TO, bool> rest)
        => (p, o) => { if (others != null && others(p, o)) { Asked++; return true; } return rest != null && rest(p, o); };
    // 검수 2 상1 (b): a walk that starts trapped plans with the walls someone else made open too — only the hook's band closer (open until out of
    // the base) and a step script's own closed walls stay
    // 검수 3 하2: and once out (Escape: the hook's out-of-every-base read, BasePlanMap.TrappedWalkCloser) the walls someone else made are closed
    // again; the asks of the band (closed again by its closer) and of them counted from then on (the usual open-way trigger)
    public Func<TP, TO, bool> TrappedCloser<TP, TO>(Func<TP, TO, bool> band, Func<TP, TO, bool> pre, Func<TP, TO, bool> others = null)
        => band == null && pre == null && others == null ? null : (Func<TP, TO, bool>)((p, o) =>
        {
            if (band != null && band(p, o)) { Asked++; BandAsked++; return true; }
            if (Escaped && others != null && others(p, o)) { Asked++; return true; }
            return pre != null && pre(p, o);
        });
    // 검수 3 하2: a trapped walk stands out of every base it started in — its closers closed again (TrappedCloser) and the usual rule from now
    public bool Escape()
    {
        if (Escaped || !FillMode || !Opened) return false;
        Escaped = true; Opened = false; Why = "";   // 검수 4 하1: the trapped verdict is over
        return true;
    }
    // 검수 2 중5 (M): a walk segment past a dug cell stops for its fill — read at most every 0.25 s while walking
    float _checkAt = -1f;
    public bool Interrupt(bool walking, float now, float bx, float by, Func<IList<(int x, int y)>> path)
    {
        if (!walking || !FillMode || Dug.Count == 0 || now < _checkAt) return false;
        _checkAt = now + 0.25f;
        return Due(bx, by, path?.Invoke(), false).Count > 0;
    }
    // a walk that starts trapped (the hook left the fill cells open until out of the base): fill mode from the start — the cells dug on the
    // way out are filled once past, whichever walk (a move walk, or a gather walk once DigFillRules.GatherWalksOn turns FillOn on). Not a
    // walk that ends when the way opens (its cells owed: Mined). True when it turned fill mode on
    public bool StartTrapped(bool trapped)
    {
        if (!DigFillRules.On || !FillOn || !trapped || OpenIsEnough || FillMode) return false;
        FillMode = true; Opened = true; Why = DigFillRules.Decide(-1, 0, true, true, true).Why;
        return true;
    }
}

// the cells left open per character (by its id). Kept for the game session (not saved): a cell found a wall again is dropped
public sealed class DigFillDebt
{
    public sealed class Item { public int X, Y, Obj, Depth, Tries; public float Since = float.NaN; public string Source = "", Why = ""; public bool Told, Placed; }   // Tries / Since: 검수 1 중3 (Since: first offered, NaN until then)
    static readonly Dictionary<string, DigFillDebt> _of = new Dictionary<string, DigFillDebt>(StringComparer.Ordinal);
    public static DigFillDebt Of(string who) { who = who ?? ""; if (!_of.TryGetValue(who, out var d)) _of[who] = d = new DigFillDebt(); return d; }
    public static void ClearAll() => _of.Clear();   // tests

    public readonly List<Item> Items = new List<Item>();
    public int Count => Items.Count;
    // one item per cell: a cell owed again keeps the earlier note (Told) and takes the new block / reason
    public void Add(int x, int y, int obj, int depth, string source, string why, bool placed = false)
    {
        foreach (var it in Items) if (it.X == x && it.Y == y) { it.Obj = obj; it.Depth = depth; it.Source = source ?? ""; it.Why = why ?? ""; it.Placed = placed; return; }
        Items.Add(new Item { X = x, Y = y, Obj = obj, Depth = depth, Source = source ?? "", Why = why ?? "", Placed = placed });
    }
    // 밖에서 넣기: a band cell dug elsewhere (not a TunnelSkill walk — the gather groups' band ore, AIGathering) owed by this character.
    // The cell and the block it held; depth by the caller's plans (DigFillRules.Depth) or 2
    // 검수 1 (채집 대화 요청, 모양 바뀜): why — the sentence the debt row says of the cell (e.g. "광석 캔 칸"; empty: "밖에서 넘긴 칸"). Every debt
    // row carries RowTag (AICandidate.rowTag) whoever owed it
    public static void AddFromOutside(string who, int x, int y, int obj, string source, string why = null, int depth = 2)
        => Of(who).Add(x, y, obj, depth, string.IsNullOrEmpty(source) ? "outside" : source, string.IsNullOrEmpty(why) ? "밖에서 넘긴 칸" : why);
    // the mark on every debt row (AICandidate.targetLabel): the gather rules tell the owed fill rows by it
    public const string RowTag = "basefill";
    public bool Remove(int x, int y) => Items.RemoveAll(i => i.X == x && i.Y == y) > 0;
    public bool Has(int x, int y) { foreach (var i in Items) if (i.X == x && i.Y == y) return true; return false; }
    // the cells found a wall again (filled by a row, by someone else, by the base keeping) are dropped; the count dropped
    public int Settle(Func<(int x, int y), bool> isWall) => isWall == null ? 0 : Items.RemoveAll(i => isWall((i.X, i.Y)));

    // the rows of a build: each owed cell with the block it is filled with (DigFillRules.PickBlock; the bag's counts spent in the inner-
    // first order) — or, no block left, in noBlock (the caller tells upward once per cell: Item.Told)
    // 검수 1 중3: an item first offered more than DebtSeconds ago is given up first (in expired: the caller tells upward once)
    public List<(Item it, int block)> Rows(IList<(int id, int n)> bag, float now, out List<Item> noBlock, out List<Item> expired)
    {
        var rows = new List<(Item, int)>(); noBlock = new List<Item>(); expired = new List<Item>();
        foreach (var it in Items) { if (float.IsNaN(it.Since)) it.Since = now; else if (now - it.Since > DigFillRules.DebtSeconds) expired.Add(it); }
        foreach (var it in expired) Items.Remove(it);
        var left = new List<(int id, int n)>(); if (bag != null) left.AddRange(bag);
        var order = new List<Item>(Items); order.Sort((a, b) => a.Depth.CompareTo(b.Depth));
        foreach (var it in order)
        {
            int b = DigFillRules.PickBlock(it.Obj, left);
            if (b < 0) { noBlock.Add(it); continue; }
            for (int i = 0; i < left.Count; i++) if (left[i].id == b) { left[i] = (b, left[i].n - 1); break; }
            rows.Add((it, b));
        }
        return rows;
    }
    // 검수 1 중3: a debt row's place ended failed — the tile cannot take it (another object on it, water, no stand: tileFault) or the
    // DebtTries-th failure: the item is dropped (true; the caller tells upward once). Not an owed cell: false
    public bool Failed(int x, int y, bool tileFault)
    {
        foreach (var it in Items)
        {
            if (it.X != x || it.Y != y) continue;
            it.Tries++;
            if (tileFault || it.Tries >= DigFillRules.DebtTries) { Items.Remove(it); return true; }
            return false;
        }
        return false;
    }
    public static string DropEvent(int x, int y, string why, bool placed = false)
        => $"{DigFillRules.WallWord(placed)} ({x},{y})를 메우지 못하고 빚에서 지움 — {why}";
    public static string RowDesc(int x, int y, string blockName, string why, bool placed = false)
        => $"{DigFillRules.WallWord(placed)} ({x},{y}) 메우기 — 파고 지나간 뒤 열어 둔 칸{(string.IsNullOrEmpty(why) ? "" : "(" + why + ")")}을 {blockName}(으)로 다시 막음";
    public static string NoBlockEvent(int x, int y, string why, bool placed = false)
        => $"{DigFillRules.WallWord(placed)} ({x},{y})를 파고 지나간 뒤 메우지 못함{(string.IsNullOrEmpty(why) ? "" : "(" + why + ")")} — 메울 벽 블록이 가방에 없음";
}
