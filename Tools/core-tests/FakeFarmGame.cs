using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Mathematics;
using Random = System.Random;

// farmflow C1 (2026-11-15, work/2026-11/2026-11-14-밭일구기멈춤/farmrange-design-34.md 6.2, farmflow-c1-impl.md): a small
// game for the farm skill's flow (Core AIFarmFlow), so FarmFlowTests run the very Step that FarmSkill.Tick runs.
// - time: frames (fps, optionally uneven) and server ticks (TickRate) apart; a frame's input reaches the server tick after
//   it plus InputDelay ticks; a Lost tick has no buttons.
// - the game's rules, copied from the decompile on their own (NOT the mod's AIFarmRange.PredictHoe: a prediction is not
//   checked by itself):
//   - the start of a press: PlacementHandler.FindPlaceablePositionFromMouseOrJoystick 207-225 — aim - (k-1)/2, clamped to
//     the box around body - (k-1)/2 of size k + GetMaxReachDistance (1.5), rounded (to even);
//   - the hoe: HoeSlot.Dig 65-160 — no target -> no press (canPlaceObject false, no cooldown); the one action of the area
//     by the loop over its targets (HARVEST > DIG_UP > HOE > FLATTEN), then per target: HOE ground -> dug; HARVEST a ripe
//     plant -> gone; DIG_UP a plant -> destroyed, a floor tile -> dug up; FLATTEN dug / watered -> ground. A target per
//     tile (PlacementHandlerDigging 60-255): a plant (not a RootPlant: 151 leaves it out, its dug ground is the target),
//     else the top tile when it is ground, dug, watered, floor, rail or ground slime. Cooldown 0.4 s (Dig 71).
//   - the water can: WaterCanSlot 90-107 — dug tiles of the area watered; cooldown 0.35 s.
//   - a swing (an assumption, not the decompile's numbers: EquipmentSlot's hit box needs prefab sizes): along the facing
//     0..HitBoxLength, HitBoxSide to the side, the crop nearest body + 0.95 * face hit, its health down by SwingDamage;
//     at 0 it is gone (a RootPlant harvested by hits, PlayerController.OnHarvest). Cooldown SwingCooldown. A swing that
//     took another crop than the aimed one (under the body or beside it) is counted (HitOtherCrop), and a swing made
//     with a crop under the body (SwingsOnCrop: a hit's walk may stop on a crop tile once the target is in reach).
// - the navigator: walks to the stand at Speed tiles/s and arrives within its tolerance (0.45, a hit 0.25), unless the
//   scene says it fails (NavFail) or stops elsewhere (ArriveAt after ArriveFrames frames).
// - the game side of FarmSkill (IFarmGame) as FarmSkill answers it: Satisfied per act, the stand (FarmSkill's StandFor
//   rule through AIFarmApproach.StandOk), the press's area read before (BeginRange) and after (SettleRange: changes,
//   work counted once, a harm stops the run), the hold-back by the mod's AIFarmRange.HoeHarm on the formula's area, the
//   hit's crop health and its 3x3 (NoteHit / SettleHit by AIFarmRange.Diff / HitHarm), the run's sets, the seeder's area
//   (SeederPlanted), the harvest limit and TileStale as a scene sets them. It writes the mod's log phrases (done after,
//   given up after, FARM HOLD, FARM WARNING, walk to) and a trace of every call (for a failing scene's message).
//   Mod functions it uses stand only where FarmSkill itself uses them (HoeHarm, Start, StandOk, Diff, HitHarm); the
//   game's side (GameStart, GameHoeAction, Hoe, Water, Seed, Swing) uses none.
// farmflow C3-0 (2026-11-15, farmrange-design-34.md 1절 N1-N6 / 6.2, farmflow-c1-review.md T3): the player's equipment per
// server tick in the game's order (ServerStep), copied from the decompile, no mod function:
//   - the hand first (N3): SelectedEquipmentChangeSystem runs in EquipmentBeforeUpdateSystemGroup (:20), takes the slot
//     index and its item from this tick's input (:206-207), the slot type from the item (:240); a slot / item change of a
//     resizable tool whose size buffer is still 254 sets it to 0 (StartOnSmallestSize) or x - 1 (:243-256);
//   - then EquipmentUpdateSystem.Execute: a state that takes no interaction returns before any tool (N2, :143-146); the
//     item on cooldown skips the slot's update, its rotate with it (N1, :151-152);
//   - the slot's update: a Rotate_Pressed turns the slot type's size buffer first (HoeSlot 29-32, WaterCanSlot 21-24,
//     SeederSlot 20-23, ShovelSlot 26-29: EquipmentSlot.ChangeSize 161-168, var = (min(var, x-1) + 1) % x when x > 1,
//     the buffer per slot type, ResizableTileSizeCD not read: N4) or the item's rotation (PlaceObjectSlot 25-28 ->
//     Rotate 311-316, (r + 1) % 4); the press of the same tick then works with the new size (HoeSlot 33-35);
//   - the size of an area: GetTileSizeFromVariation 176-178, min(var, x-1) + 1 (254 = x).
//   The hotbar (Hotbar, else the run's tool in ToolSlot and a melee weapon in HitSlot), the size buffers (SizeVar), the
//   held item's rotation (RotationVar), the state (StateOk). With a Sender (InputSenderModel) the inputs go the mod's
//   sender's way (route A / B, a frame's tick, the delay, late entries lost) instead of Send's simple tick.
// farmflow C4-0 (2026-11-15, farmflow-c3-review.md R4: three places the fake differed from the game, matched before C4
// changes hands within a run):
//   - the cooldown is per cooldown type, not one for the player: EquipmentSlot.IsItemOnCooldown 300-309 reads the timer of
//     the held item's SyncedSharedCooldownType (StartCooldownForItem 294-296: a regular hit starts MeleeWeaponSlot's); the
//     fake keys it by the item's slot type (Hoe, WaterCan, Seeder, Melee for a swing) — a swing's cooldown no longer drops
//     a hoe's rotate;
//   - a changed hand resets the slot's state (SelectedEquipmentChangeSystem 236: EquipmentSlotCD.GetDefaultValues, only
//     secondInteractBlockedUntilRelease kept): recorded in SlotResets — the fake keeps none of that state's parts (wind-up,
//     the pending use of EquipmentUpdateSystem 149 / 225-229), so the reset itself changes nothing here yet;
//   - "changed" is the slot index or the held item's value (containedObject.Equals: its id and its data — a tool worn by
//     a press is another value: the hoe and the seeder wear per press, HoeSlot 184-185 / SeederSlot 149-150, a can's water
//     changes), not the item object's reference.
// farmflow C4 (2026-11-15, farmrange-design-34.md 3.1-3.5 / 7절 C4; farmflow-c4-impl.md):
//   - the world's new kinds by the decompile (PlacementHandlerDigging 60-255), on their own: an immune start tile = no
//     target (69-72); an object on a tile stops that tile (flag7, unless ObjectIgnored: the design's second reading); a
//     ground decoration on ground / dug ground leaves that tile out (96-99 / 188-210, unless DecorIgnored); a diggable
//     object is its tile's target, DIG_UP breaks it (149-158); a rail is taken up by DIG_UP (213). The seeder leaves a
//     decorated tile out (PlacementHandlerSeeder 96-99).
//   - PlacementCD per server tick when the slot's update runs (HoeSlot 29-35: UpdatePlaceablePosition after ChangeSize; not
//     on a cooldown tick, N1): the start of the aimed point and whether the area has a target; not aimed = no start.
//   - the size stage as FarmSkill answers it (Core AIFarmSizer on this world's cells: Size / Recheck), unless WantK (C3's
//     FF38) asks one size; the doors (Doors) for the field rule (FallbackField).
public interface IFarmFlowView
{
    int Index { get; }
    int Presses { get; }
    int Slot { get; }
    float TileAt { get; }
    float PressAt { get; }
    bool NavOn { get; }
    bool TileHit { get; }
    bool Reached { get; }
    void Start(float now);
    FarmAct Step(IFarmGame g, float now);
}

