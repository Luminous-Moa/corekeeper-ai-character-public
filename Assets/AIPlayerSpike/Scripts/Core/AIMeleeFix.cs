// 전투-근접결함 (user decisions 2026-11-10; session 코어키퍼-AI-캐릭터, work/2026-11/2026-11-10-전투근접결함/agreement.md,
// plan work/2026-11/2026-11-10-전투이동확장-시뮬/improvement-plan.md §2). Unity-free (Tools/core-tests MeleeFixTests).
//  - F1 AIKeepAwayPick: the keep-away tile. The walk there never enters an enemy's attack zone (its reach + a body margin),
//    so a tile on the far side of an enemy is not reachable for it; the tile the option named is kept at the start while it
//    is still such a tile (the option says where it goes, the body goes there); no such tile: no keep-away.
//    AIHeading: where a running walk heads, said at the end of its "지금 하는 중" text (the same words for every walk kind).
//  - F2 (a wall-breaking foe kept as a threat with no known way) was taken out by the user (2026-11-10 "그러면 그냥 기존대로
//    하자"): the threat and end rules are the official ones.
//  - F3 AIWeaponWords: the attack weapon said as the weapon that swings (the chosen one re-held at the swing, a tool in the
//    hand is not "근접"), and the kill estimate with the game's swing interval apart from the observed landed-hit gap.
using System;
using System.Collections.Generic;

public struct KeepAwayFoe
{
    public float x, y;   // the enemy's position (tiles)
    public float r;      // its attack zone radius (AIKeepAwayPick.ZoneRadius)
    public KeepAwayFoe(float x, float y, float r) { this.x = x; this.y = y; this.r = r; }
}

public static class AIKeepAwayPick
{
    public const int MaxSteps = 7;            // the BFS reach of the old pick (KeepAwaySkill.PickTile)
    public const float BodyMargin = 0.5f;     // the walking body's own half width past the enemy's reach
    public const float DefaultReach = 1.5f;   // an enemy whose reach is not known (Caveling's melee range is 1.5)
    public const float MinGain = 0.5f;        // the old rule: a tile that gets the nearest enemy less than this farther is no keep-away

    // The zone a walk must not enter: the melee / jump start range when known, a touch radius, else the default; clamped so a
    // long-range shooter does not close the whole map (its shots are not walked into, they are aimed).
    public static float ZoneRadius(bool meleeLike, float range, float touchRadius)
    {
        float r = DefaultReach;
        if (meleeLike && range > 0f) r = range;
        if (touchRadius > r) r = touchRadius;
        return Math.Min(3f, Math.Max(1f, r)) + BodyMargin;
    }

    public static bool InZone(int x, int y, IList<KeepAwayFoe> foes)
    {
        foreach (var f in foes) { float dx = x - f.x, dy = y - f.y; if (dx * dx + dy * dy < f.r * f.r) return true; }
        return false;
    }

    static float Nearest(float x, float y, IList<KeepAwayFoe> foes)
    {
        float near = float.MaxValue;
        foreach (var f in foes) { float dx = x - f.x, dy = y - f.y; near = Math.Min(near, (float)Math.Sqrt(dx * dx + dy * dy)); }
        return near;
    }

    // The tiles a walk from `start` reaches within maxSteps over open tiles without entering a foe zone (the start tile itself
    // always counts, the AI may stand in one) -> steps.
    public static Dictionary<(int x, int y), int> Reachable((int x, int y) start, Func<int, int, bool> open, IList<KeepAwayFoe> foes, int maxSteps = MaxSteps)
        => Reachable(start, open, foes, out _, maxSteps);
    // ... with each tile's BFS parent (the walk the body follows, review fix 4)
    public static Dictionary<(int x, int y), int> Reachable((int x, int y) start, Func<int, int, bool> open, IList<KeepAwayFoe> foes,
        out Dictionary<(int x, int y), (int x, int y)> parent, int maxSteps = MaxSteps)
    {
        var dist = new Dictionary<(int x, int y), int> { [start] = 0 };
        parent = new Dictionary<(int x, int y), (int x, int y)>();
        var q = new Queue<(int x, int y)>(); q.Enqueue(start);
        var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        while (q.Count > 0)
        {
            var p = q.Dequeue();
            if (dist[p] >= maxSteps) continue;
            foreach (var (dx, dy) in dirs)
            {
                var n = (p.x + dx, p.y + dy);
                if (dist.ContainsKey(n) || !open(n.Item1, n.Item2) || InZone(n.Item1, n.Item2, foes)) continue;
                dist[n] = dist[p] + 1;
                parent[n] = p;
                q.Enqueue(n);
            }
        }
        return dist;
    }

