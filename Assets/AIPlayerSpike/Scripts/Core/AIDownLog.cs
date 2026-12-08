// AIDownLog — one character's deaths.log held in memory (2026-11-15 goals.check 대기, work/2026-11/2026-11-15-플레이끊김/
// goalscheck-wait.md 5.1). The K5 frame t=3006.8 (526.8 ms) waited in the plan-end report's rp.me on AIVitals.RecentDowns,
// which read the file on the main thread (Directory.CreateDirectory, File.Exists, File.ReadAllLines) while the disk was
// stuck; DownsNear read it again for the decision build after every change of its length.
// - The file is read once when the character enters a world (AIVitals.LoadDowns from AIMemory.Ensure, where the memory
//   load already waits for the record writer), into the same lines File.ReadAllLines gives (Feed: a line ends at "\n",
//   "\r" or "\r\n"; a last line without an end is a line; a line end split over two writes is one end).
// - A down adds its text here (the same lines the file will have) and posts the append to the record writer (Add): the
//   bytes on disk are those of the old File.AppendAllText with UTF-8 without BOM. deaths.log has one writer, this mod
//   (AIVitals.Down), so "the lines read + the lines added" = the file.
// - Recent(n) is RecentDowns's list (AIDownCause.ReportLine of the last n lines); Counts the enemy names per down
//   (AIDownCause.LineEnemies) for DownsNear, made again only after a change (Bytes: the file's length in bytes).
// - Nothing here touches a file but Load's reader (injected) and the writer's append.
// - Review M1 (downlog-review.md): a first read that fails (LoadOrEmpty) leaves an empty log that is not Loaded; the downs
//   of this join still go in (and are kept apart). TryReload reads the file again outside the reports and decisions
//   (AIVitals.Tick, every 30 s while not loaded, once the writer has done this log's appends): on success the lines become
//   the file's, plus any down of this join the file does not have (an append that failed) — none lost, none twice.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

public sealed class DownEntry
{
    public string RawLine = "";
    public string ReportLine = "";
    public long Unix;
    public string WallText = "";
    public bool HasWall;
    public DateTime WallTime;
    public bool HasSpot;
    public double X, Z;
    public string Killer = "";
    public List<string> Enemies = new List<string>();
}

public sealed class AIDownLog
{
    public const string FileName = "deaths.log";
    public readonly string Path;
    private readonly List<string> _lines = new List<string>();
    private readonly List<DownEntry> _entries = new List<DownEntry>();
    private bool _open;   // the last line has no line end yet (the file did not end in one)
    private bool _cr;     // what was fed so far ends in '\r' (a '\n' coming next belongs to that line end)
    private Dictionary<string, int> _counts;   // the enemy names per down (null: made again at the next Counts)

    /// <summary>The file's length in bytes as read plus the bytes appended (UTF-8 without BOM): the old DownsNear's key.</summary>
    public long Bytes { get; private set; }
    public int Count => _lines.Count;
    public IReadOnlyList<string> Lines => _lines;
    /// <summary>The file was read (Load succeeded). False after a failed first read until TryReload succeeds.</summary>
    public bool Loaded { get; private set; }
    private readonly List<string> _sinceFail = new List<string>();   // the texts added while not Loaded (as the file reads them back)
    private AIRecordWriter _writer; private long _lastSeq;          // the last append posted (TryReload waits for it, without blocking)

    public AIDownLog(string path) { Path = path; }

    /// <summary>
    /// The log of this file: read(path) gives its bytes, null when there is no file (the only file access here). The text is
    /// decoded as File.ReadAllLines(path, Encoding.UTF8) decodes it (a BOM is taken as such).
    /// </summary>
    public static AIDownLog Load(string path, Func<string, byte[]> read)
    {
        var log = new AIDownLog(path);
        log.FillFrom(read?.Invoke(path));
        return log;
    }

    /// <summary>Load, or on an exception an empty log that is not Loaded (err: the exception, null on success).</summary>
    public static AIDownLog LoadOrEmpty(string path, Func<string, byte[]> read, out Exception err)
    {
        err = null;
        try { return Load(path, read); }
        catch (Exception e) { err = e; return new AIDownLog(path); }
    }

