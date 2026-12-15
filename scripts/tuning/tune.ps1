#Requires -Version 7
[CmdletBinding()]
param(
    [ValidateRange(1,50)][int]$Generations=2,
    [ValidateRange(4,40)][int]$Population=8,
    [ValidateRange(1,4)][int]$Jobs=2,
    [ValidateRange(1,2000000000)][int]$Seed=71391,
    [ValidateSet('teacher','default')][string]$Opponent='default',
    [ValidateRange(1,10)][int]$Pairs=1,
    [string]$Output=('scratch/cma-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
$exe=(Resolve-Path "$repoRoot/release/WesDuel.exe").Path
$dir=(New-Item -ItemType Directory -Path $Output).FullName
$hash=(Get-FileHash $exe).Hash
$hash | Set-Content "$dir/sha256.txt"
Add-Type -Path "$repoRoot/tests/Cma.cs"
$cma=[Cma]::new(6,$Population,$Seed)
$vision=if ($Opponent -eq 'teacher') { 'fog' } else { 'open' }
$factions='Loyalists','Rebels','Northerners','Undead','Drakes','Knalgan'
$maps='hamlets','ruined','freelands'
function Format-Vector([double[]]$Vector) {
    ($Vector | ForEach-Object {$_.ToString('F5',[Globalization.CultureInfo]::InvariantCulture)}) -join ','
}
function Measure-Generation([string[]]$Vectors,[int]$Generation,[int]$Count,[bool]$HeldOut) {
    if((Get-FileHash $exe).Hash -ne $hash) {throw 'Cannot mix executables'}
    $panel=foreach ($k in 0..($Vectors.Length-1)) {
        for ($p=0;$p -lt $Count;$p++) {
            $j=if($HeldOut){10000+$p}else{($Generation-1)*$Count+$p}
            foreach($seat in 1,2) {
                [pscustomobject]@{Index=$k;Weights=$Vectors[$k];Seed=$Seed+$j;Faction=$factions[$j%6];Side=$seat;Map=$maps[$j%3]}
            }
        }
    }
    $results=$panel | ForEach-Object -Parallel {
        $ErrorActionPreference='Stop'
        $v=$_
        $prefix=Join-Path $using:dir "g$using:Generation-$($v.Index)-$($v.Seed)-$($v.Side)"
        & $using:exe play --map $v.Map --seed $v.Seed --side $v.Side --faction $v.Faction --enemy $v.Faction --opponent $using:Opponent --vision $using:vision --policy search --weights $v.Weights --turns 60 --trace *> "$prefix.log"
        $exit=$LASTEXITCODE
        $log=Get-Content "$prefix.log"
        if($exit -or $log[-1] -notmatch '^RESULT (win|draw|loss) .* turn=(\d+) .* over=0 fallback=0 .*policy=search skipped=0$') {
            throw "Invalid match at $prefix.log"
        }
        $outcome=$Matches[1]
        $turn=[int]$Matches[2]
        $winner=if ($outcome -eq 'win') {$v.Side} else {3-$v.Side}
        if(($outcome -ne 'draw' -and $log -notcontains "WINNER: $winner") -or
           ($outcome -eq 'draw' -and !($log -match '^DRAW:')) -or !($log -match '^SEARCH ')) {
            throw "Missing search or engine evidence at $prefix.log"
        }
        # Outcome dominates. A small tiebreak rewards early wins and long resistance.
        $value=switch ($outcome) { 'win' {1.0} 'loss' {-1.0} default {0.0} }
        [pscustomobject]@{Generation=$using:Generation;Holdout=$using:HeldOut;Index=$v.Index;Weights=$v.Weights;
            Map=$v.Map;Seed=$v.Seed;Side=$v.Side;Faction=$v.Faction;Opponent=$using:Opponent;Vision=$using:vision;
            Result=$outcome;Turn=$turn;Fitness=$value*(1.0-(.002*$turn))}
    } -ThrottleLimit $Jobs
    if ($results.Count -ne $panel.Count -or (Get-FileHash $exe).Hash -ne $hash) { throw 'Incomplete evaluation' }
    $results | Sort-Object Index,Seed,Side | Export-Csv "$dir/games.csv" -Append -NoTypeInformation -UseQuotes AsNeeded
    for ($k=0;$k -lt $Vectors.Length;$k++) {
        $rows=@($results | Where-Object Index -eq $k)
        if ($rows.Count -ne 2*$Count) { throw 'Unbalanced seat pairs' }
        ($rows | Measure-Object Fitness -Average).Average
    }
}
for ($g=1;$g -le $Generations;$g++) {
    $candidates=$cma.Sample()
    $vectors=foreach($v in $candidates){Format-Vector $v}
    [double[]]$fitness=Measure-Generation $vectors $g $Pairs $false
    $cma.Update($fitness)
    $center=Format-Vector $cma.Center()
    [pscustomobject]@{Generation=$g;MeanWeights=$center;TopFitness=($fitness|Measure-Object -Maximum).Maximum} |
        Export-Csv "$dir/centers.csv" -Append -NoTypeInformation
    Write-Host "Generation $g completed. Center $center"
}
# Always compare the final distribution center and the original solver on
# separate seeds and both seats. Leave installation of a profile explicit.
$test=Measure-Generation @('1,1,1,1,1,1',$center) ($Generations+1) ([math]::Max($Pairs,2)) $true
$center | Set-Content "$dir/weights.txt"
[pscustomobject]@{Directory=$dir;Weights=$center;BaselineFitness=$test[0];TunedFitness=$test[1]}
