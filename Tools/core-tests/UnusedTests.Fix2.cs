// 안 쓰는 물건 정리 묶음 ③ 고침 2 (code-review-3.md, HEAD 결정): 중-1 a gear move step checked again at its start (the four, the guards), 중-2 an
// 안씀 step never re-picked ([안 씀] full → not put, the mark stays), 하-2 Q5 only when the place is skipped otherwise, 하-5 a hotbar swap follows
// the marked piece, 하-1 an unread bag / chest leaves its marks — by value (Core AIUnusedMove.StepCheck · Repick · RoomAt, PlaceAllowed,
// GearJudged.Look); the game gate by its calls.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class UnusedTests
{
    public static void RunFix2()
    {
        bool was = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = true;
        try { Fix2Core(); Fix2Wiring(); }
        finally { ChestRoleTable.UnusedOn = was; }
    }

    static void Fix2Core()
    {
        long t0 = 3_000_000;
        // ---- 중-1 the step's start: the four and the guards again
        var mv = new GearMove { Key = GearJudged.BagKey("Grok", 7, "CopperMiningPick", 0), Item = "CopperMiningPick", Variation = 0, Slot = 7, Dur = 12, Max = 100, Value = Judge.Unused, To = "chest:5,3", ToKey = K(5, 3) };
        var same = Bag("CopperMiningPick", 7, 12); var better = Bag("CopperMiningPick", 7, 100); var other = Bag("WoodMiningPick", 7, 12);
        var held = Bag("CopperMiningPick", 7, 12); held.Guard = true; var plan = Bag("CopperMiningPick", 7, 12); plan.PlanUse = GearPlanUse.Step("give", "CopperMiningPick");
        Check(AIUnusedMove.StepCheck(mv, same, true) == AIUnusedMove.StepWhy.Go && AIUnusedMove.StepCheck(mv, better, true) == AIUnusedMove.StepWhy.Changed
            && AIUnusedMove.StepCheck(mv, other, true) == AIUnusedMove.StepWhy.Gone && AIUnusedMove.StepCheck(mv, null, true) == AIUnusedMove.StepWhy.Gone
            && AIUnusedMove.StepCheck(mv, held, true) == AIUnusedMove.StepWhy.Guarded && AIUnusedMove.StepCheck(mv, plan, true) == AIUnusedMove.StepWhy.PlanUse,
            "FIX2 중-1 the step's start: the four the same → put; a better piece came into slot 7 (12 → 100), another item, nothing, the hand, a plan's piece → not put");
        // ... and the mark is settled by the H4 rule: the 100% swapped into slot 7, the marked 12% now in slot 3 → the mark follows to 3 (하-5 too)
        var j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12), Judge.Unused, 60, "Grok", t0);
        var ev = j.Look(new List<GearPiece> { better, Bag("CopperMiningPick", 3, 12) }, "Grok", null, t0 + 1);
        Check(j.Get(GearJudged.BagKey("Grok", 3, "CopperMiningPick", 0))?.Value == Judge.Unused && j.Get(mv.Key)?.Value == Judge.Asked && ev.Count == 0,
            "FIX2 하-5 HEAD H4: the hotbar swapped a better piece into the marked slot — the mark follows the marked piece to slot 3 (not cleared)");
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12), Judge.Unused, 60, "Grok", t0);
        var hand3 = Bag("CopperMiningPick", 3, 12); hand3.Guard = true;
        ev = j.Look(new List<GearPiece> { better, hand3 }, "Grok", null, t0 + 1);
        Check(j.Get(mv.Key)?.Value == Judge.Asked && j.Get(hand3.Key)?.Value == Judge.Asked && ev.Count == 1 && ev[0].Contains("표시 지움 — 다른 조각"), "FIX2 하-5: the marked piece only in the hand (a guard) → not followed, the mark goes");
        // ---- 중-2 an 안씀 step: its [안 씀] full now → not put (never re-picked); a 나눔 step may go to another gear chest
        var (rows, t) = Base(); var share = new GearMove { Key = GearJudged.BagKey("Grok", 8, "CopperMiningPick", 0), Item = "CopperMiningPick", Slot = 8, Dur = 100, Max = 100, Value = Judge.Share, To = "chest:-5,-1" };
        bool roomNow = AIUnusedMove.RoomAt(rows, K(5, 3)); rows.Find(c => c.X == 5 && c.Y == 3).Free = 0; bool roomFull = AIUnusedMove.RoomAt(rows, K(5, 3));
        var sh = Bag("CopperMiningPick", 8, 100);
        Check(roomNow && !roomFull && !AIUnusedMove.RoomAt(rows, K(99, 99)) && AIUnusedMove.StepCheck(mv, same, roomFull) == AIUnusedMove.StepWhy.UnusedFull
            && !AIUnusedMove.Repick(mv) && AIUnusedMove.Repick(share) && AIUnusedMove.StepCheck(share, sh, false) == AIUnusedMove.StepWhy.Go
            && AIUnusedMove.StepWord(AIUnusedMove.StepWhy.UnusedFull) == "[안 씀] 상자에 자리 없음",
            "FIX2 중-2: an 안씀 step whose [안 씀] filled meanwhile → not put ('[안 씀] 상자에 자리 없음'), never re-picked into a gear chest; a 나눔 step may be re-picked");
        // ---- 하-1 a bag / chest not read: the marks are left (looked at again next time)
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12), Judge.Unused, 60, "Grok", t0);
        var cm = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 2, 12, 100, K(-5, -1), -5, -1); j.Answer(cm, Judge.Unused, 40, "Grok", t0);
        ev = j.Look(new List<GearPiece>(), "Grok", null, t0 + 1, new HashSet<string> { "Grok" });
        var ev2 = j.Look(new List<GearPiece>(), "Grok", new[] { K(-5, -1) }, t0 + 2);
        Check(ev.Count == 0 && ev2.Count == 2 && j.Count == 0, "FIX2 하-1: my bag and the chest not read → both marks left, no event; read and gone → both go (2 events)");
    }

    static void Fix2Wiring()
    {
        string gate = BagTidyTests.Src("AIPlanner.StoreRoute.cs"), mv = BagTidyTests.Src("AIPlanner.UnusedMove.cs"), facts = BagTidyTests.Src("AIUnusedGearFacts.cs"), un = BagTidyTests.Src("AIPlanner.Unused.cs");
        Check(gate.Contains("if (AIPlanShare.Soft(kind)) { if (UnusedStepGate(server, player, st, out bool keepWhere)) return true; if (!keepWhere && CodeStoreRecheck(server, player, st, now)) return true; return false; }")
            && mv.Contains("keepWhere = !AIUnusedMove.Repick(mv);") && mv.Contains("var why = read ? AIUnusedMove.StepCheck(mv, now, room) : AIUnusedMove.StepWhy.Gone;")
            && mv.Contains("if (mv.Value == Judge.Share && !string.IsNullOrEmpty(st.Where)) mv.To = st.Where;"),
            "FIX2 wiring 중-1 · 중-2: a tidy step's start asks UnusedStepGate (StepCheck) before CodeStoreRecheck; an 안씀 step is never re-picked; a 나눔 step done says where it went");
        Check(un.Contains("j.LookNotes(f.LedgerPieces(), f.Me, f.ChestsRead, unix, f.Unread, unusedChests);") && un.Contains("&& f.Judgeable(p) && j.Due(") && un.Contains("f?.Pieces.FindAll(f.Judgeable)") && mv.Contains("j.LookNotes(f.LedgerPieces(), f.Me, f.ChestsRead, UnusedUnix, f.Unread);") && facts.Contains("if (roles != null) f.ChestsRead.Add(key);")
            && mv.Contains("if (!UnusedHasMarks(j, me)) return none;"),
            "FIX2 wiring 하-1 (what was not read is left) · 하-2 (no mark → nothing to move)");
    }
}
