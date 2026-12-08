// 전투 선택지정비 (2026-11-09, agreement.md 7·9): the body side of the combat-mode options.
//  - FightSkill "fight:<enemy>:<mode>": keep using the held weapon on the target while walking a little in the enemy frame
//    (stay / back / left / right, a distance weapon: closer instead of stay). Walk and aim are separate inputs; the game slows
//    a melee swing's walk. Open-ended: it runs until the next decision replaces it (AIRunGate: applied at once), the target
//    falls or is out of view, or FightMaxSeconds with no new decision.
//  - MoveDirSkill "move:<dir>": stop attacking and walk that way (relative to the reference enemy as it moves) until the next
//    decision, a block, or MoveMaxSeconds.
//  - AIWeaponHeld: the weapon the AI has chosen to hold (AIInventory.TryChosenHand); the options follow it, the code does not
//    pick one (agreement: "근접무기 상태에선 근접무기 선택지만 … 바꿔드는 선택지를 넣어").
//  - AIEnemyTell: reads an enemy's next attack (AIAttackTell input) from its state and prefab properties (2-전조.md).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Pug.UnityExtensions;
using Pug.Properties;

// 검수 고칠 것 1: the open-ended actions end FightMaxSeconds / MoveMaxSeconds after they were last chosen (the start, or the
// running action chosen again — AIBrain.Apply calls Repicked), not after the start.
public interface IRepickable { void Repicked(float now); }

public class FightSkill : AISkill, IRepickable
{
    private readonly Entity _target;
    private readonly FightMode _mode;
    private ObjectID _id;
    private int _slot, _hpStart, _hpLast;
    private AIHandLease _hand;
    private bool _ranged;
    private float _lastSeen, _blockedSince = -1f, _lastPick;
    private readonly AIWeaponUseControl _use = new AIWeaponUseControl();
    public FightMode Mode => _mode;
    public Entity Target => _target;
    public string Label = "";
    public void Repicked(float now) { _lastPick = now; }

    public FightSkill(Entity target, FightMode mode) { _target = target; _mode = mode; Name = "치며 움직이기"; Key = AICombatMode.FightKey(target.Index, mode); }

    public override bool Start(World server, Entity player, float now)
    {
        var o = AIObservation.Take(server, player, false);
        var e = o.enemies.Find(x => x.entity == _target);
        if (e == null) { Status = SkillStatus.Failed; Reason = "정한 적이 보이지 않음"; return false; }
        _id = e.id; _hpStart = _hpLast = e.health;
        _slot = AIBody.WeaponSlotForAttack(server, player, out string tool, out string swap);
        if (!string.IsNullOrEmpty(swap)) Facts.Add(swap);
        if (_slot < 0) { Status = SkillStatus.Failed; Reason = "손에 들 무기나 빈 칸이 없음"; return false; }
        _hand = new AIHandLease(server, player, _slot, false);
        ObjectID w = Enum.TryParse(tool, out ObjectID parsed) ? parsed : ObjectID.None;
        var info = PugDatabase.GetObjectInfo(w);
        _ranged = info != null && AIHandCapabilities.IsDistanceWeapon(info.objectType.ToString());
        if (string.IsNullOrEmpty(Label)) Label = AICombatMode.FightName(_id.ToString(), _mode, _ranged);
        Name = Label;
        _lastSeen = now; _lastPick = now;
        Facts.Add($"fight {AICombatMode.ModeCode(_mode)} target={_id} {_target} d={e.dist:F1} hp={e.health}/{e.maxHealth} tool={tool} slot={_slot} ranged={_ranged}");
        return true;
    }

    private bool Alive(EntityManager em, out float3 pos, out int hp)
    {
        pos = float3.zero; hp = 0;
        if (!em.Exists(_target) || em.HasComponent<Disabled>(_target) || !em.HasComponent<HealthCD>(_target)) return false;
        if (em.HasComponent<EntityDestroyedCD>(_target) && em.IsComponentEnabled<EntityDestroyedCD>(_target)) return false;
        hp = em.GetComponentData<HealthCD>(_target).health;
        pos = em.GetComponentData<LocalTransform>(_target).Position;
        return hp > 0;
    }
    // 검수 작은 것 8: a running fight whose target is down / gone is not offered as "지금 하는 중"
    public bool TargetUp(World server) => Alive(server.EntityManager, out _, out _);

