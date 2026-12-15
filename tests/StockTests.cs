using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Board=StockBoard;

internal sealed partial class ExistingGame
{
    internal void ShowTestPrompt()
    {
        Post(258,':',1);
        for(int n=0;n<15;n++) {
            Thread.Sleep(45);
            if(PromptInk()>14) return;
        }
        throw new Exception("command bar did not open");
    }
}

internal sealed partial class LiveSession
{
    internal bool ExecuteTestOrder(StockBoard board, StockCommand command) { return Execute(board,command); }
    internal bool ConfirmTestSelection(StockSight map,StockBoard b,StockCommand a) {
        return ConfirmSelection(map,b,a,false);
    }
    internal static bool ConfirmTestReceipt(StockBoard b,StockBoard next,StockCommand a) {
        return Changed(b,next,a);
    }
    internal void AwaitTestOrder(StockBoard b,StockCommand a) { WaitForMap(b,a); }
    internal bool ConfirmTestCastle(int pos) { return CheckDialog(false,pos); }
    internal void PointTestHex(StockSight map,int pos) { PointAt(map,pos); }
}

// Desktop comparisons deliberately use one-way information flow. Only the
// hybrid player sees a save before the move. The referee reads it afterwards.
class StockTests
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static ExistingGame window;
    static StockRules types;
    static string dir;
    static int serial;
    static void Check(bool pass,string text)
    {
        if(!pass) throw new Exception(text);
    }
    static void UnitTests()
    {
        string file=Path.Combine(dir,"fixture");
        string name="Bowman";
        File.WriteAllText(file,@"[snapshot]
playing_team=0
turn_at=5
init_side_done=yes
map_data=""Gg,Gg,Gg,Gg,Gg
Gg,1 Kh,Gg,Gg,Gg
Gg,Gg,Gg,Gg,Gg
Gg,Gg,Gg,2 Kh,Gg
Gg,Gg,Gg,Gg,Gg""
[side]
side=1
team_name=a
color=red
controller=human
fog=yes
fog_data=""|00000
|01111
|01111
|00000""
shroud=yes
shroud_data=""|00000
|01111
|01111
|01100""
[unit]
x=1
y=1
type=Spearman
hitpoints=26
moves=4
attacks_left=1
[/unit]
[/side]
[side]
side=2
color=blue
team_name=b
[unit]
x=2
y=1
type=Bowman
hitpoints=14
[/unit]
[unit]
x=3
y=1
type=Red Mage
hitpoints=45
[/unit]
[unit]
x=3
y=3
type=Spearman
hitpoints=15
[/unit]
[/side]
[event]
[unit]
type=Mage
x=1
y=3
[/unit]
[/event]
[/snapshot]");
        var b=Board.Load(file,(p,c)=>c=="blue");
        Check(b.Ours.Count==1 && b.Enemy.Count==1 && b.Enemy[0].Type==name &&
            !b.Map.ContainsKey(3003) && !b.Map[3001].Visible,"fog or shroud leakage");
        Check(Board.Load(file,(p,c)=>false).Enemy.Count==0,"minimap visibility");
        types.Resolve(b);
        var cells=StockAdapter.Reach(b,b.Ours[0],4,b.Enemy);
        Check(!cells.Contains(2001) && cells.Contains(1002),"movement");
        Check(types.Find("Cavalryman").CostTo(Board.Terrain("Gg^Fp",1))==3 &&
              types.Find("Elvish Fighter").CostTo(Board.Terrain("Gg^Fp",1))==1,"forest cost");
        FungusReach();
        b.Ours[0].Leader=true;
        var adapter=new StockAdapter(b,types,new HashSet<int>(),false,false,5000,0,new Dictionary<string,int>());
        var engine=new SolverSession();
        var order=adapter.ReadOrder(engine);
        Check(order.Name=="attack" && order.Weapon>0 && engine.Payload.Contains(",2001,"),"shared planning");
        var strike=new StockCommand{Name="attack",Actor=new Board.Unit{Pos=1002,Type=b.Ours[0].Type,Id=b.Ours[0].Id},
            Target=b.Enemy[0],To=1001,Weapon=1};
        Check(strike.FollowThrough(b,1001)!=null && strike.FollowThrough(b,1003)==null,"move-attack identity");
        b.Ours[0].Attacks=0;
        Check(strike.FollowThrough(b,1001)==null,"spent attacker cannot follow through");
        OpeningAndReturn();
        File.WriteAllText(file,File.ReadAllText(file).Replace("controller=human","controller=ai"));
        try { Board.Load(file,(p,c)=>true); throw new Exception("accepted AI turn"); }
        catch(InvalidOperationException e) { Check(e.Message=="human","invalid turn"); }
        Console.WriteLine("PASS stock visibility, ownership, movement and attack");
    }

    // Equivalent to the native protocol fixtures in test-engine.ps1. The
    // snapshot starts afresh on turn 22, with no session memory to help it.
    static void OpeningAndReturn()
    {
        var b=new Board{Side=1,Turn=1,Turns=32,Width=3,Height=3,Gold=100,
            Experience=100,Cycle=new int[7],Recruits=new[]{"Skeleton","Ghost"}};
        for(int x=1;x<=3;x++) for(int y=1;y<=3;y++) {
            int k=Board.Hex(x,y);
            b.Map[k]=Board.Terrain(k==1001 || k==3003?"Kh":k==1002?"Ch":"Gg",k);
        }
        b.Map[1001].Start=1;
        b.Map[3003].Start=2;
        b.Connect();
        var chief=new Board.Unit{Id="Chief",Type="Bone Shooter",Side=1,Hp=42,Leader=true,Pos=1001,Moves=5};
        b.Ours.Add(chief);
        b.Units.Add(chief.Pos,chief);
        types.Resolve(b);
        var terrain=new Dictionary<string,int>();
        var spent=new HashSet<int>();
        var game=new SolverSession();
        var a=new StockAdapter(b,types,spent,true,false,10000,0,terrain).ReadOrder(game);
        Check(a.Name=="recruit" && a.Recruit==types.Label(types.Find("Ghost")) && a.To==1002 &&
            game.Payload=="2600;","same opening and prior as the native adapter");
        var next=new Board{Side=1,Gold=80};
        next.Ours.Add(chief);
        next.Units.Add(chief.Pos,chief);
        var hire=new Board.Unit{Id="new",Side=1,Type="Ghost",Pos=2002};
        next.Ours.Add(hire);
        next.Units.Add(hire.Pos,hire);
        Check(!LiveSession.ConfirmTestReceipt(b,next,a),"recruitment at the wrong hex was confirmed");
        next.Units.Remove(hire.Pos);
        hire.Pos=1002; hire.Type="Skeleton";
        next.Units.Add(hire.Pos,hire);
        Check(!LiveSession.ConfirmTestReceipt(b,next,a),"wrong recruit type was confirmed");
        hire.Type="Ghost";
        Check(LiveSession.ConfirmTestReceipt(b,next,a),"matching recruit not confirmed");
        b.Turn=22;
        b.Gold=183;
        b.Units.Remove(chief.Pos);
        chief.Pos=2001;
        b.Units.Add(chief.Pos,chief);
        game=new SolverSession();
        a=new StockAdapter(b,types,spent,true,false,5000,0,terrain).ReadOrder(game);
        Check(a.Name=="move" && a.To==1001 && game.Payload=="7500;","recover public starting keep on mid-game attach");
        b.Units.Remove(chief.Pos);
        chief.Pos=a.To;
        b.Units.Add(chief.Pos,chief);
        spent.Add(chief.Pos);
        a=new StockAdapter(b,types,spent,true,false,1000,0,terrain).ReadOrder(game);
        Check(a.Name=="recruit" && a.To==1002,"recruit after returning to the keep");
        Console.WriteLine("PASS stock opening, keep recovery and immediate recruitment");
    }
    static void FungusReach()
    {
        // Hamlets (17,13) to (17,17): two fords, a hill and a mushroom grove.
        var b=new Board{Side=1};
        int y=13;
        foreach(string terrain in new[]{"Gg","Wwf","Wwf","Hh","Tb^Tf"}) {
            int key=Board.Hex(17,y++);
            b.Map[key]=Board.Terrain(terrain,key);
        }
        b.Connect();
        var skeleton=new Board.Unit{Side=1,Pos=17013,Type="Skeleton",Kind=types.Find("Skeleton")};
        var reach=StockAdapter.Reach(b,skeleton,5,b.Enemy);
        Check(reach.Contains(17016) && !reach.Contains(17017) &&
            StockAdapter.Reach(b,skeleton,6,b.Enemy).Contains(17017),
            "Hamlets skeleton needs six movement points to enter (17,17)");
        var grove=Board.Terrain("Gg^Tf",1);
        var lit=Board.Terrain("Gg^Tfi",1);
        var elf=types.Find("Elvish Fighter");
        var rider=types.Find("Cavalryman");
        Check(skeleton.Kind.CostTo(grove)==2 && skeleton.Kind.Hit(grove)==40 &&
            types.Find("Ghost").CostTo(Board.Terrain("Tb^Tfi",1))==1,
            "grove costs depend on movement type");
        Check(rider.CostTo(lit)==4 && rider.Hit(lit)==80 &&
            rider.CostTo(Board.Terrain("Mm^Tf",1))==99,
            "groves preserve defense caps and impassable bases");
        Check(skeleton.Kind.CostTo(Board.Terrain("Mm^Tf",1))==3 &&
            elf.CostTo(Board.Terrain("Uu^Tfi",1))==3 &&
            elf.CostTo(Board.Terrain("Uu^Uf",1))==2 &&
            elf.CostTo(Board.Terrain("Uu^Ufi",1))==2,
            "modern groves use the slower terrain, legacy groves replace it");
        Check(skeleton.Kind.CostTo(Board.Terrain("Gg^Em",1))==1 &&
            skeleton.Kind.CostTo(Board.Terrain("Gg^Emf",1))==1,
            "decorative mushrooms leave the base unchanged");
        Check(types.Find("Mermaid Initiate").Hit(Board.Terrain("Mm^Tf",1))==80,
            "missing mountain defense cannot improve grove defense");
        Check(elf.CostTo(Board.Terrain("Wwf^Tf",1))==3 &&
            elf.CostTo(Board.Terrain("Wwf",1))==1 && types.Find("Troll Whelp").Hit(Board.Terrain("Wwf",1))==70,
            "a grove uses the worst ford component, a bare ford uses the best");
        var dwarf=types.Find("Dwarvish Fighter");
        var bat=types.Find("Vampire Bat");
        Check(dwarf.CostTo(grove)==1 && dwarf.Hit(Board.Terrain("Mm^Tf",1))==30 &&
            types.Find("Drake Fighter").CostTo(Board.Terrain("Uu^Tf",1))==3,
            "grove components inherit mountain and drake movement tables");
        Check(bat.CostTo(Board.Terrain("Gg",1))==1 && bat.CostTo(grove)==2 &&
            bat.Hit(Board.Terrain("Gg",1))==40 && types.Find("Ghost").Hit(Board.Terrain("Gg",1))==50,
            "flying defaults retain explicit fungus costs and unit-specific defense");
        var corpse=types.Find("Walking Corpse");
        var soulless=types.Find("Soulless");
        Check(corpse.CostTo(grove)==2 && corpse.CostTo(Board.Terrain("Hh",1))==2 &&
            corpse.Speed==4 && corpse.Hp==18 && soulless.Speed==4 && soulless.Hp==28 &&
            soulless.CostTo(grove)==2,
            "ordinary corpses must not inherit bat or swimmer variation costs");
        Console.WriteLine("PASS Hamlets fungus reach, overlays and unit costs");
    }
    static Board Snapshot(StockSight frame)
    {
        string name="sample"+(++serial);
        window.StockSave(name,()=>false);
        string path=Path.Combine(dir,"saves",name+".gz");
        for(int i=0;i<80;i++) {
            Thread.Sleep(32);
            if(!File.Exists(path)) continue;
            try {
                var b=Board.Load(path,frame.Marker);
                types.Resolve(b);
                return b;
            } catch(IOException) { }
        }
        throw new Exception("Missing sample");
    }
    static void Select(StockSight frame,int pos)
    {
        window.StockClick(frame.Center(pos),()=>false);
        Thread.Sleep(125);
    }
    static int PixelMove(StockSight before,StockSight after,int pos)
    {
        int k=pos;
        while(k<pos+10 && before.Difference(after,k+1)<14) k++;
        return k;
    }
    static int Simulate(StockSight before,StockSight after,int pos)
    {
        // Estimate speed from the reach overlay to either side, infer terrain
        // at each hex, then solve independently. No type labels or save data.
        var b=new Board{Side=1,Width=before.Width,Height=before.Height};
        int speed=0;
        for(int x=1;x<=b.Width;x++) for(int y=1;y<=b.Height;y++) {
            int k=Board.Hex(x,y);
            var center=before.Center(k);
            int green=0;
            for(int i=-3;i<=3;i+=3) for(int j=-3;j<=3;j+=3)
                green+=(before.Rgb(center.X/before.Scale+i,center.Y/before.Scale+j)>>8)&255;
            b.Map.Add(k,Board.Terrain(green<900?"Gg^Fp":"Gg",k));
            if(y==Board.Y(pos) && before.Difference(after,k)<14)
                speed=Math.Max(speed,Board.Distance(pos,k));
        }
        b.Connect();
        var u=new Board.Unit{Pos=pos,Side=1,Kind=types.Find(speed>=7?"Cavalryman":"Spearman")};
        b.Units.Add(pos,u);
        return Destination(b,u,speed);
    }
    static int Destination(Board b,Board.Unit u,int speed)
    {
        return StockAdapter.Reach(b,u,speed,b.Enemy).Where(k=>Board.X(k)==Board.X(u.Pos)).Max();
    }
    static void Compare(string mode)
    {
        for(int i=0;i<8;i++) {window.StockKey(189,12); Thread.Sleep(110);}
        if(mode=="recruit") {
            window.StockPath();
            var session=new LiveSession(window,false,false){Stock=true};
            using(var map=window.Capture()) {
                Check(map.Locate(),"recruit map");
                var b=Snapshot(map);
                Check(b.Side==2,"expected the southern keep");
                // Simulate a pointer change after the destination check,
                // before Ctrl+R. No money may be spent on the wrong hex.
                window.StockHover(map.Center(16023));
                window.StockHover(map.Center(13025));
                window.StockKey(82,19,true);
                Check(!session.ConfirmTestCastle(16023),"recruit dialog accepted the wrong hex");
                Thread.Sleep(250);
                foreach(int pos in new[]{15024,16023}) {
                    string name=pos==15024?"Ghost":"Dark Adept";
                    var a=new StockCommand{Name="recruit",Recruit=name,RecruitType=name,To=pos};
                    Check(session.ExecuteTestOrder(b,a),"recruit refused");
                    session.AwaitTestOrder(b,a);
                    using(var f=window.Capture()) {
                        Check(f.Locate(),"recruit return to map");
                        var next=Snapshot(f);
                        Check(LiveSession.ConfirmTestReceipt(b,next,a),"wrong recruit at "+pos);
                        b=next;
                    }
                }
                Check(b.Ours.Count==3 && !b.Units.ContainsKey(13025),"unexpected recruit");
            }
            Console.WriteLine("PASS stale recruitment rejected and two exact southern castle recruits");
            return;
        }
        if(mode.StartsWith("advance-")) {
            window.StockPath();
            var session=new LiveSession(window,false,false){Stock=true};
            using(var map=window.Capture()) {
                Check(map.Locate(),"advancement map");
                var b=Snapshot(map);
                var a=new StockCommand{Name="attack",Actor=b.Units[3005],Target=b.Units[3006],To=3005,Weapon=1};
                Check(a.Actor.Xp==38 && session.ExecuteTestOrder(b,a),"setup level-up");
                session.AwaitTestOrder(b,a);
                using(var current=window.Capture()){
                    Check(current.Locate() && !current.Advancement(),"advancement did not return to map");
                    var u=Snapshot(current).Units[3005];
                    Check(u.Id==a.Actor.Id && u.Type=="Revenant","unexpected advancement "+u.Type);
                }
            }
            Console.WriteLine("PASS "+mode+" first advancement and return to map");
            return;
        }
        if(mode=="selection") {
            window.StockPath();
            var session=new LiveSession(window,false,false){Stock=true};
            using(var map=window.Capture()) {
                Check(map.Locate(),"test map");
                var b=Snapshot(map);
                // An interrupted scout is still selected. Reproduce the next
                // friendly unit's source click being dropped by the window.
                Select(map,3005);
                var order=new StockCommand{Name="move",Actor=b.Units[7005],To=7007};
                using(var stale=window.Capture()){
                    Check(stale.Match(b),"stale selection");
                    Check(!session.ConfirmTestSelection(stale,b,order),"another unit's reach was accepted");
                }
                Check(session.ExecuteTestOrder(b,order),"new unit could not be selected");
                using(var current=window.Capture()){
                    Check(current.Locate(),"after selection");
                    var after=Snapshot(current);
                    Check(after.Units[3005].Id==b.Units[3005].Id && after.Units[7007].Id==order.Actor.Id,
                        "wrong unit moved");
                }
            }
            Console.WriteLine("PASS stale selection rejected and intended unit moved");
            Check(window.CanRestoreStockZoom(),"zoom should work on the board");
            window.ShowTestPrompt();
            Check(!window.CanRestoreStockZoom(),"zoom keys would enter the command bar");
            window.StockKey(27,1);
            Console.WriteLine("PASS no zoom input with the command bar open");
            return;
        }
        if(mode=="weapons") {
            window.StockPath();
            var session=new LiveSession(window,false,false){Stock=true};
            for(int i=0;i<=6;i++) using(var view=window.Capture()) {
                Check(view.Locate(),"weapon test map");
                var b=Snapshot(view);
                // A newly freed castle can be the next recruitment target.
                // Reacquire the last attack hex after reading the save.
                if(i>0) session.PointTestHex(view,Board.Hex(3+4*(i-1),6));
                if(i==6) return;
                int p=Board.Hex(3+4*i,5);
                var order=new StockCommand{Name="attack",Actor=b.Units[p],Target=b.Units[p+1],To=p,Weapon=1+i%2};
                Check(session.ExecuteTestOrder(b,order),"cannot execute weapon test");
                Thread.Sleep(400);
            }
        }
        int exact=0,arrived=0;
        var times=new List<long>();
        using(var start=window.Capture()) {
            Check(start.Locate(),"centering");
            var runners=Enumerable.Range(1,start.Width).Select(x=>Board.Hex(x,5)).Where(p=>start.Marker(p,"red")).ToArray();
            Check(runners.Length==6,"six distinct minimap runners, found "+runners.Length);
            foreach(int p in runners) {
                using(var before=window.Capture()) {
                    Check(before.Locate(),"map before");
                    int to;
                    var watch=Stopwatch.StartNew();
                    if(mode=="hybrid") {
                        var b=Snapshot(before);
                        to=Destination(b,b.Units[p],b.Units[p].Moves);
                        watch.Stop();
                        Select(before,p);
                    } else {
                        Select(before,p);
                        using(var selected=window.Capture()) {
                            Check(selected.Locate(),"selection");
                            to=mode=="pixels"?PixelMove(before,selected,p):Simulate(before,selected,p);
                        }
                        watch.Stop();
                    }
                    times.Add(watch.ElapsedMilliseconds);
                    if(to!=p) Select(before,to);
                    Thread.Sleep(275);
                    // Referee: all six lanes have identical costs. Check actual
                    // arrival and maximal progress independent of Reach().
                    using(var result=window.Capture()) {
                        Check(result.Locate(),"map after");
                        var unit=Snapshot(result).Ours.Single(u=>Board.X(u.Pos)==Board.X(p));
                        int y=5,left=unit.Kind.Speed,forest=unit.Type.StartsWith("Elvish")?1:unit.Type=="Cavalryman"?3:2;
                        while(true) {
                            int cost=y==7 || y==8?forest:1;
                            if(left<cost) break;
                            y++; left-=cost;
                        }
                        if(to==unit.Pos && to!=p) arrived++;
                        if(unit.Pos==to && Board.Y(to)==y && left==unit.Moves) exact++;
                        Console.WriteLine("{0} {1} intended {2}, actual {3}/{4}, optimum {5}/{6}, {7}ms",
                            mode,unit.Type,Board.Y(to),Board.Y(unit.Pos),unit.Moves,y,left,watch.ElapsedMilliseconds);
                    }
                }
            }
        }
        times.Sort();
        Console.WriteLine("{0} arrived {1}/6, optimal {2}/6, median {3}ms",mode,arrived,exact,(times[2]+times[3])/2);
        if(mode=="hybrid") Check(exact==6,"hybrid regression");
    }
    static void Match(int side,int turns)
    {
        var s=new LiveSession(window,false,false){Stock=true};
        var t=Task.Run(()=>s.Run());
        var clock=Stopwatch.StartNew();
        var actions=new HashSet<string>();
        var times=new List<int>();
        int last=0;
        try {
            while(!t.IsCompleted && clock.Elapsed.TotalSeconds<180) {
                Thread.Sleep(45);
                var state=s.Snapshot();
                if(state.Side!=0) Check(state.Side==side,"wrong seat");
                if(state.Steps!=last) {
                    last=state.Steps;
                    Console.WriteLine("T{0} #{1} {2} {3} {4}/{5}ms",state.Turn,last,state.Last,state.Details,state.Millis,state.Limit);
                    actions.Add(state.Last);
                    if(state.Limit==1000) times.Add(state.Millis);
                }
                if(state.Turn>=turns+1) break;
            }
            var end=s.Snapshot();
            Console.WriteLine("Seat {0} turn {1} confirmed {2} phase {3} timeouts {4} actions {5}",
                side,end.Turn,end.Completed,end.Phase,end.Timeouts,string.Join(",",actions));
            Check(end.Turn>turns && end.Timeouts==0 && actions.IsSupersetOf(new[]{"attack","move","recruit","end"}),"incomplete match");
            times.Sort();
            Console.WriteLine("Ordinary decisions median {0}ms max {1}ms",times[times.Count/2],times.Max());
        } finally {s.Cancel(); t.Wait();}
    }
    static int Main(string[] args)
    {
        try {
            SetProcessDPIAware();
            dir=args[2];
            types=new StockRules(Path.GetDirectoryName(args[0]),"en");
            if(args[1]=="unit") { UnitTests(); return 0; }
            window=ExistingGame.Find(dir);
            Check(window.Id==int.Parse(args[3]) && window.Focus(),"wrong target");
            window.StockKey(13,28);
            // A cold installation can still be on the loading screen when
            // the process first has a window. Wait for the test game's HUD.
            var ready=Stopwatch.StartNew();
            while(ready.Elapsed.TotalSeconds<45) {
                using(var f=window.Capture()) {
                    if(f.Hud && f.Active && !f.Modal) break;
                }
                Thread.Sleep(250);
            }
            Thread.Sleep(550);
            if(args[1].StartsWith("match")) Match(int.Parse(args[1].Substring(5)),int.Parse(args[4]));
            else {
                try { window.BeginStockInput(); Compare(args[1]); }
                finally { window.EndStockInput(); }
            }
            return 0;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
