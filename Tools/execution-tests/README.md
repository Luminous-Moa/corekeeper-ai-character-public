# Common execution regression

Run from the repository root with PowerShell (the gates run it too: `Tools/core-tests/gates.sh`, gate `execution-tests`).

```powershell
./Tools/execution-tests/run.ps1                 # extract, build and run; exit code 0 = every check passed
./Tools/execution-tests/run.ps1 -GenerateOnly   # the extraction into .generated alone (no build)
```

The run checks that quota and blocked-state observations keep the chosen execution alive, then exercises explicit replan, stop, new action, step completion, the plan steps and the upper planner's answers.

The project links the whole Unity-free `Core` folder (as `Tools/core-tests`, with the game's `Unity.Mathematics.dll`) and the actual `AIGoals`, `AIExpedition`, `AISkill`, goal display and frame profiler sources. The runner extracts the actual `Apply`, `ObserveExecution`, `AIActions.Stale`, `AIBody.Stop`, `AIBody.EndSkill`, skill-ended callback, pending-choice cancellation helpers, data classes and the planner members the tests run (goal end and next step, step answer, hold, report and request, the plan's order and owner checks) verbatim from their production files before compiling them. Source changes therefore reach the harness on the next run. It does not implement a second copy of those decisions.

`Stubs.cs` supplies Unity/world, inventory, physical input and event boundaries; `GameBoundary.cs` the game-side features the linked files call (chest sorting, shares, maintenance, gathermore …); `PlannerBoundary.cs` the planner's transport, report serialization and its feature hooks. A feature boundary does nothing, as when the feature is off or has nothing to do: each feature has its own tests. Switches the game has on by default are off here (`AITestSwitches.CraftScript`, `ReportSlim`, `MoveScript`, `GatherHand`, `ChestSortActive`): the code those switches turn on is not tested by this harness. `ApplyPlanForTest` takes the accepted answer's owner checks, plan set and step 1 goal only; run.ps1 stops when the side work it leaves out gets a new early return or refusal. This verifies the common execution policy and explicit-control dispatch offline. It does not run the complete scheduling loop, pathfinding, game inventory transactions, remote model responses or a real mining swing. Full game compilation and live play are separate checks.
