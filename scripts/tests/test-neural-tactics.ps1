#Requires -Version 7.2
param([Parameter(Mandatory)][string]$Package)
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
