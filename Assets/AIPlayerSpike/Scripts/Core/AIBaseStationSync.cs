// Synchronizes base-area stations from server presence scans into ShareBoard.Stations.
using System;
using System.Collections.Generic;

public sealed class BaseStationBase
{
    public string Id = "";
    public bool Read;
    public bool Stale;
    public int ZeroReads;
    public bool Forced;
    public long ReadMs;
    public long CheckedMs;
}

public sealed class BaseStationRow
{
    public string Key = "";
    public string BaseId = "";
    public int X, Y;
    public int Missed;
    public long LastSeenMs;
    public bool GoneSeen;
}

public sealed class BaseStationState
{
    public readonly Dictionary<string, BaseStationBase> Bases = new Dictionary<string, BaseStationBase>(StringComparer.Ordinal);
    public readonly Dictionary<string, BaseStationRow> Rows = new Dictionary<string, BaseStationRow>(StringComparer.Ordinal);

    public BaseStationBase Of(string id)
    {
        id = id ?? "";
        if (!Bases.TryGetValue(id, out var b)) Bases[id] = b = new BaseStationBase { Id = id };
        return b;
    }

    public BaseStationBase Get(string id) => id != null && Bases.TryGetValue(id, out var b) ? b : null;

    public BaseStationRow Row(string key) => key != null && Rows.TryGetValue(key, out var r) ? r : null;

    public void Clear()
    {
        Bases.Clear();
        Rows.Clear();
    }
}

public sealed class BaseStationResult
{
    public string Base = "";
    public bool Unloaded;
    public bool NoneFound;
    public bool Deferred;
    public int ScannedN;
    public readonly List<string> Added = new List<string>();
    public readonly List<string> Missed = new List<string>();
    public readonly List<string> Removed = new List<string>();
}

public static class AIBaseStationSync
{
    private static int CountBaseStations(ShareBoard board, string baseId, Func<int, int, string> baseOf)
    {
        int n = 0;
        foreach (var s in board.Stations.Values)
            if (s != null && baseOf(s.X, s.Y) == baseId) n++;
        return n;
    }

    public static bool IsForced(BaseStationState st, string baseId)
    {
        var b = st?.Get(baseId);
        return b != null && b.Forced;
    }

    public static BaseStationResult Apply(
        ShareBoard board,
        BaseStationState st,
        string baseId,
        List<BoardStation> scanned,
        bool loaded,
        Func<int, int, bool> tileMiss,
        Func<int, int, string> baseOf,
        long now,
        bool settled,
        bool classificationDeferred = false)
    {
        var res = new BaseStationResult { Base = baseId ?? "" };
        if (board == null || st == null || baseOf == null) return res;
        var s = st.Of(baseId);

        if (!loaded)
        {
            res.Unloaded = true;
            s.Stale = true;
            s.CheckedMs = now;
            s.Forced = false;
            s.ZeroReads = 0;
            return res;
        }

        if (classificationDeferred)
        {
            res.Deferred = true;
            s.ZeroReads = 0;
            s.CheckedMs = now;
            s.Forced = false;
            if (scanned != null)
            {
                var seenDeferred = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < scanned.Count; i++)
                {
                    var row = scanned[i];
                    if (row == null || string.IsNullOrEmpty(row.Key) || baseOf(row.X, row.Y) != s.Id) continue;
                    if (!seenDeferred.Add(row.Key)) continue;
                    res.ScannedN++;
                    bool existed = board.Stations.ContainsKey(row.Key);
                    var entry = row.Copy();
                    if (entry.SeenMs <= 0) entry.SeenMs = now;
                    board.PutBaseStationPresence(entry);
                    if (board.Stations.ContainsKey(row.Key))
                    {
                        if (!existed) res.Added.Add(row.Key);
                        st.Rows[row.Key] = new BaseStationRow
                        {
                            Key = row.Key,
                            BaseId = s.Id,
                            X = row.X,
                            Y = row.Y,
                            Missed = 0,
                            LastSeenMs = now,
                            GoneSeen = false,
                        };
                    }
                }
            }
            return res;
        }

