#Requires -Version 7
param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference='Stop'
& "$PSScriptRoot/verify-vision.ps1" -Directory $Directory
$expected=Get-Content "$Directory/weights.txt"
$summary=foreach($match in (Import-Csv "$Directory/results.csv")) {
    $file="$Directory/$($match.Opponent)-$($match.Seed)-$($match.Side).log"
    $log=Get-Content -LiteralPath $file
    if($log[-1] -notmatch '^RESULT .*cli_peak_mb=([0-9.]+) .* policy=search ') { throw "Wrong policy in $file" }
    $peak=$Matches[1]
    if ($log[-1] -notmatch ' weights=([^ ]+) ') {throw "Unreported profile in $file"}
    $actual=$Matches[1].Split(',')
    $values=$expected.Split(',')
    if ($actual.Count -ne 6 -or $values.Count -ne 6) {throw "Invalid profile in $file"}
    for ($i=0;$i -lt 6;$i++) {
        if ([math]::Abs([double]$values[$i]-[double]$actual[$i]) -gt 1e-10) {throw "Wrong weights in $file"}
    }
    $depth=0; $positions=0; $replies=0; $samples=0; $changes=0; $count=0; $pending=$null
    foreach($line in $log) {
        if($line -match '^SEARCH budget=(\d+) depth=(\d+) expanded=(\d+) focus=(\d+) simulations=(\d+) elapsed=(\d+) prior=(\d+) pick=(\d+)(?: .*)?$') {
            if($pending -or [int]$Matches[2] -lt 1 -or [int]$Matches[8] -lt 1) {throw "Unexpected search trace in $file"}
            $pending=[int]$Matches[1]
            $depth=[Math]::Max($depth,[int]$Matches[2])
            $positions+=[int]$Matches[3]
            $replies+=[int]$Matches[4]
            $samples+=[int]$Matches[5]
            if($Matches[7] -ne $Matches[8]) { $changes++ }
            $count++
        } elseif ($line -match '^WD! \d+ \d+ (\d+) cli ') {
            if ($pending -and $pending -gt [int]$Matches[1]) {throw "Invalid deadline in $file"}
            $pending=$null
        }
    }
    if($pending -or !$count -or !$positions -or !$replies -or !$samples) {throw "Incomplete search evidence in $file"}
    $match | Select-Object *,@{n='Searches';e={$count}},@{n='MaxDepth';e={$depth}},@{n='Positions';e={$positions}},
        @{n='FocusSearches';e={$replies}},@{n='UCTSamples';e={$samples}},@{n='Changes';e={$changes}},@{n='PeakMiB';e={$peak}}
}
$summary | Export-Csv "$Directory/search.csv" -NoTypeInformation -UseQuotes AsNeeded
