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
    public int passes = 1;      // 우회 사실: searches run (1 or 2)
    public bool firstCapped;    // 재검수 G3: the first pass (edge closed) stopped at its search cap
    public TunnelPlan alt;      // 우회 사실: the edge way when it is DetourGainTiles shorter than this (long) door way, else null
    public bool walkOnly;       // 2026-11-08 검수 F1: planned over open tiles only (no wall, root or object to break); walls is empty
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
    // farleg F0 (design-3-farleg 4-1, 6-5): the front gate (AIWindowLeg.FrontJob, the (c) rule) computed on the same finished search —
    // beside the old gate on a walk's far plan (logged only: TUNNEL-SEG), or deciding with farleg on (F1). frontRun: it was computed;
    // front: its gate (Found false: none closer); frontFacts: what stops the known ground on the target's side; frontWords: them said
    // (AIWindowLeg.BlockWords); startH: the start's straight-line distance; planDrift: the leg's largest straight-line distance past
    // the walk's closest (the old gate's leg too). gateScore: the old gate's g + h + taboo.
    public bool frontRun;
    public AIWindowLeg.Gate front;
    public AIWindowLeg.Facts frontFacts;
    public string frontWords = "";
    public double startH, planDrift;
    public long gateScore;
    // farleg F1 (AIPlayers/farleg.on; 사용자 결정 D1~D5): gateFront — the leg's gate is the front gate (else the old edge gate);
    // nearFront — a target inside the window with no way and unseen ground on its side, the leg to the known ground's end (D5);
    // noCloser — a far target with no front gate: the old gate's leg kept as the option's (D3: still a choice, the facts said) and
    // a dig walk stops at once (D2, TunnelSkill.TripLeg); FrontAtEdge — the front gate is on the window's edge (the rest is past the
    // window, not unseen ground)
    public bool gateFront, nearFront, noCloser, FrontAtEdge;
    public bool oldAway;   // 검수 M5: noCloser — the old gate is farther from the target than the start (the leg goes away)
    // crossfill X2 (2026-11-24 물건너기 설계 3-4, B1): the route tiles filled with a block on the way (water, pit, lava; PathBreak.Fill), in
    // route order — apart from walls: walls / totalHits / BlockSummary keep their meaning (what is dug or broken) for every consumer.
    // Empty unless the batch had fill caps (AIPlayers/crossfill.on). noFill: planned with the fill tiles closed (3-3: the blocks short).
    // fillNote: the blocks-short fact of this plan (3-3, X4; "" none)
    // 검수 S10 (HEAD: 끔 할당 줄임 — 0은 아님: TunnelPlan·PlanJob에 참조 필드 하나씩, 재검수 확인): one shared empty list until the first fill tile (FillNext makes the plan its own) — never added to
    internal static readonly List<(int2 p, FillKind kind)> NoFills = new List<(int2, FillKind)>(0);
    // (검수 S10: the fill fields live in one object made only when a plan has any — the switch off makes none)
    private sealed class FillExtra { public List<(int2 p, FillKind kind)> fills = NoFills; public bool noFill; public string note = ""; public int bag; public List<int2> stale; }
    private FillExtra _fx;
    private FillExtra Fx => _fx ?? (_fx = new FillExtra());
    public List<(int2 p, FillKind kind)> fills { get => _fx?.fills ?? NoFills; set { if (_fx != null || !ReferenceEquals(value, NoFills)) Fx.fills = value; } }
    public bool noFill { get => _fx != null && _fx.noFill; set { if (value || _fx != null) Fx.noFill = value; } }
    public string fillNote { get => _fx?.note ?? ""; set { if (!string.IsNullOrEmpty(value) || _fx != null) Fx.note = value ?? ""; } }
    public int FillsOf(FillKind k) { int n = 0; foreach (var f in fills) if (f.kind == k) n++; return n; }
    // mapwhy (2026-11-25 막힘까닭 설계 4-2): the route tiles priced StaleCost (out of view, last seen blocked by a reason the layers show or by critters,
    // walkable now: PlanBatch.ReadFact StaleOpen), in route order — the walk stops before each until it is seen (WalkableUpTo). None with the switch off
    public int staleOpen => _fx?.stale?.Count ?? 0;
    public IReadOnlyList<int2> StaleTiles => (IReadOnlyList<int2>)_fx?.stale ?? Array.Empty<int2>();
    internal void AddStale(int2 t) { var x = Fx; (x.stale ?? (x.stale = new List<int2>())).Add(t); }
    // 검수 I1 (HEAD 결정): an open walk — nothing to mine or break and nothing to fill (with the switch off: walls.Count == 0, as before);
    // mapwhy (설계 4-2, 검수 I2): and no tile only guessed open (stale-open: not an open way until seen)
    public bool Open => walls.Count == 0 && fills.Count == 0 && staleOpen == 0;
    // mapwhy 검수 중요 1 (2026-11-25 review.md): a way whose only obstacles are tiles guessed open (nothing to mine, break or fill) — neither an open
    // way nor a dig. Off: never (staleOpen 0)
    public bool StaleOnly => staleOpen > 0 && walls.Count == 0 && fills.Count == 0;
    // the way an option says for such a dig plan: the open way round when one is known (open: OpenPlanC's walk-only plan), else the plan itself
    // (StaleOnly: said by StaleWalkWords). Any other plan as it is (off: always)
    public static TunnelPlan OpenOrStale(TunnelPlan dig, Func<TunnelPlan> open)
    {
        if (dig == null || !dig.StaleOnly) return dig;
        var o = open?.Invoke();
        return o != null && o.Open ? o : dig;
    }
    // the option's words of a StaleOnly way (no open way known): what the walk does — to the guessed tile, look, on or plan again
    public string StaleWalkWords() => $"아는 열린 길은 없음. 길 {path.Count}칸 가운데 {staleOpen}칸은 화면 밖에서 막혔다고 기억했으나 지금은 걷는 칸으로 읽히는 칸 — 그 앞까지 걸어 가서 보고 열려 있으면 지나감(막혀 있으면 다른 길을 다시 계산), 부술 것·메울 칸 없음, 예상 약 {EstimatedSeconds:F0}초";
    // crossfill2 F1 (실기 3 P1:2410→2416, far leg on): a front gate's leg that ends in a pocket — the known ground stops at shut ground (water not
    // filled, tool-short walls, blocked tiles), no unseen ground and no window edge next to its end (Gate.Open false). Nothing past its end is
    // known to walk. Far leg off (farleg.old): never (gateFront false — the old edge gate, as before)
    public bool ShutLeg => partial && gateFront && !front.Open;
    // crossfill2 F1: the walking retreat's open way — the open plan (OpenPlanC), not a pocket's leg unless the home map (the way the retreat
    // walks, RetreatSkill.NextLeg) has my open way to the point (homeReady). Far leg off: open == null as before
    public static bool WalkOpen(TunnelPlan open, bool homeReady) => open != null && (!open.ShutLeg || homeReady);
    // crossfill2 검수5 I1 (HEAD 결정 2026-11-25): a pocket's leg (ShutLeg) keeps beside it the old edge gate's leg of the same search — the leg far
    // leg off gives (PlanJob.FrontDone, built at the job's end with its walls / fills); null: no old edge gate (or not a pocket's leg). shutEdge:
    // this plan is that leg (its front gate, front / frontWords, is the pocket's end: FarNote says so; the retreat walks to its gate)
    public TunnelPlan edgeLeg;
    public bool shutEdge;
    // the retreats' leg: a pocket's leg goes back to the old edge leg when that leg mines and breaks nothing (the fill retreat may fill on it),
    // else the pocket's leg as it is. Far leg off: this plan (no ShutLeg)
    public TunnelPlan RetreatLeg => ShutLeg && edgeLeg != null && edgeLeg.walls.Count == 0 && edgeLeg.breaks.Count == 0 ? edgeLeg : this;
    // the walking retreat's leg from OpenPlanC's answer (the same rule for the option and RetreatSkill.OldLeg): a pocket's leg → the old edge
    // leg when it walks open; a dig plan's (open, but its old leg mines or fills) → the walk-only plan's (walkOnly: asked only then, null: none —
    // the pocket's leg stays: no open way). Far leg off: open as it is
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
    // RetreatSkill.OldLeg: its dig plan asks the walk-only plan too — not open (as before), or (far leg on) an open pocket's leg whose old leg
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
    // fill tile and no fact (the switch off: every sentence as before)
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

