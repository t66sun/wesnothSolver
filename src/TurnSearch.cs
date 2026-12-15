using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

static partial class Planner
{
    [ThreadStatic] internal static string SearchReport;
    [ThreadStatic] internal static double[] Tuning;
    // Measured distribution center in verification/cma-centers.csv.
    // Campaign scenarios retain the separately tested neutral multipliers.
    internal static readonly double[] DuelWeights={1.28314,1.07814,.81342,.75122,1.32457,1.14296};
    static readonly double[] CampaignWeights={1,1,1,1,1,1};

    // Wire keys are x*1000+y. The origin identifies an actor during this
    // decision only. The engine supplies a new snapshot after each action.
    sealed class UnitState
    {
        public int Key,Hp,Max,Cost;
        public bool Critical;
        public double Fog;
    }
    sealed class Order
    {
        public int Id,From,To,Target,TargetHp,TargetMax,TargetCost,Income,Progress;
        public bool Leader;
        public double Prior,Quality,Fog,Exposure;
        public UnitState Actor;
        public Outcome[] Hits,Loss;
    }

    // Each node is a persistent delta. Two branches share their immutable
    // prefix, never the results of later moves or sampled combat.
    sealed class Position
    {
        public Position Parent;
        public Order Move;
        public int Depth;
        public double[] Wounds,Loss;
        public double Value,Rank,Victory;
        public ulong Hash;
        public Order First;

        public Position Actor(int key)
        {
            for(var n=this;n.Move!=null;n=n.Parent)
                if(n.Move.From==key) return n;
            return null;
        }
        public double[] Damage(int key)
        {
            for(var n=this;n.Move!=null;n=n.Parent)
                if(n.Move.Target==key) return n.Wounds;
            return null;
        }
        public double Alive(int key)
        {
            var m=Damage(key);
            return m==null ? 1 : 1-m[m.Length-1];
        }
        public bool Filled(int cell)
        {
            for(var n=this;n.Move!=null;n=n.Parent)
                if(n.Move.To==cell) return true;
            return false;
        }
        public bool Allows(Order m)
        {
            return Actor(m.From)==null && !Filled(m.To) &&
                (m.Target==0 || Alive(m.Target)>.025);
        }
    }

    sealed partial class Turn
    {
        readonly Stopwatch clock;
        readonly Battlefield map;
        readonly int limit,turn,left,missing;
        readonly double balance,tempo,income;
        readonly double[] weights;
        readonly List<Order> moves=new List<Order>();
        readonly Dictionary<int,UnitState> allies=new Dictionary<int,UnitState>();
        readonly Dictionary<long,List<Threat>> threats=new Dictionary<long,List<Threat>>();
        int expansions,depth,samples,focusCount;
        const int WidthLimit=160;

