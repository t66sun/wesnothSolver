using System;
using System.Linq;

// Moreth can open the armory before Deoran spends the starting gold.
// Fighting on the north bank until dawn keeps the arriving spearmen together.
internal sealed partial class Decision
{
    bool SouthGuardOrders(out Order order) {
        order=null;
        if(!Search || !b.Campaign || b.Side!=1 || b.Scenario!="01_Born_to_the_Banner" ||
           leader==null || leader.Id!="Deoran" || king==null || !king.Leader) return false;
        // The river fort unlocks spearmen and bowmen. The river village
        // provides two free merfolk after the fort has been visited.
        var fort=b.Hex(9010);
        var ford=b.Hex(4010);
        if(fort==null || ford==null) return false;
        var scout=b.Ours.FirstOrDefault(a=>a.Id=="Moreth");
        if(!b.Ours.Any(a=>a.Id=="Sir Gerrick")) {
            // A takeover may start with Moreth already dead. Send another
            // soldier if available so Deoran can stay on the keep.
            var runner=scout??b.Ours.Where(a=>!a.Leader).OrderBy(a=>Dist(a.At,fort)).FirstOrDefault()??leader;
            order=SouthGuardMarch(runner,fort,.3);
            if(order!=null) return true;
            if(b.Turn<=2 && fort.Unit==null && !leader.At.Threat) return true;
            return false;
        }
        if(!b.Ours.Any(a=>a.Id=="Myssh" || a.Id=="Ylla") && !b.Roster.Any(h=>h.Type=="Merman Hunter")) {
            order=SouthGuardMarch(scout,ford,.4);
            if(order!=null) return true;
        }
        if(b.Turn<=b.Last-3) order=SouthGuardHire();
        if(order==null && !rules.Pending) order=SouthGuardAdvance(king.At);
        if(order==null && !rules.Pending && leader.Moves>0 && (leader.At.Threat || !leader.At.Keep))
            order=SouthGuardMarch(leader,b.Hex(15005),4);
        return true;
    }
    Order SouthGuardHire() {
        if(!leader.At.Keep) return null;
        var tiles=Connected(leader).OrderBy(h=>Dist(h,enemyHome)).ToArray();
        bool bow=b.Ours.Count(a=>a.Type=="Spearman")>3 && !b.Ours.Any(a=>a.Type=="Bowman");
        foreach(var type in bow?new[]{"Bowman","Spearman"}:new[]{"Spearman","Bowman"}) {
            var hire=b.Roster.FirstOrDefault(h=>h.Recall<0 && h.Type==type && h.Cost<=b.Gold);
            if(hire==null) continue;
            foreach(var h in tiles) if(rules.Legal(hire,h)) return new Order{Hire=hire,To=h,Score=26};
            if(rules.Pending) return null;
        }
        return null;
    }
    Order SouthGuardMarch(Piece a,Cell goal,double danger) {
        if(a==null || a.Moves<=0 || a.Reach.Count<2 || goal==null || (a.At==goal && !a.At.Threat)) return null;
        if(a.At!=goal && goal.Unit==null && a.Reach.Contains(goal) && (!a.Leader || !goal.Threat)) return new Order{Actor=a,To=goal,Goal=goal};
        var dest=a.Reach.Where(h=>h==a.At || h.Unit==null).OrderBy(h=>Dist(h,goal)+danger*Risk(a,h)-.003*a.Def(h)).FirstOrDefault();
        return dest==null || dest==a.At?null:new Order{Actor=a,To=dest,Goal=goal};
    }
    Order SouthGuardAdvance(Cell goal) {
        Order best=null;
        double high=.2;
        bool regroup=b.Turn<=5; // The first dawn falls on turn six.
        foreach(var a in b.Ready) {
            bool hero=a.Leader || a.Id=="Sir Gerrick";
            int before=Dist(a.At,goal);
            var camp=b.Hex(a.Id=="Sir Gerrick"?14007:13008)??leader.At;
            foreach(var h in a.Reach) {
                if(a.Leader && h!=a.At) continue;
                int after=Dist(h,goal);
                if(regroup && a.At.Key%1000<=8 && h.Key%1000>8 && h.Key/1000>6) continue;
                if(regroup && h.Key%1000>10 && a.At.Key%1000<=10) continue;
                if(a.Id=="Sir Gerrick" && h.Key%1000>11 && Support(a,h)<.8 && !a.At.Threat && b.Turn<14) continue;
                double risk=Risk(a,h);
                if(a.Attacks>0) foreach(var n in h.Near) {
                    var e=n.Unit;
                    if(e==null || !e.Enemy) continue;
                    for(int i=1;i<=a.Weapons.Count;i++) {
                        if(Expired) return best;
                        var sim=rules.Simulate(a,h,e,i);
                        if(sim==null) continue;
                        double damage=e.Hp-sim.Defender.Average,kill=sim.Defender.Death;
                        double loss=a.Hp-sim.Attacker.Average;
                        double danger=risk*(1-kill)+Risk(a,h,e)*kill;
                        if(hero && (sim.Attacker.Death>0 || loss+2*danger+3>=a.Hp)) continue;
                        double score=damage*1.7+kill*30-loss*.9-27*sim.Attacker.Death;
                        score+=a.Def(h)*.12-5+(h.Village?5:0);
                        score-=(hero?1.8:.35)*danger;
                        if(e.Leader) score+=120+damage*3+kill*200;
                        if(Dist(e.At,leader.At)<=3) score+=20;
                        if(regroup && !a.At.Threat && danger+loss>.8*a.Hp && Dist(e.At,leader.At)>5) continue;
                        score+=(before-after)*2;
                        if(score>high) {
                            high=score;
                            best=new Order{Actor=a,To=h,Target=e,Weapon=i,Damage=damage,Kill=kill,Score=score};
                        }
                    }
                }
                if(h==a.At || a.Moves<=0 || a.Leader) continue;
                if(hero && risk>0 && !a.At.Threat) continue;
                double value=(before-after)*3-risk*(hero?2:.65);
                value+=(a.Def(h)-a.Def(a.At))*.12;
                if(a.Id=="Sir Gerrick") value+=3*(Support(a,h)-Support(a,a.At));
                if(h.Village && Claimable(h)) value+=4;
                if(h.Village && a.Hp<.5*a.Max) value+=11;
                if(hero && a.At.Threat) value+=3*Risk(a,a.At);
                if(regroup) {
                    value=4*(Dist(a.At,camp)-Dist(h,camp))+(a.Def(h)-a.Def(a.At))*.13-.20*risk;
                    if(a.At.Threat && a.Hp<a.Max*.45) value+=Risk(a,a.At);
                    if(a.Type.StartsWith("Merman",StringComparison.Ordinal)) value+=a.Def(h)*.22-9;
                } else if(b.Turn>=11 && !hero) value+=(before-after)*4;
                if(value>high) {high=value; best=new Order{Actor=a,To=h,Goal=goal,Score=value};}
            }
        }
        return best;
    }
}
