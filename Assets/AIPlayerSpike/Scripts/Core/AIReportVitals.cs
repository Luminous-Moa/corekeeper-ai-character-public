// AIReportVitals — pure DTOs, HP stillness tracking, report renderers and body.vitals_facts v1 serializer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public sealed class BagHealFood
{
    public string ItemId = "";
    public int Count;
    public string HealInfo = "";
}

public sealed class HpFact
{
    public int Hp, MaxHp, TileX, TileY;
    public bool HasRegenCd;
    public float RegenDelaySec;
    public float RegenPctPer5Sec;
    public float SteadyRegenPerSec;
    public bool SteadyRegenApplies;
    public bool HasHpSample;
    public float StillSeconds;
    public List<BagHealFood> BagHeals = new List<BagHealFood>();
}

public sealed class FightFact
{
    public long Unix;
    public float At, Secs;
    public int AgoSeconds;
    public string TopEnemy = "";
    public Dictionary<string, int> Enemies = new Dictionary<string, int>();
    public Dictionary<string, int> Fell = new Dictionary<string, int>();
    public int Downs, Damage, EndHp, MaxHp;
    public FightRecord Raw;
}

public sealed class DownFact
{
    public long Unix;
    public string WallText = "";
    public bool HasWall;
    public DateTime WallTime;
    public bool HasSpot;
    public double X, Z;
    public string Killer = "";
    public List<string> Enemies = new List<string>();
    public string ReportLine = "";
}

public sealed class DownLossFact
{
    public int Down, AgoSeconds, FellX, FellZ;
    public int ItemsCount;
    public bool GraveFound, GraveGone;
    public string GraveState = "";
    public int GraveX, GraveZ, RecoverDowns;
    public bool HasGroundLeft;
    public string GroundNearTile = "";
    public DownLoss Raw;
}

public sealed class GraveAskFact
{
    public string GraveTile = "", Said = "", Reply = "";
    public long AskedUnix, SaidUnix, ReplyUnix;
    public int Times, Downs;
    public bool Heard;
    public GraveAsk Raw;
}

public sealed class ReportVitalsFacts
{
    public long Unix;
    public float NowT, FightsNowT;
    public bool Slim;
    public HpFact Hp = new HpFact();
    public bool CanRecoverGrave;
    public List<FightFact> Fights = new List<FightFact>();
    public int FightsMore, LastFightMyDowns;
    public Dictionary<string, (int Fights, int Downs)> FightTally = new Dictionary<string, (int, int)>();
    public List<DownFact> Downs = new List<DownFact>();
    public int DownsMore;
    public List<DownLossFact> Losses = new List<DownLossFact>();
    public List<GraveAskFact> OpenRequests = new List<GraveAskFact>();
}

public static class AIReportVitals
{
    public const int SideV = 1;

    public static void TrackHp(ref int seen, ref float since, int hp, float now)
    {
        if (hp != seen) { seen = hp; since = now; }
    }

    public static float StillSeconds(int seen, float since, int hp, float now, out bool hasSample)
    {
        hasSample = seen != -1 && seen == hp;
        return hasSample ? Math.Max(0f, now - since) : 0f;
    }

    public static string MeHp(ReportVitalsFacts f)
    {
        var hp = f?.Hp;
        return hp == null ? "0/0" : $"{hp.Hp}/{hp.MaxHp}";
    }

    public static string MeTile(ReportVitalsFacts f)
    {
        var hp = f?.Hp;
        return hp == null ? "0,0" : $"{hp.TileX},{hp.TileY}";
    }

    public static string HpNote(ReportVitalsFacts f)
    {
        var hp = f?.Hp ?? new HpFact();
        string regen;
        if (hp.HasRegenCd)
        {
            regen = hp.RegenPctPer5Sec > 0f
                ? $"싸움에서 벗어나 {hp.RegenDelaySec.ToString("F0", CultureInfo.InvariantCulture)}초 뒤부터 5초마다 최대 체력의 {hp.RegenPctPer5Sec.ToString("F0", CultureInfo.InvariantCulture)}%씩 저절로 참"
                : "가만히 있거나 기지에 있어도 저절로 차지 않음(자연 회복 0)";
        }
        else
        {
            regen = "가만히 있거나 기지에 있어도 저절로 차지 않음(이 캐릭터에는 자연 회복이 없음)";
        }
        if (hp.SteadyRegenApplies)
        {
            regen = $"이 캐릭터 고유의 자연 회복은 없지만, 지금 걸린 상태 효과(장비·근처 아군의 효과 등, 음식·물약의 지속 회복은 빼고)로 1초마다 약 {hp.SteadyRegenPerSec.ToString("0.#", CultureInfo.InvariantCulture)}씩 참(분당 약 {(hp.SteadyRegenPerSec * 60f).ToString("F0", CultureInfo.InvariantCulture)})";
        }
        string bagHeal;
        if (hp.BagHeals == null || hp.BagHeals.Count == 0)
        {
            bagHeal = "없음";
        }
        else
        {
            var parts = new List<string>(hp.BagHeals.Count);
            foreach (var h in hp.BagHeals) parts.Add($"{h.ItemId} {h.Count}({h.HealInfo})");
            bagHeal = string.Join(", ", parts);
        }
        string still = hp.Hp < hp.MaxHp && hp.HasHpSample && hp.StillSeconds >= 60f
            ? $" 지금 체력은 {(hp.StillSeconds / 60f).ToString("F0", CultureInfo.InvariantCulture)}분째 {hp.Hp}에서 그대로."
            : "";
        return $"체력은 {regen}. 가방의 회복 음식: {bagHeal}.{still}";
    }

