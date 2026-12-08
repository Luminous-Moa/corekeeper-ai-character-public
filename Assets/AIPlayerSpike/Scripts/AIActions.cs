// AIActions — per candidate kind, the skill a chosen candidate starts (Make) and why an answer for it is no longer
// valid (Stale) (refactor S5, from the two switches of AIBrain.Apply and AIBrain.StaleReason; same branches and
// sentences). A new kind adds one entry here. Make reads the settings when it is called, not when the table is built.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public sealed class AIAction
{
    public Func<AICandidate, AISkill> Make;                  // null: starts no skill ("continue")
    public Func<World, Entity, AICandidate, string> Stale;   // null: nothing of its own to check
}

public static class AIActions
{
    private static readonly Dictionary<string, AIAction> Kinds = new Dictionary<string, AIAction>
    {
        ["mine"] = new AIAction { Make = c => new MineSkill(c.tile, false), Stale = MineStale },
        ["attack"] = new AIAction { Make = c => new AttackSkill(c.entity) { SecondaryUse = c.actionMode == "secondary" || c.actionMode == "summon", IndividualSummon = c.actionMode == "summon" }, Stale = AttackStale },
        ["attacknow"] = new AIAction { Make = c => new AttackSkill(c.entity) { NoDoorWait = true, SecondaryUse = c.actionMode == "secondary" || c.actionMode == "summon", IndividualSummon = c.actionMode == "summon" }, Stale = AttackStale },   // 재검수 R2b: hit now, the door left open
        ["pickup"] = new AIAction { Make = c => new GotoSkill(c.tile, "아이템"), Stale = PickupStale },
        ["explore"] = new AIAction { Make = c => AITravel.Make(c), Stale = (w, p, c) => AITravel.Stale(w, p, c) },
        ["travel"] = new AIAction { Make = c => AITravel.Make(c), Stale = (w, p, c) => AITravel.Stale(w, p, c) },
        ["travel_turn"] = new AIAction { Stale = (w, p, c) => AITravel.Stale(w, p, c) },
        ["gather_group"] = new AIAction { Make = c => AIGathering.Make(c), Stale = (w, p, c) => AIGathering.Stale(w, p, c) },
        ["follow"] = new AIAction { Make = c => new FollowSkill(c.entity, string.IsNullOrEmpty(c.targetLabel) ? "호스트" : c.targetLabel, c.offScreen, c.lastKnown) },   // N2: off screen
        ["wait"] = new AIAction { Make = c => c.entity != Unity.Entities.Entity.Null ? (AISkill)new HostWatchSkill(c.entity) : new WaitSkill(AIBrain.Settings().waitSeconds) },   // D11: by the host under a follow goal
        // 사용자 플레이 2 (쓰러짐 2·3): under a gather step every dig refuses a route
        // through an explosive wall at its start and at each replan, as the exploration's digs do — on
        // purpose also the walks to a chest / station / stand and the dig out of a search (refused, not killed); 검수 1 S1: not a
        // dig toward an enemy (the combat's, the only dig with an entity: AIBrain.Candidates.Combat)
        ["dig"] = new AIAction { Make = c => new TunnelSkill(c.tile, c.digWall, c.digOpenEnough, c.targetLabel) { CloseWall = c.digFillOnly ? TunnelSkill.WallsClosed : null, EdgeOk = c.digEdgeOk, CombatDig = c.digCombat, CombatTarget = c.digCombat ? c.entity : Entity.Null, Arrive = c.digArrive, AvoidExplosive = c.digAvoidExplosive, WalkOnly = c.digWalkOnly, NoExplosive = c.exploreDig != 0 || AIBrain.GatherScriptGoal && c.entity == Entity.Null }, Stale = DigStale },
        // 폭발 벽 2차 C5: the gather script's R6x (never offered to the decision model): one swing at the way's explosive wall
        ["detonate"] = new AIAction { Make = c => new DetonateSkill(c.tile), Stale = (w, p, c) => AIDetonate.ScriptStale(w, c) },
        ["eat"] = new AIAction { Make = c => new EatSkill(c.itemId, c.itemVariation), Stale = EatStale },
        ["craft"] = new AIAction { Make = c => AICraft.Make(c), Stale = (w, p, c) => AICraft.Stale(w, p, c) },
        ["maintain"] = new AIAction { Make = c => AIMaintenance.Make(c), Stale = (w, p, c) => AIMaintenance.Stale(w, p, c) },
        ["break"] = new AIAction { Make = c => new BreakSkill(c.entity) },
        ["grave"] = new AIAction { Make = c => c.key != null && c.key.StartsWith(AIGrave.GroundKeyHead, StringComparison.Ordinal) ? (AISkill)new GroundWaitSkill(c.key) : new BreakSkill(c.entity, true), Stale = (w, p, c) => AIGrave.Stale(w, p, c) },   // 여러 번 회수 (A안): the visit to ground-left items is a "grave" row too (the move rules' arrival rule takes it)   // 실기 D9: open the own grave (walk, swing)
        ["place"] = new AIAction { Make = c => c.placeAt ? new PlaceSkill(c.itemId, c.tile, false, c.placeStand, c.placeStandOnly) { PlanSlot = c.placePlanSlot, DebtFill = c.placeDebtFill, Key = c.key.EndsWith(":out") ? c.key : $"place:{c.itemId}@{c.tile.x},{c.tile.y}" } : new PlaceSkill(c.itemId), Stale = PlaceStale },   // user decision A: the outside door option keeps its key
        // 코어-안전지대 단계 2: the base edge (AIEdge.cs)
        ["edgefill"] = new AIAction { Make = c => new EdgeFillSkill(c.edgeGap, c.tiles, null, c.key.EndsWith(":out")) },   // user decision A: ":out" closes from outside
        ["doorpass"] = new AIAction { Make = c => new DoorPassSkill(c.tile) },   // test command / not offered now (walking passes own doors)
        ["doorclose"] = new AIAction { Make = c => new DoorCloseSkill(c.tile) },
        // 코어-안전지대 단계 3: keeping the base (AIEdge.Guard.cs)
        ["edgerepair"] = new AIAction { Make = c => new EdgeFillSkill(c.edgeGap, c.tiles, c.group ?? c.tiles, c.key.EndsWith(":out")) },
        ["edgepickup"] = new AIAction { Make = c => new PickupSkill(c.tile, float.IsNaN(c.dest.x) ? (int2?)null : new int2((int)c.dest.x, (int)c.dest.y), c.pickupStandOnly ? c.pickupStand : (int2?)null, c.pickupStandOnly) },
        ["edgemat"] = new AIAction { Make = c => new MineSkill(c.tile, false), Stale = MineStale },   // running, its key is mine:x,y (GuardCandidates leaves it out then)
        ["basemove"] = new AIAction { Make = c => new BaseMoveSkill(c.key.Substring("basemove:".Length)) },   // 기지 설계 ②단계 N9: one move of the base design (AIBaseTidyRun)
        ["basedig"] = new AIAction { Make = c => new BaseDigSkill(c.key.Substring("basedig:".Length)) },   // 기지 넓히기 W2: one turn of the widen dig job (AIBaseWidenRun)
        ["groundfix"] = new AIAction { Make = c => AIFarmGroundFixRun.Make(c) },   // the hoe step's ground fix of one farm plan tile (AIFarmGroundFixRun.Offer)
        ["store"] = new AIAction { Make = c => new StoreSkill(c.entity, c.itemId) },
        ["inventory"] = new AIAction { Make = c => new InventorySkill(c.inventory), Stale = (w, p, c) => AIInventory.Stale(w, p, c.inventory) },
        ["placetiles"] = new AIAction { Make = c => new PlaceTilesSkill(c.itemId, c.tiles) },   // 제작대-놓기 §2.11: a place goal's rect / line
        ["take"] = new AIAction { Make = c => new TakeSkill(c.entity, c.itemId, c.itemCount) },
        ["farm"] = new AIAction { Make = c => AIFarm.Make(c), Stale = (w, p, c) => AIFarm.Stale(w, p, c) },
        ["cook"] = new AIAction { Make = c => AICook.Make(c), Stale = (w, p, c) => AICook.Stale(w, p, c) },
        ["cookwait"] = new AIAction { Make = c => new WaitSkill(c.waitSeconds) { Key = c.key }, Stale = (w, p, c) => AICook.Stale(w, p, c) },
        ["farmwait"] = new AIAction { Make = c => new WaitSkill(c.waitSeconds) { Key = c.key }, Stale = (w, p, c) => AIFarm.WaitStale(w, p, c) },   // farmdefect 1: beside the field until the next crop is ripe
        ["smelt"] = new AIAction { Make = c => AISmelt.Make(c), Stale = (w, p, c) => AISmelt.Stale(w, p, c) },   // 2026-11-08 자동 가공
        ["smeltwait"] = new AIAction { Make = c => AISmelt.Make(c), Stale = (w, p, c) => AISmelt.Stale(w, p, c) },
        ["sleep"] = new AIAction { Make = c => AIBed.Make(c), Stale = (w, p, c) => AIBed.Stale(w, p, c) },   // 2026-11-08 gap M2: a bed from the life tree
        ["root"] = new AIAction { Make = c => new RootSkill(c.tile) },
        ["away"] = new AIAction { Make = c => c.key == KeepAwaySkill.FarKey ? new KeepAwaySkill(KeepAwaySkill.FarDist, KeepAwaySkill.FarSeconds, c.tile) { Key = KeepAwaySkill.FarKey } : new KeepAwaySkill(5f, 3f, c.tile), Stale = AwayStale },   // 전투-근접결함 F1: the option's tile; the far one at low health
        ["retreat"] = new AIAction { Make = c => new RetreatSkill(c.tile, string.IsNullOrEmpty(c.targetLabel) ? "코어 스폰 자리" : c.targetLabel, c.retreatInside, c.retreatRoute) },   // 단계 3: retreatInside = the point is inside the base
        // combat stage 2: the short close-fight actions (AIShortSkills; applied at once, AIRunGate)
        ["step"] = new AIAction { Make = c => new StepSkill(c.key, c.dest, c.targetLabel, c.entity, c.obsAt) },
        ["hit"] = new AIAction { Make = c => new HitOnceSkill(c.entity), Stale = AttackStale },
        ["approach"] = new AIAction { Make = c => new ApproachSkill(c.entity, c.dest), Stale = AttackStale },
        ["hold"] = new AIAction { Make = c => new HoldSkill() },
        ["combo"] = new AIAction { Make = MakeCombo, Stale = AttackStale },
        // 전투 선택지정비 (2026-11-09): hit-and-move, open-ended moves and wielding a weapon in combat mode (AIFightSkill.cs)
        ["fight"] = new AIAction { Make = c => AICombatMode.ParseFight(c.key, out _, out FightMode m) ? new FightSkill(c.entity, m) { Label = c.targetLabel } : null, Stale = AttackStale },
        ["move"] = new AIAction { Make = c => AICombatMode.ParseMove(c.key, out MoveDir d) ? new MoveDirSkill(d, c.entity) : null },
        ["wield"] = new AIAction { Make = c => new InventorySkill(c.inventory), Stale = (w, p, c) => AIInventory.Stale(w, p, c.inventory) },
        ["continue"] = new AIAction { Stale = ContinueStale },
    };

