using System;
using System.Collections.Generic;
using System.IO;

// farleg (work/2026-11/2026-11-23-모드성능-설계/design-3-farleg.md (c), 6-1 WT10~WT16; 사용자 결정 D1~D6): Core/AIWindowLeg.cs FrontJob /
// PickToward (the front gate: every settled tile closer to the target by more than ProgressMin and within Best + 16, the least
// g + 3·(|dx|+|dy|) + taboo, its route within Best + 16), the facts on the target's side, the words, and the wiring.
// The searches are the real Core ones (AITunnelSearch.FindJob, SharedSearchJob) on small made-up worlds.
public static class FarLegTests
{
    // a world: cost(x, y) (-1 blocked) and what a blocked tile is
    sealed class World
    {
        public Func<int, int, int> Cost;
        public Func<int, int, AIWindowLeg.Block> Kind = (x, y) => AIWindowLeg.Block.Unknown;
        public readonly HashSet<(int, int)> Asked = new HashSet<(int, int)>();
        public int C(int x, int y) { Asked.Add((x, y)); return Cost(x, y); }
    }
    sealed class PlanRun
    {
        public AIWindowLeg.Gate Old, Front; public AIWindowLeg.Facts Facts; public List<(int x, int y)> Route;
        public HashSet<(int, int)> DistAsked = new HashSet<(int, int)>(), ClassAsked = new HashSet<(int, int)>();
        public World W; public AITunnelSearch.FindJob Job;
    }
    static PlanRun Plan(World w, (int x, int y) start, (int x, int y) target, AILegHint hint = null, int stepBudget = int.MaxValue)
    {
        var lo = AIWindowLeg.Lo(start, AIWindowLeg.Radius); var hi = AIWindowLeg.Hi(start, AIWindowLeg.Radius);
        var job = new AITunnelSearch.FindJob(start, target, lo, hi, w.C);
        while (!job.Step(int.MaxValue)) { }
        var r = new PlanRun { W = w, Job = job };
        AIWindowLeg.Dist d = (int x, int y, out long g) => { r.DistAsked.Add((x, y)); return job.TryDistance(x, y, out g); };
        r.Old = AIWindowLeg.Pick(start, lo, hi, target, job.TryDistance, hint);
        var fj = new AIWindowLeg.FrontJob(start, lo, hi, target, d, job.ParentOf, hint, (x, y) => { r.ClassAsked.Add((x, y)); return w.Kind(x, y); });
        while (!fj.Step(stepBudget)) { }
        r.Front = fj.Result; r.Facts = fj.Facts; r.Route = fj.Route;
        return r;
    }
    static string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        // ---------------------------------------------------------------- WT10 the front gate (live t 1567: (82,33) → (160,31))
        {
            // a corridor y 29..37 open from x 42 to 99, stone round it (cost 5) up to x 99, unseen ground from x 100 on
            var w = new World();
            w.Cost = (x, y) => x > 99 ? -1 : (y >= 29 && y <= 37 && x >= 42) ? 1 : 5;
            var r = Plan(w, (82, 33), (160, 31));
            Program.Check(r.Old.Found && r.Old.Tile.x == 42 && r.Front.Found && r.Front.Front && r.Front.Tile.x == 99 && r.Front.Tile.y == 31
                && r.Front.GateH < AITrip.Dist((82, 33), (160, 31)) - AIWindowLeg.ProgressMin && r.Front.PlanDrift <= AIWindowLeg.DriftTiles
                && r.Route != null && r.Route[r.Route.Count - 1] == r.Front.Tile && r.Facts.Unknown > 0 && r.Facts.ToolShort == 0,
                $"WT10. the target in unseen ground: the old gate is behind ({r.Old.Tile}, the west edge), the front gate is the known ground's end on the target's side ({r.Front.Tile}, h {r.Front.GateH:F0} from {AITrip.Dist((82, 33), (160, 31)):F0}, drift {r.Front.PlanDrift:F0} ≤ 16), the facts say unseen ground ({r.Facts.Unknown} tiles)");
        }
        // ---------------------------------------------------------------- WT11 digging on (D1: one score for walking and digging)
        {
            // behind: an open corridor x -40..0 (y -2..2); ahead: 15 tiles of known dirt (cost 5) then unseen; everything else unseen
            var w = new World();
            w.Cost = (x, y) => y < -2 || y > 2 ? -1 : x <= 0 ? (x >= -40 ? 1 : -1) : x <= 15 ? 5 : -1;
            var r = Plan(w, (0, 0), (200, 0));
            int walls = 0; if (r.Route != null) foreach (var t in r.Route) if (t.x > 0) walls++;
            // the same ahead but an open way round (north 3, east, south 3) costs less than digging: Dijkstra's g is the cheaper
            var w2 = new World();
            w2.Cost = (x, y) => x > 15 || x < -40 ? -1 : y == 3 && x >= 0 ? 1 : y < -2 || y > 3 ? -1 : x <= 0 ? 1 : 5;
            var r2 = Plan(w2, (0, 0), (200, 0));
            int dug2 = 0; if (r2.Route != null) foreach (var t in r2.Route) if (w2.Cost(t.x, t.y) == 5) dug2++;
            Program.Check(r.Old.Found && r.Old.Tile.x == -40 && r.Front.Found && r.Front.Tile == (5, 0) && walls == 5 && r.Front.G == 25
                && r2.Front.Found && r2.Front.Tile == (15, 3) && dug2 == 0,
                $"WT11. one score for walking and digging (D1: a wall costs 1 + 2·hits, a tile closer is worth 3): with only known dirt ahead (cost 5) the front gate digs the fewest walls that make the progress ({r.Front.Tile}, g {r.Front.G}; the walk plans again after each wall) while the old gate walks back ({r.Old.Tile}); with an open way round it walks it and digs {dug2} ({r2.Front.Tile})");
        }
        // ---------------------------------------------------------------- WT12 no tile closer (D2)
        {
            // a tool-short band x 1..3 across the window, unseen ground past it; behind, open ground
            var w = new World();
            w.Cost = (x, y) => x >= 1 && x <= 3 ? -1 : x > 3 ? -1 : 1;
            w.Kind = (x, y) => x >= 1 && x <= 3 ? AIWindowLeg.Block.ToolShort : AIWindowLeg.Block.Unknown;
            var r = Plan(w, (0, 0), (200, 0));
            var trip = new AITrip((200, 0));
            string stop = trip.NoCloser((0, 0), AIWindowLeg.BlockWords(r.Facts, r.Facts.ToolShort, "WallDesertTempleBlock2"));
            Program.Check(r.Old.Found && r.Old.Tile.x <= 0 && !r.Front.Found && r.Front.Candidates == 0 && r.Route == null && r.Facts.ToolShort == 39 && r.Facts.Unknown == 0
                && stop != null && stop.Contains("더 가까워질 길이 없어 멈춤") && stop.Contains("목표 쪽 도구 부족 벽 39개(WallDesertTempleBlock2)") && trip.Walked == 0 && trip.Legs == 0 && !trip.Active,
                $"WT12. nothing known is closer (a tool-short band ahead): no front gate (candidates {r.Front.Candidates}) while the old gate walks back ({r.Old.Tile}); the trip stops where it stands with the facts, before walking ({stop})");
        }
        // ---------------------------------------------------------------- WT13 the bound (Best + 16, the stop rule's measure)
        {
            // the start pocket x 0..6 (y 0) of walls cost 9 beyond x 0 and a tool-short wall at x 7; a corridor west to x -17, north to
            // y 17, east to x 40 down x 40 to a room x 36..40 y 0..3 — the room scores best but its way goes 17 tiles past the start's distance
            var open = new HashSet<(int, int)>();
            for (int x = -17; x <= 0; x++) open.Add((x, 0));
            for (int y = 0; y <= 17; y++) open.Add((-17, y));
            for (int x = -17; x <= 40; x++) open.Add((x, 17));
            for (int y = 0; y <= 17; y++) open.Add((40, y));
            for (int x = 36; x <= 40; x++) for (int y = 0; y <= 3; y++) open.Add((x, y));
            var w = new World();
            w.Cost = (x, y) => open.Contains((x, y)) ? 1 : y == 0 && x >= 1 && x <= 6 ? 9 : -1;
            var r = Plan(w, (0, 0), (100, 0));
            var room = new AIWindowLeg.Gate();
            {   // the room's best tile by score alone (what an unbounded route check would take)
                var job = r.Job; long best = long.MaxValue;
                for (int x = 36; x <= 40; x++) for (int y = 0; y <= 17; y++) if (job.TryDistance(x, y, out long g)) { long s = g + 3 * AIWindowLeg.H((x, y), (100, 0)); if (s < best) { best = s; room.Tile = (x, y); room.Score = s; } }
            }
            var tight = Plan(w, (0, 0), (100, 0), new AILegHint { Best = 70 });
            Program.Check(r.Front.Found && r.Front.Tile == (5, 0) && room.Score < r.Front.Score && r.Front.Checked > 1 && r.Front.PlanDrift <= AIWindowLeg.DriftTiles
                && !tight.Front.Found && tight.Front.Candidates < r.Front.Candidates,
                $"WT13. a tile whose way drifts more than 16 past the closest is left (the room {room.Tile} scores {room.Score} < {r.Front.Score}, its way round goes 17 past) and the next candidate taken ({r.Front.Tile}, {r.Front.Checked} routes checked); a tile itself past Best + 16 is no candidate (Best 70: {tight.Front.Candidates} of {r.Front.Candidates})");
        }
        // ---------------------------------------------------------------- WT14 taboo and the last direction on the front gate
        {
            var w = new World();
            w.Cost = (x, y) => x <= 10 ? 1 : -1;   // open known ground to x 10, unseen past it
            var plain = Plan(w, (0, 0), (100, 0));
            var tabooHint = new AILegHint(); tabooHint.Taboo.Add((10, 0));
            var taboo = Plan(w, (0, 0), (100, 0), tabooHint);
            var northHint = new AILegHint { LastDir = (0, 1) }; northHint.Taboo.Add((10, 0));
            var north = Plan(w, (0, 0), (100, 0), northHint);
            var again = Plan(w, (0, 0), (100, 0), tabooHint);
            var chunked = Plan(w, (0, 0), (100, 0), tabooHint, 1);
            Program.Check(plain.Front.Tile == (10, 0) && plain.Front.Tabooed == 0 && taboo.Front.Tile == (10, -9) && taboo.Front.Tabooed > 0
                && north.Front.Tile == (10, 9) && !north.Front.Turned && again.Front.Tile == taboo.Front.Tile && again.Front.Score == taboo.Front.Score
                && chunked.Front.Tile == taboo.Front.Tile && chunked.Front.Checked == taboo.Front.Checked && chunked.Facts.Unknown == taboo.Facts.Unknown,
                $"WT14. the front gate carries the taboo cost (+64 within 8 tiles of a place it backed out of: {plain.Front.Tile} → {taboo.Front.Tile}) and keeps the last direction unless 20% better (north: {north.Front.Tile}); equal scores go by the fixed scan order (y, then x); the same input gives the same gate, stepped a unit at a time too");
        }
        // ---------------------------------------------------------------- WT15 the same gate from the shared tree; the tiles one decision reads
        {
            var rnd = new Random(23);
            int same = 0, n = 0, readOk = 0, classOk = 0, maxDist = 0;
            for (int k = 0; k < 40; k++)
            {
                var cells = new Dictionary<(int, int), int>();
                int seen = rnd.Next(8, 30), salt = k + 1;
                Func<int, int, int> cost = (x, y) =>
                {
                    if (Math.Abs(x) > seen || Math.Abs(y) > seen) return -1;   // unseen past a square round the start
                    if (!cells.TryGetValue((x, y), out int c)) { double p = (((uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(salt * 83492791)) % 1000) / 1000.0; c = p < 0.55 ? 1 : p < 0.85 ? 5 : p < 0.95 ? 9 : -1; if (x == 0 && y == 0) c = 1; cells[(x, y)] = c; }
                    return c;
                };
                var w = new World { Cost = cost, Kind = (x, y) => Math.Abs(x) > seen || Math.Abs(y) > seen ? AIWindowLeg.Block.Unknown : AIWindowLeg.Block.ToolShort };
                var target = (rnd.Next(60, 200) * (rnd.Next(2) == 0 ? 1 : -1), rnd.Next(-150, 150));
                var r = Plan(w, (0, 0), target);
                var lo = AIWindowLeg.Lo((0, 0), AIWindowLeg.Radius); var hi = AIWindowLeg.Hi((0, 0), AIWindowLeg.Radius);
                var tree = new AITunnelSearch.SharedSearchJob((0, 0), lo, hi, w.C);
                while (!tree.Step(int.MaxValue)) { }
                var t2 = AIWindowLeg.PickToward((0, 0), lo, hi, target, tree.TryDistance, tree.ParentOf, out var f2, out var route2, null, (x, y) => w.Kind(x, y));
                n++;
                if (t2.Found == r.Front.Found && t2.Tile == r.Front.Tile && t2.Score == r.Front.Score && f2.Unknown == r.Facts.Unknown && f2.ToolShort == r.Facts.ToolShort
                    && (route2 == null) == (r.Route == null) && (route2 == null || route2.Count == r.Route.Count)) same++;
                bool inWin = true; foreach (var t in r.DistAsked) inWin &= AIWindowLeg.Inside((0, 0), AIWindowLeg.Radius, t);
                if (inWin && r.DistAsked.Count <= AIWindowLeg.MaxTiles) readOk++;
                bool asked = true; foreach (var t in r.ClassAsked) asked &= w.Asked.Contains(t);
                if (asked) classOk++;
                maxDist = Math.Max(maxDist, r.DistAsked.Count);
            }
            Program.Check(same == n && readOk == n && classOk == n && maxDist == AIWindowLeg.MaxTiles,
                $"WT15. on {n} random fogged caves the shared tree's distances (SharedSearchJob.TryDistance) give the same front gate, facts and route as the single search ({same}); the scan looks only inside the window, ≤ {AIWindowLeg.MaxTiles} tiles ({readOk}, at most {maxDist}), and asks what a tile is only of tiles the search itself asked (no new tile read: {classOk})");
        }
        // ---------------------------------------------------------------- WT16 the words and the wiring (F0)
        {
            var f = new AIWindowLeg.Facts { Unknown = 12 };
            string unseenFirst = AIWindowLeg.BlockWords(f, 25, "WallDesertTempleBlock2");
            string toolAhead = AIWindowLeg.BlockWords(new AIWindowLeg.Facts { ToolShort = 3, Water = 2 }, 3, "TinWall");
            string none = AIWindowLeg.BlockWords(new AIWindowLeg.Facts());
            var g = new AIWindowLeg.Gate { Found = true, Front = true, Tile = (99, 31), G = 19, Score = 202, GateH = 61, Candidates = 300, Checked = 1, Settled = 4000 };
            string seg = AIWindowLeg.SegWords(false, 118.0, 20.4, 180, g, f);
            string dig = AIWindowLeg.DigWords("dig:160,31", 90, 31, "DirtWall", 2, 0.874, 5.72);
            string tun = S("AITunnel.cs");
            bool wired = tun.Contains("var hint = _trip?.Hint ?? _walkHint;") && tun.Contains("hint.Diag = _trip == null || _trip.LegDue;") && tun.Contains("frontDiag = frontUse || !inside && legDiag;")
                && tun.Contains("if (found == null && batch.WindowRadius > 0 && WindowLeg()) { phase = 11; break; }")
                && tun.Contains("bool scanned = frontJob.Step(workBudget - LastStepWork);") && tun.Contains("wait={WaitFrames}{FrontWords(plan)}\");")
                && tun.Contains("fronts={_frontSegs}/{_frontRuns} lastBlock={AIWindowLeg.FactsShort(_lastFacts)}")
                && tun.Contains("if (c is MineSkill && _trip != null) AIPlayerSpikeMod.Log(AIWindowLeg.DigWords(Key, _childTarget.x, _childTarget.y, _childObj.ToString(), _childHits, now - c.StartTime, AIBody.WalkSpeed));")
                && tun.Contains("if (!batch.TryFact(new int2(x, y), out var f) || !f.Known) return AIWindowLeg.Block.Unknown;");
            Program.Check(unseenFirst == "목표 쪽은 아직 못 본 땅(경계 12칸); 그 밖에 본, 지금 곡괭이로 못 캐는 벽 25개는 목표 쪽 길목이 아님"
                && toolAhead == "목표 쪽 도구 부족 벽 3개(TinWall); 목표 쪽 물·구덩이 2칸" && none == "목표 쪽으로 이어진 아는 칸 없음"
                && seg == " kind=edge gateH=118 planDrift=20 gateScore=180 front=(99,31) frontH=61 frontG=19 frontScore=202 frontDrift=0 frontTurned=0 cands=300 checked=1 settled=4000 unknownFront=12 toolShortFront=0 waterFront=0 otherFront=0"
                && dig == "TUNNEL-DIG trip=dig:160,31 wall=(90,31) obj=DirtWall hits=2 cost=5 secs=0.87 walkTiles=5.0 ratio=1.00"
                && AIWindowLeg.W == 3 && AIWindowLeg.ProgressMin == 4 && AIWindowLeg.MaxCheck == 64 && AIWindowLeg.DriftTiles == AITrip.DriftTiles && wired,
                $"WT16. the words: unseen ground first, a tool-short wall said to block only on the target's side ({unseenFirst} / {toolAhead}); TUNNEL-SEG's front part and TUNNEL-DIG (the cost 1 + 2·hits against the time as walking tiles); D6 values W 3, ProgressMin 4, 64 routes, the stop rule's 16; F0 wiring: a walk's far plan computes the front gate beside the old one, stepped (phase 11), logged only ({wired})");
        }
        // ---------------------------------------------------------------- WT18 검수 반영 H1·M3·M4·M5 (the scenes A·B·C: FarLegReviewTests)
        {
            string tun = S("AITunnel.cs"), comb = S("AIBrain.Candidates.Combat.cs");
            // H1: "no closer" from a plan measured ahead is planned again where the body stands; only that one stops
            bool h1 = AITrip.NoCloserReplan(true, true) && !AITrip.NoCloserReplan(true, false) && !AITrip.NoCloserReplan(false, true)
                && tun.Contains("if (AITrip.NoCloserReplan(plan != null && plan.noCloser, _planAhead))") && tun.Contains("_planAhead = false; SetAsks(_planAsk0);")
                && tun.Contains("_pending = _ahead; _pendingAsk0 = _aheadAsk0; _ahead = null; _pendingAhead = true;") && tun.Contains("_planAhead = fromAhead; _planAsk0 = _pendingAsk0;")
                && tun.IndexOf("if (AITrip.NoCloserReplan(", StringComparison.Ordinal) < tun.IndexOf("if (!walkedOn && !TripLeg(server, player, plan)) return TripStop(server, player);", StringComparison.Ordinal);
            // M3: a whole open window takes many steps of 32 units (≤ 32 a step), none of them the whole scan
            var w = new World(); w.Cost = (x, y) => 1;
            var lo = AIWindowLeg.Lo((0, 0), AIWindowLeg.Radius); var hi = AIWindowLeg.Hi((0, 0), AIWindowLeg.Radius);
            var job = new AITunnelSearch.FindJob((0, 0), (300, 0), lo, hi, w.C); while (!job.Step(int.MaxValue)) { }
            var fj = new AIWindowLeg.FrontJob((0, 0), lo, hi, (300, 0), job.TryDistance, job.ParentOf, null, (x, y) => AIWindowLeg.Block.Unknown);
            int steps = 0, maxWork = 0; while (!fj.Step(32)) { steps++; maxWork = Math.Max(maxWork, fj.LastStepWork); }
            var t2 = new AITrip((300, 0));
            bool sample = t2.LegDue && tun.Contains("hint.Diag = _trip == null || _trip.LegDue;") && tun.Contains("legDiag = legHint != null && legHint.Diag;");
            bool m3 = AIWindowLeg.ScanTiles == 32 && steps >= AIWindowLeg.MaxTiles / AIWindowLeg.ScanTiles / 32 && maxWork <= 32 && fj.Result.Found && fj.Result.Tile == (40, 0) && sample;
            // M4: the words about walls off the target's side never read as "a tool-short wall blocks" (AIOutcomes.ToolShortText)
            string off = AIWindowLeg.BlockWords(new AIWindowLeg.Facts { Unknown = 5 }, 9, "", 46), ahead = AIWindowLeg.BlockWords(new AIWindowLeg.Facts { ToolShort = 2 }, 9, "TinWall", 46);
            bool m4 = !AIOutcomes.ToolShortText(off) && AIOutcomes.ToolShortText(ahead);
            // M5: the damage said; "away" only when it is; the flight's words without the dig walk's stop
            bool m5 = off == "목표 쪽은 아직 못 본 땅(경계 5칸); 그 밖에 본, 지금 곡괭이로 못 캐는 벽 9개(추정 피해 46)는 목표 쪽 길목이 아님" && ahead == "목표 쪽 도구 부족 벽 2개(TinWall, 추정 피해 46)"
                && tun.Contains("(oldAway ? $\" 위 길 {path.Count}칸은 목표에서 멀어지는 쪽\"") && tun.Contains("(digWalk ? \"이라, 파고 가기는 걷지 않고 그 자리에서 멈추고 이 사실을 말함.\" : \"임.\")")
                && comb.Contains("rp.FarNote(false)") && !tun.Contains("FrontNear") && !S("Core/AIWindowLeg.cs").Contains("NoCloserWords") && !S("Core/AIWindowLeg.cs").Contains("static double Straight(");
            Program.Check(h1 && m3 && m4 && m5,
                $"WT18 (검수 H1·M3·M4·M5). H1: a plan measured ahead that finds no closer tile is planned again where the body stands, its asks set back — only a plan made there stops ({h1}); M3: the scan is {AIWindowLeg.ScanTiles} tiles a unit — a whole open window takes {steps + 1} steps of 32, at most {maxWork} units each; with the rule off the front gate is computed only for the walk's plans that make a TUNNEL-SEG line ({sample}); M4: '{off}' does not read as a tool-short block, '{ahead}' does ({m4}); M5: the damage said, 'away' only when it is, a flight's option without the dig walk's stop ({m5})");
        }
        // ---------------------------------------------------------------- WT17 F1: the switch (default the old rule), the rule's wiring
        {
            string tun = S("AITunnel.cs"), dec = S("AIDecisions.cs");
            bool sw = dec.Contains("public const bool FarLegDefaultOn = true;") && dec.Contains("\"farleg.on\"") && dec.Contains("\"farleg.old\"")
                && dec.Contains("flOn = MoveStepRules.SwitchOn(FarLegDefaultOn, flOnFile, flOldFile);") && dec.Contains("AITunnel.PlanBatch.FarLegNew = flOn;")
                && tun.Contains("FarLeg = FarLegNew && WindowRadius > 0;") && MoveStepRules.SwitchOn(false, false, false) == false && MoveStepRules.SwitchOn(false, true, true) == false && MoveStepRules.SwitchOn(false, true, false);
            // off: the front gate only computed for a walk's log — every old-gate line kept as it was
            bool off = tun.Contains("frontUse = batch.FarLeg;") && tun.Contains("if (frontUse && fj.Result.Found && fj.Route != null && fj.Route.Count > 0 && (!oldInside || fj.Result.Unseen))")
                && tun.Contains("if (frontUse && found != null && plan.partial) { plan.noCloser = true; plan.oldAway = ")
                && tun.Contains("if (batch.FarLeg && plan.frontRun && plan.front.Settled > 0 && !allCapped)")
                && tun.Contains("if (oldInside) { if (g.Found) { plan.windowCut = true; batch.WindowCuts++; } return; }");
            // D2: the walk stops before walking (TripLeg → TripStop: the shared memo, TUNNEL-TRIP even with no leg)
            int tl = tun.IndexOf("private bool TripLeg(", StringComparison.Ordinal), tle = tun.IndexOf("// farleg F0: TUNNEL-SEG's front part", StringComparison.Ordinal);
            string trip = tl > 0 && tle > tl ? tun.Substring(tl, tle - tl) : "";
            bool d2 = trip.Contains("if (plan.noCloser)\n        {\n            _trip.NoCloser((me.x, me.y), plan.frontWords);") && trip.IndexOf("if (plan.noCloser)", StringComparison.Ordinal) < trip.IndexOf("if (_trip.Leg(", StringComparison.Ordinal)
                && tun.Contains("if (!walkedOn && !TripLeg(server, player, plan)) return TripStop(server, player);")
                && tun.Contains("if (_trip != null && (_trip.Active || _trip.Stop != null))");
            // D3·D5 words
            bool words = tun.Contains("noCloser ? $\" 먼 목표(판단 창 {AIWindowLeg.Radius}칸 밖) — {AIWindowLeg.NoCloserHead}({frontWords}).")
                && tun.Contains("(nearFront ? \"판단 창 안 목표지만 아는 길 없음\"") && tun.Contains("목표 쪽 아는 땅 끝 ({gate.x},{gate.y})까지, 목표까지 직선 {startH:F0}칸 → {front.GateH:F0}칸)");
            bool check = File.Exists(Path.Combine(Repo.Root, "Tools", "merge-search-tests", "FarLegCheck.cs"));
            Program.Check(sw && off && d2 && words && check,
                $"WT17 (F1). the switch: farleg.old wins, then farleg.on, else FarLegDefaultOn = true (crossfill2 X8 기본 켬, 2026-11-25) — read by a batch when made ({sw}); on: a front gate is the leg (an inside target's only with unseen ground on its side: D5), no front gate keeps the old leg with noCloser (D3) and the reason says the target's side (D4); off: the old gate lines unchanged ({off}); a dig walk with noCloser stops before walking, says the facts, records the shared memo and its TUNNEL-TRIP (D2: {d2}); the option words ({words}); merge-search-tests farleg runs the real AITunnel ({check})");
        }
    }
}
