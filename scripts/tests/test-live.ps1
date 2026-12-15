param([Parameter(Mandatory)][int]$GameId,
      [ValidateSet('SameTurn','DuringWait','AfterWait')][string]$Reconnect)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath "$PSScriptRoot/../.."
try {
    $game=Get-Process -Id $GameId
    if ($game.ProcessName -ne 'wesnoth' -or !$game.MainWindowHandle -or
        @(Get-Process -Name wesnoth).Count -ne 1) {
        throw 'Provide the PID of the single visible Wesnoth test game, on a local human turn.'
    }
    $null=New-Item -ItemType Directory -Path scratch -Force
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /codepage:65001 /platform:x64 /out:scratch\LiveTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\LiveTests.cs
    if ($LASTEXITCODE) { throw 'Live test build failed' }
    $options=@()
    if($Reconnect) { $options+=$Reconnect.ToLowerInvariant() }
    & .\scratch\LiveTests.exe $GameId @options
    if ($LASTEXITCODE) { throw 'Live test failed' }
} finally { Pop-Location }