public sealed class FlowView : IFarmFlowView
{
    public readonly AIFarmFlow Flow;
    public FlowView(int count) { Flow = new AIFarmFlow(count); }
    public int Index => Flow.Index;
    public int Presses => Flow.Presses;
    public int Slot => Flow.Slot;
    public float TileAt => Flow.TileAt;
    public float PressAt => Flow.PressAt;
    public bool NavOn => Flow.NavOn;
    public bool TileHit => Flow.TileHit;
    public bool Reached => Flow.Approach.Reached;
    public void Start(float now) => Flow.Start(now);
    public FarmAct Step(IFarmGame g, float now) => Flow.Step(g, now);
}

public sealed class FakeFarmGame : IFarmGame
{
    public enum Top { Ground, Dug, Watered, Floor, Rail, Slime }
    public sealed class Tile
    {
        public Top Top = Top.Ground;
        public int Crop;              // 0 = none, else a crop id
        public bool Ripe, Root;
        public bool ReadUnripe;       // the mod's cell read sees it unripe (no PlantCD for a moment: farmfix review N3)
        public int Hp = 1;
        public bool Decor, Object, DigObject, Immune, Unseen;   // C4: a ground decoration, a blocking object, a diggable object, an immune layer, not seen
        public Tile Copy() => (Tile)MemberwiseClone();
        public bool Same(Tile o) => o != null && Top == o.Top && Crop == o.Crop && Ripe == o.Ripe && Root == o.Root && Hp == o.Hp && DigObject == o.DigObject;
    }
    public enum HoeAction { Harvest, DigUp, Hoe, Flatten }

    // the world
    readonly Dictionary<int2, Tile> _world = new Dictionary<int2, Tile>();
    public Tile At(int2 p) { if (!_world.TryGetValue(p, out var x)) { x = new Tile(); _world[p] = x; } return x; }
    public readonly HashSet<int2> Blocked = new HashSet<int2>();   // not a stand (a wall, an object)
    public readonly HashSet<int2> Doors = new HashSet<int2>();     // C4: door / gate tiles (the field rule)
    public bool DecorIgnored, ObjectIgnored;                       // C4: the second reading — the hoe's cast misses decorations / objects
    public int RailTakenUp, DigObjectBroken;                       // C4: what a DIG_UP took (rails also count in FloorDugUp)
    public void Crop(int2 p, bool ripe, bool root = false, int hp = 1) { var t = At(p); t.Crop = root ? 8017 : 8001; t.Ripe = ripe; t.Root = root; t.Hp = hp; if (t.Top == Top.Ground) t.Top = Top.Dug; }

    // the run (FarmSkill's selection)
    public string Act = "hoe";
    public readonly List<int2> Tiles = new List<int2>();
    public bool Selection = true, SelectionAttack;
    public int Request;           // the selection's Requested (0 = none)
    // the held tool's size: K as set (ToolMax 0, the scenes before C3), or with ToolMax > 0 the game's size of the run's
    // tool from its slot type's buffer (GetTileSizeFromVariation 176-178: min(var, x-1) + 1, 254 = x)
    int _k = 1;
    public int K { get => ToolMax > 0 ? TileSize(VarOf(RunTool.Type), ToolMax) : _k; set => _k = value; }
    public int ToolMax;           // the run's tool's prefabTileSize.x (0 = a fixed K, no buffer)
    public bool ToolStartSmallest;
    public bool HasTool = true;
    public float ToolGoneAt = float.MaxValue;
    public int ToolSlot = 0, HitSlot = 1;
    public bool HitHand = true;   // a RootPlant tile of a hoe harvest has a hand to hit with
    public bool Seeder;           // plant with a seeder (its area): FarmSkill's Seeding
    public Func<FakeFarmGame, string> Limit;   // harvest: the explicit maximum reached (AIGathering.HarvestLimit), null = none
    public Func<int, string> StaleAt;          // TileStale's reason for tile i before its first press (null = fresh)
    public Func<int, bool> StaleUnseenAt;      // that reason is a tile out of view (its state not known)
    bool _staleUnseen;
    readonly List<bool> _beforeCrop = new List<bool>();   // the selection's Before[i].HasCrop
    public IFarmFlowView View;

    // the body, the navigator
    public float2 Body;
    public float Speed = 5f;
    public bool NavFail;
    public float2? ArriveAt;      // the navigator stops there (after ArriveFrames frames) and says Arrived
    public int ArriveFrames = 10;
    int2 _stand; float _navLast; int _navFrames; bool _navOn;

    // the server
    public float TickRate = 60f;
    public int InputDelay;
    public Func<int, bool> Lost = n => false;
    public float HoeCooldown = 0.4f, CanCooldown = 0.35f, SwingCooldown = 0.35f;
    public float HitBoxLength = 1.0f, HitBoxSide = 0.5f, CropRadius = 0.3f;
    public int SwingDamage = 1;
    public readonly List<(float at, Action<FakeFarmGame> what)> Events = new List<(float, Action<FakeFarmGame>)>();
    public struct Input { public int tick; public int slot; public bool primary, secondary, use, rot, aim; public float2 point; public int2 tile; }   // use: InteractWithObject_Pressed (no farm effect); aim: the point is aimed (C4: PlacementCD)
    readonly List<Input> _inputs = new List<Input>();
    int _serverTick = -1, _heldSlot = -1;
    // C4-0 (R4 ①): the cooldown timers per cooldown type (SyncedPlayerSharedCooldownTimersCD), keyed by the slot type
    readonly Dictionary<SlotType, float> _cooldownUntil = new Dictionary<SlotType, float>();
    (int id, int wear) _heldValue = (-1, -1);
    public readonly List<int> SlotResets = new List<int>();   // C4-0 (R4 ②): server ticks whose hand change reset the slot's state
    public InputSenderModel Sender;   // farmflow C3-0: the mod's sender and the way to the server (null = Send's simple tick)

