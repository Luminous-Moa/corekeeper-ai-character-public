// K1A (제작 Celeris K1 구현 A, 2026-11-13): the craft side's yes/no unit (Core/AICraftAsk.cs) —
//   - the words are the simulation's P7b byte for byte (fixtures/craftask/k1-p7b.json, made by craftask-fixture.mjs from
//     k1/yn-harness.mjs buildBody): scene → K1Facts → K1Text → AIYesNoBody.Build, both orders
//   - the record's facts are the scene form (read back, they make the same words)
//   - the later steps counted on one bag (K1Later = laterFacts), the candidate and the code's screen (K1Rule)
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public static class CraftAskTests
{
    static string Sha(string s) { using (var h = SHA256.Create()) { var b = h.ComputeHash(Encoding.UTF8.GetBytes(s)); var sb = new StringBuilder(); foreach (var x in b) sb.Append(x.ToString("x2")); return sb.ToString(); } }
    static int? I(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is double x ? (int?)(int)x : null;
    static double? D(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is double x ? (double?)x : null;
    static bool? Bo(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is bool b ? (bool?)b : null;
    static string Sn(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is string s ? s : null;

    // a scene of k1/scenes.json (or the record's facts) as K1Facts
    internal static K1Facts FromScene(Dictionary<string, object> s)
    {
        var f = new K1Facts { Trigger = Sn(s, "계기") ?? "" };
        var t = ExpJson.GetO(s, "대상"); f.TargetStep = Sn(t, "단계"); f.TargetNo = I(t, "순번") ?? 0;
        var st = ExpJson.GetO(s, "상황"); var me = ExpJson.GetO(st, "나"); var sm = ExpJson.GetO(st, "제련"); var pl = ExpJson.GetO(st, "계획");
        f.Name = Sn(me, "이름") ?? ""; f.Hp = I(me, "체력"); f.HpMax = I(me, "최대체력"); f.Hunger = I(me, "배고픔"); f.HungerAgeS = I(me, "배고픔몇초전");
        f.Downs5m = I(me, "최근5분쓰러짐"); f.Enemies = I(me, "보이는적"); f.EnemiesAgeS = I(me, "보이는적몇초전");
        var pos = ExpJson.GetO(me, "자리"); if (pos != null) { f.X = D(pos, "x"); f.Y = D(pos, "y"); }
        f.Station = Sn(sm, "시설") ?? ""; f.Output = Sn(sm, "결과물") ?? ""; f.Left = I(sm, "남은초") ?? 0; f.Coming = I(sm, "더나올개수"); f.PerItemS = D(sm, "개당초");
        f.TakeWantN = I(sm, "꺼내기단계가원하는수"); f.TakeWantText = Sn(sm, "꺼내기단계가원하는수"); f.BagOutput = I(sm, "가방결과물"); f.OthersPut = I(sm, "다른멤버가5분안에넣음") ?? 0;
        f.StepNow = Sn(pl, "지금단계"); f.TakeStep = Sn(pl, "꺼내기단계"); f.Tracked = Bo(pl, "추적맞음"); f.HostOrder = Bo(pl, "호스트지시따름");
        if (pl != null && pl.TryGetValue("뒤단계", out var lv) && lv is List<object> rows)
        {
            f.Later = new List<K1Row>();
            foreach (var o in rows)
            {
                var r = o as Dictionary<string, object>;
                f.Later.Add(new K1Row
                {
                    Step = Sn(r, "단계"), Kind = Sn(r, "종류"), Item = Sn(r, "대상물"), NeedsOutput = Bo(r, "결과물필요"), CanNow = Bo(r, "지금가능"), Why = Sn(r, "까닭") ?? "",
                    Place = Sn(r, "자리"), Dist = D(r, "거리칸"), RoundTrip = D(r, "예상초"), Mats = Sn(r, "재료"),
                    Pick = Bo(r, "곡괭이"), HasPick = r.ContainsKey("곡괭이"), RecipientSeen = Bo(r, "받는사람보임"), HasRecipientSeen = r.ContainsKey("받는사람보임"),
                });
            }
        }
        if (st != null && st.TryGetValue("가방", out var bv) && bv is Dictionary<string, object> bag)
        {
            f.Bag = new List<KeyValuePair<string, int>>();
            foreach (var kv in bag) f.Bag.Add(new KeyValuePair<string, int>(kv.Key, kv.Value is double x ? (int)x : 0));
        }
        f.BagAgeS = I(st, "가방몇초전");
        return f;
    }

    static string FirstDiff(string a, string b)
    {
        int n = Math.Min(a.Length, b.Length), i = 0;
        while (i < n && a[i] == b[i]) i++;
        return $"at {i}: game '…{a.Substring(Math.Max(0, i - 20), Math.Min(60, a.Length - Math.Max(0, i - 20)))}' sim '…{b.Substring(Math.Max(0, i - 20), Math.Min(60, b.Length - Math.Max(0, i - 20)))}'";
    }

    public static void Run()
    {
        // ---- 1. the P7b words of the simulation, byte for byte
        string file = Path.Combine(Repo.Root, "Tools", "core-tests", "fixtures", "craftask", "k1-p7b.json");
        var fx = ExpJson.Parse(File.ReadAllText(file)) as Dictionary<string, object>;
        string model = ExpJson.GetS(fx, "model");
        var list = fx != null && fx.TryGetValue("scenes", out var sv) ? sv as List<object> : null;
        int same = 0, all = 0, sameNo = 0; string bad = null; var kinds = new HashSet<string>();
        foreach (var o in list ?? new List<object>())
        {
            var c = o as Dictionary<string, object>; all++;
            var f = FromScene(ExpJson.GetO(c, "scene"));
            var text = K1Text.Text(f);
            string yf = AIYesNoBody.Build(model, text, true), nf = AIYesNoBody.Build(model, text, false), want = ExpJson.GetS(c, "yesFirst");
            if (yf == want) { same++; kinds.Add(ExpJson.GetS(c, "kind")); } else if (bad == null) bad = $"{ExpJson.GetS(c, "id")} {FirstDiff(yf, want)}";
            if (Sha(nf) == ExpJson.GetS(c, "noFirstSha256")) sameNo++; else if (bad == null) bad = $"{ExpJson.GetS(c, "id")} no-first sha differs (length game {nf.Length}, sim {ExpJson.GetI(c, "noFirstLength")})";
        }
        Program.Check(all >= 18 && same == all && sameNo == all, $"K1A P7b: the game's request bodies are the simulation's byte for byte — {same}/{all} yes-first, {sameNo}/{all} no-first ({kinds.Count} kinds of target){(bad == null ? "" : " — " + bad)}");
        var t0 = K1Text.Text(FromScene(ExpJson.GetO((list[0] as Dictionary<string, object>), "scene")));
        Program.Check(t0.CriterionJoin == " " && string.IsNullOrEmpty(t0.Persona) && t0.Criterion == K1Text.Criterion && !t0.Criterion.Contains("2배") && !t0.Criterion.Contains("2 배"),
            "K1A P7b: the criterion is joined with a space, no persona line, the criterion has no '2배'");
        bool oneSided = false;
        foreach (var o in list) { var tt = K1Text.Text(FromScene(ExpJson.GetO(o as Dictionary<string, object>, "scene"))); string w = tt.Yes + tt.YesFact + tt.No + tt.NoFact; if (w.Contains("늦어진다") || w.Contains("아무것도 못 한다")) oneSided = true; }
        Program.Check(!oneSided, "K1A P7b: no one-sided cost phrase ('꺼내기가 늦어진다', '아무것도 못 한다') in the choices");

        // ---- 2. the record's facts are the scene form: read back they make the same words
        int round = 0, roundAll = 0; string rbad = null;
        foreach (var o in list)
        {
            var f = FromScene(ExpJson.GetO(o as Dictionary<string, object>, "scene")); roundAll++;
            string json = K1Json.Facts(f, K1Rule.Screen(f, f.Target), "\"멤버\":\"t\",\"t\":1.5");
            var back = ExpJson.Parse(json) as Dictionary<string, object>;
            var g = FromScene(back);
            string a = AIYesNoBody.Build(model, K1Text.Text(f), true), b = AIYesNoBody.Build(model, K1Text.Text(g), true);
            bool ok = back != null && a == b && ExpJson.GetS(back, "q") == "K1" && ExpJson.GetO(back, "특징") != null && ExpJson.GetS(ExpJson.GetO(back, "출처"), "판") == "game" && ExpJson.GetS(ExpJson.GetO(back, "출처"), "멤버") == "t";
            if (ok) round++; else if (rbad == null) rbad = ExpJson.GetS(o as Dictionary<string, object>, "id") + (back == null ? " not JSON" : " " + FirstDiff(a, b));
        }
        Program.Check(round == roundAll, $"K1A facts: the record's facts (scene form + 특징 + 출처) parse and read back into the same words — {round}/{roundAll}{(rbad == null ? "" : " — " + rbad)}");
        {
            var f = FromScene(ExpJson.GetO(list.Find(o => ExpJson.GetS(o as Dictionary<string, object>, "id") == "K1-063") as Dictionary<string, object>, "scene"));
            var ft = ExpJson.GetO(ExpJson.Parse(K1Json.Facts(f, null, null)) as Dictionary<string, object>, "특징");
            Program.Check(ExpJson.GetD(ft, "remainS") == 74 && ExpJson.GetD(ft, "candDist") == 2.9 && ExpJson.GetD(ft, "candRoundTripS") == 2.5 && ExpJson.GetD(ft, "candSlackS") == 71.5
                && ExpJson.GetD(ft, "laterSteps") == 6 && ExpJson.GetD(ft, "doableLater") == 4 && ExpJson.GetD(ft, "hpFrac") == 1 && ExpJson.GetS(ft, "candKind") == "craft" && ft.ContainsKey("reportAgeS") && !ft.ContainsKey("branchAsked"),
                "K1A facts: 특징 K1-063 as features.json (remainS 74, candDist 2.9, candRoundTripS 2.5, candSlackS 71.5, laterSteps 6, doableLater 4, hpFrac 1; branchAsked left out)");
        }

        // ---- 3. the later steps on one bag (laterFacts), the candidate
        {
            var w = new K1LaterWorld
            {
                Bag = new Dictionary<string, int> { { "CopperBar", 7 }, { "Wood", 3 }, { "CopperMiningPick", 1 }, { "Torch", 2 } }, Output = "CopperBar", Station = "station:Furnace@0,0", MeX = 0, MeY = 0,
                Mines = id => id.EndsWith("MiningPick", StringComparison.Ordinal),
                Recipe = (item, n) => item == "CopperHelm" ? new K1Recipe { Station = "CopperAnvil", Mats = { ("CopperBar", 5 * n) }, X = 3, Y = 4 }
                    : item == "WoodSword" ? new K1Recipe { Station = "손", Mats = { ("Wood", 2 * n) } } : null,
            };
            var later = new List<PlanStep>
            {
                new PlanStep("explore", null, 0),
                new PlanStep("craft", "CopperHelm", 1),
                new PlanStep("equip", "CopperHelm", 1),
                new PlanStep("craft", "CopperHelm", 1),
                new PlanStep("store", "CopperBar", 0, "chest:3,0"),
                new PlanStep("store", "Torch", 2, "chest:6,8"),
                new PlanStep("gather", "Wood", 3) { CountIs = "total" },
                new PlanStep("gather", "CopperOre", 5),
                new PlanStep("craft", "WoodSword", 1),
            };
            var rows = K1Later.Rows(later, w);
            Program.Check(rows[0].CanNow == true && rows[0].RoundTrip == null && !K1Rule.Allowed(rows[0], "CopperBar"), "K1A later: explore is 'can do now, time unknown' in the words but never a candidate");
            Program.Check(rows[1].CanNow == true && rows[1].NeedsOutput == true && rows[1].Place == "CopperAnvil@3,4" && rows[1].Dist == 5 && rows[1].RoundTrip == 3.5 && rows[1].Mats == "CopperBar 5(가방 7)",
                "K1A later: craft from the bag — the nearest station, 5 tiles, round trip 2×5÷4+1 = 3.5 s, its materials taken off the one bag");
            Program.Check(rows[2].CanNow == true && rows[2].MadeBefore && rows[2].Why == "앞의 뒤 단계에서 만든 것이 가방에 있게 됨" && !K1Rule.Allowed(rows[2], "CopperBar"), "K1A later: equip of what an earlier later step makes — said, not a candidate");
            Program.Check(rows[3].CanNow == false && rows[3].Why == "결과물 CopperBar가 더 있어야 함", "K1A later: the second craft on the same bag lacks the result");
            Program.Check(rows[4].CanNow == false && rows[4].Why.StartsWith("결과물 CopperBar를 다 꺼낸 뒤의 단계", StringComparison.Ordinal), "K1A later: storing the result is the take's whole share — not now");
            Program.Check(rows[5].CanNow == true && rows[5].Dist == 10 && rows[5].RoundTrip == 6 && K1Rule.Allowed(rows[5], "CopperBar"), "K1A later: a store of another item with a count and a chest is a candidate (10 tiles, 6 s)");
            Program.Check(rows[6].NothingToDo && rows[6].Why == "이미 3/3 있음(할 일 없음)" && !K1Rule.Allowed(rows[6], "CopperBar"), "K1A later: a gather total already held — nothing to do, not a candidate");
            Program.Check(rows[7].CanNow == true && rows[7].HasPick && rows[7].Pick == true && rows[7].RoundTrip == null && K1Rule.Allowed(rows[7], "CopperBar"), "K1A later: an ore gather — the pick said, time unknown");
            Program.Check(rows[8].Place == "손 제작" && rows[8].Dist == 0 && rows[8].RoundTrip == 1, "K1A later: a hand craft is here (0 tiles, 1 s)");
            var f = new K1Facts { Output = "CopperBar", Later = rows, Left = 60 };
            var c = K1Rule.Pick(f);
            Program.Check(c == rows[1], "K1A pick: the first allowed later step (the explore before it is passed over)");
            Program.Check(K1Rule.Pick(f, r => r != rows[1]) == rows[5], "K1A pick: a step put back before (or failing the order check) is passed over to the next");
            Program.Check(K1Later.Rows(later, new K1LaterWorld { Bag = null })[1].Why == "가방을 모름" && K1Later.Rows(null, w) == null, "K1A later: no bag → '가방을 모름'; no later steps known → null");
        }

        // ---- 4. the code's screen (사용자 결정 2026-11-13 손 규칙: never asked)
        {
            K1Row Row(string kind, double? rt, double? guess = null) => new K1Row { Step = kind + " X", Kind = kind, CanNow = true, RoundTrip = rt, Dist = rt == null ? (double?)null : 3, Guess = guess };
            K1Facts F(int left, K1Row cand, int enemies = 0, int hp = 100) { var f = new K1Facts { Left = left, Output = "CopperBar", Enemies = enemies, Hp = hp, HpMax = 100, Later = cand == null ? new List<K1Row>() : new List<K1Row> { cand } }; return f; }
            var cases = new (string what, K1Facts f, K1Verdict want)[]
            {
                ("남은 29초, 후보 있음(왕복 2초)", F(29, Row("craft", 2)), K1Verdict.Wait),
                ("남은 30초, 왕복 15초 (30 ≥ 2×15)", F(30, Row("craft", 15)), K1Verdict.Do),
                ("남은 60초, 후보 없음", F(60, null), K1Verdict.Wait),
                ("남은 60초, 적 1", F(60, Row("craft", 2), enemies: 1), K1Verdict.Wait),
                ("남은 60초, 체력 49%", F(60, Row("craft", 2), hp: 49), K1Verdict.Wait),
                ("남은 60초, 체력 50%", F(60, Row("craft", 2), hp: 50), K1Verdict.Do),
                ("남은 60초, 왕복 30초 (60 ≥ 2×30)", F(60, Row("store", 30)), K1Verdict.Do),
                ("남은 60초, 왕복 30.5초", F(60, Row("store", 30.5)), K1Verdict.Wait),
                ("남은 60초, 밭일 자리 모름(어림 없음)", F(60, Row("farm", null)), K1Verdict.Wait),
                ("남은 60초, 밭일 어림 20초 (60 ≥ 2×20)", F(60, Row("farm", null, 20)), K1Verdict.Do),
                ("남은 200초, 먼 채집 어림 120초 (200 < 2×120)", F(200, Row("gather", null, 120)), K1Verdict.Wait),
                ("남은 200초, 가까운 채집 어림 6초", F(200, Row("gather", null, 6)), K1Verdict.Do),
                ("남은 60초, 어림 20초, 적 1", F(60, Row("farm", null, 20), enemies: 1), K1Verdict.Wait),
                ("남은 25초, 시간 모름", F(25, Row("farm", null)), K1Verdict.Wait),
                ("남은 60초, 시간 모름, 적 2", F(60, Row("farm", null), enemies: 2), K1Verdict.Wait),
            };
            int ok = 0; string fail = null;
            foreach (var c in cases) { var s = K1Rule.Screen(c.f, K1Rule.Pick(c.f)); if (s.Verdict == c.want) ok++; else if (fail == null) fail = $"{c.what}: {s.Verdict} ({s.Why})"; }
            Program.Check(ok == cases.Length, $"K1A screen: {ok}/{cases.Length} cases — <30 s or no candidate wait, enemies / health <50% wait, known round trip ratio {K1Params.Ratio} in code, unknown → the guessed round trip, none → wait{(fail == null ? "" : " — " + fail)}");
            var ex = F(60, Row("explore", null)); Program.Check(K1Rule.Pick(ex) == null && K1Rule.Screen(ex, null).Verdict == K1Verdict.Wait, "K1A screen: an explore later step alone → no candidate → wait (never asked)");
        }

        // ---- 5. one place for the numbers, the key, the options
        Program.Check(K1Params.MinLeftSeconds == 30f && K1Params.MinHpFrac == 0.5f && K1Params.Ratio == 2.0f && K1Params.WalkTilesPerSecond == 4f && K1Params.FarmSecondsPerCount == 0f && K1Params.GatherSecondsPerItem == 0f,
            "K1A params: 30 s, health 50%, ratio 2.0, walk 4 tiles/s, farm / gather work 0 s per count (임시: the walk alone) — K1Params");
        var kr = new K1Row { Step = "craft CopperHelm 1" };
        Program.Check(K1Rule.Key("station:Furnace@1,2|CopperBar|99", 0, kr, 1) == "K1|station:Furnace@1,2|CopperBar|99#0|craft CopperHelm 1#1" && K1Rule.Key("t", 2, null, 0) == "K1|t#2|-",
            "K1A key: take # round | candidate # number (a new round asks again)");
        Program.Check(K1Text.Trigger(false, 74) == "꺼내기 단계에서 가공이 덜 끝나 시설 곁에서 기다리기 시작했다(남은 약 74초)." && K1Text.Trigger(true, 50) == "꺼내기 단계에서 남은 가공 시간이 약 50초다(시설 곁에서 기다리는 중).",
            "K1A words: the two trigger sentences are the simulation's (first wait / back again)");
        Program.Check(K1Fmt.Num(2.9) == "2.9" && K1Fmt.Num(72.0) == "72" && K1Fmt.JsRound(71.5) == 72 && K1Fmt.JsRound(-0.5) == 0 && K1Later.R1(2.25) == 2.3, "K1A numbers: written and rounded as JavaScript does");
    }
}
