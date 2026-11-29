using System;
using System.Collections.Generic;

// N5 (2026-11-09 재실기 t724-775 and t865-916: a one-tile short move ran 51 s; after "0.25초 동안 움직이지 못함(남은
// 0.3칸)" the model chose "계속하기" 17 times at 0.95). The point (26.58,-16.34) lay 0.08 tiles from the wall tile (26,-16)
// (and 0.16 from (27,-17)); the body stopped at (26.85,-16.13), its edge against both walls, 0.34 from the point. The
// step's option checks only the line through tile centres, so a point inside a walkable tile can still be out of the
// body's reach. Unity-free so the reach rule is checked offline (core-tests LR9, action-input-tests).
//
// User decision 2026-11-07: code never cancels a valid AI choice. A point the body cannot occupy is not a valid execution:
// once the body has stood still StallSeconds and the point is confirmed out of reach (BodyRadius from a blocked tile, no
// spot within the arrival distance clear of it) the step FAILS with that fact ("도착할 수 없음"). A stall without such a
// confirmed reason keeps running and its "계속하기" says how long it has stood still and what (if anything) blocks it.
public static class AIStepReach
{
    // 3차 실기 작은 것 (continue step:left:2 "적 기준 왼쪽 2칸: … 도착지까지 7.3칸 남음"): a short move goes to the point fixed
    // when its option was built; the body moved before it started, so the label's tile count is from the place at the choice.
    // The progress text says both when they differ by more than half a tile.
    public static string PlannedLabel(string label, float startDistance)
    {
        var m = System.Text.RegularExpressions.Regex.Match(label ?? "", @"(\d+)칸$");
        if (!m.Success || !int.TryParse(m.Groups[1].Value, out int planned)) return label;
        if (Math.Abs(startDistance - planned) <= 0.5f) return label;
        return $"{label}(고를 때 자리 기준; 고른 뒤 몸이 움직여 출발 자리에서는 도착지까지 {startDistance:F1}칸)";
    }
    // The body's collision radius, on the safe side: the stop at x=26.85 beside the wall edge x=26.5 means about 0.35;
    // a smaller value only makes the rule judge fewer points unreachable (never a reachable point unreachable).
    public const float BodyRadius = 0.3f;
    public const float ArriveDistance = 0.2f;   // StepSkill's arrival distance
    public const float StallSeconds = 1.0f;     // standing still this long (four 0.25 s checks) before the point is judged
    public const float StallSaySeconds = 0.5f;  // from here the continue text says the stall
    private const int Rings = 2, Directions = 16;

    // The distance from (px,py) to the square of tile (tx,ty) (tile centre at tx,ty, half size 0.5).
    public static float BoxDistance(float px, float py, int tx, int ty)
    {
        float dx = Math.Max(Math.Abs(px - tx) - 0.5f, 0f), dy = Math.Max(Math.Abs(py - ty) - 0.5f, 0f);
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }
    // The blocked tiles within BodyRadius of the point, nearest first.
    public static List<(int x, int y, float d)> Touching(float px, float py, Func<int, int, bool> blocked, float within = BodyRadius)
    {
        var result = new List<(int x, int y, float d)>();
        int cx = (int)Math.Round(px), cy = (int)Math.Round(py);
        for (int x = cx - 1; x <= cx + 1; x++)
            for (int y = cy - 1; y <= cy + 1; y++)
            {
                if (!blocked(x, y)) continue;
                float d = BoxDistance(px, py, x, y);
                if (d < within) result.Add((x, y, d));
            }
        result.Sort((a, b) => a.d.CompareTo(b.d));
        return result;
    }
    // True when no body centre within ArriveDistance of the point keeps BodyRadius from every blocked tile: the step can
    // never arrive. walls: the blocked tiles touching the point (nearest first).
    public static bool Unreachable(float px, float py, Func<int, int, bool> blocked, out List<(int x, int y, float d)> walls)
    {
        walls = Touching(px, py, blocked);
        if (walls.Count == 0) return false;
        bool Free(float x, float y)
        {
            int cx = (int)Math.Round(x), cy = (int)Math.Round(y);
            for (int tx = cx - 1; tx <= cx + 1; tx++)
                for (int ty = cy - 1; ty <= cy + 1; ty++)
                    if (blocked(tx, ty) && BoxDistance(x, y, tx, ty) < BodyRadius) return false;
            return true;
        }
        if (Free(px, py)) return false;
        for (int r = 1; r <= Rings; r++)
        {
            float rad = ArriveDistance * r / Rings - 0.001f;
            for (int i = 0; i < Directions; i++)
            {
                double a = 2 * Math.PI * i / Directions;
                if (Free(px + rad * (float)Math.Cos(a), py + rad * (float)Math.Sin(a))) return false;
            }
        }
        return true;
    }
    public static string WallText(List<(int x, int y, float d)> walls)
    {
        var parts = new List<string>();
        foreach (var w in walls) { if (parts.Count == 3) break; parts.Add($"({w.x},{w.y}) {w.d:F1}칸"); }
        return "막힌 칸 " + string.Join(", ", parts);
    }
    // The failure sentence of a step whose point is out of the body's reach.
    public static string FailText(float px, float py, List<(int x, int y, float d)> walls, float still, float left)
        => $"도착할 수 없음: 도착점 ({px:F1},{py:F1})이 {WallText(walls)}에 붙어 몸이 들어가지 못함 — 같은 자리에서 {still:F1}초째 진척 없음(남은 {left:F1}칸)";
    // The stall words of the continue text (2안): "" before StallSaySeconds.
    public static string StallText(float still, float left, List<(int x, int y, float d)> walls)
    {
        if (still < StallSaySeconds) return "";
        return $" · 같은 자리에서 {still:F1}초째 진척 없음 — 남은 {left:F1}칸 쪽 " + (walls != null && walls.Count > 0 ? WallText(walls) : "막힌 칸은 보이지 않음(적·물체에 막혔을 수 있음)");
    }
}
