#Requires -Version 7
param([Parameter(Mandatory)][string]$Directory,[ValidateRange(1,1000)][int]$Generations=200,
    [ValidateRange(4,60)][int]$Population=14,[ValidateRange(1,2147483647)][int]$Seed=903,
    [string]$Output=('scratch/fit-'+(Get-Date -Format 'yyyyMMdd-HHmmss')))
$ErrorActionPreference='Stop'
Push-Location -LiteralPath "$PSScriptRoot/../.."
try {
    $from=(Resolve-Path $Directory).Path
    if((Get-FileHash ./release/WesDuel.exe).Hash -ne (Get-Content "$from/sha256.txt")) {throw 'Use the capture build for replay'}
    $panel=Import-Csv "$from/panel.csv"
    foreach($case in $panel) {
        $file="$from/$($case.Map)-$($case.Seed)-$($case.Seat).frames"
        if(@(Get-Content $file).Count -ne [int]$case.Frames) {throw "Incomplete sample $file"}
    }
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /platform:x64 /optimize+ /out:scratch\Fit.exe /main:Trainer /r:System.IO.Compression.dll src\*.cs tests\Cma.cs tests\Fit.cs
    if($LASTEXITCODE) {throw 'Trainer compile failed'}
    $dir=(New-Item $Output -ItemType Directory).FullName
    & ./scratch/Fit.exe $from $dir $Generations $Population $Seed
    if($LASTEXITCODE) {throw 'CMA training failed'}
    Get-Content "$dir/centers.csv" -Tail 2
} finally { Pop-Location }
