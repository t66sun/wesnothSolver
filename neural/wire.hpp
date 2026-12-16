#pragma once
#include "features.hpp"
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Data.Json.h>
#include <iostream>
#include <string>

namespace wsnn {
using winrt::Windows::Data::Json::JsonObject;
using winrt::Windows::Data::Json::JsonArray;
using winrt::Windows::Data::Json::IJsonValue;
inline void require(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(message);
}
inline int integer(double value) {
    require(std::isfinite(value) && value == std::trunc(value) && std::abs(value) <= 2147483647,
            "Invalid integer");
    return static_cast<int>(value);
}
inline int field(const JsonObject& data, const wchar_t* key) {
    return integer(data.GetNamedNumber(key));
}
inline int index(const IJsonValue& value) {
    auto n = integer(value.GetNumber());
    require(n > 0 && n < 1000000, "Invalid hex");
    return n;
}
inline Board board(const JsonObject& j) {
    require(field(j,L"protocol") == 1 && j.GetNamedString(L"type") == L"decide", "Expected protocol v1 board");
    Board b{};
    b.tod = field(j,L"tod");
    b.nextTod = integer(j.GetNamedNumber(L"nextTod", b.tod));
    b.turn = field(j,L"turn");
    b.lastTurn = field(j,L"lastTurn");
    b.gold = field(j,L"gold");
    b.fog = j.GetNamedBoolean(L"fog");
    b.campaign = j.GetNamedBoolean(L"campaign",false);
    b.spawn = field(j,L"spawn");
    b.signpost = field(j,L"signpost");
    require(b.spawn >= 0 && b.spawn < 1000000 && b.signpost >= 0 && b.signpost < 1000000, "Invalid goal");
    for (const auto& v : j.GetNamedArray(L"tiles")) {
        auto t = v.GetArray();
        int at = index(t.GetAt(0));
        Tile tile{integer(t.GetNumberAt(1)),integer(t.GetNumberAt(2)),integer(t.GetNumberAt(3))};
        require(b.tiles.emplace(at,tile).second, "Duplicate tile");
    }
    for (const auto& v : j.GetNamedArray(L"units")) {
        auto p = v.GetObject();
        Unit u{};
        u.at = index(p.GetNamedValue(L"at"));
        u.side = field(p,L"side");
        u.hp = field(p,L"hp");
        u.maxHp = field(p,L"maxHp");
        u.moves = field(p,L"moves");
        u.speed = field(p,L"speed");
        u.attacks = field(p,L"attacks");
        u.level = field(p,L"level");
        u.cost = field(p,L"cost");
        u.leader = p.GetNamedBoolean(L"leader");
        u.statue = p.GetNamedBoolean(L"statue");
        for (const auto& n : p.GetNamedArray(L"reach")) u.reach.push_back(index(n));
        for (const auto& n : p.GetNamedArray(L"defense")) u.defense.push_back(integer(n.GetNumber()));
#ifdef WSNN_TACTICS
        u.type = winrt::to_string(p.GetNamedString(L"type"));
        u.hero = p.GetNamedBoolean(L"hero",false) || p.GetNamedBoolean(L"fixedName",false);
#ifdef WSNN_DEEP
        u.essential = p.GetNamedBoolean(L"hero",false);
#ifdef WSNN_VALUE
        u.healer = p.GetNamedBoolean(L"heals",false);
        u.skirmisher = p.GetNamedBoolean(L"skirmisher",false);
#endif
#endif
        u.alignment = field(p,L"alignment");
        u.needed = integer(p.GetNamedNumber(L"needed",0));
        u.poisoned = p.GetNamedBoolean(L"poison",false);
        u.regenerates = p.GetNamedBoolean(L"regenerates",false);
        u.slow = p.GetNamedBoolean(L"slow",false);
        for (const auto& n : p.GetNamedArray(L"resistance")) u.resistance.push_back(integer(n.GetNumber()));
        for (const auto& n : p.GetNamedArray(L"moveCost")) u.movement.push_back(integer(n.GetNumber()));
#endif
        for (const auto& item : p.GetNamedArray(L"weapons")) {
            auto w = item.GetObject();
            u.weapons.push_back({field(w,L"damage"),field(w,L"count"),w.GetNamedBoolean(L"ranged"),
                                 integer(w.GetNamedNumber(L"kind",0)),integer(w.GetNamedNumber(L"accuracy",0))});
        }
        require(b.tiles.count(u.at) && b.units.emplace(u.at,std::move(u)).second, "Invalid unit position");
    }
    for (const auto& v : j.GetNamedArray(L"roster")) {
        auto h = v.GetObject();
        b.roster.push_back({field(h,L"index"),field(h,L"cost"),field(h,L"hp"),field(h,L"level"),field(h,L"recall"),
                            winrt::to_string(h.GetNamedString(L"type",L""))});
    }
    return b;
}

inline void order(std::ostream& out, const Action& a) {
    out << "\"type\":\"" << types[int(a.kind)] << '"';
    if (a.hire) out << ",\"hire\":" << a.hire;
    if (a.from) out << ",\"from\":" << a.from;
    if (a.to) out << ",\"to\":" << a.to;
    if (a.target) out << ",\"target\":" << a.target << ",\"weapon\":" << a.weapon;
}
inline void inputs(std::ostream& out) {
    out << '[';
    for (size_t i=0; i<names.size(); ++i) out << (i ? ",\"" : "\"") << names[i] << '"';
    out << ']';
}
template<class Sequence>
void numbers(std::ostream& out, const Sequence& values) {
    out << '[';
    for (size_t i=0; i<values.size(); ++i) out << (i ? "," : "") << values[i];
    out << ']';
}
inline void printFeatures(std::ostream& out, const std::vector<Candidate>& rows, const Scorer* model=nullptr) {
    out << "{\"schema\":\"" << schema << "\",\"rows\":[";
    for (size_t i=0; i<rows.size(); ++i) {
        out << (i ? "," : "") << "{\"action\":{";
        order(out,rows[i].action);
        out << "},\"x\":";
        numbers(out,rows[i].x);
        if (model) out << ",\"score\":" << model->score(rows[i].x);
        out << '}';
    }
    out << "]}\n";
}
inline JsonObject parse(const std::string& text) {
    require(!text.empty() && text.size() <= 16*1024*1024, "Invalid message size");
    return JsonObject::Parse(winrt::to_hstring(text));
}
} // namespace wsnn
