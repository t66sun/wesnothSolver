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
        var cells=StockSearch.Reach(b,b.Ours[0],4,b.Enemy);
        Check(!cells.Contains(2001) && cells.Contains(1002),"movement");
        Check(types.Find("Cavalryman").CostTo(Board.Terrain("Gg^Fp",1))==3 &&
              types.Find("Elvish Fighter").CostTo(Board.Terrain("Gg^Fp",1))==1,"forest cost");
        Check(new StockSearch(b,types,new HashSet<int>()).Pick(false).Name=="attack","planning");
        File.WriteAllText(file,File.ReadAllText(file).Replace("controller=human","controller=ai"));
        try { Board.Load(file,(p,c)=>true); throw new Exception("accepted AI turn"); }
        catch(InvalidOperationException e) { Check(e.Message=="human","invalid turn"); }
        Console.WriteLine("PASS stock visibility, ownership, movement and attack");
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
        return StockSearch.Reach(b,u,speed,b.Enemy).Where(k=>Board.X(k)==Board.X(u.Pos)).Max();
    }
    static void Compare(string mode)
    {
        for(int i=0;i<8;i++) {window.StockKey(189,12); Thread.Sleep(110);}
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
            Thread.Sleep(550);
            if(args[1].StartsWith("match")) Match(int.Parse(args[1].Substring(5)),int.Parse(args[4]));
            else Compare(args[1]);
            return 0;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
