#Requires -Version 7
param([string]$Binary="$PSScriptRoot/../../release/WesDuel.exe")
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
$choose=$type.GetMethod('Choose')
function Test-Plan([string]$InputLine,[int]$Expected,[string]$Title) {
    $picked=$choose.Invoke($null,@($InputLine))
    Assert-Search ($picked -eq $Expected) "$Title (picked $picked)"
}
$move='1,20,20,20,0,0,0,0,0,0,0,1,,;'
$other=$move.Replace('1,20,','2,20,')
$prefix='2300;1000;#0,10;'+$move+$other
$header='@160,0,0,8,0;'
$choices='1,1,5005,6005,0,0,0;1,2,5005,4005,0,0,0;'
$threats='2,5005,6005,7004,7005,10,1,100;2,5005,6005,7006,6006,10,1,100;'
Test-Plan ($prefix+$header+$choices+$threats) 2 'abandon an exposed leader move after a lethal two-unit reply'
Test-Plan ($prefix+$header+$choices+$threats.Replace('6006','7005')) 1 'a blocked second attacker cannot kill'
Test-Plan ($prefix+'@0,0,0,8,0;'+$choices+$threats) 1 'exhausted time keeps the previous complete choice'
$third=$move.Replace('1,20,','3,20,')
$split='2000;1200;1700;#0,10;'+$move+$other+$third+$header+
    '1,1,5005,6005,0,0,0;1,2,5005,4005,0,0,0;1,3,6004,6005,0,0,0;'
Test-Plan $split 3 'reserve the shared hex for the ally with no alternative'
Test-Plan ($prefix+$header+$choices+$threats) 2 'a safe plan survives adversarial sampling'
$report=$type.GetProperty('LastSearch').GetValue($null)
Assert-Search ($report -match 'simulations=[1-9]' -and $report -match 'focus=[1-9]') 'the tree explores and backs up opponent replies'
# With 10 turns remaining, a 10-point lead in native score is worth
# 5.3 units at neutral weights. The duel profile favors a village worth
# 5.39 over that same lead. With only one turn left, it favors the lead.
$regular='1,20,20,20,0,0,0,0,0,0,0,0,,;'
$claim='2,20,20,20,0,0,0,0,0,1,0,0,,;'
$economy='1100;100;#0,10;'+$regular+$claim+'@160,0,0,8,0,'
Test-Plan ($economy+'1;'+$choices) 1 'campaign weights retain the original valuation'
Test-Plan ($economy+'0;'+$choices) 2 'the calibrated duel policy values income'
Test-Plan ($economy.Replace('#0,10;','#0,1;')+'0;'+$choices) 1 'late income falls with the remaining horizon'
