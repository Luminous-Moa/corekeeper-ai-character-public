// AIFieldChoices — the field model's choice surface for a goal-driven executor (2026-11-08 user direction: the upper LLM
// sets the main step and secondary goals, the field model reaches them; work note
// work/2026-11/2026-11-08-목표계층-선택지정리/design.md, session 코어키퍼-AI-캐릭터). Unity-free (core-tests FC).
//
// With a goal, a choice stays when it serves the goal, a secondary goal, survival or safety:
//  - gathering (mine, break, root, pickup, gather group, the walk to a remembered ore) stays only when what it gives is
//    the step's item or material (the build's "wanted" list), an unfilled secondary-goal item, or food while the bag has
//    no hunger food and hunger is low (AIFood.NeedsFood). Each kept one says so at its end:
//    "(주요 목표 X 나옴)" / "(주요 목표 재료 X 나옴)" / "(보조 목표 X 나옴, have/count)".
//  - "wait" goes when other body work is offered, except under a follow goal (standing near the host is following).
//  - menus: the life list and the bag menu go for goals that never use them (gather, explore, follow, goto, home); the
//    gather/move list's "open" goes when a direct choice already gives the step's item, or the goal does not travel by
//    it (follow). An open life view, an active bag menu or an opened gather/move list keeps every entry (the model is
//    inside it).
//  - explore / exit choices of a gather or craft step get "화면에 목표 X 없음 — 목표 X 탐색을 위한 이동." when no kept
//    visible choice gives the step's item.
// Everything else stays as built: combat, eating, control, continues (no-effect continues are not built), doors and the
// base edge, following, crafting and life work.
using System;
using System.Collections.Generic;

public sealed class FieldChoice
{
    public string kind = "", key = "", desc = "";
    public List<string> products = new List<string>();   // item ids the choice gives (gathering)
    public bool food;          // one of the products fills hunger
    public bool visible;       // a gathering choice on the screen now (not a remembered place)
    public bool progress;      // review 막음-2: the builder marked it as moving the goal forward (never left out)
    public bool goalTarget;    // review 고칠 것-1: a walk / dig to a goal target on the screen (not a remembered place)
    public bool blocker;       // D16: it mines / breaks a cell that blocks the current goal's way (never left out)
    // 채집결함고침 2 (실기 15 Q2): a standing ore-wall mine outside the goal the gather script's hand rules ask Q2 about — set
    // only by the brain behind AITestSwitches.GatherHand (on by default, gatherhand.off; AIBrain.GatherHandOffMark); never left out as 'unrelated gathering'
    public bool handOffOre;
    public bool removed;
}

public sealed class FieldGoal
{
    public GoalKind kind;
    public string item = "";                                           // the step's item ("" none)
    public HashSet<string> wanted = new HashSet<string>(StringComparer.Ordinal);   // step item + missing materials
    public Dictionary<string, string> prepFor = new Dictionary<string, string>(StringComparer.Ordinal);   // ⑨ a preparation craft's material → what it makes
    public List<(string item, int have, int count)> extra = new List<(string, int, int)>();   // unfilled secondary goals
    public bool foodNeed;
    public bool lifeOpen, bagMenuActive;
    // review 고칠 것-1: items of visible targets that sit only inside the gather/move list (this build's catalog)
    public HashSet<string> hiddenVisible = new HashSet<string>(StringComparer.Ordinal);
    public bool bagFull;   // review 작은 것 5: the bag cannot take more (the bag menu stays)
}

public static class AIFieldChoices
{
    public static readonly string[] GatherKinds = { "mine", "break", "root", "pickup", "gather_group" };
    public const string RememberedOreLabel = "기억한 광석 ";

    // D6 (2026-11-09): steps whose missing items are gathered directly (the nearest goal targets and remembered goal ores are
    // direct choices, the search note is added): gather, craft and a smelt put whose material is short (its wanted list is
    // empty otherwise, so nothing changes for a smelt step with enough material).
    public static bool StepGathers(GoalKind k) => k == GoalKind.Gather || k == GoalKind.Craft || k == GoalKind.Smelt;

