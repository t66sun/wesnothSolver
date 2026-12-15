local B=wesnoth.require '~add-ons/WesDuel/board.lua'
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

local function exchange(data,id,message)
    emit(data,'WD? '..id..' '..message)
    local prefix=id..' '
    local tries=0
    while now()-data.began<data.limit do
        local ok,str=pcall(filesystem.read_file,'~add-ons/WesDuel/answer.txt')
        if ok and str:sub(1,#prefix)==prefix and str:sub(-1)=='\n' then return str:sub(#prefix+1,-2) end
        if data.live and not data.live.allowed() then data.mode='offline'; return end
        tries=tries+1
        if tries>2 then wesnoth.interface.delay(1) end
    end
    data.mode='late'
end
local function ask(data,s)
    local message=B.observe(data,s)
    for round=0,8 do
        local id=tostring(data.seq)..(round==0 and '' or '.'..round)
        local result=exchange(data,id,message)
        if not result then return end
        if result:sub(1,2)=='Q ' then
            message=B.resolve(s,data.live and data.live.ai or ai,result:sub(3))
        else
            data.mode='cli'
            if result=='E' then return end
            local reason,k=result:match('^S,([a-z_]+),(%d+)$')
            if reason then
                local h=s.board.hex[tonumber(k)]
                data.mode=reason..(h and ' '..pos(h) or '')
                if data.mode=='leader_gone' and data.seq==1 then data.mode='unsupported' end
                return
            end
            local hire,to=result:match('^H,(%d+),(%d+)$')
            if hire then
                local a=s.hires[tonumber(hire)]
                a.to=s.board.hex[tonumber(to)]
                return a
            end
            local from,dest,target,weapon=result:match('^M,(%d+),(%d+),(%d+),(%d+)$')
            local actor,e=s.occ[tonumber(from)],s.occ[tonumber(target)]
            assert(actor and actor.own and s.board.hex[tonumber(dest)] and (target=='0' or e),'invalid order')
            return {kind=e and 'attack' or 'move',actor=actor,to=s.board.hex[tonumber(dest)],target=e,weapon=tonumber(weapon)}
        end
    end
    data.mode='late'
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
    if not data.live and data.seq==1 then
        data.stream=filesystem.have_file('~add-ons/WesDuel/stream.txt')
        data.baseline=filesystem.have_file('~add-ons/WesDuel/baseline.txt')
    end
    data.rollout=not data.live and filesystem.have_file('~add-ons/WesDuel/rollout.txt')
    if data.live then data.live.status(s) elseif data.stream then snapshot(s) end
    if data.turn~=turn then
        data.turn=turn; data.calls=0; data.failures=0
        if not data.live then std_print(string.format('WD# turn=%d units=%d:%d villages=%d:%d gold=%d leader=%s:%s sides=%d fog=%s',
            turn,#s.ours,#s.enemies,s.count,s.theirs,s.bank,s.leader and s.leader.type or '-',
            s.king and s.king.type or '-',#wesnoth.sides,tostring(s.team.fog))) end
    end
    data.calls=data.calls+1
    data.mode='cli'
    if data.calls<=150 and data.failures<2 then data.action=ask(data,s) else data.action=nil end
    if data.mode~='cli' then
        if not data.live then data.desc='end';finish(data) end
        return 0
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
