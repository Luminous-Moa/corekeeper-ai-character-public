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
        Check(o.Count == 1 && o[0].kind == "smelt" && o[0].actionMode == "put" && o[0].itemCount == 25 && o[0].smelt != null && o[0].smelt.Presses.Sum() == 5,
            "4. one put option: 25 ore -> 5 bars, by the recipe button: " + o.FirstOrDefault()?.key);
        Check(!AISmelt.GoalDone(s.W, s.Player, out _), "5. the put step is not done before anything is in");
        string res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Slots[0].objectID == ObjectID.CopperOre && s.Slots[0].amount == 25 && s.Bag[0].amount == 5 && s.PressesServed == 5 && s.Mod1.All(m => !m) && AICraft.Requests.Count == 0,
            "6. the skill presses the button 5 times (one bar's worth each), each confirmed in input slot 0; no normal move: " + res);
        Check(AIExperience.Confirmations.Contains("put|CopperBar|station:Furnace@3,0"), "confirmed put records output and selected furnace");
        Check(AISmelt.LoadAt("station:Furnace@3,0")?.Expected == 5, "7. the record of this character's put: 5 bars");
        Check(AISmelt.GoalDone(s.W, s.Player, out string done) && done.Contains("CopperBar 5개분"), "8. the put step is done by the confirmed input: " + done);
        Check(s.Options().Count == 0, "9. nothing more to put once the step's material is in");

        // take right after (beside the furnace): wait while it is smelting
        s.Goal("take", ObjectID.CopperBar, 0, "station:Furnace@3,0");
        s.Em.GetBuffer<CraftingTimerSlotBuffer>(s.Furnace).Add(new CraftingTimerSlotBuffer { timeLeftToCraft = 3f });
        o = s.Options();
        Check(o.Count == 1 && o[0].kind == "smeltwait" && o[0].waitSeconds == 5 && o[0].progress, "10. take while smelting: wait beside the furnace: " + o.FirstOrDefault()?.key);
        Check(!AISmelt.GoalDone(s.W, s.Player, out _), "11. the take step is not done while bars are coming");
        s.Slots[0] = Item(ObjectID.CopperOre, 15); s.Slots[2] = Item(ObjectID.CopperBar, 2);
        o = s.Options();
        Check(o.Count == 2 && o[0].kind == "smelt" && o[0].actionMode == "take" && o[0].itemCount == 2 && o[1].kind == "smeltwait", "12. two bars out: take 2, or wait for the rest");
        res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Bag.Any(x => x.objectID == ObjectID.CopperBar && x.amount == 2), "13. take moves 2 bars into the bag: " + res);
        Check(AIExperience.Confirmations.Contains("take|CopperBar|station:Furnace@3,0"), "confirmed take records actual furnace");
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
        Check(o.Count == 1 && o[0].actionMode == "clear" && o[0].itemCount == 3 && o[0].itemId == ObjectID.TinOre, "19. a tin leftover that makes nothing: take it out first: " + o.FirstOrDefault()?.key);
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
        Check(o.Count == 1 && o[0].itemCount == 25 && o[0].actionMode == "put", "22. bag 7 + a chest 5 tiles off 40: 5 bars' worth offered: " + o.FirstOrDefault()?.key);
        Check(!AISmelt.PutShortage(s.W, s.Player, out _, out _), "22b. no shortage: the nearby chest counts");
        res = s.Run(o[0]);
        Check(res.StartsWith("Done") && s.Slots[0].amount == 25 && s.Count(s.Player, ObjectID.CopperOre) == 0 && s.Count(chest, ObjectID.CopperOre) == 22, "23. the bag's 7 went first, then 18 from the chest: " + res);
        string cando = RenderCanDo(s);
        Check(cando.Contains("CopperBar: CopperOre 5개당 1개, 1개 약 4초, 지금 가방 0개·시설 10칸 안 상자 22개로 최대 4개"), "24. can_do.smelt counts the bag and the nearby chests (not the far one): " + cando);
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
        Check(o.Count == 1 && o[0].kind == "dig" && o[0].key == "dig:4,0" && o[0].progress, "31. out of view: walk to the station first: " + o[0].key);
        string st = RenderStations(s);
        Check(st.Contains("화면 밖") && st.Contains("마지막 관측 기준 추정") && st.Contains("내가 넣은 기록 CopperBar 5개분") && !st.Contains("몫"), "32. smelt_stations out of view says it is the last observation's estimate: " + st);
        AIBase.Remembered.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(6, 0), openedUnix = 1, items = { [ObjectID.CopperOre] = 20 } });
        cando = RenderCanDo(s);
        Check(cando.Contains("지금 가방 5개·시설 10칸 안 상자 20개로 최대 5개"), "33. out of view can_do.smelt counts the remembered contents of opened chests near it: " + cando);
        AIBase.Remembered.Clear();
        AIVision.Visible = true;

        // the preparation note for a furnace-only material (AIBrain.Prep uses it; F4: the remembered furnace too)
        s.Slots[2] = Item(ObjectID.CopperBar, 4);
        string note = AISmelt.PrepNote(s.W, s.Player, ObjectID.CopperBar, 3, "CopperMiningPick의 재료");
        Check(note.Contains("craft로 만들지 않음") && note.Contains("station:Furnace@3,0(보임)") && note.Contains("smelt put(CopperBar 3개분, 재료 CopperOre 15개(가방 5개·시설 10칸 안 상자 0개)") && note.Contains("smelt take") && note.Contains("출력에 CopperBar 4개 있음"),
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
        string ready = RenderTakeReady();
        Check(ready != null && ready.Contains("내가 넣어 둔 CopperBar 5개분 가공이 예상상 다 됐음") && RenderTakeReady() == null, "37. smelt_ready: once when the put is expected done: " + ready);
        AISmelt.LoadAt("station:Furnace@3,0").Alerted = false;
        AIGoals.Goal = new AIGoal { kind = GoalKind.Smelt, mode = "take", where = "station:Furnace@3,0" };
        Check(RenderTakeReady() == null, "38. no smelt_ready while the running step is the take at that station");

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
            && RenderCanDo(s).Contains("Glass: smelt 지원 안 함 — 태그 레시피") && !AIPlayerSpikeMod.Logs.Any(x => x.Contains("Furnace Glass not supported")),
            "42. a tag recipe: no smelt recipe; the planner and can_do say why; logged once (in an earlier scene, not again)");

        ReviewFixes();
        BaseStationB2Checks();

        Console.WriteLine(failed == 0 ? $"ALL {passed} CHECKS OK" : $"FAILED {failed} of {passed + failed}");
        return failed;
    }

    static void ClearedOutputChecks(string station, int mine)
    {
        var s = new Scene();
        s.Slots[2] = Item(ObjectID.TinBar, 3);
        int owed = 3 - mine;
        string me = AIAgent.Cur.Name;
        bool orderOn = AIShare.SmeltOrderOn;
        AIShare.SmeltOrderOn = true;
        AIShare.Order.Clear();
        AIShare.Calls.Clear();
        try
        {
            AIShare.Order.NotePut(me, station, "TinBar", "TinOre", mine, 1, 5);
            AIShare.Order.NotePut("Bob", station, "TinBar", "TinOre", owed, 2, 5);
            AIShare.OrderAllocHook = (key, item, output, coming, transit) =>
                AIShare.Order.Allocate(key, item, output, coming, me, transit, null, AIShare.OrderStateOf);
            var shares = AIShare.OrderAlloc(station, "TinBar", 3, 0, 0);
            AIShare.BackedAtHook = (item, key) => item == "TinBar" && key == station
                ? (shares.MineNow, 0, shares.AwayNow, 0) : (0, 0, 0, 0);
            s.Goal("put", ObjectID.CopperBar, 1, station);
            var g = AIGoals.Goal;
            g.source = "llm:test#9";
            AIPlanner.Rest.Add(new PlanStep("follow", null, 0));
            var clear = s.Options().Single();
            string cleared = s.Run(clear);
            bool moved = clear.actionMode == "clear" && clear.itemId == ObjectID.TinBar && clear.itemCount == 3
                && clear.smelt.Mine == mine && cleared.StartsWith("Done") && s.Count(s.Player, ObjectID.TinBar) == 3
                && s.Slots[2].objectID == ObjectID.None && s.PressesServed == 0 && !AISmelt.GoalDone(s.W, s.Player, out _);
            var put = s.Options().Single();
            string result = s.Run(put);
            bool done = AISmelt.GoalDone(s.W, s.Player, out string text);
            Check(moved && put.actionMode == "put" && put.itemId == ObjectID.CopperOre && put.itemCount == 5
                && result.StartsWith("Done") && s.PressesServed == 1 && s.Dropped.Count == 0 && done
                && text.Contains("넣기 확인 CopperOre 5개 = CopperBar 1개분") && !text.Contains("\"do\":\"store\"")
                && (mine == 0 ? !text.Contains("먼저 꺼낸") : text.Contains($"먼저 꺼낸 TinBar {mine}개(가방): 꺼낸 TinBar {mine}개는 가방에 있음 — 남은 계획에 TinBar을(를) 쓰는 단계가 없음")),
                $"S9: clear three bars before one press, report only my {mine} as retained: {text}");
            var batches = AISmelt.OwedAfterStep(g.source, g.Text);
            string notice = batches == null ? "" : AIReportEvents.RenderEvent(EventRecord.StorageDepositOwedPending(batches, true, g.source), 0, 0);
            string unused = AISmelt.UnusedAfterStep(g.source, g.Text);
            Check(unused == (mine == 0 ? null : $"TinBar {mine}개") && AIPlanRules.PauseAfterStep(unused, true, true) == (mine > 0)
                && AISmelt.UnusedAfterStep(g.source, g.Text) == null,
                $"S9b: only the unused personal share can pause the following step, read once (mine={mine}, unused={unused})");
            Check(AIShare.Order.MovedOpenOf("Bob", station, "TinBar") == owed
                && (owed == 0 ? batches == null && AIShare.Calls.Count == 0 && !text.Contains("내 몫 밖")
                    : batches?.Count == 1 && batches[0].Item == "TinBar" && batches[0].Total == owed
                      && AIShare.Calls.SequenceEqual(new[] { $"NoteOwedOrder TinBar {owed} {station}", $"MarkStepOwed TinBar {owed} {station}" })
                      && text.Contains($"내 몫 밖 TinBar {owed}") && notice.Contains($"TinBar {owed}(Bob {owed}(옮김))") && notice.Contains("기지 공용 상자에 맡김"))
                && AISmelt.OwedAfterStep(g.source, g.Text) == null,
                $"S9c: only the moved share reaches the deposit notice, read once (owed={owed}, notice={notice})");
        }
        finally
        {
            AIShare.BackedAtHook = null;
            AIShare.OrderAllocHook = null;
            AIShare.SmeltOrderOn = orderOn;
            AIShare.Order.Clear();
            AIShare.Calls.Clear();
            AIPlanner.Rest.Clear();
        }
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
        Check(o.Count == 1 && o[0].kind == "smeltwait" && !o[0].progress
            && note.Contains("멈췄을 수 있음 — 전기·자동화 조건 확인") && note.Contains("10초째 그대로"),
            "R6. 10 s with nothing moving: the wait stays offered without progress; the stall words say it may have stopped (power / automation), the timer not seen: " + note);
        SmeltStallFact rep = AISmelt.TakeStallReport();
        Check(rep != null && AISmeltRules.StallText(rep).Contains("멈췄을 수 있음") && AISmelt.TakeStallReport() == null, "R7. the upper LLM is told once (AIPlanner.TickSmelt sends it as action_replan): " + AISmeltRules.StallText(rep));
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
        Check(o.Count == 1 && !o[0].progress && AISmelt.StallNote(s.W, s.Player).Contains("멈췄을 수 있음"), "R10. a timer that stays at the same value is no progress either: " + AISmelt.StallNote(s.W, s.Player));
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
        Check(o.Count == 1 && o[0].kind == "smeltwait" && AISmelt.Stale(s.W, s.Player, c) != null,
            "S4. while the press is not seen: only a short wait, and the old put option is stale (no second press): " + o.FirstOrDefault()?.key);
        s.ServePress();
        AIExperience.Confirmations.Clear();
        o = s.Options();
        Check(AIExperience.Confirmations.Count == 0, "late confirmation keeps progress without crediting the new run");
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

        // S9: the whole output reaches the bag. Only the member's share can pause the plan as unused.
        foreach (int mine in new[] { 3, 1, 0 }) ClearedOutputChecks(F, mine);

        // 작은 것 6: smelt_ready once per put across a reload
        s = new Scene();
        s.Goal("put", ObjectID.CopperBar, 1, F);
        s.Run(s.Options()[0]);
        AISmelt.LoadAt(F).ReadyUnix = 1;
        AIGoals.Goal = new AIGoal { kind = GoalKind.Gather };
        Check(RenderTakeReady() != null, "S10a. smelt_ready once");
        var d = new AIMemory.Data(); AISmelt.Export(d);
        AIAgent.Cur = new AIAgent(); AISmelt.Import(d);
        Check(AISmelt.LoadAt(F)?.Alerted == true && RenderTakeReady() == null, "S10. the sent mark survives memory.json: not called again after a reload");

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
        string st8 = RenderStations(s);
        Check(s.Options().Count == 0 && why8?.Contains("출력이 막혀 멈춤 — 출력을 꺼내면 이어짐") == true && st8.Contains("출력이 막혀 멈춤 — 출력을 꺼내면 이어짐"),
            "S13. tin ore behind copper bars in the output: 'stopped by the output — taking it out resumes it' in the check and smelt_stations: " + why8);

        // 작은 것 9: out of view, another material in the remembered input leaves no room for this one
        s = new Scene();
        s.Slots[0] = Item(ObjectID.CopperOre, 10);
        s.Goal("put", ObjectID.CopperBar, 1, F); s.Options();
        AIVision.Visible = false;
        string cd = RenderCanDo(s);
        Check(cd.Contains("TinBar: TinOre 5개당 1개") && cd.Contains("최대 0개(입력 칸 한도 0개)") && cd.Contains("(입력 칸 한도 9989개)"), "S14. remembered input CopperOre 10: TinBar's room is 0, CopperBar's the rest of the stack: " + cd);
        AIVision.Visible = true;

        // 작은 것 10: the preparation counts the ore as the put does (bag + chests near the furnace)
        s = new Scene(ore: 7);
        s.Chest(8f, ObjectID.CopperOre, 40);
        Check(AISmelt.PrepMaterial(s.W, s.Player, ObjectID.CopperBar, out var pm, out int pper, out int phave) && pm == ObjectID.CopperOre && pper == 5 && phave == 47, "S15. the preparation's ore for bars: bag 7 + nearby chest 40");

        WalkStage5aSmeltChecks();
    }

    static void WalkStage5aSmeltChecks()
    {
        try
        {
            // 1) Offscreen furnace WITH a known route but confirmed material shortage -> 0 walk candidates + shortage stall reason + probe Eligible==false.
            var s = new Scene(ore: 0);
            AIVision.Visible = false;
            AIVision.VisibleAt = null;
            AIApproach.BlockedStands.Clear();
            s.Goal("put", ObjectID.CopperBar, 2, "station:Furnace@3,0");
            AIGoals.Goal.whereExplicit = true;
            var optsShort = s.Options();
            string stallShort = AISmelt.StallNote(s.W, s.Player);
            var probeShort = AISmelt.EvaluateSmeltApproach(s.W, s.Player, new AIObservation { pos = AIBody.Pos(s.W, s.Player) }, AIGoals.Goal, "", null);
            Check(optsShort.Count == 0 && stallShort.Contains("부족") && !probeShort.Eligible,
                "W5a-smelt-1. offscreen furnace with route + confirmed material shortage emits 0 walk and shortage reason: " + stallShort);

            // 2) Non-named put: A(3,0) has NO route, B(8,0) HAS route -> Candidates walks to B -> put at B -> GoalDone/LoadAt/take all keep B!
            s = new Scene(ore: 20);
            var furB = s.AddFurnace(8);
            s.Options(); // observe both furnaces into memory
            AIVision.Visible = false;
            AIApproach.BlockedStands.Clear();
            AIApproach.BlockedStands.Add(new int2(4, 0)); // A=(3,0) stand (4,0) blocked; B=(8,0) stand (9,0) open
            s.Goal("put", ObjectID.CopperBar, 2, null);
            AIGoals.Goal.whereExplicit = false;
            var optsWalkB = s.Options();
            Check(optsWalkB.Count == 1 && optsWalkB[0].kind == "dig" && optsWalkB[0].key == "dig:9,0",
                "W5a-smelt-2a. non-named put with A blocked & B reachable offers walk to B: " + optsWalkB.FirstOrDefault()?.key);

            // Arrive at B (only B visible) -> put at B -> GoalDone/LoadAt/follow-up take all preserve B!
            AIVision.VisibleAt = t => t.x == 8;
            var optsPutB = s.Options();
            Check(optsPutB.Count == 1 && optsPutB[0].actionMode == "put" && optsPutB[0].entity == furB,
                "W5a-smelt-2b. visible B offers put directly on B");
            string putBRes = s.Run(optsPutB[0]);
            bool doneBOk = AISmelt.GoalDone(s.W, s.Player, out string doneBMsg);
            Check(putBRes.StartsWith("Done") && doneBOk && doneBMsg.Contains("station:Furnace@8,0")
                && AISmelt.LoadAt("station:Furnace@8,0")?.Expected == 2 && AISmelt.LoadAt("station:Furnace@3,0") == null,
                "W5a-smelt-2c. GoalDone and LoadAt keep B (station:Furnace@8,0), never A: " + doneBMsg);
            AIVision.Visible = false;
            AIVision.VisibleAt = null;
            s.Goal("take", ObjectID.CopperBar, 0, null);
            Check(AIGoals.Goal.where == "station:Furnace@8,0",
                "W5a-smelt-2d. follow-up non-named take resolves to B: " + AIGoals.Goal.where);

            // 3) Visible unusable A (busy with TinOre) + offscreen usable B -> B executes (or enters approach when B has no route), never falsely CanActNow on A!
            s = new Scene(ore: 20);
            s.AddFurnace(8);
            s.Options(); // observe both
            s.Slots[0] = Item(ObjectID.TinOre, 10); // A(3,0) busy with TinOre
            AIVision.Visible = true;
            AIVision.VisibleAt = t => t.x == 3; // A visible, B offscreen
            AIApproach.BlockedStands.Clear();
            s.Goal("put", ObjectID.CopperBar, 2, null);
            AIGoals.Goal.whereExplicit = false;
            var optsVisUnusableA = s.Options();
            Check(optsVisUnusableA.Count == 1 && optsVisUnusableA[0].kind == "dig" && optsVisUnusableA[0].key == "dig:9,0",
                "W5a-smelt-3a. visible unusable A + offscreen usable B with route -> walk to B: " + optsVisUnusableA.FirstOrDefault()?.key);

            AIApproach.BlockedStands.Add(new int2(9, 0)); // B now also has no route -> probe MUST enter approach on B, NOT CanActNow from A!
            var probeVisUnusableA = AISmelt.EvaluateSmeltApproach(s.W, s.Player, new AIObservation { pos = AIBody.Pos(s.W, s.Player) }, AIGoals.Goal, "", null);
            Check(probeVisUnusableA.Eligible && !probeVisUnusableA.CanActNow && probeVisUnusableA.TargetKey == "station:Furnace@8,0" && probeVisUnusableA.RouteSteps < 0,
                $"W5a-smelt-3b. visible unusable A + offscreen usable B without route -> probe targets B with CanActNow=false (key={probeVisUnusableA.TargetKey} canAct={probeVisUnusableA.CanActNow})");

            // 4) Probe read-only: calling EvaluateSmeltApproach does not mutate LoadAt, Goal.where, or KnownStations count/keys.
            string whereBefore = AIGoals.Goal.where;
            int knownBefore = AISmelt.KnownStations(s.W, s.Player).Count;
            var loadABefore = AISmelt.LoadAt("station:Furnace@3,0");
            var loadBBefore = AISmelt.LoadAt("station:Furnace@8,0");
            _ = AISmelt.EvaluateSmeltApproach(s.W, s.Player, new AIObservation { pos = AIBody.Pos(s.W, s.Player) }, AIGoals.Goal, "", null);
            int knownAfter = AISmelt.KnownStations(s.W, s.Player).Count;
            Check(AIGoals.Goal.where == whereBefore && knownAfter == knownBefore
                && AISmelt.LoadAt("station:Furnace@3,0") == loadABefore && AISmelt.LoadAt("station:Furnace@8,0") == loadBBefore,
                "W5a-smelt-4. EvaluateSmeltApproach leaves Goal.where, KnownStations, and LoadAt unchanged");

            // 5) ApproachBlockFact excludes material-shortage facilities from alternatives.
            var sShortAlt = new Scene(ore: 0);
            sShortAlt.AddFurnace(8);
            sShortAlt.Options();
            AIVision.Visible = false;
            AIVision.VisibleAt = null;
            AIApproach.BlockedStands.Clear();
            sShortAlt.Goal("put", ObjectID.CopperBar, 2, null);
            AIGoals.Goal.whereExplicit = false;
            string factShortAlt = AISmelt.ApproachBlockFact(sShortAlt.W, sShortAlt.Player, AIGoals.Goal, "station:Furnace@3,0", 3, 0);
            Check(!factShortAlt.Contains("station:Furnace@8,0"),
                "W5a-smelt-5. ApproachBlockFact excludes confirmed material-shortage station B from alternatives: " + factShortAlt);

            // 6) Delta-1 C5-1: Independent new non-named goal clears previous activeStationKey (starts on A),
            //    whereas K1 HoldForK1 -> OnGoalSet restore preserves B!
            var sLife = new Scene(ore: 20);
            var furBLife = sLife.AddFurnace(8);
            sLife.Options(); // observe A(3,0) and B(8,0)
            AIVision.Visible = false;
            AIVision.VisibleAt = null;
            AIApproach.BlockedStands.Clear();
            AIApproach.BlockedStands.Add(new int2(4, 0)); // block A -> switches activeStationKey to B
            sLife.Goal("put", ObjectID.CopperBar, 2, null);
            AIGoals.Goal.whereExplicit = false;
            AIGoals.Goal.source = "llm:c5#old";
            var optsToB = sLife.Options();
            bool switchedToB = optsToB.Count == 1 && AISmelt.ActiveStationKeyOrGoal(AIGoals.Goal) == "station:Furnace@8,0";
            // (a) Independent new non-named goal while A is unblocked -> activeStationKey MUST reset to A!
            AIApproach.BlockedStands.Clear();
            sLife.Goal("put", ObjectID.CopperBar, 2, null);
            AIGoals.Goal.whereExplicit = false;
            AIGoals.Goal.source = "llm:c5#new";
            bool newGoalResetToA = AISmelt.ActiveStationKeyOrGoal(AIGoals.Goal) == "station:Furnace@3,0";
            // (b) K1 HoldForK1 (after partial progress 1/2 on B) -> intervening goal -> OnGoalSet restore with same source preserves B!
            var bLifeSlots = sLife.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(furBLife);
            sLife.Slots[0] = Item(ObjectID.CopperOre, 10);
            bLifeSlots[0] = Item(ObjectID.CopperOre, 10);
            bLifeSlots[2] = Item(ObjectID.CopperBar, 1); // 1 of 2 bars ready on B -> partial take sets Received=1 & activeStationKey=B
            AIVision.Visible = true;
            AIVision.VisibleAt = null;
            sLife.Options(); // observe both A and B
            AIVision.VisibleAt = t => t.x == 8; // B visible, A offscreen
            AIApproach.BlockedStands.Add(new int2(4, 0));
            sLife.Goal("take", ObjectID.CopperBar, 2, "station:Furnace@3,0");
            AIGoals.Goal.whereExplicit = false;
            AIGoals.Goal.source = "llm:c5#k1";
            var optsTakeB = sLife.Options();
            string takeBRes = optsTakeB.Count > 0 ? sLife.Run(optsTakeB[0]) : "";
            bool takeOnB = takeBRes.StartsWith("Done") && AIGoals.Goal.where == "station:Furnace@3,0" && AISmelt.ActiveStationKeyOrGoal(AIGoals.Goal) == "station:Furnace@8,0";
            bool heldK1 = AISmelt.HoldForK1();
            // Switch to an unrelated goal, then restore the exact K1 goal via OnGoalSet (with g.where still A so ONLY K1TakeHeld.ActiveStationKey can restore B!).
            AIApproach.BlockedStands.Clear();
            AIGoals.Goal = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 1, source = "llm:c5#other" };
            AIGoals.GoalRevision++;
            var k1Restored = new AIGoal { kind = GoalKind.Smelt, mode = "take", item = ObjectID.CopperBar, count = 2, where = "station:Furnace@3,0", whereExplicit = false, source = "llm:c5#k1" };
            AISmelt.OnGoalSet(sLife.W, sLife.Player, k1Restored);
            AIGoals.Goal = k1Restored;
            AIGoals.GoalRevision++;
            AISmelt.StepProgress(out _, out int k1Got);
            bool k1PreservedB = AIGoals.Goal.where == "station:Furnace@3,0" && AISmelt.ActiveStationKeyOrGoal(AIGoals.Goal) == "station:Furnace@8,0" && k1Got == 1;

            // (c) Zero-progress K1 wait (put=0, got=0) while activeStationKey=B still preserves B across K1 hold/restore.
            var sZeroK1 = new Scene(ore: 0);
            var furBZero = sZeroK1.AddFurnace(8);
            var bZeroSlots = sZeroK1.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(furBZero);
            sZeroK1.Slots[0] = Item(ObjectID.CopperOre, 10);
            bZeroSlots[0] = Item(ObjectID.CopperOre, 10);
            AIVision.Visible = true;
            AIVision.VisibleAt = null;
            sZeroK1.Options();
            AIVision.VisibleAt = t => t.x == 8;
            AIApproach.BlockedStands.Clear();
            AIApproach.BlockedStands.Add(new int2(4, 0));
            sZeroK1.Goal("take", ObjectID.CopperBar, 2, "station:Furnace@3,0");
            AIGoals.Goal.whereExplicit = false;
            AIGoals.Goal.source = "llm:c5#k1zero";
            sZeroK1.Options();
            AISmelt.StepProgress(out int zPut, out int zGot);
            bool heldZeroK1 = zPut == 0 && zGot == 0 && AISmelt.ActiveStationKeyOrGoal(AIGoals.Goal) == "station:Furnace@8,0" && AISmelt.HoldForK1();
            AIApproach.BlockedStands.Clear();
            AIGoals.Goal = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 1, source = "llm:c5#other2" };
            AIGoals.GoalRevision++;
            var k1ZeroRestored = new AIGoal { kind = GoalKind.Smelt, mode = "take", item = ObjectID.CopperBar, count = 2, where = "station:Furnace@3,0", whereExplicit = false, source = "llm:c5#k1zero" };
            AISmelt.OnGoalSet(sZeroK1.W, sZeroK1.Player, k1ZeroRestored);
            AIGoals.Goal = k1ZeroRestored;
            AIGoals.GoalRevision++;
            bool k1ZeroPreservedB = heldZeroK1 && AIGoals.Goal.where == "station:Furnace@3,0" && AISmelt.ActiveStationKeyOrGoal(AIGoals.Goal) == "station:Furnace@8,0";
            Check(switchedToB && newGoalResetToA && takeOnB && heldK1 && k1PreservedB && k1ZeroPreservedB,
                $"W5a-C5-1. Smelt station lifetime separates new goal reset (A={newGoalResetToA}) vs K1 restore (B={k1PreservedB}, held={heldK1}, got={k1Got}, zeroB={k1ZeroPreservedB})");

            // 7) Delta-1 C5-2: While executing on B (with g.where=A), ActiveStationKeyOrGoal, TakeWaitNow, ShareLookSig,
            //    smelt_ready busy exclusion, and HereAt all point to B!
            // (7a) Clean scene with NO LoadAt(B) so ShareLookSig only watches B via takeKey = ActiveStationKeyOrGoal(g)!
            var sSig = new Scene(ore: 0);
            var furBSig = sSig.AddFurnace(8);
            var bSigSlots = sSig.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(furBSig);
            sSig.Slots[0] = Item(ObjectID.CopperOre, 10);
            bSigSlots[0] = Item(ObjectID.CopperOre, 10);
            sSig.W.EntityManager.Set(sSig.Player, new Unity.Transforms.LocalTransform { Position = new float3(7, 0, 0) });
            AIVision.Visible = true;
            AIVision.VisibleAt = null;
            AISmelt.Clock = () => 1000;
            sSig.Options(); // observe both A and B
            AIVision.VisibleAt = t => t.x == 8; // B visible within reach of player(7,0), A offscreen
            AIApproach.BlockedStands.Clear();
            AIApproach.BlockedStands.Add(new int2(4, 0)); // A blocked -> switches activeStationKey to B
            sSig.Goal("take", ObjectID.CopperBar, 2, "station:Furnace@3,0");
            AIGoals.Goal.whereExplicit = false;
            var waitOptsSig = sSig.Options();
            string activeBSig = AISmelt.ActiveStationKeyOrGoal(AIGoals.Goal);
            bool waitNowB = AISmelt.TakeWaitNow(sSig.W, sSig.Player, out _, out _, out _, out string waitStation) && waitStation == "station:Furnace@8,0";
            long sigBeforeBChange = AISmelt.ShareLookSig();
            bSigSlots[2] = Item(ObjectID.CopperBar, 1); // B output changes -> ShareLookSig MUST change even with 0 LoadAt(B)!
            sSig.Options();
            long sigAfterBChange = AISmelt.ShareLookSig();
            bool hereB = AISmelt.HereAt(sSig.W, sSig.Player, activeBSig) && !AISmelt.HereAt(sSig.W, sSig.Player, "station:Furnace@3,0");
            // (7b) With a ready LoadAt(B), smelt_ready MUST exclude busy active station B even when g.where == A!
            var sReady = new Scene(ore: 20);
            var furBReady = sReady.AddFurnace(8);
            var bReadySlots = sReady.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(furBReady);
            sReady.W.EntityManager.Set(sReady.Player, new Unity.Transforms.LocalTransform { Position = new float3(7, 0, 0) });
            AIVision.Visible = true;
            AIVision.VisibleAt = null;
            AISmelt.Clock = () => 1000;
            sReady.Options();
            sReady.Slots[0] = Item(ObjectID.TinOre, 10);
            AIVision.VisibleAt = t => t.x == 8;
            AIApproach.BlockedStands.Clear();
            AIApproach.BlockedStands.Add(new int2(4, 0));
            sReady.Goal("put", ObjectID.CopperBar, 1, null);
            AIGoals.Goal.whereExplicit = false;
            var putBForLoad = sReady.Options();
            sReady.Run(putBForLoad[0]); // records LoadAt(B) at t=1000
            AISmelt.Clock = () => 1100; // past ready time
            bReadySlots[0] = Item(ObjectID.CopperOre, 10);
            sReady.Goal("take", ObjectID.CopperBar, 2, "station:Furnace@3,0");
            AIGoals.Goal.whereExplicit = false;
            sReady.Options(); // switches activeStationKey to B while g.where remains A
            var readyEvs = AISmelt.TakeReadyEvents();
            bool readyExcludesB = AISmelt.ActiveStationKeyOrGoal(AIGoals.Goal) == "station:Furnace@8,0"
                && !readyEvs.Any(e => e.StationKey == "station:Furnace@8,0");
            Check(activeBSig == "station:Furnace@8,0" && waitNowB && sigBeforeBChange != sigAfterBChange && hereB && readyExcludesB && waitOptsSig.Count >= 1,
                $"W5a-C5-2. Active B consistency across ActiveStationKeyOrGoal({activeBSig}), TakeWaitNow({waitNowB}), ShareLookSig({sigBeforeBChange != sigAfterBChange}), HereAt({hereB}), smelt_ready exclusion({readyExcludesB})");

            // 8) Delta-1 C5-3: Visible A holds ONLY others' share (BackedAt othersNow=3, myNow=0) + offscreen usable B ->
            //    probe MUST NOT treat A as CanActNow (0 fake handback when B has no route); when B opens, handback build has >= 1 real row!
            var sOther = new Scene(ore: 0);
            var furBOther = sOther.AddFurnace(8);
            sOther.Slots[2] = Item(ObjectID.CopperBar, 3); // A has 3 CopperBar output (all others' share)
            sOther.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(furBOther)[2] = Item(ObjectID.CopperBar, 2); // B has 2 CopperBar output
            AIVision.Visible = true;
            AIVision.VisibleAt = null;
            sOther.Options(); // observe both A(3,0) and B(8,0) with their outputs
            AIShare.BackedAtHook = (item, where) => where == "station:Furnace@3,0" ? (0, 0, 3, 0) : (0, 0, 0, 0);
            try
            {
                AIVision.Visible = true;
                AIVision.VisibleAt = t => t.x == 3; // A visible, B offscreen
                AIApproach.BlockedStands.Clear();
                AIApproach.BlockedStands.Add(new int2(9, 0)); // B has NO route
                sOther.Goal("take", ObjectID.CopperBar, 2, null);
                AIGoals.Goal.whereExplicit = false;
                var probeNoFakeHb = AISmelt.EvaluateSmeltApproach(sOther.W, sOther.Player, new AIObservation { pos = AIBody.Pos(sOther.W, sOther.Player) }, AIGoals.Goal, "", null);
                var optsWhenBBlocked = sOther.Options();

                // Now open B's route -> probe hands back on B AND real Candidates produces >= 1 row for B!
                AIApproach.BlockedStands.Clear();
                var probeHbB = AISmelt.EvaluateSmeltApproach(sOther.W, sOther.Player, new AIObservation { pos = AIBody.Pos(sOther.W, sOther.Player) }, AIGoals.Goal, "", null);
                var optsWhenBOpen = sOther.Options();
                Check(probeNoFakeHb.Eligible && !probeNoFakeHb.CanActNow && probeNoFakeHb.TargetKey == "station:Furnace@8,0" && probeNoFakeHb.RouteSteps < 0 && optsWhenBBlocked.Count == 0
                    && probeHbB.Eligible && probeHbB.RouteSteps >= 0 && probeHbB.TargetKey == "station:Furnace@8,0"
                    && optsWhenBOpen.Count >= 1 && optsWhenBOpen[0].key == "dig:9,0",
                    $"W5a-C5-3. Visible others-only A gives CanActNow=false (0 fake handback), and handback build on B has {optsWhenBOpen.Count} real rows");
            }
            finally
            {
                AIShare.BackedAtHook = null;
            }

            // 9) Delta-1 C12 (smelt): Visible station B blocked by another material (TinOre -> 0 actionable rows for CopperBar put)
            //    MUST NOT appear as an alternative in ApproachBlockFact!
            var sC12 = new Scene(ore: 20);
            var furBC12 = sC12.AddFurnace(8);
            sC12.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(furBC12)[0] = Item(ObjectID.TinOre, 10); // B occupied by TinOre!
            sC12.Options();
            AIVision.Visible = true;
            AIVision.VisibleAt = t => t.x == 8; // B visible and blocked by TinOre; A exhausted
            sC12.Goal("put", ObjectID.CopperBar, 2, null);
            AIGoals.Goal.whereExplicit = false;
            string factBlockedOther = AISmelt.ApproachBlockFact(sC12.W, sC12.Player, AIGoals.Goal, "station:Furnace@3,0", 3, 0);
            Check(!factBlockedOther.Contains("station:Furnace@8,0") && factBlockedOther.Contains("다른 적합 시설 없음"),
                "W5a-C12 smelt. Visible station blocked by other material (0 actionable rows) is excluded from ApproachBlockFact alternatives: " + factBlockedOther);

            // 10) S6_1: Smelt probe parity (4 fixes: PeekTransit, accumulated S.zero, readOnly LogOnce/OrderLogOnce, s.sent confirm wait)
            //     + offscreen alternative retention control + full State snapshot invariance before/after EvaluateSmeltApproach & ApproachBlockFact!
            string SnapshotSmeltState()
            {
                var stProp = typeof(AISmelt).GetProperty("S", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                object st = stProp.GetValue(null);
                var stType = st.GetType();
                var sb = new System.Text.StringBuilder();

                // S.zero._since
                var zero = stType.GetField("zero").GetValue(st);
                var since = (Dictionary<string, long>)zero.GetType().GetField("_since", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(zero);
                sb.Append("zero=[");
                foreach (var kv in since.OrderBy(x => x.Key, StringComparer.Ordinal)) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(',');
                sb.Append("];");

                // S.grace
                var grace = (Dictionary<string, SmeltComingGrace>)stType.GetField("grace").GetValue(st);
                var gFlags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                sb.Append("grace=[");
                foreach (var kv in grace.OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    var gObj = kv.Value;
                    var gt = typeof(SmeltComingGrace);
                    sb.Append(kv.Key).Append(':')
                        .Append(gt.GetField("_key", gFlags).GetValue(gObj)).Append('/')
                        .Append(gt.GetField("_n", gFlags).GetValue(gObj)).Append('/')
                        .Append(gt.GetField("_out", gFlags).GetValue(gObj)).Append('/')
                        .Append(gt.GetField("_got", gFlags).GetValue(gObj)).Append('/')
                        .Append(gt.GetField("_mine", gFlags).GetValue(gObj)).Append('/')
                        .Append(gt.GetField("_last", gFlags).GetValue(gObj)).Append('/')
                        .Append(gt.GetField("_at", gFlags).GetValue(gObj)).Append(',');
                }
                sb.Append("];");

                // S.logged
                var logged = (HashSet<string>)stType.GetField("logged").GetValue(st);
                sb.Append("logged=").Append(logged.Count).Append(':').Append(string.Join("|", logged.OrderBy(x => x, StringComparer.Ordinal))).Append(';');

                // S.orderLog (full keys/values, not just counts)
                var olog = stType.GetField("orderLog").GetValue(st);
                var oFlags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var oSaid = (HashSet<string>)typeof(SmeltOrderLogGate).GetField("_said", oFlags).GetValue(olog);
                var oAt = (Dictionary<string, long>)typeof(SmeltOrderLogGate).GetField("_at", oFlags).GetValue(olog);
                var oHeld = (Dictionary<string, string>)typeof(SmeltOrderLogGate).GetField("_held", oFlags).GetValue(olog);
                sb.Append("orderLog=[said:")
                    .Append(string.Join("|", oSaid.OrderBy(x => x, StringComparer.Ordinal)))
                    .Append(";at:")
                    .Append(string.Join("|", oAt.OrderBy(x => x.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)))
                    .Append(";held:")
                    .Append(string.Join("|", oHeld.OrderBy(x => x.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)))
                    .Append("];");

                // S.loads
                var loads = (Dictionary<string, SmeltLoad>)stType.GetField("loads").GetValue(st);
                sb.Append("loads=[");
                foreach (var kv in loads.OrderBy(x => x.Key, StringComparer.Ordinal))
                    sb.Append(kv.Key).Append(':').Append(kv.Value.Output).Append('/').Append(kv.Value.Expected).Append('/').Append(kv.Value.Taken).Append(',');
                sb.Append("];");

                // S.seen
                var seen = (Dictionary<string, SmeltView>)stType.GetField("seen").GetValue(st);
                sb.Append("seen=[");
                foreach (var kv in seen.OrderBy(x => x.Key, StringComparer.Ordinal))
                    sb.Append(kv.Key).Append(':').Append(kv.Value.InputItem).Append('=').Append(kv.Value.InputN).Append('/')
                        .Append(kv.Value.OutputItem).Append('=').Append(kv.Value.OutputN).Append(',');
                sb.Append("];");

                // S.sent
                var sent = stType.GetField("sent").GetValue(st);
                sb.Append("sent=").Append(sent != null ? sent.GetType().GetField("Key").GetValue(sent) : "null");
                return sb.ToString();
            }

            // (10a) PeekTransit: ore just left input into D6 gap (input=0, output=0) -> probe CanActNow matches Candidates smeltwait AND S.grace stays identical!
            {
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                var sc = new Scene(ore: 0);
                sc.Slots[0] = Item(ObjectID.CopperOre, 5); // 1 bar worth in input
                sc.Slots[2] = default;
                sc.Goal("take", ObjectID.CopperBar, 1, "station:Furnace@3,0");
                AIGoals.Goal.whereExplicit = true;
                var firstOpts = sc.Options(); // establishes SmeltComingGrace baseline (_n=1, _out=0)

                // Now ore leaves input before bar appears in output (within GraceMs).
                sc.Slots[0] = default;
                sc.Slots[2] = default;
                string snapBefore = SnapshotSmeltState();
                var probeTransit = AISmelt.EvaluateSmeltApproach(sc.W, sc.Player, new AIObservation { pos = AIBody.Pos(sc.W, sc.Player) }, AIGoals.Goal, "", null);
                _ = AISmelt.ApproachBlockFact(sc.W, sc.Player, AIGoals.Goal, "station:Furnace@9,0", 9, 0);
                string snapAfter = SnapshotSmeltState();
                var realTransitOpts = sc.Options();
                bool transitMatch = firstOpts.Count >= 1
                    && probeTransit.Eligible && probeTransit.CanActNow
                    && realTransitOpts.Count >= 1 && realTransitOpts.Any(c => c.kind == "smeltwait")
                    && snapBefore == snapAfter;
                Check(transitMatch,
                    $"S6_1-smelt-1. PeekTransit matches Candidates during input->output gap with 0 State mutations (probeCanAct={probeTransit.CanActNow} realRows={realTransitOpts.Count} immut={snapBefore == snapAfter})");
            }

            // (10b) Accumulated S.zero + readOnly OrderLogOnce/LogOnce:
            //       Moved share open, 0 in chest/bag, S.zero already stood past LostHoldMs -> PickWaitWouldApplyReadOnly is false (matches Candidates 0 rows),
            //       and probe does not mutate S.zero, S.orderLog, or S.logged!
            {
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                var sc = new Scene(ore: 0);
                sc.Slots[0] = default;
                sc.Slots[2] = Item(ObjectID.CopperBar, 2); // output holds others' share only
                AIShare.SmeltOrderOn = true;
                AIShare.Order.Clear();
                string me = AIAgent.Cur.Name;
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var entry = AIShare.Order.NotePut(me, "station:Furnace@3,0", "CopperBar", "CopperOre", 2, nowMs - 60000);
                entry.Moved = 2; // all 2 moved out, Left == 0, MovedOpen == 2
                AIShare.OrderAllocHook = (stKey, item, outN, coming, transit) => new SmeltAlloc
                {
                    Out = outN, In = coming, T = outN + coming,
                    Rows = { new SmeltAllocRow { E = new SmeltOrderEntry { Member = "Bob", Seq = 1 }, Left = 2, Now = 2, State = SmeltLineState.Away } },
                    AwayNow = 2,
                };
                AIShare.OrderReservedHook = (item, stKey) => (new List<(string, int, int)>(), 0, "");
                AIShare.UsableHook = _ => new ShareCount { UsableNow = 0, UsableWithComing = 0, StockNow = 2 };
                AIShare.StockOfHook = _ => new ShareStock { StationOut = { ["station:Furnace@3,0"] = 0 } };
                try
                {
                    sc.Goal("take", ObjectID.CopperBar, 2, "station:Furnace@3,0");
                    AIGoals.Goal.whereExplicit = true;

                    // Pre-seed S.zero as already stood past LostHoldMs (simulating prior zero ticks).
                    var stObj = typeof(AISmelt).GetProperty("S", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
                    var zeroWatch = (SmeltZeroWatch)stObj.GetType().GetField("zero").GetValue(stObj);
                    string backKey = $"station:Furnace@3,0|CopperBar|take|CopperBar|station:Furnace@3,0";
                    zeroWatch.Stood(backKey, true, nowMs - SmeltOrderBack.LostHoldMs - 5000);

                    string snapBefore = SnapshotSmeltState();
                    var probeLost = AISmelt.EvaluateSmeltApproach(sc.W, sc.Player, new AIObservation { pos = AIBody.Pos(sc.W, sc.Player) }, AIGoals.Goal, "", null);
                    string snapAfter = SnapshotSmeltState();
                    var realLostOpts = sc.Options();

                    // Contrast: reset S.zero to fresh (not yet stood LostHoldMs) -> both probe and Candidates wait (Unsure -> CanActNow=true, smeltwait row)!
                    zeroWatch.Forget(backKey);
                    string snapBeforeWait = SnapshotSmeltState();
                    var probeWait = AISmelt.EvaluateSmeltApproach(sc.W, sc.Player, new AIObservation { pos = AIBody.Pos(sc.W, sc.Player) }, AIGoals.Goal, "", null);
                    string snapAfterWait = SnapshotSmeltState();
                    var realWaitOpts = sc.Options();

                    bool ok = !probeLost.CanActNow && realLostOpts.Count == 0 && snapBefore == snapAfter
                        && probeWait.CanActNow && realWaitOpts.Count >= 1 && snapBeforeWait == snapAfterWait;
                    Check(ok,
                        $"S6_1-smelt-2. Accumulated S.zero & readOnly LogOnce/OrderLogOnce match Candidates (lostProbe={probeLost.CanActNow}/rows={realLostOpts.Count}/immut={snapBefore == snapAfter}, waitProbe={probeWait.CanActNow}/rows={realWaitOpts.Count}/immut={snapBeforeWait == snapAfterWait})");
                }
                finally
                {
                    AIShare.SmeltOrderOn = false;
                    AIShare.Order.Clear();
                    AIShare.OrderAllocHook = null;
                    AIShare.OrderReservedHook = null;
                    AIShare.UsableHook = null;
                    AIShare.StockOfHook = null;
                }
            }

            // (10c) s.sent != null confirm wait parity + offscreen alternative retention control (visible A blocked, offscreen B compatible -> B retained!).
            {
                var sc = new Scene(ore: 20);
                var furBSent = sc.AddFurnace(8);
                sc.Slots[0] = default;
                sc.Slots[2] = default; // output empty, but a take confirmation is still pending at A(3,0)!
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                AISmelt.Clock = () => 2000;
                sc.Options(); // observe both A(3,0) and B(8,0)
                sc.Goal("take", ObjectID.CopperBar, 1, "station:Furnace@3,0");
                AIGoals.Goal.whereExplicit = true;
                AISmelt.NoteSent(new AISmelt.Sent { Key = "station:Furnace@3,0", Mode = "take", Output = "CopperBar", Want = 1, BagBefore = 0, GoalKey = "take|CopperBar|station:Furnace@3,0" });
                string snapSentBefore = SnapshotSmeltState();
                var probeSent = AISmelt.EvaluateSmeltApproach(sc.W, sc.Player, new AIObservation { pos = AIBody.Pos(sc.W, sc.Player) }, AIGoals.Goal, "", null);
                string snapSentAfter = SnapshotSmeltState();
                var realSentOpts = sc.Options();
                bool sentOk = probeSent.Eligible && probeSent.CanActNow
                    && realSentOpts.Count >= 1 && realSentOpts[0].key.StartsWith("smeltwait:confirm:", StringComparison.Ordinal)
                    && snapSentBefore == snapSentAfter;

                // Control: visible A(3,0) blocked by TinOre (cannot act for CopperBar put), offscreen B(8,0) empty/open ->
                // ApproachBlockFact for blocked C(14,0) MUST exclude visible A(3,0) and RETAIN offscreen B(8,0)!
                var sc2 = new Scene(ore: 20);
                var furB2 = sc2.AddFurnace(8);
                var furC2 = sc2.AddFurnace(14);
                sc2.Slots[0] = Item(ObjectID.TinOre, 10); // visible A(3,0) blocked by another material
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                sc2.Options(); // observe A(3,0), B(8,0), C(14,0)
                AIVision.VisibleAt = t => t.x == 3; // ONLY A(3,0) visible; B(8,0) and C(14,0) offscreen
                sc2.Goal("put", ObjectID.CopperBar, 2, null);
                AIGoals.Goal.whereExplicit = false;
                string snapFactBefore = SnapshotSmeltState();
                string factOffscreenAlt = AISmelt.ApproachBlockFact(sc2.W, sc2.Player, AIGoals.Goal, "station:Furnace@14,0", 14, 0);
                string snapFactAfter = SnapshotSmeltState();
                bool offscreenAltOk = !factOffscreenAlt.Contains("station:Furnace@3,0")
                    && factOffscreenAlt.Contains("station:Furnace@8,0")
                    && snapFactBefore == snapFactAfter;
                Check(sentOk && offscreenAltOk,
                    $"S6_1-smelt-3. s.sent confirm wait parity (sent={sentOk}) & offscreen alternative control excludes visible blocked A while keeping offscreen B (ok={offscreenAltOk}: {factOffscreenAlt})");
            }

            // (10d) Read-only snapshot invariance across all three TakeShareOf log guards:
            //       SmeltOrderOn=false with order-book rows + SmeltTakeFresh shift + pre-seeded SmeltOrderOn=true overwrite check.
            {
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                var sc = new Scene(ore: 0);
                sc.Slots[0] = default;
                sc.Slots[2] = Item(ObjectID.CopperBar, 1); // bar just came out since last publish (outBoard=0)
                AIShare.SmeltOrderOn = false;
                AIShare.Order.Clear();
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                AIShare.Order.NotePut("Bob", "station:Furnace@3,0", "CopperBar", "CopperOre", 2, nowMs - 60000);
                AIShare.BackedAtHook = (item, stKey) => (0, 1, 0, 0); // myComing=1 -> Resplit moves 1 to myNow (oldTake=0 -> Takeable=1)
                AIShare.UsableHook = _ => new ShareCount { UsableNow = 0, UsableWithComing = 1, StockNow = 1 };
                AIShare.StockOfHook = _ => new ShareStock { StationOut = { ["station:Furnace@3,0"] = 0 } };
                try
                {
                    sc.Goal("take", ObjectID.CopperBar, 1, "station:Furnace@3,0");
                    AIGoals.Goal.whereExplicit = true;
                    string snapOffBefore = SnapshotSmeltState();
                    var probeOff = AISmelt.EvaluateSmeltApproach(sc.W, sc.Player, new AIObservation { pos = AIBody.Pos(sc.W, sc.Player) }, AIGoals.Goal, "", null);
                    string snapOffAfter = SnapshotSmeltState();

                    // Pre-seed orderLog with same head within HoldMs so an unguarded OrderLogOnce would overwrite _held[head]
                    // without changing dictionary counts, verifying full content snapshot detects value mutations too.
                    AIShare.SmeltOrderOn = true;
                    AIShare.OrderAllocHook = (stKey, item, outN, coming, transit) => new SmeltAlloc
                    {
                        Out = outN, In = coming, T = outN + coming,
                        Rows = { new SmeltAllocRow { E = new SmeltOrderEntry { Member = "Bob", Seq = 1 }, Left = 1, Now = 1, State = SmeltLineState.Away } },
                        AwayNow = 1,
                    };
                    var stObj = typeof(AISmelt).GetProperty("S", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
                    var olog = (SmeltOrderLogGate)stObj.GetType().GetField("orderLog").GetValue(stObj);
                    olog.Offer("take CopperBar at station:Furnace@3,0: seed-first", nowMs);
                    olog.Offer("take CopperBar at station:Furnace@3,0: seed-held", nowMs + 100);
                    string snapOnBefore = SnapshotSmeltState();
                    _ = AISmelt.EvaluateSmeltApproach(sc.W, sc.Player, new AIObservation { pos = AIBody.Pos(sc.W, sc.Player) }, AIGoals.Goal, "", null);
                    string snapOnAfter = SnapshotSmeltState();

                    Check(probeOff.CanActNow && snapOffBefore == snapOffAfter && snapOnBefore == snapOnAfter,
                        $"S6_4-smelt-1. Full snapshot invariance covers SmeltOrderOn=false order-book line, SmeltTakeFresh LogOnce, and same-count _held overwrite (offImmut={snapOffBefore == snapOffAfter} onImmut={snapOnBefore == snapOnAfter})");
                }
                finally
                {
                    AIShare.SmeltOrderOn = false;
                    AIShare.Order.Clear();
                    AIShare.BackedAtHook = null;
                    AIShare.OrderAllocHook = null;
                    AIShare.UsableHook = null;
                    AIShare.StockOfHook = null;
                }
            }

            // (10e) Clear confirmation must not count toward take progress: target take=1 CopperBar after clearing blocking TinBar stays CanActNow=true.
            {
                var sc = new Scene(ore: 0);
                sc.Slots[0] = Item(ObjectID.CopperOre, 5); // 1 CopperBar still coming
                sc.Slots[2] = default; // blocking TinBar was cleared into bag
                sc.Bag[1] = Item(ObjectID.TinBar, 1); // bag increased by 1 TinBar (seen=1 for clear)
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                AISmelt.Clock = () => 3000;
                sc.Options();
                sc.Goal("take", ObjectID.CopperBar, 1, "station:Furnace@3,0");
                AIGoals.Goal.whereExplicit = true;
                AISmelt.NoteSent(new AISmelt.Sent { Key = "station:Furnace@3,0", Mode = "clear", Output = "TinBar", Want = 1, BagBefore = 0, OutBefore = 1, GoalKey = "take|CopperBar|station:Furnace@3,0" });

                string snapBefore = SnapshotSmeltState();
                var probeClear = AISmelt.EvaluateSmeltApproach(sc.W, sc.Player, new AIObservation { pos = AIBody.Pos(sc.W, sc.Player) }, AIGoals.Goal, "", null);
                string snapAfter = SnapshotSmeltState();
                var realOpts = sc.Options();
                Check(probeClear.Eligible && probeClear.CanActNow && realOpts.Count >= 1 && snapBefore == snapAfter,
                    $"S6_4-smelt-2. Confirmed clear does not count as take progress (probeCanAct={probeClear.CanActNow} realRows={realOpts.Count} immut={snapBefore == snapAfter})");
            }

            // (10f) Non-direct-named pending confirm wait on active station A (no other candidates) fills TargetKey=A and triggers BeginBuild handback.
            {
                var sc = new Scene(ore: 0);
                sc.Slots[0] = default;
                sc.Slots[2] = default; // empty furnace -> 0 compatible stations
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                AISmelt.Clock = () => 4000;
                sc.Options();
                sc.Goal("take", ObjectID.CopperBar, 1, null);
                AIGoals.Goal.where = "";
                AIGoals.Goal.whereExplicit = false;
                var stObj = typeof(AISmelt).GetProperty("S", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
                stObj.GetType().GetField("activeStationKey").SetValue(stObj, "station:Furnace@3,0");
                AISmelt.NoteSent(new AISmelt.Sent { Key = "station:Furnace@3,0", Mode = "take", Output = "CopperBar", Want = 1, BagBefore = 0, GoalKey = "take|CopperBar|" });

                var probeHb = AISmelt.EvaluateSmeltApproach(sc.W, sc.Player, new AIObservation { pos = AIBody.Pos(sc.W, sc.Player) }, AIGoals.Goal, "station:Furnace@3,0", null);
                var daState = new DestApproachState();
                var enterProbe = new DestApproachProbe
                {
                    Eligible = true, DirectNamed = false, HasAlternative = false, CanActNow = false,
                    RouteSteps = -1, X = 3, Y = 0, Prefix = "가공 시설 접근",
                    TargetLabel = "가공 시설 Furnace (3,0)", TargetKey = "station:Furnace@3,0", StationId = "Furnace"
                };
                bool entered = AIDestApproachRules.BeginBuild(daState, 7, "smelt", in enterProbe, 12f, out _, out _, out _);
                bool stillActive = AIDestApproachRules.BeginBuild(daState, 7, "smelt", in probeHb, 1f, out _, out bool handedBack, out bool reEx);
                bool clockMarked = daState.KeyClocks.TryGetValue("station:Furnace@3,0", out var clk) && clk.HandedBackOnce;

                Check(probeHb.Eligible && probeHb.CanActNow && !probeHb.DirectNamed
                    && probeHb.TargetKey == "station:Furnace@3,0" && probeHb.StationId == "Furnace"
                    && entered && !stillActive && handedBack && !reEx && clockMarked,
                    $"S6_4-smelt-3. Non-direct-named pending confirm fills TargetKey={probeHb.TargetKey} and hands back once in BeginBuild (hb={handedBack} clockMarked={clockMarked})");
            }

            // (10g) Offscreen alternative B processing another ore (PutOpen=false) with route is included in BOTH ApproachBlockFact AND Candidates walk.
            {
                var sc = new Scene(ore: 20);
                var furBBusy = sc.AddFurnace(8);
                sc.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(furBBusy)[0] = Item(ObjectID.TinOre, 10); // B processing TinOre -> PutOpen(CopperBar) == false
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                sc.Options(); // observe both A(3,0) and B(8,0)
                AIVision.Visible = false;
                AIVision.VisibleAt = null;
                AIApproach.BlockedStands.Clear();
                AIApproach.BlockedStands.Add(new int2(4, 0)); // block A(3,0)'s stand tile; B(8,0)'s stand tile (9,0) remains routable
                sc.Goal("put", ObjectID.CopperBar, 2, null);
                AIGoals.Goal.whereExplicit = false;

                string factBusyAlt = AISmelt.ApproachBlockFact(sc.W, sc.Player, AIGoals.Goal, "station:Furnace@3,0", 3, 0);
                var walkOpts = sc.Options();
                bool factHasB = factBusyAlt.Contains("station:Furnace@8,0");
                bool candWalksB = walkOpts.Count >= 1 && walkOpts.Any(c => c.kind == "dig" && c.key == "dig:9,0");
                AIApproach.BlockedStands.Clear();
                Check(factHasB && candWalksB,
                    $"S6_4-smelt-4. Offscreen busy station B (PutOpen=false) appears in ApproachBlockFact ({factHasB}) and Candidates walk ({candWalksB}): {factBusyAlt}");
            }
        }
        finally
        {
            AIVision.Visible = true;
            AIVision.VisibleAt = null;
            AIApproach.BlockedStands.Clear();
            AIShare.BackedAtHook = null;
        }
    }

    static void BaseStationB2Checks()
    {
        var origCur = AIAgent.Cur;
        try
        {
            AIShare.Board.Clear();
            AIShare.StationState.Clear();
            AIShare.BaseOfHook = (x, y) => Math.Abs(x) <= 20 && Math.Abs(y) <= 20 ? "base" : null;

            // 1) Board-only base furnace (never read) + remembered-key duplicate in AIMemory + outside-base unviewed furnace:
            //    - Base key appears once in KnownStations (inBase=true, baseState=null) -> unknown row in world_facts v4 and N11' unknown can_do!
            //    - Outside-base unviewed furnace is NOT emitted to world_facts v4.
            var s = new Scene(ore: 20);
            AISmelt.Clock = () => 1000;
            AIVision.Visible = false;
            AIVision.VisibleAt = null;
            AIBaseStationSync.Apply(AIShare.Board, AIShare.StationState, "base", new List<BoardStation>
            {
                new BoardStation { Key = "station:Furnace@3,0", Kind = "Furnace", X = 3, Y = 0, SeenMs = 1_000_000, Process = true },
                new BoardStation { Key = "station:Furnace@8,0", Kind = "Furnace", X = 8, Y = 0, SeenMs = 1_000_000, Process = true },
            }, true, (x, y) => true, AIShare.BaseOfHook, 1_000_000, settled: true);
            // Put Furnace@3,0 into personal AIMemory as well (so Loop 2 picks it before Loop 3) and add an outside-base furnace at (50,0).
            AIMemory.Stations.Add(new AIMemory.Station { id = ObjectID.Furnace, tile = new int2(3, 0), seenUnix = 900 });
            AIMemory.Stations.Add(new AIMemory.Station { id = ObjectID.Furnace, tile = new int2(50, 0), seenUnix = 900 });

            var knownUnk = AISmelt.KnownStations(s.W, s.Player);
            var stUnk = AISmelt.CaptureStations(s.W, knownUnk, 1000);
            var cdUnk = AISmelt.CaptureCanDo(s.W, s.Player, knownUnk);
            var wfUnk = new ReportWorldFacts { Unix = 1000, Smelt = new SmeltStateFacts { Stations = stUnk } };
            string bjUnk = AIReportWorld.BridgeJson(wfUnk, x => x);
            string cdUnkJson = AIReportWorld.SmeltCanDoJson(new ReportWorldFacts { Unix = 1000, Smelt = new SmeltStateFacts { CanDo = cdUnk } }, x => x);
            Check(bjUnk.StartsWith("{\"v\":5,", StringComparison.Ordinal)
                && bjUnk.Contains("{\"key\":\"station:Furnace@3,0\",\"unknown\":true}")
                && bjUnk.Contains("{\"key\":\"station:Furnace@8,0\",\"unknown\":true}")
                && !bjUnk.Contains("station:Furnace@50,0")
                && knownUnk.Count(k => k.key == "station:Furnace@3,0") == 1
                && knownUnk.First(k => k.key == "station:Furnace@3,0").inBase
                && cdUnkJson.Contains("시설 칸 미확인 — 입력 여유·최대 수·남은 시간 미확인") && !cdUnkJson.Contains("9999"),
                "B2-1. Base board-only and AIMemory-duplicated base furnaces emit unknown v5 rows once each, omit outside-base unviewed, and mark can_do unknown (N11')");

            // 2) Teammate direct read with record=false must NOT populate StationState; record=true with valid buffer DOES populate StationState (without touching ShareBoard.Stations).
            s.Slots[0] = Item(ObjectID.CopperOre, 10);
            s.Slots[2] = Item(ObjectID.CopperBar, 4);
            s.Em.GetBuffer<CraftingTimerSlotBuffer>(s.Furnace).Add(new CraftingTimerSlotBuffer { timeLeftToCraft = 3f });
            AIAgent.Cur = new AIAgent { Name = "Gemini" };
            AIVision.Visible = true;
            AISmelt.Clock = () => 1010;
            AISmelt.InView(s.W, s.Player, record: false);
            Check(!AIShare.TryGetBaseStationReportState("station:Furnace@3,0", out _, out _),
                "B2-2a. InView(record:false) does not write shared BaseStationState.ReportState");

            AISmelt.InView(s.W, s.Player, record: true);
            bool hasShared = AIShare.TryGetBaseStationReportState("station:Furnace@3,0", out var shared3, out _);
            bool boardUnchanged = AIShare.Board.Stations.TryGetValue("station:Furnace@3,0", out var boardRow) && !boardRow.StateKnown;
            Check(hasShared && shared3.InputItem == "CopperOre" && shared3.InputN == 10 && shared3.OutputItem == "CopperBar" && shared3.OutputN == 4 && shared3.Coming == 2 && shared3.StateMs > 0 && boardUnchanged,
                "B2-2b. Teammate InView(record:true) writes raw read-time ReportState into BaseStationState without mutating ShareBoard.Stations");

            // 3) Member A (out of view, never saw slots) reads teammate's shared base read without elapsed-time output advancement!
            AIAgent.Cur = origCur;
            AIVision.Visible = false;
            AISmelt.Clock = () => 1200; // 190 s later: must NOT advance pending into output!
            var knownA = AISmelt.KnownStations(s.W, s.Player);
            var stA = AISmelt.CaptureStations(s.W, knownA, 1200);
            var cdA = AISmelt.CaptureCanDo(s.W, s.Player, knownA);
            string bjA = AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = 1200, Smelt = new SmeltStateFacts { Stations = stA } }, x => x);
            string cdAJson = AIReportWorld.SmeltCanDoJson(new ReportWorldFacts { Unix = 1200, Smelt = new SmeltStateFacts { CanDo = cdA } }, x => x);
            var row3 = cdA.First(c => c.Key == "station:Furnace@3,0").Rows.First(r => r.Output == "CopperBar");
            var row8 = cdA.First(c => c.Key == "station:Furnace@8,0").Rows.First(r => r.Output == "CopperBar");
            Check(bjA.Contains("\"key\":\"station:Furnace@3,0\",\"pending_item\":\"CopperBar\",\"pending\":2,\"out_item\":\"CopperBar\",\"out_now\":4,\"left_s\":7,\"done_est\":false,\"stalled\":false")
                && bjA.Contains("{\"key\":\"station:Furnace@8,0\",\"unknown\":true}")
                && row3.InputRoom == AISmeltRules.OutputCap - 10 && Math.Abs(row3.LeftNow - 7f) < 0.01f
                && row8.InputRoom == -1 && row8.LeftNow < 0f
                && cdAJson.Contains("입력 칸 한도 9989개"),
                "B2-3. Member A uses teammate's shared base read at read-time quantities (no elapsed advancement) while unread @8,0 stays unknown in v4 and can_do");

            // 4) Invalid entity (missing ContainedObjectsBuffer) in view must NOT count as a valid empty read!
            var badEnt = s.Em.New();
            s.Em.Set(badEnt, new LocalTransform { Position = new float3(8, 0, 0) });
            s.Em.Set(badEnt, new ObjectDataCD { objectID = ObjectID.Furnace });
            s.Em.Set(badEnt, new CraftingCD { craftingType = CraftingType.ProcessResources, outputSlotIndex = 2 });
            // Deliberately no ContainedObjectsBuffer on badEnt!
            AIVision.VisibleAt = t => t.x == 8 && t.y == 0;
            var knownBad = AISmelt.KnownStations(s.W, s.Player, record: true);
            var stBad = AISmelt.CaptureStations(s.W, knownBad, 1200);
            string bjBad = AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = 1200, Smelt = new SmeltStateFacts { Stations = stBad } }, x => x);
            Check(!AIShare.TryGetBaseStationReportState("station:Furnace@8,0", out _, out _)
                && bjBad.Contains("{\"key\":\"station:Furnace@8,0\",\"unknown\":true}"),
                "B2-4. Visible station without ContainedObjectsBuffer is not counted as a successful empty read and remains unknown");

            // 5) Valid empty base furnace read emits 0/0 (NOT unknown) and full InputRoom=9999, LeftNow=0.
            s.Em.Buffer(badEnt, new InventoryBuffer { startIndex = 0, size = 3 });
            s.Em.Buffer(badEnt, default(ContainedObjectsBuffer), default(ContainedObjectsBuffer), default(ContainedObjectsBuffer));
            AISmelt.Clock = () => 1210;
            var knownEmpty = AISmelt.KnownStations(s.W, s.Player, record: true);
            var stEmpty = AISmelt.CaptureStations(s.W, knownEmpty, 1210);
            var cdEmpty = AISmelt.CaptureCanDo(s.W, s.Player, knownEmpty);
            string bjEmpty = AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = 1210, Smelt = new SmeltStateFacts { Stations = stEmpty } }, x => x);
            var row8Empty = cdEmpty.First(c => c.Key == "station:Furnace@8,0").Rows.First(r => r.Output == "CopperBar");
            Check(bjEmpty.Contains("\"key\":\"station:Furnace@8,0\",\"pending_item\":\"\",\"pending\":0,\"out_item\":\"\",\"out_now\":0,\"left_s\":-1,\"done_est\":false,\"stalled\":false")
                && !bjEmpty.Contains("\"unknown\":true")
                && row8Empty.InputRoom == AISmeltRules.OutputCap && row8Empty.LeftNow == 0f,
                "B2-5. Valid empty base furnace read emits 0/0 read row (not unknown) and known empty can_do");

            // ---- B3 (T13/T14): ReadDue slot sharing, Disabled, consecutive <2s report, unload 4+2 preservation, read failure, reload, blocked/timer-hidden, outside-base estimation, demolish
            AIShare.Board.Clear();
            AIShare.StationState.Clear();
            AIMemory.Stations.Clear();
            var sb3 = new Scene(ore: 20);
            sb3.Slots[0] = Item(ObjectID.CopperOre, 10);
            sb3.Slots[2] = Item(ObjectID.CopperBar, 4);
            sb3.Em.GetBuffer<CraftingTimerSlotBuffer>(sb3.Furnace).Add(new CraftingTimerSlotBuffer { timeLeftToCraft = 3f });
            // Mark furnace entity Disabled (>109 tiles from cameras) and keep member out of view.
            sb3.Em.Set(sb3.Furnace, new Disabled());
            AIVision.Visible = false;
            AIVision.VisibleAt = null;
            AISmelt.Clock = () => 2000;
            var basesB3 = new List<ShareBase> { new ShareBase("base", true, 0, 0) };
            AIBaseStationSync.Apply(AIShare.Board, AIShare.StationState, "base", new List<BoardStation>
            {
                new BoardStation { Key = "station:Furnace@3,0", Kind = "Furnace", X = 3, Y = 0, SeenMs = 2_000_000, Process = true },
            }, true, (x, y) => true, AIShare.BaseOfHook, 2_000_000, settled: true);

            // B3-1: Report 1 via ReadDue slot read on Disabled furnace -> does NOT touch S.seen/S.watch/ShareBoard.Stations, updates all report outputs with 방금 읽음.
            AIBaseStationSync.BeginReportRead(AIShare.StationState);
            bool read1Ok = AISmelt.TryReadBaseReportState(sb3.W, sb3.Furnace, ObjectID.Furnace, new int2(3, 0), 2_000_000, out var rs1);
            AIBaseStationSync.ApplyReportStates(AIShare.Board, AIShare.StationState, "base", new List<BoardStation> { rs1 }, AIShare.BaseOfHook, markFresh: true, existingOnly: false);
            var kB3_1 = AISmelt.KnownStations(sb3.W, sb3.Player);
            var bfB3_1 = AISmelt.CaptureBaseFurnaceStates(kB3_1);
            var stB3_1 = AISmelt.CaptureStations(sb3.W, kB3_1, 2000);
            var cdB3_1 = AISmelt.CaptureCanDo(sb3.W, sb3.Player, kB3_1);
            var teamB3_1 = AIShareBoard.BuildTeam(AIShare.Board, "Claude", new HashSet<string>(bfB3_1.Keys), basesB3, 0, 0, new List<TeamSharedRow>(), null, ms => AIBaseStock.Ago(2_000_000, ms), 2_000_000, null, null, null, bfB3_1);
            string teamLine1 = string.Join(" | ", AIShareBoard.RenderBaseLines(teamB3_1));
            string recLine1 = AIReportWorld.SmeltStationsJson(new ReportWorldFacts { Unix = 2000, Smelt = new SmeltStateFacts { Stations = stB3_1 } }, null, x => x);
            string v4_1 = AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = 2000, Smelt = new SmeltStateFacts { Stations = stB3_1 } }, x => x);
            var stRep1 = AIShare.Board.ReportBaseFurnaceStations((x, y) => AIShare.BaseOfHook(x, y) != null, bfB3_1);
            var eval1 = AIShareClaims.EvaluateReportItemShare(null, AIShare.Board.ChestStockOf("CopperBar", (x, y) => AIShare.BaseOfHook(x, y) != null), stRep1, "Claude", "CopperBar", 2_000_000, smeltOrderOn: false, null, null, includeOutsideBase: false);
            bool noExecLeak = !AIShare.Board.Stations["station:Furnace@3,0"].StateKnown && kB3_1[0].live == null;
            Check(read1Ok && noExecLeak
                && teamLine1.Contains("station:Furnace@3,0 가공 중(CopperOre 10→CopperBar, 약 7초, 출력 4), 방금 읽음")
                && recLine1.Contains("station:Furnace@3,0: 입력 CopperOre 10개(CopperBar 2개분), 출력 CopperBar 4개(기지 공용), 남은 약 7초, 방금 읽음")
                && v4_1.Contains("\"key\":\"station:Furnace@3,0\",\"pending_item\":\"CopperBar\",\"pending\":2,\"out_item\":\"CopperBar\",\"out_now\":4,\"left_s\":7,\"done_est\":false,\"stalled\":false")
                && cdB3_1[0].Rows.First(r => r.Output == "CopperBar").InputRoom == AISmeltRules.OutputCap - 10
                && eval1.Valid && eval1.Stock.StationNow == 4 && eval1.Stock.StationComing == 2 && eval1.Count.StockNow == 4 && eval1.Count.Coming == 2,
                "B3-1. Disabled base furnace read via TryReadBaseReportState aligns team.base, team.shared (ReportBaseFurnaceStations+EvaluateReportItemShare), recovered smelt_stations, can_do, and world_facts without touching execution Stations or Known.live");

            // B3-2: Report 2 within 2s (teammate put/took -> 25 ore, 1 bar) with existingOnly:true updates immediately without changing Missed.
            AIShare.StationState.Row("station:Furnace@3,0").Missed = 1;
            sb3.Slots[0] = Item(ObjectID.CopperOre, 25);
            sb3.Slots[2] = Item(ObjectID.CopperBar, 1);
            AISmelt.Clock = () => 2001;
            AIBaseStationSync.BeginReportRead(AIShare.StationState);
            bool read2Ok = AISmelt.TryReadBaseReportState(sb3.W, sb3.Furnace, ObjectID.Furnace, new int2(3, 0), 2_000_800, out var rs2);
            AIBaseStationSync.ApplyReportStates(AIShare.Board, AIShare.StationState, "base", new List<BoardStation> { rs2 }, AIShare.BaseOfHook, markFresh: true, existingOnly: true);
            var kB3_2 = AISmelt.KnownStations(sb3.W, sb3.Player);
            var stB3_2 = AISmelt.CaptureStations(sb3.W, kB3_2, 2001);
            string v4_2 = AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = 2001, Smelt = new SmeltStateFacts { Stations = stB3_2 } }, x => x);
            Check(read2Ok && AIShare.StationState.Row("station:Furnace@3,0").Missed == 1
                && v4_2.Contains("\"key\":\"station:Furnace@3,0\",\"pending_item\":\"CopperBar\",\"pending\":5,\"out_item\":\"CopperBar\",\"out_now\":1"),
                "B3-2. Consecutive report within 2s sees teammate put/take immediately while preserving Missed");

            // B3-3: Unload (180s later, BeginReportRead without ApplyReportStates) keeps 1+5 and StateMs without elapsed advancement; transient read failure also keeps it; reload replaces it.
            sb3.Slots[0] = Item(ObjectID.CopperOre, 10);
            sb3.Slots[2] = Item(ObjectID.CopperBar, 4);
            // First refresh to 4+2 at t=2002 so we test the canonical 4+2 unload scenario.
            AISmelt.Clock = () => 2002;
            AIBaseStationSync.BeginReportRead(AIShare.StationState);
            AISmelt.TryReadBaseReportState(sb3.W, sb3.Furnace, ObjectID.Furnace, new int2(3, 0), 2_002_000, out var rs42);
            AIBaseStationSync.ApplyReportStates(AIShare.Board, AIShare.StationState, "base", new List<BoardStation> { rs42 }, AIShare.BaseOfHook, markFresh: true, existingOnly: true);
            // Now unload + advance 180s -> must keep 4+2, Left=7, and show 마지막 판독 3분 전.
            AISmelt.Clock = () => 2182;
            AIBaseStationSync.BeginReportRead(AIShare.StationState);
            var kUnl = AISmelt.KnownStations(sb3.W, sb3.Player);
            var bfUnl = AISmelt.CaptureBaseFurnaceStates(kUnl);
            var stUnl = AISmelt.CaptureStations(sb3.W, kUnl, 2182);
            var teamUnl = AIShareBoard.BuildTeam(AIShare.Board, "Claude", new HashSet<string>(bfUnl.Keys), basesB3, 0, 0, new List<TeamSharedRow>(), null, ms => AIBaseStock.Ago(2_182_000, ms), 2_182_000, null, null, null, bfUnl);
            string teamLineUnl = string.Join(" | ", AIShareBoard.RenderBaseLines(teamUnl));
            string recLineUnl = AIReportWorld.SmeltStationsJson(new ReportWorldFacts { Unix = 2182, Smelt = new SmeltStateFacts { Stations = stUnl } }, null, x => x);
            string v4Unl = AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = 2182, Smelt = new SmeltStateFacts { Stations = stUnl } }, x => x);
            // Transient read failure on invalid entity (missing buffer): TryReadBaseReportState returns false and previous 4+2 stays!
            var badFail = sb3.Em.New();
            sb3.Em.Set(badFail, new LocalTransform { Position = new float3(3, 0, 0) });
            sb3.Em.Set(badFail, new ObjectDataCD { objectID = ObjectID.Furnace });
            sb3.Em.Set(badFail, new CraftingCD { craftingType = CraftingType.ProcessResources, outputSlotIndex = 2 });
            bool failRes = AISmelt.TryReadBaseReportState(sb3.W, badFail, ObjectID.Furnace, new int2(3, 0), 2_185_000, out _);
            bool keptAfterFail = AIShare.TryGetBaseStationReportState("station:Furnace@3,0", out var keptSt, out bool keptFresh)
                && !keptFresh && keptSt.OutputN == 4 && keptSt.Coming == 2 && keptSt.StateMs == 2_002_000;
            // Reload with new slots (6 bars, 0 ore): replaces previous state with 방금 읽음.
            sb3.Slots[0] = default;
            sb3.Slots[2] = Item(ObjectID.CopperBar, 6);
            sb3.Em.GetBuffer<CraftingTimerSlotBuffer>(sb3.Furnace).Clear();
            AISmelt.Clock = () => 2200;
            AIBaseStationSync.BeginReportRead(AIShare.StationState);
            bool reloadOk = AISmelt.TryReadBaseReportState(sb3.W, sb3.Furnace, ObjectID.Furnace, new int2(3, 0), 2_200_000, out var rsReload);
            AIBaseStationSync.ApplyReportStates(AIShare.Board, AIShare.StationState, "base", new List<BoardStation> { rsReload }, AIShare.BaseOfHook, markFresh: true, existingOnly: true);
            bool reloaded = AIShare.TryGetBaseStationReportState("station:Furnace@3,0", out var relSt, out bool relFresh)
                && relFresh && relSt.OutputN == 6 && relSt.Coming == 0 && relSt.StateMs == 2_200_000;
            Check(teamLineUnl.Contains("마지막 판독 3분 전") && recLineUnl.Contains("마지막 판독 3분 0초 전")
                && v4Unl.Contains("\"key\":\"station:Furnace@3,0\",\"pending_item\":\"CopperBar\",\"pending\":2,\"out_item\":\"CopperBar\",\"out_now\":4,\"left_s\":7,\"done_est\":false,\"stalled\":false")
                && !failRes && keptAfterFail && reloadOk && reloaded,
                "B3-3. Unloaded base keeps 4+2 and StateMs without elapsed advancement, read failure keeps prior state, and reload replaces it");

            // B3-4: Output-blocked (TinOre input + CopperBar output) and timer-hidden preserve quantities; outside-base keeps elapsed estimation; demolish clears state.
            sb3.Slots[0] = Item(ObjectID.TinOre, 10);
            sb3.Slots[2] = Item(ObjectID.CopperBar, 3);
            AIBaseStationSync.BeginReportRead(AIShare.StationState);
            bool blkOk = AISmelt.TryReadBaseReportState(sb3.W, sb3.Furnace, ObjectID.Furnace, new int2(3, 0), 2_210_000, out var rsBlk);
            AIBaseStationSync.ApplyReportStates(AIShare.Board, AIShare.StationState, "base", new List<BoardStation> { rsBlk }, AIShare.BaseOfHook, markFresh: true, existingOnly: true);
            var kBlk = AISmelt.KnownStations(sb3.W, sb3.Player);
            var bfBlk = AISmelt.CaptureBaseFurnaceStates(kBlk);
            var stRepBlk = AIShare.Board.ReportBaseFurnaceStations((x, y) => AIShare.BaseOfHook(x, y) != null, bfBlk);
            var evalCopperBlk = AIShareClaims.EvaluateReportItemShare(null, AIShare.Board.ChestStockOf("CopperBar", (x, y) => AIShare.BaseOfHook(x, y) != null), stRepBlk, "Claude", "CopperBar", 2_210_000, smeltOrderOn: false, null, null, includeOutsideBase: false);
            var evalTinBlk = AIShareClaims.EvaluateReportItemShare(null, AIShare.Board.ChestStockOf("TinBar", (x, y) => AIShare.BaseOfHook(x, y) != null), stRepBlk, "Claude", "TinBar", 2_210_000, smeltOrderOn: false, null, null, includeOutsideBase: false);
            // Demolish (2 misses -> MarkGone) excludes furnace and rebuild does not reuse old state.
            AIBaseStationSync.Apply(AIShare.Board, AIShare.StationState, "base", new List<BoardStation>(), true, (x, y) => true, AIShare.BaseOfHook, 2_220_000, settled: true);
            AIBaseStationSync.Apply(AIShare.Board, AIShare.StationState, "base", new List<BoardStation>(), true, (x, y) => true, AIShare.BaseOfHook, 2_222_000, settled: true);
            AIBaseStationSync.Apply(AIShare.Board, AIShare.StationState, "base", new List<BoardStation>(), true, (x, y) => true, AIShare.BaseOfHook, 2_224_000, settled: true);
            AIBaseStationSync.Apply(AIShare.Board, AIShare.StationState, "base", new List<BoardStation>(), true, (x, y) => true, AIShare.BaseOfHook, 2_226_000, settled: true);
            bool goneAfterDemolish = !AIShare.Board.Stations.ContainsKey("station:Furnace@3,0")
                && !AIShare.TryGetBaseStationReportState("station:Furnace@3,0", out _, out _);
            Check(blkOk && rsBlk.Blocked && rsBlk.OutputItem == "CopperBar" && rsBlk.OutputN == 3 && rsBlk.ComingItem == "TinBar" && rsBlk.Coming == 2
                && evalCopperBlk.Valid && evalCopperBlk.Stock.StationNow == 3 && evalCopperBlk.Stock.StationComing == 0
                && evalTinBlk.Valid && evalTinBlk.Stock.StationNow == 0 && evalTinBlk.Stock.StationComing == 2
                && goneAfterDemolish,
                "B3-4. Output-blocked base furnace separates CopperBar output vs TinBar coming in ReportBaseFurnaceStations+EvaluateReportItemShare, and confirmed demolition clears ReportState");

            // P9B2-6: Execution path isolation on read failure (invalid outputSlotIndex with valid input slot, and missing buffer):
            // Observe does NOT drop S.loads or trim Order lines; Known.live stays non-null and Candidates does NOT switch to offscreen walking;
            // ReadView preserves valid input slot when only outputSlotIndex is invalid; KnownStations(reuseBaseFresh:true) reuses ReadDue snapshot without re-reading slots.
            {
                AIShare.Board.Clear();
                AIShare.StationState.Clear();
                AIShare.Order.Clear();
                AIShare.Registry.Clear();
                var sIso = new Scene(ore: 10);
                const string fKey = "station:Furnace@3,0";
                AIVision.Visible = true;
                AIVision.VisibleAt = null;
                AISmelt.Clock = () => 3000;
                // Seed valid S.loads and SmeltOrderBook line through real put execution (moves 10 CopperOre into slot 0)
                sIso.Goal("put", ObjectID.CopperBar, 2, fKey);
                sIso.Run(sIso.Options().Single());
                // Corrupt outputSlotIndex (out of bounds = 99) while input slot 0 still holds 10 CopperOre
                sIso.Em.Set(sIso.Furnace, new CraftingCD { craftingType = CraftingType.ProcessResources, outputSlotIndex = 99 });
                var partialView = AISmelt.ReadView(sIso.W, sIso.Furnace, ObjectID.Furnace, new int2(3, 0), 3000, out bool partialOk);
                // Run Observe twice (enough to trigger ObserveEmpty 2-look trim if readOk were not isolated!)
                AISmelt.Observe(sIso.W, sIso.Player, float3.zero, 3001);
                AISmelt.Clock = () => 3005;
                AISmelt.Observe(sIso.W, sIso.Player, float3.zero, 3005);
                bool loadsKept = AISmelt.LoadAt(fKey)?.Expected == 2;
                bool orderKept = AIShare.Order.LeftOf(AIAgent.Cur.Name, fKey, "CopperBar") == 2;
                // Candidates with visible furnace whose read failed: Known.live stays non-null, returns empty candidates with "시설 칸을 읽지 못함" (NOT offscreen walk!)
                AIGoals.Goal = new AIGoal { kind = GoalKind.Smelt, item = ObjectID.CopperBar, count = 2, mode = "put", where = fKey, whereExplicit = true, source = "llm:c#1" };
                var kIso = AISmelt.KnownStations(sIso.W, sIso.Player);
                var candsIso = AISmelt.Candidates(sIso.W, sIso.Player, new AIObservation());
                bool liveKeptNoOffscreen = kIso.Exists(x => x.key == fKey && x.live != null && !x.live.readOk)
                    && candsIso.Count == 0 && !AISmelt.ScriptWhy.Contains("갈 길 없음") && AISmelt.ScriptWhy.Contains("시설 칸을 읽지 못함");
                // Single-read reuse in report: ReadDue puts 4 bars into StationState (fresh), then entity slots change to 9 bars;
                // KnownStations(reuseBaseFresh:true) MUST reuse the 4-bar snapshot without re-reading the entity!
                sIso.Em.Set(sIso.Furnace, new CraftingCD { craftingType = CraftingType.ProcessResources, outputSlotIndex = 2 });
                sIso.Slots[0] = Item(ObjectID.CopperOre, 10);
                sIso.Slots[2] = Item(ObjectID.CopperBar, 4);
                AIBaseStationSync.Apply(AIShare.Board, AIShare.StationState, "base",
                    new List<BoardStation> { new BoardStation { Key = fKey, Kind = "Furnace", X = 3, Y = 0, Process = true, SeenMs = 3_010_000 } },
                    true, (x, y) => true, AIShare.BaseOfHook, 3_010_000, settled: true);
                AIBaseStationSync.BeginReportRead(AIShare.StationState);
                AISmelt.TryReadBaseReportState(sIso.W, sIso.Furnace, ObjectID.Furnace, new int2(3, 0), 3_010_000, out var rsFresh);
                AIBaseStationSync.ApplyReportStates(AIShare.Board, AIShare.StationState, "base", new List<BoardStation> { rsFresh }, AIShare.BaseOfHook, markFresh: true, existingOnly: true);
                // Mutate underlying entity buffer AFTER ReadDue to prove KnownStations(reuseBaseFresh:true) does NOT re-read slots!
                sIso.Slots[2] = Item(ObjectID.CopperBar, 9);
                var kReused = AISmelt.KnownStations(sIso.W, sIso.Player, record: true, reuseBaseFresh: true);
                var stReused = AISmelt.CaptureStations(sIso.W, kReused, 3010);
                var cdReused = AISmelt.CaptureCanDo(sIso.W, sIso.Player, kReused);
                bool singleReadReused = kReused.Exists(x => x.key == fKey && x.baseState != null && x.baseState.OutputN == 4 && x.freshRead)
                    && stReused.Exists(x => x.Key == fKey && x.OutNow == 4)
                    && cdReused[0].Rows.First(r => r.Output == "CopperBar").InputRoom == AISmeltRules.OutputCap - 10;
                Check(!partialOk && partialView.InputItem == "CopperOre" && partialView.InputN == 10
                    && loadsKept && orderKept && liveKeptNoOffscreen && singleReadReused,
                    $"P9B2-6. Failed slot read preserves input slot in ReadView, keeps Known.live/loads/order/candidates unchanged, and report reuses ReadDue snapshot without re-reading slots (partialOk={partialOk} in={partialView.InputItem}:{partialView.InputN} loads={loadsKept} order={orderKept} live={liveKeptNoOffscreen} why={AISmelt.ScriptWhy} reuse={singleReadReused})");
            }

            // B4-1: Real ECS base furnace read + SmeltOrderBook + AIShareClaims.ComputeReportSmeltUsable -> world_facts v4 usable (4+2, colleague 3+1 -> [1,1], Public -> [4,2], all colleague -> [0,0], unloaded parity, zero mutation).
            AIShare.Board.Clear();
            AIShare.StationState.Clear();
            AIShare.Order.Clear();
            AIShare.Registry.Clear();
            sb3.Slots[0] = Item(ObjectID.CopperOre, 10);
            sb3.Slots[2] = Item(ObjectID.CopperBar, 4);
            sb3.Em.GetBuffer<CraftingTimerSlotBuffer>(sb3.Furnace).Clear();
            sb3.Em.GetBuffer<CraftingTimerSlotBuffer>(sb3.Furnace).Add(new CraftingTimerSlotBuffer { timeLeftToCraft = 3f });
            const long b4NowMs = 2_300_000L;
            AISmelt.Clock = () => b4NowMs / 1000L;
            AIBaseStationSync.Apply(AIShare.Board, AIShare.StationState, "base",
                new List<BoardStation> { new BoardStation { Key = "station:Furnace@3,0", Kind = "Furnace", X = 3, Y = 0, Process = true, SeenMs = b4NowMs } },
                true, (x, y) => true, AIShare.BaseOfHook, b4NowMs, settled: true);
            AIBaseStationSync.BeginReportRead(AIShare.StationState);
            bool b4ReadOk = AISmelt.TryReadBaseReportState(sb3.W, sb3.Furnace, ObjectID.Furnace, new int2(3, 0), b4NowMs, out var b4State);
            AIBaseStationSync.ApplyReportStates(AIShare.Board, AIShare.StationState, "base", new List<BoardStation> { b4State }, AIShare.BaseOfHook, markFresh: true, existingOnly: true);
            var b4Known = AISmelt.KnownStations(sb3.W, sb3.Player);
            var b4StFacts = AISmelt.CaptureStations(sb3.W, b4Known, b4NowMs / 1000L);
            AIShare.Registry.Publish(new SharePublish { Member = "Claude", Index = 0, Source = "llm:c#1" }, b4NowMs);
            AIShare.Registry.Publish(new SharePublish { Member = "Gemini", Index = 1, Source = "llm:g#1" }, b4NowMs);
            AIShare.Order.NotePut("Claude", "station:Furnace@3,0", "CopperBar", "CopperOre", 1, b4NowMs - 6000, per: 5);
            AIShare.Order.NotePut("Gemini", "station:Furnace@3,0", "CopperBar", "CopperOre", 4, b4NowMs - 5000, per: 5);
            var b4CSig = new SmeltOrderSignal { Member = "Claude" };
            b4CSig.Holds.Add(SmeltOrderBook.KeyOf("station:Furnace@3,0", "CopperBar"));
            AIShare.Order.Signals["Claude"] = b4CSig;
            var b4Sig = new SmeltOrderSignal { Member = "Gemini" };
            b4Sig.Holds.Add(SmeltOrderBook.KeyOf("station:Furnace@3,0", "CopperBar"));
            AIShare.Order.Signals["Gemini"] = b4Sig;
            Func<SmeltOrderEntry, SmeltLineState> b4StateOf = e => AIShare.Order.StateOf(e, m => AIShare.Registry.Get(m) != null);
            var b4RepStations = AIShareClaims.StationsFromFacts(b4StFacts);
            var b4Usable = AIShareClaims.ComputeReportSmeltUsable(
                AIShare.Registry, null, b4RepStations, "Claude", b4NowMs, true, AIShare.Order, b4StateOf,
                (k, o, p, on) => AISmelt.PeekTransitForReport(k, o, p, on, b4NowMs));
            string b4Json = AIReportWorld.BridgeJson(new ReportWorldFacts { Unix = b4NowMs / 1000L, Smelt = new SmeltStateFacts { Stations = b4StFacts, Usable = b4Usable } }, x => x);
            // B4-2 (B4-b + SmeltOrderOn OFF): PeekTransitForReport read-only & PutBackedOffForReport requires planTakes (never owns from load history alone)
            AIShare.Order.Clear();
            AIShare.Order.NotePut("Claude", "station:Furnace@3,0", "CopperBar", "CopperOre", 2, b4NowMs - 2000, per: 5);
            var cSig = new SmeltOrderSignal { Member = "Claude" };
            cSig.Holds.Add(SmeltOrderBook.KeyOf("station:Furnace@3,0", "CopperBar"));
            AIShare.Order.Signals["Claude"] = cSig;
            var uInProc = AIShareClaims.ComputeReportSmeltUsable(
                AIShare.Registry, null, new List<ReportSmeltStation> { new ReportSmeltStation("station:Furnace@3,0", true, "", 0, "CopperBar", 1) },
                "Claude", b4NowMs, true, AIShare.Order, b4StateOf, (k, o, p, on) => 1);
            var offNoPlan = AISmelt.PutBackedOffForReport("station:Furnace@3,0", "CopperBar", 4, 2, 0, planTakes: false);
            Check(b4ReadOk && b4Usable["CopperBar"].Out == 1 && b4Usable["CopperBar"].Pending == 1
                && b4Json.Contains("\"usable\":{\"CopperBar\":[1,1]}")
                && !AIShare.Board.Stations["station:Furnace@3,0"].StateKnown
                && uInProc["CopperBar"].Out == 0 && uInProc["CopperBar"].Pending == 1
                && !offNoPlan.mine && offNoPlan.left == 0,
                "B4-1+2. Real ECS base read produces v4 smelt.usable [1,1] without mutating execution Stations, clamps in-process to physical pending, and PutBackedOffForReport ignores load without planTakes");

            // Owned 4-arg TakeReadyEvents continuous-tick test: multi-station completion wait + partial skip/busy sibling Alerted sync + all-skip Hold recovery
            AISmelt.ClearMemory();
            long tNow = 5000;
            AISmelt.Clock = () => tNow;
            var d = new AIMemory.Data
            {
                smeltText = new[] { "station:Furnace@1,0", "CopperBar", "CopperOre", "station:Furnace@2,0", "CopperBar", "CopperOre", "station:Furnace@3,0", "CopperBar", "CopperOre" },
                smeltNum = new long[] { 5, 40, 4, 4900, 5000, 0, 5, 40, 4, 4900, 5100, 0, 5, 40, 4, 4900, 5000, 0 },
            };
            AISmelt.Import(d);
            Func<SmeltLoad, bool> isOwned = l => l.Key != "station:Furnace@3,0";
            tNow = 5050;
            var evEarly = AISmelt.TakeReadyEvents(null, null, isOwned, null);
            tNow = 5100;
            var evPartial = AISmelt.TakeReadyEvents(null, null, isOwned, l => l.Key == "station:Furnace@1,0");
            tNow = 5102;
            var evAfterSkip = AISmelt.TakeReadyEvents(null, null, isOwned, null);
            // Reset and test all-skipped -> Hold wake once
            AISmelt.ClearMemory();
            AISmelt.Import(d);
            tNow = 5100;
            var evAllSkip = AISmelt.TakeReadyEvents(null, null, isOwned, _ => true);
            tNow = 5102;
            var evHoldWake = AISmelt.TakeReadyEvents(null, null, isOwned, null);
            tNow = 5104;
            var evHoldAgain = AISmelt.TakeReadyEvents(null, null, isOwned, null);
            Check(evEarly.Count == 0
                && evPartial.Count == 1 && evPartial[0].StationKey == "station:Furnace@2,0"
                && evAfterSkip.Count == 0
                && evAllSkip.Count == 0
                && evHoldWake.Count == 2
                && evHoldAgain.Count == 0,
                "B4-3. 4-arg AISmelt.TakeReadyEvents enforces ownership, waits for full owned batch, syncs sibling Alerted on partial skip, and wakes once after all-skip Hold transition");
        }
        finally
        {
            AIAgent.Cur = origCur;
            AIVision.Visible = true;
            AIVision.VisibleAt = null;
            AIShare.Board.Clear();
            AIShare.StationState.Clear();
            AIShare.Order.Clear();
            AIShare.Registry.Clear();
            AIShare.BaseOfHook = null;
        }
    }

    static string RenderCanDo(Scene s)
    {
        var known = AISmelt.KnownStations(s.W, s.Player);
        return AIReportWorld.SmeltCanDoJson(new ReportWorldFacts { Smelt = new SmeltStateFacts { CanDo = AISmelt.CaptureCanDo(s.W, s.Player, known) } }, x => x);
    }

    static string RenderStations(Scene s)
    {
        var known = AISmelt.KnownStations(s.W, s.Player);
        return AIReportWorld.SmeltStationsJson(new ReportWorldFacts { Smelt = new SmeltStateFacts { Stations = AISmelt.CaptureStations(s.W, known, AISmelt.Clock()) } }, null, x => x);
    }

    static string RenderTakeReady()
    {
        var events = AISmelt.TakeReadyEvents();
        return events.Count == 0 ? null : AIReportWorld.RenderSmeltAlert(events);
    }
}
