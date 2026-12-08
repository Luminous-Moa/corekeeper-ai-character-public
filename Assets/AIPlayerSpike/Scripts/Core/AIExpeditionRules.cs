using System;
using System.Collections.Generic;

// The compact field observation of the action model's input (토큰 절감 ①): the observed resources already among the sent
// choices are counted by kind ("선택지에 있음"); the others are listed briefly, split by whether the gather/move list holds
// them. D17 (2026-11-09): inChoices are the choices actually sent (after the goal refinement and the tree-only rule), so a
// resource the refinement left out is "지금 선택지에 없음", never "선택지에 있음".
public static class ExpeditionFieldText
{
    // N13 (2026-11-09 재실기 #1, #588 "None 1곳"): a resource whose item is not known is said as such, never as "None"
    public const string UnknownKind = "종류 모름";
    public static string Compact(ICollection<string> inChoices, IEnumerable<string> opportunities, ICollection<string> catalogIds)
    {
        var counted = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var outside = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var elsewhere = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var fact in opportunities)
        {
            string raw = AIReportRelevance.ItemOf(fact), item = raw == "" || raw == "None" ? UnknownKind : raw;
            if (inChoices.Contains(fact)) { counted.TryGetValue(item, out int n); counted[item] = n + 1; }
            else
            {
                var into = catalogIds.Contains(fact) ? outside : elsewhere;
                if (!into.TryGetValue(item, out var l)) into[item] = l = new List<string>();
                l.Add(fact.Length > raw.Length ? fact.Substring(raw.Length + 1) : fact);
            }
        }
        var parts = new List<string>();
        if (counted.Count > 0) { var c = new List<string>(); foreach (var kv in counted) c.Add(kv.Key + " " + kv.Value + "곳"); parts.Add("선택지에 있음(선택지 참조): " + string.Join(", ", c)); }
        string Places(SortedDictionary<string, List<string>> d)
        { var o = new List<string>(); foreach (var kv in d) o.Add(kv.Key + " @" + string.Join(" @", kv.Value.GetRange(0, Math.Min(8, kv.Value.Count))) + (kv.Value.Count > 8 ? " 외 " + (kv.Value.Count - 8) + "곳" : "")); return string.Join("; ", o); }
        if (outside.Count > 0) parts.Add("선택지 밖(채집·이동 목록 안): " + Places(outside));
        if (elsewhere.Count > 0) parts.Add("지금 선택지에 없음(목표와 무관해 뺐거나 메뉴가 열림 등): " + Places(elsewhere));
        return parts.Count == 0 ? "없음" : string.Join(". ", parts);
    }
    // FINAL2 F_listPeek (AIChoiceTails.ListPeek): the "선택지 밖(채집·이동 목록 안)" part of Compact as kinds and counts
    // (every place, also those Compact sums as "외 N곳"), in the same order
    public static List<(string item, int count)> Inside(ICollection<string> inChoices, IEnumerable<string> opportunities, ICollection<string> catalogIds)
    {
        var outside = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var fact in opportunities)
        {
            if (inChoices.Contains(fact) || !catalogIds.Contains(fact)) continue;
            string raw = AIReportRelevance.ItemOf(fact), item = raw == "" || raw == "None" ? UnknownKind : raw;
            outside.TryGetValue(item, out int n); outside[item] = n + 1;
        }
        var res = new List<(string, int)>();
        foreach (var kv in outside) res.Add((kv.Key, kv.Value));
        return res;
    }
}

// D15 (2026-11-09 2nd run #139-#212: open -> 통로 갈래 -> close -> open, 74 calls in 24.7 s while the corridor run stood at
// "새 공간 출구 선택 필요"): what the last look into the gather/move list saw. A list closed without choosing anything and
// whose catalog has not changed since is not offered again for HoldSeconds (the same look gives the same nothing); after
// that, and whenever the catalog changed, its "open" choice says what the last look saw. Choosing any action while it was
// open (a leaf, or anything else) counts as having used it (no hold).
// N3 (2026-11-09 재실기 t1222-1230): the common ListBrowseMemory; the catalog is compared by kind (branch and item / route
// kind), not by count — a short step that changed how many dirt walls were visible no longer releases the hold.
public sealed class ExpeditionBrowseMemory : ListBrowseMemory
{
    public ExpeditionBrowseMemory() : base("갈래를 고르지 않음") { }
    // the catalog as comparable kinds: "채집 <item>" / "이동 <route kind in words>"
    public static string Signature(IEnumerable<(string branch, string item)> targets)
    {
        var kinds = new List<string>();
        foreach (var t in targets) kinds.Add(t.branch == "travel" ? "이동 " + ExpeditionQuery.ItemWord("travel", t.item) : "채집 " + t.item);
        return ListBrowseMemory.Signature(kinds);
    }
}

public sealed class ExpeditionLimit
{
    public int OrderId, Maximum;
    public string Item;
    public long Acquired;
}

// Which observed resource opportunities are worth an automatic upper report when the character leaves a site
// (user agreement 2026-11-07: "관련 자원 기회"; scope decision 2026-11-08). Only the report is filtered: every
// opportunity stays a choice for the action model. Relevant = an item of the current goal/plan or its crafting
// materials, or a valuable kind. Revisit cost is not estimated.
public static class AIReportRelevance
{
    public sealed class ItemFacts
    {
        public string Type = "";      // the game's ObjectType name
        public int Rarity;            // the game's Rarity value (Poor -1, Common 0, Uncommon 1, Rare 2, Epic 3, Legendary 4)
        public string[] Requires = new string[0];   // ObjectID names of the crafting ingredients
    }
    // Game data reader, installed by the runtime (AIPlayerSpikeMod.EarlyInit). Unknown items return null.
    public static Func<string, ItemFacts> Info = _ => null;

