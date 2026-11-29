// BF2R1 — 가방상자 실기결함 검수 1 (2026-11-10, work/2026-11/2026-11-10-가방상자-실기결함/review-1.md): the Unity-free rules and
// wiring of the fixes of M1 (kind-only maintenance where), F1 (place spots outside the area), F2 (farm hits with a beam
// weapon), s1–s10. The goal-progress path of M1 runs in Tools/life-inventory-tests (Review1MaintenanceCases), the hand
// choices in the same adapter on the production AIBody hand slice (Review1HandCases).
using System;
using System.Collections.Generic;
using System.IO;

public static class Review1Tests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    public static void Run()
    {
        // M1: the where rule and the goal where kept at SetGoal
        var one = new List<string> { "station:UpgradeForge@-46,16", "station:SalvageAndRepairStation@1,1" };
        var two = new List<string> { "station:UpgradeForge@-46,16", "station:UpgradeForge@3,3" };
        Program.Check(AIMaintenanceRules.GoalWhere("station:UpgradeForge", "UpgradeForge", one) == "station:UpgradeForge@-46,16"
            && AIMaintenanceRules.GoalWhere("station:UpgradeForge", "UpgradeForge", two) == "station:UpgradeForge"
            && AIMaintenanceRules.GoalWhere("station:UpgradeForge", "UpgradeForge", new List<string>()) == "station:UpgradeForge"
            && AIMaintenanceRules.GoalWhere("", "UpgradeForge", one) == "" && AIMaintenanceRules.GoalWhere("station:UpgradeForge@3,3", "UpgradeForge", one) == "station:UpgradeForge@3,3",
            "BF2R1 M1a. a kind-only goal where takes the one known station's tile; several / none keep the kind; full and left-out stay");
        Program.Check(AIMaintenanceRules.WhereMatches("station:UpgradeForge", "station:UpgradeForge@3,3") && !AIMaintenanceRules.WhereMatches("station:UpgradeForge@-46,16", "station:UpgradeForge@3,3")
            && !AIMaintenanceRules.WhereMatches("station:UpgradeForge", "station:SalvageAndRepairStation@1,1") && AIMaintenanceRules.WhereMatches(null, "station:UpgradeForge@3,3"),
            "BF2R1 M1b. a kind-only where matches every station of that kind, a full one only itself");
        string life = Src("AILife.cs"), maint = Src("AIMaintenance.cs"), goals = Src("AIGoals.cs");
        Program.Check(life.Contains("if (q.Branch == \"maintenance\") return AIMaintenanceRules.WhereMatches(Clean(g.where), Clean(q.Where));")
            && maint.Contains("!AIMaintenanceRules.WhereMatches(selection.Where, p.Request.Where)") && maint.Contains("AIMaintenanceRules.WhereMatches(where, state.Pending.Request.Where)")
            && goals.Contains("g.where = AIMaintenance.GoalWhere(server, player, g.mode, g.where);"),
            "BF2R1 M1c. wiring: the life match, the recovery and the recover goal check use the one where rule; SetGoal keeps the resolved where");
        F1();
        // F2 / s3: the object hand is one rule (AIBody.ObjectHitSlot, run on the production slice in life-inventory-tests)
        string farm = Src("AIFarm.cs"), brk = Src("AIBreakSkills.cs"), cand = Src("AIBrain.Candidates.cs"), guard = Src("AIEdge.Guard.cs");
        Program.Check(farm.Contains("_attackSlot = AIBody.ObjectHitSlot(server, player, out with, out string swap, out string beamFact);") && farm.Contains("if (!AIBody.CanHitObject(w, p, out _, out _)) return null;")
            && brk.Contains("_slot = AIBody.ObjectHitSlot(server, player, out tool, out string swap, out string beamFact);")   /* 첫채집 2026-11-27: tool is declared before (the pick-hand branch for the rare grind materials) */ && !farm.Contains("AIBody.WeaponSlotForAttack("),
            "BF2R1 F2. wiring: the farm's hit harvest and BreakSkill take the object hand (no beam weapon); the harvest option is offered on the same check");
        Program.Check(cand.Contains("canRoot = AIBody.CanHold(server, player, true, out _, out noRoot, wall: false);") && cand.Contains("canBreak = AIBody.CanHitObject(server, player, out _, out noBreak);")
            && cand.Contains("&& (c.kind != \"root\" || canRoot) && (c.kind != \"break\" || (c.pickHand ? canRoot : canBreak)));")   /* 첫채집 2026-11-27: a pick-hand break takes the root hand */ && guard.Contains("AIBody.CanHold(server, player, true, out holdWhat, out _, wall: false);"),
            "BF2R1 s3. wiring: root and break options are checked against the hand their skills take; the base pick-up option too");
        // test gap "이동 계획 뿌리 피해": a LaserDrillTool plan (20 + 800 on walls), a pick's 25 on roots, a sword's 40 on objects
        Program.Check(AIPathBreak.TileDamage(PathBreak.None, 820, 820, 25, 40) == 820 && AIPathBreak.TileDamage(PathBreak.RootTile, 820, 820, 25, 40) == 25
            && AIPathBreak.TileDamage(PathBreak.Object, 820, 820, 25, 40) == 40 && AIPathBreak.TileDamage(PathBreak.RootTile, 50, 820, 25, 40) == 50,
            "BF2R1 tunnel. a route's wall is priced with the beam, its big root with the pick, its object with the object hand (a test override stays)");
        int rootHits = AIPathBreak.Hits(true, 100, 0, AIPathBreak.TileDamage(PathBreak.RootTile, 820, 820, 25, 40)), wallHits = AIPathBreak.Hits(true, 100, 0, AIPathBreak.TileDamage(PathBreak.None, 820, 820, 25, 40));
        Program.Check(rootHits == 4 && wallHits == 1, $"BF2R1 tunnel. a 100-hp root takes 4 pick hits on the plan, not the beam's 1 (root {rootHits}, wall {wallHits})");
        // test gap "뿌리 12초" (s2): the clock runs in reach only, again from 0 after being pushed out, and a health drop resets it
        var clock = new AIHandCapabilities.RootCutClock();
        bool f11 = clock.NoProgress(true, 0f, -1) || clock.NoProgress(true, 11.9f, -1);
        bool f13 = clock.NoProgress(true, 12.1f, -1);
        Program.Check(!f11 && f13, "BF2R1 s2a. 12 s swinging in reach with no known cut: the root cut ends (as before)");
        clock = new AIHandCapabilities.RootCutClock();
        clock.NoProgress(true, 0f, -1); clock.NoProgress(false, 8f, -1);
        bool back = clock.NoProgress(true, 10f, -1) || clock.NoProgress(true, 21.9f, -1);
        Program.Check(!back && clock.NoProgress(true, 22.1f, -1), "BF2R1 s2b. pushed out of reach at 8 s: the clock starts again on return (10 s), ends 12 s later");
        clock = new AIHandCapabilities.RootCutClock();
        bool cutting = clock.NoProgress(true, 0f, 300) || clock.NoProgress(true, 10f, 280) || clock.NoProgress(true, 20f, 260) || clock.NoProgress(true, 31f, 240);
        Program.Check(!cutting && clock.NoProgress(true, 43.5f, 240), "BF2R1 s2c. a slow pick that keeps cutting (health 300→240) is not stopped; 12 s after the last cut it is");
        // s7: no pick, a working mining weapon: the pick line no longer says all mining is bare-handed
        var beamOnly = new List<GearItem> { new GearItem(2, "WoodSword", 0, GearRole.Melee, 80, 100, false, 0, 15), new GearItem(6, "LaserDrillTool", 0, GearRole.MiningWeapon, 231, 250, true, 839, 76) };
        string beamSum = AIGearWear.Summary(beamOnly);
        Program.Check(beamSum.StartsWith("곡괭이 없음 — 벽은 캐는 무기로 캠, 뿌리·물체 캐기는 맨손 수준") && beamSum.Contains("무기이면서 벽을 캠"), "BF2R1 s7a. the pick-less line and the mining weapon line agree: " + beamSum);
        var beamBroken = new List<GearItem> { new GearItem(6, "LaserDrillTool", 0, GearRole.MiningWeapon, 0, 250, true, 839, 76) };
        Program.Check(AIGearWear.Summary(beamBroken).StartsWith("곡괭이 없음 — 캐기는 맨손 수준"), "BF2R1 s7b. a broken mining weapon mines nothing: bare hands as before");
        string pl = Src("AIPlaces.cs");
        Program.Check(pl.Contains("if (Arrived(server, player, t, out _)) { s.LastWhy = $\"이미 {t.Label}에 있음\"; return res; }") && pl.Contains(": \"모양의 남은 칸이 없음(모두 놓임)\"; return res; }")
            && pl.Contains("AIInventoryMenu.NotePlaceChoice(placeNow, placeNow ? \"\" : running && curKey.StartsWith(\"dig\", StringComparison.Ordinal) ? \"놓을 곳으로 걸어가는 중(도착하면 놓기 선택지)\" : has ? \"먼저 걸어가기 선택지로 놓을 곳에 가야 함\" : s.NoChoice);"),
            "BF2R1 s6 / 검수 2 n3. wiring: an arrived goto and a finished shape set their own reason (no older one); the bag menu says \"지금 있음\" only for a place choice, and a running walk as such");
        string mt = Src("AIMaintenance.cs"), body = Src("AIBody.cs");
        Program.Check(mt.Contains("if (mode == \"recover\")") && mt.Contains("? st.Pending.Request.Where : where;"),
            "BF2R2 n1. wiring: a kind-only recover goal keeps the pending's forge as its where (never another forge known now)");
        Program.Check(body.Contains("if (CanHold(server, player, false, out string would, out _) && Enum.TryParse(would, out ObjectID wouldId) && IsBeamWeapon(wouldId)) { beam = would; swap = \"\"; }"),
            "BF2R2 n2. wiring: ObjectHitSlot asks what the swap would take before moving it (run in life-inventory-tests)");
        string bs = Src("AIBreakSkills.cs");
        Program.Check(bs.Contains("if (_clock.NoProgress(inReach, now, inReach ? _rootHp : -1)) return Finish(SkillStatus.Failed, AIRailRead.HeldRecently(player, now) ?? AIHandCapabilities.RootNoProgressText(_tool, _t.x, _t.y));")
            && bs.Contains("_rootHp = AIWallData.TileEntityHealth(server, _t, TileType.bigRoot);"), "BF2R1 s2d. wiring: RootSkill runs the clock with the root's health read");
    }

    // F1: a place goal at tile:0,0 (radius 3) seen from (5,0) — PlaceFromHere looks for spots there (5 <= 3 + 5). The goal
    // options are the spots the goal's count takes (AIPlaces.CountsIn: !OutsideArea(Farthest)); none inside: no option, the
    // reason says the spots were outside, and the caller walks into the area (AIPlaces.CandidatesNow: opts 0 and not in area)
    static PlaceGridInput F1Grid(bool areaBlocked)
    {
        int n = 11;
        var g = new PlaceGridInput { n = n, loX = 0, loY = -5, pass = new bool[n * n], water = new bool[n * n], searchR = 5, meX = 5, meY = 0, meFx = 5, meFy = 0, baseItem = true, baseX = 0, baseY = 0, baseRadius = 3f, areaWord = "칸 (0,0)" };
        for (int x = 0; x < n; x++) for (int y = 0; y < n; y++) g.pass[x * n + y] = !(areaBlocked && Math.Sqrt(x * x + (y - 5) * (y - 5)) <= 3.0);
        return g;
    }
    static void F1()
    {
        Program.Check(AIPlaces.PlaceFromHere(5f, 3f, 5), "BF2R1 F1a. from 5 tiles away the place goal looks for spots first (PlaceFromHere)");
        var all = AIPlaceGrid.All(F1Grid(false), out _, out _);
        var opts = AIPlaceGrid.GoalOptions(all, true, out int outside);
        bool counts(PlaceOption o) => !AIPlaceGrid.OutsideArea(AIPlaceGrid.Farthest(o.ax, o.ay, o.sx, o.sy, 0, 0), 3f);
        Program.Check(all.Exists(o => !counts(o)) && opts.Count > 0 && opts.TrueForAll(counts) && outside > 0,
            $"BF2R1 F1b. the goal options are only spots the goal's count takes (in the area): {opts.Count} options, {outside} spots outside left out ({string.Join(" ", opts.ConvertAll(o => $"({o.ax},{o.ay})"))})");
        Program.Check(all.TrueForAll(o => o.outsideBase == !counts(o)), "BF2R1 F1c. the option's \"반경 밖\" fact and the goal's count are one rule (the footprint's farthest tile)");
        var blocked = AIPlaceGrid.All(F1Grid(true), out _, out _);
        var none = AIPlaceGrid.GoalOptions(blocked, true, out int outsideB);
        string why = AIPlaces.OutsideOnlyText("칸 (0,0)", 3f, outsideB);
        Program.Check(blocked.Count > 0 && none.Count == 0 && outsideB == blocked.Count && why.Contains("반경 3") && why.Contains($"{outsideB}곳"),
            $"BF2R1 F1d. only spots outside the area in view: no goal option, the reason says so ({why})");
        Program.Check(AIPlaceGrid.GoalOptions(blocked, false, out _).Count > 0, "BF2R1 F1e. without an area (here / base) every spot stays an option");
        // 검수 2 N1: standing in the area with no spot in it — the reason says the area is full (not "go into the area"); at the
        // area's edge part of it lies beyond the 5-tile look, so a walk toward the centre is offered
        string full = AIPlaces.InAreaNoSpotText("칸 (0,0)", 3f, 12, "InventoryChest 12", 4);
        Program.Check(!full.Contains("영역 안으로 가서") && full.Contains("빈자리가 없음") && full.Contains("찬 칸 12개") && full.Contains("InventoryChest 12") && full.Contains("영역 밖 자리 4곳"),
            $"BF2R1 N1a. in the area and no spot: the area is full, with the filled tiles and the spots outside not counted ({full})");
        Program.Check(AIPlaces.AreaBeyondLook(3, 0, 0, 0, 3f, 5) && AIPlaces.AreaBeyondLook(0, 3, 0, 0, 3f, 5) && !AIPlaces.AreaBeyondLook(0, 0, 0, 0, 3f, 5) && !AIPlaces.AreaBeyondLook(1, 1, 0, 0, 3f, 5) && !AIPlaces.AreaBeyondLook(2, 0, 0, 0, 3f, 5),
            "BF2R1 N1b. at the area's edge (3 tiles from the centre) its far side is beyond the 5-tile look; within 2 tiles all of it is seen");
        string pl1 = Src("AIPlaces.cs");
        Program.Check(pl1.Contains("AIPlaces.AreaBeyondLook(meT.x, meT.y, t.Center.x, t.Center.y, t.AreaR, AIPlaceSpot.SearchR)") && pl1.Contains("AreaGo(server, player, curKey, t, $\"{g.item}을(를) 놓으려고\", res, true, out int filled, out string kinds)")
            && pl1.Contains("AIPlaces.InAreaNoSpotText(t.Label, t.AreaR, filled, kinds, outside)"),
            "BF2R1 N1c. wiring: in the area with no spot, a walk toward the centre when part of the area is beyond the look, else the full-area reason");
        string places = Src("AIPlaces.cs"), place = Src("AIPlace.cs"), grid = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIPlaceGrid.cs"));
        Program.Check(places.Contains("$\"까닭: 목표 — {g.item}을(를) {t.Label}에 놓기({done}/{math.max(1, g.count)}).\", true, out string none, out int outside, false, area, areaOnly: true,")
            && places.Contains("if (!inArea)") && places.Contains("AreaGo(server, player, curKey, t, $\"{g.item}을(를) 놓으려고\", res);")
            && places.Contains("return !AIPlaceGrid.OutsideArea(AIPlaceGrid.Farthest(at.x, at.y, sz.x, sz.y, t.Center.x, t.Center.y), t.AreaR);")
            && place.Contains("return AIPlaceGrid.GoalOptions(all, areaOnly && area != null, out outsideN, hold);")
            && grid.Contains("float bd = Farthest(ax, ay, g.sizeX, g.sizeY, g.baseX, g.baseY);"),
            "BF2R1 F1f. wiring: the place goal asks for area-only options; no option out of the area walks in (AreaGo); the count and the option fact use Farthest");
    }
}
