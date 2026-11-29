// AIGatherHead — the exploration heading (갈래 유지, 2026-11-12; user decision "그렇게 해": keep a picked way
// by code, and score the ways by code — no decision model, no LLM). Unity-free (core-tests GSD, GHW, MVD).
// 이동탐험 커밋 2 (2026-11-13): this is the move side's now — a part of MoveScriptState (Core/AIMoveScript.cs), one class
// above the gather script, which uses it through MoveScriptState.ExploreStep as before. The file keeps its name (core-tests
// GHW reads it by name); the rules, the words and the numbers are as they were.
//
// Ground: user play 3 (11-12 evening, evidence-user-play3/Player.log, @Grok t=537~541): a wood step with no wood in view;
// the corridor run asked for an exit in two small spaces side by side (128, 129) and the script answered each ask with the
// exit whose way to new ground was shortest right then — 15,-3 out of 128 into 129, then 14,-5 out of 129 back into 128,
// and so on every 0.5-1 s (5 turns), until the wander watch (실기 3) left both exits out and the script dug out. 실기 6판
// B2r: travel_turn picked in turn 6 times in 5 s. The exits' verdict reads "what a walk from this gate reaches" without
// the space it was asked from being forbidden, so every gate of a space "leads" to the same new ground at about the same
// cost, and the cheapest one flips as the body moves a few tiles.
//
// The heading: a walk-new pick sets a head — the cell of new ground its verdict found (FX, FY). While a head is held the
// next asks for an exit are answered with the exit on the shortest way to that cell (the gate's steps from the body +
// the steps from the gate to the head, the wiring's exact walk on the observed map; the straight line when it was not
// measured), not with the cheapest way to any new ground — a few tiles of difference elsewhere do not turn it. The head
// follows its new ground as cells are seen (a row's new ground within HeadMatchTiles of the head becomes the head).
// It is let go when:
//   - reached: the body within HeadArriveTiles of the head;
//   - not offered: no usable walk-new exit's new ground is within HeadMatchTiles of the head (seen to its end, or the
//     exit left out: the wander watch, a dead end, enemies);
//   - blocked: the exploration run failed (its new ground is given up for HeadDropSeconds); or no usable exit is on the way
//     to it (실기 10판 B3, OnWay: the exits left reach it only back through the space they are offered for — the one that
//     goes on is left out or not offered), given up the same;
//   - behind the way in (gatherentrance.on only: MoveFacts.WayInHead; 손규칙기본켬 2026-11-15): the way-in exit reaches it more
//     than HeadDetourTiles shorter than the exit picked for it (WayInBehind), given up the same;
//   - too long: HeadMaxSeconds since the body last really got on toward it — the way left shorter than before, or
//     HeadArriveTiles walked along its direction (given up for HeadDropSeconds; a given-up head leaves no "direction it
//     went", and an exit that only leads to a given-up ground is walked without setting it as the head again);
//   - something else took over: a goal target (visible or remembered), the danger retreat, a dig or a known exit, the
//     script was away (a fight, the switch).
// Without a head the walk-new exits are scored (lower is better): the way's steps + VisitTiles per time that exit was
// gone through, − DirTiles × how well its new ground lies in the direction the last head went (cos, ≥ 0), − ResTiles ×
// how well it lies toward the cell that pulls (cos, ≥ 0; the caller's ExploreAsk.Hint — the gather script: the nearest
// remembered goal target, not one behind an explosive wall or left out for a tool-short wall), + BackTiles when it is the latest exit picked before the last pick (A → B → A; never the exit being
// followed) within BackSeconds, + GiveUpTiles when its new ground is within HeadMatchTiles of a head given up.
// The knowledge graph's "where an item is found" is not scored: the mod's game facts (Core/AIGameFacts.cs) have no such
// table (monsters, conditions, step effects, names only) and the observed map keeps walkable / blocked / unseen per cell,
// no biome — noted in gatherdir-impl-1.md.
// Rows without a verdict cell (HasFrontier false: the earlier tests) are picked as
// before (the shortest way to new ground), and no head is set — the gather script decides as it did (core-tests SSD).
using System;
using System.Collections.Generic;

