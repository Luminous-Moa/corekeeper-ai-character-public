// AIAgents — several AI characters in one hosted world, one per chatroom member (claude, gpt, gemini, grok).
// Report: work/2026-11/2026-11-04-멤버넷-캐릭터.md (session 코어키퍼-AI-캐릭터).
//
// Each character is a real player of its own: its own thin-client world, PugNetworkInterface on 127.0.0.1:<Port> and
// connection, its own character file (AIPlayers/<world>/<Name>.json) and playerGuid (Hash("AIPlayerSpike:"+world+":"+Name)),
// its own brain/body/memory/vitals/planner state, Decisions calls and goal.
//
// How the per-character state works: the existing classes (AIBrain, AIBody, AIMemory, ...) stay static, but every
// per-character field is a static property that reads and writes AIAgent.Cur's State object (Slots[k]). The mod ticks
// each joined character inside AIAgent.Enter(agent), and chat commands run inside the addressed character's scope. Code
// that runs outside any character (Harmony patches, packet pump) looks the character up and enters it explicitly.
// Outside a scope AIAgent.Cur is Claude (the old single-AI behaviour).
using System;
using Unity.Networking.Transport;

// Slot map: every per-character State has one slot, and the number is the only link, so keep this list complete.
internal static class AISlot
{
    public const int Mod = 0;              // AIPlayerSpikeMod (stage, thin world, network)
    public const int CharacterStore = 1;   // AICharacterStore
    public const int Body = 2;             // AIBody
    public const int Brain = 3;            // AIBrain
    public const int Memory = 4;           // AIMemory
    public const int Drops = 5;            // AIDrops
    public const int Tunnel = 6;           // AITunnel
    public const int Vitals = 7;           // AIVitals
    public const int Planner = 8;          // AIPlanner
    public const int BreakSkill = 9;       // BreakSkill (AIBreakSkills.cs)
    public const int Motion = 10;          // AIMotion
    public const int Teammates = 11;       // AITeammates
    public const int Base = 12;            // AIBase
    public const int Farm = 13;            // AIFarm
    public const int Cook = 14;            // AICook
    public const int Goals = 15;           // AIGoals
    public const int BaseEdge = 16;        // AIEdge (코어-안전지대 단계 2)
    public const int PlaceGoal = 17;       // AIPlaceGoal (제작대-놓기)
    public const int LifeTree = 18;
    public const int Expedition = 19;
    public const int Travel = 20;
    public const int Smelt = 21;           // AISmelt (자동 가공)
    public const int Grave = 22;           // AIGrave (실기 D9: opening the own grave)
    public const int Detonate = 23;        // AIDetonate (폭발 벽 터뜨리기 1차, 2026-11-12)
    public const int HomePath = 24;        // AIHomePath (모드성능 S3: the home distance map)
    public const int BodyPlans = 25;       // AIBodyPlans (모드성능 S5: the body's route searches on the path worker)
    public const int BaseInside = 26;      // AIBaseInside (기지안-판정-기지범위: the last retreat point)
    public const int Count = 27;
}

public sealed class AIAgent
{
    public readonly int Index;
    public readonly string Id;            // chatroom member id: claude | gpt | gemini | grok
    public readonly string Name;          // in-game name (also the character file name and playerGuid seed)
    public readonly string CharacterGuid; // CharacterData.characterGuid of a newly created character
    public readonly ushort Port;          // thin-client interface endpoint 127.0.0.1:Port
    public readonly NetworkEndpoint Endpoint;
    // Per-character State objects, one slot per owning class (the slot map is AISlot above; each StateOf reads its slot
    // through Get<State>(AISlot.X)).
    //   Not in a slot: AIExperience (Dictionary<AIAgent, State>), AIKnowledge (Dictionary<member id, State>).
    internal readonly object[] Slots = new object[AISlot.Count];
    // The slot's State, created on first use.
    internal T Get<T>(int slot) where T : class, new() => (T)(Slots[slot] ?? (Slots[slot] = new T()));
    // 팀 문 지나기 (2026-11-15): another member's slot read without making it (null: that member has none yet)
    internal T Peek<T>(int slot) where T : class => Slots[slot] as T;

    // per-character cost of the mod's own work (brain + body tick + input), measured in AIPlayerSpikeMod
    public double TickMsSum, TickMsMax; public long TickN;