    public override string Progress(World server, Entity player)
    {
        var em = server.EntityManager;
        if (!Alive(em, out float3 tp, out int hp)) return "대상이 이미 쓰러짐";
        int max = em.HasComponent<HealthCD>(_target) ? em.GetComponentData<HealthCD>(_target).maxHealth : hp;
        float d = math.distance(AIBody.Pos(server, player).xz, tp.xz);
        return $"대상 {_id} 체력 {hp}/{max}(시작 {_hpStart}), {d:F1}칸{(_blockedSince >= 0f ? ", 그쪽은 막혀 제자리에서 침" : "")}";
    }

    public override BodyInput Tick(World server, Entity player, float now)
    {
        var em = server.EntityManager;
        float3 me = AIBody.Pos(server, player);
        if (!Alive(em, out float3 tp, out int hp))
        {
            var how = AITargetEnd.How(em, _target, _hpLast, out string gone);
            if (how == SkillEnd.Killed) return Finish(SkillStatus.Done, $"{_id} 처치 (체력 {_hpStart}→0)", SkillEnd.Killed);
            return Finish(SkillStatus.Done, $"{_id} {gone} (체력 {_hpStart}→{_hpLast}에서)");
        }
        string handChanged = _hand.Check(server, player, out bool handReady);
        if (handChanged != null) return Finish(SkillStatus.Failed, handChanged);
        if (hp != _hpLast) { if (hp < _hpLast && !_ranged) AIVitals.RecordHit(AIVitals.HitKey(AIBody.SlotItem(server, player, _slot, out bool br), br), _hpLast - hp, now); _hpLast = hp; }
        if (AIVision.CanSee(me, tp.xz)) _lastSeen = now;
        else if (now - _lastSeen > 1.5f) return Finish(SkillStatus.Failed, $"대상이 안 보임 (체력 {_hpStart}→{hp})");
        if (AICombatMode.Expired(now, _lastPick, AICombatMode.FightMaxSeconds)) return Finish(SkillStatus.Done, $"{AICombatMode.NotRepicked(AICombatMode.FightMaxSeconds)}(체력 {_hpStart}→{hp})");
        float2 face = AIBody.DirTo(me, tp.xz);
        AICombatMode.ModeVector(_mode, face.x, face.y, out float mx, out float my);
        float2 move = new float2(mx, my);
        if (math.lengthsq(move) > 1e-4f)
        {
            if (!AIEdge.DirectStepOk(server, me, move)) { if (_blockedSince < 0f) _blockedSince = now; move = float2.zero; }
            else _blockedSince = -1f;
            // melee: never walk out of reach while backing off or sidestepping (the swing would hit the air); the options
            // state the same limit — one check for both (재확인 2 R7: AICombatMode.MeleeStepOk, the options' StepWithin walks it)
            if (!_ranged && _mode != FightMode.Closer && !AICombatMode.MeleeStepOk(me.x, me.z, move.x, move.y, tp.x, tp.z, AICombatMode.KeepReach(HitOnceSkill.Reach))) move = float2.zero;
        }
        if (_ranged)
        {
            bool atMax = em.HasComponent<PlayerEquipment.EquipmentSlotCD>(player) && em.GetComponentData<PlayerEquipment.EquipmentSlotCD>(player).atMaxWindup;
            bool winding = em.HasComponent<PlayerEquipment.EquipmentSlotCD>(player) && em.GetComponentData<PlayerEquipment.EquipmentSlotCD>(player).currentWindup > 0f;
            var input = AIWeaponInput.Build(_use, face, tp.xz, _slot, AIVision.CanSee(me, tp.xz), handReady, false, atMax, winding, out _);
            input.move = move;
            return input;
        }
        return new BodyInput { face = face, move = move, slot = _slot, primary = handReady };
    }
}

