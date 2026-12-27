# Common execution regression

Run from the repository root with PowerShell (the gates run it too: `Tools/core-tests/gates.sh`, gate `execution-tests`).

```powershell
./Tools/execution-tests/run.ps1                 # extract, build and run; exit code 0 = every check passed
./Tools/execution-tests/run.ps1 -GenerateOnly   # the extraction into .generated alone (no build)
```

The tests follow a host command or an upper plan through observation, script selection, application, completion and reporting. They also exercise rejection, delayed application, takeover, failure, retry and return to rest.

The project links the Unity-free `Core` folder, the game's `Unity.Mathematics.dll`, and production files including `AIGoals`, `AIExpedition`, `AISkill`, `AIBrain.StepPick`, `AIBrain.GatherScript`, `AIBrain.NoneScript`, and the planner's join, failure, delivery, event and step-result paths. The runner extracts individual production declarations for the scheduler, script registry, remaining area selections, motion gate, cancellation, skill completion, life receipts and planner response handling. Missing or ambiguous declarations stop extraction.

`ExtractFarm.ps1`, `ExtractMove.ps1` and `ExtractMaintenance.ps1` keep the area-specific source lists beside their respective test boundaries. `ExtractJoin.ps1` supplies host start, first-step validation and combat-report entry points. The craft switch is always on. The tests set the independent reporting and chest-sorting switches where needed.

`MemoryRecordingTests.cs` exercises the host goal command and the order capture, disable and goal clearing portion of `/ai stop`. `ExtractExperience.ps1` takes these entry points and the recording hooks from the game sources. `MemoryStubs.cs` connects them to an offline recorder and supplies world observations. Offline plan replies go through the full extracted `Answer` and `Apply`, including the first-step refusal and deferral paths. The tests check the live and frozen `AIWText` snapshots during transfer and compare each `ExpRecorder` goal-end payload with its summary in a temporary directory. SQLite and live play require separate checks.

`MaintenanceTakeTests.cs` runs the extracted `MaintenanceSkill`, `Take`, `RecoveryDestination` and `RecoveryNoRoom` in a namespace of its own, whose bag slots and request processing the test sets.

`Stubs.cs`, `GameBoundary.cs` and `ScriptBoundary.cs` supply world observations, candidate rows and metadata, inventories, paths, and body skills. The tests call the production preparation steps and area hooks directly at controlled frame times. They cover selection and handoff with these inputs. Live movement, path searches, actual inventory transactions and the complete game tick require separate game checks.

`PlannerBoundary.cs` supplies the upper transport and feature inputs. Production rendering reads the captured facts for the selected report fields. `ApplyPlanForTest` isolates ownership, plan assignment and the first goal. The full answer tests separately exercise production `Answer` and `Apply`, including late or rejected responses.

Run `Tools/travel-tests/candidate-progress/run.ps1 -SkipExecutionChecks` after this project. The candidate test regenerates the same `.generated` files and checks actual exploration and ore initializers through the gathering script.
