using System;
using System.Collections.Generic;

internal sealed partial class Battlefield
{
    // Generate Zobrist tokens on demand so large and modded HP values need
    // no global array. Include the unit index for search (move ordering),
    // omit it for recognizing a reordered engine snapshot.
    internal static ulong Token(ulong n) {
        unchecked {
            n+=0x9e3779b97f4a7c15UL;
            n=(n^(n>>30))*0xbf58476d1ce4e5b9UL;
            n=(n^(n>>27))*0x94d049bb133111ebUL;
            return n^(n>>31);
        }
    }
    internal ulong Hash(State b,bool observed=false) {
        unchecked {
            ulong h=Token((uint)(b.Phase*3+b.Side))^Token((ulong)(uint)b.Gold[0]<<32|(uint)b.Gold[1]);
            if(Escaping) {
                h^=Token((ulong)(uint)exit<<32|(uint)b.Units[courier].At);
                h^=Token(0xd2500000UL+(uint)(timed?Remaining:0)*2+(uint)(observed?0:b.TurnsUsed*65537));
            }
            for(int i=0;i<b.Count;i++) {
                var a=b.Units[i];
                if(observed && !a.Alive) continue;
                ulong x=(uint)a.At;
                x=x*4099+(uint)a.Hp;
                x=x*257+(uint)a.Flags;
                x=x*65537+(uint)a.Need;
                x=x*5+(uint)(a.Side+2);
                x=x*65537+(uint)(observed?a.Stats.Hp*31+a.Stats.Cost:i);
                h^=Token(x);
            }
            for(int i=0;i<b.Owner.Length;i++)
                h^=Token(0xe019dd2400000000UL+(uint)(Villages[i]*3+b.Owner[i]));
            if(observed) {
                h^=Token((ulong)Remaining<<32|(uint)(Schedule[0]+101));
                for(int i=0;i<terrain.Length;i++) h^=Token(0xb123000000000000UL+(uint)(i*997+terrain[i]));
            }
            return h;
        }
    }
}

static partial class Planner
{
    sealed partial class Turn
    {
        // Values are exact only for this decision's sampled model and depth.
        // Reuse only complete nodes, never a partial frontier or cutoff bound.
        readonly Dictionary<ulong,double> table=new Dictionary<ulong,double>();
        int hits,reused;
        double Expect(Battlefield.State parent,int side,int remaining) {
            CheckTime();
            ulong key=map.Hash(parent)^Battlefield.Token((ulong)(remaining*3+side+90));
            double answer;
            if(table.TryGetValue(key,out answer)) { hits++; return answer; }
            answer=Expand(parent,side,remaining);
            if(table.Count<16384) table[key]=answer;
            return answer;
        }
        sealed class History
        {
            internal int Turn,Seq;
            internal readonly HashSet<ulong> Outcomes=new HashSet<ulong>();
            internal readonly Dictionary<ulong,int> Visits=new Dictionary<ulong,int>();
        }
        [ThreadStatic] static History saved;
        History reuse;
        static ulong OrderKey(Order a) {
            return Battlefield.Token(unchecked(((ulong)a.From*1000003+(ulong)a.To)*1000003+(ulong)a.Target));
        }
        static ulong PathKey(Order[] path,int start) {
            ulong hash=0;
            for(int i=start;i<path.Length;i++) hash=unchecked(hash*1099511628211UL^OrderKey(path[i]));
            return hash;
        }
        void Resume() {
            var prior=saved;
            saved=null;
            if(map==null || prior==null || map.Sequence<=1 || prior.Seq+1!=map.Sequence ||
               prior.Turn!=turn || !prior.Outcomes.Contains(map.Hash(map.Start,true))) return;
            reuse=prior;
        }
        void Remember(Plan best,List<Plan> plans) {
            if(map==null || plies<2 || Expired()) return;
            var cache=new History{Turn=turn,Seq=map.Sequence};
            var prefix=new[]{best.Board.First};
            int outcomes=prefix[0].Target==0 ? 1 : 5;
            for(int i=0;i<outcomes;i++)
                cache.Outcomes.Add(map.Hash(Execute(map.Start,prefix,i,outcomes),true));
            foreach(var p in plans) {
                if(p.Board.First!=prefix[0] || p.Board.Depth<2) continue;
                var path=Sequence(p);
                int weight=1+Math.Min(12,p.Visits/12)+(p==best?5:0);
                ulong first=OrderKey(path[1]);
                int previous;
                cache.Visits.TryGetValue(first,out previous);
                cache.Visits[first]=Math.Max(previous,weight);
                cache.Visits[PathKey(path,1)]=weight;
                if(cache.Visits.Count>=128) break;
            }
            saved=cache;
        }
        void Warm(Branch b) {
            if(reuse==null) return;
            int n;
            if(!reuse.Visits.TryGetValue(PathKey(b.Path,0),out n)) return;
            // Seed the visits with the new board's score. A conditional
            // forecast from the previous action is never used as fact.
            b.Visits=n; b.Total=n*b.Plan.Score; reused++;
        }
    }
}