    // TEST ONLY (치트명령-이식, AITestControl): /ai hold freezes this character's calls and automatic actions; /ai tp keeps
    // its decisions waiting until the teleport has arrived. On the member, not in a slot State, so a rejoin in the same
    // game session keeps it; a game restart clears it.
    public bool Hold;
    internal bool TpPending; internal int TpX, TpZ; internal float TpSince;
    // TEST ONLY (치트모드-전투보완 1, AITestControl): /ai nodeath (CheatDeath given again every second) and /ai invincible
    // (PlayerInvincibilityCD kept true). Off when testcmds.on is gone or the world is left.
    internal bool NoDeath, Invincible; internal float NoDeathAt = -10f;
    // TEST ONLY (치트모드-전투보완 6): the tile the last test teleport (tp, arena go, arena return) aimed at, for the
    // command script's "wait tp <member>".
    internal bool TestTpSet; internal int TestTpX, TestTpZ;
    // TEST ONLY (치트모드-전투보완 2, AITestControl): /ai arena return — after a down the bag (slots 10..) is put back, the
    // own grave removed and the character teleported back to the arena spot.
    internal bool ArenaReturn, RetHpDown, RetDown, RetPending;
    internal float RetSince, RetTryAt, RetDownX, RetDownZ; internal int RetAsks;
    internal ContainedObjectsBuffer[] RetBag;   // slots ReturnBagFrom.. of the main inventory at the last frame alive
    // 검수 반영 G1: the member's own graves seen while alive (entity index and version; null = not read yet), read every
    // 0.5 s — a grave not in it at the stand-up is the grave of that down, the others are left.
    internal System.Collections.Generic.HashSet<long> RetGraves; internal float RetGravesAt = -10f;
    internal System.Collections.Generic.HashSet<long> RetEarlier;   // 재검수 R3: the own graves from before the last down (AITestControl.EarlierGrave)
    // TEST ONLY (치트모드-전투보완, 2026-11-10): the slots /ai fill filled (slot, ObjectID, amount put in) for /ai fill clear.
    internal readonly System.Collections.Generic.List<(int slot, int item, int amount)> TestFill = new System.Collections.Generic.List<(int slot, int item, int amount)>();

    private AIAgent(int index, string id, string name, string guid, ushort port)
    {
        Index = index; Id = id; Name = name; CharacterGuid = guid; Port = port;
        Endpoint = NetworkEndpoint.LoopbackIpv4.WithPort(port);
    }

    // Member table (same ids as the chatroom, lib/members.mjs). Claude keeps its old guid, name and port 7778.
    public static readonly AIAgent[] All =
    {
        new AIAgent(0, "claude", "Claude", "c1a0de0000000000000000000000a001", 7778),
        new AIAgent(1, "gpt", "ChatGPT", "c1a0de0000000000000000000000a002", 7779),
        new AIAgent(2, "gemini", "Gemini", "c1a0de0000000000000000000000a003", 7780),
        new AIAgent(3, "grok", "Grok", "c1a0de0000000000000000000000a004", 7781),
    };

    private static AIAgent _cur;
    public static AIAgent Cur => _cur ?? Outside();
    public static AIAgent InScope => _cur;   // null outside a character scope

    // TEST ONLY (refactor S7, behind AIPlayers/testcmds.on): count Cur reads outside a character scope (they fall back to
    // Claude) to list where they come from. One count line per 60 s window, written at the first such read after the window;
    // a stack only for the first 3 reads of a window (reading a stack is costly, review R11). Off: only the flag check.
    private static AIAgent Outside()
    {
        if (AITestSwitches.Test) NoteOutside();
        return All[0];
    }
    private const int OutsideWindowMs = 60000;
    private static int _outsideN, _outsideStart;
    private static bool _outsideStarted, _outsideBusy;
    private static void NoteOutside()
    {
        if (_outsideBusy) return;
        _outsideBusy = true;
        try
        {
            int now = Environment.TickCount;
            if (!_outsideStarted) { _outsideStarted = true; _outsideStart = now; }
            else if (now - _outsideStart >= OutsideWindowMs)
            {
                AIPlayerSpikeMod.Log($"TEST-ONLY Cur outside scope: {_outsideN} reads in {(now - _outsideStart) / 1000}s");
                _outsideN = 0; _outsideStart = now;
            }
            _outsideN++;
            if (_outsideN <= 3)
            {
                var st = new System.Diagnostics.StackTrace(2, false);
                var frames = new System.Collections.Generic.List<string>();
                for (int i = 0; i < st.FrameCount && frames.Count < 8; i++)
                {
                    var m = st.GetFrame(i)?.GetMethod();
                    if (m != null) frames.Add((m.DeclaringType != null ? m.DeclaringType.Name + "." : "") + m.Name);
                }
                AIPlayerSpikeMod.Log($"TEST-ONLY Cur outside scope #{_outsideN}: {string.Join(" < ", frames)}");
            }
        }
        catch { }
        finally { _outsideBusy = false; }
    }

    public struct Scope : IDisposable
    {
        internal AIAgent prev;
        public void Dispose() { _cur = prev; }
    }

    public static Scope Enter(AIAgent a)
    {
        var s = new Scope { prev = _cur };
        _cur = a;
        return s;
    }