public abstract partial class MoveScriptState
{
    // the head (not public fields: the differential check SSD against the old script compares public fields only)
    bool _headOn; float _headX, _headY, _headAt, _headDx, _headDy, _lastDx, _lastDy; bool _hasLastDir; int _headTurns;
    float _refX, _refY, _bestLeft;   // 검수 1-3: where the body was when the clock last started, and the shortest way left so far
    string _headDropWhy = "", _dropNote = "";   // the last let-go (kept) and the one not yet said on a pick
    readonly List<(float until, float x, float y)> _givenUp = new List<(float, float, float)>();
    // 실기 11판 B3 1차 (972.8~977.2, 224 ↔ 235 18 picks in 4.4 s): the heads let go as 'not offered' within HeadAgainSeconds
    readonly List<(float t, float x, float y)> _offDrops = new List<(float, float, float)>();
    // 들어온 길 뒤 갈래 (MoveFacts.WayInHead): this look's way-in rows the switch marked (ExploreStep fills it before WalkNewPick;
    // empty: none, or off)
    readonly List<int> _wayIn = new List<int>();
    public bool HeadOn => _headOn;
    public float HeadX => _headX;
    public float HeadY => _headY;
    public float HeadAt => _headAt;
    public int HeadTurns => _headTurns;
    public string HeadDropWhy => _headDropWhy;
    // 커밋 2b (채집 손 규칙 설계 A4): the head's clock is put off by the seconds the caller spent on something that is not the
    // exploration (the gather script: mining an ore outside the goal on the way) — those seconds do not count toward
    // HeadMaxSeconds. Nothing without a head; nothing else of the head changes.
    protected void HoldHeadClock(float seconds) { if (_headOn && seconds > 0f) _headAt += seconds; }
    public bool GaveUpNear(float x, float y, float now, MoveScriptParams P)
    {
        foreach (var g in _givenUp) if (g.until > now && Tiles(g.x, g.y, x, y) <= P.HeadMatchTiles) return true;
        return false;
    }

    protected void DropHead(string why, float now, bool giveUp, MoveScriptParams P)
    {
        if (!_headOn) return;
        _headOn = false; _headDropWhy = why ?? ""; _dropNote = _headDropWhy; _headTurns = 0;
        // 검수 1-2: a head given up (blocked, not reached) leaves no "direction it went" — the next pick gets no bonus toward it
        if (giveUp) { _givenUp.RemoveAll(g => g.until <= now); _givenUp.Add((now + P.HeadDropSeconds, _headX, _headY)); _hasLastDir = false; }
        else { _lastDx = _headDx; _lastDy = _headDy; _hasLastDir = _headDx != 0f || _headDy != 0f; }
    }
    // 실기 11판 B3 1차 (seg-on-gs1-b3-try1.log 972.8~977.2): in 235 no exit led to (-3,-52) and the head was let go; in 224 the
    // score set the same ground again at once (a plain let-go gives nothing up), and so on 18 times. A head let go plainly
    // (not offered, or no exit on the way measured to where it was) is remembered HeadAgainSeconds; the same ground let go
    // so again within that time is given up. Normal scenes of 9·10·11판 never let one ground go so twice within 20 s (impl-2.md).
    void LetGoOrGiveUp(string what, float now, MoveScriptParams P)
    {
        _offDrops.RemoveAll(d => now - d.t > P.HeadAgainSeconds);
        float prev = -1f; foreach (var d in _offDrops) if (Tiles(d.x, d.y, _headX, _headY) <= P.HeadAgainTiles) prev = Math.Max(prev, now - d.t);   // 실기 12판: HeadAgainTiles, not HeadMatchTiles
        bool again = P.HeadAgainSeconds > 0f && prev >= 0f;
        string was = again ? $" — {prev:F1}초 전에도 같은 갈래를 이렇게 놓음, {P.HeadDropSeconds:F0}초 뺌" : "";
        if (P.HeadAgainSeconds > 0f) _offDrops.Add((now, _headX, _headY));
        DropHead(what + was, now, again, P);
    }
    void SetHead(MoveRow r, float now, MoveFacts f)
    {
        _headOn = true; _headX = r.FX; _headY = r.FY; _headAt = now; _headTurns = 0; _refX = f.X; _refY = f.Y; _bestLeft = float.MaxValue;
        float dx = r.FX - f.X, dy = r.FY - f.Y, d = (float)Math.Sqrt(dx * dx + dy * dy);
        if (d > 0.01f) { _headDx = dx / d; _headDy = dy / d; } else { _headDx = 0f; _headDy = 0f; }
    }

