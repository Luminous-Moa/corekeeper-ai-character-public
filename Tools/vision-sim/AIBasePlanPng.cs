// AIBasePlanPng — 기지 비전 설계 시뮬(2026-11-22 줄설계 재설계서 3.1 · 3.2): a top view of the base plan window as a PNG, no library —
// a colour grid (one tile = Tile px), a 5×7 bitmap font for the labels and the edge coordinates, and a PNG encoder (zlib stream:
// header 0x78 0x01 + DeflateStream + Adler-32, chunks with CRC-32).
//   Turn1(g, space)        the map with CORE · WP · B and the space labels R* · L* · F* (Set-of-Mark)
//   Result(g, space, ov)   the map with a draft laid on it: zones tinted, the rows' slots, the aisles, the digs and the cut tiles
// Unity-free (core-tests, Tools/vision-sim). Nothing in the mod calls this yet.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;

/// <summary>Geometry from the checked plan, or from the older plain apply for an unverified draft.</summary>
public sealed class PlanOverlay
{
    public readonly List<(int x, int y, string kind, string zone)> ZoneTiles = new List<(int, int, string, string)>();
    public readonly List<(int x, int y, char mark)> Slots = new List<(int, int, char)>();   // W make · F smelt · K cook · G power_src · E power_use · S station · C chest
    public readonly HashSet<(int x, int y)> Aisles = new HashSet<(int x, int y)>();
    public readonly HashSet<(int x, int y)> Digs = new HashSet<(int x, int y)>();
    public readonly HashSet<(int x, int y)> Cuts = new HashSet<(int x, int y)>();
    public readonly HashSet<(int x, int y)> Walls = new HashSet<(int x, int y)>();
    public readonly HashSet<(int x, int y)> Doors = new HashSet<(int x, int y)>();
    public readonly HashSet<(int x, int y)> MovedFrom = new HashSet<(int x, int y)>();
    public readonly HashSet<(int x, int y)> MovedTo = new HashSet<(int x, int y)>();
    public BasePlanScorecard Scorecard;
    public readonly List<(int x, int y, string text)> Labels = new List<(int, int, string)>();
}

public sealed class PlanCanvas
{
    public readonly int W, H; readonly byte[] _px;
    public PlanCanvas(int w, int h, (byte r, byte g, byte b) bg) { W = w; H = h; _px = new byte[w * h * 3]; Fill(0, 0, w, h, bg); }

