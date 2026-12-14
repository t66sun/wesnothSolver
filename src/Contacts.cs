using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class Track
{
    internal int Last,At,Origin,Speed;
    internal Piece Unit;
    internal Dictionary<int,double> Points=new Dictionary<int,double>();
}

internal sealed partial class Decision
{
    readonly List<Track> contacts=new List<Track>();
    static void Accumulate(Dictionary<int,double> mass,int key,double weight) {
        double old;
        mass.TryGetValue(key,out old);
        mass[key]=old+weight;
    }
    void Spread(Track track,int origin,double weight,Dictionary<int,double> output) {
        Cell start=b.Hex(origin);
        if(start==null) return;
        var buckets=new List<Cell>[track.Speed+1];
        buckets[0]=new List<Cell>{start};
        var costs=new Dictionary<Cell,int>{{start,0}};
        for(int i=0;i<=track.Speed;i++) {
            if(buckets[i]==null) continue;
            foreach(var h in buckets[i]) if(costs[h]==i) {
                foreach(var n in h.Near) {
                    int old;
                    if(n.Terrain>=track.Unit.Move.Length) continue;
                    int j=i+Math.Max(1,track.Unit.Step(n));
                    if(j>track.Speed || (costs.TryGetValue(n,out old) && j>=old)) continue;
                    if(buckets[j]==null) buckets[j]=new List<Cell>();
                    buckets[j].Add(n);
                    costs[n]=j;
                }
            }
        }
        var likelihood=new Dictionary<int,double>();
        double total=0;
        foreach(var h in costs.Keys) {
            double w=1+(h.Village?1:0)+(home!=null && Dist(h,home)<Dist(start,home)?.6:0);
            likelihood[h.Key]=w;
            total+=w;
        }
        foreach(var p in likelihood) Accumulate(output,p.Key,weight*p.Value/total);
    }
    static Dictionary<int,double> Sample(IEnumerable<int> keys,Dictionary<int,double> points,double total,int n) {
        double acc=0;
        int index=0;
        var result=new Dictionary<int,double>();
        foreach(int k in keys) {
            double p;
            if(!points.TryGetValue(k,out p)) continue;
            acc+=p/total;
            while(index<n && (index+.5)/n<=acc) {
                Accumulate(result,k,1.0/n);
                index++;
            }
        }
        return result;
    }
    void Remember() {
        var visible=new HashSet<string>();
        var tracks=session.Tracks;
        foreach(var e in b.Enemies) {
            visible.Add(e.Id);
            Track t;
            if(!tracks.TryGetValue(e.Id,out t) || t.Last!=b.Turn || t.Origin!=e.At.Key || t.Unit.Hp!=e.Hp) {
                // Keep a profile, never the observation graph or a live unit reference.
                var copy=new Piece{Hp=e.Hp,Max=e.Max,Cost=e.Cost,Speed=e.Speed,Level=e.Level,Align=e.Align,
                    Need=e.Need,Leader=e.Leader,Poison=e.Poison,Slow=e.Slow,Heals=e.Heals,Skirmish=e.Skirmish,
                    Regen=e.Regen,Move=e.Move,Defense=e.Defense,Res=e.Res};
                copy.Weapons.AddRange(e.Weapons);
                tracks[e.Id]=new Track{Unit=copy,Origin=e.At.Key,Last=b.Turn,At=b.Turn,Speed=Math.Min(14,e.Speed),
                    Points=new Dictionary<int,double>{{e.At.Key,1}}};
            }
        }
        foreach(var pair in tracks.ToArray()) {
            var t=pair.Value;
            int age=b.Turn-t.Last;
            if(age>3 || age<0) { tracks.Remove(pair.Key); continue; }
            if(visible.Contains(pair.Key) || Expired) continue;
            if(age==0) {
                Cell old=b.Hex(t.Origin);
                if(old==null || !old.Hidden) tracks.Remove(pair.Key);
                continue;
            }
            if(b.Turn>t.At) {
                var output=new Dictionary<int,double>();
                foreach(var p in t.Points) Spread(t,p.Key,p.Value,output);
                t.Points=output; t.At=b.Turn;
            }
            var keys=t.Points.Keys.Where(k=>b.Hex(k)!=null && b.Map[k].Hidden && b.Map[k].Unit==null).OrderBy(k=>k).ToArray();
            double total=keys.Sum(k=>t.Points[k]);
            if(total==0) { tracks.Remove(pair.Key); continue; }
            t.Points=Sample(keys,t.Points,total,128);
            if(Unseen<12) contacts.Add(t);
            double confidence=Math.Pow(.76,age);
            reserve+=confidence*t.Unit.Worth;
            if(Unseen++>=24) continue;
            foreach(var p in Sample(keys,t.Points,1,16)) {
                var h=b.Map[p.Key];
                int r=t.Speed+1;
                for(int x=h.Key/1000-r;x<=h.Key/1000+r;x++)
                    for(int y=h.Key%1000-r;y<=h.Key%1000+r;y++) {
                        var n=b.Hex(x*1000+y);
                        if(n!=null && Dist(h,n)<=r) n.Haze+=p.Value*confidence*Math.Min(12,t.Unit.Worth*.55);
                    }
            }
        }
    }
}