public class MoveDirSkill : AISkill, IRepickable
{
    private readonly MoveDir _dir;
    private readonly Entity _ref;
    private float2 _fwd;   // toward the reference enemy at the start (used when it is gone)
    private float _blockedSince = -1f, _lastPick;
    private float2 _from;
    public MoveDir Dir => _dir;
    public Entity Reference => _ref;   // 전투-근접결함 review fix 1: the enemy its directions are taken from
    public float2 Forward => _fwd;     // ... and the last direction toward it (when it is gone from view)
    public bool Stopped => _blockedSince >= 0f;   // 검수 작은 것 8: a blocked move is not offered as "지금 하는 중"
    public void Repicked(float now) { _lastPick = now; }
    public MoveDirSkill(MoveDir dir, Entity reference) { _dir = dir; _ref = reference; Name = AICombatMode.MoveName(dir); Key = AICombatMode.MoveKey(dir); }

    private bool RefPos(EntityManager em, out float3 p)
    {
        p = float3.zero;
        if (_ref == Entity.Null || !em.Exists(_ref) || !em.HasComponent<LocalTransform>(_ref)) return false;
        p = em.GetComponentData<LocalTransform>(_ref).Position; return true;
    }

    public override bool Start(World server, Entity player, float now)
    {
        float3 me = AIBody.Pos(server, player);
        _from = me.xz; _lastPick = now;
        _fwd = RefPos(server.EntityManager, out float3 rp) ? AIBody.DirTo(me, rp.xz) : new float2(1f, 0f);
        Facts.Add($"move {AICombatMode.DirCode(_dir)} ref={_ref.Index} fwd=({_fwd.x:F2},{_fwd.y:F2})");
        return true;
    }

    public override string Progress(World server, Entity player)
        // 전투-근접결함 D2: the text is read right after a walk starts (25 of 60 readings 0~0.3 s in), so the seconds are said too —
        // "0.0칸" then means "just started", not "stuck"
        => $"시작한 지 {math.max(0f, Time.realtimeSinceStartup - StartTime):F1}초, 지금까지 {math.distance(AIBody.Pos(server, player).xz, _from):F1}칸 걸음{(_blockedSince >= 0f ? ", 막혀 멈춤" : "")}";

    public override BodyInput Tick(World server, Entity player, float now)
    {
        float3 me = AIBody.Pos(server, player);
        if (RefPos(server.EntityManager, out float3 rp) && math.distance(me.xz, rp.xz) > 0.2f) _fwd = AIBody.DirTo(me, rp.xz);
        AICombatMode.DirVector(_dir, _fwd.x, _fwd.y, out float x, out float y);
        var d = new float2(x, y);
        if (AICombatMode.Expired(now, _lastPick, AICombatMode.MoveMaxSeconds)) return Finish(SkillStatus.Done, $"{AICombatMode.NotRepicked(AICombatMode.MoveMaxSeconds)}({math.distance(me.xz, _from):F1}칸 걸음)");
        if (!AIEdge.DirectStepOk(server, me, d))
        {
            if (_blockedSince < 0f) _blockedSince = now;
            if (now - _blockedSince > 0.3f) return Finish(SkillStatus.Done, $"{AICombatMode.DirWords(_dir)} 쪽이 막혀 멈춤({math.distance(me.xz, _from):F1}칸 걸음)", SkillEnd.Stuck);
            return new BodyInput { slot = -1 };
        }
        _blockedSince = -1f;
        return new BodyInput { move = d, face = d, slot = -1 };
    }
}

// The weapon the options follow: the one the AI chose to hold (S.weapon of AIInventory), never one the code picks.
// 검수 작은 것 2: `hand` is what the hand really holds now (EquippedObjectCD), said as it is.
public static class AIWeaponHeld
{
    public struct Held { public bool chosen; public int slot; public ObjectID id; public bool ranged; public string why; public ObjectID hand; public int handSlot; public AICombatMode.HandKind handKind; }

