#Requires -Version 7.2
param([string]$Directory="$PSScriptRoot/../../release")
$ErrorActionPreference='Stop'
function Encode-Text([string]$value) { [Convert]::ToHexString([Text.Encoding]::UTF8.GetBytes($value)) }
function Assert-Order([string]$expected,[string]$actual) {
    if ($expected -cne $actual) { throw "Expected $expected, got $actual" }
    "PASS $actual"
}
foreach($binary in 'WesDuel.exe','WesnothSolver.exe') {
    $assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path "$Directory/$binary")))
    $engine=$assembly.GetType('SolverSession',$true)
    $game=[Activator]::CreateInstance($engine)
    $map=';T,4|2|0|0|0|0|0|0|4;'
    $head='B,3,3,1,1,100,32,0,0,0,10000,0,1001,2,2,1,0,0,,'
    $chief="U,1001,1,1,40,40,5,5,1,2,28,0,56,-1,0,$(Encode-Text 'Konrad'),,4,0|0|0|0|0|0,1,40,,1002|2001;"
    $pool="H,$(Encode-Text 'Skeleton'),15,34,1,,0,0,-1;H,$(Encode-Text 'Ghost'),20,18,1,,0,0,-1;"
    # Recruitment is ranked in the engine. The client only validates its square.
    Assert-Order 'Q L,2,1002' ($game.Reply($head+$map+$chief+$pool))
    Assert-Order 'H,2,1002' ($game.Reply('R 1'))
    $game=[Activator]::CreateInstance($engine)
    $away=$chief.Replace('U,1001','U,2001').Replace('1002|2001','1001|2002')
    Assert-Order 'M,2001,1001,0,0' ($game.Reply($head.Replace('1,100,','22,183,')+$map+$away+$pool))
    $scenario=$head.Replace(',0,10000,',',1,10000,')+(Encode-Text '01_The_Elves_Besieged')
    Assert-Order 'M,2001,1001,0,0' ($game.Reply($scenario+$map+$away+$pool))
    Assert-Order 'S,finish_move,1001' ($game.Reply($scenario.Replace(',1,10000,',',3,10000,')+$map+$away+$pool))
    # Adjacent targets require the original weapon, even after a native query.
    $game=[Activator]::CreateInstance($engine)
    $stationary=$chief.Replace('40,40,5,5','40,40,0,5').Replace('40,,1002|2001','40,8:3:0:0:0,')
    $enemy="U,1002,-1,1,6,36,0,5,0,1,14,0,32,1,$(Encode-Text 'Spearman'),$(Encode-Text 'enemy'),,0,0|0|0|0|0|0,1,40,,1002;"
    Assert-Order 'Q C,1001,1001,1002,1' ($game.Reply($head+$map+$stationary+$enemy))
    Assert-Order 'M,1001,1001,1002,1' ($game.Reply('R 40|0|0|40:1,0|0|0|0:1'))
    $manual=$head.Replace(',0,10000,',',2,10000,')
    Assert-Order 'Q C,1001,1001,1002,1' ($game.Reply($manual+$map+$stationary+$enemy))
    Assert-Order 'S,finish_attack,1002' ($game.Reply('R 40|0|0|40:1,0|0|0|0:1'))
    $game=[Activator]::CreateInstance($engine)
    $fog=$head.Replace(',0,10000,',',4,10000,')
    $idle=$stationary.Replace('0,5,1,2,28','0,5,0,2,28')
    Assert-Order 'E' ($game.Reply($fog+$map+$idle+$enemy))
    $later=$fog.Replace('1,100,','2,100,')
    Assert-Order 'E' ($game.Reply($later+$map+$idle+'Z,1002|1003;'))
    if($game.Unseen -ne 1){throw 'Lost the previous sighting'}
    Assert-Order 'E' ($game.Reply($later+$map+$idle))
    if($game.Unseen -ne 0){throw 'A visible empty hex must disprove a sighting'}
    $hold=$head.Replace(',0,10000,',',3,10000,').Replace('1,100,','32,100,')
    $hold=$hold.TrimEnd(',')+','+(Encode-Text '<span foreground="#00ff00">Survive</span>')+','
    Assert-Order 'S,finish_turn,0' ($game.Reply($hold+$map+$idle))
    # Lua adds the healing value, flat village bonus and capture bonus
    # in that order. Grouping either pair turns 16.60 into 16.59 at floor.
    $case=$head.Replace('3,3,','3,7,').Replace('1,100,','8,0,')
    $layout=@(0)*21
    $layout[0]=4
    $layout[9]=$layout[13]=$layout[20]=1
    $case+=';T,'+($layout -join '|')+';V,2003,1;V,2007,-1;V,3007,-1;'
    $case+=$idle
    $case+="U,2003,1,0,10,34,5,5,0,1,15,0,28,-1,$(Encode-Text 'Skeleton'),4141,,1,40|60|-20|-20|60|-20,1,60,,2007|3007;"
    $case+=$enemy.Replace('1002,-1','3004,-1').Replace('40,,1002;','40,,2004|2006;')
    $game=[Activator]::CreateInstance($engine)
    $null=$game.Reply($case)
    if($game.Payload -notmatch ',2003,2007,0,1660,0;'){throw "Wounded village score changed: $($game.Payload.Split('~')[0])"}
    $two=$head+$map+$stationary.Replace('8:3:0:0:0','8:3:0:0:0|7:3:0:1:0')+$enemy
    $both='R 40|0|0|40:1,0|0|0|0:1;40|0|0|40:1,0|0|0|0:1'
    $game=[Activator]::CreateInstance($engine)
    $null=$game.Reply($two)
    $null=$game.Reply($both)
    $expected=$game.Payload.Split('@')[0]
    foreach($profile in 'classic','rollout','baseline'){
        $selected=[Activator]::CreateInstance($engine,[object[]]@($profile))
        try {
            Assert-Order 'Q C,1001,1001,1002,1;C,1001,1001,1002,2' ($selected.Reply($two))
            $choice=$selected.Reply($both)
            if($selected.EngineId -ne $profile -or !$choice){throw "No order for $profile"}
            if($profile -eq 'classic' -and $selected.Payload.Split('@')[0] -cne $expected){throw 'Changed classic scores'}
            if($profile -eq 'rollout' -and (!$selected.Payload.Contains('#') -or $selected.Payload.Contains('@'))){throw 'Wrong rollout input'}
            if($profile -eq 'baseline' -and $selected.Payload.Contains('#')){throw 'Wrong baseline input'}
            "PASS $binary $profile selection"
        } finally { $selected.Dispose() }
    }
    if($assembly.GetManifestResourceNames() -match '^(campaign|forecast|mission|movement|recruit|tactics|turn)\.lua$'){
        throw 'A legacy Lua policy was embedded'
    }
}
