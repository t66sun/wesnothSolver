using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

// The stock two-player maps include a one-cell border. Using the file's
// zero-based indices directly gives the one-based coordinates used by Lua.
internal sealed class Atlas
{
    internal sealed class Map
    {
        internal readonly string Id, File, Chinese, English;
        internal Map(string id, string file, string zh, string en)
        {
            Id=id; File="2p_"+file+".map"; Chinese=zh; English=en;
        }
        internal string Name(bool english) { return english ? English : Chinese; }
    }

    internal static readonly Map[] Maps = {
        new Map("freelands","The_Freelands","自由之地","The Freelands"),
        new Map("ruined","Ruined_Passage","破败通路","Ruined Passage"),
        new Map("basilisk","Caves_of_the_Basilisk","蛇怪之穴 · 单挑","Caves of the Basilisk · Duel"),
        new Map("statues","Caves_of_the_Basilisk","蛇怪之穴 · 原版","Caves of the Basilisk · Original"),
        new Map("weldyn","Weldyn_Channel","维尔帝水道","Weldyn Channel"),
        new Map("hamlets","Hamlets","小村","Hamlets"),
        new Map("sullas","Sullas_Ruins","苏拉的遗迹","Sulla’s Ruins"),
        new Map("den","Den_of_Onis","鬼之巢穴","Den of Onis")
    };

    sealed class Cell
    {
        internal int X,Y,Start;
        internal string Code;
        internal bool Water { get { return Code[0]=='W'; } }
        internal bool Road { get { return Code[0]=='R' || Code.Contains("^B"); } }
    }
    readonly List<Cell> cells=new List<Cell>();
    readonly List<Cell> keeps=new List<Cell>();
    readonly Cell[,] grid;
    readonly int left,top;
    readonly float dx,dy;
    readonly Random random=new Random(42);
    const int Width=520, Height=450;
    const int Ink=0x57402c;

    internal Atlas(string exe, Map map)
    {
        string file=Path.Combine(Path.GetDirectoryName(exe),"data","multiplayer","maps",map.File);
        string[] rows=File.ReadAllLines(file);
        int columns=rows[0].Split(',').Length;
        if(columns<4 || rows.Length<4 || columns>128 || rows.Length>128)
            throw new InvalidDataException(map.File);
        grid=new Cell[columns,rows.Length];
        int right=0,bottom=0;
        left=columns; top=rows.Length;
        for(int y=1;y<rows.Length-1;y++) {
            string[] row=rows[y].Split(',');
            if(row.Length!=columns) throw new InvalidDataException(map.File);
            for(int x=1;x<columns-1;x++) {
                string code=row[x].Trim();
                if(code.StartsWith("_") || code.Length==0) continue;
                int start=code.StartsWith("1 ")?1:code.StartsWith("2 ")?2:0;
                if(start>0) code=code.Substring(2).Trim();
                var cell=new Cell { X=x,Y=y,Code=code,Start=start };
                grid[x,y]=cell;
                cells.Add(cell);
                if(start!=0) keeps.Add(cell);
                left=Math.Min(x,left); right=Math.Max(x,right);
                top=Math.Min(y,top); bottom=Math.Max(y,bottom);
            }
        }
        if(cells.Count==0) throw new InvalidDataException(map.File);
        dx=(Width-16f)/(right-left+1);
        dy=(Height-16f)/(bottom-top+1.5f);
    }

    internal PointF Position(int x,int y,Rectangle rect)
    {
        var p=Center(x,y);
        return new PointF(rect.X+p.X*rect.Width/Width,rect.Y+p.Y*rect.Height/Height);
    }
    PointF Center(int x,int y)
    {
        return new PointF(8+(x-left+.5f)*dx,8+(y-top+(x%2==0?1:.5f))*dy);
    }

