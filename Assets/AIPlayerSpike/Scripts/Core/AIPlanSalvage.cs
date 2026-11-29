// AIPlanSalvage — 실행층 정비 ① P3 "건넬 것 먼저" (2026-11-11; work/2026-11/2026-11-11-실행층정비/1-제작건네기-설계.md 2-5,
// 5-4, 검수 B2·C3). Unity-free (core-tests SALV); AIPlanner does the I/O and runs it only with AITestSwitches.CraftScript.
//
// A plan about to stop (a failed step, a step that cannot start, its goal cleared outside the plan) first gives what it
// can: of the steps left after the one it stops at, the give steps whose item is in the bag and whose recipient is in
// view (AIPlanQueue.Salvage), one by one, each set as a goal of the plan's own source — so Plan.Owns holds and
// AIPlanRules.PlanOrphaned does not fire while they run. When they are done the plan stops as it would have
// (FinishSalvage: the same StoppedAt / StoppedRest / StoppedWhy) and reports once.
//  - A give that fails while salvaging does not salvage again (BeginSalvage refuses while Salvaging): the next one goes.
//  - A recipient not in view is not looked for (HEAD decision, design 11장): its gives are skipped, and one that goes out of
//    view on the way has the rest of its gives skipped (NextSalvage).
//  - A set / hold answer, a host /ai goal or /ai stop while salvaging wins. AIPlanner cuts the salvage first (CutSalvage:
//    the plan stops where it would have, with the stop's own event, instructions and report — 검수 1 실기 전 1); Set /
//    Stop / Clear drop a salvage left anyway, and what was not given goes to the next report's events (TakeSalvageLeft).
//  - While salvaging the plan is a stopped plan for the stale-answer rule (AIPlanRules.PlanKey) and in the report
//    (ReportJson shows it as "stopped", with the gives so far); a give already given is not in stopped.left.
// The give skill's own limits (approach 20 s, receipt 6 s after the drop; only for a give run first, HEAD decision
// 2026-11-12) are AIGiveLimits. Advance and WatchEnd are the per-tick transitions AIPlanner asks (core-tests SALV).
using System;
using System.Collections.Generic;
using System.Text;

public enum SalvageOutcome { Pending, Given, Floor, Kept, NotInBag }

public sealed class SalvageGive
{
    public PlanStep Step;
    public string Item = "";   // the item's name as the step wrote it
    public string To = "";     // the step's where: the recipient's words ("host", a name)
    public string Key = "";    // the same person (AIPlanQueue.RecipientKey)
    public string Name;        // the recipient's name as the game shows it, when known (the log and the report words)
    public int Count;          // given now: the step's count, at most what the bag has
    public SalvageOutcome Outcome = SalvageOutcome.Pending;
    public string Why = "";    // why it was not given (Kept / NotInBag / Floor)

    public string Who => string.IsNullOrEmpty(Name) ? To : Name;
    public string Result => Outcome == SalvageOutcome.Given ? "ok" : Outcome == SalvageOutcome.Floor ? "floor" : Outcome == SalvageOutcome.Pending ? "pending" : $"skip({Why})";
    // the log line after "PLAN <member>: " (design 8장): salvage give <item> n -> <recipient> ok|skip(<why>)|floor
    public string Line => $"salvage give {Item} {Count} -> {Who} {Result}";
}

