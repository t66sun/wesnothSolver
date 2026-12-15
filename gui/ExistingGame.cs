using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

// A connection is bound to one already visible game and the output log created
// when that process started. No process launch, global keystrokes or clipboard.
internal sealed partial class ExistingGame
{
    internal int Id;
    internal IntPtr Window;
    internal string Log, Root;
    internal DateTime Started;
    internal string Problem;

    internal static ExistingGame Find(string profile=null)
    {
        var result=new ExistingGame {Problem="missing"};
        foreach(var p in Process.GetProcessesByName("wesnoth")) using(p) {
            try {
                if(p.MainWindowHandle==IntPtr.Zero) continue;
                if(profile!=null && !String.Equals(CustomDirectory(p.Id),profile,StringComparison.OrdinalIgnoreCase)) continue;
                if(result.Id!=0) return new ExistingGame {Problem="multiple"};
                result.Id=p.Id;
                result.Started=p.StartTime;
                result.Window=p.MainWindowHandle;
                result.Problem=null;
            } catch(InvalidOperationException) { }
        }
        return result;
    }

    static string CustomDirectory(int id)
    {
        // Query just this game's launch options. Custom userdata directories are
        // common in portable installations and when running isolated tests.
        try {
            using(var p=new ManagementObject("Win32_Process.Handle='"+id+"'")) {
                string args=(string)p["CommandLine"]??"";
                var m=Regex.Match(args,@"(?:^|\s)--userdata-dir(?:=|\s+)(?:""([^""]+)""|(\S+))");
                if(m.Success) {
                    string path=m.Groups[1].Success?m.Groups[1].Value:m.Groups[2].Value;
                    if(Path.IsPathRooted(path)) return path;
                }
            }
        } catch(ManagementException) { } catch(UnauthorizedAccessException) { } catch(COMException) { }
        return null;
    }

    internal bool LocateLog()
    {
        string custom=CustomDirectory(Id);
        var roots=new List<string>();
        if(custom!=null) roots.Add(custom);
        else {
            var profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach(string doc in new[]{Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(profile,"Documents"),Path.Combine(profile,"OneDrive","Documents"),
                Path.Combine(profile,"OneDrive","文档")})
                roots.Add(Path.Combine(doc,"My Games","Wesnoth1.18"));
        }
        double best=30;
        foreach(string root in roots.Distinct(StringComparer.OrdinalIgnoreCase)) {
            string logs=Path.Combine(root,"logs");
            if(!Directory.Exists(logs)) continue;
            foreach(var f in new DirectoryInfo(logs).GetFiles("wesnoth-*.out.log")) {
                double delta=Math.Abs((f.CreationTime-Started).TotalSeconds);
                if(delta>=best) continue;
                Root=root; Log=f.FullName; best=delta;
            }
        }
        return Log!=null;
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int mode);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dest,int flags);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rectangle rect);

    internal bool Alive()
    {
        int pid;
        return GetWindowThreadProcessId(Window,out pid)!=0 && pid==Id;
    }

    bool Focused() { return GetForegroundWindow()==Window && Alive(); }

    // Each mode registers a hotkey-only menu item in its own game kernel.
    internal bool Wake()
    {
        if(!Focused()) return false;
        Post(0x100,119,1+(66<<16)); // F8
        Thread.Sleep(35);
        if(Alive()) PostMessage(Window,0x101,(IntPtr)119,(IntPtr)(0xc0000001L+(66<<16)));
        return true;
    }

    internal bool Focus()
    {
        if(!Alive()) return false;
        if(IsIconic(Window)) { ShowWindowAsync(Window,9); Thread.Sleep(200); }
        SetForegroundWindow(Window);
        for(int i=0;i<15 && !Focused();i++) Thread.Sleep(40);
        Thread.Sleep(150);
        return Focused();
    }

    void Post(int msg,int key,long value)
    {
        if(!Focused() || !PostMessage(Window,msg,(IntPtr)key,(IntPtr)value))
            throw new InvalidOperationException("focus");
    }

    void Key(int key,int scan)
    {
        Post(0x100,key,1+(scan<<16));
        Thread.Sleep(42);
        Post(0x101,key,0xc0000001L+(scan<<16));
        if(key!=13) Thread.Sleep(140);
    }

    // Check that ':' actually opened the game's gold command prompt. If a
    // dialog, chat box or a remapped hotkey intercepted it, do not press Enter.
    int PromptInk()
    {
        Rectangle bounds;
        if(!GetClientRect(Window,out bounds) || bounds.Width<600 || bounds.Height<300) return -1;
        using(var bmp=new Bitmap(bounds.Width,bounds.Height)) {
            using(var g=Graphics.FromImage(bmp)) {
                IntPtr dc=g.GetHdc();
                try { if(!PrintWindow(Window,dc,3)) return -1; }
                finally { g.ReleaseHdc(dc); }
            }
            int count=0;
            for(int y=bmp.Height-88;y<bmp.Height;y++) for(int x=2;x<190;x++) {
                var c=bmp.GetPixel(x,y);
                if(c.R>210 && c.G>177 && c.B<82) count++;
            }
            return count;
        }
    }

    internal bool Command(string value,Func<bool> cancelled)
    {
        if(!Focused() || cancelled()) return false;
        int before=PromptInk();
        if(before<0) return false;
        Post(0x102,':',1);
        Thread.Sleep(295);
        if(!Focused() || PromptInk()<before+15) return false;
        // SDL expects a key event before text input. Left on an empty line
        // avoids depending on the current keyboard layout or input method.
        Key(37,75);
        foreach(char c in value) {
            if(cancelled()) return false;
            Post(0x100,231,1);
            Post(0x102,c,1);
            Post(0x101,231,0xc0000001L);
            Thread.Sleep(3);
        }
        Thread.Sleep(150);
        if(cancelled() || PromptInk()<before+15) return false;
        Key(13,28);
        if(value=="debug") Thread.Sleep(230);
        return true;
    }
}
