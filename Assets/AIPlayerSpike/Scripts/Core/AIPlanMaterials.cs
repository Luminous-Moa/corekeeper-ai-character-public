// AIPlanMaterials — P1 (a plan walked once on a virtual bag) and P2 (preparation steps put in) (실행층 정비 ① 설계 5-1 · 5-2,
// 커밋 5). Unity-free (core-tests P1). Facts for the upper LLM and the preparation the user decided (decision 2): a plan that
// cannot be filled is taken all the same (사용자 결정 11-12) — nothing here refuses, cuts or rewrites the answer's steps; P2
// only puts preparation steps in (take, smelt put + take) before the step that lacks.
//
// Two values per item (goalcount, AIGoalCount.Have, 개정 2·3): the material count (the whole bag buffer + the chests beside
// the step's station: Have.Material = AICraft.MaterialCount's range) and the completion total of a total step (Have.Total:
// the bag without worn gear, broken things and the cursor slot; chests only with goalcount-chests.on — not yet).
// The walk (5-1 걷는 법): gather +NeedToAdd (total) or +count (more); craft N calls of the real recipe (estimated without the
// station), the bag first then the station's chests; smelt put −material (bag, then the station's chests), +count in the
// station; smelt take moves the station's share to the bag; take moves from a chest; recover_grave adds the grave's list;
// give / drop / place −count from the bag only; store −count / all / down to keep. Never below 0: a short step does what it can
// (its direct shortage); what a later step lacks because an earlier one made less is a chained shortage, not summed again.
// 공용생활 (share-design-craft-review R3 · R4 · R7 · R8, design.md 10절 1~4): the walk is the one count of what a plan draws
// from shared stock — every draw from the chests beside a station, a station's share or a chest is recorded per step
// (PlanWalkResult.ShareWalk: AIShare derives the claims from it, its LaterDraw is 'my later steps' share', R4), and an item
// another member holds (PlanWorld.ShareHeld) is drawn no further than the walk's budget (PlanWorld.Share, copied per walk:
// what I may use there now — chests, Now — or with what is still coming — a station take, Station). What this plan's own put
// added to a station is mine: taken first, outside the budget, recorded planAdded. The bag less what I owe others (Owed).
// Without a budget (no share, or no other member holds the item) every count is as before.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public sealed class PlanCraftCost { public List<(string item, int amount)> Costs = new List<(string, int)>(); public int OutPerCall = 1; public bool Estimated; }
public sealed class PlanSmeltCost { public string Station = "", Input = ""; public int Per = 1; public float Seconds; }
// K3 실기 결함 2 (k3n-noore t=1178.4): the real recipe of an item at a named station as last read there (AICraft.StepRecipe with the station
// in view). Away from it (27 tiles off after a K3 trip, the anvil out of view) the walk read only an estimate (레시피 추정) and P2 / C5 fill
// no estimated row (Fill: !d.Estimated), so the blocked craft found 'no way to fill' with the ore in the bag and the furnace known. A
// station's recipe does not change: the one read there stands for it (until the character's state is reset). Named stations only.
public sealed class PlanRecipeSeen
{
    public const int Max = 256;
    readonly Dictionary<string, PlanCraftCost> _seen = new Dictionary<string, PlanCraftCost>(StringComparer.Ordinal);
    public int Count => _seen.Count;
    static bool Named(string where) => !string.IsNullOrEmpty(where) && where.StartsWith("station:", StringComparison.Ordinal);
    static PlanCraftCost Copy(PlanCraftCost c) { var r = new PlanCraftCost { OutPerCall = c.OutPerCall }; r.Costs.AddRange(c.Costs); return r; }
    // a recipe read for real at where (an estimate, an empty one or no named station: nothing kept)
    public void Note(string item, string where, PlanCraftCost read)
    {
        if (read == null || read.Estimated || read.Costs.Count == 0 || string.IsNullOrEmpty(item) || !Named(where)) return;
        string k = item + "|" + where;
        if (_seen.Count >= Max && !_seen.ContainsKey(k)) _seen.Clear();
        _seen[k] = Copy(read);
    }
    // the recipe last read there (a copy, not estimated), or null
    public PlanCraftCost Recall(string item, string where) => !string.IsNullOrEmpty(item) && Named(where) && _seen.TryGetValue(item + "|" + where, out var c) ? Copy(c) : null;
    public void Clear() => _seen.Clear();
}
public sealed class PlanChest { public string Key = ""; public int X, Y; public Dictionary<string, int> Items = new Dictionary<string, int>(StringComparer.Ordinal); }
// the draw source of the part of the chests beside a station that is no shared place (impl-5-share-review S1): recorded with no
// place (StepTake counts it; AIShare.InSharedPlace makes no claim of it)
public static class PlanDrawSource { public const string Outside = "outside"; }

