using System;
using System.Collections.Generic;
using Unity.Entities;

internal static class SkillCarryTests
{
    sealed class TestWayNow : IWayNow
    {
        public float Now { get; set; } = 100f;
        public long Unix { get; set; } = 1000100;
        public (int x, int y) Body => (0, 0);
        public int Room => 0;
        public bool InRange(int x, int y) => true;
        public byte MapCell(int x, int y) => WayRing.Unseen;
        public byte MapWhy(int x, int y) => AIMapWhy.Unknown;
        public int Tool => 10;
        public long Layer(int x, int y) => 0;
        public int GroundAt(int x, int y) => -1;
        public byte TileState(int x, int y) => 255;
    }

    sealed class ProbeSkill : AISkill
    {
        private readonly bool _isWalk;
        public ProbeSkill(string key, bool isWalk = false) { Name = "probe"; Key = key; _isWalk = isWalk; }
        public override bool IsWalkSkill => _isWalk;
        public override bool Start(World server, Entity player, float now) => true;
        public override BodyInput Tick(World server, Entity player, float now) => BodyInput.Idle;

        public BodyInput FailWithWalk(AIWalkStep walk, string lead, string tail = "") => FinishWalkFail(walk, lead, tail);
        public BodyInput FailCarry(AISkill child, string lead, string tail = "") => Finish(SkillStatus.Failed, Carry(child, lead, tail));
        public BodyInput FailOther(string reason) => Finish(SkillStatus.Failed, reason);
        public void ResumeForRetry() { Status = SkillStatus.Running; Reason = ""; }
    }

    static WalkEnd EndOf(AISkill s, float now)
    {
        var e = new WalkEnd
        {
            RunKey = s.Key ?? "",
            ChoiceKey = s.Key ?? "",
            Status = s.Status == SkillStatus.Done ? WalkEndStatus.Done : s.Status == SkillStatus.Failed ? WalkEndStatus.Failed : WalkEndStatus.Cancelled,
            End = s.End,
            Stop = s.Stop,
            StopFacts = s.StopFacts,
            Reason = s.Reason ?? "",
            FailKey = s.FailKey ?? "",
            FailHead = s.FailHead ?? "",
            Time = now,
            At = (0, 0),
            AtKnown = true,
        };
        if (s.Walk != null && s.Walk.Owns(s.Reason))
        {
            e.NavFail = s.Walk.NavFail;
            e.NoWay = s.Walk.NoWay;
        }
        return e;
    }

    static WayReason RecordInto(AIWayMemory mem, IWayNow me, AISkill s, WalkEnd e)
    {
        bool isWalk = (s.Walk != null && s.Walk.Owns(s.Reason)) || s.IsWalkSkill;
        var why = WayNotes.OfEnd(e, isWalk, notWalk: false, blastHeld: false);
        if (why == WayReason.None) return why;
        var place = WayNotes.PlaceOfEnd(e, why == WayReason.ActFailed);
        var ev = WayNotes.EndEvidence(e);
        mem.Note(place, why, WayNotes.Shape(e.FailKey), ev, WayNotes.ActOther, "실패: " + e.Reason, me.Now, me.Unix);
        return why;
    }

    static bool WayLost(AIWayMemory mem, IWayNow me, string key)
        => mem.LastByKey(key, r => r.Ev.NoWayEnd, me) != null;

