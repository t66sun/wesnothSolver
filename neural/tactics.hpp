#pragma once
#include <queue>

namespace wsnn {
inline int daylight(const Unit& u, int bonus) {
    return u.alignment == 2 ? -std::abs(bonus) : u.alignment*bonus;
}

struct Damage { float loss = 0, kill = 0; };

// Binomial estimate for one weapon, capped at remaining HP. The defender
// can retaliate only with a matching range. Marksman applies on offense.
inline Damage damage(const Unit& a, const Unit& d, const Weapon& w, const Tile& tile,
                     int tod, bool offense) {
    int resist = size_t(w.kind) < d.resistance.size() ? d.resistance[w.kind] : 0;
    int hit = 100-d.evade(tile);
    if (w.accuracy == 70) hit = 70;
    if (offense && w.accuracy == 60) hit = std::max(hit,60);
    double multiplier = (100.+daylight(a,tod))*(100.-resist)/(a.slow ? 20000. : 10000.);
    double strike = std::max(1.,std::round(w.damage*multiplier));
    double p = std::clamp(hit/100.,0.,1.);
    int count = std::clamp(w.count,0,64);
    double prob = std::pow(1-p,count), expected = 0, fatal = 0;
    if (p == 1.) prob = 1.;
    for (int k=p == 1. ? count : 0; k<=count; ++k) {
        expected += prob*std::min(double(d.hp),k*strike);
        if (k*strike >= d.hp) fatal += prob;
        if (k<count) prob *= (count-k)*p/((k+1)*(1.-p));
    }
    return {float(expected),float(fatal)};
}

inline bool fast(const std::string& name) {
    static const std::set<std::string> scouts = {"Ghost","Gryphon Rider","Cavalryman","Wolf Rider",
                                                "Elvish Scout","Drake Fighter","Vampire Bat"};
    return scouts.count(name) != 0;
}
inline double share(const std::string& type) {
    // Soft composition prior. Counts and scout coverage remain separate
    // features so the network can change the mix over the course of a game.
    static const std::map<std::string,double> weights = {
        {"Skeleton",4},{"Skeleton Archer",1.7f},{"Dark Adept",5},{"Ghost",2},{"Ghoul",1},
        {"Vampire Bat",.55f},{"Walking Corpse",.1f},{"Spearman",6},{"Cavalryman",2.5f},
        {"Mage",3},{"Horseman",1.5f},{"Bowman",1.6f},{"Elvish Fighter",5},{"Elvish Archer",2},
        {"Elvish Shaman",2},{"Elvish Scout",1},{"Wose",3},{"Drake Burner",3},{"Drake Clasher",2},
        {"Drake Fighter",4},{"Saurian Augur",3},{"Orcish Grunt",6},{"Orcish Archer",2.5f},
        {"Orcish Assassin",2},{"Troll Whelp",3},{"Wolf Rider",1},{"Dwarvish Fighter",4},
        {"Dwarvish Thunderer",2},{"Gryphon Rider",2},{"Footpad",2},{"Thief",1.5f},{"Poacher",1.5f}
    };
    auto it = weights.find(type);
    return it == weights.end() ? 1.f : it->second;
}

// A reverse shortest path charges the terrain of the hex being entered.
// Occupancy, enemy control and the legal first leg come from the host's reach.
struct Field {
    std::map<int,int> cost;
    Field(const Board& b, const Unit& u, int goal, int limit) {
        using Item = std::pair<int,int>;
        std::priority_queue<Item,std::vector<Item>,std::greater<Item>> q;
        cost[goal] = 0;
        q.push({0,goal});
        while (!q.empty()) {
            const auto [d,k] = q.top();
            q.pop();
            if (cost[k] != d) continue;
            auto t = b.tiles.find(k);
            if (t == b.tiles.end()) continue;
            size_t terrain = t->second.terrain;
            int step = terrain < u.movement.size() ? u.movement[terrain] : 1;
            if (step < 1 || step > u.speed || d+step > limit) continue;
            for (int n : neighbors(k)) {
                if (!b.tiles.count(n)) continue;
                auto [it,fresh] = cost.emplace(n,d+step);
                if (fresh || it->second > d+step) {
                    it->second = d+step;
                    q.push({d+step,n});
                }
            }
        }
    }
    int at(int k, int fallback) const {
        auto i = cost.find(k);
        return i == cost.end() ? fallback : i->second;
    }
};

inline void enrich(const Board& b, std::vector<Candidate>& rows, int home, int goal) {
    int leader = home, scouts = 0, population = 0;
    std::map<std::string,int> counts;
    std::vector<int> villages, foes;
    std::map<int,std::vector<int>> threats;
    bool canHire = false;
    for (const auto& [at,t] : b.tiles) if (t.flags & 1) villages.push_back(at);
    for (const auto& [at,u] : b.units) {
        if (u.friendly()) {
            if (u.leader) leader = at;
            else {
                ++counts[u.type];
                ++population;
                scouts += fast(u.type);
            }
        }
        if (!u.enemy()) continue;
        foes.push_back(at);
        std::set<int> seen;
        for (int h : u.reach) for (int n : neighbors(h)) seen.insert(n);
        for (int n : neighbors(at)) seen.insert(n);
        for (int n : seen) threats[n].push_back(at);
    }
    std::map<int,std::set<int>> attackers;
    for (const auto& row : rows) {
        if (row.action.hire) canHire = true;
        if (row.action.target) attackers[row.action.target].insert(row.action.from);
    }
    std::map<int,int> pressure;
    for (int v : villages) {
        for (const auto& [at,u] : b.units)
            if (u.friendly() && !u.leader && distance(at,v) <= 4) ++pressure[v];
    }
    // Score the most attractive unclaimed lane for each unit. Units that
    // have finished moving reserve nearby villages for the rest of the turn.
    struct Plan { int village = 0, rival = 0, crowd = 0; };
    std::map<int,Plan> plans;
    std::map<int,Field> paths;
    for (const auto& [at,u] : b.units) {
        if (!u.friendly() || u.moves <= 0) continue;
        auto& plan = plans[at];
        double lowest = 1e9;
        for (int v : villages) {
            auto& t = b.tiles.at(v);
            if (t.owner > 0 && u.hp + 8 >= u.maxHp) continue;
            if (v != at && b.units.count(v)) continue;
            int d = distance(at,v), crowd = 0;
            for (const auto& [k,p] : b.units)
                if (k != at && p.friendly() && !p.leader && distance(k,v) < d)
                    crowd += p.moves > 0 ? 1 : 2;
            const bool now = std::find(u.reach.begin(),u.reach.end(),v) != u.reach.end();
            double cost = d + 2.8*crowd - (now ? 5 : 0) - (t.owner<0 ? 2 : 0);
            if (cost < lowest) {
                lowest = cost;
                plan.village = v;
                plan.crowd = crowd;
            }
        }
        for (int e : foes)
            if (!plan.rival || distance(at,e) < distance(at,plan.rival)) plan.rival = e;
        int dest = u.leader ? home : plan.village;
        if (dest && dest != at && distance(at,dest) <= 14)
            paths.try_emplace(at,b,u,dest,std::min(28,2*distance(at,dest)+4));
    }

    for (auto& [a,x] : rows) {
        x[68] = float(canHire);
        x[69] = ratio(double(threats[leader].size()),4);
        x[70] = ratio(population,16);
        if (!a.to) continue;
        const Tile& tile = b.tiles.at(a.to);
        x[48] = float(x[20] && tile.owner < 0);
        x[62] = goal ? ratio(distance(home,goal)-distance(a.to,goal),24) : 0;
        x[63] = float((tile.flags & 8) != 0);
        if (a.hire) {
            const auto& h = *std::find_if(b.roster.begin(),b.roster.end(),[&](const Hire& v){return v.index == a.hire;});
            const int count = counts[h.type];
            x[46] = float(fast(h.type));
            x[64] = ratio(count,8);
            x[65] = ratio(share(h.type),6*(1.+1.4*count));
            int lane = 18;
            for (int v : villages) {
                if (b.tiles.at(v).owner > 0) continue;
                lane = std::min(lane,distance(a.to,v)+pressure[v]*3);
            }
            x[66] = ratio(9-lane,9);
            x[67] = float(x[46] && !scouts && b.turn <= 2);
            continue;
        }
        const Unit& u = b.units.at(a.from);
        auto& plan = plans[a.from];
        x[40] = ratio(daylight(u,b.tod),100);
        x[41] = ratio(daylight(u,b.nextTod),100);
        x[42] = float(u.needed > 0 && u.needed <= 8);
        x[43] = float(u.poisoned);
        x[44] = float(u.regenerates);
        x[45] = ratio(u.maxHp-u.hp,16);
        x[46] = float(fast(u.type));
        x[47] = ratio(u.speed,10);
        x[49] = x[19]*x[45];
        x[50] = float((b.tiles.at(a.from).flags & 1) && a.from != a.to);
        x[51] = float(x[24] > 0);
        const int v = u.leader ? home : plan.village;
        if (v) {
            auto path = paths.find(a.from);
            auto cost = [&](int at) {
                int rough = distance(at,v);
                return path == paths.end() ? rough : path->second.at(at,rough*2+4);
            };
            int left = cost(a.to);
            x[52] = ratio(cost(a.from)-left,u.speed);
            x[53] = ratio(left,3*u.speed);
            x[54] = float(left <= u.speed);
            x[55] = ratio(plan.crowd,4);
        }
        if (plan.rival) {
            x[56] = ratio(distance(a.from,plan.rival)-distance(a.to,plan.rival),u.speed);
            x[57] = ratio(distance(a.to,plan.rival),15);
        }
        x[58] = home ? ratio(distance(a.from,home)-distance(a.to,home),u.speed) : 0;
        x[59] = float((b.tiles.at(a.from).flags & 4) != 0);
        float exposure = 0;
        int friends = 0;
        for (const auto& [at,f] : b.units) {
            if (at != a.from && f.friendly() && distance(at,a.to) <= 3) ++friends;
        }
        for (int e : threats[a.to]) {
            const Unit& rival = b.units.at(e);
            float worst = 0;
            for (const auto& w : rival.weapons)
                worst = std::max(worst,damage(rival,u,w,tile,b.nextTod,true).loss);
            exposure += worst;
        }
        x[60] = ratio(exposure,2*u.hp);
        x[61] = ratio(friends,6);
        x[71] = goal ? ratio(distance(a.to,goal),30) : 0;
        if (!a.target) continue;
        const Unit& d = b.units.at(a.target);
        const auto& w = u.weapons.at(a.weapon-1);
        Damage dealt = damage(u,d,w,b.tiles.at(a.target),b.tod,true);
        Damage counter;
        for (const auto& arm : d.weapons) {
            if (arm.ranged != w.ranged) continue;
            auto reply = damage(d,u,arm,tile,b.tod,false);
            if (reply.loss > counter.loss) counter = reply;
        }
        x[32] = dealt.kill;
        x[33] = ratio(dealt.loss,30);
        x[34] = ratio(counter.loss,30);
        x[35] = counter.kill;
        x[36] = ratio(dealt.loss*d.cost/std::max(1,d.maxHp) - counter.loss*u.cost/std::max(1,u.maxHp),15);
        x[37] = ratio(double(attackers[a.target].size()),6);
        x[38] = ratio(dealt.loss*float(attackers[a.target].size()),2*d.hp);
        x[39] = float(!counter.loss);
    }
}
} // namespace wsnn