    // 반복오류 2026-11-11 (B, 실기 07:19 t1267-1674: under "기지 상자에 WallDirtBlock 보관" every dirt-wall group read
    // "(주요 목표 WallDirtBlock 나옴)" and was mined for 6.8 minutes, bag 41 -> 110+, nothing stored; 사용자 판단: "주요 목표
    // 재료가 맞지만 캐는 게 목표가 아닌데 명백한 오류"): the step's item is something to gather only when having it is what
    // completes the step (gather, craft: GoalCompletion.Inventory). A store / take / drop / give / equip / hold / place /
    // smelt / cook / farm step is completed by what is done with the item, so gathering that gives it is neither kept for
    // it nor tagged "주요 목표". What such a step is really short of stays through the build's wanted list (a smelt put
    // short of ore, a preparation craft's material: "주요 목표 재료" / "준비 재료").
    public static bool GoalItemGathered(GoalKind k) => AIGoalKinds.Of(k)?.Completion == GoalCompletion.Inventory;
    public static string GoalItemFor(GoalKind k, string item) => GoalItemGathered(k) ? item ?? "" : "";

    // B: under a goal carried out through the lists (store, take, drop, give, equip, unequip, hold) the goal's way — the
    // life list's goal branch, the bag menu, a direct store / take — comes before any gathering still offered (a secondary
    // goal's, food). Order only; nothing is removed. Returns how many gathering choices moved.
    public static bool ListGoal(GoalKind k) => k == GoalKind.Store || AIGoalKinds.IsInventory(k);
    public static int WayBeforeGather<T>(List<T> list, Func<T, bool> isWay, Func<T, bool> isGather)
    {
        int lastWay = list.FindLastIndex(c => isWay(c));
        if (lastWay < 0) return 0;
        var early = new List<T>();
        for (int i = 0; i < lastWay; i++) if (isGather(list[i])) early.Add(list[i]);
        if (early.Count == 0) return 0;
        foreach (var c in early) list.Remove(c);
        list.InsertRange(list.FindLastIndex(c => isWay(c)) + 1, early);
        return early.Count;
    }

    // D10 (2026-11-09 live run 1 #198): what a broken object / root "gives" for the goal rule is what it gave in at least
    // LikelyDropPercent of the observed breaks. The root source read "관찰 91번: Wood 88번, CopperOre 1번, GlowingTulipSeed 1번,
    // RootSeed 1번, WallDirtBlock 1번" — the 1-in-91 entries (about 1 %, some of them bag-diff noise) made a root "the main
    // goal CopperOre". At 20 % a source needs about five breaks per item on average: a goal is not served that way, and an
    // item seen once stays a product until about five breaks are observed (few observations keep what was seen). The
    // option text still lists every observed drop with its count.
    public const int LikelyDropPercent = 20;
    public static bool LikelyDrop(int times, int breaks) => times > 0 && (breaks <= 0 || (long)times * 100 >= (long)breaks * LikelyDropPercent);

    public static bool IsGather(FieldChoice c) => Array.IndexOf(GatherKinds, c.kind) >= 0 || c.kind == "dig" && c.products.Count > 0;

    static readonly string[] NotBodyWork = { "wait", "eat", "stop_action", "request_plan", "finish_goal", "life_nav", "inventory_menu", "expedition_nav" };
    static bool IsBodyWork(FieldChoice c) => Array.IndexOf(NotBodyWork, c.kind) < 0;

    static bool MenuFree(GoalKind k) => k == GoalKind.Gather || k == GoalKind.Explore || k == GoalKind.Follow || k == GoalKind.Goto || k == GoalKind.Home || k == GoalKind.Smelt || k == GoalKind.Grave;   // smelt: its put / take / wait options are direct (no life tree); recover_grave (실기 D9) too

    // The expedition nav op from its key "expedition_nav:<rev>:<op>:<value>".
    public static string NavOp(string key)
    {
        var p = (key ?? "").Split(':');
        return p.Length > 2 ? p[2] : "";
    }

