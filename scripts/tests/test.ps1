#Requires -Version 7.0
param([switch]$WithGame)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
$exe=Join-Path $repoRoot 'release/WesDuel.exe'
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$choose=$assembly.GetType('Planner').GetMethod('Choose')
function Assert-Choice([string]$Name,[string]$Message,[int]$Expected) {
    $answer=$choose.Invoke($null,@($Message))
    if ($answer -ne $Expected) {throw "$Name got $answer, expected $Expected"}
    Write-Output "PASS $Name"
}
Assert-Choice 'end turn' '' 0
Assert-Choice 'reject losses' '-50;0;' 0
Assert-Choice 'recruit' '125;2600;330;' 2
# Two 12 HP forecasts can finish a 24 HP target only with distinct units and hexes.
$one='100,1,5,8,24,0,1200,0,0;'
Assert-Choice 'focus fire' ("900;"+$one+"100,2,6,8,24,0,1200,0,0;") 2
Assert-Choice 'same attacker' ("900;"+$one+"100,1,6,8,24,0,1200,0,0;") 1
Assert-Choice 'same hex' ("900;"+$one+"100,2,5,8,24,0,1200,0,0;") 1
Assert-Choice 'different enemies' ("900;"+$one+"100,2,6,9,24,0,1200,0,0;") 1
Assert-Choice 'lone attacker risk' '500,1,5,8,40,0,800,0,1000;' 0
Assert-Choice 'leader priority' '2600;100,1,5,8,10,1,1000,1000,0;' 2
# Check campaign messages against the desktop build that runs live games.
$solverPath=Join-Path $repoRoot 'release/WesnothSolver.exe'
$solver=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($solverPath))
$choose=$solver.GetType('Planner').GetMethod('Choose')
# A campaign attack appends the damage distribution from simulate_combat.
# The first pair averages 15 damage but has just a 25% chance to reach 20.
$coin='100,1,5,8,20,0,750,0,0,0:5000|15:5000;'
Assert-Choice 'a speculative kill loses to a useful move' ("400;"+$coin+"100,2,6,8,20,0,750,0,0,0:5000|15:5000;") 1
$sure='100,1,5,8,20,0,1000,0,0,10:10000;'
Assert-Choice 'beam confirms a guaranteed kill' ("900;"+$sure+"100,2,6,8,20,0,1000,0,0,10:10000;") 2
Assert-Choice 'beam excludes a repeated unit' ("900;"+$sure+"100,1,6,8,20,0,1000,0,0,10:10000;") 1
Assert-Choice 'beam excludes a repeated hex' ("900;"+$sure+"100,2,5,8,20,0,1000,0,0,10:10000;") 1
Assert-Choice 'beam can plan three strikes' '700;300,1,5,8,21,0,700,0,0,7:10000;200,2,6,8,21,0,700,0,0,7:10000;200,3,7,8,21,0,700,0,0,7:10000;' 2
Assert-Choice 'incomplete odds use the original planner' ("900;"+$sure+"100,2,6,8,20,0,1000,0,0,10:5;") 2
# Same immediate movement score. The first move walks into a lethal reply,
# while the second claims a village outside enemy reach.
$bad='1,14,32,16,0,0,0,250,250,0,0,0,,'
$safe='2,14,32,16,0,0,0,0,0,1,0,0,,'
Assert-Choice 'prefer a safe village over exposure' ("800;800;#0,10;"+$bad+";"+$safe+";") 2
$strike='1200,1,5,8,40,0,1000,0,0;1200,2,6,8,40,0,1000,0,0;'
$loss='1,24,24,18,40,20,0,0,0,0,0,0,10:10000,24:10000;'
$healthy='2,24,24,18,40,20,0,0,0,0,0,0,10:10000,0:10000;'
Assert-Choice 'sampled counterattack breaks an equal-score tie' ($strike+'#0,6;'+$loss+$healthy) 2
Assert-Choice 'avoid risking a critical character on the reply' ('1800;400;#0,6;1,12,20,20,0,0,0,350,350,0,0,1,,;'+$safe+';') 2
Assert-Choice 'preserve beam when a distribution is unavailable' ($strike+'#0,6;'+$loss.Replace('24:10000','24:10')+$healthy) 1
Assert-Choice 'shorten the escort route on equal safety' ('800;800;#0,6;1,24,24,18,0,0,0,0,0,0,-2,0,,;2,24,24,18,0,0,0,0,0,0,2,0,,;') 2
$teacher=$assembly.GetManifestResourceStream('teacher.zip')
try {
    if ((Get-FileHash -InputStream $teacher).Hash -ne '6b461de4e99303321b0119a7b88babd575c2d786500b28da4cb45d3c2bdabdb3') {
        throw 'Unexpected opponent'
    }
} finally { $teacher.Dispose() }
Write-Output 'PASS frozen teacher'
foreach ($bad in '--side 3','--turns 0','--map invalid','--enemy invalid','--opponent invalid','--policy invalid','--vision invalid','--vision full --opponent default --turns 1') {
    $params=$bad.Split(' ')
    $null=& $exe play @params 2>&1
    if ($LASTEXITCODE -ne 2) {throw "Expected failure for $bad"}
}
Write-Output 'PASS eight invalid command lines'
if ($WithGame) {
    $jon=& $exe play --map hamlets --turns 1 --side 2 --opponent JonAi --quiet
    if ($LASTEXITCODE -or !($jon -match '^RESULT .*opponent=teacher .*teacher_actions=[1-9]')) {
        throw 'JonAi must run the bundled reference opponent'
    }
    Write-Output 'PASS JonAi opponent alias'
    $trace=& $exe play --map hamlets --turns 1 --opponent default --trace
    if ($LASTEXITCODE -or $trace -notcontains 'vision=fog fog=true,true shroud=false,false' -or
        !($trace -match '^turn=1 units=1:0 ')) {throw 'Default play must hide the distant enemy'}
    Write-Output 'PASS default fog'
    $names='freelands','statues','weldyn','hamlets','sullas','den','basilisk','ruined'
    $factions='Undead','Loyalists','Rebels','Northerners','Drakes','Knalgan'
    for ($i=0;$i -lt $names.Count;$i++) {
        $map=$names[$i]
        $other=if ($i -eq 0) {'default'} else {'teacher'}
        $line=& $exe play --opponent $other --map $map --side (1+$i%2) --turns 2 --quiet --faction $factions[$i%6]
        if ($LASTEXITCODE -ne 0 -or $line -notmatch '^RESULT draw .* over=0 fallback=0 .* skipped=0$') {
            throw "Smoke test failed for $map. $line"
        }
        Write-Output "PASS $line"
    }
}
