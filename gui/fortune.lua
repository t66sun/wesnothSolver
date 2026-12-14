-- Optional desktop component for local campaign combat in Wesnoth 1.18.
-- Each synchronized action can have a new seed. Reconstruct the current
-- MT19937 window from mathx.random(), which returns next_random()/2^32.
local function draw()
    return math.floor(mathx.random() * 4294967296)
end

local function untemper(y)
    y = y ~ (y >> 18)
    y = y ~ ((y << 15) & 0xefc60000)
    local z = y
    for _ = 1, 4 do y = z ~ ((y << 7) & 0x9d2c5680) end
    return y ~ (y >> 11) ~ (y >> 22)
end

local function predictor()
    local words, i = {}, 1
    for k = 1, 624 do words[k] = untemper(draw()) end
    return function()
        local next_i = i % 624 + 1
        local pair = (words[i] & 0x80000000) | (words[next_i] & 0x7fffffff)
        local x = words[(i - 1 + 397) % 624 + 1] ~ (pair >> 1)
        if (pair & 1) ~= 0 then x = x ~ 0x9908b0df end
        words[i], i = x, next_i
        x = x ~ (x >> 11)
        x = x ~ ((x << 7) & 0x9d2c5680)
        x = x ~ ((x << 15) & 0xefc60000)
        return x ~ (x >> 18)
    end
end

local function prepare(fight, hit, chance)
    -- Verify alignment before each blow. A scenario event may have used
    -- additional random numbers since the previous strike.
    if not fight.next or fight.next() ~= draw() then
        fight.next = predictor()
        if fight.next() ~= draw() then return 'unknown generator' end
    end
    for _ = 1, 2048 do
        local raw = fight.next()
        if (raw % 100 < chance) == hit then return end -- leave this roll for the engine
        if draw() ~= raw then return 'stream changed' end
    end
    error('no suitable roll')
end

local function weapon(unit, event, key)
    local spec = wml.get_child(event, key)
    if not spec or spec.name == 'none' then return end
    for i, attack in ipairs(unit.attacks) do
        if attack.name == spec.name and attack.range == spec.range then return i end
    end
end

local function begin(side, ev)
    local a, d = wesnoth.units.get(ev.x1, ev.y1), wesnoth.units.get(ev.x2, ev.y2)
    if not a or not d or (a.side ~= side and d.side ~= side)
        or not wesnoth.sides.is_enemy(a.side, d.side) then return end
    local aw, dw = weapon(a, ev, 'weapon'), weapon(d, ev, 'second_weapon')
    assert(aw, 'unknown attack')
    local _, _, atk, def = wesnoth.simulate_combat(a, aw, d, dw)
    return {attacker=a, defender=d, ours=a.side == side, atk=atk, def=def,
        leftA=0, leftD=0, rounds=math.max(atk.rounds, def.rounds)}
end

local function plan(f)
    if f.leftA == 0 and f.leftD == 0 then
        if f.rounds <= 0 then return end
        f.rounds = f.rounds - 1
        f.leftA, f.leftD = f.atk.num_blows, f.def.num_blows
        f.striker = not (f.def.firststrike and not f.atk.firststrike)
    else
        f.striker = not f.striker
    end
    if f.leftA == 0 then f.striker = false end
    if f.leftD == 0 then f.striker = true end
    if f.striker then f.leftA = f.leftA - 1 else f.leftD = f.leftD - 1 end
    local chance = (f.striker and f.atk or f.def).chance_to_hit
    f.hit = chance >= 100 or (chance > 0 and f.striker == f.ours)
    if chance > 0 and chance < 100 then return prepare(f, f.hit, chance) end
end

local strike = {['attacker hits']=true, ['attacker misses']=true,
    ['defender hits']=false, ['defender misses']=false}

local function listener(side, enabled, mismatch)
    local fight
    mismatch = mismatch or error
    return function(name)
        if name == 'attack end' then fight = nil; return end
        if name ~= 'attack' and (not fight or strike[name] == nil) then return end
        if not enabled() or wesnoth.current.user_is_replaying then
            fight = nil
            return
        end
        if name == 'attack' then
            fight = begin(side, wesnoth.current.event_context)
            if not fight then return end
            assert(wesnoth.current.synced_state == 'synced', 'unsynchronized attack')
        else
            if fight.striker ~= strike[name] then
                -- A changed attack order invalidates the remaining blow counts.
                fight = nil
                mismatch('unexpected striker')
                return
            end
            if fight.hit ~= (name:match('hits$') ~= nil) then
                if not mismatch('unexpected strike result') then fight = nil; return end
                -- The engine has already applied this blow. Rebuild from the
                -- live stream before the next one without replaying combat.
                fight.next = nil
            end
            if not fight.attacker.valid or not fight.defender.valid or
                fight.attacker.hitpoints <= 0 or fight.defender.hitpoints <= 0 then fight = nil; return end
        end
        local problem = plan(fight)
        if problem then
            fight = nil
            mismatch(problem)
        end
    end
end

return {listener=listener}
