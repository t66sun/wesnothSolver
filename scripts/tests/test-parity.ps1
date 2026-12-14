#Requires -Version 7.2
# Same-kernel comparison. Read the pre-port policy from Git, run it as a
# passive observer, then execute only the managed engine's selected order.
param([string]$Game=$env:WESNOTH_EXE,[int]$Turns=8,[int]$Seed=32,[switch]$Campaign)
$ErrorActionPreference='Stop'
if(!$Game){$Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe'}
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$dir=Join-Path $root ('scratch/parity/'+[guid]::NewGuid().ToString('N'))
$addon=Join-Path $dir 'data/add-ons/WesDuel'
$old=Join-Path $dir 'data/add-ons/Reference'
$null=New-Item -ItemType Directory -Path $addon,$old -Force
$before='e1e30813d0253fa43818b96f57a502d63ada3ff0'
foreach ($module in 'board','bot','campaign','mission','movement','recruit','tactics','turn','forecast') {
    $content=(git -C $root show "${before}:src/$module.lua") -join [char]10
    if($LASTEXITCODE){throw 'The parity test needs the pre-port revision in local Git history'}
    $content=$content.Replace('~add-ons/WesDuel/','~add-ons/Reference/')
    if($module -eq 'bot'){
        $content=$content.Replace('emit(data,payload)',@'
    data.last=list
    data.mode='cli'
    std_print('REF '..payload:match('^WD%? %d+ (.*)$'))
    do return nil end
'@)
    }
    $content|Set-Content "$old/$module.lua" -Encoding utf8NoBOM
}
Copy-Item "$root/src/*.lua" -Destination $addon
(Get-Content "$root/src/ai.cfg" -Raw).Replace('bot.lua','compare.lua')|Set-Content "$addon/ai.cfg"
@'
local reference=wesnoth.require '~add-ons/Reference/bot.lua'
local bot=wesnoth.require '~add-ons/WesDuel/bot.lua'
local refboard=wesnoth.require '~add-ons/Reference/board.lua'
local wrapper={}
local function live()
    return {campaign=CAMPAIGN,ai=ai,allowed=function()return true end,status=function()end,send=function()end}
end
function wrapper:evaluation(cfg,data)
    data.live=live()
    data.live.send=std_print
    data.reference=data.reference or {live=live()}
    reference:evaluation(cfg,data.reference)
    local score=bot:evaluation(cfg,data)
    local a=data.action
    if a then
        local found=false
        for _,p in ipairs(data.reference.last or {}) do
            if p.kind==a.kind and p.to.k==a.to.k and p.type==a.type and p.id==a.id and
                (not p.actor or p.actor.h.k==a.actor.h.k) and
                (not p.target or (p.target.h.k==a.target.h.k and p.weapon==a.weapon)) then
                found=true
                if p.goal and p.goal.village and refboard.distance(p.to,p.goal)<=p.actor.speed then
                    data.reference.reserved[p.goal.k]=true
                end
                break
            end
        end
        assert(found,'managed action missing from reference list')
    end
    return score
end
function wrapper:execution(cfg,data) return bot:execution(cfg,data) end
return wrapper
'@.Replace('CAMPAIGN',$Campaign.IsPresent.ToString().ToLowerInvariant())|Set-Content "$addon/compare.lua"
$asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root/release/WesDuel.exe"))
$engine=[Activator]::CreateInstance($asm.GetType('SolverSession'))
$opt=@('--wnoconsole','--no-log-to-file','--nogui','--nodelay','--nosound','--exit-at-end',
    '--multiplayer','--era','era_default','--scenario','multiplayer_Hamlets',
    '--userdata-dir',$dir,'--userconfig-dir',$dir,'--usercache-dir',"$dir/cache",
    '--turns',$Turns,'--controller','1:ai','--controller','2:ai','--side','1:Undead','--side','2:Loyalists',
    '--parm','1:fog:yes','--parm','2:fog:yes','--rng-seed',$Seed,'--ai-config','1:~add-ons/WesDuel/ai.cfg')
function Normalize-Wire([string]$payload) {
    # Only the wall-clock budget may vary between observations.
    return $payload -replace '@\d+,','@,'
}
$reference=$null
$count=$different=$combats=0
$log=& $Game @opt 2>&1 | ForEach-Object {
    $line="$_"
    if($line.StartsWith('REF ')) { $reference=$line.Substring(4) }
    elseif($line -match '^WD\? (\d+(?:\.\d+)?) (.*)$') {
        $step=$matches[1]
        $answer=$engine.Reply($matches[2])
        [IO.File]::WriteAllText("$addon/answer.txt","$step $answer"+[char]10)
        if(!$answer.StartsWith('Q ')) {
            $count++
            if($null -ne $reference -and $reference.Split('#')[0] -match '(^|;)-?\d+,'){$combats++}
            if($null -eq $reference -or (Normalize-Wire $reference) -cne (Normalize-Wire $engine.Payload)){
                $different++
                [IO.File]::WriteAllLines("$dir/diff-$count.txt",[string[]]@($reference,$engine.Payload))
            }
            $reference=$null
        }
    } else { $line }
}
$code=$LASTEXITCODE
$log|Set-Content "$dir/trace.log"
"observations=$count withAttacks=$combats differences=$different dir=$dir"
if($code -ne 0 -or !$count -or $different -or ($log -match 'error (scripting|lua|ai)|^WD! .* skipped')){
    throw "Native parity failed. See $dir"
}
