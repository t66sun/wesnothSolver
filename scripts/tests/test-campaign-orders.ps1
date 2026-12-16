#Requires -Version 7
$ErrorActionPreference='Stop'
Push-Location -LiteralPath "$PSScriptRoot/../.."
try {
    $null=New-Item -Path scratch -ItemType Directory -Force
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    foreach ($name in 'HeirTests','SouthGuardTests') {
        & $compiler /nologo /optimize+ /platform:x64 /codepage:65001 "/main:$name" "/out:scratch\$name.exe" /r:System.IO.Compression.dll src\*.cs "tests\$name.cs"
        if ($LASTEXITCODE) { throw "Failed to build $name" }
        & "./scratch/$name.exe"
        if ($LASTEXITCODE) { throw "$name failed" }
    }
} finally { Pop-Location }
