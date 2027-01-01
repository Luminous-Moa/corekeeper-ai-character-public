#!/usr/bin/env bash
# gates.sh — the offline gates of every refactor step (plan 2-계획.md C.0), one summary line each.
#   bash Tools/core-tests/gates.sh [--unity] [--tag <name>]
# --unity also runs the Unity batchmode compile (HeadlessSdk.CompileCheck, no install; ~2 min; Unity must not have
# this project open; it refuses, as a failed gate, while CoreKeeper.exe or Unity.exe runs). KG_DATA defaults to Tools/knowledge/data (made by Tools/knowledge/build.mjs; memgraph is
# skipped with a note when it is missing). Exit code = number of failed gates.
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.0.59f2/Editor/Unity.exe"
TAG="gates"; RUN_UNITY=0
while [ $# -gt 0 ]; do case "$1" in --unity) RUN_UNITY=1 ;; --tag) TAG="$2"; shift ;; esac; shift; done
export KG_DATA="${KG_DATA:-$ROOT/Tools/knowledge/data}"
FAIL=0
# the tests' temporary folders (Tools/test-tmp.mjs, Tools/travel-tests): the ones under <TEMP>/ck-test-tmp older than 48 hours are removed
TEST_TMP="$(cygpath -u "${TEMP:-/tmp}")/ck-test-tmp"
if [ -d "$TEST_TMP" ]; then find "$TEST_TMP" -mindepth 1 -maxdepth 1 -mmin +2880 -exec rm -rf {} + 2>/dev/null; fi
line() { printf '%-22s %s\n' "$1" "$2"; }
gate() { # name, ok-regex, command...
  local name="$1" re="$2"; shift 2
  local out; out="$("$@" 2>&1)"; local code=$?
  local last; last="$(printf '%s\n' "$out" | grep -E "$re" | tail -1)"
  if [ $code -eq 0 ] && [ -n "$last" ]; then line "$name" "OK   $last"; else
    line "$name" "FAIL (exit $code) $({ printf '%s\n' "$out" | grep -F '[FAIL]'; printf '%s\n' "$out" | grep -E 'FAIL|error|오류' | grep -vF -e '[FAIL]' -e '[OK]'; } | head -3 | tr '\n' ' ')"; FAIL=$((FAIL+1))
    # farmhoe (2026-11-14, farmstale-review.md L4: core-tests failed once inside the gates without telling which check):
    # a failed gate keeps its whole output in a file and shows its failing lines and its last lines
    local log="${TMPDIR:-${TEMP:-/tmp}}/${TAG}-${name}-$$.log"; printf '%s\n' "$out" > "$log" 2>/dev/null
    # 2026-11-17: the [FAIL] lines first (an [OK] line that says "error" filled the ten lines and cut the failing check's name)
    printf '%s\n' "$out" | grep -F '[FAIL]' | head -20 | sed 's/^/    | /'
    printf '%s\n' "$out" | grep -E 'FAILED|error|Unhandled|Exception' | grep -vF -e '[FAIL]' -e '[OK]' | head -10 | sed 's/^/    | /'
    printf '%s\n' "$out" | tail -5 | sed 's/^/    > /'
    echo "    whole output: $log"
  fi
}
gate compile-check '오류 0개|0 Error' dotnet build "$ROOT/Tools/compile-check" -c Release -nologo
gate game-facts 'GAME FACTS (CHECK OK|SKIPPED)' node "$ROOT/Tools/game-facts/build.mjs" --check   # 정보추출 자료 층: AIGameFactsData.cs = the extraction (skipped when the extraction is not on this machine)
gate game-facts-rules 'CHECKS OK' node "$ROOT/Tools/game-facts/model.test.mjs"   # the conversion rules of Tools/game-facts/model.mjs on a fixed input
gate boss-summons 'BOSS SUMMONS (CHECK OK|SKIPPED)' node "$ROOT/Tools/knowledge/extract-boss-summons.mjs" --check   # decompiled boss summons and runtime projectile swaps match boss-summons.json
gate gear-words 'GEAR WORDS (CHECK OK|SKIPPED)' node "$ROOT/Tools/knowledge/gear-words.mjs" --kg "$KG_DATA" --check   # unusedfix-8b: AIGearKgData.cs = the knowledge graph's gear words (skipped without the graph)
gate gear-words-test 'CHECKS OK' node "$ROOT/Tools/knowledge/test/gear-words.test.mjs"   # unusedfix-8b: gear-words.mjs on a fixture graph, the strings the mod's formatter gives too (UF8B)
if [ ! -f "$KG_DATA/current.txt" ]; then line gear-words "WARNING: SKIPPED — no KG data at $KG_DATA, so AIGearKgData.cs was NOT compared with the graph (run node Tools/knowledge/gear-words.mjs --check where the graph is, or set KG_DATA)"; fi   # code-review-8b 하-2
FAIL0=$FAIL; gate core-tests 'ALL CHECKS OK' dotnet run -c Release --project "$ROOT/Tools/core-tests"
# 기억 SQLite B0a: that run built the project; the node tests that run its DLL (memdb-reader, memdb-catalog) do not build it
# again (Tools/ai-bridge/test/core-build.mjs). Only when it passed: a failed build leaves them to build (and fail) on their own
if [ $FAIL -eq $FAIL0 ]; then export CORE_TESTS_BUILT=1; fi
gate execution-tests 'EXECUTION CHECKS OK' powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$ROOT/Tools/execution-tests/run.ps1")"   # the production execution path (goal, Apply, planner members) extracted verbatim, on the whole Core and the boundaries of Tools/execution-tests
gate candidate-progress 'CANDIDATE PROGRESS CHECKS OK' powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$ROOT/Tools/travel-tests/candidate-progress/run.ps1")" -SkipExecutionChecks   # the production exploration/ore candidate initializers and HasProgress, on the execution-tests project (generated, not run again)
gate life-craft-tests 'LIFE CRAFT CHECKS OK' powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "\$ErrorActionPreference='Stop'; & '$(cygpath -w "$ROOT/Tools/life-craft-tests/ExtractLifeBinding.ps1")'; dotnet run -c Release --project '$(cygpath -w "$ROOT/Tools/life-craft-tests")'; exit \$LASTEXITCODE"   # the production AICraft/CraftSkill/AILife (extracted to .generated) and AIBrain.Prep, on the Core and Tools/life-craft-tests boundaries
gate action-input 'PASS [0-9]+ actual production input/capability checks' node "$ROOT/Tools/action-input-tests/run.mjs"   # gates-out (2026-11-30): production AIHandCapabilities: range, hand tools and mining by target
gate path-preparation 'ALL SCHEDULER CHECKS OK' dotnet run -c Release --project "$ROOT/Tools/path-preparation-tests"   # gates-out: the production AIBrain.Preparation.cs scheduler across frames and the AIFrameProf sections
gate life-cook 'Life cooking production adapter: [0-9]+ passed, 0 failed' dotnet run -c Release --project "$ROOT/Tools/life-cook-tests"   # gates-out: the whole production AICook.cs (LifeEntries, ExactCandidate, Stale, CookSkill) on Tools/life-cook-tests/Boundary.cs
gate life-smelt 'ALL [0-9]+ CHECKS OK' dotnet run -c Release --project "$ROOT/Tools/life-smelt-tests"
gate gather 'PASS [0-9]+ production gathering sequence checks' dotnet run -c Release --project "$ROOT/Tools/gather-tests"   # gates-out: the whole production AIGathering.cs (immutable selection, approach / action / recovery, ceilings, RootFastGroup) on Tools/gather-tests/Stubs.cs (native/ is not here)
gate info 'INFO CHECKS OK' dotnet run -c Release --project "$ROOT/Tools/info-tests"   # gates-out: the 2026-11-07 "no arbitrary limits" checks on the Core AIChatLog / ExpReport / AIFightLog
gate report-capture 'REPORT CAPTURE CHECKS OK' dotnet run -c Release --project "$ROOT/Tools/report-capture-tests"   # offline execution checks for AISmelt.Facts, AICook.Facts, and AIReportWorld.Facts against the Unity-free Core
gate merge-search 'MERGE SEARCH CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" check --n 300   # mergesearch: the real AITunnel plans, separate searches vs one continued expansion, line by line
gate merge-search-slice 'SLICE CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" slice --n 300   # 모드성능 S2 (2026-11-23): a route measured ahead (AheadPlan) is PlanC's whole search: single searches whole in order = in steps of 32 reversed; shared-tree queries whole = in steps (same order)
gate merge-search-window 'WINDOW CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" window --n 120   # 모드성능 S4 (2026-11-24): the decision window (R 40) against the old unbounded searches on the real AITunnel — near targets the same (exact while the old route costs < R), far targets a first leg whose gate is the best edge tile, ≤ 81² tiles read
gate merge-search-home 'HOME CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" home --n 300   # 모드성능 S3 (2026-11-24): the home distance map on AIHomeCost against the real walk-only AITunnel.Plan (cost readings tile by tile, legs, views, repairs)
gate merge-search-farleg 'FARLEG CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" farleg --n 400   # farleg: the far legs on fogged caves — a front gate by its rule (closer by the straight line, its drift, in the window, FarNote), an inside target's leg (D5), no front gate: the old edge gate's leg (OldLeg) against every edge tile planned on its own
gate merge-search-crossfill 'CROSSFILL CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" crossfill --n 20   # crossfill: the fill tiles on the real plans, the far-leg facts, the retreats past water (a pocket's edge leg against every edge tile planned on its own)
gate merge-search-frontier 'FRONTIER CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" frontier   # frontier: real FrontierJob grid checks (open boundary, behind-wall invariance, host-door detours, partitions, wall thickness, tier-2 fallback, strictEdge)
gate exp-sim 'ALL CHECKS OK' dotnet run -c Release --project "$ROOT/Tools/exp-sim"
gate recall-loop 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/recall-loop.test.mjs"
gate recall-progress 'RECALL PROGRESS CHECKS OK' node "$ROOT/Tools/ai-bridge/test/recall-progress.test.mjs"
gate lasting 'LASTING CHECKS OK' node "$ROOT/Tools/ai-bridge/test/lasting.test.mjs"   # what lasts past a join (lasting.mjs): the answer's fields, the rules of standing / direction / project, the block, the file, reportTurn's block place, lastJoinHint's skipWords
gate role-check 'ROLE CHECK CHECKS OK' node "$ROOT/Tools/ai-bridge/test/role-check.test.mjs"   # the role check (role-check.mjs): the checker's texts and verdicts, the re-ask, one decision's run (가능 / 일부 · 불가능 asked again / no time / a failing checker), lasting.mjs's fresh · mark · the block's tag
gate fail-recheck 'FAIL-RECHECK CHECKS OK' node "$ROOT/Tools/ai-bridge/test/fail-recheck.test.mjs"   # 지난 실패 다시 묻기 (fail-recheck.mjs): a recorded farm case with its act records, the same work, the place, stale (a)(b)(c), the chain, already in the prompt, the act rows and line, one decision's run
gate memstore 'MEMSTORE CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memstore.test.mjs"
gate memrules 'MEMRULES CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memrules.test.mjs"   # 기억 SQLite B2: the rule table shared with core-tests MDB-S4-1 (MemIndex.add = Core/AIMemRules), biome-ko.json = BIOME_KO
gate exitclass 'EXITCLASS CHECKS OK' node "$ROOT/Tools/ai-bridge/test/exitclass.test.mjs"   # 기억 SQLite B3 W8: the exit class table shared with core-tests MDB-P5 (the bridge's BLOCKED_RE / DEAD_RE = Core/AIMemRules.ExitClass)
gate replay-heard 'REPLAY HEARD CHECKS OK' node "$ROOT/Tools/ai-bridge/test/replay-heard.test.mjs"   # 기억 SQLite 묶음④ 검수 중요-1: the C# replay's audience = the lines heardRow shows (the shared table heard-present-table.json with core-tests MDB-SN7; a made-up world with /ai off)
# 기억 SQLite B7·B8·B9·B10 (design-v3 5.1): E1 FileStore = DbStore on a made-up world replayed into a database (store contract + query
# bytes, LINKS off); E2 the same on a copy of AIPlayers (MEMDB_REAL, every world; MEMDB_REAL_QUERIES the logged queries); E5 the
# read switch memSqlRead in the decision (off / shadow / on, the checks and fallbacks, memdb_note, bridge.mjs's mark files)
if [ -f "$KG_DATA/current.txt" ]; then gate memdb-equal 'MEMDB EQUAL CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memdb-equal.test.mjs"; else line memdb-equal "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate memdb-fast 'MEMDB FAST CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memdb-fast.test.mjs"; else line memdb-fast "SKIPPED (no KG data at $KG_DATA)"; fi   # 기억DB 빠르게 (2026-11-26): the reads that read only what is new = the reads of b0846289 (test/fixtures/dbfast), read for read, on a made-up world grown batch by batch
if [ -n "$MEMDB_REAL" ] && [ -f "$KG_DATA/current.txt" ]; then gate memdb-real 'MEMDB EQUAL CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memdb-equal.test.mjs" --e2; else line memdb-real "SKIPPED (MEMDB_REAL not set: a copy of AIPlayers, every world replayed and compared; or no KG data)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate memtime 'MEMTIME CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memtime.test.mjs"; else line memtime "SKIPPED (no KG data at $KG_DATA)"; fi   # 기억 SQLite B12: memTime off = the bytes of before, the time forms, t, the t sentence (E6)
if [ -f "$KG_DATA/current.txt" ]; then gate goalkey 'GOALKEY CHECKS OK' node "$ROOT/Tools/ai-bridge/test/goalkey.test.mjs"; else line goalkey "SKIPPED (no KG data at $KG_DATA)"; fi   # 기억고침묶음 6: a goal key with nothing under it read as the key it plainly meant (the nine (a) of 2026-11-25-goal질의-0개-원인 1.4), GOAL_VERBS = Core/AIGoalKinds.cs
if [ -f "$KG_DATA/current.txt" ]; then gate memsql-read 'MEMSQL READ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memsql-read.test.mjs"; else line memsql-read "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate memdb-hold 'MEMDB HOLD CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memdb-hold.test.mjs"; else line memdb-hold "SKIPPED (no KG data at $KG_DATA)"; fi   # B13 fix: a 6.5 min /ai hold by the live W9 path — the heard lines = the files', H6 only at the hold's edges
gate nonspeech-observe 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/nonspeech-observe.test.mjs"   # 비발화 근거 관측 (observe only; its own fake graph): the switch, the SQLite reader beside the files unless AIPlayers/memsql.off (memsql 기본 켬, review-chatinc-2 사소-2)
if [ -f "$KG_DATA/current.txt" ]; then gate nsobs-wiring 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/nsobs-wiring.test.mjs"; else line nsobs-wiring "SKIPPED (no KG data at $KG_DATA)"; fi   # the observer in bridge.mjs: frozen inputs, the log line, the SQLite reader unless memsql.off, no node:sqlite warning with it (review-chatinc-2 사소-2)
gate nsobs-agg 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/nsobs-agg.test.mjs"   # gates-out (2026-11-30): nsobs-agg.mjs's tables on made-up observe lines and Player.log copies
gate nsobs-perf 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/nsobs-perf.test.mjs"   # gates-out: the observer within its 50 ms budget on a 300000-event record (~70 MB in a temp folder, removed)
if [ -f "$KG_DATA/current.txt" ]; then gate nsobsjoin-wiring 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/nsobsjoin-wiring.test.mjs"; else line nsobsjoin-wiring "SKIPPED (no KG data at $KG_DATA)"; fi   # gates-out: the observer and lastjoin.mjs together through the real bridge with a fake CLI (port 8397)
if [ -n "$MEMDB_M2" ]; then gate memrules-migrate 'MEMRULES MIGRATE CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memrules-migrate.mjs" --db "$MEMDB_M2"; else line memrules-migrate "SKIPPED (MEMDB_M2 not set: a copy of a real schema-3 memory.sqlite, migrated and compared with MemIndex.add)"; fi
gate bridge-wiring 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/bridge-wiring.test.mjs"
if [ -f "$KG_DATA/current.txt" ]; then gate strategy 'STRATEGY: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/strategy.test.mjs"; else line strategy "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate surface-multiturn '# pass [1-9][0-9]*' node --test --test-reporter=tap "$ROOT/Tools/ai-bridge/test/surface-multiturn.test.mjs"; else line surface-multiturn "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate strategy-watch '# pass [1-9][0-9]*' node --test --test-reporter=tap "$ROOT/Tools/ai-bridge/test/strategy-watch.test.mjs"; else line strategy-watch "SKIPPED (no KG data at $KG_DATA)"; fi
gate explore-dir 'EXPLORE DIR: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/explore-dir.test.mjs"
gate boss-tactic 'BOSS TACTIC: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/boss-tactic.test.mjs"
gate move-tactic 'MOVE TACTIC: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/move-tactic.test.mjs"
gate precision-tactic 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/precision-tactic.test.mjs"
gate llm-run 'LLM RUN: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/llm-run.test.mjs"
gate llm-secrets 'LLM SECRETS: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/llm-secrets.test.mjs"
gate llm-api 'LLM API: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/llm-api.test.mjs"
gate llm-cli 'LLM CLI: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/llm-cli.test.mjs"
gate llm-table 'LLM TABLE: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/llm-table.test.mjs"
gate llm-index 'LLM INDEX: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/llm-index.test.mjs"
gate release-pack 'RELEASE PACK: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/release/test/pack.test.mjs"
gate setup-main 'SETUP: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge-setup/test/setup.test.mjs"
gate setup-config 'SETUP CONFIG: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge-setup/test/config.test.mjs"
gate setup-init 'SETUP INIT: ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge-setup/test/init.test.mjs"
if [ -f "$KG_DATA/current.txt" ]; then gate lasting-wiring 'LASTING WIRING CHECKS OK' node "$ROOT/Tools/ai-bridge/test/lasting-wiring.test.mjs"; else line lasting-wiring "SKIPPED (no KG data at $KG_DATA)"; fi   # lasting.mjs in bridge.mjs with a fake CLI: the block, the fields kept in lasting.json and not sent to the mod, the same after a restart and a join's end, the switch
if [ -f "$KG_DATA/current.txt" ]; then gate role-check-wiring 'ROLE CHECK WIRING CHECKS OK' node "$ROOT/Tools/ai-bridge/test/role-check-wiring.test.mjs"; else line role-check-wiring "SKIPPED (no KG data at $KG_DATA)"; fi   # role-check.mjs in bridge.mjs with a fake CLI and a fake checker: 가능 as it is, 불가능 asked again in the same decision, the check kept on a role, a failing checker, the mark file
if [ -f "$KG_DATA/current.txt" ]; then gate fail-recheck-wiring 'FAIL RECHECK WIRING CHECKS OK' node "$ROOT/Tools/ai-bridge/test/fail-recheck-wiring.test.mjs"; else line fail-recheck-wiring "SKIPPED (no KG data at $KG_DATA)"; fi   # fail-recheck.mjs in bridge.mjs: asked once more before the role check, the role turn with the facts only, the mark file, members
if [ -f "$KG_DATA/current.txt" ]; then gate lastjoin 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/lastjoin.test.mjs"; else line lastjoin "SKIPPED (no KG data at $KG_DATA)"; fi   # 접속 끝 지시 처리 (lastjoin.mjs): the hint rules, the index's switch, off = the base commit's bytes
gate bridge-judge 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/judge.test.mjs"   # 기지범위LLM S3: POST /v1/judge with a fake CLI (shape, busy per world, time limit, bad / late answers)
if [ -f "$KG_DATA/current.txt" ]; then gate farm-plan '# pass [1-9][0-9]*' node --test --test-reporter=tap "$ROOT/Tools/ai-bridge/test/farm-plan.test.mjs"; else line farm-plan "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate hub '# pass [1-9][0-9]*' node --test --test-reporter=tap "$ROOT/Tools/ai-bridge/test/hub.test.mjs"; else line hub "SKIPPED (no KG data at $KG_DATA)"; fi
gate judge-run 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/judge-run.test.mjs"   # 기지범위LLM S3: judge-run.mjs end to end with a fake CLI, the C# score, the JS/C# answer reading parity
gate front-default 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/front-default.test.mjs"   # the memory front on by default (2026-11-17), the off paths
gate memdb-reader 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memdb.test.mjs"   # 기억 통합 SQLite A: the bridge read-only reader (node:sqlite) while the C# writer (core-tests --memdb-stream) writes in WAL; e2e restart; R3
gate memdb-catalog 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memdb-catalog.test.mjs"   # 기억 통합 SQLite C: the catalog imported by the C# writer (core-tests --memdb-catalog, held in its transaction), the member-scoped query (recipe -> materials -> own chests, R3), no closed knowledge shown, not ready
if [ -f "$KG_DATA/current.txt" ]; then gate memgraph 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memgraph.test.mjs"; else line memgraph "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate mem-front 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/front.test.mjs"; else line mem-front "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate front-recall 'FRONT RECALL CHECKS OK' node "$ROOT/Tools/ai-bridge/test/front-recall.test.mjs"; else line front-recall "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate recent-game 'recent-game OK' node "$ROOT/Tools/ai-bridge/test/recent-game.test.mjs"; else line recent-game "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ] && [ -f "$KG_DATA/$(cat "$KG_DATA/current.txt")/facts/manifest.json" ]; then gate departure 'OK departure:' node "$ROOT/Tools/ai-bridge/test/departure.test.mjs"; else line departure "SKIPPED (no game facts in the KG data at $KG_DATA: build.mjs --facts)"; fi
if [ -f "$KG_DATA/current.txt" ] && [ -f "$KG_DATA/$(cat "$KG_DATA/current.txt")/facts/manifest.json" ]; then gate kg-facts 'FACTS CHECKS OK' node "$ROOT/Tools/knowledge/test/facts.test.mjs"; else line kg-facts "SKIPPED (no game facts in the KG data at $KG_DATA: build.mjs --facts)"; fi
gate prompt-select 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select.test.mjs"   # prompt selection (the game-graph part is skipped inside when there is no KG data)
gate prompt-select-review 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select-review.test.mjs"   # the cases of the 2026-11-10 review (fact lines, switches, off = the base commit's bytes)
gate prompt-select-stock 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select-basestock.test.mjs"   # 보고 사실 층 상자 재료: the condition search reads the chests from body.stock (the know scope), never the report's text
gate prompt-select-base-chests 'SELECT-BASE-CHESTS CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select-base-chests.test.mjs"   # 상자보고 후반 최적화: 기지 상자 LOD 0/1 · 용도별 접기 · 지목 상자 병기 · 방금 본 상자 보호
gate prompt-select-cook 'SELECT-COOK CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select-cook.test.mjs"   # 요리 재료 LOD 0/1 · 상자/전초기지 수량 · 한글 요리 효과 · 14종 상한
gate stock-bridge 'STOCK CHECKS OK' node "$ROOT/Tools/ai-bridge/test/stock.test.mjs"   # 보고 사실 층 상자 재료 S9: stock.mjs — the judge table shared with core-tests STK-4, body.stock as sent, no stock → 조회하지 않음
gate sidefacts 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/sidefacts.test.mjs"   # 프롬프트 구조 단계 2 S2c0: the side-value rule (sidefacts.mjs readSide: version, missing → unknown + warning), readStock on it = as before
if [ -f "$KG_DATA/current.txt" ]; then gate item-names 'ITEM NAMES CHECKS OK' node "$ROOT/Tools/ai-bridge/test/item-names.test.mjs"; else line item-names "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate assemble 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/assemble.test.mjs"; else line assemble "SKIPPED (no KG data at $KG_DATA)"; fi   # 프롬프트 구조 단계 2 S2c0: the one assembly (assemble.mjs) = plan.mjs's before it, byte for byte; a throwing selection's fallback; rebuild.mjs goes through it
if [ -f "$KG_DATA/current.txt" ]; then gate goalfacts 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/goalfacts.test.mjs"; else line goalfacts "SKIPPED (no KG data at $KG_DATA)"; fi   # 프롬프트 구조 단계 2 S2c: body.goal_facts (goalfacts.mjs: version, missing → unknown + warning); the fact lines' seeds from the values
if [ -f "$KG_DATA/current.txt" ]; then gate gearfacts 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/gearfacts.test.mjs"; else line gearfacts "SKIPPED (no KG data at $KG_DATA)"; fi   # body.gear_facts (gearfacts.mjs v1, R2/R7/R13/R14/R21/R24, b.do.maintain + hints)
if [ -f "$KG_DATA/current.txt" ]; then gate gear-calc 'ALL [0-9]+ GEAR-CALC CHECKS OK' node "$ROOT/Tools/ai-bridge/test/gear-calc.test.mjs"; else line gear-calc "SKIPPED (no KG data at $KG_DATA)"; fi   # the deep thought's gear calculator: gear-reckon.mjs on the table shared with core-tests GearReckonTests, gear-calc.mjs's rows against every combination
gate vitalsfacts 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/vitalsfacts.test.mjs"   # body.vitals_facts v1 (vitalsfacts.mjs, R6/R16/R18/R19/R21/R25/R26, no-fallback + safety chunks)
gate eventsfacts 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/eventsfacts.test.mjs"   # body.events_facts v1 (eventsfacts.mjs, R15/R28/R29/W1 chat, no-fallback)
if [ -f "$KG_DATA/current.txt" ]; then
  gate worldfacts 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/worldfacts.test.mjs" --require-kg
