#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory,ParameterSetName='Evaluate')][string]$Package,
    [Parameter(ParameterSetName='Evaluate')][switch]$Prepare,
    [Parameter(ParameterSetName='Evaluate')][switch]$TemplateOnly,
    [Parameter(ParameterSetName='Evaluate')][Parameter(Mandatory,ParameterSetName='Control')][switch]$DefaultAI,
    [Parameter(Mandatory,ParameterSetName='Control')][switch]$Classic,
    [Parameter(Mandatory,ParameterSetName='Collect')][switch]$Collect,
    [Parameter(Mandatory)][string]$Output,
    [string]$Game=$env:WESNOTH_EXE,
    [string]$Model='hamlets.wsnn',
    [string]$Faction='Undead', [string]$Leader='Revenant',
    [string]$SecondFaction, [string]$SecondLeader,
    [int[]]$Seeds=@(17011,17012,17013,17014),
    [ValidateRange(1,100)][int]$Turns=60,
    [ValidateRange(1,6)][int]$Parallel=2
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$Game=(Get-Item -LiteralPath $Game).FullName
if($Prepare -and $DefaultAI){throw 'The reusable learning arena requires two managed seats'}
if($TemplateOnly -and !$Prepare){throw 'Use -TemplateOnly with -Prepare to build an alternate roster'}
if($Collect -or $Classic){
    $id='classic'
    $Model=''
}else{
    $Package=(Get-Item -LiteralPath $Package).FullName
    $id=Split-Path -Leaf $Package
    if($id -in 'classic','baseline','rollout' -or $Model -notmatch '^[\w.-]+\.wsnn$'){throw 'Expected a neural package and model'}
}
$cfgs=Get-ChildItem "$(Split-Path -Parent $Game)/data/multiplayer/factions/*-default.cfg"
function Get-ArenaRoster([string]$Name,[string]$Chief){
    $cfg=$cfgs | Where-Object { Select-String -LiteralPath $_.FullName -Quiet -Pattern ('^\s*id='+[regex]::Escape($Name)+'\s*$') } | Select-Object -First 1
    if(!$cfg){throw 'Unknown default faction'}
    $source=Get-Content -LiteralPath $cfg.FullName -Raw
    $choices=[regex]::Match($source,'(?m)^    leader=(.+)$').Groups[1].Value.Trim().Split(',')
    if($Chief -cnotin $choices){throw 'Expected a leader of the selected faction'}
    $list=[regex]::Match($source,'(?m)^    recruit=(.+)$').Groups[1].Value.Trim()
    $text=$source -replace '(?m)^    (type|leader|random_leader)=.*$',('    $1='+$Chief)
    return @{text=$text; roster=$list}
}
$primary=Get-ArenaRoster $Faction $Leader
$fixed=$primary.text
$roster=$primary.roster
$config=@{game=$Game; faction=$Faction; leader=$Leader; roster=$roster; engine=$id}
if($SecondFaction -or $SecondLeader){
    if(!$SecondLeader -or !$SecondFaction -or $SecondFaction -eq $Faction){throw 'Expected a different second faction and its leader'}
    $other=Get-ArenaRoster $SecondFaction $SecondLeader
    $config.second=@{faction=$SecondFaction;leader=$SecondLeader;roster=$other.roster}
    $fixed+=[Environment]::NewLine+$other.text
    $Faction+='|'+$SecondFaction
    $Leader+='|'+$SecondLeader
    $roster+='|'+$other.roster
}
$opening=''
if($DefaultAI -or $Prepare){
    $opening=@"
    [event]
        name=prestart
        [lua]
            code=<<
                local a,b=wesnoth.sides[1],wesnoth.sides[2]
                local function chief(i)
                    return wesnoth.units.find_on_map{side=i,canrecruit=true}[1].type
                end
                std_print(string.format('MIRROR %s / %s fog=%s,%s shroud=%s,%s',
                    chief(1),chief(2),tostring(a.fog),tostring(b.fog),tostring(a.shroud),tostring(b.shroud)))
            >>
        [/lua]
    [/event]
"@
}
$era=@"
#ifdef MULTIPLAYER
[era]
    id=neural_mirror
    name="Neural mirror"
    type=hybrid