    // how many times the run went through an exit, from its own record ("… 2번 감, 마지막: …", AITravel.ExitFacts); 0 when
    // the record has no such count (an exit not taken yet)
    public static int VisitsOf(string desc)
    {
        if (string.IsNullOrEmpty(desc)) return 0;
        int at = desc.IndexOf("번 감", StringComparison.Ordinal);
        if (at <= 0) return 0;
        int b = at; while (b > 0 && char.IsDigit(desc[b - 1])) b--;
        return b < at && int.TryParse(desc.Substring(b, at - b), out int n) ? n : 0;
    }

    // cos of the angle between (ax, ay) and (bx, by); 0 for a zero vector
    static float Cos(float ax, float ay, float bx, float by)
    {
        float la = (float)Math.Sqrt(ax * ax + ay * ay), lb = (float)Math.Sqrt(bx * bx + by * by);
        return la < 0.01f || lb < 0.01f ? 0f : (ax * bx + ay * by) / (la * lb);
    }
    static float GateSteps(MoveRow r) => r.GateSteps >= 0 ? r.GateSteps : r.Dist;
    // the steps from the body to the head through this exit: the gate's steps + the gate's walk to the head (measured by
    // the wiring; the straight line from the gate when not)
    // 검수 1-1 (impl-1-review.md 고치면 좋음 1): the gate's way without the space it is offered for when measured (ToHeadOut) —
    // an exit that reaches the head back through that space within HeadDetourTiles no longer ranks before the one that goes on
    float ViaHead(MoveRow r) => GateSteps(r) + HeadSteps(r);
    float HeadSteps(MoveRow r) => r.ToHeadOut >= 0 ? r.ToHeadOut : r.ToHead >= 0 ? r.ToHead : Tiles(r.X, r.Y, _headX, _headY);
    // 실기 10판 B3: on the way to the held head — the gate reaches it without coming back through the space the exit is offered
    // for, at most HeadDetourTiles longer than the body's own way there. Not measured (no ToHeadOut, or the body's way not
    // known): on the way, as before.
    static bool OnWay(MoveRow r, MoveFacts f, MoveScriptParams P)
    {
        if (f.HeadWalk < 0 || r.ToHeadOut == -1) return true;
        return r.ToHeadOut >= 0 && GateSteps(r) + r.ToHeadOut <= f.HeadWalk + P.HeadDetourTiles;
    }

