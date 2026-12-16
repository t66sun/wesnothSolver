using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class Theme
{
    internal static readonly Color Night=Color.FromArgb(14,20,32);
    internal static readonly Color Panel=Color.FromArgb(24,33,46);
    internal static readonly Color Hover=Color.FromArgb(34,48,65);
    internal static readonly Color Blue=Color.FromArgb(6,63,89);
    internal static readonly Color Ocean=Color.FromArgb(8,82,111);
    internal static readonly Color Gold=Color.FromArgb(220,188,129);
    internal static readonly Color Brass=Color.FromArgb(173,135,75);
    internal static readonly Color Muted=Color.FromArgb(166,179,193);
    internal static readonly Color Border=Color.FromArgb(93,110,127);
    internal static readonly Color Text=Color.FromArgb(237,236,228);
    internal static readonly Color Green=Color.FromArgb(158,188,96);
    internal static readonly Color Error=Color.FromArgb(233,152,119);

    internal static void Label(Graphics g,string text,Font font,Color color,Rectangle rect,
        TextFormatFlags align=TextFormatFlags.Left)
    {
        TextRenderer.DrawText(g,text,font,rect,color,align|TextFormatFlags.SingleLine|
            TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|
            TextFormatFlags.EndEllipsis);
    }

    internal static void Crest(Graphics g,Rectangle r)
    {
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(r.X,r.Y);
        g.ScaleTransform(r.Width/40f,r.Height/40f);
        using(var pen=new Pen(Gold,1.65f))
        using(var gold=new SolidBrush(Gold))
        using(var dark=new SolidBrush(Night)) {
            g.DrawPolygon(pen,new[]{new Point(20,1),new Point(36,10),new Point(36,30),
                new Point(20,39),new Point(4,30),new Point(4,10)});
            g.FillPolygon(gold,new[]{new Point(11,29),new Point(14,17),new Point(12,15),
                new Point(12,11),new Point(15,11),new Point(15,14),new Point(18,14),
                new Point(18,11),new Point(22,11),new Point(22,14),new Point(25,14),
                new Point(25,11),new Point(28,11),new Point(28,15),new Point(26,17),new Point(29,29)});
            g.FillRectangle(dark,13,17,14,1.2f);
            g.FillEllipse(dark,17,21,6,6);
            g.FillRectangle(dark,17,24,6,6);
        }
        g.Restore(state);
    }
}

// Let the native checkbox expose its state to keyboard and screen reader users.
internal sealed class CampaignSwitch : CheckBox
{
    internal bool MainMode;
    internal CampaignSwitch()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        BackColor=Theme.Night;
        Cursor=Cursors.Hand;
        AutoSize=false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(Theme.Night);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        float u=Font.Size/17f*(MainMode?1f:.9f), y=Height/2f;
        var track=Hex(25*u,y,24*u,12*u,7*u);
        var stone=Hex((Checked?37:13)*u,y,10*u,8.66f*u,5*u);
        Color edge=Checked?Theme.Gold:MainMode?Theme.Brass:Theme.Border;
        using(var fill=new SolidBrush(Checked?Theme.Blue:Theme.Panel))
        using(var line=new Pen(edge,Math.Max(1,1.2f*u)))
        using(var knob=new SolidBrush(Checked?Theme.Gold:Enabled?Theme.Text:Theme.Border)) {
            g.FillPolygon(fill,track);
            g.DrawPolygon(line,track);
            g.FillPolygon(knob,stone);
        }
        int label=(int)(62*u);
        Theme.Label(g,Text,Font,Checked?Theme.Gold:Enabled?Theme.Text:Theme.Muted,
            new Rectangle(label,0,Width-label,Height));
        if(Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g,ClientRectangle,Theme.Gold,Theme.Night);
    }

    static PointF[] Hex(float x,float y,float w,float h,float cut)
    {
        return new[]{new PointF(x-w,y),new PointF(x-w+cut,y-h),new PointF(x+w-cut,y-h),
                     new PointF(x+w,y),new PointF(x+w-cut,y+h),new PointF(x-w+cut,y+h)};
    }
}

internal enum Kind { Field, Segment, Language, Primary, Secondary, Previous, Next, Minimize, Close, Status, Settings }