    // 실기 결함 2026-11-10 / 재확인 4 R8 / 7-실기2분석 B1·R10: the weapon used in combat. The AI's chosen weapon (a combat wield,
    // or a bag-menu hold) wins: after eating or a tool swing the hand holds food / a pick for a moment, and the chosen weapon is
    // restored (the attack skills hold it again) — this restores the AI's choice, the code picks nothing. With no weapon
    // chosen, a working weapon in the real hand becomes the combat weapon. Called at the start of a combat build
    // (AIBrain HandWeaponFirst), before any attack fact, and by Read. `useSlot` / `kind`: the weapon in use (-1 / Other: none).
    public static void AdoptHand(World server, Entity player, out ObjectID hand, out int useSlot, out AICombatMode.HandKind kind)
    {
        hand = ObjectID.None; useSlot = -1; kind = AICombatMode.HandKind.Other;
        var em = server.EntityManager;
        try
        {
            int handSlot = -1;
            if (em.HasComponent<EquippedObjectCD>(player))
            {
                var eq = em.GetComponentData<EquippedObjectCD>(player);
                hand = eq.containedObject.objectID; handSlot = eq.equippedSlotIndex;
            }
            bool handWeapon = handSlot >= 0 && handSlot < 10 && AIInventory.Read(server, player, handSlot, out var it) && it.objectID == hand && hand != ObjectID.None
                && !PlayerController.ItemIsBroken(it.objectData) && PugDatabase.GetObjectInfo(it.objectID, it.variation) is ObjectInfo hi && AIHandCapabilities.IsWeapon(hi.objectType.ToString());
            if (handWeapon && AIShare.SortCarried(server, player, hand)) handWeapon = false;   // 상자분류정리 K7 review-k7 F2: a sort carry in the hand is not adopted as my weapon (off: never)
            for (int pass = 0; pass < 2; pass++)
            {
                if (handWeapon) { string ad = AIInventory.AdoptHandWeapon(server, player, handSlot); if (ad != null) AIPlayerSpikeMod.Log("INVENTORY: " + ad); }   // only when no weapon is chosen
                bool has = AIInventory.TryChosenHand(server, player, false, out int slot, out _, out string why);
                if (has && slot >= 0)
                {
                    useSlot = slot;
                    var info = PugDatabase.GetObjectInfo(AIBody.SlotItem(server, player, slot, out _));
                    kind = info != null && AIHandCapabilities.IsDistanceWeapon(info.objectType.ToString()) ? AICombatMode.HandKind.Ranged : AICombatMode.HandKind.Melee;
                    return;
                }
                // 검수 고칠 것 4 (c): a chosen weapon that broke or moved is forgotten; then the hand weapon may be taken
                if (has) { string fg = AIInventory.ForgetChosenWeapon(why); if (fg != null) AIPlayerSpikeMod.Log("INVENTORY: " + fg); }
                else if (why == "") return;   // 가방상자 검수 2 N-F5: no chosen weapon. V6 forgets a stale one itself (false, why set): the hand weapon next pass
                else AIPlayerSpikeMod.Log("INVENTORY: chosen weapon forgotten: " + why);
            }
        }
        catch { }
    }

    public static Held Read(World server, Entity player)
    {
        var h = new Held { slot = -1, id = ObjectID.None, why = "", hand = ObjectID.None, handSlot = -1, handKind = AICombatMode.HandKind.Other };
        AdoptHand(server, player, out h.hand, out h.handSlot, out h.handKind);
        if (h.handSlot < 0) return h;
        h.chosen = true; h.slot = h.handSlot;
        h.id = AIBody.SlotItem(server, player, h.slot, out _);
        h.ranged = h.handKind == AICombatMode.HandKind.Ranged;
        return h;
    }