public static class AITunnel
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
    public static int Calls, TwoPass;   // 우회 사실: Plan calls and two-pass searches since the last reset (AIBrain counts them per build)
    // detourCheck (검수 H1): the detour check (the edge way searched beside a long first way, plan.alt) — only the walks
    // whose options offer the edge way (goto / place, home, the enemy dig: PlanC detour); all else (and the dig skill's own
    // replans) only fall back to the edge when there is no other way
    // walkOnly (2026-11-08 검수 F1): an open known route only — no wall to mine and no root / object to break. For the
    // consumers that only walk (the retreat) or that ask "is there an open way" (the dig options): the dig plan may
    // prefer breaking a jar to a longer open detour, and its walls count is then no answer to "is there an open way".
    // One local search (never the shared trees); the edge policy does not apply (no wall is opened).
    // 3-지연.md: timed for the frame profiler (AIFrameProf); a whole route search in one call
    // noExplosive (폭발 벽 2차 C4): an explosive wall is no way (cost -1): the way round them, or none. One local search.
    // closeWall (이동탐험 커밋 5 재검수 K3): a wall it returns true for is no way (cost -1), like noExplosive; null: none (as before)
    // 모드성능 S0 (PLAN-SYNC): each call is counted by its call site (the caller's file and line, or the site a wrapper passes on)
    // 모드성능 S4: in the decision window round the body's tile (PlanBatch.WindowRadius); a far target gets its first leg (partial)
    public static TunnelPlan Plan(World server, Entity player, int2 target, out string reason, int damageOverride = -1, bool allowEdge = false, bool detourCheck = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null,
        AILegHint legHint = null,
        [System.Runtime.CompilerServices.CallerFilePath] string callerFile = "", [System.Runtime.CompilerServices.CallerLineNumber] int callerLine = 0)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        try { using (AIFrameProf.S("tunnel.plan")) return PlanImpl(server, player, target, out reason, damageOverride, allowEdge, detourCheck, walkOnly, noExplosive, closeWall, legHint); }
        finally { AIFrameProf.PlanSyncAdd(callerFile, callerLine, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); }
    }
    private static TunnelPlan PlanImpl(World server, Entity player, int2 target, out string reason, int damageOverride, bool allowEdge, bool detourCheck, bool walkOnly, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, AILegHint legHint = null)
    {
        var job = BeginPlan(server, player, target, damageOverride, allowEdge, detourCheck, walkOnly, noExplosive, closeWall, legHint);
        job.RunUntilDone();
        reason = job.Reason;
        return job.Result;
    }

    public static PlanJob BeginPlan(World server, Entity player, int2 target, int damageOverride = -1, bool allowEdge = false, bool detourCheck = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, AILegHint legHint = null) =>
        new PlanJob(server, player, target, damageOverride, allowEdge, detourCheck, walkOnly, noExplosive, closeWall, legHint);

    // 모드성능 S5 (설계 5-1): the body's plan as a job for the path worker (AIBodyPlans): from the position `at` (where the member
    // stands, or where its walk segment ends: the next leg measured ahead), not checked against the body's position while it runs
    // (the owner takes it only when the member stands on its start tile); validated (the tiles it read, again) when it ends, as
    // the synchronous Plan. Same search, window and leg as Plan.
    public static PlanJob BeginBodyPlan(World server, Entity player, float3 at, int2 target, int damageOverride = -1, bool allowEdge = false, bool detourCheck = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, AILegHint legHint = null) =>
        new PlanJob(new PlanBatch(server, player, at, false), target, damageOverride, allowEdge, detourCheck, true, false, walkOnly, noExplosive, closeWall, legHint);

    // 할당줄이기 alloc1 (impl-5.md A1·A2): the decision preparation's batch takes its tile tables and its merged expansions'
    // parts from pools; the preparation gives them back (Release) when it is done with the batch. A body plan's batch does not.
    public static PlanBatch BeginBatch(World server, Entity player, float3? capturedPos = null) =>
        new PlanBatch(server, player, capturedPos, false, pooled: true);

    // Main-thread only. Lazy facts span an observation interval, without an atomic world/epoch guarantee.
    // The owner withholds every batch result until the unique read set validates without Changed.
    public sealed class PlanBatch
    {
        internal readonly World server;
        internal readonly Entity player;
        private readonly float3? capturedPos;
        private readonly bool checkMovement;
        private AITileReader tr;
        private int capturePhase, pendingJobs, searchPhase;
        private bool validationStarted;
        private readonly Dictionary<int, SharedTrees> sharedTrees = new Dictionary<int, SharedTrees>();
        public bool SearchesReady => searchPhase == 2;
        public int SearchCount { get; private set; }
        public long ExpandedTotal { get; private set; }
        public int CapturedTileCount => tileFacts?.Count ?? capturedAtRelease;
        internal bool edgeActive;
        private bool usesEdgePolicy;
        internal int Damage, MiningEffect;
        internal string DamageNote;
        internal int BreakDamage; internal string BreakNote = "";   // 검수 작은 것 7: natural objects are broken with the attack weapon
        internal int RootDamage; internal string RootNote = "";     // 가방상자 실기결함 1: a big root is cut with a mining tool (no beam weapon)
        private HashSet<int2> objBlocked;
        private Dictionary<int2, AIObjects.Breakable> breakables;   // 2026-11-08 (AIPathBreak): natural objects the route may break
        private readonly Dictionary<int, (bool ok, int hp, int red, ObjectID obj)> wallInfo = new Dictionary<int, (bool, int, int, ObjectID)>();
        private readonly Dictionary<int, (bool ok, int hp, int red, ObjectID obj)> rootInfo = new Dictionary<int, (bool, int, int, ObjectID)>();
        private readonly Dictionary<ObjectID, string> risks = new Dictionary<ObjectID, string>();
        internal struct TileFact : IEquatable<TileFact>
        {
            public bool Known, Seen, Wall, Walkable, WalkDoor, Blocked, DoorThere, WallOk;
            public byte Mapped;   // 실기 D4: AITravel.MapState of an out-of-view tile, read once (MapUnknown when in view)
            public int Tileset, Hp, Red, Cost;
            public ObjectID Object;
            public string Risk;
            // 2026-11-08 (AIPathBreak): a natural obstacle the route may break (a big root tile, a root / destructible object)
            public PathBreak Break; public int BreakIndex, BreakVersion, BreakSpan;
            // crossfill X2 (3-1, S9): the kind of a water / pit / lava tile (read only with fill caps; None otherwise) — in Equals, so the
            // validation sees a tile filled since (it reads walkable then)
            public FillKind Fill;
            public bool WaterOverGround;   // crossfill2 C3: water over ground (the switch on) — blocked, said in the reason
            public bool StaleBlocked;   // crossfill2 C5 · 검수 I3: out of view, last seen blocked, its layers walkable now (the switch on) — shut, noted (TUNNEL-STALE)
            // mapwhy (설계 4-1): such a tile's remembered reason (AIMapWhy, read with the mapwhy switch on only: 0 off) and whether it opened at StaleCost
            public byte StaleWhy; public bool StaleOpen;
            public bool Solid => Wall || Break != PathBreak.None;
            public bool Equals(TileFact other) => Break == other.Break && BreakIndex == other.BreakIndex && BreakVersion == other.BreakVersion && BreakSpan == other.BreakSpan && Fill == other.Fill && WaterOverGround == other.WaterOverGround && StaleBlocked == other.StaleBlocked && StaleWhy == other.StaleWhy && StaleOpen == other.StaleOpen &&
                Known == other.Known && Seen == other.Seen && Wall == other.Wall && Mapped == other.Mapped &&
                Walkable == other.Walkable && WalkDoor == other.WalkDoor && Blocked == other.Blocked &&
                DoorThere == other.DoorThere && WallOk == other.WallOk && Tileset == other.Tileset &&
                Hp == other.Hp && Red == other.Red && Cost == other.Cost &&
                Object == other.Object && Risk == other.Risk;
        }
        // alloc1 A1: the tile tables of a pooled batch come from TileScratch and go back at Release (cleared, capacity kept).
        // Read by key only (tileFacts, edgeFacts) or in insertion order from an empty list (readTiles): the same as new ones.
        private Dictionary<int2, TileFact> tileFacts;
        private List<int2> readTiles;
        private Dictionary<int2, bool> edgeFacts;
        private TileScratch scratch;
        private int capturedAtRelease;
        public bool Released { get; private set; }
        internal sealed class TileScratch
        {
            internal readonly Dictionary<int2, TileFact> Facts = new Dictionary<int2, TileFact>();
            internal readonly List<int2> Read = new List<int2>();
            internal readonly Dictionary<int2, bool> Edge = new Dictionary<int2, bool>();
            internal readonly Dictionary<int2, int> Costs = new Dictionary<int2, int>();   // A7: the first shared trees' cost table
            internal bool CostsTaken;
            /// <summary>At most this many idle tables (4 members' live preparations); one grown past KeepMaxTiles is dropped.</summary>
            internal const int PoolMax = 4, KeepMaxTiles = 1 << 15;
            static readonly Stack<TileScratch> _pool = new Stack<TileScratch>();
            internal static int Pooled => _pool.Count;
            internal static long Taken, Reused;   // diagnostics (tests)
            internal static TileScratch Take() { Taken++; if (_pool.Count > 0) { Reused++; return _pool.Pop(); } return new TileScratch(); }
            internal static void Give(TileScratch s)
            {
                int n = s.Read.Count;
                s.Facts.Clear(); s.Read.Clear(); s.Edge.Clear(); s.Costs.Clear(); s.CostsTaken = false;
                if (n > KeepMaxTiles || _pool.Count >= PoolMax || _pool.Contains(s)) return;
                _pool.Push(s);
            }
            internal static void ClearPool() => _pool.Clear();
        }
        /// <summary>alloc1 A1·A2: the owner (the preparation) is done with this batch: its tile tables and its merged expansions'
        /// parts go back to their pools. Once; nothing of the batch may be read after it (its tables are gone: a read throws).
        /// The counts the PREP line reads (CapturedTileCount, MergeSummary) stay.</summary>
        public void Release()
        {
            if (Released) return;
            Released = true;
            foreach (var g in mergeGroups.Values) g.Release();
            foreach (var t in sharedTrees.Values) t.Release();
            if (scratch == null) return;
            capturedAtRelease = tileFacts.Count;
            var s = scratch; scratch = null;
            tileFacts = null; readTiles = null; edgeFacts = null;
            TileScratch.Give(s);
        }
        private int validationPhase, validationIndex;
        public bool Ready { get; private set; }
        public float3 Position { get; private set; }
        public int2 Start { get; private set; }
        public bool Changed { get; private set; }
        public string Reason { get; private set; } = "";
        public bool ValidationCompleted { get; private set; }
        public int LastStepWork { get; private set; }

        // 모드성능 S4 (설계 2-A, AIWindowLeg): every search of this batch (the shared trees, the merged expansions, the single searches)
        // stays in the window Start ± WindowRadius, so the tiles it reads (and validates) are at most (2R+1)². A far target gets a
        // first leg (TunnelPlan.partial). WindowOff: TEST ONLY (AIPlayers/window.off), the old unbounded searches, read when a
        // batch is made. FarPlans / WindowCuts: this batch's first legs / inside targets cut by the window (PREP far=).
        public static bool WindowOff;
        public int WindowRadius { get; }
        internal (int x, int y) WinLo = (int.MinValue, int.MinValue), WinHi = (int.MaxValue, int.MaxValue);
        public int FarPlans { get; internal set; }
        public int WindowCuts { get; internal set; }
        // farleg F1 (design-3-farleg (c); AIDecisions: farleg.on turns it on, farleg.old wins, default on since crossfill2 X8, 2026-11-25; before:
        // live run): FarLegNew read when a batch is made — its far targets' first legs (and an inside target with no way) take the front
        // gate (AIWindowLeg.FrontJob) instead of the old edge gate. Off: the old gate (F0 only computes the front one for a walk's log).
        public static bool FarLegNew;
        public bool FarLeg { get; }
        // crossfill X2 (2026-11-24 물건너기 설계 3-1, M9): what this batch may fill — the bag's fill items and the bases' range, read once
        // when the batch is captured (FillCapsFor: the game's AIFillCrossGame.Capture, set by AIDecisions with the switch; null: none, every
        // tile as before). The tiles' kinds and the base test are asked of this value only (no read per tile).
        public static Func<World, Entity, float3, FillCaps> FillCapsFor;
        public FillCaps FillCaps { get; private set; }

        internal PlanBatch(World server, Entity player, float3? capturedPos, bool checkMovement, bool pooled = false)
        {
            this.server = server; this.player = player; this.capturedPos = capturedPos; this.checkMovement = checkMovement;
            WindowRadius = WindowOff ? 0 : AIWindowLeg.Radius;
            FarLeg = FarLegNew && WindowRadius > 0;
            Pooled = pooled;
            var s = pooled ? TileScratch.Take() : new TileScratch();
            if (pooled) scratch = s;
            tileFacts = s.Facts; readTiles = s.Read; edgeFacts = s.Edge;
        }
        internal bool Pooled { get; }
        // alloc1 A7: the shared trees' cost table — the pooled one for the first damage of a pooled batch, else a new one
        internal Dictionary<int2, int> TakeCosts()
        {
            if (scratch == null || scratch.CostsTaken) return new Dictionary<int2, int>();
            scratch.CostsTaken = true; return scratch.Costs;
        }

        public bool StepCapture(int workBudget)
        {
            LastStepWork = 0;
            while (!Ready && LastStepWork < workBudget)
            {
                LastStepWork++;
                switch (capturePhase++)
                {
                    case 0:
                        Position = capturedPos ?? AIBody.Pos(server, player);
                        Start = AIEdge.StandTile(server, Position);
                        edgeActive = AIEdge.PlanActive;
                        if (WindowRadius > 0) { WinLo = AIWindowLeg.Lo((Start.x, Start.y), WindowRadius); WinHi = AIWindowLeg.Hi((Start.x, Start.y), WindowRadius); }
                        break;
                    case 1:
                        Damage = PlannedDamage(server, player, out MiningEffect, out DamageNote);
                        RootDamage = PlannedDamage(server, player, out _, out RootNote, wall: false);
                        BreakDamage = PlannedBreakDamage(server, player, RootDamage, out BreakNote);
                        break;
                    case 2:
                        try
                        {
                            if (checkMovement) { objBlocked = AIObjects.BlockedInView(server, player, out _); breakables = AIObjects.BreakableInView(server, player); }
                            else { breakables = new Dictionary<int2, AIObjects.Breakable>(); objBlocked = AIObjects.BlockedInViewAt(server, player, Position, breakables); }
                        }
                        catch { objBlocked = new HashSet<int2>(); breakables = null; MarkChanged("장애물 관측 실패"); }
                        // crossfill X2: the fill caps once (null with the switch off — no hook)
                        var capsFor = FillCapsFor;
                        if (capsFor != null) { try { FillCaps = capsFor(server, player, Position); } catch { FillCaps = null; } }
                        Ready = true;
                        break;
                }
            }
            return Ready;
        }

        // Prewarm both production-cost graphs before synchronous candidate consumers enter. Later queries
        // only reconstruct paths. TEST ONLY damage overrides own separately budgeted graph pairs.
        public bool StepSearches(int workBudget)
        {
            LastStepWork = 0;
            if (searchPhase == 2 || workBudget <= 0) return searchPhase == 2;
            if (!Ready) return false;
            if (validationStarted) throw new InvalidOperationException("Batch validation has already started.");
            BeginReadStep();
            var trees = Trees(Damage);
            while (searchPhase < 2 && LastStepWork < workBudget)
            {
                var tree = trees.Tree(searchPhase == 1);
                bool done = trees.Step(tree, workBudget - LastStepWork);
                LastStepWork += tree.LastStepWork;
                if (!done) return false;
                searchPhase++;
            }
            return searchPhase == 2;
        }

        public PlanJob BeginPlan(int2 target, int damageOverride = -1, bool allowEdge = false, bool detourCheck = false)
        {
            if (validationStarted) throw new InvalidOperationException("Batch validation has already started.");
            return new PlanJob(this, target, damageOverride, allowEdge, detourCheck, false, true);
        }

        // Small synchronous consumers can use the captured batch facts without warming the whole map.
        // The batch still owns final validation, just as it does for shared-tree plans.
        public PlanJob BeginSinglePlan(int2 target, int damageOverride = -1, bool allowEdge = false, bool detourCheck = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null)
        {
            if (validationStarted) throw new InvalidOperationException("Batch validation has already started.");
            return new PlanJob(this, target, damageOverride, allowEdge, detourCheck, false, false, walkOnly, noExplosive, closeWall);
        }

        internal SharedTrees Trees(int damage)
        {
            if (!sharedTrees.TryGetValue(damage, out var trees))
            {
                trees = new SharedTrees(this, damage);
                sharedTrees.Add(damage, trees);
            }
            return trees;
        }
        internal void CountSearch() { SearchCount++; }

        // mergesearch (stall-share.md (e′)): the batch's single searches with the same inputs (planned damage, walk-only,
        // explosive walls closed) continue one expansion per graph (AITunnelMerge) instead of each searching from the
        // start again. Same results as the separate searches (Tools/merge-search-tests). MergeOff: TEST ONLY, the old way.
        public static bool MergeOff;
        private readonly Dictionary<(int damage, bool walkOnly, bool noExplosive, bool noFill), MergeGroup> mergeGroups = new Dictionary<(int, bool, bool, bool), MergeGroup>();   // crossfill X2 (M3): noFill its own group
        internal int MergeRequests, MergeExpansions, MergeFromExisting, MergeFallbacks;
        internal long MergeSingleExpanded;
        internal MergeGroup MergeGroupFor(int damage, bool walkOnly, bool noExplosive, bool noFill = false)
        {
            var key = (damage, walkOnly, noExplosive, noFill);
            if (!mergeGroups.TryGetValue(key, out var g)) mergeGroups.Add(key, g = new MergeGroup(this, damage, walkOnly, noExplosive) { noFill = noFill });
            return g;
        }
        // PREP: merge=requests/expansions/answered from an existing expansion/tiles expanded saved (the separate searches'
        // expansions minus the ones made)/cells the live expansions hold, ~MB (about 132 B a cell: mergesearch-review.md
        // measured 15.9 MB for one capped expansion); fallbacks (an edge-wall target, searched alone) only when any
        public const int MergeBytesPerCell = 132;
        public string MergeSummary()
        {
            long made = 0, cells = 0;
            foreach (var g in mergeGroups.Values) { made += g.Expanded; cells += g.AskedCells; }
            long mb = (cells * MergeBytesPerCell + (1 << 19)) >> 20;
            string s = $"{MergeRequests}/{MergeExpansions}/{MergeFromExisting}/{MergeSingleExpanded - made}/{cells}c~{mb}MB";
            return MergeFallbacks > 0 ? s + $" fb{MergeFallbacks}" : s;
        }
        internal bool StepTree(AITunnelSearch.SharedSearchJob tree, int workBudget)
        {
            int before = tree.ExpandedTiles;
            bool done = tree.Step(workBudget);
            ExpandedTotal += tree.ExpandedTiles - before;
            return done;
        }

        internal void RegisterJob(bool allowEdge) { pendingJobs++; usesEdgePolicy |= !allowEdge; }
        internal void FinishJob() { pendingJobs--; }
        internal void BeginReadStep() { tr = null; }
        // 검수 작은 것 6·7: a tile's hits and route cost. A natural object is broken with the attack weapon (BreakDamage)
        // and its break is shared by the tiles a way crosses (AIPathBreak.ObjectTileCost); walls and big roots use the
        // mining damage. One rule for the shared trees and the single plans.
        internal int HitsOf(TileFact f, int damage)
        {
            int d = AIPathBreak.TileDamage(f.Break, damage, Damage, RootDamage, BreakDamage);
            return f.WallOk && d > f.Red ? (int)math.ceil(f.Hp / (float)(d - f.Red)) : 0;
        }
        internal int CostOf(TileFact f, int damage)
        {
            if (!f.Solid) return f.Cost;
            if (f.Break == PathBreak.Fill) return f.Cost;   // crossfill X2: AIFillCross.FillCost (a plan with fills closed asks it: PlanJob / MergeGroup noFill)
            if (f.Break == PathBreak.Object) return AIPathBreak.ObjectTileCost(f.WallOk, f.Hp, f.Red, BreakDamage, f.BreakSpan);
            int d = AIPathBreak.TileDamage(f.Break, damage, Damage, RootDamage, BreakDamage);   // not an object here (its cost is above)
            return f.WallOk && d > f.Red ? 1 + 2 * HitsOf(f, damage) : -1;
        }
        internal TileFact Fact(int2 t)
        {
            if (tileFacts.TryGetValue(t, out var f)) return f;
            if (tr == null) tr = new AITileReader(server);
            f = ReadFact(t, objBlocked, true);
            tileFacts.Add(t, f); readTiles.Add(t);
            // scene replay 7.2 (TEST ONLY worldprobe.on): the read window's bookkeeping for this fact, timed and dropped
            if (AITestSwitches.WorldProbe) AILiveWorld.Active?.ProbeTile(t.x, t.y, f.Tileset, f.Hp, f.Red, (f.Wall ? 1 : 0) | (f.Walkable ? 2 : 0) | (f.Seen ? 4 : 0) | ((int)f.Object << 3));
            return f;
        }
        internal bool TryFact(int2 t, out TileFact f) => tileFacts.TryGetValue(t, out f);
        internal bool OpensEdge(int2 t)
        {
            if (edgeFacts.TryGetValue(t, out bool opens)) return opens;
            opens = edgeActive && tileFacts.TryGetValue(t, out var f) && f.Wall && AIEdge.OpensEdge(t);
            edgeFacts.Add(t, opens);
            return opens;
        }

        // This record is immutable after its first cost read. Later path/hit/risk consumers never mix it with
        // another frame's wall layers or prefab data. Validation uses fresh records without updating the snapshot.
        // mapped (validation): the original record's map value — the observed map grows while the AI walks; that is new
        // knowledge for the next plan, not a terrain change of this one (terrain is still compared from the tile itself).
        // mappedWhy (validation, mapwhy): the original record's remembered reason, by the same rule
        private TileFact ReadFact(int2 t, HashSet<int2> blocked, bool cached, byte? mapped = null, byte? mappedWhy = null)
        {
            var f = new TileFact { Cost = -1, Risk = "" };
            f.Seen = AIVision.CanSee(Position, t);
            f.Mapped = f.Seen ? AITravel.MapUnknown : mapped ?? AITravel.MapState(t);
            f.Known = f.Seen || f.Mapped != AITravel.MapUnknown || AIMemory.SeenTile(t);
            if (!f.Known) return f;
            // 칸 읽기 빠른 길 (tileread-impl-1.md): one pass over the layers gives the wall, the walkable top and the first big
            // root (was HasWall, Walkable and a Layers list: up to three sub map lookups and two lists per cell)
            tr.Read(t, out var cell);
            f.Wall = cell.HasWall;
            if (f.Wall)
            {
                var w = cell.Wall;
                f.Tileset = w.tileset;
                if (!cached || !wallInfo.TryGetValue(w.tileset, out var wi))
                {
                    bool ok = AIWallData.TryGet(server, w.tileset, out int hp, out int red, out ObjectID obj);
                    wi = (ok, hp, red, obj);
                    if (cached) wallInfo[w.tileset] = wi;
                }
                f.WallOk = wi.ok; f.Hp = wi.hp; f.Red = wi.red; f.Object = wi.obj;
                if (wi.ok)
                {
                    if (!cached || !risks.TryGetValue(wi.obj, out string risk))
                    {
                        risk = AIWallData.RiskText(server, wi.obj);
                        if (cached) risks[wi.obj] = risk;
                    }
                    f.Risk = risk;
                }
                return f;
            }
            f.Walkable = cell.Walkable;
            // crossfill2 C3 (실기 P1:4955·5009, 1-5): water over ground (no bridge) reads walkable by its top, but the body stops at it (13.7 s) and
            // a press there stands a wall — with the switch on it is no way at all (the plan and the walk read it alike: blocked)
            if (f.Walkable && FillCaps != null && cell.HasWater && !cell.HasBridge) { f.Walkable = false; f.WaterOverGround = true; return f; }
            if (!f.Walkable)
            {
                // 2026-11-08 (AIPathBreak): a big root on the tile is broken on the way, priced like a wall from its game data
                if (cell.HasRoot)   // the first big-root layer, as the Layers walk took it
                {
                    var layer = cell.Root;
                    if (!cached || !rootInfo.TryGetValue(layer.tileset, out var ri))
                    {
                        bool ok = AIWallData.TryGetTile(server, TileType.bigRoot, layer.tileset, out int hp, out int red, out ObjectID obj);
                        ri = (ok, hp, red, obj);
                        if (cached) rootInfo[layer.tileset] = ri;
                    }
                    f.Break = PathBreak.RootTile; f.Tileset = layer.tileset; f.WallOk = ri.ok; f.Hp = ri.hp; f.Red = ri.red; f.Object = ri.obj;
                }
                // crossfill X2 (3-1): a water / pit / lava tile with no wall or big root — a fill tile at FillCost when the batch's bag fills its
                // kind and no base covers it; its kind kept either way (the reason's facts). No caps (the switch off): as before
                else if (FillCaps != null)
                {
                    var top = cell.Top;
                    f.Fill = AIFillCross.KindOf(top.tileType == TileType.water, top.tileset, top.tileType == TileType.pit);
                    if (AIFillCross.Fillable(FillCaps, f.Fill, t.x, t.y)) { f.Break = PathBreak.Fill; f.Tileset = top.tileset; f.Cost = AIFillCross.FillCost; }
                }
                return f;
            }
            // 실기 D4 (2026-11-09): out of view, an open tile is open for the route only when this character observed that
            // tile itself walkable (AITravel, the map GotoSkill and AINavigator walk on). A 4x4 seen cell only says the cell
            // centre was in view, and the live tile is not what the AI saw: without its own observation the tile is not
            // known (the walk refused such a segment end at once, 6 times on one chest). Observed blocked stays blocked.
            // 이동탐험 커밋 5 재검수 4 K6: a host door the move rules let through, out of view (its stored map value is blocked as before): the
            // door tile of the memory (DoorTileCost unseen), as an own door out of view is — false with the hook off (PassDoorTile = IsWalkDoorTile)
            if (!f.Seen && AIEdge.PassDoorTile(t) && !AIEdge.IsWalkDoorTile(t)) { f.WalkDoor = true; f.Blocked = blocked.Contains(t); f.Cost = AITunnelSearch.DoorTileCost(false, f.Blocked, false); return f; }
            if (!f.Seen && f.Mapped != AITravel.MapWalk)
            {
                if (f.Mapped == AITravel.MapUnknown) f.Known = false;
                // crossfill2 C5 · 검수 I3 (HEAD 결정): the switch on — a tile last seen blocked whose layers read walkable now stays shut (design S7: until seen
                // again); the map does not keep why it was blocked (water or an object: AITravel MapBlocked), so it is only noted (TUNNEL-STALE)
                else if (FillCaps != null && f.Mapped == AITravel.MapBlocked)
                {
                    // mapwhy (2026-11-25 막힘까닭 설계 4-1, 사용자 결정 Q1·Q2): the switch on — the map keeps why it was blocked: water, a pit, lava, a wall,
                    // a big root (the layers say now they are gone) or critters (they move) open at StaleCost outside the bases; an object (not in the
                    // layers), another layer or no reason kept (an old memory) stays shut as before. Off: shut (S7)
                    if (FillCaps.StaleWhy)
                    {
                        f.StaleWhy = mappedWhy ?? AITravel.MapWhy(t);
                        if (AIMapWhy.OpensStale(f.StaleWhy) && !(FillCaps.InBase != null && FillCaps.InBase(t.x, t.y))) { f.StaleOpen = true; f.Cost = AIFillCross.StaleCost; }
                        else f.StaleBlocked = true;
                    }
                    else f.StaleBlocked = true;
                }
                return f;
            }
            f.WalkDoor = AIEdge.PassDoorTile(t);   // 이동탐험 커밋 5 호스트 문: = IsWalkDoorTile unless the move rules let a host door through
            f.Blocked = blocked.Contains(t);
            if (f.WalkDoor)
            {
                f.DoorThere = f.Seen && f.Blocked && AIEdge.DoorAt(server, t, Position) != null;
                f.Cost = AITunnelSearch.DoorTileCost(f.Seen, f.Blocked, f.DoorThere);
            }
            else if (!f.Blocked) f.Cost = 1;
            else if (breakables != null && breakables.TryGetValue(t, out var b))
            {
                // 2026-11-08 (AIPathBreak): a natural object in the way (root / destructible; never a placed one) is broken
                f.Break = PathBreak.Object; f.WallOk = true; f.Hp = b.hp; f.Red = b.red; f.Object = b.id; f.BreakIndex = b.e.Index; f.BreakVersion = b.e.Version; f.BreakSpan = b.span;
            }
            return f;
        }

        // Can be restarted by the build owner before publishing an already completed plan. Changed is sticky;
        // the owner cancels the build instead of treating this as a proved unreachable target.
        public void BeginValidation()
        {
            if (pendingJobs != 0) throw new InvalidOperationException("Finish batch plans before validation.");
            validationStarted = true;
            validationPhase = 0; validationIndex = 0;
            ValidationCompleted = Changed;
            LastStepWork = 0;
        }

        private void MarkChanged(string detail)
        {
            Changed = true; ValidationCompleted = true;
            Reason = "경로 계산 중 관측 상태 변경: " + detail;
        }

        public bool StepValidation(int workBudget)
        {
            LastStepWork = 0;
            if (ValidationCompleted || workBudget <= 0) return ValidationCompleted;
            if (!Ready || pendingJobs != 0) return false;
            tr = new AITileReader(server);
            int budget = Math.Min(32, workBudget);
            while (!ValidationCompleted && LastStepWork < budget)
            {
                LastStepWork++;
                switch (validationPhase)
                {
                    case 0:
                        if ((checkMovement && !math.all(AIBody.Pos(server, player) == Position)) ||
                            !math.all(AIEdge.StandTile(server, Position) == Start) ||
                            (usesEdgePolicy && AIEdge.PlanActive != edgeActive))
                        { MarkChanged("위치 또는 경계 조건"); break; }
                        int damage = PlannedDamage(server, player, out int effect, out string note);
                        int rootDamage = PlannedDamage(server, player, out _, out _, wall: false);
                        if (damage != Damage || effect != MiningEffect || note != DamageNote || rootDamage != RootDamage || PlannedBreakDamage(server, player, rootDamage, out _) != BreakDamage)
                        { MarkChanged("계획 도구 피해"); break; }
                        validationPhase = 1;
                        break;
                    case 1:
                    case 2:
                        // 2026-11-08 user decision: moving objects/critters (blocked-object count or position) no longer
                        // cancel a finished preparation. The choices are sent; each chosen action plans its route again
                        // from the current objects when it starts. Terrain and edge changes below still apply.
                        validationPhase = 3;
                        break;
                    case 3:
                        if (validationIndex >= readTiles.Count) { validationPhase = 4; break; }
                        var t = readTiles[validationIndex++];
                        var original = tileFacts[t];
                        // 6-끊김수정.md: the per-tileset game data (wall hp/reduction/object, its risk words, a root's data)
                        // is static prefab data, read once per batch from the caches the capture filled (cached: true).
                        // Uncached it ran two entity queries and built the risk words again for every wall tile — about
                        // 47 ms per preparation (complete:validate, retest2 run). The tile itself (wall, tileset, walkable,
                        // seen / mapped / known) is still read live, so a changed tile is still found.
                        var current = ReadFact(t, objBlocked, true, original.Mapped, original.StaleWhy);   // (mapwhy: the reason as the map was read too)
                        if (!original.Equals(current))
                        { MarkChanged("타일 (" + t.x + "," + t.y + ")"); break; }
                        if (edgeFacts.TryGetValue(t, out bool edge) &&
                            edge != (edgeActive && current.Wall && AIEdge.OpensEdge(t)))
                            MarkChanged("경계 타일 (" + t.x + "," + t.y + ")");
                        break;
                    case 4:
                        // Recheck moving/tool inputs at the end as validation itself may span several frames.
                        if ((checkMovement && !math.all(AIBody.Pos(server, player) == Position)) ||
                            !math.all(AIEdge.StandTile(server, Position) == Start) ||
                            (usesEdgePolicy && AIEdge.PlanActive != edgeActive))
                        { MarkChanged("검증 중 위치"); break; }
                        int finalDamage = PlannedDamage(server, player, out int finalEffect, out string finalNote);
                        int finalRoot = PlannedDamage(server, player, out _, out _, wall: false);
                        if (finalDamage != Damage || finalEffect != MiningEffect || finalNote != DamageNote || finalRoot != RootDamage || PlannedBreakDamage(server, player, finalRoot, out _) != BreakDamage)
                        { MarkChanged("검증 중 계획 도구 피해"); break; }
                        ValidationCompleted = true;
                        break;
                }
            }
            return ValidationCompleted;
        }

    }

    // One pair per effective damage. Production plans all use the batch's captured damage; TEST ONLY
    // damage overrides retain their distinct costs without restarting either tree for each target.
    internal sealed class SharedTrees
    {
        private readonly PlanBatch batch;
        private readonly int damage;
        private readonly Dictionary<int2, int> costs;   // alloc1 A7: the batch's pooled table for its first damage (read by key)
        private AITunnelSearch.SharedSearchJob closed, open;
        public int Unknown { get; private set; }
        public int UnknownWalls { get; private set; }
        public int ToolShortCount { get; private set; }
        public int ToolShortRed { get; private set; }
        public ObjectID ToolShortExample { get; private set; }

        internal SharedTrees(PlanBatch batch, int damage) { this.batch = batch; this.damage = damage; costs = batch.TakeCosts(); }
        // alloc1 A7: the batch is released — the trees' parts back to their pool
        internal void Release() { closed?.Release(); open?.Release(); }

        public AITunnelSearch.SharedSearchJob Tree(bool allowEdge)
        {
            // With no active edge policy both modes are exactly the same graph.
            bool openMode = allowEdge || !batch.edgeActive;
            var tree = openMode ? open : closed;
            if (tree != null) return tree;
            tree = new AITunnelSearch.SharedSearchJob((batch.Start.x, batch.Start.y),
                batch.WinLo, batch.WinHi, Cost,   // 모드성능 S4: the decision window (was the whole known map)
                openMode ? (Func<int, int, bool>)null : OpensEdge, AITunnelSearch.GuardMax, batch.Pooled);   // alloc1 A7
            if (openMode) open = tree; else closed = tree;
            batch.CountSearch();
            return tree;
        }

        public bool Step(AITunnelSearch.SharedSearchJob tree, int workBudget) => batch.StepTree(tree, workBudget);
        private bool OpensEdge(int x, int y) => batch.OpensEdge(new int2(x, y));
        public int Hits(int x, int y)
        {
            return batch.TryFact(new int2(x, y), out var f) ? batch.HitsOf(f, damage) : 0;
        }
        private int Cost(int x, int y)
        {
            var t = new int2(x, y);
            if (costs.TryGetValue(t, out int value)) return value;
            var f = batch.Fact(t);
            value = batch.CostOf(f, damage);   // AIPathBreak: walls and breakable obstacles (검수 작은 것 6·7: objects by the weapon, shared by their tiles)
            costs.Add(t, value);
            if (!f.Known) Unknown++;
            else if (f.Wall && !f.WallOk) UnknownWalls++;
            else if (f.Wall && value < 0)
            {
                ToolShortCount++;
                if (ToolShortExample == ObjectID.None) ToolShortExample = f.Object;
                ToolShortRed = ToolShortRed == 0 ? f.Red : math.min(ToolShortRed, f.Red);
            }
            return value;
        }
    }

    // mergesearch: one input group of a batch's single searches — its closed (edge walls closed) and open expansions from
    // the batch start, with PlanJob.Cost's cost and facts. An expansion an exception broke is replaced by a new one.
    internal sealed class MergeGroup
    {
        private readonly PlanBatch batch;
        private readonly int damage;
        private readonly bool walkOnly, noExplosive;
        internal bool noFill;   // crossfill X2 (M3): the fill tiles closed (3-3)
        private readonly Dictionary<ObjectID, bool> explosiveObj = new Dictionary<ObjectID, bool>();
        private AITunnelMerge.Expansion closed, open;
        private long retired;   // expansions made by replaced (broken) expansions
        public long Expanded => retired + (closed?.Expanded ?? 0) + (open?.Expanded ?? 0);
        public long AskedCells => (closed?.Asks ?? 0) + (open?.Asks ?? 0);   // the cells the live expansions hold (memory)

        internal MergeGroup(PlanBatch batch, int damage, bool walkOnly, bool noExplosive)
        { this.batch = batch; this.damage = damage; this.walkOnly = walkOnly; this.noExplosive = noExplosive; }

        public AITunnelMerge.Expansion Get(bool closedMode)
        {
            var e = closedMode ? closed : open;
            if (e != null && !e.Broken) return e;
            if (e != null) retired += e.Expanded;
            e = new AITunnelMerge.Expansion((batch.Start.x, batch.Start.y), batch.WinLo, batch.WinHi,   // 모드성능 S4: the window
                Cost, closedMode ? (Func<int, int, bool>)OpensEdge : null, pooled: batch.Pooled);   // alloc1 A2 (a broken one is left to the GC)
            if (closedMode) closed = e; else open = e;
            batch.MergeExpansions++;
            return e;
        }

        // alloc1 A2: the batch is released — the live expansions' parts back to the pool (the counts stay readable)
        internal void Release()
        {
            closed?.Release(); open?.Release();
        }

        private bool OpensEdge(int x, int y) => batch.OpensEdge(new int2(x, y));

        // PlanJob.Cost without its per-job sets: the cost, and what a first visit adds to the plan's facts
        private int Cost(int x, int y, out AITunnelMerge.AskFact fact)
        {
            fact = default;
            var t = new int2(x, y);
            var f = batch.Fact(t);
            if (walkOnly) { fact.Unknown = !f.Known; return f.Solid || f.StaleOpen ? -1 : f.Cost; }   // 검수 F1: open tiles only (mapwhy 검수 I2: a stale-open tile is no open tile)
            int cost = batch.CostOf(f, damage);
            if (noExplosive && f.Wall && cost >= 0 && ExplosiveObj(f.Object)) return -1;   // 폭발 벽 2차 C4: visited, no fact
            if (noFill && f.Break == PathBreak.Fill) return -1;   // crossfill X2 (3-3): the fill tiles closed — visited, no fact
            if (!f.Known) fact.Unknown = true;
            else if (f.Wall && cost < 0)
            {
                fact.ToolShort = true; fact.Example = (int)f.Object; fact.ExampleIsNone = f.Object == ObjectID.None;
                fact.RedOk = f.WallOk; fact.Red = f.Red;
            }
            return cost;
        }

        private bool ExplosiveObj(ObjectID obj)
        {
            if (obj == ObjectID.None) return false;
            if (!explosiveObj.TryGetValue(obj, out bool x)) { try { x = AIWallData.IsExplosive(batch.server, obj); } catch { x = false; } explosiveObj[obj] = x; }
            return x;
        }
    }

    // Target work consists of a tree query, route reconstruction and the same two-pass choice.
    // A closed tree query handles a protected target as a terminal edge; it never starts another search.
    private sealed class SharedPlanSearch
    {
        public readonly SharedTrees Trees;
        private readonly int2 target;
        private readonly bool allowEdge, detourCheck;
        private AITunnelSearch.SharedSearchJob firstTree, secondTree;
        private AITunnelSearch.SharedQueryJob first, second;
        private int phase;
        public bool IsCompleted => phase == 8;
        public int LastStepWork { get; private set; }
        public List<(int x, int y)> Result { get; private set; }
        public List<(int x, int y)> Detour { get; private set; }
        public bool UsedEdge { get; private set; }
        public bool FirstCapped => first != null && first.Capped;
        public bool AllCapped { get; private set; }
        public int EdgeClosed => allowEdge || first == null ? 0 : first.EdgeClosed;
        public int Passes { get; private set; } = 1;
        public float FirstEst { get; private set; } = -1f;
        public float DetourEst { get; private set; } = -1f;
        public double Ms1 => (firstTree?.ElapsedMilliseconds ?? 0) + (first?.ElapsedMilliseconds ?? 0);
        public double Ms2 => (secondTree?.ElapsedMilliseconds ?? 0) + (second?.ElapsedMilliseconds ?? 0);
        public AITunnelSearch.SharedSearchJob FirstTree => firstTree;                       // 모드성능 S4: for a far target's first leg
        public AITunnelSearch.SharedSearchJob SecondTree => Passes == 2 ? secondTree : null;

        public SharedPlanSearch(SharedTrees trees, int2 target, bool allowEdge, bool detourCheck)
        {
            Trees = trees; this.target = target; this.allowEdge = allowEdge;
            this.detourCheck = detourCheck && !allowEdge;
        }
        private void Finish(List<(int x, int y)> route) { Result = route; phase = 8; }

        public bool Step(int workBudget)
        {
            LastStepWork = 0;
            while (!IsCompleted && LastStepWork < workBudget)
            {
                if (phase == 0 || phase == 4)
                {
                    if (phase == 0 && firstTree == null) firstTree = Trees.Tree(allowEdge);
                    if (phase == 4 && secondTree == null) secondTree = Trees.Tree(true);
                    var tree = phase == 0 ? firstTree : secondTree;
                    bool done = Trees.Step(tree, workBudget - LastStepWork);
                    LastStepWork += tree.LastStepWork;
                    if (!done) return false;
                    phase++;
                    continue;
                }
                if (phase == 2 || phase == 6)
                {
                    var query = phase == 2 ? first : second;
                    bool done = query.Step(workBudget - LastStepWork);
                    LastStepWork += query.LastStepWork;
                    if (!done) return false;
                    phase++;
                    continue;
                }
                LastStepWork++;
                switch (phase)
                {
                    case 1:
                        first = firstTree.CreateQuery((target.x, target.y), Trees.Hits);
                        phase = 2;
                        break;
                    case 3:
                        if (first.Result != null) FirstEst = AITunnelSearch.EstTiles(first.Result.Count, first.Hits);
                        if (EdgeClosed == 0)
                        {
                            AllCapped = first.Result == null && FirstCapped;
                            Finish(first.Result);
                        }
                        else if (first.Result == null ||
                            (detourCheck && AITunnelSearch.NeedsDetourCheck(first.Result.Count, first.IntermediateHits > 0, EdgeClosed)))
                        { Passes = 2; phase = 4; }
                        else Finish(first.Result);
                        break;
                    case 5:
                        second = secondTree.CreateQuery((target.x, target.y), Trees.Hits);
                        phase = 6;
                        break;
                    case 7:
                        if (second.Result != null) DetourEst = AITunnelSearch.EstTiles(second.Result.Count, second.Hits);
                        if (first.Result == null)
                        {
                            UsedEdge = second.Result != null;
                            // An exhausted closed graph proves only that the edge must be opened. If the
                            // open query is capped, reachability is still unknown regardless of the first pass.
                            AllCapped = second.Result == null && second.Capped;
                            Finish(second.Result);
                        }
                        else
                        {
                            if (second.Result != null && AITunnelSearch.OfferDetour(FirstEst, DetourEst)) Detour = second.Result;
                            Finish(first.Result);
                        }
                        break;
                }
            }
            return IsCompleted;
        }
    }

    // Main-thread continuation. Standalone jobs validate their own batch before returning.
    // Shared jobs retain the captured position while the character keeps walking.
    public sealed class PlanJob
    {
        private readonly World server;
        private readonly int2 target;
        private readonly int damageOverride;
        private readonly bool allowEdge, detourCheck;
        private readonly PlanBatch batch;
        private readonly bool validateOnCompletion, useShared, walkOnly, noExplosive, noFill;
        private readonly Func<int2, ObjectID, bool> closeWall;   // 이동탐험 커밋 5 재검수 K3 (null: none)
        private readonly Dictionary<ObjectID, bool> explosiveObj = new Dictionary<ObjectID, bool>();
        private readonly TunnelPlan plan = new TunnelPlan();
        private readonly HashSet<int2> visited = new HashSet<int2>();
        private readonly HashSet<int2> toolShort = new HashSet<int2>();
        private readonly System.Diagnostics.Stopwatch searchTime = new System.Diagnostics.Stopwatch();
        private int unknown, toolShortN, phase, fillIndex;
        private string reason = "", fillRisk = "";
        public bool Changed => batch.Changed;
        public bool ValidationCompleted => batch.ValidationCompleted;
        public int LastValidationWork { get; private set; }
        private AITunnelSearch.FindWithDetourJob search;
        private SharedPlanSearch sharedSearch;
        private AITunnelMerge.Query merged;   // mergesearch: a batch single search on its group's continued expansion
        private HashSet<int2> mergedVisited;   // its separate search's visited set, made once when first read after the search finished
        private bool mergedFinished;   // alloc1 A3: no production code reads Visited (only merge-search-tests): it is not built at every finish
        private List<(int x, int y)> found, detour;
        private bool allCapped;
        private float est1, est2;
        private double ms1, ms2;
        public bool IsCompleted { get; private set; }
        private bool jobReleased;
        // 6-끊김수정.md (검수 F1): a job given up after an exception (a prewarm search) releases its batch registration, else
        // the batch never reaches validation (pending jobs) and the build cannot go on
        public void Abandon() { if (jobReleased) return; jobReleased = true; batch.FinishJob(); }
        public int LastStepWork { get; private set; }
        private TunnelPlan result;
        public TunnelPlan Result { get => Changed ? null : result; private set => result = value; }
        public string Reason => Changed ? batch.Reason : reason;

        public PlanJob(World server, Entity player, int2 target, int damageOverride = -1, bool allowEdge = false, bool detourCheck = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, AILegHint legHint = null)
            : this(new PlanBatch(server, player, null, true), target, damageOverride, allowEdge, detourCheck, true, false, walkOnly, noExplosive, closeWall, legHint) { }

        // 모드성능 S4 / S5: legHint — a walk on its way to a far target (TunnelSkill's trip): its last direction and the places it
        // backed out of, for the gate (AIWindowLeg.Pick); null: none (every decision's plan)
        private readonly AILegHint legHint;
        // the route's cost (the sum of the tile costs the search used: = the search's distance of its end) — of the first leg's end
        // for a first leg (merge-search-tests window checks the gate against the other edge tiles with it); -1 when no route
        internal long PathCost { get; private set; } = -1;
        public PlanBatch Batch => batch;

        internal PlanJob(PlanBatch batch, int2 target, int damageOverride, bool allowEdge, bool detourCheck, bool validateOnCompletion, bool useShared, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, AILegHint legHint = null, bool noFill = false)
        {
            this.legHint = legHint; legDiag = legHint != null && legHint.Diag;   // (read now: the walk sets it before each plan)
            // 폭발 벽 2차 C4: the explosive walls closed is its own search (never the shared trees)
            if (noExplosive) useShared = false;
            if (closeWall != null) useShared = false;   // 재검수 K3: its own search too
            if (noFill) useShared = false;   // crossfill X2 (M3): the fill tiles closed is its own search (the shared trees price them)
            this.noFill = noFill;
            this.closeWall = closeWall;
            this.noExplosive = noExplosive;
            this.batch = batch; server = batch.server; this.target = target;
            // 검수 F1: a walk-only plan opens no wall, so the edge policy (one pass with the edge closed, then open) and the
            // detour check say nothing about it: one plain local search
            if (walkOnly) { allowEdge = true; detourCheck = false; useShared = false; }
            this.damageOverride = damageOverride; this.allowEdge = allowEdge; this.detourCheck = detourCheck;
            this.validateOnCompletion = validateOnCompletion; this.useShared = useShared; this.walkOnly = walkOnly;
            plan.walkOnly = walkOnly; plan.noExplosive = noExplosive; plan.noFill = noFill;
            batch.RegisterJob(allowEdge);
        }

        public void RunUntilDone()
        {
            while (!Step(4096)) { }
        }

        // One unit is one initialization/finalization operation, one core search work unit, or one route tile.
        // Capturing the batch object scope is one indivisible query; work units do not imply a millisecond cap.
        public bool Step(int workBudget)
        {
            LastStepWork = 0;
            if (IsCompleted || workBudget <= 0) return IsCompleted;
            while (!IsCompleted && LastStepWork < workBudget)
            {
                if (phase == 4)
                {
                    batch.BeginReadStep();
                    searchTime.Start();
                    bool done;
                    try
                    {
                        if (sharedSearch != null)
                        {
                            done = sharedSearch.Step(workBudget - LastStepWork);
                            LastStepWork += sharedSearch.LastStepWork;
                        }
                        else if (merged != null)
                        {
                            done = merged.Step(workBudget - LastStepWork);
                            LastStepWork += merged.LastStepWork;
                            if (done && merged.NeedsFallback)
                            {
                                // the target is a closed edge wall of pass 1 (the separate search enters it, the shared
                                // expansion does not): the separate search, as before
                                merged = null; batch.MergeFallbacks++;
                                search = NewSearch();
                                done = false;
                            }
                        }
                        else
                        {
                            done = search.Step(workBudget - LastStepWork);
                            LastStepWork += search.LastStepWork;
                        }
                    }
                    finally { searchTime.Stop(); }
                    if (!done) return false;
                    phase = 5;
                    continue;
                }
                if (phase == 11)
                {
                    // farleg: the front gate's scan of the window (AIWindowLeg.FrontJob: ScanTiles tiles or one route a unit)
                    bool scanned = frontJob.Step(workBudget - LastStepWork);
                    LastStepWork += frontJob.LastStepWork;
                    if (!scanned) return false;
                    if (!FrontDone()) continue;   // pass 2's scan begun
                    if (plan.passes == 2) TwoPass++;
                    phase = found == null ? 8 : 6;
                    continue;
                }
                if (phase == 12)
                {
                    // crossfill X4 (3-3, M8): the plan with the fill tiles closed, run here at the job's end (PlanC and the walk get one result)
                    bool closedDone;
                    try { closedDone = noFillJob.Step(workBudget - LastStepWork); }
                    catch { try { noFillJob.Abandon(); } catch { } throw; }
                    LastStepWork += noFillJob.LastStepWork;
                    if (!closedDone) return false;
                    detour = null; plan.alt = null;   // (the fill way's edge detour is not offered)
                    phase = 8;
                    continue;
                }
                if (phase == 9)
                {
                    bool validated = StepValidation(Math.Min(32, workBudget - LastStepWork));
                    LastStepWork += LastValidationWork;
                    if (!validated) return false;
                    if (Changed) { Result = null; IsCompleted = true; return true; }
                    phase = 10;
                    continue;
                }
                if (phase == 0 && !batch.Ready)
                {
                    batch.StepCapture(workBudget - LastStepWork);
                    LastStepWork += batch.LastStepWork;
                    if (!batch.Ready || LastStepWork >= workBudget) return false;
                }
                LastStepWork++;
                switch (phase)
                {
                    case 0:
                        Calls++;
                        plan.damage = batch.Damage; plan.miningEffect = batch.MiningEffect; plan.damageNote = batch.DamageNote;
                        if (damageOverride > 0) { plan.damage = damageOverride; plan.damageNote = $"시험용 가정 피해 {damageOverride}"; }
                        phase = 3;
                        break;
                    case 3:
                        if (!useShared && !validateOnCompletion && !PlanBatch.MergeOff && closeWall == null)   // (a search with closed walls is its own: 재검수 K3)
                        {
                            // mergesearch: a batch single search (prewarm, PreparePlan, PlanC) continues its group's expansion
                            var g = batch.MergeGroupFor(plan.damage, walkOnly, noExplosive, noFill);
                            bool closedPass = !allowEdge;
                            merged = new AITunnelMerge.Query(first => g.Get(first && closedPass), (target.x, target.y), HitsAt, detourCheck && !allowEdge, closedPass);
                            batch.MergeRequests++;
                        }
                        else if (!useShared) search = NewSearch();
                        else sharedSearch = new SharedPlanSearch(batch.Trees(plan.damage), target, allowEdge, detourCheck);
                        phase = 4;
                        break;
                    case 5:
                        ReadSearchResult();
                        if (found == null && batch.WindowRadius > 0 && WindowLeg()) { phase = 11; break; }   // 모드성능 S4: a far target's first leg (one unit: ≤ 4·2R edge reads + the leg's parents); farleg: the front scan stepped (phase 11)
                        if (plan.passes == 2) TwoPass++;
                        phase = found == null ? 8 : 6;
                        break;
                    case 6:
                        if (FillNext(plan, found)) break;
                        plan.SetRiskText(server, fillRisk);
                        foreach (var b in plan.breaks.Values) if (b.kind == PathBreak.Object) { plan.damageNote += "; " + batch.BreakNote; break; }   // 검수 작은 것 7
                        if (batch.RootNote != batch.DamageNote) foreach (var b in plan.breaks.Values) if (b.kind == PathBreak.RootTile) { plan.damageNote += $"; 뿌리는 {batch.RootNote}(피해 {batch.RootDamage}, 광선 무기는 벽만)"; break; }   // 실기결함 1
                        if (batch.FillCaps != null && plan.fills.Count > 0) plan.fillBag = batch.FillCaps.Total;   // crossfill X4: the bag's fill items said with the plan (재검수 N1: only a plan that fills — no side object else)
                        if (!noFill && FillShort()) { phase = 12; break; }   // crossfill X4 (3-3): more fill tiles than the bag's items — the plan with them closed
                        if (shutEdge != null && plan.edgeLeg == null)   // crossfill2 검수5 I1: a pocket's leg — its old edge leg, as far leg off builds it
                        {
                            var og = oldGate;
                            plan.edgeLeg = new TunnelPlan { damage = plan.damage, miningEffect = plan.miningEffect, damageNote = plan.damageNote, walkOnly = plan.walkOnly, noExplosive = plan.noExplosive, noFill = plan.noFill, sharedSearch = plan.sharedSearch,
                                partial = true, gate = new int2(og.Tile.x, og.Tile.y), estRestTiles = (int)Math.Min(int.MaxValue, AIWindowLeg.H(og.Tile, (target.x, target.y))), edgeRoute = oldSecond, legTurned = og.Turned, legTaboo = og.Tabooed,
                                gateScore = og.Score, planDrift = shutEdgeDrift, frontRun = true, front = plan.front, frontFacts = plan.frontFacts, frontWords = plan.frontWords, startH = plan.startH, shutEdge = true };
                            fillIndex = 0; fillRisk = ""; phase = 13;
                            break;
                        }
                        if (detour == null) { phase = 8; break; }
                        plan.alt = new TunnelPlan { damage = plan.damage, miningEffect = plan.miningEffect, damageNote = plan.damageNote, edgeRoute = true, sharedSearch = plan.sharedSearch };
                        fillIndex = 0; fillRisk = ""; phase = 7;
                        break;
                    case 7:
                        if (FillNext(plan.alt, detour)) break;
                        plan.alt.SetRiskText(server, fillRisk);
                        phase = 8;
                        break;
                    case 13:
                        {
                            // crossfill2 검수5 I1: the old edge leg's tiles, walls and fill tiles (one tile a unit, as the plan's); too few blocks for its
                            // fill tiles: no old edge leg (the pocket's leg stays)
                            var el = plan.edgeLeg;
                            if (FillNext(el, shutEdge)) break;
                            el.SetRiskText(server, fillRisk);
                            if (batch.FillCaps != null && el.fills.Count > 0)
                            {
                                if (AIFillCross.Enough(batch.FillCaps.Items, el.FillsOf(FillKind.Water), el.FillsOf(FillKind.Pit), el.FillsOf(FillKind.Lava), out _)) el.fillBag = batch.FillCaps.Total;
                                else plan.edgeLeg = null;
                            }
                            phase = 8;   // (a pocket's leg has no edge detour: FrontDone set detour null)
                            break;
                        }
                    case 8:
                        batch.FinishJob(); jobReleased = true;
                        if (validateOnCompletion) { BeginValidation(); phase = 9; }
                        else phase = 10;
                        break;
                    case 10:
                        FinishSearch();
                        if (found == null && plan.windowCut) reason += WindowCutWords(batch.WindowRadius);   // 모드성능 S4
                        if (found != null) PathCost = RouteCost(found);
                        LastToolShortRed = plan.toolShortRed;
                        Result = found == null ? null : plan;
                        if (noFillJob != null) FillShortResult();   // crossfill X4
                        if (batch.FillCaps != null && validateOnCompletion && merged == null && sharedSearch == null && StaleWorth()) NoteStale();   // crossfill2 검수 I3 · 재검수 N1: the walk's own plan only, no way or a way round
                        IsCompleted = true;
                        break;
                }
            }
            return IsCompleted;
        }

        private int Hits(PlanBatch.TileFact f) => batch.HitsOf(f, plan.damage);

        private AITunnelSearch.FindWithDetourJob NewSearch() =>
            new AITunnelSearch.FindWithDetourJob((batch.Start.x, batch.Start.y), (target.x, target.y),
                batch.WinLo, batch.WinHi,   // 모드성능 S4: the decision window (was the whole known map)
                (x, y) => Cost(new int2(x, y)), OpensEdgeAt, HitsAt, detourCheck && !allowEdge);

        // ---- 모드성능 S4 (설계 2-A, AIWindowLeg): the window's first leg
        public static string WindowCutWords(int r) => $"; 판단 창(반경 {r}칸) 안에서 본 것이며 창 밖으로 돌아오는 길은 계산하지 않음";
        // the passes of the finished search (its distances and parents); d2 null when pass 2 did not run
        private void SearchPasses(out AIWindowLeg.Dist d1, out Func<(int x, int y), (int x, int y)> p1, out AIWindowLeg.Dist d2, out Func<(int x, int y), (int x, int y)> p2)
        {
            d1 = null; p1 = null; d2 = null; p2 = null;
            if (sharedSearch != null)
            {
                var a = sharedSearch.FirstTree; var b = sharedSearch.SecondTree;
                if (a != null) { d1 = a.TryDistance; p1 = a.ParentOf; }
                if (b != null) { d2 = b.TryDistance; p2 = b.ParentOf; }
            }
            else if (merged != null)
            {
                var a = merged.Pass1; var b = merged.Pass2;
                if (a != null) { d1 = a.TryDistance; p1 = a.Parent; }
                if (b != null) { d2 = b.TryDistance; p2 = b.Parent; }
            }
            else if (search != null)
            {
                var a = search.FirstSearch; var b = search.SecondSearch;
                if (a != null) { d1 = a.TryDistance; p1 = a.ParentOf; }
                if (b != null) { d2 = b.TryDistance; p2 = b.ParentOf; }
            }
        }
        // No route in the window: a target outside it gets the leg to the best gate of pass 1 (the edge kept closed: pol.edge-door-first),
        // else of pass 2 (the edge open: edgeRoute); a target inside it is only marked when the search reached the window's edge.
        // farleg: true when a front scan was begun (phase 11 steps it; FrontDone ends it)
        private bool WindowLeg()
        {
            SearchPasses(out var d1, out var p1, out var d2, out var p2);
            if (d1 == null) return false;
            var start = (batch.Start.x, batch.Start.y); var t = (target.x, target.y);
            bool inside = AIWindowLeg.Inside(start, batch.WindowRadius, t);
            var g = AIWindowLeg.Pick(start, batch.WinLo, batch.WinHi, t, d1, inside ? null : legHint);
            bool second = false;
            if (!g.Found && d2 != null) { g = AIWindowLeg.Pick(start, batch.WinLo, batch.WinHi, t, d2, inside ? null : legHint); second = true; }
            oldGate = g; oldSecond = second; oldInside = inside; fp1 = p1; fd2 = d2; fp2 = p2;
            // farleg F0: a walk's far plan (legHint: TunnelSkill) computes the front gate beside the old one — logged only.
            // farleg F1 (batch.FarLeg, AIPlayers/farleg.on): every target with no way in the window — the front gate decides (D1·D3·D5)
            frontUse = batch.FarLeg;
            frontDiag = frontUse || !inside && legDiag;   // 검수 M3: off, only the plans the walk marks (the first, and one a leg's way on: AITrip.LegDue) — not every replan
            if (frontDiag)
            {
                frontSecond = false;
                frontJob = new AIWindowLeg.FrontJob(start, batch.WinLo, batch.WinHi, t, d1, p1, legHint, ClassifyFn);
                return true;
            }
            OldLeg();
            return false;
        }
        // crossfill X4 (3-3, M8): the route's fill tiles more than the bag's items (AIFillCross.Enough) — the plan with them closed (noFill: its own
        // search) runs once more at this job's end; its way is the result with the fact (fillNote), or none with the fact in the reason
        // (검수 S10: in one object made only when used — the switch off makes none)
        private sealed class FillSide { public PlanJob job; public (int w, int p, int l, int need, int bag) shortc; public Dictionary<string, int> why; }
        private FillSide fs;
        private PlanJob noFillJob { get => fs?.job; set => (fs ?? (fs = new FillSide())).job = value; }
        private (int w, int p, int l, int need, int bag) fillShort { get => fs?.shortc ?? default; set => (fs ?? (fs = new FillSide())).shortc = value; }
        private bool FillShort()
        {
            var caps = batch.FillCaps;
            if (caps == null || plan.fills.Count == 0) return false;
            int w = plan.FillsOf(FillKind.Water), p = plan.FillsOf(FillKind.Pit), l = plan.FillsOf(FillKind.Lava);
            if (AIFillCross.Enough(caps.Items, w, p, l, out int have)) return false;
            fillShort = (w, p, l, w + p + l, have);
            noFillJob = new PlanJob(batch, target, damageOverride, allowEdge, detourCheck, false, false, walkOnly, noExplosive, closeWall, legHint, true);
            return true;
        }
        // crossfill2 검수 I3 (HEAD 결정): the out-of-view tiles last seen blocked whose layers read walkable now (kept shut) — TUNNEL-STALE, once a target and
        // count, with up to 12 tiles nearest the target first and their top layer: the live run sees whether they were water filled since (2-4b) or an
        // object. 재검수 N1: only the walk's own plan (a body plan, its own search: validateOnCompletion, not merged / shared — the decisions' plans never),
        // and only when it found no way or a way round (the route longer than the 4-way distance + DetourSlack); the value is the count alone
        const int DetourSlack = 8, StaleShown = 12;
        private bool StaleWorth() => found == null || found.Count > Math.Abs(target.x - batch.Start.x) + Math.Abs(target.y - batch.Start.y) + DetourSlack;
        private void NoteStale()
        {
            var hits = new List<int2>();
            bool why = batch.FillCaps.StaleWhy; int opened = 0;   // mapwhy (설계 4-6): the reasons and the tiles opened, said with the switch on only
            foreach (var vt in Visited)
                if (batch.TryFact(vt, out var vf)) { if (vf.StaleBlocked || walkOnly && vf.StaleOpen) hits.Add(vt); else if (vf.StaleOpen) opened++; }   // (검수 사소 1: a walk-only search keeps a stale-open tile shut)
            int n = hits.Count;
            if (n == 0) return;
            hits.Sort((a, b) => math.distancesq((float2)a, (float2)target).CompareTo(math.distancesq((float2)b, (float2)target)));
            var l = new List<string>(); var rd = new AITileReader(server);
            for (int i = 0; i < hits.Count && i < StaleShown; i++) { var vt = hits[i]; rd.Read(vt, out var sc); l.Add($"({vt.x},{vt.y}):top={sc.Top.tileType}/{sc.Top.tileset}{(sc.HasWater ? ",water" : "")}{(why ? $" why={AIMapWhy.Letter(batch.TryFact(vt, out var wf) ? wf.StaleWhy : AIMapWhy.Unknown)}" : "")}"); }
            AIPlaceGoal.LogChangedBy($"stale:{target.x},{target.y}", $"{n}", $"TUNNEL-STALE to=({target.x},{target.y}) {(found == null ? "found=no" : $"found=yes path={found.Count}")} stale={n}{(why ? $" open={opened}" : "")} at={string.Join(" ", l)}{(n > StaleShown ? $" (+{n - StaleShown})" : "")} (out of view, last seen blocked, layers walkable now: shut until seen)");
        }
        private void FillShortResult()
        {
            var (w, p, l, need, have) = fillShort;
            var r = noFillJob.Result;
            if (r != null) { r.fillNote = " " + AIFillCross.RoundWords(w, p, l, r.path.Count - plan.path.Count, need, have) + "."; r.fillBag = plan.fillBag; Result = r; PathCost = noFillJob.PathCost; }
            else { Result = null; reason = noFillJob.Reason + "; " + AIFillCross.ShortWords(w, p, l, need, have); }
        }
        // crossfill X4 (5절): why the water / pit tiles a plan met were not fill tiles (blocks, a base, lava) — counted by FrontClassify
        private HashSet<(int x, int y)> frontOverGround, frontStale;   // crossfill2 D1: the far-leg facts' water over ground / remembered-blocked tiles (FrontClassify asks a tile more than once: a set)
        private Dictionary<string, int> fillWhy { get => fs?.why; set => (fs ?? (fs = new FillSide())).why = value; }
        private void NoteFillWhy(int x, int y, FillKind k)
        {
            var caps = batch.FillCaps; if (caps == null || k == FillKind.None) return;
            string why = AIFillCross.WhyNot(caps, k, caps.InBase != null && caps.InBase(x, y), caps.Banned?.Invoke(x, y) == true);   // 재검수 R3: the member's failed cells said so if (why == "") return;
            if (fillWhy == null) fillWhy = new Dictionary<string, int>();
            fillWhy.TryGetValue(why, out int n); fillWhy[why] = n + 1;
        }
        private AIWindowLeg.Gate oldGate; private bool oldSecond, oldInside, frontDiag, frontSecond, frontUse;
        private List<(int x, int y)> shutEdge; private double shutEdgeDrift;   // crossfill2 검수5 I1: a pocket's leg's old edge route (null: none)
        private Func<(int x, int y), (int x, int y)> fp1, fp2; private AIWindowLeg.Dist fd2;
        private AIWindowLeg.FrontJob frontJob;
        private ObjectID frontToolShortExample = ObjectID.None;
        private bool legDiag;
        private AIWindowLeg.Classify _classifyFn; private AIWindowLeg.Classify ClassifyFn => _classifyFn ?? (_classifyFn = FrontClassify);   // 검수 M3: one delegate a job
        // the old gate (모드성능 S4, as before)
        private void OldLeg()
        {
            var g = oldGate; bool second = oldSecond;
            var start = (batch.Start.x, batch.Start.y); var t = (target.x, target.y);
            if (oldInside) { if (g.Found) { plan.windowCut = true; batch.WindowCuts++; } return; }
            if (!g.Found) return;   // the start's area lies inside the window: no way out of it at all (the reason as before)
            var route = AIWindowLeg.Route(start, g.Tile, second ? fp2 : fp1);
            if (route == null || route.Count == 0) return;
            found = route; detour = null;
            plan.partial = true; plan.gate = new int2(g.Tile.x, g.Tile.y);
            plan.estRestTiles = (int)Math.Min(int.MaxValue, AIWindowLeg.H(g.Tile, t));
            plan.edgeRoute = second; plan.legTurned = g.Turned; plan.legTaboo = g.Tabooed;
            plan.gateScore = g.Score;
            batch.FarPlans++;
        }
        // the front scan done: pass 2's scan when pass 1 has no front gate (pol.edge-door-first, as the old gate; false: begun), then
        // its facts kept on the plan and the old gate applied (F0: the front gate is not used)
        private bool FrontDone()
        {
            var fj = frontJob;
            if (!fj.Result.Found && !frontSecond && fd2 != null)
            {
                frontSecond = true; frontToolShortExample = ObjectID.None; frontOverGround = null; frontStale = null;   // 검수 L5: pass 2 names its own example
                frontJob = new AIWindowLeg.FrontJob((batch.Start.x, batch.Start.y), batch.WinLo, batch.WinHi, (target.x, target.y), fd2, fp2, legHint, ClassifyFn);
                return false;
            }
            plan.frontRun = true; plan.front = fj.Result; plan.frontFacts = fj.Facts; plan.startH = fj.StartH;
            plan.frontWords = AIWindowLeg.BlockWords(fj.Facts, plan.toolShortSeen, frontToolShortExample == ObjectID.None ? "" : frontToolShortExample.ToString(), plan.damage);   // 검수 M5: the damage said as before
            // crossfill X4 (5절) · crossfill2 D1 (실기 2 P1:4498·6472): with crossfill on (fillWhy is only kept then) the far-leg facts say the C1·C3 facts —
            // their water split into the water / pits not filled (and why) and the water over ground (no way, a press stands a wall), their blocked
            // tiles into the objects / doors / closed walls and the tiles only remembered blocked out of view. Off: the far-leg words as before
            if (batch.FillCaps != null) plan.frontWords = FillFrontWords(plan.frontWords, fj.Facts, frontOverGround?.Count ?? 0, frontStale?.Count ?? 0);
            // farleg F1: a front gate is the leg — a far target's (D1), or an inside target's whose side is unseen ground (D5)
            if (frontUse && fj.Result.Found && fj.Route != null && fj.Route.Count > 0 && (!oldInside || fj.Result.Unseen))   // 검수 M1: D5 by the gate's own fact (unseen ground next to it), not the window's count
            {
                var t = (target.x, target.y);
                found = fj.Route; detour = null;
                plan.partial = true; plan.gate = new int2(fj.Result.Tile.x, fj.Result.Tile.y);
                plan.estRestTiles = (int)Math.Min(int.MaxValue, AIWindowLeg.H(fj.Result.Tile, t));
                plan.edgeRoute = frontSecond; plan.legTurned = fj.Result.Turned; plan.legTaboo = fj.Result.Tabooed;
                plan.gateScore = oldGate.Score; plan.planDrift = fj.Result.PlanDrift;
                plan.gateFront = true; plan.nearFront = oldInside;
                plan.FrontAtEdge = fj.Result.AtEdge;
                if (!oldInside) batch.FarPlans++;
                // crossfill2 검수5 I1 (HEAD 결정 2026-11-25): a pocket's leg (ShutLeg: Gate.Open false) keeps the old edge gate's leg of this search
                // beside it (far leg off's, OldLeg's route; built at the end: TunnelPlan.edgeLeg) — the retreats take it (TunnelPlan.RetreatLeg)
                if (!fj.Result.Open && !oldInside && oldGate.Found)
                {
                    var er = AIWindowLeg.Route((batch.Start.x, batch.Start.y), oldGate.Tile, oldSecond ? fp2 : fp1);
                    if (er != null && er.Count > 0) { shutEdge = er; shutEdgeDrift = AIWindowLeg.RouteDrift(er, t, fj.Best); }
                }
                return true;
            }
            OldLeg();
            if (found != null && plan.partial) plan.planDrift = AIWindowLeg.RouteDrift(found, (target.x, target.y), fj.Best);
            // farleg F1 (D3): a far target with no front gate stays a choice — the old gate's leg kept, the facts said (FarNote); a dig
            // walk stops at once (D2: TunnelSkill.TripLeg)
            if (frontUse && found != null && plan.partial) { plan.noCloser = true; plan.oldAway = AITrip.Dist((plan.gate.x, plan.gate.y), (target.x, target.y)) > fj.StartH; }   // 검수 M5: "away" said only when it is
            return true;
        }
        private string FillFrontWords(string words, AIWindowLeg.Facts f, int overGround, int stale)
        {
            if (f.Water > 0)
            {
                string top = ""; int tn = 0;
                if (fillWhy != null) foreach (var kv in fillWhy) if (kv.Value > tn || kv.Value == tn && string.CompareOrdinal(kv.Key, top) < 0) { top = kv.Key; tn = kv.Value; }
                var w = new List<string>(2);
                if (f.Water - overGround > 0) w.Add($"목표 쪽 메우지 않은 물·구덩이 {f.Water - overGround}칸{(top == "" ? "" : $"({top})")}");
                if (overGround > 0) w.Add($"목표 쪽 바닥 위 물 {overGround}칸(지나갈 수 없고 메우면 벽이 섬)");
                words = words.Replace($"목표 쪽 물·구덩이 {f.Water}칸", string.Join("; ", w));
            }
            if (f.Other > 0 && stale > 0)
            {
                var o = new List<string>(2);
                if (f.Other - stale > 0) o.Add($"목표 쪽 막힌 칸(물체·문·닫은 벽) {f.Other - stale}칸");
                o.Add($"목표 쪽 화면 밖에서 막힘으로 기억한 칸 {stale}칸(지금은 걷는 칸으로 읽힘 — 가서 다시 보면 열릴 수 있음)");
                words = words.Replace($"목표 쪽 막힌 칸(물체·문·닫은 벽) {f.Other}칸", string.Join("; ", o));
            }
            return words;
        }
        // what an unsettled tile next to the settled ground is (only tiles the search asked: no new read)
        private AIWindowLeg.Block FrontClassify(int x, int y)
        {
            if (!batch.TryFact(new int2(x, y), out var f) || !f.Known) return AIWindowLeg.Block.Unknown;
            if (f.Wall || f.Break == PathBreak.RootTile)
            {
                if (batch.CostOf(f, plan.damage) >= 0) return AIWindowLeg.Block.Other;   // a wall closed for this plan (walk only, explosive, edge, someone else's)
                if (frontToolShortExample == ObjectID.None) frontToolShortExample = f.Object;
                return AIWindowLeg.Block.ToolShort;
            }
            if (!f.Walkable && (f.Break == PathBreak.None || f.Break == PathBreak.Fill)) { NoteFillWhy(x, y, f.Fill); if (f.WaterOverGround) (frontOverGround ?? (frontOverGround = new HashSet<(int x, int y)>())).Add((x, y)); return AIWindowLeg.Block.Water; }   // crossfill X2: a fill tile a plan kept closed (noFill, walk only) is water too
            if (f.StaleBlocked || walkOnly && f.StaleOpen) (frontStale ?? (frontStale = new HashSet<(int x, int y)>())).Add((x, y));   // crossfill2 D1: a tile last seen blocked, open now (out of view) — said apart
            return AIWindowLeg.Block.Other;
        }
        private long RouteCost(List<(int x, int y)> route)
        {
            long c = 0;
            foreach (var q in route)
            {
                if (!batch.TryFact(new int2(q.x, q.y), out var f)) return -1;
                c += walkOnly ? f.Cost : batch.CostOf(f, plan.damage);
            }
            return c;
        }

        // The tiles this search asked the cost of, in the order first asked (a never-cleared HashSet enumerates in insertion
        // order). A merged search: its separate search's set, built once from the shared expansion's records when the
        // search finished (mergesearch-review 1: a HashSet, no allocation per call). Read only.
        // alloc1 A3: built at the first read (the shared expansions only grow: the prefix it reads is the one at the finish)
        internal IReadOnlyCollection<int2> Visited
        {
            get
            {
                if (merged == null || !mergedFinished) return visited;
                if (mergedVisited == null)
                {
                    mergedVisited = new HashSet<int2>();
                    foreach (var t in merged.Visited()) mergedVisited.Add(new int2(t.x, t.y));
                }
                return mergedVisited;
            }
        }

        private int Cost(int2 t)
        {
            var f = batch.Fact(t);
            if (walkOnly) { if (visited.Add(t) && !f.Known) unknown++; return f.Solid || f.StaleOpen ? -1 : f.Cost; }   // 검수 F1: open tiles only (mapwhy 검수 I2: a stale-open tile is no open tile)
            int cost = batch.CostOf(f, plan.damage);   // AIPathBreak (검수 작은 것 6·7: objects by the weapon, shared by their tiles)
            if (noExplosive && f.Wall && cost >= 0 && ExplosiveObj(f.Object)) { visited.Add(t); return -1; }   // 폭발 벽 2차 C4: no way through an explosive wall
            if (noFill && f.Break == PathBreak.Fill) { visited.Add(t); return -1; }   // crossfill X2 (3-3): the fill tiles closed
            // crossfill X3 (3-4b, M1): closeWall asked of a fill tile too (ObjectID.None) — the cells the walk failed to fill (TunnelSkill's ban)
            if (closeWall != null && f.Break == PathBreak.Fill && cost >= 0 && closeWall(t, ObjectID.None)) { visited.Add(t); return -1; }
            if (closeWall != null && f.Wall && cost >= 0 && closeWall(t, f.Object)) { visited.Add(t); return -1; }   // 이동탐험 커밋 5 재검수 K3: a wall closed for this search (null: none, as before)
            if (visited.Add(t))
            {
                if (!f.Known) unknown++;
                else if (f.Wall && cost < 0)
                {
                    toolShort.Add(t);
                    if (plan.toolShortExample == ObjectID.None) plan.toolShortExample = f.Object;
                    if (f.WallOk) plan.toolShortRed = plan.toolShortRed == 0 ? f.Red : math.min(plan.toolShortRed, f.Red);
                }
            }
            return cost;
        }

        private bool ExplosiveObj(ObjectID obj)
        {
            if (obj == ObjectID.None) return false;
            if (!explosiveObj.TryGetValue(obj, out bool x)) { try { x = AIWallData.IsExplosive(server, obj); } catch { x = false; } explosiveObj[obj] = x; }
            return x;
        }

        private bool OpensEdgeAt(int x, int y) => !allowEdge && batch.OpensEdge(new int2(x, y));
        private int HitsAt(int x, int y) => batch.TryFact(new int2(x, y), out var f) ? Hits(f) : 0;

        public void BeginValidation() => batch.BeginValidation();
        public bool StepValidation(int workBudget)
        {
            bool done = batch.StepValidation(workBudget);
            LastValidationWork = batch.LastStepWork;
            if (Changed) Result = null;
            return done;
        }

        private void ReadSearchResult()
        {
            if (sharedSearch != null)
            {
                found = sharedSearch.Result; detour = sharedSearch.Detour;
                plan.edgeRoute = sharedSearch.UsedEdge; plan.edgeClosed = sharedSearch.EdgeClosed;
                plan.firstCapped = sharedSearch.FirstCapped; plan.passes = sharedSearch.Passes;
                allCapped = sharedSearch.AllCapped; est1 = sharedSearch.FirstEst; est2 = sharedSearch.DetourEst;
                ms1 = sharedSearch.Ms1; ms2 = sharedSearch.Ms2;
                plan.sharedSearch = true;
                plan.toolShortSeen = sharedSearch.Trees.ToolShortCount;
                plan.toolShortRed = sharedSearch.Trees.ToolShortRed;
                plan.toolShortExample = sharedSearch.Trees.ToolShortExample;
                unknown = sharedSearch.Trees.Unknown;
            }
            else if (merged != null)
            {
                found = merged.Result; detour = merged.Detour;
                plan.edgeRoute = merged.UsedEdge; plan.edgeClosed = merged.EdgeClosed;
                plan.firstCapped = merged.FirstCapped; plan.passes = merged.Passes;
                allCapped = merged.AllCapped; est1 = merged.FirstEst; est2 = merged.DetourEst;
                ms1 = merged.Ms1; ms2 = merged.Ms2;
                var facts = merged.Facts;   // the folds PlanJob.Cost makes on its visits, at this target's prefix
                unknown = facts.Unknown; toolShortN = facts.ToolShort;
                if (!walkOnly)
                {
                    plan.toolShortRed = facts.Red;
                    if (facts.HasExample || facts.ToolShort > 0) plan.toolShortExample = (ObjectID)facts.Example;
                }
                plan.toolShortSeen = toolShortN;
                mergedFinished = true;   // alloc1 A3: the visited set is made when read (Visited)
                if (merged.FromExisting) batch.MergeFromExisting++;
                batch.MergeSingleExpanded += merged.SingleExpanded;
            }
            else
            {
                found = search.Result; detour = search.Detour;
                plan.edgeRoute = search.UsedEdge; plan.edgeClosed = search.EdgeClosed;
                plan.firstCapped = search.FirstCapped; plan.passes = search.Passes;
                allCapped = search.AllCapped; est1 = search.FirstEst; est2 = search.DetourEst;
                ms1 = search.Ms1; ms2 = search.Ms2;
                toolShortN = toolShort.Count;
                plan.toolShortSeen = toolShortN;
            }
        }

        private void FinishSearch()
        {
            plan.searchMs = (float)searchTime.Elapsed.TotalMilliseconds;
            int passes = plan.passes;
            if (plan.edgeClosed > 0)
            {
                // 검수 H3: once per target and result (the times change every call; the build's sum line stays every decision)
                string result = $"{(plan.edgeRoute ? (plan.firstCapped ? "the first pass hit its search cap, the second opens them" : "no way without them, the second pass opens them") : found == null ? (allCapped ? "not found within the search (cap)" : "no way either way") : detour != null ? $"first way {found.Count} tiles est {est1:F0}, edge way {detour.Count} tiles est {est2:F0} -> offered" : passes == 2 ? $"first way {found.Count} tiles est {est1:F0} kept (edge way est {est2:F0})" : "a way without them")}" +
                    $" ({(plan.sharedSearch ? "shared search observed edge walls" : "edge walls met")} {plan.edgeClosed}; detour check {(detourCheck ? $"on at {AITunnelSearch.DetourMinTiles} tiles or walls, gain {AITunnelSearch.DetourGainTiles} tiles" : "off")})" +
                    (plan.partial ? $" [window first leg to ({plan.gate.x},{plan.gate.y}), rest ~{plan.estRestTiles}]" : "");   // 모드성능 S4
                AIPlaceGoal.LogChangedBy($"tunnel:{target.x},{target.y}", result,
                    $"TUNNEL: plan to ({target.x},{target.y}) ({(plan.sharedSearch ? "shared tree query; tree times cumulative" : "cache miss")}) with the edge walls closed: passes {passes} ({ms1:F1} ms{(passes == 2 ? $" + {ms2:F1} ms" : "")}); {result}");
            }
            LastToolShortRed = plan.toolShortRed;
            if (found == null)
            {
                // farleg F1 (D4): what is on the target's side first — the unseen ground before a tool-short wall, and a tool-short wall
                // said to block only when it is on the target's side (the others: not on its side)
                if (batch.FarLeg && plan.frontRun && plan.front.Settled > 0 && !allCapped)
                {
                    reason = $"{(plan.sharedSearch ? "공유 검색에서 관측한 범위에 뚫을 수 있는 경로 없음" : walkOnly ? "열린 아는 길 없음" : "뚫을 수 있는 길 없음")}: {plan.frontWords}";
                    if (plan.sharedSearch && sharedSearch.Trees.UnknownWalls > 0) reason += $"; 벽 정보 미확인 {sharedSearch.Trees.UnknownWalls}칸";
                    return;
                }
                if (plan.sharedSearch)
                {
                    reason = allCapped ? "공유 검색 상한 안에 경로를 찾지 못함(길 없음은 미확정)"
                        : "공유 검색에서 관측한 범위에 뚫을 수 있는 경로 없음";
                    if (plan.toolShortSeen > 0) reason += $"; 도구 부족 벽 {plan.toolShortSeen}개 관측({plan.toolShortExample}, 추정 피해 {plan.damage})";
                    if (unknown > 0) reason += $"; 미관측 경계 {unknown}칸";
                    if (sharedSearch.Trees.UnknownWalls > 0) reason += $"; 벽 정보 미확인 {sharedSearch.Trees.UnknownWalls}칸";
                    return;
                }
                if (walkOnly)
                {
                    reason = allCapped ? "이번 검색 예산 안에 열린 길을 찾지 못함(탐색 상한, 길 없음은 미확정)"
                        : unknown > 0 ? "열린 아는 길 없음(아직 못 본 곳을 지나야 함)" : "열린 아는 길 없음";
                    return;
                }
                // crossfill2 C1 (실기 P1 t=1484.2, D3 '무엇에 막혔는지 말함'): with the switch on, every kind that stopped the search is said —
                // the unseen ground, the water / pits not filled (and why), the tool-short walls; the tool-short words kept (AIOutcomes.ToolShortText)
                if (!allCapped && batch.FillCaps != null)
                {
                    var parts = new List<string>();
                    if (unknown > 0) parts.Add($"아직 못 본 곳을 지나야 함(경계 {unknown}칸)");
                    int water = 0, overGround = 0; string why = "";   // (재검수 N1: the tiles read from the own search only — a merged one would build its visited set: its words without them)
                    if (merged == null) foreach (var vt in Visited) if (batch.TryFact(vt, out var vf) && vf.WaterOverGround) overGround++; else if (batch.TryFact(vt, out vf) && vf.Fill != FillKind.None && vf.Break != PathBreak.Fill) { water++; if (why == "") why = AIFillCross.WhyNot(batch.FillCaps, vf.Fill, batch.FillCaps.InBase != null && batch.FillCaps.InBase(vt.x, vt.y), batch.FillCaps.Banned?.Invoke(vt.x, vt.y) == true); }
                    if (water > 0) parts.Add($"메우지 않은 물·구덩이 {water}칸{(why == "" ? "" : $"({why})")}");
                    if (overGround > 0) parts.Add($"바닥 위 물 {overGround}칸(지나갈 수 없고 메우면 벽이 섬)");   // crossfill2 C3
                    if (toolShortN > 0) parts.Add($"도구 부족 벽 {toolShortN}개({plan.toolShortExample}, 추정 피해 {plan.damage})");
                    reason = parts.Count == 0 ? "뚫을 수 있는 길 없음" : "뚫을 수 있는 길 없음: " + string.Join("; ", parts);
                    return;
                }
                reason = allCapped ? $"이번 검색 예산 안에 경로를 찾지 못함(탐색 상한, 길 없음은 미확정); 관측한 도구 부족 벽 {toolShortN}개"
                    : toolShortN > 0 ? $"뚫을 수 있는 길 없음: 도구 부족 벽 {toolShortN}개({plan.toolShortExample}, 추정 피해 {plan.damage})로 막힘"
                    : unknown > 0 ? "뚫을 수 있는 길 없음: 아직 못 본 곳을 지나야 함" : "뚫을 수 있는 길 없음";
                return;
            }
        }

        // Each call adds at most one route tile and inspects its wall/risk data, so long paths and alternatives
        // cannot turn the completion frame into a synchronous path-copy/metadata scan.
        private bool FillNext(TunnelPlan to, List<(int x, int y)> route)
        {
            if (fillIndex >= route.Count) return false;
            var q = route[fillIndex++];
            var t = new int2(q.x, q.y);
            to.path.Add(t);
            bool known = batch.TryFact(t, out var f);
            if (known && f.StaleOpen) to.AddStale(t);   // mapwhy: a tile guessed open (StaleCost)
            if (known && f.Solid)
            {
                if (f.Break == PathBreak.Fill) { if (ReferenceEquals(to.fills, TunnelPlan.NoFills)) to.fills = new List<(int2, FillKind)>(); to.fills.Add((t, f.Fill)); return true; }   // crossfill X2 (B1): a fill tile apart from the walls (S10: its own list now)
                // 검수 작은 것 6: a multi-tile object is broken once — its second tile on the way is not another obstacle
                if (f.Break == PathBreak.Object)
                    foreach (var b in to.breaks.Values)
                        if (b.kind == PathBreak.Object && b.e.Index == f.BreakIndex && b.e.Version == f.BreakVersion) return true;
                int hits = Hits(f);
                to.walls.Add((t, f.Object, hits));
                if (f.Break != PathBreak.None) to.breaks[t] = (f.Break, new Entity { Index = f.BreakIndex, Version = f.BreakVersion });   // AIPathBreak
                to.totalHits += hits;
                if (fillRisk == "") fillRisk = f.Risk;
            }
            return true;
        }
    }

}

