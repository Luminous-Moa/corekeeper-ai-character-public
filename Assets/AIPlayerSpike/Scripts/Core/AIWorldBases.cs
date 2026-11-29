// AIWorldBases — the world's bases (사용자 결정 2026-11-13: "기지는 무조건 공용이어야 해", "기지를 여러개 설정할 수 있어야
// 해. 코어가 베이스겠지만 파밍용 전초기지나 이런게 생길수도 있어서", "전초기지 설정같은거 자연어로도 가능하지?"):
// one main base — the tile the host set, else the core (0,0) — and any number of outposts, one set per world (not per
// member). Kept in <persistentDataPath>/AIPlayers/<world>/bases.json (AIBase). The first time a world is read without that
// file, the main base is the latest base the host set in any member's memory.json of that world (the per-member base of
// before), so a member that is not on now counts too. Unity-free: Tools/core-tests BaseCraftTests (BC2).
// - main: AIBase.BaseTile · BaseText · BaseDist · AtBase · ArrivedAtBase · BaseStand (going home, the idle work, a take's base chests in
//   reach at the core; a store's base chests are the main base's range with no arrival — AIInventory.BaseWhereChest · AtBaseFor).
// - a place without where (and place where base): the base the member stands in (main or outpost, within
//   StandRadius = AIShareRules.BaseChestRadius), else the main base (StandingBase).
// - changed only by the host: /ai base … (AIBase.Command) or the upper LLM's "base" answer field while that answer
//   follows or ends a host instruction (AIWorldBaseRules.OrderFor); recorded by "호스트".
using System;
using System.Collections.Generic;
using System.Globalization;

public sealed class WorldBaseEntry
{
    public int X, Y;
    public long Unix;
    public string By = "";
}

// 검수 review-3 H3: the remembered chests a walk found no route to lately. The 'a base chest may have room' judgements (make a chest,
// place one) leave them out for NoRouteSeconds — a never-opened chest behind a wall (another's, now that every chest in a base counts)
// would else stop the member from ever making or placing its own. A route found again clears it.
public sealed class ChestRouteBook
{
    public const float NoRouteSeconds = 180f;
    readonly Dictionary<(int x, int y), float> _at = new Dictionary<(int, int), float>();
    public void NoRoute(int x, int y, float now) { _at[(x, y)] = now; if (_at.Count > 256) _at.Clear(); }
    public void Route(int x, int y) => _at.Remove((x, y));
    public bool Recent(int x, int y, float now) => _at.TryGetValue((x, y), out float t) && now - t < NoRouteSeconds;
    // a base chest that may still take things: not found without a route lately, and never opened or with a free slot
    public bool MayHaveRoom(int x, int y, long openedUnix, int free, float now) => !Recent(x, y, now) && (openedUnix == 0 || free > 0);
    public void Clear() => _at.Clear();
}

public sealed class AIWorldBaseSet
{
    public const int Version = 1;
    public const string FileName = "bases.json";
    public const string MainId = "base";             // the main base's id: the place identifier "base"
    public const float OutpostSameR = 10f;           // an outpost asked for within this of one: that one (two members answering one host line)
    public bool MainSet;
    public WorldBaseEntry Main = new WorldBaseEntry();
    public readonly List<WorldBaseEntry> Outposts = new List<WorldBaseEntry>();

    // an outpost's id: the place identifier of its tile (goto / place where, the base answer's at)
    public static string OutpostId(int x, int y) => $"tile:{x},{y}";

    public (bool set, int x, int y, long unix) MainBase() => MainSet ? (true, Main.X, Main.Y, Main.Unix) : (false, 0, 0, 0L);

    // the main base first (exactly one: the core, by "", when the host set none), then the outposts in the order added
    public List<(string id, bool main, int x, int y, long unix, string by)> List()
    {
        var l = new List<(string, bool, int, int, long, string)>();
        l.Add(MainSet ? (MainId, true, Main.X, Main.Y, Main.Unix, Main.By ?? "") : (MainId, true, 0, 0, 0L, ""));
        foreach (var o in Outposts) l.Add((OutpostId(o.X, o.Y), false, o.X, o.Y, o.Unix, o.By ?? ""));
        return l;
    }

