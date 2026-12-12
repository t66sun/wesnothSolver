local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local dist=B.distance

-- Weights are desired ratios, adjusted for the other faction and surviving army.
local weights={
    ['Skeleton']=4,['Skeleton Archer']=2,['Ghost']=1.7,['Dark Adept']=5,Ghoul=1.2,['Vampire Bat']=.6,
    ['Spearman']=6,['Cavalryman']=2.5,Horseman=1.5,Mage=2.5,Bowman=1.6,Fencer=.5,
    ['Orcish Grunt']=6,['Orcish Archer']=2.6,['Orcish Assassin']=2,['Troll Whelp']=3,['Wolf Rider']=1,
    ['Drake Burner']=3,['Drake Clasher']=2,['Drake Fighter']=4,['Drake Glider']=.5,
    ['Saurian Augur']=3,['Saurian Skirmisher']=1.4,
    ['Elvish Fighter']=5,['Elvish Archer']=2.2,['Elvish Shaman']=2,['Elvish Scout']=1,Wose=3.2,
    ['Dwarvish Fighter']=4,['Dwarvish Thunderer']=1.8,['Gryphon Rider']=2,['Dwarvish Ulfserker']=.5,
    Footpad=2,Thief=1.5,Poacher=1.6
}
local scouts={['Ghost']=1,['Cavalryman']=1,['Wolf Rider']=1,['Drake Fighter']=1,
    ['Elvish Scout']=1,['Gryphon Rider']=1}
