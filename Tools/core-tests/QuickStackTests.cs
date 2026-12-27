using System;
using System.IO;
using System.Linq;

public static class QuickStackTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "QSTACK " + what);
    static string Src(string f) => BagTidyTests.Src(f);
    static string Tool(params string[] rel) => File.ReadAllText(Path.Combine(new[] { Repo.Root, "Tools" }.Concat(rel).ToArray())).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int a = src.IndexOf(head, StringComparison.Ordinal); if (a < 0) return "";
        int b = src.IndexOf("\n    }\n", a, StringComparison.Ordinal); return b < 0 ? src.Substring(a) : src.Substring(a, b - a);
    }
    static int Count(string s, string w) { int n = 0, i = 0; while ((i = s.IndexOf(w, i, StringComparison.Ordinal)) >= 0) { n++; i += w.Length; } return n; }

    public static void Run()
    {
        string plain = AIReportEvents.RenderEvent(EventRecord.StorageTidyQuickStack(9, 412, 4, 0, 0), 0, 0);
        string unknown = AIReportEvents.RenderEvent(EventRecord.StorageTidyQuickStack(9, 412, 4, 2, 80), 0, 0);
        Check((int)StorageEventKind.TidyQuickStack == 35 && plain == "tidy: 빠른 쌓기 9종 412개 → 기지 상자 4곳" && unknown == "tidy: 빠른 쌓기 9종 412개 → 기지 상자 4곳(2종 80개는 착지 확인 못 함)",
            $"historical storage events ('{plain}' / '{unknown}')");

        // the three-argument queues share the free tick of the observed one
        string craft = Src("AICraft.cs"), free = Body(craft, "private static Unity.NetCode.NetworkTick FreeUIActionTick(");
        Check(Body(craft, "public static bool QueueCraft(").Contains("FreeUIActionTick(em, player, q.GetSingleton<Unity.NetCode.NetworkTime>().ServerTick, out var buffer)")
            && Body(craft, "public static bool QueueInventoryChange(World server, Entity player, InventoryChangeData change)\n").Contains("FreeUIActionTick(em, player, q.GetSingleton<Unity.NetCode.NetworkTime>().ServerTick, out var buffer)")
            && Body(craft, "private static bool QueueObservedUIAction(").Contains("var tick = FreeUIActionTick(em, player, current, out var buffer);")
            && Count(craft, "em.GetBuffer<UIActionBuffer>(player)") == 1 && free.Contains("buffer = em.GetBuffer<UIActionBuffer>(player);")
            && free.Contains("existing.IsNewerThan(last)) && existing == tick") && Count(craft, "tick.Add(1u)") == 3 && Count(free, "tick.Add(1u)") == 3,
            "42. QueueCraft and the three-argument QueueInventoryChange post at the same free tick as the observed queue: no two not yet applied actions share a tick");

        // every bag slot the mod exchanges in the buffer itself takes the locks along
        var swaps = new (string file, string head)[]
        {
            ("AICombat.cs", "public static int ToHotbar(World server, Entity player, ObjectID id, int variation, out string swap)"), ("AICombatArms.cs", "public static int ToHotbar(World server, Entity player, int from, int keep, int prefer, out string swap, int keep2 = -1)"),
            ("AIBody.cs", "private static int DefaultHandSlot("), ("AIBody.cs", "internal static int FreeHand("), ("AIBody.cs", "internal static int WeaponSlotForAttack("), ("AIBody.cs", "private static bool TryMeleeObjectSlot("),
            ("AICraft.cs", "public static int HotbarSlotFor("), ("AIFarm.Skills.cs", "private int SelectedHotbar("),
        };
        var noSwap = swaps.Where(s => !Body(Src(s.file), s.head).Contains("AIQuickStack.SwapSlots(")).Select(s => s.file + " " + s.head).ToList();
        int notes = new[] { "AICombat.cs", "AICombatArms.cs", "AIBody.cs", "AICraft.cs", "AIFarm.Skills.cs" }.Sum(f => Count(Src(f), "AIMaintenance.NoteSwap("));
        string swap = Src("AIQuickStack.Swap.cs");
        Check(noSwap.Count == 0 && notes == 7 && swap.Contains("var item = buf[a]; buf[a] = buf[b]; buf[b] = item;") && swap.Contains("var locks = em.GetBuffer<LockedObjectsBuffer>(player);")
            && swap.Contains("bool toA = lb.Value && buf[a].objectID != ObjectID.None, toB = la.Value && buf[b].objectID != ObjectID.None;") && swap.Contains("locks[a] = la; locks[b] = lb;"),
            $"43. the hand swaps (the six noted ones and the empty-hand move) go through the one helper that moves the locks with the items and leaves none on a slot that is empty after it{(noSwap.Count > 0 ? " — not: " + string.Join("; ", noSwap) : "")}");

        // the menu's quick stacks stay off in the sorted base; the unused tile form is gone
        string sr = Src("AIShare.StoreRoute.cs"), inv = Src("AIInventory.cs");
        Check(sr.Contains("public static bool QuickStackOff(World world, IList<Entity> chests)") && !sr.Contains("QuickStackOffAt") && Count(inv, "AIShare.QuickStackOff(") == 2
            && !Tool("life-inventory-tests", "Stubs.cs").Contains("QuickStackOffAt") && !Tool("life-craft-tests", "GameBoundary.cs").Contains("QuickStackOffAt"),
            "44. AIShare.QuickStackOff and its two callers (the menu's nearby and opened-chest quick stacks) are as they were; QuickStackOffAt is gone, the test boundaries with it");
    }
}
