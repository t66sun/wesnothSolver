-- Send only engine-legal orders and reply geometry from the acting side.
-- A hypothetical position never replaces the native board.
local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local forecast=wesnoth.require '~add-ons/WesDuel/forecast.lua'
local now=wesnoth.ms_since_init
local function tenths(x) return math.floor(x*10+.5) end
local function fog(s,h) return tenths(s.haze and s.haze[h.k] or 0) end

local function replies(s,a,h,add)
    for _,e in ipairs(s.threats[h.k] or {}) do
        local cells={}
        for _,n in ipairs(h.near) do
            local u=s.occ[n.k]
            if e.entries[n.k] and (not u or u==e or u==a) then cells[#cells+1]=n.k end
        end
        if #cells>0 then
            local best,hit,hits,damage=0
            for _,w in ipairs(e.power) do
                local resist=a.res[w.kind]
                if not resist then resist=1-a.raw:resistance_against(w.kind)/100; a.res[w.kind]=resist end
                local chance=w.magical and 70 or 100-B.defense(a,h)
                local n=math.max(1,math.min(64,w.blows))
                local d=math.max(1,math.floor(w.d*resist/n+.5))
                if d*n*chance>best then
                    best,hit,hits,damage=d*n*chance,chance,n,d
                end
            end
            if damage then add({2,a.h.k,h.k,e.h.k,table.concat(cells,'|'),damage,hits,hit}) end
        end
    end
end

return function(data,s,orders,prior)
    if not prior:find('#',1,true) or #orders<2 then return prior end
    local length=#prior+96
    local rows={}
    local function add(fields)
        local row=table.concat(fields,',')..';'
        length=length+#row
        if length<=122880 then rows[#rows+1]=row end
    end
    local dangerous=false
    local covered={}
    local function describe(a,h)
        local pair=a.h.k..'/'..h.k
        if covered[pair] then return end
        covered[pair]=true
        replies(s,a,h,add)
        if (a.protected or a.leader) and (s.threats[h.k] or fog(s,h)>25) then dangerous=true end
    end
    for _,a in ipairs(s.ours) do
        add({3,a.h.k,a.hp,a.max,a.cost,(a.protected or a.leader) and 1 or 0,fog(s,a.h)})
        describe(a,a.h)
    end
    local attacks=0
    for i,p in ipairs(orders) do
        if not p.actor or length>122880 or now()-data.began>data.limit-310 then return prior end
        if p.target then attacks=attacks+1 end
        add({1,i,p.actor.h.k,p.to.k,p.target and p.target.h.k or 0,
            math.floor(math.min(60,p.rating or 0)*100),fog(s,p.to)})
        describe(p.actor,p.to)
    end
    if length>122880 then return prior end
    -- Reserve time for the file round trip, engine execution and scheduler.
    local wire=forecast(data,s,122800-length)
    local available=data.limit-(now()-data.began)-290
    local budget=attacks==0 and 45 or math.min(460,90+attacks*6+#orders*2)
    if (s.unseen or 0)>0 then budget=math.max(budget,220) end
    if dangerous then budget=680 end
    if data.limit>=5000 and (attacks>0 or dangerous) then
        budget=math.min(data.limit==10000 and 6500 or 3000,budget*4)
    end
    budget=math.min(available,budget)
    if budget<12 then return prior end
    data.searchMs=budget
    return prior..'@'..table.concat({budget,s.count-s.theirs,s.nextTod,s.turn,s.unseen or 0,s.campaign and 1 or 0},',')..';'..table.concat(rows)..(wire and '~'..wire or '')
end