    // ---- the player's equipment (farmflow C3-0) ----
    public enum SlotType { None, Hoe, WaterCan, Seeder, Shovel, PlaceObject, Melee }
    public sealed class Item
    {
        public int Id; public string Name = ""; public SlotType Type; public int SizeX = 1; public bool Resizable, StartSmallest;
        public int Wear;   // C4-0: its data (durability used, a can's water) — part of the value the game compares
        public (int id, int wear) Value => (Id, Wear);
        public override string ToString() => Name;
    }
    public readonly Dictionary<int, Item> Hotbar = new Dictionary<int, Item>();          // a slot's item (else the run's tool / weapon)
    readonly Dictionary<SlotType, int> _sizeVar = new Dictionary<SlotType, int>();       // PlacementSizeByEquipmentTypeBuffer
    public int RotationVar;                                                              // PlacementCD.rotationVariationToPlace
    public Func<float, bool> StateOk = t => true;                                        // CurrentStateAllowInteractions at time t
    public readonly List<string> RotDropped = new List<string>();                        // "tick why" of a rotate the game dropped
    public readonly List<string> Turned = new List<string>();                            // "tick item var a -> b" of each turn
    Item _runTool, _weapon;
    public Item RunTool => _runTool ?? (_runTool = new Item { Id = 1001, Name = Act == "water" || Act == "fill" ? "WaterCan" : Act == "plant" ? (Seeder ? "Seeder" : "Seed") : "Hoe",
        Type = Act == "water" || Act == "fill" ? SlotType.WaterCan : Act == "plant" ? (Seeder ? SlotType.Seeder : SlotType.PlaceObject) : SlotType.Hoe,
        SizeX = ToolMax > 0 ? ToolMax : _k, Resizable = ToolMax > 0, StartSmallest = ToolStartSmallest });
    static readonly Item NoItem = new Item { Id = 0, Name = "None", Type = SlotType.None };
    public Item ItemAt(int slot)
    {
        if (Hotbar.TryGetValue(slot, out var it)) return it;
        if (slot == ToolSlot && HasTool) return RunTool;
        if (slot == HitSlot) return _weapon ?? (_weapon = new Item { Id = 2001, Name = "Sword", Type = SlotType.Melee });
        return NoItem;
    }
    public int VarOf(SlotType t) => _sizeVar.TryGetValue(t, out int v) ? v : 254;
    public void SetVar(SlotType t, int v) => _sizeVar[t] = v;
    // PlacementSizeByEquipmentTypeBufferExtensions: the slot types with a size buffer (Shovel, WaterCan, Hoe, Roofing, Seeder)
    static bool HasSizeVariation(SlotType t) => t == SlotType.Shovel || t == SlotType.WaterCan || t == SlotType.Hoe || t == SlotType.Seeder;
    // EquipmentSlot.GetTileSizeFromVariation 176-178
    public static int TileSize(int variation, int x) => Math.Min(variation, x - 1) + 1;
    // EquipmentSlot.ChangeSize 161-168 (the buffer of the slot type; the prefab's x only, N4)
    public static int ChangeSize(int variation, int x) => x > 1 ? (Math.Min(variation, x - 1) + 1) % x : variation;
    // what the server holds now (the body's reads of the rotate gate)
    public int ServerTickNow => _serverTick;
    public int ServerHeldSlot => _heldSlot;
    public Item ServerHeld => _heldSlot >= 0 ? ItemAt(_heldSlot) : NoItem;
    public bool OnCooldown(float t) => OnCooldown(ServerHeld.Type, t);
    public bool OnCooldown(SlotType type, float t) => _cooldownUntil.TryGetValue(type, out float u) && t < u;
    void StartCooldown(SlotType type, float t, float secs) => _cooldownUntil[type] = t + secs;

    // what happened
    public readonly List<string> Trace = new List<string>();
    public readonly List<string> Log = new List<string>();
    public readonly List<string> GameEvents = new List<string>();   // the game's own actions (hoe s k ACTION, water, hit)
    public readonly List<string> Fails = new List<string>();
    public int UnripeDestroyedByTool, Flattened, FloorDugUp, HitHarm, Walks, SwingsOnCrop, HitOtherCrop;
    public readonly List<float> PressTimes = new List<float>(), HeldTimes = new List<float>(), ArriveTimes = new List<float>();
    // the flow's per-tile state as NewTile sees it (right after the flow moved on): index, presses, press time, tile clock
    // = now, tile hit, reached
    public readonly List<(int index, int presses, float pressAt, bool clockNow, bool tileHit, bool reached)> NewTiles = new List<(int, int, float, bool, bool, bool)>();
    public float Now;

    // the run's state on the game side (FarmSkill's fields)
    int _done; string _badStop;
    readonly HashSet<int2> _counted = new HashSet<int2>(), _runDug = new HashSet<int2>(), _runWatered = new HashSet<int2>(), _runHarvested = new HashSet<int2>();
    Dictionary<int2, Tile> _rangeBefore; int2 _rangeStart; int _rangeK;
    int _hitHp = -1; Dictionary<int2, Tile> _hitAround;
    int2 T => Tiles[View.Index];

    static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    static string P(int2 p) => $"({p.x},{p.y})";
    void Tr(string s) => Trace.Add(s);

    // ---- the frame loop ----
    // runs the flow until it finishes or secs pass; returns the finish (Kind None = not finished)
    public FarmAct Run(IFarmFlowView flow, float fps, float secs, Random jitter = null)
    {
        View = flow; flow.Start(0f); float now = 0f;
        _beforeCrop.Clear(); foreach (var t in Tiles) _beforeCrop.Add(At(t).Crop != 0);
        while (now < secs)
        {
            float dt = 1f / fps; if (jitter != null) dt *= 0.5f + (float)jitter.NextDouble();
            now += dt; Now = now;
            ServerTo(now);
            var a = flow.Step(this, now);
            Tr($"{F(now)} {a}");
            if (a.Kind == FarmActKind.Finish) return a;
            Send(a, now);
        }
        return default;
    }

    void Send(FarmAct a, float now)
    {
        if (Sender != null) { SendModel(a, now); return; }
        var inp = new Input { tick = (int)math.floor(now * TickRate) + 1 + InputDelay, slot = -1 };
        if (a.Kind == FarmActKind.Select || a.Kind == FarmActKind.Aim || a.Kind == FarmActKind.Release) inp.slot = View.Slot;
        if (a.Kind == FarmActKind.Aim && View.Index < Tiles.Count)
        {
            inp.tile = T; inp.point = (float2)T; inp.aim = !Attacking;
            if (a.Press) { if (Attacking) inp.primary = true; else inp.secondary = true; HeldTimes.Add(now); if (math.abs(View.PressAt - now) < 1e-6f) PressTimes.Add(now); }
        }
        _inputs.Add(inp);
    }

    // C3-0: the act as the body's input (AIBody.Emit: a slot of -1 keeps the hand, the input always carries it) and the
    // mod's sender (InputSenderModel) for this frame
    int _bodySlot;
    public int BodySlot => _bodySlot;
    void SendModel(FarmAct a, float now)
    {
        var bi = new BodyIn { slot = a.Kind == FarmActKind.Select || a.Kind == FarmActKind.Aim || a.Kind == FarmActKind.Release || a.Kind == FarmActKind.Rotate ? View.Slot : -1 };
        if (a.Kind == FarmActKind.Rotate) { bi.rotatePress = a.RotateId; bi.rotateTool = a.RotateTool; }
        if (a.Kind == FarmActKind.Aim && View.Index < Tiles.Count)
        {
            bi.tile = T; bi.point = (float2)T; bi.aim = !Attacking;
            if (a.Press) { if (Attacking) bi.primary = true; else bi.secondary = true; HeldTimes.Add(now); if (math.abs(View.PressAt - now) < 1e-6f) PressTimes.Add(now); }
        }
        BodyFrame(bi, now);
    }