    // 들어온 길 뒤 갈래 (손규칙기본켬 2026-11-15, pingpong-gd1-h.md 3절 방향 2; only with MoveFacts.WayInHead — _wayIn is empty
    // otherwise): a way-in row the switch marked (never a walk-new candidate, ExploreStep; 검수 반영 중4: not AITravel's own mark)
    // reaches the held head without coming back through the space it is offered for (ToHeadOut measured) and its way there is
    // more than HeadDetourTiles shorter than through the exit the head-keep picked (bc = ViaHead(best)) — the head lies behind
    // the way in. With two such rows (하4) the shorter way is read. The way in is not walked (14판 h1); the caller gives the head
    // up instead of walking the long way ahead.
    bool WayInBehind<TRow>(IList<TRow> rows, int best, float bc, MoveFacts f, MoveScriptParams P, out string why) where TRow : MoveRow
    {
        why = "";
        int w = -1; float ve = float.MaxValue;
        foreach (int i in _wayIn) { if (i < 0 || i >= rows.Count || rows[i].ToHeadOut < 0) continue; float v = GateSteps(rows[i]) + rows[i].ToHeadOut; if (v < ve) { ve = v; w = i; } }
        if (w < 0 || bc - ve <= P.HeadDetourTiles) return false;
        var e = rows[w]; var b = rows[best];
        why = $"갈래 끝({_headX:F0},{_headY:F0})이 들어온 길 뒤 — 들어온 길(출구 {e.X:F0},{e.Y:F0}: {GateSteps(e):F0} + {e.ToHeadOut}칸)이 앞으로 가는 가장 짧은 출구({b.X:F0},{b.Y:F0}: {GateSteps(b):F0} + {HeadSteps(b):F0}칸)보다 {bc - ve:F0}칸 짧음(몸에서 바로 {WalkText(f.HeadWalk)}) — 먼 길로 앞으로 가지 않고 {P.HeadDropSeconds:F0}초 뺌";
        return true;
    }
    static string WalkText(int steps) => steps >= 0 ? steps + "칸" : "안 잼";
    static string OutText(int toHeadOut) => toHeadOut >= 0 ? toHeadOut + "칸" : toHeadOut == -2 ? "이 공간을 되돌아야만 닿음" : "안 잼";
    // the head-keep pick's numbers (with MoveFacts.WayInHead): the body's own way, the picked exit's way without its space, the way in's
    string HeadNumbers<TRow>(IList<TRow> rows, int best, MoveFacts f) where TRow : MoveRow
    {
        var b = rows[best];
        string s = $" [HeadWalk 몸에서 바로 {WalkText(f.HeadWalk)}, ToHeadOut 출구 너머 {OutText(b.ToHeadOut)}";
        foreach (int i in _wayIn) if (i >= 0 && i < rows.Count) { var e = rows[i]; s += $", 들어온 길(출구 {e.X:F0},{e.Y:F0}) {GateSteps(e):F0} + {OutText(e.ToHeadOut)}"; }
        return s + "]";
    }