    // A chat token naming a member: id, in-game name, CLI name or Korean name. null if none.
    public static AIAgent Find(string token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        string t = token.Trim().ToLowerInvariant();
        foreach (var a in All) if (t == a.Id || t == a.Name.ToLowerInvariant()) return a;
        switch (t)
        {
            case "클로드": return All[0];
            case "codex": case "openai": case "gpt5": case "지피티": case "챗지피티": return All[1];
            case "agy": case "제미나이": case "제미니": return All[2];
            case "그록": return All[3];
        }
        return null;
    }

    public static AIAgent ById(string id)
    {
        foreach (var a in All) if (a.Id == id) return a;
        return null;
    }

    public override string ToString() => Name;
}

// Performance of several AI characters (test aid, always on, one log line per 30 s while hosted): host frame time
// (Time.unscaledDeltaTime: the whole process, server and every thin client included), server ticks per second
// (NetworkTime.ServerTick progress in the server world), and each joined character's mod work per frame (brain + body +
// input, AIPlayerSpikeMod.Update).
public static class AIPerf
{
    private const float Window = 30f;
    private static readonly System.Collections.Generic.List<float> _dt = new System.Collections.Generic.List<float>(4096);
    private static float _start = -1f;
    private static uint _tick0;
    private static bool _tickOk;
    public static string Last = "";
    // every frame of the last few minutes (time, ms): hitches during one fight (COMBAT end line)
    private static readonly System.Collections.Generic.List<(float t, float ms)> _ring = new System.Collections.Generic.List<(float, float)>(30000);
    public static string HitchNote(float t0, float t1)
    {
        int n = 0, h25 = 0, h33 = 0, h50 = 0; float worst = 0f; double sum = 0;
        foreach (var f in _ring)
        {
            if (f.t < t0 || f.t > t1) continue;
            n++; sum += f.ms; if (f.ms > worst) worst = f.ms;
            if (f.ms > 25f) h25++; if (f.ms > 33.4f) h33++; if (f.ms > 50f) h50++;
        }
        float secs = UnityEngine.Mathf.Max(t1 - t0, 0.001f);
        return $"frames {n} ({n / secs:F0} fps, avg {(n > 0 ? sum / n : 0):F1}ms), hitches >25ms {h25} ({h25 / secs:F2}/s) >33ms {h33} >50ms {h50}, worst {worst:F0}ms";
    }

