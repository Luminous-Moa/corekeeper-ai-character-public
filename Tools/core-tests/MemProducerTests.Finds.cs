// 희귀 자연 채집물 위치 기억 (2026-11-23; design work/2026-11/2026-11-23-희귀채집물/design.md 3.1 'memsql 켬', 3.5-2): the
// find looks AIMemSql.Changes hands the writer (presence every PresenceEverySecs, absence when the mod forgets one), the
// observation rows they make, the list of finds remembered now (the SQL the bridge will run in B11), and the pre-checks.
// The hook itself (the 30 s throttle, nothing while memsql is off) is held by the replay in the result's folder.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class MemProducerTests
{
    // the finds a member remembers now: per find node its newest observation is a presence; first = the first presence
    // after its last absence (memory.json findFirst: a find seen again after it was forgotten starts again). Bridge B11 (DbStore).
    internal const string FindsNowSql = @"WITH last AS (
  SELECT o.entity_id, MAX(o.observation_id) AS oid FROM observations o JOIN entities e ON e.entity_id = o.entity_id AND e.kind = 'find'
  WHERE o.member_id = ?1 GROUP BY o.entity_id)
SELECT json_extract(k.static_json, '$.object_id') AS id, k.source_id AS kind, o.x, o.y, o.span_w, o.span_h,
  (SELECT MIN(p.observed_utc) FROM observations p WHERE p.member_id = ?1 AND p.entity_id = o.entity_id AND p.aspect = 'presence'
     AND p.observation_id > COALESCE((SELECT MAX(a.observation_id) FROM observations a WHERE a.member_id = ?1 AND a.entity_id = o.entity_id AND a.aspect = 'absence'), 0)) AS first,
  o.observed_utc AS seen
