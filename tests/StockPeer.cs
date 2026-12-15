using System;
using System.Collections.Generic;
using System.IO;
using Board=StockBoard;

class StockPeer
{
    static int Main(string[] args) {
        var game=Environment.GetEnvironmentVariable("WESNOTH_EXE");
        var types=new StockRules(Path.GetDirectoryName(string.IsNullOrEmpty(game)?
            @"D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe":game),"en");
        var b=new Board{Side=1,Turn=1,Turns=32,Width=3,Height=3,Gold=100,
            Experience=100,Cycle=new int[7],Recruits=new[]{"Skeleton","Ghost"}};
        for(int x=1;x<=3;x++) for(int y=1;y<=3;y++) {
            int k=Board.Hex(x,y);
            b.Map[k]=Board.Terrain(k==1001?"Kh":k==1002?"Ch":"Gg",k);
        }
        b.Connect();
        var chief=new Board.Unit{Id="Chief",Type="Bone Shooter",Side=1,Hp=42,Leader=true,Pos=1001,Moves=5};
        b.Ours.Add(chief);
        b.Units.Add(chief.Pos,chief);
        types.Resolve(b);
        bool probe=args.Length==0;
        if(probe) File.WriteAllText("engines/probe/mode","recruit");
        using(var engine=new SolverSession(probe?"probe":args[0],probe?"test.bin":args[1],false)){
            var a=new StockAdapter(b,types,new HashSet<int>(),true,false,10000,0,new Dictionary<string,int>()).ReadOrder(engine);
            if(engine.Failure!=null || a.Name!="recruit" || a.To!=1002 ||
                (a.RecruitType!="Skeleton" && (probe || a.RecruitType!="Ghost"))) {
                Console.Error.WriteLine("Unexpected stock decision {0} {1} at {2}. {3}",
                    a.Name,a.RecruitType,a.To,engine.Failure ?? "No failure reported");
                return 1;
            }
            Console.WriteLine("PASS "+engine.EngineId+" selected "+a.RecruitType+" on "+a.To);
        }
        Console.WriteLine("PASS stock adapter external recruitment");
        return 0;
    }
}
