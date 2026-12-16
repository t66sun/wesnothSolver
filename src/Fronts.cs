using System;

// Local turn generation on the known hex graph. No simulation issues orders
// or reads game objects. Scratch buffers belong to exactly one decision.
internal sealed partial class Battlefield
{
    int[] occupants,cost,queued,queue,zone,order;
    int[] priority;
    int zones;
    internal int ZoneCount { get { return zones; } }
    internal int Plays;

    static int Component(int[] roots,int i) {
        while(roots[i]!=i) i=roots[i];
        return i;
    }
    // Put potential reinforcements in the same component as their battle.
    // Each option changes the objective of one component while the rest of
    // the army still acts. Rebuild components when a scout finds a contact.
    internal int AssignZones(State b) {
        if(occupants==null) {
            occupants=new int[terrain.Length]; cost=new int[terrain.Length]; queued=new int[terrain.Length];
            queue=new int[terrain.Length+1]; zone=new int[b.Units.Length];
            order=new int[zone.Length]; priority=new int[zone.Length];
        }
        var roots=new int[b.Count];
        for(int i=0;i<b.Count;i++) {
            roots[i]=i;
            var a=b.Units[i];
            if(!a.Alive || a.Side==0) continue;
            for(int j=0;j<i;j++) {
                var u=b.Units[j];
                if(!u.Alive || u.Side==0) continue;
                int radius=a.Side==u.Side ? Math.Max(a.Stats.Speed,u.Stats.Speed)+1 :
                           a.Stats.Speed+u.Stats.Speed+1;
                if(Distance(a.At,u.At)<=radius)
                    roots[Component(roots,i)]=Component(roots,j);
            }
        }
        zones=0;
        Array.Clear(zone,0,zone.Length);
        for(int i=0;i<b.Count;i++) {
            if(!b.Units[i].Alive || b.Units[i].Side==0) continue;
            int r=Component(roots,i);
            if(zone[r]==0) zone[r]=++zones;
            zone[i]=zone[r];
        }
        return zones;
    }

    struct Action
    {
        public int To,Target;
        public Weapon Attack,Reply;
        public double Value;
    }

