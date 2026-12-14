#Requires -Version 7.2
# Ordinary single-process offline games, with private userdata and no add-ons.
param([string]$Game=$env:WESNOTH_EXE,[switch]$Compare,[switch]$Match,[switch]$Weapons,[switch]$Selection,
    [ValidateRange(4,16)][int]$Turns=6,[switch]$Animations,[switch]$Advance,[switch]$Recruit)
$ErrorActionPreference='Stop'
if(!$Game){$Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe'}
$Game=(Resolve-Path -LiteralPath $Game).Path
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$base=Join-Path $root ('scratch/stock-tests/'+[guid]::NewGuid().ToString('N'))

function Write-Race([string]$path,[bool]$combat,[bool]$level) {
    # Six parallel lanes cross two complete rows of forest. The fixtures
    # have no traits, other terrain costs or enemies in reach.
    $rows=foreach($y in 0..29) {
        $cells=foreach($x in 0..28) {
            if($x -eq 14 -and $y -eq 2){'1 Kh'}
            elseif($x -eq 14 -and $y -eq 27){'2 Kh'}
            elseif($y -in 8,9){'Gg^Fp'} else {'Gg'}
        }
        $cells -join ','
    }
    $map=$rows -join [Environment]::NewLine
    $i=0
    $roster=if($level){'Skeleton'}
        elseif($combat){'Dark Adept','Dark Adept','Spearman','Spearman','Skeleton Archer','Skeleton Archer'}
        else{'Heavy Infantryman','Spearman','Cavalryman','Elvish Fighter','Thief','Elvish Archer'}
    $actors=foreach($type in $roster) {
        $x=3+4*$i++
        $xp=if($level){38}else{0}
        @"
        [unit]
            id=runner$x
            type=$type
            experience=$xp
            random_traits=no
            x=$x
            y=5
        [/unit]
"@
    }
    $units=$actors -join [Environment]::NewLine
    $targets=if($combat){foreach($x in 3,7,11,15,19,23){
        $wound=if(!$level -and $x -eq 3){'hitpoints=1'}else{''}
        @"
        [unit]
            id=target$x
            type=Orcish Grunt
            $wound
            random_traits=no
            x=$x
            y=6
        [/unit]
"@
    }}
    $opponents=$targets -join [Environment]::NewLine
    @"
version="1.18.8"
campaign_type="multiplayer"
core="default"
label="Forest"
[carryover_sides]
    random_seed="000AB123"
    random_calls=0
[/carryover_sides]
[scenario]
    id=forest_test
    name="Forest"
    turns=10
    map_data="$map"
    [side]
        side=1
        type=Lieutenant
        controller=human
        canrecruit=yes
        team_name=one
        gold=0
$units
    [/side]
    [side]
        side=2
        type=Orcish Grunt
        controller=ai
        canrecruit=yes
        team_name=two
        gold=0
$opponents
    [/side]
[/scenario]
"@ |Set-Content -LiteralPath $path -Encoding utf8NoBOM
}

function Invoke-StockTest([string]$mode) {
    $dir=Join-Path $base $mode
    $null=New-Item -ItemType Directory -Path "$dir/saves","$dir/data/add-ons" -Force
    $opts=@('--wnoconsole','--nosound','--windowed','--resolution','1152x768',
        '--userdata-dir',('"{0}"' -f $dir),'--userconfig-dir',('"{0}"' -f $dir),'--usercache-dir',('"{0}/cache"' -f $dir))
    $prefs=@('turn_dialog=no')
    if($Animations -and $mode -like 'match*') {
        $opts[4]='1920x1080'
    } else {
        $opts+='--nodelay'
        $prefs+=@('turbo=yes','turbo_speed=16','show_combat=no','scroll_to_action=no')
    }
    if($mode -like 'match*' -or $mode -eq 'recruit'){
        $control=if($mode -eq 'match2'){$prefs+='locale="zh_CN"';'ai','human'}
            elseif($mode -eq 'recruit'){$prefs+='locale="en_US"';'ai','human'}
            else{'human','ai'}
        $opts+=@('--multiplayer','--era','era_default','--scenario','multiplayer_Hamlets',
            '--controller',('1:'+$control[0]),'--controller',('2:'+$control[1]),'--side','1:Loyalists','--side','2:Undead',
            '--rng-seed','32','--turns','24')
    }else{
        if($mode -eq 'advance-zh'){$prefs+='locale="zh_CN"'}
        if($mode -eq 'advance-en'){$prefs+='locale="en_US"'}
        Write-Race "$dir/saves/trial" ($mode -eq 'weapons' -or $mode -like 'advance-*') ($mode -like 'advance-*')
        $opts+=@('--load','trial')
    }
    $prefs|Set-Content "$dir/preferences"
    $p=Start-Process -FilePath $Game -WorkingDirectory (Split-Path $Game) -WindowStyle Normal -PassThru -ArgumentList $opts
    try {
        $clock=[Diagnostics.Stopwatch]::StartNew()
        while(!$p.HasExited -and $clock.Elapsed.TotalSeconds -lt 45) {
            $p.Refresh()
            if($p.MainWindowHandle -and (Get-ChildItem "$dir/saves/*.gz")){break}
            Start-Sleep -Milliseconds 300
        }
        Start-Sleep -Seconds 2
        if($p.HasExited){throw 'Offline game exited'}
        & "$base/StockTests.exe" $Game $mode $dir $p.Id $Turns
        if($LASTEXITCODE){throw "Failure in $mode"}
        if(Get-ChildItem "$dir/data/add-ons" -Force){throw 'Unexpected add-on'}
        if(Get-ChildItem "$dir/saves/WS*"){throw 'Leaked temporary save'}
        if($mode -eq 'weapons'){
            $save=Get-Item "$dir/saves/sample7.gz"
            $reader=[IO.StreamReader]::new([IO.Compression.GzipStream]::new($save.OpenRead(),[IO.Compression.CompressionMode]::Decompress))
            try { $replay=[regex]::Match($reader.ReadToEnd(),'(?s)\[replay\](.+?)\[/replay\]').Value }
            finally { $reader.Dispose() }
            $ids=foreach($a in [regex]::Matches($replay,'(?s)\[attack\](.*?)\[/attack\]')){
                [regex]::Match($a.Value,'(?m)^\s*weapon=(\d+)').Groups[1].Value
            }
            "Weapons in replay $($ids -join ',')"
            if(($ids -join ',') -ne '0,1,0,1,0,1'){throw 'Attack weapon does not match the requested order'}
        }
        if($mode -like 'match*'){
            $save=Get-ChildItem "$dir/saves/*.gz"|Sort-Object LastWriteTime -Descending|Select-Object -First 1
            $reader=[IO.StreamReader]::new([IO.Compression.GzipStream]::new($save.OpenRead(),[IO.Compression.CompressionMode]::Decompress))
            try { $replay=[regex]::Match($reader.ReadToEnd(),'(?s)\[replay\](.+?)\[/replay\]').Value }
            finally { $reader.Dispose() }
            if($replay -match 'wesnoth_solver_tick|\[(debug_lua|custom_command|lua)\]'){throw 'Unexpected replay action'}
            foreach($command in 'attack','recruit','move','end_turn'){
                if(!$replay.Contains("[$command]")){throw "Missing replay action $command"}
            }
            'PASS normal replay actions, no temporary saves or add-ons'
        }
    } finally {
        if(!$p.HasExited){$p.Kill();$p.WaitForExit()}
        $p.Dispose()
    }
}
Push-Location -LiteralPath $root
try {
    $null=New-Item -ItemType Directory -Path $base -Force
    $base
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ "/out:$base/StockTests.exe" /main:StockTests /r:System.Management.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll src\*.cs gui\*.cs tests\StockTests.cs
    if($LASTEXITCODE){throw 'Stock test build failed'}
    & "$base/StockTests.exe" $Game unit $base
    if($LASTEXITCODE){throw 'Stock unit tests failed'}
    if($Selection){Invoke-StockTest 'selection'}
    if($Recruit){Invoke-StockTest 'recruit'}
    if($Advance){foreach($mode in 'advance-en','advance-zh'){Invoke-StockTest $mode}}
    if($Weapons){Invoke-StockTest 'weapons'}
    if($Compare){foreach($mode in 'pixels','hybrid','simulation'){Invoke-StockTest $mode}}
    if($Match){foreach($mode in 'match1','match2'){Invoke-StockTest $mode}}
}finally{
    Pop-Location
    $testExe=Join-Path $base 'StockTests.exe'
    if(Test-Path -LiteralPath $testExe){Remove-Item -LiteralPath $testExe}
}
