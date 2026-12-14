using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unit=StockBoard.Unit;
using Cell=StockBoard.Cell;

// Local reconstruction of movement costs and attack distributions. Only the
// first UI action is executed. Rebuild from a fresh snapshot after it.
internal sealed class StockSearch
{
    internal sealed class Action
    {
        internal string Name="end",Recruit;
        internal Unit Actor,Target;
        internal int To,Progress,Income;
        internal double Score,Risk;
        internal Strikes Hits,Loss;
    }
    internal sealed class Strikes
    {
        internal int Damage,Count,Chance;
        internal double Mean { get { return Damage*Count*Chance*.01; } }
        internal string Odds(int hp,out double kill)
        {
            var prob=new double[Count+1]; prob[0]=1;
            double p=Chance*.01;
            for(int i=1;i<=Count;i++)
                for(int j=i;j>=0;j--) prob[j]=prob[j]*(1-p)+(j>0?prob[j-1]*p:0);
            var byHp=new Dictionary<int,double>();
            for(int i=0;i<=Count;i++) {
                int d=Math.Min(hp,Damage*i);
                if(!byHp.ContainsKey(d)) byHp[d]=0;
                byHp[d]+=prob[i];
            }
            byHp.TryGetValue(hp,out kill);
            var list=new List<string>();
            foreach(var e in byHp) {
                int mass=(int)Math.Round(e.Value*10000);
                if(mass>0) list.Add(e.Key+":"+mass);
            }
            return string.Join("|",list);
        }
    }

