using System;
using System.Collections.Generic;

static partial class Planner
{
    // Probability mass indexed by damage already taken. The last cell is
    // absorbing, so a unit can die only once, even in a long sequence.
    static double[] Fresh(int hp)
    {
        var mass=new double[hp+1];
        mass[0]=1;
        return mass;
    }

    static double[] Convolve(double[] before, Outcome[] odds, double chance)
    {
        if(odds==null || chance<=0) return before;
        int hp=before.Length-1;
        var after=new double[hp+1];
        after[hp]=before[hp];
        for(int i=0;i<hp;i++) {
            double p=before[i];
            if(p<=0) continue;
            after[i]+=p*(1-chance);
            foreach(var x in odds)
                after[Math.Min(hp,i+x.Damage)]+=p*chance*x.Probability;
        }
        return after;
    }

    static double Mean(double[] mass)
    {
        double damage=0;
        for(int i=1;i<mass.Length;i++) damage+=mass[i]*i;
        return damage;
    }

    sealed class Threat
    {
        public int Source;
        public int[] Cells;
        public Outcome[] Odds;

        public static Threat Parse(string[] f,int start)
        {
            int damage=int.Parse(f[start+2]), count=int.Parse(f[start+3]);
            double hit=int.Parse(f[start+4])*.01;
            if(count<1 || count>64 || damage<0 || hit<0 || hit>1)
                throw new FormatException("Invalid reply weapon");
            var mass=Fresh(count);
            var strike=new[]{new Outcome{Damage=0,Probability=1-hit},new Outcome{Damage=1,Probability=hit}};
            for(int i=0;i<count;i++) mass=Convolve(mass,strike,1);
            var odds=new List<Outcome>();
            for(int i=0;i<mass.Length;i++) if(mass[i]>0)
                odds.Add(new Outcome{Damage=i*damage,Probability=mass[i]});
            return new Threat{Source=int.Parse(f[start]),Cells=Array.ConvertAll(f[start+1].Split('|'),int.Parse),Odds=odds.ToArray()};
        }
    }

    sealed class Counter
    {
        public Counter Prev;
        public Threat Weapon;
        public int Cell;
        public double[] Damage;
        public double Value;
    }

    // Keep the strongest reply for each occupied ring mask. Process all
    // variants of a single enemy against the SAME previous frontier.
    static Counter Focus(double[] start,List<Threat> weapons,Func<int,bool> occupied,
                         Func<int,double> alive,double price,Func<bool> expired)
    {
        int hp=start.Length-1;
        var first=new Counter {Damage=start};
        if(weapons==null || weapons.Count==0) return first;
        var bits=new Dictionary<int,int>();
        var byEnemy=new Dictionary<int,List<Threat>>();
        foreach(var w in weapons) {
            List<Threat> variants;
            if(!byEnemy.TryGetValue(w.Source,out variants)) byEnemy.Add(w.Source,variants=new List<Threat>());
            variants.Add(w);
            foreach(int k in w.Cells) if(!bits.ContainsKey(k)) bits.Add(k,1<<bits.Count);
        }
        if(bits.Count>6) throw new FormatException("Invalid ring");
        var dp=new Counter[1<<bits.Count];
        var best=dp[0]=first;
        double baseline=Mean(start);
        foreach(var enemy in byEnemy) {
            if(expired()) break;
            double available=alive(enemy.Key);
            if(available<=0) continue;
            for(int mask=dp.Length-1;mask>=0;mask--) {
                var from=dp[mask];
                if(from==null || from.Damage[hp]>=.999999) continue;
                foreach(var w in enemy.Value) {
                    double[] after=null;
                    double score=0;
                    foreach(int k in w.Cells) {
                        int bit=bits[k];
                        if((mask&bit)!=0 || (k!=w.Source && occupied(k))) continue;
                        if(after==null) {
                            after=Convolve(from.Damage,w.Odds,available);
                            score=Mean(after)-baseline+price*(after[hp]-start[hp]);
                        }
                        int next=mask|bit;
                        if(dp[next]!=null && score<=dp[next].Value) continue;
                        var result=new Counter {Damage=after,Value=score,Weapon=w,Cell=k,Prev=from};
                        dp[next]=result;
                        if(score>best.Value) best=result;
                    }
                }
            }
        }
        return best;
    }

    // Also used by offline tactical regression cases.
    public static double FocusChance(int hp,string attacks)
    {
        var weapons=new List<Threat>();
        foreach(var row in attacks.Split(';')) if(row.Length>0) weapons.Add(Threat.Parse(row.Split(','),0));
        return Focus(Fresh(hp),weapons,k=>false,k=>1,10000,()=>false).Damage[hp];
    }
}
