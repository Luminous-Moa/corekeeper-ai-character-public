// Character-local read-only life navigation. Concrete observations and actions stay with their feature owners.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static class AILife
{
    public sealed class Entry
    {
        public string Op = "", Id = "", Text = "";
        public AICandidate Candidate;
        public Func<Entry> Observe; // only the current page evaluates a counterpart prediction/route
    }
    private sealed class State
    {
        public World World; public Entity Player;
        public LifeCursor Cursor;
        public AIGoal Goal;
        public readonly LifeProgress Progress = new LifeProgress();
        public readonly Dictionary<string, LifeNav> Offered = new Dictionary<string, LifeNav>(StringComparer.Ordinal);
        public readonly Dictionary<AISkill, LifeSelection> Runs = new Dictionary<AISkill, LifeSelection>();
        public string Facts = "", Result = "";
        public string FailKey = "", FailWhy = ""; public int FailRepeats;   // 가방상자 실기3 결함 4: the same execution failing for the same reason in a row
        public string Notice = "";   // 검수 2 작은 것 5: why the program closed the list (said until the next navigation)
        public bool ViewSuspended;
    }
    private static State S => AIAgent.Cur.Get<State>(AISlot.LifeTree);
    private static State Sync()
    {
        var s = S;
        if (s.Cursor == null) s.Cursor = new LifeCursor(AIAgent.Cur.Id, AIGoals.GoalRevision);
        if (!ReferenceEquals(s.Goal, AIGoals.Goal) || s.Cursor.GoalRevision != AIGoals.GoalRevision || s.Cursor.Owner != AIAgent.Cur.Id)
        {
            s.Goal = AIGoals.Goal;
            s.Cursor.Reset(AIAgent.Cur.Id, AIGoals.GoalRevision);
            s.Progress.Reset(s.Goal, AIGoals.GoalRevision);
            s.Offered.Clear(); s.Facts = s.Result = ""; s.ViewSuspended = false; s.FailKey = s.FailWhy = ""; s.FailRepeats = 0; s.Notice = "";
        }
        return s;
    }
    public static void ObserveContext(World world, Entity player) { var s = Sync(); s.World = world; s.Player = player; }
    public static void Reset() { AIAgent.Cur.Slots[AISlot.LifeTree] = null; }
    public static void OnGoalChanged() { Sync(); }
    public static LifeCursor Cursor => Sync().Cursor;
    public static bool BlocksInventoryView(World world, Entity player)
    { var s = Sync(); return s.Cursor.Open && !s.ViewSuspended; }
    // Changing the browsing owner revokes only old navigation tokens, never work receipts or a running action.
    public static void LeaveNavigation()
    {
        var s = Sync(); s.Cursor.Reset(AIAgent.Cur.Id, AIGoals.GoalRevision); s.Offered.Clear(); s.Facts = ""; s.ViewSuspended = false;
    }
    private static string Clean(string x) => AILifeGoalForm.Text(x) ?? "";
    private static string ItemName(string x) { x = Clean(x); int at = x.IndexOf("#v", StringComparison.Ordinal); return at < 0 ? x : x.Substring(0, at); }
    private static string Branch(AIGoal g) => g.kind == GoalKind.Farm ? "farm" : g.kind == GoalKind.Cook ? "cook" : g.kind == GoalKind.Craft ? "craft" : g.kind == GoalKind.Maintenance ? "maintenance" : g.kind == GoalKind.Store || g.kind == GoalKind.Take ? "inventory" : "";
    private static bool Selected(string selected, string specified) => LifeGoalPath.Selector(selected, specified);   // N3: one rule with the goal-path fact
    private static bool Matches(LifeSelection q, AIGoal g)
    {
        if (g == null || Branch(g) == "" || q.Branch != Branch(g)) return false;
        string gm = g.kind == GoalKind.Store ? "store" : g.kind == GoalKind.Take ? "take" : g.mode;
        if (!Selected(q.Mode, gm) || !Selected(q.Item, g.item == ObjectID.None ? "" : g.item.ToString()) || !Selected(q.Second, g.second)) return false;
        if (g.slot >= 0 && q.Slot >= 0 && g.slot != q.Slot) return false;
        if (q.Branch == "farm")
        {
            // The farm producer intersects every current tile/region with the original goal bounds.
            if (AILifeGoalForm.TryFarmBounds(g.where, out _, out _, out _, out _) && q.Where.StartsWith("tile:", StringComparison.Ordinal))
            {
                if (!AILifeGoalForm.TryFarmBounds(q.Where, out int x, out int y, out _, out _) || !AILifeGoalForm.InFarmWhere(g.where, x, y)) return false;
            }
            return true;
        }
        if (q.Branch == "inventory" && (Clean(g.where) == "" || g.where == "base"))
        {
            if (Clean(q.Where) == "") return Clean(g.where) == "";
            // an area step on the way to a chest (review I3/N7): "area:" under no where, "base:area:" under base
            if (AIChestAreas.IsArea(q.Where)) return Clean(g.where) == "";
            if (q.Where.StartsWith("base:", StringComparison.Ordinal) && AIChestAreas.IsArea(q.Where.Substring(5))) return g.where == "base";
            if (!q.Where.StartsWith("chest:", StringComparison.Ordinal) || !AILifeGoalForm.TryFarmBounds("tile:" + q.Where.Substring(6), out int x, out int y, out _, out _)) return false;
            return Clean(g.where) == "" || (g.kind == GoalKind.Store || S.World != null) && AIInventory.BaseWhereChest(S.World, S.Player, g, new int2(x,y)); // explicit base uses its producer's one chest rule (보관base-통합 A13: a store — the main base's range; a take — in reach at the core)
        }
        // An area goal (chest_ids, review-2 N2), or a base area goal (review-4 F5): a chest or smaller area inside it
        // matches; under a base area the chest must also be in the base context, as its producer requires.
        string gw = Clean(g.where); bool baseArea = gw.StartsWith("base:", StringComparison.Ordinal) && AIChestAreas.IsArea(gw.Substring(5));
        if (q.Branch == "inventory" && AIChestAreas.Parse(baseArea ? gw.Substring(5) : gw, out var gmin, out int gsize) && Clean(q.Where) != "")
        {
            int2 t; bool chest = false;
            string qw = q.Where.StartsWith("base:", StringComparison.Ordinal) ? q.Where.Substring(5) : q.Where;
            if (AIChestAreas.Parse(qw, out var qmin, out _)) t = qmin;
            else if (qw.StartsWith("chest:", StringComparison.Ordinal) && AILifeGoalForm.TryFarmBounds("tile:" + qw.Substring(6), out int cx, out int cy, out _, out _)) { t = new int2(cx, cy); chest = true; }
            else return false;
            bool inside = t.x >= gmin.x && t.x < gmin.x + gsize && t.y >= gmin.y && t.y < gmin.y + gsize;
            return inside && (!baseArea || !chest || (g.kind == GoalKind.Store || S.World != null) && AIInventory.BaseWhereChest(S.World, S.Player, g, t));   // 보관base-통합 A14
        }
        // 가방상자 실기3 결함 1: a chest goal (chest:x,y): an area step that holds the chest is on its way (GoalFit speaks on it)
        if (q.Branch == "inventory" && AIChestAreas.GoalChest(gw, out var goalTile) && Clean(q.Where) != "")
        {
            string qw = q.Where.StartsWith("base:", StringComparison.Ordinal) ? q.Where.Substring(5) : q.Where;
            if (AIChestAreas.IsArea(qw)) return AIChestAreas.Holds(qw, goalTile);
        }
        if (q.Branch == "maintenance") return AIMaintenanceRules.WhereMatches(Clean(g.where), Clean(q.Where));   // 검수 1 M1: a kind-only station where
        return Clean(g.where) == "" || Clean(q.Where) == "" || g.where == q.Where;
    }
    private static LifeSelection Bind(LifeSelection q)
    {
        var s = Sync(); q.GoalRevision = AIGoals.GoalRevision;
        q.MatchesGoal = Matches(q, s.Goal); q.Goal = q.MatchesGoal ? s.Goal : null;
        q.RequestedCount = q.MatchesGoal ? Remaining(q) : 1;
        return q;
    }
    // Producers call this after an actual slot/item identity resolves a cursor's unspecified fields.
    public static LifeSelection Resolve(LifeSelection selection) => Bind(selection.Copy());
    public static LifeSelection ForGoal(AIGoal g)
    {
        var q = new LifeSelection { Branch = Branch(g), Mode = g.kind == GoalKind.Store ? "store" : g.kind == GoalKind.Take ? "take" : Clean(g.mode),
            Item = g.item == ObjectID.None ? "" : g.item.ToString(), Second = Clean(g.second), Where = Clean(g.where), Slot = g.slot,
            Goal = g, GoalRevision = AIGoals.GoalRevision, MatchesGoal = ReferenceEquals(g, AIGoals.Goal) };
        q.RequestedCount = q.MatchesGoal ? Remaining(q) : 1;
        return q;
    }
    private static LifeSelection ForCursor()
    {
        var c = Cursor;
        return Bind(new LifeSelection { Branch = c.Branch, Mode = c.Mode, Item = c.Item, Second = c.Second, Where = c.Where, Slot = c.Slot });
    }
    // A narrowed choice still belongs to the original explicit quantity. Separate selections never share this key.
    private static LifeSelection ProgressKey(LifeSelection selection)
    {
        var q = selection.Copy(); var g = q.Goal as AIGoal;
        if (g == null) return q;
        q.Mode = Clean(g.mode);
        // An unspecified goal selector is a wildcard over the requested work, not a fresh quota per local choice.
        q.Item = g.item == ObjectID.None ? "" : g.item.ToString();
        q.Second = Clean(g.second);
        q.Where = Clean(g.where);
        if (g.slot >= 0) q.Slot = g.slot; else q.Slot = -1;
        return q;
    }
    public static int Remaining(LifeSelection selection)
    {
        var s = Sync(); var g = selection?.Goal as AIGoal;
        if (g == null || !selection.MatchesGoal || !ReferenceEquals(g, s.Goal)) return 1;
        if (g.count <= 0) return 0;
        if (selection.Branch == "inventory") return Math.Max(0, g.count - AIInventory.MovedForGoal(g));
        return s.Progress.Remaining(ProgressKey(selection), g.count);
    }
    // farmdefect 7: the confirmed work of the current goal's step so far (the area end's words)
    public static int ConfirmedWork(AIGoal g)
    {
        var s = Sync(); if (g == null || !ReferenceEquals(g, s.Goal)) return 0;
        return s.Progress.Work(ProgressKey(ForGoal(g)));
    }
    public static bool RequestSatisfied(LifeSelection selection)
        => selection?.MatchesGoal == true && selection.Goal is AIGoal g && g.count > 0 && Remaining(selection) == 0;

    // review 고칠 것-2 (2026-11-08): a farm / cook step with a mode is done when the confirmed work meets its count
    // (the same judgement as the life fact "명시 요청량의 확인된 작업 충족" and AIMaintenance.GoalDone).
    public static bool ExplicitDone(AIGoal g, string what, out string text)
    {
        text = "";
        if (g == null || !RequestSatisfied(ForGoal(g))) return false;
        text = $"명시 요청량의 확인된 {what} 작업 충족(mode {Clean(g.mode)}, 요청 {g.count})";
        return true;
    }
    private static List<Entry> Entries(World world, Entity player, AIObservation observation, string currentKey)
    {
        var c = Cursor;
        if (c.Branch == "") return new List<Entry> {
            new Entry { Op = "branch", Id = "craft", Text = "제작 — 알려진 품목과 실제 제작대 선택" },
            new Entry { Op = "branch", Id = "cook", Text = "요리 — 재료·솥·투입/수령 선택" },
            new Entry { Op = "branch", Id = "farm", Text = "농사 — 작업·종류·밭 영역/칸 선택" },
            new Entry { Op = "branch", Id = "inventory", Text = "보관/꺼내기 — 상자(모두 공용)·정확 슬롯 선택" },
            new Entry { Op = "branch", Id = "maintenance", Text = "장비 정비 — 일반 수리·단일 레벨 업그레이드·자기 pending 회수" },
            new Entry { Op = "branch", Id = "rest", Text = "휴식 — 보이는 침대에서 자기(자는 동안 체력 회복)" } };
        var q = ForCursor();
        switch (c.Branch)
        {
            case "farm": return AIFarm.LifeEntries(world, player, observation, currentKey, q);
            case "cook": return AICook.LifeEntries(world, player, observation, currentKey, q);
            case "craft": return AICraft.LifeEntries(world, player, observation, currentKey, q);
            case "inventory": return AIInventory.LifeEntries(world, player, observation, currentKey, q);
            case "maintenance": return AIMaintenance.LifeEntries(world, player, observation, currentKey, q);
            case "rest": return AIBed.LifeEntries(world, player, observation, currentKey, q);
            default: return new List<Entry>();
        }
    }
    private static AICandidate Nav(State s, string op, string value, string text, bool opening = false)
    {
        var token = s.Cursor.Token(op, value); s.Offered[token.Key] = token;
        return new AICandidate { kind = "life_nav", key = token.Key, value = opening ? "life_open" : token.Key, desc = text + "（목록 조회만; 현재 몸 행동 유지）", lifeNav = token };
    }
    // N3 (2026-11-09 재실기 t1319.4-1328.6: open -> branch:inventory -> close 31 times under "store CopperBar"): what the last
    // look into the life list saw (Core ListBrowseMemory), one per character and goal. Any action started while the list is
    // open counts as using the look (as in the gather/move list).
    private sealed class Look
    {
        public object Goal; public int Revision;
        public string Signature = "";
        public bool HoldLogged;
        public readonly ListBrowseMemory Memory = new ListBrowseMemory("생활 루트만 보고 갈래를 고르지 않음");
        public readonly MenuRepeatHold Hold = new MenuRepeatHold();   // 가방상자 실기결함 5
        public readonly PendingReports Stall = new PendingReports();   // the reports for the upper LLM this look made, all sent together
        // farmdefect 1: the farm step's empty facts of this build (AIFarm.Candidates; "" none) and their hold
        public string EmptyKey = "", EmptyText = ""; public bool EmptyHold;   // review M1: whether these facts hold the "open"
        public int EmptyRev = -1;   // the goal revision these facts were noted in
        public readonly EmptyStepHold Empty = new EmptyStepHold();
    }
    // farmdefect 1: AIFarm.Candidates says, each build of a farm step with a mode, whether the step has nothing to do now and
    // no direct choice (key "" = it has, or something runs); the closed list's "open" is held on it (Compose)
    public static void NoteFarmEmpty(string key, string text, bool hold = true) { var look = L; look.EmptyKey = key ?? ""; look.EmptyText = text ?? ""; look.EmptyHold = hold; look.EmptyRev = AIGoals.GoalRevision; }
    // 가방상자 실기결함 5 (as AIInventoryMenu): an action was chosen; the upper LLM answered; the hold's report, once
    public static void BodyAction() => L.Memory.BodyAction();
    public static void UpperAnswered() => L.Hold.Answered();
    // the stall reports of a farm step with nothing to do now carry that step's reason every time (EmptyStepHold.WithReason) — the
    // reason noted for this goal only (EmptyRev), not one left from an earlier step
    public static List<string> TakeStallReports()
    {
        var look = L; var all = look.Stall.TakeAll();
        bool farm = AIGoals.Goal != null && AIGoals.Goal.kind == GoalKind.Farm && look.EmptyRev == AIGoals.GoalRevision;
        for (int i = 0; i < all.Count; i++) all[i] = EmptyStepHold.WithReason(all[i], farm ? look.EmptyKey : "", look.EmptyText, look.EmptyHold);
        return all;
    }
    private static readonly Dictionary<AIAgent, Look> Looks = new Dictionary<AIAgent, Look>();
    private static Look L
    {
        get
        {
            var who = AIAgent.Cur;
            if (!Looks.TryGetValue(who, out var look) || !ReferenceEquals(look.Goal, AIGoals.Goal) || look.Revision != AIGoals.GoalRevision)
                Looks[who] = look = new Look { Goal = AIGoals.Goal, Revision = AIGoals.GoalRevision };
            return look;
        }
    }
    private static float Now => UnityEngine.Time.realtimeSinceStartup;
    // The list's contents by kind (the meaningful-change signature): carried item kinds, own chests and the life actions
    // already on the surface — never counts. The branches themselves are fixed; a goal change starts a new memory.
    private static string LookSignature(World world, Entity player, List<AICandidate> actual)
    {
        var kinds = new List<string>();
        foreach (var kv in AIBody.InventoryCounts(world, player)) if (kv.Value > 0) kinds.Add(kv.Key.ToString());
        foreach (var chest in AIBase.KnownChests()) kinds.Add($"상자 {chest.tile.x},{chest.tile.y}");   // 기지 자원 원칙 1b: the chests the lists show (basestock.on: a base chest is the table's)
        foreach (var c in actual) if (c.life != null) kinds.Add($"생활 실행 {c.life.Branch}/{c.life.Mode}/{c.life.Item}");
        return ListBrowseMemory.Signature(kinds);
    }
    private static string BranchWord(string branch) => AILifeWords.Branch(branch);
    private static string Head(string text) { text = text ?? ""; int dash = text.IndexOf(" — ", StringComparison.Ordinal); text = dash > 0 ? text.Substring(0, dash) : text; return text.Length > 24 ? text.Substring(0, 24) + "…" : text; }
    private static string LookText(LifeCursor c, List<Entry> shown)
    {
        var place = new List<string> { c.Branch == "" ? "생활 루트" : BranchWord(c.Branch) + " 갈래" };
        foreach (var v in new[] { c.Mode, c.Item, c.Second, c.Where }) if (!string.IsNullOrEmpty(v)) place.Add(v);
        var words = new List<string>();
        foreach (var e in shown) { if (words.Count == 6) { words.Add("…"); break; } words.Add(e.Candidate != null ? "실행 " + Head(e.Candidate.desc) : e.Op == "branch" ? BranchWord(e.Id) : Head(e.Text)); }
        return string.Join("/", place) + "(" + (words.Count == 0 ? "빈 목록" : string.Join("·", words)) + ")";
    }
    // N3 (재실기 #508: the store goal's 'mode:store' was never chosen; neither the branch nor the leaf said it fitted the
    // goal): a navigation entry that keeps the cursor on the current goal's selection says so. A fact only; the order of
    // the entries is unchanged.
    private static string GoalFit(LifeCursor c, string op, string value, AIGoal g)
    {
        if (g == null) return "";
        var q = LifeGoalPath.After(c, op, value);
        string gm = g.kind == GoalKind.Store ? "store" : g.kind == GoalKind.Take ? "take" : Clean(g.mode);
        if (!LifeGoalPath.Fits(q, Branch(g), gm, g.item == ObjectID.None ? "" : g.item.ToString(), g.second, g.slot)) return "";
        if (op == "where" && !Matches(q, g)) return "";   // a place is judged as its producer judges it (base / area / chest)
        return $" · 현재 목표 '{g.Text}'에 맞는 {(op == "branch" ? "갈래" : "선택")}";
    }
    public static List<AICandidate> Compose(World world, Entity player, AIObservation observation, string currentKey, bool combat, List<AICandidate> actual, AICandidate direct = null)
    {
        ObserveContext(world, player);
        if (AIInventoryMenu.Active) return actual;
        var s = Sync(); s.Offered.Clear(); s.Facts = "";
        s.ViewSuspended = false;
        actual.RemoveAll(c => c.life != null && RequestSatisfied(c.life));
        if (!s.Cursor.Open)
        {
            // N3: a list closed without a choice, contents unchanged by kind, is held for a while; its "open" says what
            // that look saw. F1: the held "open" is marked, and the build keeps it while this list holds the goal's branch
            // (every life goal's branch is on the root) or nothing else moves the goal (ListBrowseMemory.Apply).
            var look = L; look.Signature = LookSignature(world, player, actual);
            // 가방상자 실기결함 5: RepeatLimit empty looks in a row hold the "open" (whatever the goal rule) until the contents change
            string stall = look.Hold.Check(look.Memory, look.Signature, Now, AIGoals.GoalRevision, "생활 목록", out bool repeatHeld);
            if (stall != null) { look.Stall.Add(stall); AIPlayerSpikeMod.Log("LIFE: list open held — " + stall); }
            if (repeatHeld) return actual;
            // farmdefect 1: a farm step with nothing to do now and no direct choice holds the "open" at once (no three empty
            // looks first) and tells the upper LLM once (EmptyStepHold)
            string emptyKey = AIGoals.Goal != null && AIGoals.Goal.kind == GoalKind.Farm ? look.EmptyKey : "";
            bool emptyHeld = look.Empty.Check(emptyKey, look.EmptyText, Now, out string emptyReport, look.EmptyHold);
            if (emptyReport != null) AIFarm.EmptyActWrite(world, player, emptyKey);   // the interaction record: the facts told now, a range failure when the step cannot be done
            if (emptyReport != null && !emptyHeld) { look.Stall.Add(emptyReport); AIPlayerSpikeMod.Log("LIFE: empty farm step told (list kept) — " + emptyReport); }
            if (emptyHeld)
            {
                if (emptyReport != null) { look.Stall.Add(emptyReport); AIPlayerSpikeMod.Log("LIFE: list open held — " + emptyReport); }
                return actual;
            }
            look.Memory.ForOpen(Now, look.Signature, out bool hold, out string seenNote);
            if (hold != look.HoldLogged) { look.HoldLogged = hold; if (hold) AIPlayerSpikeMod.Log("LIFE: list open look unchanged (closed without a choice, contents unchanged by kind)"); }
            var goal = AIGoals.Goal;
            string goalBranch = goal != null ? Branch(goal) : "";
            var open = Nav(s, "open", "", "생활 선택지 열기" + seenNote + LifeGoalPath.EntryGoalNote(goal?.Text, goalBranch == "" ? "" : BranchWord(goalBranch)), true);
            open.heldOpen = hold; open.listFitsGoal = goal != null && Branch(goal) != "";
            actual.Add(open);
            return actual;
        }
        var result = new List<AICandidate>(actual);
        // 가방상자 실기2 [5]: at a step where the cursor chose a station, an execution bound to another station (a remembered
        // station's 'go and check' walk) is not offered; it comes back on the other steps and with the list closed
        result.RemoveAll(c => c.life != null && c.kind != "continue" && !LifeGoalPath.DirectFitsCursor(s.Cursor.Where, c.life.Where));
        // A fully specified goal remains executable without traversing the cursor.
        direct = direct ?? actual.Find(c => c.life != null && c.life.MatchesGoal && c.kind != "continue");
        if (direct != null && !LifeGoalPath.DirectFitsCursor(s.Cursor.Where, direct.life.Where)) direct = null;
        if (direct != null && RequestSatisfied(direct.life)) direct = null;
        if (direct != null && string.IsNullOrEmpty(direct.value)) direct.value = "life_exec:" + direct.key;
        if (direct != null && !result.Exists(c => c.key == direct.key)) result.Add(direct);
        var all = Entries(world, player, observation, currentKey) ?? new List<Entry>();
        var selectable = new List<Entry>(); var facts = new List<string>();
        foreach (var e in all)
        {
            if (e.Candidate == null && string.IsNullOrEmpty(e.Op)) { if (!string.IsNullOrEmpty(e.Text)) facts.Add(e.Text); continue; }
            selectable.Add(e);
        }
        selectable.Sort((a, b) => StringComparer.Ordinal.Compare(a.Id ?? a.Candidate?.key, b.Id ?? b.Candidate?.key));
        // 가방상자 실기3 결함 1: a store / take goal's chest (chest:x,y) leads its places — the chest itself, then the area holding it
        if (s.Cursor.Branch == "inventory" && s.Goal != null && Branch(s.Goal) == "inventory" && s.Cursor.Mode == (s.Goal.kind == GoalKind.Store ? "store" : "take") && AIChestAreas.GoalChest(Clean(s.Goal.where), out var goalTile))
        {
            int Rank(Entry e) => e.Op != "where" ? 2 : e.Id == Clean(s.Goal.where) ? 0 : AIChestAreas.Holds(e.Id.StartsWith("base:", StringComparison.Ordinal) ? e.Id.Substring(5) : e.Id, goalTile) ? 1 : 2;
            var ranked = new List<Entry>(selectable); selectable.Clear();
            for (int r = 0; r <= 2; r++) foreach (var e in ranked) if (Rank(e) == r) selectable.Add(e);
        }
        // Never change revision merely because observations redraw a depth. A vanished page is shown as empty with prev.
        int start = 0;
        for (int i = start; i < selectable.Count; i++)
        {
            var e = selectable[i]; e = e.Observe?.Invoke() ?? e;
            if (e.Candidate == null && string.IsNullOrEmpty(e.Op)) { if (!string.IsNullOrEmpty(e.Text)) facts.Add(e.Text); continue; }
            if (e.Candidate != null)
            {
                var candidate = e.Candidate;
                if (candidate.life == null) candidate.life = ForCursor();
                if (candidate.life.MatchesGoal && AIGoals.Goal.count > 0 && Remaining(candidate.life) == 0) { facts.Add("명시 요청량의 확인된 작업 충족; 프로그램이 이 단계를 완료함"); continue; }
                if (!candidate.life.MatchesGoal) candidate.desc += " · 원래 단계 밖의 별도 행동; 목표 진척에 합산하지 않음";
                if (!result.Exists(c => c.key == candidate.key)) { candidate.value = "life_exec:" + candidate.key; result.Add(candidate); }
            }
            else result.Add(Nav(s, e.Op, e.Id, e.Text + GoalFit(s.Cursor, e.Op, e.Id, s.Goal)));
        }
        L.Memory.Saw(LookText(s.Cursor, selectable));   // N3: what this look shows
        if (s.Cursor.Branch != "") result.Add(Nav(s, "back", "", "뒤로 가기"));
        result.Add(Nav(s, "root", "", "생활 루트로"));
        result.Add(Nav(s, "close", "", "생활 목록 닫기"));
        s.Facts = string.Join(" / ", facts);
        return result;
    }
    public static string NavStale(LifeNav nav)
    {
        if (AIInventoryMenu.Active) return "가방 선택 메뉴로 탐색 소유권이 바뀜";
        var s = Sync();
        return s.Cursor.Check(nav, AIAgent.Cur.Id, AIGoals.GoalRevision, (op, value) => s.Offered.ContainsKey($"life_nav:{s.Cursor.Revision}:{op}:{value}"));
    }
    public static string Navigate(LifeNav nav)
    {
        string why = NavStale(nav); if (why != null) return why;
        var s = Sync();
        // 가방상자 실기3 결함 2: a navigation inside the open list counts (ListBrowseMemory.Navigated, as the gather / move list);
        // MaxNavsWithoutLeaf of them without an execution close the list — an empty look the repeat stop counts
        if (nav.Op != "open" && nav.Op != "close" && L.Memory.Navigated(s.Cursor.Path + "|" + nav.Op + ":" + nav.Value, nav.Op != "back" && nav.Op != "root", nav.Op == "back"))
        {
            L.Memory.Closed(Now);
            s.Cursor.Apply(s.Cursor.Token("close"), AIAgent.Cur.Id, AIGoals.GoalRevision); s.Offered.Clear();
            s.Notice = $"생활 목록 안에서 {ListBrowseMemory.MaxNavsWithoutLeaf}번 오가며 실행을 고르지 않아 프로그램이 생활 목록을 닫음(고른 것 없이 닫음으로 셈). 목표/몸 동작 유지";   // 검수 2 작은 것 5
            AIPlayerSpikeMod.Log($"LIFE: list closed after {ListBrowseMemory.MaxNavsWithoutLeaf} navigations without choosing a leaf");
            return null;
        }
        why = s.Cursor.Apply(nav, AIAgent.Cur.Id, AIGoals.GoalRevision);
        if (why == null) { s.Offered.Clear(); s.Notice = ""; }
        if (why == null && nav.Op == "open") L.Memory.Opened(Now, L.Signature);   // N3
        else if (why == null && nav.Op == "close") L.Memory.Closed(Now);
        return why;
    }
    public static string ExecuteStale(AICandidate c)
    {
        if (c.life == null) return null;
        var s = Sync();
        if (c.life.GoalRevision != AIGoals.GoalRevision) return "생활 실행을 고른 뒤 목표가 바뀜";
        if (c.life.MatchesGoal && !ReferenceEquals(c.life.Goal, s.Goal)) return "생활 실행의 목표 참조가 바뀜";
        if (RequestSatisfied(c.life)) return "생활 요청량이 이미 확인되어 새 실행이 필요하지 않음";
        if (c.life.MatchesGoal && s.Goal.count > 0 && c.life.Branch != "craft" && c.life.OfferedCount > Remaining(c.life)) return "생활 요청 잔량이 선택 뒤 줄어듦; 수량 다시 조회 필요";
        return null;
    }
    public static string Stale(World world, Entity player, AICandidate c)
    {
        if (c.lifeNav == null && c.life == null) return null;
        return c.lifeNav != null ? NavStale(c.lifeNav) : ExecuteStale(c);
    }
    public static void Starting(AICandidate candidate, AISkill skill)
    {
        if (candidate.life != null) Sync().Runs[skill] = candidate.life.Copy();
        if (Cursor.Open) L.Memory.Used();   // N3: an action started while the list was open (the look was used)
    }
    public static void Ended(AISkill skill)
    {
        var s = Sync();
        if (!s.Runs.TryGetValue(skill, out var binding)) return;
        s.Runs.Remove(skill);
        if (!(skill is ILifeResult r)) return;
        var canonical = ProgressKey(binding); s.Progress.Record(skill.Run, canonical, r);
        int left = binding.MatchesGoal ? Remaining(binding) : 0;
        string baseResult = AILifeWords.Result(binding.Branch, binding.Mode, binding.MatchesGoal, (binding.Goal as AIGoal)?.count ?? 0, r.RequestedWork, r.ConfirmedWork, r.ConfirmedReceived, left, r.ResultStage);
        // a skill that knows its failure as structure (IFailureFacts) says it without its own count head: the counts are said once, above
        var facts = skill as IFailureFacts;
        s.Result = AIFailureText.AppendLifeReason(baseResult, skill.Status == SkillStatus.Failed, r.ConfirmedWork, r.RequestedWork, facts?.FailDetail ?? skill.Reason, facts?.PartlyFailed == true);
        // 가방상자 실기3 결함 4 (S8c t1765.7: the take errand failed in 0.0 s and was chosen again 173 times from the open list, whose
        // tree-only rule left request_plan out): a failed execution closes the list (the next decision starts closed, with
        // request_plan); the same execution failing for the same reason twice in a row is reported to the upper LLM once
        if (skill.Status == SkillStatus.Failed)
        {
            // 검수 2 작은 것 4·5: only a failure with no confirmed work closes the list (a failure after some work keeps the step);
            // the program's close is no look of the model (Discard: nothing counted), and the model is told
            if (s.Cursor.Open && r.ConfirmedWork == 0 && r.ConfirmedReceived == 0)
            {
                L.Memory.Discard(); s.Cursor.Reset(AIAgent.Cur.Id, AIGoals.GoalRevision); s.Offered.Clear();
                s.Notice = "고른 생활 실행이 진척 없이 실패해 프로그램이 생활 목록을 닫음(같은 선택을 바로 다시 고르지 않게). 목표 유지";
            }
            bool closed = !s.Cursor.Open;
            string key = AIFailureText.LifeRepeatKey(binding.Branch, binding.Mode, binding.Item, binding.Second, binding.Where, skill.Name), why = facts?.FailShape ?? AIFailureText.NormalizeReason(skill.FailKey);
            s.FailRepeats = key == s.FailKey && why == s.FailWhy ? s.FailRepeats + 1 : 1; s.FailKey = key; s.FailWhy = why;
            if (s.FailRepeats == MenuRepeatHold.FailRepeatReport)
            {
                // the reason itself is in the same report (life_observation's 실패 이유, recent_failures): named here by its short words
                // (a walk's head, the farm run's causes; whole)
                string same = facts?.FailSummary ?? AIFailureText.CleanReason(skill.FailHead);
                string text = MenuRepeatHold.FailText(AILifeWords.Run(skill.Name, binding.Branch, binding.Mode, binding.Item, binding.Where), s.FailRepeats, same, closed);
                L.Stall.Add(text);
                AIPlayerSpikeMod.Log("LIFE: " + text);
            }
        }
        else { s.FailKey = s.FailWhy = ""; s.FailRepeats = 0; }
        AIBrain.ObserveExecution(s.Result, skill);
    }
    // the life list's place and the last life execution's result. The goal's own fields (count, mode, second, where) are not
    // repeated: the report has them in goal_now, the action model in its goal line
    public static string Report()
    {
        var s = Sync(); var c = s.Cursor;
        var parts = new List<string>();
        parts.Add(c.Open ? $"생활 목록 열림: {AILifeWords.Path(c.Branch, c.Mode, c.Item, c.Second, c.Where, c.Slot)}, {c.Page + 1}쪽(목록을 둘러보는 것만으로는 몸 행동과 목표가 바뀌지 않음)." : "생활 목록 닫힘.");
        if (s.Notice != "") parts.Add(s.Notice + ".");
        if (s.Result != "") parts.Add(s.Result);
        if (s.Facts != "") parts.Add(s.Facts);
        return string.Join(" ", parts);
    }
    // whether the report carries life_observation: a life goal, an open list, or a life execution's result / notice / facts
    public static bool HasReport()
    {
        var s = Sync();
        return s.Cursor.Open || s.Result != "" || s.Notice != "" || s.Facts != "" || s.Goal != null && Branch(s.Goal) != "";
    }
}