    public static void Frame(Unity.Entities.World server)
    {
        float now = UnityEngine.Time.realtimeSinceStartup;
        float dtMs = UnityEngine.Time.unscaledDeltaTime * 1000f;
        _ring.Add((now, dtMs)); if (_ring.Count > 30000) _ring.RemoveRange(0, 10000);
        // 모드성능 S0: the frame period (the preparation budget follows it from S1) and the BUDGET window's frame
        AIFrameProf.Period.Add(dtMs);
        double periodMs = AIFrameProf.Period.MedianMs;
        AIFrameProf.Budget.EndFrame(dtMs, periodMs, AIBrain.PreparationBudgetMs, AIPrepBudget.Path(periodMs));
        // 3-지연.md: a long previous frame is said with the mod work that ran in it (AIFrameProf)
        string hitch = AIFrameProf.FrameEnd(now, dtMs);
        if (hitch != null) using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log(hitch);
        string hitchPf = AIFrameProf.TakeHitchFaults();   // 재검수 R-M1: a HITCH frame's covering proc hard fault window, once its sample is there (null: one compare)
        if (hitchPf != null) using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log(hitchPf);
        if (_start < 0f) { Begin(server, now); return; }
        _dt.Add(dtMs);
        if (now - _start < Window) return;
        float secs = now - _start;
        var l = new System.Collections.Generic.List<float>(_dt); l.Sort();
        float P(float q) => l.Count == 0 ? 0f : l[UnityEngine.Mathf.Clamp(UnityEngine.Mathf.CeilToInt(q * l.Count) - 1, 0, l.Count - 1)];
        double sum = 0; foreach (var x in l) sum += x;
        uint t1 = ServerTick(server, out bool ok1);
        string tps = _tickOk && ok1 ? $"{(t1 - _tick0) / secs:F1}" : "?";
        var parts = new System.Collections.Generic.List<string>();
        int joined = 0;
        foreach (var a in AIAgent.All)
        {
            if (!AIPlayerSpikeMod.IsJoined(a)) { a.TickMsSum = 0; a.TickN = 0; a.TickMsMax = 0; continue; }
            joined++;
            parts.Add($"{a.Name} {(a.TickN > 0 ? a.TickMsSum / a.TickN : 0):F2}ms avg/{a.TickMsMax:F1}ms max");
            a.TickMsSum = 0; a.TickN = 0; a.TickMsMax = 0;
        }
        Last = $"PERF {secs:F0}s: AIs in world {joined}; frames {l.Count} ({l.Count / secs:F1} fps); frame ms avg {(l.Count > 0 ? sum / l.Count : 0):F2} p50 {P(0.5f):F2} p95 {P(0.95f):F2} p99 {P(0.99f):F2} max {P(1f):F1}; server ticks/s {tps}; {MemNote()}; mod per AI [{string.Join(", ", parts)}]; {AIFrameProf.WindowNote()}";
        using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log(Last);
        // 모드성능 S0: the frame budget window (its own line: the PERF line's end is read as the watch list) and the sync searches
        try
        {
            using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log(AIFrameProf.Budget.LineAndReset(secs) + AIFrameProf.Budget.PacingTailAndReset() + AIFrameProf.Steps.TailAndReset());   // 모드성능2 R0: + the frame pacing, + the step size bands (P7)
            // 모드성능2 R0 G0: the window's collections and allocation, and the sections' ms and bytes (the mod's Σ by section)
            using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log(AIFrameProf.GcLineAndReset(secs));
            using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log(AIFrameProf.SectionsLineAndReset(secs));
            string sync = AIFrameProf.PlanSyncLineAndReset(secs);
            if (sync != null) using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log(sync);
            // 모드성능 S3: the path worker's lanes and the home maps' asks (every window: the asks are counted with no work too)
            using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log(AIPathWorker.Window.LineAndReset(secs, AIHomePath.TailAndReset() + " | " + AIBodyPlans.TailAndReset()));
        }
        catch (System.Exception e) { AIPlayerSpikeMod.LogError("perf: budget line failed", e); }
        // 기록쓰기분리 (answer-stall.md 7): the record writer's window — a stall that moved off the main thread shows here
        try { using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log($"EXPWRITER {secs:F0}s: {AIRecords.WindowLine()}"); } catch (System.Exception e) { AIPlayerSpikeMod.LogError("records: window line failed", e); }
        // logbg (log-stall.md 7.2-3): the log writer thread's window — a C: stall that moved off the main thread shows here
        // as "longest" / "slow", and the switch poll thread's longest round
        try { using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log($"LOGQ {secs:F0}s: {AIPlayerSpikeMod.LogQ.WindowLine()}; switch poll {AIFileFlags.Watch.Count} files, longest round {AIFileFlags.Watch.TakeMaxRoundMs():F1} ms"); } catch (System.Exception e) { AIPlayerSpikeMod.LogError("log queue: window line failed", e); }
        Begin(server, now);
    }

    // 기록쓰기분리 구현 3 (report-stall.md 권고 3): "mono heap 412 MB, used 300 MB, working set 3120 MB" on the PERF line (between
    // "server ticks/s" and "mod per AI": frame-hitch/hitch.mjs reads past it); a part that cannot be read is "?"
    private static string MemNote()
    {
        string heap = "?", used = "?", ws = "?";
        try { heap = (UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() >> 20).ToString(); } catch { }
        try { used = (System.GC.GetTotalMemory(false) >> 20).ToString(); } catch { }
        try { if (AISysProbe.Memory(out _, out long w)) ws = (w >> 20).ToString(); } catch { }
        return $"mono heap {heap} MB, used {used} MB, working set {ws} MB";
    }

    // 모드성능2 R0 G0 (design-2.md 3-②): once — the game's GC settings, the section allocation counter AIFrameProf picked, and
    // Unity's frame allocation recorder ("GC Allocated In Frame", a release-player counter) when it can be read: the GCSTAT
    // lines' allocation then comes from it (every managed allocation of the frame), else from AIFrameProf's counter
    private static bool _gcSaid;
    private static Unity.Profiling.ProfilerRecorder _frameAlloc;
    private static void GcStart()
    {
        if (_gcSaid) return;
        _gcSaid = true;
        string inc = "?", slice = "?", rec = "none";
        try { inc = UnityEngine.Scripting.GarbageCollector.isIncremental ? "1" : "0"; slice = UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds.ToString(); } catch (System.Exception) { }
        try
        {
            _frameAlloc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
            if (_frameAlloc.Valid) { AIFrameProf.FrameAlloc = () => _frameAlloc.LastValue; AIFrameProf.FrameAllocSource = "recorder"; rec = "recorder"; }
        }
        catch (System.Exception e) { rec = "none (" + e.GetType().Name + ")"; }
        using (AIAgent.Enter(null)) AIPlayerSpikeMod.Log($"GCSTAT start: incremental={inc} sliceNs={slice} {AIFrameProf.AllocNote} frameAlloc={rec}");
    }

    private static void Begin(Unity.Entities.World server, float now)
    {
        GcStart();
        _start = now; _dt.Clear();
        _tick0 = ServerTick(server, out _tickOk);
    }

