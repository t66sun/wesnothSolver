using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Clicks and keys go only to this game HWND. No global input or clipboard.
internal sealed partial class ExistingGame
{
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window,ref Point p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    Point previousPointer,parkedPointer;
    bool parked;
    internal bool StockFocused { get { return Focused(); } }
    internal bool CanRestoreStockZoom()
    {
        if(!StockFocused) return false;
        // A save interrupted by scenario settlement can leave the gold
        // command prompt open. Zoom shortcuts would type into that prompt.
        int ink=PromptInk();
        return ink>=0 && ink<=14;
    }

    // SDL ignores window mouse messages while the real pointer is outside
    // the client. Establish mouse focus once on attach, never chase a user
    // who moves away, and restore only an untouched pointer on release.
    internal void BeginStockInput()
    {
        previousPointer=Cursor.Position;
        if(StockPointerInside()) return;
        parkedPointer=new Point(165,205);
        if(!ClientToScreen(Window,ref parkedPointer) || WindowFromPoint(parkedPointer)!=Window ||
           !StockFocused || Cursor.Position!=previousPointer) throw new InvalidOperationException("focus");
        Cursor.Position=parkedPointer;
        parked=true;
        Thread.Sleep(90);
        if(!StockPointerInside()) throw new InvalidOperationException("focus");
    }
    internal bool StockPointerInside()
    {
        var origin=Point.Empty;
        Rectangle bounds;
        Point p=Cursor.Position;
        if(!GetClientRect(Window,out bounds) || !ClientToScreen(Window,ref origin)) return false;
        bounds.Offset(origin);
        return bounds.Contains(p) && WindowFromPoint(p)==Window;
    }
    internal void EndStockInput()
    {
        if(parked && Cursor.Position==parkedPointer) Cursor.Position=previousPointer;
        parked=false;
    }
    internal string StockPath()
    {
        Root=CustomDirectory(Id);
        if(Root==null && !LocateLog())
            Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"My Games","Wesnoth1.18");
        if(!Directory.Exists(Root) || File.Exists(Path.Combine(MultiplayerProfile.Folder(Root),"cores.cfg")))
            throw new InvalidOperationException("stock_game");
        string exe;
        using(var process=new ManagementObject("Win32_Process.Handle='"+Id+"'"))
            exe=process["ExecutablePath"] as string;
        if(!Desktop.IsGame(exe)) throw new InvalidOperationException("stock_game");
        return Path.GetDirectoryName(exe);
    }
    internal string StockLanguage()
    {
        string prefs=Path.Combine(Root,"preferences");
        if(File.Exists(prefs))
            foreach(string line in File.ReadLines(prefs)) {
                if(!line.StartsWith("locale=",StringComparison.Ordinal)) continue;
                var lang=line.Substring(7).Trim('"',' ');
                if(lang.Length>0) return lang;
            }
        return System.Globalization.CultureInfo.CurrentUICulture.Name.Replace('-','_');
    }

    internal StockSight Capture()
    {
        Rectangle r;
        if(!Alive() || !GetClientRect(Window,out r) || r.Width<800 || r.Height<600 || r.Width>8192 || r.Height>4608)
            throw new InvalidOperationException("stock_layout");
        var bmp=new Bitmap(r.Width,r.Height);
        try {
            using(var g=Graphics.FromImage(bmp)) {
                IntPtr dc=g.GetHdc();
                try { if(!PrintWindow(Window,dc,3)) throw new InvalidOperationException("stock_layout"); }
                finally { g.ReleaseHdc(dc); }
            }
            return new StockSight(bmp);
        } catch { bmp.Dispose(); throw; }
    }

    internal void StockKey(int key,int scan,bool ctrl=false)
    {
        if(ctrl) { Post(256,17,1+(29<<16)); Thread.Sleep(18); }
        try {
            Post(256,key,1+(scan<<16));
            Thread.Sleep(22);
        } finally {
            if(Alive()) {
                PostMessage(Window,257,(IntPtr)key,(IntPtr)(0xc0000001L+(scan<<16)));
                if(ctrl) PostMessage(Window,257,(IntPtr)17,(IntPtr)(0xc0000001L+(29<<16)));
            }
        }
    }
    internal void StockText(string text)
    {
        foreach(char c in text) {
            if(!Char.IsLetterOrDigit(c) && c!=' ' && c!='-' && c!='\'') throw new InvalidOperationException("stock_units");
            Post(256,231,1); Post(258,c,1); Post(257,231,0xc0000001L);
        }
    }
    internal void StockSave(string slot,Func<bool> cancel)
    {
        int before=PromptInk();
        if(before<0 || cancel()) throw new InvalidOperationException("focus");
        Post(258,':',1);
        for(int n=0;;n++) {
            Thread.Sleep(35);
            if(PromptInk()>before+14) break;
            if(n>=7) throw new InvalidOperationException("prompt");
        }
        if(cancel()) return;
        StockKey(37,75);
        StockText("w "+slot);
        Thread.Sleep(40);
        if(cancel() || PromptInk()<before+14) throw new InvalidOperationException("prompt");
        StockKey(13,28);
    }

    internal void StockHover(Point p)
    {
        Post(512,0,p.X+(p.Y<<16));
        Thread.Sleep(70);
    }
    internal void StockClick(Point p,Func<bool> cancel)
    {
        int xy=p.X+(p.Y<<16);
        Post(512,0,xy);
        Thread.Sleep(55);
        StockPress(p,cancel,false);
    }
    internal void StockPress(Point p,Func<bool> cancel,bool right)
    {
        int xy=p.X+(p.Y<<16);
        if(cancel()) return;
        Post(right?516:513,right?2:1,xy);
        Thread.Sleep(35);
        if(Alive()) PostMessage(Window,right?517:514,IntPtr.Zero,(IntPtr)xy);
    }
}
