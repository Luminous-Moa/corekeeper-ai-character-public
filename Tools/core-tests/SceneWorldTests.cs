// Scene replay S0b (설계 3판 8.3-6, 7, 3.1, 3.2): the read window (record, replay, pin kinds), the common controls in
// Core (Gen + Render goldens against the game functions' text), the rebuild of a scene (round trip, variants, a choice
// that disappears, a Gen difference, a missing key), the calculation record format and the install marker.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using K = AIWorldKeys.Common;

public static class SceneWorldTests
{
    sealed class DictWorld : IAIWorld
    {
        public readonly Dictionary<string, string> V = new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly List<string> Asked = new List<string>();
        public string Get(string key) { Asked.Add(key); return V.TryGetValue(key, out var v) ? v : null; }
        public DictWorld Set(string k, string v) { V[k] = v; return this; }
        public DictWorld Set(string k, bool v) { V[k] = AIW.Text(v); return this; }
        public DictWorld Set(string k, int v) { V[k] = AIW.Text(v); return this; }
        public DictWorld Set(string k, float v) { V[k] = AIW.Text(v); return this; }
    }

    // a running explore walk, mid-motion, at a door step; the values the game would have captured
    static DictWorld Running(float tObs = 100.4f, float start = 100f)
    {
        return new DictWorld()
            .Set(K.Prefetch, false).Set(K.TimeObs, tObs).Set(K.SkillOn, true).Set(K.SkillRun, 17).Set(K.SkillKey, "goto:5,-2")
            .Set(K.SkillName, "걷기").Set(K.SkillTag, "explore:동").Set(K.SkillStart, start).Set(K.SkillProgress, "3/8칸")
            .Set(K.SkillTravelWaitExit, false).Set(K.SkillTravelHalted, false).Set(K.SkillStep, false).Set(K.SkillStill, 0f)
            .Set(K.MotionAtBoundary, false).Set(K.MotionMid, "휘두르기").Set(K.DoorStepNote, " 문 칸 위.")
            .Set(K.RunKey, "goto:5,-2").Set(K.RunProgress, false).Set(K.GoalReal, true).Set(K.ReplanPending, false)
            .Set(K.BuildFails, 2).Set(K.BuildFailWhy, "NullReferenceException at X.cs:1").Set(K.WaitSeconds, 2f);
    }

    public static void Run()
    {
        Window();
        Goldens();
        Rebuild();
        Calc();
        InstallMark();
    }

    static void Window()
    {
        Program.Check(K.All.Where(k => k != K.SkillProgress).All(k => AIWorldKeys.Kind(k) == AIWorldKeyKind.Snapshot) && AIWorldKeys.Kind("ecs.someChest") == AIWorldKeyKind.Ecs
            && AIWorldKeys.All(AIWorldKeyKind.Snapshot).SequenceEqual(K.All.Where(k => k != K.SkillProgress).OrderBy(x => x, StringComparer.Ordinal)),
            "SCENE window: the common keys are snapshot keys (pinned at the observation); an unknown key is an ECS read (first read)");
        // S0 user play: the running action's progress (a route search for a dig run) is read when first asked, not at the observation
        Program.Check(AIWorldKeys.Kind(K.SkillProgress) == AIWorldKeyKind.Ecs && !AIWorldKeys.All(AIWorldKeyKind.Snapshot).Contains(K.SkillProgress),
            "SCENE window: skill.progress is a first-read key (its Progress() runs only where a \"continue\" asks it)");
        {
            // the replay answers it from W.reads (new scenes) and from W.obs (a scene recorded when it was a snapshot key)
            var rr = new AIWorldRecord { MemRev = -1 };
            rr.Reads.Add(new KeyValuePair<string, string>(K.SkillProgress, "3/8칸"));
            var ro = new AIWorldRecord { MemRev = -1 };
            ro.Obs[K.SkillProgress] = "2/8칸";
            Program.Check(new AIReplayWorld(rr).Get(K.SkillProgress) == "3/8칸" && new AIReplayWorld(ro).Get(K.SkillProgress) == "2/8칸",
                "SCENE window: skill.progress replays from W.reads, and from W.obs in a scene recorded before it moved");
        }
        var r = new AIWorldRecord { MemRev = 7 };
        r.Obs[K.SkillOn] = "1"; r.Obs[K.TimeObs] = AIW.Text(100.4f);
        r.Reads.Add(new KeyValuePair<string, string>("ecs.chest:3", "a"));
        r.Reads.Add(new KeyValuePair<string, string>("ecs.chest:3", "b"));   // a pin.off play keeps every read; the first is the pinned one
        r.Calc.Add(new AICalcRef { Id = "frontier-3", Age = 1.5f, Moved = 2.25f });
        var sb = new StringBuilder(); r.WriteJson(sb);
        var back = AIWorldRecord.FromJson((Dictionary<string, object>)AISceneJson.Parse(sb.ToString()));
        var sb2 = new StringBuilder(); back.WriteJson(sb2);
        Program.Check(sb.ToString() == sb2.ToString() && back.MemRev == 7 && back.Calc[0].Moved == 2.25f && back.Reads.Count == 2,
            "SCENE window: the W record (obs, reads, calc references, memRev) round-trips through scene JSON");
        var rw = new AIReplayWorld(back);
        rw.Set["ecs.override"] = "z";
        Program.Check(rw.Get(K.SkillOn) == "1" && rw.F(K.TimeObs) == 100.4f && rw.Get("ecs.chest:3") == "a" && rw.Get("ecs.override") == "z"
            && rw.Get("ecs.none") == null && rw.Missing.SequenceEqual(new[] { "ecs.none" }),
            "SCENE window: the replay answers obs, then the first read; an override (variant) first; a key found nowhere is missing");
    }