// Keep native tab order, keyboard activation, default-button and accessibility
// behaviour. Only the drawing of each button is replaced.
internal class InkButton : Button
{
    readonly Kind kind;
    bool over,down,selected;
    internal Color Indicator=Theme.Green;
    internal bool Selected {
        get { return selected; }
        set { selected=value; Invalidate(); }
    }

    internal InkButton(Kind kind)
    {
        this.kind=kind;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        BackColor=Theme.Night;
        ForeColor=Theme.Text;
        Cursor=Cursors.Hand;
        UseMnemonic=false;
        AccessibleRole=AccessibleRole.PushButton;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over=true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over=false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down=e.Button==MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down=false; Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); down=false; Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.KeyCode==Keys.Space) {down=true; Invalidate();}
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        down=false; Invalidate();
        base.OnKeyUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        var rect=ClientRectangle;
        float u=Font.Size/17f;
        int x=Width/2, y=Height/2;
        bool hot=Enabled && over;
        bool outline=kind==Kind.Field || kind==Kind.Primary || kind==Kind.Secondary || kind==Kind.Segment;
        bool accent=kind==Kind.Primary || (kind==Kind.Segment && selected);
        Color fill=outline?Theme.Panel:Theme.Night;
        if(hot) fill=kind==Kind.Close?Color.FromArgb(128,53,49):Theme.Hover;
        if(accent) fill=hot?Theme.Ocean:Theme.Blue;
        if(down && Enabled) fill=Color.FromArgb(10,36,53);
        if(!Enabled) fill=Theme.Night;
        g.Clear(fill);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if(outline) {
            var edge=Enabled && (accent || hot)?Theme.Gold:kind==Kind.Secondary && Enabled?Theme.Brass:Theme.Border;
            using(var p=new Pen(edge))
                g.DrawRectangle(p,0,0,Width-1,Height-1);
            if(kind==Kind.Primary && Enabled) using(var p=new Pen(Color.FromArgb(88,Theme.Gold)))
                g.DrawRectangle(p,3,3,Width-7,Height-7);
        }
        Color ink=Enabled?(kind==Kind.Secondary?Theme.Gold:Theme.Text):Theme.Muted;
        using(var pen=new Pen(hot?Theme.Text:Theme.Gold,Math.Max(1.4f,u*1.55f))) {
            pen.LineJoin=LineJoin.Round;
            switch(kind) {
                case Kind.Settings:
                    pen.Color=!Enabled?Theme.Border:hot?Theme.Text:Theme.Gold;
                    var points=new PointF[24];
                    for(int i=0;i<points.Length;i++) {
                        double angle=Math.PI*(i*15-7.5)/180;
                        float r=i%4<2?11*u:8*u;
                        points[i]=new PointF(x+r*(float)Math.Cos(angle),y+r*(float)Math.Sin(angle));
                    }
                    g.DrawPolygon(pen,points);
                    g.DrawEllipse(pen,x-3.5f*u,y-3.5f*u,7*u,7*u);
                    if(selected) using(var dot=new SolidBrush(Theme.Green))
                        g.FillEllipse(dot,x+10*u,y-14*u,5*u,5*u);
                    break;
                case Kind.Previous:
                case Kind.Next:
                    float dir=kind==Kind.Previous?-1:1;
                    g.DrawLines(pen,new[]{new PointF(x-dir*3*u,y-7*u),new PointF(x+dir*4*u,y),new PointF(x-dir*3*u,y+7*u)});
                    break;
                case Kind.Minimize:
                    g.DrawLine(pen,x-7*u,y+1,x+7*u,y+1);
                    break;
                case Kind.Close:
                    g.DrawLine(pen,x-6*u,y-6*u,x+6*u,y+6*u);
                    g.DrawLine(pen,x+6*u,y-6*u,x-6*u,y+6*u);
                    break;
                case Kind.Field:
                    int margin=(int)(16*u);
                    Theme.Label(g,Text,Font,ink,new Rectangle(margin,0,Width-4*margin,Height));
                    float right=Width-23*u;
                    pen.Color=hot?Theme.Gold:Theme.Muted;
                    g.DrawLines(pen,new[]{new PointF(right-6*u,y-3*u),new PointF(right,y+3*u),new PointF(right+6*u,y-3*u)});
                    break;
                case Kind.Segment:
                    if(selected) {
                        int w=TextRenderer.MeasureText(g,Text,Font,Size.Empty,TextFormatFlags.NoPadding).Width;
                        float start=x-w*.5f-12*u;
                        pen.Width=2*u;
                        g.DrawLines(pen,new[]{new PointF(start,y),new PointF(start+4*u,y+4*u),new PointF(start+13*u,y-5*u)});
                        rect.X+=(int)(11*u);
                    }
                    Theme.Label(g,Text,Font,ink,rect,TextFormatFlags.HorizontalCenter);
                    break;
                case Kind.Language:
                    Theme.Label(g,Text,Font,selected?Theme.Gold:Theme.Muted,rect,TextFormatFlags.HorizontalCenter);
                    if(selected) g.DrawLine(pen,x-13*u,Height-5,x+13*u,Height-5);
                    break;
                case Kind.Status:
                    using(var b=new SolidBrush(Indicator)) g.FillEllipse(b,3*u,y-5*u,10*u,10*u);
                    rect.X=(int)(24*u); rect.Width-=rect.X;
                    Theme.Label(g,Text,Font,hot?Theme.Gold:ink,rect);
                    break;
                default:
                    Theme.Label(g,Text,Font,ink,rect,TextFormatFlags.HorizontalCenter);
                    break;
            }
        }
        if(Focused && ShowFocusCues) {
            using(var p=new Pen(Theme.Gold) {DashStyle=DashStyle.Dot})
                g.DrawRectangle(p,5,5,Width-11,Height-11);
        }
    }
}

