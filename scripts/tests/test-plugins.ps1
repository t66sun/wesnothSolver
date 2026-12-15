#Requires -Version 7.2
param([string]$Directory="$PSScriptRoot/../../release",[switch]$WithGame)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$dir=Join-Path $root ('scratch/plugin-tests/'+[guid]::NewGuid().ToString('N'))
$null=New-Item -Path "$dir/engines/probe/models","$dir/engines/broken","$dir/engines/escape" -ItemType Directory -Force
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Copy-Item -LiteralPath "$Directory/WesDuel.exe" -Destination $dir
Push-Location $dir
try{
    & $compiler /nologo /platform:x64 /out:engines\probe\Probe.exe "$root\tests\EngineProbe.cs"
    if($LASTEXITCODE){throw 'Could not build protocol test peer'}
    '{"protocol":1,"name":"Fixture","command":"Probe.exe","version":"1","author":"Tests"}' |
        Set-Content engines/probe/engine.json -Encoding utf8NoBOM
    'data'|Set-Content engines/probe/models/test.bin
    'not valid'|Set-Content engines/broken/engine.json
    '{"protocol":1,"name":"Illegal","command":"../probe/Probe.exe"}'|Set-Content engines/escape/engine.json
    $list=& .\WesDuel.exe engines 2>&1
    if($LASTEXITCODE -or !($list -match '^probe\s+Fixture') -or !($list -match '^classic\s') -or
        ($list -match '^(escape|broken)\s') -or (Test-Path engines/probe/started)){
        throw "Bad discovery $list"
    }
    'PASS passive discovery, malformed packages and path traversal'
    & $compiler /nologo /platform:x64 /out:PluginTests.exe /r:WesDuel.exe "$root\tests\PluginTests.cs"
    if($LASTEXITCODE){throw 'Could not build plugin contract test'}
    & .\PluginTests.exe
    if($LASTEXITCODE){throw 'Plugin contract failed'}
    foreach($bad in @('--engine missing','--engine escape','--engine probe --model missing','--engine probe --policy search')){
        $options=$bad.Split(' ')
        $null=& .\WesDuel.exe play @options 2>&1
        if($LASTEXITCODE -ne 2){throw "Failed to reject $bad"}
    }
    if($WithGame){
        & $compiler /nologo /platform:x64 /optimize+ /codepage:65001 /out:StockPeer.exe /main:StockPeer /r:System.Management.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll "$root\src\*.cs" "$root\gui\*.cs" "$root\tests\StockPeer.cs"
        if($LASTEXITCODE){throw 'Stock engine build failed'}
        & .\StockPeer.exe
        if($LASTEXITCODE){throw 'Stock engine test failed'}
        'live'|Set-Content engines/probe/mode
        $trace=& .\WesDuel.exe play --trace --map hamlets --turns 2 --opponent default --engine probe --model test.bin --strict-engine 2>&1
        if($LASTEXITCODE -or !($trace -match '^WD! .* move ') -or !($trace -match 'engine=probe active=probe engine_fallback=0 skipped=0')){
            throw "External move failed $($trace|Select-Object -Last 2)"
        }
        'PASS live CLI external move'
        foreach($mode in 'end','invalid'){
            $mode|Set-Content engines/probe/mode
            $line=& .\WesDuel.exe play --quiet --map hamlets --turns 2 --opponent default --engine probe --model test.bin
            $expected=if($mode -eq 'end'){'engine=probe active=probe engine_fallback=0'}else{'engine=probe active=classic engine_fallback=1'}
            if($LASTEXITCODE -or $line -notmatch $expected -or $line -notmatch 'over=0 .*skipped=0$'){
                throw "Unexpected $mode result $line"
            }
            "PASS live CLI $mode $expected"
        }
    }
}finally{
    Pop-Location
    foreach($file in 'WesDuel.exe','PluginTests.exe','StockPeer.exe','engines/probe/Probe.exe'){
        if(Test-Path -LiteralPath "$dir/$file"){Remove-Item -LiteralPath "$dir/$file"}
    }
}
