using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class Decision
{
    sealed class Mission
    {
        internal bool Urgent;
        internal Cell Reserve;
        internal Order Screen;
        internal readonly HashSet<Piece> Blockers=new HashSet<Piece>();
        internal readonly List<Order> Choices=new List<Order>();
    }
    void Approach() {
        var strongholds=b.Enemies.Where(e=>e.Leader && e.At.Keep).Select(e=>e.At).ToArray();
        var costs=new int[b.Tiles.Count];
        for(int i=0;i<costs.Length;i++) {
            var h=b.Tiles[i];
            int step=courier.Step(h);
            if(step>courier.Speed) { costs[i]=100000; continue; }
            costs[i]=10*(step+Math.Min(10,3*h.Threats.Count));
            foreach(var keep in strongholds) costs[i]+=Math.Max(0,11-Dist(h,keep))*7;
        }
        var path=rules.Path(courier,objective,costs);
        if(Expired || path==null || path.Cost>=10000) return;
        int left=courier.Moves;
        foreach(var h in path.Steps) {
            left-=courier.Step(h)*(courier.Slow?2:1);
            if(left>=0) via=h;
            if(left< -courier.Speed) break;
            vanguard=h;
        }
    }
    Dictionary<Cell,int> travel;
    Dictionary<Cell,int> Distances() {
        if(travel!=null) return travel;
        var cost=new Dictionary<Cell,int>{{objective,0}};
        var pending=new HashSet<Cell>();
        var queue=new Queue<Cell>();
        queue.Enqueue(objective);
        int i=0;
        while(queue.Count>0) {
            if(++i%128==0 && Expired) return null;
            var h=queue.Dequeue();
            pending.Remove(h);
            int step=courier.Step(h);
            if(step>courier.Speed) continue;
            int next=cost[h]+Math.Max(1,step);
            foreach(var n in h.Near) {
                int old;
                if(cost.TryGetValue(n,out old) && old<=next) continue;
                cost[n]=next;
                if(pending.Add(n)) queue.Enqueue(n);
            }
        }
        return travel=cost;
    }
    void Plan() {
        Approach();
        if(Expired || rules.Pending) return;
        var a=courier;
        var costs=Distances();
        if(costs==null || !costs.ContainsKey(a.At) || a.Speed<1) return;
        double future=b.Last>0?Math.Max(0,b.Last-b.Turn)*a.Speed:double.PositiveInfinity;
        double spare=future+a.Moves-costs[a.At];
        bool urgent=spare<=a.Speed;
        mission=new Mission{Urgent=urgent};
        var waypoint=via??vanguard??objective;
        double current=Risk(a,a.At);
        Func<Cell,double,double> value=(tile,r)=>{
            int gain=costs[a.At]-costs[tile];
            int step=Dist(a.At,waypoint)-Dist(tile,waypoint);
            int cover=tile.Near.Count(n=>n.Unit!=null && n.Unit!=a && n.Unit.Side==1);
            double v=gain*(urgent?7:3)+step*6+cover*1.1+a.Def(tile)*.05;
            if(costs[tile]>future) v-=Math.Min(70,(costs[tile]-future)*10);
            return v-r*(urgent?.8:1.65);
        };
        double baseline=value(a.At,current);
        if(a.Moves>0) {
            foreach(var h in a.Reach) {
                if(Expired) return;
                if(h==a.At || !costs.ContainsKey(h)) continue;
                double risk=Risk(a,h);
                double rating=value(h,risk)-baseline;
                double danger=risk>0?Tail(a,h):0;
                double allowed=urgent?.28:(spare<2*a.Speed?.07:.025);
                bool rescue=current>=.65*a.Hp && risk==0;
                if((rating>.5 || rescue) && (danger<=allowed || risk<current)) {
                    double score=Math.Min(65,9+rating*1.08)-danger*70;
                    mission.Choices.Add(new Order{Actor=a,To=h,Goal=objective,Score=score,Rating=rating-danger*80});
                }
            }
            mission.Choices.Sort((l,r)=>l.Rating==r.Rating?l.To.Key.CompareTo(r.To.Key):r.Rating.CompareTo(l.Rating));
            mission.Reserve=mission.Choices.Count>0?mission.Choices[0].To:waypoint;
        }
        var front=vanguard??waypoint;
        foreach(var e in b.Enemies) {
            int d=Dist(a.At,e.At);
            if(d<=a.Speed+2 && costs.ContainsKey(e.At) && costs[e.At]<costs[a.At] &&
                (d<=3 || d+Dist(e.At,front)<=Dist(a.At,front)+2)) mission.Blockers.Add(e);
        }
    }
    double MissionSupport(Piece a,Cell h) {
        if(h==mission.Reserve) return -60;
        if(a.At==mission.Reserve) return 38;
        if(vanguard==null || a.Hp<.4*a.Max) return 0;
        return 3*(Dist(a.At,vanguard)-Dist(h,vanguard))+(Dist(h,courier.At)==1?3:0);
    }
    double Engage(Piece e,Cell h,double deal,double kill,double slow) {
        if(!mission.Blockers.Contains(e)) return -6;
        double bonus=Math.Min(e.Hp,deal)*.75+kill*25+slow*9;
        if(h==mission.Reserve) bonus-=15;
        return bonus*(mission.Urgent?1.6:1);
    }
}
