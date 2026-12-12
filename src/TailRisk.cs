using System;

static partial class Planner
{
    // Upper-tail CVaR of squared fractional HP loss. Split the boundary
    // probability bin instead of rounding away rare lethal outcomes.
    internal static double CriticalTail(double[] mass,double alpha) {
        int hp=mass.Length-1;
        double sum=0,left=alpha;
        for(int i=hp;i>0 && left>0;i--) {
            double take=Math.Min(left,mass[i]);
            double ratio=(double)i/hp;
            sum+=take*ratio*ratio;
            left-=take;
        }
        return sum/alpha;
    }

    // Expected material loss is already in the position score. Charge only
    // the excess tail risk, which is zero for deterministic damage.
    static double TailPremium(double[] mass) {
        return CriticalTail(mass,.05)-CriticalTail(mass,1);
    }

    sealed partial class Turn
    {
        int extensions;
        double Stabilize(Battlefield.State state,int side,int extra) {
            CheckTime();
            double stand=map.Evaluate(state,weights);
            if(extra==0 || Math.Abs(stand)>=500 || (side==map.First && state.Phase+1>=map.Remaining) ||
               !map.Unstable(state,side)) return stand;
            extensions++;
            var ready=state.Copy();
            map.Begin(ready,side);
            double value=0;
            for(int i=0;i<2;i++) {
                var child=ready.Copy();
                int acted=map.Play(child,side,1,i,2,true);
                value+=acted==0?stand:Stabilize(child,-side,extra-1);
            }
            return side==1?Math.Max(stand,value*.5):Math.Min(stand,value*.5);
        }
    }
}

internal sealed partial class Battlefield
{
    internal bool Unstable(State b,int side) {
        for(int i=0;i<b.Count;i++) {
            var u=b.Units[i];
            if(u.Side!=side || !u.Alive) continue;
            for(int j=0;j<b.Count;j++) {
                var t=b.Units[j];
                if(!t.Alive || t.Side!=-side || Distance(u.At,t.At)>u.Stats.Speed+1) continue;
                if(t.Important || t.Hp*2<=t.Stats.Hp || u.Need>0 && u.Need<=8*t.Stats.Level) return true;
            }
        }
        return false;
    }
}
