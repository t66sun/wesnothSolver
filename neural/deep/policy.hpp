#pragma once
#include "mission.hpp"
#ifdef WSNN_VALUE
#include "value.hpp"
#endif
#include <limits>
#ifdef WSNN_LEARNING
#include "trajectory.hpp"
#endif

namespace wsnn::deep {
// Optional residual preferences are in logit units. A model with no tuning
// object ranks the full candidate set with the neural network alone.
inline float adjustment(const Tuning& t, const Candidate& c, float plan) {
    const auto& a = c.action;
    const auto& x = c.x;
    if (!a.to) return 0;
    if (a.hire) return t.recruit + t.adept*x[146] + t.ghost*x[147] + t.scout*x[67];
    float v = t.plan*std::clamp(plan,-30.f,30.f)/10;
    v += t.village*(x[20]+.5f*x[48]);
    if (a.target) {
        v += t.attack*(x[141]+x[32]-x[35]+.4f*x[135]);
        v += t.finish*(x[137]+.25f*x[29]*x[142]);
    } else if (!x[12]) {
        v += t.march*std::max(0.f,.65f*x[112]+.35f*x[18])*(1-x[60])*(1-x[121]);
    }
    v -= t.safety*std::max(0.f,x[99]-.5f*x[32]);
    if (x[12]) v += t.leader*(x[58]+x[21]-x[59]-2*x[60]-x[138]);
    return v;
}

struct Ranking {
    const Options& options;
    std::vector<size_t> indices;
    std::vector<float> scores, extra;
    Ranking(const Board& b, const Network& net, const Options& candidates) : options(candidates) {
        const auto& rows = options.rows;
        Mission mission(b,net.tuning);
#ifdef WSNN_VALUE
        PositionValue value(b,net,rows.front().x);
#endif
        scores.reserve(rows.size());
        extra.reserve(rows.size());
        for (size_t i=0; i<rows.size(); ++i) {
            const auto& c = rows[i];
            float score = net.score(c.x);
            float bias = adjustment(net.tuning,c,options.plans[i]);
#ifdef WSNN_VALUE
            bias += value.adjustment(c);
#endif
            if (mission.enabled() && i) {
                bias = scores.front()-score + mission.rank(c,score-scores.front(),options.plans[i]);
            } else if (b.campaign && net.tuning.campaign && c.action.from) {
                const auto& u = b.units.at(c.action.from);
                if (u.hero || u.leader || (b.signpost && c.action.to == b.signpost)) {
                    float logit = std::clamp(score-scores.front(),-8.f,8.f);
                    bias = scores.front()-score + options.plans[i] + .25f*logit;
                } else if (b.signpost && !c.action.target) bias += net.tuning.campaign*options.plans[i];
            }
            scores.push_back(score+bias);
            extra.push_back(bias);
        }
        // A lone opening leader can otherwise pass forever on unfamiliar
        // maps. Preserve the learned order of hires, including the placement.
        if (net.tuning.opening > 0 && !b.campaign && b.turn == 1 &&
                rows.front().x[9] == 1.f/32 && !rows.front().x[10] && rows.front().x[68]) {
            float best = -std::numeric_limits<float>::infinity();
            for (size_t i=0; i<rows.size(); ++i)
                if (rows[i].action.hire) best = std::max(best,scores[i]);
            const float boost = *std::max_element(scores.begin(),scores.end()) - best + net.tuning.opening;
            for (size_t i=0; i<rows.size(); ++i) if (rows[i].action.hire) {
                scores[i] += boost;
                extra[i] += boost;
            }
        }
        indices.resize(rows.size());
        std::iota(indices.begin(),indices.end(),size_t(0));
        std::stable_sort(indices.begin(),indices.end(),[&](size_t i, size_t j){ return scores[i] > scores[j]; });
    }

    // Ask once about hires that can reach the top K. Remove unverified
    // placements before sampling so the policy distribution is reproducible.
    void legal(int& id, size_t k) {
        std::vector<size_t> hires;
        size_t moves = 0;
        for (auto i : indices) {
            if (options.rows[i].action.hire) {
                if (hires.size() < 32) hires.push_back(i);
            } else if (++moves == k) break;
        }
        if (!hires.empty()) {
            reply(id);
            std::cout << "\"type\":\"query\",\"queries\":[";
            for (size_t j=0; j<hires.size(); ++j) {
                const auto& a = options.rows[hires[j]].action;
                std::cout << (j ? "," : "") << "{\"type\":\"legal\",\"hire\":" << a.hire << ",\"to\":" << a.to << '}';
            }
            std::cout << "]}" << std::endl;
            auto res = request();
            int next = requestId(res);
            require(next > id && res.GetNamedString(L"type") == L"results","Stale result");
            id = next;
            const auto allowed = res.GetNamedArray(L"results");
            require(allowed.Size() == hires.size(),"Missing legal result");
            size_t j = 0, count = 0;
            for (auto i : indices) {
                if (options.rows[i].action.hire && (j >= hires.size() || !allowed.GetBooleanAt(uint32_t(j++)))) continue;
                indices[count++] = i;
                if (count == k) break;
            }
            indices.resize(count);
        } else if (indices.size() > k) indices.resize(k);
        require(!indices.empty(),"Empty policy support");
    }
};

inline void runSession() {
    std::string line;
    std::wstring active;
    Network net;
    int last = 0;
#ifdef WSNN_LEARNING
    Trajectory rollout;
#endif
    while (std::getline(std::cin,line)) {
        const auto data = parse(line);
        int id = requestId(data);
        require(id > last,"Stale decision");
        std::wstring name(data.GetNamedString(L"model"));
#ifdef WSNN_VALUE
        if (name.empty()) name = L"value.wsnn";
#else
        if (name.empty()) name = L"arena.wsnn";
#endif
        if (active.empty()) {
            const std::filesystem::path file(name);
            require(name.find_first_of(L"/\\:") == std::wstring::npos &&
                    name.find(L'\0') == std::wstring::npos && file.extension() == L".wsnn",
                    "Expected a .wsnn model filename");
            net = readNetwork(std::filesystem::path(L"models") / file);
            active = name;
        }
        require(name == active,"Model changed within a session");
        const auto b = board(data);
        const Options options(b);
        Ranking ranking(b,net,options);
#ifdef WSNN_LEARNING
        size_t chosen = rollout.choose(data,b,ranking,id);
#else
        ranking.legal(id,1);
        size_t chosen = ranking.indices.front();
#endif
        reply(id);
        order(std::cout,options.rows[chosen].action);
        std::cout << '}' << std::endl;
        last = id;
    }
}
} // namespace wsnn::deep
