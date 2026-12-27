using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
class Program
{
    static World world=new World(); static Entity player=default;static int failures,checks;
    static void Check(bool ok,string name){checks++;Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failures++;}
    static int2 T(int x,int y)=>new int2(x,y);
    static AITravelRules.Cell C(int x,int y)=>new AITravelRules.Cell(x,y);
    static void Reset(string name,float half=1,float halfY=-1)
    {
        AIAgent.Cur=new AIAgent(name);AIPlayerSpikeMod.WorldId="world";AIBody.Position=new float3();AIBody.Current=null;
        AITileReader.Open.Clear();AITileReader.WallTilesets.Clear();AITileReader.RootTilesets.Clear();AITileReader.OverGroundTiles.Clear();AITileReader.ImmuneTiles.Clear();AITileReader.OnRead=null;AIObjects.Blocked.Clear();AIObjects.Critters.Clear();AIBrain.Observations.Clear();Time.realtimeSinceStartup=100;AIVision.Half=half;AIVision.HalfY=halfY;
        AIBrain.Goal=new AIGoal { kind=GoalKind.Explore };AIBrain.AreaQuestions=0;
    }
    static List<AICandidate> Choices()
    {
        return AITravel.Compose(world,player,new AIObservation{pos=AIBody.Position},new List<AICandidate>());
    }
    // 탐험 지도 판정 2026-11-11: under an exploration goal the exit text carries the map verdict in place of the exit
    // record; the record ("N번 감, 마지막: …", "미확인", "이 공간으로 돌아오는 통로") is what every other goal still reads
    static List<AICandidate> RecordChoices()
    {var k=AIBrain.Goal.kind;AIBrain.Goal.kind=GoalKind.Gather;try{return Choices();}finally{AIBrain.Goal.kind=k;}}
    static BodyInput Tick(TravelSkill skill)
    {
        skill.BeginObservationTick();
        return skill.Tick(world,player,Time.realtimeSinceStartup);
    }
    static void Move(TravelSkill s,int x,int y)
    { AIBody.Position=new float3(x,0,y);Time.realtimeSinceStartup+=1;Tick(s); }
    static TravelSkill Start(int x,int y)
    {var s=new TravelSkill(T(x,y)){Run=1};AIBody.Current=s;s.BindObservationGoal();Check(s.Start(world,player,Time.realtimeSinceStartup),"production corridor starts on selected visible tile");return s;}
    // rows: top row is the largest y; S is placed at (sx,sy); '.' and 'S' are open, everything else is wall when seen
    static void Open(int x,int y)=>AITileReader.Open.Add(T(x,y));
    static TravelSkill StartOn(int2 tile,string key=null)
    {var s=new TravelSkill(tile){Run=1};if(key!=null)s.Key=key;AIBody.Current=s;s.BindObservationGoal();Check(s.Start(world,player,Time.realtimeSinceStartup),"production travel starts on the chosen exit or way");return s;}
    // physical walking: each 0.1 s tick moves the body by the navigator's input (fixture navigator, at most 0.5 tile per axis)
    static void Walk(TravelSkill s,int ticks,Func<bool> until=null)
    {
        for(int i=0;i<ticks;i++)
        {
            Time.realtimeSinceStartup+=0.1f;var st=Tick(s);
            AIBody.Position=new float3(AIBody.Position.x+st.move.x,0,AIBody.Position.z+st.move.y);
            if(until!=null&&until())return;
        }
    }
    static bool Answer(Func<AICandidate,bool> pick)
    {var c=Choices().Find(x=>x.kind=="travel_turn"&&pick(x));return c!=null&&AITravel.TryApplyTurn(world,player,c,out _);}
    static bool Halted(TravelSkill s)=>s.Progress(world,player).StartsWith("멈춰서");
    static void Grid(string[] rows,int sx,int sy)
    {
        int rs=-1,cs=-1;for(int r=0;r<rows.Length;r++){int i=rows[r].IndexOf('S');if(i>=0){rs=r;cs=i;}}
        for(int r=0;r<rows.Length;r++)for(int c=0;c<rows[r].Length;c++)if(rows[r][c]=='.'||rows[r][c]=='S')AITileReader.Open.Add(T(c-cs+sx,(rs-r)+sy));
    }
    static void Main(string[] args)
    {
        if (args != null && args.Length > 0 && args[0] == "--skill-carry")
        {
            SkillCarryTests.Run(Check);
            Console.WriteLine($"Travel skill-carry checks: {checks-failures}/{checks}");
            Environment.ExitCode = failures;
            return;
        }
        Reset("memory",1);
        for(int x=0;x<=5;x++)AITileReader.Open.Add(T(x,0));
        Choices();
        Check(AITravel.KnownWalkable(T(1,0))&&!AITravel.Known(T(2,0)),"only exact visible cells enter geometry memory");
        var seenWay=AITravel.KnownConnected(T(0,0),T(5,0),null);seenWay.Step(int.MaxValue);Check(!seenWay.Joined,"unseen shortcut is not a known destination path");
        AIBody.Position=new float3(4,0,0);Time.realtimeSinceStartup+=1;Choices();
        AITileReader.Open.Remove(T(1,0));
        Check(AITravel.KnownWalkable(T(1,0)),"out-of-view change remains last observation, not omniscient update");
        AIBody.Position=new float3(0,0,0);Time.realtimeSinceStartup+=1;Choices();
        Check(!AITravel.KnownWalkable(T(1,0)),"visible closure replaces remembered open geometry");
        AITileReader.Open.Add(T(1,0));Time.realtimeSinceStartup+=1;AITravel.ObserveView(world,player,true);Choices();
        Check(AITravel.KnownWalkable(T(1,0)),"visible mining/reopening updates blocked memory");
        var original=AIAgent.Cur; AIAgent.Cur=new AIAgent("other");Check(!AITravel.Known(T(1,0)),"character memory isolated");
        AIAgent.Cur=original;AIPlayerSpikeMod.WorldId="other-world";Check(!AITravel.Known(T(1,0)),"world memory isolated");
        AIPlayerSpikeMod.WorldId="world";Check(AITravel.KnownWalkable(T(1,0)),"persisted exact observation reloads for original world");
        AITileReader.Open.Remove(T(1,0));Time.realtimeSinceStartup+=1;Choices();
        AIPlayerSpikeMod.WorldId="another";AITravel.Known(T(1,0));AIPlayerSpikeMod.WorldId="world";
        Check(!AITravel.KnownWalkable(T(1,0)),"world switch flushes recent closure before periodic save");
        var unknownRunner=new AIFastWalkRunner();
        Check(!unknownRunner.Start(world,player,T(99,99),"known name without route",AIFarDest.OldTolerance,allowBlockedTarget:false,Time.realtimeSinceStartup,out _,out _),"destination name alone does not authorize unseen geometry");
        var allowBlockedRunner=new AIFastWalkRunner();
        Check(allowBlockedRunner.Start(world,player,T(99,99),"blocked target allowed",AIFarDest.OldTolerance,allowBlockedTarget:true,Time.realtimeSinceStartup,out _,out _),"allowBlockedTarget=true starts walk on same blocked tile");
        allowBlockedRunner.Stop();
        AITileReader.Open.Add(T(1,0));Time.realtimeSinceStartup+=1;AITravel.ObserveView(world,player,true);Choices();
        AIBody.Position=new float3(4,0,0);Time.realtimeSinceStartup+=1;
        var rememberedRunner=new AIFastWalkRunner();
        Check(rememberedRunner.Start(world,player,T(1,0),"return",AIFarDest.OldTolerance,allowBlockedTarget:false,Time.realtimeSinceStartup,out string remFact,out _)&&remFact.Contains("현재 상태 미확인"),"known destination uses last observation and labels current state unknown");
        // 실기 D4: the dig planner takes an out-of-view open tile only when AITravel.MapState is MapWalk; the actual walk
        // runner accepts exactly those (never observed and observed-blocked-then-reopened-out-of-view are both refused)
        Check(AITravel.MapState(T(1,0))==AITravel.MapWalk&&AITravel.MapState(T(99,99))==AITravel.MapUnknown,"D4: map state of an observed-open and a never-observed tile");
        AIBody.Position=new float3(0,0,0);AITileReader.Open.Remove(T(1,0));Time.realtimeSinceStartup+=1;Choices();
        AIBody.Position=new float3(4,0,0);AITileReader.Open.Add(T(1,0));Time.realtimeSinceStartup+=1;
        var reopenedRunner=new AIFastWalkRunner();
        Check(AITravel.MapState(T(1,0))==AITravel.MapBlocked&&!reopenedRunner.Start(world,player,T(1,0),"reopened out of view",AIFarDest.OldTolerance,allowBlockedTarget:false,Time.realtimeSinceStartup,out _,out string reopenedReason)&&reopenedReason.Contains("직접 관측한"),"D4: a tile seen blocked and reopened out of view is not MapWalk for the planner and the walk refuses it too");
        AIBody.Position=new float3(0,0,0);Time.realtimeSinceStartup+=1;Choices();AIBody.Position=new float3(4,0,0);Time.realtimeSinceStartup+=1;
        var seenAgainRunner=new AIFastWalkRunner();
        Check(AITravel.MapState(T(1,0))==AITravel.MapWalk&&seenAgainRunner.Start(world,player,T(1,0),"seen open again",AIFarDest.OldTolerance,allowBlockedTarget:false,Time.realtimeSinceStartup,out _,out _),"D4: once seen open again it is MapWalk for both");

        TravelSkill skill;BodyInput step;
        Reset("deadend");AITileReader.Open.UnionWith(new[]{T(0,0),T(1,0)});skill=Start(1,0);Move(skill,1,0);
        Check(Choices().Exists(c=>c.kind=="explore"&&c.tile.Equals(T(0,0))),"dead end exposes explicit return choice");
        Check(skill.Status==SkillStatus.Running,"dead end observation does not complete user's goal");
        Check(!skill.Moving,"a run halted at a dead end is not moving (resource pacing and choice filtering stop)");
        // 2026-11-08 이동·전달 개선 2/4: the exit result survives a new run and a reload, and stays a choice.
        skill.Cleanup(world);AIBody.Current=null;AIBody.Position=new float3(0,0,0);Time.realtimeSinceStartup+=1;
        var again=RecordChoices().Find(c=>c.kind=="explore"&&c.tile.Equals(T(1,0)));
        string Facts(int2 tile){var at=AITravel.Cell(AIBody.TileOf(AIBody.Position));var g=AITravel.Cell(tile);var area=AITravel.Areas(at,true).AreaAt(at);var ex=area?.Exits.Find(e=>e.Gate.Equals(g));return ex!=null?AITravel.ExitFacts(ex.Gate,ex.GateOut,ex):AITravel.ExitFacts(g,AITravelRules.DirIndex(at,g));}
        Check(again!=null&&again.exploreVisits==1&&Facts(again.tile).Contains("1번 감")&&Facts(again.tile).Contains("막다른 길"),
            "a new run's choice of an already visited dead-end exit states its visit count and dead end");
        skill=Start(1,0);Move(skill,1,0);skill.Cleanup(world);AIBody.Current=null;AIBody.Position=new float3(0,0,0);
        AIPlayerSpikeMod.WorldId="flush";AITravel.Known(T(0,0));AIPlayerSpikeMod.WorldId="world";
        again=RecordChoices().Find(c=>c.kind=="explore"&&c.tile.Equals(T(1,0)));
        Check(again!=null&&again.exploreVisits==2&&Facts(again.tile).Contains("2번 감")&&Facts(again.tile).Contains("막다른 길"),"exit experience persists across a reload and counts each visit");
        Check(Choices().FindAll(c=>c.kind=="explore").Count==1,"visited exits are described, never removed");
        skill=Start(1,0);skill.Cleanup(world);AIBody.Current=null;AIBody.Position=new float3(0,0,0);
        again=RecordChoices().Find(c=>c.kind=="explore"&&c.tile.Equals(T(1,0)));
        Check(again!=null&&again.exploreVisits==3&&Facts(again.tile).Contains("3번 감")&&Facts(again.tile).Contains("막다른 길"),"검수 S5: leaving a just-taken exit before a step keeps its earlier dead-end result");
        Reset("v1-file");
        var v1=System.IO.Path.Combine(AIMemory.CharDir("v1world"),"travel-memory.json");
        System.IO.File.WriteAllText(v1,"{\"version\":1,\"xy\":[0,0,1,0],\"walk\":[true,true]}");
        AIPlayerSpikeMod.WorldId="v1world";AITileReader.Open.UnionWith(new[]{T(0,0),T(1,0)});
        Check(AITravel.KnownWalkable(T(1,0))&&RecordChoices().Exists(c=>c.kind=="explore"&&c.exploreVisits==0&&Facts(c.tile).Contains("미확인")&&!Facts(c.tile).Contains("번 감")),"version 1 travel memory still loads, with no exit experience");

        Reset("loop",8);
        AITileReader.Open.UnionWith(new[]{T(0,0),T(1,0),T(2,0),T(2,1),T(2,2),T(1,2),T(0,2),T(0,1)});
        skill=Start(1,0);Move(skill,1,0);Move(skill,2,0);Move(skill,2,1);Move(skill,2,2);Move(skill,1,2);Move(skill,0,2);Move(skill,0,1);
        AIBody.Position=new float3(0,0,0);Time.realtimeSinceStartup+=1;step=Tick(skill);
        Check(step.move.x==0&&step.move.y==0&&AIBrain.Observations.Exists(s=>s.Contains("순환")),"one-cell loop reports repeated directed edge instead of endless autonomous cycling");
        Check(skill.Status==SkillStatus.Running&&Choices().Exists(c=>c.kind=="explore"),"loop preserves original intent and gives model a fresh explicit direction choice");
        AIBrain.Goal.kind=GoalKind.Gather;
        Check(!Choices().Exists(c=>c.kind=="explore"&&c.progress),"new exploration is not reported as a known gather-work alternative");


        // ---- 공간·출구 단위 이동 (2026-11-08 area-exit-design.md): the seven design cases and their question counts.
        // Asks = area questions (AIBrain.MarkAreaQuestion, sent without the peaceful floor); Calls = every execution
        // observation of the run (each one is a reason to call the action model).
        int Asks()=>AIBrain.AreaQuestions;
        int Calls()=>AIBrain.Observations.Count;
        void Report(string name,int asks,int calls){Console.WriteLine($"AREA CASE {name}: area questions {asks}, execution observations {calls}");foreach(var o in AIBrain.Observations)Console.WriteLine("   obs: "+o);}

        // (1) a plain 13x9 room with three doorways, entered from the south corridor: one question, none while crossing
        Reset("area-room",12);
        for(int x=-6;x<=6;x++)for(int y=1;y<=9;y++)Open(x,y);
        Open(0,0);Open(2,10);Open(7,5);for(int y=-40;y<=-1;y++)Open(0,y);for(int y=11;y<=40;y++)Open(2,y);for(int x=8;x<=40;x++)Open(x,5);
        AIBody.Position=new float3(0,0,-6);
        var cStart=Choices().FindAll(c=>c.kind=="explore");
        Check(cStart.Exists(c=>c.tile.Equals(T(0,-5))),"corridor start: the visible ways on along the corridor");
        skill=StartOn(T(0,-5));
        Walk(skill,6);
        Check(Asks()==1&&AIBrain.Observations.Exists(s=>s.Contains("다음 공간 출구 선택 필요")),"plain room: asked once as soon as the room is in the observed map, before the entrance");
        Walk(skill,6);
        var roomExits=Choices().FindAll(c=>c.kind=="travel_turn");
        Check(roomExits.Count==3&&roomExits.Exists(c=>c.exploreEntrance),"plain room: 3 exits (2 doorways + the way in), not one per tile ("+roomExits.Count+")");
        var roomAt=AITravel.Cell(AIBody.TileOf(AIBody.Position));var roomArea=AITravel.Areas(roomAt,true).AreaAt(roomAt);
        Check(roomArea!=null&&roomExits.FindAll(c=>c.exploreEntrance).TrueForAll(c=>{var e=roomArea.Exits.Find(x=>AITravel.Tile(x.Gate).Equals(c.tile));return e!=null&&!AITravel.ExitText(roomAt,e,entrance:true,area:roomArea).Contains("미탐색");}),"선택지 사실 결함 6: the way in never says 미탐색");
        Check(Answer(c=>c.tile.x>=7),"the model's exit answer is reserved while the corridor is walked");
        int asksBefore=Asks(),callsBefore=Calls();
        Walk(skill,200,()=>AIBody.Position.x>=12);
        Check(AIBody.Position.x>=12&&!Halted(skill),"the room is crossed to the chosen exit and its corridor followed");
        Check(Asks()==asksBefore&&Calls()==callsBefore,"crossing the room and following the next corridor asks nothing (expected 0)");
        Report("plain room",Asks(),Calls());

        // (2) a jagged cave behind a width-2 neck: one question for the cave; its bumps are not exits; while the answer is
        // on the way the body walks into the cave (never into an unchosen exit), then crosses when the answer comes
        Reset("area-cave",30);
        Grid(new[]{
            "###########.############",
            "###########.############",
            "#######.###.###..#######",
            "#####..............#####",
            "####.................###",
            "###...................##",
            "##.....................#",
            "#......................#",
            ".......................#",
            "##.....................#",
            "###...................##",
            "####.................###",
            "#####..##.......##..####",
            "#########..##.##########",
            "##########..############",
            "##########..############",
            "##########S.############"},0,0);
        for(int x=-90;x<=-11;x++)Open(x,8);for(int y=17;y<=90;y++)Open(1,y);for(int y=-40;y<0;y++){Open(0,y);Open(1,y);}
        AIBody.Position=new float3(0,0,0);
        skill=StartOn(T(0,1));
        Walk(skill,4);
        Check(Asks()==1,"jagged cave: one question for the cave (expected 1), asked from the neck");
        var caveExits=Choices().FindAll(c=>c.kind=="travel_turn");
        Check(caveExits.Count==3,"jagged cave: 3 exits (neck, west corridor, north corridor), not its wall bumps ("+caveExits.Count+": "+string.Join(" | ",caveExits.ConvertAll(c=>c.key))+")");
        bool walkedIn=false,intoExit=false;var caveMap=AITravel.Areas(C(0,0),true);
        for(int i=0;i<150;i++)
        {
            Walk(skill,1);var here=AITravel.Cell(AIBody.TileOf(AIBody.Position));
            if(skill.Progress(world,player).Contains("안쪽으로")&&skill.Moving)walkedIn=true;
            if(walkedIn&&caveMap.AreaAt(here)==null)intoExit=true;
        }
        Check(walkedIn&&!intoExit,"waiting for the cave's answer the body walks into the cave, not into an unchosen exit");
        Check(Asks()==1,"walking in while waiting asks nothing more");
        Check(Answer(c=>c.exploreDirection=="서"),"the west exit is chosen while waiting");
        Walk(skill,300,()=>AIBody.Position.x<=-20);
        Check(AIBody.Position.x<=-20&&Asks()==1,"the cave is crossed to the west corridor without another question");
        Report("jagged cave",Asks(),Calls());

        // (3) a width-1 T junction: a small area with three exits, asked once
        Reset("area-t",4);
        Grid(new[]{
            ".........",
            "####.####",
            "####.####",
            "####.####",
            "####.####",
            "####S####"},0,-6);
        AIBody.Position=new float3(0,0,-6);
        skill=StartOn(T(0,-5));
        Walk(skill,60);
        var tExits=Choices().FindAll(c=>c.kind=="travel_turn");
        Check(Asks()==1&&tExits.Count==3,"narrow T junction: asked once as a small area with 3 exits ("+Asks()+" questions, "+tExits.Count+" exits)");
        Check(!skill.Moving&&AITravel.Cell(AIBody.TileOf(AIBody.Position)).Equals(C(0,-1)),"a junction has no inside to walk into: the body waits on it, not in an arm");
        Report("narrow T",Asks(),Calls());

        // (4) new exits come into view while crossing: listed, no extra question, same area id
        Reset("area-new-exit",6);
        Grid(new[]{
            "####################",
            "#..................#",
            "#..................#",
            "#S.................#",
            "#..................#",
            "#..................#",
            "##########.#########"},1,-3);
        for(int y=-12;y<=-7;y++)Open(10,y);
        AIBody.Position=new float3(1,0,-3);
        var startChoices=Choices().FindAll(c=>c.kind=="explore");
        var startArea=AITravel.Areas(C(1,-3),true).AreaAt(C(1,-3));
        var eastSide=startChoices.Find(c=>c.exploreDirection=="동"&&startArea!=null&&startArea.Exits.Exists(e=>AITravel.Tile(e.Gate).Equals(c.tile)&&e.Kind==AIAreaRules.ExitKind.Frontier));
        Check(eastSide!=null&&!startChoices.Exists(c=>c.tile.x==10&&c.tile.y<=-6),"the unseen east side is a start choice; the south doorway is not seen yet");
        skill=StartOn(eastSide.tile,eastSide.key);
        int firstArea=skill.VisitArea,startExits=Choices().FindAll(c=>c.kind=="travel_turn").Count;
        Walk(skill,400,()=>AIBody.Position.x>=9);
        var laterExits=Choices().FindAll(c=>c.kind=="travel_turn");
        var laterArea=AITravel.Areas(AITravel.Cell(AIBody.TileOf(AIBody.Position)),true).AreaAt(AITravel.Cell(AIBody.TileOf(AIBody.Position)));
        Check(Asks()==0&&laterExits.Exists(c=>c.tile.x==10&&c.tile.y<=-6&&laterArea!=null&&laterArea.Exits.Exists(e=>AITravel.Tile(e.Gate).Equals(c.tile)&&e.Kind==AIAreaRules.ExitKind.Connector)),"crossing while more of the room comes into view adds the doorway without a question (expected 0)");
        Check(skill.VisitArea==firstArea&&laterExits.Exists(c=>c.tile.x==10&&c.tile.y<=-6),"the area keeps its id as it grows, with the newly visible doorway ("+startExits+" -> "+laterExits.Count+" exits)");
        Report("new exits while crossing",Asks(),Calls());

        // (5) a dead-end room: one question listing its single exit (the way in)
        Reset("area-dead",12);
        for(int x=-3;x<=3;x++)for(int y=1;y<=5;y++)Open(x,y);
        for(int y=-40;y<=0;y++)Open(0,y);
        AIBody.Position=new float3(0,0,-4);
        skill=StartOn(T(0,-3));
        Walk(skill,60);
        var deadExits=Choices().FindAll(c=>c.kind=="travel_turn");
        Check(Asks()==1&&deadExits.Count==1&&deadExits[0].exploreEntrance,"dead-end room: one question with its single exit, the way in (expected 1 question, 1 exit)");
        bool stayedIn=true;for(int i=0;i<60;i++){Walk(skill,1);if(AIBody.Position.z<0.6f)stayedIn=false;}
        Check(stayedIn,"waiting in a dead-end room never walks back into its only exit unasked");
        Report("dead-end room",Asks(),Calls());

        // (6) the same area again: room -> corridor -> the same room; same id, visit 2, one question on re-entry with the
        // earlier exit's result
        Reset("area-again",12);
        for(int x=-3;x<=3;x++)for(int y=1;y<=5;y++)Open(x,y);
        Open(4,3);for(int x=5;x<=8;x++)Open(x,3);for(int y=-3;y<=2;y++)Open(8,y);for(int x=0;x<=7;x++)Open(x,-3);Open(0,-2);Open(0,-1);Open(0,0);
        AIBody.Position=new float3(0,0,3);
        var again2=Choices().FindAll(c=>c.kind=="explore");
        var eastDoor=again2.Find(c=>c.tile.x>=4);
        Check(again2.Count==2&&eastDoor!=null&&AITravel.Areas(C(0,3),true).AreaAt(C(0,3)).Exits.Exists(e=>e.Loop),"a corridor looping back is two exits of the room, marked as looping back ("+again2.Count+")");
        skill=StartOn(eastDoor.tile,eastDoor.key);int roomId=skill.VisitArea;
        Check(Asks()==0,"a start choice is itself the exit answer: no question while crossing");
        Walk(skill,300,()=>AIBody.Position.x>=6);Walk(skill,400,()=>AIBody.Position.z>=1.5f&&AIBody.Position.x<1);
        var reExits=Choices().FindAll(c=>c.kind=="travel_turn");
        Check(Asks()==1&&skill.VisitArea==roomId&&AITravel.AreaVisits(roomId)==2,"re-entering the room: the same id, its second visit, one question");
        Check(reExits.Count>0&&reExits.TrueForAll(c=>c.exploreArea==roomId)
            &&reExits.Exists(c=>c.tile.Equals(eastDoor.tile)&&c.exploreVisits==1),
            "on re-entry each turn belongs to the same room and the earlier exit has one visit");
        Check(RecordChoices().Exists(c=>c.kind=="travel_turn"&&c.tile.Equals(eastDoor.tile)&&c.exploreVisits==1&&Facts(c.tile).Contains("1번 감")&&Facts(c.tile).Contains("공간 "+roomId+"로 이어짐")),"the earlier exit's result is shown on re-entry");
        Check(reExits.Exists(c=>c.exploreEntrance&&c.tile.y<=0),"the way in is marked");
        Report("re-entry",Asks(),Calls());
        // travel-memory keeps the known areas, their visits and the exit records (gate + direction) across a reload
        AIPlayerSpikeMod.WorldId="area-again-flush";AITravel.Known(T(0,0));AIPlayerSpikeMod.WorldId="world";
        AIAgent.Cur=new AIAgent("area-again");
        Check(AITravel.AreaVisits(roomId)==2,"travel-memory keeps the known areas and their visits across a reload");
        var saved=System.IO.File.ReadAllText(System.IO.Path.Combine(AIMemory.CharDir("world"),"travel-memory.json"));
        Check(saved.Contains("\"version\":6")&&saved.Contains("\"mat\":\"")&&saved.Contains("g:"+eastDoor.tile.x+","+eastDoor.tile.y+":E"),"travel-memory is written as version 6 with mat and exit records keyed by gate cell and outward direction");

        // TEST ONLY /ai hold (merged ae09acf): a held run neither walks in, crosses, follows nor asks. In play the hold also ends
        // the run (AIBody.Stop hard + HeldTick) and the brain decides afresh after the release; this harness clears only the
        // flag on a live run, to check that the gate itself holds nothing back once cleared.
        Reset("area-hold",12);
        for(int x=-3;x<=3;x++)for(int y=1;y<=5;y++)Open(x,y);
        for(int y=-40;y<=0;y++)Open(0,y);
        AIBody.Position=new float3(0,0,-6);
        skill=StartOn(T(0,-5));
        AITestControl.Held=true;Walk(skill,40);
        Check(Math.Abs(AIBody.Position.z+6)<0.01f&&Asks()==0&&Calls()==0,"while held the travel run stands and asks nothing");
        AITestControl.Held=false;Walk(skill,40);
        Check(Asks()==1&&AIBody.Position.z>-6,"with only the hold flag cleared (no hard stop in this harness) the same run walks on and asks the room once");

        // dead-end corridor and loop in the area analysis (lane-robust following)
        Reset("area-wide-lane",6);
        for(int x=0;x<=30;x++){Open(x,0);Open(x,1);}
        AIBody.Position=new float3(0,0,0);
        skill=StartOn(T(1,0));
        Walk(skill,200,()=>AIBody.Position.x>=20);
        Check(AIBody.Position.x>=20&&!Halted(skill),"a width-2 corridor is followed as one way (its parallel lane is not a fork)");
        Walk(skill,200);
        Check(Halted(skill)&&AIBrain.Observations.Exists(s=>s.Contains("통로 끝")),"its seen end stops the run as a dead end");


        // ---- 최종 검수 G1: the area under the character is relabelled with nothing crossed (split, merge, asked ahead)
        bool Wandering(TravelSkill s)=>s.Progress(world,player).Contains("안쪽으로");
        void Trace(string tag,TravelSkill s){Console.WriteLine($"   [{tag}] asks={Asks()} pos=({AIBody.Position.x:F1},{AIBody.Position.z:F1}) visit={s.VisitArea} {s.Progress(world,player)}");}
        // (a) split (probe2 P2b): room L (7 wide) beside a big room B through a 4-tall waist whose upper wall is first off
        // screen, so L+waist+B are one area; crossing north in L the waist's wall comes into view: B keeps the id, L gets
        // a new one while the character stands in L
        Reset("g1-split",20,6);
        for(int x=-8;x<=-2;x++)for(int y=-5;y<=12;y++)Open(x,y);
        for(int x=2;x<=20;x++)for(int y=-5;y<=12;y++)Open(x,y);
        for(int x=-1;x<=1;x++)for(int y=4;y<=7;y++)Open(x,y);
        for(int y=-30;y<=-6;y++)Open(-5,y);
        AIBody.Position=new float3(-5,0,-14);
        var splitStart=Choices().FindAll(c=>c.kind=="explore").Find(c=>c.tile.y>-14);
        skill=StartOn(splitStart.tile,splitStart.key);
        Walk(skill,400,()=>AIBody.Position.z>=-4);
        int splitAsks=Asks(),splitVisit=skill.VisitArea;
        Check(splitAsks==1&&Answer(c=>c.exploreDirection=="북"&&c.tile.x<0),"G1 split: the room is asked once and its north side chosen");
        bool splitWander=false;int splitRelabel=0;
        // while the body stays in L (x <= -2; walking on through the waist into B afterwards is a real entry)
        int splitNow=splitVisit;
        for(int i=0;i<200&&AIBody.Position.x<=-1.6f&&!Halted(skill);i++){Walk(skill,1);if(Wandering(skill))splitWander=true;if(skill.VisitArea!=splitVisit&&splitRelabel==0){splitRelabel=i;splitNow=skill.VisitArea;}}
        Trace("split",skill);foreach(var o in AIBrain.Observations)Console.WriteLine("   obs: "+o);
        Check(splitRelabel>0,"G1 split: the fixture does relabel the area under the character ("+splitVisit+" -> "+splitNow+")");
        Check(Asks()==splitAsks&&!AIBrain.Observations.Exists(o=>o.Contains("새 공간 출구 선택 필요")),"G1 split: no second question in the same visit");
        Check(!splitWander,"G1 split: the chosen crossing is not dropped for a walk into the 'new' area");
        Check(!Choices().Exists(c=>System.Text.RegularExpressions.Regex.IsMatch(Facts(c.tile),"공간 \\d+로 이어짐")),"G1 split: no 'leads into area N' record is written for the relabel");

        // (b) merge (probe P1): room B, a corridor to room L, then L's wide west passage back to B comes into view while
        // crossing L: L and B become one area under B's older id
        Reset("g1-merge",7);
        for(int x=-50;x<=-20;x++)for(int y=0;y<=10;y++)Open(x,y);   // B, its far west part not seen from where the run starts
        for(int x=0;x<=10;x++)for(int y=0;y<=10;y++)Open(x,y);
        for(int x=-19;x<=-1;x++)for(int y=4;y<=8;y++)Open(x,y);
        for(int y=-6;y<=-1;y++)Open(-25,y);for(int x=-25;x<=5;x++)Open(x,-6);for(int y=-5;y<=-1;y++)Open(5,y);
        AIBody.Position=new float3(-25,0,5);
        var mergeSouth=Choices().FindAll(c=>c.kind=="explore").Find(c=>c.tile.y<0);
        skill=StartOn(mergeSouth.tile,mergeSouth.key);int mergeB=skill.VisitArea;
        Walk(skill,600,()=>AIBody.Position.z>=1&&AIBody.Position.x>=4);Walk(skill,40);
        int mergeL=skill.VisitArea,mergeAsks=Asks();
        var lChoices=Choices().FindAll(c=>c.kind=="travel_turn");
        foreach(var c in lChoices)Console.WriteLine("   L choice: "+c.key+" "+c.exploreDirection);
        // L was initially only partly visible. Compare the offered gates to the current map.
        var currentL=AITravel.AreaById(AITravel.Areas(AITravel.Cell(AIBody.TileOf(AIBody.Position)),true),mergeL);
        Check(currentL!=null&&lChoices.Count>0&&lChoices.Count==currentL.Exits.Count
            &&currentL.Exits.TrueForAll(e=>lChoices.Exists(c=>c.exploreArea==mergeL&&c.tile.Equals(AITravel.Tile(e.Gate)))),
            "S3: the prepared exits match the current area after the merge");
        Check(mergeL!=mergeB&&mergeAsks==1&&Answer(c=>c.exploreDirection=="서"&&currentL.Exits.Exists(e=>AITravel.Tile(e.Gate).Equals(c.tile)&&e.Kind==AIAreaRules.ExitKind.Frontier)),"G1 merge: room L is a new area, asked once, its unseen west side chosen");
        bool mergeWander=false;
        Walk(skill,300,()=>{if(Wandering(skill))mergeWander=true;return skill.VisitArea!=mergeL;});
        Walk(skill,10,()=>{if(Wandering(skill))mergeWander=true;return false;});
        Trace("merge",skill);foreach(var o in AIBrain.Observations)Console.WriteLine("   obs: "+o);
        Check(skill.VisitArea==mergeB,"G1 merge: the fixture does merge L into the older area under the character ("+mergeL+" -> "+skill.VisitArea+")");
        Check(Asks()==mergeAsks&&!mergeWander&&skill.Progress(world,player).Contains("건너는"),"G1 merge: joining the older area while crossing asks nothing and keeps the crossing");
        Check(AITravel.AreaVisits(mergeB)==2,"G1 merge: the merged area counts the earlier visit of B and this one ("+AITravel.AreaVisits(mergeB)+")");

        // (c) asked ahead, then the asked area splits before the entrance: the answer already given is kept
        Reset("g1-ahead",20,6);
        for(int x=-8;x<=-2;x++)for(int y=-5;y<=12;y++)Open(x,y);
        for(int x=2;x<=20;x++)for(int y=-5;y<=12;y++)Open(x,y);
        for(int x=-1;x<=1;x++)for(int y=-5;y<=-2;y++)Open(x,y);
        for(int y=-30;y<=-6;y++)Open(-5,y);
        AIBody.Position=new float3(-5,0,-20);
        var aheadStart=Choices().FindAll(c=>c.kind=="explore").Find(c=>c.tile.y>-20);
        skill=StartOn(aheadStart.tile,aheadStart.key);
        Walk(skill,400,()=>Asks()>0);
        Trace("ahead asked",skill);
        foreach(var c in Choices().FindAll(c=>c.kind=="travel_turn"))Console.WriteLine("   ahead choice: "+c.key+" "+c.exploreDirection);
        int aheadId=skill.AskedArea;
        Check(Asks()==1&&AIBody.Position.z<=-7.5f&&Answer(c=>c.exploreDirection=="서"),"G1 ahead: the next area is asked from the corridor and answered before the entrance");
        // a slower walk up to the entrance: the waist's upper wall is seen and the analysis split before the entrance
        Move(skill,-5,-7);Move(skill,-5,-7);
        Check(skill.VisitArea==0&&skill.AskedArea!=aheadId&&skill.AskedArea!=0&&Asks()==1,"G1 ahead: the asked area got another id before the entrance and is not asked again ("+aheadId+" -> "+skill.AskedArea+")");
        bool aheadWander=false,aheadWait=false;var aheadIds=new HashSet<int>();
        for(int i=0;i<200;i++){Walk(skill,1);if(Wandering(skill))aheadWander=true;if(skill.Progress(world,player).StartsWith("출구 선택을 기다림"))aheadWait=true;if(skill.VisitArea!=0)aheadIds.Add(skill.VisitArea);}
        Trace("ahead",skill);foreach(var o in AIBrain.Observations)Console.WriteLine("   obs: "+o);
        Check(Asks()==1&&!aheadWander&&!aheadWait,"G1 ahead: the asked area relabelled before the entrance is not asked again and its answer is taken");

        // ---- 최종 검수 G2 (probe P4): a 61x25 open room, view half 6, the north unseen side chosen. The bearing stays north:
        // the body may not drift north-east, east, south-east... from edge to edge; when the north wedge is seen it stops
        Reset("g2-drift",6);
        for(int x=-30;x<=30;x++)for(int y=-4;y<=20;y++)Open(x,y);
        AIBody.Position=new float3(0,0,0);
        var g2Choices=Choices().FindAll(c=>c.kind=="explore");
        var g2Area=AITravel.Areas(C(0,0),true).AreaAt(C(0,0));
        var g2North=g2Choices.Find(c=>c.exploreDirection=="북"&&g2Area!=null&&g2Area.Exits.Exists(e=>AITravel.Tile(e.Gate).Equals(c.tile)&&e.Kind==AIAreaRules.ExitKind.Frontier));
        skill=StartOn(g2North.tile,g2North.key);
        float g2MaxX=0,g2MinZ=0,g2MaxZ=0;
        for(int i=0;i<600&&!Halted(skill);i++)
        {
            Walk(skill,1);
            g2MaxX=Math.Max(g2MaxX,Math.Abs(AIBody.Position.x));g2MaxZ=Math.Max(g2MaxZ,AIBody.Position.z);
            if(AIBody.Position.z<g2MaxZ-0.01f)g2MinZ=Math.Min(g2MinZ,AIBody.Position.z-g2MaxZ);
        }
        Trace("g2",skill);foreach(var o in AIBrain.Observations)Console.WriteLine("   obs: "+o);
        Check(g2MaxZ>=15,"G2: the chosen north side is walked to its end (max y "+g2MaxZ+")");
        Check(g2MaxX<=9.5f&&g2MinZ>=-1,"G2: the bearing stays north — no drift to the east/west edges or back south (max |x| "+g2MaxX+", largest step back "+(-g2MinZ)+")");
        Check(Halted(skill)&&AIBrain.Observations.Exists(o=>o.Contains("고른 못 본 쪽이 다 보였고")),"G2: when the north side is seen to its end the run stops and asks");
        Check(Asks()==0,"G2: no area question while the chosen side is crossed");

        // ---- G2 passage on (사용자 결정 2026-11-08): when the chosen unseen side is seen to its end, only passages whose
        // gate is in the chosen 45° wedge (±22.5°, from the same fixed origin) count; a neighbouring wedge's passage does
        // not. A 21x19 room, view 12 wide x 4 tall, north chosen from the origin (0,0); dead-end corridors leave the north
        // wall at x=0 (north wedge, gate bearing 0°) and/or the east wall at y=10 (north-east wedge, gate bearing ~45°)
        TravelSkill G2Wedge(string name,bool north,bool northEast)
        {
            Reset(name,12,4);
            for(int x=-10;x<=10;x++)for(int y=-4;y<=14;y++)Open(x,y);
            if(north)for(int y=15;y<=25;y++)Open(0,y);
            if(northEast)for(int x=11;x<=22;x++)Open(x,10);
            AIBody.Position=new float3(0,0,0);
            var wChoices=Choices().FindAll(c=>c.kind=="explore");
            var wArea=AITravel.Areas(C(0,0),true).AreaAt(C(0,0));
            var pick=wChoices.Find(c=>c.exploreDirection=="북"&&wArea!=null&&wArea.Exits.Exists(e=>AITravel.Tile(e.Gate).Equals(c.tile)&&e.Kind==AIAreaRules.ExitKind.Frontier));
            var s=StartOn(pick.tile,pick.key);
            Walk(s,600,()=>Halted(s)||AIBody.Position.z>=18);
            Trace(name,s);foreach(var o in AIBrain.Observations)Console.WriteLine("   obs: "+o);
            return s;
        }
        bool SideSeenNone()=>AIBrain.Observations.Exists(o=>o.Contains("고른 못 본 쪽이 다 보였고 그쪽으로 이어지는 통로가 없음"));
        bool SideSeenAny()=>AIBrain.Observations.Exists(o=>o.Contains("고른 못 본 쪽이 다 보였고"));
        skill=G2Wedge("g2-wedge-neighbour",false,true);
        Check(Halted(skill)&&SideSeenNone()&&AIBody.Position.x<10.5f&&Asks()==0,
            "G2 passage on: a passage only in the neighbouring (north-east) wedge is not counted — the run stops and asks ('통로가 없음'), it does not enter it ("+AIBody.Position.x+","+AIBody.Position.z+")");
        skill=G2Wedge("g2-wedge-one",true,false);
        Check(!Halted(skill)&&!SideSeenAny()&&AIBody.Position.z>=18&&Math.Abs(AIBody.Position.x)<1&&Asks()==0,
            "G2 passage on: the one passage in the chosen (north) wedge is the way on — the run goes into it without asking ("+AIBody.Position.x+","+AIBody.Position.z+")");
        skill=G2Wedge("g2-wedge-one-and-neighbour",true,true);
        Check(!Halted(skill)&&!SideSeenAny()&&AIBody.Position.z>=18&&Math.Abs(AIBody.Position.x)<1&&Asks()==0,
            "G2 passage on: with one passage in the chosen wedge and one in the neighbouring wedge, only the chosen wedge's counts — it goes on into that one, not 'several' ("+AIBody.Position.x+","+AIBody.Position.z+")");

        // ---- 최종 검수 S4: standing on a cell the memory holds as blocked (an object cell) — the analysis from there is
        // empty; it used to be re-run on every call (every frame). Now: not again from the same cell with an unchanged map,
        // and from new cells at most every OutsideSeconds
        Reset("s4-blocked",6);
        for(int x=-6;x<=6;x++)for(int y=-6;y<=6;y++)Open(x,y);
        for(int x=0;x<=5;x++)AIObjects.Blocked.Add(T(x,0));
        AIBody.Position=new float3(0,0,0);Choices();
        Check(!AITravel.KnownWalkable(T(0,0)),"S4: the object cell under the character is remembered as blocked");
        int s4Before=AITravel.AnalysisCount;
        for(int i=0;i<100;i++) AITravel.LoadedRoom(T(100+i,0));
        Check(AITravel.AnalysisCount==s4Before,"reading rooms for reports does not rerun analysis");
        for(int i=0;i<100;i++){Time.realtimeSinceStartup+=0.01f;AITravel.Areas(C(0,0));}
        int s4Same=AITravel.AnalysisCount-s4Before;
        s4Before=AITravel.AnalysisCount;
        for(int i=0;i<100;i++){Time.realtimeSinceStartup+=0.01f;AITravel.Areas(C(i/20,0));}   // 1 s over 5 blocked cells
        int s4Walk=AITravel.AnalysisCount-s4Before;
        Check(s4Same<=1,"S4: 100 calls in 1 s on the same blocked cell re-run the analysis at most once ("+s4Same+")");
        Check(s4Walk<=(int)(1f/AITravel.OutsideSeconds)+1,"S4: 100 calls in 1 s across 5 blocked cells re-run it at most every "+AITravel.OutsideSeconds+" s ("+s4Walk+")");

        // (7) performance: a 97x97 window, open and cave-like, analysis + id assignment
        var openAll=new Func<AITravelRules.Cell,bool?>(c=>true);
        var noisy=new Func<AITravelRules.Cell,bool?>(c=>((c.X*7+c.Y*13)%11==0||(c.X*3-c.Y*5)%17==0)?false:true);
        var rooms=new Func<AITravelRules.Cell,bool?>(c=>{int mx=((c.X%16)+16)%16,my=((c.Y%12)+12)%12;bool wall=(mx==0&&my!=6)||(my==0&&mx!=8);return !wall;});
        double Measure(Func<AITravelRules.Cell,bool?> f,bool assign)
        {
            var tracker=new AreaTracker();AIAreaRules.Analyze(C(1,1),f);
            var sw=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<30;i++){var m=AIAreaRules.Analyze(C(1+i%3,1),f);if(assign)tracker.Assign(m);}
            sw.Stop();return sw.Elapsed.TotalMilliseconds/30;
        }
        var seenMap=new Dictionary<AITravelRules.Cell,bool>();for(int x=-60;x<=60;x++)for(int y=-60;y<=60;y++)seenMap[C(x,y)]=noisy(C(x,y))==true;
        var blocks=new ObservedGrid();foreach(var kv in seenMap)blocks.Set(kv.Key,kv.Value);
        double memAs;{var tracker=new AreaTracker();AIAreaRules.Analyze(C(1,1),blocks);var sw=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<30;i++)tracker.Assign(AIAreaRules.Analyze(C(1+i%3,1),blocks));sw.Stop();memAs=sw.Elapsed.TotalMilliseconds/30;}
        var viaBlocks=AIAreaRules.Analyze(C(1,1),blocks);var viaFunc=AIAreaRules.Analyze(C(1,1),noisy);
        Check(viaBlocks.Areas.Count==viaFunc.Areas.Count&&viaBlocks.Connectors.Count==viaFunc.Connectors.Count&&viaBlocks.Cells==viaFunc.Cells,"the block copy of the observed map gives the same analysis as reading cell by cell");
        double openMs=Measure(openAll,false),noisyMs=Measure(noisy,false),roomsMs=Measure(rooms,false),openAs=Measure(openAll,true),noisyAs=Measure(noisy,true),roomsAs=Measure(rooms,true);
        Console.WriteLine($"AREA ANALYSIS 97x97 (ms, analysis / +id assignment): open {openMs:F2}/{openAs:F2}, noisy cave {noisyMs:F2}/{noisyAs:F2}, rooms grid {roomsMs:F2}/{roomsAs:F2}, noisy cave read from the observed-map blocks (as in play) +ids {memAs:F2} (target < 3 ms)");
        Check(openAs<10&&noisyAs<10&&roomsAs<10&&memAs<10,"area analysis of a full 97x97 window stays within a few milliseconds");

        // no read beyond the observed map: cells beyond view never enter the map or the analysis
        Reset("area-no-offscreen",3);
        Grid(new[]{"S.........."},0,0);
        AIBody.Position=new float3(0,0,0);
        Choices();
        Check(!AITravel.Known(T(6,0))&&!AITravel.Known(T(10,0))&&AITravel.Areas(C(0,0),true).ConnectorAt(C(6,0))==null,"cells beyond view are never read into the map or the area analysis");
        // memory v3: v2 exit keys migrate to gates; areas persist with their visits
        Reset("v2-file");
        var v2=System.IO.Path.Combine(AIMemory.CharDir("v2world"),"travel-memory.json");
        System.IO.File.WriteAllText(v2,"{\"version\":2,\"xy\":[0,0,1,0],\"walk\":[true,true],\"exitKeys\":[\"0,0>1,0\"],\"exitVisits\":[2],\"exitSteps\":[1],\"exitSeq\":[3],\"exitOutcomes\":[\"막다른 길\"]}");
        AIPlayerSpikeMod.WorldId="v2world";AITileReader.Open.UnionWith(new[]{T(0,0),T(1,0)});
        Check(RecordChoices().Exists(c=>c.kind=="explore"&&c.exploreVisits==2&&Facts(c.tile).Contains("2번 감")&&Facts(c.tile).Contains("막다른 길")),"version 2 exit records migrate to gate cells");
        // 최종 검수 G3: a v3 record ("g:x,y", no direction) cannot tell the way out from the way back: the file still
        // reads (map kept), that record is dropped
        Reset("v3-file");
        var v3=System.IO.Path.Combine(AIMemory.CharDir("v3world"),"travel-memory.json");
        System.IO.File.WriteAllText(v3,"{\"version\":3,\"xy\":[0,0,1,0],\"walk\":[true,true],\"exitKeys\":[\"g:1,0\"],\"exitVisits\":[2],\"exitSteps\":[1],\"exitSeq\":[3],\"exitOutcomes\":[\"막다른 길\"],\"areaIds\":[],\"areaAnchors\":[],\"areaVisits\":[],\"areaSeq\":[]}");
        AIPlayerSpikeMod.WorldId="v3world";AITileReader.Open.UnionWith(new[]{T(0,0),T(1,0)});
        Check(AITravel.KnownWalkable(T(1,0))&&Choices().Exists(c=>c.kind=="explore"&&c.tile.Equals(T(1,0))&&c.exploreVisits==0&&!Facts(c.tile).Contains("번 감")),"최종 검수 G3: a version 3 file still reads; its direction-less exit record is dropped");
        // 최종 검수 G3 (probe3 P5): a corridor start just south of a room's doorway records 'north into area 1' on that
        // cell; the room's own south exit (the way back out) must not show it as its fact
        Reset("g3-reverse",12);
        for(int x=-3;x<=3;x++)for(int y=1;y<=7;y++)Open(x,y);
        for(int y=-20;y<=0;y++)Open(0,y);
        AIBody.Position=new float3(0,0,-2);
        var g3Up=Choices().Find(c=>c.kind=="explore"&&c.tile.Equals(T(0,-1)));
        skill=StartOn(g3Up.tile,g3Up.key);
        Walk(skill,200,()=>AIBody.Position.z>=4);Walk(skill,30);
        skill.Cleanup(world);AIBody.Current=null;Time.realtimeSinceStartup+=1;
        var g3Room=Choices().FindAll(c=>c.kind=="explore");
        var g3South=g3Room.Find(c=>c.exploreDirection=="남");
        Check(g3South!=null&&g3South.exploreVisits==0&&!Facts(g3South.tile).Contains("번 감")&&!Facts(g3South.tile).Contains("로 이어짐"),"최종 검수 G3: the room's south exit does not carry the corridor's 'into this room' record ("+(g3South!=null?Facts(g3South.tile):"none")+")");
        AIBody.Position=new float3(0,0,-2);Time.realtimeSinceStartup+=1;
        var g3Back=RecordChoices().Find(c=>c.kind=="explore"&&c.tile.Equals(T(0,-1)));
        Check(g3Back!=null&&g3Back.exploreVisits==1&&Facts(g3Back.tile).Contains("1번 감")&&Facts(g3Back.tile).Contains("로 이어짐"),"최종 검수 G3: the corridor start northward keeps its own true record ("+(g3Back!=null?Facts(g3Back.tile):"none")+")");

        // 가방상자 실기4 결함 1 (placefull (-32,29): '남쪽 통로로 다시 출발' 49 times, each halted with '갈래에서 멈춤(0칸)'): a corridor
        // three wide whose seen end is two separate unknown edges (a wall between them) is a fork from every cell of it
        Reset("fork-restart",3);
        for(int x=-1;x<=1;x++)for(int y=0;y>=-12;y--)if(!(x==0&&y==-3))Open(x,y);
        AIBody.Position=new float3(0,0,0);
        skill=StartOn(T(0,-1));
        Walk(skill,40,()=>Halted(skill));
        var forkAt=AITravel.Cell(AIBody.TileOf(AIBody.Position));
        Check(Halted(skill)&&forkAt.Equals(C(0,-1)),"실기4 결함 1: a run started on the fork's own cell steps into the chosen first cell before it halts at the fork (halted "+Halted(skill)+" at "+forkAt+")");
        var forkChoices=Choices().FindAll(c=>c.key!=null&&c.key.StartsWith("travel:restart:"));
        var back=forkChoices.Find(c=>c.tile.Equals(T(0,0)));
        Check(forkChoices.Count>0,"실기4 결함 1: halted at the fork the restart choices of that cell are offered ("+string.Join(" | ",forkChoices.ConvertAll(c=>c.key))+")");
        Check(Choices().Find(c=>c.kind=="explore"&&Facts(c.tile).Contains("갈래에서 멈춤(0칸)"))==null,"실기4 결함 1: no exit record says the run halted at the fork after 0 cells");
        // the same choice again from where it halted (the live run's loop): it moves on, one cell at least
        AIBody.Current=null;skill=StartOn(T(0,-2));
        Walk(skill,40,()=>Halted(skill));
        Check(AITravel.Cell(AIBody.TileOf(AIBody.Position)).Y<=-2,"실기4 결함 1: '남쪽 통로로 다시 출발' from the halted cell walks on ("+AITravel.Cell(AIBody.TileOf(AIBody.Position))+")");
        Report("fork restart",Asks(),Calls());

        // 가방상자 실기5 고칠 것 1 (noway t1020-1109: chests on odd x at y 4·6·8; the AI on the one-cell gap (-46,6) chose '북쪽 통로로
        // 출발' into the one-cell junction (-46,7) — halted 79 times, 0 cells): a one-cell corridor between two one-cell junctions
        Reset("fork-grid",6);
        for(int x=-52;x<=-40;x++)for(int y=3;y<=9;y++)if(!((x&1)!=0&&(y==4||y==6||y==8)))Open(x,y);
        AIBody.Position=new float3(-46,0,6);
        int gridAsks=Asks();
        skill=StartOn(T(-46,7));
        Walk(skill,40,()=>Halted(skill)||Asks()>gridAsks);
        var gridAt=AITravel.Cell(AIBody.TileOf(AIBody.Position));
        Check(gridAt.Equals(C(-46,7))&&!Halted(skill),"실기5 고칠 것 1: a run from a one-cell corridor into a one-cell junction walks into the junction (at "+gridAt+", halted "+Halted(skill)+")");
        Check(Asks()==gridAsks+1&&Choices().FindAll(c=>c.kind=="travel_turn").Count>=3,"실기5 고칠 것 1: the junction asks its exits ("+(Asks()-gridAsks)+" question, "+Choices().FindAll(c=>c.kind=="travel_turn").Count+" exits)");
        Report("fork grid",Asks(),Calls());

        // 가방상자 실기5 고칠 것 2 (noway: '지금 동작 중단' → the same corridor start back, 'N번 감, 마지막: 갈래에서 멈춤(0칸)', 78 times):
        // a corridor start whose run halted at the fork without a step is not offered again from that cell — until the AI has
        // stood on another cell, a later run through it moved, or the bar's time is over. Read by reflection (fails before the fix).
        Reset("fork-bar",6);
        for(int x=-52;x<=-40;x++)for(int y=3;y<=9;y++)if(!((x&1)!=0&&(y==4||y==6||y==8)))Open(x,y);
        AIBody.Position=new float3(-46,0,6);
        Func<int,bool> starts=y=>Choices().Exists(c=>c.key!=null&&c.key.StartsWith("travel:explore:")&&c.tile.Equals(T(-46,y)));
        Check(starts(7)&&starts(5),"실기5 고칠 것 2: setup — both corridor starts of the gap (-46,6) are offered");
        var noteZero=typeof(AITravel).GetMethod("NoteZeroFork",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public);
        Action<int,string,int> ended=(y,outcome,steps)=>{var kind=ExitOutcomes.FromWords(outcome); AITravel.NoteExitTaken(C(-46,y),AITravelRules.DirIndex(C(-46,6),C(-46,y)));AITravel.NoteExitResult(C(-46,y),AITravelRules.DirIndex(C(-46,6),C(-46,y)),outcome,kind,steps);
            if(noteZero!=null)noteZero.Invoke(null,new object[]{C(-46,y),AITravelRules.DirIndex(C(-46,6),C(-46,y)),C(-46,6),kind,outcome,steps});};
        ended(7,"갈래에서 멈춤",0);
        Check(!starts(7)&&starts(5),"실기5 고칠 것 2: the start that halted at the fork after 0 cells is not offered again from that cell; the other way is");
        Time.realtimeSinceStartup+=30;Check(!starts(7),"실기5 고칠 것 2: still not offered 30 s later on the same cell");
        AIBody.Position=new float3(-46,0,5);Choices();AIBody.Position=new float3(-46,0,6);
        Check(starts(7),"실기5 고칠 것 2: after the AI stood on another cell the start is a choice again");
        ended(7,"갈래에서 멈춤",0);Check(!starts(7),"실기5 고칠 것 2: (barred again)");
        ended(7,"갈래에서 멈춤",1);Check(starts(7),"실기5 고칠 것 2: a later run through it that moved lifts the bar");
        ended(7,"갈래에서 멈춤",0);Time.realtimeSinceStartup+=121;Check(starts(7),"실기5 고칠 것 2: the bar ends by itself after 120 s");
        ended(7,"공간 6로 이어짐",0);Check(starts(7),"실기5 고칠 것 2: an outcome that is no halt on the spot is no bar");
        // 반복오류 D (rebase 2026-11-11): the bar holds for every halt made standing where the run started, not only the fork
        ended(7,"막다른 길(통로 끝 또는 막힘)",0);Check(!starts(7),"반복오류 D: a start that halted at a dead end after 0 cells is barred the same way");
        ended(7,"막다른 길(통로 끝 또는 막힘)",2);Check(starts(7),"반복오류 D: (and lifted by a later run that moved)");
        // 검수 F 1: the whole way — a real halt at the fork after 0 cells (the walk into the first cell ends where it began: the
        // fixture navigator 'arrives' without moving) writes the bar, the halted run's restart of that way is gone, and after
        // '지금 동작 중단' the corridor start of that way is gone too; the other ways stay
        Reset("fork-bar-live",3);
        for(int x=-1;x<=1;x++)for(int y=0;y>=-12;y--)if(!(x==0&&y==-3))Open(x,y);
        AIBody.Position=new float3(0,0,0);
        skill=StartOn(T(0,-1));
        AIWalkStep.TestStuck=true;
        Walk(skill,10,()=>Halted(skill));
        AIWalkStep.TestStuck=false;
        var stuckAt=AITravel.Cell(AIBody.TileOf(AIBody.Position));
        Check(Halted(skill)&&stuckAt.Equals(C(0,0)),"검수 F 1: setup — the walk into the first cell ended on the start cell and the run halted at the fork after 0 cells (halted "+Halted(skill)+" at "+stuckAt+")");
        var liveRestarts=Choices().FindAll(c=>c.key!=null&&c.key.StartsWith("travel:restart:"));
        Check(liveRestarts.Count>0&&!liveRestarts.Exists(c=>c.tile.Equals(T(0,-1))),"검수 F 1: that halt takes the restart of the same way out of the halted run's choices; the other ways stay ("+string.Join(" | ",liveRestarts.ConvertAll(c=>c.tile.x+","+c.tile.y))+")");
        AIBody.Current=null;   // '지금 동작 중단'
        var liveStarts=Choices().FindAll(c=>c.key!=null&&c.key.StartsWith("travel:explore:"));
        Check(liveStarts.Count>0&&!liveStarts.Exists(c=>c.tile.Equals(T(0,-1))),"검수 F 1: after the run is stopped the corridor start of that way is not offered from that cell; the other ways are ("+string.Join(" | ",liveStarts.ConvertAll(c=>c.tile.x+","+c.tile.y))+")");
        // 검수 F 3: another world — the bars of the last one are gone
        AIPlayerSpikeMod.WorldId="world-2";
        Check(Choices().Exists(c=>c.key!=null&&c.key.StartsWith("travel:explore:")&&c.tile.Equals(T(0,-1))),"검수 F 3: in another world the bar of the last world does not hold the same cell's start back");
        AIPlayerSpikeMod.WorldId="world";
        Report("fork bar",Asks(),Calls());

        // 반복오류 2026-11-11 D (실기 07:19 t1183-1189, (12,-15): '멈춘 곳에서 동쪽 통로로 다시 출발' chosen 16 times in 6 s — each a
        // new run under a new key travel:restart:<run>:13,-15 that halted at once with '막다른 길(통로 끝 또는 막힘)(0칸)'):
        // a one-wide corridor whose east end is the next cell
        Reset("deadend-restart",3);
        for(int x=-12;x<=13;x++)Open(x,-15);
        AIBody.Position=new float3(12,0,-15);
        skill=StartOn(T(13,-15),"travel:restart:431:13,-15");
        Walk(skill,30,()=>Halted(skill));
        var deadAt=AITravel.Cell(AIBody.TileOf(AIBody.Position));
        var deadChoices=Choices().FindAll(c=>c.key!=null&&c.key.StartsWith("travel:restart:"));
        Console.WriteLine("  dead end: halted "+Halted(skill)+" at "+deadAt+"; restarts: "+string.Join(" | ",deadChoices.ConvertAll(c=>c.key)));
        Check(Halted(skill),"반복오류 D: the run toward the corridor's end halts (at "+deadAt+")");
        Check(deadChoices.Find(c=>c.tile.Equals(T(13,-15))&&Facts(c.tile).Contains("(0칸)"))==null,"반복오류 D: a restart toward the dead end that halted without a step is not offered again ("+string.Join(" | ",deadChoices.ConvertAll(c=>c.key))+")");
        Check(deadChoices.Exists(c=>c.tile.x<deadAt.X),"반복오류 D: the way back west is still offered");
        // 반복오류 D (t621-627: the run halted while crossing, the body one cell on; the restart offered from the halted cell was
        // dropped 18 times as '출발 위치 또는 보이는 통로가 바뀜'): every offered restart passes the start check from where the body stands
        AIBody.Position=new float3(deadAt.X-1,0,-15);Time.realtimeSinceStartup+=1;
        var movedChoices=Choices().FindAll(c=>c.key!=null&&c.key.StartsWith("travel:restart:"));
        Check(movedChoices.Count>0&&movedChoices.TrueForAll(c=>AITravel.Stale(world,player,c)==null),"반복오류 D: with the body a cell off the halted cell, every restart offered would be applied (none is dropped as stale): "+string.Join(" | ",movedChoices.ConvertAll(c=>c.key+"="+(AITravel.Stale(world,player,c)??"ok"))));
        Report("dead-end restart",Asks(),Calls());

        // 검수 1 고칠 것 3 (D②만 따로): no '0칸' record hides anything here — the run walks to the corridor's end (steps > 0) and
        // halts; then the body stands three cells back (pushed / the halt came while it still moved). The restarts must be
        // those of the cell the body stands on (before: made from the halted cell, then dropped as stale and offered again)
        Reset("halted-moved",3);
        for(int x=0;x<=9;x++)Open(x,0);
        AIBody.Position=new float3(0,0,0);
        skill=StartOn(T(1,0));
        Walk(skill,200,()=>Halted(skill));
        var haltCell=AITravel.Cell(AIBody.TileOf(AIBody.Position));
        var atHalt=Choices().FindAll(c=>c.key!=null&&c.key.StartsWith("travel:restart:"));
        Check(Halted(skill)&&haltCell.X>=4&&atHalt.Count>0&&atHalt.TrueForAll(c=>!Facts(c.tile).Contains("(0칸)")),"검수 1 D②: the run walked on and halted at "+haltCell+"; no restart record says 0 cells ("+string.Join(" | ",atHalt.ConvertAll(c=>c.key))+")");
        int bodyX=haltCell.X-3;
        AIBody.Position=new float3(bodyX,0,0);Time.realtimeSinceStartup+=1;
        var offBody=Choices().FindAll(c=>c.key!=null&&c.key.StartsWith("travel:restart:"));
        Check(offBody.Count>0&&offBody.TrueForAll(c=>Math.Abs(c.tile.x-bodyX)==1&&c.tile.y==0),"검수 1 D②: with the body three cells off the halted cell the restarts start beside the body ("+string.Join(" | ",offBody.ConvertAll(c=>c.key))+")");
        Check(offBody.Count>0&&offBody.TrueForAll(c=>AITravel.Stale(world,player,c)==null),"검수 1 D②: and each of them would be applied (none dropped as '출발 위치 또는 보이는 통로가 바뀜'): "+string.Join(" | ",offBody.ConvertAll(c=>c.key+"="+(AITravel.Stale(world,player,c)??"ok"))));
        Report("halted run, body moved",Asks(),Calls());

        // 반복오류 2026-11-11 A (실기 07:19 t210-334: an explore goal inside the base closed by walls, its parts walked between
        // for two minutes): a room whose walls are all seen is closed on foot; a corridor running out of view is not
        Reset("closed-room",8);
        for(int x=0;x<=4;x++)for(int y=0;y<=4;y++)Open(x,y);
        AIBody.Position=new float3(2,0,2);Choices();
        bool closedRoom=AITravel.ClosedSpace(T(2,2),out int closedCells);
        Check(closedRoom&&closedCells==25,"반복오류 A: a room with every wall seen is a closed space on foot ("+closedRoom+", "+closedCells+" cells)");
        for(int x=5;x<=30;x++)Open(x,2);
        Time.realtimeSinceStartup+=1;AITravel.ObserveView(world,player,true);Choices();
        Check(!AITravel.ClosedSpace(T(2,2),out _),"반복오류 A: with a corridor running on past the seen cells it is not closed");
        // the exits of a space as choices: the less taken first
        Reset("exit-order",8);
        for(int x=-3;x<=3;x++)for(int y=-3;y<=3;y++)Open(x,y);
        for(int x=4;x<=20;x++)Open(x,0);for(int x=-20;x<=-4;x++)Open(x,0);for(int y=4;y<=20;y++)Open(0,y);
        AIBody.Position=new float3(0,0,0);
        var orderBefore=Choices().FindAll(c=>c.kind=="explore");
        var orderArea=AITravel.Areas(C(0,0),true).AreaAt(C(0,0));
        Check(orderBefore.Count>=3&&orderArea!=null&&orderArea.Exits.Count==orderBefore.Count,"반복오류 A: the room offers its exits ("+string.Join(" | ",orderBefore.ConvertAll(c=>c.key))+")");
        if(orderBefore.Count>=3&&orderArea!=null)
        {
            var firstExit=orderArea.Exits.Find(e=>AITravel.Tile(e.Gate).Equals(orderBefore[0].tile));
            for(int i=0;i<3;i++){AITravel.NoteExitTaken(firstExit.Gate,firstExit.GateOut);AITravel.NoteExitResult(firstExit.Gate,firstExit.GateOut,"공간 9로 이어짐",ExitOutcome.Passed,5);}
            var secondExit=orderArea.Exits.Find(e=>AITravel.Tile(e.Gate).Equals(orderBefore[1].tile));
            AITravel.NoteExitTaken(secondExit.Gate,secondExit.GateOut);AITravel.NoteExitResult(secondExit.Gate,secondExit.GateOut,"공간 8로 이어짐",ExitOutcome.Passed,5);
            Time.realtimeSinceStartup+=1;
            var orderAfter=Choices().FindAll(c=>c.kind=="explore");
            Check(orderAfter.Count==orderBefore.Count&&orderAfter[orderAfter.Count-1].tile.Equals(orderBefore[0].tile)&&orderAfter[orderAfter.Count-2].tile.Equals(orderBefore[1].tile)&&orderAfter[0].tile.Equals(orderBefore[2].tile),
                "반복오류 A: an exit taken 3 times comes last, one taken once before it, the never-taken first ("+string.Join(" | ",orderAfter.ConvertAll(c=>c.key))+")");
            Check(orderAfter.Count>=3 && orderAfter[0].exploreVisits==0 && orderAfter[orderAfter.Count-2].exploreVisits==1
                && orderAfter[orderAfter.Count-1].exploreVisits==3, "the script receives each ordered exit's actual visit count");
        }
        Report("closed room / exit order",Asks(),Calls());

        // 탐험 지도 판정 2026-11-11 (Core/AIExploreJudge.cs): under an exploration goal a space's walking exits carry the verdict
        // of the walk through them over the observed map — in place of the exit record — and those that lead to new ground
        // come first. Known and new by sight (사용자 지시): ground seen is known whether stood on or not; new ground is a
        // walkable cell next to cells never observed. A room with three corridors seen 24 cells far: the west and the
        // north corridor end in a seen wall, the east corridor runs on past what was seen.
        Reset("judge",24);
        for(int x=-3;x<=3;x++)for(int y=-3;y<=3;y++)Open(x,y);
        for(int x=4;x<=40;x++)Open(x,0);for(int x=-20;x<=-4;x++)Open(x,0);for(int y=4;y<=20;y++)Open(0,y);
        AIBody.Position=new float3(0,0,0);
        int judged0=AITravel.JudgeCount;
        var jx=Choices().FindAll(c=>c.kind=="explore");
        Check(jx.Count==3&&jx[0].tile.x>0&&jx[0].exploreExit==AIExploreJudge.ExitNew&&jx[1].exploreExit==AIExploreJudge.ExitKnown&&jx[2].exploreExit==AIExploreJudge.ExitKnown,
            "탐험 판정: the exit whose corridor runs on past what was seen is first and marked new, the two seen to their end follow ("+string.Join(" | ",jx.ConvertAll(c=>c.key))+")");
        var jArea=AITravel.Areas(C(0,0),true).AreaAt(C(0,0));
        var jEast=jArea?.Exits.Find(e=>AITravel.Tile(e.Gate).Equals(jx[0].tile));
        int jEastGate=0;
        var jEastV=jEast!=null?AITravel.ExitVerdict(C(0,0),jArea,jEast,out jEastGate):default;
        Check(jx.Count==3&&jEast!=null&&jEastV.Judged&&jEastV.New&&jEastV.Steps+jEastGate==24&&jx[1].exploreExit==AIExploreJudge.ExitKnown&&jx[2].exploreExit==AIExploreJudge.ExitKnown,
            "탐험 판정: the verdict marks east as reaching unknown (24 steps) and the other two as known");
        Choices();Choices();
        Check(AITravel.JudgeCount==judged0+1,"탐험 판정: three builds on the same cell with the same map made one look ("+(AITravel.JudgeCount-judged0)+")");
        var jr=RecordChoices().FindAll(c=>c.kind=="explore");
        Check(jr.Count==3&&jr.TrueForAll(c=>c.exploreExit==0),
            "탐험 판정: under another goal the exits keep their record and carry no verdict ("+string.Join(" | ",jr.ConvertAll(c=>c.key))+")");
        // the crossing run's exit list (travel_turn) carries the same verdicts; the exit being crossed keeps its mark
        var jwest=jx.Find(c=>c.tile.x<0);
        var jrun=StartOn(jwest.tile,jwest.key);
        var jt=Choices().FindAll(c=>c.kind=="travel_turn");
        Check(jt.Count==3&&jt[0].tile.x>0&&jt[0].exploreExit==AIExploreJudge.ExitNew&&jt.Exists(c=>c.tile.x<0&&c.exploreExit==AIExploreJudge.ExitKnown),
            "탐험 판정: the running travel's exit choices too — new ground first, crossing exit marked known ("+string.Join(" | ",jt.ConvertAll(c=>c.key))+")");
        jrun.Cleanup(world);AIBody.Current=null;AIBody.Position=new float3(0,0,0);
        // once the east corridor was seen to its end (a wider view; never stood in), its exit leads back like the others —
        // seen ground is known ground (a new look: the map changed)
        AIVision.Half=45;
        int judged1=AITravel.JudgeCount;Time.realtimeSinceStartup+=1;AITravel.ObserveView(world,player,true);
        var jy=Choices().FindAll(c=>c.kind=="explore");
        Check(AITravel.JudgeCount==judged1+1&&jy.Count==3&&jy.TrueForAll(c=>c.exploreExit==AIExploreJudge.ExitKnown),
            "탐험 판정: after the corridor was seen to its end — though never stood in — every exit leads back ("+string.Join(" | ",jy.ConvertAll(c=>c.key))+")");
        // a wall broken open (the map changed): the corridor behind it runs out of view — a walking exit to new ground at the next build
        for(int y=-60;y<=-4;y++)Open(0,y);
        int judged2=AITravel.JudgeCount;Time.realtimeSinceStartup+=1;AITravel.ObserveView(world,player,true);
        var jz=Choices().FindAll(c=>c.kind=="explore");
        var jzArea=AITravel.Areas(C(0,0),true).AreaAt(C(0,0));
        var jzSouth=jzArea?.Exits.Find(e=>AITravel.Tile(e.Gate).Equals(jz[0].tile));
        int jzGate=0;
        var jzV=jzSouth!=null?AITravel.ExitVerdict(C(0,0),jzArea,jzSouth,out jzGate):default;
        Check(AITravel.JudgeCount==judged2+1&&jz.Count==4&&jz[0].tile.y<0&&jz[0].exploreExit==AIExploreJudge.ExitNew&&jz.FindAll(c=>c.exploreExit==AIExploreJudge.ExitNew).Count==1&&jzV.Steps+jzGate==45,
            "탐험 판정: a newly seen corridor that runs out of view is the one exit to new ground, first ("+string.Join(" | ",jz.ConvertAll(c=>c.key))+")");
        // a corridor way (no space): the same verdict from the cell beside the character
        Reset("judge-way",30);
        for(int x=-15;x<=45;x++)Open(x,0);
        AIBody.Position=new float3(1,0,0);
        var jw=Choices().FindAll(c=>c.kind=="explore");
        var jwEastV=AITravel.WayVerdict(C(1,0),C(2,0));
        Check(jw.Count==2&&jw.Exists(c=>c.tile.x==2&&c.exploreExit==AIExploreJudge.ExitNew&&jwEastV.Steps+1==30)&&jw.Exists(c=>c.tile.x==0&&c.exploreExit==AIExploreJudge.ExitKnown),
            "탐험 판정: a corridor's two ways — the one that runs on past what was seen, the one seen to its end ("+string.Join(" | ",jw.ConvertAll(c=>c.key))+")");
        Report("explore judge",Asks(),Calls());

        // 가방상자 실기5 검수 E (the chest grid, after the step into the junction (-46,7): the north exit went to (-46,8) and came
        // back to (-46,7), the east exit (-45,7) and back; south and west went on): crossing a one-cell corridor between two
        // junctions, every way of the four reaches the next junction
        var crossEnds=new List<string>();
        foreach(var want in new[]{C(-46,9),C(-44,7),C(-46,5),C(-48,7)})
        {
            Reset("cross-"+want,6);
            for(int x=-52;x<=-40;x++)for(int y=3;y<=9;y++)if(!((x&1)!=0&&(y==4||y==6||y==8)))Open(x,y);
            AIBody.Position=new float3(-46,0,7);
            var gate=C((-46+want.X)/2,(7+want.Y)/2);
            var go=Choices().Find(c=>c.key!=null&&c.key.StartsWith("travel:area:")&&c.tile.Equals(AITravel.Tile(gate)));
            if(go==null){crossEnds.Add(want+": no exit choice through "+gate);continue;}
            var run=(TravelSkill)AITravel.Make(go);run.Run=1;AIBody.Current=run;run.BindObservationGoal();
            if(!run.Start(world,player,Time.realtimeSinceStartup)){crossEnds.Add(want+": start refused");continue;}
            bool wentOut=false,cameBack=false;
            Walk(run,80,()=>{var at=AITravel.Cell(AIBody.TileOf(AIBody.Position));if(!at.Equals(C(-46,7)))wentOut=true;else if(wentOut)cameBack=true;return Halted(run)||cameBack||at.Equals(want);});
            var end=AITravel.Cell(AIBody.TileOf(AIBody.Position));
            crossEnds.Add(end.Equals(want)&&!Halted(run)&&!cameBack?"ok":want+": ended at "+end+(Halted(run)?" halted":"")+(cameBack?" (came back to the junction it left)":""));
        }
        Check(crossEnds.TrueForAll(x=>x=="ok"),"실기5 검수 E: from the junction (-46,7) each of the four exits crosses its one-cell corridor to the next junction (north, east, south, west: "+string.Join(" | ",crossEnds)+")");

        var map=new Dictionary<AITravelRules.Cell,bool>();for(int i=0;i<600;i++)map[C(i,0)]=true;
        var known=BfsWay.KnownPath(C(0,0),C(599,0),map);
        Check(known!=null&&known.Count==599,"known destination path has no distance cap");
        map[C(200,0)]=false;Check(BfsWay.KnownPath(C(0,0),C(599,0),map)==null,"remembered blockage prevents fabricated route");

        // Both exits carry their direction and mouth cells before selection.
        Reset("area-exits",10);
        for(int x=-3;x<=3;x++)for(int y=-3;y<=3;y++)Open(x,y);
        for(int x=4;x<=12;x++)Open(x,0);
        for(int x=-12;x<=-4;x++)Open(x,0);
        var exits=Choices();
        var east=exits.Find(c=>c.tile.x>0);
        var west=exits.Find(c=>c.tile.x<0);
        Check(east!=null&&west!=null&&east.exploreArea==west.exploreArea&&east.exploreArea!=0
            &&east.exploreDirection!=west.exploreDirection&&east.exploreMouth?.Length>=3&&west.exploreMouth?.Length>=3,
            "Compose populates the two exits' area, direction and mouth cells");

        // v6 observed tile memory: CritterOnly recorded walkable, wall/root tileset and water-over-ground '~' persisted across reload, and v5 'C' / missing mat migrated
        Reset("v6-mem",3);
        AIPlayerSpikeMod.WorldId="v6world";
        Open(0,0); Open(1,0); Open(2,0);
        AIObjects.Blocked.Add(T(1,0)); AIObjects.Critters.Add(T(1,0));
        AITileReader.OverGroundTiles.Add(T(2,0));
        AITileReader.WallTilesets[T(-1,0)]=12;
        AITileReader.RootTilesets[T(0,1)]=5;
        AITravel.ObserveView(world,player,true);
        bool critWalk=AITravel.KnownWalkable(T(1,0))&&AITravel.MapState(T(1,0))==AITravel.MapWalk&&AITravel.MapWhy(T(1,0))==AIMapWhy.Unknown;
        bool wallMem=AITravel.TryGetObservedTile(T(-1,0),out var wObs)&&wObs.State==AITravel.MapBlocked&&wObs.Why==AIMapWhy.Wall&&wObs.Tileset==12&&!wObs.WaterOverGround;
        bool rootMem=AITravel.TryGetObservedTile(T(0,1),out var rObs)&&rObs.State==AITravel.MapBlocked&&rObs.Why==AIMapWhy.Root&&rObs.Tileset==5&&!rObs.WaterOverGround;
        bool ogMem=AITravel.TryGetObservedTile(T(2,0),out var ogObs)&&ogObs.State==AITravel.MapBlocked&&ogObs.WaterOverGround&&!AITravel.KnownWalkable(T(2,0))&&AITravel.MapStateSaved(T(2,0))==AITravel.MapWalk;
        Check(critWalk&&wallMem&&rootMem&&ogMem,"ObserveView records CritterOnly as walk=true, Wall/Root tilesets, and WaterOverGround with MapStateSaved=MapWalk");
        AITravel.SaveNow();
        AIAgent.Cur=new AIAgent("v6-mem");
        bool reloadOk=AITravel.KnownWalkable(T(1,0))
            &&AITravel.TryGetObservedTile(T(-1,0),out var wObsR)&&wObsR.Why==AIMapWhy.Wall&&wObsR.Tileset==12
            &&AITravel.TryGetObservedTile(T(0,1),out var rObsR)&&rObsR.Why==AIMapWhy.Root&&rObsR.Tileset==5
            &&AITravel.TryGetObservedTile(T(2,0),out var ogObsR)&&ogObsR.WaterOverGround&&ogObsR.State==AITravel.MapBlocked
            &&!AITravel.KnownWalkable(T(2,0))&&AITravel.MapStateSaved(T(2,0))==AITravel.MapWalk;
        Check(reloadOk,"v6 travel-memory reload restores Wall/Root tilesets and WaterOverGround '~'");

        // Legacy v5 file (.CXR.): load -> out-of-view wall/root unbreakable (0 oov reads) -> enter view & re-observe -> diggable recovery -> v6 resave & reload
        Reset("v5-mig",1);
        AIPlayerSpikeMod.WorldId="v5legacy";
        var v5Path=System.IO.Path.Combine(AIMemory.CharDir("v5legacy"),"travel-memory.json");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(v5Path));
        var v5Xy=new List<int> { 0,0, 1,0, 2,0, 3,0, 4,0 };
        var v5Walk=new List<bool> { true,false,false,false,true };
        var v5Why=new System.Text.StringBuilder(".CXR.");
        for(int bx=-1;bx<=4;bx++)for(int by=-1;by<=1;by++)if(!(by==0&&bx>=0&&bx<=4)){v5Xy.Add(bx);v5Xy.Add(by);v5Walk.Add(false);v5Why.Append('O');}
        var v5Json=UnityEngine.JsonUtility.ToJson(new AITravel.MemoryData{version=5,xy=v5Xy.ToArray(),walk=v5Walk.ToArray(),why=v5Why.ToString(),mat=""});
        System.IO.File.WriteAllText(v5Path,v5Json);
        AIAgent.Cur=new AIAgent("v5-mig");
        bool v5LoadOk=AITravel.KnownWalkable(T(1,0))&&AITravel.MapState(T(1,0))==AITravel.MapWalk&&AITravel.MapWhy(T(1,0))==AIMapWhy.Unknown
            &&AITravel.TryGetObservedTile(T(2,0),out var v5W)&&v5W.Why==AIMapWhy.Wall&&v5W.Tileset==AIMapWhy.UnknownTileset
            &&AITravel.TryGetObservedTile(T(3,0),out var v5R)&&v5R.Why==AIMapWhy.Root&&v5R.Tileset==AIMapWhy.UnknownTileset;
        int v5OovReads=0;
        AITileReader.OnRead=p=>{if(!AIVision.CanSee(AIBody.Position,p))v5OovReads++;};
        Func<AITravelRules.Cell,AIExploreJudge.DigStep> v5StepOf=c=>{
            var t=AITravel.Tile(c);
            if(AIVision.CanSee(AIBody.Position,t)){
                new AITileReader(world).Read(t,out var cell);
                if(cell.HasWall)return cell.Wall.tileset==1?new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall,1):default;
                if(cell.HasRoot)return cell.Root.tileset==5?new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Root,1):default;
                return default;
            }
            if(!AITravel.TryGetObservedTile(t,out var obs))return default;
            if(obs.Why==AIMapWhy.Wall)return obs.Tileset==1?new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall,1):default;
            if(obs.Why==AIMapWhy.Root)return obs.Tileset==5?new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Root,1):default;
            return default;
        };
        AIBody.Position=new float3(0,0,0); AIVision.Half=1f;
        var v5DigsBefore=AITravel.Judge(C(0,0)).Digs(v5StepOf,null,10);
        bool v5OovBlockedOk=v5DigsBefore.Count==0&&v5OovReads==0;
        Open(0,0); Open(1,0); Open(4,0);
        AITileReader.WallTilesets[T(2,0)]=1;
        AITileReader.RootTilesets[T(3,0)]=5;
        AIBody.Position=new float3(2,0,0); AIVision.Half=2f;
        AITravel.ObserveView(world,player,true);
        AIBody.Position=new float3(0,0,0); AIVision.Half=1f;
        var v5DigsAfter=AITravel.Judge(C(0,0)).Digs(v5StepOf,null,10);
        bool v5RecoveredOk=AITravel.TryGetObservedTile(T(2,0),out var v6W)&&v6W.Why==AIMapWhy.Wall&&v6W.Tileset==1
            &&AITravel.TryGetObservedTile(T(3,0),out var v6R)&&v6R.Why==AIMapWhy.Root&&v6R.Tileset==5
            &&v5DigsAfter.Count>0&&v5OovReads==0;
        AITravel.SaveNow();
        string savedV6=System.IO.File.ReadAllText(v5Path);
        AIAgent.Cur=new AIAgent("v5-mig");
        var v5DigsReload=AITravel.Judge(C(0,0)).Digs(v5StepOf,null,10);
        bool v5ResaveReloadOk=savedV6.Contains("\"version\":6")&&savedV6.Contains("\"mat\":")
            &&AITravel.TryGetObservedTile(T(2,0),out var v6WR)&&v6WR.Why==AIMapWhy.Wall&&v6WR.Tileset==1
            &&AITravel.TryGetObservedTile(T(3,0),out var v6RR)&&v6RR.Why==AIMapWhy.Root&&v6RR.Tileset==5
            &&v5DigsReload.Count>0&&v5OovReads==0;
        AITileReader.OnRead=null;
        Check(v5LoadOk&&v5OovBlockedOk&&v5RecoveredOk&&v5ResaveReloadOk,
            $"v5 legacy .CXR migration: load={v5LoadOk}, oovBlocked={v5OovBlockedOk}, inViewRecovered={v5RecoveredOk}, v6ResaveReload={v5ResaveReloadOk}, oovReads={v5OovReads}");

        // WaterOverGround Grid consistency: blocks JudgeWalk before and after v6 reload, opens on bridge placement, closes on bridge removal
        Reset("og-grid",2);
        AIPlayerSpikeMod.WorldId="ogworld";
        Open(0,0); Open(1,0); Open(2,0);
        AITileReader.OverGroundTiles.Add(T(1,0));
        AITravel.ObserveView(world,player,true);
        bool ogWalkBlocked=!AITravel.Judge(C(0,0)).Walk.New&&!AITravel.KnownWalkable(T(1,0))&&AITravel.MapStateSaved(T(1,0))==AITravel.MapWalk;
        AITravel.SaveNow();
        AIAgent.Cur=new AIAgent("og-grid");
        bool ogReloadBlocked=!AITravel.Judge(C(0,0)).Walk.New&&!AITravel.KnownWalkable(T(1,0))&&AITravel.MapStateSaved(T(1,0))==AITravel.MapWalk;
        AITileReader.OverGroundTiles.Remove(T(1,0));
        AITravel.ObserveView(world,player,true);
        bool ogBridgeOpens=AITravel.Judge(C(0,0)).Walk.New&&AITravel.KnownWalkable(T(1,0));
        AITileReader.OverGroundTiles.Add(T(1,0));
        AITravel.ObserveView(world,player,true);
        bool ogBridgeCloses=!AITravel.Judge(C(0,0)).Walk.New&&!AITravel.KnownWalkable(T(1,0));
        Check(ogWalkBlocked&&ogReloadBlocked&&ogBridgeOpens&&ogBridgeCloses,
            $"WaterOverGround Grid & bridge toggle: blocked={ogWalkBlocked}, reloadBlocked={ogReloadBlocked}, bridgeOpens={ogBridgeOpens}, bridgeCloses={ogBridgeCloses}");

        // Wall tileset-only replacement re-observed in place bumps MapRev and refreshes Judge / Look.Digs cache with the same digKey
        Reset("ts-rev",2);
        Open(0,0); Open(2,0);
        AITileReader.WallTilesets[T(1,0)]=4;
        AITravel.ObserveView(world,player,true);
        int tsHomeGen=0; var tsHomeChanges=new List<int2>();
        AITravel.TakeHomeChanges(ref tsHomeGen,tsHomeChanges);
        Func<AITravelRules.Cell,AIExploreJudge.DigStep> tsStepOf=c=>
            AITravel.TryGetObservedTile(AITravel.Tile(c),out var o)&&o.Why==AIMapWhy.Wall&&o.Tileset==1
                ? new AIExploreJudge.DigStep(AIExploreJudge.DigStepKind.Wall,1) : default;
        var tsLook1=AITravel.Judge(C(0,0));
        var tsDigs1=tsLook1.Digs(tsStepOf,null,777);
        int tsRev1=AITravel.MapRev, tsJc1=AITravel.JudgeCount;
        AITileReader.WallTilesets[T(1,0)]=1;
        AITravel.ObserveView(world,player,true);
        var tsLook2=AITravel.Judge(C(0,0));
        var tsDigs2=tsLook2.Digs(tsStepOf,null,777);
        Check(tsDigs1.Count==0&&AITravel.MapRev>tsRev1&&!AITravel.HomeChangesWaiting
            &&AITravel.JudgeCount==tsJc1+1&&!ReferenceEquals(tsLook1,tsLook2)&&tsDigs2.Count>0,
            $"wall tileset-only change invalidates MapRev and JudgeDigs cache (rev {tsRev1}->{AITravel.MapRev}, digs {tsDigs1.Count}->{tsDigs2.Count}, homeChanges={AITravel.HomeChangesWaiting})");

        // Forced ObserveView refreshes in-view replaced walls immediately (bypassing cooldown/same-frame guard) while preserving out-of-view wall memory with 0 out-of-view reads
        Reset("near-walls-mix",3);
        AITileReader.WallTilesets[T(2,0)]=1;
        AITileReader.WallTilesets[T(6,0)]=1;
        AIBody.Position=new float3(0,0,0);
        AITravel.ObserveView(world,player,true);
        AIBody.Position=new float3(6,0,0);
        AITravel.ObserveView(world,player,true);
        AIBody.Position=new float3(0,0,0);
        AITravel.ObserveView(world,player,false);
        AITileReader.WallTilesets[T(2,0)]=2;
        AITileReader.WallTilesets[T(6,0)]=3;
        int mixOovReads=0, mixInViewReads=0;
        AITileReader.OnRead=p=>{if(AIVision.CanSee(AIBody.Position,p))mixInViewReads++;else mixOovReads++;};
        AITravel.ObserveView(world,player,true);
        AITileReader.OnRead=null;
        bool mixOk=mixOovReads==0&&mixInViewReads>0
            &&AITravel.TryGetObservedTile(T(2,0),out var mixIn)&&mixIn.Why==AIMapWhy.Wall&&mixIn.Tileset==2
            &&AITravel.TryGetObservedTile(T(6,0),out var mixOov)&&mixOov.Why==AIMapWhy.Wall&&mixOov.Tileset==1;
        Check(mixOk,$"forced ObserveView updates in-view replaced wall and preserves out-of-view wall memory (inViewReads={mixInViewReads}, oovReads={mixOovReads})");

        // ImmuneWall ('I') + tileset save/reload roundtrip, walkable immune floor preservation, and immunity-lifted transition with MapRev++
        Reset("immune-wall-roundtrip",3);
        AIPlayerSpikeMod.WorldId="immworld";
        AITileReader.Open.Add(T(0,0));
        AITileReader.Open.Add(T(1,0));
        AITileReader.ImmuneTiles.Add(T(1,0)); // protected walkable floor
        AITileReader.WallTilesets[T(2,0)]=12;
        AITileReader.ImmuneTiles.Add(T(2,0)); // protected wall with tileset 12
        AIBody.Position=new float3(0,0,0);
        AITravel.ObserveView(world,player,true);
        bool immObsOk=AITravel.TryGetObservedTile(T(1,0),out var immFloor)&&immFloor.State==AITravel.MapWalk&&immFloor.Why==AIMapWhy.Walk
            &&AITravel.TryGetObservedTile(T(2,0),out var immWall)&&immWall.State==AITravel.MapBlocked&&immWall.Why==AIMapWhy.ImmuneWall&&immWall.Tileset==12;
        AITravel.SaveNow();
        AIAgent.Cur=new AIAgent("immune-wall-roundtrip");
        bool immReloadOk=AITravel.TryGetObservedTile(T(1,0),out var immFloor2)&&immFloor2.State==AITravel.MapWalk&&immFloor2.Why==AIMapWhy.Walk
            &&AITravel.TryGetObservedTile(T(2,0),out var immWall2)&&immWall2.State==AITravel.MapBlocked&&immWall2.Why==AIMapWhy.ImmuneWall&&immWall2.Tileset==12;
        int immRevBefore=AITravel.MapRev;
        AITileReader.ImmuneTiles.Remove(T(2,0));
        AITravel.ObserveView(world,player,true);
        bool immLiftedOk=AITravel.MapRev>immRevBefore
            &&AITravel.TryGetObservedTile(T(2,0),out var immWallLifted)&&immWallLifted.State==AITravel.MapBlocked&&immWallLifted.Why==AIMapWhy.Wall&&immWallLifted.Tileset==12;
        Check(immObsOk&&immReloadOk&&immLiftedOk,$"ImmuneWall('I')+tileset persists across save/reload, protected floor stays Walk, and immunity lift restores Wall+MapRev (obs={immObsOk}, reload={immReloadOk}, lifted={immLiftedOk})");

        SkillCarryTests.Run(Check);

        // P3B-1: SaveIntervalSecs=60f, ExitDirty move-end gating, NoteExitTaken 0-step preservation (Kind!=Cut), superseded-write ExitPendingSeq handoff, sync/async failure ResetGen guard
        {
            Reset("p3b1-save", 2);
            AIPlayerSpikeMod.WorldId = "p3b1w";
            AITileReader.Open.Add(T(0, 0));
            AITileReader.Open.Add(T(1, 0));
            AITileReader.WallTilesets[T(2, 0)] = 7;
            AIRecords.Writer.InterceptReplace = null;
            AIRecords.Writer.DeferDone = false;
            Check(AITravel.SaveIntervalSecs == 60f, "P3B-1a0: SaveIntervalSecs constant is 60f");
            int baseCalls = AIRecords.Writer.ReplaceCalls;
            // Ensure initializes NextSave = now + 60f; first tile observe does NOT immediately write
            AITravel.ObserveView(world, player, true);
            Check(AIRecords.Writer.ReplaceCalls == baseCalls, "P3B-1a: initial ObserveView within 60s does not immediately write travel-memory.json");
            // Tile-only SaveAtMoveEnd within 60s is skipped
            Time.realtimeSinceStartup += 10f;
            AITravel.SaveAtMoveEnd();
            Check(AIRecords.Writer.ReplaceCalls == baseCalls, "P3B-1b: tile-only SaveAtMoveEnd within 60s is skipped");
            // Seed an exit with a real prior outcome (Kind = DeadEnd != Cut), then revisit and 0-step abort (hits NoteExitResult early-return!)
            AITravel.NoteExitTaken(C(1, 0), 0);
            AITravel.NoteExitResult(C(1, 0), 0, "막다른 길", ExitOutcome.DeadEnd, 5, aborted: false);
            AITravel.SaveAtMoveEnd();
            int afterSeed = AIRecords.Writer.ReplaceCalls;
            var seedExits = AITravel.ExitsNow(out int seedSeq);
            AITravel.NoteExitTaken(C(1, 0), 0);
            AITravel.NoteExitResult(C(1, 0), 0, "결과 전에 다른 행동으로 바꿈", ExitOutcome.Aborted, 0, aborted: true);
            AITravel.SaveAtMoveEnd();
            bool saved0Step = AIRecords.Writer.ReplaceCalls == afterSeed + 1;
            // Reload from disk to verify Visits++, Seq++, and prior DeadEnd preserved
            AIAgent.Cur = new AIAgent("p3b1-save");
            AITravel.Known(T(0, 0));
            var reloaded = AITravel.ExitsNow(out int reloadSeq);
            bool visitPreserved = reloaded.Count == 1 && reloaded[0].visits == 2 && reloadSeq > seedSeq && reloaded[0].outcome == "막다른 길";
            Check(saved0Step && visitPreserved, "P3B-1c: NoteExitTaken sets ExitDirty so 0-step abort on existing DeadEnd exit persists Visits++/Seq++ while keeping DeadEnd");
            // Second immediate SaveAtMoveEnd does not write again
            int afterReload = AIRecords.Writer.ReplaceCalls;
            AITravel.SaveAtMoveEnd();
            Check(AIRecords.Writer.ReplaceCalls == afterReload, "P3B-1d: repeated SaveAtMoveEnd writes nothing once ExitDirty/Dirty cleared");
            // 60s boundary: 59s elapsed -> no save, +2s (61s) -> saves
            AITileReader.Open.Add(T(-1, 0));
            Time.realtimeSinceStartup += 59f;
            AITravel.ObserveView(world, player, true);
            bool notAt59 = AIRecords.Writer.ReplaceCalls == afterReload;
            Time.realtimeSinceStartup += 2f;
            AITravel.ObserveView(world, player, true);
            bool savedAt61 = AIRecords.Writer.ReplaceCalls == afterReload + 1;
            Check(notAt59 && savedAt61, "P3B-1e: ObserveView enforces 60s boundary (no save at +59s, saves at +61s)");
            // Async failure callback restores ExitDirty when ResetGen matches
            Action<string> capturedFail = null;
            string capturedPath = null;
            AIRecords.Writer.InterceptReplace = (p, fn, fail) => { capturedPath = p; capturedFail = fail; fn(); return true; };
            AITravel.NoteExitTaken(C(1, 0), 0);
            AITravel.SaveAtMoveEnd();
            int afterFailPost = AIRecords.Writer.ReplaceCalls;
            AIRecords.Writer.InterceptReplace = null;
            capturedFail(capturedPath);
            AITravel.SaveAtMoveEnd();
            Check(AIRecords.Writer.ReplaceCalls == afterFailPost + 1, "P3B-1f: async failure callback restores ExitDirty+Dirty for same ResetGen");
            // Stale async failure callback after world switch (A -> B -> A) must NOT re-dirty new ResetGen
            AIRecords.Writer.InterceptReplace = (p, fn, fail) => { capturedPath = p; capturedFail = fail; fn(); return true; };
            AITravel.NoteExitTaken(C(1, 0), 0);
            AITravel.SaveAtMoveEnd();
            AIRecords.Writer.InterceptReplace = null;
            AIPlayerSpikeMod.WorldId = "p3b1w-other"; AITravel.Known(T(0, 0));
            AIPlayerSpikeMod.WorldId = "p3b1w"; AITravel.Known(T(0, 0));
            int beforeStale = AIRecords.Writer.ReplaceCalls;
            capturedFail(capturedPath);
            AITravel.SaveAtMoveEnd();
            Check(AIRecords.Writer.ReplaceCalls == beforeStale, "P3B-1g: stale async failure callback with old ResetGen does not dirty reloaded state");
            // Sync catch restores ExitDirty when Writer.Replace throws
            AIRecords.Writer.InterceptReplace = (p, fn, fail) => throw new InvalidOperationException("injected sync fail");
            AITravel.NoteExitTaken(C(1, 0), 0);
            try { AITravel.SaveAtMoveEnd(); } catch { }
            AIRecords.Writer.InterceptReplace = null;
            int beforeRetry = AIRecords.Writer.ReplaceCalls;
            AITravel.SaveAtMoveEnd();
            Check(AIRecords.Writer.ReplaceCalls == beforeRetry + 1, "P3B-1h: sync catch restores ExitDirty+Dirty for immediate retry");
            // SaveNow always saves tile-only dirty within 60s
            AITileReader.Open.Add(T(0, 1));
            AITravel.ObserveView(world, player, true);
            int beforeNow = AIRecords.Writer.ReplaceCalls;
            AITravel.SaveNow();
            Check(AIRecords.Writer.ReplaceCalls == beforeNow + 1, "P3B-1i: SaveNow persists tile-only changes immediately within 60s");
            // P3B-C2: queued exit save A (not yet done) superseded by tile-only save B; if B fails, ExitDirty is still restored for immediate next SaveAtMoveEnd
            Action<string> failB = null;
            string pathB = null;
            AIRecords.Writer.DeferDone = true;
            AIRecords.Writer.InterceptReplace = (p, fn, fail) => { pathB = p; failB = fail; fn(); return true; };
            AITravel.NoteExitTaken(C(1, 0), 0);
            AITravel.SaveAtMoveEnd(); // Save A (ExitDirty=true, pending in queue)
            // Supersede A with tile-only Save B while A is not done (ObserveView after 61s)
            AITileReader.Open.Add(T(0, -1));
            Time.realtimeSinceStartup += 61f;
            AITravel.ObserveView(world, player, true); // Save B (ExitDirty=false, inherits ExitPendingSeq from A)
            AIRecords.Writer.InterceptReplace = null;
            AIRecords.Writer.DeferDone = false;
            AIRecords.Writer.MarkAllDone();
            failB(pathB); // B fails asynchronously (A's callback was dropped by writer superseding)
            int beforeSupersededRetry = AIRecords.Writer.ReplaceCalls;
            Time.realtimeSinceStartup += 5f; // Still well inside 60s NextSave
            AITravel.SaveAtMoveEnd();
            Check(AIRecords.Writer.ReplaceCalls == beforeSupersededRetry + 1, "P3B-1j: superseded exit save A -> tile save B failure still restores ExitDirty for immediate SaveAtMoveEnd retry");
        }

        Console.WriteLine($"Travel production checks: {checks-failures}/{checks}");Environment.ExitCode=failures;
    }
}