    // Composite actions (user decision 2026-11-05): the stages the option named, with its end point and target.
    private static AISkill MakeCombo(AICandidate c)
    {
        switch (c.combo)
        {
            case "hit-move": return new ComboSkill(c.key, c.targetLabel, new HitOnceSkill(c.entity, ComboHitEnd), new StepSkill(c.key + "#2", c.dest, c.targetLabel, c.entity, c.obsAt));
            case "approach-hit": return new ComboSkill(c.key, c.targetLabel, new ApproachSkill(c.entity, c.dest), new HitOnceSkill(c.entity));
            default: return new ComboSkill(c.key, c.targetLabel, new StepSkill(c.key + "#1", c.dest, c.targetLabel, c.entity, c.obsAt), new HitOnceSkill(c.entity));
        }
    }
    public const float ComboHitEnd = 0.12f;   // hit then move: the move starts this long after the swing started (the hit lands ~0.07 s)

    private static AIAction Of(AICandidate c) => c.kind != null && Kinds.TryGetValue(c.kind, out var a) ? a : null;

    // the skill the candidate starts (null: none, as for "continue" or an unknown kind)
    public static AISkill Make(AICandidate c) { var a = Of(c); return a?.Make == null ? null : a.Make(c); }

    // why an answer that chose c is stale now (null: still valid)
    public static string Stale(World server, Entity player, AICandidate c)
    {
        string expeditionStale = AIExpedition.Stale(c);
        if (expeditionStale != null) return expeditionStale;
        if (c.expeditionNav != null) return null;
        if (c.kind == "expedition_resume") return c.resume == null ? "재개 대상이 없음" : Stale(server, player, c.resume);
        string gatheringLimit = AIGathering.LimitReason(server, player, c);
        if (gatheringLimit != null) return gatheringLimit;
        string lifeStale = AILife.Stale(server, player, c);
        if (lifeStale != null) return lifeStale;
        if (c.kind == "life_nav") return null;
        if (c.inventoryMenu != null)
        {
            if (AILife.BlocksInventoryView(server, player)) return "생활 목록이 열려 있어 가방 선택을 다시 조회해야 함";
            string menuStale = AIInventoryMenu.Stale(server, player, c);
            if (menuStale != null) return menuStale;
            if (c.kind == "inventory_menu") return null;
        }
        else if (c.kind == "inventory_menu") return "가방 메뉴 선택 토큰이 없음";
        if (c.kind == "stop_action")
        {
            var current = AIBody.Current;
            bool running = current != null && current.Status == SkillStatus.Running;
            if (c.run == 0) return running ? "중단 관측 뒤 새 실행이 시작됨" : null;
            return AIRunGate.ContinueStale(c.run, running, current?.Run ?? 0, "", current?.Key ?? "");
        }
        var a = Of(c);
        return a?.Stale == null ? null : a.Stale(server, player, c);
    }