local vs={
    ['Spearman']={Skeleton=8,['Skeleton Archer']=4,['Dark Adept']=3,Ghost=2.8,Wose=9,['Drake Burner']=5,
        ['Saurian Augur']=5,['Drake Clasher']=1,['Troll Whelp']=6,['Orcish Archer']=4},
    ['Skeleton']={Mage=7,['Heavy Infantryman']=4,['Cavalryman']=1,Spearman=2,Horseman=.1,Wose=8,
        ['Drake Burner']=9,['Drake Fighter']=11,['Troll Whelp']=7,['Orcish Assassin']=0,
        ['Orcish Archer']=5,Footpad=6,['Dwarvish Fighter']=7,['Dark Adept']=7,Ghost=1},
    ['Drake Fighter']={Spearman=10,Bowman=5,Mage=0,Horseman=3,['Elvish Archer']=8,
        ['Elvish Shaman']=1,Wose=0,['Skeleton Archer']=6,['Dark Adept']=10,Ghost=.2,Skeleton=1,
        ['Orcish Archer']=8,['Troll Whelp']=1,['Dwarvish Thunderer']=6,Poacher=5,['Saurian Augur']=7},
    ['Elvish Fighter']={['Drake Burner']=7,['Drake Fighter']=12,Mage=5,['Orcish Archer']=4,
        ['Orcish Assassin']=3,['Dark Adept']=8,Skeleton=5,Ghost=1,Wose=2},
    ['Orcish Grunt']={['Cavalryman']=5,['Spearman']=6,['Elvish Archer']=4,['Elvish Shaman']=3,
        ['Drake Burner']=4,['Drake Fighter']=5,Ghost=10,['Skeleton Archer']=5,['Dark Adept']=2},
    ['Dwarvish Fighter']={Mage=4,['Drake Burner']=6,['Orcish Assassin']=4,Ghost=9,
        ['Dark Adept']=8,['Elvish Archer']=4,['Elvish Shaman']=3}
}
local function connected(leader)
    local cells={leader.h}
    local seen={[cells[1].k]=true}
    local i=1
    while i<=#cells do
        for _,n in ipairs(cells[i].near) do
            if n.castle and not seen[n.k] then
                cells[#cells+1]=n; seen[n.k]=true
            end
        end
        i=i+1
    end
    return cells
end
-- Campaigns define their own rosters, leader-specific recruits and recruitment
-- limits. Rank only available types and let the engine validate each placement.
local function reinforce(s,expired,ai)
    local leaders,cells,seen={},{},{}
    local function collect(list)
        for _,id in ipairs(list) do seen[id]=true end
    end
    collect(s.team.recruit)
    for _,a in ipairs(s.ours) do
        if a.leader and a.h.keep then
            leaders[#leaders+1]=a
            collect(a.raw.extra_recruit or {})
            for _,h in ipairs(connected(a)) do
                if not s.occ[h.k] then cells[h.k]=h end
            end
        end
    end
    if not next(cells) then return end

    local choices,spots={},{}
    for id in pairs(seen) do
        local u=wesnoth.unit_types[id]
        if u and u.cost<=s.bank then
            local weight=weights[id] or math.max(1.2,math.min(5,u.max_hitpoints/10))
            if u.level==0 then weight=weight*.65 end
            local value=weight/(1+.8*(s.army[id] or 0))
            choices[#choices+1]={type=id,value=value}
        end
    end
    -- Omit restricted or unaffordable recalls. Native checks also enforce
    -- leader-specific filters and scenario rules at the proposed destination.
    for _,u in ipairs(wesnoth.units.find_on_recall{side=s.side}) do
        if expired() then return end
        local cost=u.recall_cost or -1
        if cost<0 then cost=s.team.recall_cost or 20 end
        if cost<=s.bank and not u.status.petrified and u.id~='' then
            local exp=u.experience/math.max(1,u.max_experience)
            local value=(1+3*math.max(0,u.level-1)+3*exp+u.cost/math.max(1,cost))
            value=value*math.min(2,20/math.max(1,cost))/(1+.25*(s.army[u.type] or 0))
            choices[#choices+1]={type=u.type,id=u.id,value=value}
        end
    end
    for _,h in pairs(cells) do
        local value=-dist(h,s.enemyHome)
        for _,a in ipairs(leaders) do
            if s.threats[a.h.k] and dist(h,a.h)==1 then value=value+15 end
        end
        if s.threats[h.k] then value=value-4 end
        spots[#spots+1]={h=h,value=value}
    end
    table.sort(choices,function(a,b)
        if a.value==b.value then return (a.id or a.type)<(b.id or b.type) end
        return a.value>b.value
    end)
    table.sort(spots,function(a,b)
        if a.value==b.value then return a.h.k<b.h.k end
        return a.value>b.value
    end)
    for _,choice in ipairs(choices) do
        for _,spot in ipairs(spots) do
            if expired() then return end
            if choice.id then
                if ai.check_recall(choice.id,spot.h).ok then
                    return {kind='recall',id=choice.id,type=choice.type,to=spot.h,score=26}
                end
            elseif ai.check_recruit(choice.type,spot.h).ok then
                return {kind='recruit',type=choice.type,to=spot.h,score=26}
            end
        end
    end
end

return function(s,expired,ai)
    if s.campaign then return reinforce(s,expired,ai) end
    if not s.leader.h.keep or s.bank<8 then return end
    if s.siege and #s.ours>=17 and not s.threats[s.leader.h.k] then return end
    local ratios={}
    if s.limited then
        -- Infer counters from observed units without querying the other roster.
        for _,e in ipairs(s.enemies) do
            if vs[e.type] then ratios=vs[e.type]; break end
        end
    else
        for _,t in ipairs(wesnoth.sides[s.king.raw.side].recruit) do
            if vs[t] then ratios=vs[t]; break end
        end
    end
    local best,priority
    local types={}
    for _,t in ipairs(s.team.recruit) do
        local cost=wesnoth.unit_types[t].cost
        local n=s.army[t] or 0
        local w=(ratios[t] or weights[t] or .05)/(n+.65)
        if scouts[t] and s.turn<=2 and n==0 then w=w+16 end
        if s.turn==1 and s.bank<15 and t=='Vampire Bat' then w=2 end
        if t=='Ghost' and (s.foes.Mage or 0)>1 then w=w*.55 end
        if t=='Dark Adept' and s.foes.Wose then w=w*1.4 end
        if t=='Drake Fighter' and s.turn<=2 and n<2 then w=w+7 end
        if t=='Saurian Augur' and (s.foes.Skeleton or s.foes['Dark Adept']) then w=w*.08 end
        if cost<=s.bank and w>0 then types[#types+1]={type=t,w=w,cost=cost} end
    end
    table.sort(types,function(a,b) return a.w>b.w end)
    if not types[1] or types[1].w<.24 then return end
    local t=types[1].type
    local cells=connected(s.leader)
    for _,h in ipairs(cells) do
        if not s.occ[h.k] and ai.check_recruit(t,h).ok then
            local v=-dist(h,s.king and s.king.h or s.enemyHome)*.84
            if s.turn<=3 then
                local goal=-100
                for _,p in ipairs(s.board.villages) do
                    if s.owner[p.k]~=s.side then
                        local crowded=0
                        for _,a in ipairs(s.ours) do
                            if not a.leader and dist(a.h,p)<=dist(h,p) then crowded=crowded+1 end
                        end
                        goal=math.max(goal,-dist(h,p)-crowded*3)
                    end
                end
                v=v+goal
            end
            if dist(s.leader.h,h)==1 and s.threats[s.leader.h.k] then v=v+8 end
            if not best or v>priority then best=h;priority=v end
        end
        if expired() then break end
    end
    if best then return {kind='recruit',type=t,to=best,score=26} end
end
