#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [string]$Game=$env:WESNOTH_EXE,
    [ValidateRange(1,60)][int]$Turns=8,
    [int]$Seed=32,
    [ValidateRange(1,2)][int]$Side=1,
    [string]$Map='hamlets',[string]$Faction='Undead',[string]$Enemy='Loyalists'
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$dir=(New-Item -ItemType Directory -Path $Output).FullName
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$hostFile=Join-Path $dir 'RecordClassic.exe'
$partial=Join-Path $dir 'choices.partial'
$assets=Get-Item "$root/src/*.cfg","$root/src/*.lua" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
try {
    & $compiler /nologo /optimize+ /platform:x64 /codepage:65001 /main:RecordClassic "/out:$hostFile" /r:System.IO.Compression.dll @assets "$root\src\*.cs" "$root\neural\RecordClassic.cs"
    if($LASTEXITCODE){throw 'Recorder build failed'}
    $options=@('play','--map',$Map,'--seed',$Seed,'--side',$Side,'--faction',$Faction,
               '--enemy',$Enemy,'--turns',$Turns,'--opponent','default','--vision','fog','--quiet')
    if($Game){$options+=@('--wesnoth',$Game)}
    $log=& $hostFile $partial @options
    $log | Set-Content -LiteralPath "$dir/game.log" -Encoding utf8NoBOM
    $log
    if($LASTEXITCODE -or !($log -match '^RESULT (win|loss|draw) .*over=0 .*skipped=0$')){
        throw "Incomplete demonstration. See $dir/game.log"
    }
    Move-Item -LiteralPath $partial -Destination "$dir/choices.jsonl"
} finally {
    if(Test-Path -LiteralPath $hostFile){Remove-Item -LiteralPath $hostFile}
}