        static long Pair(int origin,int cell) { return ((long)origin<<32)+(uint)cell; }
        bool Expired() { return clock.ElapsedMilliseconds>=limit; }
        static int Num(string[] f,int i) { return int.Parse(f[i],CultureInfo.InvariantCulture); }
        public Turn(string text,string context,string raw,Stopwatch watch,double[] parameters)
        {
            clock=watch;
            int divider=text.IndexOf('~');
            var rows=(divider<0 ? text : text.Substring(0,divider)).Split(';');
            var head=rows[0].Split(',');
            weights=parameters ?? (head.Length>5 && head[5]=="0" ? DuelWeights : CampaignWeights);
            limit=Math.Min(7500,Num(head,0));
            if(Expired()) return;
            if(divider>=0) map=new Battlefield(text.Substring(divider+1));
            var state=context.Split(';');
            var global=state[0].Split(',');
            balance=Math.Max(-1,Math.Min(1,Num(global,0)*.01));
            left=Math.Max(1,Num(global,1));
            turn=Num(head,3);
            missing=Num(head,4);
            tempo=Math.Max(-.25,Math.Min(.25,Num(head,2)*.01));
            // When villages are contested, the remaining turns and income
            // gap determine how much it is worth diverting a unit.
            income=weights[1]*Math.Min(5,left)*(1-.3*balance+Math.Min(.6,Math.Max(0,-Num(head,1))*.07));
            var facts=new Dictionary<int,string[]>();
            for(int i=1;i<state.Length;i++) if(state[i].Length>0) {
                var f=state[i].Split(',');
                facts.Add(Num(f,0),f);
            }
            var input=raw.Split(';');
            for(int i=1;i<rows.Length;i++) {
                if(rows[i].Length==0) continue;
                var f=rows[i].Split(',');
                int type=Num(f,0),key=Num(f,1),loc=Num(f,2);
                if(type==3) {
                    allies[key]=new UnitState{Key=key,Hp=loc,Max=Num(f,3),Cost=Num(f,4),Critical=f[5]=="1",Fog=Num(f,6)*.1};
                } else if(type==2) {
                    long pair=Pair(key,loc);
                    List<Threat> list;
                    if(!threats.TryGetValue(pair,out list)) threats.Add(pair,list=new List<Threat>());
                    list.Add(Threat.Parse(f,3));
                } else if(type==1) {
                    string[] v;
                    if(!facts.TryGetValue(key,out v) || key<1 || key>input.Length) throw new FormatException("Missing order");
                    var fields=input[key-1].Split(',');
                    UnitState actor;
                    if(!allies.TryGetValue(loc,out actor))
                        allies.Add(loc,actor=new UnitState{Key=loc,Hp=Num(v,1),Max=Num(v,2),Cost=Num(v,3),Critical=v[11]=="1"});
                    if(actor.Hp<=0 || actor.Hp>512) continue;
                    var m=new Order{Id=key,Actor=actor,From=loc,To=Num(f,3),Target=Num(f,4),Quality=Num(f,5)*.01,Fog=Num(f,6)*.1,
                        Prior=Num(fields,0)*.01,Income=Num(v,9),Progress=Num(v,10),Exposure=Num(v,8)*.1};
                    if(m.Target!=0) {
                        if(fields.Length<9 || Num(fields,3)!=m.Target || Num(fields,1)!=loc || Num(fields,2)!=m.To)
                            throw new FormatException("Inconsistent attack");
                        m.TargetHp=Num(fields,4); m.Leader=fields[5]=="1";
                        m.TargetMax=Num(v,4); m.TargetCost=Num(v,5);
                        m.Hits=ReadOdds(fields.Length>9 ? fields[9] : v[12],m.TargetHp);
                        m.Loss=ReadOdds(v[13],actor.Hp);
                        if(m.Hits==null || m.Loss==null) continue;
                    }
                    moves.Add(m);
                }
            }
        }

        static double Cost(double[] damage,int hp,int max,int cost)
        {
            return cost*(.58*Mean(damage)/Math.Max(1,max)+.42*damage[hp]);
        }

        Position Apply(Position before,Order m)
        {
            var a=m.Actor;
            var p=new Position {Parent=before,Move=m,First=before.First ?? m,Depth=before.Depth+1,
                Hash=before.Hash ^ HashOrder(m.Id), Victory=before.Victory};
            double alive=1;
            double gain=0;
            if(m.Target!=0) {
                var old=before.Damage(m.Target) ?? Fresh(m.TargetHp);
                alive=1-old[m.TargetHp];
                p.Wounds=Convolve(old,m.Hits,1);
                p.Loss=Convolve(Fresh(a.Hp),m.Loss,alive);
                double kill=p.Wounds[m.TargetHp]-old[m.TargetHp];
                gain=weights[0]*(Cost(p.Wounds,m.TargetHp,m.TargetMax,m.TargetCost)-Cost(old,m.TargetHp,m.TargetMax,m.TargetCost));
                gain-=weights[2]*(1+.18*balance)*Cost(p.Loss,a.Hp,a.Max,a.Cost);
                if(a.Critical) gain-=550*p.Loss[a.Hp]+32*TailPremium(p.Loss);
                if(m.Leader) {
                    gain+=215*kill;
                    p.Victory+=kill;
                }
            }
            // Preserve the native score for specials, XP and mission goals.
            // A conditional follow-up only has value if its target is alive.
            double positional=m.Income*income+weights[4]*(m.Progress+Math.Min(3,m.Quality*.07));
            positional-=weights[5]*m.Fog*(a.Critical?2.8:.38);
            double prior=weights[3]*Math.Min(85,m.Prior)*(.53+.15*tempo);
            gain+=alive*(prior+positional-.4);
            p.Value=before.Value+gain;
            p.Rank=p.Value-.09*m.Exposure;
            return p;
        }

        static ulong HashOrder(int id)
        {
            unchecked {
                ulong z=(ulong)id+0x9e3779b97f4a7c15UL;
                z=(z^(z>>30))*0xbf58476d1ce4e5b9UL;
                z=(z^(z>>27))*0x94d049bb133111ebUL;
                return z^(z>>31);
            }
        }
        sealed class Answer
        {
            public UnitState Target;
            public Counter Attack;
            public double Expected;
        }
        sealed class Plan
        {
            public Position Board;
            public int Visits;
            public double Score;
            public readonly List<Answer> Replies=new List<Answer>();
        }

