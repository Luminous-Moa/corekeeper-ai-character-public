// AIFarm.Memory — game-side farm failure memory bridge over AIWayMemory and per-member current-revision retry tracking.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PugTilemap;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AIFarm
{
    sealed class MemBox
    {
        public int TriedRev = int.MinValue;
        public int AttemptSeq;
        public readonly HashSet<(string act, int2 tile)> TriedFailed = new HashSet<(string act, int2 tile)>();
        public readonly FarmGroundGate GroundGate = new FarmGroundGate();
        public readonly HashSet<int2> HoeWalked = new HashSet<int2>();
        public string HoeActiveKey = "", HoeFailWhy = "", LastGoWhy = "";
        public int2 HoeActiveTile;
        public bool HoeWalking;
        public void Sync(int rev)
        {
            if (TriedRev != rev)
            {
                TriedRev = rev;
                AttemptSeq = 0;
                TriedFailed.Clear();
                GroundGate.Clear();
                HoeWalked.Clear();
                HoeActiveKey = "";
                HoeActiveTile = default;
                HoeFailWhy = "";
                LastGoWhy = "";
                HoeWalking = false;
            }
        }
    }
    static readonly ConditionalWeakTable<AIAgent, MemBox> _memBoxes = new ConditionalWeakTable<AIAgent, MemBox>();
    static MemBox MemBoxOf() => AIAgent.Cur == null ? null : _memBoxes.GetValue(AIAgent.Cur, _ => new MemBox());

    internal static void BumpFarmAttempt()
    {
        var box = MemBoxOf();
        if (box == null) return;
        box.Sync(AIGoals.GoalRevision);
        box.AttemptSeq++;
    }

    static void ClearFarmMemory()
    {
        if (AIAgent.Cur != null && _memBoxes.TryGetValue(AIAgent.Cur, out var box))
        {
            box.TriedRev = int.MinValue;
            box.AttemptSeq = 0;
            box.TriedFailed.Clear();
            box.GroundGate.Clear();
            box.HoeWalked.Clear();
            box.HoeActiveKey = "";
            box.HoeActiveTile = default;
            box.HoeFailWhy = "";
            box.HoeWalking = false;
        }
    }

    internal static bool IsDesignatedFarm(LifeSelection request, string upperWhere)
        => AIWayMemory.HasFarmCoordWhere(request?.Where) || AIWayMemory.HasFarmCoordWhere(upperWhere);

    internal static int GroundAtNow((int x, int y) body, bool bodyKnown, int x, int y)
    {
        if (!bodyKnown) return -1;
        try
        {
            var m = AIAgent.InScope;
            var server = Manager.ecs != null ? Manager.ecs.ServerWorld : null;
            var player = m != null ? AIPlayerSpikeMod.ServerPlayerOf(m) : Entity.Null;
            if (server == null || !server.IsCreated || player == Entity.Null || !server.EntityManager.Exists(player)) return -1;
            float3 me = AIBody.Pos(server, player);
            var t = new int2(x, y);
            if (!AIVision.CanSee(me, t)) return -1;
            var tr = new AITileReader(server);
            if (!tr.Ok || !tr.Loaded(new int2(x, y), out bool bare) || bare) return -1;
            var layers = new List<TileCD>(8);
            tr.Read(t, out _, layers);
            int dug = -1, ground = -1;
            foreach (var l in layers)
            {
                if (dug < 0 && (l.tileType == TileType.dugUpGround || l.tileType == TileType.wateredGround)) dug = l.tileset;
                else if (ground < 0 && l.tileType == TileType.ground) ground = l.tileset;
            }
            return dug >= 0 ? dug : ground;
        }
        catch { return -1; }
    }

    internal static byte TileStateNow((int x, int y) body, bool bodyKnown, int x, int y)
    {
        if (!bodyKnown) return 255;
        try
        {
            var m = AIAgent.InScope;
            var server = Manager.ecs != null ? Manager.ecs.ServerWorld : null;
            var player = m != null ? AIPlayerSpikeMod.ServerPlayerOf(m) : Entity.Null;
            if (server == null || !server.IsCreated || player == Entity.Null || !server.EntityManager.Exists(player)) return 255;
            float3 me = AIBody.Pos(server, player);
            var t = new int2(x, y);
            if (!AIVision.CanSee(me, t)) return 255;
            var tr = new AITileReader(server);
            if (!tr.Ok || !tr.Loaded(new int2(x, y), out bool bare) || bare) return 255;
            tr.Read(t, out var c);
            var crops = CropsInView(server, me);
            bool hasCrop = crops.TryGetValue(t, out var crop);
            byte bits = 0;
            if (c.HasDug) bits |= 1;
            if (c.HasWatered) bits |= 2;
            if (hasCrop) bits |= 4;
            if (hasCrop && crop.ripe) bits |= 8;
            if (c.HasRoot) bits |= 16;
            return bits;
        }
        catch { return 255; }
    }

    public static void NoteFarmFail(string act, int2 t, WayReason reason, string words, string cause = null)
    {
        var box = MemBoxOf();
        if (box != null) { box.Sync(AIGoals.GoalRevision); box.TriedFailed.Add((act ?? "", t)); }
        var mem = AIWayLayer.Memory.Of();
        if (mem == null) return;
        var me = AIWayLayer.Memory.NowHere();
        string blocks = !string.IsNullOrEmpty(cause) ? cause : WayNotes.Say(reason);
        WayFail r;
        if (reason == WayReason.NoStand)
        {
            var ev = WayRing.Of(me, new[] { (t.x, t.y) }, 1, false);
            r = mem.NoteFarmTile(me, t.x, t.y, WayReason.NoStand, act, 255, blocks, words, ev);
            AIWayLayer.Memory.SaveNow();
        }
        else
        {
            byte ts = me.TileState(t.x, t.y);
            r = mem.NoteFarmTile(me, t.x, t.y, reason, act, ts, blocks, words);
        }
        float secs = r != null ? mem.Cap(r) : 0f;
        AIPlayerSpikeMod.Log($"FARM: {act} ({t.x},{t.y}) noted {reason} ({(float.IsPositiveInfinity(secs) ? "evidence" : secs.ToString("F0") + "s")}, #{r?.Count ?? 1}): {words}");
    }

    public static float FarmFailSeconds(string act, int2 t)
    {
        var mem = AIWayLayer.Memory.Of();
        return mem == null ? 0f : mem.FarmTileCap(act, t.x, t.y, AIWayLayer.Memory.NowHere());
    }

    static void NoteAreaGroundMismatch(World server, Entity player, string itemKey, List<int2> empty)
    {
        var seed = AIFarmSeedGround.SeedOf(itemKey);
        if (seed == ObjectID.None || empty == null || empty.Count == 0) return;
        var cut = AIFarmSeedGround.Cut(server, player, seed, empty, out var grounds);
        if (cut.Count == 0) return;
        NoteGroundMismatch(seed, cut, grounds);
    }

    static void NoteEmptyGroundMismatch(World server, Entity player, string itemKey, List<int2> empty, string key)
    {
        var seed = AIFarmSeedGround.SeedOf(itemKey);
        if (seed == ObjectID.None || empty == null || empty.Count == 0) return;
        var cut = AIFarmSeedGround.Cut(server, player, seed, empty, out var grounds);
        if (cut.Count == 0) return;
        NoteGroundMismatch(seed, cut, grounds);
    }

    static void NoteGroundMismatch(ObjectID seed, List<(int x, int y, string ground)> cut, List<string> seedGrounds)
    {
        var mem = AIWayLayer.Memory.Of();
        if (mem == null || seed == ObjectID.None || cut == null || cut.Count == 0) return;
        var box = MemBoxOf();
        int rev = AIGoals.GoalRevision;
        if (box != null) box.Sync(rev);
        var me = AIWayLayer.Memory.NowHere();
        string seedName = seed.ToString();
        string sg = seedGrounds != null ? string.Join(", ", seedGrounds) : "";
        bool any = false;
        foreach (var c in cut)
        {
            if (box != null && !box.GroundGate.TryMark(rev, box.AttemptSeq, $"{seedName}:{c.x},{c.y}")) continue;
            int groundId = Enum.TryParse(c.ground, out Tileset ts) ? (int)ts : me.GroundAt(c.x, c.y);
            mem.NoteFarmGroundMismatch(me, c.x, c.y, seedName, (int)seed, groundId, c.ground, sg);
            any = true;
        }
        if (any) AIWayLayer.Memory.SaveNow();
    }

    static void RefreshPersistentFarmInView()
    {
        var mem = AIWayLayer.Memory.Of();
        if (mem == null) return;
        int verBefore = mem.Ver;
        mem.LiveWhere(r => r.Reason == WayReason.GroundMismatch || r.Reason == WayReason.NoStand, AIWayLayer.Memory.NowHere());
        if (mem.Ver != verBefore || mem.Dirty) AIWayLayer.Memory.SaveNow();
    }

    static bool IsFarmHeld(string act, int2 t, bool designated = false)
    {
        var mem = AIWayLayer.Memory.Of();
        if (designated)
        {
            if (mem != null) mem.AskFarmTile(WayChooser.Named, t.x, t.y, act, AIWayLayer.Memory.NowHere());
            if (AIAgent.Cur == null || !_memBoxes.TryGetValue(AIAgent.Cur, out var box)) return false;
            box.Sync(AIGoals.GoalRevision);
            return box.TriedFailed.Contains((act ?? "", t));
        }
        return mem != null && mem.FarmTileHeld(act, t.x, t.y, AIWayLayer.Memory.NowHere());
    }

    static List<int2> FilterFarmTiles(List<int2> tiles, string act, bool designated)
    {
        var gone = new List<int2>();
        if (tiles == null) return gone;
        for (int i = tiles.Count - 1; i >= 0; i--)
            if (IsFarmHeld(act, tiles[i], designated)) { gone.Insert(0, tiles[i]); tiles.RemoveAt(i); }
        return gone;
    }

    static string FarmHeldText(string act, IEnumerable<int2> tiles)
    {
        var mem = AIWayLayer.Memory.Of();
        if (mem == null || tiles == null) return "";
        var list = new List<(int x, int y)>();
        foreach (var t in tiles) list.Add((t.x, t.y));
        return mem.FarmHeldText(act, list, AIWayLayer.Memory.NowHere());
    }

    static string FarmAvoidedText(string mode, List<int2> avoided)
    {
        var mem = AIWayLayer.Memory.Of();
        if (mem == null || avoided == null || avoided.Count == 0) return null;
        return mem.FarmAvoidedText(mode, AILifeWords.Mode("farm", mode), avoided.ConvertAll(t => (t.x, t.y)), AIWayLayer.Memory.NowHere());
    }

    static List<int2> RangeRoots(World w, Entity p, float3 me, string mode, string item, string where, string upper, Snap snap, out string noHand)
    {
        var res = new List<int2>();
        noHand = null;
        if (mode == "plant" || mode == "water")
        {
            if (snap == null || snap.roots.Count == 0) return res;
            var tr = mode == "water" ? new AITileReader(w) : null;
            foreach (var t in snap.roots)
            {
                if (!InWhere(t, where) || !InWhere(t, upper)) continue;
                bool watered = tr != null && IsWatered(tr, t);
                if (AIFarmRootRule.RangeCovers(mode, item, true, true, true, true, false, watered, false, false, true))
                    res.Add(t);
            }
        }
        else if (mode == "hoe")
        {
            var area = AreaTiles(where);
            if (area.Count == 0 && !string.IsNullOrEmpty(upper)) area = AreaTiles(upper);
            if (area.Count == 0) return res;
            var tr = new AITileReader(w);
            var blocked = AIObjects.BlockedInView(w, p, out _);
            var layers = new List<TileCD>(8);
            foreach (var t in area)
            {
                if (!InWhere(t, where) || !InWhere(t, upper) || !AIVision.CanSee(me, t)) continue;
                if (IsPlot(t) || blocked.Contains(t)) continue;
                layers.Clear();
                tr.Read(t, out var c, layers);
                if (c.HasDug || !c.HasRoot) continue;
                bool groundHoeable = false;
                foreach (var l in layers)
                    if (l.tileType == TileType.ground) { groundHoeable = Hoeable(w, p, l.tileset); break; }
                if (AIFarmRootRule.RangeCovers(mode, item, true, true, false, false, false, false, false, groundHoeable, HasStand(tr, t)))
                    res.Add(t);
            }
        }
        if (res.Count > 0) noHand = snap != null && snap.roots.Count > 0 ? snap.rootNoHand : AIFarmRoots.NoHand(w, p);
        return res;
    }

    static void RangeRootCandidates(World w, Entity p, AIObservation o, string curKey, LifeSelection request, ExactRead read, List<AICandidate> result)
    {
        if (request == null || (request.Mode != "plant" && request.Mode != "water" && request.Mode != "hoe")) return;
        string upper = GoalWhere(request);
        if (!IsDesignatedFarm(request, upper)) return;
        var snap = read?.snap ?? (request.Mode == "hoe" ? null : Take(w, p, o.pos));
        if (read != null && read.snap == null && snap != null) read.snap = snap;
        var covered = RangeRoots(w, p, o.pos, request.Mode, request.Item, request.Where, upper, snap, out string noHand);
        if (covered.Count > 0) AIFarmRoots.CandidatesFor(w, p, o, curKey, covered, noHand, result);
    }

    static string RangeRootBlockedNote(World w, Entity p, float3 me, LifeSelection request, string upper, Snap snap)
    {
        var covered = RangeRoots(w, p, me, request.Mode, request.Item, request.Where, upper, snap, out string noHand);
        if (covered.Count == 0) return "";
        var toCut = new List<int2>(); var left = new List<(int2 t, string why)>();
        AIFarmRoots.Sort(covered, noHand, toCut, left);
        return toCut.Count == 0 && left.Count > 0 ? FarmRootWords.RangeBlocked(left) : "";
    }

    static void NoteGoFail(string why)
    {
        var box = MemBoxOf();
        if (box != null) box.LastGoWhy = why ?? "";
    }

    static bool DesignatedHoeWalk(World w, Entity p, AIObservation o, string curKey, LifeSelection request, out AICandidate walk)
    {
        walk = null;
        string upper = GoalWhere(request);
        if (request == null || request.Mode != "hoe" || !IsDesignatedFarm(request, upper)) return false;
        var box = MemBoxOf();
        if (box != null) { box.Sync(AIGoals.GoalRevision); box.HoeFailWhy = ""; box.HoeWalking = false; }
        if (box != null && !string.IsNullOrEmpty(curKey) && box.HoeActiveKey == curKey)
        {
            box.HoeWalked.Add(box.HoeActiveTile);
            box.HoeWalking = true;
            return true;
        }
        var area = AreaTiles(request.Where);
        if (area.Count == 0 && !string.IsNullOrEmpty(upper)) area = AreaTiles(upper);
        var unseen = new List<int2>();
        foreach (var t in area)
            if (InWhere(t, request.Where) && InWhere(t, upper) && !AIVision.CanSee(o.pos, t)) unseen.Add(t);
        if (unseen.Count == 0) return true;
        unseen.Sort((a, b) => math.distance(o.pos.xz, (float2)a).CompareTo(math.distance(o.pos.xz, (float2)b)));
        var reasons = new List<string>();
        foreach (var t in unseen)
        {
            if (box != null && box.HoeWalked.Contains(t)) continue;
            if (GoOption(w, p, o.pos, t, "지정 일굴 칸", "지정한 범위의 화면 밖 칸으로 이동 후 재관측", curKey, out var go, out bool running, designated: true))
            {
                if (box != null) { box.HoeActiveKey = go.key ?? ""; box.HoeActiveTile = t; }
                walk = go;
                return true;
            }
            if (running)
            {
                if (box != null) { box.HoeWalked.Add(t); box.HoeActiveKey = curKey ?? ""; box.HoeActiveTile = t; box.HoeWalking = true; }
                return true;
            }
            string goWhy = box != null ? box.LastGoWhy : "";
            if (!string.IsNullOrEmpty(goWhy) && reasons.Count < 3) reasons.Add($"({t.x},{t.y}) {goWhy}");
        }
        if (reasons.Count == 0)
        {
            var first = unseen[0];
            reasons.Add($"({first.x},{first.y}) 이미 한 번 이동했으나 여전히 화면 밖");
        }
        if (box != null) box.HoeFailWhy = string.Join("; ", reasons);
        return true;
    }

    static bool DesignatedHoeEmpty(LifeSelection request, out string failWhy)
    {
        failWhy = "";
        string upper = GoalWhere(request);
        if (request == null || request.Mode != "hoe" || !IsDesignatedFarm(request, upper)) return false;
        var box = MemBoxOf();
        if (box == null) return false;
        box.Sync(AIGoals.GoalRevision);
        if (box.HoeWalking || string.IsNullOrEmpty(box.HoeFailWhy)) return false;
        failWhy = box.HoeFailWhy;
        return true;
    }
}
