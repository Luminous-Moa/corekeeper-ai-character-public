// BaseAreaStopTests — 기지설계-초반-지연 묶음 4 (2026-11-29): the host's answers with no number (a bare '빼': the one question it fits,
// else the mod asks which — nothing changed), a line about the base range that is no answer marked so the upper LLM does not say it
// was applied, the questions numbered '1번' (the chat font has no ①), and the recognition stopped for real (사용자 결정 "인식 그만해
// 명령도 실제 기능 정지로 하자"): what a stopped world still judges (Core/AIBaseAreaStop.cs), the state in base-areas.json, the words,
// the game wiring (AIBaseArea, AIBaseAreaStopApply, AIPlanner.ApplyBase) from the sources.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class BaseAreaStopTests
{
    public static void Run() { Bare(); Marks(); Numbers(); Stop(); File(); Words(); Wiring(); MovedWords(); }

    static void Check(bool ok, string what) => Program.Check(ok, "BASEAREASTOP " + what);

    // T2 while stopped: back to the point of the record — its range is kept and the line says so; a new point has no range
    static void MovedWords()
    {
        string kept = AIBaseAreaStop.MovedLine(0, 0, 469), none = AIBaseAreaStop.MovedLine(5, 5, -1);
        Check(kept.Contains("base (0,0) keeps the range of its record (469 tiles)") && !kept.Contains("has no range") && none.Contains("base (5,5) has no range until '/ai base 범위 다시'")
              && Src("AIBaseArea.cs").Contains("Log(AIBaseAreaStop.MovedLine(x, y, old != null && old.X == x && old.Y == y ? RangeOf(Main)?.Inside.Count ?? -1 : -1));"),
            $"T2 stopped: back to the record's point the range is kept ({kept}); a new point has none ({none})");
    }
    static AreaAsk Q(string no, string why, string shortName, params string[] cue)
    {
        var a = new AreaAsk { No = no, Why = why, Short = shortName, Place = shortName, State = AIBaseAreaAsk.StOpen, By = "claude", Key = "k" + no, X0 = 0, Y0 = 0, X1 = 1, Y1 = 1, N = 4 };
        a.Cue.AddRange(cue); return a;
    }
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return System.IO.File.Exists(p) ? System.IO.File.ReadAllText(p).Replace("\r\n", "\n") : ""; }

    static void Bare()
    {
        var endless = Q("1번", "endless", "끝없이 넓은 굴"); var unsure = Q("2번", "unsure", "북쪽 방", "북쪽 방");
        var two = new List<AreaAsk> { endless, unsure };
        var h1 = AIBaseAreaAsk.Classify("@Claude 빼", two);
        Check(h1.Kind == AskHeardKind.Unsure && h1.Refs.Count == 2, "① 1번 endless · 2번 unsure open + '@Claude 빼' (the 11-29 line): Unsure — both fit, the mod asks which");
        var h2 = AIBaseAreaAsk.Classify("@Claude 빼", new List<AreaAsk> { endless });
        Check(h2.Kind == AskHeardKind.Answer && h2.Refs.Single() == endless, "② endless alone + '빼': the answer to it");
        var h3 = AIBaseAreaAsk.Classify("@Claude 넣어", new List<AreaAsk> { unsure });
        Check(h3.Kind == AskHeardKind.Answer && h3.Refs.Single() == unsure, "③ unsure alone + '넣어': the answer to it");
        var bad = new List<string>();
        foreach (var s in new[] { "@Claude 상자 빼 줘", "@Claude 다 넣어 줘", "@Claude 그 자리 맞아", "@Claude 응", "@Claude 기지 상자에 넣어 줘" })
        { var k = AIBaseAreaAsk.Classify(s, two).Kind; if (k != AskHeardKind.Other) bad.Add(s + "→" + k); }
        Check(bad.Count == 0, $"④ a store order, 'all + put in', a pointing word, a plain yes: no bare answer (other) ({string.Join(" | ", bad)})");
        var keep = AIBaseAreaAsk.Classify("@Claude 그대로 둬", two);
        Check(!AIBaseAreaAsk.Leftover("@Claude 그대로 둬", null) && keep.Kind == AskHeardKind.Unsure && keep.Refs.Count == 2 && AIBaseAreaAsk.Classify("@Claude 그대로 둬", new List<AreaAsk> { endless }).Kind == AskHeardKind.Answer,
            "⑤ '그대로 둬' is a bare answer (둬 a small word); with endless and unsure open both fit → Unsure; endless alone → its answer");
        Check(AIBaseAreaAsk.Classify("@Claude 1번 빼", two).Refs.Single() == endless && AIBaseAreaAsk.Classify("@Claude ①빼", two).Refs.Single() == endless
              && AIBaseAreaAsk.Classify("@Claude 1번 빼", new List<AreaAsk> { Q("①", "unsure", "옛 질문") }).Kind == AskHeardKind.Answer,
            "⑥ '1번 빼' and '①빼' both answer 1번; an old question numbered ① is 1번 too");
        var changed = Q("1번", "changed", "기지 범위", "기지 범위"); var wide = Q("2번", "wide", "큰 굴");
        Check(AIBaseAreaAsk.Classify("@Claude 맞아", new List<AreaAsk> { changed, wide }).Refs.Single() == changed && AIBaseAreaAsk.Classify("@Claude 빼", new List<AreaAsk> { changed, wide }).Refs.Single() == wide,
            "a bare answer goes to the one question it makes sense for: '맞아' to 'the range changed', '빼' to the wide zone");
    }

    static void Marks()
    {
        var two = new List<AreaAsk> { Q("1번", "endless", "끝없이 넓은 굴"), Q("2번", "unsure", "북쪽 방") };
        string stop = "@Claude 기지범위 인식은 그만해도 될 것 같아";
        Check(AIBaseAreaAsk.Classify(stop, two).Kind == AskHeardKind.Other && AIBaseAreaAsk.OtherMark(two, stop) == null,
            "⑩ two questions open + '기지범위 인식은 그만해도 될 것 같아' (the 11-29 line): other, no mark — it goes on as it is (the base field's area_stop)");
        Check(AIBaseAreaAsk.OtherMark(two, "@Claude 상자 빼 줘") == null, "⑪ '상자 빼 줘': no '기지 · 범위' word → no mark");
        string m = AIBaseAreaAsk.OtherMark(two, "@Claude 기지 그 방 어때");
        Check(m != null && m.Contains("범위는 그대로") && m.Contains("base 칸") && m.Contains("area_redo") && m.Contains("1번 끝없이 넓은 굴") && AIBaseAreaAsk.OtherMark(new List<AreaAsk>(), "@Claude 기지 그 방 어때") == null,
            "⑫ open questions + '기지 그 방 어때': marked (not read as an answer, the range as it is, a base order goes in the base field — a look again is area_redo); no question open → no mark");
        Check(AIBaseAreaAsk.OtherMark(two, "@Claude 기지 상자에서 꺼내 줘") != null && AIBaseAreaAsk.OtherMark(two, "@Claude 기지범위 다시 켜") == null,
            "r2: '꺼내' is no stop word (marked); '다시 켜' is (not marked)");
        var which = AIBaseAreaAsk.WhichOne(two, "Claude");
        Check(which.Count >= 1 && which.All(l => l.Length <= 80) && string.Join(" ", which).Contains("1번(끝없이 넓은 굴)이야, 2번(북쪽 방)이야?") && string.Join(" ", which).Contains("'@Claude 1번 빼'") && string.Join(" ", which).Contains("질문한 Claude에게"),
            $"the mod asks which: numbers with their places, the answer form, the member who asked (m5) — {string.Join(" / ", which)}");
        Check(AIBaseAreaAsk.UnsureMark.Contains("범위는 바뀌지 않았음") && AIBaseAreaAsk.UnsureMark.Contains("번호로 알려 주면 반영돼"), "the Unsure mark: the range not changed, say only 'tell the number'");
    }

    static void Numbers()
    {
        var rec = new AreaRecord(); rec.Asks.Add(new AreaAsk { No = "①", State = AIBaseAreaAsk.StOpen, Key = "k", X0 = 0, Y0 = 0, X1 = 1, Y1 = 1, N = 4 });
        var set = new AIBaseAreaSet(); set.Bases.Add(rec);
        string t = set.Write();
        AIBaseAreaSet.TryRead(t, out var back);
        Check(back.Bases[0].Asks[0].No == "1번" && AIBaseAreaAsk.NoOf("②") == "2번" && AIBaseAreaAsk.NoOf("3번") == "3번" && AIBaseAreaAsk.NoDigit("①") == 1 && AIBaseAreaAsk.NoDigit("2번") == 2,
            "⑦ an old record's '①' reads as '1번'; NoDigit takes both");
        var asks = new List<AreaAsk> { Q("1번", "endless", "끝없이 넓은 굴"), Q("2번", "unsure", "북쪽 방") };
        asks[0].N = 7858; asks[0].R = 128; asks[0].Kind = "edge";
        var lines = AIBaseAreaAsk.Lines(asks, "Claude", "claude");
        Check(!string.Join("", lines).Contains("①") && lines.All(l => l.Length <= 80) && lines.Contains(AIBaseAreaAsk.EndlessThen("1번", "Claude")) && AIBaseAreaAsk.EndlessThen("1번", "Claude") == "지금은 그대로 기지로 쳐. 빼려면 '@Claude 1번 빼', 벽을 막았으면 '/ai base 범위 다시'.",
            $"⑧ the lines have no circled number; the endless line says the answer by its number and member — {string.Join(" / ", lines)}");
        var h = AIBaseAreaAsk.Classify("@Claude 1번 빼", asks);
        Check(AIBaseAreaAsk.Received(h, "@Claude 1번 빼") == "1번은 빼라는 말 받았어. 기지 범위 다시 정할게" && AIBaseAreaAsk.NosText(asks) == "1번·2번", "⑨ received: '1번은 빼라는 말 받았어'; numbers joined '1번·2번'");
    }

    static void Stop()
    {
        var st = new AreaStopped { Unix = 100, By = "host" };
        Check(AIBaseAreaStop.Judges(null, JudgeWhy.Changed) && AIBaseAreaStop.Judges(null, JudgeWhy.Moved) && AIBaseAreaStop.Watches(null) && AIBaseAreaStop.Asks(null),
            "not stopped: every judgement, the watch, the questions");
        Check(!AIBaseAreaStop.Judges(st, JudgeWhy.Changed) && !AIBaseAreaStop.Judges(st, JudgeWhy.HostAnswer) && !AIBaseAreaStop.Judges(st, JudgeWhy.Moved) && !AIBaseAreaStop.Judges(st, JudgeWhy.First)
              && AIBaseAreaStop.Judges(st, JudgeWhy.First, oldRev: true) && AIBaseAreaStop.Judges(st, JudgeWhy.HostAgain) && AIBaseAreaStop.Judges(st, JudgeWhy.Test) && !AIBaseAreaStop.Watches(st) && !AIBaseAreaStop.Asks(st),
            "stopped: no T1 · T2 · T3 · T4a, no watch, no question; a record of an older rev once on entering (사용자 결정 ①), '/ai base 범위 다시' once (②), a move not (③)");
        var rec = new AreaRecord(); rec.Asks.Add(new AreaAsk { No = "1번", State = AIBaseAreaAsk.StOpen }); rec.Asks.Add(new AreaAsk { No = "2번", State = AIBaseAreaAsk.StResolved });
        int n = AIBaseAreaStop.CloseAsks(rec);
        Check(n == 1 && rec.Asks[0].State == AIBaseAreaStop.StStopped && !rec.Asks[0].Open && rec.Asks[1].State == AIBaseAreaAsk.StResolved
              && AIBaseAreaAsk.Expire(rec, long.MaxValue / 2) == 0,
            "the stop closes the open questions as 'stopped' (closed: Expire passes them), the others as they were");
    }

    static void File()
    {
        var set = new AIBaseAreaSet(); set.Bases.Add(new AreaRecord { Id = "base", Disk = true });
        string off = set.Write();
        set.Stopped = new AreaStopped { Unix = 1795900000, By = "claude" };
        string on = set.Write();
        bool ok = AIBaseAreaSet.TryRead(on, out var back); AIBaseAreaSet.TryRead(off, out var back0);
        Check(!off.Contains("stopped") && on.Contains("\"stopped\":{\"unix\":1795900000,\"by\":\"claude\"}") && ok && back.Stopped != null && back.Stopped.Unix == 1795900000 && back.Stopped.By == "claude" && back0.Stopped == null && back.Write() == on,
            "base-areas.json: 'stopped' written only when stopped, read back (the world stays stopped after leaving and entering)");
        AIBaseAreaSet.TryRead(on.Replace("\"stopped\":{\"unix\":1795900000,\"by\":\"claude\"}", "\"stopped\":7"), out var badRead);
        Check(badRead != null && badRead.Stopped == null && badRead.ReadWarnings.Exists(w => w.Contains("stopped")), "a 'stopped' out of shape reads as on, with a warning");
    }

    static void Words()
    {
        var l = AIBaseAreaStop.StoppedLines(3, 241, false);
        Check(l.All(x => x.Length <= 80) && string.Join(" ", l).Contains("구역 3개 241칸") && string.Join(" ", l).Contains("/ai base 범위 켜기") && AIBaseAreaStop.StoppedLines(0, 0, true)[0].Contains("이미"),
            $"the stop's lines: the range kept (zones, tiles), how to start again — {string.Join(" / ", l)}");
        string r = AIBaseAreaStop.RefusedLine(AIBaseAreaStop.Stop, AIBaseAreaStop.RefusedWhy(false, false, false));
        Check(r.Length <= 80 && r.Contains("적용 안 됐어(지시에 기지·범위 말 없음)") && r.Contains("/ai base 범위 멈춤") && AIBaseAreaStop.RefusedLine(AIBaseAreaStop.Start, "x").Contains("/ai base 범위 켜기")
              && AIBaseAreaStop.RefusedWhy(true, false, false) == "답이 그 지시를 따르지 않음" && AIBaseAreaStop.RefusedWhy(false, true, true) == "그 지시로 이미 한 번 적용함"
              && Src("AIBaseAreaStopApply.cs").Contains("if (act == AIBaseAreaStop.Stop ? AIBaseArea.RecognitionStopped : AIBaseArea.RecognitionOn)"),
            $"M4-4: a refused area_stop is said at once by the mod with the host's command — {r}");
        string note = AIBaseAreaStop.Note(new AreaStopped { Unix = 0, By = "host" }, 600);
        Check(note.StartsWith(" · 인식 멈춤(10분 전 호스트가 멈춤") && note.Contains("area_start") && AIBaseAreaStop.Note(null, 0) == "", "the report's area tail while stopped (how to start again); none when on");
        string redo = AIBaseAreaStop.RefusedLine(AIBaseAreaStop.Redo, AIBaseAreaStop.RefusedWhy(false, false, false));
        Check(redo.Length <= 80 && redo.StartsWith("기지 범위 다시 보기는 적용 안 됐어(지시에 기지·범위 말 없음)") && redo.Contains("/ai base 범위 다시로 할 수 있어"), $"a refused area_redo: said with the host's command — {redo}");
        Check(AIBaseAreaStop.IsAction("area_stop") && AIBaseAreaStop.IsAction("area_start") && AIBaseAreaStop.IsAction("area_redo") && !AIBaseAreaStop.IsAction("move_main"), "the answer's base actions area_stop · area_start · area_redo");
    }

    static void Wiring()
    {
        string s = Src("AIBaseArea.cs"), ap = Src("AIBaseAreaStopApply.cs"), pl = Src("AIPlanner.cs");
        Check(s.Contains("if (!AIBaseAreaStop.Watches(_set?.Stopped)) { if (_watchState != 0 || _watchAt >= 0) WatchReset(); return; }") && s.Contains("if (rec == null || _flow == null || !AIBaseAreaStop.Watches(_set?.Stopped)) return;")
              && s.Contains("if (!AIBaseAreaStop.Judges(_set.Stopped, JudgeWhy.First, oldRev))") && s.Contains("if (AIBaseAreaStop.Judges(_set.Stopped, JudgeWhy.Moved)) JudgeMoved(_set.Find(Main), x, y);") && s.Contains("else MovedStopped(x, y);") && s.Contains("if (!AIBaseAreaStop.Asks(_set?.Stopped))")
              && s.Contains("if (sub == \"멈춤\" || sub == \"멈춰\" || sub == \"그만\" || sub == \"끄기\")") && s.Contains("_flow.Bump(Kind.Name, Main, \"area stopped\");") && s.Contains("AIBaseAreaStop.CloseAsks(r)"),
            "game: the watch and the wider look stopped, T1 only for an old rev, T2 not judged, no question, '/ai base 범위 멈춤 · 켜기', the stop ends a judgement on its way and closes the questions");
        Check(pl.Contains("AIBaseAreaStopApply.Refused(acts, from, _baseOrdersApplied);") && pl.Contains("if (AIBaseAreaStopApply.Is(act)) { AIBaseAreaStopApply.Apply(b, from, AddBaseAreaEvent); tried = true; continue; }")
              && ap.Contains("AIBaseArea.StopArea(") && ap.Contains("AIBaseArea.StartArea(") && ap.Contains("AIPlanner.SayFor(AIAgent.Cur, AIBaseAreaStop.RefusedLine(act, why));"),
            "planner: the answer's area_stop · area_start through the base field's gate — applied (the mod says the result) or refused (the mod says so at once)");
        string proto = System.IO.File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "protocol.mjs"));
        string brief = System.IO.File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Check(proto.Contains("'area_stop', 'area_start', 'area_redo'") && brief.Contains("\"area_stop\"|\"area_start\"") && brief.Contains("멈추게 할게") && brief.Contains("- state.world.base.area_ask(있을 때):")
              && brief.Contains("|\"area_redo\"") && brief.Contains("\"note\": \"<요지>\"(area_redo만)") && brief.Contains("'다시 볼게'까지만") && brief.Contains("state.world.base.area_notice")
              && brief.Contains("area_notice가 있을 때 area_redo는 호스트 말이 그 알림의 범위를 고쳐 달라는 뜻일 때만 쓴다"),
            "bridge: the base field keeps area_stop · area_start · area_redo; the brief tells them (and to say only 'I will stop it' · 'I will look again'), area_redo's note, what base.area_notice is (and area_redo only to fix that notice's range), and what base.area_ask is");
    }
}
