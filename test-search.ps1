#Requires -Version 7
param([string]$Binary="$PSScriptRoot/WesDuel.exe")
$ErrorActionPreference='Stop'
$asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Binary)))
$type=$asm.GetType('Planner')
function Assert-Search([bool]$Pass,[string]$Name) {
    if (!$Pass) {throw "FAIL $Name"}
    Write-Output "PASS $Name"
}
# Incoming strike records specify source, available adjacent cells, damage per hit,
# strike count and accuracy (percent). Each attacker and hex can be used once.
function Get-FocusChance([string]$Strikes) {
    $type.GetMethod('FocusChance').Invoke($null,@(10,$Strikes))
}
Assert-Search ((Get-FocusChance '1,11,5,1,100;2,11,5,1,100') -eq 0) 'one entry hex cannot hold two attackers'
Assert-Search ((Get-FocusChance '1,11|12,5,1,100;1,12,5,1,100') -eq 0) 'one enemy gets one attack'
Assert-Search ((Get-FocusChance '1,11|12,5,1,50;2,11,5,1,50') -eq .25) 'two independent hits convolve to 25 percent lethal'
Assert-Search ((Get-FocusChance '1,11,5,3,50') -eq .5) 'three strikes need two hits'
