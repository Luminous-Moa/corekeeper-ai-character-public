// BASEPLANHOSTNOTES: dedicated base_plan / farm_plan host preferences (base-plan.json prefs, AIBasePlanPrefs),
// completely separated from base_area notes (AIBaseArea.HostNotes removed). Verifies prompts, hashes, reread,
// serialization/lenient read, CRUD/cap/normalization/gate/SyncPrefBase, write safety, and game-side wiring.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

public static class BasePlanHostNotesTests
{
    public static void Run()
    {
        Prompts();
        Hashes();
        BasePlanFlowTests.OnlyClaude(Reread);
        Serialization();
        PrefsRules();
        OrderGate();
        SyncAndMove();
        WritesSafety();
        Wired();
    }

    static AIBasePlanSet WithPrefs()
    {
        var set = new AIBasePlanSet();
        AIBasePlanPrefs.Apply(set, new PlanPrefInput { Add = new List<string> { "북쪽에 밭 넓게", "작업실은 동쪽" } }, 0, 0);
        return set;
    }

    static string HostLine(string text) { foreach (var l in text.Split('\n')) if (l.StartsWith("호스트 말: ", StringComparison.Ordinal)) return l; return null; }

    static void Prompts()
    {
        var notes = WithPrefs().PrefTexts();
        var none = new AIBasePlanSet().PrefTexts();
        string want = "호스트 말: " + string.Join(" / ", notes);

        var farm = new FarmPlanInput { FarmRoom = 40, Members = 2 }; farm.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9 });
        farm.HostNotes.AddRange(notes);
        var farm0 = new FarmPlanInput { FarmRoom = 40, Members = 2 }; farm0.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9 });
        farm0.HostNotes.AddRange(none);
        string fp = AIFarmPlanRules.Prompt(farm), fp0 = AIFarmPlanRules.Prompt(farm0);

        var bp = BasePlanMapTests.Room(); bp.HostNotes.AddRange(notes);
        var bp0 = BasePlanMapTests.Room(); bp0.HostNotes.AddRange(none);
        string pp = AIBasePlanMap.Prompt(AIBasePlanMap.Build(bp)), pp0 = AIBasePlanMap.Prompt(AIBasePlanMap.Build(bp0));

        // 6 items x 100 chars (BMP and non-BMP emoji codepoints) fit losslessly in PlanHostNotes.Display (6 items / 600 codepoints)
        var maxSet = new AIBasePlanSet();
        var six = new List<string>();
        for (int i = 0; i < AIBasePlanPrefs.MaxItems; i++) six.Add((char)('a' + i) + new string('x', AIBasePlanPrefs.MaxTextLen - 1));
        AIBasePlanPrefs.Apply(maxSet, new PlanPrefInput { Add = six }, 0, 0);
        string displayed = PlanHostNotes.Display(maxSet.PrefTexts());
        bool lossless = displayed == string.Join(" / ", six);

        var emojiSet = new AIBasePlanSet();
        var sixEmoji = new List<string>();
        for (int i = 0; i < AIBasePlanPrefs.MaxItems; i++) sixEmoji.Add((char)('1' + i) + string.Concat(Enumerable.Repeat("\U0001F33E", AIBasePlanPrefs.MaxTextLen - 1)));
        AIBasePlanPrefs.Apply(emojiSet, new PlanPrefInput { Add = sixEmoji }, 0, 0);
        var emojiNotes = emojiSet.PrefTexts();
        var farmEmoji = new FarmPlanInput { FarmRoom = 40, Members = 2 };
        farmEmoji.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9 });
        farmEmoji.HostNotes.AddRange(emojiNotes);
        var bpEmoji = BasePlanMapTests.Room();
        bpEmoji.HostNotes.AddRange(emojiNotes);
        string wantEmoji = "호스트 말: " + string.Join(" / ", sixEmoji);
        var sixEmojiDiff = new List<string>(sixEmoji);
        sixEmojiDiff[0] = "9" + sixEmojiDiff[0].Substring(1);
        var farmEmojiDiff = new FarmPlanInput { FarmRoom = 40, Members = 2 };
        farmEmojiDiff.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9 });
        farmEmojiDiff.HostNotes.AddRange(sixEmojiDiff);
        var bpEmojiDiff = BasePlanMapTests.Room();
        bpEmojiDiff.HostNotes.AddRange(sixEmojiDiff);
        bool emojiLossless = HostLine(AIFarmPlanRules.Prompt(farmEmoji)) == wantEmoji
            && HostLine(AIBasePlanMap.Prompt(AIBasePlanMap.Build(bpEmoji))) == wantEmoji
            && AIFarmPlanRules.InputHash(farmEmoji) != AIFarmPlanRules.InputHash(farmEmojiDiff)
            && AIBasePlanMap.InputHash(AIBasePlanMap.Build(bpEmoji)) != AIBasePlanMap.InputHash(AIBasePlanMap.Build(bpEmojiDiff));

        Program.Check(notes.Count == 2 && HostLine(fp) == want && HostLine(pp) == want && lossless && emojiLossless,
            $"BASEPLANHOSTNOTES with prefs: both prompts and hashes carry dedicated prefs losslessly (6x100 BMP and emoji codepoints) — {want}");
        Program.Check(none.Count == 0 && HostLine(fp0) == "호스트 말: 없음" && HostLine(pp0) == "호스트 말: 없음",
            "BASEPLANHOSTNOTES none: both prompts say '호스트 말: 없음'");
        Program.Check(AIFarmPlanRules.InputHash(farm) != AIFarmPlanRules.InputHash(farm0) && AIBasePlanMap.InputHash(AIBasePlanMap.Build(bp)) != AIBasePlanMap.InputHash(AIBasePlanMap.Build(bp0)),
            "BASEPLANHOSTNOTES: visible prefs change both hashes");
    }

    static void Hashes()
    {
        (string farm, string layout, string fp, string bp) Inputs(params string[] notes)
        {
            var farm = new FarmPlanInput();
            farm.HostNotes.AddRange(notes);
            var input = BasePlanMapTests.Room();
            input.HostNotes.AddRange(notes);
            var grid = AIBasePlanMap.Build(input);
            return (AIFarmPlanRules.InputHash(farm), AIBasePlanMap.InputHash(grid), AIFarmPlanRules.Prompt(farm), AIBasePlanMap.Prompt(grid));
        }
        var pair = Inputs("a", "b");
        var changed = Inputs("a", "c");
        var joined = Inputs("aÿb");
        Program.Check(pair == Inputs("a", "b") && pair == Inputs("a / b")
            && changed.farm != pair.farm && changed.layout != pair.layout
            && joined.farm != pair.farm && joined.layout != pair.layout,
            "BASEPLANHOSTNOTES both hashes follow displayed text including separators and ÿ");
        string last = new string('x', 599);
        var emojiCutA = Inputs("\U0001F33E\U0001F331", last);
        var emojiCutB = Inputs("\U0001F33E\U0001F33B", last);
        Program.Check(Inputs("old", "1", "2", "3", "4", "5", "6") == Inputs("new", "1", "2", "3", "4", "5", "6")
            && Inputs("ab", last) == Inputs("ac", last) && HostLine(Inputs("ab", last).fp) == "호스트 말: a / " + last
            && emojiCutA == emojiCutB && HostLine(emojiCutA.fp) == "호스트 말: \U0001F33E / " + last
            && HostLine(emojiCutA.bp) == "호스트 말: \U0001F33E / " + last,
            "BASEPLANHOSTNOTES both prompts and hashes ignore text outside six entries and 600 codepoints without splitting surrogate pairs");
    }

    static void Reread()
    {
        foreach (var kind in new[] { AIBasePlanFlow.BasePlan, AIBasePlanFlow.FarmPlan })
        {
            var w = new BasePlanFlowTests.W();
            var farm = new FarmPlanInput { FarmRoom = 40, Members = 2 };
            farm.Seeds.Add(new FarmSeedFact { Seed = "HeartBerrySeed", Crop = "HeartBerry", Bag = 9 });
            var notes = kind == AIBasePlanFlow.BasePlan ? w.In.HostNotes : farm.HostNotes;
            JudgeMap Read() => kind == AIBasePlanFlow.BasePlan ? AIBasePlanFlow.MapOf(w.In, w.Look, w.Ask) : AIBasePlanFlow.MapOf(farm);
            notes.Add("남쪽");
            w.F.Trigger(kind, "base", 0, 0, JudgeWhy.First, w.Now);
            var job = w.Until(30_000).Job;
            if (job == null) { Program.Check(false, $"BASEPLANHOSTNOTES {kind.Name} initial read missing"); continue; }
            w.F.MapRead(job, Read(), w.Now);
            string first = job.MapHash;
            job.Asked = 1;
            job.Retry = "다시";
            foreach (bool change in new[] { false, true })
            {
                if (change) notes[0] = "북쪽";
                w.F.Trigger(kind, "base", 0, 0, JudgeWhy.HostAnswer, w.Now, minR: job.R + 1);
                var read = w.Until(30_000);
                w.F.MapRead(read.Job, Read(), w.Now);
                Program.Check(read.Act == JudgeAct.Read && read.Job == job && job.State == JudgeState.Ready
                    && (change ? job.MapHash != first && job.Asked == 0 && job.Retry == ""
                               : job.MapHash == first && job.Asked == 1 && job.Retry == "다시"),
                    $"BASEPLANHOSTNOTES {kind.Name} reread resets Asked/Retry only for changed notes (changed={change})");
            }
        }
    }

    static void Serialization()
    {
        // Existing files without prefs remain byte-identical
        var empty = new AIBasePlanSet();
        empty.Put(new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 });
        string plain = empty.Write();
        Program.Check(!plain.Contains("\"pref_seq\"") && !plain.Contains("\"pref_base\"") && !plain.Contains("\"prefs\"")
            && AIBasePlanSet.TryRead(plain, out var plainBack) == AIBasePlanSet.ReadResult.Ok && plainBack.Write() == plain,
            "BASEPLANHOSTNOTES serialization: file without prefs preserves bytes exactly");

        // Roundtrip with pref_seq, pref_base, prefs, and preserved unknown extra keys
        var set = WithPrefs();
        set.Prefs[0].Extra = new Dictionary<string, object> { ["tag"] = "v2" };
        set.Extra = new Dictionary<string, object> { ["future_top"] = 42.0 };
        string json = set.Write();
        var warns = new List<string>();
        var rr = AIBasePlanSet.TryRead(json, out var back, warns);
        Program.Check(rr == AIBasePlanSet.ReadResult.Ok && warns.Count == 0 && back.PrefSeq == 2
            && back.HasPrefBase && back.PrefBaseX == 0 && back.PrefBaseY == 0
            && back.Prefs.Count == 2 && back.Prefs[0].Id == "p1" && back.Prefs[0].Text == "북쪽에 밭 넓게"
            && back.Prefs[0].Extra != null && (string)back.Prefs[0].Extra["tag"] == "v2"
            && back.Extra != null && back.Write() == json,
            "BASEPLANHOSTNOTES serialization: pref_seq, pref_base, prefs, and Extra roundtrip cleanly");

        // Lenient read: drops bad entries, normalizes & truncates text, drops dup ID/text, keeps latest 6, clamps PrefSeq
        string long120 = new string('가', 120);
        string messy = "{\"v\":1,\"bases\":[],\"pref_seq\":-5,\"pref_base\":\"bad\",\"prefs\":["
            + "123,"
            + "{\"id\":\"bad\",\"text\":\"무시\"},"
            + "{\"id\":\"p1\",\"text\":\"   \"},"
            + "{\"id\":\"p1\",\"text\":\"하나\\n  둘\"},"
            + "{\"id\":\"p1\",\"text\":\"중복 아이디\"},"
            + "{\"id\":\"p2\",\"text\":\"하나 둘\"},"
            + "{\"id\":\"p3\",\"text\":\"" + long120 + "\"},"
            + "{\"id\":\"p4\",\"text\":\"네번째\"},"
            + "{\"id\":\"p5\",\"text\":\"다섯번째\"},"
            + "{\"id\":\"p6\",\"text\":\"여섯번째\"},"
            + "{\"id\":\"p7\",\"text\":\"일곱번째\"},"
            + "{\"id\":\"p10\",\"text\":\"열번째\"}"
            + "]}";
        var w2 = new List<string>();
        var rr2 = AIBasePlanSet.TryRead(messy, out var mset, w2);
        Program.Check(rr2 == AIBasePlanSet.ReadResult.Ok && !mset.HasPrefBase
            && mset.Prefs.Count == AIBasePlanPrefs.MaxItems
            && mset.Prefs[0].Id == "p3" && mset.Prefs[0].Text.Length == AIBasePlanPrefs.MaxTextLen
            && mset.Prefs[5].Id == "p10" && mset.Prefs[5].Text == "열번째"
            && mset.PrefSeq == 10 && w2.Count >= 6,
            $"BASEPLANHOSTNOTES lenient read: bad/dup entries dropped, text normalized/truncated, latest 6 kept, PrefSeq>=maxIdNum (got count={mset?.Prefs.Count}, seq={mset?.PrefSeq}, warns={w2.Count})");

        // Duplicate text dropped before registering seenIds must not block a later valid entry sharing that ID
        string dupTextThenValidId = "{\"v\":1,\"bases\":[],\"prefs\":["
            + "{\"id\":\"p1\",\"text\":\"동쪽\"},"
            + "{\"id\":\"p2\",\"text\":\"동쪽\"},"
            + "{\"id\":\"p2\",\"text\":\"서쪽\",\"tag\":\"keep\"}"
            + "]}";
        var w3 = new List<string>();
        var rr3 = AIBasePlanSet.TryRead(dupTextThenValidId, out var set3, w3);
        Program.Check(rr3 == AIBasePlanSet.ReadResult.Ok && set3.Prefs.Count == 2
            && set3.Prefs[0].Id == "p1" && set3.Prefs[0].Text == "동쪽"
            && set3.Prefs[1].Id == "p2" && set3.Prefs[1].Text == "서쪽"
            && set3.Prefs[1].Extra != null && (string)set3.Prefs[1].Extra["tag"] == "keep"
            && w3.Count == 1,
            "BASEPLANHOSTNOTES lenient read: dropped duplicate-text entry does not reserve its ID against a later valid entry");
    }

    static void PrefsRules()
    {
        // NormalizeText: control chars, whitespace collapse, surrogate-pair safe 100-codepoint truncation
        string emoji101 = string.Concat(Enumerable.Repeat("\U0001F331", 101));
        string normEmoji = AIBasePlanPrefs.NormalizeText(emoji101, out bool truncEmoji);
        string normCtrl = AIBasePlanPrefs.NormalizeText("  북쪽\r\n\t밭\u0007   넓게  ", out bool truncCtrl);
        Program.Check(truncEmoji && normEmoji.Length == 200 && !char.IsHighSurrogate(normEmoji[normEmoji.Length - 1])
            && !truncCtrl && normCtrl == "북쪽 밭 넓게"
            && AIBasePlanPrefs.SameText("WorkBench  East", "workbench east")
            && AIBasePlanPrefs.NormalizeId(" P42 ") == "p42"
            && AIBasePlanPrefs.NormalizeId("p0") == null && AIBasePlanPrefs.NormalizeId("p01") == null
            && AIBasePlanPrefs.NormalizeId("p1000000000") == null
            && AIBasePlanPrefs.TryParseIdNum("p999999999", out int maxN) && maxN == AIBasePlanPrefs.MaxSeq
            && AIBasePlanPrefs.NormalizeRedesign(" BOTH ") == "both" && AIBasePlanPrefs.NormalizeRedesign("walls") == null,
            "BASEPLANHOSTNOTES normalization: control/space collapse, surrogate-safe 100-cp cut, ID bounds, redesign values");

        // Apply CRUD: clear -> remove -> set -> add, cap 6, no silent eviction, Changed => Tried, pref_base stamp rule
        var set = new AIBasePlanSet();
        var r1 = AIBasePlanPrefs.Apply(set, new PlanPrefInput { Add = new List<string> { "1번", "2번", "3번", "4번", "5번", "6번", "7번" } }, 10, 20);
        Program.Check(r1.Changed && r1.Tried && set.Prefs.Count == 6 && r1.Added.Count == 6 && r1.Errors.Count == 1
            && set.HasPrefBase && set.PrefBaseX == 10 && set.PrefBaseY == 20,
            "BASEPLANHOSTNOTES Apply cap: 7th add rejected without evicting existing 6; pref_base stamped on first add");

        // Existing pref_base is NOT overwritten when adding/editing at another coordinate without SyncPrefBase
        var r2 = AIBasePlanPrefs.Apply(set, new PlanPrefInput
        {
            Remove = new List<string> { "p1", "p99" },
            Set = new List<(string, string)> { ("p2", "2번 수정"), ("p3", "3번"), ("p4", "5번"), ("p88", "없음") },
            Add = new List<string> { "새 항목", "6번" },
        }, 99, 99);
        Program.Check(r2.Changed && r2.Tried && set.Prefs.Count == 6
            && r2.RemovedIds.SequenceEqual(new[] { "p1" })
            && r2.Updated.Count == 1 && r2.Updated[0].Id == "p2" && r2.Updated[0].Text == "2번 수정"
            && r2.Added.Count == 1 && r2.Added[0].Id == "p7" && r2.Added[0].Text == "새 항목"
            && r2.Notes.Count == 2 && r2.Errors.Count == 3
            && set.HasPrefBase && set.PrefBaseX == 10 && set.PrefBaseY == 20,
            "BASEPLANHOSTNOTES Apply order: remove frees slot for add, same-text no-op noted, conflict/missing errored, existing pref_base preserved");

        // Duplicate-only add => Tried=true, Changed=false
        var rDup = AIBasePlanPrefs.Apply(set, new PlanPrefInput { Add = new List<string> { "새 항목" } }, 10, 20);
        Program.Check(!rDup.Changed && rDup.Tried && rDup.Notes.Count == 1 && rDup.Errors.Count == 0,
            "BASEPLANHOSTNOTES Apply dup no-op: Tried=true, Changed=false");

        // Clear + remove missing ID (no error because clear already emptied) + add fresh => stamps new pref_base
        var rClear = AIBasePlanPrefs.Apply(set, new PlanPrefInput { Clear = true, Remove = new List<string> { "p2" }, Add = new List<string> { "다시 시작" } }, 30, 40);
        Program.Check(rClear.Changed && rClear.Tried && rClear.ClearedCount == 6 && rClear.Errors.Count == 0
            && set.Prefs.Count == 1 && set.Prefs[0].Id == "p8" && set.HasPrefBase && set.PrefBaseX == 30 && set.PrefBaseY == 40,
            "BASEPLANHOSTNOTES Apply clear+add: clear resets pref_base, skips missing remove error, monotonic p8 stamped at new base");

        // Clear to empty => HasPrefBase false; clear again => Tried=true, Changed=false
        var rEmpty = AIBasePlanPrefs.Apply(set, new PlanPrefInput { Clear = true }, 30, 40);
        var rEmpty2 = AIBasePlanPrefs.Apply(set, new PlanPrefInput { Clear = true }, 30, 40);
        Program.Check(rEmpty.Changed && rEmpty.Tried && !set.HasPrefBase && !rEmpty2.Changed && rEmpty2.Tried,
            "BASEPLANHOSTNOTES Apply clear to empty clears HasPrefBase and second clear is Tried no-op");
    }

    static void OrderGate()
    {
        var ho = new AIHostOrders();
        ho.Add(new HostOrder { Id = 4, Text = "@모두 북쪽에 밭 넓게 해줘", At = 10f, State = "받음", Line = "chat#4" }, null);
        ho.Add(new HostOrder { Id = 5, Text = "@모두 하트베리 많이 심자", At = 12f, State = "받음", Line = "chat#5" }, null);

        // No base word needed; follow / done / answered all pass
        var oAns = AIBasePlanPrefs.OrderFor("answered", null, ho, 5, out var cAns);
        var oDef = AIBasePlanPrefs.OrderFor("defer", null, ho, 5, out var cDef);
        var oBaseAns = AIWorldBaseRules.OrderFor("answered", null, ho, 5);
        Program.Check(oAns?.Id == 5 && cAns.Count == 1 && oDef == null && oBaseAns == null
            && AIBasePlanPrefs.Gate(cAns, oAns, new HashSet<string>()) == null
            && AIBasePlanPrefs.Gate(cDef, oDef, new HashSet<string>())?.Kind == PlanPrefGateKind.NotFollowing,
            "BASEPLANHOSTNOTES gate: answered passes without base word; defer rejected; AIWorldBaseRules still rejects answered");

        // Multi-order bypass prevention: #4 follow + #5 done when #5 is already applied => AppliedOnce
        var applied = new HashSet<string>(StringComparer.Ordinal) { AIWorldBaseRules.OrderKey(ho.Find(5)) };
        var oBoth = AIBasePlanPrefs.OrderFor("follow", new Dictionary<int, string> { { 4, "follow" }, { 5, "done" } }, ho, 5, out var cBoth);
        var gBoth = AIBasePlanPrefs.Gate(cBoth, oBoth, applied);
        // Even if order=#5 was NOT latest (say #6 is open and followed, while #5 is in orders as done)
        ho.Add(new HostOrder { Id = 6, Text = "@클로드 구리 캐 와", At = 15f, State = "받음", Line = "chat#6" }, null);
        var o6And5 = AIBasePlanPrefs.OrderFor("follow", new Dictionary<int, string> { { 5, "done" } }, ho, 6, out var c6And5);
        var g6And5 = AIBasePlanPrefs.Gate(c6And5, o6And5, applied);
        Program.Check(gBoth?.Kind == PlanPrefGateKind.AppliedOnce && g6And5?.Kind == PlanPrefGateKind.AppliedOnce
            && AIBasePlanPrefs.GateText(g6And5).Contains("한 지시에 한 번만 적용"),
            "BASEPLANHOSTNOTES gate: multi-order with any already-applied directCand is blocked as AppliedOnce");

        // K1 fallback with applied passed (matching AIPlanner.cs):
        // (1) #4 open + #5 applied + #6 arrived -> #5 returned and blocked as AppliedOnce (#4 untouched)
        var oK1Applied = AIBasePlanPrefs.OrderFor("done", null, ho, 5, out var cK1Applied, applied);
        var gK1Applied = AIBasePlanPrefs.Gate(cK1Applied, oK1Applied, applied);
        // (2) #5 unapplied + #6 arrived -> #5 allowed
        var oK1Fresh = AIBasePlanPrefs.OrderFor("done", null, ho, 5, out var cK1Fresh, new HashSet<string>());
        var gK1Fresh = AIBasePlanPrefs.Gate(cK1Fresh, oK1Fresh, new HashSet<string>());
        // (3) nonexistent orders key {"999":"done"} does not fall back to open #4/#5
        var oGhost = AIBasePlanPrefs.OrderFor(null, new Dictionary<int, string> { { 999, "done" } }, ho, 5, out var cGhost, applied);
        var gGhost = AIBasePlanPrefs.Gate(cGhost, oGhost, applied);
        // (4) #5 closed + #6 arrived -> NotFollowing (never falls back to unrelated #4)
        var hoClosed5 = new AIHostOrders();
        hoClosed5.Add(new HostOrder { Id = 4, Text = "@모두 구리 캐 와", At = 10f, State = "받음", Line = "chat#4" }, null);
        hoClosed5.Add(new HostOrder { Id = 5, Text = "@모두 하트베리 심자", At = 12f, State = "끝남", Line = "chat#5" }, null);
        hoClosed5.Add(new HostOrder { Id = 6, Text = "@클로드 나무 캐 와", At = 15f, State = "받음", Line = "chat#6" }, null);
        var oClosed5 = AIBasePlanPrefs.OrderFor("done", null, hoClosed5, 5, out var cClosed5, new HashSet<string>());
        var gClosed5 = AIBasePlanPrefs.Gate(cClosed5, oClosed5, new HashSet<string>());
        // (5) orders:{4:"follow"} + order:"done" (#5 applied, #6 arrived) -> AppliedOnce on #5
        var oMixApplied = AIBasePlanPrefs.OrderFor("done", new Dictionary<int, string> { { 4, "follow" } }, ho, 5, out var cMixApplied, applied);
        var gMixApplied = AIBasePlanPrefs.Gate(cMixApplied, oMixApplied, applied);
        Program.Check(oK1Applied?.Id == 5 && gK1Applied?.Kind == PlanPrefGateKind.AppliedOnce
            && oK1Fresh?.Id == 5 && gK1Fresh == null
            && oGhost == null && gGhost?.Kind == PlanPrefGateKind.NotFollowing
            && oClosed5 == null && gClosed5?.Kind == PlanPrefGateKind.NotFollowing
            && gMixApplied?.Kind == PlanPrefGateKind.AppliedOnce && gMixApplied.OrderId == 5,
            "BASEPLANHOSTNOTES gate K1 fallback (with applied): blocks already-applied #5 without leaking to #4, allows unapplied #5, ignores nonexistent orders keys and closed #5, blocks mixed orders+#5 applied");
    }

    static void SyncAndMove()
    {
        var set = WithPrefs();
        // Same effective point (0,0) => does NOT clear
        AIBasePlanPrefs.SyncPrefBase(set, 0, 0, out int c0, out bool st0);
        Program.Check(c0 == 0 && !st0 && set.Prefs.Count == 2 && set.HasPrefBase,
            "BASEPLANHOSTNOTES SyncPrefBase: same coordinate keeps prefs untouched");

        // Missing pref_base (manual edit) => stamps current coordinate without clearing
        set.HasPrefBase = false;
        AIBasePlanPrefs.SyncPrefBase(set, 5, -3, out int c1, out bool st1);
        Program.Check(c1 == 0 && st1 && set.Prefs.Count == 2 && set.HasPrefBase && set.PrefBaseX == 5 && set.PrefBaseY == -3,
            "BASEPLANHOSTNOTES SyncPrefBase: missing pref_base stamped to current coordinate");

        // Effective coordinate changed => clears prefs, resets HasPrefBase, keeps PrefSeq monotonic
        AIBasePlanPrefs.SyncPrefBase(set, 30, 10, out int c2, out bool st2);
        Program.Check(c2 == 2 && !st2 && set.Prefs.Count == 0 && !set.HasPrefBase && set.PrefSeq == 2,
            "BASEPLANHOSTNOTES SyncPrefBase: moved coordinate clears prefs and keeps PrefSeq monotonic");

        // EffectiveMainMoved distinguishes non-move SetMain(0,0)/ClearMain() at (0,0) from actual effective coordinate change
        var bs = new AIWorldBaseSet();
        var setCoreSame = AIWorldBaseRules.Apply(bs, AIWorldBaseRules.MoveMain, 0, 0, false, 1, "호스트", 10f);
        var clearCoreSame = AIWorldBaseRules.Apply(bs, AIWorldBaseRules.MoveMain, 0, 0, true, 2, "호스트", 10f);
        var moveAway = AIWorldBaseRules.Apply(bs, AIWorldBaseRules.MoveMain, 20, -10, false, 3, "호스트", 10f);
        var moveBackCore = AIWorldBaseRules.Apply(bs, AIWorldBaseRules.MoveMain, 0, 0, true, 4, "호스트", 10f);
        var addOutpost = AIWorldBaseRules.Apply(bs, AIWorldBaseRules.AddOutpost, 30, 30, false, 5, "호스트", 10f);
        Program.Check(setCoreSame.Changed && !AIWorldBaseRules.EffectiveMainMoved(setCoreSame)
            && clearCoreSame.Changed && !AIWorldBaseRules.EffectiveMainMoved(clearCoreSame)
            && moveAway.Changed && AIWorldBaseRules.EffectiveMainMoved(moveAway)
            && moveBackCore.Changed && AIWorldBaseRules.EffectiveMainMoved(moveBackCore)
            && addOutpost.Changed && !AIWorldBaseRules.EffectiveMainMoved(addOutpost),
            "BASEPLANHOSTNOTES EffectiveMainMoved: only true when effective main coordinate actually changes");

        // MovedSinceReport catches external A->B and round-trip A->B->A, allows same-answer move and same-coordinate non-move
        Program.Check(
            AIBasePlanPrefs.MovedSinceReport(true, 0, 0, 1, true, 20, -10, 2, movedByThisAnswer: false)
            && AIBasePlanPrefs.MovedSinceReport(true, 0, 0, 1, true, 0, 0, 3, movedByThisAnswer: false)
            && !AIBasePlanPrefs.MovedSinceReport(true, 0, 0, 1, true, 20, -10, 2, movedByThisAnswer: true)
            && !AIBasePlanPrefs.MovedSinceReport(true, 0, 0, 1, true, 0, 0, 1, movedByThisAnswer: false),
            "BASEPLANHOSTNOTES MovedSinceReport: rejects external move and round-trip A->B->A, allows same-answer move and unchanged base");

        // Redesign outcome merging for 'both' when base redesign is refused (Limited)
        var errsBothFail = new List<string>();
        string noteBothFail = AIBasePlanPrefs.ResolveRedesignResults(
            wantBase: true, baseTried: false, baseNote: "기지 설계: 한도 초과",
            wantFarm: true, farmTried: false, farmNote: "밭 계획: 기지 설계가 먼저 있어야 함",
            farmDeferredToBase: false, hasOtherSuccess: false, errors: errsBothFail);
        var errsBothDeferred = new List<string>();
        string noteBothDeferred = AIBasePlanPrefs.ResolveRedesignResults(
            wantBase: true, baseTried: true, baseNote: "기지 설계 다시 요청함",
            wantFarm: true, farmTried: false, farmNote: "본 기지 설계가 없어 기지 설계부터 시작함(밭 계획은 첫 밭과 씨앗이 준비되면 자동 판단)",
            farmDeferredToBase: true, hasOtherSuccess: false, errors: errsBothDeferred);
        Program.Check(noteBothFail == "" && errsBothFail.SequenceEqual(new[] { "기지 설계: 한도 초과", "밭 계획: 기지 설계가 먼저 있어야 함" })
            && errsBothDeferred.Count == 0 && noteBothDeferred.Contains("기지 설계 다시 요청함") && noteBothDeferred.Contains("기지 설계부터 시작함"),
            "BASEPLANHOSTNOTES ResolveRedesignResults: both with refused base records actual errors without false start message");
    }

    static void WritesSafety()
    {
        var disk = new Dictionary<string, string>();
        var committed = new List<string>();
        using var gate1 = new ManualResetEventSlim(false);
        using var activeDone = new ManualResetEventSlim(false);
        const string setPath = "W/base-plan.json", mapPath = "W/base-plan-input-base.json";
        var io = new AIBaseAreaFiles
        {
            Exists = disk.ContainsKey,
            Read = p => disk[p],
            Write = (p, t) =>
            {
                if (t == "S0" && !gate1.Wait(10000)) throw new TimeoutException();
                disk[p] = t;
            },
            Move = Commit,
            Replace = Commit,
            Log = _ => { },
        };
        void Commit(string tmp, string path)
        {
            disk[path] = disk[tmp];
            disk.Remove(tmp);
            committed.Add(path + "=" + disk[path]);
            if (disk[path] == "S0") activeDone.Set();
        }
        var writes = new AIBasePlanWrites(() => io, _ => { }, (_, __) => { });
        bool Drain()
        {
            bool ok = SpinWait.SpinUntil(() => { writes.Pump(); return writes.Settled; }, 10000);
            writes.Pump();
            return ok;
        }

        // Pending mapPath preserved when Save(null) overwrites pending while active runs
        writes.Save(null, null, setPath, "S0");
        writes.Save(mapPath, "M1", setPath, "S1");
        writes.Save(null, null, setPath, "S2");
        gate1.Set();
        bool ok1 = Drain();
        Program.Check(ok1 && disk.TryGetValue(mapPath, out var savedMap) && savedMap == "M1" && disk[setPath] == "S2"
            && committed.SequenceEqual(new[] { setPath + "=S0", mapPath + "=M1", setPath + "=S2" }),
            $"BASEPLANHOSTNOTES writes: pending map snapshot preserved across Save(null) ({string.Join(", ", committed)})");

        // Completed unpumped _active is pre-pumped deterministically so _pending is not reversed by a new Save
        committed.Clear();
        gate1.Reset();
        activeDone.Reset();
        writes.Save(null, null, setPath, "S0");
        writes.Save(mapPath, "M2", setPath, "S3");
        gate1.Set();
        bool waitedDone = activeDone.Wait(10000);
        bool activeCompleted = SpinWait.SpinUntil(() => writes.ActiveCompleted, 10000);
        writes.Save(null, null, setPath, "S4");
        bool ok2 = Drain();
        Program.Check(waitedDone && activeCompleted && ok2 && disk[mapPath] == "M2" && disk[setPath] == "S4"
            && committed.IndexOf(mapPath + "=M2") >= 0
            && committed.IndexOf(setPath + "=S4") == committed.Count - 1,
            $"BASEPLANHOSTNOTES writes: completed unpumped active pre-pumped without reversing pending ({string.Join(", ", committed)})");

        // Concurrent completion right as S2 arrives while S1(M3) is pending never reverses S2 back to S1 and keeps M3
        using var gateRelease = new ManualResetEventSlim(false);
        using var s0Finishing = new ManualResetEventSlim(false);
        var ioRace = new AIBaseAreaFiles
        {
            Exists = disk.ContainsKey,
            Read = p => disk[p],
            Write = (p, t) =>
            {
                if (t == "R0") { s0Finishing.Set(); if (!gateRelease.Wait(10000)) throw new TimeoutException(); }
                disk[p] = t;
            },
            Move = Commit,
            Replace = Commit,
            Log = _ => { },
        };
        var raceWrites = new AIBasePlanWrites(() => ioRace, _ => { }, (_, __) => { });
        committed.Clear();
        disk.Clear();
        raceWrites.Save(null, null, setPath, "R0");
        bool startedR0 = s0Finishing.Wait(10000);
        raceWrites.Save(mapPath, "M3", setPath, "R1");
        gateRelease.Set();
        raceWrites.Save(null, null, setPath, "R2");
        bool ok3 = SpinWait.SpinUntil(() => { raceWrites.Pump(); return raceWrites.Settled; }, 10000);
        raceWrites.Pump();
        Program.Check(startedR0 && ok3 && disk.TryGetValue(mapPath, out var raceMap) && raceMap == "M3" && disk[setPath] == "R2"
            && committed.Last() == setPath + "=R2",
            $"BASEPLANHOSTNOTES writes: concurrent completion preserves map and final state without inversion ({string.Join(", ", committed)})");
    }

    static string Src(string rel) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }

    static void Wired()
    {
        string area = Src("AIBaseArea.cs");
        string input = Body(BasePlanSources.Judge, "static BasePlanInput InputOf(AreaInput a, JudgeJob job, BasePlanLook look)");
        string read = Body(BasePlanSources.Farm, "static void FarmRead(World server, JudgeFlow flow, JudgeJob job, long now)");
        string cmds = BasePlanSources.Commands;
        string gather = Src("AIReportGather.cs");
        string facts = Src("AIBase.Facts.cs");
        string planner = Src("AIPlanner.cs");
        string hostCmd = Body(cmds, "public static void HostCommand(World server, Entity player, string[] parts)");
        int loadedBeforeLook = hostCmd.IndexOf("bool basesLoaded = AIBase.BasesLoaded(_world);", StringComparison.Ordinal);
        int lookAt = hostCmd.IndexOf("var l = LookNow();", StringComparison.Ordinal);
        int gatherLoaded = gather.IndexOf("F.BaseBasesLoaded = AIBase.BasesLoaded(AIPlayerSpikeMod.WorldId);", StringComparison.Ordinal);
        int gatherMain = gather.IndexOf("var baseMain = AIBase.MainBaseFacts();", StringComparison.Ordinal);
        int fill = read.IndexOf("facts.HostNotes.AddRange(_set.PrefTextsFor(job.X, job.Y));", StringComparison.Ordinal);
        int map = read.IndexOf("var jm = AIBasePlanFlow.MapOf(facts, fit);", StringComparison.Ordinal);
        Program.Check(!area.Contains("HostNotes(")
                      && Body(area, "static void Send(JudgeDo d)").Contains("var notes = AIBaseAreaAsk.NotesFor(_set?.Find(d.Send.BaseId));")
                      && input.Contains("if (_set != null && AIBase.BasesLoaded(_world) && look.X == job.X && look.Y == job.Y) input.HostNotes.AddRange(_set.PrefTextsFor(job.X, job.Y));")
                      && read.Contains("if (_set != null && basesLoaded && mainX == job.X && mainY == job.Y) facts.HostNotes.AddRange(_set.PrefTextsFor(job.X, job.Y));")
                      && fill > 0 && map > fill
                      && Regex.Matches(BasePlanSources.AllCode, @"HostNotes\.Add").Count == 2
                      && cmds.Contains("AIBasePlanStore.Load.Future") && cmds.Contains("if (sub == \"메모\")")
                      && loadedBeforeLook > 0 && lookAt > loadedBeforeLook
                      && gatherLoaded > 0 && gatherMain > gatherLoaded
                      && gather.Contains("AIPlanRules.IsHostTrigger(trigger) || S.Orders.OpenAll().Count > 0")
                      && gather.Contains("AIBasePlan.ReportPrefs(F.BaseBasesLoaded, F.BaseTile.x, F.BaseTile.y)")
                      && facts.Contains("PlanPrefs = f.BasePlanPrefs")
                      && planner.Contains("AIBasePlanPrefs.OrderFor(") && planner.Contains("ApplyPlanPref(")
                      && planner.Contains("AIWorldBaseRules.EffectiveMainMoved(change)")
                      && planner.Contains("AIBasePlanPrefs.MovedSinceReport(")
                      && planner.Contains("EventRecord.PolicyBasePlanPref("),
            "BASEPLANHOSTNOTES wired: AIBaseArea.HostNotes removed, base_plan/farm_plan read confirmed _set.PrefTextsFor regardless of basearea.off, commands/report/planner wired with load-order and move-guard protection");
    }
}
