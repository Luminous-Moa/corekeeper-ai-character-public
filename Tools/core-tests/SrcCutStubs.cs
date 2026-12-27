// The stubs the cut brain members (srccut/SrcCut.cs → obj/srccut.g.cs, 요리·물뿌리개 시험 보강 2026-11-17) compile on: only
// the fields and calls those members use. The cut code itself is the brain file's; the stubs stand for the game and the ECS.
using System.Collections.Generic;

// what the cut members of any scene ask of the gear sets: a member with none
public static class AIGearSets
{
    public static bool Filling => false;
    public static bool PickOnly(PlanStep st) => false;
    public static string WeaponNow => null;
    public static bool Judge(object server, object player, float now) => false;
    public static bool Apply(object server, object player, string json, List<string> why) => true;
}

namespace SrcCut
{
    // AISkill.cs: the fields a step's end is carried up with (Carry, CarryStop are the cut ones)
    public partial class AISkill
    {
        public WalkStop Stop; public WalkStopFacts StopFacts; public WalkFailWords Walk; public string Reason = "";
        public FailureReasonFact Failure;
        public SkillEnd End;
        public virtual bool IsWalkSkill => false;
        public virtual bool HoldsDoor => false;
        public string NoteWalk(WalkFailWords w) { Walk = w; return w.Reason; }
    }

    // AIBrain.CraftScript.cs: the goal step (Goal.kind) and a candidate row (kind, key)
    class GoalSlot { public GoalKind kind; }
    class AICandidate { public string kind = "", key = ""; public override string ToString() => kind + " " + key; }

    // AIInventory.cs / AICraft.cs: a bag slot, the item facts the game's database gives, the bag
    enum ObjectID { None = 0, CopperBar, WaterCan, Mushroom, WoodMiningPick }
    struct ContainedObjectsBuffer { public ObjectID objectID; public int amount; public int variation; }
    class ObjectInfo { public bool isStackable; }
    static class PugDatabase
    {
        public static readonly Dictionary<ObjectID, ObjectInfo> Infos = new Dictionary<ObjectID, ObjectInfo>();
        public static ObjectInfo GetObjectInfo(ObjectID id, int variation) => Infos.TryGetValue(id, out var i) ? i : null;
    }
    class World { public List<ContainedObjectsBuffer> Main = new List<ContainedObjectsBuffer>(); }
    struct Entity { }
    static partial class AIInventory
    {
        // the main bag's slots are World.Main (the cut Info / Quantity are the real ones)
        public static int MainStart(World world, Entity player) => 0;
        public static int MainEnd(World world, Entity player) => world.Main.Count;
        public static bool Read(World world, Entity player, int i, out ContainedObjectsBuffer value) { value = world.Main[i]; return true; }
        // AIInventoryMenu.cs ChestErrand (unusedfix-8): every listed slot is carried (main bag or hotbar)
        public static bool IsCarried(World world, Entity player, int slot) => true;
    }
    // AIInventoryMenu.cs ChestErrand (unusedfix-8 결함 B): the goal's pinned slot (-1 none) and one listed bag item
    class AIGoal { public int slot = -1; }
    class MenuItem { public ContainedObjectsBuffer value; public int slot; }
}
