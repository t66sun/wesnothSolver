using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class StockAdapter
{
    // Offline approximation of simulate_combat. Alternate strikes; a dead
    // unit cannot retaliate. Keep joint HP and status until the last strike.
    struct Strike
    {
        internal int Damage,Slowed,Count;
        internal double Chance;
        internal bool Drain,Slow,Poison,First;
    }
    struct Result : IEquatable<Result>
    {
        internal int Attacker,Defender,Status;
        public bool Equals(Result other) {
            return Attacker==other.Attacker && Defender==other.Defender && Status==other.Status;
        }
        public override bool Equals(object obj) { return obj is Result && Equals((Result)obj); }
        public override int GetHashCode() { return (Attacker*513+Defender)*16+Status; }
    }
    bool Flanked(Piece a,Cell h,Piece e) {
        return e.At.Near.Any(n=>n.Unit!=null && n.Unit!=a && n.Unit.Own && DistinctLine(h,e.At,n));
    }
    static bool DistinctLine(Cell h,Cell m,Cell n) {
        int x=h.Key/1000,y=m.Key/1000,z=n.Key/1000;
        return x+z==2*y && h.Key%1000-(x-1)/2+n.Key%1000-(z-1)/2==2*(m.Key%1000-(y-1)/2);
    }
    Strike Profile(Piece a,Piece defender,Cell hex,Arm w,bool attacking,int multiplier) {
        int bonus=a.Bonus(b.Tod);
        if(board.Units[a.At.Key].Fearless && bonus<0) bonus=0;
        int hit=w.Accuracy==70?70:Math.Max(attacking?w.Accuracy:0,100-defender.Def(hex));
        double exact=w.Damage*multiplier*(100+bonus)*defender.Resist(w)*.01;
        string race=board.Units[defender.At.Key].Kind.Race;
        bool living=race!="undead" && race!="mechanical";
        int count=w.Swarm?Math.Max(1,w.Count*a.Hp/a.Max):w.Count;
        return new Strike{Damage=Math.Max(1,(int)Math.Floor(exact+(exact>w.Damage?.499999:.5))),
            Slowed=Math.Max(1,(int)Math.Floor(exact*.5+.5)),Count=Math.Min(32,count),Chance=hit*.01,
            Drain=w.Drain && living,Slow=w.Slow,Poison=w.Poison && living,First=w.First};
    }
    static void Add<TKey>(Dictionary<TKey,double> mass,TKey key,double p) {
        if(p==0) return;
        double prior;
        mass.TryGetValue(key,out prior);
        mass[key]=prior+p;
    }
    static void Blow(ref Dictionary<Result,double> mass,Strike shot,bool attack,int max) {
        var next=new Dictionary<Result,double>();
        foreach(var entry in mass) {
            Result pair=entry.Key;
            if(pair.Attacker==0 || pair.Defender==0) { Add(next,pair,entry.Value); continue; }
            Add(next,pair,entry.Value*(1-shot.Chance));
            int hp=attack?pair.Defender:pair.Attacker;
            int damage=Math.Min(hp,(pair.Status&(attack?1:2))!=0?shot.Slowed:shot.Damage);
            int drain=shot.Drain?damage/2:0;
            if(attack) {
                pair.Defender-=damage;
                pair.Attacker=Math.Min(max,pair.Attacker+drain);
            } else {
                pair.Attacker-=damage;
                pair.Defender=Math.Min(max,pair.Defender+drain);
            }
            if(shot.Slow) pair.Status|=attack?2:1;
            if(shot.Poison) pair.Status|=attack?8:4;
            Add(next,pair,entry.Value*shot.Chance);
        }
        mass=next;
    }
    static void Observe(Effects effect,int hp,bool slow,bool poison,double p) {
        Add(effect.Hp,hp,p);
        effect.Average+=hp*p;
        if(slow) effect.Slowed+=p;
        if(poison) effect.Poisoned+=p;
    }
    public Combat Simulate(Piece a,Cell h,Piece e,int weapon) {
        var w=a.Weapons[weapon-1];
        int charge=w.Charge?2:1;
        var attack=Profile(a,e,e.At,w,true,charge*(w.Backstab && Flanked(a,h,e)?2:1));
        var counter=new Strike();
        double best=0;
        bool berserk=w.Berserk;
        foreach(var arm in e.Weapons) if(arm.Ranged==w.Ranged) {
            var retaliation=Profile(e,a,h,arm,false,charge);
            double mean=retaliation.Count*retaliation.Chance*retaliation.Damage;
            if(mean>best) { counter=retaliation; best=mean; berserk=w.Berserk || arm.Berserk; }
        }
        var initial=new Result{Attacker=a.Hp,Defender=e.Hp,Status=(a.Slow?1:0)+(e.Slow?2:0)+(a.Poison?4:0)+(e.Poison?8:0)};
        var mass=new Dictionary<Result,double>{{initial,1}};
        bool first=counter.First && !attack.First;
        for(int round=0;round<(berserk?30:1);round++) {
            for(int i=0;i<Math.Max(attack.Count,counter.Count);i++) {
                if(first && i<counter.Count) Blow(ref mass,counter,false,e.Max);
                if(i<attack.Count) Blow(ref mass,attack,true,a.Max);
                if(!first && i<counter.Count) Blow(ref mass,counter,false,e.Max);
            }
            if(!berserk || !mass.Any(p=>p.Value>1e-12 && p.Key.Attacker>0 && p.Key.Defender>0)) break;
        }
        var result=new Combat{Attacker=new Effects(),Defender=new Effects()};
        foreach(var p in mass) {
            var r=p.Key;
            Observe(result.Attacker,r.Attacker,(r.Status&1)!=0,(r.Status&4)!=0,p.Value);
            Observe(result.Defender,r.Defender,(r.Status&2)!=0,(r.Status&8)!=0,p.Value);
        }
        return result;
    }
}