internal sealed class Choice : InkButton
{
    readonly ContextMenuStrip menu;
    string[] values;
    string caption;
    int index;
    internal event Action Changed;
    internal int Index {
        get { return index; }
        set {
            bool changed=value!=index;
            index=value; Text=values[index]; AccessibleName=caption+"  "+Text;
            if(changed && Changed!=null) Changed();
        }
    }

    internal Choice() : base(Kind.Field)
    {
        menu=new ContextMenuStrip { ShowImageMargin=false,ShowCheckMargin=false,
            Padding=new Padding(1),Renderer=new MenuPainter(),BackColor=Theme.Panel };
        AccessibleRole=AccessibleRole.DropList;
    }

    internal void Populate(string title,string[] names)
    {
        caption=title;
        values=names;
        Index=Math.Min(index,values.Length-1);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if(menu.Visible) { menu.Close(); return; }
        while(menu.Items.Count>0) {
            var old=menu.Items[0];
            menu.Items.RemoveAt(0);
            old.Dispose();
        }
        menu.Font=Font;
        menu.MinimumSize=new Size(Width,0);
        for(int i=0;i<values.Length;i++) {
            int itemIndex=i;
            var item=new ToolStripMenuItem(values[i]) {
                AutoSize=false, Size=new Size(Width-2,Height-3),
                ForeColor=index==i?Theme.Gold:Theme.Text, BackColor=Theme.Panel,
                TextAlign=ContentAlignment.MiddleLeft, Padding=new Padding(9,0,0,0)
            };
            item.Click+=(s,ev)=>{Index=itemIndex; Focus();};
            menu.Items.Add(item);
        }
        menu.Show(this,new Point(0,Height+2));
        menu.Items[Index].Select();
    }

    protected override bool IsInputKey(Keys key)
    {
        return key==Keys.Up || key==Keys.Down || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.KeyCode==Keys.F4 || e.Alt && e.KeyCode==Keys.Down) { PerformClick(); e.Handled=true; }
        else if(e.KeyCode==Keys.Up || e.KeyCode==Keys.Down) {
            Index=(Index+values.Length+(e.KeyCode==Keys.Down?1:-1))%values.Length;
            e.Handled=true;
        } else base.OnKeyDown(e);
    }
    protected override void Dispose(bool disposing) { if(disposing) menu.Dispose(); base.Dispose(disposing); }

    sealed class MenuPainter : ToolStripProfessionalRenderer
    {
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            using(var b=new SolidBrush(e.Item.Selected?Theme.Blue:Theme.Panel))
                e.Graphics.FillRectangle(b,new Rectangle(Point.Empty,e.Item.Size));
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            int margin=(int)(e.Item.Font.Size*16/17);
            Theme.Label(e.Graphics,e.Text,e.Item.Font,e.Item.ForeColor,
                new Rectangle(margin,0,e.Item.Width-margin*2,e.Item.Height));
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using(var p=new Pen(Theme.Border))
                e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }
    }
}
