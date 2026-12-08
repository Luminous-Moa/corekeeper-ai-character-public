// AITunnel — extracted from the existing implementation; behavior and state ownership are unchanged.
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

// --------------------------------------------------------------------------------------------- tunnel planning

public class TunnelPlan
{
    public List<int2> path = new List<int2>();          // tiles after the start, ending at the target
    public List<(int2 p, ObjectID obj, int hits)> walls = new List<(int2, ObjectID, int)>();
    // 2026-11-08 (AIPathBreak): route tiles in walls that are a big root (RootSkill) or a natural object (BreakSkill), not a wall
    public Dictionary<int2, (PathBreak kind, Entity e)> breaks = new Dictionary<int2, (PathBreak, Entity)>();
    public int totalHits;
    public int toolShortSeen;                           // undiggable walls observed by this search
    public bool sharedSearch;                           // diagnostic counts cover the shared search, not a target prefix
    public int toolShortRed;                            // lowest damage reduction among them (the easiest blocking wall; 0 = none)
    public ObjectID toolShortExample = ObjectID.None;
    public int damage, miningEffect;
    public string damageNote = "";
    public bool edgeRoute;      // 검수 E1: no way without mining the base edge (the second pass); the options say so
    public int edgeClosed;      // edge walls closed in the first pass
    public float searchMs;      // the search time (both passes)
    public int passes = 1;      // searches run (1 or 2)
    public bool firstCapped;    // first pass (edge closed) stopped at its search cap
    public bool walkOnly;       // planned over open tiles only (no wall, root or object to break); walls is empty
    public bool noExplosive;    // 폭발 벽 2차 C4 (detonate2-design 3절): planned with explosive walls closed (a way round them)
    // 모드성능 S4 (설계 2-A, AIWindowLeg): the target is outside the decision window (81×81 round the start). path is the exact first
    // leg to the window's edge tile gate; the rest is estimated: estRestTiles, the straight 4-way distance from the gate (B1). Not
    // proof of a way to the target — that is known only by going (사용자 결정 pol.choice-no-cut: a far target stays a choice).
    public bool partial;
    public int2 gate;
    public int estRestTiles;
    public bool legTurned;      // S5: the gate is off the last leg's direction (a better one by more than AIWindowLeg.TurnGain)
    public int legTaboo;        // S5: the window's edge tiles that carried the taboo cost (places this walk backed out of)
    // S4: a target inside the window with no way in it while the search reached the window's edge (a way round outside is not
    // looked at; the reason says so)
    public bool windowCut;
    // farleg (design-3-farleg 4-1, 6-5): the front gate (AIWindowLeg.FrontJob, the (c) rule) computed on the same finished search, beside
    // the old gate; it decides the leg (F1). frontRun: it was computed;
    // front: its gate (Found false: none closer); frontFacts: what stops the known ground on the target's side; frontWords: them said
    // (AIWindowLeg.BlockWords); startH: the start's straight-line distance; planDrift: the leg's largest straight-line distance past
    // the walk's closest (the old gate's leg too). gateScore: the old gate's g + h + taboo.
    public bool frontRun;
    public AIWindowLeg.Gate front;
    public AIWindowLeg.Facts frontFacts;
    public string frontWords = "";
    public double startH, planDrift;
    public long gateScore;
    // farleg F1 (사용자 결정 D1~D5): gateFront — the leg's gate is the front gate (else the old edge gate);
    // nearFront — a target inside the window with no way and unseen ground on its side, the leg to the known ground's end (D5);
    // noCloser — a far target with no front gate: the old gate's leg kept as the option's (D3: still a choice, the facts said) and
    // a dig walk stops at once (D2, TunnelSkill.TripLeg); FrontAtEdge — the front gate is on the window's edge (the rest is past the
    // window, not unseen ground)
    public bool gateFront, nearFront, noCloser, FrontAtEdge;
    public bool oldAway;   // 검수 M5: noCloser — the old gate is farther from the target than the start (the leg goes away)
    // crossfill X2 (2026-11-24 물건너기 설계 3-4, B1): the route tiles filled with a block on the way (water, pit, lava; PathBreak.Fill), in
    // route order — apart from walls: walls / totalHits / BlockSummary keep their meaning (what is dug or broken) for every consumer.
    // Empty unless the batch had fill caps. noFill: planned with the fill tiles closed (3-3: the blocks short).
    // fillNote: the blocks-short fact of this plan (3-3, X4; "" none)
    // 검수 S10 (HEAD: 끔 할당 줄임 — 0은 아님: TunnelPlan·PlanJob에 참조 필드 하나씩, 재검수 확인): one shared empty list until the first fill tile (FillNext makes the plan its own) — never added to
    internal static readonly List<(int2 p, FillKind kind)> NoFills = new List<(int2, FillKind)>(0);
    // (검수 S10: the fill fields live in one object made only when a plan has any)
    private sealed class FillExtra { public List<(int2 p, FillKind kind)> fills = NoFills; public bool noFill; public string note = ""; public int bag; public List<int2> stale; }
    private FillExtra _fx;
    private FillExtra Fx => _fx ?? (_fx = new FillExtra());
    public List<(int2 p, FillKind kind)> fills { get => _fx?.fills ?? NoFills; set { if (_fx != null || !ReferenceEquals(value, NoFills)) Fx.fills = value; } }
    public bool noFill { get => _fx != null && _fx.noFill; set { if (value || _fx != null) Fx.noFill = value; } }
    public string fillNote { get => _fx?.note ?? ""; set { if (!string.IsNullOrEmpty(value) || _fx != null) Fx.note = value ?? ""; } }
    public int FillsOf(FillKind k) { int n = 0; foreach (var f in fills) if (f.kind == k) n++; return n; }
    // mapwhy (2026-11-25 막힘까닭 설계 4-2): the route tiles priced StaleCost (out of view, last seen blocked by a reason the layers show or by critters,
    // walkable now: PlanBatch.ReadFact StaleOpen), in route order — the walk stops before each until it is seen (WalkableUpTo). None without fill caps
    public int staleOpen => _fx?.stale?.Count ?? 0;
    public IReadOnlyList<int2> StaleTiles => (IReadOnlyList<int2>)_fx?.stale ?? Array.Empty<int2>();
    internal void AddStale(int2 t) { var x = Fx; (x.stale ?? (x.stale = new List<int2>())).Add(t); }
    // 검수 I1 (HEAD 결정): an open walk — nothing to mine or break and nothing to fill;
    // mapwhy (설계 4-2, 검수 I2): and no tile only guessed open (stale-open: not an open way until seen)
    public bool Open => walls.Count == 0 && fills.Count == 0 && staleOpen == 0;
    // mapwhy 검수 중요 1 (2026-11-25 review.md): a way whose only obstacles are tiles guessed open (nothing to mine, break or fill) — neither an open
    // way nor a dig. Off: never (staleOpen 0)
    public bool StaleOnly => staleOpen > 0 && walls.Count == 0 && fills.Count == 0;
    // the way an option says for such a dig plan: the open way round when one is known (open: OpenPlanC's walk-only plan), else the plan itself
    // (StaleOnly: said by StaleWalkWords). Any other plan as it is
    public static TunnelPlan OpenOrStale(TunnelPlan dig, Func<TunnelPlan> open)
    {
        if (dig == null || !dig.StaleOnly) return dig;
        var o = open?.Invoke();
        return o != null && o.Open ? o : dig;
    }
    // the option's words of a StaleOnly way (no open way known): what the walk does — to the guessed tile, look, on or plan again
    public string StaleWalkWords() => $"아는 열린 길은 없음. 길 {path.Count}칸 가운데 {staleOpen}칸은 화면 밖에서 막혔다고 기억했으나 지금은 걷는 칸으로 읽히는 칸 — 그 앞까지 걸어 가서 보고 열려 있으면 지나감(막혀 있으면 다른 길을 다시 계산), 부술 것·메울 칸 없음, 예상 약 {EstimatedSeconds:F0}초";
    // crossfill2 F1 (실기 3 P1:2410→2416): a front gate's leg that ends in a pocket — the known ground stops at shut ground (water not
    // filled, tool-short walls, blocked tiles), no unseen ground and no window edge next to its end (Gate.Open false). Nothing past its end is
    // known to walk
    public bool ShutLeg => partial && gateFront && !front.Open;
    // crossfill2 F1: the walking retreat's open way — the open plan (OpenPlanC), not a pocket's leg unless the home map (the way the retreat
    // walks, RetreatSkill.NextLeg) has my open way to the point (homeReady)
    public static bool WalkOpen(TunnelPlan open, bool homeReady) => open != null && (!open.ShutLeg || homeReady);
    // crossfill2 검수5 I1 (HEAD 결정 2026-11-25): a pocket's leg (ShutLeg) keeps beside it the old edge gate's leg of the same search
    // (PlanJob.FrontDone, built at the job's end with its walls / fills); null: no old edge gate (or not a pocket's leg). shutEdge:
    // this plan is that leg (its front gate, front / frontWords, is the pocket's end: FarNote says so; the retreat walks to its gate)
    public TunnelPlan edgeLeg;
    public bool shutEdge;
    // the retreats' leg: a pocket's leg goes back to the old edge leg when that leg mines and breaks nothing (the fill retreat may fill on it),
    // else the pocket's leg as it is
    public TunnelPlan RetreatLeg => ShutLeg && edgeLeg != null && edgeLeg.walls.Count == 0 && edgeLeg.breaks.Count == 0 ? edgeLeg : this;
    // the walking retreat's leg from OpenPlanC's answer (the same rule for the option and RetreatSkill.OldLeg): a pocket's leg → the old edge
    // leg when it walks open; a dig plan's (open, but its old leg mines or fills) → the walk-only plan's (walkOnly: asked only then, null: none —
    // the pocket's leg stays: no open way)
    public static TunnelPlan RetreatWalk(TunnelPlan open, Func<TunnelPlan> walkOnly)
    {
        if (open == null || !open.ShutLeg) return open;
        var e = open.RetreatLeg;
        if (!ReferenceEquals(e, open) && e.Open) return e;
        if (open.walkOnly) return open;
        var w = walkOnly?.Invoke();
        if (w == null) return open;
        var we = w.RetreatLeg;
        return we.Open ? we : w;
    }
    // RetreatSkill.OldLeg: its dig plan asks the walk-only plan too — not open, or an open pocket's leg whose old leg
    // does not walk open
    public static bool RetreatWantsWalk(TunnelPlan dig) => dig != null && (!dig.Open || dig.ShutLeg && !dig.walkOnly && ReferenceEquals(RetreatWalk(dig, null), dig));
    // crossfill2 F2: the retreat that fills (digFillOnly) — the plan fills water / pits, mines no wall and breaks nothing, and is quicker than the
    // walking retreat's open way (null: none, WalkOpen false)
    public static bool FillRetreat(TunnelPlan fill, TunnelPlan open) => fill != null && fill.fills.Count > 0 && fill.walls.Count == 0 && fill.breaks.Count == 0
        && (open == null || fill.EstimatedSeconds < open.EstimatedSeconds);
    // the blocks of a way that is not open, said: BlockCount and the fill tiles ("" none)
    public string BlockCountFill() => BlockCount() + (fills.Count > 0 ? $"·{AIFillCross.Label} {fills.Count}개" : "");
    public int fillBag { get => _fx?.bag ?? 0; set { if (value != 0 || _fx != null) Fx.bag = value; } }   // crossfill X4: the bag's fill items when planned
    // crossfill X4 (3-4a, 5절): the option's fill part — " 물 2칸 메우고 지나감(블록 2개 씀, 가방 30개)." and the blocks-short fact; "" with no
    // fill tile and no fact (no fill caps: every sentence without them)
    public string FillNote() => (fills.Count == 0 ? "" : AIFillCross.CrossSentence(FillsOf(FillKind.Water), FillsOf(FillKind.Pit), FillsOf(FillKind.Lava), fillBag)) + fillNote;
    private string FarFills => fills.Count == 0 ? "" : $"·{AIFillCross.Label} {fills.Count}개";   // crossfill X4: beside "부술 것 N개" (walls only)
    private World _riskWorld;
    private int _riskWallCount;
    private string _riskText;
    internal void SetRiskText(World server, string text)
    {
        _riskWorld = server; _riskWallCount = walls.Count; _riskText = text;
    }
    // (S4: a first leg counts the estimated rest as walking tiles)
    // crossfill2 X8 (설계 S7): a fill tile takes FillCost walking tiles (1 of them its step, in path.Count already); no fill tile: as before
    public int TotalEst => partial ? path.Count + estRestTiles : path.Count;
    public float EstimatedSeconds => AIMoveEstimate.Seconds(path.Count + (partial ? estRestTiles : 0) + fills.Count * (AIFillCross.FillCost - 1), totalHits);
    // 모드성능 S4 (설계 2-A "후보 설명: 첫 구간 N칸·벽 M개는 계산, 그 뒤 약 K칸은 … 어림"): a far target's sentence; "" otherwise
    // (검수 3 M5: K is |dx|+|dy| from the gate — said as the tiles across and up, not a straight-line distance)
    // farleg F1: a front gate says where the leg ends and what lies past it (검수 M1: by the gate's own fact — unseen ground / the
    // window's edge next to it, else the known ground ends there); no front gate says no known tile is closer (D3) — "away" only when
    // the old leg goes away (검수 M5), the dig walk's stop only for a dig walk (digWalk false: a flight, which walks the home map)
    public string FarNote(bool digWalk = true) => !partial ? ""
        : noCloser ? $" 먼 목표(판단 창 {AIWindowLeg.Radius}칸 밖) — {AIWindowLeg.NoCloserHead}({frontWords})."
            + (oldAway ? $" 위 길 {path.Count}칸은 목표에서 멀어지는 쪽" : $" 위 길 {path.Count}칸은 목표 쪽으로 {AIWindowLeg.ProgressMin}칸 넘게 가까워지지 않거나 헤맴 상한(가장 가까웠던 거리 +{AIWindowLeg.DriftTiles}칸)을 넘어 도는 길")
            + (digWalk ? "이라, 파고 가기는 걷지 않고 그 자리에서 멈추고 이 사실을 말함." : "임.")
        : gateFront ? $" {(nearFront ? "판단 창 안 목표지만 아는 길 없음" : $"먼 목표(판단 창 {AIWindowLeg.Radius}칸 밖)")} — 첫 구간 {path.Count}칸(목표 쪽 아는 땅 끝 ({gate.x},{gate.y})까지, 목표까지 직선 {startH:F0}칸 → {front.GateH:F0}칸)·부술 것 {walls.Count}개{FarFills}는 계산, 그 뒤 약 {estRestTiles}칸은 "
            + (FrontAtEdge && !nearFront ? "가로세로 칸 수로 어림(판단 창 밖; 가면서 구간마다 다시 계산)." : front.Open ? "아직 못 본 땅(가서 보고 다시 계산; 캐며 가야 할 수 있음)." : $"아는 길 없음({frontWords}; 가서 보고 다시 계산).")
        : shutEdge ? $" 먼 목표(판단 창 {AIWindowLeg.Radius}칸 밖) — 목표 쪽 아는 땅 끝 ({front.Tile.x},{front.Tile.y})은 막다른 곳({frontWords})이라, 첫 구간 {path.Count}칸은 판단 창 가장자리 ({gate.x},{gate.y})까지·부술 것 {walls.Count}개{FarFills}는 계산, 그 뒤 약 {estRestTiles}칸은 가로세로 칸 수로 어림(막혔는지는 가 봐야 앎; 가면서 구간마다 다시 계산)."
        : $" 먼 목표(판단 창 {AIWindowLeg.Radius}칸 밖) — 첫 구간 {path.Count}칸·부술 것 {walls.Count}개{FarFills}는 계산, 그 뒤 약 {estRestTiles}칸은 가로세로 칸 수로 어림(막혔는지는 가 봐야 앎; 가면서 구간마다 다시 계산).";
    public string RiskText(World server)
    {
        if (_riskText != null && ReferenceEquals(_riskWorld, server) && _riskWallCount == walls.Count) return _riskText;
        var seen = new HashSet<ObjectID>();
        foreach (var w in walls)
            if (seen.Add(w.obj))
            {
                string risk = AIWallData.RiskText(server, w.obj);
                if (risk != "") return risk;
            }
        return "";
    }
    public string WallSummary()
    {
        var d = new Dictionary<ObjectID, int>();
        foreach (var w in walls) { d.TryGetValue(w.obj, out int c); d[w.obj] = c + 1; }
        var s = new List<string>();
        foreach (var kv in d) s.Add($"{kv.Key} {kv.Value}");
        return s.Count == 0 ? "벽 없음" : string.Join(", ", s);
    }
    // 2026-11-08 검수 작은 것 8: what the route breaks, by kind — "벽 2개(DirtWall 2)·뿌리 1개(BigRoot 1)·물체 1개(Pot 1)"
    // (walls holds the big root tiles and the natural objects too; they are not walls). No ids: BlockCount.
    public string BlockSummary() => Blocks(true);
    public string BlockCount() => Blocks(false);
    private string Blocks(bool ids)
    {
        var groups = new[] { (PathBreak.None, "벽"), (PathBreak.RootTile, "뿌리"), (PathBreak.Object, "물체") };
        var parts = new List<string>();
        foreach (var (kind, word) in groups)
        {
            var d = new Dictionary<ObjectID, int>(); int n = 0;
            foreach (var w in walls)
            {
                var k = breaks.TryGetValue(w.p, out var b) ? b.kind : PathBreak.None;
                if (k != kind) continue;
                n++; d.TryGetValue(w.obj, out int c); d[w.obj] = c + 1;
            }
            if (n == 0) continue;
            var s = new List<string>();
            foreach (var kv in d) s.Add($"{kv.Key} {kv.Value}");
            parts.Add(ids ? $"{word} {n}개({string.Join(", ", s)})" : $"{word} {n}개");
        }
        return parts.Count == 0 ? "벽 0개" : string.Join("·", parts);
    }
}

