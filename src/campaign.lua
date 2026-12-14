-- Campaign characters may trigger defeat even when they cannot recruit.
-- Restrict the candidate list before the EXE assigns its focus-fire bonuses.
local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local dist=B.distance
local C={}
local Mission=wesnoth.require '~add-ons/WesDuel/mission.lua'

local function mentions(text,u)
    local name=tostring(u.name or '')
    return (name~='' and text:find(name,1,true)) or (u.id~='' and text:find(u.id,1,true))
end

-- Exact moveto filters for fixed, single-character exits in the 1.18
-- campaigns. Multiple exits and item puzzles require a specific objective.
local exits={
    ['01_The_Elves_Besieged']={'Konrad',1,1},
    ['02_Flight']={'Kai Krellis',1,1,1},
    ['01_Slipping_Away']={'Ardonna',39,2},
    ['04_Spring_of_Reprisal']={'Malin Keshar',17,1},
    ['09a_Introductions']={'Tallin',1,1},
    ['03_Toward_Mountains_of_Haag']={"Kapou'e",1,5},
    ['04_High_Pass']={'Aiglondur',30,11},
    ['02_The_Escape_Tunnel']={false,28,5}
}

local function signpost(board)
    if board.signpost~=nil then return board.signpost end
    local goal=false
    for _,h in pairs(board.hex) do
        for _,item in ipairs(wesnoth.interface.get_items(h.x,h.y)) do
            if tostring(item.image):find('signpost',1,true) then
                if goal and goal~=h then board.signpost=false; return false end
                goal=h
            end
        end
    end
    board.signpost=goal
    return goal
end

local function objectives(s,wins)
    local id=wesnoth.scenario.id
    local exit=exits[id]
    local target,actor,any
    if exit then
        target=s.board.hex[B.key(exit[2],exit[3])]
        any=not exit[1]
        for _,a in ipairs(s.ours) do
            if a.raw.id==exit[1] and a.level>=(exit[4] or 0) then actor=a end
        end
    else
        for _,line in ipairs(wins) do
            local text=line:lower()
            if text:find('survive') or text:find('hold out') or text:find('坚守') or text:find('存活') or text:find('生存') then
                s.hold=true
            end
            if text:find('signpost') or text:find('路标') or text:find('指路牌') then
                target=signpost(s.board)
                any=text:find('any unit') or text:find('任意单位') or text:find('任一单位')
                for _,a in ipairs(s.ours) do
                    if mentions(line,a.raw) then
                        if actor and actor~=a then return end
                        actor=a
                    end
                end
            end
        end
    end
    if not target then return end
    if any then
        local best
        for _,a in ipairs(s.ours) do
            local cost=dist(a.h,target)/math.max(1,a.speed)+(a.protected and 12 or 0)
            if not best or cost<best then actor,best=a,cost end
        end
    end
    if not actor or actor.h==target then return end
    s.objective,s.courier=target,actor
    s.anyCourier=any
    actor.protected=true
end

-- Only inspect the selected action. An attack can include a move to another
-- hex, so yield before either half if it might complete the scenario.
function C.finisher(s,action)
    if not action then
        local last=wesnoth.scenario.turns
        if s.hold and last>0 and s.turn>=last then return 'finish_turn' end
        return
    end
    if s.objective and action.actor and action.to==s.objective and
        (s.anyCourier or action.actor==s.courier) then
        return 'finish_move',s.objective
    end
    local enemy=action.target
    if not enemy or not action.kill or action.kill<=0 then return end
    for _,line in ipairs(s.winLines or {}) do
        local t=line:lower()
        if mentions(line,enemy.raw) and (t:find('defeat') or t:find('kill') or t:find('slay')
            or t:find('击败') or t:find('打败') or t:find('击杀') or t:find('杀死') or t:find('消灭')) then
            return 'finish_attack',enemy.h
        end
    end
    if s.objective or s.hold then return end
    if enemy.leader then
        for _,other in ipairs(s.enemies) do
            if other~=enemy and other.leader then return end
        end
        return 'finish_attack',enemy.h
    end
    if #s.enemies==1 and not s.team.fog and not s.team.shroud then
        return 'finish_attack',enemy.h
    end
end