    public void Set(int x, int y, (byte r, byte g, byte b) c) { if (x < 0 || y < 0 || x >= W || y >= H) return; int i = (y * W + x) * 3; _px[i] = c.r; _px[i + 1] = c.g; _px[i + 2] = c.b; }
    public void Blend(int x, int y, (byte r, byte g, byte b) c, double a)
    {
        if (x < 0 || y < 0 || x >= W || y >= H) return; int i = (y * W + x) * 3;
        _px[i] = (byte)(_px[i] * (1 - a) + c.r * a); _px[i + 1] = (byte)(_px[i + 1] * (1 - a) + c.g * a); _px[i + 2] = (byte)(_px[i + 2] * (1 - a) + c.b * a);
    }
    public void Fill(int x, int y, int w, int h, (byte r, byte g, byte b) c) { for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) Set(i, j, c); }
    public void FillA(int x, int y, int w, int h, (byte r, byte g, byte b) c, double a) { for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) Blend(i, j, c, a); }
    public void Box(int x, int y, int w, int h, (byte r, byte g, byte b) c, int t = 1)
    {
        Fill(x, y, w, t, c); Fill(x, y + h - t, w, t, c); Fill(x, y, t, h, c); Fill(x + w - t, y, t, h, c);
    }

    // 5×7 font, one byte a row (low 5 bits, bit 4 = the left column)
    static readonly Dictionary<char, byte[]> Font = new Dictionary<char, byte[]>
    {
        ['0'] = new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E }, ['1'] = new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E },
        ['2'] = new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F }, ['3'] = new byte[] { 0x1F, 0x02, 0x04, 0x02, 0x01, 0x11, 0x0E },
        ['4'] = new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 }, ['5'] = new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E },
        ['6'] = new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E }, ['7'] = new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 },
        ['8'] = new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E }, ['9'] = new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C },
        ['A'] = new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 }, ['B'] = new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E },
        ['C'] = new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E }, ['D'] = new byte[] { 0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C },
        ['E'] = new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F }, ['F'] = new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 },
        ['G'] = new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F }, ['H'] = new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 },
        ['I'] = new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E }, ['J'] = new byte[] { 0x07, 0x02, 0x02, 0x02, 0x02, 0x12, 0x0C },
        ['K'] = new byte[] { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 }, ['L'] = new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F },
        ['M'] = new byte[] { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 }, ['N'] = new byte[] { 0x11, 0x11, 0x19, 0x15, 0x13, 0x11, 0x11 },
        ['O'] = new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E }, ['P'] = new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10 },
        ['Q'] = new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D }, ['R'] = new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 },
        ['S'] = new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E }, ['T'] = new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 },
        ['U'] = new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E }, ['V'] = new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04 },
        ['W'] = new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x15, 0x0A }, ['X'] = new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11 },
        ['Y'] = new byte[] { 0x11, 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04 }, ['Z'] = new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F },
        ['-'] = new byte[] { 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00 }, ['.'] = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x0C, 0x0C },
        [':'] = new byte[] { 0x00, 0x0C, 0x0C, 0x00, 0x0C, 0x0C, 0x00 }, ['+'] = new byte[] { 0x00, 0x04, 0x04, 0x1F, 0x04, 0x04, 0x00 },
        [','] = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x0C, 0x04, 0x08 }, ['?'] = new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x00, 0x04 },
        [' '] = new byte[] { 0, 0, 0, 0, 0, 0, 0 },
    };

    public static int TextW(string s, int scale) => s.Length * 6 * scale - scale;

    public void Text(int x, int y, string s, int scale, (byte r, byte g, byte b) c)
    {
        int cx = x;
        foreach (char ch0 in s)
        {
            char ch = char.ToUpperInvariant(ch0);
            if (Font.TryGetValue(ch, out var rows))
                for (int r = 0; r < 7; r++)
                    for (int col = 0; col < 5; col++)
                        if ((rows[r] >> (4 - col) & 1) != 0) Fill(cx + col * scale, y + r * scale, scale, scale, c);
            cx += 6 * scale;
        }
    }

    /// <summary>A label: the text on a dark box, centred at (cx, cy).</summary>
    public void Tag(int cx, int cy, string s, int scale, (byte r, byte g, byte b) fg, (byte r, byte g, byte b) bg)
    {
        int w = TextW(s, scale) + 2 * scale + 2, h = 7 * scale + 2 * scale + 2;
        int x = cx - w / 2, y = cy - h / 2;
        Fill(x, y, w, h, bg); Box(x, y, w, h, fg, 1);
        Text(x + scale + 1, y + scale + 1, s, scale, fg);
    }

    // ------------------------------------------------------------------ PNG

    static uint[] _crc;
    static uint Crc(byte[] b, int off, int len, uint c = 0xFFFFFFFF)
    {
        if (_crc == null)
        {
            _crc = new uint[256];
            for (uint n = 0; n < 256; n++) { uint v = n; for (int k = 0; k < 8; k++) v = (v & 1) != 0 ? 0xEDB88320 ^ (v >> 1) : v >> 1; _crc[n] = v; }
        }
        for (int i = off; i < off + len; i++) c = _crc[(c ^ b[i]) & 0xFF] ^ (c >> 8);
        return c;
    }

    static void BE(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }

    static void Chunk(Stream s, string type, byte[] data)
    {
        BE(s, (uint)data.Length);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
        Buffer.BlockCopy(data, 0, td, 4, data.Length);
        s.Write(td, 0, td.Length);
        BE(s, Crc(td, 0, td.Length) ^ 0xFFFFFFFF);
    }

    public byte[] Png()
    {
        var raw = new byte[H * (W * 3 + 1)];
        for (int y = 0; y < H; y++) { raw[y * (W * 3 + 1)] = 0; Buffer.BlockCopy(_px, y * W * 3, raw, y * (W * 3 + 1) + 1, W * 3); }
        uint a = 1, b = 0;
        foreach (byte v in raw) { a = (a + v) % 65521; b = (b + a) % 65521; }
        byte[] z;
        using (var ms = new MemoryStream())
        {
            ms.WriteByte(0x78); ms.WriteByte(0x01);
            using (var d = new DeflateStream(ms, CompressionLevel.Optimal, true)) d.Write(raw, 0, raw.Length);
            BE(ms, (b << 16) | a);
            z = ms.ToArray();
        }
        using (var o = new MemoryStream())
        {
            o.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            var ih = new MemoryStream(); BE(ih, (uint)W); BE(ih, (uint)H); ih.WriteByte(8); ih.WriteByte(2); ih.WriteByte(0); ih.WriteByte(0); ih.WriteByte(0);
            Chunk(o, "IHDR", ih.ToArray());
            Chunk(o, "IDAT", z);
            Chunk(o, "IEND", new byte[0]);
            return o.ToArray();
        }
    }
}