public static partial class AITunnel
{
    // ---- per-character state (multi-AI): every field below lives in one State per AI character (AIAgent.Cur).
    private sealed class State
    {
        public readonly Dictionary<ObjectID, int> ToolBonus = new Dictionary<ObjectID, int>();
        public int LastToolShortRed;
    }
    private static State StateOf(AIAgent a) => a.Get<State>(AISlot.Tunnel);
    private static State S => StateOf(AIAgent.Cur);

    // Mining-effect bonus remembered per held object (filled when the AI holds it); used to plan with the best tool
    // in the hotbar even while it is not held.
    public static Dictionary<ObjectID, int> ToolBonus => S.ToolBonus;
    public static int LastToolShortRed { get => S.LastToolShortRed; set => S.LastToolShortRed = value; }   // reduction of the easiest tool-short wall met by the last Plan (0 = none)

    public static void RecordHeld(World server, Entity player)
    {
        var em = server.EntityManager;
        if (!em.HasComponent<EquippedObjectCD>(player)) return;
        var held = em.GetComponentData<EquippedObjectCD>(player).containedObject.objectID;
        AIWallData.EstimateMiningDamage(server, player, out int eff);
        if (held == ObjectID.None) return;
        if (!ToolBonus.TryGetValue(held, out int old) || old != eff)
        {
            ToolBonus[held] = eff;
            AIMemory.MarkDirty();
            AIPlayerSpikeMod.Log($"TUNNEL: mining bonus while holding {held} = {eff}");
        }
    }

