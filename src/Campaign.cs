using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed partial class Decision
{
    readonly List<string> wins=new List<string>();
    static bool Mentions(string line,Piece a) {
        return (!string.IsNullOrEmpty(a.Name) && line.Contains(a.Name)) || (!string.IsNullOrEmpty(a.Id) && line.Contains(a.Id));
    }
    static bool Has(string text,params string[] terms) { return terms.Any(text.Contains); }
    void Classify() {
        var losses=new List<string>();
        foreach(string line in b.Objectives.Split('\r','\n')) {
            string plain=Regex.Replace(line,"<[^>]*>","");
            if(line.Contains("#00ff00")) wins.Add(plain);
            if(line.Contains("#ff0000")) losses.Add(plain);
        }
        string defeat=string.Join("\n",losses);
        Piece commander=null;
        foreach(var a in b.Ours) {
            a.Protected=a.Leader || a.Hero || Mentions(defeat,a) || (a.Fixed && !Regex.IsMatch(a.Id,@"-\d+$"));
            if(a.Leader && (commander==null || (a.At.Keep && !commander.At.Keep))) commander=a;
        }
        leader=commander??b.Ours.FirstOrDefault(a=>a.Protected)??b.Ours.FirstOrDefault();
        if(leader==null) return;
        home=leader.At;
        king=b.Enemies.OrderByDescending(e=>e.Leader).ThenBy(e=>Dist(home,e.At)).FirstOrDefault();
        Objectives();
        siegeDefense=b.Scenario=="01_Invasion" && leader.Id=="Kai Krellis";
        ProtectKeep();
        enemyHome=king!=null?king.At:objective??enemyHome??home;
    }
    void Objectives() {
        string id=null;
        int key=0,level=0;
        bool any=false;
        Piece actor=null;
        switch(b.Scenario) {
            case "01_The_Elves_Besieged": id="Konrad"; key=1001; break;
            case "02_Flight": id="Kai Krellis"; key=1001; level=1; break;
            case "01_Slipping_Away": id="Ardonna"; key=39002; break;
            case "04_Spring_of_Reprisal": id="Malin Keshar"; key=17001; break;
            case "09a_Introductions": id="Tallin"; key=1001; break;
            case "03_Toward_Mountains_of_Haag": id="Kapou'e"; key=1005; break;
            case "04_High_Pass": id="Aiglondur"; key=30011; break;
            case "02_The_Escape_Tunnel": any=true; key=28005; break;
            default:
                foreach(var line in wins) {
                    string t=line.ToLowerInvariant();
                    if(Has(t,"survive","hold out","坚守","存活","生存")) hold=true;
                    if(!Has(t,"signpost","路标","指路牌")) continue;
                    key=b.Signpost;
                    any=Has(t,"any unit","任意单位","任一单位");
                    foreach(var a in b.Ours.Where(u=>Mentions(line,u))) {
                        if(actor!=null && actor!=a) return;
                        actor=a;
                    }
                }
                break;
        }
        var target=b.Hex(key);
        if(target==null) return;
        if(id!=null) actor=b.Ours.LastOrDefault(a=>a.Id==id && a.Level>=level);
        if(any) actor=b.Ours.OrderBy(a=>Dist(a.At,target)/(double)Math.Max(1,a.Speed)+(a.Protected?12:0)).FirstOrDefault();
        if(actor==null || actor.At==target) return;
        objective=target;
        courier=actor;
        anyCourier=any;
        actor.Protected=true;
    }
    void Finisher(Order action) {
        if(action==null) {
            if(hold && b.Last>0 && b.Turn>=b.Last) Stop="finish_turn";
            return;
        }
        if(objective!=null && action.Actor!=null && action.To==objective && (anyCourier || action.Actor==courier)) {
            Stop="finish_move"; Finish=objective; return;
        }
        var e=action.Target;
        if(e==null || action.Kill<=0) return;
        bool named=wins.Any(line=>Mentions(line,e) &&
            Has(line.ToLowerInvariant(),"defeat","kill","slay","击败","打败","击杀","杀死","消灭"));
        if(named || (objective==null && !hold && ((e.Leader && !b.Enemies.Any(x=>x!=e && x.Leader)) ||
            (b.Enemies.Count==1 && !b.Fog && !b.Shroud)))) {
            Stop="finish_attack"; Finish=e.At;
        }
    }
    void ProtectKeep() {
        if(objective!=null || !leader.Leader || !home.Keep) return;
        int distance=int.MaxValue,count=0;
        foreach(var e in b.Enemies) {
            int d=Dist(home,e.At);
            if(d<=Math.Max(16,e.Speed*2+2) && (!e.Leader || d<=8)) {
                count++;
                if(d<distance) { intruder=e; distance=d; }
            }
        }
        if(intruder==null) return;
        perimeter=Math.Max(3,Math.Min(6,distance-2));
        int number=Math.Min(siegeDefense?14:10,Math.Max(4,count+2));
        foreach(var a in b.Ours.Where(u=>!u.Protected && u.Hp>=u.Max*.52 && !u.Poison)
            .OrderBy(u=>Dist(u.At,home)+Dist(u.At,intruder.At)-u.Level*(siegeDefense?5:2))
            .ThenBy(u=>u.At.Key).Take(number)) a.Guarding=true;
    }
    bool CanHold(Piece a,Cell h) {
        if(!h.Threat || a.Poison || a.Hp<a.Max*.7 || h.Haze>0) return false;
        double total=0;
        foreach(var e in h.Threats) {
            double worst=0;
            foreach(var w in e.Weapons) {
                int n=Math.Max(1,w.Count);
                worst=Math.Max(worst,n*Math.Max(1,Math.Ceiling(w.Power*a.Resist(w)/n)));
            }
            total+=worst;
            if(total*1.35+4>=a.Hp) return false;
        }
        return true;
    }
    Order Screen() {
        var anchor=home;
        var enemy=intruder;
        if(enemy==null || !anchor.Threat) {
            var exposed=b.Ours.FirstOrDefault(a=>a.Protected && Lethal(a,a.At));
            if(exposed==null || !exposed.At.Threat) return null;
            anchor=exposed.At;
            enemy=anchor.Threats[0];
        }
        Order best=null;
        foreach(var a in b.Ready) {
            if(Expired) break;
            if(a.Protected || a.Moves<=0 || a.Hp<a.Max*.55 || Dist(a.At,anchor)<=1) continue;
            foreach(var h in a.Reach) if(Dist(h,anchor)==1) {
                double risk=Risk(a,h);
                double rating=a.Hp-risk-3*Dist(h,enemy.At)+a.Def(h)*.12;
                if(risk<a.Hp && (best==null || rating>best.Rating))
                    best=new Order{Actor=a,To=h,Goal=anchor,Rating=rating,Score=90};
            }
        }
        return best;
    }
    Order Guard(Piece a) {
        Cell destination=courier==a?objective:null,keep=null;
        if(destination==null && a.Leader && !a.At.Keep && b.Gold>=1 && b.Roster.Count>0) {
            keep=b.Keeps.Where(h=>h.Unit==null && Dist(a.At,h)<=a.Speed*2 && (!h.Threat || CanHold(a,h)))
                .OrderBy(h=>Dist(a.At,h)).FirstOrDefault();
        }
        Cell anchor=destination??keep??leader.At;
        Cell waypoint=destination!=null?via:null;
        if(waypoint==null && (destination!=null || keep!=null)) waypoint=Next(a,rules.Path(a,anchor,null));
        double current=Risk(a,a.At);
        if(siegeDefense && a.Leader && a.At.Keep && !Lethal(a,a.At)) return null;
        if(destination==null && current>0 && (a.At.Keep || Dist(a.At,home)<=2) && CanHold(a,a.At)) return null;
        bool hurt=a.Poison || a.Hp<a.Max*.68;
        Func<Cell,double,double> value=(tile,r)=>{
            int cover=0,wounded=0;
            foreach(var n in tile.Near) if(n.Unit!=null && n.Unit.Own && n.Unit!=a) {
                cover++;
                if(n.Unit.Hp<n.Unit.Max-5) wounded++;
            }
            double v=-3*Math.Max(0,Dist(tile,anchor)-1)+Math.Min(3,cover)*1.5;
            if(waypoint!=null) v-=Dist(tile,waypoint)*9;
            if(tile==keep || tile==destination) v+=45;
            if(hurt && tile.Village) v+=18;
            if(tile.Castle && !a.Leader && b.Gold>=8) v-=5;
            if(!a.Leader) v+=Math.Min(2,wounded)*2;
            return v+a.Def(tile)*.055-r*4;
        };
        Order best=null;
        double baseline=value(a.At,current);
        foreach(var h in a.Reach) {
            if(Expired) break;
            if(h==a.At) continue;
            double risk=Risk(a,h);
            bool safe=h==keep && CanHold(a,h) && !Lethal(a,h);
            if((risk==0 || safe || (risk<current && !Lethal(a,h))) &&
                (!a.Leader || current>0 || keep!=null || destination!=null)) {
                double gain=value(h,risk)-baseline;
                if(current>0 && risk==0) gain+=100;
                if(gain>.8 && (best==null || gain>best.Rating))
                    best=new Order{Actor=a,To=h,Score=current>0?95:(destination!=null?(vanguard!=null?55:19):5),
                        Rating=gain,Goal=anchor};
            }
        }
        return best;
    }
}