    static string Out(string fn, IAIWorld w, bool listHasStop = false)
    {
        var args = new Dictionary<string, string> { ["listHasStop"] = AIW.Text(listHasStop) };
        var l = AIGen.Outputs(fn, w, args, AIRenderOptions.Default, out string branch);
        return branch + " | " + string.Join(" || ", l.Select(o => o.Kind + " " + o.Key + " v=" + o.Value + " run=" + o.Run + " p=" + (o.Progress ? 1 : 0) + " " + o.Desc));
    }

    static void Goldens()
    {
        // the expected texts are the game functions' interpolations (AIBrain.CandBuild.Continue, AddCommonControls,
        // MinimalCandidates) written out by hand for these values: Mono "F1" of 0.4f is "0.4", "F0" of 12.5f rounds away from zero
        string cost = " 바꾸는 비용: 다른 행동을 고르면 지금 동작이 끝나는 대로 이 일은 멈추고, 지금까지의 진행은 이어지지 않으며 새 행동은 처음부터(다가가기·무기 들기·길 찾기부터) 시작함.";
        float ran = 100.4f - 100f;
        Program.Check(Out(AIGen.CommonContinue, Running()) == "offer:just:explore:prog:mid | continue goto:5,-2 v= run=17 p=0 계속하기 — 방금(" + AIFmt.F(ran, 1) + "초 전) 시작한 '걷기'(goto:5,-2)(동쪽 탐험 걷기) 이어 하기 (3/8칸). 지금 동작: 휘두르기. 문 칸 위." + cost
            && AIFmt.F(ran, 1) == "0.4",
            "SCENE golden: continue (just started, explore walk, progress, mid-motion, door step) is the game's text");
        var longRun = Running(112.5f, 100f).Set(K.SkillTag, "").Set(K.SkillProgress, "").Set(K.MotionAtBoundary, true).Set(K.DoorStepNote, "").Set(K.RunKey, "other");
        Program.Check(Out(AIGen.CommonContinue, longRun) == "offer:long | continue goto:5,-2 v= run=17 p=1 계속하기 — 13초째 하고 있는 '걷기'(goto:5,-2) 이어 하기." + cost,
            "SCENE golden: continue (12.5 s → \"13초째\", no tag, no progress, at a boundary; another key was chosen → progress) is the game's text");
        Program.Check(Out(AIGen.CommonContinue, Running().Set(K.SkillTravelWaitExit, true)) == "skip:waitExit | "
            && Out(AIGen.CommonContinue, Running().Set(K.SkillTravelHalted, true)) == "skip:halted | "
            && Out(AIGen.CommonContinue, Running().Set(K.SkillStep, true).Set(K.SkillStill, 1f)) == "skip:stalled | "
            && Out(AIGen.CommonContinue, Running().Set(K.SkillStep, true).Set(K.SkillStill, 0.99f)).StartsWith("offer:")
            && Out(AIGen.CommonContinue, Running().Set(K.SkillOn, false)) == "skip:none | "
            && Out(AIGen.CommonContinue, Running().Set(K.Prefetch, true)) == "skip:prefetch | ",
            "SCENE golden: no continue for a run waiting for its exit, a halted run, a stalled step (≥1 s), no running action, a prefetch");
        string stopRun = "지금 동작 중단 — 지금 하는 몸 동작만 멈춤(멈춘 뒤 서서 다시 판단). 원래 부탁과 목표는 유지.";
        string stopIdle = "지금 동작 중단 — 지금 하는 일 없음: 고르면 변화 없이 다시 판단.";
        string plan = "상위 재계획 요청 — 지금 상황과 막힌 이유를 위쪽 LLM에 알리고 작업 순서를 다시 판단하게 함. 응답 동안 실행 가능한 현재 동작 유지.";
        Program.Check(Out(AIGen.CommonControls, Running()) == "stopRun+plan | stop_action control:stop:17 v=stop_action run=17 p=0 " + stopRun + " || request_plan control:plan v=request_plan run=0 p=0 " + plan
            && Out(AIGen.CommonControls, Running().Set(K.ReplanPending, true)) == "stopRun+planPending | stop_action control:stop:17 v=stop_action run=17 p=0 " + stopRun
            && Out(AIGen.CommonControls, Running().Set(K.GoalReal, false)) == "stopRun | stop_action control:stop:17 v=stop_action run=17 p=0 " + stopRun
            && Out(AIGen.CommonControls, Running().Set(K.GoalReal, false).Set(K.SkillOn, false)) == "+stopIdle | stop_action control:stop v=stop_action run=0 p=0 " + stopIdle
            && Out(AIGen.CommonControls, Running().Set(K.GoalReal, false).Set(K.SkillOn, false), true) == "none | "
            && Out(AIGen.CommonControls, Running().Set(K.GoalReal, false).Set(K.Prefetch, true)) == "+stopRunning | stop_action control:stop v=stop_action run=0 p=0 " + stopRun,
            "SCENE golden: stop / re-plan (running, goal, re-plan pending, no goal, nothing running, a stop already in the list, a prefetch) are the game's choices");
        Program.Check(Out(AIGen.CommonMinContinue, Running()) == "offer | continue goto:5,-2 v= run=17 p=0 계속하기 — 지금 하는 '걷기'(goto:5,-2) 이어 하기."
            && Out(AIGen.CommonMinWait, Running()) == "offer | wait wait v= run=0 p=0 기다리기 — 2초 제자리에 서 있기. " + AIBuildFallback.Fact(2, "NullReferenceException at X.cs:1")
            && Out(AIGen.CommonMinWait, Running().Set(K.Prefetch, true)) == "skip:prefetch | ",
            "SCENE golden: the minimal set's continue and wait (with the failed-build fact) are the game's text");
        // the game functions still have these texts (the shadow compares the running game; this pins the source)
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string cands = File.ReadAllText(Path.Combine(scripts, "AIBrain.Candidates.cs")), loop = File.ReadAllText(Path.Combine(scripts, "AIBrain.Loop.cs"));
        Program.Check(cands.Contains(AIRender.ContinueCostSentence.Substring(1) + "\" });") && cands.Contains(AIRender.RequestPlanText)
            && loop.Contains("desc = $\"계속하기 — 지금 하는 '{w.S(AIWorldKeys.Common.SkillName)}'({ckey}) 이어 하기.\"")
            && loop.Contains("desc = $\"기다리기 — {w.F(AIWorldKeys.Common.WaitSeconds):F0}초 제자리에 서 있기. {AIBuildFallback.Fact(w.I(AIWorldKeys.Common.BuildFails), w.S(AIWorldKeys.Common.BuildFailWhy))}\"")
            && cands.Contains("w.RecordCall(AIGen.CommonContinue, lCont, from);") && cands.Contains("w.RecordCall(AIGen.CommonControls, list, from,")
            && loop.Contains("w.RecordCall(AIGen.CommonMinContinue, list, 0);") && loop.Contains("w.RecordCall(AIGen.CommonMinWait, list, waitAt);"),
            "SCENE golden: the game's common controls keep the same words and record each call (C.gen) for the shadow");
        // the Gen side reads only window keys of its area (rule C/H for the pilot: nothing outside the window)
        var probe = Running();
        foreach (var fn in AIGen.Functions) AIGen.Run(fn, probe, new Dictionary<string, string>());
        Program.Check(probe.Asked.All(k => K.All.Contains(k)), "SCENE golden: the common Gen functions read only the common window keys");
    }

