param([switch]$Full,[switch]$SwitchOnly)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath "$PSScriptRoot/../.."
try {
    $null = New-Item -ItemType Directory -Path scratch -Force
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /codepage:65001 /platform:x64 /out:scratch\DesktopTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\DesktopTests.cs
    if ($LASTEXITCODE) { throw 'GUI test build failed' }
    $options = @()
    if ($Full) { $options += '-full' }
    if ($SwitchOnly) { $options += '-switch-only' }
    & .\scratch\DesktopTests.exe @options
    if ($LASTEXITCODE) { throw 'GUI smoke test failed' }
} finally { Pop-Location }
