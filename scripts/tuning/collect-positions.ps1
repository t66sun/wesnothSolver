#Requires -Version 7
param([ValidateRange(1,4)][int]$Jobs=2,[string]$Output=('scratch/positions-'+(Get-Date -Format 'yyyyMMdd-HHmmss')),
    [ValidateRange(1,2000000000)][int]$Seed=294101)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
$exe=(Resolve-Path "$repoRoot/release/WesDuel.exe").Path
$dir=(New-Item -Path $Output -ItemType Directory).FullName
$hash=(Get-FileHash $exe).Hash
$hash | Set-Content "$dir/sha256.txt"
$panel=foreach($i in 0..5) {
    $map=@('hamlets','ruined','freelands')[$i%3]
    $faction=@('Loyalists','Rebels','Northerners','Undead','Drakes','Knalgan')[$i]
    foreach ($seat in 1,2) {
        [pscustomobject]@{Map=$map;Seed=$Seed+$i;Seat=$seat;Faction=$faction;Vision=$(if($i -lt 3){'fog'}else{'open'})}
    }
}
$rows=$panel | ForEach-Object -Parallel {
    $ErrorActionPreference='Stop'
    $case=$_
    $stem="$using:dir/$($case.Map)-$($case.Seed)-$($case.Seat)"
    & $using:exe play --opponent default --faction $case.Faction --enemy $case.Faction --map $case.Map --side $case.Seat --seed $case.Seed --vision $case.Vision --turns 15 --capture *> "$stem.log"
    $code=$LASTEXITCODE
    $log=Get-Content "$stem.log"
    $frames=@($log -match '^FRAME .*~')
    if ($code -or $log[-1] -notmatch '^RESULT (draw|win|loss).* over=0 fallback=0 .*policy=search .*skipped=0$' -or !$frames.Count) {
        throw "Incomplete capture $stem"
    }
    $frames | Set-Content "$stem.frames" -Encoding utf8NoBOM
    $case | Select-Object *,@{n='Frames';e={$frames.Count}}
} -ThrottleLimit $Jobs
if($rows.Count -ne 12 -or (Get-FileHash $exe).Hash -ne $hash) {throw 'Invalid panel'}
$rows | Sort-Object Seed,Seat | Export-Csv "$dir/panel.csv" -NoTypeInformation -UseQuotes AsNeeded
Get-Content "$dir/panel.csv"
