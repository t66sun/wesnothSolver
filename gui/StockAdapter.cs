using System;
using System.Collections.Generic;
using System.Linq;
using Unit=StockBoard.Unit;

internal sealed class StockCommand
{
    internal string Name="end",Recruit,RecruitType,Stop;
    internal Unit Actor,Target;
    internal int To,Weapon;

    // A move-attack takes two UI operations. Only finish the same order
    // if the fresh snapshot still confirms both identities and the weapon.
    internal StockCommand FollowThrough(StockBoard next,int planned) {
        Unit actor,target;
        if(Target==null || Actor.Pos==planned || To!=planned ||
            !next.Units.TryGetValue(planned,out actor) || !next.Units.TryGetValue(Target.Pos,out target) ||
            actor.Side!=next.Side || actor.Type!=Actor.Type || actor.Id!=Actor.Id || actor.Attacks<1 ||
            target.Id!=Target.Id || target.Type!=Target.Type || !next.Enemy.Contains(target) ||
            Weapon<1 || Weapon>actor.Kind.Weapons.Count || StockBoard.Distance(planned,target.Pos)!=1) return null;
        return new StockCommand{Name="attack",Actor=actor,Target=target,To=planned,Weapon=Weapon};
    }
}

// Translates a filtered, local snapshot and supplies the rule queries that
// the stock UI cannot expose. No order ranking or faction policy lives here.
internal sealed partial class StockAdapter : IGameRules
{
    readonly StockBoard board;
    readonly StockRules types;
    readonly Position b;
    readonly Dictionary<Cell,int> index=new Dictionary<Cell,int>();
    readonly Dictionary<int,RouteMap> paths=new Dictionary<int,RouteMap>();
    static readonly string[] damage={"blade","pierce","impact","fire","cold","arcane"};

    internal StockAdapter(StockBoard stock,StockRules catalog,HashSet<int> spent,
        bool hire,bool reserveFinish,int limit,int elapsed,Dictionary<string,int> terrain,int setupMs=0)
    {
        board=stock; types=catalog;
        bool wraps=board.Campaign?board.Side==2:board.Side>1 && !board.SplitRound;
        b=new Position{SplitRound=board.SplitRound,Width=board.Width,Height=board.Height,Side=board.Side,Turn=board.Turn,
            Gold=board.Gold,Last=board.Turns,Tod=board.Light,NextTod=wraps && board.Turn<board.Turns?
                board.Cycle[1]:board.Light,BaseIncome=board.Income,VillageGold=board.VillageGold,
            Support=board.VillageSupport,Limit=limit,Elapsed=elapsed,SetupMs=setupMs,ReserveFinish=reserveFinish,
            Cycle=board.Cycle.Take(board.Turns>0?Math.Max(1,board.Turns-board.Turn+1):7).ToArray(),
            Fog=board.Fog,Shroud=board.Shroud,Scenario=board.Scenario,Objectives=board.Objectives,Campaign=board.Campaign};
        foreach(var c in board.Map.Values.OrderBy(h=>h.Key)) {
            string key=c.Ground+"/"+c.Base;
            if(!terrain.ContainsKey(key)) terrain[key]=terrain.Count;
            b.Add(c.Key,terrain[key],c.Keep,c.Castle,c.Village,!c.Visible);
            var h=b.Map[c.Key];
            index[h]=b.Tiles.Count-1;
            h.Owner=Relative(c.Owner);
            if(c.Start==board.Side) b.Spawn=c.Key;
        }
        b.Connect();
        var samples=b.Tiles.GroupBy(h=>h.Terrain).Select(g=>g.First()).ToArray();
        foreach(var u in board.Units.Values.OrderBy(x=>x.Pos)) {
            var t=u.Kind;
            var a=new Piece{Type=u.Type,Id=u.Id,Name=u.Name,At=b.Map[u.Pos],Side=Relative(u.Side),Hp=u.Hp,Max=u.Max,
                Moves=spent.Contains(u.Pos)?0:u.Moves,Speed=u.Speed,Attacks=u.Attacks,Level=t.Level,Cost=u.Cost,
                Xp=u.Xp,Need=u.Need,Align=t.Alignment=="lawful"?1:t.Alignment=="chaotic"?-1:t.Alignment=="liminal"?2:0,
                AfterWrap=board.SplitRound && u.Side<board.Side && !board.Allies.Contains(u.Side),
                Leader=u.Leader,Hero=u.Hero,Fixed=u.Fixed,Statue=u.Statue,Poison=u.Poisoned,Slow=u.Slow,
                Heals=t.Heals,Skirmish=t.Skirmisher,Regen=t.Regen,
                Move=new int[terrain.Count],Defense=new int[terrain.Count],
                Res=damage.Select(k=>100-t.Get("resistance",k,100)).ToArray()};
            foreach(var h in samples) {
                a.Move[h.Terrain]=t.CostTo(board.Map[h.Key]);
                a.Defense[h.Terrain]=100-t.Hit(board.Map[h.Key]);
            }
            foreach(var w in t.Weapons) {
                int power=w.Damage+((w.Ranged?u.Dextrous:u.Strong)?1:0);
                a.Weapons.Add(new Arm{Damage=power,Count=w.Blows,Kind=Math.Max(0,Array.IndexOf(damage,w.DamageType)),
                    Ranged=w.Ranged,Accuracy=w.Magic?70:w.Marksman?60:0,Slow=w.Slow,Poison=w.Poison,
                    Drain=w.Drain,First=w.First,Charge=w.Charge,Backstab=w.Backstab,Berserk=w.Berserk,Swarm=w.Swarm});
            }
            if(a.Own) a.Reach.Add(a.At);
            if(a.Enemy || (a.Own && a.Moves>0)) {
                var cells=Reach(board,u,a.Enemy?u.Speed:a.Moves,a.Enemy?board.Ours:board.Enemy);
                foreach(int k in cells.OrderBy(k=>k)) if(a.Enemy || k!=u.Pos) a.Reach.Add(b.Map[k]);
            }
            b.Place(a);
        }
        if(hire) {
            var roster=board.Recruits.AsEnumerable();
            if(b.Campaign) roster=roster.Concat(board.Ours.Where(u=>u.Leader && board.Map[u.Pos].Keep)
                .SelectMany(u=>u.Extra.Split(',')));
            foreach(string id in roster.Select(s=>s.Trim()).Distinct()) {
                var t=catalog.Find(id);
                if(t!=null) b.Roster.Add(new Hire{Index=b.Roster.Count+1,Type=id,Cost=t.Cost,Hp=t.Hp,Level=t.Level,Recall=-1});
            }
        }
    }
    int Relative(int side) { return side==0?0:side==board.Side?1:board.Allies.Contains(side)?2:-1; }
    internal StockCommand ReadOrder(SolverSession engine) {
        string stop;
        var order=engine.Pick(b,this,out stop);
        if(order==null) return new StockCommand{Stop=stop,To=engine.FinishAt};
        if(order.Hire!=null) return new StockCommand{Name="recruit",RecruitType=order.Hire.Type,
            Recruit=types.Label(types.Find(order.Hire.Type)),To=order.To.Key};
        return new StockCommand{Name=order.Target==null?"move":"attack",To=order.To.Key,Weapon=order.Weapon,
            Actor=board.Units[order.Actor.At.Key],Target=order.Target==null?null:board.Units[order.Target.At.Key]};
    }