    public static string HandText(Held h)
    {
        string Kind(ObjectID id) { var i = PugDatabase.GetObjectInfo(id); return i == null ? "" : AIHandCapabilities.IsDistanceWeapon(i.objectType.ToString()) ? "원거리무기" : AIHandCapabilities.IsWeapon(i.objectType.ToString()) ? "근접무기" : AIHandCapabilities.IsMiningTool(i.objectType.ToString()) ? "도구" : "무기 아님"; }
        string hand = h.hand == ObjectID.None ? "빈손" : $"{h.hand}({Kind(h.hand)})";
        string use = h.handKind == AICombatMode.HandKind.Other ? "손에 무기 없음(근접·원거리 중 들 무기를 먼저 고름)"
            : AIWeaponWords.WeaponPhrase(h.id.ToString(), h.ranged, h.id == h.hand);   // 전투-근접결함 review fix 9: the attack options' phrase
        return $"지금 손 {hand}, 공격에 쓰는 무기 {use}";
    }
    // The best working weapon of each kind in the carried slots (hotbar and bag), by the game's base damage; -1 none.
    public static void Best(World server, Entity player, out int melee, out int ranged, out bool any)
    {
        melee = ranged = -1; any = false;
        int bm = int.MinValue, br = int.MinValue;
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        for (int i = 0; i < buf.Length && i < AIInventory.MainEnd(server, player); i++)
        {
            if (buf[i].objectID == ObjectID.None) continue;
            var info = PugDatabase.GetObjectInfo(buf[i].objectID, buf[i].variation);
            if (info == null || !AIHandCapabilities.IsWeapon(info.objectType.ToString())) continue;
            if (AIShare.SortCarried(buf, buf[i].objectID)) continue;   // 상자분류정리 K7 review-k7 F2: a sort carry is no weapon to wield (off: never)
            any = true;
            if (PlayerController.ItemIsBroken(buf[i].objectData)) continue;
            int dmg = AIVitals.WeaponData(server, buf[i].objectID, out int d, out _, buf[i].variation) ? d : 0;
            if (AIHandCapabilities.IsDistanceWeapon(info.objectType.ToString())) { if (dmg > br) { br = dmg; ranged = i; } }
            else if (dmg > bm) { bm = dmg; melee = i; }
        }
    }

    public static string Stats(World server, Entity player, int slot)
    {
        if (!AIInventory.Read(server, player, slot, out var item) || item.objectID == ObjectID.None) return "";
        string dmg = AIVitals.WeaponData(server, item.objectID, out int d, out float cd, item.variation) ? $"피해 약 {d}{(cd > 0f ? $", 공격 간격 {cd:F2}초" : "")}. " : "";
        return $"{dmg}{(slot < 10 ? $"핫바 {slot}" : $"가방 칸 {slot}")}. ";
    }
}

// An enemy's next attack, read from its state machine and its prefab properties (the same reading as AIEdge.TileBreakOf).
public static class AIEnemyTell
{
    private struct Kind { public TellKind kind; public float range, minRange, anticipation, hitAt, touch; public bool known, noLimit; }
    private static readonly HashSet<ObjectID> _readFailed = new HashSet<ObjectID>();   // 검수 작은 것 9: one read-failure line per kind
    private static readonly Dictionary<Entity, (float2 p, float t, float v)> _moves = new Dictionary<Entity, (float2, float, float)>();   // observed walk
    private static readonly Dictionary<ObjectID, Kind> _kinds = new Dictionary<ObjectID, Kind>();

    // property keys (game code, 2-전조.md / 1-확인.md B)
    private const int MeleeRange = 645227842, MeleeAnticipation = -1905185935, MeleeHitAt = 545957351;
    private const int JumpRangeSq = -1114162272, JumpAnticipation = -1158321326;
    private const int ChargeRange = 1820822350;

    // 전투-동료보호 review G2: the kind attacks from range (its tell kind read from the game data, as the tells use)
    public static bool IsRanged(EntityManager em, Entity e, ObjectID id) => KindOf(em, e, id).kind == TellKind.Range;

