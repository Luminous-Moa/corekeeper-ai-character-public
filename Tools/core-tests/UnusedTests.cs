// 안 쓰는 물건 정리 묶음 ② (2026-11-17-안쓰는물건정리 design.md 개정 3.4, 7-2 · 8-1 X3 · X4 · X5 · X6): the [안 씀] chest (Core/AIChestSort.cs ·
// AIChestRoles.cs · AIChestReport.cs), the gear facts and the judged ledger (Core/AIUnusedGear.cs · AIGearJudged.cs), the asking member and
// the answer's "gear" (Core/AIUnusedAsk.cs), and the wiring read from the game sources. The rules are tested by values (묶음 ①의 교훈:
// the source strings only check the order of calls).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class UnusedTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "UNUSED " + what);
    static string K(int x, int y) => ChestSortTests.K(x, y);
    static SortChest C(int x, int y, params (string item, int n)[] items) => ChestSortTests.C(K(x, y), x, y, items);
    static int G(string item) => ChestSortTests.GroupOf(item);
    static int S(string item) => ChestSortTests.StackOf(item);
    static StoreItem SI(string item, int n, int slot = -1) => new StoreItem { Item = item, N = n, Stack = S(item), Group = G(item), Slot = slot };

    // a main base: [광물] 2,-2 · [장비] -5,-1 · [음식] -3,0 · [블록] -4,1 · [재료] 4,1 · [설치물] 3,1 · an [안 씀] at 5,3 (the mark given by on)
    static (List<SortChest> rows, ChestRoleTable t) Base(bool unusedMark = true)
    {
        var rows = new List<SortChest>
        {
            C(2, -2, ("CopperOre", 10)), C(-5, -1, ("CopperPickaxe", 1)), C(-3, 0, ("Mushroom", 3)), C(-4, 1, ("WallDirt", 40)),
            C(4, 1, ("Fiber", 3)), C(3, 1, ("Torch", 5)), C(5, 3, ("TinSword", 1), ("WoodenHoe", 1)), C(5, 0), C(-1, -3),
        };
        var t = new ChestRoleTable { Assigned = true };
        void Role(int x, int y, int g) { var r = t.Of(K(x, y)); r.R[g] = 1; }
        Role(2, -2, 1); Role(-4, 1, 2); Role(4, 1, 3); Role(-3, 0, 4); Role(-5, -1, 5); Role(3, 1, 6);
        foreach (var c in rows) t.Seen.Add(c.Key);
        if (unusedMark) { var u = t.Of(K(5, 3)); u.Keep = true; u.Unused = true; u.By = "호스트"; }
        return (rows, t);
    }
    static T WithOn<T>(bool on, Func<T> f) { bool was = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = on; try { return f(); } finally { ChestRoleTable.UnusedOn = was; } }

    // ---------------------------------------------------------------- X3 (design 3장, 7-2 X3 1 ~ 10)
    public static void RunX3()
    {
        bool was = ChestRoleTable.UnusedOn;
        try { X3Core(); X3Wiring(); }
        finally { ChestRoleTable.UnusedOn = was; }
    }
    static void X3Core()
    {
        ChestRoleTable.UnusedOn = true;
        var (rows, t) = Base();
        string uk = K(5, 3);
        // 0 the label and the keep rules it rides on
        Check(t.Label(uk) == "[안 씀]" && t.Keep(uk) && t.IsUnused(uk) && !t.Spare(uk), "X3-0 an Unused row is a keep chest labelled [안 씀] while on");
        var t2 = Base().t; var u2 = t2.Of(K(-1, -3)); u2.Keep = true; u2.Unused = true;
        Check(t2.Label(K(-1, -3)) == "[안 씀]" && t2.Label(uk) == "[안 씀2]" && t2.UnusedKeys().Count == 2, $"X3-0 둘째부터 [안 씀2] (ordinal key): {t2.Label(K(-1, -3))} · {t2.Label(uk)}");
        Check(WithOn(false, () => t.Label(uk) == "[뺌]" && !t.IsUnused(uk) && t.Keep(uk) && t.UnusedKeys().Count == 0), "X3-0 off: the same row is [뺌] (a keep chest), the mark kept");
        // 1 순위·Expand never choose [안 씀] (a non-gear item, a gear item not named there)
        int sub;
        Check(AIChestSort.RoleRank(rows.Find(c => c.Key == uk), t, 5, "TinPickaxe", 1, out sub) < 0 && AIChestSort.RoleOrder(rows, t, 1, "CopperOre", 9999, 0, 0).All(x => x.c.Key != uk)
            && AIChestSort.RoleOrder(rows, t, 5, "TinPickaxe", 1, 0, 0).All(x => x.c.Key != uk), "X3-1 the deposit ranks never take [안 씀] (ore or gear)");
        var e1 = AIChestSort.Expand(new StoreAsk { Named = "base" }, new[] { SI("CopperOre", 5), SI("TinPickaxe", 1, 7) }, rows, t, true, 0, 0);
        Check(e1.Status == ExpandStatus.Ok && e1.Steps.All(s => s.Chest != uk) && e1.Steps.Any(s => s.Item == "TinPickaxe" && s.Chest == K(-5, -1)), "X3-1 Expand of a base store: nothing into [안 씀] — the pick to [장비]");
        var e1b = AIChestSort.Expand(new StoreAsk { Named = "chest:" + uk, NamedKey = uk }, new[] { SI("CopperOre", 5) }, rows, t, true, 0, 0);
        Check(e1b.Steps.Count == 1 && e1b.Steps[0].Chest == K(2, -2), "X3-1 an ore store naming [안 씀] goes to its role chest (not a gear item)");
        // 2 a gear store naming [안 씀] → there; full → another [안 씀]; none → no room
        var e2 = AIChestSort.Expand(new StoreAsk { Slot = 7, Named = "chest:" + uk, NamedKey = uk }, new[] { SI("TinPickaxe", 1, 7) }, rows, t, true, 0, 0);
        Check(e2.Steps.Count == 1 && e2.Steps[0].Chest == uk && e2.Steps[0].Label == "[안 씀]" && e2.Unchanged, $"X3-2 a gear slot store naming [안 씀] goes there (as named): {string.Join(",", e2.Steps.Select(s => s.Chest))}");
        var full = rows.ConvertAll(c => c); var fu = full.Find(c => c.Key == uk); fu.Free = 0;
        var t3 = Base().t; var u3 = t3.Of(K(-1, -3)); u3.Keep = true; u3.Unused = true;
        var e3 = AIChestSort.Expand(new StoreAsk { Slot = 7, Named = "chest:" + uk, NamedKey = uk }, new[] { SI("TinPickaxe", 1, 7) }, full, t3, true, 0, 0);
        Check(e3.Steps.Count == 1 && e3.Steps[0].Chest == K(-1, -3) && e3.Steps[0].Label == "[안 씀]", "X3-2 the named [안 씀] full: another [안 씀] with room");
        var e4 = AIChestSort.Expand(new StoreAsk { Slot = 7, Named = "chest:" + uk, NamedKey = uk }, new[] { SI("TinPickaxe", 1, 7) }, full, t, true, 0, 0);
        Check(e4.Status == ExpandStatus.NoRoom && e4.Steps.Count == 0 && e4.Left.ContainsKey("TinPickaxe") && e4.Next == ExpandNext.Blocked, "X3-2 no [안 씀] with room: NoRoom (the step ends blocked, never into a role chest)");
        fu.Free = 16;
        // 3 no ping-pong: [안 씀]'s gear is never misplaced; a non-gear item there is (K7 takes it to its role chest)
        Check(AIChestSort.MisplacedSlots(rows.Find(c => c.Key == uk), t, G, S) == 0, "X3-3 [안 씀] holding gear only: 0 misplaced");
        var mixed = C(5, 3, ("TinSword", 1), ("WallDirt", 20)); var rows3 = rows.ConvertAll(c => c.Key == uk ? mixed : c);
        Check(AIChestSort.MisplacedSlots(mixed, t, G, S) == 1, "X3-3 [안 씀] holding dirt: its dirt slot is misplaced");
        var plan = AIChestSort.Plan(new SortPlanFacts { Chests = rows3, Roles = t, GroupOf = G, StackOf = S, BagFree = 10 });
        Check(plan.From == uk && plan.Takes.Count == 1 && plan.Takes[0].Item == "WallDirt" && plan.Takes[0].To == K(-4, 1), $"X3-3 K7 takes the dirt out of [안 씀] to [블록], the sword stays: {plan.From} {string.Join(",", plan.Takes.Select(x => x.Item + "→" + x.To))}");
        var gearOut = rows.ConvertAll(c => c); gearOut.Add(C(6, 6, ("TinPickaxe", 1)));   // a spare holding a pick: K7 never carries it into [안 씀]
        var plan2 = AIChestSort.Plan(new SortPlanFacts { Chests = gearOut, Roles = t, GroupOf = G, StackOf = S, BagFree = 10 });
        Check(plan2.Takes.All(x => x.To != uk), "X3-3 K7 never takes anything into [안 씀] (a pick in a spare goes to [장비])");
        Check(WithOn(false, () => AIChestSort.MisplacedSlots(mixed, t, G, S) == 0 && AIChestSort.Plan(new SortPlanFacts { Chests = rows3, Roles = t, GroupOf = G, StackOf = S, BagFree = 10 }).From != uk),
            "X3-3 off: the same chest is [뺌] — nothing in it is misplaced, never a source");
        // 4 the place check: an empty [안 씀] is no empty chest
        var rows4 = new List<SortChest> { C(2, -2, ("CopperOre", 9999 * 18)), C(5, 3) }; rows4[0].Free = 0;
        var t4 = new ChestRoleTable { Assigned = true }; t4.Of(rows4[0].Key).R[1] = 1; var r4 = t4.Of(rows4[1].Key); r4.Keep = true; r4.Unused = true;
        var d4 = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = true, TableLive = true, BaseId = "main", Count = 1, Chests = rows4, Roles = t4, Want = new List<ChestWant> { new ChestWant { Item = "CopperOre", Group = 1, N = 5, Stack = 9999 } } });
        Check(d4.Checked && d4.Empty == 0 && d4.Allow, $"X3-4 an empty [안 씀] is not counted as an empty chest (the place allowed when the rest are full): empty {d4.Empty} allow {d4.Allow}");
        // 5 kept through Assign (:302), Expand's copy (:650), Sync, Revive, 다시
        var a5 = AIChestSort.Assign(rows, true, t, G, S);
        Check(a5 != null && a5.IsUnused(uk) && a5.Label(uk) == "[안 씀]", "X3-5 Assign (the first roles again) keeps [안 씀] (검수 B1)");
        var again = AIChestRoles.Again(t, rows, true, G, S, 1);
        var rows5 = rows.ConvertAll(c => c); rows5.Add(C(9, 9));
        var sync = AIChestRoles.Sync(t, rows5, true, (x, y) => -1, G, S, 2);
        var dead = new ChestRoleTable { Assigned = true }; var dk = dead.Of(uk); dk.Keep = true; dk.Unused = true;
        var rev = AIChestRoles.Revive(dead, rows, true, G, S, 3);
        Check(again != null && again.IsUnused(uk) && sync.Table.IsUnused(uk) && rev != null && rev.IsUnused(uk) && rev.Roled, "X3-5 다시 · Sync (a chest added) · Revive keep [안 씀]");
        var e5 = AIChestSort.Expand(new StoreAsk { Named = "base" }, new[] { SI("Fiber", 5) }, rows, t, true, 0, 0);
        Check(e5.Steps.All(s => s.Chest != uk) && t.IsUnused(uk), "X3-5 Expand's scratch copy keeps the mark (no store into it, the table unchanged)");
        // 6 뺌 풀기 on [안 씀] lifts Unused too (검수 B2); a role set lifts it
        var t6 = Base().t; t6 = AIChestRoles.SetKeep(t6, rows, uk, false, 4);
        var t6b = Base().t; t6b = AIChestRoles.HostSet(t6b, uk, 5, 4);
        Check(t6.Get(uk) is ChestRole r6 && !r6.Keep && !r6.Unused && t6.Spare(uk) && t6b.Get(uk) is ChestRole r6b && !r6b.Keep && !r6b.Unused && r6b.R[5] == 1, "X3-6 뺌 풀기 on [안 씀] → a spare (Unused lifted); 정함 → that role (Unused lifted)");
        // 7 saved: no mark → the bytes as before; on → off → on keeps the same chest [안 씀] (검수 B3)
        var plain = Base(false).t; var st = new ChestRoleStore(); st.Bases["main"] = plain; string w0 = st.Write();
        Check(!w0.Contains("unused") && ChestRoleStore.Parse(w0).Write() == w0, "X3-7 a table with no [안 씀]: the file has no 'unused' key (as before) and reads back the same");
        var st1 = new ChestRoleStore(); st1.Bases["main"] = t; string w1 = st1.Write();
        string w2 = WithOn(false, () => { var p = ChestRoleStore.Parse(w1); return p.Get("main").Label(uk) == "[뺌]" ? p.Write() : "label?"; });
        var back = ChestRoleStore.Parse(w2);
        Check(w1.Contains("\"keep\":true,\"unused\":true") && w2 == w1 && back.Get("main").IsUnused(uk) && back.Get("main").Label(uk) == "[안 씀]", "X3-7 on → off (read as [뺌], written again) → on: the same chest is [안 씀]");
        // 8 the host's 안씀 · 풀기
        var t8 = Base(false).t; t8 = AIChestRoles.SetUnused(t8, rows, K(-3, 0), true, 5);
        bool foodMoved = t8.Rank(K(-3, 0), 4) == 0 && t8.MaxRank(4) == 1, set8 = t8.IsUnused(K(-3, 0)) && t8.Get(K(-3, 0)).By == "호스트";
        var t8b = AIChestRoles.SetUnused(t8, rows, K(-3, 0), false, 6);
        Check(set8 && foodMoved && t8b.Spare(K(-3, 0)) && !t8b.Get(K(-3, 0)).Unused, "X3-8 /ai 상자 용도 안씀 x,y: its roles go as 뺌's ([음식] moves on), [안 씀]; 풀기: a spare");
        var t8c = Base(false).t; t8c = AIChestRoles.SetKeep(t8c, rows, K(5, 0), true, 7); t8c = AIChestRoles.SetUnused(t8c, rows, K(5, 0), true, 8);
        Check(t8c.IsUnused(K(5, 0)) && t8c.Label(K(5, 0)) == "[안 씀]", "X3-8 a [뺌] chest made [안 씀]");
        // 9 the rule line (Q8): a new argument only; the longest ≤ 165; the view says it only with a [안 씀] chest while on
        string r0 = AIChestSort.RuleLine(true, true, true, true, "빈 상자 18 / 못 본 상자 3");
        string ru = AIChestSort.RuleLine(true, true, true, true, "빈 상자 18 / 못 본 상자 3", true);
        Check(AIChestSort.RuleLine(true, true, false) == AIChestSort.RuleLine(true, true, false, true, "", false) && !r0.Contains("안 씀") && ru.Contains(AIChestSort.RuleUnused.Trim()) && ru.EndsWith(AIChestSort.RuleHost) && ru.Length <= 165,
            $"X3-9 the rule line: as before without the argument (SORT 39), with it ' [안 씀]=…' before the host words, the longest {ru.Length} ≤ 165");
        var v = AIChestReport.View(rows, t, new string[0]); var v0 = WithOn(false, () => AIChestReport.View(rows, t, new string[0])); var vn = AIChestReport.View(rows, Base(false).t, new string[0]);
        Check(v.Unused && AIChestReport.Head(v).Contains("[안 씀]=") && v.Tags[uk] == "[안 씀]" && !v0.Unused && v0.Tags[uk] == "[뺌]" && !vn.Unused && AIChestReport.Head(vn) == AIChestSort.RuleLine(true, true, false, true, vn.Counts),
            "X3-9 team.base: the tag [안 씀] and the rule words while on with one; off ([뺌]) or none: the head line as before");
        // the audit (3-2): left out, its gear said apart
        var au = AIChestSort.Audit(rows3, t, G, S); string al = AIChestSort.AuditLine("main", au);
        string al0 = WithOn(false, () => AIChestSort.AuditLine("main", AIChestSort.Audit(rows3, t, G, S)));
        Check(au.Chests == rows3.Count - 1 && al.EndsWith(" unused=5,3/1") && !al0.Contains("unused="), $"X3 audit: [안 씀] left out, 'unused=x,y/<gear slots>' after the line (off: as before): {al}");
    }
    static void X3Wiring()
    {
        string ds = BagTidyTests.Src("AIDecisions.cs"), sh = BagTidyTests.Src("AIShare.ChestSort.cs");
        Check(ds.Contains("ChestRoleTable.UnusedOn = ChestSortActive;"), "X3 wiring: the Core roles read [안 씀] only while chest sorting is active (set with the switch every second)");
        int op = sh.IndexOf("else if (op == \"안씀\" || op == \"unused\")", StringComparison.Ordinal);
        Check(op > 0 && sh.IndexOf("AIChestRoles.SetUnused(t, rows, c.Key, !back, unix)", op, StringComparison.Ordinal) > op, "X3 wiring: /ai 상자 용도 안씀 x,y [풀기] only while unused is active");
    }
}