    /// <summary>
    /// After a failed first read: the file read again (true when the log is Loaded now). False without reading while an
    /// append of this log is still with the writer (the file would miss it or have half of it), or when the read throws
    /// (err). On success the lines are the file's, then each down of this join the file does not contain (its append failed).
    /// </summary>
    public bool TryReload(Func<string, byte[]> read, out Exception err)
    {
        err = null;
        if (Loaded) return true;
        if (string.IsNullOrEmpty(Path)) return false;
        if (_writer != null && !_writer.IsDone(_lastSeq)) return false;
        byte[] b;
        try { b = read?.Invoke(Path); }
        catch (Exception e) { err = e; return false; }
        var fresh = new AIDownLog(Path);
        fresh.FillFrom(b);
        string fileText = string.Join("\n", fresh._lines);
        foreach (string t in _sinceFail)
        {
            var one = new AIDownLog(null); one.Feed(t);
            string body = string.Join("\n", one._lines);   // its lines as the file's lines are joined here
            if (body.Length > 0 && fileText.Contains(body)) continue;   // written (a down's text is unique: date, time, number)
            fresh.Feed(t); fresh.Bytes += AIRecordWriter.Utf8.GetByteCount(t);
        }
        _lines.Clear(); _lines.AddRange(fresh._lines);
        _entries.Clear(); _entries.AddRange(fresh._entries);
        _open = fresh._open; _cr = fresh._cr; Bytes = fresh.Bytes; _counts = null;
        _sinceFail.Clear();
        Loaded = true;
        return true;
    }

    private void FillFrom(byte[] b)
    {
        Loaded = true;
        if (b == null || b.Length == 0) return;
        string text;
        using (var sr = new StreamReader(new MemoryStream(b, false), Encoding.UTF8, true)) text = sr.ReadToEnd();
        Feed(text);
        Bytes = b.Length;
    }