    private static uint ServerTick(Unity.Entities.World server, out bool ok)
    {
        ok = false;
        try
        {
            using (var q = server.EntityManager.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<Unity.NetCode.NetworkTime>()))
            {
                if (q.CalculateEntityCount() != 1) return 0;
                var nt = q.GetSingleton<Unity.NetCode.NetworkTime>();
                if (!nt.ServerTick.IsValid) return 0;
                ok = true;
                return nt.ServerTick.TickIndexForValidTick;
            }
        }
        catch { return 0; }
    }
}

// Other players on this character's own screen (the host and the other AI characters), as a human player sees them
// (work/2026-11/2026-11-04-전투안정-동료인식.md §2): the name tag, where they are, their health bar, whether they walk
// or swing (visible animation), and an enemy right next to them. Only what is inside this character's human-sized view
// (AIVision); nothing is shared between characters (no memory, no goals, no messages).
public class SeenPlayer
{
    public Unity.Entities.Entity entity;
    public string name;
    public bool isAi;            // another AI character (one of AIAgent.All)
    public Unity.Mathematics.float3 pos;
    public float dist;
    public string dir;           // 동/서/북/남 from this character
    public int health, maxHealth;
    public string doing = "";    // observable: walking (direction) / swinging / standing / down
    public string role => isAi ? "AI 동료" : "호스트";
}

public static class AITeammates
{
    private sealed class State
    {
        public readonly System.Collections.Generic.Dictionary<Unity.Entities.Entity, (Unity.Mathematics.float3 pos, float t)> last = new System.Collections.Generic.Dictionary<Unity.Entities.Entity, (Unity.Mathematics.float3, float)>();
        public System.Collections.Generic.List<SeenPlayer> seen = new System.Collections.Generic.List<SeenPlayer>();
        public float at = -1f;
        // N2: where this AI last saw the host (a human player) on its screen, for when the game value cannot be read
        public Unity.Entities.Entity hostSeen = Unity.Entities.Entity.Null; public Unity.Mathematics.float3 hostSeenPos; public float hostSeenAt = -1f; public string hostSeenName = "";
    }
    private static State StateOf(AIAgent a) => a.Get<State>(AISlot.Teammates);
    private static State S => StateOf(AIAgent.Cur);

    private static string NameOf(Unity.Entities.EntityManager em, Unity.Entities.Entity e)
    {
        string name = "";
        try { if (em.HasComponent<PlayerCustomizationCD>(e)) name = em.GetComponentData<PlayerCustomizationCD>(e).customization.name.ToString(); } catch { }
        if (string.IsNullOrEmpty(name)) try { name = em.GetComponentData<PlayerGhost>(e).onlineName.ToString(); } catch { }
        return string.IsNullOrEmpty(name) ? "이름 모름" : name;
    }
    // unusedfix-8 결함 A (AIInventory.GiveSpot.cs): a player entity's name as the game shows it (the give's near player, the one who took a put-down item)
    internal static string PlayerName(Unity.Entities.EntityManager em, Unity.Entities.Entity e) => NameOf(em, e);

