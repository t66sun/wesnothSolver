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
    [STAThread]
    static int Main(string[] args){
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var a=Assembly.LoadFrom(args[0]);
        var path=Path.GetFullPath("preferences");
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
                            Check(engine.Text=="Test Engine" && model.Enabled,"Discovered peer");
                            Down(model);
                            ((Button)f.Controls["refresh"]).PerformClick();
                            Check(model.Text=="test.bin","Refresh keeps selected model");
                            ((CheckBox)f.Controls["fallback"]).Checked=false;
                            ((Button)f.Controls["done"]).PerformClick();
                        });
                        ((Button)form.Controls["en"]).PerformClick();
                    }else{
                        Open(form,f=>{
                            Check(f.Controls["done"].Text=="Done" && f.Controls["engine"].Text=="Test Engine"
                                && f.Controls["model"].Text=="test.bin" && !((CheckBox)f.Controls["fallback"]).Checked,
                                "Duel window restored live preferences in English");
                            Save(f,"settings-en");
                            Down(f.Controls["engine"]);
                            ((Button)f.Controls["cancel"]).PerformClick();
                        });
                        Open(form,f=>Check(f.Controls["engine"].Text=="Test Engine","Cancel leaves selection intact"));
                    }
                    form.Close();
                }
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
