// Scene recording in normal play (scene replay 설계 3판 2.1, 2.10, 3.6; S0). Every sent decision request becomes one
// scene line (AIScene) in AIPlayers/scenes/<world hash>/scenes-<time>-<build>.jsonl.gz, followed by its event lines
// (answer …). On by default; AIPlayers/scenes.off turns it off. The main thread only copies the request's parts into a
// scene object and queues it (Capture); one background thread seals it (body hash), compares the Core request frame
// with the sent body (the JSON shadow: the game still sends AIBrain.BuildJsonSteps's body), round-trips a sample through
// the reader and Verify, and writes gzip (a new gzip member every MemberEvery lines, so a killed game loses at most the
// open member). The scenes folder is kept under 2 GB by deleting the oldest play files (only scenes/<world>/ play
// files; scenes/ref/ is never deleted). A play ends at leaving the world or the mod shutdown: SCENE-STATS goes into the
// file ({"ev":"stats"}) and the Player.log. Background messages reach the log on the main thread (Pump).
// S0 live run (중단판 분석): an observation's frozen S and M fields are queued at once (CaptureState) and made into
// texts and state / memory journal revisions here (AIWState.Process), in capture order, before any scene that names them.
// TEST ONLY (with testcmds.on): scenes-cap-mb.txt sets a small cap (MB) to try the deletion; fmtprobe.on writes the
// number-text cross check once (AIFmtProbe: this game's Mono ToString against AIFmt) to scenes/ref/fmt-game-<build>.txt.
// S0w (설계 3판 2.3, 2.5, 2.10, 3.5): the scene's W gets the wide snapshot (AIWCapture: "s:" state fields, "w." facts,
// the view's tiles, memRev); the journals' revision lines ({"j":"mem"|"tile"}, AIJournal) are queued when they close (at
// the observation, at the send) and written in that order, so every scene comes after the revisions it names; the
// state defaults ({"j":"sdef"}) and, when a play file starts in a world already recorded, the journals' whole state
// (reset lines from the writer's mirror) open each file, so a file replays alone. Calculation records ({"calc":…},
// 2.5 (나)) and the reference files (scenes/ref/settings-<rev>.json, data-<hash>.json: the settings and the game data
// names the header's settingsRev / dataHash point to) are written by the same thread. The round trip replays through
// the mirror of the journals.
// S0 code review: a journal line the queue has to drop resyncs that journal (F3: the next observation writes a reset
// line) and marks the scenes captured across it journal-gap(drop); a scene carries the game's journal hashes (F9, W.hash),
// the code's wired areas and the game version (F8); the live journals and the mirror keep a bounded history (F6); the
// stats line has the per-preparation main-thread total, the writer's busy share, the hooks' time and the memory (M2);
// reference files are written whole (S4); the world settings file is read again only when it changed (S5); a new play
// file starts with the recent calculation records too (S6); an event line after a writer error reopens the file (S11).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using PugTilemap;
using UnityEngine;

public static class AISceneLog
{
    public const long DefaultCapBytes = 2L << 30;
    public const int MemberEvery = 32, RoundTripEvery = 8, RetentionEvery = 200;

    sealed class Item
    {
        public AIScene Scene;
        public AIWCapture Capture;   // S0w: the scene's wide snapshot (its text is made here)
        public List<KeyValuePair<string, string>> Pre;   // the scene's pre-assembly (kind, key) list, hashed here (C.pre)
        public string Line;          // an event line
        public AIJournal.Line JLine; // S0w: a journal revision
        public AICalcRecord Calc;    // S0w: a calculation record
        public string CalcAgent; public long CalcSeq;   // S0 live run: the agent's last capture when the calculation began (its memRev)
        public AIWCapture CapState;  // S0 live run: an observation's frozen S and M fields (the writer makes the journals' revisions)
        public string RefName, RefText;   // S0w: a reference file (scenes/ref/<name>), written once
        public string Dir, World;    // where the scene's play file goes
        public bool Close; public string Why;
        public long Enqueued;
    }

    // ---- S0w: previous-scene references (2.7): a choice → "<scene id>|<key>", a running action → its choice's
    static readonly ConditionalWeakTable<AICandidate, string> _candRef = new ConditionalWeakTable<AICandidate, string>();
    static readonly ConditionalWeakTable<AISkill, string> _skillRef = new ConditionalWeakTable<AISkill, string>();
    /// <summary>The scene a choice was offered in, "<scene id>|<key>" (null: not offered in a recorded scene).</summary>
    public static string RefOf(AICandidate c) => c != null && _candRef.TryGetValue(c, out var r) ? r : null;
    public static string RefOfSkill(AISkill s) => s != null && _skillRef.TryGetValue(s, out var r) ? r : null;
    /// <summary>An action started from a choice (AIBrain.Start): the action names the choice's scene.</summary>
    public static void NoteSkillFrom(AISkill s, AICandidate c)
    {
        try { string r = RefOf(c); if (s != null && r != null) { _skillRef.Remove(s); _skillRef.Add(s, r); } } catch { }
    }

    // ---- S0w: the settings revision and the data table (main thread, Refresh)
    public static string SettingsRev { get; private set; } = "";
    public static string DataTableHash { get; private set; } = "";
    static string _settingsText;
    static float _settingsAt = -10f;
    static List<KeyValuePair<string, string>> _sdef;
    static string _lastWorld;