    // ---- farmflow C3: the body's rotate (AIBody.Emit's rotate lines on the mod's Core AIRotateGate / AIToolSize.CanRotate,
    // its reads from this server) and an asker of sizes like /ai farm size (ToolSizeSkill on Core AIToolSize.Turner) ----
    public struct BodyIn { public int slot; public bool primary, secondary, aim; public float2 point; public int2 tile; public int rotatePress, rotateTool; }
    public readonly AIRotateGate Gate = new AIRotateGate();
    public bool GateNoHandRule;   // sensitivity (not the mod): the gate without its rule 5 (the frame that changes the hand)
    public readonly List<(int tick, float at, int frameSlot)> RotSent = new List<(int, float, int)>();
    public readonly List<int> EquipTicks = new List<int>();   // server ticks whose input changed the hand
    static bool Sized(SlotType t) => t == SlotType.Hoe || t == SlotType.WaterCan || t == SlotType.Seeder;
    public void BodyFrame(BodyIn bi, float now)
    {
        if (bi.rotatePress > 0) Gate.Ask(bi.rotatePress, bi.rotateTool, now);
        if (Gate.q.Waiting)
        {
            var h = ServerHeld;
            Gate.Gate(AIToolSize.CanRotate(h.Id, _heldSlot, _bodySlot, GateNoHandRule ? -1 : bi.slot, Gate.tool, Sized(h.Type), StateOk(now)));
            string rl = Gate.CheckWait(now); if (rl != null) Log.Add(rl);
        }
        Gate.Shield(ref bi.primary, ref bi.secondary, ref bi.slot, _bodySlot);
        if (bi.slot >= 0 && bi.slot <= 9) _bodySlot = bi.slot;
        var ci = new InputSenderModel.Ci { slot = _bodySlot, primary = bi.primary, secondary = bi.secondary, aim = bi.aim, point = bi.point, tile = bi.tile };
        Sender.RotBit = t =>
        {
            bool b = Gate.Bit(t, out bool first);
            if (first) { var h = ServerHeld; RotSent.Add(((int)t, now, _bodySlot)); Log.Add($"BODY: rotate press #{Gate.q.asked} on server tick {t} (held {h.Name}, {h.Type}, var {(Sized(h.Type) ? VarOf(h.Type) : -1)})"); }
            return b;
        };
        Sender.Frame(ci, _serverTick);
    }
    // a body run without the flow: driver(now) gives this frame's input, null = finished
    public void RunBody(Func<float, BodyIn?> driver, float fps, float secs)
    {
        float now = 0f;
        while (now < secs)
        {
            now += 1f / fps; Now = now;
            ServerTo(now);
            var bi = driver(now);
            if (bi == null) return;
            BodyFrame(bi.Value, now);
        }
    }
    // the asker's reads (ToolSizeSkill / the farm skill's size stage): the tool's slot item and its size buffer, the server tick
    public AIToolSize.Turner.Obs SizeObs(Item tool, int askedId, float now, float lastPressAt)
    {
        var o = new AIToolSize.Turner.Obs { now = now, read = tool != null && tool.Type != SlotType.None, var = tool != null ? VarOf(tool.Type) : -1, resizable = tool != null && tool.Resizable,
            tickRead = _serverTick >= 0, serverTick = (uint)math.max(0, _serverTick), nextId = Gate.NextId, lastPressAt = lastPressAt };
        o.sent = Gate.Sent(askedId, out o.sentTick); o.dropped = Gate.DroppedWhy(askedId);
        return o;
    }

    // the flow's size stage on this fake (FarmSkill answers Ready in C3): WantK > 0 turns the run's tool to that size
    // first (a Turner, as the farm skill's C4 will), its checks logged
    public int WantK;
    public bool SizeKnowsPress;   // the asker passes its last press (the 0.45 s guard)
    public AIToolSize.Turner Turner;
    int _sizeAsked;
    public FarmSize Size(float now, out int rotateId, out int tool)
    {
        rotateId = 0; tool = 0;
        if (WantK <= 0) return SizerSize(now, out rotateId, out tool);
        if (Turner == null) Turner = new AIToolSize.Turner(WantK, RunTool.SizeX);
        var st = Turner.Next(SizeObs(RunTool, _sizeAsked, now, SizeKnowsPress && PressTimes.Count > 0 ? PressTimes[PressTimes.Count - 1] : -1f));
        if (!string.IsNullOrEmpty(st.Log)) Log.Add(st.Log);
        if (st.Drop) { string dl = Gate.Drop("크기가 이미 맞음", now); if (dl != null) Log.Add(dl); }
        Tr($"Size {st.Kind}");
        switch (st.Kind)
        {
            case AIToolSize.Turner.Kind.Ask: _sizeAsked = st.Id; rotateId = st.Id; tool = RunTool.Id; return FarmSize.Turn;
            case AIToolSize.Turner.Kind.Reached: return FarmSize.Ready;
            case AIToolSize.Turner.Kind.Failed: Fails.Add($"{P(T)} size {st.Why}"); Turner = null; return FarmSize.Skip;
        }
        return FarmSize.Wait;
    }

    void ServerTo(float now)
    {
        foreach (var e in Events.ToArray()) if (e.at <= now) { Events.Remove(e); e.what(this); }
        int last = (int)math.floor(now * TickRate);
        for (int n = _serverTick + 1; n <= last; n++)
        {
            _serverTick = n;
            Input cur = default; bool any = false;
            if (Sender != null) any = Sender.At(n, out cur);   // C3-0: the entry the server has for n (GetDataAtTick)
            else foreach (var i in _inputs) if (i.tick <= n) { cur = i; any = true; }   // the latest input that has arrived
            if (!any) continue;
            ServerStep(n, cur);
        }
    }

    // one server tick of the player's equipment, in the game's order (farmflow C3-0; the head comment)
    public void ServerStep(int n, Input cur)
    {
        _serverTick = math.max(_serverTick, n);
        if (cur.slot >= 0) Equip(cur.slot);   // SelectedEquipmentChangeSystem, before the tool's update (N3)
        if (Lost(n)) return;
        float t = n / TickRate;
        if (!StateOk(t)) { if (cur.rot) RotDropped.Add($"{n} state"); return; }   // EquipmentUpdateSystem 143-146 (N2)
        if (OnCooldown(ServerHeld.Type, t)) { if (cur.rot) RotDropped.Add($"{n} cooldown"); return; }   // 151-152 (N1): the held item on its type's cooldown does nothing
        if (cur.rot) Rotate(n);
        Place(cur);   // C4: PlacementCD after the rotate, in the slot's update
        if (cur.secondary && _heldSlot == ToolSlot && HasTool && t < ToolGoneAt)
        {
            if (Act == "water") Water(cur.point, t); else if (Act == "plant" && Seeder) Seed(cur.point, t); else Hoe(cur.point, t);
        }
        else if (cur.primary && _heldSlot == HitSlot) Swing(cur.tile, t);
    }

    // SelectedEquipmentChangeSystem 203-256: the hand from the input; a changed slot / item of a resizable tool whose
    // buffer is still 254 gets its first size
    void Equip(int slot)
    {
        int beforeSlot = _heldSlot; var beforeValue = _heldValue;
        _heldSlot = slot; var item = ItemAt(slot); _heldValue = item.Value;
        if (beforeSlot != slot) EquipTicks.Add(_serverTick);
        bool changed = beforeSlot != slot || !beforeValue.Equals(item.Value);   // C4-0 (R4 ③): containedObject.Equals, by value
        if (changed) SlotResets.Add(_serverTick);   // C4-0 (R4 ②): EquipmentSlotCD.GetDefaultValues (236)
        if (changed && HasSizeVariation(item.Type) && item.Resizable && VarOf(item.Type) == 254)
            SetVar(item.Type, item.StartSmallest ? 0 : item.SizeX - 1);
    }