    /// <summary>The bytes of the file of a world entry (File.ReadAllBytes; null when it does not exist).</summary>
    public static byte[] ReadFile(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;

    /// <summary>
    /// A down: text (with its "\n") joins the lines at once and is appended to the file by the writer (on its thread). A
    /// failed append is posted once more and said (log); a second failure is said too: the down stays in memory
    /// (recent_downs this join) while the file misses it. Returns the writer's sequence number.
    /// </summary>
    public long Add(string text, AIRecordWriter writer, Action<string> log = null)
    {
        text = text ?? "";
        // what the file will read back: the UTF-8 bytes written decoded again (a lone surrogate becomes U+FFFD there too)
        byte[] bytes = AIRecordWriter.Utf8.GetBytes(text);
        string back = AIRecordWriter.Utf8.GetString(bytes);
        Feed(back);
        Bytes += bytes.Length;
        if (!Loaded) _sinceFail.Add(back);
        if (writer == null) return 0;
        if (string.IsNullOrEmpty(Path)) return 0;   // review L4: no path, no post (a null path would throw inside Post after counting it)
        string path = Path;
        _writer = writer;
        return _lastSeq = writer.Append(path, text, AIRecordWriter.Utf8, 0, null, null, _ =>
        {
            log?.Invoke($"VITALS: {FileName} append failed ({ShortPath(path)}); posted once more");
            writer.Append(path, text, AIRecordWriter.Utf8, 0, null, null,
                __ => log?.Invoke($"VITALS: {FileName} append failed again ({ShortPath(path)}); this down is in memory for this join (recent_downs) but not in the file"));
        });
    }

    /// <summary>RecentDowns: the report lines (AIDownCause.ReportLine) of the last n lines, oldest first.</summary>
    public List<string> Recent(int n)
    {
        var res = new List<string>();
        for (int i = Math.Max(0, _lines.Count - n); i < _lines.Count; i++)
        {
            string l = AIDownCause.ReportLine(_lines[i]);
            if (l != null) res.Add(l);
        }
        return res;
    }

    /// <summary>Structured entries of the last n lines with non-null ReportLine, oldest first.</summary>
    public List<DownEntry> RecentEntries(int n)
    {
        var res = new List<DownEntry>();
        for (int i = Math.Max(0, _entries.Count - n); i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (e != null) res.Add(e);
        }
        return res;
    }

    public static DownEntry ParseRawLine(string rawLine)
    {
        string reportLine = AIDownCause.ReportLine(rawLine);
        if (reportLine == null) return null;
        var entry = ParseReportLine(reportLine);
        entry.RawLine = rawLine ?? "";
        entry.Enemies = AIDownCause.LineEnemies(rawLine);
        return entry;
    }

    public static DownEntry ParseReportLine(string reportLine)
    {
        var e = new DownEntry { ReportLine = reportLine ?? "" };
        if (string.IsNullOrEmpty(reportLine) || reportLine.Length < 19) return e;
        string wall = reportLine.Substring(0, 19);
        if (DateTime.TryParseExact(wall, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
        {
            e.HasWall = true;
            e.WallTime = dt;
            e.WallText = wall;
            try { e.Unix = new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Local)).ToUnixTimeSeconds(); }
            catch { e.Unix = 0; }
        }
        if (reportLine[0] != ' ')
        {
            int sp1 = reportLine.IndexOf(' ');
            int sp2 = sp1 > 0 ? reportLine.IndexOf(' ', sp1 + 1) : -1;
            if (sp2 > sp1 + 1 && sp2 + 1 < reportLine.Length && reportLine[sp2 + 1] == '(')
            {
                int close = reportLine.IndexOf(')', sp2 + 2);
                int comma = close > sp2 + 2 ? reportLine.IndexOf(',', sp2 + 2) : -1;
                if (comma > sp2 + 2 && comma < close)
                {
                    string sx = reportLine.Substring(sp2 + 2, comma - (sp2 + 2));
                    string sz = reportLine.Substring(comma + 1, close - (comma + 1));
                    if (IsSpotNum(sx) && IsSpotNum(sz)
                        && double.TryParse(sx, NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                        && double.TryParse(sz, NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
                    {
                        e.HasSpot = true;
                        e.X = x;
                        e.Z = z;
                    }
                }
            }
        }
        e.Killer = ExtractKiller(reportLine);
        return e;
    }

    private static bool IsSpotNum(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        int i = s[0] == '-' ? 1 : 0;
        if (i >= s.Length) return false;
        for (; i < s.Length; i++) if (!((s[i] >= '0' && s[i] <= '9') || s[i] == '.')) return false;
        return true;
    }

    private static string ExtractKiller(string s)
    {
        int idx = 0;
        while ((idx = s.IndexOf("적 ", idx, StringComparison.Ordinal)) >= 0)
        {
            int start = idx + 2;
            if (start < s.Length && ((s[start] >= 'A' && s[start] <= 'Z') || (s[start] >= 'a' && s[start] <= 'z')))
            {
                int end = start + 1;
                while (end < s.Length && ((s[end] >= 'A' && s[end] <= 'Z') || (s[end] >= 'a' && s[end] <= 'z') || (s[end] >= '0' && s[end] <= '9') || s[end] == '_'))
                    end++;
                if (end + 4 <= s.Length && string.CompareOrdinal(s, end, "의 공격", 0, 4) == 0)
                    return s.Substring(start, end - start);
            }
            idx = start;
        }
        return "";
    }

    /// <summary>DownsNear: how many downs each enemy name (AIDownCause.LineEnemies) is counted for, over every line.</summary>
    public Dictionary<string, int> Counts()
    {
        if (_counts != null) return _counts;
        var c = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in _lines)
            foreach (string name in AIDownCause.LineEnemies(line)) { c.TryGetValue(name, out int k); c[name] = k + 1; }
        return _counts = c;
    }

    /// <summary>How many downs this enemy name is counted for (0 for none).</summary>
    public int EnemiesCount(string name) => name != null && Counts().TryGetValue(name, out int n) ? n : 0;

    // The text as more of the file: the lines File.ReadAllLines would give for everything fed so far.
    private void Feed(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        _counts = null;
        var sb = new StringBuilder();
        if (_open) { sb.Append(_lines[_lines.Count - 1]); _lines.RemoveAt(_lines.Count - 1); _entries.RemoveAt(_entries.Count - 1); _open = false; }
        int i = 0;
        if (_cr && text[0] == '\n') i = 1;   // "\r" then "\n" in two writes: one line end
        _cr = false;
        for (; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '\n') { string s = sb.ToString(); _lines.Add(s); _entries.Add(ParseRawLine(s)); sb.Clear(); }
            else if (ch == '\r')
            {
                string s = sb.ToString(); _lines.Add(s); _entries.Add(ParseRawLine(s)); sb.Clear();
                if (i + 1 < text.Length) { if (text[i + 1] == '\n') i++; }
                else _cr = true;
            }
            else sb.Append(ch);
        }
        if (sb.Length > 0) { string s = sb.ToString(); _lines.Add(s); _entries.Add(ParseRawLine(s)); _open = true; }
    }

    private static string ShortPath(string path)
    {
        try { return System.IO.Path.Combine(System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path)) ?? "", System.IO.Path.GetFileName(path)); } catch { return path; }
    }
}