// The give skill's time limits (design 2-5 규칙 3): no recipient within a tile 20 s after the skill started -> failed; no
// receipt 6 s after the drop -> failed, and what lies on the floor is told ("바닥에 둠"). HEAD decision 2026-11-12 (검수 1
// 실기 전 2): only for a give run first (AIPlanner.SalvagingGoal); every other give is as before until the executor takes
// the give step (a later commit).
// 검수 G5 (impl-3-review): the gives left on the floor unreceived, kept with the source of the plan whose goal it was (a plan
// step and its give-first carry the plan's source). The idle work after that plan's stop does not give those items again;
// another plan (another source) giving the same item is not affected. The last Keep entries are kept.
// 사용자 플레이 3 G (1부 1176.7 → 1215.5 Gemini: plan #11's give-first left the CopperSword by the host, it came back into the bag, and
// plan #12's give-first put the same sword on the floor again): each record also keeps the bag count of the item right after
// the put down and when. CameBack — a recent record of any plan whose item is in the bag again (more than right after the
// drop): the floor thing came back by itself; the give-first and the idle work do not put it down again unless their own plan
// took the item up (AIPlanQueue.Produces). The records stay bound to their plan (Has, 검수 G5).
// 검수 반영 2 (impl-4-review: 1부 #14 made new pants and a sword, #15 'follow → give' would have been held — the count alone could not
// tell a new one from the one that came back): what every goal got since the record (gather / craft / take / smelt take, any plan:
// Obtained) is taken off before 'came back' is counted; a stackable item (Wood …) is never held this way; a non-stackable one only
// when the bag holds one with the same variation and durability as the one put down (hasSame).
public sealed class FloorLeftLog
{
    public const int Keep = 16;
    public const float AgainSeconds = 600f;   // 사용자 플레이 3 G: how long a floor record holds against a give of an item come back
    public const int ObtainedKeep = 32;
    sealed class Rec { public string Source, Item; public int BagAfter = -1; public float At = -1f; public bool Stackable; public int Variation, Amount = -1; }
    readonly List<Rec> _l = new List<Rec>();
    readonly List<(string item, long got, float at)> _got = new List<(string, long, float)>();
    public int Count => _l.Count;
    public void Note(string source, string item, int bagAfter = -1, float at = -1f, bool stackable = false, int variation = 0, int amount = -1)
    {
        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(item)) return;
        _l.Add(new Rec { Source = source, Item = item, BagAfter = bagAfter, At = at, Stackable = stackable, Variation = variation, Amount = amount });
        while (_l.Count > Keep) _l.RemoveAt(0);
    }
    // 검수 반영 2: a goal that ended got this many of the item (gather / craft acquired, take moved, smelt take received)
    public void Obtained(string item, long got, float at)
    {
        if (string.IsNullOrEmpty(item) || got <= 0) return;
        _got.Add((item, got, at));
        while (_got.Count > ObtainedKeep) _got.RemoveAt(0);
    }
    public long GotSince(string item, float since) { long n = 0; foreach (var g in _got) if (g.item == item && g.at > since) n += g.got; return n; }
    public bool Has(string source, string item) => !string.IsNullOrEmpty(source) && _l.Exists(x => x.Source == source && x.Item == item);
    // the latest record of the item within window: the bag holds more of it now than right after that put down
    public bool CameBack(string item, int bagNow, float now, float window = AgainSeconds, Func<int, int, bool> hasSame = null)
    {
        for (int i = _l.Count - 1; i >= 0; i--)
        {
            var r = _l[i];
            if (r.Item != item) continue;
            if (r.Stackable || r.At < 0f || now - r.At > window || r.BagAfter < 0) return false;
            if (bagNow - GotSince(item, r.At) <= r.BagAfter) return false;
            return hasSame == null || hasSame(r.Variation, r.Amount);
        }
        return false;
    }
}

public static class AIGiveLimits
{
    public const float ApproachSeconds = 20f;
    public const float ReceiptSeconds = 6f;

    // null while within the limits; "approach" / "receipt" when one is over. on: the switch and a give run first.
    public static string Over(bool on, bool sent, float sinceStart, float sinceSent)
    {
        if (!on) return null;
        if (!sent) return sinceStart > ApproachSeconds ? "approach" : null;
        return sinceSent > ReceiptSeconds ? "receipt" : null;
    }

    // the give skill's failure reason carries this when the item was left on the floor (실기 6 K9b: the idle work reads it)
    public const string FloorMark = "— 바닥에 둠";

    public static string FloorWords(string item, int count, string recipient)
        => $"바닥에 둠: {item} {count} ({recipient} 곁, 수령 확인 안 됨)";
    // 사용자 플레이 3 G: why a give-first / idle give of an item a plan left on the floor that came back is not put down again
    public const string FloorAgainWhy = "앞 계획이 바닥에 두었으나 수령 확인 안 됨, 가방에 다시 들어옴 — 다시 내려놓지 않음";
}

