#Requires -Version 7.0
[CmdletBinding()]
param([string]$Game=$env:WESNOTH_EXE, [ValidateRange(1,2147483647)][int]$Seed=41,
      [ValidateRange(1,32)][int]$Turns, [ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Label='run',
      [ValidateSet('EASY','NORMAL','HARD','NIGHTMARE')][string]$Difficulty,
      [ValidateSet('DW','HTTT')][string]$Scenario='DW',
      [string]$Examples, [string]$NeuralPackage, [ValidatePattern('^[a-zA-Z0-9_-]+\.wsnn$')][string]$Model='hamlets.wsnn',
      [string]$Solver=(Join-Path $PSScriptRoot '../../release/WesnothSolver.exe'),
      [string]$Source=(Join-Path $PSScriptRoot '../../src'), [switch]$Baseline, [switch]$ExpectedDamageOnly, [switch]$Trace)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
if (!$Game) { $Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe' }
$heir=$Scenario -eq 'HTTT'
$Scenario=$Scenario.ToUpperInvariant()
if (!$Difficulty) { $Difficulty=if ($heir) { 'NORMAL' } else { 'NIGHTMARE' } }
$Difficulty=$Difficulty.ToUpperInvariant()
if ($heir) {
    $folder='Heir_To_The_Throne'
    $id='01_The_Elves_Besieged'
    $gold,$enemyGold,$limit=switch ($Difficulty) {
        EASY { 140,175,16 }
        NORMAL { 120,250,14 }
        HARD { 100,325,12 }
        default { throw 'Heir to the Throne has three difficulties' }
    }
} else {
    $folder='Dead_Water'
    $id='01_Invasion'
    # Gold, turn limit and roster match the four branches of 01_Invasion.cfg.
    $unitTypes='Walking Corpse,Vampire Bat,Skeleton Archer,Skeleton'
    $gold,$enemyGold,$limit,$extra=switch ($Difficulty) {
        EASY      { 110,120,32,'' }
        NORMAL    { 120,150,30,',Soulless' }
        HARD      { 120,180,28,',Soulless,Blood Bat' }
        NIGHTMARE { 130,210,26,',Soulless,Blood Bat' }
    }
}
if (!$Turns) { $Turns=$limit }
if ($Turns -gt $limit) { throw "Scenario only allows $limit turns" }
$root=Join-Path $repoRoot "scratch/strength/$Scenario-$Difficulty-$Label-$Seed"
$addon=Join-Path $root 'data/add-ons/WesDuel'
$null=New-Item -Path $addon -ItemType Directory -Force
$campaign=Join-Path (Split-Path $Game) "data/campaigns/$folder"
$wml=Get-Content (Join-Path $campaign "scenarios/$id.cfg") -Raw
# Adapt a local copy of the original data to the headless match runner.
# Keep the events, economy, recruitment caps and difficulty of the scenario.
$wml=$wml -replace 'next_scenario=\w+', 'next_scenario=null'
$wml=$wml.Replace('[scenario]','[multiplayer]').Replace('[/scenario]','[/multiplayer]')
$wml=$wml.Replace('map_file=',"map_file=campaigns/$folder/maps/")
if ($heir) {
    # Record the exact scripted exit before the WML endlevel unwinds Lua.
    $exit=@'
        [lua]
            code=<<
                local k=wesnoth.units.get(1,1)
                if k and k.id=='Konrad' and wesnoth.units.get('Delfador') then std_print('TRIAL ESCAPED') end
            >>
        [/lua]
'@
    $wml=$wml -replace '(?=        \[endlevel\]\s+result=victory)',"$exit`n"
}
$markers=@'
    [event]
        name=last breath
        first_time_only=no
        [filter]
            id=Kai Krellis,Cylanna,Mal-Kevek,Konrad,Delfador
        [/filter]
        [lua]
            code=<<
                local ev=wesnoth.current.event_context
                local unit=wesnoth.units.get(ev.x1,ev.y1)
                if unit then std_print('TRIAL DEATH '..unit.id) end
            >>
        [/lua]
    [/event]
    [event]
        name=defeat
        [lua]
            code=<<std_print('TRIAL DEFEAT')>>
        [/lua]
    [/event]
'@
$wml=$wml.Replace('[/multiplayer]',"$markers`n[/multiplayer]")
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
    id=CampaignTrial
    name="CampaignTrial"
TRIAL_SIDES
[/era]
'@
$rosters=if ($heir) {
    # Use every original side, including both elvish allies. The MP loader
    # takes leaders and recruitment from the era selected on the CLI.
    foreach ($side in [regex]::Matches($wml,'(?ms)^    \[side\].*?^    \[/side\]')) {
        $leader=[regex]::Match($side.Value,'(?m)^        type=([^\r\n]+)').Groups[1].Value
        $list=[regex]::Match($side.Value,'(?m)^        recruit=([^\r\n]+)').Groups[1].Value
        if (!$leader -or !$list) { throw 'Missing campaign leader or roster' }
        [pscustomobject]@{ Leader=$leader; List=$list }
    }
} else {
    [pscustomobject]@{ Leader='Merman Child King'; List='Merman Citizen,Merman Fighter,Merman Hunter,Mermaid Initiate' }
    [pscustomobject]@{ Leader='Dark Sorcerer'; List="$unitTypes$extra" }
}
$era=for ($i=1;$i -le $rosters.Count;$i++) {
    $unit=$rosters[$i-1]
    @"
    [multiplayer_side]
        id=Trial$i
        name="Trial$i"
        type=$($unit.Leader)
        leader=$($unit.Leader)
        recruit=$($unit.List)
    [/multiplayer_side]
"@
}
$header=$header.Replace('NIGHTMARE',$Difficulty).Replace('Dead_Water',$folder).Replace('TRIAL_SIDES',($era -join "`n"))
"$header`n$wml`n#endif" | Set-Content -LiteralPath "$addon/_main.cfg"
Copy-Item "$Source/*.lua" -Destination $addon
Copy-Item "$repoRoot/tests/campaign-bench.lua" -Destination $addon
(Get-Content "$repoRoot/src/ai.cfg" -Raw).Replace('bot.lua','campaign-bench.lua') | Set-Content "$addon/ai.cfg"
[int]($Baseline -or $ExpectedDamageOnly) | Set-Content "$addon/baseline.txt"
"0 0" | Set-Content "$addon/answer.txt"
$opt=@('--wnoconsole','--no-log-to-file','--nogui','--nodelay','--nosound','--exit-at-end',
    '--multiplayer','--era','CampaignTrial','--scenario',$id,'--log-info=ai/testing',
    '--userdata-dir',$root,'--userconfig-dir',$root,'--usercache-dir',"$root/cache",
    '--turns',$Turns,
    '--rng-seed',$Seed,'--ai-config','1:~add-ons/WesDuel/ai.cfg')
for ($i=1;$i -le $rosters.Count;$i++) { $opt+=@('--controller',"${i}:ai",'--side',"${i}:Trial$i") }
$peer=$null
$engineName='classic'
if($Examples -and $NeuralPackage){throw 'Only a Classic session can record examples'}
if($NeuralPackage -or $Examples){
    if($Baseline -or $ExpectedDamageOnly -or $Trace){throw 'Planner diagnostics require the internal test host'}
    $bin=(New-Item -ItemType Directory -Path "$root/host-$([guid]::NewGuid().ToString('N'))").FullName
    if($NeuralPackage){
        $engineName=Split-Path -Leaf (Get-Item -LiteralPath $NeuralPackage).FullName
        if($engineName -in 'classic','baseline','rollout'){throw 'Expected an external engine'}
        $pkg=(New-Item -ItemType Directory -Path "$bin/engines/$engineName").FullName
        $null=New-Item -ItemType Directory -Path "$pkg/models"
    }else{
        $Examples=[IO.Path]::GetFullPath($Examples)
        if((Test-Path -LiteralPath $Examples) -or (Test-Path -LiteralPath "$Examples.partial")){throw 'Expected a fresh example file'}
        $null=New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Examples)
    }
}else{
    $asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Solver)))
    $choose=$asm.GetType('Planner').GetMethod('Choose')
    $engine=[Activator]::CreateInstance($asm.GetType('SolverSession'))
    $engine.ExpectedDamageOnly=$ExpectedDamageOnly.IsPresent
}
# Strip only the optional probability column to replay the original planner
# with the exact same candidate generator. Compare up to 128 decisions
# after the game so the second search cannot consume the live time budget.
$distribution=',\d+:\d+(?:\|\d+:\d+)*(?=;)'
$probes=[Collections.Generic.List[string]]::new()
$rollouts=0
try {
    if($NeuralPackage -or $Examples){
        if($Examples){
            $refs=@('/define:COLLECT','/main:CampaignPeer','/r:System.IO.Compression.dll',"$repoRoot\src\*.cs","$repoRoot\neural\RecordClassic.cs")
        }else{
            Copy-Item -LiteralPath "$NeuralPackage/engine.json","$NeuralPackage/NeuralDemo.exe" -Destination $pkg
            Copy-Item -LiteralPath "$NeuralPackage/models/$Model" -Destination "$pkg/models"
            Copy-Item -LiteralPath $Solver -Destination "$bin\WesnothSolver.exe"
            $refs=@("/r:$bin\WesnothSolver.exe")
        }
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /optimize+ /codepage:65001 "/out:$bin\CampaignPeer.exe" @refs "$repoRoot\tests\CampaignPeer.cs"
        if($LASTEXITCODE){throw 'Campaign host build failed'}
        $info=[Diagnostics.ProcessStartInfo]::new("$bin\CampaignPeer.exe")
        $info.UseShellExecute=$false
        $info.CreateNoWindow=$true
        $info.RedirectStandardInput=$info.RedirectStandardOutput=$true
        $info.ArgumentList.Add($engineName)
        $info.ArgumentList.Add($(if($Examples){''}else{$Model}))
        if($Examples){$info.ArgumentList.Add("$Examples.partial")}
        $peer=[Diagnostics.Process]::Start($info)
        if($peer.StandardOutput.ReadLine() -cne "READY $engineName"){throw 'Unexpected campaign engine'}
    }
    $log=& $Game @opt 2>&1 | ForEach-Object {
        $line="$_"
        if($line -match '^WD\? (\d+(?:\.\d+)?) (.*)$'){
            $step=$matches[1]
            if($peer){
                $peer.StandardInput.WriteLine($matches[2])
                $pick=$peer.StandardOutput.ReadLine()
                if(!$pick){throw 'Campaign engine stopped'}
                $message=''
            }else{
                $pick=$engine.Reply($matches[2])
                $message=[string]$engine.Payload
            }
            if ($message.Contains('#')) { $rollouts++ }
            if ($Trace -and $probes.Count -lt 128 -and ($message.Contains(':') -or $message.Contains('#'))) { $probes.Add($message) }
            [IO.File]::WriteAllText("$addon/answer.txt","$step $pick`n")
        } else { $line }
    }
    $exitCode=$LASTEXITCODE
}finally{
    if($peer){
        $peer.StandardInput.Close()
        if(!$peer.WaitForExit(3000)){$peer.Kill();$peer.WaitForExit()}
        $peerExit=$peer.ExitCode
        $peer.Dispose()
    }
    if($NeuralPackage -or $Examples){
        $files=@("$bin/CampaignPeer.exe")
        if($NeuralPackage){$files+="$bin/WesnothSolver.exe","$pkg/NeuralDemo.exe"}
        foreach($item in $files){
            if(Test-Path -LiteralPath $item){Remove-Item -LiteralPath $item}
        }
    }
}
if(($NeuralPackage -or $Examples) -and $peerExit){throw 'Strict campaign session failed'}
$log | Set-Content "$root/game.log"
if ($Trace) {
    $changed=0
    foreach ($message in $probes) {
        $plain=if ($message.Contains('#')) { $message.Split('#')[0] } else { $message -replace $distribution,'' }
        if ($choose.Invoke($null,@($plain)) -ne $choose.Invoke($null,@($message))) { $changed++ }
    }
    Write-Host "Different choices on identical candidate lists: $changed of $($probes.Count)"
    $log | Where-Object {$_ -match '^(TRIAL |WD!)|error |WINNER|GAME_END'} | Select-Object -First 40 | Out-Host
}
$opening="TRIAL 1 $gold $enemyGold $id"
$objective=if ($heir) { 'TRIAL ESCAPED' } else { 'TRIAL DEATH Mal-Kevek' }
if ($exitCode -ne 0 -or $log -notcontains $opening -or $log -notcontains 'TRIAL READY' -or ($log -match ' error (scripting|engine|config|ai):')) {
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
    if ($line -match '^TRIAL STOP (.+)') {
        $stop=$Matches[1]
        if ($stop -eq 'late') { $timeouts++ }
        break
    }
    if ($line -match '^TRIAL (\d+) ') { $turn=[int]$Matches[1] }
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
# The scripted HttT exit ends the game without an ai/testing WINNER.
# Check the original victory block, both survivors and the engine stop.
$result=if ($stop -like 'peril *') { 'handoff' }
        elseif ($stop) { $stop }
        elseif ($heir -and $log -contains $objective -and ($log -match "GAME_END_TURN: $turn\s*$") -and
                !($log -match '^TRIAL (DEATH|DEFEAT)')) { 'victory' }
        elseif (!$heir -and ($log -cmatch 'ai/testing: WINNER: 1\b') -and $log -contains $objective) { 'victory' }
        elseif ($Turns -lt $limit -and $turn -eq $Turns -and !($log -match '^TRIAL DEATH ')) { 'cutoff' }
        elseif (($log -match '^TRIAL DEATH (Cylanna|Kai Krellis|Konrad|Delfador)') -or
                ($log -cmatch 'ai/testing: WINNER: 2\s*$') -or
                ($turn -eq $limit -and $log -contains 'TRIAL DEFEAT')) { 'defeat' }
        else { 'unresolved' }
if($Examples){
    if($skipped -or $timeouts -or !$steps -or $result -notin 'defeat','victory'){throw 'Incomplete campaign examples'}
    [IO.File]::Move("$Examples.partial",$Examples)
}
[pscustomobject]@{
    Scenario=$Scenario; Engine=$engineName; Label=$Label; Baseline=$Baseline.IsPresent; ExpectedDamageOnly=$ExpectedDamageOnly.IsPresent; Difficulty=$Difficulty; Seed=$Seed; Result=$result; Turn=$turn; Recruits=$recruits
    Rollouts=$rollouts; Steps=$steps; MaxOpeningMs=$maxOpening; MaxTurnMs=$maxTurn; MaxRegularMs=$maxMs; Timeouts=$timeouts; Skipped=$skipped
}