-- Follow a terrain-aware route even when the next bend increases direct distance.
local function next_step(s,a,goal)
    local path,cost=wesnoth.paths.find_path(a.raw,goal.x,goal.y,{ignore_units=true,viewing_side=s.side})
    if not path or not path[2] or cost>=10000 then return end
    local left,via=a.moves,a.h
    for i=2,#path do
        local h=s.board.hex[B.key(path[i][1],path[i][2])]
        if not h then break end
        left=left-a.raw:movement_on(h.t)*(a.slow and 2 or 1)
        if left<0 then break end
        via=h
    end
    return via
end

-- Score paths by terrain, reachable enemy attacks and reserve forces near
-- hostile keeps. Only the leading one-turn segment is used before replanning.
-- A route through the middle of the enemy army is often the shortest one.
function C.route(s,expired)
    local a,goal=s.courier,s.objective
    if not a or not goal then return end
    local strongholds={}
    for _,e in ipairs(s.enemies) do
        if e.leader and e.h.keep then strongholds[#strongholds+1]=e.h end
    end
    local function cost(x,y)
        local h=s.board.hex[B.key(x,y)]
        if not h then return 10000 end
        local step=a.raw:movement_on(h.t)
        if step>a.speed then return 10000 end
        local danger=s.threats[h.k]
        if danger then step=step+math.min(10,3*#danger) end
        for _,keep in ipairs(strongholds) do
            local gap=dist(h,keep)
            if gap<11 then step=step+(11-gap)*.7 end
        end
        return step
    end
    local path,total=wesnoth.paths.find_path(a.raw,goal.x,goal.y,{calculate=cost,viewing_side=s.side})
    if expired() or not path or not path[2] or total>=10000 then return end
    local left=a.moves
    for i=2,#path do
        local h=s.board.hex[B.key(path[i][1],path[i][2])]
        left=left-a.raw:movement_on(h.t)*(a.slow and 2 or 1)
        if left>=0 then s.via=h end
        -- Send escorts just ahead of the character, even after it moved.
        if left< -a.speed then break end
        s.vanguard=h
    end
end

-- Reserve a small screen on the approach to the keep when enemies close in.
-- Include spent units so a fresh set of defenders is not assigned after each move.
local function protect_keep(s)
    if s.objective or not s.leader.leader or not s.home.keep then return end
    local distance,count=math.huge,0
    for _,e in ipairs(s.enemies) do
        local d=dist(s.home,e.h)
        if d<=math.max(16,e.speed*2+2) and (not e.leader or d<=8) then
            count=count+1
            if d<distance then s.intruder,distance=e,d end
        end
    end
    if not s.intruder then return end
    local candidates={}
    for _,a in ipairs(s.ours) do
        if not a.protected and a.hp>=a.max*.52 and not a.poisoned then
            local cost=dist(a.h,s.home)+dist(a.h,s.intruder.h)-a.level*(s.siegeDefense and 5 or 2)
            candidates[#candidates+1]={unit=a,cost=cost}
        end
    end
    table.sort(candidates,function(a,b)
        if a.cost==b.cost then return a.unit.h.k<b.unit.h.k end
        return a.cost<b.cost
    end)
    s.perimeter=math.max(3,math.min(6,distance-2))
    local reserve=math.min(s.siegeDefense and 14 or 10,math.max(4,count+2),#candidates)
    for i=1,reserve do candidates[i].unit.guarding=true end
end

-- Avoid losing access to recruiting because of a weak raid. Require room
-- for all visible attackers to land every blow, plus a safety margin.
local function can_hold(s,a,h)
    local attackers=s.threats[h.k]
    if not attackers or a.poisoned or a.hp<a.max*.7 or (s.haze and s.haze[h.k]) then return false end
    local total=0
    for _,enemy in ipairs(attackers) do
        local worst=0
        for _,w in ipairs(enemy.power) do
            local resistance=a.res[w.kind] or (1-a.raw:resistance_against(w.kind)/100)
            local n=math.max(1,w.blows or 1)
            worst=math.max(worst,n*math.max(1,math.ceil(w.d*resistance/n)))
        end
        total=total+worst
        if total*1.35+4>=a.hp then return false end
    end
    return true
end

function C.classify(s)
    local losses,wins={},{}
    for line in tostring(s.team.objectives or ''):gmatch('[^\r\n]+') do
        if line:find('#00ff00',1,true) then wins[#wins+1]=line:gsub('<[^>]->','') end
        if line:find('#ff0000',1,true) then losses[#losses+1]=line:gsub('<[^>]->','') end
    end
    local defeat=table.concat(losses,'\n')
    local commander,hero
    for _,a in ipairs(s.ours) do
        local u=a.raw
        a.protected=a.leader or (u.ellipse or ''):find('hero',1,true)~=nil or
            not not mentions(defeat,u) or (not u.id:match('%-%d+$') and u.__cfg.unrenamable==true)
        if a.leader and (not commander or (a.h.keep and not commander.h.keep)) then commander=a end
        if a.protected then hero=hero or a end
    end
    -- Some scenarios start with a detachment and no recruiter. The anchor
    -- supplies positions for the heuristics without granting recruitment.
    s.leader=commander or hero or s.ours[1]
    if not s.leader then return end
    s.home=s.leader.h
    s.king=nil
    for _,e in ipairs(s.enemies) do
        if not s.king or (e.leader and not s.king.leader) or
            (e.leader==s.king.leader and dist(s.home,e.h)<dist(s.home,s.king.h)) then s.king=e end
    end
    s.winLines=wins
    objectives(s,wins)
    s.siegeDefense=wesnoth.scenario.id=='01_Invasion' and s.leader.raw.id=='Kai Krellis'
    protect_keep(s)
    s.enemyHome=s.king and s.king.h or s.objective or s.enemyHome or s.home
end

-- Before evacuating the keep, block open approaches with ordinary troops.
-- Recompute enemy reach after every move, including changes to zones of control.
function C.screen(s,expired)
    local anchor,intruder=s.home,s.intruder
    if not intruder or not s.threats[anchor.k] then
        local exposed=C.danger(s)
        if not exposed or not s.threats[exposed.h.k] then return end
        anchor=exposed.h
        intruder=s.threats[anchor.k][1]
    end
    local best
    for _,a in ipairs(s.ready) do
        if expired() then return best end
        if not a.protected and a.moves>0 and a.hp>=a.max*.55 and dist(a.h,anchor)>1 then
            for _,h in ipairs(a.reach) do
                if dist(h,anchor)==1 then
                    local risk=B.risk(s,a,h)
                    local rating=a.hp-risk-3*dist(h,intruder.h)+B.defense(a,h)*.12
                    if risk<a.hp and (not best or rating>best.rating) then
                        best={kind='move',actor=a,to=h,goal=anchor,rating=rating,score=90}
                    end
                end
            end
        end
    end
    return best
end

local function nearby_keep(s,a)
    if not a.leader or a.h.keep or s.bank<1 then return end
    if #s.team.recruit==0 and #a.raw.extra_recruit==0 and
        #wesnoth.units.find_on_recall{side=s.side}==0 then return end
    local best,distance
    for _,h in ipairs(s.board.keeps) do
        local d=dist(a.h,h)
        if not s.occ[h.k] and d<=a.speed*2 and (not best or d<distance) and
            (not s.threats[h.k] or can_hold(s,a,h)) then
            best,distance=h,d
        end
    end
    return best
end

local function guards(s,a,h)
    local cover,healing=0,0
    for _,n in ipairs(h.near) do
        local ally=s.occ[n.k]
        if ally and ally.own and ally~=a then
            cover=cover+1
            if ally.hp<ally.max-5 then healing=healing+1 end
        end
    end
    return cover,healing
end

-- Final safety check after recruits, rescues and combat have had a chance
-- to remove threats. Include characters with no movement remaining.
-- Last check also runs for forced actions and the final end-turn packet,
-- which do not necessarily enter the multi-candidate C# search. Preserve
-- small lethal tails that disappear in an average damage estimate.
local function tail(s,a,h)
    local sources=s.threats[h.k]
    if not sources or a.hp<=0 or a.hp>200 then return 0 end
    local volleys={}
    local ordinary=math.max(0,math.min(1,1-B.defense(a,h)*.01))
    for _,e in ipairs(sources) do
        local top
        for _,w in ipairs(e.power) do
            local hit=w.magical and .70 or ordinary
            local n=math.max(1,math.min(32,w.blows or 1))
            local res=a.res[w.kind] or (1-a.raw:resistance_against(w.kind)/100)
            local damage=math.max(1,math.floor(w.d*res/n+.5))
            local score=hit*n*damage
            if not top or score>top.score then top={p=hit,n=n,d=damage,score=score} end
        end
        if top then volleys[#volleys+1]=top end
    end
    table.sort(volleys,function(l,r) return l.score>r.score end)
    local mass={[0]=1}
    for i=1,math.min(6,#volleys) do
        local w=volleys[i]
        for strike=1,w.n do
            for j=a.hp-1,0,-1 do
                local m=mass[j]
                if m then
                    local k=math.min(a.hp,j+w.d)
                    mass[k]=(mass[k] or 0)+m*w.p
                    mass[j]=m*(1-w.p)
                end
            end
        end
    end
    return mass[a.hp] or 0
end
local function lethal(s,a,h)
    local risk=B.risk(s,a,h)
    return risk>0 and (risk*1.65+4>=a.hp or tail(s,a,h)>=.05)
end
function C.plan(s,expired)
    C.route(s,expired)
    if not expired() then Mission.plan(s,expired,tail) end
end
function C.danger(s)
    for _,a in ipairs(s.ours) do
        if a.protected and lethal(s,a,a.h) then return a end
    end
end

function C.attack(s,a,h,atk,e)
    if s.siegeDefense and not a.leader and not a.poisoned and a.hp>=a.max*.7 and atk.hp_chance[0]==0
        and dist(h,s.home)<=4 and atk.average_hp>2*B.risk(s,a,h)+10 and tail(s,a,h)<.01 then return true end
    if s.mission and a~=s.courier and e and s.mission.blockers[e.h.k] and
       not a.poisoned and a.hp>=a.max*.65 and atk.hp_chance[0]==0 then
        local risk=B.risk(s,a,h)
        if atk.average_hp>risk*1.7+10 and tail(s,a,h)<.015 then return true end
    end
    if h~=a.h or a.poisoned or a.hp<a.max*.65 or atk.hp_chance[0]>0 then return false end
    local dangers=s.threats[h.k]
    if dangers and #dangers>1 then return false end
    -- A miss can leave even the target alive to attack on its turn.
    local floor=math.max(a.max*.40,B.risk(s,a,h)*1.8+6)
    for hp,chance in pairs(atk.hp_chance) do
        if chance>0 and hp<floor then return false end
    end
    return atk.average_hp>floor
end

-- Stay near the recruiting leader. Never trade a safe position for a
-- threatened village. When cut off, prefer a clear retreat to a fight.
function C.guard(s,a,expired)
    local destination=s.courier==a and s.objective
    local keep=not destination and nearby_keep(s,a)
    local anchor=destination or keep or s.leader.h
    local via=(destination and s.via) or ((destination or keep) and next_step(s,a,anchor))
    local current=B.risk(s,a,a.h)
    if s.siegeDefense and a.leader and a.h.keep and not lethal(s,a,a.h) then return end
    if not destination and current>0 and (a.h.keep or dist(a.h,s.home)<=2) and can_hold(s,a,a.h) then
        return
    end
    local hurt=a.poisoned or a.hp<a.max*.68
    local function value(h,risk)
        local cover,wounded=guards(s,a,h)
        local v=-3*math.max(0,dist(h,anchor)-1)+math.min(3,cover)*1.5
        if via then v=v-dist(h,via)*9 end
        if h==keep or h==destination then v=v+45 end
        if hurt and h.village then v=v+18 end
        if h.castle and not a.leader and s.bank>=8 then v=v-5 end
        if not a.leader then v=v+math.min(2,wounded)*2 end
        return v+B.defense(a,h)*.055-risk*4
    end
    local best,baseline=nil,value(a.h,current)
    for _,h in ipairs(a.reach) do
        if expired() then break end
        if h~=a.h then
            local risk=B.risk(s,a,h)
            local returnSafe=h==keep and can_hold(s,a,h) and not lethal(s,a,h)
            if (risk==0 or returnSafe or (risk<current and not lethal(s,a,h))) and
                (not a.leader or current>0 or keep or destination) then
                local gain=value(h,risk)-baseline
                if current>0 and risk==0 then gain=gain+100 end
                if gain>.8 and (not best or gain>best.rating) then
                    best={kind='move',actor=a,to=h,score=current>0 and 95 or (destination and (s.vanguard and 55 or 19) or 5),rating=gain,goal=anchor}
                end
            end
        end
    end
    return best
end
return C
