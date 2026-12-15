using System;
using System.Collections.Generic;

internal sealed partial class Battlefield
{
    const int Hidden=128;
    sealed class Contact {
        public Troop Unit;
        public int[] Samples;
        public int Age;
    }
    readonly List<Contact> contacts=new List<Contact>();
    internal int Contacts { get { return contacts.Count; } }
    void Remember(string[] f) {
        var unit=ReadUnit(f);
        unit.Flags|=Hidden;
        contacts.Add(new Contact{Unit=unit,Age=int.Parse(f[20]),Samples=Numbers(f[21])});
    }

    // Draw one non-colliding assignment from the saved sighting densities.
    // A contact can have died or moved away since it left sight.
    internal State Draw(uint seed) {
        var b=Start.Copy();
        seed=seed==0?1:seed;
        for(int i=0;i<contacts.Count && b.Count<b.Units.Length;i++) {
            var track=contacts[i];
            seed=Scramble(seed);
            if(track.Age>1 && seed%100>=100-18*(track.Age-1)) continue;
            int mass=0;
            var a=track.Unit;
            foreach(int ticket in track.Samples) {
                int k=ticket/1000,w=ticket%1000;
                if(!Known(k) || Find(b,k)>=0 || w<=0) continue;
                mass+=w;
                seed=Scramble(seed);
                if(seed%(uint)mass<w) a.At=k;
            }
            if(mass>0) b.Units[b.Count++]=a;
        }
        return b;
    }
    static uint Scramble(uint x) { x^=x<<13; x^=x>>17; x^=x<<5; return x; }

    // Observations are keyed after recon, not by the determinization seed.
    // Invisible contacts never enter the acting player's decision key.
    internal ulong Observation(State b,int side) {
        ulong h=(ulong)(17+b.Phase*3+side);
        for(int i=0;i<b.Count;i++) {
            var a=b.Units[i];
            if(!a.Alive || (a.Side!=side && (a.Flags&Hidden)!=0)) continue;
            h=unchecked((h^(uint)(a.At*257+a.Hp*3+a.Side))*1099511628211UL);
        }
        for(int v=0;v<b.Owner.Length;v++) h=unchecked(h*1099511628211UL+(uint)(b.Owner[v]+1));
        return h;
    }

    internal double Reveal(State b) {
        double value=0;
        for(int i=0;i<b.Count;i++) {
            var enemy=b.Units[i];
            if(!enemy.Alive || (enemy.Flags&Hidden)==0) continue;
            for(int j=0;j<b.Count;j++) {
                var scout=b.Units[j];
                if(scout.Side!=1 || !scout.Alive || Distance(enemy.At,scout.At)>Math.Min(6,Math.Max(1,scout.Stats.Speed-1))) continue;
                b.Units[i].Flags&=~Hidden;
                value+=enemy.Important?4:1.75;
                break;
            }
        }
        return Math.Min(6,value);
    }
}

static partial class Planner
{
    sealed partial class Turn
    {
        sealed class Information
        {
            public double[] Value;
            public int[] Visits;
            public int Total;
            public Information(int count) { Value=new double[count]; Visits=new int[count]; }
            public int Select(int side) {
                int best=0;
                double high=double.NegativeInfinity;
                double explore=14*Math.Sqrt(2*Math.Log(Total+1));
                for(int i=0;i<Value.Length;i++) {
                    if(Visits[i]==0) return i;
                    double score=side*Value[i]/Visits[i]+explore/Math.Sqrt(Visits[i]);
                    if(score>high) { high=score; best=i; }
                }
                return best;
            }
            public void BackUp(int i,double v) { Value[i]+=v; Visits[i]++; Total++; }
        }

        int infoRuns,infoNodes,reveals;
        // Single observer ISMCTS. The root and our next-turn statistics
        // are shared across indistinguishable worlds. MIN sees its troops.
        Plan ExploreFog(List<Plan> roots,List<Order[]> paths,Plan prior,double[] values) {
            if(map.Contacts==0 || Expired()) return prior;
            var tree=new Dictionary<ulong,Information>();
            var root=new Information(roots.Count);
            int runs=limit>=900?1024:320;
            long end=Math.Min(limit-3,clock.ElapsedMilliseconds+(limit>=900?260:60));
            for(int r=0;r<runs && clock.ElapsedMilliseconds<end;r++) {
                int choice=root.Select(1);
                uint seed=unchecked((uint)(0x9e3779b9u*(r+1)+turn));
                var deal=map.Draw(seed);
                var b=Execute(deal,paths[choice],r%17,17);
                double scout=map.Reveal(b);
                if(scout>0) reveals++;
                map.AssignZones(b);
                Information min=null,max=null;
                int response=0,reply=0;
                for(int side=-1;side<=1;side+=2) {
                    double outcome;
                    if(map.Terminal(b,out outcome) || (side==map.First && b.Phase+1>=map.Remaining)) break;
                    map.Begin(b,side);
                    ulong key=map.Observation(b,side);
                    Information actions;
                    if(!tree.TryGetValue(key,out actions)) tree.Add(key,actions=new Information(3));
                    int selected=actions.Select(side);
                    if(side<0) { min=actions; response=selected; }
                    else { max=actions; reply=selected; }
                    map.Play(b,side,selected,(r+(side+1)*3)%17,17,false);
                    if(side<0) map.Reveal(b);
                }
                double delta=map.Evaluate(b,weights)-map.Evaluate(deal,weights);
                double value=roots[choice].Score+.34*delta+scout*weights[5];
                if(min!=null) min.BackUp(response,value);
                if(max!=null) max.BackUp(reply,value);
                root.BackUp(choice,value);
                infoRuns++;
            }
            infoNodes=tree.Count;
            if(root.Total<roots.Count*2) return prior;
            int pick=0;
            double best=double.NegativeInfinity;
            for(int i=0;i<roots.Count;i++) {
                double v=(root.Value[i]+16*values[i])/(root.Visits[i]+16);
                double score=.55*values[i]+.45*v;
                if(score>best) { best=score; pick=i; }
            }
            return roots[pick];
        }
    }
}