    // review 막음-2 (2026-11-08): one choice as the refinement sees it. A gathering choice is judged by what the builder knows
    // it yields (gives: learned drops, the wood of a woody object or a root, the food of a food source), then by the
    // resources of a group, then by its item / product; never by a broken object's own id when gives is known.
    public static FieldChoice Describe(string kind, string key, string desc, bool rememberedOre, bool visibleGoalWalk,
        IList<string> gives, IList<string> resourceItems, string itemOrProduct, bool progress, bool hungerFood, Func<string, bool> isFood)
    {
        var f = new FieldChoice { kind = kind ?? "", key = key ?? "", desc = desc ?? "", progress = progress, goalTarget = visibleGoalWalk && progress };
        bool gather = Array.IndexOf(GatherKinds, f.kind) >= 0 || f.kind == "dig" && rememberedOre;
        if (!gather) return f;
        void Add(string p) { if (!string.IsNullOrEmpty(p) && p != "None" && !f.products.Contains(p)) f.products.Add(p); }
        if (gives != null && gives.Count > 0) foreach (var p in gives) Add(p);
        else if (resourceItems != null && resourceItems.Count > 0) foreach (var p in resourceItems) Add(p);
        else Add(itemOrProduct);
        f.food = hungerFood;
        if (!f.food && isFood != null) foreach (var p in f.products) if (isFood(p)) { f.food = true; break; }
        f.visible = f.kind != "dig";
        // a remembered ore walk with an unknown product is not gathering for this rule (kept as built)
        if (f.kind == "dig" && f.products.Count == 0) f.kind = "dig-unknown";
        return f;
    }

    // Tree-only (2026-11-08 user decision, correcting the design): while a tree is open — the gather/move list, the life
    // list or the bag menu — the field options are that tree's own entries (its nav entries and leaves; a leaf that
    // starts a body action stays). No other new body action is offered (gather groups, wait, other menus, explore, the
    // continue of a run); the running body action is not stopped (browsing a tree is a lookup). Survival exceptions only:
    // the combat options while in combat (the combat-entry rule) and eating while hunger is in the danger band.
    // 검수 F2 (2026-11-08): the combat options' healing eat (kind HealKind: a healing item eaten because health is down) is a
    // combat survival option — kept in combat like the attack and the retreat. Out of combat it is an eat like any other
    // (kept only in the hunger danger band).
    // tree: "exp" / "life" / "bag" for an entry of that tree, "" otherwise. Live evidence: decisions-224158 #641/#654/#661
    // (gather list open -> dirt-wall groups chosen), #700/#710 (life list open in a craft step, 85-95 options).
    public static readonly string[] CombatKinds = { "attack", "attacknow", "retreat", "away", "step", "hit", "combo", "approach", "hold", "doorclose", "fight", "move", "wield" };   // fight/move/wield: 전투 선택지정비
    public static bool IsCombat(string kind, string key) => Array.IndexOf(CombatKinds, kind) >= 0
        || kind == "continue" && Array.IndexOf(CombatKinds, (key ?? "").Split(':')[0]) >= 0;
    public const int HungerDanger = 25;   // below this the game lowers max health and attack (AIFood.Meaning)
    public const string HealKind = "heal";   // 검수 F2: the row kind of the combat options' healing eat

    // D15 (2026-11-09 2nd run #139-#212): while the corridor run stands waiting for an exit choice ("새 공간 출구 선택 필요")
    // its exit choices (travel_turn) and the restarts of a stopped run come right after the combat options and "continue"
    // (in #139 they stood behind eating and "stop", and the list's "open" was chosen 37 times instead). Order only.
    public static bool IsExitChoice(string kind, string key) => kind == "travel_turn" || (key ?? "").StartsWith("travel:restart:", StringComparison.Ordinal);
    public static void ExitsFirst<T>(List<T> list, Func<T, bool> isExit, Func<T, bool> staysAhead)
    {
        var exits = list.FindAll(c => isExit(c));
        if (exits.Count == 0) return;
        list.RemoveAll(c => isExit(c));
        int at = 0;
        while (at < list.Count && staysAhead(list[at])) at++;
        list.InsertRange(at, exits);
    }

    // 가방상자 실기5 고칠 것 4 / 검수 B-1: the goal chest's direct errand (a store / take goal naming its chest) leads the
    // choices — after the combat options when there are any (they stay first), before "continue", the waiting corridor
    // run's exits (ExitsFirst counts it among those that stay ahead) and everything else. Put at index 0 it stopped
    // ExitsFirst's walk over the combat options at once, so the exits went before the combat options and "continue".
    public static void LeadAfterCombat<T>(List<T> list, Func<T, bool> isLead, Func<T, bool> isCombat)
    {
        int from = list.FindIndex(c => isLead(c));
        if (from < 0) return;
        var lead = list[from]; list.RemoveAt(from);
        int at = 0;
        while (at < list.Count && isCombat(list[at])) at++;
        list.Insert(at, lead);
    }