    // The BFS walk start -> to (start first), null when `to` is not in `parent`'s tree.
    public static List<(int x, int y)> PathTo((int x, int y) start, (int x, int y) to, Dictionary<(int x, int y), (int x, int y)> parent)
    {
        var l = new List<(int x, int y)>();
        var c = to;
        while (!c.Equals(start)) { l.Add(c); if (!parent.TryGetValue(c, out c)) return null; }
        l.Add(start); l.Reverse();
        return l;
    }

    // Review fix 4: whether the rest of a walk (tiles after index `from`) enters a foe zone now (an enemy came onto the way).
    public static bool PathCrossesZone(IList<(int x, int y)> path, int from, IList<KeepAwayFoe> foes)
    {
        if (path == null) return false;
        for (int i = Math.Max(1, from); i < path.Count; i++) if (InZone(path[i].x, path[i].y, foes)) return true;
        return false;
    }

    // The keep-away tile: the old score (far from every enemy up to minDist + 1, short walk preferred) over the reachable
    // tiles only. `offered`: the tile the option named — kept when it is still reachable and still gets the nearest enemy
    // MinGain farther. gain = how much farther the nearest enemy would be than it is now. False: no such tile.
    public static bool Pick((int x, int y) start, float meX, float meY, Func<int, int, bool> open, IList<KeepAwayFoe> foes, float minDist,
        out (int x, int y) to, out float gain, (int x, int y)? offered = null)
        => Pick(start, meX, meY, open, foes, minDist, out to, out gain, out _, offered);
    // ... with the zone-free BFS walk to the tile (start first) the body follows
    public static bool Pick((int x, int y) start, float meX, float meY, Func<int, int, bool> open, IList<KeepAwayFoe> foes, float minDist,
        out (int x, int y) to, out float gain, out List<(int x, int y)> path, (int x, int y)? offered = null)
    {
        to = start; gain = 0f; path = null;
        if (foes == null || foes.Count == 0) return false;
        float nearNow = Nearest(meX, meY, foes);
        var reach = Reachable(start, open, foes, out var parent);
        if (offered.HasValue && reach.ContainsKey(offered.Value))
        {
            float g = Nearest(offered.Value.x, offered.Value.y, foes) - nearNow;
            if (g > MinGain) { to = offered.Value; gain = g; path = PathTo(start, to, parent); return true; }
        }
        float best = float.MinValue, bestNear = 0f; bool ok = false;
        foreach (var kv in reach)
        {
            float near = Nearest(kv.Key.x, kv.Key.y, foes);
            float score = Math.Min(near, minDist + 1f) - 0.1f * kv.Value;
            if (score > best) { best = score; bestNear = near; to = kv.Key; ok = true; }
        }
        gain = ok ? bestNear - nearNow : 0f;
        if (ok && gain > MinGain) { path = PathTo(start, to, parent); return true; }
        return false;
    }

    // The next tile the body walks to along `path` from index `idx` (a short hop of `ahead` tiles; the end at most).
    public static int NextWaypoint(int count, int idx, int ahead = 2) => Math.Min(count - 1, idx + ahead);
    // Re-review 1: the hop the body walks to now — the current one until it is reached (the way index got to it), only then
    // the next (a new hop starts a new navigator: ObserveView, a known-tiles copy, an A* plan; once per tile was ~0.18 s).
    public static int HopFor(int count, int wayIdx, int hop) => hop >= 0 && hop < count && hop > wayIdx ? hop : NextWaypoint(count, wayIdx);