// --------------------------------------------------------------------------------------------- tunnel skill

// Digs toward a target: mines the next wall on the planned route, walks when the route is open, replans after every
// step. Done when the target wall is gone (wall target), the AI is next to the target (walkable target), or — for a
// creature — when the route is open (attacking is a separate decision).
public class TunnelSkill : AISkill
{
    private int2 _target;   // (crossfill2 검수 I4: may move beside an object once — RetargetBeside)
    private readonly bool _targetIsWall;
    private readonly bool _openIsEnough;
    private readonly string _what;
    private AISkill _child;
    private int _wallsMined, _steps;
    private int2 _childTarget;
    private bool _minedTarget, _goneOnArrival;
    private const int MaxWalkSegment = 30;
    private Dictionary<ObjectID, int> _invBefore;
    private float _lastProgress;
    private float _bestDist = float.MaxValue;
    private int _firstWalls = -1;
    // progressfix (2026-11-13): the plan this skill follows now (NextStep's, after its checks; every step replans).
    // Progress() reads the walls left and the hazard from it instead of searching the route again (~190 ms in a prep read).
    private TunnelPlan _plan;
    // 이동탐험 커밋 5 검수 1 K1: read only — the move rules see a destination walk's progress while it runs (the plan it follows now, walls broken so far)
    internal TunnelPlan PlanNow => _plan;
    internal int WallsMined => _wallsMined;