public sealed partial class AIPlanQueue
{
    public const string GiveWire = "give";
    // one salvage give runs at most this long as a goal (the give goes through the decision model and the bag menu; the
    // skill's own limits are AIGiveLimits): then it is left in the bag and the next one goes
    public const float SalvageStepSeconds = 40f;
    // a recipient out of view this long while a give first runs ends that give and passes over the rest of theirs (반영 확인 1)
    public const float UnseenSeconds = 3f;

    private List<SalvageGive> _salv;
    private int _salvAt = -1;
    private readonly HashSet<string> _gone = new HashSet<string>();
    private string _salvWhy;
    private string _salvLeft;

    public bool Salvaging => _salv != null;
    // 검수 1 B1: the bag count of each give item when the plan was set (AIPlanner: SalvageBag of the steps); Set / Clear forget it
    public Dictionary<string, int> BagAtSet { get; private set; }
    // 검수 2 N3: the host instructions (ids) the plan carried when its bag count was noted
    public HashSet<int> BagOrders { get; private set; }
    public void NoteBagAtSet(IDictionary<string, int> bag, IEnumerable<int> orders = null)
    {
        BagAtSet = bag == null ? null : new Dictionary<string, int>(bag);
        BagOrders = bag == null || orders == null ? null : new HashSet<int>(orders);
    }
    // 검수 2 N3 (review-2 탐침 R: gather Wood 10 → give stopped at 7, a new plan for the same host instruction 'gather Wood 3 →
    // give Wood 10' stopped again — pre 7, now 7: the 7 the first plan got read as "from before the plan"): a new plan carrying a
    // host instruction the plan before carried too goes on with that plan's count — per give item the smaller of the two; any
    // other new plan counts from now. inherited: some item took the earlier count.
    public static Dictionary<string, int> InheritPre(IDictionary<string, int> prevPre, ICollection<int> prevOrders, IDictionary<string, int> nowBag, ICollection<int> nowOrders, out bool inherited)
    {
        inherited = false;
        var res = nowBag == null ? new Dictionary<string, int>() : new Dictionary<string, int>(nowBag);
        if (prevPre == null || prevOrders == null || nowOrders == null) return res;
        bool same = false; foreach (int id in nowOrders) if (prevOrders.Contains(id)) { same = true; break; }
        if (!same) return res;
        foreach (var k in new List<string>(res.Keys))
            if (prevPre.TryGetValue(k, out int p) && p < res[k]) { res[k] = p; inherited = true; }
        return res;
    }
    public IReadOnlyList<SalvageGive> SalvageList => _salv;
    // the give running now (started and not ended), or null
    public SalvageGive SalvageNow => _salv != null && _salvAt >= 0 && _salvAt < _salv.Count && _salv[_salvAt].Outcome == SalvageOutcome.Pending ? _salv[_salvAt] : null;

    // "host" and "호스트" are one person; names are compared without case (as AIInventory.Recipient finds them).
    public static string RecipientKey(string to)
    {
        string t = (to ?? "").Trim();
        return t == "host" || t == "호스트" ? "host" : t.ToLowerInvariant();
    }

