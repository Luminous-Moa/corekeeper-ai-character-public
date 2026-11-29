// life-smelt — the production AISmelt (2026-11-08 자동 가공; 2026-11-09 공용 자원 반영) against a fake world: a Furnace
// (ProcessResources) and a workbench (Simple); the player's bag; chests near the furnace; the server's normal moves and the
// recipe button (InventoryUtility.ActivateRecipeSlot, as decompiled) are applied by the test (as life-cook-tests).
// dotnet run -c Release (in this folder)
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public static class Program
{
    static int passed, failed;
    static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) passed++; else failed++; }
    static ContainedObjectsBuffer Item(ObjectID id, int n) => new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = id, amount = n } };

    sealed class Scene
    {
        public World W = new World(); public Entity Player, Furnace;
        public EntityManager Em => W.EntityManager;
        public readonly List<ContainedObjectsBuffer> Dropped = new List<ContainedObjectsBuffer>();
        public int PressesServed; public readonly List<bool> Mod1 = new List<bool>();
        public Scene(int ore = 30, int bagSlots = 6)
        {
            AIAgent.Cur = new AIAgent(); AICraft.Requests.Clear(); AICraft.Presses.Clear(); AICraft.Chests.Clear(); AIVision.Visible = true; AIMemory.Stations.Clear(); AIPlayerSpikeMod.Logs.Clear();
            AIBase.Remembered.Clear(); AIPlanner.Rest.Clear();
            PugDatabase.Prefabs.Clear(); PugDatabase.Infos.Clear();
            var em = Em; var bank = em.New(); em.Set(bank, new PugDatabase.DatabaseBankCD());
            AISmelt.Clock = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            // Brick: two per piece (CanCraftObjectsBuffer.amount 2) — not a smelt recipe, but the furnace processes Clay 4 x 2
            var recipes = new[] { new CanCraftObjectsBuffer { objectID = ObjectID.CopperBar, amount = 1 }, new CanCraftObjectsBuffer { objectID = ObjectID.TinBar, amount = 1 }, new CanCraftObjectsBuffer { objectID = ObjectID.Glass, amount = 1 }, new CanCraftObjectsBuffer { objectID = ObjectID.Brick, amount = 2 } };
            Entity Prefab(ObjectID id, CraftingType t, params CanCraftObjectsBuffer[] r) { var p = em.New(); em.Prefab.Add(p); PugDatabase.Prefabs[id] = p; em.Set(p, new CraftingCD { craftingType = t, outputSlotIndex = 2 }); em.Buffer(p, r); return p; }
            Prefab(ObjectID.Furnace, CraftingType.ProcessResources, recipes);
            Prefab(ObjectID.WoodenWorkBench, CraftingType.Simple, new CanCraftObjectsBuffer { objectID = ObjectID.Furnace, amount = 1 }, new CanCraftObjectsBuffer { objectID = ObjectID.WoodPlank, amount = 1 });
            PugDatabase.Infos[ObjectID.CopperBar] = new ObjectInfo { craftingTime = 4f, requiredObjectsToCraft = { new CraftingObject { objectID = ObjectID.CopperOre, amount = 5 } } };
            PugDatabase.Infos[ObjectID.TinBar] = new ObjectInfo { craftingTime = 6f, requiredObjectsToCraft = { new CraftingObject { objectID = ObjectID.TinOre, amount = 5 } } };
            // a tag recipe as the 3905 station's (behaviour-graph review): the UI / button cost says coal, the automation eats one food-tag item
            PugDatabase.Infos[ObjectID.Glass] = new ObjectInfo { craftingTime = 30f, craftingSettings = new CraftingSettings { canOnlyUseAnyMaterialsWithTag = ObjectCategoryTag.Food }, requiredObjectsToCraft = { new CraftingObject { objectID = ObjectID.Coal, amount = 1 } } };
            PugDatabase.Infos[ObjectID.CopperMiningPick] = new ObjectInfo { requiredObjectsToCraft = { new CraftingObject { objectID = ObjectID.CopperBar, amount = 6 }, new CraftingObject { objectID = ObjectID.Wood, amount = 4 } } };
            PugDatabase.Infos[ObjectID.Brick] = new ObjectInfo { craftingTime = 5f, requiredObjectsToCraft = { new CraftingObject { objectID = ObjectID.Clay, amount = 4 } } };
            var mushroom = em.New(); em.Prefab.Add(mushroom); PugDatabase.Prefabs[ObjectID.Mushroom] = mushroom; em.Set(mushroom, new ObjectCategoryTagsCD { tagsBitMask = 1UL << (int)ObjectCategoryTag.Food });
            Player = em.New(); em.Set(Player, new LocalTransform { Position = new float3(4, 0, 0) });
            em.Buffer(Player, new InventoryBuffer { startIndex = 0, size = bagSlots });
            var bag = new ContainedObjectsBuffer[bagSlots]; bag[0] = Item(ObjectID.CopperOre, ore);
            em.Buffer(Player, bag);
            Furnace = em.New(); em.Set(Furnace, new LocalTransform { Position = new float3(3, 0, 0) }); em.Set(Furnace, new ObjectDataCD { objectID = ObjectID.Furnace });
            em.Set(Furnace, new CraftingCD { craftingType = CraftingType.ProcessResources, outputSlotIndex = 2 });
            em.Buffer(Furnace, new InventoryBuffer { startIndex = 0, size = 3 });
            em.Buffer(Furnace, default(ContainedObjectsBuffer), default(ContainedObjectsBuffer), default(ContainedObjectsBuffer));
            em.Buffer(Furnace, recipes);
            em.Buffer<CraftingTimerSlotBuffer>(Furnace);
            AIMemory.Stations.Add(new AIMemory.Station { id = ObjectID.Furnace, tile = new int2(3, 0) });
        }
        public Entity AddFurnace(int x)
        {
            var em = Em; var f = em.New(); em.Set(f, new LocalTransform { Position = new float3(x, 0, 0) }); em.Set(f, new ObjectDataCD { objectID = ObjectID.Furnace });
            em.Set(f, new CraftingCD { craftingType = CraftingType.ProcessResources, outputSlotIndex = 2 });
            em.Buffer(f, new InventoryBuffer { startIndex = 0, size = 3 });
            em.Buffer(f, default(ContainedObjectsBuffer), default(ContainedObjectsBuffer), default(ContainedObjectsBuffer));
            em.Buffer(f, em.GetBuffer<CanCraftObjectsBuffer>(Furnace).ToArray());
            em.Buffer<CraftingTimerSlotBuffer>(f);
            AIMemory.Stations.Add(new AIMemory.Station { id = ObjectID.Furnace, tile = new int2(x, 0) });
            return f;
        }
        public DynamicBuffer<ContainedObjectsBuffer> Bag => Em.GetBuffer<ContainedObjectsBuffer>(Player);
        public DynamicBuffer<ContainedObjectsBuffer> Slots => Em.GetBuffer<ContainedObjectsBuffer>(Furnace);
        public Entity Chest(float x, ObjectID id, int n)
        {
            var c = Em.New(); Em.Set(c, new LocalTransform { Position = new float3(x, 0, 0) }); Em.Buffer(c, new InventoryBuffer { startIndex = 0, size = 2 }); Em.Buffer(c, Item(id, n), default(ContainedObjectsBuffer));
            AICraft.Chests.Add(c); return c;
        }
        public int Count(Entity e, ObjectID id) => Em.GetBuffer<ContainedObjectsBuffer>(e).Where(x => x.objectID == id).Sum(x => x.amount);
        // as AIGoals.SetGoal: OnGoalSet sees the old goal, then the goal is replaced and its revision moves
        public void Goal(string mode, ObjectID item, int count, string where)
        {
            var g = new AIGoal { kind = GoalKind.Smelt, mode = mode, item = item, count = count, where = where ?? "" };
            AISmelt.OnGoalSet(W, Player, g);
            AIGoals.Goal = g;
            AIGoals.GoalRevision++;
        }
        public List<AICandidate> Options() => AISmelt.Candidates(W, Player, new AIObservation { pos = AIBody.Pos(W, Player) });
        // the server applies one queued normal move
        void ServeMove()
        {
            var r = AICraft.Requests.Dequeue();
            var from = Em.GetBuffer<ContainedObjectsBuffer>(r.From); var to = Em.GetBuffer<ContainedObjectsBuffer>(r.To);
            var src = from[r.FromSlot];
            int slot = r.ToSlot >= 0 ? r.ToSlot : Enumerable.Range(0, to.Count).First(i => to[i].objectID == src.objectID || to[i].objectID == ObjectID.None);
            var dst = to[slot];
            to[slot] = Item(src.objectID, (dst.objectID == src.objectID ? dst.amount : 0) + r.N);
            from[r.FromSlot] = src.amount - r.N > 0 ? Item(src.objectID, src.amount - r.N) : default;
        }
        // the server's ActivateRecipeSlot (InventoryUtility.cs:3063, as decompiled): one material; the presser + chests near
        // the station hold one result's worth; another input / output is dropped (MoveAllToOrDrop with end -1); one (x10
        // with mod1) result's worth moves into slot 0, the presser's inventory first, then the chests nearest first
        public void ServePress()
        {
            var d = AICraft.Presses.Dequeue(); PressesServed++; Mod1.Add(d.mod1);
            var recipe = Em.GetBuffer<CanCraftObjectsBuffer>(d.craftingEntity)[d.recipeIndex];
            var need = PugDatabase.GetObjectInfo(recipe.objectID).requiredObjectsToCraft[0];
            var sources = new List<Entity> { d.playerEntity }; sources.AddRange(AICraft.CraftChests(W, d.playerEntity, d.craftingEntity).OrderBy(c => math.distance(Em.GetComponentData<LocalTransform>(c).Position.xz, Em.GetComponentData<LocalTransform>(d.craftingEntity).Position.xz)));
            if (sources.Sum(e => Count(e, need.objectID)) < need.amount) return;
            var slots = Em.GetBuffer<ContainedObjectsBuffer>(d.craftingEntity);
            if (slots[0].objectID != ObjectID.None && slots[0].objectID != need.objectID) { Dropped.Add(slots[0]); slots[0] = default; }
            if (slots[2].objectID != ObjectID.None && slots[2].objectID != recipe.objectID) { Dropped.Add(slots[2]); slots[2] = default; }
            int left = d.mod1 ? need.amount * 10 : need.amount;
            foreach (var e in sources)
            {
                var b = Em.GetBuffer<ContainedObjectsBuffer>(e);
                for (int i = 0; i < b.Count && left > 0; i++)
                {
                    if (b[i].objectID != need.objectID) continue;
                    int n = Math.Min(left, b[i].amount); left -= n;
                    b[i] = b[i].amount - n > 0 ? Item(need.objectID, b[i].amount - n) : default;
                    slots[0] = Item(need.objectID, (slots[0].objectID == need.objectID ? slots[0].amount : 0) + n);
                }
            }
        }
        public string Run(AICandidate c)
        {
            var sk = (SmeltSkill)AISmelt.Make(c); AIBody.Current = sk;
            sk.Start(W, Player, 0f);
            for (int t = 1; t < 200 && sk.Status == SkillStatus.Running; t++)
            {
                sk.Tick(W, Player, t * 0.1f);
                while (AICraft.Requests.Count > 0) ServeMove();
                while (AICraft.Presses.Count > 0) ServePress();
            }
            AIBody.Current = null;
            return sk.Status + ": " + sk.Reason;
        }
    }

    public static int Main()
    {
        // catalog and recipe from the game data
        var s = new Scene();
        Check(AISmelt.IsSmeltOnly(s.W, s.Player, ObjectID.CopperBar) && !AISmelt.IsSmeltOnly(s.W, s.Player, ObjectID.Furnace) && !AISmelt.IsSmeltOnly(s.W, s.Player, ObjectID.WoodPlank),
            "1. CopperBar only comes out of an auto process station; Furnace and planks are craft results");
        var r = AISmelt.Recipe(s.W, ObjectID.Furnace, ObjectID.CopperBar);
        Check(r != null && r.Input == "CopperOre" && r.PerOutput == 5 && r.Seconds == 4f && AISmelt.StationKindsFor(s.W, ObjectID.CopperBar).SequenceEqual(new[] { ObjectID.Furnace }), "2. the recipe: CopperOre 5 per bar, 4 s; Furnace makes it");

        // put with the recipe button: where left out resolves to the station in view
        s.Goal("put", ObjectID.CopperBar, 5, null);
        Check(AIGoals.Goal.where == "station:Furnace@3,0", "3. a put without where resolves to the nearest station with the recipe: " + AIGoals.Goal.where);
        var o = s.Options();
        Check(o.Count == 1 && o[0].kind == "smelt" && o[0].actionMode == "put" && o[0].itemCount == 25 && o[0].desc.StartsWith("넣기 — CopperOre 25개 → CopperBar 5개, 약 20초") && o[0].desc.Contains("레시피 버튼") && o[0].desc.Contains("가방 30개·상자 0개"),
            "4. one put option: 25 ore -> 5 bars, about 20 s, by the recipe button: " + o.FirstOrDefault()?.desc);
        Check(!AISmelt.GoalDone(s.W, s.Player, out _), "5. the put step is not done before anything is in");
        string res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Slots[0].objectID == ObjectID.CopperOre && s.Slots[0].amount == 25 && s.Bag[0].amount == 5 && s.PressesServed == 5 && s.Mod1.All(m => !m) && AICraft.Requests.Count == 0,
            "6. the skill presses the button 5 times (one bar's worth each), each confirmed in input slot 0; no normal move: " + res);
        Check(AISmelt.LoadAt("station:Furnace@3,0")?.Expected == 5, "7. the record of this character's put: 5 bars");
        Check(AISmelt.GoalDone(s.W, s.Player, out string done) && done.Contains("CopperBar 5개분"), "8. the put step is done by the confirmed input: " + done);
        Check(s.Options().Count == 0, "9. nothing more to put once the step's material is in");

        // take right after (beside the furnace): wait while it is smelting
        s.Goal("take", ObjectID.CopperBar, 0, "station:Furnace@3,0");
        s.Em.GetBuffer<CraftingTimerSlotBuffer>(s.Furnace).Add(new CraftingTimerSlotBuffer { timeLeftToCraft = 3f });
        o = s.Options();
        Check(o.Count == 1 && o[0].kind == "smeltwait" && o[0].waitSeconds == 5 && o[0].desc.StartsWith("시설 곁에서 기다리기(남은 약 19초)"), "10. take while smelting: wait beside the furnace (about 19 s left): " + o.FirstOrDefault()?.desc);
        Check(!AISmelt.GoalDone(s.W, s.Player, out _), "11. the take step is not done while bars are coming");
        s.Slots[0] = Item(ObjectID.CopperOre, 15); s.Slots[2] = Item(ObjectID.CopperBar, 2);
        o = s.Options();
        Check(o.Count == 2 && o[0].kind == "smelt" && o[0].itemCount == 2 && o[0].desc.StartsWith("꺼내기 — 출력 CopperBar 2개") && o[1].kind == "smeltwait", "12. two bars out: take 2, or wait for the rest");
        res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Bag.Any(x => x.objectID == ObjectID.CopperBar && x.amount == 2), "13. take moves 2 bars into the bag: " + res);
        // the rest comes out, plus 4 bars someone else's ore made: shared, all 7 are taken
        s.Slots[0] = default; s.Slots[2] = Item(ObjectID.CopperBar, 7); s.Em.GetBuffer<CraftingTimerSlotBuffer>(s.Furnace).Clear();
        o = s.Options();
        Check(o.Count == 1 && o[0].itemCount == 7, "14. 7 bars lie there (4 from someone else's ore): all 7 are offered (shared base)");
        s.Run(o[0]);
        Check(s.Slots[2].objectID == ObjectID.None && AISmelt.GoalDone(s.W, s.Player, out done) && done.Contains("다 꺼냄") && done.Contains("꺼낸 CopperBar 9개는 가방에 있음 — 남은 계획에 CopperBar을(를) 쓰는 단계가 없음") && !done.Contains("\"do\":\"store\"") && !done.Contains("보관"),
            "15 (S6). all out, nothing coming: the take step is done; it says the bars taken (count), in the bag, and that no later plan step uses them — no store step form (재실기 N7: a fact, the upper LLM decides): " + done);
        Check(AISmelt.LoadAt("station:Furnace@3,0") == null, "16. the record ends once none of its ore or bars is left");
        AIPlanner.Rest.Add(new PlanStep("craft", "CopperMiningPick", 1));
        Check(AISmelt.GoalDone(s.W, s.Player, out done) && done.Contains("'craft CopperMiningPick 1'에 쓰여 가방에 둠"), "16b. a later craft that needs the bars keeps them in the bag: " + done);
        Check(AISmelt.UnusedAfterStep(AIGoals.Goal.source, AIGoals.Goal.Text) == null, "16c. 재실기 N7: a later step uses the bars: nothing for the planner to ask about");
        AIPlanner.Rest.Clear();
        // 재실기 N7 (t1283.8): take → follow; the follow does not use the bars: the planner gets item and count once
        AIGoals.Goal.source = "llm:gemini#30";
        AIPlanner.Rest.Add(new PlanStep("follow", null, 0));
        Check(AISmelt.GoalDone(s.W, s.Player, out done) && done.Contains("CopperBar을(를) 쓰는 단계가 없음"), "16d. take → follow: the words say no later step uses the bars: " + done);
        string unusedBars = AISmelt.UnusedAfterStep("llm:gemini#30", AIGoals.Goal.Text);
        Check(unusedBars == "CopperBar 9개" && AISmelt.UnusedAfterStep("llm:gemini#30", AIGoals.Goal.Text) == null,
            "16e. 재실기 N7: the planner reads 'CopperBar 9개' (the 2 + 7 this step took) once: " + unusedBars);
        AISmelt.GoalDone(s.W, s.Player, out _);
        Check(AISmelt.UnusedAfterStep("llm:gemini#31", AIGoals.Goal.Text) == null, "16f. another step (source) does not read this step's fact");
        AIPlanner.Rest.Clear(); AIGoals.Goal.source = "";

        // shared top-up and things in the way of the button
        s = new Scene();
        s.Slots[0] = Item(ObjectID.CopperOre, 10);
        s.Goal("put", ObjectID.CopperBar, 2, "station:Furnace@3,0");
        o = s.Options();
        Check(o.Count == 1 && o[0].actionMode == "put" && o[0].itemCount == 10, "17. someone's copper ore in the input: topped up (shared base)");
        res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Slots[0].amount == 20 && s.Dropped.Count == 0, "17b. the top-up lands on it: " + res);
        s = new Scene();
        s.Slots[0] = Item(ObjectID.TinOre, 10);
        s.Goal("put", ObjectID.CopperBar, 2, "station:Furnace@3,0");
        Check(s.Options().Count == 0 && AISmelt.StallNote(s.W, s.Player).Contains("TinOre 10개가 가공 중") && AISmelt.CheckGoal(s.W, s.Player, "put", ObjectID.CopperBar, 2, "station:Furnace@3,0") != null && AICraft.Presses.Count == 0,
            "18. another material still processing: no press (it would be dropped), the stall note and the planner say why");
        s.Slots[0] = Item(ObjectID.TinOre, 3);
        o = s.Options();
        Check(o.Count == 1 && o[0].actionMode == "clear" && o[0].itemCount == 3 && o[0].desc.StartsWith("먼저 꺼내기 — station:Furnace@3,0 입력 칸의 TinOre 3개"), "19. a tin leftover that makes nothing: take it out first: " + o.FirstOrDefault()?.desc);
        res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Slots[0].objectID == ObjectID.None && s.Count(s.Player, ObjectID.TinOre) == 3 && s.Options().Single().actionMode == "put", "19b. the leftover is in the bag; then the put is offered: " + res);
        s.Slots[2] = Item(ObjectID.TinBar, 3);
        o = s.Options();
        Check(o.Count == 1 && o[0].actionMode == "clear" && o[0].itemCount == 3 && AISmelt.CheckGoal(s.W, s.Player, "put", ObjectID.CopperBar, 2, "station:Furnace@3,0") == null, "20. another result in the output: take it out first (the planner accepts the put)");
        res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Count(s.Player, ObjectID.TinBar) == 3 && s.Slots[2].objectID == ObjectID.None && s.Dropped.Count == 0, "20b. the tin bars are in the bag, nothing dropped: " + res);
        s = new Scene(bagSlots: 1);
        s.Slots[2] = Item(ObjectID.TinBar, 3);
        s.Goal("put", ObjectID.CopperBar, 2, "station:Furnace@3,0");
        Check(s.Options().Count == 0 && AISmelt.StallNote(s.W, s.Player).Contains("받을 자리 없음") && AICraft.Presses.Count == 0, "21. bag full and another result in the output: no clear, no press (the button would drop it): " + AISmelt.StallNote(s.W, s.Player));

        // chests near the station (the button takes the bag first, then them)
        s = new Scene(ore: 7);
        var chest = s.Chest(8f, ObjectID.CopperOre, 40);
        s.Chest(20f, ObjectID.CopperOre, 99);   // 17 tiles from the furnace: not used
        s.Goal("put", ObjectID.CopperBar, 5, null);
        o = s.Options();
        Check(o.Count == 1 && o[0].itemCount == 25 && o[0].desc.Contains("가방 7개·상자 40개"), "22. bag 7 + a chest 5 tiles off 40: 5 bars' worth offered: " + o.FirstOrDefault()?.desc);
        Check(!AISmelt.PutShortage(s.W, s.Player, out _, out _), "22b. no shortage: the nearby chest counts");
        res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Slots[0].amount == 25 && s.Count(s.Player, ObjectID.CopperOre) == 0 && s.Count(chest, ObjectID.CopperOre) == 22, "23. the bag's 7 went first, then 18 from the chest: " + res);
        string cando = AISmelt.CanDoJson(s.W, s.Player, x => x);
        Check(cando.Contains("CopperBar: CopperOre 5개당 1개, 1개 약 4초, 지금 가방 0개·시설 근처 상자 22개로 최대 4개"), "24. can_do.smelt counts the bag and the nearby chests (not the far one): " + cando);
        s = new Scene(ore: 60);
        s.Goal("put", ObjectID.CopperBar, 12, null);
        res = s.Run(s.Options()[0]);
        Check(res.StartsWith("Done") && s.Slots[0].amount == 60 && s.Mod1.SequenceEqual(new[] { true, false, false }), "25. 12 bars: one x10 press (mod1) then two x1 presses: " + res);

        // stale: the input changed after the option was made
        s = new Scene();
        s.Goal("put", ObjectID.CopperBar, 2, null);
        o = s.Options();
        s.Slots[0] = Item(ObjectID.TinOre, 1);
        Check(AISmelt.Stale(s.W, s.Player, o[0]) != null, "26. an option whose input slot got another material is stale");

        // short: puts what there is; the shortage is reported for preparation
        s = new Scene(ore: 7);
        s.Goal("put", ObjectID.CopperBar, 5, null);
        o = s.Options();
        Check(o.Count == 1 && o[0].itemCount == 5, "27. 7 ore for 5 bars: one bar's worth (5 ore) is offered");
        Check(AISmelt.PutShortage(s.W, s.Player, out var mat, out int miss) && mat == ObjectID.CopperOre && miss == 18, "28. the step still lacks 18 ore (gather / take from a far chest)");
        var none = new Scene(ore: 0);
        Check(AISmelt.CheckGoal(none.W, none.Player, "put", ObjectID.CopperBar, 5, null)?.Contains("부족") == true, "29. no ore in the bag or nearby: the planner refuses the put");

        // out of view: walk there; the report says the last observation
        s = new Scene();
        s.Goal("put", ObjectID.CopperBar, 5, null);
        s.Run(s.Options()[0]);
        AIVision.Visible = false;
        s.Goal("take", ObjectID.CopperBar, 0, null);
        Check(AIGoals.Goal.where == "station:Furnace@3,0", "30. a take without where resolves to the station this character put the ore into");
        o = s.Options();
        Check(o.Count == 1 && o[0].kind == "dig" && o[0].desc.StartsWith("시설로 가기 — station:Furnace@3,0") && o[0].progress, "31. out of view: walk to the station first: " + o[0].desc);
        string st = AISmelt.StationsJson(s.W, s.Player, x => x);
        Check(st.Contains("화면 밖") && st.Contains("마지막 관측 기준 추정") && st.Contains("내가 넣은 기록 CopperBar 5개분") && !st.Contains("몫"), "32. smelt_stations out of view says it is the last observation's estimate: " + st);
        AIBase.Remembered.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(6, 0), openedUnix = 1, items = { [ObjectID.CopperOre] = 20 } });
        cando = AISmelt.CanDoJson(s.W, s.Player, x => x);
        Check(cando.Contains("지금 가방 5개·기억한 근처 상자 20개로 최대 5개"), "33. out of view can_do.smelt counts the remembered contents of opened chests near it: " + cando);
        AIBase.Remembered.Clear();
        AIVision.Visible = true;

        // the preparation note for a furnace-only material (AIBrain.Prep uses it; F4: the remembered furnace too)
        s.Slots[2] = Item(ObjectID.CopperBar, 4);
        string note = AISmelt.PrepNote(s.W, s.Player, ObjectID.CopperBar, 3, "CopperMiningPick의 재료");
        Check(note.Contains("craft로 만들지 않음") && note.Contains("station:Furnace@3,0(보임)") && note.Contains("smelt put(CopperBar 3개분, 재료 CopperOre 15개(가방 5개·시설 근처 상자 0개)") && note.Contains("smelt take") && note.Contains("출력에 CopperBar 4개 있음"),
            "34. the preparation note: smelt put at the known furnace -> take, never craft; the bars lying there are said: " + note);
        AIVision.Visible = false;
        Check(AISmelt.PrepNote(s.W, s.Player, ObjectID.CopperBar, 3, "x").Contains("station:Furnace@3,0(기억, 화면 밖)"), "35. a remembered furnace out of view is named in the note (F4)");
        AIVision.Visible = true;

        // memory and the ready call
        var d = new AIMemory.Data(); AISmelt.Export(d);
        AIAgent.Cur = new AIAgent(); AISmelt.Import(d);
        Check(AISmelt.LoadAt("station:Furnace@3,0")?.Expected == 5, "36. the record survives memory.json");
        AISmelt.LoadAt("station:Furnace@3,0").ReadyUnix = 1;
        AIGoals.Goal = new AIGoal { kind = GoalKind.Gather };
        string ready = AISmelt.TakeReady();
        Check(ready != null && ready.Contains("내가 넣어 둔 CopperBar 5개분 가공이 예상상 다 됐음") && AISmelt.TakeReady() == null, "37. smelt_ready: once when the put is expected done: " + ready);
        AISmelt.LoadAt("station:Furnace@3,0").Alerted = false;
        AIGoals.Goal = new AIGoal { kind = GoalKind.Smelt, mode = "take", where = "station:Furnace@3,0" };
        Check(AISmelt.TakeReady() == null, "38. no smelt_ready while the running step is the take at that station");

        // take of what someone else put (shared), and a take with nothing there
        s = new Scene();
        s.Slots[2] = Item(ObjectID.CopperBar, 4);
        s.Goal("take", ObjectID.None, 0, null);
        o = s.Options();
        Check(AIGoals.Goal.where == "station:Furnace@3,0" && o.Count == 1 && o[0].actionMode == "take" && o[0].itemCount == 4, "39. bars this character did not put: a take resolves to them and takes all 4");
        s.Slots[2] = default;
        Check(AISmelt.CheckGoal(s.W, s.Player, "take", ObjectID.CopperBar, 0, "station:Furnace@3,0")?.Contains("가공 중인 재료도 없음") == true, "40. nothing out and nothing coming in view: the planner refuses the take");
        s.Slots[0] = Item(ObjectID.CopperOre, 10); s.Slots[2] = Item(ObjectID.TinBar, 2);
        s.Goal("take", ObjectID.CopperBar, 0, "station:Furnace@3,0");
        o = s.Options();
        Check(o.Count == 1 && o[0].actionMode == "clear" && o[0].itemCount == 2, "41. tin bars in the output block the copper coming: take them out first");

        // a tag recipe (displayed cost and the automation's consumption differ): not supported, with the reason
        s = new Scene();
        Check(AISmelt.Recipe(s.W, ObjectID.Furnace, ObjectID.Glass) == null && AISmelt.CheckGoal(s.W, s.Player, "put", ObjectID.Glass, 1, "station:Furnace@3,0")?.Contains("태그 레시피") == true
            && AISmelt.CanDoJson(s.W, s.Player, x => x).Contains("Glass: smelt 지원 안 함 — 태그 레시피") && !AIPlayerSpikeMod.Logs.Any(x => x.Contains("Furnace Glass not supported")),
            "42. a tag recipe: no smelt recipe; the planner and can_do say why; logged once (in an earlier scene, not again)");

        ReviewFixes();

        Console.WriteLine(failed == 0 ? $"ALL {passed} CHECKS OK" : $"FAILED {failed} of {passed + failed}");
        return failed;
    }

    // review-smelting.md (2026-11-09): 고칠 것 1·2, 작은 것 1·2·4·6·7·8·9·10
    static void ReviewFixes()
    {
        const string F = "station:Furnace@3,0";
        long t0 = 2_000_000_000; long clock = t0;

        // 고칠 것 1: a recipe smelt does not handle (tag recipe / two per piece) still processes; its material is not taken out
        var s = new Scene();
        s.Slots[0] = Item(ObjectID.Mushroom, 1);
        s.Goal("put", ObjectID.CopperBar, 2, F);
        var o = s.Options();
        Check(o.Count == 0 && AICraft.Presses.Count == 0 && AISmelt.StallNote(s.W, s.Player).Contains("Mushroom 1개가 가공 중") && AISmelt.StallNote(s.W, s.Player).Contains("smelt가 다루지 않는 레시피")
            && AISmelt.CheckGoal(s.W, s.Player, "put", ObjectID.CopperBar, 2, F)?.Contains("가공 중") == true,
            "R1. a food-tag item the furnace's tag recipe (Glass) processes is someone's work: not taken out, no press, the step says it is processing: " + AISmelt.StallNote(s.W, s.Player));
        s.Slots[0] = Item(ObjectID.Clay, 8);
        o = s.Options();
        Check(o.Count == 0 && AISmelt.StallNote(s.W, s.Player).Contains("Clay 8개가 가공 중"), "R2. Clay 8 = one piece of the two-per-piece Brick recipe (4 x 2): processing, not taken out");
        s.Slots[0] = Item(ObjectID.Clay, 3);
        o = s.Options();
        Check(o.Count == 1 && o[0].actionMode == "clear" && o[0].itemCount == 3, "R3. Clay 3 (under that recipe's one piece) makes nothing: taken out first");
        s.Slots[0] = Item(ObjectID.Wood, 3);
        Check(s.Options().SingleOrDefault()?.actionMode == "clear", "R4. a material no recipe of the furnace takes: taken out first");

        // 고칠 것 2: a take beside a station whose material does not move — the wait is not progress after one piece + margin
        s = new Scene();
        AISmelt.Clock = () => clock;
        s.Slots[0] = Item(ObjectID.CopperOre, 25);
        s.Goal("take", ObjectID.CopperBar, 0, F);
        o = s.Options();
        Check(o.Count == 1 && o[0].kind == "smeltwait" && o[0].progress, "R5. material in, just seen: waiting beside it is the step's progress");
        for (int i = 0; i < 3; i++) { clock += 3; s.Options(); }
        clock += 1;   // 10 s without change (one piece 4 s + margin 5 s = 9 s)
        o = s.Options();
        string note = AISmelt.StallNote(s.W, s.Player);
        Check(o.Count == 1 && o[0].kind == "smeltwait" && !o[0].progress && o[0].desc.Contains("멈췄을 수 있음 — 전기·자동화 조건 확인") && o[0].desc.Contains("가공 타이머가 보이지 않음")
            && note.Contains("멈췄을 수 있음 — 전기·자동화 조건 확인") && note.Contains("10초째 그대로"),
            "R6. 10 s with nothing moving: the wait stays offered without progress; the stall words say it may have stopped (power / automation), the timer not seen: " + note);
        string rep = AISmelt.TakeStallReport();
        Check(rep != null && rep.Contains("멈췄을 수 있음") && AISmelt.TakeStallReport() == null, "R7. the upper LLM is told once (AIPlanner.TickSmelt sends it as action_replan): " + rep);
        clock += 1; s.Options();
        Check(AISmelt.TakeStallReport() == null, "R8. not told again while it stays stopped");
        s.Slots[0] = Item(ObjectID.CopperOre, 20); s.Slots[2] = Item(ObjectID.CopperBar, 1);
        clock += 1; o = s.Options();
        Check(o.Count == 2 && o[0].actionMode == "take" && o[1].kind == "smeltwait" && o[1].progress, "R9. it moved again (a bar out): take it, and the wait is progress again");
        s = new Scene();
        clock = t0; AISmelt.Clock = () => clock;
        s.Slots[0] = Item(ObjectID.CopperOre, 25);
        var timer = s.Em.GetBuffer<CraftingTimerSlotBuffer>(s.Furnace); timer.Add(new CraftingTimerSlotBuffer { timeLeftToCraft = 3.5f });
        s.Goal("take", ObjectID.CopperBar, 0, F);
        for (int i = 0; i < 4; i++) { clock += 3; timer[0] = new CraftingTimerSlotBuffer { timeLeftToCraft = 3.5f }; o = s.Options(); }
        Check(o.Count == 1 && !o[0].progress && o[0].desc.Contains("가공 타이머가 4초에서 멈춤"), "R10. a timer that stays at the same value is no progress either: " + o[0].desc);
        AISmelt.TakeStallReport();
        for (int i = 0; i < 4; i++) { clock += 3; timer[0] = new CraftingTimerSlotBuffer { timeLeftToCraft = 3.5f - i * 0.8f }; o = s.Options(); }
        Check(o.Count == 1 && o[0].progress, "R11. a running timer is progress (the wait counts again)");
        AISmelt.Clock = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // 작은 것 1: the same put set again keeps what it put; after the step is done a new one counts afresh
        s = new Scene(ore: 10);
        s.Goal("put", ObjectID.CopperBar, 5, F);
        s.Run(s.Options()[0]);
        s.Goal("put", ObjectID.CopperBar, 5, F);
        AISmelt.PutShortage(s.W, s.Player, out _, out int miss1);
        Check(miss1 == 15 && AISmelt.StallNote(s.W, s.Player).Contains("넣음 10"), "S1. the same smelt put set again (not keep) keeps its 10 ore put: 15 still missing, not 25");
        s.Goal("put", ObjectID.TinBar, 5, F);
        s.Goal("put", ObjectID.CopperBar, 5, F);
        AISmelt.PutShortage(s.W, s.Player, out _, out int miss2);
        Check(miss2 == 25, "S2. another step in between: the put counts afresh");
        s = new Scene(ore: 30);
        s.Goal("put", ObjectID.CopperBar, 2, F);
        s.Run(s.Options()[0]);
        Check(AISmelt.GoalDone(s.W, s.Player, out _), "S3a. the put of 2 is done");
        s.Goal("put", ObjectID.CopperBar, 2, F);
        Check(!AISmelt.GoalDone(s.W, s.Player, out _) && s.Options().Single().itemCount == 10, "S3. a done put set again is a new put (10 more ore)");

        // 작은 것 2: a press sent and cut before its check is decided by the observation, never pressed again
        s = new Scene(ore: 30);
        s.Goal("put", ObjectID.CopperBar, 2, F);
        var c = s.Options()[0];
        var sk = (SmeltSkill)AISmelt.Make(c); sk.Start(s.W, s.Player, 0f); sk.Tick(s.W, s.Player, 0.1f);   // the first press is sent
        Check(AICraft.Presses.Count == 1, "S4a. the first press is sent");
        sk.Cleanup(s.W);   // cut (a fight) before the server's move is seen
        o = s.Options();
        Check(o.Count == 1 && o[0].kind == "smeltwait" && o[0].desc.Contains("아직 관측으로 확인되지 않음") && AISmelt.Stale(s.W, s.Player, c) != null,
            "S4. while the press is not seen: only a short wait, and the old put option is stale (no second press): " + o.FirstOrDefault()?.desc);
        s.ServePress();
        o = s.Options();
        Check(s.Slots[0].amount == 5 && o.Count == 1 && o[0].actionMode == "put" && o[0].itemCount == 5 && AISmelt.StallNote(s.W, s.Player).Contains("넣음 5"),
            "S5. the press seen later is counted (5 of 10), the put goes on with the other 5 only");
        s = new Scene(ore: 30);
        long ck = t0; AISmelt.Clock = () => ck;
        s.Goal("put", ObjectID.CopperBar, 1, F);
        c = s.Options()[0];
        sk = (SmeltSkill)AISmelt.Make(c); sk.Start(s.W, s.Player, 0f); sk.Tick(s.W, s.Player, 0.1f); AICraft.Presses.Clear();   // the press is lost
        ck += AISmeltRules.SentWindow + 1;
        o = s.Options();
        Check(o.Count == 1 && o[0].actionMode == "put" && AIPlayerSpikeMod.Logs.Any(x => x.Contains("was never seen")), "S6. a press never seen within the window is given up (not counted); the put is offered again");
        AISmelt.Clock = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        // the output emptied by someone while the press is being checked: the bag + nearby chests' decrease confirms it
        s = new Scene(ore: 30);
        s.Slots[0] = Item(ObjectID.CopperOre, 5);
        s.Goal("put", ObjectID.CopperBar, 1, F);
        c = s.Options()[0];
        sk = (SmeltSkill)AISmelt.Make(c); sk.Start(s.W, s.Player, 0f); sk.Tick(s.W, s.Player, 0.1f);
        s.ServePress();                                        // input 5 -> 10
        s.Slots[0] = Item(ObjectID.CopperOre, 5);              // a piece is done meanwhile (5 ore used)...
        s.Slots[2] = default;                                  // ...and someone took its bar at once
        sk.Tick(s.W, s.Player, 0.2f);
        Check(sk.Status == SkillStatus.Done && AICraft.Presses.Count == 0 && AISmelt.GoalDone(s.W, s.Player, out _), "S7. input unchanged and the output taken by someone: the 5 ore gone from the bag confirm the press (no second press): " + sk.Reason);
        Check(AIBase.ButtonChestNotes > 0, "사실 수정 2026-11-09: a confirmed put reads the remembered chests near the station again (" + AIBase.ButtonChestNotes + " times so far)");
        // take: a move sent and cut is counted from the bag, the take does not take more than its count
        s = new Scene();
        s.Slots[2] = Item(ObjectID.CopperBar, 5);
        s.Goal("take", ObjectID.CopperBar, 2, F);
        c = s.Options()[0];
        sk = (SmeltSkill)AISmelt.Make(c); sk.Start(s.W, s.Player, 0f); sk.Tick(s.W, s.Player, 0.1f); sk.Cleanup(s.W);
        Check(s.Options().Single().kind == "smeltwait", "S8a. a take move not yet seen: only the short wait");
        AICraft.Requests.Dequeue(); s.Slots[2] = Item(ObjectID.CopperBar, 3); s.Bag[1] = Item(ObjectID.CopperBar, 2);   // the server moved 2
        o = s.Options();
        bool tok = AISmelt.GoalDone(s.W, s.Player, out string tdone);
        Check(o.Count == 0 && tok && tdone.Contains("2/2"), "S8. the move seen later counts: the take of 2 is done, nothing more taken: " + tdone);

        // 작은 것 4: what was taken out first gets the keep-or-store words in the step's completion
        s = new Scene();
        s.Slots[2] = Item(ObjectID.TinBar, 3);
        s.Goal("put", ObjectID.CopperBar, 1, F);
        s.Run(s.Options()[0]);
        s.Run(s.Options()[0]);
        bool pok = AISmelt.GoalDone(s.W, s.Player, out string pdone);
        Check(pok && pdone.Contains("먼저 꺼낸 TinBar 3개(가방): 꺼낸 TinBar 3개는 가방에 있음 — 남은 계획에 TinBar을(를) 쓰는 단계가 없음") && !pdone.Contains("\"do\":\"store\""),
            "S9 (S6). the put's completion says the tin bars taken out first (item, count, in the bag) and that no later step uses them, no store step form: " + pdone);
        AIPlanner.Rest.Add(new PlanStep("follow", null, 0));
        AISmelt.GoalDone(s.W, s.Player, out _);
        Check(AISmelt.UnusedAfterStep(AIGoals.Goal.source, AIGoals.Goal.Text) == "TinBar 3개", "S9b. 재실기 N7: what a put step took out first counts too (the same judgement)");
        AIPlanner.Rest.Clear();

        // 작은 것 6: smelt_ready once per put across a reload
        s = new Scene();
        s.Goal("put", ObjectID.CopperBar, 1, F);
        s.Run(s.Options()[0]);
        AISmelt.LoadAt(F).ReadyUnix = 1;
        AIGoals.Goal = new AIGoal { kind = GoalKind.Gather };
        Check(AISmelt.TakeReady() != null, "S10a. smelt_ready once");
        var d = new AIMemory.Data(); AISmelt.Export(d);
        AIAgent.Cur = new AIAgent(); AISmelt.Import(d);
        Check(AISmelt.LoadAt(F)?.Alerted == true && AISmelt.TakeReady() == null, "S10. the sent mark survives memory.json: not called again after a reload");

        // 작은 것 7: a put without where passes a nearer furnace held by another material
        s = new Scene();
        var far = s.AddFurnace(8);
        s.Slots[0] = Item(ObjectID.TinOre, 10);
        s.Goal("put", ObjectID.CopperBar, 1, null);
        Check(AIGoals.Goal.where == "station:Furnace@8,0" && s.Options().Single().actionMode == "put", "S11. the nearer furnace is busy with tin: the put resolves to the free one: " + AIGoals.Goal.where);
        s.Em.GetBuffer<ContainedObjectsBuffer>(far)[0] = Item(ObjectID.TinOre, 10);
        Check(AISmelt.CheckGoal(s.W, s.Player, "put", ObjectID.CopperBar, 1, null)?.Contains("다른 아는 시설도 지금 넣을 수 없음") == true, "S12. both busy: the planner refuses and says the others are busy too");

        // 작은 것 8: an input stopped by another result in the output is said as such
        s = new Scene();
        s.Slots[0] = Item(ObjectID.TinOre, 10); s.Slots[2] = Item(ObjectID.CopperBar, 3);
        s.Goal("put", ObjectID.CopperBar, 1, F);
        string why8 = AISmelt.CheckGoal(s.W, s.Player, "put", ObjectID.CopperBar, 1, F);
        string st8 = AISmelt.StationsJson(s.W, s.Player, x => x);
        Check(s.Options().Count == 0 && why8?.Contains("출력이 막혀 멈춤 — 출력을 꺼내면 이어짐") == true && st8.Contains("출력이 막혀 멈춤 — 출력을 꺼내면 이어짐"),
            "S13. tin ore behind copper bars in the output: 'stopped by the output — taking it out resumes it' in the check and smelt_stations: " + why8);

        // 작은 것 9: out of view, another material in the remembered input leaves no room for this one
        s = new Scene();
        s.Slots[0] = Item(ObjectID.CopperOre, 10);
        s.Goal("put", ObjectID.CopperBar, 1, F); s.Options();
        AIVision.Visible = false;
        string cd = AISmelt.CanDoJson(s.W, s.Player, x => x);
        Check(cd.Contains("TinBar: TinOre 5개당 1개") && cd.Contains("최대 0개(입력 칸 한도 0개)") && cd.Contains("(입력 칸 한도 9989개)"), "S14. remembered input CopperOre 10: TinBar's room is 0, CopperBar's the rest of the stack: " + cd);
        AIVision.Visible = true;

        // 작은 것 10: the preparation counts the ore as the put does (bag + chests near the furnace)
        s = new Scene(ore: 7);
        s.Chest(8f, ObjectID.CopperOre, 40);
        Check(AISmelt.PrepMaterial(s.W, s.Player, ObjectID.CopperBar, out var pm, out int pper, out int phave) && pm == ObjectID.CopperOre && pper == 5 && phave == 47, "S15. the preparation's ore for bars: bag 7 + nearby chest 40");
    }
}
