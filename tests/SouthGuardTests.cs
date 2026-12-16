using System;

internal static class SouthGuardTests
{
    sealed class Rules : IGameRules
    {
        public bool Pending { get { return false; } }
        public bool Legal(Hire hire,Cell tile) { return tile.Castle && tile.Unit==null; }
        public Route Path(Piece unit,Cell tile,int[] costs) { return null; }
        public Combat Simulate(Piece unit,Cell tile,Piece target,int weapon) { return null; }
    }

    static Piece Place(Position b,string id,int key,int side,bool leader,params int[] reach) {
        var piece=new Piece{
            Type=leader?"Commander":"Spearman",Id=id,Leader=leader,Side=side,At=b.Hex(key),
            Hp=36,Max=36,Moves=reach.Length==0?0:5,Speed=5,Level=1,Cost=14,Need=40,
            Move=new[]{1},Defense=new[]{40},Res=new int[6]
        };
        piece.Reach.Add(piece.At);
        foreach(int k in reach) piece.Reach.Add(b.Hex(k));
        b.Place(piece);
        return piece;
    }

    static Position Opening() {
        var b=new Position{Campaign=true,Side=1,Scenario="01_Born_to_the_Banner",Width=30,Height=25,
            Turn=1,Gold=50,Last=16,Spawn=15005,Limit=1000,Cycle=new[]{25,25,0,-25,-25,0}};
        for(int x=1;x<29;x++) for(int y=1;y<24;y++) {
            int k=x*1000+y;
            b.Add(k,0,k==15005 || k==15019,k==15004 || k==9010,k==4010,false);
        }
        b.Connect();
        Place(b,"Deoran",15005,1,true,13005);
        Place(b,"Urza Mathin",15019,-1,true);
        b.Roster.Add(new Hire{Index=1,Type="Peasant",Cost=8,Recall=-1});
        return b;
    }

    static Order Pick(Position board) {
        string stop;
        using(var solver=new SolverSession()) {
            var result=solver.Pick(board,new Rules(),out stop);
            if(stop!=null) throw new Exception("Unexpected handoff: "+stop);
            return result;
        }
    }

    static void Assert(bool ok,string message) {
        if(!ok) { Console.Error.WriteLine("FAIL "+message); Environment.Exit(1); }
        Console.WriteLine("PASS "+message);
    }

    public static int Main() {
        var board=Opening();
        var scout=Place(board,"Moreth",14005,1,false,9008,14007);
        var order=Pick(board);
        Assert(order!=null && order.Actor==scout && order.To.Key==9008,"Save the opening gold and approach the river fort");
        board=Opening();
        board.Turn=2;
        scout=Place(board,"Moreth",9008,1,false,9010);
        order=Pick(board);
        Assert(order!=null && order.Actor==scout && order.To.Key==9010,"Open the armory before recruiting");
        board=Opening();
        board.Turn=3;
        Place(board,"Sir Gerrick",10009,1,false);
        board.Roster.Add(new Hire{Index=2,Type="Spearman",Cost=14,Recall=-1});
        order=Pick(board);
        Assert(order!=null && order.Hire!=null && order.Hire.Type=="Spearman","Recruit trained troops after the fort opens");
        board=Opening();
        board.Turn=4;
        scout=Place(board,"Moreth",6009,1,false,4010);
        Place(board,"Sir Gerrick",10009,1,false);
        order=Pick(board);
        Assert(order!=null && order.Actor==scout && order.To.Key==4010,"Visit the river village to free the merfolk");
        return 0;
    }
}
