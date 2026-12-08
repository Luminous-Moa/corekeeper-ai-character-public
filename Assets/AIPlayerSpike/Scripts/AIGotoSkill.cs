// AIGotoSkill — extracted from the existing implementation; behavior and state ownership are unchanged.
using System;
using System.Collections.Generic;
using System.Text;
using Pug.UnityExtensions;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

public class GotoSkill : AISkill
{
    private int2 _target;   // 호스트 문 모든 걸음 검수 1 상1: Retarget moves it (the follow walk keeps its navigator)
    internal int2 Target => _target;   // read only (the walk past: the straight way to it)
    private readonly string _what;
    private readonly AINavigator _nav = new AINavigator();
    private float _lastLog;

    // fardest 2 (Core/AIFarDest): the arrive tolerance the navigator takes (an intermediate walk segment: AIFarDest.SegmentTolerance);
    // every other walk the fixed 0.5 as before
    private readonly float _tolerance;
    public GotoSkill(int2 target, string what, float tolerance = AIFarDest.OldTolerance) { Name = "걷기"; _target = target; _what = what; _tolerance = tolerance; Key = $"goto:{target.x},{target.y}"; }

    // fardest 2: a walk segment's end (TunnelSkill, RetreatSkill: the 30th route tile) in range — one function for both (AIFarDest.SegmentEnd):
    // the end itself when this AI knows it walkable and no object holds it (in view: inView, read here when null; out of view: a big object it
    // remembers, AIObjects.BigSeen), else the nearest such tile within AIFarDest.Radius (AIFollowFar.AimTile). Moved: one line (who: the
    // caller's head) and a fact on owner. Off: nothing read, the end as before
    internal static int2 RangeEnd(AISkill owner, string who, World server, Entity player, int2 end, HashSet<int2> inView, out bool moved)
    {
        moved = false;
        if (inView == null) try { inView = AIObjects.BlockedInView(server, player, out _); } catch { }
        int2 me = AIEdge.StandTile(server, AIBody.Pos(server, player));
        BigObjectMemory big = null;
        try { big = AIObjects.BigSeen(player); } catch { }
        bool Standable(int x, int y) { var p = new int2(x, y); return AITravel.KnownWalkable(p) && (inView == null || !inView.Contains(p)) && (big == null || !big.Has(x, y)); }
        var at = AIFarDest.SegmentEnd((end.x, end.y), (me.x, me.y), Standable, out moved);
        if (!moved) return end;
        var rb = big?.At(end.x, end.y);
        string held = inView != null && inView.Contains(end) ? AIObjects.BlockWhat(player, end, inView) : rb.HasValue ? $"a remembered object {rb.Value.name} (out of view)" : "a tile not known walkable";
        AIPlayerSpikeMod.Log(AIFarDest.SegmentEndLine(who, end.x, end.y, held, at.x, at.y));
        owner?.Facts.Add($"segment end ({end.x},{end.y}) held by {held}: walked to ({at.x},{at.y}) in range");
        return new int2(at.x, at.y);
    }

    public override bool Start(World server, Entity player, float now)
    {
        AITravel.ObserveView(server, player, true);
        var tr = new AITileReader(server);
        bool visible = AIVision.CanSee(AIBody.Pos(server, player), _target);
        Facts.Add($"target={_what} ({_target.x},{_target.y}) basis={(visible ? "현재 관측" : "마지막 통행 기억(현재 상태 미확인)")}");
        if (!AITravel.KnownWalkable(_target))
        {
            // The host stands on walkable ground; for coordinates, a blocked target is a start failure.
            Status = SkillStatus.Failed;
            Reason = visible ? (AITravel.OverGroundAt(tr, _target) ? "목표 칸이 바닥 위 물(지나갈 수 없음)" : $"목표 칸이 현재 걸을 수 없는 곳({tr.Top(_target).tileType})") : "목표 칸의 통행 가능성을 직접 관측한 정확한 기억이 없음. 이동 목적은 유지하고 탐색·다른 수단을 판단해야 함";
            return false;
        }
        _nav.Start(server, player, _target, _tolerance, now);
        return true;
    }

    public override BodyInput Tick(World server, Entity player, float now)
    {
        var st = _nav.Tick(server, player, now, out float2 move);
        if (now - _lastLog >= 1f)
        {
            _lastLog = now;
            var p = AIBody.Pos(server, player);
            AIPlayerSpikeMod.Log($"SKILL 걷기: pos=({p.x:F2},{p.z:F2}) target=({_target.x},{_target.y}) dist={math.distance(p.xz, (float2)_target):F2} mode={_nav.Mode} stuck={_nav.StuckCount}");
        }
        if (st == NavStatus.Arrived)
        {
            var p = AIBody.Pos(server, player);
            Facts.Add($"arrived dist={math.distance(p.xz, (float2)_target):F2} nav={_nav.Mode} stuck={_nav.StuckCount} replans={_nav.Replans}");
            return Finish(SkillStatus.Done, $"도착 ({_target.x},{_target.y}), 길찾기 {_nav.Mode}");
        }
        if (st == NavStatus.Failed)
        {
            Facts.Add($"nav={_nav.Mode} stuck={_nav.StuckCount} replans={_nav.Replans}");
            return Finish(SkillStatus.Failed, _nav.FailWords(this, "", $" (길찾기 {_nav.Mode})"), _nav.FailCode);
        }
        return new BodyInput { move = move, slot = HoldSlot };
    }

    // 호스트 문 모든 걸음 검수 1 상1: the follow walk's host moved — the same walk goes on to the new tile (AINavigator.Retarget keeps
    // the door tries, the doors used / passed, a running door step and its owed close). False: the new tile is not known walkable
    // (the caller starts a new walk, which fails as before)
    public bool Retarget(World server, int2 target, float now)
    {
        if (!AITravel.KnownWalkable(target)) return false;
        if (math.all(target == _target)) return true;
        _nav.Retarget(server, target, now);
        _target = target;
        return true;
    }

    // hotbar slot to hold while walking (-1 = keep): a walk to a wall takes the pick out on the way, like a player
    public int HoldSlot = -1;

    public override void Cleanup(World server) { _nav.Dispose(server); }

    public override string Progress(World server, Entity player)
    {
        float d = math.distance(AIBody.Pos(server, player).xz, (float2)_target);
        return $"{_what} 목적지 ({_target.x},{_target.y})까지 {d:F1}칸 남음, 약 {d / AIBody.WalkSpeed:F1}초";
    }

    public override float EtaSeconds(World server, Entity player)
        => math.max(0f, math.distance(AIBody.Pos(server, player).xz, (float2)_target) - 0.5f) / AIBody.WalkSpeed;
}
