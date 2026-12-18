// YN: the yes/no question to the fast decision model (공통 예/아니오 호출부 2026-11-13, Core/AIYesNoCore.cs). No game and no
// network: a fake transport and a clock the test moves.
//   - the request body is byte for byte the simulation's (fixtures/yesno/sim-bodies.json, made by yesno-fixture.mjs from
//     the simulation's own buildBody and wording code)
//   - mean of the two orders, spread, threshold, middle band, the adaptive stop rule
//   - the engine: batches, fixed count, one order only, the time limit, late answers, one question per member + key,
//     questions per minute, reuse, groups, the switch, errors, the cap on calls in flight, wordings, the record line
//   - how it is used: asked every frame or every tick with the handle read at once, failures, nobody reading (검수 A1–A6)
//   - the background record file and the persona file reader
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public static partial class YesNoTests
{
    sealed class Plan { public double Delay = 0.2; public double P = 0.5; public string Http; public bool ThrowOnTake, Never, NoProbs; public int Tokens = 100; }

    sealed class FakeCall : IAIYesNoCall
    {
        public Rig R; public string Json; public bool YesFirst; public double ReadyAt; public Plan Plan; public bool Taken, Aborted;
        public bool Done => !Plan.Never && R.T >= ReadyAt - 1e-9;
        public double DoneAt => R.NoDoneAt || !Done ? double.NaN : ReadyAt;   // the transport's own completion time
        public AIYesNoReply Take()
        {
            Taken = true; R.InFlight--;
            if (Plan.ThrowOnTake) throw new InvalidOperationException("boom");
            if (Plan.Http != null) return new AIYesNoReply { Ok = false, Http = 500, Error = Plan.Http };
            string yv = YesFirst ? "c1" : "c2", nv = YesFirst ? "c2" : "c1";
            if (Plan.NoProbs) return new AIYesNoReply { Ok = true, Http = 200, Choice = Plan.P >= 0.5 ? yv : nv, Tokens = Plan.Tokens };
            return new AIYesNoReply { Ok = true, Http = 200, Choice = Plan.P >= 0.5 ? yv : nv, Values = new[] { "c1", "c2" }, Probs = YesFirst ? new[] { Plan.P, 1 - Plan.P } : new[] { 1 - Plan.P, Plan.P }, Tokens = Plan.Tokens };
        }
        public void Abort() { Aborted = true; R.InFlight--; }
    }

    sealed class Rig : IAIYesNoTransport
    {
        public double T = 100;
        public AIYesNoEngine E = new AIYesNoEngine();
        public List<FakeCall> Calls = new List<FakeCall>();
        public List<string> Logs = new List<string>(), Records = new List<string>();
        public List<(string who, int tokens)> Usage = new List<(string, int)>();
        public Func<int, bool, Plan> Reply = (i, yf) => new Plan();
        public bool ThrowOnSend, NoDoneAt; public int InFlight, MaxInFlight;
        // shipped: the defaults as they are (ten at once, early answer). Otherwise the adaptive way without the early
        // answer, which most checks below were written against (two calls first)
        public Rig(bool shipped = false, bool gap = false)
        {
            E.Config.FailHoldSeconds = 5;   // the hold the checks below count with (shipped: 2, asserted in Defaults / Guards)
            if (!shipped) { E.Config.FixedSamples = 0; E.Config.EarlyMinPerOrder = 0; }
            if (!shipped || !gap) { E.Config.MinReaskSeconds = 0; E.Config.ReaskSpread = false; }   // gap: the least gap between two questions of a key, as shipped
            E.Transport = this; E.Model = () => "celeris-1.1-decision"; E.Clock = () => "2026-11-13T00:00:00Z";
            E.Log = (who, line) => Logs.Add(who + " " + line); E.Usage = (who, t) => Usage.Add((who, t)); E.Cost = t => t * 0.004 / 1e6; E.Record = Records.Add; E.Code = () => "abc1234@yesno";
        }
        public IAIYesNoCall Send(string json, double timeoutSeconds)
        {
            if (ThrowOnSend) throw new InvalidOperationException("no send");
            bool yf = json.Contains("{\"value\":\"c1\",\"description\":\"한다.");
            var p = Reply(Calls.Count, yf);
            var c = new FakeCall { R = this, Json = json, YesFirst = yf, Plan = p, ReadyAt = T + p.Delay };
            Calls.Add(c); InFlight++; MaxInFlight = Math.Max(MaxInFlight, InFlight);
            return c;
        }
        public AIYesNoHandle Ask(string key, bool def = false, AIYesNoOptions o = null, string who = "m1", AIYesNoText t = null) => E.Ask(who, key, t ?? Text(), def, o, T);
        // moves the clock in steps, pumping through TryGet like a caller that reads every frame
        public AIYesNoResult Wait(AIYesNoHandle h, double seconds, double step = 0.05)
        {
            AIYesNoResult r = null;
            for (double end = T + seconds; T < end - 1e-9 && !E.TryGet(h, T, out r); T = Math.Round(T + step, 6)) { }
            E.TryGet(h, T, out r);
            return r;
        }
    }

    static AIYesNoText Text() => new AIYesNoText { Situation = "상황 글\n둘째 줄", Question = "싸울 것인가?", Yes = "한다.", No = "안 한다." };
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;
    static AIYesNoSample S(bool yf, double p, string err = null) => new AIYesNoSample { YesFirst = yf, P = p, Arrived = !double.IsNaN(p), Sent = true, Error = err };

    public static void Run()
    {
        SameAsSimulation();
        Defaults();
        Maths();
        StopRule();
        Sampling();
        LimitsAndLate();
        Gates();
        BandReuseGroup();
        Failures();
        QueueAndWordings();
        RecordAndIdle();
        Usage1(); Usage2(); ReviewRest(); Followup(); Guards();
        RecorderFile();
        RecorderOneFile();
        CodeMark();
        RecorderOrder();
        Persona();
        Notice(); NoticeOverlap();
    }

    // ------------------------------------------------------------ the request body = the simulation's

    static string Sha(string t) { using (var h = SHA256.Create()) return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(t)).Select(b => b.ToString("x2"))); }
    static string FirstDiff(string a, string b)
    {
        int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        string cut(string s) => s.Substring(Math.Max(0, i - 20), Math.Min(s.Length - Math.Max(0, i - 20), 60));
        return $"at {i}: game [{cut(a)}] sim [{cut(b)}]";
    }

    static void SameAsSimulation()
    {
        string file = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "yesno", "sim-bodies.json");
        var fx = ExpJson.Parse(File.ReadAllText(file)) as Dictionary<string, object>;
        Program.Check(fx != null, "sim: the fixture made by yesno-fixture.mjs reads");
        if (fx == null) return;
        string model = ExpJson.GetS(fx, "model");
        var scenes = ExpJson.GetO(fx, "scenes");
        var bad = new Dictionary<string, string>(); var seen = new Dictionary<string, int>(); int whole = 0;
        foreach (Dictionary<string, object> c in (List<object>)fx["cases"])
        {
            var sc = ExpJson.GetO(scenes, ExpJson.GetS(c, "scene"));
            var parts = ExpJson.GetSA(c, "parts");
            var t = new AIYesNoText { Situation = ExpJson.GetS(sc, "situation"), Question = ExpJson.GetS(sc, "question"), Yes = ExpJson.GetS(sc, "yes"), No = ExpJson.GetS(sc, "no") };
            foreach (var p in parts)
            {
                if (p == "facts") { t.YesFact = ExpJson.GetS(sc, "yesFact"); t.NoFact = ExpJson.GetS(sc, "noFact"); }
                else if (p == "criterion") t.Criterion = ExpJson.GetS(sc, "criterion");
                else if (p == "summary") t.Summary = ExpJson.GetS(sc, "summary");
                else if (p.StartsWith("persona:")) t.Persona = ExpJson.GetS(ExpJson.GetO(sc, "personas"), p.Substring(8));
            }
            string variant = ExpJson.GetS(c, "variant"), body = AIYesNoBody.Build(model, t, ExpJson.GetS(c, "order") == "yes_first");
            seen[variant] = seen.TryGetValue(variant, out int n) ? n + 1 : 1;
            string want = ExpJson.GetS(c, "body");
            if (want != "") { whole++; if (body != want && !bad.ContainsKey(variant)) bad[variant] = $"{ExpJson.GetS(c, "scene")} {ExpJson.GetS(c, "order")} {FirstDiff(body, want)}"; }
            if (Sha(body) != ExpJson.GetS(c, "sha256") && !bad.ContainsKey(variant)) bad[variant] = $"{ExpJson.GetS(c, "scene")} {ExpJson.GetS(c, "order")} sha differs (length game {body.Length}, sim {ExpJson.GetI(c, "length")})";
        }
        foreach (var v in new[] { "P1", "P2", "P4", "P5", "P6", "P7a", "P7b" })
            Program.Check(seen.TryGetValue(v, out int n) && n == 24 && !bad.ContainsKey(v), $"sim: wording {v} — the game's request body is the simulation's, byte for byte, in both orders ({n} bodies of 12 scenes){(bad.TryGetValue(v, out var why) ? ": " + why : "")}");
        Program.Check(whole == 14, $"sim: {whole} of the bodies are compared as whole texts too (the first scene), the rest by sha256");
        string madeBad = null; int made = 0;
        foreach (Dictionary<string, object> c in (List<object>)fx["made"])
        {
            var t = new AIYesNoText { Situation = ExpJson.GetS(c, "situation"), Question = ExpJson.GetS(c, "question"), Yes = ExpJson.GetS(c, "yes"), No = ExpJson.GetS(c, "no"), Persona = ExpJson.GetS(c, "persona"), Summary = ExpJson.GetS(c, "summary"), Criterion = ExpJson.GetS(c, "criterion") };
            string body = AIYesNoBody.Build(model, t, ExpJson.GetS(c, "order") == "yes_first"), want = ExpJson.GetS(c, "body");
            made++;
            if ((body != want || Sha(body) != ExpJson.GetS(c, "sha256")) && madeBad == null) madeBad = FirstDiff(body, want);
        }
        Program.Check(made == 6 && madeBad == null, $"sim: quotes, backslashes, control characters, tabs, line ends, an emoji and lone surrogates are written as JSON.stringify writes them; persona on a one-line situation; summary after a trailing line end ({made} bodies){(madeBad != null ? ": " + madeBad : "")}");
        string craftBad = null; int craft = 0;
        foreach (Dictionary<string, object> c in (List<object>)fx["craft"])
        {
            var tx = ExpJson.GetO(c, "text"); var parts = ExpJson.GetSA(c, "parts");
            var t = new AIYesNoText { Situation = ExpJson.GetS(tx, "situation"), Question = ExpJson.GetS(tx, "question"), Yes = ExpJson.GetS(tx, "yes"), No = ExpJson.GetS(tx, "no") };
            if (parts.Contains("facts")) { t.YesFact = ExpJson.GetS(tx, "yesFact"); t.NoFact = ExpJson.GetS(tx, "noFact"); }
            if (parts.Contains("criterion")) { t.Criterion = ExpJson.GetS(tx, "criterion"); t.CriterionJoin = ExpJson.GetS(tx, "criterionJoin"); }
            if (parts.Contains("summary")) t.Summary = ExpJson.GetS(tx, "summary");
            string body = AIYesNoBody.Build(model, t, ExpJson.GetS(c, "order") == "yes_first"), want = ExpJson.GetS(c, "body");
            craft++;
            if ((body != want || Sha(body) != ExpJson.GetS(c, "sha256")) && craftBad == null) craftBad = $"{ExpJson.GetS(c, "scene")} {ExpJson.GetS(c, "variant")} {FirstDiff(body, want)}";
        }
        Program.Check(craft == 24 && craftBad == null, $"sim: the craft simulation's bodies too (k1/yn-harness.mjs P2, P1, P6, P7b of three scenes, both orders: {craft}) — its criterion follows the instructions after one space (CriterionJoin){(craftBad != null ? ": " + craftBad : "")}");
        var asIs = Text(); asIs.Instructions = "통째 지시문."; asIs.Criterion = "안 쓰임";
        Program.Check(AIYesNoBody.Instructions(asIs) == "통째 지시문." && AIYesNoBody.Problem(new AIYesNoText { Situation = "s", Instructions = "i", Yes = "y", No = "n" }) == null, "sim: Instructions given whole is sent as it is (for a simulation that joins its instructions another way)");
        var x = Text(); x.YesFact = "사실 하나."; x.Criterion = "판단 기준: 가."; x.Summary = "요약."; x.Persona = "성격.";
        Program.Check(AIYesNoBody.Input(x) == "상황 글\n성격.\n둘째 줄\n요약." && AIYesNoBody.Instructions(x) == "싸울 것인가? 아래 둘 가운데 지금 더 알맞은 것 하나를 고르시오.\n판단 기준: 가."
            && AIYesNoBody.YesChoice(x) == "한다. 사실 하나." && AIYesNoBody.NoChoice(x) == "안 한다.",
            "sim: persona = the situation's second line, summary = its last line, criterion = a new line after the instructions, a fact = after one space; a part left out adds nothing");
        Program.Check(AIYesNoBody.Problem(Text()) == null && AIYesNoBody.Problem(new AIYesNoText { Situation = "s", Question = "q", Yes = "y", No = " " }) != null && AIYesNoBody.Problem(null) != null,
            "sim: a text without a situation, question or yes / no words is not sent (the simulation throws on empty yes / no)");
    }

    // ------------------------------------------------------------ the shipped defaults: ten at once, answered early when clear

    static void Defaults()
    {
        var c = new AIYesNoConfig();
        Program.Check(c.FixedSamples == 10 && c.EarlyMinPerOrder == 2 && c.EarlyFar == 0.15 && c.EarlySeFactor == 3 && c.LimitSeconds == 0.8 && c.QuestionsPerMinute == 300 && c.MaxConcurrentCalls == 64 && c.FailHoldSeconds == 2 && !c.ReaskSpread && c.MinReaskSeconds == 1,
            "default: the numbers in one place (AIYesNoConfig): ten calls per question, fixed; early answer from 2 per order, 0.15 and 3 standard errors clear; limit 0.8s; runaway guards 300 questions a minute per member and 64 calls in flight; hold after a failure 2s; least gap between two questions of a key 1s");
        // not clear (near the threshold): all ten are waited for
        var r = new Rig(true) { Reply = (i, yf) => new Plan { P = yf ? 0.56 : 0.50, Delay = 0.1 + 0.02 * i } };
        var h = r.Ask("k", false);
        int atOnce = r.Calls.Count;
        var res = r.Wait(h, 1, 0.01);
        Program.Check(atOnce == 10 && r.Calls.Count(x => x.YesFirst) == 5 && res != null && res.Stop == AIYesNoStop.Fixed && res.Received == 10 && res.ReceivedYesFirst == 5 && res.ReceivedNoFirst == 5 && Near(res.P, 0.53) && res.Yes && res.Ms >= 280 && res.Ms <= 290 && r.Usage.Count == 10 && r.Records.Count == 1 && res.SourceText == "model 10/10(yf5 nf5)",
            "default: ten calls go out at once, five with yes first and five with no first; near the threshold all ten are waited for and averaged; usage counts ten calls");
        // clear from the first answers: answered at 2 + 2
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = yf ? 0.92 : 0.88, Delay = 0.1 + 0.05 * i } };
        h = r.Ask("engage", false, new AIYesNoOptions { QuestionId = "fight.engage" });
        res = r.Wait(h, 1, 0.01);
        int recAtAnswer = r.Records.Count, usageAtAnswer = r.Usage.Count;
        Program.Check(res != null && res.Stop == AIYesNoStop.Early && res.Received == 4 && res.ReceivedYesFirst == 2 && res.ReceivedNoFirst == 2 && res.Requested == 10 && res.Sent == 10 && res.Yes && Near(res.P, 0.90) && res.Ms >= 250 && res.Ms <= 260 && usageAtAnswer == 4 && recAtAnswer == 0
            && r.Logs.Count == 1 && r.Logs[0].Contains("n=4/10 batches=1 stop=early") && r.Logs[0].Contains("src=model 4/10(yf2 nf2)"),
            "early: two of each order are back and their mean is clear of the threshold (0.15 and 3 standard errors) → the answer is given then, without waiting for the other six");
        r.T += 0.5; r.E.TryGet(h, r.T, out var same); r.E.Pump(r.T);
        var rec = r.Records.Count == 1 ? ExpJson.Parse(r.Records[0]) as Dictionary<string, object> : null; var fin = ExpJson.GetO(rec, "final"); var smp = rec != null ? (List<object>)rec["samples"] : new List<object>();
        Program.Check(ReferenceEquals(same, res) && res.Received == 4 && r.Usage.Count == 10 && rec != null && ExpJson.GetI(rec, "got") == 4 && Near(ExpJson.GetD(rec, "p"), 0.90) && ExpJson.GetS(rec, "stop") == "early" && ExpJson.GetI(fin, "got") == 10 && ExpJson.GetI(fin, "gotYf") == 5 && Near(ExpJson.GetD(fin, "p"), 0.90) && ExpJson.GetS(fin, "answer") == "yes"
            && smp.Count == 10 && smp.Count(x => ((Dictionary<string, object>)x).ContainsKey("after")) == 6 && smp.All(x => ((Dictionary<string, object>)x)["p"] is double) && r.Logs.Count == 1 && r.E.Live == 0,
            "early: the rest still arrive within the limit — the answer does not change, their usage is counted, and the record line (written once they are all back) has both the values the answer was given from and the final values of all ten");
        // jumping about: not clear at 2 + 2
        double[] ps = { 0.95, 0.45, 0.60, 0.80, 0.9, 0.3, 0.7, 0.6, 0.8, 0.5 };
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = ps[i], Delay = 0.1 + 0.02 * i } };
        res = r.Wait(r.Ask("k", false), 1, 0.01);
        Program.Check(res.Stop == AIYesNoStop.Fixed && res.Received == 10, "early: a probability that jumps about is not clear at two per order → all ten are used");
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.1 + 0.05 * i } };
        res = r.Wait(r.Ask("k", false, new AIYesNoOptions { NoEarly = true }), 1, 0.01);
        var r2 = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.1 + 0.05 * i } };
        var res2 = r2.Wait(r2.Ask("k", false, new AIYesNoOptions { Samples = 4 }), 1, 0.01);
        Program.Check(res.Stop == AIYesNoStop.Fixed && res.Received == 10 && res2.Requested == 4 && r2.Calls.Count == 4 && res2.Received == 4, "early: NoEarly waits for every sample; the caller's own count (Samples = 4) is sent as it is");
        var st = new[] { S(true, 0.9), S(false, 0.9), S(true, 0.9) };
        Program.Check(!AIYesNoMath.Early(st, 0.5, 0, 1, c) && AIYesNoMath.Early(st.Concat(new[] { S(false, 0.9) }).ToArray(), 0.5, 0, 1, c) && !AIYesNoMath.Early(new[] { S(true, 0.62), S(false, 0.62), S(true, 0.62), S(false, 0.62) }, 0.5, 0, 1, c)
            && !AIYesNoMath.Early(new[] { S(true, 0.95), S(false, 0.45), S(true, 0.75), S(false, 0.65) }, 0.5, 0, 1, c) && !AIYesNoMath.Early(new[] { S(true, 0.9), S(true, 0.9), S(true, 0.9), S(true, 0.9) }, 0.5, 0, 1, c),
            "early (rule): needs two of each order; a steady 0.62 is not 0.15 clear; a mean of 0.70 with a wide spread is not 3 standard errors clear; one order alone never is");
        // the limit: what came is averaged; a caller that reads only every two seconds gets what is there
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = yf ? 0.56 : 0.50, Delay = i < 6 ? 0.3 : 3 } };
        res = r.Wait(r.Ask("k", false), 1);
        Program.Check(res.Stop == AIYesNoStop.Limit && res.Received == 6 && res.Requested == 10 && res.Ms == 800 && res.SourceText == "model 6/10(yf3 nf3)" && Near(res.P, 0.53), "default: at the limit the answer is the mean of what arrived (6 of 10, three of each order shown)");
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = yf ? 0.56 : 0.50, Delay = 0.3 } };
        h = r.Ask("k", false, new AIYesNoOptions { LimitSeconds = 2 });
        r.T += 2.0; r.E.TryGet(h, r.T, out res);
        Program.Check(res != null && res.Received == 10 && res.Stop == AIYesNoStop.Fixed && res.Source == AIYesNoSource.Model, "default: the caller gives its own limit (2s); a caller that reads once per two-second tick finds all ten answers that are there");
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = yf ? 0.56 : 0.5, Delay = 0.3 } };
        var all4 = new[] { r.Ask("a", false, null, "m1"), r.Ask("a", false, null, "m2"), r.Ask("a", false, null, "m3"), r.Ask("a", false, null, "m4") };
        int out40 = r.Calls.Count, wait40 = r.E.Queued;
        var res4 = all4.Select(x => r.Wait(x, 1)).ToArray();
        Program.Check(out40 == 40 && wait40 == 0 && res4.All(x => x.Received == 10 && x.Ms == 300 && x.Stop == AIYesNoStop.Fixed),
            "default: four members asking one question each at the same time — all 40 calls go out at once, nothing waits, every answer has its ten samples at 0.3s");
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.3 } };
        r.E.Config.MaxConcurrentCalls = 16;
        var hs = new[] { r.Ask("a", false, null, "m1"), r.Ask("a", false, null, "m2"), r.Ask("a", false, null, "m3"), r.Ask("a", false, null, "m4") };
        int inFlight = r.Calls.Count, waiting = r.E.Queued;
        var four = hs.Select(x => r.Wait(x, 1.2)).ToArray();
        Program.Check(inFlight == 16 && waiting == 24 && r.MaxInFlight == 16 && r.Calls.Count == 32 && string.Join("/", four.Select(x => x.Received)) == "10/6/10/6" && string.Join("/", four.Select(x => x.Stop)) == "Fixed/Early/Fixed/Early"
            && four.All(x => x.Source == AIYesNoSource.Model && x.Yes && !x.UsedDefault) && four[0].Ms == 300 && four[1].Ms == 300 && four[2].Ms == 600 && four[3].Ms == 600 && r.E.Queued == 0,
            $"queue: with 16 calls in flight at most, four members asking at once make 40 calls — 16 go out, 24 wait their turn (a question that is clear from its first answers does not send its queued rest; received {string.Join("/", four.Select(x => x.Received))}, sources {string.Join("/", four.Select(x => x.Source))})");
    }

    // ------------------------------------------------------------ numbers

    static void Maths()
    {
        AIYesNoAnswer D(double p, double thr, double band, bool bandDef, bool def, out bool inBand, out bool used) => AIYesNoMath.Decide(p, thr, band, bandDef, def, out inBand, out used);
        Program.Check(D(0.5, 0.5, 0, false, false, out _, out _) == AIYesNoAnswer.Yes && D(0.49, 0.5, 0, false, true, out _, out bool u1) == AIYesNoAnswer.No && !u1 && D(0.3, 0.326, 0, false, true, out _, out _) == AIYesNoAnswer.No && D(0.33, 0.326, 0, false, false, out _, out _) == AIYesNoAnswer.Yes,
            "math: p at or above the caller's threshold is yes, below it no (the default plays no part)");
        Program.Check(D(0.55, 0.5, 0.1, false, true, out bool b1, out bool u2) == AIYesNoAnswer.Undecided && b1 && !u2 && D(0.6, 0.5, 0.1, false, false, out bool b2, out _) == AIYesNoAnswer.Yes && !b2 && D(0.4, 0.5, 0.1, false, true, out bool b3, out _) == AIYesNoAnswer.No && !b3 && D(0.41, 0.5, 0.1, false, true, out bool b4, out _) == AIYesNoAnswer.Undecided && b4,
            "math: inside the middle band (threshold ± band, edges outside) the answer is Undecided");
        Program.Check(D(0.55, 0.5, 0.1, true, true, out bool b5, out bool u5) == AIYesNoAnswer.Yes && b5 && u5 && D(0.55, 0.5, 0.1, true, false, out _, out bool u6) == AIYesNoAnswer.No && u6,
            "math: with BandUsesDefault a p inside the band gives the caller's default (marked InBand and UsedDefault)");
        var r = new AIYesNoReply { Ok = true, Choice = "c2", Values = new[] { "c1", "c2" }, Probs = new[] { 0.37000000476837158, 0.63 } };
        bool ok1 = AIYesNoMath.PYes(r, true, out double p1, out bool pick1), ok2 = AIYesNoMath.PYes(r, false, out double p2, out _);
        bool ok3 = AIYesNoMath.PYes(new AIYesNoReply { Ok = true, Choice = "c2" }, false, out double p3, out bool pick3), ok4 = AIYesNoMath.PYes(new AIYesNoReply { Ok = true, Choice = "c1" }, false, out double p4, out _);
        Program.Check(ok1 && p1 == 0.37 && !pick1 && ok2 && p2 == 0.63 && ok3 && p3 == 1 && pick3 && ok4 && p4 == 0 && !AIYesNoMath.PYes(new AIYesNoReply { Ok = false }, true, out _, out _) && !AIYesNoMath.PYes(new AIYesNoReply { Ok = true, Choice = "c9" }, true, out _, out _),
            "math: the 'yes' probability is the yes choice's value (c1 when yes came first, c2 otherwise; a float's tail is rounded off); no probabilities → 1 / 0 from the pick; an answer naming neither gives nothing");
        var st = AIYesNoMath.Of(new[] { S(true, 0.8), S(true, 0.6), S(true, 0.7), S(false, 0.3), S(false, double.NaN, "HTTP 500") });
        Program.Check(st.N == 4 && st.Yf == 3 && st.Nf == 1 && Near(st.PYf, 0.7) && Near(st.PNf, 0.3) && Near(st.P, 0.5) && Near(st.Std, Math.Sqrt((0.04 + 0 + 0.01 + 0.09) / 3)) && Near(st.Se, Math.Sqrt(0.02 / 2 * (1.0 / 3 + 1.0 / 1)) / 2) && st.FirstError == "HTTP 500",
            "math: p is the mean of the two orders' means (3 yes-first + 1 no-first: 0.5, not the flat 0.6 — the order bias stays averaged out); spread = sample standard deviation of what arrived; a failed sample is not in it");
        var skew = AIYesNoMath.Of(new[] { S(true, 0.80), S(true, 0.84), S(false, 0.40), S(false, 0.44), S(false, 0.42), S(false, 0.40), S(false, 0.44), S(false, 0.42), S(false, 0.40), S(false, 0.44) });
        double within = (2 * 0.02 * 0.02 + 3 * 0.02 * 0.02 + 3 * 0.02 * 0.02 + 2 * 0.0) / 8;
        Program.Check(skew.Yf == 2 && skew.Nf == 8 && Near(skew.P, (0.82 + 0.42) / 2) && Near(skew.Se, Math.Sqrt(within * (1.0 / 2 + 1.0 / 8)) / 2) && skew.Se < 0.01 && skew.Std > 0.15
            && Near(AIYesNoMath.Of(new[] { S(true, 0.9), S(false, 0.5) }).Se, AIYesNoMath.Of(new[] { S(true, 0.9), S(false, 0.5) }).Std / Math.Sqrt(2)),
            "math: the standard error is that of the mean of the two orders' means — from the spread inside each order (the gap between the orders is bias, not noise) and with unequal counts weighed as the mean weighs them (2 + 8); one of each: the plain one");
        var one = AIYesNoMath.Of(new[] { S(true, 0.8), S(true, 0.6) });
        Program.Check(one.N == 2 && !one.Both && Near(one.P, 0.7) && double.IsNaN(one.PNf) && AIYesNoMath.Of(new AIYesNoSample[0]).N == 0 && double.IsNaN(AIYesNoMath.Of(new AIYesNoSample[0]).P),
            "math: one order only → that order's mean, the other NaN; nothing → NaN");
    }

    static void StopRule()
    {
        var c = new AIYesNoConfig();
        AIYesNoStop W(IList<AIYesNoSample> s, int batch, double thr = 0.5, double band = 0, bool fixedN = false, int max = 10) => AIYesNoMath.StopWhy(s, s.Count, batch, fixedN, max, thr, band, c);
        Program.Check(c.FirstBatch == 2 && c.BatchSize == 4 && c.MaxSamples == 10 && c.CloseGap == 0.10 && c.FarFromThreshold == 0.15 && c.SeFactor == 2,
            "stop: the adaptive way's numbers in one place (AIYesNoConfig): first batch 2, then 4 at a time up to 10; gap 0.10, far 0.15, 2 standard errors");
        Program.Check(W(new[] { S(true, 0.90), S(false, 0.82) }, 1) == AIYesNoStop.Far && W(new[] { S(true, 0.30), S(false, 0.40) }, 1) == AIYesNoStop.Far && W(new[] { S(true, 0.10), S(false, 0.12) }, 1, 0.094) == AIYesNoStop.None,
            "stop: first batch, the two orders agree (gap <= 0.10) and the mean is 0.15 or more from the threshold → two samples are enough; the same pair against a threshold right beside it → more");
        Program.Check(W(new[] { S(true, 0.56), S(false, 0.54) }, 1) == AIYesNoStop.None && W(new[] { S(true, 0.95), S(false, 0.70) }, 1) == AIYesNoStop.None,
            "stop: first batch near the threshold, or the two orders far apart → another batch");
        var steady = new[] { S(true, 0.56), S(false, 0.54), S(true, 0.57), S(false, 0.55), S(true, 0.56), S(false, 0.56) };
        var jumpy = new[] { S(true, 0.90), S(false, 0.20), S(true, 0.35), S(false, 0.75), S(true, 0.60), S(false, 0.44) };
        Program.Check(W(steady, 2) == AIYesNoStop.StdError && W(jumpy, 2) == AIYesNoStop.None,
            "stop: later batches — a steady 0.56 is two standard errors clear of 0.5 at six samples; a probability that jumps about is not → more");
        var ten = jumpy.Concat(new[] { S(true, 0.5), S(false, 0.5), S(true, 0.52), S(false, 0.47) }).ToArray();
        Program.Check(W(ten, 3) == AIYesNoStop.Max && W(new[] { S(true, 0.5), S(false, 0.52) }, 1, max: 2) == AIYesNoStop.Max, "stop: the most samples were asked → stop (Max)");
        Program.Check(W(new[] { S(true, 0.9), S(false, double.NaN, "HTTP 500") }, 1) == AIYesNoStop.None && W(new[] { S(true, 0.9), S(false, double.NaN, "x"), S(true, 0.9), S(true, 0.9), S(false, double.NaN, "x"), S(false, double.NaN, "x") }, 2) == AIYesNoStop.None,
            "stop: one order only never settles it (the order bias is not averaged out) → more, until the most");
        Program.Check(W(new[] { S(true, double.NaN, "HTTP 401"), S(false, double.NaN, "HTTP 401") }, 1) == AIYesNoStop.Failed && W(steady, 1, fixedN: true) == AIYesNoStop.Fixed,
            "stop: a batch without one usable answer → Failed (no more are sent); a fixed count never adapts");
        Program.Check(W(new[] { S(true, 0.50), S(false, 0.52) }, 1, 0.5, 0.2) == AIYesNoStop.None && W(new[] { S(true, 0.72), S(false, 0.74) }, 1, 0.5, 0.2) == AIYesNoStop.None && W(new[] { S(true, 0.88), S(false, 0.90) }, 1, 0.5, 0.2) == AIYesNoStop.Far
            && Near(AIYesNoMath.Distance(0.89, 0.5, 0.2), 0.19) && Near(AIYesNoMath.Distance(0.51, 0.5, 0.2), -0.19)
            && !AIYesNoMath.Early(new[] { S(true, 0.5), S(false, 0.5), S(true, 0.5), S(false, 0.5) }, 0.5, 0.2, 1, c) && AIYesNoMath.Early(new[] { S(true, 0.9), S(false, 0.9), S(true, 0.9), S(false, 0.9) }, 0.5, 0.2, 1, c),
            "stop: with a middle band 'clear' means clear of the band on the yes or the no side (distance = |p - threshold| - band); a mean inside the band — however wide the band — is never clear: no early answer, no adaptive stop before the most");
    }

    // ------------------------------------------------------------ the engine

    static void Sampling()
    {
        var r = new Rig { Reply = (i, yf) => new Plan { P = yf ? 0.90 : 0.86 } };
        var h = r.Ask("engage:e1", false, new AIYesNoOptions { QuestionId = "fight.engage" });
        bool early = r.E.TryGet(h, r.T, out _);
        var res = r.Wait(h, 1);
        Program.Check(!early && r.Calls.Count == 2 && r.Calls.Count(c => c.YesFirst) == 1 && res != null && res.Stop == AIYesNoStop.Far && res.Source == AIYesNoSource.Model && res.Yes && !res.UsedDefault && Near(res.P, 0.88) && Near(res.PYesFirst, 0.9) && Near(res.PNoFirst, 0.86) && res.Received == 2 && res.Requested == 2 && res.Batches == 1 && res.Ms == 200,
            "ask: one yes-first and one no-first go out at once; both agree far from the threshold → decided at two (p = their mean, source model, stop far), read by TryGet in the caller's frame");
        Program.Check(r.Usage.Count == 2 && r.Usage.All(u => u.who == "m1" && u.tokens == 100) && res.Tokens == 200 && Near(res.Usd, 200 * 0.004 / 1e6),
            "ask: usage is counted once per answer under the asking member (2 answers = 2 calls, the tokens of each)");
        Program.Check(r.Logs.Count == 1 && r.Logs[0] == "m1 YESNO #1 key=engage:e1 q=fight.engage p=0.88 yf=0.90 nf=0.86 sd=0.03 n=2/2 batches=1 stop=far thr=0.50 band=0.00 ans=yes src=model 2/2(yf1 nf1) ms=200 tok=200 usd=0.000001",
            "ask: one log line per decided question (key, question id, p, both orders, spread, samples, batches, why it stopped, threshold, band, answer, source, time, tokens, cost): " + (r.Logs.Count > 0 ? r.Logs[0] : ""));

        // near the threshold and jumping: 2 → +4 → +4 = 10
        double[] ps = { 0.56, 0.44, 0.90, 0.20, 0.35, 0.75, 0.60, 0.44, 0.52, 0.47 };
        r = new Rig { Reply = (i, yf) => new Plan { P = ps[i] } };
        h = r.Ask("eat", true);
        res = r.Wait(h, 1);
        Program.Check(res != null && r.Calls.Count == 10 && r.Calls.Count(c => c.YesFirst) == 5 && res.Stop == AIYesNoStop.Max && res.Batches == 3 && res.Received == 10 && res.ReceivedYesFirst == 5 && res.ReceivedNoFirst == 5 && Near(res.P, Math.Round(ps.Average(), 4)) && res.Ms == 600
            && string.Join("", res.Samples.Select(s => s.Batch)) == "1122223333" && r.Usage.Count == 10,
            "ask: a probability that jumps about near the threshold → 4 more, then 4 more (each batch half and half, sent when the one before is back whole), the most is 10; every sample is in the mean and in the usage count");
        Program.Check(Near(res.PYesFirst, (0.56 + 0.90 + 0.35 + 0.60 + 0.52) / 5) && Near(res.PNoFirst, (0.44 + 0.20 + 0.75 + 0.44 + 0.47) / 5) && res.Std > 0.15 && res.Samples.All(s => s.Arrived && s.Ms > 0),
            "ask: the result carries each sample (order, batch, p, time), the mean per order and the spread");

        // steady just above the threshold: settled by the standard error after the second batch
        r = new Rig { Reply = (i, yf) => new Plan { P = yf ? 0.57 : 0.55 } };
        res = r.Wait(r.Ask("k"), 1);
        Program.Check(res != null && r.Calls.Count == 6 && res.Stop == AIYesNoStop.StdError && res.Batches == 2 && res.Yes, "ask: steady just above the threshold → six samples settle it (stop stderror), no third batch");

        // a fixed count: all at once, no adapting
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9 } };
        h = r.Ask("k", false, new AIYesNoOptions { Samples = 10 });
        int atOnce = r.Calls.Count;
        res = r.Wait(h, 1);
        Program.Check(atOnce == 10 && r.Calls.Count(c => c.YesFirst) == 5 && res.Stop == AIYesNoStop.Fixed && res.Batches == 1 && res.Received == 10 && r.Usage.Count == 10, "ask: Samples = 10 sends ten at once, five of each order, and never adapts");
        r = new Rig(); r.E.Config.FixedSamples = 6;
        h = r.Ask("k"); int six = r.Calls.Count; var h2 = r.Ask("k2", false, new AIYesNoOptions { MaxSamples = 4 });
        Program.Check(six == 6 && r.Calls.Count == 8, "ask: the settings' fixedSamples makes every question a fixed count; a caller that names its own min / max / batch adapts all the same");
        r = new Rig { Reply = (i, yf) => new Plan { P = yf ? 0.9 : 0.1 } };
        res = r.Wait(r.Ask("k", false, new AIYesNoOptions { MinSamples = 4, MaxSamples = 6, BatchSize = 2 }), 1);
        Program.Check(r.Calls.Count == 6 && string.Join("", res.Samples.Select(s => s.Batch)) == "111122" && res.Batches == 2, "ask: the caller's first batch, batch size and most (4, +2, 6) are used");
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.8, NoProbs = true } };
        res = r.Wait(r.Ask("k"), 1);
        Program.Check(res.P == 1 && res.Samples.All(s => s.FromPick), "ask: answers without probabilities count as 1 / 0 from the pick (marked)");
    }

    static void LimitsAndLate()
    {
        // only the yes-first answers come back in time
        var r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = yf ? 0.2 : 5 } };
        var h = r.Ask("k", false);
        var res = r.Wait(h, 0.5);
        bool before = res == null;
        res = r.Wait(h, 0.5);
        Program.Check(before && res != null && res.Source == AIYesNoSource.OneOrder && res.Stop == AIYesNoStop.Limit && res.UsedDefault && !res.Yes && Near(res.P, 0.9) && res.Received == 1 && res.ReceivedYesFirst == 1 && res.ReceivedNoFirst == 0 && res.Ms == 800 && res.SourceText == "oneorder 1/2(yf1 nf0)",
            "limit: only one order arrived within 0.8s → the default (the order bias is not averaged out), with p and 'oneorder 1/2(yf1 nf0)' for the caller to see");
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = yf ? 0.2 : 5 } };
        res = r.Wait(r.Ask("k", false, new AIYesNoOptions { MinPerOrder = 0 }), 1);
        Program.Check(res.Source == AIYesNoSource.OneOrder && res.Yes && !res.UsedDefault, "limit: with MinPerOrder = 0 the one order's value is used (source still OneOrder)");
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.55 } };
        res = r.Wait(r.Ask("k", true, new AIYesNoOptions { Samples = 6, MinPerOrder = 4 }), 1);
        Program.Check(res.Source == AIYesNoSource.Model && res.UsedDefault && res.Detail == "few" && res.SourceText == "model 6/6(yf3 nf3):few", "limit: fewer samples per order than the caller's minimum → the default, marked 'few'");

        // nothing in time; the answers come later
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = 1.5 } };
        h = r.Ask("slow", true);
        res = r.Wait(h, 1);
        int logsAtLimit = r.Logs.Count, usageAtLimit = r.Usage.Count;
        Program.Check(res != null && res.Source == AIYesNoSource.Timeout && res.Yes && res.UsedDefault && res.Stop == AIYesNoStop.Limit && double.IsNaN(res.P) && res.Received == 0 && res.Ms == 800 && logsAtLimit == 1 && r.Logs[0].Contains("p=- yf=- nf=- sd=- n=0/2") && r.Logs[0].Contains("ans=yes(default) src=timeout 0/2") && usageAtLimit == 0,
            "limit: nothing within the limit → the caller's default at 0.8s, source timeout");
        var h3 = r.Ask("other", false);   // someone asks again: the late answers are read then
        r.T += 1.0; r.E.TryGet(h3, r.T, out _);
        r.E.TryGet(h, r.T, out var again);
        Program.Check(ReferenceEquals(again, res) && again.Source == AIYesNoSource.Timeout && r.Usage.Count(u => u.tokens == 100) >= 2 && r.Logs.Any(l => l.StartsWith("m1 YESNO #1 key=slow late: 2 answer(s) after the limit, dropped (slowest 1500ms, tok=200 counted)")) && res.Samples.All(s => s.Late && !s.Arrived),
            "late: answers after the limit do not change the answer; they are logged once (how many, how slow — their own completion time, not the time they were read) and their tokens are still counted");

        // the limit comes during the second batch
        r = new Rig { Reply = (i, yf) => new Plan { P = yf ? 0.56 : 0.5, Delay = i < 2 ? 0.2 : 2 } };
        res = r.Wait(r.Ask("k", false), 1);
        Program.Check(res.Stop == AIYesNoStop.Limit && res.Source == AIYesNoSource.Model && res.Received == 2 && res.Requested == 6 && res.Sent == 6 && Near(res.P, 0.53) && res.Yes && res.Ms == 800 && res.SourceText == "model 2/6(yf1 nf1)",
            "limit: the limit runs from Ask over all batches — more were asked, the limit came: the answer is from what arrived (2 of 6)");
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.1 } };
        res = r.Wait(r.Ask("k", false, new AIYesNoOptions { LimitSeconds = 0.3, MaxSamples = 2 }), 1);
        Program.Check(res.Ms == 100 && res.Stop == AIYesNoStop.Far, "limit: a hurried caller gives its own limit and most (0.3s, 2)");

        // calls that never come back are aborted a while after the limit
        r = new Rig { Reply = (i, yf) => new Plan { Never = true } };
        h = r.Ask("k", false);
        r.Wait(h, 1);
        int liveAfterLimit = r.E.Live;
        r.T += 3.1; r.E.Pump(r.T);
        Program.Check(liveAfterLimit == 1 && r.E.Live == 0 && r.E.InFlight == 0 && r.Calls.All(c => c.Aborted) && r.Logs.Last().Contains("2 call(s) still out 3.0s after the limit, aborted"),
            "late: a call still out 3s after the limit is aborted and released (one log line)");
    }

    static void Gates()
    {
        var r = new Rig();
        var a = r.Ask("k"); var b = r.Ask("k"); int n1 = r.Calls.Count;
        var c = r.Ask("k", who: "m2"); var d = r.Ask("k2");
        Program.Check(ReferenceEquals(a, b) && n1 == 2 && !ReferenceEquals(a, c) && !ReferenceEquals(a, d) && r.Calls.Count == 6,
            "one at a time: asking again while the same member's same key is in flight gives the same handle and sends nothing; another member or key is its own question");
        var done = r.Wait(a, 1);
        var e = r.Ask("k");
        Program.Check(done != null && !ReferenceEquals(a, e) && !e.Done, "one at a time: once decided, the same key can be asked anew");

        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.01 } };
        for (int i = 0; i < 100; i++) { r.Ask("free" + i); r.T += 0.1; }
        Program.Check(r.Calls.Count == 200 && !r.Logs.Any(l => l.Contains("limit")), "per minute: the guard is far from normal use — a hundred questions in ten seconds all go out");
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.01 } };
        r.E.Config.QuestionsPerMinute = 20;
        var hs = new List<AIYesNoHandle>();
        for (int i = 0; i < 20; i++) { hs.Add(r.Ask("k" + i)); r.T += 0.5; }
        int calls20 = r.Calls.Count;
        var over = r.Ask("k20", true); var over2 = r.Ask("k21", false);
        Program.Check(calls20 == 40 && r.Calls.Count == 40 && over.Done && over.Result.Source == AIYesNoSource.Limit && over.Result.Detail == "per-minute" && over.Result.Yes && over.Result.UsedDefault && over2.Done && !over2.Result.Yes && over.Result.SourceText == "limit:per-minute"
            && r.Logs.Count(l => l.Contains("YESNO BLOCKED member=m1 key=k20 by the per-minute guard (20 questions a minute per member")) == 1 && r.Logs.Count(l => l.Contains("BLOCKED")) == 1,
            "per minute (when a limit is set: 20): the 21st question of a member within a minute is not sent — the default at once (source limit:per-minute), one line that stands out (YESNO BLOCKED …, once a minute per member and cause) however often it is asked");
        var m2 = r.Ask("k", who: "m2"); bool m2Sent = !m2.Done;
        r.T += 51;
        var later = r.Ask("k30");
        Program.Check(m2Sent && !later.Done, "per minute: the count is per member and by questions (not calls); a minute later the member asks again");
    }

    static void BandReuseGroup()
    {
        var r = new Rig { Reply = (i, yf) => new Plan { P = 0.55 } };
        var res = r.Wait(r.Ask("k", true, new AIYesNoOptions { Band = 0.1, Samples = 2 }), 1);
        Program.Check(res.Answer == AIYesNoAnswer.Undecided && !res.Decided && !res.Yes && res.InBand && !res.UsedDefault && r.Logs[0].Contains("ans=undecided"), "band: p inside the caller's middle band → Undecided (the caller leaves things as they are)");
        res = r.Wait(r.Ask("k", true, new AIYesNoOptions { Band = 0.1, Samples = 2, BandUsesDefault = true }), 1);
        Program.Check(res.Yes && res.InBand && res.UsedDefault && r.Logs[1].Contains("ans=yes(default)"), "band: … or the caller's default (the rule's value) when it asks for that");
        res = r.Wait(r.Ask("k", false, new AIYesNoOptions { Threshold = 0.6, Samples = 2 }), 1);
        Program.Check(res.Answer == AIYesNoAnswer.No && !res.UsedDefault && res.Threshold == 0.6, "band: the threshold is the caller's (0.55 against 0.6 → no)");

        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9 } };
        var o = new AIYesNoOptions { ReuseSeconds = 5 };
        var first = r.Wait(r.Ask("k", false, o), 1);
        r.T += 3;
        var h = r.Ask("k", false, new AIYesNoOptions { ReuseSeconds = 5, Threshold = 0.95 });
        Program.Check(r.Calls.Count == 2 && h.Done && h.Result.Reused && Near(h.Result.P, 0.88 + 0.02) && !h.Result.Yes && first.Yes && !first.Reused && h.Result.SourceText == "model 2/2(yf1 nf1)+reused" && h.Result.Id == first.Id && r.Logs.Count == 1,
            "reuse: the same key asked again within ReuseSeconds gets the earlier p without a call (marked reused), judged by this call's threshold");
        r.T += 3;
        var h2 = r.Ask("k", false, o); var h3 = r.Ask("k9", false, o);
        Program.Check(!h2.Done && r.Calls.Count == 6, "reuse: past the seconds it is asked anew; another key is never reused");
        r.Wait(h2, 1);
        var h4 = r.Ask("k", false);
        Program.Check(!h4.Done, "reuse: off by default (ReuseSeconds 0)");
        r = new Rig { Reply = (i, yf) => new Plan { Delay = 9 } };
        var to = r.Wait(r.Ask("k", true, o), 1); int before = r.Calls.Count;
        var h5 = r.Ask("k", true, o); var h5b = r.Ask("k", true, o); var h5c = r.Ask("k", false, o);
        Program.Check(h5.Done && !h5.Result.Reused && h5.Result.Held && h5.Result.Source == AIYesNoSource.Timeout && h5.Result.Yes && h5.Result.UsedDefault && h5.Result.SourceText == "timeout 0/2+held" && ReferenceEquals(h5, h5b) && !h5c.Result.Yes && r.Calls.Count == before && h5.Result.Id == to.Id,
            "hold: a timeout is never reused as an answer — but the same key is not asked again at once either: for FailHoldSeconds the default comes back without a call (marked held; the same handle while the default is the same)");
        r.T += 5.1;
        var h6 = r.Ask("k", true, o);
        Program.Check(!h6.Done && r.Calls.Count == before + 2, "hold: after the hold the key is asked again");

        r = new Rig { Reply = (i, yf) => new Plan { P = i < 2 ? 0.9 : i < 4 ? 0.1 : 0.8, Delay = i < 4 ? 0.2 : 0.4 } };
        r.E.Config.QuestionsPerMinute = 1;
        var texts = new[] { Text(), Text(), Text() };
        var g = r.E.AskGroup("m1", "exit", new[] { "north", "east", "south" }, texts, false, new AIYesNoOptions { Samples = 2 }, r.T);
        r.T += 0.25; bool part = r.E.TryGetGroup(g, r.T, out var none);
        r.T += 0.2; bool all = r.E.TryGetGroup(g, r.T, out var rs);
        Program.Check(r.Calls.Count == 6 && !part && none == null && g.Handles[0].Done && all && rs.Length == 3 && rs[0].Yes && !rs[1].Yes && rs[2].Yes && rs[0].Key == "exit/north" && rs[2].Key == "exit/south" && g.ItemKeys[1] == "east",
            "group: several candidates go out at once under one group key; the group reads as a whole once every item is decided, in the order given");
        var after = r.Ask("k");
        Program.Check(after.Done && after.Result.Source == AIYesNoSource.Limit, "group: a group is one question of the per-minute limit (limit 1: the group went out whole, the next question is over)");
        r = new Rig { Reply = (i, yf) => new Plan { Delay = i < 2 ? 0.1 : 9 } };
        g = r.E.AskGroup("m1", "exit", new[] { "a", "b" }, new[] { Text(), Text() }, true, new AIYesNoOptions { Samples = 2 }, r.T);
        r.T += 0.5; bool notYet = r.E.TryGetGroup(g, r.T, out _);
        r.T += 0.31; bool atLimit = r.E.TryGetGroup(g, r.T, out rs);
        Program.Check(!notYet && atLimit && rs[0].Source == AIYesNoSource.Model && rs[1].Source == AIYesNoSource.Timeout && rs[1].Yes, "group: at the limit the group is whole with the late items on their default");
    }

    static void Failures()
    {
        var r = new Rig(); r.E.On = false;
        var h = r.Ask("k", true); var h2 = r.Ask("k", false);
        r.E.Note("m1", "k", "{\"x\":1}", r.T);
        Program.Check(h.Done && h.Result.Source == AIYesNoSource.Off && h.Result.Yes && h.Result.UsedDefault && !h2.Result.Yes && r.Calls.Count == 0 && r.Logs.Count == 0 && r.Usage.Count == 0 && h.Result.SourceText == "off"
            && r.Records.Count == 2 && r.Records[0].Contains("\"ev\":\"ask\"") && r.Records[0].Contains("\"source\":\"off\"") && r.Records[0].Contains("\"answer\":\"yes\"") && r.Records[0].Contains("\"situation\":\"상황 글\\n둘째 줄\"") && r.Records[1].Contains("\"ev\":\"note\",\"id\":1,"),
            "switch: off → no call and no log; every Ask gives the caller's default at once (source off). The record keeps the decision (one line per key in five seconds, with the words) and the caller's Note");
        var rr = new Rig { Reply = (i, yf) => new Plan { Never = true } };
        var flying = rr.Ask("k"); rr.E.On = false; rr.T += 4; rr.Ask("k2");
        Program.Check(flying.Done && rr.E.Live == 0 && rr.E.InFlight == 0 && rr.Calls.All(c => c.Aborted), "switch: turned off while a question is out — the next Ask still reads and releases what was in flight");

        r = new Rig { Reply = (i, yf) => new Plan { Http = "HTTP 500 upstream" } };
        var res = r.Wait(r.Ask("k", true), 1);
        Program.Check(res.Source == AIYesNoSource.Error && res.Yes && res.UsedDefault && res.Detail == "HTTP 500 upstream" && res.Stop == AIYesNoStop.Failed && r.Calls.Count == 2 && res.Ms == 200 && r.Logs[0].Contains("src=error 0/2:HTTP 500 upstream"),
            "error: HTTP errors on the whole batch → the default as soon as they are back (source error with the cause), no further batch");
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Http = yf ? null : "HTTP 429" } };
        res = r.Wait(r.Ask("k", false, new AIYesNoOptions { MaxSamples = 4, BatchSize = 2 }), 1);
        Program.Check(res.Source == AIYesNoSource.OneOrder && res.UsedDefault && r.Calls.Count == 4 && res.Stop == AIYesNoStop.Max && res.Samples.Count(s => s.Error == "HTTP 429") == 2, "error: one order failing → more are tried up to the most, then the default (one order only)");
        r = new Rig { ThrowOnSend = true };
        h = r.Ask("k", true);
        Program.Check(h.Done && h.Result.Source == AIYesNoSource.Error && h.Result.Yes && h.Result.Detail == "send InvalidOperationException" && r.E.Live == 0 && r.E.InFlight == 0, "error: the send throwing → the default at once (source error), nothing left in flight");
        r = new Rig { Reply = (i, yf) => new Plan { ThrowOnTake = true } };
        res = r.Wait(r.Ask("k", false), 1);
        Program.Check(res.Source == AIYesNoSource.Error && res.Detail == "read InvalidOperationException" && !res.Yes && r.E.InFlight == 0, "error: reading an answer throwing → the default (source error)");
        r = new Rig(); r.E.KeyMissing = () => true;
        h = r.Ask("k", true);
        r.E.KeyMissing = null; r.E.OverBudget = () => true;
        h2 = r.Ask("k", false);
        var h3 = r.Ask("k", true, null, "m1", new AIYesNoText { Situation = "s", Question = "", Yes = "y", No = "n" });
        Program.Check(h.Done && h.Result.Source == AIYesNoSource.Error && h.Result.Detail == "no-key" && h2.Done && h2.Result.Source == AIYesNoSource.Limit && h2.Result.Detail == "cost-cap" && h3.Done && h3.Result.Detail == "empty question" && r.Calls.Count == 0 && r.Logs.Count == 3 && r.Logs.Count(l => l.Contains("BLOCKED member=m1 key=k by the month's cost cap")) == 1 && r.Records.Count == 3 && !string.Join("\n", r.Logs).Contains("Bearer"),
            "error: no API key, the month's cost cap reached, or a text with a part missing → the default without a call");
    }

    static void QueueAndWordings()
    {
        var r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        r.E.Config.MaxConcurrentCalls = 4;
        var h = r.Ask("k", false, new AIYesNoOptions { Samples = 10 });
        int first = r.Calls.Count, queued = r.E.Queued;
        var res = r.Wait(h, 1);
        Program.Check(first == 4 && queued == 6 && res != null && res.Received == 10 && r.MaxInFlight == 4 && res.Ms == 600 && r.Calls.Take(4).Count(c => c.YesFirst) == 2,
            "queue: at most MaxConcurrentCalls are in flight; the rest wait and go out as answers come back, the two orders alternating");
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.5 } };
        r.E.Config.MaxConcurrentCalls = 4;
        var ha = r.Ask("a", false, new AIYesNoOptions { Samples = 4 }, "m1"); var hb = r.Ask("b", false, new AIYesNoOptions { Samples = 4 }, "m2");
        var rb = r.Wait(hb, 1.2);
        Program.Check(r.Wait(ha, 0).Received == 4 && rb.Source == AIYesNoSource.Timeout && rb.Sent == 4 && rb.Requested == 4 && rb.Ms == 800 && r.MaxInFlight == 4,
            "queue: waiting in the queue counts against the limit (the second member's calls went out at 0.5s and missed 0.8s → its default)");
        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.5 } };
        r.E.Config.MaxConcurrentCalls = 2;
        res = r.Wait(r.Ask("a", false, new AIYesNoOptions { Samples = 6 }), 1.5);
        r.T += 0.5; r.E.Pump(r.T);   // the calls in flight come back: the two still queued are dropped, not sent
        Program.Check(res.Sent == 4 && res.Requested == 6 && res.Received == 2 && r.Calls.Count == 4 && res.Samples.Count(s => !s.Sent) == 2 && r.E.Queued == 0,
            "queue: a sample still queued at the limit is never sent (received 2, sent 4 of 6)");

        r = new Rig { Reply = (i, yf) => new Plan { P = 0.9 } };
        var alt = new AIYesNoText { Question = "지금 맞붙을 것인가?" };
        res = r.Wait(r.Ask("k", false, new AIYesNoOptions { Samples = 8, Wordings = new[] { alt } }), 1);
        Program.Check(string.Join("", res.Samples.Select(s => s.Wording)) == "00110011" && string.Join("", res.Samples.Select(s => s.YesFirst ? "y" : "n")) == "ynynynyn"
            && r.Calls.Count(c => c.Json.Contains("지금 맞붙을 것인가? 아래 둘")) == 4 && r.Calls.Count(c => c.Json.Contains("싸울 것인가? 아래 둘")) == 4 && r.Calls.Where(c => c.Json.Contains("지금 맞붙을")).Count(c => c.YesFirst) == 2 && r.Calls.All(c => c.Json.Contains("\"input\":\"상황 글\\n둘째 줄\"")),
            "wordings: other wordings of the question (off unless given) rotate over the sample pairs, each wording in both orders; a part a wording leaves out is the main text's");
        Program.Check(r.Records.Count == 1 && r.Records[0].Contains("\"question\":\"지금 맞붙을 것인가?\"") && r.Records[0].Contains("{\"o\":\"yf\",\"b\":1,\"w\":1,\"p\":0.9000"), "wordings: the record has every wording and which one each sample used");
        r = new Rig();
        r.Ask("k");
        Program.Check(r.Calls.All(c => c.Json == AIYesNoBody.Build("celeris-1.1-decision", Text(), c.YesFirst)), "wordings: without them every sample is the one body of the main text (the engine sends exactly AIYesNoBody.Build)");
    }

    static void RecordAndIdle()
    {
        var r = new Rig { Reply = (i, yf) => new Plan { P = yf ? 0.9 : 0.86 } };
        var t = Text(); t.YesFact = "대상까지 3칸."; t.Persona = "캐릭터 성격: \"대담\"하다.";
        var h = r.Ask("engage:e1", false, new AIYesNoOptions { QuestionId = "fight.engage", FactsJson = "{\"tgtDist\":3,\"hp\":[80,100]}", Band = 0.05 }, "m1", t);
        var res = r.Wait(h, 1);
        var rec = r.Records.Count == 1 ? ExpJson.Parse(r.Records[0]) as Dictionary<string, object> : null;
        var texts = rec != null ? rec["texts"] as List<object> : null; var samples = rec != null ? rec["samples"] as List<object> : null;
        Program.Check(rec != null && !r.Records[0].Contains("\n") && ExpJson.GetS(rec, "ev") == "ask" && ExpJson.GetI(rec, "id") == 1 && ExpJson.GetS(rec, "member") == "m1" && ExpJson.GetS(rec, "key") == "engage:e1" && ExpJson.GetS(rec, "q") == "fight.engage" && ExpJson.GetS(rec, "at") == "2026-11-13T00:00:00Z" && ExpJson.GetS(rec, "model") == "celeris-1.1-decision" && ExpJson.GetS(rec, "code") == "abc1234@yesno"
            && ExpJson.GetS(ExpJson.GetO((Dictionary<string, object>)texts[0], "sent"), "input") == "상황 글\n캐릭터 성격: \"대담\"하다.\n둘째 줄" && ExpJson.GetS(ExpJson.GetO((Dictionary<string, object>)texts[0], "sent"), "yes") == "한다. 대상까지 3칸." && ExpJson.GetS(ExpJson.GetO((Dictionary<string, object>)texts[0], "sent"), "instructions").StartsWith("싸울 것인가? 아래 둘")
            && texts.Count == 1 && ExpJson.GetS((Dictionary<string, object>)texts[0], "situation") == t.Situation && ExpJson.GetS((Dictionary<string, object>)texts[0], "persona") == t.Persona && ExpJson.GetS((Dictionary<string, object>)texts[0], "yesFact") == t.YesFact && ExpJson.GetS((Dictionary<string, object>)texts[0], "question") == t.Question
            && ExpJson.GetD(ExpJson.GetO(rec, "facts"), "tgtDist") == 3,
            "record: one JSON line per decided question — key, question id, member, time, model, the installed code, the whole words (the parts, and the input / instructions / two choices as sent) and the caller's structured facts as JSON");
        Program.Check(rec != null && Near(ExpJson.GetD(rec, "p"), 0.88) && Near(ExpJson.GetD(rec, "pYf"), 0.9) && Near(ExpJson.GetD(rec, "pNf"), 0.86) && ExpJson.GetD(rec, "sd") > 0 && ExpJson.GetI(rec, "n") == 2 && ExpJson.GetI(rec, "got") == 2 && ExpJson.GetI(rec, "gotYf") == 1 && ExpJson.GetI(rec, "gotNf") == 1 && ExpJson.GetI(rec, "batches") == 1 && ExpJson.GetS(rec, "stop") == "far"
            && samples.Count == 2 && ExpJson.GetS((Dictionary<string, object>)samples[0], "o") == "yf" && ExpJson.GetS((Dictionary<string, object>)samples[1], "o") == "nf" && Near(ExpJson.GetD((Dictionary<string, object>)samples[1], "p"), 0.86) && ExpJson.GetI((Dictionary<string, object>)samples[0], "b") == 1 && ExpJson.GetI((Dictionary<string, object>)samples[0], "ms") == 200
            && Near(ExpJson.GetD(rec, "thr"), 0.5) && Near(ExpJson.GetD(rec, "band"), 0.05) && ExpJson.GetS(rec, "answer") == "yes" && ExpJson.GetS(rec, "source") == "model" && ExpJson.GetI(rec, "ms") == 200 && ExpJson.GetI(rec, "tokens") == 200 && rec["default"] is bool df && !df,
            "record: … p, p per order, spread, each sample (order, batch, wording, p, time), how many arrived per order, why it stopped, threshold and band, the default, the answer, the source, the time, tokens and cost");
        r.E.Note("m1", "engage:e1", "{\"won\":true,\"hpLost\":12}", r.T + 20);
        r.E.Note("m1", "engage:e1", "not json \"at all\"", r.T + 21);
        r.E.Note("m1", "never-asked", "[1,2]", r.T + 22);
        var note = r.Records.Count == 4 ? ExpJson.Parse(r.Records[1]) as Dictionary<string, object> : null; var note2 = r.Records.Count == 4 ? ExpJson.Parse(r.Records[2]) as Dictionary<string, object> : null; var note3 = r.Records.Count == 4 ? ExpJson.Parse(r.Records[3]) as Dictionary<string, object> : null;
        Program.Check(note != null && ExpJson.GetS(note, "ev") == "note" && ExpJson.GetI(note, "id") == 1 && ExpJson.GetS(note, "key") == "engage:e1" && ExpJson.GetO(note, "outcome")["won"] is bool won && won && ExpJson.GetD(ExpJson.GetO(note, "outcome"), "hpLost") == 12
            && note2 != null && ExpJson.GetS(note2, "outcome") == "not json \"at all\"" && note3 != null && ExpJson.GetI(note3, "id") == 0,
            "record: Note adds the later outcome as its own line with the question's id and key (the outcome JSON as it is; text that is not JSON goes in as a string so the line stays valid)");
        r.E.RecordOn = false;
        r.Wait(r.Ask("k2"), 1); r.E.Note("m1", "k2", "{}", r.T);
        Program.Check(r.Records.Count == 4 && r.Logs.Count == 2, "record: with the record switched off no line is written (the log line stays)");
        var lim = new Rig(); lim.E.OverBudget = () => true;
        lim.Ask("k");
        lim.Ask("k"); lim.T += 1; lim.Ask("k"); lim.Ask("other"); lim.T += 5; lim.Ask("k");
        Program.Check(lim.Records.Count == 3 && lim.Records.All(x => x.Contains("\"source\":\"limit\",\"detail\":\"cost-cap\"") && x.Contains("\"samples\":[]") && x.Contains("\"usedDefault\":true") && x.Contains("\"p\":null")) && lim.Calls.Count == 0,
            "record: a question answered by the default without a call (limit, off, no key) is a decision too — one line with the words and the source, at most one per key and cause in FailHoldSeconds however often it is asked");

        // nothing happens unless someone asks
        var idle = new Rig();
        idle.E.Pump(idle.T); idle.E.TryGet(null, idle.T, out var nothing);
        Program.Check(idle.Calls.Count == 0 && idle.Logs.Count == 0 && idle.Records.Count == 0 && nothing == null && idle.E.Live == 0, "idle: an engine nobody asks sends, logs and records nothing");
        int logs = r.Logs.Count, calls = r.Calls.Count;
        for (int i = 0; i < 100; i++) { r.T += 0.016; r.E.TryGet(h, r.T, out var same); if (!ReferenceEquals(same, res)) logs = -1; }
        Program.Check(logs == r.Logs.Count && calls == r.Calls.Count && r.E.Live == 0 && r.E.InFlight == 0 && r.E.Queued == 0, "idle: reading a decided handle every frame gives the same result and does nothing else (nothing in flight, no log)");
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories).Where(f => !Path.GetFileName(f).StartsWith("AIYesNo") && File.ReadAllText(f).Contains("AIYesNo")).Select(Path.GetFileName).ToList();
        string game = File.ReadAllText(Path.Combine(scripts, "AIYesNo.cs"));
        Program.Check(!game.Contains("RuntimeInitializeOnLoadMethod") && !game.Contains("MonoBehaviour") && !game.Contains("static AIYesNo()"),
            "idle (source): AIYesNo.cs has no frame hook, no start-up hook and no static constructor — it runs only when a caller calls it");
        Console.WriteLine($"  [note] files using AIYesNo besides its own: {(users.Count == 0 ? "none" : string.Join(", ", users))}");
        Program.Check(game.Contains("new UnityWebRequest(AIDecisionsApi.Settings().Url, \"POST\")") && game.Contains("\"Bearer \" + AIDecisionsApi.ApiKey()") && game.Contains("AIDecisionsApi.Read(req)") && game.Contains("AIDecisionsApi.AddUsage(tokens, usd)") && game.Contains("AIDecisionsApi.Settings().model") && game.Contains("AIDecisionsApi.KeyMissing") && game.Contains("monthlyCapUsd")
            && !game.Contains("GetEnvironmentVariable") && game.Contains("op.completed +=") && !game.Contains("File.Exists("),
            "wiring (source): shared API supplies the address, key, response reader, model, usage and cap. The yes/no request records its own completion time.");
    }

    // a caller's loop: every step it asks and reads the handle it just got (the documented tick form)
    sealed class Seen { public int Model, Default, None, Reused, Held; public double FirstAt = -1, FirstDefaultAt = -1; public List<string> Sources = new List<string>(); }
    static Seen Loop(Rig r, double seconds, double step, AIYesNoOptions o, bool def = false, string key = "k")
    {
        var seen = new Seen(); double start = r.T;
        for (int i = 0; i * step < seconds - 1e-9; i++)
        {
            r.T = Math.Round(start + i * step, 6);
            var h = r.Ask(key, def, o);
            if (!r.E.TryGet(h, r.T, out var x)) { seen.None++; continue; }
            if (seen.FirstAt < 0) seen.FirstAt = r.T - start;
            if (x.UsedDefault && seen.FirstDefaultAt < 0) seen.FirstDefaultAt = r.T - start;
            if (x.Reused) seen.Reused++; else if (x.Held) seen.Held++;
            if (x.UsedDefault) seen.Default++; else if (x.Source == AIYesNoSource.Model) seen.Model++;
            if (seen.Sources.Count == 0 || seen.Sources[seen.Sources.Count - 1] != x.SourceText) seen.Sources.Add(x.SourceText);
        }
        return seen;
    }

    // 검수 A1: asking every frame / tick without keeping the handle
    static void Usage1()
    {
        // every frame, the model answers in 0.2s, no reuse: each answer reaches the caller; the per-minute limit bounds the calls
        var r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        r.E.Config.QuestionsPerMinute = 20;
        var s = Loop(r, 30, 1.0 / 60, new AIYesNoOptions { ReuseSeconds = 0 });
        Program.Check(s.Model == 20 && Near(s.FirstAt, 12.0 / 60) && r.Calls.Count == 200 && r.Usage.Count == 200 && s.Default > 1000 && s.Sources.Contains("limit:per-minute") && r.Logs.Count(l => l.Contains(" p=0.90 ")) == 20,
            $"every frame (Ask + TryGet on the handle just got, ReuseSeconds = 0, a limit of 20 set): each of the 20 answers of the minute reaches the caller once (first at 0.2s), then the per-minute default; 200 calls, not more (model seen {s.Model}, calls {r.Calls.Count})");
        // … with reuse the same key is one question for the whole time
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        s = Loop(r, 30, 1.0 / 60, new AIYesNoOptions { ReuseSeconds = 60 });
        Program.Check(r.Calls.Count == 10 && s.Model == 1800 - 12 && s.Reused == s.Model - 1 && s.Default == 0, $"every frame with ReuseSeconds: one question, its answer every frame after it came ({r.Calls.Count} calls)");
        // every frame, the model never answers
        r = new Rig(true) { Reply = (i, yf) => new Plan { Never = true } };
        s = Loop(r, 30, 1.0 / 60, null, true);
        Program.Check(s.Model == 0 && s.FirstDefaultAt > 0.79 && s.FirstDefaultAt < 0.83 && s.None == 6 * 48 && r.Calls.Count == 60 && s.Held > 1300 && r.Logs.Count(l => l.Contains("src=timeout")) == 6,
            $"every frame, the model silent: the default reaches the caller at the limit (0.8s) and stays while the failure is held; a new try every 5.8s — 6 questions, 60 calls in 30s, 6 timeout lines (first default at {s.FirstDefaultAt:0.00}s, calls {r.Calls.Count}, frames without an answer {s.None})");
        // the craft tick: every 2s, limit 2s, reuse 30s — HTTP 500 every time
        var tick = new AIYesNoOptions { LimitSeconds = 2, ReuseSeconds = 30 };
        r = new Rig(true) { Reply = (i, yf) => new Plan { Http = "HTTP 500 upstream", Delay = 0.3 } };
        s = Loop(r, 40, 2, tick, true);
        Program.Check(Near(s.FirstDefaultAt, 2) && s.None == 5 && s.Default == 15 && s.Model == 0 && r.Calls.Count == 50 && r.Logs.Count(l => l.Contains("src=error")) == 5,
            $"2s tick, HTTP 500 every time: the default is there at the next tick (2s), then held — a new try every 8s: 5 questions, 50 calls in 40s (the review saw 200) (calls {r.Calls.Count}, ticks without an answer {s.None})");
        // … the model silent
        r = new Rig(true) { Reply = (i, yf) => new Plan { Never = true } };
        s = Loop(r, 40, 2, tick, true);
        Program.Check(Near(s.FirstDefaultAt, 2) && s.Default == 15 && s.None == 5 && r.Calls.Count == 50 && r.Logs.Count(l => l.Contains("src=timeout")) == 5,
            $"2s tick, the model silent: the default at the next tick, 5 questions and 50 calls in 40s (the review saw 112 calls and the first default after 40s) (calls {r.Calls.Count})");
        // … the model fine: one question per 30s of reuse
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.3 } };
        s = Loop(r, 40, 2, tick);
        Program.Check(Near(s.FirstAt, 2) && s.Model == 18 && s.None == 2 && s.Default == 0 && r.Calls.Count == 20 && s.Reused == 16,
            $"2s tick, the model fine, ReuseSeconds 30: the answer at the next tick, the same answer for 30s from when it was asked, then a new question (2 questions, 20 calls in 40s) (calls {r.Calls.Count}, reused {s.Reused})");
        // keeping the handle (the skill form) is the same thing
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        var h = r.Ask("k"); var again = r.Ask("k");
        r.T += 0.3; var h2 = r.Ask("k"); bool sameUnread = ReferenceEquals(h, h2) && h2.Done && !h2.Read;
        r.E.TryGet(h, r.T, out _); var h3 = r.Ask("k");
        Program.Check(ReferenceEquals(h, again) && sameUnread && h.Read && !ReferenceEquals(h, h3) && !h3.Done && r.Calls.Count == 20,
            "one at a time: the handle in flight, then the decided handle until someone reads it, then a new question — whether the caller keeps the handle or asks again every time");
        // an unread answer does not wait for ever
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        h = r.Ask("k", false, new AIYesNoOptions { ReuseSeconds = 30 });
        r.T += 300;
        h2 = r.Ask("k", false, new AIYesNoOptions { ReuseSeconds = 30 });
        Program.Check(!ReferenceEquals(h, h2) && !h2.Done && r.Calls.Count == 20 && h.Done && h.Result.Received == 10 && h.Result.Ms == 300000 && h.Result.Samples.All(x => x.Ms == 200),
            "age (검수 A5): a question nobody read, decided 300s later by the next Ask, is neither handed out as fresh nor reused — its age runs from when it was asked; the key is asked anew");
    }

    // 검수 A2, A3: the early answer when nobody reads on
    static void Usage2()
    {
        // first four say yes, the six after say no: answered early, then nobody pumps for five seconds
        var r = new Rig(true) { Reply = (i, yf) => new Plan { P = i < 4 ? 0.9 : 0.1, Delay = 0.1 + 0.05 * i } };
        var h = r.Ask("engage", false);
        var res = r.Wait(h, 1, 0.01);
        bool early = res != null && res.Stop == AIYesNoStop.Early && res.Yes && res.Received == 4 && r.Records.Count == 0;
        r.T += 5; var other = r.Ask("other", false);   // the next thing anyone does
        var rec = r.Records.Count >= 1 ? ExpJson.Parse(r.Records[0]) as Dictionary<string, object> : null; var fin = ExpJson.GetO(rec, "final");
        var smp = rec != null ? ((List<object>)rec["samples"]).Cast<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
        Program.Check(early && rec != null && ExpJson.GetS(rec, "key") == "engage" && smp.Count(x => x.ContainsKey("after")) == 6 && smp.Count(x => x.ContainsKey("late")) == 0 && smp.Max(x => ExpJson.GetI(x, "ms")) == 550 && smp.Min(x => ExpJson.GetI(x, "ms")) == 100
            && ExpJson.GetI(fin, "got") == 10 && Near(ExpJson.GetD(fin, "p"), (0.9 * 2 + 0.1 * 3) / 5) && ExpJson.GetS(fin, "answer") == "no" && ExpJson.GetS(rec, "answer") == "yes" && ExpJson.GetI(rec, "got") == 4 && !r.Logs.Any(l => l.Contains("late:")) && r.Usage.Count == 10,
            "early, nobody reading (검수 A2): the six that came within the limit are 'after', not 'late', with their own times (100–550ms) though they were read 5s later; the record's final values are of all ten — here the early yes and the final no differ, and the line shows it");
        Program.Check(res.Received == 4 && res.Yes && r.E.TryGet(h, r.T, out var same) && ReferenceEquals(same, res), "early: the answer the caller got does not change afterwards");
        // without the transport's own time the old way holds (the time it is read)
        r = new Rig(true) { NoDoneAt = true, Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.1 + 0.05 * i } };
        res = r.Wait(r.Ask("k", false), 1, 0.01);
        r.T += 5; r.E.Pump(r.T);
        Program.Check(res.Stop == AIYesNoStop.Early && res.Samples.Count(x => x.Late) == 6 && res.Samples.Where(x => x.Late).All(x => x.Ms > 5000), "early: a transport that does not know when a call completed falls back to the time it is read (then such samples count as late)");
        // per-sample times on a slow reader, and a limit that is the caller's own
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = yf ? 0.56 : 0.5, Delay = 0.1 + 0.02 * i } };
        h = r.Ask("k", false);
        r.T += 2; r.E.TryGet(h, r.T, out res);
        Program.Check(res != null && res.Stop == AIYesNoStop.Fixed && res.Received == 10 && res.Ms == 2000 && string.Join(",", res.Samples.Select(x => x.Ms)) == "100,120,140,160,180,200,220,240,260,280",
            "slow reader: read once after 2s — every answer that came within the 0.8s limit is used, each with its own time (the answer's Ms is when the caller could have it)");
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = i < 4 ? 0.3 : 1.5 } };
        h = r.Ask("k", true, new AIYesNoOptions { NoEarly = true });
        r.T += 2; r.E.TryGet(h, r.T, out res);
        Program.Check(res.Stop == AIYesNoStop.Limit && res.Received == 4 && res.Samples.Count(x => x.Late) == 6 && res.Source == AIYesNoSource.Model && r.Logs.Any(l => l.Contains("late: 6 answer(s) after the limit, dropped (slowest 1500ms")),
            "slow reader: answers that completed after the limit are late even when they are there at the time of reading (the limit is the caller's, not the reader's pace)");
        // 검수 A3: the early answer waits for the caller's own minimum per order
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.1 + 0.05 * i } };
        res = r.Wait(r.Ask("k", false, new AIYesNoOptions { MinPerOrder = 3 }), 1, 0.01);
        Program.Check(res.Stop == AIYesNoStop.Early && res.Received == 6 && res.ReceivedYesFirst == 3 && res.Yes && !res.UsedDefault && res.Detail == ""
            && !AIYesNoMath.Early(new[] { S(true, 0.9), S(false, 0.9), S(true, 0.9), S(false, 0.9) }, 0.5, 0, 3, new AIYesNoConfig()),
            "early (검수 A3): with MinPerOrder = 3 the early answer waits for three of each order (it was given at 2 + 2 and then thrown away as 'few')");
    }

    // 검수 A4, A6 and the small ones
    static void ReviewRest()
    {
        // a group over the per-minute limit is not sent at all
        var r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.1 } };
        r.E.Config.QuestionsPerMinute = 1;
        r.Ask("k");
        var g = r.E.AskGroup("m1", "exit", new[] { "a", "b", "c" }, new[] { Text(), Text(), Text() }, true, null, r.T);
        bool ok = r.E.TryGetGroup(g, r.T, out var rs);
        Program.Check(ok && rs.Length == 3 && rs.All(x => x.Source == AIYesNoSource.Limit && x.Detail == "per-minute" && x.Yes) && r.Calls.Count == 10, "group (검수 A4): a group over the per-minute limit is not sent at all — every item gets the default (it sent the second item on)");
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.1 } };
        r.E.Config.QuestionsPerMinute = 2; r.E.Config.MaxConcurrentCalls = 64;
        g = r.E.AskGroup("m1", "exit", new[] { "a", "b", "c" }, new[] { Text(), Text(), Text() }, true, new AIYesNoOptions { Samples = 2 }, r.T);
        var one = r.Ask("k"); var two = r.Ask("k2");
        Program.Check(g.Handles.All(x => !x.Done) && !one.Done && two.Done && two.Result.Source == AIYesNoSource.Limit, "group: a group that goes out is one question of the limit, whatever its size");

        // code decisions and notes in the same record
        r = new Rig(true);
        r.E.Note("m1", "plan:7", "{\"took\":12}", r.T);                                   // before anything was asked
        r.E.NoteCode("m1", "interleave:3", "craft.interleave", "{\"waitS\":4}", false, r.T);
        r.E.Note("m1", "interleave:3", "{\"done\":true}", r.T + 9);
        r.E.On = false;
        r.E.NoteCode("m2", "interleave:4", "craft.interleave", null, true, r.T + 10);      // the yes/no switch off: still recorded
        var c1 = r.Records.Count == 4 ? ExpJson.Parse(r.Records[1]) as Dictionary<string, object> : null; var n1 = r.Records.Count == 4 ? ExpJson.Parse(r.Records[2]) as Dictionary<string, object> : null; var c2 = r.Records.Count == 4 ? ExpJson.Parse(r.Records[3]) as Dictionary<string, object> : null;
        Program.Check(r.Records.Count == 4 && r.Records[0].Contains("\"ev\":\"note\",\"id\":0,") && c1 != null && ExpJson.GetS(c1, "ev") == "code" && ExpJson.GetS(c1, "source") == "code" && ExpJson.GetS(c1, "answer") == "no" && ExpJson.GetS(c1, "q") == "craft.interleave" && ExpJson.GetS(c1, "key") == "interleave:3"
            && ExpJson.GetD(ExpJson.GetO(c1, "facts"), "waitS") == 4 && ExpJson.GetS(c1, "code") == "abc1234@yesno" && ExpJson.GetI(n1, "id") == ExpJson.GetI(c1, "id") && ExpJson.GetI(c1, "id") > 0 && c2 != null && ExpJson.GetS(c2, "answer") == "yes" && ExpJson.GetS(c2, "member") == "m2" && r.Calls.Count == 0 && r.Logs.Count == 0,
            "record (검수 A6): NoteCode writes a decision the caller's code made (ev code, source code, question id, facts, answer) into the same file, and a later Note carries its id; Note and NoteCode follow the record switch only — before the first Ask and with yes/no switched off too");
        r.E.RecordOn = false; r.E.NoteCode("m1", "x", "q", null, true, r.T); r.E.Note("m1", "x", "{}", r.T);
        Program.Check(r.Records.Count == 4, "record: with the record switched off neither is written");

        // a key with blanks
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.1 } };
        r.Wait(r.Ask("K1|craft CopperHelm 1#1", false, new AIYesNoOptions { QuestionId = "craft interleave" }), 1);
        Program.Check(r.Logs.Count == 1 && r.Logs[0].Contains(" key=K1|craft_CopperHelm_1#1 q=craft_interleave p=") && r.Records[0].Contains("\"key\":\"K1|craft CopperHelm 1#1\"") && AIYesNoEngine.KeyText("a\tb c") == "a_b_c" && AIYesNoEngine.KeyText(null) == "",
            "log: a key with blanks is one token in the log line (blanks → '_'); the record has the key as it is");
    }

    // 반영 확인(yesno-review-2.md) 뒤의 셋
    static void Followup()
    {
        var c = new AIYesNoConfig();
        var lim20 = new AIYesNoEngine(); lim20.Config.QuestionsPerMinute = 20; lim20.Config.ReaskSpread = true;
        Program.Check(c.MinReaskSeconds == 1 && !c.ReaskSpread && c.CodeRepeatSeconds == 30 && new AIYesNoOptions().ReuseSeconds < 0 && Near(new AIYesNoEngine().ReaskGap(), 1) && Near(lim20.ReaskGap(), 3),
            "gap: the defaults in one place — least gap between two questions of a key 1s, as set (the spread, off by default, would make it not less than 60 / the per-minute limit: 3s at 20); NoteCode repeats after 30s");
        // every frame for a whole minute, no ReuseSeconds named: the model's answer all minute long
        var r = new Rig(true, true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        var s = Loop(r, 60, 1.0 / 60, null);
        int quarter(int k) => r.Calls.Count(x => x.ReadyAt - 100.2 >= k * 15 - 1e-6 && x.ReadyAt - 100.2 < (k + 1) * 15 - 1e-6);
        Program.Check(s.Default == 0 && s.Model + s.None == 3600 && s.Model > 2800 && s.None < 14 * 60 && r.Calls.Count == 600 && quarter(0) == 150 && quarter(1) == 150 && quarter(2) == 150 && quarter(3) == 150 && !s.Sources.Any(x => x.StartsWith("limit")) && s.Sources.Contains("model 10/10(yf5 nf5)+reused"),
            $"gap: asked every frame for a minute without ReuseSeconds — a new question every second (60 in the minute, 600 calls, 150 in each quarter), the model's answer in every frame but the 0.2s each question is out, a default never (model frames {s.Model}, default {s.Default}, calls {r.Calls.Count})");
        r = new Rig(true, true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        r.E.Config.QuestionsPerMinute = 20; r.E.Config.ReaskSpread = true;
        s = Loop(r, 60, 1.0 / 60, null);
        Program.Check(s.Default == 0 && r.Calls.Count == 200, $"gap: with a per-minute limit of 20 and the spread on, the gap is 3s — 20 questions spread over the minute, the limit's default never (calls {r.Calls.Count})");
        r = new Rig(true, true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        s = Loop(r, 8, 1.0 / 60, new AIYesNoOptions { ReuseSeconds = 0 });
        Program.Check(r.Calls.Count >= 350 && r.Calls.Count <= 400 && s.Default == 0 && !s.Sources.Any(x => x.EndsWith("+reused")), $"gap: ReuseSeconds = 0 turns it off — every read answer is followed by a new question (five a second: {r.Calls.Count} calls in 8s)");
        r = new Rig(true, true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        r.E.Config.QuestionsPerMinute = 20; r.E.Config.ReaskSpread = false;
        s = Loop(r, 10, 1.0 / 60, null);
        Program.Check(r.Calls.Count == 100 && s.Default == 0, "gap: with a limit set but the spread off the gap is MinReaskSeconds itself (1s: ten questions in ten seconds)");

        // the unread handle is judged by the call that gets it
        r = new Rig(true) { Reply = (i, yf) => new Plan { Never = true } };
        var h = r.Ask("k", false);
        r.T += 1;
        var h2 = r.Ask("k", true);          // decided now (timeout), not read: this call's default is yes
        bool yesNow = ReferenceEquals(h, h2) && h2.Done && !h2.Read && h2.Result.Source == AIYesNoSource.Timeout && h2.Result.Yes && h2.Result.Default && h2.Result.UsedDefault;
        var h3 = r.Ask("k", false);         // and again with no
        Program.Check(yesNow && ReferenceEquals(h, h3) && !h3.Result.Yes && r.Calls.Count == 10 && h3.Result.Id == 1 && h3.Result.Ms == 1000,
            "unread: a failed question nobody read, handed to an Ask with another default, answers with that call's default (the same handle, the same question)");
        r = new Rig(true) { Reply = (i, yf) => new Plan { P = 0.6, Delay = 0.2 } };
        h = r.Ask("k", false);
        r.T += 0.3;
        h2 = r.Ask("k", true, new AIYesNoOptions { Threshold = 0.7 });
        bool noAt07 = h2.Done && !h2.Result.Yes && !h2.Result.UsedDefault && h2.Result.Threshold == 0.7 && Near(h2.Result.P, 0.6);
        h3 = r.Ask("k", true, new AIYesNoOptions { Band = 0.2, BandUsesDefault = true });
        bool bandDefault = h3.Result.Yes && h3.Result.InBand && h3.Result.UsedDefault;
        var h4 = r.Ask("k", false);
        Program.Check(noAt07 && bandDefault && ReferenceEquals(h, h4) && h4.Result.Yes && !h4.Result.UsedDefault && h4.Result.Received == 10 && r.Calls.Count == 10,
            "unread: a model answer nobody read is judged by this call's threshold, band and default (p stays: 0.6 is no at 0.7, the default inside a band of 0.2, yes at 0.5)");

        // NoteCode while the rule holds every tick
        r = new Rig(true);
        for (int i = 0; i < 10; i++) { r.E.NoteCode("m1", "interleave:3", "craft.interleave", "{\"i\":" + i + "}", false, r.T); r.T += 2; }   // 20s of the same answer
        int same = r.Records.Count;
        r.E.NoteCode("m1", "interleave:3", "craft.interleave", null, true, r.T); int changed = r.Records.Count;                               // the answer changes
        r.E.NoteCode("m1", "interleave:3", "craft.interleave", null, true, r.T + 1); r.E.NoteCode("m2", "interleave:3", "craft.interleave", null, true, r.T + 1); r.E.NoteCode("m1", "interleave:4", "craft.interleave", null, true, r.T + 1);
        int others = r.Records.Count;
        r.T += 31; r.E.NoteCode("m1", "interleave:3", "craft.interleave", null, true, r.T);
        r.E.Note("m1", "interleave:3", "{}", r.T);
        Program.Check(same == 1 && changed == 2 && others == 4 && r.Records.Count == 6 && r.Records[0].Contains("\"facts\":{\"i\":0}") && r.Records[1].Contains("\"answer\":\"yes\"") && r.Records[5].Contains("\"ev\":\"note\",\"id\":5,"),
            "code note: called every tick while the rule holds, the same member + key + answer is one line; a new line when the answer changes, for another member or key, and after 30s — a Note carries the last line's id");
        // After Note closes a code decision, a subsequent NoteCode with the same member + key + answer within 30s writes a fresh code id
        r.E.NoteCode("m1", "interleave:3", "craft.interleave", null, true, r.T + 1);
        r.E.Note("m1", "interleave:3", "{\"round\":2}", r.T + 2);
        Program.Check(r.Records.Count == 8 && r.Records[6].Contains("\"ev\":\"code\",\"id\":6,") && r.Records[7].Contains("\"ev\":\"note\",\"id\":6,"),
            "code note: Note clears the repeat guard for that member + key so a re-opened decision within 30s gets a fresh code id");
    }

    // the runaway guards: generous — normal use never meets them, a bug does
    static void Guards()
    {
        // normal: one key asked every frame for a minute, the model fine
        var r = new Rig(true, true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        r.E.Config.FailHoldSeconds = 2;
        var s = Loop(r, 60, 1.0 / 60, null);
        Program.Check(r.Calls.Count == 600 && s.Default == 0 && !r.Logs.Any(l => l.Contains("BLOCKED")) && r.MaxInFlight == 10,
            $"guards: one key asked every frame for a minute (the model fine) — 60 questions, no default, no BLOCKED line (calls {r.Calls.Count})");
        // normal: four members, one question each in the same frame
        r = new Rig(true, true) { Reply = (i, yf) => new Plan { P = yf ? 0.56 : 0.5, Delay = 0.3 } };
        var hs = new[] { "m1", "m2", "m3", "m4" }.Select(m => r.Ask("a", false, null, m)).ToArray();
        int atOnce = r.Calls.Count, waiting = r.E.Queued;
        var rs = hs.Select(x => r.Wait(x, 1)).ToArray();
        Program.Check(atOnce == 40 && waiting == 0 && rs.All(x => x.Received == 10 && x.Ms == 300) && !r.Logs.Any(l => l.Contains("BLOCKED")), "guards: four members asking one question each in the same frame — 40 calls go out at once, nothing waits (64 in flight allowed)");
        // a bug: a new key every frame
        r = new Rig(true, true) { Reply = (i, yf) => new Plan { P = 0.9, Delay = 0.2 } };
        int limited = 0; double firstLimit = -1;
        for (int i = 0; i < 1800; i++)
        {
            r.T = Math.Round(100 + i / 60.0, 6);
            var h = r.Ask("bug" + i, false);
            if (h.Done && h.Result.Source == AIYesNoSource.Limit) { limited++; if (firstLimit < 0) firstLimit = r.T - 100; }
        }
        Program.Check(Near(firstLimit, 5) && limited == 1500 && r.Calls.Count <= 3000 && r.MaxInFlight == 64 && r.Logs.Count(l => l.Contains("BLOCKED member=m1 key=bug300 by the per-minute guard (300 questions a minute per member")) == 1
            && r.Logs.Count(l => l.Contains("BLOCKED") && l.Contains("per-minute")) == 1 && r.Logs.Count(l => l.Contains("BLOCKED") && l.Contains("by the calls-in-flight guard (64 at a time")) == 1,
            $"guards: a caller asking a new thing every frame — after 300 questions (5s) the per-minute guard gives the default and the calls stop; at most 64 are in flight, the rest wait; one BLOCKED line for each guard in the 30s (questions blocked {limited}, calls {r.Calls.Count})");
        // an outage with the shipped hold: a new try every 2.8s
        r = new Rig(true, true) { Reply = (i, yf) => new Plan { Never = true } };
        r.E.Config.FailHoldSeconds = 2;
        s = Loop(r, 28, 1.0 / 60, null, true);
        Program.Check(r.Calls.Count == 100 && s.FirstDefaultAt > 0.79 && s.FirstDefaultAt < 0.83 && s.Model == 0 && !r.Logs.Any(l => l.Contains("BLOCKED")), $"guards: the model silent, one key asked every frame — the default at 0.8s, then held 2s: a new try every 2.8s, 10 questions in 28s (calls {r.Calls.Count})");
    }

    static void RecorderFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "yesno-rec-" + Guid.NewGuid().ToString("N"));
        try
        {
            Exception err = null;
            var w = new AIYesNoRecorder(e => err = e);
            int caller = Environment.CurrentManagedThreadId;
            w.Post(dir, "{\"a\":1}"); w.Post(dir, "{\"b\":\"한글\"}");
            w.Flush();
            for (int i = 0; i < 200 && w.Lines < 2; i++) System.Threading.Thread.Sleep(5);
            string f = w.CurrentFile;
            Program.Check(err == null && f != null && Path.GetFileName(f).StartsWith("yesno-") && f.EndsWith(".jsonl") && File.ReadAllText(f) == "{\"a\":1}\n{\"b\":\"한글\"}\n" && w.Lines == 2,
                "record file: lines are appended in order to <dir>/yesno-<time>.jsonl (UTF-8, one line each), written off the caller's thread or by Flush");
            w.MaxFileBytes = 10;
            w.Post(dir, "{\"c\":3}"); w.Flush();
            string f2 = w.CurrentFile;
            Program.Check(f2 != f && File.ReadAllText(f2) == "{\"c\":3}\n" && Directory.GetFiles(dir).Length == 2, "record file: a file past its size is followed by a new one");
            w.MaxFolderBytes = 1; w.MaxFileBytes = 1;
            w.Post(dir, "{\"d\":4}"); w.Flush();
            Program.Check(Directory.GetFiles(dir).Length == 1 && File.ReadAllText(w.CurrentFile) == "{\"d\":4}\n", "record file: the folder is kept under its cap by deleting the oldest files");
            string blocked = Path.Combine(dir, "blocked"); File.WriteAllText(blocked, "x");
            var w2 = new AIYesNoRecorder(e => err = e);
            w2.Post(Path.Combine(blocked, "sub"), "{}"); w2.Flush();
            Program.Check(err != null && w2.Failures == 1, "record file: a failed write does not throw at the caller; it is reported on the caller's thread at the next Post / Flush");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // 실게임 첫 사용(2026-11-13)의 둘: 한 줄마다 새 파일, 첫 줄의 code 칸이 "pending"
    static void RecorderOneFile()
    {
        string root = Path.Combine(Path.GetTempPath(), "yesno-one-" + Guid.NewGuid().ToString("N"));
        try
        {
            // the folder as the game gives it: Unity's persistentDataPath has '/', Path.Combine adds the platform's separator
            string dir = Path.Combine(Path.Combine(root.Replace('\\', '/') + "/Core Keeper", "AIPlayers"), "yesno");
            Exception err = null;
            var w = new AIYesNoRecorder(e => err = e);
            w.Post(dir, "{\"n\":1}"); w.Flush();
            string f = w.CurrentFile;
            System.Threading.Thread.Sleep(1100);   // the next second: a new file would get another name
            w.Post(dir, "{\"n\":2}"); w.Flush();
            w.Post(dir, "{\"n\":3}"); w.Flush();
            Program.Check(err == null && f != null && w.CurrentFile == f && Directory.GetFiles(dir).Length == 1 && File.ReadAllText(f) == "{\"n\":1}\n{\"n\":2}\n{\"n\":3}\n",
                $"record file: one recorder (one run of the game) writes one file, also when the folder is written with '/' as Unity's persistentDataPath is ({(Directory.Exists(dir) ? Directory.GetFiles(dir).Length : 0)} file(s))");
            string other = dir + "2";
            w.Post(other, "{\"n\":4}"); w.Flush();
            Program.Check(w.CurrentFile != f && Directory.GetFiles(other).Length == 1 && Directory.GetFiles(dir).Length == 1, "record file: another folder starts a file there");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    static void CodeMark()
    {
        string dir = Path.Combine(Path.GetTempPath(), "yesno-code-" + Guid.NewGuid().ToString("N"));
        try
        {
            // the first lines are made while the installed code is still being read: they are written with the value
            var mark = new AIYesNoCodeMark();
            var w = new AIYesNoRecorder { Seal = mark.Seal };
            var e = new AIYesNoEngine { Record = line => w.Post(dir, line), Code = () => mark.Current, Clock = () => "T" };
            e.NoteCode("m1", "k:1", "q1", "{\"waitS\":4}", true, 1);
            e.On = false;
            e.Ask("m1", "k:2", new AIYesNoText { Situation = "s", Question = "q?", Yes = "y", No = "n" }, false, null, 2);
            e.Note("m1", "k:1", "{\"end\":\"done\"}", 3);
            Program.Check(!mark.Ready && mark.Current == mark.Token && mark.Token.StartsWith("pending:"), "code field: before the installed code is read the engine gets the mark's token");
            var t = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(150); mark.Set("abc1234+dirty@yes\"no"); });
            t.Start();
            w.Flush(); t.Join();
            for (int i = 0; i < 400 && w.Lines < 3; i++) System.Threading.Thread.Sleep(5);
            w.Flush();
            string[] lines = File.ReadAllLines(w.CurrentFile);
            Program.Check(lines.Length == 3 && lines[0].StartsWith("{\"ev\":\"code\",") && lines[0].Contains(",\"code\":\"abc1234+dirty@yes\\\"no\",\"facts\":{\"waitS\":4},") && lines[1].StartsWith("{\"ev\":\"ask\",") && lines[1].Contains(",\"code\":\"abc1234+dirty@yes\\\"no\",\"texts\":[")
                && lines[2] == "{\"ev\":\"note\",\"id\":1,\"at\":\"T\",\"t\":3.00,\"member\":\"m1\",\"key\":\"k:1\",\"outcome\":{\"end\":\"done\"}}" && !File.ReadAllText(w.CurrentFile).Contains("pending"),
                "code field: the lines made before the installed code was read (the first code line, the first ask line) are written with the real value — the writing thread waits for it; other lines are written as they are");
            e.NoteCode("m1", "k:3", "q1", null, false, 4); w.Flush();
            Program.Check(mark.Ready && mark.Current == "abc1234+dirty@yes\"no" && File.ReadAllLines(w.CurrentFile).Length == 4 && File.ReadAllLines(w.CurrentFile)[3].Contains(",\"code\":\"abc1234+dirty@yes\\\"no\","), "code field: once read, the value goes into the line as it is made");

            // the value never comes: the line is written after the wait, and the field says why; later lines do not wait again
            var slow = new AIYesNoCodeMark { WaitMs = 200 };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string a = slow.Seal("{\"code\":\"" + slow.Token + "\"}");
            long first = sw.ElapsedMilliseconds; sw.Restart();
            string b = slow.Seal("{\"code\":\"" + slow.Token + "\"}");
            long second = sw.ElapsedMilliseconds;
            Program.Check(a == "{\"code\":\"pending: the install mark was not read within 0.2s of the record's first line\"}" && b == a && first >= 150 && second < 100,
                $"code field: when the installed code is not read within the wait the line is written with the cause in the field, and only the first such line waits ({first}ms, {second}ms)");
            slow.Set(null);
            Program.Check(slow.Seal("x" + slow.Token) == "xunmarked" && slow.Seal("no token") == "no token" && slow.Seal(null) == null, "code field: a late value is used from then on (none: unmarked); a line without the token is untouched");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // 2026-11-14 (CodeMark flaked 2 of 4 gate runs): the worker took the first line and waited in Seal outside the
    // write lock; Flush took the next line, sealed it at once and wrote it first. The interleaving is forced here: the
    // worker's Seal of the first line holds until the test lets it go, and Flush runs on another thread meanwhile.
    static void RecorderOrder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "yesno-order-" + Guid.NewGuid().ToString("N"));
        try
        {
            var firstIn = new System.Threading.ManualResetEventSlim(false);
            var firstGo = new System.Threading.ManualResetEventSlim(false);
            var secondSealed = new System.Threading.ManualResetEventSlim(false);
            var w = new AIYesNoRecorder
            {
                Seal = l =>
                {
                    if (l == "{\"n\":1}") { firstIn.Set(); firstGo.Wait(5000); }
                    else if (l == "{\"n\":2}") secondSealed.Set();
                    return l;
                }
            };
            w.Post(dir, "{\"n\":1}");
            bool workerTookFirst = firstIn.Wait(5000);   // the worker has taken line 1 and waits in its Seal
            w.Post(dir, "{\"n\":2}");                     // queued while the worker waits (no second worker: it is running)
            var flusher = new System.Threading.Thread(() => w.Flush());
            flusher.Start();
            bool secondBeforeFirst = secondSealed.Wait(500);   // the old code: Flush seals (and writes) line 2 now
            firstGo.Set();
            bool flushed = flusher.Join(5000);
            for (int i = 0; i < 400 && w.Lines < 2; i++) System.Threading.Thread.Sleep(5);
            w.Flush();
            string text = w.CurrentFile != null ? File.ReadAllText(w.CurrentFile) : "";
            Program.Check(workerTookFirst && flushed && !secondBeforeFirst && text == "{\"n\":1}\n{\"n\":2}\n" && w.Lines == 2,
                $"record order: while the worker's Seal of an earlier line waits, a Flush on another thread neither seals nor writes a later line — taking, sealing and writing are one step under the write lock (line 2 sealed first: {secondBeforeFirst}; file: {text.Replace("\n", "|")})");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    static void Persona()
    {
        var d = AIYesNoPersona.Parse("﻿# 성격 한 줄\r\nclaude: 캐릭터 성격: 대담하다 — 이길 만하면 나선다.\r\n\r\nGPT : 캐릭터 성격: 조심스럽다.\n*: 캐릭터 성격: 평범하다.\n줄만 있음\n");
        Program.Check(AIYesNoPersona.Of(d, "claude") == "캐릭터 성격: 대담하다 — 이길 만하면 나선다." && AIYesNoPersona.Of(d, "gpt") == "캐릭터 성격: 조심스럽다." && AIYesNoPersona.Of(d, "grok") == "캐릭터 성격: 평범하다." && d.Count == 3,
            "persona: '<member id>: <line>' per line (the line may hold colons; ids ignore case; '#' comments; '*' for the rest)");
        Program.Check(AIYesNoPersona.Of(AIYesNoPersona.Parse(""), "claude") == "" && AIYesNoPersona.Of(AIYesNoPersona.Parse("claude: x"), "gpt") == "" && AIYesNoPersona.Of(null, "claude") == "", "persona: no file, no line for the member → empty (nothing is added to the situation)");
        string core = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIYesNoCore.cs")) + File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIYesNo.cs"));
        Program.Check(!new[] { "\"claude\"", "\"gpt\"", "\"gemini\"", "\"grok\"", "\"Claude\"", "\"ChatGPT\"", "\"Gemini\"", "\"Grok\"" }.Any(core.Contains), "persona: no member id or name is written into the yes/no code");
    }
}