    public static void Run(Action<bool, string> check)
    {
        var me = new TestWayNow();

        // 1. FinishWalkFail sets Status, Reason, End, Walk(NavFail/NoWay) and records WayLost in AIWayMemory
        {
            var mem = new AIWayMemory();
            var nw = new NoWayFacts { Start = (0, 0), Goal = (5, 0) };
            var walk = new AIWalkStep { FailReason = "길 없음(벽)", FailCode = SkillEnd.NoPath, NavFail = NavFail.NoWay, NoWay = nw };
            var s = new ProbeSkill("follow:10");
            s.FailWithWalk(walk, "대상으로 못 감: ");
            var e = EndOf(s, me.Now);
            var why = RecordInto(mem, me, s, e);
            check(s.Status == SkillStatus.Failed
                && s.End == SkillEnd.NoPath
                && s.Reason == "대상으로 못 감: 길 없음(벽)"
                && s.Walk != null && s.Walk.Owns(s.Reason) && s.Walk.NavFail == NavFail.NoWay && s.Walk.NoWay == nw
                && why == WayReason.Failed
                && WayNotes.EndEvidence(e).NoWayEnd
                && WayLost(mem, me, "follow:10"),
                "AISkill.FinishWalkFail records Reason/End/Walk and produces WayLost=true in AIWayMemory");
        }

        // 2. Carry propagates child End and Walk(NavFail) from a walk-failing child
        {
            var mem = new AIWayMemory();
            var walk = new AIWalkStep { FailReason = "문 (2,0) 지나가기 실패: 닫힘", FailCode = SkillEnd.NoPath, NavFail = NavFail.DoorStep };
            var child = new ProbeSkill("doorpass:2,0");
            child.FailWithWalk(walk, "문 앞 실패: ");
            var parent = new ProbeSkill("follow:20");
            parent.FailCarry(child, "심부름 실패: ");
            var e = EndOf(parent, me.Now);
            var why = RecordInto(mem, me, parent, e);
            check(parent.End == SkillEnd.NoPath
                && parent.Walk != null && parent.Walk.Owns(parent.Reason) && parent.Walk.NavFail == NavFail.DoorStep
                && why == WayReason.Failed
                && WayLost(mem, me, "follow:20"),
                "AISkill.Carry propagates child End and Walk(DoorStep) into parent and WayLost");
        }

        // 3. Carry with non-walk child clears stale parent Walk/End and yields ActFailed (WayLost=false)
        {
            var mem = new AIWayMemory();
            var staleWalk = WalkFailWords.Of("이전: ", "길 없음", "길 없음", "길 없음", "", NavFail.NoWay, null);
            var nonWalkChild = new ProbeSkill("place:torch");
            nonWalkChild.FailOther("놓을 수 없음");
            var parent = new ProbeSkill("follow:30") { Walk = staleWalk, End = SkillEnd.NoPath, Stop = WalkStop.TripNoGain };
            parent.FailCarry(nonWalkChild, "배치 실패: ");
            var e = EndOf(parent, me.Now);
            var why = RecordInto(mem, me, parent, e);
            check(parent.Reason == "배치 실패: 놓을 수 없음"
                && parent.Walk == null
                && parent.End == SkillEnd.None
                && parent.Stop == WalkStop.None
                && why == WayReason.ActFailed
                && !WayNotes.EndEvidence(e).NoWayEnd
                && !WayLost(mem, me, "follow:30"),
                "AISkill.Carry with non-walk child clears stale Walk/End, records ActFailed, and keeps WayLost=false");
        }

        // 4. Carry(null) clears stale parent Walk, End, Stop, and StopFacts
        {
            var staleWalk = WalkFailWords.Of("이전: ", "시간 초과", null, null, "", NavFail.None, null);
            var parent = new ProbeSkill("follow:40")
            {
                Walk = staleWalk,
                End = SkillEnd.Timeout,
                Stop = WalkStop.TripDrift,
                StopFacts = new WalkStopFacts { Kind = WalkStop.TripDrift }
            };
            parent.FailCarry(null, "취소: ", " 끝");
            check(parent.Reason == "취소:  끝"
                && parent.Walk == null
                && parent.End == SkillEnd.None
                && parent.Stop == WalkStop.None
                && parent.StopFacts == null,
                "AISkill.Carry(null) clears prior Walk, End, Stop, and StopFacts");
        }

        // 5 (N9-4). Same skill instance fails a real walk -> retries -> fails with a non-walk child via Carry ->
        // actual WayFail in AIWayMemory has End==None, Reason==ActFailed, NoWayEnd==false.
        {
            var mem = new AIWayMemory();
            var walk = new AIWalkStep { FailReason = "길 없음", FailCode = SkillEnd.NoPath, NavFail = NavFail.NoWay };
            var s = new ProbeSkill("follow:50");
            // 1st attempt: real walk failure populates Walk, End=NoPath, Stop=TripDrift.
            s.FailWithWalk(walk, "1차 실패: ");
            s.Stop = WalkStop.TripDrift;
            s.StopFacts = new WalkStopFacts { Kind = WalkStop.TripDrift };
            bool hadFirstWalk = s.Walk != null && s.End == SkillEnd.NoPath && s.Stop == WalkStop.TripDrift;
            // Retry on the same skill instance: 2nd attempt ends via a non-walk child failure.
            s.ResumeForRetry();
            var nonWalkChild = new ProbeSkill("craft:50");
            nonWalkChild.FailOther("재료 부족");
            s.FailCarry(nonWalkChild, "재시도 실패: ");
            var e = EndOf(s, me.Now);
            var why = RecordInto(mem, me, s, e);
            var rec = mem.Live.Count == 1 ? mem.Live[0] : null;
            check(hadFirstWalk
                && s.End == SkillEnd.None
                && s.Walk == null
                && s.Stop == WalkStop.None
                && why == WayReason.ActFailed
                && rec != null && rec.Reason == WayReason.ActFailed && !rec.Ev.NoWayEnd
                && !WayLost(mem, me, "follow:50"),
                "N9-4: same skill instance walk fail -> retry -> non-walk fail yields WayFail(ActFailed, End=None, NoWayEnd=false)");
        }

        // 6. WayNotes.EndEvidence + AIWayMemory WayLost matrix (NavFail+Stop==None, Trip+DoorStep, Timeout)
        {
            var mem = new AIWayMemory();
            var eNavOnly = new WalkEnd { RunKey = "follow:61", ChoiceKey = "follow:61", Status = WalkEndStatus.Failed, End = SkillEnd.None, Stop = WalkStop.None, NavFail = NavFail.DoorStep, Reason = "문 실패", FailKey = "문 실패" };
            var eTripDoor = new WalkEnd { RunKey = "follow:62", ChoiceKey = "follow:62", Status = WalkEndStatus.Failed, End = SkillEnd.None, Stop = WalkStop.TripNoGain, NavFail = NavFail.DoorStep, Reason = "먼 길 멈춤", FailKey = "먼 길 멈춤" };
            var eTimeout = new WalkEnd { RunKey = "follow:63", ChoiceKey = "follow:63", Status = WalkEndStatus.Failed, End = SkillEnd.Timeout, Stop = WalkStop.None, NavFail = NavFail.None, Reason = "60초 안에 못 감", FailKey = "60초 안에 못 감" };

            mem.Note(WayNotes.PlaceOfEnd(eNavOnly), WayReason.Failed, "nav", WayNotes.EndEvidence(eNavOnly), WayNotes.ActOther, eNavOnly.Reason, me.Now, me.Unix);
            mem.Note(WayNotes.PlaceOfEnd(eTripDoor), WayReason.Failed, "trip", WayNotes.EndEvidence(eTripDoor), WayNotes.ActOther, eTripDoor.Reason, me.Now, me.Unix);
            mem.Note(WayNotes.PlaceOfEnd(eTimeout), WayReason.Failed, "to", WayNotes.EndEvidence(eTimeout), WayNotes.ActOther, eTimeout.Reason, me.Now, me.Unix);

            check(WayLost(mem, me, "follow:61") && !WayLost(mem, me, "follow:62") && WayLost(mem, me, "follow:63"),
                "WayNotes.EndEvidence + AIWayMemory WayLost: NavFail(Stop=None)=true, Trip+DoorStep=false, Timeout=true");
        }

        // 7 (N6-1). Tunnel(IsWalkSkill=true) fails via Mine(no pickaxe, Walk=null) -> parent Inventory keeps Walk=null, ActFailed.
        {
            var mem = new AIWayMemory();
            var mine = new ProbeSkill("mine:4,4", isWalk: false);
            mine.FailOther("도구 부족: 곡괭이 없음");
            var tunnel = new ProbeSkill("dig:4,4", isWalk: true);
            tunnel.FailCarry(mine, "굴 파기 실패: ");
            var inv = new ProbeSkill("inv:errand:chest:4,4", isWalk: false);
            inv.FailCarry(tunnel, "기억한 상자 chest:4,4로 가지 못함: ");
            var e = EndOf(inv, me.Now);
            e.Place = new WalkPlace { Kind = WalkPlaceKind.Tile, X = 4, Y = 4 };
            var why = RecordInto(mem, me, inv, e);
            var rec = mem.Live.Count == 1 ? mem.Live[0] : null;
            check(tunnel.Walk == null && inv.Walk == null && inv.End == SkillEnd.None
                && why == WayReason.ActFailed && rec != null && rec.Reason == WayReason.ActFailed && rec.Place.Kind == WayPlaceKind.Choice && !rec.Ev.NoWayEnd,
                "N6-1: Tunnel(IsWalkSkill=true) failing on Mine(no pickaxe) stays Walk=null and records ActFailed in parent");
        }

        // 8 (N6-2). Same target with real Goto.Tick block -> Tunnel -> Inventory records Failed / Tile / NoWayEnd=true.
        {
            var mem = new AIWayMemory();
            var nw = new NoWayFacts { Start = (0, 0), Goal = (4, 4) };
            var walk = new AIWalkStep { FailReason = "길 없음(벽)", FailCode = SkillEnd.NoPath, NavFail = NavFail.NoWay, NoWay = nw };
            var go = new ProbeSkill("goto:4,4", isWalk: true);
            go.FailWithWalk(walk, "");
            var tunnel = new ProbeSkill("dig:4,4", isWalk: true);
            tunnel.FailCarry(go, "이동 실패: ");
            var inv = new ProbeSkill("inv:errand:chest:4,4", isWalk: false);
            inv.FailCarry(tunnel, "기억한 상자 chest:4,4로 가지 못함: ");
            var e = EndOf(inv, me.Now);
            e.Place = new WalkPlace { Kind = WalkPlaceKind.Tile, X = 4, Y = 4 };
            var why = RecordInto(mem, me, inv, e);
            var rec = mem.Live.Count == 1 ? mem.Live[0] : null;
            check(inv.Walk != null && inv.Walk.Owns(inv.Reason) && inv.End == SkillEnd.NoPath
                && why == WayReason.Failed && rec != null && rec.Place.Kind == WayPlaceKind.Tile && rec.Ev.NoWayEnd,
                "N6-2: real Goto.Tick block through Tunnel -> Inventory records Failed / Tile / NoWayEnd=true");
        }

        // 9 (N6-3). Non-walk child carrying stale NoPath + Trip clears parent walk evidence (Walk, NoPath, Trip).
        {
            var staleWalk = WalkFailWords.Of("이전: ", "길 없음", "길 없음", "길 없음", "", NavFail.NoWay, null);
            var child = new ProbeSkill("mine:6,6", isWalk: false)
            {
                End = SkillEnd.NoPath,
                Stop = WalkStop.TripNoGain,
                StopFacts = new WalkStopFacts { Kind = WalkStop.TripNoGain }
            };
            child.FailOther("도구 부족");
            var parent = new ProbeSkill("inv:errand:chest:6,6", isWalk: false)
            {
                Walk = staleWalk,
                End = SkillEnd.Timeout,
                Stop = WalkStop.TripDrift,
                StopFacts = new WalkStopFacts { Kind = WalkStop.TripDrift }
            };
            parent.FailCarry(child, "심부름 실패: ");
            check(parent.Walk == null && parent.End == SkillEnd.None && parent.Stop == WalkStop.None && parent.StopFacts == null,
                "N6-3: non-walk child with stale NoPath and Trip leaves parent Walk/NoPath/Trip empty");
        }

        // 10 (X1). Tunnel plan==null failure with real NoWayFacts(NoWayBlock.Unseen) routes to ErrandWalkFailed & structured unseen handoff;
        // observed-only non-walkable perimeter (Wall+Water) keeps unseen==false; Tunnel->Mine execution failure (Walk==null) stays Other/ActFailed.
        {
            var mem = new AIWayMemory();
            var nwUnseen = new NoWayFacts { Start = (0, 0), Goal = (8, 8), Closest = (5, 5), GoalOpen = true };
            nwUnseen.Blocks.Add((NoWayBlock.Unseen, "", "", new List<(int x, int y)> { (6, 5) }));
            var nwObserved = new NoWayFacts { Start = (0, 0), Goal = (8, 8), Closest = (5, 5), GoalOpen = true };
            nwObserved.Blocks.Add((NoWayBlock.Wall, "WallStone", "", new List<(int x, int y)> { (6, 5) }));
            nwObserved.Blocks.Add((NoWayBlock.Water, "Water", "", new List<(int x, int y)> { (5, 6) }));

            var tunnelPlanFail = new ProbeSkill("dig:8,8", isWalk: true);
            string unseenReason = tunnelPlanFail.NoteWalk(WalkFailWords.Of("", "아직 못 본 곳을 지나야 함", null, null, noWay: nwUnseen));
            tunnelPlanFail.FailOther(unseenReason);
            bool planIsWalk = AIWalkStepRules.IsErrandWalkFailure(
                tunnelPlanFail.Walk != null && tunnelPlanFail.Walk.Owns(tunnelPlanFail.Reason),
                tunnelPlanFail.End, tunnelPlanFail.Stop);
            bool unseenHandoff = planIsWalk
                && AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: false, tunnelPlanFail.Walk?.NoWay, false)
                && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: false, nwObserved, false);
            var invPlan = new ProbeSkill("inv:errand:chest:8,8", isWalk: false);
            invPlan.FailCarry(tunnelPlanFail, "기억한 상자 chest:8,8로 가지 못함: ");
            var ePlan = EndOf(invPlan, me.Now);
            ePlan.Place = new WalkPlace { Kind = WalkPlaceKind.Tile, X = 8, Y = 8 };
            var whyPlan = RecordInto(mem, me, invPlan, ePlan);

