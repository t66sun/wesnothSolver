local done = false
local function run()
    local fortune = wesnoth.require '~add-ons/WesDuel/fortune.lua'
    local events = wesnoth.game_events
    local old = events.on_event
    local listen, side, failure, active
    local hits, dodges, ordinaryHits, ordinaryMisses, calls = 0, 0, 0, 0, 0
    local start = wesnoth.ms_since_init()
    events.on_event = function(event)
        if old then old(event) end
        if failure then return end
        local name = event:gsub('_', ' ')
        local ok, err = pcall(listen, name)
        if not ok then failure = err; return end
        local actor, result = name:match('^(%a+) (%a+)$')
        if actor ~= 'attacker' and actor ~= 'defender' then return end
        if result ~= 'hits' and result ~= 'misses' then return end
        if not active then
            if result == 'hits' then ordinaryHits = ordinaryHits + 1 else ordinaryMisses = ordinaryMisses + 1 end
        elseif (actor == 'attacker') == (side == 1) then
            if result ~= 'hits' then failure = 'missed own strike '..name end
            hits = hits + 1
        else
            if result ~= 'misses' then failure = 'enemy connected '..name end
            dodges = dodges + 1
        end
    end
    local function attack(atk, def, index)
        local a = wesnoth.units.create{side=1, type=atk}
        local d = wesnoth.units.create{side=2, type=def}
        a:to_map(9,12)
        d:to_map(10,12)
        local before = hits + dodges + ordinaryHits + ordinaryMisses
        local result = ai.attack(a, d, index)
        assert(not failure, tostring(failure))
        assert(result.ok and hits + dodges + ordinaryHits + ordinaryMisses > before, 'no native combat')
        if a.valid then wesnoth.units.erase(a) end
        if d.valid then wesnoth.units.erase(d) end
        calls = calls + 1
    end
    for s = 1, 2 do
        side, active = s, true
        listen = fortune.listener(side, function() return active end)
        for i = 1, 12 do
            attack('Elvish Fighter', 'Orcish Grunt', 1)
            attack('Elvish Fighter', 'Spearman', 1)
            attack('Elvish Fighter', 'Orcish Grunt', 2)
            attack('Dwarvish Ulfserker', 'Orcish Grunt', 1)
        end
        active = false
        for i = 1, 5 do attack('Elvish Fighter', 'Orcish Grunt', 1) end
    end
    events.on_event = old
    assert(hits > 100 and dodges > 100 and ordinaryHits > 0 and ordinaryMisses > 0)
    std_print(('FORTUNE DONE fights=%d hits=%d dodges=%d released=%d/%d elapsed=%dms'):format(
        calls, hits, dodges, ordinaryHits, ordinaryMisses, wesnoth.ms_since_init()-start))
end

local M = {}
function M:evaluation() return done and 0 or 100000 end
function M:execution()
    done = true
    local ok, err = pcall(run)
    if not ok then std_print('FORTUNE FAIL '..tostring(err)) end
end
return M
