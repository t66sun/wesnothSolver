using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class Decision
{
    static string Odds(int hp,Effects outcome) {
        if(hp>160) return null;
        var result=new List<string>();
        foreach(var p in outcome.Hp) {
            int n=Floor(p.Value*10000+.5);
            if(n<=0) continue;
            if(p.Key>hp || result.Count>=12) return null;
            result.Add((hp-p.Key)+":"+n);
        }
        return string.Join("|",result);
    }
    bool AttackFrom(Piece a,Cell h) {
        return h==a.At || ((!a.Protected || (mission!=null && a!=courier) ||
            (siegeDefense && !a.Leader && Dist(h,home)<=4)) && h!=objective &&
            (!a.Guarding || Dist(h,home)<=perimeter+1) && (!hold || Dist(h,home)<=7) &&
            (!a.Leader || Dist(h,home)<=2));
    }
    void Tactics(List<Order> list) {
        foreach(var a in b.Ready) {
            if(Expired) return;
            if(a.Attacks<=0) continue;
            foreach(var h in a.Reach) {
                if(!AttackFrom(a,h)) continue;
                foreach(var n in h.Near) {
                    var e=n.Unit;
                    if(e==null || !e.Enemy) continue;
                    if(Expired || list.Count>480) return;
                    double risk=Risk(a,h,e),full=Risk(a,h);
                    int cover=a.Def(h);
                    for(int i=1;i<=a.Weapons.Count;i++) {
                        var combat=rules.Simulate(a,h,e,i);
                        if(combat==null) continue;
                        var atk=combat.Attacker;
                        var def=combat.Defender;
                        double death=atk.Death,kill=def.Death;
                        double deal=e.Hp-def.Average,loss=a.Hp-atk.Average;
                        double value=Math.Min(1.65,.54+e.Cost/(double)e.Max);
                        double price=Math.Min(1.65,.53+a.Cost/(double)a.Max);
                        double danger=Math.Max(0,risk-atk.Average*.54);
                        double counter=Math.Max(0,full-risk)*(1-kill);
                        double isolated=Math.Min(23,counter*.4+Math.Max(0,risk+counter-atk.Average*.7)*.95);
                        double score=(deal+kill*(12+e.Cost*.65))*value-(loss*.95+death*(16+.6*a.Cost))*price;
                        score=score+.10*(cover-45)-risk*.2-Math.Min(30,danger*.82)*price;
                        if(a.At.Village && !h.Village && a.At.Threat) score-=5*(1-kill);
                        if(h.Village) score=score+4+(h.Owner!=1?10:0);
                        if(e.At.Village) score=score-3+kill*7;
                        if(!e.Slow) score+=def.Slowed*8;
                        if(!e.Poison && !n.Village) score+=def.Poisoned*7;
                        if(!a.Poison && !h.Village) score-=atk.Poisoned*6;
                        if(a.Need<=8*Math.Max(e.Level,.5)) score+=kill*(14+a.Max-a.Hp);
                        if(e.Need<=a.Level) score-=45*(1-kill);
                        if(a.Leader) {
                            score=score-5-death*700-Math.Max(0,(risk+counter)*1.65+14-atk.Average)*5;
                            if(h!=a.At) score-=7;
                        }
                        if(mission!=null) score+=Engage(e,h,deal,kill,def.Slowed);
                        else if(e.Leader) score=score+deal*(siege?1.5:.42)+kill*350;
                        else if(Dist(e.At,leader.At)<=2) score=score+kill*8+deal*.18;
                        if(a.Guarding && e==intruder) score+=10;
                        if(siegeDefense && Dist(e.At,home)<=5) score=score+kill*16+Math.Min(e.Hp,deal)*.38;
                        if(a.Hp<.48*a.Max && !h.Village) score-=5;
                        if((!a.Leader || score>0) && (!a.Protected || SafeAttack(a,h,atk,e)))
                            list.Add(new Order{Actor=a,To=h,Target=e,Weapon=i,Damage=Math.Max(0,deal),
                                Score=score,Kill=kill,Isolated=isolated,Odds=Odds(e.Hp,def),
                                LossOdds=Odds(a.Hp,atk),Other=risk,Full=full});
                    }
                }
            }
        }
    }

    // Keep the campaign protection thresholds separate from search utility.
    double Tail(Piece a,Cell h) {
        if(!h.Threat || a.Hp<=0 || a.Hp>200) return 0;
        double ordinary=Math.Max(0,Math.Min(1,1-a.Def(h)*.01));
        var shots=new List<Tuple<double,int,int,double>>();
        foreach(var e in h.Threats) {
            Tuple<double,int,int,double> top=null;
            foreach(var w in e.Weapons) {
                double hit=w.Magical?.70:ordinary;
                int n=Math.Max(1,Math.Min(32,w.Count));
                int d=Math.Max(1,Floor(w.Power*a.Resist(w)/n+.5));
                double score=hit*n*d;
                if(top==null || score>top.Item4) top=Tuple.Create(hit,n,d,score);
            }
            if(top!=null) shots.Add(top);
        }
        var mass=new double[a.Hp+1];
        mass[0]=1;
        foreach(var shot in shots.OrderByDescending(s=>s.Item4).Take(6)) {
            for(int i=0;i<shot.Item2;i++) for(int j=a.Hp-1;j>=0;j--) {
                double m=mass[j];
                mass[Math.Min(a.Hp,j+shot.Item3)]+=m*shot.Item1;
                mass[j]=m*(1-shot.Item1);
            }
        }
        return mass[a.Hp];
    }
    bool Lethal(Piece a,Cell h) {
        double risk=Risk(a,h);
        return risk>0 && (risk*1.65+4>=a.Hp || Tail(a,h)>=.05);
    }
    bool SafeAttack(Piece a,Cell h,Effects atk,Piece e) {
        if(siegeDefense && !a.Leader && !a.Poison && a.Hp>=a.Max*.7 && atk.Death==0 &&
            Dist(h,home)<=4 && atk.Average>2*Risk(a,h)+10 && Tail(a,h)<.01) return true;
        if(mission!=null && a!=courier && mission.Blockers.Contains(e) && !a.Poison && a.Hp>=a.Max*.65 && atk.Death==0 &&
            atk.Average>Risk(a,h)*1.7+10 && Tail(a,h)<.015) return true;
        if(h!=a.At || a.Poison || a.Hp<a.Max*.65 || atk.Death>0 || h.Threats.Count>1) return false;
        double floor=Math.Max(a.Max*.40,Risk(a,h)*1.8+6);
        return atk.Average>floor && !atk.Hp.Any(p=>p.Value>0 && p.Key<floor);
    }
}
