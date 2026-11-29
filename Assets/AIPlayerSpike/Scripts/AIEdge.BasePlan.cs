// AIEdge — 기지벽 개정 1 (사용자 결정 2026-11-14: 진흙·돌 벽 문제는 AI 기지 둘레 계획을 기지 지도로 써서 푼다). Every member's
// edge plan (inside · gaps · door · placed walls) as a BasePlanMap (Core/AIBaseWalls.cs), for the base wall count of a way
// (AIBrain.BaseWalls.cs). Read only: nothing of the edge's own work changes.
//   - a member whose memory is loaded for this world (AIMemory.WorldOf == WorldId): its live State, snapshotted again only when
//     the plan changed (planVersion, the counts of inside / gaps / placed walls, the door)
//   - any other member: its saved memory.json of this world (AIPlayers/<world>/<member>/memory.json: edgeSet, edgeIn, edgePlan,
//     edgeDoorAt, edgeWalls), read again only when the file's write time is not the last good read's, looked at most every
//     DiskCheckSeconds (개정 2: a failed read is tried again at the next look — SavedPlanClock)
// Main thread only (Unity's JsonUtility, the member States).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Mathematics;
using UnityEngine;

public static partial class AIEdge
{
    public const float DiskCheckSeconds = SavedPlanClock.CheckSeconds;
    // Live: Map is the live State's snapshot (Key); else the saved file's (Clock, 개정 2: its time taken only after a good read)
    private sealed class PlanSnap { public string World = ""; public bool Live; public long Key = long.MinValue; public readonly SavedPlanClock Clock = new SavedPlanClock(); public BasePlanMap Map; public AIReadAhead<AIMemory.Data> Ahead; public long AheadMt; }
    private static readonly Dictionary<string, PlanSnap> _planSnaps = new Dictionary<string, PlanSnap>(StringComparer.Ordinal);

    // the plans of every member that has one (empty list: none)
    internal static List<BasePlanMap> BasePlans()
    {
        var l = new List<BasePlanMap>();
        string w = AIPlayerSpikeMod.WorldId;
        if (string.IsNullOrEmpty(w)) return l;
        float now = Time.realtimeSinceStartup;
        foreach (var a in AIAgent.All)
        {
            BasePlanMap m = null;
            try { m = AIMemory.WorldOf(a) == w ? LivePlan(a, w) : SavedPlan(a, w, now); }
            catch (Exception e) { AIPlayerSpikeMod.LogError($"edge: base plan of {a.Id} not read (left out)", e); }
            if (m != null && !m.Empty) l.Add(m);
        }
        return l;
    }

    private static PlanSnap SnapOf(AIAgent a, string w)
    {
        if (!_planSnaps.TryGetValue(a.Id, out var p) || p.World != w) _planSnaps[a.Id] = p = new PlanSnap { World = w };
        return p;
    }

    private static BasePlanMap LivePlan(AIAgent a, string w)
    {
        var s = a.Get<State>(AISlot.BaseEdge);
        if (!s.planSet) return null;
        int gapN = 0; foreach (var g in s.gaps) gapN += g.Count;
        long key = ((long)s.planVersion * 1000003L) ^ ((long)s.inside.Count << 40) ^ ((long)gapN << 24) ^ ((long)s.walls.Count << 8) ^ (s.door.HasValue ? (s.door.Value.x * 73856093L) ^ (s.door.Value.y * 19349663L) : 1L);
        var p = SnapOf(a, w);
        if (p.Live && p.Map != null && p.Key == key) return p.Map;
        var gaps = new List<(int x, int y)>(); foreach (var g in s.gaps) foreach (var t in g) gaps.Add((t.x, t.y));
        var ins = new List<(int x, int y)>(); foreach (var t in s.inside) ins.Add((t.x, t.y));
        var walls = new List<(int x, int y)>(); foreach (var t in s.walls.Keys) walls.Add((t.x, t.y));
        p.Map = BasePlanMap.From(ins, gaps, walls, s.door.HasValue ? (s.door.Value.x, s.door.Value.y) : ((int, int)?)null, a.Id);
        p.Live = true; p.Key = key; p.Clock.Reset();
        return p.Map;
    }

