// AIFarmGroundFixRun — the game side of the ground fix: a farm plan fix tile dug with a 1×1 shovel and filled with a block of its target
// ground (the hoe tills it after), and the pits it left filled first by any member in the base. The rules are Core's (AIFarmGroundFix,
// the fix tiles AIFarmBeds'); this reads the tiles, the bags and the chests, presses and keeps the grounds record.
//   Mark       AIFarm.PlanTake: a plan tile in the fix tiles whose ground is not its target yet — FarmPlanTile.Fix, and FixDo when this member
//              can do it now (the switch, in the main base, a 1×1 shovel, a block of the target in its bag or a counted base chest, no open
//              pit in the base, not left out by the book)
//   Offer      AIFarm's hoe step with no tile to till or walk to: the first doable fix tile in view in bed order (its block in a chest: the
//              take of one first, with its own life selection so it stays among the choices; else the skill), or the nearest out of view
//              (the walk, AIFarm.GoOption)
//   HoeText    the hoe mode line's "(바닥 고르기 n칸 포함)"
//   Owns       AIBrain.Tick right after AIBaseWidenRun.Owns: this member's look of itself every tick; its ground fix skill runs → hold (down,
//              a fight, danger, the host's work: let go, the row kept); else once a second at its step boundary the base's open row —
//              Core Turn (the owner, taking over, the filler) → the fill skill. Whatever the goal, baseplan-ground.off or a shovel
//   GroundFixSkill  new tile: the row written first (pit, by, unix, to), the walk to a stand, the shovel pressed (0.12 s held every 0.55 s;
//              the press limit and 12 s, Core GroundFixDig), the fill (PlaceSkill FillMode + GroundFix), the put back on a failure, a wall
//              that stood mined at once (no pickaxe: the row set to wall); fill only: the first look, then the fill or the wall
//   HostStop   '/ai stop': this member's hold on its row let go
//   ReportPart the farm report's ground fix line
using System;
using System.Collections.Generic;
using Inventory;
using Pug.Properties;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static class AIFarmGroundFixRun
{
    const float LookSeconds = 1f, SelfFresh = 3f;
    static GroundFixBook _book = new GroundFixBook();
    static string _bookWorld = ""; static long _judgedUnix = -1;
    static readonly GroundFixWatch _watch = new GroundFixWatch();
    static readonly Dictionary<string, (float at, GroundFixMember m)> _self = new Dictionary<string, (float at, GroundFixMember m)>(StringComparer.Ordinal);
    static readonly Dictionary<string, float> _nextLook = new Dictionary<string, float>(StringComparer.Ordinal);
    static readonly Dictionary<string, (int frame, string why, List<GroundFixBlock> blocks)> _me = new Dictionary<string, (int frame, string why, List<GroundFixBlock> blocks)>(StringComparer.Ordinal);
    static readonly Dictionary<string, (int frame, float at, int n)> _todo = new Dictionary<string, (int frame, float at, int n)>(StringComparer.Ordinal);
    static int _cropsFrame = -1; static Dictionary<(int x, int y), (ObjectID id, ObjectID harvest)> _crops; static bool _cropsSaid;
    static int _occFrame = -1; static Entity _occWho; static HashSet<int2> _occ;
    static readonly List<string> _notes = new List<string>();   // the report's lines not said yet (water, a block not taken, a pit not filled)
    static string Me => AIAgent.Cur?.Name ?? "";
    internal static void Log(string s) => AIPlayerSpikeMod.Log("GROUNDFIX " + s);

    /// <summary>The world's book (a new world: a new one); a new farm_plan judgement brings back the tiles left out until it.</summary>
    internal static GroundFixBook Book(BasePlanRecord rec)
    {
        string w = AIPlayerSpikeMod.WorldId ?? "";
        if (w != _bookWorld) { _bookWorld = w; _book = new GroundFixBook(); _judgedUnix = -1; _notes.Clear(); }
        if (rec?.Farm != null && rec.Farm.Unix != _judgedUnix) { if (_judgedUnix >= 0) _book.Judged(); _judgedUnix = rec.Farm.Unix; }
        return _book;
    }

    // ---- reads

    /// <summary>A tile as Core reads it: its ground, walkable, wall, the top (water, lava, pit), ground or bridge under, what is on it.</summary>
    internal static GroundFixTile Read(World server, Entity player, AITileReader tr, int2 t)
    {
        var layers = new List<TileCD>(8); tr.Read(t, out var c, layers);
        var top = c.Top;
        bool ground = top.tileType == TileType.ground || top.tileType == TileType.dugUpGround || top.tileType == TileType.wateredGround;
        bool lava = LavaIn(layers);
        var r = new GroundFixTile
        {
            Ground = ground ? ((Tileset)top.tileset).ToString() : top.tileType == TileType.pit ? GroundUnder(layers) : "",   // a pit top: the ground a fill put under it ("" none)
            Walkable = c.Walkable, Wall = c.HasWall,
            // water or lava in any layer (a pit with lava reads pit on top, the lava a water layer of tileset 3 under it)
            Water = top.tileType == TileType.water || c.HasWater, Lava = lava, Pit = top.tileType == TileType.pit,
            GroundOrBridge = AIPlaceSpot.GroundOrBridge(layers),
            Floor = top.tileType == TileType.floor || top.tileType == TileType.rug || top.tileType == TileType.litFloor, Rail = top.tileType == TileType.rail,
        };
        r.NoDig = ground && AIBasePlan.NoDigTilesets(server, player).Contains(r.Ground);
        foreach (var d in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) }) if (tr.Top(t + d).tileType == TileType.water) { r.NearWater = true; break; }
        try { r.Thing = c.HasRoot || OccupiedNow(server, player).Contains(t); } catch { r.Thing = c.HasRoot; }   // a placed object, a big root
        var crops = CropsNow(server); r.Crop = crops == null || crops.ContainsKey((t.x, t.y));   // a crop entity (the farm zone read's source); not read: taken as one
        r.Player = PlayerOn(server, t);
        return r;
    }

    // the tileset of a ground layer under a pit top ("" none: a dug tile is the pit layer alone)
    static string GroundUnder(List<TileCD> layers) { foreach (var l in layers) if (l.tileType == TileType.ground || l.tileType == TileType.dugUpGround || l.tileType == TileType.wateredGround) return ((Tileset)l.tileset).ToString(); return ""; }
    // a water layer of the lava tileset among the tile's layers (the top may be the pit)
    static bool LavaIn(List<TileCD> layers) { foreach (var l in layers) if (l.tileType == TileType.water && l.tileset == AIFillCross.LavaTileset) return true; return false; }
    /// <summary>Lava on the tile in any layer.</summary>
    internal static bool LavaAt(AITileReader tr, int2 t) { var layers = new List<TileCD>(8); tr.Read(t, out _, layers); return LavaIn(layers); }

    // the crop entities by tile (AIBasePlan.AllCrops) and the placed objects in view (AIObjects.OccupiedInView), read once a frame
    static Dictionary<(int x, int y), (ObjectID id, ObjectID harvest)> CropsNow(World server)
    {
        if (_cropsFrame == Time.frameCount) return _crops;   // null: this frame's read failed
        _cropsFrame = Time.frameCount;
        try { _crops = AIBasePlan.AllCrops(server); }
        catch (Exception e) { _crops = null; if (!_cropsSaid) { _cropsSaid = true; AIPlayerSpikeMod.LogError("groundfix: the crops unread (every tile taken as a crop)", e); } }
        return _crops;
    }
    static HashSet<int2> OccupiedNow(World server, Entity player)
    {
        if (_occ == null || _occFrame != Time.frameCount || _occWho != player) { _occ = AIObjects.OccupiedInView(server, player); _occFrame = Time.frameCount; _occWho = player; }
        return _occ;
    }

    static bool PlayerOn(World server, int2 t)
    {
        var host = AIBody.HostEntity(server);
        if (host != Entity.Null && server.EntityManager.Exists(host) && AIBody.TileOf(AIBody.Pos(server, host)).Equals(t)) return true;
        foreach (var a in AIAgent.All)
        {
            if (!AIPlayerSpikeMod.IsJoined(a)) continue;
            var e = AIPlayerSpikeMod.ServerPlayerOf(a);
            if (e != Entity.Null && server.EntityManager.Exists(e) && AIBody.TileOf(AIBody.Pos(server, e)).Equals(t)) return true;
        }
        return false;
    }

    static bool IsGroundItem(ObjectID id) { try { var info = PugDatabase.GetObjectInfo(id, 0); return info != null && info.tileType == TileType.ground; } catch { return false; } }

    /// <summary>The blocks that make ground on a pit (the game's pit flag too) in this member's bag, and (chests) in the counted main base
    /// chests (the take path's: those it can fetch from).</summary>
    internal static List<GroundFixBlock> BlocksOf(World server, Entity player, bool chests)
    {
        var l = new List<GroundFixBlock>();
        foreach (var kv in AIBody.InventoryCounts(server, player))
            if (kv.Value > 0 && AIFillCrossGame.GroundFillOf(kv.Key, out string ts) && AIFillCrossGame.CanGoOnPit(kv.Key)) l.Add(new GroundFixBlock(kv.Key.ToString(), ts, IsGroundItem(kv.Key), false, kv.Value));
        if (!chests) return l;
        foreach (var c in AIBase.KnownChests())
        {
            if (!AIFarmSeedFetch.CountedReachable(c)) continue;
            foreach (var kv in c.items)
                if (kv.Value > 0 && AIFillCrossGame.GroundFillOf(kv.Key, out string ts) && AIFillCrossGame.CanGoOnPit(kv.Key)) l.Add(new GroundFixBlock(kv.Key.ToString(), ts, IsGroundItem(kv.Key), true, kv.Value));
        }
        return l;
    }

    /// <summary>A 1×1 shovel in the bag (not broken): its item and its dig damage by the table's names (wood 20, copper 30; else 0 — not known).</summary>
    internal static bool Shovel(World server, Entity player, out ObjectID id, out int damage)
    {
        id = ObjectID.None; damage = 0;
        for (int i = AIInventory.MainStart(server, player); i < AIInventory.MainEnd(server, player); i++)
        {
            if (!AIInventory.Read(server, player, i, out var x) || x.objectID == ObjectID.None) continue;
            var info = PugDatabase.GetObjectInfo(x.objectID, x.variation);
            if (info == null || info.objectType != ObjectType.Shovel || PlayerController.ItemIsBroken(x.objectData)) continue;
            if (info.prefabTileSize.x > 1 || info.prefabTileSize.y > 1) continue;
            id = x.objectID;
            string n = id.ToString();
            damage = n.IndexOf("Wood", StringComparison.Ordinal) >= 0 ? 20 : n.IndexOf("Copper", StringComparison.Ordinal) >= 0 ? 30 : 0;
            return true;
        }
        return false;
    }

    // this member's conditions for a new tile and its blocks, read once a frame
    static (string why, List<GroundFixBlock> blocks) MeNow(World server, Entity player, BasePlanRecord rec)
    {
        if (_me.TryGetValue(Me, out var v) && v.frame == Time.frameCount) return (v.why, v.blocks);
        bool inBase = AIBasePlanPlace.InMain(AIBody.TileOf(AIBody.Pos(server, player)));
        string why = AIFarmGroundFix.MemberWhy(AIBasePlan.GroundOn, inBase, Shovel(server, player, out _, out _), rec?.Grounds);
        var blocks = why == "" ? BlocksOf(server, player, true) : new List<GroundFixBlock>();
        _me[Me] = (Time.frameCount, why, blocks);
        return (why, blocks);
    }

    // ---- the plan view, the hoe step

    /// <summary>AIFarm.PlanTake: ft.Fix — a fix tile whose ground is not its target yet (no crop seen on it); ft.FixDo — this member can do it now.</summary>
    internal static void Mark(World server, Entity player, BasePlanFarm farm, int2 t, AITileReader tr, ref FarmPlanTile ft)
    {
        ft.Fix = false; ft.FixDo = false;
        if (!_todo.TryGetValue(Me, out var seen) || seen.frame != Time.frameCount) _todo[Me] = (Time.frameCount, Time.realtimeSinceStartup, 0);   // a new plan read counts from 0
        try
        {
            if (farm == null || farm.Fixes.Count == 0 || ft.Crop) return;
            int i = farm.Fixes.FindIndex(f => f.X == t.x && f.Y == t.y);
            if (i < 0) return;
            var top = tr.Top(t);
            bool ground = top.tileType == TileType.ground || top.tileType == TileType.dugUpGround || top.tileType == TileType.wateredGround;
            if (ground && ((Tileset)top.tileset).ToString() == farm.Fixes[i].To) return;
            ft.Fix = true;
            var rec = AIBasePlan.WidenRecord();
            var me = MeNow(server, player, rec);
            ft.FixDo = AIFarmGroundFix.Doable(new GroundFixCell(t.x, t.y, farm.Fixes[i].To), me.why, me.blocks, Book(rec), AIBasePlan.Unix);
            // in view: the tile itself too (crop, near water, something on it …) — the one place 'can I do it now' is decided; Offer reads it
            if (ft.FixDo && ft.InView && AIFarmGroundFix.TileWhy(Read(server, player, tr, t), farm.Fixes[i].To) != "") ft.FixDo = false;
            if (ft.FixDo && Book(rec).StoppedBy(Me, t.x, t.y, AIBasePlan.Unix)) ft.FixDo = false;   // the host stopped me at this tile lately (HostStopSeconds)
            if (ft.FixDo) { var c = _todo[Me]; _todo[Me] = (c.frame, Time.realtimeSinceStartup, c.n + 1); }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("groundfix: the fix tile read failed (not a fix tile now)", e); ft.Fix = false; ft.FixDo = false; }
    }

    /// <summary>The hoe mode line's part: "(바닥 고르기 n칸 포함)" — n the last plan read's FixDo tiles (its frame's count: the plan view's
    /// GroundTodo; the mode line is made before this decision's plan view); "" none.</summary>
    internal static string HoeText() => _todo.TryGetValue(Me, out var c) && Time.realtimeSinceStartup - c.at < 5f && c.n > 0 ? $"(바닥 고르기 {c.n}칸 포함)" : "";

    /// <summary>AIFarm's hoe step with no tile to till and none to walk to: the ground fix's option — c the skill (or the take of its block
    /// out of a counted chest), or c null and walkTo the nearest doable fix tile out of view (AIFarm walks there). False: none.</summary>
    internal static bool Offer(World server, Entity player, AIObservation o, FarmPlanView plan, string curKey, out AICandidate c, out int2 walkTo)
    {
        c = null; walkTo = default;
        try
        {
            if (plan == null || plan.Hoe.Count > 0 || plan.RoomOut.Count > 0 || plan.GroundTodo == 0) return false;
            var rec = AIBasePlan.WidenRecord();
            var farm = rec?.Farm;
            if (farm == null) return false;
            var book = Book(rec); long unix = AIBasePlan.Unix;
            var blocks = MeNow(server, player, rec).blocks;
            foreach (var f in farm.Fixes)   // bed order; GroundHere: the tiles Mark found this member can do now (the tile read too)
            {
                if (!plan.GroundHere.Contains((f.X, f.Y))) continue;
                var t = new int2(f.X, f.Y);
                // a block of the target in my bag: the fix now; else the take of one out of a counted chest
                if (!blocks.Exists(b => !b.InChest && b.N > 0 && b.Tileset == f.To))
                {
                    var order = AIFarmGroundFix.TakeOrder(blocks, f.To);
                    if (order.Count == 0 || !Enum.TryParse(order[0].Name, out ObjectID want)) continue;
                    if (!AIBody.BagHasRoomFor(server, player, want))
                    {
                        book.Ban(f.X, f.Y, unix);
                        if (book.SayOnce($"bagfull|{want}")) Note($"바닥 고르기: 가방이 꽉 차 {order[0].Name}을(를) 꺼내지 못함(칸 ({f.X},{f.Y}) 등)");
                        continue;
                    }
                    var takes = AIBase.ItemTakeCandidates(server, player, o, curKey, id => id == want, 1, $"밭 바닥 고르기 ({f.X},{f.Y})에 쓸 {order[0].Name}이 기지 상자에 있음", true, AIFarmSeedFetch.CountedReachable);
                    if (takes.Count == 0) { book.Ban(f.X, f.Y, unix); continue; }   // no take now (no route, the chest not seen …): left 3 min, out of GroundTodo
                    c = takes[0]; c.itemCount = 1;
                    c.life = AIFarmGroundFix.TakeLife(order[0].Name, AIGoals.GoalRevision);   // kept among the choices, not only in the bag menu
                    c.desc = AIFarmGroundFix.TakeWords(order[0].Name, c.kind == "take") + c.desc;
                    return true;
                }
                c = new AICandidate { kind = "groundfix", key = $"groundfix:{f.X},{f.Y}", tile = t, desc = $"밭 바닥 고르기 — ({f.X},{f.Y}) {f.Was}→{f.To}" };
                return true;
            }
            if (plan.GroundOut.Count == 0) return false;
            float nd = float.MaxValue;
            foreach (var g in plan.GroundOut) { float d = math.distance(o.pos.xz, new float2(g.x, g.y)); if (d < nd) { nd = d; walkTo = new int2(g.x, g.y); } }
            return true;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("groundfix: the hoe step's option failed (none offered)", e); c = null; return false; }
    }

    /// <summary>AIActions' "groundfix": the skill of the candidate's tile.</summary>
    internal static AISkill Make(AICandidate c) => new GroundFixSkill(c.tile, false);

    // ---- the pits left (4A)

    /// <summary>AIBrain.Tick, right after AIBaseWidenRun.Owns: true — this member's ground fix skill runs (or was started now).</summary>
    public static bool Owns(World server, Entity player, float now)
    {
        try
        {
            var cur = AIBody.Current;
            bool running = cur != null && cur.Status == SkillStatus.Running, mine = running && cur is GroundFixSkill;
            var rec = AIBasePlan.MoveRecordAny();
            var em = server.EntityManager;
            int hp = em.Exists(player) && em.HasComponent<HealthCD>(player) ? em.GetComponentData<HealthCD>(player).health : 1;
            float3 pos = AIBody.Pos(server, player);
            var m = new GroundFixMember
            {
                Name = Me, InBase = AIBasePlanPlace.InMain(AIBody.TileOf(pos)), Down = hp <= 0, Combat = AIBrain.InCombatNow || AIBrain.CombatModeOn,
                Danger = AIBaseTidyRun.Danger(server, player, now), Host = AIBaseWidenRun.HostWork(), HostFarm = AIBrain.Goal != null && AIBrain.Goal.kind == GoalKind.Farm, Busy = running && !mine, Running = mine,
                X = pos.x, Y = pos.z,
            };
            m.OffFor = _watch.Seen(Me, mine, now);
            long unix = AIBasePlan.Unix;
            var book = rec == null ? null : Book(rec);
            // the rows a member may take now: open, not left out on the tile (a new tile's 3 min) — every member's look and Turn read the same
            var rows = rec == null ? new List<BasePlanGround>() : rec.Grounds.FindAll(g => !book.Out(g.X, g.Y, unix));
            var open = AIFarmGroundFix.OpenRow(rows);
            bool lava = false;
            if (open != null || mine)
            {
                m.Pick = AIBaseWidenRun.PickNow(server, player, now) > 20;
                lava = open != null && LavaAt(new AITileReader(server), new int2(open.X, open.Y));
                m.BagBlock = BlocksOf(server, player, false).Exists(b => !lava || Enum.TryParse(b.Name, out ObjectID bid) && AIFillCrossGame.CanGoOnLava(bid));   // a block for that pit's kind
                m.Off = open != null && (book.StoppedBy(Me, open.X, open.Y, unix) || book.MemberOut(Me, open.X, open.Y, unix));   // the host stopped me there lately, or my fill of it failed lately
            }
            _self[Me] = (now, m);
            if (mine)
            {
                if (!AIFarmGroundFix.LetGo(m)) return true;
                Log($"{Me} let go ({(m.Down ? "down" : m.Combat ? "combat" : m.Danger ? "danger" : "host work")}) — the row kept");
                AIBody.Stop(server, player, now, "밭 바닥 고르기 잠시 멈춤 — 끝나면 이어 감");
                return false;
            }
            if (open == null || running) return false;
            if (_nextLook.TryGetValue(Me, out float at) && now < at) return false;
            _nextLook[Me] = now + LookSeconds;
            var members = Members(now);
            var row = AIFarmGroundFix.Turn(rows, Me, members, 0, unix);
            if (row == null)
            {
                bool anyBlock = members.Exists(x => x.BagBlock && x.InWorld && x.InBase);
                if (!anyBlock && open.State == AIFarmGroundFix.Pit && !book.NoBlockWaits(unix) && book.NoBlock(unix)) AIBaseTidyRun.Tell(lava ? AIFarmGroundFix.LavaNoBlockText(open.X, open.Y) : AIFarmGroundFix.NoBlockText());
                else if (anyBlock) book.BlocksSeen();
                return false;
            }
            var s = new GroundFixSkill(new int2(row.X, row.Y), true);
            AIBody.StartSkill(server, player, s, now);
            if (AIBody.Current == s && s.Status == SkillStatus.Running) { Log($"{Me} takes the pit ({row.X},{row.Y}) {row.State}"); return true; }
            if (s.Status != SkillStatus.Failed) { Log($"{Me} ({row.X},{row.Y}): {s.Reason} — closed at the first look"); return false; }   // done or water: the row closed, no failure
            // this member leaves it (longer each time the same why); others may take it. The skill's Cleanup notes the failure on a kept row
            // first — then its seconds left are read, else it is noted here
            long secs = book.MemberLeft(Me, row.X, row.Y, unix);
            if (secs == 0) secs = book.MemberFailed(Me, row.X, row.Y, unix, s.Reason);
            Log($"{Me} could not start the fill of ({row.X},{row.Y}): {s.Reason} — not mine for {secs} s");
            if (book.SayOnce($"nofill|{row.X}|{row.Y}|{AIFarmGroundFix.WhyKey(s.Reason)}")) Note($"바닥 고르기 구덩이 ({row.X},{row.Y}): {s.Reason}");
            return false;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("groundfix: hook failed (the brain goes on)", e); return false; }
    }

    // the members as the pit fill sees them: each one's own look of the last 3 s (older: busy)
    static List<GroundFixMember> Members(float now)
    {
        var l = new List<GroundFixMember>();
        foreach (var a in AIAgent.All)
        {
            if (!AIPlayerSpikeMod.IsJoined(a)) { l.Add(new GroundFixMember { Name = a.Name, InWorld = false }); continue; }
            if (_self.TryGetValue(a.Name, out var s) && now - s.at <= SelfFresh) l.Add(s.m);
            else l.Add(new GroundFixMember { Name = a.Name, Busy = true, Running = true });
        }
        return l;
    }

    /// <summary>'/ai baseplan groundpit x y tileset' (testcmds.on): a grounds row on a tile that is a pit now — state pit, was the pit's tileset
    /// as read (else Dirt), to, no owner, the unix now — for the pit fill to take. "" written; else why not (not a pit, an open row already,
    /// a tileset not known).</summary>
    internal static string TestPit(World server, BasePlanRecord rec, int x, int y, string to, long unix)
    {
        if (rec == null) return "기지 설계 기록 없음";
        if (!Enum.TryParse(to ?? "", out Tileset toSet) || !Enum.IsDefined(typeof(Tileset), toSet)) return $"모르는 바닥 '{to}'";
        var open = AIFarmGroundFix.OpenRow(rec.Grounds);
        if (open != null) return $"이미 열린 구덩이 기록이 있음 ({open.X},{open.Y}) {open.State}";
        var top = new AITileReader(server).Top(new int2(x, y));
        if (top.tileType != TileType.pit) return $"({x},{y})는 pit이 아님({top.tileType})";
        string was = ((Tileset)top.tileset).ToString();
        rec.Grounds.Add(AIFarmGroundFix.NewPit(x, y, string.IsNullOrEmpty(was) ? "Dirt" : was, "", unix, to));
        return "";
    }

    /// <summary>AIBody's '/ai stop': this member's hold on its row let go (the row stays open for any member).</summary>
    public static void HostStop()
    {
        try
        {
            var rec = AIBasePlan.MoveRecordAny();
            var row = rec == null ? null : AIFarmGroundFix.OpenRow(rec.Grounds);
            if (!AIFarmGroundFix.Release(row, Me)) return;
            Book(rec).HostStopped(Me, row.X, row.Y, AIBasePlan.Unix);   // not taken by this member again for HostStopSeconds (another member may)
            AIBasePlan.WidenChanged($"GROUNDFIX ({row.X},{row.Y}): {Me} let go by the host (/ai stop) — the row stays open, not this member's for {AIFarmGroundFix.HostStopSeconds} s");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("groundfix: stop failed", e); }
    }

    /// <summary>The plant step's seed ground words: the farm plan's fix tiles still to turn to one of these grounds (0 with the ground fix
    /// off). Words only — the plan view's seed count is not read or changed.</summary>
    internal static int FixesLeftTo(IList<string> grounds)
    {
        try
        {
            if (grounds == null || !AIBasePlan.GroundOn) return 0;
            int n = 0;
            foreach (var f in AIBasePlan.FixesLeft(AIBasePlan.WidenRecord())) if (grounds.Contains(f.To)) n++;
            return n;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("groundfix: the fix tiles left unread", e); return 0; }
    }

    /// <summary>A line for the farm report, said once there (a pit with water, a block not taken, a pit not filled).</summary>
    internal static void Note(string line) { if (!string.IsNullOrEmpty(line)) { _notes.Add(line); Log(line); } }

    /// <summary>The notes not said yet (water, a block not taken, a pit not filled), taken: the report says them once.</summary>
    internal static List<string> TakeNotes()
    {
        var n = new List<string>(_notes);
        _notes.Clear();
        return n;
    }

    /// <summary>The farm report's ground fix part (" · …" after the plan's line; "" none): the fix tiles left, the crops cut for blocks, a
    /// the notes (TakeNotes; null none).</summary>
    internal static string ReportPart(BasePlanRecord rec, List<string> notes)
    {
        try
        {
            if (rec?.Farm == null) return "";
            var left = AIBasePlan.FixesLeft(rec);
            var targets = new List<string>();
            foreach (var f in left) if (!targets.Contains(f.To)) targets.Add(f.To);
            var cut = new List<string>();
            foreach (var c in rec.Farm.Crops) if (c.Short > 0 && c.Blocks >= 0) cut.Add(c.Need != "" ? c.Need : $"{c.Seed} {c.Short}칸");   // the judgement's words (an older record: the tiles short)
            string line = AIFarmGroundFix.ReportLine(AIBasePlan.GroundOn ? left.Count : 0, targets, cut, notes ?? new List<string>());
            return line == "" ? "" : " · " + line;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("groundfix: the report part failed", e); return ""; }
    }
}

