using System;
using System.Collections.Generic;
using System.Drawing;

// All coordinates below are Wesnoth logical pixels. The classic 1.18 theme
// pins the map, minimap and end-turn button to the window, not to the desktop.
internal sealed class StockSight : IDisposable
{
    readonly Bitmap frame;
    internal int W,H,Scale,Width,Height,Left,Top;
    internal StockSight(Bitmap screenshot)
    {
        frame=screenshot;
        for(int scale=1;scale<=4;scale++) {
            Scale=scale; W=frame.Width/scale; H=frame.Height/scale;
            if(W<800 || H<600) break;
            if(Rgb(W-179,H/2)==0x593d29 && Rgb(W-179,H*3/4)==0x593d29) return;
        }
        Scale=0;
    }
    public void Dispose() { frame.Dispose(); }
    internal int Rgb(int x,int y) { return frame.GetPixel(x*Scale+Scale/2,y*Scale+Scale/2).ToArgb()&0xffffff; }
    static int R(int c) { return c>>16; }
    static int G(int c) { return (c>>8)&255; }
    static int B(int c) { return c&255; }
    internal bool Hud { get { return Scale>0; } }
    internal bool Active {
        get {
            if(!Hud) return false;
            int x=H>=768?W-164:W-135,y=H>=768?H-28:H-13;
            int blue=0;
            for(int i=0;i<18;i+=2) {
                int c=Rgb(x+i,y);
                if(B(c)-R(c)>32 && G(c)>R(c)+18) blue++;
            }
            return blue>=5;
        }
    }
    internal bool Modal {
        get {
            if(!Hud) return true;
            int n=0;
            for(int y=H/2-60;y<=H/2+60;y+=8)
                for(int x=W/2-100;x<=W/2+100;x+=8) {
                    int c=Rgb(x,y);
                    if(R(c)<26 && G(c)<38 && B(c)>=25 && B(c)<=54 && B(c)>R(c)+10) n++;
                }
            return n>110;
        }
    }
    static bool Gold(int c) { return R(c)>140 && G(c)>105 && B(c)<120 && R(c)-B(c)>75; }
    // unit_advance.cfg places a single OK button at bottom right, a
    // unit preview at left and a list of portraits below the prompt.
    // Check the frame and all four edges of the selected first row.
    // Its width varies with the translation and the available advances.
    internal bool Advancement()
    {
        if(!Hud || !Modal) return false;
        const int border=0x724f2e, highlight=0xb99e4b;
        int cx=W/2,cy=H/2;
        int top=-1, right=-1;
        for(int y=Math.Max(0,cy-354);y<cy-160;y++)
            if(Rgb(cx,y)==border && Rgb(cx-110,y)==border && Rgb(cx+110,y)==border) {top=y;break;}
        if(top<0) return false;
        for(int x=W-1;x>cx+155;x--)
            if(Rgb(x,top)==border && Rgb(x,cy)==border) {right=x;break;}
        if(right<0) return false;
        int bottom=H-1-top;
        while(bottom>H-4-top && Rgb(cx,bottom)!=border) bottom--;
        if(Rgb(cx,bottom)!=border || Rgb(right,bottom)!=border ||
            Rgb(right-17,bottom-30)!=0xa27f44 || Rgb(right-80,bottom-18)!=border ||
            Rgb(right-80,bottom-42)!=0xa27f44) return false;
        int x2=right-17;
        for(int y=top+64;y<=top+105;y++) {
            if(Rgb(x2,y)!=highlight || Rgb(x2-115,y)!=highlight) continue;
            int x1=x2;
            while(x1>cx-145 && Rgb(x1-1,y)==highlight) x1--;
            if(x1<=cx-145 || x2-x1<135 || x1>=cx+145) continue;
            for(int dy=79;dy<=84;dy++) {
                if(Rgb(x1,y+dy)!=highlight || Rgb(x2,y+dy)!=highlight ||
                    Rgb((x1+x2)/2,y+dy)!=highlight) continue;
                bool edges=true;
                for(int row=1;row<dy;row+=7)
                    if(Rgb(x1,y+row)!=highlight || Rgb(x2,y+row)!=highlight) edges=false;
                if(edges) return true;
            }
        }
        return false;
    }
    // Detect both edges of the highlighted row. A recruit dialog has a
    // narrow search field above it, combat has a much wider weapon row.
    internal bool Dialog(bool recruit,bool requireRow)
    {
        int top,height;
        return DialogBounds(recruit,requireRow,out top,out height);
    }
    bool DialogBounds(bool recruit,bool requireRow,out int top,out int height)
    {
        top=height=0;
        if(!Hud || (recruit && !Modal)) return false;
        int x=W/2+(recruit?45:0);
        bool field=false;
        int last=-1000;
        for(int y=16;y<H-35;y++) {
            int r=recruit?81:195;
            if(!Gold(Rgb(x,y)) || !Gold(Rgb(x+r,y)) || !Gold(Rgb(x+2*r/3,y))) continue;
            if(!recruit && (Rgb(x-r,y)!=0xb99e4b || Rgb(x,y)!=0xb99e4b || Rgb(x+r,y)!=0xb99e4b)) continue;
            int gap=y-last;
            if(recruit && gap>=27 && gap<=34) {
                if(!requireRow) return true;
                field=true;
            }
            if(recruit && field && gap>=67 && gap<=82) return true;
            if(!recruit && gap>=80 && gap<=175) {
                top=last;
                height=gap+1;
                return true;
            }
            last=y;
        }
        return false;
    }
    // The 1.18 attack list is centered below the two unit profiles. Measure
    // its highlighted border for every click, including when the game
    // initially recommends the second weapon. Reject ambiguous layouts.
    internal int WeaponRow(int count,int wanted,out Point point)
    {
        point=Point.Empty;
        int top,height;
        if(wanted<1 || wanted>count || !DialogBounds(false,true,out top,out height)) return 0;
        int center=top+height/2;
        double row=(center-H/2-90)/(double)height+(count+1)*.5;
        int selected=(int)Math.Round(row);
        if(selected<1 || selected>count || Math.Abs(row-selected)>.36) return 0;
        int y=center+(wanted-selected)*height;
        if(y<50 || y>H-65) return 0;
        point=new Point(W/2*Scale,y*Scale);
        return selected;
    }
    static bool Margin(int c) { return R(c)>=25 && R(c)<=43 && R(c)>=G(c) && G(c)>=B(c) && R(c)-B(c)<=7; }
    bool Strip(int x,int y,bool vertical)
    {
        int clear=0;
        for(int i=-44;i<=44;i+=4) if(Margin(Rgb(x+(vertical?i:0),y+(vertical?0:i)))) clear++;
        return clear>=19;
    }
    // At minimum zoom the map border is half a hex; the usable hex width is
    // 3/4 of its diameter. Require centered margins on all four edges.
    internal bool Locate()
    {
        if(!Hud || Modal) return false;
        int cx=(W-182)/2,cy=(H+27)/2;
        // Scan from the map outwards. The repeating background in a wide
        // window can contain texture seams long before the actual board.
        int x=cx,y=cy;
        while(x>3 && !Strip(x-1,cy,false)) x--;
        while(y>28 && !Strip(cx,y-1,true)) y--;
        int w=(int)Math.Round((2.0*(cx-x)-16)/12),h=(int)Math.Round((2.0*(cy-y)-24)/16);
        if(w<3 || h<3 || w>160 || h>160) return false;
        Left=(W-182-w*12-16)/2; Top=27+(H-27-h*16-24)/2;
        if(Left<3 || Top<29 || Math.Abs(Left-x)>2 || Math.Abs(Top-y)>2 ||
           !Strip(Left-2,cy,false) || !Strip(cx,Top-2,true) ||
           !Strip(Left+12*w+17,cy,false) || !Strip(cx,Top+16*h+25,true)) return false;
        Width=w; Height=h;
        return true;
    }
    internal Point Center(int pos)
    {
        return new Point((Left+12*StockBoard.X(pos)+2)*Scale,
            (Top+16*StockBoard.Y(pos)+(StockBoard.X(pos)%2==0?8:0))*Scale);
    }
    // Classic Wesnoth 1.18 draws the same fixed-pitch position field in
    // both languages. Each column is a thresholded, 16-pixel vertical strip
    // of a digit. Check the requested coordinates, including the separator
    // and the gap after Y, so e.g. (1,2) cannot match (1,20).
    static readonly int[][] digits={
        new[]{896,8176,12312,8200,8200,12312,6192,4064,0},
        new[]{0,0,8224,8240,16376,16376,8192,8192,0},
        new[]{0,12336,14360,11272,9736,8968,8688,8288,0},
        new[]{0,6192,12312,8200,8456,8584,7920,3680,0},
        new[]{1536,1792,1408,1248,1072,16376,16376,1024,0},
        new[]{0,12416,8440,8328,8328,12680,7944,3584,0},
        new[]{0,7936,12736,8416,8368,8344,7040,3840,0},
        new[]{0,8,12296,15368,3848,968,248,24,0},
        new[]{0,7920,13304,8456,8456,8472,16368,7776,0},
        new[]{0,240,8600,12552,7432,1800,1008,224,0},
        new[]{0,28672,12288}
    };
    int PositionColumn(int x)
    {
        int top=H>=768?263:178,bits=0;
        for(int i=0;i<16;i++) if(G(Rgb(x,top+i))>88) bits|=1<<i;
        return bits;
    }
    internal bool PositionIs(int pos)
    {
        if(!Hud) return false;
        int x=W-170;
        if(pos==0) {
            for(int i=0;i<9;i++) if(PositionColumn(x+i)!=0) return false;
            return true;
        }
        string value=StockBoard.X(pos)+","+StockBoard.Y(pos);
        foreach(char c in value) {
            int errors=0;
            foreach(int mask in digits[c==','?10:c-'0']) {
                int diff=PositionColumn(x++)^mask;
                for(;diff!=0;diff&=diff-1) if(++errors>4) return false;
            }
        }
        return PositionColumn(x)==0 && PositionColumn(x+1)==0;
    }
    internal Point MarginPoint { get { return new Point(Math.Max(1,Left/2)*Scale,H/2*Scale); } }
    internal static int TeamColor(string color)
    {
        switch(color) {
            case "red": case "lightred": case "darkred": return 0xff0000;
            case "blue": return 0x0000ff;
            case "green": return 0x00ff00;
            case "purple": return 0xff00ff;
            case "black": return 0;
            case "brown": return 0xaa4600;
            case "orange": return 0xffaa00;
            case "white": return 0xffffff;
            case "teal": return 0x00ffff;
            default: return -1;
        }
    }
    internal bool Marker(int pos,string color)
    {
        if(Width<=0 || Height<=0) return false;
        int key=TeamColor(color);
        if(key<0) return false;
        int mw=H>=768?160:130,mh=H>=768?212:158;
        double ratio=Math.Min(mw/(.75*Width),mh/(double)Height);
        int miniW=(int)(Width*.75*ratio+.00001),miniH=(int)(Height*ratio+.00001);
        double sx=(double)miniW/Width,sy=(double)miniH/Height;
        int x=StockBoard.X(pos)-1,y=StockBoard.Y(pos)-1;
        int px=W-(H>=768?169:139)+(mw-miniW)/2+(int)Math.Round(x*sx+sx*.58);
        int py=(H>=768?11:10)+(mh-miniH)/2+(int)Math.Round((y+(x%2==1?.75:.25))*sy);
        int n=0;
        for(int i=-1;i<=1;i++) for(int j=-1;j<=1;j++) if(Rgb(px+i,py+j)==key) n++;
        return n>=5;
    }

