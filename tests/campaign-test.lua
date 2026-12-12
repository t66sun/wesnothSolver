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
