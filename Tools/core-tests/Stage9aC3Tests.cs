// Stage9aC3Tests — parity and edge-case tests for AIDownLog, AIReportSlim.Downs,
// FightFact/DownLossFact/GraveAskFact rendering, CombatPlayerDown, ReportEventsFacts.Failures,
// GoalFacts.LastAnswerRejected, and MeBodyFacts.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

public static class Stage9aC3Tests
{
    static string Esc(string s) => TestReportInputs.Esc(s);

    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    public static void Run()
    {
        DownLogCompatibilityAndN3();
        DownsSlimN2AndD9();
        BuildDownAndCombatLineCountN4();
        VitalsRawRemovalAndN8();
        FailuresOwnerAndStructuredC7();
        MeBodyAndLastAnswerRejectedB6N10();
    }

    static void DownLogCompatibilityAndN3()
    {
        var utf8 = new UTF8Encoding(false);
        const string legacyA = "2026-11-11 23:24:04 DOWN #1 at (01.00,-0.0) hunger 40; health [5s ago 120]; by: [enemy:Caveling 30x3]; cause: 적 Caveling의 공격; running skill: Attack x; goal: 구리; last choices: [a]";
        const string shortWithUnix = "2026-12-06 00:11:40 DOWN #2 at (-61.2,20.4) hp 0; by: [enemy:SlimeBoss 90x1]; cause: 자유 문장; unix: 12345";
        const string truncatedEnemy = "x; by: [enemy:Larva 1x1]; cause: x";
        const string legacyC = "2026-11-12 08:00:00 DOWN #4 at (5.0,6.0) hunger 0; health []; by: [unknown:원인_모름 40x1]; near: CavelingBrute; cause: 원인 모름; running skill: 없음; goal: 없음; last choices: []";

        // 1. Short form without "; running skill:" must NOT get HasExactUnix even if free text ends with "; unix: 12345"
        var parsedShort = AIDownLog.ParseRawLine(shortWithUnix);
        Program.Check(parsedShort != null && !parsedShort.HasExactUnix
            && parsedShort.CauseText == "자유 문장; unix: 12345"
            && parsedShort.ReportLine == "2026-12-06 00:11:40 (-61.2,20.4) 자유 문장; unix: 12345"
            && parsedShort.ReportLine == AIDownCause.ReportLine(shortWithUnix),
            "C3-N3a short form without running skill ignores accidental '; unix:' tail");

        // 2. BuildDown single-line record appends exact unix and builds direct-insert Entry;
        // multiline goal ("두\n줄") preserves baseline physical line split without '; unix:' so Recent(1) == [].
        var atUtc = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        DateTime atLocal = atUtc.ToLocalTime().DateTime;
        string expectedBuiltWhen = new DateTime(atLocal.Year, atLocal.Month, atLocal.Day, atLocal.Hour, atLocal.Minute, atLocal.Second, DateTimeKind.Unspecified)
            .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        string expectedBuiltReportLine = $"{expectedBuiltWhen} (12.3,-4.6) 적 MushroomBrute의 공격";
        var by = new List<DownBy> { new DownBy { Kind = "enemy", Name = "MushroomBrute", Dmg = 80, N = 2, Src = "hit" } };
        var built = AIDownLog.BuildDown(3, atUtc, 12.34, -4.56, 30, new[] { "2s ago 50" }, by, "", "적 MushroomBrute의 공격", "MushroomBrute 2.0 hp300", "Attack k", "구리 캐기", new[] { "c1", "c2" });
        Program.Check(built.Entry != null
            && built.DiskLine.EndsWith($"; unix: {atUtc.ToUnixTimeSeconds()}\n", StringComparison.Ordinal)
            && built.DiskLine.IndexOf('\n') == built.DiskLine.Length - 1
            && built.Entry.HasExactUnix && built.Entry.Unix == atUtc.ToUnixTimeSeconds()
            && built.Entry.ReportLine == expectedBuiltReportLine
            && AIDownCause.ReportLine(built.DiskLine.TrimEnd('\n')) == expectedBuiltReportLine
            && AIDownCause.LineEnemies(built.DiskLine.TrimEnd('\n')).SequenceEqual(new[] { "MushroomBrute" }),
            "C3-N3b BuildDown single-line record emits exact unix and matches fixed baseline report line");

        var builtMulti = AIDownLog.BuildDown(3, atUtc, 12.34, -4.56, 30, new[] { "2s ago 50" }, by, "", "적 MushroomBrute의 공격", "MushroomBrute 2.0 hp300", "Attack k", "두\n줄", new[] { "c1", "c2" });
        var multiLog = new AIDownLog(null);
        multiLog.Add(builtMulti.Entry, builtMulti.DiskLine, null);
        Program.Check(builtMulti.Entry == null
            && !builtMulti.DiskLine.Contains("; unix:")
            && builtMulti.DiskLine.Contains("goal: 두\n줄; last choices: [c1 | c2]\n")
            && multiLog.Count == 2
            && multiLog.Recent(1).Count == 0
            && multiLog.Recent(2).SequenceEqual(new[] { expectedBuiltReportLine })
            && multiLog.EnemiesCount("MushroomBrute") == 1,
            "C3-N3b multiline goal preserves baseline 2 physical lines, omits '; unix:', and keeps Recent(1) == []");

        // 2b. Unclosed legacy record A + next-day record B on same physical line must NOT attach B's unix to A.
        var nextDayUtc = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        const string unclosedA = "2026-12-09 12:00:00 DOWN #1 at (1.0,2.0) hunger 40; health [5s ago 120]; by: [enemy:Caveling 30x1]; cause: 원인 A; running skill: Attack x; goal: 구리; last choices: [a]";
        var builtDayB = AIDownLog.BuildDown(2, nextDayUtc, 3.0, 4.0, 30, new[] { "1s ago 10" }, by, "", "원인 B", "", "Attack y", "철", new[] { "b" });
        var joinedLog = new AIDownLog(null);
        joinedLog.Add(unclosedA, null);
        joinedLog.Add(builtDayB.Entry, builtDayB.DiskLine, null);
        var joinedEntries = joinedLog.RecentEntries(10);
        var dec10Local = new DateTime(2026, 12, 10, 12, 5, 0, DateTimeKind.Unspecified);
        var dec10Utc = new DateTimeOffset(DateTime.SpecifyKind(dec10Local, DateTimeKind.Local)).ToUniversalTime();
        var slimJoined = AIReportSlim.Downs(new List<DownEntry>
        {
            joinedEntries[0],
            new DownEntry { IsReportable = true, HasWall = true, WallTime = dec10Local.AddSeconds(-10), HasSpot = true, X = 90, Z = 90, CauseText = "d1" },
            new DownEntry { IsReportable = true, HasWall = true, WallTime = dec10Local.AddSeconds(-5), HasSpot = true, X = 90, Z = 90, CauseText = "d2" },
            new DownEntry { IsReportable = true, HasWall = true, WallTime = dec10Local.AddSeconds(-1), HasSpot = true, X = 90, Z = 90, CauseText = "d3" },
        }, dec10Local, dec10Utc, out int slimJoinedMore);
        Program.Check(joinedLog.Count == 1
            && joinedEntries.Count == 1
            && !joinedEntries[0].HasExactUnix
            && joinedEntries[0].WallText == "2026-12-09 12:00:00"
            && joinedEntries[0].CauseText == "원인 A"
            && joinedEntries[0].ReportLine == "2026-12-09 12:00:00 (1.0,2.0) 원인 A"
            && slimJoined.Count == 3 && slimJoinedMore == 1,
            "C3-N3 unclosed line A + next-day B keeps A's wall time and cause without stealing B's unix");

        // 2c. Out-of-range unix (253402300800) falls back to wall time without throwing; broken date keeps wire wall == "".
        const string badUnixLine = "2026-11-11 23:24:04 DOWN #1 at (1.0,2.0) hunger 40; health []; by: [enemy:Caveling 30x1]; cause: 범위 밖; running skill: 없음; goal: 없음; last choices: []; unix: 253402300800";
        var parsedBadUnix = AIDownLog.ParseRawLine(badUnixLine);
        var manualBadUnix = new DownEntry
        {
            IsReportable = true, HasExactUnix = true, Unix = 253402300800L,
            HasWall = true, WallTime = new DateTime(2026, 11, 11, 23, 24, 4, DateTimeKind.Unspecified), WallText = "2026-11-11 23:24:04",
            HasSpot = true, X = 1.0, Z = 2.0, SpotXText = "1.0", SpotZText = "2.0", CauseText = "수동 범위 밖",
        };
        bool slimNoThrow = true;
        try
        {
            var probeNow = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Unspecified);
            var probeNowUtc = new DateTimeOffset(DateTime.SpecifyKind(probeNow, DateTimeKind.Local)).ToUniversalTime();
            AIReportSlim.Downs(new List<DownEntry>
            {
                parsedBadUnix, manualBadUnix,
                new DownEntry { IsReportable = true, HasWall = true, WallTime = probeNow.AddSeconds(-30), HasSpot = true, X = 90, Z = 90, CauseText = "r1" },
                new DownEntry { IsReportable = true, HasWall = true, WallTime = probeNow.AddSeconds(-20), HasSpot = true, X = 90, Z = 90, CauseText = "r2" },
                new DownEntry { IsReportable = true, HasWall = true, WallTime = probeNow.AddSeconds(-10), HasSpot = true, X = 90, Z = 90, CauseText = "r3" },
            }, probeNow, probeNowUtc, out _);
        }
        catch { slimNoThrow = false; }

