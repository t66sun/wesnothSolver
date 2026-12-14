local bot=wesnoth.require '~add-ons/WesDuel/bot.lua'
local M={}

local function check_opening(s)
    local id=wesnoth.scenario.id
    if id=='01_The_Elves_Besieged' then
        if #wesnoth.sides~=6 or #s.ours~=2 or #s.enemies~=3 or s.leader.raw.id~='Konrad'
            or not wesnoth.units.get('Delfador') or not s.board.hex[1001] then return end
        for side=2,6 do
            if wesnoth.sides.is_enemy(1,side)~=(side<=4) then return end
        end
    elseif id=='01_Invasion' then
        if #s.ours~=9 or #s.enemies~=2 or s.count~=6 or s.leader.raw.id~='Kai Krellis'
            or s.leader.type~='Merman Child King' or not (s.enemies[1].type=='Dark Sorcerer' or s.enemies[2].type=='Dark Sorcerer') then return end
    else return end
    std_print('TRIAL READY')
end

function M:evaluation(cfg,data)
    if data.stop then return 0 end
    if data.baseline==nil then
        data.baseline=tonumber(filesystem.read_file('~add-ons/WesDuel/baseline.txt'))==1
    end
    if data.turn~=wesnoth.current.turn then data.board=nil end
    data.live={campaign=true,ai=ai,allowed=function()return true end,send=std_print,status=function(s)
        if data.turn~=s.turn then
            std_print(table.concat({'TRIAL',s.turn,s.bank,wesnoth.sides[2].gold,wesnoth.scenario.id},' '))
            if s.turn==1 then check_opening(s) end
        end
    end}
    local score=bot:evaluation(cfg,data)
    if data.mode~='cli' then std_print('TRIAL STOP '..data.mode);data.stop=true;return 0 end
    return score
end
function M:execution(cfg,data) return bot:execution(cfg,data) end
return M