    public const string NoTileReason = "더 멀어질 열린 칸 없음(적 옆을 지나야 닿는 칸은 뺌)";
}

public static class AIHeading
{
    // 전투-근접결함 review 고칠 것 3 (unblocked by the F4/F5 sim: the F1-3 heading words did not lower the score): ONE heading
    // phrase for every walk — the movement options (AIBrain.Toward, moved here unchanged) and the running walks' "지금 하는
    // 중" text. Toward: where the walk goes against the enemies in the fight (within combat range): toward them, away, or
    // sideways; "" with no such enemy or a walk shorter than half a tile. WayEnemies: the enemies near the first tiles of the
    // way, said only when there are some (both kinds the same; no "보이는 적 없음" sentence on either).
    public static string DirName(float vx, float vy) => Math.Abs(vx) >= Math.Abs(vy) ? (vx >= 0 ? "동" : "서") : (vy >= 0 ? "북" : "남");
    public static string Toward(float meX, float meY, float toX, float toY, IList<(float x, float y)> fight)
    {
        if (fight == null || fight.Count == 0) return "";
        float mvx = toX - meX, mvy = toY - meY, lm = (float)Math.Sqrt(mvx * mvx + mvy * mvy);
        if (lm < 0.5f) return "";
        float cx = 0f, cy = 0f;
        foreach (var e in fight) { cx += e.x; cy += e.y; }
        float cex = cx / fight.Count - meX, cey = cy / fight.Count - meY, lc = (float)Math.Sqrt(cex * cex + cey * cey);
        // enemies on more than one side (centroid close to the AI while they are not): no single "their side"
        float spread = 0f;
        foreach (var e in fight) spread = Math.Max(spread, (float)Math.Sqrt((e.x - meX) * (e.x - meX) + (e.y - meY) * (e.y - meY)));
        if (fight.Count >= 2 && lc < 0.35f * spread) return $" 가는 쪽: {DirName(mvx, mvy)}쪽(적들이 여러 쪽에 있음).";
        float cos = lc < 1e-6f ? 0f : (mvx * cex + mvy * cey) / (lm * lc);
        string who = fight.Count == 1 ? $"적({DirName(cex, cey)}쪽)" : $"적 {fight.Count}마리(대부분 {DirName(cex, cey)}쪽)";
        int side = Side(cos);
        return side > 0 ? $" 가는 쪽: {who} 쪽으로 감." : side < 0 ? $" 가는 쪽: {who} 반대쪽으로 감." : $" 가는 쪽: {who}의 옆쪽({DirName(mvx, mvy)}쪽).";
    }
    // the one rule of "toward / away / side" (Toward and the F7 post-combat facts): within 60° of straight at it / away from it
    public static int Side(float cos) => cos > 0.5f ? 1 : cos < -0.5f ? -1 : 0;
    public static string WayEnemies(string onWay) => string.IsNullOrEmpty(onWay) ? "" : $" 가는 쪽 적: {onWay}.";

    // Review fix 2: the head of a walk along a path — the tile `ahead` tiles in (the retreat option's Toward(o, path[min(5)])).
    public const int PathAhead = 5;
    public static (float x, float y) PathHead(IList<(float x, float y)> path, int ahead = PathAhead)
        => path[Math.Min(ahead, path.Count - 1)];

