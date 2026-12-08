// AIVitals.Facts — read-only report snapshot builder for HP, fights, downs, losses and grave asks (Core/AIReportVitals).
// Reads only pre-captured ReportFacts values, ECS health/condition components, and AIVitals.State; never calls AIExperience or DownLogFor.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AIVitals
{
    internal static void TrackHp(int hp, float now) => AIReportVitals.TrackHp(ref S._hpSeen, ref S._hpSince, hp, now);

    public static List<DownEntry> RecentDownEntries(int n)
    {
        try
        {
            var log = DownLogFor(AIPlayerSpikeMod.WorldId);
            if (log != null) return log.RecentEntries(n);
        }
        catch { }
        return new List<DownEntry>();
    }

    internal static ReportVitalsFacts VitalsFactsGather(World server, Entity player, ReportFacts f)
    {
        var o = f.O;
        int2 tile = AIBody.TileOf(o.pos);
        var em = server.EntityManager;
        var hp = new HpFact
        {
            Hp = o.health,
            MaxHp = o.maxHealth,
            TileX = tile.x,
            TileY = tile.y,
        };
        if (em.HasComponent<HealthRegenerationCD>(player))
        {
            var r = em.GetComponentData<HealthRegenerationCD>(player);
            hp.HasRegenCd = true;
            hp.RegenDelaySec = r.HealDelayAfterLeavingCombat;
            hp.RegenPctPer5Sec = r.NormalizedHealthIncreasePerFiveSeconds * 100f;
        }
        try
        {
            var run = new List<(string, int, float)>();
            foreach (var c in AIItems.RunningConditions(server, player)) run.Add((c.id.ToString(), c.value, c.left));
            float steady = StepHealRule.SteadyRegenPerSecond(
                EntityUtility.GetConditionEffectValue(ConditionEffect.HealOverTime, player, server),
                EntityUtility.GetConditionEffectValue(ConditionEffect.HealOverTimePercentage, player, server),
                run,
                o.maxHealth,
                EntityUtility.GetConditionValue(ConditionID.IncreasedHealthRegenEffectiveness, player, server),
                EntityUtility.GetConditionValue(ConditionID.Poisoned, player, server) > 0 && EntityUtility.GetConditionValue(ConditionID.ImmuneToPoison, player, server) == 0);
            hp.SteadyRegenPerSec = steady;
            hp.SteadyRegenApplies = steady >= StepHealRule.SteadyRegenSayFrom;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("hp note: the steady regeneration failed", e); }

        foreach (var h in AIItems.HealingInInventory(server, player))
            hp.BagHeals.Add(new BagHealFood { ItemId = h.id.ToString(), Count = h.count, HealInfo = h.info });

        hp.StillSeconds = AIReportVitals.StillSeconds(S._hpSeen, S._hpSince, o.health, f.NowT, out bool hasHpSample);
        hp.HasHpSample = hasHpSample;

        var v = new ReportVitalsFacts
        {
            Unix = f.Unix,
            NowT = f.NowT,
            FightsNowT = f.FightsNowT,
            Slim = f.Slim,
            Hp = hp,
            CanRecoverGrave = f.CanRecoverGrave,
        };

        if (f.FightTally != null)
            foreach (var kv in f.FightTally) v.FightTally[kv.Key] = (kv.Value.fights, kv.Value.downs);

        var slicedFights = AIFightLog.Slice(f.FightRecords, f.FightsNowT, f.Slim, out int fightsMore);
        v.FightsMore = fightsMore;
        foreach (var rec in slicedFights)
        {
            string topEnemy = "";
            if (rec.Enemies != null)
                foreach (var kv in rec.Enemies) { topEnemy = kv.Key; break; }
            v.Fights.Add(new FightFact
            {
                Unix = rec.Unix,
                At = rec.At,
                Secs = rec.Secs,
                AgoSeconds = (int)(f.FightsNowT - rec.At),
                TopEnemy = topEnemy,
                Enemies = rec.Enemies != null ? new Dictionary<string, int>(rec.Enemies) : new Dictionary<string, int>(),
                Fell = rec.Fell != null ? new Dictionary<string, int>(rec.Fell) : new Dictionary<string, int>(),
                Downs = rec.Downs,
                Damage = rec.Damage,
                EndHp = rec.EndHp,
                MaxHp = rec.MaxHp,
                Raw = rec,
            });
        }
        if (v.Fights.Count > 0) v.LastFightMyDowns = v.Fights[v.Fights.Count - 1].Downs;

        int downsMore = 0;
        var downEntries = f.DownEntries ?? new List<DownEntry>();
        var keptDowns = f.Slim ? AIReportSlim.Downs(downEntries, f.Now, out downsMore) : downEntries;
        v.DownsMore = downsMore;
        foreach (var d in keptDowns)
        {
            if (d == null) continue;
            v.Downs.Add(new DownFact
            {
                Unix = d.Unix,
                WallText = d.WallText ?? "",
                HasWall = d.HasWall,
                WallTime = d.WallTime,
                HasSpot = d.HasSpot,
                X = d.X,
                Z = d.Z,
                Killer = d.Killer ?? "",
                Enemies = d.Enemies != null ? new List<string>(d.Enemies) : new List<string>(),
                ReportLine = d.ReportLine ?? "",
            });
        }

        foreach (var l in S.Losses)
        {
            v.Losses.Add(new DownLossFact
            {
                Down = l.Down,
                AgoSeconds = (int)(f.NowT - l.At),
                FellX = l.X,
                FellZ = l.Z,
                ItemsCount = l.Items?.Count ?? 0,
                GraveFound = l.GraveFound,
                GraveGone = l.Gone,
                GraveState = !l.GraveFound ? "" : (l.Gone ? "없어짐(그 자리에서 더는 보이지 않음)" : "남아 있음(마지막으로 본 때 기준)"),
                GraveX = l.GraveX,
                GraveZ = l.GraveZ,
                RecoverDowns = l.GraveFound && !l.Gone ? AIDownLossRules.RecoverSum(S.Losses, l.GraveX, l.GraveZ) : 0,
                HasGroundLeft = AIDownLossRules.GroundLeft(l),
                GroundNearTile = l.MissingFullNear ?? "",
                Raw = l,
            });
        }

        foreach (var a in S.Asks)
        {
            if (!a.Open) continue;
            v.OpenRequests.Add(new GraveAskFact
            {
                GraveTile = AIPlaces.TileId(a.X, a.Z),
                Said = a.Said ?? "",
                Reply = a.Reply ?? "",
                AskedUnix = a.Unix,
                SaidUnix = a.SaidUnix,
                ReplyUnix = a.ReplyUnix,
                Times = a.Times,
                Downs = a.Downs,
                Heard = a.Heard,
                Raw = a,
            });
        }

        return v;
    }
}