    // 제작대-놓기 실게임 D1 (코어-안전지대와 맞춘 조건): a goto / place / home walk or an enemy dig (its option set this; null = no check). A route
    // replanned while running onto edge walls the option did not state stops here with the edge sentence (the decision
    // gets it back); the same edge walls the option stated go on.
    public List<int2> EdgeOk;
    // 우회 사실: the "mine the edge" option's walk — plans with the edge open (its own key, digedge:x,y)
    private bool _allowEdge;
    public bool AllowEdge { get => _allowEdge; set { _allowEdge = value; if (value) Key = $"digedge:{_target.x},{_target.y}"; } }
    // 반복오류 C: how near the (non-wall) target counts as arrived; 0 = AIPlaces.TunnelArrive (1.2). A walk to a stand tile
    // sets the distance its option was offered by (AIPlaces.StandWalkArrive), so "offered" and "arrived" never disagree.
    public float Arrive;
    private float ArriveTiles => AIPlaces.WalkArrive(Arrive);
    // 탐험 지도 판정 검수 1 고칠 것 3: the dig choices of the map verdict carry no route hazard fact (the build makes no route
    // plan for them; the verdict's own way crosses no explosive wall). When the route planned here does cross one — the
    // planner takes the cheapest way, not the verdict's — the walk does not start (or stops at the replan) and fails with
    // the fact, like a route onto base edge walls the choice did not state.
    public bool NoExplosive;
    // 폭발 벽 2차 C4 (detonate2-design 3절): the dig option was offered on a way round the explosive walls (its plain way
    // crossed one): every plan of this walk keeps them closed (AITunnel.Plan noExplosive), so it walks the way it offered
    public bool AvoidExplosive;
    // 기지 설계 review-b9-fix 꼭 2: the walk to a base design slot was offered on a walk-only way (6.1 '기지 안은 벽 뚫기 0'): every plan of
    // this walk is walk-only too (AITunnel.Plan walkOnly) — no wall is broken; no such way any more: it fails (the hook leaves the slot out)
    public bool WalkOnly;
    // 이동탐험 커밋 5 재검수 K3 (HEAD 결정): walls this walk does not break (cost -1 in every plan of it: the way round them, or none).
    // null: none (every walk as before). CloseWallFor: asked once at Start when CloseWall is null (the move rules set it while they
    // are in charge — the walls someone else made; null otherwise)
    public Func<int2, ObjectID, bool> CloseWall;
    public static Func<World, Entity, TunnelSkill, Func<int2, ObjectID, bool>> CloseWallFor;
    // crossfill2: every wall closed (a fill tile is asked with ObjectID.None: open) — a walk that fills but mines nothing (the retreat that fills)
    public static readonly Func<int2, ObjectID, bool> WallsClosed = (p, o) => o != ObjectID.None;
    // 고침 5 B (채집이동합본실기 2026-11-16, investigate-gm-drop.md #2): asked once at Start — the base wall cells a gather walk keeps
    // closed (AIBrain.BaseWalls.cs GatherBaseCloseWall; null: none — off, not the gather rules, trapped in a base). Joined to CloseWall
    private bool _baseClosed;
    public static Func<World, Entity, TunnelSkill, Func<int2, ObjectID, bool>> BaseCloseFor;
    // 고침 5c (review-g1-5b 새중2): the stop sentence only when the closed base walls left no way (Core BasePlanMap.ClosedWalkWhy): the
    // closed base walls asked (_baseHits) and planned again with the other closed walls only (_otherClose) there is a way
    private int _baseHits; private Func<int2, ObjectID, bool> _otherClose;
    string BaseClosedWhy(World server, Entity player, string why) => BasePlanMap.ClosedWalkWhy(why, _baseClosed, _baseHits, () => AITunnel.Plan(server, player, _target, out _, -1, _allowEdge, false, WalkOnly, AvoidExplosive, _otherClose) != null);
    // 고침 5b (review-g1-5 하1, HEAD 결정): a walk the user ordered (/ai dig, AIBody.Commands.cs) closes no base wall
    public bool UserCommand;
    // 이동기지벽 검수 1 하1: asked once at Start — a dig the move rules offered trapped digs out through this character's own base edge
    // too (AIBrain.BaseWalls.cs MoveTrappedEdge): its plans open the edge and no edge stop is made (the key stays dig:x,y)
    public static Func<World, Entity, TunnelSkill, bool> TrappedEdgeFor;
    // 기지 넓히기 고침4 (⑨′ d7) on ⑪-2 (사용자 결정 (가) "막기 벽도 기지벽 파고메우기 대상"): the seal walls of the widen jobs (open, or ended within
    // 30 min — AIBasePlan.SealWallsHook) are fill cells of a walk that fills, like the band and the walls someone else placed: closed first (their
    // asks counted with the others' — DigFillWalk.Asked: the open way only when they hold the closed one), opened on the open way and filled once
    // past (a placed cell). Read once at Start; a walk that does not fill (FillOn off: a user's /ai dig, digfill.off) as before. null / empty: none
    public static Func<HashSet<(int x, int y)>> WidenSealWalls;
    private Func<int2, ObjectID, bool> _sealFill;
    // 검수 하1: the walls a trapped / fenced walk opens until out and closes again after (TrappedCloser's others; its out read plans with them closed) —
    // someone else's and the seal walls, so a member shut in by seal walls only is not read out at once
    private Func<int2, ObjectID, bool> OthersOrSeal => _sealFill == null ? _othersFill : _othersFill == null ? _sealFill : (p, o) => _othersFill(p, o) || _sealFill(p, o);
    public int2 Target => _target;   // 이동기지벽 검수 2 중A: the walk's target (read only)
    // 기지벽 파고메우기 커밋 2 (2026-11-17, 사용자 "못 파게 말고 파고 메우게"; scope.md 3-1·3-2 A1·A2): set by the base hook (AIBrain.BaseWalls.cs
    // GatherBaseCloser) at Start. FillOn: this walk may dig the band and fill it — the move branch's walks (not the gather script's: its
    // branch G5 waits for Core DigFillRules.GatherWalksOn; none with digfill.off, DigFillRules.On). FillBand: the band cells of every plan
    // (own too, trapped or not); FillPlans: for a cell's depth (inner ring first); FillTrapped: the walk digs out (dug whatever the blocks).
    // 검수 1 중5: the choices are the Core walk state's (DigFillWalk: Plan / Mined / NextFill / EndOwes) — this skill wires the game reads to
    // it. The walk plans with the band closed first (as before); the open way only when the closed one was held by the band (하1:
    // DigFillRules.PlanOpen), fill mode only by DigFillRules.Switch: from then on it plans with the band open, notes each band cell it mines
    // and fills it with a child PlaceSkill once past it and off the way left, the farthest from the body first (중3). A cell it cannot fill
    // (no block, the place failed, the walk cut or over: Cleanup), a walk that ends when the way opens, the target cell itself (중1·중2): owed
    // (Core DigFillDebt; the next build offers its row)
    internal bool FillOn, FillTrapped; internal Func<(int x, int y), bool> FillBand; internal IList<BasePlanMap> FillPlans;
    private readonly DigFillWalk _fw = new DigFillWalk();
    private bool _fillChild;
    // crossfill X3 (2026-11-24 물건너기 설계 3-4b): the fill child — a PlaceSkill in FillMode on the route's next fill tile from the route tile
    // before it (the dig-fill child's pattern, apart from it: no debt), watched from here (M1: AIFillCross.WatchCut); a cell it failed to
    // fill is banned for this walk (planned again round it: BanClose; its second failure stops the walk); the tiles filled (Summary)
    private bool _crossChild, _crossCutPresses; private FillKind _crossKind; private ObjectID _crossItem;   // (재검수 R2: _crossCutPresses — the watch cut after 4 presses: the game refused)
    private readonly AIFillCross.Ban _ban = new AIFillCross.Ban();
    private readonly HashSet<int2> _banned = new HashSet<int2>();
    private int _crossFilled; private string _banWhy;
    // the ban rides on CloseWall (wrapped once at the first ban, and again when the dig-fill opens its closers: PlanWay) — every plan of the
    // walk then closes the banned cells (PlanJob asks closeWall of a fill tile with ObjectID.None)
    private bool _banWrapped;
    private Func<int2, ObjectID, bool> BanClose(Func<int2, ObjectID, bool> cw) => (p, o) => o == ObjectID.None && (_banned.Contains(p) || _kindFails.AnyOff && _kindFails.Off(KindAt(p))) || cw != null && cw(p, o);
    // 검수 I3 (나): the kinds this walk failed twice — every fill tile of such a kind closed (the tile's kind read now; one reader a frame)
    private readonly AIFillCross.KindFails _kindFails = new AIFillCross.KindFails();
    private World _banServer; private AITileReader _kindTr; private int _kindTrFrame = -1;
    private FillKind KindAt(int2 p)
    {
        if (_banServer == null) return FillKind.None;
        int f = Time.frameCount; if (_kindTr == null || f != _kindTrFrame) { _kindTr = new AITileReader(_banServer); _kindTrFrame = f; }
        _kindTr.Read(p, out var c); return AIPlaceSpot.FillKindOf(c);
    }
    private ObjectID _childObj, _fillBlock; private bool _childMine, _childPlaced;
    private string _who = "";
    internal bool FillMode => _fw.FillMode;
    // C: the walk ended in Start with the body already "there" (no step taken) — where it stood (AIBrain.InstantDone)
    public bool ArrivedAtStart { get; private set; }
    public float3 ArrivedAtStartPos { get; private set; }
    // crossfill2 F3 (HEAD 결정 2026-11-25): the retreat that fills (digFillOnly: CloseWall WallsClosed, AIActions) — in a fight it is offered as
    // the running action ("continue", first) as the walking retreat is; crossfill off: never made
    public bool FillRetreat => ReferenceEquals(_preClose ?? CloseWall, WallsClosed);