public static class AIBasePlanPng
{
    public const int Tile = 14, Margin = 34;
    static (byte, byte, byte) C(int r, int g, int b) => ((byte)r, (byte)g, (byte)b);
    static readonly (byte, byte, byte) Black = C(20, 20, 20), White = C(255, 255, 255), Grid5 = C(0, 0, 0);

    public static (byte r, byte g, byte b) TileColor(char c)
    {
        if (AIBasePlanMap.IsMaterial(c)) return C(110, 74, 40);
        switch (c)
        {
            case 'U': return C(150, 105, 60);
            case 'B': return C(165, 120, 75);
            case 'H': case '#': return C(72, 72, 72);
            case 'S': return C(95, 95, 110);
            case 'f': return C(170, 130, 70);
            case '.': return C(238, 224, 196);
            case ',': return C(214, 202, 176);
            case 'd': return C(176, 132, 92);
            case 'p': return C(120, 170, 80);
            case 'g': return C(226, 206, 160);
            case '=': return C(205, 205, 215);
            case 'r': return C(150, 150, 160);
            case '~': return C(70, 130, 225);
            case '^': return C(240, 120, 30);
            case 'D': return C(150, 90, 200);
            case 'N': return C(140, 210, 210);
            case 'W': return C(140, 80, 30);
            case 'C': return C(30, 150, 60);
            case 'K': return C(200, 40, 40);
            case 'T': return C(245, 215, 70);
            case '*': return C(100, 100, 100);
            case 'x': return C(185, 185, 185);
            default: return Black;   // '?' and off the map
        }
    }

    static int Px(PlanSpace s, int x) => Margin + (x - s.Box.x0) * Tile;
    static int Py(PlanSpace s, int y) => Margin + (s.Box.y1 - y) * Tile;