// What the world holds for one walk (the brain fills it; tests build it by hand).
public sealed class PlanWorld
{
    public Dictionary<string, int> BagMaterial = new Dictionary<string, int>(StringComparer.Ordinal);   // Have(...).Material without chests: the whole bag buffer
    public Dictionary<string, int> BagTotal = new Dictionary<string, int>(StringComparer.Ordinal);      // Have(...).Total: the completion total
    public Dictionary<string, int> NearStation = new Dictionary<string, int>(StringComparer.Ordinal);   // "station|item": the chests beside that station (the button's)
    public List<PlanChest> Chests = new List<PlanChest>();                                              // known chests (memory of opened ones), for take and P2
    public Dictionary<string, int> StationShare = new Dictionary<string, int>(StringComparer.Ordinal);  // "station|output": out now + still to come
    public Dictionary<string, float> StationLeft = new Dictionary<string, float>(StringComparer.Ordinal); // "station|output": seconds until all out
    public Func<string, string, PlanCraftCost> Craft = (item, where) => null;      // the recipe (null: unknown)
    public Func<string, string, PlanSmeltCost> Smelt = (output, where) => null;    // the smelt recipe at that station (where null: the nearest known station that makes it)
    public Func<string, Dictionary<string, int>> Grave = where => null;           // recover_grave: the grave's lost list
    public Func<string, bool> Host = _ => false;                                    // count_is default (true: a host /ai goal's default more) — plan steps are the upper LLM's
    public float ChestRange = 10f;                                                  // AICraft.CraftChestRange
    // 공용생활 (R7 · R3): what I may draw of shared stock (null: no limit, as before), the items another member holds (only
    // those are limited), and what of my bag is owed to others (left out of the bag)
    public ShareBudget Share;
    public Func<string, bool> ShareHeld = _ => false;
    public Dictionary<string, int> Owed = new Dictionary<string, int>(StringComparer.Ordinal);
    // impl-5-share-review S1 (공용 커밋 7: AIShare.NearShared · InSharedPlace): the shares are only in the shared base's board-known
    // places. NearShared(item, station, near): how many of the near units beside that station lie in such chests (null: all of
    // them, as before); SharedPlace("chest:x,y" | station key): a shared place (null: every place). The rest is always usable.
    public Func<string, string, int, int> NearShared;
    public Func<string, bool> SharedPlace;
    // 실기 craftbase-1 s7 (chest:-32,30 'no route'): a chest the executor knows a way to (null: every chest) — P2 / C5 put a take
    // only from such a chest; one with the item and no way is said (PlanFillResult.NoRoute)
    public Func<PlanChest, bool> ChestRoute;
    // 기지 자원 원칙 ③-2 (나) (검수 live-k5/review-fix.md 중-3): the base id of the base stock table chest at (x, y) whose contents are
    // known (null: none — a member's memory chest, outside the bases; the field null: basestock.off). A take naming such a chest goes
    // on to the other table chests of that base once the named one gives no more (AIBaseStockTake, as the executor's ChestWhere)
    public Func<int, int, string> TableBase;
}

public sealed class PlanShortRow
{
    public int Step; public string StepText = "", Item = "";
    public int Need, Have, Missing;
    public string HaveText = "";
    public bool Chained; public int FromStep = -1;
    public string More = "";       // a more step: "이 단계에서 더 만들 수 n — 가방에 이미 m"
    public bool Estimated;         // the craft's recipe is an estimate (station out of view): said, never filled by P2 (검수 반영 15)
}

public sealed class PlanWalkResult
{
    public readonly List<PlanShortRow> Direct = new List<PlanShortRow>(), Chained = new List<PlanShortRow>();
    public readonly SortedDictionary<string, int> DirectByItem = new SortedDictionary<string, int>(StringComparer.Ordinal);
    public readonly List<int> NotAllButEnough = new List<int>();   // a short step whose shortage does not reach a later step
    public readonly SortedDictionary<string, string> SmeltNote = new SortedDictionary<string, string>(StringComparer.Ordinal);  // short smelt outputs: "제련 가능 n(광석 m, …)"
    public int FirstShort = -1;
    public bool Short => Direct.Count > 0 || Chained.Count > 0;
    // 공용생활 (R7 · R8 · R4): the draws from shared stock per step (plan step numbers), what the walked steps take from the bag
    // (LaterBagUse) and the items a step of unknown cost may use; the budget left after the walk (Fill fills from it)
    public readonly ShareWalk ShareWalk = new ShareWalk();
    public ShareBudget ShareLeft;
    // impl-5-share-review S2 (C): each station's share ("station|output") left after the walked steps' own takes — what P2 may still take
    public readonly Dictionary<string, int> StationRest = new Dictionary<string, int>(StringComparer.Ordinal);
}

