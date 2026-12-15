#Requires -Version 7.0
param([string]$Game=$env:WESNOTH_EXE)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
if(!$Game) { $Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe' }
if(!(Test-Path -LiteralPath $Game)) {throw 'Specify the path to wesnoth.exe with -Game'}
$room=Join-Path $repoRoot ('scratch/fortune-tests/'+[guid]::NewGuid().ToString('N'))
$addon=Join-Path $room 'data/add-ons/WesDuel'
$null=New-Item -Path $addon -ItemType Directory -Force
Copy-Item "$repoRoot/gui/fortune.lua","$repoRoot/tests/fortune-test.lua" -Destination $addon
(Get-Content "$repoRoot/src/ai.cfg" -Raw).Replace('bot.lua','fortune-test.lua') | Set-Content "$addon/ai.cfg"
$opts=@('--wnoconsole','--no-log-to-file','--nogui','--nodelay','--nosound','--exit-at-end',
    '--multiplayer','--era','era_default','--scenario','multiplayer_Ruined_Passage',
    '--userdata-dir',$room,'--userconfig-dir',$room,'--usercache-dir',"$repoRoot/scratch/fortune-tests/cache",
    '--turns','1','--controller','1:ai','--controller','2:ai','--side','1:Loyalists','--side','2:Undead',
    '--parm','1:fog:no','--parm','2:fog:no','--rng-seed','17','--ai-config','1:~add-ons/WesDuel/ai.cfg')
$log=@(& $Game @opts 2>&1 | ForEach-Object { "$_" })
$code=$LASTEXITCODE
$log | Set-Content "$room/test.log"
$log | Where-Object {$_ -match '^FORTUNE |error (scripting|lua)'}
if ($code -ne 0 -or !($log -match '^FORTUNE DONE ') -or ($log -match 'FORTUNE FAIL|error (scripting|lua)')) {
    throw "Fortune checks failed. See $room/test.log"
}