    private static string MineStale(World server, Entity player, AICandidate c)
    {
        var tr = new AITileReader(server);
        if (!tr.HasWall(c.tile, out var wall, out _, out _)) return "대상 벽이 이미 없음";
        if (AIWallData.TryGet(server, wall.tileset, out _, out _, out ObjectID obj) && AIWayLayer.PlacedWallCloser(server, player)(c.tile, obj))
            return "기지 안 놓인 벽으로 분류되어 채집 불가";
        if (AIEdge.IsProtectedWall(c.tile)) return "공용 기지 둘레·문 옆 벽이라 채집 불가";
        return null;
    }

    // a place option on a tile: the tile can no longer take it (filled, a wall, the AI on it, ...)
    private static string PlaceStale(World server, Entity player, AICandidate c)
    {
        if (!c.placeAt) return null;
        if (!AIPlaceSpot.ForTile(server, player, c.itemId, c.tile, false, null, c.placeStand, out _, out string why))
        {
            if (c.placeDebtFill) AIBrain.DigFillDebtStale(c.tile, why);
            return why;
        }
        return null;
    }

    private static string AttackStale(World server, Entity player, AICandidate c)
    {
        var em = server.EntityManager;
        if (!em.Exists(c.entity) || !em.HasComponent<HealthCD>(c.entity) || em.GetComponentData<HealthCD>(c.entity).health <= 0) return "대상 적이 없음";
        var p = em.GetComponentData<LocalTransform>(c.entity).Position;
        if (!AIVision.CanSee(AIBody.Pos(server, player), p.xz)) return "대상 적이 안 보임";
        return null;
    }