    static PlanCanvas Base(BasePlanGrid g, PlanSpace s, string caption = null, PlanOverlay ov = null)
    {
        var b = s.Box;
        int w = (b.x1 - b.x0 + 1) * Tile + 2 * Margin, h = (b.y1 - b.y0 + 1) * Tile + 2 * Margin;
        var cv = new PlanCanvas(w, h, C(250, 250, 250));
        for (int y = b.y0; y <= b.y1; y++)
            for (int x = b.x0; x <= b.x1; x++)
            {
                var t = (x, y);
                bool cleared = ov != null && (ov.MovedFrom.Contains(t) || ov.Digs.Contains(t));
                char c = cleared ? '.' : g.At(x, y);
                int px = Px(s, x), py = Py(s, y);
                var col = TileColor(c);
                char mark = c;
                g.ObjAt.TryGetValue(t, out var obj);
                if (caption != null && c == 'W' && obj != null)
                {
                    mark = MarkOf(AIBasePlanRules.RowKindByName(obj.id));
                    col = SlotColor(mark);
                }
                if (AIBasePlanMap.IsObject(c) || c == 'N') { cv.Fill(px, py, Tile, Tile, TileColor('.')); cv.Fill(px + 1, py + 1, Tile - 2, Tile - 2, col); }
                else cv.Fill(px, py, Tile, Tile, col);
                if (c == 'x') for (int i = 0; i < Tile; i += 3) cv.Set(px + i, py + i, C(150, 150, 150));
                if (c == 'r') cv.Fill(px, py + Tile / 2 - 1, Tile, 2, C(90, 90, 90));
                if ("WCKTD".IndexOf(c) >= 0)
                    cv.Text(px + (Tile - 5) / 2, py + (Tile - 7) / 2, mark.ToString(), 1, mark == 'G' || mark == 'T' ? Black : White);
                if (caption == null) continue;
                if (c == 'p')
                {
                    cv.Fill(px + 6, py + 6, 2, 6, C(31, 85, 49));
                    cv.Fill(px + 3, py + 4, 4, 3, C(31, 85, 49));
                    cv.Fill(px + 7, py + 3, 4, 3, C(202, 238, 110));
                }
                bool ancient = obj == null ? g.In.AncientWires.Contains(t) : AIFacilityRules.IsAncientWireByName(obj.id);
                bool wire = obj == null ? g.In.Wires.Contains(t) : AIFacilityRules.IsWireByName(obj.id);
                if (!cleared && (ancient || wire) && g.Walkable(x, y))
                {
                    var line = ancient ? C(3, 144, 143) : C(209, 96, 25);
                    cv.Fill(px + 1, py + 1, Tile - 2, Tile - 2, TileColor('.'));
                    cv.Fill(px + 2, py + 6, Tile - 4, 2, line);
                    cv.Fill(px + 5, py + 5, 4, 4, line);
                }
                if (ov?.Scorecard?.BoundaryClosed == true && ov.Scorecard.Access != null &&
                    !ov.Scorecard.Access.Inside.Contains(t) && AIBasePlanSpace.Floor(c))
                    cv.FillA(px, py, Tile, Tile, C(98, 115, 130), 0.34);
            }
        // grid: thin lines every tile, darker every 5 world tiles
        for (int x = b.x0; x <= b.x1 + 1; x++)
        {
            bool five = ((x % 5) + 5) % 5 == 0;
            for (int y = Margin; y < Margin + (b.y1 - b.y0 + 1) * Tile; y++) cv.Blend(Px(s, x), y, Grid5, five ? 0.45 : 0.08);
        }
        for (int y = b.y0; y <= b.y1 + 1; y++)
        {
            bool five = (((y - 1) % 5) + 5) % 5 == 0;   // the line above tile y-1 … the top edge of tile y-1 is the bottom of y
            for (int x = Margin; x < Margin + (b.x1 - b.x0 + 1) * Tile; x++) cv.Blend(x, Py(s, y - 1), Grid5, five ? 0.45 : 0.08);
        }
        // edge coordinates every 5 tiles (the tile's centre)
        for (int x = b.x0; x <= b.x1; x++)
            if (((x % 5) + 5) % 5 == 0)
            {
                string t = x.ToString(CultureInfo.InvariantCulture); int tw = PlanCanvas.TextW(t, 1);
                cv.Text(Px(s, x) + Tile / 2 - tw / 2, Margin - 11, t, 1, Black);
                cv.Text(Px(s, x) + Tile / 2 - tw / 2, Margin + (b.y1 - b.y0 + 1) * Tile + 4, t, 1, Black);
            }
        for (int y = b.y0; y <= b.y1; y++)
            if (((y % 5) + 5) % 5 == 0)
            {
                string t = y.ToString(CultureInfo.InvariantCulture); int tw = PlanCanvas.TextW(t, 1);
                cv.Text(Margin - 4 - tw, Py(s, y) + (Tile - 7) / 2, t, 1, Black);
                cv.Text(Margin + (b.x1 - b.x0 + 1) * Tile + 4, Py(s, y) + (Tile - 7) / 2, t, 1, Black);
            }
        if (caption == null) cv.Text(4, 4, "N UP  X RIGHT", 1, C(90, 90, 90));
        else
        {
            var ink = C(30, 55, 78);
            int width = PlanCanvas.TextW(caption, 1);
            if (width + 10 <= w) cv.Text(5, 6, caption, 1, ink);
            else
            {
                int split = caption.LastIndexOf("   ", caption.Length / 2, StringComparison.Ordinal);
                if (split < 0) split = caption.Length / 2;
                cv.Text(5, 3, caption.Substring(0, split), 1, ink);
                cv.Text(5, 13, caption.Substring(split).TrimStart(), 1, ink);
            }
            if (width + 92 < w) cv.Text(w - 84, 6, "N UP  X RIGHT", 1, C(90, 90, 90));
        }
        return cv;
    }