    static Color Hue(int rgb,int a=255) { return Color.FromArgb(a,(rgb>>16)&255,(rgb>>8)&255,rgb&255); }
    static PointF[] Points(params float[] xy)
    {
        var pts=new PointF[xy.Length/2];
        for(int i=0;i<pts.Length;i++) pts[i]=new PointF(xy[2*i],xy[2*i+1]);
        return pts;
    }
    static void Shape(Graphics g,int fill,params float[] xy)
    {
        using(var b=new SolidBrush(Hue(fill))) g.FillPolygon(b,Points(xy));
    }
    static void Stroke(Graphics g,int c,float width,params float[] xy)
    {
        using(var pen=new Pen(Hue(c),width)) {
            pen.LineJoin=LineJoin.Round;
            g.DrawLines(pen,Points(xy));
        }
    }
    static void Spot(Graphics g,int c,int opacity,float x,float y,float w,float h)
    {
        using(var b=new SolidBrush(Hue(c,opacity))) g.FillEllipse(b,x,y,w,h);
    }
    float Jitter() { return (float)random.NextDouble()-.5f; }

    static int Tint(Cell t)
    {
        if(t.Code.Contains("^F")) return 0x899058;
        switch(t.Code[0]) {
            case 'W': return t.Code.StartsWith("Wo") ? 0x527c84 : 0x729e9f;
            case 'H': return 0xc3ad72;
            case 'X': case 'Q': case 'U': return 0x99836a;
            case 'M': return 0xb0a083;
            case 'S': return 0x98a17b;
            case 'D': return 0xdcb977;
            case 'A': return 0xeee1bf;
            case 'G': return t.Code.StartsWith("Gs") ? 0xb2b66f : 0xc6be7b;
            default: return 0xdac189;
        }
    }

    // A continuous wash beneath a faint hex lattice. Rivers are connected
    // across shared edges, with a dark bank and a second, paler ink line.
    void Ground(Graphics g)
    {
        PointF[] hex=Points(-dx*2/3,0,-dx/3,-dy/2,dx/3,-dy/2,dx*2/3,0,dx/3,dy/2,-dx/3,dy/2);
        foreach(Cell t in cells) {
            var p=Center(t.X,t.Y);
            g.TranslateTransform(p.X,p.Y);
            using(var b=new SolidBrush(Hue(Tint(t),190))) g.FillPolygon(b,hex);
            g.TranslateTransform(-p.X,-p.Y);
        }
        foreach(Cell t in cells) {
            var p=Center(t.X,t.Y);
            for(int i=0;i<8;i++) {
                float d=dx*(.5f+(float)random.NextDouble());
                Spot(g,Tint(t),36,p.X+Jitter()*dx*1.6f-d*.5f,p.Y+Jitter()*dy*1.6f-d*.45f,d,d*.9f);
            }
        }
        using(var rule=new Pen(Hue(0x654a26,66),.52f))
        using(var bank=new Pen(Hue(0x594b37,175),.85f)) {
            foreach(Cell t in cells) {
                var p=Center(t.X,t.Y);
                g.TranslateTransform(p.X,p.Y);
                int x=t.X,y=t.Y,d=x%2==0?1:-1;
                var adjacent=new[]{grid[x-1,y+Math.Min(d,0)],grid[x,y-1],grid[x+1,y+Math.Min(d,0)],
                    grid[x+1,y+Math.Max(d,0)],grid[x,y+1],grid[x-1,y+Math.Max(d,0)]};
                for(int i=0;i<6;i++) {
                    Cell n=adjacent[i];
                    var a=hex[i]; var b=hex[(i+1)%6];
                    if(n==null || i<3) g.DrawLine(rule,a,b);
                    if(t.Water && (n==null || !n.Water)) {
                        g.DrawLine(bank,a,b);
                        using(var edge=new Pen(Hue(0xffefc2,180),.65f))
                            g.DrawLine(edge,a.X*.86f,a.Y*.86f,b.X*.86f,b.Y*.86f);
                    }
                    var before=adjacent[(i+5)%6];
                    var after=adjacent[(i+1)%6];
                    bool redundant=before!=null && after!=null && before.Road && after.Road;
                    if(n!=null && n.Road && t.Road && i<3 && !redundant) {
                        var q=Center(n.X,n.Y);
                        Stroke(g,0x997142,3,0,0,q.X-p.X,q.Y-p.Y);
                        Stroke(g,0xe7ce9a,1.9f,0,0,q.X-p.X,q.Y-p.Y);
                    }
                }
                g.TranslateTransform(-p.X,-p.Y);
            }
        }
    }

