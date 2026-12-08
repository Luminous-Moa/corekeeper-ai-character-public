// AIFollowFar — the follow goal's way to a host who is off this AI's screen (N2, 재실기 2026-11-09: in 185 of 302 follow
// decisions the host was off screen and no option went toward them; only waiting, list loops, exploring and short moves
// were left). Unity-free (Tools/core-tests ReliveFixTests N2).
// - the host's position is the one the mod reads from the game (its LocalTransform); when it cannot be read, the last
//   position this AI saw it at, and the option says so;
// - the walk is the existing follow (FollowSkill, re-aimed as the host moves); off screen it does not stop for being out
//   of view, and it aims at the host's tile when this AI knows that tile is walkable, else at the known walkable tile
//   nearest the host (AimTile), so the walk can start; a failure for want of a way is a way failure (D16 then names the
//   cells blocking the dig route to the host).
using System;

public static class AIFollowFar
{
    public const int AimRadius = 6;   // tiles around the host searched for a known walkable tile

    // The tile the walk aims at: the host's tile when known walkable; else the known walkable tile within AimRadius of it
    // nearest the host (ties: nearer this AI); else the first known walkable tile on the line from the host to this AI;
    // null when none is known.
    public static (int x, int y)? AimTile((int x, int y) host, (int x, int y) me, Func<int, int, bool> known)
    {
        if (known(host.x, host.y)) return host;
        (int x, int y)? best = null; long bh = long.MaxValue, bm = long.MaxValue;
        for (int r = 1; r <= AimRadius && best == null; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    int x = host.x + dx, y = host.y + dy;
                    if (!known(x, y)) continue;
                    long h = (long)dx * dx + (long)dy * dy, m = Sq(x - me.x) + Sq(y - me.y);
                    if (h < bh || h == bh && m < bm) { best = (x, y); bh = h; bm = m; }
                }
        if (best != null) return best;
        int n = Math.Max(Math.Abs(me.x - host.x), Math.Abs(me.y - host.y));
        for (int i = 1; i < n; i++)
        {
            int x = host.x + (int)Math.Round((me.x - host.x) * (double)i / n), y = host.y + (int)Math.Round((me.y - host.y) * (double)i / n);
            if (known(x, y)) return (x, y);
        }
        return null;
    }
    static long Sq(int v) => (long)v * v;

    // S5 (독립 검수 2026-11-09): the walk reached the known tile nearest the host and no nearer one is known. When the body
    // was already there (moved less than StoodTiles since the follow started) nothing was done: the follow ends as a
    // failure for want of a known way (D5 remembers it: after the same failure twice the option is left out; D16 names the
    // cells blocking the dig route), never as a 0-second "done" chosen again and again.
    public const float StoodTiles = 0.5f;
    public static bool Stood(float movedTiles) => movedTiles < StoodTiles;
    public static string ArrivedText(string name, int x, int y, float dist) => $"{name} 쪽 아는 칸 ({x},{y})까지 옴, {name}와 {dist:F1}칸";
    public static string StoodText(string name, int x, int y, float dist)
        => $"{name} 쪽 아는 칸 ({x},{y})에 이미 서 있음 — 더 가까운 아는 칸이 없어 움직이지 못함(진척 없음), {name}와 {dist:F1}칸";

    // The option's words. live: the position read now from the game; else the last seen one, `agoSeconds` ago.
    public static string Desc(string name, int x, int y, float dist, string dir, bool live, float agoSeconds)
        => $"호스트 쪽으로 가기 — {name}, 화면 밖. {(live ? "지금 위치" : $"마지막으로 본 위치(약 {agoSeconds:F0}초 전, 지금 위치는 모름)")} ({x},{y}) {dir}쪽 {dist:F0}칸. "
         + (live ? "기존 따라가기로 걸어감: 호스트가 움직이면 방향을 바꾸고, 화면 밖이어도 멈추지 않음. 2.5칸 안에 들면 끝(최대 30초)."
                 : "그 위치까지 걸어감(호스트가 다시 보이면 거기서 따라가기를 고를 수 있음). 2.5칸 안에 들면 끝(최대 30초).")
         + " 호스트 칸을 걸어 본 적이 없으면 그 근처의 아는 칸으로 먼저 감. 아는 길이 없으면 실패하고 그 길을 막은 칸을 알려 줌.";

    // 사실 수정 2026-11-09 (재실기 #486 P078: under a follow goal the model took the way back; the exits said nothing about
    // the host): with a follow goal and a known host position each exploration exit says where the host is from this AI
    // and how far the exit's gate is from the host against this AI now (straight-line tiles; a fact, no advice).
    public static string ExitHostNote(int gateX, int gateY, int meX, int meY, int hostX, int hostY, string hostDir, bool live)
    {
        double now = Math.Sqrt(Sq(hostX - meX) + Sq(hostY - meY)), gate = Math.Sqrt(Sq(hostX - gateX) + Sq(hostY - gateY));
        int diff = (int)Math.Round(now - gate);
        string change = diff > 0 ? $"{diff}칸 가까워짐" : diff < 0 ? $"{-diff}칸 멀어짐" : "거의 같음";
        // 검수 작은 것 12: the host on this AI's tile has no direction ("동쪽 0칸")
        string where = now < 0.5 ? "내 위치 바로 곁" : $"내 위치에서 {hostDir}쪽 {now:F0}칸";
        return $" 호스트{(live ? "" : "(마지막으로 본 자리)")}는 {where}, 이 출구에서는 {gate:F0}칸({change}).";
    }
}

// Tracks consecutive host-follow failures within one goal revision to pace near-instant retries and notify the planner once.
public sealed class FollowRetryGuard
{
    public const float FastFailSeconds = 2f;
    public const int ReplanAfterFails = 2;
    int _rev = -1, _count;
    bool _replanned;

    public void Reset() { _count = 0; _replanned = false; }

    public (bool backoff, bool replan, int count) NoteFailed(int goalRev, float ranSeconds)
    {
        if (_rev != goalRev) { _rev = goalRev; _count = 0; _replanned = false; }
        _count++;
        bool backoff = _count >= ReplanAfterFails && ranSeconds < FastFailSeconds;
        bool replan = _count >= ReplanAfterFails && !_replanned;
        if (replan) _replanned = true;
        return (backoff, replan, _count);
    }
}