    // a scene as the game writes it: W, the moved calls (made by the old game functions = the goldens above), the sent
    // list (continue with a tail later code appended, legacy choices, the controls), the body
    static AIScene GameScene(DictWorld w)
    {
        var s = new AIScene { Id = "ai2-31-x", Build = "b", Code = "abc123@scene-s0", World = "w", Agent = "ai2", Name = "ai2", Req = 31, Model = "celeris-1", Provider = "celeris", LegacyInput = "목표: 탐험" };
        s.W = new AIWorldRecord();
        foreach (var kv in w.V) s.W.Obs[kv.Key] = kv.Value;
        void Call(string fn, bool listHasStop = false)
        {
            var args = new Dictionary<string, string>();
            if (fn == AIGen.CommonControls) args["listHasStop"] = AIW.Text(listHasStop);
            var c = new AIGenCall { Fn = fn };
            foreach (var kv in args) c.Args[kv.Key] = kv.Value;
            c.Out.AddRange(AIGen.Outputs(fn, w, args, AIRenderOptions.Default, out _));
            s.Gen.Add(c);
        }
        Call(AIGen.CommonContinue);
        Call(AIGen.CommonControls);
        var sent = new List<(string kind, string key, string desc)>
        {
            ("continue", s.Gen[0].Out[0].Key, s.Gen[0].Out[0].Desc + " 남은 시간: 이 행동은 약 0.40초 뒤 끝남."),   // a tail appended after Continue
            ("mine", "mine:3,4", "캐기 — 구리 광석 벽(3,4)"),
            ("stop_action", s.Gen[1].Out[0].Key, s.Gen[1].Out[0].Desc),
            ("request_plan", s.Gen[1].Out[1].Key, s.Gen[1].Out[1].Desc),
        };
        for (int i = 0; i < sent.Count; i++)
        {
            s.Sent.Add(new AIScene.SentChoice { Value = AIRequestText.Value(i), Kind = sent[i].kind, Key = sent[i].key });
            s.LegacyValues.Add(AIRequestText.Value(i)); s.LegacyDescs.Add(sent[i].desc);
        }
        s.Body = AIRequestText.Body(s.Model, s.Name, s.LegacyInput, s.LegacyValues, s.LegacyDescs);
        s.Seal();
        return s;
    }

