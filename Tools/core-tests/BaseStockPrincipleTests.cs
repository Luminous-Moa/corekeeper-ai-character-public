using System;
using System.Collections.Generic;
using System.IO;

// 기지 자원 원칙 (사용자 2026-11-15: "기지 내 자원은 코드가 확인 후 실행 가능하게 해 … 기억한 상자 그런거 상관없이 … llm들이 항상 알 수 있도록";
// 기지자원동기화 live-k5/principle-gap.md, HEAD 결정): with basestock.on a base chest is the base stock table's on the bag menu's lists and
// words too (1b · 1c), a take's "base" is every main-base table chest (③-1), a take naming a base chest goes on to the other table chests
// of that base once it holds none (③-2 (나)), the hunger / seed / chest preparation paths read the table (1-2), the bag menu's entry says
// what the base chests hold (2-3 3), and a take / store naming no chest gets the ① rules' errand on the menu's first screen (③-4 (가)).
// The changed places are game files (not built here): their source text is pinned, the off words stay as they were; the words of the
// base chests' sum are Core (AIBaseStock.SumLine) and run here, and so are the take rules (AIBaseStockTake: ③-1 · ③-2, 검수 review-fix
// 중-4) with the P1 walk of a named take (BSTP-take); BSTP-base · BSTP-onward pin only that the game asks them.
public static class BaseStockPrincipleTests
{
    static string Src(string rel) { string p = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(p) ? File.ReadAllText(p).Replace("\r\n", "\n") : ""; }
    static int Count(string s, string sub) { int n = 0, i = 0; while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; } return n; }
    static string Body(string src, string head) { int i = src.IndexOf(head, StringComparison.Ordinal); if (i < 0) return ""; int j = src.IndexOf("\n    }\n", i, StringComparison.Ordinal); return j < 0 ? src.Substring(i) : src.Substring(i, j - i); }

    public static void Run()
    {
        string menu = Src("AIInventoryMenu.cs"), inv = Src("AIInventory.cs"), bas = Src("AIBase.cs"), life = Src("AILife.cs");

        // BSTP-1b (principle-gap 1-2 · cause 1-4 1b): the bag menu's lists, counts, signature and words read the chests KnownChests gives
        // (= OwnChests while basestock.on is off); a table copy's words are no memory's, the off words are as before
        {
            string look = Body(menu, "private static string LookSignature("), needs = Body(menu, "private static string NeedsInChests("), facts = Body(menu, "private static string ChestFacts(");
            Program.Check(Count(menu, "AIBase.OwnChests()") == 0
                && look.Contains("foreach (var chest in AIBase.KnownChests()) kinds.Add($\"상자 {chest.tile.x},{chest.tile.y}\");")
                && needs.Contains("var chests = AIBase.KnownChests();") && needs.Contains("가 {ChestsWord} {holding.Count}곳에 있음")
                && menu.Contains("int knownChests = AIBase.KnownChests().Count;") && menu.Contains("— {ChestsWord} {knownChests}개에서 상자와 물품·수량을 고르면")
                && menu.Contains("var memories = AIChestAreas.Within(AIBase.KnownChests(), AIInventory.ChestTile, frame.chestArea); memories.Sort((a, b) =>")
                && menu.Contains("|| AIBase.KnownChests().Count == 0 || AIInventory.Gate(world, player) != null) continue;")
                && menu.Contains("if (g.kind == GoalKind.Take && AIBase.KnownChests().Count > 0) words.Add(\"상자에서 꺼내기\");")
                && menu.Contains("private const string ChestsWord = \"아는 상자(기지 상자는 표)\";")
                && menu.Contains("private static string MemoryWord(AIBase.ChestMem m) => m != null && m.fromTable ? \"\" : \"기억 \";")
                && menu.Contains("private static string ThanWord(AIBase.ChestMem m) => m != null && m.fromTable ? \"표보다\" : \"기억보다\";")
                && facts.Contains("{(memory.fromTable ? \"아는 내용\" : \"기억한 내용\")}({AIBase.ContentsWhen(memory)})") && facts.Contains("(memory.fromTable ? \"(표)\" : \"(기억)\")")
                && Count(menu, "{MemoryWord(memory)}{item} {Remembered(memory, item)}개(") == 3 && Count(menu, "도착해 {ThanWord(memory)} 적으면") == 3
                && menu.Contains("넣음. {MemoryWord(memory)}빈 칸 {memory.free}/{memory.slots}") && menu.Contains("$\"꺼낼 물품 {kv.Key} — {MemoryWord(memory)}{kv.Value}개(")
                && menu.Contains("(chestMemory != null && chestMemory.fromTable ? \"상자의 전량\" : \"기억한 전량\")")
                && !menu.Contains("기억 {item} ") && !menu.Contains("기억한 상자 {") && !menu.Contains("도착해 기억보다"),
                "BSTP-1b. the bag menu's lists · counts · signature · words read KnownChests (no OwnChests left); '아는 상자(기지 상자는 표)' with basestock.on, a table copy's contents are no memory ('n개', '표보다', '아는 내용', '상자의 전량'); off: the words as before");
        }

        // BSTP-1c (principle-gap 1-2 · cause 1-4 1c): the life list's signature, the take / store goal's flat candidates (ChestCandidates) and
        // the old base candidates' areas and material takes read KnownChests; a table chest's walk says its contents are the table's (so it
        // is no open row of the ① rules); the remembered-chest store walk (AIBase.cs '기억한 상자로 넣으러 가기') reads KnownChests too (검수
        // review-fix 중-2: the set BaseChests counts for placing / making a chest; its order by base is 상자 분류정리 K5's);
        // the life tree's base branch (#11) keeps the chests in reach
        {
            string cc = Body(inv, "private static List<AICandidate> ChestCandidates(");
            Program.Check(life.Contains("foreach (var chest in AIBase.KnownChests()) kinds.Add($\"상자 {chest.tile.x},{chest.tile.y}\");")
                && cc.Contains("var visible = AIBase.ChestsInView(world, player); var memories = AIBase.KnownChests();")
                && cc.Contains("string seen = memory.fromTable ? $\"기지 상자 chest:{memory.tile.x},{memory.tile.y}로 가기 — 내용은 기지 상자 표\" : $\"기억한 상자 chest:{memory.tile.x},{memory.tile.y}로 가서 확인 — 지금 내용은 모름\";")
                && cc.Contains("true, $\"{seen}. {AIBase.ChestText(memory, observation.pos)}.{areaNote}")
                && !Src("AIBrain.CraftScript.cs").Contains("지금 내용은 모름")   // the ① rules load no chest to open (a take with no errand row ends blocked)
                && inv.Contains("고르면 이 상자의 {(memory.fromTable ? \"아는 내용(기지 상자 표)\" : \"기억한 내용\")}으로")
                && bas.Contains("AIChestAreas.Split(KnownChests(), c => c.tile, null)") && bas.Contains("foreach (var c in NearestFirst(KnownChests(), pos))")
                && bas.Contains("foreach (var m in NearestFirst(KnownChests(), pos))   // every known (shared) chest, nearest first") && !bas.Contains("NearestFirst(OwnChests(), pos)")
                && inv.Contains("var inRange = AIBase.KnownChests().FindAll(memory => BaseWhereChest(world, player, storeMode, memory.tile));"),   // a store lists the known main-base chests, a take the known chests in reach at the core (#11)
                "BSTP-1c. life signature · ChestCandidates · the base candidates' areas and material takes read KnownChests; a table chest's walk: '내용은 기지 상자 표' (no '지금 내용은 모름', no open row); the remembered-chest store walk reads KnownChests too (검수 중-2: the set BaseChests counts); #11 the base list reads the known chests");
        }

        // BSTP-base (principle-gap ③-1, HEAD 결정 'take만'): a take's "base" / "base:area:" also holds every main-base chest of the table —
        // ChestWhere asked with the take's item (the errand leaf's progress, the menu's goal amount and need marks, the flat candidates'
        // scope, MenuGoal of the errand's own take); a store asks with none (its base stays the chest in reach at the base, #11 · 분류정리
        // 4-3); Stale's 'in reach at the base' check is skipped only for such a take's move, its line as it was
        {
            string cw = Body(inv, "internal static bool ChestWhere(");
            int skip = inv.IndexOf("if (!BaseTableTakeMove(world, player, m))", StringComparison.Ordinal), old = inv.IndexOf("if (IsBaseWhere(m.goal?.where)", skip < 0 ? 0 : skip, StringComparison.Ordinal);
            string move = Body(inv, "private static bool BaseTableTakeMove(");
            // 기지 선택 base 범위 (2026-11-26, 사용자 결정 "기지라고만 하면 코어쪽 우선", 재검수 중요 A): a store's base is now every main-base
            // chest (store true: AIBase.InMainBase), a take's as before (the chest in reach, or a table chest with basestock.on)
            Program.Check(inv.Contains("internal static bool ChestWhere(World world, Entity player, string where, AIBase.ChestMem chest, ObjectID takeItem = ObjectID.None, bool store = false)")
                && cw.Contains("if (IsBaseWhere(where)) return BaseTableTake(chest, takeItem) && BaseAreaHolds(where, chest.tile) || BaseWhereChest(world, player, store, where, chest.tile);")   // 보관base-통합 검수 사소 3: the one chest rule with the area
                && inv.Contains("internal static bool BaseAreaHolds(string where, int2 tile) => !IsBaseWhere(where) || where == \"base\" || AIChestAreas.Holds(where.Substring(5), tile);")
                && inv.Contains("internal static bool BaseWhereChest(World world, Entity player, bool store, int2 tile) => store ? AIBase.InMainBase(tile) : BaseChestContext(world, player, tile);")
                && inv.Contains("private static bool BaseTableTake(AIBase.ChestMem chest, ObjectID takeItem) => chest != null && takeItem != ObjectID.None && AIBaseStockTake.BaseTableTake(true, true, chest.fromTable, AIShare.SharedBases(), chest.tile.x, chest.tile.y);")
                && inv.Contains("internal static ObjectID TakeItem(AIGoal g) => g != null && g.kind == GoalKind.Take ? g.item : ObjectID.None;")
                && menu.Contains("AIInventory.ChestWhere(world, player, g.where, memory, g.item);")
                && menu.Contains(": AIInventory.ChestWhere(world, player, g.where, memory, mode == \"errand_take\" ? item : ObjectID.None, mode == \"errand_store\"));")
                && menu.Contains("AIInventory.ChestWhere(world, player, goal.where, chestMemory, frame.mode == \"errand_take\" ? item : ObjectID.None, frame.mode == \"errand_store\"))")
                && inv.Contains("if (memory == null || !ChestWhere(world, player, g.where, memory, TakeItem(g), g.kind == GoalKind.Store)) return null;")
                && inv.Contains("var scope = memories.FindAll(memory => ChestWhere(world, player, g.where, memory, TakeItem(g), g.kind == GoalKind.Store));")
                && inv.Contains("if (openMemory != null && ChestWhere(world, player, g.where, openMemory, TakeItem(g), g.kind == GoalKind.Store))")
                && skip > 0 && old > skip && inv.Substring(skip, old - skip).Split('\n').Length == 2
                && move.Contains("if (TakeItem(m.goal) == ObjectID.None || !IsBaseWhere(m.goal.where)) return false;")
                && move.Contains("return table != null && ChestWhere(world, player, m.goal.where, table, m.goal.item);"),
                "BSTP-base. ChestWhere(…, takeItem): a take's base holds every main-base table chest (basestock.on), a store's base the chest in reach as before; the callers pass the take's item; Stale skips its reach check only for such a take's move");
        }

        // BSTP-named-pinned: a take naming one chest (where chest:x,y) stays pinned to that chest only (no silent switch to another base chest).
        {
            string cw = Body(inv, "internal static bool ChestWhere(");
            string script = Body(menu, "internal static AICandidate ScriptChestErrand("), cs = Src("AIBrain.CraftScript.cs");
            string note = "상자 (-70,30)에 Wood 2 있으나 목표 장소(chest:-60,20) 밖";
            Program.Check(cw.Contains("return where == $\"chest:{chest.tile.x},{chest.tile.y}\";")
                && !inv.Contains("OnwardTake") && !inv.Contains("SpentTableChest") && !inv.Contains("TakeOnward")
                && !script.Contains("TakeOnward")
                && Body(menu, "internal static List<AIBase.ChestMem> ScriptChestOrder(").Contains("if (named) chests = chests.FindAll(m => math.all(m.tile == tile));")
                && inv.Contains("new GoalPlaceMarks(g.where, TakeItem(g))") && inv.Contains("if (!ChestWhere(world, player, where, memory, takeItem)) return OutsideOnce();")
                && cs.Contains("if (mem != null && mem.fromTable) { string why = AIInventory.TakeUnusedWhy(server, player, Goal, mem, c.Items[item]); if (why != null) held.Add($\"상자 ({c.X},{c.Y})에 {item} {c.Items[item]} 있으나 {why}\"); }")
                && inv.Contains("if (!ChestWhere(world, player, g.where, m, TakeItem(g))) return $\"목표 장소({g.where}) 밖\";")
                && CraftScriptState.TakeNoChestWhy(2, 4, note) == "꺼낼 상자 없음 — 이번 단계에 2/4개는 꺼내 가방에 있음, 나머지 2개: " + note,
                $"BSTP-onward. named take stays pinned to the named chest (no onward switch to other base chests); block note preserved ({CraftScriptState.TakeNoChestWhy(2, 4, note)})");
        }

        // BSTP-take: Core take rules — base range holds main-base table chests; P1 walk counts only the named chest when where=chest:x,y.
        {
            var bases = new List<ShareBase> { new ShareBase("base", true, 0, 0), new ShareBase("tile:100,0", false, 100, 0) };
            bool range = AIBaseStockTake.BaseTableTake(true, true, true, bases, 5, 0) && AIBaseStockTake.BaseTableTake(true, true, true, bases, 18, 5)
                && !AIBaseStockTake.BaseTableTake(true, true, true, bases, 100, 3) && !AIBaseStockTake.BaseTableTake(true, true, true, bases, 60, 60)
                && !AIBaseStockTake.BaseTableTake(true, false, true, bases, 5, 0) && !AIBaseStockTake.BaseTableTake(true, true, false, bases, 5, 0)
                && !AIBaseStockTake.BaseTableTake(false, true, true, bases, 5, 0);
            PlanWalkResult Walk(string where, int want, Func<PlanChest, bool> route = null, int share = -1)
            {
                var w = new PlanWorld { ChestRoute = route };
                foreach (var (x, y, n) in new[] { (-5, 0, 6), (5, 0, 10), (100, 3, 10), (60, 60, 6), (3, 1, 10) }) { var c = new PlanChest { Key = $"{x},{y}", X = x, Y = y }; c.Items["Wood"] = n; w.Chests.Add(c); }
                if (share >= 0) { w.Share = new ShareBudget(new Dictionary<string, int> { ["Wood"] = share }, null); w.ShareHeld = it => it == "Wood"; }
                return AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("take", "Wood", want, where) }, w);
            }
            bool Have(PlanWalkResult r, int have) => r.Short && r.Direct.Count == 1 && r.Direct[0].Have == have;
            var walkNamed = Walk("chest:-5,0", 10);
            var noWay = Walk("chest:-5,0", 10, c => c.Key != "-5,0");
            bool p1 = Have(walkNamed, 6) && walkNamed.Direct[0].Missing == 4 && walkNamed.Direct[0].HaveText == "아는 상자"
                && Have(Walk("chest:InventoryChest@-5,0", 10), 6)
                && Have(noWay, 6) && noWay.Direct[0].HaveText == "아는 상자; 가는 길 없는 상자 (-5,0)에 Wood 6"
                && Have(Walk("chest:-5,0", 10, share: 4), 4)
                && Have(Walk("chest:60,60", 10), 6)
                && !Walk(null, 10).Short;
            Program.Check(range && p1,
                $"BSTP-take. Core take rules: main-base table range{(range ? "" : " — range FAILED")}; P1 named chest counts only that chest (named: {AIPlanMaterials.ShortText(walkNamed)}){(p1 ? "" : " — P1 FAILED")}");
        }

        // BSTP-paths (principle-gap 1-2, cause 1-4 에 없던 자리): the hunger food take (FoodTakeCandidates), the field's seed take
        // (ItemTakeCandidates) and the store's chest preparation path (BaseChests → ChestTarget, placing a chest; the stall words and
        // /ai base follow) read KnownChests with basestock.on — a food / seed only a base table chest holds gets its take row, a table chest
        // with room keeps a new chest from being made or placed; off: the memory as before (KnownChests = OwnChests, the same order)
        {
            string food = Body(bas, "public static List<AICandidate> FoodTakeCandidates("), item = Body(bas, "public static List<AICandidate> ItemTakeCandidates(");
            Program.Check(food.Contains("var known = KnownChests();") && food.Contains("if (known.Count == 0) return res;") && food.Contains("foreach (var c in known)") && !food.Contains("S.chests")
                && item.Contains("foreach (var c in KnownChests())") && !item.Contains("S.chests")
                && bas.Contains("public static List<ChestMem> BaseChests() => Bases().InBases(KnownChests(), c => ((float)c.tile.x, (float)c.tile.y), StandRadius);")
                // 상자-후보-기지밖 (E): these BaseChests counts are BaseRoomForStore's fallback (off: the same count; BAGTIDY-CHESTOUTSIDE CO-4)
                // 기지 선택 base 범위 (재검수 중요 B): through StoreRoomChests (BaseChests, the main base's only for the base words)
                && bas.Contains("() => StoreRoomChests(AIBrain.Goal.where).Exists(c => !AIChestWay.Of(c.tile).NoWay && (c.openedUnix == 0 || c.free > 0)))) return ObjectID.None;")
                && bas.Contains("() => StoreRoomChests(g.where).Exists(m2 => !AIChestWay.Of(m2.tile).NoWay && MayStoreKnownChest(server, player, m2, bag, inView)))")
                && bas.Contains("internal static List<ChestMem> StoreRoomChests(string w) { var all = BaseChests(); return AIInventory.IsBaseWhere(w) ? all.FindAll(c => AIInventory.BaseWhereChest(null, Entity.Null, true, w, c.tile)) : all; }")
                && bas.Contains("if (n == 0 && ci != ObjectID.None && haveChest > 0 && placeHere && !BaseRoom())"),   // 보관base-통합 A10: a base-words store places only inside the main base's range
                "BSTP-paths. hunger food · seed takes and the chest preparation path (BaseChests: ChestTarget, placing a chest) read KnownChests with basestock.on (a base chest is the table's); off: the memory; the place-chest line itself unchanged");
        }

        // BSTP-sum (principle-gap 2-3 3, HEAD 결정 '최대 12종, 켬에서만'): the bag menu entry's line of what the base table chests hold —
        // the needed items first (in order), then the most held, the name on a tie; 12 kinds at most, the rest counted; nothing held: no line
        {
            var sum = new Dictionary<string, int> { ["Wood"] = 44, ["CopperBar"] = 6, ["Stone"] = 120, ["Fiber"] = 2, ["Torch"] = 2, ["Dirt"] = 0 };
            string a = AIBaseStock.SumLine(3, "12초 전", false, sum, new List<string> { "CopperBar" });
            var many = new Dictionary<string, int>(); for (int i = 0; i < 15; i++) many["Item" + (char)('A' + i)] = 100 - i;
            string b = AIBaseStock.SumLine(18, "3분 전", true, many, new List<string> { "ItemO", "Nothing" });
            string c = AIBaseStock.SumLine(2, "1초 전", false, new Dictionary<string, int> { ["Wood"] = 0 }, null);
            string head = "기지 상자 합(표, 상자 18개, 가장 오래된 값 3분 전, 일부는 기지가 멀어 그 뒤로 못 읽음): ItemO 86·ItemA 100·ItemB 99";
            string entry = Body(menu, "private static string BaseSumNote(");
            Program.Check(a == "기지 상자 합(표, 상자 3개, 가장 오래된 값 12초 전): CopperBar 6·Stone 120·Wood 44·Fiber 2·Torch 2"
                && b.StartsWith(head, StringComparison.Ordinal) && b.EndsWith("·ItemK 90 외 3종", StringComparison.Ordinal) && b.Split('·').Length == 12 && c == "" && AIBaseStock.SumKinds == 12
                && menu.Contains("+ NeedsInChests(world, player) + BaseSumNote(), new AIInventoryMenuFrame { source = player });")
                && entry.IndexOf("AIBase.KnownChests()", StringComparison.Ordinal) > 0
                && entry.Contains("if (!c.fromTable || c.openedUnix <= 0 || c.items == null) continue;") && entry.Contains("AIBaseStock.SumLine(chests, AIMemory.Ago(oldest), stale, sum, first);"),
                $"BSTP-sum. the base chests' sum line: needs first, then the most held, 12 kinds at most ({a} / {b}); none held: none; the bag menu entry adds it with basestock.on only");
        }

        // BSTP-entry (principle-gap ③-4 (가)): a take / store naming no chest gets the ① rules' errand (ScriptChestErrand) as the menu's
        // first-screen direct row (GoalChestDirect, before the entry, DirectHead — the choice list puts it first) with basestock.on; a goal
        // naming its chest keeps its own errand first; off: GoalChestDirect as before (no item or no named chest: none)
        {
            string direct = Body(menu, "private static AICandidate GoalChestDirect(");
            int own = direct.IndexOf("var direct = g.item == ObjectID.None ? null : GoalChestErrand(world, player, observation, currentKey, g);", StringComparison.Ordinal);
            int then = direct.IndexOf("if (direct == null) direct = ScriptChestErrand(world, player, observation, currentKey);", StringComparison.Ordinal);
            Program.Check(direct.Contains("if (!AIInventory.OwnsGoal(g) || g.kind != GoalKind.Store && g.kind != GoalKind.Take) return null;") && own > 0 && then > own && direct.Contains("return direct;")
                && menu.Contains("var chestDirect = GoalChestDirect(world, player, observation, currentKey);") && menu.Contains("leaf.desc = DirectHead + (leaf.desc.StartsWith(confirm, StringComparison.Ordinal)"),
                "BSTP-entry. a take / store naming no chest: the ① rules' errand is the bag menu's first-screen direct row (basestock.on); a named chest's own errand first; off as before");
        }

        // BSTP-facility (s015-check 2026-11-15: the repair station is no crafting station — no recipe list — so the board left it out and
        // team.base carried it for no one): the board takes a crafting station or a maintenance facility (repair station, upgrade forge);
        // IsCraftStation itself, and the places / place-check callers of it, are as before
        {
            string share = Src("AIShare.WorldBoard.cs"), places = Src("AIPlaces.cs"), worldFacts = Src("AIReportWorld.Facts.cs");
            string craft = Body(places, "internal static bool IsCraftStation(World server, ObjectID id)");
            Program.Check(AIMaintenanceRules.IsFacility("SalvageAndRepairStation") && AIMaintenanceRules.IsFacility("UpgradeForge")
                && !AIMaintenanceRules.IsFacility("Furnace") && !AIMaintenanceRules.IsFacility("WoodenWorkBench") && !AIMaintenanceRules.IsFacility("FishingNet") && !AIMaintenanceRules.IsFacility("")
                && share.Contains("_boardKind[s.id] = board = AIPlaceGoal.IsCraftStation(server, s.id) || AIMaintenanceRules.IsFacility(s.id.ToString());")
                && share.Contains("if (pot || !board) continue;") && !share.Contains("_craftKind")
                && craft.Contains("foreach (var r in AICraft.PrefabRecipes(server, id)) if (!AICook.IsCookedFood(server, r, 0)) return true;") && !craft.Contains("IsFacility")
                && worldFacts.Contains("if (!AIPlaceGoal.IsCraftStation(server, st.id) && !AIMaintenanceRules.IsFacility(st.id.ToString())) continue;")
                && places.Contains("AIShareBoard.PlaceCheck(kind, s.ShareCount0, IsCraftStation(server, g.item), host,"),
                "BSTP-facility. the shared board (team.base) and the places list carry the maintenance facilities too, whoever placed them; the crafting-station test and the place-check caller unchanged");
        }
    }
}