        const string badDateLine = "bad date DOWN #1 at (1.0,2.0) hp 0; cause: x";
        var parsedBadDate = AIDownLog.ParseRawLine(badDateLine);
        var badDateFact = new DownFact
        {
            Id = 1, Unix = parsedBadDate.Unix, WallText = parsedBadDate.WallText, DisplayWallToken = parsedBadDate.DisplayWallToken,
            HasSpot = parsedBadDate.HasSpot, X = parsedBadDate.X, Z = parsedBadDate.Z,
            SpotXText = parsedBadDate.SpotXText, SpotZText = parsedBadDate.SpotZText, CauseText = parsedBadDate.CauseText,
            Killer = parsedBadDate.Killer, Enemies = new List<string>(parsedBadDate.Enemies), ReportLine = parsedBadDate.ReportLine,
        };
        var badDateVf = new ReportVitalsFacts { Downs = new List<DownFact> { badDateFact } };
        string badDateField = AIReportVitals.RecentDownsField(badDateVf, Esc);
        string badDateWire = AIReportVitals.BridgeJson(badDateVf, Esc);
        Program.Check(parsedBadUnix != null && !parsedBadUnix.HasExactUnix && parsedBadUnix.HasWall && slimNoThrow
            && parsedBadDate != null && !parsedBadDate.HasWall && parsedBadDate.WallText == ""
            && parsedBadDate.DisplayWallToken == "bad date"
            && badDateField == "\"recent_downs\":[\"bad date (1.0,2.0) x\"],"
            && badDateWire.Contains("\"wall\":\"\""),
            "C3-N3 out-of-range unix falls back without throwing and broken date keeps wire wall == '' while preserving report line");

