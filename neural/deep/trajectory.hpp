#pragma once
#include <cstdlib>
#include <memory>
#include <random>

namespace wsnn::deep {
// Compiled only into the training executable. Every process owns one
// side and one file. All observation fields are from that side's request.
struct Trajectory {
    std::ofstream output;
    std::mt19937 rng;
    float temperature = 1, rate = 0;
    size_t top = 1;
    int seat = 0;
    static std::wstring env(const wchar_t* name) {
        wchar_t* value = nullptr;
        size_t length = 0;
        require(_wdupenv_s(&value,&length,name) == 0,"Cannot read rollout option");
        const std::unique_ptr<wchar_t,decltype(&free)> holder(value,&free);
        return value ? std::wstring(value) : std::wstring();
    }
    template<class T> void emit(T value) {
        static_assert(sizeof(T) == 4);
        output.write(reinterpret_cast<const char*>(&value),4);
    }
    void initialize(const JsonObject& data) {
        int side = field(data,L"side");
        require(side == 1 || side == 2,"Rollouts expect two players");
        if (seat) {
            require(seat == side,"Changed rollout side");
            return;
        }
        seat = side;
        const std::filesystem::path dir(env(L"WSNN_TRACE"));
        if (dir.empty()) return;
        int train = std::stoi(env(L"WSNN_SIDE"));
        require(train >= 0 && train <= 2,"Invalid rollout side");
        rate = std::stof(env(L"WSNN_RATE"));
        temperature = std::stof(env(L"WSNN_TEMP"));
        top = std::stoul(env(L"WSNN_TOP"));
        require(rate >= 0 && rate <= 1 && temperature >= .05f && temperature <= 4 &&
                top > 1 && top <= 32,"Invalid sampling options");
        if (train && train != side) rate = 0;
        rng.seed(std::stoul(env(L"WSNN_SEED"))*3+unsigned(side));
        auto path = dir / (side == 1 ? L"policy-1.wsrt" : L"policy-2.wsrt");
        require(!std::filesystem::exists(path),"Refusing to overwrite a trajectory");
        output.open(path,std::ios::binary);
        require(output.good(),"Cannot open trajectory");
        output.write("WSR1",4);
        emit(uint32_t(inputCount));
    }

    template<class Ranking> size_t choose(const JsonObject& data, const Board& b, Ranking& ranking, int& id) {
        if (seat || !env(L"WSNN_TRACE").empty()) initialize(data);
        bool sample = rate > 0 && std::bernoulli_distribution(rate)(rng);
        ranking.legal(id,sample ? top : 1);
        const auto& set = ranking.indices;
        uint32_t picked = 0;
        if (sample && set.size() > 1) {
            std::vector<double> prob;
            for (auto i : set)
                prob.push_back(std::exp((ranking.scores[i]-ranking.scores[set.front()])/double(temperature)));
            picked = std::discrete_distribution<uint32_t>(prob.begin(),prob.end())(rng);
        }
        if (output.is_open()) {
            const bool trace = sample && set.size() > 1;
            float villages = 0, material = 0, health = 0;
            for (const auto& [_,t] : b.tiles) villages += (t.flags & 1) && t.owner == 1;
            for (const auto& [_,u] : b.units) {
                if (!u.friendly()) continue;
                if (u.leader) health = ratio(u.hp,u.maxHp);
                else material += u.cost*(.35f+.65f*ratio(u.hp,u.maxHp));
            }
            emit(uint32_t(b.turn));
            emit(uint32_t(trace ? set.size() : 0));
            emit(picked);
            emit(villages); emit(material); emit(float(b.gold)); emit(health); emit(temperature);
            if (trace) for (auto i : set) {
                emit(ranking.extra[i]);
                emit(ranking.scores[i]);
                const auto& x = ranking.options.rows[i].x;
                output.write(reinterpret_cast<const char*>(x.data()),sizeof(float)*x.size());
            }
            output.flush();
            require(output.good(),"Incomplete trajectory");
        }
        return set.at(picked);
    }
};
} // namespace wsnn::deep