        // Each response is an alternative enemy focus, not a sum of
        // simultaneous counterattacks by the same troops on every ally.
        Plan Evaluate(Position board)
        {
            var plan=new Plan {Board=board};
            double worst=0;
            foreach(var a in allies.Values) {
                var change=board.Actor(a.Key);
                int at=change==null ? a.Key : change.Move.To;
                List<Threat> list;
                if(!threats.TryGetValue(Pair(a.Key,at),out list) || a.Hp>512) continue;
                var initial=change==null || change.Loss==null ? Fresh(a.Hp) : change.Loss;
                focusCount++;
                var line=Focus(initial,list,
                    k=>board.Filled(k) || (allies.ContainsKey(k) && board.Actor(k)==null),
                    board.Alive,a.Critical ? 500 : a.Max*.8,Expired);
                if(Expired()) return null;
                if(line.Weapon==null) continue;
                double loss=weights[2]*(Cost(line.Damage,a.Hp,a.Max,a.Cost)-Cost(initial,a.Hp,a.Max,a.Cost));
                if(a.Critical) loss+=500*(line.Damage[a.Hp]-initial[a.Hp])+
                    32*(TailPremium(line.Damage)-TailPremium(initial));
                plan.Replies.Add(new Answer{Target=a,Attack=line,Expected=loss});
                worst=Math.Max(worst,loss);
            }
            plan.Score=board.Value-(1-Math.Min(1,board.Victory))*worst;
            return plan;
        }

        static void Keep(List<Position> beam,Position p,int width)
        {
            int i=beam.Count;
            if(i==width && beam[i-1].Rank>=p.Rank) return;
            while(i>0 && beam[i-1].Rank<p.Rank) i--;
            beam.Insert(i,p);
            if(beam.Count>width) beam.RemoveAt(width);
        }

        // One completed layer at a time. Every depth may stop and end the
        // turn. The reply search is repeated on each resulting formation.
        List<Plan> BeamTurn(int previous)
        {
            var root=new Position();
            var front=new List<Position>{root};
            var plans=new List<Plan>();
            var actors=new HashSet<int>();
            foreach(var m in moves) actors.Add(m.From);
            int width=Math.Min(WidthLimit,14+actors.Count*(threats.Count==0?2:4)+(limit>900?52:0));
            moves.Sort((a,b)=>a.Prior==b.Prior ? a.Id.CompareTo(b.Id) : b.Prior.CompareTo(a.Prior));
            var seen=new HashSet<ulong>();
            for(int d=1;d<=actors.Count;d++) {
                var next=new List<Position>(width+1);
                seen.Clear();
                foreach(var board in front) {
                    if(board.Victory>=.995) continue;
                    foreach(var m in moves) {
                        if(clock.ElapsedMilliseconds>=Math.Max(12,limit*.39) || Expired() || expansions>=(limit>900?90000:42000)) return plans;
                        if(!board.Allows(m) || !seen.Add(board.Hash ^ HashOrder(m.Id))) continue;
                        expansions++;
                        var p=Apply(board,m);
                        if(d==1 && m.Id==previous) p.Rank+=.35;
                        int warm;
                        if(d==1 && reuse!=null && reuse.Visits.TryGetValue(OrderKey(m),out warm)) {
                            p.Rank+=Math.Min(2,.14*warm); reused++;
                        }
                        Keep(next,p,width);
                    }
                }
                if(next.Count==0) break;
                var layer=new List<Plan>();
                foreach(var p in next) {
                    if(Expired()) return plans;
                    var plan=Evaluate(p);
                    if(plan==null) return plans;
                    layer.Add(plan);
                    p.Rank=plan.Score;
                }
                depth=d;
                plans.AddRange(layer);
                next.Sort((a,b)=>b.Rank.CompareTo(a.Rank));
                front=next;
                if(clock.ElapsedMilliseconds>=limit*.7) break;
            }
            return plans;
        }

        public int Pick(int previous)
        {
            if(Expired() || moves.Count<2 || (previous!=0 && !moves.Exists(m=>m.Id==previous))) return previous;
            Resume();
            var plans=BeamTurn(previous);
            if(plans.Count==0) return previous;
            plans.Sort((a,b)=>b.Score.CompareTo(a.Score));
            Plan best=LookAhead(plans,Refine(plans));
            if(previous==0 && best.Score<=0) return 0;
            Remember(best,plans);
            SearchReport="budget="+limit+" depth="+depth+" expanded="+expansions+" focus="+focusCount+
                " simulations="+samples+" elapsed="+clock.ElapsedMilliseconds+" prior="+previous+" pick="+best.Board.First.Id+HorizonReport();
            return best.Board.First.Id;
        }
    }
}
