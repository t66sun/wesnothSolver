#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$Model,
    [Parameter(Mandatory)][string]$Output,
    [string]$Game=$env:WESNOTH_EXE,
    [ValidateRange(1,3)][int]$LeaderSet=1,
    [switch]$AllLeaders,
    [switch]$CrossFactions,
    [switch]$IncludeDunefolk
)
$ErrorActionPreference='Stop'
$rosters=@(
    @('Undead','Revenant','Bone Shooter','Dark Sorcerer'),
    @('Loyalists','Lieutenant','White Mage','Swordsman'),
    @('Drakes','Drake Flare','Drake Warrior','Saurian Oracle'),
    @('Rebels','Elvish Captain','Elvish Druid','Elvish Ranger'),
    @('Northerners','Orcish Warrior','Orcish Crossbowman','Troll'),
    @('Knalgan Alliance','Dwarvish Steelclad','Dwarvish Thunderguard','Rogue'),
    @('Dunefolk','Dune Explorer','Dune Swordsman','Dune Apothecary')
)
$leaders=if($AllLeaders){1..3}else{$LeaderSet}
$index=0
foreach($leader in $leaders){
    $count=if($IncludeDunefolk){7}else{6}
    for($i=0;$i -lt $count;$i++){
        $row=$rosters[$i]
        for($j=$i;$j -lt $count;$j++){
            if($CrossFactions -eq ($i -eq $j)){continue}
            $other=@{}
            if($CrossFactions){$other=@{SecondFaction=$rosters[$j][0]; SecondLeader=$rosters[$j][$leader]}}
            $dest=if($index -eq 0){$Output}else{Join-Path $Output ('variants/{0:D2}' -f $index)}
            & "$PSScriptRoot/bench-neural.ps1" -Game $Game -Package $Package -Model $Model -Prepare -Output $dest -Faction $row[0] -Leader $row[$leader] -TemplateOnly:($index -gt 0) @other
            if($LASTEXITCODE){throw 'Could not prepare the mixed arena'}
            $index++
        }
    }
}
"Prepared $index roster templates for --mix under $Output"
