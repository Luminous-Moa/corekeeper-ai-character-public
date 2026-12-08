// ErrandLookTests — 보관 지목 상자 못 본 땅 (2026-11-27, unseen-trip.md, 사용자 결정 ㄱ안): each check fails on b25261d4.
//   a store naming one chest whose walk failed with unseen ground on the target's side goes to look first (a reachable tile in view
//   with new ground to see, nearest the target first — not needing to be closer than here) and tries again; at most MaxLooks, a look
//   that showed no new ground ends it; the failure words say how many looks were made (bu02: Gemini ended at the known ground's edge
//   (-66,54) with unseen ground beside it and never went to look)
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class ErrandLookTests
{
    public static void Run() { Rule(); Pick(); Cap(); Words(); Wiring(); OtherWords(); Sequence(); Fresh(); LookClock(); ClockWiring(); Cut(); }

    // review-bu02fix 중요 2: unseen ground said in the trip's other words (crossfill / plain path / walk-only, the shared search) starts the
    // look too; a failure with none of them does not
    static void OtherWords()
    {
        string cross = "기억한 상자 chest:-87,55로 가지 못함: 뚫을 수 있는 길 없음: 아직 못 본 곳을 지나야 함(경계 31칸); 메우지 않은 물·구덩이 12칸(기지 안 물)";
        string plain = "기억한 상자 chest:-87,55로 가지 못함: 뚫을 수 있는 길 없음: 아직 못 본 곳을 지나야 함";
        string walk = "기억한 상자 chest:-87,55로 가는 아는 길 없음: 열린 아는 길 없음(아직 못 본 곳을 지나야 함)";
        string shared = "기억한 상자 chest:-87,55로 가지 못함: 공유 검색에서 관측한 범위에 뚫을 수 있는 경로 없음; 미관측 경계 40칸";
        string tool = "기억한 상자 chest:-87,55로 가지 못함: 뚫을 수 있는 길 없음: 도구 부족 벽 3개(WallStone, 추정 피해 10)로 막힘";
        bool a = AIErrandLook.Next("errand_store", true, cross, 0, true, out _), b = AIErrandLook.Next("errand_store", true, plain, 0, true, out _);
        bool c = AIErrandLook.Next("errand_store", true, walk, 0, true, out _), d = AIErrandLook.Next("errand_store", true, shared, 0, true, out _);
        bool e = AIErrandLook.Next("errand_store", true, tool, 0, true, out string se);
        Program.Check(a && b && c && d && !e && se == "",
            $"ERRANDLOOK other words: every way the trip says unseen ground (crossfill, plain, walk-only, shared search) starts a look; a tool-short wall does not — {a} {b} {c} {d} {e}");
    }

    // review-bu02fix 중요 2: one errand played through — the first failure (bu02 words) looks, the walk tried again fails in other words
    // (a tool-short wall now in view) and still looks while looks are left and new ground was seen; at 3 it ends with the cap
    static void Sequence()
    {
        string tool = "기억한 상자 chest:-87,55로 가지 못함: 뚫을 수 있는 길 없음: 도구 부족 벽 3개(WallStone, 추정 피해 10)로 막힘";
        var fails = new[] { Bu02Why, tool, tool, tool };
        int looks = 0; string stop = ""; int seen = 100, before = 0; var log = new List<string>();
        foreach (var why in fails)
        {
            bool sawNew = looks == 0 || AIErrandLook.SawNew(before, seen);
            if (AIErrandLook.Next("errand_store", true, why, looks, sawNew, out stop)) { looks++; before = seen; seen += 7; log.Add("look"); continue; }
            log.Add("end:" + stop); break;
        }
        string words = AIErrandLook.WithWords(tool, looks, stop);
        // a look that showed nothing: the next failure ends it with that reason
        bool noNew = !AIErrandLook.Next("errand_store", true, tool, 1, false, out string s2) && s2 == AIErrandLook.StopNoNew;
        Program.Check(looks == 3 && stop == AIErrandLook.StopMax && string.Join(",", log) == "look,look,look,end:" + AIErrandLook.StopMax && words.Contains("(목표 쪽 보러 3번 감 · 최대 3번)") && noNew,
            $"ERRANDLOOK sequence: a walk tried again after a look goes on looking whatever words it fails with, up to {AIErrandLook.MaxLooks}, and the end says why — {string.Join(",", log)} | {words}");
    }

    // review-bu02fix 사소 1: the walk tried again after a look is planned afresh (FirstImmediate), the first one by the decision's cache
    static void Fresh()
    {
        string inv = NoComments(Src("AIInventory.cs"));
        string tick = Body(inv, "private BodyInput ErrandTick(World world, Entity player, float now)");
        string failed = Body(inv, "private BodyInput ErrandWalkFailed(World world, Entity player, string where, WalkFailWords walk, float now)");
        // review-bu02fix-2 사소 A: once per look — the first plan after a look is fresh, the ones after it (chest out of view on the way) cached
        bool pending = false, before = AIErrandLook.TakeFresh(ref pending);
        pending = true;   // a look
        bool first = AIErrandLook.TakeFresh(ref pending), second = AIErrandLook.TakeFresh(ref pending), third = AIErrandLook.TakeFresh(ref pending);
        pending = true;   // the next look
        bool again = AIErrandLook.TakeFresh(ref pending);
        Program.Check(!before && first && !second && !third && again
                      && tick.Contains("AIErrandLook.TakeFresh(ref _lookFresh) ? AIApproach.FirstImmediate(world, player, stands, out stand, out why)") && tick.Contains(": AIApproach.FirstCached(world, player, stands, out stand, out why)")
                      && failed.Contains("_lookN++; _lookFresh = true;"),
            $"ERRANDLOOK fresh: after a look the walk to the chest is planned again once without the decision's cached 'no way' (PlanC keeps it 10 s); later replans go by the cache — before {before}, after a look {first},{second},{third}, next look {again}");
    }

    // review-bu02fix-2 사소 D: the progress clock reads the running errand's looks — the wiring line in the craft-script facts
    static void ClockWiring()
    {
        string cs = NoComments(Src("AIBrain.CraftScript.cs"));
        string inv = NoComments(Src("AIInventory.cs"));
        Program.Check(cs.Contains("if (cur is InventorySkill isk) f.ErrandLooks = isk.ErrandLooks;") && inv.Contains("internal int ErrandLooks => _lookN;"),
            "ERRANDLOOK clock wiring: the ① rules' facts take ErrandLooks from the running InventorySkill (else the clock never sees a look)");
    }

    // review-bu02fix 사소 2: the step's progress clock — a store step whose errand went to look (farther from the chest, no nearer) is not
    // cut by the 30 s clock while the looks grow; with no new look it is (the clock as before)
    static void LookClock()
    {
        var P = CraftScriptParams.Default;
        int FirstStall(bool looking)
        {
            var st = new CraftScriptState(1);
            var rows = new List<CraftRow> { new CraftRow { Kind = "inventory", Key = "inventory:errand_store:-87,55", ExKey = "inventory:errand_store:-87,55", Role = CraftRole.Chest } };
            string running = "";
            for (int t = 0; t <= 90; t += 3)
            {
                // the errand walks away from the chest to look (distance grows); with looks it makes one every 9 s, up to 3
                var f = new CraftFacts { Step = GoalKind.Store, Now = t, RunningKey = running, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80, TargetDist = 20f + t * 0.2f, ErrandLooks = looking ? Math.Min(AIErrandLook.MaxLooks, t / 9) : 0 };
                var p = st.Decide(rows, f, P);
                if (st.StallSteps > 0) return t;
                if (p.Index >= 0) running = st.CommitRunKey;
            }
            return -1;
        }
        int none = FirstStall(false), looks = FirstStall(true);
        Program.Check(none > 0 && none <= 36 && (looks < 0 || looks >= none + 20),
            $"ERRANDLOOK clock: a new look toward the named chest is the store step's progress (the 30 s clock starts over at each look); no look: cut as before — first self-recovery with looks {looks} s, without {none} s");
    }

    // review-bu02fix 사소 2: an errand cut while it looked keeps its words for the named chest's blocked words
    static void Cut()
    {
        string inv = NoComments(Src("AIInventory.cs"));
        string cut = Body(inv, "private void ErrandCutWhileLooking()");
        string clean = Body(inv, "public override void Cleanup(World world)");
        string end = Body(inv, "private BodyInput ErrandEnd(World world, SkillStatus status, string reason, ErrandFailKind kind = ErrandFailKind.Other)");
        string words = AIErrandLook.WithWords(Bu02Why, 2, AIErrandLook.StopCut);
        Program.Check(cut.Contains("if (_errandEnded || _lookN <= 0 || _move == null || _lookWhy == \"\") return;") && cut.Contains("AIBase.ErrandEnded(_move.errandTile, AIErrandLook.WithWords(_lookWhy, _lookN, AIErrandLook.StopCut), _errandGoal, false, ErrandFailKind.None);")
                      && clean.Contains("if (Status != SkillStatus.Done) ErrandCutWhileLooking();") && end.Contains("_errandEnded = true;")
                      && words.Contains("(목표 쪽 보러 2번 감 · 보러 가는 중 끊김)") && CraftScriptState.NamedStoreNote("chest:-87,55", true, words, "").Contains("보러 가는 중 끊김"),
            $"ERRANDLOOK cut · CT-J2: an errand cut while it looked (not through ErrandEnd) keeps its words with the looks for the blocked words — not a failure (the step is not ended for it) — {words}");
    }

    const string Bu02Why = "기억한 상자 chest:-87,55로 가지 못함: 뚫을 수 있는 길 없음: 목표 쪽은 아직 못 본 땅(경계 84칸); 목표 쪽 메우지 않은 물·구덩이 20칸(기지 안 물); 판단 창(반경 40칸) 안에서 본 것이며 창 밖으로 돌아오는 길은 계산하지 않음 · 벽 0개 뚫음 · 가방 변화 없음";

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
        bool bu02 = AIErrandLook.Wants("errand_store", true, Bu02Why, 0, true);
        bool take = AIErrandLook.Wants("errand_take", true, Bu02Why, 0, true);
        bool notNamed = AIErrandLook.Wants("errand_store", false, Bu02Why, 0, true);
        bool noUnseen = AIErrandLook.Wants("errand_store", true, "기억한 상자 chest:1,1로 가지 못함: 뚫을 수 있는 길 없음: 목표 쪽 막힌 칸(물체·문·닫은 벽) 3칸", 0, true);
        Program.Check(bu02 && !take && !notNamed && !noUnseen,
            $"ERRANDLOOK rule: the bu02 failure (a store naming this chest, unseen ground on the target's side) looks first; a take, a store naming no chest or a failure with no unseen ground does not — {bu02} {take} {notNamed} {noUnseen}");
    }

    static void Pick()
    {
        var looked = new List<(int x, int y)>();
        var reach = new List<(int x, int y, int novelty)>
        {
            (0, 0, 9),     // where I stand: not picked
            (-2, 0, 5),    // beside me: not picked
            (-5, 0, 0),    // nothing new to see: not picked
            (-6, 5, 3), (-6, -5, 4),   // the same distance to the target: the more new ground first
            (10, 0, 9),    // far from the target
        };
        var a = AIErrandLook.Pick(reach, (0, 0), (-20, 0), looked);
        looked.Add((-6, -5));
        var b = AIErrandLook.Pick(reach, (0, 0), (-20, 0), looked);
        looked.Add((-6, 5));
        var c = AIErrandLook.Pick(reach, (0, 0), (-20, 0), looked);
        // bu02's case: at the known ground's edge, the only tiles with new ground are farther from the target than here (the trip needs
        // 4+ tiles closer) — the look still goes there
        var far = AIErrandLook.Pick(new List<(int x, int y, int novelty)> { (-66, 54, 0), (-60, 66, 6), (-62, 40, 2) }, (-66, 54), (-86, 54), new List<(int x, int y)>());
        var none = AIErrandLook.Pick(new List<(int x, int y, int novelty)> { (0, 0, 3), (1, 1, 2) }, (0, 0), (-20, 0), new List<(int x, int y)>());
        Program.Check(a == (-6, -5) && b == (-6, 5) && c == (10, 0) && far == (-62, 40) && none == null,
            $"ERRANDLOOK pick: a reachable tile with new ground, not beside me nor a tile looked from, nearest the target (then the most new ground), even when farther than here — {a} {b} {c} {far} {none}");
    }

    static void Cap()
    {
        int looks = 0; while (AIErrandLook.Wants("errand_store", true, Bu02Why, looks, true) && looks < 10) looks++;
        bool noNewStops = !AIErrandLook.Wants("errand_store", true, Bu02Why, 1, false) && AIErrandLook.Wants("errand_store", true, Bu02Why, 1, true);
        bool saw = AIErrandLook.SawNew(10, 11) && !AIErrandLook.SawNew(10, 10);
        Program.Check(looks == AIErrandLook.MaxLooks && AIErrandLook.MaxLooks == 3 && noNewStops && saw,
            $"ERRANDLOOK cap: at most {AIErrandLook.MaxLooks} looks per errand (got {looks}); a look that showed no new ground (seen cells not grown) ends it");
    }

    static void Words()
    {
        string two = AIErrandLook.WithWords(Bu02Why, 2, AIErrandLook.StopNoNew);
        string max = AIErrandLook.WithWords(Bu02Why, 3, AIErrandLook.StopMax);
        string none = AIErrandLook.WithWords(Bu02Why, 0, AIErrandLook.StopNone);
        string same = AIErrandLook.WithWords(Bu02Why, 0, "");
        string note = CraftScriptState.NamedStoreNote("chest:-87,55", true, two, "");
        Program.Check(two.StartsWith("기억한 상자 chest:-87,55로 가지 못함(목표 쪽 보러 2번 감 · 새로 본 땅 없음): 뚫을 수 있는 길 없음") && two.Contains("기지 안 물")
                      && max.Contains("(목표 쪽 보러 3번 감 · 최대 3번)") && none.StartsWith("기억한 상자 chest:-87,55로 가지 못함(목표 쪽 보러 갈 칸 없음): ")
                      && same == Bu02Why && two.Contains("로 가지 못함") && note.Contains("목표 쪽 보러 2번 감") && note.EndsWith("다른 상자로 넘기지 않음"),
            $"ERRANDLOOK words: the failure says how many looks and why they stopped, right after its head (whole in the blocked words) — {two} | {note}");
    }

    static void Wiring()
    {
        string inv = NoComments(Src("AIInventory.cs"));
        string tick = Body(inv, "private BodyInput ErrandTick(World world, Entity player, float now)");
        // each with its walk facts (WalkFailWords: the failed walk's carried up, the no-way plan's none)
        int calls = Regex.Matches(tick, @"return ErrandWalkFailed\(world, player, where, WalkFailWords\.(Of\("""", |Carry\([a-z]+\.Walk, [a-z]+\.Reason, )\$""기억한 상자 \{where\}로 ").Count;
        Program.Check(calls == 3 && !tick.Contains("ErrandEnd(world, SkillStatus.Failed, $\"기억한 상자 {where}로 가지 못함: {walk.Reason}\")") && !tick.Contains("ErrandEnd(world, SkillStatus.Failed, $\"기억한 상자 {where}로 가는 아는 길 없음"),
            $"ERRANDLOOK wiring: the three failures of the walk to the chest (no known way, a start that failed, a walk that failed) go through ErrandWalkFailed ({calls})");
        int lk = tick.IndexOf("else if (_lookWalk != null)", StringComparison.Ordinal), plan = tick.IndexOf("AIApproach.FirstCached", StringComparison.Ordinal);
        Program.Check(lk > 0 && plan > lk && tick.Contains("_lookWalk.Tick(world, player, now)") && tick.Contains("_lookWalk.Cleanup(world); _lookWalk = null;"),
            "ERRANDLOOK wiring: a running look walk is ticked before the walk to the chest is planned again");
        string f = Body(inv, "private BodyInput ErrandWalkFailed(World world, Entity player, string where, WalkFailWords walk, float now)");
        Program.Check(f.Contains("AIChestAreas.GoalChest(g.where, out int2 nt) && math.all(nt == _move.errandTile)") && f.Contains("if (AIErrandLook.Next(_move.mode, named, why, _lookN, sawNew, out string stop))")
                      && f.Contains("AIErrandLook.SawNew(_lookSeenBefore, AIMemory.SeenCount)") && f.Contains("new TunnelSkill(t, false, false,") && f.Contains("_looked.Add(pick.Value); _lookN++; _lookFresh = true; _lookSeenBefore = AIMemory.SeenCount; _lookWhy = why;")
                      && f.Contains("string why = walk.Reason;") && f.Contains("string With(string s) => s == null ? null : AIErrandLook.WithWords(s, _lookN, stop);")
                      && f.Contains("return ErrandEnd(world, SkillStatus.Failed, NoteWalk(new WalkFailWords { Reason = With(walk.Reason), Key = With(walk.Key), Head = With(walk.Head) }), ErrandFailKind.WalkBlocked);"),
            "ERRANDLOOK wiring: ErrandWalkFailed looks only for a store naming this very chest, counts the looks, measures new ground by the seen cells, and ends with the words");
        string t = Body(inv, "private (int x, int y)? ErrandLookTile(World world, Entity player)");
        Program.Check(t.Contains("AIMemory.Novelty(p)") && t.Contains("AIVision.CanSee(pos, n)") && t.Contains("tr.Walkable(n)") && t.Contains("blocked.Contains(n)") && t.Contains("AIErrandLook.Pick(reach,"),
            "ERRANDLOOK wiring: the look tile comes from the in-view walk flood with the explore walk's new-ground measure (AIMemory.Novelty)");
        Program.Check(inv.Contains("if (_lookWalk != null) { _lookWalk.Cleanup(world); _lookWalk = null; }"),
            "ERRANDLOOK wiring: an interrupted errand cleans its look walk up");
    }
}
