#Requires -Version 7
param([string]$Game=$env:WESNOTH_EXE)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
if(!$Game) { $Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe' }
$gui=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$repoRoot/release/WesnothSolver.exe"))
foreach($shroud in 'no','yes'){
    $dir=Join-Path $repoRoot ('scratch/visibility-tests/'+[guid]::NewGuid().ToString('N'))
    $addon=Join-Path $dir 'data/add-ons/WesDuel'
    $null=New-Item -Path $addon -ItemType Directory -Force
    foreach ($resource in $gui.GetManifestResourceNames() | Where-Object { $_.EndsWith('.lua') }) {
        $stream=$gui.GetManifestResourceStream($resource)
        $out=[IO.File]::Create((Join-Path $addon $resource))
        try { $stream.CopyTo($out) } finally { $stream.Dispose(); $out.Dispose() }
    }
    Copy-Item "$repoRoot/tests/vision-test.lua" -Destination $addon
    (Get-Content "$repoRoot/src/ai.cfg" -Raw).Replace('bot.lua','vision-test.lua') | Set-Content "$addon/ai.cfg"
    $engine=$null
    $opts=@('--wnoconsole','--no-log-to-file','--nogui','--nodelay','--nosound','--exit-at-end',
        '--multiplayer','--era','era_default','--scenario','multiplayer_Hamlets',
        '--userdata-dir',$dir,'--userconfig-dir',$dir,'--usercache-dir',"$dir/cache",
        '--turns','1','--controller','1:ai','--controller','2:ai','--side','1:Loyalists','--side','2:Undead',
        '--parm','1:fog:yes','--parm',"1:shroud:$shroud",'--ai-config','1:~add-ons/WesDuel/ai.cfg')
    $log=@(& $Game @opts 2>&1 | ForEach-Object {
        if("$_" -match '^WD\? (\d+(?:\.\d+)?) (.*)$'){
            $step=$matches[1]
            if($step -eq '1'){$engine=[Activator]::CreateInstance($gui.GetType('SolverSession'))}
            $answer=$engine.Reply($matches[2])
            [IO.File]::WriteAllText("$addon/answer.txt","$step $answer`n")
        } else { "$_" }
    })
    $code=$LASTEXITCODE
    $log | Set-Content "$dir/test.log"
    $expected=($shroud -eq 'yes').ToString().ToLowerInvariant()
    $log | Where-Object {$_ -match '^VISION |error (scripting|lua)'}
    if($log -notcontains '__SESSION__ STOP human') { throw 'Live adapter failed to reject an AI-controlled turn' }
    if($code -ne 0 -or $log -notcontains "VISION PASS $expected" -or ($log -match 'VISION FAIL|error (scripting|lua)')){
        throw "Visibility checks failed. See $dir/test.log"
    }
}