$fixed
    {QUICK_4MP_LEADERS}
$opening
[/era]
#endif
"@
$bot=Get-Content -LiteralPath "$root/src/bot.lua" -Raw
$bot=$bot.Replace("else std_print(line) end","else std_print('WD'..wesnoth.current.side..' '..line) end")
$bot=$bot.Replace("local prefix=id..' '","local prefix=wesnoth.current.side..'/'..id..' '")
$work=(New-Item -ItemType Directory -Path $Output).FullName
$prepared=$false
function New-ArenaDirectory([string]$Name){
    $dir=(New-Item -ItemType Directory -Path "$work/$Name").FullName
    $addon=(New-Item -ItemType Directory -Path "$dir/data/add-ons/WesDuel").FullName
    Copy-Item -LiteralPath "$root/src/board.lua","$root/src/ai.cfg" -Destination $addon
    Set-Content -LiteralPath "$addon/_main.cfg" -Value $era -Encoding utf8NoBOM
    Set-Content -LiteralPath "$addon/bot.lua" -Value $bot -Encoding utf8NoBOM
    return $dir
}
if($Prepare){
    $null=New-ArenaDirectory 'template'
    $config | ConvertTo-Json | Set-Content -LiteralPath "$work/arena.json" -Encoding utf8NoBOM
    if($TemplateOnly){return}
}
$bin=(New-Item -ItemType Directory -Path "$work/bin").FullName
$hostFile="$bin\NeuralArena.exe"
try {
    if($Collect){
        $refs=@('/define:COLLECT','/main:NeuralArena','/r:System.IO.Compression.dll',"$root\src\*.cs","$root\neural\RecordClassic.cs")
    }else{
        $hashFiles=@("$bin/WesDuel.exe")
        if(!$Classic){
            $engine=(New-Item -ItemType Directory -Path "$bin/engines/$id/models").FullName
            Copy-Item -LiteralPath "$Package/NeuralDemo.exe","$Package/engine.json" -Destination (Split-Path -Parent $engine)
            Copy-Item -LiteralPath "$Package/models/$Model" -Destination $engine
            $hashFiles+="$engine/$Model","$bin/engines/$id/NeuralDemo.exe"
        }
        Copy-Item -LiteralPath "$root/release/WesDuel.exe" -Destination $bin
        Get-FileHash -LiteralPath $hashFiles |
            ForEach-Object { "$($_.Hash)  $(Split-Path -Leaf $_.Path)" } | Set-Content -LiteralPath "$work/hashes.txt"
        $refs=@("/r:$bin\WesDuel.exe")
    }
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 "/out:$hostFile" @refs "$root\tests\NeuralArena.cs"
    if($LASTEXITCODE){throw 'Arena build failed'}
    if($Prepare){
        $prepared=$true
        return
    }
    $sides=if($Collect){1}else{1,2}
    $games=foreach($seed in $Seeds){
        foreach($side in $sides){
            $dir=New-ArenaDirectory "$seed-$side"
            [pscustomobject]@{Dir=$dir;Seed=$seed;Side=$side}
        }
    }
    $games | ForEach-Object -Parallel {
        $log="$($_.Dir)/game.log"
        $extra=@(if($using:DefaultAI){'@default'})
        & $using:hostFile $using:Game $_.Dir $using:Faction $using:Leader $using:roster $_.Seed $_.Side $using:id $using:Model $using:Turns @extra *> $log
        if($LASTEXITCODE){throw "Invalid game. See $log"}
        Get-Content -LiteralPath $log -Tail 1
    } -ThrottleLimit $Parallel | Tee-Object -FilePath "$work/results.txt"
    if(@(Select-String -LiteralPath "$work/results.txt" -Pattern '^RESULT (win|loss|draw) ').Count -ne $games.Count){
        throw 'Incomplete match suite'
    }
} finally {
    foreach($path in "$bin\WesDuel.exe","$bin/engines/$id/NeuralDemo.exe",$hostFile){
        if(!$prepared -and (Test-Path -LiteralPath $path)){Remove-Item -LiteralPath $path}
    }
}