    // 가방상자 검수 2 s5: a mining weapon (LaserDrillTool / LightningGun) never held has no measured bonus, so its walls were
    // priced at bare hands and a pick tier was asked for. Until RecordHeld measures it while held, the game data stands in:
    // the MiningIncrease of the item's level entity (the equip condition the item tooltip shows; AIGameData.LevelEntity).
    // The item alone — the measure while held also counts the player's other mining conditions, so this is the lower one.
    public static bool DataMiningBonus(World server, ObjectID id, int variation, out int bonus)
    {
        bonus = 0;
        if (!AIHandCapabilities.IsMiningWeaponId(id.ToString())) return false;
        try
        {
            var em = server.EntityManager;
            var prefab = AIInventory.Prefab(server, new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = id, variation = variation, amount = 1 } });
            foreach (var e in new[] { AIGameData.LevelEntity(em, prefab, variation, out _), prefab })
            {
                if (e == Entity.Null || !em.Exists(e) || !em.HasBuffer<GivesConditionsWhenEquippedBuffer>(e)) continue;
                var b = em.GetBuffer<GivesConditionsWhenEquippedBuffer>(e, true);
                for (int i = 0; i < b.Length; i++) if (b[i].equipmentCondition.id == ConditionID.MiningIncrease) bonus += b[i].equipmentCondition.value;
                if (bonus > 0) return true;
            }
        }
        catch { }
        bonus = 0; return false;
    }
    // the remembered bonus, else a mining weapon's game-data one (the note says which)
    public static bool KnownBonus(World server, ObjectID id, int variation, out int bonus, out string note)
    {
        note = "";
        if (ToolBonus.TryGetValue(id, out bonus)) { note = $"기억한 캐기 +{bonus}"; return true; }
        if (DataMiningBonus(server, id, variation, out bonus)) { note = $"게임 자료 캐기 +{bonus}(아직 들어 보지 않음)"; return true; }
        return false;
    }
    // Damage the AI will do when MineSkill picks its tool (best pick in the hotbar, else bare hands).
    // wall (가방상자 실기결함 1): false prices a big root — cut with a mining tool, never the beam weapon a wall may use
    public static int PlannedDamage(World server, Entity player, out int eff, out string note, bool wall = true)
    {
        AIMemory.Load(); // remembered tool bonuses come with the per-world memory
        int cur = AIWallData.EstimateMiningDamage(server, player, out eff);
        // the tool HandSlot will take (a pick only in the bag is moved into the hotbar when mining starts)
        if (!AIBody.CanHold(server, player, true, out string tool, out _, wall)) tool = "맨손";
        note = $"도구 {tool}";
        if (Enum.TryParse(tool, out ObjectID toolId) && toolId != ObjectID.None)
        {
            var em = server.EntityManager;
            var held = em.HasComponent<EquippedObjectCD>(player) ? em.GetComponentData<EquippedObjectCD>(player).containedObject.objectID : ObjectID.None;
            if (held == toolId) return cur;
            int variation = 0;   // 검수 2 s5: the carried item's variation (its level) for a mining weapon's game data
            if (em.HasBuffer<ContainedObjectsBuffer>(player)) { var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true); for (int i = 0; i < buf.Length; i++) if (buf[i].objectID == toolId) { variation = buf[i].variation; break; } }
            if (KnownBonus(server, toolId, variation, out int b, out string known)) { eff = b; note += $"({known})"; return 20 + b; }
            note += "(캐기 보너스 모름, 맨손 기준 추정)";
            eff = 0;
            return 20;
        }
        return 20 + (tool == "맨손" ? 0 : eff);
    }

    // 2026-11-08 검수 작은 것 7: the damage BreakSkill breaks a natural object on the route with — the attack weapon it
    // swings (AIBody.WeaponSlotForAttack takes the first working melee weapon), not the pick the walls are priced with
    public static int PlannedBreakDamage(World server, Entity player, int miningDamage, out string note)
    {
        int wd = 0; bool works = false; ObjectID w = ObjectID.None;
        try
        {
            w = AIBody.FindWeapon(server, player, out bool broken);
            works = w != ObjectID.None && !broken && !AIBody.IsBeamWeapon(w) && AIVitals.WeaponData(server, w, out wd, out _);
        }
        catch { works = false; }
        int d = AIPathBreak.ObjectDamage(miningDamage, wd, works);
        // 가방상자 실기결함 1: a beam weapon is not swung at an object (BreakSkill takes the pick; miningDamage is the root / pick damage)
        note = works ? $"물체는 무기 {w}(피해 {wd})" : AIBody.IsBeamWeapon(w) ? $"물체는 광선 무기 {w} 대신 곡괭이 캐기 피해로 추정" : "물체는 쓸 수 있는 무기가 없어 캐기 피해로 추정";
        return d;
    }

    private class Heap
    {
        private readonly List<(int f, int2 p)> _a = new List<(int, int2)>();
        public int Count => _a.Count;
        public void Push(int f, int2 p)
        {
            _a.Add((f, p));
            int i = _a.Count - 1;
            while (i > 0) { int up = (i - 1) / 2; if (_a[up].f <= _a[i].f) break; (_a[up], _a[i]) = (_a[i], _a[up]); i = up; }
        }
        public (int f, int2 p) Pop()
        {
            var top = _a[0];
            var last = _a[_a.Count - 1];
            _a.RemoveAt(_a.Count - 1);
            if (_a.Count > 0)
            {
                _a[0] = last;
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < _a.Count && _a[l].f < _a[m].f) m = l;
                    if (r < _a.Count && _a[r].f < _a[m].f) m = r;
                    if (m == i) break;
                    (_a[m], _a[i]) = (_a[i], _a[m]); i = m;
                }
            }
            return top;
        }
    }

    // Remembered exploration frontier: when nothing within one screen would show a not-yet-seen cell (e.g. at the core,
    // where the seen area reaches farther than a screen in every direction), the nearest places by known route (same
    // costs as Plan: walk 1, diggable wall 1 + 2*hits, only tiles seen now or before) where standing would show
    // unseen cells, one per direction (E/W/N/S of the AI). Uses only the AI's own memory of what it has seen.
    // Remembered-frontier search as a job that can be advanced a few hundred tiles per frame (AIBrain runs it between combat
    // calls, so a ~9000-tile search of 60-100 ms no longer lands in one frame). Main thread only (reads the tile map).
    public sealed class FrontierJob
    {
        private readonly World _server;
        private readonly AITileReader _tr;
        private readonly float3 _pos;
        public readonly int2 Start;
        private readonly int _dmg;
        private readonly Func<int2, bool> _skip;
        private readonly HashSet<int2> _objBlocked;
        private readonly Dictionary<int, (bool ok, int hp, int red)> _wallInfo = new Dictionary<int, (bool, int, int)>();
        private readonly Dictionary<int2, (int2 t, string dir, int nov, int cost)> _best = new Dictionary<int2, (int2, string, int, int)>();
        private readonly Dictionary<int2, int> _cost = new Dictionary<int2, int>();
        private readonly Heap _heap = new Heap();
        private static readonly int2[] Dirs = { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };
        public int Expanded;
        public bool Done;
        public List<(int2 t, string dir, int novelty, int cost)> Result;
        public readonly System.Diagnostics.Stopwatch Time = new System.Diagnostics.Stopwatch();

        public FrontierJob(World server, Entity player, Func<int2, bool> skip)
        {
            _server = server; _skip = skip;
            _tr = new AITileReader(server);
            _pos = AIBody.Pos(server, player);
            Start = AIEdge.StandTile(server, _pos);   // 재실측 결함 2: not a shut door tile it is pressed on
            _dmg = PlannedDamage(server, player, out _, out _);
            try { _objBlocked = AIObjects.BlockedInView(server, player, out _); } catch { _objBlocked = new HashSet<int2>(); }
            _cost[Start] = 0;
            _heap.Push(0, Start);
        }

        private int Cost(int2 t)
        {
            if (!(AIVision.CanSee(_pos, t) || AIMemory.SeenTile(t))) return -1;
            _tr.Read(t, out var cell);   // 칸 읽기 빠른 길: one pass gives the wall and the walkable top (was HasWall, then Walkable)
            if (cell.HasWall)
            {
                if (!_wallInfo.TryGetValue(cell.Wall.tileset, out var wi))
                {
                    bool ok = AIWallData.TryGet(_server, cell.Wall.tileset, out int hp, out int red, out _);
                    wi = (ok, hp, red); _wallInfo[cell.Wall.tileset] = wi;
                }
                return wi.ok && _dmg > wi.red ? 1 + 2 * (int)math.ceil(wi.hp / (float)(_dmg - wi.red)) : -1;
            }
            return cell.Walkable && !_objBlocked.Contains(t) ? 1 : -1;
        }

        // Expands up to n more tiles; true when the search is finished (Result filled).
        public bool Step(int n)
        {
            if (Done) return true;
            Time.Start();
            int until = Expanded + n;
            while (_heap.Count > 0 && Expanded < until)
            {
                var (f, c) = _heap.Pop();
                if (_cost.TryGetValue(c, out int cc) && f > cc) continue;
                Expanded++;
                int2 v = c - Start;
                if (!_skip(c))   // every other tile is enough to find a frontier
                {
                    string dir = math.abs(v.x) >= math.abs(v.y) ? (v.x > 0 ? "동" : "서") : (v.y > 0 ? "북" : "남");
                    if (!_best.ContainsKey(c))
                    {
                        int nov = AIMemory.Novelty(c);
                        if (nov > 0) _best[c] = (c, dir, nov, f);
                    }
                }
                foreach (var d in Dirs)
                {
                    if ((d.x > 0 && c.x == int.MaxValue) || (d.x < 0 && c.x == int.MinValue) || (d.y > 0 && c.y == int.MaxValue) || (d.y < 0 && c.y == int.MinValue)) continue;
                    int2 nb = c + d;
                    int k = Cost(nb);
                    if (k < 0) continue;
                    int ng = f + k;
                    if (_cost.TryGetValue(nb, out int og) && og <= ng) continue;
                    _cost[nb] = ng;
                    _heap.Push(ng, nb);
                }
            }
            Time.Stop();
            // Continue next frame until the finite observed/remembered graph is exhausted.
            // The per-frame n remains the CPU budget; a partial search is never reported as complete.
            if (_heap.Count > 0) return false;
            Done = true;
            Result = new List<(int2, string, int, int)>();
            foreach (var kv in _best) Result.Add((kv.Value.t, kv.Value.dir, kv.Value.nov, kv.Value.cost));
            Result.Sort((a, b) => a.Item4.CompareTo(b.Item4));
            return true;
        }
    }

    // Cheapest route from the AI's tile to `target` through known tiles (seen now or before). A walkable tile costs 1,
    // a diggable wall 1 + 2*hits. Returns null with `reason` when there is none.
    // damageOverride > 0: TEST ONLY (/ai plan x z N) — plan as if the next hit did N damage, to see tool-short avoidance.
    public const int DoorStepCost = AITunnelSearch.DoorStepCost;   // 실게임 D1: an own / my door tile on a dig route
    // allowEdge (우회 사실): plan with the edge walls open (one pass, the old search) — the "mine the edge" option's walk
    public static int Calls, TwoPass;   // Plan calls and two-pass searches since the last reset (AIBrain counts them per build)
    // walkOnly: an open known route only — no wall to mine and no root / object to break. For the
    // consumers that only walk (the retreat) or that ask "is there an open way" (the dig options): the dig plan may
    // prefer breaking a jar to a longer open detour, and its walls count is then no answer to "is there an open way".
    // One local search (never the shared trees); the edge policy does not apply (no wall is opened).
    // 3-지연.md: timed for the frame profiler (AIFrameProf); a whole route search in one call
    // noExplosive (폭발 벽 2차 C4): an explosive wall is no way (cost -1): the way round them, or none. One local search.
    // closeWall (이동탐험 커밋 5 재검수 K3): a wall it returns true for is no way (cost -1), like noExplosive; null: none (as before)
    // 모드성능 S0 (PLAN-SYNC): each call is counted by its call site (the caller's file and line, or the site a wrapper passes on)
    // 모드성능 S4: in the decision window round the body's tile (PlanBatch.WindowRadius); a far target gets its first leg (partial)
    public static TunnelPlan Plan(World server, Entity player, int2 target, out string reason, int damageOverride = -1, bool allowEdge = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null,
        AILegHint legHint = null, Func<int2, bool> banFill = null,
        [System.Runtime.CompilerServices.CallerFilePath] string callerFile = "", [System.Runtime.CompilerServices.CallerLineNumber] int callerLine = 0)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        try { using (AIFrameProf.S("tunnel.plan")) return PlanImpl(server, player, target, out reason, damageOverride, allowEdge, walkOnly, noExplosive, closeWall, legHint, banFill); }
        finally { AIFrameProf.PlanSyncAdd(callerFile, callerLine, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); }
    }
    private static TunnelPlan PlanImpl(World server, Entity player, int2 target, out string reason, int damageOverride, bool allowEdge, bool walkOnly, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, AILegHint legHint = null, Func<int2, bool> banFill = null)
    {
        var job = BeginPlan(server, player, target, damageOverride, allowEdge, walkOnly, noExplosive, closeWall, legHint, banFill);
        job.RunUntilDone();
        reason = job.Reason;
        return job.Result;
    }

    public static PlanJob BeginPlan(World server, Entity player, int2 target, int damageOverride = -1, bool allowEdge = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, AILegHint legHint = null, Func<int2, bool> banFill = null) =>
        new PlanJob(server, player, target, damageOverride, allowEdge, walkOnly, noExplosive, closeWall, legHint, banFill);

    public static PlanJob BeginBodyPlan(World server, Entity player, float3 at, int2 target, int damageOverride = -1, bool allowEdge = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, AILegHint legHint = null, Func<int2, bool> banFill = null) =>
        new PlanJob(new PlanBatch(server, player, at, false), target, damageOverride, allowEdge, true, false, walkOnly, noExplosive, closeWall, legHint, false, banFill);

    // 할당줄이기 alloc1 (impl-5.md A1·A2): the decision preparation's batch takes its tile tables and its merged expansions'
    // parts from pools; the preparation gives them back (Release) when it is done with the batch. A body plan's batch does not.
    public static PlanBatch BeginBatch(World server, Entity player, float3? capturedPos = null) =>
        new PlanBatch(server, player, capturedPos, false, pooled: true);

}