    // Valuable kinds — one place, draft for the user's review (2026-11-08):
    //  1. ore items (ObjectID name ending in "Ore": the raw material of every metal tier);
    //  2. ObjectType Valuable (sellable treasures: fossils, trinkets, pearls ...);
    //  3. rarity Rare or higher, except placeable decorations/blocks and non-obtainable objects
    //     (gems such as Ancient Gemstone, boss materials, rare food/plants, rare tools and gear).
    public const int ValuableRarity = 2;
    private static readonly HashSet<string> NotValuableTypes = new HashSet<string>(StringComparer.Ordinal) { "PlaceablePrefab", "NonObtainable" };
    public static string ValuableKind(string item)
    {
        if (string.IsNullOrEmpty(item) || item == "None") return null;
        if (item.EndsWith("Ore", StringComparison.Ordinal)) return "광석";
        var info = Info(item);
        if (info == null) return null;
        if (info.Type == "Valuable") return "귀중품";
        if (info.Rarity >= ValuableRarity && !NotValuableTypes.Contains(info.Type)) return "희귀도 " + info.Rarity;
        return null;
    }

    // The goal/plan items and the ingredients of their recipes (a few levels: armour -> bar -> ore).
    public static HashSet<string> PlanItems(IEnumerable<string> roots, int depth = 3)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var frontier = new List<string>();
        foreach (var root in roots) if (!string.IsNullOrEmpty(root) && root != "None" && result.Add(root)) frontier.Add(root);
        for (int level = 0; level < depth && frontier.Count > 0; level++)
        {
            var next = new List<string>();
            foreach (var item in frontier)
            {
                var info = Info(item);
                if (info?.Requires == null) continue;
                foreach (var need in info.Requires) if (!string.IsNullOrEmpty(need) && result.Add(need)) next.Add(need);
            }
            frontier = next;
        }
        return result;
    }

    // why: "계획 품목" or the valuable kind; null when the opportunity is not reported automatically. The upper LLM's
    // changes (user decision 2026-11-08) override the draft rule for a kind until it changes them again.
    public static string Why(string item, HashSet<string> planItems, IDictionary<string, bool> valuable = null)
    {
        if (!string.IsNullOrEmpty(item) && planItems != null && planItems.Contains(item)) return "계획 품목";
        if (valuable != null && !string.IsNullOrEmpty(item) && valuable.TryGetValue(item, out bool on)) return on ? "상위 지정 값진 종류" : null;
        return ValuableKind(item);
    }

    // Opportunity facts are "<item>@x,y" (검수 F4: one per resource).
    public static string ItemOf(string fact)
    {
        string f = fact ?? ""; int at = f.IndexOf('@');
        return at < 0 ? f : f.Substring(0, at);
    }
}

// While a corridor run is moving (2026-11-08 이동·전달 개선 항목6): which resource sightings wake the action model and
// which common resources are offered. Goal/plan items and valuable kinds (AIReportRelevance) wake it on a new sighting;
// a common kind is offered only when its own interval has passed and the kind is seen again. Not choosing an offered
// kind lengthens its interval; choosing it restores the first interval. Values are a proposal for the user's review.
public sealed class TravelResourcePacer
{
    public const float FirstInterval = 30f;   // seconds before a common kind is first offered while moving
    public const float Growth = 2f;           // offered but not chosen: interval x Growth
    public const float MaxInterval = 480f;    // ... up to 8 minutes
    public const int SameSightingTiles = 3;   // a relevant item within this many tiles of one already announced is the same sighting
    public const bool ResetOnGoalChange = true;   // a new goal/plan revision restarts every kind at FirstInterval
    private sealed class Kind { public float Interval = FirstInterval, NextAt; public bool Due, Offered; }
    private readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>(StringComparer.Ordinal);
    private readonly HashSet<string> learned = new HashSet<string>(StringComparer.Ordinal);
    public const int MaxSightingsPerItem = 256;   // 검수 S4: remembered relevant tiles per item (oldest dropped)
    private readonly Dictionary<string, List<(int x, int y)>> announced = new Dictionary<string, List<(int, int)>>(StringComparer.Ordinal);
    private int revision = int.MinValue;

    public void Sync(int goalRevision)
    {
        if (goalRevision == revision) return;
        bool first = revision == int.MinValue; revision = goalRevision;
        if (!first && ResetOnGoalChange) { kinds.Clear(); announced.Clear(); }
    }
    // A kind that has been an actual gather choice (so a sighting of it can be offered).
    public void Learn(string item) { if (!string.IsNullOrEmpty(item) && item != "None") learned.Add(item); }
    public float IntervalOf(string item) => kinds.TryGetValue(item, out var k) ? k.Interval : FirstInterval;

