// AIJumpRead — 전투 전종 P2 (2026-11-22; 전투 전종 설계 개정 2, 3.4 '점프'; design-2d.md 5.1): the jump of an enemy as the combat
// script reads it every frame (AICombatSense.Read, for a kind with JumpAttackStateCD). One place for what the decision model's
// tell read (AIFightSkill: internalState 2 = air) and the probe branch's AIJumpWatch (the landing, Resolve) knew:
//   - the phase (JumpAttackStateCD.internalState while StateInfoCD.currentState is JumpAttack: 0 · 1 wind-up, 2 air, 3 landed —
//     decompiled JumpAttackStateSystem:183-276), the wind-up timer's rest on the game's timer clock
//   - the target, resolved: the game aims at the per-player PlayerGhostExtrapolated (decompiled SlimeBossJumpStateRequest:40-58,
//     MeleeAttackStateSystem:260 reads it back the same way), a big body is hit on an EntityPartCD part (its mainEntity)
//   - the landing's centre: the target's place on the frame the air starts [측정: the jump lands there, 1.6~1.9 tiles a jump]
// Read only. AIEdge.Targets reads the jump target through Resolve too (P2: a slime in its jump targets this character).
using Pug.UnityExtensions;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public static class AIJumpRead
{
    public static Entity Resolve(EntityManager em, Entity e)
    {
        try
        {
            if (e == Entity.Null || !em.Exists(e)) return e;
            if (em.HasComponent<PlayerGhostExtrapolated>(e)) { var p = em.GetComponentData<PlayerGhostExtrapolated>(e).playerGhost; if (p != Entity.Null) return p; }
            if (em.HasComponent<EntityPartCD>(e)) { var m = em.GetComponentData<EntityPartCD>(e).mainEntity; if (m != Entity.Null) return m; }
        }
        catch { }
        return e;
    }

    // One frame of a jumper into its sense entry: the phase, the wind-up's rest (-1 not read), whether its jump aims at `player`,
    // the landing's centre (set on the air's first frame; kept until the next jump), the air's and the landing's times.
    public static void Read(EntityManager em, Entity e, Entity player, float3 me, double t, float now, AICombatSense.Foe f)
    {
        var was = f.JumpPhase;
        f.JumpPhase = CombatJumpPhase.Ready; f.JumpLeft = -1f; f.JumpAimMe = false;
        if (!em.HasComponent<JumpAttackStateCD>(e) || !em.HasComponent<StateInfoCD>(e)) return;
        bool inJ = em.GetComponentData<StateInfoCD>(e).currentState == StateID.JumpAttack;
        var c = em.GetComponentData<JumpAttackStateCD>(e);
        f.JumpPhase = AICombatJump.PhaseOf(inJ, (int)c.internalState);
        var tgt = Resolve(em, c.target);
        f.JumpAimMe = inJ && tgt == player;
        if (f.JumpPhase == CombatJumpPhase.Windup && c.internalTimer.isRunning) { try { f.JumpLeft = math.max(0f, c.internalTimer.GetRemainingTime(t)); } catch { f.JumpLeft = -1f; } }
        if (f.JumpPhase == CombatJumpPhase.Air && was != CombatJumpPhase.Air)
        {
            f.JumpAirAt = now; f.JumpN++;
            float3 land;
            if (tgt == player || tgt == Entity.Null) land = me;
            else if (em.Exists(tgt) && em.HasComponent<LocalTransform>(tgt)) land = em.GetComponentData<LocalTransform>(tgt).Position;
            else land = me;
            f.JumpLand = new float2(land.x, land.z); f.JumpHasLand = true;
        }
        if (was == CombatJumpPhase.Air && f.JumpPhase != CombatJumpPhase.Air) f.JumpLandAt = now;
    }
}
