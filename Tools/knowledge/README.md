# Game knowledge graph

Game facts as a graph (objects, recipes, stations, loot, spawns, effects, tiles), from the game's own data only.
Design and records: session 코어키퍼-AI-캐릭터, work/2026-11/2026-11-04-게임-지식그래프/.

- `node build.mjs [--dump <knowledge-dump.json>] [--build <steam buildid>]` builds `data/<steam buildid>/graph.json` from the install's Conf
  JSON, plus the mod's dump when there is one (`/ai kgdump`; file `AIPlayers/knowledge-dump.json`).
  `--build <id>` pins a cached `data/<id>` bundle when rebuilding offline against an older game build than the current Steam install.
  Without a dump only names, loot tables and spawns are in the graph.
- `node kg.mjs uses|how|station|find <name|id>`: developer view (everything).
  `--as <member> [--world <id>]`: only what that character has opened (its `known.json`, written by the mod).
- `node kg.mjs prefill --as <member>`: makes a known.json from the character's memory.json into
  `data/known/...` (same first-fill rule as the mod), for trying `--as` before the mod has written one.
- `rules.json` (in git): hand-written game rules (spawning, base safety, enemy paths, wall breaking), each with its
  level (게임 데이터·웹·사용자·추정) and sources. `build.mjs` puts them in the graph as `r:<id>` nodes with
  `rule_about` edges to the objects they name; rebuild after editing it. `node kg.mjs rule [words|id]` finds them;
  `how`/`uses` of an object show the rules about it. Rules are open to every character (`--as` too).
- Equipment (2026-11-09 장비지식-보강): `build.mjs` also reads the install's `CoreKeeper_Data/resources.assets`
  (`assets.mjs`, read only, cached as `data/<buildid>/assets.json`; `--assets` reads it again): the tooltip's effect
  texts and units (ConditionsTable + `Conditions/*` Korean/English), slot names (`ItemCategory/*`), set bonuses
  (SetBonusesTable), item descriptions. A dump with `conds`/`sets` (the extended `/ai kgdump`) takes precedence; the
  dump alone has the per-level effects (`eqLv`, upgrade), bag/pouch slots (`inv`), pet type and talents.
  Graph: `s:<slot>` (in_slot), `set:<id>` (set_piece item -> set, set_bonus set -> condition {n pieces, v, d}),
  `hatches_into` cracked egg -> pet (from the ObjectID names until the dump confirms), condition nodes with `ko`
  (`{0}` = value), `dec` (value/10), `noSign`, `hide`, `same`, `koOwn`.
  `node kg.mjs find '반지'|'근접 무기'|'반지 치명'|'세트'|'A, B'` lists with effects; `node test/gear.test.mjs` checks it.
- `data/` is not in git (game data).
- Creature `atk` from the dump (2026-11-13): besides `melee`, `touch`/`touchCd`, `jump`, `rangeProj`/`rangeCdMin`/`rangeCdMax`,
  a dump made after this change has `range` (the shooter's `RangeAttackStateCD.rangeDamage`: the projectile carries the
  shooter's damage, it has none of its own) and `charge` (object property `ChargeAttack/damage`, id -15637100 =
  CRC32/Animator.StringToHash of the name). The monster line shows them; an older dump keeps `원거리 탄 <탄>`. When the
  dump has no attack but the extraction's facts have a live attack, the line no longer says `공격력 모름` (the
  `공격(…)` lines below it carry the values).

Equipment follow-up (2026-11-10):

- `node extract-gear.mjs --source <게임원본-상호작용 folder> --out <gear.json>` reuses that pinned game-source
  extraction. It verifies the installed build, authoring bundle, DLLs and the used decompiled code against the source
  manifests. It extracts the pet level damage formula, weapon secondary/warmup/trail settings, exact cracked-egg
  on-use loot links and the damage-percent addition stage. It does not start or modify the game.
- `node build.mjs --dump <knowledge-dump.json> --gear <gear.json> --assets` imports it into the current build's data
  folder. Later builds reuse `data/<build>/gear.json`; other game builds reject it until re-extracted. `assets.mjs`
  reads all numeric PetInfosTable entries and per-pet multiplier overrides directly from resources.assets.