    static void Peak(Graphics g,bool snow)
    {
        Shape(g,0xb59b73,-13,6,-7,-2,-4,-4,0,-12,5,-5,7,-4,13,7);
        Shape(g,0x807363,0,-12,5,-5,7,-4,13,7,5,4,0,6,2,0);
        Shape(g,0xdac8a3,-12,5,-4,-4,0,-12,-2,-2,-6,3);
        if(snow) Shape(g,0xf2e6ca,-5,-3,0,-12,6,-4,2,-6,1,-4,-1,-7,-2,-5);
        Stroke(g,Ink,.68f,-13,6,-7,-2,-4,-4,0,-12,5,-5,7,-4,13,7);
        Stroke(g,0x6f5945,.44f,-7,4,-2,-2,-1,-6);
        for(int i=0;i<5;i++) Stroke(g,0x59493a,.45f,i+1,i-5,i+4,i+.5f);
    }
    static void Pine(Graphics g,float x,float y,float f)
    {
        var s=g.Save();
        g.TranslateTransform(x,y); g.ScaleTransform(f,f);
        Spot(g,0x474126,75,-3,0,7,2.4f);
        Stroke(g,Ink,.95f,0,-3,0,2);
        Shape(g,0x474c31,-3.6f,0,-2,-3,-3,-3,0,-10,3,-3,2,-3,3.8f,0);
        Shape(g,0x798041,-3.1f,-.6f,-1,-3,-2.2f,-3,0,-9,0,-1);
        Stroke(g,0xada258,.55f,-2,-3.4f,0,-7.5f);
        g.Restore(s);
    }
    static void House(Graphics g)
    {
        Spot(g,Ink,95,-6,1,13,4);
        Shape(g,0x715338,-5,-1,2,-4,5,-2,5,3,0,4,-5,3);
        Shape(g,0xffe4ac,-4,-1,-2,-4,0,-1,0,3,-4,2);
        Shape(g,0xa35031,-2,-5,3,-5,6,-1,1,-1);
        Stroke(g,Ink,.75f,-6,0,-2,-5,3,-5,6,-1,5,-1,5,3,0,4,-5,3,-5,-1);
        Stroke(g,Ink,1.1f,-2,0,-2,3);
    }

    // The map is cached. Flags are drawn separately so changing seats is instant.
    internal void DrawFlags(Graphics g,Rectangle area,bool second)
    {
        foreach(var tile in keeps) {
            var p=Position(tile.X,tile.Y,area);
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(p.X,p.Y);
            g.ScaleTransform((float)area.Width/Width,(float)area.Height/Height);
            bool ally=tile.Start==(second?2:1);
            Shape(g,ally?0x234c75:0xa83824,0,-22,8,-23,15,-20,11,-18,14,-15,7,-17,0,-16);
            Stroke(g,Ink,.65f,0,-22,8,-23,15,-20,11,-18,14,-15,7,-17,0,-16);
            g.Restore(state);
        }
    }

    static void Castle(Graphics g)
    {
        Spot(g,0xe8cf95,170,-19,-13,38,28);
        Spot(g,Ink,95,-17,3,36,10);
        Stroke(g,Ink,1.4f,0,-22,0,-8);
        Stroke(g,0xedbe76,.6f,1,-21,7,-22,12,-20);
        for(int i=0;i<3;i++) {
            var s=g.Save();
            if(i>0) {g.TranslateTransform(i==1?-10:10,5); g.ScaleTransform(.72f,.72f);}
            Shape(g,0xecd3a2,-6,-11,6,-11,6,8,-6,8);
            Shape(g,0x8a7657,1,-11,6,-11,6,8,1,8);
            Stroke(g,Ink,1,-6,8,-6,-7,-7,-8,-7,-13,-4,-13,-4,-11,-1,-11,-1,-13,2,-13,2,-11,4,-11,4,-13,7,-13,7,-8,6,-7,6,8,-6,8);
            Stroke(g,Ink,.7f,-6,-7,6,-7);
            Stroke(g,Ink,1.55f,-2,-5,-2,-2);
            Stroke(g,Ink,1.25f,3,-5,3,-2);
            g.Restore(s);
        }
        Shape(g,0xd0b587,-8,0,8,0,8,9,0,11,-8,9);
        Stroke(g,Ink,.85f,-8,0,8,0,8,9,0,11,-8,9,-8,0);
        Spot(g,0x392c20,255,-3,2,6,7);
        Shape(g,0x392c20,-3,6,3,6,3,10,-3,10);
    }

