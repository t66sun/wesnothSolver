using System;
using System.Linq;

// The Siege of Elensefar starts with the enemy controlling most villages.
// Raid both flanks while a separate line holds the south end of the bridge.
// Only use this policy for the original, unshrouded campaign map.
internal sealed partial class Decision
{
    bool Captain(Piece a) { return a.Type=="Elvish Marshal" || a.Type=="Elvish Captain"; }
    bool Raider(Piece a) { return a.Speed>=8 && a.Type.StartsWith("Elvish",StringComparison.Ordinal); }
    // Veterans close to promotion can gain a full heal in combat. White
    // mages are particularly valuable against the second, undead wave.
    int SiegeValue(Hire h) {
        int n=b.Ours.Count(a=>a.Type==h.Type);
        if(Marine(h.Type)) return -1;
        if(h.Recall>=0) {
            if(h.Level>=2) return 60+h.Level*10;
            if(h.Type=="Mage" && h.Xp>15) return 35+h.Xp;
            if(h.MaxXp-h.Xp<=18 && h.Xp>10) return 40+h.Xp;
            return -1;
        }
        if(h.Type=="Elvish Archer") return 11;
        if(h.Type=="Elvish Scout") return b.Turn<=12 && b.Ours.Count(a=>Raider(a))<3?65:-1;
        if(h.Type=="Mage") return b.Turn>=6?40:n<6?31:21;
        if(h.Type=="Elvish Shaman") return b.Ours.Count(a=>a.Heals)<3?43:5;
        if(h.Type=="Elvish Fighter") return n<4?36:27;
        return -1;
    }
    Order SiegeHire() {
        if(leader.At!=home || b.Gold<12 || !home.Keep || b.Turn>23) return null;
        var cells=Connected(leader).OrderBy(h=>Dist(h,b.Hex(6036))).ThenBy(h=>h.Key).ToArray();
        if(cells.Length==0) return null;
        foreach(var h in b.Roster.Where(x=>(x.Recall>=0?x.Recall:x.Cost)<=b.Gold)
            .OrderByDescending(SiegeValue).ThenBy(x=>x.Id??x.Type,StringComparer.Ordinal)) {
            if(SiegeValue(h)<=0) break;
            foreach(var tile in cells) if(rules.Legal(h,tile)) return new Order{Hire=h,To=tile,Score=26};
            if(rules.Pending) return null;
        }
        return null;
    }
    // Form two ranks. Keep healers near the line and put mages behind it.
    bool entrench;
    Cell camp;
    double Line(Piece a,Cell h) {
        bool ranged=a.Type=="Mage" || a.Type=="White Mage";
        bool officer=Captain(a) || a.Heals;
        Cell mark=b.Hex(a.Leader?16043:officer?16036:ranged?16037:16035);
        double value=-6*Dist(mark,h);
        int def=a.Def(h);
        value+=(def-40)*(officer?.4:.62);
        if(h.Village) value+=6;
        if(a.Leader) value=-12*Dist(mark,h);
        if(h.Key/1000>19 || h.Key%1000<35 || h.Key%1000>38) value-=8;
        if(officer) value+=3*h.Near.Count(n=>n.Unit!=null && n.Unit.Own && n.Unit!=a);
        if(h.Castle && def>=60) value+=4;
        if(a.Hp<.6*a.Max || a.Poison) {
            if(h.Village || h.Near.Any(n=>n.Unit!=null && n.Unit.Own && n.Unit.Heals && n.Unit!=a)) value+=14;
            if(h.Threat) value-=15;
        }
        return value;
    }
    // Use the native outcomes. Slowing a healthy warrior protects several
    // adjacent units. Let mages finish weakened targets for experience.
    Order SiegeStrike() {
        double high=0;
        Order best=null;
        foreach(var a in b.Ready) {
            if(a.Attacks<=0 || a.Leader || Raider(a) && b.Turn<=19) continue;
            foreach(var h in a.Reach) {
                if(b.Turn<=13 && !Raider(a) && h.Key%1000<35 && a.At.Key%1000>=35) continue;
                foreach(var n in h.Near) {
                    var e=n.Unit;
                    if(e==null || !e.Enemy) continue;
                    if(Expired) return best;
                    double risk=Risk(a,h,e);
                    for(int i=1;i<=a.Weapons.Count;i++) {
                        var c=rules.Simulate(a,h,e,i);
                        if(c==null) continue;
                        var x=c.Attacker;
                        var y=c.Defender;
                        double kill=y.Death,loss=a.Hp-x.Average,damage=e.Hp-y.Average;
                        double incoming=risk+Math.Max(0,Risk(a,h)-risk)*(1-kill);
                        double score=damage*1.6+kill*(25+e.Cost*.4)-loss*1.34-x.Death*(30+a.Cost*.5);
                        if(e.Leader) score+=damage*3+kill*200;
                        if(!e.Slow) score+=y.Slowed*(e.Leader?55:e.Hp>30?44:18);
                        if(a.Need<=8*Math.Max(.5,e.Level)) score+=kill*(28+a.Max-a.Hp);
                        if(e.Need<=a.Level) score-=40*(1-kill);
                        if(a.Need<=16 && a.Level==1) score+=kill*14;
                        if(a.Type=="Mage") score+=kill*(22+a.Xp*.5)-Math.Max(0,incoming+loss-a.Hp*.6);
                        if(a.Type=="White Mage") score+=e.Type.Contains("Skeleton")?21:-2;
                        score+=damage*.65+Math.Min(10,(e.Max-e.Hp)*.6);
                        score+=Math.Min(12,2*h.Near.Count(p=>p.Unit!=null && p.Unit.Own && p.Unit!=a));
                        if(entrench && Dist(camp,a.At)<6) {
                            score+=Math.Min(10,Math.Max(-6,(Line(a,h)-Line(a,a.At))*.45));
                            if(a.Def(h)<55 && h.Threat) score-=5;
                            if(a.At==h) score+=6;
                        }
                        score-=.25*incoming+Math.Max(0,incoming-.62*x.Average)*(a.Level>1?1.25:.65);
                        if(Captain(a) && h!=a.At) score-=26;
                        if(!a.Leader && (Captain(a) || a.Level>=2)) score-=Math.Max(0,incoming-.3*x.Average)*1.4;
                        if(a.Hp<.4*a.Max && kill<.6) score-=12;
                        if(score>high) {
                            high=score;
                            best=new Order{Actor=a,To=h,Target=e,Weapon=i,Damage=damage,Kill=kill,Score=score};
                        }
                    }
                }
            }
        }
        return best;
    }
    Order SiegeMove() {
        double high=1;
        Order best=null;
        foreach(var a in b.Ready) {
            if(a.Moves<=0 || a.Reach.Count<=1) continue;
            if(a.Leader && (b.Turn<=3 || Risk(a,a.At)<.72*a.Hp)) continue;
            bool guard=(entrench || a.Leader) && !Raider(a);
            Cell goal=guard?camp:rally;
            if(Raider(a) && b.Turn<=19) {
                goal=b.Villages.Where(h=>h.Unit==null && Claimable(h) && !h.Threat && !session.Reserved.Contains(h.Key)).OrderBy(h=>Dist(h,a.At)+(h.Key%1000<a.At.Key%1000?-3:2)).FirstOrDefault()??rally;
            }
            var cost=RouteCosts(a,goal);
            int initial;
            if(!cost.TryGetValue(a.At,out initial)) continue;
            double here=Risk(a,a.At);
            foreach(var h in a.Reach) {
                int after;
                if(h==a.At || !cost.TryGetValue(h,out after)) continue;
                double danger=Risk(a,h);
                double score=guard?Line(a,h)-Line(a,a.At):5*(initial-after)+.2*(a.Def(h)-a.Def(a.At));
                if(guard && Dist(a.At,camp)>4) score+=3*(initial-after);
                score+=Math.Min(30,here)-danger;
                if(a.Leader) score+=here*10-danger*10;
                if(h.Village && Claimable(h)) score+=Raider(a)?55:b.Turn<=4?42:11;
                if(a.Type=="Mage" && danger>12) score-=12;
                if(b.Turn<5 && !a.Leader && h.Village && Claimable(h)) score+=30;
                if(guard && h.Key%1000<35 && a.At.Key%1000>=35) score-=65;
                if(b.Turn<=6 && (a.Type=="Mage" || a.Heals) && h.Key%1000<37) score-=25;
                if(Raider(a) && b.Turn<=19) {
                    score=5*(initial-after)+(h.Village&&Claimable(h)?43:0)-danger*2+here;
                    score+=(a.At.Key%1000-h.Key%1000)*1.5;
                    if(danger>0) score-=20;
                }
                if(guard && !a.Leader && b.Turn<=3) { if(h.Castle) score-=60; if(a.At.Castle) score+=42; }
                if(score>high) {
                    high=score;
                    best=new Order{Actor=a,To=h,Goal=goal,Score=score};
                }
            }
        }
        return best;
    }
    // After the second night the advance needs enough turns to retake
    // the central keep and reach the cave at the north edge of the map.
    Order Elensefar() {
        camp=b.Hex(16036);
        entrench=b.Turn<=13;
        var hire=SiegeHire();
        if(hire!=null || rules.Pending) return hire;
        var hit=SiegeStrike();
        if(hit!=null || rules.Pending) return hit;
        return SiegeMove();
    }
}
