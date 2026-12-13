local B=wesnoth.require '~add-ons/WesDuel/board.lua'

-- Send a sparse distribution, in basis points. Drain can heal the target,
-- and very long special attacks can exceed the live transport's line budget.
-- Leave these on the original planner instead of silently losing probability.
local function outcomes(hp,chances)
    if hp>160 then return end
    local result={}
    for left,chance in pairs(chances) do
        local n=math.floor(chance*10000+.5)
        if n>0 then
            if left>hp or #result>=12 then return end
            result[#result+1]=(hp-left)..':'..n
        end
    end
    return table.concat(result,'|')
end

-- Generate all reachable engagements with the native combat simulator. Its
-- result accounts for terrain, specials, time of day, resistance and retaliation.
return function(s,out,expired)
    local C=s.campaign and wesnoth.require '~add-ons/WesDuel/campaign.lua'
    local mission=s.mission and wesnoth.require '~add-ons/WesDuel/mission.lua'
    for _,a in ipairs(s.ready) do
        if expired() then return end
        if a.attacks>0 then
            local proxy
            for _,h in ipairs(a.reach) do
                if h==a.h or ((not a.protected or (s.mission and a~=s.courier) or
                    (s.siegeDefense and not a.leader and B.distance(h,s.home)<=4)) and h~=s.objective and
                    (not a.guarding or B.distance(h,s.home)<=s.perimeter+1) and
                    (not s.hold or B.distance(h,s.home)<=7) and (not a.leader or B.distance(h,s.home)<=2)) then
                    for _,n in ipairs(h.near) do
                        local e=s.occ[n.k]
                        if e and e.index then
                            if expired() or #out>480 then return end
                            proxy=proxy or a.raw:clone()
                            proxy.x,proxy.y=h.x,h.y
                            local risk=B.risk(s,a,h,e)
                            local full=B.risk(s,a,h)
                            local cover=B.defense(a,h)
                            for i=1,#a.raw.attacks do
                                local atk,def=wesnoth.simulate_combat(proxy,i,e.raw)
                                local death,kill=atk.hp_chance[0],def.hp_chance[0]
                                local deal,loss=e.hp-def.average_hp,a.hp-atk.average_hp
                                local value=math.min(1.65,.54+e.cost/e.max)
                                local price=math.min(1.65,.53+a.cost/a.max)
                                local danger=math.max(0,risk-atk.average_hp*.54)
                                local counter=math.max(0,full-risk)*(1-kill)
                                local isolated=math.min(23,counter*.4+math.max(0,risk+counter-atk.average_hp*.7)*.95)
                                local score=(deal+kill*(12+e.cost*.65))*value-(loss*.95+death*(16+.6*a.cost))*price
                                score=score+.10*(cover-45)-risk*.2-math.min(30,danger*.82)*price
                                if a.h.village and not h.village and s.threats[a.h.k] then score=score-5*(1-kill) end
                                if h.village then score=score+4+(s.owner[h.k]~=s.side and 10 or 0) end
                                if e.h.village then score=score-3+kill*7 end
                                if def.slowed and not e.slow then score=score+def.slowed*8 end
                                if def.poisoned and not e.poisoned and not n.village then score=score+def.poisoned*7 end
                                if atk.poisoned and not a.poisoned and not h.village then score=score-atk.poisoned*6 end
                                if a.need<=8*math.max(e.level,.5) then score=score+kill*(14+a.max-a.hp) end
                                if e.need<=a.level then score=score-45*(1-kill) end
                                if a.leader then
                                    score=score-5-death*700-math.max(0,(risk+counter)*1.65+14-atk.average_hp)*5
                                    if h~=a.h then score=score-7 end
                                end
                                if mission then
                                    score=score+mission.engage(s,e,h,deal,kill,def.slowed)
                                elseif e.leader then
                                    score=score+deal*(s.siege and 1.5 or .42)+kill*350
                                elseif B.distance(e.h,s.leader.h)<=2 then
                                    score=score+kill*8+deal*.18
                                end
                                if a.guarding and e==s.intruder then score=score+10 end
                                if s.siegeDefense and B.distance(e.h,s.home)<=5 then
                                    score=score+kill*16+math.min(e.hp,deal)*.38
                                end
                                if a.hp<.48*a.max and not h.village then score=score-5 end
                                if (not a.leader or score>0) and (not a.protected or C.attack(s,a,h,atk,e)) then
                                    out[#out+1]={kind='attack',actor=a,to=h,target=e,weapon=i,damage=math.max(0,deal),
                                        score=score,kill=kill,isolated=isolated,
                                        odds=s.campaign and outcomes(e.hp,def.hp_chance),
                                        damageOdds=not s.campaign and outcomes(e.hp,def.hp_chance),
                                        lossOdds=outcomes(a.hp,atk.hp_chance),other=risk,full=full}
                                end
                            end
                        end
                    end
                end
            end
        end
    end
end