    // Sightings while moving. Returns the call reasons (empty: no call).
    public List<string> Observe(float now, IEnumerable<(string item, int x, int y)> visible, Func<string, string> relevantWhy)
    {
        var reasons = new List<string>(); var seenCommon = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in visible)
        {
            if (string.IsNullOrEmpty(v.item) || v.item == "None") continue;
            string why = relevantWhy(v.item);
            if (why != null)
            {
                if (!announced.TryGetValue(v.item, out var seen)) announced[v.item] = seen = new List<(int, int)>();
                bool same = seen.Exists(a => Math.Abs(a.x - v.x) + Math.Abs(a.y - v.y) <= SameSightingTiles);
                if (!seen.Contains((v.x, v.y))) { seen.Add((v.x, v.y)); if (seen.Count > MaxSightingsPerItem) seen.RemoveAt(0); }
                if (!same) reasons.Add($"새로 보인 관련 자원 {v.item}({why}) @{v.x},{v.y}");   // the same vein/pile extends the sighting
                continue;
            }
            if (!learned.Contains(v.item) || !seenCommon.Add(v.item)) continue;
            if (!kinds.TryGetValue(v.item, out var k)) { kinds[v.item] = new Kind { NextAt = now + FirstInterval }; continue; }
            if (!k.Due && now >= k.NextAt) { k.Due = true; reasons.Add($"흔한 자원 {v.item} 다시 보임(간격 {k.Interval:F0}초 지남)"); }
        }
        return reasons;
    }
    // Whether a common kind may be in the choices while moving. An unseen kind starts its interval now.
    public bool Offerable(string item, float now)
    {
        if (!kinds.TryGetValue(item, out var k)) { kinds[item] = new Kind { NextAt = now + FirstInterval }; return false; }
        return k.Due;
    }
    public void Sent(IEnumerable<string> offeredItems)
    {
        foreach (var item in offeredItems) if (item != null && kinds.TryGetValue(item, out var k) && k.Due) k.Offered = true;
    }
    public void Answered(float now, string chosenItem)
    {
        foreach (var pair in kinds)
        {
            var k = pair.Value; if (!k.Offered) continue;
            k.Interval = pair.Key == chosenItem ? FirstInterval : Math.Min(MaxInterval, k.Interval * Growth);
            k.NextAt = now + k.Interval; k.Due = false; k.Offered = false;
        }
    }
}

// The upper LLM's valuable-kind changes on disk (user decision 2026-11-08): per character and world, next to
// travel-memory.json as valuable-kinds.json: {"version":1,"kinds":{"CopperOre":false,"TinOre":true}}. A missing,
// unreadable or other-version file means no changes (the default rule: ores incl. copper/tin, Valuable, Rare+).
public static class ValuableStore
{
    public const int Version = 1;
    public const string FileName = "valuable-kinds.json";
    private static readonly System.Text.RegularExpressions.Regex Entry =
        new System.Text.RegularExpressions.Regex("\"([A-Za-z][A-Za-z0-9_]{0,63})\"\\s*:\\s*(true|false)");
    public static string Write(IDictionary<string, bool> kinds)
    {
        var keys = new List<string>(kinds.Keys); keys.Sort(StringComparer.Ordinal);
        var parts = new List<string>(); foreach (var k in keys) parts.Add("\"" + k + "\":" + (kinds[k] ? "true" : "false"));
        return "{\"version\":" + Version + ",\"kinds\":{" + string.Join(",", parts) + "}}";
    }
    public static bool TryRead(string text, out Dictionary<string, bool> kinds)
    {
        kinds = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text)) return false;
        string t = text.Trim();
        if (!t.StartsWith("{") || !t.EndsWith("}") || !System.Text.RegularExpressions.Regex.IsMatch(t, "\"version\"\\s*:\\s*" + Version + "\\s*,")) return false;
        int k = t.IndexOf("\"kinds\"", StringComparison.Ordinal); if (k < 0) return false;
        int open = t.IndexOf('{', k), close = t.IndexOf('}', open < 0 ? k : open);
        if (open < 0 || close < 0) return false;
        string body = t.Substring(open + 1, close - open - 1).Trim();
        if (body.Length == 0) return true;
        int matched = 0;
        foreach (System.Text.RegularExpressions.Match m in Entry.Matches(body)) { kinds[m.Groups[1].Value] = m.Groups[2].Value == "true"; matched++; }
        if (matched != body.Split(',').Length) { kinds.Clear(); return false; }   // a damaged entry: treat the file as broken
        return true;
    }
}

// 토큰 절감 ③ (2026-11-08): compact texts of the expedition record.
public static class AIFieldText
{
    // The closing sentence of every discovery observation of a gather group; written once where results are joined.
    public const string DiscoveryTail = " 현재 선택 묶음에는 추가하지 않음. 원래 작업을 계속하고, 다음에 고를 때 다시 봄.";
    public const int ResultObservations = 3, ResultChars = 480;
    // The last result: the run's end and its last few observations, the repeated tail once. Over ResultChars the oldest observations
    // go whole first (counted with those before them in '앞선 관측 n건 생략'); the reason is never cut, and stays alone when it is over
    // by itself.
    public static string Result(string name, string reason, IList<string> observations)
    {
        int from = Math.Max(0, observations.Count - ResultObservations);
        string text = ResultFrom(name, reason, observations, from);
        while (text.Length > ResultChars && from < observations.Count) text = ResultFrom(name, reason, observations, ++from);
        return text;
    }
    // the result with the observations from index from on (the ones before counted)
    static string ResultFrom(string name, string reason, IList<string> observations, int from)
    {
        var last = new List<string>(); bool tail = false;
        for (int i = from; i < observations.Count; i++)
        {
            string o = observations[i] ?? "";
            if (o.Contains(DiscoveryTail)) { tail = true; o = o.Replace(DiscoveryTail, ""); }
            last.Add(o);
        }
        string rest = (from > 0 ? "; 앞선 관측 " + from + "건 생략" : "") + (last.Count > 0 ? "; " + string.Join(" / ", last) : "") + (tail ? DiscoveryTail : "");
        return name + ": " + reason + rest;
    }
    // The chosen work as a short name (the full description is in the choices).
    public static string Choice(string kind, string item, int x, int y, int resources)
    {
        string what = kind == "gather_group" ? "묶음 채집" : kind == "mine" || kind == "edgemat" ? "캐기" : kind == "root" ? "뿌리 캐기"
            : kind == "break" ? "부수기" : kind == "pickup" || kind == "edgepickup" ? "줍기" : kind == "farm" ? "수확" : kind == "dig" ? "파들어가기" : kind;
        return what + " " + item + (resources > 1 ? " " + resources + "곳" : " (" + x + "," + y + ")");
    }
}