    public static string TreeOnly(List<(string kind, string key, string tree)> list, bool expOpen, bool lifeOpen, bool bagActive, bool inCombat, int hunger, out bool[] keep)
    {
        keep = new bool[list.Count];
        if (!expOpen && !lifeOpen && !bagActive) { for (int i = 0; i < keep.Length; i++) keep[i] = true; return ""; }
        var removed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            bool mine = c.tree == "exp" && expOpen || c.tree == "life" && lifeOpen || c.tree == "bag" && bagActive;
            keep[i] = mine || inCombat && (IsCombat(c.kind, c.key) || c.kind == HealKind) || hunger < HungerDanger && (c.kind == "eat" || c.kind == HealKind);
            if (!keep[i]) removed[c.kind] = removed.TryGetValue(c.kind, out int n) ? n + 1 : 1;
        }
        var parts = new List<string>(); foreach (var kv in removed) parts.Add($"{kv.Key} {kv.Value}");
        return string.Join(", ", parts);
    }

    public static string Tag(FieldChoice c, FieldGoal g)
    {
        var parts = new List<string>();
        foreach (var p in c.products)
        {
            if (p == g.item && g.item != "") parts.Add($"주요 목표 {p} 나옴");
            else if (g.prepFor.TryGetValue(p, out string forWhat)) parts.Add($"준비 재료 {p} 나옴 — {forWhat} 제작용");   // ⑨ melee #242: the pick's Wood is no goal material
            else if (g.wanted.Contains(p)) parts.Add($"주요 목표 재료 {p} 나옴");
            else foreach (var e in g.extra) if (e.item == p) { parts.Add($"보조 목표 {p} 나옴, {e.have}/{e.count}"); break; }
        }
        return parts.Count == 0 ? "" : " (" + string.Join("; ", parts) + ")";
    }

    static bool Serves(FieldChoice c, FieldGoal g)
    {
        foreach (var p in c.products)
        {
            if (g.wanted.Contains(p) || p == g.item && g.item != "") return true;
            foreach (var e in g.extra) if (e.item == p) return true;
        }
        return false;
    }

    // D16 (2026-11-09 2nd run #269-#276; HEAD decision: following stays a walk, it is not turned into the tunnel planner):
    // when the current goal's walk failed for want of a way, the cells the dig planner's route to the same target would
    // mine or break (its walls and breaks, in route order) are "the cells blocking the way". A single mine / root / break
    // choice on such a cell is kept by Refine and says so. 검수 작은 것 4 (2026-11-09): a gather group is not — it mines every
    // same-kind cell on screen (the dirt-wall fixation risk), so it follows the usual Refine rule. blockers: the route's
    // blocked cells in order; returns the 1-based position of this choice's tile among them, 0 when none.
    public static bool BlockerKind(string kind) => kind == "mine" || kind == "break" || kind == "root";
    public static int BlockerIndex(IList<(int x, int y)> blockers, int x, int y)
    {
        if (blockers == null) return 0;
        for (int i = 0; i < blockers.Count; i++) if (blockers[i].x == x && blockers[i].y == y) return i + 1;
        return 0;
    }
    public static string BlockerFact(string goalWord, int index, int total, string why)
        => $" {goalWord} 길을 막고 있음 — {goalWord}가 길 없음으로 실패했고, 그쪽으로 파서 가는 길의 막힌 칸 {total}개 중 {index}번째{(index == 1 ? "(가장 가까운 칸)" : "")}를 이것이 치움.{(string.IsNullOrEmpty(why) ? "" : " " + why)}";

    // review 고칠 것-1: the items of visible goal targets (the step's item, its missing materials, an unfilled secondary goal)
    // that sit only inside the gather/move list, sorted. F1 (검수 2026-11-09): the same set is that list's goal way.
    public static string HiddenGoalText(List<string> hidden, FieldGoal g)
    {
        var parts = new List<string>();
        var item = hidden.FindAll(h => h == g.item && g.item != "");
        var mat = hidden.FindAll(h => !(h == g.item && g.item != "") && g.wanted.Contains(h));
        var extra = hidden.FindAll(h => !(h == g.item && g.item != "") && !g.wanted.Contains(h));
        if (item.Count > 0) parts.Add($"목표 품목 {string.Join("·", item)}");
        if (mat.Count > 0) parts.Add($"목표 재료 {string.Join("·", mat)}");
        if (extra.Count > 0) parts.Add($"보조 목표 {string.Join("·", extra)}");
        return $" · {string.Join(", ", parts)} 보이는 대상 포함(펼쳐서 고름).";
    }
    public static List<string> HiddenGoal(FieldGoal g)
    {
        var hiddenGoal = new List<string>();
        foreach (var h in g.hiddenVisible) if (h == g.item && g.item != "" || g.wanted.Contains(h) || g.extra.Exists(e => e.item == h)) hiddenGoal.Add(h);
        hiddenGoal.Sort(StringComparer.Ordinal);
        return hiddenGoal;
    }

    // Marks removed choices, appends tags and the search note. Returns one line per removed kind for the log.
    public static string Refine(List<FieldChoice> list, FieldGoal g)
    {
        if (g.kind == GoalKind.None || g.lifeOpen || g.bagMenuActive) return "";
        g.item = GoalItemFor(g.kind, g.item);   // 반복오류 B: a store / place / … step's item is not something to gather
        bool listOpened = list.Exists(c => c.kind == "expedition_nav" && NavOp(c.key) != "open");
        if (listOpened) return "";
        var removed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Drop(FieldChoice c, string why) { c.removed = true; removed[why] = removed.TryGetValue(why, out int n) ? n + 1 : 1; }
        foreach (var c in list)
        {
            if (IsGather(c))
            {
                if (Serves(c, g)) { c.desc += Tag(c, g); continue; }
                if (c.progress) continue;   // review 막음-2: the builder said it moves the goal (farm seeds, cook ingredients)
                if (c.blocker && BlockerKind(c.kind)) continue;    // D16: one cell that clears the blocked way of the goal (its fact is on the choice); never a group
                if (g.foodNeed && c.food) continue;
                if (c.handOffOre) continue;   // 채집결함고침 2: Q2's row (the hand rules on: by default, not with gatherhand.off) — before, dropped here so Q2 was never asked
                Drop(c, "목표와 무관한 채집 " + c.kind);
            }
            else if (c.kind == "life_nav" && MenuFree(g.kind)) Drop(c, c.kind);
            else if (c.kind == "inventory_menu" && MenuFree(g.kind) && !g.bagFull) Drop(c, c.kind);   // review 작은 것 5: a full bag keeps a way to empty it
        }
        // "wait" goes only when other body work is offered; a follow goal keeps it (standing near the host is following —
        // the graded best answer in logged follow cases, decisions-145406 #24 / 201223 #1)
        if (g.kind != GoalKind.Follow && list.Exists(c => !c.removed && IsBodyWork(c)))
            foreach (var c in list) if (!c.removed && c.kind == "wait") Drop(c, "wait");
        bool directGoal = list.Exists(c => !c.removed && IsGather(c) && c.products.Exists(p => g.wanted.Contains(p) || p == g.item && g.item != ""));
        // review 고칠 것-1: visible goal targets that sit only inside the gather/move list keep its "open" (marked) and count as a
        // goal in view (no "화면에 목표 없음")
        var hiddenGoal = HiddenGoal(g);
        bool goalInView = hiddenGoal.Count > 0 || list.Exists(c => !c.removed && (c.goalTarget || c.visible && IsGather(c) && Serves(c, g)));
        foreach (var c in list)
            if (!c.removed && c.kind == "expedition_nav" && NavOp(c.key) == "open")
            {
                if (g.kind == GoalKind.Follow || directGoal && hiddenGoal.Count == 0) Drop(c, "expedition_nav open");
                else if (hiddenGoal.Count > 0) c.desc += HiddenGoalText(hiddenGoal, g);   // 사실 수정 2026-11-09: 품목 / 재료 / 보조 목표 apart (재실기 #44 "목표 품목 Wood" under a CopperOre goal)
            }
        if (StepGathers(g.kind) && g.wanted.Count > 0 && !goalInView)
        {
            var names = new List<string>(g.wanted); names.Sort(StringComparer.Ordinal);
            if (g.item != "" && names.Remove(g.item)) names.Insert(0, g.item);
            string what = string.Join("·", names.GetRange(0, Math.Min(3, names.Count)));
            foreach (var c in list)
                if (!c.removed && (c.kind == "explore" || c.kind == "travel_turn"))
                    c.desc += $" 화면에 목표 {what} 없음 — 목표 {what} 탐색을 위한 이동.";
        }
        var lines = new List<string>();
        foreach (var kv in removed) lines.Add($"{kv.Key} {kv.Value}");
        return string.Join(", ", lines);
    }
}
