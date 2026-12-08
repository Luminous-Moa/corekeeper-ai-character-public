using System;

public struct ChestApproachState
{
    public int GoalRev;
    public bool Active;
    public int X, Y;

    public string Label => $"지목 상자 ({X},{Y})";

    public void Clear()
    {
        GoalRev = -1;
        Active = false;
        X = 0;
        Y = 0;
    }
}

// Pure latch and exit rules for approaching a directly named chest when no errand route is cached.
public static class AIChestApproachRules
{
    // Evaluates the latch once per build. When the goal revision changes, clears prior state,
    // records the new revision, and evaluates this build immediately.
    // Only routeSteps >= 0 hands back to the chest errand; routeSteps < 0 activates approach when eligible.
    public static bool BeginBuild(ref ChestApproachState state, int goalRev, bool eligible, int x, int y, int routeSteps)
    {
        if (state.GoalRev != goalRev)
        {
            state.Clear();
            state.GoalRev = goalRev;
        }
        if (!eligible)
        {
            state.Active = false;
            return false;
        }
        if (routeSteps >= 0)
        {
            state.Active = false;
            state.X = x;
            state.Y = y;
            return false;
        }
        state.Active = true;
        state.X = x;
        state.Y = y;
        return true;
    }

    // Returns true when approach is exhausted and should hand off to CraftScript blocked handling.
    // Returns false for intermediate replan notices while an active walk remains.
    public static bool ShouldBlock(bool replan, bool nothing, bool destRestWait, bool hasActiveWalk, bool usedUp)
    {
        return replan && (nothing || destRestWait || !hasActiveWalk || usedUp);
    }

    // Rewrites MoveRun's goto replan text into a chest-approach block reason without the waiting tail.
    public static string FormatBlockReason(string replanReason, int x, int y)
    {
        string text = (replanReason ?? "").Trim();
        if (text.StartsWith("가기:", StringComparison.Ordinal))
            text = "지목 상자 접근:" + text.Substring("가기:".Length);
        else if (text.Length == 0)
            text = $"지목 상자 접근: 지목 상자 ({x},{y})까지 갈 길을 찾지 못함";
        else if (!text.StartsWith("지목 상자 접근:", StringComparison.Ordinal))
            text = "지목 상자 접근: " + text;

        int tail = text.IndexOf(" 스크립트는 답을 기다리는 동안 ", StringComparison.Ordinal);
        if (tail >= 0) text = text.Substring(0, tail).TrimEnd();
        return text;
    }
}
