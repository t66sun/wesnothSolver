-- Invoked only by the local Initialize button. No AI calls or side effects
-- on units, game turns or rolls until a separate, live request arrives.
local token='__SESSION__'
local function reply(line) std_print(token..' '..line) end
if not wesnoth.game_config.debug then reply('STOP needs_init'); return end
for _,side in ipairs(wesnoth.sides) do
    if not side.is_local then reply('STOP network'); return end
end
local actions=wesnoth.wml_actions
if actions.ws_local_start_v1 then reply('INIT reused'); return end

local start=wesnoth.dofile('~add-ons/WesDuel/attach.lua')
local request='~add-ons/__CONTROL__.txt'
local last
local function wake()
    if not filesystem.have_file(request) then return end
    local ok,id=pcall(filesystem.read_file,request)
    if not ok or type(id)~='string' or #id~=18 or not id:match('^WS[0-9a-f]+$') or id==last then return end
    local active,flag=pcall(filesystem.read_file,'~add-ons/'..id..'/active.txt')
    if not active or flag~=id then return end
    last=id
    local success,err=pcall(start,id)
    if not success then std_print(id..' STOP lua '..tostring(err):gsub('[\r\n]',' ')) end
end

-- A synchronized hotkey gives the local AI the same execution context as
-- the debug console. An old menu entry in a loaded save is inert.
actions.set_menu_item{
    id='wesnoth_solver_local',description='Wesnoth Solver',
    use_hotkey='only',synced=true,persistent=false,
    {'default_hotkey',{key='f8'}},
    {'command',{{'lua',{code='local run=wesnoth.wml_actions.ws_local_start_v1 if run then run() end'}}}}
}
actions.ws_local_start_v1=wake
reply('INIT installed')
