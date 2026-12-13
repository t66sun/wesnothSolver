-- Objectives define the job. Leave combat odds, legal reach and joint
-- ordering to the same tactical search used by other scenarios.
local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local dist=B.distance
local M={}

-- One reverse terrain search per board and movement profile. This is a
-- lower bound on movement spent, independent of current traffic and ZoC.
local function distances(s,expired)
    local a,goal=s.courier,s.objective
    local cache=s.board.travel
    if cache and cache.goal==goal and cache.id==a.raw.id and cache.kind==a.type and cache.speed==a.speed then
        return cache.cost
    end
    local cost,queue,pending,steps={[goal.k]=0},{goal},{},{}
    local i=1
    while i<=#queue do
        if i%128==0 and expired() then return end
        local h=queue[i]
        i=i+1
        pending[h.k]=nil
        local step=steps[h.t] or a.raw:movement_on(h.t)
        steps[h.t]=step
        if step<=a.speed then
            local nextCost=cost[h.k]+math.max(1,step)
            for _,n in ipairs(h.near) do
                if not cost[n.k] or nextCost<cost[n.k] then
                    cost[n.k]=nextCost
                    if not pending[n.k] then queue[#queue+1]=n; pending[n.k]=true end
                end
            end
        end
    end
    s.board.travel={goal=goal,id=a.raw.id,kind=a.type,speed=a.speed,cost=cost}
    return cost
end

function M.finish(s)
    local a=s.courier
    if a and a.moves>0 then
        for _,h in ipairs(a.reach or {}) do
            if h==s.objective then return {kind='move',actor=a,to=h,goal=h,score=500} end
        end
    end
end

function M.plan(s,expired,tail)
    local a=s.courier
    local costs=distances(s,expired)
    if not costs or not costs[a.h.k] or a.speed<1 then return end
    local left=wesnoth.scenario.turns
    local future=left>0 and math.max(0,left-s.turn)*a.speed or math.huge
    local spare=future+a.moves-costs[a.h.k]
    local urgent=spare<=a.speed
    local m={cost=costs,spare=spare,urgent=urgent,blockers={},choices={}}
    s.mission=m
    local via=s.via or s.vanguard or s.objective
    local current=B.risk(s,a,a.h)
    local function value(h,risk)
        local gain=costs[a.h.k]-costs[h.k]
        local step=dist(a.h,via)-dist(h,via)
        local cover=0
        for _,n in ipairs(h.near) do
            local b=s.occ[n.k]
            if b and b~=a and b.raw.side==s.side then cover=cover+1 end
        end
        local v=gain*(urgent and 7 or 3)+step*6+cover*1.1+B.defense(a,h)*.05
        if costs[h.k]>future then v=v-math.min(70,(costs[h.k]-future)*10) end
        return v-risk*(urgent and .8 or 1.65)
    end
    local baseline=value(a.h,current)
    if a.moves>0 then
        for _,h in ipairs(a.reach or {}) do
            if expired() then return end
            if h~=a.h and costs[h.k] then
                local risk=B.risk(s,a,h)
                local rating=value(h,risk)-baseline
                local danger=risk>0 and tail(s,a,h) or 0
                local allowed=urgent and .28 or (spare<2*a.speed and .07 or .025)
                local rescue=current>=.65*a.hp and risk==0
                if (rating>.5 or rescue) and (danger<=allowed or risk<current) then
                    local score=math.min(65,9+rating*1.08)-danger*70
                    m.choices[#m.choices+1]={kind='move',actor=a,to=h,goal=s.objective,
                        score=score,rating=rating-danger*80}
                end
            end
        end
        table.sort(m.choices,function(l,r)
            if l.rating==r.rating then return l.to.k<r.to.k end
            return l.rating>r.rating
        end)
        m.reserve=m.choices[1] and m.choices[1].to or via
    end

    -- Mark enemies that occupy or control the forward corridor. A spent
    -- courier still needs the advance guard to clear next turn's approach.
    local front=s.vanguard or via
    for _,e in ipairs(s.enemies) do
        local d=dist(a.h,e.h)
        if d<=a.speed+2 and (costs[e.h.k] or math.huge)<costs[a.h.k] and
           (d<=3 or d+dist(e.h,front)<=dist(a.h,front)+2) then
            m.blockers[e.h.k]=true
        end
    end
end

function M.support(s,a,h)
    local m=s.mission
    if h==m.reserve then return -60 end
    if a.h==m.reserve then return 38 end
    local front=s.vanguard
    if not front or a.hp<.4*a.max then return 0 end
    local gain=dist(a.h,front)-dist(h,front)
    return 3*gain+(dist(h,s.courier.h)==1 and 3 or 0)
end

function M.engage(s,e,h,deal,kill,slow)
    local m=s.mission
    if not m.blockers[e.h.k] then return -6 end
    local bonus=math.min(e.hp,deal)*.75+kill*25+(slow or 0)*9
    if h==m.reserve then bonus=bonus-15 end
    return bonus*(m.urgent and 1.6 or 1)
end
return M
