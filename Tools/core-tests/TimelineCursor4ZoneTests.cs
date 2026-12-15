using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

public static class TimelineCursor4ZoneTests
{
    private static string Esc(string s) => AIReportStock.Esc(s);
    private static string Src(string rel)
        => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        SameWorldRejoinSurvivingExperience();
        WorldAToWorldBSwitch();
        DownLogTryReloadPreservesLiveIdAndSeq();
        UpperOffCursorAdvance();
        DownLogAddOutDownIdAndDownLossWallClock();
        PartialRejectsSurviveFullRejectAndM1Invariants();
    }

    private static void SameWorldRejoinSurvivingExperience()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ck_m1_rejoin_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            long clock = 1770000000L;
            var rec = new ExpRecorder(dir, "worldA", "claude") { Clock = () => clock, Writer = AIRecordWriter.Inline };
            rec.Load();

            object token1 = new object();
            rec.GoalStart(token1, null, "gather:CopperOre", "gather", "CopperOre", 5, "llm:claude#1", new ExpCond(), 0);
            clock += 30;
            long seqBefore = AITimelineSeq.Next();
            var extra1 = new ExpEndExtra { got = 5, endSeq = seqBefore, timelineSeq = seqBefore };
            rec.GoalEnd(token1, "done", "completed", "", 5, new ExpCond(), "Stone", extra1);

            // Rejoin in the same world keeps ExpRecorder alive in memory, while planner Reset advances cursor to Current().
            long cursorAtRejoin = AITimelineSeq.Current();
            var surviving = rec.Book.Rows[rec.Book.Rows.Count - 1];

            object token2 = new object();
            rec.GoalStart(token2, null, "gather:TinOre", "gather", "TinOre", 3, "llm:claude#2", new ExpCond(), 0);
            clock += 20;
            long seqAfter = AITimelineSeq.Next();
            var extra2 = new ExpEndExtra { got = 3, endSeq = seqAfter, timelineSeq = seqAfter };
            rec.GoalEnd(token2, "done", "completed", "", 3, new ExpCond(), "Stone", extra2);
            var afterRun = rec.Book.Rows[rec.Book.Rows.Count - 1];

            var afterEnd = AIStepResult.Cleared("completed", EndBy.None, "done", "gather TinOre 3", "llm:claude#2", 50f, clock, null, endSeq: seqAfter, timelineSeq: seqAfter);
            var rendered = AIReportFourZone.Render(new FourZoneInput
            {
                Trigger = "periodic",
                Unix = clock + 5,
                NowT = 55f,
                LastAnsweredTimelineSeq = cursorAtRejoin,
                Goal = new GoalFacts { NowT = 55f, Unix = clock + 5, Real = false, By = "none", EndedInInterval = new[] { afterEnd }, LastEnd = afterEnd },
                World = new ReportWorldFacts
                {
                    Unix = clock + 5,
                    Experience = new ExpReportFacts
                    {
                        PlayNow = 1000,
                        UnixNow = clock + 5,
                        GoalRuns = 2,
                        Recent = new List<ExpRun> { afterRun, surviving },
                    },
                },
                Stock = new ReportStockFacts { AsOfUnix = clock + 5 },
                Esc = Esc,
            });

            bool renderSplitOk;
            using (var doc = JsonDocument.Parse(rendered.ReportJson))
            {
                var tlSteps = doc.RootElement.GetProperty("timeline").EnumerateArray().Where(x => x.GetProperty("kind").GetString() == "step_end").ToList();
                var expRec = doc.RootElement.GetProperty("recent").GetProperty("experience").GetProperty("recent").EnumerateArray().Select(x => x.GetString()).ToList();
                renderSplitOk = tlSteps.Count == 1
                    && tlSteps[0].GetProperty("step").GetString() == "gather TinOre 3"
                    && expRec.Count == 1
                    && expRec[0].Contains("CopperOre")
                    && !expRec[0].Contains("TinOre");
            }

            string plannerSrc = Src("AIPlanner.cs");
            string eventsSrc = Src("AIPlanner.Events.cs");
            bool resetAdvancesCursor = plannerSrc.Contains("ClearEvents(resetSeq: true);")
                && eventsSrc.Contains("S.LastAnsweredTimelineSeq = AITimelineSeq.Current();");

            Program.Check(
                surviving.TimelineSeq == seqBefore && surviving.EndSeq == seqBefore
                && surviving.TimelineSeq <= cursorAtRejoin
                && afterRun.TimelineSeq == seqAfter && afterRun.EndSeq == seqAfter
                && afterRun.TimelineSeq > cursorAtRejoin
                && renderSplitOk
                && resetAdvancesCursor,
                "M1-1 same-world rejoin: surviving ExpRun stays <= LastAnsweredTimelineSeq (recent) while post-rejoin run renders in timeline");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void WorldAToWorldBSwitch()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ck_m1_worldswap_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var utf8 = new UTF8Encoding(false);
            var by = new List<DownBy> { new DownBy { Kind = "enemy", Name = "Caveling", Dmg = 40, N = 1 } };
            var utcA = new DateTimeOffset(2026, 12, 14, 1, 0, 0, TimeSpan.Zero);
            var utcB = new DateTimeOffset(2026, 12, 14, 2, 0, 0, TimeSpan.Zero);

            string pathA = Path.Combine(dir, "worldA_deaths.log");
            var logA = new AIDownLog(pathA);
            var builtA = AIDownLog.BuildDown(1, utcA, 10.0, 20.0, 50, null, by, "", "적 Caveling의 공격", "", "Attack", "구리", null);
            long seqA = AITimelineSeq.Next();
            logA.Add(builtA.Entry, builtA.DiskLine, null, out long idA, timelineSeq: seqA, goalText: "구리");

            // World B already has historical disk entries from an earlier session.
            string pathB = Path.Combine(dir, "worldB_deaths.log");
            var histB = AIDownLog.BuildDown(1, utcA.AddHours(-3), 3.0, 4.0, 40, null, by, "", "적 Caveling의 공격", "", "Attack", "나무", null);
            File.WriteAllText(pathB, histB.DiskLine, utf8);

            // World A -> B switch runs Reset(), setting cursor to Current().
            long cursorAfterSwitch = AITimelineSeq.Current();
            var logB = AIDownLog.Load(pathB, AIDownLog.ReadFile);
            var loadedEntries = logB.RecentEntries(10);

            var liveB = AIDownLog.BuildDown(2, utcB, 30.0, 40.0, 45, null, by, "", "적 Slime의 공격", "", "Attack", "주석", null);
            long seqB = AITimelineSeq.Next();
            logB.Add(liveB.Entry, liveB.DiskLine, null, out long idB, timelineSeq: seqB, goalText: "주석");
            var afterB = logB.RecentEntries(10);

            long nowUnix = utcB.ToUnixTimeSeconds() + 10;
            var downFacts = afterB.Select(e => new DownFact
            {
                Id = e.Id, Unix = e.Unix, TimelineSeq = e.TimelineSeq, WallText = e.WallText,
                HasSpot = e.HasSpot, X = e.X, Z = e.Z, GoalText = e.GoalText, ReportLine = e.WallText + " 쓰러짐",
            }).ToList();
            var rendered = AIReportFourZone.Render(new FourZoneInput
            {
                Trigger = "back_up",
                Unix = nowUnix,
                NowT = 100f,
                LastAnsweredTimelineSeq = cursorAfterSwitch,
                Goal = new GoalFacts { NowT = 100f, Unix = nowUnix, Real = false, By = "none" },
                Vitals = new ReportVitalsFacts { Unix = nowUnix, Downs = downFacts },
                Stock = new ReportStockFacts { AsOfUnix = nowUnix },
                World = new ReportWorldFacts { Unix = nowUnix },
                Esc = Esc,
            });

            bool splitRenderOk;
            using (var doc = JsonDocument.Parse(rendered.ReportJson))
            {
                var tlDowns = doc.RootElement.GetProperty("timeline").EnumerateArray().Where(x => x.GetProperty("kind").GetString() == "down").ToList();
                var recDowns = doc.RootElement.GetProperty("recent").GetProperty("downs").EnumerateArray().ToList();
                splitRenderOk = tlDowns.Count == 1 && tlDowns[0].GetProperty("id").GetInt64() == idB
                    && tlDowns[0].GetProperty("goal").GetString() == "주석"
                    && recDowns.Count == 1 && recDowns[0].GetProperty("id").GetInt64() == loadedEntries[0].Id
                    && recDowns[0].GetProperty("id").GetInt64() < tlDowns[0].GetProperty("id").GetInt64();
            }

            Program.Check(
                idA > 0 && seqA <= cursorAfterSwitch
                && loadedEntries.Count == 1 && loadedEntries[0].TimelineSeq == 0 && loadedEntries[0].TimelineSeq <= cursorAfterSwitch
                && idB > 0 && afterB.Count == 2 && afterB[1].Id == idB && afterB[1].TimelineSeq == seqB && afterB[1].TimelineSeq > cursorAfterSwitch
                && splitRenderOk,
                "M1-2 world A->B switch: disk-loaded deaths.log stays TimelineSeq=0 (recent) while new world B down is > cursor (timeline)");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void DownLogTryReloadPreservesLiveIdAndSeq()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ck_m1_tryreload_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var utf8 = new UTF8Encoding(false);
            var by = new List<DownBy> { new DownBy { Kind = "enemy", Name = "Larva", Dmg = 30, N = 1 } };
            var utc = new DateTimeOffset(2026, 12, 14, 3, 0, 0, TimeSpan.Zero);

            string legacy1 = "2026-12-10 01:00:00 DOWN #1 at (1.0,2.0) hunger 40; health []; by Larva; cause: 적 Larva의 공격; running skill: 없음; goal: 나무; last choices: []";
            string legacy2 = "2026-12-10 02:00:00 DOWN #2 at (3.0,4.0) hunger 40; health []; by Larva; cause: 적 Larva의 공격; running skill: 없음; goal: 구리; last choices: []";
            var liveBuilt = AIDownLog.BuildDown(3, utc, 5.0, 6.0, 50, null, by, "", "적 Larva의 공격", "", "Attack", "주석", null);

            // Case A: live entry only in memory (_sinceFail) when TryReload succeeds.
            string pA = Path.Combine(dir, "reloadA.log");
            File.WriteAllText(pA, legacy1 + "\n" + legacy2 + "\n", utf8);
            int readsA = 0;
            Func<string, byte[]> flakyA = p => { readsA++; if (readsA == 1) throw new IOException("locked"); return AIDownLog.ReadFile(p); };
            var logA = AIDownLog.LoadOrEmpty(pA, flakyA, out Exception err0A);
            long liveSeqA = AITimelineSeq.Next();
            logA.Add(liveBuilt.Entry, liveBuilt.DiskLine, null, out long liveIdA, timelineSeq: liveSeqA, goalText: "주석");
            bool okA = logA.TryReload(flakyA, out Exception err1A);
            var entriesA = logA.RecentEntries(10);
            var nextBuilt = AIDownLog.BuildDown(4, utc.AddSeconds(15), 7.0, 8.0, 50, null, by, "", "적 Larva의 공격", "", "Attack", "철", null);
            long nextSeqA = AITimelineSeq.Next();
            logA.Add(nextBuilt.Entry, nextBuilt.DiskLine, null, out long nextIdA, timelineSeq: nextSeqA, goalText: "철");
            var afterA = logA.RecentEntries(10);

            // Case B: live entry was already flushed onto disk before TryReload reads the file.
            string pB = Path.Combine(dir, "reloadB.log");
            File.WriteAllText(pB, legacy1 + "\n" + liveBuilt.DiskLine, utf8);
            int readsB = 0;
            Func<string, byte[]> flakyB = p => { readsB++; if (readsB == 1) throw new IOException("locked"); return AIDownLog.ReadFile(p); };
            var logB = AIDownLog.LoadOrEmpty(pB, flakyB, out Exception err0B);
            long liveSeqB = AITimelineSeq.Next();
            logB.Add(liveBuilt.Entry, liveBuilt.DiskLine, null, out long liveIdB, timelineSeq: liveSeqB, goalText: "주석");
            bool okB = logB.TryReload(flakyB, out Exception err1B);
            var entriesB = logB.RecentEntries(10);

            // Case C: disk file lacks trailing newline while live entry is unflushed in _sinceFail.
            string pC = Path.Combine(dir, "reloadC.log");
            File.WriteAllText(pC, legacy1, utf8);
            int readsC = 0;
            Func<string, byte[]> flakyC = p => { readsC++; if (readsC == 1) throw new IOException("locked"); return AIDownLog.ReadFile(p); };
            var logC = AIDownLog.LoadOrEmpty(pC, flakyC, out Exception err0C);
            long liveSeqC = AITimelineSeq.Next();
            logC.Add(liveBuilt.Entry, liveBuilt.DiskLine, null, out long liveIdC, timelineSeq: liveSeqC, goalText: "주석");
            bool okC = logC.TryReload(flakyC, out Exception err1C);
            var entriesC = logC.RecentEntries(10);

            // Case D: CombatPlayerDown queued with pre-reload downId (liveIdA=1) matches post-reload DownFact (Id=3) via TimelineSeq.
            long nowUnix = utc.ToUnixTimeSeconds() + 30;
            var reloadDownFacts = entriesA.Select(e => new DownFact
            {
                Id = e.Id, Unix = e.Unix, TimelineSeq = e.TimelineSeq, WallText = e.WallText,
                HasSpot = e.HasSpot, X = e.X, Z = e.Z, GoalText = e.GoalText, ReportLine = e.WallText + " 쓰러짐",
            }).ToList();
            var preReloadEv = EventRecord.CombatPlayerDown(liveBuilt.CauseFact, unix: liveBuilt.Entry.Unix, downId: liveIdA, timelineSeq: liveSeqA, goalText: "주석").WithSeq(51);
            var reloadRender = AIReportFourZone.Render(new FourZoneInput
            {
                Trigger = "back_up",
                Unix = nowUnix,
                NowT = 120f,
                LastAnsweredTimelineSeq = liveSeqA - 1,
                Goal = new GoalFacts { NowT = 120f, Unix = nowUnix, Real = false, By = "none" },
                Vitals = new ReportVitalsFacts { Unix = nowUnix, Downs = reloadDownFacts },
                Events = new ReportEventsFacts(new[] { preReloadEv }, 0, 0),
                Stock = new ReportStockFacts { AsOfUnix = nowUnix },
                World = new ReportWorldFacts { Unix = nowUnix },
                Esc = Esc,
            });
            bool caseDOk;
            using (var doc = JsonDocument.Parse(reloadRender.ReportJson))
            {
                var tl = doc.RootElement.GetProperty("timeline").EnumerateArray().ToList();
                var tlDowns = tl.Where(x => x.GetProperty("kind").GetString() == "down").ToList();
                var tlEvents = tl.Where(x => x.GetProperty("kind").GetString() == "event").ToList();
                var recDowns = doc.RootElement.GetProperty("recent").GetProperty("downs").EnumerateArray().ToList();
                caseDOk = tlDowns.Count == 1
                    && tlDowns[0].GetProperty("id").GetInt64() == 3
                    && tlDowns[0].GetProperty("goal").GetString() == "주석"
                    && tlEvents.Count == 0
                    && recDowns.Count == 2
                    && recDowns[0].GetProperty("id").GetInt64() == 1
                    && recDowns[1].GetProperty("id").GetInt64() == 2;
            }

            bool caseAOk = err0A != null && okA && err1A == null
                && entriesA.Count == 3
                && entriesA[0].Id == 1 && entriesA[0].TimelineSeq == 0
                && entriesA[1].Id == 2 && entriesA[1].TimelineSeq == 0
                && entriesA[2].Id == 3 && entriesA[2].TimelineSeq == liveSeqA && entriesA[2].GoalText == "주석"
                && nextIdA == 4 && nextIdA > entriesA.Max(e => e.Id)
                && afterA.Select(e => e.Id).Distinct().Count() == 4;

            bool caseBOk = err0B != null && okB && err1B == null
                && entriesB.Count == 2
                && entriesB[0].Id == 1 && entriesB[0].TimelineSeq == 0
                && entriesB[1].Id == 2 && entriesB[1].TimelineSeq == liveSeqB && entriesB[1].GoalText == "주석"
                && liveIdB == 1;

            bool caseCOk = err0C != null && okC && err1C == null
                && entriesC.Count == 2
                && entriesC[0].Id == 1 && entriesC[0].TimelineSeq == 0
                && entriesC[1].Id == 2 && entriesC[1].TimelineSeq == liveSeqC && entriesC[1].GoalText == "주석"
                && liveIdC == 1;

            Program.Check(caseAOk && caseBOk && caseCOk && caseDOk,
                "M1-3 AIDownLog.TryReload enforces monotonic IDs (past 1..K < live K+1..), preserves TimelineSeq/GoalText even without trailing newline, and merges pre-reload CombatPlayerDown by TimelineSeq");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void UpperOffCursorAdvance()
    {
        long beforeOff = AITimelineSeq.Next();
        long duringOff = AITimelineSeq.Next();
        long cursorAfterUpperOff = AITimelineSeq.Current();
        long afterOn = AITimelineSeq.Next();

        // Simulate general Lost (FullRejected preserved) vs UpperOff ClearEvents (FullRejected cleared & cursor advanced).
        long nowUnix = 1770001500L;
        var fullRej = new RejectedAnswerFact { ReportId = 7, Unix = nowUnix - 10, TimelineSeq = beforeOff, Reason = "형식 오류" };
        var renderLostRetry = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix,
            NowT = 100f,
            LastAnsweredTimelineSeq = beforeOff - 1,
            Goal = new GoalFacts { NowT = 100f, Unix = nowUnix, Real = false, By = "none", FullRejected = fullRej },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix },
            World = new ReportWorldFacts { Unix = nowUnix },
            Esc = Esc,
        });
        var renderAfterUpperOff = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "periodic",
            Unix = nowUnix + 20,
            NowT = 120f,
            LastAnsweredTimelineSeq = cursorAfterUpperOff,
            Goal = new GoalFacts { NowT = 120f, Unix = nowUnix + 20, Real = false, By = "none", FullRejected = null },
            Stock = new ReportStockFacts { AsOfUnix = nowUnix + 20 },
            World = new ReportWorldFacts { Unix = nowUnix + 20 },
            Esc = Esc,
        });
        bool upperOffRenderOk;
        using (var dLost = JsonDocument.Parse(renderLostRetry.ReportJson))
        using (var dOff = JsonDocument.Parse(renderAfterUpperOff.ReportJson))
        {
            bool lostHasRej = dLost.RootElement.GetProperty("timeline").EnumerateArray().Any(x => x.GetProperty("kind").GetString() == "answer_rejected");
            bool offHasRej = dOff.RootElement.GetProperty("timeline").EnumerateArray().Any(x => x.GetProperty("kind").GetString() == "answer_rejected");
            upperOffRenderOk = lostHasRej && !offHasRej;
        }

        string eventsSrc = Src("AIPlanner.Events.cs");
        string deliverySrc = Src("AIPlanner.Delivery.cs");
        string gatherSrc = Src("AIReportGather.cs");

        bool clearEventsAdvances = eventsSrc.Contains("S.LastAnsweredTimelineSeq = AITimelineSeq.Current();")
            && eventsSrc.Contains("S.EndedInInterval.Clear();")
            && eventsSrc.Contains("S._fullRejected = null;");
        bool upperOffCallsClear = deliverySrc.Contains("DropRequestForUpperOff()")
            && deliverySrc.Contains("DiscardForUpperOff(")
            && deliverySrc.Contains("ForgetUpperOffTime()")
            && deliverySrc.Contains("if (d.TimelineSeqAtGather > S.LastAnsweredTimelineSeq) S.LastAnsweredTimelineSeq = d.TimelineSeqAtGather;")
            && deliverySrc.Contains("r.AcceptedByTimelineSeq <= d.TimelineSeqAtGather");
        bool gatherCapturesSeq = gatherSrc.Contains("F.TimelineSeqAtGather = AITimelineSeq.Current();");

        Program.Check(
            beforeOff < duringOff && duringOff == cursorAfterUpperOff && afterOn > cursorAfterUpperOff
            && upperOffRenderOk
            && clearEventsAdvances && upperOffCallsClear && gatherCapturesSeq,
            "M1-4 UpperOff / ClearEvents clears FullRejected and advances LastAnsweredTimelineSeq while SettleDelivery preserves unexposed AcceptedByTimelineSeq");
    }

    private static void DownLogAddOutDownIdAndDownLossWallClock()
    {
        var by = new List<DownBy> { new DownBy { Kind = "enemy", Name = "MushroomBrute", Dmg = 60, N = 1 } };
        var downUtc = new DateTimeOffset(2026, 12, 14, 5, 0, 0, TimeSpan.Zero);
        long downUnix = downUtc.ToUnixTimeSeconds();
        var built = AIDownLog.BuildDown(2, downUtc, 12.0, -8.0, 40, null, by, "", "적 MushroomBrute의 공격", "", "Attack", "구리", null);

        var log = new AIDownLog(null);
        long downSeq = AITimelineSeq.Next();
        log.Add(built.Entry, built.DiskLine, null, out long downId, timelineSeq: downSeq, goalText: "구리");
        var added = log.RecentEntries(10)[0];

        // Multi-line fallback Feed assigns timelineSeq, goalText and returns non-zero downId for reportable entries.
        var builtMulti = AIDownLog.BuildDown(3, downUtc.AddSeconds(5), 1.0, 2.0, 40, null, by, "", "적 MushroomBrute의 공격", "", "Attack", "두\n줄", null);
        long fallbackSeq = AITimelineSeq.Next();
        log.Add(builtMulti.Entry, builtMulti.DiskLine, null, out long fallbackDownId, timelineSeq: fallbackSeq, goalText: "두\n줄");
        var allAdded = log.RecentEntries(10);
        var addedMulti = allAdded[allAdded.Count - 1];

        var ev = EventRecord.CombatPlayerDown(built.CauseFact, unix: built.Entry.Unix, downId: downId, timelineSeq: downSeq, goalText: "구리");
        var payload = ev.Payload as PlayerDownPayload;

        // Render the Feed-fallback down alongside its CombatPlayerDown event: must unify into 1 timeline[down], 0 event, 0 recent.downs.
        var fallbackEv = EventRecord.CombatPlayerDown(builtMulti.CauseFact, unix: addedMulti.Unix, downId: fallbackDownId, timelineSeq: fallbackSeq, goalText: "두\n줄").WithSeq(81);
        var fallbackFact = new DownFact
        {
            Id = addedMulti.Id,
            Unix = addedMulti.Unix,
            TimelineSeq = addedMulti.TimelineSeq,
            WallText = addedMulti.WallText,
            HasSpot = addedMulti.HasSpot,
            X = addedMulti.X,
            Z = addedMulti.Z,
            GoalText = addedMulti.GoalText,
            ReportLine = addedMulti.WallText + " 쓰러짐 (1,2)",
        };
        var renderedMulti = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = "back_up",
            Unix = downUnix + 15,
            NowT = 120f,
            LastAnsweredTimelineSeq = downSeq,
            Goal = new GoalFacts { NowT = 120f, Unix = downUnix + 15, Real = false, By = "none" },
            Vitals = new ReportVitalsFacts { Unix = downUnix + 15, Downs = new List<DownFact> { fallbackFact } },
            Events = new ReportEventsFacts(new[] { fallbackEv }, 0, 0),
            Stock = new ReportStockFacts { AsOfUnix = downUnix + 15 },
            World = new ReportWorldFacts { Unix = downUnix + 15 },
            Esc = Esc,
        });
        bool unifiedFeedOk;
        using (var doc = JsonDocument.Parse(renderedMulti.ReportJson))
        {
            var tl = doc.RootElement.GetProperty("timeline").EnumerateArray().ToList();
            var tlDowns = tl.Where(x => x.GetProperty("kind").GetString() == "down").ToList();
            var tlEvents = tl.Where(x => x.GetProperty("kind").GetString() == "event").ToList();
            bool hasRecDowns = doc.RootElement.GetProperty("recent").TryGetProperty("downs", out _);
            unifiedFeedOk = tlDowns.Count == 1
                && tlDowns[0].GetProperty("id").GetInt64() == fallbackDownId
                && tlEvents.Count == 0
                && !hasRecDowns;
        }

        // Shared wall-clock Unix between BuildDown and DownLoss; Gather AgoSeconds drives both lost_on_down JSON and BridgeJson.
        var loss = new DownLoss
        {
            Down = 2,
            At = 100f,
            Unix = downUnix,
            X = 12,
            Z = -8,
            Items = new Dictionary<string, int> { ["CopperOre"] = 4 },
            GraveFound = true,
            GraveX = 12,
            GraveZ = -8,
            GraveSeen = 240f,
        };
        long reportUnix = downUnix + 42;
        var lossFacts = DownLossFact.CaptureAll(new List<DownLoss> { loss }, nowT: 250f, nowUnix: reportUnix);
        var vf = new ReportVitalsFacts { Unix = reportUnix, NowT = 250f, Losses = lossFacts };
        string lostJson = AIReportVitals.LostOnDownJson(vf, Esc);
        string bridgeJson = AIReportVitals.BridgeJson(vf, Esc);

        string combatSrc = Src("AICombat.cs");
        int iAdd = combatSrc.IndexOf("DownLogFor(w)?.Add(built.Entry, built.DiskLine, AIRecords.Writer, out downId, m => AIPlayerSpikeMod.Log(m), timelineSeq: downSeq, goalText: downGoal);", StringComparison.Ordinal);
        int iCatch = iAdd >= 0 ? combatSrc.IndexOf("catch (Exception e) { AIPlayerSpikeMod.LogError(\"vitals: deaths.log write failed\", e); }", iAdd, StringComparison.Ordinal) : -1;
        int iEv = iCatch >= 0 ? combatSrc.IndexOf("EventRecord.CombatPlayerDown(built.CauseFact, unix: eventUnix, downId: downId, timelineSeq: downSeq, goalText: downGoal)", iCatch, StringComparison.Ordinal) : -1;

        Program.Check(
            downId > 0 && added.Id == downId && added.TimelineSeq == downSeq && added.HasExactUnix && added.Unix == downUnix && added.GoalText == "구리"
            && fallbackDownId > 0 && addedMulti.Id == fallbackDownId && addedMulti.TimelineSeq == fallbackSeq && addedMulti.GoalText == "두\n줄"
            && unifiedFeedOk
            && payload != null && payload.DownId == downId && payload.GoalText == "구리" && ev.TimelineSeq == downSeq && ev.Unix == downUnix
            && lossFacts.Count == 1 && lossFacts[0].Unix == downUnix && lossFacts[0].AgoSeconds == 42
            && lostJson.Contains("\"ago_s\":42") && bridgeJson.Contains("\"ago_s\":42")
            && iAdd > 0 && iCatch > iAdd && iEv > iCatch,
            "M1-5 DownLog.Add(out downId) captures GoalText, Feed fallback assigns timelineSeq/downId to unify timeline[down], and DownLoss shares wall-clock AgoSeconds");
    }

    private static void PartialRejectsSurviveFullRejectAndM1Invariants()
    {
        var decisionN = new DecisionFacts
        {
            Decision = "set",
            Why = "구리 캐기",
            Report = 10,
            Unix = 1000,
            AppliedSeq = AITimelineSeq.Next(),
            PartialRejects = new List<string> { "extra 제외", "2단계까지만 받음" },
        };
        var fullRejN1 = new RejectedAnswerFact
        {
            ReportId = 11,
            Unix = 1015,
            TimelineSeq = AITimelineSeq.Next(),
            Reason = "답 형식 오류: invalid json",
        };

        // CloneSnapshot isolates both FullRejected and LastDecision.PartialRejects.
        var snap = GoalFacts.CloneSnapshot(new GoalFacts
        {
            LastDecision = decisionN,
            FullRejected = fullRejN1,
        });
        decisionN.PartialRejects.Add("mutated-after-snapshot");
        fullRejN1.Reason = "mutated-reason";

        bool rejectsOk = snap.FullRejected != null
            && snap.FullRejected.ReportId == 11
            && snap.FullRejected.Reason == "답 형식 오류: invalid json"
            && snap.LastDecision != null
            && snap.LastDecision.PartialRejects.Count == 2
            && snap.LastDecision.PartialRejects[0] == "extra 제외"
            && snap.LastDecision.PartialRejects[1] == "2단계까지만 받음";

        // EndedGoal.Where, StepResult.EndSeq/PlanHeldApplied/AcceptedByTimelineSeq reuse in TakeCleared/CopyOf, HostFacts InWorld distance rule.
        var endedStep = EndedGoal.Of(new PlanStep("goto", null, 1, "tile:7,8"));
        long sharedEndSeq = AITimelineSeq.Next();
        long stopCause = AITimelineSeq.Next();
        var cleared = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "goto tile:7,8", "llm:a#1", 10f, 1000L, new[] { 1 }, goalRev: 2, endSeq: sharedEndSeq, timelineSeq: sharedEndSeq, causeSeq: stopCause, countChanged: true);
        cleared.Ended = endedStep;
        var orphaned = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "goto tile:7,8", Source = "llm:a#1" });
        AIStepResult.TakeCleared(orphaned, cleared);
        orphaned.PlanHeldApplied = true;
        orphaned.HeldTimelineSeq = sharedEndSeq + 1;
        orphaned.AcceptedBy = 1;
        orphaned.AcceptedByTimelineSeq = sharedEndSeq + 2;
        var copied = StepResult.CopyOf(orphaned);

        var absentHost = new HostFacts { InWorld = false, Distance = 99, Name = "HostPlayer" };
        var presentHost = new HostFacts { InWorld = true, Distance = 12, Name = "HostPlayer" };
        string absentHostJson = AIReportWorld.HostObject4Zone(new ReportWorldFacts { Host = absentHost }, Esc);
        string presentHostJson = AIReportWorld.HostObject4Zone(new ReportWorldFacts { Host = presentHost }, Esc);

        string goalsSrc = Src("AIGoals.cs");
        string cmdsSrc = Src("AIBody.Commands.cs");
        int iReplaceSeq = goalsSrc.IndexOf("long replaceEndSeq = Goal.IsReal ? AITimelineSeq.Next() : 0;", StringComparison.Ordinal);
        int iGoalStarting = iReplaceSeq >= 0 ? goalsSrc.IndexOf("AIExperience.GoalStarting(", iReplaceSeq, StringComparison.Ordinal) : -1;
        bool wiringOk = iReplaceSeq > 0 && iGoalStarting > iReplaceSeq
            && goalsSrc.Contains("long stopCauseSeq = AITimelineSeq.Next();")
            && cmdsSrc.Contains("long stopCauseSeq = AITimelineSeq.Next();");

        Program.Check(
            rejectsOk
            && endedStep != null && endedStep.Where == "tile:7,8"
            && copied.EndSeq == sharedEndSeq && copied.CauseSeq == stopCause && copied.CountChanged && copied.Ended?.Where == "tile:7,8"
            && copied.PlanHeldApplied && copied.HeldTimelineSeq == sharedEndSeq + 1 && copied.AcceptedBy == 1 && copied.AcceptedByTimelineSeq == sharedEndSeq + 2
            && !absentHost.InWorld && !absentHostJson.Contains("\"distance\"") && presentHostJson.Contains("\"distance\":12")
            && wiringOk,
            "M1-6 PartialRejects survive Lost FullRejected, StepResult/EndedGoal invariants hold, HostObject4Zone omits distance by InWorld, and SetGoal/stopCauseSeq wiring matches");
    }
}
