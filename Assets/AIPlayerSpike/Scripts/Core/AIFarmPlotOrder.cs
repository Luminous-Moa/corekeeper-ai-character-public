// AIFarmPlotOrder — the order in which AIFarm.NewPlotTiles hands out new plot tiles: Unity-free (Unity.Mathematics only),
// so the order is checked offline against the old loop (Tools/core-tests FarmPlotOrderTests).
// farmstale (2026-11-14, work/2026-11/2026-11-14-밭일구기멈춤/farmstale-impl-1.md): base-20261114c live run, L8 t=4149~4268,
// a hoe choice froze the main thread 32 s six times. The old loop scored every remaining candidate against every plot
// (and every tile picked so far) for each pick: O(C^2 x F) for n = all, ~1.8 s for one view of candidates. Here each
// candidate keeps its distance to the nearest plot so far and one pick updates it with the picked tile only: O(C^2) for
// n = all. The same score, the same strict '<' over the remaining candidates in the same order: the same tiles in the
// same order (the minimum of float distances does not depend on the order it is taken in).
using System.Collections.Generic;
using Unity.Mathematics;

public static class AIFarmPlotOrder
{
    // farmflow C2 (farmfix-14e2-review.md N1): new plots worth digging = the seeds less every empty own plot in view —
    // also the ones planting leaves out for a while (AIFarmAvoid "plant"): they are still places for the seeds, so a
    // 120 s hold does not make the field grow
    public static int Want(int seeds, int emptyPlots) => math.max(0, seeds - emptyPlots);
    // farmflow C2-1 (farmflow-c1-review.md C2-1, HEAD; C2's N2 taken back): a farm goal without an act is done when
    // nothing it can do now is left — nothing ripe, dry, empty with seeds at hand (the lists without the tiles held back
    // for a while, SortPlot), nothing worth digging. Held tiles alone do not keep it open (C2 kept it open, and with the
    // held tiles also out of the options the brain had no way, its finish was refused and NOPROGRESS came, for 120 s and
    // again); the done words name them ('잠시 뺀 칸 N'). Work besides them keeps it open.
    public static bool FieldIdle(int ripe, int dry, int empty, bool seeds, int want) =>
        ripe == 0 && dry == 0 && !(empty > 0 && seeds) && want == 0;
    // farmflow C3 (farmflow-c1-review.md D1): the same with the new plot tiles in view — hoeFree = those hoeing does not
    // hold back (-1 = not looked at), hoeHeld = those it does. Plots worth digging keep the goal open only while one is
    // free: when every candidate is held back (FARM HOLD beside unripe crops, no stand ...) it is held work like the rest
    // (before: Want > 0 with no hoe option left — no way, the finish refused, NOPROGRESS). No candidate at all stays open
    // (the stall says why).
    public static bool FieldIdle(int ripe, int dry, int empty, bool seeds, int want, int hoeFree, int hoeHeld) =>
        FieldIdle(ripe, dry, empty, seeds, HoeWant(want, hoeFree, hoeHeld));
    public static int HoeWant(int want, int hoeFree, int hoeHeld) => want > 0 && hoeFree == 0 && hoeHeld > 0 ? 0 : want;
    // farmdefect 2 (2026-11-16, base14g F4 t=3333-3341 / W③ t=3792: under 'water item=HeartBerryPlant rect:-83,30,-77,36'
    // the life list's 'item=ground where=farm' — not bound to the goal, the item differs — watered 6 + 5 own plots outside
    // the rect): the upper bound of a farm selection's tiles. Under a current farm goal over a set area (rect / region /
    // tile) every farm selection is held inside it, bound to the goal or not; fill is not (its water lies outside the
    // field), nor is any selection under a fill goal (that where is a water tile). Otherwise the bound is the matched goal's
    // where as before (matchedWhere: the goal's where when the selection is bound to it, else null).
    public static string UpperWhere(bool farmGoal, string goalMode, string goalWhere, string branch, string mode, string matchedWhere)
        => farmGoal && goalMode != "fill" && mode != "fill" && branch == "farm" && AILifeGoalForm.FarmArea(goalWhere) ? goalWhere : matchedWhere;
    // farmdefect 1 (2026-11-16, base14g L8-1 #66 / F4 #38: a fill step with no water in view had no direct choice; the judge
    // walked the life list three times, 16 SENDs, then held, then the upper LLM gave the tile): the remembered waters to walk
    // to, best first — the old FillOption weight (distance to the field + half the distance to the body), at most n
    public static List<int2> WaterOrder(IEnumerable<int2> water, int2 field, float2 me, int n)
    {
        var l = new List<(float d, int i, int2 t)>(); int k = 0;
        foreach (var w in water) l.Add((math.distance((float2)w, (float2)field) + 0.5f * math.distance((float2)w, me), k++, w));
        l.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.i.CompareTo(b.i));
        var res = new List<int2>();
        for (int i = 0; i < l.Count && res.Count < n; i++) res.Add(l[i].t);
        return res;
    }
    // farmdefect 1 (L8-1 #85-#91: a harvest step with nothing ripe, next ripe 34-101 s; the judge walked the life list
    // between four holds, the upper LLM kept it each time): a wait beside the field, as the pot's cookwait — when the next
    // crop of the step is ripe within WaitMaxSeconds, wait min(that, WaitStep) seconds (at least 1); else no wait (0: the
    // step is empty, the upper LLM hears it once)
    public const float WaitMaxSeconds = 60f;
    public const int WaitStep = 5;
    public static int FarmWait(float nextRipe) => nextRipe < 0f || nextRipe > WaitMaxSeconds ? 0 : math.clamp((int)math.ceil(nextRipe), 1, WaitStep);
    // farmdefect 1 (review M1, re-review R2): which empty farm steps say their facts at all — a plant step without an item
    // whose area still has empty plots is none (its seed is chosen in the life list); with no empty plot left it is
    public static bool EmptyStepAsked(string mode, string item, int eligible) => !(mode == "plant" && string.IsNullOrEmpty(item) && eligible > 0);
    // farmdefect 1 (review M1): which empty facts hold the life list's "open" — only 'nothing to do' (code "0", "0:late",
    // "0:unknown") and a fill that cannot be done (no known water, the can full, no can), and only while no own plot of the
    // area is still to be checked (re-review R1: unseen = the out-of-view own plots of the area not yet seen with nothing to
    // do in this step, FarmChecked; the walk there is a direct choice). A tool / seed / water missing ("tool"), no way to the
    // field or the water ("away", "noway"), no plot in the area ("noplot") are told once and the list stays
    public static bool EmptyHolds(string code, int unseen) =>
        unseen == 0 && (code == "0" || code == "0:late" || code == "0:unknown" || code == "nowater" || code == "full" || code == "nocan");
    // the facts EmptyFacts reads (re-review: its code / hold rule as one function, tested as a table)
    public struct EmptyIn
    {
        public string Mode, Item;
        public int Eligible;      // the request's tiles to do now (ExactCandidate's count)
        public int Unseen;        // the area's own plots out of view and not yet checked in this step (FarmChecked)
        public bool NoPlot;       // an area step whose area has no own plot (AreaEnd.Empty)
        public bool Away;         // every own plot of the area out of view and no walk there
        public bool CanNone, CanFull, WaterKnown;   // fill
        public float NextRipe;    // harvest: the soonest of the request's growing crops (-1 unknown)
    }
    // false: no empty step to tell; else its code and whether it holds the "open"
    public static bool EmptyVerdict(EmptyIn x, out string code, out bool hold)
    {
        code = ""; hold = false;
        if (!EmptyStepAsked(x.Mode, x.Item, x.Eligible)) return false;
        if (x.NoPlot) code = "noplot";
        else if (x.Mode == "fill") code = x.CanNone ? "nocan" : x.CanFull ? "full" : !x.WaterKnown ? "nowater" : x.Eligible > 0 ? "tool" : "noway";
        else if (x.Away) code = "away";
        else if (x.Eligible > 0) code = "tool";
        else code = x.Mode == "harvest" ? (x.NextRipe < 0f ? "0:unknown" : "0:late") : "0";
        hold = EmptyHolds(code, x.Mode == "fill" || x.Mode == "hoe" ? 0 : x.Unseen);   // re-review 2 R1-3: hoe targets new ground, not the own plots
        return true;
    }
    // farmdefect re-review 3 R2-1: one filter for the crops a harvest step waits for — inside the request's area and the
    // goal's bound (inArea), of its item (itemMatch), not yet ripe, not held back for a while (AIFarmAvoid). HarvestNext (the
    // wait, the area end, the empty facts) and the end of a check (CheckRipeIn) both use it.
    public static bool HarvestGrowing(bool inArea, bool itemMatch, bool ripe, bool held) => inArea && itemMatch && !ripe && !held;
    // how long a plot seen with nothing to do stays checked (FarmChecked.Note's ripeIn): the seconds until its crop is ripe
    // only for a harvest step's own growing crop with a known time; anything else — a water / plant step, another item,
    // a crop already ripe (not this step's work, else it would not be checked), a held tile, an unknown time — -1, i.e.
    // FarmChecked.CheckSeconds (before: a ripe crop gave 0 and the check ended at once, the split field walked back and forth)
    public static float CheckRipeIn(string mode, bool inArea, bool itemMatch, bool ripe, bool held, float secondsLeft)
        => mode == "harvest" && HarvestGrowing(inArea, itemMatch, ripe, held) && secondsLeft > 0f ? secondsLeft : -1f;
    // re-review 2 R1-1 (b): with nothing to do in view, what the step does next — wait beside the field when a crop in view
    // is ripe within the wait's minute (FarmWait > 0), else walk to an unchecked plot out of view, else nothing (empty)
    public enum EmptyNext { None, Wait, Walk }
    public static EmptyNext EmptyOrder(int waitSec, int uncheckedFar) => waitSec > 0 ? EmptyNext.Wait : uncheckedFar > 0 ? EmptyNext.Walk : EmptyNext.None;
    // farmdefect re-review R1 (a) (base14g L8-1 #85: 30 own plots, 24 in view and 6 by the water; harvest with nothing ripe
    // in view): with nothing to do in view, the step walks to the nearest own plot of its area out of view that it has not
    // seen with nothing to do lately (#71: the ripe ones out of view are reached that way); the plots in view are noted as
    // checked (nothing to do there now). When none is left the step is empty and holds (EmptyHolds).
    // re-review 2 R1-1 (a): a check lasts until the plot's crop is ripe (ripeIn: seconds, < 0 unknown) or CheckSeconds,
    // whichever is first — then the plot is unchecked again and walked to.
    // areaPlots: the request's area's own plots; order = the unchecked ones out of view, nearest first; to = order[0]
    public static bool UncheckedWalk(IList<int2> areaPlots, System.Func<int2, bool> inView, FarmChecked chk, int revision, float now, System.Func<int2, float> ripeIn, float2 me, out int2 to, out List<int2> order)
    {
        to = default; order = new List<int2>();
        var seen = new List<int2>(); var far = new List<(float d, int i, int2 t)>(); int k = 0;
        foreach (var t in areaPlots) if (inView(t)) seen.Add(t);
        chk.Note(revision, seen, now, ripeIn);
        foreach (var t in areaPlots) if (!inView(t) && !chk.Has(revision, t, now)) far.Add((math.distance((float2)t, me), k++, t));
        far.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.i.CompareTo(b.i));
        foreach (var x in far) order.Add(x.t);
        if (order.Count > 0) to = order[0];
        return order.Count > 0;
    }

    // farmdefect 7 (2026-11-16, base14g fhoe t=2936: a count-less 'hoe rect:-78,33,-77,34' was not ended after its 4 tiles;
    // the judge walked the life list 3 times, 15 SENDs, and the upper LLM stopped it 5 s later): the end of a count-less
    // farm step over a set area (AILifeGoalForm.FarmAreaStep). running = a FarmSkill runs; area / seen = the tiles the end is
    // judged over (hoe: every tile of the area; the others: the own plots inside it) and how many are in view; left = the
    // area's tiles the act can take now, held = those it leaves out for a while (AIFarmAvoid). Done when nothing runs, the
    // whole area is in view and nothing is left; tiles only held back end it too (C2-1's rule: the words name them). Part of
    // the area out of view is no end (the walk there, FieldOutOfView, goes on).
    // review M2: waitSec > 0 (a harvest whose next ripe crop of the area is within FarmWait's minute) is no end — farmwait
    // waits; worked = the area's own plots (hoe: the area's tiles that are own plots) — 0 is no end but Empty (nothing in
    // the area was ever the AI's field: told as a block, EmptyFacts "noplot")
    public enum AreaEnd { No, Done, DoneHeld, Empty }
    public static AreaEnd AreaDone(bool running, int area, int seen, int left, int held, int worked = 1, int waitSec = 0)
    {
        if (running || seen < area || left > 0 || waitSec > 0) return AreaEnd.No;
        if (worked <= 0) return AreaEnd.Empty;
        return held > 0 ? AreaEnd.DoneHeld : AreaEnd.Done;
    }
    // review M3: a hoe area's left / held without the view scan — each area tile once (newPlot: NewPlotOk and the scan's box;
    // avoided: the hoe's AIFarmAvoid), O(area)
    public static void AreaHoe(IList<int2> area, System.Func<int2, bool> newPlot, System.Func<int2, bool> avoided, out int left, out int held)
    {
        left = held = 0;
        foreach (var t in area) { if (!newPlot(t)) continue; if (avoided(t)) held++; else left++; }
    }
    // review M2: the area end's words — the work confirmed, the area seen, held tiles, a harvest's growing crops and the next
    // ripe (an area step does not wait past FarmWait's minute), the same work outside the area (not this step's)
    public static string AreaEndText(string mode, string where, int work, bool hoe, int area, string heldText, int growing, float nextRipe, int outside)
        => $"범위 작업 끝 — mode {mode}, {where} 안 할 칸 0(이번 단계 확인 {work}칸, {(hoe ? $"범위 {area}칸" : $"범위 안 자기 밭 {area}칸")} 모두 보임)"
            + (mode == "harvest" && growing > 0 ? $", 범위 안 자라는 중 {growing}칸(다음 다 자람 {(nextRipe < 0f ? "모름 — 물 안 줌" : $"약 {(int)math.ceil(nextRipe)}초 뒤")}; 범위 단계는 {(int)WaitMaxSeconds}초 넘게 기다리지 않음)" : "")
            + (outside > 0 ? $", 범위 밖 같은 일 {outside}칸(이 단계 밖)" : "")
            + (string.IsNullOrEmpty(heldText) ? "" : ", " + heldText);
    // AIFarm.Snap.Take's rule for one own plot in view: an empty plot goes to bare (every empty plot: watering beforehand,
    // Want — N1) and to empty unless planting holds it; a ripe crop to ripe unless the harvest holds it; a growing one to
    // growing and, when dry, to dry unless watering holds it. held(act, t) = the act leaves the tile out now (and the
    // caller notes it). The same calls in the same order as Take had them.
    public static void SortPlot(int2 t, bool crop, bool ripe, bool watered, System.Func<string, int2, bool> held,
        List<int2> empty, List<int2> bare, List<int2> ripeList, List<int2> growing, List<int2> dry)
    {
        if (!crop) { bare.Add(t); if (!held("plant", t)) empty.Add(t); return; }
        if (ripe) { if (!held("harvest", t)) ripeList.Add(t); return; }
        growing.Add(t);
        if (!watered && !held("water", t)) dry.Add(t);
    }

    // farmhoe (2026-11-14, farmstale-review.md L1): the scan's box and its tile rule, here so their bounds are tested
    // (FarmPlotOrderTests FP5-FP7), shared by AIFarm.NewPlotTiles (the scan) and AIFarm.SelectionStale (one tile).
    // The scan radius of a view half extent (AIVision.HalfExtents): the scan runs b - r .. b + r on each axis.
    public static int2 ScanRadius(float2 half) => new int2((int)math.ceil(half.x), (int)math.ceil(half.y));
    // t inside the scan box around the AI's tile b
    public static bool InScan(int2 b, int2 r, int2 t) => math.abs(t.x - b.x) <= r.x && math.abs(t.y - b.y) <= r.y;
    // a scanned tile as a new plot tile: in view, not already a plot, no object on it, top tile ground of a hoeable
    // tileset, a walkable tile next to it
    public static bool NewPlot(bool inView, bool isPlot, bool blocked, bool ground, bool hoeable, bool hasStand) =>
        inView && !isPlot && !blocked && ground && hoeable && hasStand;
    // 기지 설계 B11 (design 6.2 고침 3 H9): a plan tile as farm room — the hoe's rule without the view (NewPlot with inView true) and
    // the crop's ground (fits). The hoe picks a plan tile iff it is in view and PlanRoom (PlanHoe), so 'room left but the hoe picks none'
    // only means out of view (the walk to the zone, G8)
    public static bool PlanRoom(bool isPlot, bool blocked, bool ground, bool hoeable, bool hasStand, bool fits) =>
        NewPlot(true, isPlot, blocked, ground, hoeable, hasStand) && fits;
    public static bool PlanHoe(bool inView, bool isPlot, bool blocked, bool ground, bool hoeable, bool hasStand, bool fits) =>
        inView && PlanRoom(isPlot, blocked, ground, hoeable, hasStand, fits);

    // farmfix C (2026-11-14, base14e2 live run fw1 t=793-800, evidence-live14e2/seg-k-fw1.log): a water goal's field
    // (where=rect:-83,30,-77,36) was all out of view while 6 other own plots near base were in view; the walk to the
    // field was offered only when no own plot at all was in view, so none was offered and the choice opened and closed
    // the life list ('farm 0칸', an empty tiles list) for 60 s. Now the rule looks at the request's area only:
    // area = the own plots inside it, seen[i] = area[i] in view. None in view -> walk to the plot nearest their centre
    // (the old FieldCentre rule, first one on a tie); one in view -> no walk (its state is known).
    public static bool FieldToWalk(List<int2> area, List<bool> seen, out int2 field)
    {
        field = default;
        if (area == null || area.Count == 0) return false;
        for (int i = 0; i < area.Count; i++) if (seen != null && i < seen.Count && seen[i]) return false;
        field = Centre(area);
        return true;
    }
    public static int2 Centre(List<int2> tiles)
    {
        float2 sum = float2.zero;
        foreach (var t in tiles) sum += (float2)t;
        float2 c = sum / math.max(1, tiles.Count); int2 best = tiles.Count > 0 ? tiles[0] : default; float bd = float.MaxValue;
        foreach (var t in tiles) { float d = math.distance(c, (float2)t); if (d < bd) { bd = d; best = t; } }
        return best;
    }
    // farmfix C (fw1 t=842-848): an item filter of a water / harvest goal names a seed or its plant; a seed planted and
    // not yet grown (never watered) keeps the seed's id. A crop matches the item when one grows into the other
    // (next(id) = the object id grows into, 0 = none; at most depth steps either way).
    public static bool SameChain(int item, int crop, System.Func<int, int> next, int depth = 5)
    {
        if (item == crop) return true;
        if (next == null || item == 0 || crop == 0) return false;
        for (int a = item, i = 0; i < depth && a != 0; i++) { a = next(a); if (a == crop) return true; }
        for (int a = crop, i = 0; i < depth && a != 0; i++) { a = next(a); if (a == item) return true; }
        return false;
    }

    // cand: candidate tiles in scan order (not changed); plots: the tiles already in the field; b: the AI's tile;
    // me: the AI's position (x, z). Score = 10 x distance to the nearest plot (or picked tile) + distance to b; with no
    // plot at all, the first pick is the tile nearest to me.
    public static List<int2> Order(List<int2> cand, ICollection<int2> plots, int2 b, float2 me, int n)
    {
        var res = new List<int2>();
        int c = cand.Count;
        if (c == 0 || n <= 0) return res;
        var tiles = new List<int2>(cand);
        var near = new List<float>(c);
        var toB = new List<float>(c);
        bool field = plots.Count > 0;
        for (int i = 0; i < c; i++)
        {
            float d = float.MaxValue;
            foreach (var f in plots) d = math.min(d, math.distance((float2)tiles[i], (float2)f));
            near.Add(d);
            toB.Add(math.distance((float2)tiles[i], (float2)b));
        }
        for (int k = 0; k < n && tiles.Count > 0; k++)
        {
            int bi = -1; float bs = float.MaxValue;
            for (int i = 0; i < tiles.Count; i++)
            {
                float score = field ? near[i] * 10f + toB[i] : math.distance(me, (float2)tiles[i]);
                if (score < bs) { bs = score; bi = i; }
            }
            if (bi < 0) break;   // every score is +inf or NaN (the old loop would have thrown on cand[-1])
            var pick = tiles[bi];
            res.Add(pick);
            tiles.RemoveAt(bi); near.RemoveAt(bi); toB.RemoveAt(bi);
            field = true;
            for (int i = 0; i < tiles.Count; i++) near[i] = math.min(near[i], math.distance((float2)tiles[i], (float2)pick));
        }
        return res;
    }
}