    private static Kind KindOf(EntityManager em, Entity e, ObjectID id)
    {
        if (_kinds.TryGetValue(id, out var k)) return k;
        k = new Kind { kind = TellKind.None, range = -1f, anticipation = -1f, hitAt = -1f };
        try
        {
            var pr = em.HasComponent<ObjectPropertiesCD>(e) ? em.GetComponentData<ObjectPropertiesCD>(e) : default;
            bool hasPr = em.HasComponent<ObjectPropertiesCD>(e);
            if (em.HasComponent<ChargeAttackStateCD>(e))
            {
                k.kind = TellKind.Charge;
                // 검수 고칠 것 5: a distance key of 0 is no distance limit in the game (ChargeAttackStateRequest), not a made-up 8 tiles
                if (hasPr && pr.TryGet<float>(ChargeRange, out float r)) { if (r > 0f) k.range = r; else k.noLimit = true; }
                k.anticipation = AIChargeMath.Anticipation;
            }
            else if (em.HasComponent<MeleeAttackStateCD>(e))
            {
                k.kind = TellKind.Melee;
                if (hasPr && pr.TryGet<float>(MeleeRange, out float r)) k.range = r;
                if (hasPr && pr.TryGet<float>(MeleeAnticipation, out float a)) k.anticipation = a;
                if (hasPr && pr.TryGet<float>(MeleeHitAt, out float h)) k.hitAt = h;
            }
            else if (em.HasComponent<JumpAttackStateCD>(e))
            {
                k.kind = TellKind.Jump;
                if (hasPr && pr.TryGet<float>(JumpRangeSq, out float r2) && r2 > 0f) k.range = math.sqrt(r2);
                if (hasPr && pr.TryGet<float>(JumpAnticipation, out float a)) k.anticipation = a;
                k.hitAt = 0f;
            }
            else if (em.HasComponent<RangeAttackStateCD>(e))
            {
                var ra = em.GetComponentData<RangeAttackStateCD>(e);
                k.kind = TellKind.Range; k.range = ra.maxDistanceFromTargetToAllowAttack; k.minRange = ra.minDistanceFromTargetToAllowAttack;
                k.anticipation = ra.anticipationDuration; k.hitAt = 0f;
            }
            // 작은 것 4 (agreement 9): contact damage hits by touching, no wind-up (TouchAttackCD on the enemy, as AIKnowledge reads it)
            if (em.HasComponent<TouchAttackCD>(e)) k.touch = math.max(0.1f, em.GetComponentData<TouchAttackCD>(e).hitRadius);
            k.known = true;
        }
        catch (Exception ex) { AIPlayerSpikeMod.Log($"TELL {id}: kind read failed ({ex.GetType().Name})"); }
        _kinds[id] = k;
        AIPlayerSpikeMod.Log($"TELL kind {id}: {k.kind} range {(k.noLimit ? "no limit" : k.range.ToString("F2"))} touch {k.touch:F2} min {k.minRange:F2} anticipation {k.anticipation:F2} hitAt {k.hitAt:F2} (game data, read once)");
        return k;
    }

    // 작은 것 4 (2-전조.md): the game starts an attack only with nothing between — a wall tile on the straight line blocks it
    private static bool Blocked(World server, float2 me, float2 enemy)
    {
        var tr = new AITileReader(server);
        float len = math.distance(me, enemy);
        for (float s = 0.5f; s < len - 0.3f; s += 0.25f)
        {
            float2 p = math.lerp(me, enemy, s / math.max(len, 0.01f));
            if (tr.HasWall(new int2((int)math.round(p.x), (int)math.round(p.y)), out _, out _, out _)) return true;
        }
        return false;
    }

    // 검수 고칠 것 6: the enemy walk as observed between builds (tiles/s; -1 before two readings)
    private static float Speed(SeenEnemy e)
    {
        float now = Time.realtimeSinceStartup;
        if (_moves.Count > 128) _moves.Clear();
        if (!_moves.TryGetValue(e.entity, out var m)) { _moves[e.entity] = (e.pos.xz, now, -1f); return -1f; }
        float dt = now - m.t;
        if (dt < 0.2f) return m.v;
        float v = math.distance(e.pos.xz, m.p) / dt;
        float ema = m.v < 0f ? v : m.v * 0.5f + v * 0.5f;
        _moves[e.entity] = (e.pos.xz, now, ema);
        return ema;
    }
    public static float SpeedOf(SeenEnemy e) => _moves.TryGetValue(e.entity, out var m) ? m.v : -1f;

    private static float Left(ThreadSafeTimerSimple t, double now)
    {
        if (!t.isRunning) return -1f;
        try { return math.max(0f, t.GetRemainingTime(now)); } catch { return -1f; }
    }

    // 전투-근접결함 review fix 8: the keep-away zone from the kind and reach only (KindOf, no state reads); a read failure is the
    // default zone
    public static float ZoneRadius(EntityManager em, Entity e, ObjectID id)
    {
        try { var k = KindOf(em, e, id); return AIKeepAwayPick.ZoneRadius(k.kind == TellKind.Melee || k.kind == TellKind.Jump, k.range, k.touch); }
        catch (Exception) { return AIKeepAwayPick.ZoneRadius(false, 0f, 0f); }
    }