    static void Landmarks(BasePlanGrid g, PlanSpace s, PlanCanvas cv, bool replay = false)
    {
        var a = g.A;
        // each core · WayPoint object on its own (a world has several WayPoints), only one inside the picture and no bigger than 5×5
        void Around(List<(int x, int y)> t, (byte, byte, byte) col, string tag)
        {
            if (t.Count == 0) return;
            var bx = AIBasePlanMap.Box(t);
            if (bx.x1 - bx.x0 > 4 || bx.y1 - bx.y0 > 4) return;
            if (bx.x0 < s.Box.x0 || bx.x1 > s.Box.x1 || bx.y0 < s.Box.y0 || bx.y1 > s.Box.y1) return;
            int x0 = Px(s, bx.x0), y0 = Py(s, bx.y1), w = (bx.x1 - bx.x0 + 1) * Tile, h = (bx.y1 - bx.y0 + 1) * Tile;
            if (replay)
            {
                foreach (var p in t) cv.FillA(Px(s, p.x), Py(s, p.y), Tile, Tile, col, 0.75);
                if (t.Count != (bx.x1 - bx.x0 + 1) * (bx.y1 - bx.y0 + 1)) return;
                cv.Box(x0, y0, w, h, col, 2);
                int textWidth = PlanCanvas.TextW(tag, 1);
                if (textWidth + 2 <= w)
                    cv.Text(x0 + (w - textWidth) / 2, y0 + (tag == "WP" && h >= Tile * 2 ? 3 : (h - 7) / 2), tag, 1, White);
                return;
            }
            cv.FillA(x0, y0, w, h, col, 0.55); cv.Box(x0, y0, w, h, col, 2);
            cv.Tag(x0 + w / 2, y0 - 8, tag, 1, White, col);
        }
        bool coreSeen = false;
        foreach (var o in a.objects)
        {
            if (o.kind == "core") { Around(o.tiles, C(0, 150, 150), "CORE"); coreSeen = true; }
            else if (replay && o.kind == "statue") Around(o.tiles, C(101, 76, 148), "STATUE");
            else if (o.id == "WayPoint")
            {
                var pads = replay ? o.tiles.FindAll(t => g.Walkable(t.x, t.y)) : o.tiles;
                Around(pads, replay ? C(38, 119, 192) : C(60, 150, 230), "WP");
            }
        }
        if (!coreSeen && a.hasCore) Around(new List<(int x, int y)> { (a.coreX, a.coreY) }, C(0, 150, 150), "CORE");
        int bpx = Px(s, a.baseX), bpy = Py(s, a.baseY);
        cv.Box(bpx, bpy, Tile, Tile, C(220, 0, 120), 2);
        cv.Text(bpx + (Tile - 5) / 2, bpy + (Tile - 7) / 2, "B", 1, C(220, 0, 120));
    }

