-- Loaded by the optional Solver core only for multiplayer. The client stays
-- human. All gameplay commands originate in the local UI, outside game events.
if wesnoth.scenario.type~='multiplayer' then return end
local base='~add-ons/WesnothSolver/'
local events=wesnoth.game_events
local current=wesnoth.current
local session,last,busy
local function text(v) return (tostring(v or ''):gsub('[\r\n\t]',' ')) end
local function read(path)
    if not filesystem.have_file(path) then return end
    local ok,value=pcall(filesystem.read_file,path)
    if ok then return value end
end
local function owns(side)
    local team=wesnoth.sides[side]
    return team and team.is_local and team.controller=='human' and current.side==side
        and wesnoth.interface.get_viewing_side()==side and current.user_can_invoke_commands
        and current.synced_state=='unsynced' and not wesnoth.scenario.end_level_data
end
local function stop(s,reason)
    if session~=s then return end
    session=nil
    s.send('STOP '..reason)
end

-- The normal command API uses one-based hexes and zero-based weapon indices.
-- Keep the planner's existing action interface and recheck the live board.
local function actions(s)
    local a={}
    local function ours(u)
        return s.allowed() and u and u.valid and u.side==s.side
    end
    function a.check_recruit(kind,h)
        local leader=s.board.leader
        local u=leader and leader.raw
        return {ok=ours(u) and u.canrecruit and leader.h.keep and h.castle
            and not s.board.occ[h.k] and not wesnoth.sides.is_fogged(s.side,h.x,h.y)
            and wesnoth.unit_types[kind].cost<=s.board.team.gold}
    end
    function a.recruit(kind,h)
        local u=s.board.leader.raw
        wesnoth.sync.invoke_command('recruit',{type=kind,x=h.x,y=h.y,{'from',{x=u.x,y=u.y}}})
        local placed=wesnoth.units.get(h.x,h.y)
        return {ok=placed and placed.side==s.side and placed.type==kind}
    end
    function a.check_move(u,x,y)
        if not ours(u) or u.moves<=0 then return {ok=false} end
        local path,cost=wesnoth.paths.find_path(u,x,y,{viewing_side=s.side})
        if not path or #path<2 or cost>u.moves then return {ok=false} end
        local xs,ys={},{}
        for i,p in ipairs(path) do xs[i],ys[i]=p[1],p[2] end
        s.move={x=table.concat(xs,','),y=table.concat(ys,','),skip_sighted='only_ally'}
        return {ok=true}
    end
    function a.move_full(u,h)
        local x,y=u.x,u.y
        wesnoth.sync.invoke_command('move',s.move)
        local reached=u.valid and u.x==h.x and u.y==h.y
        -- Mark spent movement only in our plan. Never edit live unit stats.
        if reached then s.moved[u.id]=true end
        return {ok=reached,gamestate_changed=not u.valid or u.x~=x or u.y~=y}
    end
    function a.check_attack(u,e,i)
        return {ok=ours(u) and u.attacks_left>0 and u.attacks[i] and e.valid
            and wesnoth.sides.is_enemy(s.side,e.side) and not wesnoth.sides.is_fogged(s.side,e.x,e.y)
            and wesnoth.map.distance_between(u,e)==1}
    end
    function a.attack(u,e,i)
        local left=u.attacks_left
        local _,_,_,def=wesnoth.simulate_combat(u,i,e)
        wesnoth.sync.invoke_command('attack',{
            {'source',{x=u.x,y=u.y}}, {'destination',{x=e.x,y=e.y}},
            weapon=i-1,defender_weapon=def.number-1,attacker_type=u.type,defender_type=e.type,
            attacker_lvl=u.level,defender_lvl=e.level,turn=current.turn,tod=wesnoth.schedule.get_time_of_day(nil).id})
        return {ok=not u.valid or not e.valid or u.attacks_left<left}
    end
    return a
end

