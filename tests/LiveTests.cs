using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

// This test operates an explicitly selected, already running local test match.
// It never launches Wesnoth or closes the game after releasing its side.
class LiveTests
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static Form form;
    static Process game;
    static Exception failure;
    static object Read(object obj,string member) { return obj.GetType().GetField(member,Hidden).GetValue(obj); }
    static object Info(string member) { return Read(Read(form,"info"),member); }
    static void Click(string name) { ((Button)form.Controls[name]).PerformClick(); }
    static void Check(bool condition,string label)
    {
        if(!condition) throw new Exception(label+" failed. "+Info("Phase")+" "+Info("Details"));
        Console.WriteLine("PASS "+label);
    }
    static void Capture(string name)
    {
        using(var bmp=new Bitmap(form.Width,form.Height)) {
            form.DrawToBitmap(bmp,form.ClientRectangle);
            bmp.Save("scratch/"+name+".png",ImageFormat.Png);
        }
    }
    static async Task Reconnect(string mode)
    {
        var toggle=(CheckBox)form.Controls["fortune"];
        bool crossTurn=mode!="sameturn";
        int attempt=0,side=0,turn=0;
        foreach(bool cheat in crossTurn?new[]{false,true}:new[]{false,true,false}) {
            Check(toggle.Enabled && !toggle.Checked,"Released campaign switch defaults off");
            toggle.Checked=cheat;
            form.Activate();
            Click("primary");
            var watch=Stopwatch.StartNew();
            bool wait=attempt++==0 && crossTurn;
            bool queued=false;
            while(Read(form,"session")!=null && watch.Elapsed.TotalSeconds<240 &&
                (wait?(string)Info("Phase")!="waiting":(int)Info("Steps")<2)) {
                queued|=(string)Info("Phase")=="queued";
                await Task.Delay(35);
            }
            if(wait) Check((string)Info("Phase")=="waiting","Stop while the other sides are playing");
            Check(Read(form,"session")!=null && (int)Info("Steps")>=(wait?1:2) && (int)Info("Completed")>=1,
                "Reconnected on turn "+Info("Turn")+" with cheat "+cheat);
            Check((bool)Info("Fortune")==cheat,"Wesnoth confirmed the selected mode");
            if(attempt==1) { side=(int)Info("Side"); turn=(int)Info("Turn"); }
            else {
                Check((int)Info("Side")==side,"Only the original side resumed");
                if(crossTurn) Check((int)Info("Turn")==turn+1,"Reconnected on the next turn");
                if(mode=="duringwait") Check(queued,"Waited without submitting another console command");
            }
            Click("primary");
            for(int i=0;i<120 && Read(form,"session")!=null;i++) await Task.Delay(40);
            Check((string)Info("Phase")=="released" && !game.HasExited,"Release without leaving the map");
            if(wait && mode=="afterwait") {
                var pending=Read(form,"pending");
                string marker=Read(pending,"Token")+" STOP released";
                string log=(string)Read(pending,"Log");
                watch.Restart();
                using(var stream=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(stream)) {
                    stream.Position=(long)Read(pending,"Position");
                    while(!reader.ReadToEnd().Contains(marker)) {
                        if(watch.Elapsed.TotalSeconds>240) throw new TimeoutException(marker);
                        await Task.Delay(100);
                    }
                }
                await Task.Delay(500);
            }
        }
    }
    static async Task Exercise(string reconnect)
    {
        await Task.Delay(250);
        Check((int)Read(Read(form,"game"),"Id")==game.Id,"Only the requested game window is present");
        Check(!form.Controls["primary"].Enabled && form.Controls["initialize"].Enabled && Read(form,"session")==null,
              "Startup leaves control with the human");
        Capture("takeover-start");
        for(int attempt=0;attempt<2;attempt++) {
            form.Activate();
            Click("initialize");
            Check(!form.Controls["primary"].Enabled && Read(form,"session")!=null,"Initialize without taking control");
            for(int i=0;i<240 && Read(form,"session")!=null;i++) await Task.Delay(75);
            Check((string)Info("Phase")=="initialized" && (int)Info("Steps")==0 && form.Controls["primary"].Enabled,
                  "Initialized with no action");
            if(attempt==1) Check((string)Info("Details")=="INIT reused","Reuse the Lua handler");
        }
        Capture("local-ready-zh");
        if(reconnect!=null) { await Reconnect(reconnect); return; }
        form.Activate();
        Click("primary");
        var watch=Stopwatch.StartNew();
        int first=0,last=0,peak=0;
        bool acted=false,captured=false;
        while(Read(form,"session")!=null && watch.Elapsed.TotalSeconds<120) {
            await Task.Delay(45);
            int step=(int)Info("Steps");
            if(step>last) {
                int time=(int)Info("Millis"),limit=(int)Info("Limit"),turn=(int)Info("Turn");
                if(first==0) first=turn;
                Console.WriteLine("PID {0} {1} side {2} {3}, turn {4}, step {5}, {6}, {7}/{8} ms",
                    game.Id,Info("Scenario"),Info("Side"),Info("Faction"),turn,step,Info("Last"),time,limit);
                if(time>limit) throw new Exception("Decision deadline exceeded");
                last=step; peak=Math.Max(peak,time);
                if((string)Info("Last")!="end") acted=true;
                if(step>=2 && !captured) {
                    Capture("takeover-zh");
                    Click("en");
                    Capture("takeover-en");
                    Click("zh");
                    captured=true;
                }
            }
            if(acted && (int)Info("Completed")>=2 && (int)Info("Turn")>first && last>2) break;
        }
        Check(acted && (int)Info("Completed")>=2 && (int)Info("Turn")>first,"Cross-turn decisions in the same game");
        Check(!game.HasExited && Process.GetProcessesByName("wesnoth").Length==1,"No second game process");
        Click("primary");
        for(int i=0;i<120 && Read(form,"session")!=null;i++) await Task.Delay(40);
        Check((string)Info("Phase")=="released" && !game.HasExited,"Release without closing the game");
        Capture("takeover-released");
        Console.WriteLine("Observed {0} decisions, max {1} ms",last,peak);
    }

    // Offline Hamlets. Stock AI controls side one, the human is side two.
    static async Task Multiplayer()
    {
        await Task.Delay(300);
        Check(((CheckBox)form.Controls["multiplayer"]).Checked && !form.Controls["fortune"].Enabled
            && !form.Controls["initialize"].Enabled && form.Controls["primary"].Enabled,
            "Multiplayer starts idle without local initialization or a campaign cheat");
        Check((int)Read(Read(form,"game"),"Id")==game.Id,"Isolated profile selects the correct process");
        form.Activate();
        Click("primary");
        var watch=Stopwatch.StartNew();
        while(Read(form,"session")!=null && watch.Elapsed.TotalSeconds<110) {
            if((int)Info("Turn")>=8 && (int)Info("Completed")>0) break;
            await Task.Delay(100);
        }
        Check((int)Info("Side")==2 && (int)Info("Turn")>=8 && !(bool)Info("Fortune") &&
            (int)Info("Timeouts")==0,"Played at least seven turns as side two without a timeout");
        Capture("multiplayer-turn");
        Click("primary");
        for(int i=0;i<80 && Read(form,"session")!=null;i++) await Task.Delay(100);
        Check((string)Info("Phase")=="released" && !game.HasExited,"Release control with game still open");
    }

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        game=Process.GetProcessById(int.Parse(args[0]));
        if(game.ProcessName.ToLowerInvariant()!="wesnoth") throw new Exception("Wrong process");
        bool mp=args.Length==3 && args[1]=="--multiplayer";
        var settings=mp?Path.Combine(args[2],"settings.txt"):Path.GetFullPath("scratch/live-settings-"+Guid.NewGuid().ToString("N"));
        var type=Assembly.LoadFrom(Path.Combine("release","WesnothSolver.exe")).GetType("LiveDesktop",true);
        form=(Form)Activator.CreateInstance(type,Hidden,null,new object[]{settings},null);
        form.Shown+=async delegate {
            try {
                if(mp) await Multiplayer();
                else await Exercise(args.Length>1?args[1]:null);
            }
            catch(Exception e) { failure=e; }
            finally { form.Close(); }
        };
        Application.Run(form);
        if(!mp && File.Exists(settings)) File.Delete(settings);
        if(failure!=null) { Console.Error.WriteLine(failure); return 1; }
        return 0;
    }
}
