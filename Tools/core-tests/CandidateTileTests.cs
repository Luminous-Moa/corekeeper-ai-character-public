// A candidate's place: only a candidate given a tile has one. CT2 the offered tiles the failure memory reads (AICandidateAssembler.
// OfferTiles: a key's tile written only by a candidate with a tile); CT3 the step rules' rows read an enemy's distance only from a row
// with a place (AIApproachRules.RowEnemies, one call in each of the move, craft and gather builds; the move rules' kinds as before).
// CT5 the avoid rule judges a candidate's place only when it was given one (AIBrain.AvoidZones hands the candidate's own hasTile).
// DEAD: pieces nothing read are gone (the walk's search retry time, the goal check's explore no-path count and failure memory seconds,
// the stuck tiles no walk marks and the plan cache drop only they called, the explore no-path count, a left-out test always false).
using System;
using System.Collections.Generic;
using System.IO;

public static class CandidateTileTests
{
    static string Src(string f) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static int Count(string s, string what) { int n = 0, at = 0; while ((at = s.IndexOf(what, at, StringComparison.Ordinal)) >= 0) { n++; at += what.Length; } return n; }
    static string LineWith(string s, string what) { foreach (var l in s.Split('\n')) if (l.Contains(what)) return l; return ""; }

    public static void Run()
    {
        OfferTiles();
        RowsWiring();
        DeadPieces();
        AvoidWiring();
    }

    // CT2
    static void OfferTiles()
    {
        var offer = new Dictionary<string, (int x, int y)>();
        AICandidateAssembler.OfferTiles(new List<AsmCand> { new AsmCand { kind = "dig", key = "dig:5,6", hasTile = true, tx = 5, ty = 6 } }, offer);
        bool dig = offer.TryGetValue("dig:5,6", out var d1) && d1 == (5, 6);
        // the next build: the running dig comes back as continue (no tile of its own), an eat has none either
        AICandidateAssembler.OfferTiles(new List<AsmCand> { new AsmCand { kind = "continue", key = "dig:5,6" }, new AsmCand { kind = "eat", key = "eat:Mushroom" } }, offer);
        bool kept = offer.TryGetValue("dig:5,6", out var d2) && d2 == (5, 6), noEat = !offer.ContainsKey("eat:Mushroom");
        // a real tile at the origin is a tile
        AICandidateAssembler.OfferTiles(new List<AsmCand> { new AsmCand { kind = "mine", key = "mine:0,0", hasTile = true } }, offer);
        bool origin = offer.TryGetValue("mine:0,0", out var d3) && d3 == (0, 0);
        Program.Check(dig && kept && noEat && origin,
            $"CT2 the offered tiles: a candidate with a tile writes its key's tile ({dig}); a continue with no tile leaves the dig's (5,6) ({kept}); an eat with none writes no key ({noEat}); a given (0,0) is written ({origin})");
    }