    readonly StockBoard b;
    readonly StockRules rules;
    readonly HashSet<int> spent;
    readonly List<Unit> enemies;
    readonly Dictionary<Unit,HashSet<int>> reach=new Dictionary<Unit,HashSet<int>>();
    internal StockSearch(StockBoard board,StockRules types,HashSet<int> moved)
    {
        b=board; rules=types; spent=moved;
        enemies=b.Enemy;
    }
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
                if(b.Units.TryGetValue(k,out other) && other.Side!=u.Side) continue;
                Cell c=b.Map[k];
                int d=i+u.Kind.CostTo(c)*(u.Slow?2:1),old;
                if(d>moves || (dist.TryGetValue(k,out old) && old<=d)) continue;
                dist[k]=d;
                if(other==null) result.Add(k);
                if(!zones.Contains(k) && !(c.Village && c.Owner!=u.Side)) buckets[d].Add(k);
            }
        }
        return result;
    }

    Strikes Best(Unit a,Unit defender,int pos,int range)
    {
        var best=new Strikes();
        foreach(var w in a.Kind.Weapons) {
            if(range!=0 && (range==2)!=w.Ranged) continue;
            int bonus=a.Kind.Alignment=="lawful"?b.Light:a.Kind.Alignment=="chaotic"?-b.Light:0;
            double factor=(100+bonus)*defender.Kind.Get("resistance",w.DamageType,100)*.0001;
            int damage=(int)Math.Round((w.Damage+(a.Strong && !w.Ranged?1:0))*factor/(a.Slow?2:1));
            var hit=new Strikes {Damage=Math.Max(1,damage),Count=Math.Min(10,w.Blows),
                Chance=w.Magic?70:Math.Max(w.Marksman?60:0,defender.Kind.Hit(b.Map[pos]))};
            if(hit.Mean>best.Mean) best=hit;
        }
        return best;
    }

    double Risk(Unit a,int at,StringBuilder rows)
    {
        double total=0;
        foreach(var e in enemies) {
            var cells=b.Map[at].Near.Where(p=>reach[e].Contains(p)).ToArray();
            if(cells.Length==0) continue;
            var hit=Best(e,a,at,0);
            if(hit.Count==0) continue;
            total+=hit.Mean;
            if(rows!=null) rows.AppendFormat("2,{0},{1},{2},{3},{4},{5},{6};",a.Pos,at,e.Pos,
                string.Join("|",cells),hit.Damage,hit.Count,hit.Chance);
        }
        return total;
    }

    Action Recruit()
    {
        var leader=b.Leader;
        if(leader==null || !b.Map[leader.Pos].Keep || b.Gold<5) return null;
        var castle=new HashSet<int>{leader.Pos};
        var q=new Queue<int>(); q.Enqueue(leader.Pos);
        while(q.Count>0)
            foreach(int p in b.Map[q.Dequeue()].Near) if(b.Map[p].Castle && castle.Add(p)) q.Enqueue(p);
        if(!castle.Any(p=>!b.Units.ContainsKey(p) && b.Map[p].Visible)) return null;
        double high=double.MinValue;
        StockRules.Kind chosen=null;
        foreach(string name in b.Recruits) {
            var t=rules.Find(name.Trim());
            if(t==null || t.Cost>b.Gold || t.Cost<1 || t.Weapons.Count==0) continue;
            double attack=t.Weapons.Max(w=>w.Damage*w.Blows*(w.Magic?1.25:1));
            int same=b.Ours.Count(u=>u.Type==t.Id);
            double value=(attack+t.Hp*.62+Math.Min(8,t.Speed)*2.4)/t.Cost*10-4.5*same;
            if(t.CostTo(StockBoard.Terrain("Gg",1001))>1) value-=20;
            if(t.Heals && !b.Ours.Any(u=>u.Kind.Heals)) value+=5;
            if(t.Speed>=7 && !b.Ours.Any(u=>u.Kind.Speed>=7) && b.Turn<=3) value+=8;
            if(value>high) {high=value; chosen=t;}
        }
        return chosen==null?null:new Action{Name="recruit",Recruit=rules.Label(chosen)};
    }

    static int D(int p,int q) { return StockBoard.Distance(p,q); }
    int Goal(Unit u)
    {
        double best=double.MinValue;
        int goal=0;
        foreach(var e in enemies) {
            double v=(e.Leader?14:8)-D(e.Pos,u.Pos)+(1-e.Hp/(double)e.Max)*4;
            if(v>best){ best=v;goal=e.Pos; }
        }
        foreach(var c in b.Map.Values) {
            int d=D(u.Pos,c.Key);
            double v;
            if(c.Village && c.Owner!=b.Side) {
                v=8-d+(c.Owner>0?4:0)+(u.Hp<u.Max*.7?7:0);
                if(b.Ours.Any(a=>a!=u && D(a.Pos,c.Key)<d && !a.Leader)) v-=5;
            } else if(c.Start!=0 && c.Start!=b.Side) v=4-d*.25;
            else continue;
            if(v>best){best=v;goal=c.Key;}
        }
        if(goal!=0) return goal;
        return StockBoard.Hex((b.Width+1)/2,(b.Height+1)/2);
    }

    internal Action Pick(bool recruit)
    {
        var hire=recruit?Recruit():null;
        if(hire!=null) return hire;
        foreach(var e in enemies) reach[e]=Reach(b,e,e.Kind.Speed+(e.Quick?1:0),b.Ours);
        var options=new List<Action>();
        foreach(var u in b.Ours) {
            int steps=spent.Contains(u.Pos)?0:u.Moves;
            if(steps==0 && u.Attacks<=0) continue;
            var possible=Reach(b,u,steps,enemies);
            int goal=Goal(u);
            double before=Risk(u,u.Pos,null);
            var candidates=new List<Action>();
            foreach(int k in possible) {
                var cell=b.Map[k];
                int income=cell.Village && cell.Owner!=b.Side?(cell.Owner==0?1:2):0;
                int progress=D(u.Pos,goal)-D(k,goal);
                double risk=Risk(u,k,null);
                double protect=u.Leader?2.6:1;
                double defense=(60-u.Kind.Hit(cell))*.08;
                double gain=income*9+progress*1.65+defense+(before-risk)*protect*.37;
                if(cell.Village && u.Hp<u.Max-5) gain+=5;
                if(risk>u.Hp*.8) gain-=u.Leader?100:13;
                if(u.Leader && b.Map[u.Pos].Keep && k!=u.Pos) gain-=b.Gold>=10 || b.Ours.Count<5?60:17;
                if(k!=u.Pos && gain>.1)
                    candidates.Add(new Action{Name="move",Actor=u,To=k,Income=income,Progress=progress,Score=gain,Risk=risk});
                if(u.Attacks<=0) continue;
                foreach(int p in cell.Near) {
                    Unit e;
                    if(!b.Units.TryGetValue(p,out e) || !enemies.Contains(e)) continue;
                    Strikes hits=null,loss=null;
                    double best=-1000;
                    for(int range=1;range<=2;range++) {
                        var attack=Best(u,e,e.Pos,range);
                        if(attack.Count==0) continue;
                        var counter=Best(e,u,k,range);
                        double trade=Math.Min(e.Hp,attack.Mean)-Math.Min(u.Hp,counter.Mean)*protect*.74;
                        if(trade>best) {best=trade;hits=attack;loss=counter;}
                    }
                    if(hits==null) continue;
                    double score=best+5+defense+income*5-risk*.25*protect+(e.Leader?23:0);
                    if(e.Hp<=hits.Mean+3) score+=10;
                    if(u.Leader && risk+loss.Mean>u.Hp*.65) score-=200;
                    if(score>0) candidates.Add(new Action{Name="attack",Actor=u,Target=e,To=k,
                        Income=income,Progress=progress,Risk=risk,Score=score,Hits=hits,Loss=loss});
                }
            }
            options.AddRange(candidates.OrderByDescending(a=>a.Score).Take(5));
        }
        if(options.Count==0) return new Action();
        // Keep the transport compatible with the regular planner so attacks,
        // focus fire, retaliation and whole-turn search share one implementation.
        var wire=new StringBuilder();
        var info=new StringBuilder();
        var plan=new StringBuilder();
        info.AppendFormat("#0,{0};",b.Turns<0?5:Math.Max(1,b.Turns-b.Turn+1));
        plan.AppendFormat("@{0},0,0,{1},0,{2};",enemies.Count>0?125:35,b.Turn,b.Campaign?1:0);
        var seen=new HashSet<long>();
        foreach(var u in b.Ours) {
            plan.AppendFormat("3,{0},{1},{2},{3},{4},0;",u.Pos,u.Hp,u.Max,u.Kind.Cost,u.Leader?1:0);
            Risk(u,u.Pos,plan);
            seen.Add((long)u.Pos*1000000+u.Pos);
        }
        int id=0;
        foreach(var a in options) {
            Unit u=a.Actor,e=a.Target;
            id++;
            wire.Append((int)Math.Round(a.Score*100));
            string hit="",loss="";
            if(e!=null) {
                double kill,unused;
                hit=a.Hits.Odds(e.Hp,out kill); loss=a.Loss.Odds(u.Hp,out unused);
                wire.AppendFormat(",{0},{1},{2},{3},{4},{5},{6},0,{7}",u.Pos,a.To,e.Pos,e.Hp,e.Leader?1:0,
                                  (int)(a.Hits.Mean*100),(int)(kill*1000),hit);
            }
            wire.Append(';');
            info.AppendFormat("{0},{1},{2},{3},{4},{5},{6},{7},{7},{8},{9},{10},{11},{12};",id,u.Hp,u.Max,
                u.Kind.Cost,e==null?0:e.Max,e==null?0:e.Kind.Cost,(int)(Risk(u,u.Pos,null)*10),(int)(a.Risk*10),
                a.Income,a.Progress,u.Leader?1:0,hit,loss);
            plan.AppendFormat("1,{0},{1},{2},{3},0,0;",id,u.Pos,a.To,e==null?0:e.Pos);
            if(seen.Add((long)u.Pos*1000000+a.To)) Risk(u,a.To,plan);
        }
        int pick=Planner.Choose(wire.Append(info).Append(plan).ToString());
        return pick==0?new Action():options[pick-1];
    }
}