/// <summary>One fix tile (or one pit left, fillOnly): the row, the walk, the shovel, the fill, the put back, a wall mined.</summary>
public partial class GroundFixSkill : AISkill
{
    enum Ph { Walk, Dig, Fill, Mine }
    const float WalkSeconds = 60f, Hold = 0.12f, Gap = 0.55f, TouchEvery = 1f;
    readonly int2 _t; readonly bool _fillOnly;
    string _to = "", _was = "";
    bool _written, _putBack;
    IReadOnlyList<int2> _wayChecked;   // the planned way last read (a new one: read again)
    Ph _ph, _after;
    int2 _stand;
    readonly AINavigator _nav = new AINavigator(); bool _navOn;
    float _walkAt, _touchAt, _pressAt = -1f, _placeAt;
    GroundFixDig _dig; int _shovelSlot = -1;
    PlaceSkill _place; MineSkill _mine;
    readonly List<ObjectID> _fills = new List<ObjectID>(); int _fillTry;
    string Me => AIAgent.Cur?.Name ?? "";

    public GroundFixSkill(int2 tile, bool fillOnly)
    {
        _t = tile; _fillOnly = fillOnly;
        Name = fillOnly ? "밭 구덩이 메우기" : "밭 바닥 고르기";
        Key = (fillOnly ? "groundfill:" : "groundfix:") + $"{tile.x},{tile.y}";
    }