// Facts and navigation only. The model retains every choice about side work, completion and return.
public sealed class ExpeditionLedger
{
    private readonly Dictionary<string, long> acquired = new Dictionary<string, long>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> previous = new Dictionary<string, int>(StringComparer.Ordinal);
    private bool observed;
    private readonly HashSet<string> reported = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> reviewed = new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<int, List<string>> reports = new Dictionary<int, List<string>>();
    // 잃은 광석 (2026-11-13): what came into the bag while nothing was being gathered (the own grave opened, a pick-up on the
    // way, a hand-over) — what a down took of a step's gain comes back this way (StepLoss)
    private readonly Dictionary<string, long> returned = new Dictionary<string, long>(StringComparer.Ordinal);
    public long Acquired(string item) => acquired.TryGetValue(item, out long n) ? n : 0;
    public long Returned(string item) => returned.TryGetValue(item, out long n) ? n : 0;
    public void ObserveInventory(IDictionary<string, int> inventory, bool gathering)
    {
        foreach (var kv in inventory)
        {
            previous.TryGetValue(kv.Key, out int before);
            if (observed && gathering && kv.Value > before)
                acquired[kv.Key] = Acquired(kv.Key) + (long)kv.Value - before;
            else if (observed && kv.Value > before)
                returned[kv.Key] = Returned(kv.Key) + (long)kv.Value - before;
        }
        previous.Clear(); foreach (var kv in inventory) previous[kv.Key] = kv.Value;
        observed = true;
    }
    public bool ShouldReport(string fact) => !string.IsNullOrEmpty(fact) && !reviewed.Contains(fact) && reported.Add(fact);
    public bool Reviewed(string fact) => reviewed.Contains(fact);
    public void Sent(int id, IEnumerable<string> facts) { reports[id] = new List<string>(facts); }
    public void Accepted(int id)
    {
        if (!reports.TryGetValue(id, out var facts)) return;
        foreach (var fact in facts) reviewed.Add(fact);
        reports.Remove(id);
    }
}

// 잃은 광석 (2026-11-13, 사용자 "잃은 광석은 확보가 아니지. 회수해야 확보한거지"; 실기 6판 live-result-6 찾은 것 5): a gather step's
// secured count is what the ledger saw gathered since the step started (it never goes down: the ore smelted or eaten on the
// way stays secured) less what a down took of that gain and has not come back into the bag yet. Owed: the step's gain lost
// at downs (at most what it had secured then); ReturnedAt: the ledger's Returned when it was last owed — what comes into
// the bag outside gathering after that (the own grave opened) pays it back. What comes back through a gathering choice (a
// pick-up) the ledger counts as gathered again, so the owed part is not paid twice.
public sealed class StepLoss
{
    public long Owed, ReturnedAt;
    public long Outstanding(long returnedNow) => Math.Max(0, Owed - Math.Max(0, returnedNow - ReturnedAt));
    // a down took `lost` of the item; `securedBefore` the step's secured count just before it
    public void Down(long lost, long securedBefore, long returnedNow)
    {
        Owed = Outstanding(returnedNow) + Math.Min(Math.Max(0, lost), Math.Max(0, securedBefore));
        ReturnedAt = returnedNow;
    }
    public static long Secured(long gained, StepLoss loss, long returnedNow) => gained - (loss == null ? 0 : loss.Outstanding(returnedNow));
}

public sealed class ExpeditionNav
{
    public string Owner, World, Op, Value;
    public string Lower, Upper;
    public int GoalRevision, CursorRevision;
}

public sealed class ExpeditionCursor
{
    public bool Open;
    public string Branch = "", Item = "";
    public int Revision;
    public readonly List<ExpeditionRange> Ranges = new List<ExpeditionRange>();
    private readonly List<ExpeditionRange> itemParents = new List<ExpeditionRange>();
    public string Check(ExpeditionNav n, string owner, string world, int goalRevision)
    {
        if (n == null || n.Owner != owner || n.World != world || n.GoalRevision != goalRevision || n.CursorRevision != Revision) return "원정 탐색 맥락이 바뀜";
        if (n.Op == "open") return Open ? "이미 열린 원정 목록" : null;
        if (!Open) return "원정 목록이 닫힘";
        if (n.Op == "branch") return n.Value == "gather" || n.Value == "travel" ? null : "알 수 없는 원정 갈래";
        if (n.Op == "item") return string.IsNullOrEmpty(Branch) || string.IsNullOrEmpty(n.Value) ? "품목 선택 경로가 없음" : null;
        if (n.Op == "range") return string.IsNullOrEmpty(Branch) || string.IsNullOrEmpty(n.Lower) || string.IsNullOrEmpty(n.Upper)
            || StringComparer.Ordinal.Compare(n.Lower, n.Upper) > 0 ? "대상 범위가 없음" : null;
        return n.Op == "back" || n.Op == "root" || n.Op == "close" ? null : "알 수 없는 원정 탐색";
    }
    public void Apply(ExpeditionNav n)
    {
        switch (n.Op)
        {
            case "open": Open = true; Branch = Item = ""; Ranges.Clear(); itemParents.Clear(); break;
            case "close": Open = false; Branch = Item = ""; Ranges.Clear(); itemParents.Clear(); break;
            case "root": Branch = Item = ""; Ranges.Clear(); itemParents.Clear(); break;
            case "branch": Branch = n.Value; Item = ""; Ranges.Clear(); itemParents.Clear(); break;
            case "item": Item = n.Value; itemParents.Clear(); itemParents.AddRange(Ranges); Ranges.Clear(); break;
            case "range": Ranges.Add(new ExpeditionRange(n.Lower, n.Upper)); break;
            case "back":
                if (Ranges.Count > 0) Ranges.RemoveAt(Ranges.Count - 1);
                else if (Item != "") { Item = ""; Ranges.AddRange(itemParents); itemParents.Clear(); }
                else Branch = "";
                break;
        }
        Revision++;
    }
}