    public static byte[] Turn1(BasePlanGrid g, PlanSpace s)
    {
        var cv = Base(g, s);
        var room = C(30, 90, 200); var line = C(200, 0, 160); var farm = C(40, 140, 30);
        foreach (var f in s.Farms)
        {
            int x0 = Px(s, f.X0), y0 = Py(s, f.Y1), w = (f.X1 - f.X0 + 1) * Tile, h = (f.Y1 - f.Y0 + 1) * Tile;
            cv.FillA(x0, y0, w, h, farm, 0.12); cv.Box(x0 + 2, y0 + 2, w - 4, h - 4, farm, 2);
        }
        foreach (var r in s.Rooms)
        {
            int x0 = Px(s, r.X0), y0 = Py(s, r.Y1), w = (r.X1 - r.X0 + 1) * Tile, h = (r.Y1 - r.Y0 + 1) * Tile;
            cv.Box(x0, y0, w, h, room, 2);
        }
        foreach (var l in s.Lines)
        {
            int lx0 = Math.Min(l.X0, l.X1), lx1 = Math.Max(l.X0, l.X1), ly0 = Math.Min(l.Y0, l.Y1), ly1 = Math.Max(l.Y0, l.Y1);
            int x0 = Px(s, lx0), y0 = Py(s, ly1), w = (lx1 - lx0 + 1) * Tile, h = (ly1 - ly0 + 1) * Tile;
            cv.FillA(x0, y0, w, h, line, 0.30);
            // a bar on the wall side
            if (l.Back == 'N') cv.Fill(x0, y0, w, 3, line); else if (l.Back == 'S') cv.Fill(x0, y0 + h - 3, w, 3, line);
            else if (l.Back == 'E') cv.Fill(x0 + w - 3, y0, 3, h, line); else cv.Fill(x0, y0, 3, h, line);
        }
        Landmarks(g, s, cv);
        foreach (var f in s.Farms) cv.Tag(Px(s, f.X0) + 20, Py(s, f.Y0) + Tile - 12, f.Id, 2, White, farm);
        foreach (var r in s.Rooms) cv.Tag(Px(s, r.X0) + 20, Py(s, r.Y1) + 12, r.Id, 2, White, room);
        foreach (var l in s.Lines)
        {
            int mx = (l.X0 + l.X1) / 2, my = (l.Y0 + l.Y1) / 2;
            int cx = Px(s, mx) + Tile / 2, cy = Py(s, my) + Tile / 2;
            // the tag sits on the front side of the line, so it never covers the wall
            if (l.Front == 'S') cy += Tile + 4; else if (l.Front == 'N') cy -= Tile + 4; else if (l.Front == 'E') cx += Tile + 10; else cx -= Tile + 10;
            cv.Tag(cx, cy, l.Id, 1, White, line);
        }
        return cv.Png();
    }

    public static (byte, byte, byte) ZoneColor(string kind) =>
        kind == "craft" ? C(240, 140, 30) : kind == "store" ? C(40, 170, 80) : kind == "farm" ? C(150, 220, 60) : kind == "path" ? C(90, 180, 240) : C(160, 160, 160);

    public static char MarkOf(string kind) =>
        kind == "make" ? 'W' : kind == "smelt" ? 'F' : kind == "cook" ? 'K'
        : kind == "power_src" ? 'G' : kind == "power_use" ? 'E'
        : kind == "station" ? 'S' : kind == "chest" ? 'C' : '\0';

    public static (byte, byte, byte) SlotColor(char m) =>
        m == 'W' ? C(140, 80, 30) : m == 'F' ? C(235, 110, 20) : m == 'K' ? C(200, 30, 30) : m == 'C' ? C(20, 130, 50)
        : m == 'G' ? C(220, 175, 20) : m == 'E' ? C(145, 55, 210) : C(120, 60, 160);

    public static byte[] Current(BasePlanGrid g, PlanSpace s, string caption)
    {
        var cv = Base(g, s, caption);
        Landmarks(g, s, cv, true);
        return cv.Png();
    }

