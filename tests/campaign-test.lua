-- Run in a disposable Wesnoth AI turn. Use the real board, pathfinder and action checks.
local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local recruit=wesnoth.require '~add-ons/WesDuel/recruit.lua'
local move=wesnoth.require '~add-ons/WesDuel/movement.lua'
local tactics=wesnoth.require '~add-ons/WesDuel/tactics.lua'
local function check(ok,msg) std_print('CAMPAIGN '..(ok and 'PASS ' or 'FAIL ')..msg) end
local function expired() return false end

local function run()
    local team=wesnoth.sides[1]
    team.recruit={'Merman Fighter','Merman Hunter','Mermaid Initiate'}
    local data={board=B.init(),live={campaign=true},reserved={}}
    local function capture()
        local s=B.capture(data)
        B.prepare(s,expired)
        return s
    end
    local s=capture()
    local action=recruit(s,expired,ai)
    check(action and action.kind=='recruit' and ai.check_recruit(action.type,action.to).ok,'Dead Water recruits a legal merfolk unit')
    local second=recruit(s,expired,{check_recruit=function(t,h)
        if action and t==action.type then return {ok=false} end
        return ai.check_recruit(t,h)
    end})
    check(action and second and second.type~=action.type,'try another legal type when the preferred one is unavailable')
    s.bank=0
    check(not recruit(s,expired,ai),'do not overspend')
    team.recruit={}
    s.bank=50
    s.leader.raw.extra_recruit={'Merman Fighter'}
    local extra=recruit(s,expired,ai)
    check(extra and extra.type=='Merman Fighter','leader-specific recruit list')
    local veteran=wesnoth.units.create{side=1,type='Swordsman',id='Veteran'}
    veteran:to_recall()
    local recall=recruit(s,expired,ai)
    check(recall and recall.kind=='recall' and recall.id=='Veteran','a veteran on the recall list is eligible')
    if recall and recall.kind=='recall' then
        local bot=wesnoth.require '~add-ons/WesDuel/bot.lua'
        bot:execution({},{action=recall,live={ai=ai,allowed=function()return true end,send=function()end},
            mode='cli',turn=1,seq=1,began=wesnoth.ms_since_init(),limit=10000,desc='recall',failures=0})
        check(wesnoth.units.get('Veteran') and team.gold<100,'native recall places the veteran and spends gold')
    end
    local hero=wesnoth.units.create{side=1,type='Mermaid Priestess',id='Cylanna',ellipse='misc/ellipse-hero'}
    hero:to_map(9,12)
    s=capture()
    local a=s.occ[B.key(hero.x,hero.y)]
    check(a.protected,'recognize a non-recruiting hero')
    s.ready={a}
    local movement=move(s,data,expired)
    check(not movement or B.distance(movement.to,s.leader.h)<B.distance(a.h,s.leader.h),'an isolated hero regroups instead of scouting')
    hero.hitpoints=6
    local foe=wesnoth.units.create{side=2,type='Skeleton',id='Nearby'}
    foe:to_map(10,12)
    s=capture()
    a=s.occ[B.key(hero.x,hero.y)]
    s.ready={a}
    local out={}
    tactics(s,out,expired)
    check(#out==0,'wounded hero refuses attacks even when the planner could award a kill bonus')
    local escape=move(s,data,expired)
    check(escape and B.risk(s,a,escape.to)<B.risk(s,a,a.h),'retreat from reachable enemies')
    hero.ellipse=''
    hero.name='Cylanna'
    check(not capture().occ[a.h.k].protected,'an ordinary soldier is free to advance')
    team.objectives='<span foreground="#ff0000">Death of Cylanna</span>'
    check(capture().occ[a.h.k].protected,'protect characters named in defeat conditions without an ellipse')
    local leader,enemy=s.leader.raw,s.king.raw
    enemy.canrecruit=false
    s=capture()
    check(s.king and not s.king.leader,'enemy troops still matter without an enemy commander')
    leader.canrecruit=false
    s=capture()
    check(s.leader and not s.leader.leader and not recruit(s,expired,ai),'leaderless detachment has an anchor but cannot recruit')
    leader.canrecruit=true
    enemy.canrecruit=true
    local keep=s.board.hex[B.key(leader.x,leader.y)]
    local gap
    for _,h in ipairs(keep.near) do if not s.occ[h.k] then gap=h; break end end
    leader:to_map(gap.x,gap.y)
    leader.moves=leader.max_moves
    s=capture()
    s.ready={s.leader}
    local back=move(s,data,expired)
    check(back and back.to==keep,'return to an unoccupied keep for reinforcements')
    leader:to_map(keep.x,keep.y)
    std_print('CAMPAIGN DONE')
end
local done=false
local M={}
function M:evaluation() return done and 0 or 100000 end
function M:execution()
    done=true
    local ok,err=pcall(run)
    if not ok then std_print('CAMPAIGN FAIL '..tostring(err)) end
end
return M
