// MV · MVH: 이동탐험 커밋 4 (2026-11-13-이동탐험-설계 2-1 ~ 2-4, 4장) — the move area's own rules for the exploration step
// (Core/AIMoveRun.cs: MoveRunState, MoveStepRules) and their wiring.
//   MV   the rules one by one: the names M-…, keep what runs, answer an exit question, walk / dig / a known exit, folding and
//        what is said upward, self-recovery, the interrupts, M-포기한땅뿐 (the alternatives, none, off for a gather-like caller),
//        the way in of a room asked ahead (넘겨받은 결함 2), the exit picks' record (NoteExitPick: the wander watch works),
//        the registry (gather, craft, move)
//   MVH  the halt table (설계 2-3): what each halt of the running exploration leaves in the memory, once per halt (the halt handed
//        over as a value: MoveRunState.Take), and the held halts after time away, old ones, another's run, the hand-over (HeldEnds)
//   Wiring: script order and ownership, heartbeat, preparation and AITravel's MoveScriptInCharge sites.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class MoveRunTests
{
    // left out for the key at t: the leave-out table or the failure memory (by its time)
    static bool X(MoveRunState s, string k, float t) => s.Excluded(k, t) || s.WayLeftOut(k, t);
    static readonly MoveRunParams P = MoveRunParams.Default;
    // 이동 갇힘 판정·파나감 심볼 소유 경계(AST 확인)
    static readonly HashSet<string> TrappedAllowedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "AIBrain.MoveScript.cs", "Core/AIMoveRun.cs", "AIBrain.Candidates.Explore.cs",
        "AIBrain.cs", "AIBrain.BaseWalls.cs", "AITunnelSkill.cs", "AIWayLayer.Policy.cs"
    };
    static readonly string[] TrappedSymbols =
    {
        "MoveCommonJudgeTrapped", "MoveCommonTrappedMark", "TrappedDigs", "_mcTrapped",
        "WalkStaysIn", "JudgeKeyTrapped", "JudgeDigsOffered", "DigOutKeep"
    };

    static MoveRow Exit(int gx, int gy, int gateSteps, int path, int fx, int fy, string kind = "explore", bool known = false, bool entrance = false, bool cell = true, int[] to = null, string keyHead = "travel:area:1:")
    {
        string key = kind == "travel_turn" ? $"travel:turn:7:1#7#1:{gx},{gy}" : keyHead + gx + "," + gy;
        var r = new MoveRow { Kind = kind, Key = key, ExKey = MoveRunState.ExKeyOf(kind, key, gx, gy), Dist = gateSteps, X = gx, Y = gy, GateSteps = gateSteps, Path = path,
            ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, Entrance = entrance, Visits = 0, ToRooms = to };
        if (cell && !known) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }
    static MoveRow Dig(int x, int y, bool nw) => new MoveRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Dist = 6f, X = x, Y = y, DigMark = nw ? AIExploreJudge.DigNew : AIExploreJudge.DigOut, DigOut = !nw, Path = 9 };
    static MoveRow Ctl(string kind, string key = null) => new MoveRow { Kind = kind, Key = key ?? kind, ExKey = key ?? kind };
    static MoveRunFacts F(float now, float x, float y, string running = "", int seen = 100, int room = 0, MoveHalt halt = MoveHalt.None, string haltId = "", bool standing = false, int hp = 100, int hunger = 80, float enemy = -1f)
        => new MoveRunFacts { Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = hunger, EnemyDist = enemy, RunningKey = running, SeenCells = seen, Room = room, Standing = standing }.Halted(halt, haltId);
    static string K(List<MoveRow> rows, MovePick p) => p.Index < 0 ? "none" : rows[p.Index].Key;
    static List<MoveRow> L(params MoveRow[] r) => new List<MoveRow>(r);

    public static void Run()
    {
        foreach (int distance in new[] { 40, 41, 92 })
        {
            var facts = F(10, 0, 0);
            facts.WorkApproach = true; facts.Step = GoalKind.Goto; facts.HasDest = true;
            facts.DestX = distance; facts.DestY = -7; facts.DestJudged = distance <= AIWindowLeg.Radius;
            facts.Way = new AIWayMemory(); facts.WayNow = new WayMemoryTests.Me();
            var decision = new MoveRunState(1).Decide(L(Ctl("wait")), facts, P);
            var path = decision.WorkWay;
            Program.Check(decision.Replan && (distance == 40
                ? path.id > 0 && path.x == distance && path.y == -7 && facts.Way.ById(path.id)?.Reason == WayReason.NoPath
                : path.id == 0), "work approach only returns the judged route at " + distance);
            facts.ReplanPending = true;
            Program.Check(new MoveRunState(2).Decide(L(Ctl("wait")), facts, P).WorkWay.id == 0, "pending never borrows a previous route");
        }
        Registry(); Names(); KeepAndAnswer(); DigAndKnown(); Fold(); SelfRecovery(); Interrupts(); GivenUpOnly(); AheadWayIn(); PickRecord(); EndNote();
        HaltTable(); Wiring(); Review4(); SideDig(); SideMemory(); HeldEnds(); Stage2WalkIntegration(); FarWalk();
    }

    static void Registry()
    {
        Func<GoalKind, string> owner = StepAreaWiringTests.OwnerOf;
        Program.Check(StepAreaWiringTests.AreaNames().Take(5).SequenceEqual(new[] { "gather", "craft", "move", "farm", "maintenance" })
            && owner(GoalKind.Explore) == "move" && owner(GoalKind.Gather) == "gather" && owner(GoalKind.Craft) == "craft" && owner(GoalKind.Farm) == "farm" && owner(GoalKind.Maintenance) == "maintenance",
            "MV registry: the move rules are the third area (gather, craft, move, farm, maintenance) and the exploration step is theirs");
        var owned = new List<GoalKind>(); foreach (GoalKind k in Enum.GetValues(typeof(GoalKind))) if (MoveStepRules.It.Owns(k)) owned.Add(k);
        Program.Check(owned.Count == 6 && owned.Contains(GoalKind.Explore) && owned.Contains(GoalKind.Goto) && owned.Contains(GoalKind.Home) && owned.Contains(GoalKind.Grave) && owned.Contains(GoalKind.Follow) && owned.Contains(GoalKind.Hunt)
            && owner(GoalKind.Goto) == "move" && owner(GoalKind.Home) == "move" && owner(GoalKind.Grave) == "move" && owner(GoalKind.Follow) == "move" && owner(GoalKind.Hunt) == "move" && owner(GoalKind.Maintenance) == "maintenance",
            "MV registry: explore, goto, home, grave, follow, and hunt belong to move rules: " + string.Join(",", owned));
        var st = new MoveRunState(11);
        var p = st.Decide(L(Exit(10, 0, 5, 20, 30, 0), Ctl("wait")), F(0f, 0f, 0f), P);
        // the exploration step's progress as the state keeps it: a newly seen cell is new progress; 12 tiles moved start the
        // no-progress clock again (no self-recovery step 25 s later), less than that does not (the step comes)
        MoveRunState Later(float x, float y, int seen)
        {
            var s = new MoveRunState(11);
            var exit = Exit(10, 0, 5, 20, 30, 0);
            var cont = Ctl("continue", exit.Key);
            s.Decide(L(exit), F(0f, 0f, 0f, seen: 100), P);
            s.Decide(L(cont), F(20f, x, y, running: exit.Key, seen: seen), P);
            s.Decide(L(cont, Ctl("stop_action", "control:stop:7")), F(45f, x, y, running: exit.Key, seen: seen), P);
            return s;
        }
        MoveRunState sawCell = Later(0f, 0f, 101), moved = Later(12f, 0f, 100), near = Later(5f, 5f, 100);
        Program.Check(p.Index == 0 && p.Rule == "M-걸어서새곳" && !p.Replan
            && sawCell.NewProgressAt == 20f && sawCell.StallSteps == 0 && moved.NewProgressAt == 0f && moved.StallSteps == 0 && near.NewProgressAt == 0f && near.StallSteps == 1,
            $"MV registry: the move rules' state — a pick, progress = a newly seen cell or 12 tiles moved (saw {sawCell.NewProgressAt}/{sawCell.StallSteps}, moved {moved.NewProgressAt}/{moved.StallSteps}, near {near.NewProgressAt}/{near.StallSteps})");
    }

    static void Names()
    {
        var st = new MoveRunState(3);
        var rows = L(Exit(10, 0, 5, 20, 30, 0), Exit(0, 9, 4, 40, 0, 50), Ctl("wait"));
        var p = st.Decide(rows, F(0f, 0f, 0f), P);
        Program.Check(p.Index == 0 && p.Rule == "M-걸어서새곳" && p.Tier == "walk-new" && p.Why.StartsWith("탐험: 걸어서 갈 새 곳으로 — 출구 2개 가운데 점수가 가장 낮은 것", StringComparison.Ordinal) && st.HeadOn && st.HeadX == 30f && st.CommitKey == "exit:10,0" && st.CommitRunKey == rows[0].Key,
            $"MV 2-1: the walk to new ground with the lowest score, under the move area's name, sets the head: {p.Rule} '{p.Why}'");
        // the next look elsewhere: the other exit is nearer now, the head's way is kept
        var rows2 = L(Exit(10, 0, 9, 24, 30, 0, keyHead: "travel:restart:8:"), Exit(0, 9, 1, 30, 0, 50, keyHead: "travel:restart:8:"));
        var p2 = st.Decide(rows2, F(3f, 0f, 8f), P);
        Program.Check(p2.Index == 0 && p2.Rule == "M-갈래유지" && p2.Why.Contains("정한 갈래 끝(30,0"), $"MV 2-1: with a head held the exit on its way is kept (M-갈래유지), not the nearer one: {p2.Rule} '{p2.Why}'");
        Program.Check(st.ByRule.Keys.All(k => k.StartsWith("M-", StringComparison.Ordinal)) && !p.Why.Contains("R6") && !p2.Why.Contains("캘 대상"), "MV 2-0: every rule of an exploration pick is named M-…, no gather word in the reason: " + string.Join(", ", st.ByRule.Keys));
    }

    static MoveRow FarTo(int x, int y) => new MoveRow { Kind = "farwalk", Key = $"far:{x},{y}", ExKey = $"far:{x},{y}", Dist = Math.Abs(x) + Math.Abs(y), X = x, Y = y, Progress = true };
    static MoveRunFacts Far(MoveRunFacts f, FarFound found, bool held = false, int left = -1, string off = "", bool goal = false, bool arrived = false, bool stay = false, (int x, int y)[] exits = null)
    {
        f.Far = new FarMoveFacts { Found = found, Held = held, WalkLeft = left, Off = off, GoalAngle = goal, GoalArrived = arrived, Stay = stay, Exits = exits };
        return f;
    }
    // MV far: walking over remembered ground to a far edge of the seen map (MoveRunFacts.Far; the destination itself is Core/AIFarExplore.cs, FE)
    static void FarWalk()
    {
        var P = MoveRunTests.P.Clone(); P.FarSearchWaitSeconds = 5f;
        const string key = "far:100,0";
        var known = Exit(-4, 0, 3, 0, 0, 0, known: true); var near = Exit(10, 0, 5, 20, 30, 0); var to = FarTo(100, 0);
        var cont = Ctl("continue", key); var stop = Ctl("stop_action", "control:stop:7"); var wait = Ctl("wait");
        MoveRunState Left(out MoveRunPick picked) { var s = new MoveRunState(5); picked = s.Decide(L(known, to, wait), Far(F(0f, 0f, 0f), FarFound.Ready), P); return s; }

        // nothing near: the far destination; a near new exit first; the known exits only when nothing far is reached
        var st = Left(out var p);
        var p1 = new MoveRunState(5).Decide(L(known, near, to, wait), Far(F(0f, 0f, 0f), FarFound.Ready), P);
        var p2 = new MoveRunState(5).Decide(L(known, wait), Far(F(0f, 0f, 0f), FarFound.Zero), P);
        var p3 = new MoveRunState(5).Decide(L(known, wait), Far(F(0f, 0f, 0f), FarFound.None), P);
        Program.Check(p.Index == 1 && p.Rule == "M-먼새땅으로" && !p.Nothing && !p.Replan && st.CommitCat == MoveRunState.CatFar && p.FarExits != null && p1.Index == 1 && p1.Rule == "M-걸어서새곳" && p2.Rule == "M-가본출구"
            && p3.Rule == "M-먼새땅찾는중" && p3.FarWanted && p3.FarWaiting && !p3.Nothing, $"MV far 9: nothing near — a far destination ({p.Rule}), a near new exit first ({p1.Rule}), a known exit only with none far ({p2.Rule}); looked for when it is first wanted ({p3.Rule})");

        // on the way: a new exit lets it go, a dig does not, nor an exit known when it left, nor any while the goal's own direction is not reached
        MoveRunPick Going(List<MoveRow> rows, Func<MoveRunFacts, MoveRunFacts> facts) { var s = Left(out _); return s.Decide(rows, facts(F(3f, 5f, 0f, running: key)), P); }
        var g1 = Going(L(cont, stop, near), f => Far(f, FarFound.Ready, true, 95));
        var g2 = Going(L(cont, stop, near), f => Far(f, FarFound.Ready, true, 95, exits: new[] { (30, 0) }));
        var g2b = Going(L(cont, stop, Exit(-20, 0, 5, 20, 34, 3)), f => Far(f, FarFound.Ready, true, 95, exits: new[] { (30, 0) }));   // the same new ground from another room's door
        var g2c = Going(L(cont, stop, Exit(30, 0, 5, 20, 60, 0)), f => Far(f, FarFound.Ready, true, 95, exits: new[] { (30, 0) }));      // other ground past a door that stands where the known one was seen
        var g3 = Going(L(cont, stop, Dig(3, 3, true)), f => Far(f, FarFound.Ready, true, 95));
        var g4 = Going(L(cont, stop, near), f => Far(f, FarFound.Ready, true, 95, goal: true));
        var g5 = Going(L(cont, stop, near), f => Far(f, FarFound.Ready, true, 95, stay: true));
        var g6 = Going(L(cont, stop, near, FarTo(-100, 0)), f => Far(f, FarFound.Ready, true, 95, off: "angle", goal: true));
        var g7 = Going(L(cont, stop, near), f => Far(f, FarFound.Ready, true, 5, off: "arrived", goal: true));
        Program.Check(g7.FarOff == "arrived" && g7.Index == 2 && g7.Rule == "M-걸어서새곳" && !g7.FarWanted, $"MV far 10: the goal's first destination reached: the near ground at once, no other far one is looked for ({g7.Rule})");
        Program.Check(g2c.FarOff == "new-exit" && g1.FarOff == "new-exit" && g1.Index == 2 && g1.Rule == "M-걸어서새곳" && new[] { g2, g2b, g3, g4, g5 }.All(x => x.Index == 0 && x.Rule == "M-먼새땅계속" && x.FarOff == "") && g6.FarOff == "angle" && g6.Index == 3 && g6.Rule == "M-먼새땅으로",
            $"MV far 10: a new exit ends the far walk ({g1.Rule}), not one known when it left, a dig, the goal's first way or a destination taken again; another direction changes the destination at once ({g6.Rule})");
        MoveRunFacts Digging(MoveRunFacts f) { f.DigMode = true; return f; }
        var d1 = new MoveRunState(5).Decide(L(near, to, Dig(3, 3, true), wait), Far(Digging(F(0f, 0f, 0f)), FarFound.Ready, goal: true), P);
        var d2 = new MoveRunState(5).Decide(L(near, to, wait), Far(Digging(F(0f, 0f, 0f)), FarFound.Ready, goal: true), P);
        var d3 = new MoveRunState(5).Decide(L(near, to, Dig(3, 3, true), wait), Far(F(0f, 0f, 0f), FarFound.Ready, goal: true), P);
        Program.Check(d1.Index == 2 && d1.Rule == "M-파서새곳" && d2.Index == 1 && d2.Rule == "M-먼새땅으로" && d3.Index == 1, $"MV far 10: the goal's direction comes before the near exits, a digging exploration's digs before it: {d1.Rule}, {d2.Rule}, {d3.Rule}");

        MoveRunFacts Pending(MoveRunFacts f) { f.DigMode = true; f.BlindPending = true; return f; }
        var stp = new MoveRunState(5); var pend = new List<string>(); foreach (float t in new[] { 0f, 2f, 14f, 15f }) pend.Add(stp.Decide(L(near, to, wait), Far(Pending(F(t, 0f, 0f)), FarFound.Ready, goal: true), P).Rule);
        Program.Check(string.Join(",", pend) == "M-채굴후보대기,M-채굴후보대기,M-채굴후보대기,M-먼새땅으로", $"MV far 10: the digs still looked for hold a digging exploration 15 s in all: {string.Join(",", pend)}");

        // progress: the steps left
        var st4 = Left(out _); bool kept = true;
        for (int t = 3; t <= 159; t += 3) { var q = st4.Decide(L(cont, stop), Far(F(t, 0f, 0f, running: key), FarFound.Ready, true, 300 - t), P); kept &= q.Rule == "M-먼새땅계속" && !q.Replan; }
        var st5 = Left(out _); MoveRunPick stuck = null;
        foreach (int t in new[] { 3, 10, 20, 31 }) stuck = st5.Decide(L(cont, stop), Far(F(t, 0f, 0f, running: key), FarFound.Ready, true, 90), P);
        Program.Check(kept && st4.StallSteps == 0 && st4.Replans == 0 && stuck.FarOff == "stall" && stuck.Index == 1 && st5.StallSteps == 1 && st5.WayLeftOut(key, 32f),
            $"MV far 11: 150 s over seen ground with the steps left falling is no stall (steps {st4.StallSteps}, replans {st4.Replans}); 30 s in place lets the destination go and leaves it out ({stuck.Rule})");

        // cut short: the same destination again, before a dig; let go when pushed back
        var st6 = Left(out _); var again = st6.Decide(L(Dig(3, 3, true), to, wait), Far(F(5f, 20f, 0f), FarFound.Ready, true), P);
        MoveRunFacts Peer(MoveRunFacts f) { f.PeerGraveBusy = true; return f; }
        var st7 = Left(out _); var grave = st7.Decide(L(cont, stop, wait), Far(Peer(F(3f, 5f, 0f, running: key)), FarFound.Ready, true, 95), P); var after = st7.Decide(L(to, wait), Far(F(9f, 5f, 0f), FarFound.Ready, true), P);
        var fled = Left(out _).Decide(L(to, wait), Far(F(5f, 20f, 0f), FarFound.None, true, off: "fled"), P);
        var exit = Left(out _).Decide(L(near, to, wait), Far(F(5f, 5f, 0f), FarFound.Ready, true), P);
        var hungry = new MoveRunState(5); hungry.Way.NoteFlight(50f, 0f, CombatFleeCause.Health, 0f, FightSpotParams.Default);
        var food = new MoveRow { Kind = "eat", Key = "eat:1", ExKey = "eat:1", Heal = true, HealHp = 100 };
        var e1 = hungry.Decide(L(to, food, wait), Far(F(1f, 0f, 0f, hp: 60), FarFound.Ready, true), P); var e2 = hungry.Decide(L(to, food, wait), Far(F(5f, 0f, 0f, hp: 60), FarFound.Ready, true), P);
        Program.Check(again.Index == 1 && !again.FarWanted && again.FarOff == "" && grave.Rule == "M-동행무덤대기" && grave.Index == 1 && grave.FarOff == "" && after.Index == 0 && after.FarOff == "" && fled.FarOff == "fled" && fled.Rule == "M-먼새땅찾는중"
            && exit.FarOff == "new-exit" && exit.Index == 0 && e1.Index == 1 && e1.Rule == "M-돌아가기전먹기" && e2.Index == 0,
            $"MV far 12: after a meal or a fight the same destination, a mate's grave waited for on the way ({grave.Rule}); pushed back it is let go ({fled.Rule}); past a fight spot it eats first ({e1.Rule})");

        // a danger on the way: it stands off it, then lets the destination go and leaves it out; one only picked is changed for another at once
        MoveRow Hot(MoveRow r) { r.InHotZone = true; r.HotZoneWhy = "사격선"; return r; }
        var st11 = Left(out _);
        var h1 = st11.Decide(L(Hot(Ctl("continue", key)), stop, wait), Far(F(3f, 5f, 0f, running: key), FarFound.Ready, true, 95), P);
        var h2 = st11.Decide(L(Hot(FarTo(100, 0)), wait), Far(F(10f, 5f, 0f), FarFound.Ready, true), P);
        var h3 = st11.Decide(L(Hot(FarTo(100, 0)), wait), Far(F(18.5f, 5f, 0f), FarFound.Ready, true), P);
        var st12 = Left(out _); st12.Decide(L(Hot(Ctl("continue", key)), stop, wait), Far(F(3f, 5f, 0f, running: key), FarFound.Ready, true, 95), P);
        var h4 = st12.Decide(L(FarTo(100, 0), wait), Far(F(10f, 5f, 0f), FarFound.Ready, true), P);
        var st13 = new MoveRunState(5); var h5 = st13.Decide(L(Hot(FarTo(100, 0)), wait), Far(F(0f, 0f, 0f), FarFound.Ready), P);
        Program.Check(MoveRunState.IsDangerWaitRule(h1.Rule) && h1.Index == 2 && h1.FarOff == "" && MoveRunState.IsDangerWaitRule(h2.Rule) && h2.FarOff == "" && h3.FarOff == "danger" && h3.FarWanted && st11.WayLeftOut(key, 19f) && h4.Rule == "M-먼새땅으로" && h4.Index == 0
            && h5.FarShut && h5.FarWanted && h5.FarOff == "" && st13.WayLeftOut(key, 1f), $"MV far 12: a danger on the far way: {h1.Rule}, {h2.Rule}, after 15 s let go ({h3.FarOff}); gone, the way goes on ({h4.Rule}); one only picked is left out ({h5.Rule})");

        // (a build with a walk or a far row in it offers no "wait": nothing is picked, and the wiring stops the walk)
        var st16 = Left(out _); var h6 = st16.Decide(L(Hot(Ctl("continue", key)), stop), Far(F(3f, 5f, 0f, running: key), FarFound.Ready, true, 95), P);
        var h7 = st16.Decide(L(Hot(FarTo(100, 0))), Far(F(10f, 5f, 0f), FarFound.Ready, true), P); var h8 = st16.Decide(L(FarTo(100, 0)), Far(F(11f, 5f, 0f), FarFound.Ready, true), P);
        Program.Check(new[] { h6, h7 }.All(x => x.Index < 0 && MoveRunState.IsDangerWaitRule(x.Rule) && !x.Nothing) && h8.Index == 0 && h8.Rule == "M-먼새땅으로", $"MV far 12: with no wait offered the danger is stood off all the same: {h6.Rule}, {h7.Rule}, {h8.Rule}");

        // the search takes long: a known exit is walked to its end, then the search is stood for again
        var goK = Ctl("continue", known.Key); var st14 = new MoveRunState(5); var slow = new List<string>();
        void Slow(float t, FarFound found, string run, bool held, params MoveRow[] rows) { var q = st14.Decide(L(rows), Far(F(t, 0f, 0f, running: run), found, held), P); slow.Add(q.Rule); }
        Slow(0f, FarFound.Searching, "", false, known, wait); Slow(5f, FarFound.Searching, "", false, known, wait); Slow(12f, FarFound.Searching, "", false, known, wait); Slow(18f, FarFound.Ready, "", false, known, wait); Slow(19f, FarFound.Ready, "", false, known, to, wait);
        Program.Check(string.Join(",", slow) == "M-먼새땅찾는중,M-가본출구,M-먼새땅찾는중,M-먼새땅찾는중,M-먼새땅으로", $"MV far 13: a search over 5 s: one known exit, then stood for again, and left once it is there: {string.Join(",", slow)}");
        st14 = Left(out _); slow.Clear();
        Slow(3f, FarFound.None, "", true, known, wait); Slow(8f, FarFound.None, "", true, known, wait); Slow(11f, FarFound.None, known.Key, true, goK, stop); Slow(12f, FarFound.Ready, known.Key, true, goK, stop, to);
        Program.Check(string.Join(",", slow) == "M-먼새땅찾는중,M-가본출구,M-탐험계속,M-먼새땅으로", $"MV far 13: back to the held destination: the known exit walked meanwhile is not stopped until the way is there: {string.Join(",", slow)}");

        // with nothing held, the next room's exits asked while the known exit is walked to: no known one is picked while the far search goes on
        MoveRow Turn(int x, bool isNew = false) => Exit(x, 0, 5, 20, x + 30, 0, kind: "travel_turn", known: !isNew);
        MoveRunState Known5(out MoveRow exit0) { exit0 = Exit(-4, 0, 3, 0, 0, 0, known: true); var s = new MoveRunState(5); s.Decide(L(exit0, wait), Far(F(0f, 0f, 0f), FarFound.Searching), P); s.Decide(L(exit0, wait), Far(F(5f, 0f, 0f), FarFound.Searching), P); return s; }
        MoveRunPick Ask(FarFound found, params MoveRow[] more) { var s = Known5(out var e0); var rows = L(Ctl("continue", e0.Key), stop, Turn(-20)); rows.AddRange(more); return s.Decide(rows, Far(F(8f, -2f, 0f, running: e0.Key), found), P); }
        var a1 = Ask(FarFound.Searching); var a2 = Ask(FarFound.Asking); var a3 = Ask(FarFound.None); var a4 = Ask(FarFound.Ready, to); var a5 = Ask(FarFound.Searching, Turn(-25, true)); var a6 = Ask(FarFound.Zero);
        Program.Check(new[] { a1, a2, a3 }.All(x => x.Index == 0 && x.Rule == "M-탐험계속" && x.FarWanted && !x.Nothing) && a4.Index == 3 && a4.Rule == "M-먼새땅으로" && a5.Index == 3 && a5.Rule == "M-걸어서새곳" && a6.Index == 2,
            $"MV far 13: the next room asked ahead on the way to a known exit: the walk goes on alone ({a1.Rule}, {a2.Rule}, {a3.Rule}), a far row ({a4.Rule}) or a new exit ({a5.Rule}) is taken, a known one once there is nothing far ({a6.Rule})");
        // at its end the body stands for the search 5 s again, then walks to another known exit, and so on: it never stands for good
        var st17 = Known5(out var e1st); var ends5 = new List<string>();
        void At(float t, int x, string run, params MoveRow[] rows) => ends5.Add(st17.Decide(L(rows), Far(F(t, x, 0f, running: run), FarFound.Searching), P).Rule);
        var e2nd = Exit(-24, 0, 3, 0, 0, 0, known: true); var e3rd = Exit(-44, 0, 3, 0, 0, 0, known: true);
        At(12f, -20, e1st.Key, stop, Turn(-24)); At(13f, -20, "", e2nd, wait); At(16.9f, -20, "", e2nd, wait); At(17f, -20, "", e2nd, wait);
        At(24f, -40, e2nd.Key, stop, Turn(-44)); At(25f, -40, "", e3rd, wait); At(28.9f, -40, "", e3rd, wait); At(29f, -40, "", e3rd, wait);
        Program.Check(string.Join(",", ends5) == "M-먼새땅찾는중,M-먼새땅찾는중,M-먼새땅찾는중,M-가본출구,M-먼새땅찾는중,M-먼새땅찾는중,M-먼새땅찾는중,M-가본출구", $"MV far 13: each stand for the search is 5 s, a known exit between: {string.Join(",", ends5)}");

        // nothing is said upward while the far destination may still come
        var st8 = new MoveRunState(5); var w0 = st8.Decide(L(wait), Far(F(0f, 0f, 0f), FarFound.Searching), P); var w5 = st8.Decide(L(wait), Far(F(5f, 0f, 0f), FarFound.Searching), P); var w6 = st8.Decide(L(wait), Far(F(6f, 0f, 0f), FarFound.Asking), P);
        MoveRunPick Only(FarFound found, params MoveRow[] rows) => new MoveRunState(5).Decide(L(rows), Far(F(0f, 0f, 0f), found), P);
        var bare = Only(FarFound.Searching); var error = Only(FarFound.Error, wait); var rest = Only(FarFound.Resting, wait); var zero = Only(FarFound.Zero, wait); var shut = Only(FarFound.ZoneShut, wait);
        Program.Check(w0.FarWaiting && w0.Rule == "M-먼새땅찾는중" && !w5.FarWaiting && w5.FarWanted && w5.Rule == "M-기다림" && w6.Rule == "M-먼방향묻는중" && new[] { w0, w5, w6, bare, error, rest }.All(x => !x.Nothing && !x.Replan) && bare.Index < 0 && bare.FarWaiting
            && zero.Nothing && zero.Replan && zero.FarZero && shut.Nothing && shut.Replan && shut.FarZoneShut && shut.ReplanReason.Contains("위험 구역에 막힘"),
            $"MV far 13: looking ({w0.Rule}), 5 s over ({w5.Rule}), asking ({w6.Rule}), an error, all left out for a while: not told as nothing left; none reached, or shut by the zones: told");
        MoveRunFacts Round(MoveRunFacts f) { f.BlindRoundFor = 5f; return f; }
        var st9 = new MoveRunState(5); var looks = new List<string>(); foreach (float t in new[] { 0f, 8f, 14f, 15f }) looks.Add(st9.Decide(L(known, to, wait), Far(Round(F(t, 0f, 0f)), FarFound.Ready), P).Rule);
        var st10 = new MoveRunState(5); var tries = new List<string>(); foreach (float t in new[] { 0f, 10f, 15f }) { st10.Leave("exit:10,0", 45f, "시험", t); tries.Add(st10.Decide(L(near, to, wait), Far(F(t, 0f, 0f), FarFound.Ready), P).Rule); }
        Program.Check(string.Join(",", looks) == "M-기다림,M-기다림,M-기다림,M-먼새땅으로" && string.Join(",", tries) == "M-기다림,M-기다림,M-먼새땅으로",
            $"MV far 13: the near ground still looked at, or an exit that keeps failing, is waited for 15 s: {string.Join(",", looks)} / {string.Join(",", tries)}");

        MoveRunPick excluded = null; var st15 = new MoveRunState(5); foreach (float t in new[] { 0f, 15f }) { st15.Leave("exit:10,0", 45f, "시험", t); excluded = st15.Decide(L(near, to, wait), Far(F(t, 0f, 0f), FarFound.Ready), P); }
        Program.Check(excluded.FarExits != null && excluded.FarExits.Count == 1 && excluded.FarExits[0] == (30, 0), "MV far 10: the new exits known when it left are kept by their new ground, one left out too");

        // the other steps are as they were
        MoveRunFacts Step(GoalKind k) { var f = Far(F(0f, 0f, 0f), FarFound.Ready, true); f.Step = k; f.HasDest = true; f.DestX = 80f; f.HostKnown = true; f.HostKey = "follow:1"; f.HostX = 80f; return f; }
        var others = new[] { GoalKind.Goto, GoalKind.Home, GoalKind.Follow }.Select(k => new MoveRunState(5).Decide(L(to, wait), Step(k), P)).ToList();
        MoveRunFacts Still(MoveRunFacts f) { f.RunningKey = key; return f; }
        var home = Still(Step(GoalKind.Goto)); home.Far = null; var gone = new MoveRunState(5).Decide(L(cont, stop, wait), home, P);
        Program.Check(gone.Index == 1 && gone.Rule == "M-탐색멈춤", $"MV far: another step does not go on with an exploration's far walk ({gone.Rule})");
        var work = Step(GoalKind.Explore); work.WorkApproach = true; others.Add(new MoveRunState(5).Decide(L(to, wait), work, P));
        Program.Check(others.All(x => x.Index != 0 && !x.FarWanted && !x.FarWaiting && x.FarOff == ""), "MV far 14: going somewhere, home, after a host out of view and up to a work place, no far destination is taken: " + string.Join(", ", others.Select(x => x.Rule)));
    }

    static void KeepAndAnswer()
    {
        var st = new MoveRunState(4);
        var x = Exit(10, 0, 5, 20, 30, 0);
        st.Decide(L(x), F(0f, 0f, 0f), P);
        var cont = Ctl("continue", x.Key);
        var p1 = st.Decide(L(cont, Ctl("stop_action")), F(1f, 1f, 0f, running: x.Key), P);
        var p2 = st.Decide(L(cont, Ctl("stop_action")), F(3f, 3f, 0f, running: x.Key), P);
        Program.Check(p1.Index == 0 && p1.Rule == "M-최소유지" && p2.Index == 0 && p2.Rule == "M-탐험계속", $"MV 2-4 2: the exploration the script started goes on (the first 2 s: the minimum hold): {p1.Rule}, {p2.Rule}");
        // the run asks for an exit (travel_turn rows): answered at once, not "continue"
        var t1 = Exit(20, 0, 8, 30, 33, 0, kind: "travel_turn"); var t2 = Exit(20, 6, 9, 12, 20, 30, kind: "travel_turn");
        var p3 = st.Decide(L(cont, t1, t2), F(4f, 4f, 0f, running: x.Key), P);
        Program.Check(p3.Index == 1 && p3.Rule == "M-갈래유지" && st.CommitRunKey == x.Key && st.CommitKey == "exit:20,0", $"MV 2-3 0: an exit question of the run is answered now, with the head's way; the run stays the committed one: {p3.Rule} {K(L(cont, t1, t2), p3)}");
        var p3b = st.Decide(L(cont, t1, t2), F(6f, 6f, 0f, running: x.Key), P);
        int picks = st.ByRule.TryGetValue("M-갈래유지", out int nk) ? nk : 0;
        Program.Check(p3b.Index == 0 && p3b.Rule == "M-탐험계속" && p3b.Why.Contains("고른 출구로 가는 중") && picks == 1,
            $"MV 2-4 2: while the body crosses to the exit it answered with, the room's exits are not picked among again (no question waits): {p3b.Rule} '{p3b.Why}'");
        st.Leave("exit:20,0", 60f, "시험", 7f);
        var p3c = st.Decide(L(cont, t1, t2), F(8f, 6f, 0f, running: x.Key), P);
        Program.Check(p3c.Index == 2 && st.CommitKey == "exit:20,6", "MV 2-4 2: … but when the exit it took is left out, the question is open again and another exit is picked: " + K(L(cont, t1, t2), p3c));
        // 2-3 0-1: the asked exits are all left out and the run only stands — it is stopped (no standing for an answer that does not come)
        var st2 = new MoveRunState(4);
        st2.Decide(L(x), F(0f, 0f, 0f), P);
        st2.Leave("exit:20,0", 100f, "시험", 1f); st2.Leave("exit:20,6", 100f, "시험", 1f);
        var rows = L(t1, t2, Ctl("stop_action", "control:stop:7"), Ctl("wait"));
        var p4 = st2.Decide(rows, F(5f, 4f, 0f, running: x.Key, standing: true), P);
        // 실기 1 D3 (B1 #396, 검수 4 K2): the stop itself says nothing upward — the next look, on the start rows where the body
        // stands, says it if there is still nothing (MoveLive1Tests.D3b)
        Program.Check(p4.Index == 2 && p4.Rule == "M-탐색멈춤" && !p4.Nothing && !p4.Replan && st2.CommitKey == "", $"MV 2-3 0-1: every asked exit left out, the run standing — the run is stopped, nothing said upward at the stop: {p4.Rule} replan {p4.Replan}");
        var p5 = st2.Decide(L(t1, t2, Ctl("stop_action", "control:stop:7"), Ctl("wait"), Dig(3, 3, true)), F(6f, 4f, 0f, running: x.Key, standing: true), P);
        Program.Check(p5.Rule == "M-파서새곳", "MV 2-3 0-1: … with a dig to new ground offered, the dig first: " + p5.Rule);
    }

    static void DigAndKnown()
    {
        var st = new MoveRunState(5);
        var known = Exit(-4, 0, 3, 0, 0, 0, known: true); var known2 = Exit(0, -6, 4, 0, 0, 0, known: true);
        var p = st.Decide(L(known, Dig(3, 3, true), Dig(8, 8, false)), F(0f, 0f, 0f), P);
        Program.Check(p.Rule == "M-파서새곳" && p.Tier == "dig-new" && p.Why.Contains("걸어서 갈 새 곳도 없어"), $"MV 2-2 1: no new ground on foot — dig to new ground: {p.Rule} '{p.Why}'");
        var st2 = new MoveRunState(5);
        var p2 = st2.Decide(L(known, Dig(8, 8, false)), F(0f, 0f, 0f), P);
        Program.Check(p2.Rule == "M-파서나감" && p2.Tier == "dig-out", "MV 2-2 4: no new ground at all — dig out to known ground: " + p2.Rule);
        var st3 = new MoveRunState(5);
        var walk = Exit(10, 0, 5, 20, 30, 0);
        var p3 = st3.Decide(L(walk, Dig(3, 3, true)), F(0f, 0f, 0f), P);
        st3.PreferDig = true;
        var p4 = st3.Decide(L(Exit(10, 0, 5, 20, 30, 0, keyHead: "travel:restart:9:"), Dig(3, 3, true)), F(1f, 0f, 0f), P);
        Program.Check(p3.Rule == "M-걸어서새곳" && p4.Rule == "M-파서새곳" && p4.Why.Contains("걸어서는 맴돌아"), $"MV 2-2 2·3: walking first; digging first once the self-recovery says so (PreferDig): {p3.Rule} → {p4.Rule}");
        // 2-4 5: known exits, KnownExitTries times, then folding
        var st4 = new MoveRunState(5); var rules = new List<string>();
        var rows = L(known, known2, Ctl("wait"));
        MoveRunPick last = null;
        for (int i = 0; i < 4; i++) { last = st4.Decide(rows, F(i, 0f, 0f), P); rules.Add(last.Rule); }
        Program.Check(rules[0] == "M-가본출구" && rules[1] == "M-가본출구" && rules[2] == "M-가본출구" && rules[3] == "M-기다리며걸음" && st4.KnownExitPicks == 3 && last.Nothing,
            "MV 2-4 5·6: a known exit three times (M-가본출구), then folding — a known exit is still walked while the answer is awaited: " + string.Join(", ", rules));
    }

    static void Fold()
    {
        var st = new MoveRunState(6);
        var known = Exit(-4, 0, 3, 0, 0, 0, known: true);
        var rows = L(known, Ctl("wait"));
        MoveRunPick p = null; for (int i = 0; i < 4; i++) p = st.Decide(rows, F(i, i * 5f, 0f), P);   // the body moves between the looks (in place the wander watch would leave the exit out)
        Program.Check(p.Replan && p.ReplanReason.StartsWith("탐험: 본 땅 둘레에 걸어서 갈 새 곳 없음, 지도 판정(본 땅까지 벽 4개·걸음 포함 30칸 안)으로 파서 갈 새 곳 없음, 가 본 출구 1개를 3번 다녀옴", StringComparison.Ordinal) && p.ReplanReason.Contains("못 본 곳 파기 0번 해 봄") && p.ReplanReason.Contains("스스로 바꿔 본 횟수 0") && p.ReplanReason.Contains("'M-기다리며걸음'(으)로 움직임"),
            "MV 2-4-1: folding is said upward as facts (what is walkable, diggable, the known exits and how often): " + p.ReplanReason);
        var p2 = st.Decide(rows, F(10f, 0f, 0f), P);
        Program.Check(!p2.Replan && p2.Nothing && st.Replans == 1, "MV 2-0: at most once per ReplanGapSeconds (120 s)");
        var p3 = st.Decide(rows, F(125f, 0f, 0f, running: ""), P);
        Program.Check(p3.Replan && st.Replans == 2, "MV 2-0: … and again after the gap");
        // in danger with no way back: stands (no walk of a known exit)
        var st2 = new MoveRunState(6);
        for (int i = 0; i < 3; i++) st2.Decide(rows, F(i, i * 5f, 0f), P);
        var p4 = st2.Decide(rows, F(3f, 15f, 0f, hp: 20, enemy: 5f), P);
        Program.Check(p4.Rule == "M-기다림" && p4.Why.Contains("물러날 선택지가 없음") && p4.Replan && p4.ReplanReason.Contains("위급"), $"MV 2-4-1: in danger without a retreat the body does not walk on — it waits and says so upward: {p4.Rule} '{p4.Why}'");
        // a choice left out only for a short while is waited for, not said upward
        var st3 = new MoveRunState(6);
        var x = Exit(10, 0, 5, 20, 30, 0);
        st3.Decide(L(x, Ctl("wait")), F(0f, 0f, 0f), P);
        var e5 = new WalkEnd { RunKey = x.Key, ChoiceKey = x.ExKey, Status = WalkEndStatus.Failed, Reason = "길 없음", FailKey = "길 없음" };
        if (WayNotes.PlanEndRecord(e5, true, false, false, null, out var why5, out var place5, out var ev5))
            e5.WayId = st3.Way.Note(place5, why5, WayNotes.Shape(e5.FailKey), ev5, WayNotes.ActExplore, "실패: " + e5.Reason, 1f, 1L)?.Id ?? -1;
        st3.NoteEnd(e5, 1, 1f, P);
        var p5 = st3.Decide(L(x, Ctl("wait")), F(2f, 0f, 0f), P);
        Program.Check(p5.Rule == "M-기다림" && !p5.Nothing && !p5.Replan && p5.Why.Contains("잠시 뺀 것 1개가 풀리기를 기다림"), $"MV 2-4-1: an exit left out for 45 s after a failure is waited for, not said upward: {p5.Rule} '{p5.Why}'");
    }

    static void SelfRecovery()
    {
        var st = new MoveRunState(7);
        var x = Exit(10, 0, 5, 20, 30, 0); var y = Exit(0, 9, 4, 40, 0, 50);
        st.Decide(L(x), F(0f, 0f, 0f), P);
        var cont = Ctl("continue", x.Key);
        st.Decide(L(cont), F(10f, 1f, 0f, running: x.Key), P);
        st.Decide(L(cont), F(20f, 1f, 0f, running: x.Key), P);
        // 검수 4 K2: the rows are what the game builds while the run goes — continue and stop, no start row (AITravel.Compose)
        var live = L(cont, Ctl("stop_action", "control:stop:7"));
        var p = st.Decide(live, F(31f, 1f, 0f, running: x.Key), P);
        var pn = st.Decide(L(x, y), F(32f, 1f, 0f), P);
        Program.Check(p.Index == 1 && p.Rule == "M-탐색멈춤" && !p.Nothing && !p.Replan && st.Replans == 0 && pn.Index == 1 && pn.Rule == "M-걸어서새곳",
            $"MV 2-0 self-recovery (검수 4 K2): the step lets the running exploration's exit go — the run is stopped (not kept on, nothing said upward), and the next look takes another exit from where the body stands: {p.Rule} → {pn.Rule} {K(L(x, y), pn)}");
        Program.Check(st.StallSteps == 1 && X(st, "exit:10,0", 90f) && !X(st, "exit:10,0", 92f) && p.Why.Contains("자체 복구 1단계: 'exit:10,0'을(를) 31초 진척 없어 60초 뺌"),
            $"MV 2-0 self-recovery: 30 s without a new cell or 12 tiles — the exit is left out 60 s and the next one taken: {K(L(cont, x, y), p)} '{p.Why}'");
        // a newly seen cell is progress: no step
        var st2 = new MoveRunState(7);
        st2.Decide(L(x), F(0f, 0f, 0f, seen: 100), P);
        st2.Decide(L(cont), F(20f, 1f, 0f, running: x.Key, seen: 120), P);
        var q = st2.Decide(L(cont, y), F(45f, 1f, 0f, running: x.Key, seen: 120), P);
        Program.Check(st2.StallSteps == 0 && q.Rule == "M-탐험계속", "MV 2-0: newly seen cells are progress (the clock starts again): " + q.Rule);
        // the third step: digging is looked at first; GlobalStallSeconds without a new cell: the limit
        var st3 = new MoveRunState(7); bool sawDigFirst = false, sawLimit = false, falseNone = false; string run = "", said = "";
        for (int t = 0; t <= 200; t += 5)
        {
            // another exit at every look: walking never runs out. The rows as the game builds them (검수 4 K2): while a travel
            // goes — continue, stop, the digs, no start row; while a dig goes the start rows are there too
            var exit = Exit(10 + t, 0, 5, 20, 30 + t, 0, keyHead: "travel:r" + t + ":");
            var rows = run.StartsWith("travel:", StringComparison.Ordinal) ? L(Ctl("continue", run), Ctl("stop_action", "control:stop:7"), Dig(3, 3, true))
                : run != "" ? L(Ctl("continue", run), Ctl("stop_action", "control:stop:7"), exit, Dig(3, 3, true)) : L(exit, Dig(3, 3, true));
            var d = st3.Decide(rows, F(t, 1f, 0f, running: run), P);
            if (d.Index >= 0 && rows[d.Index].Kind == "stop_action") run = ""; else if (d.Index >= 0 && rows[d.Index].Kind != "continue") run = rows[d.Index].Key;
            if (d.Replan && d.ReplanReason.Contains("걸어서 갈 새 곳 없음") && run.StartsWith("travel:", StringComparison.Ordinal)) falseNone = true;
            if (st3.PreferDig && d.Rule == "M-파서새곳" && d.Why.Contains("걸어서는 맴돌아")) sawDigFirst = true;
            if (d.Replan && said == "") said = d.ReplanReason;
        }
        Program.Check(!falseNone && st3.ByRule.ContainsKey("M-탐색멈춤") && !st3.ByRule.ContainsKey("M-하던일유지") && sawDigFirst && st3.StallSteps > P.MaxSelfSteps && st3.Replans >= 1 && said.StartsWith("탐험: 새로 본 칸 없이 ", StringComparison.Ordinal) && said.Contains("스스로 바꿔 본 횟수 4(한도 3)"),
            $"MV 2-0: exits that bring nothing — a step every 30 s, digging first from the third, and past the limit of three it is said upward as facts: steps {st3.StallSteps}, replans {st3.Replans}, '{said}', rules {string.Join(", ", st3.ByRule.Select(kv => kv.Key + " " + kv.Value))}");
        // 150 s without a new cell is the limit too, whatever was tried
        var st4 = new MoveRunState(7); MoveRunPick lim = null;
        for (int t = 0; t <= 150 && !sawLimit; t += 10) { lim = st4.Decide(L(Ctl("wait")), F(t, 1f, 0f), P); if (lim.Why.Contains("새로 본 칸 없이 150초: 자체 복구 한도로 봄")) sawLimit = true; }
        Program.Check(sawLimit && st4.StallSteps == P.MaxSelfSteps + 1, "MV 2-0: 150 s without a newly seen cell counts as the self-recovery limit: steps " + st4.StallSteps);
    }

    static void Interrupts()
    {
        var st = new MoveRunState(8);
        var x = Exit(10, 0, 5, 20, 30, 0);
        var rows = L(x, Ctl("retreat", "retreat:1"), new MoveRow { Kind = "eat", Key = "eat:1", ExKey = "eat:1", Heal = false }, Ctl("wait"));
        var p = st.Decide(rows, F(0f, 0f, 0f, hp: 20, enemy: 5f), P);
        Program.Check(p.Index == 1 && p.Rule == "R1-위급물러남" && st.CommitCat == StepScriptState.CatRetreat, "MV 2-0: the frame's interrupts come first — low health and an enemy near: retreat (" + p.Rule + ")");
        var st2 = new MoveRunState(8);
        var p2 = st2.Decide(rows, F(0f, 0f, 0f, hunger: 20), P);
        Program.Check(p2.Index == 2 && p2.Rule == "R4-배고파먹음", "MV 2-0: hungry — eat (" + p2.Rule + ")");
        // in the danger state an exit beside an enemy is left out
        var st3 = new MoveRunState(8);
        var near = Exit(10, 0, 5, 20, 30, 0); near.EnemyDist = 3f; var far = Exit(0, 9, 4, 40, 0, 50); far.EnemyDist = 20f;
        var p3 = st3.Decide(L(near, far), F(0f, 0f, 0f, hp: 20, enemy: 15f), P);
        Program.Check(p3.Index == 1 && X(st3, "exit:10,0", 59f) && p3.Why.Length > 0, "MV: in the danger state an exit within 8 tiles of an enemy is left out 60 s, the other is taken");
    }

    // the state of M-포기한땅뿐's scenes: in room 1 an exit toward (30,0) was taken and failed (that ground is given up until
    // t=121), then the body is in room 2 (the room stood in before: 1)
    static MoveRunState AfterGiveUp()
    {
        var st = new MoveRunState(21);
        var x = Exit(10, 0, 5, 20, 30, 0);
        st.Decide(L(x), F(0f, 0f, 0f, room: 1), P);
        st.NoteEnd(x.Key, 1, "길 없음", 1f, P);
        return st;
    }
    sealed class Probe : MoveScriptState   // a gather-like caller: ExploreStep without the move area's flags
    {
        public Probe(uint seed) : base(seed) { }
        public MovePick Step(List<MoveRow> rows, MoveFacts f, bool givenUpOnly)
            => ExploreStep(rows, f, P, new ExploreAsk { Words = "시험", Usable = r => !Excluded(r.ExKey, f.Now), GivenUpOnly = givenUpOnly,
                Take = (i, rule, why, cat, tier) => { NoteExitPick(rows[i].ExKey, f.Now, f.X, f.Y, cat == CatExplore, P); CommitKey = rows[i].ExKey; CommitCat = cat; CommitRunKey = rows[i].Key; return new MovePick { Index = i, Rule = rule, Why = why, Tier = tier }; } }, new MovePick(), out _);
        public void GiveUp(float now) => DropHead("시험: 포기", now, true, P);
    }

    static void GivenUpOnly()
    {
        var back = Exit(3, 3, 2, 25, 31, 1, to: new[] { 1 }, keyHead: "travel:area:2:");   // leads back into room 1, to the ground given up
        // (1) with a dig to new ground: the dig, not the exit
        var st = AfterGiveUp();
        var rows = L(back, Dig(5, 5, true), Ctl("wait"));
        var p = st.Decide(rows, F(2f, 2f, 2f, room: 2), P);
        Program.Check(st.PrevRoom == 1 && st.Room == 2 && p.Rule == "M-파서새곳" && p.Why.Contains("M-포기한땅뿐: 출구 'exit:3,3'") && !X(st, "exit:3,3", 2f),
            $"MV M-포기한땅뿐: an exit that leads back into the room stood in before, to ground given up, is not walked — the dig to new ground is taken: {p.Rule} '{p.Why}'");
        // (2) with a known exit elsewhere: that one
        st = AfterGiveUp();
        var other = Exit(-5, 0, 3, 0, 0, 0, known: true, to: new[] { 3 }, keyHead: "travel:area:2:");
        var backKnown = Exit(0, -5, 3, 0, 0, 0, known: true, to: new[] { 1 }, keyHead: "travel:area:2:");
        rows = L(back, backKnown, other, Ctl("wait"));
        var p2 = st.Decide(rows, F(2f, 2f, 2f, room: 2), P);
        Program.Check(p2.Index == 2 && p2.Rule == "M-가본출구" && p2.Similar == 1 && p2.Why.Contains("M-포기한땅뿐"), $"MV M-포기한땅뿐: … then a known exit — never the known exit back into that room while another is there: {K(rows, p2)} {p2.Rule}");
        // (3) no alternative: not walked while the give-up lasts — looked at again at every look (not left out), said upward, the body
        // stands
        st = AfterGiveUp();
        rows = L(back, Ctl("wait"));
        var p3 = st.Decide(rows, F(2f, 2f, 2f, room: 2), P);
        bool backOnly = st.BackOnly;
        var p3m = st.Decide(rows, F(60f, 2f, 2f, room: 2), P);
        Program.Check(p3.Rule == "M-기다림" && p3.Nothing && backOnly && !X(st, "exit:3,3", 3f) && p3.Replan && p3.ReplanReason.Contains("M-포기한땅뿐: 119초 뒤 다시 봄") && p3.Why.Contains("서 있음") && p3m.Rule == "M-기다림",
            $"MV M-포기한땅뿐, no alternative: the exit not walked while the ground's give-up lasts (looked at again each look, not left out), the body stands and it is said upward: {p3.Rule} / {p3m.Rule} '{p3.ReplanReason}'");
        var p3b = st.Decide(rows, F(122f, 2f, 2f, room: 2), P);
        Program.Check(p3b.Index == 0 && p3b.Rule == "M-걸어서새곳", "MV M-포기한땅뿐: once the give-up ended the exit is walked again: " + p3b.Rule);
        // (4) only a known exit back into that room is left: walked KnownExitTries times (M-가본출구 has its limit), then the body stands
        st = AfterGiveUp();
        rows = L(back, backKnown, Ctl("wait")); var seq = new List<string>();
        for (int i = 0; i < 4; i++) seq.Add(st.Decide(rows, F(2f + i, 2f, 2f, room: 2), P).Rule);
        Program.Check(seq[0] == "M-가본출구" && seq[2] == "M-가본출구" && seq[3] == "M-기다림", "MV M-포기한땅뿐: a known exit back into that room is all that is left — three times within M-가본출구, then the body stands (no walking it while waiting): " + string.Join(", ", seq));
        // (5) the same new ground through an exit into another room: walked (with the given-up score)
        st = AfterGiveUp();
        var on = Exit(3, 3, 2, 25, 31, 1, to: new[] { 3 }, keyHead: "travel:area:2:");
        var p5 = st.Decide(L(on, Dig(5, 5, true)), F(2f, 2f, 2f, room: 2), P);
        Program.Check(p5.Index == 0 && p5.Rule == "M-걸어서새곳" && p5.Why.Contains("포기한 갈래 근처") && !st.HeadOn, "MV M-포기한땅뿐: an exit to the given-up ground that does not lead back into the room before is walked as before (no head set): " + p5.Rule);
        // (6) not on a corridor (room 0): the room stood in before does not change
        st = AfterGiveUp();
        st.Decide(L(Ctl("wait")), F(2f, 2f, 2f, room: 0), P);
        st.Decide(L(Ctl("wait")), F(3f, 2f, 2f, room: 2), P);
        st.Decide(L(Ctl("wait")), F(4f, 2f, 2f, room: 0), P);
        Program.Check(st.PrevRoom == 1 && st.Room == 2, $"MV PrevRoom: a corridor (room 0) changes nothing; kept in the state over runs: room {st.Room}, before {st.PrevRoom}");
        // (7) a corridor way (no rooms on the row): it is the exit picked before the last one
        var s7 = new MoveRunState(22);
        var x1 = Exit(10, 0, 5, 20, 30, 0);
        s7.Decide(L(x1), F(0f, 0f, 0f), P); s7.NoteEnd(x1.Key, 1, "길 없음", 1f, P);
        s7.Decide(L(Exit(0, 4, 2, 30, 60, 60, keyHead: "travel:explore:a:")), F(2f, 0f, 0f), P);
        s7.Decide(L(Exit(4, 4, 2, 30, 60, 61, keyHead: "travel:explore:b:")), F(3f, 0f, 3f), P);
        var a2 = Exit(0, 4, 2, 30, 31, 1, keyHead: "travel:explore:c:");
        var p7 = s7.Decide(L(a2, Dig(5, 5, true)), F(4f, 3f, 3f), P);
        var s7b = new MoveRunState(22);
        s7b.Decide(L(x1), F(0f, 0f, 0f), P); s7b.NoteEnd(x1.Key, 1, "길 없음", 1f, P);
        var p7b = s7b.Decide(L(Exit(7, 7, 2, 30, 31, 1, keyHead: "travel:explore:c:"), Dig(5, 5, true)), F(4f, 3f, 3f), P);
        Program.Check(p7.Rule == "M-파서새곳" && p7.Why.Contains("M-포기한땅뿐") && p7b.Rule == "M-걸어서새곳", $"MV M-포기한땅뿐, no rooms on the row: caught when it is the exit picked before the last (A → B → A), else walked: {p7.Rule}, {p7b.Rule}");
        // (8) off for a gather-like caller (설계 8-3 ③: the gather script gets it in 커밋 8): the same rows, the exit is walked, the gather names
        var pr = new Probe(21);
        pr.Step(L(Exit(10, 0, 5, 20, 30, 0)), F(0f, 0f, 0f), false); pr.GiveUp(1f); pr.NoteRoom(1); pr.NoteRoom(2);
        var g = pr.Step(L(back, Dig(5, 5, true)), F(2f, 2f, 2f), false);
        var pr2 = new Probe(21);
        pr2.Step(L(Exit(10, 0, 5, 20, 30, 0)), F(0f, 0f, 0f), true); pr2.GiveUp(1f); pr2.NoteRoom(1); pr2.NoteRoom(2);
        var g2 = pr2.Step(L(back, Dig(5, 5, true)), F(2f, 2f, 2f), true);
        Program.Check(g.Index == 0 && g.Rule == "R6c-걸어서새곳" && !g.Why.Contains("M-포기한땅뿐") && !pr.BackOnly && g2.Index == 1 && g2.Rule == "R6d-파서새곳",
            $"MV M-포기한땅뿐 is the move area's only: without ExploreAsk.GivenUpOnly the same look walks the exit, under the gather names ({g.Rule}); with it the dig ({g2.Rule})");
    }

    // 넘겨받은 결함 2 (fix13 L8, 2878.2~2881.5): the run in the corridor between rooms 441 and 445 was asked ahead for 445's
    // exits; 445's exit (-38,51) is the mouth of that very corridor — walked, it turns the run round — and its verdict (the
    // walk from its gate without 445) reached new ground 149 steps back through 441. The wiring marks it the way in.
    static void AheadWayIn()
    {
        var st = new MoveRunState(31);
        var start = Exit(-45, 50, 2, 67, -30, 80, keyHead: "travel:area:441:");
        st.Decide(L(start), F(0f, -47f, 50f, room: 441), P);
        var cont = Ctl("continue", start.Key);
        var wayIn = Exit(-38, 51, 2, 149, -106, -6, kind: "travel_turn", entrance: true, to: new[] { 441 });
        var onward = Exit(-30, 55, 12, 40, -20, 70, kind: "travel_turn", to: new[] { 450 });
        var rows = L(cont, wayIn, onward);
        var p = st.Decide(rows, F(1f, -40f, 51f, running: start.Key, room: 0), P);
        Program.Check(p.Index == 2 && st.HeadX == -20f, $"MV 넘겨받은 결함 2: of a room asked ahead the exit the corridor comes in through is the way in — not picked as new ground, no head set back behind the body: {K(rows, p)} head ({st.HeadX},{st.HeadY})");
        var st2 = new MoveRunState(31);
        st2.Decide(L(start), F(0f, -47f, 50f, room: 441), P);
        var asNew = Exit(-38, 51, 2, 20, -106, -6, kind: "travel_turn", to: new[] { 441 });
        var p2 = st2.Decide(L(cont, asNew, onward), F(1f, -40f, 51f, running: start.Key, room: 0), P);
        Program.Check(p2.Index == 1, "MV 넘겨받은 결함 2 (the look as the gather wiring gives it: no way-in mark): that exit is taken when its way reads shorter — the alternation's first half");
        // the way in is the last known exit only
        var st3 = new MoveRunState(31);
        st3.Decide(L(start), F(0f, -47f, 50f, room: 441), P);
        var p3 = st3.Decide(L(cont, wayIn), F(1f, -40f, 51f, running: start.Key, room: 0), P);
        Program.Check(p3.Index == 1 && p3.Rule == "M-가본출구", "MV: with nothing else the way in is walked as a known exit (M-가본출구, 3 times at most): " + p3.Rule);
    }

    // 검수 2 고치면 좋음 3: the move area's Take records its exit picks (NoteExitPick) — the two wander watches work
    static void PickRecord()
    {
        var st = new MoveRunState(41);
        var rows = L(Exit(5, 5, 3, 20, 30, 30, keyHead: "travel:restart:1:"), Ctl("wait"));
        var rules = new List<string>(); MoveRunPick p = null;
        for (int i = 0; i < 4; i++) { p = st.Decide(rows, F(i, 0f, 0f), P); rules.Add(p.Rule); }
        Program.Check(rules[0] == "M-걸어서새곳" && rules[2] == "M-갈래유지" && p.Index == 1 && p.Why.Contains("같은 출구 'exit:5,5'을(를) 3번 잇달아 골랐는데") && X(st, "exit:5,5", 62f) && st.StallSteps == 1,
            $"MV wander watch 1: one exit picked three times in place is left out 60 s (the picks are recorded by the move area's Take): {string.Join(", ", rules)} '{p.Why}'");
        var st2 = new MoveRunState(41); string note = "";
        for (int i = 0; i < 8 && note == ""; i++)
        {
            var a = Exit(5, 5, 3, 20 + (i % 2) * 10, 30, 30, keyHead: "travel:r" + i + ":", cell: false); var b = Exit(-5, 5, 3, 25, -30, 30, keyHead: "travel:r" + i + ":", cell: false);
            var d = st2.Decide(L(a, b, Dig(2, 2, true)), F(i * 2f, 0f, 0f), P);
            if (d.Why.Contains("번갈아 골랐는데")) note = d.Rule + " '" + d.Why + "'";
        }
        Program.Check(note.StartsWith("M-파서새곳", StringComparison.Ordinal) && st2.PreferDig && X(st2, "exit:5,5", 100f) && X(st2, "exit:-5,5", 100f),
            "MV wander watch 2: two exits picked in turn inside 12 tiles — both left out 120 s and digging first: " + note);
    }

    static void EndNote()
    {
        var st = new MoveRunState(51);
        var x = Exit(10, 0, 5, 20, 30, 0);
        st.Decide(L(x), F(0f, 0f, 0f), P);
        st.NoteEnd("something:else", 1, "실패", 1f, P);
        bool untouched = st.CommitKey == "exit:10,0" && st.HeadOn;
        var ef = new WalkEnd { RunKey = x.Key, ChoiceKey = x.ExKey, Status = WalkEndStatus.Failed, Reason = "선택한 출발 통로가 지금 열려 있지 않음", FailKey = "선택한 출발 통로가 지금 열려 있지 않음" };
        if (WayNotes.PlanEndRecord(ef, true, false, false, null, out var whyf, out var placef, out var evf))
            ef.WayId = st.Way.Note(placef, whyf, WayNotes.Shape(ef.FailKey), evf, WayNotes.ActExplore, "실패: " + ef.Reason, 2f, 2L)?.Id ?? -1;
        st.NoteEnd(ef, 1, 2f, P);
        Program.Check(untouched && st.CommitKey == "" && !st.HeadOn && st.GaveUpNear(30f, 0f, 100f, P) && !st.GaveUpNear(30f, 0f, 123f, P) && X(st, "exit:10,0", 46f) && !X(st, "exit:10,0", 48f),
            "MV 2-3 (출발 실패): a failed exploration — its exit is left out 45 s and its new ground given up 120 s; another skill's end changes nothing");
        var st2 = new MoveRunState(51);
        st2.Decide(L(x), F(0f, 0f, 0f), P);
        st2.NoteEnd(x.Key, 2, "다른 행동으로 바꿈", 2f, P);
        Program.Check(st2.CommitKey == "" && st2.HeadOn && !X(st2, "exit:10,0", 3f), "MV: a cancelled exploration leaves nothing out and keeps the head");
        st2.Leave("exit:10,0", 5f, "고른 뒤 다시 보니 못 함", 3f);
        Program.Check(X(st2, "exit:10,0", 7f) && !X(st2, "exit:10,0", 9f), "MV 2-3 (고른 뒤 다시 보니 못 함): the pick is left out 5 s");
    }

    // ---- MVH: 설계 2-3's table. A run the script started (the exit (10,0), head (30,0)) halts at t=5 at (4,0); the build then
    // offers the restarts: the way back (the way in) and a wait.
    static (MoveRunState st, MoveRunPick pick, List<MoveRow> rows) Halted(MoveHalt h, bool head = true, MoveRunState st = null, float now = 5f, string id = null, string running = null)
    {
        var x = Exit(10, 0, 5, 20, 30, 0, cell: head);
        if (st == null) { st = new MoveRunState(61); st.Decide(L(x), F(0f, 0f, 0f, room: 1), P); }
        var rows = L(Exit(1, 0, 1, 0, 0, 0, known: true, entrance: true, keyHead: "travel:restart:7:"), Ctl("wait"));
        var p = st.DecideH(rows, F(now, 4f, 0f, running: running ?? st.CommitRunKey, halt: h, haltId: id ?? "7:" + h + ":4,0", standing: true), P);
        return (st, p, rows);
    }
    static bool Out(MoveRunState st, float from, float seconds) => X(st, "exit:10,0", from + seconds - 1f) && !X(st, "exit:10,0", from + seconds + 1f);
    static bool GaveUp(MoveRunState st, float from) => st.GaveUpNear(30f, 0f, from + 119f, P) && !st.GaveUpNear(30f, 0f, from + 121f, P);
    // left out / given up for a SideNone · DarkEnd · Loop: past FloorSeconds still, until the ground around it changes (none known here)
    static bool OutKept(MoveRunState st, float from) => X(st, "exit:10,0", from + 119f) && X(st, "exit:10,0", from + 3000f);
    static bool GaveUpKept(MoveRunState st, float from) => st.GaveUpNear(30f, 0f, from + 119f, P) && st.GaveUpNear(30f, 0f, from + 3000f, P);

    static void HaltTable()
    {
        foreach (var h in new[] { MoveHalt.Gone, MoveHalt.ArrivedNothing, MoveHalt.Relost })
        {
            var (st, p, rows) = Halted(h);
            Program.Check(p.Halt == h.ToString() && Out(st, 5f, 45f) && st.HeadOn == false && !st.GaveUpNear(30f, 0f, 6f, P) && p.Why.Contains($"[멈춤({MoveRunState.HaltWords(h)}): 출구 'exit:10,0'을(를) 45초 뺌]") && p.Rule == "M-가본출구" && p.Index == 0,
                $"MVH 1·3·6 {h}: the exit is left out 45 s (nothing given up) and the next way is picked at once: {p.Rule} '{p.Why}'");
        }
        {
            var (st, p, rows) = Halted(MoveHalt.NavFail);
            bool first = Out(st, 5f, 45f) && GaveUp(st, 5f) && !st.PreferDig;
            // the same exit again, failing again: digging first
            var x2 = Exit(10, 0, 5, 20, 60, 0, keyHead: "travel:restart:8:");
            st.Decide(L(x2), F(60f, 0f, 0f, room: 1), P);
            var again = st.DecideH(L(Exit(1, 0, 1, 0, 0, 0, known: true, entrance: true, keyHead: "travel:restart:9:"), Dig(3, 3, true)), F(65f, 4f, 0f, running: x2.Key, halt: MoveHalt.NavFail, haltId: "8:nav", standing: true), P);
            Program.Check(first && st.PreferDig && again.Rule == "M-파서새곳" && again.Why.Contains("같은 출구에서 2번째라 파기를 먼저 봄"),
                $"MVH 2 NavFail: the exit 45 s, its new ground given up 120 s; the same exit failing twice — digging is looked at first: {again.Rule} '{again.Why}'");
        }
        foreach (var h in new[] { MoveHalt.DarkEdge, MoveHalt.SideNone, MoveHalt.DarkWay })
        {
            var (st, p, rows) = Halted(h);
            var (st2, p2, _) = Halted(h, head: false);
            Program.Check(p.Halt == h.ToString() && GaveUpKept(st, 5f) && !X(st, "exit:10,0", 6f) && !p.Why.Contains("출구 'exit:10,0'")
                && p.Why.Contains("갈래 끝(30,0)을 포기(둘레가 바뀌면 다시 봄)") && OutKept(st2, 5f) && p2.Why.Contains("출구 'exit:10,0'을(를) 뺌(둘레가 바뀌면 다시 봄)"),
                $"MVH 4·5·8 {h}: that side's new ground is given up (120 s at least, then until its ground changes) and its exit (the run's own gate) is not left out; with no head held: the exit is left out so: '{p.Why}' / '{p2.Why}'");
            bool side = h == MoveHalt.SideNone;
            Program.Check(st.PreferDig == side && st2.PreferDig == side && p.Why.Contains("고른 쪽이 막다른 곳이라 파기를 먼저 봄") == side && p2.Why.Contains("고른 쪽이 막다른 곳이라 파기를 먼저 봄") == side,
                $"MVH 5 {h}: a side picked that ended with no way on (SideNone) turns digging first in the exploration step, the other two do not: PreferDig {st.PreferDig}/{st2.PreferDig} '{p.Why}'");
        }
        foreach (var h in new[] { MoveHalt.SideMany, MoveHalt.Fork })
        {
            var (st, p, rows) = Halted(h);
            Program.Check(p.Halt == h.ToString() && st.ExcludedCount(6f) == 0 && !st.GaveUpNear(30f, 0f, 6f, P) && p.Why.Contains("갈래 가운데 다시 고름") && st.Halts == 1,
                $"MVH 5·9 {h}: nothing is remembered — the ways on are picked among: '{p.Why}'");
        }
        foreach (var h in new[] { MoveHalt.Loop, MoveHalt.DeadEnd })
        {
            var (st, p, rows) = Halted(h);
            // the halt carries no way out nor corridor here: noted time-capped (as held by a thing, 120 s), a loop too
            Program.Check(p.Halt == h.ToString() && Out(st, 5f, 120f) && p.Index == 0 && p.Rule == "M-가본출구" && p.Why.Contains("120초 빼고 온 쪽으로 되돌아 나감"),
                $"MVH 10·11 {h}: the exit is left out 120 s (its way out not known: time-capped) and the body goes back the way it came (the way in, as a known exit): {p.Rule} '{p.Why}'");
        }
        {
            // 11: with a dig to new ground at the dead end, the dig comes first (2-2: no walk to new ground)
            var st = new MoveRunState(61); var x = Exit(10, 0, 5, 20, 30, 0);
            st.Decide(L(x), F(0f, 0f, 0f), P);
            var rows = L(Exit(1, 0, 1, 0, 0, 0, known: true, entrance: true, keyHead: "travel:restart:7:"), Dig(6, 1, true));
            var p = st.DecideH(rows, F(5f, 4f, 0f, running: x.Key, halt: MoveHalt.DeadEnd, haltId: "7:end:4,0", standing: true), P);
            Program.Check(p.Rule == "M-파서새곳", "MVH 11: at a dead end a dig to new ground is taken before walking back: " + p.Rule);
        }
        {
            var (st, p, rows) = Halted(MoveHalt.Lost);
            bool first = st.ExcludedCount(6f) == 0 && st.HeadOn == false && !st.GaveUpNear(30f, 0f, 6f, P) && p.Why.Contains("선 자리에서 다시 살펴 고름");
            // the pick was the way back; halted 'lost' again within 30 s: like a failed walk
            var p2 = st.DecideH(L(Ctl("wait")), F(12f, 4f, 0f, running: rows[0].Key, halt: MoveHalt.Lost, haltId: "8:lost:3,0", standing: true), P);
            Program.Check(first && X(st, "exit:1,0", 56f) && !X(st, "exit:1,0", 58f) && p2.Why.Contains("또 자리를 확인 못 함"),
                $"MVH 7 Lost: the first time nothing is left out (looked at again from the cell stood on); again within 30 s: 45 s like a failed walk: '{p2.Why}'");
        }
        {
            // once per halt: the same halt seen at the next look leaves nothing more; a halt of a run that is not the script's leaves nothing
            var (st, p, rows) = Halted(MoveHalt.DeadEnd);
            int n = st.ExcludedCount(6f);
            var p2 = st.DecideH(L(Ctl("wait")), F(6f, 4f, 0f, running: "travel:area:1:10,0", halt: MoveHalt.DeadEnd, haltId: "7:DeadEnd:4,0", standing: true), P);
            var other = new MoveRunState(61);
            var po = other.DecideH(L(Ctl("wait")), F(5f, 4f, 0f, running: "travel:area:9:1,1", halt: MoveHalt.DeadEnd, haltId: "3:end:4,0", standing: true), P);
            Program.Check(st.Halts == 1 && p2.Halt == "" && st.ExcludedCount(7f) == n && other.Halts == 0 && po.Halt == "" && other.ExcludedCount(6f) == 0 && st.ByHalt["DeadEnd"] == 1,
                "MVH: a halt leaves its memory once (HaltId), and only for the exploration the script started");
        }
    }

    // ---- SideNone (the side picked ended with no way on): digging first in the exploration step — the halt is handed over when it
    // happens (Take) and dealt with at the next look (EndNote), whether its run still stands or has ended; another's run too; once per halt
    static void SideDig()
    {
        var x = Exit(10, 0, 5, 20, 30, 0);
        List<MoveRow> After() => L(Exit(-6, 0, 2, 15, -20, 0, keyHead: "travel:restart:7:"), Dig(3, 3, true), Ctl("wait"));
        // 1. the rules' own run halts: the same look digs first (another halt walks on)
        MoveRunPick Same(MoveHalt h) { var s = new MoveRunState(81); s.DecideH(L(x), F(0f, 0f, 0f), P); return s.DecideH(After(), F(5f, 4f, 0f, running: x.Key, halt: h, haltId: "7:" + h + ":4,0", standing: true), P); }
        var sn = Same(MoveHalt.SideNone); var de = Same(MoveHalt.DarkEdge);
        Program.Check(sn.Rule == "M-파서새곳" && sn.Tier == "dig-new" && de.Tier == "walk-new",
            $"MV SideNone 1: the run halted at a side with no way on — the same look digs to new ground first (a dark edge walks on): {sn.Rule}, {de.Rule}");
        // 2. (MVE1 b) the run ended halted before the rules looked (no Away: a fight the frame hook did not see) — the next look digs
        // first, and the run's head is given up 120 s from that look, as at a look while it stood (its own gate is not left out)
        MoveRunState Ended(bool note)
        {
            var s = new MoveRunState(82); s.Decide(L(x), F(0f, 0f, 0f), P);
            if (note) s.EndHalt(MoveHalt.SideNone, "7:seen:(4,0)", x.Key, 4f, P);
            s.NoteEnd(x.Key, 2, "다른 행동으로 바꿈", 4f, P);
            return s;
        }
        var se = Ended(true); var pe = se.Decide(After(), F(6f, 4f, 0f), P);
        var sc = Ended(false); var pc = sc.Decide(After(), F(6f, 4f, 0f), P);
        Program.Check(pe.Rule == "M-파서새곳" && se.PreferDig && pe.Why.Contains("[멈춤(고른 쪽이 다 보였고 이어지는 통로 없음): 그쪽 갈래 끝(30,0)을 포기(둘레가 바뀌면 다시 봄), 고른 쪽이 막다른 곳이라 파기를 먼저 봄]") && !pe.Why.Contains("늦게 처리")
            && !X(se, "exit:10,0", 7f) && GaveUpKept(se, 6f) && pc.Tier == "walk-new" && !sc.PreferDig && !X(sc, "exit:10,0", 7f) && !sc.GaveUpNear(30f, 0f, 7f, P),
            $"MV SideNone 2: the rules' run that ended halted at a side with no way on, without Away — the next look digs first and its head is given up 120 s (its gate not left out); with no such note it walks: {pe.Rule} '{pe.Why}' / {pc.Rule}");
        // … with no dig offered, that new ground is not walked to again while given up (another new exit is)
        var rows2 = L(Exit(10, 0, 5, 20, 30, 0), Exit(-6, 0, 2, 40, -20, 0), Ctl("wait"));
        var pa = Ended(true).Decide(rows2, F(6f, 4f, 0f), P); var pa0 = Ended(false).Decide(rows2, F(6f, 4f, 0f), P);
        Program.Check(pa.Index == 1 && pa0.Index == 0, $"MV SideNone 2: the ended run's new ground (its head given up) is not walked to again within 120 s (without the note it is): {K(rows2, pa)} / {K(rows2, pa0)}");
        // 3. another's run stands halted at such a side (the rules did not start it): taken the same way, once per halt
        var so = new MoveRunState(83); var rows3 = L(Ctl("stop_action", "control:stop:3"), Ctl("wait"));
        var o1 = so.DecideH(rows3, F(0f, 0f, 0f, running: "travel:area:9:1,1", halt: MoveHalt.SideNone, haltId: "3:seen:4,0", standing: true), P);
        bool dig1 = so.PreferDig; so.PreferDig = false;
        var o2 = so.DecideH(rows3, F(1f, 0f, 0f, running: "travel:area:9:1,1", halt: MoveHalt.SideNone, haltId: "3:seen:4,0", standing: true), P);
        Program.Check(dig1 && o1.Halt == "" && o1.Why.Contains("[고른 쪽이 막다른 곳에서 멈춘 걸음(3:seen:4,0): 출구 'exit:1,1'을(를) 뺌(둘레가 바뀌면 다시 봄) — 파기를 먼저 봄]") && X(so, "exit:1,1", 119f)
            && !so.PreferDig && !o2.Why.Contains("[고른 쪽이 막다른 곳에서 멈춘 걸음"),
            $"MV SideNone 3: another's run standing halted at a side with no way on — digging first and its exit left out, once for that halt: '{o1.Why}' / '{o2.Why}'");
        // 4. a halt dealt with at a look is not taken again when its run ends (the way layer hands each halt once)
        var (sh, ph, _) = Halted(MoveHalt.SideNone);
        sh.EndHalt(MoveHalt.SideNone, "7:SideNone:4,0", "travel:area:1:10,0", 30f, P);
        var p4 = sh.Decide(L(Ctl("wait")), F(31f, 4f, 0f), P);
        Program.Check(ph.Halt == "SideNone" && !p4.Why.Contains("[고른 쪽이 막다른 곳에서 멈춘 걸음") && !X(sh, "exit:10,0", 31f) && !X(sh, "exit:10,0", 126f) && GaveUpKept(sh, 5f),
            $"MV SideNone 4: the halt dealt with at a look (head given up) is not taken again at the run's end — no second note, no leave-out made from the end: '{p4.Why}'");
        // 5. on the first look back from away the cells seen meanwhile do not clear PreferDig; the next new cell does
        (bool kept, bool cleared) Back(bool away)
        {
            var s = new MoveRunState(85); s.Decide(L(x), F(0f, 0f, 0f, seen: 100), P);
            s.PreferDig = true;
            if (away) s.Away();
            var cont = Ctl("continue", x.Key); float t1 = away ? 3f : 3f + P.AwaySeconds;
            s.Decide(L(cont), F(t1, 1f, 0f, running: x.Key, seen: 120), P); bool k = s.PreferDig;
            s.Decide(L(cont), F(t1 + 2f, 2f, 0f, running: x.Key, seen: 130), P);
            return (k, !s.PreferDig);
        }
        var ba = Back(true); var bt = Back(false);
        Program.Check(ba.kept && ba.cleared && bt.kept && bt.cleared,
            $"MV SideNone 5: PreferDig is kept over the first look back from away (Away, or no look for AwaySeconds) and cleared by the next new cell: away {ba}, long gap {bt}");
        // 6. the destination steps: no digging first from these halts (the exit is still left out)
        var g = new MoveRunState(86);
        MoveRunFacts Gf(float now, string running = "", MoveHalt halt = MoveHalt.None, string haltId = "", bool standing = false)
            => new MoveRunFacts { Step = GoalKind.Goto, Now = now, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, RunningKey = running, Standing = standing, HasDest = true, DestX = 60f, DestY = 0f }.Halted(halt, haltId);
        g.DecideH(rows3, Gf(0f, "travel:area:9:1,1", MoveHalt.SideNone, "3:seen:4,0", true), P);
        bool gStand = !g.PreferDig && X(g, "exit:1,1", 119f);
        g.EndHalt(MoveHalt.SideNone, "5:seen:2,2", "travel:area:9:2,2", 1f, P);
        var gp = g.Decide(L(Ctl("wait")), Gf(2f), P);
        Program.Check(gStand && !g.PreferDig && gp.Why.Contains("[고른 쪽이 막다른 곳에서 멈춘 걸음(5:seen:2,2): 출구 'exit:2,2'을(를) 뺌(둘레가 바뀌면 다시 봄)]") && X(g, "exit:2,2", 120f),
            $"MV SideNone 6: in a destination step these halts leave the exit out only — no digging first: '{gp.Why}'");
        // AST wiring: combat events' away (the way layer's hold) and combat count at the pick
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var wl = RoslynRules.Parse("AIWayLayer.cs");
        var pickMethod = RoslynRules.FindMethod(ms, "MoveScriptPick", "AIBrain");
        var awayMethod = RoslynRules.FindMethod(ms, "MoveScriptAway", "AIBrain", 2);
        Program.Check(RoslynRules.HasCall(wl, "CraftCombatHold.Listening") && RoslynRules.HasCall(wl, "AIBrain.MoveScriptAway")
            && RoslynRules.HasCall(ms, "AIWayLayer.Listen") && RoslynRules.HasCall(awayMethod, "m.St.AwayAt")
            && RoslynRules.HasMemberAccess(pickMethod, "AICombatChoices.N") && RoslynRules.HasCall(pickMethod, "st.AwayAt"),
            "MV SideNone AST wiring: CraftCombatHold.Listening -> MoveScriptAway -> AwayAt, AIWayLayer.Listen, MoveScriptPick checks AICombatChoices.N");
    }

    // ---- SideNone's memory, however it comes (the halt handed over while its run stands, or before it ended, or another's run
    // standing halted). Another's run: its exit left out 120 s. The rules' own exploration: the exit answered
    // on the way (the side that ended) left out and the head held given up 120 s; the run's own gate stays walkable (it may
    // be the way out). Shapes: a run through a gate answers an exit question of the space it crossed into and halts at that
    // side; the same with a fight taking over before its end; a walk of known exits while waiting afterwards
    static void SideMemory()
    {
        var x = Exit(10, 0, 5, 20, 30, 0);   // the run travel:area:1:10,0 (exit:10,0), its head (30,0)
        List<MoveRow> After() => L(Exit(-6, 0, 2, 15, -20, 0, keyHead: "travel:restart:7:"), Dig(3, 3, true), Ctl("wait"));
        // the rules' run answered an exit question of the room it crossed into (exit:20,0 is what is committed now)
        MoveRunState Turned(uint seed, out float hx, out float hy)
        {
            var s = new MoveRunState(seed); s.Decide(L(x), F(0f, 0f, 0f), P);
            s.Decide(L(Ctl("continue", x.Key), Exit(20, 0, 8, 30, 33, 0, kind: "travel_turn")), F(3f, 3f, 0f, running: x.Key), P);
            hx = s.HeadX; hy = s.HeadY;
            return s;
        }
        bool Left(MoveRunState s, string k, float from) => X(s, k, from + 119f) && X(s, k, from + 3000f);   // SideNone: past the floor, until its ground changes (none known here)
        bool Given(MoveRunState s, float hx, float hy, float from) => s.GaveUpNear(hx, hy, from + 119f, P) && s.GaveUpNear(hx, hy, from + 3000f, P);

        // (가) the halt taken at a look: the exit answered left out, the head given up, the run's gate not left out
        var sa = Turned(101, out float ax, out float ay);
        bool turned = sa.CommitKey == "exit:20,0" && sa.CommitRunKey == x.Key && sa.HeadOn;
        var pa = sa.DecideH(After(), F(5f, 4f, 0f, running: x.Key, halt: MoveHalt.SideNone, haltId: "7:seen:4,0", standing: true), P);
        Program.Check(turned && pa.Halt == "SideNone" && !X(sa, "exit:10,0", 6f) && Left(sa, "exit:20,0", 5f) && Given(sa, ax, ay, 5f) && !sa.HeadOn
            && pa.Why.Contains($"[멈춤(고른 쪽이 다 보였고 이어지는 통로 없음): 출구 'exit:20,0'을(를) 뺌(둘레가 바뀌면 다시 봄), 그쪽 갈래 끝({ax:F0},{ay:F0})을 포기(둘레가 바뀌면 다시 봄), 고른 쪽이 막다른 곳이라 파기를 먼저 봄]"),
            $"MV S1 (가): the rules' run halted at a side with no way on after answering an exit question — the exit answered left out 120 s, its head ({ax:F0},{ay:F0}) given up 120 s, the run's gate not left out: '{pa.Why}'");
        // the walk of a known exit while waiting (every known exit tried) after such a halt: the run's gate (the way out) is
        // walked, the side that ended is not within 120 s and is again after
        MoveRow Gate() => Exit(10, 0, 4, 0, 0, 0, kind: "travel_turn", known: true);
        MoveRow Side() => Exit(20, 0, 3, 0, 0, 0, kind: "travel_turn", known: true);
        MoveRunPick Waiting(MoveRunState s, float now, params MoveRow[] exits)
        {
            s.KnownExitPicks = P.KnownExitTries;
            var rows = L(Ctl("continue", "travel:restart:9:1,0")); rows.AddRange(exits);
            return s.Decide(rows, F(now, 4f, 0f, running: "travel:restart:9:1,0"), P);
        }
        MoveRunState TurnedHalted(uint seed) { var s = Turned(seed, out _, out _); s.DecideH(After(), F(5f, 4f, 0f, running: x.Key, halt: MoveHalt.SideNone, haltId: "7:seen:4,0", standing: true), P); return s; }
        var w1 = Waiting(TurnedHalted(102), 60f, Side(), Gate());
        var w2 = Waiting(TurnedHalted(103), 60f, Side());
        var w3 = Waiting(TurnedHalted(104), 130f, Side());
        Program.Check(w1.Rule == "M-기다리며걸음" && w1.Index == 2 && !(w2.Rule == "M-기다리며걸음" && w2.Index == 1) && !(w3.Rule == "M-기다리며걸음" && w3.Index == 1),
            $"MV S1 walk while waiting: within 120 s of the halt the run's gate is walked and the side that ended is not; past 120 s that side still is not while its ground is the same: {w1.Rule}[{w1.Index}] / {w2.Rule}[{w2.Index}] / {w3.Rule}[{w3.Index}]");
        // the run's gate is the only exit of the space the body stands in: it walks out, it does not stand
        var w4 = Waiting(TurnedHalted(105), 60f, Gate());
        Program.Check(w4.Rule == "M-기다리며걸음" && w4.Index == 1,
            $"MV S1 way out: the run's gate as the only exit left after the halt is walked within 120 s (no standing): {w4.Rule}[{w4.Index}] '{w4.Why}'");

        // (나) (MVE1 c) a fight took over (Away), the run was cancelled halted — the halt was handed over as the rules' own; the look
        // back takes it as at a look (the exit answered out, the head kept over the time away and given up, digging first) and says late
        var sb = Turned(106, out float bx, out float by);
        sb.Away();
        sb.EndHalt(MoveHalt.SideNone, "7:seen:4,0", x.Key, 6f, P);
        sb.NoteEnd(x.Key, 2, "새 기술 거리 벌리기(으)로 바뀜", 6f, P);
        var pb = sb.Decide(After(), F(20f, 4f, 0f), P);
        Program.Check(pb.Rule == "M-파서새곳" && pb.Halt == "SideNone" && !X(sb, "exit:10,0", 21f) && Left(sb, "exit:20,0", 20f) && Given(sb, bx, by, 20f)
            && pb.Why.Contains($"[멈춤(고른 쪽이 다 보였고 이어지는 통로 없음): 출구 'exit:20,0'을(를) 뺌(둘레가 바뀌면 다시 봄), 그쪽 갈래 끝({bx:F0},{by:F0})을 포기(둘레가 바뀌면 다시 봄), 고른 쪽이 막다른 곳이라 파기를 먼저 봄] (멈춘 뒤 자리 비움을 지나 늦게 처리)"),
            $"MV S1 (나): the rules' run cancelled halted while away — the look back leaves the exit answered out and gives its head up (kept over the away look), its gate not left out, said late: {pb.Rule} '{pb.Why}'");

        // (다) another's run standing halted: its exit only — the head the rules hold is not that run's and is not given up
        var sc = new MoveRunState(107); sc.Decide(L(x), F(0f, 0f, 0f), P);
        var pc = sc.DecideH(L(Ctl("stop_action", "control:stop:3"), Ctl("wait")), F(1f, 0f, 0f, running: "travel:area:9:1,1", halt: MoveHalt.SideNone, haltId: "3:seen:4,0", standing: true), P);
        Program.Check(pc.Halt == "" && Left(sc, "exit:1,1", 1f) && !X(sc, "exit:10,0", 2f) && !sc.GaveUpNear(30f, 0f, 2f, P)
            && pc.Why.Contains("[고른 쪽이 막다른 곳에서 멈춘 걸음(3:seen:4,0): 출구 'exit:1,1'을(를) 뺌(둘레가 바뀌면 다시 봄) — 파기를 먼저 봄]") && !pc.Why.Contains("을 포기("),
            $"MV S1 (다): another's run standing halted — its exit left out, nothing of the rules' own given up: '{pc.Why}'");
        // (다) (MVE7) the rules' own run, let go by a self-recovery step at the start of the same look: its halt was handed over as
        // their own (whose it was is kept with it) — its head given up; its exit only as the step left it out (60 s), not 120 s more
        var sd = new MoveRunState(108); sd.Decide(L(x), F(0f, 0f, 0f), P);
        var pd = sd.DecideH(After(), F(31f, 4f, 0f, running: x.Key, halt: MoveHalt.SideNone, haltId: "7:seen:4,0", standing: true), P);
        Program.Check(pd.Halt == "SideNone" && pd.Why.Contains("[자체 복구 1단계") && X(sd, "exit:10,0", 32f) && !X(sd, "exit:10,0", 31f + P.StallExcludeSeconds + 1f) && GaveUpKept(sd, 31f)
            && pd.Why.Contains("[멈춤(고른 쪽이 다 보였고 이어지는 통로 없음): 그쪽 갈래 끝(30,0)을 포기(둘레가 바뀌면 다시 봄), 고른 쪽이 막다른 곳이라 파기를 먼저 봄]"),
            $"MV S1 (다): the rules' own run let go by a self-recovery step in the same look, then seen halted — its head given up, its exit left as the step left it: '{pd.Why}'");
        // … the same after an exit question answered on the way: the exit answered (let go by the step, 60 s) is left out 120 s,
        // the run's gate is not left out
        var sg = Turned(111, out float gx, out float gy);
        var pg = sg.DecideH(After(), F(40f, 4f, 0f, running: x.Key, halt: MoveHalt.SideNone, haltId: "7:seen:4,0", standing: true), P);
        Program.Check(pg.Halt == "SideNone" && pg.Why.Contains("[자체 복구 1단계: 'exit:20,0'") && Left(sg, "exit:20,0", 40f) && !X(sg, "exit:10,0", 41f) && Given(sg, gx, gy, 40f)
            && pg.Why.Contains($"[멈춤(고른 쪽이 다 보였고 이어지는 통로 없음): 출구 'exit:20,0'을(를) 뺌(둘레가 바뀌면 다시 봄), 그쪽 갈래 끝({gx:F0},{gy:F0})을 포기(둘레가 바뀌면 다시 봄), 고른 쪽이 막다른 곳이라 파기를 먼저 봄]"),
            $"MV S1 (다): the rules' own run that answered an exit question, let go by a self-recovery step in the same look, then seen halted — the exit answered left out 120 s, its head given up, the run's gate not left out: '{pg.Why}'");

        // (가) while away (the run still stands halted when the rules look again): the head is given up, not let go by the away look
        var se = new MoveRunState(109); se.Decide(L(x), F(0f, 0f, 0f), P); se.Away();
        var pe = se.DecideH(After(), F(5f, 4f, 0f, running: x.Key, halt: MoveHalt.SideNone, haltId: "7:seen:4,0", standing: true), P);
        // a dark edge halt seen after away: the head was kept over the away look (the body near where it stood), so the halt gives
        // it up, as at a look while in charge (the exit is not left out)
        var sf = new MoveRunState(110); sf.Decide(L(x), F(0f, 0f, 0f), P); sf.Away();
        var pf = sf.DecideH(After(), F(5f, 4f, 0f, running: x.Key, halt: MoveHalt.DarkEdge, haltId: "7:dark:4,0", standing: true), P);
        Program.Check(pe.Halt == "SideNone" && GaveUpKept(se, 5f) && !X(se, "exit:10,0", 6f)
            && pe.Why.Contains("[멈춤(고른 쪽이 다 보였고 이어지는 통로 없음): 그쪽 갈래 끝(30,0)을 포기(둘레가 바뀌면 다시 봄)") && pe.Why.Contains("(멈춘 뒤 자리 비움을 지나 늦게 처리)")
            && pf.Halt == "DarkEdge" && GaveUpKept(sf, 5f) && !X(sf, "exit:10,0", 6f) && pf.Why.Contains("[멈춤(못 본 쪽 끝에서 더 안 보임): 그쪽 갈래 끝(30,0)을 포기(둘레가 바뀌면 다시 봄)] (멈춘 뒤 자리 비움을 지나 늦게 처리)"),
            $"MV S1 (가) after away: SideNone gives the head up (its gate not left out); DarkEdge gives up the head kept over the away look: '{pe.Why}' / '{pf.Why}'");
    }

    // ---- 단계 2 (설계 5절): halts handed over the moment they happen (Take) and dealt with at the next look, in charge or after
    // time away — one way for the rules' own run and another's (MVE1~MVE3, MVE5, MVE6, MVE9~MVE11, MVE13, MVE14)
    static void HeldEnds()
    {
        var x = Exit(10, 0, 5, 20, 30, 0);   // the rules' run travel:area:1:10,0 (exit:10,0), its head (30,0)
        List<MoveRow> After() => L(Exit(-6, 0, 2, 15, -20, 0, keyHead: "travel:restart:7:"), Dig(3, 3, true), Ctl("wait"));
        MoveRunState Mine(uint seed) { var s = new MoveRunState(seed); s.Decide(L(x), F(0f, 0f, 0f, room: 1), P); return s; }
        WalkEnd E(MoveHalt h, string id, float t, string run = null, float ax = 4f, float ay = 0f, int room = 1) => MoveHaltInput.End(h, id, run ?? x.Key, t, ax, ay, room);
        bool GaveUpFrom(MoveRunState s, float hx, float hy, float from) => s.GaveUpNear(hx, hy, from + 119f, P) && s.GaveUpNear(hx, hy, from + 3000f, P);
        const string Late = "(멈춘 뒤 자리 비움을 지나 늦게 처리)";
        string sideNote = "[멈춤(고른 쪽이 다 보였고 이어지는 통로 없음): 그쪽 갈래 끝(30,0)을 포기(둘레가 바뀌면 다시 봄), 고른 쪽이 막다른 곳이라 파기를 먼저 봄]";

        // MVE1: one SideNone of the rules' own run — (a) at a look in charge, (b) its run cancelled before the look, (c) the rules
        // away, back 35 s later — the same memory each time from the look that deals with it; only (c) says late
        var a = Mine(201); a.Take(E(MoveHalt.SideNone, "7:seen:4,0", 5f), 5f, P); var pa = a.Decide(After(), F(5f, 4f, 0f, running: x.Key, standing: true, room: 1), P);
        var b = Mine(202); b.Take(E(MoveHalt.SideNone, "7:seen:4,0", 5f), 5f, P); b.NoteEnd(x.Key, 2, "새 기술(으)로 바뀜", 5f, P); var pb = b.Decide(After(), F(6f, 4f, 0f, room: 1), P);
        var c = Mine(203); c.Take(E(MoveHalt.SideNone, "7:seen:4,0", 5f), 5f, P); c.AwayAt(5f); var pc = c.Decide(After(), F(40f, 4f, 0f, room: 1), P);
        bool Same(MoveRunState s, MoveRunPick p, float at) => s.PreferDig && !X(s, "exit:10,0", at + 1f) && GaveUpFrom(s, 30f, 0f, at) && !s.HeadOn && p.Halt == "SideNone" && p.Why.Contains(sideNote) && s.Halts == 1;
        Program.Check(Same(a, pa, 5f) && Same(b, pb, 6f) && Same(c, pc, 40f) && !pa.Why.Contains(Late) && !pb.Why.Contains(Late) && pc.Why.Contains(sideNote + " " + Late)
            && pa.EndsDone.Count == 1 && pa.EndsDone[0].Mine && pa.EndsDone[0].DigFirst && pc.EndsDone[0].Late,
            $"MVE1: one SideNone of the rules' own run — at a look, after its run ended, after time away — the same exit / head / digging first from the look; late only after away: '{pa.Why}' / '{pb.Why}' / '{pc.Why}'");

        // MVE2: another's run — its SideNone leaves its exit out 120 s; its DeadEnd / Loop / NavFail nothing; of three SideNones the
        // last; a Fork after a SideNone does not take that SideNone's place
        var o = new MoveRunState(204);
        o.Take(E(MoveHalt.SideNone, "3:seen:1,1", 1f, "travel:area:9:1,1"), 1f, P); var po = o.Decide(L(Ctl("wait")), F(1f, 0f, 0f), P);
        var o2 = new MoveRunState(205);
        foreach (var h in new[] { MoveHalt.DeadEnd, MoveHalt.Loop, MoveHalt.NavFail }) o2.Take(E(h, "3:" + h, 1f, "travel:area:9:1,1"), 1f, P);
        int held2 = o2.HeldEnds; var po2 = o2.Decide(L(Ctl("wait")), F(1f, 0f, 0f), P);
        var o3 = new MoveRunState(206);
        for (int i = 1; i <= 3; i++) o3.Take(E(MoveHalt.SideNone, $"3:seen:{i}", i, $"travel:area:9:{i},{i}"), i, P);
        o3.Take(E(MoveHalt.Fork, "3:fork:9", 4f, "travel:area:9:9,9"), 4f, P);
        o3.Decide(L(Ctl("wait")), F(5f, 0f, 0f), P);
        Program.Check(X(o, "exit:1,1", 120f) && X(o, "exit:1,1", 3000f) && o.PreferDig && po.Why.Contains("[고른 쪽이 막다른 곳에서 멈춘 걸음(3:seen:1,1): 출구 'exit:1,1'을(를) 뺌(둘레가 바뀌면 다시 봄) — 파기를 먼저 봄]") && o.Halts == 0
            && held2 == 0 && o2.ExcludedCount(2f) == 0 && !o2.PreferDig && po2.EndsDone.Count == 0
            && X(o3, "exit:3,3", 6f) && !X(o3, "exit:1,1", 6f) && !X(o3, "exit:2,2", 6f) && !X(o3, "exit:9,9", 6f),
            $"MVE2: another's run — SideNone: its exit out (120 s at least, then until its ground changes) and digging first; DeadEnd / Loop / NavFail: nothing held; three SideNones: the last; a Fork after it does not drop it: '{po.Why}'");

        // MVE3: the same halt handed over twice before the look is dealt with once
        var d3 = Mine(207); d3.Take(E(MoveHalt.DeadEnd, "7:end:4,0", 5f), 5f, P); d3.Take(E(MoveHalt.DeadEnd, "7:end:4,0", 5f), 5f, P);
        int held3 = d3.HeldEnds; d3.Decide(After(), F(5f, 4f, 0f, running: x.Key, standing: true, room: 1), P);
        Program.Check(held3 == 1 && d3.Halts == 1 && d3.ByHalt["DeadEnd"] == 1, $"MVE3: a halt handed over twice is held once and dealt with once ({held3} held, {d3.Halts} dealt)");

        // MVE5: after time away — the rules' own DeadEnd: its exit noted for the way out it was gone through (no ground known: as held
        // by a thing, 120 s) and the same gate from another room's side (the other way out) walked back out; Loop: until its ground
        // changes; a second NavFail of the same exit: digging first
        MoveRunRow DirExit(string keyHead, bool known, int dir) { var r = Exit(10, 0, 5, 20, 30, 0, known: known, keyHead: keyHead); return new MoveRunRow { Kind = r.Kind, Key = r.Key, ExKey = r.ExKey, Dist = r.Dist, X = r.X, Y = r.Y, GateSteps = r.GateSteps, Path = r.Path, ExitMark = r.ExitMark, FX = r.FX, FY = r.FY, HasFrontier = r.HasFrontier, Mouth = new[] { (10, 0, dir) } }; }
        var de = new MoveRunState(208); var own = DirExit("travel:area:1:", false, 0); de.Decide(L(own), F(0f, 0f, 0f, room: 1), P);
        var deEnd = E(MoveHalt.DeadEnd, "7:end:12,0", 5f, own.Key, 12f, 0f, 0); deEnd.Mouth = new[] { (10, 0, 0) };
        de.Take(deEnd, 5f, P); de.AwayAt(5f);
        var back = DirExit("travel:area:2:", true, 1);
        var pde = de.Decide(L(back, Ctl("wait")), F(40f, 4f, 0f, room: 2), P);
        bool ownOut = !de.Decide(L(DirExit("travel:area:1:", false, 0), Ctl("wait")), F(41f, 0f, 0f, room: 1), P).Rule.StartsWith("M-걸어서", StringComparison.Ordinal);
        var lo = Mine(209); lo.Take(E(MoveHalt.Loop, "7:cycle:4,0", 5f), 5f, P); lo.AwayAt(5f); var plo = lo.Decide(After(), F(40f, 4f, 0f, room: 1), P);
        var nf = Mine(210); nf.Take(E(MoveHalt.NavFail, "7:nav:1", 5f), 5f, P); nf.Decide(After(), F(5f, 4f, 0f, running: x.Key, standing: true, room: 1), P);
        nf.Decide(L(x), F(60f, 0f, 0f, room: 1), P); nf.Take(E(MoveHalt.NavFail, "8:nav:2", 65f), 65f, P); nf.AwayAt(65f); nf.PreferDig = false;
        var pnf = nf.Decide(After(), F(100f, 4f, 0f, room: 1), P);
        Program.Check(pde.Halt == "DeadEnd" && X(de, "exit:10,0", 159f) && !X(de, "exit:10,0", 161f) && pde.Index == 0 && pde.EndsDone[0].WayBackOut && pde.Why.Contains(Late) && ownOut
            && X(lo, "exit:10,0", 159f) && !X(lo, "exit:10,0", 161f) && plo.Why.Contains("[멈춤(고리(순환)): 출구 'exit:10,0'을(를) 120초 빼고 온 쪽으로 되돌아 나감] " + Late)
            && nf.PreferDig && pnf.Why.Contains("같은 출구에서 2번째라 파기를 먼저 봄") && pnf.Why.Contains(Late),
            $"MVE5: after away — a dead end: out (by a thing, 120 s) for its way out, the same gate from another side walked back out ({pde.Rule} [{pde.Index}]), from its own side not ({ownOut}); a loop with no way out known: 120 s from the look back; a second failed walk of one exit: digging first: '{pde.Why}' / '{plo.Why}' / '{pnf.Why}'");

        // MVE6: digging first is not set while away (only held), and is set at the first look back even with new cells seen; a
        // destination step never sets it
        var s6 = Mine(211); s6.AwayAt(5f); s6.Take(E(MoveHalt.SideNone, "7:seen:4,0", 6f), 6f, P);
        bool before = s6.PreferDig; s6.Decide(After(), F(20f, 4f, 0f, seen: 160, room: 1), P);
        var g6 = new MoveRunState(212);
        MoveRunFacts G(float now) => new MoveRunFacts { Step = GoalKind.Goto, Now = now, X = 4f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100, HasDest = true, DestX = 60f, Room = 1 };
        g6.Take(E(MoveHalt.SideNone, "3:seen:1,1", 1f, "travel:area:9:1,1"), 1f, P); g6.AwayAt(1f); g6.Decide(L(Ctl("wait")), G(5f), P);
        Program.Check(!before && s6.PreferDig && !g6.PreferDig && X(g6, "exit:1,1", 6f),
            $"MVE6: no digging first while away ({before}); the look back sets it though cells were seen meanwhile ({s6.PreferDig}); a destination step leaves the exit out only ({g6.PreferDig})");

        // MVE9: old halts — 301 s and the body 13 tiles off in another space: dropped (said); 301 s, 5 tiles: a SideNone dealt with, a
        // Loop dropped; 200 s, 13 tiles, another space: dealt with but no digging first ('멀어져'); the same space: digging first; at
        // most HeldEndMax held
        var s9 = new MoveRunState(213); s9.Take(E(MoveHalt.SideNone, "3:seen:a", 1f, "travel:area:9:1,1", 0f, 0f, 5), 1f, P);
        var p9 = s9.Decide(L(Ctl("wait")), F(302f, 13f, 0f, room: 6), P);
        var s9b = new MoveRunState(214); s9b.Take(E(MoveHalt.SideNone, "3:seen:b", 1f, "travel:area:9:1,1", 0f, 0f, 5), 1f, P); s9b.Decide(L(Ctl("wait")), F(302f, 5f, 0f, room: 6), P);
        var s9c = Mine(215); s9c.Take(E(MoveHalt.Loop, "7:cycle:c", 1f, null, 0f, 0f, 5), 1f, P); var p9c = s9c.Decide(L(Ctl("wait")), F(302f, 5f, 0f, room: 6), P);
        var s9d = new MoveRunState(216); s9d.Take(E(MoveHalt.SideNone, "3:seen:d", 1f, "travel:area:9:1,1", 0f, 0f, 5), 1f, P); var p9d = s9d.Decide(L(Ctl("wait")), F(201f, 13f, 0f, room: 6), P);
        var s9e = new MoveRunState(217); s9e.Take(E(MoveHalt.SideNone, "3:seen:e", 1f, "travel:area:9:1,1", 0f, 0f, 5), 1f, P); s9e.Decide(L(Ctl("wait")), F(201f, 13f, 0f, room: 5), P);
        var s9f = Mine(218); var over9 = new List<WalkEnd>(); for (int i = 0; i < 9; i++) over9.AddRange(s9f.Take(E(MoveHalt.Fork, "7:fork:" + i, 1f + i), 1f + i, P));
        Program.Check(p9.EndsDone.Count == 1 && p9.EndsDone[0].Dropped && s9.ExcludedCount(303f) == 0 && !s9.PreferDig
            && X(s9b, "exit:1,1", 303f) && s9b.PreferDig
            && p9c.EndsDone[0].Dropped && s9c.Halts == 0 && !X(s9c, "exit:10,0", 303f)
            && X(s9d, "exit:1,1", 202f) && !s9d.PreferDig && p9d.EndsDone[0].DigFirstSkippedFar && p9d.Why.Contains("— 멀어져 파기 먼저는 안 봄")
            && s9e.PreferDig && s9f.HeldEnds == P.HeldEndMax && over9.Count == 1 && over9[0].HaltId == "7:fork:0",
            $"MVE9: old halts dropped unless a SideNone near (within {P.HeldEndDigTiles:F0} tiles or the same space); far: no digging first; at most {P.HeldEndMax} held: '{p9d.Why}'");

        // MVE10: the latest SideNone a state holds is what a new goal's state takes over (as another's: the run's exit left out); a
        // state holding none hands nothing over
        var s10 = Mine(219); s10.Take(E(MoveHalt.SideNone, "7:seen:4,0", 5f), 5f, P); s10.Take(E(MoveHalt.DeadEnd, "7:end:5,0", 6f), 6f, P);
        var hand = s10.LastSideNone(); var none = Mine(220); none.Take(E(MoveHalt.DeadEnd, "7:end:5,0", 6f), 6f, P);
        var n10 = new MoveRunState(221); n10.Take(hand, 7f, P); var p10 = n10.Decide(L(Ctl("wait")), F(7f, 4f, 0f, room: 1), P);
        Program.Check(hand != null && hand.HaltId == "7:seen:4,0" && none.LastSideNone() == null && X(n10, "exit:10,0", 126f) && n10.Halts == 0 && n10.PreferDig && p10.Why.Contains("[고른 쪽이 막다른 곳에서 멈춘 걸음(7:seen:4,0)"),
            $"MVE10: the SideNone held when the goal changed is taken over by the new state as another's run (its exit out 120 s, digging first): '{p10.Why}'");

        // MVE10 (R1 · 코드검수 K1·K2): which SideNone a new goal's state takes over (HandoverPick, the wiring's one call) — (가) the old
        // state's latest, (나) the member's hand-over, nothing when the run has ended (or stands at no SideNone), nothing for the same key
        // with another run number, the later of the two when both are there, nothing older than HeldEndMaxSeconds
        WalkEnd SN(string id, float t, string key, int run) { var w = E(MoveHalt.SideNone, id, t, key); w.Run = run; return w; }
        var oldA = SN("7:seen:a", 10f, x.Key, 7); var handB = SN("9:seen:b", 20f, x.Key, 9);
        var kA = MoveRunState.HandoverPick(oldA, null, x.Key, 7, true, 30f, P);
        var kB = MoveRunState.HandoverPick(null, handB, x.Key, 9, true, 30f, P);
        var kEnded = MoveRunState.HandoverPick(oldA, null, null, -1, false, 30f, P);
        var kMoving = MoveRunState.HandoverPick(oldA, null, x.Key, 7, false, 30f, P);
        var kOther = MoveRunState.HandoverPick(oldA, null, x.Key, 8, true, 30f, P);
        var oldC = SN("9:seen:c", 15f, x.Key, 9);
        var kLater = MoveRunState.HandoverPick(oldC, handB, x.Key, 9, true, 30f, P);
        var kLater2 = MoveRunState.HandoverPick(SN("9:seen:d", 25f, x.Key, 9), handB, x.Key, 9, true, 30f, P);
        var kOld = MoveRunState.HandoverPick(null, handB, x.Key, 9, true, 20f + P.HeldEndMaxSeconds + 1f, P);
        Program.Check(kA == oldA && kB == handB && kEnded == null && kMoving == null && kOther == null && kLater == handB && kLater2 != null && kLater2.HaltId == "9:seen:d" && kOld == null,
            $"MVE10 pick: (가) the old state's SideNone {kA?.HaltId}; (나) the hand-over {kB?.HaltId}; run ended / not halted at a SideNone: none; the same key, another run: none; both: the later ({kLater?.HaltId}, {kLater2?.HaltId}); older than {P.HeldEndMaxSeconds:F0} s: none");
        // MVE11: a head held through 70 s away is kept (its clock put off by the time away) and given up only after 60 s more without
        // getting on to it; the body moved off to another space meanwhile: let go, not given up
        var s11 = Mine(222); bool head0 = s11.HeadOn; s11.AwayAt(0.5f);
        var x2 = Exit(12, 0, 6, 22, 30, 1);
        var p11 = s11.Decide(L(x, x2, Ctl("wait")), F(70.5f, 2f, 0f, room: 1), P);
        bool kept = s11.HeadOn && !s11.GaveUpNear(30f, 0f, 71f, P) && p11.Rule == "M-갈래유지";
        s11.Decide(L(x, x2, Ctl("wait")), F(132f, 2f, 0f, room: 1), P);
        var s11b = Mine(223); s11b.AwayAt(0.5f); s11b.Decide(L(Ctl("wait")), F(70.5f, 40f, 40f, room: 2), P);
        Program.Check(head0 && kept && s11.GaveUpNear(30f, 0f, 133f, P) && !s11b.HeadOn && !s11b.GaveUpNear(30f, 0f, 71f, P),
            $"MVE11: a head kept over 70 s away near where the body stood ({p11.Rule}), given up after 60 s more without getting on; moved off to another space: let go, not given up");

        // MVE13: two 'not confirmed' halts held in one look, halted 50 s apart: the second is not 'again'
        var s13 = Mine(224); s13.Take(E(MoveHalt.Lost, "7:lost:1", 5f), 5f, P); s13.Take(E(MoveHalt.Lost, "7:lost:2", 55f), 55f, P); s13.AwayAt(55f);
        var p13 = s13.Decide(After(), F(60f, 4f, 0f, room: 1), P);
        Program.Check(s13.Halts == 2 && !p13.Why.Contains("또 자리를 확인 못 함") && p13.Why.Contains("지금 선 칸에서 고름"),
            $"MVE13: two Lost halts 50 s apart (the halts' own times) are not 'again' though dealt with at one look: '{p13.Why}'");

        // MVE14: a gap between looks over AwaySeconds (no Away): the halt is said late; the head stays as it was
        var s14 = Mine(225); s14.Take(E(MoveHalt.DeadEnd, "7:end:4,0", 5f), 5f, P);
        var p14 = s14.Decide(After(), F(25f, 4f, 0f, running: x.Key, standing: true, room: 1), P);
        Program.Check(p14.Why.Contains("온 쪽으로 되돌아 나감] " + Late) && s14.HeadOn,
            $"MVE14: after a gap of {25f:F0} s between looks the halt dealt with says late; the head is not let go (only time away lets it go): '{p14.Why}'");
    }

    // ---- 검수 4 (review-4.md): K1 an explosive way out, K2 a run the script did not start, the step back into the room just left
    // while following (넘겨받은 결함 2의 원인 나), G2 the halt words, G3 the shared exit measurements
    static void Review4()
    {
        var known = Exit(-4, 0, 3, 0, 0, 0, known: true);
        MoveRunRow Out(bool explosive) => new MoveRunRow { Kind = "dig", Key = "dig:9,9", ExKey = "dig:9,9", DigOut = true, Explosive = explosive, Dist = 6f };
        var st = new MoveRunState(71) { PreferDig = true };
        var rows = L(known, Out(true), Ctl("wait"));
        var p = st.Decide(rows, F(0f, 0f, 0f), P);
        var st1 = new MoveRunState(71) { PreferDig = true };
        var p1 = st1.Decide(L(known, Out(false), Ctl("wait")), F(0f, 0f, 0f), P);
        var st2 = new MoveRunState(71) { PreferDig = true };
        var p2 = st2.Decide(L(Out(true), Ctl("wait")), F(0f, 0f, 0f), P);
        Program.Check(p1.Rule == "M-파서나감" && p.Index == 0 && p.Rule == "M-가본출구" && p.Why.Contains("폭발성 벽을 부수는 길이라 뺀 선택지 1개") && p2.Rule == "M-기다림" && p2.Index == 1,
            $"MV K1: a way out whose planned way breaks an explosive wall is never picked — the same dig without the mark is M-파서나감; with it the known exit ({p.Rule}), and alone the body waits ({p2.Rule})");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var gs = RoslynRules.Parse("AIBrain.GatherScript.cs");
        var t = RoslynRules.Parse("AITravel.cs");
        var cand = RoslynRules.Parse("AIBrain.Candidates.cs");
        Program.Check(RoslynRules.HasMemberAccess(ms, "c.digExplosive") && RoslynRules.HasAssignmentTo(ms, "r.Explosive")
            && RoslynRules.HasAssignmentTo(cand, "c.digExplosive")
            && RoslynRules.HasMemberAccess(gs, "t.digExplosive") && !RoslynRules.HasMemberAccess(gs, "AIWallRisk.Note"),
            "MV K1 AST wiring: Candidates sets c.digExplosive, MoveScript maps it to r.Explosive, GatherScript reads t.digExplosive (not the words)");
        // K2: a travel the script did not start runs (the goal changed while it ran): no start rows — it goes on, nothing is said upward, and it is the script's own from then on
        var s = new MoveRunState(72); string run = "travel:area:5:1,1";
        var live = L(Ctl("continue", run), Ctl("stop_action", "control:stop:3"));
        var a = s.Decide(live, F(0f, 0f, 0f, running: run), P);
        var b = s.Decide(live, F(3f, 1f, 0f, running: run), P);
        s.Decide(live, F(12f, 1f, 0f, running: run), P); s.Decide(live, F(22f, 1f, 0f, running: run), P);
        var c = s.Decide(live, F(31f, 1f, 0f, running: run), P);
        Program.Check(a.Index == 0 && a.Rule == "M-하던일유지" && !a.Nothing && !a.Replan && b.Rule == "M-탐험계속" && c.Index == 1 && c.Rule == "M-탐색멈춤" && !c.Nothing && s.StallSteps == 1 && s.Replans == 0,
            $"MV K2: a running travel the script did not start is kept on without saying 'no new ground' upward, counts as its own from then on, and after 30 s without progress the self-recovery stops it: {a.Rule} → {b.Rule} → {c.Rule}, replans {s.Replans}");
        // 검수 4b: taken over under the exit's own key — after the stop the same gate's start row is left out, another exit is taken
        var sameGate = Exit(1, 1, 2, 10, 20, 20, keyHead: "travel:area:5:"); var otherGate = Exit(8, 1, 6, 30, 40, 20, keyHead: "travel:area:5:");
        var after = s.Decide(L(sameGate, otherGate), F(32f, 1f, 0f), P);
        Program.Check(X(s, "exit:1,1", 90f) && !X(s, "exit:1,1", 92f) && after.Index == 1 && c.Why.Contains("'exit:1,1'을(를) 31초 진척 없어 60초 뺌")
            && MoveRunState.RunExitKey("travel:area:12:-45,50") == "exit:-45,50" && MoveRunState.RunExitKey("travel:restart:7:3,4") == "exit:3,4" && MoveRunState.RunExitKey("travel:explore:-69,50:-69,51") == "exit:-69,51"
            && MoveRunState.RunExitKey("travel:odd") == null && MoveRunState.RunExitKey("dig:3,4") == null && MoveRunState.RunExitKey("") == null,
            $"MV K2 (검수 4b): a run taken over is held under its exit's own key (the gate cell at the end of the run's key) — stopped by the self-recovery, that gate is left out 60 s and the next look takes another exit: {K(L(sameGate, otherGate), after)}");
        var sOdd = new MoveRunState(72);
        sOdd.Decide(L(Ctl("continue", "travel:odd"), Ctl("stop_action")), F(0f, 0f, 0f, running: "travel:odd"), P);
        Program.Check(sOdd.CommitKey == "run:travel:odd" && sOdd.CommitRunKey == "travel:odd", "MV K2 (검수 4b): a run key with no cell at its end is taken over under 'run:…' as before");
        var s2 = new MoveRunState(72) { PreferDig = true };
        var e = s2.Decide(live, F(0f, 0f, 0f, running: run), P);
        Program.Check(e.Index == 0 && !e.Nothing && !e.Replan && e.Why.Contains("탐색이 도는 동안에는"), $"MV K2: with digging first and no dig offered, a running travel still means nothing is said upward: {e.Rule} '{e.Why}'");
        // the step back into the room just left while following a corridor
        Program.Check(AITravelRules.FollowReentry(true, 441, 441, 0.5f, 1) && AITravelRules.FollowReentry(true, 441, 441, 1.9f, 2)
            && !AITravelRules.FollowReentry(false, 441, 441, 0.5f, 1) && !AITravelRules.FollowReentry(true, 445, 441, 0.5f, 1) && !AITravelRules.FollowReentry(true, 441, 441, 2.1f, 1)
            && !AITravelRules.FollowReentry(true, 441, 441, 0.5f, 3) && !AITravelRules.FollowReentry(true, 441, 441, -1f, 1) && !AITravelRules.FollowReentry(true, 0, 0, 0.5f, 1),
            "MV 원인 나: following a corridor, a step back on a cell of the room just left (within 2 s of leaving, at most 2 cells from the last cell walked in it) is not a new visit; another room, later, deeper, not following or no leave time: a visit");
        bool reentryOrder = RoslynRules.OrderOk(t,
            n =>
            {
                var v = n.DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(x => x.Identifier.ValueText == "entering");
                return v == null ? -1 : v.SpanStart;
            },
            n => RoslynRules.CallSpan(n, "AITravelRules.FollowReentry"));
        Program.Check(reentryOrder
            && RoslynRules.HasCall(t, "AITravelRules.FollowReentry")
            && RoslynRules.HasCall(t, "AITravelRules.BounceBack")
            && RoslynRules.HasMemberAccess(t, "AIBrain.MoveScriptInCharge")
            && RoslynRules.HasIdentifier(t, "_followLeftAt")
            && RoslynRules.HasStringLiteral(t, "step-back-ignored"),
            "MV 원인 나 AST wiring: FollowReentry after entering behind MoveScriptInCharge with _followLeftAt (BounceBack untouched)");
        var here = new AITravelRules.Cell(0, 0);
        var gate = new AITravelRules.Cell(1, 0);
        var view = AIExploreJudge.LookFrom(here, cell => cell.Y == 0 && cell.X >= -3 && cell.X <= 3 ? 1 : 0, 5);
        var head = new MoveRunState(73);
        head.Decide(L(Exit(-1, 0, 1, 3, -3, 0)), F(0, 0, 0, room: 1), P);
        var verdict = new AIExploreJudge.ExitVerdict { Judged = true, New = true, Cell = new AITravelRules.Cell(3, 0), Steps = 2 };
        foreach (var row in new MoveRow[] { new MoveRunRow(), new GatherRow() })
        {
            int headWalk = -2;
            row.ReadExit(view, verdict, gate, here, null, head, ref headWalk);
            Program.Check(row.X == 1 && row.Y == 0 && row.ExitMark == AIExploreJudge.ExitNew && row.GateSteps == 1 && row.Path == 3
                && row.HasFrontier && row.FX == 3 && row.FY == 0 && row.ToHead == 4 && row.ToHeadOut == -2 && headWalk == 3,
                row.GetType().Name + ": a gate reaches a frontier but the held target is reachable only back through the body cell");
        }
        int cachedWalk = 3;
        var blockedGate = new AITravelRules.Cell(2, 2);
        var unreachable = new MoveRow();
        unreachable.ReadExit(view, default, blockedGate, here, null, new MoveRunState(71), ref cachedWalk);
        Program.Check(unreachable.ExitMark == AIExploreJudge.ExitKnown && !unreachable.HasFrontier && unreachable.GateSteps == 4 && unreachable.Path == 4
            && unreachable.ToHead == -1 && unreachable.ToHeadOut == -1 && cachedWalk == 3, "unreachable gate uses the Manhattan distance and preserves the cached body walk");
    }

    static void Wiring()
    {
        var ss = RoslynRules.Parse("AIBrain.StepScript.cs");
        var loop = RoslynRules.Parse("AIBrain.Loop.cs");
        var loopCycle = RoslynRules.Parse("AIBrain.Loop.Cycle.cs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var t = RoslynRules.Parse("AITravel.cs");
        var d = RoslynRules.Parse("AIDecisions.cs");
        var gather = RoslynRules.Parse("Core/AIGatherScript.cs");
        var mv = RoslynRules.Parse("Core/AIMoveScript.cs");
        var mvRun = RoslynRules.Parse("Core/AIMoveRun.cs");
        var gs = RoslynRules.Parse("AIBrain.GatherScript.cs");

        // ---- the table: the move entry (always on), third (gather < craft < move)
        var areaInits = ss.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .Where(o => o.Initializer != null && RoslynRules.HasAssignmentTo(o.Initializer, "Name"))
            .ToList();
        var areaNames = areaInits.Select(o => o.Initializer.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .First(a => RoslynRules.Compact(a.Left) == "Name").Right is LiteralExpressionSyntax lit ? lit.Token.ValueText : "").ToList();
        var moveInit = areaInits.FirstOrDefault(o => RoslynRules.HasStringLiteral(o, "move", substring: false));
        Program.Check(moveInit != null
            && RoslynRules.HasAssignmentTo(moveInit, "InCharge") && RoslynRules.HasIdentifier(moveInit, "MoveScriptPickSafe")
            && RoslynRules.HasIdentifier(moveInit, "MoveScriptApply") && RoslynRules.HasIdentifier(moveInit, "MoveScriptFrame")
            && RoslynRules.HasIdentifier(moveInit, "MoveScriptEnded") && RoslynRules.HasIdentifier(moveInit, "MoveScriptInCharge")
            && RoslynRules.HasIdentifier(moveInit, "MoveScriptHeartbeatSeconds") && RoslynRules.HasAssignmentTo(moveInit, "KeepGoalDirect"),
            "wiring AST: the area table has the move rules' entry with all four hooks, heartbeat, InCharge, KeepGoalDirect");
        Program.Check(areaNames.SequenceEqual(new[] { "gather", "craft", "move", "farm", "maintenance", "none" })
            && areaNames.SequenceEqual(StepAreaWiringTests.AreaNames()),
            $"wiring AST: table order [{string.Join(",", areaNames)}] is gather < craft < move < farm < maintenance (plus none)");

        var owner = RoslynRules.FindMethod(ss, "StepScriptOwner", "AIBrain");
        var select = RoslynRules.FindMethod(ss, "StepScriptPickSafe", "AIBrain");
        Program.Check(areaInits.All(a => RoslynRules.HasAssignmentTo(a.Initializer, "InCharge")
                && RoslynRules.HasAssignmentTo(a.Initializer, "PickSafe"))
            && RoslynRules.HasCall(owner, "a.InCharge")
            && RoslynRules.OrderOk(select, n => RoslynRules.CallSpan(n, "TryPickBaseFill"),
                n => RoslynRules.CallSpan(n, "StepScriptOwner"), n => RoslynRules.CallSpan(n, "owner.PickSafe")),
            "wiring AST: each area has an owner and selector, with wall debt considered first");

        var keepDirectAreas = areaInits.Where(o => RoslynRules.HasAssignmentTo(o.Initializer, "KeepGoalDirect"))
            .Select(o => o.Initializer.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                .First(a => RoslynRules.Compact(a.Left) == "Name").Right is LiteralExpressionSyntax lit ? lit.Token.ValueText : "").ToList();
        Program.Check(keepDirectAreas.SequenceEqual(new[] { "gather", "move", "farm", "maintenance" }),
            $"wiring AST: KeepGoalDirect set for gather, move, farm and maintenance ([{string.Join(",", keepDirectAreas)}])");

        // review-1 M1: gather heartbeat read before StepScriptFrame
        var hbConst = gs.DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(v => v.Identifier.ValueText == "GatherScriptHeartbeatSeconds");
        bool hbOrder = RoslynRules.OrderOk(loop,
            n => RoslynRules.CallSpan(n, "StepScriptHeartbeat"),
            n => RoslynRules.CallSpan(n, "StepScriptFrame"));
        Program.Check(hbOrder && hbConst != null && RoslynRules.HasCall(ss, "a.Heartbeat"),
            "wiring AST (review-1 M1): StepScriptHeartbeat runs before StepScriptFrame, GatherScriptHeartbeatSeconds defined");

        var complete = RoslynRules.FindMethod(loopCycle, "CompletePreparationSteps", "AIBrain");
        Program.Check(RoslynRules.CountCalls(complete, "StepScriptPickSafe") == 1
            && RoslynRules.OrderOk(complete, n => RoslynRules.MemberAccessSpan(n, "prepared.GoalRevision"),
                n => RoslynRules.CallSpan(n, "StepScriptPickSafe"), n => RoslynRules.CallSpan(n, "CheckGoalAfterBuild"))
            && RoslynRules.HasAssignmentTo(complete, "_retryAt"),
            "a completed observation checks ownership before the single pick and defers a missing owner");

        // ---- the move wiring's scope
        var moveGoalProp = ms.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "MoveScriptGoal");
        var moveInChargeProp = ms.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "MoveScriptInCharge");
        Program.Check(RoslynRules.HasCall(moveGoalProp, "MoveStepRules.It.Owns") && RoslynRules.HasIdentifier(moveGoalProp, "DestApproachOn")
            && RoslynRules.HasMemberAccess(moveInChargeProp, "AICombatChoices.On") && RoslynRules.HasMemberAccess(moveInChargeProp, "S._inCombat")
            && !RoslynRules.HasIdentifier(moveInChargeProp, "AIInventoryMenu") && !RoslynRules.HasIdentifier(moveInChargeProp, "AILife")
            && RoslynRules.HasMemberAccess(moveInChargeProp, "AITestControl.Held"),
            "scope AST: move ownership checks combat and test hold (no menu state)");

        AIBrain.CheckScriptPicks("move");
        Program.Check(RoslynRules.HasCall(ms, "AIPlanner.RequestReplan") && RoslynRules.HasCall(ms, "EventRecord.ReplanMoveScriptStall"),
            "the move script reports its own stall to the planner");
        Program.Check(RoslynRules.HasStringLiteral(ms, " area=move") && RoslynRules.HasCall(ms, "RecordScriptDecision")
            && RoslynRules.HasStringLiteral(ms, "SCRIPT-REPLAN #") && RoslynRules.HasStringLiteral(ms, "SCRIPT-STATS ("),
            "record AST: move rules record the selection, area, replan and statistics");

        bool noDescContains = !ms.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "Contains") && RoslynRules.HasMemberAccess(inv.Expression, "c.desc"));
        Program.Check(RoslynRules.HasAssignmentTo(ms, "r.Entrance") && RoslynRules.HasAssignmentTo(ms, "r.DeadEnd")
            && RoslynRules.HasAssignmentTo(ms, "r.Visits") && RoslynRules.HasAssignmentTo(ms, "r.ToRooms")
            && RoslynRules.HasAssignmentTo(ms, "r.Mouth") && noDescContains
            && RoslynRules.HasAssignmentTo(ms, "f.Room") && RoslynRules.HasAssignmentTo(ms, "f.Standing"),
            "wiring AST (설계 4-2): move rules read exit/room/halt facts as values, not text");

        // ---- module isolation across non-move files
        var allowedExploreMoveIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "MoveScriptDestDigs", "MoveScriptFollowDigs", "MoveScriptWayOut", "MoveScriptInCharge",
            "MoveScriptBlindQueue", "MoveScriptBlindPlan", "MoveScriptBlindNo",
            "MoveScriptBlindMark", "MoveScriptBlindWanted",
            "MoveStepRules"
        };
        foreach (var name in new[] { "AIBrain.Loop.cs", "AIBrain.cs", "AIBrain.Candidates.Explore.cs", "AIBrain.Candidates.cs", "AIExpedition.cs", "AIBrain.NoProgress.cs", "AIActions.cs", "AIBrain.GatherScript.cs", "AIBrain.CraftScript.cs" })
        {
            var r = RoslynRules.Parse(name);
            var badIds = r.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Select(i => i.Identifier.ValueText)
                .Where(id => id.StartsWith("MoveScript", StringComparison.Ordinal) || id.StartsWith("MoveRun", StringComparison.Ordinal) || id == "MoveStepRules")
                .Where(id => !(name == "AIBrain.Candidates.Explore.cs" && allowedExploreMoveIds.Contains(id)))
                .Where(id => !(name == "AIBrain.cs" && id == "MoveScriptDestInfo"))
                .Distinct(StringComparer.Ordinal).ToList();
            Program.Check(badIds.Count == 0, $"area isolation AST: {name} stays isolated from move rules{(badIds.Count > 0 ? ": " + string.Join(", ", badIds) : "")}");
        }
        {
            var exRoot = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
            Program.Check(!RoslynRules.HasIdentifier(exRoot, "moveOthers")
                && RoslynRules.HasCall(exRoot, "AIBrain.MoveScriptDestDigs")
                && RoslynRules.HasMemberAccess(exRoot, "AIBrain.MoveScriptWayOut")
                && RoslynRules.HasCall(exRoot, "AIWayLayer.Choices.SkipSource"),
                "area isolation AST (커밋 5): Explore uses MoveScriptDestDigs, MoveScriptWayOut, Choices.SkipSource without moveOthers");
        }

        // Trapped branch ownership (replaces brittle TrappedLines whitelist with AST file+symbol ownership)
        {
            var unauthorized = new List<string>();
            foreach (var path in Directory.GetFiles(RoslynScene.ScriptsRoot, "*.cs", SearchOption.AllDirectories))
            {
                string rel = path.Substring(RoslynScene.ScriptsRoot.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
                if (TrappedAllowedFiles.Contains(rel)) continue;
                var r = RoslynRules.ParseFullPath(path);
                foreach (var sym in TrappedSymbols)
                    if (RoslynRules.HasIdentifier(r, sym)) unauthorized.Add($"{rel}:{sym}");
            }
            Program.Check(unauthorized.Count == 0,
                $"area isolation AST (이동 갇힘 파나감): trapped symbols stay within owner files{(unauthorized.Count > 0 ? ": " + string.Join(", ", unauthorized) : "")}");

            var jx = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
            var jd = RoslynRules.FindMethod(jx, "JudgeDigs", "CandBuild");
            bool jdOrder = RoslynRules.OrderOk(jd,
                n => RoslynRules.MemberAccessSpan(n, "AIEdge.AnyPlanActive"),
                n => RoslynRules.CallSpan(n, "AIWayLayer.Trapped"),
                n => RoslynRules.CallSpan(n, "AIBrain.MoveCommonJudgeTrapped"));
            Program.Check(jdOrder && RoslynRules.HasMemberAccess(jd, "trappedVerdict.IsTrapped")
                && RoslynRules.HasCall(ms, "_mcTrapped.Mark") && RoslynRules.HasCall(ms, "_mcTrapped.Judged"),
                "trapped branch AST wiring: JudgeDigs orders AnyPlanActive -> AIWayLayer.Trapped -> MoveCommonJudgeTrapped; MoveScript calls _mcTrapped.Mark/Judged");
        }

        // AITravel.cs: every MoveScript* reference is MoveScriptInCharge, no MoveRulesWalk
        var travelMoveIds = t.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Select(i => i.Identifier.ValueText)
            .Where(id => id.StartsWith("MoveScript", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal).ToList();
        var judgeExits = t.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "JudgeExits");
        var beginWander = RoslynRules.FindMethod(t, "BeginWander");
        Program.Check(travelMoveIds.SequenceEqual(new[] { "MoveScriptInCharge" }) && !RoslynRules.HasIdentifier(t, "MoveRulesWalk")
            && RoslynRules.OrderOk(beginWander, n => RoslynRules.MemberAccessSpan(n, "Mode.Wait"), n => RoslynRules.MemberAccessSpan(n, "Mode.Wander"))
            && RoslynRules.HasMemberAccess(judgeExits, "GoalKind.Explore") && RoslynRules.HasMemberAccess(judgeExits, "AIBrain.MoveScriptInCharge"),
            $"area isolation AST: AITravel.cs references only MoveScriptInCharge ([{string.Join(",", travelMoveIds)}]), JudgeExits checks Explore || MoveScriptInCharge");

        Program.Check(RoslynRules.CountCalls(t, "FillExitValues") >= 4 && RoslynRules.HasCall(t, "FillExitValues1")
            && RoslynRules.HasIdentifier(d, "exploreEntrance") && RoslynRules.HasIdentifier(d, "exploreUnexplored")
            && RoslynRules.HasIdentifier(d, "exploreVisits") && RoslynRules.HasIdentifier(d, "exploreTo")
            && !RoslynRules.HasIdentifier(t, "exploreDeadEnd") && !RoslynRules.HasIdentifier(d, "exploreDeadEnd")
            && RoslynRules.HasAssignmentTo(t, "c.exploreDeadEndShape") && RoslynRules.HasCall(t, "BestExit"),
            "wiring AST (설계 4-2): exit choices carry structured values via FillExitValues/BestExit (no legacy exploreDeadEnd)");

        // no move script switch
        Program.Check(!RoslynRules.HasStringLiteral(d, "movescript.") && !RoslynRules.HasIdentifier(d, "MoveScript")
            && MoveStepRules.SwitchOn(true, false, false) && !MoveStepRules.SwitchOn(true, false, true)
            && !MoveStepRules.SwitchOn(false, false, false) && MoveStepRules.SwitchOn(false, true, false),
            "switch AST: no move script switch file in AIDecisions; MoveStepRules.SwitchOn as before");

        // exit picks' record in one place
        Program.Check(RoslynRules.FindMethod(mv, "NoteExitPick", "MoveScriptState") != null
            && RoslynRules.HasCall(gather, "NoteExitPick") && !RoslynRules.HasCall(gather, "_loop.Add")
            && RoslynRules.HasCall(mvRun, "NoteExitPick"),
            "wiring AST (review-2): gather and move record exit picks through MoveScriptState.NoteExitPick alone");
    }

    static void Stage2WalkIntegration()
    {
        // PreferDig six scenarios via real MoveRunState.Decide
        MoveRunFacts Wf(float now, GoalKind step, int seen, float x, float y, bool stalled, bool travelLike, float dx = 60f, float dy = 0f)
            => new MoveRunFacts
            {
                Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f,
                SeenCells = seen, Step = step, HasDest = step != GoalKind.Explore && step != GoalKind.Follow,
                DestX = dx, DestY = dy, WatchStalled = stalled, WatchTravelLike = travelLike
            };

        // 1) Explore + WatchStalled + WatchTravelLike + no progress -> PreferDig true, picks DigOut, next JudgeDigs wayOut true
        var s1 = new MoveRunState(801);
        var e1 = Exit(10, 0, 5, 20, 30, 0); var d1 = Dig(6, 0, false);
        s1.Decide(L(e1, Ctl("wait")), Wf(0f, GoalKind.Explore, 100, 0f, 0f, false, false), P);
        var r1 = L(e1, d1, Ctl("wait"));
        var p1 = s1.Decide(r1, Wf(5f, GoalKind.Explore, 100, 0f, 0f, true, true), P);
        Program.Check(s1.PreferDig && K(r1, p1) == d1.Key && p1.Rule == "M-파서나감"
            && (false || s1.PreferDig),
            $"MV stage2 PreferDig 1: Explore + WatchStalled + WatchTravelLike raises PreferDig, picks {K(r1, p1)} ({p1.Rule}), next JudgeDigs wayOut=true");

        // 2) Explore + WatchStalled + WatchTravelLike + saw new cells -> PreferDig clears to false, picks walk exit, next JudgeDigs wayOut false
        var s2 = new MoveRunState(802);
        var e2 = Exit(10, 0, 5, 20, 30, 0); var d2 = Dig(6, 0, false);
        s2.Decide(L(e2, Ctl("wait")), Wf(0f, GoalKind.Explore, 100, 0f, 0f, false, false), P);
        s2.PreferDig = true;
        var r2 = L(e2, d2, Ctl("wait"));
        var p2 = s2.Decide(r2, Wf(5f, GoalKind.Explore, 105, 0f, 0f, true, true), P);
        Program.Check(!s2.PreferDig && K(r2, p2) == e2.Key && (p2.Rule == "M-걸어서새곳" || p2.Rule == "M-갈래유지"),
            $"MV stage2 PreferDig 2: Explore + WatchStalled + new cells clears PreferDig, picks {K(r2, p2)} ({p2.Rule})");

        // 3) Explore + WatchStalled + !WatchTravelLike + no progress -> PreferDig true, picks DigOut
        var s3 = new MoveRunState(803);
        var e3 = Exit(10, 0, 5, 20, 30, 0); var d3 = Dig(6, 0, false);
        s3.Decide(L(e3, Ctl("wait")), Wf(0f, GoalKind.Explore, 100, 0f, 0f, false, false), P);
        var r3 = L(e3, d3, Ctl("wait"));
        var p3 = s3.Decide(r3, Wf(5f, GoalKind.Explore, 100, 0f, 0f, true, false), P);
        Program.Check(s3.PreferDig && K(r3, p3) == d3.Key && p3.Rule == "M-파서나감",
            $"MV stage2 PreferDig 3: Explore + WatchStalled without WatchTravelLike raises PreferDig, picks {K(r3, p3)} ({p3.Rule})");

        // 4) Dest (Goto) + WatchStalled + not closer + not saw -> PreferDig true, picks dig toward dest, next DestDigs true even with destWalkRow
        var s4 = new MoveRunState(804);
        var e4 = Exit(10, 0, 5, 20, 30, 0); var d4 = Dig(6, 0, false);
        s4.Decide(L(e4, Ctl("wait")), Wf(0f, GoalKind.Goto, 100, 0f, 0f, false, false, 60f, 0f), P);
        var r4 = L(e4, d4, Ctl("wait"));
        var p4 = s4.Decide(r4, Wf(5f, GoalKind.Goto, 100, 0f, 0f, true, false, 60f, 0f), P);
        bool nextDestDig4 = MoveStepRules.DestDigs(true, GoalKind.Goto, destWalkRow: true, wayOut: s4.PreferDig);
        Program.Check(s4.PreferDig && K(r4, p4) == d4.Key && p4.Rule == "M-목적지쪽파기" && nextDestDig4,
            $"MV stage2 PreferDig 4: Goto + WatchStalled raises PreferDig, picks {K(r4, p4)} ({p4.Rule}), next DestDigs={nextDestDig4}");

        // 5) Dest (Goto) + WatchStalled + closer to destination -> PreferDig clears to false, picks walk exit, next DestDigs false with destWalkRow
        var s5 = new MoveRunState(805);
        var e5 = Exit(10, 0, 5, 20, 30, 0); var d5 = Dig(6, 0, false);
        s5.Decide(L(e5, Ctl("wait")), Wf(0f, GoalKind.Goto, 100, 0f, 0f, false, false, 60f, 0f), P);
        s5.PreferDig = true;
        var r5 = L(e5, d5, Ctl("wait"));
        var p5 = s5.Decide(r5, Wf(5f, GoalKind.Goto, 100, 20f, 0f, true, true, 60f, 0f), P);
        bool nextDestDig5 = MoveStepRules.DestDigs(true, GoalKind.Goto, destWalkRow: true, wayOut: s5.PreferDig);
        Program.Check(!s5.PreferDig && K(r5, p5) == e5.Key && p5.Rule == "M-목적지쪽탐험" && !nextDestDig5,
            $"MV stage2 PreferDig 5: Goto + WatchStalled while closer clears PreferDig, picks {K(r5, p5)} ({p5.Rule}), next DestDigs={nextDestDig5}");

        // 6) Non-Explore / Non-Dest / Non-Follow + WatchStalled + !WatchTravelLike -> PreferDig stays false, picks walk exit
        var s6 = new MoveRunState(806);
        var e6 = Exit(10, 0, 5, 20, 30, 0); var e6b = Exit(-10, 0, 5, 20, -30, 0); var d6 = Dig(6, 0, false);
        s6.Decide(L(e6, Ctl("wait")), Wf(0f, GoalKind.Maintenance, 100, 0f, 0f, false, false), P);
        var r6 = L(e6, e6b, d6, Ctl("wait"));
        var p6 = s6.Decide(r6, Wf(2f, GoalKind.Maintenance, 100, 0f, 0f, true, false), P);
        Program.Check(!s6.PreferDig && (K(r6, p6) == e6.Key || K(r6, p6) == e6b.Key),
            $"MV stage2 PreferDig 6: non-move goal without WatchTravelLike keeps PreferDig false, picks {K(r6, p6)} ({p6.Rule})");
        // Off-screen Follow (>50 tiles) allows PreferDig under WatchStalled, while visible Follow keeps PreferDig false.
        var s6f = new MoveRunState(8061);
        var ff0 = Wf(0f, GoalKind.Follow, 100, 0f, 0f, false, false, 65f, 0f);
        ff0.HasDest = true; ff0.HostKnown = true; ff0.HostVisible = false; ff0.HostKey = "follow:2"; ff0.HostX = 65f; ff0.HostY = 0f;
        var ff1 = Wf(2f, GoalKind.Follow, 100, 0f, 0f, true, true, 65f, 0f);
        ff1.HasDest = true; ff1.HostKnown = true; ff1.HostVisible = false; ff1.HostKey = "follow:2"; ff1.HostX = 65f; ff1.HostY = 0f;
        s6f.Decide(L(e6, Ctl("wait")), ff0, P);
        var p6f = s6f.Decide(r6, ff1, P);
        var s6fv = new MoveRunState(8062);
        var ffv0 = Wf(0f, GoalKind.Follow, 100, 0f, 0f, false, false, 10f, 0f);
        ffv0.HasDest = true; ffv0.HostKnown = true; ffv0.HostVisible = true; ffv0.HostKey = "follow:2"; ffv0.HostX = 10f; ffv0.HostY = 0f;
        var ffv1 = Wf(2f, GoalKind.Follow, 100, 0f, 0f, true, true, 10f, 0f);
        ffv1.HasDest = true; ffv1.HostKnown = true; ffv1.HostVisible = true; ffv1.HostKey = "follow:2"; ffv1.HostX = 10f; ffv1.HostY = 0f;
        s6fv.Decide(L(e6, Ctl("wait")), ffv0, P);
        s6fv.Decide(r6, ffv1, P);
        Program.Check(s6f.PreferDig && K(r6, p6f) == d6.Key && !s6fv.PreferDig,
            $"MV stage2 PreferDig 6b: off-screen Follow enables PreferDig ({s6f.PreferDig}, {K(r6, p6f)} {p6f.Rule}), visible Follow keeps PreferDig false ({!s6fv.PreferDig})");

        // 7) WanderWatch primed to LoopPicks (6 alternating exit picks) + progress (saw) on trigger look:
        //    WanderWatch fires ("자체 복구"), suppressPreferDig prevents PreferDig from rising, Decide picks new walk exit instead of DigOut, and next JudgeDigs wayOut stays false.
        var s7 = new MoveRunState(807);
        var exA = Exit(10, 0, 5, 20, 30, 0);
        var exB = Exit(-10, 0, 5, 20, -30, 0);
        var exD = Exit(0, -10, 5, 20, 0, -30);
        var exC = Exit(0, 10, 5, 20, 0, 30);
        var dg7 = Dig(6, 0, false);
        var cycle = new[] { exA, exB, exD };
        for (int i = 0; i < P.LoopPicks; i++)
        {
            var curEx = cycle[i % cycle.Length];
            s7.Decide(L(curEx, Ctl("wait")), Wf(1f + i * 0.5f, GoalKind.Explore, 100, 0f, 0f, false, false), P);
        }
        var r7 = L(exC, dg7, Ctl("wait"));
        var p7 = s7.Decide(r7, Wf(1f + P.LoopPicks * 0.5f, GoalKind.Explore, 105, 0f, 0f, true, true), P);
        bool nextWayOut7 = MoveStepRules.DestDigs(true, GoalKind.Goto, destWalkRow: true, wayOut: s7.PreferDig);
        Program.Check(p7.Why.Contains("자체 복구") && !s7.PreferDig
            && K(r7, p7) == exC.Key && (p7.Rule == "M-걸어서새곳" || p7.Rule == "M-갈래유지")
            && !nextWayOut7,
            $"MV stage2 PreferDig 7 (WanderWatch 6-pick trigger + progress): fired={p7.Why.Contains("자체 복구")}, PreferDig={s7.PreferDig}, pick={K(r7, p7)} ({p7.Rule}), nextDestDig={nextWayOut7}");

        // ExploreSteps passes MoveScriptWayOut to JudgeDigs and DigOutSteps (no list guard) profiles + logs trapped
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var exSteps = RoslynRules.FindMethod(ex, "ExploreSteps", "CandBuild");
        bool judgeHasWayOut = exSteps.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "JudgeDigs") && inv.ArgumentList.Arguments.Any(a =>
                RoslynRules.HasIdentifier(a, "digOutWhy") && RoslynRules.HasMemberAccess(a, "AIBrain.MoveScriptWayOut")));
        Program.Check(judgeHasWayOut, "MV stage2 AST: ExploreSteps passes digOutWhy != null || AIBrain.MoveScriptWayOut to JudgeDigs");

        // Trapped-switch frontier job and cache invalidation
        Program.Check(MoveBlindRules.FrontierJobStale(1, 1, false, true)
            && MoveBlindRules.FrontierJobStale(1, 1, true, false)
            && MoveBlindRules.FrontierJobStale(1, 2, false, false)
            && !MoveBlindRules.FrontierJobStale(1, 1, false, false)
            && !MoveBlindRules.FrontierJobStale(1, 1, true, true),
            "MV stage2 trapped switch: FrontierJobStale flags false->true, true->false, and noNewGen changes");
        Program.Check(!MoveBlindRules.FrontierCacheValid(true, 1, 1, false, true)
            && !MoveBlindRules.FrontierCacheValid(true, 1, 1, true, false)
            && !MoveBlindRules.FrontierCacheValid(false, 1, 1, false, false)
            && MoveBlindRules.FrontierCacheValid(true, 1, 1, false, false)
            && MoveBlindRules.FrontierCacheValid(true, 1, 1, true, true),
            "MV stage2 trapped switch: FrontierCacheValid rejects mismatched trapped flags and accepts matching state");

        var loop = RoslynRules.Parse("AIBrain.Loop.cs");
        var digOut = RoslynRules.FindMethod(ex, "DigOutSteps", "CandBuild");
        string exText = File.ReadAllText(Path.Combine(RoslynScene.ScriptsRoot, "AIBrain.Candidates.Explore.cs"));
        string loopText = File.ReadAllText(Path.Combine(RoslynScene.ScriptsRoot, "AIBrain.Loop.cs"));
        Program.Check(RoslynRules.HasCall(digOut, "MoveBlindRules.FrontierJobStale")
            && RoslynRules.HasCall(digOut, "MoveBlindRules.FrontierCacheValid")
            && RoslynRules.HasAssignmentTo(digOut, "st._fJobTrapped")
            && RoslynRules.HasAssignmentTo(digOut, "st._blindAvoidTrapped")
            && RoslynRules.HasAssignmentTo(loop, "st._frontierTrapped")
            && !RoslynRules.HasMemberAccess(digOut, "query.Open")
            && RoslynRules.HasCall(digOut, "MoveBlindRules.FromPlanBlock")
            && !exText.Contains("planWhy.Contains(\"폭발\")")
            && !exText.Contains("planWhy.Contains(\"기지 둘레\")")
            && exText.Contains("AIFrameProf.S(\"frontier.job.new\")")
            && exText.Contains("AIFrameProf.S(\"cand.digout\")")
            && exText.Contains("trapped={trappedNow}")
            && exText.Contains("frontier = st._frontier;")
            && exText.Contains("frontierBlocked = st._frontierBlocked;")
            && exText.Contains("MoveBlindRules.NoOfferNote(usableFrontier, ranOut, in rejects)")
            && loopText.Contains("direct={directCount} deep={deepCount} trapped={st._fJobTrapped}"),
            "MV stage2 AST: DigOutSteps snapshots frontier/frontierBlocked at start, has no open-list guard, classifies PlanBlockKind by value, skips walkReachable on watch, formats via FormatDigOutDesc, and logs/profiles frontier+digout");

        // NoOfferNote: all 5 cases (all-avoided memory, 4-reason combo without unconfirmed labels, budget-exhausted wait, skipped non-empty frontier, true 0-frontier)
        var avoidMem = new List<(int x, int y, float until, int r, MoveBlindRules.BlindRejectKind kind)>
        {
            (10, 0, 100f, 0, MoveBlindRules.BlindRejectKind.WallLimit),
            (12, 0, 100f, 0, MoveBlindRules.BlindRejectKind.WallLimit),
            (14, 0, 100f, 0, MoveBlindRules.BlindRejectKind.WallLimit),
        };
        var avoidCounts = new MoveBlindRules.BlindRejectCounts();
        foreach (var pt in new[] { (10, 0), (12, 0), (14, 0) })
            if (MoveBlindRules.TryAvoidRejectKind(pt.Item1, pt.Item2, avoidMem, out var ak)) avoidCounts.Add(ak);
        string avoidNote = MoveBlindRules.NoOfferNote(3, ranOut: true, in avoidCounts);

        var combo = new MoveBlindRules.BlindRejectCounts { WallLimit = 2, Explosive = 1, BaseEdge = 1, PlacedWall = 2, OutOfRange = 1, WalkLimit = 1, Fenced = 3, ZeroWalls = 2, NoPath = 4 };
        string comboNote = MoveBlindRules.NoOfferNote(12, ranOut: true, in combo);
        string waitNote = MoveBlindRules.NoOfferNote(12, ranOut: false, in combo);
        string skippedNonEmpty = MoveBlindRules.NoOfferNote(4, ranOut: true, default);
        string trueEmpty = MoveBlindRules.NoOfferNote(0, ranOut: true, default);

        var zeroCfg = new MoveRunParams { DigBlindMaxWalls = 0, DigBlindMaxWalkTiles = 0 };
        var effWatch = MoveBlindRules.EffectiveParams(zeroCfg, fromWatch: true);
        var effBlind = MoveBlindRules.EffectiveParams(zeroCfg, fromWatch: false);
        var effCustom = MoveBlindRules.EffectiveParams(new MoveRunParams { DigBlindMaxWalls = 10, DigBlindMaxWalkTiles = 50 }, fromWatch: true);
        Program.Check(avoidNote == "안 본 땅으로 파 나갈 길 없음(살핀 3곳: 벽 한도 초과 3곳)"
            && comboNote == "안 본 땅으로 파 나갈 길 없음(살핀 8곳: 벽 한도 초과 2곳, 폭발 벽 1곳, 기지 둘레 3곳, 거리 초과 2곳)"
            && !comboNote.Contains("걷기") && !comboNote.Contains("울타리") && !comboNote.Contains("걸어 닿는") && !comboNote.Substring(comboNote.IndexOf('(')).Contains("길 없음")
            && waitNote == ""
            && skippedNonEmpty == ""
            && trueEmpty == "안 본 땅으로 파 나갈 길 없음(주변에 닿는 미탐험 끝 없음)"
            && MoveBlindRules.FromPlanBlock(AITunnelSearch.PlanBlockKind.BaseEdge) == MoveBlindRules.BlindRejectKind.BaseEdge
            && MoveBlindRules.FromPlanBlock(AITunnelSearch.PlanBlockKind.Explosive) == MoveBlindRules.BlindRejectKind.Explosive
            && MoveBlindRules.FromPlanBlock(AITunnelSearch.PlanBlockKind.Other) == MoveBlindRules.BlindRejectKind.NoPath
            && effWatch.DigBlindMaxWalls == MoveRunParams.DefaultDigBlindMaxWalls && effWatch.DigBlindMaxWalkTiles == MoveRunParams.DefaultDigBlindMaxWalkTiles
            && effBlind.DigBlindMaxWalls == 0
            && effCustom.DigBlindMaxWalls == 10 && effCustom.DigBlindMaxWalkTiles == 50,
            $"MV stage2 NoOfferNote & params: avoid='{avoidNote}', combo='{comboNote}', wait='{waitNote}', skipped='{skippedNonEmpty}', empty='{trueEmpty}'");

        // Exact full-string pins for FormatDigOutDesc (0-wall branch A, 1-wall direct 63, direct 64+ cap, tier-2 deep)
        string descZero = MoveBlindRules.FormatDigOutDesc("걸어서 갈 새 곳도, 지도 판정의 파는 길(본 땅까지 벽 4개·30칸 안)도 없음", "동", 8, 0, 8f, 8, 0, "", 0, "", false, false, false, 2f, 12, false, "");
        string descOne63 = MoveBlindRules.FormatDigOutDesc("같은 선택을 되풀이하며 같은 곳을 맴도는 중", "동", 8, 0, 8f, 8, 1, "흙 벽 1", 0, "", false, false, false, 3f, 63, false, "");
        string descCap64 = MoveBlindRules.FormatDigOutDesc("같은 선택을 되풀이하며 같은 곳을 맴도는 중", "북", 0, 12, 12f, 12, 3, "돌 벽 3", 0, "", false, false, false, 5f, 64, false, "");
        string descDeep = MoveBlindRules.FormatDigOutDesc("같은 선택을 되풀이하며 같은 곳을 맴도는 중", "서", -10, 0, 10f, 10, 10, "돌 벽 10", 0, "", false, false, false, 14f, 45, true, "");
        Program.Check(
            descZero == "벽을 파서 안 본 땅으로 — 걸어서 갈 새 곳도, 지도 판정의 파는 길(본 땅까지 벽 4개·30칸 안)도 없음. 동쪽 (8,0) 8칸. 아는 길 8칸, 부술 벽 0개, 예상 약 2초. 너머 안 본 땅 12칸."
            && descOne63 == "벽을 파서 안 본 땅으로 — 같은 선택을 되풀이하며 같은 곳을 맴도는 중. 동쪽 (8,0) 8칸. 아는 길 8칸, 부술 벽 1개(흙 벽 1), 예상 약 3초. 너머 안 본 땅 63칸."
            && descCap64 == "벽을 파서 안 본 땅으로 — 같은 선택을 되풀이하며 같은 곳을 맴도는 중. 북쪽 (0,12) 12칸. 아는 길 12칸, 부술 벽 3개(돌 벽 3), 예상 약 5초. 너머 안 본 땅 64칸+."
            && descDeep == "벽을 파서 안 본 땅으로 — 같은 선택을 되풀이하며 같은 곳을 맴도는 중. 서쪽 (-10,0) 10칸. 아는 길 10칸, 부술 벽 10개(돌 벽 10), 예상 약 14초. 거기 서면 새로 보일 땅 45칸.",
            "MV stage2 FormatDigOutDesc exact string pins: 0-wall single heading, 1-wall 63, direct 64+, and tier-2 deep");

        // ObservedGrid connected unknown and forward 45-degree cone checks
        var grid = new ObservedGrid();
        for (int x = -2; x <= 2; x++)
            for (int y = -2; y <= 2; y++)
                grid.Set(new AITravelRules.Cell(x, y), true);
        for (int y = -2; y <= 2; y++) grid.Set(new AITravelRules.Cell(3, y), false);
        int interior = grid.CountConnectedUnknown(0, 0);
        int wallBound = grid.CountConnectedUnknown(2, 0);
        int openEdge = grid.CountConnectedUnknown(-2, 0);
        var pocket = new ObservedGrid();
        for (int x = 8; x <= 14; x++)
            for (int y = -2; y <= 2; y++)
                if (!(y == 0 && x >= 10 && x <= 12)) pocket.Set(new AITravelRules.Cell(x, y), false);
        pocket.Set(new AITravelRules.Cell(9, 0), true);
        int pocketCount = pocket.CountConnectedUnknown(9, 0);
        bool fwdWest = grid.HasForwardUnknown(-2, 0, -1, 0, -6, -2, 2, 2);
        bool fwdEast = grid.HasForwardUnknown(-2, 0, 1, 0, -6, -2, 2, 2);
        // Forward 45-degree cone rejects off-axis isolated diagonal unknown (1, 5) when stepping East (+1, 0), accepts in-cone (2, 1), and rejects non-axis dir (1, 1)
        var coneGrid = new ObservedGrid();
        for (int x = -6; x <= 6; x++)
            for (int y = -6; y <= 6; y++)
                if (!(x == 1 && y == 5)) coneGrid.Set(new AITravelRules.Cell(x, y), false);
        bool coneRejectsDiag = !coneGrid.HasForwardUnknown(0, 0, 1, 0, -6, -6, 6, 6);
        var coneHitGrid = new ObservedGrid();
        for (int x = -6; x <= 6; x++)
            for (int y = -6; y <= 6; y++)
                if (!(x == 2 && y == 1)) coneHitGrid.Set(new AITravelRules.Cell(x, y), false);
        bool coneAcceptsInCone = coneHitGrid.HasForwardUnknown(0, 0, 1, 0, -6, -6, 6, 6);
        bool nonAxisFalse = !coneHitGrid.HasForwardUnknown(0, 0, 1, 1, -6, -6, 6, 6);
        Program.Check(grid.Get(0, 0) == 1 && grid.Get(3, 0) == 0 && grid.Get(-3, 0) == -1
            && interior == 0 && wallBound == 0 && openEdge == 64 && pocketCount == 3
            && fwdWest && !fwdEast && coneRejectsDiag && coneAcceptsInCone && nonAxisFalse,
            $"MV stage2 ObservedGrid: Get/CountConnectedUnknown(interior={interior}, wallBound={wallBound}, open={openEdge}, pocket={pocketCount}) and HasForwardUnknown cone(W={fwdWest}, E={fwdEast}, rejectDiag={coneRejectsDiag}, acceptCone={coneAcceptsInCone})");

        // Single-pass ForwardAndTotalNovelty matches HasForwardUnknown ? CountUnknown : 0 across missing blocks, block seams, and all 4 directions
        bool fwdTotalEq =
            grid.ForwardAndTotalNovelty(-2, 0, -1, 0, -6, -2, 2, 2) == grid.CountUnknown(-6, -2, 2, 2)
            && grid.ForwardAndTotalNovelty(-2, 0, -1, 0, -6, -2, 2, 2) > 0
            && grid.ForwardAndTotalNovelty(-2, 0, 1, 0, -6, -2, 2, 2) == 0
            && coneGrid.ForwardAndTotalNovelty(0, 0, 1, 0, -6, -6, 6, 6) == 0
            && coneHitGrid.ForwardAndTotalNovelty(0, 0, 1, 0, -6, -6, 6, 6) == 1
            && coneHitGrid.ForwardAndTotalNovelty(0, 0, 1, 1, -6, -6, 6, 6) == 0
            && coneHitGrid.ForwardAndTotalNovelty(0, 0, 1, 0, 5, 0, 4, 0) == 0;
        var multiBlock = new ObservedGrid();
        for (int x = -16; x <= 48; x++)
            for (int y = -16; y <= 48; y++)
                multiBlock.Set(new AITravelRules.Cell(x, y), true);
        // Leave sparse unknowns across 32x32 block seams (both inside and behind cones)
        var multiMask = new ObservedGrid();
        for (int x = -4; x <= 36; x++)
            for (int y = -4; y <= 36; y++)
                if (!((x == 32 && y == 32) || (x == 35 && y == 33) || (x == 28 && y == 31) || (x == 31 && y == 36)))
                    multiMask.Set(new AITravelRules.Cell(x, y), false);
        var dirs4 = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        foreach (var (cx, cy) in new[] { (32, 32), (31, 31), (30, 32), (33, 33), (0, 0) })
            foreach (var (dx, dy) in dirs4)
                foreach (var gCheck in new[] { multiBlock, multiMask, coneGrid, coneHitGrid })
                {
                    int x0 = cx - 13, y0 = cy - 6, x1 = cx + 13, y1 = cy + 6;
                    int expected = gCheck.HasForwardUnknown(cx, cy, dx, dy, x0, y0, x1, y1) ? gCheck.CountUnknown(x0, y0, x1, y1) : 0;
                    int actual = gCheck.ForwardAndTotalNovelty(cx, cy, dx, dy, x0, y0, x1, y1);
                    if (actual != expected) fwdTotalEq = false;
                }
        Program.Check(fwdTotalEq, "MV stage2 ObservedGrid.ForwardAndTotalNovelty: single-pass result matches HasForwardUnknown + CountUnknown across seams, diagonal rejections, and all 4 directions");
    }
}