    // The walk-new exit of this look (-1: none). cands: the usable walk-new exits (not the way in). hint: the cell that pulls
    // the score (null: none). Returns the row, its rule and why; with no verdict cells on the rows, the shortest way to new
    // ground as before.
    // 이동탐험 커밋 5 (설계 2-1의 5): dest — the destination of a goto / home / grave step (ExploreAsk.Dest; null for the gather
    // script and the exploration step: the score as before). With a destination the straight line from the exit's new ground
    // (its gate when it has none) to it is added, times MoveRunParams.DestTiles (the way + what is left on the straight line)
    int WalkNewPick<TRow>(IList<TRow> rows, List<int> cands, MoveFacts f, MoveScriptParams P, (float x, float y)? hint, (float x, float y)? dest, out string rule, out string why) where TRow : MoveRow
    {
        rule = "R6c-걸어서새곳"; why = "";
        if (cands.Count == 0) return -1;
        bool cells = false; foreach (int i in cands) if (rows[i].HasFrontier) { cells = true; break; }
        if (!P.HeadKeep || !cells)
        {
            int w = -1; foreach (int i in cands) if (w < 0 || rows[i].Path < rows[w].Path) w = i;   // the shortest way to new ground
            return w;
        }
        float now = f.Now;
        // ---- a head held: arrived, too old, still offered?
        if (_headOn && Tiles(f.X, f.Y, _headX, _headY) <= P.HeadArriveTiles) DropHead($"갈래 끝({_headX:F0},{_headY:F0})에 닿음", now, false, P);
        if (_headOn && now - _headAt > P.HeadMaxSeconds) DropHead($"갈래({_headX:F0},{_headY:F0})를 {now - _headAt:F0}초 따라가도 못 닿음 — {P.HeadDropSeconds:F0}초 뺌", now, true, P);
        if (_headOn)
        {
            int m = -1; float md = float.MaxValue;
            foreach (int i in cands) { var r = rows[i]; if (!r.HasFrontier) continue; float d = Tiles(r.FX, r.FY, _headX, _headY); if (d < md) { md = d; m = i; } }
            if (m < 0 || md > P.HeadMatchTiles)
            {
                // 실기 11판 B3 1차: let go, and given up when the same ground was let go so within HeadAgainSeconds (LetGoOrGiveUp)
                LetGoOrGiveUp($"갈래({_headX:F0},{_headY:F0})로 가는 출구가 더 없음", now, P);
            }
            else
            {
                // the head follows its new ground as cells are seen
                // 실기 11판 (impl-1-review 고치면 좋음 4; B2r #212 (-6,48)→(-11,51), B3 1차 #335 (-22,-51)→(-23,-55)): ToHeadOut and
                // HeadWalk were measured to where the head was — when it moved more than HeadArriveTiles this look, no exit on the
                // way is not given up for at once: the head is let go plainly and counted like a 'not offered' let-go, so the same
                // ground let go again within HeadAgainSeconds is given up (impl-2-review 고치면 좋음 1: two spaces whose exits tell
                // the same ground 3+ cells apart move the head every look — skipping OnWay each time brought the 10판 B3 to-and-fro
                // back; skipping it only every other look depends on which space comes first)
                bool moved = Tiles(rows[m].FX, rows[m].FY, _headX, _headY) > P.HeadArriveTiles;
                _headX = rows[m].FX; _headY = rows[m].FY;
                // 실기 10판 B3 (seg-on-gs1-b3-try2.log 1120.6~1128.7): only an exit on the way counts (OnWay). In space 500 the exit
                // that goes on (south) was not usable and the corridor back into 164 read '3 + 23' — its 23 walked back through
                // 500 itself — so it was taken, and in 164 the way into 500 was the shortest again: 18 crossings in 6 s. No exit
                // on the way: the head is blocked, given up like a failed run's (its ground is not set out for again at once).
                int best = -1; float bc = float.MaxValue;
                foreach (int i in cands) { if (!OnWay(rows[i], f, P)) continue; float c = ViaHead(rows[i]); if (c < bc) { bc = c; best = i; } }
                if (best < 0 && moved)
                    LetGoOrGiveUp($"갈래({_headX:F0},{_headY:F0})로 이어 가는 출구가 이번 판단에 안 보임 — 갈래 끝이 {md:F0}칸 옮겨 가 옛 자리로 잰 값", now, P);
                else if (best < 0)
                {
                    int back = -1; foreach (int i in cands) if (back < 0 || ViaHead(rows[i]) < ViaHead(rows[back])) back = i;
                    var b = rows[back];
                    DropHead($"갈래({_headX:F0},{_headY:F0})로 이어 가는 출구가 빠졌거나 없음 — 남은 출구는 이 공간을 되돌아 지나야 닿음(출구 {b.X:F0},{b.Y:F0}: {GateSteps(b):F0} + {(b.ToHeadOut >= 0 ? b.ToHeadOut + "칸" : "길 없음")}, 몸에서 바로 {f.HeadWalk}칸) — {P.HeadDropSeconds:F0}초 뺌", now, true, P);
                }
                // 들어온 길 뒤 갈래 (MoveFacts.WayInHead, gatherentrance.on; 채집실기16 판 C gd1 #123: in 202 the way in (-47,43) read
                // 5 + 33 to the head and was not a candidate, so the head-keep took the south exit 6 + 57 and the next space turned
                // back): the head lies behind the way in — given up like a blocked head (HeadDropSeconds), then the walk-new score
                else if (WayInBehind(rows, best, bc, f, P, out string wayWhy)) DropHead(wayWhy, now, true, P);
                else
                {
                    // 검수 1-3 (탐침 d: a head that only went to and fro between two cells of the unseen edge was never "too long"):
                    // the clock starts again only when the body really gets on toward the head — the way left is shorter by more
                    // than a tile than the best so far, or the body went HeadArriveTiles along the head's direction since the
                    // clock last started (following new ground that recedes as it is walked to)
                    float hx = _headX - _refX, hy = _headY - _refY, hl = (float)Math.Sqrt(hx * hx + hy * hy);
                    float along = hl > 0.01f ? ((f.X - _refX) * hx + (f.Y - _refY) * hy) / hl : 0f;
                    if (bc < _bestLeft - 1f || along >= P.HeadArriveTiles) { _headAt = now; _refX = f.X; _refY = f.Y; }
                    _bestLeft = Math.Min(_bestLeft, bc);
                    _headTurns++;
                    rule = "R6c-갈래유지";
                    why = $"정한 갈래 끝({_headX:F0},{_headY:F0}, {now - _headAt:F0}초 전 정함)으로 가는 길이 가장 짧은 출구(출구까지 {GateSteps(rows[best]):F0} + 갈래 끝까지 {(rows[best].ToHeadOut >= 0 || rows[best].ToHead >= 0 ? HeadSteps(rows[best]).ToString("F0") : $"직선 {Tiles(rows[best].X, rows[best].Y, _headX, _headY):F0}")}칸) — 다른 출구가 조금 가까워 보여도 바꾸지 않음{(f.WayInHead ? HeadNumbers(rows, best, f) : "")}";
                    return best;
                }
            }
        }
        // ---- no head: score the walk-new exits
        // the cell that pulls (검수 1-5: which one, and which not, is the caller's — GatherScriptState.PullCell)
        bool res = hint.HasValue; float rx = res ? hint.Value.x : 0f, ry = res ? hint.Value.y : 0f;
        // 검수 1-4 (탐침 c: the exit followed twice in a row got "+ 방금 나온 출구" once the head was let go): the exit before the
        // last pick is the latest exit picked that is not the last one — the one being followed is never it; within BackSeconds,
        // at most LoopWindowSeconds (the pick record's own window)
        string twoAgo = null;
        if (_loop.Count >= 2)
        {
            string last = _loop[_loop.Count - 1].k;
            for (int j = _loop.Count - 2; j >= 0; j--)
                if (_loop[j].k != last) { if (now - _loop[j].t <= Math.Min(P.BackSeconds, P.LoopWindowSeconds)) twoAgo = _loop[j].k; break; }
        }
        int pick = -1; float ps = float.MaxValue; string pwhy = "";
        foreach (int i in cands)
        {
            var r = rows[i];
            float s = r.Path, vis = 0f, dir = 0f, toRes = 0f, back = 0f, gave = 0f, toDest = 0f;
            if (r.Visits > 0) vis = P.VisitTiles * r.Visits;
            if (r.HasFrontier)
            {
                float fx = r.FX - f.X, fy = r.FY - f.Y;
                if (_hasLastDir) dir = P.DirTiles * Math.Max(0f, Cos(fx, fy, _lastDx, _lastDy));
                if (res) toRes = P.ResTiles * Math.Max(0f, Cos(fx, fy, rx - f.X, ry - f.Y));
                if (GaveUpNear(r.FX, r.FY, now, P)) gave = P.GiveUpTiles;
            }
            if (twoAgo != null && r.ExKey == twoAgo) back = P.BackTiles;
            if (dest.HasValue) toDest = (P is MoveRunParams mp ? mp.DestTiles : 1f) * Tiles(r.HasFrontier ? r.FX : r.X, r.HasFrontier ? r.FY : r.Y, dest.Value.x, dest.Value.y);
            s += vis - dir - toRes + back + gave + toDest;
            if (s < ps)
            {
                ps = s; pick = i;
                pwhy = $"새 곳까지 {r.Path}칸{(vis > 0 ? $" + 다녀간 {r.Visits}번 {vis:F0}" : "")}{(dir > 0 ? $" − 가던 방향 {dir:F0}" : "")}{(toRes > 0 ? $" − 기억한 목표 대상 쪽 {toRes:F0}" : "")}{(back > 0 ? $" + 방금 나온 출구 {back:F0}" : "")}{(gave > 0 ? " + 포기한 갈래 근처" : "")}{(dest.HasValue ? $" + 목적지까지 직선 {toDest:F0}" : "")} = 점수 {s:F0}";
            }
        }
        var pr = rows[pick]; string before = _dropNote; _dropNote = "";
        // 검수 1-2 (탐침 a·b: every exit led to the ground just given up, and the pick set it as the head again at once): the
        // exit is walked (it is the only way on foot), but no head is set at a given-up ground
        bool gaveUpPick = pr.HasFrontier && GaveUpNear(pr.FX, pr.FY, now, P);
        if (pr.HasFrontier && !gaveUpPick) SetHead(pr, now, f);
        why = $"출구 {cands.Count}개 가운데 점수가 가장 낮은 것({pwhy}){(gaveUpPick ? " — 포기한 갈래 끝 근처로만 이어져 갈래로 정하지 않음" : pr.HasFrontier ? $" — 갈래 끝({pr.FX:F0},{pr.FY:F0})으로 정하고 닿을 때까지 유지" : "")}{(before != "" ? $" [앞 갈래: {before}]" : "")}";
        return pick;
    }
}
