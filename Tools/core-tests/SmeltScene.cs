// Minimal game-API stand-ins for running the real AISmelt.Confirmed, OrderBack, Back, PickWaitOver, PickupAfterStep,
// and GoalDone production methods extracted into namespace SmeltScene.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace SmeltScene
{
    public sealed class World { }
    public struct Entity { }
    public enum ObjectID { None = 0, CopperBar, CopperOre, IronBar, IronOre, Furnace }
    public enum GoalKind { None = 0, Smelt }
    public enum SkillStatus { Idle = 0, Running = 1, Done = 2 }

    public sealed class AIGoal
    {
        public GoalKind kind = GoalKind.Smelt;
        public ObjectID item = ObjectID.CopperBar;
        public int count;
        public string mode = "take";
        public string where = "";
        public bool whereExplicit, byCode;
        public string source = "llm:claude#1";
        public string Text = "smelt CopperBar";
    }

    public static class AIGoals
    {
        public static AIGoal Goal = new AIGoal();
        public static int GoalRevision = 1;
    }

    public static class AIExperience
    {
        public static void FacilityOk(AIGoal goal, string mode, string item, string where) { }
    }

    public class AISkill { public SkillStatus Status; }
    public sealed class SmeltSkill : AISkill { }

    public static class AIBody
    {
        public static AISkill Current;
    }

    public struct FrameProfScope : IDisposable { public void Dispose() { } }
    public static class AIFrameProf
    {
        public static FrameProfScope S(string name) => default;
        public static FrameProfScope D(string group, string part) => default;
    }

    public static class AITestSwitches
    {
        public static bool ShareEmpty = false;
    }

    public static class AIAgent
    {
        public sealed class Member { public string Name = "Claude"; }
        public static readonly Member Cur = new Member();
    }

    public static class AIPlayerSpikeMod
    {
        public static readonly List<string> Logs = new List<string>();
        public static readonly List<string> Errors = new List<string>();
        public static void Log(string msg) => Logs.Add(msg);
        public static void LogError(string msg, Exception e) => Errors.Add(msg + ": " + e?.Message);
    }

    public static class AIMemory
    {
        public static void MarkDirty() { }
    }

    public static class AIShare
    {
        public static bool SmeltOrderOn = true;
        public static SmeltOrderBook Order = new SmeltOrderBook();
        public static ShareRegistry Registry = new ShareRegistry();
        public static readonly Dictionary<string, int> ChestStock = new Dictionary<string, int>(StringComparer.Ordinal);
        public static readonly List<(string item, int n)> LastStepOwed = new List<(string, int)>();

        public static void Reset()
        {
            SmeltOrderOn = true;
            Order = new SmeltOrderBook();
            Registry = new ShareRegistry();
            ChestStock.Clear();
            LastStepOwed.Clear();
        }

        public static void OrderReserved(string item, string station, out List<(string chest, int cut, int whole)> chests, out int inBag, out string bagChest)
        {
            string me = AIAgent.Cur.Name;
            var st = new ShareStock { ChestsKnown = true };
            foreach (var kv in ChestStock) st.InChest[kv.Key] = kv.Value;
            chests = Registry.OrderDeposits(me, item, st, station);
            inBag = Registry.OrderOwedFor(me, item, station);
            bagChest = Registry.OrderOwedChest(me, item, station);
        }

        public static int Whole(List<(string chest, int cut, int whole)> chests)
        {
            int n = 0;
            if (chests != null) foreach (var c in chests) n += c.whole;
            return n;
        }

        public static void TakeSeen(string key) { }
        public static OwedBatchSnap NoteOwedOrder(string item, SmeltOrderTook took, string where, string toChest) => new OwedBatchSnap(item, 1, new[] { new OwedPartSnap("other", 1, true, false) });
        public static OwedBatchSnap NoteOwed(string item, int owed, string where, string toChest, bool clear) => new OwedBatchSnap(item, owed, new[] { new OwedPartSnap("", owed, false, true) });
        public static void MarkStepOwed(IList<(string item, int n)> items, string station = null)
        {
            LastStepOwed.Clear();
            if (items != null) LastStepOwed.AddRange(items);
        }
    }

    public static partial class AISmelt
    {
        public sealed class Known
        {
            public string key;
            public ObjectID id = ObjectID.Furnace;
            public SmeltView view;
            public int2 tile;
        }

        public sealed class Selection
        {
            public string Key = "";
            public string Mode = "take";
            public string Output = "";
            public int Slot;
            public int Mine = -1;
            public string DepChest = "";
            public bool HereToo;
            public int GoalRevision;
            public string GoalKey = "";
            public SmeltRecipe Recipe;
        }

        internal sealed class PickPending
        {
            public string Source, Text, Station, Output, BagChest;
            public int Bag;
            public List<(string chest, int n)> Chests = new List<(string, int)>();
        }

        private sealed class BackFacts
        {
            public SmeltBackFacts F;
            public string BagChest;
            public SmeltBackEnd End => F.End;
        }

        private sealed class TakeShare
        {
            public bool On;
            public int Takeable, ComingMine, NeedLeft = -1;
            public string Note = "";
        }

        public sealed class State
        {
            public int goalRevision = -1;
            public int putUnits, received;
            public bool completed;
            public string progressKey = "", activeStationKey = "", empty, noChestSaid = "";
            public readonly Dictionary<string, int> putByStation = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly List<OwedBatchSnap> owedBatches = new List<OwedBatchSnap>();
            public List<OwedBatchSnap> owedRead;
            public string owedSource = "", owedText = "";
            public string putDoneSource = "", putDoneText = "", putDoneStation = "", putDoneOutput = "";
            public int putDoneResults;
            public readonly List<(string station, int results)> putDoneByStation = new List<(string, int)>();
            public string unused, unusedSource = "", unusedText = "";
            public string pickKey;
            public long pickSince;
            public int factTake, factCome;
            public string factKey = "";
            internal PickPending pickPending;
            public Selection sent;
            public readonly Dictionary<string, SmeltLoad> loads = new Dictionary<string, SmeltLoad>(StringComparer.Ordinal);
            public readonly List<(string item, int n)> cleared = new List<(string, int)>();
            public readonly List<(string item, int n)> owedItems = new List<(string, int)>();
            public readonly SmeltZeroWatch zero = new SmeltZeroWatch();
        }

        public static State S = new State();
        public static long Now = 1000;
        public static long NowMs = 1_000_000;
        public static Known Station;
        public static SmeltRecipe ActiveRecipe;
        public static bool TakeShareOn = true;
        public static int TakeableNow, ComingMineNow;

        private static string OrderMe => AIAgent.Cur.Name;
        private static string GoalKey(AIGoal g) => g == null ? "" : $"{g.kind}|{g.item}|{g.count}|{g.mode}|{g.where}|{g.source}";
        private static Known Find(World server, Entity player, string where) => Station;
        private static SmeltRecipe Recipe(World server, ObjectID stationId, ObjectID outputId) => ActiveRecipe;
        private static ObjectID Id(string name) => Enum.TryParse(name ?? "", out ObjectID id) ? id : ObjectID.None;
        private static string TakeOutput(World server, Known k, ObjectID item, out bool fromView)
        {
            fromView = false;
            return item != ObjectID.None ? item.ToString() : k?.view?.OutputItem;
        }
        private static TakeShare TakeShareOf(World server, Entity player, Known k, SmeltView v, SmeltRecipe tr, string output, AIGoal g, int got, int extra, bool preview)
            => new TakeShare { On = TakeShareOn, Takeable = TakeableNow, ComingMine = ComingMineNow, NeedLeft = -1, Note = "" };
        private static string AfterTake(string output, int count) => $"가방에 {output} {count}개";
        private static string ClearedNote() => "";
        private static void RecordUnused(AIGoal g, string output, int got) { }
        private static SmeltOrderTook OrderConfirmed(Selection x, int units, int received, int mine, SmeltView after, bool hereToo) => null;
        private static bool StepOwedAfter(Selection x) => true;

        public static void Reset(string stationKey, string output, int count, int outInView = 0)
        {
            S = new State();
            AIShare.Reset();
            AIPlayerSpikeMod.Logs.Clear();
            AIPlayerSpikeMod.Errors.Clear();
            AITestSwitches.ShareEmpty = false;
            AIBody.Current = null;
            Now = 1000;
            NowMs = 1_000_000;
            TakeShareOn = true;
            TakeableNow = 0;
            ComingMineNow = 0;
            ActiveRecipe = new SmeltRecipe { Input = "CopperOre", Output = output, PerOutput = 1, Seconds = 20f };
            Station = new Known
            {
                key = stationKey,
                id = ObjectID.Furnace,
                view = new SmeltView { Key = stationKey, Visible = true, OutputItem = outInView > 0 ? output : "", OutputN = outInView }
            };
            AIGoals.GoalRevision++;
            AIGoals.Goal = new AIGoal
            {
                kind = GoalKind.Smelt,
                item = Id(output),
                count = count,
                mode = "take",
                where = stationKey,
                source = "llm:claude#1",
                Text = $"smelt {output} {count} {stationKey} mode=take"
            };
        }

        public static void SeedOwnReceived(int got)
        {
            Progress(out _, out _);
            S.received = got;
        }
    }
}
