using Unity.Entities;using Unity.Mathematics;
namespace Pug.UnityExtensions{} namespace PugTilemap{} namespace Unity.Collections{} namespace Unity.Transforms{public struct LocalTransform{public float3 Position;}}
namespace PlayerEquipment{public struct EquipmentSlotCD{public bool atMaxWindup;public float currentWindup;public int currentWindupTier;}}
public struct HealthCD{public int health,maxHealth;}public struct Disabled{}public struct EntityDestroyedCD{}
public enum SkillEnd{None,Killed,Stuck}
public static class AITargetEnd{public static SkillEnd How(EntityManager em,Entity e,int hp,out string why){why="fixture";return SkillEnd.None;}}
public sealed class AIHandLease{public AIHandLease(World w,Entity p,int s,bool m){}public string Check(World w,Entity p,out bool ready){ready=true;return null;}}
public static class AIVitals{public static bool Stats;public static bool Hurt;public static bool HurtRecently(float seconds,float now)=>Hurt;public static ObjectID HitKey(ObjectID id,bool broken)=>id;public static void RecordHit(ObjectID id,int amount,float time){}public static bool HitStats(ObjectID id,out float per,out float sec){per=Stats?5:0;sec=Stats?0.5f:0;return Stats;}}
// the "continue" text of repeated path failures is Core (core-tests CE); here only which text the skill picks
// the reach types and the two hit-reach rules AIFirstStrike.MayHaveHurt reads (Core/AIBaseGuard; core-tests FirstStrikeTests checks the real ones)
public enum ReachKind{Open,Door,Unseen,None}[System.Flags]public enum EnemyMove{Walk=0,Fly=1,Ranged=2,Jump=4}
public struct EnemyReach{public ReachKind kind;public bool touch,flyReach,breaker;public EnemyMove move;}
public static class AIBaseGuard{public const float HurtSeconds=1.5f;public const float HitReach=1.5f;public static bool HitsAcross(EnemyReach r)=>r.touch||r.breaker||(r.move&EnemyMove.Ranged)!=0;public static string AttackStuckText(string id,int hp,int max,float dist,int fails,float secs,int hpStart)=>$"STUCK fails={fails}";}
public enum NavStatus{Moving,Arrived,Failed}
public class AINavigator{public bool HoldsDoor;public int StuckCount,Replans;public string Mode="fixture",FailReason="fixture";public SkillEnd FailCode;public void Start(World w,Entity p,int2 t,float range,float now,Entity target){}public void Retarget(World w,int2 t,float now){}public void Dispose(){}public void Dispose(World w){}public static NavStatus Next=NavStatus.Moving;public static float2 NextMove;public NavStatus Tick(World w,Entity p,float now,out float2 move){move=NextMove;return Next;}}
public static class AIEdge{public static bool EnemyTargetsMe=true;public static bool TargetsMe(World w,Entity e,Entity p)=>EnemyTargetsMe;public static MateTarget Mate=MateTarget.None;public static MateTarget TargetsMate(World w,Entity e,Entity p)=>Mate;public static int2 EnemyTile(World w,float3 p)=>new int2((int)p.x,(int)p.z);public static EnemyReach ReachOf(World w,Entity p,int2 t,ObjectID id,Entity e)=>new EnemyReach{touch=true};public static bool DirectStepOk(World w,float3 p,float2 f)=>true;}
public static class AIDoorPass{public static bool SwingNow(float a,float b,bool touch,bool held,bool noWait)=>true;public static (float x,float y) SkillMove(float x,float y,System.Func<bool> allowed,float a,float b)=>(x,y);}