    public static string RecentFightsField(ReportVitalsFacts f, Func<string, string> esc)
    {
        if (f == null) return "\"recent_fights\":[],";
        var sb = new StringBuilder("\"recent_fights\":[");
        Func<string, (int fights, int downs)> tallyLookup = k =>
            f.FightTally != null && f.FightTally.TryGetValue(k, out var t) ? (t.Fights, t.Downs) : (0, 0);
        if (f.Fights != null)
        {
            for (int i = 0; i < f.Fights.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var ff = f.Fights[i];
                var rec = ff.Raw ?? new FightRecord
                {
                    Unix = ff.Unix,
                    At = ff.At,
                    Secs = ff.Secs,
                    Downs = ff.Downs,
                    Damage = ff.Damage,
                    EndHp = ff.EndHp,
                    MaxHp = ff.MaxHp,
                    Enemies = ff.Enemies ?? new Dictionary<string, int>(),
                    Fell = ff.Fell ?? new Dictionary<string, int>(),
                };
                string line = AIFightLog.Line(rec, f.FightsNowT, tallyLookup);
                sb.Append('"').Append(esc != null ? esc(line) : line).Append('"');
            }
        }
        sb.Append("],");
        if (f.FightsMore > 0) sb.Append("\"recent_fights_more\":").Append(f.FightsMore.ToString(CultureInfo.InvariantCulture)).Append(',');
        return sb.ToString();
    }

    public static string RecentDownsField(ReportVitalsFacts f, Func<string, string> esc)
    {
        if (f == null) return "\"recent_downs\":[],";
        var sb = new StringBuilder("\"recent_downs\":[");
        if (f.Downs != null)
        {
            for (int i = 0; i < f.Downs.Count; i++)
            {
                if (i > 0) sb.Append(',');
                string line = f.Downs[i]?.ReportLine ?? "";
                sb.Append('"').Append(esc != null ? esc(line) : line).Append('"');
            }
        }
        sb.Append("],");
        if (f.DownsMore > 0) sb.Append("\"recent_downs_more\":").Append(f.DownsMore.ToString(CultureInfo.InvariantCulture)).Append(',');
        return sb.ToString();
    }

    public static string LostOnDownJson(ReportVitalsFacts f, Func<string, string> esc)
    {
        if (f == null || f.Losses == null || f.Losses.Count == 0) return "[]";
        var raw = new List<DownLoss>(f.Losses.Count);
        foreach (var l in f.Losses) if (l?.Raw != null) raw.Add(l.Raw);
        return AIDownLossRules.Json(raw, f.NowT, esc ?? (s => s ?? ""));
    }

    public static string OpenRequestsField(ReportVitalsFacts f, Func<string, string> esc)
    {
        if (f == null || f.OpenRequests == null || f.OpenRequests.Count == 0) return "";
        var raw = new List<GraveAsk>(f.OpenRequests.Count);
        foreach (var r in f.OpenRequests) if (r?.Raw != null) raw.Add(r.Raw);
        string j = AIGraveAsk.Json(raw, f.Unix, esc ?? (s => s ?? ""));
        return j == "" ? "" : $"\"open_requests\":{j},";
    }

