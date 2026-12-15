using System;
using System.Collections.Generic;

// Search one enemy at a time. A state retains the distribution of damage
// dealt, capped at lethal HP. Roll forward only when the target survives.
// Only the opener is executed, then the engine supplies fresh simulations.
static partial class Planner
{
    const int Width=12, MaxHp=160;
    struct Outcome
    {
        public int Damage;
        public double Probability;
    }

    static Outcome[] ReadOdds(string text, int hp)
    {
        if (hp<1 || hp>MaxHp || text.Length==0) return null;
        var entries=text.Split('|');
        if (entries.Length>12) return null;
        var odds=new Outcome[entries.Length];
        int total=0;
        for (int i=0; i<entries.Length; i++) {
            var pair=entries[i].Split(':');
            int damage, weight;
            if (pair.Length!=2 || !int.TryParse(pair[0],out damage) || damage<0 || damage>hp ||
                !int.TryParse(pair[1],out weight) || weight<1 || weight>10000) return null;
            odds[i]=new Outcome { Damage=damage, Probability=weight };
            total+=weight;
        }
        if (Math.Abs(total-10000)>12) return null;
        for (int i=0; i<odds.Length; i++) odds[i].Probability/=total;
        return odds;
    }

    sealed class Volley
    {
        public Attack First;
        public int Mask, Count;
        public double Rank, Cost;
        public readonly int[] Sources=new int[6];
        public readonly double[] Mass=new double[MaxHp+1];

        public bool Allows(Attack a)
        {
            if ((Mask & a.Slot)!=0) return false;
            for (int i=0; i<Count; i++) if (Sources[i]==a.Source) return false;
            return true;
        }

        public double Extend(Volley previous, Attack a)
        {
            int hp=a.Hp;
            Count=previous.Count+1;
            Array.Copy(previous.Sources,Sources,previous.Count);
            Sources[Count-1]=a.Source;
            Mask=previous.Mask | a.Slot;
            First=previous.First ?? a;
            Array.Clear(Mass,0,hp+1);
            Mass[hp]=previous.Mass[hp];
            double mean=hp*Mass[hp];
            for (int i=0; i<hp; i++) {
                if (previous.Mass[i]==0) continue;
                foreach (var o in a.Odds) {
                    int next=Math.Min(hp,i+o.Damage);
                    double p=previous.Mass[i]*o.Probability;
                    Mass[next]+=p;
                    mean+=next*p;
                }
            }

            // A second strike only costs a unit's action if still needed.
            // Unfavourable exchanges and exposed follow-ups are expensive.
            Cost=previous.Cost;
            if (Count>1) Cost+=(1-previous.Mass[hp])*
                (1.1+.45*Math.Max(0,a.Damage-a.Score)+.16*a.Isolated);
            double kill=Mass[hp];
            double score=First.Score-First.Isolated*(1-.94*kill)-Cost;
            score+=20*(kill-First.Kill);
            if (a.Leader) score+=First.Isolated*.45+135*kill;
            // Partial progress matters for pruning but not for committing
            // to another attack that fails to improve the kill chance.
            Rank=score+.65*mean;
            return score;
        }
    }

    // Reuse both frontiers and a scratch node for all targets of a decision.
    sealed class Beam
    {
        readonly Volley[] nodes=new Volley[2*Width+1];
        int remaining=12000;
        public Beam()
        {
            for (int i=0; i<nodes.Length; i++) nodes[i]=new Volley();
        }

        public void Search(List<Attack> row, int slots, ref double best, ref int chosen, double[] scores)
        {
            int current=0, next=Width, count=1;
            var start=nodes[current];
            start.Count=start.Mask=0;
            start.First=null;
            start.Cost=0;
            Array.Clear(start.Mass,0,start.Mass.Length);
            start.Mass[0]=1;
            for (int depth=0; depth<slots && count>0; depth++) {
                int kept=0;
                for (int i=0; i<count; i++) {
                    var parent=nodes[current+i];
                    foreach (var a in row) {
                        if (!parent.Allows(a)) continue;
                        // Bound deeper exploration. Still consider every
                        // legal opening, even on crowded campaign boards.
                        if (depth>0 && --remaining<0) return;
                        var node=nodes[2*Width];
                        double score=node.Extend(parent,a);
                        if (scores!=null && (depth==0 || score>scores[node.First.Id])) scores[node.First.Id]=score;
                        if (score>best) { best=score; chosen=node.First.Id; }
                        if (node.Mass[a.Hp]>.9999 || depth+1==slots) continue;
                        if (kept==Width && node.Rank<=nodes[next+Width-1].Rank) continue;
                        if (kept<Width) kept++;
                        int j=next+kept-1;
                        nodes[2*Width]=nodes[j];
                        while (j>next && nodes[j-1].Rank<node.Rank) {
                            nodes[j]=nodes[j-1];
                            j--;
                        }
                        nodes[j]=node;
                    }
                }
                count=kept;
                next=current;
                current=Width-current;
            }
        }
    }
}