public sealed class ExpeditionRange
{
    public readonly string Lower, Upper;
    public ExpeditionRange(string lower, string upper) { Lower = lower; Upper = upper; }
    public bool Contains(string key) => StringComparer.Ordinal.Compare(key, Lower) >= 0 && StringComparer.Ordinal.Compare(key, Upper) <= 0;
}

// Observed identity only. A target becomes an executable choice after its normal producer checks the current route.
public sealed class ExpeditionTarget
{
    public readonly string Key, Branch, Item, Description, Order;
    public readonly int X, Y;
    public readonly object Source;
    public ExpeditionTarget(string key, string branch, string item, int x, int y, string description, object source = null)
    {
        Key = key; Branch = branch; Item = item; X = x; Y = y; Description = description; Source = source;
        Order = ((long)x - int.MinValue).ToString("X8") + ((long)y - int.MinValue).ToString("X8") + ":" + key;
    }
}

public sealed class ExpeditionBrowseEntry
{
    public string Op, Value, Text, Lower, Upper, Order;
    public ExpeditionTarget Target;
}

// A single build snapshots the existing cursor, catalogs cheap identities, then prepares only its visible leaves.
// Range boundaries use stable identities, so a changed observation cannot silently retarget a navigation response.
public sealed class ExpeditionQuery
{
    public readonly bool Open;
    public readonly string Branch, Item;
    public readonly int Revision;
    public readonly string Owner, World;
    public readonly int GoalRevision;
    private readonly ExpeditionRange range;
    private readonly Dictionary<string, ExpeditionTarget> targets = new Dictionary<string, ExpeditionTarget>(StringComparer.Ordinal);
    private readonly HashSet<string> prepared = new HashSet<string>(StringComparer.Ordinal);
    private readonly List<ExpeditionBrowseEntry> entries = new List<ExpeditionBrowseEntry>();
    public IEnumerable<ExpeditionTarget> Targets => targets.Values;
    public IReadOnlyList<ExpeditionBrowseEntry> Entries => entries;
    public int Count => targets.Count;
    public int MaxLeaves { get; private set; } = 255;
    // the goal targets this build left out as dead ends noted before it began, each with its part of the "갈 수 없는 대상" line, and
    // that line as the build said it (AIExpedition.ExcludedGoalNote; null: not said in this build)
    public List<(ExpeditionTarget Target, string Part)> LeftOut; public string LeftOutNote;
    // 3차 실기 t1415-1479 (A): targets whose way was already planned and found missing (the runtime's memory, keyed by the
    // stable candidate key) are left out before the list is split, so a range never consists of known dead ends, and the
    // goal rows count only targets that may still be offered. null: nothing known.
    public Func<string, bool> Excluded;
    public bool IsExcluded(string key) => Excluded != null && key != null && Excluded(key);
    // 재실기 고칠 것 1 (#32-#47 "CopperOre 2곳 살펴보기" opened to a step with only 닫기/뒤로/처음으로): a target the leaf step would
    // not show (a concrete choice that is not a list leaf now — a direct choice, or one left out before the list) is not
    // counted or offered at any level either. Set by the runtime before the second seal; null: none.
    public Func<string, bool> NotLeaf;
    public bool IsHidden(string key) => IsExcluded(key) || NotLeaf != null && key != null && NotLeaf(key);
    // the targets a branch would show (0: the branch is not offered)
    public int BranchCount(string branch) { int n = 0; foreach (var t in targets.Values) if (t.Branch == branch && !IsHidden(t.Key)) n++; return n; }
    // The goal's items and the word for each ("목표 품목" / "목표 재료" / "보조 목표"); empty without a goal.
    private readonly Dictionary<string, string> goal = new Dictionary<string, string>(StringComparer.Ordinal);
    public void SetGoal(IDictionary<string, string> roles)
    {
        goal.Clear();
        if (roles != null) foreach (var kv in roles) if (!string.IsNullOrEmpty(kv.Key) && kv.Key != "None" && !goal.ContainsKey(kv.Key)) goal[kv.Key] = kv.Value ?? "목표";
    }
    public bool HasGoal => goal.Count > 0;
    public IReadOnlyDictionary<string, string> GoalRoles => goal;
    private bool splitOnce;
    private Dictionary<string, int> perItemNow = new Dictionary<string, int>(StringComparer.Ordinal);
    public string GoalRole(string item) => item != null && goal.TryGetValue(item, out var r) ? r : null;
    public const string GoalRowPrefix = "goal:";
    public const string RememberedOreLabel = "기억한 광석 ";
    // The item a target leads to for the goal rule: a gather target's item, or the item named by a walk / dig label
    // ("보이는 채집 대상 X (…)", "기억한 광석 X (…)"); null when it is not one of the goal's items.
    public string GoalItemOf(ExpeditionTarget t)
    {
        if (t == null || goal.Count == 0) return null;
        string item = t.Branch == "gather" ? t.Item : LabelItem(t.Description);
        return item != null && goal.ContainsKey(item) ? item : null;
    }
    public static string LabelItem(string label)
    {
        string l = label ?? "", rest = null;
        if (l.StartsWith(VisibleLabel, StringComparison.Ordinal)) rest = l.Substring(VisibleLabel.Length);
        else if (l.StartsWith(RememberedOreLabel, StringComparison.Ordinal)) rest = l.Substring(RememberedOreLabel.Length);
        if (rest == null) return null;
        int sp = rest.IndexOf(' '); if (sp > 0) rest = rest.Substring(0, sp);
        return rest == "" ? null : rest;
    }
    public const string VisibleLabel = "보이는 채집 대상 ";
    // 재실기 고칠 것 2: a wall in view whose stand tile is not reachable and that is not a goal item (never a goal way)
    public const string WallLabel = "보이는 벽 ";
    // A target's kind in words for the range summary: the gather item; the walk / dig target's kind; a departure kind.
    public static string KindOf(ExpeditionTarget t)
    {
        if (t.Branch == "gather") return string.IsNullOrEmpty(t.Item) ? ExpeditionFieldText.UnknownKind : t.Item;
        if (t.Item == "explore") return "탐험 출발";
        if (t.Item == "travel") return "알고 있는 곳";
        string l = t.Description ?? "";
        if (l.StartsWith(VisibleLabel, StringComparison.Ordinal)) return "보이는 대상 " + (LabelItem(l) ?? "");
        if (l.StartsWith(RememberedOreLabel, StringComparison.Ordinal)) return "기억한 광석 " + (LabelItem(l) ?? "");
        if (l.StartsWith(WallLabel, StringComparison.Ordinal)) return "보이는 벽(목표 품목 아님)";
        if (l.Contains("기억한 탐색 끝")) return "탐색 끝";
        return "그 밖의 대상";
    }
    // Targets that may still be offered (not known dead ends).
    public int OfferableCount { get { int n = 0; foreach (var t in targets.Values) if (!IsExcluded(t.Key)) n++; return n; } }
    // Per goal item: the offerable targets of a branch that lead to it (used by the goal rows, the list-open facts and F1).
    public Dictionary<string, int> GoalWays(string branch, ICollection<string> skipKeys = null)
    {
        var res = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in targets.Values)
        {
            if (t.Branch != branch || IsHidden(t.Key) || skipKeys != null && skipKeys.Contains(t.Key)) continue;
            string g = GoalItemOf(t); if (g == null) continue;
            res.TryGetValue(g, out int n); res[g] = n + 1;
        }
        return res;
    }
    public ExpeditionQuery(ExpeditionCursor cursor, string owner = "", string world = "", int goalRevision = 0)
    {
        Open = cursor.Open; Branch = cursor.Branch; Item = cursor.Item; Revision = cursor.Revision;
        Owner = owner; World = world; GoalRevision = goalRevision;
        if (cursor.Ranges.Count > 0) range = cursor.Ranges[cursor.Ranges.Count - 1];
    }
    public void Add(string key, string branch, string item, int x, int y, string description, object source = null)
    {
        if (string.IsNullOrEmpty(key)) throw new ArgumentException("A target needs its stable candidate key", nameof(key));
        if (branch != "gather" && branch != "travel") throw new ArgumentException("Unknown expedition branch", nameof(branch));
        if (!targets.ContainsKey(key)) targets.Add(key, new ExpeditionTarget(key, branch, item ?? "", x, y, description ?? key, source));
    }
    public bool Contains(string key) => key != null && targets.ContainsKey(key);
    public ExpeditionTarget Find(string key) => key != null && targets.TryGetValue(key, out var t) ? t : null;
    public bool ShouldPrepare(string key) => key != null && prepared.Contains(key);
    public void Seal(int maxLeaves)
    {
        if (maxLeaves < 2) throw new ArgumentOutOfRangeException(nameof(maxLeaves), "Navigation needs room for two lossless subranges");
        MaxLeaves = maxLeaves;
        entries.Clear(); prepared.Clear();
        if (!Open || Branch == "") return;
        var rows = new List<ExpeditionBrowseEntry>();
        var items = new HashSet<string>(StringComparer.Ordinal);
        var perItem = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var target in targets.Values) if (target.Branch == Branch && !IsHidden(target.Key)) { perItem.TryGetValue(target.Item, out int n); perItem[target.Item] = n + 1; }
        string goalRow = Item.StartsWith(GoalRowPrefix, StringComparison.Ordinal) ? Item.Substring(GoalRowPrefix.Length) : null;
        // A: in the travel branch the targets leading to the goal's items are one row per item at the front ("목표 품목 X 쪽으로
        // 가는 길 N곳"); the gather branch's goal item rows come first too (order only)
        if (Item == "" && Branch == "travel")
            foreach (var kv in GoalWays("travel"))
            {
                var row = new ExpeditionBrowseEntry { Op = "item", Value = GoalRowPrefix + kv.Key, Order = "!" + GoalRowPrefix + kv.Key, Text = GoalRowText(kv.Key, kv.Value) };
                if (range == null || range.Contains(row.Order)) rows.Add(row);
            }
        foreach (var target in targets.Values)
        {
            if (target.Branch != Branch || IsHidden(target.Key)) continue;
            ExpeditionBrowseEntry row;
            if (Item == "")
            {
                if (!items.Add(target.Item)) continue;
                string order = Branch == "gather" && GoalRole(target.Item) != null ? "!" + target.Item : target.Item;
                row = new ExpeditionBrowseEntry { Op = "item", Value = target.Item, Order = order, Text = ItemRowText(Branch, target.Item, perItem[target.Item]) };
            }
            else
            {
                if (goalRow != null ? GoalItemOf(target) != goalRow : target.Item != Item) continue;
                row = new ExpeditionBrowseEntry { Target = target, Order = target.Order, Text = target.Description };
            }
            if (range == null || range.Contains(row.Order)) rows.Add(row);
        }
        rows.Sort((a, b) => StringComparer.Ordinal.Compare(a.Order, b.Order));
        // 검수 작은 것 f: a build seals twice (before the route preparation and in Compose); a level split the first time stays
        // split (its leaves were not prepared), even when known dead ends found in between bring it under maxLeaves
        if (rows.Count > maxLeaves || splitOnce && rows.Count >= 2)
        {
            splitOnce = true;
            perItemNow = perItem;
            int half = rows.Count / 2;
            AddRange(rows, 0, half);
            AddRange(rows, half, rows.Count - half);
            return;
        }
        entries.AddRange(rows);
        foreach (var entry in entries) if (entry.Target != null) prepared.Add(entry.Target.Key);
    }
    // D15 (2026-11-09 2nd run #141: "목록에서 dig 살펴보기"): a kind row in words with its count. The travel branch's kinds
    // are candidate kinds, not items: dig = a walk that mines through walls to a target, explore / travel = a departure.
    public static string ItemWord(string branch, string item)
    {
        if (item != null && item.StartsWith(GoalRowPrefix, StringComparison.Ordinal)) return "목표 " + item.Substring(GoalRowPrefix.Length) + " 쪽으로 가는 길";
        if (branch != "travel") return item;
        switch (item)
        {
            case "dig": return "벽을 캐며 가는 길";
            case "explore": return "탐험 출발";
            case "travel": return "알고 있는 곳으로 이동";
            default: return item;
        }
    }
    public static string ItemRowText(string branch, string item, int count)
        => $"목록에서 {ItemWord(branch, item)} {count}곳 살펴보기{(branch == "travel" && item == "dig" ? "(기억한 광석·상자·보이는 대상 쪽으로 벽을 캐며 가는 이동)" : "")}";

    // A: the goal row of the travel branch
    public string GoalRowText(string item, int count)
    {
        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in targets.Values)
            if (t.Branch == "travel" && !IsHidden(t.Key) && GoalItemOf(t) == item) { string k = KindOf(t); kinds.TryGetValue(k, out int n); kinds[k] = n + 1; }
        var parts = new List<string>(); foreach (var kv in kinds) parts.Add(kv.Key + " " + kv.Value);
        return $"{GoalRole(item) ?? "목표"} {item} 쪽으로 가는 길 {count}곳 살펴보기(벽을 캐며 가는 이동: {string.Join("·", parts)}; 길 없음으로 확인된 곳은 뺌)";
    }
    public const int SummaryKinds = 3;
    // A: what a range holds — its goal targets and its kinds by count (most first, at most SummaryKinds named)
    public string RangeSummary(List<ExpeditionBrowseEntry> rows, int start, int count)
    {
        var kinds = new Dictionary<string, int>(StringComparer.Ordinal); int goalTargets = 0;
        for (int i = start; i < start + count; i++)
        {
            var r = rows[i];
            if (r.Target != null)
            {
                string k = KindOf(r.Target); kinds.TryGetValue(k, out int n); kinds[k] = n + 1;
                if (GoalItemOf(r.Target) != null) goalTargets++;
            }
            else
            {
                // 검수 작은 것 i: an item row counts its targets, not itself
                int many = 1;
                if (r.Value != null && r.Value.StartsWith(GoalRowPrefix, StringComparison.Ordinal)) { GoalWays("travel").TryGetValue(r.Value.Substring(GoalRowPrefix.Length), out many); goalTargets += many; }
                else { if (r.Value != null) perItemNow.TryGetValue(r.Value, out many); if (GoalRole(r.Value) != null) goalTargets += many; }
                string k = ItemWord(Branch, r.Value); kinds.TryGetValue(k, out int n); kinds[k] = n + Math.Max(1, many);
            }
        }
        var sorted = new List<KeyValuePair<string, int>>(kinds);
        sorted.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : StringComparer.Ordinal.Compare(a.Key, b.Key));
        var named = new List<string>();
        for (int i = 0; i < sorted.Count && i < SummaryKinds; i++) named.Add(sorted[i].Key + " " + sorted[i].Value);
        string more = sorted.Count > SummaryKinds ? $" 외 {sorted.Count - SummaryKinds}종" : "";
        string goalPart = goal.Count == 0 ? "" : $"목표 대상 {goalTargets}개, ";
        return $"그 안: {goalPart}{string.Join("·", named)}{more}";
    }
    private void AddRange(List<ExpeditionBrowseEntry> rows, int start, int count)
    {
        var first = rows[start]; var last = rows[start + count - 1];
        string firstName = first.Target == null ? ItemWord(Branch, first.Value) : $"({first.Target.X},{first.Target.Y})";
        string lastName = last.Target == null ? ItemWord(Branch, last.Value) : $"({last.Target.X},{last.Target.Y})";
        entries.Add(new ExpeditionBrowseEntry { Op = "range", Lower = first.Order, Upper = last.Order,
            Value = first.Order.Length + ":" + first.Order + last.Order,
            Text = $"{firstName}부터 {lastName}까지 대상 {count}개 펼치기 — {RangeSummary(rows, start, count)}. 현재 관측 목록 범위, 실행 조건은 선택한 대상에서 확인" });
    }
}

