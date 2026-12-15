#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Data,
    [Parameter(Mandatory)][string]$Output,
    [string]$Package="$PSScriptRoot/../../scratch/neural-hamlets/engines/neural-hamlets",
    [string]$Game=$env:WESNOTH_EXE,
    [switch]$Collect
)
$ErrorActionPreference='Stop'
$exe=Join-Path $Package 'NeuralDemo.exe'
$features=& $exe --schema | ConvertFrom-Json
if($LASTEXITCODE -or $features.id -ne 'wesnoth.action.v2'){throw 'Build the tactical engine first'}
# The stock runs are the Undead subset of a larger multi-faction sweep.
$train=1..10+13..14+29..46+49..50+61..62
if($Collect){
    $Data=(New-Item -ItemType Directory -Path $Data).FullName
    foreach($i in ($train+25+26)){
        $turns=if($i -le 28){22}else{33}
        $seed=11300+$i
        & "$PSScriptRoot/collect.ps1" -Output "$Data/teacher/seed-$seed" -Game $Game -Seed $seed -Turns $turns `
            -Faction Undead -Enemy Undead -Side (1+($i-1)%2)
    }
    & "$PSScriptRoot/../benchmarks/bench-neural.ps1" -Game $Game -Collect -Output "$Data/selfplay" `
        -Seeds (13101..13112) -Turns 18
}
$teacher=$train | ForEach-Object {(Get-Item -LiteralPath "$Data/teacher/seed-$($_+11300)/choices.jsonl").FullName}
$mirror=13101..13110 | ForEach-Object {(Get-Item -LiteralPath "$Data/selfplay/$_-1/choices.jsonl").FullName}
$validation=11325,11326 | ForEach-Object {(Get-Item -LiteralPath "$Data/teacher/seed-$_/choices.jsonl").FullName}
$heldOut=13111,13112 | ForEach-Object {(Get-Item -LiteralPath "$Data/selfplay/$_-1/choices.jsonl").FullName}
$files=@($teacher)+@($mirror)
$dir=(New-Item -ItemType Directory -Path $Output).FullName
$model=Join-Path $dir 'hamlets.wsnn'
& $exe --train $model 10 3418 @files | Tee-Object -FilePath "$dir/train.json"
if($LASTEXITCODE){throw 'Training failed'}
& $exe --evaluate $model @validation | Tee-Object -FilePath "$dir/stock.json"
if($LASTEXITCODE){throw 'Stock validation failed'}
& $exe --evaluate $model @heldOut | Tee-Object -FilePath "$dir/mirror.json"
if($LASTEXITCODE){throw 'Mirror validation failed'}
Get-FileHash -LiteralPath $model