    static void Rebuild()
    {
        var s = GameScene(Running());
        string line = s.ToJson();
        var back = AISceneReader.Read(line, out _);
        var rb = AISceneRebuild.Run(back);
        Program.Check(back.ToJson() == line && back.W != null && back.Gen.Count == 2 && back.Code == "abc123@scene-s0" && rb.Ok && rb.Calls == 2 && rb.CallsSame == 2
            && rb.Covered == 3 && rb.Tails == 1 && rb.Missing.Count == 0 && back.Verify().Ok && back.Marks().Contains("gen(2)") && !back.Marks().Contains("noW"),
            "SCENE rebuild: a scene with W and the moved calls round-trips; Gen + Render from W make the recorded outputs and the sent body (3 choices covered, 1 with a legacy tail)");
        Program.Check(rb.Branches.ContainsKey("common.continue/offer:just:explore:prog:mid") && rb.Branches["common.controls/stopRun+plan"][0] == 1,
            "SCENE rebuild: the shadow counts per function and branch");
        var v = AISceneRebuild.Run(back, AIRenderOptions.Parse("no-continue-cost", null));
        Program.Check(!v.Ok && v.CallsSame == 1 && v.Body.Contains("문 칸 위. 남은 시간: 이 행동은 약 0.40초 뒤 끝남.") && !v.Body.Contains("바꾸는 비용") && v.Body.Contains("캐기 — 구리 광석 벽(3,4)"),
            "SCENE rebuild: a variant (no-continue-cost) rewrites the moved text and keeps the legacy tail and the legacy choices");
        var gone = AISceneRebuild.Run(back, null, new Dictionary<string, string> { [K.SkillOn] = "0" });
        Program.Check(gone.Disappeared.Contains("continue goto:5,-2") && gone.Renumbered && gone.Body.Contains("{\"value\":\"c1\",\"description\":\"캐기") && !gone.Body.Contains("\"c4\"")
            && gone.Appeared.Contains("stop_action control:stop") == false,
            "SCENE rebuild: a choice the code no longer makes is dropped and the values are numbered again");
        var appeared = AISceneRebuild.Run(back, null, new Dictionary<string, string> { [K.GoalReal] = "0", [K.SkillOn] = "0" });
        Program.Check(appeared.Appeared.Contains("stop_action control:stop"), "SCENE rebuild: a choice made now but not then is reported as appeared (unplaced)");
        var t = AISceneReader.Read(line, out _);
        t.Gen[0].Out[0].Desc = t.Gen[0].Out[0].Desc.Replace("방금", "막");   // the game made other words than Core: a shadow mismatch
        var m = AISceneRebuild.Run(t);
        Program.Check(m.CallsSame == 1 && m.GenDiffs.Count == 1 && m.GenDiffs[0].StartsWith("common.continue#0 out 0: desc"), "SCENE rebuild: a difference between the game's words and Core's is named (function, call, output, field)");
        var u = AISceneReader.Read(line, out _);
        u.W.Obs.Remove(K.SkillName);
        var mu = AISceneRebuild.Run(u);
        Program.Check(mu.Missing.SequenceEqual(new[] { K.SkillName }) && !mu.Ok, "SCENE rebuild: a key the record does not have is missing (a leak with the same code)");
        var unk = AISceneReader.Read(line, out _); unk.Gen[1].Fn = "life.tree";
        Program.Check(AISceneRebuild.Run(unk).Why == "gen-unknown(life.tree)", "SCENE rebuild: a function this code does not know is named, not guessed");
        string v1 = line.Replace("{\"v\":{\"scene\":" + AIScene.SceneVersion + ",", "{\"v\":{\"scene\":1,").Replace(",\"code\":\"abc123@scene-s0\"", "");
        var old = AISceneReader.Read(v1, out _);
        Program.Check(old.Defaulted.Contains("code") && old.Code == "", "SCENE rebuild: a version-1 scene reads (hdr.code defaulted)");
        string newerW = line.Replace(",\"W\":" + AIScene.WVersion + ",", ",\"W\":9,");
        bool refused = false; try { AISceneReader.Read(newerW, out _); } catch (FormatException) { refused = true; }
        Program.Check(refused, "SCENE rebuild: a W version newer than this code is refused");
    }

