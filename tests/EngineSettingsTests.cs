using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;

class EngineSettingsTests
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    const BindingFlags Fields=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Check(bool ok,string name){
        if(!ok) throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static void Save(Form f,string name){
        using(var bitmap=new Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(bitmap,f.ClientRectangle);
            bitmap.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void Down(Control c){
        c.GetType().GetMethod("OnKeyDown",Fields).Invoke(c,new object[]{new KeyEventArgs(Keys.Down)});
    }
    static void Open(Form parent,Action<Form> exercise){
        var button=parent.Controls["settings"] as Button;
        Check(button!=null && button.Enabled,"Settings entry");
        Exception failure=null;
        using(var tick=new Timer{Interval=100}){
            tick.Tick+=(s,e)=>{
                tick.Stop();
                var modal=Application.OpenForms["engineSettings"];
                try { exercise(modal); }
                catch(Exception x){failure=x;}
                finally{ if(modal!=null && modal.Visible) modal.Close(); }
            };
            tick.Start();
            button.PerformClick();
            if(failure!=null) throw failure;
            Check(!tick.Enabled,"Opened settings");
        }
    }
    static void WaitFor(Func<bool> ready, string label) {
        var timer=System.Diagnostics.Stopwatch.StartNew();
        while(!ready()){
            if(timer.Elapsed.TotalSeconds>60) throw new TimeoutException(label);
            Application.DoEvents();
            System.Threading.Thread.Sleep(15);
        }
    }
    static object Read(object owner,string field) {
        return owner.GetType().GetField(field,Fields).GetValue(owner);
    }
    static void Play(Form form,string id){
        // The offscreen harness pumps events without Application.Run. Give
        // async practice callbacks the UI context the normal message loop supplies.
        System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var start=(Button)form.Controls["primary"];
        WaitFor(()=>start.Enabled,"Map loading");
        start.PerformClick();
        var game=Read(form,"game");
        var match=Read(form,"match");
        Check(game!=null && (string)Read(game,"engineId")==id && (bool)Read(game,"strictEngine"),
            "Practice started the selected engine in strict mode");
        WaitFor(()=>Read(form,"game")==null && start.Text=="Back to setup","Practice match");
        string result=(string)Read(match,"Result");
        Check((result=="win" || result=="draw" || result=="loss") &&
            !(bool)Read(form,"fellBack") && !(bool)Read(match,"TimedOut") && (int)Read(match,"Steps")>0,
            "Practice completed with "+id+" in "+Read(match,"Steps")+" decisions");
    }
    [STAThread]
    static int Main(string[] args){
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var a=Assembly.LoadFrom(args[0]);
        var path=Path.GetFullPath("preferences");
        string expectedEngine=args.Length>1?args[1]:"Test Engine";
        string expectedModel=args.Length>2?args[2]:"test.bin";
        try {
            foreach(string type in new[]{"LiveDesktop","Desktop"}){
                using(var form=(Form)Activator.CreateInstance(a.GetType(type),Fields,null,
                    type=="LiveDesktop"?new object[]{path}:new object[]{path,3},null)){
                    form.StartPosition=FormStartPosition.Manual;
                    form.Location=new Point(-5000,-5000);
                    form.ShowInTaskbar=false;
                    form.Show();
                    Application.DoEvents();
                    if(type=="LiveDesktop"){
                        Save(form,"main");
                        Open(form,f=>{
                            var engine=f.Controls["engine"];
                            var model=f.Controls["model"];
                            Check(engine.Text=="Wesnoth Classic" && !model.Enabled,"Classic default");
                            Save(f,"settings-zh");
                            Down(engine);Down(engine);Down(engine);
                            Check(engine.Text==expectedEngine && model.Enabled,"Discovered peer");
                            Down(model);
                            ((Button)f.Controls["refresh"]).PerformClick();
                            Check(model.Text==expectedModel,"Refresh keeps selected model");
                            ((CheckBox)f.Controls["fallback"]).Checked=false;
                            ((Button)f.Controls["done"]).PerformClick();
                        });
                        ((Button)form.Controls["en"]).PerformClick();
                    }else{
                        Open(form,f=>{
                            Check(f.Controls["done"].Text=="Done" && f.Controls["engine"].Text==expectedEngine
                                && f.Controls["model"].Text==expectedModel && !((CheckBox)f.Controls["fallback"]).Checked,
                                "Duel window restored live preferences in English");
                            Save(f,"settings-en");
                            Down(f.Controls["engine"]);
                            ((Button)f.Controls["cancel"]).PerformClick();
                        });
                        Open(form,f=>Check(f.Controls["engine"].Text==expectedEngine,"Cancel leaves selection intact"));
                        if(args.Length>3) Play(form,args[3]);
                    }
                    form.Close();
                }
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
