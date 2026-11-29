using System;

// 모드성능 S3 (work/2026-11/2026-11-23-모드성능-설계/design.md 4-2 3, 5-1): Core/AIPathLanes.cs — the path worker's frame budget
// (combat lane first, it may borrow the preparations' share; the others only what is left of Path(T)), the PATH 30 s line, and
// AIPrepQueue.Borrow (the preparations rest by what the combat lane borrowed; the starve guard still stands).
public static class PathLanesTests
{
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;
    public static void Run()
    {
        // ---------------------------------------------------------------- PL1 the lanes of one frame
        {
            var l = new AIPathLanes();
            double path = AIPrepBudget.Path(1000.0 / 120), prep = AIPrepBudget.Prep(1000.0 / 120);   // 0.833 / 1.25
            l.BeginFrame(1, path, prep);
            bool start = Near(l.Allow(AIPathLane.Combat), path + prep) && Near(l.Allow(AIPathLane.Background), path);
            l.Used(AIPathLane.Combat, 1.5);   // the path budget first, then 0.667 borrowed
            bool borrowed = Near(l.Borrowed, 1.5 - path) && Near(l.Allow(AIPathLane.Background), 0) && Near(l.Allow(AIPathLane.Combat), path + prep - 1.5);
            l.BeginFrame(2, path, prep);
            l.Used(AIPathLane.Background, 0.5);
            bool bg = Near(l.Borrowed, 0) && Near(l.Allow(AIPathLane.Background), path - 0.5) && Near(l.Allow(AIPathLane.Combat), path - 0.5 + prep);
            l.Used(AIPathLane.Background, 1.0);   // one step past the budget (not cut): no borrowing for the background
            bool over = Near(l.Borrowed, 0) && Near(l.Allow(AIPathLane.Background), 0) && Near(l.Allow(AIPathLane.Combat), prep);
            string turns = ""; for (int i = 0; i < 6; i++) turns += l.FirstOf(AIPathLane.Background, 3);
            Program.Check(start && borrowed && bg && over && turns == "012012",
                $"PL1. 120 Hz: combat may use path 0.83 + prep 1.25 ms, the background 0.83; combat's 1.5 ms takes the path budget then borrows 0.67 (the background then waits); a background step past the budget borrows nothing; the first job of a lane rotates ({turns})");
        }
        // ---------------------------------------------------------------- PL2 the preparations rest by the borrowed ms
        {
            var q = new AIPrepQueue();
            var field = q.Add(false, 0); var fight = q.Add(true, 0);
            double B = 1.25;
            q.Borrow(1, B);   // the combat lane took the whole share of frame 1
            bool fieldWaits = !q.Allow(field, 1, B, out _, out _, out var w1) && w1 == AIPrepQueue.Why.CombatFirst;   // (a combat prep alive: it waits anyway)
            bool fightRuns = q.Allow(fight, 1, B, out double fl, out _, out _) && Near(fl, AIPrepBudget.Combat(B));
            q.Remove(fight);
            q.Borrow(2, 0.5);
            bool part = q.Allow(field, 2, B, out double fl2, out double cap2, out _) && Near(fl2, B - 0.5) && Near(cap2, B - 0.5);
            q.Used(field, 2, 0.75);
            // borrowed whole for 31 frames: denied (Budget) 30 times, then the starve guard gives half of the whole budget
            int denied = 0; bool starved = false; double half = 0;
            for (int f = 3; f < 40 && !starved; f++)
            {
                q.Borrow(f, B);
                if (q.Allow(field, f, B, out double fl3, out _, out var w3)) { starved = w3 == AIPrepQueue.Why.Starved; half = fl3; q.Used(field, f, fl3); }
                else denied++;
            }
            bool otherFrame = Near(q.BorrowedAt(1000), 0);
            Program.Check(fieldWaits && fightRuns && part && denied == AIPrepBudget.StarveFrames && starved && Near(half, B / 2) && otherFrame,
                $"PL2. AIPrepQueue.Borrow: a combat prep keeps its own 2.5 ms pool; 0.5 ms borrowed leaves the field prep 0.75; borrowed whole, the field prep is denied {denied} frames, then gets the starve half {half:F3} ms; another frame borrows nothing");
        }
        // ---------------------------------------------------------------- PL3 the PATH line
        {
            var l = new AIPathLanes(); var w = new AIPathWindow();
            l.BeginFrame(1, 0.83, 1.25); l.Used(AIPathLane.Combat, 2.0); w.Frame(l, new[] { false, false, true }, false);
            l.BeginFrame(2, 0.83, 1.25); l.Used(AIPathLane.Background, 0.5); w.Frame(l, null, false);
            l.BeginFrame(3, 0.83, 1.25); l.Used(AIPathLane.Background, 1.2); w.Frame(l, null, true);
            string line = w.LineAndReset(30, "home ready=3");
            string empty = w.LineAndReset(30, "");
            Program.Check(line == "PATH 30s: combat frames=1 ms=2.0 max=2.00 waits=0 | walk frames=0 ms=0.0 max=0.00 waits=0 | bg frames=2 ms=1.7 max=1.20 waits=1 | borrow frames=1 ms=1.2 max=1.17 over=1 | home ready=3"
                && empty.StartsWith("PATH 30s: combat frames=0 ms=0.0") && !w.Any,
                "PL3. the PATH line: per lane frames / ms / longest / waits, the borrowed ms, frames over; a fresh window after: " + line);
        }
    }
}
