// AIReportWorld — pure DTOs, world/places/experience/memory/avoid/host/visible_players report renderers and body.world_facts serializer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public sealed class SmeltEventFacts
{
    public string AlertText = "";
    public string OverlapText = "";
    public string DeferredText = "";
    public bool HasAlert => !string.IsNullOrEmpty(AlertText);
    public bool HasOverlap => !string.IsNullOrEmpty(OverlapText);
    public bool HasDeferred => !string.IsNullOrEmpty(DeferredText);
}

public sealed class SmeltCanDoRowFact
{
    public string Output = "";
    public string UnsupportedWhy;
    public SmeltRecipe Recipe;
    public int Bag, Chests, InputRoom;
    public string ChestWord = "", Unseen = "";
    public float LeftNow = -1f;
}

public sealed class SmeltCanDoStationFact
{
    public string Key = "";
    public List<SmeltCanDoRowFact> Rows = new List<SmeltCanDoRowFact>();
}

public sealed class SmeltStationFact
{
    public string Key = "";
    public string StationId = "";
    public int X, Y;
    public bool InTop6, HasView, FromLoadOnly;
    public SmeltView View;
    public SmeltRecipe Recipe;
    public SmeltLoad Load;
    public long NowUnix;
    public string PendingItem = "";
    public int Pending;
    public string OutItem = "";
    public int OutNow;
    public int LeftSeconds = -1;
    public bool DoneEst;
    public bool Stalled;
}

public sealed class SmeltStateFacts
{
    public List<SmeltCanDoStationFact> CanDo = new List<SmeltCanDoStationFact>();
    public List<SmeltStationFact> Stations = new List<SmeltStationFact>();
}

public sealed class BagFoodFact
{
    public string Id = "";
    public int Count;
    public int Hunger;
}

public sealed class VisibleFoodSourceFact
{
    public string How = "";
    public float X, Z, Dist;
}

public sealed class DroppedFoodFact
{
    public string Id = "";
    public int Amount;
    public float Dist;
    public int Hunger;
}

public sealed class LearnedFoodFact
{
    public string Source = "";
    public string Item = "";
}

public sealed class FoodFacts
{
    public int Hunger = -1;
    public List<BagFoodFact> Bag = new List<BagFoodFact>();
    public List<VisibleFoodSourceFact> Visible = new List<VisibleFoodSourceFact>();
    public List<DroppedFoodFact> Dropped = new List<DroppedFoodFact>();
    public List<LearnedFoodFact> Learned = new List<LearnedFoodFact>();
    public bool VisibleFailed, LearnedFailed;
}

public sealed class CookInViewPotFact
{
    public int X, Y;
    public int OutN;
    public bool Empty;
    public PotUseKind UseKind;
    public bool OutputMine;
    public string Line = "";
}

public sealed class CookMemPotFact
{
    public int X, Y;
    public long SeenUnix;
    public string AgoText = "";
    public string Last = "";
    public string Avoid = "";
    public int OutN;
    public bool Busy;
}

public sealed class CookPairEval
{
    public bool Better;
    public int CookedHunger, RawA, RawB;
    public string Text = "";
    public string Why = "";
}

public sealed class CookFacts
{
    public List<(string Id, int Count)> Ingredients = new List<(string, int)>();
    public List<CookInViewPotFact> InViewPots = new List<CookInViewPotFact>();
    public List<CookMemPotFact> MemPots = new List<CookMemPotFact>();
    public string BestText = "";
    public string BestWhy = "";
    public bool CanCook;
    public bool HasOutput;
}

public sealed class CanDoCraftGroupFact
{
    public string Where = "";
    public List<string> Items = new List<string>();
}

public sealed class CanDoPlaceFact
{
    public string Item = "";
    public int Count;
}

public sealed class CanDoCoreFacts
{
    public List<string> Gather = new List<string>();
    public List<CanDoCraftGroupFact> CraftGroups = new List<CanDoCraftGroupFact>();
    public int CraftMore;
    public List<CanDoPlaceFact> Place = new List<CanDoPlaceFact>();
    public int PlaceMore;
    public List<string> StationsInView = new List<string>();
    public bool CanStore;
    public bool CanHome;
    public bool CanCook;
}

public sealed class PlaceOutpostFact
{
    public string Id = "";
    public string By = "";
    public int X, Y;
}

public sealed class PlacePotFact
{
    public string Id = "";
    public int X, Y;
    public bool InMain;
    public string Avoid = "";
    public long SeenUnix;
}

public sealed class PlaceStationFact
{
    public string Id = "";
    public int X, Y;
    public bool InMain;
    public long SeenUnix;
}

public sealed class PlaceOreFact
{
    public string Ore = "";
    public int X, Y;
    public long SeenUnix;
}

public sealed class PlaceWaterFact
{
    public int X, Y;
}