    public TunnelSkill(int2 target, bool targetIsWall, bool openIsEnough, string what)
    {
        Name = "파들어가기";
        _target = target; _targetIsWall = targetIsWall; _openIsEnough = openIsEnough; _what = what;
        Key = $"dig:{target.x},{target.y}";
    }

    public override bool Start(World server, Entity player, float now)
    {
        _invBefore = AIBody.InventoryCounts(server, player);
        _lastProgress = now;
        _who = AIAgent.Cur?.Id ?? "";
        var preClose = CloseWall;   // 기지벽 파고메우기 커밋 5: a step script's own closed walls (kept open never)
        if (CloseWall == null && CloseWallFor != null) CloseWall = CloseWallFor(server, player, this);   // 이동탐험 커밋 5 재검수 K3
        _preClose = preClose; _othersWall = CloseWall != preClose ? CloseWall : null;   // 커밋 5: the move rules' walls someone else made (A6) — fill cells too
        // 검수 2 중1 (사용자 결정 "기지 밖 벽도 같은 규칙"): the walls someone else placed are fill cells of every walk that fills, whether the move rules
        // close them or not (an errand, a fight's dig, movescript.off, a trapped walk) — the same judgment (OthersFillFor: AIBrain MoveOthersWall)
        _othersFill = _othersWall ?? OthersFillFor?.Invoke(server, player);
        var baseClose = _baseClosed ? null : BaseCloseFor?.Invoke(server, player, this);   // 고침 5 B: the gather rules' base walls, beside the move rules' walls
        _bandClose = baseClose;   // 기지벽 파고메우기 6차: the band closer as the hook gave it (uncounted) — a fenced walk's TrappedCloser keeps it
        if (baseClose != null) { var other = CloseWall; _otherClose = other; Func<int2, ObjectID, bool> counted = (p, o) => { bool c = baseClose(p, o); if (c) _baseHits++; return c; }; CloseWall = other == null ? counted : (p, o) => counted(p, o) || other(p, o); _baseClosed = true; }
        if (!_allowEdge && TrappedEdgeFor != null && TrappedEdgeFor(server, player, this)) { _allowEdge = true; EdgeOk = null; AIPlayerSpikeMod.Log($"SKILL 파들어가기: {Key} own base edge open — trapped, it digs out"); }   // 이동기지벽 검수 1 하1
        HashSet<(int x, int y)> seal = null;   // 기지 넓히기 고침4 on ⑪-2: the seal walls as fill cells (only a walk that fills)
        try { if (FillOn && DigFillRules.On) seal = WidenSealWalls?.Invoke(); } catch (Exception e) { AIPlayerSpikeMod.LogError("tunnel: the widen seal walls failed (none read)", e); }
        _sealFill = seal != null && seal.Count > 0 ? (p, o) => seal.Contains((p.x, p.y)) : (Func<int2, ObjectID, bool>)null;
        _fw.FillOn = FillOn && DigFillRules.On && (FillBand != null || _othersFill != null || _sealFill != null); _fw.OpenIsEnough = _openIsEnough;
        if (ReferenceEquals(preClose, WallsClosed)) _fw.FillOn = false;   // crossfill2 검수 S1: a walk that fills water but mines nothing opens no base wall either
        _fw.WalkOnly = WalkOnly;   // 합본 ⑦: the base plan side's walk-only walk (TunnelSkill.WalkOnly) — never read trapped into digging
        // 기지벽 파고메우기 커밋 5 (사용자 결정 2026-11-17: 기지 밖에 놓인 벽도 같은 규칙; A6 합침): a wall someone else made is closed first as before,
        // its asks counted (DigFillWalk.Asked, with the band's: the open way is planned when either held the closed one), opened and filled as a band cell
        if (_fw.FillOn && _othersWall != null) CloseWall = _fw.CountOthers(_othersWall, CloseWall);
        if (_fw.FillOn && _sealFill != null) CloseWall = _fw.CountOthers(_sealFill, CloseWall);   // 기지 넓히기 고침4 on ⑪-2: the seal walls closed first, their asks counted (the open way opens and fills them)
        if (_fw.StartTrapped(FillTrapped))
        {
            // trapped: the hook left the band open (until out of the base) — the cells dug are filled once past (a way-opens walk: owed, 검수 1 중1).
            // 검수 2 상1: the walls someone else made are opened too (the band closer and a step script's own walls only)
            CloseWall = _fw.TrappedCloser(baseClose, _preClose, OthersOrSeal);   // 검수 3 하2: once out, someone else's walls (고침4 on ⑪-2: and the seal walls) closed again (Escape)
            AIPlayerSpikeMod.Log($"SKILL 파들어가기: {Key} dig-fill on: {_fw.Why}");
        }
        // 모드성능 S5: the first plan on the path worker (a near target is answered on the spot, as before); while it is searched the
        // walk holds (Tick) and goes on with StartWith
        if (!TryPlan(server, player, out var plan, out string why)) { _startPending = true; _startAt = now; return true; }
        return StartWith(server, player, now, plan, why);
    }
    private bool StartWith(World server, Entity player, float now, TunnelPlan plan, string why)
    {
        // (CloseWall is null unless a step script set it before Start, the move rules gave it (CloseWallFor) or 고침 5 B the gather rules
        // closed the base walls (BaseCloseFor) — with none of them every plan of this walk is the same as before)
        if (plan == null) { Status = SkillStatus.Failed; Reason = BaseClosedWhy(server, player, why) + FillWhyText; return false; }
        _firstWalls = plan.walls.Count;
        Facts.Add($"target={_what} ({_target.x},{_target.y}) wall={_targetIsWall}; plan: path {plan.path.Count} tiles, walls {plan.walls.Count} [{plan.WallSummary()}], est hits {plan.totalHits}, damage {plan.damage} ({plan.damageNote}), tool-short walls avoided {plan.toolShortSeen}");
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: plan to {_what} ({_target.x},{_target.y}): path {plan.path.Count}, walls {plan.walls.Count} [{plan.WallSummary()}], hits {plan.totalHits}, damage {plan.damage} ({plan.damageNote}), tool-short {plan.toolShortSeen}{(plan.fills.Count > 0 ? $", fill tiles {plan.fills.Count}" : "")}{(plan.staleOpen > 0 ? $", stale-open tiles {plan.staleOpen}" : "")}");   // crossfill X3 · mapwhy (설계 4-2: with the switch on only)
        return NextStep(server, player, now, plan);
    }

    // 파고메우기: one plan of this walk (Core DigFillWalk.Plan): the closed plan first (the line as before); the open way (the band and this
    // character's own edge open, someone else's walls as the move rules keep them) only by DigFillRules.PlanOpen; fill mode by Switch —
    // then the closers are opened for the rest of the walk
    // 모드성능 S5: pre — the closed plan searched on the path worker (AIBodyPlans, the same search as the closed plan below, begun at
    // pre's ask counts ask0): taken here in the closed plan's place; the fill cells it asked are counted as if asked now (the counts
    // are set back to ask0 before DigFillWalk.Plan reads them and forward when it takes the closed plan), so its choices are the same
    private TunnelPlan PlanWay(World server, Entity player, out string whyOut, AIBodyPlans.Ticket pre = null, (int b, int a, int ba) ask0 = default)
    {
        string closedWhy = "";
        int2 me = AIEdge.StandTile(server, AIBody.Pos(server, player));
        TunnelPlan got;
        Func<TunnelPlan> closed = () => { var plan = AITunnel.Plan(server, player, _target, out string why, -1, _allowEdge, false, WalkOnly, AvoidExplosive, CloseWall); closedWhy = why; return plan; };   // the closed plan: the line as before (S5: a fenced walk only; the others search it on the path worker with the trip's hint, WayJob)
        if (pre != null)
        {
            var ask1 = Asks();
            SetAsks(ask0);
            bool taken = false;
            closed = () => { if (!taken) { taken = true; SetAsks(ask1); } closedWhy = pre.Reason; return pre.Result; };
        }
        try
        {
            got = _fw.Plan(closed, () => _baseHits + _fw.Asked, DigFillRules.LowerBound(me.x, me.y, _target.x, _target.y),
                () => AITunnel.Plan(server, player, _target, out _, -1, true, false, WalkOnly, AvoidExplosive, OpenClose),
                p => p.path.Count, p => { bool b = FirstFill(p) != ObjectID.None; if (b) _whyWord = PlanWords(p); return b; },   // 검수 3 하3: else the closed planning's asks (FillWhyText)
                () => AIEdge.WallBlocks(server, player).Count > 0, p => AIBody.BagHasRoomFor(server, player, FirstFill(p)),
                line => AIPlayerSpikeMod.Log($"SKILL 파들어가기: {Key} {line}"), BodyOutHere(server, player));
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("SKILL 파들어가기: dig-fill plan failed (closed way)", e); got = closed(); }
        whyOut = closedWhy;
        if (_fw.OpenedNow)   // 검수 4 중1: this plan opened them (an Escape inside the closed planning counted), not the state before
        {
            CloseWall = OpenClose; _allowEdge = true; EdgeOk = null;   // the band (and the own edge) open for the rest of the walk
            if (_fw.Fenced && !_fw.Escaped) CloseWall = _fw.TrappedCloser(_bandClose, _preClose, OthersOrSeal);   // 6차: fenced — someone else's walls open until out (Escape), as a trapped walk
            Facts.Add($"dig-fill: {_fw.Why}");
            if (_banWrapped) CloseWall = BanClose(CloseWall);   // crossfill X3: the banned fill cells stay closed
        }
        return got;
    }

