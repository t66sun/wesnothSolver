local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local recruit=wesnoth.require '~add-ons/WesDuel/recruit.lua'
local tactics=wesnoth.require '~add-ons/WesDuel/tactics.lua'
local movement=wesnoth.require '~add-ons/WesDuel/movement.lua'
local describe=wesnoth.require '~add-ons/WesDuel/turn.lua'
local now=wesnoth.ms_since_init
local M={}
local function emit(data,line)
    if data.live then data.live.send(line) else std_print(line) end
end
local function pos(h) return h.x..','..h.y end
local function label(a)
    if not a then return 'end' end
    if a.kind=='recruit' or a.kind=='recall' then return a.kind..' '..a.type..' '..pos(a.to) end
    local desc=a.kind..' '..a.actor.type..' '..pos(a.actor.h)..'>'..pos(a.to)
    if a.target then desc=desc..' '..a.target.type..'@'..pos(a.target.h)..' w'..a.weapon end
    return desc
end
local function finish(data,detail)
    local ms=now()-data.began
    emit(data,table.concat({'WD!',data.seq,ms,data.limit,data.mode,data.turn,data.desc,detail or ''},' '))
    data.action=nil
end

-- Numeric sidecar for the shared position evaluator. Keep the candidate
-- indices and the legacy score stream intact for both planning modes.
local function rollout(s,list,payload)
    local function material(units)
        local value=0
        for _,u in ipairs(units) do value=value+u.cost*(.42+.58*u.hp/u.max) end
        return value
    end
    local own=material(s.ours)+s.bank+4*s.count
    local enemy=material(s.enemies)+(s.reserve or 0)
    for _,h in ipairs(s.board.villages) do
        local side=s.owner[h.k]
        if side>0 and wesnoth.sides.is_enemy(s.side,side) then enemy=enemy+4 end
    end
    local left=wesnoth.scenario.turns
    left=left>0 and math.max(1,left-s.turn+1) or 5
    local extra={'#'..math.floor(100*(own-enemy)/math.max(1,own+enemy))..','..left..';'}
    local function tenths(n) return math.floor(n*10+.5) end
    local length=#payload+32
    for i,p in ipairs(list) do
        local a,e,h=p.actor,p.target,p.to
        if not a then return payload end
        local income=0
        if h.village then
            local side=s.owner[h.k]
            if side==0 then income=1 elseif wesnoth.sides.is_enemy(s.side,side) then income=2 end
        end
        local progress=0
        if s.courier then
            local goal=a==s.courier and s.objective or s.courier.h
            progress=B.distance(a.h,goal)-B.distance(h,goal)
            if a==s.courier then progress=progress*3 end
        end
        local row=table.concat({i,a.hp,a.max,a.cost,e and e.max or 0,e and e.cost or 0,
            tenths(B.risk(s,a,a.h)),tenths(p.other or B.risk(s,a,h)),tenths(p.full or B.risk(s,a,h)),
            income,progress,(a.protected or a.leader) and 1 or 0,p.damageOdds or '',p.lossOdds or ''},',')..';'
        length=length+#row
        -- Never let a partially described set bias the result or truncate
        -- the 128 KiB line in the desktop log reader.
        if length>122880 then return payload end
        extra[#extra+1]=row
    end
    return payload..table.concat(extra)
end

-- One message per decision. Only numeric data crosses this boundary. The file
-- is a sequenced acknowledgement, never loaded as code or as a file name.
local function decide(data,list,s)
    local msg={'WD? '..data.seq..' '}
    local chosen,score=0,0
    for i,a in ipairs(list) do
        if a.score>score then chosen=i;score=a.score end
        local value=math.floor(a.score*100)
        if a.target then
            local e=a.target
            msg[#msg+1]=table.concat({value,a.actor.h.k,a.to.k,e.h.k,e.hp,(e.leader and not s.objective) and 1 or 0,
                math.floor(a.damage*100),math.floor(a.kill*1000),math.floor(a.isolated*100)},',')..
                (a.odds and ','..a.odds or '')..';'
        else msg[#msg+1]=value..';' end
    end
    data.searchMs=0
    local payload=table.concat(msg)
    if #list>1 and not data.baseline and now()-data.began<data.limit-280 then
        payload=rollout(s,list,payload)
        if data.search then payload=describe(data,s,list,payload) end
    end
    emit(data,payload)
    -- A visible game may render a whole frame (or scroll to the leader)
    -- during interface.delay. Use the remaining live budget, not the short
    -- fallback window reserved for unattended command-line matches.
    local untilTime=data.live and data.began+data.limit or math.min(now()+data.searchMs+180,data.began+data.limit-135)
    local pattern='^'..data.seq..' (%d+)\n$'
    local tries=0
    while now()<untilTime do
        local ok,str=pcall(filesystem.read_file,'~add-ons/WesDuel/answer.txt')
        local n=ok and tonumber(str:match(pattern))
        if n and (n==0 or list[n]) then data.mode='cli'; return list[n] end
        tries=tries+1
        if data.live and not data.live.allowed() then data.mode='offline'; return nil end
        if tries>2 then wesnoth.interface.delay(1) end
    end
    if data.live then data.mode=data.live.allowed() and 'late' or 'offline'; return nil end
    data.mode='local'
    return list[chosen]
end

-- Optional GUI snapshots use the same state as the planner. No UI work
-- or acknowledgements are required on the engine thread.
local function snapshot(s)
    local fields={'WD@',s.turn,s.bank,s.count,s.theirs}
    for side,units in ipairs({s.ours,s.enemies}) do
        for _,u in ipairs(units) do
            fields[#fields+1]=table.concat({side,u.h.x,u.h.y,u.leader and 1 or 0},',')
        end
    end
    std_print(table.concat(fields,' '))
end

function M:evaluation(cfg,data)
    data.began=now()
    local turn=wesnoth.current.turn
    local opening=not data.seq and (not data.live or turn==1)
    data.limit=opening and 10000 or data.turn~=turn and 5000 or 1000
    emit(data,'WD> '..data.limit)
    data.seq=(data.seq or 0)+1
    if not data.live and data.seq==1 and filesystem.have_file('~add-ons/WesDuel/vision.txt') then
        local vision=filesystem.read_file('~add-ons/WesDuel/vision.txt')
        local one,two=wesnoth.sides[1],wesnoth.sides[2]
        std_print(string.format('WD# vision=%s fog=%s,%s shroud=%s,%s',vision,
            tostring(one.fog),tostring(two.fog),tostring(one.shroud),tostring(two.shroud)))
    end
    if wesnoth.sides[wesnoth.current.side].shroud then data.board=nil end
    data.board=data.board or B.init()
    local s=B.capture(data)
    local cutoff=math.min(data.limit-370,s.campaign and 3100 or 1150)
    local function expired() return now()-data.began>=cutoff end
    if s.team.fog or s.team.shroud then
        data.tracks=data.tracks or {}
        local function hidden(h)
            return h and (wesnoth.sides.is_fogged(s.side,h.x,h.y) or wesnoth.sides.is_shrouded(s.side,h.x,h.y))
        end
        B.remember(data.tracks,s,hidden,expired)
        if s.unseen>0 then s.siege=false end
    end
    if not data.live and data.seq==1 then
        data.stream=filesystem.have_file('~add-ons/WesDuel/stream.txt')
        data.baseline=filesystem.have_file('~add-ons/WesDuel/baseline.txt')
    end
    data.search=not data.baseline and (data.live or not filesystem.have_file('~add-ons/WesDuel/rollout.txt'))
    s.search=data.search
    if data.live then
        data.live.status(s)
        if not s.leader then
            data.mode=data.seq==1 and 'unsupported' or 'leader_gone'
            return 0
        end
    elseif data.stream then snapshot(s) end
    if data.turn~=turn then
        data.turn=turn; data.reserved={}; data.calls=0; data.failures=0
        if not data.live then std_print(string.format('WD# turn=%d units=%d:%d villages=%d:%d gold=%d leader=%s:%s sides=%d fog=%s unseen=%d',
            turn,#s.ours,#s.enemies,s.count,s.theirs,s.bank,s.leader and s.leader.type or '-',
            s.king and s.king.type or '-',#wesnoth.sides,tostring(s.team.fog),s.unseen or 0)) end
    end
    data.calls=data.calls+1
    local list={}
    if s.leader and data.calls<=150 and data.failures<2 then
        B.prepare(s,expired)
        if s.courier then list[1]=(wesnoth.require '~add-ons/WesDuel/mission.lua').finish(s) end
        if not list[1] and not expired() then list[1]=recruit(s,expired,data.live and data.live.ai or ai) end
        -- A recruit immediately covers an approach without spending the
        -- leader's movement. Re-evaluate the threat after each placement.
        if s.campaign and not list[1] and not expired() then
            local C=wesnoth.require '~add-ons/WesDuel/campaign.lua'
            if s.objective and not data.baseline then C.plan(s,expired) end
            local screen=C.screen(s,expired)
            if s.mission then s.mission.screen=screen else list[1]=screen end
            for _,a in ipairs(s.ready) do
                if list[1] or s.mission then break end
                if a.protected and a.moves>0 and s.threats[a.h.k] then
                    local retreat=C.guard(s,a,expired)
                    if retreat then list={retreat}; break end
                end
            end
        end
        if s.campaign and not s.king and not s.team.fog and not s.team.shroud and not s.objective and not s.hold and not list[1] then data.mode='objective'; return 0 end
        if not list[1] or (not s.campaign and s.threats[s.leader.h.k]) then
            if s.mission then
                local plans=s.mission.choices
                for i=1,math.min(3,#plans) do list[#list+1]=plans[i] end
                if s.mission.screen then
                    s.mission.screen.score=35
                    list[#list+1]=s.mission.screen
                end
            end
            if not expired() then tactics(s,list,expired) end
            if not expired() then
                local moves={}
                local top=movement(s,data,expired,moves)
                if top then
                    list[#list+1]=top
                    -- Compare nearby alternatives without changing forced
                    -- rescues or flooding the transport with quiet moves.
                    if not data.baseline and (top.score<70 or s.mission) then
                        for _,m in ipairs(moves) do
                            if m~=top and (data.search or m.score>=top.score-4) then list[#list+1]=m end
                        end
                    end
                end
            end
        end
    end
    -- Large story maps can exhaust the scan budget before a single
    -- candidate is ready. Do not interpret that as a deliberate end turn.
    if s.campaign and expired() and not list[1] then
        data.mode='late'; data.action=nil; return 0
    end
    data.action=decide(data,list,s)
    if data.mode=='offline' or data.mode=='late' then return 0 end
    if data.live and data.live.reserveFinish then
        local reason,hex=(wesnoth.require '~add-ons/WesDuel/campaign.lua').finisher(s,data.action)
        if reason then
            data.mode=reason..(hex and ' '..pos(hex) or '')
            data.action=nil
            return 0
        end
    end
    data.desc=label(data.action)
    -- An interactive engine can spend seconds playing a move or attack animation.
    -- Check the full decision time before handing the action to the engine.
    if data.live then
        local ms=now()-data.began
        if ms>data.limit then data.mode='late'; data.action=nil; return 0 end
        data.live.send(table.concat({'PICK',data.seq,ms,data.limit,data.action and data.action.kind or 'end'},' '))
    end
    if not data.action then finish(data); return 0 end
    return 100000
end

function M:execution(cfg,data)
    local ai=data.live and data.live.ai or ai
    local a=data.action
    local h=a.to
    local changed=false
    local note=''
    local function within()
        if data.live then return data.live.allowed() end
        return now()-data.began<data.limit-100
    end
    if a.kind=='recall' then
        if within() and ai.check_recall(a.id,h).ok then changed=ai.recall(a.id,h).ok end
    elseif a.kind=='recruit' then
        if within() and ai.check_recruit(a.type,h).ok then changed=ai.recruit(a.type,h).ok end
    else
        local u=a.actor.raw
        if a.actor.h~=h and within() and ai.check_move(u,h.x,h.y).ok then
            local r=ai.move_full(u,h)
            changed=r.ok or r.gamestate_changed
            if a.goal and a.goal.village and u.valid and B.distance(h,a.goal)<=a.actor.speed then
                data.reserved[a.goal.k]=true
            end
        end
        if a.target and within() and u.valid and u.x==h.x and u.y==h.y then
            local e=a.target.raw
            if e.valid and ai.check_attack(u,e,a.weapon).ok then
                local r=ai.attack(u,e,a.weapon)
                changed=changed or r.ok
                note='hp='..(u.valid and u.hitpoints or 0)..'/'..(e.valid and e.hitpoints or 0)
            end
        end
    end
    if not changed then data.failures=data.failures+1;note='skipped' end
    finish(data,note)
end
return M
