// AIBasePlanMove — 기지 설계 ②단계 N3 (설계 2026-11-16-기지설계-2단계 design.md 2.4 사실 줄 · 3.1 · 3.2 주인 차례, 2.8 N3 · N6 · N7):
// the objects of a base the base_plan judge may move, numbered for the facts (Objects), and who they belong to (Owner). Unity-free:
// core-tests BASEPLANMOVE. N6 adds the move flow (the state machine, the recheck, the search) to this file.
//   Owner    3.2 (꼭1 · 고침 2 확인1): origin first — the ledger's row or the design slot there says 'unknown' (a person's, moved with a yes)
//            → a person's, whatever else says; then the ledger's member (origin ai) → AI; then the slot's placed_by → AI; else unknown.
//            Evidence naming another item than the one standing there now is not used. The shared board's PlacedBy alone is no AI
//            evidence (it only goes into the facts' words). Other members' memories are not read (확인7).
//   Objects  the stations, chests and pots inside the window and the range, each with its owner, what does not fit the design (the
//            design before: path / farm zone, its zone missing, the base point's four, a door's ring, its chest far) and what keeps it
//            from moving (items inside or not known for a chest, moved within 24 h, a host's object asked once, no stand) — those not
//            fitting first, ten at most, numbered 1… (the answer's moves[].n)
using System;
using System.Collections.Generic;

// what the game read of an object (N5 fills it; core-tests make it): a chest's items, the time it was moved
public sealed class PlanObjectFact
{
    public bool InnerKnown;   // the inside was read (a chest: the board within 60 s, N6 · 3.4)
    public int Inner;         // the items inside (InnerKnown)
}

public sealed class PlanMoveObject
{
    public int N;                     // 1… (the facts' number; 0: past the ten)
    public AreaObject Obj;
    public int X, Y, W, H;            // the box (X, Y = the anchor and the entity's tile, 1×1 all measured)
    public string Owner = BasePlanMove.OwnerUnknown, Origin = BasePlanMove.OwnerUnknown, By = "", OwnerText = "";
    public readonly List<string> Misfit = new List<string>();   // what does not fit the design (the reasons to move it)
    public string Blocked = "";       // why it may not be moved ("" movable)
    public bool Recent;               // 3판 4.5 V3 (B): moved within 24 h — still movable, the move warned
    public bool Movable => Blocked == "";
}

public static partial class AIBasePlanMove
{
    public const long RecentSeconds = 24 * 3600;   // 확인1: one move an object a day
    public const int MaxObjects = 10;              // 2.4: the facts' object lines (as ①)
    public const int MaxMoves = 3;                 // 2.4: moves per answer

    /// <summary>3.2: the owner of item at (x, y) — (owner, origin, by, words). Evidence of another item than item is not used.</summary>
    public static (string owner, string origin, string by, string text) Owner(string item, int x, int y, AIPlacedObjects ledger, IList<BasePlanSlot> slots, string boardBy)
    {
        var row = ledger?.At(x, y);
        if (row != null && row.Item != item) row = null;
        BasePlanSlot slot = null;
        if (slots != null) foreach (var s in slots) if (s.X == x && s.Y == y && (s.Item == item || s.Seen == item) && s.State == BasePlanSlot.Placed) { slot = s; break; }
        // 1. origin first
        if (row != null && row.Origin == AIPlacedObjects.Unknown || slot != null && slot.Origin == "user")
            return (BasePlanMove.OwnerUnknown, BasePlanMove.OwnerUnknown, row?.By ?? "", "사람(승낙 옮김)");
        // 2. the ledger's member
        if (row != null && row.By != "") return (BasePlanMove.OwnerAi, BasePlanMove.OwnerAi, row.By, $"AI({row.By})");
        // 3. the design slot's placed_by
        if (slot != null && slot.PlacedBy != "") return (BasePlanMove.OwnerAi, BasePlanMove.OwnerAi, slot.PlacedBy, $"AI({slot.PlacedBy})");
        // 4. not known (a person's, there before, or an AI's forgotten): asked as a person's
        return (BasePlanMove.OwnerUnknown, BasePlanMove.OwnerUnknown, "", string.IsNullOrEmpty(boardBy) ? "사람 또는 모름(묻고 옮길 수 있음)" : $"사람 또는 모름(묻고 옮길 수 있음) — 게시판엔 {boardBy}가 놓음, 장부 없음");
    }