public sealed class PlacesFacts
{
    public float MeX, MeZ;
    public string BaseText = "";
    public int BaseX, BaseY;
    public bool EdgePlanActive;
    public bool StandMain = true;
    public int StandX, StandY;
    public List<PlaceOutpostFact> Outposts = new List<PlaceOutpostFact>();
    public int FarmCount;
    public float FarmMinDist;
    public List<PlacePotFact> Pots = new List<PlacePotFact>();
    public List<PlaceLine> ChestLines = new List<PlaceLine>();
    public List<PlaceStationFact> Stations = new List<PlaceStationFact>();
    public List<PlaceOreFact> Ores = new List<PlaceOreFact>();
    public List<PlaceWaterFact> Waters = new List<PlaceWaterFact>();
}

public sealed class MemoryFacts
{
    public int Seen, Visited, Ores, Stations;
    public int CopperOres, TinOres;
}

public sealed class VisiblePlayerFact
{
    public string Name = "";
    public bool IsAi;
    public int Distance;
    public string Direction = "";
    public int Health, MaxHealth;
    public string Doing = "";
}

public sealed class FarmTileFailFact
{
    public int X, Y;
    public WayReason Reason;
    public string Act = "";
    public string SeedId = "";
    public string GroundName = "";
    public int Count;
    public long LastUnix;
    public bool InCurrentWhere;
}

public sealed class FarmFacts
{
    public int Plots;
    public int InView;
    public int Empty;
    public int EmptyAll = -1;
    public int Growing;
    public int Dry;
    public int Ripe;
    public int NextRipeSeconds = -1;
    public List<(string Id, int Count)> Seeds = new List<(string, int)>();
    public int SeedsInChests;
    public string Hoe = "None";
    public string WaterCanName = "None";
    public int Water;
    public int WaterMax;
    public int WaterKnown;
    public bool CanFarm;
    public string PlanText = "";
    public List<FarmTileFailFact> TileFails = new List<FarmTileFailFact>();
}

public sealed class ReportWorldFacts
{
    public long Unix;
    public string FindAlert = "";
    public string BaseBoundary;
    public int HostDistance;
    public IReadOnlyList<AvoidZone> AvoidZones = new List<AvoidZone>();
    public PlacesFacts Places = new PlacesFacts();
    public MemoryFacts Memory = new MemoryFacts();
    public ExpReportFacts Experience;
    public List<VisiblePlayerFact> VisiblePlayers = new List<VisiblePlayerFact>();
    public SmeltEventFacts SmeltEvents = new SmeltEventFacts();
    public SmeltStateFacts Smelt = new SmeltStateFacts();
    public FoodFacts Food = new FoodFacts();
    public CookFacts Cook = new CookFacts();
    public FarmFacts Farm = new FarmFacts();
    public CanDoCoreFacts CanDo = new CanDoCoreFacts();
}

public static class AIReportWorld
{
    public const int SideV = 3;

    public static bool FarmHasWork(FarmFacts f) => f != null && f.CanFarm;

    public static string HungerMeaning(int h) =>
        h < 0 ? "알 수 없음" : h < 25 ? "불이익 구간(최대 체력·공격력 감소 중)" : h >= 75 ? "배부름" : "보통(효과 없음)";

    // Builds one station's structured smelting state matching AISmeltRules.StateText branches.
    public static SmeltStationFact MakeStationFact(string key, string stationId, int x, int y, SmeltView v, SmeltRecipe r, SmeltLoad load, long nowUnix, bool inTop6)
    {
        var f = new SmeltStationFact
        {
            Key = key ?? "",
            StationId = stationId ?? "",
            X = x,
            Y = y,
            InTop6 = inTop6,
            HasView = v != null,
            View = v,
            Recipe = r,
            Load = load,
            NowUnix = nowUnix,
        };
        if (v == null) return f;

        int pendingObs = r != null && v.InputItem == r.Input ? AISmeltRules.Pending(v.InputN, r.PerOutput) : 0;
        int outN = AISmeltRules.OutputNow(v, r, nowUnix);
        int finishedSince = Math.Max(0, outN - v.OutputN);
        int pending = Math.Max(0, pendingObs - finishedSince);
        f.OutNow = outN;
        f.OutItem = outN > 0 ? (v.OutputN > 0 ? (v.OutputItem ?? "") : (r?.Output ?? "")) : "";

        if (r == null || v.InputItem != r.Input || pendingObs == 0)
        {
            f.Pending = 0;
            f.PendingItem = "";
            f.OutNow = v.OutputN;
            f.OutItem = v.OutputN > 0 ? (v.OutputItem ?? "") : "";
            f.DoneEst = false;
            f.Stalled = false;
            f.LeftSeconds = -1;
            return f;
        }

        if (AISmeltRules.OutputBlockedWhy(v, r) != null || (!v.Visible && outN >= AISmeltRules.OutputCap && pending > 0))
        {
            f.Pending = pending;
            f.PendingItem = r.Output ?? "";
            f.DoneEst = false;
            f.Stalled = true;
            f.LeftSeconds = -1;
            return f;
        }

        if (v.Visible && v.TimerLeft < 0f)
        {
            f.Pending = pendingObs;
            f.PendingItem = r.Output ?? "";
            f.OutNow = v.OutputN;
            f.OutItem = v.OutputN > 0 ? (v.OutputItem ?? "") : "";
            f.DoneEst = false;
            f.Stalled = true;
            f.LeftSeconds = -1;
            return f;
        }

        float left = AISmeltRules.RemainingNow(v, r, nowUnix);
        f.Pending = pending;
        f.PendingItem = pending > 0 ? (r.Output ?? "") : "";
        if (left <= 0f)
        {
            f.DoneEst = true;
            f.Stalled = false;
            f.LeftSeconds = 0;
        }
        else
        {
            f.DoneEst = false;
            f.Stalled = false;
            f.LeftSeconds = (int)Math.Round(left, MidpointRounding.AwayFromZero);
        }
        return f;
    }

