using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

// Load the shipped assembly so the smoke test exercises its actual Lua resources,
// bundled opponent, controls and executable build, without touching user settings.
class DesktopTests
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static Type desktop;
    static string settings;
    static Form window;
    static bool full;
    static Exception failure;

    static object Read(object obj,string field)
    {
        return obj.GetType().GetField(field,Hidden).GetValue(obj);
    }
    static Button Control(string name) { return (Button)window.Controls[name]; }
    static void Click(string name) { Control(name).PerformClick(); }
    static void Check(bool pass,string message)
    {
        if(!pass) throw new Exception(message);
        Console.WriteLine("PASS "+message);
    }
    static async Task Until(Func<bool> ready,int seconds=10)
    {
        var elapsed=Stopwatch.StartNew();
        while(!ready()) {
            if(elapsed.Elapsed.TotalSeconds>seconds)
                throw new TimeoutException(Control("status").Text+" | "+Control("primary").Text);
            await Task.Delay(30);
        }
    }
    static void Capture(string name)
    {
        using(var bmp=new Bitmap(window.Width,window.Height)) {
            window.DrawToBitmap(bmp,window.ClientRectangle);
            if(!window.Visible) foreach(Control child in window.Controls)
                child.DrawToBitmap(bmp,child.Bounds);
            var jpeg=ImageCodecInfo.GetImageEncoders().Single(x=>x.MimeType=="image/jpeg");
            using(var options=new EncoderParameters(1)) {
                options.Param[0]=new EncoderParameter(Encoder.Quality,94L);
                bmp.Save(Path.Combine("scratch",name+".jpg"),jpeg,options);
            }
        }
    }
    static Form Create()
    {
        var form=(Form)Activator.CreateInstance(desktop,Hidden,null,new object[]{settings,full?60:3},null);
        form.StartPosition=FormStartPosition.Manual;
        form.Location=new Point(-4000,-4000);
        form.ShowInTaskbar=false;
        return form;
    }
    static void Choose(string field,int index)
    {
        Click(field);
        var menu=(ContextMenuStrip)Read(Control(field),"menu");
        if(menu.Width!=Control(field).Width || !menu.Visible)
            throw new Exception("Unexpected menu width or visibility for "+field);
        menu.Items[index].PerformClick();
        menu.Close();
    }
    static async Task Exercise()
    {
        await Until(()=>!((bool)Read(window,"loading")));
        Check(Control("primary").Enabled && Control("primary").Text=="开始对局","Chinese startup with a ready map");
        Capture("gui-zh");
        Click("en");
        Check(Control("ours").Text=="Automatic" && Control("enemy").Text=="Loyalists" &&
            Control("primary").Text=="Start match","English setup");
        Capture("gui-en");
        using(var missing=Create()) {
            desktop.GetField("exe",Hidden).SetValue(missing,null);
            desktop.GetMethod("ActivateGame",Hidden).Invoke(missing,null);
            Check(!missing.Controls["primary"].Enabled && missing.Controls["status"].Text=="Select wesnoth.exe",
                "No game disables start and offers a file picker");
        }
        Choose("ours",6);
        Choose("enemy",2);
        Choose("opponent",1);
        Click("second");
        Click("zh");
        Check(Control("ours").Text=="纳尔迦联盟" && Control("enemy").Text=="忠勇义军" &&
            Control("opponent").Text=="原版 AI" && (bool)Read(window,"goSecond"),"Switch language without losing choices");
        Click("en");
        using(var next=Create())
            Check(next.Controls["primary"].Text=="Start match","Remember language across launches");
        Choose("ours",0);
        Choose("enemy",1);
        Choose("opponent",0);
        for(int i=1;i<=8;i++) {
            Click("next");
            await Until(()=>!(bool)Read(window,"loading"));
            Check(Control("primary").Enabled && (int)Read(window,"mapIndex")==i%8,"Map "+i);
        }
        Click("previous");
        await Until(()=>Control("primary").Enabled);
        Click("next");
        await Until(()=>Control("primary").Enabled);
        Click("first");
        Click("zh");
        Console.WriteLine("Setup working set after cycling all maps {0:F1} MiB",
            Process.GetCurrentProcess().WorkingSet64/1048576.0);
        Click("primary");
        object match=Read(window,"match");
        Check(!Control("settings").Enabled,"Engine selection locked during a match");
        await Until(()=>(int)Read(match,"Turn")>=(full?5:2) || Read(match,"Result")!=null,40);
        Check((int)Read(match,"Steps")>0 && ((IList)Read(match,"Units")).Count>2,"Live board and decision telemetry");
        Capture("match-zh");
        Click("en");
        Capture("match-en");
        Check(Control("primary").Text=="Stop match","Language switch during match");
        await Until(()=>Read(match,"Result")!=null,180);
        var result=(string)Read(match,"Result");
        Check((full?(result=="win" || result=="draw" || result=="loss"):result=="draw") &&
            !(bool)Read(match,"TimedOut"),"Verified reference match "+result+" at turn "+Read(match,"Turn")+
            " with "+Read(match,"Steps")+" decisions");
        Capture("result");
        Click("primary");
        Check(Control("ours").Visible && Control("primary").Text=="Start match","Return to setup");
        Choose("opponent",1);
        Click("second");
        Click("primary");
        match=Read(window,"match");
        await Until(()=>(int)Read(match,"Steps")>0,20);
        Click("primary");
        await Until(()=>Read(match,"Result")!=null);
        Check((string)Read(match,"Result")=="cancelled","Stop a second-seat match against Wesnoth AI");
        Click("primary");
        Click("primary");
        window.Close();
    }

    // Draw the live form without raising Shown or attaching to a real game.
    static void CampaignSwitch()
    {
        var assembly=desktop.Assembly;
        var live=assembly.GetType("LiveDesktop",true);
        var target=assembly.GetType("ExistingGame",true);
        var session=assembly.GetType("LiveSession",true);
        var game=Activator.CreateInstance(target,true);
        var root=settings+"-session";
        target.GetField("Root",Hidden).SetValue(game,root);
        target.GetField("Problem",Hidden).SetValue(game,"missing");
        using(window=(Form)Activator.CreateInstance(live,Hidden,null,new object[]{settings},null)) {
            live.GetField("game",Hidden).SetValue(window,game);
            live.GetMethod("UpdateView",Hidden).Invoke(window,null);
            var toggle=(CheckBox)window.Controls["fortune"];
            var finish=(CheckBox)window.Controls["reserveFinish"];
            Check(!finish.Checked && finish.Enabled && finish.Text=="保留最后一步","Manual finish defaults off");
            Check(!toggle.Checked && toggle.Enabled && toggle.Text=="战役作弊","Campaign cheat defaults off");
            Capture("fortune-off");
            var init=window.Controls["initialize"];
            var take=window.Controls["primary"];
            Check(!init.Enabled && !take.Enabled && init.Text=="初始化" && take.Text=="接管当前方","Wait for a game before initializing");
            Check(init.Right<take.Left && init.Height==take.Height && init.Width<take.Width && init.Top==take.Top,
                  "Narrower initialization button aligned with takeover");
            target.GetField("Problem",Hidden).SetValue(game,null);
            target.GetField("Id",Hidden).SetValue(game,12345);
            live.GetMethod("UpdateView",Hidden).Invoke(window,null);
            Check(init.Enabled && !take.Enabled,"Local game requires explicit initialization");
            Capture("local-init-zh");
            var prep=Activator.CreateInstance(session,Hidden,null,new object[]{game,false,false},null);
            session.GetField("InitializeOnly",Hidden).SetValue(prep,true);
            session.GetMethod("Install",Hidden).Invoke(prep,null);
            try {
                string dir=(string)Read(prep,"folder");
                Check(File.Exists(Path.Combine(dir,"attach.lua")) && File.Exists(Path.Combine(dir,"initialize.lua"))
                      && Directory.GetFiles(dir).Length==2,"Initialization has no active session, AI or cheat files");
            } finally { session.GetMethod("Cleanup",Hidden).Invoke(prep,null); }
            live.GetField("initializedGame",Hidden).SetValue(window,game);
            finish.Checked=true;
            Check(init.Enabled && take.Enabled && !toggle.Checked,"Manual finish is independent after initialization");
            toggle.Checked=true;
            live.GetMethod("Switch",Hidden).Invoke(window,new object[]{true});
            Check(toggle.Checked && toggle.Text=="Campaign cheat" && finish.Checked && finish.Text=="Finish manually","Language change keeps both choices");
            Capture("fortune-on");
            var multiplayer=(CheckBox)window.Controls["multiplayer"];
            Check(!multiplayer.Checked && multiplayer.Enabled,"Multiplayer is opt-in");
            Check(init.Text=="Initialize" && take.Text=="Take control" && toggle.Left>multiplayer.Left &&
                  finish.Left==toggle.Left,"Localized controls and indented options");
            multiplayer.Checked=true;
            Check(!toggle.Checked && !toggle.Enabled && finish.Enabled,"Multiplayer blocks campaign cheats");
            Check(init.Text=="No setup" && !init.Enabled && Control("stock").Text=="Stock game",
                "Stock multiplayer connects directly without a launcher");
            live.GetField("game",Hidden).SetValue(window,game);
            live.GetField("initializedGame",Hidden).SetValue(window,null);
            live.GetMethod("UpdateView",Hidden).Invoke(window,null);
            Check(take.Enabled && !init.Enabled,"Stock takeover does not require a Lua connection");
            using(var reopened=(Form)Activator.CreateInstance(live,Hidden,null,new object[]{settings},null))
                Check(((CheckBox)reopened.Controls["multiplayer"]).Checked && !(bool)Read(reopened,"useProfile"),
                      "Remember stock game without switching profiles");
            Capture("stock-en");
            live.GetMethod("Switch",Hidden).Invoke(window,new object[]{false});
            Check(Control("stock").Text=="原版窗口" && init.Text=="免初始化","Stock mode in Chinese");
            Capture("stock-zh");
            live.GetMethod("Switch",Hidden).Invoke(window,new object[]{true});
            live.GetMethod("SetRoute",Hidden).Invoke(window,new object[]{true});
            Check(init.Text=="Launch game" && init.Enabled && !take.Enabled,
                  "Launch an isolated client instead of attaching to a stock window");
            Capture("multiplayer-en");
            live.GetMethod("Switch",Hidden).Invoke(window,new object[]{false});
            Check(multiplayer.Checked && multiplayer.Text=="免调试多人模式" &&
                  init.Text=="启动游戏","Multiplayer launch in Chinese");
            Capture("multiplayer-zh");
            using(var reopened=(Form)Activator.CreateInstance(live,Hidden,null,new object[]{settings},null))
                Check(((CheckBox)reopened.Controls["multiplayer"]).Checked && (bool)Read(reopened,"useProfile"),
                      "Retain existing separate client settings");
            var mp=Activator.CreateInstance(session,Hidden,null,new object[]{game,false,false},null);
            session.GetField("MultiplayerRoot",Hidden).SetValue(mp,root);
            session.GetMethod("Install",Hidden).Invoke(mp,null);
            try {
                string dir=(string)Read(mp,"folder");
                Check(File.Exists(Path.Combine(dir,"bot.lua")) && !File.Exists(Path.Combine(dir,"fortune.lua"))
                      && !File.Exists(Path.Combine(dir,"attach.lua")),"No debug or RNG scripts in multiplayer");
            } finally { session.GetMethod("Cleanup",Hidden).Invoke(mp,null); }
            multiplayer.Checked=false;
            Check(!toggle.Checked && toggle.Enabled,"Returning to local mode keeps cheats off");
            live.GetField("game",Hidden).SetValue(window,game);
            target.GetField("Window",Hidden).SetValue(game,window.Handle);
            target.GetField("Id",Hidden).SetValue(game,Process.GetCurrentProcess().Id);
            foreach(bool enabled in new[]{false,true}) {
                toggle.Checked=enabled;
                finish.Checked=!enabled;
                var connection=Activator.CreateInstance(session,Hidden,null,new object[]{game,enabled,finish.Checked},null);
                live.GetField("session",Hidden).SetValue(window,connection);
                live.GetMethod("UpdateView",Hidden).Invoke(window,null);
                    Check(!init.Enabled && !toggle.Enabled && !finish.Enabled && !multiplayer.Enabled &&
                        !Control("settings").Enabled,"Modes and engine are locked during takeover");
                session.GetMethod("Install",Hidden).Invoke(connection,null);
                string folder=(string)Read(connection,"folder");
                try {
                    Check(File.Exists(Path.Combine(folder,"fortune.lua"))==enabled,"Optional module installed only on request");
                    Check(!File.Exists(Path.Combine(folder,"attach.lua")) && !File.Exists(Path.Combine(folder,"initialize.lua")),
                          "Takeover cannot inject the initialization scripts");
                    Check(File.Exists(Path.Combine(folder,"finish.txt"))==finish.Checked,"Manual finish flag installed independently");
                    string token=(string)Read(connection,"token");
                    string log=Path.Combine(folder,"test.log");
                    File.WriteAllText(log,token+" SETTLE\n"+(enabled?token+" STOP finished\n":""));
                    var clock=Stopwatch.StartNew();
                    using(var stream=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.Read,4096,FileOptions.DeleteOnClose))
                        session.GetMethod("Listen",Hidden).Invoke(connection,new object[]{stream});
                    Check((string)Read(Read(connection,"state"),"Phase")==(enabled?"finished":"objective") &&
                        (enabled || clock.ElapsedMilliseconds>=3000),"Settlement waits for a result or releases after grace period");
                    session.GetMethod("Cancel",Hidden).Invoke(connection,null);
                    Check(!File.Exists(Path.Combine(folder,"active.txt")),"Release removes the session flag");
                } finally {
                    session.GetMethod("Cleanup",Hidden).Invoke(connection,null);
                    live.GetField("session",Hidden).SetValue(window,null);
                }
                Check(!Directory.Exists(folder),"Session files removed");
            }
        }
        Directory.Delete(Path.Combine(root,"data","add-ons"));
        Directory.Delete(Path.Combine(root,"data"));
        Directory.Delete(root);
        using(var fresh=(Form)Activator.CreateInstance(live,Hidden,null,new object[]{settings},null))
            Check(!((CheckBox)fresh.Controls["fortune"]).Checked,"Opt-in is never saved");
        File.Delete(settings);
    }

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        full=Array.IndexOf(args,"-full")>=0;
        settings=Path.GetFullPath(Path.Combine("scratch","test-settings-"+Guid.NewGuid().ToString("N")));
        desktop=Assembly.LoadFrom(Path.Combine("release","WesnothSolver.exe")).GetType("Desktop",true);
        try {
            CampaignSwitch();
            if(Array.IndexOf(args,"-switch-only")>=0) return 0;
            window=Create();
            window.Shown+=async (s,e)=>{
                try { await Exercise(); }
                catch(Exception ex) { failure=ex; window.Close(); }
            };
            Application.Run(window);
            if(failure!=null) {
                Console.Error.WriteLine(failure);
                return 1;
            }
            Check(Read(window,"game")==null && window.IsDisposed,"Close during startup");
            Console.WriteLine("GUI test host peak working set {0:F1} MiB",
                Process.GetCurrentProcess().PeakWorkingSet64/1048576.0);
            return 0;
        } finally { if(File.Exists(settings)) File.Delete(settings); }
    }
}
