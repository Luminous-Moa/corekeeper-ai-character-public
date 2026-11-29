// AIBrain — the move step's decision moments as record lines (이동·탐험 스크립트 설계 2026-11-13, 6장; 커밋 7). The lines,
// the kinds and when each is written: Core/AIMoveFork.cs. Only while AIPlayers/movefork.on exists; with or without
// the move script (on by default; movescript.off) / roommodel.on — when the decision model picks (movescript.off), picked is the model's answer.
// Without the file nothing is written to the log or the scene file (the file is looked for once a second, nothing else).
//
// Where it hooks:
//   MoveForkTick      after every brain tick (AIPlayerSpikeMod.Step3_Drive): the switch; a decision just made — the
//                     model asked (_reqId moved, a request in flight) or the move rules picked (their pending pick) —
//                     gives the build's moments (MoveForkLog.Moments) and, for the rules, their pick at once; the samples
//                     for the result lines and the result lines that are due
//   MoveForkAnswered  where every usable model answer is noted (AIBrain.NoProgress.cs NoProgressNote): the model's pick
// The rows are read with the move rules' own exit verdict (MoveScriptExitRow, AIBrain.MoveScript.cs) on the analysis kept
// now (AITravel.KeptAreas: never made again from here) — the same values whichever side picks.
// Scene file: events "movefork" (the line and its parts) and "movefork_out" (the result).
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public static partial class AIBrain
{
    // movefork.on, read like analysisms.on (AITestSwitches.Refresh): once a second, a log line only when the
    // file appears or goes (none for the first state without it).
    private sealed class MoveForkSwitch { public bool On; public float Last = -10f; }
    private static readonly MoveForkSwitch _mfSwitch = new MoveForkSwitch();
    internal static bool MoveForkOn => _mfSwitch.On;
    private static void MoveForkRefresh(float now)
    {
        if (now - _mfSwitch.Last < 1f) return;
        _mfSwitch.Last = now;
        bool mfOn = false;
        try { mfOn = AIFileFlags.Exists(Path.Combine(Application.persistentDataPath, "AIPlayers", "movefork.on")); } catch { }   // mainfile (sweep.md A2): the switch snapshot (Core/AIFileWatch.cs), no file look here
        if (mfOn != _mfSwitch.On) { _mfSwitch.On = mfOn; AIPlayerSpikeMod.Log($"SWITCH-FILE move fork: {(mfOn ? "ON (movefork.on: the move step's decision moments are written as MOVE-FORK / MOVE-FORK-OUT lines)" : "OFF")}"); }
        if (!_mfSwitch.On) _mfRuns.Clear();   // 검수 7 (3): nothing open is kept while off (no stale moment or result line when the file comes back)
    }

    private sealed class MoveForkRun
    {
        public readonly MoveForkLog Log = new MoveForkLog();
        public bool Started; public int LastReq;
        public int Room, PrevRoom;
        public readonly Dictionary<int, AISkill> Bound = new Dictionary<int, AISkill>();   // fork id → the action its pick started
    }
    // per character (member id); log only, not part of the recorded brain state (like the move rules' runs)
    private static readonly Dictionary<string, MoveForkRun> _mfRuns = new Dictionary<string, MoveForkRun>(StringComparer.Ordinal);
    private static readonly MoveRunState _mfNoHead = new MoveRunState(0);   // the exit verdict without a held head (never changed)

    // the steps whose decision moments are written: the move rules' steps (커밋 7: exploration), outside a fight, a list,
    // a test hold — the conditions of MoveScriptInCharge without the switch, so both sides are written at the same moments
    private static bool MoveForkStep => Goal.IsReal && MoveStepRules.It.Owns(Goal.kind) && !S._cmOn && !S._inCombat && !AIInventoryMenu.Active && !AILife.Cursor.Open && !AITestControl.Held && !AITestSwitches.MinSet;

    internal static void MoveForkTick(World server, Entity player, float now)
    {
        MoveForkRefresh(now);
        if (!_mfSwitch.On) return;
        var em = server.EntityManager;
        if (!em.Exists(player)) return;
        string id = AIAgent.Cur.Id ?? "";
        if (!_mfRuns.TryGetValue(id, out var run)) _mfRuns[id] = run = new MoveForkRun();
        if (!run.Started) { run.Started = true; run.LastReq = _reqId; }   // nothing from before the file came
        int rev = AIGoals.GoalRevision;
        if (_reqId != run.LastReq)
        {
            run.LastReq = _reqId;
            foreach (var f in run.Log.Unanswered(_reqId, now, rev)) MoveForkSay(f);
            bool model = _req != null && !_reqPrefetch;
            bool script = _msRuns.TryGetValue(id, out var ms) && ms.Pending && ms.Id == _reqId && ms.Decision != null && !ms.Partial;   // 검수 7 (4): a rules pick from an open list / the minimal set is left out too
            if ((model || script) && MoveForkStep && !AIExpedition.Active && !S._buildMinimalLast && _reqCands != null && _reqCands.Count > 0)
            {
                try { MoveForkMoments(server, player, now, run, rev, script ? ms : null); }
                catch (Exception e) { AIPlayerSpikeMod.LogError("move fork: moments failed", e); }
            }
        }
        if (run.Log.Due(now, rev)) foreach (var f in run.Log.Unanswered(_reqId, now, rev)) MoveForkSay(f);
        // the action each pick started (followed by its key), and what stands now
        var cur = AIBody.Current;
        foreach (var f in run.Log.Open)
        {
            if (f.PickKey != "" && !run.Bound.ContainsKey(f.Id) && cur != null && cur.Key == f.PickKey) run.Bound[f.Id] = cur;
            if (!run.Bound.TryGetValue(f.Id, out var s)) continue;
            f.SkillState = s.Status == SkillStatus.Running ? 0 : s.Status == SkillStatus.Done ? 1 : s.Status == SkillStatus.Failed ? 2 : 3;
            f.SkillHalt = s is TravelSkill st && st.Halted ? st.HaltWhy.ToString() : "";
        }
        int hp = em.HasComponent<HealthCD>(player) ? em.GetComponentData<HealthCD>(player).health : -1;
        var pos = em.GetComponentData<LocalTransform>(player).Position;
        int seen = -1; try { seen = AIMemory.SeenCount; } catch { }
        bool anyRunning = cur != null && cur.Status == SkillStatus.Running;
        string haltNow = anyRunning && cur is TravelSkill tn && tn.Halted ? tn.HaltWhy.ToString() : "";
        foreach (var f in run.Log.Frame(now, pos.x, pos.z, hp, seen, rev, S._cmOn || S._inCombat, anyRunning, haltNow))
        {
            run.Bound.Remove(f.Id);
            AIPlayerSpikeMod.Log(f.OutLine);
            SceneEvent("movefork_out", AIScene.F("fork", f.Id), AIScene.F("kind", f.Kind), AIScene.F("after", (int)Math.Round(f.After)), AIScene.F("new", f.NewCells),
                AIScene.F("moved", (int)Math.Round(f.Moved)), AIScene.F("hpmin", f.HpMin == int.MaxValue ? -1 : f.HpMin), AIScene.F("downs", f.Downs), AIScene.F("end", f.End),
                AIScene.F("again", f.Again >= 0f ? (int)Math.Round(f.Again) : -1), AIScene.F("line", f.OutLine));
        }
    }

    // where every usable model answer is noted: the model's pick of the build it was asked (chosen null: not one of them)
    private static void MoveForkAnswered(AICandidate chosen)
    {
        if (!_mfSwitch.On || !_mfRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var run)) return;
        try
        {
            int row = chosen != null && _reqCands != null ? _reqCands.IndexOf(chosen) : -1;
            foreach (var f in run.Log.Pick(_reqId, row, false, chosen?.kind ?? "", chosen?.key ?? "", "model", "model")) MoveForkSay(f);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move fork: answer failed", e); }
    }

    private static void MoveForkSay(MoveFork f)
    {
        AIPlayerSpikeMod.Log(f.Line);
        SceneEvent("movefork", AIScene.F("fork", f.Id), AIScene.F("kind", f.Kind), AIScene.F("picked", f.PickedText), AIScene.F("rule", f.Rule), AIScene.F("by", f.By),
            AIScene.F("cause", f.Cause), AIScene.F("req", f.ReqId), AIScene.F("pick", f.PickText), AIScene.F("line", f.Line));
    }

    private static void MoveForkMoments(World server, Entity player, float now, MoveForkRun run, int rev, MoveScriptRun ms)
    {
        var cands = _reqCands;
        var o = AIObservation.Take(server, player, false);
        var at = AITravel.Cell(AIBody.TileOf(o.pos));
        var areas = AITravel.KeptAreas;
        var rows = MoveForkRows(cands, at, areas);
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        var ts = cur as TravelSkill;
        var P = MoveRunParams.Default;
        var facts = MoveForkFactsNow(server, player, now, o, run, at, areas);
        if (facts.Room != 0 && facts.Room != run.Room) { run.PrevRoom = run.Room; run.Room = facts.Room; }
        var k = new MoveForkLook
        {
            Step = Goal.kind.ToString().ToLowerInvariant(), Now = now, ReqId = _reqId,
            TravelMoving = ts != null && ts.Moving, OtherRunning = cur != null && ts == null,
            HaltId = ts != null && ts.Halted ? ts.HaltId : "", HaltWhy = ts != null && ts.Halted ? ts.HaltWhy.ToString() : "",
            Room = facts.Room, PrevRoom = facts.Room == run.Room ? run.PrevRoom : run.Room,
            LowHpNoHeal = o.maxHealth > 0 && o.health <= o.maxHealth * P.EatHpStart && facts.FoodHeal == 0,
            HungryNoFood = o.hunger >= 0 && o.hunger <= P.HungerEatStart && facts.FoodHeal == 0 && facts.FoodOther == 0,
            DestStep = MoveRunState.IsDest(Goal.kind), DestWalking = cur is TunnelSkill && MoveRunState.DestWalkKey(cur.Key),   // 커밋 5 검수 1: blocked
        };
        if (ms != null) { k.ByScript = true; k.Rule = ms.Decision.Rule ?? ""; k.Why = ms.Decision.Why ?? ""; k.RulesNothing = ms.Decision.Nothing; k.RulesReplan = ms.Decision.Replan; }
        var made = run.Log.Moments(rows, k, facts, rev);
        if (made.Count == 0 || ms == null) return;   // the model's pick comes with its answer (MoveForkAnswered)
        int row = ms.Pick != null ? cands.IndexOf(ms.Pick) : -1;
        foreach (var f in run.Log.Pick(_reqId, row, ms.Decision.Replan, ms.Pick?.kind ?? "", ms.Pick?.key ?? "", ms.Decision.Rule, "script")) MoveForkSay(f);
    }

    // the build's choices as rows: the values the build filled, and for a walking exit the move rules' own verdict and steps
    private static List<MoveForkRow> MoveForkRows(List<AICandidate> cands, AITravelRules.Cell at, AIAreaRules.Map areas)
    {
        var rows = new List<MoveForkRow>(cands.Count);
        AIExploreJudge.Look look = null; int headWalk = -2;
        for (int i = 0; i < cands.Count; i++)
        {
            var c = cands[i];
            var r = new MoveForkRow
            {
                Index = i, Value = c.value ?? "", Kind = c.kind ?? "", Key = c.key ?? "", Text = c.desc ?? "", ExitMark = c.exploreExit, DigMark = c.exploreDig, DigOut = c.digOut,
                Entrance = c.exploreEntrance, DeadEnd = c.exploreDeadEnd, Visits = c.exploreVisits, ToRooms = c.exploreTo,
                Dest = c.kind == "dig" && c.progress && c.exploreDig == 0 && !c.digOut && MoveRunState.DestWalkKey(c.key), Detour = c.digDetour,   // 커밋 5 검수 1: blocked
                ViaDoor = _msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var mvr) && mvr.ViaDoors.TryGetValue(c.key ?? "", out var vdr) ? vdr : "",   // 호스트 문: blocked's 문으로
            };
            if (r.Exit && (c.exploreArea == 0 || areas != null))
            {
                try
                {
                    if (look == null) look = AITravel.Judge(at);
                    var mr = new MoveRow(); var here = at; var kept = areas;
                    MoveScriptExitRow(mr, c, null, _mfNoHead, ref look, ref here, ref kept, ref headWalk);
                    r.ExitMark = mr.ExitMark; r.Path = mr.Path; r.GateSteps = mr.GateSteps;
                }
                catch (Exception e) { AIPlayerSpikeMod.LogError("move fork: exit verdict failed", e); }
            }
            // 검수 7 (5): the exit's own record (the last result) as a value — the choice text under an exploration goal is the
            // verdict's words and may not say it. Read only (AITravel.ExitFacts reads the exit records, writes nothing)
            if (r.Exit)
            {
                try
                {
                    var gate = AITravel.Cell(c.tile);
                    var space = c.exploreArea != 0 ? AITravel.AreaById(areas, c.exploreArea) : null;
                    var e = space?.Exits.Find(x => x.Gate.Equals(gate));
                    r.Last = e != null ? AITravel.ExitFacts(e.Gate, e.GateOut, e) : AITravel.ExitFacts(gate, AITravelRules.DirIndex(at, gate));
                }
                catch (Exception ex) { AIPlayerSpikeMod.LogError("move fork: exit record failed", ex); }
            }
            rows.Add(r);
        }
        return rows;
    }

    // 설계 6장 facts; a value that cannot be read stays unknown ('?')
    private static MoveForkFacts MoveForkFactsNow(World server, Entity player, float now, AIObservation o, MoveForkRun run, AITravelRules.Cell at, AIAreaRules.Map areas)
    {
        var f = new MoveForkFacts { Hp = o.health, MaxHp = o.maxHealth, Hunger = o.hunger };
        var em = server.EntityManager;
        try
        {
            int heal = 0, other = 0;
            foreach (var x in AIFood.InBag(server, player)) { if (!string.IsNullOrEmpty(x.heal)) heal += x.count; else other += x.count; }
            f.FoodHeal = heal; f.FoodOther = other;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move fork: food failed", e); }
        try
        {
            if (em.HasBuffer<ContainedObjectsBuffer>(player))
            {
                var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
                int a = AIInventory.MainStart(server, player), b = AIInventory.MainEnd(server, player), free = 0;
                for (int i = Math.Max(0, a); i < b && i < buf.Length; i++) if (buf[i].objectID == ObjectID.None) free++;
                f.BagFree = free;
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move fork: bag failed", e); }
        try
        {
            GearItem best = default; bool has = false;
            foreach (var g in AIGearState.Read(server, player))
            {
                if (g.Role != GearRole.Pick && g.Role != GearRole.MiningWeapon) continue;
                if (!has || g.Held && !best.Held || g.Held == best.Held && g.Amount > best.Amount) { best = g; has = true; }
            }
            if (has) { f.PickNow = best.Amount; f.PickMax = best.Max; }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move fork: pick failed", e); }
        try
        {
            var b = AIBase.WorldBase();
            if (b.set) { f.BaseSet = true; f.BaseX = b.x; f.BaseY = b.y; f.BaseDist = (int)Math.Round(math.distance(o.pos.xz, new float2(b.x, b.y))); }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move fork: base failed", e); }
        if (Goal.startTime > 0f && now >= Goal.startTime) f.Since = now - Goal.startTime;
        try { f.New60 = run.Log.New60(now, AIMemory.SeenCount); } catch { }
        try
        {
            var area = areas?.AreaAt(at);
            f.Room = AITravel.AreaId(area);
            if (f.Room != 0) { f.RoomCells = area.Count; f.RoomVisit = AITravel.AreaVisits(f.Room); }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("move fork: room failed", e); }
        try { f.Watch = NoProgressNow.Stalled ? 1 : 0; } catch { }
        int near = 0; foreach (var e in o.enemies) if (e.dist <= MoveForkLog.EnemyTiles) near++;
        f.Enemies = near;
        return f;
    }
}