    // the point `dist` tiles along a path (path[0] the start); its end when shorter (the retreat's half-second point)
    public static (float x, float y) Along(IList<(float x, float y)> path, float dist)
    {
        if (path == null || path.Count == 0) return (0f, 0f);
        float acc = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            float dx = path[i].x - path[i - 1].x, dy = path[i].y - path[i - 1].y, s = (float)Math.Sqrt(dx * dx + dy * dy);
            if (s > 1e-6f && acc + s >= dist) { float r = (dist - acc) / s; return (path[i - 1].x + dx * r, path[i - 1].y + dy * r); }
            acc += s;
        }
        return path[path.Count - 1];
    }

    // Review fix 2: the foes within maxOff of the first `span` tiles of a path (each segment), as (index, offset), nearest first
    // along the way. The walk's own start point is path[0].
    public static List<(int foe, float off)> NearPath(IList<(float x, float y)> path, IList<(float x, float y)> foes, float maxOff = 1.5f, float span = 8f)
    {
        var res = new List<(int foe, float off)>();
        if (path == null || path.Count < 2) return res;
        for (int f = 0; f < foes.Count; f++)
        {
            float best = float.MaxValue, walked = 0f;
            for (int i = 1; i < path.Count && walked <= span; i++)
            {
                var a = path[i - 1]; var b = path[i];
                float sx = b.x - a.x, sy = b.y - a.y, l2 = sx * sx + sy * sy;
                float t = l2 < 1e-6f ? 0f : Math.Max(0f, Math.Min(1f, ((foes[f].x - a.x) * sx + (foes[f].y - a.y) * sy) / l2));
                float px = a.x + sx * t - foes[f].x, py = a.y + sy * t - foes[f].y;
                best = Math.Min(best, (float)Math.Sqrt(px * px + py * py));
                walked += (float)Math.Sqrt(l2);
            }
            if (best <= maxOff) res.Add((f, best));
        }
        return res;
    }

    // Review fix 1: the reference enemy of a direction walk is the skill's own (its "Caveling 기준"); only when it is gone from
    // view the fallback (the nearest enemy targeting this AI, else the nearest).
    public static int RefIndex(int skillRef, IList<int> visible, int fallback)
    {
        for (int i = 0; i < visible.Count; i++) if (visible[i] == skillRef) return i;
        return fallback;
    }

    // Review fix 3: the tile a running goal walk heads to, read from its key ("travel:explore:-27,18:-27,19" → the last pair);
    // false when the key has none (a mate to follow: the caller uses the mate's position).
    public static bool KeyTile(string key, out int x, out int y)
    {
        x = y = 0;
        if (string.IsNullOrEmpty(key)) return false;
        var parts = key.Split(':');
        for (int i = parts.Length - 1; i >= 0; i--)
        {
            var xy = parts[i].Split(',');
            if (xy.Length == 2 && int.TryParse(xy[0], out x) && int.TryParse(xy[1], out y)) return true;
        }
        return false;
    }
}

public static class AIWeaponWords
{
    // The weapon an attack swings: the one in the hand, or the chosen weapon the attack holds again at the swing (the hand may
    // hold a pick or food for a moment). The kind is the weapon's, never the hand item's.
    // Review fix 9: one phrase for the weapon in use — the attack options and the mode line's hand text say it the same way.
    public static string WeaponPhrase(string weapon, bool ranged, bool inHand)
        => inHand ? $"손에 든 {weapon}({(ranged ? "원거리" : "근접")})" : $"{weapon}({(ranged ? "원거리" : "근접")}, 고른 무기 — 칠 때 다시 손에 듦)";
    public static string AttackWith(string weapon, bool ranged, bool inHand) => WeaponPhrase(weapon, ranged, inHand) + "로 공격.";

    // The kill estimate: observed damage per hit; the game's swing interval (cd, <= 0 unknown) and the observed gap between
    // landed hits (it includes misses and walking up within 2 s) said apart.
    public static string KillEstimate(string weapon, bool broken, float perHit, float landedGap, float cd, int hits)
    {
        string w = weapon + (broken ? "(부서진 상태)" : "");
        if (cd > 0f)
            return $"관찰한 {w} 피해 약 {perHit:F0}/타, 휘두르기 간격 {cd:F1}초(게임 자료), 맞힌 타격 사이 관찰 약 {landedGap:F1}초(빗나감·붙는 시간 포함) → 약 {hits}타, 붙어서 계속 치면 약 {hits * cd:F1}초(관찰 간격으로는 약 {hits * landedGap:F1}초).";
        return $"관찰한 {w} 피해 약 {perHit:F0}/타, 맞힌 타격 사이 관찰 약 {landedGap:F1}초(빗나감·붙는 시간 포함) → 약 {hits}타, 약 {hits * landedGap:F1}초.";
    }
}

