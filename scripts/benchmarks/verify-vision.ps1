#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
$hash=Get-Content "$Directory/sha256.txt"
if ((Get-FileHash "$repoRoot/release/WesDuel.exe").Hash -ne $hash) { throw 'Executable hash mismatch' }
$panel=Import-Csv "$Directory/panel.csv"
if ($panel.Count -ne 20) {throw 'Expected twenty matches'}
$seen=@{}
$rows=foreach ($case in $panel) {
    $teacher=$case.opponent -eq 'teacher'
    $other=3-[int]$case.side
    $name="$($case.opponent)-$($case.seed)-$($case.side)"
    $flags=if ($teacher) { 'vision=fog fog=true,true' } else { 'vision=open fog=false,false' }
    if ($case.side -notin 1,2 -or $case.opponent -notin 'teacher','default' -or $seen[$name]) {
        throw "Invalid panel entry $name"
    }
    $seen[$name]=$true
    $log=Get-Content "$Directory/$name.log"
    if ((Get-Content "$Directory/$name.exit") -ne '0' -or $log[-1] -notmatch '^RESULT (win|loss|draw) (.+)$') {
        throw "Invalid or incomplete match $name"
    }
    $result=$Matches[1]
    $r=@{}
    foreach ($pair in $Matches[2].Split(' ')) {
        $k,$v=$pair.Split('=')
        $r[$k]=$v
    }
    if ($case.policy -and $r.policy -ne $case.policy) {throw "Wrong policy $name"}
    if ($r.map -ne 'hamlets' -or $r.faction -ne $case.faction -or $r.enemy -ne $case.faction -or
        $r.seed -ne $case.seed -or $r.side -ne $case.side -or $r.opponent -ne $case.opponent -or
        $r.vision -ne $case.vision -or $log -notcontains "$flags shroud=false,false" -or
        !($log -match 'Successfully read AI .*WesDuel/ai.cfg')) { throw "Settings mismatch $name" }
    if ($teacher) {
        if ($r.vision -ne 'fog' -or [int]$r.teacher_actions -lt 1 -or
            !($log -match 'Successfully read AI .*selected_teacher/ai.cfg')) { throw "Unverified teacher $name" }
    } elseif ($r.vision -ne 'open' -or $log -notcontains "AI_IDENTIFIER ${other}: ai_default_rca") {
        throw "Unverified stock AI $name"
    }
    $first=@($log -match '^turn=1 ')
    if ($first.Count -ne 1 -or $first[0] -notmatch '^turn=1 units=1:(\d+) ') {throw "Missing opening $name"}
    $enemies=[int]$Matches[1]
    if ($teacher -ne ($enemies -eq 0)) {throw "Unexpected first-turn visibility $name"}
    if ($log -notcontains "GAME_END_TURN: $($r.turn)") { throw "Unconfirmed end turn $name" }
    $winner=if ($result -eq 'win') { $case.side } else { $other }
    if ($result -eq 'draw') {
        if (!($log -match '^DRAW:')) { throw "Unconfirmed draw $name" }
    } elseif ($log -notcontains "WINNER: $winner") { throw "Unconfirmed winner $name" }
    $n=0
    $last=0
    $turn=0
    $opening=0
    $turnPeak=0
    $peak=0
    foreach ($line in $log) {
        if ($line -match '^turn=(\d+) ') { $turn=[int]$Matches[1] }
        if ($line -match '^WD! (\d+) (\d+) (\d+) cli ') {
            $n++
            $cap=if ($n -eq 1) {10000} elseif ($turn -ne $last) {5000} else {1000}
            if ([int]$Matches[1] -ne $n -or [int]$Matches[2] -gt $cap -or [int]$Matches[3] -ne $cap) {
                throw "Timing mismatch $name at $line"
            }
            if ($cap -eq 10000) { $opening=[int]$Matches[2] }
            if ($cap -eq 5000) { $turnPeak=[Math]::Max($turnPeak,[int]$Matches[2]) }
            if ($cap -eq 1000) { $peak=[Math]::Max($peak,[int]$Matches[2]) }
            $last=$turn
        }
    }
    if ($n -ne [int]$r.steps -or $n -eq 0 -or $peak -ne [int]$r.step_ms -or
        $opening -ne [int]$r.first_ms -or $turnPeak -ne [int]$r.turn_ms -or
        $r.over -ne '0' -or $r.fallback -ne '0' -or $r.skipped -ne '0') { throw "Decision log mismatch $name" }
    [pscustomobject]@{
        Opponent=$r.opponent; Vision=$r.vision; Faction=$r.faction; Seed=$r.seed; Side=$r.side
        Result=$result; EndTurn=$r.turn; FirstVisibleEnemies=$enemies; Steps=$n
        OpeningMs=$r.first_ms; TurnMs=$r.turn_ms; RegularMs=$peak; Overruns=$r.over
        Fallbacks=$r.fallback; Skipped=$r.skipped; TeacherActions=$r.teacher_actions
    }
}
$pairs=$rows | Group-Object Faction,Seed
if (@($rows.Faction | Sort-Object -Unique).Count -ne 5 -or $pairs.Count -ne 5) {throw 'Expected five mirrored faction pairs'}
foreach ($pair in $pairs) {
    if ($pair.Count -ne 4) {throw "Unbalanced panel for $($pair.Name)"}
}
$rows | Export-Csv "$Directory/results.csv" -NoTypeInformation -UseQuotes AsNeeded
$rows | Group-Object Opponent,Side,Result | Select-Object Name,Count