    // The gives of the steps left (in plan order): Pending = to run (item in the bag, recipient in view; Count at most what
    // the bag has left after the gives before it), Kept = in the bag but the recipient is not in view, NotInBag = nothing
    // of it in the bag. Other steps are not gives and are left out. bag: item name -> count; visible: is that recipient in
    // view now; key: the same person (RecipientKey when null).
    // 사용자 플레이 3 G: floorAgain(item) — a plan left that item on the floor unreceived and it came back without this plan taking it
    // up (FloorLeftLog.CameBack, Produces): kept in the bag (FloorAgainWhy), not put down again.
    // 제작쪽 실기결함 3 (2026-11-13, 공용생활 실기 L2b: smelt put → smelt take (막힘) → craft CopperMiningPick → give, and the give
    // first handed over the one pickaxe the member held, made before the plan): a give whose item an unfinished step before it
    // was to get (the stopped step, or a gather / craft / take / smelt take left before the give) gives only what this plan
    // added to the bag; none: Kept (NotMadeWhy) — what is in the bag was there before the plan. stopped: the step the plan stops
    // at; done: the steps done before it.
    // 검수 1 B1 (review-1.md, 탐침 A·B: gather Wood 10 stopped at 7, craft CopperHelm 3 stopped at 2 — the stopped step's own
    // part was read as "from before the plan"): pre — the bag count of each give item when the plan was set (AIPlanQueue.BagAtSet,
    // the same count as the bag here: available less what is owed to others); what this plan added is max(0, bag − pre). An item
    // with no pre (a plan set elsewhere): the counts of the done steps that got it, as before.
    public const string NotMadeHead = "그것을 만들 앞 단계를 다 못 함";
    public static string NotMadeWhy(string item, int have, int pre) => pre >= 0
        ? $"{NotMadeHead} — 가방의 {item} {have}개는 계획을 세울 때도 {pre}개 있던 것(이 계획이 늘린 수 0)이라 건네지 않음"
        : $"{NotMadeHead} — 이 계획이 얻은 {item} 수를 확인할 수 없어(끝난 단계가 얻은 것 없음, 계획을 세울 때 가방 수 기록 없음) 건네지 않음";
    public static List<SalvageGive> Salvage(IList<PlanStep> rest, IDictionary<string, int> bag, Func<string, bool> visible, Func<string, string> key = null, Func<string, bool> floorAgain = null,
        PlanStep stopped = null, IEnumerable<PlanStep> done = null, IDictionary<string, int> pre = null)
    {
        var res = new List<SalvageGive>();
        if (rest == null) return res;
        key = key ?? RecipientKey;
        var left = bag == null ? new Dictionary<string, int>() : new Dictionary<string, int>(bag);
        var unseen = new HashSet<string>();
        var toMake = new HashSet<string>();
        if (ProducedBy(stopped) is string si) toMake.Add(si);
        var doneGot = new Dictionary<string, int>();   // what the done steps got, per item (their counts): the rule without pre
        if (done != null) foreach (var d in done) if (ProducedBy(d) is string di) { doneGot.TryGetValue(di, out int m0); doneGot[di] = m0 + (d.Count > 0 ? d.Count : 1); }
        var made = new Dictionary<string, int>();      // what this plan added, per item, not given yet (worked out at the item's first give)
        int Made(string it, int bagNow)
        {
            if (made.TryGetValue(it, out int m)) return m;
            m = pre != null && pre.TryGetValue(it, out int p0) ? Math.Max(0, bagNow - p0) : doneGot.TryGetValue(it, out int dg) ? dg : 0;
            made[it] = m; return m;
        }
        foreach (var st in rest)
        {
            if (st == null) continue;
            if (st.Do != GiveWire) { if (ProducedBy(st) is string pi) toMake.Add(pi); continue; }
            string item = AILifeGoalForm.Text(st.Item);
            if (item == "none") item = null;
            var g = new SalvageGive { Step = st, Item = item ?? "", To = st.Where ?? "", Key = key(st.Where ?? "") };
            int want = st.Count > 0 ? st.Count : 1;
            int have = item != null && left.TryGetValue(item, out int n) ? n : 0;
            g.Count = have > 0 ? Math.Min(want, have) : want;
            bool notMade = item != null && toMake.Contains(item);
            int madeLeft = notMade ? Made(item, have) : 0;
            if (have <= 0) { g.Outcome = SalvageOutcome.NotInBag; g.Why = "가방에 없음"; }
            else if (notMade && madeLeft <= 0) { g.Outcome = SalvageOutcome.Kept; g.Why = NotMadeWhy(item, have, pre != null && pre.TryGetValue(item, out int pw) ? pw : -1); }
            else if (floorAgain != null && floorAgain(item)) { g.Outcome = SalvageOutcome.Kept; g.Why = AIGiveLimits.FloorAgainWhy; }
            else if (unseen.Contains(g.Key) || visible == null || !visible(st.Where)) { unseen.Add(g.Key); g.Outcome = SalvageOutcome.Kept; g.Why = "받는 사람이 안 보임"; }
            else
            {
                if (notMade) { g.Count = Math.Min(g.Count, madeLeft); made[item] = madeLeft - g.Count; }
                left[item] = have - g.Count;
            }
            res.Add(g);
        }
        return res;
    }