    // ---- 모드성능 S5 (설계 5-1, 5-2): the plan on the path worker, the next leg measured ahead, segment travel (AITrip)
    private AIBodyPlans.Ticket _pending, _ahead;            // the plan the walk waits for / the next plan measured ahead of the segment's end
    private (int b, int a, int ba) _pendingAsk0, _aheadAsk0; // the fill cells' ask counts when each began (PlanWay's pre)
    private bool _startPending, _lastWalkDone; private float _startAt;
    private bool _pendingAhead, _planAhead; private (int b, int a, int ba) _planAsk0;   // 검수 H1: the plan in hand was measured ahead (MaybeAhead) and its asks before it
    private AITrip _trip;
    internal int WaitFrames;                                 // frames this walk held for a plan (Facts, TUNNEL-TRIP)
    // farleg F0: the hint of the walk's plans before a trip exists (empty: the old gate reads it as none); the legs whose plan had a
    // front gate / had one computed, and the last plan's blocks on the target's side (TUNNEL-TRIP fronts= lastBlock=)
    private readonly AILegHint _walkHint = new AILegHint();
    private int _frontSegs, _frontRuns; private AIWindowLeg.Facts _lastFacts;
    private int _childHits;   // the hits the plan gave the wall being mined (TUNNEL-DIG)
    private (int b, int a, int ba) Asks() => (_baseHits, _fw.Asked, _fw.BandAsked);
    private void SetAsks((int b, int a, int ba) v) { _baseHits = v.b; _fw.Asked = v.a; _fw.BandAsked = v.ba; }
    // a fenced walk's plan asks its closed planning twice with another closer between (DigFillWalk.Plan): synchronous as before
    private bool AsyncOk => !(_fw.Fenced && !_fw.Escaped);
    private AITunnel.PlanJob WayJob(World server, Entity player, float3 at)
    {
        var hint = _trip?.Hint ?? _walkHint;   // farleg F0: a hint always (an empty one = none for the old gate), so the walk's far plan can compute the front gate
        hint.Diag = _trip == null || _trip.LegDue;   // 검수 M3: (the rule off) only for the plans that make a TUNNEL-SEG line
        return AITunnel.BeginBodyPlan(server, player, at, _target, -1, _allowEdge, false, WalkOnly, AvoidExplosive, CloseWall, hint);
    }
    private void DropTicket(ref AIBodyPlans.Ticket t, (int b, int a, int ba) ask0)
    {
        if (t == null) return;
        if (!t.Done) { AIBodyPlans.Cancel(t); SetAsks(ask0); }   // (its asks so far are not this walk's: set back)
        else if (!ReferenceEquals(t, _pending)) SetAsks(ask0);  // a finished one never taken: its asks set back too
        t = null;
    }
    // The plan from where the body stands: true with it (null: no way, why) when ready now — a next leg measured ahead from this tile
    // (within a tile), one answered on the spot, or the one the walk waited for; false while it is searched (_pending: Tick waits)
    private bool TryPlan(World server, Entity player, out TunnelPlan plan, out string why)
    {
        plan = null; why = "";
        if (!AsyncOk) { DropTicket(ref _ahead, _aheadAsk0); plan = PlanWay(server, player, out why); return true; }
        float3 pos = AIBody.Pos(server, player); int2 me = AIEdge.StandTile(server, pos);
        if (_pending == null && _ahead != null)
        {
            if (math.cmax(math.abs(_ahead.Start - me)) <= 1) { _pending = _ahead; _pendingAsk0 = _aheadAsk0; _ahead = null; _pendingAhead = true; }
            else DropTicket(ref _ahead, _aheadAsk0);
        }
        _planAhead = false;
        if (_pending == null) { _pendingAsk0 = Asks(); _pending = AIBodyPlans.Begin("dig", WayJob(server, player, pos), me, _target, AIBrain.InCombatNow); _pendingAhead = false; }
        if (!_pending.Done) return false;
        var t = _pending; _pending = null; bool fromAhead = _pendingAhead; _pendingAhead = false;
        if (t.Changed)
        {
            // the tiles it read changed while it ran (the walk's own mining, a door): once more from here
            SetAsks(_pendingAsk0);
            _pendingAsk0 = Asks(); _pending = AIBodyPlans.Begin("dig", WayJob(server, player, pos), me, _target, AIBrain.InCombatNow);
            if (!_pending.Done) return false;
            t = _pending; _pending = null; fromAhead = false;
            if (t.Changed) { SetAsks(_pendingAsk0); plan = PlanWay(server, player, out why); return true; }   // (twice: the old way, synchronous)
        }
        if (t.Failed) { SetAsks(_pendingAsk0); plan = PlanWay(server, player, out why); return true; }   // the old way
        if (_trip != null && _plan != null && _plan.partial && math.cmax(math.abs(me - _plan.gate)) <= 1) _trip.Reached();
        plan = PlanWay(server, player, out why, t, _pendingAsk0);
        _planAhead = fromAhead; _planAsk0 = _pendingAsk0;   // 검수 H1: a plan measured ahead (at the gate, before the body saw past it)
        return true;
    }
    // A first leg walked on (S5 5-2): after a walk segment of a leg that ends more than PrefetchTiles past where the body stands, the
    // rest of the same leg (no search: the window recentred on every segment would hand the member a new gate 40 tiles on each time)
    private bool ContinueLeg(World server, Entity player, out TunnelPlan rest)
    {
        rest = null;
        if (!_lastWalkDone || _plan == null || !_plan.partial || _plan.path.Count == 0) return false;
        int2 me = AIEdge.StandTile(server, AIBody.Pos(server, player));
        // walkfix A1: the rest begins after the tile the walk was sent to (the body within a tile of it), not after the last route tile within a
        // tile of the body — that skipped the wall / fill tile / unseen tile in front of a walk to it (AITrip.RestStart)
        var path0 = _plan.path; int2 end0 = _childTarget;
        int at = AITrip.RestStart(path0.Count, i => (path0[i].x, path0[i].y), (end0.x, end0.y), (me.x, me.y));
        if (at < 0 || _plan.path.Count - 1 - at <= AITrip.PrefetchTiles) return false;
        var p = new TunnelPlan { damage = _plan.damage, miningEffect = _plan.miningEffect, damageNote = _plan.damageNote, edgeRoute = _plan.edgeRoute, edgeClosed = _plan.edgeClosed, walkOnly = _plan.walkOnly, noExplosive = _plan.noExplosive,
            partial = true, gate = _plan.gate, estRestTiles = _plan.estRestTiles, toolShortSeen = _plan.toolShortSeen, sharedSearch = _plan.sharedSearch };
        for (int i = at + 1; i < _plan.path.Count; i++) p.path.Add(_plan.path[i]);
        var left = new HashSet<int2>(p.path);
        var wallAt = new HashSet<int2>();
        foreach (var w in _plan.walls) if (left.Contains(w.p)) { p.walls.Add(w); wallAt.Add(w.p); p.totalHits += w.hits; if (_plan.breaks.TryGetValue(w.p, out var b)) p.breaks[w.p] = b; }
        foreach (var f in _plan.fills) if (left.Contains(f.p)) return false;   // crossfill X3: a rest with a fill tile is planned again (the fill child starts from a plan)
        foreach (var st in _plan.StaleTiles) if (left.Contains(st)) return false;   // mapwhy 검수 사소 2: a rest with a stale-open tile too (as before, without a 'blocked now' line for a tile not seen yet)
        // 검수 3 M2: the rest read again now (≤ one leg's tiles) — a critter, an object put down, a wall placed or dug since the plan: the
        // walk plans again from here (as each segment's end did before S5) instead of walking into it and failing
        AITravel.ObserveView(server, player, true);
        var tr = new AITileReader(server);
        int bad = AITrip.RestChanged(p.path.Count,
            i => !wallAt.Contains(p.path[i]) ? AITrip.RestTile.Open : p.breaks.ContainsKey(p.path[i]) ? AITrip.RestTile.Break : AITrip.RestTile.Wall,
            i => AITravel.KnownWalkable(p.path[i]) || AIEdge.PassDoorTile(p.path[i]) && !AIEdge.IsWalkDoorTile(p.path[i]),   // (WalkableUpTo's rule)
            i => tr.HasWall(p.path[i], out _, out _, out _));
        if (bad >= 0)
        {
            var c = p.path[bad];
            AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: the leg's rest changed at ({c.x},{c.y}) ({(wallAt.Contains(c) ? "the wall is gone" : AITravel.MapState(c) == AITravel.MapBlocked ? "blocked now" : "not observed walkable")}) — planned again from here");
            _lastWalkDone = false;   // (the plan searched now is the one taken, not this rest read again once it is there)
            return false;
        }
        rest = p;
        return true;
    }
    // TUNNEL-SEG: a new leg of the trip (설계 5-3); every plan of a first leg goes through AITrip.Leg, which counts a new leg only by the
    // way the body made (검수 3 M1: a replan after each wall dug keeps the leg, its gate replaced)
    private bool TripLeg(World server, Entity player, TunnelPlan plan)
    {
        if (!plan.partial) return true;
        if (_trip == null) _trip = new AITrip((_target.x, _target.y));
        int2 me = AIEdge.StandTile(server, AIBody.Pos(server, player));
        if (plan.frontRun) { _frontRuns++; if (plan.front.Found) _frontSegs++; _lastFacts = plan.frontFacts; }
        // farleg F1 (D2): no known tile brings it closer — it stops here before walking, with the facts (the old gate's leg is not walked)
        if (plan.noCloser)
        {
            _trip.NoCloser((me.x, me.y), plan.frontWords);
            AIPlayerSpikeMod.Log($"TUNNEL-NOCLOSER trip={Key} at=({me.x},{me.y}) h={AITrip.Dist((me.x, me.y), (_target.x, _target.y)):F0} best={_trip.Best:F0} segs={_trip.Legs} wait={WaitFrames}{FrontWords(plan)}");
            return false;
        }
        if (_trip.Leg((me.x, me.y), (plan.gate.x, plan.gate.y), plan.legTurned))
            AIPlayerSpikeMod.Log($"TUNNEL-SEG trip={Key} seg={_trip.Legs} at=({me.x},{me.y}) gate=({plan.gate.x},{plan.gate.y}) leg={plan.path.Count} walls={plan.walls.Count} rest={plan.estRestTiles} h={AITrip.Dist((me.x, me.y), (_target.x, _target.y)):F0} best={_trip.Best:F0} turned={(plan.legTurned ? 1 : 0)} taboo={_trip.Hint.Taboo.Count} edgeTaboo={plan.legTaboo} wait={WaitFrames}{FrontWords(plan)}");
        return _trip.Stop == null;
    }
    // farleg F0: TUNNEL-SEG's front part ("" when the front gate was not computed for this plan)
    private string FrontWords(TunnelPlan plan) => !plan.frontRun ? ""
        : AIWindowLeg.SegWords(plan.gateFront, AITrip.Dist((plan.gate.x, plan.gate.y), (_target.x, _target.y)), plan.planDrift, plan.gateScore, plan.front, plan.frontFacts);
    private bool TripStop(World server, Entity player)
    {
        string stop = _trip.Stop;
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: {stop}");
        Facts.Add($"trip stopped: {stop}");
        AIBrain.ForgetPlan(_target);
        try { AIExpedition.TargetBlocked(_target.x, _target.y, stop); } catch (Exception e) { AIPlayerSpikeMod.LogError("tunnel: trip stop memo failed", e); }
        // 검수 3 M5: remembered for every member until the terrain round where it was blocked changes (or 10 min): the target's option says it
        try
        {
            var tr = new AITileReader(server); var m = AITripMemory.Shared; m.World(AIPlayerSpikeMod.WorldId);
            m.Record((_target.x, _target.y), _trip.At, _trip.BestAt, _trip.Best, stop, AIAgent.Cur?.Name, Time.realtimeSinceStartup, (x, y) => tr.Walkable(new int2(x, y)));
            AIPlayerSpikeMod.Log($"TUNNEL-TRIP-MEMO trip={Key} at=({_trip.At.x},{_trip.At.y}) closest=({_trip.BestAt.x},{_trip.BestAt.y}) best={_trip.Best:F0} kept={m.Count}");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("tunnel: trip stop shared memo failed", e); }
        Finish(SkillStatus.Failed, Summary(server, player, stop));
        return false;
    }
    // 검수 3 M5: the shared memory of a stopped trip to this target, as a fact of its option ("" when none holds)
    internal static string TripMemoryNote(World server, int2 target)
    {
        try
        {
            var m = AITripMemory.Shared; m.World(AIPlayerSpikeMod.WorldId);
            if (m.Count == 0) return "";
            AITileReader tr = null; float now = Time.realtimeSinceStartup;
            var e = m.Find((target.x, target.y), now, (x, y) => (tr ?? (tr = new AITileReader(server))).Walkable(new int2(x, y)));
            return e == null ? "" : AITripMemory.Note(e, now);
        }
        catch (Exception ex) { AIPlayerSpikeMod.LogError("tunnel: trip memo read failed", ex); return ""; }
    }
    // the next plan measured ahead: a walk segment within PrefetchTiles of its end, the end a route tile (not the target), and a search
    // needed there (a leg walked on needs none until near its gate)
    private void MaybeAhead(World server, Entity player)
    {
        if (_ahead != null || _pending != null || !AsyncOk || !(_child is GotoSkill) || _plan == null || math.all(_childTarget == _target)) return;
        if (_plan.partial && !math.all(_childTarget == _plan.gate)) return;
        float3 pos = AIBody.Pos(server, player);
        if (math.distance(pos.xz, (float2)_childTarget) > AITrip.PrefetchTiles) return;
        _aheadAsk0 = Asks();
        _ahead = AIBodyPlans.Begin("dig.ahead", WayJob(server, player, new float3(_childTarget.x, pos.y, _childTarget.y)), _childTarget, _target, AIBrain.InCombatNow, 0);   // (no work on the spot: the worker has the segment's last tiles)
    }
    // 기지벽 파고메우기 6차 (사용자 결정 11-19 (a)) · 8차 (HEAD 결정: 갇힘은 몸 기준): the fence reading's look — the body's way out from the cell it
    // stands on (the move side's AITravel look; Core DigFillRules.BodyOut over the walked cells and the natural walls the tool breaks — not a fill
    // cell of this walk). Read only when the closed way is none and held by someone else's walls only (DigFillRules.FenceTrapped), and while fenced
    // (the out read). A failed read: null (not known — not trapped)
    private Func<bool?> BodyOutHere(World server, Entity player) => () =>
    {
        try
        {
            var t = AIEdge.StandTile(server, AIBody.Pos(server, player)); var lk = AITravel.Judge(AITravel.Cell(t));
            var tr = new AITileReader(server); int dmg = AITunnel.PlannedDamage(server, player, out _, out _);
            var byTileset = new Dictionary<int, (int hits, ObjectID obj)>();
            using (AIFrameProf.S("digfill.bodyout")) return DigFillRules.BodyOut(lk, c => DigOutCell(server, tr, dmg, byTileset, new int2(c.x, c.y)));   // 9차 (review-7 하3): its own frame cost line
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("SKILL 파들어가기: dig-fill body way-out look failed (not read trapped)", e); return null; }
    };
    // 8차 · 9차: a blocked cell the body may pass on its way out (Core DigFillRules.PassOut): a door the walks pass (AIEdge.PassDoorTile — 9차 review-7
    // 중 1); not a wall: walkable now (9차 HEAD 결정: a stale map cell, a critter, a placed object) or a big root; a wall: a natural wall the tool breaks
    // (AIPathBreak.Hits, the planner's rule; an explosive wall too: the careful side, no blockless dig) that is no fill cell (a band cell, a placed wall)
    private bool DigOutCell(World server, AITileReader tr, int dmg, Dictionary<int, (int hits, ObjectID obj)> byTileset, int2 t)
    {
        if (AIEdge.PassDoorTile(t)) return DigFillRules.PassOut(true, false, false, false, 0, false);
        tr.Read(t, out var cell);
        if (!cell.HasWall) return DigFillRules.PassOut(false, false, cell.Walkable, cell.HasRoot, 0, false);
        if (!byTileset.TryGetValue(cell.Wall.tileset, out var w))
        { bool k = AIWallData.TryGet(server, cell.Wall.tileset, out int hp, out int red, out ObjectID obj); w = (AIPathBreak.Hits(k, hp, red, dmg), obj); byTileset[cell.Wall.tileset] = w; }
        return DigFillRules.PassOut(false, true, false, false, w.hits, IsFillCell(t, w.obj));
    }
    private Func<int2, ObjectID, bool> _bandClose;
    // the closer of the open way: someone else's walls as the move rules keep them (A6)
    // 커밋 5: with the walls someone else made merged (they are fill cells), only a step script's own closed walls stay closed
    private Func<int2, ObjectID, bool> OpenClose => _othersWall != null ? _preClose : _otherClose;
    private Func<int2, ObjectID, bool> _preClose, _othersWall, _othersFill;
    // 검수 2 중1: OthersFillFor — the walls someone else placed (AIBrain.MoveScript.cs MoveOthersWall; null: none)
    public static Func<World, Entity, Func<int2, ObjectID, bool>> OthersFillFor;
    private bool IsBandCell(int2 p) => FillBand != null && FillBand((p.x, p.y));
    private bool IsFillCell(int2 p, ObjectID obj) => IsBandCell(p) || _othersFill != null && _othersFill(p, obj) || _sealFill != null && _sealFill(p, obj);   // 고침4 on ⑪-2: a seal wall too
    // 검수 2 중4: the words of a plan's fill cells — "기지 벽" (band), "놓인 벽" (someone else's), both
    private string _whyWord; private bool _dugBand, _dugPlaced;
    private string PlanWords(TunnelPlan p)
    {
        bool band = false, placed = false;
        foreach (var w in p.walls) { if (p.breaks.ContainsKey(w.p)) continue; if (IsBandCell(w.p)) band = true; else if (_othersFill != null && _othersFill(w.p, w.obj) || _sealFill != null && _sealFill(w.p, w.obj)) placed = true; }
        return DigFillRules.WallWords(band || !placed, placed);
    }
    private ObjectID FirstFill(TunnelPlan p)
    {
        if (p == null) return ObjectID.None;
        foreach (var w in p.walls) if (!p.breaks.ContainsKey(w.p) && IsFillCell(w.p, w.obj)) return w.obj;
        return ObjectID.None;
    }
    private string FillWhyText => DigFillWhyText + BanWhyText;   // crossfill X3: + the cell this walk could not fill ("" none)
    private string DigFillWhyText { get { if (string.IsNullOrEmpty(_fw.Why) || _fw.Opened) return ""; string w = _whyWord ?? DigFillRules.AskWords(_baseHits > 0 || _fw.BandAsked > 0, _fw.Asked > _fw.BandAsked); return w == "" ? $" · {_fw.Why}" : $" · {w}: {_fw.Why}"; } }
    // 검수 3 하2: the hook's out-of-every-base read for a trapped walk (BasePlanMap.TrappedWalkCloser's onOut) — the usual rule from now
    internal void TrappedOut() { if (_fw.Escape()) AIPlayerSpikeMod.Log($"SKILL 파들어가기: {Key} out of the base it was trapped in — someone else's walls closed again, the usual dig-fill rule from now"); }

    // 파고메우기: the next due cell (Core DigFillWalk.NextFill: past PassTiles and off the way left, or the walk over and the body off it;
    // the farthest from the body first, the inner ring first when the blocks are short) is filled by one PlaceSkill child (true); the cells
    // with no block are owed
    private bool TryFill(World server, Entity player, float now, bool walkOver)
    {
        while (true)
        {
            var bag = new List<(int id, int n)>();
            try { foreach (var b in AIEdge.WallBlocks(server, player)) bag.Add(((int)b.id, b.n)); } catch { }
            var owe = new List<DigFillCell>();
            float3 pos = AIBody.Pos(server, player);
            bool next = _fw.NextFill(pos.x, pos.z, PathNow(), walkOver, bag, owe, out var cell, out int block);
            foreach (var c in owe) Owe(c, "메울 벽 블록 없음");
            if (!next) return false;
            var t = new int2(cell.X, cell.Y);
            var place = new PlaceSkill((ObjectID)block, t) { Key = $"digfill:{cell.X},{cell.Y}" };
            _child = place; _childTarget = t; _fillChild = true; _fillBlock = (ObjectID)block;
            _child.StartTime = now; _child.StartPos = pos;
            bool ok;
            try { ok = _child.Start(server, player, now); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("SKILL 파들어가기: fill start threw", e); ok = false; _child.Status = SkillStatus.Failed; _child.Reason = e.GetType().Name; }
            if (ok && _child.Status == SkillStatus.Running) { AIPlayerSpikeMod.Log($"SKILL 파들어가기: {Key} fill ({cell.X},{cell.Y}) with {(ObjectID)block}{(block == cell.Obj ? "" : $" (its own {(ObjectID)cell.Obj} not in the bag)")}"); return true; }
            var c2 = _child; _child = null; _fillChild = false; _fw.FillEnded(false);
            try { c2.Cleanup(server); } catch { }
            FillFailed(cell, c2);
        }
    }
    private List<(int x, int y)> PathNow()
    {
        var l = new List<(int x, int y)>();
        if (_plan != null) foreach (var p in _plan.path) l.Add((p.x, p.y));
        return l;
    }
    private void Owe(DigFillCell c, string why)
    {
        _fw.OwedN++;
        DigFillDebt.Of(_who).Add(c.X, c.Y, c.Obj, c.Depth, Key, why, c.Placed);
        Facts.Add($"base wall ({c.X},{c.Y}) left open: {why}");
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: {DigFillRules.Line("left-open", c.X, c.Y, ((ObjectID)c.Obj).ToString(), $"{why} ({Key}; 메울 빚으로 남김)")}");
    }
    // 검수 1 중3: a fill that failed — the tile cannot take it (another object, water, no stand: PlaceSkill.TileFault): not owed, told upward
    // once; else owed (the debt row tries again, DigFillRules.DebtTries)
    private void FillFailed(DigFillCell c, AISkill place)
    {
        if (place is PlaceSkill ps && ps.TileFault)
        {
            _fw.OwedN++;
            Facts.Add($"base wall ({c.X},{c.Y}) cannot be placed: {place.Reason}");
            AIPlayerSpikeMod.Log($"SKILL 파들어가기: {DigFillRules.Line("left-open", c.X, c.Y, ((ObjectID)c.Obj).ToString(), $"놓을 수 없는 칸 — 빚에 남기지 않음: {place.Reason} ({Key})")}");
            try { AIPlanner.AddEvent(DigFillDebt.DropEvent(c.X, c.Y, $"놓을 수 없음({place.Reason})", c.Placed)); } catch { }
            return;
        }
        Owe(c, $"놓기 실패: {place.Reason}");
    }

