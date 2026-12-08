// BASEPLAN: 기지 설계 ①단계 B1 (design.md 2026-11-15-기지설계-1단계 2.1 · 2.2 · 6A.6 · 6A.7, 9장 B1 줄; Core/AIBasePlanData.cs):
// base-plan.json v1 — the round trip, an old file (fewer fields), a newer file (unknown fields kept; a newer "v" never written
// over), one field / element out of shape dropped alone, the store (.bad, path.tmp, IO failure), OpenDigs = 'doing' only.
// Nothing in the mod calls these yet (B8); the checks read the Core only.
using System;
using System.Collections.Generic;

public static class BasePlanTests
{
    public static void Run() { RoundTrip(); KeepUserWalls(); OldFile(); FutureFields(); FutureVersion(); BrokenField(); Store(); OpenDigs(); NotWired(); MoveFields(); P7Fields(); }

    // every field set
    internal static BasePlanRecord Full()
    {
        var r = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0, Gen = 3, Source = "llm", By = "claude", Unix = 1794700000, PromptRev = 1, InputFile = "base-plan-input-base.json", MapHash = "0123456789abcdef", AreaRev = 2, AreaSource = "llm" };
        var z = new BasePlanZone { Id = "craft", Kind = "craft", Note = "작업대 옆" }; z.Rects.Add((-6, 3, 1, 6)); r.Zones.Add(z);
        z = new BasePlanZone { Id = "store", Kind = "store" }; z.Rects.Add((3, 3, 6, 5)); r.Zones.Add(z);
        z = new BasePlanZone { Id = "farm1", Kind = "farm" }; z.Rects.Add((-8, -9, -2, -5)); r.Zones.Add(z);
        z = new BasePlanZone { Id = "path1", Kind = "path" }; z.Rects.Add((-7, 2, 7, 2)); z.Rects.Add((0, -4, 0, 1)); r.Zones.Add(z);
        r.Slots.Add(new BasePlanSlot { Id = "s1", Zone = "craft", Item = "Workbench", X = -6, Y = 4, W = 2, H = 2, By = "llm", State = BasePlanSlot.Placed, Seen = "Workbench", PlacedBy = "Gemini", Unix = 1794700100 });
        r.Slots.Add(new BasePlanSlot { Id = "s2", Zone = "craft", Item = "station", X = -3, Y = 4, W = 2, H = 2, By = "code", State = BasePlanSlot.Free });
        var f = new BasePlanFarm { Unix = 1794700200, By = "claude", PromptRev = 1, InputHash = "feed", Total = 12, Why = "체력" };
        var c = new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 12, Why = "체력 회복" }; c.Ground.Add("DugUpGround"); f.Crops.Add(c);
        f.KeepSeeds.Add("BombPepperSeed");
        var p = new BasePlanPatch { Seed = "HeartBerrySeed" }; p.Runs.Add((-9, -8, -3)); f.Patches.Add(p);
        r.Farm = f;
        r.Signals.Add(new BasePlanSignal { Key = "farm_room", N = 6, Unix = 1794700300, Tries = 1, Stuck = false });
        r.Signals.Add(new BasePlanSignal { Key = "station2x2", N = 1, Unix = 1794700301, Tries = 2, Stuck = true });
        var d = new BasePlanDig { Id = "d1", For = "farm1", Gen = 4, Unix = 1794700400, State = BasePlanDig.Doing, LastDugUnix = 1794700500 };
        d.Todo.Add((-9, -12, -9)); d.Dug.Add((-9, -11, -11)); d.Skip.Add(new BasePlanSkip { X = -13, Y = -9, Why = "도구 부족: 추정 피해 22 ≤ 감소 30" }); d.ByMember["Gemini"] = 2; d.ByMember["Claude"] = 1;
        r.Digs.Add(d);
        r.Grounds.Add(new BasePlanGround { X = -8, Y = -9, Was = "Stone", Now = "Dirt", State = BasePlanGround.Done, By = "Claude", Unix = 1794700600 });
        r.HasWallsSeen = true; r.WallsSeenUnix = 1794700700; r.WallsSeenHash = "beef";
        r.Warnings.Add("상자 구역 일부가 20칸 밖 — 자름");
        return r;
    }

    static AIBasePlanSet Read(string text, List<string> w = null)
    {
        var res = AIBasePlanSet.TryRead(text, out var s, w);
        return res == AIBasePlanSet.ReadResult.Ok ? s : null;
    }

    static void RoundTrip()
    {
        var s = new AIBasePlanSet(); s.Put(Full());
        string t1 = s.Write();
        var w = new List<string>();
        var back = Read(t1, w);
        string t2 = back?.Write();
        Program.Check(back != null && t1 == t2 && w.Count == 0, "BASEPLAN round trip: every field written, read back, written again byte for byte (no warnings)");
        var r = back?.Find("base");
        Program.Check(r != null && r.AtPoint(0, 0) && !r.AtPoint(1, 0) && !r.AtPoint(0, -1)
            && new BasePlanRecord { BaseX = -16, BaseY = 7 }.AtPoint(-16, 7),
            "A design belongs to exactly its saved world tile, including negative coordinates");
        Program.Check(r != null && r.Zones.Count == 4 && r.Zone("path1").Rects.Count == 2 && r.Slots[0].PlacedBy == "Gemini" && r.Farm.Crops[0].Ground[0] == "DugUpGround"
                      && r.Farm.Patches[0].Runs[0] == (-9, -8, -3) && r.Signal("station2x2").Stuck && r.Signal("farm_room").Tries == 1 && r.Dig("d1").State == "doing"
                      && r.Dig("d1").ByMember["Gemini"] == 2 && r.Grounds[0].State == "done" && r.WallsSeenHash == "beef" && r.Zone("craft").Contains(-6, 3) && !r.Zone("craft").Contains(2, 3),
            "BASEPLAN round trip: the values (zones, slots, farm_plan crops·ground·patches, signals tries·stuck, digs state·by_member, grounds, walls_seen)");
        Program.Check(t1.Contains("\"farm_plan\":{") && t1.Contains("\"state\":\"doing\"") && t1.Contains("\"todo\":[[-9,-12,-9]]") && t1.Contains("\"walls_seen\":{\"unix\":1794700700"),
            "BASEPLAN round trip: the file shape of design 2.2 (digs runs [y,x0,x1], walls_seen)");
    }

    // B7 (사용자 결정, digs 항목의 user_walls): a dig job's keep_user_walls runs — written only when some (an old file and a job with
    // none are written as before), read back; a broken one drops that job alone
    static void KeepUserWalls()
    {
        var s = new AIBasePlanSet(); var r = Full(); s.Put(r);
        string none = s.Write();
        r.Dig("d1").KeepUserWalls.Add((-9, -12, -10));
        string some = s.Write();
        var back = Read(some);
        var w = new List<string>();
        var bad = Read(some.Replace("\"keep_user_walls\":[[-9,-12,-10]]", "\"keep_user_walls\":[[-9,-10]]"), w);
        Program.Check(!none.Contains("keep_user_walls") && some.Contains("\"keep_user_walls\":[[-9,-12,-10]]") && back?.Find("base")?.Dig("d1")?.KeepUserWalls.Count == 1 && back.Write() == some
                      && bad?.Find("base")?.Dig("d1") == null && w.Exists(x => x.Contains("digs 한 칸이 틀림")),
            "BASEPLAN digs keep_user_walls (B7): written only when set, read back byte for byte; out of shape → that job dropped alone");
    }

    static void OldFile()
    {
        string old = "{\"v\":1,\"bases\":[{\"base\":{\"id\":\"base\",\"x\":-80,\"y\":33},\"zones\":[{\"id\":\"craft\",\"kind\":\"craft\",\"rects\":[[-82,34,-78,36]]}]}]}";
        var w = new List<string>();
        var s = Read(old, w);
        var r = s?.Find("base");
        Program.Check(r != null && w.Count == 0 && r.BaseX == -80 && r.Zones.Count == 1 && r.Farm == null && r.Digs.Count == 0 && r.Grounds.Count == 0 && r.Signals.Count == 0 && !r.HasWallsSeen,
            "BASEPLAN old file: a record with fewer fields reads (no farm plan, no digs / grounds / signals), no warnings");
        string t = s?.Write() ?? "";
        Program.Check(Read(t)?.Write() == t && t.Contains("\"farm_plan\":null") && t.Contains("\"grounds\":[]"), "BASEPLAN old file: written in the whole v1 shape, which reads back the same");
    }

    static void FutureFields()
    {
        var s = new AIBasePlanSet(); s.Put(Full());
        var d = (Dictionary<string, object>)ExpJson.Parse(s.Write());
        d["made_by"] = "mod 2";
        var b = (Dictionary<string, object>)((List<object>)d["bases"])[0];
        b["gates"] = new List<object> { new Dictionary<string, object> { { "x", 3.0 }, { "y", -2.0 }, { "kind", "door" } } };
        b["rooms"] = new List<object>();   // ②단계 N1: "asks" is read now (an unknown list name instead)
        ((Dictionary<string, object>)((List<object>)b["slots"])[0])["lock"] = true;
        ((Dictionary<string, object>)((List<object>)b["digs"])[0])["why_more"] = "넓힘 2";
        ((Dictionary<string, object>)b["farm_plan"])["ratio"] = 0.5;
        ((Dictionary<string, object>)b["base"])["name"] = "본 기지";          // 검수 G5: inside base, input, walls_seen too
        ((Dictionary<string, object>)b["input"])["rev"] = 2.0;
        ((Dictionary<string, object>)b["walls_seen"])["by"] = "Gemini";
        var sb = new System.Text.StringBuilder(); BPJson.Value(sb, d);
        var w = new List<string>();
        var back = Read(sb.ToString(), w);
        string t = back?.Write() ?? "";
        var again = Read(t);
        Program.Check(back != null && w.Count == 0 && t.Contains("\"made_by\":\"mod 2\"") && t.Contains("\"gates\":[{\"x\":3,\"y\":-2,\"kind\":\"door\"}]") && t.Contains("\"rooms\":[]")
                      && t.Contains("\"lock\":true") && t.Contains("\"why_more\":\"넓힘 2\"") && t.Contains("\"ratio\":0.5") && again?.Write() == t,
            "BASEPLAN newer fields: unknown fields (top, record: gates · rooms, a slot, a dig, the farm plan) are kept and written back as read");
        Program.Check(t.Contains("\"base\":{\"id\":\"base\",\"x\":0,\"y\":0,\"name\":\"본 기지\"}") && t.Contains("\"map_hash\":\"0123456789abcdef\",\"rev\":2}") && t.Contains("\"map_hash\":\"beef\",\"by\":\"Gemini\"}")
                      && back?.Find("base")?.BaseX == 0,
            "BASEPLAN newer fields (검수 G5): unknown fields inside base, input and walls_seen are kept too");
    }

    static void FutureVersion()
    {
        string v2 = "{\"v\":2,\"bases\":[{\"base\":{\"id\":\"base\",\"x\":0,\"y\":0},\"rooms\":[]}]}";
        var res = AIBasePlanSet.TryRead(v2, out var s);
        var files = new Dictionary<string, string> { { "p.json", v2 } }; var log = new List<string>();
        var io = Io(files, log, () => false);
        var load = AIBasePlanStore.TryLoad("p.json", io, out var s2);
        Program.Check(res == AIBasePlanSet.ReadResult.Future && s == null && load == AIBasePlanStore.Load.Future && s2 == null && files["p.json"] == v2 && !files.ContainsKey("p.json.bad")
                      && log.Exists(l => l.Contains("newer version")),
            "BASEPLAN newer version: v2 reads nothing, the file stays as it is (no .bad), the store says Future (the caller saves nothing)");
    }

    static void BrokenField()
    {
        var s = new AIBasePlanSet(); s.Put(Full());
        var r2 = Full(); r2.BaseId = "tile:40,40"; r2.BaseX = 40; r2.BaseY = 40; s.Put(r2);
        var d = (Dictionary<string, object>)ExpJson.Parse(s.Write());
        var bases = (List<object>)d["bases"];
        var b = (Dictionary<string, object>)bases[0];
        var digs = (List<object>)b["digs"];
        var d2 = new Dictionary<string, object>((Dictionary<string, object>)digs[0]); d2["id"] = "d2"; d2["todo"] = new List<object> { new List<object> { 1.0, 5.0 } };   // a run of two numbers
        digs.Add(d2);
        var d3 = new Dictionary<string, object>((Dictionary<string, object>)digs[0]); d3["id"] = "d3"; d3["state"] = "running";   // a state ① does not know
        digs.Add(d3);
        b["grounds"] = "모름";                                                    // not a list
        ((List<object>)b["slots"]).Add(new Dictionary<string, object> { { "id", "s9" }, { "x", 1.5 }, { "y", 0.0 } });   // a non-whole x
        b["gen"] = "셋";
        var b2 = (Dictionary<string, object>)bases[1];
        b2.Remove("base");                                                       // the second base has no base point
        bases.Add(new Dictionary<string, object>(b) );                           // the first base twice
        var sb = new System.Text.StringBuilder(); BPJson.Value(sb, d);
        var w = new List<string>();
        var back = Read(sb.ToString(), w);
        var r = back?.Find("base");
        Program.Check(back != null && back.Bases.Count == 1 && r.Digs.Count == 1 && r.Dig("d1") != null && r.Grounds.Count == 0 && r.Slots.Count == 2 && r.Gen == 0
                      && r.Zones.Count == 4 && r.Farm != null && r.Signals.Count == 2,
            "BASEPLAN one field out of shape: that dig (a bad run, an unknown state), that slot, the grounds field, gen dropped alone; the rest of the base read");
        Program.Check(w.Exists(x => x.Contains("digs 한 칸")) && w.Exists(x => x.Contains("grounds가 목록이 아님")) && w.Exists(x => x.Contains("slots 한 칸")) && w.Exists(x => x.Contains("gen가 정수가 아님"))
                      && w.Exists(x => x.Contains("base {id, x, y}가 없거나")) && w.Exists(x => x.Contains("'base'가 둘")),
            "BASEPLAN one field out of shape: each drop is a warning; a base without its base point and a second record of one base are dropped alone");
    }

    internal static AIBaseAreaFiles Io(Dictionary<string, string> files, List<string> log, Func<bool> fail) => new AIBaseAreaFiles
    {
        Exists = f => files.ContainsKey(f),
        Read = f => { if (fail()) throw new System.IO.IOException("locked"); return files[f]; },
        Write = (f, s) => files[f] = s,
        Replace = (tmp, f) => { files[f] = files[tmp]; files.Remove(tmp); },
        Move = (a, b) => { files[b] = files[a]; files.Remove(a); },
        Log = log.Add,
    };

    static void Store()
    {
        var files = new Dictionary<string, string>(); var log = new List<string>(); bool fail = false;
        var io = Io(files, log, () => fail);
        const string P = "base-plan.json";
        var r0 = AIBasePlanStore.TryLoad(P, io, out var s0);
        s0.Put(Full());
        bool saved = AIBasePlanStore.Save(P, s0, io);
        var r1 = AIBasePlanStore.TryLoad(P, io, out var s1);
        Program.Check(r0 == AIBasePlanStore.Load.None && saved && !files.ContainsKey(P + ".tmp") && r1 == AIBasePlanStore.Load.Read && s1.Find("base")?.Zones.Count == 4,
            "BASEPLAN store: no file → an empty set; saved through path.tmp; read back");
        fail = true;
        var r2 = AIBasePlanStore.TryLoad(P, io, out var s2);
        fail = false;
        Program.Check(r2 == AIBasePlanStore.Load.Unreadable && s2 == null && files.ContainsKey(P) && log.Exists(l => l.Contains("not written over")),
            "BASEPLAN store: an IO failure → Unreadable (nothing kept, the file not written over, read again later)");
        string good = files[P];
        files[P] = "{\"v\":1,\"bases\":[{\"base\":"; var r3 = AIBasePlanStore.TryLoad(P, io, out var s3);
        Program.Check(r3 == AIBasePlanStore.Load.Bad && s3.Bases.Count == 0 && files.ContainsKey(P + ".bad") && !files.ContainsKey(P), "BASEPLAN store: a cut file is kept as .bad, the plan starts empty (Load.Bad, 재검수 G10)");
        files.Clear(); files[P + ".tmp"] = good; var r4 = AIBasePlanStore.TryLoad(P, io, out var s4);
        Program.Check(r4 == AIBasePlanStore.Load.Read && s4.Bases.Count == 1 && files.ContainsKey(P) && !files.ContainsKey(P + ".tmp"), "BASEPLAN store: a whole path.tmp beside no file (a save cut short) is taken");
        files.Clear(); files[P] = "{\"bases\":[]}"; var r5 = AIBasePlanStore.TryLoad(P, io, out var s5);
        Program.Check(r5 == AIBasePlanStore.Load.Bad && files.ContainsKey(P + ".bad"), "BASEPLAN store: a file with no \"v\" is kept as .bad");
        var bad = new AIBaseAreaFiles { Exists = f => false, Write = (f, s) => throw new UnauthorizedAccessException("ro"), Log = log.Add };
        Program.Check(!AIBasePlanStore.Save(P, s4, bad) && log.Exists(l => l.Contains("BASEPLAN: not saved")), "BASEPLAN store: a failed save says false and logs");
        Program.Check(AIBasePlanSet.RelPath("w1") == System.IO.Path.Combine("AIPlayers", "w1", "base-plan.json"), "BASEPLAN store: AIPlayers/<world>/base-plan.json");
    }

    static void OpenDigs()
    {
        var s = new AIBasePlanSet(); var r = Full(); r.Digs.Clear();
        foreach (var st in BasePlanDig.States)
        {
            var d = new BasePlanDig { Id = "d-" + st, For = "farm1", State = st };
            d.Todo.Add((-9, -12, -10)); d.Dug.Add((-9, -9, -9));
            r.Digs.Add(d);
        }
        s.Put(r);
        var other = Full(); other.BaseId = "tile:40,40"; s.Put(other);   // another base's doing job
        var open = s.OpenDigs("base");
        Program.Check(open.Count == 1 && open[0].Id == "d-doing" && open[0].Todo[0] == (-9, -12, -10) && open[0].Dug[0] == (-9, -9, -9) && s.OpenDigs("nobase").Count == 0,
            "BASEPLAN OpenDigs: only the 'doing' job of that base (planned · paused · done · stopped give nothing; another base's not), with its todo and dug runs");
        open[0].Todo.Clear();
        Program.Check(r.Digs.Find(d => d.Id == "d-doing").Todo.Count == 1, "BASEPLAN OpenDigs: copies (the caller cannot change the plan through them)");
        DugRuns();
    }

    // S4 FillExempt (기지 범위 쪽 요청): every dig job's dug runs of that base, any state, joined without overlap
    static void DugRuns()
    {
        var s = new AIBasePlanSet(); var r = Full(); r.Digs.Clear();
        int k = 0;
        foreach (var st in BasePlanDig.States)
        {
            var d = new BasePlanDig { Id = "d-" + st, For = "farm1", State = st };
            d.Dug.Add((-9, -12 + 3 * k, -11 + 3 * k)); d.Todo.Add((-20, 0, 5));   // todo is not dug
            r.Digs.Add(d); k++;
        }
        var over = new BasePlanDig { Id = "d-over", State = BasePlanDig.Done };
        over.Dug.Add((-9, -11, -9)); over.Dug.Add((-9, -10, -10)); over.Dug.Add((4, 3, 1));   // overlaps the planned / doing runs; one run written x1 < x0
        r.Digs.Add(over);
        s.Put(r);
        var other = Full(); other.BaseId = "tile:40,40"; other.Digs.Clear(); var od = new BasePlanDig { Id = "o", State = BasePlanDig.Doing }; od.Dug.Add((50, 50, 52)); other.Digs.Add(od); s.Put(other);
        var empty = Full(); empty.BaseId = "tile:9,9"; empty.Digs.Clear(); s.Put(empty);
        var runs = s.DugRuns("base");
        string got = string.Join(" ", runs.ConvertAll(x => $"[{x.y},{x.x0},{x.x1}]"));
        // planned -12..-11, doing -9..-8, paused -6..-5, done -3..-2, stopped 0..1 on y -9; d-over -11..-9 joins planned and doing
        Program.Check(got == "[-9,-12,-8] [-9,-6,-5] [-9,-3,-2] [-9,0,1] [4,1,3]",
            $"BASEPLAN DugRuns: the dug runs of every state (planned · doing · paused · done · stopped) joined, overlaps and touching runs merged, no todo, rows by y then x — {got}");
        Program.Check(s.DugRuns("tile:9,9").Count == 0 && s.DugRuns("nobase").Count == 0 && s.DugRuns("tile:40,40").Count == 1 && s.DugRuns("tile:40,40")[0] == (50, 50, 52),
            "BASEPLAN DugRuns: a base with no dig job and an unknown base give none; another base's runs are its own");
        // 검수 좋음 6: a broken long run — in memory it is merged as a span (no loop to int.MaxValue, no 2e9 tiles); from a file it
        // is out of shape (x1 - x0 over 256): that dig job is dropped alone
        var big = new AIBasePlanSet(); var br = Full(); br.Digs.Clear();
        var bd = new BasePlanDig { Id = "huge", State = BasePlanDig.Done }; bd.Dug.Add((0, 0, int.MaxValue)); bd.Dug.Add((0, -1000000000, 1000000000)); bd.Dug.Add((1, int.MinValue, int.MaxValue)); br.Digs.Add(bd);
        big.Put(br);
        var t0 = DateTime.UtcNow; var hr = big.DugRuns("base"); double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
        Program.Check(hr.Count == 2 && hr[0] == (0, -1000000000, int.MaxValue) && hr[1] == (1, int.MinValue, int.MaxValue) && ms < 1000,
            $"BASEPLAN DugRuns (검수 좋음 6): runs to int.MaxValue / 2e9 tiles long merge as spans at once ({ms:F0} ms) — {string.Join(" ", hr.ConvertAll(x => $"[{x.y},{x.x0},{x.x1}]"))}");
        var fs = new AIBasePlanSet(); var fr = Full(); fs.Put(fr);
        string text = fs.Write();
        var fd = (Dictionary<string, object>)ExpJson.Parse(text);
        var fdigs = (List<object>)((Dictionary<string, object>)((List<object>)fd["bases"])[0])["digs"];
        var longJob = new Dictionary<string, object>((Dictionary<string, object>)fdigs[0]); longJob["id"] = "d-long"; longJob["dug"] = new List<object> { new List<object> { 0.0, 0.0, 2147483647.0 } };
        var okJob = new Dictionary<string, object>((Dictionary<string, object>)fdigs[0]); okJob["id"] = "d-256"; okJob["dug"] = new List<object> { new List<object> { 0.0, -128.0, 128.0 } };
        fdigs.Add(longJob); fdigs.Add(okJob);
        var fsb = new System.Text.StringBuilder(); BPJson.Value(fsb, fd);
        var fw = new List<string>();
        var fback = Read(fsb.ToString(), fw);
        var frr = fback?.Find("base");
        Program.Check(frr != null && frr.Dig("d-long") == null && frr.Dig("d-256") != null && frr.Dig("d1") != null && fw.Count > 0 && AIBasePlanSet.MaxRunSpan == 256,
            $"BASEPLAN ReadRuns (검수 좋음 6): a dug run [0,0,2147483647] is a broken job, dropped alone with a warning; a 257-tile run (span 256) is read — {string.Join(" | ", fw)}");
    }

    // B1 is data only: no game file names the new types
    // ②단계 N1 (design.md 2026-11-16-기지설계-2단계 2.6 · 2.7, Core/AIBasePlanMoveData.cs): the slot fields use · pair · origin · moved ·
    // for_move and the record's moves · asks · asked_objects — round trip, a record without them written as ① wrote it, one element
    // out of shape dropped alone, the for_move read safety
    static void MoveFields()
    {
        var r = Full();
        var plain = new AIBasePlanSet(); plain.Put(Full());
        string before = plain.Write();
        Program.Check(!before.Contains("\"use\"") && !before.Contains("\"for_move\"") && !before.Contains("\"moves\"") && !before.Contains("\"asked_objects\"") && !before.Contains("\"origin\""),
            "BASEPLAN N1: a record with none of the ②단계 fields is written with none of them (as ① wrote it)");
        r.Slots.Add(new BasePlanSlot { Id = "s8", Zone = "craft", Item = "Furnace", X = -43, Y = 19, State = BasePlanSlot.Placed, Use = "smelt", Origin = "user", Moved = 1794700100, ForMove = "m1" });
        r.Slots.Add(new BasePlanSlot { Id = "s9", Zone = "craft", Item = "chest", X = -42, Y = 19, Use = "광물", Pair = "s8" });
        r.Moves.Add(new BasePlanMove { Id = "m1", N = 1, Item = "Furnace", FromX = -4, FromY = 3, EntX = -4, EntY = 3, ToZone = "craft", To = "s8", Owner = "unknown", Origin = "unknown", State = BasePlanMove.Asked, Ask = "q1", Why = "광물 상자 곁으로", Unix = 1794700050, Times = 1 });
        r.Moves.Add(new BasePlanMove { Id = "m2", N = 2, Item = "WoodenWorkBench", FromX = 5, FromY = 5, EntX = 5, EntY = 5, ToZone = "craft", Owner = "ai", Origin = "ai", State = BasePlanMove.Carry, Phase = "place", Carrier = "Gemini", Worker = "Gemini", OkUnix = 1794700060, Tries = 1 });
        var q = new BasePlanMoveAsk { Id = "q1", By = "Gemini", Unix = 1794700070, Shown = true, Reasked = 1794700080 }; q.Moves.Add("m1"); r.Asks.Add(q);
        r.AskedObjects.Add(new AskedObject { X = 7, Y = 8, Item = "CookingPot", Unix = 1794700090, Answer = AskedObject.No });
        var set = new AIBasePlanSet(); set.Put(r);
        string t = set.Write();
        var w = new List<string>();
        var back = Read(t, w)?.Find("base");
        var s8 = back?.Slots.Find(x => x.Id == "s8"); var s9 = back?.Slots.Find(x => x.Id == "s9");
        var m1 = back?.Moves.Find(x => x.Id == "m1"); var m2 = back?.Moves.Find(x => x.Id == "m2");
        Program.Check(back != null && w.Count == 0 && Read(t)?.Write() == t && s8.Use == "smelt" && s8.Origin == "user" && s8.Moved == 1794700100 && s8.ForMove == "m1" && s9.Pair == "s8" && s9.Use == "광물"
                      && m1.State == "asked" && m1.EntX == -4 && m1.To == "s8" && m1.Ask == "q1" && m1.Times == 1 && m2.State == "carry" && m2.Phase == "place" && m2.Carrier == "Gemini" && m2.Owner == "ai" && m2.OkUnix == 1794700060
                      && back.Asks.Count == 1 && back.Asks[0].Shown && back.Asks[0].Moves[0] == "m1" && back.Asks[0].Reasked == 1794700080
                      && back.AskedObjects.Count == 1 && back.AskedObjects[0].Item == "CookingPot" && back.AskedObjects[0].Answer == "no",
            "BASEPLAN N1: the slot fields (use · pair · origin · moved · for_move), moves, asks and asked_objects read back and written again byte for byte");
        Program.Check(t.Contains("\"use\":\"smelt\",\"origin\":\"user\",\"moved\":1794700100,\"for_move\":\"m1\"") && t.Contains("\"asked_objects\":[[7,8,\"CookingPot\",1794700090,\"no\"]]")
                      && t.Contains("\"from\":[-4,3],\"ent\":[-4,3]"),
            "BASEPLAN N1: the shape of design 2.6 (slot fields after placed_by · unix; asked_objects [x,y,item,unix,answer]; from · ent pairs)");
        // one element out of shape dropped alone (a warning each): a move of an unknown state / phase / owner, a question of an unknown state,
        // an asked object of an unknown answer, a slot whose moved is not a whole number
        var d = (Dictionary<string, object>)ExpJson.Parse(t);
        var b = (Dictionary<string, object>)((List<object>)d["bases"])[0];
        var moves = (List<object>)b["moves"];
        var bad1 = new Dictionary<string, object>((Dictionary<string, object>)moves[0]) { ["id"] = "m3", ["state"] = "flying" };
        var bad2 = new Dictionary<string, object>((Dictionary<string, object>)moves[0]) { ["id"] = "m4", ["phase"] = "jump" };
        var bad3 = new Dictionary<string, object>((Dictionary<string, object>)moves[0]) { ["id"] = "m5", ["owner"] = "host" };
        var dup = new Dictionary<string, object>((Dictionary<string, object>)moves[0]);
        moves.Add(bad1); moves.Add(bad2); moves.Add(bad3); moves.Add(dup);
        ((List<object>)b["asks"]).Add(new Dictionary<string, object> { ["id"] = "q2", ["state"] = "half" });
        ((List<object>)b["asked_objects"]).Add(new List<object> { 1.0, 2.0, "Furnace", 5.0, "maybe" });
        ((List<object>)b["slots"]).Add(new Dictionary<string, object> { ["id"] = "s10", ["x"] = 1.0, ["y"] = 1.0, ["moved"] = "soon" });
        var sb = new System.Text.StringBuilder(); BPJson.Value(sb, d);
        var w2 = new List<string>();
        var back2 = Read(sb.ToString(), w2)?.Find("base");
        Program.Check(back2 != null && back2.Moves.Count == 2 && back2.Asks.Count == 1 && back2.AskedObjects.Count == 1 && back2.Slots.Find(x => x.Id == "s10") == null && back2.Slots.Exists(x => x.Id == "s8") && w2.Count == 7,
            $"BASEPLAN N1: a move of an unknown state / phase / owner, a second move of one id, a question of an unknown state, an asked object of an unknown answer and a slot with a moved that is not a number are each dropped alone ({w2.Count} warnings)");
        // 2.7 read safety: for_move naming no move, or a move that has ended, is cleared; a live one is kept
        var r3 = Full();
        r3.Slots.Add(new BasePlanSlot { Id = "a", Zone = "craft", Item = "station", X = 1, Y = 1, ForMove = "m1" });
        r3.Slots.Add(new BasePlanSlot { Id = "b", Zone = "craft", Item = "station", X = 3, Y = 1, ForMove = "m2" });
        r3.Slots.Add(new BasePlanSlot { Id = "c", Zone = "craft", Item = "station", X = 5, Y = 1, ForMove = "m9" });
        r3.Moves.Add(new BasePlanMove { Id = "m1", Item = "Furnace", State = BasePlanMove.OkKept });
        r3.Moves.Add(new BasePlanMove { Id = "m2", Item = "Furnace", State = BasePlanMove.Done });
        var set3 = new AIBasePlanSet(); set3.Put(r3);
        var w3 = new List<string>();
        var back3 = Read(set3.Write(), w3)?.Find("base");
        Program.Check(back3 != null && back3.Slots.Find(x => x.Id == "a").ForMove == "m1" && back3.Slots.Find(x => x.Id == "b").ForMove == "" && back3.Slots.Find(x => x.Id == "c").ForMove == "" && w3.Count == 2,
            "BASEPLAN N1 (2.7 read safety): a for_move naming a move that ended (done) or none is cleared with a warning; one naming a live move (ok_kept) is kept");
    }

    // ②단계 N6 (P7): moves_left · p7 written only when set, read back
    static void P7Fields()
    {
        var r = Full(); var plain = new AIBasePlanSet(); plain.Put(r); string none = plain.Write();
        r.MovesLeft = 2; r.P7 = true; var s = new AIBasePlanSet(); s.Put(r); string t = s.Write();
        var back = Read(t)?.Find("base");
        Program.Check(!none.Contains("moves_left") && !none.Contains("\"p7\"") && t.Contains("\"moves_left\":2") && t.Contains("\"p7\":true") && back.MovesLeft == 2 && back.P7 && Read(t).Write() == t,
            "BASEPLAN N6: moves_left · p7 only when set; read back and written again byte for byte");
    }

    static void NotWired()
    {
        string dir = System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(dir, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string name = System.IO.Path.GetFileName(f);
            if (f.Contains(System.IO.Path.DirectorySeparatorChar + "Core" + System.IO.Path.DirectorySeparatorChar)) continue;
            string s = System.Text.RegularExpressions.Regex.Replace(System.IO.File.ReadAllText(f), @"//[^\n]*", "");
            // (B2: AIPlacedWallBook writes its own file through AIBasePlanStore.SaveText / LoadFile — not base-plan.json)
            // ②단계 N8: AIBaseTidyRun.cs (and its watch AIBaseTidyWatch.cs) works on the record AIBasePlan gives (MoveRecord) — it never reads or writes the file (no Set, no Store)
            // 기지 넓히기 W2: AIBaseWidenRun.cs works on the record AIBasePlan gives (WidenRecord) the same way
            // the ground fix (AIFarmGroundFixRun.cs) works on the record AIBasePlan gives (WidenRecord · MoveRecordAny) the same way
            if (name == "AIBaseTidyRun.cs" || name == "AIBaseTidyWatch.cs" || name == "AIBaseWidenRun.cs" || name == "AIBaseWidenSteps.cs" || name == "AIBaseWidenDoorRun.cs" || name == "AIFarmGroundFixRun.cs") {   // 기지 넓히기 1차 X3 · X4: the steps after the dig (AIBaseWidenSteps.cs, AIBaseWidenDoorRun.cs) too
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"\bAIBasePlanSet\b|\bAIBasePlanStore\.")) users.Add(f); continue; }
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"\b(AIBasePlanSet|BasePlanRecord)\b|\bAIBasePlanStore\.(TryLoad|Save)\b")) users.Add(f);
        }
        // 기지 설계 B8a: base-plan.json is read and written by the game state AIBasePlan.cs alone
        Program.Check(BasePlanSources.OnlyFiles(dir, users, "AIBasePlan.cs", "AIBasePlan.Commands.cs", "AIBasePlan.Farm.cs", "AIBasePlan.Judge.cs", "AIBasePlan.Moves.cs", "AIBasePlan.Placement.cs", "AIBasePlan.Widen.cs"),
            "Base plan record wiring: staging the game state only in the owning source files — " + string.Join(", ", users));
    }
}
