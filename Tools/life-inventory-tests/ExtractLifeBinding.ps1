# This is a verbatim production prefix: goal sync, the repeated-failure queue, matching, binding, Resolve and quantity
# calculations (everything before the execution check).
$lifeSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/AIPlayerSpike/Scripts/AILife.cs') -Raw -Encoding UTF8
function Get-LifeSlice([string]$pattern, [string]$name) {
    $found = [regex]::Matches($lifeSource, $pattern)
    if ($found.Count -ne 1) { throw "AILife.cs expected one $name, found $($found.Count)" }
    return $found[0]
}
$lifeEnd = (Get-LifeSlice '(?m)^    public static string ExecuteStale\(' 'ExecuteStale').Index
$lifeBindingSource = $lifeSource.Substring(0,$lifeEnd) + "}`n"
[System.IO.File]::WriteAllText((Join-Path $PSScriptRoot 'LifeBindingSource.cs'),$lifeBindingSource,[System.Text.UTF8Encoding]::new($false))