    // the slot's update on a Rotate_Pressed: the size buffer of a sized slot type (ChangeSize), a placeable's rotation
    void Rotate(int n)
    {
        var item = ServerHeld;
        if (item.Type == SlotType.Hoe || item.Type == SlotType.WaterCan || item.Type == SlotType.Seeder || item.Type == SlotType.Shovel)
        {
            int a = VarOf(item.Type), b = ChangeSize(a, item.SizeX);
            SetVar(item.Type, b); Turned.Add($"{n} {item.Name} var {a} -> {b}");
        }
        else if (item.Type == SlotType.PlaceObject) { int a = RotationVar; RotationVar = (a + 1) % 4; Turned.Add($"{n} {item.Name} rotation {a} -> {RotationVar}"); }
    }

    // PlacementHandler 217-220: the start for an aimed point
    public int2 GameStart(float2 point, int k) => GameStart(Body, point, k);
    public static int2 GameStart(float2 body, float2 point, int k)
    {
        float h = (k - 1) / 2f, half = (k + 1.5f) / 2f;
        float2 p = point - h, c = body - h;
        p = math.clamp(p, c - half, c + half);
        return new int2((int)Math.Round(p.x, MidpointRounding.ToEven), (int)Math.Round(p.y, MidpointRounding.ToEven));
    }

    // C4: PlacementCD — the start of the aimed point and whether its area has a target (canPlaceObject); not aimed: none
    int2 _placeStart = new int2(int.MinValue, int.MinValue); bool _placeCan, _placeRead;
    public int2 PlaceStart => _placeStart;
    public bool PlaceCan => _placeCan;
    void Place(Input cur)
    {
        var h = ServerHeld;
        if (h.Type != SlotType.Hoe && h.Type != SlotType.WaterCan && h.Type != SlotType.Seeder) return;
        _placeRead = true;
        if (!cur.aim) { _placeStart = new int2(int.MinValue, int.MinValue); _placeCan = false; return; }
        _placeStart = GameStart(cur.point, K);
        _placeCan = h.Type == SlotType.Hoe ? GameHoeAction(_placeStart, K) != null : AnyIn(_placeStart, K, c => c.Top == Top.Dug || c.Top == Top.Watered);
    }
    bool AnyIn(int2 s, int k, Func<Tile, bool> f) { for (int x = 0; x < k; x++) for (int y = 0; y < k; y++) if (f(At(s + new int2(x, y)))) return true; return false; }

    // PlacementHandlerDigging: is this tile of an area starting at s the hoe's target (C4: the start's immune, an object,
    // a decoration on ground / dug ground, a diggable object)
    bool HoeTarget(int2 s, Tile c, out bool plant)
    {
        plant = false;
        if (At(s).Immune) return false;                                  // 69-72: the start tile, checked for every cell
        if (c.Object && !ObjectIgnored) return false;                    // flag7: the tile is stopped
        if (c.Crop != 0 && !c.Root) { plant = true; return true; }       // a plant (a RootPlant is not: 151)
        if (c.DigObject) return true;                                    // 149-158: a diggable object, no ground tile type
        bool groundish = c.Top == Top.Ground || c.Top == Top.Dug || c.Top == Top.Watered;
        if (c.Decor && groundish && !DecorIgnored) return false;          // 96-99 / 188-210: the decoration's tile left out
        return groundish || c.Top == Top.Floor || c.Top == Top.Rail || c.Top == Top.Slime;
    }
    // HoeSlot.Dig: the one action of the area (null = no target, not pressed)
    public HoeAction? GameHoeAction(int2 s, int k)
    {
        bool anyTarget = false; HoeAction a = HoeAction.Flatten;
        for (int x = 0; x < k; x++) for (int y = 0; y < k; y++)
        {
            var c = At(s + new int2(x, y));
            if (!HoeTarget(s, c, out bool plant)) continue;
            if (plant) { anyTarget = true; if (c.Ripe) return HoeAction.Harvest; a = Step(a, false, false); continue; }
            anyTarget = true;
            if (c.DigObject) { a = Step(a, false, false); continue; }
            a = Step(a, c.Top == Top.Ground, c.Top == Top.Dug || c.Top == Top.Watered);
        }
        return anyTarget ? a : (HoeAction?)null;
    }
    static HoeAction Step(HoeAction a, bool ground, bool dug)
    {
        if (ground && a != HoeAction.DigUp) return HoeAction.Hoe;
        if (dug && a != HoeAction.Hoe && a != HoeAction.DigUp) return HoeAction.Flatten;
        if (!ground && !dug) return HoeAction.DigUp;
        return a;
    }

    void Hoe(float2 point, float t)
    {
        int2 s = GameStart(point, K);
        var act = GameHoeAction(s, K);
        if (act == null) return;
        StartCooldown(SlotType.Hoe, t, HoeCooldown); RunTool.Wear++;
        if (_planK > 0) PressK.Add((K, _planK));
        GameEvents.Add($"{F(t)} hoe {P(s)} k{K} {act}");
        for (int x = 0; x < K; x++) for (int y = 0; y < K; y++)
        {
            var c = At(s + new int2(x, y));
            if (!HoeTarget(s, c, out bool plant)) continue;   // C4: only the targets
            if (plant)
            {
                if (act == HoeAction.Harvest && c.Ripe || act == HoeAction.DigUp) { if (!c.Ripe) UnripeDestroyedByTool++; c.Crop = 0; c.Ripe = false; }
                continue;
            }
            if (c.DigObject) { if (act == HoeAction.DigUp) { DigObjectBroken++; c.DigObject = false; } continue; }
            if (act == HoeAction.Hoe && c.Top == Top.Ground) c.Top = Top.Dug;
            else if (act == HoeAction.DigUp && (c.Top == Top.Floor || c.Top == Top.Rail || c.Top == Top.Slime)) { if (c.Top != Top.Slime) FloorDugUp++; if (c.Top == Top.Rail) RailTakenUp++; c.Top = Top.Ground; }
            else if (act == HoeAction.Flatten && (c.Top == Top.Dug || c.Top == Top.Watered)) { Flattened++; c.Top = Top.Ground; }
        }
    }

    void Water(float2 point, float t)
    {
        int2 s = GameStart(point, K); bool any = false;
        for (int x = 0; x < K; x++) for (int y = 0; y < K; y++) { var c = At(s + new int2(x, y)); if (c.Top == Top.Dug) { c.Top = Top.Watered; any = true; } }
        if (!any) return;
        StartCooldown(SlotType.WaterCan, t, CanCooldown); RunTool.Wear++;
        GameEvents.Add($"{F(t)} water {P(s)} k{K}");
    }

    // PlacementHandlerSeeder 189-196 / SeederSlot 66-96: the area's dug or watered tiles without a plant get the seed
    void Seed(float2 point, float t)
    {
        int2 s = GameStart(point, K); bool any = false;
        for (int x = 0; x < K; x++) for (int y = 0; y < K; y++)
        {
            var c = At(s + new int2(x, y));
            if ((c.Top == Top.Dug || c.Top == Top.Watered) && c.Crop == 0 && !c.Decor) { c.Crop = 8001; c.Ripe = false; c.Root = false; c.Hp = 1; any = true; }
        }
        if (!any) return;
        StartCooldown(SlotType.Seeder, t, CanCooldown); RunTool.Wear++;
        GameEvents.Add($"{F(t)} seed {P(s)} k{K}");
    }