    static readonly object _lock = new object();
    static readonly Queue<Item> _q = new Queue<Item>();
    static readonly Queue<string> _logs = new Queue<string>();
    static readonly AutoResetEvent _signal = new AutoResetEvent(false);
    static readonly AISceneIds _ids = new AISceneIds();   // S0 code review F5: a new play part of the id for every play (under _lock)
    static Thread _thread;
    static bool _off, _quitHooked, _probeDone;
    static float _lastRefresh = -10f;
    static long _cap = DefaultCapBytes;
    static string _root, _build, _worldId, _worldHash;
    static AISceneStats _stats = new AISceneStats();
    // background thread only
    static FileStream _fs; static AISceneFile.Writer _w; static string _file, _fileDir; static int _sinceRetention;
    static long _seq;
    static int _genDiffLogged;
    // background: the journals as written (the round trip replays through them; a new play file starts with their state)
    static AIJournals _mirror = new AIJournals();
    static string _mirrorWorld;
    static List<KeyValuePair<string, string>> _sdefWritten;
    static readonly HashSet<string> _refsWritten = new HashSet<string>(StringComparer.Ordinal);
    static string _modDir, _code;   // the installed mod folder (main thread) and its install marker's code (background, once)
    /// <summary>F3: journal lines dropped since the mod started (main thread); a capture across a drop is marked.</summary>
    public static long DropEpoch { get; private set; }
    /// <summary>F8: "<Application.version> <buildGUID>" (main thread, once).</summary>
    public static string GameVersion { get; private set; } = "";
    static string _membersWorld, _membersText = "";
    static DateTime _membersTime;
    // background: the recent calculation records (S6: a new play file starts with them), the dir of a file a writer error closed (S11)
    static readonly Queue<string> _calcOrder = new Queue<string>();
    const int HeaderCalcs = 64;
    static string _errorDir, _errorWorld, _fileWorld;

    /// <summary>
    /// The installed code (hdr.code): the install marker (AIInstallMark, written by HeadlessSdk.BuildAndInstall) when its
    /// sources hash equals the installed scripts' hash now — "<commit>[+dirty]@<branch>"; "stale:<commit>" when the
    /// scripts changed after the marker (another install without a marker); "unmarked" when there is none.
    /// </summary>
    static string InstalledCode()
    {
        if (_code != null) return _code;
        try { _code = _modDir == null ? "unmarked" : AIInstallMark.Check(_modDir); }
        catch (Exception e) { _code = "unmarked"; Log("SCENES: install marker check failed: " + e.Message); }
        Log("SCENES: installed code " + _code);
        return _code;
    }

    public static bool On { get { if (!_switchRead) ReadSwitch(); return !_off; } }

    // S0 user play (기록 끄기): AIPlayers/scenes.off is the one switch of the recording. It is read before the first use
    // (an AI joining before the first Refresh would otherwise warm and record one observation), then every 2 s (Refresh).
    static bool _switchRead;
    static void ReadSwitch()
    {
        _switchRead = true;
        try
        {
            if (_root == null) _root = Path.Combine(Application.persistentDataPath, "AIPlayers");
            if (File.Exists(Path.Combine(_root, "scenes.off"))) { _off = true; AIPlayerSpikeMod.Log("SCENES: recording OFF (scenes.off)"); }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: switch read failed", e); }
    }

    // while off (main thread): the read window's cost per sent decision and proof the recording did not run (AISceneOffStats)
    static readonly AISceneOffStats _offStats = new AISceneOffStats();
    /// <summary>A capture of an agent's state while recording is off (must stay 0: AIWState.Freeze counts it).</summary>
    public static void OffFreeze() { if (_off) _offStats.Freezes++; }
    static void OffLine(string why) { if (_offStats.Decisions > 0 || _offStats.Freezes > 0 || _offStats.Queued > 0) { AIPlayerSpikeMod.Log(_offStats.Line(why)); _offStats.Clear(); } }
    public static AISceneStats Stats => _stats;

    static string Build
    {
        get
        {
            if (_build == null)
            {
                try { _build = typeof(AISceneLog).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 12); }
                catch { _build = "unknown"; }
            }
            return _build;
        }
    }

    // ---- main thread

