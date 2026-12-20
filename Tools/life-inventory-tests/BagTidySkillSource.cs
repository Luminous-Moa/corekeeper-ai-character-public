// Verbatim BagTidySkill extracted from AIBrain.MoveScript.cs (ExtractBagTidy.ps1).
using System;
using System.Collections.Generic;
using Unity.Entities;

public sealed class BagTidySkill : AISkill
{
    private readonly List<BagSlot> _before = new List<BagSlot>();
    private int _hotFrom, _hotTo, _i, _back; private bool _sorted, _runningMarked;
    private List<TidyMove> _plan; private InventorySkill _sub; private string _nothing = "", _sortEnd = "";
    private readonly List<string> _skipped = new List<string>();
    private readonly bool? _knownFull;
    public bool IsAuto { get; }
    public bool EnteredStart { get; private set; }
    public override bool SuppressFailureReport => IsAuto;
    public BagTidySkill(int goalRev) { Name = "무덤 뒤 가방 정렬"; string rawKey = MoveRunState.TidyKeyHead + goalRev; SetWorkKey(rawKey, FailureWorkKeyFact.Named(rawKey, MoveRunState.TidyKeyHead + "#")); }
    private BagTidySkill(string name, string key, bool isAuto, bool? knownFull = null) { Name = name; SetWorkKey(key, FailureWorkKeyFact.Plain(key)); IsAuto = isAuto; _knownFull = knownFull; }
    public static BagTidySkill Auto(bool? knownFull = null) => new BagTidySkill("자동 가방 정렬", "auto_bag_tidy", true, knownFull);

    private static List<BagSlot> ReadSlots(World w, Entity p, IEnumerable<int> slots)
    {
        var l = new List<BagSlot>();
        foreach (int i in slots) if (AIInventory.Read(w, p, i, out var x)) l.Add(new BagSlot(i, (int)x.objectID, x.variation, AIInventory.Quantity(x)));
        return l;
    }

    private void RecordFailure(string normKey, string shape, string reason, IReadOnlyList<string> targets, float now)
    {
        if (!IsAuto) AIPlanner.RecordFailure(Name, normKey, shape, reason, targets, AIBrain.Goal != null && AIBrain.Goal.IsReal ? AIBrain.Goal.Text : "", now);
    }

    public override bool Start(World server, Entity player, float now)
    {
        EnteredStart = true;
        _runningMarked = true;
        AIBrain.NoteBagTidyStart(server, player, _knownFull);
        try
        {
            _hotFrom = AIInventory.MainStart(server, player); _hotTo = Math.Min(10, AIInventory.MainEnd(server, player));
            var hot = new List<int>(); for (int i = _hotFrom; i < _hotTo; i++) hot.Add(i);
            _before.AddRange(ReadSlots(server, player, hot));
            Facts.Add("hotbar before: " + string.Join(" ", _before.FindAll(b => b.Id != 0).ConvertAll(b => $"{b.Slot}:{(ObjectID)b.Id}x{b.Amount}")));
            var sort = AIInventoryBulk.Moves(server, player, "bag", Entity.Null, sortOnly: true).Find(m => m.mode == "sort_bag");
            if (sort == null) { _nothing = AIInventoryBulk.Stale(server, player, new AIInventoryMove { mode = "sort_bag", fromEntity = player, toEntity = player }) ?? "정렬 선택지 없음"; return true; }
            sort.goal = null;
            _sub = new InventorySkill(sort, autoBagSort: IsAuto);
            if (!_sub.Start(server, player, now))
            {
                var wk = _sub.ResolveWorkKey(); var rf = _sub.ResolveFailure();
                RecordFailure(wk.NormalizedKey, rf.Shape, rf.Text, _sub.ResolveTargets(), now);
                _nothing = _sub.Reason; _sub = null;
            }
            return true;
        }
        catch
        {
            _runningMarked = false;
            AIBrain.NoteBagTidyEnd();
            throw;
        }
    }

