using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// 모드성능 S3 (work/2026-11/2026-11-23-모드성능-설계/design.md 4-2 2·4, 4-4): the flight's plan with the retreat way from the home
// distance map — AICombatFlee.PlanFlightHome (Core) and the wiring of the mod's flight, the retreat action and the path worker.
//   HF1 ready: the plan is the one the old way gave with the same way (the retreat leg, its label, its cut at 30 tiles)
//   HF2 not ready: no added wait — the plan goes on in the same call with the leg toward the retreat point over known tiles (or
//       the open tile away when the chaser is slower), HomeWait set; the old whole search is NOT run
//   HF3 not ready and no other leg: the old whole search runs (exact) and the plan is the old one (the decision unchanged)
//   HF4 unreachable (the map is complete): as the old 'no open way' (the other rows), no whole search
//   HF5 a map on a grid: over random scenes the Ready plan = the plan with the forward search's way (same kind, same cost)
//   HF6 wiring
public static class HomeFleeTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static CombatFlightIn In((int x, int y) me, Func<int, int, bool> open, bool preferRetreat = true)
        => new CombatFlightIn
        {
            Start = me, MeX = me.x, MeY = me.y, Foes = new List<KeepAwayFoe> { new KeepAwayFoe(me.x - 3, me.y, 2f) }, Open = open,
            ChaserDist = 3f, ChaserZone = 1.5f, PreferRetreat = preferRetreat, HasRetreat = true, RetreatTile = (me.x + 40, me.y), RetreatLabel = "기지 안쪽",
        };
    static List<(int x, int y)> Straight((int x, int y) me, int n) => Enumerable.Range(1, n).Select(i => (me.x + i, me.y)).ToList();
    static string Line(CombatFlightPlan p) => $"{p.Ok} {p.Kind} {p.Dest} {p.Label} {p.Final} {(p.Way == null ? "-" : string.Join(" ", p.Way))} | {p.Why}";

    public static void Run()
    {
        var P = CombatScriptParams.Default;
        Func<int, int, bool> field = (x, y) => Math.Abs(y) < 30 && x > -60 && x < 80;
        // ---------------------------------------------------------------- HF1 ready
        {
            var way = Straight((0, 0), 31);
            var old = In((0, 0), field); old.RetreatWay = way;
            var a = AICombatFlee.PlanFlight(old, P);
            int calls = 0;
            var b = AICombatFlee.PlanFlightHome(In((0, 0), field), P, AICombatFlee.HomeWayKind.Ready, way, null, () => { calls++; return (null, "x"); }, out bool exact);
            Program.Check(Line(a) == Line(b) && b.Kind == CombatFlightKind.Retreat && b.Label.Contains("30칸(마지막 다리)") && !b.HomeWait && !exact && calls == 0,
                $"HF1. ready: the plan = the old plan with the same way ({b.Kind} {b.Label}, cut at {P.FleeLegTiles}), no whole search");
        }
        // ---------------------------------------------------------------- HF2 not ready: the leg toward it / away, at once
        {
            int calls = 0;
            var b = AICombatFlee.PlanFlightHome(In((0, 0), field), P, AICombatFlee.HomeWayKind.Wait, null, "집 거리 지도 준비 중", () => { calls++; return (null, "x"); }, out bool exact);
            var s = AICombatFlee.PlanFlightHome(In((0, 0), field, false), P, AICombatFlee.HomeWayKind.Wait, null, "집 거리 지도 준비 중", () => { calls++; return (null, "x"); }, out bool exact2);
            Program.Check(b.Ok && b.Kind == CombatFlightKind.Toward && b.HomeWait && s.Ok && s.Kind == CombatFlightKind.Away && s.HomeWait && !exact && !exact2 && calls == 0 && b.Tried.Contains("집 거리 지도 준비 중"),
                $"HF2. not ready: the same call plans the leg toward the retreat point over known tiles ({b.Label}) — or the open tile away when the chaser is slower ({s.Label}) — HomeWait set, no whole search (calls {calls})");
        }
        // ---------------------------------------------------------------- HF3 not ready and no other leg: the old whole search
        {
            Func<int, int, bool> boxed = (x, y) => x == 0 && y == 0;   // nothing around is a known open tile (the plan's own reach)
            var way = Straight((0, 0), 12);
            var old = In((0, 0), boxed); old.RetreatWay = way;
            var a = AICombatFlee.PlanFlight(old, P);
            int calls = 0;
            var b = AICombatFlee.PlanFlightHome(In((0, 0), boxed), P, AICombatFlee.HomeWayKind.Wait, null, "집 거리 지도 준비 중", () => { calls++; return (way, null); }, out bool exact);
            var none = AICombatFlee.PlanFlightHome(In((0, 0), boxed), P, AICombatFlee.HomeWayKind.Wait, null, "집 거리 지도 준비 중", () => (null, "열린 아는 길 없음"), out bool exact2);
            var oldNone = In((0, 0), boxed); oldNone.RetreatFail = "열린 아는 길 없음";
            Program.Check(Line(a) == Line(b) && b.Kind == CombatFlightKind.Retreat && exact && calls == 1 && !b.HomeWait && exact2 && !none.Ok && Line(none) == Line(AICombatFlee.PlanFlight(oldNone, P)),
                "HF3. not ready and no leg toward it / away: the old whole search runs in the call and the plan is the old one (way: the retreat leg; none: the same 'cannot flee' why)");
        }
        // ---------------------------------------------------------------- HF4 unreachable
        {
            int calls = 0;
            var b = AICombatFlee.PlanFlightHome(In((0, 0), field), P, AICombatFlee.HomeWayKind.Unreachable, null, "열린 아는 길 없음", () => { calls++; return (null, "x"); }, out bool exact);
            var old = In((0, 0), field); old.RetreatFail = "열린 아는 길 없음";
            Program.Check(Line(b) == Line(AICombatFlee.PlanFlight(old, P)) && !b.HomeWait && !exact && calls == 0,
                $"HF4. unreachable: the old 'no open way' plan ({b.Kind}), no whole search");
        }
        // ---------------------------------------------------------------- HF5 a map on a grid = the forward search's way
        {
            var r = new Random(5);
            int scenes = 0, same = 0, retreat = 0, costDiff = 0;
            for (int k = 0; k < 80; k++)
            {
                int w = 70, h = 30; var c = new int[w, h];
                for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) c[x, y] = r.NextDouble() < 0.25 ? -1 : r.NextDouble() < 0.05 ? 2 : 1;
                Func<int, int, int> cost = (x, y) => x < 0 || y < 0 || x >= w || y >= h ? -1 : c[x, y];
                var me = (2, r.Next(h)); var rp = (w - 3, r.Next(h));
                c[me.Item1, me.Item2] = 1; c[rp.Item1, rp.Item2] = 1;
                var m = new AIHomeMap(cost); m.Begin(rp); while (!m.Step(4096)) { }
                var leg = new List<(int x, int y)>();
                var ans = m.Leg(me, P.FleeLegTiles + 1, leg, out int total, out _);
                var fp = AITunnelSearch.Find(me, rp, (int.MinValue, int.MinValue), (int.MaxValue, int.MaxValue), cost);
                if ((ans == AIHomeMap.Answer.Ready) != (fp != null)) { costDiff++; continue; }
                if (fp == null) continue;
                scenes++;
                if (fp.Sum(q => cost(q.x, q.y)) != total) costDiff++;
                Func<int, int, bool> open = (x, y) => cost(x, y) == 1;
                var fi = new CombatFlightIn { Start = me, MeX = me.Item1, MeY = me.Item2, Foes = new List<KeepAwayFoe> { new KeepAwayFoe(me.Item1 - 2, me.Item2, 1.5f) }, Open = open, ChaserDist = 2f, ChaserZone = 1.5f, PreferRetreat = true, HasRetreat = true, RetreatTile = rp, RetreatLabel = "기지 안쪽" };
                var oldIn = fi; oldIn.RetreatWay = fp;
                var a = AICombatFlee.PlanFlight(oldIn, P);
                var b = AICombatFlee.PlanFlightHome(fi, P, AICombatFlee.HomeWayKind.Ready, leg, null, null, out _);
                if (a.Kind == b.Kind && a.Label == b.Label) same++;
                if (b.Kind == CombatFlightKind.Retreat) retreat++;
            }
            Program.Check(costDiff == 0 && scenes > 30 && same >= scenes * 9 / 10,
                $"HF5. random 70x30 caves: {scenes} with a way home — the map's leg costs what the forward search's way costs ({costDiff} differ); the flight's plan of the same kind and label {same}/{scenes} (retreat legs {retreat}; the rest: an equal-cost way whose first tiles pass a zone differently)");
        }
        // ---------------------------------------------------------------- HF7 검수 3 M4: the last way still searched is a short wait
        {
            Func<int, int, bool> boxed = (x, y) => x == 0 && y == 0;   // no leg toward it / away: only the last way (exact)
            const string busy = "물러날 곳 쪽 길을 창 안에서 계산하는 중(전투 차선)";
            var wait = AICombatFlee.PlanFlightHome(In((0, 0), boxed), P, AICombatFlee.HomeWayKind.Wait, null, "집 거리 지도 준비 중", () => (null, busy), out bool ex1, () => true);
            var none = AICombatFlee.PlanFlightHome(In((0, 0), boxed), P, AICombatFlee.HomeWayKind.Wait, null, "집 거리 지도 준비 중", () => (null, "열린 길 없음"), out bool ex2, () => false);
            var done = AICombatFlee.PlanFlightHome(In((0, 0), boxed), P, AICombatFlee.HomeWayKind.Wait, null, "집 거리 지도 준비 중", () => (Straight((0, 0), 12), null), out bool ex3, () => false);
            var old = AICombatFlee.PlanFlightHome(In((0, 0), boxed), P, AICombatFlee.HomeWayKind.Wait, null, "집 거리 지도 준비 중", () => (null, busy), out bool ex4);
            var st = new CombatScriptState(1); st.BeginFight(1, 0f);
            st.LatchFleePending("① " + wait.Why, 10f, P);
            bool shortWait = !st.CannotFlee(10.1f) && st.FleePending(10.1f) && !st.CannotFlee(10f + P.FleePendingSeconds + 0.01f) && !st.FleePending(10f + P.FleePendingSeconds + 0.01f) && P.FleePendingSeconds <= 0.25f;
            st.LatchCannotFlee("① 열린 길 없음", 20f, P);
            bool longHold = st.CannotFlee(20f + 14f) && !st.FleePending(20.1f);
            string fl = Src("AICombatScriptSkill.Flee.cs"), sk = Src("AICombatScriptSkill.cs");
            int fcs = fl.IndexOf("internal static bool FleeCanStart(", StringComparison.Ordinal), pfs = fl.IndexOf("internal static CombatFlightPlan PlanFlight(", StringComparison.Ordinal);
            string canStart = fcs > 0 && pfs > fcs ? fl.Substring(fcs, pfs - fcs) : "";
            bool wired = canStart.IndexOf("if (plan.Pending)", StringComparison.Ordinal) > 0 && canStart.IndexOf("st.LatchFleePending(\"① \" + plan.Why, now, P);", StringComparison.Ordinal) > 0
                && canStart.IndexOf("if (plan.Pending)", StringComparison.Ordinal) < canStart.IndexOf("st.LatchCannotFlee(\"① \" + plan.Why, now, P,", StringComparison.Ordinal)
                && fl.Contains("if (!ft.Done) { lastWayPending = true; return (null, \"물러날 곳 쪽 길을 창 안에서 계산하는 중(전투 차선)\"); }") && fl.Contains("}, out bool exact, () => lastWayPending);")
                && fl.Contains("if (pending) _st.LatchFleePending(why, now, P); else _st.LatchCannotFlee(why, now, P,") && fl.Contains("_fPending = !plan.Ok && plan.Pending;")
                && fl.Contains("if (pending && table == CombatHandAnswer.None && _st.HasArm) fight = true;")
                && sk.Contains("if (_st.FleeRetry || _st.FleePending(now) || now < _st.MeleeMissHoldUntil) bin.NoStrike = true;")
                && sk.Contains("if (_st.FleePending(now))") && sk.Contains("_st.EngageClockPending = true;")
                && sk.Contains("if (fightOn) ResetFightOnClocks(now);")
                && sk.Contains("if (!_st.FleePending(now) && !_st.CannotFlee(now)) _st.LatchCannotFlee(_st.CannotFleeWhy, now, P,");
            Program.Check(!wait.Ok && wait.Pending && ex1 && !none.Ok && !none.Pending && ex2 && done.Ok && !done.Pending && ex3 && !old.Pending && ex4 && shortWait && longHold && wired,
                $"HF7 (검수 3 M4). the last way still searched on the combat lane: the plan is Pending (not 'no way': {wait.Why}), and 'cannot flee' holds {P.FleePendingSeconds:F2}s, not {P.CannotFleeHoldSeconds:F0}s — the leave is judged again then and takes the finished way; a real 'no way' still holds 15 s; the body dodges with no strike meanwhile and a non-health leave is not let go ({wired})");
        }
        // ---------------------------------------------------------------- HF6 wiring
        {
            string fl = Src("AICombatScriptSkill.Flee.cs"), cb = Src("AICombat.cs"), mod = Src("AIPlayerSpikeMod.cs"), ag = Src("AIAgents.cs"), tv = Src("AITravel.cs"), hp = Src("AIHomePath.cs"), pr = Src("AIBrain.Preparation.cs");
            int pf = fl.IndexOf("internal static CombatFlightPlan PlanFlight(", StringComparison.Ordinal), pfEnd = fl.IndexOf("private BodyInput Flee(", StringComparison.Ordinal);
            string planFlight = pf >= 0 && pfEnd > pf ? fl.Substring(pf, pfEnd - pf) : "";
            int ask = planFlight.IndexOf("AIHomePath.Ask(server, me, rp, P.FleeLegTiles + 1, mp, blocked)", StringComparison.Ordinal);
            // 모드성능 S5: the old walk-only search on the path worker (BeginBodyPlan, the combat share on the spot), no AITunnel.Plan left
            int lam = planFlight.IndexOf("AITunnel.BeginBodyPlan(server, player, mp, rp, walkOnly: true)", StringComparison.Ordinal);
            bool flight = ask > 0 && lam > ask && planFlight.Split("AITunnel.Plan(").Length == 1 && planFlight.Contains("AICombatFlee.PlanFlightHome(fi, P, hk, home.Way, home.Why, () =>")
                && fl.Contains("AIHomePath.ReadyFor(AIEdge.StandTile(server, sense.Me), _fHomeRp)) FleeUpgrade(") && fl.Contains("COMBAT-HOME fight=#") && fl.Contains("homeMs={_fHomeMs:F2} home=");
            int nl = cb.IndexOf("private bool NextLeg(", StringComparison.Ordinal), ol = cb.IndexOf("private bool OldLeg(", StringComparison.Ordinal);
            bool retreat = nl > 0 && ol > nl && cb.Substring(nl, ol - nl).Contains("AIHomePath.Ask(server, me, _point, legTiles + 1, pos, blocked)") && !cb.Substring(nl, ol - nl).Contains("AITunnel.Plan(")
                && cb.Contains("int legTiles = AIRetreatWaypoint.LegTiles;") && cb.Contains("var t = home.Way[math.min(home.Way.Count, legTiles) - 1];")
                && cb.Contains("wp = TunnelSkill.RangeEnd(this, $\"SKILL {Name}: {Key}\", server, player, new int2(t.x, t.y), blocked, out _);");
            int worker = mod.IndexOf("AIPathWorker.Frame(server)", StringComparison.Ordinal), members = mod.IndexOf("foreach (var a in AIAgent.All)\n        {\n            using (AIAgent.Enter(a))\n            {\n                long t0", StringComparison.Ordinal);
            bool frame = worker > 0 && members > worker && hp.Contains("AIBrain.PrepBorrow(frame, Lanes.Borrowed);") && pr.Contains("internal static void PrepBorrow(int frame, double ms) => _prepQueue.Borrow(frame, ms);")
                && ag.Contains("AIPathWorker.Window.LineAndReset(secs, AIHomePath.TailAndReset()") && tv.Contains("if (s.HomeChanges.Count < HomeChangesMax) s.HomeChanges.Add(key); else s.HomeOverflow = true;")
                && tv.Contains("s.HomeGen++;") && hp.Contains("AITravel.TakeHomeChanges(ref s.TravelGen, s.Changes)") && hp.Contains("AIHomeCost.Live(server, s.Reader, p, pos, blocked) >= 0");
            Program.Check(flight && retreat && frame,
                $"HF6. wiring: the flight asks the home map, the old whole search only inside the not-ready fallback, the upgrade once ready, COMBAT-REACT home= / COMBAT-HOME ({flight}); RetreatSkill's leg from the home map, path[29] (in range: fardest) ({retreat}); the path worker before the members' ticks, borrowing the prep share, the PATH line, the walk map's changes repaired, the leg checked live ({frame})");
        }
    }
}
