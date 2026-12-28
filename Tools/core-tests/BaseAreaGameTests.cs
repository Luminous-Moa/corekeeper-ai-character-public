// BaseAreaGameTests — 기지범위LLM S4 C5 (AIBaseArea.cs, the game wiring; design-s4.md 17장 C5): read from the sources — who calls the
// new game state (the frame, T2, the commands), the switch off doing nothing (no file read, no trigger, no call: the members as
// before), the save (the text on the game thread, the writing on a worker thread, the map file first), the result checked by
// Current(d) before the record changes, the notes' limit for the prompt and host_notes, one kind instance, the seconds, and what
// C5 leaves to C6 · C7 (not called yet). Plus the Core SaveText. S4 C5b: PinTiles (6.6) and FillExempt (6.7) — the sources, Core
// AddLive · OpenRuns · Exempt · FillOut, and the edge fill's two batch loops.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class BaseAreaGameTests
{
    public static void Run() { Callers(); SwitchOff(); SwitchDefaultOn(); Saves(); Sends(); Leaves(); StoreText(); PinsC5b(); DroppedC5b(); ExemptC5b(); ExemptDugRuns(); AskC6(); HostLineC6(); AnswerOrderC6(); WatchC7(); ReportC7(); HostCommandC7(); Moat(); CoversAnyApi(); }

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }

    static void Callers()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f);
            if (name == "AIBaseArea.cs") continue;
            foreach (Match mt in Regex.Matches(NoComments(File.ReadAllText(f)), @"\bAIBaseArea\.\w+\([^\n]*")) users.Add(name + ": " + mt.Value.Trim());
        }
        users.Sort(StringComparer.Ordinal);
        var want = new List<string>
        {
            "AIBase.cs: AIBaseArea.BaseMoved(core ? 0 : at.x, core ? 0 : at.y); } catch (Exception e) { AIPlayerSpikeMod.LogError(\"basearea: base moved failed\", e); } }",
            "AIBase.cs: AIBaseArea.HostCommand(server, player, parts); return; }",   // S4 C7 (11.3): '/ai base 범위' with the switch on
            "AIReportGather.cs: AIBaseArea.ReportFact();",   // S4 C7 (11.1): the report's area fields
            "AIBaseAreaRead.cs: AIBaseArea.Command(server, player, parts); return; }",
            "AIBaseInside.cs: AIBaseArea.ShareRangeNow();",   // 기지안-판정-기지범위 S2: the retreat point reads the shared S4 range (one snapshot read)
            "AIBasePlan.Moves.cs: AIBaseArea.AskOpen(rec.BaseId));",            // 기지 설계 ②단계 N7 (확인2): no move question opens while a base area question is open
            "AIBasePlan.Placement.cs: AIBaseArea.Covers(Main, x, y) : null;",       // 기지 설계 B9 (2.3 InMainBase): the place a base item is for is in S4's range (inside, edge, moat)
            "AIBasePlan.Placement.cs: AIBaseArea.ReadPlayer(server, out _);",       // farm_plan expand urgent signal read
            "AIBasePlan.Widen.cs: AIBaseArea.DigEnded(Main, \"dig:\" + d.Id);",   // 기지 넓히기 W2 (6.6): a dig job ended — S4's dug tiles written at once
            "AIBasePlan.Widen.cs: AIBaseArea.PinTiles(Main, runs, \"dig:\" + d.Id); }",   // 기지 넓히기 W2 (6.6): a dug tile into S4's range at once (and once a session again)
            "AIBasePlan.Widen.cs: AIBaseArea.Range(Main) : null;",              // 기지 넓히기 W2: DigInput — a dig job's input after a restart takes the inside of now
            "AIBasePlan.cs: AIBaseArea.Range(Main) : null;",              // 기지 설계 B8a: LookNow — the S4 record's source and inside of this moment
            "AIBasePlan.Widen.cs: AIBaseArea.Range(Main) : null;",              // 기지 넓히기 1차 X3: WidenBaseNow — the seal's base now (S4 inside ∪ the dug tiles)
            "AIBasePlan.Judge.cs: AIBaseArea.Range(job.BaseId) : null;",        // 기지 설계 B8a: the read's end — the inside the input is read with (B7 검수 꼭 1)
            "AIBasePlan.Judge.cs: AIBaseArea.ReadPlayer(server, out string reader);",   // 기지설계-초반-지연 묶음 1: the read with the host's entity (no member needed)
            "AIBasePlan.Judge.cs: AIBaseArea.JoinedDoors(), job.BaseId, job.X, job.Y, job.R, (a, rj) => ReadDone(flow, job, a), out string why);",   // … and the joined members' doors
            "AIBasePlan.Farm.cs: AIBaseArea.ReadPlayer(server, out string reader);",   // the farm plan's read
            "AIBasePlan.Farm.cs: AIBaseArea.ReadPlayer(server, out _);",   // the farm look's seeds (FarmSeenNow)
            "AIBasePlan.Farm.cs: AIBaseArea.ReadPlayer(server, out _);",   // the first field's soil (FirstFarmSoil)
            "AIBasePlan.Farm.cs: AIBaseArea.ReadPlayer(server, out _);",   // the farm F10 expand done look (FarmExpandDoneLook)
            "AIBaseAreaStopApply.cs: AIBaseArea.StopArea(who?.Id ?? \"host\");",   // 묶음 4: the answer's area_stop
            "AIBaseAreaStopApply.cs: AIBaseArea.StartArea(who?.Id ?? \"host\");",   // 묶음 4: the answer's area_start
            "AIBaseAreaStopApply.cs: AIBaseArea.Redo(who?.Id, from, b?.Note);",   // the answer's area_redo (judged again with the host's words)
            "AIBaseAreaStopApply.cs: AIBaseArea.NoticeOpen(AIWorldBaseSet.MainId, from.At));",   // … refused: an area_redo to the open notice needs no base word
            "AIPlanner.cs: AIBaseArea.NoticeOpen(AIWorldBaseSet.MainId, from.At);",   // the base field's gate opened by the mod's range notice (area_redo only)
            "AIBasePlan.Widen.cs: AIBaseArea.Reedge(Main, walls, \"seal:\" + d.Id); }",   // 기지 넓히기 1차 X3 (plan-6 3.3 막은 뒤 S4): the walls a seal placed into the range's edge
            "AIBaseStock.cs: AIBaseArea.ShareBox(b), b.X, b.Y, AIShareRules.BaseChestRadius);",   // 기지범위 C8 + basestock (12장 알릴 것 3): the base stock reader's load look by the range's box
            "AIBaseStock.cs: AIBaseArea.ShareBox(b); Hold.Note(\"base:\" + b.Id, AILoadArea.BaseIn(circles, box, b.X, b.Y, AIShareRules.BaseChestRadius, LoadRing.Immediate) && AILoadArea.EnableBaseIn(cams, box, b.X, b.Y, AIShareRules.BaseChestRadius), now); }",   // the same for its base hold
            "AIEdge.Guard.cs: AIBaseArea.DigTilesOut(b)) gapLeft += b.tiles.Count;",   // C5b 검수 L5: the blocks still to find
            "AIEdge.Guard.cs: AIBaseArea.DigTilesOut(x));",   // S4 C5b (6.7): the repair lines
            "AIEdge.Guard.cs: AIBaseArea.FillExempt(new int2(t.x, t.y)));",   // 기지 넓히기 W4 (3.2): the breach scan leaves the dug tiles out
            "AIEdge.Guard.cs: AIBaseArea.IsProtectedGatherWall(t);",   // S4 non-disk base inside/edge natural wall gather protection
            "AIEdge.cs: AIBaseArea.DigTilesOut(b)) continue;",   // S4 C5b (6.7): the fill lines
            "AIPlayerSpikeMod.Chat.cs: AIBaseArea.HostSaid(server, _serverPlayer, a, text, all); } catch (Exception e) { LogError($\"basearea: host line for {a.Name} failed\", e); }",   // S4 C6 (9.3): the host's @line
            "AIPlayerSpikeMod.cs: AIBaseArea.Frame(hosted, server); } catch (Exception e) { LogError(\"basearea frame failed\", e); }",
            "AIFacilityBook.cs: AIBaseArea.ShareBox(b);",   // the log of a base too wide for its first facility look
            "AIReportGather.cs: AIBaseArea.ShareBox(b);",
        };
        want.Sort(StringComparer.Ordinal);
        bool same = users.Count == want.Count; for (int i = 0; same && i < want.Count; i++) same = users[i] == want[i];
        string cw = Src("AIBase.cs");
        Program.Check(same && Regex.IsMatch(cw, @"if \(act == AIWorldBaseRules\.MoveMain\) \{ try \{ AIBaseArea\.BaseMoved"),
            $"BASEAREAGAME callers: AIBaseArea is called from these places only — AIPlayerSpikeMod.Update (Frame), AIBase.ChangeWorldBase on MoveMain (T2), '/ai basearea' (Command), the edge fill's batch loops (C5b DigTilesOut), the host's @line before OnHostSaid (C6 HostSaid), '/ai base 범위' and the report's base fields (C7) — {string.Join(" | ", users)}");
    }

    static void SwitchOff()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string frame = Body(s, "public static void Frame(bool hosted, World server)");
        int off = frame.IndexOf("if (!on && !_used) return;", StringComparison.Ordinal), onAt = frame.IndexOf("bool on = On;", StringComparison.Ordinal);
        int read = frame.IndexOf("AIBaseAreaRead.Frame(server, now)", StringComparison.Ordinal);
        int load = frame.IndexOf("EnsureLoaded(", StringComparison.Ordinal), enter = frame.IndexOf("Enter(w)", StringComparison.Ordinal), drive = frame.IndexOf("Drive(server)", StringComparison.Ordinal), first = frame.IndexOf("First()", StringComparison.Ordinal);
        Program.Check(off > 0 && onAt > 0 && onAt < off && read > 0 && read < off && load > off && enter > off && drive > off && first > off && frame.Contains("if (on && !_t1Done) First();"),
            "BASEAREAGAME switch off: Frame carries a started dump on (as since C4), then returns before entering the world, reading base-areas.json, T1 or driving the runner — while the switch is off (basearea.off there; On read once into on) and no test command was used");
        string moved = Body(s, "public static void BaseMoved(int x, int y)");
        string cmd = Body(s, "public static void Command(World server, Entity player, string[] parts)");
        string tom = Body(s, "static void TestOnlyMoved(int x, int y)");
        Program.Check(Regex.IsMatch(moved, @"^\s*public static void BaseMoved\(int x, int y\)\s*\{\s*if \(!On\) \{ _t1Done = false; _pending\.Clear\(\); if \(!_used && _flow != null\) _flow\.Bump\(Kind\.Name, Main, ""base moved \(switch off\)""\); TestOnlyMoved\(x, y\); return; \}")
                      && tom.Contains("if (!_used || _flow == null) return;") && tom.Contains("_flow.Bump(null, Main, \"base moved (test only)\");") && !tom.Contains("Trigger(") && Regex.Matches(s, @"\b_used = true;").Count == 1 && cmd.Contains("_used = true;")
                      && s.Contains("public static string SwitchPath => AIBaseAreaFlow.OffPath(SwitchDir);")
                      && Regex.Matches(s, @"AIBaseAreaStore\.TryLoad\(").Count == 1 && Body(s, "static bool EnsureLoaded(float now)").Contains("AIBaseAreaStore.TryLoad("),
            "BASEAREAGAME switch off: T2 judges nothing with basearea.off there (its first line; a world only test commands touched: the generation up only, 검수 낮음 4); only a test command marks the state used; the file is read in one place (EnsureLoaded), reached past the switch");
        // 기지설계 review-b8a-fix 꼭 1: on → off → the base moved → on: T1 looked at again (BaseMoved off: _t1Done back), and a record of another
        // point is judged as T2 (First → JudgeMoved, the same path as BaseMoved with the switch on); with the switch on the T2 stands for T1
        string first1 = Body(s, "static void First()"), jm = Body(s, "static void JudgeMoved(AreaRecord rec, int x, int y, bool first = false)");
        int fa = first1.IndexOf("if (AIBaseAreaFlow.FirstAs(rec, p.x, p.y) == JudgeWhy.Moved) { Log($\"T1 why: {why} → T2\"); JudgeMoved(rec, p.x, p.y, true); return; }", StringComparison.Ordinal);
        int ft = first1.IndexOf("_flow.Trigger(Kind, Main, p.x, p.y, JudgeWhy.First,", StringComparison.Ordinal), fn = first1.IndexOf("if (why == null)", StringComparison.Ordinal);
        Program.Check(fa > fn && fn > 0 && ft > fa && moved.Contains("JudgeMoved(_set.Find(Main), x, y);") && moved.IndexOf("_t1Done = true;", StringComparison.Ordinal) > moved.IndexOf("JudgeMoved(", StringComparison.Ordinal)
                      && jm.Contains("if (rec != null && AIBaseAreaAsk.Close(rec, AIBaseAreaAsk.StMoved) > 0) Save(rec, null);") && jm.Contains("_flow.Trigger(Kind, Main, x, y, JudgeWhy.Moved, NowMs, ownKind: first);") && jm.Contains("Rev++;")
                      && moved.Contains("JudgeMoved(_set.Find(Main), x, y);") && !moved.Contains("JudgeMoved(_set.Find(Main), x, y, true)")
                      && Regex.Matches(s, @"JudgeWhy\.Moved, NowMs").Count == 1,
            "BASEAREAGAME review-b8a-fix 꼭 1: the base moved with the switch off → T1 looked at again when it is on; T1 with a record of another point → T2 (JudgeMoved: questions closed, the trigger, Rev up — one place); no record / a stand-in → T1 as before; a move with the switch on marks T1 done");
        // the test commands are test commands (TestCommands list): without testcmds.on nothing reaches AIBaseArea.Command
        string rd = Src("AIBaseAreaRead.cs");
        int c0 = rd.IndexOf("public static void Command(World server, Entity player, string[] parts)", StringComparison.Ordinal);
        Program.Check(c0 > 0 && rd.IndexOf("if (sub != \"dump\") { AIBaseArea.Command(server, player, parts); return; }", c0, StringComparison.Ordinal) > c0 && Src("AIBody.cs").Contains("\"basearea\","),
            "BASEAREAGAME switch off: judge · show · set · fallback · clear · reload are '/ai basearea' subcommands — test commands (testcmds.on)");
    }

    // 기지범위 S4 기본 켬 (사용자 결정 2026-11-15): on unless AIPlayers\basearea.off is there — the Core rule (AIBaseAreaFlow.SwitchOn on a
    // fake file set: no file, an old basearea.on, basearea.off, both, a look that throws) and the one reader (AIBaseArea.On, the sources)
    static void SwitchDefaultOn()
    {
        string dir = Path.Combine("W", "AIPlayers"), off = Path.Combine(dir, "basearea.off"), oldOn = Path.Combine(dir, "basearea.on");
        var looked = new List<string>();
        bool none = AIBaseAreaFlow.SwitchOn(dir, p => { looked.Add(p); return false; });
        Program.Check(none && looked.Count == 1 && looked[0] == off && AIBaseAreaFlow.OffPath(dir) == off && AIBaseAreaFlow.OffFile == "basearea.off",
            "BASEAREAGAME default on: no switch file → on; the one file looked at is AIPlayers\\basearea.off");
        looked.Clear();
        bool old = AIBaseAreaFlow.SwitchOn(dir, p => { looked.Add(p); return p == oldOn; });
        Program.Check(old && !looked.Contains(oldOn),
            "BASEAREAGAME default on: an old basearea.on left behind → on (not looked at: no harm)");
        bool offThere = AIBaseAreaFlow.SwitchOn(dir, p => p == off), both = AIBaseAreaFlow.SwitchOn(dir, p => p == off || p == oldOn);
        Program.Check(!offThere && !both,
            "BASEAREAGAME default on: basearea.off there → off (an old basearea.on beside it too) — off is the switch-off path, byte for byte as before");
        bool throws = AIBaseAreaFlow.SwitchOn(dir, p => throw new IOException("x")), noLook = AIBaseAreaFlow.SwitchOn(dir, null), noDir = AIBaseAreaFlow.SwitchOn(null, p => false);
        Program.Check(!throws && !noLook && !noDir,
            "BASEAREAGAME default on: the Core rule — a look that throws (or nothing to look with) → off; the game's look (AIFileFlags.Exists) does not throw, a look that fails there reads as no file → on");

        // the game side: AIBaseArea.On is the one reader — the Core rule on the file poll snapshot; nothing else reads a basearea
        // switch file (no "basearea.on" left in code; the file name only in Core OffFile; SwitchOn · OffPath called from AIBaseArea only)
        string s = NoComments(Src("AIBaseArea.cs"));
        bool on = s.Contains("static string SwitchDir") && s.Contains("_switchDir = Path.Combine(root, \"AIPlayers\");")
                  && s.Contains("public static bool On { get { try { return AIBaseAreaFlow.SwitchOn(SwitchDir, AIFileFlags.Exists); } catch { return false; } } }")
                  && s.Contains("public static string SwitchPath => AIBaseAreaFlow.OffPath(SwitchDir);")
                  && Regex.Matches(s, @"\bSwitchDir\b").Count == 5 && s.Contains("public static bool ShareOn { get { try { return AIBaseAreaFlow.ShareSwitchOn(SwitchDir, AIFileFlags.Exists); } catch { return false; } } }") && Regex.Matches(s, @"\bSwitchPath\b").Count == 1 && !Regex.IsMatch(s, @"AIFileFlags\.Exists\(")
                  && s.Contains("public static bool GrowOn { get { try { return AIBaseAreaGrow.SwitchOn(SwitchDir, AIFileFlags.Exists); } catch { return false; } } }");   // the grow switch (basearea-grow.off), read the same way
        string dirS = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var odd = new List<string>();
        foreach (var f in Directory.GetFiles(dirS, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f), code = NoComments(File.ReadAllText(f));
            if (Regex.IsMatch(code, @"basearea\.on\b")) odd.Add(name + ": basearea.on");
            if (name != "AIBaseAreaFlow.cs" && code.Contains("\"basearea.off\"")) odd.Add(name + ": \"basearea.off\"");
            if (name != "AIBaseArea.cs" && name != "AIBaseAreaFlow.cs" && Regex.IsMatch(code, @"\bAIBaseAreaFlow\s*\.\s*(?:SwitchOn|OffPath|OffFile)\b|\bAIBaseArea\s*\.\s*SwitchPath\b")) odd.Add(name + ": the switch read");
        }
        Program.Check(on && odd.Count == 0,
            $"BASEAREAGAME default on: AIBaseArea.On is the one switch reader (Core SwitchOn on AIFileFlags.Exists, which does not throw: a failed look → on), SwitchPath the off file; no other place reads a basearea switch file — {string.Join(" | ", odd)}");
    }

    static void Saves()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string save = Body(s, "static void Save(AreaRecord rec, AreaInput judged)"), start = Body(s, "static void StartSave(");
        int run = start.IndexOf("Task.Run(", StringComparison.Ordinal);
        Program.Check(save.Contains("_set.Write()") && save.Contains("AreaInput.Write(judged)") && !start.Contains("_set") && run > 0
                      && start.IndexOf("SaveText(s.mapPath", run, StringComparison.Ordinal) > run && start.IndexOf("SaveText(s.setPath", run, StringComparison.Ordinal) > start.IndexOf("SaveText(s.mapPath", run, StringComparison.Ordinal)
                      && save.Contains("if (_save != null && !_save.IsCompleted) { _saveNext = next; return; }") && save.Contains("AIBaseAreaStore.Load.Unreadable"),
            "BASEAREAGAME save (8.1, 검수 L2): the texts made on the game thread (set.Write, AreaInput.Write), the worker thread writes them only — the map file first; one writing at a time (the last one waits); a file that did not read is not written over");
        string apply = Body(s, "static void Apply(JudgeDo d)");
        int cur = apply.IndexOf("if (!_flow.Current(d))", StringComparison.Ordinal), put = apply.IndexOf("_set.Put(rec)", StringComparison.Ordinal);
        Program.Check(cur >= 0 && put > cur && apply.Contains("AIBaseAreaRules.ApplyPins(") && apply.Contains("AIBaseAreaFlow.StandIn(") && apply.Contains("UnixSec"),
            "BASEAREAGAME apply (C1 검수 M2): Current(d) is checked before the record changes; the host's pins laid over; the stand-in rule; unix in seconds");
    }

    static void Sends()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string send = Body(s, "static void Send(JudgeDo d)");
        Program.Check(Regex.Matches(s, @"new UnityWebRequest\(").Count == 1 && send.Contains("AIPlanner.BridgeUrl + \"/v1/judge\"") && send.Contains("_req.timeout = 160;")
                      && send.Contains("var notes = AIBaseAreaAsk.NotesFor(") && send.Contains("AIBaseAreaFlow.Body(d.Send, _world, prompt, notes)") && send.Contains("AIBaseAreaMap.Brief(m.Input.n, notes)"),
            "BASEAREAGAME send (6.1, C2 검수 L5): one request — POST /v1/judge, 160 s; the notes of NotesFor (6 · 120 · 600) in the prompt and as host_notes");
        Program.Check(Regex.Matches(s, @"AIBaseAreaFlow\.BaseArea\(\)").Count == 1 && s.Contains("static readonly JudgeKind Kind = AIBaseAreaFlow.BaseArea();") && Regex.Matches(s, @"_flow\.Register\(Kind\)").Count == 1,
            "BASEAREAGAME kind (C1 2차 N2): one kind instance a process, registered once a flow (a world)");
        string read = Body(s, "static void StartRead(World server, JudgeJob job, long now)"), done = Body(s, "static void ReadDone(JudgeJob job, AreaInput a)");
        string drive = Body(s, "static void Drive(World server)");
        Program.Check(read.Contains("var player = ReadPlayer(server, out string reader);") && read.Contains("_flow.Unread(job, now, NoReader, JudgeFlow.UnreadMs)") && !read.Contains("AIAgent.Enter(")
                      && read.Contains("AIBaseAreaRead.Read(server, player, reader, JoinedDoors(), job.BaseId, job.X, job.Y, job.R,")
                      && read.Contains("_flow.Unread(job, NowMs, why, why.Contains(\"칸 종류 표\") ? JudgeFlow.UnreadLongMs : JudgeFlow.UnreadMs)") && !read.Contains("MapRead(")
                      && done.Contains("if (a == null) { _flow.Unread(job, NowMs, \"the read stopped\"); return; }") && done.Contains("var jm = AIBaseAreaFlow.MapOf(a, m, prev, local);") && done.Contains("bool local = AIBaseAreaFlow.LocalWhyOk(job.Why) && job.Only == null && AIBaseAreaAsk.NotesFor(rec).Count == 0;") && done.Contains("jm.Text = m != null ? AIBaseAreaMap.MapText(m) : \"\";")
                      && done.Contains("rec.X == job.X && rec.Y == job.Y") && drive.Contains("if (d.Act == JudgeAct.Read) { StartRead(server, d.Job, now); break; }"),
            "BASEAREAGAME read (C5 검수 H1 · C4 검수 M1 · 낮음 2·3, L1; 기지설계-초반-지연 묶음 1): read at once with the host's entity, no member's scope (no player entity: 5 s) / not started (5 s; the tile table differs: 30 s) / stopped → back to waiting with the next look later (Unread), one read start a frame; the map and its text built on a worker thread; the previous objects only of the same base point");
        string rp = Body(s, "internal static Entity ReadPlayer(World server, out string readerId)"), jd = Body(s, "internal static HashSet<int2> JoinedDoors()");
        Program.Check(rp.Contains("AIBody.HostEntity(server)") && rp.Contains("em.HasBuffer<CanCraftObjectsBuffer>(h)") && rp.Contains("readerId = \"host\"") && rp.IndexOf("readerId = \"host\"", StringComparison.Ordinal) < rp.IndexOf("AIPlayerSpikeMod.IsJoined(a)", StringComparison.Ordinal)
                      && jd.Contains("using (AIAgent.Enter(a)) foreach (var t in AIEdge.OwnDoorTiles) s.Add(t);"),
            "BASEAREAGAME read player (묶음 1): the host's entity first, else the first joined member's; owndoor = the joined members' doors put together");
        // C5 검수 낮음 1 · 2 · 3
        string first = Body(s, "static void First()"), cmd2 = Body(s, "public static void Command(World server, Entity player, string[] parts)"), ss = Body(s, "static void StartSave(");
        int bl = first.IndexOf("if (!AIBase.BasesLoaded(_world)) return;", StringComparison.Ordinal);
        Program.Check(bl >= 0 && bl < first.IndexOf("_t1Done = true;", StringComparison.Ordinal) && Src("AIBase.cs").Contains("internal static bool BasesLoaded(string w)")
                      && send.Contains("_mapText.TryGetValue(m, out var mt) ? AIBaseAreaMap.Brief(m.Input.n, notes) + \"\\n\" + mt : AIBaseAreaMap.Prompt(m, notes)")
                      && cmd2.Contains("_saveGen++; _saveNext = null;") && ss.Contains("if (s.gen != _saveGen)"),
            "BASEAREAGAME 검수 낮음 1·2·3: T1 waits for bases.json (not judged at the core by mistake); the prompt is Brief + the map text built on the worker thread; reload drops a save asked before it and waits for the one going");
        var pm = AIBaseAreaMap.Build(BaseAreaTests.BusyMap()); var pn = new List<string> { "동쪽 창고도 기지" };
        Program.Check(AIBaseAreaMap.Brief(pm.Input.n, pn) + "\n" + AIBaseAreaMap.MapText(pm) == AIBaseAreaMap.Prompt(pm, pn),
            "BASEAREAGAME 검수 낮음 2: Brief + newline + MapText is Prompt byte for byte (the send's text made of the worker thread's map text)");
        // C5 검수 2차 낮음 1: a map not built on the worker thread waits like a read that did not start (Unread, 30 s), not MapRead(null)
        Program.Check(drive.Contains("_flow.Unread(job, now, \"map not built\", JudgeFlow.UnreadLongMs);") && !drive.Contains("t.IsFaulted ? null"),
            "BASEAREAGAME 검수 2차 낮음 1: a map that did not build looks again 30 s later (Unread), not a read again at once");
    }

    static void Leaves()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string frame = Body(s, "public static void Frame(bool hosted, World server)"), leave = Body(s, "static void Leave(string why)");
        Program.Check(frame.Contains("if (!hosted || server == null || !server.IsCreated) { if (_world != null) Leave(\"월드를 나감\"); return; }") && frame.Contains("if (_world != null && _world != w) Leave(\"다른 월드\");")
                      && leave.Contains("_flow = null;") && leave.Contains("_used = false;") && !leave.Contains("Abort"),
            "BASEAREAGAME world: leaving or another world drops the state (a new flow and file read in the next world); the request on its way is not cut (the bridge would stay busy, 6.1)");
    }

    // S4 C5b (6.6): PinTiles — behind the switch, the range at once (Rev up, the generation not), the 5 s batch, at once on a dig's end
    // and on leaving, a base with no record keeps them; Core AddLive (the live codes round the dug tiles, the range's doors and the
    // other edges kept, a tile outside the window too, the same tiles again nothing)
    static void PinsC5b()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string pin = Body(s, "public static bool PinTiles(string baseId, IList<(int y, int x0, int x1)> runs, string by)"), p2 = Body(s, "static bool Pin(AreaRecord rec, IList<(int y, int x0, int x1)> runs, string by, string how)");
        string frame = Body(s, "public static void Frame(bool hosted, World server)"), leave = Body(s, "static void Leave(string why)"), ended = Body(s, "public static void DigEnded(string baseId, string by)");
        string start = Body(s, "static void StartSave("), moved = Body(s, "public static void BaseMoved(int x, int y)"), attach = Body(s, "static void AttachPending()");
        Program.Check(Regex.IsMatch(pin, @"^\s*public static bool PinTiles\([^\n]*\)\s*\{\s*if \(!On\) return false;") && pin.Contains("_pending[id] = p = new AreaPins();") && pin.Contains("return Pin(rec, runs, by, \"\");")
                      && p2.Contains("AIBaseAreaRules.AddLive(r,") && p2.Contains("AIBaseAreaRead.LiveCode(tr, x, y)") && p2.Contains("Rev++;") && p2.Contains("rec.SetInside(r.Inside);") && p2.Contains("AIBaseAreaRules.Dropped(_maps.TryGetValue(rec.Id, out var jm) ? jm : null, rec.Pins)") && p2.Contains("!dropped(t.x, t.y)")
                      && !p2.Contains("_flow") && !pin.Contains("_flow") && !p2.Contains("Save(") && p2.Contains("if (_pinSaveAt < 0) _pinSaveAt = Time.realtimeSinceStartup + PinSaveSec;"),
            "BASEAREAGAME C5b PinTiles (6.6): nothing with the switch off (basearea.off); the pins and the shared range at once (the live tiles, the record's inside and edge), Rev up, the generation not (no _flow); the host's drop wins; no record: kept in memory; the file waits for the batch");
        int off = frame.IndexOf("if (!on && !_used) return;", StringComparison.Ordinal);
        Program.Check(frame.IndexOf("if (_pinSaveAt >= 0 && now >= _pinSaveAt) { _pinSaveAt = -1; Save(null, null); }", StringComparison.Ordinal) > off && frame.IndexOf("if (_pending.Count > 0) AttachPending();", StringComparison.Ordinal) > off && off > 0
                      && leave.IndexOf("if (_pinSaveAt >= 0 || ended > 0) { _pinSaveAt = -1; Save(null, null); }", StringComparison.Ordinal) >= 0 && leave.Contains("StartSave(n, _save);") && leave.IndexOf("_world = null", StringComparison.Ordinal) > leave.IndexOf("Save(null, null)", StringComparison.Ordinal)
                      && start.Contains("after.Wait();") && start.IndexOf("after.Wait();", StringComparison.Ordinal) < start.IndexOf("SaveText(s.mapPath", StringComparison.Ordinal)
                      && Regex.IsMatch(ended, @"^\s*public static void DigEnded\([^)]*\)\s*\{\s*if \(!On \|\| _world == null\) return;") && ended.Contains("Save(null, null)")
                      && moved.Contains("_pending.Clear();") && attach.Contains("Pin(rec, g.Runs, g.By, \" (kept)\")") && PinSaveSec() == 5f
                      && Body(s, "static void Apply(JudgeDo d)").Contains("AIBaseAreaRules.ApplyPins(m, range, pins, warnings, DugCodes(pins, m));")
                      && Body(s, "static Func<int, int, char> DugCodes(AreaPins pins, AreaMap m)").Contains("if (pins == null || pins.AddTiles.Count == 0 || m == null || _server == null || !_server.IsCreated) return null;"),
            "BASEAREAGAME C5b save (6.6): the dug tiles' file every 5 s past the switch (one batch), at once when a dig job ends (DigEnded) and on leaving the world (before the state is dropped; a writing waiting is chained after the one going); a kept base's tiles put in once it has a record; the base moved drops the kept ones; a judgement applied counts the edge round the dug tiles by the live tiles (none: the map's, as before)");

        // Core AddLive: a room (0,0)-(1,0), walls round it, a door at (-1,0); (2,0) dug — live: (2,0) floor, (3,0) · (2,1) · (2,-1) walls
        var r = new AreaRange();
        r.Inside.Add((0, 0)); r.Inside.Add((1, 0));
        foreach (var t in new[] { (-1, 0), (0, 1), (1, 1), (0, -1), (1, -1), (2, 0) }) r.Edge.Add(t);
        r.Doors.Add((-1, 0));
        var live = new Dictionary<(int, int), char> { [(2, 0)] = '.', [(3, 0)] = '#', [(2, 1)] = '#', [(2, -1)] = '#', [(1, 0)] = '.', [(-1, 0)] = '.' };
        int calls = 0;
        Func<int, int, char> codes = (x, y) => { calls++; return live.TryGetValue((x, y), out var c) ? c : '#'; };
        int n = AIBaseAreaRules.AddLive(r, new List<(int y, int x0, int x1)> { (0, 2, 2) }, codes);
        var edge = new HashSet<(int x, int y)>(r.Edge);
        bool ok1 = n == 1 && r.Inside.Contains((2, 0)) && !edge.Contains((2, 0)) && edge.Contains((3, 0)) && edge.Contains((2, 1)) && edge.Contains((2, -1))
                   && edge.Contains((-1, 0)) && r.Doors.Count == 1 && r.Doors[0] == (-1, 0) && edge.Contains((0, 1)) && edge.Contains((1, -1)) && r.IsEdge(3, 0) && !r.IsEdge(2, 0);
        int again = AIBaseAreaRules.AddLive(r, new List<(int y, int x0, int x1)> { (0, 2, 2) }, codes);
        // a dug tile far outside any judged window (6.9: kept and put in) — its live neighbours make its edge
        int far = AIBaseAreaRules.AddLive(r, new List<(int y, int x0, int x1)> { (200, 200, 201) }, codes);
        Program.Check(ok1 && again == 0 && far == 2 && r.Inside.Contains((201, 200)) && r.IsEdge(202, 200) && r.IsEdge(200, 201) && !r.IsEdge(201, 200),
            $"BASEAREAGAME C5b AddLive (6.6 · 6.9): the dug tile in, its live walls the new edge, the door and the other edges kept, the same tiles again nothing, a tile outside the window in too ({string.Join(" ", r.Edge)})");
    }
    // C5b 검수 L2: the host's drop keeps a dug tile out when it is a drop tile or in a dropped zone (more than half drop tiles, not the base point's)
    static void DroppedC5b()
    {
        var bm = AIBaseAreaMap.Build(BaseAreaTests.BusyMap());
        var other = bm.Zones.Find(z => z.index != bm.BaseZone && z.Area >= 3);
        var bz = bm.BaseZone >= 0 ? bm.Zones[bm.BaseZone] : null;
        if (other == null || bz == null) { Program.Check(false, "BASEAREAGAME C5b 검수 L2: the busy map has a base zone and another zone"); return; }
        var ot = new List<(int x, int y)>(other.tiles); var bt = new List<(int x, int y)>(bz.tiles);
        var p = new AreaPins();
        p.PinZone(ot.GetRange(0, ot.Count / 2 + 1), false, "호스트", 1);   // more than half of the other zone
        p.PinZone(bt, false, "호스트", 1);                                 // the whole base zone: never a dropped zone, its tiles drop tiles
        var f = AIBaseAreaRules.Dropped(bm, p); var g = AIBaseAreaRules.Dropped(null, p); var none = AIBaseAreaRules.Dropped(bm, new AreaPins());
        var last = ot[ot.Count - 1];
        Program.Check(f(last.x, last.y) && !g(last.x, last.y) && g(ot[0].x, ot[0].y) && f(bt[0].x, bt[0].y) && !none(last.x, last.y) && !f(10000, 10000),
            "BASEAREAGAME C5b 검수 L2: Dropped — a tile of a dropped zone (not itself a drop tile) is out with the judged map, only the drop tiles without it; the base point's zone only by its drop tiles; no drop: nothing out");
    }

    static float PinSaveSec() { var m = Regex.Match(Src("AIBaseArea.cs"), @"const float PinSaveSec = (\d+)f;"); return m.Success ? float.Parse(m.Groups[1].Value) : -1; }

    // S4 C5b (6.7): FillExempt — the open ('doing') dig jobs' tiles with their 8 neighbours and the dug tiles themselves (always) taken
    // out of the edge fill's lines; nothing to leave out (the hook null, no dug tile): the batch as before
    static void ExemptC5b()
    {
        // the base design's Core: OpenDigs gives the 'doing' jobs only; OpenRuns their todo and dug
        var set = new AIBasePlanSet(); var bp = new BasePlanRecord { BaseId = "base" };
        foreach (var (id, st, y) in new[] { ("d1", BasePlanDig.Doing, 0), ("d2", BasePlanDig.Planned, 10), ("d3", BasePlanDig.Paused, 20), ("d4", BasePlanDig.Done, 30), ("d5", BasePlanDig.Stopped, 40) })
        {
            var d = new BasePlanDig { Id = id, State = st }; d.Todo.Add((y, 5, 6)); d.Dug.Add((y, 4, 4)); bp.Digs.Add(d);
        }
        set.Put(bp);
        var runs = AIBaseAreaWatch.OpenRuns(set.OpenDigs("base"));
        Program.Check(runs.Count == 2 && runs.Contains((0, 5, 6)) && runs.Contains((0, 4, 4)) && AIBaseAreaWatch.OpenRuns(set.OpenDigs("other")).Count == 0 && AIBaseAreaWatch.OpenRuns(null).Count == 0,
            "BASEAREAGAME C5b OpenDigs (6.7): the doing job's todo and dug only (planned · paused · done · stopped give none; another base none; no hook none)");
        // the record: the done job d4's dug tile (30: 4) pinned — exempt itself, its neighbours not
        var rec = new AreaRecord(); rec.Pins.PinTiles(new List<(int y, int x0, int x1)> { (30, 4, 4) }, "dig:d4", 1);
        var ex = AIBaseAreaWatch.Exempt(rec, runs);
        bool doing = true; for (int x = 3; x <= 7; x++) for (int y = -1; y <= 1; y++) doing &= ex.Contains((x, y));
        Program.Check(doing && !ex.Contains((8, 0)) && !ex.Contains((5, 2)) && ex.Contains((4, 30)) && !ex.Contains((5, 30)) && !ex.Contains((4, 31)) && !ex.Contains((5, 10)) && ex.Count == 15 + 1,
            "BASEAREAGAME C5b FillExempt (6.7): a doing job's tiles and their 8 neighbours; a dug tile itself after its job ended, not its neighbours (the new walls round it stay to keep); a planned job's tiles not");
        // a member's edge plan line through the dug tile and the doing job: those tiles leave the batch, the rest are filled
        EdgeBatch B(params (int x, int y)[] ts) { var b = new EdgeBatch { gap = 0 }; foreach (var t in ts) { b.tiles.Add(t); b.stands.Add((t.x, t.y - 1)); } return b; }
        var line = B((3, 30), (4, 30), (5, 30), (8, 1), (7, 1)); line.doorSides.Add((4, 30)); line.closesGap = true; line.closesToDoor = true; line.closeTile = (7, 1);
        bool none = AIBaseAreaWatch.FillOut(line, ex);
        var all = B((4, 30), (6, 1));
        var same = B((9, 9), (10, 9)); same.closesGap = true;
        bool noneAll = AIBaseAreaWatch.FillOut(all, ex), noneNull = AIBaseAreaWatch.FillOut(same, null), noneEmpty = AIBaseAreaWatch.FillOut(same, new HashSet<(int x, int y)>());
        Program.Check(!none && string.Join(" ", line.tiles) == "(3, 30) (5, 30) (8, 1)" && string.Join(" ", line.stands) == "(3, 29) (5, 29) (8, 0)" && line.doorSides.Count == 0 && !line.closesGap && !line.closesToDoor && line.closeTile == null && same.closesGap
                      && noneAll && all.tiles.Count == 0 && all.stands.Count == 0 && !noneNull && !noneEmpty && same.tiles.Count == 2 && same.stands.Count == 2,
            $"BASEAREAGAME C5b FillOut (6.7): a plan line through a dug tile and a doing job loses those tiles (stands and door sides with them), the rest stays; all out → no line; nothing exempt → the batch as it was ({string.Join(" ", line.tiles)})");

        string s = NoComments(Src("AIBaseArea.cs"));
        string exNow = Body(s, "static HashSet<(int x, int y)> ExemptNow()"), dto = Body(s, "public static bool DigTilesOut(EdgeBatch b)"), odr = Body(s, "public static List<(int y, int x0, int x1)> OpenDigRuns(string baseId)");
        string edge = NoComments(Src("AIEdge.cs")), guard = NoComments(Src("AIEdge.Guard.cs"));
        string cand = Body(edge, "public static List<AICandidate> Candidates("), gc = Body(guard, "public static List<AICandidate> GuardCandidates(");
        int loop = cand.IndexOf("foreach (var b in Batches(server, player))", StringComparison.Ordinal);
        int sc = gc.IndexOf("if (scan == null) return res;", StringComparison.Ordinal), ro = gc.IndexOf("batches.RemoveAll(x => AIBaseArea.DigTilesOut(x));", StringComparison.Ordinal);
        Program.Check(exNow.Contains("var rec = On && _world != null && _world == AIPlayerSpikeMod.WorldId ? Live(Main) : null;") && exNow.Contains("if (runs.Count > 0 || dug.Count > 0 || rec != null) _exempt = AIBaseAreaWatch.Exempt(rec, runs, dug);")
                      && exNow.Contains("_exemptFrame = f; _exempt = null;") && Regex.IsMatch(dto, @"var s = ExemptNow\(\);\s*if \(s == null \|\| b == null \|\| b.tiles.Count == 0\) return false;")
                      && odr.Contains("if (f == null) return new List<(int y, int x0, int x1)>();") && s.Contains("public static Func<string, IList<OpenDig>> OpenDigs;") && !Regex.IsMatch(s, @"\bclass OpenDig\b")
                      && loop > 0 && cand.IndexOf("if (AIBaseArea.DigTilesOut(b)) continue;", loop, StringComparison.Ordinal) - loop < 80 && Regex.Matches(edge, @"AIBaseArea\.").Count == 1
                      && sc > 0 && ro > sc && ro < gc.IndexOf("foreach (var b in batches)", StringComparison.Ordinal) && Regex.Matches(guard, @"AIBaseArea\.").Count == 4 && Regex.Matches(guard, @"AIBaseArea\.FillExempt\(").Count == 1 && Regex.Matches(guard, @"AIBaseArea\.IsProtectedGatherWall\(").Count == 1,
            "BASEAREAGAME C5b wiring (6.7): the edge fill's two batch loops (Candidates: edgefill, GuardCandidates: edgerepair — the four lines) take the exempt tiles out first; the hooks null and no dug tile → no set → the batches untouched (the lines byte for byte as before); the dug tiles only with the switch on (no basearea.off); OpenDig is the base design's (not defined here)");
    }

    // S4 DugRuns (6.7 2, after the baseplan 3f7a6bf7 merge): the base design's AIBasePlanSet.DugRuns — every dig job's dug tiles, any
    // state — joins FillExempt's dug tiles part: the tiles themselves only, never their 8 neighbours; with the switch off too (the hook's
    // side, like OpenDigs); both hooks null and no add_tiles: no set (the edge lines as before)
    static void ExemptDugRuns()
    {
        var set = new AIBasePlanSet(); var bp = new BasePlanRecord { BaseId = "base" };
        foreach (var (id, st, y) in new[] { ("d1", BasePlanDig.Doing, 0), ("d2", BasePlanDig.Planned, 10), ("d3", BasePlanDig.Paused, 20), ("d4", BasePlanDig.Done, 30), ("d5", BasePlanDig.Stopped, 40) })
        {
            var d = new BasePlanDig { Id = id, State = st }; d.Todo.Add((y, 5, 6)); d.Dug.Add((y, 4, 4)); bp.Digs.Add(d);
        }
        var d6 = new BasePlanDig { Id = "d6", State = BasePlanDig.Done }; d6.Dug.Add((50, 10, 12)); d6.Dug.Add((50, 11, 14)); bp.Digs.Add(d6);   // overlapping runs, one job
        set.Put(bp);
        // basearea off: no record (PinTiles keeps nothing); the hooks as B13 will set them
        var open = AIBaseAreaWatch.OpenRuns(set.OpenDigs("base")); var dug = set.DugRuns("base");
        var ex = AIBaseAreaWatch.Exempt(null, open, dug);
        bool doing = true; for (int x = 3; x <= 7; x++) for (int y = -1; y <= 1; y++) doing &= ex.Contains((x, y));
        bool ended = true, round = false;
        foreach (int y in new[] { 10, 20, 30, 40 })
        {
            ended &= ex.Contains((4, y));
            round |= ex.Contains((3, y)) || ex.Contains((5, y)) || ex.Contains((4, y - 1)) || ex.Contains((4, y + 1)) || ex.Contains((3, y + 1)) || ex.Contains((5, y - 1)) || ex.Contains((6, y));
        }
        bool d6in = true; for (int x = 10; x <= 14; x++) d6in &= ex.Contains((x, 50));
        bool d6round = ex.Contains((9, 50)) || ex.Contains((15, 50)) || ex.Contains((12, 49)) || ex.Contains((12, 51));
        Program.Check(doing && ended && !round && d6in && !d6round && ex.Count == 15 + 4 + 5,
            $"BASEAREAGAME DugRuns FillExempt (6.7 2): with basearea off (no record) a finished (done · stopped), paused or planned job's dug tile is left out itself, not one of its 8 neighbours nor its todo; a doing job keeps its tiles and 8 neighbours; overlapping runs once ({ex.Count})");
        // a member's edge plan line through the done job's dug tile and its neighbours: only the dug tile leaves the batch
        EdgeBatch B(params (int x, int y)[] ts) { var b = new EdgeBatch { gap = 0 }; foreach (var t in ts) { b.tiles.Add(t); b.stands.Add((t.x, t.y - 1)); } return b; }
        var line = B((3, 30), (4, 30), (5, 30), (4, 31)); line.closesGap = true;
        bool none = AIBaseAreaWatch.FillOut(line, ex);
        var only = B((4, 40)); bool noneOnly = AIBaseAreaWatch.FillOut(only, ex);
        Program.Check(!none && string.Join(" ", line.tiles) == "(3, 30) (5, 30) (4, 31)" && string.Join(" ", line.stands) == "(3, 29) (5, 29) (4, 30)" && !line.closesGap && noneOnly && only.tiles.Count == 0,
            $"BASEAREAGAME DugRuns FillOut (6.7 2): a plan line through a finished job's dug tile loses that tile only — its neighbours are still filled; a line of the dug tile alone is not made ({string.Join(" ", line.tiles)})");
        // the watch passes no dugRuns (as before); nothing: an empty set; a broken run (int.MaxValue long) passed over at once, a long joined one kept
        var watch = AIBaseAreaWatch.Exempt(null, open);
        var t0 = DateTime.UtcNow;
        var broken = AIBaseAreaWatch.Exempt(null, new List<(int y, int x0, int x1)>(), new List<(int y, int x0, int x1)> { (0, 0, int.MaxValue), (1, int.MinValue, int.MaxValue), (2, 7, 3), (3, 0, AIBaseAreaWatch.MaxDugSpan), (4, int.MaxValue - 3, int.MaxValue) });
        double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
        Program.Check(watch.Count == 15 && AIBaseAreaWatch.Exempt(null, null, null).Count == 0 && AIBaseAreaWatch.Exempt(null, open, new List<(int y, int x0, int x1)>()).Count == 15
                      && broken.Count == 5 + AIBaseAreaWatch.MaxDugSpan + 1 + 4 && broken.Contains((3, 2)) && broken.Contains((int.MaxValue, 4)) && !broken.Contains((0, 0)) && ms < 1000,
            $"BASEAREAGAME DugRuns Exempt: the watch's call (no dugRuns) as before; none → nothing; x1 < x0 read both ways; a run past MaxDugSpan ({AIBaseAreaWatch.MaxDugSpan}) is broken and passed over at once ({ms:F0} ms), one of MaxDugSpan kept, one ending at int.MaxValue ends");

        // the game side: the DugRuns hook (null: none; throws: LogError, none) — read every frame with OpenDigRuns, not behind On
        string s = NoComments(Src("AIBaseArea.cs"));
        string exNow = Body(s, "static HashSet<(int x, int y)> ExemptNow()"), pdr = Body(s, "public static List<(int y, int x0, int x1)> PlanDugRuns(string baseId)");
        int recAt = exNow.IndexOf("var rec = On", StringComparison.Ordinal), dugAt = exNow.IndexOf("var dug = PlanDugRuns(Main);", StringComparison.Ordinal);
        Program.Check(s.Contains("public static Func<string, IList<(int y, int x0, int x1)>> DugRuns;") && pdr.Contains("var f = DugRuns;") && pdr.Contains("if (f == null) return new List<(int y, int x0, int x1)>();")
                      && pdr.Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"basearea: DugRuns failed\", e);") && !Regex.IsMatch(pdr, @"\bOn\b")
                      && dugAt > 0 && recAt > dugAt && Regex.Matches(exNow, @"\bdug\b").Count == 3 && Regex.Matches(s, @"PlanDugRuns\(").Count == 2
                      && Body(s, "static void WatchCompare(").Contains("OpenDigRuns(Main)") && !Body(s, "static void WatchCompare(").Contains("PlanDugRuns"),
            "BASEAREAGAME DugRuns wiring (6.7 2): the hook (null: none, throws: LogError and none) read in ExemptNow before and apart from the switch's record (On), handed as Exempt's dugRuns (the tiles themselves; not openDigRuns); used nowhere else (the watch's Changed keeps OpenDigRuns only)");
        // 검수 L1 (review-s4-dugruns.md): with basearea off Frame returns before Enter, so _world stays null (and _set, _flow, _used
        // are unset) — the dug tiles part must not look at any of them, nor at the switch, on its way FillExempt / DigTilesOut →
        // ExemptNow → PlanDugRuns. PlanDugRuns is these lines exactly; ExemptNow returns _exempt only and names the switch or the world
        // state in the add_tiles record's line alone; FillExempt and DigTilesOut ask ExemptNow first and name none of them. (The
        // edge lines that call DigTilesOut are pinned above and in Callers.)
        string Flat(string x) => Regex.Replace(x, @"\s+", " ").Trim();
        var gate = new Regex(@"\b(?:On|_world|SwitchPath|_used|_loaded|_set|_flow|_server|_pendingWorld|WorldId|IsJoined|AIFileFlags)\b");
        const string recLine = "var rec = On && _world != null && _world == AIPlayerSpikeMod.WorldId ? Live(Main) : null;";
        var exGated = new List<string>();
        foreach (var ln in exNow.Split('\n')) if (gate.IsMatch(ln) && ln.Trim() != recLine) exGated.Add(ln.Trim());
        var exReturns = new List<string>(); foreach (Match mt in Regex.Matches(exNow, @"\breturn\b[^;]*;")) exReturns.Add(mt.Value);
        string fe = Flat(Body(s, "public static bool FillExempt(int2 t)")), dto2 = Body(s, "public static bool DigTilesOut(EdgeBatch b)");
        string dtoIn = dto2.Length > 0 ? dto2.Substring(dto2.IndexOf('{') + 1).TrimStart() : "";
        Program.Check(Flat(pdr) == "public static List<(int y, int x0, int x1)> PlanDugRuns(string baseId) { var f = DugRuns; if (f == null) return new List<(int y, int x0, int x1)>(); try { var l = f(baseId ?? Main); return l != null ? new List<(int y, int x0, int x1)>(l) : new List<(int y, int x0, int x1)>(); } catch (Exception e) { AIPlayerSpikeMod.LogError(\"basearea: DugRuns failed\", e); return new List<(int y, int x0, int x1)>(); } }"
                      && exGated.Count == 0 && exNow.Contains(recLine) && exReturns.Count == 2 && exReturns.TrueForAll(r => r == "return _exempt;")
                      && fe == "public static bool FillExempt(int2 t) { var s = ExemptNow(); return s != null && s.Contains((t.x, t.y)); }"
                      && dtoIn.StartsWith("var s = ExemptNow();", StringComparison.Ordinal) && !gate.IsMatch(dto2),
            $"BASEAREAGAME DugRuns off (6.7 2, 검수 L1): basearea off and _world null — a finished job's dug tile still leaves the edge fill: PlanDugRuns is the hook and nothing else, ExemptNow returns _exempt only and names the switch / world state in the record's line alone, FillExempt · DigTilesOut ask ExemptNow first ({string.Join(" | ", exGated)}{(exReturns.TrueForAll(r => r == "return _exempt;") ? "" : " | " + string.Join(" ", exReturns))})");
        // B13's part, not here: nothing in this branch sets the hooks or calls PinTiles · DigEnded — with both switches off the hooks
        // are null, ExemptNow gives null and the edge lines are as before byte for byte
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"); var setters = new List<string>();
        // 검수 L5: also `+=` · `-=` · `??=` on a hook, and AIBaseArea's own unqualified PinTiles( · DigEnded( calls (not the two
        // definitions, not another type's member like rec.Pins.PinTiles)
        var hookSet = new Regex(@"\b(?:AIBaseArea\s*\.\s*)?(?:OpenDigs|DugRuns)\s*(?:[+\-]|\?\?)?=(?![=>])[^\n]*|\bAIBaseArea\s*\.\s*(?:PinTiles|DigEnded)\s*\([^\n]*");
        var bareCall = new Regex(@"(?<!\.\s*)(?<!\b(?:bool|void)\s+)\b(?:PinTiles|DigEnded)\s*\([^\n]*");
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string text = NoComments(File.ReadAllText(f).Replace("\r\n", "\n"));
            foreach (Match mt in hookSet.Matches(text)) setters.Add(Path.GetFileName(f) + ": " + mt.Value.Trim());
            if (Regex.IsMatch(text, @"\bclass\s+AIBaseArea\b")) foreach (Match mt in bareCall.Matches(text)) setters.Add(Path.GetFileName(f) + ": " + mt.Value.Trim());
        }
        // 기지 넓히기 W2 (B13's part): the base design alone sets the hooks — in its Enter (the switch on) and back to null in its Drop — and
        // calls PinTiles · DigEnded (PinDug, WidenEnded); with baseplan.off it never enters, so the hooks stay null and the edge lines are as before
        setters.Sort(StringComparer.Ordinal);
        var wired = new List<string>
        {
            "AIBasePlan.Widen.cs: AIBaseArea.DigEnded(Main, \"dig:\" + d.Id);",
            "AIBasePlan.Widen.cs: AIBaseArea.OpenDigs = OpenDigsHook; AIBaseArea.DugRuns = DugRunsHook;",
            "AIBasePlan.Widen.cs: AIBaseArea.OpenDigs = null; AIBaseArea.DugRuns = null;",
            "AIBasePlan.Widen.cs: AIBaseArea.PinTiles(Main, runs, \"dig:\" + d.Id); }",
        };
        string widen = BasePlanSources.Widen;
        string attach = Body(widen, "static void AttachWidenHooks()"), leave = Body(widen, "static void LeaveWidenSession()");
        bool sameWired = setters.Count == wired.Count; for (int i = 0; sameWired && i < wired.Count; i++) sameWired = setters[i] == wired[i];
        Program.Check(sameWired && Regex.Matches(s, @"\b(?:bool|void)\s+(?:PinTiles|DigEnded)\s*\(").Count == 2
                      && attach.Contains("AIBaseArea.OpenDigs = OpenDigsHook;") && leave.Contains("AIBaseArea.OpenDigs = null;"),
            $"BASEAREAGAME DugRuns wired (기지 넓히기 W2): only the base design sets AIBaseArea.OpenDigs / DugRuns — in its Enter, null again in its Drop (baseplan.off never enters: the hooks null, the edge lines as before) — and calls PinTiles / DigEnded ({string.Join(" | ", setters)})");
    }

    // S4 C6 (9.1 · 9.2 · 9.3): asking after an accepted judgement — the closing rules, the result line, the questions in the reading
    // member's name; all behind the switch (off: basearea.off)
    static void AskC6()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string apply = Body(s, "static void Apply(JudgeDo d)"), ask = Body(s, "static void Ask(AreaRecord rec, AreaMap m, AreaVerdict v, AreaRange range, AreaRecord prev, JudgeJob job, bool quiet = false)");
        string open = Body(s, "static void OpenAsks(AreaRecord rec, AreaMap m, List<AskPick> picks, AIAgent who)"), look = Body(s, "static void LookAsks(float now)");
        string frame = Body(s, "public static void Frame(bool hosted, World server)"), leave = Body(s, "static void Leave(string why)"), load = Body(s, "static bool EnsureLoaded(float now)");
        string cmd = Body(s, "public static void Command(World server, Entity player, string[] parts)"), read = Body(s, "static void StartRead(World server, JudgeJob job, long now)");
        int put = apply.IndexOf("_set.Put(rec);", StringComparison.Ordinal), ak = apply.IndexOf("if (v != null && !v.Local && On) Ask(rec, m, v, range, prev, d.Job, quiet);", StringComparison.Ordinal), sv = apply.IndexOf("Save(rec, m.Input);", StringComparison.Ordinal);
        int ex = ask.IndexOf("AIBaseAreaAsk.Expire(rec, UnixSec)", StringComparison.Ordinal), st = ask.IndexOf("AIBaseAreaAsk.Settle(rec, m, v, range, prev)", StringComparison.Ordinal), pk = ask.IndexOf("AIBaseAreaAsk.Pick(m, v, range, prev, rec.Asks, rec.Pins, UnixSec, hostAnswered)", StringComparison.Ordinal);   // bu02 결함 2: the host's answer handed on
        Program.Check(put > 0 && ak > put && sv > ak && ex >= 0 && st > ex && pk > st && ask.Contains("AIBaseAreaAsk.Fixed(closed, m, v)") && ask.Contains("OpenAsks(rec, m, picks, Speaker(job));")
                      && open.Contains("AIBaseAreaAsk.Open(rec, m, picks, who.Id, UnixSec)") && open.Contains("foreach (var line in AIBaseAreaAsk.Lines(opened, who.Name, rec.Member)) AIPlanner.SayFor(who, line);")
                      && read.Contains("_readJob = job; _readBy = reader;"),
            "BASEAREAGAME C6 ask (9.1 · 9.2): an accepted answer (not a stand-in), behind the switch (On), after the record is put — a day-old question closed, the open ones settled, the result said, then Pick (pins, the history) → Open in the reading member's name → its lines said as that member; then saved");
        int off = frame.IndexOf("if (!on && !_used) return;", StringComparison.Ordinal);
        Program.Check(frame.IndexOf("if (on) LookAsks(now);", StringComparison.Ordinal) > off && off > 0 && look.Contains("AIBaseAreaAsk.MemberGone(rec, a.By)") && look.Contains("!AIPlayerSpikeMod.IsJoined(who)") && look.Contains("AIBaseAreaAsk.Expire(rec, UnixSec)") && look.Contains("_askLookAt = now + 1f;")
                      && leave.Contains("AIBaseAreaAsk.Close(rec, AIBaseAreaAsk.StSessionEnd)") && leave.IndexOf("AIBaseAreaAsk.Close(", StringComparison.Ordinal) < leave.IndexOf("Save(null, null)", StringComparison.Ordinal)
                      && load.Contains("AIBaseAreaAsk.Close(r, AIBaseAreaAsk.StSessionEnd)") && Body(s, "public static void BaseMoved(int x, int y)").Contains("JudgeMoved(") && Body(s, "static void JudgeMoved(AreaRecord rec, int x, int y, bool first = false)").Contains("AIBaseAreaAsk.Close(rec, AIBaseAreaAsk.StMoved)"),
            "BASEAREAGAME C6 closing (9.3): resolved · answered · stale by the judgement (Settle), the base moved (T2), the member who asked gone and a day open (looked at once a second past the switch), the world left and a file left open (session_end)");
        Program.Check(cmd.Contains("case \"ask\":") && cmd.Contains("if (!On) { AIPlayerSpikeMod.Reply(\"[시험용] 묻기는 스위치가 켜져 있을 때만(basearea.off가 있으면 꺼짐)\"); return; }") && cmd.Contains("AIBaseAreaAsk.Close(rec, AIBaseAreaAsk.StStale)") && s.Contains("| ask [A,C] |"),
            "BASEAREAGAME C6 test command (11.3): /ai basearea ask [A,C] runs the asking rules now (the limits left out; zones given are asked), behind the switch (refused with basearea.off)");

        // Core: the result line after the answers (9.3 결과 알림)
        var m = AIBaseAreaMap.Build(BaseAreaTests.BusyMap());
        var zin = m.Zones.Find(z => z.index != m.BaseZone && z.Area >= 2); var zout = m.Zones.Find(z => z.index != m.BaseZone && z != zin && z.Area >= 2);
        if (zin == null || zout == null) { Program.Check(false, "BASEAREAGAME C6 Fixed: the busy map has two other zones"); return; }
        AreaAsk A(AreaZone z, string sh) => new AreaAsk { State = AIBaseAreaAsk.StResolved, Short = sh, No = "①", X0 = z.x0, Y0 = z.y0, X1 = z.x1, Y1 = z.y1, N = z.Area };
        var v = new AreaVerdict { Ok = true }; v.Base.Add(zin.id);
        var closed = new List<AreaAsk> { A(zin, "북쪽 밭 공간"), A(zout, "서쪽 화분 자리"), new AreaAsk { State = AIBaseAreaAsk.StStale, Short = "남쪽 굴" } };
        string fx = BaseAreaD1Tests.J(AIBaseAreaAsk.Fixed(closed, m, v));
        Program.Check(fx == "기지 범위를 고쳤어: 북쪽 밭 공간은 넣었어, 서쪽 화분 자리는 빼 두었어" && AIBaseAreaAsk.Fixed(new List<AreaAsk> { closed[2] }, m, v) == null && BaseAreaD1Tests.J(AIBaseAreaAsk.Fixed(new List<AreaAsk> { A(zin, "큰 방") }, m, new AreaVerdict { Ok = true })) == "기지 범위를 고쳤어: 큰 방은 빼 두었어",
            $"BASEAREAGAME C6 Fixed (9.3): the resolved questions said in one line (in → 넣었어, out → 빼 두었어, 은 / 는), the stale ones not ({fx})");
    }

    // S4 C6 (9.3, 재검수 N1 · N2): the host's @line — only a line to the member who asked, with a question of its own open; 'other'
    // goes on byte for byte; an answer or an ask-back marked when the upper LLM can take it, else handled by the mod and not handed on
    static void HostLineC6()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string hs = Body(s, "public static string HostSaid(World server, Entity player, AIAgent a, string text, bool all = false)");
        Program.Check(Regex.IsMatch(hs, @"^\s*public static string HostSaid\([^\n]*\)\s*\{\s*if \(!On \|\| all \|\| _set == null \|\| _world == null \|\| a == null\) return text;")
                      && hs.Contains("if (rec == null || !rec.Asks.Exists(q => q.Open && q.By == a.Id)) return text;") && hs.Contains("if (h.Kind == AskHeardKind.Other)") && hs.Contains("string mark = AIBaseAreaAsk.OtherMark(rec.Asks.FindAll(q => q.Open && q.By == a.Id), text);") && hs.Contains("return mark != null ? mark + \" \" + text : text;")
                      && hs.Contains("if (h.Kind == AskHeardKind.Unsure)") && hs.Contains("foreach (var line in AIBaseAreaAsk.WhichOne(h.Refs, a.Name)) AIPlanner.SayFor(a, line);") && hs.Contains("return AIBaseAreaAsk.Leftover(text, h.Refs) ? AIBaseAreaAsk.UnsureMark + \" \" + text : null;")
                      && hs.Contains("AIBaseAreaAsk.Heard(rec, a.Id, text, hx, hy, UnixSec)") && hs.Contains("AIPlanner.SayFor(a, AIBaseAreaAsk.Received(h, text, again));") && hs.Contains("_flow.Trigger(Kind, Main, p.x, p.y, JudgeWhy.HostAnswer, NowMs);")
                      && hs.Contains("bool again = h.Refs.Exists(AIBaseAreaAsk.CanRejudge);") && hs.Contains("if (again)") && hs.Contains("if (!upper) foreach (var q in h.Refs) foreach (var line in AIBaseAreaAsk.Explain(q)) AIPlanner.SayFor(a, line);")
                      && hs.Contains("return AIBaseAreaAsk.Pass(h, text, upper);") && hs.Contains("bool upper = AIPlanner.UpperUsable();"),
            "BASEAREAGAME C6 HostSaid (9.3): nothing with the switch off (basearea.off), for @모두, or with no open question of this member (the text itself); other → the text itself; an answer → the note, 'received' said by the mod, judged again (two a question); an ask-back → the place told by the mod only when the upper LLM cannot");
        string chat = Src("AIPlayerSpikeMod.Chat.cs");
        int hl = chat.IndexOf("string said = text;", StringComparison.Ordinal), hc = chat.IndexOf("said = AIBaseArea.HostSaid(server, _serverPlayer, a, text, all);", StringComparison.Ordinal), nul = chat.IndexOf("if (said == null) continue;", StringComparison.Ordinal), os = chat.IndexOf("AIPlanner.OnHostSaid(server, _serverPlayer, said, hostLine.Seq, ", StringComparison.Ordinal);
        int heard = chat.IndexOf("AIExperience.ChatHeard(host, text,", StringComparison.Ordinal);
        string pl = Src("AIPlanner.cs");
        Program.Check(heard > 0 && hl > heard && hc > hl && nul > hc && os > nul && Regex.Matches(chat, @"AIPlanner\.OnHostSaid\(").Count == 1 && Regex.Matches(NoComments(chat), @"AIBaseArea\.").Count == 1
                      && pl.Contains("public static bool UpperUsable() => !AITestControl.UpperOff && !(S._down != null && Time.realtimeSinceStartup < _retryAt);")
                      && pl.Contains("public static void SayFor(AIAgent a, string text)") && pl.Contains("using (AIAgent.Enter(a)) Say(text);"),
            "BASEAREAGAME C6 wiring (9.3): TryHandleMention hands the member's line to HostSaid right before OnHostSaid (after the chat and the memory have the original), hands on what it gives back, skips the member on null; UpperUsable = not /ai upper off and not down before the retry (OnHostSaid's two cases); SayFor = that member's say");

        // Core: what goes on to the upper LLM
        var q1 = new AreaAsk { No = "①", Place = "코어에서 북쪽으로 25칸쯤, 밭 10칸 있는 작은 공간", More = "큰 밭과 벽 하나 사이", Short = "밭 공간", State = AIBaseAreaAsk.StOpen, By = "claude" };
        q1.Cue.Add("밭 공간");
        var q2 = new AreaAsk { No = "②", Place = "코어에서 서쪽으로 40칸쯤, 화분 하나 있는 작은 굴", Short = "화분 굴", State = AIBaseAreaAsk.StOpen, By = "claude" };
        var opened = new List<AreaAsk> { q1, q2 };
        string t1 = "@Claude 기지로 와", t2 = "@Claude 1번 빼", t3 = "@Claude ①이 어디야?";
        var h1 = AIBaseAreaAsk.Classify(t1, opened); var h2 = AIBaseAreaAsk.Classify(t2, opened); var h3 = AIBaseAreaAsk.Classify(t3, opened);
        string p1 = AIBaseAreaAsk.Pass(h1, t1, true), p1d = AIBaseAreaAsk.Pass(h1, t1, false), p2 = AIBaseAreaAsk.Pass(h2, t2, true), p3 = AIBaseAreaAsk.Pass(h3, t3, true);
        Program.Check(h1.Kind == AskHeardKind.Other && ReferenceEquals(p1, t1) && ReferenceEquals(p1d, t1)
                      && h2.Kind == AskHeardKind.Answer && p2 == AIBaseAreaAsk.AnswerMark + " " + t2 && AIBaseAreaAsk.Pass(h2, t2, false) == null
                      && h3.Kind == AskHeardKind.AskBack && p3 == "[기지 범위 질문을 되물음 — 그 장소를 설명해 줘: ① 코어에서 북쪽으로 25칸쯤, 밭 10칸 있는 작은 공간 · 큰 밭과 벽 하나 사이] " + t3 && AIBaseAreaAsk.Pass(h3, t3, false) == null,
            $"BASEAREAGAME C6 Pass (9.3): 'other' is the same string whatever the upper LLM (byte for byte); an answer / an ask-back marked when it can take it, null (the mod handled it) when it cannot ({p3})");
        // the mod's own lines fit the 80-char say (설계 22장)
        var lines = AIBaseAreaAsk.Lines(opened, "Claude"); lines.Add(AIBaseAreaAsk.Received(h2, t2)); lines.AddRange(AIBaseAreaAsk.Explain(q1));
        Program.Check(lines.TrueForAll(l => l.Length <= AIBaseAreaAsk.LineChars) && lines.Count >= 4 && lines.Contains("①은 빼라는 말 받았어. 기지 범위 다시 정할게"),
            $"BASEAREAGAME C6 lines (9.2, 설계 22장): the questions, 'received' and the place told again are each 80 chars at most (AIBaseAreaAsk.LineChars) — {string.Join(" | ", lines)}");
    }

    // C6 검수 M1 (HEAD 결정): an answer with another order in the same line keeps that order — the mark says to follow it, and with the
    // upper LLM down the line goes on (OnHostSaid keeps it) instead of being dropped; 낮음 1: no rejudge left → not "다시 정할게"
    static void AnswerOrderC6()
    {
        var q1 = new AreaAsk { No = "①", Place = "코어에서 북쪽으로 25칸쯤, 밭 10칸 있는 작은 공간", Short = "밭 공간", State = AIBaseAreaAsk.StOpen, By = "claude" }; q1.Cue.Add("밭 공간");
        var q2 = new AreaAsk { No = "②", Place = "코어에서 서쪽으로 40칸쯤, 화분 하나 있는 작은 굴", Short = "화분 굴", State = AIBaseAreaAsk.StOpen, By = "claude" };
        var open = new List<AreaAsk> { q1, q2 };
        string mixed = "@Claude 1번 빼고 상자 정리해 줘", mixed2 = "@Claude 1번은 넣어, 그리고 기지로 와";
        var hm = AIBaseAreaAsk.Classify(mixed, open); var hm2 = AIBaseAreaAsk.Classify(mixed2, open);
        string up = AIBaseAreaAsk.Pass(hm, mixed, true), down = AIBaseAreaAsk.Pass(hm, mixed, false), down2 = AIBaseAreaAsk.Pass(hm2, mixed2, false);
        Program.Check(hm.Kind == AskHeardKind.Answer && up == AIBaseAreaAsk.AnswerMark + " " + mixed && down == up && hm2.Kind == AskHeardKind.Answer && down2 == AIBaseAreaAsk.AnswerMark + " " + mixed2
                      && AIBaseAreaAsk.AnswerMark.Contains("답 부분은 모드가 처리함") && AIBaseAreaAsk.AnswerMark.Contains("다른 지시가 있으면 그것만 따를 것") && !AIBaseAreaAsk.AnswerMark.Contains("따로 할 일 없음"),
            $"BASEAREAGAME C6 검수 M1: '1번 빼고 상자 정리해 줘' is an answer that goes on marked whatever the upper LLM (the mark: only the answer part is the mod's, follow the other order) — {down}");
        var bare = new[] { "@Claude 1번 빼", "@Claude ①은 넣고 ②는 빼", "@Claude 1번 2번 다 넣어", "@Claude 밭 공간은 기지야", "@Claude 1번 빼 줘", "@Claude 1번 필요 없어", "@Claude 1번이랑 2번 기지 맞아", "@Claude 둘 다 기지 아니야" };
        var more = new[] { mixed, mixed2, "@Claude 1번 넣고 나무 좀 캐 줘", "@Claude 2번 빼, 밥 먹어" };
        var bad = new List<string>();
        foreach (var t in bare) if (AIBaseAreaAsk.Leftover(t, open)) bad.Add("left:" + t);
        foreach (var t in more) if (!AIBaseAreaAsk.Leftover(t, open)) bad.Add("none:" + t);
        var h1 = AIBaseAreaAsk.Classify("@Claude 1번 빼", open);
        Program.Check(bad.Count == 0 && AIBaseAreaAsk.Pass(h1, "@Claude 1번 빼", false) == null,
            $"BASEAREAGAME C6 검수 M1: Leftover — a bare answer has nothing left (the mod's alone: not handed on when the upper LLM cannot), an answer with an order has ({string.Join(" | ", bad)})");
        string r1 = AIBaseAreaAsk.Received(h1, "@Claude 1번 빼"), r0 = AIBaseAreaAsk.Received(h1, "@Claude 1번 빼", false);
        Program.Check(r1.EndsWith("다시 정할게", StringComparison.Ordinal) && !r0.Contains("다시 정할게") && r0.StartsWith("①은 빼라는 말 받았어.", StringComparison.Ordinal) && r0.Length <= AIBaseAreaAsk.LineChars,
            $"BASEAREAGAME C6 검수 낮음 1: no rejudge left for the question → 'received' does not say it is judged again ({r0})");
    }

    // S4 C7 (10장 · 6.9): the 10-minute watch and the wider window — behind the switch (On), a record of the base point now, no
    // judgement going on, the window held, the judgement's read; Changed with the open dig jobs; T3 on Rejudge; a · d′ told
    static void WatchC7()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string frame = Body(s, "public static void Frame(bool hosted, World server)"), w = Body(s, "static void Watch(World server)"), cmp = Body(s, "static void WatchCompare(AreaMap m)");
        string wl = Body(s, "static void WiderLook(AreaRecord rec, bool digEnded)"), ended = Body(s, "public static void DigEnded(string baseId, string by)"), pin = Body(s, "static bool Pin(AreaRecord rec, IList<(int y, int x0, int x1)> runs, string by, string how)");
        int off = frame.IndexOf("if (!on && !_used) return;", StringComparison.Ordinal), wa = frame.IndexOf("if (on) { try { Watch(server); }", StringComparison.Ordinal);
        int wd = w.IndexOf("WiderLook(rec, false);", StringComparison.Ordinal), busy = w.IndexOf("if (_flow.Active != null || _flow.InFlight != null || _build != null || AIBaseAreaRead.Busy) { WatchNext(", StringComparison.Ordinal);
        int hold = w.IndexOf("_watchHold.Note(", StringComparison.Ordinal), rd = w.IndexOf("AIBaseAreaRead.Read(server, player, reader, JoinedDoors(), Main, rec.X, rec.Y, r, (a, rj) => WatchRead(gen, a), out why, mask: true)", StringComparison.Ordinal);
        Program.Check(off > 0 && wa > off && wd > 0 && busy > wd && hold > busy && rd > hold && w.Contains("int r = AIBaseAreaWatch.WatchR(rec);") && w.Contains("LoadRing.Start") && w.Contains("AILoadArea.DiskAllIn(cs, rec.X, rec.Y, AIBaseAreaMap.DiskR, LoadRing.Immediate)")
                      && w.Contains("var rec = Live(Main);") && w.Contains("if (rec == null) { WatchNext(null); return; }") && Body(s, "static void WatchNext(string why)").Contains("AIBaseAreaWatch.WatchEverySec * 1000L")
                      && Body(s, "static void WatchRead(int gen, AreaInput a)").Contains("if (gen != _watchGen || _watchState != 2) return;") && Body(s, "static void WatchRead(int gen, AreaInput a)").Contains("Task.Run(() => AIBaseAreaMap.Build(a, ver))"),
            "BASEAREAGAME C7 watch (10장): past the switch, every 10 min, a record of the base point now — the wider window looked at each round; a judgement or a read going on: the next round; the window ReadR(rec) held (기지범위 v2: Start, then the disk in the Immediate circles after 60 s; the load hold); the judgement's read (masked); the map on a worker thread; a read of a dropped round ignored");
        Program.Check(cmp.Contains("AIBaseAreaWatch.Changed(rec, m, prev, OpenDigRuns(Main))") && cmp.Contains("rec.X == m.Input.baseX && rec.Y == m.Input.baseY && _objects.TryGetValue(Main, out var o) && o.r == m.Input.Radius && o.unl == m.Input.unloaded ? o.n : -1")
                      && cmp.Contains("if (w.Passed) return;") && cmp.Contains("_flow.Trigger(Kind, Main, rec.X, rec.Y, JudgeWhy.Changed, NowMs);") && cmp.IndexOf("if (w.Rejudge)", StringComparison.Ordinal) > cmp.IndexOf("_wallNote", StringComparison.Ordinal)
                      && cmp.Contains("w.Cases.Contains(\"a\")") && cmp.Contains("w.Cases.Contains(\"d'\")"),
            "BASEAREAGAME C7 compare (10장): Changed with the saved map's objects of the same point and the open dig jobs' tiles (C5b OpenDigRuns); passed → nothing; a · d′ told in the report's line; Rejudge → T3 (JudgeWhy.Changed, from 20: 기지범위 v2)");
        Program.Check(wl.Contains("AIBaseAreaWatch.Wider(rec, st, digEnded, UnixSec, out string why)") && wl.Contains("_flow.Trigger(Kind, rec.Id, rec.X, rec.Y, JudgeWhy.Changed, NowMs, r)")
                      && wl.Contains("if (tr != JudgeTrig.Limited && tr != JudgeTrig.Refused) AIBaseAreaWatch.Done(st, r);") && wl.Contains("rec.Warnings.Add(why)")
                      && ended.Contains("WiderLook(Live(baseId ?? Main), true);") && ended.IndexOf("WiderLook(", StringComparison.Ordinal) > ended.IndexOf("if (!On || _world == null) return;", StringComparison.Ordinal) && pin.Contains("WiderLook(rec, false);"),
            "BASEAREAGAME C7 wider (6.9): Wider each watch round, after dug tiles, and with digEnded in DigEnded (behind the switch); a step taken (not Limited / Refused) is Done; the 128 warning kept on the record");
        Program.Check(Regex.IsMatch(Src("AIBaseArea.cs"), @"~11 ms in one frame") && Body(s, "static void Leave(string why)").Contains("WatchReset();") && Body(s, "static void Enter(string w)").Contains("WatchReset();"),
            "BASEAREAGAME C7 cost (설계 22장): the object pass's ~11 ms frame is noted where the watch reads (not split); the watch state goes with the world");
    }

    // S4 C7 (11.1): the report's area · area_ask — "" with the switch off (basearea.off) or without a record (the report byte for byte as before)
    static void ReportC7()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string rp = Body(s, "public static BaseAreaFact ReportFact()");
        string gat = Src("AIReportGather.cs"), stockCore = Src("Core/AIReportStock.cs"), facts = Src("AIBase.Facts.cs");
        Program.Check(Regex.IsMatch(rp, @"^\s*public static BaseAreaFact ReportFact\(\)\s*\{\s*if \(!On \|\| _set == null \|\| _world == null \|\| _world != AIPlayerSpikeMod.WorldId\) return null;") && rp.Contains("return rec == null ? null :")
                      && gat.Contains("F.BaseArea = AIBaseArea.ReportFact();") && Regex.Matches(gat, @"AIBaseArea\.ReportFact\(").Count == 1
                      && facts.Contains("Area = f.BaseArea,") && stockCore.Contains("{outPart}{AIBaseAreaReport.FieldsOf(b.Area, esc)}{prefPart}}}"),
            "BASEAREAGAME C7 report (11.1): the area fields go inside base, after outposts; with the switch off (basearea.off) or without a record of the base point ReportFact is null and FieldsOf gives \"\" (the report's bytes as before)");
        var rec = new AreaRecord { Source = "llm", Member = "claude", Unix = 1000 };
        rec.ZonesChosen.AddRange(new[] { "A", "B" }); rec.SetInside(new[] { (0, 0), (1, 0), (2, 0) });
        string a0 = AIBaseAreaReport.Area(rec, 1000 + 2 * 3600 + 5, null);
        rec.Pins.PinZone(new[] { (5, 5) }, true, "호스트", 1); rec.Pins.PinTiles(new List<(int y, int x0, int x1)> { (0, 3, 4) }, "dig:d1", 1);
        var q = new AreaAsk { No = "①", Place = "코어에서 북쪽으로 25칸쯤, 밭 10칸 있는 \"작은\" 공간", More = "큰 밭 옆", Short = "북쪽 밭 공간", State = AIBaseAreaAsk.StOpen, X0 = 6, Y0 = 21, X1 = 12, Y1 = 25, N = 30 };
        var wq = new AreaAsk { No = "②", Short = "동쪽 큰 굴", Why = "wide", N = 1323, State = AIBaseAreaAsk.StOpen };
        rec.Asks.Add(q); rec.Asks.Add(wq); rec.Asks.Add(new AreaAsk { No = "③", Short = "닫힌 곳", State = AIBaseAreaAsk.StResolved });
        string a1 = AIBaseAreaReport.Area(rec, 1000 + 600, "기지 벽 3칸 열려 있음");
        string f = AIBaseAreaReport.Fields(rec, 1600, null, t => t.Replace("\"", "\\\""));
        var fb = new AreaRecord { Source = "fallback", Why = "나쁜 답 두 번" }; fb.ZonesChosen.Add("A");
        Program.Check(a0 == "본 기지 범위: 구역 2개 3칸, 2시간 전 claude 판단"
                      && a1 == "본 기지 범위: 구역 2개 3칸, 10분 전 claude 판단 · 호스트 고정 1곳 · 캐서 넓힌 칸 2 · 넓은 구역 포함(1323칸, 호스트 답 없음) · 호스트에게 물음: ① 북쪽 밭 공간, ② 동쪽 큰 굴(답 기다림 — 답은 모드가 번호로 읽음, 네 말로는 범위가 그대로임 — 범위를 다시 보라는 말이면 base area_redo) · 기지 벽 3칸 열려 있음"
                      && f.StartsWith(",\"area\":\"본 기지 범위:", StringComparison.Ordinal) && f.Contains(",\"area_ask\":[{\"no\":\"①\",\"place\":\"코어에서 북쪽으로 25칸쯤, 밭 10칸 있는 \\\"작은\\\" 공간\",\"more\":\"큰 밭 옆\",\"box\":\"x6~12 y21~25\"},{\"no\":\"②\"")
                      && f.EndsWith("\"}]", StringComparison.Ordinal) && !f.Contains("area_ask_how") && !f.Contains("③")
                      && AIBaseAreaReport.Area(fb, 0, null) == "본 기지 범위: 임시 범위(LLM 판단 못 함: 나쁜 답 두 번), 구역 1개 0칸" && AIBaseAreaReport.Fields(null, 0, null, t => t) == ""
                      && !AIBaseAreaReport.Fields(new AreaRecord(), 0, null, t => t).Contains("area_ask"),
            $"BASEAREAGAME C7 report (11.1): the area line (how decided, zones · tiles, pins, dug tiles, a wide zone not answered, the open questions, the watch's wall) and area_ask (open questions: no · place · more · box, escaped; how to use it is in the brief) — {a1}");
    }

    // S4 C7 (11.3): '/ai base 범위 [다시 | 여기 넣기 | 여기 빼기]' — only with the switch on (off — basearea.off: the list, as before)
    static void HostCommandC7()
    {
        string s = NoComments(Src("AIBaseArea.cs")), ab = NoComments(Src("AIBase.cs"));
        string hc = Body(s, "public static void HostCommand(World server, Entity player, string[] parts)"), cmd = Body(ab, "public static void Command(World server, Entity player, string[] parts)");
        int br = cmd.IndexOf("if (a == \"범위\" && AIBaseArea.On) { AIBaseArea.HostCommand(server, player, parts); return; }", StringComparison.Ordinal);
        Program.Check(br > 0 && br < cmd.IndexOf("bool outpost", StringComparison.Ordinal) && Src("AIBase.cs").Contains("public const string CommandHelp = \"/ai base 여기|해제 · /ai base 전초기지 여기|해제 · /ai base 목록\";")
                      && hc.Contains("Redo(\"host\", null, null)") && Body(s, "public static BaseAreaReply Redo(string by, HostOrder from, string note)").Contains("JudgeWhy.HostAgain") && hc.Contains("rec.Pins.PinZone(z.tiles, add, \"호스트\", UnixSec)") && hc.Contains("_flow.Bump(Kind.Name, Main, add ? \"host pin add\" : \"host pin drop\");")
                      && hc.Contains("AIBaseAreaRules.WithPins(m, baseRange, rec.Pins, warnings, DugCodes(rec.Pins, m))") && hc.Contains("rec.Disk ? AIBaseAreaRules.Disk(rec.X, rec.Y, AIBaseAreaMap.DiskR, rec.Source, m.Input.At) : AIBaseAreaRules.Range(m, rec.ZonesChosen, rec.Source)") && hc.Contains("rec.SetRange(range);") && hc.Contains("var z = m.ZoneAt(h.x, h.y);")
                      && hc.Contains("AIBaseAreaAsk.AddNote(rec,") && hc.Contains("_ranges[Main] = rec.ToRange(); Rev++;") && hc.Contains("Save(null, null);")
                      // C7 검수 L2: a wide zone added — refused before PinZone and Bump (the generation not up); the core room's drop refused before them too
                      && !hc.Contains("z.index == m.BaseZone") && hc.IndexOf("if (add && z.Wide) {", StringComparison.Ordinal) > 0
                      && hc.IndexOf("if (add && z.Wide) {", StringComparison.Ordinal) < hc.IndexOf("rec.Pins.PinZone(", StringComparison.Ordinal) && hc.IndexOf("rec.Pins.PinZone(", StringComparison.Ordinal) < hc.IndexOf("_flow.Bump(", StringComparison.Ordinal)
                      && hc.IndexOf("if (!add && z == AIBaseAreaMap.AlwaysBase(m)) {", StringComparison.Ordinal) > 0 && hc.IndexOf("if (!add && z == AIBaseAreaMap.AlwaysBase(m)) {", StringComparison.Ordinal) < hc.IndexOf("rec.Pins.PinZone(", StringComparison.Ordinal),
            "BASEAREAGAME C7 host command (11.3): '/ai base 범위' only with the switch on, before the base list (the list and its help as before with basearea.off); 다시 = T4 b (Redo: HostAgain); 여기 넣기|빼기 = the saved map's zone under the host into pins (a record with no zone: over the disk), the generation up, the pins laid again, a note, saved; a wide zone added is refused first (C7 검수 L2); the core room is refused, other zones dropped");
    }

    static void StoreText()
    {
        var files = new Dictionary<string, string>();
        var io = new AIBaseAreaFiles { Exists = files.ContainsKey, Read = f => files[f], Write = (f, t) => files[f] = t, Replace = (tmp, f) => { files[f] = files[tmp]; files.Remove(tmp); }, Move = (a, b) => { files[b] = files[a]; files.Remove(a); } };
        var set = new AIBaseAreaSet(); set.Bases.Add(new AreaRecord { Id = "base" });
        string text = set.Write();
        bool a = AIBaseAreaStore.SaveText("p.json", text, io), b = AIBaseAreaStore.SaveText("p.json", text + " ", io), c = AIBaseAreaStore.Save("q.json", set, io);
        Program.Check(a && b && c && files["p.json"] == text + " " && files["q.json"] == text && !files.ContainsKey("p.json.tmp"),
            "BASEAREAGAME store (8.1): SaveText writes the text given through path.tmp (Move, then Replace); Save is SaveText of set.Write()");
    }

    // 기지범위 S4 해자 (사용자 결정 2026-11-15: "기지로 침"): Covers takes the moat (Core AIBaseAreaRules.Moat on the range and its judged
    // map, the host's drop kept out); counted again only when Rev, the range or the map changed (Frame: once a change, past the switch);
    // not saved (base-areas.json, the record) and not in the judge's map text or prompt
    static void Moat()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        string frame = Body(s, "public static void Frame(bool hosted, World server)"), of = Body(s, "static AreaMoat MoatOf(AreaRecord rec, AreaRange r)");
        int off = frame.IndexOf("if (!on && !_used) return;", StringComparison.Ordinal), map = frame.IndexOf("PumpSave(); PumpMapLoad();", StringComparison.Ordinal);
        int count = frame.IndexOf("if (_moatRev != Rev || _moatMaps != _maps.Count) { _moatRev = Rev; _moatMaps = _maps.Count; Moats(); }", StringComparison.Ordinal);
        Program.Check(s.Contains("public static bool? Covers(string baseId, int x, int y) { var r = Range(baseId); return r == null ? (bool?)null : AIBaseAreaRules.Covers(r, MoatOf(Live(baseId), r), x, y); }")
                      && of.Contains("if (_moats.TryGetValue(rec.Id, out var c) && c.rev == Rev && c.r == r && c.m == m) return c.moat;")
                      && of.Contains("var moat = AIBaseAreaRules.Moat(r, m?.Input, AIBaseAreaRules.Dropped(m, rec.Pins));") && of.Contains("_moats[rec.Id] = (Rev, r, m, moat);")
                      && Regex.Matches(s, @"AIBaseAreaRules\.Moat\(").Count == 1 && off > 0 && map > off && count > map,
            "BASEAREAGAME moat: Covers is inside, edge or moat; the moat is counted from the range and its judged map (the host's drop kept out) once Rev, the range or the map changes — Frame after the map load, past the switch (off: nothing)");
        int clears = Regex.Matches(s, @"_moats\.Clear\(\); _moatRev = -1; _moatMaps = -1;").Count;
        string rules = NoComments(Src(Path.Combine("Core", "AIBaseAreaRules.cs"))), mapSrc = NoComments(Src(Path.Combine("Core", "AIBaseAreaMap.cs")));
        string write = Body(rules, "public string Write()"), rec = Body(rules, "public sealed class AreaRecord"), record = Body(rules, "public static AreaRecord Record(AreaMap m, AreaRange r, AreaVerdict v, string member, string model, long unix)");
        var odd = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f);
            if (name != "AIBaseArea.cs" && name != "AIBaseAreaRules.cs" && Regex.IsMatch(NoComments(File.ReadAllText(f)), @"\bAIBaseAreaRules\s*\.\s*Moat\b|\bAreaMoat\b")) odd.Add(name);
        }
        Program.Check(clears == 2 && s.Contains("_moats.Remove(Main);") && s.Contains("_maps.Clear(); _objects.Clear(); _moats.Clear();")
                      && write.Length > 0 && rec.Length > 0 && record.Length > 0 && write.IndexOf("moat", StringComparison.OrdinalIgnoreCase) < 0 && rec.IndexOf("moat", StringComparison.OrdinalIgnoreCase) < 0
                      && record.IndexOf("moat", StringComparison.OrdinalIgnoreCase) < 0 && mapSrc.IndexOf("moat", StringComparison.OrdinalIgnoreCase) < 0 && odd.Count == 0,
            $"BASEAREAGAME moat: forgotten with the world (enter, leave, clear, reload); not in base-areas.json (Write, AreaRecord, Record) nor the judge's map text or prompt (AIBaseAreaMap); read only in AIBaseArea — {string.Join(" | ", odd)}");
        // 검수 review-s4-moat L3: no judged map — the log says why (file gone, another hash: none until the next judgement) or 'not made
        // again yet'; the reason kept per base from the map load, dropped when the map comes, forgotten with the world
        Program.Check(of.Contains("MoatNoMap(rec.Id)") && Regex.IsMatch(s, @"_mapWhy\[t\.Result\.id\] = t\.Result\.why; Log\(\$""zones of \{t\.Result\.id\} not made again: \{t\.Result\.why\}""\);\s*if \(Range\(t\.Result\.id\) != null && !_maps\.ContainsKey\(t\.Result\.id\)\) Log\(\$""moat \{t\.Result\.id\}: 0 tile\(s\)\{MoatNoMap\(t\.Result\.id\)\}") && s.Contains("_mapWhy.Remove(t.Result.id);")
                      && s.Split(new[] { "_mapWhy.Clear();" }, StringSplitOptions.None).Length == 3 && s.Contains("static string MoatNoMap(string id) => _mapWhy.TryGetValue(id, out var why) ?") && s.Contains("no moat until the next judgement"),
            "BASEAREAGAME moat log (L3, review-t1low M1): no judged map — why it is missing and 'none until the next judgement' (a line at once when the map load fails: the moat was counted before it ended), or 'not made again yet' while it is built");
    }

    // 이동 dev-43 CoversAny · Known — gone (기지범위-판정-통일 2026-11-26: no caller; a tile in a base is the shared judgement). Kept: the Core
    // rule (Covers) on a real moat, and Range() giving no range for another base point's record
    static void CoversAnyApi()
    {
        string s = NoComments(Src("AIBaseArea.cs"));
        Program.Check(!s.Contains("public static bool CoversAny(") && !s.Contains("public static bool Known()") && !s.Contains("CoverTest()")
                      && Body(s, "public static AreaRange Range(string baseId)").Contains("if (rec.Id == Main && (rec.X != p.x || rec.Y != p.y)) return null;"),
            "BASEAREAGAME CoversAny · Known · CoverTest gone (기지범위-판정-통일); Range: another base point's record gives no range");
        // the Core rule (Covers, the one tile test): two ranges — a tile of either one's inside, edge or moat; none of them: false
        var a = AreaInput.Blank("t-world", 0, 0, 20, '.');
        for (int x = -5; x <= 5; x++) { a.Set(x, -5, 'B'); a.Set(x, 5, 'B'); a.Set(-5, x, 'B'); a.Set(5, x, 'B'); }
        for (int x = -7; x <= 7; x++) for (int y = -7; y <= 7; y++) if (Math.Max(Math.Abs(x), Math.Abs(y)) >= 6) a.Set(x, y, '~');
        var m = AIBaseAreaMap.Build(a);
        var main = AIBaseAreaRules.Range(m, new[] { m.Base.id }); var moat = AIBaseAreaRules.Moat(main, a);
        var other = new AreaRange(); other.Inside.Add((15, 15));
        var bases = new List<(AreaRange r, AreaMoat moat)> { (main, moat), (other, null) };
        bool Any(int x, int y) { foreach (var b in bases) if (AIBaseAreaRules.Covers(b.r, b.moat, x, y)) return true; return false; }
        Program.Check(Any(0, 0) && Any(5, 0) && Any(7, 0) && Any(15, 15) && !Any(8, 0) && !Any(14, 15) && !AIBaseAreaRules.Covers(null, null, 0, 0),
            "BASEAREAGAME Covers rule on a real moat (Core AIBaseAreaRules.Covers over two ranges): the main's inside, edge and moat, the other's inside; elsewhere false");
    }
}
