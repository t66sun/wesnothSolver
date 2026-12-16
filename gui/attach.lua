-- Loaded once by initialization. Each start binds a fresh session to the active side.
local detach
local function start(session)
    if detach then detach('released') end
    local folder='~add-ons/'..session..'/'
    local side=wesnoth.current.side
    local team=wesnoth.sides[side]
    local events=wesnoth.game_events
    local function send(line) std_print(session..' '..line) end
    local function local_human()
        return wesnoth.current.side==side and team and team.is_local and team.controller=='human'
            and not wesnoth.current.user_is_replaying
    end
    if not local_human() then send('STOP human'); return end
    if not wesnoth.game_config.debug then send('STOP needs_init'); return end
    for _,other in ipairs(wesnoth.sides) do
        if not other.is_local then send('STOP network'); return end
    end
    local fortune=filesystem.have_file(folder..'fortune.lua')
    local campaign=wesnoth.scenario.type=='scenario' and wesnoth.scenario.campaign
    if fortune and not campaign then
        send('STOP luck_campaign')
        return
    end

    -- Match the protocol delimiters literally. Locale-dependent %c can
    -- classify some UTF-8 continuation bytes as control characters on Windows.
    local function text(v) return (tostring(v or ''):gsub('[\r\n\t]',' ')) end
    local previous=events.on_event
    local handler
    local active=true
    local busy=false
    local waiting=false
    local timeouts=0
    local settling=false
    local function stop(reason)
        if not active then return end
        active=false
        if detach==stop then detach=nil end
        if events.on_event==handler then events.on_event=previous end
        send('STOP '..reason)
    end
    detach=stop
    local function marked(path,token)
        if not filesystem.have_file(path) then return false end
        local ok,flag=pcall(filesystem.read_file,path)
        return ok and flag==token
    end
    local function enabled()
        if not active then return false end
        if not wesnoth.game_config.debug then stop('needs_init'); return false end
        if marked(folder..'active.txt',session) then return true end
        -- During the other sides' turns the released listener is inert, including
        -- for combat and promotion. Keep it only until our next refresh.
        if not waiting then stop('released') end
        return false
    end
    local function resume()
        local ok,id=pcall(filesystem.read_file,folder..'resume.txt')
        if ok and type(id)=='string' and #id==18 and id:match('^WS[0-9a-f]+$') and id~=session and local_human() then
            local path='~add-ons/'..id..'/'
            if marked(path..'active.txt',id) then
                -- Unhook first so the new session captures the campaign callback.
                stop('resume '..id)
                local loaded,err=pcall(start,id)
                if not loaded then std_print(id..' STOP lua '..text(err)) end
                return
            end
        end
        stop('released')
    end
    local function status(s)
        send(table.concat({'STATE',s.turn,s.bank,s.count,#s.ours,#s.enemies},' '))
    end
    local data,bot
    local function play()
        if not enabled() then return end
        if not local_human() then stop('human'); return end
        data.board=nil
        while enabled() and local_human() do
            local score=bot:evaluation({},data)
            if not enabled() or not local_human() then return end
            if data.mode=='late' then
                -- Discard this attempt. Never execute a late choice or reuse its
                -- reply number, even when the budget expired before WD? was sent.
                timeouts=timeouts+1
                local elapsed=wesnoth.ms_since_init()-data.began
                send(table.concat({'LATE',data.seq,timeouts,elapsed,data.limit},' '))
                if timeouts>=10 or elapsed>=10*data.limit then stop('late'); return end
                data.calls=data.calls-1
                data.action=nil
            elseif data.mode=='objective' then
                -- Victory checks run after this callback unwinds. Keep the event
                -- listener, but submit no further actions or end-turn commands.
                if wesnoth.scenario.end_level_data then stop('finished'); return end
                settling=true
                send('SETTLE')
                return
            elseif data.mode~='cli' then stop(data.mode or 'offline'); return
            elseif score==0 then
                if data.failures>=2 or data.calls>150 then stop('blocked'); return end
                waiting=not not campaign
                send('WAIT '..wesnoth.current.turn)
                wesnoth.wml_actions.end_turn{}
                return
            else bot:execution({},data) end
        end
    end
    local function run()
        if busy or not active then return end
        busy=true
        local ok,err=pcall(play)
        busy=false
        if not ok then stop('lua '..text(err)) end
    end
    -- Standard multiplayer advancements come from the unit's legal choices.
    -- Limit this one pending promotion to the first option, on our side only.
    local function advance()
        local ev=wesnoth.current.event_context
        if not ev.x1 or not ev.y1 then return end
        local unit=wesnoth.units.find_on_map{side=side,x=ev.x1,y=ev.y1}[1]
        if not unit or unit.side~=side or not enabled() then return end
        local choices=unit.advances_to
        if choices and #choices>1 then
            unit.advances_to={choices[1]}
            send('ADVANCE '..text(unit.type)..' -> '..text(choices[1]))
        end
    end
    local function attach()
        if not enabled() then return end
        local onCombat
        if fortune then
            local mismatches=0
            local function mismatch(reason)
                mismatches=mismatches+1
                send('MISMATCH '..mismatches..' '..text(reason))
                if mismatches>=5 then stop('luck_rng'); return false end
                return true
            end
            onCombat=wesnoth.require(folder..'fortune.lua').listener(side,enabled,mismatch)
        end
        bot=wesnoth.require(folder..'bot.lua')
        data={live={campaign=wesnoth.scenario.type=='scenario',ai=wesnoth.sides.debug_ai(side).ai,send=send,status=status,allowed=function() return enabled() and local_human() end}}
        data.live.reserveFinish=filesystem.have_file(folder..'finish.txt')
        local map=wesnoth.current.map
        send(table.concat({'HELLO',side,wesnoth.current.turn,map.width,map.height,
            text(team.faction),text(team.faction_name),text(wesnoth.scenario.id),text(wesnoth.scenario.name),
            fortune and 'fortune' or 'normal',campaign and 'campaign' or 'local'},'\t'))
        -- A runtime callback belongs to this game kernel only. Save files do not
        -- carry a controller change or a Lua event that cannot be serialized.
        local refresh='side '..side..' turn refresh'
        handler=function(event)
            if previous then previous(event) end
            if not active then return end
            local name=event:gsub('_',' ')
            -- A time limit can start a new phase or extend the current one.
            -- Wait for the campaign to actually resolve the scenario.
            if name=='victory' or name=='defeat' or name=='scenario end' then
                stop('finished')
                return
            end
            if waiting and name==refresh then
                waiting=false
                if not marked(folder..'active.txt',session) then resume(); return end
            end
            if settling then
                if enabled() and wesnoth.scenario.end_level_data then stop('finished') end
                return
            end
            if onCombat then
                local ok,err=pcall(onCombat,name)
                if not ok then stop('lua '..text(err)); return end
                if not active then return end
            end
            if name=='pre advance' then
                local ok,err=pcall(advance)
                if not ok then send('MANUAL '..text(err)) end
            elseif name==refresh then run() end
        end
        events.on_event=handler
        run()
    end
    local ok,err=pcall(attach)
    if not ok then stop('lua '..text(err)) end
end
return start
