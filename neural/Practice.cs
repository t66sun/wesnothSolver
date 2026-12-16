using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Local test launcher. Use the shipped practice window with a separate
// settings path and engine directory. Never overwrite the player's settings.
static class NeuralPractice
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

#if VALUE
    const string Engine = "neural-value", Model = "value.wsnn";
#elif ARENA
    const string Engine = "neural-arena", Model = "arena.wsnn";
#elif HAMLETS
    const string Engine = "neural-hamlets", Model = "hamlets.wsnn";
#else
    const string Engine = "neural-demo", Model = "demo.wsnn";
#endif

    [STAThread]
    static int Main() {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try {
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            string settings=Path.Combine(dir,"practice.txt");
            string package=Path.Combine(dir,"engines",Engine);
            foreach(var path in new[]{"NeuralDemo.exe","engine.json",Path.Combine("models",Model)})
                if(!File.Exists(Path.Combine(package,path))) throw new FileNotFoundException("Missing "+path);
            var gui=Assembly.LoadFrom(Path.GetFullPath(Path.Combine(dir,@"..\..\release\WesnothSolver.exe")));
            if(!File.Exists(settings+".engine"))
                File.WriteAllLines(settings+".engine",new[]{Engine,Model,"0"});
            var type=gui.GetType("Desktop",true);
            using(var form=(Form)Activator.CreateInstance(type,BindingFlags.NonPublic|BindingFlags.Instance,
                                                        null,new object[]{settings,60},null)) {
                form.Text="Wesnoth Solver - Neural practice";
                Application.Run(form);
            }
            return 0;
        } catch(Exception ex) {
            MessageBox.Show(ex.GetBaseException().Message,"Neural practice",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 2;
        }
    }
}