// farmdefect re-review R1 (a): the own plots a farm step has seen with nothing to do on them, for one goal step (a new
// revision starts it over). AIFarm keeps one per character.
// re-review 2 R1-1 (a): each check has an end — the plot's crop ripe (ripeIn seconds) or CheckSeconds, whichever is first;
// R1-2: a plot out of view with no way to it is checked as 'no way' (NoteNoWay) for CheckSeconds, so the step holds and
// the route search stops; it ends the same way.
public sealed class FarmChecked
{
    public const float CheckSeconds = 120f;
    private int rev = int.MinValue;
    private readonly Dictionary<int2, (float until, bool noWay)> set = new Dictionary<int2, (float, bool)>();
    private void Rev(int revision) { if (revision != rev) { rev = revision; set.Clear(); } }
    public void Note(int revision, IEnumerable<int2> tiles, float now, System.Func<int2, float> ripeIn = null)
    {
        Rev(revision);
        if (tiles == null) return;
        foreach (var t in tiles)
        {
            float r = ripeIn != null ? ripeIn(t) : -1f;
            set[t] = (now + (r >= 0f ? math.min(r, CheckSeconds) : CheckSeconds), false);
        }
    }
    public void NoteNoWay(int revision, int2 t, float now) { Rev(revision); set[t] = (now + CheckSeconds, true); }
    public bool Has(int revision, int2 t, float now) => revision == rev && set.TryGetValue(t, out var c) && c.until > now;
    public int Count(int revision, float now) { int n = 0; if (revision == rev) foreach (var c in set.Values) if (c.until > now) n++; return n; }
    public int NoWay(int revision, float now) { int n = 0; if (revision == rev) foreach (var c in set.Values) if (c.noWay && c.until > now) n++; return n; }
}

