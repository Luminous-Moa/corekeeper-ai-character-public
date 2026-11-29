# Game facts for the mod (자료 층)

The mod ships scripts only, so static game facts ride in a generated C# file (the same way as `Tools/ui-font`).
Design: work session `코어키퍼-AI-캐릭터`, `work/2026-11/2026-11-10-정보추출/연결-설계.md` 3.3.

- `build.mjs` packs the eight extraction bundles and the dump's Korean names into
  `Assets/AIPlayerSpike/Scripts/Core/AIGameFactsData.cs` (gzip + base64 of tab-separated lines; first line: generated
  mark and input hash). `Core/AIGameFacts.cs` (hand-written, Unity-free) is the lookup.
- `coverage.mjs` writes the coverage table (`점검표.md`, `점검표.json`) next to the extraction, outside the repository.
- `model.mjs` is what both read: the class-level rules that turn bundle facts into records. `inputs.mjs` finds the inputs.

```
node Tools/game-facts/build.mjs [--facts <folder>]... [--dump <dump.json>] [--check]
node Tools/game-facts/coverage.mjs [--facts <folder>]... [--dump <dump.json>] [--out <folder>]
```

`--facts` is a folder that holds the bundle folders (repeatable). Without it: `GAME_FACTS` (`;`-separated), then the
work session's `2026-11-10-정보추출` and `2026-11-10-몬스터공격값`. The dump: `--dump`, then `KG_DATA`, this worktree's
`Tools/knowledge/data`, the main worktree's. The dump must be the one the bundles were extracted with (its SHA256 is in
every bundle's `inputs`); another build's dump is an error.

A skip (exit 0) is only "the extraction is not on this machine": nothing was named (`--facts`, `GAME_FACTS`, `--dump`)
and none of the default folders exists. One bundle missing, a named path that is wrong, or no dump is a failure.

