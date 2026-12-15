#Requires -Version 7.0
param([string] $Directory = (Join-Path $PSScriptRoot '../verification/final'))
$ErrorActionPreference='Stop'
$hash=Get-Content -LiteralPath (Join-Path $Directory 'sha256.txt')
if ((Resolve-Path $Directory).Path -eq (Resolve-Path "$PSScriptRoot/../verification/final").Path) {
    # Stream the original CLI from Git history without restoring a second executable.
    $info=[Diagnostics.ProcessStartInfo]::new('git','cat-file blob 59dd259:WesDuel.exe')
    $info.WorkingDirectory=(Resolve-Path "$PSScriptRoot/../..").Path
    $info.UseShellExecute=$false
    $info.RedirectStandardOutput=$true
    $process=[Diagnostics.Process]::Start($info)
    try {
        $actual=(Get-FileHash -InputStream $process.StandardOutput.BaseStream).Hash
        $process.WaitForExit()
        if ($process.ExitCode) { throw 'The historical benchmark requires Git history including 59dd259.' }
    } finally { $process.Dispose() }
} else {
    $actual=(Get-FileHash -LiteralPath "$PSScriptRoot/../../release/WesDuel.exe").Hash
}
if ($actual -ne $hash) { throw 'The binary does not match the tested executable.' }
$panel=Import-Csv -LiteralPath (Join-Path $Directory 'panel.csv')
$rows=Import-Csv -LiteralPath (Join-Path $Directory 'results.csv')
if (!$rows -or $panel.Count -ne $rows.Count) {throw 'Missing results'}
$all=[Collections.Generic.List[int]]::new()
$max=@{10000=0; 5000=0; 1000=0}
$counts=@{10000=0; 5000=0; 1000=0}
$seen=@{}
foreach ($case in $panel) {
    $name="$($case.seed)-$($case.side).log"
    $r=@($rows | Where-Object file -EQ $name)
    if ($r.Count -ne 1 -or $seen[$name]) { throw "Missing or duplicate game $name" }
    $seen[$name]=$true
    $r=$r[0]
    if ($r.map -ne $case.map -or $r.enemy -ne $case.enemy.Replace('Knalgan','Knalgan_Alliance') -or
        $r.side -ne $case.side -or $r.seed -ne $case.seed -or $r.exit -ne '0' -or
        $r.opponent -ne 'teacher' -or [int]$r.teacher_actions -lt 1 -or [int]$r.over -gt 0) { throw "Game mismatch $name" }
    $log=Get-Content -LiteralPath (Join-Path $Directory $name)
    if (!($log -match 'Successfully read .*selected_teacher/ai.cfg') -or !($log -match 'Successfully read .*WesDuel/ai.cfg') -or
        ($log -match ' error |stack traceback') -or !($log -match '^VERSION: 1\.18\.8$')) { throw "Engine mismatch $name" }
    $index=0
    $elapsed=0
    $lastTurn=0
    $turn=0
    $verdict=''
    $peaks=@{10000=0; 5000=0; 1000=0}
    foreach ($line in $log) {
        if ($line -match '^turn=(\d+) ') { $turn=[int]$Matches[1] }
        if ($line -match '^WINNER: ([12])') { $verdict=if($Matches[1] -eq $case.side) {'win'} else {'loss'} }
        if ($line -match '^DRAW:') { $verdict='draw' }
        if (!$line.StartsWith('WD! ')) {continue}
        $fields=$line.Split(' ')
        $index++
        $ms=[int]$fields[2]
        $limit=if ($index -eq 1) {10000} elseif ($turn -ne $lastTurn) {5000} else {1000}
        if ($index -ne [int]$fields[1] -or $ms -lt 0 -or $ms -gt $limit -or [int]$fields[3] -ne $limit -or
            $fields[4] -ne 'cli' -or ($fields[5] -ne 'terminal' -and [int]$fields[5] -ne $turn)) {
            throw "Unverified step in $name at $line"
        }
        $lastTurn=$turn
        $all.Add($ms)
        $elapsed+=$ms
        $counts[$limit]++
        $peaks[$limit]=[Math]::Max($peaks[$limit],$ms)
        $max[$limit]=[Math]::Max($max[$limit],$ms)
    }
    if ($index -ne [int]$r.steps -or $elapsed -ne [int]$r.elapsed_ms -or !$verdict -or $verdict -ne $r.result -or
        [int]$r.first_ms -ne $peaks[10000] -or [int]$r.turn_ms -ne $peaks[5000] -or [int]$r.step_ms -ne $peaks[1000]) {
        throw "Trace and summary differ in $name"
    }
}
$all.Sort()
$rows | Group-Object map,side | ForEach-Object {
    $cases=$_.Group
    [pscustomobject]@{Map=$cases[0].map;Seat=$cases[0].side;Wins=@($cases | Where-Object result -EQ win).Count
        Losses=@($cases | Where-Object result -EQ loss).Count;Draws=@($cases | Where-Object result -EQ draw).Count}
} | Format-Table
[pscustomobject]@{
    Games=$rows.Count;Wins=@($rows | Where-Object result -EQ win).Count;Steps=$all.Count
    GameFirstMaxMs=$max[10000];TurnFirstMaxMs=$max[5000];RegularMaxMs=$max[1000]
    GameFirstCount=$counts[10000];TurnFirstCount=$counts[5000];RegularCount=$counts[1000]
    P95Ms=$all[[Math]::Ceiling(.95*$all.Count)-1];MeanMs=[Math]::Round(($all | Measure-Object -Average).Average,2)
    CliPeakMiB=($rows | Measure-Object cli_peak_mb -Maximum).Maximum
    GamePeakMiB=($rows | Measure-Object game_peak_mb -Maximum).Maximum
    CliMeanCores=[Math]::Round(($rows | Measure-Object cli_cpu_ms -Sum).Sum/1000/($rows | Measure-Object wall_s -Sum).Sum,4)
    TeacherActions=($rows | Measure-Object teacher_actions -Sum).Sum
    Skipped=($rows | Measure-Object skipped -Sum).Sum
} | Format-List
