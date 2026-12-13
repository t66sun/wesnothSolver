-- Compact, observational model for future turns. All terrain comes from
-- B.init and all unit data from the side-filtered capture or prior sightings.
local now=wesnoth.ms_since_init
local kinds={'blade','pierce','impact','fire','cold','arcane'}
local align={lawful=1,chaotic=-1,liminal=2}
local function geography(board)
    if board.layout then return board.layout end
    local map=wesnoth.current.map
    if map.width*map.height>16000 then return end
    local types,lookup,codes,sites={},{},{},{}
    for x=1,map.width do for y=1,map.height do
        local k=1000*x+y
        local h=board.hex[k]
        if h then
            if not lookup[h.t] then
                types[#types+1]=h.t
                lookup[h.t]=#types
            end
            if h.castle then sites[#sites+1]='2,'..k..','..(h.keep and 3 or 2)..',0;' end
        end
        codes[#codes+1]=h and lookup[h.t] or 0
    end end
    board.layout={types=types,body='1,'..table.concat(codes,'|')..';'..table.concat(sites)}
    return board.layout
end
local function weapon(u,range)
    local best,score=nil,0
    for _,w in ipairs(u.attacks) do
        if w.range==range and w.damage*w.number>score then best=w; score=w.damage*w.number end
    end
    if not best then return '0,0,0' end
    local code=0
    for i,kind in ipairs(kinds) do if kind==best.type then code=(i-1)*100 end end
    if u:find_attack{range=range,special_id='magical'} then code=code+70
    elseif u:find_attack{range=range,special_id='marksman'} then code=code+60 end
    return table.concat({best.damage,best.number,code},',')
end
local function profile(u,side,at,critical,types)
    local status=(u.canrecruit and 1 or 0)+(critical and 2 or 0)
        +(u.status.poisoned and 4 or 0)+(u.status.slowed and 8 or 0)
        +(u:ability('heals') and 16 or 0)+(u:ability('skirmisher') and 32 or 0)
        +(u:ability('regenerates') and 64 or 0)
    local moves,def,res={},{},{}
    for j,t in ipairs(types) do moves[j]=u:movement_on(t); def[j]=u:defense_on(t) end
    for j,kind in ipairs(kinds) do res[j]=u:resistance_against(kind) end
    return table.concat({at,side,u.hitpoints,u.max_hitpoints,u.cost,u.level,u.max_moves,
        align[u.alignment] or 0,status,u.max_experience-u.experience,
        weapon(u,'melee'),weapon(u,'ranged'),table.concat(res,'|'),
        table.concat(moves,'|'),table.concat(def,'|')},',')
end
return function(data,s,space)
    if space<300 or #s.ours+#s.enemies>96 then return end
    local g=geography(s.board)
    if not g or #g.body>=space then return end
    local function rel(side)
        if side==s.side then return 1 end
        if side>0 and wesnoth.sides.is_enemy(s.side,side) then return -1 end
        return 0
    end
    local cycle={}
    local left=wesnoth.scenario.turns
    left=left>0 and math.max(1,left-s.turn+1) or 12
    for i=0,math.min(6,left-1) do
        cycle[i+1]=wesnoth.schedule.get_time_of_day(nil,s.turn+i).lawful_bonus
    end
    -- Opponents are a coalition in multi-side scenarios. Estimate their
    -- potential savings from observed holdings, never private side data.
    local projected=math.min(22,math.max(0,2+s.theirs*2-#s.enemies))
    local rows={table.concat({wesnoth.current.map.width,wesnoth.current.map.height,
        s.side==1 and 1 or -1,s.bank,projected,s.team.base_income or 2,s.team.village_gold or 2,
        left,table.concat(cycle,'|'),data.seq,s.team.village_support or 1},',')..';',g.body}
    if s.courier then
        rows[#rows+1]=table.concat({5,s.courier.h.k,s.objective.k,wesnoth.scenario.turns>0 and 1 or 0},',')..';'
    end
    for _,h in ipairs(s.board.villages) do
        rows[#rows+1]='2,'..h.k..',1,'..rel(s.owner[h.k])..';'
    end
    for _,a in pairs(s.occ) do
        if now()-data.began>data.limit-320 then return end
        local side=a.statue and 0 or rel(a.raw.side)
        rows[#rows+1]='3,'..profile(a.raw,side,a.h.k,a.protected,g.types)..';'
    end
    for _,contact in ipairs(s.contacts or {}) do
        local tickets={}
        for k,w in pairs(contact.points) do
            tickets[#tickets+1]=k*1000+math.floor(128*w+.5)
        end
        table.sort(tickets)
        if #tickets>0 then
            rows[#rows+1]='4,'..profile(contact.unit,-1,0,false,g.types)..','..contact.age..','..table.concat(tickets,'|')..';'
        end
    end
    local wire=table.concat(rows)
    if #wire<=space then return wire end
end
