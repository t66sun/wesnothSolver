using System;
using System.IO;
using System.Linq;
using System.Diagnostics;

class PluginTests
{
    const string Head="B,3,3,1,1,100,32,0,0,0,10000,0,1001,2,2,1,0,0,,;T,4|2|0|0|0|0|0|0|4;";
    const string Chief="U,1001,1,1,40,40,5,5,1,2,28,0,56,-1,4b6f6e726164,4141,,4,0|0|0|0|0|0,1,40,8:3:0:0:0,1002|2001;";
    const string Roster="H,536b656c65746f6e,15,34,1,,0,0,-1;H,47686f7374,20,18,1,,0,0,-1;";
    const string Enemy="U,1002,-1,1,6,36,0,5,0,1,14,0,32,1,4121,454e,,0,0|0|0|0|0|0,1,40,,1002;";
    static void Expect(string expected,string got) {
        if(got!=expected) throw new Exception("Expected "+expected+" got "+got);
    }
    static SolverSession Open(string mode,bool fallback=true) {
        File.WriteAllText("engines/probe/mode",mode);
        return new SolverSession("probe","test.bin",fallback);
    }
    static void Run() {
        using(var s=Open("recruit")){
            string first=s.Reply(Head+Chief+Roster);
            if(s.Failure!=null) throw new Exception(s.Failure);
            Expect("Q L,1,1002",first);
            Expect("H,1,1002",s.Reply("R 1"));
            Expect("M,1001,2001,0,0",s.Reply(Head+Chief+Roster));
            Expect("probe",s.EngineId);
        }
        if(File.ReadAllLines("engines/probe/started").Length!=1) throw new Exception("Lost engine state");
        Console.WriteLine("PASS external recruit outside Classic choices, model and persistent process");
        using(var s=Open("combat")){
            Expect("Q P,1001,2001;C,1001,1001,1002,1",s.Reply(Head.Replace(",0,10000,",",2,10000,")+Chief+Enemy));
            Expect("S,finish_attack,1002",s.Reply("R 1,2001;40|0|0|40:1,0|0|0|0:1"));
        }
        Console.WriteLine("PASS rule batch and host finishing handoff");
        foreach(string mode in new[]{"invalid","stale","bad-json","exit","hang","oversize","version","weapon","blocked"}){
            using(var s=Open(mode)){
                var clock=Stopwatch.StartNew();
                Expect("Q L,2,1002",s.Reply(Head.Replace(",10000,",",1000,")+Chief+Roster));
                Expect("H,2,1002",s.Reply("R 1"));
                Expect("classic",s.EngineId);
                if(s.Failure==null || clock.ElapsedMilliseconds>=1000) throw new Exception(mode+" failed deadline");
            }
        }
        using(var s=Open("invalid",false)) Expect("S,engine_error,0",s.Reply(Head+Chief));
        using(var s=Open("stop")) Expect("S,engine_stop,0",s.Reply(Head+Chief));
        Console.WriteLine("PASS malformed, late, stale and illegal replies, fallback off and explicit stop");
    }
    static int Main(){
        try{Run();return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