    // Evaluates main-slot cookability and full-bag best cooking pair from pre-scanned ingredient counts.
    public static void SelectCookPairs(
        IList<(string id, int count)> fullBag,
        IList<(string id, int count)> mainSlots,
        Func<string, string, int, CookPairEval> predict,
        int maxPairs,
        out bool hasValidMainPair,
        out CookPairEval best)
    {
        hasValidMainPair = false;
        best = null;
        if (predict == null) return;

        if (mainSlots != null)
        {
            for (int i = 0; i < mainSlots.Count && !hasValidMainPair; i++)
            {
                for (int j = i; j < mainSlots.Count; j++)
                {
                    if ((i != j || mainSlots[i].count >= 2) && predict(mainSlots[i].id, mainSlots[j].id, 1) != null)
                    {
                        hasValidMainPair = true;
                        break;
                    }
                }
            }
        }

        if (fullBag == null) return;
        for (int i = 0; i < fullBag.Count; i++)
        {
            for (int j = i; j < fullBag.Count; j++)
            {
                int n = i == j ? fullBag[i].count / 2 : Math.Min(fullBag[i].count, fullBag[j].count);
                if (n <= 0) continue;
                int capN = maxPairs > 0 ? Math.Min(n, maxPairs) : n;
                var p = predict(fullBag[i].id, fullBag[j].id, capN);
                if (p == null || !p.Better) continue;
                if (best == null
                    || (p.CookedHunger - p.RawA - p.RawB) > (best.CookedHunger - best.RawA - best.RawB)
                    || ((p.CookedHunger - p.RawA - p.RawB) == (best.CookedHunger - best.RawA - best.RawB) && p.CookedHunger > best.CookedHunger))
                {
                    best = p;
                }
            }
        }
    }

    // Returns true when cooking may draw from another player's pot output (hungry below eatBelow or no bag food).
    public static bool IsHungryForCook(int cookHunger, int eatBelow, int bagFoodCount) =>
        (cookHunger >= 0 && cookHunger < eatBelow) || bagFoodCount == 0;

    // Evaluates CanCook and HasOutput from in-view pots, remembered pots, hunger status, and main-slot pair presence.
    public static void EvaluateCookPots(
        IList<CookInViewPotFact> inView,
        IList<CookMemPotFact> memPots,
        bool hungry,
        bool hasValidMainPair,
        out bool canCook,
        out bool hasOutput)
    {
        canCook = hasValidMainPair;
        hasOutput = false;
        var inViewTiles = new HashSet<(int, int)>();

        if (inView != null)
        {
            foreach (var pot in inView)
            {
                if (pot == null) continue;
                inViewTiles.Add((pot.X, pot.Y));
                if (pot.OutN > 0) hasOutput = true;
                if (!canCook && (pot.UseKind == PotUseKind.Mine && (pot.OutN > 0 || !pot.Empty)
                    || pot.UseKind == PotUseKind.Use && pot.OutN > 0 && (pot.OutputMine || hungry)))
                {
                    canCook = true;
                }
            }
        }

        if (memPots != null)
        {
            foreach (var m in memPots)
            {
                if (m == null) continue;
                if (!canCook && string.IsNullOrEmpty(m.Avoid) && (m.OutN > 0 || m.Busy)) canCook = true;
                if (!hasOutput && !inViewTiles.Contains((m.X, m.Y)) && m.OutN > 0) hasOutput = true;
            }
        }
    }

    public static string SmeltAlertField(ReportWorldFacts w, Func<string, string> esc)
    {
        string text = w?.SmeltEvents?.AlertText;
        return string.IsNullOrEmpty(text) ? "" : $"\"smelt_alert\":\"{E(esc, text)}\",";
    }

    public static string SmeltOverlapField(ReportWorldFacts w, Func<string, string> esc)
    {
        string text = w?.SmeltEvents?.OverlapText;
        return string.IsNullOrEmpty(text) ? "" : $"\"smelt_overlap\":\"{E(esc, text)}\",";
    }

    public static string SmeltDeferredField(ReportWorldFacts w, Func<string, string> esc)
    {
        string text = w?.SmeltEvents?.DeferredText;
        return string.IsNullOrEmpty(text) ? "" : $"\"smelt_deferred\":\"{E(esc, text)}\",";
    }

    public static string FindAlertField(ReportWorldFacts w, Func<string, string> esc)
    {
        string text = w?.FindAlert;
        return string.IsNullOrEmpty(text) ? "" : $"\"find_alert\":\"{E(esc, text)}\",";
    }