    // K1 실기 결함 1 (l2b2 t=1424.7 → 1425.6): the give-first kept a give because this plan did not make its item (NotMadeWhy: what is
    // in the bag was there before the plan) — and 0.9 s later the idle work handed the same pickaxe over: it reads the stopped plan's
    // give steps as 'gives left'. Those steps are not the idle work's to give either. A give kept for a recipient out of view is
    // (the idle work gives it when the recipient comes into view, as before).
    public static List<PlanStep> IdleKeeps(IEnumerable<SalvageGive> gives)
    {
        var r = new List<PlanStep>();
        if (gives != null) foreach (var g in gives) if (g?.Step != null && g.Outcome == SalvageOutcome.Kept && (g.Why ?? "").StartsWith(NotMadeHead, StringComparison.Ordinal)) r.Add(g.Step);
        return r;
    }

    // the item a step gets into the bag (gather / craft / take / smelt take, as Produces), or null
    public static string ProducedBy(PlanStep s)
    {
        if (s == null || !(s.Do == "gather" || s.Do == "craft" || s.Do == "take" || s.Do == "smelt" && s.Mode == "take")) return null;
        string item = AILifeGoalForm.Text(s.Item);
        return string.IsNullOrEmpty(item) || item == "none" ? null : item;
    }

    // 사용자 플레이 3 G: the plan took the item up itself in steps already done (gather / craft / take, smelt take) — a new one, or the
    // floor one picked up on purpose: the upper LLM's own give, not a floor thing that came back by itself
    public static bool Produces(IEnumerable<PlanStep> done, string item)
    {
        if (done == null || string.IsNullOrEmpty(item)) return false;
        foreach (var s in done)
            if (s != null && AILifeGoalForm.Text(s.Item) == item && (s.Do == "gather" || s.Do == "craft" || s.Do == "take" || s.Do == "smelt" && s.Mode == "take")) return true;
        return false;
    }

    public static bool AnyToGive(IList<SalvageGive> gives)
    {
        if (gives != null) foreach (var g in gives) if (g.Outcome == SalvageOutcome.Pending) return true;
        return false;
    }

    // The plan gives first: it stays active (same Source, Index on the step it stops at) until FinishSalvage. False — and
    // nothing changes — when the plan is not active, is salvaging already (a give that failed meanwhile does not salvage
    // again) or there is nothing to give.
    public bool BeginSalvage(string stopWhy, List<SalvageGive> gives)
    {
        if (!Active || Salvaging || !AnyToGive(gives)) return false;
        if (Interleave != null) MoveBack("stop", "건넬 것 먼저");   // 제작 Celeris K1: a step done first goes back before the plan stops at its step
        _salv = gives; _salvAt = -1; _gone.Clear(); _salvWhy = stopWhy; Paused = null;
        foreach (var g in gives) if (g.Outcome == SalvageOutcome.Kept) _gone.Add(g.Key);
        return true;
    }

    // The next give to run, or null when none is left. A give whose recipient went out of view on the way is passed over
    // (Kept) and added to passed.
    public SalvageGive NextSalvage(List<SalvageGive> passed = null)
    {
        if (_salv == null) return null;
        while (++_salvAt < _salv.Count)
        {
            var g = _salv[_salvAt];
            if (g.Outcome != SalvageOutcome.Pending) continue;
            if (_gone.Contains(g.Key)) { g.Outcome = SalvageOutcome.Kept; g.Why = "받는 사람이 안 보이게 됨"; passed?.Add(g); continue; }
            return g;
        }
        _salvAt = _salv.Count;
        return null;
    }

    // The give running now ended or could not start. recipientGone: its recipient is out of view now — the rest of its
    // gives are passed over.
    public void SalvageEnded(SalvageOutcome outcome, string why, bool recipientGone)
    {
        var g = SalvageNow;
        if (g == null) return;
        g.Outcome = outcome; g.Why = why ?? "";
        if (recipientGone) _gone.Add(g.Key);
    }

