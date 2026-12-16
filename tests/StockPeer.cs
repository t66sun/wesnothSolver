using System;
using System.Collections.Generic;
using System.IO;
using Board=StockBoard;

class StockPeer
{
    static int Main() {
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
        File.WriteAllText("engines/probe/mode","recruit");
        using(var engine=new SolverSession("probe","test.bin",false)){
            var a=new StockAdapter(b,types,new HashSet<int>(),true,false,10000,0,new Dictionary<string,int>()).ReadOrder(engine);
            if(a.Name!="recruit" || a.RecruitType!="Skeleton" || a.To!=1002 || engine.Failure!=null) return 1;
        }
        Console.WriteLine("PASS stock adapter external recruitment");
        return 0;
    }
}
