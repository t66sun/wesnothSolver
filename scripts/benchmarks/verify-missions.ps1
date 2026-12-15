#Requires -Version 7.2
param([string]$Directory=(Join-Path $PSScriptRoot '../../verification'))
$ErrorActionPreference='Stop'
# Require identical seeds, opponents and sides. A handoff is a played game
# with no win, even when Wesnoth later reports victory for a local AI side.
function Read-CampaignResults([string]$File) {
    $panel=@{}
    foreach($r in Import-Csv "$Directory/$File") {
        $key="$($r.Scenario)-$($r.Difficulty)-$($r.Seed)"
        $limit=if($r.Scenario -eq 'DW'){28}elseif($r.Difficulty -eq 'HARD'){12}else{14}
        if ($panel.ContainsKey($key) -or $r.Baseline -ne 'False' -or $r.ExpectedDamageOnly -ne 'False' -or
            $r.Result -notin 'victory','defeat','handoff' -or [int]$r.Steps -lt 1 -or
            [int]$r.Turn -lt 1 -or [int]$r.Turn -gt $limit -or
            $r.Timeouts -ne '0' -or $r.Skipped -ne '0' -or [int]$r.MaxRegularMs -gt 1000 -or
            [int]$r.MaxTurnMs -gt 5000 -or [int]$r.MaxOpeningMs -gt 10000) {
            throw "Invalid campaign record $File $key"
        }
        $panel[$key]=$r.Result -eq 'victory'
    }
    return $panel
}
function Read-MissionPanel([string]$Version) {
    $panel=Read-CampaignResults "mission-$Version.csv"
    foreach($r in Import-Csv "$Directory/mission-duels-$Version.csv") {
        $key="$($r.Opponent)-$($r.Seed)-$($r.Faction)-$($r.Side)"
        $fog=$r.Opponent -eq 'teacher'
        if ($panel.ContainsKey($key) -or $r.Result -notin 'win','loss','draw' -or
            ($fog -and ($r.Vision -ne 'fog' -or [int]$r.TeacherActions -lt 1)) -or
            (!$fog -and $r.Vision -ne 'open') -or [int]$r.Steps -lt 1 -or
            $r.Overruns -ne '0' -or $r.Fallbacks -ne '0' -or $r.Skipped -ne '0' -or
            [int]$r.RegularMs -gt 1000 -or [int]$r.TurnMs -gt 5000 -or [int]$r.OpeningMs -gt 10000) {
            throw "Invalid duel record $Version $key"
        }
        $panel[$key]=$r.Result -eq 'win'
    }
    return $panel
}
$old=Read-MissionPanel before
$new=Read-MissionPanel after
$groups=[ordered]@{
    'HTTT-HARD'=1701..1720
    'HTTT-NORMAL'=321,627,931
    'DW-HARD'=73,101,167,301,321,607,627,911,931,1213,1511,1811,1901,1902,1903,1904,1905,1906
}
foreach ($opponent in 'teacher','default') {
    $seed=262501
    $groups[$opponent]=foreach ($faction in 'Loyalists','Rebels','Northerners','Undead','Drakes') {
        foreach ($side in 1,2) { "$seed-$faction-$side" }
        $seed++
    }
}
$total=0
$failed=@()
foreach($group in $groups.Keys) {
    $before=$after=$gains=$losses=0
    foreach($case in $groups[$group]) {
        $key="$group-$case"
        if (!$old.ContainsKey($key) -or !$new.ContainsKey($key)) { throw "Missing pair $key" }
        $total++
        if ($old[$key]) { $before++ }
        if ($new[$key]) { $after++ }
        if ($new[$key] -and !$old[$key]) { $gains++ }
        if ($old[$key] -and !$new[$key]) { $losses++ }
    }
    $n=$groups[$group].Count
    Write-Output "$group $before/$n -> $after/$n (gained $gains, lost $losses)"
    if ($after -lt $before -or ($group -eq 'HTTT-HARD' -and 2*$after -lt $n)) { $failed+=$group }
}
if ($total -ne $old.Count -or $total -ne $new.Count) { throw 'Unexpected extra games' }
foreach($name in 'check','release-check') {
    $check=Read-CampaignResults "mission-$name.csv"
    $seeds=if ($name -eq 'check') {1801..1820} else {2001..2010}
    if ($name -eq 'release-check') {
        foreach($seed in $groups['HTTT-NORMAL']) {
            if (!$check["HTTT-NORMAL-$seed"]) { throw "Missing normal victory $seed" }
            $check.Remove("HTTT-NORMAL-$seed")
        }
    }
    $wins=0
    foreach ($seed in $seeds) {
        if (!$check.ContainsKey("HTTT-HARD-$seed")) { throw "Missing challenge game $seed" }
        if ($check["HTTT-HARD-$seed"]) { $wins++ }
    }
    if ($check.Count -ne $seeds.Count) { throw "Unexpected extra games in $name" }
    Write-Output "HTTT-HARD $name $wins/$($seeds.Count)"
    if (2*$wins -lt $seeds.Count) { $failed+="HTTT-HARD $name" }
}
if ($failed.Count) { throw "Missed target in $($failed -join ', ')" }