        // 3. 3-way parity on an LF-closed file (direct-insert branch genuinely exercised) + separate CR/unclosed/surrogate/multiline files
        string dir = Path.Combine(Path.GetTempPath(), "s9ac3-dl-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(dir);
        try
        {
            // Verify direct-insert branch on LF-closed log (probeEntry carries distinct Unix that Feed() would overwrite).
            var directProbe = new AIDownLog(null);
            directProbe.Add(legacyA + "\n", null);
            var markerEntry = new DownEntry
            {
                IsReportable = true, HasExactUnix = true, Unix = atUtc.ToUnixTimeSeconds() + 7,
                HasWall = true, WallTime = built.Entry.WallTime, WallText = built.Entry.WallText, DisplayWallToken = built.Entry.DisplayWallToken,
                HasSpot = true, X = 12.3, Z = -4.6, SpotXText = "12.3", SpotZText = "-4.6",
                CauseText = "적 MushroomBrute의 공격", Enemies = new List<string> { "MushroomBrute" },
            };
            directProbe.Add(markerEntry, built.DiskLine, null);
            bool directBranchTaken = directProbe.RecentEntries(10)[1].Unix == atUtc.ToUnixTimeSeconds() + 7;

            string p = Path.Combine(dir, AIDownLog.FileName);
            File.WriteAllText(p, legacyA + "\r\n" + truncatedEnemy + "\n", utf8);
            var writer = new AIRecordWriter(true);
            var log = AIDownLog.Load(p, AIDownLog.ReadFile);
            log.Add(built.Entry, built.DiskLine, writer);
            log.Add(legacyC + "\n", writer);

            var reloaded = AIDownLog.Load(p, AIDownLog.ReadFile);
            string[] expectedFixedRecent =
            {
                "2026-11-11 23:24:04 (01.00,-0.0) 적 Caveling의 공격",
                expectedBuiltReportLine,
                "2026-11-12 08:00:00 (5.0,6.0) 원인 모름",
            };
            var expectedFixedCounts = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["Caveling"] = 1,
                ["Larva"] = 1,
                ["MushroomBrute"] = 1,
                ["CavelingBrute"] = 1,
            };

            Program.Check(directBranchTaken
                && log.Count == 4 && reloaded.Count == 4 && log.Bytes == reloaded.Bytes
                && log.Recent(10).SequenceEqual(expectedFixedRecent)
                && reloaded.Recent(10).SequenceEqual(expectedFixedRecent)
                && log.RecentEntries(10).Count == 3 && reloaded.RecentEntries(10).Count == 3
                && log.RecentEntries(10)[0].WallText == "2026-11-11 23:24:04"
                && log.RecentEntries(10)[1].WallText == expectedBuiltWhen
                && log.RecentEntries(10)[2].WallText == "2026-11-12 08:00:00"
                && log.RecentEntries(10)[1].HasExactUnix && reloaded.RecentEntries(10)[1].HasExactUnix
                && log.RecentEntries(10)[1].Unix == atUtc.ToUnixTimeSeconds() && reloaded.RecentEntries(10)[1].Unix == atUtc.ToUnixTimeSeconds()
                && !log.RecentEntries(10)[0].HasExactUnix && !log.RecentEntries(10)[2].HasExactUnix
                && log.Counts().Count == expectedFixedCounts.Count && reloaded.Counts().Count == expectedFixedCounts.Count
                && expectedFixedCounts.All(kv => log.EnemiesCount(kv.Key) == kv.Value && reloaded.EnemiesCount(kv.Key) == kv.Value),
                "C3-N3c/d LF-closed direct-insert 3-way parity matches fixed baseline literals, counts, physical line count, and exact unix");

            // 3b. Separate disk parity for standalone CR ending, multiline goal, and unclosed normal A + B append
            string pCr = Path.Combine(dir, "cr.log");
            File.WriteAllText(pCr, legacyA + "\r\n" + truncatedEnemy + "\r", utf8);
            var logCr = AIDownLog.Load(pCr, AIDownLog.ReadFile);
            logCr.Add(built.Entry, built.DiskLine, writer);
            var relCr = AIDownLog.Load(pCr, AIDownLog.ReadFile);

            string pMulti = Path.Combine(dir, "multi.log");
            File.WriteAllText(pMulti, legacyA + "\n", utf8);
            var logMulti = AIDownLog.Load(pMulti, AIDownLog.ReadFile);
            logMulti.Add(builtMulti.Entry, builtMulti.DiskLine, writer);
            var relMulti = AIDownLog.Load(pMulti, AIDownLog.ReadFile);

            string pJoin = Path.Combine(dir, "join.log");
            File.WriteAllText(pJoin, unclosedA, utf8);
            var logJoin = AIDownLog.Load(pJoin, AIDownLog.ReadFile);
            logJoin.Add(builtDayB.Entry, builtDayB.DiskLine, writer);
            var relJoin = AIDownLog.Load(pJoin, AIDownLog.ReadFile);

            Program.Check(logCr.Count == relCr.Count && logCr.Recent(10).SequenceEqual(relCr.Recent(10))
                && logMulti.Count == 3 && relMulti.Count == 3 && logMulti.Recent(1).Count == 0 && relMulti.Recent(1).Count == 0
                && logJoin.Count == 1 && relJoin.Count == 1 && !logJoin.RecentEntries(10)[0].HasExactUnix && !relJoin.RecentEntries(10)[0].HasExactUnix
                && logJoin.Recent(10).SequenceEqual(new[] { "2026-12-09 12:00:00 (1.0,2.0) 원인 A" })
                && relJoin.Recent(10).SequenceEqual(new[] { "2026-12-09 12:00:00 (1.0,2.0) 원인 A" }),
                "C3-N3 standalone CR, multiline goal, and unclosed A+B match disk reload");

            // 4. Unclosed EOF (_open==true) append + lone surrogate U+FFFD roundtrip parity
            string pOpen = Path.Combine(dir, "open.log");
            File.WriteAllText(pOpen, "partial-open-prefix", utf8);
            var logOpen = AIDownLog.Load(pOpen, AIDownLog.ReadFile);
            logOpen.Add(built.Entry, built.DiskLine, writer);
            var builtSur = AIDownLog.BuildDown(4, atUtc.AddSeconds(10), 1.0, 2.0, 10, null, by, "", "원인\ud800끝", "", "없음", "없음", null);
            logOpen.Add(builtSur.Entry, builtSur.DiskLine, writer);
            var reloadOpen = AIDownLog.Load(pOpen, AIDownLog.ReadFile);
            Program.Check(logOpen.Count == reloadOpen.Count && logOpen.Bytes == reloadOpen.Bytes
                && logOpen.Recent(10).SequenceEqual(reloadOpen.Recent(10))
                && logOpen.Counts().Count == reloadOpen.Counts().Count
                && logOpen.Counts().All(kv => reloadOpen.Counts()[kv.Key] == kv.Value)
                && logOpen.Lines.SequenceEqual(reloadOpen.Lines),
                "C3-N3c unclosed EOF append and lone surrogate U+FFFD roundtrip match disk reload");

            // 5. TryReload _entrySeq continuity
            string pRel = Path.Combine(dir, "reload.log");
            File.WriteAllText(pRel, legacyA + "\n" + legacyC + "\n", utf8);
            int reads = 0;
            Func<string, byte[]> flaky = path => { reads++; if (reads == 1) throw new IOException("locked"); return AIDownLog.ReadFile(path); };
            var logRel = AIDownLog.LoadOrEmpty(pRel, flaky, out Exception e0);
            logRel.Add(built.Entry, built.DiskLine, null);
            bool okRel = logRel.TryReload(flaky, out Exception e1);
            long maxBefore = logRel.RecentEntries(10).Max(e => e.Id);
            var builtNext = AIDownLog.BuildDown(5, atUtc.AddSeconds(20), 2.0, 3.0, 10, null, by, "", "다음", "", "없음", "없음", null);
            logRel.Add(builtNext.Entry, builtNext.DiskLine, null);
            var afterEntries = logRel.RecentEntries(10);
            Program.Check(e0 != null && okRel && e1 == null && afterEntries.Count == 4
                && afterEntries[afterEntries.Count - 1].Id > maxBefore
                && afterEntries.Select(e => e.Id).Distinct().Count() == 4,
                "C3-N3e TryReload syncs _entrySeq so subsequent entries receive strictly increasing unique IDs");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        // 6. UTF-16 CauseMax 240 vs 241 boundary + DownFact direct render
        string c240 = new string('가', 240);
        string c241 = new string('가', 241);
        var vf = new ReportVitalsFacts
        {
            Downs = new List<DownFact>
            {
                new DownFact { Id = 1, WallText = "2026-12-10 01:02:03", HasSpot = true, X = 1.0, Z = 0.0, SpotXText = "01.00", SpotZText = "-0.0", CauseText = c240 },
                new DownFact { Id = 2, WallText = "2026-12-10 01:02:04", HasSpot = true, X = 1.0, Z = 0.0, SpotXText = "01.00", SpotZText = "-0.0", CauseText = c241 },
            },
        };
        string field = AIReportVitals.RecentDownsField(vf, Esc);
        string expectField = $"\"recent_downs\":[\"2026-12-10 01:02:03 (01.00,-0.0) {c240}\",\"2026-12-10 01:02:04 (01.00,-0.0) {c240}…\"],";
        Program.Check(field == expectField, "C3-N3 CauseMax 240/241 UTF-16 boundary and original SpotXText/SpotZText spelling in RecentDownsField");
    }

