# The whole production AILife verbatim: cursor lifecycle, matching, binding, Resolve, quantity calculations and (since
# 가방상자 실기2 검수 1, 2026-11-11) the life page assembly Compose with its Entries dispatch. The other branches' entries
# (farm, cook, maintenance, rest) are boundaries in Stubs.cs; the craft branch is the production AICraft.LifeEntries.
$lifeSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/AIPlayerSpike/Scripts/AILife.cs') -Raw -Encoding UTF8
if ($lifeSource.IndexOf('    public static List<AICandidate> Compose(') -lt 0) { throw 'Production AILife.Compose not found' }
$generated = Join-Path $PSScriptRoot '.generated'
New-Item -ItemType Directory -Force $generated | Out-Null
[System.IO.File]::WriteAllText((Join-Path $generated 'LifeBindingSource.cs'),$lifeSource,[System.Text.UTF8Encoding]::new($false))
