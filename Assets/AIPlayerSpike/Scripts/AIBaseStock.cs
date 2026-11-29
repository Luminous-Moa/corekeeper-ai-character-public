// AIBaseStock (game side) — 기지 자원 동기화 K2b (2026-11-14, work/2026-11/2026-11-14-기지자원동기화/design.md 개정 1 1-2 · 2-1 · 3 · 6,
// impl-k1.md 7절; session 코어키퍼-AI-캐릭터). The rules are Unity-free in Core/AIBaseStock.cs (core-tests BSTK · BSTT).
//
// Only while AIPlayers/basestock.on exists (AITestSwitches.BaseStock): every entry point below returns at once without it, and
// every call site is behind the switch too (core-tests BSTT-wiring), so without the file nothing here runs and nothing is read.
// - ReadDue (R1: before the report's team field, AIPlanReport; R2: PlanWorldNow's first line): every base whose last ask is 2 s
//   old (or the base list changed, or never asked) is read — one query of the chest-kind entities, the buffer of a chest read
//   only when its tile is of a base due (G5). Loaded (R5, share-review-k2 고칠 것 1): the players' KeepAreaLoadedCD circles
//   (Core/AILoadArea) — the base when one start circle holds its whole disk, a row counted missed only when its tile is in a start
//   circle; loaded but not one chest found: kept (Apply's safety). A base not loaded keeps its last values (Stale).
//   K5 결함 2 (live-k5/cause.md, 2026-11-15): the query takes Disabled chests too (the game disables a chest 109 tiles from every
//   PlayerGhost.cameraPosition; 2A), and a miss — and the none-found safety's count — needs the tile / the base in an enable circle
//   (Core AILoadArea.EnableRadius round a cameraPosition, EnablePoints) held as the immediate one (2B).
// - ReadView / ReadOne (R3a: AIBase.NoteOpened, R3b: AIBase.NoteButtonChests before its memory filter, R3c:
//   AIInventory.ShareTakeCap): that chest alone, read again at once.
// - Every chest read clears the 'just taken' records of it, whoever made them (ShareRegistry.ChestRead, review R1): the table
//   shows it now.
// - Upload (UploadMemory, #28): a member's memory of a base chest does not go to the board once that base was read (the table
//   is the base chests' one source); before that it fills the table (Seed, R8). Gone (NoteGone, #32 / G2): a base chest a member
//   saw gone is read again at the next R1 / R2 instead of leaving the board.
// - The table's row facts (Live, ReadMs, Missed, Seeded) stay in State (impl-k1.md 7.1), not on BoardChest; AIShare.BaseChestRows
//   gives copies with them (G3).
// - Cost: AIFrameProf "basestock.read" (R1 · R2) and "basestock.one" (R3).
using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public static class AIBaseStockReader
{
    public static readonly BaseStockState State = new BaseStockState();
    private static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private static string Who => AIAgent.Cur != null ? AIAgent.Cur.Name : "";

    // which base a tile is of: the one base judgement (AIShareBases.InBase through Core AIBaseStock.BaseOf = IndexAt's order); null: none
    public static string BaseOf(int x, int y) => AIBaseStock.BaseOf(AIShare.SharedBases(), null, x, y);

    private static BoardChest Row(AIBase.ChestView v, int2 t)
    {
        var r = new BoardChest { Key = AIPlaces.ObjectId("chest", v.id.ToString(), t.x, t.y), X = t.x, Y = t.y, Opened = true, Free = v.free, Slots = v.slots };
        foreach (var kv in v.items) r.Items[kv.Key.ToString()] = kv.Value;
        return r;
    }

    // ---- R1 · R2
    public static void ReadDue(World server, string why)
    {
        if (!AITestSwitches.BaseStock || server == null) return;
        try { using (AIFrameProf.S("basestock.read")) Read(server, why, false); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: read failed (the table keeps its last values)", e); }
    }
    private static void Read(World server, string why, bool force)
    {
        var bases = AIShare.SharedBases(); long now = NowMs;
        var due = new List<ShareBase>(); var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in bases) if (force || AIBaseStock.Due(State, b.Id, now)) { due.Add(b); ids.Add(b.Id); }
        if (due.Count == 0) return;
        var read = new Dictionary<string, List<BoardChest>>(StringComparer.Ordinal);
        foreach (var id in ids) read[id] = new List<BoardChest>();
        var disabled = new Dictionary<string, int>(StringComparer.Ordinal);
        var em = server.EntityManager;
        // K5 결함 2A (live-k5/cause.md 2-2 · 2-5): a chest further than 109 tiles from every PlayerGhost.cameraPosition is Disabled by the
        // game's DisableEntitiesSystem — the entity and its buffer stay, a default query leaves it out; so the query takes Disabled ones too
        // (as AIPlayerSpikeMod.LogAllServerPlayers). A destroyed entity is in no query (AIBase.View leaves out EntityDestroyedCD).
        var desc = new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<InventoryAutoTransferEnabledCD>(), ComponentType.ReadOnly<LocalTransform>() },
            Options = EntityQueryOptions.IncludeDisabledEntities,
        };
        using (var q = em.CreateEntityQuery(desc))
        using (var ents = q.ToEntityArray(Allocator.Temp))
            foreach (var e in ents)
            {
                var t = AIBody.TileOf(em.GetComponentData<LocalTransform>(e).Position);
                string id = BaseOf(t.x, t.y);
                if (id == null || !ids.Contains(id)) continue;   // G5: the buffer only of a chest of a base being read
                var v = AIBase.View(server, e, float3.zero);
                if (v == null) continue;
                read[id].Add(Row(v, t));
                if (em.HasComponent<Disabled>(e)) { disabled.TryGetValue(id, out int dn); disabled[id] = dn + 1; }
            }
        // share-review-k2 고칠 것 1: what the server keeps loaded is the union of the players' KeepAreaLoadedCD circles (Core/AILoadArea);
        // the sub map (AITileReader.Loaded) stays on the server when the chunks' entities are gone, so it is no load test
        var circles = Circles(server); var cams = EnablePoints(server);
        NoteHold(circles, cams, now);
        // share-review-k2 N1 · the loading delay: a row is counted missed only when its tile has been inside an immediate circle (no load
        // cap) for LoadHold.HoldMs; the base is settled the same way (the none-found safety lets go after ZeroReadsToTrust reads then).
        // K5 결함 2B: and inside an enable circle (AILoadArea.EnableRadius round a PlayerGhost.cameraPosition) for the same hold — out of
        // every enable circle a chest is Disabled, so a miss there is not counted even if 2A failed to read it (nobody near: nobody took it)
        Func<int, int, bool> tileMiss = (x, y) => AILoadArea.TileIn(circles, x, y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, x, y) && Hold.Held($"tile:{x},{y}", now);
        foreach (var b in due)
        {
            var was = State.Get(b.Id); bool wasStale = was != null && was.Stale, wasRead = was != null && was.Read;
            bool loaded = AILoadArea.BaseIn(circles, AIBaseArea.ShareBox(b), b.X, b.Y, AIShareRules.BaseChestRadius);   // the whole base inside one start circle (C8: its range's box inside the circles)
            bool settled = Hold.Held("base:" + b.Id, now);
            var rows = read[b.Id];
            disabled.TryGetValue(b.Id, out int off);
            var res = AIBaseStock.Apply(AIShare.Board, State, b.Id, rows, loaded, tileMiss, BaseOf, now, settled, off);
            if (!res.Unloaded) foreach (var r in rows) AIShare.Registry.ChestRead(r.Key);   // review R1
            _disabledWas.TryGetValue(b.Id, out int offWas); _disabledWas[b.Id] = res.Unloaded ? offWas : off;
            if (res.RevUp || res.Missed.Count > 0 || res.Unloaded != wasStale || !wasRead && !res.Unloaded || force || !res.Unloaded && off != offWas)
                AIPlayerSpikeMod.Log($"{res.Log}{(res.NoneFound || res.Added.Count > 0 ? $" cams {CameraWords(server)}" : "")} [{why}{(Who != "" ? ", " + Who : "")}]");
        }
    }
    // the disabled count of each base's last read, so a read line shows when it changes (live-k5: S4 '(1 disabled)')
    private static readonly Dictionary<string, int> _disabledWas = new Dictionary<string, int>(StringComparer.Ordinal);

    // '몇 초 이어진 뒤' (Core LoadHold): every base disk and every table row tile, looked at once a second (Watch, from AIShare.Tick) and
    // at every read, inside an immediate circle and an enable circle (K5 결함 2B) or not
    public static readonly LoadHold Hold = new LoadHold();
    private static long _watchAt;
    private static void NoteHold(List<LoadCircle> circles, List<(float X, float Y)> cams, long now)
    {
        foreach (var b in AIShare.SharedBases()) { var box = AIBaseArea.ShareBox(b); Hold.Note("base:" + b.Id, AILoadArea.BaseIn(circles, box, b.X, b.Y, AIShareRules.BaseChestRadius, LoadRing.Immediate) && AILoadArea.EnableBaseIn(cams, box, b.X, b.Y, AIShareRules.BaseChestRadius), now); }   // C8: a base with a range by its box
        foreach (var c in AIShare.Board.Chests.Values) if (BaseOf(c.X, c.Y) != null) Hold.Note($"tile:{c.X},{c.Y}", AILoadArea.TileIn(circles, c.X, c.Y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, c.X, c.Y), now);
    }
    public static void Watch(World server)
    {
        if (!AITestSwitches.BaseStock || server == null) return;
        RangeWatch();
        long now = NowMs;
        if (now - _watchAt < 1000 && now >= _watchAt) return;
        _watchAt = now;
        try { using (AIFrameProf.S("basestock.watch")) NoteHold(Circles(server), EnablePoints(server), now); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: load watch failed", e); }
    }

    // every KeepAreaLoadedCD entity's circles round its tile (UnloadToSerializeWorldSystem: Position.RoundToInt2() = AIBody.TileOf)
    public static List<LoadCircle> Circles(World server)
    {
        var l = new List<LoadCircle>();
        var em = server.EntityManager;
        using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<KeepAreaLoadedCD>(), ComponentType.ReadOnly<LocalTransform>()))
        using (var ents = q.ToEntityArray(Allocator.Temp))
            foreach (var e in ents)
            {
                var k = em.GetComponentData<KeepAreaLoadedCD>(e); var t = AIBody.TileOf(em.GetComponentData<LocalTransform>(e).Position);
                l.Add(new LoadCircle(t.x, t.y, k.KeepLoadedRadius, k.StartLoadRadius, k.ImmediateLoadRadius));
            }
        return l;
    }
    // K5 결함 2B: the centres of the game's enable circles — every PlayerGhost's cameraPosition (x, z), by the default query as
    // DisableEntitiesSystem's own (enabled players only: one who left is Disabled and gives no circle)
    public static List<(float X, float Y)> EnablePoints(World server)
    {
        var l = new List<(float X, float Y)>();
        var em = server.EntityManager;
        using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<PlayerGhost>()))
        using (var ents = q.ToEntityArray(Allocator.Temp))
            foreach (var e in ents) { var c = em.GetComponentData<PlayerGhost>(e).cameraPosition; l.Add((c.x, c.y)); }
        return l;
    }
    // the diagnostic of live-k5/cause.md 2-4 (the one 'new' at 150 tiles): every PlayerGhost.cameraPosition with its name,
    // "[Claude (-82.0,32.0) · Host (-230.0,32.0)]"
    private static string CameraWords(World server)
    {
        try
        {
            var em = server.EntityManager; var parts = new List<string>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<PlayerGhost>()))
            using (var ents = q.ToEntityArray(Allocator.Temp))
                foreach (var e in ents)
                {
                    var c = em.GetComponentData<PlayerGhost>(e).cameraPosition;
                    string name = em.HasComponent<PlayerCustomizationCD>(e) ? em.GetComponentData<PlayerCustomizationCD>(e).customization.name.ToString() : "?";
                    parts.Add($"{name} ({AIFmt.F(c.x, 1)},{AIFmt.F(c.y, 1)})");
                }
            return $"[{string.Join(" · ", parts)}]";
        }
        catch (Exception e) { return $"[? {e.GetType().Name}]"; }
    }

    // ---- R3a · R3b · R3c: one chest, at once
    public static void ReadView(AIBase.ChestView v, string why)
    {
        if (!AITestSwitches.BaseStock || v == null) return;
        try
        {
            using (AIFrameProf.S("basestock.one"))
            {
                var t = AIBody.TileOf(v.pos);
                if (BaseOf(t.x, t.y) == null) return;
                var row = Row(v, t);
                var res = AIBaseStock.ApplyOne(AIShare.Board, State, row, BaseOf, NowMs);
                AIShare.Registry.ChestRead(row.Key);   // review R1
                if (res.Log != "") AIPlayerSpikeMod.Log($"{res.Log} [{why}{(Who != "" ? ", " + Who : "")}]");
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: one chest read failed", e); }
    }
    public static void ReadOne(World server, Entity chest, string why)
    {
        if (!AITestSwitches.BaseStock || server == null || chest == Entity.Null) return;
        AIBase.ChestView v = null;
        try { if (server.EntityManager.Exists(chest)) v = AIBase.View(server, chest, float3.zero); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: one chest view failed", e); return; }
        ReadView(v, why);
    }
    public static void ReadChests(World server, List<Entity> chests, string why)
    {
        if (!AITestSwitches.BaseStock || chests == null) return;
        foreach (var e in chests) ReadOne(server, e, why);
    }

    // ---- the board's other writers (#28, #32, R6)
    // UploadMemory: true when this memory row of a base chest is the table's business (seeded before the base's first read,
    // else left out); false: put it on the board as before (a chest of no base)
    public static bool Upload(BoardChest bc)
    {
        if (!AITestSwitches.BaseStock || bc == null) return false;
        try   // share-review-k2 고칠 것 2: UploadMemory runs unguarded inside AIShare.Tick — a failure here puts the row on the board as before
        {
            var way = AIBaseStock.UploadWayOf(State, BaseOf, bc.X, bc.Y, out string id);
            if (way == AIBaseStock.UploadWay.Put) return false;
            if (way == AIBaseStock.UploadWay.Seed)
            {
                var res = AIBaseStock.Seed(AIShare.Board, State, id, new[] { bc }, BaseOf);
                if (res.RevUp) AIPlayerSpikeMod.Log($"BASESTOCK base {id}: never read, {bc.Key} seeded from {bc.SeenBy}'s memory, rev {res.Rev}");
            }
            return true;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: upload failed (the memory row goes on the board as before)", e); return false; }
    }
    // NoteGone: true when key is a base chest — not off the board; its base is read at the next R1 / R2 (missed there if gone)
    public static bool GoneIsReread(string key)
    {
        if (!AITestSwitches.BaseStock) return false;
        if (!AIBaseStock.GoneReread(State, key, BaseOf, out string id)) return false;
        AIPlayerSpikeMod.Log($"BASESTOCK base {id}: {key} seen gone by {Who} — read again at the next report / plan (not dropped from the board)");
        return true;
    }
    // 기지범위 C8 + basestock (검수 c8bstk 확인 2): the shared range snapshot (AIBaseArea.ShareNow) is another reference — BaseOf may
    // answer otherwise, as when the base list changes: rows now of no base go, every base is read at the next R1 / R2 (R6). Looked at
    // every frame from Watch (game thread); the first look with no range does nothing.
    private static object _rangeSeen;
    private static void RangeWatch()
    {
        if (!AITestSwitches.BaseStock) return;
        var share = AIBaseArea.ShareNow;
        if (ReferenceEquals(share, _rangeSeen)) return;
        _rangeSeen = share;
        try
        {
            var gone = AIBaseStock.Prune(AIShare.Board, State, BaseOf);
            AIPlayerSpikeMod.Log($"BASESTOCK base range changed: {(gone.Count > 0 ? $"{gone.Count} rows of no base dropped ({string.Join(" ", gone)})" : "no row dropped")}; every base read at the next report / plan");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: range prune failed", e); }
    }
    // AIShare.BasesChanged: rows now of no base go, every base is read at the next R1 / R2 (R6)
    public static void BasesChanged()
    {
        if (!AITestSwitches.BaseStock) return;
        try
        {
            var gone = AIBaseStock.Prune(AIShare.Board, State, BaseOf);
            AIPlayerSpikeMod.Log($"BASESTOCK bases changed: {(gone.Count > 0 ? $"{gone.Count} rows of no base dropped ({string.Join(" ", gone)})" : "no row dropped")}; every base read at the next report / plan");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: prune failed", e); }
    }
    // the switch file went away (design.md 6): the table's rows leave the board; the members' next uploads put back what they remember
    public static void SwitchedOff()
    {
        try { var gone = AIBaseStock.DropTable(AIShare.Board, State); AIPlayerSpikeMod.Log($"BASESTOCK off: {gone.Count} table rows left the board"); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: drop failed", e); }
    }

    // K4 (design.md 5장): the chars of team.base and chests in one report, for the S5 comparison with the switch off (the SHARE line
    // has the team field's own counts)
    public static void NoteReportSize(int reportId, string teamJson, string baseFields)
    {
        if (!AITestSwitches.BaseStock) return;
        try
        {
            int chests = AIBaseStock.FieldChars(baseFields, "\"chests\":["), team = AIBaseStock.FieldChars(teamJson, "\"base\":[");
            AIPlayerSpikeMod.Log($"BASESTOCK {Who}: report #{reportId} team.base {team} chars, chests {chests} chars, sum {team + chests}");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: report size failed", e); }
    }

    // ---- TEST ONLY /ai basestock [read] (behind testcmds.on like /ai share): the table as it is; read: read every base now
    public static void Command(World server, Entity player, string[] parts)
    {
        bool readNow = parts.Length > 2 && parts[2] == "read";
        if (parts.Length > 3 || parts.Length == 3 && !readNow) { AIPlayerSpikeMod.Reply("[시험용] 사용법: /ai basestock [read]"); return; }
        if (!AITestSwitches.BaseStock) { AIPlayerSpikeMod.Reply("[시험용] 기지 자원 표: 꺼짐(AIPlayers/basestock.on 없음) — 게시판 상자 행은 멤버 기억에서 옴"); return; }
        if (readNow)
            try { using (AIFrameProf.S("basestock.read")) Read(server, "command", true); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("basestock: read failed", e); }
        long now = NowMs; var bases = AIShare.SharedBases(); var rows = AIBaseStock.Rows(AIShare.Board, State, BaseOf);
        var lines = new List<string> { $"[시험용] 기지 자원 표: 켬, 행 {rows.Count}, 전체 rev {State.Rev}" };
        foreach (var b in bases)
        {
            var s = State.Get(b.Id); int n = rows.FindAll(r => r.Base == b.Id).Count;
            lines.Add($"{b.Label} {b.Id}: {AIBaseStock.Head(n, s, now)}, rev {s?.Rev ?? 0}{(s != null && s.Forced ? ", 다음에 읽음(기지 바뀜)" : "")}");
        }
        int shown = 0;
        foreach (var r in rows)
        {
            if (shown++ >= 12) { lines.Add($"… {rows.Count - 12}개 더(Player.log)"); break; }
            lines.Add($"  {r.Row.Key} {(r.Live ? "읽음" : r.Seeded ? "기억 값" : "기억 행")}{(r.Missed > 0 ? $" 못 찾음 {r.Missed}" : "")}: {AIShareBoard.ChestState(r.Row, r.Live ? AIBaseStock.Ago(now, r.ReadMs) : "")}");
        }
        foreach (var l in lines) AIPlayerSpikeMod.Reply(l);
        AIPlayerSpikeMod.Log($"TEST-ONLY basestock: {string.Join(" | ", lines)} | all rows: {string.Join(" · ", rows.ConvertAll(r => $"{r.Row.Key}{(r.Live ? "" : r.Seeded ? " seeded" : " memory")} m{r.Missed}"))}");
    }
}