    BasePlanRecord Rec => _fillOnly ? AIBasePlan.MoveRecordAny() : AIBasePlan.WidenRecord();
    BasePlanGround Row { get { var r = Rec; return r?.Grounds.Find(g => g.X == _t.x && g.Y == _t.y && AIFarmGroundFix.IsOpen(g)); } }
    GroundFixBook Book => AIFarmGroundFixRun.Book(Rec);
    void Saved(string what) => AIBasePlan.WidenChanged($"GROUNDFIX ({_t.x},{_t.y}) {Me}: {what}");
    bool Fail(string why) { Status = SkillStatus.Failed; Reason = why; return false; }

    void Subs(World server)
    {
        if (_place != null) { _place.Status = SkillStatus.Cancelled; _place.Cleanup(server); _place = null; }
        if (_mine != null) { _mine.Status = SkillStatus.Cancelled; _mine.Cleanup(server); _mine = null; }
        if (_navOn) { _nav.Dispose(server); _navOn = false; }
    }

    // a stand beside the tile: a 4-next tile one can stand on, the nearest
    bool StandFor(World server, Entity player, AITileReader tr, float3 pos)
    {
        float best = float.MaxValue; bool ok = false;
        var shut = AIEdge.ShutDoorsNear(server, _t, 8);
        HashSet<int2> blocked; try { blocked = AIObjects.BlockedInView(server, player, out _); } catch { blocked = null; }
        foreach (var dv in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
        {
            var n = _t + dv;
            if (!AIEdge.StandOk(tr, n, blocked, shut)) continue;
            float d = math.distance(pos.xz, (float2)n);
            if (d < best) { best = d; _stand = n; ok = true; }
        }
        return ok;
    }

    public override bool Start(World server, Entity player, float now)
    {
        var rec = Rec; var tr = new AITileReader(server); long unix = AIBasePlan.Unix;
        var pos = AIBody.Pos(server, player);
        _touchAt = now;
        if (rec == null) return Fail("기지 설계 기록 없음");
        if (_fillOnly)
        {
            var row = Row;
            if (row == null || !AIFarmGroundFix.Mine(row, Me)) return Fail("맡은 구덩이 없음");
            _to = row.To; _was = row.Was; _written = true;
            var look = AIFarmGroundFix.Look(AIFarmGroundFixRun.Read(server, player, tr, _t));
            if (!Settle(server, player, look, out string why)) return Fail(why);
            if (Status != SkillStatus.Running) return false;
        }
        else
        {
            var fix = rec.Farm?.Fixes.Find(f => f.X == _t.x && f.Y == _t.y);
            if (fix == null || string.IsNullOrEmpty(fix.Value.To)) return Fail("바닥 고르기 칸이 아님");
            _to = fix.Value.To;
            bool shovel = AIFarmGroundFixRun.Shovel(server, player, out ObjectID shovelId, out int damage);
            string why = AIFarmGroundFix.MemberWhy(AIBasePlan.GroundOn, AIBasePlanPlace.InMain(AIBody.TileOf(pos)), shovel, rec.Grounds);
            if (why != "") return Fail(why);
            var read = AIFarmGroundFixRun.Read(server, player, tr, _t);
            why = AIFarmGroundFix.TileWhy(read, _to);
            if (why != "") { if (read.Player || read.Thing) Book.Ban(_t.x, _t.y, unix); return Fail($"({_t.x},{_t.y}) {why}"); }
            if (AIFarmGroundFix.TakeOrder(AIFarmGroundFixRun.BlocksOf(server, player, false), _to).Count == 0) return Fail($"가방에 {_to} 블록 없음");
            _shovelSlot = AICraft.HotbarSlotFor(server, player, shovelId, out string swap);
            if (!string.IsNullOrEmpty(swap)) Facts.Add(swap);
            if (_shovelSlot < 0) return Fail("삽을 손 칸으로 옮길 자리가 없음");
            _was = read.Ground;
            _dig = new GroundFixDig(AIFarmGroundFix.Expected(_was, damage));
            _after = Ph.Dig;
        }
        if (!StandFor(server, player, tr, pos)) { if (!_fillOnly) Book.Ban(_t.x, _t.y, unix); return Fail("설 칸 없음"); }
        if (!_fillOnly)
        {
            rec.Grounds.Add(AIFarmGroundFix.NewPit(_t.x, _t.y, _was, Me, unix, _to));   // written before the first press
            _written = true;
            Saved($"pit row {_was}→{_to} (presses {_dig.Expected}+{AIFarmGroundFix.PressSlack})");
        }
        _ph = Ph.Walk; _walkAt = now;
        _nav.Start(server, player, _stand, 0.45f, now); _navOn = true;
        Facts.Add($"({_t.x},{_t.y}) {_was}→{_to} stand ({_stand.x},{_stand.y})");
        return true;
    }

    // what the tile read says: done / water — the row closed, the skill done; a wall — mined (no pickaxe: the row wall, failed); a pit — filled
    // done: how — "" the first look found it filled (by someone, before this run), else the words of what this run did (filled, a wall mined)
    bool Settle(World server, Entity player, AIFarmGroundFix.Step look, out string why, string how = "")
    {
        why = "";
        var row = Row; var tr = new AITileReader(server);
        switch (look)
        {
            case AIFarmGroundFix.Step.Done:
            {
                var read = AIFarmGroundFixRun.Read(server, player, tr, _t);
                bool misfit = AIFarmGroundFix.Filled(row, read.Ground, _to, Book);
                if (!AIFarm.IsDug(tr, _t)) AIFarmPlotBook.ForgetFilled(_t);   // the filled tile leaves the field now, so the plan view counts it as the hoe's room
                ActGround(server, player, read.Ground);   // the interaction record: the ground turned (AIFarm.Acts.cs)
                Saved($"done now {read.Ground}{(misfit ? $" (not {_to}: left out until the next judgement)" : "")}");
                Status = SkillStatus.Done; Reason = how == "" ? "이미 메워짐" : misfit ? $"{how} — 바닥 {read.Ground}({_to} 아님)" : how; return true;
            }
            case AIFarmGroundFix.Step.Water:
            {
                var wt = tr.Top(_t);
                AIFarmGroundFixRun.Note(AIFarmGroundFix.CloseWater(row, $"{wt.tileType}/{wt.tileset}", Book));
                Saved("water — not filled, closed");
                Status = SkillStatus.Done; Reason = "물이 참 — 메우지 않음"; return true;
            }
            case AIFarmGroundFix.Step.Wall:
            {
                if (!AIFarmGroundFix.WallStood(row, AIBaseWidenRun.PickNow(server, player, Time.realtimeSinceStartup) > 20))
                { Saved("a wall — no pickaxe, the row set to wall"); why = "벽이 섬 — 곡괭이 없음"; return false; }
                _after = Ph.Mine; return true;
            }
            default:
                FillsFrom(server, player);
                if (_fills.Count == 0) { why = LavaNow(server) ? "용암 구덩이 — 용암을 받는 블록이 가방에 없음" : "메울 블록이 가방에 없음"; return false; }
                _after = Ph.Fill; return true;
        }
    }

    // the blocks to fill with: the pit fill's order (my bag; to → was → any); after a failure the put back (Core PutBack). A lava pit: only
    // the blocks the game lets on lava
    void FillsFrom(World server, Entity player)
    {
        _fills.Clear(); _fillTry = 0;
        var bag = AIFarmGroundFixRun.BlocksOf(server, player, false);
        if (!_putBack)
        {
            foreach (var b in AIFarmGroundFix.FillOrder(bag, _to, _was)) if (Enum.TryParse(b.Name, out ObjectID id) && !_fills.Contains(id)) _fills.Add(id);
            if (!_fillOnly && _fills.Count > 0)   // a new tile: the target block first, as taken (TakeOrder)
            {
                var take = AIFarmGroundFix.TakeOrder(bag, _to);
                if (take.Count > 0 && Enum.TryParse(take[0].Name, out ObjectID t0)) { _fills.Remove(t0); _fills.Insert(0, t0); }
            }
        }
        else
        {
            bool haveTo = bag.Exists(b => b.Tileset == _to), haveWas = bag.Exists(b => b.Tileset == _was);
            foreach (var ts in AIFarmGroundFix.PutBack(_to, _was, haveTo, haveWas))
            {
                var b = bag.Find(x => x.Tileset == ts && x.Ground);
                if (b.Name == null) b = bag.Find(x => x.Tileset == ts);
                if (b.Name != null && Enum.TryParse(b.Name, out ObjectID id)) _fills.Add(id);
            }
        }
        if (LavaNow(server)) _fills.RemoveAll(id => !AIFillCrossGame.CanGoOnLava(id));
    }

    bool LavaNow(World server) => AIFarmGroundFixRun.LavaAt(new AITileReader(server), _t);

    public override BodyInput Tick(World server, Entity player, float now)
    {
        var row = Row; long unix = AIBasePlan.Unix;
        if (_written && !AIFarmGroundFix.Mine(row, Me)) { Subs(server); _written = false; return Finish(SkillStatus.Cancelled, "다른 멤버가 맡음"); }
        if (now >= _touchAt) { _touchAt = now + TouchEvery; AIFarmGroundFix.Touch(row, Me, unix); }
        var tr = new AITileReader(server);
        var me = AIBody.Pos(server, player);
        switch (_ph)
        {
            case Ph.Walk:
            {
                bool there = math.distance(me.xz, new float2(_stand.x, _stand.y)) <= 0.6f;
                NavStatus ns = NavStatus.Moving; float2 mv = default;
                if (!there) { ns = _nav.Tick(server, player, now, out mv); there = ns == NavStatus.Arrived; }
                if (there) { if (_navOn) { _nav.Dispose(server); _navOn = false; } _ph = _after; return BodyInput.Idle; }
                // the walk stays in the base (the main base or a farm zone of the record): a planned way through a tile outside is not walked
                // (the tile left: a new tile 3 min, a pit left by this member at the stop, its report line once); a way planned again is read again
                var way = _navOn ? _nav.PathTiles : null;
                if (way != null && !ReferenceEquals(way, _wayChecked))
                {
                    _wayChecked = way;
                    var rec = Rec;
                    foreach (var p in way)
                    {
                        if (AIBasePlan.InBaseOrFarm(rec, p)) continue;
                        Subs(server);
                        string text = $"({_t.x},{_t.y})까지 가는 길이 기지 밖 ({p.x},{p.y})을(를) 지남 — 가지 않음";
                        if (!_fillOnly) Book.Ban(_t.x, _t.y, unix);
                        else if (Book.SayOnce($"way|{_t.x}|{_t.y}")) AIFarmGroundFixRun.Note("바닥 고르기 구덩이 " + text);
                        return Finish(SkillStatus.Failed, text);
                    }
                }
                if (ns == NavStatus.Failed || now - _walkAt > WalkSeconds)
                {
                    Subs(server);
                    if (!_fillOnly) Book.Ban(_t.x, _t.y, unix);
                    return Finish(SkillStatus.Failed, ns == NavStatus.Failed ? _nav.FailWords(this, "설 칸까지 못 감: ") : "설 칸까지 못 감: 60초 안에 못 감");
                }
                float2 dir = AIBody.DirTo(me, new float2(_stand.x, _stand.y));
                var sm = AIDoorPass.SkillMove(mv.x, mv.y, () => AIEdge.DirectStepOk(server, me, dir), dir.x, dir.y);
                return new BodyInput { move = new float2(sm.x, sm.y) };
            }
            case Ph.Dig:
            {
                var read = AIFarmGroundFixRun.Read(server, player, tr, _t);
                if (read.Pit || read.Water)
                {
                    Saved($"dug ({_dig.Presses} presses)");
                    if (!Settle(server, player, AIFarmGroundFix.Look(read), out string sw)) return Finish(SkillStatus.Failed, sw);
                    if (Status != SkillStatus.Running) return Finish(Status, Reason);
                    _ph = _after; return BodyInput.Idle;
                }
                _dig.Tick(now);
                if (_pressAt < 0f || now - _pressAt >= Gap)
                {
                    string cut = _pressAt < 0f ? null : _dig.Cut(now);
                    if (cut != null)
                    {
                        bool skip = Book.Cut(_t.x, _t.y, unix);
                        return Finish(SkillStatus.Failed, $"({_t.x},{_t.y}) {cut} — {(skip ? "이 칸은 건너뜀(땅이 단단함·도구 부족)" : "3분 뒤 다시")}");
                    }
                    bool inBag = AIFarmGroundFix.TakeOrder(AIFarmGroundFixRun.BlocksOf(server, player, false), _to).Count > 0;
                    string why = AIFarmGroundFix.PressWhy(row, Me, read, _to, inBag);
                    if (why != "") { if (read.Player || read.Thing) Book.Ban(_t.x, _t.y, unix); return Finish(SkillStatus.Failed, $"({_t.x},{_t.y}) {why}"); }
                    _pressAt = now; _dig.Pressed(now);
                }
                var aim = new float2(_t.x, _t.y);
                return new BodyInput { slot = _shovelSlot, face = AIBody.DirTo(me, aim), aim = true, hasPoint = true, point = aim, secondary = now - _pressAt < Hold };
            }
            case Ph.Fill:
            {
                if (_place == null)
                {
                    var look = AIFarmGroundFix.BeforeFill(AIFarmGroundFixRun.Read(server, player, tr, _t));
                    if (look != AIFarmGroundFix.Step.Fill && look != AIFarmGroundFix.Step.Refuse)
                    {
                        if (!Settle(server, player, look, out string sw)) return Finish(SkillStatus.Failed, sw);
                        if (Status != SkillStatus.Running) return Finish(Status, Reason);
                        _ph = _after; return BodyInput.Idle;
                    }
                    if (look == AIFarmGroundFix.Step.Refuse || _fillTry >= _fills.Count) return Stopped();   // a water / pit top over ground or a bridge, or no block left
                    var item = _fills[_fillTry++];
                    _place = new PlaceSkill(item, _t, false, _stand) { FillMode = true, GroundFix = true, Key = $"groundfix-place:{_t.x},{_t.y}", StartTime = now, StartPos = me };
                    _placeAt = now;
                    if (!_place.Start(server, player, now)) { Facts.Add($"fill {item}: {_place.Reason}"); _place = null; return Failed(server, player); }
                    return BodyInput.Idle;
                }
                var bi = _place.Tick(server, player, now);
                if (_place.Status == SkillStatus.Running && now - _placeAt <= AIFarmGroundFix.FillSeconds) return bi;
                bool water = _place.WaterStop; string why2 = _place.Reason;
                Subs(server);
                var read = AIFarmGroundFixRun.Read(server, player, tr, _t);
                if (water) { Settle(server, player, AIFarmGroundFix.Step.Water, out _); return Finish(Status, Reason); }
                var after = AIFarmGroundFix.AfterFill(read, _to, AIFarmGroundFix.FillSeconds + 1f);
                if (after == AIFarmGroundFix.After.Done || after == AIFarmGroundFix.After.Misfit) { Settle(server, player, AIFarmGroundFix.Step.Done, out _, $"({_t.x},{_t.y})을(를) {_to}(으)로 메움"); return Finish(Status, Reason); }
                if (after == AIFarmGroundFix.After.WallStood)
                {
                    if (!Settle(server, player, AIFarmGroundFix.Step.Wall, out string ww)) return Finish(SkillStatus.Failed, ww);
                    _ph = _after; return BodyInput.Idle;
                }
                Facts.Add($"fill failed: {why2}");
                return Failed(server, player);
            }
            default:
            {
                if (_mine == null)
                {
                    _mine = new MineSkill(_t, false) { StartTime = now, StartPos = me };
                    if (!_mine.Start(server, player, now)) { string why = _mine.Reason; _mine = null; Saved("a wall — not mined: " + why); AIFarmGroundFix.WallStood(row, false); return Finish(SkillStatus.Failed, "벽을 캐지 못함: " + why); }
                    return BodyInput.Idle;
                }
                var bi = _mine.Tick(server, player, now);
                if (_mine.Status == SkillStatus.Running) return bi;
                _mine.Cleanup(server); _mine = null;
                var look = AIFarmGroundFix.Look(AIFarmGroundFixRun.Read(server, player, tr, _t));
                if (look == AIFarmGroundFix.Step.Wall) { AIFarmGroundFix.WallStood(row, false); Saved("the wall still there — the row set to wall"); return Finish(SkillStatus.Failed, "벽이 남음"); }
                if (look == AIFarmGroundFix.Step.Done) { Settle(server, player, look, out _, $"({_t.x},{_t.y}) 벽을 캐 땅이 됨"); return Finish(Status, Reason); }
                if (!Settle(server, player, look, out string mw)) return Finish(SkillStatus.Failed, mw);
                if (Status != SkillStatus.Running) return Finish(Status, Reason);
                _ph = _after; return BodyInput.Idle;
            }
        }
    }

    // a fill failed: the next block of the list, then (once) the put back; none — Stopped
    BodyInput Failed(World server, Entity player)
    {
        if (_fillTry < _fills.Count) return BodyInput.Idle;
        if (!_putBack) { _putBack = true; FillsFrom(server, player); if (_fills.Count > 0) { Saved("fill failed — put back"); return BodyInput.Idle; } }
        return Stopped();
    }

    // nothing filled the pit: the fix stops, the row stays open (another member or the next join fills it first) and is left out
    // for this member (FillBanSeconds, longer for the same why; others may take it); the chat line and the report's line once
    BodyInput Stopped()
    {
        Saved("not filled — the row stays open");
        var book = Book;
        if (book.SayOnce($"stop|{_t.x}|{_t.y}")) { AIBaseTidyRun.Tell(AIFarmGroundFix.StopText(_t.x, _t.y)); AIFarmGroundFixRun.Note(AIFarmGroundFix.StopText(_t.x, _t.y)); }
        return Finish(SkillStatus.Failed, "구덩이를 메우지 못함");
    }

    // the row of this tile by the tile now (whoever holds it): a pit, water or a wall — kept (a failed run: this member leaves it); ground — the
    // dig not through or the pit filled: removed
    public override void Cleanup(World server)
    {
        Subs(server);
        try
        {
            var row = Row;
            if (!_written || row == null) return;
            var tr = new AITileReader(server);
            var top = tr.Top(_t);
            bool loaded = tr.Loaded(_t, out bool bare) && !bare;   // not read: the default tile — not taken as ground
            bool ground = loaded && (top.tileType == TileType.ground || top.tileType == TileType.dugUpGround || top.tileType == TileType.wateredGround) && !tr.HasWall(_t, out _, out _, out _);
            bool open = !ground;   // a pit, water, a wall or not read: the row kept
            if (AIFarmGroundFix.OnCancel(true, open) == AIFarmGroundFix.Cancel.Remove)
            {
                Rec?.Grounds.Remove(row);
                Saved("ended on ground — the row removed");
            }
            else if (Status == SkillStatus.Failed) Book.MemberFailed(Me, _t.x, _t.y, AIBasePlan.Unix, Reason);   // this member leaves it; others may take it
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("groundfix: cleanup failed", e); }
    }

    public override string Progress(World server, Entity player) => $"({_t.x},{_t.y}) {_ph}{(_dig != null ? $" 누름 {_dig.Presses}/{_dig.Limit}" : "")}";
}
