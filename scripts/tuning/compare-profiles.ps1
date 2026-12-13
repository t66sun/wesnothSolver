#Requires -Version 7
param([Parameter(Mandatory)][string]$Weights,
    [string]$Control=(Get-Content "$PSScriptRoot/../../verification/duel-weights.txt"),
    [string]$Output=('scratch/profiles-'+(Get-Date -Format 'yyyyMMdd-HHmmss')),
    [ValidateRange(1,4)][int]$Jobs=2,[ValidateRange(1,2100000000)][int]$Seed=294701)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
$exe=(Resolve-Path "$repoRoot/release/WesDuel.exe").Path
$dir=(New-Item $Output -ItemType Directory).FullName
$hash=(Get-FileHash $exe).Hash
$hash|Set-Content "$dir/sha256.txt"
$panel=foreach($i in 0..5) {
    $map=@('ruined','freelands','hamlets')[$i%3]
    $faction=@('Undead','Drakes','Rebels','Northerners','Loyalists','Knalgan')[$i]
    foreach($side in 1,2) {
        foreach($arm in 'current','candidate') {
            [pscustomobject]@{Arm=$arm;Seed=$Seed+$i;Map=$map;Faction=$faction;Side=$side;
                Opponent=$(if($i -in 2,3){'teacher'}else{'default'});Vision=$(if($i -in 2,3){'fog'}else{'open'});
                Profile=$(if($arm -eq 'current'){$Control}else{$Weights})}
        }
    }
}
$panel|Export-Csv "$dir/panel.csv" -NoTypeInformation
$r=$panel|ForEach-Object -Parallel {
    $ErrorActionPreference='Stop'
    $case=$_
    $file="$using:dir/$($case.Arm)-$($case.Seed)-$($case.Side).log"
    & $using:exe play --map $case.Map --opponent $case.Opponent --vision $case.Vision --side $case.Side --seed $case.Seed --faction $case.Faction --enemy $case.Faction --weights $case.Profile --trace *> $file
    $code=$LASTEXITCODE
    $log=Get-Content $file
    if($code -or $log[-1] -notmatch '^RESULT (win|loss|draw) .*turn=(\d+) steps=(\d+) .* step_ms=(\d+) over=0 fallback=0 .* policy=search weights=([^ ]+) skipped=0$') {throw "Invalid result in $file"}
    $result=$Matches[1]; $turn=$Matches[2]; $steps=$Matches[3]; $peak=$Matches[4]
    $values=$Matches[5].Split(',')
    $expected=$case.Profile.Split(',')
    for($j=0;$j -lt 6;$j++){if([double]$values[$j] -ne [double]$expected[$j]){throw "Wrong weights in $file"}}
    $winner=if($result -eq 'win'){$case.Side}else{3-$case.Side}
    if(($result -eq 'draw' -and !($log -match '^DRAW:')) -or
       ($result -ne 'draw' -and $log -notcontains "WINNER: $winner") -or
       !($log -match '^SEARCH .*plies=[3-9] ')) {throw "Missing verification in $file"}
    Write-Host "$($case.Seed) $($case.Side) $($case.Arm) $result"
    $case|Select-Object *,@{n='Result';e={$result}},@{n='Turn';e={$turn}},@{n='Steps';e={$steps}},@{n='PeakMs';e={$peak}}
} -ThrottleLimit $Jobs
if($r.Count -ne 24 -or (Get-FileHash $exe).Hash -ne $hash) {throw 'Incomplete panel'}
$r | Sort-Object Seed,Side,Arm| Export-Csv "$dir/results.csv" -NoTypeInformation -UseQuotes AsNeeded
$r | Group-Object Arm,Opponent,Result|Select-Object Name,Count
