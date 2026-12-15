using System;
using System.Collections.Generic;

static partial class Planner
{
    // Rank only after an entire iteration. Never promote a line from an
    // interrupted layer, even if it appeared to win the game outright.
    internal static int[] Finalists(double[] values,int count) {
        int[] ranks=new int[values.Length];
        for(int i=0;i<ranks.Length;i++) ranks[i]=i;
        Array.Sort(ranks,(a,b)=>values[a]==values[b]?a.CompareTo(b):values[b].CompareTo(values[a]));
        Array.Resize(ref ranks,Math.Min(count,ranks.Length));
        return ranks;
    }

    sealed partial class Turn
    {
        // MAX and MIN choose a whole-turn policy. Each edge is a stratified
        // chance node over combat outcomes. Only complete depths may commit.
        int plies=1, starCuts, horizonNodes;
        long stop;
        sealed class OutOfTime : Exception { }
        void CheckTime() {
            if(clock.ElapsedMilliseconds>=stop) throw new OutOfTime();
        }
        static int SampleOdds(Outcome[] odds,ref Battlefield.Chance chance) {
            if(odds==null) return 0;
            double p=chance.Draw();
            foreach(var o in odds) if((p-=o.Probability)<=0) return o.Damage;
            return odds[odds.Length-1].Damage;
        }
        static Order[] Sequence(Plan plan) {
            var orders=new Order[plan.Board.Depth];
            for(var p=plan.Board;p.Move!=null;p=p.Parent) orders[p.Depth-1]=p.Move;
            return orders;
        }
        Battlefield.State Execute(Battlefield.State root,Order[] path,int sample,int count) {
            var b=root.Copy();
            var dice=new Battlefield.Chance(sample,count,turn);
            foreach(var m in path) {
                int i=map.Find(b,m.From);
                if(i<0 || b.Units[i].Side!=1) continue;
                int j=m.Target==0?-1:map.Find(b,m.Target);
                if(m.Target!=0 && j<0) continue;
                if(m.To!=m.From && map.Find(b,m.To)>=0) continue;
                map.Move(b,i,m.To);
                if(map.Arrived(b)) break;
                if(j<0) continue;
                b.Units[j].Hp-=SampleOdds(m.Hits,ref dice);
                b.Units[i].Hp-=SampleOdds(m.Loss,ref dice);
                map.FinishCombat(b,i,j);
                double terminal;
                if(map.Terminal(b,out terminal)) break;
            }
            if(map.Escaping) b.TurnsUsed++;
            return b;
        }

        double Expand(Battlefield.State parent,int side,int remaining) {
            CheckTime();
            horizonNodes++;
            double terminal;
            if(map.Terminal(parent,out terminal)) return terminal;
            if(remaining==0) return Stabilize(parent,side,limit>=900?2:1);
            if(side==map.First && parent.Phase+1>=map.Remaining)
                return map.Evaluate(parent,weights);
            var ready=parent.Copy();
            map.Begin(ready,side);
            double best=side>0 ? -501 : 501;
            int arms=Math.Min(limit>=900?5:3,1+map.ZoneCount*2);
            for(int option=0;option<arms;option++) {
                double sum=0;
                const int count=2;
                bool prune=false;
                for(int s=0;s<count;s++) {
                    CheckTime();
                    var b=ready.Copy();
                    map.Play(b,side,option,s,count,false);
                    sum+=Expect(b,-side,remaining-1);
                    // Star1 on the sampled chance distribution. The remaining
                    // probability mass is bounded even for a terminal result.
                    int left=count-s-1;
                    if(left>0 && option>0 && (side>0 ?
                       sum+left*500<=best*count : sum-left*500>=best*count)) {
                        starCuts++; prune=true; break;
                    }
                }
                if(!prune) best=side>0?Math.Max(best,sum/count):Math.Min(best,sum/count);
            }
            return best;
        }

        List<Plan> Alternatives(List<Plan> plans,Plan first,int width) {
            var candidates=new List<Plan>{first};
            var used=new HashSet<int>{first.Board.First.Id};
            foreach(var p in plans) {
                if(candidates.Count>=width) break;
                if(p.Score<first.Score-28 && !p.Board.First.Actor.Critical) continue;
                if(used.Add(p.Board.First.Id)) candidates.Add(p);
            }
            return candidates;
        }

        Plan LookAhead(List<Plan> plans,Plan best) {
            if(map==null || Expired() || map.Start.Count==0) return best;
            map.AssignZones(map.Start);
            bool battle=threats.Count>0 || moves.Exists(m=>m.Target!=0);
            var selected=Alternatives(plans,best,limit>900?9:6);
            if(selected.Count<2) return best;
            var paths=selected.ConvertAll(p=>Sequence(p));
            int maxDepth=battle ? (limit>900?6:5) : 3;
            stop=Math.Min(limit,clock.ElapsedMilliseconds+(battle ? (limit>=900?1350:260) : 18));
            var complete=selected.ConvertAll(p=>p.Score).ToArray();
            double initial=map.Evaluate(map.Start,weights);
            if(map.Contacts>0) stop=Math.Min(stop,limit*3/4);
            try {
                for(int depth=2;depth<=maxDepth;depth++) {
                    var iteration=new double[selected.Count];
                    Plan winner=best;
                    double high=double.NegativeInfinity;
                    for(int j=0;j<selected.Count;j++) {
                        var plan=selected[j];
                        int outcomes=plan.Board.Depth>0 && Array.Exists(paths[j],m=>m.Target>0)?3:1;
                        double value=0;
                        for(int n=0;n<outcomes;n++) {
                            CheckTime();
                            var b=Execute(map.Start,paths[j],n,outcomes);
                            value+=Expect(b,-1,depth-1);
                        }
                        double change=value/outcomes-initial;
                        // The tactical prior retains information about mission
                        // objectives and specials missing from the portable model.
                        double score=plan.Score+.34*change+(j==0?1.5:0);
                        iteration[j]=score;
                        if(score>high) { high=score; winner=plan; }
                    }
                    complete=iteration; best=winner; plies=depth;
                    // Require a reply and a counter-reply for every candidate
                    // before narrowing. Hidden contacts may reverse rankings:
                    // retain the full set until ISMCTS samples those worlds.
                    if(depth>=3 && depth<maxDepth && map.Contacts==0) {
                        int width=depth==3 ? 3 : 2;
                        if(selected.Count>width) {
                            var keep=Finalists(complete,width);
                            selected=new List<Plan>(Array.ConvertAll(keep,i=>selected[i]));
                            paths=new List<Order[]>(Array.ConvertAll(keep,i=>paths[i]));
                            complete=Array.ConvertAll(keep,i=>iteration[i]);
                        }
                    }
                }
            } catch(OutOfTime) { }
            return ExploreFog(selected,paths,best,complete);
        }
        string HorizonReport() {
            return map==null ? "" : " units="+map.Start.Count+" zones="+map.ZoneCount+
                " plies="+plies+" turns="+map.Plays+" nodes="+horizonNodes+" cuts="+starCuts+" extensions="+extensions+
                " contacts="+map.Contacts+" ismcts="+infoRuns+" info_nodes="+infoNodes+" reveals="+reveals+
                " hits="+hits+" reused="+reused;
        }
    }
}
