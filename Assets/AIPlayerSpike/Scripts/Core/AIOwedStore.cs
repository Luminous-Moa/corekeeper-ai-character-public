// 기지 자원 동기화 K5b N3 (사용자 결정, 2026-11-16, work/2026-11/2026-11-16-basestock-n3고침.md): an LLM store with no where whose item
// holds another member's share (owed for others) goes only into a chest of a shared base — the deposit's own pick (AIShare.DepositChestIn)
// — and never into a chest outside the bases (live-k5b S2b: Grok's 'store CopperBar' went to (-87,55) outside the base, 'the owed stays',
// and the next publish cut Claude's 4 to the bag's 0). No base chest it can reach: the step does not walk and ends at once ('미룸', as
// 상자분류정리 D-S1 does); the items stay in the bag, so the ledger keeps them (CapOwed cuts to the bag only), and the deposit's own path
// puts them in once a base chest is reachable (DepositSteps(true): a new plan's front, before a step leaves the base, the idle work).
// A store of my own only (no owed for others of its item) is as before. Not behind basestock.on: the fault is 공용생활's (3fe2668a).
// The rules are pure; the game side is AIShare.OwedStore.cs and AIPlanner.OwedStore.cs.
//   Pick       the step's turn: as before / into the base chest the deposit picks / held (no walk)
//   Rested     a store of it into a base chest that failed within RestMs is not walked again (상자분류정리 D-S1 C5's 10 min; a confirmed
//              store of it into a base chest ends the rest)
//   HeldText   the step's end words (D-S1 DoneText's form: 'not put yet' first, 'no store again needed' last)
using System;
using System.Collections.Generic;
using System.Linq;

public enum OwedStorePick { AsBefore, ToBaseChest, Held, Split }

public sealed class OwedStoreFacts
{
    public bool On;           // the 공용 ledger runs (AITestSwitches.CraftScript)
    public string Do;         // the step's verb
    public bool CodeStep;     // a step code put in (deposit / tidy / route: a kind) — never this rule
    public string Where;      // the step's where as written
    public string Item;       // the step's item (a known item; "" / null: none named — as before)
    public int Bag;           // what the bag holds of it now
    public int OwedOthers;    // another's share of it in my bag (ShareRegistry.OwedForOthers)
    public bool BaseChest;    // a chest of a shared base the deposit would put it in now (DepositChestIn: known, a way, room as seen)
    public bool Rested;       // a store of it into a base chest failed within RestMs
}

public static class AIOwedStore
{
    public const long RestMs = 600_000;   // = 상자분류정리 D-S1 AIChestSortDefer.ReturnRestMs (review-ds1 C5)

    public static bool NoWhere(string where) => string.IsNullOrEmpty(where) || where == "null";
    // 검수 하-1: DepositChestIn finds none for no way or no room as last seen — the words fit both
    public const string NoChestWords = "넣을 수 있는 기지 상자(길과 자리가 있는 것)가 없어 들고 있음";
    // 검수 하-4: the check failed after another's share was known — held, never the old path (it may be a chest outside the bases)
    public const string FailedText = "아직 안 넣음 — 남의 몫이 든 보관을 판단하다 오류가 나서 들고 있음, 기지 상자에 닿으면 넣음 — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨";

    // 검수 중-2: the start gate's turn (the plan's gate and Apply's step 1): AsBefore → the step starts as it is (false; nothing else — a
    // store with no another's share is never held); ToBaseChest → route, starts; Split → split, starts (its first step); Held → held (true)
    public static bool Gate(OwedStorePick pick, Action route, Action split, Action held)
    {
        if (pick == OwedStorePick.AsBefore) return false;
        if (pick == OwedStorePick.ToBaseChest) { route?.Invoke(); return false; }
        if (pick == OwedStorePick.Split) { split?.Invoke(); return false; }
        held?.Invoke();
        return true;
    }
    // 검수 중-2 E4: the split's steps sent into a base chest (their ends watched) — the first is the original step's object (inPlace)
    public static List<(PlanStep step, string item)> RoutedOf(OwedSplit s, PlanStep inPlace)
    {
        var l = new List<(PlanStep step, string item)>();
        if (s == null) return l;
        for (int i = 0; i < s.Steps.Count; i++)
            if (s.Steps[i].Where != null) l.Add((i == 0 && inPlace != null ? inPlace : s.Steps[i], s.Steps[i].Item));
        return l;
    }

