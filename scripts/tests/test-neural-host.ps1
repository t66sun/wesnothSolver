#Requires -Version 7.2
[CmdletBinding()]
param([string]$Package,
      [switch]$WithDesktop,[switch]$Tactics,[switch]$Deep,[switch]$Value)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$run=Join-Path $root ('scratch/neural-host/'+[guid]::NewGuid().ToString('N'))
$id=if($Value){'neural-value'}elseif($Deep){'neural-arena'}elseif($Tactics){'neural-hamlets'}else{'neural-demo'}
if(!$Package){$Package="$root/scratch/$id/engines/$id"}
$Package=(Resolve-Path -LiteralPath $Package).Path
$model=if($Value){'value.wsnn'}elseif($Deep){'arena.wsnn'}elseif($Tactics){'hamlets.wsnn'}else{'demo.wsnn'}
$label=if($Value){'Neural Value (C++)'}elseif($Deep){'Neural Arena (C++)'}elseif($Tactics){'Neural Hamlets (C++)'}else{'Neural Demo (C++)'}
$pkg=(New-Item -ItemType Directory -Path "$run/engines/$id").FullName
$null=New-Item -ItemType Directory -Path "$pkg/models"
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location $run
try {
    foreach($name in 'engine.json','NeuralDemo.exe',"models/$model"){
        Copy-Item -LiteralPath "$Package/$name" -Destination "$pkg/$name"
    }
    Copy-Item -LiteralPath "$root/release/WesDuel.exe" -Destination $run
    $list=& .\WesDuel.exe engines
    if($LASTEXITCODE -or !($list -match ("^$id\s+"+[regex]::Escape($label)+'.+'+[regex]::Escape($model)+'$'))){
        throw "Missing package or model in $list"
    }
    "PASS passive discovery of $label and $model"
    & $compiler /nologo /platform:x64 /optimize+ /codepage:65001 /out:StockPeer.exe /main:StockPeer /r:System.Management.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll "$root\src\*.cs" "$root\gui\*.cs" "$root\tests\StockPeer.cs"
    if($LASTEXITCODE){throw 'Stock adapter test build failed'}
    & .\StockPeer.exe $id $model
    if($LASTEXITCODE){throw 'Stock adapter test failed'}
    $trace=& .\WesDuel.exe play --engine $id --model $model --strict-engine --map hamlets --seed 203 --turns 8 --opponent default --trace 2>&1
    $code=$LASTEXITCODE
    $trace | Set-Content -LiteralPath "$run/cli.log" -Encoding utf8NoBOM
    foreach($kind in 'recruit','move','end'){
        if(!($trace -match "^WD! .* cli \d+ $kind\b")){throw "Missing $kind in $run/cli.log"}
    }
    if($code -or !($trace -match "^RESULT (win|draw|loss) .*over=0 .*engine=$id active=$id engine_fallback=0 skipped=0$")){
        throw "Neural match failed in $run/cli.log"
    }
    $trace | Select-Object -Last 1
    if($WithDesktop){
        & $compiler /nologo /platform:x64 /codepage:65001 /out:SettingsTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll "$root\tests\EngineSettingsTests.cs"
        if($LASTEXITCODE){throw 'Settings test build failed'}
        & .\SettingsTests.exe "$root\release\WesnothSolver.exe" $label $model $id
        if($LASTEXITCODE){throw 'Desktop selection or practice failed'}
    }
    "Logs $run"
} finally {
    Pop-Location
    foreach($file in 'WesDuel.exe','StockPeer.exe','SettingsTests.exe',"engines/$id/NeuralDemo.exe"){
        if(Test-Path -LiteralPath "$run/$file"){Remove-Item -LiteralPath "$run/$file"}
    }
}