    // One tick of the gives first (검수 1 함께 8: the transitions AIPlanner used to do itself): the next give to start, or null
    // when none is left (then FinishSalvage). Each is checked against the world now — its recipient in view (else the rest
    // of that recipient's gives are passed over), the item in the bag (the count at most what is there: have), the goal
    // check (check: null = it can start) — and another goal running leaves every give left in the bag. Every give passed
    // over now is added to ended (for the log).
    public SalvageGive Advance(Func<SalvageGive, bool> visible, Func<SalvageGive, int> have, Func<SalvageGive, string> check, bool otherGoal, List<SalvageGive> ended)
    {
        if (_salv == null) return null;
        SalvageGive g;
        while ((g = NextSalvage(ended)) != null)
        {
            string why = null; var outcome = SalvageOutcome.Kept; bool gone = false;
            int n = 0;
            if (otherGoal) why = "다른 목표가 들어옴";
            else if (visible != null && !visible(g)) { why = "받는 사람이 안 보이게 됨"; gone = true; }
            else if ((n = have == null ? g.Count : have(g)) <= 0) { why = "가방에 없음"; outcome = SalvageOutcome.NotInBag; }
            else
            {
                if (n < g.Count) g.Count = n;
                string bad = check?.Invoke(g);
                if (bad == null) return g;
                why = "시작할 수 없음 — " + bad; gone = visible != null && !visible(g);
            }
            SalvageEnded(outcome, why, gone);
            ended?.Add(g);
        }
        return null;
    }

    // Whether the give running first ends now, and how (null: not yet). 검수 1 함께 3·4: after the drop the skill's receipt
    // limit decides (a floor note, or done) — the step limit only waits that much longer and then counts it on the floor;
    // a recipient out of view for UnseenSeconds (반영 확인 1: not a corner passed for a tick — the skill itself never drops
    // to a recipient it cannot see) or an empty bag ends it without waiting for the step limit; not cut in a close fight.
    // delivered: the give is done (its goal end comes through the normal completion); floor: the skill noted the floor;
    // dropSent: the drop request went and the receipt is awaited; unseenFor: how long the recipient has been out of view (0: in view).
    public static bool WatchEnd(bool delivered, bool floor, bool inCombat, bool dropSent, float unseenFor, int bagHave, float elapsed, out SalvageOutcome outcome, out string why)
    {
        outcome = SalvageOutcome.Pending; why = null;
        if (delivered) return false;
        if (floor) { outcome = SalvageOutcome.Floor; why = "수령 확인 안 됨"; return true; }
        if (inCombat) return false;
        if (dropSent)
        {
            if (elapsed <= SalvageStepSeconds + AIGiveLimits.ReceiptSeconds) return false;
            outcome = SalvageOutcome.Floor; why = "수령 확인 안 됨"; return true;
        }
        if (unseenFor >= UnseenSeconds) { outcome = SalvageOutcome.Kept; why = "받는 사람이 안 보이게 됨"; return true; }
        if (bagHave <= 0) { outcome = SalvageOutcome.NotInBag; why = "가방에 없음"; return true; }
        if (elapsed > SalvageStepSeconds) { outcome = SalvageOutcome.Kept; why = $"{(int)SalvageStepSeconds}초 안에 건네지 못함"; return true; }
        return false;
    }

    // The salvage is over: the plan stops as it would have without it (the step it stopped at, the steps after it, the
    // why); a give already given is not in stopped.left (검수 1 함께 5). cutWhy (CutSalvage): the gives not done stay in the
    // bag for that reason. Returns the words for the report (null when it was not salvaging or nothing to tell).
    public string FinishSalvage(string cutWhy = null)
    {
        if (_salv == null) return null;
        var l = _salv; string why = _salvWhy;
        if (cutWhy != null) foreach (var g in l) if (g.Outcome == SalvageOutcome.Pending) { g.Outcome = SalvageOutcome.Kept; g.Why = cutWhy; }
        _salv = null; _salvAt = -1; _gone.Clear(); _salvWhy = null;
        Stop(why);
        if (StoppedRest != null) StoppedRest.RemoveAll(st => l.Exists(g => g.Outcome == SalvageOutcome.Given && ReferenceEquals(g.Step, st)));
        return SalvageSummary(l);
    }

