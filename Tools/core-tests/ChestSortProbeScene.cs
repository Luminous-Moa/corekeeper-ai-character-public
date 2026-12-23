using System;
using System.Collections.Generic;

// Minimal stand-ins for running the real AIShare.ChestSort.cs ChestPlaceCheck / Judge
// extracted into namespace ChestSortProbeScene via SrcCut.
namespace ChestSortProbeScene
{
    public sealed class World { }
    public enum ObjectID { None, InventoryChest, CopperOre, Wood }

    public static class AITestSwitches
    {
        public static bool ChestSortActive;
    }

    public sealed class AIGoal
    {
        public ObjectID item = ObjectID.InventoryChest;
        public string source = "llm:Alice#1";
    }

    public sealed class AIAgent
    {
        public string Name = "Alice";
        public static AIAgent Cur = new AIAgent();
    }

    public static class AIPlayerSpikeMod
    {
        public static readonly List<string> Logs = new List<string>();
        public static void Log(string msg) => Logs.Add(msg);
        public static void LogError(string msg, Exception e = null) => Logs.Add("ERR: " + msg);
    }

    public static class AIFrameProf
    {
        private sealed class Dummy : IDisposable { public void Dispose() { } }
        public static IDisposable S(string name) => new Dummy();
    }

    public static class AIChestSortBase
    {
        public static ShareBase Base;
        public static bool HasBase = true;

        public static bool BaseAt(float x, float y, out ShareBase b)
        {
            b = Base;
            return HasBase;
        }
    }

    public static partial class AIShare
    {
        public static long NowMsValue = 1_000_000L;
        private static long NowMs => NowMsValue;

        public static bool IsChestItem(World server, ObjectID id) => id == ObjectID.InventoryChest;

        public static void Reset()
        {
            AITestSwitches.ChestSortActive = true;
            AIAgent.Cur = new AIAgent { Name = "Alice" };
            AIPlayerSpikeMod.Logs.Clear();
            AIChestSortBase.Base = new ShareBase("base", true, 0, 0);
            AIChestSortBase.HasBase = true;
            NowMsValue = 1_000_000L;
            ChestPlacingBoard.Shared.Clear();
            ChestSkipRepeat.Shared.Clear();
        }
    }
}
