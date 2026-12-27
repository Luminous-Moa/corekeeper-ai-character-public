using System;
using System.IO;
using System.Linq;
using System.Text.Json;

public static class MaintenanceRulesTests
{
    public static void Run()
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "test", "fixtures", "maintenance-contract.json")));
        foreach (var row in data.RootElement.GetProperty("cases").EnumerateArray())
        {
            string raw = row.GetProperty("goal").GetRawText();
            var answer = AIPlanProtocol.Read("{\"answer\":{\"goal\":" + raw + ",\"plan\":[" + raw + "]}}").Answer;
            var step = answer.Plan[0];
            var goalStep = new PlanStep(answer.GoalDo, answer.GoalItem, answer.GoalCount, answer.GoalWhere, answer.GoalKeep, answer.GoalSlot, answer.GoalMode, answer.GoalSecond, answer.GoalMaxCount, answer.GoalMaxOrder)
            {
                Slots = answer.GoalSlots != null ? (int[])answer.GoalSlots.Clone() : null,
                All = answer.GoalAll,
                From = answer.GoalFrom,
                SlotsInvalid = answer.GoalSlotsInvalid,
                AllInvalid = answer.GoalAllInvalid,
                AllGiven = answer.GoalAllGiven,
                CountGiven = answer.GoalCountGiven,
                FromInvalid = answer.GoalFromInvalid,
            };
            bool slotsSame = AIMaintenanceScript.SameRepairSlots(step.Slots, answer.GoalSlots)
                && (step.Slots == null) == (answer.GoalSlots == null);
            Program.Check(step.Mode == answer.GoalMode && step.Item == answer.GoalItem && step.Slot == answer.GoalSlot && step.Count == answer.GoalCount && step.Where == AILifeGoalForm.Text(answer.GoalWhere)
                && slotsSame && step.All == answer.GoalAll && step.From == answer.GoalFrom && step.SlotsInvalid == answer.GoalSlotsInvalid && step.AllInvalid == answer.GoalAllInvalid && step.AllGiven == answer.GoalAllGiven && step.CountGiven == answer.GoalCountGiven && step.FromInvalid == answer.GoalFromInvalid,
                "maintain goal/plan parser preserves selectors: " + row.GetProperty("name").GetString());
            bool validPlan = AILifeGoalForm.Check(step) == null;
            bool validGoal = AILifeGoalForm.Check(goalStep) == null;
            bool wantValid = row.GetProperty("valid").GetBoolean();
            Program.Check(validPlan == wantValid && validGoal == wantValid, "maintain production form (goal & plan[]): " + row.GetProperty("name").GetString());
            if (validPlan)
            {
                int normalized = AIMaintenanceRules.GoalCountFor(step.Mode, step.From, step.Count);
                Program.Check(AIMaintenanceRules.IsUnusedSalvage(step.Mode, step.From) ? normalized == step.Count && (normalized == -1 || normalized >= 1) : normalized == 1 && AILifeGoalForm.CountFor(step.Do, step.Count) == 1,
                    "maintain omission or explicit count normalizes properly");
            }
        }
        // UpgradeForm, slots/all/invalid-marker rules, and auto-repair threshold hint
        Program.Check(AIMaintenanceRules.UpgradeForm("IronPick", 0) == null
            && AIMaintenanceRules.UpgradeForm("IronPick", -1) != null
            && AIMaintenanceRules.UpgradeForm("", 0) != null
            && AIMaintenanceRules.UpgradeForm("null", 0) != null
            && AIMaintenanceRules.UpgradeForm(null, 5) != null,
            "maintain UpgradeForm requires both non-empty item and slot >= 0 (slot 0 valid)");
        Program.Check(AIMaintenanceRules.Check(new PlanStep("maintain", "IronPick", -1, null, -1, -1, "repair") { Slots = new[] { 4 } }) == AIMaintenanceRules.SlotsItemExclusiveWhy
            && AIMaintenanceRules.SlotsItemExclusiveWhy == "maintain repair에서 slots와 item은 함께 쓸 수 없음 — slots 또는 item 중 하나만 남기세요"
            && AIMaintenanceRules.NoAutoRepairTargetWords.Contains("(내구도 60% 이상 장비는 slot 또는 slots로 직접 지정)"),
            "maintain repair slots+item exact exclusion text and 60% auto-repair guidance hint");
        Program.Check(AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, -1, "repair") { SlotsInvalid = true }) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, -1, "repair") { AllInvalid = true }) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", "IronPick", -1, null, -1, 0, "upgrade") { AllGiven = true, All = false }) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, -1, "repair") { Slots = new[] { 4, 51 }, AllGiven = true, All = false }) == null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, -1, "repair") { Slots = System.Linq.Enumerable.Range(0, 64).ToArray() }) == null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, -1, "repair") { Slots = System.Linq.Enumerable.Range(0, 65).ToArray() }) != null,
            "maintain Check enforces SlotsInvalid, AllInvalid, non-repair AllGiven, repair slots+all:false normalization, and 64-slot cap");
        Program.Check((int)GoalKind.Give == 17 && (int)GoalKind.Maintenance == 18 && (int)GoalFeature.Inventory == 5 && (int)GoalFeature.Maintenance == 6, "maintenance appends goal/feature enum without changing existing numbers");
        Program.Check(AIGoalKinds.TryWire("maintain", out var kind) && kind == GoalKind.Maintenance && AIGoalKinds.Of(kind).PlannerMaxCount == 1 && AIGoalKinds.Of(kind).ItemMode == GoalItemMode.Optional && AIGoalKinds.Of(kind).Feature == GoalFeature.Maintenance, "maintain vocabulary has optional item and single request feature");
        Program.Check(AIMaintenanceRules.RepairConfirmed(true, 5, 100, 100) == 1 && AIMaintenanceRules.RepairConfirmed(true, 100, 100, 100) == 0 && AIMaintenanceRules.RepairConfirmed(false, 5, 100, 100) == 0 && AIMaintenanceRules.RepairConfirmed(true, 5, 99, 100) == 0, "repair only confirms original damaged identity becoming exact expected durability");
        Program.Check(AIMaintenanceRules.UpgradeConfirmed(true, 7, 7, true) == 1 && AIMaintenanceRules.UpgradeConfirmed(true, 7, 7, false) == 0 && AIMaintenanceRules.UpgradeConfirmed(true, 8, 7, true) == 0 && AIMaintenanceRules.UpgradeConfirmed(false, 7, 7, true) == 0, "upgrade requires exact next level and actual main receipt");
        for (int bits = 0; bits < 16; bits++)
        {
            bool newer = (bits & 1) != 0, applied = (bits & 2) != 0, queued = (bits & 4) != 0, observed = (bits & 8) != 0;
            Program.Check((AIMaintenanceRules.RecoveryReady(newer, applied, queued, observed) == null) == (bits == 11), "recovery requires all tick, applied, queue drain and exact pending observations: " + bits);
        }
        Program.Check(AIMaintenanceRules.RecoveryCompletesUpgrade(true, true, 3, 3) && !AIMaintenanceRules.RecoveryCompletesUpgrade(false, true, 3, 3) && !AIMaintenanceRules.RecoveryCompletesUpgrade(true, false, 3, 3) && !AIMaintenanceRules.RecoveryCompletesUpgrade(true, true, 3, 4), "only already-upgraded pending with the same original goal reference/revision completes upgrade");
        // slot read, gear in it, the same gear as the record; the record goes on over an unread slot, and leaves with the gear
        Program.Check(AIMaintenanceRules.LeftoverStep(true, true, false) == AIMaintenanceRules.LeftoverMake && AIMaintenanceRules.LeftoverStep(true, true, true) == AIMaintenanceRules.LeftoverKeep
            && AIMaintenanceRules.LeftoverStep(true, false, false) == AIMaintenanceRules.LeftoverNone && AIMaintenanceRules.LeftoverStep(false, false, false) == AIMaintenanceRules.LeftoverKeep,
            "gear left in the own upgrade slot makes one record that follows the slot; an empty slot has none and an unread one changes nothing");
        Salvage();
    }

    // 분해 (2026-11-11): maintain mode salvage — the form, the target rules, the game's result formulas, the done rule.
    static void C(bool ok, string what, string got = "") => Program.Check(ok, got == "" ? what : what + " — got " + got);
    static void Salvage()
    {
        C(AIMaintenanceRules.Mode("salvage") && !AIMaintenanceRules.Mode("salvage_all") && !AIMaintenanceRules.Mode("strengthen")
            && AIMaintenanceRules.FacilityName("salvage") == "SalvageAndRepairStation" && AIMaintenanceRules.FacilityName("repair") == "SalvageAndRepairStation"
            && AIMaintenanceRules.FacilityName("upgrade") == "UpgradeForge" && AIMaintenanceRules.FacilityName("recover") == "UpgradeForge",
            "SV1. salvage is a maintain mode at the SalvageAndRepairStation; the other modes keep their facility");
        // the answer the upper LLM gave live on 2026-11-11 (refused then)
        const string raw = "{\"do\":\"maintain\",\"mode\":\"salvage\",\"item\":\"CopperMiningPick\",\"slot\":12,\"where\":\"station:SalvageAndRepairStation@-1,-2\"}";
        var live = AIPlanProtocol.Read("{\"answer\":{\"goal\":" + raw + ",\"plan\":[" + raw + "]}}").Answer;
        var step = new PlanStep("maintain", live.GoalItem, live.GoalCount, live.GoalWhere, -1, live.GoalSlot, live.GoalMode);
        C(live.GoalMode == "salvage" && live.GoalItem == "CopperMiningPick" && live.GoalSlot == 12 && AILifeGoalForm.Check(step) == null && AILifeGoalForm.CountFor("maintain", step.Count) == 1,
            "SV2. the live salvage answer is read and its form is taken (one request)", AILifeGoalForm.Check(step) ?? "");
        C(AIMaintenanceRules.Check(new PlanStep("maintain", "CopperMiningPick", -1, null, -1, -1, "salvage")) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, 12, "salvage")) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, -1, "salvage")) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", "CopperMiningPick", 2, null, -1, 12, "salvage")) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", "CopperMiningPick", -1, "chest:1,2", -1, 12, "salvage")) != null
            && AIMaintenanceRules.Check(new PlanStep("maintain", "CopperMiningPick", -1, "station:SalvageAndRepairStation", -1, 0, "salvage")) == null
            && AIMaintenanceRules.Check(new PlanStep("maintain", null, -1, null, -1, 12, "repair")) == null,
            "SV3. salvage needs the item and the slot, both (it cannot be undone); repair keeps its optional item");
        C(AIMaintenanceRules.SalvageTarget("CopperMiningPick", 12, "CopperMiningPick", 12) == null
            && AIMaintenanceRules.SalvageTarget("CopperMiningPick#v2", 12, "CopperMiningPick", 12) == null
            && AIMaintenanceRules.SalvageTarget("CopperMiningPick", 12, "IronMiningPick", 12) != null
            && AIMaintenanceRules.SalvageTarget("CopperMiningPick", 12, "None", 12) != null
            && AIMaintenanceRules.SalvageTarget("CopperMiningPick", 12, "CopperMiningPick", 13) != null
            && AIMaintenanceRules.SalvageTarget("", 12, "CopperMiningPick", 12) != null
            && AIMaintenanceRules.SalvageTarget("CopperMiningPick", -1, "CopperMiningPick", 12) != null,
            "SV4. the salvage target is the goal's item in the goal's slot: another item, an empty slot or another slot is refused");
        C(AIMaintenanceRules.SalvagePlace(true, false, false, false) == null && AIMaintenanceRules.SalvagePlace(false, true, false, false) != null
            && AIMaintenanceRules.SalvagePlace(true, false, true, false) != null && AIMaintenanceRules.SalvagePlace(false, false, false, false) != null
            && AIMaintenanceRules.SalvagePlace(true, false, false, true) != null && AIMaintenanceRules.SalvagePlace(true, false, false, true).Contains("주 도구")
            && AIMaintenanceRules.SalvagePlace(false, true, false, false).Contains("착용") && AIMaintenanceRules.SalvagePlace(true, false, true, true).Contains("손에 든"),
            "SV5. only a bag / pouch slot that is not the hand: a worn piece, the held thing and the pick / weapon in use are never salvaged");
        C(AIMaintenanceRules.SalvageKind(false, true, false, false) == null && AIMaintenanceRules.SalvageKind(false, false, true, false) == null
            && AIMaintenanceRules.SalvageKind(true, true, true, false) != null && AIMaintenanceRules.SalvageKind(false, true, true, true) != null
            && AIMaintenanceRules.SalvageKind(false, false, false, false) != null,
            "SV6. what is salvaged: not a stack, never Legendary, levelled or tagged (the narrower of the game's UI and server checks)");
        // GetScrapPartsValue(salvaging): max(1, round(level × 2 × repairCostMultiplier × 2)); 1 without durability / level data
        C(AIMaintenanceRules.SalvageScrap(true, 5, 1f) == 20 && AIMaintenanceRules.SalvageScrap(true, 1, 0.5f) == 2 && AIMaintenanceRules.SalvageScrap(true, 1, 0.1f) == 1
            && AIMaintenanceRules.SalvageScrap(true, 0, 1f) == 1 && AIMaintenanceRules.SalvageScrap(false, 9, 3f) == 1 && AIMaintenanceRules.SalvageScrap(true, 3, 0.25f) == 3
            && AIMaintenanceRules.SalvageScrap(true, 1, 0.625f) == 2 && AIMaintenanceRules.SalvageScrap(true, 1, 0.875f) == 4,
            "SV7. ScrapPart of a salvage = twice the repair value: level × 2 × repairCostMultiplier × 2, rounded as the game does, at least 1",
            $"{AIMaintenanceRules.SalvageScrap(true, 5, 1f)},{AIMaintenanceRules.SalvageScrap(true, 1, 0.625f)},{AIMaintenanceRules.SalvageScrap(true, 1, 0.875f)}");
        AIMaintenanceRules.SalvageMaterial(10, 100, 100, 1f, out int fullMin, out int fullMax);
        AIMaintenanceRules.SalvageMaterial(10, 0, 100, 1f, out int brokenMin, out int brokenMax);
        AIMaintenanceRules.SalvageMaterial(1, 50, 100, 1f, out int oneMin, out int oneMax);
        AIMaintenanceRules.SalvageMaterial(10, 5, 0, 1f, out int noDurMin, out int noDurMax);
        AIMaintenanceRules.SalvageMaterial(10, 250, 100, 0.5f, out int halfMin, out int halfMax);
        AIMaintenanceRules.SalvageMaterial(10, 100, 100, 0f, out int zeroMin, out int zeroMax);
        C(fullMin == 4 && fullMax == 5 && brokenMin == 3 && brokenMax == 3 && oneMin == 0 && oneMax == 1 && noDurMin == 4 && noDurMax == 5
            && halfMin == 2 && halfMax == 3 && zeroMin == 0 && zeroMax == 0,
            "SV8. a recipe material back = amount × lerp(0.3, 0.49, durability left) × salvageMultiplier; the fraction is a chance of one more",
            $"{fullMin}~{fullMax} {brokenMin}~{brokenMax} {oneMin}~{oneMax} {noDurMin}~{noDurMax} {halfMin}~{halfMax} {zeroMin}~{zeroMax}");
        C(AIMaintenanceRules.SalvageConfirmed(true, 0, 4) == 1 && AIMaintenanceRules.SalvageConfirmed(true, 3, 3) == 0 && AIMaintenanceRules.SalvageConfirmed(false, 0, 4) == 0
            && AIMaintenanceRules.SalvageConfirmed(false, 3, 3) == 0 && AIMaintenanceRules.SalvageConfirmed(true, 5, 4) == 0,
            "SV9. a salvage is done only when the item is seen gone from the station slot AND the bag's ScrapPart is seen up");
        var slots = new[] { true, false, true, true, false, true, false, false };   // true = occupied; the station's own range is 2..7
        C(AIMaintenanceRules.SalvageInputSlot(2, 6, i => !slots[i]) == 4 && AIMaintenanceRules.SalvageInputSlot(2, 2, i => !slots[i]) == -1
            && AIMaintenanceRules.SalvageInputSlot(0, 6, i => !slots[i]) == 1 && AIMaintenanceRules.SalvageInputSlot(0, 0, i => true) == -1,
            "SV10. the item goes into the first empty slot of the station's own range; none when the range is full");
        var known = new[] { "station:UpgradeForge@4,4", "station:SalvageAndRepairStation@-1,-2" };
        C(AIMaintenanceRules.ResolveWhere("station:SalvageAndRepairStation", AIMaintenanceRules.FacilityName("salvage"), known, out _) == "station:SalvageAndRepairStation@-1,-2"
            && AIMaintenanceRules.ResolveWhere(null, AIMaintenanceRules.FacilityName("salvage"), known, out _) == "station:SalvageAndRepairStation@-1,-2"
            && AIMaintenanceRules.ResolveWhere("station:UpgradeForge", AIMaintenanceRules.FacilityName("salvage"), known, out string wrongKind) == null && wrongKind != null
            && AIMaintenanceRules.WhereMatches("station:SalvageAndRepairStation", "station:SalvageAndRepairStation@-1,-2"),
            "SV11. a salvage where: the kind alone or none is the one known station; the forge is another kind");
        C(AITestRules.ParseMaintain(new[] { "salvage", "CopperMiningPick", "slot=12", "where=station:SalvageAndRepairStation@-1,-2" }, out string mode, out string item, out int slot, out string where, out _)
            && mode == "salvage" && item == "CopperMiningPick" && slot == 12 && where == "station:SalvageAndRepairStation@-1,-2"
            && AIMaintenanceRules.Check(new PlanStep("maintain", item, 1, where, -1, slot, mode)) == null
            && AITestRules.ParseMaintain(new[] { "SALVAGE", "slot=12" }, out mode, out item, out slot, out where, out _) && AIMaintenanceRules.Check(new PlanStep("maintain", item, 1, where, -1, slot, mode)) != null,
            "SV12. /ai goal 정비 salvage <ObjectID> slot=N where=…: the host test form of the same goal; without the item the form refuses it");
        // The request the mod posts, pinned in the source: the game's own constructor, on the one station slot that holds the
        // confirmed item (range size 1), posted from one place; the put is the normal MoveAmount.
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string src = File.ReadAllText(Path.Combine(scripts, "AIMaintenance.cs")) + "\n"
            + File.ReadAllText(Path.Combine(scripts, "AIMaintenance.Salvage.cs")) + "\n"
            + File.ReadAllText(Path.Combine(scripts, "AIMaintenance.Skills.cs"));
        int posts = src.Split(new[] { "Create.SalvageAll(" }, StringSplitOptions.None).Length - 1;
        C(posts == 1 && src.Contains("Create.SalvageAll(request.Station, player, AIBody.Pos(world, player), request.InputSlot, 1)")
            && src.Contains("Create.MoveAmount(player, request.SourceSlot, request.Station, request.InputSlot, start + size, 1, false)")
            && src.Contains("em.HasComponent<RandomCD>(station)"),
            "SV13. source: one SalvageAll post, on the single put slot; the put is one MoveAmount of 1; a station without RandomCD is refused", "posts " + posts);
        int confirm = src.IndexOf("ConfirmedWork = done ? 1 : 0;", StringComparison.Ordinal), rule = src.IndexOf("AIMaintenanceRules.SalvageConfirmed(gone, before, after)", StringComparison.Ordinal);
        C(confirm > 0 && rule > 0, "SV14. source: the salvage skill's work count comes from the seen change (item gone + ScrapPart up), not from the request being processed");
        SalvageReview(src);
        MaintenanceFixesAndExits();
    }

    // A small server for the salvage run: a bag, the station's six slots, requests processed Delay ticks after they are
    // posted, results made as the game makes them (materials first, then ScrapPart; a stack of the kind, else an empty
    // slot, else the ground). The run is driven by the production rule AIMaintenanceRules.SalvageNext only.
    sealed class SalvageSim
    {
        public string[] Bag = new string[20]; public int[] Count = new int[20];
        public string[] Station = new string[6];
        public string Item = "CopperMiningPick"; public int Slot = 12;
        public string[] Materials = new string[0];
        public bool GoalNames = true, Closed, PutPosted, PutSeen, SalvagePosted, PutLands = true;
        public int Delay = 1, Tick, Puts, Posts, Ground, ScrapBefore, StationSlot = -1;
        int _putAt = -1, _postAt = -1; bool _putDone, _postDone;
        public readonly System.Collections.Generic.List<string> Steps = new System.Collections.Generic.List<string>();
        public SalvageSim() { Bag[Slot] = Item; Count[Slot] = 1; }
        public int Scrap { get { int n = 0; for (int i = 0; i < Bag.Length; i++) if (Bag[i] == "ScrapPart") n += Count[i]; return n; } }
        int Empty { get { int n = 0; foreach (var x in Bag) if (x == null) n++; return n; } }
        bool Stack(string kind) => Array.IndexOf(Bag, kind) >= 0;
        public void Fill(string kind = "Dirt") { for (int i = 0; i < Bag.Length; i++) if (Bag[i] == null) { Bag[i] = kind + i; Count[i] = 1; } }
        public void Set(int slot, string kind, int n = 1) { Bag[slot] = kind; Count[slot] = kind == null ? 0 : n; }
        void Give(string kind, int n)
        {
            int at = Array.IndexOf(Bag, kind); if (at < 0) at = Array.IndexOf(Bag, null);
            if (at < 0) { Ground += n; return; }
            Bag[at] = kind; Count[at] += n;
        }
        void Server()
        {
            if (_putAt >= 0 && !_putDone && Tick > _putAt + Delay)
            {
                _putDone = true;
                if (PutLands) { StationSlot = AIMaintenanceRules.SalvageInputSlot(0, 6, i => Station[i] == null); Station[StationSlot] = Item; Set(Slot, null); }
            }
            if (_postAt >= 0 && !_postDone && Tick > _postAt + Delay)
            {
                _postDone = true;
                if (PostApplies && Station[StationSlot] == Item) { Station[StationSlot] = null; foreach (var m in Materials) Give(m, 1); Give("ScrapPart", 2); }
            }
        }
        // 검수(2026-11-15) M5: the room is counted by the production counter AIMaintenanceRules.SalvageRoomSeen (kinds as ids;
        // the ScrapPart and the materials stack, the item does not)
        int Id(string kind) => kind == null ? 0 : 1 + Math.Abs(kind.GetHashCode() % 100000);
        public string RoomWhy(bool itemInBag)
            => AIMaintenanceRules.SalvageRoomSeen(Bag.Length, i => (Id(Bag[i]), Count[i], Bag[i] == "ScrapPart" || Array.IndexOf(Materials, Bag[i]) >= 0), itemInBag, Id("ScrapPart"), 2,
                Materials.Length, j => (Id(Materials[j]), 1));
        public bool ScrapRoomNow() => AIMaintenanceRules.SalvageRoom(Empty, Stack("ScrapPart"), 0) == null;
        public bool PostApplies = true;   // false: the request is processed and nothing happens (refused, or the server's own check said no)
        public bool SomeoneTakes;         // someone else takes the item out of the station slot before the request is processed
        AIMaintenanceRules.SalvageFacts Facts() => new AIMaintenanceRules.SalvageFacts
        {
            Closed = Closed, GoalNames = GoalNames, Room = RoomWhy(!PutPosted) == null,
            PutPosted = PutPosted, PutProcessed = _putDone, PutSeen = PutSeen,
            ExactInStation = StationSlot >= 0 && Station[StationSlot] == Item,
            SalvagePosted = SalvagePosted, SalvageProcessed = _postDone,
            ItemGone = StationSlot >= 0 && Station[StationSlot] == null, ScrapUp = Scrap > ScrapBefore,
        };
        // One run of the skill (or, after the skill is gone, of the observer): until it ends, or stopped after `stop` steps.
        public string Run(int stop = -1)
        {
            for (int n = 0; n < 30; n++)
            {
                Server();
                if (_putDone && StationSlot >= 0 && Station[StationSlot] == Item) PutSeen = true;
                string step = AIMaintenanceRules.SalvageNext(Facts()); Steps.Add(step);
                if (step == AIMaintenanceRules.StepPut) { Puts++; PutPosted = true; _putAt = Tick; }
                else if (step == AIMaintenanceRules.StepPost) { Posts++; SalvagePosted = true; Closed = true; ScrapBefore = Scrap; _postAt = Tick; if (SomeoneTakes) Station[StationSlot] = null; }
                else if (step != AIMaintenanceRules.StepWaitPut && step != AIMaintenanceRules.StepWaitSalvage) return step;
                Tick++;
                if (stop >= 0 && --stop == 0) return "stopped";
            }
            return "timeout";
        }
        // The record of the run is gone (settled); the goal and the bag stay: what a later choice of the same goal would do.
        public void NewRun() { PutPosted = PutSeen = SalvagePosted = _putDone = _postDone = false; _putAt = _postAt = -1; StationSlot = -1; Steps.Clear(); }
        public string Path => string.Join(",", Steps);
    }

    // 검수(2026-11-11) 뒤 보강: one request per goal, room before the put, the last usable tool, the fixed item, the take
    // back, and the run's state flow on the small server above.
    static void SalvageReview(string src)
    {
        // ---- the flow
        var a = new SalvageSim { Materials = new[] { "CopperBar", "Wood" } };
        string endA = a.Run();
        C(endA == "done" && a.Path == "put,wait_put,post,wait_salvage,done" && a.Puts == 1 && a.Posts == 1 && a.Bag[12] != a.Item && a.Scrap == 2 && a.Ground == 0 && a.Station[0] == null,
            "SF1. flow: put → put seen → salvage request → processed → done (item gone + ScrapPart up); one put, one request", $"{endA} {a.Path} scrap {a.Scrap}");
        var b = new SalvageSim();
        string stopB = b.Run(2);
        b.Tick += 5; string endB = b.Run();
        C(stopB == "stopped" && endB == "done" && b.Puts == 1 && b.Posts == 1 && b.Path == "put,wait_put,post,wait_salvage,done",
            "SF2. flow: stopped after the put, taken up again — no second put, one request, done", $"{stopB}/{endB} {b.Path} puts {b.Puts}");
        var b2 = new SalvageSim(); b2.Run(1); b2.Tick += 5; b2.Run(1);   // put posted, the skill gone; later the put is seen and the request goes
        C(b2.Puts == 1 && b2.Steps[1] == AIMaintenanceRules.StepPost && b2.Station[0] == b2.Item && b2.Bag[12] == null, "SF3. flow: stopped right after posting the put — the put is seen later and never posted twice", b2.Path);
        var c = new SalvageSim();
        string stopC = c.Run(3); string seenC = c.Run();
        c.NewRun(); c.Set(12, c.Item); string againC = c.Run();
        C(stopC == "stopped" && seenC == "done" && c.Posts == 1 && againC == AIMaintenanceRules.StepRefuseClosed && c.Puts == 1 && c.Bag[12] == c.Item,
            "SF4. flow: the skill is cut after the request — the observer sees the result; a second item of that name in that slot is NOT salvaged by the same goal",
            $"{stopC}/{seenC}/{againC} posts {c.Posts} puts {c.Puts}");
        var d = new SalvageSim { Materials = new[] { "CopperBar" } };
        d.Run(3); d.Fill(); string endD = d.Run();   // the bag fills between the request and its processing: everything falls to the ground
        d.NewRun(); d.Set(12, d.Item); string againD = d.Run();
        C(endD == AIMaintenanceRules.StepUnconfirmed && d.Ground == 3 && d.Scrap == 0 && d.Station[0] == null && AIMaintenanceRules.SalvageCloses(endD)
            && againD == AIMaintenanceRules.StepRefuseClosed && d.Posts == 1 && d.Puts == 1,
            "SF5. flow: the ScrapPart fell to the ground — item gone, bag not up: unconfirmed (the goal is closed, not completed), and the goal never salvages again",
            $"{endD}/{againD} ground {d.Ground}");
        var d2 = new SalvageSim { Materials = new[] { "CopperBar" } };
        d2.Run(2); d2.Fill(); string endD2 = d2.Run();   // the bag fills after the put: seen before the request
        C(endD2 == AIMaintenanceRules.StepRefuseRoom && d2.Posts == 0 && d2.Station[0] == d2.Item && !d2.Closed,
            "SF6. flow: no room any more before the request — no request, the item stays in the station slot, the goal is not closed", endD2);
        var e = new SalvageSim { Materials = new[] { "CopperBar" } };
        e.Fill(); string endE = e.Run();
        C(endE == AIMaintenanceRules.StepRefuseRoom && e.Puts == 0 && e.Bag[12] == e.Item && e.RoomWhy(true).Contains("새 칸 2개"),
            "SF7. flow: a full bag, no ScrapPart stack, a material without a stack (2 new slots, 1 freed) — refused before the put", $"{endE} {e.RoomWhy(true)}");
        var e2 = new SalvageSim { Materials = new[] { "CopperBar" } };
        e2.Set(0, "ScrapPart", 5); e2.Set(1, "CopperBar", 3); e2.Fill(); string endE2 = e2.Run();
        C(endE2 == "done" && e2.Scrap == 7 && e2.Count[1] == 4 && e2.Ground == 0, "SF8. flow: a full bag with stacks of every result — the results join them, done", $"{endE2} scrap {e2.Scrap}");
        var e3 = new SalvageSim(); e3.Fill(); string endE3 = e3.Run();
        C(endE3 == "done" && e3.Scrap == 2 && e3.Bag[12] == "ScrapPart", "SF9. flow: a full bag and no material coming — the ScrapPart takes the slot the item left", endE3);
        var f = new SalvageSim();
        f.Run(2); f.GoalNames = false; string endF = f.Run();
        C(endF == AIMaintenanceRules.StepRefuseGoal && f.Posts == 0 && f.Station[0] == f.Item
            && AIMaintenanceRules.SalvageOfferReturn(true, false, false, false) && !AIMaintenanceRules.SalvageOfferReturn(true, false, false, true)
            && !AIMaintenanceRules.SalvageOfferReturn(true, true, false, false) && !AIMaintenanceRules.SalvageOfferReturn(true, false, true, false) && !AIMaintenanceRules.SalvageOfferReturn(false, false, false, false),
            "SF10. flow: the goal changed after the put — no request; the item left in the station is offered back unless the goal takes it up, a request is out or one is in flight", endF);
        var g = new SalvageSim { PutLands = false };
        string endG = g.Run();
        C(endG == AIMaintenanceRules.StepPutFailed && g.Path == "put,wait_put,put_failed" && g.Posts == 0 && g.Bag[12] == g.Item, "SF11. flow: the put was processed and nothing moved — ends there, no request, no second put", g.Path);
        var h = new SalvageSim(); h.Station[0] = "IronSword"; h.Station[1] = "IronHelm";   // another player's things in the station
        string endH = h.Run();
        C(endH == "done" && h.StationSlot == 2 && h.Station[0] == "IronSword" && h.Station[1] == "IronHelm", "SF12. flow: the item goes into the first empty station slot and only that slot is salvaged", $"{endH} slot {h.StationSlot}");
        var never = new AIMaintenanceRules.SalvageFacts { SalvagePosted = true, SalvageProcessed = true, ItemGone = false, ScrapUp = true, GoalNames = true, Room = true, PutPosted = true, PutSeen = true, PutProcessed = true, ExactInStation = true };
        var all = true;
        for (int bits = 0; bits < 256; bits++)
        {
            var x = new AIMaintenanceRules.SalvageFacts { SalvagePosted = true, Closed = (bits & 1) != 0, GoalNames = (bits & 2) != 0, Room = (bits & 4) != 0, PutPosted = (bits & 8) != 0,
                PutSeen = (bits & 16) != 0, ExactInStation = (bits & 32) != 0, SalvageProcessed = (bits & 64) != 0, ItemGone = (bits & 128) != 0 };
            string s = AIMaintenanceRules.SalvageNext(x);
            all &= s != AIMaintenanceRules.StepPut && s != AIMaintenanceRules.StepPost;
            x.SalvagePosted = false; x.Closed = true; s = AIMaintenanceRules.SalvageNext(x);
            all &= s != AIMaintenanceRules.StepPut && s != AIMaintenanceRules.StepPost;
        }
        C(all && AIMaintenanceRules.SalvageNext(never) == AIMaintenanceRules.StepUnconfirmed,
            "SF13. whatever else is seen: once the request is out, or the goal is closed, the rule never says put or post again; ScrapPart up without the item seen gone is not done");
        // ---- the rules beside the flow
        C(AIMaintenanceRules.SalvageRoom(1, false, 0) == null && AIMaintenanceRules.SalvageRoom(0, true, 0) == null && AIMaintenanceRules.SalvageRoom(0, false, 0) != null
            && AIMaintenanceRules.SalvageRoom(1, false, 1) != null && AIMaintenanceRules.SalvageRoom(2, false, 1) == null && AIMaintenanceRules.SalvageRoom(1, true, 1) == null
            && AIMaintenanceRules.SalvageRoom(1, true, 2) != null,
            "SF14. room: the ScrapPart needs a stack or a slot, every material without a stack a slot of its own, counted against the empty slots after the put");
        C(AIMaintenanceRules.SalvageLastTool(true, false, false, 0, 3) != null && AIMaintenanceRules.SalvageLastTool(true, false, false, 1, 0) == null
            && AIMaintenanceRules.SalvageLastTool(true, false, true, 0, 0) == null && AIMaintenanceRules.SalvageLastTool(false, true, false, 5, 0) != null
            && AIMaintenanceRules.SalvageLastTool(false, true, false, 0, 1) == null && AIMaintenanceRules.SalvageLastTool(false, false, false, 0, 0) == null
            && AIMaintenanceRules.SalvageLastTool(true, true, false, 1, 0) != null && AIMaintenanceRules.SalvageLastTool(true, false, false, 0, 0).Contains("곡괭이"),
            "SF15. the last usable pick or weapon is refused with or without a hold record; a broken one may be salvaged; other things are not tools");
        C(AIMaintenanceRules.SalvagePinned(true, true) == null && AIMaintenanceRules.SalvagePinned(true, false) != null && AIMaintenanceRules.SalvagePinned(false, false) != null && AIMaintenanceRules.SalvagePinned(false, true) != null,
            "SF16. only the exact item seen in the slot when the goal was set is salvaged: another item of that name there later, or no record, refuses");
        C(AIMaintenanceRules.SalvageResumes(true, false, false, false) && AIMaintenanceRules.SalvageResumes(true, false, true, true) && !AIMaintenanceRules.SalvageResumes(true, false, true, false)
            && !AIMaintenanceRules.SalvageResumes(true, true, false, false) && !AIMaintenanceRules.SalvageResumes(false, false, false, false),
            "SF17. a goal takes up the item already in the station only when it means that item: set with the slot empty, or with that very item; not when another item of the name sat there");
        // ---- the wiring, pinned in the source
        string goals = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIGoals.cs"));
        string features = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIGoalFeatures.cs"));
        C(src.Contains("string step = AIMaintenanceRules.SalvageNext(f);") && src.Contains("string step = AIMaintenance.SalvageStep(world, player, _request, _pending, out string why);")
            && src.Contains("if (p.PostedKind == \"salvage\") { SettleSalvage(world, player, s, p, out _); return; }"),
            "SF18. source: the skill and the observer decide by SalvageNext; a posted request left by its skill is settled by the observer with the same rule");
        C(goals.Contains("AIMaintenance.SalvageUnconfirmed(server, player, Goal, out string unconfirmed)") && goals.Contains("EndIn(StepPath.Unconfirmed, unconfirmed, AIMaintenanceRules.SalvageUnconfirmedWhy)")
            && goals.Contains("AIMaintenance.PinSalvage(server, player, g, pins);") && !features.Contains("ReturnCandidate(")
            && File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMaintenance.Salvage.cs")).Contains("var c = ReturnCandidate(world, player, null);"),
            "SF19. source: an unconfirmed salvage closes its goal as unknown (not completed); the item is fixed when the goal is set; the take back is the code's own auto take (ReturnCandidate behind AutoTake), not a row added under every goal");
        var unconfirmedResult = AIStepResult.Decide(new StepEndIn { Path = StepPath.Unconfirmed, EndWhy = AIMaintenanceRules.SalvageUnconfirmedWhy });
        C(unconfirmedResult.Outcome == "unknown" && unconfirmedResult.ToGoalEnd().Outcome == "unknown" && !AIPlanRules.StepDone(unconfirmedResult.Trigger),
            "SF20. an unconfirmed salvage decides outcome unknown and its trigger does not advance a plan as done", unconfirmedResult.Outcome);
        C(src.Contains("why = SalvageRoomWhy(world, player, request, !resume);") && src.Contains("string room = SalvageRoomWhy(world, player, request, true); if (room != null) return room;")
            && src.Contains("Room = SalvageRoomWhy(world, player, request, false),") && src.Contains("string last = LastTool(world, player, slot, item); if (last != null) return last;"),
            "SF21. source: room is looked at for the choice, before the put and before the request; the last-tool rule is part of every target check");
        SalvageFix(src, goals);
    }

    // 검수(2026-11-15, review-cb1f3617) 뒤 보강: M1 (an item left in the station after a processed request can be taken back;
    // the reason of "gone, no ScrapPart"), M2 (the resume and the request look at the last usable pick / weapon again), M3
    // (an item of that name in the slot is the goal's item, checked as a new request), L2 (the same goal set again takes
    // the request in flight over), L3 (the life list says '이어서 분해' only when the choice would take it), and the counts
    // the C# did alone (room, last tool) as rules. The review's mutations of the C# (its 4절) fail SF21 / SF29-SF31.
    static void SalvageFix(string src, string goals)
    {
        // ---- M1: how a processed request is settled
        bool settleOk = true;
        for (int bits = 0; bits < 16; bits++)
        {
            bool done = (bits & 1) != 0, read = (bits & 2) != 0, gone = (bits & 4) != 0, exact = (bits & 8) != 0;
            string want = done ? AIMaintenanceRules.SettleDone : read && !gone && exact ? AIMaintenanceRules.SettleKeepPut : AIMaintenanceRules.SettleEnd;
            settleOk &= AIMaintenanceRules.SalvageSettle(done, read, gone, exact) == want;
        }
        var stuck = new SalvageSim { PostApplies = false };   // the request is processed and the server does not destroy the item
        string endStuck = stuck.Run();
        bool exactThere = stuck.StationSlot >= 0 && stuck.Station[stuck.StationSlot] == stuck.Item;
        string settled = AIMaintenanceRules.SalvageSettle(false, true, false, exactThere);
        // after keep_put the record is "put and left there" (its last request the put, nothing in flight) and its goal is closed
        var closedGoal = new AIMaintenanceRules.SalvageResumeFacts { Closed = true, PutSeenIdle = true, NamesPutItemAndSlot = true };
        bool offered = AIMaintenanceRules.SalvageOfferReturn(true, false, false, AIMaintenanceRules.SalvageResumeWhy(closedGoal) == null);
        stuck.NewRun(); string againStuck = stuck.Run();
        C(settleOk && endStuck == AIMaintenanceRules.StepUnconfirmed && exactThere && settled == AIMaintenanceRules.SettleKeepPut && offered
            && againStuck == AIMaintenanceRules.StepRefuseClosed && stuck.Posts == 1,
            "SF22. M1: the request was processed and the item sits exactly as put in the station slot — the record stays 'put', the take back is offered, the goal stays closed (no second request)",
            $"{endStuck}/{settled}/{againStuck}");
        // ---- M1: the words of "gone, ScrapPart not up"
        var full = new SalvageSim { Materials = new[] { "CopperBar" } };
        full.Run(3); full.Fill(); full.Run();   // the bag filled between the request and its processing (SF5)
        var other = new SalvageSim { SomeoneTakes = true }; string endOther = other.Run();   // someone took the item before the processing; the bag has room
        string wFull = AIMaintenanceRules.SalvageNoScrapWhy(full.ScrapRoomNow(), true, "None"), wOther = AIMaintenanceRules.SalvageNoScrapWhy(other.ScrapRoomNow(), true, "None"),
            wSwap = AIMaintenanceRules.SalvageNoScrapWhy(true, false, "IronSword");
        C(!full.ScrapRoomNow() && other.ScrapRoomNow() && endOther == AIMaintenanceRules.StepUnconfirmed && other.Scrap == 0
            && wFull.Contains("발밑") && wFull.Contains("자리") && !wOther.Contains("떨어뜨렸을") && wOther.Contains("다른 사람이나 다른 AI") && wSwap.Contains("IronSword") && !wSwap.Contains("떨어뜨렸을")
            && src.Contains("AIMaintenanceRules.SalvageNoScrapWhy(roomNow,") && !src.Contains("가방이 차면 게임이 발밑에 떨어뜨림: 발밑을 확인"),
            "SF23. M1 words: 'gone, ScrapPart not up' names a full bag only when there is no room now; with room (looked at right before the request) someone else took or salvaged it", wOther);
        // ---- M2: picks A (put into the station) and B (in the bag); B broke while A sat there
        Func<int, (bool, bool, bool, bool)> bOk = i => (true, false, true, false), bBroken = i => (true, true, true, false), none = i => (false, false, false, false);
        string lastOk = AIMaintenanceRules.SalvageLastToolSeen(true, false, false, 1, bOk), lastNow = AIMaintenanceRules.SalvageLastToolSeen(true, false, false, 1, bBroken);
        var resume = new AIMaintenanceRules.SalvageResumeFacts { PutSeenIdle = true, NamesPutItemAndSlot = true, LastTool = lastOk };
        var resumeNow = resume; resumeNow.LastTool = lastNow;
        string whyNow = AIMaintenanceRules.SalvageResumeWhy(resumeNow);
        C(lastOk == null && lastNow != null && AIMaintenanceRules.SalvageResumeWhy(resume) == null && whyNow == lastNow
            && !AIMaintenanceRules.SalvageOfferReturn(true, false, false, AIMaintenanceRules.SalvageResumeWhy(resume) == null)
            && AIMaintenanceRules.SalvageOfferReturn(true, false, false, whyNow == null),
            "SF24. M2: taking up the put item again looks at the last usable pick again — B broke meanwhile: refused, and the put item is offered back instead", whyNow ?? "null");
        var r = resume; r.Closed = true; bool c1 = AIMaintenanceRules.SalvageResumeWhy(r) != null;
        r = resume; r.PutSeenIdle = false; bool c2 = AIMaintenanceRules.SalvageResumeWhy(r) != null;
        r = resume; r.NamesPutItemAndSlot = false; bool c3 = AIMaintenanceRules.SalvageResumeWhy(r) == AIMaintenanceRules.ResumeNotThisGoal;
        r = resume; r.PinKnown = true; r.PinIsThePutItem = false; bool c4 = AIMaintenanceRules.SalvageResumeWhy(r) == AIMaintenanceRules.ResumeNotThisGoal;
        r = resume; r.PinKnown = true; r.PinIsThePutItem = true; bool c5 = AIMaintenanceRules.SalvageResumeWhy(r) == null;
        r = resume; r.Closed = true; r.LastTool = lastNow; bool c6 = AIMaintenanceRules.SalvageResumeWhy(r) != lastNow;   // one request per goal is said first
        C(c1 && c2 && c3 && c4 && c5 && c6,
            "SF25. the resume rule (choice, life list, revalidation, take-back offer): a closed goal, a request of the record in flight, a goal that does not mean the put item, the last usable tool — each refuses; set with that very item it is taken up");
        // ---- the salvage request (step 2)
        var post = new AIMaintenanceRules.SalvagePostFacts { GoalNames = true, PutSeen = true, PrevProcessed = true, ExactInStation = true };
        bool postOk = AIMaintenanceRules.SalvagePostWhy(post) == null;
        var q = post; q.GoalNames = false; postOk &= AIMaintenanceRules.SalvagePostWhy(q) != null;
        q = post; q.Closed = true; postOk &= AIMaintenanceRules.SalvagePostWhy(q) != null;
        q = post; q.Station = "far"; postOk &= AIMaintenanceRules.SalvagePostWhy(q) == "far";
        q = post; q.PutSeen = false; postOk &= AIMaintenanceRules.SalvagePostWhy(q) != null;
        q = post; q.PrevProcessed = false; postOk &= AIMaintenanceRules.SalvagePostWhy(q) != null;
        q = post; q.ExactInStation = false; postOk &= AIMaintenanceRules.SalvagePostWhy(q) != null;
        q = post; q.Kind = "kind"; postOk &= AIMaintenanceRules.SalvagePostWhy(q) == "kind";
        q = post; q.Room = "room"; postOk &= AIMaintenanceRules.SalvagePostWhy(q) == "room";
        q = post; q.LastTool = lastNow; string postLast = AIMaintenanceRules.SalvagePostWhy(q); postOk &= postLast != null && postLast.StartsWith(lastNow) && postLast.Contains("되찾기");
        q = post; q.Closed = true; q.Room = "room"; postOk &= AIMaintenanceRules.SalvagePostWhy(q) != "room";
        C(postOk, "SF26. the salvage request goes out only when every fact allows it (goal, one request, station, put seen, nothing in flight, exact item, kind, room); M2: the last usable pick is looked at right before the request too");
        // ---- M3: broken pick P put from slot 12 and left; a new pick X of that name came into slot 12; the goal is set with slot 12
        bool g1 = AIMaintenanceRules.SalvageGoalResumes(true, false), g2 = !AIMaintenanceRules.SalvageGoalResumes(true, true),
            g3 = !AIMaintenanceRules.SalvageGoalResumes(false, false) && !AIMaintenanceRules.SalvageGoalResumes(false, true);
        var m3 = new AIMaintenanceRules.SalvageResumeFacts { PutSeenIdle = true, NamesPutItemAndSlot = true, PinKnown = true, PinIsThePutItem = false };
        string m3Why = AIMaintenanceRules.SalvageResumeWhy(m3);
        bool m3Back = AIMaintenanceRules.SalvageOfferReturn(true, false, false, m3Why == null);
        // X then gets every check of a new request: as the last usable pick (P is broken) it is refused; with another usable one it may go
        string xLast = AIMaintenanceRules.SalvageLastToolSeen(true, false, false, 1, bBroken);
        string xWithOther = AIMaintenanceRules.SalvageLastToolSeen(true, false, false, 2, i => i == 0 ? (true, true, true, false) : (true, false, true, false));
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        C(g1 && g2 && g3 && m3Why == AIMaintenanceRules.ResumeNotThisGoal && m3Back && xLast != null && xWithOther == null
            && src.Contains("if (AIMaintenanceRules.SalvageGoalResumes(parkedNames, slotHolds))") && src.Contains("else { string target = SalvageSlot(world, player, slot, name, slot, out _); if (target != null) return target; }")
            && brief.Contains("그 칸에 같은 이름의 다른 물건이 들어와 있으면 대상은 그 칸의 물건이다") && !brief.Contains("같은 item·slot의 salvage를 다시 내면 이어서 분해하며"),
            "SF27. M3: an item of that name in the goal's slot is the goal's item (checked as a new request: fixed exactly, the last usable pick); the put one is offered back, not salvaged by it; brief.md says so", m3Why ?? "null");
        // ---- L2
        bool takeOk = true;
        for (int bits = 0; bits < 16; bits++) takeOk &= AIMaintenanceRules.SalvageTakesOver((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0) == (bits == 7);
        C(takeOk && src.Contains("AIMaintenanceRules.SalvageTakesOver(e.Stage == 0,") && src.Contains("e.Goal = g;") && goals.Contains("AIMaintenance.PinSalvage(server, player, g, pins);"),
            "SF28. L2: the same salvage goal set again while its request is out and not settled takes that request over (its result ends the new goal); not once settled, not another item or station, not when it fixed another item");
        // ---- the room count (review M5: it was in the C# alone)
        const int S = 7, W = 5, X = 9;   // ScrapPart, Wood, a tool
        (int, int, bool)[] bag1 = { (0, 0, false), (X, 1, false), (S, 5, true) }, bag2 = { (X, 1, false), (X, 1, false) }, bag4 = { (S, 9998, true), (0, 0, false) },
            bag5 = { (S, 9999, true), (S, 10, true), (W, 3, true) }, bag6 = { (-1, 0, false), (W, 1, false) };
        Func<int, (int, int)> noPart = j => (0, 0), wood = j => (W, 1);
        string room1 = AIMaintenanceRules.SalvageRoomSeen(3, i => bag1[i], false, S, 2, 0, noPart);
        string room2 = AIMaintenanceRules.SalvageRoomSeen(2, i => bag2[i], true, S, 2, 0, noPart);
        string room3 = AIMaintenanceRules.SalvageRoomSeen(2, i => bag2[i], true, S, 2, 1, wood);
        string room4 = AIMaintenanceRules.SalvageRoomSeen(2, i => bag4[i], false, S, 2, 1, wood);
        string room5 = AIMaintenanceRules.SalvageRoomSeen(3, i => bag5[i], false, S, 2, 1, wood);
        string room6 = AIMaintenanceRules.SalvageRoomSeen(2, i => bag6[i], false, S, 2, 0, noPart);
        string room7 = AIMaintenanceRules.SalvageRoomSeen(1, i => (0, 0, false), false, S, 2, 2, j => j == 0 ? (W, 0) : (S, 3));
        string room8 = AIMaintenanceRules.SalvageRoomSeen(2, i => bag2[i], false, S, 2, 0, noPart);
        C(room1 == null && room2 == null && room3 != null && room3.Contains("새 칸 2개") && room4 != null && room5 == null && room6 != null && room7 == null && room8 != null
            && src.Contains("return AIMaintenanceRules.SalvageRoomSeen(") && src.Contains("itemInBag && AIInventory.IsMain(world, player, request.SourceSlot), (int)ObjectID.ScrapPart, request.ExpectedScrap"),
            "SF29. room counted from the bag as seen: empty slots, the slot the put frees, the smallest stack under 9999, an unreadable slot not empty, materials of max 0 and ScrapPart parts left out",
            $"{room1}|{room2}|{room3}|{room4}|{room5}|{room6}|{room7}|{room8}");
        // ---- the last-tool count (review M6: it was in the C# alone)
        bool lt = AIMaintenanceRules.SalvageLastToolSeen(false, false, false, 0, none) == null
            && AIMaintenanceRules.SalvageLastToolSeen(true, false, false, 1, none) != null
            && AIMaintenanceRules.SalvageLastToolSeen(true, false, false, 1, bOk) == null
            && AIMaintenanceRules.SalvageLastToolSeen(true, false, false, 1, bBroken) != null
            && AIMaintenanceRules.SalvageLastToolSeen(true, false, true, 0, none) == null
            && AIMaintenanceRules.SalvageLastToolSeen(false, true, false, 1, i => (true, false, false, true)) == null
            && AIMaintenanceRules.SalvageLastToolSeen(false, true, false, 1, i => (true, false, true, false)) != null
            && AIMaintenanceRules.SalvageLastToolSeen(false, true, false, 1, i => (true, true, false, true)) != null;
        C(lt && src.Contains("return AIMaintenanceRules.SalvageLastToolSeen(") && src.Contains("return (true, PlayerController.ItemIsBroken(other.objectData),"),
            "SF30. the last usable pick / weapon counted from what is carried: its own slot and empty slots not counted, a broken other one not usable, a pick is not a weapon");
        // ---- the wiring: the C# fills the facts and asks the rules above (the C# mutations of the review's 4절 fail here)
        string[] wiring =
        {
            "return AIMaintenanceRules.SalvageResumeWhy(new AIMaintenanceRules.SalvageResumeFacts",
            "            Closed = EndedFor(s, g) != null,\n            PutSeenIdle = p.PutConfirmed && p.PostedKind == \"put\",",
            "            LastTool = LastTool(world, player, -1, p.Current),\n",
            ": ResumeWhy(world, player, s, p, g);\n            if (resumeWhy != null) { s.LastResult = SalvageText(p) + \"; \" + resumeWhy; return null; }",
            "return ResumeWhy(world, player, s, p, SalvageGoal()) ?? SalvageRoomWhy(world, player, request, false);",
            "p.Posted && QueueReady(world, player, p, false) != null, ResumesIt(world, player, s, p, SalvageGoal()));",
            "if (ResumesIt(world, player, s, p, SalvageGoal())) return \"현재 목표가 이 물건의 분해를 이어 감; 되찾지 않음\";",
            "why = AIMaintenanceRules.SalvagePostWhy(new AIMaintenanceRules.SalvagePostFacts",
            "GoalNames = names, Closed = EndedFor(s, g) != null,",
            "LastTool = exact ? LastTool(world, player, -1, p.Current) : null,",
            "        });\n        if (why != null) return false;\n        p.MaterialsBefore.Clear();",
            "string settle = AIMaintenanceRules.SalvageSettle(done, read, gone, exact);",
            "s.SalvageEnded.Stage = done ? 1 : 2;",
            "SetSlotObservation(p, \"분해 요청 게시; 소비/물건·가방 변화 미확인\");\n        s.SalvageEnded = new SalvageEnd { Goal = g, Stage = 0,",
            "if (ended != null) { s.LastResult = ended.Fact + \" 이 목표로는 다시 넣거나 분해하지 않음\"; return null; }",
            "string target = SalvageSlot(world, player, activeSlot, activeItem, activeSlot, out item) ?? PinWhy(s, g, item);",
            "string target = SalvageSlot(world, player, request.SourceSlot, activeItem, activeSlot, out var item) ?? PinWhy(s, g, item); if (target != null) return target;",
            "var ended = EndedFor(s, SalvageGoal()); if (ended != null) return ended.Fact + \" 이 목표로는 다시 넣거나 분해하지 않음\";",
            "if (States.TryGetValue(AIAgent.Cur, out var st) && EndedFor(st, AIGoals.Goal)?.Stage == 1)",
        };
        string flat = src.Replace("\r\n", "\n");
        var missing = Array.FindAll(wiring, w => !flat.Contains(w));
        C(missing.Length == 0 && goals.Contains("Goal.kind == GoalKind.Maintenance && !CompletionObserved && !AIBrain.InCombatNow && AIMaintenance.SalvageUnconfirmed(server, player, Goal, out string unconfirmed)"),
            "SF31. source: the choice, the revalidation, the take-back offer and the request ask the rules above with the facts seen; one request per goal, the pin, the settle stage, the closing",
            string.Join(" | ", missing));
    }

    static void MaintenanceFixesAndExits()
    {
        void C(bool ok, string what, string detail = "") => Program.Check(ok, detail == "" ? what : what + " — " + detail);

        // Pending loss judgement: intact clears Lost; own take with empty upgrade slot settles as OwnTakeDone; other item or non-take missing marks Lost
        int vIntact = AIMaintenanceRules.JudgePendingLoss(true, true, false, false, false, "CopperPick", "CopperPick", out string o0, out string l0);
        int vHeld = AIMaintenanceRules.JudgePendingLoss(false, true, false, true, true, "CopperPick", "None", out string o1, out string l1);
        int vArrived = AIMaintenanceRules.JudgePendingLoss(false, true, true, false, true, "CopperPick", "None", out string o2, out string l2);
        int vTakeEmpty = AIMaintenanceRules.JudgePendingLoss(false, true, false, false, true, "CopperPick", "None", out string o3, out string l3);
        int vTakeOther = AIMaintenanceRules.JudgePendingLoss(false, true, false, false, false, "CopperPick", "DirtWall", out string o4, out string l4);
        int vPutEmpty = AIMaintenanceRules.JudgePendingLoss(false, false, false, false, true, "CopperPick", "None", out string o5, out string l5);
        int vPutOther = AIMaintenanceRules.JudgePendingLoss(false, false, false, false, false, "CopperPick", "DirtWall", out string o6, out string l6);
        C(vIntact == 0 && o0 == null && l0 == null
            && vHeld == 1 && o1 != null && o1.Contains("지금 지님") && l1 == null
            && vArrived == 1 && o2 != null && o2.Contains("그 뒤 옮겨짐") && l2 == null
            && vTakeEmpty == 1 && o3 == "자기 회수 요청 처리 확인, 자기 업그레이드 칸 비어 있음(회수됨; 이후 이동은 이 기록으로 확인하지 않음)" && l3 == null
            && vTakeOther == 2 && o4 == null && l4 != null && l4.Contains("자기 업그레이드 칸에 다른 물건 DirtWall")
            && vPutEmpty == 2 && o5 == null && l5 == "자기 업그레이드 칸이 비어 있음"
            && vPutOther == 2 && o6 == null && l6 == "자기 업그레이드 칸에 다른 물건(DirtWall)",
            "C2-1. JudgePendingLoss settles processed own take with empty upgrade slot as OwnTakeDone and flags Lost only for other item or non-take loss");

        // Replan payloads and renders
        var lostItem = new MaintenanceItemFact("CopperMiningPick", 0, 10, 90, 1, GearRole.Pick, 0, 0);
        var lostFact = new MaintenanceLostFact(true, "upgrade", 12, lostItem, "station:UpgradeForge@2,1", "자기 업그레이드 칸이 비어 있음", 7, true, false);
        var evLost = EventRecord.ReplanMaintenanceLost(lostFact);
        var evGone = EventRecord.ReplanSalvageStationGone("station:SalvageAndRepairStation@3,4", lostItem);
        string expectedLostBody = "자기 pending 장비 CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)(원래 슬롯 12, 투입 확인, 레벨 변화 미확인)를 station:UpgradeForge@2,1에서 돌려받을 수 없음: 자기 업그레이드 칸이 비어 있음(직접 보고 확인). 자기 업그레이드 칸은 이 캐릭터의 칸이라 다른 플레이어가 꺼낼 수 없음; 어디로 갔는지는 확인 못 함";
        string expectedGoneBody = "분해대 station:SalvageAndRepairStation@3,4가 자리에서 사라져 넣어 둔 CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)을(를) 확인하지 못해 회수 기록을 마침";
        C(AIReportEventsReplan.Render(evLost, evLost.Subject) == "정비 장비를 잃음 — 회수 불가로 기록을 자동 포기함: " + expectedLostBody
            && evGone.SubKind == (int)ReplanKind.SalvageStationGone
            && !evGone.Subject.Flag
            && AIReportEventsReplan.Render(evGone, evGone.Subject) == "분해대 소실 — " + expectedGoneBody,
            "C2-2. ReplanMaintenanceLost and ReplanSalvageStationGone render expected neutral facts from structured payloads");

        // Source wiring checks
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string ReadS(string rel) => File.ReadAllText(Path.Combine(scripts, rel)).Replace("\r\n", "\n");
        string maint = ReadS("AIMaintenance.cs");
        string pending = ReadS("AIMaintenance.Pending.cs");
        string salvage = ReadS("AIMaintenance.Salvage.cs");
        string testPut = ReadS("AIMaintenance.TestPut.cs");
        string menu = ReadS("AIInventoryMenu.cs");
        string loop = ReadS("AIBrain.Loop.cs");
        string maintBrain = ReadS("AIBrain.MaintenanceScript.cs");
        string body = ReadS("AIBody.cs");
        string cmds = ReadS("AIBody.Commands.cs");

        int rfStart = maint.IndexOf("private static void RebindForge(", StringComparison.Ordinal);
        int rfEnd = rfStart >= 0 ? maint.IndexOf("\n    }", rfStart, StringComparison.Ordinal) : -1;
        string rfBody = rfStart >= 0 && rfEnd > rfStart ? maint.Substring(rfStart, rfEnd - rfStart) : "";
        C(maint.Contains("private static List<(Entity entity, float3 pos)> FindStations(World world, ObjectID kind, bool includeDisabled = false)")
            && rfBody.Contains("p.Request.Station = found;")
            && rfBody.Contains("p.PutMove.chest = found;")
            && rfBody.Contains("p.TakeMove.chest = found;")
            && !rfBody.Contains("fromEntity") && !rfBody.Contains("toEntity")
            && !maint.Contains("LostPlayers") && !pending.Contains("LostPlayers")
            && !maint.Contains("if (mode == \"salvage\") { }") && maint.Contains("switch (mode)"),
            "C2-3. RebindForge updates only Station and chest, FindStations is shared, LostPlayers and empty salvage branch are removed");

        C(salvage.Contains("private static void RebindSalvage(World world, Pending p, Entity found = default(Entity))")
            && salvage.Contains("if (p.PutMove != null) { p.PutMove.toEntity = found; p.PutMove.chest = found; }")
            && salvage.Contains("if (p.TakeMove != null) { p.TakeMove.fromEntity = found; p.TakeMove.chest = found; }")
            && salvage.Contains("RebindSalvage(world, p);"),
            "C2-4. RebindSalvage rebinds Station, PutMove.{toEntity,chest}, and TakeMove.{fromEntity,chest}");

        C(maint.Contains("p.LostFresh = false;")
            && maint.Contains("if (AIInventory.UpgradeSlot(world, player) != p.Request.InputSlot) return;")
            && maint.Contains("if (!AIInventory.Read(world, player, p.Request.InputSlot, out var item)) return;")
            && maint.Contains("AIMaintenanceRules.StepPendingLoss(")
            && maint.Contains("if (p == null || p.Lost == null || !p.LostFresh) return false;")
            && !maint.Contains("대장간 입력 칸 빔")
            && maint.Contains("int upg = AIInventory.UpgradeSlot(world, player);")
            && maint.Contains("if (i != upg && buf[i].objectID == item.objectID"),
            "C2-5. ObserveLoss splits Hold/Normal/Lost via StepPendingLoss, AutoAbandonLost requires LostFresh, and HeldCount excludes UpgradeSlot");

        // Pending loss state sequences: Hold (read failure or slot mismatch) must clear LostFresh and never trigger auto-abandon from stale Lost.
        string seq1Lost = null; bool seq1Fresh = false;
        int s1a = AIMaintenanceRules.StepPendingLoss(true, true, true, false, false, false, false, false, "CopperPick", "DirtWall", ref seq1Lost, ref seq1Fresh, out _);
        int s1b = AIMaintenanceRules.StepPendingLoss(true, true, false, false, false, false, false, false, "CopperPick", "", ref seq1Lost, ref seq1Fresh, out _);
        bool seq1NoAutoAbandonOnHold = !(seq1Lost != null && seq1Fresh);
        int s1c = AIMaintenanceRules.StepPendingLoss(true, true, true, true, false, false, false, false, "", "", ref seq1Lost, ref seq1Fresh, out _);
        string seq2Lost = null; bool seq2Fresh = false;
        int s2a = AIMaintenanceRules.StepPendingLoss(true, true, true, false, false, false, false, false, "CopperPick", "DirtWall", ref seq2Lost, ref seq2Fresh, out _);
        int s2b = AIMaintenanceRules.StepPendingLoss(true, false, false, false, false, false, false, false, "CopperPick", "", ref seq2Lost, ref seq2Fresh, out _);
        bool seq2NoAutoAbandonOnSlotChange = !(seq2Lost != null && seq2Fresh);
        C(s1a == AIMaintenanceRules.PendingLossConfirmed
            && s1b == AIMaintenanceRules.PendingLossHold && seq1NoAutoAbandonOnHold
            && s1c == AIMaintenanceRules.PendingLossNormal && seq1Lost == null && !seq1Fresh
            && s2a == AIMaintenanceRules.PendingLossConfirmed
            && s2b == AIMaintenanceRules.PendingLossHold && seq2NoAutoAbandonOnSlotChange,
            "C2-5b. StepPendingLoss preserves pending with 0 auto-abandons across other->readFail->intact and other->slotMismatch");

        C(!menu.Contains("customHead")
            && maint.Contains("AIInventoryMenu.IdleTakeRow(world, player, observation, next.Cost.Item, take, c.Key, currentKey, out var refused, allowed: c.May);")
            && maint.Contains("words = AIRepairFacts.FetchWords(row.itemCount, c.Key, next.ShortBy, chosen.Mode, next.Item);")
            && !maint.Contains("WithoutIdleHead"),
            "C2-6. MaterialFetch makes its shortage words from the row IdleTakeRow returned (the row's own count), with no head passed in");

        int widenAt = loop.IndexOf("if (AIBaseWidenRun.Owns(server, player, now)) return;", StringComparison.Ordinal);
        int flushAt = loop.IndexOf("FlushMaintenanceAutoExits(server, player, now);", StringComparison.Ordinal);
        int salvTakeAt = loop.IndexOf("if (SalvTakeOwns(server, player, now)) return;", StringComparison.Ordinal);
        C(widenAt > 0 && flushAt > widenAt && salvTakeAt > flushAt
            && maintBrain.Contains("AIMaintenance.AutoAbandonLost(server, player, out string lostFact, out bool lostBlocks, out string lostItem)")
            && maintBrain.Contains("AIGoals.EndBlocked(server, player, now, lostFact, StepWhy.Stalled, relatedItems: rel);")
            && maintBrain.Contains("AIMaintenance.CheckSalvageStationGone(server, player, out string goneFact, out bool goneBlocks)")
            && maintBrain.Contains("AIGoals.EndBlocked(server, player, now, goneFact, StepWhy.NoItem, relatedItems: new List<string> { \"SalvageAndRepairStation\" });")
            && salvage.Contains("if (AtTile(em, p.Request.Station, ObjectID.SalvageAndRepairStation, p.Request.Tile))")
            && salvage.Contains("AIBaseStockReader.MoveHeld(holdKey,")
            && salvage.Contains("FindAt(world, ObjectID.SalvageAndRepairStation, p.Request.Tile, includeDisabled: true)")
            && salvage.Contains("EventRecord.ReplanSalvageStationGone(stationWhere, itemSnap)"),
            "C2-7. FlushMaintenanceAutoExits runs between AIBaseWidenRun and SalvTakeOwns and wires both auto-abandon and salvage station-gone exits");

        C(body.Contains("\"maintlost\",")
            && cmds.Contains("case \"maintlost\":")
            && cmds.Contains("AIMaintenance.TestOnlyCorruptPending(server, player, out string mlog, mode)")
            && testPut.Contains("public static string TestOnlyCorruptPending(World world, Entity player, out string log, string mode = \"empty\")")
            && testPut.Contains("if (p.TakeConfirmed)")
            && testPut.Contains("QueueReady(world, player, p, false)")
            && testPut.Contains("SameObject(cur, p.Current)")
            && testPut.Contains("default(ContainedObjectsBuffer)")
            && testPut.Contains("ObjectID.WallDirtBlock")
            && !testPut.Contains("s.Pending ="),
            "C2-8. /ai maintlost enforces strict live-pending preconditions and supports empty (default) and dirty modes without modifying s.Pending");
    }
}