    static void DownsSlimN2AndD9()
    {
        // Same-timezone 1ms precision on 1800s and future 60s boundaries (J2 N2 exact counterexample)
        var baseUtc = new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero);
        DateTime baseLocal = baseUtc.ToLocalTime().DateTime;
        DownEntry MakeExact(int offsetSec, double x, double z)
        {
            var u = baseUtc.AddSeconds(offsetSec);
            var loc = u.ToLocalTime().DateTime;
            return new DownEntry
            {
                IsReportable = true, HasExactUnix = true, Unix = u.ToUnixTimeSeconds(),
                HasWall = true, WallTime = loc, WallText = loc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                HasSpot = true, X = x, Z = z, SpotXText = x.ToString("F1", CultureInfo.InvariantCulture), SpotZText = z.ToString("F1", CultureInfo.InvariantCulture),
                CauseText = "c" + offsetSec,
            };
        }
        DownEntry MakeLegacy(int offsetSec, double x, double z)
        {
            var loc = baseLocal.AddSeconds(offsetSec);
            return new DownEntry
            {
                IsReportable = true, HasExactUnix = false, Unix = baseUtc.AddSeconds(offsetSec).ToUnixTimeSeconds(),
                HasWall = true, WallTime = loc, WallText = loc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                HasSpot = true, X = x, Z = z, SpotXText = x.ToString("F1", CultureInfo.InvariantCulture), SpotZText = z.ToString("F1", CultureInfo.InvariantCulture),
                CauseText = "l" + offsetSec,
            };
        }

        // Entry at t=0 (far away, outside last 3): report at 1799.999s (kept), 1800.000s (kept), 1800.001s (dropped), 1800.500s (dropped)
        var list = new List<DownEntry>
        {
            MakeExact(0, 100, 100),
            MakeExact(100, 0, 0),
            MakeExact(200, 0, 0),
            MakeExact(300, 0, 0),
        };
        var kUnder1ms = AIReportSlim.Downs(list, baseLocal.AddSeconds(1800).AddMilliseconds(-1), baseUtc.AddSeconds(1800).AddMilliseconds(-1), out int mUnder);
        var kExact1800 = AIReportSlim.Downs(list, baseLocal.AddSeconds(1800), baseUtc.AddSeconds(1800), out int m0);
        var kOver1ms = AIReportSlim.Downs(list, baseLocal.AddSeconds(1800).AddMilliseconds(1), baseUtc.AddSeconds(1800).AddMilliseconds(1), out int m1);
        var kOver500ms = AIReportSlim.Downs(list, baseLocal.AddSeconds(1800).AddMilliseconds(500), baseUtc.AddSeconds(1800).AddMilliseconds(500), out int m5);
        Program.Check(kUnder1ms.Count == 4 && mUnder == 0 && kExact1800.Count == 4 && m0 == 0 && kOver1ms.Count == 3 && m1 == 1 && kOver500ms.Count == 3 && m5 == 1,
            "C3-N2 1799.999s, 1800.000s, 1800.001s, and 1800.500s boundaries match baseline exactly in same timezone");

