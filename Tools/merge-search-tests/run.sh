#!/usr/bin/env bash
# run.sh — merge-search-tests on the real AITunnel (mergesearch-20261113).
#   bash Tools/merge-search-tests/run.sh [check|bench] [--n N] [--seed S]     the working tree: separate vs merged in one run
#   bash Tools/merge-search-tests/run.sh --compare <rev> [--n N]              the old commit's plans (separate searches)
#                                                                              against the working tree's (merged): every
#                                                                              line identical (EDGE / INFO lines aside)
#   bash Tools/merge-search-tests/run.sh home [--n N] | homebench                 모드성능 S3: the home distance map against the real walk-only plans (HomeCheck.cs) / its times
#   bash Tools/merge-search-tests/run.sh --compare-body <rev> [--n N]          farleg 검수 L2: the walk's plans (empty hint), old commit vs working tree
#   bash Tools/merge-search-tests/run.sh --compare-alloc <rev> [--n N]        alloc1: bytes per preparation batch, old commit vs working tree
#   bash Tools/merge-search-tests/run.sh pool                                   alloc1: pooled batches do not mix; the single search's pooled tables (also in check)
#   bash Tools/merge-search-tests/run.sh material                               validated chest routes (also in check)
#   bash Tools/merge-search-tests/run.sh --mutant <k>                          a deliberately wrong copy (negative check):
#                                                                              check must FAIL
# The build goes to a private temp folder. Exit code = failures.
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
HERE="$ROOT/Tools/merge-search-tests"
SRC="Assets/AIPlayerSpike/Scripts/AITunnel.cs"
SRC_BATCH="Assets/AIPlayerSpike/Scripts/AITunnel.Batch.cs"
SRC_JOB="Assets/AIPlayerSpike/Scripts/AITunnel.Job.cs"
CORE="Assets/AIPlayerSpike/Scripts/Core"
CMP=""; MUT=""; ARGS=()
CMPA=""; CMPB=""
while [ $# -gt 0 ]; do case "$1" in --compare) CMP="$2"; shift ;; --compare-alloc) CMPA="$2"; shift ;; --compare-body) CMPB="$2"; shift ;; --mutant) MUT="$2"; shift ;; *) ARGS+=("$1") ;; esac; shift; done
OUT="$(mktemp -d)"; trap 'rm -rf "$OUT"' EXIT
cut() { awk '/^\/\/ -+ tunnel skill/{exit} {print}'; }

build() { # name, rev ("" = working tree), mutant -> $OUT/<name>/bin
  local name="$1" rev="$2" mut="$3" d="$OUT/$1"
  mkdir -p "$d/core"
  if [ -z "$rev" ]; then cut < "$ROOT/$SRC" > "$d/AITunnel.cut.cs"; [ -f "$ROOT/$SRC_BATCH" ] && cp "$ROOT/$SRC_BATCH" "$d/AITunnel.Batch.cs"; [ -f "$ROOT/$SRC_JOB" ] && cp "$ROOT/$SRC_JOB" "$d/AITunnel.Job.cs"; cp "$ROOT/$CORE"/{AITunnelSearch,AIPathBreak,AIMoveEstimate,AIHandCapabilities}.cs "$d/core/"; [ -f "$ROOT/$CORE/AITrip.cs" ] && cp "$ROOT/$CORE/AITrip.cs" "$d/core/"; [ -f "$ROOT/$CORE/AITunnelMerge.cs" ] && cp "$ROOT/$CORE/AITunnelMerge.cs" "$d/core/"; [ -f "$ROOT/$CORE/AIWindowLeg.cs" ] && cp "$ROOT/$CORE/AIWindowLeg.cs" "$d/core/"; [ -f "$ROOT/$CORE/AIFillCross.cs" ] && cp "$ROOT/$CORE/AIFillCross.cs" "$d/core/"; [ -f "$ROOT/$CORE/AIMapWhy.cs" ] && cp "$ROOT/$CORE/AIMapWhy.cs" "$d/core/"; [ -f "$ROOT/$CORE/AIWayRules.Cell.cs" ] && cp "$ROOT/$CORE/AIWayRules.Cell.cs" "$d/core/"; [ -f "$ROOT/$CORE/AIWayRules.Reach.cs" ] && cp "$ROOT/$CORE/AIWayRules.Reach.cs" "$d/core/"; [ -f "$ROOT/$CORE/AITravelRules.cs" ] && cp "$ROOT/$CORE/AITravelRules.cs" "$d/core/"; [ -f "$ROOT/$CORE/AIMoveBlind.cs" ] && cp "$ROOT/$CORE/AIMoveBlind.cs" "$d/core/"; [ -f "$ROOT/$CORE/AIOutcomes.cs" ] && cp "$ROOT/$CORE/AIOutcomes.cs" "$d/core/"; [ -f "$ROOT/$CORE/AIViewRect.cs" ] && cp "$ROOT/$CORE/AIViewRect.cs" "$d/core/"; for f in "$ROOT/$CORE/AIHomeMap.cs" "$ROOT/Assets/AIPlayerSpike/Scripts/AIHomeCost.cs"; do [ -f "$f" ] && cp "$f" "$d/core/"; done
  else git -C "$ROOT" show "$rev:$SRC" | cut > "$d/AITunnel.cut.cs"; git -C "$ROOT" show "$rev:$SRC_BATCH" > "$d/AITunnel.Batch.cs" 2>/dev/null || rm -f "$d/AITunnel.Batch.cs"; git -C "$ROOT" show "$rev:$SRC_JOB" > "$d/AITunnel.Job.cs" 2>/dev/null || rm -f "$d/AITunnel.Job.cs"; for f in AITunnelSearch AIPathBreak AIMoveEstimate AIHandCapabilities AITunnelMerge AIWindowLeg AITrip AIFillCross AIMapWhy AIWayRules.Cell AIWayRules.Reach AITravelRules AIMoveBlind AIOutcomes AIViewRect; do git -C "$ROOT" show "$rev:$CORE/$f.cs" > "$d/core/$f.cs" 2>/dev/null || rm -f "$d/core/$f.cs"; done; fi
  [ -n "$mut" ] && mutate "$mut" "$d"
  dotnet build "$HERE/MergeSearchTests.csproj" -c Release -nologo -v q -p:TunnelSource="$(cygpath -w "$d/AITunnel.cut.cs")" -p:TunnelBatchSource="$(cygpath -w "$d/AITunnel.Batch.cs")" -p:TunnelJobSource="$(cygpath -w "$d/AITunnel.Job.cs")" -p:CoreDir="$(cygpath -w "$d/core")" \
    -p:BaseIntermediateOutputPath="$(cygpath -w "$d/obj")/" -o "$(cygpath -w "$d/bin")" > "$d/build.log" 2>&1 || { tail -20 "$d/build.log"; echo "MERGE SEARCH FAILED: build ($name ${rev:-working tree})"; exit 1; }
}
# deliberately wrong copies: each must make check fail
mutate() { local k="$1" d="$2" m="$2/core/AITunnelMerge.cs" t="$2/AITunnel.cut.cs" b="$2/AITunnel.Batch.cs" s="$2/core/AITunnelSearch.cs" j="$2/AITunnel.Job.cs"
  local mt="$t"; [ -f "$b" ] && mt="$b"
  case "$k" in
    1) sed -i 's/if (popIndex < 0) return _askTile.Count;/return _askTile.Count;/' "$m" ;;                                   # facts over the whole expansion, not the prefix
    2) sed -i 's/if (pass1 \&\& _pass1Closed \&\& e.AskedClosed(_target)) { NeedsFallback = true; return true; }//' "$m" ;;   # no fallback for an edge-wall target
    3) sed -i 's/if (!HasExample) { Example = f.Example; HasExample = !f.ExampleIsNone; }/Example = f.Example; HasExample = true;/' "$m" ;;   # the last tool-short example
    4) sed -i '0,/if (a1 >= 0 && a1 < _len1) continue;/s//if (false) continue;/' "$m" ;;   # pass 2 counts tiles pass 1 had asked
    5) sed -i 's/_pendingRec = ci; _pendingPop = _guard - 1;/_pendingRec = -1; Expand(ci, _guard - 1);/' "$m" ;;           # expands the target at once (reads past the separate search)
    6) sed -i 's/if (closedMode) closed = e; else open = e;/if (closedMode) closed = e; else open = e; if (!closedMode) closed = e;/' "$mt" ;;  # pass 2 on the closed graph
    7) sed -i 's/s\.G\.Clear(); //' "$s" ;;         # the search's distances left in the pooled table
    8) sed -i 's/s\.Visited\.Clear(); //' "$j" ;;   # the plan's asked tiles left in the pooled set
    *) echo "unknown mutant $k"; exit 1 ;;
  esac
  cmp -s "$m" "$ROOT/$CORE/AITunnelMerge.cs" && cmp -s "$t" <(cut < "$ROOT/$SRC") && { [ ! -f "$b" ] || cmp -s "$b" "$ROOT/$SRC_BATCH"; } && cmp -s "$s" "$ROOT/$CORE/AITunnelSearch.cs" && { [ ! -f "$j" ] || cmp -s "$j" "$ROOT/$SRC_JOB"; } && { echo "MERGE SEARCH FAILED: mutant $k changed nothing"; exit 1; }
}
run() { "$OUT/$1/bin/MergeSearchTests.exe" "${@:2}"; }

