// Unit checks for the unified trapped verdict layer (Core/AIWayRules.Trapped, DigFillWalk, and game adapters).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Mathematics;

public static class Trapped5cTests
{
    static void C(bool ok, string what) => Program.Check(ok, what);
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        Radius40Boundary();
        MixedCageAndBlockedWalk();
        NonWallEscapePolicies();
        UnavailableReentryAndNoAlloc();
        DigFillWalkIntegration();
        ExploreJudgeAndWiring();
    }

    static void Radius40Boundary()
    {
        C(AIWayRules.TrappedRadius == AIWindowLeg.Radius && AIWayRules.TrappedRadius == 40,
            $"TR5C radius: TrappedRadius matches AIWindowLeg.Radius ({AIWayRules.TrappedRadius})");

        // Radius 64 Look with protected walls right at |dx|==40 or |dy|==40 (79x79 open interior): confirmed Yes(Enclosed).
        var lkEnclosed = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) > 40 || Math.Abs(c.Y) > 40 ? -1 : (Math.Abs(c.X) == 40 || Math.Abs(c.Y) == 40 ? 0 : 1),
            64);
        var vEnclosed = AIWayRules.Trapped(lkEnclosed, c => false);
        C(vEnclosed.Status == TrappedKind.Yes && vEnclosed.Reason == TrappedReason.Enclosed
            && vEnclosed.IsTrapped && !vEnclosed.IsUnknown && !vEnclosed.HitEdge && vEnclosed.Judged
            && vEnclosed.ReachedCells == 79 * 79 && AIWayRules.TrappedWord(vEnclosed) == "yes",
            $"TR5C boundary enclosed: 79x79 cage bounded at |d|==40 is Yes(Enclosed), reached={vEnclosed.ReachedCells}");

        // Radius 64 Look with open floor through |d|<=40 and walls at |d|==41: cuts at radius 40 -> Unknown(WindowEdge).
        var lkEdge40 = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) > 41 || Math.Abs(c.Y) > 41 ? -1 : (Math.Abs(c.X) == 41 || Math.Abs(c.Y) == 41 ? 0 : 1),
            64);
        var vEdge40 = AIWayRules.Trapped(lkEdge40, c => false);
        C(vEdge40.Status == TrappedKind.Unknown && vEdge40.Reason == TrappedReason.WindowEdge
            && !vEdge40.IsTrapped && vEdge40.IsUnknown && vEdge40.HitEdge && vEdge40.Judged
            && vEdge40.ReachedCells == 81 * 81 && AIWayRules.TrappedWord(vEdge40) == "unknown(window-edge)",
            $"TR5C boundary window-edge: open up to |d|==40 with wall at 41 stops at radius 40 as Unknown(WindowEdge), reached={vEdge40.ReachedCells}");

        // Order independence: straight corridor reaches window edge at distance 41 before an L-corridor reaches an unseen cell at distance 55 (still inside radius 40) -> No(UnseenGround).
        var lkUnseenWest = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c =>
            {
                if (c.X == -35 && c.Y == 20) return -1;
                if (c.Y == 0 && c.X >= -35 && c.X <= 42) return 1;
                if (c.X == -35 && c.Y >= 0 && c.Y <= 20) return 1;
                return 0;
            },
            64);
        var vUnseenWest = AIWayRules.Trapped(lkUnseenWest, c => false);
        var lkUnseenSouth = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c =>
            {
                if (c.X == 20 && c.Y == -35) return -1;
                if (c.X == 0 && c.Y >= -35 && c.Y <= 42) return 1;
                if (c.Y == -35 && c.X >= 0 && c.X <= 20) return 1;
                return 0;
            },
            64);
        var vUnseenSouth = AIWayRules.Trapped(lkUnseenSouth, c => false);
        C(vUnseenWest.Status == TrappedKind.No && vUnseenWest.Reason == TrappedReason.UnseenGround && !vUnseenWest.HitEdge
            && vUnseenSouth.Status == TrappedKind.No && vUnseenSouth.Reason == TrappedReason.UnseenGround && !vUnseenSouth.HitEdge
            && AIWayRules.TrappedWord(vUnseenWest) == "no",
            "TR5C order-independent: unseen cell at BFS distance 55 (inside radius 40) beats earlier distance-41 window edge regardless of BFS direction");
    }

    static void MixedCageAndBlockedWalk()
    {
        // Protected walls enclosing a 5x5 room (walls at |x|==3 or |y|==3).
        Func<AITravelRules.Cell, int> cageSt = c => Math.Abs(c.X) > 6 || Math.Abs(c.Y) > 6 ? -1 : (Math.Abs(c.X) == 3 || Math.Abs(c.Y) == 3 ? 0 : 1);
        var lkCage = AIExploreJudge.LookFrom(new AITravelRules.Cell(0, 0), cageSt, 24);
        var vProtected = AIWayRules.Trapped(lkCage, c => AIWayRules.CanPassOnEscape(false, true, false, false, 2, protectedWall: true));
        C(vProtected.IsTrapped && vProtected.Reason == TrappedReason.Enclosed,
            "TR5C mixed: protected wall ring with no exit is Yes(Enclosed)");

        // Passable door leading to unseen ground -> No(UnseenGround).
        var door = (x: 3, y: 0);
        var vDoorUnseen = AIWayRules.Trapped(lkCage, c => AIWayRules.CanPassOnEscape(c == door, c != door, false, false, 2, protectedWall: true));
        C(vDoorUnseen.Status == TrappedKind.No && vDoorUnseen.Reason == TrappedReason.UnseenGround && !vDoorUnseen.IsTrapped,
            "TR5C mixed: passable door leading to unseen ground is No(UnseenGround)");

        // Passable door leading to an observed large base exceeding radius 40 -> Unknown(WindowEdge).
        var lkDoorWide = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) == 3 && Math.Abs(c.Y) <= 3 || Math.Abs(c.Y) == 3 && Math.Abs(c.X) <= 3 ? 0 : 1,
            64);
        var vDoorWide = AIWayRules.Trapped(lkDoorWide, c => AIWayRules.CanPassOnEscape(c == door, c != door, false, false, 2, protectedWall: true));
        C(vDoorWide.Status == TrappedKind.Unknown && vDoorWide.Reason == TrappedReason.WindowEdge && !vDoorWide.IsTrapped,
            "TR5C mixed: passable door opening into observed area beyond radius 40 is Unknown(WindowEdge)");

        // Breakable natural wall exit -> No; unbreakable natural wall (hits == 0) -> Yes; interior natural wall -> Yes.
        var natExit = (x: -3, y: 0);
        var vNatBreak = AIWayRules.Trapped(lkCage, c => AIWayRules.CanPassOnEscape(false, true, false, false, c == natExit ? 3 : 2, protectedWall: c != natExit));
        var vNatHard = AIWayRules.Trapped(lkCage, c => AIWayRules.CanPassOnEscape(false, true, false, false, c == natExit ? 0 : 2, protectedWall: c != natExit));
        var lkInnerNat = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) > 6 || Math.Abs(c.Y) > 6 ? -1 : (Math.Abs(c.X) == 3 || Math.Abs(c.Y) == 3 || (c.X == 1 && c.Y == 0) ? 0 : 1),
            24);
        var vInnerNat = AIWayRules.Trapped(lkInnerNat, c => AIWayRules.CanPassOnEscape(false, true, false, false, 2, protectedWall: !(c.x == 1 && c.y == 0)));
        C(vNatBreak.Status == TrappedKind.No && vNatHard.IsTrapped && vInnerNat.IsTrapped,
            "TR5C mixed: breakable natural exit -> No; tool-short natural exit -> Yes; interior decorative natural wall -> Yes");

        // Big root exit (non-wall, root=true) -> No.
        var vRootExit = AIWayRules.Trapped(lkCage, c => c == natExit ? AIWayRules.CanPassOnEscape(false, false, false, true, 0, false) : AIWayRules.CanPassOnEscape(false, true, false, false, 2, true));
        C(vRootExit.Status == TrappedKind.No, "TR5C mixed: big root exit in wall ring is No(UnseenGround)");

        // Water over ground:
        // (1) s == 0 with walkableNow = false (HasWater && !HasBridge) -> Yes.
        var vWaterZero = AIWayRules.Trapped(lkCage, c => c == natExit ? AIWayRules.CanPassOnEscape(false, false, false, false, 0, false) : AIWayRules.CanPassOnEscape(false, true, false, false, 2, true));
        // (2) s == 1 moat/flooded-ground cell in Look, blocked by blockedWalk (!KnownWalkable) -> Yes; control without blockedWalk -> No.
        var moat = (x: 3, y: 0);
        var lkMoat = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) > 6 || Math.Abs(c.Y) > 6 ? -1 : ((Math.Abs(c.X) == 3 || Math.Abs(c.Y) == 3) && (c.X != moat.x || c.Y != moat.y) ? 0 : 1),
            24);
        var vMoatBlocked = AIWayRules.Trapped(lkMoat, c => false, blockedWalk: c => c == moat);
        var vMoatUnblocked = AIWayRules.Trapped(lkMoat, c => false, blockedWalk: null);
        C(vWaterZero.IsTrapped && vMoatBlocked.IsTrapped && vMoatBlocked.Reason == TrappedReason.Enclosed && vMoatUnblocked.Status == TrappedKind.No,
            "TR5C blockedWalk: water over ground blocks both s==0 (!walkableNow) and s==1 (blockedWalk) cells");
    }

    static void NonWallEscapePolicies()
    {
        var gap = (x: 3, y: 0);
        var gapTile = new int2(gap.x, gap.y);
        // Cage with gap marked s==0 (observed blocked) and s==1 (still marked walkable in travel map).
        var lkGap0 = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) > 6 || Math.Abs(c.Y) > 6 ? -1 : (Math.Abs(c.X) == 3 || Math.Abs(c.Y) == 3 ? 0 : 1),
            24);
        var lkGap1 = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) > 6 || Math.Abs(c.Y) > 6 ? -1 : ((Math.Abs(c.X) == 3 || Math.Abs(c.Y) == 3) && (c.X != gap.x || c.Y != gap.y) ? 0 : 1),
            24);

        // Runs the same footprint accumulation used by AIObjects.Compute over a list of objects at the gap.
        TrappedVerdict RunGapScene(
            bool gapIsWalkableState,
            int breakDmg,
            bool applyRemove,
            params (string name, bool placeable, bool critter, bool natural, int hp, int red)[] objs)
        {
            var blocked = new HashSet<int2>();
            var critters = new HashSet<int2>();
            var solid = new HashSet<int2>();
            var what = new Dictionary<int2, string>();
            var breakable = new Dictionary<int2, (int hp, int red)>();
            var unbreakable = new HashSet<int2>();
            foreach (var o in objs)
            {
                bool canBreak = AIPathBreak.NaturalBreakable(o.placeable, false, false, false, o.critter, o.natural, o.hp, false);
                AIPathBreak.RecordFootprint(gapTile, o.critter, canBreak, (o.hp, o.red), breakable, unbreakable);
                AICritterWalk.Footprint(gapTile, new int2(1, 1), o.critter, false, o.name, blocked, critters, solid, what);
            }
            if (applyRemove) AIPathBreak.RemoveUnbreakable(breakable, unbreakable);

            bool EvalGap()
            {
                bool obj = blocked.Contains(gapTile);
                bool crit = obj && critters.Contains(gapTile);
                (int hp, int red) b = default;
                bool brk = obj && !crit && breakable.TryGetValue(gapTile, out b);
                int hits = brk ? AIPathBreak.Hits(true, b.hp, b.red, breakDmg) : 0;
                var inp = new EscapeCellInput(false, true, false, hits, seen: true,
                    objectBlocked: obj, critterOnly: crit, breakableObject: brk);
                return AIWayRules.CanPassNonWallOnEscape(in inp);
            }

            if (gapIsWalkableState)
                return AIWayRules.Trapped(lkGap1, c => false, blockedWalk: c => c == gap && !EvalGap());
            return AIWayRules.Trapped(lkGap0, c => c == gap && EvalGap());
        }

        // Chest alone, chest + natural overlap (both entity orders), natural alone, critter alone, empty gap — tested in both s==0 and s==1.
        foreach (bool isS1 in new[] { false, true })
        {
            string tag = isS1 ? "s=1" : "s=0";
            var vEmpty = RunGapScene(isS1, 20, true);
            var vChest = RunGapScene(isS1, 20, true, ("WoodChest", true, false, false, 100, 0));
            var vOverlapCN = RunGapScene(isS1, 20, true, ("WoodChest", true, false, false, 100, 0), ("WildMushroom", false, false, true, 30, 0));
            var vOverlapNC = RunGapScene(isS1, 20, true, ("WildMushroom", false, false, true, 30, 0), ("WoodChest", true, false, false, 100, 0));
            var vOverlapNoRemove = RunGapScene(isS1, 20, false, ("WoodChest", true, false, false, 100, 0), ("WildMushroom", false, false, true, 30, 0));
            var vNatOnly = RunGapScene(isS1, 20, true, ("WildMushroom", false, false, true, 30, 0));
            var vNatNoHand = RunGapScene(isS1, 0, true, ("WildMushroom", false, false, true, 30, 0));
            var vCritOnly = RunGapScene(isS1, 20, true, ("YellowFirefly", false, true, false, 1, 0));
            var vCritAndNat = RunGapScene(isS1, 20, true, ("YellowFirefly", false, true, false, 1, 0), ("WildMushroom", false, false, true, 30, 0));

            C(vEmpty.Status == TrappedKind.No && vChest.IsTrapped && vOverlapCN.IsTrapped && vOverlapNC.IsTrapped
                && vOverlapNoRemove.Status == TrappedKind.No
                && vNatOnly.Status == TrappedKind.No && vNatNoHand.IsTrapped
                && vCritOnly.Status == TrappedKind.No && vCritAndNat.Status == TrappedKind.No,
                $"TR5C object overlap ({tag}): empty -> No, chest/overlap -> Yes (without Remove -> No), natural alone -> No (no hand -> Yes), critter -> No");
        }

        // Big root hand gate: no usable root hand (hits==0) blocks escape; usable hand with enough damage passes.
        TrappedVerdict RunRoot(int rootDmg, int rootHp, int rootRed)
        {
            int hits = AIPathBreak.Hits(true, rootHp, rootRed, rootDmg);
            var inp = new EscapeCellInput(false, false, root: true, hits: hits, seen: false,
                objectBlocked: false, critterOnly: false, breakableObject: false);
            return AIWayRules.Trapped(lkGap0, c => c == gap && AIWayRules.CanPassNonWallOnEscape(in inp));
        }
        var vRootNoHand = RunRoot(0, 40, 0);
        var vRootOk = RunRoot(20, 40, 0);
        var vRootTooHard = RunRoot(20, 40, 25);
        C(vRootNoHand.IsTrapped && vRootOk.Status == TrappedKind.No && vRootTooHard.IsTrapped,
            "TR5C root hand gate: no root hand (dmg=0) or high reduction -> Yes; usable hand with sufficient damage -> No");

        // Out-of-view non-wall policy table.
        TrappedVerdict RunOutOfView(bool door, bool walkableNow)
        {
            var inp = new EscapeCellInput(door, walkableNow, root: false, hits: 0, seen: false,
                objectBlocked: false, critterOnly: false, breakableObject: false);
            return AIWayRules.Trapped(lkGap0, c => c == gap && AIWayRules.CanPassNonWallOnEscape(in inp));
        }
        var vOovWalk = RunOutOfView(false, true);
        var vOovBlocked = RunOutOfView(false, false);
        var vHostDoorOn = RunOutOfView(true, false);
        C(vOovWalk.Status == TrappedKind.No && vOovBlocked.IsTrapped && vHostDoorOn.Status == TrappedKind.No,
            "TR5C out-of-view non-wall policy: walkable -> No; blocked -> Yes; passable host door -> No");

        // Out-of-view v5 legacy unknown-tileset walls/roots and unknown-why cells do not trigger false Trapped=Yes;
        // protected base edges and definite non-wall obstacles (Object/Other/Water/Pit/Lava/WaterOverGround) still block.
        var lkRing = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) == 20 || Math.Abs(c.Y) == 20 ? 0 : 1,
            AIExploreJudge.Radius);
        bool EvalOovCell(byte why, byte tileset, bool waterOverGround, bool edgeActive, bool opensEdge)
        {
            if (why == AIMapWhy.Wall)
            {
                if (edgeActive && opensEdge) return AIWayRules.CanPassOnEscape(false, true, false, false, 0, true);
                if (tileset == AIMapWhy.UnknownTileset) return true;
                return false;
            }
            if (why == AIMapWhy.Root)
            {
                if (tileset == AIMapWhy.UnknownTileset) return true;
                var rIn = new EscapeCellInput(false, false, true, 0, false, false, false, false);
                return AIWayRules.CanPassNonWallOnEscape(in rIn);
            }
            if (why == AIMapWhy.Unknown) return true;
            bool oovWalkable = why == AIMapWhy.Walk && !waterOverGround;
            var nwIn = new EscapeCellInput(false, oovWalkable, false, 0, false, false, false, false);
            return AIWayRules.CanPassNonWallOnEscape(in nwIn);
        }
        var vUnkWall = AIWayRules.Trapped(lkRing, c => EvalOovCell(AIMapWhy.Wall, AIMapWhy.UnknownTileset, false, true, false));
        var vUnkWallProtectedEdge = AIWayRules.Trapped(lkRing, c => EvalOovCell(AIMapWhy.Wall, AIMapWhy.UnknownTileset, false, true, true));
        var vUnkRoot = AIWayRules.Trapped(lkRing, c => EvalOovCell(AIMapWhy.Root, AIMapWhy.UnknownTileset, false, false, false));
        var vUnkWhy = AIWayRules.Trapped(lkRing, c => EvalOovCell(AIMapWhy.Unknown, AIMapWhy.UnknownTileset, false, false, false));
        bool definiteBlocked = new[]
        {
            (AIMapWhy.Object, false),
            (AIMapWhy.Other, false),
            (AIMapWhy.Water, false),
            (AIMapWhy.Pit, false),
            (AIMapWhy.Lava, false),
            (AIMapWhy.Walk, true),
        }.All(x => AIWayRules.Trapped(lkRing, c => EvalOovCell(x.Item1, AIMapWhy.UnknownTileset, x.Item2, false, false)).IsTrapped);
        C(!vUnkWall.IsTrapped && vUnkWall.Status == TrappedKind.Unknown && vUnkWall.HitEdge
            && vUnkWallProtectedEdge.IsTrapped
            && !vUnkRoot.IsTrapped && vUnkRoot.HitEdge
            && !vUnkWhy.IsTrapped && vUnkWhy.HitEdge
            && definiteBlocked,
            "TR5C out-of-view v5 unknown ring: unknown-tileset wall/root & unknown-why -> Unknown(window-edge), protected edge & definite obstacles -> Yes");
    }

    static void UnavailableReentryAndNoAlloc()
    {
        var vNull = AIWayRules.Trapped(null, c => true);
        var vDef = default(TrappedVerdict);
        C(vNull.Status == TrappedKind.Unknown && vNull.Reason == TrappedReason.Unavailable
            && !vNull.IsTrapped && vNull.IsUnknown && !vNull.HitEdge && vNull.Judged
            && AIWayRules.TrappedWord(vNull) == "unknown(unavailable)" && !vDef.Judged,
            "TR5C unavailable: null look returns Unknown(Unavailable); default verdict has Judged==false");

        var lk = AIExploreJudge.LookFrom(
            new AITravelRules.Cell(0, 0),
            c => Math.Abs(c.X) > 6 || Math.Abs(c.Y) > 6 ? -1 : (Math.Abs(c.X) == 3 || Math.Abs(c.Y) == 3 ? 0 : 1),
            24);
        var innerPass = new List<TrappedVerdict>();
        var innerWalk = new List<TrappedVerdict>();
        var outer = AIWayRules.Trapped(
            lk,
            c => { innerPass.Add(AIWayRules.Trapped(lk, _ => false)); return false; },
            blockedWalk: c => { innerWalk.Add(AIWayRules.Trapped(lk, _ => false)); return false; });
        var after = AIWayRules.Trapped(lk, _ => false);
        C(outer.IsTrapped && after.IsTrapped
            && innerPass.Count > 0 && innerPass.TrueForAll(v => v.Status == TrappedKind.Unknown && v.Reason == TrappedReason.Unavailable)
            && innerWalk.Count > 0 && innerWalk.TrueForAll(v => v.Status == TrappedKind.Unknown && v.Reason == TrappedReason.Unavailable),
            "TR5C re-entry: nested Trapped calls from pass or blockedWalk return Unknown(Unavailable) without corrupting outer state");

        string core = Src(Path.Combine("Core", "AIWayRules.Trapped.cs"));
        int start = core.IndexOf("static TrappedVerdict TrappedRun(", StringComparison.Ordinal);
        int end = start < 0 ? -1 : core.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        string body = start < 0 || end < 0 ? "" : core.Substring(start, end - start);
        C(body.Length > 0 && !body.Contains("HashSet") && !body.Contains("Queue<") && !body.Contains("new[]")
            && body.Contains("if (_trMark == null || _trMark.Length < n)")
            && body.Contains("if (_trStamp > int.MaxValue - 4)"),
            "TR5C no-alloc: TrappedRun reuses ThreadStatic arrays with no collection allocations and guards stamp overflow");
    }

    sealed class PlanStub { public int Est; public bool Partial; public bool Breaks; }

    static void DigFillWalkIntegration()
    {
        // (1) Yes -> enters fenced dig-fill without blocks/bag room; stepping into observed >40 area -> Unknown(WindowEdge) triggers Escape()
        // and caches trapped() within the same Plan() call when the subsequent closed plan hits another wall.
        var w = new DigFillWalk { FillOn = true };
        var logs = new List<string>();
        var curVerdict = new TrappedVerdict(TrappedKind.Yes, TrappedReason.Enclosed, 25);
        int trappedCalls = 0;
        Func<TrappedVerdict> askTrapped = () => { trappedCalls++; return curVerdict; };
        var openPlan = new PlanStub { Est = 6, Partial = false, Breaks = true };
        var p1 = w.Plan(() => { w.Asked++; return (PlanStub)null; }, () => w.Asked, 4, () => openPlan, p => p.Est, p => p.Breaks, () => false, p => false, l => logs.Add(l), askTrapped, p => p.Partial);
        bool entered = p1 == openPlan && w.Fenced && !w.Escaped && w.Opened && w.FillMode && trappedCalls == 1;

        // Now trapped verdict becomes Unknown(WindowEdge) (body stepped into >40 observed base), while closed target path still hits another placed wall.
        curVerdict = new TrappedVerdict(TrappedKind.Unknown, TrappedReason.WindowEdge, 6561);
        trappedCalls = 0;
        var p2 = w.Plan(() => { w.Asked++; return (PlanStub)null; }, () => w.Asked, 4, () => openPlan, p => p.Est, p => p.Breaks, () => false, p => false, l => logs.Add(l), askTrapped, p => p.Partial);
        bool escapedOnUnknown = p2 == null && w.Escaped && !w.Opened && trappedCalls == 1
            && w.Why.Contains("파지 않음") && w.Why.Contains("unknown(window-edge)")
            && logs.Exists(l => l.Contains("unknown(window-edge)"));
        C(entered && escapedOnUnknown,
            $"TR5C DigFillWalk escape+cache: Yes digs out; Unknown(WindowEdge) triggers Escape(), caches trapped() once per Plan() (calls={trappedCalls}), and logs reason ({w.Why})");

        // (2) After Escape(), opening a 2nd placed wall under normal 20-tile rule preserves allowEdge=true on subsequent plans (wasFenced == false).
        bool initAllowEdge = false, allowEdge = true;
        bool lastClosedAllowEdge = false;
        var w2 = new DigFillWalk { FillOn = true };
        w2.StartTrapped(true);
        // Step A: while fenced (wasFenced=true), escape probe sets Escaped=true -> closed() must see initAllowEdge (false).
        bool wasFencedA = w2.Fenced && !w2.Escaped;
        var pEsc = w2.Plan(
            () => { lastClosedAllowEdge = wasFencedA && w2.Escaped ? initAllowEdge : allowEdge; w2.Asked++; return (PlanStub)null; },
            () => w2.Asked, 4, () => openPlan, p => p.Est, p => p.Breaks, () => true, p => true, null,
            () => new TrappedVerdict(TrappedKind.Unknown, TrappedReason.WindowEdge), p => p.Partial);
        bool probeUsedInit = !lastClosedAllowEdge;
        if (wasFencedA && w2.Escaped) allowEdge = initAllowEdge;
        if (w2.OpenedNow) allowEdge = true; // 2nd wall opened normally right after Escape (w2.Escaped remains true)
        bool openedSecondAfterEscape = pEsc == openPlan && w2.Escaped && w2.Opened && allowEdge;
        // Step B: next synchronous plan while approaching 2nd wall (wasFenced=false, Escaped still true) must keep allowEdge=true.
        bool wasFencedB = w2.Fenced && !w2.Escaped;
        bool closedEdgeB = false;
        w2.Plan(
            () => { closedEdgeB = wasFencedB && w2.Escaped ? initAllowEdge : allowEdge; return openPlan; },
            () => w2.Asked, 4, () => openPlan, p => p.Est, p => p.Breaks, () => true, p => true, null,
            () => new TrappedVerdict(TrappedKind.No, TrappedReason.UnseenGround), p => p.Partial);
        C(probeUsedInit && openedSecondAfterEscape && !wasFencedB && closedEdgeB,
            "TR5C 2nd-wall allowEdge: escape probe uses _initAllowEdge, while post-escape 2nd wall keeps _allowEdge=true");

        // (2b) Escape probe rejects a pass-2 own-edge fallback plan (edgeRoute && !_initAllowEdge) so a sealed natural own-edge room stays fenced until actually escaped.
        var wEdge = new DigFillWalk { FillOn = true };
        wEdge.StartTrapped(true);
        bool initEdge = false, curEdge = true;
        var edgeFallbackPlan = new PlanStub { Est = 6, Breaks = false };
        bool wfEdge = wEdge.Fenced && !wEdge.Escaped;
        var pStay = wEdge.Plan(
            () =>
            {
                bool ae = wfEdge && wEdge.Escaped ? initEdge : curEdge;
                var plan = edgeFallbackPlan; // AITunnel.Plan pass-2 fallback sets edgeRoute=true when allowEdge==false
                bool edgeRoute = !ae;
                return wfEdge && wEdge.Escaped && plan != null && edgeRoute && !initEdge ? null : plan;
            },
            () => wEdge.Asked, 4, () => openPlan, p => p.Est, p => p.Breaks, () => false, p => false, null,
            () => new TrappedVerdict(TrappedKind.Yes, TrappedReason.Enclosed), p => p.Partial);
        C(pStay == edgeFallbackPlan && wEdge.Fenced && !wEdge.Escaped,
            "TR5C edge-route probe: pass-2 own-edge fallback does not prematurely trigger Escape() while still trapped");

        // (3) Unknown(Unavailable) refuses without block/room and appends unknown(unavailable).
        var wUnavail = new DigFillWalk { FillOn = true };
        var pUnavail = wUnavail.Plan(() => { wUnavail.Asked++; return (PlanStub)null; }, () => wUnavail.Asked, 4, () => openPlan, p => p.Est, p => p.Breaks, () => false, p => false, null, () => TrappedVerdict.Unavailable);
        C(pUnavail == null && !wUnavail.Fenced && !wUnavail.Opened && wUnavail.Why.Contains("unknown(unavailable)"),
            $"TR5C DigFillWalk unavailable: refuses dig and appends unknown(unavailable) ({wUnavail.Why})");

        // (4) WalkOnly never enters Fenced or digs, even when Trapped == Yes.
        var wWalkOnly = new DigFillWalk { FillOn = true, WalkOnly = true };
        var pWo = wWalkOnly.Plan(() => { wWalkOnly.Asked++; return (PlanStub)null; }, () => wWalkOnly.Asked, 4, () => openPlan, p => p.Est, p => p.Breaks, () => false, p => false, null, () => new TrappedVerdict(TrappedKind.Yes, TrappedReason.Enclosed));
        C(pWo == null && !wWalkOnly.Fenced && !wWalkOnly.Opened,
            "TR5C WalkOnly stays closed even when Trapped==Yes");
    }

    static void ExploreJudgeAndWiring()
    {
        // Simulate JudgeDigs own-edge relaxation with unified AIWayRules.Trapped:
        // (1) Sealed own-base perimeter -> Yes -> edgeRule relaxed.
        // (2) Own-base perimeter with passable door to unseen ground -> No -> perimeter stays protected.
        // (3) Own-base perimeter with passable door to >40 observed area -> Unknown(WindowEdge) -> perimeter stays protected.
        Func<(int x, int y), bool> isEdge = c => (Math.Abs(c.x) == 3 && Math.Abs(c.y) <= 3) || (Math.Abs(c.y) == 3 && Math.Abs(c.x) <= 3);
        var door = (x: 3, y: 0);
        var lkUnseen = AIExploreJudge.LookFrom(new AITravelRules.Cell(0, 0), c => Math.Abs(c.X) > 6 || Math.Abs(c.Y) > 6 ? -1 : (isEdge((c.X, c.Y)) ? 0 : 1), 24);
        var lkWide = AIExploreJudge.LookFrom(new AITravelRules.Cell(0, 0), c => isEdge((c.X, c.Y)) ? 0 : 1, 64);

        var vSealed = AIWayRules.Trapped(lkUnseen, c => AIWayRules.CanPassOnEscape(false, true, false, false, 1, protectedWall: isEdge(c)));
        var vDoorNo = AIWayRules.Trapped(lkUnseen, c => AIWayRules.CanPassOnEscape(c == door, c != door, false, false, 1, protectedWall: isEdge(c)));
        var vDoorUnk = AIWayRules.Trapped(lkWide, c => AIWayRules.CanPassOnEscape(c == door, c != door, false, false, 1, protectedWall: isEdge(c)));
        C(vSealed.IsTrapped && !vDoorNo.IsTrapped && vDoorNo.Status == TrappedKind.No && !vDoorUnk.IsTrapped && vDoorUnk.Status == TrappedKind.Unknown,
            "TR5C Explore judge semantics: sealed perimeter relaxes (Yes); passable door to unseen (No) or >40 observed area (Unknown) keeps perimeter protected");

        // Source-level single-layer wiring invariants.
        string df = Src(Path.Combine("Core", "AIDigFill.cs"));
        string pol = Src("AIWayLayer.Policy.cs");
        string obj = Src("AIObjects.cs");
        string tun = Src("AITunnelSkill.cs");
        string ex = Src("AIBrain.Candidates.Explore.cs");

        C(!df.Contains("BodyOut") && !df.Contains("PassOut")
            && !tun.Contains("BodyOutHere") && !tun.Contains("DigOutCell")
            && !ex.Contains("look.WalkComplete && !look.Walk.New"),
            "TR5C cleanup: duplicate BodyOut/PassOut/BodyOutHere/DigOutCell and Explore WalkComplete trapped branch are removed");

        int wfAt = tun.IndexOf("bool wasFenced = _fw.Fenced && !_fw.Escaped;", StringComparison.Ordinal);
        int clAt = tun.IndexOf("Func<TunnelPlan> closed = () =>", StringComparison.Ordinal);
        C(wfAt > 0 && clAt > wfAt
            && tun.Contains("allowEdge: wasFenced && _fw.Escaped ? _initAllowEdge : _allowEdge")
            && tun.Contains("return wasFenced && _fw.Escaped && plan != null && plan.edgeRoute && !_initAllowEdge ? null : plan;")
            && tun.Contains("() => AIWayLayer.Trapped(server, player, placedWall: _placedWall, protectOwnEdge: !_initAllowEdge)"),
            "TR5C TunnelSkill wiring: wasFenced hoisted above closed lambda, allowEdge symmetrized, edgeRoute probe filtered, and AIWayLayer.Trapped connected");

        int profAt = pol.IndexOf("using (AIFrameProf.S(\"way.trapped\"))", StringComparison.Ordinal);
        int bodyAt = pol.IndexOf("AIWallData.BodyPos(server, player)", StringComparison.Ordinal);
        int objLoopEnd = obj.IndexOf("bigMem.Forget(", StringComparison.Ordinal);
        int objRemoveAt = obj.IndexOf("AIPathBreak.RemoveUnbreakable(breakable, unbreakable);", StringComparison.Ordinal);
        int edgeWallAt = pol.IndexOf("if (edgeActive && AIEdge.OpensEdge(t)) return AIWayRules.CanPassOnEscape(false, true, false, false, 0, true);", StringComparison.Ordinal);
        int unkWallAt = pol.IndexOf("if (tileset == AIMapWhy.UnknownTileset) return true;", StringComparison.Ordinal);
        C(pol.Contains("internal static TrappedVerdict Trapped(")
            && profAt > 0 && bodyAt > profAt
            && edgeWallAt > 0 && unkWallAt > edgeWallAt
            && pol.Contains("private static bool CanPassRootOnEscape(")
            && pol.Contains("if (!seen && tileset == AIMapWhy.UnknownTileset) return true;")
            && pol.Contains("if (obs.Why == AIMapWhy.Unknown) return true;")
            && pol.Contains("if (objBlocked == null || objBlocked.Count == 0 || !objBlocked.Contains(t)) return true;")
            && pol.Contains("var breakables = objBlocked != null && objBlocked.Count > 0 ? AIObjects.BreakableInView(server, player) : null;")
            && pol.Contains("blockedWalk: c => !AITravel.KnownWalkable(new int2(c.x, c.y))")
            && pol.Contains("bool walkableNow = cell.Walkable && !(cell.HasWater && !cell.HasBridge);")
            && pol.Contains("AIBody.CanHold(server, player, true, out _, out _, wall: false)")
            && pol.Contains("AIBody.CanHitObject(server, player, out _, out _)")
            && pol.Split("AIWayRules.CanPassNonWallOnEscape(").Length >= 4
            && obj.Contains("AIPathBreak.RecordFootprint(baseT + new int2(x, y), critter, true, entry, breakable, unbreakable)")
            && obj.Contains("AIPathBreak.RecordFootprint(baseT + new int2(x, y), critter, false, default(Breakable), breakable, unbreakable)")
            && objRemoveAt > 0 && objLoopEnd > objRemoveAt,
            "TR5C Policy & AIObjects wiring: way.trapped wraps entry capture, O(1) objBlocked fast path & conditional BreakableInView, root/break hand gates active, s=0/s=1 share CanPassNonWallOnEscape, AIObjects records both breakable and fixed footprints and prunes overlap");

        C(ex.Contains("trappedVerdict = AIWayLayer.Trapped(server, player, look, protectOwnEdge: true, tr: tr, miningDamage: dmg);")
            && ex.Contains("if (trappedVerdict.IsTrapped)")
            && ex.Contains("+ (trappedVerdict.Judged ? $\"; trapped={AIWayRules.TrappedWord(trappedVerdict)}\" : \"\")"),
            "TR5C Explore wiring: JudgeDigs delegates to AIWayLayer.Trapped, relaxes edge only on IsTrapped, and logs trapped verdict");
    }
}