        // Future 60.000s vs 60.001s
        var futList = new List<DownEntry>
        {
            MakeExact(60, 100, 100),
            MakeExact(-5000, 0, 0),
            MakeExact(-4900, 0, 0),
            MakeExact(-4800, 0, 0),
        };
        var fIn = AIReportSlim.Downs(futList, baseLocal, baseUtc, out int mfIn);
        var fOut = AIReportSlim.Downs(futList, baseLocal.AddMilliseconds(-1), baseUtc.AddMilliseconds(-1), out int mfOut);
        Program.Check(fIn.Count == 4 && mfIn == 0 && fOut.Count == 3 && mfOut == 1,
            "C3-N2 future 60.000s vs 60.001s boundary matches baseline");

        // Mixed HasExactUnix both directions for 6-tile / 24-hour near-latest window
        var mixA = new List<DownEntry>
        {
            MakeLegacy(0, 10, 10),         // legacy old, within 6 tiles and exactly 24h before latest exact
            MakeLegacy(-1, 10, 10),        // legacy old, 24h + 1s before latest -> dropped
            MakeExact(1000, 90, 90),
            MakeExact(2000, 90, 90),
            MakeExact(24 * 3600, 13, 14),  // exact latest (dist 5 <= 6)
        };
        var kmA = AIReportSlim.Downs(mixA, baseLocal.AddHours(30), baseUtc.AddHours(30), out int mmA);
        var mixB = new List<DownEntry>
        {
            MakeExact(0, 10, 10),          // exact old, within 6 tiles and 24h before latest legacy
            MakeExact(-1, 10, 10),         // exact old, 24h + 1s before latest -> dropped
            MakeLegacy(1000, 90, 90),
            MakeLegacy(2000, 90, 90),
            MakeLegacy(24 * 3600, 13, 14), // legacy latest (dist 5 <= 6)
        };
        var kmB = AIReportSlim.Downs(mixB, baseLocal.AddHours(30), baseUtc.AddHours(30), out int mmB);
        Program.Check(kmA.Count == 4 && mmA == 1 && kmA[0].CauseText == "l0"
            && kmB.Count == 4 && mmB == 1 && kmB[0].CauseText == "c0",
            "C3-N2 mixed HasExactUnix both directions preserve 6-tile / 24h boundary");

