// 전투 선택지정비 9 (2026-11-09, 2-전조.md): an enemy's next attack as a fact, before its anticipation starts. The game
// starts an attack when its cooldown has run out AND the target is within its range (distance minus the target's body
// radius, a range attack: within min..max) AND nothing blocks the view; so "about T s to the next attack" is computable
// from the cooldown left and the gap to its range. No reflex: these are sentences on the input and on the options; the
// model decides. Unity-free (Tools/core-tests AttackTellTests). The values come from the enemy's prefab properties and
// state (AIEnemyTell), read while the game runs.
using System;
using System.Collections.Generic;

public enum TellKind { None, Melee, Jump, Range, Charge }

public struct AttackTell
{
    public string id;           // the enemy kind's name
    public int entity;          // entity index (to match options)
    public TellKind kind;
    public float dist;          // centre distance now
    public float bodyRadius;    // the target's (this AI's) combat radius the game subtracts (0 when unknown)
    public float range;         // max range (melee / jump / charge: the start range; range: max distance); <= 0 unknown
    public float minRange;      // range attack: the min distance (0 otherwise)
    public float cooldownLeft;  // seconds; 0 = ready; -1 = unknown
    public int phase;           // 0 = not attacking, 1 = anticipation (wind-up), 2 = attacking (hit not yet / done)
    public float phaseLeft;     // seconds left of the current phase (-1 unknown)
    public float anticipation;  // the wind-up length (-1 unknown)
    public float hitAt;         // melee: seconds into the attack phase when the hit is dealt (-1 unknown)
    public bool hitDone;        // melee: this attack's hit has been dealt
    public bool targetsMe;      // its current attack target is this AI
    // 검수 고칠 것 5 / 작은 것 4 (2-전조.md): a charge whose distance key is 0 has no distance limit (sight and blocking only);
    // an enemy behind a wall / with no line of sight does not start an attack (the game checks a raycast and the tiles between);
    // contact damage (TouchAttackCD: no wind-up) hits within touchRadius; speed is its observed walk (tiles/s, -1 unknown)
    public bool noRangeLimit;
    public bool blocked;
    public float touchRadius;   // > 0: hits by touching (no wind-up)
    public float speed;
}

public static class AIAttackTell
{
    public const float Late = 0.6f;   // the model's reaction is about 0.5-1.0 s (1-확인.md D): shorter is "이미 늦을 수 있음"

    public static string KindWord(TellKind k) => k == TellKind.Melee ? "근접" : k == TellKind.Jump ? "점프" : k == TellKind.Range ? "원거리" : k == TellKind.Charge ? "돌진" : "";

    // the gap to its range from distance d (<= 0: inside); a range attack also has a minimum
    public static float Gap(AttackTell t, float d)
    {
        if (t.noRangeLimit) return -1f;
        if (t.range <= 0f) return float.NaN;
        return d - t.bodyRadius - t.range;
    }
    public static bool InRange(AttackTell t, float d)
    {
        if (t.noRangeLimit) return true;
        float g = Gap(t, d);
        if (float.IsNaN(g)) return false;
        if (g >= 0f) return false;
        return t.kind != TellKind.Range || d - t.bodyRadius >= t.minRange;
    }

    // Seconds to the hit (in an attack now) or to the attack's start (ready and in range: 0; cooling: the cooldown left);
    // -1 when it cannot start from here (out of range, blocked) or unknown.
    public static float SecondsToStart(AttackTell t)
    {
        if (t.phase > 0) return 0f;
        if (t.blocked || !InRange(t, t.dist)) return -1f;
        return t.cooldownLeft < 0f ? -1f : t.cooldownLeft;
    }
    public static float SecondsToHit(AttackTell t)
    {
        if (t.phase == 1) return t.phaseLeft < 0f ? -1f : t.phaseLeft + Math.Max(0f, t.hitAt);
        if (t.phase == 2) return t.hitDone ? -1f : t.hitAt < 0f || t.phaseLeft < 0f ? -1f : 0f;
        float s = SecondsToStart(t);
        if (s < 0f || t.anticipation < 0f) return -1f;
        return s + t.anticipation + Math.Max(0f, t.hitAt);
    }

    public static string RangeWords(AttackTell t) => t.noRangeLimit ? "거리 제한 없음(시야·막힘만 봄)"
        : t.range > 0f ? (t.kind == TellKind.Range ? $"사거리 {t.minRange:F1}~{t.range:F1}칸" : $"사거리 {t.range + t.bodyRadius:F1}칸") : "사거리 모름";

