#Requires -Version 7.2
param([string]$Game=$env:WESNOTH_EXE,[string[]]$Cases=@('off','default','deterministic','biased','four','five','settle','retry','ten','extreme','kill','fairKill','exit','hold','peril','reconnect','switchOff','cancelResume','extend'))
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
if(!$Game) { $Game='D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe' }
$gui=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root/release/WesnothSolver.exe"))
$hidden=[Reflection.BindingFlags]'Instance,NonPublic'
$type=$gui.GetType('LiveSession')
$target=[Activator]::CreateInstance($gui.GetType('ExistingGame'),$true)
$save=Get-Content "$root/tests/fortune-scenario.cfg" -Raw

# Use the shipped installer and decision protocol in a private local game.
# In plugin mode Wesnoth stays in its title loop after returning from a save.
# Mark that boundary so the harness can stop its own isolated process there.
foreach($mode in $Cases) {
    $room=Join-Path $root ('scratch/fortune-tests/'+[guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path "$room/saves","$room/data/add-ons/Trial" -Force
    $target.GetType().GetField('Root',$hidden).SetValue($target,$room)
    $reserve=$mode -in 'kill','fairKill','exit','hold'
    $cheat=$mode -notin 'off','fairKill','peril','switchOff','extend'
    $session=[Activator]::CreateInstance($type,$hidden,$null,@($target,$cheat,$reserve),$null)
    $token=$type.GetField('token',$hidden).GetValue($session)
    $previous=$null
    $scenario=$save
    $receive=$type.GetMethod('Receive',$hidden)
    $rng=switch($mode) { {$_ -in 'off','deterministic','switchOff'} {'deterministic'} 'biased' {'biased'} default {''} }
    $setup=switch($mode) {
        {$_ -in 'reconnect','switchOff','cancelResume'} {
            # Exhaust the first turn, release during the AI turn and start a
            # fresh session only on the original side's next refresh.
            $previous=[Activator]::CreateInstance($type,$hidden,$null,@($target,(!$cheat),$false),$null)
            $oldToken=$type.GetField('token',$hidden).GetValue($previous)
            $between=@'
        name=side 2 turn 1 refresh
        [lua]
            code=<<
                std_print('TRIAL RECONNECT')
                local limit=wesnoth.ms_since_init()+4000
                while not filesystem.have_file('~add-ons/Trial/posted') do
                    assert(wesnoth.ms_since_init()<limit,'missing handoff')
                end
                wesnoth.wml_actions.end_turn{}
            >>
        [/lua]
    [/event]
    [event]
        name=side 2 turn 2 refresh
'@
            $scenario=$save.Replace('        name=side 2 turn refresh',$between).Replace('SESSION_ID',$oldToken)
            @'
                local u=wesnoth.units.get('One')
                u.moves,u.attacks_left=0,0
                delay=wesnoth.interface.delay
'@
        }
        {$_ -in 'settle','kill','fairKill'} { "wesnoth.units.get('Two').hitpoints=1" }
        'exit' {
            @'
                wesnoth.wml_actions.item{x=1,y=2,image='scenery/signpost.png'}
                wesnoth.sides[1].objectives='<span foreground="#00ff00">Move any unit to the signpost</span>'
'@
        }
        'hold' {
            @'
                wesnoth.scenario.turns=1
                wesnoth.sides[1].objectives='<span foreground="#00ff00">Survive until turns run out</span>'
'@
        }
        'extend' {
            # Campaigns such as Eastern Invasion start a second phase at the turn limit.
            $extension=@'
        name=side 2 turn 1 refresh
        [lua]
            code=<<wesnoth.wml_actions.end_turn{}>>
        [/lua]
    [/event]
    [event]
        name=time over
        [modify_turns]
            value=-1
        [/modify_turns]
        [lua]
            code=<<std_print('TRIAL EXTENDED')>>
        [/lua]
    [/event]
    [event]
        name=side 2 turn 2 refresh
'@
            $scenario=$save.Replace('turns=2','turns=1').Replace('        name=side 2 turn refresh',$extension)
            @'
                local leader=wesnoth.units.get('One')
                leader.moves,leader.attacks_left=0,0
                -- Keep the no-op headless delay in the second refresh as well.
                delay=wesnoth.interface.delay
'@
        }
        'peril' {
            @'
                local bot=wesnoth.require '~add-ons/SESSION_ID/bot.lua'
                local evaluate=bot.evaluation
                function bot:evaluation(cfg,data)
                    if data.seq==1 then
                        local leader=wesnoth.units.get('One')
                        leader.moves=0
                        leader.hitpoints=1
                    end
                    return evaluate(self,cfg,data)
                end
'@
        }
        {$_ -in 'four','five'} {
            # Invert selected event reports at the listener boundary. Keep the
            # real combat, including correct strikes between errors, untouched.
            @'
                local fortune=wesnoth.require '~add-ons/SESSION_ID/fortune.lua'
                local original=fortune.listener
                function fortune.listener(...)
                    local observe=original(...)
                    local index=0
                    return function(name)
                        local who,result=name:match('^(%a+) (%a+)$')
                        if (who=='attacker' or who=='defender') and (result=='hits' or result=='misses') then
                            index=index+1
                            if index%2==1 and index<=('CASE'=='four' and 7 or 9) then
                                name=who..(result=='hits' and ' misses' or ' hits')
                            end
                        end
                        observe(name)
                    end
                end
'@.Replace('CASE',$mode)
        }
        {$_ -in 'retry','ten','extreme'} {
            # Expire scans and replies on opposite sides of a successful attack.
            # Move the test clock instead of sleeping or changing shipped code.
            @'
                local test='CASE'
                local bot=wesnoth.require '~add-ons/SESSION_ID/bot.lua'
                local evaluate=bot.evaluation
                function bot:evaluation(cfg,data)
                    local status,send=data.live.status,data.live.send
                    local i=(data.seq or 0)+1
                    if test~='retry' or i<5 or (i>5 and i<=10) then
                        local function expire()
                            data.began=wesnoth.ms_since_init()-data.limit*(test=='extreme' and 10 or 1)-1
                        end
                        if i%2==1 then data.live.status=function(s) status(s); expire() end
                        else data.live.send=function(line)
                            send(line)
                            if line:sub(1,3)=='WD?' then expire() end
                        end end
                    end
                    local score=evaluate(self,cfg,data)
                    data.live.status,data.live.send=status,send
                    return score
                end
'@.Replace('CASE',$mode)
        }
        default {''}
    }
    $scenario.Replace('-- EXTRA_TEST_SETUP',$setup).Replace('SESSION_ID',$token).Replace('RNG_MODE',$rng) | Set-Content "$room/saves/fortune"
    @'
[campaign]
    id=FortuneTrial
    name="Fortune Trial"
    define=FORTUNE_TRIAL
    first_scenario=fortune_trial
[/campaign]
'@ | Set-Content "$room/data/add-ons/Trial/_main.cfg"
    @'
return function()
    local titles = 0
    while true do
        local _, context, info = coroutine.yield()
        if context.skip_dialog then context.skip_dialog({}) end
        if context.quit and info.name == 'Game' then context.quit({}) end
        if info.name == 'titlescreen' then titles = titles + 1 end
        if titles > 2 then std_print('TRIAL RETURNED'); return end
    end
end
'@ | Set-Content "$room/plugin.lua"
    $opts=@('--wnoconsole','--no-log-to-file','--nogui','--nodelay','--nosound','--debug',
        '--plugin',"$room/plugin.lua",'--load','fortune','--userdata-dir',$room,
        '--userconfig-dir',$room,'--usercache-dir',"$root/scratch/fortune-tests/cache")
    try {
        $type.GetMethod('Install',$hidden).Invoke(($previous ?? $session),$null)
        # The headless fixture supplies the same factory that initialization loads in the GUI.
        $initial=$type.GetField('folder',$hidden).GetValue(($previous ?? $session))
        $inputStream=$gui.GetManifestResourceStream('attach.lua')
        $outputStream=[IO.File]::Create((Join-Path $initial 'attach.lua'))
        try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose(); $inputStream.Dispose() }
        $start=[Diagnostics.ProcessStartInfo]::new($Game)
        foreach($arg in $opts) { $start.ArgumentList.Add($arg) }
        $start.UseShellExecute=$false
        $start.WindowStyle='Hidden'
        $start.RedirectStandardOutput=$start.RedirectStandardError=$true
        $proc=[Diagnostics.Process]::Start($start)
        $errors=$proc.StandardError.ReadToEndAsync()
        $watch=[Diagnostics.Stopwatch]::StartNew()
        $log=[Collections.Generic.List[string]]::new()
        try {
            while($watch.Elapsed.TotalSeconds -lt 30) {
                $next=$proc.StandardOutput.ReadLineAsync()
                if(!$next.Wait(15000) -or $null -eq $next.Result) { break }
                $line=$next.Result
                $log.Add($line)
                if($line -eq 'TRIAL RETURNED') { break }
                if($previous -and $line.StartsWith("$oldToken ")) { $null=$receive.Invoke($previous,@($line)) }
                if($previous -and $line -eq 'TRIAL RECONNECT') {
                    $type.GetMethod('Cancel',$hidden).Invoke($previous,$null)
                    $type.GetMethod('Cleanup',$hidden).Invoke($previous,$null)
                    $type.GetMethod('Install',$hidden).Invoke($session,$null)
                    $field=$type.GetField('Pending',$hidden)
                    $ticket=[Activator]::CreateInstance($field.FieldType,$true)
                    $field.FieldType.GetField('Token',$hidden).SetValue($ticket,$oldToken)
                    $field.SetValue($session,$ticket)
                    $file=[IO.File]::Create("$room/cursor")
                    try {
                        if(!$type.GetMethod('QueueResume',$hidden).Invoke($session,@($file))) { throw 'No handoff' }
                    } finally { $file.Dispose() }
                    if($mode -eq 'cancelResume') {
                        $type.GetMethod('Cancel',$hidden).Invoke($session,$null)
                        $type.GetMethod('Cleanup',$hidden).Invoke($session,$null)
                    }
                    Set-Content "$room/data/add-ons/Trial/posted" 'yes'
                }
                if($line.StartsWith("$token ")) { $null=$receive.Invoke($session,@($line)) }
            }
            if(!$proc.HasExited) { $proc.Kill(); $proc.WaitForExit() }
            $log.AddRange($errors.Result.Split([char]10))
        } finally {
            if(!$proc.HasExited) { $proc.Kill() }
            $proc.Dispose()
        }
        $log | Set-Content "$room/test.log"
        $log | Where-Object {$_ -match '^(STRIKE|TRIAL)| STOP | PICK | LATE | MISMATCH | SETTLE|error (scripting|lua)'}
        $bad=$log -notcontains 'TRIAL RETURNED' -or ($log -match 'error (scripting|lua)')
        $late=@($log -match ' LATE ').Count
        $mismatches=@($log -match ' MISMATCH ').Count
        $unfavorable=$log -match '^STRIKE (1 attacker misses|1 defender hits|2 attacker hits|2 defender misses)$'
        if($mode -eq 'cancelResume') {
            $bad=$bad -or $log -notcontains "$oldToken STOP released" -or ($log -match "^$token |^STRIKE") -or
                (Test-Path "$room/data/add-ons/$oldToken") -or (Test-Path "$room/data/add-ons/$token")
        } elseif($mode -eq 'extend') {
            $bad=$bad -or $log -notcontains 'TRIAL EXTENDED' -or $log -notcontains "$token WAIT 1" -or
                $log -notcontains "$token WAIT 2" -or $log -notcontains "$token STOP finished" -or
                $log.IndexOf("$token STOP finished") -lt $log.IndexOf("$token WAIT 2")
        } elseif($reserve) {
            $expected=switch($mode) { 'exit' {'finish_move 1,2'} 'hold' {'finish_turn'} default {'finish_attack 3,2'} }
            $bad=$bad -or $log -notcontains "$token STOP $expected" -or ($log -match ' WAIT | PICK .* end$|^STRIKE 2')
            if($mode -ne 'hold') { $bad=$bad -or ($log -match ' PICK |^STRIKE') }
        } elseif($mode -in 'ten','extreme') {
            $expected=if($mode -eq 'ten'){10}else{1}
            $bad=$bad -or $late -ne $expected -or ($log -match ' PICK | WAIT |^STRIKE') -or $log -notcontains "$token STOP late"
        } elseif($mode -eq 'settle') {
            $bad=$bad -or $log -notcontains "$token SETTLE" -or $log -notcontains "$token STOP finished" -or ($log -match ' WAIT | STOP objective')
        } elseif($mode -eq 'five' -or ($mode -eq 'biased' -and $mismatches -ge 5)) {
            $bad=$bad -or $mismatches -ne 5 -or $log -notcontains "$token STOP luck_rng" -or !($log -match ' MISMATCH 5 ')
        } elseif($mode -eq 'biased') {
            $bad=$bad -or !$mismatches -or $log -notcontains "$token STOP finished"
        } else {
            if($mode -eq 'four') { $bad=$bad -or $mismatches -ne 4 -or !($log -match ' MISMATCH 4 ') }
            elseif($mismatches) { $bad=$true }
            $bad=$bad -or @($log -match ' PICK \d+ \d+ \d+ attack$').Count -ne 1
            if($previous) {
                $confirmed=if($cheat){'fortune'}else{'normal'}
                $bad=$bad -or $log -notcontains "$oldToken WAIT 1" -or $log -notcontains "$oldToken STOP resume $token" -or
                    !($log -match "^$token HELLO\t1\t2\t.*\t$confirmed\tcampaign$") -or @($log -match ' HELLO\t').Count -ne 2
            }
            if($mode -eq 'retry') { $bad=$bad -or $late -ne 9 -or !($log -match ' PICK 11 \d+ \d+ end$') }
            $bad=$bad -or $log -notcontains "$token STOP finished" -or $log -notcontains 'RETURN true'
            if(!$cheat) {
                if($mode -eq 'peril') { $bad=$bad -or $log -notcontains "$token WAIT 1" }
                else { $bad=$bad -or !$unfavorable }
            } else {
                $bad=$bad -or $unfavorable
                foreach($expected in '1 attacker hits','1 defender misses','2 attacker misses','2 defender hits') {
                    if($log -notcontains "STRIKE $expected") { $bad=$true }
                }
            }
        }
        if($bad) { throw "Campaign adapter failed for $mode. See $room/test.log" }
        "PASS live campaign $mode"
    } finally {
        $type.GetMethod('Cleanup',$hidden).Invoke($session,$null)
        if($previous) { $type.GetMethod('Cleanup',$hidden).Invoke($previous,$null) }
    }
}
