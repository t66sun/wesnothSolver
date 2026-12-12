local bot=wesnoth.require '~add-ons/WesDuel/bot.lua'
local M={}
function M:evaluation(cfg,data)
    if data.stop then return 0 end
    if data.turn~=wesnoth.current.turn then data.board=nil end
    data.live={campaign=true,ai=ai,allowed=function()return true end,send=std_print,status=function(s)
        if data.turn~=s.turn then
            std_print(table.concat({'DW',s.turn,s.bank,#s.ours,#s.enemies,s.count,s.leader and s.leader.type or 'none',
                s.king and s.king.type or 'none',wesnoth.sides[2].gold,s.ours[1].raw.id},' '))
        end
    end}
    local score=bot:evaluation(cfg,data)
    if data.mode~='cli' then std_print('DW STOP '..data.mode);data.stop=true;return 0 end
    return score
end
function M:execution(cfg,data) return bot:execution(cfg,data) end
return M
