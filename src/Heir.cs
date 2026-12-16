using System;
using System.Collections.Generic;
using System.Linq;

// Campaign goals for the original Heir to the Throne. All tactical inputs
// come from the same side-visible observation and native rules as Classic.
internal sealed partial class Decision
{
    enum Chapter { Besieged, Blackwater, Alduin, Pearls, Peninsula, Damned, Elensefar, Crossroads }
    static readonly int[] Cages={5038,7035,11033,OffshoreCage,NorthwestCage};
    const int NorthwestCage=3010, OffshoreCage=19023, School=21010, PeninsulaExit=5001;
    Chapter chapter;
    int remaining;
    Cell fort, rally;
    Piece target;
    bool IsRequired(Piece a) {
        return a.Leader || a.Id=="Konrad" || a.Id=="Delfador" || a.Id=="Kalenz";
    }
    bool HeirOrders(out Order order) {
        order=null;
        if(!b.Campaign || !Search || b.Side!=1 || leader==null || leader.Id!="Konrad") return false;
        switch(b.Scenario) {
            case "01_The_Elves_Besieged": chapter=Chapter.Besieged; break;
            case "02_Blackwater_Port": chapter=Chapter.Blackwater; break;
            case "03_The_Isle_of_Alduin": chapter=Chapter.Alduin; break;
            case "04_The_Bay_of_Pearls": chapter=Chapter.Pearls; break;
            case "05a_Muff_Malals_Peninsula": chapter=Chapter.Peninsula; break;
            case "05b_Isle_of_the_Damned": chapter=Chapter.Damned; break;
            case "06_The_Siege_of_Elensefar": chapter=Chapter.Elensefar; break;
            case "07_Crossroads": chapter=Chapter.Crossroads; break;
            default: return false;
        }
        if(chapter==Chapter.Elensefar && (b.Fog || b.Shroud || b.Hex(16036)==null || b.Hex(6036)==null))
            return false;
        remaining=b.Last>0?Math.Max(0,b.Last-b.Turn):75;
        fort=b.Hex(session.Home)??home;
        target=b.Enemies.Where(e=>e.Leader).OrderBy(e=>LeaderPriority(e)).ThenBy(e=>e.At.Key).FirstOrDefault();
        rally=target!=null?target.At:king!=null?king.At:fort;
        if(chapter==Chapter.Blackwater || chapter==Chapter.Damned) { rally=fort; hold=true; }
        if(chapter==Chapter.Besieged) rally=b.Hex(1001)??fort;
        if(chapter==Chapter.Peninsula) {
            objective=b.Hex(PeninsulaExit);
            if(objective==null) return false;
            courier=leader;
        }
        if(chapter==Chapter.Pearls) {
            // A takeover can start after the freed prisoners have left their villages.
            foreach(var unit in b.Ours) {
                switch(unit.Id) {
                    case "Gwimli": case "Jarla": case "Gwarloa": session.Landmarks.Add(5038); break;
                    case "Kaba": case "Kwaboo": session.Landmarks.Add(7035); break;
                    case "Mabooa": case "Earooa": case "Nethuns": case "Gwoama": session.Landmarks.Add(11033); break;
                    case "Gwaba": case "Nepba": case "Triram": case "Mriram": session.Landmarks.Add(OffshoreCage); break;
                    case "Heldaga": case "Apalala": case "Oceania": case "Elcmar": case "Aigaion": case "Tini":
                        session.Landmarks.Add(NorthwestCage); break;
                }
            }
            foreach(int p in Cages) {
                var h=b.Hex(p);
                if(h!=null && h.Unit!=null && h.Unit.Own) session.Landmarks.Add(p);
            }
        }
        // Keep the existing escape planner for the march out of the forest.
        // Only the opening roster and the fights blocking the west bank change.
        if(chapter==Chapter.Besieged) {
            if(courier!=null && courier.Moves>0 && objective!=null && courier.Reach.Contains(objective)) {
                order=new Order{Actor=courier,To=objective,Goal=objective};
                return true;
            }
            if(b.Turn==1) order=Muster();
            else if(b.Turn>=4 && leader.At.Key/1000<=6) order=Strike();
            if(order==null && !rules.Pending && remaining<=4 && courier!=null &&
                courier.Moves>0 && objective!=null) order=EscapeDeadline();
            return order!=null || rules.Pending;
        }
        order=chapter==Chapter.Elensefar?Elensefar():LeadExpedition();
        return true;
    }
    // A retreat that leaves more movement cost than the remaining turns
    // cannot win. Prefer an attainable route with low counterattack risk.
    Order EscapeDeadline() {
        var cost=RouteCosts(courier,objective);
        int here;
        if(!cost.TryGetValue(courier.At,out here)) return null;
        int future=remaining*courier.Speed;
        if(here<=future) return null;
        var tile=courier.Reach.Where(h=>cost.ContainsKey(h) && cost[h]<=future && Tail(courier,h)<.15)
            .OrderBy(h=>cost[h]+Risk(courier,h)*.35).ThenBy(h=>h.Key).FirstOrDefault();
        return tile==null?null:new Order{Actor=courier,To=tile,Goal=objective};
    }
    int LeaderPriority(Piece e) {
        if(chapter==Chapter.Crossroads && e.Id=="Kojun Herolm") return -1000;
        if(chapter==Chapter.Pearls && e.Id=="Managa'Gwin") return -100;
        return Dist(fort,e.At);
    }