    // CT3
    static void RowsWiring()
    {
        string move = Src("AIBrain.MoveScript.cs"), craft = Src("AIBrain.CraftScript.cs"), gather = Src("AIBrain.GatherScript.cs"), rules = Src("AIApproachRules.cs");
        const string OldLoop = "foreach (var e in o.enemies)";
        bool noOld = !move.Contains("math.distance(e.pos.xz, (float2)c.tile)") && !craft.Contains("math.distance(e.pos.xz, (float2)c.tile)") && !gather.Contains("math.distance(e.pos.xz, (float2)t.tile)")
            && Count(move, OldLoop) == 0 && Count(craft, OldLoop) == 0 && Count(gather, OldLoop) == 0;
        bool one = Count(move, "AIApproachRules.RowEnemies(c.hasTile, c.tile, o, P.DangerTiles, out r.EnemyDist, out r.OneHitEnemy);") == 1
            && Count(craft, "AIApproachRules.RowEnemies(c.hasTile, c.tile, o, P.DangerTiles, out r.EnemyDist, out r.OneHitEnemy);") == 1
            && Count(gather, "AIApproachRules.RowEnemies(t.hasTile, t.tile, o, P.DangerTiles, out r.EnemyDist, out r.OneHitEnemy);") == 1;
        // the kinds that read no enemy as before: the move rules leave out stop_action too, the craft and gather rules do not
        const string Kinds = "if (c.kind != \"eat\" && c.kind != \"continue\" && c.kind != \"wait\" && c.kind != \"retreat\" && c.kind != \"away\"";
        bool kinds = move.Contains(Kinds + " && c.kind != \"stop_action\")\n                AIApproachRules.RowEnemies(")
            && craft.Contains(Kinds + ")\n                AIApproachRules.RowEnemies(") && gather.Contains(Kinds + ")\n                AIApproachRules.RowEnemies(");
        int at = rules.IndexOf("public static void RowEnemies(bool hasTile, int2 tile, AIObservation o, float dangerTiles, out float dist, out bool oneHit)", StringComparison.Ordinal);
        int loop = at < 0 ? -1 : rules.IndexOf("foreach (var e in o.enemies)", at, StringComparison.Ordinal);
        int guard = at < 0 ? -1 : rules.IndexOf("if (!hasTile) return;", at, StringComparison.Ordinal);
        bool noPlace = at >= 0 && guard > at && guard < loop;
        // the build hands the assembler each candidate's own hasTile, and the offered tiles are written by OfferTiles only
        string cand = Src("AIBrain.Candidates.cs");
        bool asm = cand.Contains("hasTile = c.hasTile, tx = c.tile.x, ty = c.tile.y") && Count(cand, "AICandidateAssembler.OfferTiles(alist, S._offerTiles);") == 1 && !cand.Contains("S._offerTiles[");
        Program.Check(noOld && one && kinds && noPlace && asm,
            $"CT3 the rows' enemy facts from the row's place only: no enemy loop of its own in the three builds ({noOld}); one RowEnemies each ({one}); the kinds as before, stop_action left out by the move rules only ({kinds}); no place — none ({noPlace}); the assembler's hasTile and OfferTiles ({asm}) — {LineWith(move, "RowEnemies(").Trim()}");
    }

    // DEAD
    static void DeadPieces()
    {
        string nav = Src("AIWalkStep.cs"), goals = Src("AIGoals.cs"), loop = Src("AIBrain.Loop.cs");
        bool gone = !nav.Contains("_searchRetryAt") && !goals.Contains("ExploreNoPath") && !goals.Contains("public float FailMemorySeconds;")
            && !loop.Contains("ExploreNoPath = ") && !loop.Contains("FailMemorySeconds = FailMemorySeconds");
        Program.Check(gone, "DEAD the pieces nothing read are gone: AIWalkStep._searchRetryAt, GoalBuildFacts.ExploreNoPath and FailMemorySeconds");
        string obj = Src("AIObjects.cs"), fields = Src(Path.Combine("Core", "AIWFields.cs")), cand = Src("AIBrain.Candidates.cs"), explore = Src("AIBrain.Candidates.Explore.cs");
        var left = new List<string>();
        foreach (var w in new[] { "NoteStuck", "StuckAt", "StuckSeconds", "_stuck", "StuckOnly(" }) if (obj.Contains(w)) left.Add("AIObjects " + w);
        if (loop.Contains("ForgetPlans()")) left.Add("AIBrain.ForgetPlans");
        if (fields.Contains("AIObjects._stuck")) left.Add("AIWFields AIObjects._stuck");
        foreach (var f in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories))
        {
            string s = File.ReadAllText(f);
            if (s.Contains("_exploreNoPath")) left.Add(Path.GetFileName(f) + " _exploreNoPath");
            if (s.Contains("AIObjects.StuckOnly(")) left.Add(Path.GetFileName(f) + " AIObjects.StuckOnly");
        }
        if (cand.Contains("LeftOut(") || explore.Contains("LeftOut(")) left.Add("AIBrain LeftOut");
        Program.Check(left.Count == 0, "DEAD the stuck tiles no walk marks (and the plan cache drop only they called), the explore no-path count, the left-out test always false are gone: " + string.Join(", ", left));
    }

    // CT5
    static void AvoidWiring()
    {
        string loop = Src("AIBrain.Loop.cs");
        bool own = loop.Contains("rows.Add(new AvoidRow { kind = c.kind ?? \"\", label = c.targetLabel ?? \"\", hasTile = c.hasTile, x = c.tile.x, y = c.tile.y, progress = c.progress, headedGrave = headedGrave });")
            && !loop.Contains("new AvoidRow { kind = c.kind ?? \"\", label = c.targetLabel ?? \"\", hasTile = true");
        // a row with no place is not judged by the rule, whatever its kind
        var z = new List<AvoidZone> { new AvoidZone { At = "tile:0,0", X = 0, Y = 0, R = 3, Why = "x" } };
        var rows = new List<AvoidRow> { new AvoidRow { kind = "mine", hasTile = false }, new AvoidRow { kind = "explore", hasTile = true, x = 20, y = 20 } };
        AIAvoidRules.Apply(rows, z, 20f, 20f, false);
        Program.Check(own && !rows[0].removed && rows[0].note == "",
            $"CT5 the avoid rule reads a candidate's place only when it has one: the row takes the candidate's own hasTile ({own}); a row with no place at (0,0) is not judged ({!rows[0].removed && rows[0].note == ""})");

        // E9-1: AvoidZones grants headedGrave when GoalKind.Follow has a live visible follow target.
        bool followMateWired = loop.Contains("bool followMateInView = Goal.kind == GoalKind.Follow && _buildingJob != null")
            && loop.Contains("_buildingJob.FollowHost.Known")
            && loop.Contains("_buildingJob.FollowHost.Visible")
            && loop.Contains("_buildingJob.FollowHost.Alive")
            && loop.Contains("AIPlanner.IsMyEscortGrave(c.tile.x, c.tile.y) || followMateInView");
        Program.Check(followMateWired,
            $"CT5-E9 followMateInView headedGrave wiring (Known && Visible && Alive): wired={followMateWired}");
    }
}
