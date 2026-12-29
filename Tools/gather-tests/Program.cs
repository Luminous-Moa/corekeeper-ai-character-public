using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

internal static class Program
{
    private static int checks;
    private static readonly Entity Player = new Entity { Index=1, Version=1 };
    private static AIGatherTarget Target(string key,int x,string kind="mine") => new AIGatherTarget(kind,key,kind+":copper",new int2(x,0),new Entity{Index=x+2,Version=1},ObjectID.CopperOre,0,0,false,0,true);
    private static void Check(bool ok,string why) { if (!ok) throw new Exception(why); checks++; if (Environment.GetEnvironmentVariable("GATHER_TESTS_VERBOSE")!=null) Console.WriteLine("  [OK] "+why); }
    private static AIGatherSkill Start(FakeWorld world, params AIGatherTarget[] targets)
    { var skill=new AIGatherSkill(new AIGatherSelection(Player,"selected",targets),world); Check(skill.Start(new World(),Player,0),"start"); return skill; }
    private static void Run(AIGatherSkill s, float until=40)
    { for(float t=0;t<until && s.Status==SkillStatus.Running;t+=1) s.Tick(new World(),Player,t); }
    public static int Main()
    {
        ObservedItemNamesFarBreak();
        ExplicitLimits();
        ActiveOrderLimits();
        DiscoveryWatch();
        ProductionCandidates();
        BreakGroupGives();
        RootFastGroup();
        var targets=new List<AIGatherTarget>{Target("a",0),Target("b",1),Target("c",4),Target("d",1,"break")};
        var groups=AIGatheringRules.Components(targets,t=>t.Family,t=>t.Tile.x,t=>t.Tile.y);
        Check(groups.Count==3 && groups[0].Count==2,"only same family touching cells join");
        targets.Clear(); for(int i=0;i<301;i++)targets.Add(Target(i.ToString(),i));
        Check(AIGatheringRules.Components(targets,t=>t.Family,t=>t.Tile.x,t=>t.Tile.y)[0].Count==301,"no 30-target cap");
        var selection=new AIGatherSelection(Player,"fixed",targets);
        targets.Clear(); var exposed=selection.Targets; exposed[0]=Target("replacement",999);
        Check(selection.Count==301 && selection.Targets[0].Key=="0","selection is copied and immutable to caller");
        var world=new FakeWorld(); world.Alive.Add("a"); world.Alive.Add("b");
        var s=Start(world,Target("a",0),Target("b",1));
        world.Alive.Add("newly-visible"); Run(s);
        Check(s.Status==SkillStatus.Done && s.CompletedTargets==2,"selected targets complete");
        Check(world.Trace.Count==4 && world.Trace[0]=="act:a" && world.Trace[1]=="recover:a" && world.Trace[2]=="act:b" && world.Trace[3]=="recover:b","actual sequence approach/action then recovery without reselect");
        Check(world.Alive.Contains("newly-visible") && s.Received[ObjectID.CopperOre]==4,"new target excluded and actual item counts independent of target count");
        Check(world.Cleanups==4,"child resources disposed once");
        world=new FakeWorld(); world.Alive.Add("a");world.Alive.Add("b");
        s=Start(world,Target("a",0),Target("b",1));
        s.Tick(new World(),Player,0);s.Tick(new World(),Player,1);
        var rest=s.RemainingSelection; s.Cleanup(new World()); int prior=world.Trace.Count;
        s.Tick(new World(),Player,20);
        Check(world.Trace.Count==prior,"interrupted group never starts another child");
        Check(rest.Count==2,"interrupted active target retained in snapshot");
        var resumed=new AIGatherSkill(rest,world); resumed.Start(new World(),Player,20);Run(resumed);
        Check(resumed.Status==SkillStatus.Done && world.Trace.Contains("act:b"),"resume safely skips already gone target and executes remaining snapshot");
        world=new FakeWorld();world.Alive.Add("b");
        s=Start(world,Target("gone",0),Target("b",1));Run(s);
        Check(s.CompletedTargets==1 && s.Reason.Contains("변경 1"),"missing targets are not counted as successful harvest");
        world=new FakeWorld{Fail="a"};world.Alive.Add("a");world.Alive.Add("b");
        s=Start(world,Target("a",0),Target("b",1));Run(s);
        Check(s.Status==SkillStatus.Failed && !world.Trace.Contains("act:b"),"failed action returns evidence without selecting a different target");
        world=new FakeWorld{Give=0};world.Alive.Add("a");
        s=Start(world,Target("a",0));Run(s);
        Check(s.CompletedTargets==1 && s.Received.Count==0,"destroyed target does not imply received inventory");
        world=new FakeWorld{LeavePickup=true};world.Alive.Add("a");
        s=Start(world,Target("a",0,"pickup"));Run(s);
        Check(s.Status==SkillStatus.Failed && s.CompletedTargets==0,"pickup that remains on ground is not claimed collected");
        var previous=new Dictionary<ObjectID,int>{{ObjectID.CopperOre,10}};
        var received=new Dictionary<ObjectID,long>();
        AIGatheringRules.Observe(previous,new Dictionary<ObjectID,int>{{ObjectID.CopperOre,12}},received);
        AIGatheringRules.Observe(previous,new Dictionary<ObjectID,int>{{ObjectID.CopperOre,1}},received);
        AIGatheringRules.Observe(previous,new Dictionary<ObjectID,int>{{ObjectID.CopperOre,4}},received);
        Check(received[ObjectID.CopperOre]==5,"observed gain survives spending and accumulates next pickup");
        PlacedWallCheck();
        RecoverySkipCheck();
        DestApproachWalkOnlyForBodyCheck();
        Console.WriteLine($"PASS {checks} production gathering sequence checks");return 0;
    }
    private static void RecoverySkipCheck()
    {
        var rt = new AIGatherRuntime();
        var w = new World();
        var em = w.EntityManager;
        var target = new AIGatherTarget("mine", "mine:5,6", "mine:copper", new int2(5, 6), default, ObjectID.CopperOre, 0, 1, false, 0, true);
        var dropDirt = new Entity { Index = 50, Version = 1 };
        em.Set(dropDirt, new PickUpItemCD { state = PickUpItemState.OnGround });
        em.Set(dropDirt, new Unity.Transforms.LocalTransform { Position = new float3(5.2f, 0f, 6.1f) });
        em.Buffer(dropDirt, new ContainedObjectsBuffer { objectID = ObjectID.WallDirtBlock, amount = 1 });
        AIBody.Position = new float3(4f, 0f, 6f);
        try
        {
            AIHubPolicyGame.TestSkipDrop = (e, id) => id == ObjectID.WallDirtBlock;
            Check(rt.Recovery(w, Player, target) == null, "AIGatherRuntime.Recovery skips expedition-suppressed drops without 3s walk/settle");
            Check(!RootPull.DropLeft(w, Player, target.Tile), "RootPull.DropLeft skips expedition-suppressed drops");
            bool allSkipped = AIHubPolicyGame.AllVisibleDropsSkippedNear(w, Player, (float2)target.Tile, 2.5f, out bool sawSkipped, out bool sawNonSkipped);
            Check(allSkipped && sawSkipped && !sawNonSkipped, "AllVisibleDropsSkippedNear true when only skipped drops remain near target");

            var dropOre = new Entity { Index = 51, Version = 1 };
            em.Set(dropOre, new PickUpItemCD { state = PickUpItemState.OnGround });
            em.Set(dropOre, new Unity.Transforms.LocalTransform { Position = new float3(5.1f, 0f, 6.0f) });
            em.Buffer(dropOre, new ContainedObjectsBuffer { objectID = ObjectID.CopperOre, amount = 1 });
            Check(rt.Recovery(w, Player, target) != null, "AIGatherRuntime.Recovery still walks when a non-skipped drop remains near target");
            bool mixedSkipped = AIHubPolicyGame.AllVisibleDropsSkippedNear(w, Player, (float2)target.Tile, 2.5f, out sawSkipped, out sawNonSkipped);
            Check(!mixedSkipped && sawSkipped && sawNonSkipped, "AllVisibleDropsSkippedNear false when a non-skipped drop is also present");
        }
        finally
        {
            AIHubPolicyGame.TestSkipDrop = null;
            AIBody.Position = default;
        }
    }
    private static void PlacedWallCheck()
    {
        var rt = new AIGatherRuntime();
        var w = new World();
        var tPlaced = new int2(3, 4);
        var tDoorSide = new int2(4, 5);
        var tNatural = new int2(5, 6);
        AITileReader.Walls[tPlaced] = new AITileReader.Wall { tileset = 1, ore = false, oreTileset = 0 };
        AITileReader.Walls[tDoorSide] = new AITileReader.Wall { tileset = 1, ore = false, oreTileset = 0 };
        AITileReader.Walls[tNatural] = new AITileReader.Wall { tileset = 1, ore = false, oreTileset = 0 };
        var gPlaced = new AIGatherTarget("mine", "mine:3,4", "mine:wall", tPlaced, default, ObjectID.WallDirtBlock, 0, 1, false, 0, true);
        var gDoorSide = new AIGatherTarget("mine", "mine:4,5", "mine:wall", tDoorSide, default, ObjectID.WallDirtBlock, 0, 1, false, 0, true);
        var gNatural = new AIGatherTarget("mine", "mine:5,6", "mine:wall", tNatural, default, ObjectID.WallDirtBlock, 0, 1, false, 0, true);
        AIWayLayer.PlacedWall = (p, o) => p == tPlaced;
        AIEdge.Edge.Add(tDoorSide);
        try
        {
            Check(rt.Check(w, Player, gPlaced) != null, "in-base placed wall is rejected by AIGatherRuntime.Check");
            Check(rt.Check(w, Player, gDoorSide) != null, "natural door-side protected wall is rejected by AIGatherRuntime.Check via AIEdge.IsProtectedWall");
            Check(rt.Check(w, Player, gNatural) == null, "natural wall passes AIGatherRuntime.Check");
            AIEdge.BaseAreaGatherWalls.Add(tNatural);
            Check(rt.Check(w, Player, gNatural) != null, "S4 base-area wall is rejected by AIGatherRuntime.Check via AIEdge.IsProtectedGatherWall");
            AIEdge.BaseAreaGatherWalls.Remove(tNatural);
            AIBrain.GatherMoreOnActive = true;
            AIBrain.GatherMoreHasWorkingPickValue = false;
            Check(rt.Check(w, Player, gNatural) != null, "active gather_more without working pick is rejected for mine target");
            AIBrain.GatherMoreHasWorkingPickValue = true;
            Check(rt.Check(w, Player, gNatural) == null, "active gather_more with working pick passes for natural mine target");
            AIBrain.GatherMoreOnActive = false;
            var ms = rt.Begin(gNatural) as MineSkill;
            Check(ms != null, "AIGatherRuntime.Begin creates MineSkill for natural wall");
        }
        finally
        {
            AIBrain.GatherMoreOnActive = false;
            AIBrain.GatherMoreHasWorkingPickValue = true;
            AIEdge.BaseAreaGatherWalls.Clear();
            AIWayLayer.PlacedWall = null;
            AIEdge.Edge.Remove(tDoorSide);
            AITileReader.Walls.Remove(tPlaced);
            AITileReader.Walls.Remove(tDoorSide);
            AITileReader.Walls.Remove(tNatural);
        }
    }
    // Delta-1 N3/C1: AIGatherSkill reports CanDigOrFill for destructive targets/children and aborts on first body tick with 0 child starts/ticks under DestApproachWalkOnlyForBody.
    private static void DestApproachWalkOnlyForBodyCheck()
    {
        var w = new World();
        try
        {
            // 1) CanDigOrFill is true for mine/root/break targets and false for pickup-only targets.
            var fw = new FakeWorld(); fw.Alive.Add("m1"); fw.Alive.Add("p1");
            var mineSkill = new AIGatherSkill(new AIGatherSelection(Player, "gather:mine:1,0", new[] { Target("m1", 1, "mine") }), fw);
            var pickupSkill = new AIGatherSkill(new AIGatherSelection(Player, "gather:pickup:2,0", new[] { Target("p1", 2, "pickup") }), fw);
            Check(mineSkill.CanDigOrFill && !pickupSkill.CanDigOrFill, "W5a-N3/C1 gather CanDigOrFill true for mine and false for pickup");

            // 2) DestApproachWalkOnlyForBody=true prevents new destructive child start on first Tick (0 child starts & 0 ticks).
            AIBrain.DestApproachWalkOnly = true;
            AIBrain.DestApproachWalkOnlyForBody = true;
            var fwNew = new FakeWorld(); fwNew.Alive.Add("m1");
            var sNew = Start(fwNew, Target("m1", 1, "mine"));
            var inpNew = sNew.Tick(w, Player, 1f);
            Check(sNew.Status == SkillStatus.Failed && fwNew.Trace.Count == 0 && !inpNew.primary && !inpNew.secondary,
                "W5a-N3/C1 gather:mine fails on first tick under DestApproachWalkOnlyForBody with 0 child starts");

            // 3) Already-running MineSkill child is closed before ticking when DestApproachWalkOnlyForBody turns true mid-run.
            AIBrain.DestApproachWalkOnlyForBody = false;
            var mineChild = new CountingMineSkill(new int2(3, 0));
            var rtHold = new CustomChildRuntime(mineChild);
            var sRun = new AIGatherSkill(new AIGatherSelection(Player, "gather:mine:3,0", new[] { Target("m3", 3, "mine") }), rtHold);
            Check(sRun.Start(w, Player, 0f), "W5a-N3/C1 gather mid-run start");
            sRun.Tick(w, Player, 1f);
            int ticksBefore = mineChild.Ticks;
            Check(ticksBefore == 1 && sRun.Status == SkillStatus.Running, "W5a-N3/C1 gather mid-run child ticked once while body guard off");
            AIBrain.DestApproachWalkOnlyForBody = true;
            var inpMid = sRun.Tick(w, Player, 2f);
            Check(sRun.Status == SkillStatus.Failed && mineChild.Ticks == ticksBefore && mineChild.Cleaned == 1 && !inpMid.primary && !inpMid.secondary,
                "W5a-N3/C1 gather mid-run destructive child aborted with 0 extra ticks under DestApproachWalkOnlyForBody");

            // 4) Real AIGatherRuntime.Begin refuses mine/root/break when DestApproachWalkOnlyForBody=true, allows when false (even if DestApproachWalkOnly=true).
            var realRt = new AIGatherRuntime();
            Check(realRt.Begin(Target("m4", 4, "mine")) == null && realRt.Begin(Target("r4", 4, "root")) == null && realRt.Begin(Target("b4", 4, "break")) == null,
                "W5a-N3/C1 AIGatherRuntime.Begin returns null for mine/root/break under DestApproachWalkOnlyForBody");
            AIBrain.DestApproachWalkOnlyForBody = false;
            Check(realRt.Begin(Target("m4", 4, "mine")) is MineSkill,
                "W5a-N3/C1 AIGatherRuntime.Begin allows MineSkill when DestApproachWalkOnlyForBody=false even with DestApproachWalkOnly=true");
        }
        finally
        {
            AIBrain.DestApproachWalkOnly = false;
            AIBrain.DestApproachWalkOnlyForBody = false;
        }
    }
    private sealed class CountingMineSkill : MineSkill
    {
        public int Ticks, Cleaned;
        public CountingMineSkill(int2 tile) : base(tile, false) { }
        public override bool Start(World server, Entity player, float now) => true;
        public override BodyInput Tick(World server, Entity player, float now) { Ticks++; return new BodyInput { primary = true }; }
        public override void Cleanup(World server) { Cleaned++; }
    }
    private sealed class CustomChildRuntime : IAIGatherRuntime
    {
        private readonly AISkill _child;
        public CustomChildRuntime(AISkill child) { _child = child; }
        public string Check(World w, Entity p, AIGatherTarget t) => null;
        public AISkill Begin(AIGatherTarget t) => _child;
        public AISkill Recovery(World w, Entity p, AIGatherTarget t) => null;
        public Dictionary<ObjectID, int> Counts(World w, Entity p) => new Dictionary<ObjectID, int>();
        public float3 Position(World w, Entity p) => default;
        public bool DropLeft(World w, Entity p, AIGatherTarget t) => false;
        public bool MayJoin(World w, Entity p, AIGatherTarget t) => false;
        public bool RootGoal(World w, Entity p, out long count, out long progress, out long flying) { count = 0; progress = 0; flying = 0; return false; }
    }
    private static void ExplicitLimits()
    {
        AIGoals.Goal=new AIGoal{kind=GoalKind.Gather,item=ObjectID.CopperOre,count=10,maxCount=10};
        AIBody.Bag.Clear();AIBody.Bag[ObjectID.CopperOre]=9;
        var world=new FakeWorld{Give=1};world.Bag[ObjectID.CopperOre]=9;
        var targets=new List<AIGatherTarget>();
        for(int i=0;i<5;i++)
        { string key="drop"+i;world.Alive.Add(key);targets.Add(new AIGatherTarget("pickup",key,"copper",new int2(i,0),default,ObjectID.CopperOre,0,0,false,0,true,1)); }
        var skill=Start(world,targets.ToArray());Run(skill,20);
        Check(skill.Status==SkillStatus.Running&&skill.CompletedTargets==1&&world.Trace.Count==1,"explicit 9/10 ceiling rechecked before every target in a five-target selection");
        Check(skill.ExecutionObservations.Exists(s=>s.Contains("명시 확보 상한"))&&skill.RemainingSelection.Count==4,"ceiling pauses with evidence and preserves original remaining selection without completing goal");
        AITileReader.Walls[new int2(0,0)]=new AITileReader.Wall{tileset=1,ore=true,oreTileset=4};
        var native=Start(world,Target("unknown-native",0));world.Alive.Add("unknown-native");Run(native,5);
        Check(!world.Trace.Contains("act:unknown-native")&&native.ExecutionObservations.Exists(s=>s.Contains("최대 산출량")),"unknown native yield pauses rather than silently overshooting a user ceiling");
        var oversized=new AIGatherTarget("pickup","big","copper",new int2(0,0),default,ObjectID.CopperOre,0,0,false,0,true,2);
        world.Alive.Add("big");var large=Start(world,oversized);Run(large,5);
        Check(!world.Trace.Contains("act:big")&&large.ExecutionObservations.Exists(s=>s.Contains("부분 회수")),"indivisible stack larger than remaining allowance is reported without executing");
        AIGoals.Goal=new AIGoal{kind=GoalKind.Gather,item=ObjectID.CopperOre,count=10};
        world=new FakeWorld{Give=1};world.Bag[ObjectID.CopperOre]=9;foreach(var t in targets)world.Alive.Add(t.Key);
        skill=Start(world,targets.ToArray());Run(skill);
        Check(skill.Status==SkillStatus.Done&&skill.CompletedTargets==5&&world.Bag[ObjectID.CopperOre]==14,"ordinary goal count remains a target and never becomes an execution ceiling");
        Check(AIGatheringRules.LimitForm("gather",200,-1)==null&&AIGatheringRules.LimitForm("gather",10,9)!=null,"no default limit and contradictory explicit ceiling rejected");
        AIGoals.Goal=new AIGoal();AIBody.Bag.Clear();
    }
    private static void DiscoveryWatch()
    {
        var world=new FakeWorld();world.Alive.Add("a");world.Alive.Add("b");
        var skill=Start(world,Target("a",0),Target("b",1));
        var seen=new AIObservation();seen.wallTiles.Add((new int2(7,2),1,true,4,false));seen.wallTiles.Add((new int2(8,2),1,true,4,true));
        seen.items.Add((ObjectID.CopperOre,1,new float3{x=0,y=0,z=0},0));
        skill.ObserveDiscoveries(seen);skill.ObserveDiscoveries(seen);
        Check(skill.ExecutionObservations.Count==1&&skill.ExecutionObservations[0].Contains("새로 보이는 광맥 7,2")&&!skill.ExecutionObservations[0].Contains("8,2"),"new visible resource wakes judgement once; immune ore walls and selected-target recovery drops do not create another discovery");
        seen.rootTiles.Add((new int2(9,2),3));skill.ObserveDiscoveries(seen);skill.ObserveDiscoveries(seen);
        Check(skill.ExecutionObservations.Count==2&&skill.ExecutionObservations[1].Contains("새로 보이는 뿌리"),"visible root discovery wakes judgement once through the same fact path");
        Check(skill.Status==SkillStatus.Running&&skill.Selection.Count==2,"new discovery retains running body and immutable original target selection");
        Run(skill);Check(world.Trace.Count==4,"discovery does not add work or interrupt original selected patch");
    }
    private static void ActiveOrderLimits()
    {
        AIGoals.Goal=new AIGoal{kind=GoalKind.Home};
        AIExpedition.Limits=new[]{new ExpeditionLimit{OrderId=17,Item="CopperOre",Maximum=10,Acquired=9},new ExpeditionLimit{OrderId=18,Item="Wood",Maximum=1,Acquired=1}};
        var world=new FakeWorld{Give=1};world.Bag[ObjectID.CopperOre]=9;
        var targets=new List<AIGatherTarget>();
        for(int i=0;i<5;i++){string key="carried"+i;world.Alive.Add(key);targets.Add(new AIGatherTarget("pickup",key,"copper",new int2(i,0),default,ObjectID.CopperOre,0,0,false,0,false,1));}
        var skill=Start(world,targets.ToArray());Run(skill);
        Check(skill.CompletedTargets==1&&skill.Status==SkillStatus.Running,"active original-order ceiling applies per-target during Home stage independent of current GoalKind and progress");
        Check(AIGathering.LimitNote(new World(),Player).Contains("원부탁#17")&&AIGathering.LimitNote(new World(),Player).Contains("원부탁#18"),"reports identify all active owner/item conditions");
        var wood=new AIGatherTarget("pickup","wood","wood",default,default,ObjectID.Wood,0,0,false,0,false,1);
        Check(AIGathering.LimitTarget(new World(),Player,wood)!=null,"second active item condition also applies without first-condition substitution");
        var mushroom=new AIGatherTarget("pickup","mushroom","mushroom",default,default,ObjectID.Mushroom,0,0,false,0,true,1);
        Check(AIGathering.LimitTarget(new World(),Player,mushroom)==null,"known different pickup item is not bound by unrelated active item ceiling despite progress flag");
        AIExpedition.Limits=Array.Empty<ExpeditionLimit>();
        Check(AIGathering.LimitTarget(new World(),Player,wood)==null,"owner service releasing conditions removes guard without reading previous goal ceiling");
        AIExpedition.Limits=null;AIGoals.Goal=new AIGoal();AIBody.Bag.Clear();
    }
    // N13 (2026-11-09 재실기 #1): the break at (15,1) was outside AddCandidates' sight check, kept itemId None and was
    // counted as "None 1곳" in the field facts. ObservedItem names it by the object it targets, like the visible one.
    private static void ObservedItemNamesFarBreak()
    {
        AITileReader.Walls.Clear(); AIBody.Bag.Clear(); AIVision.Hidden.Clear();
        var world=new World(); var em=world.EntityManager;
        var near=new Entity{Index=95945,Version=1}; var far=new Entity{Index=86484,Version=1};
        em.Set(near,new ObjectDataCD{objectID=ObjectID.Mushroom}); em.Set(far,new ObjectDataCD{objectID=ObjectID.Mushroom});
        AIVision.Hidden.Add(new int2(15,1));
        var choices=new List<AICandidate>{
            new AICandidate{kind="break",key="break:95945",entity=near,tile=new int2(10,1)},
            new AICandidate{kind="break",key="break:86484",entity=far,tile=new int2(15,1)}};
        AIGathering.AddCandidates(world,Player,new AIObservation(),choices);
        Check(choices[0].itemId==ObjectID.Mushroom&&choices[1].itemId==ObjectID.None,"N13 scene: the break outside the sight check keeps item None");
        Check(AIGathering.ObservedItem(world,choices[1])==ObjectID.Mushroom&&AIGathering.ObservedItem(world,choices[0])==ObjectID.Mushroom,"N13: ObservedItem names the far break by its object, like the near one");
        Check(AIGathering.ObservedItem(world,new AICandidate{kind="root",tile=new int2(3,3)})==ObjectID.Wood,"N13: a root without item is named by its product");
        AIVision.Hidden.Clear();
    }
    // review 막음-2 (2026-11-08): a production break group yields what its members yield (gives), not the broken object's id
    private static void BreakGroupGives()
    {
        AITileReader.Walls.Clear(); AIBody.Bag.Clear(); AIVision.Hidden.Clear();
        var world=new World(); var em=world.EntityManager; var choices=new List<AICandidate>();
        for(int i=0;i<2;i++)
        {
            var e=new Entity{Index=900+i,Version=1}; em.Set(e,new ObjectDataCD{objectID=ObjectID.WallDirtBlock});
            choices.Add(new AICandidate{kind="break",key="break:"+(900+i),entity=e,tile=new int2(i,5),gives=new List<ObjectID>{ObjectID.Wood},hungerFood=i==1});
        }
        AIGathering.AddCandidates(world,Player,new AIObservation(),choices);
        var g=choices.Find(c=>c.kind=="gather_group");
        Check(g!=null&&g.gives!=null&&g.gives.Count==1&&g.gives[0]==ObjectID.Wood&&g.hungerFood&&g.itemId==ObjectID.WallDirtBlock,"review 막음-2: a break group carries its members' gives (Wood) and hunger-food mark, while its item id stays the object's");
    }
    private static void ProductionCandidates()
    {
        AITileReader.Walls.Clear(); AIBody.Bag.Clear(); AIVision.Hidden.Clear();
        var world=new World(); var choices=new List<AICandidate>();
        for(int i=0;i<3;i++)
        {
            var tile=new int2(i,0);AITileReader.Walls[tile]=new AITileReader.Wall{tileset=2,ore=true,oreTileset=4};
            choices.Add(new AICandidate{kind="mine",key="mine:"+i+",0",tile=tile,progress=true});
        }
        AIVision.Hidden.Add(new int2(2,0));
        AIGathering.AddCandidates(world,Player,new AIObservation(),choices);
        var candidate=choices.Find(c=>c.kind=="gather_group");
        Check(choices.Count==4&&candidate.gather.Count==2,"production producer preserves individuals and groups only visible eligible inputs");
        Check(candidate.itemId==ObjectID.CopperOre && choices[0].itemId==ObjectID.CopperOre,"ore patch classified by observed ore instead of wall drop");
        Check(!candidate.explosiveWall,"a group of plain walls is not explosive");
        var risky=new List<AICandidate>();
        for(int i=0;i<2;i++)
        {
            var tile=new int2(i,7);AITileReader.Walls[tile]=new AITileReader.Wall{tileset=2,ore=true,oreTileset=4};
            risky.Add(new AICandidate{kind="mine",key="mine:"+i+",7",tile=tile,progress=true,explosiveWall=i==1});
        }
        AIGathering.AddCandidates(world,Player,new AIObservation(),risky);
        var riskyGroup=risky.Find(c=>c.kind=="gather_group");
        Check(riskyGroup!=null&&riskyGroup.explosiveWall,"one explosive member makes the group explosive from the member field");
        Check(AIGathering.Stale(world,Player,candidate)==null,"production exact-target stale gate accepts observed targets");
        AITileReader.Walls[new int2(3,0)]=new AITileReader.Wall{tileset=2,ore=true,oreTileset=4};
        var skill=(AIGatherSkill)AIGathering.Make(candidate);skill.Start(world,Player,0);
        skill.Tick(world,Player,0);
        Check(skill.Status==SkillStatus.Done,"no extra recovery delay when existing harvest already collected drops");
        for(int t=0;t<20&&skill.Status==SkillStatus.Running;t++)skill.Tick(world,Player,t);
        Check(skill.Status==SkillStatus.Done&&skill.CompletedTargets==2&&skill.Received[ObjectID.CopperOre]==4,"production candidate to Make to actual runtime adapter to sequence receipt");
        Check(AITileReader.Walls.ContainsKey(new int2(2,0))&&AITileReader.Walls.ContainsKey(new int2(3,0)),"hidden/newly exposed walls never added");
        Check(AIGathering.Stale(world,Player,candidate)!=null,"consumed snapshot cannot be reused");
        AIVision.Hidden.Clear();
        var old=Target("entity",1,"break");var replacement=new Entity{Index=old.Entity.Index,Version=old.Entity.Version+1};
        world.EntityManager.Set(replacement,new HealthCD{health=10});
        Check(new AIGatherRuntime().Check(world,Player,old)!=null,"entity version replacement rejected");
        var tileTarget=Target("wall",1);
        AITileReader.Walls[tileTarget.Tile]=new AITileReader.Wall{tileset=99};
        Check(new AIGatherRuntime().Check(world,Player,tileTarget)!=null,"changed wall source rejected");
        var drop=new Entity{Index=90,Version=1};
        world.EntityManager.Set(drop,new PickUpItemCD{state=PickUpItemState.OnGround});
        world.EntityManager.Set(drop,new Unity.Transforms.LocalTransform{Position=new float3{x=1,z=0}});
        world.EntityManager.Buffer(drop,new ContainedObjectsBuffer{objectID=ObjectID.CopperOre});
        Check(new AIGatherRuntime().Recovery(world,Player,tileTarget)!=null,"visible remaining drop triggers recovery approach");
        world.EntityManager.Set(drop,new PickUpItemCD{state=PickUpItemState.HasBeenPickedUp});
        Check(new AIGatherRuntime().Recovery(world,Player,tileTarget)==null,"already collected drop does not add a recovery wait");
        world.EntityManager.Set(drop,new PickUpItemCD{state=PickUpItemState.OnGround});
        world.EntityManager.Buffer(drop,new ContainedObjectsBuffer{objectID=ObjectID.CopperOre,amount=1});
        AIGoals.Goal=new AIGoal{kind=GoalKind.Gather,item=ObjectID.CopperOre,count=10,maxCount=10};AIBody.Bag[ObjectID.CopperOre]=9;
        var single=new AICandidate{kind="pickup",tile=new int2(1,0),itemId=ObjectID.CopperOre,progress=true};
        Check(AIGathering.LimitReason(world,Player,single)==null,"production direct pickup gate accepts currently observed one-item stack within explicit remaining one");
        world.EntityManager.Buffer(drop,new ContainedObjectsBuffer{objectID=ObjectID.CopperOre,amount=2});
        Check(AIGathering.LimitReason(world,Player,single)!=null,"delayed direct pickup reobserves increased indivisible stack and rejects possible excess");
        Check(AIGathering.LimitReason(world,Player,new AICandidate{kind="mine",tile=tileTarget.Tile,itemId=ObjectID.None,progress=false})!=null,"production individual mine reads real target despite false progress and absent item metadata");
        Check(AIGathering.LimitReason(world,Player,new AICandidate{kind="edgemat",tile=tileTarget.Tile})!=null,"edgemat cannot bypass actual wall destruction ceiling");
        AITunnel.Next=new TunnelPlan();AITunnel.Next.walls.Add((tileTarget.Tile,ObjectID.None,1));
        Check(AIGathering.LimitReason(world,Player,new AICandidate{kind="dig",tile=new int2(20,0)})!=null,"false-progress dig tests actual route wall instead of only final destination metadata");
        AITunnel.Next.walls.Clear();
        Check(AIGathering.LimitReason(world,Player,new AICandidate{kind="dig",tile=new int2(20,0)})==null,"confirmed non-destructive pure walk remains available under explicit ceiling");
        Check(AIGathering.LimitReason(world,Player,new AICandidate{kind="dig",progress=true})==null,"progress metadata does not turn confirmed pure walking into resource production");
        AIGoals.Goal.maxCount=-1;
        Check(AIGathering.LimitReason(world,Player,single)==null,"same direct pickup allowed for ordinary target without maximum");
        AIGoals.Goal=new AIGoal();AIBody.Bag.Clear();
    }
    // Root-only selections can grow, reorder and skip the walk to incoming drops. Mixed selections remain fixed.
    private static AIGatherTarget Root(int x,int y,int tileset=3) => new AIGatherTarget("root","root:"+x+","+y,"root:"+tileset,new int2(x,y),Entity.Null,ObjectID.Wood,0,tileset,false,0,true);
    private static float RunFine(AIGatherSkill s,float until=60,float dt=0.05f)
    { float t=0; for(;t<until && s.Status==SkillStatus.Running;t+=dt) s.Tick(new World(),Player,t); return t; }
    private static FakeWorld Roots(params AIGatherTarget[] ts){ var w=new FakeWorld{Me=new float3{x=100,z=100}}; foreach(var t in ts) w.Alive.Add(t.Key); return w; }
    private static string Acts(FakeWorld w)=>string.Join(" ",w.Trace);
    private static void RootFastGroup()
    {
        AIGoals.Goal=new AIGoal(); AIBody.Bag.Clear(); AIEdge.Edge.Clear(); RootPull.Nexts.Clear(); RootPull.Flying="";
        var sel=new[]{Root(0,0),Root(5,0),Root(1,0)};
        // A mixed selection keeps its order, reports new roots and waits 3 s after each recovery.
        var mixed = new[] { Root(0,0), Target("ore",5), Root(1,0) };
        var mixedWorld = Roots(mixed);
        var mixedGroup = Start(mixedWorld, mixed);
        var seen = new AIObservation();
        seen.rootTiles.Add((new int2(2,0),3));
        mixedGroup.ObserveDiscoveries(seen);
        float mixedTime = RunFine(mixedGroup);
        Check(mixedGroup.Status == SkillStatus.Done && Acts(mixedWorld) == "act:root:0,0 recover:root:0,0 act:ore recover:ore act:root:1,0 recover:root:1,0" && mixedTime >= 9f,
            "a mixed group keeps selection order and the fixed recovery wait: "+Acts(mixedWorld));
        Check(mixedGroup.ExecutionObservations.Exists(o=>o.Contains("새로 보이는 뿌리 2,0")) && mixedGroup.Reason.Contains("새 대상은 포함하지 않음"),
            "a mixed group reports a new root and retains its original selection");

        var w1=Roots(sel); w1.Left=t=>false; var s1=Start(w1,sel);
        float t1=RunFine(s1);
        Check(s1.Status==SkillStatus.Done && Acts(w1)=="act:root:0,0 act:root:1,0 act:root:5,0","rootfast on: no walk to drops already flying in; after (0,0) the root nearest it (1,0), then (5,0) ("+Acts(w1)+")");
        Check(t1<3f && s1.Received[ObjectID.Wood]==6 && s1.CompletedTargets==3,"root group: 6 wood from 3 roots in "+t1.ToString("F2")+" s");
        Check(s1.Facts.Exists(f=>f.StartsWith("선택 당시 대상 3개(뿌리:"))&&s1.Reason.Contains("덧붙인 뿌리 0")&&!s1.Reason.Contains("새 대상은 포함하지 않음"),"rootfast on: the start fact and the summary say the new ways: "+s1.Reason);
        // on: a drop left lying (not flying in) still gets the walk; the settle ends as soon as none is left
        var w2=Roots(sel); w2.Left=t=>!w2.Trace.Contains("recover:"+t.Key); var s2=Start(w2,sel);
        float t2=RunFine(s2);
        Check(s2.Status==SkillStatus.Done && Acts(w2)=="act:root:0,0 recover:root:0,0 act:root:1,0 recover:root:1,0 act:root:5,0 recover:root:5,0" && t2<3f,"rootfast on: a drop lying there is walked to, the settle ends once it is gone ("+t2.ToString("F2")+" s, "+Acts(w2)+")");
        // on: one in reach of the body first
        var near=new[]{Root(0,0),Root(-3,0),Root(4,1)};
        var w3=Roots(near); w3.Left=t=>false; w3.Me=new float3{x=4,z=0}; var s3=Start(w3,near); RunFine(s3);
        Check(Acts(w3)=="act:root:0,0 act:root:4,1 act:root:-3,0","rootfast on: the root in reach of the body (4,1) goes before the one nearer the cut (-3,0) ("+Acts(w3)+")");
        // on: roots that come into view — touching and of the kind: taken in; far, other kind, base edge: reported
        var w4=Roots(sel); w4.Left=t=>false; var s4=Start(w4,sel);
        var o4=new AIObservation(); o4.rootTiles.Add((new int2(2,1),3)); o4.rootTiles.Add((new int2(9,9),3)); o4.rootTiles.Add((new int2(6,0),4)); o4.rootTiles.Add((new int2(-1,1),3));
        foreach(var r in new[]{"root:2,1","root:9,9","root:6,0","root:-1,1"}) w4.Alive.Add(r);
        w4.Join=t=>!t.Tile.Equals(new int2(-1,1));   // the runtime says no (the base edge: AIGatherRuntime.MayJoin below)
        s4.ObserveDiscoveries(o4); float t4=RunFine(s4);
        Check(s4.Status==SkillStatus.Done && w4.Trace.Contains("act:root:2,1") && !w4.Trace.Contains("act:root:9,9") && !w4.Trace.Contains("act:root:6,0") && !w4.Trace.Contains("act:root:-1,1") && s4.CompletedTargets==4,"rootfast on: the touching root of the kind (2,1) is taken in and cut; far / other kind / base edge are not ("+Acts(w4)+")");
        var rep4=string.Join(" | ",s4.ExecutionObservations);
        Check(rep4.Contains("새로 보이는 뿌리 9,9")&&rep4.Contains("새로 보이는 뿌리 6,0")&&rep4.Contains("새로 보이는 뿌리 -1,1")&&!rep4.Contains("2,1")&&s4.Reason.Contains("덧붙인 뿌리 1"),"rootfast on: the ones not taken in are reported as before, the taken-in one is not: "+rep4);
        Check(s4.Selection.Count==3 && s4.Facts.Exists(f=>f.Contains("(2,1)가 새로 보여 덧붙임")),"rootfast on: the selection object itself is unchanged; the taking-in is a fact");
        // the production runtime's MayJoin: a root in view of the kind, not on the base edge, no user ceiling
        AITileReader.Roots.Clear(); AITileReader.Roots[new int2(7,7)]=3; AITileReader.Roots[new int2(8,7)]=3; AIEdge.Edge.Add(new int2(8,7));
        var rt=new AIGatherRuntime(); var world=new World();
        bool ok7=rt.MayJoin(world,Player,Root(7,7)), edge=rt.MayJoin(world,Player,Root(8,7)), kind=rt.MayJoin(world,Player,Root(7,7,4)), none=rt.MayJoin(world,Player,Root(9,7));
        AIExpedition.Limits=new[]{new ExpeditionLimit{OrderId=3,Item="Wood",Maximum=10,Acquired=1}}; bool capped=rt.MayJoin(world,Player,Root(7,7)); AIExpedition.Limits=null;
        Check(ok7&&!edge&&!kind&&!none&&!capped,"rootfast: AIGatherRuntime.MayJoin takes a root of the kind in view, not one on the base edge, of another kind, gone, or under a user ceiling");
        AIEdge.Edge.Clear(); AITileReader.Roots.Clear();
        // on: at most AppendMax taken in
        var line=new[]{Root(0,0),Root(1,0)};
        var w5=Roots(line); w5.Left=t=>false; var s5=Start(w5,line);
        var o5=new AIObservation(); for(int x=2;x<2+AIRootFast.AppendMax+3;x++){o5.rootTiles.Add((new int2(x,0),3)); w5.Alive.Add("root:"+x+",0");}
        s5.ObserveDiscoveries(o5); s5.ObserveDiscoveries(o5); RunFine(s5,120);
        Check(s5.Status==SkillStatus.Done && s5.CompletedTargets==2+AIRootFast.AppendMax,"rootfast on: at most "+AIRootFast.AppendMax+" roots taken in ("+s5.CompletedTargets+" cut)");
        // on: a taken-in root that fails is passed over; a selected one that fails fails the group as before
        var w6=Roots(line); w6.Left=t=>false; w6.Alive.Add("root:2,0"); w6.Fail="root:2,0"; var s6=Start(w6,line);
        var o6=new AIObservation(); o6.rootTiles.Add((new int2(2,0),3)); s6.ObserveDiscoveries(o6); RunFine(s6);
        Check(s6.Status==SkillStatus.Done && s6.Reason.Contains("사라짐/변경 1") && s6.Facts.Exists(f=>f.Contains("덧붙인 뿌리 채집 실패")),"rootfast on: a taken-in root that cannot be cut is passed over: "+s6.Reason);
        var w7=Roots(line); w7.Left=t=>false; w7.Fail="root:1,0"; var s7=Start(w7,line); RunFine(s7);
        Check(s7.Status==SkillStatus.Failed,"rootfast on: a selected root that fails still fails the group");
        // on: walls and ores as before
        var mines=new[]{Target("ma",0),Target("mb",1)}; var w8=new FakeWorld(); w8.Alive.Add("ma"); w8.Alive.Add("mb"); w8.Left=t=>false;
        var s8=Start(w8,mines); var o8=new AIObservation(); o8.rootTiles.Add((new int2(2,0),3)); s8.ObserveDiscoveries(o8); RunFine(s8);
        Check(Acts(w8)=="act:ma recover:ma act:mb recover:mb"&&s8.Reason.Contains("새 대상은 포함하지 않음"),"rootfast on: a wall group keeps the old ways ("+Acts(w8)+")");
        // the timing line's 'next': one start per target
        RootPull.Nexts.Clear(); RootPull.Sources.Clear(); var w9=Roots(sel); w9.Left=t=>false; var s9=Start(w9,sel); RunFine(s9);
        Check(RootPull.Nexts.Count==3 && RootPull.Nexts[1].what=="묶음 2번째" && string.Join(" ",RootPull.Sources)=="group#1 group#2 group#3","rootfast: the group tells each target's start to the timing records, and names each root cut's source ("+string.Join(" ",RootPull.Sources)+")");
        RootPull.Flying="Wood+2"; Check(s9.Reason.Contains("관측 가방 증가")&&s9.Progress(new World(),Player).Contains("끌려오는 중 [Wood+2]"),"rootfast on: the summary says the wood still flying in apart from the bag's gain");
        RootPull.Flying="";
        RootFastReview();
        AIGoals.Goal=new AIGoal(); AIBody.Bag.Clear();
    }
    // rootfast 검수 (review.md F1 · F2): the group with the production runtime's MayJoin (AIEdge.RootJoinRefusal stands for the
    // base shape's reading, AIBaseGuard.RootJoinRefusal — core-tests RF10 runs that on real shapes) and the drop states
    private static void RootFastReview()
    {
        AIVision.Hidden.Clear(); AITileReader.Roots.Clear(); AIEdge.Edge.Clear(); AIEdge.Refuse.Clear(); RootPull.Sources.Clear();
        var rt=new AIGatherRuntime(); var world=new World();
        // Scene 1: outside and interior roots join; base perimeter root is excluded and reported.
        var diag=new[]{Root(5,5),Root(4,4)};
        foreach(var p in new[]{new int2(5,5),new int2(4,4),new int2(3,3),new int2(2,2),new int2(2,3)}) AITileReader.Roots[p]=3;
        AIEdge.Edge.Add(new int2(2,3));
        var w1=Roots(diag); w1.Left=t=>false; w1.Join=t=>rt.MayJoin(world,Player,t); foreach(var k in new[]{"root:3,3","root:2,2","root:2,3"}) w1.Alive.Add(k);
        var s1=Start(w1,diag); var o1=new AIObservation(); o1.rootTiles.Add((new int2(3,3),3)); o1.rootTiles.Add((new int2(2,2),3)); o1.rootTiles.Add((new int2(2,3),3));
        s1.ObserveDiscoveries(o1); RunFine(s1);
        var rep1=string.Join(" | ",s1.ExecutionObservations);
        Check(s1.Status==SkillStatus.Done && w1.Trace.Contains("act:root:3,3") && w1.Trace.Contains("act:root:2,2") && !w1.Trace.Contains("act:root:2,3") && rep1.Contains("새로 보이는 뿌리 2,3"),
            "root protect: outside (3,3) and interior (2,2) roots join while perimeter root (2,3) is excluded and reported: "+Acts(w1));
        Check(RootPull.Sources.Contains("group#3+join"),"검수 F5: a taken-in root's cut is named group#N+join ("+string.Join(" ",RootPull.Sources)+")");
        // Scene 1b: initial bundle AddCandidates excludes protected perimeter roots while keeping interior roots.
        AITileReader.Roots[new int2(2,1)]=3; AITileReader.Roots[new int2(2,2)]=3; AITileReader.Roots[new int2(2,3)]=3;
        var mixCands=new List<AICandidate>{
            new AICandidate{kind="root",key="root:2,1",tile=new int2(2,1),targetLabel="큰 뿌리"},
            new AICandidate{kind="root",key="root:2,2",tile=new int2(2,2),targetLabel="큰 뿌리"},
            new AICandidate{kind="root",key="root:2,3",tile=new int2(2,3),targetLabel="둘레 큰 뿌리"},
        };
        AIGathering.AddCandidates(world,Player,new AIObservation(),mixCands);
        bool groupHasInterior=mixCands.Exists(c=>c.gather!=null && Array.Exists(c.gather.Targets,g=>g.Tile==new int2(2,2)));
        bool groupExcludesEdge=!mixCands.Exists(c=>c.gather!=null && Array.Exists(c.gather.Targets,g=>g.Tile==new int2(2,3)));
        Check(groupHasInterior && groupExcludesEdge,"root protect: AddCandidates keeps interior roots and excludes protected perimeter root from initial bundle");
        AIEdge.Edge.Clear();
        // F1 scene 2: the root beside a hung door (the candidate's words: '문 옆 큰 뿌리 — 없애면 …') — not taken in
        AIEdge.Refuse.Clear(); AITileReader.Roots.Clear(); foreach(var p in new[]{new int2(0,0),new int2(1,0),new int2(2,0)}) AITileReader.Roots[p]=3;
        AIEdge.Refuse[new int2(2,0)]="매단 문 옆 큰 뿌리 — 없애면 문이 떨어짐";
        var row=new[]{Root(0,0),Root(1,0)};
        var w2=Roots(row); w2.Left=t=>false; w2.Join=t=>rt.MayJoin(world,Player,t); w2.Alive.Add("root:2,0");
        var s2=Start(w2,row); var o2=new AIObservation(); o2.rootTiles.Add((new int2(2,0),3)); s2.ObserveDiscoveries(o2); RunFine(s2);
        Check(s2.Status==SkillStatus.Done && !w2.Trace.Contains("act:root:2,0") && string.Join(" | ",s2.ExecutionObservations).Contains("새로 보이는 뿌리 2,0"),"검수 F1: the root beside a hung door is not taken in ("+Acts(w2)+")");
        AIEdge.Refuse.Clear(); AITileReader.Roots.Clear();
        // F2: the drop states at a target — only IsBeingPickedUp toward me is let fly; ForcePickUp (not checked yet), None (the
        // game dropped the pull) and another's pull are walked to as before; one picked up is not
        var drop=new Entity{Index=700,Version=1}; var me=Player; var other=new Entity{Index=2,Version=1};
        world.EntityManager.Set(drop,new Unity.Transforms.LocalTransform{Position=new float3{x=1,z=0}});
        world.EntityManager.Buffer(drop,new ContainedObjectsBuffer{objectID=ObjectID.Wood,amount=1});
        var at=Root(1,0); var seen=new List<string>();
        foreach(var (st,to,want) in new[]{(PickUpItemState.IsBeingPickedUp,me,false),(PickUpItemState.ForcePickUp,me,true),(PickUpItemState.OnGround,default(Entity),true),(PickUpItemState.IsBeingPickedUp,other,true),(PickUpItemState.HasBeenPickedUp,me,false)})
        { world.EntityManager.Set(drop,new PickUpItemCD{state=st,targetEntity=to}); bool left=rt.DropLeft(world,me,at); seen.Add(st+(to==me?"→me":"")+"="+left); if(left!=want) seen.Add("WRONG"); }
        Check(!seen.Contains("WRONG"),"검수 F2: DropLeft walks to a ForcePickUp / None / another's drop and lets only one flying to me go: "+string.Join(", ",seen));
        // F2 in the group: the cut's drop is still ForcePickUp, then the game drops the pull (None) — the group walks to it
        var w3=Roots(row); w3.Left=t=>rt.DropLeft(world,me,t); world.EntityManager.Set(drop,new PickUpItemCD{state=PickUpItemState.ForcePickUp,targetEntity=me});
        var s3=Start(w3,new[]{Root(1,0)}); RunFine(s3);
        Check(Acts(w3)=="act:root:1,0 recover:root:1,0","검수 F2: a drop still ForcePickUp (or dropped to None) after the cut is walked to, not left lying ("+Acts(w3)+")");
        world.EntityManager.Remove(drop);
        RootFastReview2();
    }
    // rootfast 재검수 (review-2.md N1 · N2)
    private static void RootFastReview2()
    {
        AIVision.Hidden.Clear(); AITileReader.Roots.Clear(); AIEdge.Edge.Clear(); AIEdge.Refuse.Clear(); AIEdge.Shared.Clear(); RootPull.Sources.Clear();
        var rt=new AIGatherRuntime(); var world=new World();
        // Without a perimeter plan, roots inside shared base radius join; a shared perimeter edge root does not.
        AIEdge.PlanActive=false;
        foreach(var p in new[]{new int2(10,0),new int2(11,0),new int2(9,0),new int2(12,0)}) AITileReader.Roots[p]=3;
        AIEdge.Shared.Add(new int2(9,0));
        AIEdge.Edge.Add(new int2(12,0));
        var sel=new[]{Root(10,0),Root(11,0)};
        var w1=Roots(sel); w1.Left=t=>false; w1.Join=t=>rt.MayJoin(world,Player,t); w1.Alive.Add("root:9,0"); w1.Alive.Add("root:12,0");
        var s1=Start(w1,sel); var o1=new AIObservation(); o1.rootTiles.Add((new int2(9,0),3)); o1.rootTiles.Add((new int2(12,0),3)); s1.ObserveDiscoveries(o1); RunFine(s1);
        Check(s1.Status==SkillStatus.Done && w1.Trace.Contains("act:root:9,0") && !w1.Trace.Contains("act:root:12,0") && string.Join(" | ",s1.ExecutionObservations).Contains("새로 보이는 뿌리 12,0"),
            "root protect: no-plan shared interior (9,0) joins while shared perimeter edge (12,0) is excluded: "+Acts(w1));
        AIEdge.PlanActive=true; AIEdge.Shared.Clear(); AIEdge.Edge.Clear(); AITileReader.Roots.Clear();
        // N2: the selection A(0,0) B(4,0) C(2,0) and J(-1,0) taken in at the end. After A the root nearest it is J, so PickNext
        // puts J at place 2 and B at place 4 ([A, J, C, B]). The taken-in mark goes by Key, not by place:
        //  (1) J fails → passed over (the group goes on to C and B); its line is group#2+join
        //  (2) the selected B fails at place 4 → the group fails, as before (not passed over as 'taken in')
        var abc=new[]{Root(0,0),Root(4,0),Root(2,0)};
        var w2=Roots(abc); w2.Left=t=>false; w2.Alive.Add("root:-1,0"); w2.Fail="root:-1,0"; RootPull.Sources.Clear();
        var s2=Start(w2,abc); var o2=new AIObservation(); o2.rootTiles.Add((new int2(-1,0),3)); s2.ObserveDiscoveries(o2); RunFine(s2);
        Check(s2.Status==SkillStatus.Done && Acts(w2)=="act:root:0,0 act:root:-1,0 act:root:2,0 act:root:4,0" && s2.Facts.Exists(f=>f.StartsWith("root:-1,0: 덧붙인 뿌리 채집 실패"))
            && string.Join(" ",RootPull.Sources)=="group#1 group#2+join group#3 group#4",
            "재검수 N2 (1): the taken-in J moved ahead by PickNext fails → passed over, the group cuts C and B; src marks J (+join) and no selected root ("+Acts(w2)+" | "+string.Join(" ",RootPull.Sources)+")");
        var w3=Roots(abc); w3.Left=t=>false; w3.Alive.Add("root:-1,0"); w3.Fail="root:4,0";
        var s3=Start(w3,abc); var o3=new AIObservation(); o3.rootTiles.Add((new int2(-1,0),3)); s3.ObserveDiscoveries(o3); RunFine(s3);
        Check(s3.Status==SkillStatus.Failed && s3.Reason.Contains("선택 묶음 4번째 채집 실패") && Acts(w3)=="act:root:0,0 act:root:-1,0 act:root:2,0 act:root:4,0",
            "재검수 N2 (2): the selected B, moved behind the taken-in J, fails → the group fails as before (not passed over): "+s3.Reason);
        RootFastFix();
        GatherMore();
    }
    // rootfast 고침 (impl-fix.md; live-result.md 3절 목표 넘침, 6절 결함 1). A row of roots, 2 wood a root flying 0.6 s into the
    // bag; a measured wood step of 5. The run stops GoalCheck s after the bag reaches the count (the step's completion by the
    // bag — AIGoals.CheckDone — ends the group); acts = the roots cut by then.
    private const float GoalCheck=0.5f;
    private static (FakeWorld w,AIGatherSkill s,float t) Flying(int roots,long goal,Func<int,bool> lands=null,float until=30f,Func<long> fly=null)
    {
        var row=new List<AIGatherTarget>(); for(int x=0;x<roots;x++) row.Add(Root(x,0));
        var w=Roots(row.ToArray()); w.Left=t=>false; w.GoalCount=goal; w.FlyTime=0.6f; w.Give=2; if(lands!=null)w.Lands=lands; if(fly!=null)w.Fly=fly;
        RootPull.Holds.Clear();
        var s=Start(w,row.ToArray()); float t=0, full=-1f;
        for(;t<until && s.Status==SkillStatus.Running;t+=0.05f)
        {
            w.Land(t);
            w.Bag.TryGetValue(ObjectID.Wood,out int have);
            if(goal>0&&have>=goal){ if(full<0f)full=t; else if(t-full>=GoalCheck){ s.Cleanup(new World()); break; } }
            s.Tick(new World(),Player,t);
        }
        return (w,s,t);
    }
    private static int ActCount(FakeWorld w)=>w.Trace.FindAll(a=>a.StartsWith("act:")).Count;
    private static void RootFastFix()
    {
        AIVision.Hidden.Clear(); AITileReader.Roots.Clear(); AIEdge.Edge.Clear(); AIEdge.Refuse.Clear(); RootPull.Sources.Clear();
        // ① the wood flying in reaches the goal: no new root. 3 roots give the 5 needed (6); without the hold (no step) the group
        // cuts on every 0.1 s while the wood flies
        var (w1,s1,t1)=Flying(10,5); var holds1=new List<string>(RootPull.Holds);
        w1.Bag.TryGetValue(ObjectID.Wood,out int got1);
        var (w0,_,_)=Flying(10,0,until:t1);
        // the hold does not count the flying wood as had: the group is still running (held) until the step's completion by the
        // bag ends it — 0.6 s flight + the goal check after the 3rd cut, not at the hold
        Check(ActCount(w1)==3 && got1==6 && s1.Status==SkillStatus.Running && t1>=0.6f+GoalCheck && holds1.Count==1 && holds1[0]=="SKILL 묶음 채집 HOLD: state=hold item=Wood goal=5 have=0 flying=6"
            && s1.Facts.Exists(f=>f.Contains("다음 뿌리를 시작하지 않고 들어오기를 기다림")) && ActCount(w0)>=6,
            "고침 ① 목표 직전 끌려오는 중: with the bag 0 and 6 wood flying for a step of 5 the group starts no new root (3 cut, "+ActCount(w0)+" without a step), and the step ends by the bag at "+t1.ToString("F2")+" s ("+string.Join(" | ",holds1)+")");
        // ② the wood flying in does not all come in (the 3rd cut's pull is cut): the group cuts again and fills the goal
        var (w2,s2,_)=Flying(10,5,k=>k!=2); var holds2=new List<string>(RootPull.Holds);
        w2.Bag.TryGetValue(ObjectID.Wood,out int got2);
        Check(ActCount(w2)==4 && got2>=5 && holds2.Count==3 && holds2[0].StartsWith("SKILL 묶음 채집 HOLD: state=hold ") && holds2[1].StartsWith("SKILL 묶음 채집 HOLD: state=go item=Wood goal=5 have=4 flying=0 waited=")
            && holds2[2].StartsWith("SKILL 묶음 채집 HOLD: state=hold ") && s2.Facts.Exists(f=>f.Contains("끌려오던 나무가 다 들어오지 않음")),
            "고침 ① 끌려오던 것이 안 들어옴: the held group cuts again once the lost wood leaves the step short ("+ActCount(w2)+" cut, bag "+got2+": "+string.Join(" | ",holds2)+")");
        // never for good: wood that stays 'flying' (never lands, never let go) holds at most HoldMaxSeconds, then the group cuts again
        var (w3,s3,_)=Flying(10,5,fly:()=>6,until:12f); var holds3=new List<string>(RootPull.Holds);
        var go3=holds3.Find(h=>h.Contains("state=go"));
        Check(go3!=null && go3.Contains(" waited=4.0") && ActCount(w3)>=2 && s3.Facts.Exists(f=>f.Contains("초 넘게 기다림")),
            "고침 ① 영원히 기다리지 않음: a hold ends after "+AIRootFast.HoldMaxSeconds+" s and the group cuts again ("+go3+", "+ActCount(w3)+" cut)");
        // ② 결함 1 (the real Core records, AIRootTimes): 2 wood landing with room for 1 — in=1, lost=1, learned 1
        var times=new AIRootTimes(); var r=times.Begin(0,0,10f,1f,0,"group#1");
        times.Claim(r,new List<AIRootTimes.Drop>{new AIRootTimes.Drop{Id=1,Item=(int)ObjectID.Wood,Name="Wood",Amount=2,Room=1}});
        AIRootTimes.Ended(r,10.4f,"pulled",-1f,"Wood+2");
        bool last=AIRootTimes.Landed(r,0,true,11f,r.Flying[0].Room,out int gotIn); times.NextStart(10.4f,"뿌리 캐기");
        var due=times.Close(11.1f); string line=due.Count==1?AIRootTimes.Line(due[0]):"";
        var learned=AIRootTimes.ArrivedCounts(r);
        Check(last && gotIn==1 && line.EndsWith(" got=Wood+2 in=1 lost=1 end=pulled") && learned[(int)ObjectID.Wood]==1,
            "고침 ② 가방 1칸에 드롭 2개: in=1 lost(바닥)=1, the late note learns 1: "+line);
        RootPull.Holds.Clear();
    }
    // 채집 이어 캐기 (2026-11-15, work/2026-11/2026-11-15-채집이어캐기/impl.md; Core/AIGatherMore.cs). A row of roots, 2 wood a root flying
    // 0.6 s into the bag, a measured wood step of 5. The goal check (AIGoals.CheckDone) is played here: with a count ceiling the step ends GoalCheck s after the bag reaches the count, as RootFastFix; armed, RootPull.Goal gives no count
    // (its production line: 'if (AIBrain.GatherMoreArmed) return false;', core-tests RF12) and
    // the step goes on until the real AIGatherMore.StopWhy says stop — here the bag: emptyAtStart slots, the first wood takes one.
    private static (FakeWorld w,AIGatherSkill s,string stop,long have,float t) More(int roots,long goal,int maxCount,int emptyAtStart)
    {
        var row=new List<AIGatherTarget>(); for(int x=0;x<roots;x++) row.Add(Root(x,0));
        var w=Roots(row.ToArray()); w.Left=t=>false; w.GoalCount=goal; w.FlyTime=0.6f; w.Give=2;
        w.Armed=AIGatherMore.OffWhy(true,true,maxCount,0,"")==null;
        RootPull.Holds.Clear();
        var s=Start(w,row.ToArray()); float t=0, full=-1f; string stop=null; var run=new GatherMoreRun(); int have=0;
        for(;t<60f && s.Status==SkillStatus.Running;t+=0.05f)
        {
            w.Land(t);
            w.Bag.TryGetValue(ObjectID.Wood,out have);
            if(goal>0&&have>=goal)
            {
                if(!w.Armed){ if(full<0f)full=t; else if(t-full>=GoalCheck){ s.Cleanup(new World()); break; } }
                else
                {
                    run.Tick(have,t);
                    var f=new AIGatherMore.Facts{BagEmpty=emptyAtStart-(have>0?1:0),HealFood=1,Hp=100,MaxHp=100,Hunger=80,HungerFood=1,SinceGain=t-run.LastGainAt};
                    stop=AIGatherMore.StopWhy(f); if(stop!=null){ s.Cleanup(new World()); break; }
                }
            }
            s.Tick(new World(),Player,t);
        }
        if(s.Status==SkillStatus.Done) w.Land(t+5f);   // the group ends at its last cut; its wood lands after
        w.Bag.TryGetValue(ObjectID.Wood,out have);
        return (w,s,stop,have,t);
    }
    private static void GatherMore()
    {
        AIVision.Hidden.Clear(); AITileReader.Roots.Clear(); AIEdge.Edge.Clear(); AIEdge.Refuse.Clear(); RootPull.Sources.Clear();
        // on: 20 roots for a step of 5 — no hold line, every root cut (the step's own end is the next look's 'none')
        var (w1,s1,stop1,have1,_)=More(20,5,-1,3);
        Check(w1.Armed && RootPull.Holds.Count==0 && ActCount(w1)==20 && s1.Status==SkillStatus.Done && stop1==null && have1==40,
            "이어 캐기 켬: a root group past its count holds no root (HOLD lines "+RootPull.Holds.Count+") and cuts all 20 ("+ActCount(w1)+" cut, bag "+have1+", group "+s1.Status+")");
        // on with 2 empty slots: the first wood takes one (1 left = BagKeep) — the step stops at the count (stop=bag)
        var (w2,_,stop2,have2,_)=More(20,5,-1,2);
        Check(stop2=="bag" && RootPull.Holds.Count==0 && have2>=5 && ActCount(w2)<20,
            "이어 캐기 켬, 가방 빈 칸 2: the wood's slot leaves 1 — stop=bag at the count (bag "+have2+", "+ActCount(w2)+" cut)");
        // A max_count keeps the group hold active for this step.
        var (w4,_,_,have4,_)=More(20,5,8,3);
        Check(!w4.Armed && ActCount(w4)==3 && have4==6 && RootPull.Holds.Count==1,
            "이어 캐기 켬 + max_count: not armed (OffWhy max_count) — the old hold, 3 cut, bag "+have4);
        RootPull.Holds.Clear();
    }
    private sealed class FakeWorld : IAIGatherRuntime
    {
        public readonly HashSet<string> Alive=new HashSet<string>(); public readonly List<string> Trace=new List<string>();
        public readonly Dictionary<ObjectID,int> Bag=new Dictionary<ObjectID,int>();
        public string Fail; public int Give=2,Cleanups; public bool LeavePickup;
        public string Check(World w,Entity p,AIGatherTarget t)=>Alive.Contains(t.Key)?null:"gone";
        public AISkill Begin(AIGatherTarget t)=>new Child(this,t,false);
        public AISkill Recovery(World w,Entity p,AIGatherTarget t)=>t.Kind=="pickup"?null:new Child(this,t,true);
        public Dictionary<ObjectID,int> Counts(World w,Entity p)=>new Dictionary<ObjectID,int>(Bag);
        public float3 Position(World w,Entity p)=>Me;
        // rootfast: the body, whether a drop is left at a target (default: always, as Recovery here always walks), MayJoin
        public float3 Me; public Func<AIGatherTarget,bool> Left=t=>true; public Func<AIGatherTarget,bool> Join=t=>true;
        public bool DropLeft(World w,Entity p,AIGatherTarget t)=>Left(t);
        public bool MayJoin(World w,Entity p,AIGatherTarget t)=>Join(t)&&t.Kind=="root"&&Alive.Contains(t.Key);
        // 목표 넘침: a measured wood step of GoalCount (0: none); progress = the bag's Wood; the wood flying in (Fly)
        public long GoalCount; public Func<long> Fly;
        // a cut's wood flies FlyTime s before it lands in the bag (FlyTime < 0: straight into the bag, as before); Lands(k): the
        // k-th cut's wood comes in (false: the pull is cut — a full bag, another one took it, it went)
        public float FlyTime=-1f; public Func<int,bool> Lands=k=>true; public readonly List<(float at,int n,bool lands)> Air=new List<(float,int,bool)>(); public int Cuts;
        public FakeWorld(){ Fly=()=>{long n=0;foreach(var a in Air)n+=a.n;return n;}; }
        public void Land(float now)
        {
            for(int i=Air.Count-1;i>=0;i--) if(Air[i].at<=now){ if(Air[i].lands){Bag.TryGetValue(ObjectID.Wood,out int h);Bag[ObjectID.Wood]=h+Air[i].n;} Air.RemoveAt(i); }
        }
        public bool RootGoal(World w,Entity p,out long count,out long progress,out long flying)
        { count=GoalCount; Bag.TryGetValue(ObjectID.Wood,out int have); progress=have; flying=Fly(); return GoalCount>0 && !Armed; }
        public bool Armed;   // 채집 이어 캐기: an armed step — RootPull.Goal gives no count then
        private sealed class Child : AISkill
        {
            private readonly FakeWorld w;private readonly AIGatherTarget t;private readonly bool recovery;private int ticks;
            public Child(FakeWorld world,AIGatherTarget target,bool recover){w=world;t=target;recovery=recover;Name="fake physics";}
            public override bool Start(World world,Entity p,float now){w.Trace.Add((recovery?"recover:":"act:")+t.Key);return true;}
            public override BodyInput Tick(World world,Entity p,float now)
            {
                if(++ticks<2)return BodyInput.Idle;
                if(w.Fail==t.Key)return Finish(SkillStatus.Failed,"blocked");
                if(!recovery&&w.FlyTime>=0f){w.Alive.Remove(t.Key);w.Air.Add((now+w.FlyTime,w.Give,w.Lands(w.Cuts++)));return Finish(SkillStatus.Done,"observed");}
                if(!recovery){if(!w.LeavePickup)w.Alive.Remove(t.Key);w.Bag.TryGetValue(t.Item,out int have);w.Bag[t.Item]=have+w.Give;}
                return Finish(SkillStatus.Done,"observed");
            }
            public override void Cleanup(World world){w.Cleanups++;}
        }
    }
}
