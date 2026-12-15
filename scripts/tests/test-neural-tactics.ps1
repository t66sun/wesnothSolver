#Requires -Version 7.2
param([Parameter(Mandatory)][string]$Package,[switch]$Plans)
$ErrorActionPreference='Stop'
$exe=Join-Path $Package 'NeuralDemo.exe'
$schema=& $exe --schema | ConvertFrom-Json
if($LASTEXITCODE -or $schema.id -ne 'wesnoth.action.v2' -or $schema.inputs.Count -ne 72 -or
   ($schema.inputs | Sort-Object -Unique).Count -ne 72){throw 'Expected 72 distinct tactical inputs'}

function Assert-Input($row,[string]$name,[double]$expected){
    $i=[array]::IndexOf($schema.inputs,$name)
    if($i -lt 0 -or $row.x.Count -ne 72 -or [Math]::Abs($row.x[$i]-$expected) -gt 1e-5){throw "Incorrect value for $name"}
}
$actor=@{at=1001;type='Dark Adept';side=1;leader=$false;statue=$false;hp=28;maxHp=28;moves=5;speed=5;
    attacks=1;level=1;cost=16;defense=@(40,60);moveCost=@(1,2);reach=@(1001,1002);alignment=-1;
    resistance=@(0,0);weapons=@(@{damage=10;count=2;kind=0;accuracy=70;ranged=$true},
                                @{damage=10;count=2;kind=1;accuracy=70;ranged=$true})}
$enemy=@{at=2001;type='Skeleton';side=-1;leader=$false;statue=$false;hp=12;maxHp=34;moves=0;speed=5;
    attacks=1;level=1;cost=15;defense=@(60,60);moveCost=@(1,2);reach=@(2001);alignment=-1;
    resistance=@(60,-20);weapons=@(@{damage=7;count=3;kind=0;accuracy=0;ranged=$false})}
$leader=$actor.Clone()
$leader.at=3001
$leader.leader=$true
$leader.reach=@(3001)
$leader.type='Revenant'
$board=@{protocol=1;type='decide';turn=3;lastTurn=60;gold=40;tod=0;nextTod=25;fog=$true;spawn=3001;signpost=0;
    tiles=@(@(1001,0,0,0),@(1002,1,-1,1),@(2001,0,0,0),@(3001,0,0,6),@(3002,0,0,2),@(4002,0,0,14));
    units=@($actor,$enemy,$leader);roster=@(@{index=1;level=1;cost=16;hp=28;recall=-1;type='Dark Adept'})}
$rows=($board | ConvertTo-Json -Depth 10 -Compress | & $exe --features | ConvertFrom-Json).rows
if($LASTEXITCODE -or !$rows){throw 'Missing features'}
$attacks=@($rows | Where-Object {$_.action.type -eq 'attack' -and $_.action.to -eq 1001})
Assert-Input $attacks[0] 'kill' 0
Assert-Input $attacks[1] 'kill' 0.91
Assert-Input $attacks[1] 'counter' 0
Assert-Input $attacks[1] 'alignment_next' -0.25
Assert-Input ($rows | Where-Object {$_.action.type -eq 'move'}) 'take_enemy' 1
Assert-Input ($rows | Where-Object {$_.action.type -eq 'recruit'}) 'same_type' 0.125
'PASS tactical features, resistance, magic, retaliation, economy and recruitment'


# Ordinary moves are sampled only during fitting. Include duplicates of
# the same position to exercise the sampler and guarantee reproducibility.
$work=(New-Item -ItemType Directory -Path "$PSScriptRoot/../../scratch/neural-tests/$([guid]::NewGuid().ToString('N'))").FullName
$board.tiles=@(1..170 | ForEach-Object { ,@((1000+$_),0,0,0) })
$actor.reach=@(1001..1170)
$board.units=@($actor)
$board.roster=@()
$board.choice=@{type='move';from=1001;to=1170}
$example=$board|ConvertTo-Json -Depth 12 -Compress
@($example,$example) | Set-Content -LiteralPath "$work/input.jsonl" -Encoding utf8NoBOM
foreach($trial in 'a','b'){
    $stats=& $exe --train "$work/$trial.wsnn" 2 15 "$work/input.jsonl"|ConvertFrom-Json
    if($LASTEXITCODE -or $stats.candidates -ne 196){throw 'Check sampled actions and the teacher label'}
}
if((Get-FileHash "$work/a.wsnn").Hash -ne (Get-FileHash "$work/b.wsnn").Hash){throw 'Training is not reproducible'}
$weights=Get-Content "$work/a.wsnn" -Raw | ConvertFrom-Json
if($weights.weights.Count -ne 40){throw 'Unexpected hidden width'}
$stats=& $exe --evaluate "$work/a.wsnn" "$work/input.jsonl" | ConvertFrom-Json
if($LASTEXITCODE -or $stats.candidates -ne 340){throw 'Evaluation did not consider every legal alternative'}
'PASS deterministic 40-unit training and exhaustive validation'


if($Plans){
    # Even a policy that always wants to move must leave a marked exit
    # free for the leader. Test both roles on the same two-hex corridor.
    $null=New-Item -ItemType Directory -Path "$work/models"
    $motion=[double[]]::new(72)
    $motion[1]=1
    $policy=@{format='wesnoth.mlp.v1';schema=$schema.id;inputs=$schema.inputs;
        weights=@(,$motion);bias=@(0.0);output=@(2.0)}
    $policy | ConvertTo-Json -Depth 8 -Compress | Set-Content -LiteralPath "$work/models/hamlets.wsnn" -Encoding utf8NoBOM
    $board.Remove('choice')
    $board.campaign=$true
    $board.signpost=1002
    $board.id=1
    $board.model=''
    $board.budgetMs=500
    $board.spawn=1001
    $actor.reach=@(1001,1002)
    Push-Location $work
    try{
        foreach($isLeader in $false,$true){
            $actor.leader=$isLeader
            $order=$board | ConvertTo-Json -Depth 12 -Compress | & $exe | ConvertFrom-Json
            if($LASTEXITCODE -or ($isLeader -and ($order.type -ne 'move' -or $order.to -ne 1002)) -or
               (!$isLeader -and $order.type -ne 'end')){throw 'Wrong campaign exit handling'}
        }
    }finally{Pop-Location}
    'PASS escort leaves the signpost clear and leader escapes'
}
