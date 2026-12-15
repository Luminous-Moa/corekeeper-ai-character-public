// StoreNamedChestTests — 기지범위 v2 TPC 실기 bu02 결함 고침 B (2026-11-27, bu02-defects.md 1a · 1b): each check fails on ebb3ad68.
//   1a  a store naming one chest (where chest:x,y) is offered that chest only — no walk to another remembered chest (bu02: its chest
//       unreachable, it walked to (-32,30) outside the base and ended '넣을 상자 없음'), no chest placed or taken out for it
//   1b  its blocked words say why the named chest gave no row (the last errand's own words, no known way, not remembered)
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class StoreNamedChestTests
{
    public static void Run() { Rule(); Words(); Wiring(); UsableProgress(); FailTile(); }

    // review-bu02fix 중요 1: the named chest's why is said when no row the rules may take leads to the goal — the failed errand row,
    // left out 45 s after its failure (NoteEnd), stays in the build but no longer counts; before the failure, or after the 45 s, it does
    static void UsableProgress()
    {
        var P = CraftScriptParams.Default;
        var st = new CraftScriptState(1);
        string key = "inventory:errand_store:-87,55";
        var rows = new List<CraftRow> { new CraftRow { Kind = "inventory", Key = key, ExKey = key, Role = CraftRole.Chest } };
        var build = new List<(string key, bool progress)> { (key, true), ("eat:Mushroom", false) };
        bool before = st.NoUsableProgress(build, 0f);
        var f = new CraftFacts { Step = GoalKind.Store, Now = 0f, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80 };
        var p = st.Decide(rows, f, P);
        st.NoteEnd(st.CommitRunKey, 1, "기억한 상자 chest:-87,55로 가지 못함: 보이는 상자까지 걷는 길 없음", false, 5f, P);   // the errand failed: left out
        bool afterFail = st.NoUsableProgress(build, 10f);
        bool later = st.NoUsableProgress(build, 5f + P.FailExcludeSeconds + 1f);
        bool oldRule = !build.Exists(c => c.progress);   // what the wiring read before: the left-out row still counted
        bool noRow = st.NoUsableProgress(new List<(string key, bool progress)> { ("eat:Mushroom", false) }, 10f);
        Program.Check(p.Index == 0 && !before && afterFail && !later && !oldRule && noRow,
            $"STORENAMED usable (review-bu02fix 중요 1): a failed errand row left out no longer counts as a row toward the goal, so the named chest's why is said — before {before}, after the failure {afterFail}, after the 45 s {later}, the old rule {oldRule}");
    }

    // review-bu02fix 사소 4: the kept failure counts for the goal's named chest by its tile — a where with a space names the same chest;
    // another chest, another goal revision or a where naming no chest does not
    static void FailTile()
    {
        bool spaced = AIChestSort.NamedFailFor(true, -87, 55, true, true, -87, 55);   // GoalChest("chest:-87, 55") reads (-87,55)
        bool other = AIChestSort.NamedFailFor(true, -87, 55, true, true, -32, 30);
        bool oldGoal = AIChestSort.NamedFailFor(true, -87, 55, false, true, -87, 55);
        bool noneKept = AIChestSort.NamedFailFor(false, 0, 0, true, true, 0, 0);
        bool notChest = AIChestSort.NamedFailFor(true, -87, 55, true, false, 0, 0);
        Program.Check(spaced && !other && !oldGoal && !noneKept && !notChest,
            $"STORENAMED tile (review-bu02fix 사소 4): the kept errand end matches the named chest by tile and the goal the errand started under — {spaced} {other} {oldGoal} {noneKept} {notChest}");
    }

    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = src.IndexOf('{', i); if (b < 0) return ""; int d = 0;
        for (int k = b; k < src.Length; k++) { if (src[k] == '{') d++; else if (src[k] == '}' && --d == 0) return src.Substring(b, k - b + 1); }
        return "";
    }

    static void Rule()
    {
        Program.Check(AIChestSort.NamedChestOnly(true, -87, 55, -87, 55) && !AIChestSort.NamedChestOnly(true, -87, 55, -32, 30) && AIChestSort.NamedChestOnly(false, 0, 0, -32, 30),
            "STORENAMED rule (bu02 결함 1a): a store naming chest:-87,55 is offered that chest only (not (-32,30)); naming none, every chest");
    }

    static void Words()
    {
        string fail = "기억한 상자 chest:-87,55로 가지 못함: 뚫을 수 있는 길 없음: 목표 쪽은 아직 못 본 땅(경계 84칸); 목표 쪽 메우지 않은 물·구덩이 20칸(기지 안 물)";
        string a = CraftScriptState.StoreNoChestWhy(CraftScriptState.NamedStoreNote("chest:-87,55", true, fail, ""));
        string b = CraftScriptState.StoreNoChestWhy(CraftScriptState.NamedStoreNote("chest:-87,55", true, "", "아는 길 없음(벽 너머)"));
        string c = CraftScriptState.StoreNoChestWhy(CraftScriptState.NamedStoreNote("chest:-87,55", false, "", ""));
        string none = CraftScriptState.NamedStoreNote("chest:-87,55", true, "", "");
        string longFail = CraftScriptState.NamedStoreNote("chest:1,1", true, new string('가', 400), "");
        Program.Check(a.StartsWith("넣을 상자 없음 — 기억한 상자 chest:-87,55로 가지 못함: 뚫을 수 있는 길 없음") && a.Contains("기지 안 물") && a.EndsWith("다른 상자로 넘기지 않음")
                      && b == "넣을 상자 없음 — 지목한 상자 chest:-87,55로 가는 아는 길 없음(벽 너머) — 다른 상자로 넘기지 않음"
                      && c == "넣을 상자 없음 — 지목한 상자 chest:-87,55를 기억하지 못함 — 다른 상자로 넘기지 않음"
                      && none == "" && longFail == new string('가', 400) + " — 다른 상자로 넘기지 않음",
            $"STORENAMED words (bu02 결함 1b): the blocked words say why the named chest gave no row — {a} | {b} | {c}");
    }

    static void Wiring()
    {
        string bse = NoComments(Src("AIBase.cs"));
        string sf = Body(bse, "internal static bool StoreChestFor(World server, AIGoal g, ChestMem m, bool sortOn, bool namedWhere)");
        int nc = sf.IndexOf("AIChestSort.NamedChestOnly(named, nt.x, nt.y, m.tile.x, m.tile.y)", StringComparison.Ordinal), pick = sf.IndexOf("AIBasePick.Is(g.where)", StringComparison.Ordinal);
        Program.Check(sf.Contains("bool named = AIChestAreas.GoalChest(g.where, out int2 nt);") && nc > 0 && pick > nc,
            "STORENAMED wiring (1a): StoreChestFor (the in-view store and the walk to a remembered chest) keeps a named chest's store to that chest first");
        int ph = bse.IndexOf("bool placeHere = !StoreAwayFromBase(g, pos);", StringComparison.Ordinal), off = bse.IndexOf("if (AIChestAreas.GoalChest(g.where, out _)) placeHere = false;", StringComparison.Ordinal);
        int place = bse.IndexOf("&& placeHere && !BaseRoom()", StringComparison.Ordinal);
        Program.Check(ph > 0 && off > ph && place > off,
            "STORENAMED wiring (1a): a named chest's store places / takes out no chest for it (placeHere false before the place and take-out lines)");
        string inv = NoComments(Src("AIInventory.cs"));
        string end = Body(inv, "private BodyInput ErrandEnd(World world, SkillStatus status, string reason, ErrandFailKind kind = ErrandFailKind.Other, SkillEnd? end = null, bool unseen = false, bool record = true)");
        Program.Check(end.Contains("if (_move == null || !_move.silentFailure)") && end.Contains("if (record && status == SkillStatus.Failed && _move != null) AIBase.ErrandEnded(_move.errandTile, reason, _errandGoal, true, kind, Key ?? _move.key ?? \"\", unseen);") && !end.Contains("로 가지 못함")
                      && end.IndexOf("ErrandEnded", StringComparison.Ordinal) < end.IndexOf("return Finish(status, reason);", StringComparison.Ordinal),
            "STORENAMED wiring (1b) · CT-G4: every failed end of a chest errand keeps the chest, its words and the goal it started under (ErrandEnd)");
        Program.Check(bse.Contains("AIChestSort.NamedFailFor(S.errandFailHas, S.errandFailTile.x, S.errandFailTile.y, S.errandFailGoal != null && ReferenceEquals(S.errandFailGoal, AIGoals.Goal), named, wt.x, wt.y) ? S.errandFailWhy : \"\"")
                      && bse.Contains("internal static bool ErrandFailedFor(AIGoal g) => S.errandFailHas && S.errandFailed && g != null && ReferenceEquals(S.errandFailGoal, g);"),
            "STORENAMED wiring (1b) · CT-G4: the kept words count for the goal the errand started under and its chest only; ErrandFailedFor only for an end that failed");
        string cs = NoComments(Src("AIBrain.CraftScript.cs"));
        int lbl = cs.IndexOf("storeWhyDone:", StringComparison.Ordinal), nn = cs.IndexOf("CraftScriptState.NamedStoreNote(Goal.where, nm != null, AIBase.ErrandFailWhy(Goal.where), route, ", StringComparison.Ordinal);
        Program.Check(lbl > 0 && nn > lbl && cs.Contains("Goal.kind == GoalKind.Store && AIChestAreas.GoalChest(Goal.where, out int2 nTile) && st.NoUsableProgress(cands.ConvertAll(c => (c.key ?? \"\", c.progress)), now)") && cs.Contains("if (note != \"\") f.ChestNote = note;"),
            "STORENAMED wiring (1b): the ① rules' facts carry the named chest's why into ChestNote (the store's blocked words) when no row leads to the goal");
    }
}
