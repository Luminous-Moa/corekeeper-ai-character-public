using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

// Runtime glue for choices and observed expedition facts. No autonomous task/quantity policy.
public static class AIExpedition
{
    private sealed class WorkRecord
    {
        public AIGoal Goal;
        public long Start, Acquired;
        public int HaveTotal;   // 목표 수 규칙: the completion total when last observed (a total step counts it)
        public string Location, Selection;
        // 목표 수 규칙 5-2 (F7): the same count and shortfall as the report's step (AIGoalCount.WorkText)
        public string Text => Goal.Text + "; 출처 " + Goal.source + "; " + AIGoalCount.WorkText(Goal.countIs, Goal.count, HaveTotal, Acquired)
            + "; 작업 장소 " + Location
            + "; 선택 대상 " + Selection + ". 재개 여부·남은 목표는 상위 판단, 현재 상태 재확인 필요";
    }
    private sealed class State
    {
        public string World = "";
        public AIGoal Goal;
        public readonly ExpeditionLedger Ledger = new ExpeditionLedger();
        public ExpeditionCursor Cursor = new ExpeditionCursor();
        public ExpeditionBrowseMemory Browse = new ExpeditionBrowseMemory();   // D15: what the last look into the list saw
        public readonly BodyActionWatch Body = new BodyActionWatch();          // 가방상자 실기5 고칠 것 3
        public AISkill BodyBefore;   // the skill that ran when that action was chosen (its end is the old action's, not the new one's)
        public string CatalogSig = "";                                          // D15: the catalog of the last build (kinds and counts)
        public readonly Dictionary<string, ExpeditionNav> Offered = new Dictionary<string, ExpeditionNav>();
        public readonly List<string> Opportunities = new List<string>();
        public readonly List<string> OpportunityDescriptions = new List<string>();
        public readonly Dictionary<AIGoal, long> GoalStarts = new Dictionary<AIGoal, long>();
        public readonly Dictionary<AIGoal, StepLoss> GoalLoss = new Dictionary<AIGoal, StepLoss>();   // 잃은 광석: a down's loss of the step's gain, until it comes back
        public AICandidate Current, Suspended;
        public float SuspendedAt;                                               // 검수 고칠 것-1: when Suspended's description was chosen (realtimeSinceStartup)
        public float CurrentAt;                                                 // 검수 고칠 것-1: when Current was chosen (kept on a resume)
        public AISkill Skill;
        public World Server; public Entity Player;
        public float SideStarted = -1, SideSeconds;
        public string LastResult = "", ReturnContext = "", LastLocation = "", UpperGuidance = "", LimitFacts = "";
        // 선택지 사실 결함 ② (2026-11-10): when the upper reason was given and for which step (it stays while the step changes)
        public float UpperGuidanceAt = -1f; public int UpperGuidanceRev = -1; public string UpperGuidanceStep = "";
        public readonly Dictionary<AIGoal, WorkRecord> Work = new Dictionary<AIGoal, WorkRecord>();
        public readonly Dictionary<string, ExpeditionLimit> Limits = new Dictionary<string, ExpeditionLimit>();
        public readonly Dictionary<string, long> OrderAcquired = new Dictionary<string, long>();
        public readonly HashSet<int> BodyOwners = new HashSet<int>();
        public string LimitOwnerError = "";
        public int BrowseTargets;
        public readonly HashSet<string> HiddenVisible = new HashSet<string>(StringComparer.Ordinal);   // review 고칠 것-1
        public readonly TravelResourcePacer Pacer = new TravelResourcePacer();
        public List<AICandidate> LastChoices = new List<AICandidate>();   // 토큰 절감 ①: the choices the last build offered
        public string HoldLogged = "";   // 검수 작은 것 8: the D15 hold last written to the log (written when it changes)
        public readonly HashSet<string> CatalogIds = new HashSet<string>(StringComparer.Ordinal);   // 재검수 R6: resources in the browse catalog
        // N13 (2026-11-09 재실기 #1, #588 "None 1곳"): a gather choice built without its item (a break target outside the
        // gather grouping's sight check) is named in the field facts by the object it targets; candidate key -> item
        public readonly Dictionary<string, string> ObservedItems = new Dictionary<string, string>(StringComparer.Ordinal);
        // The upper LLM's valuable-kind changes (user decision 2026-11-08): item -> valuable or not; kept until changed.
        public readonly Dictionary<string, bool> Valuable = new Dictionary<string, bool>(StringComparer.Ordinal);
        // 3차 실기 t1415-1479 (A) + 검수 고칠 것 1·3·4: the planned ways of list targets (candidate key -> result: the target's cell,
        // its label, the tool-short reduction). A found way is not planned again for FoundSeconds while the body is within the
        // plan's distance rule (max(6, distance/8) tiles) and the planned mining damage has not risen. A dead end is the member's
        // failure memory's (a way not found, PlanNone; a far walk's stop, TripStop): its target is left out of the list while
        // that record holds (AIWayLayer.Memory) — the memo keeps its label and reduction for the "갈 수 없는 대상" fact
        public readonly Dictionary<string, RouteMemo> Routes = new Dictionary<string, RouteMemo>(StringComparer.Ordinal);
        // this build's leave-out: the cells the memory left out when it began (one answer in the build), the keys found dead in it
        public HashSet<(int x, int y)> OutTiles = new HashSet<(int x, int y)>(); public readonly HashSet<string> NotedThisBuild = new HashSet<string>(StringComparer.Ordinal);
        public float LastX, LastY;   // the body when last observed (Observe), tiles
        // (A, B, D) the goal's targets this build: offerable ones inside the list per branch, direct ones, and their keys as
        // a signature (the "goal ways" a look saw)
        public readonly Dictionary<string, int> GoalWaysGather = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> GoalWaysTravel = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> GoalDirectBy = new Dictionary<string, int>(StringComparer.Ordinal);   // 검수 작은 것 g: per item, from the sent choices
        public readonly Dictionary<string, int> DeadEndsBy = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly Dictionary<string, string> GoalRoles = new Dictionary<string, string>(StringComparer.Ordinal);
        public string GoalWaySig = "";
        // (C) 검수 반영 (HEAD decision): the hold made after RepeatLimit empty looks stays until the list content changes in a way
        // that matters — a new offerable goal way, the body moved HoldMoveTiles, the planned mining damage changed, the goal
        // changed (a new State.Browse) — not on any action
        public bool Hold; public string HoldSig = ""; public float HoldX, HoldY; public int HoldDamage;
        // 재확인 R1 (HEAD decision): the hold also ends when the upper LLM answers the report sent after it (any answer), and
        // HoldMaxSeconds after it began; R2: the dead goal ways at the hold (an expired one coming back is not a new way)
        public float HoldAt; public bool HoldReportDue, HoldReportWaiting, HoldAnswered; public int HoldReportId = -1;
        public HashSet<string> HoldDeadKeys = new HashSet<string>(StringComparer.Ordinal);
        public float BuildStart;   // 재확인 R4: when this build began (ways planned in it are said by the route planning)
    }
    public sealed class RouteMemo { public float At; public bool Found; public string Why = "", Label = ""; public float FromX, FromY, TargetX, TargetY; public int Damage, Red; }
    static float Dist(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
    public const float FoundSeconds = 10f;
    public const float HoldMaxSeconds = 90f;
    public static float PlanDistanceRule(float fx, float fy, float tx, float ty) => Math.Max(6f, Dist(fx, fy, tx, ty) / 8f);
    private static bool Holds(State s, RouteMemo m, float now, float span)
        => now - m.At < span && Dist(s.LastX, s.LastY, m.FromX, m.FromY) <= PlanDistanceRule(m.FromX, m.FromY, m.TargetX, m.TargetY) && AIBrain.PlanDamageNow <= m.Damage;
    static Unity.Mathematics.int2 TileOf(RouteMemo m) => new Unity.Mathematics.int2((int)Math.Round(m.TargetX), (int)Math.Round(m.TargetY));
    // (A) the result of planning a deferred list target's way (AIBrain.Candidates PreparePublishedRoutes)
    // the body now (the route planning runs before this build's Observe; a memo's place must be where it was planned)
    private static void RefreshPos(State s)
    {
        if (s.Server == null) return;
        try { var bp = AIBody.Pos(s.Server, s.Player); s.LastX = bp.x; s.LastY = bp.z; } catch (Exception) { }
    }
    // says: what the plan said of the way (a whole way or a first leg is a way found for the memo; only a whole way lets the target's
    // way not found go)
    public static void RouteResult(string key, WayPlanSays says, string why, int tx, int ty, string label, int red)
    {
        if (string.IsNullOrEmpty(key)) return;
        var s = Sync(); RefreshPos(s);
        s.Routes[key] = new RouteMemo { At = Time.realtimeSinceStartup, Found = says != WayPlanSays.None, Why = why ?? "", Label = label ?? "", FromX = s.LastX, FromY = s.LastY, TargetX = tx, TargetY = ty, Damage = AIBrain.PlanDamageNow, Red = red };
        AIWayLayer.Memory.Planned(new Unity.Mathematics.int2(tx, ty), says, why, key);
        if (says == WayPlanSays.None) s.NotedThisBuild.Add(key);   // found dead in this build: out of this build's list at once
    }
    private static bool IsUnreachable(State s, string key)
        => key != null && s.Routes.TryGetValue(key, out var m) && !m.Found && AIWayLayer.Memory.PlanNoneOut(TileOf(m), alsoTrip: true);
    // 검수 고칠 것 3: a way planned a moment ago (found or not) is not planned again before the next build needs it — a dead end
    // while its record holds, unless a better tool is held than the one it was planned with
    public static bool PlanCached(string key)
    {
        var s = Sync(); float now = Time.realtimeSinceStartup;
        if (key == null || !s.Routes.TryGetValue(key, out var m)) return false;
        if (m.Found && Holds(s, m, now, FoundSeconds)) return true;
        return IsUnreachable(s, key) && !AIWayLayer.Memory.PlanNoneToolRecheck(TileOf(m));
    }
    // 검수 작은 것 a: memos that no longer hold are dropped (a dead end's while its target's record lives)
    private static void PruneRoutes(State s, float now)
    {
        var gone = new List<string>();
        foreach (var kv in s.Routes) if (kv.Value.Found ? !Holds(s, kv.Value, now, FoundSeconds) : AIWayLayer.Memory.PlanNoneFact(TileOf(kv.Value), alsoTrip: true) == null) gone.Add(kv.Key);
        foreach (var k in gone) s.Routes.Remove(k);
    }
    // the goal targets this build leaves out as dead ends noted before it began (one noted in this build says it in its own blocked line: 재확인 R4)
    private static bool LeftOutBefore(State s, ExpeditionTarget t, out WayFail rec)
    {
        rec = null;
        if (!s.OutTiles.Contains((t.X, t.Y))) return false;
        rec = AIWayLayer.Memory.PlanNoneFact(new Unity.Mathematics.int2(t.X, t.Y), alsoTrip: true);
        return rec != null && rec.At < s.BuildStart;
    }
    // 검수 고칠 것 4: the goal ways left out as dead ends, as one "갈 수 없는 대상" line ("" none), and the easiest tool-short
    // reduction among them (0 none) for the better-pick preparation
    public static string ExcludedGoalNote(ExpeditionQuery q)
    {
        var s = Sync(); var parts = new List<(ExpeditionTarget Target, string Part)>();
        foreach (var (t, rec) in LeftOutGoals(q))
            parts.Add((t, (s.Routes.TryGetValue(t.Key, out var m) && m.Label != "" ? m.Label : t.Description) + ": " + rec.Ev.Blocks + UntilSep + WayNotes.UntilSay(rec.Reason, AIWayLayer.Memory.ReleaseIn(rec))));
        string text = LeftOutLine(parts);
        if (q != null) { q.LeftOut = parts; q.LeftOutNote = text; }
        return text;
    }
    // a part's 'what lets it go' follows its last UntilSep (WayNotes.UntilSay has none in it)
    const string UntilSep = " — ";
    // the line of left-out goal ways: their count, the first three parts, how many more ("" none). Never cut: the parts that share the same
    // 'what lets it go' are said together and it once after them, ' · ' inside a group and '; ' between groups
    // ("A: … · B: … — 풂 말; C: … — 다른 풂 말 외 2곳")
    static string LeftOutLine(List<(ExpeditionTarget Target, string Part)> parts)
    {
        int n = parts.Count; if (n == 0) return "";
        var untils = new List<string>(); var heads = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        for (int i = 0; i < n && i < 3; i++)
        {
            string p = parts[i].Part; int at = p.LastIndexOf(UntilSep, StringComparison.Ordinal);
            string head = at > 0 ? p.Substring(0, at) : p, until = at > 0 ? p.Substring(at + UntilSep.Length) : "";
            if (!heads.TryGetValue(until, out var l)) { heads[until] = l = new List<string>(); untils.Add(until); }
            l.Add(head);
        }
        var said = new List<string>(); int shown = 0;
        foreach (var u in untils) { said.Add(string.Join(" · ", heads[u]) + (u == "" ? "" : UntilSep + u)); shown += heads[u].Count; }
        return $"목록에서 뺀 목표 길 {n}곳(길 없음 확인): " + string.Join("; ", said) + (n > shown ? $" 외 {n - shown}곳" : "");
    }
    // the goal targets this build leaves out as dead ends noted before it began, with their records
    static List<(ExpeditionTarget t, WayFail rec)> LeftOutGoals(ExpeditionQuery q)
    {
        var s = Sync(); var l = new List<(ExpeditionTarget, WayFail)>();
        if (q == null) return l;
        foreach (var t in q.Targets) if (q.GoalItemOf(t) != null && LeftOutBefore(s, t, out var rec)) l.Add((t, rec));
        return l;
    }
    // the targets of the line this build said, as their key and cell (the gather script says them in '잠시 뺀 것':
    // GatherFacts.LeftTargets); none when the build said no line
    public static List<(string key, int x, int y)> LeftOutGoalCells(ExpeditionQuery q)
    {
        var l = new List<(string, int, int)>();
        if (q?.LeftOut != null) foreach (var (t, _) in q.LeftOut) l.Add((t.Key, t.X, t.Y));
        return l;
    }
    // a block note ("갈 수 없는 대상") whose left-out goal ways' line — the one this build said (q.LeftOutNote) — keeps only the targets a
    // request does not say elsewhere (said: their keys): made again from the build's parts of the others, or gone with its join when
    // none is left. A note without that line is returned as it is
    public static string BlockNoteWithout(string blockNote, ExpeditionQuery q, ICollection<string> said)
    {
        blockNote = blockNote ?? "";
        if (q?.LeftOut == null || string.IsNullOrEmpty(q.LeftOutNote) || said == null || said.Count == 0) return blockNote;
        int at = blockNote.IndexOf(q.LeftOutNote, StringComparison.Ordinal); if (at < 0) return blockNote;
        string rest = LeftOutLine(q.LeftOut.FindAll(p => !said.Contains(p.Target.Key)));
        if (rest != "") return blockNote.Remove(at, q.LeftOutNote.Length).Insert(at, rest);
        const string join = " / ";   // the parts' join of the block note (AIBrain.Candidates, SetBlockNote)
        int end = at + q.LeftOutNote.Length;
        if (end + join.Length <= blockNote.Length && string.CompareOrdinal(blockNote, end, join, 0, join.Length) == 0) return blockNote.Remove(at, q.LeftOutNote.Length + join.Length);
        if (at >= join.Length && string.CompareOrdinal(blockNote, at - join.Length, join, 0, join.Length) == 0) return blockNote.Remove(at - join.Length, join.Length + q.LeftOutNote.Length);
        return blockNote.Remove(at, q.LeftOutNote.Length);
    }
    public static int ExcludedToolRed(ExpeditionQuery q)
    {
        var s = Sync(); int red = 0;
        foreach (var t in q.Targets)
            if (q.GoalItemOf(t) != null && s.Routes.TryGetValue(t.Key, out var m) && !m.Found && m.Red > 0 && s.OutTiles.Contains((t.X, t.Y)) && AIWayLayer.Memory.PlanNoneFact(new Unity.Mathematics.int2(t.X, t.Y), alsoTrip: false) != null)
                red = red == 0 ? m.Red : Math.Min(red, m.Red);
        return red;
    }
    private static State Sync()
    {
        var s = AIAgent.Cur.Get<State>(AISlot.Expedition);
        if (s.World != AIPlayerSpikeMod.WorldId)
        { s = new State { World = AIPlayerSpikeMod.WorldId }; AIAgent.Cur.Slots[AISlot.Expedition] = s; LoadValuable(s); }
        if (!ReferenceEquals(s.Goal, AIGoals.Goal))
        {
            if (s.Goal != null && s.Work.TryGetValue(s.Goal, out var previous))
            {
                previous.Acquired = Math.Max(previous.Acquired, SecuredOf(s, s.Goal));   // 잃은 광석: what a down took and did not come back is not secured
            }
            s.Goal = AIGoals.Goal; s.Cursor = new ExpeditionCursor(); s.Browse = new ExpeditionBrowseMemory(); s.Offered.Clear(); s.Suspended = null; s.BrowseTargets = 0; s.Hold = false;
            if (!s.GoalStarts.ContainsKey(s.Goal)) s.GoalStarts[s.Goal] = s.Ledger.Acquired(s.Goal.item.ToString());
            if (s.Goal.kind == GoalKind.Gather && !s.Work.ContainsKey(s.Goal))
                s.Work[s.Goal] = new WorkRecord { Goal = s.Goal, Start = s.GoalStarts[s.Goal], Location = s.Goal.where, Selection = "아직 선택하지 않음" };
            s.LimitOwnerError = "";
            if (s.Goal.maxCount >= 0)
            {
                var owners = AIPlanner.Cur.Orders.Carried(s.Goal.source);
                var owner = owners.Find(o => o.Id == s.Goal.maxOrder);
                if (s.Goal.maxOrder < 0 && owners.Count == 1) owner = owners[0];
                if (owner == null) s.LimitOwnerError = "명시 상한의 원래 부탁을 확정하지 못함. max_order와 따르는 원부탁을 상위가 다시 지정해야 함";
                else
                {
                    string key = owner.Id + "|" + s.Goal.item;
                    if (s.Limits.TryGetValue(key, out var old) && old.Maximum != s.Goal.maxCount)
                        s.LimitOwnerError = "같은 원부탁의 사용자 명시 상한을 새 계획만으로 변경할 수 없음";
                    else if (old == null) s.Limits[key] = new ExpeditionLimit {OrderId=owner.Id, Item=s.Goal.item.ToString(), Maximum=s.Goal.maxCount};
                }
            }
        }
        return s;
    }
    private static bool Gather(AICandidate c) => c != null && (c.kind == "gather_group" || c.kind == "mine" || c.kind == "root" || c.kind == "break" || c.kind == "pickup" || c.kind == "edgepickup" || c.kind == "farm" && c.actionMode == "harvest");
    private static bool Receives(AICandidate c) => Gather(c) || c != null && (c.kind == "dig" || c.kind == "edgemat");
    private static bool Travel(AICandidate c) => c != null && (c.kind == "explore" || c.kind == "travel" || c.kind == "travel_turn" || c.kind == "dig" || c.kind == "retreat");
    private static bool MainWork(AICandidate c) => c != null && (c.progress || AIGoals.Goal.kind == GoalKind.Explore && Travel(c));
    public static bool Active => Sync().Cursor.Open;
    public static ExpeditionQuery BeginBuild()
    {
        var s = Sync(); float now = Time.realtimeSinceStartup;
        var q = new ExpeditionQuery(s.Cursor, AIAgent.Cur.Id, AIPlayerSpikeMod.WorldId, AIGoals.GoalRevision);
        RefreshPos(s); PruneRoutes(s, now); s.BuildStart = now;
        if (s.Server != null && s.Body.Moved(s.LastX, s.LastY)) BodyDid(s);   // 가방상자 실기5 고칠 것 3: before this build reads the looks
        // (A) known dead ends are not in the list: the memory's cells as this build began, and the keys found dead in it
        s.OutTiles = AIWayLayer.Memory.PlanNoneTiles(alsoTrip: true); s.NotedThisBuild.Clear();
        q.Excluded = key => s.NotedThisBuild.Contains(key) || q.Find(key) is ExpeditionTarget t && s.OutTiles.Contains((t.X, t.Y));
        return q;
    }
    public static void Observe(World server, Entity player)
    {
        var s = Sync(); s.Server = server; s.Player = player; { var bp = AIBody.Pos(server, player); s.LastX = bp.x; s.LastY = bp.z; }
        var inv = new Dictionary<string, int>(); foreach (var kv in AIBody.InventoryCounts(server, player)) inv[kv.Key.ToString()] = kv.Value;
        var before = new Dictionary<string,long>(); foreach (var kv in inv) before[kv.Key] = s.Ledger.Acquired(kv.Key);
        s.Ledger.ObserveInventory(inv, s.Skill != null && Receives(s.Current));
        foreach (var kv in before)
        {
            long delta = s.Ledger.Acquired(kv.Key) - kv.Value;
            if (delta <= 0) continue;
            foreach (int owner in s.BodyOwners)
            { string key = owner + "|" + kv.Key; s.OrderAcquired.TryGetValue(key,out long prior); s.OrderAcquired[key] = prior + delta; }
        }
        // 3차 실기 작은 것: the same count as the goal line and the report's step.acquired (AIGoals.StepAcquired: the larger of the
        // bag increase and the observed gathering), not the observed gathering alone ("실제 누적 1; 목표 부족 19" beside acquired 5)
        // 목표 수 규칙: the same counts as AIGoals.StepProgress (one bag range for total and more)
        if (s.Work.TryGetValue(s.Goal, out var work) && ReferenceEquals(s.Goal, AIGoals.Goal) && AIGoals.StepProgress(server, player, out var gcHave, out long gcGot, out _, out _)) { work.Acquired = gcGot; work.HaveTotal = gcHave.Total; }
    }
    public static long Gathered(AIGoal goal, int net)
    {
        var s = Sync();
        return Math.Max(Math.Max(0, net), SecuredOf(s, goal));
    }
    // 잃은 광석 (2026-11-13, Core/AIExpeditionRules.cs StepLoss): gathered since the step started, less what a down took of it
    // that has not come back into the bag
    private static long SecuredOf(State s, AIGoal goal)
    {
        string item = goal.item.ToString();
        long gained = s.Ledger.Acquired(item) - (s.GoalStarts.TryGetValue(goal, out long begin) ? begin : 0);
        s.GoalLoss.TryGetValue(goal, out var loss);
        return StepLoss.Secured(gained, loss, s.Ledger.Returned(item));
    }
    // 잃은 광석: at the stand-up after a down (AIVitals.LossAtStandUp) — what the down took from the bag. The running gather
    // step's secured count loses its share of it until it comes back into the bag (the own grave opened).
    public static void DownLoss(IDictionary<string, int> lost)
    {
        var s = Sync(); var g = s.Goal;
        if (g == null || g.kind != GoalKind.Gather || lost == null || !lost.TryGetValue(g.item.ToString(), out int n) || n <= 0) return;
        string item = g.item.ToString();
        if (!s.GoalLoss.TryGetValue(g, out var loss)) s.GoalLoss[g] = loss = new StepLoss();
        long before = SecuredOf(s, g);
        loss.Down(n, before, s.Ledger.Returned(item));
        AIPlayerSpikeMod.Log($"GOAL count: the down took {item} {n} from the bag; secured since the step started {before} -> {SecuredOf(s, g)} (counted again when it comes back into the bag)");
    }
    public static void EnforceExplicitLimit(World server, Entity player, float now)
    {
        var s = Sync();
        if (ActiveLimits().Count == 0 || !Receives(s.Current)
            || s.Skill == null || s.Skill != AIBody.Current || s.Skill.Status != SkillStatus.Running) return;
        string why = AIGathering.LimitReason(server, player, s.Current);
        if (why == null) return;
        AIBody.Stop(server, player, now, "사용자 명시 확보 조건: " + why);
        AIBrain.ObserveExecution("명시 확보 조건으로 추가 몸 입력 보류: " + why + ". 원래 목표는 유지하며 가능한 다른 행동·상위 조건 조정을 판단.");
    }
    // 실기 D13: the host said an open request again and the repeat took its place (AIHostOrders.Add): the explicit limits
    // the earlier one owned, what they counted, and the running body's owners move to the repeat's id.
    public static void OrderRenamed(int oldId, int newId)
    {
        var s = Sync();
        AIHostOrders.RenameKeys(s.Limits, oldId, newId);
        foreach (var l in s.Limits.Values) if (l.OrderId == oldId) l.OrderId = newId;
        AIHostOrders.RenameKeys(s.OrderAcquired, oldId, newId);
        if (s.BodyOwners.Remove(oldId)) s.BodyOwners.Add(newId);
    }
    public static string BindPlanLimits(List<PlanStep> steps, List<HostOrder> carry)
    {
        var s = Sync();
        var additions = new Dictionary<string,ExpeditionLimit>();
        for (int i=0; i<steps.Count; i++)
        {
            var step=steps[i]; if (step.MaxCount < 0) continue;
            HostOrder owner = step.MaxOrder > 0 ? carry.Find(o=>o.Id==step.MaxOrder && o.Open) : carry.Count==1 ? carry[0] : null;
            if (owner == null) return "명시 max_count의 원부탁이 모호함. 따르는 원부탁의 max_order를 지정해야 하며, 원부탁 없이 임의 상한을 만들 수 없음";
            if (!AIGoals.TryItemPublic(step.Item ?? "",out ObjectID item,out _)) return "명시 상한 품목을 확인하지 못함: "+step.Item;
            string key=owner.Id+"|"+item;
            s.Limits.TryGetValue(key,out var old); if (old==null) additions.TryGetValue(key,out old);
            if (old!=null && old.Maximum!=step.MaxCount)
                return "원부탁 #"+owner.Id+"의 사용자 상한 "+old.Maximum+"을 계획으로 변경할 수 없음. 사용자의 명시 조건 변경을 먼저 반영해야 함";
            if (old==null) additions[key]=new ExpeditionLimit {OrderId=owner.Id,Item=item.ToString(),Maximum=step.MaxCount};
            step.MaxOrder=owner.Id;   // 목표 수 규칙 F6: changed in place, so the step keeps every other field (CountIs) — it was a new PlanStep without them
        }
        foreach (var addition in additions) s.Limits[addition.Key]=addition.Value;
        return null;
    }
    public static IReadOnlyList<ExpeditionLimit> ActiveLimits()
    {
        var s=Sync(); var active=Limits(s, out var keys);
        for (int i=0; i<keys.Count; i++) if (keys[i]!=null) { s.OrderAcquired.TryGetValue(keys[i],out long acquired); active[i].Acquired=acquired; }
        return active;
    }
    // the limits in force with their keys (null: the one of an unresolved owner); the acquired counts as last set (ActiveLimits
    // sets them; the report reads the ones PrepareReport set)
    private static List<ExpeditionLimit> Limits(State s, out List<string> keys)
    {
        var active=new List<ExpeditionLimit>(); keys=new List<string>();
        var owners=AIPlanner.Cur.Orders.Carried(s.Goal.source);
        foreach (var pair in s.Limits)
        {
            var limit=pair.Value; var owner=AIPlanner.Cur.Orders.Find(limit.OrderId);
            if (owner==null || !owner.Open) continue;
            if (!owners.Exists(o=>o.Id==limit.OrderId) && !(s.Skill!=null && s.Skill.Status==SkillStatus.Running && s.BodyOwners.Contains(limit.OrderId))) continue;
            active.Add(limit); keys.Add(pair.Key);
        }
        // A direct caller with unresolved ownership never silently gets an unlimited execution.
        if (s.LimitOwnerError!="" && s.Goal.maxCount>=0)
        { active.Add(new ExpeditionLimit {OrderId=-1,Item=s.Goal.item.ToString(),Maximum=s.Goal.maxCount,Acquired=Gathered(s.Goal,0)}); keys.Add(null); }
        return active;
    }
    private static AICandidate Nav(State s, string op, string value, string description, string lower = null, string upper = null)
    {
        var n = new ExpeditionNav { Owner = AIAgent.Cur.Id, World = s.World, GoalRevision = AIGoals.GoalRevision, CursorRevision = s.Cursor.Revision, Op = op, Value = value, Lower = lower, Upper = upper };
        string key = "expedition_nav:" + n.CursorRevision + ":" + op + ":" + value;
        s.Offered[key] = n;
        return new AICandidate { kind = "expedition_nav", key = key, expeditionNav = n, desc = description };
    }
    // D17 (2026-11-09): the choices actually sent after the goal refinement and the tree-only rule. The compact field
    // observation counts "선택지에 있음" from these, not from the composed list (a left-out dirt wall was reported there).
    public static void ChoicesSent(List<AICandidate> sent)
    {
        var s = Sync(); if (sent != null) s.LastChoices = sent;   // 가방상자 검수 2 s14: no chest open mode (its FieldPaused is gone)
        // 검수 작은 것 g: the direct goal choices are counted from what is actually sent (after the goal refinement and avoid zones)
        s.GoalDirectBy.Clear();
        if (sent != null) foreach (var c in sent) { string gi = GoalItemOfChoice(s.GoalRoles, c); if (gi != null) { s.GoalDirectBy.TryGetValue(gi, out int n); s.GoalDirectBy[gi] = n + 1; } }
        if (s.HoldReportDue) ReportHold(s);
        // 가방상자 실기결함 5: the bag menu's / life list's reports (repeat hold, empty farm step, repeated failure) go to the upper
        // LLM once (a real goal watched), all in one re-plan request: every one but the last as an event, the last asks the report
        var stalls = AIInventoryMenu.TakeStallReports(); stalls.AddRange(AILife.TakeStallReports());
        bool watched = s.Server != null && AIGoals.Goal.IsReal && AIPlanner.IsWatching;
        for (int i = 0; i < stalls.Count; i++)
        {
            AIPlayerSpikeMod.Log("EXPEDITION: menu repeat hold" + (watched ? "; upper report: " : "; no watched goal: ") + stalls[i]);
            if (!watched) continue;
            if (i < stalls.Count - 1) AIPlanner.AddEvent(stalls[i], true);
            else AIPlanner.RequestReplan(s.Server, s.Player, stalls[i]);
        }
    }
    // (C) the stall report, once per (goal, goal ways, dead ends) while a real goal is watched; the report sent after it
    // carries the request (Sent), and its answer releases the hold (UpperAnswered)
    private static void ReportHold(State s)
    {
        s.HoldReportDue = false;
        float now = Time.realtimeSinceStartup;
        int dead = 0; foreach (var v in s.DeadEndsBy.Values) dead += v;
        string facts = AIStallText.ListStall(s.Browse.EmptyCloses, GoalWaysText(), AIBrain.BlockNoteNow, s.Browse.LastLook(now));
        bool report = s.Server != null && AIGoals.Goal.IsReal && AIPlanner.IsWatching && s.Ledger.ShouldReport("list-stall:" + AIGoals.GoalRevision + ":" + s.GoalWaySig + ":" + dead);
        AIPlayerSpikeMod.Log($"EXPEDITION: list open held after {s.Browse.EmptyCloses} looks closed without a choice and no body action{(report ? "; upper report" : "; same facts already reported or no watched goal")}: {facts}");
        if (!report) return;
        s.HoldReportWaiting = true;
        AIPlanner.RequestReplan(s.Server, s.Player, facts);
    }
    // 재확인 R1: the upper LLM answered a report (any answer, applied or not); the report sent after the hold's request is the
    // one that carried it
    public static void UpperAnswered(int reportId)
    {
        var s = Sync();
        if (s.Hold && s.HoldReportId >= 0 && reportId >= s.HoldReportId) s.HoldAnswered = true;
        AIInventoryMenu.UpperAnswered(); AILife.UpperAnswered();   // 가방상자 실기결함 5: an answer ends a menu repeat hold
        AIBaseWidenRun.UpperAnswered();   // 기지 넓히기 고침3 (HEAD): an answer ends this member's received (받음) instructions as the host's work to widening
        AIFirstRepair.Answered();   // 수리대 챙기기 (설계 2.3 잠금 (a)): an answer ends this member's wait on a report that carried first_repair_station
    }
    // combatTrim (전투 판단지연 ①, AICombatMode.TrimForCombat): a trimmed combat build — its catalog holds only what the combat
    // build looked at, so the list's state (observed resources, catalog, goal ways, the open hold, the "open" entry) keeps the last
    // full build's; only what decides the build's own choices runs (common-kind spacing, explicit caps, the nearest goal targets
    // direct and the other catalog targets into the list)
    // KeepGoalDirect (채집 스크립트 2026-11-11): every choice that moves the goal stays a direct choice (the script picks among
    // the built choices and does not walk the list). Set by the brain right before its Compose call and cleared right
    // after it (the same preparation step: no other character's build runs in between); false: the list as before.
    public static bool KeepGoalDirect;
    public static List<AICandidate> Compose(World server, Entity player, AIObservation o, List<AICandidate> list, ExpeditionQuery query = null, bool travelMoving = false, bool combatTrim = false)
    {
        var result = ComposeChoices(server, player, o, list, query, travelMoving, combatTrim);
        Sync().LastChoices = result;
        return result;
    }
    private static List<AICandidate> ComposeChoices(World server, Entity player, AIObservation o, List<AICandidate> list, ExpeditionQuery query, bool travelMoving, bool combatTrim = false)
    {
        Observe(server, player); var s = Sync();
        if (!combatTrim)
        {
            s.Opportunities.Clear(); s.OpportunityDescriptions.Clear(); s.HiddenVisible.Clear();
            s.ObservedItems.Clear();   // N13
            foreach (var c in list)
                if (Gather(c) && c.itemId == ObjectID.None && (c.resources == null || c.resources.Length == 0) && c.key != null)
                {
                    var id = AIGathering.ObservedItem(server, c);
                    if (id != ObjectID.None) s.ObservedItems[c.key] = id.ToString();
                }
        }
        // 항목6: while a corridor run moves, a common resource kind is offered only when its interval is due.
        s.Pacer.Sync(AIGoals.GoalRevision);
        foreach (var c in list) if (Gather(c)) s.Pacer.Learn(c.itemId.ToString());
        if (travelMoving)
        {
            // User decision (2026-11-08, F2): before its interval a common kind is not a choice in any call while moving.
            // A choice without a known item (검수 F2b) is never held back.
            var planItems = PlanItems(s); float now = Time.realtimeSinceStartup;
            list.RemoveAll(c => Gather(c) && c.itemId != ObjectID.None && AIReportRelevance.Why(c.itemId.ToString(), planItems, s.Valuable) == null && !s.Pacer.Offerable(c.itemId.ToString(), now));
        }
        if (query == null)
        {
            // Compatibility callers already have concrete candidates. The normal build passes its cheap catalog.
            query = BeginBuild();
            foreach (var candidate in list)
                if (Gather(candidate) || Travel(candidate) && candidate.kind != "retreat" && candidate.kind != "travel_turn" && candidate.entity == Entity.Null && candidate.life == null)
                    query.Add(candidate.key, Gather(candidate) ? "gather" : "travel", Gather(candidate) ? candidate.itemId.ToString() : candidate.kind,
                        candidate.tile.x, candidate.tile.y, candidate.desc);
        }
        if (query.Revision != s.Cursor.Revision || query.Owner != AIAgent.Cur.Id || query.World != s.World || query.GoalRevision != AIGoals.GoalRevision)
            throw new InvalidOperationException("Expedition context changed during candidate preparation");
        if (!combatTrim)   // 전투 판단지연 ①: the catalog state and the observed-resource facts keep the last full build's
        {
            s.BrowseTargets = query.OfferableCount;   // (A) known dead ends are not list targets
            s.CatalogIds.Clear();
            foreach (var target in query.Targets) if (target.Branch == "gather") s.CatalogIds.Add(target.Item + "@" + target.X + "," + target.Y);
            var sigRows = new List<(string, string)>(); foreach (var target in query.Targets) sigRows.Add((target.Branch, target.Item));
            s.CatalogSig = ExpeditionBrowseMemory.Signature(sigRows);
            s.LimitFacts = AIGathering.LimitNote(server, player);
            if (s.LimitOwnerError!="" && s.Ledger.ShouldReport("limit-owner:"+s.Goal.source+":"+s.LimitOwnerError))
                AIPlanner.RequestReplan(server,player,s.LimitOwnerError);
            var location = AIBody.TileOf(o.pos); s.LastLocation = location.x + "," + location.y;
            // 검수 F4: one fact per resource ("<item>@x,y"), so a group and its members, a regrouped vein or a changed pile
            // count are the same facts.
            var opportunityFacts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c in list) if (Gather(c))
            {
                bool any = false;
                foreach (var fact in ResourceIds(c)) if (opportunityFacts.Add(fact)) { s.Opportunities.Add(fact); any = true; }
                if (any) s.OpportunityDescriptions.Add(c.desc);
            }
            // Navigation defers route evaluation, never the fact that the character observed a resource.
            // Keep these identities in the existing report/acknowledgement ledger when their leaf is not prepared.
            var concreteKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var candidate in list) if (Gather(candidate)) concreteKeys.Add(candidate.key);
            foreach (var target in query.Targets)
                if (target.Branch == "gather" && !concreteKeys.Contains(target.Key))
                {
                    string fact = target.Item + "@" + target.X + "," + target.Y;
                    if (opportunityFacts.Add(fact))
                    {
                        s.Opportunities.Add(fact);
                        s.OpportunityDescriptions.Add(target.Description + " · 관측한 대상, 경로·실행 조건은 대상 선택 후 확인");
                    }
                }
            s.Opportunities.Sort(StringComparer.Ordinal);
        }
        list.RemoveAll(c => AIGathering.LimitReason(server, player, c) != null);
        // 사실 수정 2026-11-09: a walk whose stand tile is reached is over (the live options there say the state now); the
        // resume text says how old the suspended description is
        if (s.Suspended != null && ExpeditionResumeText.WalkArrived(s.Suspended.kind, s.Suspended.digWall, s.Suspended.tile.x, s.Suspended.tile.y, o.pos.x, o.pos.z))
        { AIPlayerSpikeMod.Log($"EXPEDITION: suspended walk to ({s.Suspended.tile.x},{s.Suspended.tile.y}) already reached; no resume choice"); s.Suspended = null; AIWayLayer.Facts.ClearResume(); }
        if (s.Suspended != null && AIActions.Stale(server, player, s.Suspended) == null && !list.Exists(c => c.key == "expedition_resume"))
        {
            float now = Time.realtimeSinceStartup;
            var target = TargetOf(s.Suspended, s.SuspendedAt);
            var way = AIWayLayer.Facts.WayTo(server, player, s.Suspended, now);
            if (!combatTrim && !AIInventoryMenu.Active) AIWayLayer.Facts.StoreResume(server, player, target, way, now);
            list.Add(new AICandidate { kind = "expedition_resume", key = "expedition_resume", resume = s.Suspended, progress = true, desc = ExpeditionResumeText.Desc(target, way, now - s.SuspendedAt) });
        }
        s.Offered.Clear();
        if (AIInventoryMenu.Active || AILife.BlocksInventoryView(server, player)) return list;
        // Only registered world leaves move into the existing browser. Explicit destinations, current work,
        // urgent reactions and visible collection groups keep their direct entries.
        // review 고칠 것-1 (2026-11-08): the nearest visible targets of a gather / craft step's own items stay direct choices
        // (the field model sees the goal on the screen without opening the list); farther ones stay in the list, whose
        // "open" then says it holds visible goal targets (HiddenVisibleItems -> AIFieldChoices)
        var goalDirect = new HashSet<AICandidate>();
        float px = o.pos.x, pz = o.pos.z;
        float D2(AICandidate c) { float dx = c.tile.x - px, dz = c.tile.y - pz; return dx * dx + dz * dz; }
        bool TargetKind(AICandidate c) => c.kind == "mine" || c.kind == "break" || c.kind == "root" || c.kind == "pickup";
        if (AIFieldChoices.StepGathers(s.Goal.kind))   // D6: a smelt put short of ore keeps its nearest ore targets direct
        {
            var near = list.FindAll(c => c.progress && query.Contains(c.key) && TargetKind(c));
            near.Sort((a, b) => D2(a).CompareTo(D2(b)));
            for (int i = 0; i < near.Count && i < DirectGoalTargets; i++) goalDirect.Add(near[i]);
        }
        // re-review f (2026-11-08): visible targets of unfilled secondary goals are reachable like the main goal's — the nearest
        // DirectExtraTargets (by what they yield: gives, else the item) stay direct too (bounded: 3 main + 3 secondary)
        if (s.Goal.kind != GoalKind.None && ExtraGoalItems.Count > 0)
        {
            bool Extra(AICandidate c) => c.gives != null && c.gives.Count > 0 ? c.gives.Exists(x => ExtraGoalItems.Contains(x.ToString())) : ExtraGoalItems.Contains(c.itemId.ToString());
            var nearX = list.FindAll(c => !goalDirect.Contains(c) && query.Contains(c.key) && TargetKind(c) && Extra(c));
            nearX.Sort((a, b) => D2(a).CompareTo(D2(b)));
            for (int i = 0; i < nearX.Count && i < DirectExtraTargets; i++) goalDirect.Add(nearX[i]);
        }
        // 제작쪽 실기결함 4 (2026-11-13, 공용생활 실기 sp-idle 830~1614: 'IDLE inbase=n … action=wait' for ~290 s beside single ore
        // walls 3-9 tiles away): with no goal while the idle work picks (it reads only this build), the nearest single ore-wall
        // mine rows stay direct — before, every one moved into the list (no goal: no goal targets kept), so the idle work
        // never saw an ore. Its own range from where it started (impl-6 R-b, AIIdleWork.OreRows) still applies after.
        if (AITestSwitches.CraftScript && s.Goal.kind == GoalKind.None && AIBrain.IdleInCharge)
        {
            var tr = new AITileReader(server);
            var ores = new List<(string key, float d2)>();
            foreach (var c in list)
                if (c.kind == "mine" && !goalDirect.Contains(c) && query.Contains(c.key) && c.entity == Entity.Null)
                    try { if (tr.HasWall(c.tile, out _, out bool ore, out _) && ore) ores.Add((c.key, D2(c))); } catch { }
            var keep = IdleWorkParams.NearestOreKeys(ores, IdleWorkParams.Default.DirectOres);
            foreach (var c in list) if (keep.Contains(c.key)) goalDirect.Add(c);
            if (keep.Count > 0) AIPlaceGoal.LogChanged("idleores", $"EXPEDITION {AIAgent.Cur.Name}: idle work — the nearest {keep.Count} of {ores.Count} single ore walls stay direct choices ({string.Join(", ", keep)})");
        }
        // 채집 손 규칙 Q2 (handrule-design 1-2, H4): while the gather script keeps the goal's choices direct, the nearest few standing
        // mines of ore walls outside the goal stay direct too (the script reads only this build)
        if (KeepGoalDirect)
        {
            var offKeep = AIBrain.GatherHandOffOres(server, list, c => !goalDirect.Contains(c) && query.Contains(c.key) && c.entity == Entity.Null, px, pz);
            foreach (var c in list) if (offKeep.Contains(c.key)) goalDirect.Add(c);
        }
        var browseable = list.FindAll(c => query.Contains(c.key) && c.kind != "gather_group" && c.kind != "continue"
            && c.entity == Entity.Null && c.life == null && !goalDirect.Contains(c) && !(KeepGoalDirect && c.progress) && !c.pathBlocker   // D16: a cell blocking the goal's way stays direct
            && !(c.progress && (s.Goal.kind == GoalKind.Goto || s.Goal.kind == GoalKind.Home || s.Goal.kind == GoalKind.Grave)));   // 실기 D9: the walk to the own grave stays direct
        list.RemoveAll(c => browseable.Contains(c));
        if (combatTrim)
        {
            // 전투 판단지연 ①: the goal ways and the "open" entry keep the last full build's (the list is closed in combat). 검수 F3:
            // the open hold still ends on what a full combat build would see now (moved, mining damage, an upper answer, time;
            // the goal ways are the last full build's), so no hold outlives the fight that a full build would have released
            if (!s.Cursor.Open && s.Hold) ReleaseHold(s, Time.realtimeSinceStartup);
            return list;
        }
        // review 고칠 것-1: items of visible targets reachable only through the list (visible gather leaves and the deferred
        // walks / digs to a visible target, "보이는 채집 대상 X"), for the goal refinement
        s.HiddenVisible.Clear();
        var directKeys = new HashSet<string>(StringComparer.Ordinal); foreach (var c in list) directKeys.Add(c.key);
        // 재실기 고칠 것 1 (#32-#47) + 확인 G1: a catalog target that cannot be a leaf of the list now — a direct choice (the nearest
        // goal targets, a visible group, …) or a concrete choice no longer among the candidates (common-kind spacing while moving,
        // an explicit cap, repeated failures, a dig the body cannot do) — is not counted or offered at any level either (no row
        // that opens to an empty step). A deferred walk not planned yet stays (it becomes a leaf when its step is shown).
        var leafKeys = new HashSet<string>(StringComparer.Ordinal); foreach (var c in browseable) leafKeys.Add(c.key);
        query.NotLeaf = key =>
        {
            if (directKeys.Contains(key)) return true;
            var t = query.Find(key);
            return t != null && t.Source is AICandidate && !leafKeys.Contains(key);   // a target registered with its candidate
        };
        foreach (var t in query.Targets)
        {
            if (directKeys.Contains(t.Key) || query.IsHidden(t.Key)) continue;   // (A) a known dead end (or a target that is no leaf) is no visible goal way
            if (t.Branch == "gather" && !string.IsNullOrEmpty(t.Item)) s.HiddenVisible.Add(t.Item);
            else if (t.Branch == "travel" && t.Item == "dig" && (t.Description ?? "").StartsWith(VisibleTargetLabel))
            {
                string what = t.Description.Substring(VisibleTargetLabel.Length); int sp = what.IndexOf(' ');
                if (sp > 0) what = what.Substring(0, sp);
                if (what != "") s.HiddenVisible.Add(what);
            }
        }
        // (A, B, D) the goal's targets: offerable ones inside the list per item and branch, known dead ends per item
        s.GoalWaysGather.Clear(); s.GoalWaysTravel.Clear(); s.DeadEndsBy.Clear(); s.GoalRoles.Clear();
        foreach (var kv in query.GoalRoles) s.GoalRoles[kv.Key] = kv.Value;
        foreach (var kv in query.GoalWays("gather", directKeys)) s.GoalWaysGather[kv.Key] = kv.Value;
        foreach (var kv in query.GoalWays("travel", directKeys)) s.GoalWaysTravel[kv.Key] = kv.Value;
        var waySig = new List<string>(); var deadKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in query.Targets)
        {
            string gi = query.GoalItemOf(t); if (gi == null) continue;
            if (query.IsExcluded(t.Key)) { s.DeadEndsBy.TryGetValue(gi, out int d); s.DeadEndsBy[gi] = d + 1; deadKeys.Add(t.Key); }
            else if (!directKeys.Contains(t.Key)) waySig.Add(t.Key);
        }
        waySig.Sort(StringComparer.Ordinal); s.GoalWaySig = string.Join("|", waySig);
        if (!s.Cursor.Open)
        {
            // (C) 3차 실기 t1415-1479 + 검수 반영: RepeatLimit looks closed without a choice and no body action between them hold the
            // "open" whatever the goal rule says; the hold stays until the content changes in a way that matters (a new goal
            // way, the body moved HoldMoveTiles, the planned mining damage changed, the goal changed) — not on any action. The
            // upper LLM hears it once per (goal, goal ways, dead ends) while it watches a real goal.
            float now = Time.realtimeSinceStartup;
            if (!s.Hold && s.Browse.Repeated)
            {
                s.Hold = true; s.HoldSig = s.GoalWaySig; s.HoldX = s.LastX; s.HoldY = s.LastY; s.HoldDamage = AIBrain.PlanDamageNow;
                s.HoldAt = now; s.HoldDeadKeys = deadKeys; s.HoldAnswered = false; s.HoldReportWaiting = false; s.HoldReportId = -1;
                s.HoldReportDue = true;   // 재확인 R3: the report goes from ChoicesSent (the direct goal choices of this build are counted then)
            }
            if (s.Hold && !ReleaseHold(s, now)) return list;
            // D15: a list just closed without choosing anything, whose catalog is unchanged, is held for a while; its "open"
            // says what that look saw. F1: the held "open" is marked; the build keeps it while the list holds visible goal
            // targets (AIFieldChoices.HiddenGoal) or nothing else moves the goal (ListBrowseMemory.Apply).
            s.Browse.ForOpen(Time.realtimeSinceStartup, s.CatalogSig, out bool hold, out string seenNote);
            // 검수 작은 것 8: said once per hold (not every build while it lasts)
            if (AIInputTrim.LogChanged(ref s.HoldLogged, hold ? "held " + s.CatalogSig : "")) AIPlayerSpikeMod.Log("EXPEDITION: list open look unchanged (closed without a choice, catalog unchanged)");
            var open = Nav(s, "open", "", "채집·이동 목록 펼치기 — 대상 종류와 장소를 찾아보기. 현재 몸 행동은 계속." + seenNote);
            open.heldOpen = hold;
            list.Add(open); return list;
        }
        list.Add(Nav(s, "close", "", "채집·이동 목록 닫기 — 현재 행동·부탁 유지"));
        if (s.Cursor.Branch == "")
        {
            // 재실기 고칠 것 1: a branch with nothing it would show is not offered
            if (query.BranchCount("gather") > 0) list.Add(Nav(s, "branch", "gather", "채집 대상 찾아보기"));
            if (query.BranchCount("travel") > 0) list.Add(Nav(s, "branch", "travel", "통로·알고 있는 목적지 찾아보기"));
            if (query.BranchCount("gather") + query.BranchCount("travel") == 0) s.Browse.SawEmptyStep();
            return list;
        }
        list.Add(Nav(s, "back", "", "채집·이동 목록 뒤로"));
        list.Add(Nav(s, "root", "", "채집·이동 목록 처음으로"));
        // Reserve the later inventory entry as well as the controls already in list.
        query.Seal(Math.Min(query.MaxLeaves, Math.Max(2, 255 - list.Count - 1)));
        {
            // D15: what this look shows (said by the "open" choice after a close without a choice)
            var shown = new List<string>();
            foreach (var entry in query.Entries) if (entry.Op == "item") shown.Add(ExpeditionQuery.ItemWord(s.Cursor.Branch, entry.Value)); else if (entry.Op == "range") shown.Add("범위 묶음");
            int leaves = 0; foreach (var entry in query.Entries) if (entry.Target != null) leaves++;
            string branchWord = s.Cursor.Branch == "travel" ? "통로·목적지 갈래" : "채집 갈래";
            s.Browse.Saw(s.Cursor.Item == "" ? $"{branchWord}({(shown.Count == 0 ? "빈 목록" : string.Join("·", shown))})"
                : $"{branchWord} {ExpeditionQuery.ItemWord(s.Cursor.Branch, s.Cursor.Item)} 대상 {leaves}개");
            // (B) the look showed the goal's own way (a goal row or goal leaves)
            foreach (var entry in query.Entries)
                if (entry.Op == "item" && (entry.Value.StartsWith(ExpeditionQuery.GoalRowPrefix, StringComparison.Ordinal) || query.GoalRole(entry.Value) != null)
                    || entry.Target != null && query.GoalItemOf(entry.Target) != null) { s.Browse.SawGoal(); break; }
        }
        int stepEntries = 0;
        foreach (var entry in query.Entries)
        {
            if (entry.Target == null) { list.Add(Nav(s, entry.Op, entry.Value, entry.Text, entry.Lower, entry.Upper)); stepEntries++; }
            else
            {
                var candidate = browseable.Find(c => c.key == entry.Target.Key);
                if (candidate != null) { candidate.treeEntry = true; list.Add(candidate); stepEntries++; }   // tree-only 2026-11-08: a leaf of the open tree
            }
        }
        if (stepEntries == 0) s.Browse.SawEmptyStep();   // 재실기 고칠 것 1: leaving this step counts as an empty look
        return list;
    }
    public static string Stale(AICandidate c)
    {
        var s = Sync();
        if (c.kind == "expedition_resume") return c.resume == s.Suspended ? null : "재개할 원작업이 바뀜";
        if (c.expeditionNav == null) return null;
        string why = s.Cursor.Check(c.expeditionNav, AIAgent.Cur.Id, s.World, AIGoals.GoalRevision);
        if (why != null) return why;
        return s.Offered.TryGetValue(c.key, out var n) && ReferenceEquals(n, c.expeditionNav) ? null : "현재 목록에 없는 원정 경로";
    }
    public static string Navigate(AICandidate c)
    {
        string why = Stale(c); if (why != null) return why;
        var s = Sync();
        if (c.expeditionNav.Op == "open")
        {
            s.Browse.Opened(Time.realtimeSinceStartup, s.CatalogSig);   // D15
            s.Browse.NoteGoalWays(s.GoalWaySig);                        // (B) the goal ways this look starts from
        }
        else if (c.expeditionNav.Op == "close") s.Browse.Closed(Time.realtimeSinceStartup);
        else if (NavCloses(s, c.expeditionNav))
        {
            // 재실기 고칠 것 1 (#32-#47: gather → 'CopperOre 2곳' → empty step → 처음으로, ×4): walked MaxNavsWithoutLeaf times
            // without choosing a leaf — the program closes the list (an empty look)
            s.Browse.Closed(Time.realtimeSinceStartup);
            s.Cursor.Apply(new ExpeditionNav { Op = "close" });
            AIPlayerSpikeMod.Log($"EXPEDITION: list closed after {ListBrowseMemory.MaxNavsWithoutLeaf} navigations without choosing a leaf");
            return null;
        }
        s.Cursor.Apply(c.expeditionNav); return null;
    }
    // 재실기 고칠 것 1: counts this navigation (ListBrowseMemory.Navigated) with the level it leads to
    private static bool NavCloses(State s, ExpeditionNav n)
    {
        bool down = n.Op == "branch" || n.Op == "item" || n.Op == "range";
        string level = s.Cursor.Branch + "|" + s.Cursor.Item + "|" + s.Cursor.Ranges.Count + "|" + n.Op + ":" + n.Value + ":" + n.Lower + ":" + n.Upper;
        return s.Browse.Navigated(level, down, n.Op == "back");
    }
    public static AICandidate Resolve(AICandidate c) => c.kind == "expedition_resume" ? c.resume : c;
    public static void Starting(World server, Entity player, AICandidate c, AISkill skill, float now)
    {
        Observe(server, player); var s = Sync();
        // 검수 고칠 것-1: the resumed choice keeps the time its description was made (its text is that old)
        float chosenAt = s.Suspended != null && ReferenceEquals(c, s.Suspended) ? s.SuspendedAt : Time.realtimeSinceStartup;
        if (Receives(c) && MainWork(c) && s.Work.TryGetValue(s.Goal, out var work))
        { work.Selection = AIFieldText.Choice(c.kind, c.itemId.ToString(), c.tile.x, c.tile.y, c.resources?.Length ?? 1); work.Location = string.IsNullOrEmpty(s.Goal.where) ? "tile:" + c.tile.x + "," + c.tile.y : s.Goal.where; }
        if (!MainWork(c) && MainWork(s.Current) && s.Skill != null && s.Skill.Status == SkillStatus.Running && s.Suspended == null) { s.Suspended = s.Current; s.SuspendedAt = s.CurrentAt; }
        if (MainWork(c))
        { if (s.SideStarted >= 0) s.SideSeconds += now - s.SideStarted; s.SideStarted = -1; s.Suspended = null; AIWayLayer.Facts.ClearResume(); }
        else if (s.Goal.IsReal && s.SideStarted < 0) s.SideStarted = now;
        Choosing(server, player, c);
        if (s.Goal.kind == GoalKind.Home || s.Goal.kind == GoalKind.Goto)
            s.ReturnContext = "목적 " + s.Goal.Text + "; 후속 " + PlanText() + "; 출발 " + s.LastLocation;
        s.Current = c; s.CurrentAt = chosenAt; s.Skill = skill;
        s.BodyOwners.Clear(); foreach (var owner in AIPlanner.Cur.Orders.Carried(s.Goal.source)) s.BodyOwners.Add(owner.Id);
    }
    // A branch turn, continue, or a restart/reverse offered by the running corridor run keeps the same exploration
    // around the current place. Only a new departure (a new exploration start, a destination walk, a return, an
    // unseen target) is a choice to leave the site.
    private static IEnumerable<string> ResourceIds(AICandidate c)
    {
        if (c.resources != null && c.resources.Length > 0) return c.resources;
        string item = c.itemId == ObjectID.None && c.key != null && Sync().ObservedItems.TryGetValue(c.key, out string seen) ? seen : c.itemId.ToString();   // N13
        return new[] { item + "@" + c.tile.x + "," + c.tile.y };
    }
    internal static bool SameExploration(AICandidate c) => c != null && (c.kind == "travel_turn" || c.kind == "continue"
        || c.key != null && (c.key.StartsWith("travel:restart:", StringComparison.Ordinal) || c.key.StartsWith("travel:reverse:", StringComparison.Ordinal)));
    private static HashSet<string> PlanItems(State s)
    {
        var roots = new List<string>();
        void Add(string item) { if (!string.IsNullOrEmpty(item) && AIGoals.TryItemPublic(item, out ObjectID id, out _)) roots.Add(id.ToString()); }
        if (s.Goal != null && s.Goal.IsReal) { if (s.Goal.item != ObjectID.None) roots.Add(s.Goal.item.ToString()); Add(s.Goal.second); }
        var plan = AIPlanner.Cur.Plan;
        if (plan.Active)
        {
            if (plan.Current != null) { Add(plan.Current.Item); Add(plan.Current.Second); }
            foreach (var step in plan.Rest()) { Add(step.Item); Add(step.Second); }
        }
        return AIReportRelevance.PlanItems(roots);
    }
    public static void Choosing(World server, Entity player, AICandidate c)
    {
        var s = Sync();
        if (s.Cursor.Open) s.Browse.Used();   // D15: an action chosen while the list was open (the look was used)
        // (C) an action was chosen: the empty looks in a row start over (가방상자 실기결함 5: the menus' looks too) — 가방상자 실기5
        // 고칠 것 3: once it did something (BodyActionWatch: moved a tile, or ended done), not at the choice
        var at = AIBody.Pos(server, player);
        if (s.Body.Moved(at.x, at.z)) BodyDid(s);
        s.Body.Chosen(at.x, at.z); s.BodyBefore = AIBody.Current;
        if (SameExploration(c) || !Travel(c)) return;
        bool leaving = c.kind == "explore" || c.kind == "travel" || c.kind == "retreat" || !AIVision.CanSee(AIBody.Pos(server, player), c.tile);
        if (!leaving) return;
        // Only goal/plan items and valuable kinds are reported; each opportunity is reported once until reviewed.
        var planItems = PlanItems(s);
        var fresh = new List<string>(); var reasons = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var fact in s.Opportunities)
        {
            if (s.Ledger.Reviewed(fact)) continue;
            string item = AIReportRelevance.ItemOf(fact), why = AIReportRelevance.Why(item, planItems, s.Valuable);
            if (why == null || !s.Ledger.ShouldReport("leave:" + fact)) continue;
            fresh.Add(fact); reasons.Add(item + "=" + why);
        }
        if (fresh.Count > 0)
            AIPlanner.RequestReplan(server, player, "현장 이탈 선택 전에 미검토 자원 기회: " + string.Join(", ", fresh) + "; 관련 근거 " + string.Join(", ", reasons)
                + "; 위치 " + s.LastLocation + ". 재방문 이동이 필요해짐. 유효한 현장 행동은 계속 판단.", false);   // told once: not about the goal of the time
    }
    private static void BodyDid(State s) { s.Browse.BodyAction(); AIInventoryMenu.BodyAction(); AILife.BodyAction(); }
    public static void Ended(AISkill skill)
    {
        var s = Sync();
        RefreshPos(s);
        if (ReferenceEquals(skill, s.BodyBefore)) s.BodyBefore = null;   // 가방상자 실기5 고칠 것 3: the action replaced by the choice
        else if (s.Body.Ended(skill.Status == SkillStatus.Done, s.LastX, s.LastY)) BodyDid(s);
        if (s.Skill != skill) return;
        if (s.Server != null) Observe(s.Server, s.Player);
        s.LastResult = AIFieldText.Result(skill.Name, skill.Reason, skill.ExecutionObservations);
        s.Skill = null;
    }
    public static void AfterBuild(World server, Entity player, List<AICandidate> candidates, bool frontierPending)
    {
        var s = Sync();
        if (s.Goal.kind != GoalKind.Gather || Active || s.BrowseTargets > 0 || AIInventoryMenu.Active || frontierPending || AIGoals.CompletionObserved) return;
        bool alternative = candidates.Exists(c => c.progress && c.kind != "finish_goal" && c.kind != "request_plan");
        if (alternative || s.Skill != null && s.Skill.Status == SkillStatus.Running) return;
        string blocked = AIGoals.Observation;
        if (string.IsNullOrWhiteSpace(blocked.Replace("/", ""))) return;
        string fact = "premise:" + AIGoals.GoalRevision + ":" + s.Goal.Text + ":" + s.LastLocation + ":" + blocked;   // per goal: the same goal given again asks again
        if (s.Ledger.ShouldReport(fact)) AIPlanner.RequestReplan(server, player, "현재 채집 전제 상실과 맡은 범위의 실행 대안 부재: " + blocked + ". " + Report());
    }
    // 항목6 travel pacing: sightings while moving, what the request offered, what the answer chose.
    // Where this character's valuable-kind changes are kept (installed by the runtime; null: not kept on disk).
    public static Func<string> ValuablePath = () => null;
    private static void LoadValuable(State s)
    {
        s.Valuable.Clear();
        try
        {
            string path = ValuablePath();
            if (!string.IsNullOrEmpty(path)) AIRecords.Writer.WaitPath(path, 5000);   // mainfile B3: a save of this file still queued is on disk first (no wait when none)
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return;
            if (ValuableStore.TryRead(System.IO.File.ReadAllText(path), out var kinds)) foreach (var kv in kinds) s.Valuable[kv.Key] = kv.Value;
            else AIPlayerSpikeMod.Log("EXPEDITION: valuable-kind file unreadable, default kinds used: " + path);
        }
        catch (Exception e) { s.Valuable.Clear(); AIPlayerSpikeMod.Log("EXPEDITION: valuable-kind file not read (" + e.GetType().Name + "), default kinds used"); }
    }
    private static void SaveValuable(State s)
    {
        try
        {
            // mainfile (2026-11-16, 주스레드-파일작업 sweep.md B3): written on the record writer thread (path.tmp, then File.Replace;
            // moved in when there is none; the folder made there), as SaveAvoid: the main thread only builds the text. A write
            // that still fails after its retries is the writer's RECWRITE line (at Pump); the kinds in memory stay as they are.
            string path = ValuablePath(); if (string.IsNullOrEmpty(path)) return;
            AIRecords.Writer.Replace(path, ValuableStore.Write(s.Valuable), AIRecordWriter.Utf8);
        }
        catch (Exception e) { AIPlayerSpikeMod.Log("EXPEDITION: valuable-kind file not saved (" + e.GetType().Name + ")"); }
    }
    // The plan answer's "valuable": {"<ObjectID>": true|false}. Unknown names are ignored; the last state is kept
    // (also on disk: ValuablePath).
    public static string SetValuable(Dictionary<string, bool> changes)
    {
        if (changes == null || changes.Count == 0) return "";
        var s = Sync(); var applied = new List<string>();
        foreach (var kv in changes)
        {
            if (!AIGoals.TryItemPublic(kv.Key ?? "", out ObjectID id, out _)) continue;
            s.Valuable[id.ToString()] = kv.Value; applied.Add(id + (kv.Value ? "+" : "-"));
        }
        if (applied.Count > 0) SaveValuable(s);
        return string.Join(" ", applied);
    }
    public static List<string> TravelSightings(float now, IEnumerable<(string item, int x, int y)> visible)
    {
        var s = Sync(); s.Pacer.Sync(AIGoals.GoalRevision); var planItems = PlanItems(s);
        return s.Pacer.Observe(now, visible, item => AIReportRelevance.Why(item, planItems, s.Valuable));
    }
    public static void LowerSent(List<AICandidate> sent)
    {
        var items = new List<string>(); foreach (var c in sent) if (Gather(c)) items.Add(c.itemId.ToString());
        Sync().Pacer.Sent(items);
    }
    public static void LowerAnswered(AICandidate chosen, float now)
    {
        var c = chosen != null && chosen.kind == "expedition_resume" ? chosen.resume : chosen;
        Sync().Pacer.Answered(now, c != null && Gather(c) ? c.itemId.ToString() : null);
    }
    public static void Sent(int id)
    {
        var s = Sync(); s.Ledger.Sent(id, s.Opportunities);
        if (s.Hold && s.HoldReportWaiting && s.HoldReportId < 0) s.HoldReportId = id;   // 재확인 R1: the report carrying the stall facts
    }
    public static void Accepted(int id, string guidance = null)
    {
        var s = Sync(); s.Ledger.Accepted(id);
        if (guidance != null) { s.UpperGuidance = guidance; s.UpperGuidanceAt = Time.realtimeSinceStartup; s.UpperGuidanceRev = AIGoals.GoalRevision; s.UpperGuidanceStep = AIGoals.Goal?.Text ?? ""; }
    }
    // ③: the same goal (text) was worked on in an earlier step record: this step counts from zero again
    public static bool RestartedSameGoal(AIGoal goal)
    {
        var s = Sync(); if (goal == null) return false;
        foreach (var record in s.Work.Values) if (!ReferenceEquals(record.Goal, goal) && record.Goal.Text == goal.Text) return true;
        return false;
    }
    private static string PlanText()
    {
        var p = AIPlanner.Cur.Plan;
        return p.Active ? string.Join(" → ", p.Rest().ConvertAll(x => x.Text)) : "후속 계획 미지정: 현장 단계 완료 후 상위 판단";
    }
    // The upper LLM's report and the action model's input (in the input the resources already in the choices are counted by
    // kind and referred to the choices; only those outside the choices are listed briefly). Only the action model's input
    // ends with the closing sentences (ExpeditionReportText.Close); the upper LLM reads them in its brief.
    public static string Report() => ReportText(false).TrimEnd();   // reads only: the upper report's Gather ran PrepareReport
    public static string PromptReport() { PrepareReport(); return ReportText(true); }
    // the limit facts and each active limit's acquired count, set before a report reads them (ReportText)
    internal static ResumeTarget TargetOf(AICandidate c, float chosenAt)
    {
        if (c == null) return null;
        string item = c.itemId != ObjectID.None ? c.itemId.ToString() : "";
        string label = item != "" ? item
            : c.kind == "dig" ? (c.digWall ? "벽 파기 이동" : "이동")
            : c.kind == "explore" ? "탐험"
            : c.kind == "store" ? "상자 넣기"
            : c.kind == "take" ? "상자 꺼내기"
            : c.kind == "pickup" ? "줍기"
            : !string.IsNullOrEmpty(c.kind) ? c.kind : (c.key ?? "");
        return new ResumeTarget
        {
            Kind = c.kind ?? "",
            Key = c.key ?? "",
            Label = label,
            Item = item,
            HasTile = c.hasTile,
            X = c.tile.x,
            Y = c.tile.y,
            DigWall = c.digWall,
            Count = c.itemCount,
            ChosenAt = chosenAt,
        };
    }

    internal static bool TrySuspendedTile(World server, Entity player, Unity.Mathematics.float3 pos, out Unity.Mathematics.int2 tile)
    {
        tile = default;
        var s = Sync();
        if (s.Suspended == null || !s.Suspended.hasTile) return false;
        if (ExpeditionResumeText.WalkArrived(s.Suspended.kind, s.Suspended.digWall, s.Suspended.tile.x, s.Suspended.tile.y, pos.x, pos.z)) return false;
        if (AIActions.Stale(server, player, s.Suspended) != null) return false;
        tile = s.Suspended.tile;
        return true;
    }

    public static void PrepareReport()
    {
        var s = Sync();
        if (s.Server != null) s.LimitFacts = AIGathering.LimitNote(s.Server,s.Player);
        if (s.Suspended != null) AIWayLayer.Facts.RefreshResume(s.Server, s.Player, TargetOf(s.Suspended, s.SuspendedAt), s.Suspended, Time.realtimeSinceStartup);
        else AIWayLayer.Facts.ClearResume();
        ActiveLimits();
    }
    // review 고칠 것-1: how many of the nearest visible goal targets stay direct choices, and the label of the deferred
    // walk / dig to a visible target (AIBrain.Candidates DigOreSteps)
    public const int DirectGoalTargets = 3;
    public const int DirectExtraTargets = 3;   // re-review f: nearest visible secondary-goal targets kept direct
    // re-review f: the unfilled secondary-goal items (ObjectID names) of this build; set by AIBrain before Compose
    public static readonly HashSet<string> ExtraGoalItems = new HashSet<string>(StringComparer.Ordinal);
    public const string VisibleTargetLabel = "보이는 채집 대상 ";
    public static IEnumerable<string> HiddenVisibleItems => Sync().HiddenVisible;
    private static string FieldObservation(State s, bool compact)
    {
        if (!compact) return string.Join(" / ", s.OpportunityDescriptions);
        var inChoices = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in s.LastChoices) if (Gather(c)) foreach (var id in ResourceIds(c)) inChoices.Add(id);
        return ExpeditionFieldText.Compact(inChoices, s.Opportunities, s.CatalogIds);
    }
    // FINAL2 F_listPeek: what the list holds outside the sent choices (the same split as the compact report's
    // "선택지 밖(채집·이동 목록 안)"); call after ChoicesSent.
    public static List<(string item, int count)> InsideCounts()
    {
        var s = Sync();
        var inChoices = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in s.LastChoices) if (Gather(c)) foreach (var id in ResourceIds(c)) inChoices.Add(id);
        return ExpeditionFieldText.Inside(inChoices, s.Opportunities, s.CatalogIds);
    }
    // (A, D) the goal item a direct choice leads to (its yield, its item, or the item its walk / dig label names); null none
    private static string GoalItemOfChoice(IDictionary<string, string> roles, AICandidate c)
    {
        if (c == null || roles.Count == 0) return null;
        if (Gather(c))
        {
            if (c.gives != null && c.gives.Count > 0) { foreach (var x in c.gives) if (roles.ContainsKey(x.ToString())) return x.ToString(); return null; }
            return roles.ContainsKey(c.itemId.ToString()) ? c.itemId.ToString() : null;
        }
        string item = c.kind == "dig" ? ExpeditionQuery.LabelItem(c.targetLabel ?? c.desc) : null;
        return item != null && roles.ContainsKey(item) ? item : null;
    }
    private static int Sum(Dictionary<string, int> d) { int n = 0; foreach (var v in d.Values) n += v; return n; }
    // (B) the gather/move list holds a goal target that may still be offered (not a known dead end)
    public static bool GoalWayInList { get { var s = Sync(); return Sum(s.GoalWaysGather) + Sum(s.GoalWaysTravel) > 0; } }
    // (B) the last look showed the goal's way, nothing was chosen and the goal ways are unchanged since
    public static bool GoalLookedAndLeft { get { var s = Sync(); return s.Browse.GoalLookedAndLeft(s.GoalWaySig); } }
    // (D) the goal targets that can be offered, in words
    public static string GoalWaysText()
    {
        var s = Sync(); var rows = new List<(string, string, int, int, int)>();
        foreach (var kv in s.GoalRoles)
        {
            s.GoalDirectBy.TryGetValue(kv.Key, out int direct); s.GoalWaysGather.TryGetValue(kv.Key, out int g); s.GoalWaysTravel.TryGetValue(kv.Key, out int t); s.DeadEndsBy.TryGetValue(kv.Key, out int d);
            rows.Add((kv.Key, kv.Value, direct, g + t, d));
        }
        return AIStallText.GoalWays(rows);
    }
    // (C) why a hold ends (null: it stays): a goal way not seen when the hold began (재확인 R2: one of the hold's dead ends
    // back after its memo expired is said as such), the body moved, the damage changed, the upper LLM answered the report
    // sent after it (재확인 R1), HoldMaxSeconds passed (재확인 R1)
    // the open hold's release (ListHoldRelease) on this build's facts; true when it was released
    private static bool ReleaseHold(State s, float now)
    {
        string release = ListHoldRelease(s.GoalWaySig, s.HoldSig, s.HoldDeadKeys, Dist(s.LastX, s.LastY, s.HoldX, s.HoldY), AIBrain.PlanDamageNow, s.HoldDamage, s.HoldAnswered, now - s.HoldAt);
        if (release == null) return false;
        s.Hold = false; s.HoldReportDue = s.HoldReportWaiting = s.HoldAnswered = false; s.HoldReportId = -1; s.Browse.ResetRepeat();
        AIPlayerSpikeMod.Log("EXPEDITION: list open hold released (" + release + ")");
        return true;
    }
    public static string ListHoldRelease(string sigNow, string sigHeld, ICollection<string> deadHeld, float moved, int damageNow, int damageHeld, bool answered, float heldFor)
    {
        var held = new HashSet<string>((sigHeld ?? "").Split('|'), StringComparer.Ordinal);
        foreach (var k in (sigNow ?? "").Split('|'))
            if (k != "" && !held.Contains(k)) return deadHeld != null && deadHeld.Contains(k) ? "막힘 기억 만료(다시 계획 전) " + k : "새 목표 길 " + k;
        if (moved > ListBrowseMemory.HoldMoveTiles) return $"{moved:F1}칸 이동";
        if (damageNow != damageHeld) return $"채굴 피해 추정 {damageHeld}→{damageNow}";
        if (answered) return "정체 보고에 상위 답 받음";
        if (heldFor >= HoldMaxSeconds) return $"보류 {heldFor:F0}초 지남";
        return null;
    }
    public static string LastLookText() => Sync().Browse.LastLook(Time.realtimeSinceStartup);
    // F_listPeek: the travel branch's offerable ways to a goal item
    public static int TravelGoalWays(string item) => !string.IsNullOrEmpty(item) && Sync().GoalWaysTravel.TryGetValue(item, out int n) ? n : 0;
    // 3차 실기 #417: a cleared goal or /ai stop closes the gather/move list (no navigation is owed for it)
    public static void CloseList()
    {
        var s = Sync();
        if (s.Cursor.Open) s.Cursor.Apply(new ExpeditionNav { Op = "close" });
        s.Browse.Discard();   // 검수 작은 것 c: closed by the program, not a look the model closed
        s.Offered.Clear();
    }
    private static string ReportText(bool compact)
    {
        var s = Sync(); float side = s.SideSeconds + (s.SideStarted < 0 ? 0 : Time.realtimeSinceStartup - s.SideStarted);
        // ③: the current step's record first ("지금:"), the finished ones only by their count (they mixed with the current one)
        string currentWork = ""; var earlier = new List<(string, long, int)>();
        foreach (var record in s.Work.Values) { if (ReferenceEquals(record.Goal, s.Goal)) currentWork = record.Text; else earlier.Add((record.Goal.Text + (record.Goal.countIs == AIGoalCount.Total ? " 합계 기준" : ""), AIGoalCount.Progress(record.Goal.countIs, record.HaveTotal, record.Acquired), record.Goal.count)); }   // 목표 수 규칙 5-2: by the step's count_is
        var limits = new List<string>(); foreach (var limit in Limits(s, out _)) limits.Add("원부탁#"+limit.OrderId+" "+limit.Item+" 최대 "+limit.Maximum+" / 실제확보 "+limit.Acquired);
        string resumeText;
        if (s.Suspended == null) resumeText = ExpeditionReportText.Resume(null, null, 0f);
        else
        {
            bool snapOk = AIWayLayer.Facts.ReadResume(out var snap) && snap.Target != null && snap.Target.Key == (s.Suspended.key ?? "");
            resumeText = ExpeditionReportText.Resume(snapOk ? snap.Target : TargetOf(s.Suspended, s.SuspendedAt), snapOk ? snap.Way : null, Time.realtimeSinceStartup - s.SuspendedAt);
        }
        return "원정: 원래 부탁 " + string.Join(" / ", AIPlanner.Cur.Orders.OpenAll().ConvertAll(x => x.Text))
            + "; 현재 작업 " + s.Goal.Text + "; 곁일 누적 " + side.ToString("F0") + "초; 재개 대상 " + resumeText
            + "; 이번 접속 관측 채집 확보 " + s.Goal.item + " " + s.Ledger.Acquired(s.Goal.item.ToString()) + "; 마지막 결과 " + s.LastResult
            + "; 귀환 맥락 " + s.ReturnContext + "; 다음 작업 " + PlanText()
            + "; 탐색 목록 대상 " + s.BrowseTargets + "개, 실행 경로·조건은 선택 단계에서 확인"
            + "; 상위 판단·재량 조건 " + ExpeditionReportText.Guidance(s.UpperGuidance, Time.realtimeSinceStartup - s.UpperGuidanceAt, s.UpperGuidanceRev == AIGoals.GoalRevision, s.UpperGuidanceStep)   // ②
            + "; 원정 채집 작업 기록 " + ExpeditionReportText.Work(currentWork, earlier)
            + "; 명시 수량 조건 " + string.Join(" / ",limits) + "; 실행 경계 " + s.LimitFacts + "; 조건 소유 확인 " + s.LimitOwnerError
            + "; 마지막 현장 관측(" + s.LastLocation + ", 이후 상태는 재확인) " + FieldObservation(s, compact)
            + (compact ? ExpeditionReportText.Close : "");
    }
}