# alloc1 (impl-5.md): bytes per preparation batch, the old commit against the working tree (alloc [--n N])
if [ -n "$CMPA" ]; then build old "$CMPA" ""; build new "" ""; run old alloc "${ARGS[@]}" > "$OUT/oa.txt"; run new alloc "${ARGS[@]}" > "$OUT/na.txt"; echo "== old $CMPA"; cat "$OUT/oa.txt"; echo "== new working tree"; cat "$OUT/na.txt"; if [ "$(grep "^PLANS DIGEST" "$OUT/oa.txt")" = "$(grep "^PLANS DIGEST" "$OUT/na.txt")" ]; then echo "ALLOC PLANS IDENTICAL"; exit 0; fi; echo "ALLOC PLANS DIFFER"; exit 1; fi
# farleg 검수 L2: the walk's plans (an empty hint) of the old commit against the working tree (the far-leg rule off): every line the same
if [ -n "$CMPB" ]; then build old "$CMPB" ""; build new "" ""; run old bodylines "${ARGS[@]}" > "$OUT/ob.txt"; run new bodylines "${ARGS[@]}" > "$OUT/nb.txt"; grep "^BODYDIGEST" "$OUT/ob.txt" "$OUT/nb.txt"; if [ -s "$OUT/ob.txt" ] && cmp -s "$OUT/ob.txt" "$OUT/nb.txt"; then echo "BODY PLANS IDENTICAL ($(grep -c "^B " "$OUT/nb.txt") plans, old $CMPB vs working tree)"; exit 0; fi; diff "$OUT/ob.txt" "$OUT/nb.txt" | head -6; echo "BODY PLANS DIFFER"; exit 1; fi
if [ -n "$CMP" ]; then
  build old "$CMP" ""; build new "" ""
  run old lines "${ARGS[@]}" > "$OUT/old.txt"; c1=$?
  run new lines "${ARGS[@]}" > "$OUT/new.txt"; c2=$?
  grep -E '^DIGEST' "$OUT/old.txt"; grep -E '^DIGEST' "$OUT/new.txt"
  grep -vE '^(DIGEST|EDGE)' "$OUT/old.txt" > "$OUT/old.l"; grep -vE '^(DIGEST|EDGE)' "$OUT/new.txt" > "$OUT/new.l"
  if [ $c1 -eq 0 ] && [ $c2 -eq 0 ] && [ -s "$OUT/old.l" ] && cmp -s "$OUT/old.l" "$OUT/new.l"; then
    echo "MERGE SEARCH COMPARE IDENTICAL ($(wc -l < "$OUT/new.l") lines without EDGE, old $CMP separate vs new working tree merged)"; exit 0
  fi
  diff "$OUT/old.l" "$OUT/new.l" | head -20; echo "MERGE SEARCH COMPARE FAILED (exit old $c1, new $c2)"; exit 1
fi
build cur "" "$MUT"
run cur "${ARGS[@]:-check}"
