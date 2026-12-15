using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed partial class Desktop
{
    static readonly Color Friendly=Color.FromArgb(47,125,182);
    static readonly Color Hostile=Color.FromArgb(175,62,46);
    const TextFormatFlags Center=TextFormatFlags.HorizontalCenter;
    const TextFormatFlags RightAlign=TextFormatFlags.Right;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;
        using(var line=new Pen(Theme.Brass)) {
            g.DrawLine(line,0,D(58),Width,D(58));
            g.DrawLine(line,D(23),D(583),Width-D(23),D(583));
        }
        using(var line=new Pen(Theme.Border)) g.DrawLine(line,D(868),D(19),D(868),D(39));
        Theme.Crest(g,Box(25,9,40,40));
        Theme.Label(g,Text,title,Theme.Gold,Box(78,1,580,54));
        DrawMap(g);
        Theme.Label(g,Atlas.Maps[mapIndex].Name(english),body,Theme.Text,Box(78,527,416,48),Center);
        if(match==null) {
            Theme.Label(g,T("我方阵营","Your faction"),body,Theme.Gold,Box(583,79,386,34));
            Theme.Label(g,T("敌方阵营","Enemy faction"),body,Theme.Gold,Box(583,186,386,34));
            Theme.Label(g,T("对手","Opponent"),body,Theme.Gold,Box(583,293,386,34));
            Theme.Label(g,T("行动顺序","Turn order"),body,Theme.Gold,Box(583,400,386,34));
        } else DrawMatch(g);
    }

    void DrawMap(Graphics g)
    {
        var r=MapArea;
        if(image!=null) {
            g.DrawImageUnscaled(image,r.Location);
            atlas.DrawFlags(g,r,goSecond);
        }
        else Theme.Label(g,loading?T("正在绘制地图…","Drawing map…"):
            exe==null?T("请先选择 wesnoth.exe","Select wesnoth.exe to preview maps"):
            T("无法读取这张地图","Map unavailable"),body,Theme.Muted,r,Center);
        using(var p=new Pen(Theme.Brass,D(2))) {
            g.DrawRectangle(p,Rectangle.Inflate(r,D(3),D(3)));
            p.Width=1; p.Color=Theme.Gold;
            g.DrawRectangle(p,r);
            foreach(int dx in new[]{1,-1}) foreach(int dy in new[]{1,-1}) {
                int x=dx==1?r.Left:r.Right, y=dy==1?r.Top:r.Bottom;
                var a=new Point(x+D(10)*dx,y-D(3)*dy);
                var b=new Point(x+D(10)*dx,y+D(10)*dy);
                var c=new Point(x-D(3)*dx,y+D(10)*dy);
                using(var ink=new Pen(Theme.Night,D(4))) g.DrawLines(ink,new[]{a,b,c});
                g.DrawLines(p,new[]{a,b,c});
            }
        }
        if(match==null || atlas==null) return;
        var previous=g.SmoothingMode;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var blue=new SolidBrush(Friendly))
        using(var red=new SolidBrush(Hostile))
        using(var rim=new Pen(Color.FromArgb(48,33,20),D(2)))
        using(var trim=new Pen(Color.FromArgb(255,234,178),scale))
        using(var gem=new SolidBrush(Theme.Gold)) {
            foreach(var unit in match.Units) {
                var point=atlas.Position(unit.X,unit.Y,r);
                float x=point.X,y=point.Y;
                float radius=unit.Leader?D(9):D(6);
                g.FillEllipse(unit.Enemy?red:blue,x-radius,y-radius,2*radius,2*radius);
                g.DrawEllipse(rim,x-radius,y-radius,2*radius,2*radius);
                radius-=scale;
                g.DrawEllipse(trim,x-radius,y-radius,2*radius,2*radius);
                if(unit.Leader) {
                    float d=D(5);
                    g.FillPolygon(gem,new[]{new PointF(x,y-d),new PointF(x+d,y),
                        new PointF(x,y+d),new PointF(x-d,y)});
                }
            }
        }
        g.SmoothingMode=previous;
    }

    string MatchTitle()
    {
        switch(match.Result) {
            case "win": return T("胜利","Victory");
            case "loss": return T("战败","Defeat");
            case "draw": return T("和棋","Draw");
            case "cancelled": return T("已停止","Stopped");
            case "error": return T("对局中断","Interrupted");
            default: return stopping?T("正在停止…","Stopping…"):
                match.Turn==0?T("正在开局…","Starting…"):T("对局中","In progress");
        }
    }

    void DrawMatch(Graphics g)
    {
        var sides=FactionNames();
        var turn=match.Turn==0?"":T("第 "+match.Turn+" 回合","Turn "+match.Turn);
        Theme.Label(g,MatchTitle(),headline,Theme.Gold,Box(583,80,240,46));
        Theme.Label(g,turn,body,Theme.Text,Box(823,80,146,46),RightAlign);
        using(var line=new Pen(Color.FromArgb(112,Theme.Border))) {
            foreach(int y in new[]{142,303,444}) g.DrawLine(line,D(583),D(y),D(969),D(y));
        }
        Theme.Label(g,T("部队","Units"),small,Theme.Muted,Box(797,157,70,34),RightAlign);
        Theme.Label(g,T("村庄","Villages"),small,Theme.Muted,Box(875,157,94,34),RightAlign);
        for(int i=0;i<2;i++) {
            int y=195+48*i;
            using(var dot=new SolidBrush(i==0?Friendly:Hostile)) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.FillEllipse(dot,Box(583,y+14,12,12));
                g.SmoothingMode=SmoothingMode.Default;
            }
            Theme.Label(g,sides[i==0?match.Faction:enemy.Index],body,Theme.Text,Box(607,y,193,40));
            string units=(i==0?match.Allies:match.Units.Count-match.Allies).ToString();
            string villages=(i==0?match.Villages:match.EnemyVillages).ToString();
            Theme.Label(g,match.Turn==0?"–":units,body,Theme.Text,Box(805,y,62,40),RightAlign);
            Theme.Label(g,match.Turn==0?"–":villages,body,Theme.Text,Box(890,y,79,40),RightAlign);
        }
        var names=new[]{T("我方金币","Your gold"),T("已执行步数","Decisions"),T("上一步用时","Last decision")};
        var values=new[]{match.Turn==0?"–":match.Gold.ToString(),match.Steps.ToString(),
            match.Steps==0?"–":match.Millis+" / "+match.Budget+" ms"};
        for(int i=0;i<names.Length;i++) {
            int y=315+39*i;
            Theme.Label(g,names[i],small,Theme.Muted,Box(583,y,166,38));
            Theme.Label(g,values[i],body,Theme.Text,Box(742,y,227,38),RightAlign);
        }
        Theme.Label(g,T("蓝色为我方，菱形标记首领","Blue marks your side. Diamonds mark leaders."),
            small,Theme.Muted,Box(583,455,386,30));
        Theme.Label(g,T("地图显示我方最近一次决策前的战况","Board shown before your latest decision."),
            small,Theme.Muted,Box(583,484,386,30));
    }
}
