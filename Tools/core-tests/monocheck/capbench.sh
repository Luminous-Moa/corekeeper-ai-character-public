#!/usr/bin/env bash
# capbench.sh — the W state capture's main-thread cost on the game's runtime (Unity Mono 6.13), old (text at the
# observation) against new (AIWText.Freeze at the observation, text on the scene writer), with the field mix of the
# interrupted S0 live run (S0-중단판분석.md). Not a gate: prints p50 / p95 / max and the cost per big field.
#   bash Tools/core-tests/monocheck/capbench.sh
ROOT="$(cd "$(dirname "$0")/../../.." && pwd)"
M="${UNITY_MONO:-/c/Program Files/Unity/Hub/Editor/6000.0.59f2/Editor/Data/MonoBleedingEdge}"
MANAGED="${GAME_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Core Keeper/CoreKeeper_Data/Managed}"
OUT="$(mktemp -d)"; trap 'rm -rf "$OUT"' EXIT
cp "$MANAGED/Unity.Mathematics.dll" "$OUT/"
S="$ROOT/Assets/AIPlayerSpike/Scripts"
"$M/bin/mono.exe" "$M/lib/mono/4.5/csc.exe" -nologo -langversion:8 -optimize+ -nowarn:649 -out:"$(cygpath -w "$OUT/cb.exe")" \
  -r:"$(cygpath -w "$OUT/Unity.Mathematics.dll")" -r:"$(cygpath -w "$M/lib/mono/4.5/Facades/netstandard.dll")" \
  "$(cygpath -w "$ROOT/Tools/core-tests/monocheck/CapBench.cs")" "$(cygpath -w "$ROOT/Tools/core-tests/monocheck/CapBenchPath.cs")" "$(cygpath -w "$ROOT/Tools/core-tests/monocheck/FreezeCheck.cs")" \
  "$(cygpath -w "$S/AIWText.cs")" "$(cygpath -w "$S/Core/AISceneJson.cs")" "$(cygpath -w "$S/Core/AIFmt.cs")" "$(cygpath -w "$S/Core/AIWStateParts.cs")" "$(cygpath -w "$S/Core/AIChoiceHead.cs")" || exit 1
MONO_PATH="$(cygpath -w "$M/lib/mono/unityjit-win32")" "$M/bin/mono.exe" "$(cygpath -w "$OUT/cb.exe")"
