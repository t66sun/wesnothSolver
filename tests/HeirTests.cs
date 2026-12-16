using System;

// Small decision fixtures with deterministic rules and no game dependency.
static class HeirTests
{
    sealed class Rules : IGameRules
    {
        public bool Pending { get { return false; } }
        public bool Legal(Hire hire,Cell cell) { return cell.Castle && cell.Unit==null; }
        public Route Path(Piece a,Cell goal,int[] costs) { return null; }
        public Combat Simulate(Piece a,Cell cell,Piece enemy,int weapon) {
            var c=new Combat();
            c.Attacker=new Effects{Average=a.Hp};
            c.Attacker.Hp[a.Hp]=1;
            c.Defender=new Effects{Average=0};
            c.Defender.Hp[0]=1;
            return c;
        }
    }

    static void Check(bool ok,string test) {
        if(!ok) { Console.Error.WriteLine("FAIL "+test); Environment.Exit(1); }
        Console.WriteLine("PASS "+test);
    }
    static Piece Place(Position b,int key,string id,int side,bool leader,params int[] reach) {
        var u=new Piece{Id=id,Name=id,Type=leader?"Fighter":"Elvish Fighter",Level=1,Side=side,
            Leader=leader,At=b.Hex(key),Moves=reach.Length>0?5:0,Speed=5,Cost=14,
            Hp=32,Max=32,Need=28,Res=new int[6],Move=new[]{1,99},Defense=new[]{40,0}};
        u.Reach.Add(u.At);
        foreach(var k in reach) u.Reach.Add(b.Hex(k));
        u.Weapons.Add(new Arm{Damage=6,Count=3});
        b.Place(u);
        return u;
    }
    static Position Board(string scenario,int turn) {
        var b=new Position{Campaign=true,Scenario=scenario,Side=1,Width=36,Height=47,Limit=5000,
            Gold=24,Turn=turn,Last=22,Spawn=26013,Cycle=new[]{0,25,25,0,-25,-25}};
        for(int x=1;x<=34;x++) for(int y=1;y<=45;y++) {
            int k=x*1000+y;
            b.Add(k,0,k==26013,k==25014,k==18025,false);
        }
        b.Connect();
        b.Roster.Add(new Hire{Type="Mage",Recall=-1,Cost=20,Index=1,Level=1,Hp=24});
        return b;
    }
    static Order Choose(SolverSession session,Position b,string expectedStop=null) {
        string stop;
        Order move=session.Pick(b,new Rules(),out stop);
        Check(stop==expectedStop,"handoff "+(stop??"none"));
        return move;
    }

    public static void Main() {
        using(var session=new SolverSession()) {
            const string isle="03_The_Isle_of_Alduin";
            var b=Board(isle,22);
            Place(b,26013,"Konrad",1,true);
            Place(b,6035,"Usadar Q'kai",-1,true);
            var fighter=Place(b,16026,"fighter",1,false,18025,12029);
            var m=Choose(session,b);
            Check(m!=null && m.Actor==fighter && m.To.Key==12029,
                "Alduin deadline favors the leader approach over recruitment or a detour");

            b=Board(isle,1);
            Place(b,26013,"Konrad",1,true);
            Place(b,6035,"Usadar Q'kai",-1,true);
            m=Choose(session,b);
            Check(m!=null && m.Hire!=null && m.To.Key==25014,"early recruitment still uses a free castle");

            b=Board(isle,22);
            Place(b,26013,"Konrad",1,true);
            var chief=Place(b,6035,"Usadar Q'kai",-1,true);
            Place(b,9035,"grunt",-1,false);
            fighter=Place(b,8035,"archer",1,false,7035);
            fighter.Attacks=1;
            m=Choose(session,b);
            Check(m!=null && m.Target==chief,"prioritize the winning attack over an incidental kill");

            b=Board("04_The_Bay_of_Pearls",2);
            Place(b,26013,"Konrad",1,true);
            Place(b,16017,"Dwaba-Kukai",-1,true);
            Place(b,3037,"vanguard",1,false,5038,6036);
            m=Choose(session,b);
            Check(m!=null && m.To.Key==5038,"open reachable cages before recruiting");
            b=Board("04_The_Bay_of_Pearls",3);
            b.Gold=0;
            Place(b,2037,"Konrad",1,true);
            Place(b,16017,"Dwaba-Kukai",-1,true);
            Place(b,30014,"Managa'Gwin",-1,true);
            var swimmer=Place(b,6026,"Gwimli",1,false,3021,11024);
            swimmer.Type="Merman Fighter";
            m=Choose(session,b);
            Check(m!=null && m.Actor==swimmer && m.To.Key==3021,"send the swimmers together to the western prisoners");

            using(var coast=new SolverSession()) {
                b=Board("04_The_Bay_of_Pearls",12);
                b.Gold=0;
                Place(b,2037,"Konrad",1,true);
                Place(b,30014,"Managa'Gwin",-1,true);
                Place(b,3038,"guard",1,false,4037,7037);
                m=Choose(coast,b);
                Check(m==null,"after the sea leader falls the garrison can hold the shore to win");
            }
            using(var reconnect=new SolverSession()) {
                b=Board("04_The_Bay_of_Pearls",8);
                b.Gold=0;
                Place(b,2037,"Konrad",1,true);
                Place(b,16017,"Dwaba-Kukai",-1,true);
                swimmer=Place(b,7011,"Oceania",1,false,3010,12014);
                swimmer.Type="Mermaid Initiate";
                m=Choose(reconnect,b);
                Check(m!=null && m.To.Key==12014,"after a takeover freed prisoners do not revisit their empty cage");
            }

            b=Board("05a_Muff_Malals_Peninsula",4);
            Place(b,7001,"Konrad",1,true,5001,6001);
            Place(b,9024,"Muff Malal",-1,true);
            b.ReserveFinish=true;
            m=Choose(session,b,"finish_move");
            Check(m==null && session.FinishAt==5001,"respect the final action option on the actual exit");
            b=Board("05a_Muff_Malals_Peninsula",4);
            Place(b,7001,"Konrad",1,true,5001,6001);
            Place(b,9024,"Muff Malal",-1,true);
            m=Choose(session,b);
            Check(m!=null && m.To.Key==5001,"take the exit when final actions are enabled");

            b=Board("01_The_Elves_Besieged",10);
            b.Last=12;
            Place(b,1015,"Konrad",1,true,1016,1012,1010);
            Place(b,30003,"Enemy",-1,true);
            m=Choose(session,b);
            Check(m!=null && m.To.Key==1010,"an escape cannot afford a retreat past the deadline");

            b=Board("02_Blackwater_Port",9);
            b.Last=9;
            b.ReserveFinish=true;
            Place(b,26013,"Konrad",1,true);
            Place(b,3019,"Orc",-1,true);
            m=Choose(session,b,"finish_turn");
            Check(m==null,"a survival objective respects the end-turn handoff");
        }
    }
}