            var mineShort = new ProbeSkill("mine:8,8", isWalk: false);
            mineShort.FailOther("도구 부족: 곡괭이 피해 부족");
            var tunnelMineFail = new ProbeSkill("dig:8,8", isWalk: true);
            tunnelMineFail.FailCarry(mineShort, "벽 캐기 실패: ");
            bool mineIsWalk = AIWalkStepRules.IsErrandWalkFailure(
                tunnelMineFail.Walk != null && tunnelMineFail.Walk.Owns(tunnelMineFail.Reason),
                tunnelMineFail.End, tunnelMineFail.Stop);
            var invMine = new ProbeSkill("inv:errand:chest:8,8", isWalk: false);
            invMine.FailCarry(tunnelMineFail, "기억한 상자 chest:8,8로 가지 못함: ");
            var eMine = EndOf(invMine, me.Now);
            eMine.Place = new WalkPlace { Kind = WalkPlaceKind.Tile, X = 8, Y = 8 };
            var whyMine = RecordInto(mem, me, invMine, eMine);

            check(planIsWalk && unseenHandoff && invPlan.Walk != null && whyPlan == WayReason.Failed
                && !mineIsWalk && invMine.Walk == null && whyMine == WayReason.ActFailed,
                "X1: Tunnel plan-fail (real NoWayBlock.Unseen vs observed perimeter) routes to ErrandWalkFailed & structured unseen handoff, while Tunnel->Mine pickaxe short stays Other/ActFailed");
        }
    }
}