    // mainfile (2026-11-16, 주스레드-파일작업 sweep.md B1): the file's presence and time come from the switch snapshot
    // (AIFileFlags: the poll thread looks; the first look of a path is made once on the calling thread), and a changed file is
    // read and parsed on a pool thread (AIReadAhead, after the writer's posts of it); a later call takes it once it ended — the
    // main thread never waits for it here and touches no file. Until then the plan is the one held (none the first time).
    private static AIMemory.Data ParseMemory(string text) => JsonUtility.FromJson<AIMemory.Data>(text);   // [ThreadSafe] (as AITravel.Parse)

    private static BasePlanMap SavedPlan(AIAgent a, string w, float now)
    {
        var p = SnapOf(a, w);
        if (p.Live) { p.Live = false; p.Map = null; p.Clock.Reset(); p.Ahead = null; }   // the member's memory went to another world: read its file
        if (p.Ahead != null)
        {
            if (!p.Ahead.Done) return p.Map;
            var ra = p.Ahead; p.Ahead = null;
            if (!ra.TryTake(AIRecords.Writer, 0, out _, out string why))
            {
                if (!ra.Present && (ra.Back == null || ra.Back.StartsWith("only ", StringComparison.Ordinal))) { p.Map = null; p.Clock.Reset(); p.Clock.Looked(now); return null; }   // gone (a .old alone: as File.Exists said before)
                if (why == "written since the read ahead") { p.Clock.CheckAt = -1f; return p.Map; }   // looked at again at the next call
                throw new IOException(why);   // as the old read's throw: logged by BasePlans; the old time stays — tried again at the next look
            }
            if (!ra.Present) { p.Map = null; p.Clock.Reset(); p.Clock.Looked(now); return null; }
            if (ra.Error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ra.Error).Throw();   // the parse's throw, as before
            var d = ra.Value;
            BasePlanMap m = null;
            if (d != null && d.edgeSet != 0)
            {
                var ins = new List<(int x, int y)>(); for (int i = 0; d.edgeIn != null && i + 1 < d.edgeIn.Length; i += 2) ins.Add((d.edgeIn[i], d.edgeIn[i + 1]));
                var gaps = new List<(int x, int y)>(); for (int i = 0; d.edgePlan != null && i + 2 < d.edgePlan.Length; i += 3) gaps.Add((d.edgePlan[i + 1], d.edgePlan[i + 2]));
                var walls = new List<(int x, int y)>(); for (int i = 0; d.edgeWalls != null && i + 2 < d.edgeWalls.Length; i += 3) walls.Add((d.edgeWalls[i + 1], d.edgeWalls[i + 2]));
                (int, int)? door = d.edgeDoorAt != null && d.edgeDoorAt.Length == 2 ? (d.edgeDoorAt[0], d.edgeDoorAt[1]) : ((int, int)?)null;
                m = BasePlanMap.From(ins, gaps, walls, door, a.Id + "(저장)");
            }
            else if (d == null) return p.Map;   // nothing parsed: no good read, tried again at the next look
            p.Map = m; p.Clock.ReadOk(p.AheadMt);   // 개정 2 (review-2 N2): the time only after a good read
            return p.Map;
        }
        if (!p.Clock.Due(now)) return p.Map;
        p.Clock.Looked(now);
        string path = Path.Combine(Application.persistentDataPath, "AIPlayers", w, a.Id, "memory.json");
        var st = AIFileFlags.Get(path);
        if (!st.Exists) { p.Map = null; p.Clock.Reset(); p.Clock.Looked(now); return null; }
        long mt = st.WriteUtc.Ticks;
        if (!p.Clock.Changed(mt)) return p.Map;
        p.Ahead = AIReadAhead<AIMemory.Data>.Start(AIRecords.Writer, w, path, ParseMemory); p.AheadMt = mt;
        return p.Map;
    }
}