    // N2 (재실기 2026-11-09): the host (the human player, not this AI nor another AI character) wherever it is — its position
    // as the game holds it (live = true), the value the mod can read although it is off this AI's screen; when no host
    // entity can be read, the last position this AI saw it at (live = false, seenAt = when). False when neither exists.
    public static bool Host(Unity.Entities.World server, Unity.Entities.Entity player, out Unity.Entities.Entity host, out Unity.Mathematics.float3 pos, out string name, out bool live, out float seenAt)
    {
        var s = S; var em = server.EntityManager;
        host = Unity.Entities.Entity.Null; pos = default; name = ""; live = false; seenAt = -1f;
        // S5 (독립 검수 2026-11-09): a follow goal names no person; with several human players the one this AI saw last (the
        // one it was following on screen) is the host while it is still in the game, never whichever the query lists first
        if (s.hostSeenAt >= 0f && s.hostSeen != player && em.Exists(s.hostSeen) && em.HasComponent<PlayerGhost>(s.hostSeen) && em.HasComponent<Unity.Transforms.LocalTransform>(s.hostSeen))
        { host = s.hostSeen; pos = em.GetComponentData<Unity.Transforms.LocalTransform>(host).Position; name = NameOf(em, host); live = true; seenAt = UnityEngine.Time.realtimeSinceStartup; return true; }
        using (var q = em.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<PlayerGhost>(), Unity.Entities.ComponentType.ReadOnly<Unity.Transforms.LocalTransform>()))
        using (var ents = q.ToEntityArray(Unity.Collections.Allocator.Temp))
            foreach (var e in ents)
            {
                if (e == player || AIPlayerSpikeMod.IsAiPlayer(e)) continue;
                host = e; pos = em.GetComponentData<Unity.Transforms.LocalTransform>(e).Position; name = NameOf(em, e); live = true; seenAt = UnityEngine.Time.realtimeSinceStartup;
                return true;
            }
        if (s.hostSeenAt < 0f) return false;
        host = s.hostSeen; pos = s.hostSeenPos; name = s.hostSeenName; seenAt = s.hostSeenAt;
        return true;
    }

    // The last list made for this character (Visible), for notes made later in the same decision.
    public static System.Collections.Generic.List<SeenPlayer> Last => S.seen;

    // ECS order matters when several hosts share the screen. Looking them up does not create member state.
    private static System.Collections.Generic.IEnumerable<(Unity.Entities.Entity entity, Unity.Mathematics.float3 pos)>
        OtherPlayers(Unity.Entities.World server, Unity.Entities.Entity player)
    {
        var em = server.EntityManager;
        using (var q = em.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<PlayerGhost>(), Unity.Entities.ComponentType.ReadOnly<Unity.Transforms.LocalTransform>()))
        using (var ents = q.ToEntityArray(Unity.Collections.Allocator.Temp))
        {
            foreach (var e in ents)
            {
                if (e == player) continue;
                yield return (e, em.GetComponentData<Unity.Transforms.LocalTransform>(e).Position);
            }
        }
    }

    private static SeenPlayer PlayerAt(Unity.Entities.EntityManager em, Unity.Entities.Entity entity, Unity.Mathematics.float3 pos,
        Unity.Mathematics.float3 me, bool isAi) => new SeenPlayer
        {
            entity = entity, pos = pos, dist = Unity.Mathematics.math.distance(pos.xz, me.xz), isAi = isAi, name = NameOf(em, entity)
        };

    private static void ReadDetails(Unity.Entities.EntityManager em, SeenPlayer sp, Unity.Mathematics.float3 me)
    {
        var v = sp.pos.xz - me.xz;
        sp.dir = Unity.Mathematics.math.abs(v.x) >= Unity.Mathematics.math.abs(v.y) ? (v.x > 0 ? "동" : "서") : (v.y > 0 ? "북" : "남");
        if (em.HasComponent<HealthCD>(sp.entity))
        {
            var health = em.GetComponentData<HealthCD>(sp.entity);
            sp.health = health.health;
            sp.maxHealth = health.maxHealth;
        }
    }

    // SQLite B will use this query for AIMemFeed.NearbyNow when recording goal-end evidence. It must leave observation state untouched.
    public static System.Collections.Generic.List<string> NearbyNames(Unity.Entities.World server, Unity.Entities.Entity player, float maxDist)
    {
        var names = new System.Collections.Generic.List<string>();
        var em = server.EntityManager;
        if (!em.Exists(player)) return names;
        var me = em.GetComponentData<Unity.Transforms.LocalTransform>(player).Position;
        var seen = new System.Collections.Generic.List<SeenPlayer>();
        var half = AIVision.PeekHalfExtents();
        foreach (var (e, p) in OtherPlayers(server, player))
        {
            if (!AIVision.CanSee(me, p.xz, half)) continue;
            var sp = PlayerAt(em, e, p, me, AIPlayerSpikeMod.IsKnownAiPlayer(e));
            ReadDetails(em, sp, me);
            seen.Add(sp);
        }
        seen.Sort((a, b) => a.dist.CompareTo(b.dist));
        foreach (var sp in seen)
            if (sp.dist <= maxDist && !(sp.maxHealth > 0 && sp.health <= 0))
                names.Add(sp.name + (sp.isAi ? "(AI)" : "(호스트)"));
        return names;
    }

    public static System.Collections.Generic.List<SeenPlayer> Visible(Unity.Entities.World server, Unity.Entities.Entity player, System.Collections.Generic.List<SeenEnemy> enemies = null)
    {
        var s = S;
        float now = UnityEngine.Time.realtimeSinceStartup;
        var res = new System.Collections.Generic.List<SeenPlayer>();
        var em = server.EntityManager;
        if (!em.Exists(player)) return res;
        var me = em.GetComponentData<Unity.Transforms.LocalTransform>(player).Position;
        foreach (var (e, p) in OtherPlayers(server, player))
        {
            if (!AIVision.CanSee(me, p.xz)) continue;
            var sp = PlayerAt(em, e, p, me, AIPlayerSpikeMod.IsAiPlayer(e));
            if (!sp.isAi) { s.hostSeen = e; s.hostSeenPos = p; s.hostSeenAt = now; s.hostSeenName = sp.name; }   // N2: the last place the host was seen
            ReadDetails(em, sp, me);
            // what can be seen: down, swinging (the swing animation), walking (moved since the last look)
            string doing;
            if (sp.maxHealth > 0 && sp.health <= 0) doing = "쓰러져 있음";
            else
            {
                bool swing = false;
                try { swing = AIMotion.Swing(server, e, out _, out _, out _); } catch { }
                string walk = "";
                if (s.last.TryGetValue(e, out var l) && now - l.t >= 0.2f && now - l.t < 3f)
                {
                    var d = p.xz - l.pos.xz;
                    float sp2 = Unity.Mathematics.math.length(d) / (now - l.t);
                    if (sp2 > 1f) walk = $"{(Unity.Mathematics.math.abs(d.x) >= Unity.Mathematics.math.abs(d.y) ? (d.x > 0 ? "동" : "서") : (d.y > 0 ? "북" : "남"))}쪽으로 걷는 중";
                }
                doing = swing ? (walk == "" ? "무기·도구를 휘두르는 중" : walk + ", 휘두르는 중") : walk == "" ? "서 있음" : walk;
            }
            if (enemies != null)
            {
                SeenEnemy ne = null; float nd = float.MaxValue;
                foreach (var en in enemies) { float dd = Unity.Mathematics.math.distance(en.pos.xz, p.xz); if (dd < nd) { nd = dd; ne = en; } }
                if (ne != null && nd <= 3f) doing += $", 적 {ne.id}이(가) {nd:F1}칸 옆에 있음";
            }
            sp.doing = doing;
            if (!s.last.TryGetValue(e, out var old) || now - old.t >= 0.3f) s.last[e] = (p, now);
            res.Add(sp);
        }
        res.Sort((a, b) => a.dist.CompareTo(b.dist));
        s.seen = res; s.at = now;
        return res;
    }

    // " 동료 Gemini 바로 옆(1.1칸) — 이 적을 치면 Gemini를 돕는 셈." for the nearest visible teammate within 3 tiles of the enemy.
    public static string NearEnemyNote(Unity.Mathematics.float3 enemyPos)
    {
        SeenPlayer best = null; float bd = float.MaxValue;
        foreach (var p in S.seen) { if (p.maxHealth > 0 && p.health <= 0) continue; float d = Unity.Mathematics.math.distance(p.pos.xz, enemyPos.xz); if (d < bd) { bd = d; best = p; } }
        return best != null && bd <= 3f ? $" {best.role} {best.name}와 {bd:F1}칸 — 이 적을 치면 {best.name}를 돕는 셈." : "";
    }

    // One line for the decision input / upper-LLM report.
    public static string Summary(System.Collections.Generic.List<SeenPlayer> l)
    {
        if (l.Count == 0) return "없음";
        var parts = new System.Collections.Generic.List<string>();
        foreach (var p in l) parts.Add($"{p.name}({p.role}) {p.dir}쪽 {p.dist:F1}칸, 체력 바 {p.health}/{p.maxHealth}, {p.doing}");
        return string.Join("; ", parts);
    }
}

