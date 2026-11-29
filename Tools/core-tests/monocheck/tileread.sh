#!/usr/bin/env bash
# tileread.sh — the real AITileReader (the part of AITileReader.cs before AIWallData) on a synthetic sub map world, on
# the game's runtime (Unity's Mono 6.13). Facts checked against an oracle and hashed; cost per 1000 cells. Not a gate.
#   bash Tools/core-tests/monocheck/tileread.sh                       the working tree's reader
#   bash Tools/core-tests/monocheck/tileread.sh --rev 047aaa47        a commit's reader
#   bash Tools/core-tests/monocheck/tileread.sh --compare 047aaa47    both; the DIGEST / CELL lines must be identical
#   bash Tools/core-tests/monocheck/tileread.sh --compare 18a92c58    칸 읽기 빠른 길 2: the old callers on the old reader vs the new
#   bash Tools/core-tests/monocheck/tileread.sh --compare f1e55448    칸 읽기 빠른 길 3: the callers left, old vs new
#   add --no-timing to skip the cost part
# The caller source check (TILEREAD_SRC) reads the callers of the build's own commit: the working tree's files, or a
# commit's files taken out with git (칸 읽기 빠른 길 3, tileread-review.md T2-2: a --rev / --compare build was not checked).
# Without Unity's Mono or the game's Managed folder (Unity.Mathematics.dll) it says SKIPPED and exits 2.
ROOT="$(cd "$(dirname "$0")/../../.." && pwd)"
M="${UNITY_MONO:-/c/Program Files/Unity/Hub/Editor/6000.0.59f2/Editor/Data/MonoBleedingEdge}"
MANAGED="${GAME_MANAGED:-/c/Program Files (x86)/Steam/steamapps/common/Core Keeper/CoreKeeper_Data/Managed}"
[ -x "$M/bin/mono.exe" ] || { echo "TILEREAD SKIPPED: no Unity Mono at $M"; exit 2; }
[ -f "$MANAGED/Unity.Mathematics.dll" ] || { echo "TILEREAD SKIPPED: no game Managed (Unity.Mathematics.dll) at $MANAGED"; exit 2; }
REV=""; CMP=""; ARGS=()
while [ $# -gt 0 ]; do case "$1" in --rev) REV="$2"; shift ;; --compare) CMP="$2"; shift ;; *) ARGS+=("$1") ;; esac; shift; done
OUT="$(mktemp -d)"; trap 'rm -rf "$OUT"' EXIT
cp "$MANAGED/Unity.Mathematics.dll" "$OUT/" || { echo "TILEREAD FAILED: copy Unity.Mathematics.dll"; exit 1; }
D="$ROOT/Tools/core-tests/monocheck"
SRC="Assets/AIPlayerSpike/Scripts/AITileReader.cs"
SCRIPTS="Assets/AIPlayerSpike/Scripts"

build() { # name, rev ("" = working tree) -> $OUT/<name>.exe
  local name="$1" rev="$2" f="$OUT/$1-reader.cs"
  if [ -z "$rev" ]; then cat "$ROOT/$SRC"; else git -C "$ROOT" show "$rev:$SRC"; fi | awk '/^\/\/ Wall durability from game data/{exit} {print}' > "$f"
  local def=""; grep -q "public void Read(int2 p, out Cell c)" "$f" && def="-define:NEWREADER"
  grep -q "public void Read(int2 p, out Cell c, List<TileCD> layers)" "$f" && def="$def -define:CALLERS2"   # 칸 읽기 빠른 길 2: the callers read through it
  grep -q "public bool Loaded(int2 p, out bool bare)" "$f" && def="$def -define:LOADED"   # 기지범위LLM S2: the sub map lookup alone (1f)
  grep -q "public static class AITileReadWatch" "$f" && def="$def -define:CALLERS3"   # 칸 읽기 빠른 길 3: the callers left, the watch, the query
  "$M/bin/mono.exe" "$M/lib/mono/4.5/csc.exe" -nologo -langversion:8 -optimize+ -nowarn:649,169,414 $def -out:"$(cygpath -w "$OUT/$name.exe")" \
    -r:"$(cygpath -w "$OUT/Unity.Mathematics.dll")" -r:"$(cygpath -w "$M/lib/mono/4.5/Facades/netstandard.dll")" \
    "$(cygpath -w "$D/TileReadBench.cs")" "$(cygpath -w "$D/TileReadStubs.cs")" "$(cygpath -w "$f")" || { echo "TILEREAD FAILED: compile ($name ${rev:-working tree})"; exit 1; }
  # the callers' files of the same commit, for the source check
  if [ -z "$rev" ]; then printf '%s' "$ROOT/$SCRIPTS" > "$OUT/$name.src"
  else
    mkdir -p "$OUT/$name-src"
    git -C "$ROOT" archive "$rev" "$SCRIPTS" | tar -x -C "$OUT/$name-src" || { echo "TILEREAD FAILED: the callers' files of $rev"; exit 1; }
    printf '%s' "$OUT/$name-src/$SCRIPTS" > "$OUT/$name.src"
  fi
}
run() { TILEREAD_SRC="$(cygpath -w "$(cat "$OUT/$1.src")")" MONO_PATH="$(cygpath -w "$M/lib/mono/unityjit-win32")" "$M/bin/mono.exe" "$(cygpath -w "$OUT/$1.exe")" "${@:2}"; }

if [ -n "$CMP" ]; then
  build old "$CMP"; build new "$REV"
  run old "${ARGS[@]}" > "$OUT/old.txt"; c1=$?
  run new "${ARGS[@]}" > "$OUT/new.txt"; c2=$?
  cat "$OUT/old.txt"; echo "----"; cat "$OUT/new.txt"; echo "----"
  grep -E '^(DIGEST|CELL) ' "$OUT/old.txt" > "$OUT/old.facts"; grep -E '^(DIGEST|CELL) ' "$OUT/new.txt" > "$OUT/new.facts"
  if [ $c1 -eq 0 ] && [ $c2 -eq 0 ] && [ -s "$OUT/old.facts" ] && cmp -s "$OUT/old.facts" "$OUT/new.facts"; then
    echo "TILEREAD COMPARE IDENTICAL ($(wc -l < "$OUT/new.facts") DIGEST/CELL lines, old $CMP vs new ${REV:-working tree})"; exit 0
  fi
  diff "$OUT/old.facts" "$OUT/new.facts"; echo "TILEREAD COMPARE FAILED (exit old $c1, new $c2)"; exit 1
fi
build cur "$REV"; run cur "${ARGS[@]}"
