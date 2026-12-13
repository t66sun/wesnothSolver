#Requires -Version 7
$ErrorActionPreference='Stop'
Push-Location -LiteralPath "$PSScriptRoot/../.."
try {
    $null=New-Item -Path scratch -ItemType Directory -Force
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /optimize+ /platform:x64 /main:HorizonTests /out:scratch\HorizonTests.exe /r:System.IO.Compression.dll src\*.cs tests\HorizonTests.cs
    if($LASTEXITCODE){throw 'Build failed'}
    & ./scratch/HorizonTests.exe
    if($LASTEXITCODE){throw 'Simulation tests failed'}
} finally { Pop-Location }