// farmroute (2026-11-16, work/2026-11/2026-11-14-밭일구기멈춤/live-result-c3c4.md 6절·7절 D-a): the c3c4 live run P1
// t=1083~1162 had 16 frames of 830~1090 ms in 'brain > prep > cand.prep > tunnel.plan'. A farm goal without a mode or a
// where builds the walk to the field ('내 밭', AIFarm.GoOption) once per act (harvest, plant per seed, water) at every
// judgement; the old own field (-88,55) was 160+ tiles away behind 74 walls the tools cannot break, and the same failed
// route search ran 4 times a judgement ('FARM: no route to 내 밭 (-88,55)' 64 lines). The book remembers a walk target
// a route search found no way to: no search again for it until NoRouteSeconds pass, the body is MovedTiles from where
// that search started, or the tool the route is priced with changes (tool: AITunnel's planned damages — a better pick).
// A found route forgets the target. Per character (AIFarm State), the pattern of ChestRouteBook (review-3 H3).
public sealed class FarmRouteBook
{
    public const float NoRouteSeconds = 120f;   // FarmChecked.CheckSeconds: the farm's own look-again time
    public const float MovedTiles = 16f;
    public const int MaxKept = 64;
    private readonly Dictionary<int2, (float at, float2 from, int tool)> no = new Dictionary<int2, (float, float2, int)>();
    public int Count => no.Count;
    public bool Recent(int2 to, float now, float2 from, int tool) =>
        no.TryGetValue(to, out var r) && now >= r.at && now - r.at < NoRouteSeconds && r.tool == tool && math.distance(r.from, from) < MovedTiles;
    public void NoRoute(int2 to, float now, float2 from, int tool) { if (no.Count >= MaxKept && !no.ContainsKey(to)) no.Clear(); no[to] = (now, from, tool); }
    public void Route(int2 to) => no.Remove(to);
    public void Clear() => no.Clear();
    // one walk's route search through the book (AIFarm.GoOption): Recent -> skipped, no search, null; else search() (null =
    // no way): a failure is noted when there was a stand to search from (anyStand; with none nothing was searched), a found
    // route forgets the target
    public T Search<T>(int2 to, float now, float2 from, int tool, bool anyStand, System.Func<T> search, out bool skipped) where T : class
    {
        skipped = Recent(to, now, from, tool);
        if (skipped) return null;
        var plan = search();
        if (plan != null) Route(to); else if (anyStand) NoRoute(to, now, from, tool);
        return plan;
    }
}
