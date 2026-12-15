#pragma once
#include "network.hpp"

namespace wsnn::deep {
// A one-action estimate from the acting player's observations. Keep the same
// visibility boundary for every alternative. Do not invent a hidden army or
// treat discovering a new opponent as losing material.
struct PositionValue {
    using State = std::array<float,Network::columns.size()>;
    const Board& b;
    const Network& net;
    State state{};
    float before = .5f;

    PositionValue(const Board& board, const Network& model, const Features& x) : b(board), net(model) {
        for (size_t i=0; i<state.size(); ++i) state[i] = x[Network::columns[i]];
        if (active()) before = estimate(state);
    }

    bool active() const { return !b.campaign && !net.critic.layers.empty(); }

    float estimate(State curve) const {
        for (size_t i=0; i<curve.size(); ++i) {
            float low = i == 0 || i == 1 || i == 6 ? -1.f : 0.f;
            curve[i] = std::clamp(curve[i],low,1.f);
        }
        const float z = std::clamp(net.critic.score(curve),-20.f,20.f);
        return 1.f/(1.f+std::exp(-z));
    }

    float after(const Candidate& c) const {
        const auto& a = c.action;
        if (!a.to || !active()) return before;
        const auto& x = c.x;
        auto s = state;
        if (a.hire) {
            // A recruit converts gold to army strength. Smooth the estimate
            // because the new unit's traits are undetermined until execution.
            s[0] -= x[14]*.5f;
            s[3] += 1.f/32;
            s[14] += x[14]*.4f;
            return before + .35f*(estimate(s)-before);
        }
        if (x[20]) {
            s[8] += 1.f/16;
            s[x[48] ? 9 : 10] -= 1.f/16;
        }
        const Unit& us = b.units.at(a.from);
        float win = 0, lose = 0;
        if (a.target) {
            const auto& t = b.units.at(a.target);
            if (t.leader) win = x[202];
            else s[15] -= t.cost*(.35f*x[202]+.65f*30*x[200]/std::max(1,t.maxHp))/250;
            s[4] -= x[202]/32;
        }
        // Threat counts are estimates with frozen enemy reach. Full attacks
        // use expected HP loss and the probability of losing the entire unit.
        if (us.leader) {
            lose = x[203];
            s[11] -= 30*x[201]/std::max(1,us.maxHp);
            s[5] = x[25]*2;
            int nearby = 0;
            for (const auto& [k,other] : b.units) nearby += other.enemy() && distance(a.to,k) <= 7;
            s[12] = ratio(nearby,5);
        } else {
            s[3] -= x[203]/32;
            s[14] -= us.cost*(.35f*x[203]+.65f*30*x[201]/std::max(1,us.maxHp))/250;
        }
        s[7] += (float(x[25]>0)-float(x[98]>0))/8;
        if (s == state && !win && !lose) return before;
        return win + std::max(0.f,1-win-lose)*estimate(s);
    }
    float adjustment(const Candidate& c) const {
        return net.strength ? net.strength*(after(c)-before) : 0;
    }
};
} // namespace wsnn::deep