    static void Calc()
    {
        var c = new AICalcRecord { Id = "frontier-ai2-3", Kind = "explore.frontier", Agent = "ai2", TStart = 55.5f, MemRev = 12, SnapshotOf = "ai2-30-x" };
        c.Args["budget"] = "30000";
        c.World.Reads.Add(new KeyValuePair<string, string>("ecs.tile:4,5", "w"));
        string line = c.ToJson();
        var back = AICalcRecord.FromJson(line);
        Program.Check(back.ToJson() == line && back.MemRev == 12 && back.Args["budget"] == "30000" && back.World.Reads.Count == 1,
            "SCENE calc: a calculation record (2.5 (나)) round-trips; scenes refer to it by id (AICalcRef)");
    }

    static void InstallMark()
    {
        string dir = Path.Combine(Path.GetTempPath(), "scene-mark-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        try
        {
            string scripts = Path.Combine(dir, "Scripts", "Scripts");
            Directory.CreateDirectory(Path.Combine(scripts, "Core"));
            File.WriteAllText(Path.Combine(scripts, "A.cs"), "class A {}\n");
            File.WriteAllText(Path.Combine(scripts, "Core", "B.cs"), "class B {}\n");
            Program.Check(AIInstallMark.Check(dir) == "unmarked", "SCENE mark: no marker → unmarked");
            string h = AIInstallMark.SourcesHash(scripts);
            File.WriteAllText(Path.Combine(dir, AIInstallMark.FileName), AIInstallMark.Json("0123456789abcdef0123", "scene-s0-20261109", true, "2026-11-09T20:00:00", h));
            string ok = AIInstallMark.Check(dir);
            File.WriteAllText(Path.Combine(scripts, "A.cs"), "class A { int x; }\n");
            string stale = AIInstallMark.Check(dir);
            Program.Check(h.EndsWith(":2") && ok == "0123456789ab+dirty@scene-s0-20261109" && stale == "stale:0123456789ab+dirty@scene-s0-20261109",
                $"SCENE mark: the marker's hash of the installed scripts gives the code ({ok}); a changed script makes it stale");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        string Body(string path, string begin)
        {
            string t = File.ReadAllText(path).Replace("\r\n", "\n");
            int a = t.IndexOf(begin, StringComparison.Ordinal); a = t.IndexOf('\n', a) + 1;
            int b = t.IndexOf("    // ---- SourcesHash END", a, StringComparison.Ordinal);
            return a > 0 && b > a ? t.Substring(a, b - a) : "?";
        }
        string core = Body(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIInstallMark.cs"), "    // ---- SourcesHash BEGIN");
        string sdk = Body(Path.Combine(Repo.Root, "Assets", "HeadlessTools", "Editor", "HeadlessSdk.cs"), "    // ---- SourcesHash BEGIN");
        string hs = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "HeadlessTools", "Editor", "HeadlessSdk.cs"));
        Program.Check(core == sdk && core.Length > 200 && hs.Contains("WriteInstallMark(Path.Combine(modsPath, ModName));") && hs.Contains("\"install-mark.json\""),
            "SCENE mark: the install (HeadlessSdk.BuildAndInstall) writes the marker with the same SourcesHash as the game's check");
    }
}
