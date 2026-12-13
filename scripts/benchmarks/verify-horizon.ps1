#Requires -Version 7
param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference='Stop'
& "$PSScriptRoot/verify-search.ps1" -Directory $Directory
$extra=foreach($result in (Import-Csv "$Directory/search.csv")) {
    $file="$Directory/$($result.Opponent)-$($result.Seed)-$($result.Side).log"
    $sum=[ordered]@{Boards=0;MaxPlies=0;ThreePlus=0;FourPlus=0;FivePlus=0;Six=0;
        PlayedTurns=0L;Nodes=0L;StarCuts=0L;Extensions=0L;InfoRollouts=0L;InfoNodes=0L;Reveals=0L;Hits=0L;Reused=0L}
    foreach($line in Get-Content -LiteralPath $file) {
        if($line -notmatch '^SEARCH .* units=') {continue}
        if($line -notmatch ' units=(\d+) zones=(\d+) plies=([1-6]) turns=(\d+) nodes=(\d+) cuts=(\d+) extensions=(\d+) contacts=(\d+) ismcts=(\d+) info_nodes=(\d+) reveals=(\d+) hits=(\d+) reused=(\d+)$') {
            throw "Incomplete planning record in $file"
        }
        $plies=[int]$Matches[3]
        if(($plies -gt 1 -and [int]$Matches[5] -lt 1) -or [int]$Matches[11] -gt [int]$Matches[9] -or
           ([int]$Matches[8] -eq 0 -and [int]$Matches[9] -ne 0)) {throw "Inconsistent search counters in $file"}
        $sum.Boards++
        $sum.MaxPlies=[Math]::Max($sum.MaxPlies,$plies)
        if($plies -ge 3){$sum.ThreePlus++}
        if($plies -ge 4){$sum.FourPlus++}
        if($plies -ge 5){$sum.FivePlus++}
        if($plies -eq 6){$sum.Six++}
        $sum.PlayedTurns+=[long]$Matches[4]
        $sum.Nodes+=[long]$Matches[5]
        $sum.StarCuts+=[long]$Matches[6]
        $sum.Extensions+=[long]$Matches[7]
        $sum.InfoRollouts+=[long]$Matches[9]
        $sum.InfoNodes+=[long]$Matches[10]
        $sum.Reveals+=[long]$Matches[11]
        $sum.Hits+=[long]$Matches[12]
        $sum.Reused+=[long]$Matches[13]
    }
    if(!$sum.ThreePlus -or $sum.Boards -gt [int]$result.Searches) {throw "No verified lookahead in $file"}
    foreach($field in $sum.Keys){$result | Add-Member -NotePropertyName $field -NotePropertyValue $sum[$field]}
    $result
}
$extra | Export-Csv "$Directory/horizon.csv" -NoTypeInformation -UseQuotes AsNeeded