else
  gate worldfacts 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/worldfacts.test.mjs"
  line worldfacts "WARNING: SKIPPED (WF11-WF14 need KG data)"
fi   # body.world_facts v3 (worldfacts.mjs: smelt, cook, hunger, farm, experience.recent)
gate sidefacts-roundtrip 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/sidefacts-roundtrip.test.mjs"   # C# BridgeJson -> JS bridge readers round-trip for goal, gear, stock, vitals, world
if [ -f "$KG_DATA/current.txt" ]; then gate sidefacts-boundary 'ALL [1-9][0-9]* CHECKS OK' node "$ROOT/Tools/ai-bridge/test/sidefacts-boundary.test.mjs"; else line sidefacts-boundary "SKIPPED (no KG data at $KG_DATA)"; fi   # single-validation side-fact boundary across plan, select, front
if [ -f "$KG_DATA/current.txt" ]; then gate select-replay 'ALL [1-9][0-9]* CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select-replay.test.mjs"; else line select-replay "SKIPPED (no KG data at $KG_DATA)"; fi   # select-replay timestamp priority and side-fact replay parity
gate firstpick-bridge 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/firstpick.test.mjs"   # 첫채집 (2026-11-27): the host-kept rare finds split (= core-tests FP1), rare_find / find_alert in the situation and the brief (facts only)
gate lowhp-bridge 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/lowhp.test.mjs"   # 늦은감지·낮은체력 (2026-11-28): low_hp in the situation and the brief (facts and choices only)
gate smelt-overlap 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/smelt-overlap.test.mjs"   # gates-out (2026-11-30): the bridge side of the smelt overlap call (pure functions)
gate gather-limit 'PASS [0-9]+ explicit ceiling owner protocol cases' node "$ROOT/Tools/ai-bridge/test/gather-limit.test.mjs"   # gates-out: the max_count wire contract in protocol.mjs (= core-tests GATHER-LIMIT)
if [ ! -f "$KG_DATA/current.txt" ]; then line prompt-select-facts "WARNING: SKIPPED — no KG data at $KG_DATA, so the three gates above passed WITHOUT their fact-line blocks (set KG_DATA to run them)"; fi
gate game-open 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/game-open.test.mjs"   # what a report opens of the game knowledge, the lines of what the host named (WARNING inside when the graph has no repair rules)
if [ -f "$KG_DATA/current.txt" ]; then gate kg-answers 'ANSWER CHECKS OK' node "$ROOT/Tools/knowledge/test/answers.test.mjs"; else line kg-answers "SKIPPED (no KG data at $KG_DATA)"; fi   # facilities without recipes, the description under 'nothing known', repair rules and aliases
gate kg-names-extra '# pass [1-9][0-9]*' node --test --test-reporter=tap "$ROOT/Tools/knowledge/test/names-extra.test.mjs"
if [ -f "$KG_DATA/current.txt" ]; then gate kg-words 'WORD CHECKS OK' node "$ROOT/Tools/knowledge/test/words.test.mjs"; else line kg-words "SKIPPED (no KG data at $KG_DATA)"; fi   # 2026-11-12: game names the dump left empty, full set of one material, healing, spacing, cooked dishes
if [ -f "$KG_DATA/current.txt" ]; then gate kg-gear 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/knowledge/test/gear.test.mjs"; else line kg-gear "SKIPPED (no KG data at $KG_DATA)"; fi   # gates-out (2026-11-30): equipment knowledge — effect texts, slots, sets, the comparison search, the visibility rule
if [ -f "$KG_DATA/current.txt" ]; then gate kg-gear-followup 'ALL [0-9]+ FOLLOWUP CHECKS OK' node "$ROOT/Tools/knowledge/test/gear-followup.test.mjs"; else line kg-gear-followup "SKIPPED (no KG data at $KG_DATA)"; fi   # gates-out: pets, eggs, weapon secondaries on the real graph, closed things stay hidden
run_prompt_compare_tests() {
  local out; out="$(node --test --test-reporter=tap "$@" 2>&1)"; local rc=$?
  printf '%s\n' "$out"
  local pass fail
  pass="$(printf '%s\n' "$out" | sed -n 's/^# pass //p' | tail -1)"
  fail="$(printf '%s\n' "$out" | sed -n 's/^# fail //p' | tail -1)"
  echo "PROMPT COMPARE TESTS pass=${pass:-0} fail=${fail:-1}"
  return $rc
}
gate render-writes 'RENDER WRITES OK' node "$ROOT/Tools/prompt-compare/cli.mjs" render-writes --dir "$ROOT" --root AIPlanReport.Render --root AIPlanner.GoalFactsGather --root AIMaintenance.GearFactsGather --root AIBase.StockFactsGather --root AIPlanner.PlanShortGather --root AIVitals.VitalsFactsGather --root AIReportWorldGather.WorldFactsGather --root AIPlanner.EventsFactsGather --root AIReportObsGather.ObsFactsGather   # state writes and open calls on tainted state across all 9 roots, enforced against concrete entries in render-writes-allow.json
if [ -f "$KG_DATA/current.txt" ]; then
  gate prompt-compare 'PROMPT COMPARE TESTS pass=[1-9][0-9]* fail=0' run_prompt_compare_tests "$ROOT"/Tools/prompt-compare/test/*.test.mjs
else
  PC_NON_KG=()
  for f in "$ROOT"/Tools/prompt-compare/test/*.test.mjs; do
    case "$(basename "$f")" in blind.test.mjs|rebuild.test.mjs|rebuild-9b2.test.mjs) continue ;; esac
    PC_NON_KG+=("$f")
  done
  gate prompt-compare 'PROMPT COMPARE TESTS pass=[1-9][0-9]* fail=0' run_prompt_compare_tests "${PC_NON_KG[@]}"
  line prompt-compare "WARNING: SKIPPED (blind.test.mjs, rebuild.test.mjs, rebuild-9b2.test.mjs need KG data)"
fi
gate protocol 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/protocol.test.mjs"
gate fake-bridge 'SELFTEST OK' node "$ROOT/Tools/ai-bridge/test/fake-bridge.mjs" selftest
gate logshape 'SELFTEST OK' node "$ROOT/Tools/core-tests/logshape.mjs" selftest
gate route-scan 'SELFTEST OK' node "$ROOT/Tools/gather-route-scan.mjs" selftest   # 채집 동선: the counts of walks back / targets given up read from a Player.log
gate cs-tally 'SELFTEST OK' node "$ROOT/Tools/combat-script-tally.mjs" selftest   # 전투 스크립트 2c-p (design-2c 11.3): the count lines every combat run reports apart (downBy=, health leaves, fleerest, holds / retakes)
gate move-metrics 'SELFTEST OK' node "$ROOT/Tools/move-metrics.mjs" selftest   # 이동탐험 실기: the measures of one run (new cells, box, walk, picks, check-list counts) read from a Player.log and its scene file
gate perfcut 'PERFCUT SELFTEST OK' node "$ROOT/Tools/frame-hitch/perfcut.mjs" selftest   # 모드성능 S0 (2026-11-23): the numbers each stage is compared on (PREP by 5 min, foreground frames, BUDGET, HITCH owners, PREP-MISS / PLAN-SYNC sites, COMBAT-REACT)
if [ -f "$ROOT/Tools/core-tests/movecheck.mjs" ]; then gate movecheck 'SELFTEST OK' node "$ROOT/Tools/core-tests/movecheck.mjs" selftest; fi
if [ -x "/c/Program Files/Unity/Hub/Editor/6000.0.59f2/Editor/Data/MonoBleedingEdge/bin/mono.exe" ]; then gate monocheck 'MONOCHECK OK' bash "$ROOT/Tools/core-tests/monocheck/monocheck.sh"; else line monocheck "SKIPPED (no Unity Mono)"; fi   # S0 code review M1: Core checks on the game's runtime
if [ -f "/c/Program Files/Unity/Hub/Editor/6000.0.59f2/Editor/Data/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" ]; then gate mono64-memdb 'MONO64 MEMDB OK' bash "$ROOT/Tools/core-tests/monocheck/mono64check.sh"; else line mono64-memdb "SKIPPED (no embedded Unity Mono)"; fi   # 기억 통합 SQLite A: the memory database on the 64-bit embedded Mono (the game's bitness)
# 칸 읽기 빠른 길 3 (tileread-review.md 지적 6): the bench also needs the game's Managed folder (Unity.Mathematics.dll); without it SKIPPED, not FAIL
GAME_MANAGED_DIR="${GAME_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Core Keeper/CoreKeeper_Data/Managed}"
if [ ! -x "/c/Program Files/Unity/Hub/Editor/6000.0.59f2/Editor/Data/MonoBleedingEdge/bin/mono.exe" ]; then line tileread "SKIPPED (no Unity Mono)"
elif [ ! -f "$GAME_MANAGED_DIR/Unity.Mathematics.dll" ]; then line tileread "SKIPPED (no game Managed at $GAME_MANAGED_DIR)"
else gate tileread 'TILEREAD CHECKS OK' bash "$ROOT/Tools/core-tests/monocheck/tileread.sh" --no-timing; fi   # 칸 읽기 빠른 길: the real AITileReader on a synthetic sub map world against the original algorithm
if [ $RUN_UNITY -eq 1 ] && tasklist 2>/dev/null | grep -qiE '^(CoreKeeper|Unity)\.exe'; then
  # the game or a Unity editor is running (another conversation's live run may be on): never compile then
  line unity-compile "FAIL not run: CoreKeeper.exe or Unity.exe is running (rerun when both are closed)"; FAIL=$((FAIL+1))
elif [ $RUN_UNITY -eq 1 ]; then
  mkdir -p "$ROOT/Logs"; LOG="$ROOT/Logs/compile-$TAG.log"
  "$UNITY" -batchmode -quit -projectPath "$(cygpath -w "$ROOT")" -executeMethod HeadlessSdk.CompileCheck -logFile "$(cygpath -w "$LOG")" >/dev/null 2>&1; code=$?
  n=$(grep -c "error CS" "$LOG" 2>/dev/null); ok=$(grep -c "CompileCheck: ok" "$LOG" 2>/dev/null)
  if [ $code -eq 0 ] && [ "$n" = "0" ] && [ "$ok" != "0" ]; then line unity-compile "OK   exit 0, error CS 0 ($LOG)"; else line unity-compile "FAIL exit $code, error CS $n ($LOG)"; FAIL=$((FAIL+1)); fi
fi
echo "failed gates: $FAIL"
exit $FAIL
