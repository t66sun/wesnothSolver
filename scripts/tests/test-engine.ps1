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
    if($assembly.GetManifestResourceNames() -match '^(campaign|forecast|mission|movement|recruit|tactics|turn)\.lua$'){
        throw 'A legacy Lua policy was embedded'
    }
}