    /// <summary>Switches (once every 2 s) and the background messages; called from the per-tick loop.</summary>
    public static void Refresh(float now)
    {
        Pump();
        if (now - _lastRefresh < 2f) return;
        _lastRefresh = now;
        try
        {
            if (_modDir == null) _modDir = Path.Combine(Application.streamingAssetsPath, "Mods", "AIPlayerSpike");
            if (GameVersion == "") { try { GameVersion = Application.version + " " + Application.buildGUID; } catch { GameVersion = "unknown"; } }
            if (_root == null) _root = Path.Combine(Application.persistentDataPath, "AIPlayers");
            // logbg (log-stall.md 6절 1c): the switch files from the poll thread (Core/AIFileWatch.cs, ≤~0.5 s old), no file look here
            bool off = AIFileFlags.Exists(Path.Combine(_root, "scenes.off"));
            _switchRead = true;
            if (off != _off)
            {
                _off = off; AIPlayerSpikeMod.Log($"SCENES: recording {(off ? "OFF (scenes.off)" : "ON")}");
                if (off) Close("scenes.off");
                else { OffLine("recording on again"); AIWState.ResetAll(); AIWTiles.Reset(); }   // S0w: the journals missed what changed while off: they start again
            }
            if (!_off) RefreshRefs(now);
            long cap = DefaultCapBytes;
            if (AITestSwitches.Test)
            {
                string capFile = Path.Combine(_root, "scenes-cap-mb.txt");
                if (AIFileFlags.Exists(capFile) && long.TryParse(File.ReadAllText(capFile).Trim(), out long mb) && mb > 0) cap = mb << 20;   // TEST ONLY: read while it is there
                if (!_probeDone && AIFileFlags.Exists(Path.Combine(_root, "fmtprobe.on"))) { _probeDone = true; StartFmtProbe(); }
            }
            if (cap != _cap) { _cap = cap; AIPlayerSpikeMod.Log($"SCENES: cap {cap >> 20} MB{(cap != DefaultCapBytes ? " (TEST ONLY scenes-cap-mb.txt)" : "")}"); }
            if (!_quitHooked) { _quitHooked = true; Application.quitting += () => Close("quit", 1000); }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: switch check failed", e); }
    }

    /// <summary>
    /// S0w (2.3 설정·게임 데이터): the settings revision (decisions-settings.json as read, the test switches, the world's
    /// AI members; a new text → scenes/ref/settings-<rev>.json) and, once, the data table (enum names: objects,
    /// conditions, tile types, tilesets → scenes/ref/data-<hash>.json).
    /// </summary>
    static void RefreshRefs(float now)
    {
        if (now - _settingsAt < 10f && _settingsText != null) return;   // every 10 s (it reads the world settings file)
        _settingsAt = now;
        try
        {
            var sb = new StringBuilder();
            sb.Append("{\"decisions\":").Append(JsonUtility.ToJson(AIDecisionsApi.Settings()));
            sb.Append(",\"switches\":{");
            bool first = true;
            foreach (var f in typeof(AITestSwitches).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (f.FieldType != typeof(bool)) continue;
                if (!first) sb.Append(','); first = false;
                AISceneJson.Str(sb, f.Name); sb.Append(':').Append((bool)f.GetValue(null) ? "true" : "false");
            }
            sb.Append("},\"members\":[");
            string wid = AIPlayerSpikeMod.WorldId;
            if (!string.IsNullOrEmpty(wid))
            {
                // S5: the world settings file is read again only when it changed (its time) or the world did
                string mp = AIWorldSettings.PathFor(wid);
                var mst = AIFileFlags.Get(mp);   // logbg: the time from the poll thread
                DateTime mt = mst.Exists ? mst.WriteUtc : DateTime.MinValue;
                if (wid != _membersWorld || mt != _membersTime)
                {
                    _membersWorld = wid; _membersTime = mt;
                    var ms = new List<string>(AIWorldSettings.Members(wid)); ms.Sort(StringComparer.Ordinal);
                    var mb = new StringBuilder();
                    for (int i = 0; i < ms.Count; i++) { if (i > 0) mb.Append(','); AISceneJson.Str(mb, ms[i]); }
                    _membersText = mb.ToString();
                }
                sb.Append(_membersText);
            }
            sb.Append("]}");
            string text = sb.ToString();
            if (text != _settingsText)
            {
                _settingsText = text;
                SettingsRev = AIIds.Hash(text);
                EnqueueRef("settings-" + SettingsRev + ".json", text);
            }
            if (DataTableHash == "")
            {
                var t = new AIDataTable { Game = GameVersion };   // F8: the hash changes with the game
                t.Add("ObjectID", typeof(ObjectID)); t.Add("ConditionID", typeof(ConditionID));
                t.Add("TileType", typeof(TileType)); t.Add("Tileset", typeof(Tileset));
                string dt = t.ToJson();
                DataTableHash = AIIds.Hash(dt);
                EnqueueRef("data-" + DataTableHash + ".json", dt);
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: settings / data table failed", e); }
    }

    static void EnqueueRef(string name, string text)
    {
        if (_root == null) return;
        lock (_lock) _q.Enqueue(new Item { RefName = name, RefText = text });
        EnsureThread(); _signal.Set();
    }

    /// <summary>S0w: before a capture — a new world starts the journals again; the state defaults once.</summary>
    public static void BeforeCapture()
    {
        string wid = AIPlayerSpikeMod.WorldId ?? "no-world";
        if (_lastWorld != wid)
        {
            if (_lastWorld != null) { AIWState.ResetAll(); AIWTiles.Reset(); }
            _lastWorld = wid;
        }
        if (_sdef == null) { try { _sdef = AIWState.Defaults(); } catch (Exception e) { _sdef = new List<KeyValuePair<string, string>>(); AIPlayerSpikeMod.LogError("scenes: state defaults failed", e); } }
    }

    /// <summary>S0w: a journal revision (queued in the order the revisions close).</summary>
    public static void Journal(AIJournal.Line line)
    {
        if (_off || line == null) return;
        try
        {
            if (_root == null) _root = Path.Combine(Application.persistentDataPath, "AIPlayers");
            string wid = AIPlayerSpikeMod.WorldId ?? "no-world";
            if (wid != _worldId) { _worldId = wid; _worldHash = AIIds.Hash(wid); }
            lock (_lock)
            {
                if (_q.Count < 4000) { _q.Enqueue(new Item { JLine = line, Dir = Path.Combine(_root, "scenes", _worldHash), World = _worldHash }); line = null; }
                else { _stats.Dropped++; _stats.JournalDropped++; }
            }
            if (line != null)
            {
                // F3: the line is lost — that journal writes its whole state again at its next revision (a reset line), and
                // the scenes captured across the drop are marked journal-gap(drop) (AIWCapture.DropEpoch)
                DropEpoch++;
                if (line.Kind == "tile") AIWTiles.Reset(); else AIWState.Unsync(line.Agent);
                return;
            }
            EnsureThread();
            _signal.Set();
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: journal failed", e); }
    }

    /// <summary>
    /// S0 live run: an observation's frozen S and M fields (main thread, at the capture): the writer makes their texts
    /// and the journals' revisions in capture order. A capture the queue cannot take resyncs the agent (its next
    /// observation sends the whole state) and its scenes are marked journal-gap(drop).
    /// </summary>
    public static void CaptureState(AIWCapture c)
    {
        if (_off || c?.Frame == null) return;
        try
        {
            if (_root == null) _root = Path.Combine(Application.persistentDataPath, "AIPlayers");
            string wid = AIPlayerSpikeMod.WorldId ?? "no-world";
            if (wid != _worldId) { _worldId = wid; _worldHash = AIIds.Hash(wid); }
            bool queued = false;
            lock (_lock)
            {
                if (_q.Count < 4000) { _q.Enqueue(new Item { CapState = c, Dir = Path.Combine(_root, "scenes", _worldHash), World = _worldHash }); queued = true; }
                else { _stats.Dropped++; _stats.JournalDropped++; }
            }
            if (!queued) { DropEpoch++; AIWState.Unsync(c.Frame.Agent); return; }
            EnsureThread();
            _signal.Set();
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: capture state failed", e); }
    }

    /// <summary>A message from the writer thread into the Player.log (Pump writes it on the main thread).</summary>
    public static void BgLog(string m) => Log(m);

    /// <summary>S0w: a calculation record (2.5 (나)) and its event after the agent's last scene (S0 live run: its memRev is
    /// the memory revision of the agent's capture capSeq, set by the writer).</summary>
    public static void Calc(AICalcRecord rec, string agentId = null, long capSeq = 0)
    {
        if (_off || rec == null) return;
        try
        {
            if (_root == null) _root = Path.Combine(Application.persistentDataPath, "AIPlayers");
            string wid = AIPlayerSpikeMod.WorldId ?? "no-world";
            if (wid != _worldId) { _worldId = wid; _worldHash = AIIds.Hash(wid); }
            lock (_lock) _q.Enqueue(new Item { Calc = rec, CalcAgent = agentId, CalcSeq = capSeq, Dir = Path.Combine(_root, "scenes", _worldHash), World = _worldHash });
            EnsureThread();
            _signal.Set();
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: calc record failed", e); }
    }

    /// <summary>An event line after the current agent's last scene (other classes: AIPlanner upper, AIWState memcheck).</summary>
    public static void EventCur(string kind, params KeyValuePair<string, object>[] fields)
    {
        try { var a = AIAgent.Cur; Event(kind, LastId(a.Id), fields); } catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: event " + kind + " failed", e); }
    }

    /// <summary>The background messages into the Player.log (main thread).</summary>
    public static void Pump()
    {
        while (true)
        {
            string m;
            lock (_lock) { if (_logs.Count == 0) return; m = _logs.Dequeue(); }
            AIPlayerSpikeMod.Log(m);
        }
    }

    /// <summary>The scene of the request about to be sent (just before AIDecisionsApi.Post). Returns its id ("" when off).</summary>
    public static string Capture(string body, string input, List<AICandidate> cands, string model, string provider,
        string agentId, string agentName, long req, long rev, float tObs, float tSend, int frames, string trigger,
        bool prefetch, bool emergency, List<KeyValuePair<string, string>> prose, AILiveWorld window = null)
    {
        if (body == null) return "";
        if (_off)
        {
            // recording off: only the read window ran (the replay structure); its cost goes into the scenes-off line
            if (window != null) _offStats.Add(window.SnapMs, window.ReadMs, window.LiveCalcMs);   // F1: ReadMs without the providers' own time
            if (_offStats.Decisions >= AISceneOffStats.LineEvery) OffLine("every " + AISceneOffStats.LineEvery);
            return "";
        }
        long t0 = Stopwatch.GetTimestamp();
        try
        {
            if (_root == null) _root = Path.Combine(Application.persistentDataPath, "AIPlayers");
            string wid = AIPlayerSpikeMod.WorldId ?? "no-world";
            if (wid != _worldId) { _worldId = wid; _worldHash = AIIds.Hash(wid); }   // hashed once per world, not per request
            string world = _worldHash;
            string id;
            lock (_lock) { _ids.Before(wid, DateTime.Now); id = _ids.Id(agentId, req); }   // F5: a new play after a Close or in another world
            var s = new AIScene
            {
                Id = id,
                Build = Build, World = world, Agent = agentId, Name = agentName, Req = req, Rev = rev, TObs = tObs, TSend = tSend,
                Frames = frames, Trigger = trigger ?? "", Prefetch = prefetch, Emergency = emergency, Provider = provider ?? "", Model = model ?? "",
                LegacyInput = input ?? "", Body = body,
            };
            foreach (var c in cands)
            {
                s.Sent.Add(new AIScene.SentChoice { Value = c.value ?? "", Kind = c.kind ?? "", Key = c.key ?? "" });
                s.LegacyValues.Add(c.value ?? ""); s.LegacyDescs.Add(c.desc ?? "");
            }
            if (prose != null) s.Prose.AddRange(prose);
            // S0b: the read window's record (pinned values), the moved functions' calls, the pre-assembly list (hashed in
            // the background) and the rebuild count; the window's numbers go into the play's stats
            List<KeyValuePair<string, string>> pre = null;
            s.SettingsRev = SettingsRev;
            AIWCapture wide = null;
            if (window != null)
            {
                // S0w: the first tile reads outside the view close their revision now (written before this scene)
                try { window.SealTiles(); if (window.SendTileLine != null) { Journal(window.SendTileLine); window.SendTileLine = null; } }
                catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: tile seal failed", e); }
                s.W = window.Record.Copy();   // S0w: the writer adds the wide parts to the copy
                // S0 final review S6: a window with no wide capture (recording went on while it was being prepared, or a
                // build outside a preparation's observation): its scene has no wide W and says so
                if (window.Capture == null) s.W.Marks.Add("noCapture");
                s.Gen.AddRange(window.Calls);
                s.Rebuilds = window.Rebuilds;
                pre = window.Pre;
                wide = window.Capture;
                window.Report(_stats);
            }
            if (wide != null)
            {
                wide.Hashes["tileEnd"] = AIWTiles.HashAt(window.Record.TileRevEnd);   // F9 (the send closed this revision)
                if (wide.DropEpoch != DropEpoch) wide.Marks.Add("journal-gap(drop)");    // F3: a journal line was lost since the capture
            }
            s.Game = GameVersion;
            s.Wired.AddRange(AIGen.Wired);   // F8: the areas whose reads went through the window in this code
            // S0w (2.7): every offered choice names this scene, so a later W refers to it by (scene id, key)
            foreach (var c in cands)
            {
                if (c == null) continue;
                _candRef.Remove(c);
                _candRef.Add(c, s.Id + "|" + (c.key ?? ""));
            }
            var item = new Item { Scene = s, Capture = wide, Pre = pre, Dir = Path.Combine(_root, "scenes", world), World = world, Enqueued = t0 };
            string prev;
            lock (_lock)
            {
                if (_q.Count >= 1000) { _stats.Dropped++; return ""; }   // the writer is stuck: drop rather than grow
                prev = _ids.Last(agentId);
                _q.Enqueue(item);
                // 5절 next: the agent's previous scene is followed by this one (and why it was asked)
                if (!string.IsNullOrEmpty(prev)) _q.Enqueue(new Item { Line = AIScene.EventJson("next", prev, AIScene.F("next", s.Id), AIScene.F("trigger", s.Trigger)) });
                if (_q.Count > _stats.QueueMax) _stats.QueueMax = _q.Count;
                _ids.SetLast(agentId, s.Id);
            }
            EnsureThread();
            _signal.Set();
            return s.Id;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: capture failed", e); return ""; }
        finally
        {
            double mainMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            _stats.Main(mainMs);
            // M2: the whole main-thread cost of this decision's recording (7.1 budget): the window's snapshot and wide
            // capture, its reads, the memory hooks of the observation, and this send's capture (S0 final review F1: the
            // reads without the providers' own time at first reads — that is the game's calculation, liveCalcMs)
            if (window != null) _stats.PrepTotal(window.SnapMs + (window.Capture?.Ms ?? 0) + window.ReadMs + (window.Capture?.HookMs ?? 0) + mainMs);
            // re-check N4: with every observation since this agent's last send (cancelled and restarted preparations too)
            if (agentId != null && _obsPending.TryGetValue(agentId, out double obs))
            {
                _obsPending.Remove(agentId);
                _stats.PrepAll(obs + (window?.ReadMs ?? 0) + mainMs);
            }
        }
    }

    /// <summary>The id of this agent's last captured scene ("" if none).</summary>
    public static string LastId(string agentId) { lock (_lock) return _ids.Last(agentId); }

    /// <summary>An event line after a scene (5절).</summary>
    public static void Event(string kind, string sceneId, params KeyValuePair<string, object>[] fields)
    {
        if (_off || string.IsNullOrEmpty(sceneId)) return;
        try
        {
            string line = AIScene.EventJson(kind, sceneId, fields);
            lock (_lock) { if (_q.Count >= 1000) { _stats.Dropped++; Interlocked.Increment(ref _stats.EventsLost); return; } _q.Enqueue(new Item { Line = line }); }   // re-check S-b: the writer counts too
            EnsureThread();
            _signal.Set();
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: event failed", e); }
    }

    /// <summary>
    /// Ends the play file (leaving the world, mod shutdown, quit): stats, flush, close. Waits up to waitMs (S0 code review
    /// S3: leaving the world does not wait on the main thread; the shutdown and the quit wait a little so the file ends).
    /// The next scene starts a new play (F5: new ids, no last scene ids).
    /// </summary>
    public static void Close(string why, int waitMs = 0)
    {
        if (_off) OffLine(why);
        lock (_lock) _ids.EndPlay();
        // re-check N4/N5 (main thread): every memory hook of the play and the costliest S fields, into the play's stats
        try
        {
            double hooks = AIWState.HookMs;
            _stats.HooksAllMs = hooks - _hooksAtPlayStart;
            _hooksAtPlayStart = hooks;
            _stats.FieldTop = AIWState.TopFields(10);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: play cost numbers failed", e); }
        _obsPending.Clear();
        if (_thread == null) return;
        var done = new ManualResetEvent(false);
        _closeDone = done;
        lock (_lock) _q.Enqueue(new Item { Close = true, Why = why });
        _signal.Set();
        try { done.WaitOne(waitMs); } catch { }
        Pump();
    }
    static volatile ManualResetEvent _closeDone;
    static double _hooksAtPlayStart;

    // re-check N4 (main thread): the recording cost of every observation of an agent since its last sent decision
    // (cancelled and restarted preparations included); the send adds it to prepAllMs
    static readonly Dictionary<string, double> _obsPending = new Dictionary<string, double>(StringComparer.Ordinal);

    /// <summary>One preparation's observation: the recording's main-thread cost there (snapshot, wide capture, hooks).</summary>
    public static void ObservationCost(string agentId, double ms)
    {
        if (_off || agentId == null) return;
        _stats.Observation(ms);
        _obsPending.TryGetValue(agentId, out double p);
        _obsPending[agentId] = p + ms;
    }

    /// <summary>S0 final review F2: one frame's slice of the recording's warm-up (AIWState.Warm; main thread).</summary>
    public static void WarmSlice(double ms) { if (!_off) _stats.WarmSlice(ms); }
    public static void WarmFinished() { if (!_off) _stats.WarmFinished(); }
    /// <summary>A SCENE-SLOW line of the recording outside an observation (the warm-up), at most 20 per process.</summary>
    public static void SlowLine(string line) { if (!_off && ++_slowLines <= 20) AIPlayerSpikeMod.Log(line); }
    static int _slowLines;

    static void EnsureThread()
    {
        if (_off) _offStats.Queued++;   // (every queueing calls this; while off nothing may be queued)
        if (_thread != null && _thread.IsAlive) return;
        _thread = new Thread(Work) { IsBackground = true, Name = "AIScenes", Priority = System.Threading.ThreadPriority.BelowNormal };
        _thread.Start();
    }

    static void Log(string m) { lock (_lock) { if (_logs.Count < 200) _logs.Enqueue(m); } }

    // ---- background thread

    static void Work()
    {
        var batch = new List<Item>();
        while (true)
        {
            _signal.WaitOne(1000);
            batch.Clear();
            lock (_lock) while (_q.Count > 0) batch.Add(_q.Dequeue());
            long busy0 = Stopwatch.GetTimestamp();
            foreach (var it in batch)
            {
                try
                {
                    if (it.Close) { CloseFile(it.Why); _closeDone?.Set(); continue; }
                    if (it.RefName != null) { WriteRef(it.RefName, it.RefText); continue; }
                    if (it.CapState != null)
                    {
                        // S0 live run: the observation's S and M fields into texts and journal revisions (state, then mem)
                        AIWState.Done d = null;
                        try { d = AIWState.Process(it.CapState.Frame); }
                        catch (Exception e)
                        {
                            // the journals may be half written: the agent sends its whole state again at its next observation
                            _stats.Errors++; Log("SCENES: capture state failed " + e.GetType().Name + ": " + e.Message);
                            AIWState.RequestReset(it.CapState.Frame.Agent);
                            var bad = new AIWState.Done(); bad.Marks.Add("journal-gap(error)");
                            it.CapState.SetProcessed(bad);
                            continue;
                        }
                        it.CapState.SetProcessed(d);
                        _stats.CapBg(d.Ms);
                        if (d.StateLine != null) WriteJournal(d.StateLine, it.Dir, it.World);
                        if (d.MemLine != null) WriteJournal(d.MemLine, it.Dir, it.World);
                        foreach (var ev in d.Events) { WriteLine(ev); _stats.Events++; }
                        continue;
                    }
                    if (it.JLine != null) { WriteJournal(it.JLine, it.Dir, it.World); continue; }
                    if (it.Calc != null)
                    {
                        // S0w: a calculation record: into the mirror, then the file (opened for its world)
                        if (_file == null || _fileDir != it.Dir) OpenFile(it.Dir, it.World);
                        if (it.CalcAgent != null) { long mr = AIWState.MemRevOfSeq(it.CalcAgent, it.CalcSeq); it.Calc.MemRev = mr; it.Calc.World.MemRev = mr; }
                        _mirror.Calcs[it.Calc.Id] = it.Calc; string jl = it.Calc.ToJson(); _stats.CalcLines++;
                        _calcOrder.Enqueue(it.Calc.Id);
                        while (_calcOrder.Count > HeaderCalcs) _mirror.Calcs.Remove(_calcOrder.Dequeue());   // F6: the mirror keeps the recent ones
                        long b0 = _w.Bytes;
                        WriteLine(jl);
                        _stats.JournalBytes += _w.Bytes - b0;
                        continue;
                    }
                    if (it.Scene != null) WriteScene(it);
                    else if (it.Line != null)
                    {
                        if (_w == null && _errorDir != null) OpenFile(_errorDir, _errorWorld);   // S11: a writer error closed the file
                        if (_w != null) { WriteLine(it.Line); _stats.Events++; } else Interlocked.Increment(ref _stats.EventsLost);
                        if (it.Line.StartsWith("{\"ev\":\"restart\"", StringComparison.Ordinal)) _stats.Restarts++;
                    }
                }
                catch (Exception e)
                {
                    _stats.Errors++;
                    Log("SCENES: writer error " + e.GetType().Name + ": " + e.Message);
                    try { _w?.Dispose(); _fs?.Dispose(); } catch { }
                    if (_fileDir != null) { _errorDir = _fileDir; _errorWorld = _fileWorld; }
                    _w = null; _fs = null; _file = null;   // the next scene opens a new file
                }
            }
            if (batch.Count > 0) _stats.Busy((Stopwatch.GetTimestamp() - busy0) * 1000.0 / Stopwatch.Frequency);   // M2: the writer's busy time
        }
    }

    // S0w: a journal revision: into the mirror, then the file (opened for its world)
    static void WriteJournal(AIJournal.Line l, string dir, string world)
    {
        if (_file == null || _fileDir != dir) OpenFile(dir, world);
        _mirror.Apply(l);
        string jl = l.ToJson();
        if (l.Kind == "tile") _stats.TileLines++; else if (l.Kind == "mem") _stats.MemLines++; else _stats.StateLines++;
        long b0 = _w.Bytes;
        WriteLine(jl);
        _stats.JournalBytes += _w.Bytes - b0;
    }

    static void WriteScene(Item it)
    {
        long t0 = Stopwatch.GetTimestamp();
        var s = it.Scene;
        if (!AIIds.Loaded) LoadIds();
        s.DataHash = DataTableHash != "" ? DataTableHash : AIIds.TableHash;
        s.Code = InstalledCode();
        s.Seal();
        // S0w: the wide snapshot's text into the W copy (state fields, facts, tiles, memRev, marks)
        if (it.Capture != null && s.W != null) { it.Capture.Into(s.W); s.MemRev = s.W.MemRev; }
        if (_file == null || _fileDir != it.Dir) OpenFile(it.Dir, it.World);
        if (it.Pre != null)
        {
            var pb = new StringBuilder();
            foreach (var kv in it.Pre) pb.Append(kv.Key).Append('\u0001').Append(kv.Value).Append('\u0002');
            s.PreN = it.Pre.Count; s.PreHash = AIIds.Hash(pb.ToString());
        }
        // the moved functions' shadow (3.2): Core Gen + Render on the same pinned values must make what the game made
        if (s.Gen.Count > 0)
        {
            var rb = AISceneRebuild.Run(s, null, null, _mirror);
            _stats.Gen(rb);
            if ((rb.Calls != rb.CallsSame || !rb.Ok || rb.Missing.Count > 0) && ++_genDiffLogged <= 3)
                Log("SCENE-DIFF gen " + s.Id + " " + rb.Why + (rb.GenDiffs.Count > 0 ? " " + rb.GenDiffs[0] : "") + (rb.Missing.Count > 0 ? " missing=" + string.Join(",", rb.Missing) : ""));
        }
        // F3 / F9 / F8: the scene's revisions against the journals as written (lines lost, a journal not the game's, a calculation record)
        var jm = new List<string>();
        AISceneRebuild.JournalMarks(s, _mirror, jm);
        if (jm.Count > 0)
        {
            _stats.Mark(jm);
            foreach (var m in jm) if (m.StartsWith("wjournal", StringComparison.Ordinal) || m.StartsWith("journal-gap", StringComparison.Ordinal)) { _stats.WJournal++; if (_stats.WJournal <= 3) Log("SCENE-DIFF journal " + s.Id + " " + string.Join(" ", jm)); break; }
        }
        // the JSON shadow: the Core frame from the same parts must give the body the game's builder sent
        string core = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, s.LegacyValues, s.LegacyDescs);
        _stats.ShadowCompared++;
        if (core != s.Body)
        {
            _stats.ShadowMismatch++;
            if (_stats.ShadowMismatch <= 3) Log("SCENE-DIFF json-shadow " + s.Id + " " + AIScene.DiffText(core, s.Body));
        }
        string line = s.ToJson();
        if (++_seq % RoundTripEvery == 1)
        {
            _stats.RoundTrips++;
            var back = AISceneReader.Read(line, out _);
            var v = back.Verify(_mirror);
            if (!v.Ok)
            {
                _stats.RoundTripMismatch++;
                if (_stats.RoundTripMismatch <= 3) Log("SCENE-DIFF round-trip " + s.Id + " " + v.Why + " " + AIScene.DiffText(v.Rebuilt ?? "", back.Body));
            }
        }
        WriteLine(line);
        _stats.Scenes++;
        _stats.Mark(s.Marks());
        if (++_sinceRetention >= RetentionEvery) { _sinceRetention = 0; Retain(); }
        _stats.Write((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
    }

    static void WriteLine(string line)
    {
        long before = _w.Bytes;
        _w.Line(line);   // a new gzip member every MemberEvery lines (AISceneFile)
        _stats.Bytes += _w.Bytes - before;
    }

    static void OpenFile(string dir, string world)
    {
        if (_file != null) CloseFile("world changed");
        Directory.CreateDirectory(dir);
        string name = "scenes-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + Build;
        string path = Path.Combine(dir, name + ".jsonl.gz");
        for (int n = 2; File.Exists(path); n++) path = Path.Combine(dir, name + "-" + n + ".jsonl.gz");
        _fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 16);
        _w = new AISceneFile.Writer(_fs, MemberEvery);
        _file = path; _fileDir = dir; _fileWorld = world; _errorDir = null;   // (the stats start again when a play file closes: the first scene's main-thread numbers stay)
        _stats.GcStart = GC.GetTotalMemory(false);
        _stats.StartPlay();   // re-check N4: writerBusy and hooks per second over the play's own length, not since the mod loaded
        Log("SCENES: writing " + path);
        // S0w: the file opens with the state defaults and, in a world already recorded, the journals' whole state, so it replays alone
        if (_mirrorWorld != world) { _mirror = new AIJournals { KeepRevs = AIWState.KeepRevs }; _mirrorWorld = world; _calcOrder.Clear(); }
        if (_sdef != null)
        {
            var d = new AIJournal.Line { Kind = "sdef", Rev = 0 };
            d.Changes.AddRange(_sdef);
            WriteLine(d.ToJson());
        }
        if (_mirror.Tiles.Base >= 0)
        {
            var t = new AIJournal.Line { Kind = "tile", Rev = _mirror.Tiles.Rev, Reset = true };
            t.Changes.AddRange(_mirror.Tiles.Entries());
            WriteLine(t.ToJson());
        }
        foreach (var kv in _mirror.Mem)
        {
            if (kv.Value.Base < 0) continue;
            var m = new AIJournal.Line { Kind = "mem", Agent = kv.Key, Rev = kv.Value.Rev, Reset = true };
            m.Changes.AddRange(kv.Value.Entries());
            WriteLine(m.ToJson());
        }
        foreach (var kv in _mirror.State)
        {
            if (kv.Value.Base < 0) continue;
            var m = new AIJournal.Line { Kind = "state", Agent = kv.Key, Rev = kv.Value.Rev, Reset = true };
            m.Changes.AddRange(kv.Value.Entries());
            WriteLine(m.ToJson());
        }
        foreach (var id in _calcOrder) if (_mirror.Calcs.TryGetValue(id, out var rec)) WriteLine(rec.ToJson());   // S6: the recent calculation records
        Retain();
    }

    // S0w: a reference file (scenes/ref/<name>; settings and data table), written once
    static void WriteRef(string name, string text)
    {
        if (_refsWritten.Contains(name)) return;
        string dir = Path.Combine(_root, "scenes", "ref");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name);
        if (!File.Exists(path))
        {
            // S4: written whole or not at all (a temporary file renamed), so a killed game leaves no half file that is never rewritten
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(tmp); else File.Move(tmp, path);
        }
        _refsWritten.Add(name);
    }

    static void CloseFile(string why)
    {
        if (_file == null) return;
        _stats.GcEnd = GC.GetTotalMemory(false);
        string stats = _stats.Line();
        try
        {
            WriteLine(AIScene.EventJson("stats", "", AIScene.F("why", why), AIScene.F("line", stats)));
            _w.Dispose(); _fs.Dispose();
        }
        finally
        {
            _w = null; _fs = null;
            Log(stats + " file=" + Path.GetFileName(_file) + " (" + why + ")");
            _file = null; _fileDir = null;
            _stats = new AISceneStats();
        }
    }

    // keeps scenes/ under the cap: the oldest play files of every world first; never the open file, never scenes/ref/
    static void Retain()
    {
        string scenes = Path.Combine(_root, "scenes");
        if (!Directory.Exists(scenes)) return;
        var files = new List<FileInfo>();
        long total = 0;
        foreach (var d in new DirectoryInfo(scenes).GetDirectories())
        {
            if (string.Equals(d.Name, "ref", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var f in d.GetFiles("*.jsonl.gz")) { files.Add(f); total += f.Length; }
        }
        if (total <= _cap) return;
        files.Sort((a, b) => { int c = a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc); return c != 0 ? c : string.CompareOrdinal(a.FullName, b.FullName); });
        int deleted = 0; long freed = 0;
        foreach (var f in files)
        {
            if (total <= _cap) break;
            if (_file != null && string.Equals(f.FullName, Path.GetFullPath(_file), StringComparison.OrdinalIgnoreCase)) continue;
            try { long len = f.Length; f.Delete(); total -= len; freed += len; deleted++; } catch (Exception e) { Log("SCENES: could not delete " + f.Name + ": " + e.Message); }
        }
        if (deleted > 0) Log($"SCENES: cap {_cap >> 20} MB: deleted {deleted} oldest play file(s), {freed >> 10} KB; now {total >> 10} KB");
    }

    static void LoadIds()
    {
        var names = new List<KeyValuePair<int, string>>();
        foreach (ObjectID id in Enum.GetValues(typeof(ObjectID))) names.Add(new KeyValuePair<int, string>((int)id, id.ToString()));
        AIIds.Set(names);
    }

    // TEST ONLY: this game's Mono number text against AIFmt (AIFmtProbe), once per play, on a worker
    static void StartFmtProbe()
    {
        string dir = Path.Combine(_root, "scenes", "ref");
        string build = Build;
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(dir);
                int n = 0, bad = 0; string first = null;
                var sb = new StringBuilder();
                foreach (float v in AIFmtProbe.Values())
                {
                    string rt = AIFmtProbe.Runtime(v), mine = AIFmtProbe.Mine(v);
                    sb.Append(rt).Append('\n'); n++;
                    if (rt != mine) { bad++; if (first == null) first = "runtime=" + rt + " aifmt=" + mine; }
                }
                string path = Path.Combine(dir, "fmt-game-" + build + ".txt");
                File.WriteAllText(path, sb.ToString());
                Log($"TEST-ONLY FMT-PROBE values={n} mismatches={bad}{(first != null ? " first: " + first : "")} -> {path}");
            }
            catch (Exception e) { Log("TEST-ONLY FMT-PROBE failed: " + e.Message); }
        });
    }
}
