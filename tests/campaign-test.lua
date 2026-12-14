-- Exercise the actual board -> native rules -> order boundary in a private game.
local bot=wesnoth.require '~add-ons/WesDuel/bot.lua'
local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local function check(ok,msg) std_print('CAMPAIGN '..(ok and 'PASS ' or 'FAIL ')..msg) end
local function run()
    local team=wesnoth.sides[1]
    local observed
    local live={campaign=true,ai=ai,send=std_print,allowed=function()return true end,
        status=function(s) observed=s end}
    local data={live=live}
    local function choose()
        data.board=nil
        bot:evaluation({},data)
        return data.action
    end
    team.recruit={'Merman Fighter','Merman Hunter','Mermaid Initiate'}
    local action=choose()
    check(action and action.kind=='recruit' and ai.check_recruit(action.type,action.to).ok,'Dead Water legal recruit')
    check(action.type=='Merman Fighter','normal roster priorities outside the invasion')
    live.ai={check_recruit=function(t,h)
        if t==action.type then return {ok=false} end
        return ai.check_recruit(t,h)
    end}
    local second=choose()
    check(second and second.type~=action.type,'try another type after native rejection')
    live.ai=ai
    team.gold=0
    local cannot=choose()
    check(not cannot or cannot.kind~='recruit','do not overspend')
    team.gold=100
    local rosters={
        {'Heir to the Throne','Elvish Scout','Elvish Fighter','Elvish Archer','Elvish Shaman'},
        {'Northern Rebirth','Peasant','Woodsman'},
        {'Descent into Darkness','Walking Corpse'},
        {'The South Guard','Peasant'},
        {'Secrets of the Ancients','Vampire Bat'},
        {'Sceptre of Fire / The Hammer of Thursagan','Dwarvish Fighter','Dwarvish Thunderer','Dwarvish Guardsman','Dwarvish Scout'},
        {'Son of the Black-Eye','Wolf Rider','Orcish Grunt','Orcish Archer'},
        {'The Rise of Wesnoth','Bowman','Horseman','Mage','Spearman'},
        {'A Tale of Two Brothers','Horseman','Bowman','Spearman','Footpad'}
    }
    for _,row in ipairs(rosters) do
        local name=table.remove(row,1)
        team.recruit=row
        local pick=choose()
        check(pick and ai.check_recruit(pick.type,pick.to).ok,name..' legal roster choice')
    end
    team.recruit={}
    observed.leader.raw.extra_recruit={'Merman Fighter'}
    local extra=choose()
    check(extra and extra.type=='Merman Fighter','leader-specific recruit list')
    local veteran=wesnoth.units.create{side=1,type='Swordsman',id='Veteran'}
    veteran:to_recall()
    local recall=choose()
    check(recall and recall.kind=='recall' and recall.id=='Veteran','a veteran on the recall list is eligible')
    if recall and recall.kind=='recall' then
        bot:execution({},data)
        check(wesnoth.units.get('Veteran') and team.gold<100,'native recall places the veteran and spends gold')
    end
    team.gold=0
    local hero=wesnoth.units.create{side=1,type='Mermaid Priestess',id='Cylanna',ellipse='misc/ellipse-hero'}
    hero:to_map(9,12)
    local foe=wesnoth.units.create{side=2,type='Skeleton',id='Nearby'}
    foe:to_map(10,12)
    hero.hitpoints=6
    local move=choose()
    check(not move or move.actor.raw~=hero or not move.target,'wounded hero refuses attacks')
    foe:erase()
    hero.hitpoints=hero.max_hitpoints
    hero.moves=hero.max_moves
    local exit
    for _,p in ipairs(wesnoth.paths.find_reach(hero)) do
        if not wesnoth.units.get(p[1],p[2]) then exit=p;break end
    end
    wesnoth.wml_actions.item{x=exit[1],y=exit[2],image='scenery/signpost.png'}
    team.objectives='<span foreground="#00ff00">Move Cylanna to the signpost</span>'
    local finish=choose()
    check(finish and finish.actor.raw.id=='Cylanna' and finish.to.k==B.key(exit[1],exit[2]),'bind a signpost to its named courier')
    live.reserveFinish=true
    choose()
    check(data.mode:match('^finish_move '),'hold the last move on request')
    team.objectives='<span foreground="#ff0000">Enemy unit reaches a signpost</span>'
    choose()
    check(not data.mode:match('^finish_move '),'do not chase a loss condition')
    live.status=function() data.began=wesnoth.ms_since_init()-850 end
    choose()
    check(data.mode=='late' and not data.action,'incomplete scan must not end the turn')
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