    // Reverse movement fields share the cost of crossing the map between
    // similar units. Charging the destination also handles mixed terrain.
    readonly Dictionary<string,Dictionary<Cell,int>> fields=new Dictionary<string,Dictionary<Cell,int>>();
    Dictionary<Cell,int> RouteCosts(Piece a,Cell goal) {
        string key=goal.Key+":"+a.Type+":"+a.Speed;
        Dictionary<Cell,int> cost;
        if(fields.TryGetValue(key,out cost)) return cost;
        cost=new Dictionary<Cell,int>{{goal,0}};
        var pending=new HashSet<Cell>();
        var queue=new Queue<Cell>();
        queue.Enqueue(goal);
        while(queue.Count>0) {
            var h=queue.Dequeue();
            pending.Remove(h);
            int step=a.Step(h);
            if(step>a.Speed && h!=goal) continue;
            int next=cost[h]+Math.Max(1,Math.Min(a.Speed,step));
            foreach(var n in h.Near) {
                int old;
                if(cost.TryGetValue(n,out old) && old<=next) continue;
                cost[n]=next;
                if(pending.Add(n)) queue.Enqueue(n);
            }
        }
        return fields[key]=cost;
    }
    bool Marine(string type) {
        return type.StartsWith("Merman ",StringComparison.Ordinal) || type.StartsWith("Mermaid ",StringComparison.Ordinal);
    }
    double MusterValue(Hire h) {
        double value;
        int same=b.Ours.Count(a=>a.Type==h.Type);
        if(chapter==Chapter.Besieged) {
            if(h.Type=="Elvish Scout" && same<2) return 40;
            if(h.Type=="Elvish Archer" && same<1) return 25;
            if(h.Type=="Elvish Shaman" && same<1) return 18;
            if(h.Type=="Elvish Fighter") return 15;
            return 0;
        }
        if(chapter==Chapter.Peninsula) {
            if(h.Type=="Mermaid Initiate" && h.Recall<0) return 10;
            if(h.Type=="Mermaid Priestess" || h.Type=="Mermaid Enchantress") return 20;
            return -1;
        }
        if(Marine(h.Type) && chapter!=Chapter.Pearls && chapter!=Chapter.Damned) return -1;
        if(chapter==Chapter.Pearls && h.Type=="Elvish Scout" && same==0) return 49;
        if(chapter==Chapter.Pearls && h.Recall<0 && h.Type=="Elvish Fighter" && same<3) return 10;
        if(chapter==Chapter.Crossroads && h.Recall<0) {
            if(h.Type=="Elvish Fighter") return 10;
            if(h.Type=="Elvish Archer") return same<2?14:2;
            if(h.Type=="Mage") return same<4?13:1;
            if(h.Type=="Elvish Scout") return same<2 && b.Turn<=3?16:1;
            return 1;
        }
        if(h.Recall>=0) {
            double xp=Math.Min(1,h.Xp/(double)Math.Max(1,h.MaxXp));
            value=h.Level>=2?23+(h.Level-2)*8+h.Hp*.08:1+xp*15;
            if(h.Level==1 && h.Cost>=20) value+=7;
            if(h.Id=="Haldiel" || h.Id=="Elrian") value+=7;
            if(h.Id=="Seimus") value+=15;
            return value;
        }
        switch(h.Type) {
            case "Elvish Fighter": value=10;break;
            case "Elvish Archer": value=7;break;
            case "Elvish Shaman": value=8;break;
            case "Elvish Scout": value=chapter==Chapter.Alduin && b.Turn<=3 && same<4?18:2;break;
            case "Horseman": value=chapter==Chapter.Alduin?7:5;break;
            case "Mage": value=chapter==Chapter.Alduin?16:11;break;
            case "Merman Fighter": value=chapter==Chapter.Pearls?13:-1;break;
            default: value=2;break;
        }
        return value/(1+same*(h.Type=="Elvish Fighter"?.21:h.Type=="Elvish Shaman"?1.8:.58));
    }
    Order Muster() {
        if(chapter==Chapter.Peninsula && b.Turn>=3) return null;
        if(chapter==Chapter.Blackwater && (remaining>2 || !home.Threat || b.Ours.Count>=5)) return null;
        if(chapter==Chapter.Alduin && b.Turn>=9 && b.Ours.Count>Math.Max(15,b.Enemies.Count*2+1)) return null;
        if(chapter==Chapter.Pearls && b.Ours.Count(u=>!Marine(u.Type))>=13 && !home.Threat) return null;
        if(chapter==Chapter.Damned && b.Ours.Count>=7) return null;
        if(leader.At!=home || !home.Keep || b.Gold<8 || remaining==0) return null;
        // Do not buy troops that cannot reach the front before the deadline.
        if(!home.Threat && (remaining<2+Dist(home,rally)/6 || b.Ours.Count>=22)) return null;
        var cells=Connected(leader).OrderBy(h=>Dist(h,rally)).ThenBy(h=>h.Key).ToArray();
        if(cells.Length==0) return null;
        foreach(var h in b.Roster.Where(x=>(x.Recall>=0?x.Recall:x.Cost)<=b.Gold)
            .OrderByDescending(MusterValue).ThenBy(x=>x.Id??x.Type,StringComparer.Ordinal)) {
            if(MusterValue(h)<=0) break;
            foreach(var tile in cells) if(rules.Legal(h,tile)) return new Order{Hire=h,To=tile,Score=26};
            if(rules.Pending) return null;
        }
        return null;
    }
    Order Strike() {
        Order best=null;
        double high=0;
        foreach(var a in b.Ready) {
            if(a.Attacks<=0) continue;
            bool critical=IsRequired(a);
            foreach(var h in a.Reach) {
                if(a.Leader && h!=a.At) continue;
                if(chapter==Chapter.Pearls && NorthwestRescue(a)) continue;
                if(chapter==Chapter.Pearls && CoastGuard(a) && h.Key/1000>3 && h!=a.At) continue;
                if(chapter==Chapter.Pearls && Marine(a.Type) && h!=a.At && h.Key%1000>a.At.Key%1000+2) continue;
                if(chapter==Chapter.Blackwater && !home.Threat && h.Threat) continue;
                if(chapter==Chapter.Peninsula && (!Marine(a.Type) || Dist(h,rally)>3)) continue;
                if(chapter==Chapter.Crossroads && b.Turn<=8 && Dist(h,home)>6) continue;
                foreach(var n in h.Near) {
                    var e=n.Unit;
                    if(e==null || !e.Enemy) continue;
                    if(chapter==Chapter.Besieged && (e.At.Key/1000>4 || e.At.Key%1000>leader.At.Key%1000 || a.Leader)) continue;
                    if(Expired) return best;
                    double risk=Risk(a,h,e);
                    if(critical && risk>.25*a.Hp) continue;
                    for(int i=1;i<=a.Weapons.Count;i++) {
                        var c=rules.Simulate(a,h,e,i);
                        if(c==null) continue;
                        var x=c.Attacker;
                        var y=c.Defender;
                        double kill=y.Death,loss=a.Hp-x.Average,damage=e.Hp-y.Average;
                        double incoming=risk+Math.Max(0,Risk(a,h)-risk)*(1-kill);
                        if(critical && (x.Death>0 || incoming*2+loss*1.8+5>=a.Hp)) continue;
                        double score=damage*1.35+kill*(18+e.Cost*.6)-loss*.9-x.Death*(28+a.Cost*.6);
                        score+=a.Def(h)*.10-4+(h.Village?6:0)-.15*incoming-Math.Max(0,incoming-x.Average*.66)*.58;
                        if(!e.Leader) {
                            score-=Math.Max(0,incoming-.52*x.Average)*((chapter==Chapter.Damned || chapter==Chapter.Crossroads)?.25:1.3);
                            if(a.Hp<.5*a.Max && kill<.65) score-=10;
                        }
                        if((chapter==Chapter.Damned || chapter==Chapter.Crossroads) && !critical) {
                            score+=damage*.9+kill*10-(e.Hp*.12)+.2*(a.Def(h)-40);
                            if(a.Need<=16 && a.Level==1) score+=kill*14;
                            if(a.Level>=2) score-=Math.Max(0,incoming-.28*x.Average);
                            if(a.Type=="Elvish Marshal" || a.Heals) score-=16;
                        }
                        if(e.Leader) score+=damage*3+kill*200+(e==target?8:2);
                        if(!e.Slow) score+=y.Slowed*(e.Leader?25:13);
                        if(e.At.Village) score+=kill*7;
                        if(a.Need<=8*Math.Max(.5,e.Level)) score+=kill*(17+a.Max-a.Hp);
                        if(e.Need<=a.Level) score-=40*(1-kill);
                        if(Dist(e.At,home)<4) score+=7;
                        score+=Math.Max(-16,Math.Min(5,Dist(a.At,rally)-Dist(h,rally))*2);
                        if(chapter==Chapter.Besieged) score+=damage+kill*15;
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
    // One defeated leader suffices if Konrad survives until time runs out.
    // Hold the west bank and let the orcs fight from the shallows.
    bool CoastGuard(Piece a) {
        return !Marine(a.Type) && a.Speed<8 &&
            (a.At.Key/1000<=3 || a.Reach.Any(h=>h.Key/1000<=3));
    }
    bool NorthwestRescue(Piece a) {
        return b.Turn<=9 && !session.Landmarks.Contains(NorthwestCage)
            && Marine(a.Type);
    }
    Cell MarchGoal(Piece a) {
        if(chapter==Chapter.Crossroads && b.Turn<=8) return b.Hex(7013);
        if(chapter==Chapter.Blackwater || chapter==Chapter.Damned) {
            var village=b.Villages.Where(h=>h.Unit==null && Claimable(h) && !h.Threat && Dist(h,home)<=(chapter==Chapter.Blackwater?8:13))
                .OrderBy(h=>Dist(h,a.At)).FirstOrDefault();
            if(village!=null) return village;
            return fort;
        }
        if(chapter==Chapter.Peninsula) {
            if(Marine(a.Type)) return a.At.Key%1000<22 && a.At.Key/1000>14?b.Hex(14025):rally;
            return b.Hex(9005);
        }
        // Alduin starts with every village in enemy hands. Take nearby income
        // early, unlock mages, then stop diverting the main body for villages.
        if(chapter==Chapter.Alduin && b.Turn<=3 && !b.Roster.Any(h=>h.Type=="Mage") && a.Reach.Contains(b.Hex(School))) return b.Hex(School);
        if(chapter==Chapter.Alduin && (b.Turn<=6 || (b.Turn<=10 && a.Speed>=8)) && b.Count<25) {
            var claim=b.Villages.Where(h=>h.Unit==null && Claimable(h) && !session.Reserved.Contains(h.Key) && !h.Threat)
                .OrderBy(h=>Dist(a.At,h)*4+Dist(h,rally)).FirstOrDefault();
            if(claim!=null && Dist(a.At,claim)<14) return claim;
        }
        if(chapter==Chapter.Pearls) {
            foreach(int key in Cages) {
                Cell h=b.Hex(key);
                if(h!=null && !session.Landmarks.Contains(key) && a.Reach.Contains(h)) return h;
            }
            if(CoastGuard(a)) return fort;
            if(!Marine(a.Type)) return a.Speed>=8?b.Hex(30006):rally;
            var water=b.Enemies.FirstOrDefault(e=>e.Id=="Dwaba-Kukai");

            // Approach the guards from two directions to leave a path to the prisoners.
            if(NorthwestRescue(a)) {
                if(a.Id=="Mabooa" && a.At.Key%1000>15) return b.Hex(7015);
                if(a.Id!="Jarla" && a.At.Key%1000>20) return b.Hex(3014);
                return b.Hex(NorthwestCage);
            }
            if(!session.Landmarks.Contains(OffshoreCage) && b.Turn<8 && a.At.Key%1000>=20) return b.Hex(OffshoreCage);
            if(water!=null) return water.At;
        }
        return rally;
    }
    Order March() {
        Order best=null;
        double high=.25;
        foreach(var a in b.Ready) {
            if(a.Moves<=0 || a.Reach.Count<=1) continue;
            bool required=IsRequired(a);
            bool escort=required && !a.Leader && (chapter==Chapter.Alduin || chapter==Chapter.Crossroads && b.Turn>8) && a.Hp>=a.Max*.7;
            if(required && !escort && (!a.At.Threat || a.Leader && a.At.Keep && Risk(a,a.At)<a.Hp*.7)) continue;
            Cell goal=escort?rally:required?home:MarchGoal(a)??rally;
            var cost=RouteCosts(a,goal);
            int initial;
            if(!cost.TryGetValue(a.At,out initial)) continue;
            bool injured=a.Poison || a.Hp<.5*a.Max;
            double here=Risk(a,a.At);
            double advance=remaining<=4?7:3.6;
            if(injured && remaining>4) advance=1.3;
            foreach(var h in a.Reach) {
                int after;
                if(h==a.At || !cost.TryGetValue(h,out after)) continue;
                double danger=Risk(a,h);
                double score=advance*(initial-after)+.10*(a.Def(h)-a.Def(a.At));
                if(required) {
                    if(escort && !a.At.Threat) {
                        if(danger>0 || Dist(h,rally)<2) continue;
                        score+=Math.Min(5,Support(a,h));
                    } else {
                        if(danger>=here) continue;
                        score=100+here-6*danger-Dist(home,h)+(h.Village?7:0)+.25*a.Def(h);
                    }
                } else {
                    score+=Math.Min(13,here*.5)-danger*.52-Math.Max(0,danger-.52*a.Hp)*2;
                    if(h.Threat && !a.At.Threat && b.Turn<=7) score-=danger*.8;
                    score+=Math.Min(4,Support(a,h))*(h.Threat?1.7:.6);
                    if(h.Village) {
                        score+=2+(Claimable(h)?(b.Turn<=7?37:remaining>6?8:1):0);
                        if(injured) score+=a.Poison?26:15;
                    }
                    if(a.At.Village && injured && !a.At.Threat && remaining>4) score-=14;
                    if(h==goal && goal!=rally) {
                        bool landmark=chapter==Chapter.Alduin && h.Key==School ||
                            chapter==Chapter.Pearls && Cages.Contains(h.Key) && !session.Landmarks.Contains(h.Key);
                        score+=landmark?125:7;
                    }
                    if(chapter==Chapter.Blackwater && danger>0) score-=60;
                    if(chapter==Chapter.Crossroads && b.Turn<=8 && a.Speed<8) {
                        if(Dist(h,home)>6) score-=50;
                        if(a.Heals || a.Type=="Elvish Marshal") score+=3*(Support(a,h)-Support(a,a.At));
                    }
                    if(chapter==Chapter.Pearls && CoastGuard(a)) {
                        if(h.Key/1000>3) continue;
                        score=(a.At.Castle && h.Key/1000!=2?25:0)+.5*(a.Def(h)-40)-danger*.3-Dist(h,home);
                        if(a.At.Key/1000>3) score+=30;
                        if(h.Key/1000==3 && a.At.Key/1000!=3 && !a.Heals) score+=4;
                    }
                    if(chapter==Chapter.Pearls && Marine(a.Type)) {
                        score+=2*(initial-after);
                        if(NorthwestRescue(a)) {
                            // Stage west of the guards, one move away from the cage.
                            score=10*(initial-after)-danger*.1;
                            if(a.Id=="Jarla" && b.Hex(NorthwestCage)!=null && Dist(h,b.Hex(NorthwestCage))<=a.Speed && h.Key/1000<4)
                                score+=50-Math.Min(48,danger*1.3);
                        }
                    }
                    if(chapter==Chapter.Peninsula && Marine(a.Type)) score=10*(initial-after)-.2*danger+(a.Def(h)-a.Def(a.At))*.3;
                    if(initial<=1 && after>1) score-=8;
                }
                if(score>high) {
                    high=score;
                    best=new Order{Actor=a,To=h,Goal=goal,Score=score};
                }
            }
            if(Expired) break;
        }
        return best;
    }
    Order ReleasePrisoner() {
        foreach(int key in Cages) {
            if(session.Landmarks.Contains(key)) continue;
            Cell cell=b.Hex(key);
            if(cell==null || cell.Unit!=null) continue;
            var u=b.Ready.FirstOrDefault(a=>!IsRequired(a) && a.Moves>0 && a.Reach.Contains(cell));
            if(u!=null) return new Order{Actor=u,To=cell,Goal=cell};
        }
        return null;
    }
    Order CourierRun(Cell destination) {
        if(courier.Moves<=0 || destination==null || destination==courier.At) return null;
        if(courier.Reach.Contains(destination)) return new Order{Actor=courier,To=destination,Goal=destination};
        var costs=RouteCosts(courier,destination);
        int here;
        if(!costs.TryGetValue(courier.At,out here)) return null;
        var best=courier.Reach.Where(h=>costs.ContainsKey(h))
            .OrderBy(h=>costs[h]+Risk(courier,h)*.85-.008*courier.Def(h)).ThenBy(h=>h.Key).First();
        return best==courier.At?null:new Order{Actor=courier,To=best,Goal=destination};
    }
    Order LeadExpedition() {
        if(chapter==Chapter.Peninsula) {
            // A well-funded landing can earn the early finish bonus by sea.
            // Keep Konrad on the exit route even if that raid fails.
            int crew=b.Ours.Count(a=>Marine(a.Type));
            bool launch=b.Turn==1 && (b.Gold>=200 || b.Ours.Any(a=>a.Type=="Mermaid Initiate")) && b.Roster.Any(h=>h.Type=="Mermaid Initiate");
            if((!launch && crew<3) || remaining<7 || b.Turn>=10 || leader.At.Threat)
                return CourierRun(objective);
            if(b.Turn>=3) {
                var move=CourierRun(b.Hex(7001)??objective);
                if(move!=null) return move;
            }
        }
        if(chapter==Chapter.Pearls) {
            var rescue=ReleasePrisoner();
            if(rescue!=null) return rescue;
        }
        if(chapter==Chapter.Blackwater && remaining==0 && !home.Threat) return null;
        var hire=Muster();
        if(hire!=null || rules.Pending) return hire;
        var hit=Strike();
        if(hit!=null || rules.Pending) return hit;
        return March();
    }
}
