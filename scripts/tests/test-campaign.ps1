#Requires -Version 7.0
param([string]$Game=$env:WESNOTH_EXE)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
if(!$Game) { $Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe' }
if(!(Test-Path -LiteralPath $Game)) {throw 'Specify the path to wesnoth.exe with -Game'}
$room=Join-Path $repoRoot ('scratch/campaign-tests/'+[guid]::NewGuid().ToString('N'))
$addon=Join-Path $room 'data/add-ons/WesDuel'
$null=New-Item -Path $addon -ItemType Directory -Force
Copy-Item "$repoRoot/src/*.lua","$repoRoot/tests/campaign-test.lua" -Destination $addon
(Get-Content "$repoRoot/src/ai.cfg" -Raw).Replace('bot.lua','campaign-test.lua') | Set-Content "$addon/ai.cfg"
$opts=@('--wnoconsole','--no-log-to-file','--nogui','--nodelay','--nosound','--exit-at-end',
    '--multiplayer','--era','era_default','--scenario','multiplayer_Ruined_Passage',
    '--userdata-dir',$room,'--userconfig-dir',$room,'--usercache-dir',"$repoRoot/scratch/campaign-tests/cache",
    '--turns','1','--controller','1:ai','--controller','2:ai','--side','1:Loyalists','--side','2:Undead',
    '--parm','1:fog:no','--parm','2:fog:no','--rng-seed','17','--ai-config','1:~add-ons/WesDuel/ai.cfg')
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$repoRoot/release/WesnothSolver.exe"))
$engine=[Activator]::CreateInstance($assembly.GetType('SolverSession'))
$log=@(& $Game @opts 2>&1 | ForEach-Object {
    if("$_" -match '^WD\? (\d+(?:\.\d+)?) (.*)$'){
        $step=$matches[1]
        $answer=$engine.Reply($matches[2])
        [IO.File]::WriteAllText("$addon/answer.txt","$step $answer`n")
    } else { "$_" }
})
$code=$LASTEXITCODE
$log | Set-Content "$room/test.log"
$log | Where-Object {$_ -match '^CAMPAIGN |error (scripting|lua)'}
if ($code -ne 0 -or $log -notcontains 'CAMPAIGN DONE' -or ($log -match 'CAMPAIGN FAIL|error (scripting|lua)')) {
    throw "Campaign checks failed. See $room/test.log"
}
