// Supplies healing choices before hunger food and chest supplies.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Networking;

public static partial class AIBrain
{
    private sealed partial class CandBuild
    {
        public void Healing()
        {
            if (o.health < o.maxHealth)
            {
                var runningFx = AIItems.RunningConditions(server, player);   // 사실 수정 2026-11-09: the game's running food effect, else the old "ate N s ago"
                foreach (var hi in AIItems.HealingInInventory(server, player))
                {
                    string k = $"eat:{hi.id}";
                    if (k == curKey) continue;
                    lCombat.Add(new AICandidate { kind = "eat", key = k, itemId = hi.id, itemVariation = hi.variation, combatHeal = true, healOverTime = AIItems.HealOverTime(server, hi.id, hi.variation),
                        desc = $"먹기 — {hi.id}({hi.info}), 가방에 {hi.count}개. 손에 들고 먹는 데 약 0.5~1초, 그동안 공격 안 함. 내 체력 {o.health}/{o.maxHealth}.",
                        // FINAL2: the running effect is the last sentence (after ChoiceTails' health / enemy facts)
                        factTail = AIItems.RunningTail(server, player, hi.id, hi.variation, runningFx) is string rt && rt != "" ? rt : AIVitals.AteRecently(hi.id, Time.realtimeSinceStartup, out float ago) && ago < 25f ? $" 같은 것을 {ago:F0}초 전에 먹었음(효과가 아직 이어지는 중일 수 있고, 겹쳐지는지는 모름)." : "" });
                }
            }
        }

        public void Food()
        {
            // Hunger food / own-chest supplies remain choices with no goal and during combat too.
            lLife = new List<AICandidate>();
            try { lLife = AIFood.Candidates(server, player, o, curKey, lCombat); } catch (Exception e) { AIPlayerSpikeMod.LogError("brain: food candidates failed", e); }
            // hungry with no food in the bag (먹거리 자급): visible food sources are offered below (break / pick up)
            foodNeed = false;
            { try { foodNeed = AIFood.NeedsFood(server, player, o); } catch (Exception e) { AIPlayerSpikeMod.LogError("brain: food need failed", e); } }
            S._foodNeedNow = foodNeed;   // review 고칠 것-3
        }
    }
}
