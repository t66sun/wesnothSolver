using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Desktop : Form
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WesnothSolver","settings.txt");
        if(args.Length==1 && args[0]=="--duel") Application.Run(new Desktop(settings));
        else Application.Run(new LiveDesktop(settings));
    }

    readonly string settings;
    readonly int turnLimit;
    readonly float scale;
    readonly Font body,small,title,headline,action;
    readonly InkButton zh,en,minimize,exit,prev,next,first,second,primary,status;
    readonly InkButton engines;
    EnginePreferences prefs;
    bool fellBack,engineMissing;
    readonly Choice ours,enemy,opponent;
    readonly ToolTip hint=new ToolTip();
    readonly Timer timer=new Timer {Interval=100};
    readonly Control[] setup;
    bool english,goSecond,loading,stopping,closing;
    string exe,version;
    int mapIndex;
    Atlas atlas;
    Bitmap image;
    Program game;
    MatchView match;

    int D(int value) { return (int)Math.Round(value*scale); }
    Rectangle Box(int x,int y,int w,int h) { return Rectangle.FromLTRB(D(x),D(y),D(x+w),D(y+h)); }
    string T(string chinese,string other) { return english?other:chinese; }

    internal Desktop(string settings,int turnLimit=60)
    {
        this.settings=settings;
        prefs=EnginePreferences.Read(settings);
        this.turnLimit=turnLimit;
        ReadSettings();
        Text="Wesnoth Solver";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle=FormBorderStyle.None;
        MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.None;
        DoubleBuffered=true;
        BackColor=Theme.Night;
        var area=Screen.PrimaryScreen.WorkingArea;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))
            scale=Math.Min(g.DpiX/96f,Math.Min(area.Width/1000f,area.Height/672f));
        ClientSize=new Size(D(1000),D(672));
        body=new Font("Microsoft YaHei UI",D(18),FontStyle.Regular,GraphicsUnit.Pixel);
        small=new Font("Microsoft YaHei UI",D(16),FontStyle.Regular,GraphicsUnit.Pixel);
        title=new Font("Segoe UI Semibold",D(28),FontStyle.Regular,GraphicsUnit.Pixel);
        headline=new Font("Microsoft YaHei UI",D(26),FontStyle.Bold,GraphicsUnit.Pixel);
        action=new Font("Microsoft YaHei UI",D(20),FontStyle.Bold,GraphicsUnit.Pixel);

        SuspendLayout();
        engines=Add("settings",Kind.Settings,683,6,48,46,()=>{
            EngineSettings.Edit(this,settings,english,scale);
            prefs=EnginePreferences.Read(settings);
            UpdateState();
        });
        zh=Add("zh",Kind.Language,743,6,57,46,()=>Language(false),small);
        en=Add("en",Kind.Language,801,6,51,46,()=>Language(true),small);
        minimize=Add("minimize",Kind.Minimize,884,6,48,46,()=>WindowState=FormWindowState.Minimized);
        exit=Add("exit",Kind.Close,936,6,48,46,Close);
        prev=Add("previous",Kind.Previous,27,527,48,48,()=>SelectMap(-1));
        next=Add("next",Kind.Next,497,527,48,48,()=>SelectMap(1));
        ours=Field("ours",119);
        enemy=Field("enemy",226);
        opponent=Field("opponent",333);
        first=Add("first",Kind.Segment,583,440,193,48,()=>Seat(false));
        second=Add("second",Kind.Segment,776,440,193,48,()=>Seat(true));
        status=Add("status",Kind.Status,27,601,620,48,ChooseGame,small);
        primary=Add("primary",Kind.Primary,689,598,280,55,PrimaryAction,action);
        setup=new Control[]{prev,next,ours,enemy,opponent,first,second};
        AcceptButton=primary;
        Seat(false);
        Localize();
        enemy.Index=1;
        timer.Tick+=(s,e)=>ReadBoard();
        Shown+=(s,e)=>{ ActivateGame(); ActiveControl=ours; };
        ResumeLayout();
    }

    InkButton Add(string name,Kind kind,int x,int y,int w,int h,Action click,Font font=null)
    {
        var b=new InkButton(kind) {Name=name,Bounds=Box(x,y,w,h),Font=font??body,TabIndex=Controls.Count};
        b.Click+=(s,e)=>click();
        Controls.Add(b);
        return b;
    }

    Choice Field(string name,int y)
    {
        var c=new Choice {Name=name,Bounds=Box(583,y,386,48),Font=body,TabIndex=Controls.Count};
        Controls.Add(c);
        return c;
    }

    void ReadSettings()
    {
        try {
            if(File.Exists(settings)) {
                var lines=File.ReadAllLines(settings);
                english=lines.Length>0 && lines[0]=="en";
                if(lines.Length>1 && IsGame(lines[1])) exe=lines[1];
            }
        } catch(IOException) { } catch(UnauthorizedAccessException) { }
        if(exe==null) exe=Program.FindGame();
    }

    void SaveSettings()
    {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllLines(settings,new[]{english?"en":"zh",exe??""});
        } catch(IOException) { } catch(UnauthorizedAccessException) { }
    }

    internal static bool IsGame(string path)
    {
        return File.Exists(path) && Path.GetFileName(path).Equals("wesnoth.exe",StringComparison.OrdinalIgnoreCase)
            && Directory.Exists(Path.Combine(Path.GetDirectoryName(path),"data","multiplayer","maps"));
    }

    void ChooseGame()
    {
        if(match!=null) return;
        using(var dialog=new OpenFileDialog {
            Title=T("选择韦诺之战程序","Select the Battle for Wesnoth executable"),
            Filter="Wesnoth (wesnoth.exe)|wesnoth.exe", FileName="wesnoth.exe", RestoreDirectory=true
        }) {
            if(dialog.ShowDialog(this)!=DialogResult.OK) return;
            if(!IsGame(dialog.FileName)) {
                MessageBox.Show(this,T("请从包含多人地图的游戏目录中选择 wesnoth.exe。",
                    "Select wesnoth.exe in an installation with multiplayer maps."),Text,
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            exe=dialog.FileName;
            SaveSettings();
            ActivateGame();
        }
    }

    void ActivateGame()
    {
        version="";
        if(IsGame(exe)) {
            try { version=FileVersionInfo.GetVersionInfo(exe).ProductVersion; }
            catch(IOException) { }
        } else exe=null;
        SelectMap(0);
    }

    Rectangle MapArea { get { return Box(34,83,504,436); } }

    async void SelectMap(int delta)
    {
        if(loading || match!=null) return;
        mapIndex=(mapIndex+delta+Atlas.Maps.Length)%Atlas.Maps.Length;
        if(image!=null) image.Dispose();
        image=null;
        atlas=null;
        if(exe==null) { UpdateState(); return; }
        loading=true;
        UpdateState();
        var size=MapArea.Size;
        Atlas map=null;
        Bitmap preview=null;
        try {
            await Task.Run(()=>{
                map=new Atlas(exe,Atlas.Maps[mapIndex]);
                using(var original=map.Draw()) {
                    preview=new Bitmap(size.Width,size.Height);
                    using(var g=Graphics.FromImage(preview)) {
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.DrawImage(original,new Rectangle(Point.Empty,size));
                    }
                }
            });
            if(IsDisposed) { preview.Dispose(); return; }
            atlas=map;
            image=preview;
        } catch(Exception ex) {
            if(preview!=null) preview.Dispose();
            Debug.WriteLine(ex);
        }
        loading=false;
        if(!IsDisposed) UpdateState();
    }

    void Language(bool value)
    {
        if(value==english) return;
        english=value;
        SaveSettings();
        Localize();
    }

    void Seat(bool value)
    {
        goSecond=value;
        first.Selected=!value;
        second.Selected=value;
        Invalidate(MapArea);
    }

    string[] FactionNames()
    {
        return english?Program.Factions:new[]{"亡灵军团","保王党人","忠勇义军","北陆之民","龙人部落","纳尔迦联盟"};
    }

    void Localize()
    {
        zh.Text="中文";
        en.Text="EN";
        zh.AccessibleName="简体中文";
        en.AccessibleName="English";
        zh.Selected=!english;
        en.Selected=english;
        minimize.AccessibleName=T("最小化","Minimize");
        exit.AccessibleName=T("关闭","Close");
        prev.AccessibleName=T("上一张地图","Previous map");
        next.AccessibleName=T("下一张地图","Next map");
        var factions=FactionNames();
        var choices=new string[factions.Length+1];
        choices[0]=T("自动选择","Automatic");
        factions.CopyTo(choices,1);
        ours.Populate(T("我方阵营","Your faction"),choices);
        enemy.Populate(T("敌方阵营","Enemy faction"),factions);
        opponent.Populate(T("对手","Opponent"),new[]{"JonAi",T("原版 AI","Wesnoth AI")});
        first.Text=T("先手","First");
        second.Text=T("后手","Second");
        UpdateState();
    }

    void UpdateState()
    {
        bool idle=match==null, running=game!=null;
        engines.Enabled=idle;
        engines.Selected=prefs.Id!="classic";
        engines.AccessibleName=T("算法设置","Engine settings")+" · "+prefs.Label;
        hint.SetToolTip(engines,engines.AccessibleName);
        foreach(var c in setup) c.Visible=idle;
        prev.Enabled=next.Enabled=!loading && exe!=null;
        status.Enabled=idle && !loading;
        primary.Enabled=idle?image!=null:!stopping;
        primary.Text=idle?T("开始对局","Start match"):!running?T("返回设置","Back to setup"):
            stopping?T("正在停止…","Stopping…"):T("停止对局","Stop match");
        string pick=T("选择 wesnoth.exe","Select wesnoth.exe");
        hint.SetToolTip(status,idle?pick:null);
        if(idle) {
            status.Indicator=loading?Theme.Gold:image!=null?Theme.Green:Theme.Error;
            status.Text=exe==null?pick:loading?T("正在绘制地图…","Drawing map…"):
                image==null?T("无法读取地图，点击选择游戏","Map unavailable. Click to locate game"):
                "Wesnoth "+version+T(" 已就绪"," ready");
            status.AccessibleName=status.Text+"  "+pick;
        } else {
            status.Indicator=running?Theme.Green:match.Result=="error"?Theme.Error:Theme.Gold;
            status.Text=engineMissing?T("请在算法设置中检查引擎和模型","Check the engine and model in settings"):
                (fellBack || (running && game.EngineFailure!=null && prefs.Fallback))?T("引擎异常，已切换至 Classic","Engine failed. Using Classic"):
                match.Result=="error"?
                (match.TimedOut?T("决策超时，对局已停止","Decision timed out. Match stopped."):
                T("对局失败，请检查游戏版本和地图","Match failed. Check the game version and map.")):
                opponent.Text+"   ·   "+(goSecond?second.Text:first.Text)+"   ·   "+
                T("回合上限 ","Turn limit ")+turnLimit;
            status.AccessibleName=status.Text;
        }
        Invalidate();
    }

    async void PrimaryAction()
    {
        if(game!=null) { StopMatch(); return; }
        if(match!=null) {
            match=null;
            UpdateState();
            ours.Focus();
            return;
        }
        if(image==null) return;
        match=new MatchView();
        fellBack=engineMissing=false;
        game=new Program(match.Receive);
        UpdateState();
        timer.Start();
        try {
            var options=new System.Collections.Generic.List<string>{"play","--quiet","--wesnoth",exe,"--map",Atlas.Maps[mapIndex].Id,
                "--faction",ours.Index==0?"auto":Program.Factions[ours.Index-1],
                "--enemy",Program.Factions[enemy.Index],"--opponent",opponent.Index==0?"teacher":"default",
                "--side",goSecond?"2":"1","--turns",turnLimit.ToString(),"--engine",prefs.Id};
            if(prefs.Model!="") options.AddRange(new[]{"--model",prefs.Model});
            if(!prefs.Fallback) options.Add("--strict-engine");
            game.Parse(options.ToArray());
            match.Faction=Array.IndexOf(Program.Factions,game.PlayerFaction);
            await Task.Run(()=>game.Run());
            match.Result=game.Outcome;
            fellBack=game.EngineFailure!=null;
            match.TimedOut=game.TimedOut;
        } catch(Exception ex) {
            engineMissing=ex is ArgumentException || game.EngineFailure!=null;
            Debug.WriteLine(ex);
            match.Result=stopping?"cancelled":"error";
        }
        timer.Stop();
        ReadBoard();
        if(game.EndTurn>0) match.Turn=Math.Min(game.EndTurn,turnLimit);
        game=null;
        stopping=false;
        if(closing) Close();
        else UpdateState();
    }

    void ReadBoard()
    {
        if(match!=null && match.Refresh() && WindowState!=FormWindowState.Minimized)
            Invalidate(Box(32,80,940,442));
    }

    void StopMatch()
    {
        if(stopping) return;
        stopping=true;
        UpdateState();
        game.Cancel();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(game!=null) {
            e.Cancel=true;
            closing=true;
            StopMatch();
        }
        base.OnFormClosing(e);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WM_NCHITTEST=0x84, HTCLIENT=1, HTCAPTION=2;
        if(m.Msg==WM_NCHITTEST && m.Result.ToInt32()==HTCLIENT) {
            var p=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
            if(p.Y<D(58) && GetChildAtPoint(p)==null) m.Result=(IntPtr)HTCAPTION;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing && !IsDisposed) {
            timer.Dispose();
            hint.Dispose();
            if(image!=null) image.Dispose();
            body.Dispose(); small.Dispose(); title.Dispose(); headline.Dispose(); action.Dispose();
        }
        base.Dispose(disposing);
    }
}
