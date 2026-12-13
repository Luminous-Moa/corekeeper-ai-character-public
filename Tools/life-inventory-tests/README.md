# Life inventory production adapter

Run from the repository root:

```powershell
& Tools/life-inventory-tests/ExtractBase.ps1
& Tools/life-inventory-tests/ExtractLifeBinding.ps1
& Tools/life-inventory-tests/ExtractBagTidy.ps1
dotnet run --project Tools/life-inventory-tests -c Release
```

The existing bag final-review adapter cases were copied from the fixed `1fc89b9` evidence into this isolated test directory. The project links the current production `AIInventory` / `InventorySkill`, inventory rules and hand lease. `ExtractBase.ps1` extracts the current production AIBase preparation helpers verbatim; do not edit those slices to change policy.

`LifeCases.cs` exercises selected chest inspect, the complete source-slot axis beyond twelve slots, exact variation/quantity MoveAmount, actual two-sided main inventory receipt, unchanged original progress for a separate action and replacement stale rejection.

ECS, DB information, route availability, surrounding modules and the UI request queue are adapters. State changes are supplied by the fixture. This does not run the game consumer, model API or Unity. ExtractLifeBinding.ps1 extracts the production AILife prefix verbatim (everything before ExecuteStale), including Sync, Matches, Bind, Resolve, ForGoal and Remaining. The adapter does not duplicate matching/count policy. The game consumer remains outside this module adapter.

`ExtractBase.ps1` also extracts the production AIBody hand choices (ChooseSlot, HandSlot, CanHold, the weapon swap, ObjectHitSlot, CanHitObject, HasWorkingPick) verbatim into `BodyHandSlices.cs` as class `BodyHands`, with the pick-up hold rule of Core/AIBaseGuard.cs; `Bagfix2Review1Hands.cs` runs them on the fake world with the real AIInventory chosen-hand record. `Bagfix2Review1Cases.cs` runs the maintenance goal progress (Matches, ProgressKey, LifeProgress.Record, RequestSatisfied) for the three where forms.
