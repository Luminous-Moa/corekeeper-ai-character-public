# -SkipExecutionChecks: only generate Tools/execution-tests (the referenced project) instead of running its checks (gates.sh runs them just before)
param([switch]$SkipExecutionChecks)
$ErrorActionPreference='Stop'
$repo= (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
$scripts = Join-Path $repo 'Assets/AIPlayerSpike/Scripts'
$generated = Join-Path $PSScriptRoot '.generated'
New-Item -ItemType Directory -Force $generated | Out-Null
# Include all production fields up to the description. Braces in interpolated labels belong to
# the string. A closing initializer brace or another initializer cannot supply a missing desc.
function Get-CandidateInitializer([string]$file, [string]$anchor) {
    $source = Get-Content -Encoding UTF8 -LiteralPath (Join-Path $scripts $file) -Raw
    $matchesAt = [regex]::Matches($source, [regex]::Escape($anchor))
    if ($matchesAt.Count -ne 1) { throw "$file has $($matchesAt.Count) producers for $anchor" }
    $start = $matchesAt[0].Index + $anchor.IndexOf('new AICandidate')
    $fields = [regex]::Match($source.Substring($start), '\Anew AICandidate \{(?:(?:"(?:\\.|[^"\\])*")|[^"{};])*?(?=,\s*desc\s*=)')
    if (!$fields.Success -or $fields.Value -notmatch '\bprogress\s*=') {
        throw "$file has an incomplete candidate before desc at $anchor"
    }
    return $fields.Value + ' };'
}
$walkArea = Get-CandidateInitializer 'AITravel.cs' 'new AICandidate { kind = "explore", key = "travel:area:"'
$walk = Get-CandidateInitializer 'AITravel.cs' 'new AICandidate { kind = "explore", key = "travel:explore:"'
$frontier = Get-CandidateInitializer 'AIBrain.Candidates.Explore.cs' 'lDigExplore.Add(new AICandidate { kind = "dig", key = k, tile = f.t,'
$ore = Get-CandidateInitializer 'AIBrain.Candidates.Gather.cs' 'lRemember.Add(new AICandidate {'
$loop = Get-Content -Encoding UTF8 -LiteralPath (Join-Path $scripts 'AIBrain.Loop.Cycle.cs') -Raw
$owner = [regex]::Matches($loop, '(?ms)^    private static void CheckGoalAfterBuild\(.*?^    \}')
if ($owner.Count -ne 1) { throw "Expected one CheckGoalAfterBuild, found $($owner.Count)" }
$assignments = [regex]::Matches($owner[0].Value, '\bHasProgress\s*=(?!=)')
if ($assignments.Count -ne 1) { throw "Expected one HasProgress assignment, found $($assignments.Count)" }
$progress = [regex]::Match($owner[0].Value, '\bHasProgress\s*=\s*cands\.Exists\(\s*c\s*=>\s*c\.progress\s*\)(?=\s*[,}])')
if (!$progress.Success) { throw 'CheckGoalAfterBuild has an incomplete or changed HasProgress predicate' }
$header=@'
using System;
using System.Collections.Generic;
using Unity.Mathematics;
public static class CandidateSlices {
 static AIGoal Goal=>AIGoals.Goal;
 static bool JudgeExits=>false;
 static int AreaId(int a)=>a;
 static int2 Tile(int2 g)=>g;
 static int ExitMark(AIExploreJudge.ExitVerdict v)=>0;
 static AIExploreJudge.ExitVerdict ExitVerdict(int2 at,int area,(int2 Gate,int Sector) e,out int d){d=0;return default;}
 public static AICandidate WalkArea(){var at=new int2(0,0);int area=1;var e=(Gate:new int2(8,0),Sector:0);return 
'@
$text=$header+$walkArea+@'
 }
 public static AICandidate Walk(){var at=new int2(0,0);var next=new int2(1,0);string dir="east";var way=default(AIExploreJudge.ExitVerdict);return 
'@+$walk+@'
 }
 public static AICandidate Frontier(){var f=(t:new int2(12,0),dir:"east");string k="frontier";bool isWall=true;float secs=0f;var plan=new{fills=new List<int2>()};int maxFills=16;return 
'@+$frontier+@'
 }
 public static AICandidate Ore(ObjectID id){var r=(p:new int2(20,0),o:(ore:id,seenUnix:0L));string k="ore";bool gatherOre=Goal.kind==GoalKind.Gather;var wanted=new HashSet<ObjectID>{Goal.item};return 
'@+$ore+@'
 }
 public static GoalBuildFacts Facts(List<AICandidate> cands)=>new GoalBuildFacts {
'@+$progress.Value+@'
 };
}
'@
Set-Content -Encoding UTF8 -LiteralPath (Join-Path $generated 'CandidateSlices.cs') -Value $text
if($SkipExecutionChecks){& powershell -NoProfile -File (Join-Path $repo 'Tools/execution-tests/run.ps1') -GenerateOnly}
else{& powershell -NoProfile -File (Join-Path $repo 'Tools/execution-tests/run.ps1')}
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
& dotnet run --project (Join-Path $PSScriptRoot 'CandidateProgressTests.csproj') -c Release
exit $LASTEXITCODE

