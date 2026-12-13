#Requires -Version 7
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
Add-Type -Path "$repoRoot/tests/Cma.cs"
$evolution=[Cma]::new(6,10,97)
for($i=0;$i -lt 42;$i++){
    $pop=$evolution.Sample()
    $fitness=foreach($v in $pop) {
        $err=0.
        for($j=0;$j -lt $v.Length;$j++) {
            $err+=($v[$j]-1.25)*($v[$j]-1.25)
        }
        -$err
    }
    $evolution.Update($fitness)
}
foreach($x in $evolution.Center()) {if ([double]::IsNaN($x) -or [math]::Abs($x-1.25) -gt .06) {throw "Did not approach the known optimum $x"}}
Write-Output 'PASS CMA-ES approaches a known six-dimensional optimum'
foreach($bad in '1,1','NaN,1,1,1,1,1','1,1,1,1,0,1','3,1,1,1,1,1') {
    $null=& "$repoRoot/release/WesDuel.exe" play --weights $bad --turns 1 --opponent default 2>&1
    if ($LASTEXITCODE -ne 2) {throw "Should have rejected $bad"}
}
Write-Output 'PASS invalid parameter vectors are rejected'
$expected=Get-Content "$repoRoot/verification/duel-weights.txt"
$line=& "$repoRoot/release/WesDuel.exe" play --turns 2 --map hamlets --opponent default --quiet
if($LASTEXITCODE -or !$line.Contains("weights=$expected ")) {throw 'The default profile must be the measured CMA center'}
$line=& "$repoRoot/release/WesDuel.exe" play --turns 2 --map hamlets --opponent default --weights '1,1,1,1,1,1' --quiet
if($LASTEXITCODE -or !$line.Contains("weights=1,1,1,1,1,1 ")) {throw 'Missing neutral override'}
Write-Output 'PASS measured profile and explicit neutral override'