// 사실 수정 2026-11-09 (재실기 #333·#342·#468·#470): the resume choice repeated the suspended choice's own description,
// written when that choice was built (e.g. "시설로 가기 — … 화면 밖 … 아는 길 38칸" while the AI stood 2 tiles from the
// furnace, which the live options showed). The text now says how old that description is, and a walk whose stand tile
// the AI already reached is not offered again (the live options at the target say the state now). 검수 고칠 것-1: the age
// counts from when the original work was chosen (its description is from then), kept across a resume.
// Structured resume target carrying only typed fields (no stale candidate wording).
public sealed class ResumeTarget
{
    public string Kind = "";
    public string Key = "";
    public string Label = "";
    public string Item = "";
    public bool HasTile;
    public int X;
    public int Y;
    public bool DigWall;
    public int Count;
    public float ChosenAt;
}

public static class ExpeditionResumeText
{
    public const float ArrivedTiles = 1.5f;
    public static string Desc(ResumeTarget target, WayValue? way, float ageSec)
    {
        if (target == null) return "";
        string where = target.HasTile ? $" @({target.X},{target.Y})" : "";
        string wayPart = way.HasValue ? ", 지금 기준 " + WayWords.Describe(way.Value) : target.HasTile ? ", 지금 길 모름" : "";
        return $"원작업 재개 — {target.Label}{where} ({Age(ageSec)} 전 보류{wayPart}). 이미 처리한 대상은 실제 상태를 다시 확인. 원래 부탁·누적량 유지.";
    }
    public static bool WalkArrived(string kind, bool digWall, int tx, int ty, float px, float py)
    {
        if (kind != "dig" || digWall) return false;
        float dx = tx - px, dy = ty - py;
        return Math.Sqrt(dx * dx + dy * dy) <= ArrivedTiles;
    }
    static string Age(float s) { long n = (long)Math.Max(0, Math.Round(s)); return n < 60 ? $"{n}초" : $"{n / 60}분 {n % 60}초"; }
}

