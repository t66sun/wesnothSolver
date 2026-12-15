using System;
using System.Collections.Generic;

static partial class Planner
{
    public static string LastSearch { get { return SearchReport; } }

    sealed partial class Turn
    {
        // Alternating UCT layers: first choose a strategic goal, then a
        // formation, then the enemy chooses a focus target to minimise us.
        sealed class Branch
        {
            public readonly List<Branch> Children=new List<Branch>();
            public int Visits;
            public double Total;
            public Plan Plan;
            public Answer Reply;
            public Order[] Path;

            public Branch Select(bool minimize)
            {
                double bonus=12*Math.Sqrt(2*Math.Log(Visits+1));
                double high=double.NegativeInfinity;
                Branch best=null;
                foreach(var child in Children) {
                    if(child.Visits==0) return child;
                    double score=(minimize ? -1 : 1)*child.Total/child.Visits+bonus/Math.Sqrt(child.Visits);
                    if(score>high) { high=score; best=child; }
                }
                return best;
            }

            public void Record(double value) { Visits++; Total+=value; }
        }

        // Reuse the same sparse arrays for every stochastic simulation.
        // No reads from Wesnoth, UI objects or shared RNG in a playout.
        sealed class Simulation
        {
            readonly Dictionary<int,int> taken=new Dictionary<int,int>();
            Dice rng;
            public Simulation(uint seed) { rng.State=seed; }

            public double Play(Branch plan,Answer reply,double[] w,double income,double balance)
            {
                taken.Clear();
                double value=0;
                int exposed=0;
                foreach(var m in plan.Path) {
                    var a=m.Actor;
                    int loss=0;
                    if(m.Target!=0) {
                        int previous;
                        taken.TryGetValue(m.Target,out previous);
                        int hp=m.TargetHp-previous;
                        if(hp<=0) continue;
                        int next=Math.Max(0,hp-rng.Sample(m.Hits));
                        taken[m.Target]=m.TargetHp-next;
                        loss=rng.Sample(m.Loss);
                        value+=w[0]*(Material(hp,m.TargetMax,m.TargetCost)-Material(next,m.TargetMax,m.TargetCost));
                        value-=w[2]*(1+.18*balance)*(Material(a.Hp,a.Max,a.Cost)-Material(a.Hp-loss,a.Max,a.Cost));
                        if(a.Critical && loss>=a.Hp) return value-550;
                        if(next==0 && m.Leader) return value+215;
                    }
                    if(reply!=null && reply.Target.Key==a.Key) exposed=loss;
                    value+=w[3]*Math.Min(85,m.Prior)*.53-.4;
                    if(loss<a.Hp) {
                        value+=income*m.Income+w[4]*(m.Progress+Math.Min(3,m.Quality*.07));
                        value-=w[5]*m.Fog*(a.Critical?2.8:.38);
                    }
                }
                if(reply==null) return value;
                var victim=reply.Target;
                int start=victim.Hp-exposed;
                if(start<=0) return value;
                int health=start;
                for(var c=reply.Attack;c.Weapon!=null && health>0;c=c.Prev) {
                    int wounds;
                    if(taken.TryGetValue(c.Weapon.Source,out wounds)) {
                        var damage=plan.Plan.Board.Damage(c.Weapon.Source);
                        if(wounds>=damage.Length-1) continue;
                    }
                    health-=rng.Sample(c.Weapon.Odds);
                }
                value-=w[2]*(Material(start,victim.Max,victim.Cost)-Material(health,victim.Max,victim.Cost));
                if(victim.Critical) {
                    if(health<=0) value-=500;
                    else if(health*4<victim.Max) value-=9;
                }
                return value;
            }
        }

        static int Goal(Order first)
        {
            if(first.Actor.Critical) return 0;
            if(first.Leader) return 1;
            if(first.Target!=0) return 2;
            if(first.Income>0) return 3;
            return 4;
        }

        Plan Refine(List<Plan> plans)
        {
            var best=plans[0];
            if(Expired() || plans.Count<2 || (threats.Count==0 && !moves.Exists(m=>m.Target!=0))) return best;
            var tree=new Branch();
            var goals=new Branch[5];
            var branches=new List<Branch>();
            var perOrder=new Dictionary<int,int>();
            foreach(var plan in plans) {
                var first=plan.Board.First;
                int used;
                perOrder.TryGetValue(first.Id,out used);
                if(used>=3) continue;
                perOrder[first.Id]=used+1;
                int goal=Goal(first);
                if(goals[goal]==null) tree.Children.Add(goals[goal]=new Branch());
                var leaf=new Branch{Plan=plan,Path=new Order[plan.Board.Depth]};
                for(var p=plan.Board;p.Move!=null;p=p.Parent) leaf.Path[p.Depth-1]=p.Move;
                plan.Replies.Sort((a,b)=>b.Expected.CompareTo(a.Expected));
                foreach(var a in plan.Replies) {
                    leaf.Children.Add(new Branch{Reply=a});
                    if(leaf.Children.Count>=4) break;
                }
                if(leaf.Children.Count==0) leaf.Children.Add(new Branch());
                Warm(leaf);
                goals[goal].Children.Add(leaf);
                branches.Add(leaf);
                if(branches.Count>=(limit>900?72:44)) break;
            }
            var sim=new Simulation(0x913bb71du^(uint)turn);
            int runs=Math.Min(limit>900 ? 54000 : 16000,768+branches.Count*((limit>900?670:225)+Math.Min(5,missing)*30));
            for(int i=0;i<runs;i++) {
                if((i&15)==0 && (Expired() || clock.ElapsedMilliseconds>=limit*.56)) break;
                var goal=tree.Select(false);
                var plan=goal.Select(false);
                var counter=plan.Select(true);
                double value=sim.Play(plan,counter.Reply,weights,income,balance);
                counter.Record(value);
                // Shrink early estimates toward exact, convolved expected
                // damage. A lucky first sample must not override leader safety.
                double estimate=.45*value+.55*plan.Plan.Score;
                plan.Record(estimate);
                goal.Record(estimate);
                tree.Record(estimate);
                samples++;
            }
            double high=double.NegativeInfinity;
            foreach(var b in branches) {
                b.Plan.Visits=b.Visits;
                double score=(b.Total+32*b.Plan.Score)/(b.Visits+32);
                if(score>high) { high=score; best=b.Plan; }
            }
            return best;
        }
    }
}