    // false: the main base is there already (nothing changed)
    public bool SetMain(int x, int y, long unix, string by)
    {
        if (MainSet && Main.X == x && Main.Y == y) return false;
        MainSet = true; Main = new WorldBaseEntry { X = x, Y = y, Unix = unix, By = by ?? "" };
        return true;
    }

    public bool ClearMain()
    {
        if (!MainSet) return false;
        MainSet = false; Main = new WorldBaseEntry();
        return true;
    }

    // null when an outpost lies within OutpostSameR already (near: that one)
    public WorldBaseEntry AddOutpost(int x, int y, long unix, string by, out WorldBaseEntry near)
    {
        near = NearestOutpost(x, y, OutpostSameR);
        if (near != null) return null;
        var e = new WorldBaseEntry { X = x, Y = y, Unix = unix, By = by ?? "" };
        Outposts.Add(e);
        return e;
    }

    // the nearest outpost within maxR (float.MaxValue: any), or null
    public WorldBaseEntry NearestOutpost(float x, float y, float maxR)
    {
        WorldBaseEntry best = null; float bd = float.MaxValue;
        foreach (var o in Outposts)
        {
            float d = Dist(x, y, o.X, o.Y);
            if (d <= maxR && d < bd) { bd = d; best = o; }
        }
        return best;
    }

    public bool RemoveOutpost(WorldBaseEntry e) => e != null && Outposts.Remove(e);

    // 합본 실기 결함 5 (2026-11-13, '기지는 월드 공용, 본 기지+전초기지'): (px, py) lies in one of the world's bases — the main base (the
    // core when the host set none) or an outpost — within r. AIBase.BaseChests counts a remembered chest as a base chest by this (who
    // placed it does not matter), the same rule as the shared side's AIShare.InSharedBase (BaseChestRadius round any base).
    // 기지 자원 동기화 K2a (R7): each base by the shared side's one judgement (AIShareBases.InBase)
    public bool InAnyBase(float px, float py, float r)
    {
        var mb = MainBase();
        if (AIShareBases.InBase(new ShareBase(MainId, true, mb.x, mb.y), px, py, r)) return true;
        foreach (var o in Outposts) if (AIShareBases.InBase(new ShareBase("", false, o.X, o.Y), px, py, r)) return true;   // share-review-k2 G4: no id made per call (the radius rule needs none; areas are the main base's, 10-1)
        return false;
    }
    public List<T> InBases<T>(IEnumerable<T> items, Func<T, (float x, float y)> at, float r)
    {
        var l = new List<T>();
        if (items != null) foreach (var it in items) { var p = at(it); if (InAnyBase(p.x, p.y, r)) l.Add(it); }
        return l;
    }

    // The base a member standing at (px, py) is in: the nearest base (main or outpost) within r of it, else the main base.
    // 기지범위-판정-통일 (2026-11-26): AIShareBases.IndexAt's rule itself (a tile of the main base's range is the main base, C8 검수 L7;
    // else the nearest within r, the main base on a tie) — no copy of it here
    public (string id, bool main, int x, int y) StandingBase(float px, float py, float r)
    {
        var mb = MainBase();
        var l = new List<ShareBase>(1 + Outposts.Count) { new ShareBase(MainId, true, mb.x, mb.y) };
        foreach (var o in Outposts) l.Add(new ShareBase(OutpostId(o.X, o.Y), false, o.X, o.Y));
        var b = l[Math.Max(0, AIShareBases.IndexAt(l, px, py, r))];
        return (b.Id, b.Main, b.X, b.Y);
    }

    public static string MainText(bool set, int x, int y, string by) => set ? $"({x},{y}), {(string.IsNullOrEmpty(by) ? "호스트" : by)}가 정함" : "코어 구역 귀환 지점 (0,0), 기본값";
    public string MainText() => MainText(MainSet, Main.X, Main.Y, Main.By);

