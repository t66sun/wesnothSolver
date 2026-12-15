#pragma once
#include "../engine.hpp"
#include "network.hpp"
#ifdef WSNN_VALUE
#include "factions.hpp"
#endif

namespace wsnn::deep {
inline int unitType(const std::string& name) {
    static const std::map<std::string,int> undead = {
        {"Skeleton",0}, {"Skeleton Archer",1}, {"Dark Adept",2}, {"Ghost",3},
        {"Vampire Bat",4}, {"Ghoul",5}, {"Walking Corpse",6}
    };
    auto it = undead.find(name);
    return it == undead.end() ? 7 : it->second;
}

// All comparisons use alternatives in this one side-visible request.
// An unavailable move cannot contribute to an attacker's follow-up damage.
struct Alternatives {
    float claim = 0, kill = 0, trade = 0, advance = 0;
    int attacks = 0;
    void consider(const Candidate& c) {
        const auto& x = c.x;
        claim = std::max(claim,.6f*x[20]+.4f*x[48]);
        kill = std::max(kill,x[32]);
        trade = std::max(trade,x[36]);
        advance = std::max(advance,x[18]);
        attacks += c.action.target != 0;
    }
};

struct Options {
    std::vector<Candidate> rows;
    std::vector<float> plans;
    explicit Options(const Board& b) : rows(candidates(b)) {
        Plans p(b);
        Alternatives best;
        std::map<int,Alternatives> actor;
        std::map<int,std::map<int,float>> follow;
        for (const auto& c : rows) {
            const auto& a = c.action;
            best.consider(c);
            if (a.from) actor[a.from].consider(c);
            if (a.target) {
                auto& hit = follow[a.target][a.from];
                hit = std::max(hit,c.x[33]*30);
            }
        }
        int own = 0, other = 0, neutral = 0, danger = 0, ready = 0, close = 0, pressure = 0;
        float hp = 0, army = 0, enemy = 0;
        for (const auto& [_,t] : b.tiles) {
            if (!(t.flags & 1)) continue;
            if (t.owner == 1) ++own;
            if (t.owner < 0) ++other;
            if (!t.owner) ++neutral;
        }
        for (const auto& [at,u] : b.units) {
            float health = ratio(u.hp,u.maxHp);
            float value = u.cost*(.35f+.65f*health);
            if (u.friendly()) {
                if (u.leader) hp = health;
                else army += value;
                danger += p.danger[at] > 0;
                ready += actor.count(at) > 0;
            } else if (u.enemy()) {
                enemy += u.leader ? 0 : value;
                close += p.chief && distance(p.chief,at) <= 7;
                pressure += p.home && distance(p.home,at) <= 9;
            }
        }
        for (auto& c : rows) {
            auto& x = c.x;
            const auto& a = c.action;
            plans.push_back(p.rank(b,c,0.f));
            x[72] = float(b.turn == 1);
            x[73] = ratio(6-b.turn,5);
            x[74] = ratio(b.nextTod,50);
            x[75] = ratio(ready,12);
            x[76] = float(best.attacks != 0);
            x[77] = best.claim;
            x[78] = best.kill;
            x[79] = best.trade;
            x[80] = ratio(danger,8);
            x[81] = ratio(b.gold-100*x[14],40);
            x[82] = ratio(own,16);
            x[83] = ratio(other,16);
            x[84] = ratio(neutral,16);
            x[85] = hp;
            x[86] = ratio(close,5);
            x[87] = ratio(pressure,5);
            x[88] = ratio(army,250);
            x[89] = ratio(enemy,250);
            if (!a.to) continue;
            x[92] = p.home ? ratio(distance(p.home,a.to),25) : 0;
            x[93] = p.chief ? ratio(distance(p.chief,a.to),20) : 0;
            x[94] = p.rival ? ratio(distance(p.rival,a.to),25) : 0;
            x[95] = float(p.chief && distance(a.to,p.chief) <= 3);
            x[117] = ratio(plans.back(),25);
            x[118] = float(p.chief && distance(a.to,p.chief) == 1 && p.danger[p.chief] > 0);
            x[119] = float(p.rival && distance(a.to,p.rival) == 1);
            if (a.hire) {
                const auto& h = *std::find_if(b.roster.begin(),b.roster.end(),
                    [&](const Hire& v){ return v.index == a.hire; });
                x[144+unitType(h.type)] = 1;
                continue;
            }
            const auto& u = b.units.at(a.from);
            const auto& alt = actor.at(a.from);
            const auto terrain = size_t(b.tiles.at(a.to).terrain);
            const int cost = terrain < u.movement.size() ? u.movement[terrain] : 1;
            x[144+unitType(u.type)] = 1;
            x[90] = float(u.hero);
            x[91] = float(p.home == a.from);
            x[96] = ratio(u.evade(b.tiles.at(a.from)),100);
            x[97] = ratio(p.danger[a.from]-p.danger[a.to],4);
            x[98] = ratio(p.danger[a.from],6);
            x[99] = ratio(2*x[60]+30*x[34]/std::max(1,u.hp)-.65,1);
            int nearby = 0, adjacent = 0;
            for (const auto& [at,e] : b.units) {
                if (!e.enemy()) continue;
                nearby += distance(at,a.to) <= 4;
                adjacent += distance(at,a.from) == 1;
            }
            x[100] = ratio(nearby,6);
            x[101] = x[61]-x[100];
            x[102] = ratio(cost,4);
            x[103] = ratio(x[22]-x[96],.4);
            x[104] = float(alt.attacks > 0);
            x[105] = alt.claim;
            x[106] = alt.kill;
            x[107] = alt.trade;
            x[108] = alt.advance;
            x[109] = ratio(alt.advance-x[18],1.);
            x[110] = x[20]*x[60];
            x[111] = float(x[50] && adjacent);
            auto lane = p.lanes.find(a.from);
            if (lane != p.lanes.end() && lane->second.hex) {
                const auto& goal = lane->second;
                auto route = p.routes.find(a.from);
                auto steps = [&](int k) {
                    int d = distance(k,goal.hex);
                    return route == p.routes.end() ? d : route->second.at(k,d*2+5);
                };
                int left = steps(a.to);
                x[112] = ratio(steps(a.from)-left,u.speed);
                x[113] = ratio(left,u.speed*3);
                x[114] = float(left <= u.speed);
                x[115] = float(!left);
                x[116] = ratio(goal.value,40);
            }
            x[120] = ratio(x[60]*2*u.cost,30);
            x[121] = float(u.hp*2 < u.maxHp);
            x[122] = ratio(adjacent,3);
            x[123] = x[103]*x[98];
            x[124] = ratio(distance(a.from,a.to),6)*x[2];
            if (!a.target) continue;
            const auto& t = b.units.at(a.target);
            x[152+unitType(t.type)] = 1;
            x[125] = float(x[32] > 0);
            x[126] = ratio(t.maxHp-t.hp,20);
            x[127] = float(b.tiles.at(t.at).flags & 1);
            x[128] = float(p.chief && distance(a.target,p.chief) <= 5);
            x[129] = ratio(t.level,4);
            for (const auto& w : t.weapons) {
                x[130+int(w.ranged)] = 1;
                if (w.accuracy == 70) x[132] = 1;
                x[133] = std::max(x[133],ratio(double(w.damage)*w.count,40));
            }
            float support = 0;
            for (const auto& [at,loss] : follow.at(a.target)) if (at != u.at) support += loss;
            x[134] = ratio(double(follow.at(a.target).size())-1,4);
            x[135] = ratio(support,t.hp);
            x[136] = ratio(x[32]*t.cost,25);
            x[137] = x[32]*x[29];
            x[138] = ratio(x[34]*30,u.hp);
            x[139] = ratio(t.cost-u.cost,25);
            x[140] = ratio(std::max(4,8*t.level)*x[32],std::max(1,u.needed));
            x[141] = ratio(30*(x[33]-x[34]),20);
            x[142] = ratio(x[33]*30,t.hp);
            x[143] = x[39]*x[33];
        }
#ifdef WSNN_VALUE
        factions(b,p,rows);
#endif
    }
};
} // namespace wsnn::deep
