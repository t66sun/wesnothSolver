#Requires -Version 7
param([Parameter(Mandatory)][string]$Directory,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$repoRoot=(Resolve-Path "$PSScriptRoot/../..").Path
if(Test-Path -LiteralPath $Output){throw 'Use a new output file'}
$exe=(Resolve-Path "$repoRoot/release/WesDuel.exe").Path
$sha=(Get-FileHash $exe).Hash
$solver=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe)).GetType('Planner')
$choose=$solver.GetMethod('Choose')
$stats=$solver.GetProperty('LastSearch')
# Run the no-board variant first to clear any saved future. Compare the
# same legal orders, weights, time budget, beam, focus fire and UCT.
$rows=foreach($case in Import-Csv "$Directory/panel.csv") {
    $name="$($case.Map)-$($case.Seed)-$($case.Seat)"
    $frame=0
    foreach($row in (Get-Content -LiteralPath "$Directory/$name.frames")) {
        if(!$row.StartsWith('FRAME ') -or !$row.Contains('@') -or !$row.Contains('~')) {throw "Missing snapshot in $name"}
        $inputLine=$row.Substring(6)
        $short=$inputLine.Substring(0,$inputLine.IndexOf('~'))
        $count=$short.Substring(0,$short.IndexOf('#')).TrimEnd(';').Split(';').Count
        $without=$choose.Invoke($null,@($short))
        $with=$choose.Invoke($null,@($inputLine))
        if([Math]::Min($without,$with) -lt 0 -or [Math]::Max($without,$with) -gt $count){throw "Invalid choice for $name"}
        $report=$stats.GetValue($null)
        $depth=0; $fog=0
        if($report -match 'plies=(\d+) .*ismcts=(\d+) ') {$depth=[int]$Matches[1];$fog=[int]$Matches[2]}
        $frame++
        [pscustomobject]@{Game=$name;Frame=$frame;Orders=$count;WithoutBoard=$without;WithBoard=$with;
            Plies=$depth;InfoRollouts=$fog;Changed=[int]($without -ne $with)}
    }
    if($frame -ne [int]$case.Frames){throw "Incomplete capture for $name"}
}
if(!$rows.Count -or (Get-FileHash $exe).Hash -ne $sha){throw 'Invalid replay or changed solver'}
$rows|Export-Csv -LiteralPath $Output -NoTypeInformation -UseQuotes AsNeeded
$rows|Group-Object Plies|ForEach-Object {
    [pscustomobject]@{Plies=$_.Name;Frames=$_.Count;Differences=($_.Group|Measure-Object Changed -Sum).Sum}
}
