#Requires -Version 7.2
# Local, offline Hamlets with a visible client. No server or shared profile.
param([string]$Game=$env:WESNOTH_EXE)
$ErrorActionPreference='Stop'
if(!$Game){ $Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe' }
$Game=(Resolve-Path -LiteralPath $Game).Path
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$room=Join-Path $root ('scratch/multiplayer-tests/'+[guid]::NewGuid().ToString('N'))
function Read-TestLog($dir){
    $log=Get-ChildItem "$dir/logs/*.out.log" -ErrorAction SilentlyContinue | Select-Object -First 1
    if(!$log){return ''}
    $reader=[IO.StreamReader]::new([IO.File]::Open($log.FullName,'Open','Read','ReadWrite'))
    try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Confirm-TestDialog($process){
    $process.Refresh()
    $owner=0
    $handle=$process.MainWindowHandle
    if($process.HasExited -or ![MapTestWindow]::GetWindowThreadProcessId($handle,[ref]$owner) -or
        $owner -ne $process.Id){ throw 'Wrong test window' }
    $null=[MapTestWindow]::PostMessage($handle,256,13,1835009)
    Start-Sleep -Milliseconds 60
    $null=[MapTestWindow]::PostMessage($handle,257,13,-1071906815)
    Start-Sleep -Milliseconds 500
}

Push-Location -LiteralPath $root
$gameProcess=$null
try {
    "Offline multiplayer test in $room"
    $gui=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root/release/WesnothSolver.exe"))
    $profile=$gui.GetType('MultiplayerProfile')
    $flags=[Reflection.BindingFlags]'Static,NonPublic'
    $dir=$profile.GetMethod('Root',$flags).Invoke($null,@([string]"$room/settings.txt"))
    $launch=$profile.GetMethod('Prepare',$flags).Invoke($null,@($dir))
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /codepage:65001 /platform:x64 /out:scratch\LiveTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\LiveTests.cs
    if($LASTEXITCODE){throw 'Build of multiplayer test driver failed'}
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class MapTestWindow {
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,int msg,IntPtr key,IntPtr data);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
}
'@
    '1'|Set-Content "$room/settings.txt.multiplayer"
    @("turbo=yes","turbo_speed=16","show_combat=no","scroll_to_action=no","turn_dialog=no") |
        Set-Content "$dir/preferences"
    $options=@('--wnoconsole','--nosound','--windowed','--resolution','1152x768','--nodelay',
        '--multiplayer','--era','era_default','--scenario','multiplayer_Hamlets',
        '--controller','1:ai','--controller','2:human','--side','1:Undead','--side','2:Loyalists',
        '--rng-seed','32','--turns','24',$launch)
    $gameProcess=Start-Process -FilePath $Game -WorkingDirectory (Split-Path $Game) -WindowStyle Normal -PassThru -ArgumentList $options
    for($i=0;$i -lt 100;$i++){
        if($gameProcess.HasExited){throw 'Test game exited'}
        if((Read-TestLog $dir) -match 'WSMP CLIENT 1'){break}
        Start-Sleep -Milliseconds 200
    }
    if($i -eq 100){throw 'Client not loaded'}
    Start-Sleep -Seconds 4
    Confirm-TestDialog $gameProcess
    Start-Sleep -Seconds 2
    & ./scratch/LiveTests.exe $gameProcess.Id --multiplayer $room
    if($LASTEXITCODE){throw 'Multiplayer UI test failed'}
    $log=Read-TestLog $dir
    if($log -match ' STOP lua| LATE '){throw 'Lua or decision failure'}
    foreach($action in 'recruit','move','attack','end'){
        $count=[regex]::Matches($log," WD! \d+ \d+ \d+ cli \d+ $action ").Count
        if(!$count){throw "Missing action $action"}
        "PASS $action ($count)"
    }
    $save=Get-ChildItem "$dir/saves/*.gz"|Sort-Object LastWriteTime -Descending|Select-Object -First 1
    $reader=[IO.StreamReader]::new([IO.Compression.GzipStream]::new($save.OpenRead(),[IO.Compression.CompressionMode]::Decompress))
    try { $replay=[regex]::Match($reader.ReadToEnd(),'(?s)\[replay\](.+?)\[/replay\]').Value }
    finally { $reader.Dispose() }
    if($replay -notmatch '\[attack\]' -or $replay -match 'wesnoth_solver_tick|\[(debug_lua|custom_command|lua)\]'){
        throw 'Unexpected replay action stream'
    }
    'PASS standard multiplayer replay actions'
} finally {
    if($gameProcess){
        if(!$gameProcess.HasExited){ $gameProcess.Kill(); $gameProcess.WaitForExit() }
        $gameProcess.Dispose()
    }
    Pop-Location
}