    public override BodyInput Tick(World server, Entity player, float now)
    {
        if (!_sorted)
        {
            if (_sub == null) return Finish(SkillStatus.Done, "가방 정렬 안 함: " + _nothing);
            var input = _sub.Tick(server, player, now);
            if (_sub.Status == SkillStatus.Running) return input;
            if (_sub.Status == SkillStatus.Failed)
            {
                var wk = _sub.ResolveWorkKey(); var rf = _sub.ResolveFailure();
                RecordFailure(wk.NormalizedKey, rf.Shape, rf.Text, _sub.ResolveTargets(), now);
            }
            _sortEnd = $"{_sub.Status}: {_sub.Reason}"; Facts.AddRange(_sub.Facts); _sub.Cleanup(server); _sub = null; _sorted = true;
            _plan = MoveTidyRules.Restore(_before, ReadSlots(server, player, AIInventory.CarriedSlots(server, player)), _hotFrom, _hotTo);
            AIPlayerSpikeMod.Log($"SKILL {Name}: sort {_sortEnd}; hotbar back {_plan.Count} [{string.Join(", ", _plan.ConvertAll(m => m.ToString()))}]");
        }
        if (_sub != null)
        {
            var input = _sub.Tick(server, player, now);
            if (_sub.Status == SkillStatus.Running) return input;
            var s = _sub; _sub = null; s.Cleanup(server);
            if (s.Status == SkillStatus.Failed)
            {
                var m0 = _plan[_i - 1]; var wk = s.ResolveWorkKey(); var rf = s.ResolveFailure();
                RecordFailure(wk.NormalizedKey, $"{m0.Shape()} {rf.Shape}", $"{m0} {rf.Text}", s.ResolveTargets(), now);
            }
            if (s.Status == SkillStatus.Done) _back++; else _skipped.Add($"{_plan[_i - 1]} {s.Reason}");
            return BodyInput.Idle;
        }
        while (_i < _plan.Count)
        {
            var m = _plan[_i++];
            if (IsAuto && (AIBrain.GoalPinsSlot(AIBrain.Goal, m.From) || AIBrain.GoalPinsSlot(AIBrain.Goal, m.To)))
            {
                _skipped.Add($"{m} 지목 칸 보호로 건너뜀");
                continue;
            }
            var move = AIInventory.MenuMoves(server, player, player, m.From, "move", Entity.Null, Entity.Null, "", m.Swap ? 1 : m.Count).Find(x => x.to == m.To && x.swap == m.Swap);
            if (move == null)
            {
                string rawKey = $"bagtidy:{m}"; string mShape = m.Shape();
                RecordFailure($"bagtidy:{mShape}", $"{mShape} 옮기기 선택지 없음", $"{m} 옮기기 선택지 없음", new[] { AIFailureText.TrimKeyTarget(rawKey) }, now);
                _skipped.Add($"{m} 옮기기 선택지 없음"); continue;
            }
            move.goal = null;
            _sub = new InventorySkill(move, tidyRestore: true);
            if (!_sub.Start(server, player, now))
            {
                string rawKey = $"bagtidy:{m}"; string mShape = m.Shape(); var rf = _sub.ResolveFailure();
                string tgt = !string.IsNullOrEmpty(rf.ReasonTarget) ? rf.ReasonTarget : AIFailureText.TrimKeyTarget(rawKey);
                RecordFailure($"bagtidy:{mShape}", $"{mShape} {rf.Shape}", $"{m} {rf.Text}", new[] { tgt }, now);
                _skipped.Add($"{m} {_sub.Reason}"); _sub = null; continue;
            }
            return BodyInput.Idle;
        }
        return Finish(SkillStatus.Done, $"가방 정렬 {_sortEnd}; 핫바에서 빠진 {_plan.Count}칸 가운데 {_back}칸 되돌림{(_skipped.Count > 0 ? " (못 한 것: " + string.Join("; ", _skipped) + ")" : "")}");
    }

    public override void Cleanup(World server)
    {
        try
        {
            if (_sub != null) { var sub = _sub; _sub = null; sub.Cleanup(server); }
        }
        finally
        {
            if (_runningMarked) { _runningMarked = false; AIBrain.NoteBagTidyEnd(); }
        }
    }
}