    public bool Pending { get { return false; } }
    public bool Legal(Hire hire,Cell h) { return !h.Hidden && h.Castle && h.Unit==null && hire.Cost<=b.Gold; }
    internal static HashSet<int> Reach(StockBoard b,Unit u,int moves,List<Unit> foes)
    {
        // Integer bucket queue. Enemy zones of control and village captures
        // terminate movement; friendly units may be crossed but not landed on.
        moves=Math.Max(0,Math.Min(18,moves));
        var result=new HashSet<int>{u.Pos};
        var dist=new Dictionary<int,int>{{u.Pos,0}};
        var zones=new HashSet<int>();
        if(!u.Kind.Skirmisher)
            foreach(var e in foes) if(e.Kind.Level>0) zones.UnionWith(b.Map[e.Pos].Near);
        var buckets=new List<int>[moves+1];
        for(int i=0;i<=moves;i++) buckets[i]=new List<int>();
        buckets[0].Add(u.Pos);
        for(int i=0;i<moves;i++) foreach(int key in buckets[i]) {
            if(dist[key]!=i) continue;
            foreach(int k in b.Map[key].Near) {
                Unit other;
                if(b.Units.TryGetValue(k,out other) && other.Side!=u.Side && !(u.Side==b.Side && b.Allies.Contains(other.Side))) continue;
                var c=b.Map[k];
                int d=i+u.Kind.CostTo(c)*(u.Slow?2:1),old;
                if(d>moves || (dist.TryGetValue(k,out old) && old<=d)) continue;
                dist[k]=d;
                if(other==null) result.Add(k);
                if(!zones.Contains(k) && !(c.Village && c.Owner!=u.Side)) buckets[d].Add(k);
            }
        }
        return result;
    }

    sealed class RouteMap
    {
        internal readonly Dictionary<Cell,int> Cost=new Dictionary<Cell,int>();
        internal readonly Dictionary<Cell,Cell> Parent=new Dictionary<Cell,Cell>();
    }
    // One shortest-path tree per moving unit, reused across its six goal
    // queries. Unweighted rule queries ignore traffic, as in find_path.
    RouteMap Routes(Piece a,int[] weights) {
        var map=new RouteMap();
        map.Cost[a.At]=0;
        var queue=new Queue<Cell>();
        var queued=new HashSet<Cell>();
        queue.Enqueue(a.At);
        while(queue.Count!=0) {
            var h=queue.Dequeue();
            queued.Remove(h);
            int used=map.Cost[h];
            foreach(var n in h.Near) {
                int step=weights!=null?weights[index[n]]:a.Step(n)*(a.Slow?2:1);
                if(weights==null) {
                    if(step>a.Speed || a.Speed<=0) continue;
                    int left=used<=a.Moves?a.Moves-used:a.Speed-(used-a.Moves)%a.Speed;
                    if(step>left) step+=left;
                }
                int next=used+step,old;
                if(next>=100000 || (map.Cost.TryGetValue(n,out old) && next>=old)) continue;
                map.Cost[n]=next;
                map.Parent[n]=h;
                if(queued.Add(n)) queue.Enqueue(n);
            }
        }
        return map;
    }
    public Route Path(Piece a,Cell goal,int[] costs) {
        RouteMap map;
        if(costs!=null) map=Routes(a,costs);
        else if(!paths.TryGetValue(a.At.Key,out map)) paths[a.At.Key]=map=Routes(a,null);
        int cost;
        if(!map.Cost.TryGetValue(goal,out cost) || goal==a.At) return null;
        var path=new Stack<Cell>();
        for(Cell h=goal;h!=a.At;h=map.Parent[h]) path.Push(h);
        return new Route{Cost=costs==null?cost:cost*.1,Steps=path.ToArray()};
    }
}