- Attacking pets show baseline damage for levels 1–10. A multi-hit pet shows per-hit damage as the tooltip does.
  Candidate talent values and raw weapon numeric configuration remain developer-only; the tooltip's secondary-use
  text is visible for an open weapon. Exact egg-to-pet links retain the existing both-open rule.
- `uses`/`how` accepts the common set name without `세트` (e.g. `팬더리움`); `find` keeps name-first behavior.
  Pouch tags use Korean labels. `game rule '피해 합산'` explains the additive percent stage, not a complete final-damage formula.
- `node test/gear-followup.test.mjs [--known <actual known.json>]` checks the new query paths and visibility. The
  optional actual-character check is read-only. Old and new game data live outside git; rebuild the receiving
  checkout's graph with both `--dump` and `--gear` after merging code.

Game facts (2026-11-10 정보추출 연결; design: session 코어키퍼-AI-캐릭터, work/2026-11/2026-11-10-정보추출/연결-설계.md):

- `node build.mjs --dump <knowledge-dump.json> --gear <gear.json> --assets --facts "<2026-11-10-정보추출 folder>;<2026-11-10-몬스터공격값 folder>"`
  reads the eight extraction bundles (monster attacks, special attacks, behaviour, tiles, farming, item use, base
  objects, damage rules; `facts-source.mjs`) and caches them as `data/<build>/facts/` (+ `manifest.json`). Later
  builds reuse the cache. `--facts` takes folders separated by `;` (or the flag repeated); a folder may be one
  bundle's folder or hold bundle folders. The extraction JSON is the source of every value: nothing is retyped.
- Build check: the bundles record only the hashes of their inputs. They must all name the same inputs, and either
  the pinned game-source folder (`--facts-source`, default the gear extraction's `sources.root`:
  `code-manifest.json` build = installed build, `raw-hash-after.json` objects.json = the bundles') or the dump
  (`data/<build>/dump.json` = the dump the bundles read) must tie them to this build; otherwise the build is
  refused, like a gear extraction of another build. Which check passed is in `graph.sources.facts.check`.
- Graph: an object's facts sit on `o:<ObjectID>` as `facts.<bundle key>` (attacks, special, behaviour, tile, farm,
  item, base, damage) with `factSrc` (the sourceKey, the same key as the action graph's source nodes). Only a single
  variation-0 entry becomes the node's own facts; other variations and every `duplicateKey` entry go under
  `variants` ({b, var, src, dup, facts}) and are never merged. `gaps` lists the extraction's unresolved reasons of
  the object ([bundle, variation, reason, class]); the full entries are in `graph.unresolved`
  (`facts/<bundle>: <reason> …`). A projectile node has `shotBy` (who shoots it).
- The rule for everything a character reads: a line that would be read wrongly is worse than no line.
- Rules: every bundle rule is `r:f-<bundle key>-<id>` (e.g. `r:f-damage-R03`), every effect kind with a unit read
  from code `r:f-effect-<name>`; condition units are on the `c:` nodes (`unit`, `meaning`). **An extracted rule is
  developer-only unless `facts-rules.mjs` opens it**: the user's decision (monsters never seen, drop tables and
  spawn places stay closed) weighs more than "rules are open to everyone". A rule opens when (1) it is on
  `OPEN_RULES` — a general rule that names no monster or boss and says nothing of spawning, chests, drops or a
  merchant's goods; (2) its character text is clean — no file path, remark about the extraction, monster name,
  chest, loot, drop or spawn word; (3) it can be read — Latin letters under 45% of the text and fewer than 10 code
  names (rules that are mostly code names wait for a plain-words rewrite). The character text (`pub`) is the
  extraction's own: nothing inside a formula is changed, only whole parentheses and sentences that are remarks
  about the extraction are left out (`pubCut`), the sentences of the notes that are conditions of the rule are
  kept, and the few edits are listed in `PUB_EDIT`. Why a listed rule stayed closed is in
  `sources.facts.count.closedByText`. The hand-written rules (`rules.json`) stay open to every character as
  before. `node kg.mjs rule` lists both.
