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
    check(not s.siegeDefense and action.type=='Merman Fighter','normal roster priorities outside the invasion')
    s.siegeDefense=true
    local defense=recruit(s,expired,ai)
    check(defense and defense.type=='Mermaid Initiate','anti-undead defense prioritizes a magical recruit')
    s.siegeDefense=false
    local second=recruit(s,expired,{check_recruit=function(t,h)
        if action and t==action.type then return {ok=false} end
        return ai.check_recruit(t,h)
    end})
    check(action and second and second.type~=action.type,'try another legal type when the preferred one is unavailable')
    s.bank=0
    check(not recruit(s,expired,ai),'do not overspend')
    -- Core types from campaign rosters, tested on the same native keep so
    -- the test isolates roster handling from scripts and story events.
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
        local pick=recruit(capture(),expired,ai)
        check(pick and ai.check_recruit(pick.type,pick.to).ok,name..' legal roster choice')
    end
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
    local defenseAI=wesnoth.require '~add-ons/WesDuel/campaign.lua'
    local casting=a.h.near[1]
    local siege={home=a.h,threats={},siegeDefense=true}
    local safe={average_hp=a.hp,hp_chance={[0]=0,[a.hp]=1}}
    check(not defenseAI.attack(s,a,casting,safe),'a story unit cannot roam to attack outside its assignment')
    check(defenseAI.attack(siege,a,casting,safe),'a healthy priestess can move to relieve a siege')
    check(not defenseAI.attack(siege,a,casting,{average_hp=a.hp-1,hp_chance={[0]=.01}}),
        'reject even a small risk of losing the priestess to retaliation')
    siege.haze={[casting.k]=a.hp}
    check(not defenseAI.attack(siege,a,casting,safe),'reject an exposed casting location')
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
    -- Give the injured hero a genuinely safe escape. A lower but still
    -- lethal estimate is not a valid destination for automatic movement.
    local refuge=a.reach[2]
    s.threats[refuge.k]=nil
    local escape=move(s,data,expired)
    check(escape and B.risk(s,a,escape.to)==0 and B.risk(s,a,a.h)>0,'retreat from reachable enemies')
    hero.ellipse=''
    hero.name='Cylanna'
    check(not capture().occ[a.h.k].protected,'an ordinary soldier is free to advance')
    s=capture()
    s.ready={s.occ[a.h.k]}
    local options={}
    tactics(s,options,expired)
    local mass=0
    if options[1] and options[1].odds then
        for value in options[1].odds:gmatch(':(%d+)') do mass=mass+tonumber(value) end
    end
    check(math.abs(mass-10000)<=12,'native attack simulation supplies a full probability distribution')
    team.objectives='<span foreground="#ff0000">Death of Cylanna</span>'
    check(capture().occ[a.h.k].protected,'protect characters named in defeat conditions without an ellipse')
    local track={}
    local observed={board=s.board,enemies={s.king},turn=3,home=s.home,occ={}}
    B.remember(track,observed,function() return false end,expired)
    local old=s.king.h
    observed.turn=4; observed.enemies={}
    B.remember(track,observed,function(h) return h~=old end,expired)
    check(observed.unseen==1 and observed.haze[old.k] and observed.haze[old.k]>0 and not observed.occ[old.k],
        'lost contact creates nearby risk without an attackable unit')
    B.remember(track,observed,function() return false end,expired)
    check(observed.unseen==0 and not next(observed.haze),'clear sightings disprove hidden positions')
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
    s.threats[keep.k]={{h=gap,power={{kind='blade',d=3,blows=1}}}}
    local guardedReturn=move(s,data,expired)
    check(guardedReturn and guardedReturn.to==keep,'return to recruit through a harmless raid')
    s.threats[keep.k][1].power[1].d=180
    local unsafeReturn=move(s,data,expired)
    check(not unsafeReturn or unsafeReturn.to~=keep,'never return to a keep under lethal fire')
    leader:to_map(keep.x,keep.y)
    s=capture()
    local intruder={h=gap,power={{kind='blade',d=6}}}
    s.threats={[keep.k]={intruder}}
    s.ready={s.leader}
    local commander=s.leader
    commander.hp,commander.max=22,22
    check(not move(s,data,expired),'a minor raid cannot drive a healthy recruiter off a keep')
    s.threats[keep.k][2]={h=gap,power={{kind='blade',d=4}}}
    check(not move(s,data,expired),'two harmless attackers cannot dislodge a healthy recruiter')
    s.threats[keep.k][2]=nil
    local crisis=wesnoth.require '~add-ons/WesDuel/campaign.lua'
    check(crisis.danger and not crisis.danger(s),'a weak threat alone permits ending the turn')
    local olddef=commander.def[keep.t]
    local oldres=commander.res.blade
    commander.def[keep.t]=70; commander.res.blade=1
    intruder.power[1].d=24; intruder.power[1].blows=2
    check(B.risk(s,commander,keep)*1.65+4<commander.hp and crisis.danger(s)==commander,
        'two low-accuracy hits can kill a hero despite harmless mean damage')
    commander.def[keep.t]=olddef; commander.res.blade=oldres
    intruder.power[1].d=120
    check(crisis.danger and crisis.danger(s)==commander,'flag a lethal threat before ending the turn')
    check(move(s,data,expired),'the recruiter retreats from a lethal raid')
    local routes=commander.reach
    commander.reach={keep}
    check(not move(s,data,expired) and crisis.danger and crisis.danger(s)==commander,'trapped leader still triggers defensive planning')
    commander.reach=routes
    local guard=wesnoth.units.get('Veteran')
    if guard then
        foe:to_map(gap.x,gap.y)
        s=capture()
        check(s.occ[B.key(guard.x,guard.y)].guarding,'regulars defend a threatened keep')
        foe:to_map(10,12)
        local helper=wesnoth.units.create{side=1,type='Spearman',id='Guard'}
        local post
        for _,h in pairs(s.board.hex) do
            if not s.occ[h.k] and B.distance(h,keep)==2 and helper:movement_on(h.t)==1 then post=h; break end
        end
        helper:to_map(post.x,post.y)
        helper.moves=helper.max_moves
        s=capture()
        local ally=s.occ[post.k]
        check(ally.guarding,'intercept approaching enemies before the last turn of their advance')
        s.threats[keep.k]={intruder}
        s.ready={ally}
        local C=wesnoth.require '~add-ons/WesDuel/campaign.lua'
        local block=C.screen and C.screen(s,expired)
        check(block and block.actor==ally and B.distance(block.to,keep)==1,'cover the keep with an available defender before abandoning it')
    end
    team.objectives='<span foreground="#00ff00">Move any unit to the signpost</span>'
    wesnoth.wml_actions.item{x=1,y=1,image='scenery/signpost.png'}
    s=capture()
    check(s.objective==s.board.hex[B.key(1,1)] and s.courier,'route an escort to an unambiguous signpost')
    team.objectives='<span foreground="#ff0000">Enemy unit reaches a signpost</span>'
    s=capture()
    check(not s.objective,'never chase a signpost in a defeat condition')
    team.objectives='<span foreground="#00ff00">Move Cylanna to the signpost</span>'
    s=capture()
    check(s.courier and s.courier.raw.id=='Cylanna','bind a named objective to the correct character')
    local C=wesnoth.require '~add-ons/WesDuel/campaign.lua'
    check(C.finisher(s,{actor=s.courier,to=s.objective})=='finish_move' and
        not C.finisher(s,{actor=s.leader,to=s.objective}),'only the designated courier can finish this objective')
    local boss={raw={id='First'},leader=true,h={x=4,y=2}}
    local actor={raw={id='Second'},leader=true,h={x=7,y=4}}
    local duel={enemies={boss,actor},team={}}
    check(not C.finisher(duel,{kill=1,target=boss}),'an intermediate leader is not the last objective')
    duel.winLines={'Defeat First'}
    check(C.finisher(duel,{kill=.01,target=boss})=='finish_attack' and not C.finisher(duel,{kill=0,target=boss}),
        'reserve a possible kill on a named enemy and allow nonlethal attacks')
    duel.enemies={actor}
    check(C.finisher(duel,{kill=.01,target=actor})=='finish_attack','reserve the final leader')
    if C.route then C.route(s,expired) end
    -- Ruined Passage cuts off (1,1) behind a wall of impassable void.
    check(not s.vanguard,'no invented escort path across impassable terrain')
    s.objective=s.board.hex[B.key(32,10)]
    C.route(s,expired)
    check(s.vanguard and s.vanguard~=s.courier.h and s.vanguard~=s.objective and B.distance(s.vanguard,s.courier.h)<=s.courier.speed*2,
        'escort screen stays within two moves of its courier')
    local M=wesnoth.require '~add-ons/WesDuel/mission.lua'
    C.plan(s,expired)
    check(s.mission and s.mission.cost[s.objective.k]==0 and s.mission.cost[s.courier.h.k]>=B.distance(s.courier.h,s.objective),
        'the reverse route charges at least one point per hex')
    -- An exposed runner can retreat or cross a low-risk hex to stay on time.
    -- Use a tiny fork with two legal destinations and one distant target.
    local function tile(k) return {x=k,r=0,k=k,t='Gg',near={}} end
    local back,start,step,exit=tile(1),tile(2),tile(3),tile(4)
    back.near={start}; start.near={back,step}; step.near={start,exit}; exit.near={step}
    local runner={h=start,raw={id='runner',movement_on=function()return 1 end},type='runner',
        moves=1,speed=1,hp=30,def={Gg=50},reach={start,back,step}}
    local fork={board={},courier=runner,objective=exit,via=step,turn=wesnoth.scenario.turns-1,
        enemies={{h=exit}},occ={},threats={},haze={[start.k]=25,[step.k]=2}}
    M.plan(fork,expired,function()return 0 end)
    check(fork.mission.urgent and fork.mission.spare==0 and #fork.mission.choices==2 and
        fork.mission.reserve==step,'urgent escape retains both an advance and a safe retreat')
    check(fork.mission.blockers[exit.k] and M.support(fork,runner,step)<0,
        'identify blockers and reserve a landing hex')
    check(not M.finish(fork),'no direct win outside legal reach')
    runner.reach={start,exit}
    check(M.finish(fork).to==exit,'a reachable exit takes priority over combat')
    team.objectives='<span foreground="#00ff00">Survive until turns run out</span>'
    s=capture()
    check(s.hold and not s.objective,'hold position for survival missions')
    local bot=wesnoth.require '~add-ons/WesDuel/bot.lua'
    local slow={board=data.board,live={campaign=true,ai=ai,allowed=function()return false end,send=function()end},
        turn=wesnoth.current.turn,seq=4,calls=4,failures=0,reserved={}}
    slow.live.status=function() slow.began=wesnoth.ms_since_init()-850 end
    bot:evaluation({},slow)
    check(slow.mode=='late' and not slow.action,'incomplete planning reports a timeout instead of submitting an empty turn')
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
