#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]{0,47}$')][string]$RunName='neural-demo',
    [switch]$WithDesktop
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$dir=Join-Path $root "scratch/$RunName"
$pkg=Join-Path $dir 'engines/neural-demo'
$exe=Join-Path $pkg 'NeuralDemo.exe'
$model=Join-Path $pkg 'models/demo.wsnn'
& "$PSScriptRoot/build.ps1" -Package $pkg
& "$root/scripts/tests/test-neural.ps1" -Package $pkg

if(!(Test-Path -LiteralPath $model)){
    $work=Join-Path $dir ('training/'+[guid]::NewGuid().ToString('N'))
    & "$PSScriptRoot/collect.ps1" -Output "$work/hamlets" -Seed 32 -Turns 11
    & "$PSScriptRoot/collect.ps1" -Output "$work/ruined" -Seed 87 -Turns 11 -Map ruined -Side 2 -Faction Rebels -Enemy Drakes
    & "$PSScriptRoot/collect.ps1" -Output "$work/freelands" -Seed 36 -Turns 10 -Map freelands -Faction Loyalists -Enemy Undead
    & "$PSScriptRoot/collect.ps1" -Output "$work/validation" -Seed 71 -Turns 9 -Side 2 -Enemy Undead
    $files='hamlets','ruined','freelands' | ForEach-Object { "$work/$_/choices.jsonl" }
    $trial=Join-Path $work 'candidate.wsnn'
    & $exe --train $trial 30 261215 @files | Tee-Object -FilePath "$work/train.json"
    if($LASTEXITCODE){throw 'Training failed'}
    & $exe --evaluate $trial "$work/validation/choices.jsonl" | Tee-Object -FilePath "$work/validation.json"
    if($LASTEXITCODE){throw 'Validation failed'}
    Move-Item -LiteralPath $trial -Destination $model
} else {
    "Reusing $model. Choose a new -RunName to collect fresh games."
}
& "$root/scripts/tests/test-neural-host.ps1" -Package $pkg -WithDesktop:$WithDesktop
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /r:System.Windows.Forms.dll "/out:$dir\NeuralPractice.exe" "/win32icon:$root\gui\solver.ico" "$root\neural\Practice.cs"
if($LASTEXITCODE){throw 'Practice launcher build failed'}
"Practice window $dir\NeuralPractice.exe"
"Local model $model"