    public static string BaseBoundaryField(ReportWorldFacts w, Func<string, string> esc)
    {
        string text = w?.BaseBoundary;
        return text == null ? "" : $"\"base_boundary\":\"{E(esc, text)}\",";
    }

    public static string AvoidField(ReportWorldFacts w, Func<string, string> esc)
        => $"\"avoid\":{AIAvoidList.ReportJson(w?.AvoidZones, w?.Unix ?? 0, s => E(esc, s))},";

    // Single source of truth shared between AIMemory.Summary() and the report's memory field.
    public static string MemorySummaryText(int seen, int visited, int ores, int stations)
        => $"본 구역 {seen}칸(4x4), 서 본 구역 {visited}칸, 기억한 광석 {ores}곳, 기억한 제작대 {stations}곳";

    public static string MemoryText(MemoryFacts m)
    {
        var f = m ?? new MemoryFacts();
        return $"{MemorySummaryText(f.Seen, f.Visited, f.Ores, f.Stations)}, 기억한 구리 {f.CopperOres}곳, 주석 {f.TinOres}곳";
    }

    public static string MemoryField(ReportWorldFacts w, Func<string, string> esc)
        => $"\"memory\":\"{E(esc, MemoryText(w?.Memory))}\",";

    public static string HostField(ReportWorldFacts w)
        => $"\"host\":{{\"in_world\":true,\"distance\":{(w?.HostDistance ?? 0)}}},";

    // Renders visible_players using the caller's live teamNames set (null when TeamJson failed).
    public static string VisiblePlayersField(ReportWorldFacts w, ICollection<string> teamNames, Func<string, string> esc)
    {
        var mates = w?.VisiblePlayers;
        if (mates == null || mates.Count == 0) return "\"visible_players\":[],";
        var sb = new StringBuilder("\"visible_players\":[");
        for (int i = 0; i < mates.Count; i++)
        {
            var p = mates[i];
            if (i > 0) sb.Append(',');
            sb.Append($"{{\"name\":\"{E(esc, p.Name)}\",\"role\":\"{(p.IsAi ? "ai_teammate" : "host")}\",\"distance\":{p.Distance},\"direction\":\"{p.Direction}\",\"hp\":\"{p.Health}/{p.MaxHealth}\"");
            if (teamNames == null || !teamNames.Contains(p.Name))
                sb.Append($",\"doing\":\"{E(esc, p.Doing)}\"");
            sb.Append('}');
        }
        sb.Append("],");
        return sb.ToString();
    }

    public static string ExperienceField(ReportWorldFacts w)
        => $"\"experience\":{ExpReport.RenderJson(w?.Experience)},";

