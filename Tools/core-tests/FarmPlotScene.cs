// Minimal game-API stand-ins for running the real AIFarmPlotBook (Note, Adopt, BaseAt, Pick, Field, Spots,
// OutsideFarmRoom) and AIBasePlan (ActiveMainRecord, InUsableFarmZone, FarmRecAt, InBaseOrFarm, MainFarmZonePred,
// FarmRoomOfMain, FarmZonesOfMain, FarmPlanAt) extracted into namespace FarmPlotScene.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace FarmPlotScene
{
    public sealed class World { }
    public struct Entity { }
    public enum ObjectID { None = 0, HeartBerrySeed }
    public struct AITileReader { }
    public struct AIViewRect { public int X0, Y0, X1, Y1; }
    public struct FrameProfScope : IDisposable { public void Dispose() { } }

    public static class AIFrameProf { public static FrameProfScope S(string name) => default; public static FrameProfScope D(string group, string part) => default; }
    public static class Time { public static float realtimeSinceStartup = 100f; }

    public static class AIPlayerSpikeMod
    {
        public static readonly List<string> Logs = new List<string>();
        public static void Log(string msg) => Logs.Add(msg);
        public static void LogError(string msg, Exception e) => Logs.Add(msg + ": " + e?.Message);
    }

    public static class AIVision
    {
        public static Func<float3, int2, bool> CanSeeFn = (p, t) => true;
        public static bool CanSee(float3 pos, int2 tile) => CanSeeFn(pos, tile);
    }

    public static class AIFarm
    {
        public static readonly HashSet<int2> DugTiles = new HashSet<int2>();
        public static readonly HashSet<int2> WateredTiles = new HashSet<int2>();
        public struct Crop { public bool ripe; public float left; }
        public static readonly Dictionary<int2, Crop> CropTiles = new Dictionary<int2, Crop>();
        public static readonly Dictionary<string, List<int2>> AreaMap = new Dictionary<string, List<int2>>(StringComparer.Ordinal);
        public static bool IsDug(AITileReader tr, int2 t) => DugTiles.Contains(t);
        public static bool IsWatered(AITileReader tr, int2 t) => WateredTiles.Contains(t);
        public static Dictionary<int2, Crop> CropsInView(World server, float3 pos) => CropTiles;
        public static float SecondsLeft(Crop c, bool watered) => c.ripe ? 0f : watered ? c.left : -1f;
        public static List<int2> AreaTiles(string where) => AreaMap.TryGetValue(where ?? "", out var l) ? new List<int2>(l) : new List<int2>();
    }

    public static class AIFarmRoots
    {
        public static readonly HashSet<int2> RootTiles = new HashSet<int2>();
        public static bool Covered(AITileReader tr, int2 t, bool inView, bool crop) => AIFarmRootRule.Covered(inView, RootTiles.Contains(t), crop);
    }

    public static class AIObjects
    {
        public static readonly HashSet<int2> BlockedTiles = new HashSet<int2>();
        public static readonly HashSet<int2> OccupiedTiles = new HashSet<int2>();
        public static bool ThrowOnRead;
        public static HashSet<int2> BlockedInView(World server, Entity player, out string note)
        {
            if (ThrowOnRead) throw new InvalidOperationException("simulated occupancy read failure");
            note = "";
            return BlockedTiles;
        }
        public static HashSet<int2> OccupiedInView(World server, Entity player)
        {
            if (ThrowOnRead) throw new InvalidOperationException("simulated occupancy read failure");
            return OccupiedTiles;
        }
    }

    public static class AIBase
    {
        public const float StandRadius = 20f;
        public sealed class WorldBase { public string id; public bool main; public int x, y; }
        public static readonly List<WorldBase> Bases = new List<WorldBase>();
        public static List<WorldBase> WorldBases() => Bases;
    }

    public static class AIBasePlanPlace
    {
        public static Func<int2, bool> InMainFn = t => math.distance((float2)t, float2.zero) <= AIBase.StandRadius;
        public static bool InMain(int2 t) => InMainFn(t);
    }

    public sealed class GroundTableSnap { public bool Known; }

    public static partial class AIBasePlan
    {
        public sealed class FarmPlanNow
        {
            public string BaseId = "";
            public long RecUnix;
            public BasePlanFarm Farm;
            public readonly List<(int x, int y, string seed)> Tiles = new List<(int x, int y, string seed)>();
            public readonly Dictionary<string, List<string>> Grounds = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            public readonly List<(int x1, int y1, int x2, int y2)> Zones = new List<(int x1, int y1, int x2, int y2)>();
            public readonly List<string> NoPatch = new List<string>();
            public bool InZone(int x, int y) { foreach (var r in Zones) if (x >= r.x1 && x <= r.x2 && y >= r.y1 && y <= r.y2) return true; return false; }
        }

        public static bool On = true;
        public static string _world = "world1";
        public static bool CurrentWorldLoaded = true;
        public static AIBasePlanSet _set = new AIBasePlanSet();
        public static BasePlanLook Look = new BasePlanLook { BaseId = "main", X = 0, Y = 0 };
        public static int LookNowCalls;
        const int PlanTileMax = 1024;
        static FarmPlanNow _planNow;
        static string _planNowKey = "";
        static float _planNowAt = -999f;
        static readonly HashSet<ObjectID> _seedUnread = new HashSet<ObjectID>();

        static BasePlanLook LookNow() { LookNowCalls++; return Look; }
        static void Log(string msg) => AIPlayerSpikeMod.Log(msg);
        static void Save(object _) { }
        static void FarmFacts(World server, Entity player, BasePlanRecord rec, out FarmFit fit) { fit = new FarmFit(); }
        static GroundTableSnap GroundTable(World server, Entity player) => new GroundTableSnap { Known = false };
        static List<string> SeedGround(ObjectID id, GroundTableSnap table) => null;

        public static void ClearCache()
        {
            _planNow = null;
            _planNowKey = "";
            _planNowAt = -999f;
        }
    }

    public static partial class AIFarmPlotBook
    {
        public static AIFarmPlots _book = new AIFarmPlots();
        public static int SaveCalls;
        static string _occErr;
        static AIFarmPlots Book() => _book;
        static void Save() => SaveCalls++;
        public static bool Has(int2 t) => _book.Has(t);
        public static int Count => _book.Count;
        public static IEnumerable<int2> Tiles => _book.Tiles;

        public static void Reset(AIBasePlanSet set = null)
        {
            _book = new AIFarmPlots();
            SaveCalls = 0;
            AIFarm.DugTiles.Clear();
            AIFarm.WateredTiles.Clear();
            AIFarm.CropTiles.Clear();
            AIFarm.AreaMap.Clear();
            AIFarmRoots.RootTiles.Clear();
            Time.realtimeSinceStartup = 100f;
            AIObjects.BlockedTiles.Clear();
            AIObjects.OccupiedTiles.Clear();
            AIObjects.ThrowOnRead = false;
            _occErr = null;
            AIBase.Bases.Clear();
            AIBasePlan.On = true;
            AIBasePlan._world = "world1";
            AIBasePlan.CurrentWorldLoaded = true;
            AIBasePlan._set = set ?? new AIBasePlanSet();
            AIBasePlan.Look = new BasePlanLook { BaseId = "main", X = 0, Y = 0 };
            AIBasePlan.LookNowCalls = 0;
            AIBasePlan.ClearCache();
            AIVision.CanSeeFn = (p, t) => true;
            AIBasePlanPlace.InMainFn = t => math.distance((float2)t, float2.zero) <= AIBase.StandRadius;
            AIPlayerSpikeMod.Logs.Clear();
        }
    }
}