    // An answer (set / hold), a host /ai goal or /ai stop wins while salvaging (검수 1 실기 전 1): the plan stops now where it
    // would have, as FinishSalvage, with the gives not done left in the bag.
    public string CutSalvage(string why) => FinishSalvage(why ?? "건넬 것 먼저를 멈춤");

    // The report's "plan" while salvaging (검수 1 함께 6): the plan is stopped — "stopped" with the step it stopped at, its why
    // and how the gives first stand, and the steps after it but the gives already given (no new key).
    private string SalvageReportJson(Func<string, string> esc)
    {
        var sb = new StringBuilder("{\"stopped\":{");
        string now = SalvageSummary(_salv);
        var g = SalvageNow;
        string doing = g != null ? $"지금 건네는 중: {g.Item} {g.Count} → {g.Who}" : "";
        string why = _salvWhy + " — 멈추기 전에 건넬 것 먼저 하는 중" + (doing != "" ? ". " + doing : "") + (now != null ? ". " + now : "");
        sb.Append($"\"at\":\"{esc(Current?.Text ?? "")}\",\"why\":\"{esc(why)}\",\"left\":[");
        var rest = Rest(); bool first = true;
        foreach (var st in rest)
        {
            if (_salv.Exists(x => x.Outcome == SalvageOutcome.Given && ReferenceEquals(x.Step, st))) continue;
            if (!first) sb.Append(','); first = false;
            sb.Append('"').Append(esc(st.Text)).Append('"');
        }
        sb.Append("]}}");
        return sb.ToString();
    }

    // Set / Stop / Clear while salvaging (an answer, /ai goal, /ai stop won): the gives not done stay in the bag.
    private void DropSalvage(string why)
    {
        if (_salv == null) return;
        foreach (var g in _salv) if (g.Outcome == SalvageOutcome.Pending) { g.Outcome = SalvageOutcome.Kept; g.Why = why; }
        string s = SalvageSummary(_salv);
        if (!string.IsNullOrEmpty(s)) _salvLeft = string.IsNullOrEmpty(_salvLeft) ? s : _salvLeft + " / " + s;
        _salv = null; _salvAt = -1; _gone.Clear(); _salvWhy = null;
    }

    // The words of a salvage a new answer cut, for the next report's events (once), or null.
    public string TakeSalvageLeft() { string s = _salvLeft; _salvLeft = null; return s; }

    // "먼저 건넴: A 1 → X(받는 사람 가방 증가로 확인). 가방에 둠: B 1 (X: 받는 사람이 안 보임). 바닥에 둠: C 1 (X 곁, 수령 확인 안
    // 됨)"; a give whose item was not in the bag is not named (the plan's stopped.left still shows the step). Null: nothing.
    public static string SalvageSummary(IEnumerable<SalvageGive> gives)
    {
        var given = new List<string>(); var kept = new List<string>(); var floor = new List<string>();
        if (gives != null)
            foreach (var g in gives)
            {
                if (g.Outcome == SalvageOutcome.Given) given.Add($"{g.Item} {g.Count} → {g.Who}");
                else if (g.Outcome == SalvageOutcome.Kept) kept.Add($"{g.Item} {g.Count} ({g.Who}: {g.Why})");
                else if (g.Outcome == SalvageOutcome.Floor) floor.Add($"{g.Item} {g.Count} ({g.Who} 곁, 수령 확인 안 됨)");
            }
        var parts = new List<string>();
        if (given.Count > 0) parts.Add("먼저 건넴: " + string.Join(", ", given) + "(받는 사람 가방 증가로 확인)");
        if (kept.Count > 0) parts.Add("가방에 둠: " + string.Join(", ", kept));
        if (floor.Count > 0) parts.Add("바닥에 둠: " + string.Join(", ", floor));
        return parts.Count == 0 ? null : string.Join(". ", parts);
    }
}
