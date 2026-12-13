#Requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateRange(1,4)][int]$Jobs=2,
    [ValidateRange(1,2147483643)][int]$Seed=261213,
    [ValidateSet('search','rollout','baseline')][string]$Policy='search',
    [string]$Weights='',
    [string]$Output=('scratch/vision-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
if($Policy -ne 'search' -and $Weights) { throw 'Weight overrides require the search policy' }
$Policy=$Policy.ToLowerInvariant()
$exe=(Resolve-Path "$repoRoot/release/WesDuel.exe").Path
$dir=(New-Item -ItemType Directory -Path $Output).FullName
$hash=(Get-FileHash $exe).Hash
$hash | Set-Content "$dir/sha256.txt"
$weightArgs=if($Weights) { @('--weights',$Weights) } else { @() }
if ($Policy -ne 'search') { $Weights='none' }
if(!$Weights) { $Weights=Get-Content "$repoRoot/verification/duel-weights.txt" }
$Weights | Set-Content "$dir/weights.txt"
# Five mirrored faction pairs. Give each opponent the same starting
# conditions, with a separate choice of fog because native RCA ignores it.
$panel=foreach ($faction in 'Loyalists','Rebels','Northerners','Undead','Drakes') {
    foreach ($side in 1,2) {
        foreach ($opponent in 'teacher','default') {
            $vision=if ($opponent -eq 'teacher') {'fog'} else {'open'}
            [pscustomobject]@{opponent=$opponent;vision=$vision;faction=$faction;side=$side;seed=$Seed;policy=$Policy}
        }
    }
    $Seed++
}
$panel | Export-Csv "$dir/panel.csv" -NoTypeInformation
$panel | ForEach-Object -Parallel {
    $case=$_
    $options=$using:weightArgs
    $file=Join-Path $using:dir "$($case.opponent)-$($case.seed)-$($case.side)"
    & $using:exe play --map hamlets --policy $case.policy --vision $case.vision --opponent $case.opponent --faction $case.faction --enemy $case.faction --seed $case.seed --side $case.side --turns 60 @options --trace *> "$file.log"
    $LASTEXITCODE | Set-Content "$file.exit"
    Write-Host "$($case.opponent) $($case.faction) side=$($case.side) $(Get-Content "$file.log" -Tail 1)"
} -ThrottleLimit $Jobs
if ((Get-FileHash $exe).Hash -ne $hash) {throw 'The program changed during the benchmark'}
& "$PSScriptRoot/verify-vision.ps1" -Directory $dir
