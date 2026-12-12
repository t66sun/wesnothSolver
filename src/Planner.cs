using System;
using System.Collections.Generic;
using System.Linq;

static partial class Planner
{
    sealed class Attack
    {
        public int Id, Source, Slot, Hp;
        public double Score, Damage, Kill, Isolated;
        public bool Leader;
        public Outcome[] Odds;
    }

    // For each proposed opening strike, estimate the damage available from the
    // remaining units. There are at most six distinct hexes around a target.
    // The bitmask prevents counting the same attacking slot or unit twice.
    static double FollowUp(Attack first, List<Attack[]> groups, int size, double[] dp)
    {
        for(int i=0;i<size;i++) dp[i]=-10000;
        dp[first.Slot]=0;
        double best=0;
        foreach(var group in groups) {
            if(group[0].Source==first.Source) continue;
            for(int mask=size-1;mask>=0;mask--) {
                if(dp[mask]<0) continue;
                foreach(var a in group) {
                    if((a.Slot & mask)!=0) continue;
                    double discounted=a.Damage;
                    if(!first.Leader) discounted*=Math.Max(.1,Math.Min(1,1+a.Score*.045));
                    double v=dp[mask]+discounted;
                    int next=mask|a.Slot;
                    if(v>dp[next]) dp[next]=v;
                    if(v>best) best=v;
                }
            }
        }
        return best;
    }

    public static int Choose(string message)
    {
        int index=0, chosen=0;
        double best=0;
        var targets=new Dictionary<int,List<Attack>>();
        foreach(var text in message.Split(';')) {
            if(text.Length==0) continue;
            index++;
            var fields=text.Split(',');
            double score=int.Parse(fields[0])/100.0;
            if(fields.Length==1) {
                if(score>best) {chosen=index;best=score;}
                continue;
            }
            int target=int.Parse(fields[3]);
            List<Attack> row;
            if(!targets.TryGetValue(target,out row)) targets.Add(target,row=new List<Attack>());
            int hp=int.Parse(fields[4]);
            row.Add(new Attack {Id=index, Score=score, Source=int.Parse(fields[1]),Slot=int.Parse(fields[2]),
                Hp=hp,Odds=fields.Length==10 ? ReadOdds(fields[9],hp) : null,
                Leader=fields[5]=="1",Damage=int.Parse(fields[6])/100.0,Kill=int.Parse(fields[7])/1000.0, Isolated=int.Parse(fields[8])/100.0});
        }
        Beam beam=null;
        foreach(var row in targets.Values) {
            var cells=row.Select(a=>a.Slot).Distinct().ToList();
            if(cells.Count>6) throw new InvalidOperationException("Invalid adjacency");
            foreach(var a in row) a.Slot=1<<cells.IndexOf(a.Slot);
            if(row.TrueForAll(a=>a.Odds!=null && a.Hp==row[0].Hp)) {
                if(beam==null) beam=new Beam();
                beam.Search(row,cells.Count,ref best,ref chosen);
                continue;
            }
            var groups=row.GroupBy(a=>a.Source).Select(g=>g.ToArray()).ToList();
            int size=1<<cells.Count;
            var dp=new double[size];
            foreach(var a in row) {
                double extra=FollowUp(a,groups,size,dp);
                double finish=Math.Min(1.0,Math.Max(0,(a.Damage+extra)/a.Hp-.42)*1.6);
                double score=a.Score+finish*(1-a.Kill)*14-a.Isolated*(1-finish*.94);
                if(a.Leader) score+=a.Isolated*.45;
                if(a.Leader) score+=finish*finish*110;
                if(score>best) {best=score;chosen=a.Id;}
            }
        }
        return chosen;
    }
}
