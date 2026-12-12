#Requires -Version 7.0
param([string]$Game=$env:WESNOTH_EXE, [ValidateRange(1,2147483647)][int]$Seed=41,
      [ValidateRange(1,32)][int]$Turns, [ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Label='run',
      [ValidateSet('EASY','NORMAL','HARD','NIGHTMARE')][string]$Difficulty='NIGHTMARE',
      [string]$Source=(Join-Path $PSScriptRoot 'src'), [switch]$ExpectedDamageOnly, [switch]$Trace)
$ErrorActionPreference='Stop'
if (!$Game) { $Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe' }
$Difficulty=$Difficulty.ToUpperInvariant()
# Gold, turn limit and roster match the four branches of 01_Invasion.cfg.
$unitTypes='Walking Corpse,Vampire Bat,Skeleton Archer,Skeleton'
$gold,$enemyGold,$limit,$extra=switch ($Difficulty) {
    EASY      { 110,120,32,'' }
    NORMAL    { 120,150,30,',Soulless' }
    HARD      { 120,180,28,',Soulless,Blood Bat' }
    NIGHTMARE { 130,210,26,',Soulless,Blood Bat' }
}
if (!$Turns) { $Turns=$limit }
if ($Turns -gt $limit) { throw "Scenario only allows $limit turns" }
$root=Join-Path $PSScriptRoot "scratch/strength/$Difficulty-$Label-$Seed"
$addon=Join-Path $root 'data/add-ons/WesDuel'
$null=New-Item -Path $addon -ItemType Directory -Force
$campaign=Join-Path (Split-Path $Game) 'data/campaigns/Dead_Water'
$scenario=Get-Content (Join-Path $campaign 'scenarios/01_Invasion.cfg') -Raw
# Adapt a local copy of the original data to the headless match runner.
# Keep the events, economy, recruitment caps and difficulty of the scenario.
$scenario=$scenario.Replace('next_scenario=02_Flight','next_scenario=null').Replace('[scenario]','[multiplayer]').Replace('[/scenario]','[/multiplayer]').Replace('map_file=Home_1.map','map_file=campaigns/Dead_Water/maps/Home_1.map')
$markers=@'
    [event]
        name=last breath
        first_time_only=no
        [filter]
            id=Kai Krellis,Cylanna,Mal-Kevek
        [/filter]
        [lua]
            code=<<
                local ev=wesnoth.current.event_context
                local unit=wesnoth.units.get(ev.x1,ev.y1)
                if unit then std_print('DW DEATH '..unit.id) end
            >>
        [/lua]
    [/event]
    [event]
        name=defeat
        [lua]
            code=<<std_print('DW DEFEAT')>>
        [/lua]
    [/event]
'@
$scenario=$scenario.Replace('[/multiplayer]',"$markers`n[/multiplayer]")
$header=@'
#ifdef MULTIPLAYER
#undef NORMAL
#define NIGHTMARE
#enddef
[binary_path]
    path=data/campaigns/Dead_Water
[/binary_path]
{campaigns/Dead_Water/utils}
[units]
    {campaigns/Dead_Water/units}
[/units]
[era]
    id=DWTrial
    name="DWTrial"
    [multiplayer_side]
        id=Merfolk
        name="Merfolk"
        type=Merman Child King
        leader=Merman Child King
        recruit=Merman Citizen,Merman Fighter,Merman Hunter,Mermaid Initiate
    [/multiplayer_side]
    [multiplayer_side]
        id=Invaders
        name="Invaders"
        type=Dark Sorcerer
        leader=Dark Sorcerer
        recruit=INVADER_UNITS
    [/multiplayer_side]
[/era]
'@
$header=$header.Replace('NIGHTMARE',$Difficulty).Replace('INVADER_UNITS',"$unitTypes$extra")
"$header`n$scenario`n#endif" | Set-Content -LiteralPath "$addon/_main.cfg"
Copy-Item "$Source/*.lua" -Destination $addon
Copy-Item "$PSScriptRoot/tests/campaign-bench.lua" -Destination $addon
(Get-Content "$PSScriptRoot/src/ai.cfg" -Raw).Replace('bot.lua','campaign-bench.lua') | Set-Content "$addon/ai.cfg"
"0 0" | Set-Content "$addon/answer.txt"
$opt=@('--wnoconsole','--no-log-to-file','--nogui','--nodelay','--nosound','--exit-at-end',
    '--multiplayer','--era','DWTrial','--scenario','01_Invasion','--log-info=ai/testing',
    '--userdata-dir',$root,'--userconfig-dir',$root,'--usercache-dir',"$root/cache",
    '--turns',$Turns,'--controller','1:ai','--controller','2:ai','--side','1:Merfolk','--side','2:Invaders',
    '--rng-seed',$Seed,'--ai-config','1:~add-ons/WesDuel/ai.cfg')
$asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'WesnothSolver.exe')))
$choose=$asm.GetType('Planner').GetMethod('Choose')
# Strip only the optional probability column to replay the original planner
# with the exact same candidate generator. Compare up to 128 decisions
# after the game so the second search cannot consume the live time budget.
$distribution=',\d+:\d+(?:\|\d+:\d+)*(?=;)'
$probes=[Collections.Generic.List[string]]::new()
$log=& $Game @opt 2>&1 | ForEach-Object {
    $line="$_"
    if($line -match '^WD\? (\d+) (.*)$'){
        $step=$matches[1]
        $message=$matches[2]
        if ($Trace -and $probes.Count -lt 128 -and $message.Contains(':')) { $probes.Add($message) }
        if ($ExpectedDamageOnly) { $message=$message -replace $distribution,'' }
        $pick=$choose.Invoke($null,@($message))
        [IO.File]::WriteAllText("$addon/answer.txt","$step $pick`n")
    } else { $line }
}
$exitCode=$LASTEXITCODE
$log | Set-Content "$root/game.log"
if ($Trace) {
    $changed=0
    foreach ($message in $probes) {
        $plain=$message -replace $distribution,''
        if ($choose.Invoke($null,@($plain)) -ne $choose.Invoke($null,@($message))) { $changed++ }
    }
    Write-Host "Different choices on identical candidate lists: $changed of $($probes.Count)"
    $log | Where-Object {$_ -match '^(DW |WD!)|error |WINNER|GAME_END'} | Select-Object -First 40 | Out-Host
}
$opening="DW 1 $gold 9 2 6 Merman Child King Dark Sorcerer $enemyGold Kai Krellis"
if ($exitCode -ne 0 -or $log -notcontains $opening -or ($log -match ' error (scripting|engine|config|ai):')) {
    throw "Unexpected scenario, engine error or failed launch. See $root/game.log"
}
$turn=0
$steps=0
$maxMs=0
$maxOpening=0
$maxTurn=0
$timeouts=0
$skipped=0
$recruits=0
$stop=''
foreach ($line in $log) {
    if ($line -match '^DW STOP (.+)') {
        $stop=$Matches[1]
        if ($stop -eq 'late') { $timeouts++ }
        break
    }
    if ($line -match '^DW (\d+) ') { $turn=[int]$Matches[1] }
    if ($line -match '^PICK \d+ (\d+) (\d+) ') {
        $steps++
        if ([int]$Matches[1] -gt [int]$Matches[2]) { $timeouts++ }
        if ($Matches[2] -eq '10000') { $maxOpening=[Math]::Max($maxOpening,[int]$Matches[1]) }
        if ($Matches[2] -eq '5000') { $maxTurn=[Math]::Max($maxTurn,[int]$Matches[1]) }
        if ($Matches[2] -eq '1000') { $maxMs=[Math]::Max($maxMs,[int]$Matches[1]) }
    }
    if ($line -match '^WD! .* skipped') { $skipped++ }
    if ($line -match '^WD! .* cli \d+ recruit ') { $recruits++ }
}
# Headless AI turns automatically end when a candidate returns zero. Never
# attribute subsequent engine events to the player after a manual handoff.
# Wesnoth 1.18 can fire the local "defeat" event on both AI outcomes.
# A win needs the engine's side number AND the scenario target's death.
$result=if ($stop -like 'peril *') { 'handoff' }
        elseif ($stop) { $stop }
        elseif (($log -cmatch 'ai/testing: WINNER: 1\s*$') -and $log -contains 'DW DEATH Mal-Kevek') { 'victory' }
        elseif ($Turns -lt $limit -and $turn -eq $Turns -and !($log -match '^DW DEATH ')) { 'cutoff' }
        elseif (($log -match '^DW DEATH (Cylanna|Kai Krellis)') -or
                ($log -cmatch 'ai/testing: WINNER: 2\s*$') -or
                ($turn -eq $limit -and $log -contains 'DW DEFEAT')) { 'defeat' }
        else { 'unresolved' }
[pscustomobject]@{
    Label=$Label; ExpectedDamageOnly=$ExpectedDamageOnly.IsPresent; Difficulty=$Difficulty; Seed=$Seed; Result=$result; Turn=$turn; Recruits=$recruits
    Steps=$steps; MaxOpeningMs=$maxOpening; MaxTurnMs=$maxTurn; MaxRegularMs=$maxMs; Timeouts=$timeouts; Skipped=$skipped
}