    bool InControl(State b,int cell,int side) {
        foreach(int k in near[cell]) {
            int j=occupants[Cell(k)]-1;
            if(j>=0 && b.Units[j].Side==-side && b.Units[j].Stats.Level>0) return true;
        }
        return false;
    }
    int Hit(Troop target,int at,Weapon w,bool initiating) {
        int p=100-target.Stats.Defense[terrain[Cell(at)]-1];
        if(w.Accuracy==70) return 70;
        return initiating ? Math.Max(p,w.Accuracy) : p;
    }
    int Strike(State b,Troop a,Troop e,Weapon w) {
        int[] res=e.Stats.Resistance;
        int r=w.Kind<res.Length?res[w.Kind]:0;
        double harm=w.Power*(100+Bonus(b,a))*(100-r)*.0001;
        if((a.Flags&Slow)!=0) harm*=.5;
        return Math.Max(1,(int)(harm+.5));
    }
    void Rate(State b,Troop a,int k,int target,Weapon w,Weapon retaliation,int style,
              double positional,ref Action best) {
        if(w.Count==0) return;
        var t=b.Units[target];
        double deal=Strike(b,a,t,w)*w.Count*Hit(t,t.At,w,true)*.01;
        double loss=Strike(b,t,a,retaliation)*retaliation.Count*Hit(a,k,retaliation,false)*.01;
        double finish=Math.Min(1,deal/t.Hp);
        double score=positional+Math.Min(deal,t.Hp)*.95+finish*finish*14-
            loss*(a.Important?1.8:style==2?1.25:.68);
        if(t.Important) score+=finish*(style==1 ? 96 : 47);
        if(score>best.Value) best=new Action{To=k,Target=target,Attack=w,Reply=retaliation,Value=score};
    }
    Action Decide(State b,int index,int style,bool noisy) {
        Troop a=b.Units[index];
        var best=new Action {To=a.At,Target=-1,Value=0};
        int start=Cell(a.At), goal=0, goalCost=99999, retreat=0, back=99999;
        if(index!=courier && (a.Flags&Leader)!=0) foreach(int k in Keeps) {
            int d=Distance(a.At,k);
            if(d<back && (k==a.At || occupants[Cell(k)]==0)) { retreat=k; back=d; }
        }
        for(int j=0;j<b.Count;j++) {
            var t=b.Units[j];
            if(t.Side!=-a.Side || !t.Alive || (t.Flags&Hidden)!=0) continue;
            int d=Distance(a.At,t.At)-(t.Important && style==1?6:0);
            if(d<goalCost) { goalCost=d; goal=t.At; }
        }
        for(int j=0;j<Villages.Length;j++) if(b.Owner[j]!=a.Side) {
            int d=Distance(a.At,Villages[j])-(style==2?6:1);
            if(d<goalCost) { goalCost=d; goal=Villages[j]; }
        }
        int speed=(a.Flags&Slow)!=0?(a.Stats.Speed+1)/2:a.Stats.Speed;
        // Positive movement costs. A cell can be queued again after a
        // better path is found. Enemy control ends movement on entry.
        Array.Clear(cost,0,cost.Length);
        int head=0,tail=1;
        queue[0]=a.At; cost[start]=1; queued[start]=1;
        while(head!=tail) {
            int k=queue[head++];
            if(head==queue.Length) head=0;
            int c=Cell(k); queued[c]=0;
            if(k==a.At || occupants[c]==0) {
                int v=village[c];
                double pos=(a.Stats.Defense[terrain[c]-1]-a.Stats.Defense[terrain[start]-1])*.064;
                if(v!=0) {
                    if(b.Owner[v-1]!=a.Side) pos+=style==2?14:7;
                    pos+=Math.Min(8,a.Stats.Hp-a.Hp)*.65;
                }
                if(index==courier) pos=9*(Travel(a.At)-Travel(k))+(k==exit?500:0);
                else if(Escaping && a.Side==1) {
                    int anchor=b.Units[courier].At;
                    pos+=2*(Distance(a.At,anchor)-Distance(k,anchor))+(k==exit?-100:0);
                }
                else if(retreat!=0) pos+=3*(back-Distance(k,retreat))+(keep[c]?9:0);
                else if(goal!=0 && !a.Important) pos+=Distance(a.At,goal)-Distance(k,goal);
                if(a.Important && InControl(b,c,a.Side)) pos-=17;
                if(!noisy && pos>best.Value) best=new Action{To=k,Target=-1,Value=pos};
                if(index==courier && k==exit && !noisy) return best;
                foreach(int n in near[c]) {
                    int j=occupants[Cell(n)]-1;
                    if(j<0 || b.Units[j].Side!=-a.Side || (b.Units[j].Flags&Hidden)!=0) continue;
                    var defender=b.Units[j];
                    if(noisy && !defender.Important && !a.Important && defender.Hp*2>defender.Stats.Hp &&
                       !(a.Need>0 && a.Need<=8*defender.Stats.Level)) continue;
                    Rate(b,a,k,j,a.Stats.Melee,defender.Stats.Melee,style,pos,ref best);
                    Rate(b,a,k,j,a.Stats.Ranged,defender.Stats.Ranged,style,pos,ref best);
                }
            }
            if(cost[c]>speed || (c!=start && (a.Flags&Skirmish)==0 && InControl(b,c,a.Side))) continue;
            foreach(int n in near[c]) {
                int dest=Cell(n), other=occupants[dest]-1;
                if(other>=0 && b.Units[other].Side!=a.Side) continue;
                int next=cost[c]+Math.Max(1,a.Stats.Move[terrain[dest]-1]);
                if(next>speed+1 || (cost[dest]!=0 && next>=cost[dest])) continue;
                cost[dest]=next;
                if(queued[dest]!=0) continue;
                queue[tail++]=n; queued[dest]=1;
                if(tail==queue.Length) tail=0;
            }
        }
        return best;
    }
    // Systematic strata with a different deterministic rotation per hit.
    // All sibling policies see the same random numbers for a given sample.
    internal struct Chance
    {
        uint seed;
        readonly double shift;
        internal Chance(int which,int count,int phase) {
            seed=0xd1b54a35U ^ (uint)(phase*2654435761L);
            shift=(which+.5)/count;
        }
        internal double Draw() {
            seed^=seed<<13; seed^=seed>>17; seed^=seed<<5;
            double p=seed/4294967296.0+shift;
            return p>=1?p-1:p;
        }
    }
    internal void FinishCombat(State b,int i,int j) {
        for(int k=0;k<2;k++) {
            int idx=k==0?i:j;
            var a=b.Units[idx]; var e=b.Units[k==0?j:i];
            if(!a.Alive || a.Need<=0) continue;
            a.Need-=e.Alive ? e.Stats.Level : Math.Max(4,8*e.Stats.Level);
            if(a.Need<=0) {
                a.Hp=a.Stats.Hp;
                a.Flags&=~(Poison|Slow);
            }
            b.Units[idx]=a;
        }
    }
    void Battle(State b,int i,Action action,ref Chance dice) {
        int j=action.Target;
        Troop a=b.Units[i],e=b.Units[j];
        a.Flags&=~Hidden;
        Weapon w=action.Attack,r=action.Reply;
        int hurt=Strike(b,a,e,w),back=Strike(b,e,a,r);
        int rate=Hit(e,e.At,w,true),counter=Hit(a,a.At,r,false);
        for(int n=0;n<Math.Max(w.Count,r.Count);n++) {
            if(n<w.Count && dice.Draw()*100<rate) e.Hp-=hurt;
            if(e.Hp<=0) { occupants[Cell(e.At)]=0; break; }
            if(n<r.Count && dice.Draw()*100<counter) a.Hp-=back;
            if(a.Hp<=0) { occupants[Cell(a.At)]=0; break; }
        }
        b.Units[i]=a; b.Units[j]=e;
        FinishCombat(b,i,j);
    }
    internal const int AfterWrap=256;