    // now: the server simulation clock (AIBlastWatch.SimNow, read once per menu by the caller) — clockfix: the enemy's attack /
    // cooldown timers are started and judged on it; the world clock runs ahead of it after long frames (remaining times too short)
    public static AttackTell Read(World server, Entity player, SeenEnemy e, double now)
    {
        var em = server.EntityManager;
        var t = new AttackTell { id = e.id.ToString(), entity = e.entity.Index, dist = e.dist, cooldownLeft = -1f, phaseLeft = -1f, anticipation = -1f, hitAt = -1f, range = -1f };
        try
        {
            var k = KindOf(em, e.entity, e.id);
            t.kind = k.kind; t.range = k.range; t.minRange = k.minRange; t.anticipation = k.anticipation; t.hitAt = k.hitAt; t.noRangeLimit = k.noLimit; t.touchRadius = k.touch;
            t.speed = Speed(e);
            if (k.kind == TellKind.None && k.touch <= 0f) return t;
            t.bodyRadius = em.HasComponent<CombatRadiusCD>(player) ? em.GetComponentData<CombatRadiusCD>(player).radius : 0f;
            t.blocked = Blocked(server, AIBody.Pos(server, player).xz, e.pos.xz);
            try { t.targetsMe = AIEdge.TargetsMe(server, e.entity, player); } catch { }
            if (k.kind == TellKind.Charge && AIChargeWatch.IsCharger(e.id))
            {
                // the brute's own watch (phases measured in server ticks): anticipation / charging is "attacking now"
                var v = AIChargeWatch.View(e.entity, player, out _);
                if (v != null)
                {
                    if (v.phase == ChargePhase.Anticipation) { t.phase = 1; t.phaseLeft = AIChargeMath.GoIn(v); t.hitAt = 0f; }
                    else if (v.phase == ChargePhase.Charging) { t.phase = 2; t.phaseLeft = 0f; t.hitAt = 0f; }
                    else t.cooldownLeft = v.cooldownLeft;
                }
                return t;
            }
            if (k.kind == TellKind.Charge)
            {
                var c = em.GetComponentData<ChargeAttackStateCD>(e.entity);
                t.cooldownLeft = c.cooldownTimer.isRunning ? Left(c.cooldownTimer, now) : 0f;
                return t;
            }
            string state = em.HasComponent<StateInfoCD>(e.entity) ? em.GetComponentData<StateInfoCD>(e.entity).currentState.ToString() : "";
            if (k.kind == TellKind.Melee && (state == "MeleeAttack" || state == "MeleeAttackContinuous"))
            {
                var m = em.GetComponentData<MeleeAttackStateCD>(e.entity);
                t.phase = m.internalState == MeleeAttackStateCD.InternalState.Hitting ? 2 : 1; t.phaseLeft = Left(m.internalTimer, now); t.hitDone = m.hitDone;
                return t;
            }
            if (k.kind == TellKind.Jump && state == "JumpAttack")
            {
                var j = em.GetComponentData<JumpAttackStateCD>(e.entity);
                t.phase = j.internalState == JumpAttackStateCD.InternalState.Jumping ? 2 : 1; t.phaseLeft = Left(j.internalTimer, now);
                return t;
            }
            if (k.kind == TellKind.Range && state == "RangeAttack")
            {
                var r = em.GetComponentData<RangeAttackStateCD>(e.entity);
                t.phase = AIRangeRead.TellPhase(r); t.phaseLeft = Left(r.internalTimer, now);   // R 몸: the phase is AIRangeRead's (PreparingToShoot is the wind-up)
                if (t.phase == 1 && t.phaseLeft < 0f) t.phaseLeft = r.anticipationDuration;
                return t;
            }
            if (em.HasComponent<AttackCooldownTimerCD>(e.entity))
            {
                var cd = em.GetComponentData<AttackCooldownTimerCD>(e.entity).Value;
                // a range attack rolls its cooldown first when it is off (RangeAttackStateRequest); melee / jump: off = ready
                t.cooldownLeft = cd.isRunning ? Left(cd, now) : k.kind == TellKind.Range ? -1f : 0f;
            }
        }
        catch (Exception ex) { if (_readFailed.Add(e.id)) AIPlayerSpikeMod.Log($"TELL {e.id}: read failed ({ex.GetType().Name}: {ex.Message}); further failures of this kind are not logged"); }
        return t;
    }
}
