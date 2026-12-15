using System;
using System.Collections.Generic;

// A private, side-visible planning board. Hex keys match the engine wire
// format. Map geometry and type tables are shared. All mutable state is copied.
internal sealed partial class Battlefield
{
    internal const int Leader=1, Hero=2, Poison=4, Slow=8, Heals=16, Skirmish=32, Regenerates=64;
    internal struct Weapon
    {
        internal int Power,Count,Accuracy,Kind;
    }
    internal sealed class Type
    {
        internal int Hp,Cost,Level,Speed,Alignment;
        internal int[] Move,Defense,Resistance;
        internal Weapon Melee,Ranged;
    }
    internal struct Troop
    {
        internal Type Stats;
        internal int At,Side,Hp,Flags,Need;
        internal bool Important { get { return (Flags&(Leader|Hero))!=0; } }
        internal bool Alive { get { return Hp>0; } }
    }
    internal sealed class State
    {
        internal Troop[] Units;
        internal int[] Owner,Gold;
        internal int Count,Phase,Side,TurnsUsed;
        internal State Copy() {
            return new State {Units=(Troop[])Units.Clone(),Gold=(int[])Gold.Clone(),
                Owner=(int[])Owner.Clone(),Count=Count,Phase=Phase,Side=Side,TurnsUsed=TurnsUsed};
        }
    }

