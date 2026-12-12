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
        if not wesnoth.sides.is_shrouded(wesnoth.current.side,x,y) then
            local terrain=map[{x,y}]
            local h={x,y,k=k,x=x,y=y,r=y-(x-1)//2,t=terrain,near={}}
            hex[k]=h
            if wesnoth.map.matches(x,y,{gives_income=true}) then
                h.village=true; board.villages[#board.villages+1]=h
            end
            if terrain:match('^[KC]') then h.castle=true end
            if terrain:match('^K') then h.keep=true; board.keeps[#board.keeps+1]=h end
        end
    end end
    for k,h in pairs(hex) do
        local d=h.x%2==1 and -1 or 1
        for _,v in ipairs({-1,1,-1000,1000,d-1000,d+1000}) do
            local n=hex[k+v]
            if n then h.near[#h.near+1]=n end
        end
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
-- Propagate a bounded set of last-seen locations, never a live enemy proxy.
-- Bucketed movement cost keeps mountains and water different for each type.
local function spread(s,track,origin,weight,output)
    local start=s.board.hex[origin]
    if not start then return end
    local buckets={[0]={start}}
    local cost={[origin]=0}
    local speed=track.speed
    for i=0,speed do
        for _,h in ipairs(buckets[i] or {}) do
            if cost[h.k]==i then
                for _,n in ipairs(h.near) do
                    local step=track.cost[n.t]
                    if not step then
                        step=math.max(1,track.copy:movement_on(n.t))
                        track.cost[n.t]=step
                    end
                    local j=i+step
                    if j<=speed and (not cost[n.k] or j<cost[n.k]) then
                        buckets[j]=buckets[j] or {}
                        table.insert(buckets[j],n)
                        cost[n.k]=j
                    end
                end
            end
        end
    end
    local total=0
    for k in pairs(cost) do
        local h=s.board.hex[k]
        local w=1+(h.village and 1 or 0)+(s.home and distance(h,s.home)<distance(start,s.home) and .6 or 0)
        cost[k]=w; total=total+w
    end
    for k,w in pairs(cost) do output[k]=(output[k] or 0)+weight*w/total end
end

-- Deterministic systematic resampling. An empty visible hex rules out a
-- hypothesis immediately, including after a scout moves mid-turn.
function B.remember(tracks,s,hidden,expired)
    s.haze={}; s.unseen=0; s.reserve=0; s.contacts={}
    local visible={}
    for _,e in ipairs(s.enemies) do
        local id=e.raw.id
        visible[id]=true
        local old=tracks[id]
        if not old or old.last~=s.turn or old.origin~=e.h.k or old.hp~=e.hp then
            tracks[id]={origin=e.h.k,last=s.turn,at=s.turn,points={[e.h.k]=1},hp=e.hp,
                speed=math.min(14,e.speed),copy=e.raw:clone(),cost={},worth=e.cost*(.42+.58*e.hp/e.max)}
        end
    end
    local count=0
    for id,t in pairs(tracks) do
        local age=s.turn-t.last
        if age>3 or age<0 then tracks[id]=nil
        elseif not visible[id] and not expired() then
            if age==0 then
                -- An enemy removed on our own turn is not a new contact.
                if not hidden(s.board.hex[t.origin]) then tracks[id]=nil end
            else
                if s.turn>t.at then
                    local out={}
                    for k,w in pairs(t.points) do spread(s,t,k,w,out) end
                    t.points=out; t.at=s.turn
                end
                local keys,total={},0
                for k,w in pairs(t.points) do
                    local h=s.board.hex[k]
                    if h and not s.occ[k] and hidden(h) then
                        keys[#keys+1]=k; total=total+w
                    end
                end
                if total==0 then tracks[id]=nil
                else
                    table.sort(keys)
                    local points,acc,index={},0,0
                    for _,k in ipairs(keys) do
                        acc=acc+t.points[k]/total
                        while index<128 and (index+.5)/128<=acc do
                            points[k]=(points[k] or 0)+1/128; index=index+1
                        end
                    end
                    t.points=points
                    if count<12 then
                        s.contacts[#s.contacts+1]={unit=t.copy,age=age,points=points}
                    end
                    s.unseen=s.unseen+1
                    local confidence=.76^age
                    s.reserve=s.reserve+confidence*t.worth
                    -- Only project a reply from the surviving hypotheses.
                    if count<24 then
                        -- A smaller stratified quadrature suffices for the
                        -- static heat map. The tree receives the full density.
                        local stencil,cursor,totalWeight={},0,0
                        for _,k in ipairs(keys) do
                            totalWeight=totalWeight+(points[k] or 0)
                            while cursor<16 and (cursor+.5)/16<=totalWeight do
                                stencil[k]=(stencil[k] or 0)+1/16; cursor=cursor+1
                            end
                        end
                        for k,w in pairs(stencil) do
                            local h=s.board.hex[k]
                            local r=t.speed+1
                            for x=h.x-r,h.x+r do for y=h.y-r,h.y+r do
                                local n=s.board.hex[key(x,y)]
                                if n and distance(h,n)<=r then
                                    s.haze[n.k]=(s.haze[n.k] or 0)+w*confidence*math.min(12,t.worth*.55)
                                end
                            end end
                        end
                    end
                    count=count+1
                end
            end
        end
    end
end

function B.capture(data)
    local board=data.board
    local side=wesnoth.current.side
    local turn=wesnoth.current.turn
    data.owners=data.owners or {}
    local s={board=board,campaign=data.live and data.live.campaign,side=side,turn=turn,team=wesnoth.sides[side],ours={},enemies={},occ={},threats={},
        army={},foes={},owner={},count=0,theirs=0,ready={},bank=wesnoth.sides[side].gold}
    s.tod=wesnoth.schedule.get_time_of_day(nil).lawful_bonus
    local nextTurn=turn+(side==2 and 1 or 0)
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
    s.home,s.enemyHome=data.home and board.hex[data.home.k],data.enemyHome and board.hex[data.enemyHome.k]
    if s.home and not s.enemyHome then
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
    s.siege=s.king~=nil and #s.ours>=2*#s.enemies+2 and s.count>=s.theirs+3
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
        e.entries={[e.h.k]=true}
        for _,p in ipairs(wesnoth.paths.find_reach(copy,{viewing_side=s.side})) do
            local h=s.board.hex[key(p[1],p[2])]
            if h then e.entries[h.k]=true end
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
            e.power[#e.power+1]={d=w.damage*w.number*mult*(e.type=='Horseman' and 1.65 or 1),kind=w.type,magical=magical,blows=w.number}
        end
    end
end

-- Risk is measured in HP. Count the most dangerous attackers first. Discount
-- those competing for the same entry hex or hindered by a friendly screen.
function B.risk(s,a,h,omit)
    local dangers=s.threats[h.k]
    local unknown=(s.haze and s.haze[h.k]) or 0
    if not dangers then return unknown end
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
    if count<2 then return unknown+high end
    local cover=0
    for _,n in ipairs(h.near) do
        local u=s.occ[n.k]
        if u and u.own and u~=a then cover=cover+1 end
    end
    -- Our mobile neighbours can cover a retreat, and each enemy can only
    -- engage one of the units inside its range. Never discount a lone hit.
    local focus=(a.leader or a.protected) and .83 or .59
    if h.village and not (a.leader or a.protected) then focus=focus*.87 end
    return unknown+high+(sum-high)*math.min(1,(4.5-cover*.65)/(count-1))*(focus-.078*cover)
end
return B
