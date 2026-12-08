// 공용생활 R0 (design.md 4-4, M7): the recorded reports of a play (Player.log "PLANNER: report #n sent …: {JSON}") in the old
// form and in the new form — team (built by the production Core code from what every member's own reports said: their
// places, chests, smelt_stations, plan) with places / smelt_stations / chests / visible_players.doing trimmed the way
// the mod trims them (AIShareBoard.KeepPlace, SmeltLoadOnly, ChestKey). Both are written through the same JSON writer, as
// select-replay.mjs calls (one per line {id, member, report_id, report}); select-replay then measures each.
//   dotnet run -c Release --project Tools/core-tests -- --share-r0 <Player.log> <old.jsonl> <new.jsonl>
// What it cannot know from a log: claims (no plan walk record in a recorded play) — team.shared stays empty; its budget
// (600 chars) is the most it can add.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

public static class ShareR0Tool
{
    static readonly Regex Line = new Regex(@"t=([\d.]+) @(\w+) PLANNER: report #(\d+) sent [^{]*?: (\{.*)$");
    static readonly Regex StationId = new Regex(@"^(station|pot):(\w+)@(-?\d+),(-?\d+) ");
    static readonly Regex ChestId = new Regex(@"^chest:(\w+)@(-?\d+),(-?\d+) ");
    static readonly Regex SeenAgo = new Regex(@"(\d+)(초|분|시간) 전에 봄");
    static readonly Regex ChestText = new Regex(@"^(\w+) \((-?\d+),(-?\d+)\)");
    static readonly Regex Smelt = new Regex(@"^(station:(\w+)@(-?\d+),(-?\d+)): ");
    static readonly Regex InputRe = new Regex(@"입력 (\w+) (\d+)개\((\w+) (\d+)개분\)");
    static readonly Regex OutputRe = new Regex(@"출력 (\w+) (\d+)개");
    static readonly Regex LeftRe = new Regex(@"남은 약 (\d+)초");
    static readonly Regex LoadRe = new Regex(@"내가 넣은 기록 (\w+) (\d+)개분");
    static readonly Regex ChestItems = new Regex(@"빈 칸 (\d+)/(\d+), 든 것 (.*)$");
    static readonly string[] Order = { "Claude", "ChatGPT", "Gemini", "Grok" };