    /// <summary>The numbered objects of the facts (the move switch on): the ones not fitting the design first, then the rest, ten at most.</summary>
    public static List<PlanMoveObject> Objects(BasePlanGrid g)
    {
        var a = g.A; var input = g.In; var prev = input.Previous;
        var all = new List<PlanMoveObject>();
        foreach (var o in a.objects)
        {
            if (o.kind != "station" && o.kind != "chest" && o.kind != "pot" || o.tiles.Count == 0) continue;
            var b = AIBasePlanMap.Box(o.tiles);
            if (!g.InPlan(b.x0, b.y0) || !g.InRange(b.x0, b.y0)) continue;
            string board = null;
            foreach (var t in o.tiles) if (input.PlacedBy.TryGetValue(t, out var p)) { board = p; break; }
            var m = new PlanMoveObject { Obj = o, X = b.x0, Y = b.y0, W = b.x1 - b.x0 + 1, H = b.y1 - b.y0 + 1 };
            var own = Owner(o.id, b.x0, b.y0, input.Ledger, prev?.Slots, board);
            m.Owner = own.owner; m.Origin = own.origin; m.By = own.by; m.OwnerText = own.text;
            Misfits(g, m);
            m.Blocked = BlockedWhy(g, m);
            all.Add(m);
        }
        var l = all.FindAll(m => m.Misfit.Count > 0);
        l.AddRange(all.FindAll(m => m.Misfit.Count == 0));
        if (l.Count > MaxObjects) l.RemoveRange(MaxObjects, l.Count - MaxObjects);
        for (int i = 0; i < l.Count; i++) l[i].N = i + 1;
        return l;
    }

    // what does not fit: on a path / farm zone of the design before, outside every zone of its kind, the base point's four, a door's ring
    static void Misfits(BasePlanGrid g, PlanMoveObject m)
    {
        var a = g.A; var prev = g.In.Previous;
        bool chest = m.Obj.kind == "chest";
        if (prev != null && prev.Zones.Count > 0)
        {
            var on = prev.Zones.Find(z => (z.Kind == "path" || z.Kind == "farm") && Covers(z, m));
            if (on != null) m.Misfit.Add($"{on.Kind} 구역 위");
            else if (!prev.Zones.Exists(z => (chest ? z.Kind == "store" || z.Kind == "craft" : z.Kind == "craft") && Covers(z, m))) m.Misfit.Add("제 구역 밖");
        }
        bool baseFour = false, door = false;
        for (int x = m.X; x < m.X + m.W; x++)
            for (int y = m.Y; y < m.Y + m.H; y++)
            {
                if (Math.Abs(x - a.baseX) + Math.Abs(y - a.baseY) <= 1) baseFour = true;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (g.Doors.Contains((x + dx, y + dy))) door = true;
            }
        if (baseFour) m.Misfit.Add("기지 지점 4방");
        if (door) m.Misfit.Add("문 둘레");
    }
    static bool Covers(BasePlanZone z, PlanMoveObject m)
    {
        for (int x = m.X; x < m.X + m.W; x++) for (int y = m.Y; y < m.Y + m.H; y++) if (z.Contains(x, y)) return true;
        return false;
    }

