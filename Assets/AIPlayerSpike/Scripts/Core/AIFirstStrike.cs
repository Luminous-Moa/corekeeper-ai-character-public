// AIFirstStrike — no first strike on an enemy that has not noticed this AI (D2, user decision 2026-11-09: "d2는 일단 적이
// 캐릭터를 인식한게 아니면 선제공격하지 않게 조치"). Unity-free (Tools/core-tests FirstStrikeTests).
// In the 1st live run of 2026-11-09, 18 of 31 new attacks went at enemies more than 8 tiles away that were no threat, and
// four downs started there. The options that open a fight (attack, hit once, approach, the composite hit actions) are
// offered only for an enemy that
// - has this AI as its attack target (AIEdge.TargetsMe, combat entry (라)),
// - may be the one that hurt this AI just now: hurt within AIBaseGuard.HurtSeconds, its tile joins the AI's
//   (EnemyReach.flyReach), and it hits from where it is (MayHaveHurt: within HitReach and HitsAcross, or a ranged attacker),
// - is already being fought: the AI's last action is aimed at it and still runs or started within EngagedSeconds
//   (a hit once ends after one swing; the next swing must stay offered),
// - is named by an order to kill it (no goal kind does that yet; the parameter keeps the exception in one place), or
// - targets the host or another AI character (the same four state-machine target fields as TargetsMe, AIEdge.TargetsMate)
//   and is within this AI's view (AIVision.CanSee, the screen box every observation of enemies and players uses)
//   (user decision 2026-11-09 "호스트나 동료 노리는 적이 시야 범위 내에 있으면 공격 선택지 띄워"); an attack offered only
//   for this carries MateNote.
// Moves (step, keep away, retreat) and the running attack's own "continue" stay. The left-out enemies are said in one
// short line of the input (HeldLine).
using System;
using System.Collections.Generic;

public enum MateTarget { None, Host, Ally }

public static class AIFirstStrike
{
    public const string Unaware = "나를 인식하지 않음";
    public const string HeldNote = Unaware + " — 선제공격 안 함";
    // 검수 작은 것 8: the left-out enemies go in their own short input line, not under "갈 수 없는 대상" (a way may exist; it is
    // another reason). items: "<id> <dist>칸" each; "" when none.
    public const string HeldHead = "선제공격 안 하는 적";
    public static string HeldLine(IList<string> items)
        => items == null || items.Count == 0 ? "" : $"{HeldHead}: {string.Join(", ", items)} ({Unaware}).";
    public const float EngagedSeconds = 3f;   // a finished action aimed at the enemy that started this recently still counts

    static readonly string[] OpenKinds = { "attack", "hit", "approach", "combo", "fight" };   // fight: 전투 선택지정비 hit-and-move
    static readonly string[] TargetPrefixes = { "attack:", "attacknow:", "hit:", AIRunGate.HitAgainPrefix, "approach:", "fight:" };

    public static bool OpensFight(string kind) => kind != null && Array.IndexOf(OpenKinds, kind) >= 0;

    // The action key is aimed at enemy `index` ("attack:123", "attack:123:summon", "hit:123", "hitnext:123", "approach:123").
    public static bool AimedAt(string key, int index)
    {
        if (string.IsNullOrEmpty(key)) return false;
        foreach (var p in TargetPrefixes)
        {
            if (!key.StartsWith(p, StringComparison.Ordinal)) continue;
            string rest = key.Substring(p.Length);
            int end = rest.IndexOf(':');
            return (end < 0 ? rest : rest.Substring(0, end)) == index.ToString();
        }
        return false;
    }

    // Fighting it: the last action is aimed at it and runs or started within EngagedSeconds.
    public static bool Engaged(string lastKey, int index, bool lastRunning, float sinceLastStart)
        => AimedAt(lastKey, index) && (lastRunning || sinceLastStart <= EngagedSeconds);

    // 검수 고칠 것 1 (2026-11-09): "hurt by it just now" only for an enemy that could have been the one hitting, not every
    // enemy in the same open space. The existing judgments: its tile joins the AI's (EnemyReach.flyReach, recheck R1) and it
    // hits from where it is — within AIBaseGuard.HitReach and hitting across (AIBaseGuard.HitsAcross: nothing between, a
    // breaker, or a ranged attacker), or a ranged attacker farther off (a shot crosses the open space). No new distance.
    public static bool MayHaveHurt(bool hurt, EnemyReach r, float dist)
        => hurt && r.flyReach && (dist <= AIBaseGuard.HitReach && AIBaseGuard.HitsAcross(r) || (r.move & EnemyMove.Ranged) != 0);

    public static bool MayOpen(bool targetsMe, bool hurtByIt, bool engaged, bool ordered, MateTarget mate = MateTarget.None, bool inView = false)
        => targetsMe || hurtByIt || engaged || ordered || GuardsMate(mate, inView);

    public static bool GuardsMate(MateTarget mate, bool inView) => mate != MateTarget.None && inView;

    // N11 (재실기 2026-11-09): why an enemy that noticed this AI is an attack option, said on the option like the host note
    // ("이 적은 나를 노림.", "이 적은 방금 나를 때렸을 수 있음.", "이 적은 나와 싸우는 중.", several joined); "" when none of
    // these holds (the host / teammate note says it then).
    public static string WhyNote(bool targetsMe, bool hurtByIt, bool engaged, bool ordered)
    {
        var parts = new List<string>();
        if (targetsMe) parts.Add("나를 노림");
        if (hurtByIt) parts.Add("방금 나를 때렸을 수 있음");
        if (engaged) parts.Add("나와 싸우는 중");
        if (ordered) parts.Add("처치 지시 대상");
        return parts.Count == 0 ? "" : $"이 적은 {string.Join(", ", parts)}.";
    }

    // The short fact on an attack offered only because the enemy targets the host / an AI teammate ("" otherwise).
    public static string MateNote(bool targetsMe, bool hurtByIt, bool engaged, bool ordered, MateTarget mate, bool inView)
        => targetsMe || hurtByIt || engaged || ordered || !GuardsMate(mate, inView) ? "" : mate == MateTarget.Host ? "이 적은 호스트를 노림." : "이 적은 AI 동료를 노림.";
}