// Follow a player (host or teammate) the AI can see: walk toward them, re-aim the walk as they move, done within 2.5
// tiles. One stable key per player ("follow:<entity>") so choosing it again on the next call continues it.
public class FollowSkill : AISkill
{
    private readonly Unity.Entities.Entity _who;
    private readonly string _name;
    private GotoSkill _child;
    private Unity.Mathematics.int2 _childTarget;
    private float _lastSeen;
    // N2 (재실기 2026-11-09): the follow goal's host off screen — the walk does not stop for being out of view (the position is
    // the game's value), aims at a known walkable tile near the host when the host's tile is not known (AIFollowFar.AimTile),
    // and with no readable host goes to the last seen position (`_lastKnown`).
    private readonly bool _offScreen;
    private readonly Unity.Mathematics.float3? _lastKnown;
    private Unity.Mathematics.int2 _aimFrom;
    public FollowSkill(Unity.Entities.Entity who, string name, bool offScreen = false, Unity.Mathematics.float3? lastKnown = null)
    { Name = "따라가기"; _who = who; _name = name; Key = "follow:" + who.Index; _offScreen = offScreen; _lastKnown = offScreen ? lastKnown : null; }

    private bool Where(Unity.Entities.World server, out Unity.Mathematics.float3 p)
    {
        p = default;
        var em = server.EntityManager;
        if (!em.Exists(_who) || !em.HasComponent<Unity.Transforms.LocalTransform>(_who))
        {
            if (!_lastKnown.HasValue) return false;
            p = _lastKnown.Value; return true;
        }
        p = em.GetComponentData<Unity.Transforms.LocalTransform>(_who).Position;
        return true;
    }

