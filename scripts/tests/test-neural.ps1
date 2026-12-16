#Requires -Version 7.2
[CmdletBinding()]
param([string]$Package="$PSScriptRoot/../../scratch/neural-demo/engines/neural-demo")
$ErrorActionPreference='Stop'
$Package=(Resolve-Path -LiteralPath $Package).Path
$exe=Join-Path $Package 'NeuralDemo.exe'
$schema=& $exe --schema | ConvertFrom-Json
if($LASTEXITCODE -or $schema.id -ne 'wesnoth.action.v1' -or $schema.inputs.Count -ne 32 -or
   ($schema.inputs | Sort-Object -Unique).Count -ne 32){throw 'Unexpected feature schema'}
$actor=@{at=1001;side=1;leader=$true;hero=$false;statue=$false;hp=20;maxHp=40;moves=5;speed=5;
    attacks=1;level=2;cost=35;defense=@(50,60);reach=@(1001,1002,2001);
    weapons=@(@{damage=7;count=3;ranged=$true})}
$enemy=@{at=2001;side=-1;leader=$false;hero=$false;statue=$false;hp=12;maxHp=36;moves=0;speed=5;
    attacks=1;level=1;cost=15;defense=@(40,60);reach=@(1002);weapons=@()}
$board=@{protocol=1;type='decide';id=7;sequence=1;budgetMs=570;model='';turn=3;lastTurn=60;
    gold=40;tod=-25;fog=$true;shroud=$false;side=2;width=3;height=3;spawn=1001;signpost=0;
    tiles=@(@(1001,0,0,6),@(1002,1,-1,1),@(2001,0,0,0),@(2002,0,0,2),@(2003,0,0,8));
    units=@($actor,$enemy);roster=@(@{index=1;level=1;cost=15;hp=38;recall=-1})}
function Convert-Frame($frame){ConvertTo-Json $frame -Depth 12 -Compress}
$view=Convert-Frame $board | & $exe --features | ConvertFrom-Json
if($LASTEXITCODE -or $view.schema -ne $schema.id){throw 'Feature export failed'}
$moves=@($view.rows | Where-Object {$_.action.type -eq 'move'})
if($moves.Count -ne 1 -or $moves[0].action.to -ne 1002){throw 'Occupied hex was offered'}
function Assert-Feature($row,[string]$name,[double]$expected) {
    $i=[array]::IndexOf($schema.inputs,$name)
    if($i -lt 0 -or $row.x.Count -ne 32 -or [math]::Abs($row.x[$i]-$expected) -gt 0.00001){
        throw "Incorrect feature $name"
    }
}
Assert-Feature $moves[0] 'actor_health' 0.5
Assert-Feature $moves[0] 'defense' 0.6
Assert-Feature $moves[0] 'capture' 1
Assert-Feature $moves[0] 'time_of_day' -0.5
$attack=$view.rows | Where-Object {$_.action.type -eq 'attack' -and $_.action.to -eq 1001}
Assert-Feature $attack 'target_health' (1/3)
Assert-Feature $attack 'power' 0.21
if('recruit' -in $view.rows.action.type){throw 'Unconnected castle was offered'}
'PASS v1 feature order, normalization, occupied hex, melee adjacency and isolated castle'

$run=(New-Item -ItemType Directory -Path "$PSScriptRoot/../../scratch/neural-tests/$([guid]::NewGuid().ToString('N'))").FullName
$weights=[double[]]::new(32)
$weights[[array]::IndexOf($schema.inputs,'capture')]=1
$model=@{format='wesnoth.mlp.v1';schema=$schema.id;inputs=$schema.inputs;
    weights= @(,$weights);bias=@(0.0);output=@(2.0)}
$file=Join-Path $run 'capture.wsnn'
Convert-Frame $model | Set-Content -LiteralPath $file -Encoding utf8NoBOM
$scored=Convert-Frame $board | & $exe --score $file | ConvertFrom-Json
$moveScore=($scored.rows|Where-Object {$_.action.type -eq 'move'}).score
if($LASTEXITCODE -or [math]::Abs($moveScore-1.52318831) -gt 0.00001 -or $scored.rows[0].score -ne 0){
    throw 'Expected 2 * tanh(1) for capturing a village and zero for ending the turn'
}
function Assert-InvalidModel([string]$json) {
    $bad=Join-Path $run 'invalid.wsnn'
    $json | Set-Content -LiteralPath $bad -Encoding utf8NoBOM
    $null=Convert-Frame $board | & $exe --score $bad 2>&1
    if($LASTEXITCODE -ne 2){throw 'Invalid model accepted'}
}
$data=Convert-Frame $model
Assert-InvalidModel ($data.Replace('wesnoth.action.v1','wesnoth.action.v2'))
Assert-InvalidModel ($data.Replace('"capture"','"unknown"'))
Assert-InvalidModel ($data.Replace('"output":[2.0]','"output":[]'))
Assert-InvalidModel ($data.Substring(0,50))
'PASS analytical score, feature names, schema version, tensor dimensions and truncated model'

