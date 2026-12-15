#!/usr/bin/env bash
# monocheck.sh — Core checks on the game's runtime: Unity's Mono 6.13 (MonoBleedingEdge) with the unityjit corlib (the
# same mscorlib as CoreKeeper_Data/Managed). Compiles MonoCheck.cs with the Core files it needs and runs it.
#   bash Tools/core-tests/monocheck/monocheck.sh      exit code = failed checks (2 when the Mono is not there)
ROOT="$(cd "$(dirname "$0")/../../.." && pwd)"
M="${UNITY_MONO:-/c/Program Files/Unity/Hub/Editor/6000.0.59f2/Editor/Data/MonoBleedingEdge}"
[ -x "$M/bin/mono.exe" ] || { echo "MONOCHECK SKIPPED: no Unity Mono at $M"; exit 2; }
M="$(cygpath -au "$M")" || exit 1
OUT="$(mktemp -d)" || exit 1
OUT="$(cd "$OUT" && pwd)" || exit 1
trap 'rm -rf "$OUT"' EXIT
CORE="$ROOT/Assets/AIPlayerSpike/Scripts/Core"
SCRIPTS="$ROOT/Assets/AIPlayerSpike/Scripts"
MANAGED="${GAME_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Core Keeper/CoreKeeper_Data/Managed}"
[ -f "$MANAGED/Unity.Mathematics.dll" ] || { echo "MONOCHECK FAILED: no Unity.Mathematics.dll at $MANAGED"; exit 1; }
cp "$MANAGED/Unity.Mathematics.dll" "$OUT/"
cd "$ROOT" || exit 1   # The compiler response files use repository-relative source paths.
"$M/bin/mono.exe" "$M/lib/mono/4.5/csc.exe" -nologo -langversion:8 -out:"$(cygpath -w "$OUT/mc.exe")" \
  -r:"$(cygpath -w "$OUT/Unity.Mathematics.dll")" -r:"$(cygpath -w "$M/lib/mono/4.5/Facades/netstandard.dll")" \
  "$(cygpath -w "$ROOT/Tools/core-tests/monocheck/MonoCheck.cs")" "$(cygpath -w "$CORE/AIWTextCache.cs")" \
  "$(cygpath -w "$ROOT/Tools/core-tests/monocheck/FreezeCheck.cs")" "$(cygpath -w "$SCRIPTS/AIWText.cs")" \
  "$(cygpath -w "$CORE/AISceneJson.cs")" "$(cygpath -w "$CORE/AIFmt.cs")" "$(cygpath -w "$CORE/AIWStateParts.cs")" "$(cygpath -w "$CORE/AIChoiceHead.cs")" \
  "$(cygpath -w "$ROOT/Tools/core-tests/monocheck/GameFactsCheck.cs")" "$(cygpath -w "$CORE/AIGameFacts.cs")" "$(cygpath -w "$CORE/AIGameFactsData.cs")" "$(cygpath -w "$ROOT/Tools/core-tests/monocheck/RecWriterCheck.cs")" "$(cygpath -w "$CORE/AIRecordWriter.cs")" "$(cygpath -w "$CORE/AIBuildProbe.cs")" "$(cygpath -w "$ROOT/Tools/core-tests/monocheck/MemDbCheck.cs")" @Tools/core-tests/monocheck/memdb.rsp || { echo "MONOCHECK FAILED: compile"; exit 1; }
MONO_PATH="$(cygpath -w "$M/lib/mono/unityjit-win32")" "$M/bin/mono.exe" "$(cygpath -w "$OUT/mc.exe")"
