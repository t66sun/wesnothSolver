using System;
using System.Collections.Generic;

// A flat Monte Carlo search over legal opening actions. The beam or duel
// planner supplies the prior. Only simulated exchanges are sampled here.
// Wesnoth's RNG and board are never touched.
static partial class Planner
{
    sealed class Option
    {
        public int Id, Hp, Max, Cost, EnemyMax, EnemyCost, Villages, Progress;
        public double Before, Other, Full, Prior;
        public bool Protected, RiskyFollowUp;
        public Attack Strike;
        public Outcome[] Damage, Loss;
        public Option Follow;
        public int Visits;
        public double Total;
    }

    // Marginal position value in gold equivalents. A wounded unit can
    // recover, while losing it costs both replacement and future actions.
    static double Material(int hp, int max, int cost)
    {
        return hp<=0 ? 0 : cost*(.42+.58*hp/Math.Max(1,max));
    }

    struct Dice
    {
        public uint State;
        public double Next()
        {
            State^=State<<13;
            State^=State>>17;
            State^=State<<5;
            return State/4294967296.0;
        }
        public int Sample(Outcome[] odds)
        {
            if(odds==null) return 0;
            double r=Next();
            foreach(var o in odds) if((r-=o.Probability)<=0) return o.Damage;
            return odds[odds.Length-1].Damage;
        }
        // The threat map supplies an expectation, not a joint combat
        // distribution. Approximate the spread with four equal trials.
        public int Reply(double risk)
        {
            if(risk<=0) return 0;
            int hits=0;
            for(int i=0;i<4;i++) if(Next()<.5) hits++;
            return (int)Math.Round(risk*.5*hits);
        }
    }

    static double Simulate(Option a, double villageValue, double caution, ref Dice dice)
    {
        int hp=a.Hp-dice.Sample(a.Loss);
        double gain=0, risk=a.Full;
        if(a.Strike!=null) {
            int enemy=a.Strike.Hp-dice.Sample(a.Damage);
            var b=a.Follow;
            if(enemy>0 && b!=null) {
                enemy-=dice.Sample(b.Damage);
                int ally=b.Hp-dice.Sample(b.Loss);
                ally-=dice.Reply(enemy<=0 ? b.Other : b.Full);
                gain-=1.5+Math.Max(0,Material(b.Hp,b.Max,b.Cost)-Material(ally,b.Max,b.Cost))*caution;
            }
            gain+=Material(a.Strike.Hp,a.EnemyMax,a.EnemyCost)-Material(enemy,a.EnemyMax,a.EnemyCost);
            if(enemy<=0) {
                risk=a.Other;
                if(a.Strike.Leader) gain+=45;
            }
        }
        // Compare the sampled reply to remaining at the current hex.
        int stayed=a.Hp-dice.Reply(a.Before);
        hp-=dice.Reply(risk);
        gain+=caution*(Material(hp,a.Max,a.Cost)-Material(stayed,a.Max,a.Cost));
        if(hp<=0 && a.Protected) gain-=120;
        if(hp>0) gain+=a.Villages*villageValue+a.Progress;
        return gain;
    }

    static int Rollout(string context, double[] scores, Attack[] attacks, int fallback)
    {
        var rows=context.Split(';');
        var state=rows[0].Split(',');
        // When behind, contest income. When ahead, preserve material.
        double balance=Math.Max(-1,Math.Min(1,int.Parse(state[0])*.01));
        double villages=Math.Min(5,int.Parse(state[1]))*(1-.3*balance);
        var options=new List<Option>();
        for(int j=1;j<rows.Length;j++) {
            if(rows[j].Length==0) continue;
            var f=rows[j].Split(',');
            int i=int.Parse(f[0]);
            var strike=attacks[i];
            var a=new Option { Id=i, Prior=scores[i], Strike=strike,
                Hp=int.Parse(f[1]),Max=int.Parse(f[2]),Cost=int.Parse(f[3]),
                EnemyMax=int.Parse(f[4]),EnemyCost=int.Parse(f[5]),
                Before=int.Parse(f[6])*.1,Other=int.Parse(f[7])*.1,Full=int.Parse(f[8])*.1,
                Villages=int.Parse(f[9]),Progress=int.Parse(f[10]),Protected=f[11]=="1" };
            if(strike!=null) {
                a.Damage=strike.Odds ?? ReadOdds(f[12],strike.Hp);
                a.Loss=ReadOdds(f[13],a.Hp);
                if(a.Damage==null || a.Loss==null) {
                    if(i==fallback) return fallback;
                    continue;
                }
                // Do not force an ally into a probable loss just because the
                // opener left a target alive. It may instead retreat or wait.
                foreach(var o in a.Loss)
                    if(o.Damage>=a.Hp && o.Probability>=.5) a.RiskyFollowUp=true;
            }
            options.Add(a);
        }
        options.Sort((l,r)=>l.Prior==r.Prior ? l.Id.CompareTo(r.Id) : r.Prior.CompareTo(l.Prior));
        if(options.Count==0 || (fallback!=0 && !options.Exists(o=>o.Id==fallback))) return fallback;
        if(options.Count>12) options.RemoveRange(12,options.Count-12);
        foreach(var a in options) {
            if(a.Strike==null) continue;
            foreach(var b in options) {
                if(b.Strike!=null && !b.Protected && !b.RiskyFollowUp && b.Prior>0 && b.Strike.Target==a.Strike.Target &&
                    b.Strike.Source!=a.Strike.Source && b.Strike.Slot!=a.Strike.Slot) {
                    a.Follow=b;
                    break;
                }
            }
        }

        // Give every root a warm start. Allocate the rest by UCB1 and
        // remove the exploration bonus when selecting the actual action.
        var dice=new Dice { State=0x9e3779b9u };
        int warm=options.Count*16;
        int budget=Math.Min(768,options.Count*80);
        for(int n=0;n<budget;n++) {
            Option pick=options[n%options.Count];
            if(n>=warm) {
                double bound=Double.NegativeInfinity, explore=5*Math.Sqrt(2*Math.Log(n));
                foreach(var a in options) {
                    double u=a.Prior+.4*a.Total/a.Visits+explore/Math.Sqrt(a.Visits);
                    if(u>bound) { bound=u; pick=a; }
                }
            }
            pick.Total+=Simulate(pick,villages,1+.2*balance,ref dice);
            pick.Visits++;
        }
        int best=0;
        double value=0;
        foreach(var a in options) {
            double score=a.Prior+.4*a.Total/a.Visits;
            if(score>value) { value=score; best=a.Id; }
        }
        return best;
    }
}