$board.choice=@{type='move';from=1001;to=1002}
$examples=Join-Path $run 'learn.jsonl'
@(1..4 | ForEach-Object {Convert-Frame $board}) | Set-Content -LiteralPath $examples -Encoding utf8NoBOM
$learned=Join-Path $run 'learned.wsnn'
$metrics=& $exe --train $learned 16 123 $examples | ConvertFrom-Json
if($LASTEXITCODE -or $metrics.examples -ne 4 -or $metrics.loss -ge $metrics.initialLoss -or
    $metrics.accuracy -ne 1){throw 'Training failed to learn a separable choice'}
$stats=& $exe --evaluate $learned $examples | ConvertFrom-Json
if($LASTEXITCODE -or [math]::Abs($stats.loss-$metrics.loss) -gt 0.000001){throw 'Model changed after reload'}
$duplicate=Join-Path $run 'repeat.wsnn'
$null=& $exe --train $duplicate 16 123 $examples
if($LASTEXITCODE -or (Get-FileHash $learned).Hash -ne (Get-FileHash $duplicate).Hash){throw 'Non-repeatable training'}
$board.choice.to=3001
Convert-Frame $board | Set-Content -LiteralPath $examples -Encoding utf8NoBOM
$null=& $exe --train "$run/reject.wsnn" 1 7 $examples 2>&1
if($LASTEXITCODE -ne 2 -or (Test-Path "$run/reject.wsnn")){throw 'Impossible training label accepted'}
$board.Remove('choice')
'PASS learning, independent evaluation, seeded reproducibility and impossible label rejection'

$null=New-Item -ItemType Directory -Path "$run/models"
function Set-TestModel([string]$name,[string]$feature){
    $v=[double[]]::new(32)
    $v[[array]::IndexOf($schema.inputs,$feature)]=1
    $model.weights=@(,$v)
    Convert-Frame $model | Set-Content -LiteralPath "$run/models/$name.wsnn" -Encoding utf8NoBOM
}
Set-TestModel 'demo' 'move'
Set-TestModel 'offense' 'attack'
Set-TestModel 'hiring' 'recruit'
Push-Location $run
try {
    $order=Convert-Frame $board | & $exe | ConvertFrom-Json
    if($LASTEXITCODE -or $order.type -ne 'move' -or $order.to -ne 1002 -or $order.id -ne 7 -or
       $order.protocol -ne 1){throw 'Default model did not select the reachable hex'}
    $board.model='offense.wsnn'
    $order=Convert-Frame $board | & $exe | ConvertFrom-Json
    if($LASTEXITCODE -or $order.type -ne 'attack' -or $order.target -ne 2001 -or
       $order.weapon -ne 1){throw 'New model did not change the selected action'}
    $board.model='hiring.wsnn'
    $board.tiles[1][3]=2
    $board.tiles[3][3]=0
    foreach($legal in $true,$false){
        $lines=@((Convert-Frame $board),(Convert-Frame @{type='results';protocol=1;id=8;budgetMs=410;results=@($legal)}))
        $answers=@($lines | & $exe | ForEach-Object {$_|ConvertFrom-Json})
        if($LASTEXITCODE -or $answers.Count -ne 2 -or $answers[0].queries[0].type -ne 'legal' -or
           $answers[0].queries[0].to -ne 1002 -or $answers[1].id -ne 8 -or
           ($answers[1].type -eq 'recruit') -ne $legal){throw 'Rule query result was ignored'}
    }
    foreach($name in '../capture.wsnn','invalid.wsnn','missing.wsnn'){
        $board.model=$name
        $null=Convert-Frame $board | & $exe 2>&1
        if($LASTEXITCODE -ne 2){throw "Unsafe or missing model accepted $name"}
    }
    'PASS two models change the order, legal query IDs, rejected placements and missing model handling'
} finally { Pop-Location }
