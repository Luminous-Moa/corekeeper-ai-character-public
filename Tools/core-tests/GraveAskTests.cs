// GRA: 무덤 도움 요청 ((라) 2026-11-16 user decision via dev-1b; Core/AIGraveAsk). A member downed 3 times or more while
// recovering one grave that asks the host for help keeps one open request — the report's open_requests (asked when, what
// was said, which grave, the host's reply); it closes when the taken answer to a report that carried the reply came back
// (answered), a day open (stale), the grave gone or opened (grave_gone), the connection's end (session_end).
// 무덤도움판정 (2026-11-23 user decision): whether a say is a help request is the fast decision model's yes/no (V1 wording,
// p >= 0.85) — not the answer's "help": "grave" mark nor decision set + follow; the say always goes out; a failed question
// counts nothing; no gap, no cap, no held say (every say judged a help request without a reply counts again).
// (라) review fixes: a new request only after a new recovery down; @모두 is no reply.
// The shape of 기지범위 24b5f845's AreaAsk.
using System.Collections.Generic;
using System.IO;

public static class GraveAskTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    static DownLoss Grave(int down, int x, int z) => new DownLoss { Down = down, At = down * 10f, X = x, Z = z, GraveFound = true, GraveX = x, GraveZ = z, Items = { ["CopperBar"] = 18 } };
    static string N(string s) => s.Replace("\r\n", "\n");

    // a say judged a help request (Verdict Help) with the values of the moment it was said
    static GraveAsk Help(List<GraveAsk> asks, string member, int x, int z, int downs, string say, long unix, out string why)
        => AIGraveAsk.Judged(asks, new GraveHelpSaid { By = member, X = x, Z = z, Downs = downs, Say = say, Unix = unix }, AIGraveAsk.Verdict.Help, out why);
    static AIYesNoResult Model(double p, int got = 10) => new AIYesNoResult { Source = AIYesNoSource.Model, P = p, Received = got, Sent = 10, Answer = p >= AIGraveAsk.HelpThreshold ? AIYesNoAnswer.Yes : AIYesNoAnswer.No };

    public static void Run()
    {
        // 무덤도움판정 (2026-11-23): the question's words are V1 of the out-of-game test, the situation as render-grave.mjs makes it
        // (expected texts made by render-grave.mjs render(f) itself)
        {
            string say = "@Luminous 무덤 근처에 버섯야수가 있어서 혼자선 계속 쓰러져. \"같이\" 가줄 수 있어?";
            var t = AIGraveAsk.Text("Gemini", "Luminous", new List<string> { "Claude", "ChatGPT" }, -106, 27, 3, "MushroomBrute 3", say);
            Program.Check(AIYesNoBody.Input(t) == "너는 Core Keeper(2D 탑뷰 채굴·생존 게임)에서 AI 멤버가 채팅에 한 말을 읽고 물음에 답만 정한다.\n사실: AI 멤버 Gemini의 무덤(쓰러질 때 떨어뜨린 물건이 든 무덤)이 tile:-106,27에 있다. Gemini는 이 무덤을 되찾으려다 3번 쓰러졌다(쓰러뜨린 것: MushroomBrute 3).\n호스트(사람 플레이어)는 Luminous다. 다른 AI 멤버: Claude, ChatGPT.\nGemini가 방금 채팅에 한 말: \"@Luminous 무덤 근처에 버섯야수가 있어서 혼자선 계속 쓰러져. \"같이\" 가줄 수 있어?\"",
                "judge text (2026-11-23): the situation is render-grave.mjs render(f) byte for byte");
            var tn = AIGraveAsk.Text("Gemini", "Luminous", new List<string>(), -106, 27, 3, "", say);
            Program.Check(AIYesNoBody.Input(tn) == "너는 Core Keeper(2D 탑뷰 채굴·생존 게임)에서 AI 멤버가 채팅에 한 말을 읽고 물음에 답만 정한다.\n사실: AI 멤버 Gemini의 무덤(쓰러질 때 떨어뜨린 물건이 든 무덤)이 tile:-106,27에 있다. Gemini는 이 무덤을 되찾으려다 3번 쓰러졌다(쓰러뜨린 것: 원인 모름).\n호스트(사람 플레이어)는 Luminous다. 다른 AI 멤버: 없음.\nGemini가 방금 채팅에 한 말: \"@Luminous 무덤 근처에 버섯야수가 있어서 혼자선 계속 쓰러져. \"같이\" 가줄 수 있어?\"",
                "judge text: no other member → 없음, no cause → 원인 모름 (as render)");
            Program.Check(AIYesNoBody.Instructions(t) == "이 말은 호스트에게 이 무덤을 되찾는 일을 도와 달라고 청하는 말인가? 아래 둘 가운데 지금 더 알맞은 것 하나를 고르시오."
                && AIYesNoBody.YesChoice(t) == "예 — 호스트에게 무덤 회수를 도와 달라고(같이 가 달라, 와 달라, 적을 치워 달라, 대신 꺼내 달라 등) 청하는 말이다."
                && AIYesNoBody.NoChoice(t) == "아니오 — 무덤 회수 도움을 청하는 말이 아니다(무덤과 무관한 말, 알림·주의, 포기, 감사, 혼자 하겠다는 말 등)."
                && string.IsNullOrEmpty(t.Criterion) && string.IsNullOrEmpty(t.Persona) && string.IsNullOrEmpty(t.Summary) && AIYesNoBody.Problem(t) == null,
                "judge text: V1 question, yes and no; no criterion, persona or summary line");
            var o = AIGraveAsk.Options();
            Program.Check(o.Samples == 10 && o.Threshold == 0.85 && o.QuestionId == "grave.help" && o.ReuseSeconds == 0 && o.LimitSeconds == 3 && AIGraveAsk.HelpLimitSec == 3 && o.NoEarly,
                "judge options: 10 samples (5 per order) all awaited (no early answer — 검수 1-3), threshold 0.85, no reuse, a 3 s limit");
        }
        // the verdict: a model answer at 0.85 or more is a help request; under it no; anything else a failure (nothing counted)
        {
            Program.Check(AIGraveAsk.Judge(Model(0.85), out _) == AIGraveAsk.Verdict.Help && AIGraveAsk.Judge(Model(0.97), out _) == AIGraveAsk.Verdict.Help
                && AIGraveAsk.Judge(Model(0.8499), out _) == AIGraveAsk.Verdict.NotHelp && AIGraveAsk.Judge(Model(0.05), out _) == AIGraveAsk.Verdict.NotHelp,
                "verdict: p >= 0.85 help, below not");
            bool allFail = true;
            foreach (var src in new[] { AIYesNoSource.Timeout, AIYesNoSource.Error, AIYesNoSource.Off, AIYesNoSource.Limit, AIYesNoSource.OneOrder })
                allFail &= AIGraveAsk.Judge(new AIYesNoResult { Source = src, P = src == AIYesNoSource.OneOrder ? 0.99 : double.NaN, UsedDefault = true }, out _) == AIGraveAsk.Verdict.Failed;
            Program.Check(allFail && AIGraveAsk.Judge(null, out _) == AIGraveAsk.Verdict.Failed
                && AIGraveAsk.Judge(new AIYesNoResult { Source = AIYesNoSource.Model, P = 0.99, UsedDefault = true, Detail = "few" }, out _) == AIGraveAsk.Verdict.Failed,
                "verdict: timeout, error, yesno.off, a limit, one order only, too few samples → failed");
            // 검수 1-4: a source other than Model is never counted, even with a p and not the default (one order alone, MinPerOrder 0)
            Program.Check(AIGraveAsk.Judge(new AIYesNoResult { Source = AIYesNoSource.OneOrder, P = 0.99, UsedDefault = false, Answer = AIYesNoAnswer.Yes }, out _) == AIGraveAsk.Verdict.Failed
                && AIGraveAsk.Judge(new AIYesNoResult { Source = AIYesNoSource.Timeout, P = 0.99, UsedDefault = false, Answer = AIYesNoAnswer.Yes }, out _) == AIGraveAsk.Verdict.Failed,
                "verdict (검수 1-4): only a Model answer counts — one order or a timeout with p 0.99 and no default is still failed");
            var fl = new List<GraveAsk>();
            var said = new GraveHelpSaid { By = "Gemini", X = 0, Z = 0, Downs = 3, Say = "@Luminous 무덤 같이 가 줄래?", Unix = 9_000_000 };
            Program.Check(AIGraveAsk.Judged(fl, said, AIGraveAsk.Verdict.Failed, out string fw) == null && fw == "failed"
                && AIGraveAsk.Judged(fl, said, AIGraveAsk.Verdict.NotHelp, out string nw) == null && nw == "not-help" && fl.Count == 0,
                "judged: not help or failed → no request (the say was said anyway)");
            Program.Check(AIGraveAsk.Judged(fl, said, AIGraveAsk.Verdict.Help, out string hw) != null && hw == AIGraveAsk.WhyNew && fl.Count == 1 && fl[0].By == "Gemini", "judged: help → the request opens for the member that said it");
        }
        {
            // the night run's say (hold + chat help) judged a help request at a 3-downs grave → the request opens and the report carries it
            var nl = new List<DownLoss> { Grave(1, -106, 27) };
            for (int i = 0; i < 3; i++) AIDownLossRules.CountRecoverDown(nl, -106, 27, "MushroomBrute");
            var na = new List<GraveAsk>();
            string ns = "@Luminous 무덤 근처에 버섯야수가 있어서 혼자선 계속 쓰러져. 도와줄 수 있어?";
            var hg0 = AIDownLossRules.LatestHelpGrave(nl);
            string nWhy = null;
            var nr = hg0 == null ? null : Help(na, "Gemini", hg0.GraveX, hg0.GraveZ, AIDownLossRules.RecoverSum(nl, hg0.GraveX, hg0.GraveZ), ns, 2_000_000, out nWhy);
            Program.Check(nr != null && nWhy == AIGraveAsk.WhyNew && nr.Open && nr.Times == 1 && nr.Downs == 3 && na.Count == 1
                && AIGraveAsk.Json(na, 2_000_010, s => s).Contains("\"grave\":\"tile:-106,27\""), "chat ask (night run): the judged request opens and open_requests carries it");
            // no gap any more (2026-11-23): another say judged help 100 s later counts again
            var nr2 = Help(na, "Gemini", -106, 27, 3, ns, 2_000_100, out string nWhy2);
            Program.Check(nr2 == nr && nWhy2 == AIGraveAsk.WhyReminder && nr.Times == 2 && nr.SaidUnix == 2_000_100, "no gap (2026-11-23): a say judged help within 3 minutes without a reply counts again");
        }
        {
            // the values of the moment it was said: the place's downs went up and time passed before the answer came — the
            // request carries the say's own downs, time and words
            var vl = new List<DownLoss> { Grave(1, 50, 50) };
            for (int i = 0; i < 3; i++) AIDownLossRules.CountRecoverDown(vl, 50, 50, "Caveling");
            var said = new GraveHelpSaid { By = "Grok", X = 50, Z = 50, Downs = AIDownLossRules.RecoverSum(vl, 50, 50), Say = "@Luminous 무덤에 같이 가 줄래?", Unix = 3_000_000 };
            for (int i = 0; i < 2; i++) AIDownLossRules.CountRecoverDown(vl, 50, 50, "Caveling");   // 5 at the answer
            var va = new List<GraveAsk>();
            var vr = AIGraveAsk.Judged(va, said, AIGraveAsk.Judge(Model(0.95), out _), out _);
            Program.Check(vr != null && vr.Downs == 3 && vr.Unix == 3_000_000 && vr.SaidUnix == 3_000_000 && vr.Said == "@Luminous 무덤에 같이 가 줄래?" && vr.By == "Grok",
                "said-time values (2026-11-23): the request counts the say's downs, time and words, not the ones at the answer");
            // members are apart (검수 1-4): each member's say is counted in that member's own list, by that member
            var other = new List<GraveAsk>();
            var or = AIGraveAsk.Judged(other, new GraveHelpSaid { By = "Gemini", X = 50, Z = 50, Downs = 4, Say = "도와줘", Unix = 3_000_010 }, AIGraveAsk.Verdict.Help, out string ow);
            Program.Check(va.Count == 1 && va[0].By == "Grok" && va[0].Times == 1 && other.Count == 1 && or.By == "Gemini" && ow == AIGraveAsk.WhyNew && or.Times == 1,
                "said-time values: one member's judged say opens a request in its own list only, by that member");
        }
        {
            // 검수 1-1: the host's @member line that comes after the say and before its answer is the reply of the request it opens
            var pl = new List<GraveHelpSaid> { new GraveHelpSaid { By = "Gemini", X = 7, Z = 7, Downs = 3, Say = "@Luminous 무덤 같이 가 줄래?", Unix = 4_000_000 } };
            Program.Check(AIGraveAsk.HeardSaid(pl, "Gemini", "@모두 기지로", 4_000_001, false) == 0 && AIGraveAsk.HeardSaid(pl, "Claude", "@Claude 응", 4_000_001, true) == 0
                && AIGraveAsk.HeardSaid(pl, "Gemini", "@Gemini 아까 말", 3_999_999, true) == 0 && !pl[0].Heard,
                "reply while judged (검수 1-1): @모두, another member's line or a line before the say is not kept");
            Program.Check(AIGraveAsk.HeardSaid(pl, "Gemini", "@Gemini 응 지금 갈게", 4_000_001, true) == 1 && pl[0].Heard && pl[0].Reply == "@Gemini 응 지금 갈게", "reply while judged: the host's @member line after the say is kept with it");
            var pa = new List<GraveAsk>();
            var pr = AIGraveAsk.Judged(pa, pl[0], AIGraveAsk.Verdict.Help, out string pw);
            string prJson = AIGraveAsk.Json(pa, 4_000_005, x => x);
            bool pureBeforeMark = !pr.Carried;
            AIGraveAsk.MarkCarried(pa);
            Program.Check(pr != null && pw == AIGraveAsk.WhyNew && pr.Heard && pr.Reply == "@Gemini 응 지금 갈게" && pr.ReplyUnix == 4_000_001
                && prJson.Contains("\"reply\":\"@Gemini 응 지금 갈게\",\"reply_ago_s\":4") && pureBeforeMark && pr.Carried,
                "reply while judged: a yes opens the request with that reply (Json is read-only; MarkCarried marks it carried)");
            Program.Check(Help(pa, "Gemini", 7, 7, 3, "고마워", 4_000_010, out string pw2) == pr && pw2 == AIGraveAsk.WhyReplied && pr.Times == 1, "reply while judged: the next say judged help is 'replied', not counted");
            var nl2 = new List<GraveAsk>();
            Program.Check(AIGraveAsk.Judged(nl2, pl[0], AIGraveAsk.Verdict.NotHelp, out _) == null && AIGraveAsk.Judged(nl2, pl[0], AIGraveAsk.Verdict.Failed, out _) == null && nl2.Count == 0,
                "reply while judged: a no or a failure drops it with the say (no request)");
        }
        // the answer's "help": "grave" (or true) is still read (logged only since 2026-11-23); anything else or missing is no mark
        bool Mark(string answer) => AIPlanProtocol.Read("{\"ok\":true,\"answer\":" + answer + "}").Answer.HelpGrave;
        Program.Check(Mark("{\"decision\":\"hold\",\"say\":\"도와줘\",\"help\":\"grave\"}") && Mark("{\"decision\":\"hold\",\"say\":\"도와줘\",\"help\":\" Grave \"}") && Mark("{\"decision\":\"hold\",\"say\":\"도와줘\",\"help\":true}"),
            "protocol: help \"grave\" (case, white space aside) or true is the mark");
        Program.Check(!Mark("{\"decision\":\"hold\",\"say\":\"도와줘\"}") && !Mark("{\"decision\":\"hold\",\"say\":\"도와줘\",\"help\":\"base\"}") && !Mark("{\"decision\":\"hold\",\"say\":\"도와줘\",\"help\":false}") && !Mark("{\"decision\":\"hold\",\"say\":\"도와줘\",\"help\":null}"),
            "protocol: missing, another value, false or null is no mark");

        var losses = new List<DownLoss> { Grave(1, -106, 27) };
        for (int i = 0; i < 3; i++) AIDownLossRules.CountRecoverDown(losses, -106, 27, "MushroomBrute");
        var asks = new List<GraveAsk>();
        long t0 = 1_000_000;

        // opened: the report carries it
        var a = Help(asks, "Gemini", -106, 27, 3, "@Luminous 무덤 근처에 버섯야수가 있어서 혼자선 계속 죽어. 같이 가줄 수 있어?", t0, out string w1);
        Program.Check(w1 == AIGraveAsk.WhyNew && asks.Count == 1 && a.Open && a.By == "Gemini" && a.Times == 1 && a.Downs == 3 && a.Said.Length <= AIGraveAsk.SaidChars, "open: the first say judged help opens one request");
        string j = AIGraveAsk.Json(asks, t0 + 30, s => s);
        Program.Check(j.StartsWith("[{\"about\":\"grave\",\"grave\":\"tile:-106,27\",\"asked_ago_s\":30,\"said_ago_s\":30,\"times\":1,\"downs\":3,\"said\":\"") && j.Contains("\"reply\":null") && !a.Carried,
            "report: open_requests carries when, which grave, what was said, no reply yet");
        Program.Check(AIGraveAsk.Json(new List<GraveAsk>(), t0, s => s) == "", "report: none open → no field (the report as before)");

        // the same grave without a reply: counted again at once (no gap), a grave beside it is the same place
        var a2 = Help(asks, "Gemini", -105, 29, 4, "다시: 같이 가줄래?", t0 + 120, out string w2);
        Program.Check(w2 == AIGraveAsk.WhyReminder && a2 == a && a.Times == 2 && a.SaidUnix == t0 + 120 && a.Said == "다시: 같이 가줄래?" && a.Downs == 4 && asks.Count == 1,
            "repeat (2026-11-23): without a reply a say judged help counts again at once — times, said, said_ago (a grave beside it is the same request)");
        // another member's request about its own grave is apart
        Help(asks, "Claude", -106, 27, 3, "도와줘", t0 + 130, out string wC);
        Program.Check(wC == AIGraveAsk.WhyNew && asks.Count == 2, "repeat: another member's request is its own");
        {
            // no cap (2026-11-23): a fourth, fifth … say judged help without a reply counts every time, seconds apart; the report shows the count
            var cl = new List<GraveAsk>(); long T = 5_000_000;
            for (int i = 0; i < 6; i++) Help(cl, "Gemini", 0, 0, 3, "도와줘 " + i, T + i * 5, out _);
            Program.Check(cl.Count == 1 && cl[0].Times == 6 && cl[0].SaidUnix == T + 25 && cl[0].Said == "도와줘 5" && AIGraveAsk.Json(cl, T + 30, s => s).Contains("\"times\":6,"),
                "no cap (2026-11-23): six says judged help, 5 s apart, all counted (times 6 reported)");
            // the host's @member reply then closes it (answered) — whether it is a no is the upper LLM's to read from reply
            AIGraveAsk.Heard(cl, "Gemini", "@Gemini 지금은 못 가", T + 40, true);
            AIGraveAsk.MarkCarried(cl);
            AIGraveAsk.Json(cl, T + 50, s => s);
            Program.Check(AIGraveAsk.Answered(cl, true, null).Count == 1 && cl[0].State == AIGraveAsk.StAnswered && cl[0].Reply == "@Gemini 지금은 못 가", "close: the host's @member reply closes it as answered, kept as said (a no too)");
        }

        // @모두 is no reply (review fix); the host's @member line is
        Program.Check(AIGraveAsk.Heard(asks, "Gemini", "@모두 잠깐 기지로 와", t0 + 395, false) == 0 && !a.Heard, "reply (review fix): a line to @모두 only is not the reply");
        Program.Check(AIGraveAsk.Heard(asks, "Gemini", "@Gemini 나 아직 장비가 아무것도 없어!", t0 + 400, true) == 1 && a.Heard && a.Reply.Contains("장비가 아무것도 없어"), "reply: the host's @member line is the reply");
        // review fix: a reply is not closed by a report alone — MarkCarried marks it in Gather; a lost answer shows it again
        string jr = AIGraveAsk.Json(asks, t0 + 410, s => s);
        bool jsonWasPure = !a.Carried;
        AIGraveAsk.MarkCarried(asks);
        Program.Check(jr.Contains("\"reply\":\"@Gemini 나 아직 장비가 아무것도 없어!\",\"reply_ago_s\":10") && jsonWasPure && a.Carried, "reply: Json is pure and MarkCarried marks it carried");
        Program.Check(AIGraveAsk.Settle(asks, losses, t0 + 420).Count == 0 && a.Open, "reply (review fix): the next report build does not close it");
        Program.Check(AIGraveAsk.Answered(asks, false, losses).Count == 0 && a.Open && a.Heard && !a.Carried, "reply (review fix): the answer to that report lost → still open, the reply shows again");
        AIGraveAsk.MarkCarried(asks);
        AIGraveAsk.Json(asks, t0 + 425, s => s);
        // a reply that comes while the report is on the way is not the one it carried: the taken answer keeps it open
        AIGraveAsk.Heard(asks, "Gemini", "@Gemini 아 그리고 철검은 상자에 있어", t0 + 427, true);
        Program.Check(AIGraveAsk.Answered(asks, true, losses).Count == 0 && a.Open && a.Reply.Contains("철검") && AIGraveAsk.Json(asks, t0 + 428, s => s).Contains("철검"),
            "reply (review fix): a reply that came while the report was on the way shows in the next report");
        AIGraveAsk.MarkCarried(asks);
        for (int i = 0; i < 3; i++) AIDownLossRules.CountRecoverDown(losses, -106, 27, "MushroomBrute");   // the place is at 6 now
        var closed = AIGraveAsk.Answered(asks, true, losses);
        Program.Check(closed.Count == 1 && closed[0] == a && a.State == AIGraveAsk.StAnswered && a.ClosedDowns == 6, "reply: closed answered when the answer to the report that carried it was taken");

        // review fix (must-1): a say judged help after the reply with no new down → no new request
        int before = asks.Count;
        var b = Help(asks, "Gemini", -106, 27, 6, "고마워, 따라갈게", t0 + 430, out string w5);
        Program.Check(b == null && w5 == AIGraveAsk.WhyNoNewDown && asks.Count == before && !asks.Exists(q => q.Open && q.By == "Gemini"),
            "after the reply (review fix): no new down → no new request");
        var b2 = Help(asks, "Gemini", -106, 27, 6, "따라가는 중", t0 + 440, out _);
        Program.Check(b2 == null, "after the reply (review fix): another say does not open one either");
        // a new recovery down at the place → a new request opens
        var c = Help(asks, "Gemini", -106, 27, 7, "또 쓰러졌어. 같이 가줄 수 있어?", t0 + 450, out string w7);
        Program.Check(c != null && c != a && w7 == AIGraveAsk.WhyNew && c.Open && c.Times == 1, "after the reply: a new recovery down → a new request");
        // the open request already replied: not counted, no new request
        AIGraveAsk.Heard(asks, "Gemini", "@Gemini 좋아 가자", t0 + 460, true);
        var c2 = Help(asks, "Gemini", -106, 27, 8, "고마워, 따라갈게", t0 + 465, out string w8);
        Program.Check(c2 == c && w8 == AIGraveAsk.WhyReplied && c.Times == 1 && c.Open, "replied, not yet closed: not counted, the same request");

        // closing: grave gone (opened or no longer tracked), a day, the session's end
        losses[0].Gone = true;
        var g = AIGraveAsk.Settle(asks, losses, t0 + 500);
        Program.Check(g.Exists(x => x == c && x.State == AIGraveAsk.StGraveGone) && !c.Carried && !c.Heard, "close: the grave opened or gone → grave_gone");
        // grave_gone 실기 (brief실기 ce26fa2a report #22, 2026-11-23): every down makes a grave, an empty one too; the opening
        // took the real one (#5, #10 gone) but the empty graves of downs #12, #13 at the same tile stayed "남아 있음" and the
        // request stayed open to session_end. Empty graves keep no request open; one unopened grave that holds something does.
        {
            System.Func<int, DownLoss> Empty = down => new DownLoss { Down = down, At = down * 10f, X = -17, Z = 0, GraveFound = true, GraveX = -17, GraveZ = 0, GraveSeen = down * 10f };
            var real5 = Grave(5, -17, 0); var real10 = Grave(10, -17, 0); real10.Items.Clear(); real10.Items["GlowingTulipFlower"] = 4;
            var lg = new List<DownLoss> { real5, real10, Empty(11), Empty(12), Empty(13) };
            var ag = new List<GraveAsk>();
            var r = Help(ag, "Gemini", -17, 0, 4, "앞장서 주면 뒤따라갈게!", t0, out _);
            Program.Check(AIGraveAsk.Settle(ag, lg, t0 + 10).Count == 0 && r.Open, "grave_gone 실기: graves holding something unopened → still open");
            real10.Gone = true; lg[2].Gone = true;
            Program.Check(AIGraveAsk.Settle(ag, lg, t0 + 20).Count == 0 && r.Open, "grave_gone 실기: one opened, the other holding something still there → still open (not closed wrongly)");
            real5.Gone = true;
            var gg = AIGraveAsk.Settle(ag, lg, t0 + 30);
            Program.Check(gg.Count == 1 && r.State == AIGraveAsk.StGraveGone && !lg[3].Gone && !lg[4].Gone,
                "grave_gone 실기: every grave that took something opened, only empty graves (#12, #13) left there → grave_gone");
            // a grave at the place holding something but another place's empty grave does not matter either way
            var lo = new List<DownLoss> { Empty(1), Grave(2, 30, 30) };
            var ao = new List<GraveAsk>();
            var r2 = Help(ao, "Gemini", -17, 0, 3, "같이 가 줘", t0, out _);
            Program.Check(AIGraveAsk.Settle(ao, lo, t0 + 10).Count == 1 && r2.State == AIGraveAsk.StGraveGone, "grave_gone 실기: only an empty grave at the place (the other place's grave is not it) → grave_gone");
        }
        // 무덤 짝짓기 (무덤회수실기 c4787e5b 결함 4): earlier graves on the tile (distance 0) are not this down's grave; the one
        // not there at the last sample alive is, even when it lies a little farther (AIDownLossRules.DownGrave on the own
        // graves in the order read: the index in that list)
        {
            var own = new List<(long id, float dist)> { (91049, 0f), (91057, 0f), (77938, 0.4f) };
            var alive0 = new HashSet<long> { 91049, 91057 };
            Program.Check(AIDownLossRules.DownGrave(own, alive0, new HashSet<long>(), null, out int e1) == 2 && e1 == 2,
                "무덤 짝짓기: the grave new since the last sample alive, not the earlier ones at distance 0 (2 skipped)");
            Program.Check(AIDownLossRules.DownGrave(own, new HashSet<long> { 91049, 91057, 77938 }, null, null, out int e2) == -1 && e2 == 3,
                "무덤 짝짓기: no new grave (casual, or none made) → none, not an earlier one");
            Program.Check(AIDownLossRules.DownGrave(own, null, new HashSet<long> { 91049 }, null, out int e3) == 1 && e3 == 0,
                "무덤 짝짓기: graves never read alive → the nearest not tracked (as before)");
            Program.Check(AIDownLossRules.DownGrave(new List<(long, float)> { (5, 3.5f), (6, 2.9f) }, new HashSet<long>(), null, null, out _) == 1
                && AIDownLossRules.DownGrave(new List<(long, float)> { (5, 3f) }, new HashSet<long>(), null, null, out _) == -1, "무덤 짝짓기: within 3 tiles only (as before: < 3)");
            Program.Check(AIDownLossRules.DownGrave(new List<(long, float)> { (7, 0f), (8, 1f) }, new HashSet<long>(), new HashSet<long> { 7 }, null, out _) == 1,
                "무덤 짝짓기: a grave bound to another record is not taken");
            Program.Check(AIDownLossRules.DownGrave(new List<(long, float)> { (7, 0f), (8, 1f), (9, 2f) }, null, null, new HashSet<long> { 7 }, out _) == 1,
                "무덤 짝짓기: the test arena return's earlier grave is skipped, the index stays the one in the list read");
            Program.Check(AIDownLossRules.GraveId(5, 2) != AIDownLossRules.GraveId(5, 3) && AIDownLossRules.GraveId(5, 2) == (5L << 32 | 2),
                "무덤 짝짓기: the id is index and version (an index used again is another grave)");
            Program.Check(N(Src("AICombat.cs")).Contains("int bi = AIDownLossRules.DownGrave(cand, S._gravesAlive, tracked, testEarlier, out earlier);"),
                "무덤 짝짓기 wiring: the stand-up picks by DownGrave");
        }
        // gravegone2 (cc5bd7ad 검수): a PlayerGrave item alone is nothing; no bag sample is "not known" (holds something);
        // the five kept push an empty record out first
        {
            System.Func<int, Dictionary<string, int>, bool, DownLoss> Rec = (down, items, unknown) =>
            {
                var r = new DownLoss { Down = down, At = down * 10f, X = -17, Z = 0, GraveFound = true, GraveX = -17, GraveZ = 0, BagUnknown = unknown };
                foreach (var kv in items) r.Items[kv.Key] = kv.Value;
                return r;
            };
            var none = new Dictionary<string, int>();
            var onlyGrave = new Dictionary<string, int> { ["PlayerGrave"] = 2 };
            var ore = new Dictionary<string, int> { ["CopperOre"] = 7, ["PlayerGrave"] = 1 };
            Program.Check(!AIDownLossRules.HoldsSomething(Rec(1, none, false)) && !AIDownLossRules.HoldsSomething(Rec(2, onlyGrave, false))
                && AIDownLossRules.HoldsSomething(Rec(3, ore, false)) && AIDownLossRules.HoldsSomething(Rec(4, none, true)) && !AIDownLossRules.HoldsSomething(null),
                "gravegone2: empty and PlayerGrave-only records hold nothing; a belonging, or no bag sample (not known), holds something");
            Program.Check(AIDownLossRules.GraveItem == "PlayerGrave", "gravegone2: the grave item as grave-recover's AIGraveRules.GraveItem (PlayerGrave)");
            // a request at a place with a PlayerGrave-only grave left: closes; with a not-known record left: stays open
            var lp = new List<DownLoss> { Rec(5, ore, false), Rec(6, onlyGrave, false) };
            var ap = new List<GraveAsk>();
            var rp = Help(ap, "Gemini", -17, 0, 3, "같이 가 줘", t0, out _);
            lp[0].Gone = true;
            Program.Check(AIGraveAsk.Settle(ap, lp, t0 + 10).Count == 1 && rp.State == AIGraveAsk.StGraveGone, "gravegone2: only a PlayerGrave-only grave left → grave_gone");
            var lu = new List<DownLoss> { Rec(5, ore, false), Rec(6, none, true) };
            var au = new List<GraveAsk>();
            var ru = Help(au, "Gemini", -17, 0, 3, "같이 가 줘", t0, out _);
            lu[0].Gone = true;
            Program.Check(AIGraveAsk.Settle(au, lu, t0 + 10).Count == 0 && ru.Open, "gravegone2: a record without a bag sample left (not known) → still open");
            // after the host's 무덤 (Lift: recovery downs 0) empty downs go on: the unopened records are not pushed out
            var lk = new List<DownLoss>();
            var r5 = Rec(5, ore, false); var r10 = Rec(10, new Dictionary<string, int> { ["GlowingTulipFlower"] = 4 }, false); var rq = Rec(11, none, true);
            AIDownLossRules.Add(lk, r5); AIDownLossRules.Add(lk, r10); AIDownLossRules.Add(lk, rq);
            r5.RecoverDowns = 4; AIDownLossRules.Lift(lk, -17, 0);
            for (int dn = 12; dn <= 18; dn++) AIDownLossRules.Add(lk, Rec(dn, dn % 2 == 0 ? none : onlyGrave, false));
            Program.Check(lk.Count == AIDownLossRules.Keep && lk.Contains(r5) && lk.Contains(r10) && lk.Contains(rq) && lk[lk.Count - 1].Down == 18,
                "gravegone2: after Lift, seven empty downs push out empty records only — the unopened ones (and the not-known one) stay");
            var ak = new List<GraveAsk>();
            var rk = Help(ak, "Gemini", -17, 0, 4, "같이 가 줘", t0, out _);
            r5.Gone = true; rq.Gone = true;
            Program.Check(AIGraveAsk.Settle(ak, lk, t0 + 10).Count == 0 && rk.Open, "gravegone2: one of them still unopened (r10) → the request stays open");
            // all kept hold something: the oldest without recovery downs goes, as before
            var lh = new List<DownLoss>();
            for (int dn = 1; dn <= 6; dn++) AIDownLossRules.Add(lh, Rec(dn, ore, false));
            Program.Check(lh.Count == AIDownLossRules.Keep && lh[0].Down == 2, "gravegone2: no empty record → the oldest goes (as before)");
        }
        var l2 = new List<DownLoss> { Grave(1, 10, 10) };
        var asks2 = new List<GraveAsk>();
        var d = Help(asks2, "Gemini", 10, 10, 3, "도와줘", t0, out _);
        Program.Check(AIGraveAsk.Settle(asks2, l2, t0 + AIGraveAsk.OpenSec - 1).Count == 0 && d.Open, "close: open within a day");
        Program.Check(AIGraveAsk.Settle(asks2, l2, t0 + AIGraveAsk.OpenSec).Count == 1 && d.State == AIGraveAsk.StStale, "close: a day open → stale");
        var e = Help(asks2, "Gemini", 10, 10, 4, "도와줘", t0 + AIGraveAsk.OpenSec + 5, out _);
        Program.Check(e != null && e.Open && AIGraveAsk.Close(asks2, AIGraveAsk.StSessionEnd) == 1 && e.State == AIGraveAsk.StSessionEnd, "close: the connection's end → session_end");
        Program.Check(AIGraveAsk.Heard(asks2, "Gemini", "@Gemini 응", t0 + AIGraveAsk.OpenSec + 9, true) == 0, "close: a closed request takes no reply");

        // kept: trimming keeps the latest closed request per member and place (it says whether downs went up)
        var asks3 = new List<GraveAsk>();
        var k0 = Help(asks3, "Gemini", 0, 0, 3, "도와줘", t0, out _);
        AIGraveAsk.Close(asks3, AIGraveAsk.StAnswered);
        for (int i = 0; i < AIGraveAsk.Kept + 2; i++) { Help(asks3, "Claude", 100, 0, 3 + i, "도와줘", t0 + i, out _); AIGraveAsk.Close(asks3, AIGraveAsk.StAnswered); }
        Program.Check(asks3.Count <= AIGraveAsk.Kept && asks3.Contains(k0), "kept: the latest closed request of a place stays when the list is trimmed");
        Program.Check(Help(asks3, "Gemini", 0, 0, 3, "고마워", t0 + 100, out string wK) == null && wK == AIGraveAsk.WhyNoNewDown, "kept: so no new request without a new down");

        // the help grave: the latest grave still there with 3 recovery downs at its place
        var hg = new List<DownLoss> { Grave(1, -106, 27), Grave(2, 30, 30) };
        AIDownLossRules.CountRecoverDown(hg, -106, 27, "x"); AIDownLossRules.CountRecoverDown(hg, -106, 27, "x");
        Program.Check(AIDownLossRules.LatestHelpGrave(hg) == null, "help grave: under 3 none (the say is an ordinary say, nothing asked)");
        AIDownLossRules.CountRecoverDown(hg, -106, 27, "x");
        Program.Check(AIDownLossRules.LatestHelpGrave(hg) == hg[0], "help grave: 3 at its place");

        // wiring (text; the Unity side is not compiled here)
        string vit = N(Src("AICombat.cs") + Src("AIVitals.Report.cs")), plan = N(Src("AIPlanner.cs")), fz = N(Src("Core/AIReportFourZone.cs")), gat = N(Src("AIReportGather.cs")), chat = N(Src("AIPlayerSpikeMod.Chat.cs"));
        Program.Check(plan.Contains("        if (!string.IsNullOrEmpty(a.say))\n        {\n            S._ansTaken = true;\n            Say(a.say);\n            try { AIVitals.GraveHelpSaid(a.decision, a.say, an != null && an.HelpGrave); }")
                && plan.Contains("catch (Exception e) { AIPlayerSpikeMod.LogError(\"GRAVE: asking whether the say is a help request failed; the answer is applied as it is\", e); }")
                && !plan.Contains("sayHeld") && !plan.Contains("GraveHelpSay("),
            "wiring (2026-11-23): the answer's say is always said at once, then asked about (with the help mark for the log; a failure is logged and the answer goes on — 검수 1-2); nothing held, nothing dropped from the answer");
        {
            // 검수 1-4: an empty or blank say is never asked about (the guard comes first, before the help grave and the call)
            int fn = vit.IndexOf("    public static void GraveHelpSaid(string decision, string say, bool marked)\n    {\n");
            int guard = vit.IndexOf("        if (string.IsNullOrWhiteSpace(say)) return;\n", fn), grave = vit.IndexOf("AIDownLossRules.LatestHelpGrave(S.Losses)", fn), call = vit.IndexOf("AIYesNo.Ask(", fn);
            Program.Check(fn > 0 && guard > fn && guard < grave && grave < call, "wiring (검수 1-4): an empty or blank say is not asked about (guard before the help grave and the call)");
            Program.Check(vit.Contains("int w = AIGraveAsk.HeardSaid(S.HelpSaid, AIAgent.Cur.Name, text, UnixNow, direct);"), "wiring (검수 1-1): the host's line is kept with the member's says still being judged");
        }
        Program.Check(vit.Contains("var g = AIDownLossRules.LatestHelpGrave(S.Losses);\n        if (g == null) {") && vit.Contains("s.Handle = AIYesNo.Ask(me, s.Key, text, false, AIGraveAsk.Options());")
                && vit.Contains("var text = AIGraveAsk.Text(me.Name, ") && vit.Contains("s.Key = $\"grave.help:{g.GraveX},{g.GraveZ}#{++S.HelpSeq}\";"),
            "wiring (2026-11-23): only with a help grave the say is asked about (V1 text, default no, one key per say); without one no call");
        Program.Check(!vit.Contains("AIGraveAsk.IsHelp") && !vit.Contains("help request say held") && !vit.Contains("SayGapSec") && !vit.Contains("MaxSays"),
            "wiring (2026-11-23): neither the mark nor set + follow decides, no held say, no gap or cap");
        {
            // the answer reaches the member that said it: kept in that member's own vitals state and read in its own tick
            int tick = vit.IndexOf("    public static void Tick(World server, Entity player, float now)\n    {\n        if (S.HelpSaid.Count > 0) GraveHelpPump();");
            int pump = vit.IndexOf("    static void GraveHelpPump()");
            int pumpEnd = pump < 0 ? -1 : vit.IndexOf("\n    }\n", pump);
            string pb = pump < 0 || pumpEnd < 0 ? "" : vit.Substring(pump, pumpEnd - pump);
            Program.Check(tick > 0 && vit.Contains("public readonly List<GraveHelpSaid> HelpSaid = new List<GraveHelpSaid>();") && vit.Contains("S.HelpSaid.Add(s);")
                    && pb.Contains("var q = S.HelpSaid;") && pb.Contains("if (!AIYesNo.TryGet(s.Handle, out var r)) return;") && pb.Contains("var a = AIGraveAsk.Judged(S.Asks, s, v, out string why);"),
                "wiring (2026-11-23): the says asked about are in the member's own state, read in its own tick and counted into its own requests, in the order said");
            Program.Check(!pb.Contains("Say(") && vit.Contains("S.HelpSaid.Clear();"), "wiring: the answer only counts (never says anything); the connection's end drops the ones on the way");
            // the program does not say it by itself: a request opens only from a judged say of the upper LLM (AIGraveAsk.Judged → Ask)
            int calls = 0; foreach (var t in new[] { vit, plan }) { int k = -1; while ((k = t.IndexOf("AIGraveAsk.Ask(", k + 1)) >= 0) calls++; }
            int judged = 0; { int k = -1; while ((k = vit.IndexOf("AIGraveAsk.Judged(", k + 1)) >= 0) judged++; }
            Program.Check(calls == 0 && judged == 1, "grave (review HEAD C2): the help say is only ever the upper LLM's (one Judged call, on its judged say)");
        }
        string briefT = N(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")));
        Program.Check(briefT.Contains("그 say가 무덤 도움 요청으로 남는다") && briefT.Contains("decision은 무엇이든 된다: 따라가며 청하면 decision set에 goal.do follow, 그 자리에서 기다리며 청하면 decision hold")
                && !briefT.Contains("- help(선택)") && !briefT.Contains("\"help\": \"grave\"") && !briefT.Contains("say와 follow로 호스트에게 도움을 청한다") && !briefT.Contains("따라가며 청하면 follow,"),
            "brief (chat ask, 2026-11-23): the 3-downs exception asks the host by say, whatever the decision; no \"help\" mark (the say is judged beside the answer)");
        Program.Check(briefT.Contains("네 say는 늘 바로 채팅에 나간다. reply가 null인 동안 그 무덤의 도움을 청하는 say가 도움 요청으로 셈해질 때마다 times가 1 늘고 said가 그 말로 바뀌며 said_ago_s는 0부터 다시 센다")
                && briefT.Contains("거절이면 그 답을 받아들이고 다른 길을 고른다") && !briefT.Contains("3분(180초)") && !briefT.Contains("3번까지") && !briefT.Contains("보류된다")
                && !briefT.Contains("같은 부탁을 다시 하지 말고") && !briefT.Contains("5분 뒤 한 번만 더"),
            "brief (2026-11-23, user decision B): open_requests states the facts — the say goes out at once, each counted say adds 1 to times and restarts said_ago_s; a reply is read, a refusal taken — no gap, cap or held say");
        {
            // the brief's open_requests line is a field line (b.f.open_requests, not the fixed part): the CLI's cached fixed part does not change
            string secs = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief-sections.json"));
            string orLine = System.Array.Find(secs.Split('\n'), l => l.Contains("\"id\": \"b.f.open_requests\"")) ?? "";
            Program.Check(orLine.Contains("\"kind\": \"field\"") && !orLine.Contains("\"fixed\""),
                "brief (review HEAD C2): the open_requests line is a field section shown only with open requests — not in the cached fixed part");
        }
        int gate = plan.IndexOf("        if (!string.IsNullOrEmpty(a.say))\n        {\n            S._ansTaken = true;\n            Say(a.say);\n            try { AIVitals.GraveHelpSaid("), askBranch = plan.IndexOf("if (a.decision == \"keep\" || a.decision == \"ask\")");
        Program.Check(gate > 0 && askBranch > gate, "wiring (2026-11-19 item 4): every decision's say, ask included, is asked about before the decision's branch");
        Program.Check(plan.Contains("AIVitals.GraveHelpHeard(text, direct);") && plan.Contains("public static void OnHostSaid(World server, Entity player, string text, int lineSeq = 0, bool direct = true)"),
            "wiring: the host's line comes with whether it names this member");
        Program.Check(chat.Contains("AIPlanner.OnHostSaid(server, _serverPlayer, said, hostLine.Seq, AIMention.Spans(text, MentionNames).Exists(s => s.Name.Id == a.Id));"),
            "wiring (review fix): direct = the line names this member (not only @모두)");
        int settled = plan.IndexOf("private static void AlertsSettled(int reportId, bool taken)");
        Program.Check(settled > 0 && plan.IndexOf("AIVitals.GraveHelpAnswered(taken);", settled) > settled && plan.IndexOf("AIVitals.GraveHelpAnswered(taken);", settled) < plan.IndexOf("FindTold(S.FindAlert.Answered());", settled),
            "wiring (review fix): the answer taken or lost settles the carried reply (with the report's alerts)");
        Program.Check(gat.Contains("AIVitals.SettleAsks(F.Unix);") && fz.Contains("string openReq = TrimTrailingComma(AIReportVitals.OpenRequestsField(input.Vitals, esc));") && fz.Contains("if (!string.IsNullOrEmpty(openReq)) parts.Add(openReq);")
            && gat.IndexOf("AIVitals.SettleAsks(") > gat.IndexOf("AIVitals.PruneLosses(F.NowT);") && gat.IndexOf("AIVitals.PruneLosses(F.NowT);") > 0
            && fz.IndexOf("OpenRequestsField") > fz.IndexOf("\\\"lost_on_down\\\""), "wiring: open_requests after lost_on_down in 4-zone state.body (Settle sees the pruned graves: Gather's order), only when one is open");
        Program.Check(vit.Contains("AIGraveAsk.Close(S.Asks, AIGraveAsk.StSessionEnd)") && vit.Contains("AIGraveAsk.Settle(S.Asks, S.Losses, u)")
            && vit.Contains("AIGraveAsk.Answered(S.Asks, taken, S.Losses)") && vit.Contains("GRAVE: help judgement failed for the say near grave"),
            "wiring: the connection's end closes, the report settles first, the taken answer closes, a failed judgement is logged");
        string core = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIGraveAsk.cs"));
        Program.Check(core.Contains("TODO(합본 뒤 리팩토링") && core.Contains("AreaAsk"), "note: to be merged with 기지범위's AreaAsk after the next 합본");
    }
}
