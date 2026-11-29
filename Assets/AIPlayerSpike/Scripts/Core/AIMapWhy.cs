// AIMapWhy — why a tile of the walk map (AITravel.State.Map) was last seen blocked (mapwhy, 2026-11-25 막힘까닭 설계 design.md). Unity-free
// (core-tests MW).
//
// The walk map keeps one bool a tile (walkable or blocked). Beside it, for a blocked tile, the reason it was blocked when this member last saw
// it: an object (anything with a collider BlockedInView counts — a chest, a station, someone's door, a tree), only critters, or the tile's layers
// (a wall, a big root, lava, water, a pit, another layer that is not walkable). One place makes it — AITravel.ObserveView, from the values it
// reads anyway (Classify). The file keeps it as one letter a tile in the order of xy / walk (WriteChar / WhyAt); an old file (no "why", or one of
// another length) reads every blocked tile as Unknown.
//
// The planner (AITunnel PlanBatch.ReadFact, the mapwhy switch on with crossfill on) prices an out-of-view tile remembered blocked whose layers
// read walkable now as a fill (AIFillCross.StaleCost) when its reason was one the layers show (OpensStale: water, pit, lava, wall, big root —
// gone since, as the layers say now) or critters (they move; 사용자 결정 Q1·Q2 2026-11-25); an object, another layer or Unknown keeps it shut.
using System.Collections.Generic;

public static class AIMapWhy
{
    // the codes (a byte: the memory's dictionary value, the SQLite column of step E later). Unknown = 0: not known (an old memory) — the default
    public const byte Unknown = 0, Object = 1, Critter = 2, Wall = 3, Root = 4, Lava = 5, Water = 6, Pit = 7, Other = 8, Walk = 9;
    public const int LavaTileset = 3;   // the game's lava: a water layer of tileset 3 (AIFillCross.LavaTileset)
    const string Letters = "?OCXRLWPG.";   // by code; none of them is escaped in JSON

    /// <summary>Design 1-2: the reason of one tile from what ObserveView read. walk: the map's value; objectThere: a blocking object on the tile
    /// that is not my walk door; critterOnly: only critters there (AIObjects.CritterOnly); the rest: the tile's layers (AITileReader.Cell). An
    /// object first (said Object even over water: the shut side), then the planner's order (wall, big root, water / lava, pit).</summary>
    public static byte Classify(bool walk, bool objectThere, bool critterOnly, bool hasWall, bool hasRoot, bool topWater, int topTileset, bool topPit)
    {
        if (walk) return Walk;
        if (objectThere) return critterOnly ? Critter : Object;
        if (hasWall) return Wall;
        if (hasRoot) return Root;
        if (topWater) return topTileset == LavaTileset ? Lava : Water;
        if (topPit) return Pit;
        return Other;
    }

    /// <summary>The file letter of a code ('?' for an unknown code).</summary>
    public static char Letter(byte code) => code < Letters.Length ? Letters[code] : '?';
    /// <summary>The code of a file letter (Unknown for a letter not known).</summary>
    public static byte Code(char c) { int i = Letters.IndexOf(c); return i < 0 ? Unknown : (byte)i; }
    /// <summary>A blocked tile's reason (Object .. Other); false for Unknown, Walk and anything else.</summary>
    public static bool IsBlockedReason(byte code) => code >= Object && code <= Other;

    /// <summary>The saved letter of a tile (SaveImpl, in the map's order): '.' walkable, else the reason's letter ('?' none kept).</summary>
    public static char WriteChar(bool walk, byte code) => walk ? '.' : IsBlockedReason(code) ? Letter(code) : '?';

    /// <summary>The file's "why" is used only when it has one letter for every walk value (an old file: "" or null; a cut file: another length).</summary>
    public static bool Usable(string why, int walkCount) => why != null && why.Length == walkCount && walkCount > 0;
    /// <summary>The reason of the i-th tile of a file (Fill): Unknown for a walkable tile, an unusable "why", or a letter that is no blocked reason.</summary>
    public static byte WhyAt(string why, bool[] walk, int i)
    {
        if (walk == null || i < 0 || i >= walk.Length || walk[i] || !Usable(why, walk.Length)) return Unknown;
        byte k = Code(why[i]);
        return IsBlockedReason(k) ? k : Unknown;
    }

    /// <summary>Design 3-1: what one look at a tile does to the reasons (the map's own change is the caller's, as before). The look always wins:
    /// walkable → its reason goes; blocked → its reason is this one (a reason that is no blocked reason: dropped, Unknown). True when the
    /// reasons changed (the caller marks the file dirty: saved, nothing else recomputed).</summary>
    public static bool Note<T>(Dictionary<T, byte> why, T key, bool walk, byte code)
    {
        if (walk || !IsBlockedReason(code)) return why.Remove(key);
        if (why.TryGetValue(key, out byte old) && old == code) return false;
        why[key] = code;
        return true;
    }

    /// <summary>사용자 결정 2026-11-25 (Q1 (나) "애초에 막힘이 아니잖아 뚫을 수 있는데", Q2 (나)): an out-of-view tile remembered blocked whose
    /// layers read walkable now opens (priced as a fill) when its reason was water, a pit, lava, a wall, a big root (layers, gone as the layers say
    /// now) or critters (they move). An object (not seen in the layers), another layer and Unknown (an old memory) stay shut.</summary>
    public static bool OpensStale(byte code) => code == Water || code == Pit || code == Lava || code == Wall || code == Root || code == Critter;
}
