using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class Decision
{
    sealed class Goal
    {
        internal Cell Hex;
        internal double Value,Estimate;
    }
    static Cell Next(Piece a,Route path) {
        if(path==null || path.Cost>=10000) return null;
        int left=a.Moves;
        Cell step=a.At;
        foreach(var h in path.Steps) {
            left-=a.Step(h)*(a.Slow?2:1);
            if(left<0) break;
            step=h;
        }
        return step;
    }
    bool Claimable(Cell h) { return h.Owner!=1 && (!b.Campaign || h.Owner<=0); }
    Cell Destination(Piece a,out Cell waypoint) {
        if(a.Leader) return waypoint=a.At!=home?home:null;
        bool damaged=a.Poison || a.Hp<.52*a.Max;
        var goals=new List<Goal>();
        Action<Cell,double> offer=(h,v)=>goals.Add(new Goal{Hex=h,Value=v,Estimate=v-1.45*Dist(a.At,h)});
        if(objective!=null && !damaged) offer(vanguard??objective,65+Dist(a.At,objective)*1.45);
        if(a.Guarding) offer(intruder.At,85+1.45*Dist(a.At,intruder.At));
        if(hold && !damaged) offer(home,24);
        bool scout=a.Speed>=7 || a.Level==0,behind=Dist(a.At,home)<Dist(a.At,enemyHome);
        foreach(var h in b.Villages) {
            if(damaged && (h.Unit==null || h.Unit==a) && (h.Owner==1 || !h.Threat)) offer(h,65-(h.Threat?17:0));
            else if(Claimable(h) && !session.Reserved.Contains(h.Key) && h.Unit==null && (!hold || Dist(h,home)<=6)) {
                double v=19+(h.Owner!=0?8:0)+(scout?12:0);
                if(b.Turn<5 || (behind && Dist(h,home)<Dist(h,enemyHome))) v+=10;
                if(h.Threat) v-=4;
                offer(h,v);
            }
        }
        foreach(var e in b.Enemies) {
            double v=14+(1-e.Hp/(double)e.Max)*7;
            if(e.Leader) v+=siege?25:4;
            if(Dist(e.At,home)<=6) v+=11;
            if(!scout) foreach(var u in b.Ours) if(u!=a && !u.Leader && Dist(u.At,e.At)<=u.Speed) v+=1.45;
            if(e.At.Village) v+=3;
            if(!e.Leader && e.Level==0) v-=6;
            if(!hold || Dist(e.At,home)<=8) offer(e.At,v);
        }
        Cell best=null;
        waypoint=enemyHome;
        double bestScore=double.NegativeInfinity;
        foreach(var goal in goals.OrderByDescending(g=>g.Estimate).Take(6)) {
            if(Expired || goal.Estimate<bestScore-3) break;
            if(goal.Hex==a.At) return waypoint=a.At;
            var path=rules.Path(a,goal.Hex,null);
            if(path==null || path.Cost>=10000) continue;
            double score=goal.Value-1.45*path.Cost;
            if(score>bestScore) {
                best=goal.Hex; bestScore=score;
                waypoint=Next(a,path);
            }
        }
        return best??enemyHome;
    }
    static bool Healer(Piece a) { return a.Type=="Elvish Shaman" || a.Type=="Saurian Augur"; }
    static double Support(Piece a,Cell h) {
        double v=0;
        foreach(var n in h.Near) {
            var u=n.Unit;
            if(u==null || !u.Own || u==a) continue;
            v+=.85;
            if(u.Hp<u.Max-4 && Healer(a)) v+=2.4;
            if(a.Hp<a.Max-4 && Healer(u)) v+=2.4;
        }
        return v;
    }
    double Exposure(Piece a,Cell h) {
        double r=Risk(a,h);
        if(a.Leader) return r*2+Math.Max(0,r*1.6+14-a.Hp)*5;
        double factor=(a.Hp<.55*a.Max || a.Poison)?1.5:(siege?.60:1);
        return factor*(r*.36+Math.Max(0,r-a.Hp*.65)*1.1);
    }

    Order Movement(List<Order> moves) {
        Order top=null;
        foreach(var a in b.Ready) {
            if(Expired) break;
            if(a.Moves<=0) continue;
            if(a.Protected) {
                var guard=mission==null || a!=courier?Guard(a):null;
                if(guard!=null && mission!=null) moves.Add(guard);
                if(guard!=null && (top==null || guard.Score>top.Score)) top=guard;
                continue;
            }
            Cell waypoint;
            var goal=Destination(a,out waypoint);
            double exposed=Exposure(a,a.At);
            int healing=a.Poison?20:Math.Min(9,a.Max-a.Hp);
            int anchored=a.At.Village?1+healing+(a.At.Threat?12:0):0;
            int baseline=a.Def(a.At);
            Order best=null,runner=null;
            foreach(var h in a.Reach) {
                if(h==a.At || h==objective || (hold && Dist(h,home)>7 && Dist(h,home)>=Dist(a.At,home))) continue;
                bool claim=h.Village && Claimable(h);
                double risk=Exposure(a,h),rating,priority;
                if(a.Leader) {
                    double danger=Risk(a,a.At);
                    if(danger>0 && (danger*1.47+4>=a.Hp || a.Hp<=.32*a.Max)) {
                        rating=exposed-risk-2*Dist(h,home)+(h.Village?13:0);
                        priority=24;
                    } else if(a.At!=home) {
                        bool safe=Risk(a,h)*1.6+5<a.Hp;
                        rating=5*(Dist(a.At,home)-Dist(h,home))+(h==home && safe?80:0)-risk;
                        priority=h==home?75:10;
                    } else if(claim && Dist(h,home)<=a.Speed-1 && b.Turn<=2 && risk==0 && b.Gold<12) {
                        rating=10; priority=9;
                    } else continue;
                } else if(goal!=null) {
                    int progress=Dist(a.At,goal)-Dist(h,goal),step=Dist(a.At,waypoint)-Dist(h,waypoint);
                    rating=.85*progress+1.6*step+(a.Def(h)-baseline)*.085;
                    rating=rating+Math.Min(24,exposed)-risk-anchored;
                    if(h.Threat || Dist(h,goal)<7) rating+=Support(a,h)*1.45;
                    if(h.Village) {
                        // Match Lua's left-to-right sums before flooring the
                        // rating to hundredths in the turn search input.
                        rating=rating+healing*1.6+4;
                        if(claim) rating+=h.Owner==0?22:30;
                    }
                    if(a.Guarding) {
                        int d=Dist(h,home),from=Dist(a.At,home);
                        rating+=4*(Math.Max(0,from-perimeter)-Math.Max(0,d-perimeter));
                        if(d<=perimeter && Dist(h,intruder.At)<Dist(home,intruder.At)) rating=rating+6+Support(a,h);
                        if(d>perimeter && d>=from) rating=-100;
                        if(from==1 && d>1 && home.Threat) rating=-100;
                        if(claim && d>perimeter) rating-=32;
                    }
                    if(vanguard!=null && a.Hp>.52*a.Max) {
                        int outside=Math.Max(0,Dist(h,courier.At)-5);
                        rating=rating+step*2.5-outside*2;
                        if(claim) rating-=20;
                    }
                    if(objective!=null && a.At==objective) rating+=40;
                    if(mission!=null) rating+=MissionSupport(a,h);
                    if(h.Castle && Dist(h,home)<=2) rating-=2;
                    if(a.At.Castle && Dist(a.At,home)<=2) rating+=2;
                    priority=Math.Min(4,rating*.24);
                    if(claim) priority=11+rating*.16-Dist(a.At,h)*.28;
                    else if(h.Village && healing>=7) priority=8+Math.Min(7,exposed*.4);
                    else if(exposed>10) priority=6+Math.Min(6,exposed*.1);
                } else continue;
                if(rating>.05 && (runner==null || rating>runner.Rating)) {
                    var move=new Order{Actor=a,To=h,Score=priority,Rating=rating,Goal=goal};
                    if(best==null || rating>best.Rating) { runner=best; best=move; }
                    else runner=move;
                }
            }
            if(best==null) continue;
            moves.Add(best);
            if(Search && runner!=null && (a.Leader || runner.Rating>=best.Rating-4)) moves.Add(runner);
            if(top==null || best.Score>top.Score) top=best;
        }
        return top;
    }
}
