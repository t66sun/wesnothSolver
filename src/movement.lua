local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local dist=B.distance
local abs,max,min=math.abs,math.max,math.min

-- Plan one destination per unit. A route through difficult terrain can start
-- by walking away from the goal, so anchor the scoring on the native path.
local function route(s,a,reserved,expired)
    local damaged=a.poisoned or a.hp<.52*a.max
    local goals={}
    local function offer(h,value)
        local d=dist(a.h,h)
        goals[#goals+1]={h=h,v=value,estimate=value-1.45*d}
    end
    if a.leader then
        if a.h~=s.home then return s.home,s.home end
        return
    end
    if s.objective and not damaged then offer(s.vanguard or s.objective,65+dist(a.h,s.objective)*1.45) end
    if a.guarding then offer(s.intruder.h,85+1.45*dist(a.h,s.intruder.h)) end
    if s.hold and not damaged then offer(s.home,24) end
    local scout=a.speed>=7 or a.level==0
    local behind=dist(a.h,s.home)<dist(a.h,s.enemyHome)
    for _,h in ipairs(s.board.villages) do
        local owner=s.owner[h.k]
        local occ=s.occ[h.k]
        if damaged and (not occ or occ==a) and (owner==s.side or not s.threats[h.k]) then
            offer(h,65-(s.threats[h.k] and 17 or 0))
        elseif owner~=s.side and not reserved[h.k] and not occ and
            (not s.campaign or owner==0 or wesnoth.sides.is_enemy(s.side,owner)) and
            (not s.hold or dist(h,s.home)<=6) then
            local v=19+(owner~=0 and 8 or 0)+(scout and 12 or 0)
            if s.turn<5 or (behind and dist(h,s.home)<dist(h,s.enemyHome)) then v=v+10 end
            if s.threats[h.k] then v=v-4 end
            offer(h,v)
        end
    end
    if #s.enemies>0 then
        for _,e in ipairs(s.enemies) do
            local v=14+(1-e.hp/e.max)*7
            if e.leader then v=v+(s.siege and 25 or 4) end
            if dist(e.h,s.home)<=6 then v=v+11 end
            if not scout then
                for _,b in ipairs(s.ours) do
                    if b~=a and not b.leader and dist(b.h,e.h)<=b.speed then v=v+1.45 end
                end
            end
            if e.h.village then v=v+3 end
            if not e.leader and e.level==0 then v=v-6 end
            if not s.hold or dist(e.h,s.home)<=8 then offer(e.h,v) end
        end
    end
    table.sort(goals,function(l,r) return l.estimate>r.estimate end)
    local best,bestRoute,bestScore
    for i,g in ipairs(goals) do
        if i>6 or expired() or (bestScore and g.estimate<bestScore-3) then break end
        if g.h==a.h then return a.h,a.h end
        local path,cost=wesnoth.paths.find_path(a.raw,g.h.x,g.h.y,{ignore_units=true,viewing_side=s.side})
        if path and path[2] and cost<10000 then
            local val=g.v-1.45*cost
            if not best or val>bestScore then
                best,bestScore=g.h,val
                local left=a.moves
                bestRoute=a.h
                for j=2,#path do
                    local h=s.board.hex[B.key(path[j][1],path[j][2])]
                    if not h then break end
                    left=left-a.raw:movement_on(h.t)*(a.slow and 2 or 1)
                    if left<0 then break end
                    bestRoute=h
                end
            end
        end
    end
    return best or s.enemyHome,bestRoute or s.enemyHome
end

local function support(s,a,h)
    local value=0
    for _,n in ipairs(h.near) do
        local b=s.occ[n.k]
        if b and b.own and b~=a then
            value=value+.85
            if b.hp<b.max-4 and (a.type=='Elvish Shaman' or a.type=='Saurian Augur') then value=value+2.4 end
            if a.hp<a.max-4 and (b.type=='Elvish Shaman' or b.type=='Saurian Augur') then value=value+2.4 end
        end
    end
    return value
end
local function exposure(s,a,h)
    local r=B.risk(s,a,h)
    if a.leader then return r*2+max(0,r*1.6+14-a.hp)*5 end
    local factor=(a.hp<.55*a.max or a.poisoned) and 1.5 or (s.siege and .60 or 1)
    return factor*(r*.36+max(0,r-a.hp*.65)*1.1)
end

return function(s,data,expired,moves)
    local top
    local mission=s.mission and wesnoth.require '~add-ons/WesDuel/mission.lua'
    for _,a in ipairs(s.ready) do
        if expired() then break end
        if a.moves>0 and a.protected then
            local C=wesnoth.require '~add-ons/WesDuel/campaign.lua'
            local guard
            if not s.mission or a~=s.courier then guard=C.guard(s,a,expired) end
            if guard and s.mission and moves then moves[#moves+1]=guard end
            if guard and (not top or guard.score>top.score) then top=guard end
        elseif a.moves>0 then
            local goal,via=route(s,a,data.reserved,expired)
            local exposed=exposure(s,a,a.h)
            local healing=a.poisoned and 20 or min(9,a.max-a.hp)
            local anchored=a.h.village and 1+healing or 0
            if (a.h.village and s.threats[a.h.k]) then anchored=anchored+12 end
            local baseline=B.defense(a,a.h)
            local best,runner
            for _,h in ipairs(a.reach) do
                if h~=a.h and h~=s.objective and (not s.hold or dist(h,s.home)<=7 or dist(h,s.home)<dist(a.h,s.home)) then
                    local claim=h.village and s.owner[h.k]~=s.side and
                        (not s.campaign or s.owner[h.k]==0 or wesnoth.sides.is_enemy(s.side,s.owner[h.k]))
                    local risk=exposure(s,a,h)
                    local rating,priority
                    if a.leader then
                        local danger=B.risk(s,a,a.h)
                        if danger>0 and (danger*1.47+4>=a.hp or a.hp<=.32*a.max) then
                            -- After emergency recruits and high-confidence kills, get
                            -- out of lethal reach even when that means leaving the keep.
                            rating=exposed-risk-2*dist(h,s.home)+(h.village and 13 or 0)
                            priority=24
                        elseif a.h~=s.home then
                            local safe=B.risk(s,a,h)*1.6+5<a.hp
                            rating=5*(dist(a.h,s.home)-dist(h,s.home))+(h==s.home and safe and 80 or 0)-risk
                            priority=h==s.home and 75 or 10
                        elseif claim and dist(h,s.home)<=a.speed-1 and s.turn<=2 and risk==0 and s.bank<12 then
                            rating=10;priority=9
                        end
                    elseif goal then
                        local progress=dist(a.h,goal)-dist(h,goal)
                        local step=dist(a.h,via)-dist(h,via)
                        rating=.85*progress+1.6*step+(B.defense(a,h)-baseline)*.085
                        rating=rating+min(24,exposed)-risk-anchored
                        if s.threats[h.k] or dist(h,goal)<7 then rating=rating+support(s,a,h)*1.45 end
                        if h.village then
                            rating=rating+healing*1.6+4
                            if claim then rating=rating+(s.owner[h.k]==0 and 22 or 30) end
                        end
                        if a.guarding then
                            local d,from=dist(h,s.home),dist(a.h,s.home)
                            local limit=s.perimeter
                            rating=rating+4*(max(0,from-limit)-max(0,d-limit))
                            if d<=limit and dist(h,s.intruder.h)<dist(s.home,s.intruder.h) then
                                rating=rating+6+support(s,a,h)
                            end
                            if d>limit and d>=from then rating=-100 end
                            if from==1 and d>1 and s.threats[s.home.k] then rating=-100 end
                            if claim and d>limit then rating=rating-32 end
                        end
                        if s.vanguard and a.hp>.52*a.max then
                            local outside=max(0,dist(h,s.courier.h)-5)
                            rating=rating+step*2.5-outside*2
                            if claim then rating=rating-20 end
                        end
                        if s.objective and a.h==s.objective then rating=rating+40 end
                        if mission then rating=rating+mission.support(s,a,h) end
                        if h.castle and dist(h,s.home)<=2 then rating=rating-2 end
                        if a.h.castle and dist(a.h,s.home)<=2 then rating=rating+2 end
                        priority=math.min(4,rating*.24)
                        if claim then priority=11+rating*.16-dist(a.h,h)*.28
                        elseif h.village and healing>=7 then priority=8+min(7,exposed*.4)
                        elseif exposed>10 then priority=6+min(6,exposed*.1) end
                    end
                    if rating and rating>.05 and (not runner or rating>runner.rating) then
                        local step={kind='move',actor=a,to=h,score=priority,rating=rating,goal=goal}
                        if not best or rating>best.rating then runner=best; best=step else runner=step end
                    end
                end
            end
            if best and moves then
                moves[#moves+1]=best
                if s.search and runner and (a.leader or runner.rating>=best.rating-4) then
                    moves[#moves+1]=runner
                end
            end
            if best and (not top or best.score>top.score) then top=best end
        end
    end
    return top
end
