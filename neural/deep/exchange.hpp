#pragma once

namespace wsnn::deep {
// Probabilities of each additional hit and first casualty, conditional on
// this side getting all of its scheduled strikes. The two independent
// sequences are interleaved below, with no more blows after a death.
struct Blows {
    int count = 0;
    double loss[65]{}, fatal[65]{};
    Blows() = default;
    Blows(const Unit& a, const Unit& d, const Weapon& w, const Tile& tile, int tod, bool offense) {
        if (d.hp <= 0) return;
        count = std::clamp(w.count,0,64);
        int resist = size_t(w.kind)<d.resistance.size() ? d.resistance[w.kind] : 0;
        int chance = 100-d.evade(tile);
        if (w.accuracy == 70) chance = 70;
        if (w.accuracy == 60 && offense) chance = std::max(60,chance);
        double p = std::clamp(chance/100.,0.,1.);
        double scale = (100.+daylight(a,tod))*(100.-resist)/(a.slow ? 20000. : 10000.);
        double strike = std::max(1.,std::round(w.damage*scale));
        double alive[65] = {1};
        for (int i=1; i<=count; ++i) {
            for (int j=i-1; j>=0; --j) {
                const double q = alive[j]*p;
                const double remaining = d.hp-j*strike;
                alive[j] -= q;
                if (q == 0) continue;
                loss[i] += q*std::min(remaining,strike);
                if (remaining <= strike) fatal[i] += q;
                else alive[j+1] += q;
            }
        }
    }
};

// Estimate ordinary attacks. Unreported specials and level-ups can change the result.
struct Exchange {
    double dealt = 0, returned = 0, kill = 0, death = 0;
    Exchange(const Blows& ours, const Blows& theirs) {
        double us = 1, them = 1;
        for (int i=1; i<=std::max(ours.count,theirs.count); ++i) {
            dealt += us*ours.loss[i];
            kill += us*ours.fatal[i];
            them = std::max(0.,them-ours.fatal[i]);
            returned += them*theirs.loss[i];
            death += them*theirs.fatal[i];
            us = std::max(0.,us-theirs.fatal[i]);
        }
    }
};

inline Exchange exchange(const Board& b, const Action& a) {
    const Unit& u = b.units.at(a.from);
    const Unit& e = b.units.at(a.target);
    const Weapon& w = u.weapons.at(a.weapon-1);
    const Blows first(u,e,w,b.tiles.at(e.at),b.tod,true);
    Exchange worst(first,Blows{});
    for (const auto& r : e.weapons) {
        if (r.ranged != w.ranged) continue;
        Exchange duel(first,Blows(e,u,r,b.tiles.at(a.to),b.tod,false));
        if (duel.returned + u.hp*duel.death > worst.returned + u.hp*worst.death) worst = duel;
    }
    return worst;
}
} // namespace wsnn::deep