        int found = 0;
        if (scanned != null)
        {
            for (int i = 0; i < scanned.Count; i++)
            {
                var row = scanned[i];
                if (row != null && !string.IsNullOrEmpty(row.Key) && baseOf(row.X, row.Y) == s.Id) found++;
            }
        }

        bool rowsThere = CountBaseStations(board, s.Id, baseOf) > 0;
        if (found == 0 && rowsThere && settled) s.ZeroReads++;
        else s.ZeroReads = 0;

        if (found == 0 && rowsThere && !(settled && s.ZeroReads >= AIBaseStock.ZeroReadsToTrust))
        {
            res.Unloaded = true;
            res.NoneFound = true;
            s.Stale = true;
            s.CheckedMs = now;
            s.Forced = false;
            var gk = new List<string>(board.Stations.Keys);
            gk.Sort(StringComparer.Ordinal);
            for (int i = 0; i < gk.Count; i++)
            {
                string k = gk[i];
                var bs = board.Stations[k];
                if (bs == null || baseOf(bs.X, bs.Y) != s.Id || !st.Rows.TryGetValue(k, out var m) || !m.GoneSeen) continue;
                if (tileMiss != null && !tileMiss(bs.X, bs.Y)) continue;
                if (++m.Missed >= AIBaseStock.MissedToRemove)
                {
                    board.MarkGone(k, now);
                    if (!board.Stations.ContainsKey(k)) { st.Rows.Remove(k); res.Removed.Add(k); }
                }
                else res.Missed.Add(k);
            }
            return res;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (scanned != null)
        {
            for (int i = 0; i < scanned.Count; i++)
            {
                var row = scanned[i];
                if (row == null || string.IsNullOrEmpty(row.Key) || baseOf(row.X, row.Y) != s.Id) continue;
                if (!seen.Add(row.Key)) continue;
                res.ScannedN++;
                bool existed = board.Stations.ContainsKey(row.Key);
                var entry = row.Copy();
                if (entry.SeenMs <= 0) entry.SeenMs = now;
                board.PutBaseStationPresence(entry);
                if (board.Stations.ContainsKey(row.Key))
                {
                    if (!existed) res.Added.Add(row.Key);
                    st.Rows[row.Key] = new BaseStationRow
                    {
                        Key = row.Key,
                        BaseId = s.Id,
                        X = row.X,
                        Y = row.Y,
                        Missed = 0,
                        LastSeenMs = now,
                        GoneSeen = false,
                    };
                }
            }
        }

        var keys = new List<string>(board.Stations.Keys);
        keys.Sort(StringComparer.Ordinal);
        for (int i = 0; i < keys.Count; i++)
        {
            string k = keys[i];
            if (seen.Contains(k)) continue;
            var existing = board.Stations[k];
            if (existing == null || baseOf(existing.X, existing.Y) != s.Id) continue;
            if (tileMiss != null && !tileMiss(existing.X, existing.Y)) continue;
            if (!st.Rows.TryGetValue(k, out var m))
                st.Rows[k] = m = new BaseStationRow { Key = k, BaseId = s.Id, X = existing.X, Y = existing.Y, LastSeenMs = existing.SeenMs };
            m.BaseId = s.Id;
            m.X = existing.X;
            m.Y = existing.Y;
            if (++m.Missed >= AIBaseStock.MissedToRemove)
            {
                board.MarkGone(k, now);
                if (!board.Stations.ContainsKey(k)) { st.Rows.Remove(k); res.Removed.Add(k); }
            }
            else res.Missed.Add(k);
        }

        var orphan = new List<string>();
        foreach (var kv in st.Rows)
            if (kv.Value.BaseId == s.Id && !board.Stations.ContainsKey(kv.Key)) orphan.Add(kv.Key);
        for (int i = 0; i < orphan.Count; i++) st.Rows.Remove(orphan[i]);

        s.Read = true;
        s.ReadMs = now;
        s.CheckedMs = now;
        s.Stale = false;
        s.Forced = false;
        return res;
    }

