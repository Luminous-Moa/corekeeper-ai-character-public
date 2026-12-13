# The whole production AILife verbatim: goal sync, matching, binding, Resolve, quantity calculations, ExecuteStale and the
# execution lifecycle (Starting / Ended with its result fact and repeated-failure queue).
$lifeSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/AIPlayerSpike/Scripts/AILife.cs') -Raw -Encoding UTF8
foreach ($marker in @('    public static void Starting(', '    public static void Ended(')) {
    if ($lifeSource.IndexOf($marker) -lt 0) { throw "Production AILife member not found: $marker" }
}
$generated = Join-Path $PSScriptRoot '.generated'
New-Item -ItemType Directory -Force $generated | Out-Null
[System.IO.File]::WriteAllText((Join-Path $generated 'LifeBindingSource.cs'),$lifeSource,[System.Text.UTF8Encoding]::new($false))