    public static byte[] Result(BasePlanGrid g, PlanSpace s, PlanOverlay ov, string caption = null)
    {
        var cv = Base(g, s, caption, ov);
        bool InBox(int x, int y) => BasePlanGrid.InRect(s.Box, x, y);
        foreach (var z in ov.ZoneTiles)
        {
            if (!InBox(z.x, z.y)) continue;
            if (caption != null && !AIBasePlanSpace.Floor(g.At(z.x, z.y)) && !ov.Digs.Contains((z.x, z.y)) && !ov.MovedFrom.Contains((z.x, z.y))) continue;
            cv.FillA(Px(s, z.x), Py(s, z.y), Tile, Tile, ZoneColor(z.kind), z.kind == "path" ? 0.52 : 0.38);
        }
        foreach (var t in ov.Aisles)
            if (InBox(t.x, t.y)) cv.Fill(Px(s, t.x) + Tile / 2 - 2, Py(s, t.y) + Tile / 2 - 2, 4, 4, C(27, 102, 194));
        foreach (var sl in ov.Slots)
        {
            if (!InBox(sl.x, sl.y)) continue;
            int px = Px(s, sl.x), py = Py(s, sl.y);
            cv.Fill(px + 1, py + 1, Tile - 2, Tile - 2, SlotColor(sl.mark));
            cv.Text(px + (Tile - 5) / 2, py + (Tile - 7) / 2, sl.mark.ToString(), 1, sl.mark == 'G' ? Black : White);
            if (ov.MovedTo.Contains((sl.x, sl.y))) cv.Box(px + 2, py + 2, Tile - 4, Tile - 4, C(65, 250, 215));
        }
        foreach (var t in ov.Walls)
        {
            if (!InBox(t.x, t.y)) continue;
            int px = Px(s, t.x), py = Py(s, t.y);
            cv.Fill(px, py, Tile, Tile, C(42, 54, 82));
            cv.Box(px, py, Tile, Tile, C(110, 165, 235), 2);
        }
        foreach (var t in ov.Doors)
        {
            if (!InBox(t.x, t.y)) continue;
            int px = Px(s, t.x), py = Py(s, t.y);
            cv.Fill(px, py, Tile, Tile, C(245, 190, 45));
            cv.Box(px, py, Tile, Tile, C(40, 30, 10), 2);
            var access = ov.Scorecard?.Access;
            if (access != null)
            {
                if (access.Walk(t.x - 1, t.y) && access.Walk(t.x + 1, t.y)) cv.Fill(px, py + 4, Tile, 6, C(255, 229, 136));
                if (access.Walk(t.x, t.y - 1) && access.Walk(t.x, t.y + 1)) cv.Fill(px + 4, py, 6, Tile, C(255, 229, 136));
            }
            cv.Text(px + (Tile - 5) / 2, py + (Tile - 7) / 2, "D", 1, C(30, 20, 10));
        }
        foreach (var t in ov.Digs)
            if (InBox(t.x, t.y)) cv.Box(Px(s, t.x), Py(s, t.y), Tile, Tile, C(244, 201, 19), 2);
        foreach (var t in ov.MovedFrom)
        {
            if (!InBox(t.x, t.y)) continue;
            int px = Px(s, t.x), py = Py(s, t.y);
            cv.Fill(px + 1, py + 1, 6, 2, C(204, 55, 34));
            cv.Fill(px + 1, py + 1, 2, 6, C(204, 55, 34));
        }
        foreach (var t in ov.Cuts)
        {
            if (!InBox(t.x, t.y)) continue;
            int px = Px(s, t.x), py = Py(s, t.y);
            if (caption != null)
            {
                cv.Fill(px + Tile - 5, py + 1, 4, 4, C(230, 0, 126));
                continue;
            }
            cv.FillA(px, py, Tile, Tile, C(255, 80, 160), 0.75);
            cv.Text(px + (Tile - 5) / 2, py + (Tile - 7) / 2, "X", 1, C(120, 0, 60));
        }
        Landmarks(g, s, cv, caption != null);
        foreach (var l in ov.Labels) if (InBox(l.x, l.y)) cv.Tag(Px(s, l.x) + Tile / 2, Py(s, l.y) + Tile / 2, l.text, 1, White, C(40, 40, 40));
        return cv.Png();
    }
}