    // The enemy line: what it is doing and when its next attack can come.
    public static string Line(AttackTell t)
    {
        string who = $"{t.id}({KindWord(t.kind)}{(t.targetsMe ? ", 나를 노림" : "")})";
        string range = RangeWords(t);
        string touch = t.touchRadius > 0f ? $" 몸에 닿으면 피해(예고 없음, 닿는 거리 약 {t.touchRadius + t.bodyRadius:F1}칸){(t.speed > 0.3f ? $", 다가오는 속도 약 {t.speed:F1}칸/초" : "")}." : "";
        string aim = t.kind == TellKind.Range ? " 조준을 따라오므로 옆으로 비키기보다 사거리 밖으로 물러나는 쪽이 확실." : "";
        if (t.phase == 1)
        {
            float h = SecondsToHit(t);
            return $"{who} 공격 준비 중 — {(h >= 0f ? $"약 {h:F1}초 뒤 맞는 시점" : "맞는 시점 모름")}{(h >= 0f && h < Late ? "(이미 늦을 수 있음)" : "")}, {range}, 지금 {t.dist:F1}칸.{aim}{touch}";
        }
        if (t.phase == 2) return $"{who} 공격 중{(t.hitDone ? "(이번 타격은 끝남, 끝나면 쿨다운)" : "")}, {range}, 지금 {t.dist:F1}칸.{touch}";
        string cd = t.cooldownLeft < 0f ? "쿨다운 모름" : t.cooldownLeft <= 0.05f ? "쿨다운 끝남" : $"쿨다운 {t.cooldownLeft:F1}초 남음";
        string ant = t.anticipation >= 0f ? $", 예고 {t.anticipation:F1}초" : "";
        if (t.blocked) return $"{who} {cd}, {range}, 지금 {t.dist:F1}칸 — 사이가 막혀(벽·시야) 지금은 공격을 시작하지 않음.{touch}";
        if (InRange(t, t.dist))
        {
            float s = SecondsToStart(t);
            return $"{who} {cd}, {range}{(t.noRangeLimit ? "" : " 안")}({t.dist:F1}칸) — {(s <= 0.05f && s >= 0f ? "곧 공격 시작" : s > 0f ? $"약 {s:F1}초 뒤 공격 시작" : "공격 시작 시점 모름")}{ant}.{aim}{touch}";
        }
        float g = Gap(t, t.dist);
        if (float.IsNaN(g)) return $"{who} {cd}, {range}, 지금 {t.dist:F1}칸.{touch}";
        if (t.kind == TellKind.Range && t.dist - t.bodyRadius < t.minRange) return $"{who} {cd}, 너무 가까워 쏘지 않는 거리({t.dist:F1}칸, 최소 {t.minRange:F1}칸){ant}.{touch}";
        // 검수 고칠 것 6 (2-전조 결론 1): T also needs the time to come into range — its observed walk when it moves
        string come = t.speed > 0.3f ? $", 다가오면 약 {g / t.speed:F1}초 뒤 사거리(최근 이동 {t.speed:F1}칸/초)" : "";
        return $"{who} {cd}, 사거리까지 {g:F1}칸 남음(지금 {t.dist:F1}칸){come} — 사거리에 들면 {(t.cooldownLeft >= 0f && t.cooldownLeft <= 0.05f ? "바로" : "쿨다운이 끝나는 대로")} 공격 시작{ant}.{aim}{touch}";
    }

    // The fact on an option ending (about) at distance `d` from this enemy: inside / outside its range and, inside with the
    // cooldown done, that the attack starts on entering. No range limit / unknown range: nothing (no inside / outside claim).
    public static string AtDest(AttackTell t, float d, string where)
    {
        if (t.noRangeLimit || t.range <= 0f) return "";
        bool inside = InRange(t, d);
        bool was = InRange(t, t.dist);
        string r = $"{t.id} 사거리 {(inside ? "안" : "밖")}({d:F1}칸)";
        if (inside && !was) return $"{where}: {r} — {(t.blocked ? "사이가 막혀 있으면 공격 안 함" : t.cooldownLeft >= 0f && t.cooldownLeft <= 0.05f ? "쿨다운이 끝나 있어 들어가자마자 공격 시작" : t.cooldownLeft > 0f ? $"쿨다운 {t.cooldownLeft:F1}초 뒤 공격 가능" : "공격 가능")}.";
        if (!inside && was) return $"{where}: {r}로 나감.";
        return $"{where}: {r}.";
    }

    // The earliest attacks first (in an attack now, then the soonest start, then the nearest gap); at most n, those that
    // target this AI before others (agreement 9: "적 여럿이면 가장 이른 공격 1~2개만").
    public static List<AttackTell> Earliest(List<AttackTell> all, int n = 2)
    {
        var l = new List<AttackTell>(all);
        l.RemoveAll(t => t.kind == TellKind.None);
        l.Sort((a, b) =>
        {
            int c = (b.targetsMe ? 1 : 0).CompareTo(a.targetsMe ? 1 : 0);
            if (c != 0) return c;
            return Rank(a).CompareTo(Rank(b));
        });
        if (l.Count > n) l.RemoveRange(n, l.Count - n);
        return l;
    }
    private static float Rank(AttackTell t)
    {
        if (t.phase > 0) return -1f;
        float s = SecondsToStart(t);
        if (s >= 0f) return s;
        float g = Gap(t, t.dist);
        return float.IsNaN(g) ? 99f : 10f + g;
    }

    // The input line of the soonest attacks ("" when none known).
    public static string Summary(List<AttackTell> all)
    {
        var e = Earliest(all);
        if (e.Count == 0) return "";
        var parts = new List<string>();
        foreach (var t in e) parts.Add(Line(t));
        return "적 공격 전조(이 요청을 만들 때, 시간은 그때부터): " + string.Join(" ", parts);
    }
}
