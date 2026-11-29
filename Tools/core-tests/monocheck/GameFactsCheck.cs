// 정보추출 자료 층 (연결-설계.md 3.3) on the game's runtime: the generated payload unpacks (GZip + base64 on Unity's Mono)
// and the five example lookups give the extraction's values. Run by monocheck.sh from MonoCheck.cs.
using System;
static class GameFactsCheck {
  public static int Run(){
    int fail=0; void Check(bool ok,string w){ Console.WriteLine((ok?"  [OK] ":"  [FAIL] ")+w); if(!ok) fail++; }
    bool Near(float? v,float want){ return v.HasValue&&Math.Abs(v.Value-want)<0.0005f; }
    GameFactsAttack Attack(int id,string kind){ return AIGameFacts.Monster(id,0,out var m)==GameFactsHit.Found?m.attacks.Find(a=>a.kind==kind):null; }
    AIGameFacts.Warm();
    Check(AIGameFacts.LoadError==null&&AIGameFacts.InputHash==AIGameFactsData.InputHash&&AIGameFacts.MonsterCount>300&&AIGameFacts.ConditionCount==375, "game facts unpack on this runtime ("+(AIGameFacts.LoadError??"ok")+", monsters "+AIGameFacts.MonsterCount+")");
    var a=Attack(3000,"jump"); Check(a!=null&&a.damage==19&&Near(a.tell,0.55f)&&Near(a.rangeMax,1.7321f)&&a.hitAt==null, "3000 Orange Slime jump 19, tell 0.55, range 1.7321");
    a=Attack(3009,"charge"); Check(a!=null&&a.damage==26&&Near(a.tell,1f)&&a.rangeUnlimited==true&&a.rangeMax==null&&Near(a.chargeSpeedMultiplier,8f), "3009 Shrooman charge 26, tell 1, no distance limit");
    a=Attack(3050,"melee"); Check(a!=null&&a.damage==102&&Near(a.tell,0.35f)&&Near(a.hitAt,0.05f)&&Near(a.cooldownMin,1f)&&Near(a.cooldownMax,3f)&&Near(a.rangeMax,1.5f)&&a.difficulty==GameFactsDifficulty.Scaled, "3050 Caveling melee 102, tell 0.35, hit at 0.05, cooldown 1-3, range 1.5");
    a=Attack(3061,"range"); Check(a!=null&&a.damage==48&&Near(a.tell,0.5f)&&Near(a.rangeMin,0f)&&Near(a.rangeMax,15f)&&a.projectileId==9242&&a.disabled==false, "3061 Caveling Skirmisher range 48, range 0-15, projectile 9242");
    a=Attack(3180,"charge"); Check(a!=null&&a.damage==58&&Near(a.tell,0.5f)&&Near(a.hitRadius,0.75f)&&Near(a.chargeSpeedMultiplier,12f), "3180 Shrooman Brute charge 58, tell 0.5, radius 0.75");
    Check(AIGameFacts.Monster(3001,1,out var dup,out int n)==GameFactsHit.Ambiguous&&dup==null&&n==4, "3001:1 is ambiguous (4 sources), no values");
    Check(AIGameFacts.Condition(2,out var c)&&c.ko=="슬라임으로 인해 이동 속도 {0}%"&&c.unit==GameFactsUnit.Permille, "condition 2: Korean frame (UTF-8) and unit");
    Check(AIGameFacts.StepEffects(132,6,out var e)&&e.Count==2&&e[1].value==12f, "acid slime ground: two effects, AcidDamage 12");
    Check(AIGameFacts.Name(3050,0,out string ko)&&ko=="동굴인", "name 3050: 동굴인");
    Check(AIGameFacts.TryLoad("AAAA",out int none)!=null&&none==0, "a payload that does not unpack is an error");
    return fail;
  }
}
