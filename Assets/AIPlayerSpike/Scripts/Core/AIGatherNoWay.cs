// AIGatherNoWay — 채집 NoWay 읽기 (gathernoway 2026-11-16, 이동 공용화 사용자 결정 A: 채집도 남이 지은 벽을 부수지 않고 문이나
// 열린 길로 돌아감, 길이 없으면 그 광석은 뺌). The gather script reads the move-common marks of its build (BuildContext.NoWay /
// Later, AIBrain.MoveCommonDigWay) — only while the move rules walk for it (AIBrain.MoveRulesGather: movecommon.on, default off);
// GatherFacts.NoWay is null otherwise and nothing here runs. Unity-free (core-tests GNW).
//   1  goal ores put off to the next build (Later: their closed way not found yet in this build) and no target now: the look
//      waits (R5-길찾기기다림 / M-길찾기기다림: the running action, else the wait row) instead of R6p, exploring, the request
//      upward (R5) and the keep-going's end — at most NoWayMaxWaits looks in a row, then the script as before (the safety cap)
//   2  goal ores left out for a wall someone else made (NoWay othersWall): left out a while (FailExcludeSeconds, renewed while
//      the mark stays) with the fact OthersWhy — the request upward's 'left out' and the pick's why say it
//   (3, removed in G-1 고침 3, 2026-11-16: the watch's way out past walls someone else made (NoWay["digout"]) was said upward —
//      the move side no longer sets that mark: trapped in a base it offers the dig ways out (사용자 결정 2, movefix-trapped))
// Every dig key of the build is "dig:x,y" (ores, dropped items, the watch's ends, the remembered frontier alike): the brain tells
// a goal ore by its tile (AIBrain.GatherNoWayFill: a remembered ore of an item the build wants).
using System;
using System.Collections.Generic;

// what the build's marks say to the gather script (made by Of; an empty one is the script as before)
public sealed class GatherNoWay
{
    public const int NoWayMaxWaits = 3;   // looks in a row the script waits for a put-off ore's way (the safety cap)
    public const string OthersWhy = "남이 지은 벽 너머라 뺌(문이나 열린 길 없음)";
    public int LaterOres;                                            // goal ores in BuildContext.Later
    public readonly List<string> OthersOres = new List<string>();   // goal ores' dig keys marked othersWall (sorted)

    // noWay: dig key → MoveStepRules.NoWayOthersWall / NoWayBlocked (a group key is no dig key: not a goal ore); later: the
    // dig keys put off; goalOre: a dig key whose tile is a goal ore
    public static GatherNoWay Of(IDictionary<string, string> noWay, IEnumerable<string> later, Func<string, bool> goalOre)
    {
        var w = new GatherNoWay();
        if (later != null) foreach (var k in later) if (goalOre != null && goalOre(k)) w.LaterOres++;
        if (noWay != null)
            foreach (var kv in noWay)
            {
                if (kv.Value != MoveStepRules.NoWayOthersWall) continue;
                if (goalOre != null && goalOre(kv.Key)) w.OthersOres.Add(kv.Key);
            }
        w.OthersOres.Sort(StringComparer.Ordinal);
        return w;
    }

    // the goal-ore test of a dig key (검수 결함 7: here so core-tests see it work): the key's tile ("dig:x,y") holds a remembered
    // ore (oreAt: found and its item id) whose item the build wants
    public static Func<string, bool> GoalOres(Func<int, int, (bool found, int item)> oreAt, ICollection<int> want) => key =>
    {
        if (oreAt == null || want == null || !GatherScriptState.KeyTile(key, out float x, out float y)) return false;
        var o = oreAt((int)x, (int)y);
        return o.found && want.Contains(o.item);
    };
}

// the gather script's side (Core/AIGatherScript.cs Pick1 / Decide, Core/AIGatherMore.Script.cs MorePick, Core/AIGatherHand.cs
// HandDecide call these only with GatherFacts.NoWay set). Private state only (_noWay), untouched while it is null
public sealed partial class GatherScriptState
{
    sealed class NoWayState { public int Waits; public bool Seen, Held; public HashSet<string> Marked = new HashSet<string>(StringComparer.Ordinal); }
    NoWayState _noWay = new NoWayState();
    public int NoWayWaits => _noWay.Waits;   // the wait's streak (tests, the record)
    bool NoWayHeld => _noWay.Held;           // this look waited for a put-off ore's way

    // every look's head (after the self-recovery step): a streak broken by a look that did not come to the wait (a target, an
    // interrupt, no put-off ore) starts over; the ores past walls someone else made are left out (again) — returns the
    // pick's note for the ones newly marked (검수 결함 2: only at the first look of a mark, whatever else left the key out before)
    string NoWayLook(GatherFacts f, GatherScriptParams P)
    {
        var s = _noWay; float now = f.Now;
        if (!s.Seen) s.Waits = 0;
        s.Seen = false; s.Held = false;
        var fresh = new List<string>();
        foreach (var k in f.NoWay.OthersOres)
        {
            if (!s.Marked.Contains(k)) fresh.Add(k);
            Exclude(k, now + P.FailExcludeSeconds, GatherNoWay.OthersWhy);
        }
        s.Marked = new HashSet<string>(f.NoWay.OthersOres, StringComparer.Ordinal);
        return fresh.Count == 0 ? "" : $" [{GatherNoWay.OthersWhy}: 목표 광석 {fresh.Count}개 {string.Join(", ", fresh.Count > 4 ? fresh.GetRange(0, 4) : fresh)}{(fresh.Count > 4 ? " …" : "")} — {P.FailExcludeSeconds:F0}초 고르지 않음]";
    }

    // none: this look has no target to take (and is not resting nor its targets resting). With goal ores put off it waits —
    // the running action, else the wait row — NoWayMaxWaits looks in a row at most; null: the script goes on as before
    GatherPick NoWayWait(GatherFacts f, bool none, int cont, int wait, GatherPick pick, Func<int, string, string, string, string, GatherPick> take, string stepNote, string rule)
    {
        var s = _noWay;
        if (!none || f.NoWay.LaterOres <= 0) return null;
        s.Seen = true;
        if (s.Waits >= GatherNoWay.NoWayMaxWaits) return null;   // the cap: R6p, exploring, the request upward, the keep-going's end as before
        s.Waits++; s.Held = true;
        string why = $"닫힌 길을 이번 판단에서 아직 찾지 못해 다음 판단으로 미룬 목표 광석 {f.NoWay.LaterOres}개 — 그 길을 기다림({s.Waits}/{GatherNoWay.NoWayMaxWaits}번째, 위쪽 요청·준비 행동·탐험·이어 캐기 끝은 미룸)";
        if (cont >= 0 && !(f.Hand && HandLetGo(f.RunningKey))) return take(cont, rule, why + " — 하던 일은 이어 감", null, "");
        if (wait >= 0) return take(wait, rule, why, null, "");
        pick.Rule = rule; pick.Why = why + stepNote; Count(rule);
        return pick;
    }
}