    // why it may not be moved: a chest with items or not read (Q2: only empty chests), moved within 24 h, a host's object asked once
    // (고침 4), no stand tile beside it on the map (N7: a swing needs one)
    static string BlockedWhy(BasePlanGrid g, PlanMoveObject m)
    {
        var input = g.In; var prev = input.Previous;
        if (m.Obj.kind == "chest")
        {
            if (!input.ObjFacts.TryGetValue((m.X, m.Y), out var f) || !f.InnerKnown) return "안을 모름(옮길 수 없음)";
            if (f.Inner > 0) return "물건 있음(옮길 수 없음)";
        }
        long moved = 0;
        var row = input.Ledger?.At(m.X, m.Y);
        if (row != null && row.Item == m.Obj.id) moved = row.Moved;
        if (prev != null) foreach (var s in prev.Slots) if (s.X == m.X && s.Y == m.Y && (s.Item == m.Obj.id || s.Seen == m.Obj.id) && s.Moved > moved) moved = s.Moved;
        m.Recent = moved > 0 && input.Now - moved < RecentSeconds;   // 3판 V3 (B): no longer a block
        // review-C 꼭1 (HEAD): blocked only when asked and neither a yes (ok: that target asked again if another) nor released (free)
        if (m.Owner == BasePlanMove.OwnerUnknown && prev != null && prev.AskedObjects.Exists(o => o.X == m.X && o.Y == m.Y && o.Item == m.Obj.id && (o.Answer == AskedObject.No || o.Answer == AskedObject.None)))
            return "한 번 물었음(호스트) — 옮길 수 없음";
        bool stand = false;
        for (int x = m.X; x < m.X + m.W && !stand; x++) { stand |= Walk(g, x, m.Y - 1) || Walk(g, x, m.Y + m.H); }
        for (int y = m.Y; y < m.Y + m.H && !stand; y++) { stand |= Walk(g, m.X - 1, y) || Walk(g, m.X + m.W, y); }
        return stand ? "" : "칠 자리 없음(옮길 수 없음)";
    }
    static bool Walk(BasePlanGrid g, int x, int y) => g.InPlan(x, y) && ".,dpg=rNT".IndexOf(g.At(x, y)) >= 0;

    static readonly string[] Circled = { "①", "②", "③", "④", "⑤", "⑥", "⑦", "⑧", "⑨", "⑩" };
    /// <summary>2.4: one object's fact line — number, item, tile, size, owner, what does not fit, what keeps it.</summary>
    public static string Line(PlanMoveObject m)
    {
        var parts = new List<string> { m.OwnerText };
        parts.AddRange(m.Misfit);
        if (m.Recent) parts.Add("최근 옮김(24시간 안)");
        if (!m.Movable) parts.Add(m.Blocked);
        return $"{(m.N >= 1 && m.N <= Circled.Length ? Circled[m.N - 1] : m.N + ".")}{m.Obj.id} ({m.X},{m.Y}) {m.W}×{m.H} — {string.Join(" · ", parts)}";
    }
}

public static partial class AIBasePlanRules
{
    // ②단계 N3 (2.5 · 2.8 N3~N7): the answer's moves read before the fill — each item {n, to, why}; kept: a number of the facts' objects
    // (N3: three at most, no number twice, movable — not a chest with items or not read (N6), not moved within 24 h, not a host's object
    // asked once, a stand beside it), its target zone (to: a zone of its kind, else the first of that kind). Each dropped alone with a
    // warning; the design is taken whatever is dropped. The kept ones go to the fill (its target slot) and are finished by MovesAfter.
    static void MovesBefore(BasePlanGrid g, Dictionary<string, object> d, BasePlanVerdict v, Filler fill)
    {
        if (!g.In.Move || !d.TryGetValue("moves", out var mv) || mv == null) return;
        if (!(mv is List<object> ml)) { v.Warnings.Add("moves 버림: 목록이 아님"); return; }
        var objs = AIBasePlanMove.Objects(g);
        var seen = new HashSet<int>();
        int k = 0;
        foreach (var o in ml)
        {
            if (!(o is Dictionary<string, object> md) || !md.TryGetValue("n", out var nv) || !AIBasePlanSet.Num(nv, out int n)) { v.Warnings.Add("moves 한 칸 버림: {n, to, why} 꼴이 아님"); continue; }
            var obj = objs.Find(x => x.N == n);
            if (obj == null) { v.Warnings.Add($"moves {n} 버림: 사실 줄 물건 번호가 아님"); continue; }
            if (!seen.Add(n)) { v.Warnings.Add($"moves {n} 버림: 같은 번호가 둘"); continue; }
            if (!obj.Movable) { v.Warnings.Add($"moves {n} 버림: {obj.Blocked}"); continue; }
            string kind = KindOf(obj.Obj.id), to = ExpJson.GetS(md, "to");
            var zone = v.Zones.Find(z => z.Id == to && z.Kind == kind) ?? v.Zones.Find(z => z.Kind == kind);
            if (zone == null) { v.Warnings.Add($"moves {n} 버림: {kind} 구역이 없음"); continue; }
            if (k == AIBasePlanMove.MaxMoves) v.Warnings.Add($"moves: 한 답에 {AIBasePlanMove.MaxMoves}개 넘게 옮김");   // 3판 V1 3개 (B): kept, warned
            if (obj.Recent) v.Warnings.Add($"moves {n}: {obj.Obj.id}는 24시간 안에 옮긴 물건");                             // 3판 V3 (B): kept, warned
            var m = new BasePlanMove
            {
                Id = "m" + (++k).ToString(System.Globalization.CultureInfo.InvariantCulture), N = n, Item = obj.Obj.id, FromX = obj.X, FromY = obj.Y, EntX = obj.X, EntY = obj.Y, W = obj.W, H = obj.H,
                ToZone = zone.Id, Owner = obj.Owner, Origin = obj.Origin, State = BasePlanMove.Planned, Why = ExpJson.GetS(md, "why"), By = "llm",
            };
            fill.MoveWants.Add((m, zone.Id));
        }
    }