    public static string BridgeJson(ReportVitalsFacts f, Func<string, string> esc)
    {
        if (f == null) return "{\"v\":0}";
        string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        string L(long n) => n.ToString(CultureInfo.InvariantCulture);
        string B(bool b) => b ? "true" : "false";
        string S(string s) => "\"" + (esc == null ? (s ?? "") : esc(s ?? "")) + "\"";
        string F(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "0" : v.ToString(CultureInfo.InvariantCulture);
        string F1(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "0" : Math.Round(v, 1).ToString(CultureInfo.InvariantCulture);
        string F2(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "0" : Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);

        void AppendMap(StringBuilder dst, Dictionary<string, int> map)
        {
            dst.Append('{');
            if (map != null)
            {
                bool first = true;
                foreach (var kv in map)
                {
                    if (!first) dst.Append(',');
                    first = false;
                    dst.Append(S(kv.Key)).Append(':').Append(N(kv.Value));
                }
            }
            dst.Append('}');
        }

        var hp = f.Hp ?? new HpFact();
        int stillS = hp.HasHpSample ? (int)Math.Max(0f, hp.StillSeconds) : 0;
        var sb = new StringBuilder();
        sb.Append("{\"v\":").Append(N(SideV));
        sb.Append(",\"unix\":").Append(L(f.Unix));
        sb.Append(",\"hp\":{\"now\":").Append(N(hp.Hp))
          .Append(",\"max\":").Append(N(hp.MaxHp))
          .Append(",\"tile\":[").Append(N(hp.TileX)).Append(',').Append(N(hp.TileY)).Append(']')
          .Append(",\"has_regen_cd\":").Append(B(hp.HasRegenCd))
          .Append(",\"regen_delay_s\":").Append(F2(hp.RegenDelaySec))
          .Append(",\"regen_pct_5s\":").Append(F2(hp.RegenPctPer5Sec))
          .Append(",\"steady_regen\":").Append(F2(hp.SteadyRegenApplies ? hp.SteadyRegenPerSec : 0f))
          .Append(",\"still_s\":").Append(N(stillS))
          .Append(",\"heal_foods\":[");
        if (hp.BagHeals != null)
        {
            for (int i = 0; i < hp.BagHeals.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var bh = hp.BagHeals[i];
                sb.Append("{\"id\":").Append(S(bh.ItemId))
                  .Append(",\"n\":").Append(N(bh.Count))
                  .Append(",\"info\":").Append(S(bh.HealInfo)).Append('}');
            }
        }
        sb.Append("]}");
        sb.Append(",\"can_recover_grave\":").Append(B(f.CanRecoverGrave));

        sb.Append(",\"fights\":[");
        if (f.Fights != null)
        {
            for (int i = 0; i < f.Fights.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var ff = f.Fights[i];
                sb.Append("{\"unix\":").Append(L(ff.Unix))
                  .Append(",\"ago_s\":").Append(N(ff.AgoSeconds))
                  .Append(",\"secs\":").Append(F1(ff.Secs))
                  .Append(",\"top_enemy\":").Append(S(ff.TopEnemy))
                  .Append(",\"enemies\":");
                AppendMap(sb, ff.Enemies);
                sb.Append(",\"fell\":");
                AppendMap(sb, ff.Fell);
                sb.Append(",\"downs\":").Append(N(ff.Downs))
                  .Append(",\"damage\":").Append(N(ff.Damage))
                  .Append(",\"end_hp\":").Append(N(ff.EndHp))
                  .Append(",\"max_hp\":").Append(N(ff.MaxHp)).Append('}');
            }
        }
        sb.Append("],\"fights_more\":").Append(N(f.FightsMore))
          .Append(",\"last_fight_downs\":").Append(N(f.LastFightMyDowns));

        sb.Append(",\"downs\":[");
        if (f.Downs != null)
        {
            for (int i = 0; i < f.Downs.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var d = f.Downs[i];
                sb.Append("{\"unix\":").Append(L(d.Unix))
                  .Append(",\"wall\":").Append(S(d.WallText))
                  .Append(",\"spot\":");
                if (d.HasSpot) sb.Append('[').Append(F(d.X)).Append(',').Append(F(d.Z)).Append(']');
                else sb.Append("null");
                sb.Append(",\"killer\":").Append(S(d.Killer))
                  .Append(",\"enemies\":[");
                if (d.Enemies != null)
                {
                    for (int k = 0; k < d.Enemies.Count; k++)
                    {
                        if (k > 0) sb.Append(',');
                        sb.Append(S(d.Enemies[k]));
                    }
                }
                sb.Append("]}");
            }
        }
        sb.Append("],\"downs_more\":").Append(N(f.DownsMore));

        sb.Append(",\"losses\":[");
        if (f.Losses != null)
        {
            for (int i = 0; i < f.Losses.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var l = f.Losses[i];
                sb.Append("{\"down\":").Append(N(l.Down))
                  .Append(",\"ago_s\":").Append(N(l.AgoSeconds))
                  .Append(",\"fell\":[").Append(N(l.FellX)).Append(',').Append(N(l.FellZ)).Append(']')
                  .Append(",\"items_count\":").Append(N(l.ItemsCount))
                  .Append(",\"grave\":{\"found\":").Append(B(l.GraveFound))
                  .Append(",\"gone\":").Append(B(l.GraveGone))
                  .Append(",\"state\":").Append(S(l.GraveState))
                  .Append(",\"at\":");
                if (l.GraveFound) sb.Append('[').Append(N(l.GraveX)).Append(',').Append(N(l.GraveZ)).Append(']');
                else sb.Append("null");
                sb.Append(",\"recover_downs\":").Append(N(l.RecoverDowns)).Append('}')
                  .Append(",\"ground_left\":").Append(B(l.HasGroundLeft))
                  .Append(",\"ground_near\":").Append(S(l.GroundNearTile)).Append('}');
            }
        }
        sb.Append(']');

        sb.Append(",\"open_requests\":[");
        if (f.OpenRequests != null)
        {
            for (int i = 0; i < f.OpenRequests.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var r = f.OpenRequests[i];
                sb.Append("{\"grave\":").Append(S(r.GraveTile))
                  .Append(",\"asked_unix\":").Append(L(r.AskedUnix))
                  .Append(",\"times\":").Append(N(r.Times))
                  .Append(",\"downs\":").Append(N(r.Downs))
                  .Append(",\"heard\":").Append(B(r.Heard)).Append('}');
            }
        }
        sb.Append("]}");
        return sb.ToString();
    }
}
