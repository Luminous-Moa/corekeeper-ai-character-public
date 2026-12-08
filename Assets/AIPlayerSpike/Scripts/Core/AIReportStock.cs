// AIReportStock — value snapshot and pure renderers for chest, base, team, station and inventory report fields
// and the bridge side object body.stock (v2). Unity-free.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public sealed class StockOutpostFact
{
    public string Id = "", By = "";
    public int X, Y;
    public float Dist;
    public bool Standing;
}

public sealed class StockBaseFacts
{
    public string Where = "";
    public int Distance;
    public List<StockOutpostFact> Outposts = new List<StockOutpostFact>();
    public string AreaPart = "";
}

public sealed class StockBagStorable
{
    public string Item = "";
    public int Count;
}

public sealed class StockOutsideLine
{
    public int X, Y, Line;
    public Dictionary<string, int> Items = new Dictionary<string, int>(StringComparer.Ordinal);
}

public sealed class StockStationRow
{
    public string Key = "";
    public string Kind = "";   // "station" | "pot"
    public string Id = "";
    public int X, Y;
    public bool HasTile;
    public bool InView;
}

public sealed class StockChestRow
{
    public string Key = "";
    public string Id = "";
    public int X, Y;
    public string BaseId = "";
    public bool Opened, FromTable, TableLive, TableStale, Reread;
    public int Free, Slots;
    public long OpenedUnix, SeenUnix;
    public float Dist;
    public string RoleTag = "";
    public bool ShownInTeam;
    public ChestWay Way;
    public Dictionary<string, int> Items = new Dictionary<string, int>(StringComparer.Ordinal);
}

public sealed class StockChestAreaLine
{
    public string AreaText = "";
    public int OpenedCount;
    public int FoodChests;
    public List<string> Foods = new List<string>();
}

public sealed class StockChestIdRow
{
    public string Id = "", Desc = "";
}

public sealed class StockBagSlotFact
{
    public int Slot;
    public string Item = "";
    public int Variation;
    public string State;
    public int Count;
}

public sealed class StockInventoryFacts
{
    public List<StockBagSlotFact> BagSlots = new List<StockBagSlotFact>();
    public string Equipment = "";
    public List<StockChestIdRow> ChestIds = new List<StockChestIdRow>();
}

public sealed class StockPlaceChestRow
{
    public string Key = "";
    public bool IsChestArea;
    public float Dist;
    public string Text = "";
}

public sealed class ReportStockFacts
{
    public long AsOfUnixMs;
    public long AsOfUnix;
    public StockBaseFacts Base = new StockBaseFacts();
    public List<StockChestRow> Chests = new List<StockChestRow>();
    public List<StockChestAreaLine> ChestAreaLines;
    public List<StockChestAreaLine> ChestAreaLinesAll;
    public List<StockOutsideLine> OutsideLines = new List<StockOutsideLine>();
    public List<StockStationRow> Stations = new List<StockStationRow>();
    public List<StockPart> Scopes = new List<StockPart>();
    public List<StockBagStorable> BagStorable = new List<StockBagStorable>();
    public List<StockChestIdRow> ChestIds = new List<StockChestIdRow>();
    public StockInventoryFacts Inventory;
    public int FarmSeedsInChests;
    public List<StockPlaceChestRow> PlaceChests = new List<StockPlaceChestRow>();
    public TeamText Team;
    public string PlanShort;
}

public static class AIReportStock
{
    public const int SideV = 2;

