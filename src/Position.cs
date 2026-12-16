using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

// Side-relative observations only. A missing tile is shrouded, an empty
// fogged tile says nothing about the actual occupants of that hex.
internal sealed class Cell
{
    internal int Key, Terrain, Owner;
    internal bool Keep, Castle, Village, Hidden;
    internal Piece Unit;
    internal readonly List<Cell> Near=new List<Cell>(6);
    internal readonly List<Piece> Threats=new List<Piece>();
    internal double Haze;
    internal bool Threat { get { return Threats.Count!=0; } }
}

internal sealed class Arm
{
    internal int Damage, Count, Kind, Accuracy;
    internal bool Ranged;
    internal bool Slow { get; set; }
    internal bool Poison { get; set; }
    internal bool Drain { get; set; }
    internal bool First { get; set; }
    internal bool Charge { get; set; }
    internal bool Backstab { get; set; }
    internal bool Berserk { get; set; }
    internal bool Swarm { get; set; }
    internal double Power;
    internal bool Magical;
}

internal sealed class Piece
{
    internal string Type,Id,Name;
    internal Cell At;
    internal int Side,Hp,Max,Moves,Speed,Attacks,Level,Cost,Xp,Need,Align,ObservationOrder;
    internal bool Leader,Hero,Fixed,Poison,Slow,Heals,Skirmish,Regen,Statue,Protected,Guarding,AfterWrap;
    internal int[] Res,Move,Defense;
    internal readonly List<Arm> Weapons=new List<Arm>();
    internal readonly List<Cell> Reach=new List<Cell>();
    internal readonly HashSet<Cell> Entries=new HashSet<Cell>();
    internal bool Own { get { return Side==1 && !Statue; } }
    internal bool Enemy { get { return Side==-1 && !Statue; } }
    internal bool Critical { get { return Protected || Leader; } }
    internal int Def(Cell h) { return Defense[h.Terrain]; }
    internal int Step(Cell h) { return Move[h.Terrain]; }
    internal double Resist(Arm w) { return 1-Res[w.Kind]/100.0; }
    internal int Bonus(int tod) { return Align==2 ? -Math.Abs(tod) : Align*tod; }
    internal double Worth { get { return Cost*(.42+.58*Hp/Max); } }
}

internal sealed class Hire
{
    internal string Type,Id;
    internal int Index,Cost,Hp,Level,Xp,MaxXp,Recall;
}
internal sealed class Order
{
    internal Hire Hire;
    internal Piece Actor,Target;
    internal Cell To,Goal;
    internal int Weapon;
    internal double Damage,Kill,Isolated,Score,Rating,Other,Full;
    internal string Odds,LossOdds;
    internal string Encode() {
        return Hire!=null ? "H,"+Hire.Index+","+To.Key :
            "M,"+Actor.At.Key+","+To.Key+","+(Target==null?0:Target.At.Key)+","+Weapon;
    }
}

internal sealed class Route
{
    internal double Cost;
    internal Cell[] Steps; // excludes source
}
internal sealed class Effects
{
    internal double Average,Slowed,Poisoned;
    internal Dictionary<int,double> Hp=new Dictionary<int,double>();
    internal double Death { get { double p; return Hp.TryGetValue(0,out p)?p:0; } }
}
internal sealed class Combat
{
    internal Effects Attacker,Defender;
}

// Native clients batch requests for expensive rule queries. The save
// reader implements these same queries offline, without ranking orders.
internal interface IGameRules
{
    bool Legal(Hire hire,Cell h);
    Route Path(Piece a,Cell goal,int[] costs);
    Combat Simulate(Piece a,Cell h,Piece e,int weapon);
    bool Pending { get; }
}
internal sealed class Position
{
    internal int Width,Height,Side,Turn,Gold,Last,Tod,NextTod,Spawn,BaseIncome,VillageGold,Support,Limit,Elapsed,Sequence;
    internal int[] Cycle;
    internal int SetupMs { get; set; }
    internal bool Campaign,Fog,Shroud,ReserveFinish,Baseline,Rollout,SplitRound;
    internal string Scenario="",Objectives="";
    internal int Signpost;
    internal readonly Stopwatch Clock=Stopwatch.StartNew();
    internal int Used { get { return Elapsed+(int)Clock.ElapsedMilliseconds; } }
    internal readonly Dictionary<int,Cell> Map=new Dictionary<int,Cell>();
    internal readonly List<Cell> Tiles=new List<Cell>(), Villages=new List<Cell>(), Keeps=new List<Cell>();
    internal readonly List<Piece> Units=new List<Piece>(), Ours=new List<Piece>(), Enemies=new List<Piece>(), Ready=new List<Piece>();
    internal readonly List<Hire> Roster=new List<Hire>();
    internal int Count,Theirs;
    internal Cell Hex(int key) {
        Cell h;
        return Map.TryGetValue(key,out h)?h:null;
    }
    internal void Add(int key,int terrain,bool keep,bool castle,bool village,bool hidden) {
        var h=new Cell{Key=key,Terrain=terrain,Keep=keep,Castle=castle||keep,Village=village,Hidden=hidden};
        Map.Add(key,h);
        Tiles.Add(h);
        if(village) Villages.Add(h);
        if(keep) Keeps.Add(h);
    }
    internal void Connect() {
        int[] odd={-1,1,-1000,1000,-1001,999},even={-1,1,-1000,1000,-999,1001};
        foreach(var h in Tiles)
            foreach(int d in (h.Key/1000%2==1?odd:even)) {
                Cell n=Hex(h.Key+d);
                if(n!=null) h.Near.Add(n);
            }
    }
    internal void Place(Piece a) {
        Units.Add(a);
        a.At.Unit=a;
        if(a.Own) {
            Ours.Add(a);
            if(a.Moves>0 || a.Attacks>0) Ready.Add(a);
        } else if(a.Enemy) Enemies.Add(a);
    }
}
