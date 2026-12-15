#pragma once
#include <algorithm>
#include <array>
#include <cmath>
#include <map>
#include <set>
#include <stdexcept>
#include <string>
#include <vector>

namespace wsnn {
#ifdef WSNN_VALUE
inline constexpr char schema[] = "wesnoth.action.v4";
inline constexpr size_t inputCount = 224;
#elif defined(WSNN_DEEP)
inline constexpr char schema[] = "wesnoth.action.v3";
inline constexpr size_t inputCount = 160;
#elif defined(WSNN_TACTICS)
inline constexpr char schema[] = "wesnoth.action.v2";
inline constexpr size_t inputCount = 72;
#else
inline constexpr char schema[] = "wesnoth.action.v1";
inline constexpr size_t inputCount = 32;
#endif
inline constexpr std::array<const char*,inputCount> names = {
    "end", "move", "attack", "recruit", "recall",
    "gold", "time_of_day", "turn_fraction", "fog", "own_units", "visible_enemies",
    "actor_health", "leader", "level", "cost", "max_hp", "moves_left",
    "travel", "progress", "village", "capture", "keep", "defense",
    "support", "adjacent_enemies", "exposure",
    "power", "ranged", "target_health", "target_leader", "target_cost", "hit_chance"
#ifdef WSNN_TACTICS
    ,
    "kill", "damage", "counter", "death", "trade", "focus", "force", "free_hit",
    "alignment_now", "alignment_next", "level_up", "poison", "regenerates", "wound", "scout", "speed",
    "take_enemy", "heal", "leave_village", "zoc", "village_progress", "village_eta", "within_turn", "competition",
    "pursuit", "enemy_distance", "return_home", "on_keep", "risk", "cover", "front", "hidden",
    "same_type", "composition", "recruit_lane", "need_scout", "can_hire", "leader_risk", "surplus", "objective"
#ifdef WSNN_DEEP
    ,
    "opening", "early", "dusk_next", "units_ready", "can_attack", "richest_capture", "best_kill", "best_trade",
    "threatened_units", "gold_after_hire", "controlled_villages", "enemy_villages", "free_villages", "leader_health", "close_enemies", "home_pressure",
    "own_army", "visible_army", "hero", "at_home", "distance_home", "distance_chief", "distance_rival", "chief_in_reach",
    "origin_defense", "escape_gain", "origin_exposure", "lethal_pressure", "nearby_foes", "local_balance", "tile_cost", "terrain_gain",
    "actor_attack", "actor_claim", "actor_kill", "actor_trade", "best_advance", "movement_gap", "capture_cost", "town_defended",
    "lane_gain", "lane_eta", "lane_next", "lane_target", "lane_value", "plan_score", "block_near_chief", "beside_enemy_chief",
    "exposed_cost", "actor_wounded", "fierce", "defense_gain", "attack_approach", "can_finish", "target_wound", "target_village",
    "target_danger", "target_level", "target_melee", "target_ranged", "target_magical", "enemy_strike", "allies_follow", "follow_damage",
    "kill_gain", "leader_kill", "retaliate_loss", "high_value_target", "expected_xp", "fight_advantage", "damage_fraction", "safe_hit",
    "skeleton", "archer", "adept", "ghost", "bat", "ghoul", "corpse", "other",
    "vs_skeleton", "vs_archer", "vs_adept", "vs_ghost", "vs_bat", "vs_ghoul", "vs_corpse", "vs_other"
#ifdef WSNN_VALUE
    ,
    "loyalists", "drakes", "rebels", "northerners", "knalgans", "undead", "dunefolk", "line_unit",
    "heavy", "archer_role", "caster", "outrider", "support_unit", "flanker", "aquatic", "vs_line",
    "vs_heavy", "vs_archer_role", "vs_caster", "vs_outrider", "vs_support", "vs_flanker", "vs_aquatic", "missing_scout",
    "recruit_share", "role_density", "recruit_route", "can_buy_again", "village_start", "healer", "skirmisher", "slowed",
    "blows", "strike_power", "special_accuracy", "defend_after", "enemy_poisoned", "slows", "poisons", "drains",
    "exchange_damage", "exchange_reply", "exchange_kill", "exchange_death", "exchange_trade", "promotion_on_kill", "open_attack", "follow_kill",
    "threat_count", "nearest_support", "safe_escape", "contest", "local_force", "crossing", "advance_to_fight", "advance_to_village",
    "stand_guard", "protected_by_healer", "hold_front", "wound_at_risk", "flank", "guard_leader", "battle_line", "target_isolated"
#endif
#endif
#endif
};
using Features = std::array<float, names.size()>;

// A model has no game objects or protocol state. Larger scores rank first.
struct Scorer {
    virtual float score(const Features& x) const = 0;
    virtual ~Scorer() = default;
};

enum class Kind { end, move, attack, recruit, recall };
inline constexpr const char* types[] = {"end", "move", "attack", "recruit", "recall"};
struct Action {
    Kind kind = Kind::end;
    int from = 0, to = 0, target = 0, weapon = 0, hire = 0;
    bool operator==(const Action& a) const {
        return kind == a.kind && from == a.from && to == a.to && target == a.target &&
               weapon == a.weapon && hire == a.hire;
    }
};
struct Candidate { Action action; Features x; };
struct Tile { int terrain, owner, flags; };
struct Weapon { int damage, count; bool ranged; int kind = 0, accuracy = 0; };
struct Unit {
    int at, side, hp, maxHp, moves, speed, attacks, level, cost;
    bool leader, statue;
    std::vector<int> reach, defense;
    std::vector<Weapon> weapons;
    std::string type;
    int alignment = 0, needed = 0;
    bool poisoned = false, regenerates = false, slow = false, hero = false;
    std::vector<int> resistance, movement;
#ifdef WSNN_DEEP
    bool essential = false;
#ifdef WSNN_VALUE
    bool healer = false, skirmisher = false;
#endif
#endif
    bool friendly() const { return side == 1 && !statue; }
    bool enemy() const { return side == -1 && !statue; }
    int evade(const Tile& tile) const {
        return size_t(tile.terrain) < defense.size() ? defense[tile.terrain] : 0;
    }
};
struct Hire { int index, cost, hp, level, recall; std::string type; };
struct Board {
    int gold, tod, turn, lastTurn, spawn, signpost, nextTod;
    bool fog, campaign;
    std::map<int,Tile> tiles;
    std::map<int,Unit> units;
    std::vector<Hire> roster;
};

inline int distance(int a, int b) {
    int x = a / 1000, y = b / 1000;
    int q = x - y, r = a % 1000 - (x - 1) / 2 - b % 1000 + (y - 1) / 2;
    return std::max({std::abs(q), std::abs(r), std::abs(q + r)});
}
inline std::array<int,6> neighbors(int at) {
    int d = (at / 1000) % 2 ? -1 : 1;
    return {at-1, at+1, at-1000, at+1000, at-1000+d, at+1000+d};
}
inline float ratio(double value, double scale) {
    return scale > 0 ? static_cast<float>(std::clamp(value / scale, -1., 1.)) : 0.f;
}

} // namespace wsnn