    void Swing(int2 aimed, float t)
    {
        StartCooldown(SlotType.Melee, t, SwingCooldown);   // a regular hit: MeleeWeaponSlot's timer (StartCooldownForItem 295)
        float2 d = (float2)aimed - Body;
        float2 face = math.lengthsq(d) > 1e-6f ? math.normalize(d) : new float2(0, 1);
        float2 axis = math.abs(face.x) >= math.abs(face.y) ? new float2(math.sign(face.x), 0) : new float2(0, math.sign(face.y));
        float2 hitAt = Body + 0.95f * face;
        int2 best = default; float bd = float.MaxValue; bool found = false;
        foreach (var kv in _world)
        {
            if (kv.Value.Crop == 0) continue;
            float2 off = (float2)kv.Key - Body;
            float along = math.dot(off, axis), side = math.abs(off.x * axis.y - off.y * axis.x);
            if (along < -CropRadius || along > HitBoxLength + CropRadius || side > HitBoxSide + CropRadius) continue;
            float dd = math.distance((float2)kv.Key, hitAt);
            if (dd < bd) { bd = dd; best = kv.Key; found = true; }
        }
        GameEvents.Add($"{F(t)} swing at {P(aimed)} hit {(found ? P(best) : "nothing")}");
        var under = AIBodyTile();
        if (!under.Equals(aimed) && At(under).Crop != 0) SwingsOnCrop++;   // swung standing on a crop tile
        if (!found) return;
        if (!best.Equals(aimed)) HitOtherCrop++;   // another crop (the one under the body or a neighbour) took the swing
        var c = At(best);
        c.Hp -= SwingDamage;
        if (c.Hp <= 0) { if (!c.Ripe) HitHarm++; c.Crop = 0; c.Ripe = false; c.Root = false; }
    }

    // ---- reads the mod makes (FarmSkill's helpers) ----
    bool IsDug(int2 p) { var c = At(p); return c.Top == Top.Dug || c.Top == Top.Watered; }
    AIFarmRange.Cell[] ReadRange(int2 s, int k)
    {
        var res = new AIFarmRange.Cell[k * k]; int i = 0;
        foreach (var p in AIFarmRange.Tiles(s, k)) res[i++] = CellOf(At(p));
        return res;
    }
    // FarmSkill's cell read (AIFarm.ReadRange): ripe needs PlantCD (cell.Ripe = crop.ripe && HasComponent<PlantCD>)
    static AIFarmRange.Cell CellOf(Tile c) => new AIFarmRange.Cell
    {
        Dug = c.Top == Top.Dug || c.Top == Top.Watered, Watered = c.Top == Top.Watered, Ground = c.Top == Top.Ground,
        NonGround = c.Top == Top.Floor || c.Top == Top.Rail || c.Top == Top.Slime, Slime = c.Top == Top.Slime,
        HasCrop = c.Crop != 0, Ripe = c.Ripe && !c.ReadUnripe, RootPlant = c.Root, CropId = c.Crop, CropIndex = c.Crop != 0 ? 1 : 0, CropVersion = 1,
        Rail = c.Top == Top.Rail, Decor = c.Decor, Object = c.Object, DigObject = c.DigObject, Immune = c.Immune, Unknown = c.Unseen,   // C4
    };
    Dictionary<int2, Tile> Snap(int2 s, int k) { var d = new Dictionary<int2, Tile>(); foreach (var p in AIFarmRange.Tiles(s, k)) d[p] = At(p).Copy(); return d; }
    bool RangeAct => !Attacking && (Act == "hoe" || Act == "harvest" || Act == "water" || Act == "plant" && Seeder);
    readonly HashSet<int2> _runPlanted = new HashSet<int2>();
    public bool InRun(int2 p) => Act == "hoe" ? _runDug.Contains(p) : Act == "water" ? _runWatered.Contains(p) : Act == "harvest" ? _runHarvested.Contains(p) : _runPlanted.Contains(p);

