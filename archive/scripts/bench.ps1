#Requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateRange(1,6)] [int] $Jobs = 1,
    [ValidateRange(1,2147483000)] [int] $Seed = 90531,
    [string[]] $Maps = @('basilisk','ruined'),
    [ValidateSet('baseline','rollout','search')] [string] $Policy = 'search',
    [ValidateSet('Loyalists','Rebels','Northerners','Undead','Knalgan','Drakes')]
    [string[]] $Enemies = @('Loyalists','Rebels','Northerners','Undead','Knalgan','Drakes'),
    [ValidateRange(1,500)] [int] $Turns = 60,
    [string] $Output = ('verification/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
$exe=(Resolve-Path -LiteralPath (Join-Path $repoRoot 'release/WesDuel.exe')).Path
$directory=(New-Item -ItemType Directory -Path $Output).FullName
$hash=(Get-FileHash -LiteralPath $exe).Hash
$hash | Set-Content -LiteralPath (Join-Path $directory 'sha256.txt')
$panel=foreach ($map in $Maps) {
    foreach ($enemy in $Enemies) {
        foreach ($side in 1,2) {
            [pscustomobject]@{map=$map;enemy=$enemy;side=$side;seed=$Seed;policy=$Policy.ToLowerInvariant();turns=$Turns}
        }
        $Seed++
    }
}
$panel | Export-Csv -LiteralPath (Join-Path $directory 'panel.csv') -NoTypeInformation
$rows=$panel | ForEach-Object -Parallel {
    $case=$_
    $log=Join-Path $using:directory "$($case.seed)-$($case.side).log"
    & $using:exe play --trace --map $case.map --enemy $case.enemy --side $case.side --seed $case.seed --turns $case.turns --policy $case.policy *> $log
    $exit=$LASTEXITCODE
    $line=Get-Content -LiteralPath $log -Tail 1
    $record=[ordered]@{file=[IO.Path]::GetFileName($log);exit=$exit;result='error'}
    if ($line -match '^RESULT (win|draw|loss|error) (.*)$') {
        $record.result=$Matches[1]
        foreach ($pair in $Matches[2].Split(' ')) {
            $k,$v=$pair -split '=',2
            $record[$k]=$v
        }
    }
    if ($exit -ne 0 -or [int]$record.teacher_actions -lt 1 -or [int]$record.over -gt 0 -or
        ($case.policy -eq 'baseline' -and [int]$record.rollout_inputs -ne 0)) {
        $record.result='error'
    }
    Write-Host "$($record.file) $($case.map) $($case.enemy) side=$($case.side) $($record.result)"
    [pscustomobject]$record
} -ThrottleLimit $Jobs
$rows | Sort-Object file | Export-Csv -LiteralPath (Join-Path $directory 'results.csv') -NoTypeInformation
$rows | Group-Object result | Select-Object Name,Count
if ($rows.Count -ne $panel.Count -or $rows.result -contains 'error' -or (Get-FileHash -LiteralPath $exe).Hash -ne $hash) {
    throw "Incomplete panel, engine errors or changed binary. Inspect $directory"
}
