using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class LiveDesktop : Form
{
    readonly string settings;
    readonly Timer timer=new Timer {Interval=160};
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly float scale;
    readonly Font body,small,heading,title,action;
    readonly InkButton zh,en,mini,exit,initialize,primary,stock,isolated;
    readonly InkButton engines;
    readonly ToolTip engineHint=new ToolTip();
    EnginePreferences prefs;
    readonly CampaignSwitch fortune,reserveFinish,multiplayer;
    readonly string profile,modeFile;
    Process launched;
    ExistingGame game,initializedGame;
    LiveSession session;
    LiveSession.PendingTurn pending;
    LiveState info=new LiveState {Phase="idle"};
    bool english,closing,stopping;
    bool useProfile;
    bool StockMode { get { return multiplayer.Checked && !useProfile; } }
    bool ProfileMode { get { return multiplayer.Checked && useProfile; } }
    long nextSearch;
    bool Initialized {
        get { return initializedGame!=null && game!=null && game.Problem==null &&
            game.Id==initializedGame.Id && game.Started==initializedGame.Started; }
    }
    int D(int value) { return (int)Math.Round(value*scale); }
    Rectangle Box(int x,int y,int w,int h) { return new Rectangle(D(x),D(y),D(w),D(h)); }
    string T(string cn,string other) { return english?other:cn; }

    internal LiveDesktop(string settings)
    {
        this.settings=settings;
        prefs=EnginePreferences.Read(settings);
        profile=MultiplayerProfile.Root(settings);
        modeFile=settings+".multiplayer";
        try {
            if(File.Exists(settings)) using(var file=File.OpenText(settings)) english=file.ReadLine()=="en";
            if(File.Exists(modeFile)) useProfile=File.ReadAllText(modeFile).Trim()=="1";
        } catch(IOException) { } catch(UnauthorizedAccessException) { }
        Text="Wesnoth Solver";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor=Theme.Night;
        FormBorderStyle=FormBorderStyle.None;
        MaximizeBox=false;
        AutoScaleMode=AutoScaleMode.None;
        StartPosition=FormStartPosition.CenterScreen;
        DoubleBuffered=true;
        var area=Screen.PrimaryScreen.WorkingArea;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))
            scale=Math.Min(g.DpiX/96f,Math.Min(area.Width/576f,area.Height/522f));
        ClientSize=new Size(D(576),D(522));
        const string face="Microsoft YaHei UI";
        body=new Font(face,D(17),GraphicsUnit.Pixel);
        small=new Font(face,D(15),GraphicsUnit.Pixel);
        heading=new Font(face,D(24),FontStyle.Bold,GraphicsUnit.Pixel);
        action=new Font(face,D(18),FontStyle.Bold,GraphicsUnit.Pixel);
        title=new Font("Segoe UI Semibold",D(22),GraphicsUnit.Pixel);
        engines=Button("settings",Kind.Settings,298,6,44,44,body,()=>{
            EngineSettings.Edit(this,settings,english,scale);
            prefs=EnginePreferences.Read(settings);
            UpdateView();
        });
        zh=Button("zh",Kind.Language,352,6,50,44,small,()=>Switch(false));
        en=Button("en",Kind.Language,403,6,44,44,small,()=>Switch(true));
        mini=Button("minimize",Kind.Minimize,466,6,44,44,body,()=>WindowState=FormWindowState.Minimized);
        exit=Button("exit",Kind.Close,513,6,44,44,body,Close);
        multiplayer=new CampaignSwitch {Name="multiplayer",MainMode=true,Bounds=Box(26,272,228,50),Font=body,TabIndex=Controls.Count,
            Checked=File.Exists(modeFile)};
        Controls.Add(multiplayer);
        stock=Button("stock",Kind.Segment,256,279,147,36,small,()=>SetRoute(false));
        isolated=Button("isolated",Kind.Segment,403,279,147,36,small,()=>SetRoute(true));
        fortune=new CampaignSwitch {Name="fortune",Bounds=Box(54,324,201,50),Font=body,TabIndex=Controls.Count};
        fortune.CheckedChanged+=(s,e)=>UpdateView();
        Controls.Add(fortune);
        reserveFinish=new CampaignSwitch {Name="reserveFinish",Bounds=Box(54,376,201,50),Font=body,TabIndex=Controls.Count};
        reserveFinish.CheckedChanged+=(s,e)=>UpdateView();
        Controls.Add(reserveFinish);
        initialize=Button("initialize",Kind.Secondary,230,449,127,49,action,()=>ActivateSession(true));
        primary=Button("primary",Kind.Primary,369,449,181,49,action,()=>ActivateSession(false));
        multiplayer.CheckedChanged+=(s,e)=>{
            if(multiplayer.Checked) fortune.Checked=false;
            SetRoute(useProfile);
        };
        zh.Text="中文"; en.Text="EN";
        zh.AccessibleName="简体中文"; en.AccessibleName="English";
        Shown+=(s,e)=>{
            game=FindTarget();
            nextSearch=clock.ElapsedMilliseconds+1200;
            UpdateView();
            timer.Start();
        };
        timer.Tick+=(s,e)=>Tick();
    }

    InkButton Button(string name,Kind kind,int x,int y,int w,int h,Font font,Action click)
    {
        var b=new InkButton(kind) {Name=name,Bounds=Box(x,y,w,h),Font=font,TabIndex=Controls.Count};
        b.Click+=(s,e)=>click();
        Controls.Add(b);
        return b;
    }

    void Switch(bool value)
    {
        english=value;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            string[] lines=File.Exists(settings)?File.ReadAllLines(settings):new string[0];
            File.WriteAllLines(settings,new[]{english?"en":"zh",lines.Length>1?lines[1]:""});
        } catch(IOException) { } catch(UnauthorizedAccessException) { }
        UpdateView();
    }

    void Tick()
    {
        if(session!=null) {
            var next=session.Snapshot();
            if(next.Phase!=info.Phase || next.Turn!=info.Turn || next.Steps!=info.Steps ||
               next.Gold!=info.Gold || next.Units!=info.Units || next.Completed!=info.Completed ||
               next.Timeouts!=info.Timeouts || next.Mismatches!=info.Mismatches || next.FellBack!=info.FellBack) {
                info=next;
                UpdateView();
            }
        } else if(clock.ElapsedMilliseconds>=nextSearch) {
            nextSearch=clock.ElapsedMilliseconds+1200;
            var found=FindTarget();
            if(found.Id!=game.Id || found.Started!=game.Started || found.Problem!=game.Problem || (info.Phase=="starting" && !Starting)) {
                game=found;
                info=new LiveState {Phase=info.Phase=="starting" && !Starting?"launch_error":"idle"};
                UpdateView();
            }
        }
    }

    ExistingGame FindTarget()
    {
        return ExistingGame.Find(ProfileMode?profile:null);
    }

    void SetRoute(bool separate)
    {
        if(session!=null) return;
        useProfile=separate;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            if(multiplayer.Checked) File.WriteAllText(modeFile,separate?"1":"stock");
            else File.Delete(modeFile);
        } catch(IOException) { } catch(UnauthorizedAccessException) { }
        game=FindTarget();
        info=new LiveState {Phase="idle"};
        UpdateView();
    }

    bool Starting { get { return launched!=null && !launched.HasExited; } }
    bool NeedsLaunch { get { return ProfileMode && game!=null && game.Problem=="missing"; } }

    void LaunchClient()
    {
        if(Starting) return;
        try {
            string exe=Program.FindGame();
            if(File.Exists(settings)) {
                string[] lines=File.ReadAllLines(settings);
                if(lines.Length>1 && Desktop.IsGame(lines[1])) exe=lines[1];
            }
            if(!Desktop.IsGame(exe)) {
                using(var dialog=new OpenFileDialog {Filter="Wesnoth (wesnoth.exe)|wesnoth.exe",RestoreDirectory=true}) {
                    if(dialog.ShowDialog(this)!=DialogResult.OK || !Desktop.IsGame(dialog.FileName)) return;
                    exe=dialog.FileName;
                }
            }
            if(launched!=null) launched.Dispose();
            launched=MultiplayerProfile.Launch(exe,profile);
            info=new LiveState {Phase="starting"};
        } catch(Exception e) { info=new LiveState {Phase="launch_error",Details=e.Message}; }
        UpdateView();
    }

    async void ActivateSession(bool prepare)
    {
        if(session!=null) { if(!prepare) StopSession(); return; }
        game=FindTarget();
        if(prepare && multiplayer.Checked) {
            if(NeedsLaunch) LaunchClient(); else UpdateView();
            return;
        }
        if(game.Problem!=null) { UpdateView(); return; }
        if(!prepare && !multiplayer.Checked && !Initialized) {
            info=new LiveState {Phase="needs_init"}; UpdateView(); return;
        }
        session=new LiveSession(game,!prepare && fortune.Checked,!prepare && reserveFinish.Checked) {
            Preferences=prefs,
            InitializeOnly=prepare, Pending=prepare || multiplayer.Checked?null:pending,
            Stock=StockMode, MultiplayerRoot=ProfileMode?profile:null
        };
        info=session.Snapshot();
        if(prepare) info.Phase="initializing";
        UpdateView();
        await Task.Run(()=>session.Run());
        info=session.Snapshot();
        if(!multiplayer.Checked) {
            if(prepare) {
                initializedGame=info.Phase=="initialized"?game:null;
                if(info.Details=="INIT installed") pending=null;
            } else {
                pending=session.Pending;
                if(info.Phase=="needs_init" || info.Phase=="closed" || info.Phase=="finished" || info.Phase=="mp_profile")
                    initializedGame=null;
            }
        }
        session=null;
        stopping=false;
        if(!prepare) fortune.Checked=false;
        if(closing) Close();
        else UpdateView();
    }

    void StopSession()
    {
        if(stopping) return;
        stopping=true;
        session.Cancel();
        UpdateView();
    }

    string Phase()
    {
        if(stopping) return T("正在交还控制…","Releasing control…");
        if(NeedsLaunch) return Starting?T("正在启动多人客户端…","Starting multiplayer client…"):
            info.Phase=="launch_error"?T("启动失败","Launch failed"):T("免调试多人模式","Multiplayer without debug");
        if(game==null || game.Problem=="missing") return T("等待游戏窗口","Waiting for Wesnoth");
        if(game.Problem=="multiple") return T("找到多个游戏窗口","Multiple game windows");
        switch(info.Phase) {
            case "idle": return StockMode?T("已找到原版窗口","Stock game detected"):ProfileMode?T("多人客户端已就绪","Multiplayer client ready"):
                Initialized?T("本地对局已就绪","Local game ready"):T("已找到游戏窗口","Game detected");
            case "initializing": return T("正在检查本地对局…","Checking your game…");
            case "initialized": return T("本地对局已就绪","Local game ready");
            case "engine_missing": return T("找不到引擎或模型","Missing engine or model");
            case "engine_error": return T("引擎异常，已交还控制","Engine error. Control released.");
            case "engine_stop": return T("引擎已交还控制","Engine released control");
            case "needs_init": return T("请重新初始化","Initialize this game again");
            case "ready": return T("等待我方可操作","Waiting for a playable turn");
            case "mp_profile": return T("请使用多人模式","Use the multiplayer client");
            case "mp_timeout": return T("尚未连接多人对局","No multiplayer match connected");
            case "human": return multiplayer.Checked?T("当前无法操作你的席位","Your seat is not playable yet"):T("未能接管","Unable to take control");
            case "changed": return T("已切换对局，请重新接管","Match changed. Reconnect to play.");
            case "connecting": return T("正在读取当前对局…","Reading the board…");
            case "queued": return T("等待我方回合后重新接管","Reconnecting on your next turn");
            case "expired": return T("重连已过期","Reconnection expired");
            case "playing": return T("我方行动中","Playing your turn");
            case "waiting": return T("等待我方回合","Waiting for your turn");
            case "settling": return T("等待游戏结算…","Waiting for scenario results…");
            case "finish_attack": return T("最后一击留给你","Take the finishing blow");
            case "finish_move": return T("最后一步留给你","Make the final move");
            case "finish_turn": return T("请亲自结束最后一回合","End the final turn yourself");
            case "objective": return T("请手动推进战役目标","Continue the objective manually");
            case "released": return T("已交还控制","Control released");
            case "finished": return T("对局结束","Match finished");
            case "enemy_gone": return T("敌方首领已阵亡","Enemy leader defeated");
            case "leader_gone": return T("我方首领已阵亡","Your leader fell");
            case "closed": return T("游戏窗口已关闭","Game closed");
            case "late": return T("决策超时，已停止","Decision timed out");
            case "luck_campaign": return T("战役作弊仅限单人战役","Single-player campaigns only");
            case "luck_rng": return T("投点不符累计 5 次，已停止接管","5 roll mismatches, control released");
            case "busy": return T("本局已接管","Already connected");
            default: return info.Side>0?T("接管已停止","Control stopped"):T("未能接管","Unable to take control");
        }
    }

    string Guidance()
    {
        if(NeedsLaunch) return info.Phase=="launch_error"?T("请检查游戏路径及配置目录的写入权限。","Check the game path and profile permissions."):
            T("从这里启动游戏，在新窗口登录并加入他人的房间。","Launch here, then sign in and join a room.");
        if(game==null || game.Problem=="missing") return StockMode?
            T("照常打开 Wesnoth，进入对局后在自己回合接管。","Open Wesnoth and join a match. Connect on your turn."):
            T("先打开 Wesnoth，进入本地对局。","Open a local match in Wesnoth.");
        if(game.Problem=="multiple") return T("请只保留要接管的游戏窗口。","Leave only the target Wesnoth window open.");
        switch(info.Phase) {
            case "idle":
                if(!multiplayer.Checked && !Initialized) return T("进入本地对局，关闭弹窗后点击「初始化」。","Enter a local game, close dialogs and click Initialize.");
                return T("轮到你时，关闭弹窗后点击「接管当前方」。","On your turn, dismiss dialogs and click Take control.");
            case "initializing": return T("检测调试模式与 Lua 连接，请保持游戏在前台。","Checking debug and Lua. Keep Wesnoth in front.");
            case "initialized": return info.Details=="INIT reused"?
                T("已复用本局的 Lua 连接，可随时继续手动操作。","Reused the existing connection. You still have control."):
                T("初始化完成。轮到你时，点击「接管当前方」。","On your turn, click Take control when you are ready.");
            case "needs_init": return T("未收到本局回应，请关闭弹窗并重新初始化。","No response. Close dialogs and click Initialize again.");
            case "connecting": return T("连接时请让游戏保持在前台。","Keep the game in front while connecting.");
            case "mp_profile": return T("请开启免调试多人模式，从 Solver 启动游戏。","Enable multiplayer mode and launch from Solver.");
            case "ready": return T("请保持游戏在前台。若未行动，关闭弹窗后按 F8。","Keep the map in front. If idle, close dialogs and press F8.");
            case "mp_timeout": return T("请在自己的回合关闭弹窗，再点接管当前方。","Dismiss dialogs on your turn and click Take control.");
            case "queued": return T("轮到原阵营时自动接管。若已读档，请取消后再接管。","Loaded a save? Cancel and reconnect on your turn.");
            case "expired": return T("轮到你时，请在地图上重新接管。","On your turn, reconnect from the map.");
            case "busy": return T("另一个 Solver 已接管本局，请在原窗口操作。","This match is already controlled by another Solver.");
            case "focus": return T("请保持游戏在前台，接管时将鼠标留在游戏窗口内。","Keep the game focused and the pointer inside its window.");
            case "prompt": return T("请关闭弹窗和输入框，确认冒号能打开命令栏。","Close dialogs and ensure the colon key opens commands.");
            case "log": return T("找不到本局日志，请使用启用日志的 1.18 版。","Wesnoth 1.18 file logging is required.");
            case "timeout": return T("没有收到回传，请确认本局允许调试命令。","No reply. Check that debug commands are available.");
            case "network": case "human": return multiplayer.Checked?
                T("请等到自己的回合，关闭弹窗后再接管。","Wait for your turn, close dialogs and try again."):
                T("仅支持本地对局中当前可操作的人类方。","Use this on your local human turn.");
            case "stock_layout": return T("请用默认主题，开启小地图单位和阵营颜色。","Use the default theme, minimap units and side colors.");
            case "stock_game": return T("请选择原版游戏窗口，或切换到独立客户端。","Use a stock window or select Separate client.");
            case "stock_size": return T("地图放不下，请放大游戏窗口或降低界面缩放。","Enlarge the window or reduce the UI scale.");
            case "stock_dialog": return T("请处理弹窗，回到自己回合的地图上再接管。","Handle dialogs and reconnect on your turn.");
            case "stock_save": return T("请确认能用 :w 存档，格式为 gzip 或不压缩。","Check that :w can save in gzip or plain format.");
            case "stock_units": return T("遇到不支持的兵种，请在原版时代使用。","Unsupported unit. Use the Default era.");
            case "stock_selection": return T("未能确认落点或选中状态，已暂停操作。","Selection or move unconfirmed. Check the map.");
            case "luck_campaign": return T("请进入单人战役，或关闭作弊后再接管。","Open a solo campaign or leave the cheat off.");
            case "luck_rng": return T("请检查随机模式。已结算的攻击无法撤回。","Check the RNG mode. Resolved strikes still count.");
            case "blocked": case "unsupported": return T("没有可执行的方案，请手动继续本回合。","No supported plan. Continue this turn manually.");
            case "lua": case "failure": return T("请检查游戏版本及用户数据目录的写入权限。","Check the game version and user data folder permissions.");
            case "offline": return T("游戏没有及时收到决策，已停止操作。","The game missed a reply. Control has been released.");
            case "settling": return T("正在等候胜负事件，当前回合保持打开。","Waiting for the result. Your turn stays open.");
            case "finish_attack":
            case "finish_move":
                string hex=info.Details.Substring(("STOP "+info.Phase+" ").Length);
                return info.Phase=="finish_attack"
                    ? T("目标在 ("+hex+")，请手动攻击。","Attack the target at ("+hex+") yourself.")
                    : T("请将目标单位移到 ("+hex+")。","Move the required unit to ("+hex+").");
            case "finish_turn": return T("已交还控制，请确认阵型后结束回合。","Check your formation before ending the turn.");
            case "engine_missing": case "engine_error":
                return T("请在右上角算法设置中检查引擎和模型。","Check the selected engine and model in settings.");
            case "engine_stop": return T("可继续手动操作。","You can continue playing manually.");
            case "objective": return T("请推进剧情或移动到目标处，再重新接管。","Advance the story or reach the objective, then reconnect.");
            case "released": return T("游戏保持打开，可继续手动操作。","Your game is still open. Continue playing manually.");
            case "late": return T("累计超时 10 次或单次用时达到时限的 10 倍。","10 timeouts or one decision at 10× its budget.");
            default: return T("轮到你时，关闭游戏弹窗并停留在地图上。","On your turn, dismiss dialogs and leave the map open.");
        }
    }

    void UpdateView()
    {
        zh.Selected=!english; en.Selected=english;
        engines.Enabled=session==null;
        engines.Selected=prefs.Id!="classic";
        engines.AccessibleName=T("算法设置","Engine settings")+" · "+prefs.Label;
        engineHint.SetToolTip(engines,engines.AccessibleName);
        mini.AccessibleName=T("最小化","Minimize");
        exit.AccessibleName=T("关闭","Close");
        reserveFinish.Enabled=multiplayer.Enabled=session==null;
        multiplayer.Text=T("免调试多人模式","Multiplayer");
        multiplayer.AccessibleName=multiplayer.Text;
        multiplayer.AccessibleDescription=T("选择原版窗口或独立客户端，只操作自己的席位。","Control your seat in a stock or separate client.");
        stock.Visible=isolated.Visible=multiplayer.Checked;
        stock.Enabled=isolated.Enabled=session==null;
        stock.Selected=StockMode; isolated.Selected=ProfileMode;
        stock.Text=T("原版窗口","Stock game");
        isolated.Text=T("独立客户端","Separate client");
        fortune.Enabled=session==null && !multiplayer.Checked;
        reserveFinish.Text=T("保留最后一步","Finish manually");
        reserveFinish.AccessibleName=reserveFinish.Text;
        reserveFinish.AccessibleDescription=T("在可能斩杀目标、抵达出口或结束坚守前交还控制。","Pause before a potential finishing blow, exit move or final survival turn end.");
        fortune.Text=T("战役作弊","Campaign cheat");
        fortune.AccessibleName=fortune.Text;
        fortune.AccessibleDescription=T("仅限单人战役，调整投点使我方命中、敌方落空。请先另存。","Solo campaigns only. Favor our hits and enemy misses. Save separately first.");
        bool found=game!=null && game.Problem==null;
        bool preparing=session!=null && session.InitializeOnly;
        initialize.Enabled=session==null && (multiplayer.Checked?NeedsLaunch && !Starting:found);
        initialize.Text=StockMode?T("免初始化","No setup"):ProfileMode?(found?T("已启动","Launched"):T("启动游戏","Launch game")):
            preparing?T("初始化中…","Checking…"):T("初始化","Initialize");
        initialize.AccessibleDescription=StockMode?T("原版窗口可直接接管。","Take control directly."):ProfileMode?T("启动独立的多人客户端。","Launch the multiplayer client."):
            T("检查调试模式，按需加载 Lua，不接管对局。","Check debug and load Lua if needed. Keep manual control.");
        primary.Enabled=!stopping && !preparing && (session!=null || (found && (multiplayer.Checked || Initialized)));
        primary.Text=info.Phase=="queued"?T("取消接管","Cancel"):
            session!=null && !preparing?T("停止接管","Release control"):T("接管当前方","Take control");
        AccessibleDescription=Phase()+" "+Guidance();
        Invalidate();
    }

    string Faction()
    {
        int index=Array.IndexOf(Program.Factions,info.Faction);
        if(index>=0) return english?info.Faction:new[]{"亡灵军团","保王党人","忠勇义军","北陆之民","龙人部落","纳尔迦联盟"}[index];
        return !String.IsNullOrEmpty(info.FactionName)?info.FactionName:T("自定义阵营","Custom faction");
    }

    string Map()
    {
        foreach(var map in Atlas.Maps) {
            if(info.Scenario=="multiplayer_"+map.File.Substring(3,map.File.Length-7)) return map.Name(english);
        }
        return String.IsNullOrEmpty(info.MapName)?info.Scenario:info.MapName;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;
        Theme.Crest(g,Box(20,11,34,34));
        Theme.Label(g,Text,title,Theme.Gold,Box(65,0,230,55));
        using(var p=new Pen(Theme.Brass)) {
            g.DrawLine(p,0,D(56),Width,D(56));
            g.DrawLine(p,D(26),D(271),D(550),D(271));
            g.DrawLine(p,D(26),D(427),D(550),D(427));
        }
        using(var p=new Pen(Color.FromArgb(125,Theme.Border))) {
            g.DrawLine(p,D(54),D(323),D(550),D(323));
            g.DrawLine(p,D(54),D(375),D(550),D(375));
        }
        using(var p=new Pen(Theme.Border)) g.DrawLine(p,D(457),D(18),D(457),D(38));
        Theme.Label(g,Phase(),heading,Theme.Text,Box(26,80,520,43));
        bool live=info.Side!=0 && (info.Phase=="playing" || info.Phase=="waiting" || info.Phase=="finished" ||
                info.Phase=="enemy_gone" || info.Phase=="leader_gone");
        if(live) {
            Theme.Label(g,Map()+"   ·   "+T("第 "+info.Side+" 方","Side "+info.Side)+"   ·   "+Faction(),
                body,Theme.Gold,Box(26,129,524,34));
            string[] names={T("回合","Turn"),T("部队","Units"),T("金币","Gold"),T("上步决策","Decision")};
            string[] values={info.Turn.ToString(),info.Units.ToString(),info.Gold.ToString(),
                info.Steps==0?"–":info.Millis+" / "+info.Limit+" ms"};
            for(int i=0;i<4;i++) {
                int x=26+111*i;
                Theme.Label(g,names[i],small,Theme.Muted,Box(x,184,166,28));
                Theme.Label(g,values[i],body,Theme.Text,Box(x,213,195,36));
            }
        } else {
            Theme.Label(g,Guidance(),body,Theme.Text,Box(26,133,524,38));
            bool released=info.Phase=="released" || info.Phase.StartsWith("finish_");
            Theme.Label(g,StockMode?T("读取临时存档和画面，自动缩放地图。请保持游戏在前台。","Uses temporary saves and auto-zoom. Keep the game in front."):
                ProfileMode?T("使用独立配置和存档，只操作当前本地人类方。","Separate profile and saves. Only your own side is played."):
                released?T("在游戏内输入 :nodebug 可关闭调试模式。","Use :nodebug in the game to leave debug mode."):
                Initialized?T("调试模式与 Lua 已就绪，读档或换关后请重新初始化。","Debug and Lua ready. Initialize again after loading a save."):
                T("初始化会按需开启调试模式并载入 Lua，不会走棋。","Initialize checks debug and loads Lua without playing."),
                small,Theme.Muted,Box(26,192,524,33));
            Theme.Label(g,released?T("已提交 "+info.Steps+" 次决策","Decisions sent  "+info.Steps):
                multiplayer.Checked?T("请在允许 AI 的房间使用，轮到自己后再点接管。","Use in AI-friendly games. Take control on your turn."):
                    T("接管只操作当前方，停止后可继续手动操作。","Release control at any time to continue manually."),
                small,Theme.Muted,Box(26,222,524,30));
        }
        if(!multiplayer.Checked) Theme.Label(g,T("原版窗口或独立客户端","Stock game or separate client"),small,
            Theme.Muted,Box(256,272,294,50),TextFormatFlags.Right);
        string hint=multiplayer.Checked?T("多人模式下不可用","Unavailable in multiplayer"):fortune.Checked
            ? (session==null || session.InitializeOnly?T("请先另存，可能影响回放","Save separately. Replays may differ.")
                :!info.Fortune?T("接管成功后启用","Activates after connection")
                :T("已启用 · 我方命中，敌方落空","On · Favor hits and dodges"))
            : T("仅限单人 · 我方命中，敌方落空","Solo only · Favor hits and dodges");
        Theme.Label(g,hint,small,fortune.Checked?Theme.Gold:Theme.Muted,Box(256,324,294,50),TextFormatFlags.Right);
        Theme.Label(g,StockMode?T("可能击杀敌方首领前交还","Pause before a possible leader kill"):
            T("斩杀、抵达或坚守到期前交还","Pause before a kill, exit or final turn"),
            small,reserveFinish.Checked?Theme.Gold:Theme.Muted,Box(256,376,294,50),TextFormatFlags.Right);
        bool found=game!=null && game.Id!=0;
        using(var b=new SolidBrush(live || (!multiplayer.Checked && Initialized)?Theme.Green:found?Theme.Gold:Theme.Border))
            g.FillEllipse(b,Box(26,469,10,10));
        var status=live?T("已决策 "+info.Steps+" 步","Decisions  "+info.Steps):
            found?"Wesnoth  ·  PID "+game.Id:T("尚未连接","Disconnected");
        if(info.Timeouts>0 || info.Mismatches>0)
            status=T("超时 ","Late ")+info.Timeouts+"/10  ·  "+T("偏差 ","RNG ")+info.Mismatches+"/5";
        if(info.FellBack) status=T("已切换至 Classic","Using Classic");
        Theme.Label(g,status,small,info.FellBack?Theme.Error:Theme.Muted,Box(46,449,180,49));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(session!=null) { closing=true; e.Cancel=true; StopSession(); }
        base.OnFormClosing(e);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if(m.Msg==0x84 && m.Result==(IntPtr)1) {
            var p=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
            if(p.Y<D(56) && GetChildAtPoint(p)==null) m.Result=(IntPtr)2;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing && !IsDisposed) {
            timer.Dispose();
            engineHint.Dispose();
            if(launched!=null) launched.Dispose();
            body.Dispose(); small.Dispose(); heading.Dispose(); action.Dispose(); title.Dispose();
        }
        base.Dispose(disposing);
    }
}
