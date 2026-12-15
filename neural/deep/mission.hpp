#pragma once
#include "observation.hpp"

namespace wsnn::deep {
// A campaign can have more starting gold, more allies and a different
// victory condition than a duel. Bound the influence of an out-of-domain
// stop logit, then use the same policy to order comparable alternatives.
struct Mission {
    const Board& b;
    const Tuning& t;
    int chief = 0, enemy = 0, nearest = 1000, danger = 0, troops = 0;
    std::map<std::vector<int>,Field> paths;

    Mission(const Board& position, const Tuning& weights) : b(position), t(weights) {
        if (!enabled()) return;
        for (const auto& [at,u] : b.units) if (u.friendly()) {
            if (u.leader) chief = at;
            else ++troops;
        }
        for (const auto& [at,u] : b.units) if (u.enemy()) {
            if (u.leader && (!enemy || distance(at,chief) < distance(enemy,chief))) enemy = at;
            nearest = std::min(nearest,distance(at,chief));
            if (distance(at,chief) == 1 || std::any_of(u.reach.begin(),u.reach.end(),
                [&](int k){return distance(k,chief) == 1;})) ++danger;
        }
    }
    bool enabled() const { return b.campaign && t.mission > 0; }

    float progress(const Unit& u, int to) {
        int goal = b.signpost ? b.signpost : enemy;
        if (!goal || !u.speed) return 0;
        auto key = u.movement;
        key.push_back(u.speed);
        auto& path = paths.try_emplace(key,b,u,goal,96).first->second;
        auto cost = [&](int k){return path.at(k,2*distance(k,goal)+16);};
        return ratio(cost(u.at)-cost(to),u.speed);
    }

    float hire(const Candidate& c, float neural) const {
        const auto& a = c.action;
        const auto& h = *std::find_if(b.roster.begin(),b.roster.end(),[&](const Hire& x){return x.index == a.hire;});
        const auto& x = c.x;
        float bonus = 0;
        if (b.signpost) {
            if (b.turn > 1 || troops >= 7) return -100;
            bonus = 4*x[46] - 5*x[64] + 2*x[18];
        } else {
            if (h.type == "Mermaid Initiate") bonus += 4;
            if (h.type == "Merman Fighter") bonus += 1.5f;
            if (h.level == 0) bonus += t.muster*(b.turn <= 2 ? 4.f : 1.f);
            bonus += 1.5f*x[66] + 2*x[18];
        }
        return 26 + (b.turn < 3 ? 9 : 0) + .65f*neural + bonus;
    }

    float rank(const Candidate& c, float delta, float plan) {
        const auto& a = c.action;
        if (!a.to) return 0;
        const auto& x = c.x;
        float neural = 8*std::tanh(.125f*delta);
        if (a.hire) return hire(c,neural);
        const auto& u = b.units.at(a.from);
        const float risk = x[60]*2*u.hp;
        const float after = std::max(0.f,risk - 10*x[32]) + 30*x[34];
        const float support = 6*x[23] + 3*x[61];
        const float defense = (x[22]-.4f)*9;
        const float heal = x[19] * (2+Plans::healing(u));
        const float win = x[29]*(180*x[32]+65*x[33]+10);
        if (b.signpost && a.to == b.signpost) return u.leader ? 1000.f : -1000.f;
        if (b.signpost && u.leader) {
            if (a.target || (b.turn == 1 && x[68] && b.gold >= 14)) return -300.f;
            return plan + .25f*neural + 1.5f*support + 4*x[19];
        }
        if (u.leader || u.essential) {
            if (a.target) {
                if (after > .46f*u.hp || x[35] > .01f) return -200.f;
                return .6f*neural + 10*x[32] + 18*x[33] - after + win;
            }
            if (u.leader) {
                if (x[59] && danger < 2 && nearest > 1) return -100.f;
                const int home = b.spawn ? b.spawn : chief;
                float relief = danger ? 28.f : -3.f;
                return relief + .25f*neural + 11*x[58] + 12*x[21] + 2*support + defense + heal -
                       3.5f*risk - .55f*distance(a.to,home);
            }
            if (b.signpost) return plan + .2f*neural;
            int gap = distance(a.to,chief);
            float care = 3*support;
            return .35f*neural + 5*progress(u,a.to) + care + defense + heal + 12*x[98] -
                   2.5f*risk - 1.5f*std::max(0,gap-6) - 2;
        }
        if (a.target) {
            float trade = 20*(x[33]-x[34]) + 15*x[32] - 19*x[35] + 4*x[38] + 5*x[36];
            return .65f*neural + trade + win + defense + heal + 10*x[20] + support +
                   6*x[128] - .25f*risk - .7f*std::max(0.f,after-u.hp*.80f);
        }
        if (b.signpost) {
            int gap = distance(a.to,chief);
            return .6f*neural + t.pressure*(11*progress(u,a.to) + 3*x[118]) +
                   2*support + defense + 4*x[20] - .24f*risk - 1.6f*std::max(0,gap-6) - 1;
        }
        float take = t.mission*(17*x[20]+6*x[48]+(b.turn < 5 ? 4.f : 1.f)*x[52]);
        float push = t.pressure*(8*progress(u,a.to) + 2*x[56])*(1-.8f*x[121]);
        float anchor = x[50]*(5*float(x[98]>0) + Plans::healing(u)) + 3*x[111];
        float penalty = .28f*risk + std::max(0.f,risk-u.hp*.65f);
        return .65f*neural + take + push + 3*x[112] + defense + support + heal +
               6*x[98] + 3*x[118] - anchor - penalty - 2;
    }
};
} // namespace wsnn::deep