    // after the fill: N4 a target slot made (else dropped), N7 a stand beside the object reached on the filled map (else dropped, its target
    // slot taken out), N5 holds by the fill (the target placed only where 7 holds; the object's tile only frees once moved). A person's
    // (or unknown) object's target is kept for its move while it is asked (for_move, 2.7 좋은 7).
    static void MovesAfter(BasePlanGrid g, BasePlanVerdict v, Filler fill)
    {
        if (!g.In.Move) return;
        // N6 (P7): the movable objects not fitting the design that no kept move takes (counted after the moves below)
        var misfit = AIBasePlanMove.Objects(g).FindAll(o => o.Movable && o.Misfit.Count > 0);
        try { MovesKept(g, v, fill); }
        finally { v.MovesLeft = misfit.FindAll(o => !v.Moves.Exists(m => m.N == o.N)).Count; }
    }
    static void MovesKept(BasePlanGrid g, BasePlanVerdict v, Filler fill)
    {
        if (fill.MoveWants.Count == 0) return;
        var r = fill.Reach();
        foreach (var (m, _) in fill.MoveWants)
        {
            if (!fill.MoveSlots.TryGetValue(m, out var slot)) { v.Warnings.Add($"moves {m.N} 버림: {m.ToZone}에 {m.Item}의 kind가 맞는 줄 빈 칸이 없음"); continue; }
            bool stand = false;
            for (int x = m.FromX; x < m.FromX + m.W && !stand; x++) stand |= Reached(g, r, x, m.FromY - 1) || Reached(g, r, x, m.FromY + m.H);
            for (int y = m.FromY; y < m.FromY + m.H && !stand; y++) stand |= Reached(g, r, m.FromX - 1, y) || Reached(g, r, m.FromX + m.W, y);
            // 3판 V6: the target is a row tile — left as the row's free tile again (its generic item)
            if (!stand) { slot.Item = KindOf(m.Item) == "store" ? "chest" : "station"; v.Warnings.Add($"moves {m.N} 버림: 칠 자리 없음(곁 설 칸에 닿지 않음)"); continue; }
            m.To = slot.Id;
            slot.ForMove = m.Id;   // review-D 확인6: the target kept for its move, an AI's too (no other member places there meanwhile)
            v.Moves.Add(m);
        }
    }
    static bool Reached(BasePlanGrid g, bool[] r, int x, int y) => g.A.In(x, y) && r[g.Idx(x, y)];
}

public static partial class AIBasePlanMove
{
    public const long BoardFreshMs = 60_000;   // 2.8 N6: a chest's inside as the board says it within 60 s (AIShareBoard)

    /// <summary>②단계 N5 (N6 · 3.4): what the team board says of a chest's inside — known only when it was opened within 60 s (review-B 꼭1: OpenedMs);
    /// the items inside counted. null: no board row.</summary>
    public static PlanObjectFact ChestFact(BoardChest c, long nowMs)
    {
        if (c == null) return null;
        // review-B 꼭1: from the last opening only (SeenMs moves whenever the chest is in view; its items are the last opening's)
        var f = new PlanObjectFact { InnerKnown = c.Opened && c.OpenedMs > 0 && nowMs - c.OpenedMs <= BoardFreshMs };
        if (f.InnerKnown) foreach (var kv in c.Items) f.Inner += Math.Max(0, kv.Value);
        return f;
    }
}
