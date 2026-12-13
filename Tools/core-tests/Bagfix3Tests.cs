// BF3 — 가방상자 실기 2판 (2026-11-10, work/2026-11/2026-11-10-가방상자-실기2/analysis.md): the Unity-free rules and wiring of
// the fixes of [5] (remembered station walk on every life step), [1] (place goal tile last), [2] (area walk-in stand tiles),
// [4·6] (bag menu entry) and the upper reporting test switch. The preparation / craft side of [5] runs in
// Tools/life-craft-tests (Bagfix3CraftChecks) on the production AIBrain.Prep and AICraft.
using System;
using System.Collections.Generic;
using System.IO;

public static class Bagfix3Tests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    public static void Run()
    {
        Craft5();
        Place1();
        Area2();
        Program.Check(!AITestRules.UpperOff(false, true, true) && !AITestRules.UpperOff(true, false, false)
            && AITestRules.UpperOff(true, true, false) && AITestRules.UpperOff(true, false, true),
            "BF3 U3. only test mode permits the command or file to disable upper reporting");
    }

    // [2]: a tile goal at (0,0), radius 3, the AI at (4,0). Chests close a pocket (2,-1)(2,0)(2,1) next to the AI: free tiles
    // with free sides, the nearest of the area, and not reached on foot (live t2316.2: the three nearest stands had no route,
    // and the planner's far-wall reason became the goal observation)
    static void Area2()
    {
        var occ = new HashSet<(int, int)>();
        for (int y = -2; y <= 2; y++) { occ.Add((1, y)); occ.Add((3, y)); }
        occ.Add((2, -2)); occ.Add((2, 2));
        bool free(int x, int y) => !occ.Contains((x, y));
        // the rule before: free, one free side, nearest three
        var old = new List<(int x, int y)>();
        for (int dx = -3; dx <= 3; dx++) for (int dy = -3; dy <= 3; dy++)
        {
            if (Math.Sqrt(dx * dx + dy * dy) > 3 || !free(dx, dy)) continue;
            if (free(dx + 1, dy) || free(dx - 1, dy) || free(dx, dy + 1) || free(dx, dy - 1)) old.Add((dx, dy));
        }
        old.Sort((a, b) => ((a.x - 4) * (a.x - 4) + a.y * a.y).CompareTo((b.x - 4) * (b.x - 4) + b.y * b.y));
        bool pocket((int x, int y) p) => p.x == 2 && p.y >= -1 && p.y <= 1;
        Program.Check(old.GetRange(0, 3).TrueForAll(pocket), "BF3 2-old. the old stands (nearest three free tiles with a free side) are the closed pocket — the live defect");
        var stands = AIPlaces.AreaGoStands((4, 0), 4f, 0f, (0, 0), 3f, free, free, out int freeTiles, out int unreached, out bool fb, out _);
        Program.Check(!fb && stands.Count > 3 && !stands.Exists(p => pocket(p)) && unreached == 3 && freeTiles == stands.Count + 3,
            $"BF3 2a. the stands are the area's free tiles reached on foot, nearest first ({stands.Count}, first ({stands[0].x},{stands[0].y}); unreached {unreached})");
        // 검수 1 지적 1: an object ring and a wall ring round the area, the AI 6 tiles away. Walls are not walkable (passable false),
        // objects are (tile-level walkable, an object on it)
        var ring = new HashSet<(int, int)>();
        for (int dx = -5; dx <= 5; dx++) for (int dy = -5; dy <= 5; dy++) { double d = Math.Sqrt(dx * dx + dy * dy); if (d > 3.2 && d <= 4.3) ring.Add((dx, dy)); }
        bool notRing(int x, int y) => !ring.Contains((x, y));
        var objs = AIPlaces.AreaGoStands((6, 0), 6f, 0f, (0, 0), 3f, notRing, (x, y) => true, out int freeR, out int unreachedR, out bool fbR, out bool objectsOnlyR);
        string why = AIPlaces.UnreachedStandText("칸 (0,0)", 3f, unreachedR, ring.Count, "InventoryChest " + ring.Count);
        Program.Check(fbR && objectsOnlyR && objs.Count > 0 && unreachedR == freeR && freeR > 0 && why.Contains($"빈 칸 {freeR}곳이 물건으로 둘러싸여 닿지 않음") && why.Contains("반경 3") && !why.Contains("벽"),
            $"BF3 2b. an object ring: nothing reached, the old stands are tried ({objs.Count}, {AIPlaces.OldWalkTries} tries) and, with no way either, the reason is the objects' fact: " + why);
        var walls = AIPlaces.AreaGoStands((6, 0), 6f, 0f, (0, 0), 3f, notRing, notRing, out _, out _, out bool fbW, out bool objectsOnlyW);
        Program.Check(fbW && !objectsOnlyW && walls.Count > 0,
            $"BF3 2e. a wall ring (not walkable): the walk-in still tries the old stands ({walls.Count}) — the planner may dig — and the reason is never '물건으로 둘러싸여' (objectsOnly {objectsOnlyW})");
        var far = AIPlaces.AreaGoStands((100, 100), 100f, 100f, (0, 0), 3f, notRing, (x, y) => true, out _, out _, out bool fbF, out bool objectsOnlyF);
        Program.Check(fbF && !objectsOnlyF && far.Count > 0,
            $"BF3 2d. an object ring seen from far away (the search stops at 4096 tiles before the area): the old stands, and no objects-only conclusion ({far.Count} stands)");
        Program.Check(AIPlaces.NoAreaWalkText("칸 (0,0)", 3f, 18, 6).Contains("18곳 중 가까운 6곳에 아는 길이 없음") && AIPlaces.AreaWalkTries == 6,
            "BF3 2f (검수 1 지적 3). the reached stands are tried up to 6, and the reason says how many were tried");
        string places = Src("AIPlaces.cs");
        Program.Check(places.Contains("var reached = AIPlaces.AreaGoStands(")
            && places.Contains("string standWhy = freeTiles > 0 && objectsOnly ? AIPlaces.UnreachedStandText(t.Label, t.AreaR, unreached, filled, kindsText) : AIPlaces.NoStandText(")
            && places.Contains("S.LastWhy = new PlaceNoChoiceFact(AIBrain.Goal.kind == GoalKind.Goto, PlaceNoChoiceKind.NoStand, standWhy);")
            && places.Contains("int tries = fallback ? AIPlaces.OldWalkTries : AIPlaces.AreaWalkTries;")
            && places.Contains(": objectsOnly ? AIPlaces.UnreachedStandText(t.Label, t.AreaR, unreached, filled, kindsText) : null;")
            && places.Contains("into.Stands.AddRange(stands);") && places.Contains("Go(server, player, curKey, into, purpose, res, tries, areaFact)"),
            "BF3 2c. wiring: AreaGo walks to the reached stands (6 tries), else the old stands (3 tries); the objects' fact only when objects alone part the area");
    }

    // [1]: a place goal at tile:0,0 (radius 3), the AI next to it on open ground: every spot is 'ok' and the target tile's
    // spot scores lowest. The goal options kept one spot per kind (Pick) and only then held the centre back, so the one 'ok'
    // option was the target tile itself (live t2236.3: "InventoryChest 1 of 86 ((-38,13) ok)", the target tile 8th of 15)
    static PlaceGridInput OpenGrid()
    {
        int n = 11;
        var g = new PlaceGridInput { n = n, loX = -5, loY = -5, pass = new bool[n * n], water = new bool[n * n], searchR = 5, meX = 1, meY = 0, meFx = 1f, meFy = 0f, baseItem = true, baseX = 0, baseY = 0, baseRadius = 3f, areaWord = "칸 (0,0)" };
        for (int i = 0; i < n * n; i++) g.pass[i] = true;
        return g;
    }
    static void Place1()
    {
        var all = AIPlaceGrid.All(OpenGrid(), out _, out _);
        bool centre(PlaceOption o) => AIPlaces.Covers(o.ax, o.ay, o.sx, o.sy, 0, 0);
        var inArea = all.FindAll(o => !o.outsideBase);
        float best = float.MaxValue; foreach (var o in inArea) best = Math.Min(best, o.score);
        var c0 = inArea.Find(centre);
        Program.Check(inArea.Count > 1 && inArea.TrueForAll(o => o.Clean) && c0 != null && c0.score <= best,
            $"BF3 1-setup. every spot in the area is 'ok' and the target tile scores lowest ({inArea.Count} spots, centre {c0?.score}, best {best})");
        // the order before (AIPlaces.cs: Pick, then the hold only when more than one option): the target tile was the one 'ok' option
        var picked = AIPlaceGrid.GoalOptions(all, true, out _);
        bool oldHeld = picked.Count > 1 && AIPlaces.HoldCentre(5, picked.Exists(centre), picked.FindAll(o => !centre(o)).Count);
        Program.Check(picked.Exists(o => o.Clean && centre(o)) && !oldHeld, $"BF3 1-old. the old order keeps the target tile as the 'ok' option ({picked.Count} option(s)) — the live defect");
        var held = AIPlaceGrid.GoalOptions(all, true, out _, new PlaceHold { x = 0, y = 0, left = 5 });
        Program.Check(held.Count > 0 && !held.Exists(centre),
            $"BF3 1a. with goals left the target tile is left out before one spot per kind is kept: {string.Join(" ", held.ConvertAll(o => $"({o.ax},{o.ay}) {o.EffectKey}"))}");
        var last = AIPlaceGrid.GoalOptions(all, true, out _, new PlaceHold { x = 0, y = 0, left = 1 });
        Program.Check(last.Exists(centre), "BF3 1b. the last one may go on the target tile");
        var onlyCentre = all.FindAll(centre);
        Program.Check(AIPlaceGrid.GoalOptions(onlyCentre, true, out _, new PlaceHold { x = 0, y = 0, left = 5 }).Exists(centre), "BF3 1c. no other spot: the target tile stays an option");
        Program.Check(AIPlaceGrid.GoalOptions(all, true, out _).Exists(centre), "BF3 1d. without a hold (no tile goal) the options are as before");
        string places = Src("AIPlaces.cs");
        Program.Check(places.Contains("hold: t.Ref.Kind == \"tile\" ? new PlaceHold { x = t.Center.x, y = t.Center.y, left = math.max(1, g.count) - done } : null, plan: false)")
            && !places.Contains("if (t.Ref.Kind == \"tile\" && opts.Count > 1)"),
            "BF3 1e. wiring: the place goal passes the hold into the options (not after they are picked)");
    }

    // [5] d: the remembered station's walk comes after the material takes the goal features add
    static void Craft5()
    {
        string cand = Src("AIBrain.Candidates.cs");
        Program.Check(cand.Contains("AIGoalFeatures.AddCandidates(server, player, o, curKey, lCraft);\n            WalksAfterTakes(lCraft);")
            || cand.Contains("AIGoalFeatures.AddCandidates(server, player, o, curKey, lCraft);\r\n            WalksAfterTakes(lCraft);"),
            "BF3 5d. wiring: the remembered station's walk goes after the material takes the goal features add");
    }
}