local function start(id,finish)
    last=id
    local folder='~add-ons/'..id..'/'
    local function active() return read(folder..'active.txt')==id end
    if not active() then return end
    local s={id=id,side=current.side,active=active,timeouts=0}
    s.send=function(line) std_print(id..' '..line) end
    session=s
    if not owns(s.side) then stop(s,'human'); return end
    s.allowed=function() return session==s and active() and owns(s.side) end
    local function status(b)
        s.board=b
        for _,u in ipairs(b.ready) do if s.moved[u.raw.id] then u.moves=0 end end
        s.send(table.concat({'STATE',b.turn,b.bank,b.count,#b.ours,#b.enemies},' '))
    end
    s.data={live={ai=actions(s),campaign=false,send=s.send,status=status,allowed=s.allowed,reserveFinish=finish}}
    s.bot=wesnoth.require(folder..'bot.lua')
    local map,team=current.map,wesnoth.sides[s.side]
    s.send(table.concat({'HELLO',s.side,current.turn,map.width,map.height,
        text(team.faction),text(team.faction_name),text(wesnoth.scenario.id),text(wesnoth.scenario.name),'normal','multiplayer'},'\t'))
end

local function play(s)
    local data=s.data
    s.moved={}
    data.board=nil
    while s.allowed() do
        local score=s.bot:evaluation({},data)
        if not s.allowed() then break end
        if data.mode=='late' then
            s.timeouts=s.timeouts+1
            local elapsed=wesnoth.ms_since_init()-data.began
            s.send(table.concat({'LATE',data.seq,s.timeouts,elapsed,data.limit},' '))
            if s.timeouts>=10 or elapsed>=10*data.limit then stop(s,'late'); return end
            data.calls=data.calls-1
            data.action=nil
        elseif data.mode~='cli' then stop(s,data.mode or 'offline'); return
        elseif score==0 then
            if data.failures>=2 or data.calls>150 then stop(s,'blocked'); return end
            s.waiting=true
            s.send('WAIT '..current.turn)
            wesnoth.interface.end_turn()
            return
        else
            s.bot:execution({},data)
        end
    end
    stop(s,s.active() and 'human' or 'released')
end

local function poll()
    if session and not session.active() then stop(session,'released') end
    if not session then
        local id,finish=(read(base..'request.txt') or ''):match('^(WS[0-9a-f]+) ([01])$')
        if not id or #id~=18 or id==last then return end
        start(id,finish=='1')
    end
    if session and not session.waiting and owns(session.side) then play(session) end
end

-- The hotkey itself is local. Only the individual game commands go into the
-- action stream. No custom commands or scripts are required on other clients.
wesnoth.wml_actions.wesnoth_solver_tick=function()
    if busy or current.synced_state~='unsynced' then return end
    busy=true
    local ok,err=pcall(poll)
    busy=false
    if not ok and session then stop(session,'lua '..text(err)) end
end
local event,registered=events.on_event,false
events.on_event=function(name)
    if event then event(name) end
    name=name:gsub('_',' ')
    if not registered and (name=='turn refresh' or name=='preload') then
        registered=true
        wesnoth.wml_actions.set_menu_item{
            id='wesnoth_solver_tick',description='Wesnoth Solver',
            use_hotkey='only',synced=false,persistent=false,
            {'default_hotkey',{key='f8'}},
            {'command',{{'wesnoth_solver_tick',{}}}}
        }
    end
    local s=session
    if not s then return end
    if name=='victory' or name=='defeat' or name=='time over' or name=='scenario end' then
        stop(s,'finished')
    elseif name=='side '..s.side..' turn refresh' and s.waiting then
        if not s.active() then stop(s,'released'); return end
        s.waiting=false
        -- The side refresh itself is synced. Wait for an ordinary playable
        -- frame before sending any commands, even on a local hotseat map.
        s.send('READY')
    end
end
std_print('WSMP CLIENT 1')