    public static string Esc(string s)
    {
        var t = (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
        for (int i = 0; i < t.Length; i++)
            if (t[i] < ' ')
            {
                var c = t.ToCharArray();
                for (int j = i; j < c.Length; j++) if (c[j] < ' ') c[j] = ' ';
                return new string(c);
            }
        return t;
    }

    public static string Ago(long unix, long nowUnix)
    {
        long s = nowUnix - unix;
        return s < 60 ? $"{s}초 전" : s < 3600 ? $"{s / 60}분 전" : $"{s / 3600}시간 전";
    }

    public static string ItemsText(IDictionary<string, int> items, int max = 8)
    {
        if (items == null || items.Count == 0) return "비어 있음";
        var parts = new List<string>(items.Count);
        foreach (var kv in items) parts.Add($"{kv.Key} {kv.Value}");
        return string.Join(", ", parts) + (items.Count > max ? " 외" : "");
    }

    public static string ChestText(StockChestRow c, long nowUnix)
    {
        if (c == null) return "";
        string rolePrefix = string.IsNullOrEmpty(c.RoleTag) ? "" : c.RoleTag + " ";
        string head = $"{rolePrefix}{c.Id} ({c.X},{c.Y}) {c.Dist.ToString("F0", CultureInfo.InvariantCulture)}칸: ";
        if (!c.Opened || c.OpenedUnix == 0) return head + "안을 아직 못 봄";
        string ago = Ago(c.OpenedUnix, nowUnix);
        string when = c.FromTable
            ? AIBaseStock.ContentsWords(ago, c.TableLive, c.TableStale)
            : $"{ago}에 {(c.Reread ? "열지 않고 다시 읽었을 때(근처 레시피 버튼 사용 뒤)" : "열었을 때")}";
        return head + $"{when} 빈 칸 {c.Free}/{c.Slots}, 든 것 {ItemsText(c.Items)}";
    }

    public static List<string> ChestLines(ReportStockFacts f, Func<string, string> esc, bool includeTeamShown = false)
    {
        var lines = new List<string>();
        if (f == null) return lines;
        var areaLines = includeTeamShown ? f.ChestAreaLinesAll : f.ChestAreaLines;
        if (areaLines != null)
        {
            foreach (var a in areaLines)
            {
                if (a == null) continue;
                string food = a.FoodChests > 0 ? $", 마지막으로 열었을 때 음식이 든 상자 {a.FoodChests}개({string.Join(", ", a.Foods)})" : "";
                lines.Add($"\"{esc($"{a.AreaText} — 열어 본 것 {a.OpenedCount}개{food}; 상자별 내용은 그 구역에 가서 봄")}\"");
            }
            return lines;
        }
        foreach (var c in f.Chests)
        {
            if (c == null || (!includeTeamShown && c.ShownInTeam)) continue;
            string line = ChestText(c, f.AsOfUnix) + AIStockWords.ChestNoWayTail(c.Way, f.AsOfUnix);
            lines.Add($"\"{esc(line)}\"");
        }
        return lines;
    }

    public static string ChestsJson(ReportStockFacts f, Func<string, string> esc, bool includeTeamShown = false) =>
        "\"chests\":[" + string.Join(",", ChestLines(f, esc, includeTeamShown)) + "]";

    public static string BaseJson(ReportStockFacts f, Func<string, string> esc)
    {
        var b = f?.Base ?? new StockBaseFacts();
        var outposts = new List<string>();
        if (b.Outposts != null)
        {
            foreach (var ob in b.Outposts)
            {
                if (ob == null) continue;
                string who = string.IsNullOrEmpty(ob.By) ? "호스트" : ob.By;
                string standing = ob.Standing ? ", 지금 이 안" : "";
                outposts.Add($"\"{esc($"{ob.Id} 전초기지({who}가 정함), {ob.Dist.ToString("F0", CultureInfo.InvariantCulture)}칸{standing}")}\"");
            }
        }
        string outPart = outposts.Count > 0 ? $",\"outposts\":[{string.Join(",", outposts)}]" : "";
        return $"\"base\":{{\"where\":\"{esc(b.Where)}\",\"distance\":{b.Distance.ToString(CultureInfo.InvariantCulture)}{outPart}{b.AreaPart ?? ""}}}";
    }

    public static string BagStorableText(IList<StockBagStorable> list)
    {
        if (list == null || list.Count == 0) return "없음";
        var parts = new List<string>(list.Count);
        foreach (var x in list) if (x != null && x.Count > 0) parts.Add($"{x.Item} {x.Count}");
        return parts.Count == 0 ? "없음" : string.Join(", ", parts);
    }

    public static string BagStorableJson(ReportStockFacts f, Func<string, string> esc) =>
        $"\"bag_storable\":\"{esc(BagStorableText(f?.BagStorable))}\"";

    public static string BaseAndChestsFields(ReportStockFacts f, Func<string, string> esc, bool includeTeamShown = false) =>
        $"{BaseJson(f, esc)},{ChestsJson(f, esc, includeTeamShown)},{BagStorableJson(f, esc)}";

    public static string TeamJson(ReportStockFacts f, Func<string, string> esc) =>
        f?.Team == null ? null : AIShareBoard.TeamJson(f.Team, esc);

    public static string ChestIdsJson(IList<StockChestIdRow> rows, Func<string, string> esc)
    {
        if (rows == null || rows.Count == 0) return "[]";
        var parts = new List<string>(rows.Count);
        foreach (var r in rows) if (r != null) parts.Add($"{{\"id\":\"{esc(r.Id)}\",\"desc\":\"{esc(r.Desc)}\"}}");
        return "[" + string.Join(",", parts) + "]";
    }

    public static string InventoryActionsJson(ReportStockFacts f, Func<string, string> esc)
    {
        var inv = f?.Inventory;
        var slots = new List<string>();
        if (inv?.BagSlots != null)
        {
            foreach (var s in inv.BagSlots)
            {
                if (s == null) continue;
                string st = s.State == null ? "" : $"\"state\":\"{esc(s.State)}\",";
                slots.Add($"{{\"slot\":{s.Slot.ToString(CultureInfo.InvariantCulture)},\"item\":\"{esc(s.Item)}\",\"variation\":{s.Variation.ToString(CultureInfo.InvariantCulture)},{st}\"count\":{s.Count.ToString(CultureInfo.InvariantCulture)}}}");
            }
        }
        var chestRows = inv?.ChestIds ?? f?.ChestIds;
        return "{\"bag_slots\":[" + string.Join(",", slots) + "],\"equipment\":\"" + esc(inv?.Equipment ?? "") + "\",\"chest_ids\":" + ChestIdsJson(chestRows, esc) + ",\"operations\":[\"equip\",\"unequip\",\"hold\",\"store\",\"take\",\"drop\",\"give\"]}";
    }

    public static int FarmSeedsCount(ReportStockFacts f) => f?.FarmSeedsInChests ?? 0;

    public static List<PlaceLine> PlacesChestLines(ReportStockFacts f)
    {
        var res = new List<PlaceLine>();
        if (f?.PlaceChests == null) return res;
        foreach (var r in f.PlaceChests)
        {
            if (r == null) continue;
            res.Add(new PlaceLine { Group = "other", Sub = "chest", Key = r.Key, IsChestArea = r.IsChestArea, Dist = r.Dist, Text = r.Text });
        }
        return res;
    }

    public static string BridgeJson(ReportStockFacts f)
    {
        if (f == null) return "{\"v\":2,\"scopes\":{},\"outside_lines\":[],\"stations\":[],\"chests\":[]}";
        var sb = new StringBuilder();
        sb.Append("{\"v\":").Append(SideV.ToString(CultureInfo.InvariantCulture)).Append(",\"scopes\":{");
        bool first = true;
        if (f.Scopes != null)
        {
            foreach (var p in f.Scopes)
            {
                if (p == null) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append(Str(p.Scope)).Append(":{\"label\":").Append(Str(p.Label)).Append(",\"summed\":").Append(p.Summed.ToString(CultureInfo.InvariantCulture));
                if (p.Scope.StartsWith("base:", StringComparison.Ordinal))
                {
                    if (p.Read) sb.Append(",\"read_ago_s\":").Append(Math.Max(0L, (f.AsOfUnixMs - p.ReadMs) / 1000L).ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"stale\":").Append(p.Stale ? "true" : "false");
                }
                sb.Append(",\"items\":").Append(ItemsJson(p.Items));
                sb.Append(",\"unseen\":[");
                for (int i = 0; i < p.Unseen.Count; i++) { if (i > 0) sb.Append(','); sb.Append($"{{\"at\":[{p.Unseen[i].X},{p.Unseen[i].Y}],\"base\":{Str(p.Unseen[i].BaseId)}}}"); }
                sb.Append("],\"noway\":[");
                for (int i = 0; i < p.NoWay.Count; i++) { if (i > 0) sb.Append(','); sb.Append($"{{\"at\":[{p.NoWay[i].X},{p.NoWay[i].Y}],\"items\":{ItemsJson(p.NoWay[i].Items)}}}"); }
                sb.Append("]}");
            }
        }
        sb.Append("},\"outside_lines\":[");
        if (f.OutsideLines != null)
        {
            for (int i = 0; i < f.OutsideLines.Count; i++)
            {
                var o = f.OutsideLines[i];
                if (i > 0) sb.Append(',');
                sb.Append($"{{\"at\":[{o.X},{o.Y}],\"line\":{o.Line.ToString(CultureInfo.InvariantCulture)},\"items\":{ItemsJson(o.Items)}}}");
            }
        }
        sb.Append("],\"stations\":[");
        if (f.Stations != null)
        {
            for (int i = 0; i < f.Stations.Count; i++)
            {
                var s = f.Stations[i];
                if (i > 0) sb.Append(',');
                sb.Append($"{{\"key\":{Str(s.Key)},\"kind\":{Str(s.Kind)},\"id\":{Str(s.Id)},\"x\":{s.X.ToString(CultureInfo.InvariantCulture)},\"y\":{s.Y.ToString(CultureInfo.InvariantCulture)},\"in_view\":{(s.InView ? "true" : "false")}}}");
            }
        }
        sb.Append("],\"chests\":[");
        if (f.Chests != null)
        {
            for (int i = 0; i < f.Chests.Count; i++)
            {
                var c = f.Chests[i];
                if (i > 0) sb.Append(',');
                sb.Append($"{{\"key\":{Str(c.Key)},\"id\":{Str(c.Id)},\"x\":{c.X.ToString(CultureInfo.InvariantCulture)},\"y\":{c.Y.ToString(CultureInfo.InvariantCulture)},\"base\":{Str(c.BaseId)}}}");
            }
        }
        sb.Append("]}");
        return sb.ToString();
    }

    private static string ItemsJson(IDictionary<string, int> items)
    {
        var keys = new List<string>();
        if (items != null) foreach (var kv in items) if (kv.Value > 0) keys.Add(kv.Key);
        keys.Sort(string.CompareOrdinal);
        var sb = new StringBuilder("{");
        for (int i = 0; i < keys.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Str(keys[i])).Append(':').Append(items[keys[i]].ToString(CultureInfo.InvariantCulture)); }
        return sb.Append('}').ToString();
    }

    private static string Str(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char ch in s ?? "")
        {
            if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
            else if (ch < 0x20) sb.Append($"\\u{(int)ch:x4}");
            else sb.Append(ch);
        }
        return sb.Append('"').ToString();
    }
}
