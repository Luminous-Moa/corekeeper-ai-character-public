$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/AIPlayerSpike/Scripts/AIBrain.MoveScript.cs') -Raw -Encoding UTF8
$start = $source.IndexOf('public sealed class BagTidySkill : AISkill')
if ($start -lt 0) { throw 'BagTidySkill not found in AIBrain.MoveScript.cs' }
$brace = $source.IndexOf('{', $start)
$depth = 1
$end = $brace + 1
while ($depth -gt 0 -and $end -lt $source.Length) {
    if ($source[$end] -eq '{') { $depth++ }
    elseif ($source[$end] -eq '}') { $depth-- }
    $end++
}
if ($depth -ne 0) { throw 'Unbalanced BagTidySkill braces' }
$body = $source.Substring($start, $end - $start)
$text = "// Verbatim BagTidySkill extracted from AIBrain.MoveScript.cs (ExtractBagTidy.ps1).`nusing System;`nusing System.Collections.Generic;`nusing Unity.Entities;`n`n" + $body + "`n"
[System.IO.File]::WriteAllText((Join-Path $PSScriptRoot 'BagTidySkillSource.cs'), $text, [System.Text.UTF8Encoding]::new($false))