    public static int Run(string log, string oldOut, string newOut)
    {
        var board = new ShareBoard();
        var latest = new Dictionary<string, (double t, Dictionary<string, object> r)>(StringComparer.Ordinal);
        var oldW = new StringBuilder(); var newW = new StringBuilder();
        int n = 0;
        foreach (var raw in File.ReadLines(log))
        {
            var m = Line.Match(raw);
            if (!m.Success) continue;
            double t = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            string me = m.Groups[2].Value; int id = int.Parse(m.Groups[3].Value);
            if (!(ExpJson.Parse(m.Groups[4].Value) is Dictionary<string, object> r)) continue;
            long ms = (long)(t * 1000);
            Feed(board, me, r, ms);
            latest[me] = (t, r);
            var mine = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in Strs(r, "places")) { var a = StationId.Match(p); if (a.Success) mine.Add(a.Groups[1].Value == "pot" ? $"pot:{a.Groups[2].Value}@{a.Groups[3].Value},{a.Groups[4].Value}" : AIShareBoard.StationKey(a.Groups[2].Value, int.Parse(a.Groups[3].Value), int.Parse(a.Groups[4].Value))); var c = ChestId.Match(p); if (c.Success) mine.Add(AIShareBoard.ChestKey(c.Groups[1].Value, int.Parse(c.Groups[2].Value), int.Parse(c.Groups[3].Value))); }
            // members: the others' latest reports within 5 minutes
            foreach (var kv in latest)
            {
                if (kv.Key == me) continue;
                if (t - kv.Value.t > 300) { board.RemoveMember(kv.Key); continue; }
                board.PutMember(MemberOf(kv.Key, kv.Value.r));
            }
            board.RemoveMember(me);
            var (bx, by) = BaseOf(r);
            var team = AIShareBoard.BuildTeam(board, me, mine, bx, by, new List<TeamSharedRow>(), "", x => Ago(ms - x), ms);
            var nr = NewForm(r, team);
            string cid = $"c{++n:000}";
            oldW.Append("{\"id\":\"").Append(cid).Append("\",\"member\":\"").Append(me).Append("\",\"report_id\":").Append(id).Append(",\"report\":").Append(Json(r)).Append("}\n");
            newW.Append("{\"id\":\"").Append(cid).Append("\",\"member\":\"").Append(me).Append("\",\"report_id\":").Append(id).Append(",\"report\":").Append(Json(nr)).Append("}\n");
        }
        File.WriteAllText(oldOut, oldW.ToString(), new UTF8Encoding(false));
        File.WriteAllText(newOut, newW.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"SHARE-R0: {n} reports -> {oldOut}, {newOut}");
        return 0;
    }

    static string Ago(long ms) { long s = Math.Max(0, ms / 1000); return s < 60 ? $"{s}초 전" : $"{s / 60}분 전"; }
    static List<string> Strs(Dictionary<string, object> r, string k) { var l = new List<string>(); if (r.TryGetValue(k, out var v) && v is List<object> a) foreach (var x in a) if (x is string s) l.Add(s); return l; }
    static (float, float) BaseOf(Dictionary<string, object> r)
    {
        string w = ExpJson.GetS(ExpJson.GetO(r, "base"), "where") ?? "";
        var m = Regex.Match(w, @"^\((-?\d+),(-?\d+)\), 호스트");
        return m.Success ? (float.Parse(m.Groups[1].Value), float.Parse(m.Groups[2].Value)) : (0f, 0f);
    }
    static long SeenMs(string line, long ms)
    {
        var a = SeenAgo.Match(line); if (!a.Success) return ms;
        long v = long.Parse(a.Groups[1].Value); long s = a.Groups[2].Value == "초" ? v : a.Groups[2].Value == "분" ? v * 60 : v * 3600;
        return ms - s * 1000;
    }
    static void Feed(ShareBoard b, string me, Dictionary<string, object> r, long ms)
    {
        var smelt = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var s in Strs(r, "smelt_stations")) { var a = Smelt.Match(s); if (a.Success) smelt[a.Groups[1].Value] = s; }
        foreach (var p in Strs(r, "places"))
        {
            var a = StationId.Match(p);
            if (a.Success)
            {
                string kind = a.Groups[2].Value; int x = int.Parse(a.Groups[3].Value), y = int.Parse(a.Groups[4].Value);
                bool pot = a.Groups[1].Value == "pot";
                string key = pot ? $"pot:{kind}@{x},{y}" : AIShareBoard.StationKey(kind, x, y);
                var st = new BoardStation { Key = key, Kind = kind, X = x, Y = y, SeenBy = me, SeenMs = SeenMs(p, ms), Pot = pot, PlacedBy = p.Contains("내가 놓음") ? me : "" };
                if (smelt.TryGetValue(key, out string sm))
                {
                    st.Process = true;
                    if (!sm.Contains("본 적 없음"))
                    {
                        st.StateKnown = true;
                        var i = InputRe.Match(sm); if (i.Success) { st.InputItem = i.Groups[1].Value; st.InputN = int.Parse(i.Groups[2].Value); st.Coming = int.Parse(i.Groups[4].Value); st.OutputItem = i.Groups[3].Value; }
                        var o = OutputRe.Match(sm); if (o.Success) { st.OutputItem = o.Groups[1].Value; st.OutputN = int.Parse(o.Groups[2].Value); }
                        var l = LeftRe.Match(sm); if (l.Success) st.Left = float.Parse(l.Groups[1].Value);
                        st.SeenMs = sm.Contains("지금 보임") ? ms : st.SeenMs; st.Visible = sm.Contains("지금 보임");
                        var bl = Regex.Match(sm, @"출력이 막혀 멈춤 — 출력을 꺼내면 이어짐\((.*?)\), "); if (bl.Success) { st.Blocked = true; st.BlockedWhy = bl.Groups[1].Value; }
                        st.TimerHidden = sm.Contains("타이머가 보이지 않음");
                    }
                }
                b.PutStation(st);
                continue;
            }
            var c = ChestId.Match(p);
            if (c.Success)
            {
                int x = int.Parse(c.Groups[2].Value), y = int.Parse(c.Groups[3].Value);
                var bc = new BoardChest { Key = AIShareBoard.ChestKey(c.Groups[1].Value, x, y), X = x, Y = y, SeenBy = me, SeenMs = SeenMs(p, ms) };
                foreach (var ct in Strs(r, "chests"))
                {
                    var ch = ChestText.Match(ct);
                    if (!ch.Success || ch.Groups[2].Value != x.ToString() || ch.Groups[3].Value != y.ToString()) continue;
                    var it = ChestItems.Match(ct);
                    if (it.Success)
                    {
                        bc.Opened = true; bc.OpenedMs = bc.SeenMs; bc.Free = int.Parse(it.Groups[1].Value); bc.Slots = int.Parse(it.Groups[2].Value);
                        foreach (var part in it.Groups[3].Value.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries)) { var q = Regex.Match(part, @"^(\w+) (\d+)"); if (q.Success) bc.Items[q.Groups[1].Value] = int.Parse(q.Groups[2].Value); }
                    }
                }
                b.PutChest(bc);
            }
        }
    }
    static BoardMember MemberOf(string name, Dictionary<string, object> r)
    {
        var bm = new BoardMember { Name = name, Index = Math.Max(0, Array.IndexOf(Order, name)) };
        var plan = ExpJson.GetO(r, "plan"); var gnow = ExpJson.GetO(r, "goal_now");
        string now = plan != null ? ExpJson.GetS(plan, "now") : null;
        var next = plan != null && plan.TryGetValue("next", out var nv) && nv is List<object> nl ? nl : null;
        int step = plan != null && plan.TryGetValue("step", out var sv) && sv is double sd ? (int)sd : 0, of = plan != null && plan.TryGetValue("of", out var ov) && ov is double od ? (int)od : 0;
        string gtext = ExpJson.GetS(gnow, "text") ?? "";
        bm.Goal = next != null && next.Count > 0 && next[next.Count - 1] is string last ? last : !string.IsNullOrEmpty(now) ? now : gtext == "없음" ? "없음" : gtext;
        bm.Now = !string.IsNullOrEmpty(now) ? AIShareBoard.NowText(step - 1, of, now, "") : AIShareBoard.NowText(-1, 0, gtext == "없음" ? "" : gtext, "");
        string tile = ExpJson.GetS(ExpJson.GetO(r, "me"), "tile") ?? "0,0";
        var tm = Regex.Match(tile, @"(-?\d+),(-?\d+)"); var (bx, by) = BaseOf(r);
        int d = tm.Success ? (int)Math.Round(Math.Sqrt(Math.Pow(int.Parse(tm.Groups[1].Value) - bx, 2) + Math.Pow(int.Parse(tm.Groups[2].Value) - by, 2))) : 0;
        bm.Where = d <= AIShareRules.BaseChestRadius ? $"기지 {d}칸" : $"기지 밖 {d}칸";
        string gw = ExpJson.GetS(gnow, "where"); bm.GoalWhere = gw ?? "";
        if (next != null) foreach (var x in next) if (x is string s) { var w = Regex.Match(s, @"(station|chest|pot):\w+@-?\d+,-?\d+"); if (w.Success) bm.Wheres.Add(w.Value); }
        return bm;
    }

    // the new form: team after smelt_stations; places / smelt_stations / chests less what team.base carried; doing left out for members
    static Dictionary<string, object> NewForm(Dictionary<string, object> r, TeamText team)
    {
        var o = new Dictionary<string, object>(StringComparer.Ordinal);
        bool has = AIShareBoard.HasTeam(team);
        var names = new HashSet<string>(StringComparer.Ordinal); foreach (var m in team.Members) names.Add(m.Name);
        foreach (var kv in r)
        {
            object v = kv.Value;
            if (has && kv.Key == "places") v = Strs(r, "places").FindAll(p => { if (p.Contains("구역의 상자")) return true; int sp = p.IndexOf(' '); string key = sp < 0 ? p : p.Substring(0, sp); return !team.ShownIds.Contains(key); }).ConvertAll(x => (object)x);
            else if (has && kv.Key == "smelt_stations")
            {
                var l = new List<object>();
                foreach (var s in Strs(r, "smelt_stations"))
                {
                    var a = Smelt.Match(s);
                    if (!a.Success || !team.ShownIds.Contains(a.Groups[1].Value)) { l.Add(s); continue; }
                    var ld = LoadRe.Match(s); if (ld.Success) l.Add(AIShareBoard.SmeltLoadOnly(a.Groups[1].Value, ld.Groups[1].Value, int.Parse(ld.Groups[2].Value)));
                }
                v = l;
            }
            else if (has && kv.Key == "chests") v = Strs(r, "chests").FindAll(c => { var ch = ChestText.Match(c); return !ch.Success || !team.ShownIds.Contains(AIShareBoard.ChestKey(ch.Groups[1].Value, int.Parse(ch.Groups[2].Value), int.Parse(ch.Groups[3].Value))); }).ConvertAll(x => (object)x);
            else if (has && kv.Key == "visible_players" && v is List<object> vp)
            {
                var l = new List<object>();
                foreach (var p in vp) { if (p is Dictionary<string, object> pd && names.Contains(ExpJson.GetS(pd, "name") ?? "")) { var c = new Dictionary<string, object>(pd, StringComparer.Ordinal); c.Remove("doing"); l.Add(c); } else l.Add(p); }
                v = l;
            }
            o[kv.Key] = v;
            if (has && kv.Key == "smelt_stations") o["team"] = ExpJson.Parse("{" + AIShareBoard.TeamJson(team, Esc) + "}") is Dictionary<string, object> tj ? tj["team"] : null;
        }
        return o;
    }
    static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");

    // JSON as JSON.stringify writes it (non-ASCII as is)
    public static string Json(object v) { var sb = new StringBuilder(); Write(sb, v); return sb.ToString(); }
    static void Write(StringBuilder sb, object v)
    {
        switch (v)
        {
            case null: sb.Append("null"); break;
            case string s:
                sb.Append('"');
                foreach (char ch in s)
                {
                    if (ch == '"') sb.Append("\\\""); else if (ch == '\\') sb.Append("\\\\"); else if (ch == '\n') sb.Append("\\n"); else if (ch == '\r') sb.Append("\\r"); else if (ch == '\t') sb.Append("\\t");
                    else if (ch < ' ') sb.Append("\\u").Append(((int)ch).ToString("x4")); else sb.Append(ch);
                }
                sb.Append('"'); break;
            case bool b: sb.Append(b ? "true" : "false"); break;
            case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
            case Dictionary<string, object> o:
                sb.Append('{'); bool first = true;
                foreach (var kv in o) { if (!first) sb.Append(','); first = false; Write(sb, kv.Key); sb.Append(':'); Write(sb, kv.Value); }
                sb.Append('}'); break;
            case List<object> l:
                sb.Append('['); for (int i = 0; i < l.Count; i++) { if (i > 0) sb.Append(','); Write(sb, l[i]); } sb.Append(']'); break;
            default: sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); break;
        }
    }
}
