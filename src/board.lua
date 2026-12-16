-- Static hex geometry is shared across decisions. Mutable facts are refreshed
-- after each action, including a partial move interrupted by contact.
local B={}
local function key(x,y) return 1000*x+y end
B.key=key

function B.init()
    local map=wesnoth.current.map
    local board={hex={},villages={},keeps={},tiles={}}
    local hex=board.hex
    for x=1,map.width do for y=1,map.height do
        local k=key(x,y)
        if not wesnoth.sides.is_shrouded(wesnoth.current.side,x,y) then
            local terrain=map[{x,y}]
            local h={x,y,k=k,x=x,y=y,r=y-(x-1)//2,t=terrain,near={}}
            hex[k]=h; board.tiles[#board.tiles+1]=h
            if wesnoth.map.matches(x,y,{gives_income=true}) then
                h.village=true; board.villages[#board.villages+1]=h
            end
            if terrain:match('^[KC]') then h.castle=true end
            if terrain:match('^K') then h.keep=true; board.keeps[#board.keeps+1]=h end
        end
    end end
    return board
end

local function profile(u,h)
    return {raw=u,h=h,type=u.type,hp=u.hitpoints,moves=u.moves,leader=u.canrecruit,attacks=u.attacks_left}
end
function B.capture(data)
    local board=data.board
    local side=wesnoth.current.side
    local turn=wesnoth.current.turn
    data.owners=data.owners or {}
    local s={board=board,campaign=data.live and data.live.campaign,side=side,turn=turn,team=wesnoth.sides[side],ours={},enemies={},occ={},units={},owner={},count=0,theirs=0,ready={},bank=wesnoth.sides[side].gold}
    s.tod=wesnoth.schedule.get_time_of_day(nil).lawful_bonus
    -- A middle seat can face replies on both sides of a schedule change.
    local wraps=side==2
    if not s.campaign and side>1 and #wesnoth.sides>2 then
        for i=side+1,#wesnoth.sides do
            if wesnoth.sides[i].controller~='null' and wesnoth.sides.is_enemy(side,i) then
                s.splitRound=true
                break
            end
        end
        wraps=not s.splitRound
    end
    local nextTurn=turn+(wraps and 1 or 0)
    s.nextTod=nextTurn<=wesnoth.scenario.turns and wesnoth.schedule.get_time_of_day(nil,nextTurn).lawful_bonus or s.tod
    for _,h in ipairs(board.villages) do
        local owner
        if wesnoth.sides.is_fogged(side,h.x,h.y) then
            owner=data.owners[h.k] or 0
        else
            owner=wesnoth.map.get_owner(h) or 0
            data.owners[h.k]=owner
        end
        s.owner[h.k]=owner
        if owner==side then s.count=s.count+1 elseif owner>0 then s.theirs=s.theirs+1 end
    end
    -- Restrict reads before building occupancy, targets and threat maps.
    -- With no fog the vision filter still respects hiding abilities.
    local filter={side=side,{'or',{{'filter_vision',{side=side,visible='yes'}}}}}
    for _,u in ipairs(wesnoth.units.find_on_map(filter)) do
        local h=board.hex[key(u.x,u.y)]
        if h then
            local a=profile(u,h)
            s.occ[h.k]=a; s.units[#s.units+1]=a
            if u.status.petrified then
                a.statue=true
            elseif u.side==side then
                a.own=true
                s.ours[#s.ours+1]=a
                if a.leader then s.leader=a end
                if a.moves>0 or a.attacks>0 then s.ready[#s.ready+1]=a end
            elseif wesnoth.sides.is_enemy(side,u.side) then
                s.enemies[#s.enemies+1]=a
                if a.leader then s.king=a end
            end
        end
    end
    return s
end

local function hex(str)
    return (tostring(str or ''):gsub('.',function(c) return string.format('%02x',c:byte()) end))
end
local function rel(s,side)
    if side==s.side then return 1 end
    if side==0 then return 0 end
    return wesnoth.sides.is_enemy(s.side,side) and -1 or 2
end
local align={lawful=1,chaotic=-1,liminal=2}
local function unit_record(s,a,types,kinds)
    local u=a.raw
    local flags=(a.leader and 1 or 0)+((u.ellipse or ''):find('hero',1,true) and 2 or 0)
        +(u.status.poisoned and 4 or 0)+(u.status.slowed and 8 or 0)
        +(u:ability('heals') and 16 or 0)+(u:ability('skirmisher') and 32 or 0)
        +(u:ability('regenerates') and 64 or 0)+(a.statue and 128 or 0)
        +(s.campaign and u.__cfg.unrenamable==true and 256 or 0)
    local moves,def,res,arms,reach={},{},{},{},{}
    for i,t in ipairs(types) do moves[i]=u:movement_on(t); def[i]=u:defense_on(t) end
    for i,k in ipairs(kinds) do res[i]=u:resistance_against(k) end
    for i,w in ipairs(u.attacks) do
        local hit=u:find_attack{range=w.range,special_id='magical'} and 70
            or u:find_attack{range=w.range,special_id='marksman'} and 60 or 0
        arms[i]=table.concat({w.damage,w.number,kinds[w.type],w.range=='ranged' and 1 or 0,hit},':')
    end
    local side=rel(s,u.side)
    if s.splitRound and side==-1 and u.side<s.side then flags=flags+512 end
    if not a.statue and (side==-1 or (a.own and a.moves>0)) then
        local proxy=u
        if side==-1 then proxy=u:clone();proxy.moves=u.max_moves end
        for _,p in ipairs(wesnoth.paths.find_reach(proxy,{viewing_side=s.side})) do
            local k=key(p[1],p[2])
            if s.board.hex[k] and (side==-1 or not s.occ[k]) then reach[#reach+1]=k end
        end
    end
    return table.concat({'U',a.h.k,side,flags,a.hp,u.max_hitpoints,a.moves,u.max_moves,a.attacks,u.level,u.cost,
        u.experience,u.max_experience-u.experience,align[u.alignment] or 0,hex(a.type),hex(u.id),
        s.campaign and hex(u.name) or '',a.order,table.concat(res,'|'),table.concat(moves,'|'),
        table.concat(def,'|'),table.concat(arms,'|'),table.concat(reach,'|')},',')
end
local function roster(s,rows)
    s.hires={}
    local seen={}
    local function add(types)
        for _,id in ipairs(types or {}) do
            local t=wesnoth.unit_types[id]
            if t and not seen[id] then
                seen[id]=true
                s.hires[#s.hires+1]={type=id,kind='recruit'}
                rows[#rows+1]=table.concat({'H',hex(id),t.cost,t.max_hitpoints,t.level,'',0,0,-1},',')
            end
        end
    end
    add(s.team.recruit)
    if not s.campaign then return end
    for _,a in ipairs(s.ours) do if a.leader and a.h.keep then add(a.raw.extra_recruit) end end
    for _,u in ipairs(wesnoth.units.find_on_recall{side=s.side}) do
        if u.id~='' and not u.status.petrified then
            local cost=u.recall_cost or -1
            if cost<0 then cost=s.team.recall_cost or 20 end
            s.hires[#s.hires+1]={type=u.type,id=u.id,kind='recall'}
            rows[#rows+1]=table.concat({'H',hex(u.type),u.cost,u.max_hitpoints,u.level,hex(u.id),
                u.experience,u.max_experience,cost},',')
        end
    end
end

function B.observe(data,s)
    local map=wesnoth.current.map
    local team=s.team
    local rows,codes,hidden,cycle={''},{},{},{}
    data.terrain=data.terrain or {}
    local types=data.terrain
    local sign=0
    for x=1,map.width do for y=1,map.height do
        local h=s.board.hex[key(x,y)]
        if h then
            if not types[h.t] then types[#types+1]=h.t; types[h.t]=#types end
            codes[#codes+1]=(types[h.t]-1)*8+(h.keep and 4 or 0)+(h.castle and 2 or 0)+(h.village and 1 or 0)
            if team.fog and wesnoth.sides.is_fogged(s.side,x,y) then hidden[#hidden+1]=h.k
            elseif h.village then rows[#rows+1]='V,'..h.k..','..rel(s,s.owner[h.k]) end
            if s.campaign and not s.board.sign then
                for _,item in ipairs(wesnoth.interface.get_items(x,y)) do
                    if tostring(item.image):find('signpost',1,true) then
                        sign=(sign==0 or sign==h.k) and h.k or -1
                    end
                end
            end
        else codes[#codes+1]=-1 end
    end end
    s.board.sign=s.board.sign or sign
    table.insert(rows,2,'T,'..table.concat(codes,'|'))
    if #hidden>0 then rows[#rows+1]='Z,'..table.concat(hidden,'|') end
    local kinds={'blade','pierce','impact','fire','cold','arcane'}
    for i,k in ipairs(kinds) do kinds[k]=i-1 end
    for _,a in ipairs(s.units) do
        for _,w in ipairs(a.raw.attacks) do
            if not kinds[w.type] then kinds[w.type]=#kinds; kinds[#kinds+1]=w.type end
        end
    end
    -- The original planner enumerated the occupancy table for simulation
    -- and find_on_map for candidates. Preserve both orders for tie breaks.
    local order=0
    for _,a in pairs(s.occ) do order=order+1; a.order=order end
    for _,a in ipairs(s.units) do rows[#rows+1]=unit_record(s,a,types,kinds) end
    roster(s,rows)
    local last=wesnoth.scenario.turns
    for i=0,math.min(6,last>0 and math.max(0,last-s.turn) or 6) do
        cycle[#cycle+1]=wesnoth.schedule.get_time_of_day(nil,s.turn+i).lawful_bonus
    end
    local start=map.special_locations[s.side]
    local flags=(s.campaign and 1 or 0)+(data.live and data.live.reserveFinish and 2 or 0)
        +(team.fog and 4 or 0)+(team.shroud and 8 or 0)+(data.baseline and 16 or 0)+(data.rollout and 32 or 0)+(s.splitRound and 64 or 0)
    rows[1]=table.concat({'B',map.width,map.height,s.side,s.turn,s.bank,last,s.tod,s.nextTod,flags,
        data.limit,wesnoth.ms_since_init()-data.began,start and key(start[1],start[2]) or 0,
        team.base_income or 2,team.village_gold or 2,team.village_support or 1,table.concat(cycle,'|'),
        s.board.sign,s.campaign and hex(team.objectives) or '',hex(wesnoth.scenario.id)},',')
    return table.concat(rows,';')
end

local function outcome(o)
    local f={string.format('%.17g',o.average_hp),string.format('%.17g',o.slowed or 0),string.format('%.17g',o.poisoned or 0)}
    for hp,p in pairs(o.hp_chance) do if p>0 then f[#f+1]=hp..':'..string.format('%.17g',p) end end
    return table.concat(f,'|')
end
local function query(s,api,q)
    local op,from,to,rest=q:match('^([LCPW]),(%d+),(%d+),?(.*)$')
    local h=s.board.hex[tonumber(to)]
    if op=='L' then
        local t=s.hires[tonumber(from)]
        local r
        if t.id then r=api.check_recall(t.id,h) else r=api.check_recruit(t.type,h) end
        return r.ok and '1' or '0'
    end
    local a=s.occ[tonumber(from)]
    if op=='C' then
        local target,i=rest:match('^(%d+),(%d+)$')
        a.proxy=a.proxy or a.raw:clone()
        a.proxy.x,a.proxy.y=h.x,h.y
        local atk,def=wesnoth.simulate_combat(a.proxy,tonumber(i),s.occ[tonumber(target)].raw)
        return outcome(atk)..','..outcome(def)
    end
    local opts={viewing_side=s.side}
    if op=='W' then
        local costs,i={},1
        for n in rest:gmatch('%d+') do costs[s.board.tiles[i].k]=tonumber(n)/10; i=i+1 end
        opts.calculate=function(x,y) return costs[key(x,y)] or 10000 end
    else opts.ignore_units=true end
    local path,cost=wesnoth.paths.find_path(a.raw,h.x,h.y,opts)
    if not path or not path[2] or cost>=10000 then return '-' end
    local steps={}
    for j=2,#path do steps[#steps+1]=key(path[j][1],path[j][2]) end
    return cost..','..table.concat(steps,'|')
end
function B.resolve(s,api,questions)
    local answers={}
    for q in questions:gmatch('[^;]+') do answers[#answers+1]=query(s,api,q) end
    return 'R '..table.concat(answers,';')
end
return B