`--check` (gate `game-facts` in `Tools/core-tests/gates.sh`) builds again and compares the unpacked payload and the
header with the committed file. The input hash in the header is taken over the content the data layer uses (the
payload's body lines), not over the input files' bytes: saving a bundle again with the same values, or a change in a
part that is not carried, does not move it. After the extraction changes: run `build.mjs`, then `coverage.mjs`, and
update the expected values in `Tools/core-tests/GameFactsTests.cs` if they moved.

`--check` only says the generated file follows the rules of `model.mjs`. What the rules are is pinned by
`model.test.mjs` (gate `game-facts-rules`): a small fixed input and the payload lines expected from it. The lookup is
pinned by `Tools/core-tests/GameFactsTests.cs` (group `GF`) and, on the game's runtime, by
`Tools/core-tests/monocheck/GameFactsCheck.cs`.

Rules the data keeps:

- The extraction JSON is the source of every value; nothing is typed by hand and the bundles are never edited.
- A value the extraction does not have is absent (null in C#), never 0 or a guess.
- An object whose (id, variation) has several source objects gets no values: the lookup answers `Ambiguous`.
- A charge attack's range 0 and a range attack's max `null` are "no distance limit" (the bundles' class notes).
- Kind `boss` entries of `monster-attacks.json` (boss marker components, no value) are not attacks; boss pattern
  damages come from `몬스터-특수공격` (every `damage` / `…Damage` / `damages.*` leaf, tile damage left out).
- An object number 0 (a projectile that is not set) is "none": absent, not 0.
- Switched off: an attack the game data turns off keeps its value and says so (`disabled`) — a range attack's
  `disabled`, a snake body's `disableDamage` (also on its pattern damage). The other attack classes have no such
  field in the class notes. The coverage table does not count a switched-off attack as an attack fact.
- May differ while the game runs (`runtimeMayDiffer`): the value is kept and marked when the extraction's unresolved
  list gives the reason `damage_per_level_entity` (AttackContinuously → the `continuous.*` pattern damage, Explosive →
  the `explosive` explosion row) or `runtime_override_by_boss_system` (ShootMortarProjectileState → the mortar record
  and the mortar attack) or `projectile_not_set_statically` (ShootMortarProjectileState → the same: the projectile
  itself is null, and the system that sets it while the game runs also rewrites that shot's damage and times —
  몬스터-특수공격 class notes, 박격포 "실행 중 덮어쓰기", `StateBehaviourModifierSystem.cs:1103-1120`,
  `SpiderRobotSystem.cs`). Reasons where every value concerned is simply absent (`damage_source_runtime`,
  `speed_unit_unavailable`, `walk_pattern_asset_not_in_inputs`, `multiple_same_class`) need no mark: the value is
  null. A marked reason on a class with no mapped record stops the build.
  Not marked, because the extraction names no object for it: a range attack's values that `CoreBossSystem.cs` /
  `StateBehaviourModifierSystem.cs:170` change while the game runs (monster-attacks class notes), a mortar's cooldown
  halved while enraged, the damage cap of a charging monster lifted while it is stunned, `immuneToDamageDefault`
  being the start state only.
- Difficulty (`difficulty` on each attack, pattern damage, mortar, explosion — hard ×2 / casual ×0.5) is read from the
  game's converter of each damage field (table below), not from the class notes. `Scaled`: the converter has the
  `UseHardModeSettings` / `UseCasualModeSettings` branch for that field inside `if (EnemyAuthoring)` and the object is
  an enemy. `Fixed`: no such branch for the field, or the object is not an enemy. `EnemyDoubled`: an enemy's
  Explosive — ×2 already in the normal-difficulty value and the difficulty multiplier on top. `Unknown`: a damage
  field that is not in the table, or it is not known whether the object is an enemy.

Difficulty evidence (decompiled code under the work session's `게임원본-상호작용/code/`; `Pug.ECS.Conversion/` unless
another folder is given). "branch" = `if (EnemyAuthoring) { if (UseHardModeSettings) ×2 else if (UseCasualModeSettings) ×0.5 }`.

| Record · field | Class | File:lines | Finding |
|---|---|---|---|
| attack `melee` damage | Scaled | `MeleeAttackStateConverter.cs:15-25` | branch on `meleeDamage` |
| attack `jump` damage | Scaled | `JumpAttackStateConverter.cs:13-23` | branch on `jumpDamage` |
| attack `range` damage | Scaled | `RangeAttackStateConverter.cs:14-24` | branch on `rangeDamage` |
| attack `charge` damage | Scaled | `ChargeAttackStateConverter.cs:16-26` | branch on `damage` (tile damage not in it) |
| attack `explode`, explosion row `explodeState` damage | Scaled | `ExplodeStateConverter.cs:16-26` | branch on `damage` (tile damage not in it) |
| attack `mortar`, mortar record damage | Scaled | `ShootMortarProjectileStateConverter.cs:15-25` | branch on `mortarDamage` |
| attack `damageObject`, pattern `damageObject.creatureDamage` | Scaled | `DamageWallStateConverter.cs:16-26` | branch on `meleeDamage` only (the tile `damage` is not in it) |
| attack `snake`, pattern `snake.damage` | Scaled | `SnakeMovementStateConverter.cs:13-23` | branch on `damage` |
| attack `bossJump`, pattern `slimeJump.damage` | Scaled | `SlimeBossJumpStateConverter.cs:13-23` | branch on `damage` |
| attack `beam` damage (no such attack in this data) | Scaled | `BeamAttackStateConverter.cs:13-23` | branch on the beam damage |
| pattern `explodeOnImpact.damage` | Scaled | `ExplodeOnImpactConverter.cs:13-23` | branch on `explodeDamage` |
| pattern `bossLarva.damage` | Scaled | `LarvaBossConverter.cs:14-24` | branch on `damage` |
| pattern `scarabBoss.chargeDamage` | Scaled | `ScarabBossConverter.cs:21-31` | branch on `chargeDamage` |
| pattern `giantCicada.armSlamDamage` | Scaled | `GiantCicadaBossConverter.cs:19-29` | branch on `armSlamDamage` |
| pattern `coreBoss.whirlwindProjectileDamage`, `coreBoss.homingTriangleProjectileDamage` | Scaled | `CoreBossConverter.cs:47-59` | both fields in the branch |
| pattern `hydra.damages.` `buriedAppear`, `beam`, `stalactiteMortar`, `shockwave`, `iceShardMortar`, `lavaMortar`, `nilipedeMortar` | Scaled | `HydraBossConverter.cs:46-68` | all seven fields in the branch |
| attack `ray`, pattern `ray.damage` | Fixed | `RayAttackState.Converters/RayAttackStateConverter.cs:9-17` | no EnemyAuthoring read, no difficulty branch (level formula, then a WeaponDamage override) |
| pattern `continuous.damage` | Fixed | `AttackContinuouslyConverter.cs:8-22` | no EnemyAuthoring read, no difficulty branch |
| attack `touch`, pattern `touch.damage` | Fixed | `TouchAttackConverter.cs:6-16` | the converter sets no damage (the summoner's value at run time), no branch |
| explosion row `explosion` | Fixed | `ExplosionConverter.cs:9-10` | copies `damage` as it is (and the row carries no damage) |
| explosion row `explosive` damage | EnemyDoubled (enemy) / Fixed | `ExplosiveConverter.cs:16-27` | enemy: `×2` (18), then hard `×2` (19-22) / casual `×0.5` (23-26); nothing for a non-enemy |
- A range attack's projectile (format 3, line `J` after the attack, 2026-11-13): from `monster-attacks.json`
  `projectiles` by the attack's projectile id and variation. The hit deals the attack's damage (the shooter's
  `rangeDamage` is put on the shot: `RangeAttackStateSystem.cs:383`, `EntityUtility.cs:2331-2345`). Speed in tiles/s =
  the projectile's `MovementSpeedAuthoring.speed` × the attack's `speedMultiplier` (`ProjectileMovementSystem.cs:580-588`,
  `ProjectileAspect.cs:339`, `EntityUtility.cs:2341-2344`); null with `projectileSpeedVaries` when it changes in flight
  (speed curve, ping-pong, zig-zag, or the shooter's `modifyBaseSpeedByTargetDistance`). Lifetime = `DestroyTimerAuthoring`
  seconds; hit radius = `ProjectileCD.damageRadius` (the server's sphere, `ProjectileSystem.cs:340, 461`); homing = the
  attack's `projectileFollowsTarget`. A projectile the extraction did not find gets no line (`hasProjectile` false).
- The payload ends with a line holding its line count; a cut or empty payload is a load error, not an empty table.
- The lookup is for what the character has in front of it; keeping unseen things out of the model input is the
  caller's job (see the header of `AIGameFacts.cs`).

Not carried yet (in the bundles, not in the data layer): teleport / vulnerable / shield
/ heal / hatch states and boss spawn timers of `몬스터-특수공격`, most of `몬스터-행동` beyond speed, chase, damage
cap and immunity flags, and the 농사-생물 / 아이템-사용 / 설치물-기지 bundles (they only feed the duplicate-key list and the input hash).