// 전투-근접결함 F7 (user decision 2026-11-10: the post-exit sim's P2 form, judged 57.0 → 82.5; sim/postexit/report.md): after a
// combat mode ends, for 15 s, an enemy that targeted this AI in it and is still alive in view is said in the input (one line
// after "전투 상황:", the nearest two) and at the end of every walk option whose way is known (continue included): its side
// and how close the first tiles of the way come to it. Not in the combat mode (its own surface) — so never in a trimmed build.
public struct PostFoe
{
    public string name; public float x, y, d, since;
    public bool targetsMe, breaker, walkWay; public int steps;   // walkWay: the game's reach (known way to this AI); steps <= 0: not counted
}

public static class AIPostExit
{
    public const float Seconds = 15f;
    public const int MaxFoes = 2;
    public const int HeadAt = 4;     // the 5th point of the way is its heading (the sim's "처음 5칸 방향")
    public const int Span = 8;       // the first 8 tiles count for "가장 가까울 때"

    public static bool Active(bool modeOn, float now, float endAt) => !modeOn && endAt > -90f && now >= endAt && now - endAt <= Seconds;

    // the walk kinds whose head is their tile (or their entity for follow); the others say no way (no fact)
    // the walk kinds whose head is their tile or entity (re-review: every kind walking toward a set tile / entity). Left out,
    // with the reason (MeleeFixTests MF80 checks the candidate kinds against both lists): the fight actions toward / around an
    // enemy (their own facts name it), the in-place waits at a station.
    static readonly HashSet<string> WalkKinds = new HashSet<string> { "explore", "travel", "travel_turn", "retreat", "away", "dig", "root", "mine", "pickup", "gather_group", "follow", "break", "expedition_resume", "continue",
        "store", "sleep", "grave", "craft", "smelt", "cook", "place", "farm", "take", "edgerepair", "edgefill", "edgepickup", "basemove", "basedig", "groundfix", "spawnpad", "maintain",
        "detonate" };   // 폭발 벽 2차 C5: the gather script's R6x walks to the stand beside its tile (never offered in a build)
    public static readonly HashSet<string> NotWalkKinds = new HashSet<string> { "approach", "attack", "attacknow", "combo", "fight", "hit", "move", "step",   // fight actions
        "cookwait", "smeltwait", "farmwait" };   // waiting in place at a station (farmwait: beside the field, farmdefect 1)
    public const float InPlace = 1.5f;   // a head this close is work in place (adjacent mining): no heading fact
    public static bool WalkKind(string kind) => kind != null && WalkKinds.Contains(kind);

    public static string Compass(float vx, float vy)
    {
        // 8 sectors by slope (tan 22.5°), no transcendental call (Core determinism, RULE I)
        const float t = 0.41421356f;
        float ax = Math.Abs(vx), ay = Math.Abs(vy);
        if (ay <= ax * t) return vx >= 0 ? "동쪽" : "서쪽";
        if (ax <= ay * t) return vy >= 0 ? "북쪽" : "남쪽";
        return vy >= 0 ? (vx >= 0 ? "북동쪽" : "북서쪽") : (vx >= 0 ? "남동쪽" : "남서쪽");
    }

    public static string FoeText(PostFoe f, float meX, float meY)
        => $"{f.name} {f.d:F1}칸({Compass(f.x - meX, f.y - meY)}) — {f.since:F1}초 전까지 전투 모드에서 나를 노렸던 적, 지금은 {(f.targetsMe ? "나를 노림" : "나를 인식하지 않음")}. "
         + $"{(f.breaker ? "벽을 부수는 종류(게임 데이터·실측 규칙)" : "벽을 부순다는 기록 없는 종류")}. 아는 칸으로 걸어서 나에게 오는 길: {(f.walkWay ? (f.steps > 0 ? $"있음(약 {f.steps}칸)" : "있음") : "없음")}.";

