using System;
using System.Collections.Generic;
using System.Linq;

public static class ApproachSearchTests
{
    public static void Run()
    {
        var calls = new List<int>();
        var hit = new object();
        int success = -1;
        object Attempt(int tile, out string why) { calls.Add(tile); why = "tried " + tile; return tile == success ? hit : null; }
        var result = AIApproachSearch.FirstOfThree<int, object>(new List<int>(), Attempt, out int stand, out string why);
        Program.Check(result == null && calls.Count == 0 && stand == 0 && why == "설 수 있는 아는 칸이 없음", "approach: empty list keeps the initial reason and default stand");
        var stands = new List<int> { 10, 20, 30, 40 };
        success = 10;
        result = AIApproachSearch.FirstOfThree<int, object>(stands, Attempt, out stand, out why);
        Program.Check(ReferenceEquals(result, hit) && calls.SequenceEqual(new[] { 10 }) && stand == 10 && why == "tried 10", "approach: first success stops further attempts");
        calls.Clear(); success = 30;
        result = AIApproachSearch.FirstOfThree<int, object>(stands, Attempt, out stand, out why);
        Program.Check(ReferenceEquals(result, hit) && calls.SequenceEqual(new[] { 10, 20, 30 }) && stand == 30 && why == "tried 30", "approach: third succeeds after exactly two failures");
        calls.Clear(); success = 40;
        result = AIApproachSearch.FirstOfThree<int, object>(stands, Attempt, out stand, out why);
        Program.Check(result == null && calls.SequenceEqual(new[] { 10, 20, 30 }) && stand == 30 && why == "tried 30", "approach: fourth is not tried; last attempted stand/reason survive failure");
        calls.Clear();
        result = AIApproachSearch.FirstOfThree<int, object>(new[] { 7, 8 }, Attempt, out stand, out why);
        Program.Check(result == null && calls.SequenceEqual(new[] { 7, 8 }) && stand == 8 && why == "tried 8", "approach: short lists stop at their own length");
        var expected = new InvalidOperationException("attempt failed");
        object Throw(int tile, out string note) { note = "before throw"; throw expected; }
        bool propagated = false;
        try { AIApproachSearch.FirstOfThree<int, object>(stands, Throw, out _, out _); }
        catch (InvalidOperationException e) { propagated = ReferenceEquals(e, expected); }
        Program.Check(propagated, "approach: attempt exceptions propagate unchanged");

        // Accept filter skips rejected partial plans (ShutLeg / noCloser / nearFront / !FrontAtEdge) and selects next usable stand;
        // all-rejected returns null while preserving rejectWhy and unseenBlocked/anyCapped.
        var badPlans = new[]
        {
            (name: "ShutLeg", partial: true, shutLeg: true, noCloser: false, frontAtEdge: true, nearFront: false, unseen: false, words: "막다른 구역"),
            (name: "noCloser", partial: true, shutLeg: false, noCloser: true, frontAtEdge: true, nearFront: false, unseen: false, words: "물 막힘"),
            (name: "nearFront", partial: true, shutLeg: false, noCloser: false, frontAtEdge: true, nearFront: true, unseen: true, words: "앞길 미관측"),
            (name: "!FrontAtEdge", partial: true, shutLeg: false, noCloser: false, frontAtEdge: false, nearFront: false, unseen: true, words: "창 안 끝"),
        };
        var goodPlans = new[]
        {
            (name: "full", partial: false, shutLeg: false, noCloser: false, frontAtEdge: false, nearFront: false, unseen: false, words: ""),
            (name: "edge-clean", partial: true, shutLeg: false, noCloser: false, frontAtEdge: true, nearFront: false, unseen: false, words: ""),
        };
        bool AcceptPlan((string name, bool partial, bool shutLeg, bool noCloser, bool frontAtEdge, bool nearFront, bool unseen, string words) p)
            => AIDestApproachRules.CanUseApproachRoute(true, p.partial, p.shutLeg, p.noCloser, p.frontAtEdge, p.nearFront);
        string RejectWhy((string name, bool partial, bool shutLeg, bool noCloser, bool frontAtEdge, bool nearFront, bool unseen, string words) p, string fallback)
            => AIDestApproachRules.FormatRouteRejectWhy(true, p.noCloser, p.shutLeg, p.words, fallback);

        bool skipBadThenGoodOk = true;
        foreach (var bad in badPlans)
        {
            foreach (var good in goodPlans)
            {
                var tried = new List<int>();
                var r = AIApproachSearch.FirstOfThree<int, Box>(
                    new[] { 1, 2, 3 },
                    (int tile, out string note) =>
                    {
                        tried.Add(tile);
                        note = "";
                        return new Box(tile == 1 ? bad : good);
                    },
                    out int picked, out string pickedWhy,
                    b => AcceptPlan(b.Plan),
                    (b, fb) => RejectWhy(b.Plan, fb));
                if (r == null || picked != 2 || !tried.SequenceEqual(new[] { 1, 2 }))
                    skipBadThenGoodOk = false;
            }
        }
        Program.Check(skipBadThenGoodOk, "approach: FirstOfThree skips rejected partial stand 1 (ShutLeg/noCloser/nearFront/!FrontAtEdge) and picks usable stand 2 (full/edge-clean)");

        // All 3 stands rejected -> returns null, preserves reject reason and unseen/capped state.
        var capTried = new List<int>();
        var allBad = AIApproachSearch.FirstOfThreeCapped<int, Box>(
            new[] { 11, 22, 33, 44 },
            (int tile, out string note, out bool capped) =>
            {
                capTried.Add(tile);
                note = "";
                capped = false;
                if (tile == 11) return new Box(badPlans[0]);
                if (tile == 22) return new Box(badPlans[2]); // nearFront + unseen=true
                return new Box(badPlans[1]); // noCloser
            },
            out int badStand, out string badWhy, out bool anyUnseen,
            b => AcceptPlan(b.Plan),
            (b, fb) => RejectWhy(b.Plan, fb),
            b => b.Plan.unseen);
        string expectedLastWhy = AIWayMemory.EnclosedWords("물 막힘");
        Program.Check(allBad == null && capTried.SequenceEqual(new[] { 11, 22, 33 }) && badStand == 33 && badWhy == expectedLastWhy && anyUnseen,
            $"approach: FirstOfThreeCapped with all 3 stands rejected returns null, keeps reject reason ('{badWhy}') and unseenBlocked ({anyUnseen})");

        // Direct move route rules accept in-window unseen-frontier legs while keeping ShutLeg/noCloser/seen-dead-end rejected.
        bool directFull = AIDestApproachRules.CanUseDirectMoveRoute(true, partial: false, shutLeg: false, noCloser: false, frontAtEdge: false, nearFront: false, frontUnseen: false);
        bool directEdge = AIDestApproachRules.CanUseDirectMoveRoute(true, partial: true, shutLeg: false, noCloser: false, frontAtEdge: true, nearFront: false, frontUnseen: false);
        bool directNearUnseen = AIDestApproachRules.CanUseDirectMoveRoute(true, partial: true, shutLeg: false, noCloser: false, frontAtEdge: true, nearFront: true, frontUnseen: true);
        bool directInsideUnseen = AIDestApproachRules.CanUseDirectMoveRoute(true, partial: true, shutLeg: false, noCloser: false, frontAtEdge: false, nearFront: true, frontUnseen: true);
        bool directShut = AIDestApproachRules.CanUseDirectMoveRoute(true, partial: true, shutLeg: true, noCloser: false, frontAtEdge: true, nearFront: false, frontUnseen: true);
        bool directNoCloser = AIDestApproachRules.CanUseDirectMoveRoute(true, partial: true, shutLeg: false, noCloser: true, frontAtEdge: true, nearFront: false, frontUnseen: true);
        bool directInsideSeen = AIDestApproachRules.CanUseDirectMoveRoute(true, partial: true, shutLeg: false, noCloser: false, frontAtEdge: false, nearFront: true, frontUnseen: false);
        Program.Check(directFull && directEdge && directNearUnseen && directInsideUnseen && !directShut && !directNoCloser && !directInsideSeen,
            $"approach: CanUseDirectMoveRoute 7 combinations full={directFull} edge={directEdge} nearUnseen={directNearUnseen} insideUnseen={directInsideUnseen} shut={directShut} noCloser={directNoCloser} insideSeen={directInsideSeen}");
    }

    private sealed class Box
    {
        public readonly (string name, bool partial, bool shutLeg, bool noCloser, bool frontAtEdge, bool nearFront, bool unseen, string words) Plan;
        public Box((string name, bool partial, bool shutLeg, bool noCloser, bool frontAtEdge, bool nearFront, bool unseen, string words) plan) { Plan = plan; }
    }
}
