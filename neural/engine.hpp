#pragma once
#include "model.hpp"
#ifdef WSNN_PLANS
#include "plans.hpp"
#endif

namespace wsnn {
inline JsonObject request() {
    std::string line;
    require(bool(std::getline(std::cin,line)),"Missing rule results");
    return parse(line);
}
inline int requestId(const JsonObject& j) {
    require(field(j,L"protocol") == 1 && field(j,L"budgetMs") > 0,"Invalid host request");
    return field(j,L"id");
}
inline void reply(int id) {
    std::cout << "{\"protocol\":1,\"id\":" << id << ',';
}
inline Action select(const Scorer& model, const Board& position, int& id) {
    auto rows = candidates(position);
    struct Rated { float value; Action action; };
    Rated best{model.score(rows[0].x),rows[0].action};
#ifdef WSNN_PLANS
    Plans plans(position);
    const float stop = best.value;
    best.value = 0;
#endif
    std::vector<Rated> hires;
    for (size_t i=1; i<rows.size(); ++i) {
        Rated current{model.score(rows[i].x),rows[i].action};
#ifdef WSNN_PLANS
        current.value = plans.rank(position,rows[i],current.value-stop);
#endif
        if (current.action.hire) hires.push_back(current);
        else if (current.value > best.value) best = current;
    }
    // A single native batch validates only the highest-ranked hires that
    // could beat the best non-hire. Ties preserve the enumeration order.
    std::stable_sort(hires.begin(),hires.end(),[](const Rated& a, const Rated& b) {
        return a.value > b.value;
    });
    size_t n = 0;
    while (n < hires.size() && n < 32 && hires[n].value > best.value) ++n;
    if (!n) return best.action;
    reply(id);
    std::cout << "\"type\":\"query\",\"queries\":[";
    for (size_t i=0; i<n; ++i) {
        const auto& a = hires[i].action;
        std::cout << (i ? "," : "") << "{\"type\":\"legal\",\"hire\":" << a.hire << ",\"to\":" << a.to << '}';
    }
    std::cout << "]}" << std::endl;
    auto result = request();
    int next = requestId(result);
    require(next > id && result.GetNamedString(L"type") == L"results","Stale rule response");
    id = next;
    auto legal = result.GetNamedArray(L"results");
    require(legal.Size() == n,"Incomplete rule response");
    for (uint32_t i=0; i<n; ++i)
        if (legal.GetBooleanAt(i)) return hires[i].action;
    return best.action;
}

inline void serve() {
    std::string line;
    std::wstring active;
    Mlp model;
    int last = 0;
    while (std::getline(std::cin,line)) {
        const auto data = parse(line);
        int id = requestId(data);
        require(id > last,"Stale decision");
        std::wstring name(data.GetNamedString(L"model"));
#ifdef WSNN_TACTICS
        if (name.empty()) name = L"hamlets.wsnn";
#else
        if (name.empty()) name = L"demo.wsnn";
#endif
        if (active.empty()) {
            const std::filesystem::path file(name);
            require(name.find_first_of(L"/\\:") == std::wstring::npos &&
                    name.find(L'\0') == std::wstring::npos && file.extension() == L".wsnn",
                    "Expected a .wsnn model filename");
            model = load(std::filesystem::path(L"models") / file);
            active = name;
        }
        require(name == active,"Model changed within a session");
        const Action action = select(model,board(data),id);
        reply(id);
        order(std::cout,action);
        std::cout << '}' << std::endl;
        last = id;
    }
}
} // namespace wsnn
