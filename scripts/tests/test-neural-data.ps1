#Requires -Version 7.2
param([string]$Game=$env:WESNOTH_EXE)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$run=Join-Path $root ('scratch/neural-data-test/'+[guid]::NewGuid().ToString('N'))
& "$root/scripts/neural/collect.ps1" -Output $run -Game $Game -Turns 2 -Seed 32
$frames=@(Get-Content -LiteralPath "$run/choices.jsonl" | ForEach-Object { $_ | ConvertFrom-Json })
if($frames.Count -lt 4 -or $frames[0].choice.type -ne 'recruit' -or
   !($frames.choice.type -contains 'move') -or !($frames.choice.type -contains 'end')){
    throw 'Missing Classic decisions'
}
foreach($frame in $frames){
    if(!$frame.fog -or $frame.protocol -ne 1 -or !$frame.tiles -or !$frame.units){throw 'Invalid board'}
    $order=$frame.choice
    if($order.type -eq 'move'){
        $actor=$frame.units | Where-Object at -eq $order.from
        if($actor.side -ne 1 -or $order.to -notin $actor.reach){throw 'Move does not match observation'}
    }
    if($order.type -eq 'recruit' -and $order.hire -notin $frame.roster.index){throw 'Invalid roster index'}
}
"PASS $($frames.Count) Classic orders paired with side-visible protocol v1 observations"
