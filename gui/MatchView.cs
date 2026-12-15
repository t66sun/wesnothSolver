using System;
using System.Collections.Generic;
using System.Threading;

// The engine thread only replaces a pair of immutable strings. The UI samples
// the latest values, so minimising the window never queues a backlog of frames.
internal sealed class MatchView
{
    internal struct Unit { internal int X,Y; internal bool Enemy,Leader; }
    internal readonly List<Unit> Units=new List<Unit>();
    internal int Faction,Turn,Gold,Villages,EnemyVillages,Allies,Steps,Millis,Budget;
    internal string Result;
    internal bool TimedOut;
    string board,step;

    internal void Receive(string line)
    {
        if(line[2]=='@') Interlocked.Exchange(ref board,line);
        else Interlocked.Exchange(ref step,line);
    }

    internal bool Refresh()
    {
        string snapshot=Interlocked.Exchange(ref board,null);
        string decision=Interlocked.Exchange(ref step,null);
        if(decision!=null) {
            string[] f=decision.Split(' ');
            Steps=int.Parse(f[1]); Millis=int.Parse(f[2]); Budget=int.Parse(f[3]);
        }
        if(snapshot!=null) {
            string[] f=snapshot.Split(' ');
            Turn=int.Parse(f[1]); Gold=int.Parse(f[2]);
            Villages=int.Parse(f[3]); EnemyVillages=int.Parse(f[4]);
            Units.Clear();
            Allies=0;
            for(int i=5;i<f.Length;i++) {
                var p=f[i].Split(',');
                var unit=new Unit { Enemy=p[0]=="2", X=int.Parse(p[1]), Y=int.Parse(p[2]), Leader=p[3]=="1" };
                Units.Add(unit);
                if(!unit.Enemy) Allies++;
            }
        }
        return snapshot!=null || decision!=null;
    }
}