    // crossfill X3 (3-4b): the fill child on the route's fill tile `at` (kind k) from `stand` — the tile read right before (M2: walkable with no
    // wall already: planned again, no press; water over ground / a bridge: failed), the item read from the bag now (a bridge first on water,
    // else the fill block with the most: AIFillCross.Pick). true: the child is set (NextStep starts it); false: handled here — alive is
    // NextStep's answer (planned again) or false (finished)
    private bool StartCross(World server, Entity player, float now, int2 at, FillKind k, int2 stand, out bool alive)
    {
        alive = true;
        var tr = new AITileReader(server);
        var layers = new List<TileCD>(8); tr.Read(at, out var cell, layers);
        var pv = AIFillCross.Before(cell.Walkable, cell.HasWall, AIPlaceSpot.GroundOrBridge(layers), AIPlaceSpot.FillKindOf(cell) != FillKind.None);
        if (pv == AIFillCross.Press.AlreadyFilled)
        {
            AIPlayerSpikeMod.Log(AIFillCross.Line(Key, at.x, at.y, k, "-", 0f, AIBody.WalkSpeed, "already", LayersText(server, at)));
            alive = NextStep(server, player, now, null); return false;
        }
        if (pv != AIFillCross.Press.Press) { alive = CrossFailed(server, player, now, at, k, AIFillCross.PressWords(pv), true); return false; }   // (재검수 R2: the tile's own fault)
        var bag = AIFillCrossGame.Bag(server, player);
        int i = AIFillCross.Pick(bag, k);
        if (i < 0) { alive = CrossFailed(server, player, now, at, k, "가방에 이 칸을 메울 블록 없음", false); return false; }   // (재검수 R2: no fault of the tile — not kept 10 min)
        _crossItem = (ObjectID)bag[i].Id; _crossKind = k; _crossChild = true;
        _child = new PlaceSkill(_crossItem, at, false, stand) { FillMode = true, Key = $"crossfill:{at.x},{at.y}" };
        _childTarget = at;
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: fill {k} ({at.x},{at.y}) with {_crossItem} from ({stand.x},{stand.y}); fill tiles on route {(_plan != null ? _plan.fills.Count : 0)}, walls {(_plan != null ? _plan.walls.Count : 0)}");
        return true;
    }
    // crossfill X3 (3-4b, M1): a fill that failed — the cell banned for this walk and planned again round it (its second failure, or no way
    // round: the walk stops with "(x,y) 물을 메우지 못함: 이유")
    private bool CrossFailed(World server, Entity player, float now, int2 at, FillKind k, string why, bool cellFault)
    {
        bool twice = _ban.Fail(at.x, at.y); _banned.Add(at); _banServer = server;
        // 검수 I3 (나) · 재검수 R2: the tile's own faults count toward the kind and go into the member's 10-min book (a missing block, a stand
        // not reached, the aim, the 40 s: banned for this walk only)
        bool kindOff = cellFault && _kindFails.Fail(k);
        float rt = Time.realtimeSinceStartup;
        if (cellFault) try { var book = AIFillCrossGame.BansOf(_who); book.Add(at.x, at.y, rt); if (kindOff) book.AddKind(k, rt); } catch { }   // 재검수 R1: the kind closed too, 10 min
        if (!_banWrapped) { _banWrapped = true; CloseWall = BanClose(CloseWall); }
        string cellWords = $"({at.x},{at.y}) {AIFillCross.WordObj(k)} 메우지 못함: {why}";
        _banWhy = twice ? $"{cellWords} — 같은 칸 두 번째라 걸음을 멈춤" : kindOff ? AIFillCross.KindOffWords(k, at.x, at.y, why) : cellWords;   // 재검수 R5: the stop said as the stop
        Facts.Add($"fill ({at.x},{at.y}) {k} failed: {why}{(cellFault ? "" : " (not the tile's fault)")}");
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: {Key} fill ({at.x},{at.y}) {k} failed: {why} — {(twice ? "the second time: the walk stops" : kindOff ? $"the second {k} failure: {k} closed for this walk (and 10 min for this member), planned again" : cellFault ? "banned for this walk (and 10 min for this member), planned again round it" : "banned for this walk only (not the tile's fault), planned again round it")}");
        AIBrain.ForgetPlan(_target);
        if (twice) { Finish(SkillStatus.Failed, Summary(server, player, _banWhy)); return false; }
        return NextStep(server, player, now, null);
    }
    private string BanWhyText => _banWhy == null ? "" : $" · {_banWhy}";
    // TUNNEL-FILL's layers after (e.g. "ground/0" — a wall layer there is the M2 failure)
    private static string LayersText(World server, int2 t)
    {
        try { var l = new List<TileCD>(8); new AITileReader(server).Read(t, out _, l); var s = new List<string>(); foreach (var x in l) s.Add($"{x.tileType}/{x.tileset}"); return string.Join(",", s); }
        catch { return "?"; }
    }

    private bool TargetDone(World server, Entity player, out string why)
    {
        why = "";
        var tr = new AITileReader(server);
        float3 pos = AIBody.Pos(server, player);
        if (_targetIsWall)
        {
            // judged only when the target is in view (a remembered target is not known until seen again)
            if (!AIVision.CanSee(pos, _target)) return false;
            if (!tr.HasWall(_target, out _, out _, out _))
            {
                if (_minedTarget) { why = $"목표 벽 ({_target.x},{_target.y}) 부숨"; return true; }
                why = $"와서 보니 목표 ({_target.x},{_target.y})에 벽이 이미 없음(기억이 옛것)";
                _goneOnArrival = true;
                return true;
            }
            return false;
        }
        if (math.distance(pos.xz, (float2)_target) <= ArriveTiles) { why = $"목표 ({_target.x},{_target.y}) 도착"; if (_steps == 0) { ArrivedAtStart = true; ArrivedAtStartPos = pos; } return true; }
        return false;
    }

    // Picks and starts the next child step. Returns false when the skill finished (Status set).
    // crossfill2 검수 I4 (HEAD 결정): with crossfill on, a walk to a tile (not a wall) whose tile shows an object once in view (a chest, a station —
    // the goal was set with it out of view) moves its end to the side of it: the known-walkable neighbour nearest the body; once a walk. true: moved
    private bool _retargeted;
    private bool RetargetBeside(World server, Entity player)
    {
        if (_retargeted || _targetIsWall || !AIFillCrossGame.On) return false;
        float3 pos = AIBody.Pos(server, player);
        if (!AIVision.CanSee(pos, (float2)_target)) return false;
        HashSet<int2> blocked;
        try { blocked = AIObjects.BlockedInView(server, player, out _); } catch { return false; }
        if (!blocked.Contains(_target)) return false;
        try { if (AIObjects.CritterOnly(player, _target)) return false; } catch { }   // 재검수 S-g: a critter standing there moves on — not an object to walk round
        int2 best = _target; float bd = float.MaxValue;
        foreach (var d in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
        {
            var n = _target + d;
            if (blocked.Contains(n) || !AITravel.KnownWalkable(n)) continue;
            float dd = math.distance(pos.xz, (float2)n);
            if (dd < bd) { bd = dd; best = n; }
        }
        if (math.all(best == _target)) return false;
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: {Key} the target ({_target.x},{_target.y}) holds an object now in view — the walk ends beside it at ({best.x},{best.y})");
        Facts.Add($"target ({_target.x},{_target.y}) holds an object: walked to its side ({best.x},{best.y})");
        _retargeted = true; _target = best; _plan = null;
        DropTicket(ref _ahead, _aheadAsk0); DropTicket(ref _pending, _pendingAsk0);
        return true;
    }

    private bool NextStep(World server, Entity player, float now, TunnelPlan plan)
    {
        if (RetargetBeside(server, player)) plan = null;   // crossfill2 검수 I4: the end moved beside an object — planned again to it
        if (TargetDone(server, player, out string doneWhy))
        {
            if (TryFill(server, player, now, true)) return true;   // 파고메우기: the walk over — the cells dug are filled first (this step again after each)
            Finish(_goneOnArrival ? SkillStatus.Failed : SkillStatus.Done, Summary(server, player, doneWhy)); return false;
        }
        bool walkedOn = false;
        if (plan == null)
        {
            // 모드성능 S5: the rest of a first leg (no search), else the plan from the path worker — the walk holds while it is searched
            if (ContinueLeg(server, player, out var rest)) { plan = rest; walkedOn = true; }
            else
            {
                if (!TryPlan(server, player, out plan, out string why)) return true;
                if (plan == null) { Finish(SkillStatus.Failed, Summary(server, player, BaseClosedWhy(server, player, why) + FillWhyText)); return false; }
                // 검수 H1: a plan measured ahead (before the body reached the gate and saw past it) that finds no closer tile is not a stop —
                // planned once more from here with what is in view now (its asks set back); only that plan's "no closer" stops the walk
                if (AITrip.NoCloserReplan(plan != null && plan.noCloser, _planAhead))
                {
                    _planAhead = false; SetAsks(_planAsk0);
                    AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: the plan measured ahead finds no closer tile — planned again here with the ground now in view");
                    if (!TryPlan(server, player, out plan, out why)) return true;
                    if (plan == null) { Finish(SkillStatus.Failed, Summary(server, player, BaseClosedWhy(server, player, why) + FillWhyText)); return false; }
                }
            }
        }
        // crossfill2 검수5 M3 (I1의 같은 규칙): the retreat that fills — far leg on, a pocket's leg goes back to its old edge leg (far leg off's) when that
        // mines and breaks nothing, as the option chose it (TunnelPlan.RetreatLeg); other walks and far leg off: the plan as it is
        if (!walkedOn && FillRetreat && plan.ShutLeg) plan = plan.RetreatLeg;
        _lastWalkDone = false;
        // crossfill2 검수 S1: the walk that fills but mines nothing (the retreat that fills: CloseWall WallsClosed) breaks no root or object either — a plan
        // that would: stopped with the fact (the walls are closed by CloseWall; the breaks are not a wall)
        if (ReferenceEquals(_preClose, WallsClosed) && plan.breaks.Count > 0) { Finish(SkillStatus.Failed, Summary(server, player, "메우며 물러나는 길이 이제 부술 것을 지나야 함 — 멈춤")); return false; }
        if (!walkedOn && !TripLeg(server, player, plan)) return TripStop(server, player);   // 모드성능 S5: a new leg; the stop rule
        if (NoExplosive && AIExploreJudge.RouteRefused(plan.RiskText(server)))
        {
            string stop = AIExploreJudge.ExplosiveStopText;
            AIPlayerSpikeMod.Log($"SKILL 파들어가기: {stop}");
            AIBrain.ForgetPlan(_target);
            Finish(SkillStatus.Failed, Summary(server, player, stop));
            return false;
        }
        if (EdgeOk != null && AIEdge.PlanActive)
        {
            var edgeOk = new HashSet<(int x, int y)>(); foreach (var e in EdgeOk) edgeOk.Add((e.x, e.y));
            var edge = AIBaseGuard.EdgeWallsOn(plan.walls.ConvertAll(w => (w.p.x, w.p.y)), t => AIEdge.WallFact(new int2(t.x, t.y)), edgeOk);
            if (edge.Count > 0)
            {
                string stop = AIBaseGuard.DigEdgeStopText(edge);
                AIPlayerSpikeMod.Log($"SKILL 파들어가기: {stop}");
                try { AIPlaceGoal.NoteStop(stop); } catch (Exception e) { AIPlayerSpikeMod.LogError("place: note stop failed", e); }
                // 검수 E3: this target's cached route is dropped, so the next option for it plans afresh: it comes back
                // only with the edge walls in its facts and EdgeOk (not offered again blind; a choice of it goes on); the
                // failure also counts toward leaving the key out (AIBrain fails)
                AIBrain.ForgetPlan(_target);
                Finish(SkillStatus.Failed, Summary(server, player, stop));
                return false;
            }
        }
        StaleSeen(server, player, plan);   // mapwhy (설계 4-6): the last plan's stale-open tiles seen since (TUNNEL-STALE-SEEN)
        _plan = plan;
        _steps++;
        _childMine = false;
        if (plan.walls.Count == 0 && plan.fills.Count == 0)   // crossfill X3: a route with a fill tile is no open walk
        {
            // (mapwhy 설계 4-2: a route over a stale-open tile is no open way yet — walked to it and seen, WalkableUpTo cuts the walk before it)
            if (_openIsEnough && !plan.partial && plan.staleOpen == 0) { Finish(SkillStatus.Done, Summary(server, player, "길이 열림(이제 걸어서 갈 수 있음)")); return false; }   // (모드성능 S4: a first leg's open tiles are no open way to the target)
            // Long walks go in segments along the planned (known-tile) route: the game's pathfinding searches 40
            // tiles around, and each segment end is a replanning point.
            int last = Math.Min(plan.path.Count, MaxWalkSegment) - 1;
            int2 wpt = _target; bool cut30 = false;
            if (last >= 0)
            {
                int reach = WalkableUpTo(server, player, plan.path, last);
                if (reach < 0) return WalkMismatch(server, player, plan.path[0], now);
                wpt = plan.path[reach]; cut30 = reach == last && plan.path.Count > MaxWalkSegment;   // (재검수 사소 A: as the before-wall walk and the retreat — the route goes on past the 30th tile)
                if (reach < last) AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: walk cut at ({wpt.x},{wpt.y}): route tile ({plan.path[reach + 1].x},{plan.path[reach + 1].y}) not observed walkable");
            }
            // fardest 2: a segment's end an object holds — the nearest standable tile in range; the dig's tolerance for a 30-tile cut or a moved
            // end only (검수 사소 4: a walk cut before an unseen tile goes up to it as before — 1.2 short of it, the next plan gave it again: no progress)
            bool moved = false;
            if (!math.all(wpt == _target)) wpt = GotoSkill.RangeEnd(this, $"SKILL 파들어가기: step {_steps}", server, player, wpt, null, out moved);
            bool seg = !math.all(wpt == _target);
            _child = new GotoSkill(wpt, seg ? _what + " 경유" : _what, AIFarDest.SegmentTolerance(seg && (cut30 || moved)));
            _childTarget = wpt;
            if (!math.all(wpt == _target)) AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: walk segment to ({wpt.x},{wpt.y}) (route {plan.path.Count} tiles, open)");
        }
        else
        {
            // crossfill X3 (3-4): the first on the route of the walls and the fill tiles (none filled: the first wall, as before)
            int wIdx = plan.walls.Count > 0 ? plan.path.IndexOf(plan.walls[0].p) : int.MaxValue;
            int fIdx = plan.fills.Count > 0 ? plan.path.IndexOf(plan.fills[0].p) : int.MaxValue;
            bool fillFirst = fIdx >= 0 && fIdx < (wIdx < 0 ? int.MaxValue : wIdx);
            (int2 p, ObjectID obj, int hits) w = fillFirst ? (plan.fills[0].p, ObjectID.None, 0) : plan.walls[0];
            int idx = fillFirst ? fIdx : plan.path.IndexOf(w.p);
            float3 pos = AIBody.Pos(server, player);
            int2 before = AIEdge.StandTile(server, pos);
            if (idx > 0)
            {
                int last = Math.Min(idx - 1, MaxWalkSegment - 1);
                int reach = WalkableUpTo(server, player, plan.path, last);
                // a cut walk that would not move the AI cannot reach the wall: the plan and the walk disagree
                if (reach < 0 || (reach < last && math.distance(pos.xz, (float2)plan.path[reach]) <= 1.0f)) return WalkMismatch(server, player, plan.path[reach + 1], now);
                before = plan.path[reach];
                if (reach < last) AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: walk cut at ({before.x},{before.y}): route tile ({plan.path[reach + 1].x},{plan.path[reach + 1].y}) not observed walkable");
            }
            if (idx > 0 && math.distance(pos.xz, (float2)before) > 1.0f)
            {
                // The route is open up to the first wall: walk there first (the wall may still be out of view).
                // fardest 2: a segment cut before the tile in front of the wall (30 tiles, an unseen tile) is a point on the way — its end in range;
                // the dig's tolerance for a 30-tile cut or a moved end only (검수 사소 4, as the open walk)
                bool seg = !math.all(before == plan.path[idx - 1]), moved = false;
                bool cut30 = seg && idx - 1 > MaxWalkSegment - 1 && math.all(before == plan.path[MaxWalkSegment - 1]);
                if (seg) before = GotoSkill.RangeEnd(this, $"SKILL 파들어가기: step {_steps}", server, player, before, null, out moved);
                _child = new GotoSkill(before, "굴 입구", AIFarDest.SegmentTolerance(cut30 || moved)) { HoldSlot = AIBody.ChooseSlot(server, player, true, out _) };
                _childTarget = before;
                AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: walk to ({before.x},{before.y}) before {(fillFirst ? $"fill tile {plan.fills[0].kind}" : $"wall {w.obj}")} ({w.p.x},{w.p.y}); walls left on route {plan.walls.Count}, est hits {plan.totalHits}{(plan.fills.Count > 0 ? $", fill tiles {plan.fills.Count}" : "")}");
            }
            else if (fillFirst) { if (!StartCross(server, player, now, w.p, plan.fills[0].kind, before, out bool alive)) return alive; }   // crossfill X3: the fill child (none set: planned again or finished — alive as NextStep says)
            else
            {
                // 2026-11-08 (AIPathBreak): a big root or a natural object on the route is broken like a wall is mined
                bool brk = plan.breaks.TryGetValue(w.p, out var bk);
                string limit = !brk ? AIGathering.WallLimit(server, player, w.p, "TunnelSkill 다음 파괴 자식 시작 전")
                    : bk.kind == PathBreak.RootTile ? AIGathering.RootLimit(server, player, w.p, "TunnelSkill 길의 큰 뿌리") : null;
                if (limit != null) { ObserveOnce("explicit-max:" + w.p, limit); Finish(SkillStatus.Failed, Summary(server, player, limit)); return false; }
                _child = !brk ? new MineSkill(w.p, false) { NoPickupWait = !math.all(w.p == _target) }
                    : bk.kind == PathBreak.RootTile ? (AISkill)new RootSkill(w.p) : new BreakSkill(bk.e) { OnRoute = true };   // 첫채집 2-2: a host-kept rare find broken here is told
                _childTarget = w.p;
                // 파고메우기: a band cell mined in fill mode is noted when its mine is done (not a root / object; not the target wall itself —
                // mining a band ore is not passing through)
                _childObj = w.obj; _childHits = w.hits; _childMine = !brk && _fw.FillOn && IsFillCell(w.p, w.obj); _childPlaced = _childMine && !IsBandCell(w.p);   // 검수 1 중1·중2: read while the wall is there; the target cell and a way-opens walk too (owed: DigFillWalk.Mined)
                AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: mine {w.obj} ({w.p.x},{w.p.y}) ~{w.hits} hits; walls left on route {plan.walls.Count}, est hits {plan.totalHits}{(_childMine ? (_fw.FillMode && !_openIsEnough && !(_targetIsWall && math.all(w.p == _target)) ? " (base wall: filled once past)" : " (base wall: owed at the end)") : "")}");
            }
        }

        _child.StartTime = now;
        _child.StartPos = AIBody.Pos(server, player);
        bool ok;
        try { ok = _child.Start(server, player, now); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("SKILL 파들어가기: child start threw", e); ok = false; _child.Status = SkillStatus.Failed; _child.Reason = e.GetType().Name; }
        if (!ok || _child.Status != SkillStatus.Running)
        {
            if (_child.Status == SkillStatus.Running) _child.Status = SkillStatus.Failed;
            return ChildEnded(server, player, now);
        }
        return true;
    }

    // mapwhy (2026-11-25 막힘까닭 설계 4-6): the walk plans again — of the last plan's stale-open tiles (out of view, last seen blocked by a reason the
    // layers show or by critters, walkable now: guessed open), the ones seen since: opened (the map holds them walkable now) and missed (in view and
    // blocked — the one way a guess costs a walk, with the new reason). A line only when any was seen; none with the switch off (no stale-open tile)
    private void StaleSeen(World server, Entity player, TunnelPlan next)
    {
        var last = _plan;
        if (last == null || last.staleOpen == 0 || ReferenceEquals(last, next)) return;
        // 실기 조사(investigate-live.md 1″, 2026-11-26): record the view from where the body stands now first — the map still held the view from
        // a few tenths of a second back while CanSee measured from here, so tiles walkable now were counted missed (on-2b (38,-33)·(39,-33))
        AITravel.ObserveView(server, player, true);
        var pos = AIBody.Pos(server, player);
        int opened = 0, missed = 0; var at = new List<string>();
        foreach (var t in last.StaleTiles)
        {
            byte m = AITravel.MapState(t);
            if (m == AITravel.MapWalk) opened++;
            else if (m == AITravel.MapBlocked && AIVision.CanSee(pos, t)) { missed++; if (at.Count < 12) at.Add($"({t.x},{t.y}):why={AIMapWhy.Letter(AITravel.MapWhy(t))}"); }
        }
        if (opened + missed == 0) return;
        AIPlayerSpikeMod.Log($"TUNNEL-STALE-SEEN to=({_target.x},{_target.y}) opened={opened} missed={missed}{(at.Count > 0 ? " at=" + string.Join(" ", at) : "")} (of {last.staleOpen} stale-open tiles of the last plan)");
    }

    // 실기 D4 (2026-11-09): a walk step ends on a route tile the walk skill accepts, over route tiles it accepts (AITravel:
    // observed walkable by this character; the view is recorded first, as GotoSkill.Start does). The planner prices
    // out-of-view open tiles by the same map, so a fresh plan is never cut; this keeps a plan that disagrees from starting
    // a walk that fails at once. The farthest such index <= last, -1 when the first route tile is not one.
    private static int WalkableUpTo(World server, Entity player, List<int2> path, int last)
    {
        AITravel.ObserveView(server, player, true);
        int i = -1;
        // 이동탐험 커밋 5 실기(2026-11-15 ⑤): a host door the move rules let through is walked as the navigator's allowed tile
        // takes it (the saved map keeps own doors only, 검수 4 K6) — false with the hook off (PassDoorTile = IsWalkDoorTile)
        while (i < last && (AITravel.KnownWalkable(path[i + 1]) || AIEdge.PassDoorTile(path[i + 1]) && !AIEdge.IsWalkDoorTile(path[i + 1]))) i++;
        return i;
    }

    // The plan says open where the walk cannot go: the cached route to this target is dropped (the next option plans
    // afresh) and the skill stops with that fact, instead of a walk child failing at 0.0 s.
    // 검수 3 M2: the fact as observed — a tile this character saw blocked since the plan (a critter, an object, a wall) is said so; only
    // a tile it never saw walkable is "no memory of it"
    // critterpass C: a tile held only by a critter (one that still counts blocked: its body collides) does not end the dig — the plan and
    // the next leg go, the dig waits and plans again (CritterRetry; at most AICritterWalk.MaxRetries a dig)
    private bool WalkMismatch(World server, Entity player, int2 at, float now)
    {
        if (CritterRetry(server, player, now, "plan/walk mismatch", at)) return true;
        bool shut = AITravel.MapState(at) == AITravel.MapBlocked;
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: plan/walk mismatch at ({at.x},{at.y}): planned open, {(shut ? "observed blocked now" : "not observed walkable")}");
        AIBrain.ForgetPlan(_target);
        Finish(SkillStatus.Failed, Summary(server, player, shut
            ? $"계획한 길의 칸 ({at.x},{at.y})이 지금 막힌 칸으로 관측됨(계획한 뒤 바뀜; 계획을 버림, 다시 계획해야 함)"
            : $"계획한 길의 칸 ({at.x},{at.y})을 걸을 수 있다고 직접 관측한 기억이 없음(계획을 버림, 다시 계획해야 함)"));
        return false;
    }

    // critterpass C (2026-11-26, Core/AICritterWalk.Retry): tile t stopped the walk and is held only by a critter in view now (blocked: its
    // body collides with the player's; the ground under it walkable) — while retries are left the stale plan and the next leg measured ahead
    // are dropped, the dig waits AICritterWalk.WaitSeconds (Tick, the critter moves on) and plans again from where it stands (true: the dig goes
    // on). Each retry is one line; spent, one line and false (the dig ends as before)
    private readonly AICritterWalk.Retry _critterRetry = new AICritterWalk.Retry();
    private bool CritterRetry(World server, Entity player, float now, string where, int2 t)
    {
        var ob = ViewBlocked(server, player);
        return Retried(player, _critterRetry, CritterHeld(server, player, t, ob), now, t, ob,
            (what, n) => AICritterWalk.RetryLine(_steps, where, t.x, t.y, what, n), what => AICritterWalk.SpentLine(_steps, where, t.x, t.y, what),
            n => $"critter on ({t.x},{t.y}): waited and planned again ({n}/{AICritterWalk.MaxRetries})");
    }
    private static HashSet<int2> ViewBlocked(World server, Entity player)
    {
        try { return AIObjects.BlockedInView(server, player, out _); } catch { return null; }
    }
    // the one body of the critter and the object retries (fardest 검수 사소 8): taken — the line, the fact, the stale plan and the next leg
    // dropped (true: the dig goes on and plans again; the critter's waits first in Tick); spent — the line, false; not held — false, nothing said
    private bool Retried(Entity player, AICritterWalk.Retry r, bool held, float now, int2 t, HashSet<int2> ob, Func<string, int, string> retryLine, Func<string, string> spentLine, Func<int, string> fact)
    {
        var o = r.Take(held, now);
        if (o == AICritterWalk.Outcome.NotCritter) return false;
        string what = AIObjects.BlockWhat(player, t, ob);
        if (o == AICritterWalk.Outcome.Spent) { AIPlayerSpikeMod.Log(spentLine(what)); return false; }
        AIPlayerSpikeMod.Log(retryLine(what, r.Count));
        Facts.Add(fact(r.Count));
        _plan = null; _lastWalkDone = false;
        DropTicket(ref _ahead, _aheadAsk0); DropTicket(ref _pending, _pendingAsk0);
        return true;
    }
    // fardest 3 (Core/AIFarDest; 2026-11-25 걷기불일치-고침 impl.md 4절 'B 동작 고침'): a walk that found no way because an object (no critter: those
    // wait, CritterRetry) holds a route tile in view now does not end the dig — the stale plan and the next leg go and it plans again at once
    // from where it stands, the object now in the planner's view (the same Retry as the critter's, no wait; at most AIFarDest.MaxRetries a dig).
    // Each retry is one line; spent, one line and false (the dig ends as before). Off: false (as before)
    private readonly AICritterWalk.Retry _objectRetry = new AICritterWalk.Retry(AIFarDest.RetryWait);
    private bool ObjectRetry(World server, Entity player, float now, string where, int2 t)
    {
        if (!AIFarDest.On) return false;
        var ob = ViewBlocked(server, player);
        bool held = false;
        try { held = ob != null && ob.Contains(t) && !AIObjects.CritterOnly(player, t); } catch { }
        return Retried(player, _objectRetry, held, now, t, ob,
            (what, n) => AIFarDest.RetryLine(_steps, where, t.x, t.y, what, n), what => AIFarDest.SpentLine(_steps, where, t.x, t.y, what),
            n => $"object on ({t.x},{t.y}): planned again ({n}/{AIFarDest.MaxRetries})");
    }
    // a tile in the blocked tiles of the view only because of a critter, over walkable ground (a critter over water is the water's)
    private static bool CritterHeld(World server, Entity player, int2 t, HashSet<int2> ob)
    {
        try { return ob != null && ob.Contains(t) && AIObjects.CritterOnly(player, t) && new AITileReader(server).Walkable(t); }
        catch { return false; }
    }

    // walkfix B: the first route tile of the plan up to the walk's end that is blocked now — an object in view (AIObjects.BlockWhat: its id,
    // a critter only, a stuck mark) or a tile the walk does not take (the travel map) — and what holds it; the log's words only
    // (critterpass C: blockedAt, the tile — null when none)
    private string RouteBlockWords(World server, Entity player, out int2? blockedAt)
    {
        blockedAt = null;
        if (_plan == null || _plan.path.Count == 0) return "no route in hand";
        HashSet<int2> ob = null;
        try { ob = AIObjects.BlockedInView(server, player, out _); } catch { }
        int end = _plan.path.IndexOf(_childTarget); if (end < 0) end = _plan.path.Count - 1;
        for (int i = 0; i <= end; i++)
        {
            var t = _plan.path[i];
            bool obj = ob != null && ob.Contains(t) && !math.all(t == _target);   // (the walk takes an object on its target: AINavigator)
            if (!obj && (AITravel.KnownWalkable(t) || AIEdge.PassDoorTile(t))) continue;
            blockedAt = t;
            return $"route tile ({t.x},{t.y}) blocked: {AIObjects.BlockWhat(player, t, ob)}";
        }
        return "no route tile up to its end reads blocked now";
    }

    // Handles a finished child; returns false when this skill finished.
    private bool ChildEnded(World server, Entity player, float now)
    {
        var c = _child;
        _child = null;
        _lastWalkDone = c is GotoSkill && c.Status == SkillStatus.Done && !_fillChild;   // 모드성능 S5: a leg's walk segment done (ContinueLeg)
        try { c.Cleanup(server); } catch { }
        string st = c.Status == SkillStatus.Done ? "완료" : c.Status == SkillStatus.Failed ? "실패" : "취소";
        AIPlayerSpikeMod.Log($"SKILL 파들어가기: child {c.Name} {c.Key} {st}: {c.Reason}");
        if (_crossChild)
        {
            // crossfill X3 (3-4b): a fill ended — TUNNEL-FILL (3-2), then on (filled), the walk's end (down) or the cell banned and planned again
            _crossChild = false;
            var at = _childTarget;
            bool already = c.Status == SkillStatus.Done && (c.Reason ?? "").StartsWith(AIFillCross.PressWords(AIFillCross.Press.AlreadyFilled), StringComparison.Ordinal);
            AIPlayerSpikeMod.Log(AIFillCross.Line(Key, at.x, at.y, _crossKind, _crossItem.ToString(), now - c.StartTime, AIBody.WalkSpeed,
                c.Status == SkillStatus.Done ? (already ? "already" : "filled") : "fail:" + (c.Reason ?? "").Replace(' ', '_'), LayersText(server, at)));
            if (c.Status == SkillStatus.Done)
            {
                _lastProgress = now; if (!already) _crossFilled++;
                Facts.Add($"{_crossKind} ({at.x},{at.y}) {(already ? "already filled" : $"filled with {_crossItem}")}");
                return NextStep(server, player, now, null);
            }
            if (c.End == SkillEnd.Down) { Finish(SkillStatus.Failed, Summary(server, player, "AI가 쓰러짐"), SkillEnd.Down); return false; }
            bool cellFault = c is PlaceSkill fps && (fps.TileFault || fps.FillCellFault) || _crossCutPresses; _crossCutPresses = false;   // 재검수 R2: the tile's fault (it refused the item, a wall stood, the block left no ground, the game refused 4 presses) — not a stand / aim / the time
            return CrossFailed(server, player, now, at, _crossKind, c.Reason, cellFault);
        }
        if (_fillChild)
        {
            // 파고메우기: a fill ended — filled, or owed (the walk goes on either way; down ends it as any child's)
            _fillChild = false; var cell = _fw.FillCell; _fw.FillEnded(c.Status == SkillStatus.Done);
            if (c.Status == SkillStatus.Done)
            {
                _lastProgress = now;
                Facts.Add($"base wall ({cell.X},{cell.Y}) filled");
                AIPlayerSpikeMod.Log($"SKILL 파들어가기: {DigFillRules.Line("filled", cell.X, cell.Y, _fillBlock.ToString(), Key)}");
            }
            else if (c.End == SkillEnd.Down) { Owe(cell, "AI가 쓰러짐"); Finish(SkillStatus.Failed, Summary(server, player, "AI가 쓰러짐"), SkillEnd.Down); return false; }
            else FillFailed(cell, c);
            return NextStep(server, player, now, null);
        }
        if (c.Status == SkillStatus.Done || BreakSkill.GoneOther(c))   // 검수 1 중2 (c): an object someone else broke is out of the way as well
        {
            if (c is MineSkill || c is RootSkill || c is BreakSkill) { _wallsMined++; if (math.all(_childTarget == _target)) _minedTarget = true; }
            // farleg F0 (D1 실기 확인): a wall mined on a trip — the plan's cost 1 + 2·hits against the time it took, as walking tiles (WalkSpeed)
            if (c is MineSkill && _trip != null) AIPlayerSpikeMod.Log(AIWindowLeg.DigWords(Key, _childTarget.x, _childTarget.y, _childObj.ToString(), _childHits, now - c.StartTime, AIBody.WalkSpeed));
            if (c is MineSkill && _childMine)
            {
                // 파고메우기: a fill cell dug — noted to fill once past, or to owe at the end (Core DigFillWalk.Mined)
                _childMine = false;
                var k = _fw.Mined(_childTarget.x, _childTarget.y, (int)_childObj, DigFillRules.Depth(FillPlans, _childTarget.x, _childTarget.y), true, _targetIsWall && math.all(_childTarget == _target), _childPlaced);
                if (k != DigFillRules.Mined.None) { if (_childPlaced) _dugPlaced = true; else _dugBand = true; }
                if (k != DigFillRules.Mined.None) AIPlayerSpikeMod.Log($"SKILL 파들어가기: {DigFillRules.Line("opened", _childTarget.x, _childTarget.y, _childObj.ToString(), $"{(k == DigFillRules.Mined.Fill ? _fw.Why : "메우지 않고 걸음 끝에 빚으로 남김")} ({Key})")}");
            }
            _lastProgress = now;
            if (TryFill(server, player, now, false)) return true;   // 파고메우기: a cell already past (the walk went on beyond it)
        }
        else
        {
            // refactor S2b: decided by the value (AISkill.End); with the test switch, the sentence is compared (OUTCOME-MISMATCH)
            bool down = c.End == SkillEnd.Down;
            if (AITestSwitches.Test)
            {
                string mm = AIOutcomes.Mismatch("skill-down", AIOutcomes.DownText(c.Reason), down, $"skill={c.Name} key={c.Key} end={c.End} reason='{c.Reason}' (child of {Name})");
                if (mm != null) AIPlayerSpikeMod.Log("OUTCOME-MISMATCH " + mm);
            }
            if (down) {Finish(SkillStatus.Failed, Summary(server, player, "AI가 쓰러짐"), SkillEnd.Down); return false; }
            if (c is GotoSkill && RetargetBeside(server, player)) return NextStep(server, player, now, null);   // crossfill2 검수 I4: the walk stopped at an object on the target tile — on to its side
            // walkfix B 로그 (조사 investigate-mismatch.md B, 64번; 사용자 2026-11-25 "a1만 고치고 다시 보자"): a walk that found no way — mostly an
            // object newly in view on the route with no other known way — says the route tile blocked now and what holds it (what it is: the next
            // live run). critterpass C (2026-11-26): when that first blocked route tile is held only by a critter, the dig waits and plans again
            // (CritterRetry, capped); any other block ends the walk as before
            if (c is GotoSkill && c.End == SkillEnd.NoPath)
            {
                AIPlayerSpikeMod.Log($"SKILL 파들어가기: step {_steps}: the walk to ({_childTarget.x},{_childTarget.y}) found no way — {RouteBlockWords(server, player, out int2? blockedAt)}");
                if (blockedAt.HasValue && CritterRetry(server, player, now, "the walk found no way", blockedAt.Value)) return true;
                if (blockedAt.HasValue && ObjectRetry(server, player, now, "the walk found no way", blockedAt.Value)) return true;   // fardest 3
            }
            int2 k = _childTarget;
            // where the AI was when it failed, not only the child's target: a walk segment's target is a point ahead on
            // the route, so "같은 칸 (-35,50)" read as if the AI stood there while it was stuck 26 tiles back at (-61,52)
            // (2026-11-04 memory test, walk to a remembered Furnace)
            int2 at = AIEdge.StandTile(server, AIBody.Pos(server, player));
            string where = c is MineSkill ? $"같은 칸 ({k.x},{k.y})에서" : $"({at.x},{at.y})에 서서 ({k.x},{k.y}) 쪽으로 가다가 같은 곳에서";
            Finish(SkillStatus.Failed, Summary(server, player, $"{where} 실행 실패: {c.Reason}"), c.End);
            return false;
        }
        return NextStep(server, player, now, null);
    }

    private string Summary(World server, Entity player, string why)
    {
        var after = AIBody.InventoryCounts(server, player);
        string diff = AIBody.InventoryDiff(_invBefore ?? new Dictionary<ObjectID, int>(), after);
        Facts.Add($"walls mined {_wallsMined}/{(_firstWalls < 0 ? "?" : _firstWalls.ToString())} planned at start, steps {_steps}, inventory {diff}");
        // 파고메우기: the base wall cells dug / filled / left open (said only when any was dug; the cells still noted are owed at Cleanup)
        int open = _fw.OwedN + _fw.Dug.Count + _fw.OweAtEnd.Count + (_fw.Filling ? 1 : 0);
        string fill = _fw.DugN == 0 ? "" : $" · {DigFillRules.WallWords(_dugBand || !_dugPlaced, _dugPlaced)} {_fw.DugN}칸 파고 {_fw.FilledN}칸 메움{(open > 0 ? $", {open}칸 열어 둠(메울 빚)" : "")}";
        string cross = _crossFilled > 0 ? $" · 물·구덩이 {_crossFilled}칸 메움" : "";   // crossfill X3 ("" none: as before)
        return $"{why} · 벽 {_wallsMined}개 뚫음{fill}{cross} · 가방 {diff}";
    }

    public override BodyInput Tick(World server, Entity player, float now)
    {
        float3 pos = AIBody.Pos(server, player);
        float d = math.distance(pos.xz, (float2)_target);
        if (d < _bestDist - 0.5f) { _bestDist = d; _lastProgress = now; }
        if (now - _lastProgress > 30f) ObserveOnce("tunnel-no-progress", "30초 동안 진전 없음");
        if (now - StartTime > 300f) ObserveOnce("tunnel-duration", "파들어가기 300초 경과");
        // 파고메우기: a walk segment past a dug band cell stops there for its fill (read 4 times a second)
        if (_fw.FillMode && _fw.Dug.Count > 0 && _child is GotoSkill)
        {
            float3 bp = AIBody.Pos(server, player);
            if (_fw.Interrupt(true, now, bp.x, bp.z, PathNow))   // 검수 2 중5 (M): the Core walk state's choice
            {
                var g = _child; _child = null;
                try { g.Cleanup(server); } catch { }
                if (!TryFill(server, player, now, false) && !NextStep(server, player, now, null)) return BodyInput.Idle;
            }
        }
        // 모드성능 S5: segment travel — the closest it has been and the drift (AITrip; only on a first leg)
        if (_trip != null && _trip.Stop == null)
        {
            int2 st = AIEdge.StandTile(server, pos);
            if (_trip.Moved((st.x, st.y), _plan != null && _plan.partial) != null) { if (_child != null) { try { _child.Cleanup(server); } catch { } _child = null; } TripStop(server, player); return BodyInput.Idle; }
        }
        // critterpass C: a walk stopped by a critter waits where it stands (AICritterWalk.WaitSeconds), then plans again below
        if (_child == null && _critterRetry.Waiting(now)) return BodyInput.Idle;
        // 모드성능 S5: the plan searched on the path worker — the walk holds where it stands until it is there (then Start's rest or the
        // next step with it)
        if (_pending != null)
        {
            if (!_pending.Done) { WaitFrames++; return BodyInput.Idle; }
            if (_startPending)
            {
                _startPending = false;
                if (!TryPlan(server, player, out var p0, out string w0)) { _startPending = true; return BodyInput.Idle; }
                if (!StartWith(server, player, now, p0, w0)) { if (Status == SkillStatus.Running) Status = SkillStatus.Failed; return BodyInput.Idle; }
            }
            else if (_child == null && !NextStep(server, player, now, null)) return BodyInput.Idle;
            if (_child == null) return BodyInput.Idle;
        }
        if (_child == null)
        {
            if (!NextStep(server, player, now, null)) return BodyInput.Idle;
            if (_child == null) return BodyInput.Idle;   // 모드성능 S5: waits for its plan
        }
        MaybeAhead(server, player);   // 모드성능 S5: the next plan measured ahead of the segment's end
        BodyInput bi;
        try { bi = _child.Tick(server, player, now); }
        catch (Exception e)
        {
            AIPlayerSpikeMod.LogError("SKILL 파들어가기: child tick threw", e);
            _child.Status = SkillStatus.Failed; _child.Reason = "오류 " + e.GetType().Name; bi = BodyInput.Idle;
        }
        // crossfill X3 (M1): the place child does not fail on its own (it presses again every 0.8 s) — cut here as the widen seal does
        if (_crossChild && _child is PlaceSkill cps && _child.Status == SkillStatus.Running)
        {
            string cut = AIFillCross.WatchCut(cps.Presses, bi.secondary, now - _child.StartTime);
            if (cut != null) { _child.Status = SkillStatus.Failed; _child.Reason = cut; bi = BodyInput.Idle; _crossCutPresses = cps.Presses >= AIFillCross.PressesMax; }
        }
        if (_child.Status != SkillStatus.Running)
        {
            if (!ChildEnded(server, player, now)) return BodyInput.Idle;
            return BodyInput.Idle;
        }
        return bi;
    }

    public override void Cleanup(World server)
    {
        // crossfill2 C2 (실기 P1:9230·9250): a fill child cut with the walk (a fight, another choice) says its end too — the tile as it is now
        // (the block may have gone down: result=cut-filled, else cut), so the TUNNEL-FILL lines count every block the walk put
        if (_crossChild && _child != null)
        {
            try
            {
                var at = _childTarget; new AITileReader(server).Read(at, out var cc);
                bool filled = AIFillCross.Filled(cc.Walkable, cc.HasWall); if (filled) _crossFilled++;
                AIPlayerSpikeMod.Log(AIFillCross.Line(Key, at.x, at.y, _crossKind, _crossItem.ToString(), Time.realtimeSinceStartup - _child.StartTime, AIBody.WalkSpeed, filled ? "cut-filled" : "cut", LayersText(server, at)));
            }
            catch { }
        }
        if (_child != null) { try { _child.Cleanup(server); } catch { } _child = null; }
        // 모드성능 S5: the plans still searched are dropped; a trip on first legs says its numbers once (TUNNEL-TRIP)
        DropTicket(ref _pending, _pendingAsk0); DropTicket(ref _ahead, _aheadAsk0);
        if (_trip != null && (_trip.Active || _trip.Stop != null))   // farleg F1: a trip stopped before its first leg (D2) says its numbers too (before: a stop only after a leg)
        {
            string result = _trip.Stop != null ? "stopped" : Status == SkillStatus.Done ? "done" : Status == SkillStatus.Failed ? "failed" : "cut";
            AIPlayerSpikeMod.Log(_trip.Line(Key, result) + $" wait={WaitFrames} fronts={_frontSegs}/{_frontRuns} lastBlock={AIWindowLeg.FactsShort(_lastFacts)}");   // farleg F0: the plans with a front gate / with it computed, the last one's blocks
            if (result == "done") try { AITripMemory.Shared.Forget((_target.x, _target.y)); } catch { }   // 검수 3 M5: reached — a stop remembered for it no longer holds
            _trip = null;
        }
        // 파고메우기 커밋 3: the walk cut (a fight, the goal changed, a failure) or over with cells still open — each owed (Core DigFillDebt:
        // the next build offers "기지 벽 (x,y) 메우기"); a fill cut in the middle too
        _fillChild = false; _crossChild = false;
        if (_fw.AnyOpen)
        {
            string why = _openIsEnough ? "길을 여는 걸음이라 지나간 뒤 메움" : Status == SkillStatus.Done ? "걸음이 끝날 때 열린 채(몸이 그 칸에 있거나 목표 칸)" : $"걸음이 끊김: {(string.IsNullOrEmpty(Reason) ? Status.ToString() : Reason)}";
            foreach (var c in _fw.EndOwes()) Owe(c, why);
        }
    }

    public override string Progress(World server, Entity player)
    {
        float d = math.distance(AIBody.Pos(server, player).xz, (float2)_target);
        // progressfix (2026-11-13): no route search here. The walls left and the hazard are those of the plan this skill
        // follows now (_plan, made at the start of this step); with no plan held the part is left out.
        string left = "";
        try { if (_plan != null) left = $", 남은 벽 {_plan.walls.Count}개{_plan.RiskText(server)}" + AIFillCross.LeftNote(_plan.fills.Count); } catch { }   // crossfill X3: the fill tiles left ("" none)
        string step = _child == null ? "" : $", 지금 단계: {_child.Name}{(_child is MineSkill ? $" ({_childTarget.x},{_childTarget.y})" : "")}";
        return $"대상 {_what} ({_target.x},{_target.y})까지 {d:F1}칸{left}, 지금까지 벽 {_wallsMined}개 뚫음{step}";
    }

    // Ends when the target is reached/mined: only the last step can be close to the end.
    public override float EtaSeconds(World server, Entity player)
    {
        if (_child == null) return -1f;
        if (_child is MineSkill && math.all(_childTarget == _target) && _targetIsWall) return _child.EtaSeconds(server, player);
        if (_child is GotoSkill && math.all(_childTarget == _target) && !_targetIsWall)
            return math.max(0f, math.distance(AIBody.Pos(server, player).xz, (float2)_target) - ArriveTiles) / AIBody.WalkSpeed;
        return -1f;
    }
}
