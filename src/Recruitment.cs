using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class Decision
{
    static readonly Dictionary<string,double> Weights=new Dictionary<string,double>{
        {"Skeleton",4},{"Skeleton Archer",2},{"Ghost",1.7},{"Dark Adept",5},
        {"Ghoul",1.2},{"Vampire Bat",.6},{"Spearman",6},{"Cavalryman",2.5},
        {"Horseman",1.5},{"Mage",2.5},{"Bowman",1.6},{"Fencer",.5},
        {"Orcish Grunt",6},{"Orcish Archer",2.6},{"Orcish Assassin",2},{"Troll Whelp",3},
        {"Wolf Rider",1},{"Drake Burner",3},{"Drake Clasher",2},{"Drake Fighter",4},
        {"Drake Glider",.5},{"Saurian Augur",3},{"Saurian Skirmisher",1.4},{"Elvish Fighter",5},
        {"Elvish Archer",2.2},{"Elvish Shaman",2},{"Elvish Scout",1},{"Wose",3.2},
        {"Dwarvish Fighter",4},{"Dwarvish Thunderer",1.8},{"Gryphon Rider",2},{"Dwarvish Ulfserker",.5},
        {"Footpad",2},{"Thief",1.5},{"Poacher",1.6}
    };
    static readonly HashSet<string> Scouts=new HashSet<string>{"Ghost","Cavalryman","Wolf Rider","Drake Fighter","Elvish Scout","Gryphon Rider"};
    static readonly Dictionary<string,Dictionary<string,double>> Matchups=new Dictionary<string,Dictionary<string,double>>{
        {"Spearman",new Dictionary<string,double>{
            {"Skeleton",8},{"Skeleton Archer",4},{"Dark Adept",3},{"Ghost",2.8},
            {"Wose",9},{"Drake Burner",5},{"Saurian Augur",5},{"Drake Clasher",1},
            {"Troll Whelp",6},{"Orcish Archer",4} }},
        {"Skeleton",new Dictionary<string,double>{
            {"Mage",7},{"Heavy Infantryman",4},{"Cavalryman",1},{"Spearman",2},
            {"Horseman",.1},{"Wose",8},{"Drake Burner",9},{"Drake Fighter",11},
            {"Troll Whelp",7},{"Orcish Assassin",0},{"Orcish Archer",5},{"Footpad",6},
            {"Dwarvish Fighter",7},{"Dark Adept",7},{"Ghost",1} }},
        {"Drake Fighter",new Dictionary<string,double>{
            {"Spearman",10},{"Bowman",5},{"Mage",0},{"Horseman",3},
            {"Elvish Archer",8},{"Elvish Shaman",1},{"Wose",0},{"Skeleton Archer",6},
            {"Dark Adept",10},{"Ghost",.2},{"Skeleton",1},{"Orcish Archer",8},
            {"Troll Whelp",1},{"Dwarvish Thunderer",6},{"Poacher",5},{"Saurian Augur",7} }},
        {"Elvish Fighter",new Dictionary<string,double>{
            {"Drake Burner",7},{"Drake Fighter",12},{"Mage",5},{"Orcish Archer",4},
            {"Orcish Assassin",3},{"Dark Adept",8},{"Skeleton",5},{"Ghost",1},
            {"Wose",2} }},
        {"Orcish Grunt",new Dictionary<string,double>{
            {"Cavalryman",5},{"Spearman",6},{"Elvish Archer",4},{"Elvish Shaman",3},
            {"Drake Burner",4},{"Drake Fighter",5},{"Ghost",10},{"Skeleton Archer",5},
            {"Dark Adept",2} }},
        {"Dwarvish Fighter",new Dictionary<string,double>{
            {"Mage",4},{"Drake Burner",6},{"Orcish Assassin",4},{"Ghost",9},
            {"Dark Adept",8},{"Elvish Archer",4},{"Elvish Shaman",3} }}
    };

    IEnumerable<Cell> Connected(Piece a) {
        var cells=new List<Cell>{a.At};
        var seen=new HashSet<Cell>{a.At};
        for(int i=0;i<cells.Count;i++) {
            var h=cells[i];
            if(h.Unit==null) yield return h;
            foreach(var n in h.Near) if(n.Castle && seen.Add(n)) cells.Add(n);
        }
    }
    double CampaignPriority(Hire hire) {
        int count=b.Ours.Count(a=>a.Type==hire.Type);
        if(hire.Recall>=0) {
            double cost=Math.Max(1,hire.Recall),exp=hire.Xp/(double)Math.Max(1,hire.MaxXp);
            double v=1+3*Math.Max(0,hire.Level-1)+3*exp+hire.Cost/cost;
            return v*Math.Min(2,20/cost)/(1+.25*count);
        }
        double weight;
        if(!Weights.TryGetValue(hire.Type,out weight)) weight=Math.Max(1.2,Math.Min(5,hire.Hp/10.0));
        if(hire.Level==0) weight*=.65;
        double value=weight/(1+.8*count);
        if(siegeDefense) {
            if(hire.Type=="Mermaid Initiate") value*=3;
            else if(hire.Type=="Merman Hunter") value*=.35;
        }
        return value;
    }
    Order Reinforce() {
        var leaders=b.Ours.Where(a=>a.Leader && a.At.Keep).ToList();
        var cells=leaders.SelectMany(Connected).Distinct().OrderByDescending(h=>
            -Dist(h,enemyHome)+15*leaders.Count(a=>a.At.Threat && Dist(h,a.At)==1)-(h.Threat?4:0))
            .ThenBy(h=>h.Key).ToList();
        if(cells.Count==0) return null;
        var choices=b.Roster.Where(t=>(t.Recall>=0?t.Recall:t.Cost)<=b.Gold)
            .OrderByDescending(CampaignPriority).ThenBy(t=>t.Recall>=0?t.Id:t.Type,StringComparer.Ordinal);
        foreach(var hire in choices) {
            foreach(var h in cells) {
                if(Expired) return null;
                if(rules.Legal(hire,h)) return new Order{Hire=hire,To=h,Score=26};
            }
        }
        return null;
    }
    Order Recruit() {
        if(b.Campaign) return Reinforce();
        if(!leader.At.Keep || b.Gold<8 || (siege && b.Ours.Count>=17 && !leader.At.Threat)) return null;
        Dictionary<string,double> ratios=null;
        foreach(var e in b.Enemies) if(Matchups.TryGetValue(e.Type,out ratios)) break;
        Hire hire=null;
        double priority=0;
        foreach(var entry in b.Roster) {
            string t=entry.Type;
            if(entry.Recall>=0 || entry.Cost>b.Gold) continue;
            int n=b.Ours.Count(a=>a.Type==t);
            double w;
            if((ratios==null || !ratios.TryGetValue(t,out w)) && !Weights.TryGetValue(t,out w)) w=.05;
            w/=n+.65;
            if(Scouts.Contains(t) && b.Turn<=2 && n==0) w+=16;
            if(b.Turn==1 && b.Gold<15 && t=="Vampire Bat") w=2;
            if(t=="Ghost" && b.Enemies.Count(e=>e.Type=="Mage")>1) w*=.55;
            if(t=="Dark Adept" && b.Enemies.Any(e=>e.Type=="Wose")) w*=1.4;
            if(t=="Drake Fighter" && b.Turn<=2 && n<2) w+=7;
            if(t=="Saurian Augur" && b.Enemies.Any(e=>e.Type=="Skeleton" || e.Type=="Dark Adept")) w*=.08;
            if(w>priority) { priority=w; hire=entry; }
        }
        if(hire==null || priority<.24) return null;
        Cell best=null;
        foreach(var h in Connected(leader)) {
            if(rules.Legal(hire,h)) {
                double v=-Dist(h,king!=null?king.At:enemyHome)*.84;
                if(b.Turn<=3) {
                    int goal=-100;
                    foreach(var p in b.Villages) if(p.Owner!=1) {
                        int d=Dist(h,p);
                        int crowded=b.Ours.Count(a=>!a.Leader && Dist(a.At,p)<=d);
                        goal=Math.Max(goal,-d-crowded*3);
                    }
                    v+=goal;
                }
                if(Dist(leader.At,h)==1 && leader.At.Threat) v+=8;
                if(best==null || v>priority) { best=h; priority=v; }
            }
            if(Expired) break;
        }
        return best==null?null:new Order{Hire=hire,To=best,Score=26};
    }
}