    internal bool Match(StockBoard board)
    {
        if(!Active || !Locate() || Width!=board.Width || Height!=board.Height) return false;
        // Do not guess a seat from the save alone. Require a visible local
        // marker, and reject a different map or a disabled minimap.
        int count=0;
        foreach(var u in board.Ours) if(Marker(u.Pos,board.Color)) count++;
        return count>0 && count*2>=board.Ours.Count;
    }

    // The reach overlay darkens rows in an eight-pixel pattern, including
    // after auto-interruption when a scout reveals a new enemy.
    internal bool Selected {
        get {
            if(Width<3 || Height<3) return false;
            var rows=new int[8];
            for(int i=1;i<=14;i++) for(int j=1;j<=4;j++) {
                int x=Left+12*Width*i/15,y=Top+16*(Height*j/5);
                for(int n=0;n<8;n++) rows[n]+=G(Rgb(x,y+n));
            }
            int high=0,low=int.MaxValue;
            for(int i=0;i<8;i++) {
                int n=rows[i]+rows[(i+1)%8];
                high=Math.Max(high,n); low=Math.Min(low,n);
            }
            return high>0 && (high-low)*100>high*12;
        }
    }

    internal bool Darker(StockSight other,int pos)
    {
        var p=Center(pos);
        int old=0,now=0;
        for(int i=-4;i<=4;i++) for(int j=-6;j<=6;j++) {
            int x=p.X/Scale+i,y=p.Y/Scale+j;
            old+=G(other.Rgb(x,y)); now+=G(Rgb(x,y));
        }
        return old>0 && now*100<old*91;
    }

    internal int Difference(StockSight other,int pos)
    {
        var p=Center(pos);
        int d=0;
        for(int i=-5;i<=5;i++) for(int j=-6;j<=6;j++) {
            int x=p.X/Scale+i,y=p.Y/Scale+j;
            int a=Rgb(x,y),b=other.Rgb(x,y);
            d+=Math.Abs(R(a)-R(b))+Math.Abs(G(a)-G(b))+Math.Abs(B(a)-B(b));
        }
        return d/143;
    }
}