    internal readonly State Start;
    internal readonly int Remaining;
    internal readonly int[] Schedule;
    internal readonly int[] Villages,Keeps;
    readonly int height,first,baseIncome,villageGold,support;
    internal int First { get { return first; } }
    internal readonly int Sequence;
    readonly int[] terrain,village;
    readonly int[][] near;
    readonly bool[] castle,keep;
    readonly Type[] recruit=new Type[2];
    internal static int Index(int side) { return side==1 ? 0 : 1; }
    int Cell(int k) { return (k/1000-1)*height+k%1000-1; }
    bool Known(int k) { return k>=1001 && k%1000>0 && k%1000<=height && Cell(k)<terrain.Length && terrain[Cell(k)]>0; }
    static int[] Numbers(string text) { return Array.ConvertAll(text.Split('|'),int.Parse); }
    internal static int Distance(int a,int b) {
        int x=a/1000,y=b/1000;
        int q=x-y,r=a%1000-(x-1)/2-b%1000+(y-1)/2;
        return Math.Max(Math.Abs(q),Math.Max(Math.Abs(r),Math.Abs(q+r)));
    }
    static Weapon ReadWeapon(string[] a,int i) {
        int code=int.Parse(a[i+2]);
        return new Weapon{Power=int.Parse(a[i]),Count=Math.Min(32,int.Parse(a[i+1])),Accuracy=code%100,Kind=code/100};
    }
    internal static Troop ReadUnit(string[] f) {
        var t=new Type{Hp=int.Parse(f[4]),Cost=int.Parse(f[5]),Level=int.Parse(f[6]),Speed=Math.Min(16,int.Parse(f[7])),
            Alignment=int.Parse(f[8]),Melee=ReadWeapon(f,11),Ranged=ReadWeapon(f,14),Resistance=Numbers(f[17]),
            Move=Numbers(f[18]),Defense=Numbers(f[19])};
        return new Troop{Stats=t,At=int.Parse(f[1]),Side=int.Parse(f[2]),Hp=int.Parse(f[3]),
            Flags=int.Parse(f[9]),Need=int.Parse(f[10])};
    }
    internal Battlefield(string wire) {
        var rows=wire.Split(';');
        string[] h=rows[0].Split(',');
        Sequence=h.Length>9 ? int.Parse(h[9]) : 1;
        support=h.Length>10 ? int.Parse(h[10]) : 1;
        height=int.Parse(h[1]); first=int.Parse(h[2]); baseIncome=int.Parse(h[5]);
        villageGold=int.Parse(h[6]); Remaining=int.Parse(h[7]); Schedule=Numbers(h[8]);
        terrain=Numbers(rows[1].Split(',')[1]);
        if(height<=0 || terrain.Length!=int.Parse(h[0])*height || terrain.Length>16000)
            throw new FormatException("Invalid known map");
        int size=terrain.Length;
        near=new int[size][]; village=new int[size]; castle=new bool[size]; keep=new bool[size];
        for(int i=0;i<size;i++) {
            if(terrain[i]==0) continue;
            int x=i/height+1, k=x*1000+i%height+1;
            int d=x%2==1?-1:1;
            var adj=new List<int>(6);
            foreach(int step in new[]{-1,1,-1000,1000,d-1000,d+1000})
                if(Known(k+step)) adj.Add(k+step);
            near[i]=adj.ToArray();
        }
        int runner=0;
        var troops=new List<Troop>();
        var towns=new List<int>(); var owners=new List<int>(); var forts=new List<int>();
        for(int i=2;i<rows.Length;i++) {
            if(rows[i].Length==0) continue;
            var f=rows[i].Split(',');
            int key=int.Parse(f[1]);
            if(f[0]=="2") {
                if(!Known(key)) continue;
                int at=Cell(key);
                if(f[2]=="1") {
                    towns.Add(key); owners.Add(int.Parse(f[3])); village[at]=towns.Count;
                } else {
                    castle[at]=true;
                    if(f[2]=="3") { keep[at]=true; forts.Add(key); }
                }
            } else if(f[0]=="5") {
                runner=key; exit=int.Parse(f[2]); timed=f[3]=="1";
            } else if(f[0]=="4") {
                Remember(f);
            } else if(f[0]=="3") {
                var unit=ReadUnit(f);
                if(!Known(key)) throw new FormatException("Unit outside known terrain");
                troops.Add(unit);
                // Approximate future reinforcements using observed line troops
                // only. Never inspect the opposing recruit list or treasury.
                int side=Index(unit.Side);
                if(unit.Side!=0 && !unit.Important && unit.Stats.Level<=1 && unit.Stats.Cost>0 &&
                   (recruit[side]==null || unit.Stats.Cost<recruit[side].Cost)) recruit[side]=unit.Stats;
            }
        }
        Villages=towns.ToArray(); Keeps=forts.ToArray();
        Start=new State{Side=1,Units=new Troop[troops.Count+48],Count=troops.Count,
            Owner=owners.ToArray(),Gold=new[]{int.Parse(h[3]),int.Parse(h[4])}};
        troops.CopyTo(Start.Units);
        if(runner!=0) {
            courier=Find(Start,runner);
            if(courier<0 || Start.Units[courier].Side!=1 || !Known(exit))
                throw new FormatException("Invalid escape objective");
            BuildRoute(Start.Units[courier].Stats);
        }
    }
    internal int Bonus(State b,Troop u) {
        int tod=Schedule[Math.Min(Schedule.Length-1,b.Phase)];
        return u.Stats.Alignment==2 ? -Math.Abs(tod) : u.Stats.Alignment*tod;
    }
    internal int Find(State b,int k) {
        for(int i=0;i<b.Count;i++) if(b.Units[i].At==k && b.Units[i].Alive) return i;
        return -1;
    }
    internal void Move(State b,int index,int key) {
        b.Units[index].At=key;
        int v=village[Cell(key)];
        if(v>0) b.Owner[v-1]=b.Units[index].Side;
    }
    internal void Begin(State b,int side) {
        if(side==first) b.Phase++;
        b.Side=side;
        int towns=0,upkeep=0;
        foreach(int owner in b.Owner) if(owner==side) towns++;
        for(int i=0;i<b.Count;i++) {
            var u=b.Units[i];
            if(u.Side==-side) b.Units[i].Flags&=~Slow;
            if(!u.Alive || u.Side!=side) continue;
            if((u.Flags&Leader)==0) upkeep+=u.Stats.Level;
            bool cure=village[Cell(u.At)]!=0 || (u.Flags&Regenerates)!=0;
            int healing=cure?8:0;
            if(!cure) for(int j=0;j<b.Count;j++) {
                var other=b.Units[j];
                if(other.Side==side && other.Alive && (other.Flags&Heals)!=0 && Distance(u.At,other.At)==1) { healing=4; break; }
            }
            if((u.Flags&Poison)!=0) {
                if(cure) u.Flags&=~Poison;
                else if(healing==0) u.Hp=Math.Max(1,u.Hp-8);
            } else u.Hp=Math.Min(u.Stats.Hp,u.Hp+healing);

            b.Units[i]=u;
        }
        b.Gold[Index(side)]+=baseIncome+towns*villageGold-Math.Max(0,upkeep-towns*support);
    }
    internal int Recruit(State b,int side) {
        var type=recruit[Index(side)];
        if(type==null || b.Gold[Index(side)]<type.Cost) return 0;
        int start=0;
        for(int i=0;i<b.Count;i++) {
            var u=b.Units[i];
            if(u.Alive && u.Side==side && (u.Flags&Leader)!=0 && keep[Cell(u.At)]) { start=u.At; break; }
        }
        if(start==0) return 0;
        var cells=new List<int>{start};
        int made=0;
        for(int j=0;j<cells.Count && j<64;j++) foreach(int k in near[Cell(cells[j])]) {
            if(!castle[Cell(k)] || cells.Contains(k)) continue;
            cells.Add(k);
            if(Find(b,k)>=0) continue;
            if(b.Gold[Index(side)]<type.Cost || b.Count==b.Units.Length) return made;
            b.Gold[Index(side)]-=type.Cost;
            b.Units[b.Count++]=new Troop{Stats=type,At=k,Side=side,Hp=type.Hp};
            made++;
        }
        return made;
    }
}