    private static string PickupStale(World server, Entity player, AICandidate c)
    {
        var o = AIObservation.Take(server, player, false);
        bool still = false;
        foreach (var i in o.items) if (math.distance(i.pos.xz, (float2)c.tile) < 1.2f) still = true;
        if (!still) return "아이템이 이미 없음";
        return null;
    }

    private static string AwayStale(World server, Entity player, AICandidate c)
    {
        if (!KeepAwaySkill.Nearest(server, player, out float ad, out _, out _)) return "보이는 적이 없음";
        if (ad >= (c.key == KeepAwaySkill.FarKey ? KeepAwaySkill.FarDist : 5f)) return $"가장 가까운 적과 이미 {ad:F1}칸";
        return null;
    }

    private static string EatStale(World server, Entity player, AICandidate c)
    {
        AIBody.InventoryCounts(server, player).TryGetValue(c.itemId, out int have);
        if (have <= 0) return "먹을 것이 이미 없음";
        return null;
    }

    private static string ContinueStale(World server, Entity player, AICandidate c)
    {
        if (AIBody.Current == null || AIBody.Current.Status != SkillStatus.Running) return "계속할 기술이 이미 끝남";
        // "continue" means the action that ran when the request was built (its key). If another action started
        // since (a held switch applied at the motion boundary, an emergency switch), the answer is about
        // something that is no longer running: drop it and ask again with the new state, instead of letting it
        // keep the new action (ai2 swarm4 #827: keep-away "continue" kept a just-started attack running).
        if (!string.IsNullOrEmpty(c.key) && AIBody.Current.Key != c.key) return $"계속하라던 행동이 이미 바뀜({c.key}→{AIBody.Current.Key})";
        // combat stage 2: the same key, but another run of it (a new swing, a new move with the same option key) started
        // since the request was built: the answer was about the run that ended (AIRunGate)
        return AIRunGate.ContinueStale(c.run, true, AIBody.Current.Run, c.key, AIBody.Current.Key);
    }

    private static string DigStale(World server, Entity player, AICandidate c)
    {
        var em = server.EntityManager;
        // only a target in view can be checked (a remembered one out of view is checked on arrival)
        if (c.digWall && AIVision.CanSee(AIBody.Pos(server, player), c.tile))
        {
            var tr = new AITileReader(server);
            if (!tr.HasWall(c.tile, out var wall, out _, out _)) return "파 들어갈 대상 벽이 이미 없음";
            if (AIWallData.TryGet(server, wall.tileset, out _, out _, out ObjectID obj) && AIWayLayer.PlacedWallCloser(server, player)(c.tile, obj))
                return "기지 안 놓인 벽으로 분류되어 채집 불가";
            if (AIEdge.IsProtectedWall(c.tile)) return "공용 기지 둘레·문 옆 벽이라 채집 불가";
        }
        if (c.entity != Entity.Null && (!em.Exists(c.entity) || !em.HasComponent<HealthCD>(c.entity) || em.GetComponentData<HealthCD>(c.entity).health <= 0)) return "대상 적이 없음";
        if (c.digCombat && c.entity != Entity.Null && TunnelSkill.CombatOpenWayNow(server, player, c.entity)) return "대상 적까지 이미 열린 길이 있음";
        return null;
    }
}
