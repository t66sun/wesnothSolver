-- Campaign characters may trigger defeat even when they cannot recruit.
-- Restrict the candidate list before the EXE assigns its focus-fire bonuses.
local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local dist=B.distance
local C={}

local function mentions(text,u)
    local name=tostring(u.name or '')
    return (name~='' and text:find(name,1,true)) or (u.id~='' and text:find(u.id,1,true))
end

function C.classify(s)
    local losses={}
    for line in tostring(s.team.objectives or ''):gmatch('[^\r\n]+') do
        if line:find('#ff0000',1,true) then losses[#losses+1]=line:gsub('<[^>]->','') end
    end
    local defeat=table.concat(losses,'\n')
    for _,a in ipairs(s.ours) do
        local u=a.raw
        a.protected=a.leader or (u.ellipse or ''):find('hero',1,true)~=nil or
            not not mentions(defeat,u) or (not u.id:match('%-%d+$') and u.__cfg.unrenamable==true)
    end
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

function C.attack(s,a,h,atk)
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
    local anchor=s.leader.h
    local current=B.risk(s,a,a.h)
    local hurt=a.poisoned or a.hp<a.max*.68
    local function value(h,risk)
        local cover,wounded=guards(s,a,h)
        local v=-3*math.max(0,dist(h,anchor)-1)+math.min(3,cover)*1.5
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
            if (risk==0 or risk<current) and (not a.leader or current>0) then
                local gain=value(h,risk)-baseline
                if current>0 and risk==0 then gain=gain+100 end
                if gain>.8 and (not best or gain>best.rating) then
                    best={kind='move',actor=a,to=h,score=current>0 and 95 or 5,rating=gain,goal=anchor}
                end
            end
        end
    end
    return best
end
return C
