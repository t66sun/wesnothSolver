#Requires -Version 7.2
[CmdletBinding()]
param([string]$Package="$PSScriptRoot/../../scratch/neural-demo/engines/neural-demo",
      [switch]$WithDesktop)
$ErrorActionPreference='Stop'
$Package=(Resolve-Path -LiteralPath $Package).Path
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$run=Join-Path $root ('scratch/neural-host/'+[guid]::NewGuid().ToString('N'))
$pkg=(New-Item -ItemType Directory -Path "$run/engines/neural-demo").FullName
$null=New-Item -ItemType Directory -Path "$pkg/models"
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location $run
try {
    foreach($name in 'engine.json','NeuralDemo.exe','models/demo.wsnn'){
        Copy-Item -LiteralPath "$Package/$name" -Destination "$pkg/$name"
    }
    Copy-Item -LiteralPath "$root/release/WesDuel.exe" -Destination $run
    $list=& .\WesDuel.exe engines
    if($LASTEXITCODE -or !($list -match '^neural-demo\s+Neural Demo \(C\+\+\).+demo\.wsnn$')){
        throw "Missing package or model in $list"
    }
    'PASS passive discovery of Neural Demo and demo.wsnn'
    & $compiler /nologo /platform:x64 /optimize+ /codepage:65001 /out:StockPeer.exe /main:StockPeer /r:System.Management.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll "$root\src\*.cs" "$root\gui\*.cs" "$root\tests\StockPeer.cs"
    if($LASTEXITCODE){throw 'Stock adapter test build failed'}
    & .\StockPeer.exe neural-demo demo.wsnn
    if($LASTEXITCODE){throw 'Stock adapter test failed'}
    $trace=& .\WesDuel.exe play --engine neural-demo --model demo.wsnn --strict-engine --map hamlets --seed 203 --turns 8 --opponent default --trace 2>&1
    $code=$LASTEXITCODE
    $trace | Set-Content -LiteralPath "$run/cli.log" -Encoding utf8NoBOM
    foreach($kind in 'recruit','move','end'){
        if(!($trace -match "^WD! .* cli \d+ $kind\b")){throw "Missing $kind in $run/cli.log"}
    }
    if($code -or !($trace -match '^RESULT (win|draw|loss) .*over=0 .*engine=neural-demo active=neural-demo engine_fallback=0 skipped=0$')){
        throw "Neural match failed in $run/cli.log"
    }
    $trace | Select-Object -Last 1
    if($WithDesktop){
        & $compiler /nologo /platform:x64 /codepage:65001 /out:SettingsTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll "$root\tests\EngineSettingsTests.cs"
        if($LASTEXITCODE){throw 'Settings test build failed'}
        & .\SettingsTests.exe "$root\release\WesnothSolver.exe" 'Neural Demo (C++)' demo.wsnn neural-demo
        if($LASTEXITCODE){throw 'Desktop selection or practice failed'}
    }
    "Logs $run"
} finally {
    Pop-Location
    foreach($file in 'WesDuel.exe','StockPeer.exe','SettingsTests.exe','engines/neural-demo/NeuralDemo.exe'){
        if(Test-Path -LiteralPath "$run/$file"){Remove-Item -LiteralPath "$run/$file"}
    }
}