    public static OwedStorePick Pick(OwedStoreFacts f)
    {
        if (f == null || !f.On || f.Do != "store" || f.CodeStep || !NoWhere(f.Where)) return OwedStorePick.AsBefore;
        if (string.IsNullOrEmpty(f.Item) || f.Item == "null" || f.Item == "none" || f.Bag <= 0 || f.OwedOthers <= 0) return OwedStorePick.AsBefore;
        return f.BaseChest && !f.Rested ? OwedStorePick.ToBaseChest : OwedStorePick.Held;
    }

    public static bool Rested(long nowMs, long failedMs) => failedMs > 0 && nowMs - failedMs < RestMs;

    // what the deposit will put later (DepositSteps: every owed entry of the item, no more than the bag) and what of the step is mine and
    // stays in the bag (the step's amount — count, keep, else the whole bag — less that)
    public static int HeldCount(int owedAll, int bag) => Math.Min(Math.Max(0, owedAll), Math.Max(0, bag));
    public static int OwnLeft(int count, int keep, int bag, int held)
    {
        int put = Math.Max(0, bag);
        if (count > 0) put = Math.Min(put, count);
        if (keep >= 0) put = Math.Min(put, Math.Max(0, bag - keep));
        return Math.Max(0, put - Math.Max(0, held));
    }

    public static string HeldText(string item, int held, int own, bool rested)
        => $"아직 안 넣음 — {(rested ? "기지 상자에 넣으러 갔다 못 넣어 10분 쉼, 들고 있음" : NoChestWords)}, 닿으면 넣음: {item} {held}(가방의 남의 몫)"
           + (own > 0 ? $", 내 몫 {own}은 가방에 둠" : "") + " — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨";

    // HEAD 결정 1 (2026-11-16): a store naming no item (the bag's storables) with another's share among them is split per item — an item
    // with no owed for others: 'store <item>' (the old path); one with: its owed count into the base chest the deposit picks
    // ('store <item> <n> chest:x,y') and the rest of it 'store <item>' (the old path; its own gate sees no owed then), or, no base chest /
    // rested, held — nothing of it stored now, my part of it stays in the bag too (N3-mixed). null: not this case (no owed item: as before)
    public static OwedSplit Split(bool on, string d, bool codeStep, string where, string item, int slot, IList<OwedBagItem> bag)
    {
        if (!on || d != "store" || codeStep || !NoWhere(where) || !(string.IsNullOrEmpty(item) || item == "null" || item == "none") || slot >= 0 || bag == null) return null;
        if (!bag.Any(b => b != null && b.Bag > 0 && b.OwedOthers > 0)) return null;
        var r = new OwedSplit();
        foreach (var b in bag)
        {
            if (b == null || b.Bag <= 0 || string.IsNullOrEmpty(b.Item)) continue;
            if (b.OwedOthers <= 0) { r.Steps.Add(new PlanStep("store", b.Item, 0)); continue; }
            int held = HeldCount(b.OwedAll, b.Bag);
            if (!string.IsNullOrEmpty(b.BaseChest) && !b.Rested)
            {
                r.Steps.Add(new PlanStep("store", b.Item, held, b.BaseChest)); r.Routed.Add(b.Item);
                if (b.Bag > held) r.Steps.Add(new PlanStep("store", b.Item, 0));
                continue;
            }
            r.Held.Add((b.Item, held, Math.Max(0, b.Bag - held), b.Rested));
        }
        return r;
    }

    // HEAD 결정 2: the host's '/ai goal 보관' naming no item with another's share among the bag — one goal cannot be split, so it does not
    // start (the host is told how: item by item; the held ones' words as well)
    public static string HostSplitText(OwedSplit s)
    {
        if (s == null) return "";
        var owed = new List<string>(s.Routed);
        foreach (var h in s.Held) owed.Add(h.item);
        string held = HeldText(s.Held);
        return $"가방 전체 보관은 시작 안 함 — 남의 몫이 든 품목({string.Join(", ", owed)})은 기지 상자에만 넣어야 해서 한 목표로 나눌 수 없음, '/ai goal 보관 <품목>'으로 하나씩" + (held == "" ? "" : "; " + held);
    }

