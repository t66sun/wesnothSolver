#Requires -Version 7.0
param([switch]$WithGame)
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'WesDuel.exe'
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
$teacher=$assembly.GetManifestResourceStream('teacher.zip')
try {
    if ((Get-FileHash -InputStream $teacher).Hash -ne '6b461de4e99303321b0119a7b88babd575c2d786500b28da4cb45d3c2bdabdb3') {
        throw 'Unexpected opponent'
    }
} finally { $teacher.Dispose() }
Write-Output 'PASS frozen teacher'
foreach ($bad in '--side 3','--turns 0','--map invalid','--enemy invalid','--opponent invalid') {
    $params=$bad.Split(' ')
    $null=& $exe play @params 2>&1
    if ($LASTEXITCODE -ne 2) {throw "Expected failure for $bad"}
}
Write-Output 'PASS five invalid command lines'
if ($WithGame) {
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
