// BaseAreaAskTests — 기지범위LLM S4 C2 (Core/AIBaseAreaAsk.cs, the new parts of Core/AIBaseAreaRules.cs · AIBaseAreaMap.cs; design-s4.md
// 5장 rails · 6.5 · 6.6 · 8.2 · 9장, 2026-11-15): what is asked (S3.5 core-r96 answers as the data), the place in a person's words,
// answer / ask-back / other (the common @lines of 9.3), the notes' limits, closing, the pins laid over a range, the dug tiles, the
// record's new fields read leniently, rails not a person's floor, and the wiring (nothing in the mod calls it yet).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

public static class BaseAreaAskTests
{
    public static void Run() { S35(); Places(); Classify(); Notes(); Closing(); Limits(); Rails(); Pins(); Dug(); Record(); Says(); Review(); Wiring(); }

    // ------------------------------------------------------------------ data

    static AreaInput _r96;
    // the S3.5 case core-r96 (W\2026-11-14-기지범위LLM\s35-cases\core-r96\area-input.json, gzipped as it is)
    static AreaInput CoreR96()
    {
        if (_r96 != null) return _r96;
        string path = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "basearea", "core-r96-area-input.json.gz");
        using (var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress))
        using (var rd = new StreamReader(gz)) AreaInput.TryRead(rd.ReadToEnd(), out _r96, out _);
        return _r96;
    }
    // the answers of s35-run2/core-r96/answers.jsonl (raw as the bridge gave them; the why cut)
    const string Claude1 = "{\"base\":[\"A\",\"B\",\"D\",\"E\",\"F\",\"G\",\"H\"],\"unsure\":[\"I\",\"J\"],\"why\":\"…\"}";
    const string Claude2 = "{\"base\":[\"A\",\"B\",\"D\",\"E\",\"F\",\"G\",\"H\"],\"unsure\":[\"I\",\"J\",\"K\"],\"why\":\"…\"}";
    const string Gpt1 = "{\"base\":[\"A\",\"B\",\"D\",\"E\",\"F\",\"G\",\"H\",\"K\"],\"unsure\":[],\"why\":\"…\"}";
    const string Gemini1 = "{\"base\":[\"A\",\"B\",\"D\",\"E\",\"F\",\"G\"],\"unsure\":[\"H\",\"I\"],\"why\":\"…\"}";
    const string Gemini2 = "{\"base\":[\"A\",\"B\",\"D\",\"E\",\"F\",\"G\"],\"unsure\":[\"H\"],\"why\":\"…\"}";

    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Ring(AreaInput a, int x0, int y0, int x1, int y1, char c) { Fill(a, x0, y0, x1, y0, c); Fill(a, x0, y1, x1, y1, c); Fill(a, x0, y0, x0, y1, c); Fill(a, x1, y0, x1, y1, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y) { var o = new AreaObject { id = id, kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o); a.Set(x, y, 'O'); }

    // a base room A (made walls, a bed) at the core, a door east to room B (a chest), a door west to a 35-tile laid tunnel T
    // (rails: true — its floor is all rails), a big empty cave C east of B behind B's wall
    internal static AreaInput Base(bool rails, bool hole = false, bool cave = false)   // C8 검수 H1: BaseAreaShareTests too
    {
        var a = AreaInput.Blank("w", 0, 0, 64);
        a.hasCore = true; a.coreX = 0; a.coreY = 0;
        Ring(a, -5, -5, 5, 5, 'B'); Fill(a, -4, -4, 4, 4, '.'); Obj(a, "Bed", "bed", -2, 2);
        Ring(a, 5, -3, 11, 3, 'B'); Fill(a, 6, -2, 10, 2, '.'); a.Set(5, 0, 'D'); Obj(a, "InventoryChest", "chest", 8, 0);
        a.Set(-5, 0, 'D'); Fill(a, -40, 0, -6, 0, '=');
        if (rails) for (int x = -40; x <= -6; x++) a.rails.Add((x, 0));
        if (cave) Fill(a, 12, -25, 55, 25, '.');
        if (hole) a.Set(11, 0, '.');
        return a;
    }
    static AreaZone At(AreaMap m, int x, int y) => m.ZoneAt(x, y);
    static AreaAsk Ask(string no, params string[] cue) { var a = new AreaAsk { No = no, State = AIBaseAreaAsk.StOpen, By = "claude", Key = "k" + no, Short = "코어 북쪽 밭 공간", X0 = 6, Y0 = 21, X1 = 12, Y1 = 25, N = 16 }; a.Cue.AddRange(cue); return a; }

    // ------------------------------------------------------------------ 9.1 with the S3.5 answers

    static void S35()
    {
        var a = CoreR96(); var m = AIBaseAreaMap.Build(a);
        var fb = BaseAreaV2Tests.OldFallback(m, out _);
        Program.Check(a != null && fb != null && string.Join(",", fb.Zones) == "A,B,D",
            $"BASEAREAASK S3.5: the stand-in of core-r96 is still A,B,D with HumanNoRail (no rails in it) — {string.Join(",", fb?.Zones ?? new List<string>())}");
        List<string> Picked(string raw) { var v = AIBaseAreaRules.Check(m, raw); var r = AIBaseAreaRules.Range(m, v.Base); return AIBaseAreaAsk.Pick(m, v, r, null, null).Select(p => p.Zone?.id + ":" + p.Order).ToList(); }
        var c1 = Picked(Claude1); var c2 = Picked(Claude2); var g1 = Picked(Gemini1); var g2 = Picked(Gemini2); var p1 = Picked(Gpt1);
        Program.Check(c1.Count == 0 && string.Join(",", c2) == "K:3" && string.Join(",", g1) == "H:3" && string.Join(",", g2) == "H:3" && p1.Count == 0,
            $"BASEAREAASK S3.5 (9.1, 검수 L1): claude 1 (unsure I, J empty) asks nothing, claude 2 asks K alone, gemini asks H (both reps; I empty), gpt nothing — [{string.Join(",", c1)}] [{string.Join(",", c2)}] [{string.Join(",", g1)}] [{string.Join(",", g2)}] [{string.Join(",", p1)}]");
        // the stand-in asks nothing (차례 7); a verdict that failed neither
        Program.Check(AIBaseAreaAsk.Pick(m, null, fb, null, null).Count == 0 && AIBaseAreaAsk.Pick(m, AIBaseAreaRules.Check(m, "그냥"), fb, null, null).Count == 0,
            "BASEAREAASK S3.5: nothing asked after the stand-in or a bad answer (차례 7)");
    }

    static void Places()
    {
        var a = CoreR96(); var m = AIBaseAreaMap.Build(a);
        string h = AIBaseAreaAsk.Place(m, m.ById["H"]), k = AIBaseAreaAsk.Place(m, m.ById["K"]), e = AIBaseAreaAsk.Place(m, m.ById["E"]);
        bool noCoords(string s) => !Regex.IsMatch(s, @"[xy]\s*-?\d|\(|,\s*-?\d+\s*\)") && !s.Contains("-");
        Program.Check(h == "코어에서 북쪽으로 25칸쯤, 밭 10칸·스프링클러 있는 작은 공간" && k.StartsWith("코어에서 서쪽으로 40칸쯤, 밭 1칸") && e.Contains("침대") && noCoords(h) && noCoords(k) && noCoords(e) && h.Length <= 60,
            $"BASEAREAASK place (9.2): no coordinates — from the core, the direction (y up = north), about how far (5s), what stands out, the size, the shape: H \"{h}\" · K \"{k}\" · E \"{e}\"");
        var rec = new AreaRecord();
        var v = AIBaseAreaRules.Check(m, Gemini1);
        var picks = new List<AskPick> { new AskPick { Order = 3, Why = "unsure", Zone = m.ById["H"], X0 = m.ById["H"].x0, Y0 = m.ById["H"].y0, X1 = m.ById["H"].x1, Y1 = m.ById["H"].y1, N = m.ById["H"].Area },
                                        new AskPick { Order = 3, Why = "unsure", Zone = m.ById["K"], X0 = m.ById["K"].x0, Y0 = m.ById["K"].y0, X1 = m.ById["K"].x1, Y1 = m.ById["K"].y1, N = m.ById["K"].Area } };
        var opened = AIBaseAreaAsk.Open(rec, m, picks, "claude", 1000);
        var lines = AIBaseAreaAsk.Lines(opened, "Claude");
        Program.Check(opened.Count == 2 && opened[0].No == "1번" && opened[1].No == "2번" && opened[0].Cue.Contains("밭 공간") && opened[0].Short == "코어 북쪽 밭 공간" && opened[0].More.Contains("CoralRoot 10")
                      && lines.Count >= 2 && lines.All(l => l.Length <= 80) && lines.Last().StartsWith("답: @Claude 1번 2번 다 넣어 / 2번 빼") && string.Join(" ", lines).Contains("(어디인지 물으려면 @Claude 1번 어디?)") && lines[0].StartsWith("기지 범위에 넣을지 모르는 곳이 있어. 1번 코어에서 북쪽") && !string.Join("", lines).Contains("①")
                      && rec.Asks.All(x => x.Open && x.By == "claude" && x.Times == 1),
            $"BASEAREAASK place: two questions opened (1번 2번 — the chat font has no ①, cue, short, more) and told in lines of 80 chars at most, the answer's @ named — {string.Join(" / ", lines)}");
        // two places said the same: told apart (north / south), then by an x range
        var tw = AreaInput.Blank("w", 0, 0, 64); tw.hasCore = true;
        Fill(tw, -2, -2, 2, 2, '.'); Fill(tw, 20, 20, 22, 22, '.'); Fill(tw, 20, 10, 22, 12, '.'); Obj(tw, "Bed", "bed", 21, 21); Obj(tw, "Bed", "bed", 21, 11);
        var tm = AIBaseAreaMap.Build(tw);
        AskPick P(AreaZone z) => new AskPick { Order = 3, Why = "unsure", Zone = z, X0 = z.x0, Y0 = z.y0, X1 = z.x1, Y1 = z.y1, N = z.Area };
        var r2 = new AreaRecord();
        var same = AIBaseAreaAsk.Open(r2, tm, new List<AskPick> { P(tm.ZoneAt(21, 21)), P(tm.ZoneAt(21, 11)) }, "claude", 1);
        string w1 = AIBaseAreaAsk.Words(tm, tm.ZoneAt(21, 21)).Text, w2 = AIBaseAreaAsk.Words(tm, tm.ZoneAt(21, 11)).Text;
        Program.Check(same[0].Place != same[1].Place && (w1 == w2 ? same[0].Place.EndsWith("(더 북쪽)") && same[1].Place.EndsWith("(더 남쪽)") : true),
            $"BASEAREAASK place: two places in the same words are told apart — \"{same[0].Place}\" · \"{same[1].Place}\"");
    }

    static void Classify()
    {
        var two = new List<AreaAsk> { Ask("①", "밭 공간", "밭공간", "밭 자리"), Ask("②", "화분 자리", "화분 공간", "화분공간") };
        var one = new List<AreaAsk> { Ask("①", "밭 공간", "밭공간", "밭 자리") };
        string[] other = { "@Claude 기지로 와", "@Claude 여기 캐 줘", "@Claude 여기 좀 캐 줘", "@Claude 밭에 물 줘", "@Claude 응", "@Claude 응 그거 해", "@Claude 네", "@Claude 뭐 해?",
                           "@Claude 뭐 하고 있어?", "@Claude 어디 있어?", "@Claude 기지 상자에 넣어 줘" };
        string[] answer = { "@Claude ①은 넣고 ②는 빼", "@Claude 1번 빼", "@Claude 밭 공간은 기지야", "@Claude 화분 자리는 필요 없어" };
        string[] askBack = { "@Claude ①이 어디야?", "@Claude 밭 공간이 어느 쪽이야?" };
        var bad = new List<string>();
        foreach (var s in other) { var k = AIBaseAreaAsk.Classify(s, two).Kind; if (k != AskHeardKind.Other) bad.Add(s + "→" + k); var k1 = AIBaseAreaAsk.Classify(s, one).Kind; if (k1 != AskHeardKind.Other) bad.Add(s + "(하나)→" + k1); }
        foreach (var s in answer) { var k = AIBaseAreaAsk.Classify(s, two).Kind; if (k != AskHeardKind.Answer) bad.Add(s + "→" + k); }
        foreach (var s in askBack) { var k = AIBaseAreaAsk.Classify(s, two).Kind; if (k != AskHeardKind.AskBack) bad.Add(s + "→" + k); }
        if (AIBaseAreaAsk.Classify("@Claude 거기 기지 맞아", one).Kind != AskHeardKind.Answer) bad.Add("거기 기지 맞아(하나)");
        if (AIBaseAreaAsk.Classify("@Claude 거기가 어디?", one).Kind != AskHeardKind.AskBack) bad.Add("거기가 어디?(하나)");
        if (AIBaseAreaAsk.Classify("@Claude 거기 기지 맞아", two).Kind != AskHeardKind.Other) bad.Add("거기 기지 맞아(둘: 가리키지 못함)");
        Program.Check(bad.Count == 0, $"BASEAREAASK classify (9.3, 재검수 N1): the common @lines are 'other' (11 lines, one or two open), answers and ask-backs only with a word pointing at a question ({string.Join(" | ", bad)})");
        var both = AIBaseAreaAsk.Classify("@Claude ①은 넣고 ②는 빼", two);
        var none = AIBaseAreaAsk.Classify("@Claude ①은 빼", new List<AreaAsk>());
        Program.Check(both.Refs.Count == 2 && AIBaseAreaAsk.Classify("@Claude 1번 빼", two).Refs.Single().No == "①" && AIBaseAreaAsk.Classify("@Claude 3번 빼", two).Kind == AskHeardKind.Other
                      && AIBaseAreaAsk.Classify("@Claude 둘째는 빼", two).Refs.Single().No == "②" && none.Kind == AskHeardKind.Other,
            "BASEAREAASK classify: the questions it points at (① and ②; 1번; 둘째); a number of no open question, or no question open: other");
    }

    static void Notes()
    {
        var rec = new AreaRecord();
        var a1 = Ask("①", "밭 공간"); rec.Asks.Add(a1);
        var mine = AIBaseAreaAsk.Heard(rec, "gpt", "@GPT ①은 빼", 3, 20, 5);
        var h = AIBaseAreaAsk.Heard(rec, "claude", "@Claude ①은 넣어", 3, 20, 5);
        Program.Check(mine.Kind == AskHeardKind.Other && h.Kind == AskHeardKind.Answer && rec.Notes.Count == 1 && h.Note.Text == "질문 ①(x6~12 y21~25, 코어 북쪽 밭 공간) → 호스트(자리 3,20): \"@Claude ①은 넣어\""
                      && h.Note.By == "호스트" && a1.Heard && AIBaseAreaAsk.CanRejudge(a1),
            $"BASEAREAASK notes: a line to another member is not looked at; an answer is a note with the box for the judge and where the host stood — {h.Note?.Text}");
        var longNote = AIBaseAreaAsk.NoteText(new List<AreaAsk> { a1 }, 3, 20, "@Claude ①은 " + new string('가', 300));
        Program.Check(longNote.Length <= 120 && longNote.EndsWith("…\""), $"BASEAREAASK notes: a long answer is cut to 120 chars ({longNote.Length})");
        var r = new AreaRecord();
        for (int i = 1; i <= 21; i++) AIBaseAreaAsk.AddNote(r, new AreaNote { Unix = i, Text = "노트" + i });
        var sent = AIBaseAreaAsk.NotesFor(r);
        Program.Check(r.Notes.Count == 20 && r.Notes[0].Text == "노트2" && sent.Count == 6 && sent[0] == "노트16" && sent[5] == "노트21",
            "BASEAREAASK notes: a record keeps the newest 20 (the 21st pushes out the oldest); the judge gets the newest 6 (the 7th from the end not)");
        var big = new AreaRecord();
        for (int i = 0; i < 6; i++) big.Notes.Add(new AreaNote { Text = new string((char)('가' + i), 200) });
        var bs = AIBaseAreaAsk.NotesFor(big);
        Program.Check(bs.Count == 5 && bs.All(s => s.Length == 120) && bs.Sum(s => s.Length) <= 600 && bs[4][0] == (char)('가' + 5),
            $"BASEAREAASK notes: each note at most 120 chars, 600 in all — 6 long notes give the newest 5 ({bs.Sum(s => s.Length)} chars)");
    }

    static void Closing()
    {
        var a = CoreR96(); var m = AIBaseAreaMap.Build(a);
        AreaAsk OpenOn(AreaRecord rec, string id, string member = "claude")
        {
            var z = m.ById[id];
            var got = AIBaseAreaAsk.Open(rec, m, new List<AskPick> { new AskPick { Order = 3, Why = "unsure", Zone = z, X0 = z.x0, Y0 = z.y0, X1 = z.x1, Y1 = z.y1, N = z.Area } }, member, 10);
            return got[0];
        }
        AreaVerdict V(string raw) => AIBaseAreaRules.Check(m, raw);
        // answered and now in the base → resolved
        var r1 = new AreaRecord(); var q1 = OpenOn(r1, "H");
        AIBaseAreaAsk.Heard(r1, "claude", "@Claude ①은 넣어", 0, 0, 20);
        var v1 = V(Claude1);
        var c1 = AIBaseAreaAsk.Settle(r1, m, v1, AIBaseAreaRules.Range(m, v1.Base), null);
        // answered and taken out of base and unsure → resolved
        var r2 = new AreaRecord(); var q2 = OpenOn(r2, "H");
        AIBaseAreaAsk.Heard(r2, "claude", "@Claude ①은 빼", 0, 0, 20);
        var v2 = V("{\"base\":[\"A\"],\"unsure\":[]}");
        AIBaseAreaAsk.Settle(r2, m, v2, AIBaseAreaRules.Range(m, v2.Base), null);
        // answered and still unsure → open (1 rejudge), again → answered (2)
        var r3 = new AreaRecord(); var q3 = OpenOn(r3, "H");
        var v3 = V(Gemini2);
        AIBaseAreaAsk.Heard(r3, "claude", "@Claude ①은 넣어", 0, 0, 20);
        AIBaseAreaAsk.Settle(r3, m, v3, AIBaseAreaRules.Range(m, v3.Base), null);
        bool stillOpen = q3.Open && q3.Rejudges == 1 && AIBaseAreaAsk.CanRejudge(q3);
        AIBaseAreaAsk.Heard(r3, "claude", "@Claude ①은 넣어", 0, 0, 30);
        AIBaseAreaAsk.Settle(r3, m, v3, AIBaseAreaRules.Range(m, v3.Base), null);
        // not answered, the place no longer strange → stale
        var r4 = new AreaRecord(); var q4 = OpenOn(r4, "H");
        AIBaseAreaAsk.Settle(r4, m, v1, AIBaseAreaRules.Range(m, v1.Base), null);
        // not answered, still strange → open
        var r5 = new AreaRecord(); var q5 = OpenOn(r5, "H");
        AIBaseAreaAsk.Settle(r5, m, v3, AIBaseAreaRules.Range(m, v3.Base), null);
        Program.Check(q1.State == "resolved" && c1.Count == 1 && q2.State == "resolved" && stillOpen && q3.State == "answered" && q4.State == "stale" && q5.Open,
            "BASEAREAASK closing (9.3): answered → in the base or out of base and unsure: resolved; still unsure: open, after two rejudges answered; not answered and no longer strange: stale, still strange: open");
        var r6 = new AreaRecord(); var q6 = OpenOn(r6, "H"); var r7 = new AreaRecord(); var q7 = OpenOn(r7, "H"); var q7b = OpenOn(r7, "K", "gpt");
        var r8 = new AreaRecord(); var q8 = OpenOn(r8, "H");
        int moved = AIBaseAreaAsk.Close(r6, AIBaseAreaAsk.StMoved), gone = AIBaseAreaAsk.MemberGone(r7, "claude");
        int early = AIBaseAreaAsk.Expire(r8, 10 + AIBaseAreaAsk.OpenSec - 1), late = AIBaseAreaAsk.Expire(r8, 10 + AIBaseAreaAsk.OpenSec);
        Program.Check(moved == 1 && q6.State == "base_moved" && gone == 1 && q7.State == "session_end" && q7b.Open && early == 0 && late == 1 && q8.State == "stale",
            "BASEAREAASK closing: T2 closes as base_moved; the member who asked left (N5): its questions session_end, another's stay; a day after opening: stale");
        // asked again after a session end (twice at most); resolved never again
        var r9 = new AreaRecord(); var q9 = OpenOn(r9, "K"); AIBaseAreaAsk.Close(r9, AIBaseAreaAsk.StSessionEnd);
        var v9 = V(Claude2); var rg9 = AIBaseAreaRules.Range(m, v9.Base);
        var again = AIBaseAreaAsk.Pick(m, v9, rg9, null, r9.Asks);
        OpenOn(r9, "K"); AIBaseAreaAsk.Close(r9, AIBaseAreaAsk.StSessionEnd);
        var third = AIBaseAreaAsk.Pick(m, v9, rg9, null, r9.Asks);
        Program.Check(again.Count == 1 && q9.Times == 2 && r9.Asks.Count == 1 && third.Count == 0 && AIBaseAreaAsk.Pick(m, v9, rg9, null, new List<AreaAsk> { new AreaAsk { Why = "unsure", State = "resolved", X0 = q9.X0, Y0 = q9.Y0, X1 = q9.X1, Y1 = q9.Y1, N = q9.N } }).Count == 0,
            "BASEAREAASK closing: a place closed by a session end is asked once more (one entry, times 2), not a third time; a resolved place never again");
    }

    static void Limits()
    {
        var a = Base(rails: false); var m = AIBaseAreaMap.Build(a);
        string A = At(m, 0, 0).id, B = At(m, 8, 1).id, T = At(m, -20, 0).id;
        // the judge took the base room alone: B (chest) and T (laid floor) dropped (차례 2), T also unsure here would be 차례 3
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + A + "\"],\"unsure\":[]}");
        var picks = AIBaseAreaAsk.Pick(m, v, AIBaseAreaRules.Range(m, v.Base), null, null);
        Program.Check(picks.Count == 2 && picks.All(p => p.Order == 2 && p.Why == "dropped") && picks.Select(p => p.Zone.id).OrderBy(x => x).SequenceEqual(new[] { B, T }.OrderBy(x => x)),
            "BASEAREAASK limits: the zones of a person's trace a door joins to the base's, left out by the judge, are asked (차례 2), two at a time");
        var open = new List<AreaAsk> { new AreaAsk { State = "open", Why = "x" } };
        Program.Check(AIBaseAreaAsk.Pick(m, v, AIBaseAreaRules.Range(m, v.Base), null, open).Count == 0, "BASEAREAASK limits: none while a question is open (one set at a time)");
        // 차례 6: much changed against an llm record of the same point — asked; against a stand-in record (검수 L4) or another point, not
        var full = AIBaseAreaRules.Check(m, "{\"base\":[\"" + A + "\",\"" + B + "\",\"" + T + "\"]}");
        var prevLlm = AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, full.Base), full, "claude", "", 1);
        prevLlm.MapVer = AIBaseAreaMap.MapVer;   // 가상 벽 검수 사소 8: a record of this map (a no-gap record of before asks nothing — BASEAREAGAP changed)
        var prevFb = AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, full.Base, "fallback"), null, "", "", 1);
        var small = AIBaseAreaRules.Check(m, "{\"base\":[\"" + A + "\"],\"unsure\":[\"" + B + "\",\"" + T + "\"]}");
        var rs = AIBaseAreaRules.Range(m, small.Base);
        bool changed = AIBaseAreaAsk.Strange(m, small, rs, prevLlm).Exists(p => p.Order == 6 && p.Why == "changed");
        bool notFb = !AIBaseAreaAsk.Strange(m, small, rs, prevFb).Exists(p => p.Order == 6);
        prevLlm.X = 9; bool notOther = !AIBaseAreaAsk.Strange(m, small, rs, prevLlm).Exists(p => p.Order == 6);
        Program.Check(changed && notFb && notOther, "BASEAREAASK limits (차례 6, 검수 L4): a range much smaller than the llm record of this point is asked; not against a stand-in record nor another point's");
    }

    static void Rails()
    {
        var withRails = Base(rails: true); var mr = AIBaseAreaMap.Build(withRails);
        var noRails = Base(rails: false); var mn = AIBaseAreaMap.Build(noRails);
        var tr = At(mr, -20, 0); var tn = At(mn, -20, 0);
        var fr = BaseAreaV2Tests.OldFallback(mr, out _); var fn = BaseAreaV2Tests.OldFallback(mn, out _);
        Program.Check(tr.floor == 35 && tr.railFloor == 35 && !tr.HumanNoRail && tr.Human && tn.HumanNoRail && !fr.Zones.Contains(tr.id) && fn.Zones.Contains(tn.id),
            "BASEAREAASK rails (5장, 검수 L3): a tunnel laid with rails is no person's zone for the mod's rules — not in the stand-in (it is when the same floor is no rail); the judge's Human is unchanged");
        string A = At(mr, 0, 0).id;
        var vr = AIBaseAreaRules.Check(mr, "{\"base\":[\"" + A + "\",\"" + At(mr, 8, 1).id + "\"],\"unsure\":[\"" + tr.id + "\"]}");
        var vn = AIBaseAreaRules.Check(mn, "{\"base\":[\"" + At(mn, 0, 0).id + "\",\"" + At(mn, 8, 1).id + "\"],\"unsure\":[\"" + tn.id + "\"]}");
        Program.Check(AIBaseAreaAsk.Pick(mr, vr, AIBaseAreaRules.Range(mr, vr.Base), null, null).Count == 0 && AIBaseAreaAsk.Pick(mn, vn, AIBaseAreaRules.Range(mn, vn.Base), null, null).Count == 1,
            "BASEAREAASK rails: an unsure rail tunnel is not asked (35 tiles of rail floor are no person's trace); the same tunnel with plain floor is (차례 3)");
        string t1 = AreaInput.Write(withRails), t0 = AreaInput.Write(noRails);
        bool back = AreaInput.TryRead(t1, out var rb, out _);
        Program.Check(back && rb.rails.Count == 35 && AreaInput.Write(rb) == t1 && !t0.Contains("rails") && t1.Contains("\"rails\":[[-40,0],") && AIBaseAreaMap.MapHash(withRails) == AIBaseAreaMap.MapHash(noRails)
                      && AIBaseAreaMap.Prompt(mr, null) == AIBaseAreaMap.Prompt(mn, null),
            "BASEAREAASK rails: area-input rails written and read back (only when there are some: an input with none is written as before); the hash and the judge's text do not change (rev 4)");
    }

    static void Pins()
    {
        var a = Base(rails: false, cave: true); var m = AIBaseAreaMap.Build(a);
        var A = At(m, 0, 0); var B = At(m, 8, 1); var C = At(m, 30, 0);
        var llmAB = AIBaseAreaRules.Range(m, new[] { A.id, B.id });
        var llmA = AIBaseAreaRules.Range(m, new[] { A.id });
        var drop = new AreaPins(); drop.PinZone(B.tiles, false, "호스트", 1);
        var add = new AreaPins(); add.PinZone(B.tiles, true, "호스트", 1);
        var w = new List<string>();
        var r1 = AIBaseAreaRules.ApplyPins(m, llmAB, drop, w); var r2 = AIBaseAreaRules.ApplyPins(m, llmA, add, w);
        Program.Check(!r1.Inside.Contains((8, 1)) && r1.Inside.Contains((0, 0)) && r2.Inside.Contains((8, 1)) && r2.Source == "llm" && r1.Zones.SequenceEqual(new[] { A.id }) && w.Count == 0
                      && AIBaseAreaRules.ApplyPins(m, llmA, new AreaPins(), w) == llmA,
            "BASEAREAASK pins (6.5): the host's drop wins over the judge's B, the host's add puts B in over a judgement without it; no pins: the range as it is");
        var both = new AreaPins(); both.PinZone(B.tiles, true, "호스트", 1); both.PinZone(B.tiles, false, "호스트", 2);
        var baseDrop = new AreaPins(); baseDrop.PinZone(A.tiles, false, "호스트", 1);
        var caveAdd = new AreaPins(); caveAdd.PinZone(C.tiles, true, "호스트", 1);
        var w2 = new List<string>(); var w3 = new List<string>();
        var r3 = AIBaseAreaRules.ApplyPins(m, llmAB, both, null); var r4 = AIBaseAreaRules.ApplyPins(m, llmA, baseDrop, w2); var r5 = AIBaseAreaRules.ApplyPins(m, llmA, caveAdd, w3);
        Program.Check(both.Add.Count == 0 && both.Drop.Count > 0 && !r3.Inside.Contains((8, 1)) && !r4.Inside.Contains((0, 0)) && r4.Zones.Count == 0 && w2.Count == 0 && C.Wide && !r5.Inside.Contains((30, 0)) && w3.Single().Contains("넓은 구역"),
            "BASEAREAASK pins: the host's last word wins (add then drop: drop); on a map with no core room (map version 1) the base point's zone is dropped as any (no warning); a wide zone takes no add (a warning)");
        // the pinned room joined to the big cave through a hole in its wall: the zone is not more than half pinned — not put in, warned
        var holed = Base(rails: false, cave: true, hole: true); var mh = AIBaseAreaMap.Build(holed);
        var w4 = new List<string>();
        var r6 = AIBaseAreaRules.ApplyPins(mh, AIBaseAreaRules.Range(mh, new[] { At(mh, 0, 0).id }), add, w4);
        Program.Check(At(mh, 8, 1) == At(mh, 30, 0) && !r6.Inside.Contains((8, 1)) && w4.Count == 1 && w4[0].Contains("붙음"),
            "BASEAREAASK pins (재검수 N4): the pinned room joined to a cave through a hole is no longer put in (its zone is not more than half pinned), with a warning");
        // the shape kept: the room a little changed (a tile walled) still more than half pinned → in
        var moved = Base(rails: false, cave: true); moved.Set(10, 2, 'B'); var mm = AIBaseAreaMap.Build(moved);
        Program.Check(AIBaseAreaRules.ApplyPins(mm, AIBaseAreaRules.Range(mm, new[] { At(mm, 0, 0).id }), add, null).Inside.Contains((8, 1)),
            "BASEAREAASK pins: by zone — the host's room a little changed since is still put in");
    }

    static void Dug()
    {
        var a = Base(rails: false); var m = AIBaseAreaMap.Build(a);
        var A = At(m, 0, 0);
        var p = new AreaPins();
        var runs = new List<(int y, int x0, int x1)> { (5, 0, 0), (6, 0, 0) };
        bool first = p.PinTiles(runs, "dig:d1", 1), again = p.PinTiles(runs, "dig:d1", 2);
        bool join = p.PinTiles(new List<(int y, int x0, int x1)> { (6, 1, 2) }, "dig:d1", 3);
        Program.Check(first && !again && join && p.AddTiles.Count == 1 && p.AddTiles[0].Runs.SequenceEqual(new[] { (5, 0, 0), (6, 0, 2) }) && p.DugTiles().Count == 4,
            "BASEAREAASK dug (6.6): PinTiles is idempotent (the same tiles twice: no change), the runs of one job merged (no overlap)");
        // the dug tiles laid on the range tile by tile; the edge counted again with the live codes (the map still says wall there)
        var live = new Dictionary<(int, int), char> { [(0, 5)] = '.', [(0, 6)] = '.', [(1, 6)] = '.', [(2, 6)] = '.' };
        char Code(int x, int y) => live.TryGetValue((x, y), out var c) ? c : a.At(x, y);
        var r = AIBaseAreaRules.ApplyPins(m, AIBaseAreaRules.Range(m, new[] { A.id }), p, null, Code);
        Program.Check(r.Inside.Contains((0, 6)) && r.Inside.Contains((2, 6)) && !r.Edge.Contains((0, 5)) && !r.Edge.Contains((0, 6)) && r.Edge.Contains((0, 7)) && r.Edge.Contains((3, 6)) && r.Edge.Contains((-1, 5)),
            "BASEAREAASK dug: the dug tiles are inside (not edge), the walls past them are the new edge (codeAt: the live codes)");
        // the host's drop wins over a dug tile
        var p2 = new AreaPins(); p2.PinTiles(runs, "dig:d1", 1); p2.PinZone(new[] { (0, 6) }, false, "호스트", 2);
        var r2 = AIBaseAreaRules.ApplyPins(m, AIBaseAreaRules.Range(m, new[] { A.id }), p2, null, Code);
        Program.Check(r2.Inside.Contains((0, 5)) && !r2.Inside.Contains((0, 6)), "BASEAREAASK dug: a tile the host dropped is not put in though it was dug (the drop wins)");
        // laid again after a rejudge (the same pins over a new judgement: the same result); AddTiles at once
        var again2 = AIBaseAreaRules.ApplyPins(m, AIBaseAreaRules.Range(m, new[] { A.id }), p, null, Code);
        var now = AIBaseAreaRules.AddTiles(AIBaseAreaRules.Range(m, new[] { A.id }), runs, Code);
        Program.Check(again2.Inside.SetEquals(r.Inside) && again2.Edge.SequenceEqual(r.Edge) && now.Inside.Contains((0, 6)) && now.Edge.Contains((0, 7)),
            "BASEAREAASK dug: the pins laid over every rejudgement give the same range; AddTiles puts dug tiles in at once");
        var outside = new AreaPins(); outside.PinTiles(new List<(int y, int x0, int x1)> { (100, 0, 0) }, "dig:d2", 1);
        Program.Check(AIBaseAreaRules.ApplyPins(m, AIBaseAreaRules.Range(m, new[] { A.id }), outside, null).Inside.Contains((0, 100)),
            "BASEAREAASK dug (6.9): a dug tile outside the judged window is kept and put in");
    }

    static void Record()
    {
        var a = Base(rails: false); var m = AIBaseAreaMap.Build(a);
        string A = At(m, 0, 0).id, B = At(m, 8, 1).id, T = At(m, -20, 0).id;
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + A + "\",\"" + B + "\"],\"unsure\":[\"" + T + "\"]}");
        var rec = AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, v.Base), v, "claude", "m", 7);
        AIBaseAreaAsk.Open(rec, m, AIBaseAreaAsk.Strange(m, v, AIBaseAreaRules.Range(m, v.Base), null), "claude", 9);
        rec.Pins.PinZone(At(m, 8, 1).tiles, true, "호스트", 9); rec.Pins.PinTiles(new List<(int y, int x0, int x1)> { (5, 0, 1) }, "dig:d1", 9);
        var set = new AIBaseAreaSet(); set.Put(rec);
        string t = set.Write();
        bool ok = AIBaseAreaSet.TryRead(t, out var back); var r = back?.Find("base");
        Program.Check(ok && back.Write() == t && r.R == 64 && r.InnerDoors.SequenceEqual(new[] { (5, 0) }) && r.Zones.Count == 3 && r.Zones.Any(z => z.State == "unsure" && z.Id == T)
                      && r.Asks.Count == 1 && r.Asks[0].Open && r.Asks[0].Cue.Count > 0 && r.Pins.Add.Count > 0 && r.Pins.AddTiles[0].By == "dig:d1" && r.InputFile == "base-area-input-base.json" && r.InputHash == r.MapHash
                      && back.ReadWarnings.Count == 0,
            $"BASEAREAASK record (8.2): r, inner_doors, zones, asks, pins (add · add_tiles), input written and read back the same ({t.Length} chars)");
        // an old file (no new fields) reads; one new field out of shape is dropped alone (a warning); openings stay strict (S1)
        string old = "{\"version\":1,\"bases\":[{\"id\":\"base\",\"x\":0,\"y\":0,\"inside\":[[0,0,1]]}]}";
        bool oldOk = AIBaseAreaSet.TryRead(old, out var os);
        string brokenPins = t.Replace("\"pins\":{\"add\":[[", "\"pins\":{\"add\":[[\"x\",");
        bool bpOk = AIBaseAreaSet.TryRead(brokenPins, out var bp);
        string brokenAsk = t.Replace("\"asks\":[{\"key\":", "\"asks\":[{\"box\":3},{\"key\":");
        bool baOk = AIBaseAreaSet.TryRead(brokenAsk, out var ba);
        Program.Check(oldOk && os.Find("base").Asks.Count == 0 && os.Find("base").Pins.Empty && os.Find("base").R == 0
                      && bpOk && bp.Find("base").Pins.Empty && bp.Find("base").Asks.Count == 1 && bp.ReadWarnings.Single().Contains("pins")
                      && baOk && ba.Find("base").Asks.Count == 1 && ba.ReadWarnings.Single().Contains("asks 한 칸") && !ba.Find("base").Pins.Empty
                      && !AIBaseAreaSet.TryRead(t.Replace("\"inside\":[[", "\"inside\":[[\"x\","), out _),
            "BASEAREAASK record (검수 M6): an old file reads (no new fields); a broken pins or one broken question is dropped alone with a warning, the rest kept; a broken inside still fails the read");
        // a later judgement of the same point keeps the questions and the pins; of another point not
        var rec2 = AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, v.Base), v, "claude", "m", 8);
        back.Put(rec2);
        var moved = AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, v.Base), v, "claude", "m", 9); moved.X = 50;
        var b2 = new AIBaseAreaSet(); b2.Put(rec); b2.Put(moved);
        Program.Check(back.Find("base").Asks.Count == 1 && !back.Find("base").Pins.Empty && b2.Find("base").Asks.Count == 0 && b2.Find("base").Pins.Empty,
            "BASEAREAASK record (검수 M6): a rejudgement of the same base point keeps asks and pins (Put); a moved base starts without them");
    }

    static void Says()
    {
        var two = new List<AreaAsk> { Ask("①", "밭 공간"), Ask("②", "화분 자리") };
        two[0].Place = "코어에서 북쪽으로 25칸쯤, 밭 10칸 있는 작은 공간"; two[0].More = "문 없음, 벽 하나 너머 큰 굴, CoralRoot 10";
        var drop = AIBaseAreaAsk.Classify("@Claude ①은 빼", two); var both = AIBaseAreaAsk.Classify("@Claude ①은 넣고 ②는 빼", two); var put = AIBaseAreaAsk.Classify("@Claude 1번 넣어", two);
        string d = AIBaseAreaAsk.Received(drop, "@Claude ①은 빼"), b = AIBaseAreaAsk.Received(both, "@Claude ①은 넣고 ②는 빼"), p = AIBaseAreaAsk.Received(put, "@Claude 1번 넣어");
        var ex = AIBaseAreaAsk.Explain(two[0]);
        Program.Check(d == "①은 빼라는 말 받았어. 기지 범위 다시 정할게" && b == "①·② 답 받았어. 기지 범위 다시 정할게" && p == "①은 넣으라는 말 받았어. 기지 범위 다시 정할게"
                      && ex[0] == "①은 코어에서 북쪽으로 25칸쯤, 밭 10칸 있는 작은 공간이야." && ex[1] == two[0].More && ex.All(l => l.Length <= 80),
            $"BASEAREAASK says (재검수 N2): the line on an answer ('{d}' · '{b}') and the mod's own ask-back answer ('{ex[0]}')");
    }

    // ------------------------------------------------------------------ C2 검수 반영 (review-s4-c2.md)

    static void Review()
    {
        // M1: the cues of real questions (a bedroom east of the base, a field north, the range changed)
        var a = Base(rails: false); Obj(a, "Bed", "bed", 9, -1); var m = AIBaseAreaMap.Build(a);
        var east = At(m, 8, 1);
        var rec = new AreaRecord();
        var opened = AIBaseAreaAsk.Open(rec, m, new List<AskPick> { new AskPick { Order = 3, Why = "unsure", Zone = east, X0 = east.x0, Y0 = east.y0, X1 = east.x1, Y1 = east.y1, N = east.Area },
                                                                  new AskPick { Order = 6, Why = "changed", X0 = -5, Y0 = -5, X1 = 5, Y1 = 5, N = 81, Prev = 300 } }, "claude", 1);
        var field = Ask("①", "밭 공간", "밭공간", "밭 자리", "북쪽 밭");
        var two = new List<AreaAsk> { field, Ask("②", "상자 방", "상자방", "상자 자리", "동쪽 상자", "동쪽 창고") };
        var one = new List<AreaAsk> { Ask("①", "밭 공간", "밭공간", "밭 자리", "북쪽 밭") };
        string[] other =
        {
            "@Claude 그 방향 아니야", "@Claude 그 방법 말고 아니 저걸로", "@Claude 기지 범위 안에 있는 돌 빼 줘", "@Claude 이 범위에 상자 넣어", "@Claude 밭 자리에 씨앗 넣어 줘",
            "@Claude 상자 자리에 넣어", "@Claude 1번 상자에 넣어 줘", "@Claude 2번 문으로 가서 빼 와", "@Claude 북쪽 밭에 물 줘", "@Claude 동쪽 창고에 넣어 줘", "@Claude 거기에 상자 넣어",
            "@Claude 그 자리에서 기다려", "@Claude 기지 범위 다시", "@Claude 밭 공간으로 가서 수확해", "@Claude 첫 번째 상자에 넣어",
        };
        string[] answer = { "@Claude ①은 빼", "@Claude 1번은 넣고 2번은 빼", "@Claude 북쪽 밭은 기지야", "@Claude 동쪽 창고 넣어", "@Claude 밭 공간은 필요 없어" };
        var bad = new List<string>();
        foreach (var s in other)
        {
            var k2 = AIBaseAreaAsk.Classify(s, two).Kind; if (k2 != AskHeardKind.Other) bad.Add(s + "→" + k2);
            var k1 = AIBaseAreaAsk.Classify(s, one).Kind; if (k1 != AskHeardKind.Other) bad.Add(s + "(하나)→" + k1);
            var kr = AIBaseAreaAsk.Classify(s, opened).Kind; if (kr != AskHeardKind.Other) bad.Add(s + "(침실·범위)→" + kr);
        }
        foreach (var s in answer) { var k = AIBaseAreaAsk.Classify(s, two).Kind; if (k != AskHeardKind.Answer) bad.Add(s + "→" + k); }
        var bedroom = AIBaseAreaAsk.Classify("@Claude 동쪽 침실 넣어", opened); var rangeOk = AIBaseAreaAsk.Classify("@Claude 기지 범위 맞아", opened);
        if (bedroom.Kind != AskHeardKind.Answer || bedroom.Refs.Single() != opened[0]) bad.Add("동쪽 침실 넣어(만든 질문)→" + bedroom.Kind);
        if (rangeOk.Kind != AskHeardKind.Answer || rangeOk.Refs.Single() != opened[1]) bad.Add("기지 범위 맞아→" + rangeOk.Kind);
        if (AIBaseAreaAsk.Classify("@Claude 거기 기지 맞아", one).Kind != AskHeardKind.Answer) bad.Add("거기 기지 맞아");
        if (AIBaseAreaAsk.Classify("@Claude 거기가 어디?", one).Kind != AskHeardKind.AskBack) bad.Add("거기가 어디?");
        if (AIBaseAreaAsk.Classify("@Claude 그 방이야", one).Kind != AskHeardKind.Other) bad.Add("그 방이야(판정 말 없음)");
        // C2 2차 N1 (HEAD 결정): a place word followed by anything but a particle or a verdict is no pointer
        foreach (var s in new[] { "@Claude 동쪽 창고 상자에 철 넣어 줘", "@Claude 북쪽 밭 씨앗 넣어 줘", "@Claude 동쪽 창고 정리하고 필요 없는 건 빼", "@Claude 동쪽 침실 침대 옆에 상자 넣어",
                                  "@Claude 기지 상자에 다 넣어 줘", "@Claude 1번 상자랑 2번 상자에 넣어", "@Claude 다 했어?", "@Claude 그 자리 맞아",
                                  "@Claude 다 어디 갔어?", "@Claude 모두 어디 있어?", "@Claude 다 넣어 줘", "@Claude 전부 빼", "@Claude 동쪽 창고는 철만 넣어", "@Claude 다 넣어", "@Claude 모두 빼",
                                  "@Claude 동쪽 창고 맞은편에 상자 넣어", "@Claude 동쪽 창고 아니고 서쪽 창고에 넣어", "@Claude 모두 기지야?" })
        {
            var k2 = AIBaseAreaAsk.Classify(s, two).Kind; if (k2 != AskHeardKind.Other) bad.Add(s + "→" + k2);
            var kr = AIBaseAreaAsk.Classify(s, opened).Kind; if (kr != AskHeardKind.Other) bad.Add(s + "(침실·범위)→" + kr);
        }
        // C2 2차 N2 (HEAD 결정): lists of numbers and 다 · 모두 · 전부 — both questions
        foreach (var s in new[] { "@Claude 1번, 2번 다 빼", "@Claude 1번 2번 빼", "@Claude 1번이랑 2번은 넣어", "@Claude ①하고 ②는 기지야", "@Claude 1번과 2번 다 넣어",
                                  "@Claude 1, 2번 빼", "@Claude 1,2번 다 넣어", "@Claude ①②는 빼", "@Claude 1이랑 2번은 넣어", "@Claude 다 맞아", "@Claude 모두 기지야" })
        {
            var hd = AIBaseAreaAsk.Classify(s, two);
            if (hd.Kind != AskHeardKind.Answer || hd.Refs.Count != 2) bad.Add(s + "→" + hd.Kind + "/" + hd.Refs.Count);
        }
        var oneOfTwo = AIBaseAreaAsk.Classify("@Claude 2번은 빼고 1번 어디야?", two);
        if (oneOfTwo.Kind != AskHeardKind.AskBack || oneOfTwo.Refs.Count != 2) bad.Add("2번은 빼고 1번 어디야?→" + oneOfTwo.Kind);
        if (AIBaseAreaAsk.Classify("@Claude 1번 어디?", two).Kind != AskHeardKind.AskBack) bad.Add("1번 어디?(답 예시의 되묻기)");
        var store = AIBaseAreaAsk.Classify("@Claude 동쪽 창고는 넣어", two); if (store.Kind != AskHeardKind.Answer || store.Refs.Single() != two[1]) bad.Add("동쪽 창고는 넣어→" + store.Kind);
        if (AIBaseAreaAsk.Classify("@Claude 1번 넣어", two).Refs.Single() != two[0]) bad.Add("1번 넣어(답 예시)");
        Program.Check(bad.Count == 0 && opened[0].Cue.Contains("동쪽 침실") && opened[1].Cue.SequenceEqual(new[] { "기지 범위" }),
            $"BASEAREAASK 검수 M1: {other.Length} more common @lines are 'other' (그 방향, 기지 범위 안에, 밭 자리에, 1번 상자에 …); real answers still answers (①은 빼, 동쪽 침실 넣어, 기지 범위 맞아, 거기 기지 맞아); 2차 N1 (동쪽 창고 상자에 철 넣어 줘 … other) · N2 (1번, 2번 다 빼 · 1번 2번 빼 · 1번이랑 2번은 넣어 · 다 넣어: both) ({string.Join(" | ", bad)})");

        // M2: the same place by box and size, whatever kind — asked unsure, answered '빼', judged out (now 'dropped'): not asked again
        var b = Base(rails: false); var mb = AIBaseAreaMap.Build(b); var bz = At(mb, 8, 1); string A = At(mb, 0, 0).id, T = At(mb, -20, 0).id;
        AskPick PB(int order, string why) => new AskPick { Order = order, Why = why, Zone = bz, X0 = bz.x0, Y0 = bz.y0, X1 = bz.x1, Y1 = bz.y1, N = bz.Area };
        var r1 = new AreaRecord();
        AIBaseAreaAsk.Open(r1, mb, new List<AskPick> { PB(3, "unsure") }, "claude", 1);
        AIBaseAreaAsk.Heard(r1, "claude", "@Claude ①은 빼", 0, 0, 2);
        var vOut = AIBaseAreaRules.Check(mb, "{\"base\":[\"" + A + "\",\"" + T + "\"],\"unsure\":[]}");
        var rgOut = AIBaseAreaRules.Range(mb, vOut.Base);
        bool nowDropped = AIBaseAreaAsk.Strange(mb, vOut, rgOut, null).Exists(p => p.Zone == bz && p.Why == "dropped");
        AIBaseAreaAsk.Settle(r1, mb, vOut, rgOut, null);
        var after = AIBaseAreaAsk.Pick(mb, vOut, rgOut, null, r1.Asks);
        // the other way: asked as dropped, answered, judged unsure (twice)
        var r2 = new AreaRecord();
        AIBaseAreaAsk.Open(r2, mb, new List<AskPick> { PB(2, "dropped") }, "claude", 1);
        AIBaseAreaAsk.Heard(r2, "claude", "@Claude ①은 빼", 0, 0, 2);
        var vU = AIBaseAreaRules.Check(mb, "{\"base\":[\"" + A + "\",\"" + T + "\"],\"unsure\":[\"" + bz.id + "\"]}");
        var rgU = AIBaseAreaRules.Range(mb, vU.Base);
        AIBaseAreaAsk.Settle(r2, mb, vU, rgU, null); AIBaseAreaAsk.Heard(r2, "claude", "@Claude ①은 빼", 0, 0, 3); AIBaseAreaAsk.Settle(r2, mb, vU, rgU, null);
        var after2 = AIBaseAreaAsk.Pick(mb, vU, rgU, null, r2.Asks);
        Program.Check(nowDropped && r1.Asks.Single().State == "resolved" && after.Count == 0 && r2.Asks.Single().State == "answered" && after2.Count == 0,
            "BASEAREAASK 검수 M2: a place answered is not asked again as another kind (unsure → answered → judged out as dropped: none; dropped → answered → still unsure: none)");
        // a zone the host pinned is not asked (put in, judged out; dropped, judged unsure; a wide one dropped)
        var pinIn = new AreaPins(); pinIn.PinZone(bz.tiles, true, "호스트", 1);
        var vNo = AIBaseAreaRules.Check(mb, "{\"base\":[\"" + A + "\",\"" + At(mb, -20, 0).id + "\"],\"unsure\":[]}");
        var withPins = AIBaseAreaAsk.Pick(mb, vNo, AIBaseAreaRules.Range(mb, vNo.Base), null, null, pinIn);
        var without = AIBaseAreaAsk.Pick(mb, vNo, AIBaseAreaRules.Range(mb, vNo.Base), null, null);
        var pinOut = new AreaPins(); pinOut.PinZone(bz.tiles, false, "호스트", 1);
        var dropAsk = AIBaseAreaAsk.Pick(mb, vU, rgU, null, null, pinOut);
        Program.Check(withPins.Count == 0 && without.Count == 1 && without[0].Zone == bz && dropAsk.Count == 0,
            "BASEAREAASK 검수 M2: a zone the host put in (judged out) or took out (judged unsure) is decided — not asked; without the pins it is");

        // L1 seconds · L2 kept · L3 numbers · L4 places
        var r3 = new AreaRecord(); var q3 = Ask("①"); q3.Unix = 1_794_000_000; r3.Asks.Add(q3);
        int notYet = AIBaseAreaAsk.Expire(r3, 1_794_000_000 + 86_399), now = AIBaseAreaAsk.Expire(r3, 1_794_000_000 + 86_400);
        var r4 = new AreaRecord();
        for (int i = 0; i < 40; i++) r4.Asks.Add(new AreaAsk { Key = "k" + i, State = "resolved", Unix = i, X0 = i * 10, X1 = i * 10 + 1, N = 4 });
        AIBaseAreaAsk.Open(r4, mb, new List<AskPick> { new AskPick { Order = 2, Why = "dropped", Zone = bz, X0 = bz.x0, Y0 = bz.y0, X1 = bz.x1, Y1 = bz.y1, N = bz.Area } }, "claude", 100);
        var s4 = new AIBaseAreaSet(); var rr = AIBaseAreaRules.Record(mb, rgU, vU, "claude", "", 1); rr.Asks.Add(new AreaAsk { Key = "k", State = "open", X1 = 1, N = 4 }); s4.Put(rr);
        string t4 = s4.Write().Replace("\"times\":0", "\"times\":\"2\"");
        AIBaseAreaSet.TryRead(t4, out var b4);
        var pp = new AreaPins(); pp.PinZone(bz.tiles, true, "호스트", 1); pp.PinZone(bz.tiles, false, "호스트", 2); pp.PinZone(bz.tiles, true, "호스트", 3); pp.PinZone(new[] { (0, 0) }, false, "호스트", 4);
        Program.Check(AIBaseAreaAsk.OpenSec == 86_400 && notYet == 0 && now == 1 && r4.Asks.Count == 30 && r4.Asks.Exists(x => x.Open) && !r4.Asks.Exists(x => x.Key == "k0")
                      && b4.Find("base").Asks.Count == 0 && b4.ReadWarnings.Any(w => w.Contains("asks 한 칸")) && pp.Places == 2,
            "BASEAREAASK 검수 L1~L4: a question closes a day (86,400 s) after it opened, unix in seconds as the record; a base keeps 30 questions (the oldest closed go); a question whose times is not a number is dropped (not read as 0); pinning the same place again is not one more place");
    }

    // nothing in the mod calls the C2 code yet (C5 · C6 · C7 wire it)
    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        var names = new[] { "AIBaseAreaAsk", "AreaAsk", "AreaPins", "AreaTileRuns", "AreaZoneSum", "AreaRecordExtra", "AreaTileGroup", "AskPick", "AskHeard", "AskHeardKind", "ApplyPins", "HumanNoRail" };
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f);
            if (name == "AIBaseAreaAsk.cs" || name == "AIBaseAreaRules.cs" || name == "AIBaseAreaMap.cs" || name == "AIBaseAreaWatch.cs" || name == "AIBaseAreaStop.cs" || name == "AIBaseAreaRecheck.cs") continue;   // the stop rules (Core) close the questions; the recheck (Core) names zones in words   // C3: the watch (Core) reads the pins
            string s = Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            foreach (var t in names) if (Regex.IsMatch(s, @"\b" + t + @"\b")) users.Add(name + ":" + t);
        }
        Program.Check(users.Count > 0 && users.TrueForAll(u => u.StartsWith("AIBaseArea.cs:", StringComparison.Ordinal)),
            $"BASEAREAASK wiring (C5): the asking rules, pins and record parts are used by AIBaseArea.cs alone (NotesFor, ApplyPins, Close; asking is C6) — {string.Join(",", users)}");
    }
}
