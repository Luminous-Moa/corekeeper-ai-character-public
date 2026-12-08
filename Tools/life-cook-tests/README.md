# Production cooking adapter

Run `dotnet run --project Tools/life-cook-tests -c Release` from the repository root.

`gates.sh` runs it as the `life-cook` gate (ok line `Life cooking production adapter: n passed, 0 failed`; a failed check throws and exits non-zero). When a branch's production change breaks it: a missing name or a changed signature is a build error — add it to `Boundary.cs` with the production signature (as `AINavigator.FailWords`, 2026-11-30: the production words without the walk's no-way facts, which this boundary does not have); a moved linked file is a path in `LifeCookTests.csproj`; an intended behaviour change is a failed check — fix its expectation in the same branch.

The project directly links the complete production `AICook.cs`, including `LifeEntries`, `ExactCandidate`, `Stale`, and `CookSkill`. `Boundary.cs` supplies only Unity/ECS data access, game recipe data and normal UI request/consumer boundaries. It does not copy the candidate or skill policies.

The scenarios check a valid non-recommended pair, second owned pot, exact ingredient order/variation, request batching, partial first/second input movement, automatic consumption with output growth, one-time fill, split identical-ingredient stacks and whole-stock versus exact-source batch capacity, requested-amount take, main inventory receipt versus cursor residue, stale slots/output, and approach-only remembered off-screen pots. It also checks the 2026-11-08 gap additions: an input1-only pot filled into input0, clearing an input slot back into the bag, and a top-up of the input that already holds the ingredient. These are offline adapter checks; they do not run a model/API or the actual game consumer.