    // Option zero is balanced. The next options switch between attacking
    // high-value targets and conserving units / taking villages per region.
    internal int Play(State b,int side,int option,int sample,int strata,bool noisy) {
        Plays++;
        int before=b.Count;
        if(!noisy) Recruit(b,side);
        var dice=new Chance(sample,strata,b.Phase*3+side);
        Array.Clear(occupants,0,occupants.Length);
        int count=0;
        for(int i=0;i<b.Count;i++) {
            var u=b.Units[i];
            if(!u.Alive) continue;
            occupants[Cell(u.At)]=i+1;
            if(i>=before || u.Side!=side) continue;
            int strength=Math.Max(u.Stats.Melee.Power*u.Stats.Melee.Count,u.Stats.Ranged.Power*u.Stats.Ranged.Count);
            int rank=(option==0?strength:u.Hp)-(u.Important?60:0);
            int at=count++;
            // Players later in the same round act before the earlier seats
            // in the next round. Preserve the tactical order within each group.
            while(at>0 && ((b.Units[order[at-1]].Flags&AfterWrap)==(u.Flags&AfterWrap) ?
                  priority[at-1]<rank : (u.Flags&AfterWrap)==0)) {
                priority[at]=priority[at-1]; order[at]=order[at-1]; at--;
            }
            priority[at]=rank; order[at]=i;
        }
        int acted=0,phase=b.Phase;
        for(int n=0;n<count;n++) {
            int i=order[n];
            if(!b.Units[i].Alive) continue;
            if((b.Units[i].Flags&AfterWrap)!=0) {
                if(phase+1>=Remaining) break;
                b.Phase=phase+1;
            }
            int region=option==0?0:(option+1)/2;
            int style=option==0 || zone[i]!=region ? 0 : 2-option%2;
            var action=Decide(b,i,style,noisy);
            if(action.To!=b.Units[i].At) {
                occupants[Cell(b.Units[i].At)]=0;
                Move(b,i,action.To);
                occupants[Cell(action.To)]=i+1;
            } else if(action.Target<0) continue;
            acted++;
            if(Arrived(b)) break;
            if(action.Target>=0) Battle(b,i,action,ref dice);
            if(Escaping && action.Target>=0) {
                double result;
                if(Terminal(b,out result)) break;
            }
        }
        b.Phase=phase; // Begin will advance the round once before our next move.
        if(Escaping && side==1 && !noisy) b.TurnsUsed++;
        return acted;
    }

    internal bool Terminal(State b,out double score) {
        score=0;
        bool lost=false,leader=false,survivor=false;
        for(int i=0;i<b.Count;i++) {
            var a=b.Units[i];
            if(a.Side==1 && a.Important && !a.Alive) lost=true;
            if(a.Side==-1 && (a.Flags&Leader)!=0) {
                leader=true;
                if(a.Alive) survivor=true;
            }
        }
        if(lost) { score=-500; return true; }
        if(Escaping) {
            if(Arrived(b)) { score=500; return true; }
            if(!b.Units[courier].Alive || (timed && b.TurnsUsed>=Remaining)) { score=-500; return true; }
            return false;
        }
        if(leader && !survivor) { score=500; return true; }
        return false;
    }
    internal double Evaluate(State b,double[] weights) {
        double value;
        if(Terminal(b,out value)) return value;
        int difference=0;
        foreach(int owner in b.Owner) difference+=owner;
        int horizon=Math.Max(0,Math.Min(5,Remaining-b.Phase));
        value=(b.Gold[0]-b.Gold[1])*.43+weights[1]*difference*(2+villageGold*.45*horizon);
        for(int i=0;i<b.Count;i++) {
            var u=b.Units[i];
            if(!u.Alive || u.Side==0) continue;
            double hp=(double)u.Hp/u.Stats.Hp;
            double material=u.Stats.Cost*(.42+.58*hp);
            if(u.Important) material-=34*(1-hp)*(1-hp);
            if((u.Flags&Poison)!=0) material-=3;
            if(i!=courier && (u.Flags&Leader)!=0 && b.Gold[Index(u.Side)]>=12) {
                int gap=10;
                foreach(int k in Keeps) gap=Math.Min(gap,Distance(k,u.At));
                material+=weights[4]*(keep[Cell(u.At)] ? 7 : -gap*1.3);
            }
            value+=u.Side*material*(u.Side==1?weights[2]:weights[0]);
        }
        if(Escaping) value=EscapeValue(b,value);
        return Math.Max(-360,Math.Min(360,value));
    }
}
