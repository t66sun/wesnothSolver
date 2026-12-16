#pragma once
#include "exchange.hpp"

namespace wsnn::deep {
// Role numbers follow the eight actor inputs in the v4 feature list.
// Unfamiliar units retain their combat and terrain features without a guessed role.
struct Profile { int faction = -1, role = -1; float share = 1; };

inline Profile profile(const std::string& type) {
    static const std::map<std::string, Profile> known = {
        {"Spearman",{0,0,6}}, {"Heavy Infantryman",{0,1,1}}, {"Bowman",{0,2,1.6f}},
        {"Mage",{0,3,2.8f}}, {"Cavalryman",{0,4,2.5f}}, {"Horseman",{0,1,1.5f}},
        {"Fencer",{0,6,.75f}}, {"Merman Fighter",{0,7,.55f}},
        {"Drake Fighter",{1,0,5}}, {"Drake Clasher",{1,1,2}}, {"Drake Burner",{1,2,3}},
        {"Drake Glider",{1,4,.8f}}, {"Saurian Augur",{1,5,3}}, {"Saurian Skirmisher",{1,6,1.5f}},
        {"Elvish Fighter",{2,0,5}}, {"Wose",{2,1,3}}, {"Elvish Archer",{2,2,2}},
        {"Elvish Scout",{2,4,1}}, {"Elvish Shaman",{2,5,2}}, {"Merman Hunter",{2,7,.6f}},
        {"Orcish Grunt",{3,0,6}}, {"Troll Whelp",{3,1,3}}, {"Orcish Archer",{3,2,2.6f}},
        {"Wolf Rider",{3,4,1.2f}}, {"Orcish Assassin",{3,6,2}}, {"Goblin Spearman",{3,0,.45f}},
        {"Naga Fighter",{3,7,.6f}},
        {"Dwarvish Fighter",{4,0,4}}, {"Dwarvish Guardsman",{4,1,1}}, {"Dwarvish Thunderer",{4,2,2}},
        {"Dwarvish Ulfserker",{4,6,.6f}}, {"Thief",{4,6,1.5f}}, {"Footpad",{4,0,2}},
        {"Gryphon Rider",{4,4,2}}, {"Poacher",{4,2,1.6f}},
        {"Skeleton",{5,0,4}}, {"Skeleton Archer",{5,2,2}}, {"Dark Adept",{5,3,5}},
        {"Ghost",{5,4,1.8f}}, {"Vampire Bat",{5,6,.6f}}, {"Ghoul",{5,1,1}},
        {"Walking Corpse",{5,0,.15f}},
        {"Dune Soldier",{6,0,4}}, {"Dune Burner",{6,3,2}}, {"Dune Rover",{6,2,2}},
        {"Dune Rider",{6,4,2}}, {"Dune Herbalist",{6,5,2}}, {"Dune Skirmisher",{6,6,2}},
        {"Naga Dirkfang",{6,7,.65f}}
    };
    auto it = known.find(type);
    return it == known.end() ? Profile{} : it->second;
}

inline void factions(const Board& b, Plans& p, std::vector<Candidate>& rows) {
    std::array<int,7> rosters{};
    std::array<int,8> roles{};
    std::map<int,const Hire*> hires;
    int minimum = 1000000, scouts = 0;
    for (const auto& h : b.roster) {
        hires[h.index] = &h;
        minimum = std::min(minimum,h.recall < 0 ? h.cost : h.recall);
        int f = profile(h.type).faction;
        if (f >= 0) ++rosters[f];
    }
    auto faction = std::max_element(rosters.begin(),rosters.end());
    std::vector<int> villages;
    for (const auto& [k,t] : b.tiles)
        if ((t.flags & 1) && !(t.flags & 8) && t.owner <= 0) villages.push_back(k);
    for (const auto& [_,u] : b.units) if (u.friendly() && !u.leader) {
        int role = profile(u.type).role;
        if (role >= 0) ++roles[role];
        scouts += fast(u.type) || role == 4;
    }
    std::map<int,int> approaches;
    for (const auto& [a,x] : rows) if (a.target) ++approaches[a.target];
    for (auto& [a,x] : rows) {
        if (*faction) x[160+(faction-rosters.begin())] = 1;
        x[183] = float(!scouts && b.turn <= 2);
        if (!a.to) continue;
        const Hire* h = a.hire ? hires.at(a.hire) : nullptr;
        const Unit* actor = a.from ? &b.units.at(a.from) : nullptr;
        const Profile role = profile(h ? h->type : actor->type);
        if (role.role >= 0) {
            x[167+role.role] = 1;
            x[185] = ratio(roles[role.role],std::max(1,p.allies));
        }
        x[208] = ratio(p.danger[a.to],5);
        x[221] = float(p.chief && distance(a.to,p.chief) == 1);
        if (h) {
            int goal = 30;
            for (int k : villages) {
                int d = distance(a.to,k), ahead = 0;
                for (const auto& [at,u] : b.units)
                    if (u.friendly() && !u.leader && distance(at,k) <= d) ++ahead;
                goal = std::min(goal,d+3*ahead);
            }
            x[184] = ratio(role.share,6*(.65f+8*x[64]));
            x[186] = ratio(10-goal,10);
            x[187] = float((h->recall < 0 ? h->cost : h->recall) <= b.gold-minimum);
            x[189] = float(role.role == 5);
            continue;
        }
        const auto& u = *actor;
        x[188] = float(b.tiles.at(a.from).flags & 1);
        x[189] = float(u.healer);
        x[190] = float(u.skirmisher);
        x[191] = float(u.slow);
        x[195] = x[22] * (1-x[60]);
        x[210] = ratio(p.danger[a.from]-p.danger[a.to],3);
        int nearest = 12, nearEnemy = 20, oldEnemy = 20, guards = 0, allies = 0;
        float mass = 0;
        for (const auto& [k,other] : b.units) {
            if (k == a.from) continue;
            int d = distance(k,a.to);
            float force = ratio(other.hp,other.maxHp)*std::min(40,other.cost)/(1+.4f*d);
            if (other.friendly()) {
                nearest = std::min(nearest,d);
                if (d <= 5) mass += force;
                allies += d <= 3;
                if (d == 1 && other.healer) x[217] = 1;
            } else if (other.enemy()) {
                oldEnemy = std::min(oldEnemy,distance(k,a.from));
                nearEnemy = std::min(nearEnemy,d);
                if (d <= 5) mass -= force;
                if (a.target && k != a.target && distance(k,a.target) <= 3) ++guards;
            }
        }
        int oldVillage = 18, newVillage = 18;
        for (int v : villages) {
            oldVillage = std::min(oldVillage,distance(a.from,v));
            newVillage = std::min(newVillage,distance(a.to,v));
        }
        x[209] = ratio(nearest,12);
        x[211] = x[19]*x[208];
        x[212] = ratio(mass,50);
        x[213] = float(nearest > 3 && nearEnemy < 4);
        x[214] = ratio(oldEnemy-nearEnemy,u.speed);
        x[215] = ratio(oldVillage-newVillage,u.speed);
        x[216] = float(x[188] && p.danger[a.from] && a.to == a.from);
        x[218] = float(allies > 1 && nearEnemy <= 3);
        x[219] = x[45]*x[60];
        x[220] = ratio(allies-nearEnemy,6);
        x[222] = float(nearEnemy <= u.speed + 1 && !p.danger[a.to]);
        if (!a.target) continue;
        const auto& target = b.units.at(a.target);
        int otherRole = profile(target.type).role;
        if (otherRole >= 0) x[175+otherRole] = 1;
        const auto& w = u.weapons.at(a.weapon-1);
        x[192] = ratio(w.count,6);
        x[193] = ratio(w.damage,24);
        x[194] = ratio(w.accuracy,100);
        x[196] = float(target.poisoned);
        x[197] = float(w.ranged && (u.type == "Elvish Shaman" || u.type == "Elvish Druid"));
        x[198] = float((u.type == "Ghoul" || (u.type == "Orcish Assassin" && w.ranged)) && !target.poisoned);
        x[199] = float(!w.ranged && (u.type == "Ghost" || u.type == "Wraith"));
        const Exchange duel = exchange(b,a);
        x[200] = ratio(duel.dealt,30);
        x[201] = ratio(duel.returned,30);
        x[202] = ratio(duel.kill,1);
        x[203] = ratio(duel.death,1);
        x[204] = ratio(target.cost*(.65*duel.dealt/std::max(1,target.maxHp)+.35*duel.kill) -
                       u.cost*(.65*duel.returned/std::max(1,u.maxHp)+.35*duel.death),20);
        x[205] = float(u.needed > 0 && u.needed <= std::max(4,8*target.level))*x[202];
        x[206] = ratio(approaches.at(a.target),16);
        x[207] = ratio(duel.dealt/std::max(1,target.hp)+x[135]-1.,1.);
        x[223] = float(!guards);
    }
}
} // namespace wsnn::deep