    public static string Line(IList<PostFoe> foes, float meX, float meY)
    {
        if (foes == null || foes.Count == 0) return "";
        var parts = new List<string>();
        for (int i = 0; i < foes.Count && i < MaxFoes; i++) parts.Add(FoeText(foes[i], meX, meY));
        return "방금까지 싸운 적: " + string.Join(" / ", parts);
    }

    // a straight walk toward (toX, toY), one point per tile, at most Span (the fallback when no computed way is at hand)
    public static List<(float x, float y)> StraightWay(float meX, float meY, float toX, float toY)
    {
        var l = new List<(float x, float y)>();
        float vx = toX - meX, vy = toY - meY, len = (float)Math.Sqrt(vx * vx + vy * vy);
        if (len < 0.6f) return l;
        for (int s = 1; s <= Span && s <= Math.Ceiling(len); s++) { float t = Math.Min(s, len); l.Add((meX + vx / len * t, meY + vy / len * t)); }
        return l;
    }

    // The facts at the end of a walk option, one per foe. `way`: the points of the walk after the AI's own position (a
    // computed path, else StraightWay); "" with no way.
    public static string OptionFacts(IList<(float x, float y)> way, float meX, float meY, IList<PostFoe> foes, bool straight = false)
    {
        if (way == null || way.Count == 0 || foes == null || foes.Count == 0) return "";
        var head = way[Math.Min(HeadAt, way.Count - 1)];
        float hx = head.x - meX, hy = head.y - meY, hl = (float)Math.Sqrt(hx * hx + hy * hy);
        if (hl < 0.5f) return "";
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < foes.Count && i < MaxFoes; i++)
        {
            var f = foes[i];
            float fx = f.x - meX, fy = f.y - meY, fl = (float)Math.Sqrt(fx * fx + fy * fy);
            int side = AIHeading.Side(fl < 1e-6f ? 0f : (hx * fx + hy * fy) / (hl * fl));
            float m = f.d;
            for (int k = 0; k < way.Count && k < Span; k++) { float dx = way[k].x - f.x, dy = way[k].y - f.y; m = Math.Min(m, (float)Math.Sqrt(dx * dx + dy * dy)); }
            sb.Append($" 가는 쪽: {f.name} {(side > 0 ? "쪽으로" : side < 0 ? "반대쪽으로" : "옆으로")} 감, 처음 몇 칸에서 {f.name}와 가장 가까울 때 {m:F1}칸(지금 {f.d:F1}칸{(straight ? ", 직선 기준" : "")}).");   // re-review: a straight-line fallback says so
        }
        return sb.ToString();
    }

    // The options' general heading sentence (AIHeading.Toward: " 가는 쪽: 적(…) …") gives way to the per-foe facts — one heading
    // phrase per option. The on-way sentence (" 가는 쪽 적: …") is not this one and stays.
    public static string WithoutToward(string desc)
    {
        if (string.IsNullOrEmpty(desc)) return desc;
        int i = desc.IndexOf(" 가는 쪽: ", StringComparison.Ordinal);
        while (i >= 0)
        {
            int end = SentenceEnd(desc, i + 7);   // re-review: a decimal ("1.8칸") is not the end
            if (end < 0) break;
            desc = desc.Remove(i, end - i + 1);
            i = desc.IndexOf(" 가는 쪽: ", StringComparison.Ordinal);
        }
        return desc;
    }
    // the first "." that ends a sentence (not one between two digits) at or after `from`; -1 when none
    public static int SentenceEnd(string s, int from)
    {
        for (int k = Math.Max(0, from); k < s.Length; k++)
            if (s[k] == '.' && !(k > 0 && k + 1 < s.Length && char.IsDigit(s[k - 1]) && char.IsDigit(s[k + 1]))) return k;
        return -1;
    }
}
