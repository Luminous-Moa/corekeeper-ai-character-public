// 모드성능2 R2 (impl-7-r2.md): the big synchronous blocks of a decision preparation get split points (yield return R2Split).
// The same results: the new sources with every R2 line taken out (and the one moved line put back where it was) are byte for byte
// the 9dacf6f6 sources — so the build does the same work in the same order, only with more places where the frame budget may end
// a slice. Where two parts read the same changing state together, no split point stands between them (compose and filter: the open
// menus; the expedition's static ExtraGoalItems / KeepGoalDirect inside ComposeCandidateMenus, which is no iterator). The scheduler's
// part (a combat preparation runs through the split points, a field one stops there) is path-preparation-tests R2a-d.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public static class R2SplitTests
{
    const string Mark = "모드성능2 R2";
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n").TrimStart('﻿');
    static string Sha(string s) { using (var h = SHA256.Create()) { var b = h.ComputeHash(Encoding.UTF8.GetBytes(s)); var sb = new StringBuilder(); foreach (var x in b) sb.Append(x.ToString("x2")); return sb.ToString(); } }

    // the sources at 9dacf6f6 (git show 9dacf6f6:Assets/AIPlayerSpike/Scripts/<file>, CR removed), SHA-256
    static readonly (string file, string sha, int splits)[] Old =
    {
        // crossfill (합침용 옮김 2026-11-25): Preparation · Candidates — the 9dacf6f6 sources with the crossfill lines (crossfill-20261124 at 0e4ee3a1, on
        // 9dacf6f6): the R2 lines taken out give that source byte for byte (was c63b2134… / 67038462…, 9dacf6f6 alone)
        ("AIBrain.Preparation.cs", "eb237815841b84a9e6dba4546d63f847183dfd9259113b1c56af9d3dbb9f6ab5", 1),   // (crossfill2 검수5 I1: AheadRetreat — was ebdf940d…)
        ("AIBrain.Loop.cs", "61d6a59fd29340436c6de517eb1462bd911c1a3f8da8b75c01a183a0d5a69b90", 14),   // (분해대 되찾기 자동 2026-11-25: the SalvTakeOwns line after AIBaseWidenRun.Owns — was 60d08da7…)
        ("AIBrain.Candidates.cs", "d5a1ce2d61fdbdb3793b64189f83f4ab12c5a280713f534fbe8ad3d7c81fc00d", 0),   // (첫채집 2026-11-27: BodyCan — a pick-hand break takes the root hand — was 9561ceb4…; crossfill2 F3: curCombat keeps the running retreat that fills — was 2fd32612…)
        // crossfill2 (2026-11-25): Combat — the 9dacf6f6 source with the crossfill2 fill-retreat block (10 lines after the retreat blocks line); was 8311a670…
        ("AIBrain.Candidates.Combat.cs", "b5bb0b206416faeed8b22c00a8109945af6ffd393934dfc417d4b46f9c80731b", 1),   // (기지안-판정-기지범위 S2 2026-11-28: confirmed first retreat leg, retreat point from AIBaseInside, the empty base-first block gone (2ee7b6c8), the retreat comment's ring words (05139a12) — was 29ebb047…; crossfill2 검수5 I1·M1·M2·M3: the old edge leg (RetreatWalk / RetreatLeg), homeWay, the walk plan in the blocks line — was cd3e5b96…; crossfill2 검수: the block's words; crossfill2 F1·F2: TunnelPlan.WalkOpen / FillRetreat, the pocket's blocks words; F3: no second copy while it runs, its end words — was d0b3feba…)
        ("AIBrain.Candidates.Explore.cs", "9995689c4bc4fc074df15f484ece8aad3ca0f68662cb099c983151d7908ded98", 1),
        ("Core/AIWFields.cs", "5a123fecfc3f3d507adb35817a3a7a052c939b81e3bd1b43c11d70b3b780750f", 0),   // (기지안-판정-기지범위 S2 2026-11-28: AIBaseInside state fields — was 4f47ea80…; 첫채집 실기 고침 2026-11-27: _findHoldSince — was ee10623a…; 첫채집 재검수: AIRareKinds._also — was 6f146398…; 첫채집 검수: _findKeys — was 227bebc8…; 첫채집: the planner's rare_find fields and AIRareKinds — was cd1c4651…)
    };
    const string TravelLine = "        using (AIFrameProf.S(\"cand.compose.travel\")) AITravel.Compose(server, player, o, candidates);";
    const string ComposeHead = "    private static List<AICandidate> ComposeCandidateMenus(World server, Entity player, AIObservation o, CandBuild b, List<AICandidate> candidates)";

    // the source without its R2 lines; in AIBrain.Loop.cs the travel compose line goes back to the head of ComposeCandidateMenus
    static string WithoutR2(string file, string text, out int marked, out bool movedBack)
    {
        var lines = new List<string>(text.Split('\n'));
        marked = 0; movedBack = file != "AIBrain.Loop.cs";
        string moved = null;
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (!lines[i].Contains(Mark)) continue;
            marked++;
            int c = lines[i].IndexOf("   // " + Mark, StringComparison.Ordinal);
            if (c > 0 && lines[i].Substring(0, c) == TravelLine) moved = lines[i].Substring(0, c);
            lines.RemoveAt(i);
        }
        if (file == "AIBrain.Loop.cs" && moved != null)
        {
            int h = lines.IndexOf(ComposeHead);
            if (h >= 0 && h + 1 < lines.Count && lines[h + 1] == "    {") { lines.Insert(h + 2, moved); movedBack = true; }
        }
        return string.Join("\n", lines);
    }

    static int Count(string s, string what) { int n = 0, at = 0; while ((at = s.IndexOf(what, at, StringComparison.Ordinal)) >= 0) { n++; at += what.Length; } return n; }
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); int j = i < 0 ? -1 : s.IndexOf(b, i, StringComparison.Ordinal); return i < 0 || j < 0 ? null : s.Substring(i, j - i); }

    public static void Run()
    {
        // R2S1: the old sources come back
        foreach (var (file, sha, splits) in Old)
        {
            string now = Src(file);
            string back = WithoutR2(file, now, out int marked, out bool movedBack);
            int split = Count(now, "yield return R2Split;");
            Program.Check(marked > 0 && movedBack && Sha(back) == sha && split == splits,
                $"R2S1 {file}: without its {marked} R2 lines{(file == "AIBrain.Loop.cs" ? " (the travel compose line put back at the head of ComposeCandidateMenus)" : "")} the source is 9dacf6f6's ({Sha(back).Substring(0, 12)} / {sha.Substring(0, 12)}); split points {split} (want {splits})");
        }
        string lp = Src("AIBrain.Loop.cs"), prep = Src("AIBrain.Preparation.cs"), cd = Src("AIBrain.Candidates.cs");
        // R2S2: every split point is a statement of its own line (never inside a one-line using / if), and none is in the scope of a section
        bool own = true;
        foreach (var f in new[] { "AIBrain.Preparation.cs", "AIBrain.Loop.cs", "AIBrain.Candidates.Combat.cs", "AIBrain.Candidates.Explore.cs" })
            foreach (var l in Src(f).Split('\n'))
                if (l.Contains("yield return R2Split;") && !l.TrimStart().StartsWith("yield return R2Split;", StringComparison.Ordinal)) own = false;
        Program.Check(own, "R2S2: each split point is a statement on its own line (not inside a using / if / try of one line)");
        // R2S3: the parts that read the same changing state stay in one piece
        string composeToFilter = Between(lp, "using (AIFrameProf.S(\"cand.compose\")) candidates = ComposeCandidateMenus(", "candidates = FilterCandidateChoices(");
        string composeBody = Between(lp, ComposeHead, "    private static List<AICandidate> FilterCandidateChoices(");
        string prepA = Between(cd, "        public void Prep()", "        public void PrepGoal()");
        string sig = Between(lp, "    private static long R2Sig(Preparation job)", "    private static CandBuild PrepareCandidateBuild(");   // 검수 M1: what a step's pieces must read alike
        Program.Check(composeToFilter != null && !composeToFilter.Contains("R2Split") && composeBody != null && !composeBody.Contains("yield")
            && composeBody.Contains("AIExpedition.ExtraGoalItems.Clear();") && composeBody.Contains("finally { AIExpedition.KeepGoalDirect = false; }")
            && prepA != null && prepA.Contains("AIObjects.BlockedInView(server, player, out string objNote)") && prepA.Contains("reach = ReachableInView(tr, o, me, objBlocked);")
            && sig != null && sig.Contains("S._cmOn") && sig.Contains("S._inCombat") && sig.Contains("AIInventoryMenu.Active") && sig.Contains("AILife.Cursor.Open") && sig.Contains("AIExpedition.Active") && sig.Contains("_stepAreas[i].InCharge()")
            && prep.Contains("if (job.R2Sig != long.MinValue && R2Sig(job) != job.R2Sig) { CancelPreparation(") && prep.Contains("job.R2Sig = S.Preparation == job && !job.Finished && job.Steps != null && job.Steps.Current == R2Split ? R2Sig(job) : long.MinValue;"),
            "R2S3: one piece each — the rest of compose with the filter (both read the open menus), ComposeCandidateMenus (the static ExtraGoalItems / KeepGoalDirect), the objects blocked in view with the in-view reach (Prep ①); 검수 M1: across every split point the combat mode, the fight, the open lists and each script in charge (R2Sig) must not change — a preparation standing at one is dropped when they did (path-preparation-tests R2e)");
        // R2S4: the four parts of Prep in their old order, all before the enemies; the travel compose before the rest of compose
        int pb = lp.IndexOf("var b = PrepareCandidateBuild(server, player, o, prefetch, breachCall);", StringComparison.Ordinal),
            pg = lp.IndexOf("b.PrepGoal();", StringComparison.Ordinal), pe = lp.IndexOf("b.PrepEdge();", StringComparison.Ordinal), ph = lp.IndexOf("b.PrepHold();", StringComparison.Ordinal),
            cc = lp.IndexOf("foreach (var step in CollectCandidateSteps(b, result => candidates = result)) yield return step;", StringComparison.Ordinal),
            tv = lp.IndexOf(TravelLine, StringComparison.Ordinal), cm = lp.IndexOf("candidates = ComposeCandidateMenus(server, player, o, b, candidates);", StringComparison.Ordinal),
            rb = lp.IndexOf("if (b.Rebuilt) { complete(candidates); yield break; }", StringComparison.Ordinal),
            vw = lp.IndexOf("using (AIFrameProf.S(\"cand.compose.view\")) AITravel.ObserveView(server, player);", StringComparison.Ordinal);
        string tv0 = Src("AITravel.cs");
        string compose = Between(tv0, "    public static List<AICandidate> Compose(World server, Entity player, AIObservation observation, List<AICandidate> candidates)", "candidates.RemoveAll(c => c.kind == \"explore\");");
        string view = Between(tv0, "    internal static void ObserveView(World server, Entity player, bool force = false)", "var pos = AIBody.Pos(server, player);");
        Program.Check(pb > 0 && pb < pg && pg < pe && pe < ph && ph < cc && rb < vw && vw < tv && tv < cm && Count(lp, "AITravel.Compose(") == 1
            && compose != null && compose.Contains("ObserveView(server, player);") && view != null && view.Contains("if (!force && now < s.NextObserve) return;") && view.Contains("s.NextObserve = now + 0.5f;")
            && cd.IndexOf("public void Prep()", StringComparison.Ordinal) < cd.IndexOf("public void PrepGoal()", StringComparison.Ordinal)
            && cd.IndexOf("public void PrepGoal()", StringComparison.Ordinal) < cd.IndexOf("public void PrepEdge()", StringComparison.Ordinal)
            && cd.IndexOf("public void PrepEdge()", StringComparison.Ordinal) < cd.IndexOf("public void PrepHold()", StringComparison.Ordinal),
            "R2S4: Prep ① (in PrepareCandidateBuild) then ② ③ ④ right after it, before the candidate steps; the view scan ahead (Compose's own ObserveView returns at once within 0.5 s), then the travel compose once, after the rebuilt check and before the rest of compose");
        // R2S5: the scheduler runs through split points only for a combat preparation (전투 준비 먼저: its frames as before)
        Program.Check(prep.Contains("while (more && R2Through(job) && job.Steps.Current == R2Split)") && prep.Contains("private static bool R2Through(Preparation job) => job.Combat || S._cmOn;") && prep.Contains("internal const int R2Split = 2;")
            && Count(Src("AIBrain.Preparation.cs") + lp + cd + Src("AIBrain.Candidates.Combat.cs") + Src("AIBrain.Candidates.Explore.cs"), "yield return 2;") == 0,
            "R2S5: the split point's value is its own (2; no other step yields it) and only a combat preparation or one with the combat mode on runs on through it (검수 M2)");
    }
}
