-- Isolated engine fixture. Change private information behind the fog and
-- compare the actual decision packets from two fresh local-player sessions.
local B=wesnoth.require '~add-ons/WesDuel/board.lua'
local bot=wesnoth.require '~add-ons/WesDuel/bot.lua'
local M={}
local done=false
local function run()
    -- Exercise the embedded adapter in a real kernel, without attaching to
    -- the user's game. It must stop before installing any callbacks.
    wesnoth.dofile('~add-ons/WesDuel/attach.lua')('__SESSION__')
    local side=wesnoth.sides[1]
    assert(side.fog,'test requires fog')
    local enemy=wesnoth.units.find_on_map{side=2}[1]
    local key=B.key(enemy.x,enemy.y)
    local function opening()
        local plan,summary
        local live={campaign=false,ai=ai,allowed=function()return true end}
        function live.status(s)
            assert(s.leader and #s.ours==1 and not s.king and #s.enemies==0 and not s.occ[key],'visibility mismatch')
            assert((s.board.hex[key]==nil)==side.shroud,'shrouded terrain exposed')
            summary=s.count..'/'..s.theirs
        end
        function live.send(line)
            if line:match('^WD%? ') then
                std_print(line)
                if line:find(' B,',1,true) then
                    -- Only the capture duration may differ.
                    local fields={}
                    for v in line:gmatch('[^,]+') do fields[#fields+1]=v end
                    fields[12]='0'
                    plan=table.concat(fields,',')
                end
            end
        end
        local data={live=live}
        assert(bot:evaluation({},data)>0 and data.action.kind=='recruit','cannot recruit with an unseen leader')
        assert(plan and data.mode=='cli','missing reply')
        return summary..'/'..plan..'/'..data.action.type..'/'..data.action.to.k
    end
    local a=opening()
    enemy.hitpoints=1
    wesnoth.sides[2].recruit={'Vampire Bat'}
    wesnoth.sides[2].gold=600
    local n=0
    for _,v in ipairs(wesnoth.map.find{gives_income=true}) do
        if wesnoth.sides.is_fogged(1,v[1],v[2]) or wesnoth.sides.is_shrouded(1,v[1],v[2]) then
            wesnoth.map.set_owner(v[1],v[2],2,false)
            n=n+1
        end
    end
    assert(n>0 and a==opening(),'hidden changes affected the decision')
    std_print('VISION PASS '..tostring(side.shroud))
end
function M:evaluation() return done and 0 or 100000 end
function M:execution()
    done=true
    local ok,err=pcall(run)
    if not ok then std_print('VISION FAIL '..tostring(err)) end
end
return M