        // D9 timezone shift correction: entry's WallTime is from a +9h timezone (looks 8h50m in the future in UTC),
        // but HasExactUnix=true knows it happened 600s ago -> kept!
        var shifted = new DownEntry
        {
            IsReportable = true, HasExactUnix = true, Unix = baseUtc.ToUnixTimeSeconds(),
            HasWall = true, WallTime = baseUtc.UtcDateTime.AddHours(9), WallText = "2026-12-10 12:00:00",
            HasSpot = true, X = 100, Z = 100, SpotXText = "100.0", SpotZText = "100.0", CauseText = "tz",
        };
        var tzList = new List<DownEntry> { shifted, MakeExact(-10000, 0, 0), MakeExact(-9900, 0, 0), MakeExact(-9800, 0, 0) };
        var kTz = AIReportSlim.Downs(tzList, baseUtc.UtcDateTime.AddMinutes(10), baseUtc.AddMinutes(10), out int mTz);
        Program.Check(kTz.Count == 4 && mTz == 0 && kTz[0].CauseText == "tz",
            "C3-D9 timezone shift: HasExactUnix keeps down 10 min ago even when local WallTime appears hours ahead");
    }

    static void BuildDownAndCombatLineCountN4()
    {
        string combatRaw = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombat.cs"));
        int lf = combatRaw.Count(c => c == '\n');
        string combat = combatRaw.Replace("\r\n", "\n");
        int dn = combat.IndexOf("private static void Down(World server", StringComparison.Ordinal);
        string downBody = dn >= 0 ? combat.Substring(dn, Math.Min(3500, combat.Length - dn)) : "";
        int iBuild = downBody.IndexOf("AIDownLog.BuildDown(", StringComparison.Ordinal);
        int iLast = downBody.IndexOf("S._lastDown = info;", StringComparison.Ordinal);
        int iGrave = downBody.IndexOf("AIGrave.OnDown(", StringComparison.Ordinal);
        int iClear = downBody.IndexOf("S._hits.Clear();", StringComparison.Ordinal);
        int iLog = downBody.IndexOf("AIPlayerSpikeMod.Log(built.VitalsLogLine);", StringComparison.Ordinal);
        int iReply = downBody.IndexOf("AIPlayerSpikeMod.Reply(built.ChatLine, ChatKind.Status);", StringComparison.Ordinal);
        int iEvt = downBody.IndexOf("AIPlanner.AddEventRecord(EventRecord.CombatPlayerDown(built.CauseFact), force: false);", StringComparison.Ordinal);
        int iDisk = downBody.IndexOf("DownLogFor(w)?.Add(built.Entry, built.DiskLine", StringComparison.Ordinal);
        Program.Check(lf <= 2250
            && iBuild > 0 && iLast > iBuild && iGrave > iLast && iClear > iGrave
            && iLog > iClear && iReply > iLog && iEvt > iReply && iDisk > iEvt
            && downBody.Contains("AIDownCause.Sentence(S._hits, now, lastEnemies, hunger, near, by)"),
            $"C3-N4 AICombat.cs LF={lf} (<=2250), Down() reuses precomputed by once, and preserves capture-before-clear order");

        // Precomputed-by overload matches legacy Sentence output byte-for-byte with multiple recent hits.
        var multiHits = new List<HurtHit>
        {
            new HurtHit { T = 98.0f, Dmg = 25, HpBefore = 65, Kind = "enemy", Name = "Larva", Src = "hit" },
            new HurtHit { T = 99.5f, Dmg = 40, HpBefore = 40, Kind = "enemy", Name = "Caveling", Src = "hit" },
        };
        var preBy = AIDownCause.By(multiHits, 100f);
        string sLegacy = AIDownCause.Sentence(multiHits, 100f, "", 50, "");
        string sPre = AIDownCause.Sentence(multiHits, 100f, "", 50, "", preBy);
        const string expectedMultiSentence = "적 Caveling의 공격(나를 노림) — 마지막 피해 40(체력 40 → 0), 최근 2초 동안 받은 피해: Caveling 40(1번), Larva 25(1번) / 보이는 적 없음";
        Program.Check(sPre == expectedMultiSentence && sLegacy == expectedMultiSentence,
            "C3-N4 AIDownCause.Sentence precomputed-by overload matches fixed literal and legacy overload");
    }

    static void VitalsRawRemovalAndN8()
    {
        // 1. FightRecord.Id monotonic + FightFact game-clock ago_s fixed literal parity
        var flog = new AIFightLog();
        var r1 = new FightRecord { Unix = 1700000100, At = 95.2f, Secs = 4.2f, Downs = 0, Damage = 15, EndHp = 85, MaxHp = 100, Enemies = new Dictionary<string, int> { ["Caveling"] = 2 }, Fell = new Dictionary<string, int> { ["Caveling"] = 1 } };
        var r2 = new FightRecord { Unix = 1700000105, At = 99.1f, Secs = 2.0f, Downs = 1, Damage = 100, EndHp = 50, MaxHp = 100, Enemies = new Dictionary<string, int> { ["Caveling"] = 1 } };
        flog.Add(r1);
        flog.Add(r2);
        var vf = new ReportVitalsFacts
        {
            Unix = 1700000200,
            NowT = 100.0f,
            FightsNowT = 100.0f,
            FightTally = new Dictionary<string, (int, int)> { ["Caveling"] = (2, 1) },
            Fights = new List<FightFact>
            {
                new FightFact { Id = r1.Id, Unix = r1.Unix, At = r1.At, Secs = r1.Secs, AgoSeconds = (int)(100.0f - r1.At), TopEnemy = "Caveling", Enemies = new Dictionary<string, int>(r1.Enemies), Fell = new Dictionary<string, int>(r1.Fell), Downs = r1.Downs, Damage = r1.Damage, EndHp = r1.EndHp, MaxHp = r1.MaxHp },
                new FightFact { Id = r2.Id, Unix = r2.Unix, At = r2.At, Secs = r2.Secs, AgoSeconds = (int)(100.0f - r2.At), TopEnemy = "Caveling", Enemies = new Dictionary<string, int>(r2.Enemies), Fell = new Dictionary<string, int>(), Downs = r2.Downs, Damage = r2.Damage, EndHp = r2.EndHp, MaxHp = r2.MaxHp },
            },
        };
        string fightJson = AIReportVitals.RecentFightsField(vf, Esc);
        const string expectFight = "\"recent_fights\":[\"4초 전 끝, 4초: Caveling 2. 쓰러진 적 Caveling 1(누가 쳤는지 모름). 나 쓰러짐 0번, 받은 피해 15, 끝 체력 85/100. 이 월드 전적: Caveling 싸움 2번 중 쓰러짐 1번\",\"0초 전 끝, 2초: Caveling. 쓰러진 적 없음. 나 쓰러짐 1번, 받은 피해 100, 끝 체력 50/100(다시 일어난 뒤). 이 월드 전적: Caveling 싸움 2번 중 쓰러짐 1번\"],";
        Program.Check(r1.Id == 1 && r2.Id == 2 && fightJson == expectFight,
            "C3-B4 FightRecord.Id monotonic and FightFact renders via game clock (FightsNowT - At) without Raw");

        // 2. N8 DownLossFact 16-field copy + adjacent two graves recover_downs=3 (A 2, B 1) + source mutation isolation + Gone omits recover_*
        var g1 = new DownLoss
        {
            Down = 1, At = 50f, X = 10, Z = 20, GraveFound = true, GraveX = 10, GraveZ = 20, GraveSeen = 90f,
            Items = new Dictionary<string, int> { ["CopperOre"] = 5, ["Wood"] = 2 },
            RecoverDowns = 2, RecoverBy = new List<string> { "A", "A" },
        };
        AIDownLossRules.NoteOpened(g1, new Dictionary<string, int> { ["Wood"] = 2 }, new Dictionary<string, int> { ["CopperOre"] = 5 }, "tile:10,20", "자리 없음");
        var g2 = new DownLoss
        {
            Down = 2, At = 80f, X = 11, Z = 20, GraveFound = true, GraveX = 11, GraveZ = 20, GraveSeen = -1f,
            Items = new Dictionary<string, int> { ["Torch"] = 1 },
            RecoverDowns = 1, RecoverBy = new List<string> { "B" },
        };
        var liveLosses = new List<DownLoss> { g1, g2 };
        string baselineLossJson = AIDownLossRules.Json(liveLosses, 100f, Esc);

        var lossFacts = DownLossFact.CaptureAll(liveLosses, 100f);
        // Mutate live sources after capture
        g1.Items["CopperOre"] = 999; g1.RecoverBy.Clear(); g1.Gone = true; g2.RecoverDowns = 99;
        var vfLoss = new ReportVitalsFacts { NowT = 100f, Losses = lossFacts };
        string factLossJson = AIReportVitals.LostOnDownJson(vfLoss, Esc);
        const string expectLoss = "[{\"down\":1,\"ago_s\":50,\"fell_at\":\"tile:10,20\",\"items\":{\"CopperOre\":5,\"Wood\":2},\"recovered\":{\"Wood\":2},\"missing\":{\"CopperOre\":5},\"recovery\":\"일부만 돌아옴 — 다 회수 아님, 못 들어온 것: CopperOre 5(바닥 tile:10,20 근처)\",\"missing_why\":\"자리 없음\",\"missing_on_ground_near\":\"tile:10,20\",\"grave\":{\"at\":\"tile:10,20\",\"seen_ago_s\":10,\"state\":\"남아 있음(마지막으로 본 때 기준)\",\"recover_downs\":3,\"recover_note\":\"이 무덤을 열려다 3번 쓰러짐(A 2, B 1)\"}},{\"down\":2,\"ago_s\":20,\"fell_at\":\"tile:11,20\",\"items\":{\"Torch\":1},\"grave\":{\"at\":\"tile:11,20\",\"seen_ago_s\":null,\"state\":\"남아 있음(마지막으로 본 때 기준)\",\"recover_downs\":3,\"recover_note\":\"이 무덤을 열려다 3번 쓰러짐(A 2, B 1)\"}}]";
        var goneFact = new DownLossFact { Down = 3, At = 90f, FellX = 1, FellZ = 2, GraveFound = true, GraveGone = true, GraveX = 1, GraveZ = 2, GraveSeen = 95f, RecoverDowns = 4, RecoverBy = new[] { "A", "A", "A", "A" } };
        string goneJson = AIReportVitals.LostOnDownJson(new ReportVitalsFacts { NowT = 100f, Losses = new List<DownLossFact> { goneFact } }, Esc);
        Program.Check(factLossJson == expectLoss && baselineLossJson == expectLoss
            && !goneJson.Contains("recover_downs") && !goneJson.Contains("recover_note"),
            "C3-N8 DownLossFact renders adjacent two graves 3번 쓰러짐(A 2, B 1), isolates source mutations, and omits recover_* when Gone");

        // 3. GraveAskFact Heard=true vs Heard=false without Raw
        var vfAsk = new ReportVitalsFacts
        {
            Unix = 2000,
            OpenRequests = new List<GraveAskFact>
            {
                new GraveAskFact { GraveTile = "tile:3,4", AskedUnix = 1900, SaidUnix = 1950, Times = 2, Downs = 3, Said = "도와줘", Heard = true, Reply = "갈게", ReplyUnix = 1980 },
                new GraveAskFact { GraveTile = "tile:5,6", AskedUnix = 1910, SaidUnix = 1960, Times = 1, Downs = 4, Said = "무덤 부탁", Heard = false },
            },
        };
        string askField = AIReportVitals.OpenRequestsField(vfAsk, Esc);
        const string expectAsk = "\"open_requests\":[{\"about\":\"grave\",\"grave\":\"tile:3,4\",\"asked_ago_s\":100,\"said_ago_s\":50,\"times\":2,\"downs\":3,\"said\":\"도와줘\",\"reply\":\"갈게\",\"reply_ago_s\":20},{\"about\":\"grave\",\"grave\":\"tile:5,6\",\"asked_ago_s\":90,\"said_ago_s\":40,\"times\":1,\"downs\":4,\"said\":\"무덤 부탁\",\"reply\":null}],";
        Program.Check(askField == expectAsk,
            "C3-B5 GraveAskFact Heard=true/false renders byte-identical open_requests without Raw");
    }

    static void FailuresOwnerAndStructuredC7()
    {
        var buf = new FailureReportBuffer();
        buf.AddStructured("기지 넓히기", "basedig:#,#", "(#,#) 길 없음", "(1,2) 길 없음", new[] { "(1,2)" }, "확장", 10f, unix: 1000, goalRev: 7);
        buf.AddStructured("기지 넓히기", "basedig:#,#", "(#,#) 길 없음", "(3,4) 길 없음", new[] { "(3,4)" }, "확장", 12f, unix: 1002, goalRev: 8);
        var f1 = buf.TakeFacts(1010, 20f);
        buf.AddStructured("dig", "dig:#,#", "막힘", "막힘", new[] { "(5,6)" }, "", 15f, unix: 1005, goalRev: 9);
        buf.Lost();
        var f2 = buf.TakeFacts(1020, 25f);
        var ef = new ReportEventsFacts(null, 0, 0, f2);
        string field = AIReportEvents.RecentFailuresField(ef, Esc);
        const string expectFail = "\"recent_failures\":[{\"skill\":\"기지 넓히기\",\"count\":2,\"reason\":\"(3,4) 길 없음\",\"targets\":[\"(1,2)\",\"(3,4)\"],\"goal\":\"확장\",\"last_ago_s\":13},{\"skill\":\"dig\",\"count\":1,\"reason\":\"막힘\",\"targets\":[\"(5,6)\"],\"last_ago_s\":10}],";
        string emptyField = AIReportEvents.RecentFailuresField(new ReportEventsFacts(null, 0, 0), Esc);
        var g0 = f2.Groups[0];
        var wk = FailureWorkKeyFact.AtTile("basedig:#,#", 1, 2);
        var rf = FailureReasonFact.Fixed("(1,2) 길 없음", "(#,#) 길 없음", "(1,2)");
        string reportSrc = Src("Core/AIFailureReport.cs");
        Program.Check(field == expectFail && emptyField == ""
            && f1.Groups.Count == 1 && g0.FirstUnix == 1000 && g0.LastUnix == 1002 && g0.GoalRev == 8
            && g0.GroupKey == $"기지 넓히기|{wk.NormalizedKey}|{rf.Shape}"
            && !reportSrc.Contains("class FailureEntry")
            && !reportSrc.Contains("TextFailureFacts")
            && !reportSrc.Contains("NormalizeReason")
            && !reportSrc.Contains("NumberShape"),
            "C3-Failures ReportEventsFacts.Failures renders byte-identical recent_failures, preserves unix/goalRev, structured GroupKey matches, legacy FailureEntry/TextFailureFacts/C7 removed");
    }

    static void MeBodyAndLastAnswerRejectedB6N10()
    {
        // 1. GoalFacts.LastAnswerRejected: null, "", escaped string + CloneSnapshot + final key in AIPlanReport.cs
        var gNull = GoalFacts.CloneSnapshot(new GoalFacts { LastAnswerRejected = null });
        var gEmpty = GoalFacts.CloneSnapshot(new GoalFacts { LastAnswerRejected = "" });
        var gText = GoalFacts.CloneSnapshot(new GoalFacts { LastAnswerRejected = "잘못된 \"단계\"\n거절" });
        string reportSrc = Src("AIPlanReport.cs");
        int idxRej = reportSrc.IndexOf("sb.Append(\"\\\"last_answer_rejected\\\":\").Append(AIReportGoal.LastAnswerRejectedValue(f.Goal, Esc));", StringComparison.Ordinal);
        int idxClose = idxRej >= 0 ? reportSrc.IndexOf("sb.Append('}');", idxRej, StringComparison.Ordinal) : -1;
        string betweenRejAndClose = idxRej >= 0 && idxClose > idxRej
            ? reportSrc.Substring(idxRej + "sb.Append(\"\\\"last_answer_rejected\\\":\").Append(AIReportGoal.LastAnswerRejectedValue(f.Goal, Esc));".Length,
                idxClose - (idxRej + "sb.Append(\"\\\"last_answer_rejected\\\":\").Append(AIReportGoal.LastAnswerRejectedValue(f.Goal, Esc));".Length))
            : "";
        bool noExtraJsonAfterRej = idxRej > 0 && idxClose > idxRej && !betweenRejAndClose.Contains("sb.Append");
        static bool EndsWithLastAnswerRejected(string json, string expectedVal)
            => json != null && json.EndsWith(",\"last_answer_rejected\":" + expectedVal + "}", StringComparison.Ordinal);
        string sampleFinalJson = "{\"hp\":\"100/100\",\"last_answer_rejected\":" + AIReportGoal.LastAnswerRejectedValue(gNull, Esc) + "}";
        string mutatedExtraKeyJson = "{\"hp\":\"100/100\",\"last_answer_rejected\":" + AIReportGoal.LastAnswerRejectedValue(gNull, Esc) + ",\"extra\":1}";
        Program.Check(AIReportGoal.LastAnswerRejectedValue(gNull, Esc) == "null"
            && AIReportGoal.LastAnswerRejectedValue(gEmpty, Esc) == "\"\""
            && AIReportGoal.LastAnswerRejectedValue(gText, Esc) == "\"잘못된 \\\"단계\\\" 거절\""
            && noExtraJsonAfterRej
            && EndsWithLastAnswerRejected(sampleFinalJson, "null")
            && !EndsWithLastAnswerRejected(mutatedExtraKeyJson, "null")
            && !reportSrc.Contains("private static string _rejected"),
            "C3-B6/N7 last_answer_rejected renders null/empty/escaped from GoalFacts as the exact final JSON key (extra trailing key fails)");

        // 2. MeBodyFacts 13-key order, structured BagSort/BagDefer/StoredSpecial, mutation isolation, switch-off omission
        var vitals = new ReportVitalsFacts { Hp = new HpFact { Hp = 90, MaxHp = 120, TileX = 5, TileY = -3 } };
        var gear = new ReportGearFacts
        {
            Hand = new HandSnapshot { ItemId = "CopperMiningPick", Slot = 0, Amount = 80, Max = 100, Role = GearRole.Pick },
            Inventory = new GearInventorySnapshot(),
        };
        var bagList = new List<(string, int)> { ("CopperOre", 12), ("Wood", 5) };
        var sortList = new List<MeBagSortEntry> { new MeBagSortEntry("TinOre", 4), new MeBagSortEntry("Wood", 2) };
        var deferList = new List<MeBagDeferEntry> { new MeBagDeferEntry("CopperOre", 10) };
        var storedList = new List<StoredSpecialEntry> { new StoredSpecialEntry("CaveGuardianKey", 1, "chest:Chest@-1,4") };
        var meFull = new MeBodyFacts(75, 14, 2, bagList, "핫바 밖: Stone 3", sortList, deferList, "Wood 5 → 상자 1,2(재료)에 넣는 중", storedList);
        // Mutate input lists after construction
        bagList.Clear(); sortList.Clear(); deferList.Clear(); storedList.Clear();

        string renderedFull = AIReportGear.MeField(meFull, vitals, gear, Esc);
        const string expectHand = "CopperMiningPick — 쓸 만함(내구도 80/100, 80%)";
        const string expectGear = "곡괭이 없음 — 캐기는 맨손 수준 / 근접 무기 없음 — 공격은 맨손 수준";
        const string expectFull = "\"me\":{\"hp\":\"90/120\",\"hunger\":75,\"hand\":\"" + expectHand + "\",\"core_dist\":14,\"tile\":\"5,-3\",\"bag\":{\"CopperOre\":12,\"Wood\":5},\"bag_outside\":\"핫바 밖: Stone 3\",\"bag_sort\":\"TinOre 4·Wood 2 — 정리 운반 중(용도 상자에 넣을 것, 쓰거나 착용하지 않음)\",\"bag_defer\":\"기지에 들어가면 넣을 것: CopperOre 10 (써도 됨 — 쓰면 그만큼 덜 넣음)\",\"enemies_in_view\":2,\"bag_tidy\":\"Wood 5 → 상자 1,2(재료)에 넣는 중\",\"stored_special\":\"상자에 넣은 귀한 물건: CaveGuardianKey 1 → chest:Chest@-1,4 (꺼내려면 take)\",\"gear\":\"" + expectGear + "\"},";

        var meMin = new MeBodyFacts(50, 0, 0, null, "", null, null, "", null);
        string renderedMin = AIReportGear.MeField(meMin, vitals, gear, Esc);
        const string expectMin = "\"me\":{\"hp\":\"90/120\",\"hunger\":50,\"hand\":\"" + expectHand + "\",\"core_dist\":0,\"tile\":\"5,-3\",\"bag\":{},\"enemies_in_view\":0,\"gear\":\"" + expectGear + "\"},";

        Program.Check(renderedFull == expectFull && renderedMin == expectMin,
            "C3-B6/N10 MeBodyFacts preserves 13-key exact order with fixed baseline hand/gear literals, isolation, and optional key omission");
    }
}