// 선택지 사실 결함 ②③⑧ (2026-11-10, 진단 work/2026-11/2026-11-10-선택지사실-진단/diagnosis.md 결함 2·5·7·9): the
// expedition line and the goal line say when a fact was true and what a count counts.
public static class ExpeditionReportText
{
    // the closing sentences after the field observation of the action model's expedition line (AIExpedition.PromptReport)
    public const string Close = ". 채집은 목표량에 닿아도 가까이 남은 대상이 있고 가방·체력·음식이 넉넉하면 프로그램이 이어 캐다가 멈출 조건이 생기면 이 단계를 완료함(max_count나 원래 부탁의 명시 상한이 걸린 단계는 목표량에서 완료). 가는 길 가까이의 다른 광석 챙기기와 위험할 때 물러나기·먹기도 프로그램 규칙이 함. 귀환·다른 곁일·더 캐기·멈추기는 네가 계획과 정기 점검(step.count·step.stop·extra)으로 정함. 원래 부탁·급함·가방·위험·누적 지연을 함께 고려. 도착은 보관/제작/부탁 완료와 별개.";
    static string Age(float s) { long n = (long)Math.Max(0, Math.Round(s)); return n < 60 ? $"{n}초" : $"{n / 60}분 {n % 60}초"; }
    // ② the upper LLM's last reason: its age, and when the step changed since, the step it was given for
    public static string Guidance(string why, float ageSec, bool sameStep, string thenStep)
    {
        if (string.IsNullOrEmpty(why)) return "";
        return sameStep ? $"({Age(ageSec)} 전 상위 판단, 수치는 그때 기준) {why}"
            : $"({Age(ageSec)} 전 앞 단계 '{thenStep}' 때의 상위 판단 — 지금 단계 아님, 수치는 그때 기준) {why}";
    }
    public static string Resume(ResumeTarget target, WayValue? way, float ageSec)
    {
        if (target == null) return "현재 작업 맥락 유지";
        string where = target.HasTile ? $" @({target.X},{target.Y})" : "";
        string wayPart = way.HasValue ? ", 지금 기준 " + WayWords.Describe(way.Value) : target.HasTile ? ", 지금 길 모름" : "";
        return $"{target.Label}{where} ({Age(ageSec)} 전 보류{wayPart})";
    }
    // ③ the goal's count: what it counts (since this step started), with the bag then and now; a step set again for the same
    // goal counts from zero again
    public static string Progress(long got, int count, int bagAtStart, int bagNow, bool restarted)
        => $"이 단계 시작 뒤 확보 {got}/{count}(시작 때 가진 수 {bagAtStart}, 지금 {bagNow})" + (restarted ? " — 같은 목표를 다시 시작한 단계라 앞 단계 확보분은 세지 않음" : "");
    // ③ the work records: the current step first ("지금:"), the finished ones only by their count
    public static string Work(string currentText, IList<(string goal, long acquired, int count)> earlier)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(currentText)) parts.Add("지금: " + currentText);
        foreach (var e in earlier) parts.Add($"지난 단계 {e.goal}: 확보 {e.acquired}/{e.count}");
        return string.Join(" / ", parts);
    }
}

// 선택지 사실 결함 ④ (2026-11-10, melee #251): a resource seen while walking became the decision reason, but at the
// decision it was off the screen and in no choice. The reason says so for each sighting no longer in view.
public static class TravelSightingText
{
    static readonly System.Text.RegularExpressions.Regex At = new System.Text.RegularExpressions.Regex(@"새로 보인 관련 자원 (\S+?)\([^)]*\) @(-?\d+),(-?\d+)");
    public static string Note(string reason, Func<int, int, bool> inView)
    {
        if (string.IsNullOrEmpty(reason) || inView == null) return reason;
        return At.Replace(reason, m => int.TryParse(m.Groups[2].Value, out int x) && int.TryParse(m.Groups[3].Value, out int y) && !inView(x, y)
            ? m.Value + $"(지금은 화면 밖이라 선택지 없음 — 본 곳 @{x},{y})" : m.Value);
    }
}