    public static string HeldText(IList<(string item, int held, int own, bool rested)> l)
    {
        if (l == null || l.Count == 0) return "";
        bool allRested = l.All(x => x.rested);
        var parts = l.Select(x => $"{x.item} {x.held}(가방의 남의 몫){(x.own > 0 ? $", 내 몫 {x.own}은 가방에 둠" : "")}");
        return $"아직 안 넣음 — {(allRested ? "기지 상자에 넣으러 갔다 못 넣어 10분 쉼, 들고 있음" : NoChestWords)}, 닿으면 넣음: {string.Join("; ", parts)} — 이미 미뤄 둠, 다시 store를 부르지 않아도 됨";
    }
}

// 검수 중-2 E5·E6: the routed steps' watch and the 10 min rest, per member (the game keeps one: AIShare.OwedStore.cs)
public sealed class OwedStoreBook
{
    private readonly Dictionary<string, long> _rest = new Dictionary<string, long>(StringComparer.Ordinal);   // member|item → the failed store's time
    private readonly Dictionary<string, List<(PlanStep step, string item)>> _routed = new Dictionary<string, List<(PlanStep step, string item)>>(StringComparer.Ordinal);
    public const int RoutedMax = 32;
    static string K(string m, string it) => (m ?? "") + "|" + (it ?? "");
    public void Routed(string member, PlanStep st, string item)
    {
        if (st == null) return;
        string m = member ?? "";
        if (!_routed.TryGetValue(m, out var l)) _routed[m] = l = new List<(PlanStep step, string item)>();
        l.RemoveAll(x => ReferenceEquals(x.step, st)); l.Add((st, item ?? ""));
        if (l.Count > RoutedMax) l.RemoveAt(0);
    }
    // a step ended: one routed ended not done → its item rests from now (returned); done or not routed → null
    public string Ended(string member, PlanStep cur, bool done, long nowMs)
    {
        if (cur == null || !_routed.TryGetValue(member ?? "", out var l)) return null;
        int i = l.FindIndex(x => ReferenceEquals(x.step, cur)); if (i < 0) return null;
        var r = l[i]; l.RemoveAt(i);
        if (done) return null;
        _rest[K(member, r.item)] = nowMs;
        return r.item;
    }
    // merge-bs: watched (sent to a base chest, not ended yet)
    public bool IsRouted(string member, PlanStep st) => st != null && _routed.TryGetValue(member ?? "", out var l) && l.Exists(x => ReferenceEquals(x.step, st));
    // merge-bs (host, 합칠 때 할 일 8): the item rests from now with no step watched
    public void Rest(string member, string item, long nowMs) { if (!string.IsNullOrEmpty(item)) _rest[K(member, item)] = nowMs; }
    public bool Rested(string member, string item, long nowMs) => _rest.TryGetValue(K(member, item), out long at) && AIOwedStore.Rested(nowMs, at);
    // a confirmed store of it into a base chest: the rest ends
    public void Stored(string member, string item) { if (_rest.Count > 0) _rest.Remove(K(member, item)); }
}

public sealed class OwedBagItem
{
    public string Item; public int Bag, OwedOthers, OwedAll;   // the bag's storable count of it; the ledger's another's share / every owed entry
    public string BaseChest;   // the deposit's base chest key for it (chest:x,y), null: none reachable (asked only when OwedOthers > 0)
    public bool Rested;
}
public sealed class OwedSplit
{
    public readonly List<PlanStep> Steps = new List<PlanStep>();   // in the bag's order; the first takes the original step's place
    public readonly List<string> Routed = new List<string>();      // the items sent into a base chest (their ends watched)
    public readonly List<(string item, int held, int own, bool rested)> Held = new List<(string item, int held, int own, bool rested)>();
}

// HEAD 결정 1: the split's steps after the original step are the LLM's own (no code kind: each meets the start gates as an LLM step)
public sealed partial class AIPlanQueue
{
    public void InsertAfterAsOwn(PlanStep st, IList<PlanStep> steps)
    {
        int i = _steps.IndexOf(st);
        if (!Active || i < 0 || steps == null || steps.Count == 0) return;
        _steps.InsertRange(i + 1, steps);
        if (i + 1 <= Index) Index += steps.Count;
    }
}