#ifdef WSNN_TACTICS
#include "tactics.hpp"
#endif

namespace wsnn {
// Enumerate from the side-visible observation only. The host still checks
// every order. In particular, affordable castle placements need a legal query.
inline std::vector<Candidate> candidates(const Board& b) {
    int ours = 0, enemies = 0, home = b.spawn, goal = b.signpost;
    std::map<int,int> exposure;
    std::vector<int> castles;
    for (const auto& [at,u] : b.units) {
        if (u.friendly()) {
            ++ours;
            if (u.leader) {
                if (!home) home = at;
                if (b.tiles.at(at).flags & 4) castles.push_back(at);
            }
        }
        if (u.enemy()) {
            ++enemies;
            if (u.leader && !goal) goal = at;
            std::set<int> threatened;
            for (int h : u.reach)
                for (int n : neighbors(h)) threatened.insert(n);
            for (int n : neighbors(at)) threatened.insert(n);
            for (int n : threatened) ++exposure[n];
        }
    }
    if (!goal && home) {
        goal = home;
        for (const auto& [at,t] : b.tiles)
            if ((t.flags & 4) && distance(home,at) > distance(home,goal)) goal = at;
    }
    std::vector<Candidate> rows;
    auto append = [&](Action a, const Unit* actor, const Hire* hire, const Unit* enemy) {
        // Bound memory even on nonstandard maps with huge reach lists.
        if (rows.size() >= 32768) throw std::length_error("Too many candidates");
        int allies = 0, foes = 0;
        if (a.to) for (int n : neighbors(a.to)) {
            auto it = b.units.find(n);
            if (it == b.units.end() || n == a.from) continue;
            allies += it->second.friendly();
            foes += it->second.enemy();
        }
        const Tile dest = a.to ? b.tiles.at(a.to) : Tile{};
        const auto* w = enemy ? &actor->weapons.at(a.weapon-1) : nullptr;
        int start = actor ? a.from : home;
        int cost = actor ? actor->cost : hire ? (hire->recall < 0 ? hire->cost : hire->recall) : 0;
        const auto kind = a.kind;
        Features x = {
            float(kind == Kind::end), float(kind == Kind::move), float(kind == Kind::attack),
            float(kind == Kind::recruit), float(kind == Kind::recall),
            ratio(b.gold,200), ratio(b.tod,50), ratio(b.turn,b.lastTurn), float(b.fog),
            ratio(ours,32), ratio(enemies,32),
            actor ? ratio(actor->hp,actor->maxHp) : float(hire != nullptr),
            float(actor && actor->leader), ratio(actor ? actor->level : hire ? hire->level : 0,5),
            ratio(cost,100), ratio(actor ? actor->maxHp : hire ? hire->hp : 0,100),
            actor ? ratio(actor->moves,actor->speed) : 0.f,
            actor ? ratio(distance(a.from,a.to),actor->speed) : 0.f,
            start && goal && a.to ? ratio(distance(start,goal)-distance(a.to,goal),10) : 0.f,
            float(dest.flags & 1), float((dest.flags & 1) && !(dest.flags & 8) &&
                                         dest.owner != 1 && dest.owner != 2 && a.to != a.from),
            float((dest.flags & 4) != 0), actor ? ratio(actor->evade(dest),100) : 0.f,
            ratio(allies,6), ratio(foes,6), ratio(exposure[a.to],8),
            w ? ratio(double(w->damage)*w->count,100) : 0.f, float(w && w->ranged),
            enemy ? ratio(enemy->hp,enemy->maxHp) : 0.f, float(enemy && enemy->leader),
            enemy ? ratio(enemy->cost,100) : 0.f,
            enemy ? ratio(100.-enemy->evade(b.tiles.at(enemy->at)),100) : 0.f
        };
        rows.push_back({a,x});
    };

    append({},nullptr,nullptr,nullptr);
    std::set<int> visited(castles.begin(),castles.end());
    for (size_t i=0; i<castles.size(); ++i) {
        const int at = castles[i];
        for (int n : neighbors(at)) {
            auto it = b.tiles.find(n);
            if (it != b.tiles.end() && (it->second.flags & 2) && visited.insert(n).second)
                castles.push_back(n);
        }
        if (b.units.count(at) || (b.tiles.at(at).flags & 8)) continue;
        for (const auto& h : b.roster) {
            if ((h.recall < 0 ? h.cost : h.recall) > b.gold) continue;
            append({h.recall < 0 ? Kind::recruit : Kind::recall,0,at,0,0,h.index},nullptr,&h,nullptr);
        }
    }
    for (const auto& [at,u] : b.units) {
        if (!u.friendly() || (u.moves <= 0 && u.attacks <= 0)) continue;
        std::set<int> landings{at};
        if (u.moves > 0) for (int h : u.reach)
            if (b.tiles.count(h) && !b.units.count(h)) landings.insert(h);
        for (int h : landings) {
            if (h != at) append({Kind::move,at,h},&u,nullptr,nullptr);
            if (u.attacks <= 0) continue;
            for (int n : neighbors(h)) {
                auto it = b.units.find(n);
                if (it == b.units.end() || !it->second.enemy()) continue;
                for (size_t i=0; i<u.weapons.size(); ++i)
                    append({Kind::attack,at,h,n,int(i+1)},&u,nullptr,&it->second);
            }
        }
    }
#ifdef WSNN_TACTICS
    enrich(b,rows,home,goal);
#endif
    return rows;
}
} // namespace wsnn
