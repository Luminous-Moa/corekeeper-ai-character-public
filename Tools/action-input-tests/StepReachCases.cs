using Unity.Entities;
using Unity.Mathematics;
partial class Program
{
 // N5 (2026-11-09 재실기 t724.0-775.2, run #116 "MushroomEnemy 기준 왼쪽 뒤 한 칸"): (26.90,-17.29) -> (26.58,-16.34). The body
 // stopped at (26.85,-16.13) against the wall tiles (26,-16) and (27,-17), 0.3 tiles short, and the step ran 51 s while the
 // model chose "계속하기" 17 times. Actual StepSkill (production source) over the fixture tiles.
 static void StepReachChecks()
 {
  var w=new World();var p=new Entity{Index=1};
  AIObjects.Blocked.Clear();AIObjects.Blocked.Add(new int2(26,-16));AIObjects.Blocked.Add(new int2(27,-17));AIObjects.Blocked.Add(new int2(26,-17));
  var c=new AICandidate{kind="step",key="step:enemy65507:왼쪽 뒤:1",dest=new float2(26.58f,-16.34f),targetLabel="MushroomEnemy 기준 왼쪽 뒤 한 칸",entity=new Entity{Index=65507},obsAt=723.6f};
  AIBody.Position=new float3(26.90f,0,-17.29f);
  AISkill s=ProductionStepFactory.Make(c);Check(s.Start(w,p,724.0f),"N5 scene: the one-tile step starts");
  float t=724.0f;
  for(int i=1;i<=6;i++){t+=0.05f;AIBody.Position=new float3(26.90f-0.01f*i,0,-17.29f+0.193f*i);s.Tick(w,p,t);}   // walks up to (26.84,-16.13)
  AIBody.Position=new float3(26.85f,0,-16.13f);
  string progress="";
  while(s.Status==SkillStatus.Running&&t<730f)
  {
   t+=0.05f;s.Tick(w,p,t);
   UnityEngine.Time.realtimeSinceStartup=t;
   if(progress==""&&s.Status==SkillStatus.Running&&s.Progress(w,p).Contains("진척 없음"))progress=s.Progress(w,p);
  }
  Check(s.Status==SkillStatus.Failed&&t<726.0f,"N5: standing still with the point out of the body's reach, the step fails within 2 s, not 51 ("+(t-724f).ToString("F2")+" s, "+s.Status+")");
  Check(s.Reason.StartsWith("도착할 수 없음: 도착점 (26.6,-16.3)이 막힌 칸 (26,-16) 0.1칸")&&s.Reason.Contains("초째 진척 없음(남은 0.3칸)"),"N5: the failure says the point, the wall tile and the stall — "+s.Reason);
  Check(progress.Contains("같은 자리에서")&&progress.Contains("남은 0.3칸 쪽 막힌 칸 (26,-16)"),"N5 (2안): before the failure the continue text says the stall and the wall — "+progress);
  // a stall without a blocked tile at the point (an enemy body in the way, say) is not ended by code; its text says so
  AIObjects.Blocked.Clear();
  AIBody.Position=new float3(0,0,0);
  var open=new AICandidate{kind="step",key="step:enemy9:앞:1",dest=new float2(1,0),targetLabel="Slime 기준 앞 한 칸",entity=new Entity{Index=9},obsAt=0};
  s=ProductionStepFactory.Make(open);Check(s.Start(w,p,0),"open step starts");
  AIBody.Position=new float3(0.4f,0,0);
  for(t=0.05f;t<10f;t+=0.05f)s.Tick(w,p,t);
  UnityEngine.Time.realtimeSinceStartup=10f;
  Check(s.Status==SkillStatus.Running,"N5: a stall with the point in reach keeps running (code does not cancel the choice)");
  Check(s.Progress(w,p).Contains("같은 자리에서 9.")&&s.Progress(w,p).Contains("막힌 칸은 보이지 않음"),"N5 (2안): its continue text says how long it stood still and that no wall blocks it — "+s.Progress(w,p));
  AIBody.Position=new float3(1,0,0);s.Tick(w,p,10.05f);
  Check(s.Status==SkillStatus.Done,"N5: the same step still arrives when the body gets there");
  UnityEngine.Time.realtimeSinceStartup=0;AIBody.Position=new float3(0,0,0);
 }
}
