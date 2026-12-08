// BASEAREACORE: the core room (AIBaseAreaMap.AlwaysBase, map version 3) is always the base — a host drop pin on it is no drop (ApplyPins,
// the moat's Dropped); a zone range the pins leave with no tile on a map with no core room is the disk of 20 (WithPins); a judge's
// record whose drop pins hold the base point is judged once on entering (FirstWhy, core_redo kept in the file); Unpin; the summary's
// tiles are the range in use; the new words' letters.
using System;
using System.Collections.Generic;
using System.Linq;

public static class BaseAreaCoreTests
{
    public static void Run() { Pins(); Disk(); First(); Unpin(); Summary(); Words(); Game(); }

    static void Check(bool ok, string what) => Program.Check(ok, "BASEAREACORE " + what);
    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y) { var o = new AreaObject { id = id, kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o); }

    // the core room A (±5 round the base point), a corridor east, a room B with a chest (BaseAreaEncloseTests.AlwaysCore's)
    static AreaInput Rooms()
    {
        var a = AreaInput.Blank("core", 0, 0, 40, '#');
        Fill(a, -5, -5, 5, 5, '.'); Fill(a, 6, 0, 11, 0, '.'); Fill(a, 12, -5, 22, 5, '.'); Obj(a, "WoodenChest", "chest", 12, 0);
        return a;
    }

    static void Pins()
    {
        var m = AIBaseAreaMap.Build(Rooms(), AIBaseAreaMap.MapVer); var A = AIBaseAreaMap.AlwaysBase(m); var B = m.ZoneAt(15, 1);
        if (A == null || B == null || A == B) { Check(false, "pins: harness rooms not as meant"); return; }
        var pins = new AreaPins(); pins.PinZone(A.tiles, false, "호스트", 1); pins.PinZone(B.tiles, false, "호스트", 2);
        var r = AIBaseAreaRules.ApplyPins(m, AIBaseAreaRules.Range(m, new[] { A.id, B.id }), pins, new List<string>());
        var drop = AIBaseAreaRules.Dropped(m, pins);
        Check(r.Inside.Contains((0, 0)) && r.Zones.Contains(A.id) && !r.Inside.Contains((15, 1)) && !r.Zones.Contains(B.id) && !drop(0, 0) && !drop(3, 3) && drop(15, 1),
            $"pins: the core room's drop pins are no drop (the range keeps it, the moat's Dropped too); another zone's drop takes it out — zones [{string.Join(",", r.Zones)}]");
    }

    static void Disk()
    {
        var m2 = AIBaseAreaMap.Build(Rooms(), 2);
        var w = new List<string>();
        var pins = new AreaPins(); pins.PinZone(m2.Base.tiles, false, "호스트", 1);
        var baseRange = AIBaseAreaRules.Range(m2, new[] { m2.Base.id }, "llm");
        var r = AIBaseAreaRules.WithPins(m2, baseRange, pins, w, null);
        var plain = AIBaseAreaRules.WithPins(m2, baseRange, null, new List<string>(), null);
        Check(AIBaseAreaMap.AlwaysBase(m2) == null && r.IsDisk && r.Inside.Count > 0 && !r.Inside.Contains((0, 0)) && w.Exists(x => x.Contains("0칸")) && !plain.IsDisk && plain.Inside.Contains((0, 0)),
            $"WithPins: no core room (map version 2) and every chosen zone dropped → the disk of 20 with the drop over it ({r.Inside.Count} tiles), a '0칸' warning; no pins → the range as it is");
    }

    static AreaRecord Rec(string source = "llm", bool dropBase = true)
    {
        var rec = new AreaRecord { Source = source, X = 0, Y = 0, PromptRev = AIBaseAreaMap.PromptRev, Unix = 1 };
        rec.SetInside(new[] { (15, 1), (16, 1) }); rec.ZonesChosen.Add("B");
        if (dropBase) rec.Pins.PinZone(new[] { (0, 0), (1, 0), (-1, 0) }, false, "호스트", 1);
        return rec;
    }

    static void First()
    {
        var dropped = Rec(); var done = Rec(); done.CoreRedone = true; var host = Rec("host"); var plain = Rec(dropBase: false);
        Check(AIBaseAreaFlow.FirstWhy(dropped, 0, 0) == AIBaseAreaFlow.CoreDroppedWhy && AIBaseAreaFlow.CoreDroppedWhy == "기지점 방을 뺀 옛 기록"
              && AIBaseAreaFlow.FirstWhy(done, 0, 0) == null && AIBaseAreaFlow.FirstWhy(host, 0, 0) == null && AIBaseAreaFlow.FirstWhy(plain, 0, 0) == null
              && AIBaseAreaFlow.CoreDropped(dropped) && !AIBaseAreaFlow.CoreDropped(done),
            "FirstWhy: an llm record whose drop pins hold the base point → '기지점 방을 뺀 옛 기록'; judged once (core_redo) → null; a host record, a record with no such pin → null");
        // core_redo in the file: written only when true, read back; an old file (none) reads false
        var set = new AIBaseAreaSet(); set.Put(done);
        string text = set.Write();
        bool ok = AIBaseAreaSet.TryRead(text, out var back);
        bool okOld = AIBaseAreaSet.TryRead(text.Replace(",\n \"core_redo\":true", ""), out var old);
        var none = new AIBaseAreaSet(); none.Put(Rec());
        Check(text.Contains("\"core_redo\":true") && ok && back.Find("base")?.CoreRedone == true && okOld && old.Find("base")?.CoreRedone == false && !none.Write().Contains("core_redo"),
            "core_redo: written only when true, read back; a file without it reads false");
        // a map with no core room (version 2): judged once already, the pins stay (nothing to unpin) — not judged again
        var m2 = AIBaseAreaMap.Build(Rooms(), 2);
        Check(AIBaseAreaMap.AlwaysBase(m2) == null && AIBaseAreaRecheck.BaseDropped(done) && AIBaseAreaFlow.FirstWhy(done, 0, 0) == null,
            "FirstWhy: no core room to unpin — the drop over the base point stays and the record (core_redo) is not judged again");
    }

    static void Unpin()
    {
        var m = AIBaseAreaMap.Build(Rooms(), AIBaseAreaMap.MapVer); var A = AIBaseAreaMap.AlwaysBase(m); var B = m.ZoneAt(15, 1);
        if (A == null || B == null) { Check(false, "unpin: harness rooms not as meant"); return; }
        var pins = new AreaPins(); pins.PinZone(A.tiles, false, "호스트", 1); pins.PinZone(B.tiles, false, "호스트", 2);
        bool first = pins.Unpin(A.tiles), again = pins.Unpin(A.tiles);
        var left = AreaTileRuns.Tiles(pins.Drop);
        Check(first && !again && !left.Contains((0, 0)) && left.Contains((15, 1)) && left.Count == B.Area,
            "AreaPins.Unpin: the core room's tiles out of the drop pins, another zone's drop stays; nothing left to take: false");
    }

    static void Summary()
    {
        var rec = new AreaRecord { Source = "llm", X = 0, Y = 0, PromptRev = AIBaseAreaMap.PromptRev, Unix = 1, Member = "claude", Why = "x", Disk = true };
        rec.Pins.PinZone(new[] { (0, 0), (1, 0), (2, 0) }, false, "호스트", 1);
        int n = rec.ToRange().Inside.Count;
        string s = AIBaseAreaReport.Area(rec, 2, "");
        Check(n == AIBaseAreaRules.Disk(0, 0).Inside.Count - 3 && s.Contains($"기준점 둘레 {AIBaseAreaMap.DiskR}칸({n}칸)으로 봐"),
            $"the summary: a disk record's tiles are the range in use (the disk less its drop tiles) — {s}");
    }

    internal static readonly string[] Missing = { "뺐", "캘", "씀", "×", "①", "②", "③", "④", "⑤", "⑥", "⑦", "⑧", "⑨", "⑩" };
    internal static bool Glyphs(IEnumerable<string> lines) => lines.All(l => l.Length <= AIBaseAreaAsk.LineChars && !Missing.Any(l.Contains));

    static void Words()
    {
        var refused = AIBaseAreaRecheck.CoreRefused("스캔 시작한 상자 방", 241);
        string disk = AIBaseAreaRecheck.DiskPinned("기지 동쪽 굴", 156, 1101);
        Check(refused.Count == 2 && Glyphs(refused) && refused[0].Contains("늘 기지야") && refused[0].Contains("(스캔 시작한 상자 방, 241칸)") && refused[1].Contains("/ai base 여기")
              && Glyphs(new[] { disk }) && disk.Contains("둘레 20칸(1,101칸)으로 봐"),
            $"the words: the core room's drop refused, the drop that left the disk — 80 chars a line, no letter the game font lacks — {string.Join(" / ", refused)} / {disk}");
    }

    // the game's side (Unity only): the host's drop of the core room refused, the tile counts of the range in use, the pins unpinned,
    // the record judged once marked
    static void Game()
    {
        string s = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBaseArea.cs")).Replace("\r\n", "\n");
        int stop = s.IndexOf("public static List<string> StopArea(string by, out bool changed)", StringComparison.Ordinal);
        Check(s.Contains("if (!add && z == AIBaseAreaMap.AlwaysBase(m)) { foreach (var line in AIBaseAreaRecheck.CoreRefused(place, z.Area)) AIPlayerSpikeMod.Reply(line); Log($\"pins drop refused: zone {z.id} is the core room\"); return; }")
              && s.IndexOf("pins drop refused", StringComparison.Ordinal) < s.IndexOf("if (!rec.Pins.PinZone(z.tiles, add, \"호스트\", UnixSec))", StringComparison.Ordinal)
              && s.Contains("var range = AIBaseAreaRules.WithPins(m, baseRange, rec.Pins, warnings, DugCodes(rec.Pins, m));") && s.Contains("AIBaseAreaRecheck.DiskPinned(place, z.Area, tiles)")
              && stop > 0 && s.IndexOf("tiles = TilesNow();", stop, StringComparison.Ordinal) > stop && s.Contains("static int TilesNow() => RangeOf(Main)?.Inside.Count ?? 0;")
              && s.Contains("inside={(range.IsDisk ? $\"disk({tiles})\" : tiles.ToString())} judged={range.Inside.Count}"),
            "game: '/ai base 범위 여기 빼기' on the core room refused before any pin; the pins through WithPins; the stop's, the pin answer's and the accept log's tiles the range in use (TilesNow)");
        Check(s.Contains("if (core != null && pins.Unpin(core.tiles))") && s.Contains("rec.CoreRedone = prev?.CoreRedone ?? false;")
              && s.Contains("if (AIBaseAreaFlow.CoreDropped(rec)) { rec.CoreRedone = true; Save(rec, null); }")
              && s.Contains("(rec.PromptRev < AIBaseAreaMap.PromptRev || AIBaseAreaFlow.CoreDropped(rec));"),
            "game: an accepted range unpins the core room; core_redo carried to the next record, set when the judgement starts; judged once while stopped too (oldRev)");
    }
}
