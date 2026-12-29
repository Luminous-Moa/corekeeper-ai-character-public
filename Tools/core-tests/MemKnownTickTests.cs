// B13 live fix G2 (2026-11-24; work/2026-11/2026-11-24-B13-실기/fix-result.md): the kinds of an observation tick go to the
// database by the live hook's path (AIMemSql.Known -> AIMemFeed.KnownTick), never through a known.json snapshot as the
// replay does (MemDbReplay.Known reads the file's seenId / heldId: there the held kinds' seen came from the file itself, so
// E1 / E2 could not see the live hook leave it out). known.json's rule is AIKnowledge.Note's: a kind in view is Seen; a kind
// in the hand or the bag is Held, and Held(id) calls Seen(id). The grants after some ticks must be the dictionaries that rule
// gives (sets, times and the seen order the bridge's DbStore.readKnown reads: known_sequence, grant_id). Real winsqlite3.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class MemKnownTickTests
{
    private static void C(bool ok, string what) => Program.Check(ok, what);
    private static AISqlite Ro(string path) => AISqlite.Open(path, create: false, readOnly: true);
    private static List<string[]> Rows(string path, string sql, params object[] a) { using (var c = Ro(path)) return c.Rows(sql, a); }

    public static void Run() { Ticks(); Wiring(); HoldWiring(); WalkingStation(); TwoTiles(); AvoidFromFile(); BeforeAttach(); ChestReadDedup(); CreatureExperience(); }

    // known.json's dictionaries by AIKnowledge.Note's rule (insertion order kept: the file's seenId order)
    private sealed class FileModel
    {
        public readonly List<(int id, long t)> seen = new List<(int, long)>(), held = new List<(int, long)>();
        public readonly List<(int id, bool held, long t)> playKinds = new List<(int, bool, long)>();   // AIKnowledge.State.playKinds
        void Seen(int id, long t) { if (id != 0 && !seen.Any(x => x.id == id)) { seen.Add((id, t)); playKinds.Add((id, false, t)); } }
        void Held(int id, long t) { if (id != 0 && !held.Any(x => x.id == id)) { held.Add((id, t)); playKinds.Add((id, true, t)); } Seen(id, t); }
        public void Note(int[] view, int[] hand, long t) { foreach (int id in view) Seen(id, t); foreach (int id in hand) Held(id, t); }
    }

    // MDB-K2: ticks with kinds only in the hand / bag (WoodMiningPick equipped, CopperBar in the bag, a lantern picked up
    // later), a kind seen first and held later (Slime), one held first and seen on the ground later (CopperBar): the
    // database's seen / held grants = known.json's seen / held
    private static void Ticks()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true);
        var f = new AIMemFeed(w, "grok");
        var names = new Dictionary<int, string> { [9] = "Slime", [10] = "WoodMiningPick", [1001] = "CopperBar", [8302] = "SmallLantern", [3000] = "SlimeBlob" };
        var seen = new HashSet<int>(); var held = new HashSet<int>(); var file = new FileModel();
        var ticks = new (int[] view, int[] hand, long t)[]
        {
            (new[] { 9, 3000 }, new[] { 10, 1001 }, 100),       // equipped pick, copper bars in the bag (never on screen)
            (new[] { 1001, 9 }, new[] { 10, 1001, 8302 }, 102), // copper bar on the ground now (already seen through the bag), a lantern picked up
            (new int[0], new[] { 0, 10, 9 }, 104),              // nothing in hand (None), a slime in the bag (seen before, held now)
        };
        foreach (var k in ticks)
        {
            f.Begin("observe"); f.KnownTick(k.view, k.hand, id => names[id], seen, held, k.t); f.End();
            file.Note(k.view, k.hand, k.t);
        }
        w.Stop(2000);
        string Grants(string type) => string.Join(" ", Rows(db, "SELECT json_extract(e.static_json, '$.object_id'), g.known_utc FROM knowledge_grants g JOIN entities e ON e.entity_id = g.target_entity WHERE g.member_id = 'grok' AND g.grant_type = ? ORDER BY g.known_sequence, g.grant_id", type).Select(r => r[0] + "@" + r[1]));
        string Model(List<(int id, long t)> l) => string.Join(" ", l.Select(x => x.id + "@" + x.t));
        string ds = Grants("seen"), dh = Grants("held"), fs = Model(file.seen), fh = Model(file.held);
        C(ds == fs, $"MDB-K2 the live hook path: the seen grants are known.json's seen — a kind only in the hand or the bag is seen at the tick it is held (AIKnowledge.Held calls Seen), in the file's order [db {ds} / file {fs}]");
        C(dh == fh, $"MDB-K2 the held grants are known.json's held [db {dh} / file {fh}]");
        C(fs.Contains("10@100") && fs.Contains("1001@100") && fs.Contains("8302@102"), "MDB-K2 (the case the replay never makes) the bag / hand-only kinds are in the seen part of the model");
    }

    // the game side: AIKnowledge.Note's Held still calls Seen (the rule KnownTick mirrors), and AIMemSql.Known hands the tick to
    // KnownTick (no held-only grant of its own)
    private static void Wiring()
    {
        string scripts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
        string kn = File.ReadAllText(Path.Combine(scripts, "AIKnowledge.cs")), hooks = File.ReadAllText(Path.Combine(scripts, "AIMemSql.Hooks.cs"));
        C(kn.Contains("void Held(ObjectID id) { if (id != ObjectID.None && !s.held.ContainsKey((int)id)) { s.held[(int)id] = unix; s.dirty = true; s.playKinds.Add(((int)id, true, unix)); } Seen(id); }"),
            "MDB-K2 AIKnowledge.Note: Held(id) calls Seen(id) — known.json's held kinds of a tick are seen too (the rule KnownTick keeps)");
        int a = hooks.IndexOf("public static void Known(AIObservation o", StringComparison.Ordinal), b = a < 0 ? -1 : hooks.IndexOf("\n    }\n", a, StringComparison.Ordinal);
        string body = a >= 0 && b > a ? hooks.Substring(a, b - a) : "";
        C(body.Contains("m.feed.KnownTick(") && !body.Contains("feed.Known(\"held\"") && !body.Contains("feed.Known(\"seen\""),
            "MDB-K2 AIMemSql.Known hands the view and the hand / bag to AIMemFeed.KnownTick (no seen / held grant of its own)");
    }

    // B13 fix (HEAD 2026-11-24, fix-result.md 6): a held member is not in a live line's audience — /ai hold's frame (AIBody.HeldTick)
    // skips the planner, so AIExperience.Tick and the play clock stop, and the file's time line calls it away; ChatExtra's Live
    // uses the same predicate the body holds by (AITestControl.HoldsBody). The scene itself: Tools/ai-bridge/test/memdb-hold.test.mjs
    private static void HoldWiring()
    {
        C(AIChatReplay.ClockRuns(true, false) && !AIChatReplay.ClockRuns(true, true) && !AIChatReplay.ClockRuns(false, false), "MDB-K3 ClockRuns: in the world and not held — a held or turned-off member's clock stops");
        string scripts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
        string exp = File.ReadAllText(Path.Combine(scripts, "AIExperience.cs")), body = File.ReadAllText(Path.Combine(scripts, "AIBody.cs")), tc = File.ReadAllText(Path.Combine(scripts, "AITestControl.cs"));
        C(exp.Contains("if (x.Live != null && AIChatReplay.ClockRuns(s.server != null, AITestControl.HoldsBody)) x.Live.Add(a.Id);")
          && body.Contains("if (AITestControl.HoldsBody) return HeldTick(server, player, now);") && tc.Contains("public static bool HoldsBody => Held && !AIDetonate.Locked;")
          && body.Split(new[] { "return HeldTick(server" }, StringSplitOptions.None).Length == 2,
            "MDB-K3 the W9 audience (AIExperience.ChatExtra) and the held frame (AIBody) read one predicate, AITestControl.HoldsBody");
    }

    // MDB-K4 (B13 재실기 R2): a station that walks — Gemini's Moolin (Cow 1300, a creature with a recipe: CanCraftObjectsBuffer)
    // seen at (34,76), 26 s later at (33,76) (AIMemory remembers the new tile at once), then (34,76) forgotten. By the live hook
    // path (AIMemSql.Changes: AIMemPresence.Due per instance and tile -> AIMemFeed.Station) the database's current stations are
    // memory.json's: (33,76) only. The old throttle (per instance alone, PresenceEverySecs 30) left the new tile out
    private static void WalkingStation()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true);
        var f = new AIMemFeed(w, "gemini"); var pres = new AIMemPresence();
        const string key = "e1.1:77:1";
        void Seen(int x, int y, long t) { f.Begin("observe"); if (pres.Due(key, x, y, t, AIMemSqlPresence)) f.Station(key, "Cow", 1300, x, y, "presence", "in_view", t); f.End(); }
        Seen(34, 76, 1000); Seen(34, 76, 1010); Seen(33, 76, 1026);
        f.Begin("observe"); f.Station(null, "Cow", 1300, 34, 76, "absence", "in_view", 1027); f.End();
        Seen(33, 76, 1040); Seen(33, 76, 1057);
        w.Stop(2000);
        string cur = string.Join(" | ", Rows(db, "SELECT x, y FROM v_station_current WHERE member_id = 'gemini' ORDER BY x, y").Select(r => r[0] + "," + r[1]));
        long looks = Rows(db, "SELECT COUNT(*) FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.kind = 'station' AND o.aspect = 'presence'")[0][0] is string n ? long.Parse(n) : -1;
        C(cur == "33,76" && looks == 3, $"MDB-K4 a walking station (Cow): its new tile written at once, the old one gone — the current stations = memory.json's [{cur}], presence looks {looks} (34,76 once, 33,76 at once and again after 30 s)");
        string hooks = File.ReadAllText(Path.Combine(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts")), "AIMemSql.Hooks.cs"));
        C(hooks.Contains("if (!m.stationPresence.Due(key, t.x, t.y, unix, PresenceEverySecs)) continue;") && hooks.Contains("m.stationPresence.Saw(Key(server, e), t.x, t.y,"),
            "MDB-K4 AIMemSql.Changes / Placed keep the station presence by instance and tile (AIMemPresence)");
    }
    // MDB-K5 (fix2-review 중요-2): an animal going back and forth between two tiles every second — each tile written once per 30 s
    // (never every tick); the map of last writes is cleared of old keys (it never grows without end)
    private static void TwoTiles()
    {
        var p = new AIMemPresence(); var writes = new List<long>();
        for (long t = 1000; t < 1060; t++) if (p.Due("cow", t % 2 == 0 ? 34 : 33, 76, t, AIMemSqlPresence)) writes.Add(t);
        C(string.Join(",", writes) == "1000,1001,1030,1031", $"MDB-K5 a station going back and forth between two tiles every second: each tile once per 30 s [{string.Join(",", writes)}]");
        var q = new AIMemPresence();
        for (int i = 0; i < 1000; i++) q.Due("k" + i, i, 0, 2000, AIMemSqlPresence);
        int before = q.Count;
        q.Due("late", 0, 0, 2200, AIMemSqlPresence);
        C(before == 1000 && q.Count == 1, $"MDB-K5 the last-write map is cleared of keys older than 30 s (1000 -> {q.Count})");
    }
    // MDB-K6 (B13 세 번째 실기, HEAD 2026-11-25): a member held the whole play never has its planner read avoid-zones.json, so the
    // attach snapshot's avoid part waited for ever (claude, round 4: 6 old zones in the file, none in the database). The attach now
    // takes the part from the file itself, read only (AvoidStore.Snapshot -> AIMemFeed.Snapshot, AIMemSql.AvoidFromFile): the
    // zones in force in the database = the file's
    private static void AvoidFromFile()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true); var f = new AIMemFeed(w, "claude");
        f.ExpEvent(1, "s", 1000, 1, "session_start", null, null, "game", "{\"play\":1}");
        string text = "{\"version\":1,\"zones\":[{\"at\":\"tile:8,-40\",\"x\":8,\"y\":-40,\"r\":12,\"why\":\"버섯인간 야수에게 쓰러짐\",\"set\":1794542340},"
            + "{\"at\":\"tile:48,-84\",\"x\":48,\"y\":-84,\"r\":12,\"why\":\"버섯인간 무리에게 쓰러짐\",\"set\":1794542272},{\"at\":\"core\",\"x\":0,\"y\":0,\"r\":3,\"why\":\"코어\",\"set\":1794542300}]}";
        var s = AvoidStore.Snapshot(text, 2000);
        f.Snapshot(s);
        var none = AvoidStore.Snapshot(null, 2000);
        // fix3-review 사소-3: the files the planner throws away whole (AvoidStore.TryRead false: another version, broken JSON, empty,
        // a zone of r < 1) — an empty part, as the planner's empty list
        var bad = new[] { text.Replace("\"version\":1", "\"version\":2"), text.Substring(0, text.Length / 2), "", "{\"version\":1,\"zones\":[{\"at\":\"tile:1,2\",\"r\":0}]}" }
            .Select(t => AvoidStore.Snapshot(t, 2000).Zones.Count).ToList();
        w.Stop(2000);
        var zones = Rows(db, @"SELECT z.source_id, json_extract(e.payload_json, '$.r') FROM entities z JOIN event_entities ee ON ee.entity_id = z.entity_id AND ee.role = 'zone' JOIN events e ON e.event_id = ee.event_id
WHERE z.kind = 'avoid_zone' AND e.member_id = 'claude' AND e.kind = 'avoid_set' ORDER BY z.source_id").Select(r => r[0] + "/" + r[1]);
        string got = string.Join(" ", zones);
        C(got == "core/3 tile:48,-84/12 tile:8,-40/12" && s.Zones.Count == 3 && none.Zones.Count == 0 && none.Part == "avoid" && bad.All(n => n == 0),
            $"MDB-K6 the attach's avoid part from avoid-zones.json itself (a member whose planner never read it): the database's zones = the file's [{got}]; no file, another version, broken JSON, empty, r 0: an empty part [{string.Join(",", bad)}]");
        string hooks = File.ReadAllText(Path.Combine(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts")), "AIMemSql.Hooks.cs"));
        C(hooks.Contains("if (m.snapAvoid && !AvoidLoaded()) AvoidFromFile(m);") && hooks.Contains("var s = AvoidStore.Snapshot(text, DateTimeOffset.UtcNow.ToUnixTimeSeconds());") && hooks.Contains("catch (Exception ex) { AIPlayerSpikeMod.LogError(\"MEMSQL: attach snapshot (avoid) not read from the file") && !hooks.Contains("AvoidSync()") && !hooks.Contains("AvoidZonesNow() ="),
            "MDB-K6 AIMemSql.AttachSnapshot takes the avoid part from the file when the planner has not read it (no AvoidSync: the planner's load order kept)");
    }
    // MDB-K7 (B13 다섯 번째 실기, HEAD 2026-11-25): the first observation tick runs before the database attaches (AIMemory.Observe →
    // AIKnowledge.Note, then AIExperience.Rec attaches) — gemini's RootPlant 8017 and grok's LarvaBossStatue 4101 / LockedCopperChest 210
    // were seen then and out of view after: in known.json, never in the database. The attach now posts what AIKnowledge noted in this
    // play before it (AIMemFeed.KnownBefore, at the notes' own times, KnownTick's rule), then the hooks go on: grants = known.json
    private static void BeforeAttach()
    {
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true);
        var names = new Dictionary<int, string> { [8017] = "RootPlant", [4101] = "LarvaBossStatue", [210] = "LockedCopperChest", [10] = "WoodMiningPick", [9] = "Slime" };
        var file = new FileModel();
        file.Note(new[] { 4101, 210 }, new[] { 10 }, 1797);                    // the tick before the attach (no database hook yet)
        var f = new AIMemFeed(w, "grok"); var seen = new HashSet<int>(); var held = new HashSet<int>(); var tiles = new HashSet<string>();
        f.KnownBefore(file.playKinds, new List<(string, long)> { ("5:1", 1797) }, id => names[id], seen, held, tiles);   // AIMemSql.AttachSnapshot
        var ticks = new (int[] v, int[] h, long t)[] { (new[] { 9 }, new[] { 10 }, 1799), (new[] { 9, 4101 }, new[] { 10 }, 1801) };   // after: the hooks
        foreach (var k in ticks) { f.Begin("observe"); f.KnownTick(k.v, k.h, id => names[id], seen, held, k.t); f.End(); file.Note(k.v, k.h, k.t); }
        w.Stop(2000);
        string Grants(string type) => string.Join(" ", Rows(db, "SELECT json_extract(e.static_json, '$.object_id'), g.known_utc FROM knowledge_grants g JOIN entities e ON e.entity_id = g.target_entity WHERE g.member_id = 'grok' AND g.grant_type = ? ORDER BY g.known_sequence, g.grant_id", type).Select(r => r[0] + "@" + r[1]));
        string Model(List<(int id, long t)> l) => string.Join(" ", l.Select(x => x.id + "@" + x.t));
        string ds = Grants("seen"), dh = Grants("held"), dt = string.Join(" ", Rows(db, "SELECT e.source_id FROM knowledge_grants g JOIN entities e ON e.entity_id = g.target_entity WHERE g.member_id = 'grok' AND g.grant_type = 'tile'").Select(r => r[0]));
        C(ds == Model(file.seen) && dh == Model(file.held) && dt == "5:1",
            $"MDB-K7 kinds noted before the attach go in at the attach at their own times, then the hooks: the grants = known.json [seen db {ds} / file {Model(file.seen)}; held db {dh} / file {Model(file.held)}; tiles {dt}]");
        string scripts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
        string kn = File.ReadAllText(Path.Combine(scripts, "AIKnowledge.cs")), hooks = File.ReadAllText(Path.Combine(scripts, "AIMemSql.Hooks.cs"));
        C(kn.Contains("s.seen[(int)id] = unix; s.dirty = true; s.playKinds.Add(((int)id, false, unix));") && kn.Contains("s.held[(int)id] = unix; s.dirty = true; s.playKinds.Add(((int)id, true, unix));")
          && kn.Contains("s.playTiles.Add((wk, unix));") && kn.Contains("s.playTiles.Add((ok, unix));") && hooks.Contains("KnownBeforeAttach(m);") && hooks.Contains("m.feed.KnownBefore(kinds, tiles, KindName, m.kindsSeen, m.kindsHeld, m.tilesKnown);"),
            "MDB-K7 AIKnowledge.Note keeps this play's new kinds / tiles, AIMemSql.AttachSnapshot posts them");
    }

    private static void ChestReadDedup()
    {
        var guard = new AIMemChestReadGuard();
        KeyValuePair<string, int> KV(string k, int n) => new KeyValuePair<string, int>(k, n);
        var idsA = new[] { 100, 200 };
        var itemsA = new[] { KV("Wood", 10), KV("CopperBar", 5) };
        var idsAUnsorted = new[] { 200, 100 };
        var itemsAUnsorted = new[] { KV("CopperBar", 5), KV("Wood", 10) };

        bool first = guard.ShouldRecord("c1", "opened", 1000, 4, -1, 18, 16, idsA, itemsA);
        bool sameSecDup = guard.ShouldRecord("c1", "opened", 1000, 4, -1, 18, 16, idsA, itemsA);
        bool sameSecUnsortedDup = guard.ShouldRecord("c1", "reread", 1000, 4, -1, 18, 16, idsAUnsorted, itemsAUnsorted);
        C(first && !sameSecDup && !sameSecUnsortedDup, "MDB-K8 AIMemChestReadGuard blocks identical chest contents in the same second");

        bool nextSec = guard.ShouldRecord("c1", "opened", 1001, 4, -1, 18, 16, idsA, itemsA);
        bool countChanged = guard.ShouldRecord("c1", "opened", 1001, 4, -1, 18, 16, idsA, new[] { KV("Wood", 9), KV("CopperBar", 5) });
        bool kindChanged = guard.ShouldRecord("c1", "opened", 1001, 4, -1, 18, 16, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        bool slotsChanged = guard.ShouldRecord("c1", "opened", 1001, 4, -1, 36, 16, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        bool freeChanged = guard.ShouldRecord("c1", "opened", 1001, 4, -1, 36, 15, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        bool tileChanged = guard.ShouldRecord("c1", "opened", 1001, 5, -1, 36, 15, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        C(nextSec && countChanged && kindChanged && slotsChanged && freeChanged && tileChanged,
            "MDB-K8 AIMemChestReadGuard allows different second, count, kind, slots, free, or tile");

        bool placed1 = guard.ShouldRecord("c1", "placed", 1001, 5, -1, 36, 15, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        bool placed2 = guard.ShouldRecord("c1", "placed", 1001, 5, -1, 36, 15, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        bool otherChest = guard.ShouldRecord("c2", "opened", 1001, 5, -1, 36, 15, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        bool otherChestDup = guard.ShouldRecord("c2", "opened", 1001, 5, -1, 36, 15, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        C(placed1 && placed2 && otherChest && !otherChestDup,
            "MDB-K8 AIMemChestReadGuard always allows via=placed and tracks chests independently");

        guard.ClearTile(5, -1);
        bool afterGone = guard.ShouldRecord("c1", "opened", 1001, 5, -1, 36, 15, new[] { 100, 300 }, new[] { KV("Wood", 9), KV("Fiber", 5) });
        C(afterGone, "MDB-K8 ClearTile resets dedup state for chests on that tile");

        string scripts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
        string hooks = File.ReadAllText(Path.Combine(scripts, "AIMemSql.Hooks.cs"));
        string bas = File.ReadAllText(Path.Combine(scripts, "AIBase.cs"));
        C(hooks.Contains("if (!m.chestReadGuard.ShouldRecord(key, via, unix, t.x, t.y, v.slots, v.free, ids, items)) return;")
          && hooks.Contains("m.chestReadGuard.ClearTile(t.x, t.y);")
          && bas.Contains("if (!_pendingNoted) { _pendingNoted = true; AIBase.NoteOpened(server, _chest); }"),
            "MDB-K8 AIMemSql.Hooks ChestRead/ChestGone and TakeSkill pending note wiring");
    }

    private static void CreatureExperience()
    {
        // 1. AICreaturePatternKey formatting and parsing parity with Tools/knowledge/pattern-keys.mjs
        C(AICreaturePatternKey.RangeKey(9201) == "range:9201" && AICreaturePatternKey.RangeKey(0) == "range"
          && AICreaturePatternKey.MortarKey(9300) == "mortar:9300" && AICreaturePatternKey.MortarKey(0) == "mortar"
          && AICreaturePatternKey.MortarFloorKey(9300) == "mortarFloor:9300" && AICreaturePatternKey.MortarFloorKey(0) == ""
          && AICreaturePatternKey.SummonKey(3004, 1) == "summon:3004:1" && AICreaturePatternKey.SummonKey(3093) == "summon:3093:0"
          && AICreaturePatternKey.PatternKeyOf(3005, "mortar:9300") == "3005:mortar:9300"
          && AICreaturePatternKey.VariantKeyOf(3001, 2, 180) == "3001:2:180",
            "MDB-K9 AICreaturePatternKey formats canonical pattern and variant keys");
        C(AICreaturePatternKey.TryParsePattern("3005:mortar:9300", out int pid, out string pat) && pid == 3005 && pat == "mortar:9300"
          && AICreaturePatternKey.TryParseKeyFast("3005:summon:3004:1", out int fcid, out CreaturePatternKind fkind, out int fa1, out int fa2)
          && fcid == 3005 && fkind == CreaturePatternKind.Summon && fa1 == 3004 && fa2 == 1
          && AICreaturePatternKey.Format(CreaturePatternKind.MortarFloor, 9300) == "mortarFloor:9300"
          && AICreaturePatternKey.TryParseVariant("3001:2:180", out int vid, out int vvar, out int vmelee) && vid == 3001 && vvar == 2 && vmelee == 180
          && !AICreaturePatternKey.TryParsePattern("bad", out _, out _) && !AICreaturePatternKey.TryParseVariant("3001:2", out _, out _, out _),
            "MDB-K9 AICreaturePatternKey parses valid pattern/variant/fast keys and rejects malformed keys");

        // 2. AIMemFeed live grants + idempotent attach ExperienceSync (preserves original seenAt, 0 new events on repeat) + SchemaVersion=6 + scope='game'
        string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true);
        var f = new AIMemFeed(w, "claude");
        var names = new Dictionary<int, string> { [3005] = "LarvaHiveBoss", [3004] = "AcidLarva", [3001] = "Larva" };

        // Live pattern-only observation ensures seen without promoting to fought
        f.SeenOne("LarvaHiveBoss", 3005, 1000);
        f.Pattern("3005:mortar:9300", 1001);
        // Live fought + variant
        f.Fought("AcidLarva", 3004, 1010);
        f.Variant("3004:1:0", 1010);

        // Attach ExperienceSync (simulates reconnect / memsql.off recovery with original seenAt + new entries)
        var syncSeen = new HashSet<int>(); var syncFought = new HashSet<int>();
        var syncPats = new HashSet<string>(StringComparer.Ordinal); var syncVars = new HashSet<string>(StringComparer.Ordinal);
        var seenList = new List<(int, long)> { (3005, 1000), (3004, 1008), (3001, 1015) };
        var foughtList = new List<(int, long)> { (3004, 1010), (3001, 1020) };
        var patList = new List<(string, long)> { ("3005:mortar:9300", 1001), ("3005:mortarFloor:9300", 1005) };
        var varList = new List<(string, long)> { ("3004:1:0", 1010), ("3001:2:180", 1020) };
        f.ExperienceSync(seenList, foughtList, patList, varList, id => names[id], syncSeen, syncFought, syncPats, syncVars);
        w.Flush(2000);
        long eventsAfterFirst = long.Parse(Rows(db, "SELECT COUNT(*) FROM events WHERE member_id = 'claude'")[0][0]);

        // Repeat ExperienceSync on reconnect with empty in-memory sets -> must insert 0 new events!
        f.ExperienceSync(seenList, foughtList, patList, varList, id => names[id], new HashSet<int>(), new HashSet<int>(), new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
        w.Stop(2000);
        long eventsAfterRepeat = long.Parse(Rows(db, "SELECT COUNT(*) FROM events WHERE member_id = 'claude'")[0][0]);

        string Grants(string type) => string.Join(" ", Rows(db,
            "SELECT e.kind || '/' || e.scope || '/' || e.source_id || '@' || g.known_utc FROM knowledge_grants g JOIN entities e ON e.entity_id = g.target_entity WHERE g.member_id = 'claude' AND g.grant_type = ? ORDER BY g.known_utc, e.source_id", type).Select(r => r[0]));
        string gSeen = Grants("seen"), gFought = Grants("fought"), gPat = Grants("pattern"), gVar = Grants("variant");
        C(gSeen == "object_kind/game/LarvaHiveBoss@1000 object_kind/game/AcidLarva@1008 object_kind/game/Larva@1015"
          && gFought == "object_kind/game/AcidLarva@1010 object_kind/game/Larva@1020"
          && gPat == "creature_pattern/game/3005:mortar:9300@1001 creature_pattern/game/3005:mortarFloor:9300@1005"
          && gVar == "creature_variant/game/3004:1:0@1010 creature_variant/game/3001:2:180@1020"
          && eventsAfterRepeat == eventsAfterFirst,
            $"MDB-K9 creature experience grants in SQLite (scope='game', original seenAt preserved, repeat attach sync inserts 0 events [{eventsAfterFirst}->{eventsAfterRepeat}]) [seen={gSeen}; fought={gFought}; pat={gPat}; var={gVar}]");

        // 3. Source wiring verification for AIKnowledge, AIMemSql.Hooks, AIReportGather, AIExperience, AICombatSense, AICombatBossRead, AICombatScriptSkill
        string scripts = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Assets", "AIPlayerSpike", "Scripts"));
        string kn = File.ReadAllText(Path.Combine(scripts, "AIKnowledge.cs"));
        string hooks = File.ReadAllText(Path.Combine(scripts, "AIMemSql.Hooks.cs"));
        string rg = File.ReadAllText(Path.Combine(scripts, "AIReportGather.cs"));
        string exp = File.ReadAllText(Path.Combine(scripts, "AIExperience.cs"));
        string sense = File.ReadAllText(Path.Combine(scripts, "AICombatSense.cs"));
        string boss = File.ReadAllText(Path.Combine(scripts, "AICombatBossRead.cs"));
        string skill = File.ReadAllText(Path.Combine(scripts, "AICombatScriptSkill.cs"));
        C(kn.Contains("NoteFought(ObjectID id") && kn.Contains("NotePatternFast(ObjectID id") && kn.Contains("NoteVariant(ObjectID id")
          && kn.Contains("AllExperience(")
          && hooks.Contains("m.feed.ExperienceSync(seenExp, fought, patterns, variants, KindName, m.kindsSeen, m.kindsFought, m.patternsKnown, m.variantsKnown);")
          && rg.Contains("AIKnowledge.Save(false);")
          && exp.Contains("AICombatExperience.Tick(server, player, now);")
          && sense.Contains("AICombatExperience.ObserveCombatSense(em, player, st);")
          && boss.Contains("AICombatExperience.ObserveBossFrame(em, me, boss.E, boss.Id, bossPos, curState, frame.BossEnraged, frame.BossJustTeleported);")
          && skill.Contains("AICombatExperience.NotePlayerMeleeHit(em, target.E);"),
            "MDB-K9 creature experience hooks wired across AIKnowledge, AIMemSql.Hooks, AIReportGather, AIExperience, AICombatSense, AICombatBossRead, and AICombatScriptSkill");

        // 4. CE-1 source wiring verification for visible ally combat observation, reconnect reset, and multiplayer melee hit attribution
        string ce = File.ReadAllText(Path.Combine(scripts, "AICombatExperience.cs"));
        int nearIdx = skill.IndexOf("if (HasOtherPlayerNear(server, player, target.Pos, 2.5f))", StringComparison.Ordinal);
        int nearRetIdx = nearIdx >= 0 ? skill.IndexOf("return;", nearIdx, StringComparison.Ordinal) : -1;
        string nearBlock = (nearIdx >= 0 && nearRetIdx > nearIdx) ? skill.Substring(nearIdx, nearRetIdx - nearIdx) : "";
        int nonMeleeIdx = ce.IndexOf("private static bool IsNonMeleeAttackState(", StringComparison.Ordinal);
        int nonMeleeEnd = nonMeleeIdx >= 0 ? ce.IndexOf("\n    }", nonMeleeIdx, StringComparison.Ordinal) : -1;
        string nonMeleeBlock = (nonMeleeIdx >= 0 && nonMeleeEnd > nonMeleeIdx) ? ce.Substring(nonMeleeIdx, nonMeleeEnd - nonMeleeIdx) : "";
        C(ce.Contains("CollectVisibleAllies(")
          && ce.Contains("ProcessVisibleAllyAttackers(")
          && ce.Contains("public static void ResetCurrent()")
          && ce.Contains("internal static bool IsAllyPlayer(")
          && ce.Contains("LandRegistered")
          && ce.Contains("private struct AllyHurtCursor")
          && ce.Contains("public float LastTickAt = -1f;")
          && ce.Contains("if (trk.LastTickAt > 0f && now - trk.LastTickAt > 1.0f)")
          && ce.Contains("tick <= dmgTick && dmgTick - tick <= 2")
          && nonMeleeBlock.Contains("StateID.HydraBossBuriedCombat")
          && exp.Contains("AICombatExperience.ResetCurrent();")
          && nearBlock.Contains("AICombatExperience.NotePlayerMeleeHit(em, target.E);")
          && nearBlock.Contains("Unity.Transforms.LocalTransform"),
            "CE-1 visible ally observation, gap reset, non-melee states, reconnect reset, and multiplayer melee hit attribution wiring");
    }
    private const double AIMemSqlPresence = 30;   // AIMemSql.PresenceEverySecs (AIMemSql is not in the core tests)
}
