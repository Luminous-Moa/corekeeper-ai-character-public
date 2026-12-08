// BASEPLANASK: 기지 설계 ②단계 N7 (design.md 2026-11-16-기지설계-2단계 3.3 · 3.3-2 · 5.3; Core/AIBasePlanAsk.cs; the game's lines in
// AIBasePlan.cs · AIBaseArea.cs · AIPlayerSpikeMod.Chat.cs · AIBase.cs): when a move question opens (one a base with the base area's, the
// host in the game), what is said (80 chars, no coordinates), how a host's line is read (a pointer needed, no first, '?' is no answer,
// '1번만'), the answer applied (asked once: 3.3-2), the release, the expiry, the 10 min re-ask, the yield to the base area question — and
// the base area's own behaviour unchanged (the hook in Ask only, a null-safe delegate, nothing done with no move question open).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BasePlanAskTests
{
    public static void Run() { OpenRules(); Words(); Read(); Answer(); ReleaseExpire(); Wired(); ReviewC(); Lost(); }

    const long Now = 1_794_800_000;

    static BasePlanRecord Rec(int moves = 2)
    {
        var r = new BasePlanRecord { BaseId = "base" };
        var z = new BasePlanZone { Id = "craft", Kind = "craft" }; z.Rects.Add((-9, 2, -2, 7)); r.Zones.Add(z);
        r.Slots.Add(new BasePlanSlot { Id = "s1", Zone = "craft", Item = "Furnace", X = -6, Y = 3, Use = "smelt", ForMove = "m1" });
        r.Slots.Add(new BasePlanSlot { Id = "s2", Zone = "craft", Item = "chest", X = -7, Y = 4, Use = "광물", Pair = "s1" });
        r.Slots.Add(new BasePlanSlot { Id = "s3", Zone = "craft", Item = "CookingPot", X = -3, Y = 3, Use = "cook", ForMove = "m2" });
        var items = new[] { ("Furnace", 4, 0, "s1"), ("CookingPot", 0, 3, "s3"), ("InventoryChest", -5, -1, "s1"), ("Anvil", 7, 7, "s1") };
        for (int i = 0; i < moves; i++)
            r.Moves.Add(new BasePlanMove { Id = "m" + (i + 1), Item = items[i].Item1, EntX = items[i].Item2, EntY = items[i].Item3, ToZone = "craft", To = items[i].Item4, Owner = "unknown", Origin = "unknown", State = "planned" });
        return r;
    }

    static void OpenRules()
    {
        var r = Rec();
        Program.Check(AIBasePlanAsk.CanOpen(r, false, true, false) == "switch off" && AIBasePlanAsk.CanOpen(r, true, true, true) == "basearea q open" && AIBasePlanAsk.CanOpen(r, true, false, false) == "host not in the game"
                      && AIBasePlanAsk.CanOpen(new BasePlanRecord(), true, true, false) == "nothing to ask" && AIBasePlanAsk.CanOpen(r, true, true, false) == "",
            "BASEPLANASK open (확인2 · 고침 4): not with the switch off, a base area question open, the host not in the game (not asked: not counted), nothing to ask");
        var q = AIBasePlanAsk.Open(r, "gemini", Now, true);
        Program.Check(q.Id == "q1" && q.Shown && q.Moves.SequenceEqual(new[] { "m1", "m2" }) && r.Moves.TrueForAll(m => m.State == "asked" && m.Ask == "q1" && m.Times == 1)
                      && AIBasePlanAsk.CanOpen(r, true, true, false) != "",
            "BASEPLANASK open: the planned moves of a person's objects asked in one question (times + 1); one open a base");
        var big = Rec(4); big.Moves[3].Owner = "ai";
        var q4 = AIBasePlanAsk.Open(big, "gemini", Now, true);
        var many = new BasePlanRecord(); for (int i = 1; i <= 5; i++) many.Moves.Add(new BasePlanMove { Id = "m" + i, Owner = "unknown", State = "planned" });
        Program.Check(q4.Moves.Count == 3 && big.Moves[3].State == "planned" && AIBasePlanAsk.Open(many, "g", Now, true).Moves.Count == 3,
            "BASEPLANASK open: three moves a question at most; an AI's object is never asked");
    }

    static void Words()
    {
        var r = Rec(); var q = AIBasePlanAsk.Open(r, "gemini", Now, true);
        var l = AIBasePlanAsk.Lines(r, q, "Gemini", 0, 0, false);
        Program.Check(l.Count == 5 && l[0] == AIBasePlanAsk.FirstLine && l[1] == "1번 화로(기지 지점 동쪽 4칸) → 제작 구역, 광물 상자 곁" && l[2].StartsWith("2번 요리 솥(기지 지점 북쪽 3칸) → 제작 구역")
                      && l.Last() == AIBasePlanAsk.LastLine && l.All(x => x.Length <= 80) && !l.Any(x => Regex.IsMatch(x, @"-?\d+\s*,\s*-?\d+\)")),
            "BASEPLANASK words (3.3): the first line, one line a move (its name, a direction and tiles — no coordinates —, the zone and the chest beside), the answer line, the last line; 80 chars each — " + string.Join(" | ", l));
        Program.Check(l[4] == AIBasePlanAsk.LastLine && l[3].Contains("(@Gemini)") && l[3].Contains("'다 돼'") && l[3].Contains("'1번 2번 돼'"),
            "BASEPLANASK words: the answer line names the member to answer ('1번 돼', '1번 2번 돼', '다 돼', '2번 안 돼')");
        Program.Check(AIBasePlanAsk.Where(-3, 0, 0, 0, true) == "코어 서쪽 3칸" && AIBasePlanAsk.Where(4, 4, 0, 0, false) == "기지 지점 북동쪽 4칸" && AIBasePlanAsk.Where(0, -2, 0, 0, false) == "기지 지점 남쪽 2칸",
            "BASEPLANASK words: a place from the base point or the core in a direction and tiles");
    }

    static void Read()
    {
        var r = Rec(); var q = AIBasePlanAsk.Open(r, "gemini", Now, true);
        MoveHeard C(string s) => AIBasePlanAsk.Classify(s, q, r.Moves);
        string V(MoveHeard h) => string.Join(",", h.Verdicts.OrderBy(kv => kv.Key).Select(kv => kv.Key + (kv.Value ? "+" : "-")));
        var a = C("@Gemini 1번 돼"); var b = C("@Gemini 1번 돼 2번 안 돼"); var c = C("다 돼"); var d = C("다 그대로"); var e = C("1번만 돼");
        var f = C("1번이랑 2번 돼"); var g = C("①② 좋아"); var h = C("화로는 안 돼"); var i = C("솥 옮겨"); var j = C("1번, 2번 돼");
        Program.Check(a.Kind == MoveHeardKind.Answer && V(a) == "m1+" && V(b) == "m1+,m2-" && V(c) == "m1+,m2+" && V(d) == "m1-,m2-" && V(e) == "m1+" && e.Only
                      && V(f) == "m1+,m2+" && V(g) == "m1+,m2+" && V(j) == "m1+,m2+" && h.Kind == MoveHeardKind.NoPoint && V(h) == "" && i.Kind == MoveHeardKind.NoPoint && V(i) == "",
            "BASEPLANASK read (꼭2 · review-C 꼭2): numbers, lists, '다' first, '1번만' (the rest none); an object's name alone is no answer (asked which number)");
        var n1 = C("응"); var n2 = C("그래"); var n3 = C("@Gemini 응 나무 좀 해 와"); var o1 = C("1번 안 해"); var o2 = C("1번 안 괜찮아"); var o3 = C("나무 좀 해 와");
        Program.Check(n1.Kind == MoveHeardKind.NoPoint && n2.Kind == MoveHeardKind.NoPoint && n3.Kind == MoveHeardKind.NoPoint && n3.Verdicts.Count == 0
                      && o1.Kind == MoveHeardKind.Other && o2.Kind == MoveHeardKind.Other && o3.Kind == MoveHeardKind.Other,
            "BASEPLANASK read (꼭2): a yes / no word with no pointer is no answer (asked which number; the line goes on); '안 해' · '안 괜찮아' are no yes; anything else goes on");
        var q1 = C("1번 돼?"); var q2 = C("다 돼?"); var q3 = C("2번 안 돼?"); var ab = C("1번 어디로?"); var ab2 = C("2번 왜");
        Program.Check(q1.Kind == MoveHeardKind.Question && q1.Verdicts.Count == 0 && q2.Kind == MoveHeardKind.Question && q3.Kind == MoveHeardKind.Question && AIBasePlanAsk.Nos(q, q1).SequenceEqual(new[] { 1 })
                      && AIBasePlanAsk.ConfirmLine(AIBasePlanAsk.Nos(q, q1)) == "1번 옮겨도 된다는 뜻이면 '1번 돼'라고 해 주세요." && ab.Kind == MoveHeardKind.AskBack && ab2.Kind == MoveHeardKind.AskBack && ab2.Refs[0] == "m2",
            "BASEPLANASK read (고침 2 확인6): a line ending in '?' is no answer — asked to confirm; 어디 · 왜 with a number: an ask-back");
        var one = Rec(1); var q1m = AIBasePlanAsk.Open(one, "g", Now, true);
        Program.Check(V(AIBasePlanAsk.Classify("거기 돼", q1m, one.Moves)) == "" && AIBasePlanAsk.Classify("거기 돼", q1m, one.Moves).Kind == MoveHeardKind.NoPoint && V(AIBasePlanAsk.Classify("1번 돼", q1m, one.Moves)) == "m1+",
            "BASEPLANASK read (review-C 꼭2): '거기' is no number — asked again by number, one move asked too");
    }

    static void Answer()
    {
        var r = Rec(); var q = AIBasePlanAsk.Open(r, "gemini", Now, true);
        var h = AIBasePlanAsk.Classify("1번 돼 2번 안 돼", q, r.Moves);
        var done = AIBasePlanAsk.Apply(r, q, h, Now + 10);
        Program.Check(done.Count == 2 && r.Moves[0].State == "ok" && r.Moves[0].OkUnix == Now + 10 && r.Moves[1].State == "kept" && q.State == "closed" && q.Why == "answered"
                      && r.AskedObjects.Exists(o => o.Item == "Furnace" && o.Answer == "ok") && r.AskedObjects.Exists(o => o.Item == "CookingPot" && o.Answer == "no") && r.Slots[2].ForMove == ""
                      && AIBasePlanAsk.Received(q, h, r, done) == "알겠어요 — 1번 옮길게요, 2번은 그대로 둘게요.",
            "BASEPLANASK answer: yes → ok (asked once: ok), no → kept (asked once: no, not asked again), the question closed; what is said back");
        var r2 = Rec(); var q2 = AIBasePlanAsk.Open(r2, "gemini", Now, true);
        AIBasePlanAsk.Apply(r2, q2, AIBasePlanAsk.Classify("1번만 돼", q2, r2.Moves), Now);
        Program.Check(r2.Moves[0].State == "ok" && r2.Moves[1].State == "dropped" && r2.AskedObjects.Exists(o => o.Item == "CookingPot" && o.Answer == "none") && q2.State == "closed",
            "BASEPLANASK answer (고침 4): '1번만 돼' — the rest asked once with no answer (none: not asked again), the question closed");
        var r3 = Rec(); var q3 = AIBasePlanAsk.Open(r3, "gemini", Now, true);
        AIBasePlanAsk.Apply(r3, q3, AIBasePlanAsk.Classify("1번 돼", q3, r3.Moves), Now);
        Program.Check(r3.Moves[0].State == "ok" && r3.Moves[1].State == "asked" && q3.State == "open", "BASEPLANASK answer: one of two answered — the question stays open for the other");
        // asked once: the next design does not ask a 'no' object again (its facts line says so and N3 drops a move of it)
        var input = BasePlanMapTests.Room(); input.Move = true; input.Now = Now; input.Previous = r;
        BasePlanMapTests.Obj(input.Area, "CookingPot", "pot", 0, 3);
        var obj = AIBasePlanMove.Objects(AIBasePlanMap.Build(input)).Find(o => o.Obj.id == "CookingPot");
        Program.Check(obj.Blocked == "한 번 물었음(호스트) — 옮길 수 없음", "BASEPLANASK asked once (3.3-2): the next design's facts say '한 번 물었음' for the object answered no");
    }

    static void ReleaseExpire()
    {
        var r = Rec(); r.AskedObjects.Add(new AskedObject { X = 0, Y = 3, Item = "CookingPot", Answer = "no" });
        Program.Check(AIBasePlanAsk.ReleaseOf("@Gemini 솥 옮겨도 돼", r)?.Item == "CookingPot" && AIBasePlanAsk.ReleaseOf("@Gemini 솥 옮겨도 돼?", r) == null && AIBasePlanAsk.ReleaseOf("@Gemini 화로 옮겨도 돼", r) == null
                      && AIBasePlanAsk.ReleaseOf("@Gemini 솥 좋다", r) == null,
            "BASEPLANASK release (3.3-2 풀림): '(물건) 옮겨도 돼' names a host's object asked once; '?' or another object: nothing");
        var a = Rec(); var qa = AIBasePlanAsk.Open(a, "gemini", Now, true);
        var stale = AIBasePlanAsk.Expire(a, Now + 86400, id => true);
        var b = Rec(); var qb = AIBasePlanAsk.Open(b, "gemini", Now, true);
        var gone = AIBasePlanAsk.Expire(b, Now + 60, id => id != "gemini");
        var c = Rec(); var qc = AIBasePlanAsk.Open(c, "gemini", Now, true);
        var none = AIBasePlanAsk.Expire(c, Now + 60, id => true);
        Program.Check(stale.Count == 1 && qa.Why == "stale" && a.AskedObjects.Count == 2 && gone.Count == 1 && qb.Why == "session_end" && none.Count == 0 && qc.State == "open",
            "BASEPLANASK closing (3.3): a day open → stale, the asking member gone → session_end (shown: asked once, none); else open");
        var q = new BasePlanMoveAsk();
        Program.Check(AIBasePlanAsk.Reask(q, Now) && !AIBasePlanAsk.Reask(q, Now + 599) && AIBasePlanAsk.Reask(q, Now + 600), "BASEPLANASK re-ask (꼭2): one 'which number?' / confirm a question per 10 min");
        var y = Rec(); var qy = AIBasePlanAsk.Open(y, "gemini", Now, true);
        var yl = AIBasePlanAsk.Yield(y, Now);
        Program.Check(yl.Count == 1 && qy.Why == "yielded" && y.AskedObjects.Count == 0 && y.Moves.TrueForAll(m => m.State == "dropped" && m.Times == 0) && AIBasePlanAsk.Yield(y, Now).Count == 0,
            "BASEPLANASK yield (꼭 N1): the base area question first — the open move question closed yielded, not asked (times back, no row); none open: nothing");
    }

    // a moving object not found: with the upper LLM, asked to say where it is seen (the words as before); without, the host puts it
    // where wanted (its own polite sentence, not the base notices' tail)
    static void Lost()
    {
        string up = AIBasePlanAsk.LostText("Furnace", true), no = AIBasePlanAsk.LostText("Furnace", false), chest = AIBasePlanAsk.LostText("InventoryChest", false);
        Program.Check(up == "화로가 사라졌어요(원래 자리 근처) — 줍거나 상자에서 보이면 말해 주세요."
                      && no == "화로가 사라졌어요(원래 자리 근처) — 지금은 받아 줄 LLM이 없어 말로 알려 주셔도 받을 수 없어요. 보이면 원하는 자리에 직접 놓아 주세요(이 옮기기는 그만둠)."
                      && !no.Contains("말해 주세요") && !no.Contains(AIBaseAreaRecheck.TailNoUpper) && chest.StartsWith("상자가 사라졌어요")
                      && !BaseAreaCoreTests.Missing.Any(no.Contains),
            $"BASEPLANASK lost: the upper LLM usable — say where it is seen (as before); else no LLM takes words now, put it where wanted, the move ended — {no}");
    }

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");

    static void Wired()
    {
        string area = NoComments(Src("AIBaseArea.cs"));
        int ask = area.IndexOf("static void Ask(AreaRecord rec, AreaMap m, AreaVerdict v, AreaRange range, AreaRecord prev, JudgeJob job, bool quiet = false)", StringComparison.Ordinal);
        int pickRet = area.IndexOf("if (picks.Count == 0) return;", ask, StringComparison.Ordinal), hook = area.IndexOf("BeforeAreaAsk?.Invoke(rec.Id);", ask, StringComparison.Ordinal), open = area.IndexOf("OpenAsks(rec, m, picks, Speaker(job));", ask, StringComparison.Ordinal);
        Program.Check(ask > 0 && pickRet < hook && hook < open && open - hook < 60 && Regex.Matches(area, @"BeforeAreaAsk\?\.Invoke").Count == 2 && Body(area, "static void SayHeld()").Contains("BeforeAreaAsk?.Invoke(h.Value.rec.Id); OpenAsks(h.Value.rec, h.Value.m, h.Value.picks, who);") && area.Contains("public static Action<string> BeforeAreaAsk;")
                      && area.Contains("public static bool AskOpen(string baseId) { try { return Live(baseId)?.Asks.Exists(q => q.Open) == true; } catch { return false; } }"),
            "BASEPLANASK wiring (꼭 N1): the hook is in Ask, right before OpenAsks after its picks (and before the questions held for a member are opened, 묶음 1; not in the test command's OpenAsks), null-safe; the base area's question state read only");
        string plan = BasePlanSources.Moves;
        string yield = Body(plan, "static void YieldAsks(string baseId)"), said = Body(plan, "public static string HostSaid(World server, Entity player, AIAgent a, string text, bool all = false)");
        int noneRet = yield.IndexOf("if (closed.Count == 0) return;", StringComparison.Ordinal);
        Program.Check(noneRet > 0 && noneRet < yield.IndexOf("Log(", StringComparison.Ordinal) && noneRet < yield.IndexOf("Save(null)", StringComparison.Ordinal) && BasePlanSources.World.Contains("AIBaseArea.BeforeAreaAsk = YieldAsks;")
                      && said.TrimStart('{', '\n', ' ').StartsWith("if (all || a == null || text == null || !On || !MoveOn || _set == null || _world == null) return text;"),
            "BASEPLANASK wiring: with no move question open the yield does nothing (no line, no save: the base area bytes as before); @모두 or the switches off → the host line as it is");
        string chat = NoComments(Src("AIPlayerSpikeMod.Chat.cs"));
        int areaSaid = chat.IndexOf("said = AIBaseArea.HostSaid(server, _serverPlayer, a, text, all);", StringComparison.Ordinal), planSaid = chat.IndexOf("if (said != null) try { said = AIBasePlan.HostSaid(server, _serverPlayer, a, said, all); }", StringComparison.Ordinal);
        string tick = Body(plan, "static void MoveAskTick(World server, BasePlanRecord rec)");
        Program.Check(areaSaid > 0 && planSaid > areaSaid && planSaid < chat.IndexOf("if (said == null) continue;", areaSaid, StringComparison.Ordinal)
                      && tick.Contains("AIBasePlanAsk.CanOpen(rec, moveOn, hostIn, AIBaseArea.AskOpen(rec.BaseId))") && tick.Contains("AIBasePlanAsk.Open(rec, who.Id, unix, true)")
                      && tick.Contains("AIBasePlanMove.SwitchOff(rec, unix)") && NoComments(Src("AIBase.cs")).Contains("if (a == \"옮기기\" && AIBasePlan.On) { AIBasePlan.MoveHostCommand(server, player, parts); return; }"),
            "BASEPLANASK wiring: the host line reaches the move question after the base area's (theirs first); a question opens only when it may (the host in: shown); the switch off ends the moves; '/ai base 옮기기 다시'");
    }

    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int k = b; k < src.Length; k++) { if (src[k] == '{') depth++; else if (src[k] == '}' && --depth == 0) return src.Substring(b, k - b + 1); }
        return "";
    }
}