public sealed class PlanFillResult
{
    public PlanWalkResult Before, After;
    public readonly List<(PlanStep before, List<PlanStep> steps, string why)> Inserts = new List<(PlanStep, List<PlanStep>, string)>();
    public List<PlanStep> Steps;                                   // the plan with the inserted steps (the answer's own objects kept)
    public readonly HashSet<string> ShortRaw = new HashSet<string>(StringComparer.Ordinal);   // raw materials it lacks (the idle work's ore first)
    public readonly List<string> NoRoute = new List<string>();   // 실기 craftbase-1 s7: "상자 (x,y) 길 없음 — Wood 4" (a chest with the item and no known way: no take put in)
    public bool Inserted => Inserts.Count > 0;
}

public static class AIPlanMaterials
{
    public const int MaxInserts = 6;
    static string Key(string a, string b) => (a ?? "") + "|" + (b ?? "");
    static int Get(Dictionary<string, int> d, string k) => d != null && k != null && d.TryGetValue(k, out int n) ? n : 0;
    static void Add(Dictionary<string, int> d, string k, int n) { if (k == null) return; d[k] = Math.Max(0, Get(d, k) + n); }
    public static bool StationTile(string where, out int x, out int y)
    {
        x = y = 0;
        if (string.IsNullOrEmpty(where)) return false;
        int at = where.IndexOf('@'); if (at < 0) return false;
        var p = where.Substring(at + 1).Split(',');
        return p.Length == 2 && int.TryParse(p[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out x) && int.TryParse(p[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out y);
    }
    static bool Far(PlanChest c, string station, float range)
        => !StationTile(station, out int x, out int y) || Math.Sqrt((c.X - x) * (double)(c.X - x) + (c.Y - y) * (double)(c.Y - y)) > range;
    static bool IsTotal(PlanStep s, PlanWorld w) => AIGoalCount.Resolve(s.CountIs, w.Host(s.Do)) == AIGoalCount.Total;

    // ---- P1: the walk. stepBase: the plan step number of steps[0] (the share walk walks the plan from the running step)
    public static PlanWalkResult Walk(IList<PlanStep> steps, PlanWorld w, int stepBase = 0)
    {
        var res = new PlanWalkResult();
        var bag = new Dictionary<string, int>(w.BagMaterial, StringComparer.Ordinal);
        var off = new Dictionary<string, int>(StringComparer.Ordinal);   // worn gear, broken, cursor: in the buffer, not in the total
        foreach (var kv in w.BagMaterial) off[kv.Key] = Math.Max(0, kv.Value - Get(w.BagTotal, kv.Key));
        if (w.Owed != null) foreach (var kv in w.Owed) if (kv.Value > 0 && bag.ContainsKey(kv.Key)) bag[kv.Key] = Math.Max(0, bag[kv.Key] - kv.Value);   // 공용생활 R3 3: what I owe is not mine to use
        var near = new Dictionary<string, int>(w.NearStation, StringComparer.Ordinal);
        var share = new Dictionary<string, int>(w.StationShare, StringComparer.Ordinal);
        var added = new Dictionary<string, int>(StringComparer.Ordinal);   // 공용생활 R7: what this plan's own puts added to a station (mine, outside the budget)
        var budget = w.Share?.Copy(); res.ShareLeft = budget;
        var sw = res.ShareWalk;
        bool Held(string it) => budget != null && it != null && w.ShareHeld != null && w.ShareHeld(it);
        bool Shared(string place) => w.SharedPlace == null || place != null && w.SharedPlace(place);
        // K1: a station take is bounded by that station's pocket too (station: the station key; null for chests)
        int Avail(string it, int n, ShareSource from, string station = null) => Held(it) ? Math.Min(Math.Max(0, n), station != null ? budget.Left(it, from, station) : budget.Left(it, from)) : Math.Max(0, n);
        void Drew(int i, string it, int n, string src, string where, ShareSource from, bool planAdded = false, bool limited = true, string station = null)
        { if (n <= 0) return; if (!planAdded && limited && Held(it)) { if (station != null) budget.Take(it, n, from, station); else budget.Take(it, n, from); } sw.Add(stepBase + i, it, n, src, where, planAdded); }
        // S1: the chests beside a station — the part outside the shared places (NearShared) is always usable and used first
        var nearOut = new Dictionary<string, int>(StringComparer.Ordinal);
        int OutNear(string where, string it)
        {
            string k = Key(where, it); int n = Get(near, k);
            if (!nearOut.TryGetValue(k, out int o)) { o = w.NearShared == null || n <= 0 ? 0 : Math.Max(0, n - Math.Min(n, Math.Max(0, w.NearShared(it, where, n)))); nearOut[k] = o; }
            return Math.Min(o, n);
        }
        int NearAvail(string where, string it) { int n = Get(near, Key(where, it)), o = OutNear(where, it); return o + Avail(it, n - o, ShareSource.Now); }
        int NearDraw(int i, string where, string it, int want)
        {
            int o = OutNear(where, it); int t = TakeNear(where, it, want); if (t <= 0) return 0;
            int fromOut = Math.Min(t, o); nearOut[Key(where, it)] = o - fromOut;
            Drew(i, it, fromOut, PlanDrawSource.Outside, "", ShareSource.Now, limited: false);
            Drew(i, it, t - fromOut, ShareDraw.Near, where ?? "", ShareSource.Now);
            return t;
        }
        void BagUse(string it, int n) { if (n > 0 && it != null) sw.LaterBagUse[it] = (sw.LaterBagUse.TryGetValue(it, out int u) ? u : 0) + n; }
        string HeldText(string it, int raw, int avail) => raw > avail ? $"(그중 남의 계획 몫 {raw - avail})" : "";
        var chests = new List<PlanChest>();
        foreach (var c in w.Chests) chests.Add(new PlanChest { Key = c.Key, X = c.X, Y = c.Y, Items = new Dictionary<string, int>(c.Items, StringComparer.Ordinal) });
        var deficit = new Dictionary<string, int>(StringComparer.Ordinal); var deficitFrom = new Dictionary<string, int>(StringComparer.Ordinal);
        int Total(string item) => Math.Max(0, Get(bag, item) - Get(off, item));
        bool est = false;
        void Short(int i, PlanStep s, string item, int need, int have, string haveText, string more = "")
        {
            int missing = Math.Max(0, need - have); if (missing <= 0) return;
            int chained = Math.Min(missing, Get(deficit, item));
            if (chained > 0) res.Chained.Add(new PlanShortRow { Step = i, StepText = s.Text, Item = item, Need = need, Have = have, Missing = chained, Chained = true, FromStep = deficitFrom.TryGetValue(item, out int f) ? f : -1, HaveText = haveText });
            if (missing - chained > 0)
            {
                res.Direct.Add(new PlanShortRow { Step = i, StepText = s.Text, Item = item, Need = need, Have = have, Missing = missing - chained, HaveText = haveText, More = more, Estimated = est });
                res.DirectByItem[item] = (res.DirectByItem.TryGetValue(item, out int n) ? n : 0) + missing - chained;
            }
            if (res.FirstShort < 0) res.FirstShort = i;
        }
        void Less(int i, string item, int n) { if (n <= 0 || item == null) return; deficit[item] = Get(deficit, item) + n; deficitFrom[item] = i; }
        int TakeNear(string station, string item, int n) { string k = Key(station, item); int t = Math.Min(n, Get(near, k)); Add(near, k, -t); return t; }

        for (int i = 0; i < steps.Count; i++)
        {
            var s = steps[i]; if (s == null) continue;
            string item = string.IsNullOrEmpty(s.Item) || s.Item == "null" ? null : s.Item;
            switch (s.Do)
            {
                case "gather":
                    if (item == null) break;
                    Add(bag, item, IsTotal(s, w) ? AIGoalCount.NeedToAdd(AIGoalCount.Total, s.Count, Total(item), 0) : Math.Max(0, s.Count));
                    break;
                case "craft":
                {
                    if (item == null) break;
                    var cost = w.Craft(item, s.Where); if (cost == null || cost.Costs.Count == 0) break;
                    est = cost.Estimated;
                    bool total = IsTotal(s, w);
                    int n = total ? AIGoalCount.NeedToAdd(AIGoalCount.Total, s.Count, Total(item), 0) : Math.Max(0, s.Count);
                    if (n <= 0) break;
                    int per = Math.Max(1, cost.OutPerCall), calls = (n + per - 1) / per, can = calls;
                    foreach (var c in cost.Costs) can = Math.Min(can, c.amount <= 0 ? calls : (Get(bag, c.item) + NearAvail(s.Where, c.item)) / c.amount);
                    can = Math.Max(0, can);
                    foreach (var c in cost.Costs)
                    {
                        int need = calls * c.amount, inBag = Get(bag, c.item), rawNear = Get(near, Key(s.Where, c.item)), byStation = NearAvail(s.Where, c.item);
                        if (inBag + byStation < need)
                            Short(i, s, c.item, need, inBag + byStation, $"가방 {inBag}, 제작대 곁 상자 {rawNear}{HeldText(c.item, rawNear, byStation)}{(StationShareText(share, added, c.item) is string st && st != "" ? ", " + st : "")}{(cost.Estimated ? ", 레시피 추정" : "")}",
                                total ? "" : $"이 단계에서 더 만들 수 {n} — 가방에 이미 {Total(item)}");
                        int use = can * c.amount, fromBag = Math.Min(use, inBag);
                        Add(bag, c.item, -fromBag); BagUse(c.item, fromBag);
                        NearDraw(i, s.Where, c.item, use - fromBag);
                    }
                    est = false;
                    int made = Math.Min(n, can * per);
                    Add(bag, item, made); Less(i, item, n - made);
                    break;
                }
                case "smelt":
                {
                    if (item == null) break;
                    var sc = w.Smelt(item, s.Where); if (sc == null) break;
                    string station = string.IsNullOrEmpty(s.Where) ? sc.Station : s.Where;
                    string sk = Key(station, item);
                    if (s.Mode == "put")
                    {
                        int per = Math.Max(1, sc.Per), want = Math.Max(0, s.Count), inBag = Get(bag, sc.Input), rawNear = Get(near, Key(station, sc.Input)), byStation = NearAvail(station, sc.Input);
                        int can = Math.Min(want, (inBag + byStation) / per);
                        if (can < want) Short(i, s, sc.Input, want * per, inBag + byStation, $"가방 {inBag}, 시설 곁 상자 {rawNear}{HeldText(sc.Input, rawNear, byStation)}");
                        int use = can * per, fromBag = Math.Min(use, inBag);
                        Add(bag, sc.Input, -fromBag); BagUse(sc.Input, fromBag);
                        NearDraw(i, station, sc.Input, use - fromBag);
                        Add(added, sk, can); Less(i, item, want - can);
                    }
                    else if (s.Mode == "take")
                    {
                        // 공용생활 R7: what this plan's own put added comes first (mine, planAdded), then what was there (the budget's station pocket)
                        bool shared = Shared(station);   // S1: a station outside the shared base is no shared place (as before there)
                        int mineAdded = Get(added, sk), raw = Get(share, sk), orig = shared ? Avail(item, raw, ShareSource.Station, station) : raw, have = mineAdded + orig;
                        int fromAdded = s.Count > 0 ? Math.Min(s.Count, mineAdded) : mineAdded;
                        int fromOrig = s.Count > 0 ? Math.Min(s.Count - fromAdded, orig) : orig;
                        int moved = fromAdded + fromOrig;
                        if (s.Count > 0 && moved < s.Count) Short(i, s, item, s.Count, have, $"시설 안 {mineAdded + raw}{HeldText(item, raw, orig)}");
                        Add(added, sk, -fromAdded); Add(share, sk, -fromOrig); Add(bag, item, moved);
                        Drew(i, item, fromAdded, ShareDraw.Station, station, ShareSource.Station, true); Drew(i, item, fromOrig, ShareDraw.Station, station, ShareSource.Station, limited: shared, station: station);
                    }
                    break;
                }
                case "take":
                {
                    if (item == null) break;
                    int want = Math.Max(1, s.Count), got = 0; var noRoute = new List<string>();
                    // K5 결함 1d: a where of the team.base / places form "chest:<ID>@x,y" names the chest "x,y" too (the executor's goal
                    // the same, AIInventoryRules.ChestWhere)
                    string named = !string.IsNullOrEmpty(s.Where) && s.Where.StartsWith("chest:", StringComparison.Ordinal) ? AIInventoryRules.ChestWhere(s.Where) : null;
                    int namedLeft = 0;   // what the named chest could still give after the walk's take there (its way and share)
                    void From(PlanChest c)
                    {
                        if (w.ChestRoute != null && Get(c.Items, item) > 0 && !w.ChestRoute(c)) { noRoute.Add($"상자 ({c.X},{c.Y}) 길 없음 — {item} {Get(c.Items, item)}"); return; }   // 실기 s7: the executor cannot go there
                        bool sharedChest = Shared("chest:" + c.Key);
                        int can = sharedChest ? Avail(item, Get(c.Items, item), ShareSource.Now) : Get(c.Items, item);
                        int t = Math.Min(want - got, can); Add(c.Items, item, -t); got += t;
                        if ("chest:" + c.Key == named) namedLeft = can - t;
                        Drew(i, item, t, ShareDraw.Chest, "chest:" + c.Key, ShareSource.Now, limited: sharedChest);
                    }
                    foreach (var c in chests)
                    {
                        if (got >= want) break;
                        if (named != null && named != "chest:" + c.Key) continue;
                        From(c);
                    }
                    // 기지 자원 원칙 ③-2 (나) (검수 review-fix 중-3): a take naming a base stock table chest goes on, once the named chest gives no
                    // more (none left, another member's share, no way), to the other table chests of that base — the executor's rule
                    // (AIBaseStockTake), so the walk tells the upper LLM no shortage the executor fills
                    string namedBase = named != null && got < want && w.TableBase != null && AIPlanCode.TileOf(named, out int nx, out int ny) ? w.TableBase(nx, ny) : null;
                    if (AIBaseStockTake.NamedSpent(w.TableBase != null, true, namedBase != null, namedBase != null, namedLeft))
                        foreach (var c in chests)
                        {
                            if (got >= want) break;
                            string cb = "chest:" + c.Key == named ? null : w.TableBase(c.X, c.Y);
                            if (AIBaseStockTake.OnwardTake(true, cb != null, cb == namedBase)) From(c);
                        }
                    if (got < want) Short(i, s, item, want, got, noRoute.Count > 0 ? "아는 상자; " + string.Join("; ", noRoute) : "아는 상자");
                    Add(bag, item, got); Less(i, item, want - got);
                    break;
                }
                case "recover_grave":
                {
                    var lost = w.Grave(s.Where);
                    if (lost != null) foreach (var kv in lost) Add(bag, kv.Key, kv.Value);
                    break;
                }
                case "give": case "drop": case "place":
                {
                    if (item == null) break;
                    int want = Math.Max(1, s.Count), have = Get(bag, item), use = Math.Min(want, have);
                    if (use < want) Short(i, s, item, want, have, $"가방 {have}");
                    Add(bag, item, -use); BagUse(item, use);
                    break;
                }
                case "cook": case "maintain":
                    if (item != null) sw.UnknownNeed.Add(item);   // 공용생활 I5: a step of unknown cost may use it — kept out of the tidy
                    break;
                case "store":
                {
                    if (item == null) break;
                    int have = Get(bag, item);
                    int left = s.Keep >= 0 ? Math.Min(have, s.Keep) : s.Count > 0 ? Math.Max(0, have - s.Count) : 0;
                    Add(bag, item, left - have);
                    break;
                }
            }
        }
        foreach (var kv in share) res.StationRest[kv.Key] = kv.Value;   // S2 (C): what each station still holds after the plan's own takes
        // a short step whose shortage does not reach a later step: "k단계는 다 못 함, 뒤 단계 재료는 충분" (개정 4)
        foreach (var d in res.Direct)
            if (!res.Chained.Exists(c => c.FromStep == d.Step) && !res.NotAllButEnough.Contains(d.Step) && d.Step < steps.Count - 1) res.NotAllButEnough.Add(d.Step);
        // what smelting could fill of a short result (the facts "제련 가능 n(광석 m, …)")
        foreach (var kv in res.DirectByItem)
        {
            var sc = w.Smelt(kv.Key, null); if (sc == null) continue;
            int raw = Get(w.BagMaterial, sc.Input) + Get(w.NearStation, Key(sc.Station, sc.Input)), shareNow = Get(w.StationShare, Key(sc.Station, kv.Key));
            res.SmeltNote[kv.Key] = $"제련 가능 {raw / Math.Max(1, sc.Per)}({sc.Input} {raw}{(shareNow > 0 ? $", 시설 안 {kv.Key} {shareNow}" : "")})";
        }
        return res;
    }

    static string StationShareText(Dictionary<string, int> share, Dictionary<string, int> added, string item)
    {
        int n = 0; foreach (var kv in share) if (kv.Key.EndsWith("|" + item, StringComparison.Ordinal)) n += kv.Value;
        if (added != null) foreach (var kv in added) if (kv.Key.EndsWith("|" + item, StringComparison.Ordinal)) n += kv.Value;
        return n > 0 ? $"시설 안 {n}" : "";
    }

    // ---- P2: preparation steps before the step that lacks (5-2). Each round walks the plan with the steps put in so far and
    // fills the first shortage that has a way: a result still in a station → smelt take; a smeltable result whose material is
    // at hand → smelt put + take; a far chest (out of the station's range, or any chest for give / drop / place) → take. A
    // shortage that can be filled only in part is filled as far as it goes; what stays short is said by the walk after.
    // only (impl-5-share-review G7): fill only the rows of that item (R5: the empty take's result), null: any
    public static PlanFillResult Fill(IList<PlanStep> steps, PlanWorld w, int from = 0, int stepBase = 0, string only = null)
    {
        var r = new PlanFillResult { Steps = new List<PlanStep>(steps) };
        r.Before = Walk(r.Steps, w, stepBase);
        var tried = new HashSet<string>(StringComparer.Ordinal);
        // 검수 반영 11: what earlier inserts already use of the material at hand (the station's share: the walk's StationRest, S2)
        var usedRaw = new Dictionary<string, int>(StringComparer.Ordinal);
        var noRoute = new HashSet<string>(StringComparer.Ordinal);
        for (int round = 0; round < MaxInserts; round++)
        {
            var walk = Walk(r.Steps, w, stepBase);
            var fb = walk.ShareLeft;   // 공용생활 R7: what is left of the budget after this walk — the inserts draw no more of an item another holds
            bool Lim(string it) => fb != null && w.ShareHeld != null && w.ShareHeld(it);
            bool Shared(string place) => w.SharedPlace == null || place != null && w.SharedPlace(place);
            PlanShortRow row = null;
            foreach (var d in walk.Direct) if (d.Step >= from && !d.Estimated && (only == null || d.Item == only) && !tried.Contains(d.Item + "|" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(r.Steps[d.Step]))) { row = d; break; }
            if (row == null) break;
            var at = r.Steps[row.Step];
            tried.Add(row.Item + "|" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(at));
            var prep = new List<PlanStep>(); string why = "";
            string station = at.Do == "smelt" ? (string.IsNullOrEmpty(at.Where) ? w.Smelt(at.Item, null)?.Station : at.Where) : at.Where;
            bool anyChest = at.Do == "give" || at.Do == "drop" || at.Do == "place";
            int need = row.Missing;
            // a smeltable result: what is in a station first, then put + take with the material at hand
            var sc = at.Do == "smelt" ? null : w.Smelt(row.Item, null);
            if (sc != null)
            {
                // impl-5-share-review S2 (C, 1003.4 · 1040.7): what the station still holds after this plan's own takes (earlier inserts
                // included) — not its share at the start; K1: no more than that station's pocket when another holds the item
                string stKey = Key(sc.Station, row.Item);
                int inStation = Math.Max(0, walk.StationRest.TryGetValue(stKey, out int rest) ? rest : Get(w.StationShare, stKey));
                bool stShared = Shared(sc.Station);
                if (Lim(row.Item) && stShared) inStation = Math.Min(inStation, fb.Left(row.Item, ShareSource.Station, sc.Station));
                if (inStation > 0)
                {
                    int k = Math.Min(need, inStation);
                    prep.Add(new PlanStep("smelt", row.Item, k, sc.Station, mode: "take")); need -= k;
                    if (Lim(row.Item) && stShared) fb.Take(row.Item, k, ShareSource.Station, sc.Station);
                    float left = w.StationLeft.TryGetValue(Key(sc.Station, row.Item), out float l) ? l : 0f;
                    why = $"시설 안 {inStation}개{(left > 0f ? $", 약 {left:F0}초 뒤 다 나옴" : "")}";
                }
                if (need > 0)
                {
                    // S1: the near units outside the shared places are always usable; only the shared ones are bounded
                    int nearAll = Get(w.NearStation, Key(sc.Station, sc.Input)), nearOut = w.NearShared == null || nearAll <= 0 ? 0 : Math.Max(0, nearAll - Math.Min(nearAll, Math.Max(0, w.NearShared(sc.Input, sc.Station, nearAll))));
                    int nearIn = nearAll; if (Lim(sc.Input)) nearIn = nearOut + Math.Min(nearAll - nearOut, fb.Left(sc.Input, ShareSource.Now));
                    int bagIn = Math.Max(0, Get(w.BagMaterial, sc.Input) - (w.Owed != null && w.Owed.TryGetValue(sc.Input, out int ow) ? ow : 0));
                    int raw = Math.Max(0, bagIn + nearIn - Get(usedRaw, Key(sc.Station, sc.Input)));
                    int k = Math.Min(need, raw / Math.Max(1, sc.Per));
                    if (k > 0)
                    {
                        prep.Add(new PlanStep("smelt", row.Item, k, sc.Station, mode: "put"));
                        prep.Add(new PlanStep("smelt", row.Item, k, sc.Station, mode: "take"));
                        need -= k; Add(usedRaw, Key(sc.Station, sc.Input), k * Math.Max(1, sc.Per));
                        if (Lim(sc.Input)) fb.Take(sc.Input, Math.Max(0, k * Math.Max(1, sc.Per) - bagIn - nearOut), ShareSource.Now);
                        why = (why == "" ? "" : why + "; ") + $"{sc.Input} {k * Math.Max(1, sc.Per)}개로, {sc.Station}, 굽는 데 약 {k * sc.Seconds:F0}초";
                        r.ShortRaw.Add(sc.Input);
                    }
                    else r.ShortRaw.Add(sc.Input);
                }
            }
            // a chest out of the station's range (any chest for give / drop / place: the bag is all they use)
            if (need > 0)
                foreach (var c in w.Chests)
                {
                    if (need <= 0) break;
                    if (!anyChest && !Far(c, station, w.ChestRange)) continue;
                    if (Get(c.Items, row.Item) <= 0) continue;
                    // 실기 craftbase-1 s7: a chest with no known way is no take (the ① rules would block it at once) — said instead
                    if (w.ChestRoute != null && !w.ChestRoute(c)) { if (noRoute.Add(c.Key + "|" + row.Item)) r.NoRoute.Add($"상자 ({c.X},{c.Y}) 길 없음 — {row.Item} {Get(c.Items, row.Item)}"); continue; }
                    bool chShared = Shared("chest:" + c.Key);
                    int k = Math.Min(need, Get(c.Items, row.Item)); if (Lim(row.Item) && chShared) k = Math.Min(k, fb.Left(row.Item, ShareSource.Now)); if (k <= 0) continue;
                    prep.Add(new PlanStep("take", row.Item, k, "chest:" + c.Key)); need -= k;
                    if (Lim(row.Item) && chShared) fb.Take(row.Item, k, ShareSource.Now);
                    why = (why == "" ? "" : why + "; ") + $"상자 chest:{c.Key}에서 {k}개";
                }
            if (prep.Count == 0) { if (sc == null && !anyChest) r.ShortRaw.Add(row.Item); continue; }
            r.Steps.InsertRange(row.Step, prep);
            r.Inserts.Add((at, prep, why));
        }
        r.After = Walk(r.Steps, w, stepBase);
        foreach (var d in r.After.Direct) { var sc = w.Smelt(d.Item, null); r.ShortRaw.Add(sc != null ? sc.Input : d.Item); }
        return r;
    }

    // ---- the words (1-1)
    public static string ShortText(PlanWalkResult walk)
    {
        if (walk == null || !walk.Short) return null;
        var sb = new StringBuilder("계획 재료 부족 예상: ");
        var parts = new List<string>();
        foreach (var kv in walk.DirectByItem)
        {
            var rows = walk.Direct.FindAll(d => d.Item == kv.Key);
            var at = new List<string>();
            foreach (var d in rows) at.Add($"{d.Step + 1}단계 {d.StepText}: {d.Have}/{d.Need}{(d.HaveText != "" ? " — " + d.HaveText : "")}{(d.More != "" ? "; " + d.More : "")}");
            parts.Add($"{kv.Key} {kv.Value} 모자람({string.Join("; ", at)})");
        }
        sb.Append(parts.Count > 0 ? string.Join(" · ", parts) : "직접 부족 없음");
        if (walk.Chained.Count > 0)
        {
            var ch = new List<string>();
            foreach (var c in walk.Chained) ch.Add($"{c.StepText}({(c.FromStep >= 0 ? (c.FromStep + 1) + "단계 부족에서 이어짐" : "앞 단계 부족에서 이어짐")})");
            sb.Append(" · 이어진 부족: ").Append(string.Join(", ", ch));
        }
        foreach (var kv in walk.SmeltNote) sb.Append($" · {kv.Key} {kv.Value}");
        foreach (int s in walk.NotAllButEnough) sb.Append($" · {s + 1}단계는 다 못 함, 뒤 단계 재료는 충분");
        return sb.Append('.').ToString();
    }
    public static string InsertText(PlanFillResult f)
    {
        if (f == null || !f.Inserted) return null;
        var all = new List<string>(); var whys = new List<string>();
        foreach (var x in f.Inserts) { foreach (var s in x.steps) all.Add(s.Text); if (!string.IsNullOrEmpty(x.why)) whys.Add(x.why); }
        return $"계획에 준비 단계 {all.Count}개를 넣음: {string.Join(" → ", all)}{(whys.Count > 0 ? $" ({string.Join("; ", whys)})" : "")}";
    }
    // the log line (설계 8장): PLAN … short (taken, told): <item> need n have m (…) fill=<…> left=n
    public static string LogLine(PlanFillResult f)
    {
        var w = f?.Before; if (w == null || !w.Short) return "short: none";
        var parts = new List<string>();
        foreach (var kv in w.DirectByItem)
        {
            var d = w.Direct.Find(x => x.Item == kv.Key);
            int left = f.After != null && f.After.DirectByItem.TryGetValue(kv.Key, out int l) ? l : 0;
            int fill = kv.Value - left;
            parts.Add($"{kv.Key} need {d.Need} have {d.Have} ({d.HaveText}) fill={(fill > 0 ? fill.ToString() : "none")} left={left}");
        }
        return "short (taken, told): " + string.Join("; ", parts) + (w.Chained.Count > 0 ? $"; chained {w.Chained.Count}" : "");
    }
}

// 5-4 (개정 4): the same step blocked for the same shortage again within 30 minutes — said, never stopped (위쪽 LLM 원칙)
public sealed class BlockRepeat
{
    public const float WindowSeconds = 1800f;
    readonly List<(string key, float at)> _seen = new List<(string, float)>();
    public static string KeyOf(string d, string item, string where, string shortItem) => $"{d}|{item}|{where}|{shortItem}";
    // counts this block; returns n (1 the first time)
    public int Note(string key, float now)
    {
        _seen.RemoveAll(x => now - x.at > WindowSeconds);
        _seen.Add((key, now));
        int n = 0; foreach (var x in _seen) if (x.key == key) n++;
        return n;
    }
    public static string Phrase(int n) => n >= 2 ? $"직전 계획과 같은 단계·같은 부족으로 {n}번째 막힘" : null;
    public void Clear() => _seen.Clear();
}