    public static List<string> Prune(ShareBoard board, BaseStationState st, Func<int, int, string> baseOf)
    {
        var dropped = new List<string>();
        if (board == null || st == null || baseOf == null) return dropped;
        var seenDropped = new HashSet<string>(StringComparer.Ordinal);

        var rowKeys = new List<string>(st.Rows.Keys);
        rowKeys.Sort(StringComparer.Ordinal);
        for (int i = 0; i < rowKeys.Count; i++)
        {
            string k = rowKeys[i];
            var m = st.Rows[k];
            if (!board.Stations.TryGetValue(k, out var bs) || bs == null)
            {
                st.Rows.Remove(k);
                continue;
            }
            string id = baseOf(bs.X, bs.Y);
            if (id == null)
            {
                st.Rows.Remove(k);
                if (string.IsNullOrEmpty(bs.SeenBy)) board.Stations.Remove(k);
                if (seenDropped.Add(k)) dropped.Add(k);
                continue;
            }
            if (id != m.BaseId)
            {
                m.BaseId = id;
                m.Missed = 0;
                st.Of(id);
            }
        }

        var boardKeys = new List<string>(board.Stations.Keys);
        boardKeys.Sort(StringComparer.Ordinal);
        for (int i = 0; i < boardKeys.Count; i++)
        {
            string k = boardKeys[i];
            var bs = board.Stations[k];
            if (bs == null || !string.IsNullOrEmpty(bs.SeenBy)) continue;
            if (baseOf(bs.X, bs.Y) == null)
            {
                board.Stations.Remove(k);
                st.Rows.Remove(k);
                if (seenDropped.Add(k)) dropped.Add(k);
            }
        }

        foreach (var b in st.Bases.Values) b.Forced = true;
        dropped.Sort(StringComparer.Ordinal);
        return dropped;
    }

    public static bool GoneReread(BaseStationState st, string key, Func<int, int, string> baseOf)
        => GoneReread(st, key, baseOf, out _);

    public static bool GoneReread(BaseStationState st, string key, Func<int, int, string> baseOf, out string baseId)
    {
        baseId = null;
        if (st == null || baseOf == null || string.IsNullOrEmpty(key) || !key.StartsWith("station:", StringComparison.Ordinal) || !AIPlanCode.TileOf(key, out int x, out int y))
            return false;
        baseId = baseOf(x, y);
        if (baseId == null) return false;
        st.Of(baseId).Forced = true;
        if (!st.Rows.TryGetValue(key, out var row))
            st.Rows[key] = row = new BaseStationRow { Key = key, BaseId = baseId, X = x, Y = y };
        row.GoneSeen = true;
        return true;
    }

    public static List<string> BaseStationKeys(ShareBoard board, Func<int, int, string> baseOf)
    {
        var keys = new List<string>();
        if (board == null || baseOf == null) return keys;
        foreach (var s in board.Stations.Values)
            if (s != null && !s.Pot && baseOf(s.X, s.Y) != null) keys.Add(s.Key);
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    // Filters personal station memories by excluding base-gone records and builds the plan-lookup union with base board stations.
    public static void BuildReportStationViews(
        IReadOnlyList<(string Key, string Kind, int X, int Y, long SeenUnix)> personal,
        ShareBoard board,
        Func<int, int, string> baseOf,
        out List<(string Key, string Kind, int X, int Y, long SeenUnix)> livePersonal,
        out List<(string Key, string Kind, int X, int Y, long SeenUnix)> planUnion)
    {
        livePersonal = new List<(string, string, int, int, long)>();
        planUnion = new List<(string, string, int, int, long)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (personal != null)
        {
            for (int i = 0; i < personal.Count; i++)
            {
                var m = personal[i];
                if (board != null && baseOf != null && baseOf(m.X, m.Y) != null && board.IsGoneAfter(m.Key, m.SeenUnix * 1000L))
                    continue;
                livePersonal.Add(m);
                if (seen.Add(m.Key)) planUnion.Add(m);
            }
        }
        if (board != null && baseOf != null)
        {
            var boardList = new List<BoardStation>();
            foreach (var b in board.Stations.Values)
                if (b != null && !b.Pot && baseOf(b.X, b.Y) != null) boardList.Add(b);
            boardList.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            for (int i = 0; i < boardList.Count; i++)
            {
                var b = boardList[i];
                if (seen.Add(b.Key))
                    planUnion.Add((b.Key, b.Kind ?? "", b.X, b.Y, b.SeenMs / 1000L));
            }
        }
    }
}
