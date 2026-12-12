-- Static hex geometry is shared across decisions. Mutable facts are refreshed
-- after each action, including a partial move interrupted by contact.
local B={}
local function key(x,y) return 1000*x+y end
local function distance(a,b)
    local q,r=a.x-b.x,a.r-b.r
    return math.max(math.abs(q),math.abs(r),math.abs(q+r))
end
B.distance=distance
B.key=key

function B.init()
    local map=wesnoth.current.map
    local board={hex={},villages={},keeps={}}
    local hex=board.hex
    for x=1,map.width do for y=1,map.height do
        local k=key(x,y)
        hex[k]={x,y,k=k,x=x,y=y,r=y-(x-1)//2,t=map[{x,y}],near={}}
    end end
    for k,h in pairs(hex) do
        local d=h.x%2==1 and -1 or 1
        for _,v in ipairs({-1,1,-1000,1000,d-1000,d+1000}) do
            local n=hex[k+v]
            if n then h.near[#h.near+1]=n end
        end
    end
    for _,v in ipairs(wesnoth.map.find{gives_income=true}) do
        local h=hex[key(v[1],v[2])]
        if h then h.village=true; board.villages[#board.villages+1]=h end
    end
    for _,v in ipairs(wesnoth.map.find{terrain='K*,C*'}) do
        local h=hex[key(v[1],v[2])]
        if h then h.castle=true end
    end
    for _,v in ipairs(wesnoth.map.find{terrain='K*'}) do
        local h=hex[key(v[1],v[2])]
        if h then h.keep=true; board.keeps[#board.keeps+1]=h end
    end
    return board
end

local function bonus(u,tod)
    if u.alignment=='lawful' then return tod end
    if u.alignment=='chaotic' then return -tod end
    if u.alignment=='liminal' then return -math.abs(tod) end
    return 0
end
local function profile(u,h)
    return {raw=u,h=h,type=u.type,hp=u.hitpoints,max=u.max_hitpoints,
        moves=u.moves,speed=u.max_moves,leader=u.canrecruit,level=u.level,cost=u.cost,
        poisoned=u.status.poisoned,slow=u.status.slowed,xp=u.experience,need=u.max_experience-u.experience,
        def={},res={},range={},power={},attacks=u.attacks_left}
end
function B.capture(data)
    local board=data.board
    local side=wesnoth.current.side
    local turn=wesnoth.current.turn
    local s={board=board,limited=data.limited,campaign=data.live and data.live.campaign,side=side,turn=turn,team=wesnoth.sides[side],ours={},enemies={},occ={},threats={},
        army={},foes={},owner={},count=0,theirs=0,ready={},bank=wesnoth.sides[side].gold}
    s.tod=wesnoth.schedule.get_time_of_day(nil).lawful_bonus
    local nextTurn=turn+(side==2 and 1 or 0)
    s.nextTod=nextTurn<=wesnoth.scenario.turns and wesnoth.schedule.get_time_of_day(nil,nextTurn).lawful_bonus or s.tod
    for _,h in ipairs(board.villages) do
        local owner
        if data.limited and wesnoth.sides.is_fogged(side,h.x,h.y) then
            owner=data.owners[h.k] or 0
        else
            owner=wesnoth.map.get_owner(h) or 0
            if data.limited then data.owners[h.k]=owner end
        end
        s.owner[h.k]=owner
        if owner==side then s.count=s.count+1 elseif owner>0 then s.theirs=s.theirs+1 end
    end
    -- Restrict reads before building occupancy, targets and threat maps.
    -- With no fog the vision filter still respects hiding abilities.
    local filter=data.limited and {{'filter_vision',{side=side,visible='yes'}}} or {}
    for _,u in ipairs(wesnoth.units.find_on_map(filter)) do
        local h=board.hex[key(u.x,u.y)]
        if h then
            local a=profile(u,h)
            s.occ[h.k]=a
            if u.status.petrified then
                a.statue=true
            elseif u.side==side then
                a.own=true
                s.ours[#s.ours+1]=a
                if a.leader then s.leader=a; data.home=data.home or h end
                if a.moves>0 or a.attacks>0 then s.ready[#s.ready+1]=a end
                s.army[a.type]=(s.army[a.type] or 0)+1
            elseif wesnoth.sides.is_enemy(side,u.side) then
                s.enemies[#s.enemies+1]=a
                if a.leader then s.king=a; data.enemyHome=data.enemyHome or h end
                s.foes[a.type]=(s.foes[a.type] or 0)+1
            end
        end
    end
    s.home,s.enemyHome=data.home,data.enemyHome
    if data.limited and s.home and not s.enemyHome then
        -- Starting keeps are public on an unshrouded map. A waypoint is
        -- not evidence that a unit or leader actually occupies the hex.
        s.enemyHome=s.home
        for _,h in ipairs(board.keeps) do
            if distance(h,s.home)>distance(s.enemyHome,s.home) then s.enemyHome=h end
        end
    end
    if s.campaign then
        local C=wesnoth.require '~add-ons/WesDuel/campaign.lua'
        C.classify(s)
    end
    s.siege=(not s.limited or s.king~=nil) and #s.ours>=2*#s.enemies+2 and s.count>=s.theirs+3
    return s
end
function B.defense(a,h)
    local d=a.def[h.t]
    if not d then d=a.raw:defense_on(h.t); a.def[h.t]=d end
    return d
end
function B.prepare(s,expired)
    for _,a in ipairs(s.ready) do
        if expired() then return end
        a.reach={a.h}
        if a.moves>0 then
            for _,p in ipairs(wesnoth.paths.find_reach(a.raw,{viewing_side=s.side})) do
                local k=key(p[1],p[2])
                local h=s.board.hex[k]
                if h and not s.occ[k] then a.reach[#a.reach+1]=h end
            end
        end
    end
    -- Project each opponent's next legal reach on a copy, respecting terrain and ZoC.
    for i,e in ipairs(s.enemies) do
        if expired() then return end
        e.index=i
        local copy=e.raw:clone()
        copy.moves=e.speed
        local seen={}
        for _,p in ipairs(wesnoth.paths.find_reach(copy,{viewing_side=s.limited and s.side or e.raw.side})) do
            local h=s.board.hex[key(p[1],p[2])]
            if h and (not s.occ[h.k] or not s.occ[h.k].own) then
                for _,n in ipairs(h.near) do
                    if not seen[n.k] then
                        seen[n.k]=true
                        local row=s.threats[n.k] or {}
                        row[#row+1]=e
                        s.threats[n.k]=row
                    end
                end
            end
        end
        for _,w in ipairs(e.raw.attacks) do
            local mult=1+bonus(e.raw,s.nextTod)/100
            if e.slow then mult=mult*.5 end
            local magical=w.range=='ranged' and (e.type:find('Mage') or e.type=='Dark Adept' or e.type=='Saurian Augur')
            e.power[#e.power+1]={d=w.damage*w.number*mult*(e.type=='Horseman' and 1.65 or 1),kind=w.type,magical=magical}
        end
    end
end

-- Risk is measured in HP. Count the most dangerous attackers first. Discount
-- those competing for the same entry hex or hindered by a friendly screen.
function B.risk(s,a,h,omit)
    local dangers=s.threats[h.k]
    if not dangers then return 0 end
    local hit=1-B.defense(a,h)*.01
    local high,sum,count=0,0,0
    for _,e in ipairs(dangers) do
        if e~=omit then
            local best=0
            for _,w in ipairs(e.power) do
                local res=a.res[w.kind]
                if not res then res=1-a.raw:resistance_against(w.kind)/100; a.res[w.kind]=res end
                best=math.max(best,w.d*res*(w.magical and .7 or hit))
            end
            count=count+1; high=math.max(high,best); sum=sum+best
        end
    end
    if count<2 then return high end
    local cover=0
    for _,n in ipairs(h.near) do
        local u=s.occ[n.k]
        if u and u.own and u~=a then cover=cover+1 end
    end
    -- Our mobile neighbours can cover a retreat, and each enemy can only
    -- engage one of the units inside its range. Never discount a lone hit.
    local focus=(a.leader or a.protected) and .83 or .59
    if h.village and not (a.leader or a.protected) then focus=focus*.87 end
    return high+(sum-high)*math.min(1,(4.5-cover*.65)/(count-1))*(focus-.078*cover)
end
return B
