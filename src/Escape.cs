using System;
using System.Collections.Generic;

internal sealed partial class Battlefield
{
    // Bind to a stable troop index. Coordinates change as the plan plays out.
    readonly int courier=-1,exit;
    readonly bool timed;
    int[] travel;
    internal bool Escaping { get { return courier>=0; } }
    internal bool Arrived(State b) {
        return Escaping && b.Units[courier].Alive && b.Units[courier].At==exit;
    }

    // Reverse shortest paths charge the terrain being entered. Ignore traffic
    // and ZoC here: a temporarily blocked road can still be cleared by escorts.
    void BuildRoute(Type unit) {
        travel=new int[terrain.Length];
        for(int i=0;i<travel.Length;i++) travel[i]=int.MaxValue;
        var open=new Queue<int>();
        var pending=new bool[travel.Length];
        int end=Cell(exit);
        travel[end]=0; open.Enqueue(end);
        while(open.Count>0) {
            int cell=open.Dequeue();
            pending[cell]=false;
            int step=Math.Max(1,unit.Move[terrain[cell]-1]);
            if(step>unit.Speed) continue;
            int cost=travel[cell]+step;
            foreach(int k in near[cell]) {
                int n=Cell(k);
                if(cost>=travel[n]) continue;
                travel[n]=cost;
                if(!pending[n]) { pending[n]=true; open.Enqueue(n); }
            }
        }
    }
    internal int Travel(int k) {
        int cost=travel[Cell(k)];
        return cost==int.MaxValue ? Distance(k,exit) : cost;
    }
    double EscapeValue(State b,double material) {
        var u=b.Units[courier];
        int need=Travel(u.At), advance=Travel(Start.Units[courier].At)-need;
        int spare=timed ? (Remaining-b.TurnsUsed)*u.Stats.Speed-need : 100;
        // A longer route on the visible map is a warning, not a proof of loss.
        double risk=spare<0 ? 195+Math.Min(85,-spare*9) : Math.Max(0,12-spare)*3;
        return .13*material+advance*9-risk-45*(1-(double)u.Hp/u.Stats.Hp);
    }
}
