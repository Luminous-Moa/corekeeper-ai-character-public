<#
sysmon.ps1 - the machine beside a live run (waitdiag 2026-11-14, wait-frames.md section 5.3): what the rest of the PC did
while the game's main thread waited. No admin rights needed; read only; writes only into the -Out folder.

  powershell -NoProfile -ExecutionPolicy Bypass -File Tools\frame-hitch\sysmon.ps1 start -Out <dir>   # in the background
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools\frame-hitch\sysmon.ps1 stop  -Out <dir>   # stop + event logs
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools\frame-hitch\sysmon.ps1 run   -Out <dir> [-Seconds 20]
                                                                     # in the foreground (a dry run), until -Seconds or stop
-Out must be a NEW or EMPTY folder for start / run (one folder = one run): a folder with files in it is refused (exit 1),
so two runs never mix in one evidence folder. Give every run its own folder.

Files in <dir> (local time everywhere; Tools/frame-hitch/hitch.mjs <Player.log> --sysmon <dir> joins them with the HITCH
lines' at= wall clock):
  counters.csv            every 1 s (typeperf): total CPU %, DPC %, interrupt %, kernel %, disk queue, run queue, hard
                          page reads/s, context switches/s. A counter this PC does not have is left out (meta.txt: skipped)
  top.csv                 every 5 s: the 10 busiest processes (time,pid,name,cpu_pct; % of one processor, 100 = one core;
                          from the \Process(*) counters, which every user can read, services included)
  remote.csv              every 5 s when it changes: remote desktop / streaming state (Parsec, RDP, Sunshine, Steam
                          streaming, AnyDesk, TeamViewer, RustDesk, Chrome Remote Desktop)
  events-system.csv, events-application.csv   at the end: the System and Application event logs of the run window
                          (time,id,level,provider,message), and parsec-log.txt: the Parsec log lines of the window if found
  meta.txt                start / end, host, counters used and skipped, remote summary ("remote: ..."), notes
  sysmon.pid, typeperf.pid   while a run is on: the run's and its typeperf's process ids (deleted when the run ends).
                          stop waits for / stops a process only when its command line is this script (or typeperf) with
                          THIS -Out folder; any other process with that id (a reused id) is never touched.
#>
param(
  [Parameter(Position = 0)][ValidateSet('start', 'stop', 'run')][string]$Mode = 'run',
  [Parameter(Mandatory = $true)][string]$Out,
  [int]$Seconds = 0
)
$ErrorActionPreference = 'Continue'
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Add-Line([string]$file, [string]$text) { [IO.File]::AppendAllText((Join-Path $Out $file), $text + "`r`n", $utf8) }
function Iso([datetime]$d) { $d.ToString('yyyy-MM-ddTHH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) }
function Csv([object]$v) { $s = [string]$v; if ($s -match '[",\r\n]') { '"' + ($s -replace '"', '""' -replace "[\r\n]+", ' ') + '"' } else { $s } }
$pidFile = Join-Path $Out 'sysmon.pid'; $tpPidFile = Join-Path $Out 'typeperf.pid'; $stopFile = Join-Path $Out 'stop.flag'
$csv = Join-Path $Out 'counters.csv'

# a pid file's number (0 when there is none)
function Read-Pid([string]$f) { $n = 0; $v = Get-Content $f -TotalCount 1 -ErrorAction SilentlyContinue; if ([int]::TryParse("$v".Trim(), [ref]$n)) { $n } else { 0 } }
# is process $id ours: its command line is this script with this -Out folder ('run'), or typeperf writing this folder's
# counters.csv ('typeperf')? A process that cannot be read, or reads otherwise, is not ours.
function Is-Ours([int]$id, [string]$what) {
  if ($id -le 0) { return $false }
  $c = $null
  try { $c = (Get-CimInstance Win32_Process -Filter "ProcessId=$id" -ErrorAction Stop).CommandLine } catch { return $false }
  if (-not $c) { return $false }
  $c = $c.ToLowerInvariant()
  if ($what -eq 'run') { return $c.Contains('sysmon.ps1') -and $c.Contains($Out.ToLowerInvariant()) }
  return $c.Contains('typeperf') -and $c.Contains($csv.ToLowerInvariant())
}
function Files-In { @(Get-ChildItem -LiteralPath $Out -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'stop.flag' }) }

if ($Mode -eq 'start') {
  $old = Read-Pid $pidFile
  if ((Get-Process -Id $old -ErrorAction SilentlyContinue) -and (Is-Ours $old 'run')) { Write-Output "sysmon already running (pid $old) in $Out"; exit 1 }
  if ((Files-In).Count -gt 0) { Write-Output "refused: $Out is not empty (one folder per run; give a new folder)"; exit 1 }
  Remove-Item $stopFile -ErrorAction SilentlyContinue
  $args2 = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", 'run', '-Out', "`"$Out`"")
  if ($Seconds -gt 0) { $args2 += @('-Seconds', $Seconds) }
  $p = Start-Process -FilePath 'powershell.exe' -ArgumentList $args2 -WindowStyle Hidden -PassThru
  # the run writes sysmon.pid itself (and deletes it when it ends)
  for ($i = 0; $i -lt 40 -and -not (Test-Path $pidFile) -and -not $p.HasExited; $i++) { Start-Sleep -Milliseconds 250 }
  if ($p.HasExited) { Write-Output "sysmon did not start (exit $($p.ExitCode)) -> $Out"; exit 1 }
  Write-Output "sysmon started (pid $($p.Id)) -> $Out"
  exit 0
}

if ($Mode -eq 'stop') {
  New-Item -ItemType File -Force -Path $stopFile | Out-Null
  $id = Read-Pid $pidFile
  if ($id -gt 0 -and (Get-Process -Id $id -ErrorAction SilentlyContinue)) {
    if (Is-Ours $id 'run') {
      $p = Get-Process -Id $id -ErrorAction SilentlyContinue
      if ($p -and -not $p.WaitForExit(90000)) {
        if (Is-Ours $id 'run') { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue; Write-Output "sysmon did not end in 90 s; stopped (pid $id)" }
      }
    } else { Write-Output "pid $id in sysmon.pid is not this folder's sysmon (a reused id): not touched" }
  }
  # typeperf: normally the run stops it; after a run that was stopped by force (or died) it would keep writing counters.csv
  $tid = Read-Pid $tpPidFile
  if ($tid -gt 0 -and (Get-Process -Id $tid -ErrorAction SilentlyContinue)) {
    if (Is-Ours $tid 'typeperf') { Stop-Process -Id $tid -Force -ErrorAction SilentlyContinue; Write-Output "typeperf left over; stopped (pid $tid)" }
    else { Write-Output "pid $tid in typeperf.pid is not this folder's typeperf (a reused id): not touched" }
  }
  Remove-Item $pidFile, $tpPidFile -ErrorAction SilentlyContinue
  Write-Output "sysmon stopped; files in $Out"
  Get-ChildItem $Out | Select-Object Name, Length | Format-Table -AutoSize | Out-String | Write-Output
  exit 0
}

# ------------------------------------------------------------------ run (foreground; 'start' runs this hidden)
if ((Files-In).Count -gt 0) { Write-Output "refused: $Out is not empty (one folder per run; give a new folder)"; exit 1 }
Set-Content -Path $pidFile -Value $PID -Encoding ASCII
$tp = $null
try {
$start = Get-Date
Set-Content -Path (Join-Path $Out 'meta.txt') -Encoding ASCII -Value @(
  "start: $(Iso $start)", "host: $env:COMPUTERNAME", "user is admin: $(([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))",
  "logical processors: $([Environment]::ProcessorCount)", "run pid: $PID")

# 1. the 1 s counters: typeperf in the background, straight into counters.csv
$counters = @(
  '\Processor(_Total)\% Processor Time', '\Processor(_Total)\% DPC Time', '\Processor(_Total)\% Interrupt Time',
  '\Processor(_Total)\% Privileged Time', '\Processor(_Total)\DPCs Queued/sec', '\System\Processor Queue Length',
  '\System\Context Switches/sec', '\PhysicalDisk(_Total)\Current Disk Queue Length', '\PhysicalDisk(_Total)\% Disk Time',
  '\Memory\Page Reads/sec')
$cf = Join-Path $Out 'counters.txt'; Set-Content -Path $cf -Value $counters -Encoding ASCII
try {
  $tp = Start-Process -FilePath 'typeperf.exe' -ArgumentList @('-cf', "`"$cf`"", '-si', '1', '-o', "`"$csv`"", '-f', 'CSV', '-y') -WindowStyle Hidden -PassThru
  Set-Content -Path $tpPidFile -Value $tp.Id -Encoding ASCII
  Add-Line 'meta.txt' "typeperf pid: $($tp.Id)"
}
catch { Add-Line 'meta.txt' "note: typeperf could not start ($($_.Exception.Message)); no counters.csv" }

# 2. remote desktop / streaming state
function Remote-State {
  $names = @{ parsec = 'parsecd'; sunshine = 'sunshine'; steamstream = 'streaming_client'; anydesk = 'AnyDesk'; teamviewer = 'TeamViewer'; rustdesk = 'rustdesk'; chromeremote = 'remoting_host' }
  $on = @()
  foreach ($k in $names.Keys) { if (Get-Process -Name $names[$k] -ErrorAction SilentlyContinue) { $on += $k } }
  $rdp = 'no'
  try { if ([System.Windows.Forms.SystemInformation]::TerminalServerSession) { $rdp = 'yes' } } catch { }
  if ($env:SESSIONNAME -like 'RDP-*') { $rdp = 'yes' }
  $vda = 'no'
  try { $d = Get-PnpDevice -FriendlyName '*ParsecVDA*' -PresentOnly -ErrorAction Stop; if ($d) { $vda = 'present' } } catch { $vda = 'unknown' }
  "processes [$(($on | Sort-Object) -join ' ')]; rdp $rdp; parsec virtual monitor $vda"
}
try { Add-Type -AssemblyName System.Windows.Forms -ErrorAction Stop } catch { }
$remote0 = Remote-State
Add-Line 'remote.csv' 'time,state'
Add-Line 'remote.csv' "$(Iso (Get-Date)),$(Csv $remote0)"
$remoteLast = $remote0; $remoteSeen = @{ $remote0 = 1 }

# 3. the busiest processes every 5 s (the \Process(*) counters: services too, without admin)
Add-Line 'top.csv' 'time,pid,name,cpu_pct'
function Top-Sample {
  $c = Get-Counter -Counter '\Process(*)\% Processor Time', '\Process(*)\ID Process' -MaxSamples 1 -ErrorAction SilentlyContinue
  if (-not $c) { return }
  $t = Iso $c.Timestamp
  $ids = @{}; $cpu = @{}
  foreach ($s in $c.CounterSamples) {
    if ($s.Path -match '\\process\((.+)\)\\(.+)$') {
      $inst = $Matches[1]; $what = $Matches[2]
      if ($what -eq 'id process') { $ids[$inst] = [int]$s.CookedValue } elseif ($inst -ne '_total' -and $inst -ne 'idle') { $cpu[$inst] = $s.CookedValue }
    }
  }
  foreach ($e in ($cpu.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 10)) {
    $name = $e.Key -replace '#\d+$', ''
    Add-Line 'top.csv' ("{0},{1},{2},{3}" -f $t, $ids[$e.Key], (Csv $name), ([double]$e.Value).ToString('F1', [Globalization.CultureInfo]::InvariantCulture))
  }
}

# the loop: every 5 s the top sample (takes about 1.5 s itself) and the remote state; ends at the stop flag or -Seconds
$deadline = if ($Seconds -gt 0) { $start.AddSeconds($Seconds) } else { [datetime]::MaxValue }
$nextTop = Get-Date
while ((Get-Date) -lt $deadline -and -not (Test-Path $stopFile)) {
  if ((Get-Date) -ge $nextTop) {
    $nextTop = (Get-Date).AddSeconds(5)
    try { Top-Sample } catch { }
    $r = Remote-State
    if ($r -ne $remoteLast) { Add-Line 'remote.csv' "$(Iso (Get-Date)),$(Csv $r)"; $remoteLast = $r; $remoteSeen[$r] = 1 }
  }
  Start-Sleep -Milliseconds 250
}
$end = Get-Date
if ($tp -and -not $tp.HasExited) { Stop-Process -Id $tp.Id -Force -ErrorAction SilentlyContinue }
Start-Sleep -Milliseconds 300

# counters left out by typeperf (this PC does not have them)
if (Test-Path $csv) {
  $head = Get-Content $csv -TotalCount 1
  $skipped = @($counters | Where-Object { $head -notlike "*$($_)*" })
  Add-Line 'meta.txt' ("counters: " + ($counters.Count - $skipped.Count) + " of " + $counters.Count)
  Add-Line 'meta.txt' ("skipped: " + $(if ($skipped.Count) { ($skipped -join '; ') + ' (not on this PC)' } else { 'none' }))
} else { Add-Line 'meta.txt' 'skipped: all counters (no counters.csv)' }

# 4. the event logs of the window (System and Application are readable by every user)
foreach ($log in 'System', 'Application') {
  $f = "events-$($log.ToLower()).csv"
  Add-Line $f 'time,id,level,provider,message'
  try {
    $ev = Get-WinEvent -FilterHashtable @{ LogName = $log; StartTime = $start.AddSeconds(-5); EndTime = $end.AddSeconds(5) } -ErrorAction Stop
    foreach ($e in ($ev | Sort-Object TimeCreated)) {
      $msg = ''; try { $msg = ($e.Message -split "`r?`n")[0] } catch { }
      Add-Line $f ("{0},{1},{2},{3},{4}" -f (Iso $e.TimeCreated), $e.Id, $e.Level, (Csv $e.ProviderName), (Csv $msg))
    }
    Add-Line 'meta.txt' "events ${log}: $(@($ev).Count)"
  } catch {
    if ("$($_.FullyQualifiedErrorId)" -like 'NoMatchingEventsFound*') { Add-Line 'meta.txt' "events ${log}: 0" } else { Add-Line 'meta.txt' "events ${log}: not read ($($_.Exception.Message))" }
  }
}

# 5. Parsec's own log lines in the window (connect / disconnect), when the log is there
$plogs = @("$env:APPDATA\Parsec\log.txt", "$env:ProgramData\Parsec\log.txt") | Where-Object { Test-Path $_ }
$pl = @()
foreach ($pf in $plogs) {
  try {
    foreach ($l in (Get-Content $pf -Tail 5000 -ErrorAction Stop)) {
      if ($l -match '^\[\w\s*(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)') {
        $t = [datetime]::ParseExact($Matches[1], 'yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)
        if ($t -ge $start.AddMinutes(-30) -and $t -le $end) { $pl += $l }
      }
    }
  } catch { }
}
if ($pl.Count) { [IO.File]::WriteAllLines((Join-Path $Out 'parsec-log.txt'), [string[]]$pl, $utf8) }
$connected = @($pl | Where-Object { $_ -match '(?i)\bconnected\b' }).Count

$states = ($remoteSeen.Keys | Sort-Object) -join ' / '
Add-Line 'meta.txt' "remote: $states; parsec log $(if ($plogs.Count) { "found ($($plogs -join ', ')), $($pl.Count) lines in the window, $connected 'connected'" } else { 'not found' })"
Add-Line 'meta.txt' "note: rdp = TerminalServerSession or SESSIONNAME RDP-*; a Parsec / streaming connection is only seen as its process running (and its log lines when the log exists), not as a confirmed viewer"
Add-Line 'meta.txt' "end: $(Iso $end)"
Write-Output "sysmon run ended: $(Iso $start) - $(Iso $end) -> $Out"
}
finally {
  # whatever ended the run: no typeperf left behind, no pid files left for a later stop to act on
  if ($tp -and -not $tp.HasExited) { Stop-Process -Id $tp.Id -Force -ErrorAction SilentlyContinue }
  Remove-Item $pidFile, $tpPidFile, $stopFile -ErrorAction SilentlyContinue
}