    // 기지 선택 (2026-11-26, 사용자 결정 "기지를 선택할 수 있게 해줘" · "같이 하자"): (px, py) lies in the base a store / take where picked
    // (AIBasePick: the main base, or the outpost at that tile) within r, by the same per-base rule as InAnyBase. known false: no such
    // outpost now (the pick names a base that is not one)
    public bool InPickedBase(bool main, int ox, int oy, float px, float py, float r, out bool known)
    {
        known = true;
        if (main) { var mb = MainBase(); return AIShareBases.InBase(new ShareBase(MainId, true, mb.x, mb.y), px, py, r); }
        foreach (var o in Outposts) if (o.X == ox && o.Y == oy) return AIShareBases.InBase(new ShareBase(OutpostId(o.X, o.Y), false, o.X, o.Y), px, py, r);
        known = false; return false;
    }

    // "본 기지 (x,y), 호스트가 정함 · 전초기지 2곳: (x,y), (x,y)"
    public string Text()
    {
        string s = "본 기지 " + MainText();
        if (Outposts.Count == 0) return s + " · 전초기지 없음";
        var l = new List<string>();
        foreach (var o in Outposts) l.Add($"({o.X},{o.Y})");
        return s + $" · 전초기지 {Outposts.Count}곳: " + string.Join(", ", l);
    }

    public string Write()
    {
        var parts = new List<string>();
        foreach (var o in Outposts) parts.Add(Entry(o));
        return "{\"version\":" + Version + ",\"main\":" + (MainSet ? Entry(Main) : "null") + ",\"outposts\":[" + string.Join(",", parts) + "]}";
    }
    private static string Entry(WorldBaseEntry e) => $"{{\"x\":{e.X},\"y\":{e.Y},\"set\":{e.Unix.ToString(CultureInfo.InvariantCulture)},\"by\":{ExpJson.S(e.By ?? "")}}}";

    public static bool TryRead(string text, out AIWorldBaseSet set)
    {
        set = new AIWorldBaseSet();
        if (string.IsNullOrWhiteSpace(text)) return false;
        Dictionary<string, object> d;
        try { d = ExpJson.Parse(text) as Dictionary<string, object>; } catch { return false; }
        if (d == null || !(d.TryGetValue("version", out var v) && v is double ver && ver == Version)) return false;
        if (d.TryGetValue("main", out var mv) && mv is Dictionary<string, object> m)
        {
            if (!ReadEntry(m, out var e)) return false;
            set.MainSet = true; set.Main = e;
        }
        if (d.TryGetValue("outposts", out var ov))
        {
            if (!(ov is List<object> ol)) return false;
            foreach (var x in ol)
            {
                if (!(x is Dictionary<string, object> od) || !ReadEntry(od, out var e)) { set = new AIWorldBaseSet(); return false; }
                set.Outposts.Add(e);
            }
        }
        return true;
    }
    private static bool ReadEntry(Dictionary<string, object> m, out WorldBaseEntry e)
    {
        e = null;
        if (!(m.TryGetValue("x", out var xv) && xv is double x && x == Math.Floor(x)) || !(m.TryGetValue("y", out var yv) && yv is double y && y == Math.Floor(y))) return false;
        e = new WorldBaseEntry { X = (int)x, Y = (int)y, Unix = ExpJson.GetL(m, "set"), By = ExpJson.GetS(m, "by") };
        return true;
    }

    // The first read of a world with no bases.json: the main base is the latest base the host set as any member's memory
    // says (the rule of the shared base before, AIShareRules.SharedBase); none: the core. No outposts.
    public static AIWorldBaseSet FromMembers(IEnumerable<(bool set, string by, int x, int y, long unix)> bases)
    {
        var s = new AIWorldBaseSet();
        bool found = false; long best = long.MinValue;
        if (bases != null)
            foreach (var b in bases)
                if (b.set && b.by == "호스트" && (!found || b.unix > best))
                {
                    found = true; best = b.unix;
                    s.MainSet = true; s.Main = new WorldBaseEntry { X = b.x, Y = b.y, Unix = b.unix, By = b.by };
                }
        return s;
    }