FROM last l JOIN observations o ON o.observation_id = l.oid
JOIN entity_links li ON li.from_entity = o.entity_id AND li.relation = 'instance_of' JOIN entities k ON k.entity_id = li.to_entity
WHERE o.aspect = 'presence' ORDER BY id, o.x, o.y";

    private static void RunFinds() { FindRows(); FindPreChecks(); }

    private static string FindObs(string db) => Join(Rows(db, @"SELECT o.member_id, o.aspect, o.identity, o.x, o.y, o.span_w, o.span_h, o.occupancy_key, e.source_id
FROM observations o JOIN entities e ON e.entity_id = o.entity_id WHERE e.kind = 'find' ORDER BY o.observation_id"));

    // MDB-P12: a giant mushroom 2x2 seen, seen again, forgotten (its span kept), seen again; another member's first look of the
    // same place is the same node; a gold ore boulder elsewhere. The list now; the chest and station views see none of it.
    private static void FindRows()
    {
        string db = NewDb(); var w = W(db, sync: true); var f = new AIMemFeed(w, "claude"); var g = new AIMemFeed(w, "grok");
        f.Find("GiantMushroom", 5501, 45, -35, 2, 2, "presence", 100);
        f.Find("GiantMushroom", 5501, 45, -35, 2, 2, "presence", 130);
        f.Find("GoldOreBoulder", 2203, 51, -28, 1, 1, "presence", 130);
        string nowA = Join(Rows(db, FindsNowSql, "claude"));
        f.Find("GiantMushroom", 5501, 45, -35, 0, 0, "absence", 160);
        string nowB = Join(Rows(db, FindsNowSql, "claude"));
        g.Find("GiantMushroom", 5501, 45, -35, 2, 2, "presence", 170);
        f.Find("GiantMushroom", 5501, 45, -35, 2, 2, "presence", 200);
        string nowC = Join(Rows(db, FindsNowSql, "claude"));
        w.Stop(2000);
        C(FindObs(db) == "claude,presence,first,45,-35,2,2,find:5501:45,-35,5501:45,-35 | claude,presence,stable,45,-35,2,2,find:5501:45,-35,5501:45,-35 | claude,presence,first,51,-28,1,1,find:2203:51,-28,2203:51,-28"
            + " | claude,absence,stable,45,-35,2,2,find:5501:45,-35,5501:45,-35 | grok,presence,first,45,-35,2,2,find:5501:45,-35,5501:45,-35 | claude,presence,after_absence,45,-35,2,2,find:5501:45,-35,5501:45,-35",
            $"MDB-P12 find looks: first, then stable (one node per kind and base tile in every play); the absence keeps the last span; after it after_absence; another member's first look is its own first on the same node [{FindObs(db)}]");
        C(nowA == "2203,GoldOreBoulder,51,-28,1,1,130,130 | 5501,GiantMushroom,45,-35,2,2,100,130" && nowB == "2203,GoldOreBoulder,51,-28,1,1,130,130"
          && nowC == "2203,GoldOreBoulder,51,-28,1,1,130,130 | 5501,GiantMushroom,45,-35,2,2,200,200",
            $"MDB-P12 the finds remembered now (bridge B11 SQL): ordered by (id, x, y); a forgotten one is out; seen again it is back with its first seen anew [{nowA}] [{nowB}] [{nowC}]");
        C(N(db, "SELECT COUNT(*) FROM entities WHERE kind = 'find'") == 2 && N(db, "SELECT COUNT(*) FROM entity_links l JOIN entities k ON k.entity_id = l.to_entity WHERE l.relation = 'instance_of' AND k.kind = 'object_kind' AND k.source_id IN ('GiantMushroom','GoldOreBoulder')") == 2
          && N(db, "SELECT COUNT(*) FROM v_chest_obs") == 0 && N(db, "SELECT COUNT(*) FROM v_station_obs") == 0 && N(db, "SELECT COUNT(*) FROM tile_marks") == 0,
            "MDB-P12 two find nodes, each an instance of its kind; no chest / station view row, no tile mark");
        C(Join(Rows(db, "SELECT kind, payload_schema, payload_json FROM events WHERE kind LIKE 'find_%' ORDER BY event_id LIMIT 1 OFFSET 3")) == "find_gone,mem.find/1,{\"find\":\"GiantMushroom\",\"tile\":[45,-35],\"aspect\":\"absence\"}"
          && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'find_seen'") == 5 && N(db, "SELECT COUNT(*) FROM events WHERE kind = 'find_gone'") == 1
          && S(db, "SELECT payload_json FROM events WHERE kind = 'find_seen' ORDER BY event_id LIMIT 1") == "{\"find\":\"GiantMushroom\",\"tile\":[45,-35],\"size\":[2,2],\"aspect\":\"presence\"}",
            "MDB-P12 each look an event (find_seen with its size / find_gone, mem.find/1, the kind as item:)");
    }

    // MDB-P13: find looks that could only fail when applied are rejected before anything is written
    private static void FindPreChecks()
    {
        string db = NewDb(); var w = W(db); var f = new AIMemFeed(w, "claude");
        AIMemEvent E() => new AIMemEvent { Member = "claude", Source = "mem", Kind = "test", PayloadJson = "{}" };
        AIMemBatch B(params AIMemRec[] rs) { var b = new AIMemBatch("claude", "test"); foreach (var r in rs) b.Add(r); return b; }
        AIMemFind Fd(string aspect = "presence", int w0 = 1, string kind = "SeaShell", int id = 5837, string member = "claude", int ev = 0)
            => new AIMemFind { Member = member, KindName = kind, KindId = id, X = 1, Y = 1, W = w0, H = w0, Aspect = aspect, EventIndex = ev };
        var cases = new List<(string what, AIMemBatch b, string why)>
        {
            ("a find aspect outside presence / absence", B(E(), Fd("contents")), "find aspect contents"),
            ("a find seen without its size", B(E(), Fd(w0: 0)), "without its size"),
            ("a find without its kind", B(E(), Fd(kind: null)), "without member / kind"),
            ("a find without member", B(E(), Fd(member: null)), "without member / kind"),
            ("a find whose event is after it", B(Fd(ev: 1), E()), "no evidence event before it"),
        };
        int n = 0; var bad = new List<string>();
        foreach (var (what, b, why) in cases)
        {
            int r0 = w.Rejected, f0 = w.Failures; long c0 = w.Committed;
            w.Post(b);
            f.ExpEvent(100 + n, "s", 100 + n, 0, "tick", null, null, "game", "{}");
            n++;
            if (!(w.Flush(5000) && w.Rejected == r0 + 1 && w.Failures == f0 && (w.LastRejected ?? "").Contains(why) && w.Committed == c0 + 2 && w.FailedBatch == null)) bad.Add($"{what}: {w.StatusLine()}");
        }
        C(bad.Count == 0 && N(db, "SELECT COUNT(*) FROM observations") == 0,
            $"MDB-P13 {cases.Count} find looks that could only fail when applied: each rejected at the first try, the batch after it committed{(bad.Count > 0 ? " BAD " + string.Join(" | ", bad) : "")}");
        w.Stop(2000);
    }
}
