#pragma once

namespace wsnn {
// Look ahead to the next move and compare the value of arriving at
// villages, joining a fight, relieving the keep or recovering hit points.
struct Plans {
    struct Lane { int hex = 0; float value = -1e4f; };
    std::map<int,Lane> lanes;
    std::map<int,int> danger;
    std::map<int,Field> routes;
    int home, chief = 0, rival = 0, allies = 0, enemies = 0;
    bool siege = false;

    explicit Plans(const Board& b) : home(b.spawn) {
        std::vector<int> villages;
        for (const auto& [at,t] : b.tiles) {
            if (t.flags & 1) villages.push_back(at);
            if (t.flags & 4 && distance(at,home) > distance(rival ? rival : home,home)) rival = at;
        }
        int king = 0;
        for (const auto& [at,u] : b.units) {
            if (u.enemy()) {
                ++enemies;
                if (u.leader) king = at;
                std::set<int> covered;
                for (int h : u.reach) for (int n : neighbors(h)) covered.insert(n);
                for (int n : neighbors(at)) covered.insert(n);
                for (int h : covered) ++danger[h];
            }
            if (u.friendly()) {
                if (u.leader) chief = at;
                else ++allies;
            }
        }
        if (king) rival = king;
        if (b.campaign && b.signpost && chief && b.units.count(chief)) {
            routes.try_emplace(chief,b,b.units.at(chief),b.signpost,120);
        }
        siege = allies >= 10 || (king && allies > enemies+2);
        for (const auto& [at,u] : b.units) {
            if (!u.friendly() || u.leader || u.moves <= 0) continue;
            Lane lane;
            auto offer = [&](int k,float weight) {
                float value = weight - 1.6f*distance(at,k);
                if (value > lane.value) lane = {k,value};
            };
            const bool hurt = u.hp*2 < u.maxHp || u.poisoned;
            const bool scout = u.speed >= 7 || u.level == 0;
            for (int v : villages) {
                const auto& t = b.tiles.at(v);
                if (v != at && b.units.count(v)) continue;
                if (hurt) offer(v,55.f - 6*std::min(4,danger[v]));
                if (t.owner > 0) continue;
                int crowd = 0;
                for (const auto& [h,p] : b.units)
                    if (at != h && p.friendly() && !p.leader && distance(h,v) < distance(at,v))
                        crowd += p.moves ? 1 : 2;
                float value = 20.f + 8*(t.owner < 0) + 10*scout + 8*(distance(home,v) <= 8);
                offer(v,value-3*std::min(4,crowd)-3*std::min(3,danger[v]));
            }
            for (const auto& [k,e] : b.units) {
                if (!e.enemy()) continue;
                float value = 16.f + 7*(1-ratio(e.hp,e.maxHp)) + 5*(b.tiles.at(k).flags&1);
                if (distance(k,chief) <= 6) value += 14;
                if (e.leader) value += siege ? 28.f : 6.f;
                if (!scout) for (const auto& [h,p] : b.units)
                    if (h != at && p.friendly() && !p.leader && distance(h,k) <= p.speed) value += 1.6f;
                offer(k,value);
            }
            if (!lane.hex || (siege && lane.value < 3 && rival)) lane.hex = rival;
            lanes[at] = lane;
            if (lane.hex && lane.hex != at)
                routes.try_emplace(at,b,u,lane.hex,std::min(36,2*distance(at,lane.hex)+5));
        }
    }
    float rank(const Board& b, const Candidate& c, float logit) {
        const auto& a = c.action;
        const auto& x = c.x;
        if (!a.to) return 0;
        if (b.campaign && a.from) {
            const auto& actor = b.units.at(a.from);
            if (b.signpost && !actor.leader && a.to == b.signpost) return -1000.f;
            const float risk = x[60]*2*actor.hp;
            const float prior = std::clamp(logit,-8.f,8.f);
            // A marked exit changes the leader's job from recruiting to
            // escaping. Weigh distance gained against exposure to attacks.
            if (actor.leader && b.signpost && routes.count(a.from)) {
                const auto& path = routes.at(a.from);
                const auto cost = [&](int k) { return path.at(k,2*distance(k,b.signpost)+10); };
                if (a.to == b.signpost) return 1000.f;
                if (a.target) return -1000.f;
                if (b.turn == 1 && b.gold >= 14 && x[68]) return -100.f;
                float advance = float(cost(a.from)-cost(a.to));
                return 9*advance + .3f*prior + 3*x[22] + 3*x[61] - 1.4f*risk -
                       4*std::max(0.f,risk-actor.hp*.60f);
            }
            if (actor.hero || actor.leader) {
                if (a.target) {
                    if (risk+30*x[34] > .40f*actor.hp || x[35] > .01f) return -200.f;
                    return prior + 5*x[32] - risk;
                }
                if (actor.leader && x[59] && danger[chief] < 2) return -100.f;
                if (!b.signpost && actor.leader && danger[a.from] >= 2) {
                    return 22 + .25f*prior + 8*x[22] + 5*x[19] + 4*x[61] -
                           8*risk - 1.4f*distance(a.to,home);
                }
                int d = distance(a.to,chief);
                float follow = float(distance(a.from,chief)-d);
                return 2*follow + .3f*prior + x[49]*8 + x[22]*3 + 4*x[61] -
                       4*risk - 2*std::abs(d-3) - 3 + 5*std::min(6,danger[a.from]);
            }
            if (b.signpost && !a.target) {
                float progress = float(distance(a.from,b.signpost)-distance(a.to,b.signpost));
                int gap = distance(a.to,chief);
                return prior + 2*progress - .4f*risk + 8*x[20] + 4*x[22] - 1.5f*std::max(0,gap-6);
            }
        }
        if (b.turn <= 3) return logit;
        if (a.hire) {
            const auto& hire = *std::find_if(b.roster.begin(),b.roster.end(),[&](const Hire& h){return h.index == a.hire;});
            float value = 12.f + .7f*logit;
            if (hire.type == "Dark Adept") value += 3;
            if (hire.type == "Skeleton Archer" || hire.type == "Ghoul") value -= 2;
            if (hire.level == 0 && !danger[chief]) value -= 8;
            return value;
        }
        const auto& u = b.units.at(a.from);
        const float prior = std::clamp(logit,-15.f,15.f);
        const float risk = x[60]*2*u.hp;
        const float guard = x[23]*6 + x[61]*2;
        const bool claim = x[20] > 0;
        if (a.target) {
            const auto& enemy = b.units.at(a.target);
            float value = 30*(x[33]-x[34]) + 25*x[32] - 29*x[35] + 7*x[38] + 7*x[36];
            float future = std::max(0.f,risk-11*x[32]-2*guard);
            value -= .32f*future + .8f*std::max(0.f,future-u.hp*.85f);
            value += 8*(x[22]-.4f) + 3*x[19] + 9*claim + 1.5f*guard;
            if (u.leader) value -= 150*x[35]+3*std::max(0.f,risk+30*x[34]+10-u.hp);
            if (enemy.leader) value += 100*x[32]+24*x[33];
            if (distance(chief,a.target) <= 3) value += 6;
            return value*.56f + .85f*prior;
        }
        if (u.leader) {
            if (a.to == home && risk < .5f*u.hp) return 50;
            if (a.from == home && danger[home] < 2) return -100;
            return .55f*prior + 8*x[58] + 6*x[19] - risk;
        }
        int goal = lanes[a.from].hex;
        if (!goal) return prior;
        auto route = routes.find(a.from);
        auto steps = [&](int k) {
            int d = distance(k,goal);
            return route == routes.end() ? d : route->second.at(k,d*2+5);
        };
        int progress = steps(a.from)-steps(a.to);
        float gain = 1.65f*std::clamp(progress,-u.speed,u.speed);
        gain += 9*(x[22]-.45f) + 1.25f*guard - x[50]*(healing(u)+6*(danger[a.from]>0));
        gain += x[19]*(3+healing(u)) + 20*claim + 6*x[48];
        gain -= .34f*risk + std::max(0.f,risk-.65f*u.hp)*1.2f;
        if (a.to == goal && !claim) gain += 2;
        if (danger[a.from]) gain += std::min(8,4*danger[a.from]);
        // Keep fresh reinforcements moving toward the fight even when
        // the learned policy rates ending the turn above a distant march.
        if (!b.campaign && u.hp*4 >= 3*u.maxHp && !danger[a.to] && progress > 0)
            gain += 2.f*guard + .45f*progress;
        return .65f*prior + gain*.62f;
    }
    static float healing(const Unit& u) { return u.poisoned ? 16.f : float(std::min(8,u.maxHp-u.hp)); }
};
} // namespace wsnn
