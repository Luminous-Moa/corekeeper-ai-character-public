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
gate gear-words 'GEAR WORDS (CHECK OK|SKIPPED)' node "$ROOT/Tools/knowledge/gear-words.mjs" --kg "$KG_DATA" --check   # unusedfix-8b: AIGearKgData.cs = the knowledge graph's gear words (skipped without the graph)
gate gear-words-test 'CHECKS OK' node "$ROOT/Tools/knowledge/test/gear-words.test.mjs"   # unusedfix-8b: gear-words.mjs on a fixture graph, the strings the mod's formatter gives too (UF8B)
if [ ! -f "$KG_DATA/current.txt" ]; then line gear-words "WARNING: SKIPPED — no KG data at $KG_DATA, so AIGearKgData.cs was NOT compared with the graph (run node Tools/knowledge/gear-words.mjs --check where the graph is, or set KG_DATA)"; fi   # code-review-8b 하-2
FAIL0=$FAIL; gate core-tests 'ALL CHECKS OK' dotnet run -c Release --project "$ROOT/Tools/core-tests"
# 기억 SQLite B0a: that run built the project; the node tests that run its DLL (memdb-reader, memdb-catalog) do not build it
# again (Tools/ai-bridge/test/core-build.mjs). Only when it passed: a failed build leaves them to build (and fail) on their own
if [ $FAIL -eq $FAIL0 ]; then export CORE_TESTS_BUILT=1; fi
gate merge-search 'MERGE SEARCH CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" check --n 300   # mergesearch: the real AITunnel plans, separate searches vs one continued expansion, line by line
gate merge-search-slice 'SLICE CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" slice --n 300   # 모드성능 S2 (2026-11-23): a route measured ahead (AheadPlan) is PlanC's whole search: single searches whole in order = in steps of 32 reversed; shared-tree queries whole = in steps (same order)
gate merge-search-window 'WINDOW CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" window --n 120   # 모드성능 S4 (2026-11-24): the decision window (R 40) against the old unbounded searches on the real AITunnel — near targets the same (exact while the old route costs < R), far targets a first leg whose gate is the best edge tile, ≤ 81² tiles read
gate merge-search-home 'HOME CHECKS OK' bash "$ROOT/Tools/merge-search-tests/run.sh" home --n 300   # 모드성능 S3 (2026-11-24): the home distance map on AIHomeCost against the real walk-only AITunnel.Plan (cost readings tile by tile, legs, views, repairs)
gate exp-sim 'ALL CHECKS OK' dotnet run -c Release --project "$ROOT/Tools/exp-sim"
gate recall-loop 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/recall-loop.test.mjs"
gate lasting 'LASTING CHECKS OK' node "$ROOT/Tools/ai-bridge/test/lasting.test.mjs"   # what lasts past a join (lasting.mjs): the answer's fields, the rules of standing / direction / project, the block, the file, reportTurn's block place, lastJoinHint's skipWords
gate role-check 'ROLE CHECK CHECKS OK' node "$ROOT/Tools/ai-bridge/test/role-check.test.mjs"   # the role check (role-check.mjs): the checker's texts and verdicts, the re-ask, one decision's run (가능 / 일부 · 불가능 asked again / no time / a failing checker), lasting.mjs's fresh · mark · the block's tag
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
if [ -n "$MEMDB_M2" ]; then gate memrules-migrate 'MEMRULES MIGRATE CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memrules-migrate.mjs" --db "$MEMDB_M2"; else line memrules-migrate "SKIPPED (MEMDB_M2 not set: a copy of a real schema-3 memory.sqlite, migrated and compared with MemIndex.add)"; fi
gate bridge-wiring 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/bridge-wiring.test.mjs"
if [ -f "$KG_DATA/current.txt" ]; then gate lasting-wiring 'LASTING WIRING CHECKS OK' node "$ROOT/Tools/ai-bridge/test/lasting-wiring.test.mjs"; else line lasting-wiring "SKIPPED (no KG data at $KG_DATA)"; fi   # lasting.mjs in bridge.mjs with a fake CLI: the block, the fields kept in lasting.json and not sent to the mod, the same after a restart and a join's end, the switch
if [ -f "$KG_DATA/current.txt" ]; then gate role-check-wiring 'ROLE CHECK WIRING CHECKS OK' node "$ROOT/Tools/ai-bridge/test/role-check-wiring.test.mjs"; else line role-check-wiring "SKIPPED (no KG data at $KG_DATA)"; fi   # role-check.mjs in bridge.mjs with a fake CLI and a fake checker: 가능 as it is, 불가능 asked again in the same decision, the check kept on a role, a failing checker, the mark file
if [ -f "$KG_DATA/current.txt" ]; then gate lastjoin 'ALL [0-9]+ CHECKS OK' node "$ROOT/Tools/ai-bridge/test/lastjoin.test.mjs"; else line lastjoin "SKIPPED (no KG data at $KG_DATA)"; fi   # 접속 끝 지시 처리 (lastjoin.mjs): the hint rules, the index's switch, off = the base commit's bytes
gate bridge-judge 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/judge.test.mjs"   # 기지범위LLM S3: POST /v1/judge with a fake CLI (shape, busy per world, time limit, bad / late answers)
gate judge-run 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/judge-run.test.mjs"   # 기지범위LLM S3: judge-run.mjs end to end with a fake CLI, the C# score, the JS/C# answer reading parity
gate front-default 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/front-default.test.mjs"   # the memory front on by default (2026-11-17), the off paths
gate memdb-reader 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memdb.test.mjs"   # 기억 통합 SQLite A: the bridge read-only reader (node:sqlite) while the C# writer (core-tests --memdb-stream) writes in WAL; e2e restart; R3
gate memdb-catalog 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memdb-catalog.test.mjs"   # 기억 통합 SQLite C: the catalog imported by the C# writer (core-tests --memdb-catalog, held in its transaction), the member-scoped query (recipe -> materials -> own chests, R3), no closed knowledge shown, not ready
if [ -f "$KG_DATA/current.txt" ]; then gate memgraph 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/memgraph.test.mjs"; else line memgraph "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ]; then gate mem-front 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/front.test.mjs"; else line mem-front "SKIPPED (no KG data at $KG_DATA)"; fi
if [ -f "$KG_DATA/current.txt" ] && [ -f "$KG_DATA/$(cat "$KG_DATA/current.txt")/facts/manifest.json" ]; then gate kg-facts 'FACTS CHECKS OK' node "$ROOT/Tools/knowledge/test/facts.test.mjs"; else line kg-facts "SKIPPED (no game facts in the KG data at $KG_DATA: build.mjs --facts)"; fi
gate prompt-select 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select.test.mjs"   # prompt selection (the game-graph part is skipped inside when there is no KG data)
gate prompt-select-review 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select-review.test.mjs"   # the cases of the 2026-11-10 review (fact lines, switches, off = the base commit's bytes)
gate prompt-select-stock 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/select-basestock.test.mjs"   # 기지 자원 원칙 ②: the condition search reads team.base's base stock table rows (off = the same bytes)
gate firstpick-bridge 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/firstpick.test.mjs"   # 첫채집 (2026-11-27): the host-kept rare finds split (= core-tests FP1), rare_find / find_alert in the situation and the brief (facts only)
if [ ! -f "$KG_DATA/current.txt" ]; then line prompt-select-facts "WARNING: SKIPPED — no KG data at $KG_DATA, so the three gates above passed WITHOUT their fact-line blocks (set KG_DATA to run them)"; fi
gate game-open 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/game-open.test.mjs"   # what a report opens of the game knowledge, the lines of what the host named (WARNING inside when the graph has no repair rules)
if [ -f "$KG_DATA/current.txt" ]; then gate kg-answers 'ANSWER CHECKS OK' node "$ROOT/Tools/knowledge/test/answers.test.mjs"; else line kg-answers "SKIPPED (no KG data at $KG_DATA)"; fi   # facilities without recipes, the description under 'nothing known', repair rules and aliases
if [ -f "$KG_DATA/current.txt" ]; then gate kg-words 'WORD CHECKS OK' node "$ROOT/Tools/knowledge/test/words.test.mjs"; else line kg-words "SKIPPED (no KG data at $KG_DATA)"; fi   # 2026-11-12: game names the dump left empty, full set of one material, healing, spacing, cooked dishes
gate protocol 'CHECKS OK' node "$ROOT/Tools/ai-bridge/test/protocol.test.mjs"
gate fake-bridge 'SELFTEST OK' node "$ROOT/Tools/ai-bridge/test/fake-bridge.mjs" selftest
gate logshape 'SELFTEST OK' node "$ROOT/Tools/core-tests/logshape.mjs" selftest
gate decisions-compare 'SELFTEST OK' node "$ROOT/Tools/decisions-compare/compare.mjs" selftest
gate route-scan 'SELFTEST OK' node "$ROOT/Tools/gather-route-scan.mjs" selftest   # 채집 동선: the counts of walks back / targets given up read from a Player.log
gate cs-tally 'SELFTEST OK' node "$ROOT/Tools/combat-script-tally.mjs" selftest   # 전투 스크립트 2c-p (design-2c 11.3): the count lines every combat run reports apart (downBy=, health leaves, fleerest, holds / retakes)
gate move-metrics 'SELFTEST OK' node "$ROOT/Tools/move-metrics.mjs" selftest   # 이동탐험 실기: the measures of one run (new cells, box, walk, picks, check-list counts) read from a Player.log and its scene file
gate perfcut 'PERFCUT SELFTEST OK' node "$ROOT/Tools/frame-hitch/perfcut.mjs" selftest   # 모드성능 S0 (2026-11-23): the numbers each stage is compared on (PREP by 5 min, foreground frames, BUDGET, HITCH owners, PREP-MISS / PLAN-SYNC sites, COMBAT-REACT)
if [ -f "$ROOT/Tools/core-tests/movecheck.mjs" ]; then gate movecheck 'SELFTEST OK' node "$ROOT/Tools/core-tests/movecheck.mjs" selftest; fi
gate decision-replay 'SELFTEST OK' dotnet run -c Release --project "$ROOT/Tools/decision-replay" -- selftest   # scene replay S0t: index / verify / rebuild on game-like scenes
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