    // ---- IFarmGame ----
    public bool Attacking => SelectionAttack || View.TileHit;
    public bool HasSelection => Selection;   // a field read, like Requested / Done / BadStop / Attacking: not traced
    public int Requested => Selection ? Request : 0;
    public int Done => _done;
    public string BadStop => _badStop;
    public string HarvestLimit()
    {
        string r = Act == "harvest" && Limit != null ? Limit(this) : null;
        Tr($"HarvestLimit {r}");
        if (r != null) Log.Add($"OBSERVE explicit-max: {r}");
        return r;
    }
    public bool Satisfied()
    {
        var c = At(T);
        bool r = Act == "hoe" ? IsDug(T) : Act == "water" ? c.Top == Top.Watered : Act == "harvest" ? c.Crop == 0 || !c.Ripe : Act == "plant" ? c.Crop != 0 : true;
        Tr($"Satisfied {r}"); return r;
    }
    // FarmSkill: Seeding && _i < Before.Count && !Before[_i].HasCrop && Satisfied
    public bool SeederPlanted()
    {
        bool r = Seeder && View.Index < _beforeCrop.Count && !_beforeCrop[View.Index] && Satisfied();
        Tr($"SeederPlanted {r}"); return r;
    }
    public void CountSeeded() { Tr("CountSeeded"); if (_counted.Add(T)) _done++; Log.Add($"SKILL: {P(T)} planted by the seeder's area"); }
    // FarmSkill: AIFarm.TileStale — byThisRun = a press of this run did the act on the tile (AIFarmHoeRule.Judge's ThisRun)
    public string TileStale(out bool byThisRun)
    {
        byThisRun = InRun(T);
        string r = StaleAt?.Invoke(View.Index);
        _staleUnseen = r != null && (StaleUnseenAt?.Invoke(View.Index) ?? false);
        Tr($"TileStale {r} {byThisRun}"); return r;
    }
    public bool ByRunSet()
    {
        bool r = Act == "hoe" && _runDug.Contains(T) || Act == "water" && _runWatered.Contains(T) || Act == "harvest" && _runHarvested.Contains(T);
        Tr($"ByRunSet {r}"); return r;
    }
    public void DoneByArea() { Tr("DoneByArea"); if (_counted.Add(T)) _done++; Log.Add($"SKILL: {P(T)} done by the tool's area (an earlier press of this run)"); }
    public void NeedsNothing() { Tr("NeedsNothing"); Log.Add($"SKILL: {P(T)} needs nothing (already)"); }
    public bool StaleUnseen => _staleUnseen;
    public void SkipStale(string why, bool doneByOther) { Tr($"SkipStale {doneByOther}"); Log.Add(doneByOther ? $"SKILL: {P(T)} {AIFarmFlow.OtherDid} — skipped" : $"SKILL: {P(T)} changed without harm ({why}) — skipped"); }
    public FarmTileMode TileMode()
    {
        var c = At(T); var r = FarmTileMode.Tool;
        if (Act == "harvest" && Selection && !SelectionAttack && c.Crop != 0 && c.Root)
        {
            if (!HitHand) { Fails.Add($"{P(T)} no hand"); AvoidAdd("no hand"); r = FarmTileMode.Skip; }
            else { Log.Add($"SKILL: {P(T)} {c.Crop} is no hoe target: hit to harvest with slot {HitSlot}"); r = FarmTileMode.Hit; }
        }
        Tr($"TileMode {r}"); return r;
    }
    public float2 Off(bool reread) { var o = math.abs((float2)T - Body); Tr($"Off {reread} {F(o.x)},{F(o.y)}"); return o; }
    public bool StartWalk()
    {
        bool hit = Attacking; int2 t = T; float best = float.MaxValue; bool found = false;
        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
        {
            var n = t + new int2(x, y);
            if (!AIFarmApproach.StandOk(x, y, hit)) continue;   // FarmSkill's StandFor
            if (Blocked.Contains(n)) continue;
            if (IsDug(n) && x != 0 && y != 0) continue;
            float d = math.distance(Body, (float2)n) + (x != 0 && y != 0 ? 0.3f : 0f);
            if (d < best) { best = d; _stand = n; found = true; }
        }
        Tr($"StartWalk {found}{(found ? " " + P(_stand) : "")}");
        if (!found) return false;
        _navOn = true; _navLast = Now; _navFrames = 0; Walks++;
        Log.Add($"LEAK-CHECK walk to {P(_stand)}");
        return true;
    }
    public int DoorHoldFrames;
    public float2 DoorFace;
    public int DoorUsePress, DoorNudge;
    public float2? DoorPostBody;
    public FarmNav WalkTick(bool arriveNow, out FarmWalkInput wi)
    {
        wi = default; FarmNav r;
        float tol = Attacking ? AIFarmApproach.HitTolerance : 0.45f;
        float dt = Now - _navLast; _navLast = Now; _navFrames++;
        if (NavFail) r = FarmNav.Failed;
        else if (DoorHoldFrames > 0)
        {
            DoorHoldFrames--;
            wi = new FarmWalkInput { Move = math.normalizesafe((float2)_stand - Body), Face = DoorFace, UsePress = DoorUsePress, Nudge = DoorNudge };
            r = FarmNav.Moving;
            if (DoorHoldFrames == 0 && DoorPostBody.HasValue) Body = DoorPostBody.Value;
        }
        else if (arriveNow) r = FarmNav.Arrived;
        else if (ArriveAt.HasValue) { if (_navFrames > ArriveFrames) { Body = ArriveAt.Value; r = FarmNav.Arrived; } else { wi.Move = math.normalizesafe((float2)_stand - Body); r = FarmNav.Moving; } }
        else
        {
            float2 to = (float2)_stand - Body; float dist = math.length(to);
            if (dist <= tol) r = FarmNav.Arrived;
            else
            {
                wi.Move = to / dist; float step = Speed * dt;
                // the stand reached: stops at a point within the tolerance (not exactly the centre)
                Body = step >= dist - tol * 0.6f ? (float2)_stand - wi.Move * (tol * 0.6f) : Body + wi.Move * step;
                r = FarmNav.Moving;
            }
        }
        if (r == FarmNav.Arrived) ArriveTimes.Add(Now);
        Tr($"WalkTick {r}"); return r;
    }
    int2 AIBodyTile() => new int2((int)math.round(Body.x), (int)math.round(Body.y));
    public void StopWalk() { Tr("StopWalk"); _navOn = false; }
    public void WalkFail(FarmWalkFail why) { Tr($"WalkFail {why}"); Fails.Add($"{P(T)} {why}"); AvoidAdd(why.ToString()); }
    public AIWayMemory WayMem;
    public float AvoidClock;
    public readonly List<float> AvoidSecs = new List<float>();
    sealed class FakeNow : IWayNow
    {
        public float T;
        public float Now => T; public long Unix => 1000000 + (long)T; public (int x, int y) Body => (0, 0); public int Room => 0;
        public bool InRange(int x, int y) => true; public byte MapCell(int x, int y) => WayRing.Unseen; public byte MapWhy(int x, int y) => AIMapWhy.Unknown;
        public int Tool => -1; public long Layer(int x, int y) => 0; public int GroundAt(int x, int y) => -1; public byte TileState(int x, int y) => 255;
    }
    void AvoidAdd(string why)
    {
        if (WayMem == null) return;
        var me = new FakeNow { T = AvoidClock + Now };
        var r = WayMem.NoteFarmTile(me, T.x, T.y, WayReason.FarmHold, Act, 255, why, why);
        if (r != null) AvoidSecs.Add(WayMem.Cap(r));
    }
    public int Hand(out FarmAct fail)
    {
        fail = default; int slot;
        if (Attacking) slot = HitSlot;
        else
        {
            if (!HasTool || Now >= ToolGoneAt) { fail = FarmAct.Finish(_done > 0 ? FarmEnd.Done : FarmEnd.Failed, FarmStop.Hand, "도구가 없어짐"); Tr("Hand none"); return -1; }
            slot = ToolSlot;
        }
        Tr($"Hand {slot}"); return slot;
    }
    public bool HoldBack()
    {
        bool hold = false;
        if (RangeAct)
        {
            _rangeK = K; _rangeStart = AIFarmRange.Start((float2)T, K); _rangeBefore = Snap(_rangeStart, K);
            if ((Act == "hoe" || Act == "harvest") && !Attacking)
            {
                var at = new List<int>();
                string harm = AIFarmRange.HoeHarm(ReadRange(_rangeStart, K), at);
                if (harm != null)
                {
                    var tiles = AIFarmRange.Tiles(_rangeStart, K);
                    Log.Add($"FARM HOLD: {Act} at {P(T)} [{View.Index + 1}/{Tiles.Count}] R {P(_rangeStart)} k{K}: would harm {harm} [{string.Join(" ", at.ConvertAll(i => P(tiles[i])))}] — not pressed, tile skipped");
                    _rangeBefore = null; Fails.Add($"{P(T)} hold {harm}"); AvoidAdd($"hold {harm}");
                    hold = true;
                }
            }
        }
        Tr($"HoldBack {hold}"); return hold;
    }
    public void Pressed()
    {
        Tr("Pressed");
        _hitHp = -1; _hitAround = null;
        if (!Attacking) return;
        _hitAround = Snap(T - 1, 3);
        var c = At(T); if (c.Crop != 0) _hitHp = c.Hp;
    }
    // SettleRange: the press's area before / after; work counted once; a harm stops the run. True = anything changed
    bool SettleRange(bool targetDone)
    {
        if (_rangeBefore == null) return false;
        var before = _rangeBefore; _rangeBefore = null;
        bool any = false, bad = false, work = false; var dug = new List<int2>(); var wet = new List<int2>(); var har = new List<int2>(); var sown = new List<int2>();
        foreach (var kv in before)
        {
            var b = kv.Value; var a = At(kv.Key);
            if (b.Same(a)) continue;
            any = true;
            if (b.Top == Top.Ground && a.Top == Top.Dug) dug.Add(kv.Key);
            if (b.Top == Top.Dug && a.Top == Top.Watered) wet.Add(kv.Key);
            if (b.Crop != 0 && b.Ripe && a.Crop == 0) har.Add(kv.Key);
            if (b.Crop == 0 && a.Crop != 0) sown.Add(kv.Key);
            if (b.Crop != 0 && !b.Ripe && a.Crop == 0) bad = true;                      // an unripe plant gone
            if ((b.Top == Top.Dug || b.Top == Top.Watered) && a.Top == Top.Ground) bad = true;   // flattened
            if ((b.Top == Top.Floor || b.Top == Top.Rail) && a.Top == Top.Ground) bad = true;    // floor dug up
        }
        work = Act == "water" ? wet.Count > 0 : Act == "plant" ? sown.Count > 0 : dug.Count > 0 || har.Count > 0;
        if (work)
        {
            if (Act == "water") foreach (var p in wet) { _runWatered.Add(p); if (!p.Equals(T) && _counted.Add(p)) _done++; }
            else if (Act == "plant") foreach (var p in sown) { _runPlanted.Add(p); if (!p.Equals(T) && _counted.Add(p)) _done++; }
            else if (har.Count > 0) foreach (var p in har) { _runHarvested.Add(p); if (Act == "harvest" && !p.Equals(T) && _counted.Add(p)) _done++; }
            else foreach (var p in dug) { _runDug.Add(p); if (Act == "hoe" && !p.Equals(T) && _counted.Add(p)) _done++; }
        }
        if (bad) { _badStop = "범위 누름이 밭·바닥을 상하게 함 — 멈춤"; Log.Add($"FARM WARNING: press #{View.Presses} at {P(T)} R {P(_rangeStart)} k{_rangeK} — run stopped"); }
        Log.Add($"FARM PRESS #{View.Presses} {Act} at {P(T)} R {P(_rangeStart)} k{_rangeK} | target {(targetDone ? "done" : "not done")}{(any ? "" : ", no change")}");
        return any;
    }
    void SettleHit()
    {
        if (_hitAround == null) return;
        var before = _hitAround; _hitAround = null;
        // FarmSkill.SettleHit: the 3x3 read before / after, AIFarmRange.Diff; farmflow C2 (N3): the target's own crop gone
        // is its harvest (AIFarmRange.HitHarm), even when the read saw it unripe (ReadUnripe)
        var tiles = AIFarmRange.Tiles(T - 1, 3);
        var b = new AIFarmRange.Cell[9]; var a = new AIFarmRange.Cell[9];
        for (int i = 0; i < 9; i++) { b[i] = CellOf(before[tiles[i]]); a[i] = CellOf(At(tiles[i])); }
        var r = AIFarmRange.Diff(b, a);
        if ((OldHitRule ? r.UnripeGone : AIFarmRange.HitHarm(r, tiles, T)).Count == 0) return;
        _badStop = "쳐서 거두기가 이웃을 상하게 함(덜 자란 작물 사라짐) — 멈춤";
        Log.Add($"FARM WARNING: hit #{View.Presses} at {P(T)} (hit harvest) — run stopped");
    }
    public bool OldHitRule;   // c957d945's SettleHit (every unripe gone in the 3x3, the target too) — FF31's comparison
    bool HitChanged()
    {
        if (!Attacking || _hitHp < 0) return false;
        var c = At(T);
        return c.Crop == 0 || c.Hp < _hitHp;
    }
    public void SettledDone()
    {
        Tr("SettledDone");
        SettleRange(true); SettleHit();
        if (_counted.Add(T)) _done++;
        Log.Add($"SKILL: {P(T)} done after {View.Presses} press(es), {(Now - View.TileAt).ToString("0.0", CultureInfo.InvariantCulture)}s");
    }
    public bool SettleWait()
    {
        bool changed = SettleRange(false) | HitChanged();
        SettleHit();
        Tr($"SettleWait {changed}"); return changed;
    }
    public void GaveUp()
    {
        Tr("GaveUp");
        Log.Add($"SKILL: {P(T)} given up after {View.Presses} press(es): {AIFarmApproach.NoChangeCap} in a row changed nothing{(Attacking ? " (hit)" : "")}");
        Fails.Add($"{P(T)} gave up"); AvoidAdd("gave up");
    }
    // ---- farmflow C4: the size stage and the check before the press as FarmSkill answers them (Core AIFarmSizer) ----
    public AIFarmSizer Sizer;
    public readonly List<string> SizePlans = new List<string>();   // the plan note of each press (FARM PRESS's "size plan ...")
    public readonly List<(int k, int plan)> PressK = new List<(int, int)>();   // each hoe press the game did: its size and the plan's
    int _planK = -1;
    int _sizerAsked;
    AIFarmSizer.Tool SizerTool() { var t = RunTool; return new AIFarmSizer.Tool { Read = HasTool && t.Type != SlotType.None, Max = t.SizeX, Resizable = t.Resizable, Var = VarOf(t.Type), K = K }; }
    AIFarmRange.JudgeCtx SizerCtx()
    {
        var objects = new List<int2>(); foreach (var kv in _world) if (kv.Value.Object) objects.Add(kv.Key);
        bool left = Request > 0 && Selection && (Act == "hoe" || Act == "plant" && Seeder);
        return new AIFarmRange.JudgeCtx { Left = left ? Math.Max(0, Request - _done) : -1, HasWater = true, Field = Act == "hoe" ? new FallbackField(Doors, objects) : null };
    }
    FarmSize SizerSize(float now, out int rotateId, out int tool)
    {
        rotateId = 0; tool = 0;
        if (!RangeAct) return FarmSize.Ready;
        if (Sizer == null) Sizer = new AIFarmSizer(AIFarmRange.PurposeOf(Act, Seeder));
        var ht = SizerTool();
        if (!Sizer.Active(ht)) return FarmSize.Ready;
        var st = Sizer.Size(T, ht, ReadRange, SizerCtx, () => SizeObs(RunTool, Sizer.Asked, now, PressTimes.Count > 0 ? PressTimes[PressTimes.Count - 1] : -1f));
        if (!string.IsNullOrEmpty(st.Log)) Log.Add(st.Log);
        if (st.Drop) { string dl = Gate.Drop("크기가 이미 맞음", now); if (dl != null) Log.Add(dl); }
        Tr($"Size {st.Size}");
        if (st.Size == FarmSize.Turn) { rotateId = st.RotateId; tool = RunTool.Id; }
        if (st.Size == FarmSize.Skip)
        {
            Log.Add($"FARM HOLD: {Act} at {P(T)} [{View.Index + 1}/{Tiles.Count}] {(st.NoPlan ? $"size plan none ({st.Why})" : st.Why)} — not pressed, tile skipped");
            Fails.Add($"{P(T)} size {st.Why}"); AvoidAdd($"size {st.Why}");
        }
        return st.Size;
    }
    public FarmCheck Recheck(float now)
    {
        var r = FarmCheck.Press;
        if (Sizer != null && Sizer.HasPlan && RangeAct && WantK <= 0)
        {
            var plan = Sizer.Current;
            r = Sizer.Recheck(now, SizerTool(), () => ReadRange(plan.S, plan.K), SizerCtx, _placeRead, _placeStart, _placeCan, out string why);
            if (r == FarmCheck.Hold || r == FarmCheck.Skip)
                Log.Add($"FARM PRESS #{View.Presses + 1} {Act} at {P(T)} [{View.Index + 1}/{Tiles.Count}] R {P(plan.S)} k{plan.K} hold (recheck: {why}) — not pressed{(r == FarmCheck.Skip ? $", tile skipped after {AIFarmSizer.HoldMax} holds" : ", size planned again")}");
            if (r == FarmCheck.Skip) { Fails.Add($"{P(T)} recheck {why}"); AvoidAdd($"recheck {why}"); }
            if (r == FarmCheck.Press) { SizePlans.Add(plan.Note); _planK = plan.K; }
        }
        Tr($"Recheck {r}"); return r;
    }

    public void NewTile()
    {
        Tr("NewTile"); _hitHp = -1; _hitAround = null;
        if (Sizer != null && Sizer.Turning) { string dl = Gate.Drop("다음 칸으로 감", Now); if (dl != null) Log.Add(dl); }   // FarmSkill.NewTile
        Sizer?.NewTile();
        NewTiles.Add((View.Index, View.Presses, View.PressAt, View.TileAt == Now, View.TileHit, View.Reached));
    }
}