    public override bool Start(Unity.Entities.World server, Unity.Entities.Entity player, float now)
    {
        if (!Where(server, out var p)) { Status = SkillStatus.Failed; Reason = $"{_name}이(가) 없음"; return false; }
        _lastSeen = now;
        Facts.Add($"follow {_name} at ({p.x:F1},{p.z:F1})");
        return true;
    }

    public override BodyInput Tick(Unity.Entities.World server, Unity.Entities.Entity player, float now)
    {
        if (!Where(server, out var p)) return Finish(SkillStatus.Failed, $"{_name}이(가) 없어짐");
        var me = AIBody.Pos(server, player);
        float d = Unity.Mathematics.math.distance(me.xz, p.xz);
        if (AIVision.CanSee(me, p.xz)) _lastSeen = now;
        else if (!_offScreen && now - _lastSeen > 3f) return Finish(SkillStatus.Failed, $"{_name}이(가) 화면 밖으로 감");
        if (d <= 2.5f) return Finish(SkillStatus.Done, $"{_name} 곁에 옴({d:F1}칸)");
        if (now - StartTime > 30f) return Finish(SkillStatus.Done, $"30초 따라감, {_name}와 {d:F1}칸");
        var t = AIBody.TileOf(p);
        if (_child == null || _child.Status != SkillStatus.Running || Unity.Mathematics.math.cmax(Unity.Mathematics.math.abs(t - _aimFrom)) >= 2)
        {
            bool arrived = _child != null && _child.Status == SkillStatus.Done;
            var aim = t;
            if (_offScreen)
            {
                var mt = AIBody.TileOf(me);
                var a = AIFollowFar.AimTile((t.x, t.y), (mt.x, mt.y), (x, y) => AITravel.KnownWalkable(new Unity.Mathematics.int2(x, y)));
                if (a == null) { if (_child != null) { try { _child.Cleanup(server); } catch { } } _child = null; return Finish(SkillStatus.Failed, $"{_name} 쪽에 걸어 본 칸이 없음(({t.x},{t.y}) 둘레 {AIFollowFar.AimRadius}칸과 가는 줄 위)", SkillEnd.NoPath); }
                aim = new Unity.Mathematics.int2(a.Value.x, a.Value.y);
                // the known tile nearest the host reached and no nearer one known yet: this walk is over (the next decision chooses).
                // S5: a body that was already there did nothing — a failure for want of a known way (D5 / D16), not a 0 s "done"
                if (arrived && aim.Equals(_childTarget))
                {
                    if (_child != null) { try { _child.Cleanup(server); } catch { } } _child = null;
                    return AIFollowFar.Stood(Unity.Mathematics.math.distance(me.xz, StartPos.xz))
                        ? Finish(SkillStatus.Failed, AIFollowFar.StoodText(_name, aim.x, aim.y, d), SkillEnd.NoPath)
                        : Finish(SkillStatus.Done, AIFollowFar.ArrivedText(_name, aim.x, aim.y, d));
                }
            }
            // 호스트 문 모든 걸음 검수 1 상1: the host moved while the walk runs — the same walk is re-aimed (its navigator keeps the
            // door try, a door step under way and the owed close of a door it opened); a new walk only when none runs
            bool running = _child != null && _child.Status == SkillStatus.Running;
            if (running && _child.Retarget(server, aim, now)) { _childTarget = aim; _aimFrom = t; }
            // 호스트 문 모든 걸음 검수 2 중C: the host's tile is not known walkable now (it stands in a door tile, which the travel map
            // holds blocked): the running walk goes on to its old tile and _aimFrom stays — the next tick re-aims once the host is off it
            else if (running) { }
            else
            {
                if (_child != null) { try { _child.Cleanup(server); } catch { } }
                _child = new GotoSkill(aim, _name);
                _child.StartTime = now; _child.StartPos = me; _childTarget = aim; _aimFrom = t;
                if (!_child.Start(server, player, now)) { string r = _child.Reason; _child = null; return Finish(SkillStatus.Failed, "걷기 시작 실패: " + r); }
            }
        }
        var bi = _child.Tick(server, player, now);
        // N2: a walk that found no way keeps its end (NoPath), so the follow goal's D16 names the cells blocking the way
        if (_child.Status == SkillStatus.Failed) { string r = _child.Reason; var end = _child.End; try { _child.Cleanup(server); } catch { } _child = null; return Finish(SkillStatus.Failed, "걷기 실패: " + r, end); }
        return bi;
    }

    public override void Cleanup(Unity.Entities.World server) { if (_child != null) { try { _child.Cleanup(server); } catch { } _child = null; } }

    public override string Progress(Unity.Entities.World server, Unity.Entities.Entity player)
    {
        return Where(server, out var p) ? $"{_name}까지 {Unity.Mathematics.math.distance(AIBody.Pos(server, player).xz, p.xz):F1}칸" : $"{_name} 안 보임";
    }
}
