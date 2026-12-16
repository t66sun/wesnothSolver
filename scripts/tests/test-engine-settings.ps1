#Requires -Version 7.2
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$dir=Join-Path $root ('scratch/engine-settings/'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path "$dir/engines/probe/models" -Force
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location $dir
try {
    & $compiler /nologo /platform:x64 /codepage:65001 /out:SettingsTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll "$root\tests\EngineSettingsTests.cs"
    if($LASTEXITCODE){throw 'Settings test build failed'}
    & $compiler /nologo /platform:x64 /out:engines\probe\Probe.exe "$root\tests\EngineProbe.cs"
    if($LASTEXITCODE){throw 'Peer build failed'}
    '{"protocol":1,"name":"Test Engine","author":"Test Lab","version":"1.0","command":"Probe.exe"}' |Set-Content engines/probe/engine.json
    'fixture'|Set-Content engines/probe/models/test.bin
    & .\SettingsTests.exe "$root\release\WesnothSolver.exe"
    if($LASTEXITCODE -or (Test-Path engines/probe/started)){throw 'Settings failed or browsing launched a process'}
    $dir
} finally {
    Pop-Location
    foreach($file in 'SettingsTests.exe','engines/probe/Probe.exe'){
        if(Test-Path -LiteralPath "$dir/$file"){Remove-Item -LiteralPath "$dir/$file"}
    }
}
