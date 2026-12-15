// Runtime execution tests for verbatim AIReportGather.CapturePeerBaseLive (sliced by SrcCut.cs).
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace PeerBaseLiveScene
{
    public sealed class AIAgent
    {
        public readonly string Id;
        public readonly string Name;

        private AIAgent(string id, string name) { Id = id; Name = name; }

        public static readonly AIAgent[] All =
        {
            new AIAgent("claude", "Claude"),
            new AIAgent("gpt", "ChatGPT"),
            new AIAgent("gemini", "Gemini"),
            new AIAgent("grok", "Grok"),
        };

        private static AIAgent _cur;
        public static AIAgent Cur => _cur ?? All[0];
        public static AIAgent InScope => _cur;

        public struct Scope : IDisposable
        {
            internal AIAgent prev;
            public void Dispose() { _cur = prev; }
        }

        public static Scope Enter(AIAgent a)
        {
            var s = new Scope { prev = _cur };
            _cur = a;
            return s;
        }

        public static void ResetScope() { _cur = null; }
    }

    public sealed class AIObservation
    {
        public float3 pos;
    }

    internal sealed class ReportFacts
    {
        public AIObservation O;
        public List<ShareBase> SharedBases;
        public Func<ShareBase, float, float, bool?> BaseAreaHook;
        public float NowT;
    }

    public static class AIBody
    {
        public static int2 TileOf(float3 p) => new int2((int)math.floor(p.x), (int)math.floor(p.z));
    }

    public static class AIVision
    {
        public static float2 CachedHalfExtents = new float2(8f, 8f);
        public static int HalfExtentsWrites;
        public static float2 PeekHalfExtents() => CachedHalfExtents;
        public static float2 HalfExtents() { HalfExtentsWrites++; return CachedHalfExtents; }
    }

    public static class AIPlayerSpikeMod
    {
        public static string WorldId = "w1";
        public static readonly HashSet<string> Joined = new HashSet<string>(StringComparer.Ordinal);
        public static readonly List<(string msg, Exception ex, AIAgent cur, AIAgent inScope)> ErrorLogs =
            new List<(string, Exception, AIAgent, AIAgent)>();

        public static bool IsJoined(AIAgent a) => a != null && Joined.Contains(a.Id);
        public static void LogError(string msg, Exception e) => ErrorLogs.Add((msg, e, AIAgent.Cur, AIAgent.InScope));
    }

    public static class AITravel
    {
        public static readonly HashSet<string> ThrowLoadedForAgent = new HashSet<string>(StringComparer.Ordinal);
        public static readonly HashSet<string> UnloadedAgents = new HashSet<string>(StringComparer.Ordinal);

        public static bool LoadedFor(string world)
        {
            string id = AIAgent.InScope != null ? AIAgent.InScope.Id : "";
            if (ThrowLoadedForAgent.Contains(id))
                throw new InvalidOperationException("injected LoadedFor failure for " + id);
            return !string.IsNullOrEmpty(world) && !UnloadedAgents.Contains(id);
        }
    }

    public static class AIWayLayer
    {
        public static class Memory
        {
            public static readonly Dictionary<string, AIWayMemory> Mems =
                new Dictionary<string, AIWayMemory>(StringComparer.Ordinal);
            public static readonly HashSet<string> ThrowMapCellAgents =
                new HashSet<string>(StringComparer.Ordinal);
            public static readonly Dictionary<string, Dictionary<(int, int), byte>> Maps =
                new Dictionary<string, Dictionary<(int, int), byte>>(StringComparer.Ordinal);

            public static AIWayMemory LoadedMem(string id)
                => id != null && Mems.TryGetValue(id, out var m) ? m : null;

            public static IWayNow NowFor((int x, int y) body, int room, float now, bool bodyKnown = true)
            {
                string id = AIAgent.InScope != null ? AIAgent.InScope.Id : "";
                Maps.TryGetValue(id, out var map);
                return new ProbeNow
                {
                    T = now,
                    B = body,
                    R = room,
                    BodyKnownFlag = bodyKnown,
                    ThrowOnMapCell = ThrowMapCellAgents.Contains(id),
                    Map = map
                };
            }
        }

        sealed class ProbeNow : IWayNow, IWayBodyKnown
        {
            public float T;
            public (int x, int y) B;
            public int R;
            public bool BodyKnownFlag;
            public bool ThrowOnMapCell;
            public Dictionary<(int, int), byte> Map;

            public bool BodyKnown => BodyKnownFlag;
            public float Now => T;
            public long Unix => 1000000L + (long)T;
            public (int x, int y) Body => B;
            public int Room => R;
            public bool InRange(int x, int y) => Math.Max(Math.Abs(x - B.x), Math.Abs(y - B.y)) <= 40;
            public byte MapCell(int x, int y)
            {
                if (ThrowOnMapCell) throw new InvalidOperationException("injected MapCell failure");
                return Map != null && Map.TryGetValue((x, y), out var v) ? v : WayRing.Unseen;
            }
            public byte MapWhy(int x, int y) => AIMapWhy.Unknown;
            public int Tool => 3;
            public long Layer(int x, int y) => 0;
            public int GroundAt(int x, int y) => -1;
            public byte TileState(int x, int y) => 255;
        }
    }

    public static class AIFarm
    {
        public static readonly Dictionary<(int, int), int> CurrentGrounds = new Dictionary<(int, int), int>();
        public static readonly List<(AIAgent scope, (int x, int y) body, int x, int y, float2? half)> GroundCalls =
            new List<(AIAgent, (int, int), int, int, float2?)>();

        public static int GroundAtNow((int x, int y) body, bool bodyKnown, int x, int y, float2? halfExtents = null)
        {
            GroundCalls.Add((AIAgent.InScope, body, x, y, halfExtents));
            if (!bodyKnown) return -1;
            float2 h = halfExtents.HasValue ? halfExtents.Value : AIVision.HalfExtents();
            if (Math.Abs(x - body.x) > h.x || Math.Abs(y - body.y) > h.y) return -1;
            return CurrentGrounds.TryGetValue((x, y), out int g) ? g : -1;
        }
    }

    public static class Tests
    {
        static void Reset()
        {
            AIAgent.ResetScope();
            AIPlayerSpikeMod.WorldId = "w1";
            AIPlayerSpikeMod.Joined.Clear();
            AIPlayerSpikeMod.ErrorLogs.Clear();
            AITravel.ThrowLoadedForAgent.Clear();
            AITravel.UnloadedAgents.Clear();
            AIWayLayer.Memory.Mems.Clear();
            AIWayLayer.Memory.ThrowMapCellAgents.Clear();
            AIWayLayer.Memory.Maps.Clear();
            AIFarm.CurrentGrounds.Clear();
            AIFarm.GroundCalls.Clear();
            AIVision.CachedHalfExtents = new float2(8f, 8f);
            AIVision.HalfExtentsWrites = 0;
        }

        public static void Run()
        {
            var claude = AIAgent.All[0];
            var gpt = AIAgent.All[1];
            var gemini = AIAgent.All[2];
            var grok = AIAgent.All[3];
            var bases = new List<ShareBase>
            {
                new ShareBase("base", true, 0, 0),
                new ShareBase("tile:100,0", false, 100, 0),
            };

            // 1) Out-of-scope safety: returns null without mutating scope or logging errors
            Reset();
            AIPlayerSpikeMod.Joined.Add(claude.Id);
            AIPlayerSpikeMod.Joined.Add(gpt.Id);
            var outScopeFacts = new ReportFacts { O = new AIObservation { pos = new float3(5f, 0f, 0f) }, SharedBases = bases, NowT = 10f };
            var outScopePayload = AIReportGather.Capture(outScopeFacts);
            Program.Check(outScopePayload == null && AIAgent.InScope == null && AIPlayerSpikeMod.ErrorLogs.Count == 0 && AIVision.HalfExtentsWrites == 0,
                "RW7-4 CapturePeerBaseLive returns null safely when called outside AIAgent scope");

            // 2) Exception injection inside Enter(peer) + per-record exception + reporter-side visible ground filtering
            Reset();
            AIPlayerSpikeMod.Joined.Add(claude.Id);
            AIPlayerSpikeMod.Joined.Add(gpt.Id);
            AIPlayerSpikeMod.Joined.Add(gemini.Id);
            AIPlayerSpikeMod.Joined.Add(grok.Id);

            var baseMe = new WayMemoryTests.Me { ToolV = 3 };

            // claude throws inside AITravel.LoadedFor while Enter(claude) is active
            var claudeMem = new AIWayMemory();
            claudeMem.Note(WayPlace.Tile(5, 1), WayReason.NoPath, "", WayRing.Of(baseMe, new[] { (5, 1) }, claudeMem.P.DestRing, false), 1, "NoPath", 0f, 1000);
            AIWayLayer.Memory.Mems[claude.Id] = claudeMem;
            AITravel.ThrowLoadedForAgent.Add(claude.Id);

            // grok throws inside MapCell during CaptureBaseLive (per-record error list)
            var grokMem = new AIWayMemory();
            grokMem.Note(WayPlace.Tile(6, 2), WayReason.NoPath, "", WayRing.Of(baseMe, new[] { (6, 2) }, grokMem.P.DestRing, false), 1, "NoPath", 0f, 1000);
            AIWayLayer.Memory.Mems[grok.Id] = grokMem;
            AIWayLayer.Memory.ThrowMapCellAgents.Add(grok.Id);

            // gpt has in-base NoPath + 3 in-base FarmGm (visible changed, visible same, out-of-view changed) + in-base NoStand
            var gptMem = new AIWayMemory();
            var gptNp = gptMem.Note(WayPlace.Tile(8, -2), WayReason.NoPath, "", WayRing.Of(baseMe, new[] { (8, -2) }, gptMem.P.DestRing, false), 1, "NoPath", 0f, 1000);
            gptMem.NoteFarmGroundMismatch(baseMe, 12, 0, "HeartBerrySeed#v0", 10, 7, "CrystalGround", "Dirt");
            gptMem.NoteFarmGroundMismatch(baseMe, 13, 0, "HeartBerrySeed#v0", 10, 7, "CrystalGround", "Dirt");
            gptMem.NoteFarmGroundMismatch(baseMe, 102, 0, "GlowTulipSeed", 11, 7, "CrystalGround", "Dirt");
            gptMem.NoteFarmTile(baseMe, 9, -1, WayReason.NoStand, "plant", 255, "옆에 설 칸 없음", "막힘", WayRing.Of(baseMe, new[] { (9, -1) }, 1, false));
            AIWayLayer.Memory.Mems[gpt.Id] = gptMem;

            int gptVer0 = gptMem.Ver;
            int gptHigh0 = gptMem.ToolHigh;
            bool gptDirty0 = gptMem.Dirty;
            int gptLive0 = gptMem.Live.Count;

            // Reporter gemini stands at (10, 0) with half extents (8, 8):
            // (12, 0) is visible and changed 7 -> 12 (excluded);
            // (13, 0) is visible and unchanged 7 -> 7 (kept);
            // (102, 0) is in base 1, outside reporter view, changed 7 -> 12 (kept because GroundAtNow returns -1).
            AIFarm.CurrentGrounds[(12, 0)] = 12;
            AIFarm.CurrentGrounds[(13, 0)] = 7;
            AIFarm.CurrentGrounds[(102, 0)] = 12;

            PeerBaseLivePayload payload;
            AIAgent curAfter, scopeAfter;
            using (AIAgent.Enter(gemini))
            {
                payload = AIReportGather.Capture(new ReportFacts
                {
                    O = new AIObservation { pos = new float3(10.2f, 0f, 0.3f) },
                    SharedBases = bases,
                    NowT = 10f
                });
                curAfter = AIAgent.Cur;
                scopeAfter = AIAgent.InScope;
            }

            bool logsInReporterScope = AIPlayerSpikeMod.ErrorLogs.Count == 2
                && AIPlayerSpikeMod.ErrorLogs[0].msg.Contains("(claude)")
                && AIPlayerSpikeMod.ErrorLogs[0].cur == gemini && AIPlayerSpikeMod.ErrorLogs[0].inScope == gemini
                && AIPlayerSpikeMod.ErrorLogs[1].msg.Contains("(grok)")
                && AIPlayerSpikeMod.ErrorLogs[1].cur == gemini && AIPlayerSpikeMod.ErrorLogs[1].inScope == gemini;

            bool groundCallsOk = AIFarm.GroundCalls.Count == 3
                && AIFarm.GroundCalls.TrueForAll(c =>
                    c.scope == gemini
                    && c.body == (10, 0)
                    && c.half.HasValue && c.half.Value.x == 8f && c.half.Value.y == 8f);

            bool gptUnmutated = gptMem.Ver == gptVer0 && gptMem.ToolHigh == gptHigh0
                && gptMem.Dirty == gptDirty0 && gptMem.Live.Count == gptLive0
                && gptMem.Asks == 0 && gptMem.Checks == 0;

            bool payloadOk = payload != null
                && payload.ActiveBase == 0
                && payload.Peers.Count == 1
                && payload.Peers.TryGetValue("gpt", out var gptLive)
                && gptLive.NoPath.Count == 1 && gptLive.NoPath[0] == (gptNp.Id, 8, -2)
                && gptLive.FarmGm.Count == 2
                && !gptLive.FarmGm.Exists(g => g.x == 12 && g.y == 0)
                && gptLive.FarmGm.Exists(g => g.x == 13 && g.y == 0 && g.seed == "HeartBerrySeed" && g.baseIdx == 0)
                && gptLive.FarmGm.Exists(g => g.x == 102 && g.y == 0 && g.seed == "GlowTulipSeed" && g.baseIdx == 1)
                && gptLive.FarmNs.Count == 1 && gptLive.FarmNs[0] == (9, -1, 0);

            Program.Check(curAfter == gemini && scopeAfter == gemini && AIAgent.InScope == null
                && logsInReporterScope && groundCallsOk && gptUnmutated && AIVision.HalfExtentsWrites == 0 && payloadOk,
                $"RW7-5 CapturePeerBaseLive restores Cur/InScope on peer exceptions, logs & filters visible changed ground in reporter scope with PeekHalfExtents, and keeps vision cache & peer memory unmutated (logs={AIPlayerSpikeMod.ErrorLogs.Count}, grounds={AIFarm.GroundCalls.Count})");

            // 3) Multi-base activeBase via AIFarmScope.Choose (outside both bases, closer to outpost 1)
            PeerBaseLivePayload outpostPayload;
            using (AIAgent.Enter(gemini))
            {
                outpostPayload = AIReportGather.Capture(new ReportFacts
                {
                    O = new AIObservation { pos = new float3(70f, 0f, 0f) },
                    SharedBases = bases,
                    NowT = 10f
                });
            }
            Program.Check(outpostPayload != null && outpostPayload.ActiveBase == 1,
                $"RW7-6 CapturePeerBaseLive resolves nearest outpost activeBase via AIFarmScope.Choose (activeBase={outpostPayload?.ActiveBase})");
        }
    }
}
