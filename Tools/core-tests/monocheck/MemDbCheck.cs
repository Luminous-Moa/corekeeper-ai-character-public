// 기억 통합 SQLite 단계 A (2026-11-15): the memory database on the game's runtime (Unity Mono, unityjit corlib) — the
// winsqlite3 P/Invoke (Core/AISqlite.cs) from the writer thread (Core/AIMemWriter.cs), WAL, JSON, Korean text, a read-only
// second connection while it writes, the R1 hold of a failing batch, the restart. Run by monocheck.sh (32-bit Mono:
// SysWOW64\winsqlite3.dll, StdCall) and by mono64check.sh (the 64-bit embedded Mono the game uses: System32).
// Its database is under %TEMP%; nothing of the game is read.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

public static class MemDbCheck
{
    public static int Run()
    {
        int fail = 0; void Check(bool ok, string w) { Console.WriteLine((ok ? "  [OK] " : "  [FAIL] ") + w); if (!ok) fail++; }
        string d = Path.Combine(Path.GetTempPath(), "memdb-mono-기억-" + Guid.NewGuid().ToString("N").Substring(0, 8));   // a Korean folder: the UTF-8 path round trip (review 2026-11-15)
        string db = Path.Combine(d, "w-mono", "memory.sqlite");
        try
        {
            Check(AISqliteNative.Version().StartsWith("3."), $"winsqlite3 by P/Invoke: {AISqliteNative.Version()}, {IntPtr.Size * 8}-bit, threadsafe {AISqliteNative.sqlite3_threadsafe()}");
            var w = new AIMemWriter(db, "w-mono") { RetryDelaysMs = new[] { 20 } };
            var f = new AIMemFeed(w, "claude");
            bool release = false;
            w.BeforeCommit = b => { if (b.SourceSeq == 3 && !Volatile.Read(ref release)) throw new IOException("test: batch 3 fails"); };
            f.ExpEvent(1, "s", 100, 1.5, "chat", null, new[] { "player:호스트" }, "host", "{\"text\":\"안녕 기억\"}");
            f.Chest("k1", "Chest", 1, 2, 3, "contents", "opened", true, 101, 10, 9, new[] { new KeyValuePair<string, int>("CopperBar", 12) });
            f.ExpEvent(3, "s", 103, 2, "tick", null, null, "game", "{}");
            f.ExpEvent(4, "s", 104, 2, "tick", null, null, "game", "{}");
            bool held = false;
            for (int i = 0; i < 200 && !held; i++) { Thread.Sleep(10); held = w.FailedAttempts >= 2; }
            using (var ro = AISqlite.Open(db, false, readOnly: true))
            {
                Check(held && ro.ScalarLong("SELECT committed_sequence FROM database_meta", -1) == 2 && w.Accepted == 4 && w.Committed == 2,
                    "the writer thread committed 1-2; 3 fails and is retried, 4 waits: a read-only connection sees boundary 2");
                Check(ro.Scalar("SELECT json_extract(payload_json, '$.text') FROM events WHERE kind = 'chat'") == "안녕 기억" && ro.Scalar("PRAGMA journal_mode") == "wal",
                    "JSON and Korean text read back from another connection; WAL mode");
                Check(ro.ScalarLong("SELECT amount FROM v_stock_current WHERE kind_name = 'CopperBar'", -1) == 12, "the R3 stock view: 12");
            }
            Volatile.Write(ref release, true);
            Check(w.Flush(5000) && w.Committed == 4, "released: 3 and 4 committed in order");
            string gen = w.Generation;
            w.Stop(3000);
            var w2 = new AIMemWriter(db, "w-mono", false, gen);
            new AIMemFeed(w2, "claude").ExpEvent(5, "s2", 105, 0, "tick", null, null, "game", "{}");
            Check(w2.Flush(5000) && w2.Committed == 5 && w2.Generation == gen, "restart: same generation, the sequence goes on (5)");
            // 단계 C: a catalog package read and checked on the writer thread (SHA-256 of the bytes, json_each import)
            string pk = Path.Combine(d, "memsql-catalog");
            Directory.CreateDirectory(pk);
            var pkgBytes = System.Text.Encoding.UTF8.GetBytes("{\"format\":\"ck-memcatalog/1\",\"catalog_id\":\"kg-1-mono\",\"data_hash\":\"h\",\"game\":{\"steamBuildId\":1},\"counts\":{\"nodes\":2,\"edges\":1},"
                + "\"nodes\":{\"o:101\":{\"id\":101,\"name\":\"CopperBar\",\"ko\":\"구리 주괴\"},\"o:200\":{\"id\":200,\"name\":\"CopperSword\"}},\"edges\":[[\"ingredient\",\"o:101\",\"o:200\",{\"n\":2}]]}");
            File.WriteAllBytes(Path.Combine(pk, "kg-1-mono.json"), pkgBytes);
            File.WriteAllText(Path.Combine(pk, "current.txt"), "kg-1-mono " + AIMemDb.Sha256Hex(pkgBytes));
            AIMemFeed.PostCatalog(w2, AIMemCatalogImport.FromFolder(pk, out _));
            Check(w2.Flush(5000) && w2.Rejected == 0, "a catalog package imported by the writer thread");
            using (var ro = AISqlite.Open(db, false, readOnly: true))
                Check(ro.Scalar("SELECT active_catalog FROM database_meta") == "kg-1-mono" && ro.ScalarLong("SELECT schema_version FROM database_meta", -1) == AIMemDb.SchemaVersion
                    && ro.ScalarLong("SELECT kind_entity FROM catalog_nodes WHERE node_key = 'o:101'", -1) == ro.ScalarLong("SELECT entity_id FROM entities WHERE kind = 'object_kind' AND source_id = 'CopperBar'", -2)
                    && ro.Scalar("SELECT ko FROM catalog_nodes WHERE node_key = 'o:101'") == "구리 주괴" && ro.ScalarLong("SELECT json_extract(attrs_json, '$.n') FROM catalog_relations", -1) == 2,
                    "the catalog: active, schema 2, CopperBar linked to the chest's kind entity, Korean names and edge amounts read back");
            using (var ro = AISqlite.Open(db, false, readOnly: true))
                Check(File.Exists(db) && ro.Scalar("SELECT typeof(?)", "") == "text" && ro.ScalarLong("SELECT length(?)", -1, "") == 0 && ro.Scalar("SELECT ?", "한글 경로 기억") == "한글 경로 기억",
                    "a database under a Korean folder name opens, writes and reads back; \"\" binds as the empty text (not NULL)");
            w2.Stop(3000);
            Check(!File.Exists(db + "-wal") || new FileInfo(db + "-wal").Length == 0, "Stop checkpoints and closes the connection");
        }
        catch (Exception e) { Check(false, "memory database on Mono: " + e.GetType().Name + ": " + e.Message); }
        finally { try { Directory.Delete(d, true); } catch { } }
        return fail;
    }
}