- Lines (`facts-lines.mjs`): `uses` of any object, `how` of a monster and `station` (recipe conditions) add the
  facts in Korean through one table of groups and labelled keys per bundle, not per object. A monster line per
  attack (kind, damage, tell, length, hit time, cooldown, range, its projectile), then movement and chase in tiles
  per second, chase start distance, damage cap per hit; bosses add pattern damage and enrage/phase conditions.
  The developer view also lists the keys without a label as `원본 키`, the unresolved reasons and the sourceKey.
- What a character does not read inside an open object (`facts-lines.mjs` head comment): keys without a label;
  keys marked `dev` — drop tables, chests, spawning, every key the extraction read only as far as the converter
  (class-notes level C) and keys whose meaning depends on something not extracted; enum names without a Korean
  word (faction names never: they read as hostility, and the hostility table is not extracted); the name of
  another object that is not open to it (a monster: not seen); which boss a recipe condition needs unless that
  boss was seen. Flags that cancel each other are resolved first (a switched-off attack or aura is not told, a
  disabled chase has no chase values). The enemy mark is not told (it is a health/difficulty mark, not hostility),
  and the chase line of a creature without an attack (cattle, mounts, merchants) is developer-only.
- Who reads what: a monster (dump type Creature) opens to a character once it is in `known.json` `seenId`
  (user decision 2026-11-10: seen at least once), with the old hp/attack line; one never seen stays closed, also
  when its id is open another way. A projectile opens only with a shooter whose facts are open; its numbers are
  also told on the monster's attack line. Other objects follow the open rule (seen, held, or on a seen station's
  list). `--as`/`--known` applies to `rule` too.
- `node test/facts.test.mjs` checks it against the real graph and the cached bundles: the five example monsters,
  seen vs unseen, no merged duplicates, every open extracted rule's text, the wording fixed in review (old
  wording must not come back), and the leak check in full — a character's whole output (uses/how/station of every
  open object, every rule) must be the same on a graph with the unseen monsters' numbers removed.
  `Tools/core-tests/gates.sh` runs it as `kg-facts` (SKIPPED when the graph has no facts);
  `Tools/ai-bridge/test/memgraph.test.mjs` checks that the lines reach `recall game` answers (skipped with a note
  when the graph has no facts). Rebuild the receiving checkout's graph with `--facts` after merging: `data/` is
  not in git, and until then `--facts` exists only on this branch.
- Not connected: the 피해-계산 bundle's `skills` table, and the keys that have no label yet (developer view only).
  A developer's all-bundle lookup by sourceKey is the index beside the extraction (`index/facts.mjs`).

Answers about facilities and named things (2026-11-11; session 코어키퍼-AI-캐릭터 work/2026-11/2026-11-11-게임지식-답-수정.md):

- `station` of an open thing nothing is made at (game data: no recipe) no longer answers "not seen yet". A facility
  (`isFacility`: a placeable with crafting or inventory facts — repair station, upgrade station, chests, extractors)
  says so and gives its description/uses and how it is made; anything else is "no station" in one line. A station
  with recipes that was not seen keeps the old words. `how` of an open thing with no known way to get it adds the
  game's description under "(아는 얻는 법 없음)" (character view only).
- `rules.json` also has `links` (`uses_item`: a facility -> the item it works with; whoever has the facility open has
  the item open, `openView`/`widenView`) and `aliases` (words people use that are not the game's name: 수리대, 고철;
  `namesOf` — name lookup and `find` take them; an alias that is some object's game name is refused at build).
  The repair/salvage rules (`repair-scrap`, `salvage-scrap`) cite the decompiled code lines they were read from.
- `widenView(g, view, seen, named)`: `named` opens only the object itself (a thing a report names in the mod's wording
  or the host's words; a named station is not a seen station). The bridge uses it for the fact lines and for recall.
- `node test/answers.test.mjs` checks these on the real graph (`kg-answers` in gates.sh; the rule, link and alias
  blocks are skipped with a WARNING on a graph built before them). Rebuild: `node build.mjs` (reuses the dump, gear,
  assets and facts cached in `data/<build>/`); another data folder: `node build.mjs --data <its data folder>`.