    void Detail(Graphics g,Cell t)
    {
        var p=Center(t.X,t.Y);
        var save=g.Save();
        g.TranslateTransform(p.X,p.Y);
        float f=Math.Min(dx/16,dy/17);
        g.ScaleTransform(f,f);
        char code=t.Code[0];
        if(code=='M' || code=='X') Peak(g,code=='M');
        if(code=='H') {
            Stroke(g,0x9a794d,.7f,-9,1,-4,-3,0,-4,4,-3,9,2);
            Stroke(g,0xddc591,1,-7,1,-4,-2,0,-3);
            Stroke(g,0x9c7a4b,.6f,-3,4,1,1,4,1,7,4);
        }
        if(t.Code.Contains("^F")) {
            for(int j=0;j<3;j++) for(int i=0;i<3;i++)
                Pine(g,(i-1)*5.8f+Jitter()*4,(j-1)*5.3f+Jitter()*3+3,.86f+Jitter()*.45f);
        } else if(t.Water) {
            for(int i=0;i<3;i++) {
                float x=Jitter()*10-2,y=Jitter()*12;
                Stroke(g,0xbcd1b8,.57f,x,y,x+2,y-.5f,x+5,y);
            }
        } else if(code=='G' || code=='S') {
            for(int i=0;i<5;i++) {
                float x=Jitter()*12,y=Jitter()*13;
                Stroke(g,code=='G'?0xaea364:0x707846,.55f,x,y,x+1,y-1);
            }
        }
        if(t.Code.Contains("^V")) House(g);
        if(t.Code.Contains("^B")) {
            g.RotateTransform(t.Code.Contains("/")?35:t.Code.Contains("\\")?-35:0);
            Stroke(g,Ink,5,0,-9,0,9);
            for(int i=-8;i<=8;i+=2) Stroke(g,0xe2c18d,1.5f,-2,i,2,i);
        }
        g.Restore(save);
    }

    // A little deterministic paper grain and edge shading, rendered only on map changes.
    void Paper(Bitmap image)
    {
        var rect=new Rectangle(0,0,image.Width,image.Height);
        var data=image.LockBits(rect,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try {
            byte[] row=new byte[data.Stride];
            for(int y=0;y<image.Height;y++) {
                IntPtr address=IntPtr.Add(data.Scan0,data.Stride*y);
                Marshal.Copy(address,row,0,row.Length);
                int edgeY=Math.Min(y,image.Height-y-1);
                for(int x=0;x<image.Width;x++) {
                    int edge=Math.Min(edgeY,Math.Min(x,image.Width-x-1));
                    int bias=random.Next(-13,14)-Math.Max(0,36-edge)/2;
                    for(int i=x*4;i<x*4+3;i++) row[i]=(byte)Math.Max(0,Math.Min(255,row[i]+bias));
                }
                Marshal.Copy(row,0,address,row.Length);
            }
        } finally { image.UnlockBits(data); }
    }

    internal Bitmap Draw()
    {
        var image=new Bitmap(Width*2,Height*2,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(image)) {
            g.Clear(Hue(0xd8bc85));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(2,2);
            for(int i=0;i<1300;i++)
                Spot(g,i%2==0?0xffe9bb:0x846343,10,random.Next(-60,Width),random.Next(-50,Height),random.Next(20,100),random.Next(10,72));
            Ground(g);
            foreach(var t in cells) Detail(g,t);
            foreach(var t in keeps) {
                var p=Center(t.X,t.Y);
                var save=g.Save();
                g.TranslateTransform(p.X,p.Y);
                Castle(g);
                g.Restore(save);
            }
        }
        Paper(image);
        return image;
    }
}
