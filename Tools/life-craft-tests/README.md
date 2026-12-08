# Life craft production adapter

```powershell
& Tools/life-craft-tests/ExtractLifeBinding.ps1
dotnet run --project Tools/life-craft-tests -c Release
```

`gates.sh` runs both lines as the `life-craft-tests` gate (ok line `LIFE CRAFT CHECKS OK (n)`). The extracted AILife is written to `.generated/LifeBindingSource.cs`, which git ignores, so a run leaves the tree unchanged.

When a branch's production change breaks this gate: a missing name or a changed signature is a build error — add it to `GameBoundary.cs` / `Stubs.cs` with the production signature; a moved or split linked file is a path in `LifeCraftTests.csproj`; an intended behaviour change is a `[FAIL]` line — fix the check's expectation in the same branch.

Exit code 0 and the last line `LIFE CRAFT CHECKS OK (n)` = every check passed; otherwise `FAILED n of m` with the `  [FAIL] ` lines above it.

The project links the whole Unity-free `Core` folder (as `Tools/core-tests`, with the game's `Unity.Mathematics.dll`) and the actual `AISkill`, `InventorySkill` give-spot part and frame profiler sources. `Stubs.cs` supplies the Unity/world, DB and fixture boundaries; `GameBoundary.cs` the game-side features the linked files call in this one-member fixture: no shares between members, an empty base stock table (the known chests are the own chest memory), no chest sorting, the world's bases unset (the main base is the core (0,0)), no doors or objects in view. The code those switches turn on is not tested by this harness.

Links production AICraft/CraftSkill and AIInventory helpers. Exercises two current manual stations, materials supplied by any chest within 10 tiles of the station (2026-11-08 shared-chest decision; far chest excluded, chest slot change stale, bag+chest consumption corroborated), remembered auto-process stations excluded from craft items and places, a second-station exact selection shared by direct and tree leaves, an output-two recipe requested for three items (two calls, expected four), normal Craft UI queue payload, production awaiting cursor stow without false bag receipt or timeout completion, actual main receipt with extra output, material/recipe replacement rejection, and auto-process exclusion.

ECS/DB/native containers, route availability, surrounding modules and normal UI request queue representation are adapters; result buffer changes are supplied by the fixture. This does not execute the game consumer or model API. ExtractLifeBinding.ps1 copies the whole production AILife verbatim (since 가방상자 실기2 검수 1, 2026-11-11: the life page Compose and its Entries dispatch run too; the farm, cook, maintenance and rest entries are boundaries, the craft entries are the production AICraft.LifeEntries). Bagfix3CraftChecks/ComposeChecks walk the life cursor with the production Navigate and check which executions each step offers. The project also links the complete production AIBrain.Prep.cs and exercises WantedItems through a thin wrapper: output two, goal three, Wood two executes the identical tree/direct payload, and Wood one reports shortage one using the same runtime cost metadata. No binding or Prep decision policy is copied into fixtures.