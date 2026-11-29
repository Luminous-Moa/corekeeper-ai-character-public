#!/usr/bin/env bash
# mono64check.sh — the memory database (Core/AISqlite.cs, AIMemDb, AIMemWriter, AIMemFeed: winsqlite3 by P/Invoke from
# the writer thread) on the 64-bit embedded Unity Mono, the runtime of the 64-bit game (monocheck.sh's mono.exe is
# 32-bit and loads SysWOW64\winsqlite3.dll; here System32\winsqlite3.dll as in the game). 기억 통합 SQLite 단계 A.
#   bash Tools/core-tests/monocheck/mono64check.sh     exit code = failed checks (2 when the Mono is not there)
ROOT="$(cd "$(dirname "$0")/../../.." && pwd)"
M="${UNITY_MONO:-/c/Program Files/Unity/Hub/Editor/6000.0.59f2/Editor/Data/MonoBleedingEdge}"
[ -f "$M/EmbedRuntime/mono-2.0-bdwgc.dll" ] || { echo "MONO64 SKIPPED: no embedded Mono at $M"; exit 2; }
M="$(cygpath -au "$M")" || exit 1
OUT="$(mktemp -d)" || exit 1
OUT="$(cd "$OUT" && pwd)" || exit 1
trap 'rm -rf "$OUT"' EXIT
HERE="$ROOT/Tools/core-tests/monocheck"
cd "$ROOT" || exit 1   # The compiler response files use repository-relative source paths.
"$M/bin/mono.exe" "$M/lib/mono/4.5/csc.exe" -nologo -langversion:8 -out:"$(cygpath -w "$OUT/memdb64.exe")" \
  "$(cygpath -w "$HERE/MemDbMain.cs")" "$(cygpath -w "$HERE/MemDbCheck.cs")" @Tools/core-tests/monocheck/memdb.rsp || { echo "MONO64 FAILED: compile"; exit 1; }
dotnet build -c Release -nologo -v q -o "$(cygpath -w "$OUT/host")" "$(cygpath -w "$HERE/monohost/monohost.csproj")" >/dev/null || { echo "MONO64 FAILED: host build"; exit 1; }
"$OUT/host/monohost.exe" "$(cygpath -w "$M/EmbedRuntime")" "$(cygpath -w "$M/lib")" "$(cygpath -w "$M/etc")" "$(cygpath -w "$M/lib/mono/unityjit-win32")" "$(cygpath -w "$OUT/memdb64.exe")"
