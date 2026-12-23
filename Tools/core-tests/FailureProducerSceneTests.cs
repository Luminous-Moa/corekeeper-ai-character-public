using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class FailureProducerSceneTests
{
    static string Ctor(string relPath, string className, int paramCount)
    {
        var root = RoslynScene.Parse(relPath);
        var hits = root.DescendantNodes().OfType<ConstructorDeclarationSyntax>()
            .Where(c => (c.Parent as TypeDeclarationSyntax)?.Identifier.ValueText == className
                && c.ParameterList.Parameters.Count == paramCount)
            .ToList();
        if (hits.Count != 1)
            throw new InvalidOperationException($"Ctor({relPath}, {className}, {paramCount}): expected 1 match, got {hits.Count}");
        return hits[0].ToFullString();
    }

    internal static void Run()
    {
        RunFarmCandidateAndSkillScene();
        RunGatherBuildWorkKeyScene();
        RunNamedWorkKeyProducersScene();
        RunSleepEndFactScene();
        RunBaseWidenDirectRecordFailureScene();
    }

    // Production AIFarm.MaterializeInViewFarmCandidate + FarmSkill(Selection) -> FailureReportBuffer
    static void RunFarmCandidateAndSkillScene()
    {
        string matSrc = RoslynScene.Method("AIFarm.cs", "AIFarm", "MaterializeInViewFarmCandidate", 6);
        string farmCtor3 = Ctor("AIFarm.Skills.cs", "FarmSkill", 3);
        string farmCtor1 = Ctor("AIFarm.Skills.cs", "FarmSkill", 1);

        string harness = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public enum ObjectID { None = 0, CopperHoe = 10, HeartBerrySeed = 20 }
public enum ObjectType { None = 0, Hoe = 1, WaterCan = 2 }
public struct World { }
public struct Entity { public int Index, Version; }
public struct ContainedObjectsBuffer { public ObjectID objectID; public int variation, amount, auxDataIndex, variationUpdateCount; public int objectData; }
public sealed class ObjectInfo { public ObjectType objectType; }
public sealed class AIObservation { public float3 pos; }
public sealed class LifeSelection
{
    public string Mode, Item, Second, Where;
    public int RequestedCount, OfferedCount;
    public bool MatchesGoal;
    public LifeSelection Copy() => (LifeSelection)MemberwiseClone();
}
public sealed class AICandidate
{
    public string kind, key, actionMode, desc;
    public List<int2> tiles;
    public int2 tile;
    public ObjectID itemId;
    public int itemVariation, itemCount;
    public bool progress;
    public AIFarm.Selection farm;
    public LifeSelection life;
}
public static class PugDatabase
{
    public static ObjectInfo GetObjectInfo(ObjectID id, int v) => new ObjectInfo { objectType = id == ObjectID.CopperHoe ? ObjectType.Hoe : ObjectType.None };
}
public static class PlayerController { public static bool ItemIsBroken(int d) => false; }
public static class AILife { public static bool RequestSatisfied(LifeSelection q) => false; }
public static class AIInventory
{
    public static ContainedObjectsBuffer[] Slots = new ContainedObjectsBuffer[20];
    public static int MainStart(World w, Entity p) => 0;
    public static int MainEnd(World w, Entity p) => Slots.Length;
    public static bool Read(World w, Entity p, int slot, out ContainedObjectsBuffer x)
    {
        if (slot >= 0 && slot < Slots.Length) { x = Slots[slot]; return true; }
        x = default; return false;
    }
}
public sealed class AIFarmFlow { public AIFarmFlow(int n) { } }
public abstract class AISkill
{
    public string Name, Key, Reason;
    public FailureWorkKeyFact WorkKey;
    public FailureReasonFact Failure;
    public void SetWorkKey(string rawKey, FailureWorkKeyFact workKey) { Key = rawKey ?? """"; WorkKey = workKey; }
    public FailureWorkKeyFact ResolveWorkKey() => WorkKey.HasValue ? WorkKey : FailureWorkKeyFact.Plain(Key);
    public FailureReasonFact ResolveFailure() => Failure.HasValue ? Failure : FailureReasonFact.Fixed(Reason ?? """");
    public IReadOnlyList<string> ResolveTargets()
    {
        string target = ResolveWorkKey().ResolveTarget(ResolveFailure().ReasonTarget);
        return string.IsNullOrEmpty(target) ? Array.Empty<string>() : new[] { target };
    }
}
public static class AIFarm
{
    public const int WaterPerUse = 1;
    public struct TileStamp { public int2 Tile; }
    public struct Crop { public bool root; }
    public sealed class Snap { public Dictionary<int2, Crop> crops = new Dictionary<int2, Crop>(); }
    public sealed class Selection
    {
        public string Mode, Key, NormalizedKey, Where, UpperWhere;
        public FailureWorkKeyFact WorkKey;
        public int SourceSlot, Offered, Requested;
        public ContainedObjectsBuffer Item;
        public readonly List<int> SourceSlots = new List<int>();
        public readonly List<ContainedObjectsBuffer> SourceItems = new List<ContainedObjectsBuffer>();
        public readonly List<int2> Tiles = new List<int2>();
        public readonly List<TileStamp> Before = new List<TileStamp>();
    }
    private static AICandidate SeederCandidate(World w, Entity p, AIObservation o, LifeSelection request, Snap snap, List<int2> targets) => null;
    private static AICandidate AttackHarvestCandidate(World w, Entity p, AIObservation o, LifeSelection request, Snap snap, List<int2> targets) => null;
    private static bool ItemFilter(string item, ObjectID id, int v) => id.ToString() == item;
    private static bool SeedConfirmed(World w, ObjectID id, int v, out ObjectID crop) { crop = id; return id == ObjectID.HeartBerrySeed; }
    private static int CanCapacity(World w, ObjectID id) => 10;
    private static string GoalWhere(LifeSelection q) => q.Where ?? """";
    private static List<int2> Nearest(List<int2> targets, float3 pos, int n) => targets.GetRange(0, Math.Min(n, targets.Count));
    private static TileStamp ReadTile(World w, int2 tile, Dictionary<int2, Crop> crops) => new TileStamp { Tile = tile };
" + matSrc + @"
    public static AICandidate CallMaterialize(LifeSelection q, List<int2> targets)
        => MaterializeInViewFarmCandidate(default, default, new AIObservation(), q, new Snap(), targets);
}
public class FarmSkill : AISkill
{
    private readonly string _act;
    private readonly List<int2> _tiles;
    private readonly ObjectID _item;
    private readonly AIFarmFlow _flow;
    private readonly TileFailures _fails;
    private readonly AIFarm.Selection _selection;
    private int _boundSlot = -1;
    private readonly List<int> _sourceSlots = new List<int>();
    private void ActWire() { }
" + farmCtor3 + "\n" + farmCtor1 + @"
}
public static class FarmDriver
{
    public static void Run(FailureReportBuffer buf, out string multiNorm, out string singleNorm, out string seedSingleNorm)
    {
        void ResetSlots() => Array.Clear(AIInventory.Slots, 0, AIInventory.Slots.Length);
        void Record(FarmSkill sk, float now)
        {
            sk.Failure = FailureReasonFact.Fixed(""선택한 종자/도구 슬롯 상태가 바뀜"");
            sk.Reason = sk.Failure.Text;
            var wk = sk.ResolveWorkKey();
            var rf = sk.ResolveFailure();
            buf.AddStructured(sk.Name, wk.NormalizedKey, rf.Shape, rf.Text, sk.ResolveTargets(), """", now);
        }

        // 1) Multi-tile hoe pair with different source slots, aux, amount, variationUpdateCount, and tile counts (2 vs 3)
        ResetSlots();
        AIInventory.Slots[2] = new ContainedObjectsBuffer { objectID = ObjectID.CopperHoe, variation = 0, amount = 100, auxDataIndex = 1, variationUpdateCount = 1 };
        var cM1 = AIFarm.CallMaterialize(new LifeSelection { Mode = ""hoe"" }, new List<int2> { new int2(1, 2), new int2(3, 4) });
        var sM1 = new FarmSkill(cM1.farm);
        Record(sM1, 1f);

        ResetSlots();
        AIInventory.Slots[5] = new ContainedObjectsBuffer { objectID = ObjectID.CopperHoe, variation = 2, amount = 80, auxDataIndex = 9, variationUpdateCount = 3 };
        var cM2 = AIFarm.CallMaterialize(new LifeSelection { Mode = ""hoe"" }, new List<int2> { new int2(5, 6), new int2(7, 8), new int2(9, 10) });
        var sM2 = new FarmSkill(cM2.farm);
        Record(sM2, 2f);
        multiNorm = sM1.ResolveWorkKey().NormalizedKey;

        // 2) Single-tile hoe pair with different slots and tiles: retains :src#=#,#,# because no ';' precedes it
        ResetSlots();
        AIInventory.Slots[1] = new ContainedObjectsBuffer { objectID = ObjectID.CopperHoe, variation = 0, amount = 50, auxDataIndex = 0, variationUpdateCount = 2 };
        var cS1 = AIFarm.CallMaterialize(new LifeSelection { Mode = ""hoe"" }, new List<int2> { new int2(1, 2) });
        var sS1 = new FarmSkill(cS1.farm);
        Record(sS1, 3f);

        ResetSlots();
        AIInventory.Slots[6] = new ContainedObjectsBuffer { objectID = ObjectID.CopperHoe, variation = 1, amount = 40, auxDataIndex = 4, variationUpdateCount = 7 };
        var cS2 = AIFarm.CallMaterialize(new LifeSelection { Mode = ""hoe"" }, new List<int2> { new int2(9, 9) });
        var sS2 = new FarmSkill(cS2.farm);
        Record(sS2, 4f);
        singleNorm = sS1.ResolveWorkKey().NormalizedKey;

        // 3) Single-tile plant with 2 seed stacks merges across slot/count changes
        ResetSlots();
        AIInventory.Slots[2] = new ContainedObjectsBuffer { objectID = ObjectID.HeartBerrySeed, variation = 0, amount = 5, auxDataIndex = 0, variationUpdateCount = 1 };
        AIInventory.Slots[4] = new ContainedObjectsBuffer { objectID = ObjectID.HeartBerrySeed, variation = 0, amount = 3, auxDataIndex = 0, variationUpdateCount = 2 };
        var cP1 = AIFarm.CallMaterialize(new LifeSelection { Mode = ""plant"", Item = ""HeartBerrySeed"" }, new List<int2> { new int2(2, 2) });
        var sP1 = new FarmSkill(cP1.farm);
        Record(sP1, 5f);

        ResetSlots();
        AIInventory.Slots[7] = new ContainedObjectsBuffer { objectID = ObjectID.HeartBerrySeed, variation = 0, amount = 9, auxDataIndex = 1, variationUpdateCount = 4 };
        AIInventory.Slots[9] = new ContainedObjectsBuffer { objectID = ObjectID.HeartBerrySeed, variation = 0, amount = 2, auxDataIndex = 2, variationUpdateCount = 5 };
        var cP2 = AIFarm.CallMaterialize(new LifeSelection { Mode = ""plant"", Item = ""HeartBerrySeed"" }, new List<int2> { new int2(-3, 8) });
        var sP2 = new FarmSkill(cP2.farm);
        Record(sP2, 6f);
        seedSingleNorm = sP1.ResolveWorkKey().NormalizedKey;
    }
}
";
        var asm = RoslynScene.Compile("FarmCandidateFailureScene", harness);
        var buf = new FailureReportBuffer();
        object[] args = { buf, null, null, null };
        asm.GetType("FarmDriver").GetMethod("Run").Invoke(null, args);
        string multiNorm = (string)args[1], singleNorm = (string)args[2], seedSingleNorm = (string)args[3];
        var facts = buf.TakeFacts(100, 10f).Groups;
        Program.Check(
            facts.Count == 3
            && multiNorm == "farm:hoe:CopperHoe#v#:s#:a#:v#:n#:#,#"
            && singleNorm == "farm:hoe:CopperHoe#v#:s#:a#:v#:n#:#,#:src#=#,#,#"
            && seedSingleNorm == "farm:plant:HeartBerrySeed#v#:s#:a#:v#:n#:#,#:src#=#,#,#:src#=#,#,#"
            && facts.Any(f => f.GroupKey == "밭 일구기|farm:hoe:CopperHoe#v#:s#:a#:v#:n#:#,#|선택한 종자/도구 슬롯 상태가 바뀜" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "(100,1)", "(80,3)" }))
            && facts.Any(f => f.GroupKey == "밭 일구기|farm:hoe:CopperHoe#v#:s#:a#:v#:n#:#,#:src#=#,#,#|선택한 종자/도구 슬롯 상태가 바뀜" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "(50,2)", "(40,7)" }))
            && facts.Any(f => f.GroupKey == "씨앗 심기|farm:plant:HeartBerrySeed#v#:s#:a#:v#:n#:#,#:src#=#,#,#:src#=#,#,#|선택한 종자/도구 슬롯 상태가 바뀜" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "(3,2)", "(2,5)" })),
            "Prod-1. MaterializeInViewFarmCandidate -> FarmSkill -> TakeFacts matches baseline multi/single-tile NormalizedKey and WorkKey targets");
    }

    // Production AIGatherSkill.BuildWorkKey -> FailureReportBuffer
    static void RunGatherBuildWorkKeyScene()
    {
        string buildKeySrc = RoslynScene.Method("AIGathering.cs", "AIGatherSkill", "BuildWorkKey", 1);
        string harness = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public sealed class AIGatherTarget
{
    public string Kind, Key;
    public int2 Tile;
    public AIGatherTarget(string kind, string key, int2 tile) { Kind = kind; Key = key; Tile = tile; }
}
public sealed class AIGatherSelection
{
    public string Key;
    public AIGatherTarget[] Targets;
    public int Count => Targets == null ? 0 : Targets.Length;
    public AIGatherSelection(string key, AIGatherTarget[] targets) { Key = key; Targets = targets; }
}
public class AIGatherSkill
{
" + buildKeySrc + @"
    public static FailureWorkKeyFact CallBuild(AIGatherSelection sel) => BuildWorkKey(sel);
}
public static class GatherDriver
{
    public static void Run(FailureReportBuffer buf, out string longTarget)
    {
        void Push(AIGatherSelection sel, float now)
        {
            var wk = AIGatherSkill.CallBuild(sel);
            string tgt = wk.ResolveTarget(null);
            buf.AddStructured(""묶음 채집"", wk.NormalizedKey, ""채집 대상 또는 캐릭터가 바뀜"", ""채집 대상 또는 캐릭터가 바뀜"",
                string.IsNullOrEmpty(tgt) ? Array.Empty<string>() : new[] { tgt }, """", now);
        }

        // 2-tile vs 3-tile mine bundle merge into gather:mine:#,# and keep last sorted tile target
        Push(new AIGatherSelection(""gather:mine:1,2|mine:3,4"", new[]
        {
            new AIGatherTarget(""mine"", ""mine:3,4"", new int2(3, 4)),
            new AIGatherTarget(""mine"", ""mine:1,2"", new int2(1, 2)),
        }), 1f);
        Push(new AIGatherSelection(""gather:mine:5,6|mine:7,8|mine:9,10"", new[]
        {
            new AIGatherTarget(""mine"", ""mine:9,10"", new int2(9, 10)),
            new AIGatherTarget(""mine"", ""mine:5,6"", new int2(5, 6)),
            new AIGatherTarget(""mine"", ""mine:7,8"", new int2(7, 8)),
        }), 2f);

        // 2-entity vs 3-entity break bundle merge into gather:break:#:# and preserve raw keys (48-char capped)
        Push(new AIGatherSelection(""gather:break:10:1|break:11:2"", new[]
        {
            new AIGatherTarget(""break"", ""break:10:1"", new int2(1, 1)),
            new AIGatherTarget(""break"", ""break:11:2"", new int2(2, 2)),
        }), 3f);
        string longRaw = ""gather:break:100001:1|break:100002:2|break:100003:3|break:100004:4"";
        var longSel = new AIGatherSelection(longRaw, new[]
        {
            new AIGatherTarget(""break"", ""break:100001:1"", new int2(1, 1)),
            new AIGatherTarget(""break"", ""break:100002:2"", new int2(2, 2)),
            new AIGatherTarget(""break"", ""break:100003:3"", new int2(3, 3)),
            new AIGatherTarget(""break"", ""break:100004:4"", new int2(4, 4)),
        });
        longTarget = AIGatherSkill.CallBuild(longSel).ResolveTarget(null);
        Push(longSel, 4f);
    }
}
";
        var asm = RoslynScene.Compile("GatherBuildWorkKeyScene", harness);
        var buf = new FailureReportBuffer();
        object[] args = { buf, null };
        asm.GetType("GatherDriver").GetMethod("Run").Invoke(null, args);
        string longTarget = (string)args[1];
        var facts = buf.TakeFacts(100, 10f).Groups;
        Program.Check(
            facts.Count == 2
            && facts.Any(f => f.GroupKey == "묶음 채집|gather:mine:#,#|채집 대상 또는 캐릭터가 바뀜" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "(3,4)", "(9,10)" }))
            && facts.Any(f => f.GroupKey == "묶음 채집|gather:break:#:#|채집 대상 또는 캐릭터가 바뀜" && f.Count == 2
                && f.Targets.SequenceEqual(new[] { "gather:break:10:1|break:11:2", "gather:break:100001:1|break:100002:2|break:10000" }))
            && longTarget.Length == 48,
            "Prod-2. AIGatherSkill.BuildWorkKey uses first sorted member shape only (2-tile == 3-tile) and preserves last coord or 48-char raw key");
    }

    // Production StoreSkill/TakeSkill/FollowSkill/SmeltSkill/MaintenanceStationSkill/BagTidySkill/EdgeFillSkill constructors
    static void RunNamedWorkKeyProducersScene()
    {
        string storeCtor = Ctor("AIBase.cs", "StoreSkill", 2);
        string takeCtor = Ctor("AIBase.cs", "TakeSkill", 3);
        string followCtor = Ctor("AIAgents.cs", "FollowSkill", 4);
        string smeltCtor = Ctor("AISmelt.cs", "SmeltSkill", 2);
        string maintCtor = Ctor("AIMaintenance.Skills.cs", "MaintenanceStationSkill", 3);
        string bagTidyCtor = Ctor("AIBrain.MoveScript.cs", "BagTidySkill", 1);
        string edgeFillCtor = Ctor("AIEdgeSkills.cs", "EdgeFillSkill", 4);

        string harness = @"
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace Unity.Entities { public struct Entity { public int Index, Version; } }
public enum ObjectID { None = 0, Wood = 1 }
public static class MoveRunState { public const string TidyKeyHead = ""bagtidy:""; }
public sealed class MaintenanceRequest { public string Key, NormalizedKey; }
public static class AISmelt { public sealed class Selection { public string Mode; } }
public abstract class AISkill
{
    public string Name, Key, Reason;
    public FailureWorkKeyFact WorkKey;
    public FailureReasonFact Failure;
    public void SetWorkKey(string rawKey, FailureWorkKeyFact workKey) { Key = rawKey ?? """"; WorkKey = workKey; }
    public FailureWorkKeyFact ResolveWorkKey() => WorkKey.HasValue ? WorkKey : FailureWorkKeyFact.Plain(Key);
    public IReadOnlyList<string> ResolveTargets(string reasonTarget = null)
    {
        string t = ResolveWorkKey().ResolveTarget(reasonTarget);
        return string.IsNullOrEmpty(t) ? Array.Empty<string>() : new[] { t };
    }
}
public class StoreSkill : AISkill
{
    private readonly Entity _chest;
    private readonly ObjectID _filter;
" + storeCtor + @"
}
public class TakeSkill : AISkill
{
    private readonly Entity _chest;
    private readonly ObjectID _item;
    private readonly int _amount;
" + takeCtor + @"
}
public class FollowSkill : AISkill
{
    private readonly Entity _who;
    private readonly string _name;
    private readonly bool _offScreen;
    private readonly float3? _lastKnown;
" + followCtor + @"
}
public class SmeltSkill : AISkill
{
    private readonly AISmelt.Selection _x;
" + smeltCtor + @"
}
public class MaintenanceStationSkill : AISkill
{
    protected readonly MaintenanceRequest _request;
    private readonly string _arrivalPhase;
" + maintCtor + @"
    public static MaintenanceStationSkill Make(MaintenanceRequest req) => new MaintenanceStationSkill(req, ""장비 정비"", ""work"");
}
public sealed class BagTidySkill : AISkill
{
" + bagTidyCtor + @"
}
public class EdgeFillSkill : AISkill
{
    private readonly int _gap;
    private readonly List<int2> _tiles, _group;
    private readonly bool _closeOutside;
" + edgeFillCtor + @"
}
public static class NamedDriver
{
    public static void Run(FailureReportBuffer buf, out string prioReason, out string prioCoord)
    {
        void Fail(AISkill sk, string reason, float now, string reasonTarget = null)
        {
            var wk = sk.ResolveWorkKey();
            buf.AddStructured(sk.Name, wk.NormalizedKey, reason, reason, sk.ResolveTargets(reasonTarget), """", now);
        }

        Fail(new StoreSkill(new Entity { Index = 10 }, ObjectID.None), ""상자가 없음"", 1f);
        Fail(new StoreSkill(new Entity { Index = 11 }, ObjectID.None), ""상자가 없음"", 2f);

        Fail(new TakeSkill(new Entity { Index = 10 }, ObjectID.Wood, 5), ""상자가 없음"", 3f);
        Fail(new TakeSkill(new Entity { Index = 11 }, ObjectID.Wood, 5), ""상자가 없음"", 4f);

        Fail(new FollowSkill(new Entity { Index = 1 }, ""HostA"", false, null), ""대상이 없음"", 5f);
        Fail(new FollowSkill(new Entity { Index = 2 }, ""HostB"", false, null), ""대상이 없음"", 6f);

        Fail(new SmeltSkill(new AISmelt.Selection { Mode = ""take"" }, ""smelt:take:21:1:3""), ""선택한 시설이 사라짐"", 7f);
        Fail(new SmeltSkill(new AISmelt.Selection { Mode = ""take"" }, ""smelt:take:22:1:4""), ""선택한 시설이 사라짐"", 8f);

        string longMaint1 = ""maintain:repair:12.3:s0:CopperMiningPick:v0:a10:n1:u1:2:i0:new:one:extra1111"";
        string longMaint2 = ""maintain:repair:99.4:s2:CopperMiningPick:v0:a15:n1:u1:2:i0:new:one:extra2222"";
        Fail(MaintenanceStationSkill.Make(new MaintenanceRequest { Key = longMaint1, NormalizedKey = ""maintain:repair:#:s#:CopperMiningPick:v#:a#:n#:u#:#:i#:new:one"" }), ""시설이 사라짐"", 9f);
        Fail(MaintenanceStationSkill.Make(new MaintenanceRequest { Key = longMaint2, NormalizedKey = ""maintain:repair:#:s#:CopperMiningPick:v#:a#:n#:u#:#:i#:new:one"" }), ""시설이 사라짐"", 10f);

        Fail(new BagTidySkill(3), ""시작 실패"", 11f);
        Fail(new BagTidySkill(4), ""시작 실패"", 12f);

        Fail(new EdgeFillSkill(0, new List<int2> { new int2(1, 2) }, null, closeOutside: true), ""놓기 실패"", 13f);
        Fail(new EdgeFillSkill(1, new List<int2> { new int2(3, 4) }, null, closeOutside: true), ""놓기 실패"", 14f);

        // Priority checks: reasonTarget wins over non-coord raw key; coord key wins over reasonTarget
        prioReason = new StoreSkill(new Entity { Index = 10 }, ObjectID.None).ResolveWorkKey().ResolveTarget(""(7,8)"");
        prioCoord = new EdgeFillSkill(0, new List<int2> { new int2(1, 2) }, null, closeOutside: false).ResolveWorkKey().ResolveTarget(""(7,8)"");
    }
}
";
        var asm = RoslynScene.Compile("NamedWorkKeyProducersScene", harness);
        var buf = new FailureReportBuffer();
        object[] args = { buf, null, null };
        asm.GetType("NamedDriver").GetMethod("Run").Invoke(null, args);
        string prioReason = (string)args[1], prioCoord = (string)args[2];
        var facts = buf.TakeFacts(100, 10f).Groups;
        Program.Check(
            facts.Count == 7
            && facts.Any(f => f.GroupKey == "상자에 넣기|store:#|상자가 없음" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "store:10", "store:11" }))
            && facts.Any(f => f.GroupKey == "상자에서 꺼내기|take:#:Wood|상자가 없음" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "take:10:Wood", "take:11:Wood" }))
            && facts.Any(f => f.GroupKey == "따라가기|follow:#|대상이 없음" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "follow:1", "follow:2" }))
            && facts.Any(f => f.GroupKey == "가공 결과 꺼내기|smelt:take:#:#:#|선택한 시설이 사라짐" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "smelt:take:21:1:3", "smelt:take:22:1:4" }))
            && facts.Any(f => f.GroupKey.StartsWith("장비 정비|maintain:repair:#:s#:CopperMiningPick", StringComparison.Ordinal) && f.Count == 2
                && f.Targets.Count == 2 && f.Targets[0].Length == 48 && f.Targets[1].Length == 48 && f.Targets[0] != f.Targets[1] && f.Targets[0].Contains("12.3") && f.Targets[1].Contains("99.4"))
            && facts.Any(f => f.GroupKey == "무덤 뒤 가방 정렬|bagtidy:#|시작 실패" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "bagtidy:3", "bagtidy:4" }))
            && facts.Any(f => f.GroupKey == "둘레 메우기|edgefill:#:#,#:out|놓기 실패" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "edgefill:0:1,2:out", "edgefill:1:3,4:out" }))
            && prioReason == "(7,8)" && prioCoord == "(1,2)",
            "Prod-3. Non-coord producers preserve raw targets (incl. 48-char cap) while merging by normalized key, and keep key-coord > reason-coord > raw-key priority");
    }

    // Production SleepSkill.EndFact preserves space before '—' in Shape and respects HasWalkKey
    static void RunSleepEndFactScene()
    {
        string endFactSrc = RoslynScene.Method("AIBed.cs", "SleepSkill", "EndFact", 2);
        string harness = @"
public struct Entity { public int Index; }
public struct HealthCD { public int health, maxHealth; }
public sealed class EntityManager
{
    public bool HasHp = true;
    public HealthCD Hp;
    public bool Exists(Entity e) => true;
    public bool HasComponent<T>(Entity e) => HasHp;
    public T GetComponentData<T>(Entity e) => (T)(object)Hp;
}
public sealed class World { public EntityManager EntityManager = new EntityManager(); }
public sealed class SleepSkill
{
    private bool _wasAsleep;
    private int _hp0;
    private Entity _player;
" + endFactSrc + @"
    public static FailureReasonFact Call(int hp0, int hpNow, int hpMax, bool hasHp, FailureReasonFact why)
    {
        var w = new World();
        w.EntityManager.HasHp = hasHp;
        w.EntityManager.Hp = new HealthCD { health = hpNow, maxHealth = hpMax };
        var s = new SleepSkill { _hp0 = hp0 };
        return s.EndFact(w, why);
    }
}
";
        var asm = RoslynScene.Compile("SleepEndFactScene", harness);
        var call = asm.GetType("SleepSkill").GetMethod("Call");
        var noBed = (FailureReasonFact)call.Invoke(null, new object[] { 40, 40, 100, true, FailureReasonFact.Fixed("침대가 없음") });
        var dist1 = (FailureReasonFact)call.Invoke(null, new object[] { 40, 40, 100, true, FailureReasonFact.Fixed("잠자리에 올라서지 못함(남은 거리 1.25칸)", "잠자리에 올라서지 못함(남은 거리 #칸)") });
        var dist2 = (FailureReasonFact)call.Invoke(null, new object[] { 35, 35, 100, true, FailureReasonFact.Fixed("잠자리에 올라서지 못함(남은 거리 1.80칸)", "잠자리에 올라서지 못함(남은 거리 #칸)") });
        var walkFail = (FailureReasonFact)call.Invoke(null, new object[] { 40, 40, 100, true, FailureReasonFact.Fixed("침대로 가지 못함: 길 없음(막는 것: 벽)", "침대로 가지 못함: 길 없음[막힘]", null, "침대로 가지 못함: 길 없음", hasWalkKey: true) });

        var buf = new FailureReportBuffer();
        buf.AddStructured("침대에서 자기", "sleep:#:#", dist1.Shape, dist1.Text, new[] { "sleep:1:1" }, "", 1f);
        buf.AddStructured("침대에서 자기", "sleep:#:#", dist2.Shape, dist2.Text, new[] { "sleep:2:1" }, "", 2f);
        var gs = buf.Take(out _, out _);

        Program.Check(
            noBed.Text == "침대가 없음 — 잠듦 확인 아니오, 체력 40→40/100"
            && noBed.Shape == "침대가 없음 — 잠듦 확인 아니오, 체력 #→#/#"
            && !noBed.Shape.Contains("없음—")
            && dist1.Shape == "잠자리에 올라서지 못함(남은 거리 #칸) — 잠듦 확인 아니오, 체력 #→#/#"
            && dist1.Shape == dist2.Shape && gs.Count == 1 && gs[0].Count == 2
            && walkFail.Shape == "침대로 가지 못함: 길 없음[막힘]"
            && walkFail.Text == "침대로 가지 못함: 길 없음(막는 것: 벽) — 잠듦 확인 아니오, 체력 40→40/100"
            && walkFail.Head == "침대로 가지 못함: 길 없음 — 잠듦 확인 아니오, 체력 40→40/100",
            "Prod-4. SleepSkill.EndFact preserves space before '—' in Shape, merges distance/HP failures, and leaves walk Shape unchanged");
    }

    // Production BaseDigSkill (3 RecordFailure sites) & BaseSealSkill (2 RecordFailure sites) -> FailureReportBuffer
    static void RunBaseWidenDirectRecordFailureScene()
    {
        string digFailed = RoslynScene.Method("AIBaseWidenRun.cs", "BaseDigSkill", "Failed", 5);
        string digTick = RoslynScene.Method("AIBaseWidenRun.cs", "BaseDigSkill", "Tick", 3);
        string sealMiss = RoslynScene.Method("AIBaseWidenSteps.cs", "BaseSealSkill", "Miss", 6);
        string sealEnded = RoslynScene.Method("AIBaseWidenSteps.cs", "BaseSealSkill", "Ended", 5);

        string harness = @"
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public struct World { }
public struct Entity { }
public struct BodyInput { public static readonly BodyInput Idle = default; }
public enum SkillStatus { Running, Done, Failed, Cancelled }
public enum SkillEnd { None, TargetGone }
public enum WalkStatus { Moving, Arrived, Failed }
public abstract class AISkill
{
    public string Name, Reason;
    public SkillStatus Status;
    public SkillEnd End;
    public float StartTime;
    public float3 StartPos;
    public WalkFailWords Walk;
    public FailureReasonFact Failure;
    public FailureReasonFact ResolveFailure() => Failure.HasValue ? Failure : FailureReasonFact.Fixed(Reason ?? """");
    protected BodyInput Finish(SkillStatus s, string r) { Status = s; Reason = r; return BodyInput.Idle; }
    public virtual BodyInput Tick(World w, Entity p, float now) => BodyInput.Idle;
    public virtual void Cleanup(World w) { }
}
public sealed class GoalStub { public bool IsReal = true; public string Text = ""기지 넓히기""; }
public static class AIBrain { public static GoalStub Goal = new GoalStub(); }
public static class AIBody { public static float3 Pos(World w, Entity p) => float3.zero; public static float2 DirTo(float3 a, float2 b) => float2.zero; }
public static class AIPlanner
{
    public static FailureReportBuffer Buffer = new FailureReportBuffer();
    public static void RecordFailure(string name, string normKey, string shape, string reason, IReadOnlyList<string> targets, string goal, float now)
        => Buffer.AddStructured(name, normKey, shape, reason, targets, goal, now);
}
public sealed class AITileReader
{
    public static bool WallPresent = true;
    public AITileReader(World w) { }
    public bool HasWall(int2 p, out int a, out int b, out int c) { a = b = c = 0; return WallPresent; }
}
public sealed class AIWalkStep
{
    public string FailReason = """";
    public string FailReasonShape = """";
    public SkillEnd FailCode = SkillEnd.None;
    public WalkStatus Step(World w, Entity p, float now, out BodyInput bi, bool arriveNow = false, int holdSlot = 0, Func<bool> directOk = null, float2 directDir = default)
    { bi = BodyInput.Idle; return WalkStatus.Arrived; }
    public void Stop() { }
    public WalkFailWords Words(string lead) => null;
}
public static class AIEdge { public static bool DirectStepOk(World w, float3 m, float2 d) => true; public static string OtherMemberWidenRefusal(int2 t) => null; }
public static class AIWallData { public static int TileEntityHealth(World w, int2 t) => 100; }
public sealed class WidenPull { public int UX, UY, NX, NY; }
public sealed class BasePlanDig { public string Id = ""d1""; public bool Open = true; public string Phase = AIBaseWiden.PhDig; public List<(int, int)> Dug = new List<(int, int)>(); public List<WidenPull> Pulls = new List<WidenPull>(); }
public sealed class WidenClaims { public void Claim((int, int) t, string me, float now) { } public void Release((int, int) t, string me) { } }
public sealed class WidenState
{
    public WidenClaims Claims = new WidenClaims();
    public void TileFail(string id, (int, int) t, long until) { }
    public void SealWalled(string id, (int, int) t) { }
}
public static class AIBasePlan
{
    public static WidenState Widen = new WidenState();
    public static long Unix = 100;
    public static bool DigOn = true;
    public static void WidenChanged(string s, bool progress = false) { }
}
public enum SealMiss { None, ModRefused, GameRefused, NoBlocks, AccessChanged, Mob }
public static class AIBaseWiden
{
    public const string PhDig = ""dig"", PhSeal = ""seal"";
    public const long TileOutSeconds = 180;
    public const int SealFailMax = 3;
    public enum TileOut { Out, Skip }
    public static TileOut TileFailed(BasePlanDig d, WidenState ws, (int, int) t, string why, long unix) => TileOut.Out;
    public static string Finish(BasePlanDig d, long unix) => """";
    public static void Touch(BasePlanDig d, WidenState ws, long unix) { }
    public static void Skip(BasePlanDig d, (int, int) t, string why) { }
    public static int SealFailed(BasePlanDig d, (int, int) t, SealMiss why) => 1;
    public static bool SealAlreadyResolved(SkillEnd end, bool hasWallNow, bool isPlace) => end == SkillEnd.TargetGone || (isPlace && hasWallNow);
    public static SealMiss SealMissOf(string why) => SealMiss.GameRefused;
}
public sealed class DigContext { }
public static class AIBaseWidenRun { public static DigContext Ctx(World w, Entity p, BasePlanDig d, float now) => null; public static void Ended(BasePlanDig d) { } }
public static class AIBaseWidenSteps { public static void Forget(string id) { } }
public sealed class MineSkill : AISkill
{
    public static bool NextStartOk = true;
    public static string NextReason = """";
    public static string NextShape = """";
    public bool DugByMe;
    public MineSkill(int2 t, bool allowEdge) { }
    public bool Start(World w, Entity p, float now)
    {
        if (!NextStartOk) { Status = SkillStatus.Failed; Reason = NextReason; Failure = FailureReasonFact.Fixed(NextReason, NextShape); return false; }
        Status = SkillStatus.Running; return true;
    }
    public BodyInput Tick(World w, Entity p, float now)
    {
        Status = SkillStatus.Failed; Reason = NextReason; Failure = FailureReasonFact.Fixed(NextReason, NextShape);
        return BodyInput.Idle;
    }
}
public sealed class BreakSkill : AISkill { public static bool GoneOther(AISkill s) => false; }
public sealed class PlaceSkill : AISkill { public bool TileFault; public bool BodyBlocked; }
public sealed class StubSubSkill : AISkill { }
public sealed class BaseDigSkill : AISkill
{
    private const float TouchEvery = 10f, Reach = 10f, NoProgressSeconds = 6f;
    private enum Ph { Walk, Mine }
    private Ph _ph;
    private BasePlanDig D = new BasePlanDig();
    private string Me = ""ai"";
    private (int x, int y) _t, _stand;
    private float _touchAt = 999f, _hpAt = -1f;
    private int _hpLast = -1;
    private AIWalkStep _walk = new AIWalkStep();
    private MineSkill _mine;
    private bool _reportedTileFailure, _hadWalkFail;
    private WalkFailWords _lastWalk;
    private SkillEnd _lastEnd;
    private void Subs(World w) { }
    private bool Breach(World w, AITileReader tr, DigContext c, BasePlanDig d, (int x, int y) t, out (int x, int y) at) { at = default; return false; }
    private void Opened(BasePlanDig d, (int x, int y) t, (int x, int y) at) { }
    private void DugTile(World w, BasePlanDig d, (int x, int y) t, string how, bool direct) { }
    private bool Next(World w, Entity p, float now, out string why) { why = ""done""; return false; }
    private BodyInput FinishTurn(BasePlanDig d, string why) => Finish(SkillStatus.Done, why);
" + digFailed + "\n" + digTick + @"
    public static void Drive()
    {
        var s = new BaseDigSkill { Name = ""기지 넓히기"" };
        // Site 1: Failed helper (:461)
        s.Failed(s.D, (1, 2), ""6초 무진척"", 1f, ""#초 무진척"");
        s.Failed(s.D, (3, 4), ""6초 무진척"", 2f, ""#초 무진척"");

        // Site 2: Tick Walk->Mine Start tool-short (:555)
        s._ph = Ph.Walk; s._t = (1, 2); s._stand = (0, 2);
        MineSkill.NextStartOk = false;
        MineSkill.NextReason = ""도구 부족(피해 10 < 방어 50)"";
        MineSkill.NextShape = ""도구 부족(피해 # < 방어 #)"";
        s.Tick(default, default, 3f);

        // Site 3: Tick Mine Tick tool-short (:599) -> must merge with Site 2!
        s._ph = Ph.Mine; s._t = (3, 4); s._hpAt = 4f; s._hpLast = 100;
        MineSkill.NextStartOk = true;
        MineSkill.NextReason = ""도구 부족(피해 12 < 방어 60)"";
        MineSkill.NextShape = ""도구 부족(피해 # < 방어 #)"";
        s._mine = new MineSkill(new int2(3, 4), false);
        s.Tick(default, default, 4f);
    }
}
public sealed class BaseSealSkill : AISkill
{
    private enum Ph { Next, Break, Pick, Settle, GetDrop, Take, Place }
    private Ph _ph;
    private BasePlanDig D = new BasePlanDig { Phase = AIBaseWiden.PhSeal };
    private (int x, int y) _t;
    private (int x, int y)? _todoFront;
    private bool _broke;
    private float _subAt;
    private int _done;
    private HashSet<(int, int)> _walled = new HashSet<(int, int)>();
    private HashSet<(int, int)> _pull = new HashSet<(int, int)>();
    private Dictionary<(int, int), (int nx, int ny)> _pullFor = new Dictionary<(int, int), (int, int)>();
    private void Log(string s) { }
    private void Place(World w, Entity p, BasePlanDig d, float now) { }
" + sealMiss + "\n" + sealEnded + @"
    public static void Drive()
    {
        var s = new BaseSealSkill { Name = ""넓힌 곳 막기"" };
        // Site 4: Miss (:438)
        s.Miss(s.D, (5, 6), SealMiss.GameRefused, ""3번 눌러도 놓이지 않음(게임 거절)"", 5f, ""#번 눌러도 놓이지 않음(게임 거절)"");
        s.Miss(s.D, (7, 8), SealMiss.GameRefused, ""4번 눌러도 놓이지 않음(게임 거절)"", 6f, ""#번 눌러도 놓이지 않음(게임 거절)"");

        // Site 5: Ended Take failure (:565)
        s._ph = Ph.Take; s._todoFront = (5, 6);
        s.Ended(default, default, new StubSubSkill { Reason = ""상자 10에서 꺼내기 실패"", Failure = FailureReasonFact.Fixed(""상자 10에서 꺼내기 실패"", ""상자 #에서 꺼내기 실패"") }, false, 7f);
        s._ph = Ph.Take; s._todoFront = (7, 8);
        s.Ended(default, default, new StubSubSkill { Reason = ""상자 11에서 꺼내기 실패"", Failure = FailureReasonFact.Fixed(""상자 11에서 꺼내기 실패"", ""상자 #에서 꺼내기 실패"") }, false, 8f);
    }
}
public static class WidenDriver
{
    public static FailureReportBuffer Run()
    {
        AIPlanner.Buffer = new FailureReportBuffer();
        BaseDigSkill.Drive();
        BaseSealSkill.Drive();
        return AIPlanner.Buffer;
    }
}
";
        var asm = RoslynScene.Compile("BaseWidenDirectRecordFailureScene", harness);
        var buf = (FailureReportBuffer)asm.GetType("WidenDriver").GetMethod("Run").Invoke(null, null);
        var facts = buf.TakeFacts(100, 10f).Groups;
        Program.Check(
            facts.Count == 4
            && facts.Any(f => f.GroupKey == "기지 넓히기|basedig:#,#|(#,#) #초 무진척" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "(1,2)", "(3,4)" }))
            && facts.Any(f => f.GroupKey == "기지 넓히기|basedig:#,#|(#,#) 도구 부족(피해 # < 방어 #)" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "(1,2)", "(3,4)" }))
            && facts.Any(f => f.GroupKey == "넓힌 곳 막기|baseseal:#,#|(#,#) #번 눌러도 놓이지 않음(게임 거절)" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "(5,6)", "(7,8)" }))
            && facts.Any(f => f.GroupKey == "넓힌 곳 막기|baseseal:#,#|(#,#) block take failed: 상자 #에서 꺼내기 실패" && f.Count == 2 && f.Targets.SequenceEqual(new[] { "(5,6)", "(7,8)" })),
            "Prod-5. BaseWiden 5 direct RecordFailure sites execute real production paths and merge Start/Tick tool-short, Failed, Miss, and Ended with exact keys, shapes, and tile targets");
    }
}