    // A member's memory.json (AIMemory.Data as JsonUtility writes it): baseSet, baseXY, baseBy, baseSeen. false: unreadable.
    public static bool MemberBase(string memoryJson, out (bool set, string by, int x, int y, long unix) b)
    {
        b = (false, "", 0, 0, 0L);
        Dictionary<string, object> d;
        try { d = string.IsNullOrEmpty(memoryJson) ? null : ExpJson.Parse(memoryJson) as Dictionary<string, object>; } catch { return false; }
        if (d == null) return false;
        bool set = ExpJson.GetI(d, "baseSet") != 0;
        int x = 0, y = 0;
        if (d.TryGetValue("baseXY", out var xyv) && xyv is List<object> xy && xy.Count == 2 && xy[0] is double bx && xy[1] is double by) { x = (int)bx; y = (int)by; }
        else set = false;
        b = (set, ExpJson.GetS(d, "baseBy"), x, y, ExpJson.GetL(d, "baseSeen"));
        return true;
    }

    private static float Dist(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
}

// 기지 선택 (2026-11-26, 사용자 결정 "기지를 선택할 수 있게 해줘", 꺼내기도 "같이 하자"): a store / take where that picks one of the world's
// bases — "base:main" (the main base) or "base:tile:x,y" (the outpost at that tile; its place id is AIWorldBaseSet.OutpostId). Only that
// base's chests are used (a store: its role chests when sorting decides there); no room / none of the item there: no other base, the
// step ends blocked with the reason. Kept apart from "base" (a store: the main base's range, with its take / place / make lines when no
// room — 보관base-통합; a take: the chest in reach at the core, design #11) and "base:area:x,y,s" (an area of the base context): neither
// parses here. The upper LLM sees the ids in inventory_actions.chest_ids.
public static class AIBasePick
{
    public const string Main = "base:main";
    const string OutpostHead = "base:tile:";
    public static string Outpost(int x, int y) => $"{OutpostHead}{x},{y}";
    public static string Of(string worldBaseId, int x, int y) => worldBaseId == AIWorldBaseSet.MainId ? Main : Outpost(x, y);
    // true: where picks a base (main, or the outpost tile x, y)
    public static bool Parse(string where, out bool main, out int x, out int y)
    {
        main = false; x = y = 0;
        if (where == Main) { main = true; return true; }
        if (where == null || !where.StartsWith(OutpostHead, StringComparison.Ordinal)) return false;
        var p = where.Substring(OutpostHead.Length).Split(',');
        return p.Length == 2 && int.TryParse(p[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out x) && int.TryParse(p[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out y);
    }
    public static bool Is(string where) => Parse(where, out _, out _, out _);
    // the base's words: "본 기지 (x,y)" / "전초기지 (x,y)"
    public static string Name(bool main, int x, int y) => (main ? "본 기지" : "전초기지") + $" ({x},{y})";
    // the inventory_actions.chest_ids desc of a pick (dist: tiles from the member)
    // 검수 사소 5: the role-chest note on the main base only (an outpost is not sorted)
    public static string Desc(bool main, int x, int y, int dist) => $"{Name(main, x, y)} {dist}칸 — 이 기지의 상자만 씀{(main ? "(보관은 상자 정리 중이면 용도 상자)" : "")}. 넣을 자리나 꺼낼 물건이 없으면 다른 기지로 넘기지 않고 막힘으로 끝남";
    // 검수 사소 4: why a store picking a base got no chest row, as far as the code knows (AIBrain.CraftScript reads the facts, StoreBlockOf
    // picks the words): the base gone, no chest known there, no role chest for the bag (the main base sorted), room but no known way, no room
    public enum StoreBlock { NoRoom, NoWay, NoChest, Gone, NoRole }
    // known: the pick is a world base now; chests: known chests in it; rolesDecide · rolePicks: the main base's roles decide (sorting on) and
    // the role chests they give for the bag; roomNoWay: a chest there that may have room (not seen full) has no known way
    // 재검수 사소 D: roleWhy — why the roles gave no chest (AIStoreRoute.RoleMissWhy: no role chest / seen full / no way), said instead of a
    // plain 'no role chest'
    public static StoreBlock StoreBlockOf(bool known, int chests, bool rolesDecide, int rolePicks, bool roomNoWay, StoreBlock roleWhy = StoreBlock.NoRole)
        => !known ? StoreBlock.Gone : chests == 0 ? StoreBlock.NoChest : rolesDecide && rolePicks == 0 ? roleWhy : roomNoWay ? StoreBlock.NoWay : StoreBlock.NoRoom;
    // the blocked step's words (AICraftScript: '넣을 상자 없음 — …' / '꺼낼 상자 없음 — …')
    public static string StoreWhy(bool main, int x, int y, StoreBlock why = StoreBlock.NoRoom)
    {
        string n = Name(main, x, y);
        string what = why == StoreBlock.Gone ? $"고른 {n}이(가) 지금 기지가 아님"
            : why == StoreBlock.NoChest ? $"고른 {n}에 아는 상자 없음"
            : why == StoreBlock.NoRole ? $"고른 {n}에 가방 물건을 받을 용도 상자 없음"
            : why == StoreBlock.NoWay ? $"고른 {n}의 상자에 자리는 있어 보이나 아는 길 없음"
            : $"고른 {n}의 상자에 넣을 자리 없음";
        return what + "(다른 기지로 넘기지 않음)";
    }
    public static string TakeWhy(bool main, int x, int y) => $"고른 {Name(main, x, y)}의 아는 상자에 없음(다른 기지에서 찾지 않음)";
    public const string UnknownWhy = "고른 기지가 없음(지금 있는 기지는 inventory_actions.chest_ids의 base:main·base:tile:x,y)";
}

// 제작쪽 검수 1 S4: reading a world's bases with the file operations given (AIBase passes System.IO; core-tests a fake). The
// file operations throw on an IO failure (a locked file, …): then Load gives null — the caller keeps nothing, saves nothing
// (the file on disk is never written over) and reads again later. A file that reads but does not parse is kept as
// path.bad and the bases are filled again from the members; a bases.json missing beside a whole path.tmp (a save cut between
// its two moves) is that tmp.
public sealed class AIWorldBaseFiles
{
    public Func<string, bool> Exists;
    public Func<string, string> Read;
    public Action<string, string> Move;                       // from, to (the target replaced)
    public Func<List<(string name, string text)>> Members;     // every member folder's memory.json text of the world
    public Action<AIWorldBaseSet> Save;                        // writes path atomically
    public Action<string> Log;
}
public static class AIWorldBaseLoad
{
    // 기준판 합본 확인 B1 (2026-11-13): one member folder's memory text for the first fill. The writers replace memory.json
    // through memory.json.tmp (delete then move) or keep memory.json.old (AIRecords): in that short gap, or after a crash
    // that left only one of them, memory.json is missing — the whole other file is read instead. A folder with no memory
    // file at all (a member that never saved) gives null (skipped). strict: a memory file that is there but does not read
    // or parse now throws (the fill waits and reads again, so the host's base is not lost for good); not strict (after
    // several tries) it is skipped and said in the log.
    public static readonly string[] MemoryFiles = { "memory.json", "memory.json.tmp", "memory.json.old" };
    public static string MemberMemory(string dir, Func<string, bool> exists, Func<string, string> read, bool strict, Action<string> log = null)
    {
        bool any = false; string why = "";
        foreach (var name in MemoryFiles)
        {
            string f = System.IO.Path.Combine(dir, name);
            if (!exists(f)) continue;
            any = true;
            string text;
            try { text = read(f); }
            catch (Exception e) { if (strict) throw; why = $"{name}: {e.GetType().Name}"; continue; }
            if (AIWorldBaseSet.MemberBase(text, out _)) return text;
            why = $"{name}: not whole JSON";
        }
        if (!any) return null;
        if (strict) throw new System.IO.IOException($"member memory in {dir} not readable now ({why})");
        log?.Invoke($"BASE: member memory in {dir} skipped for the first fill — not readable after several tries ({why})");
        return null;
    }

    public static AIWorldBaseSet Load(string path, AIWorldBaseFiles io)
    {
        try
        {
            bool hadFile = false;
            if (io.Exists(path))
            {
                if (AIWorldBaseSet.TryRead(io.Read(path), out var set)) { io.Log?.Invoke($"BASE: world bases read from {path}: {set.Text()}"); return set; }
                io.Move(path, path + ".bad"); hadFile = true;
                io.Log?.Invoke($"BASE: world bases file {path} unreadable; kept as {path}.bad");
            }
            if (io.Exists(path + ".tmp") && AIWorldBaseSet.TryRead(io.Read(path + ".tmp"), out var fromTmp))
            {
                io.Move(path + ".tmp", path);
                io.Log?.Invoke($"BASE: world bases read from {path}.tmp (a save cut short): {fromTmp.Text()}");
                return fromTmp;
            }
            // 제작쪽 BaseFact 정리 (2026-11-13): the members' memory.json seeds the bases only the very first time (no bases.json
            // ever). Once the world had its own file, a member's old record (a removal clears none of them) must not bring an
            // old host base back: a lost file is the core, said in the log.
            if (hadFile || io.Exists(path + ".bad"))
            {
                var core = new AIWorldBaseSet();
                io.Log?.Invoke($"BASE: world bases of {path} lost (kept as .bad, no whole .tmp); the core (0,0) — not filled from the members' memory (old host bases would come back)");
                io.Save(core);
                return core;
            }
            var bases = new List<(bool set, string by, int x, int y, long unix)>(); var from = new List<string>();
            var members = io.Members();
            foreach (var m in members)
            {
                if (!AIWorldBaseSet.MemberBase(m.text, out var b)) continue;
                bases.Add(b);
                if (b.set) from.Add($"{m.name} ({b.x},{b.y}) {b.by}");
            }
            var s = AIWorldBaseSet.FromMembers(bases);
            io.Log?.Invoke($"BASE: world bases first read from {bases.Count} member memory file(s) [{string.Join("; ", from)}]: {s.Text()}");
            io.Save(s);
            return s;
        }
        catch (Exception e)
        {
            io.Log?.Invoke($"BASE: world bases of {path} not read ({e.GetType().Name}: {e.Message}); the core for now, nothing kept or saved, read again later");
            return null;
        }
    }
}

// Where a base action of the upper LLM's answer is (its "at"): the host (default, also here / 여기 — the host's words' here:
// where the host stood when the instruction came, 검수 1 S1 · S2), this member (me — only when the host pointed at the member),
// the core, a tile (tile:x,y or a place identifier with a tile: station: / chest: / pot: / ore: / water:) or a person by name
// (p:<name> or the bare name: the host or a member).
public sealed class BaseAt
{
    public string Kind = "host";   // host me core tile name
    public int X, Y;
    public string Name = "";
    public string Text => Kind == "tile" ? AIWorldBaseSet.OutpostId(X, Y) : Kind == "name" ? Name : Kind;
}

public static class AIWorldBaseRules
{
    public const string MoveMain = "move_main", AddOutpost = "add_outpost", RemoveOutpost = "remove_outpost";
    public static readonly string[] Actions = { MoveMain, AddOutpost, RemoveOutpost };
    public static bool IsAction(string d) => Array.IndexOf(Actions, d) >= 0;

    // The host instruction a base action of this answer comes from: the latest one when the answer's "order" follows or
    // ends it (the report carried it: AIPlanRules.OrderApplies), else an earlier one the answer's "orders" follows or ends;
    // it must be open when the answer comes (an instruction closed before is not a new request). null: none — the base
    // action is not applied (the AI never sets a base by itself).
    // 검수 2 N2 (#4 '여기 전초기지로 하자', #5 '구리 캐 와'; the answer order follow (#5), orders {4: done}, base): of the
    // instructions the answer follows or ends, the first whose words are about a base (TalksOfBase) — the latest first, then the
    // earlier ones as the answer names them; none about a base: the first of them (Gate then says why not)
    // K1 실기 결함 2 (nl-two2 t=1920.7: report #9 carried #5 '전초기지 더해'; the answer add_outpost + order done; #6 came meanwhile, so
    // 'done' named no instruction and the base action was dropped — the LLM had to say it again): an answer with base actions that
    // follows or ends some instruction (order or an orders entry follow / done) while none of those it names is about a base takes
    // the latest open host instruction the report carried (id ≤ reqOrderSeq) whose words are about a base and that no base action was
    // applied for yet (applied: OrderKey, the same set Gate reads) — once per instruction and across members as before (Gate).
    public static HostOrder OrderFor(string order, IDictionary<int, string> orders, AIHostOrders list, int reqOrderSeq, ICollection<string> applied = null)
    {
        if (list == null) return null;
        var cands = new List<HostOrder>();
        var latest = list.Latest;
        bool claims = Accepts(order);
        if (latest != null && latest.Open && AIPlanRules.OrderApplies(reqOrderSeq, latest.Id) && Accepts(order)) cands.Add(latest);
        if (orders != null)
            foreach (var kv in orders)
            {
                if (Accepts(kv.Value)) claims = true;
                var o = list.Find(kv.Key);
                if (o != null && o != latest && o.Open && AIPlanRules.EarlierOrderApplies(o.Id, reqOrderSeq) && Accepts(kv.Value) && !cands.Contains(o)) cands.Add(o);
            }
        foreach (var o in cands) if (TalksOfBase(o.Text)) return o;
        if (claims)
        {
            // 검수 review-k3 G1: never an instruction this very answer puts off or drops (orders {5: defer}; order defer of the report's
            // latest), nor one already put off (미룸) — only an open one being taken (받음 / 따름 / 막힘)
            var refused = new HashSet<int>();
            if (orders != null) foreach (var kv in orders) if (PutsOff(kv.Value)) refused.Add(kv.Key);
            if (PutsOff(order) && reqOrderSeq > 0) refused.Add(reqOrderSeq);
            HostOrder best = null;
            foreach (var o in list.OpenAll())
                if (o != null && o.State != "미룸" && !refused.Contains(o.Id) && AIPlanRules.EarlierOrderApplies(o.Id, reqOrderSeq) && TalksOfBase(o.Text) && (applied == null || !applied.Contains(OrderKey(o))) && (best == null || o.Id > best.Id)) best = o;
            if (best != null) return best;
        }
        return cands.Count > 0 ? cands[0] : null;
    }
    private static bool Accepts(string v) { string st = AIPlanRules.OrderState(v); return st == "따름" || st == "끝남"; }
    private static bool PutsOff(string v) { string st = AIPlanRules.OrderState(v); return st == "미룸" || st == "포기"; }   // 검수 G1: defer / drop

    // 검수 1 B3 (review-1.md 탐침 D: the same open instruction followed again from another place added a second outpost): the
    // words that make a host instruction one about a base — the same pattern as the bridge's brief rule for the base answer
    // field (Tools/ai-bridge/select-brief.mjs dropRules 'b.base'; core-tests BC2 checks they are the same)
    public const string BaseWordPattern = "기지|전초|거점|본진|base|outpost";
    public static bool TalksOfBase(string text) => !string.IsNullOrEmpty(text) && System.Text.RegularExpressions.Regex.IsMatch(text, BaseWordPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    // one host instruction: its words and the host's line it came from (검수 2 N1: HostOrder.Line, the same for every member
    // an @모두 line went to — At is read per member and differs by tens of ms); At only when the line is not known
    public static string OrderKey(HostOrder o) => o == null ? "" : !string.IsNullOrEmpty(o.Line) ? $"{o.Text}|{o.Line}" : $"{o.Text}|{o.At.ToString("F2", CultureInfo.InvariantCulture)}";
    // Whether the base actions of an answer may change the world's bases: from = OrderFor's instruction; applied = the
    // instructions (OrderKey) base actions were applied for already, by any member. null: yes; else why not (the next
    // report's last_answer_rejected). One host instruction changes the bases once.
    public static string Gate(HostOrder from, ICollection<string> applied)
    {
        if (from == null) return "base(기지 행동)는 호스트가 말한 지시를 이 답의 order·orders로 follow나 done으로 둘 때만 적용 — 이번 답은 그렇지 않아 기지를 바꾸지 않음";
        string t = from.Text ?? "";
        if (t.Length > 60) t = t.Substring(0, 60) + "…";
        if (!TalksOfBase(from.Text)) return $"따르는 호스트 지시 #{from.Id} '{t}'에 기지 말(기지·전초·거점·본진)이 없음 — 기지 행동은 기지를 정하라는 호스트 지시에만 적용해 바꾸지 않음";
        if (applied != null && applied.Contains(OrderKey(from))) return $"호스트 지시 #{from.Id} '{t}'로 이미 기지를 바꿈 — 한 지시에 한 번만 적용해 이번 기지 행동은 바꾸지 않음";
        return null;
    }

    public static bool ParseAt(string at, out BaseAt r, out string err)
    {
        r = new BaseAt(); err = null;
        string s = (at ?? "").Trim();
        string low = s.ToLowerInvariant();
        if (s == "" || low == "null" || low == "host" || s == "호스트" || low == "here" || s == "여기") return true;   // 검수 1 S1: the host's "여기"
        if (low == "me" || low == "self" || s == "나" || s == "내 자리" || s == "너" || s == "네 자리") { r.Kind = "me"; return true; }
        if (low == "core" || s == "코어") { r.Kind = "core"; return true; }
        if (low.StartsWith("p:", StringComparison.Ordinal)) { r.Kind = "name"; r.Name = s.Substring(2).Trim(); if (r.Name == "") { err = $"'{s}' — p:<이름> 꼴이 아님"; return false; } return true; }
        if (s.IndexOf(':') > 0)
        {
            if (!AIPlaces.Parse(s, out var pr, out string perr)) { err = perr; return false; }
            if (!pr.HasTile) { err = $"'{s}' — 칸이 있는 장소가 아님(tile:x,y·places의 식별자·core·host·here·me·이름)"; return false; }
            r.Kind = "tile"; r.X = pr.X; r.Y = pr.Y; return true;
        }
        r.Kind = "name"; r.Name = s.TrimStart('@'); return true;
    }

    // One base action's change, as the host's /ai base would make it. at = the resolved tile. removeR: how far from at an
    // outpost may be to be the one removed (the host's command: any; the answer: StandRadius). Returns the words of what
    // changed (null: nothing changed, why says so).
    public static string Apply(AIWorldBaseSet set, string act, int x, int y, bool core, long unix, string by, float removeR, out string why, out bool changed)
    {
        why = null; changed = false;
        switch (act)
        {
            case MoveMain:
                if (core) { changed = set.ClearMain(); if (!changed) why = "본 기지가 이미 귀환 지점 (0,0)"; return changed ? "본 기지를 코어 구역 귀환 지점 (0,0)으로 되돌림" : null; }
                changed = set.SetMain(x, y, unix, by);
                if (!changed) why = $"본 기지가 이미 ({x},{y})";
                return changed ? $"본 기지를 ({x},{y})로 옮김" : null;
            case AddOutpost:
            {
                var mb = set.MainBase();
                if (mb.x == x && mb.y == y) { why = $"({x},{y})는 본 기지 자리"; return null; }
                var e = set.AddOutpost(x, y, unix, by, out var near);
                if (e == null) { why = $"({x},{y}) {AIWorldBaseSet.OutpostSameR:F0}칸 안에 전초기지 ({near.X},{near.Y})가 이미 있음"; return null; }
                changed = true;
                return $"전초기지를 ({x},{y})에 더함(전초기지 {set.Outposts.Count}곳)";
            }
            case RemoveOutpost:
            {
                var e = set.NearestOutpost(x, y, removeR);
                if (e == null) { why = set.Outposts.Count == 0 ? "전초기지가 없음" : $"({x},{y}){(removeR < float.MaxValue ? $" {removeR:F0}칸 안" : "")}에 전초기지가 없음(전초기지: {string.Join(", ", set.Outposts.ConvertAll(o => AIWorldBaseSet.OutpostId(o.X, o.Y)))})"; return null; }
                set.RemoveOutpost(e); changed = true;
                return $"전초기지 ({e.X},{e.Y})를 뺌(남은 전초기지 {set.Outposts.Count}곳)";
            }
        }
        why = $"모르는 기지 행동 '{act}'(move_main·add_outpost·remove_outpost)";
        return null;
    }
}