    // Builds PlaceLine entries from captured raw place facts using the shared report unix clock.
    public static List<PlaceLine> BuildPlaceLines(PlacesFacts p, long nowUnix)
    {
        var lines = new List<PlaceLine>();
        if (p == null) return lines;
        float D(int x, int y)
        {
            float dx = p.MeX - x, dz = p.MeZ - y;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
        string Ago(long u) => u > 0 ? $", {AIReportStock.Ago(u, nowUnix)}에 봄" : "";

        float baseDist = D(p.BaseX, p.BaseY);
        lines.Add(new PlaceLine
        {
            Group = "fixed",
            Dist = -3,
            Text = $"base 본 기지 {p.BaseText}, {AIFmt.F(baseDist, 0)}칸{(p.EdgePlanActive ? ", 둘레 있음" : "")}{(p.StandMain ? "" : $" — 지금 전초기지 ({p.StandX},{p.StandY}) 안이라 base·where 없는 place는 그 전초기지에 놓음")}",
        });
        if (p.Outposts != null)
        {
            foreach (var ob in p.Outposts)
            {
                if (ob == null) continue;
                float od = D(ob.X, ob.Y);
                lines.Add(new PlaceLine
                {
                    Group = "fixed",
                    Dist = -2.5f + od / 1e6f,
                    Text = $"{ob.Id} 전초기지({(string.IsNullOrEmpty(ob.By) ? "호스트" : ob.By)}가 정함), {AIFmt.F(od, 0)}칸{(!p.StandMain && p.StandX == ob.X && p.StandY == ob.Y ? ", 지금 이 안" : "")}",
                });
            }
        }
        if (p.BaseX != 0 || p.BaseY != 0)
            lines.Add(new PlaceLine { Group = "fixed", Dist = -2, Text = $"core 코어 구역 귀환 지점 (0,0), {AIFmt.F(D(0, 0), 0)}칸" });
        if (p.FarmCount > 0)
            lines.Add(new PlaceLine { Group = "fixed", Dist = -1, Text = $"farm 공용 밭 {p.FarmCount}칸, {AIFmt.F(p.FarmMinDist, 0)}칸" });

        var potTiles = new HashSet<(int, int)>();
        if (p.Pots != null)
        {
            foreach (var pot in p.Pots)
            {
                if (pot == null) continue;
                potTiles.Add((pot.X, pot.Y));
                float d = D(pot.X, pot.Y);
                string pk = AIPlaces.ObjectId("pot", pot.Id, pot.X, pot.Y);
                lines.Add(new PlaceLine
                {
                    Group = "other",
                    Sub = "pot",
                    Key = pk,
                    Dist = d,
                    Text = $"{pk} 요리 솥, {AIFmt.F(d, 0)}칸{(pot.InMain ? ", 기지 안" : "")}{(string.IsNullOrEmpty(pot.Avoid) ? "" : ", " + pot.Avoid)}{Ago(pot.SeenUnix)}",
                });
            }
        }
        if (p.ChestLines != null && p.ChestLines.Count > 0)
            lines.AddRange(p.ChestLines);
        if (p.Stations != null)
        {
            foreach (var st in p.Stations)
            {
                if (st == null || potTiles.Contains((st.X, st.Y))) continue;
                float d = D(st.X, st.Y);
                string sk = AIPlaces.ObjectId("station", st.Id, st.X, st.Y);
                lines.Add(new PlaceLine
                {
                    Group = "other",
                    Sub = "station",
                    Key = sk,
                    Dist = d,
                    Text = $"{sk} 제작대, {AIFmt.F(d, 0)}칸{(st.InMain ? ", 기지 안" : "")}{Ago(st.SeenUnix)}",
                });
            }
        }
        if (p.Ores != null)
        {
            foreach (var ore in p.Ores)
            {
                if (ore == null) continue;
                float d = D(ore.X, ore.Y);
                lines.Add(new PlaceLine
                {
                    Group = "ore",
                    Sub = ore.Ore,
                    Dist = d,
                    Text = $"{AIPlaces.ObjectId("ore", ore.Ore, ore.X, ore.Y)} 광석 벽, {AIFmt.F(d, 0)}칸{Ago(ore.SeenUnix)}",
                });
            }
        }
        if (p.Waters != null)
        {
            foreach (var wt in p.Waters)
            {
                if (wt == null) continue;
                float d = D(wt.X, wt.Y);
                lines.Add(new PlaceLine
                {
                    Group = "water",
                    Dist = d,
                    Text = $"water:{wt.X},{wt.Y} 아는 물, {AIFmt.F(d, 0)}칸",
                });
            }
        }
        return lines;
    }

    // Renders "places":[...],"places_more":{...} using the caller's live teamShown set (null when TeamJson failed).
    public static string PlacesFields(ReportWorldFacts w, ICollection<string> teamShown, bool slim, Func<string, string> esc)
    {
        var lines = BuildPlaceLines(w?.Places, w?.Unix ?? 0);
        if (teamShown != null && teamShown.Count > 0)
            lines.RemoveAll(l => (l.Sub == "station" || l.Sub == "chest" && !l.IsChestArea) && !string.IsNullOrEmpty(l.Key) && teamShown.Contains(l.Key));
        var pick = slim ? AIPlaces.Pick(lines, out var more, slim: true) : AIPlaces.Pick(lines, out more);
        var sb = new StringBuilder();
        sb.Append("\"places\":[");
        for (int i = 0; i < pick.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(E(esc, pick[i])).Append('"'); }
        sb.Append("],\"places_more\":{");
        int j = 0;
        foreach (var kv in more) { if (j++ > 0) sb.Append(','); sb.Append($"\"{E(esc, kv.Key)}\":{kv.Value}"); }
        sb.Append('}');
        return sb.ToString();
    }

    public static string SmeltCanDoJson(ReportWorldFacts w, Func<string, string> esc)
    {
        var list = w?.Smelt?.CanDo;
        if (list == null || list.Count == 0) return "{}";
        var parts = new List<string>(list.Count);
        foreach (var st in list)
        {
            if (st == null || st.Rows == null || st.Rows.Count == 0) continue;
            var rows = new List<string>(st.Rows.Count);
            foreach (var r in st.Rows)
            {
                if (r == null) continue;
                string txt = r.UnsupportedWhy != null
                    ? $"{r.Output}: smelt 지원 안 함 — {r.UnsupportedWhy}"
                    : AISmeltRules.RecipeText(r.Recipe, r.Bag, r.Chests, r.ChestWord, r.InputRoom, r.LeftNow, r.Unseen);
                rows.Add($"\"{E(esc, txt)}\"");
            }
            if (rows.Count > 0) parts.Add($"\"{E(esc, st.Key)}\":[{string.Join(",", rows)}]");
        }
        return "{" + string.Join(",", parts) + "}";
    }

    // Renders smelt_stations using the caller's live teamShown set (null when TeamJson failed).
    public static string SmeltStationsJson(ReportWorldFacts w, ICollection<string> teamShown, Func<string, string> esc)
    {
        var stations = w?.Smelt?.Stations;
        if (stations == null || stations.Count == 0) return "[]";
        var lines = new List<string>();
        foreach (var st in stations)
        {
            if (st == null) continue;
            if (st.FromLoadOnly)
            {
                if (st.Load != null)
                    lines.Add($"\"{E(esc, $"{st.Load.Key}: 내가 넣은 기록 {st.Load.Output} {st.Load.Expected}개분 — 시설 기억이 없음")}\"");
                continue;
            }
            if (!st.InTop6) continue;
            if (teamShown != null && teamShown.Contains(st.Key))
            {
                if (st.Load != null) lines.Add($"\"{E(esc, AIShareBoard.SmeltLoadOnly(st.Key, st.Load.Output, st.Load.Expected))}\"");
                continue;
            }
            string text = !st.HasView
                ? $"{st.Key}: 기억한 시설, 칸 상태는 본 적 없음(가서 확인){(st.Load != null ? $", 내가 넣은 기록 {st.Load.Output} {st.Load.Expected}개분" : "")}"
                : AISmeltRules.StateText(st.View, st.Recipe, st.Load, st.NowUnix);
            lines.Add($"\"{E(esc, text)}\"");
        }
        return "[" + string.Join(",", lines) + "]";
    }

    public static string CanDoField(ReportWorldFacts w, bool canRecoverGrave, Func<string, string> esc)
    {
        var c = w?.CanDo ?? new CanDoCoreFacts();
        var gather = c.Gather ?? new List<string>();
        var craftParts = new List<string>();
        if (c.CraftGroups != null)
        {
            foreach (var g in c.CraftGroups)
            {
                if (g == null) continue;
                var items = g.Items ?? new List<string>();
                craftParts.Add($"\"{E(esc, g.Where)}\":[{string.Join(",", items.ConvertAll(x => $"\"{E(esc, x)}\""))}]");
            }
        }
        var placeParts = (c.Place ?? new List<CanDoPlaceFact>()).ConvertAll(p => $"\"{E(esc, $"{p.Item}:{p.Count}")}\"");
        var nearParts = (c.StationsInView ?? new List<string>()).ConvertAll(s => $"\"{E(esc, s)}\"");
        string smeltJson = SmeltCanDoJson(w, esc);

        return $"\"can_do\":{{"
            + $"\"{AIGoalKinds.Of(GoalKind.Gather).WireName}\":[{string.Join(",", gather.ConvertAll(x => $"\"{x}\""))}],"
            + $"\"{AIGoalKinds.Of(GoalKind.Explore).WireName}\":true,"
            + $"\"{AIGoalKinds.Of(GoalKind.Follow).WireName}\":true,"
            + $"\"{AIGoalKinds.Of(GoalKind.Goto).WireName}\":true,"
            + $"\"{AIGoalKinds.Of(GoalKind.Craft).WireName}\":{{{string.Join(",", craftParts)}}},"
            + $"\"craft_more\":{c.CraftMore},"
            + $"\"{AIGoalKinds.Of(GoalKind.Place).WireName}\":[{string.Join(",", placeParts)}],"
            + $"\"place_more\":{c.PlaceMore},"
            + $"\"stations_in_view\":[{string.Join(",", nearParts)}],"
            + $"\"{AIGoalKinds.Of(GoalKind.Store).WireName}\":{(c.CanStore ? "true" : "false")},"
            + $"\"{AIGoalKinds.Of(GoalKind.Home).WireName}\":{(c.CanHome ? "true" : "false")},"
            + $"\"{AIGoalKinds.Of(GoalKind.Farm).WireName}\":{(w?.Farm?.CanFarm == true ? "true" : "false")},"
            + $"\"{AIGoalKinds.Of(GoalKind.Cook).WireName}\":{(c.CanCook ? "true" : "false")},"
            + $"\"{AIGoalKinds.Of(GoalKind.Smelt).WireName}\":{smeltJson},"
            + $"\"{AIGoalKinds.Of(GoalKind.Grave).WireName}\":{(canRecoverGrave ? "true" : "false")}"
            + "},";
    }

    public static string FoodFields(ReportWorldFacts w, Func<string, string> esc)
    {
        var food = w?.Food ?? new FoodFacts();
        string bag = food.Bag == null || food.Bag.Count == 0
            ? "없음"
            : string.Join(", ", food.Bag.ConvertAll(f => $"{f.Id} {f.Count}(하나에 +{f.Hunger})"));
        string nearTxt;
        if (food.VisibleFailed)
        {
            nearTxt = "읽지 못함";
        }
        else
        {
            nearTxt = food.Visible == null || food.Visible.Count == 0
                ? "화면에 없음"
                : string.Join(", ", food.Visible.ConvertAll(s => $"{s.How} ({AIFmt.F(s.X, 0)},{AIFmt.F(s.Z, 0)}) {AIFmt.F(s.Dist, 0)}칸"));
            if (food.Dropped != null)
            {
                foreach (var it in food.Dropped)
                    nearTxt += $", 떨어진 {it.Id} x{it.Amount} {AIFmt.F(it.Dist, 0)}칸(+{it.Hunger})";
            }
        }
        string learned = food.LearnedFailed
            ? "읽지 못함"
            : (food.Learned == null || food.Learned.Count == 0
                ? "없음"
                : string.Join(", ", food.Learned.ConvertAll(l => $"{l.Source} → {l.Item}")));
        return $"\"hunger_note\":\"{E(esc, $"{HungerMeaning(food.Hunger)}.")}\","
            + $"\"food\":\"{E(esc, bag)}\","
            + $"\"food_sources\":\"{E(esc, $"지금 화면: {nearTxt}. 부숴 본 것 중 음식이 나온 것: {learned}")}\"";
    }

    public const int MaxFarmTileFailRows = 24;

    public static string FormatFarmTileFail(FarmTileFailFact item, long nowUnix)
    {
        if (item == null) return "";
        var head = new StringBuilder();
        head.Append('(').Append(item.X).Append(',').Append(item.Y).Append(')');
        if (!string.IsNullOrEmpty(item.Act)) head.Append(' ').Append(AILifeWords.Mode("farm", item.Act));
        if (!string.IsNullOrEmpty(item.SeedId)) head.Append(' ').Append(item.SeedId);
        var meta = new List<string>(3);
        if (!string.IsNullOrEmpty(item.GroundName)) meta.Add(item.GroundName + " 땅");
        meta.Add($"{Math.Max(1, item.Count)}회");
        if (item.LastUnix > 0 && nowUnix > 0) meta.Add(AIReportStock.Ago(item.LastUnix, nowUnix));
        return $"{head} — {WayNotes.Say(item.Reason)}({string.Join(", ", meta)})";
    }

    public static string FormatFarmTileFails(IList<FarmTileFailFact> items, long nowUnix)
    {
        if (items == null || items.Count == 0) return "";
        var ordered = new List<FarmTileFailFact>(items.Count);
        foreach (var it in items) if (it != null) ordered.Add(it);
        if (ordered.Count == 0) return "";
        ordered.Sort((a, b) =>
        {
            if (a.InCurrentWhere != b.InCurrentWhere) return a.InCurrentWhere ? -1 : 1;
            if (a.LastUnix != b.LastUnix) return b.LastUnix.CompareTo(a.LastUnix);
            if (a.Y != b.Y) return a.Y.CompareTo(b.Y);
            if (a.X != b.X) return a.X.CompareTo(b.X);
            return a.Reason.CompareTo(b.Reason);
        });
        int shown = Math.Min(ordered.Count, MaxFarmTileFailRows);
        var parts = new List<string>(shown + 1);
        for (int i = 0; i < shown; i++) parts.Add(FormatFarmTileFail(ordered[i], nowUnix));
        if (ordered.Count > shown)
        {
            var rest = new List<(WayReason reason, string act, string seed, string ground, int n)>();
            for (int i = shown; i < ordered.Count; i++)
            {
                var it = ordered[i];
                int idx = rest.FindIndex(g => g.reason == it.Reason && g.act == (it.Act ?? "") && g.seed == (it.SeedId ?? "") && g.ground == (it.GroundName ?? ""));
                if (idx < 0) rest.Add((it.Reason, it.Act ?? "", it.SeedId ?? "", it.GroundName ?? "", 1));
                else { var g = rest[idx]; rest[idx] = (g.reason, g.act, g.seed, g.ground, g.n + 1); }
            }
            var summary = new List<string>(rest.Count);
            foreach (var g in rest)
            {
                var lbl = new StringBuilder();
                if (!string.IsNullOrEmpty(g.act)) lbl.Append(AILifeWords.Mode("farm", g.act)).Append(' ');
                if (!string.IsNullOrEmpty(g.seed)) lbl.Append(g.seed).Append(' ');
                lbl.Append(WayNotes.Say(g.reason));
                if (!string.IsNullOrEmpty(g.ground)) lbl.Append('(').Append(g.ground).Append(" 땅)");
                lbl.Append(' ').Append(g.n).Append('건');
                summary.Add(lbl.ToString());
            }
            parts.Add($"외 {ordered.Count - shown}건({string.Join(", ", summary)})");
        }
        return string.Join("; ", parts);
    }

    public static string FarmField(ReportWorldFacts w, Func<string, string> esc)
    {
        var f = w?.Farm ?? new FarmFacts();
        string emptyAllPart = f.EmptyAll >= 0 ? $",\"empty_all\":{f.EmptyAll}" : "";
        string seeds = f.Seeds == null || f.Seeds.Count == 0
            ? "없음"
            : string.Join(", ", f.Seeds.ConvertAll(x => $"{x.Id} {x.Count}"));
        string hoe = string.IsNullOrEmpty(f.Hoe) ? "None" : f.Hoe;
        string waterCan = string.IsNullOrEmpty(f.WaterCanName) || f.WaterCanName == "None"
            ? "None"
            : $"{f.WaterCanName} {f.Water}/{f.WaterMax}";
        string planPart = string.IsNullOrEmpty(f.PlanText) ? "" : $",\"plan\":\"{E(esc, f.PlanText)}\"";
        string tileFails = FormatFarmTileFails(f.TileFails, w?.Unix ?? 0);
        string tileFailsPart = string.IsNullOrEmpty(tileFails) ? "" : $",\"tile_fails\":\"{E(esc, tileFails)}\"";
        return $"\"farm\":{{\"plots\":{f.Plots},\"in_view\":{f.InView},\"empty\":{f.Empty}{emptyAllPart},\"growing\":{f.Growing},\"dry\":{f.Dry},\"ripe\":{f.Ripe},\"next_ripe_s\":{f.NextRipeSeconds},"
            + $"\"seeds\":\"{E(esc, seeds)}\",\"seeds_in_chests\":{f.SeedsInChests},\"hoe\":\"{E(esc, hoe)}\",\"water_can\":\"{E(esc, waterCan)}\",\"water_known\":{f.WaterKnown}{planPart}{tileFailsPart}}}";
    }

    public static string CookField(ReportWorldFacts w, Func<string, string> esc)
    {
        var cook = w?.Cook ?? new CookFacts();
        string pots;
        if (cook.InViewPots != null && cook.InViewPots.Count > 0)
        {
            pots = string.Join("; ", cook.InViewPots.ConvertAll(v => v.Line ?? ""));
        }
        else if (cook.MemPots == null || cook.MemPots.Count == 0)
        {
            pots = "없음";
        }
        else
        {
            pots = string.Join("; ", cook.MemPots.ConvertAll(m =>
                $"({m.X},{m.Y}) 화면 밖, {m.AgoText}에 봄: {(string.IsNullOrEmpty(m.Last) ? "상태 모름" : m.Last)}{(string.IsNullOrEmpty(m.Avoid) ? "" : " — " + m.Avoid)}"));
        }
        string ingredients = cook.Ingredients == null || cook.Ingredients.Count == 0
            ? "없음"
            : string.Join(", ", cook.Ingredients.ConvertAll(x => $"{x.Id} {x.Count}"));
        string best = string.IsNullOrEmpty(cook.BestText) ? "없음" : $"{cook.BestText} — {cook.BestWhy}";
        return $"\"cook\":{{\"pots\":\"{E(esc, pots)}\",\"ingredients\":\"{E(esc, ingredients)}\",\"best\":\"{E(esc, best)}\"}}";
    }

    public static string BridgeJson(ReportWorldFacts w, Func<string, string> esc)
    {
        if (w == null) return "{\"v\":0}";
        string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        string B(bool b) => b ? "true" : "false";
        string S(string s) => "\"" + E(esc, s) + "\"";

        var ev = w.SmeltEvents ?? new SmeltEventFacts();
        var sm = w.Smelt ?? new SmeltStateFacts();
        var ck = w.Cook ?? new CookFacts();
        var fd = w.Food ?? new FoodFacts();

        var sb = new StringBuilder();
        sb.Append("{\"v\":").Append(N(SideV));
        sb.Append(",\"smelt\":{\"has_alert\":").Append(B(ev.HasAlert))
          .Append(",\"has_overlap\":").Append(B(ev.HasOverlap))
          .Append(",\"has_deferred\":").Append(B(ev.HasDeferred))
          .Append(",\"stations\":[");
        bool first = true;
        if (sm.Stations != null)
        {
            foreach (var st in sm.Stations)
            {
                if (st == null || !st.HasView || st.FromLoadOnly) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"key\":").Append(S(st.Key))
                  .Append(",\"pending_item\":").Append(S(st.PendingItem))
                  .Append(",\"pending\":").Append(N(st.Pending))
                  .Append(",\"out_item\":").Append(S(st.OutItem))
                  .Append(",\"out_now\":").Append(N(st.OutNow))
                  .Append(",\"left_s\":").Append(N(st.LeftSeconds))
                  .Append(",\"done_est\":").Append(B(st.DoneEst))
                  .Append(",\"stalled\":").Append(B(st.Stalled))
                  .Append('}');
            }
        }
        sb.Append("]}");
        sb.Append(",\"cook\":{\"has_output\":").Append(B(ck.HasOutput)).Append('}');
        sb.Append(",\"food\":{\"hunger\":").Append(N(fd.Hunger)).Append('}');
        sb.Append(",\"farm\":{\"has_work\":").Append(B(FarmHasWork(w.Farm))).Append('}');
        sb.Append(",\"experience\":{\"recent\":[");
        bool firstRec = true;
        var recFacts = w.Experience?.RecentFacts;
        if (recFacts != null)
        {
            foreach (var r in recFacts)
            {
                if (r == null || string.IsNullOrEmpty(r.WireKind) || string.IsNullOrEmpty(r.Item)) continue;
                if (!firstRec) sb.Append(',');
                firstRec = false;
                sb.Append("{\"i\":").Append(N(Math.Max(0, r.Index)))
                  .Append(",\"kind\":").Append(S(r.WireKind))
                  .Append(",\"item\":").Append(S(r.Item))
                  .Append(",\"count\":").Append(N(Math.Max(0, r.Count)))
                  .Append(",\"ago_s\":").Append(N(Math.Max(-1, r.AgoSeconds)))
                  .Append(",\"done\":").Append(B(r.Done))
                  .Append('}');
            }
        }
        sb.Append("]}}");
        return sb.ToString();
    }

    static string E(Func<string, string> esc, string s) => esc == null ? (s ?? "") : esc(s ?? "");
}
