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
    static async Task Exercise()
    {
        await Task.Delay(250);
        Check((int)Read(Read(form,"game"),"Id")==game.Id,"Only the requested game window is present");
        Check((long)Read(form,"startAt")>0,"Cancellable startup");
        Capture("takeover-start");
        Click("primary");
        Check((long)Read(form,"startAt")==0 && Read(form,"session")==null,"Cancel automatic takeover");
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

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        game=Process.GetProcessById(int.Parse(args[0]));
        if(game.ProcessName.ToLowerInvariant()!="wesnoth") throw new Exception("Wrong process");
        var settings=Path.GetFullPath("scratch/live-settings-"+Guid.NewGuid().ToString("N"));
        var type=Assembly.LoadFrom(Path.Combine("release","WesnothSolver.exe")).GetType("LiveDesktop",true);
        form=(Form)Activator.CreateInstance(type,Hidden,null,new object[]{settings},null);
        form.Shown+=async delegate {
            try { await Exercise(); }
            catch(Exception e) { failure=e; }
            finally { form.Close(); }
        };
        Application.Run(form);
        if(File.Exists(settings)) File.Delete(settings);
        if(failure!=null) { Console.Error.WriteLine(failure); return 1; }
        return 0;
    }
}
