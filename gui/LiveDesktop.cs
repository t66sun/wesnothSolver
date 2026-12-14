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
    readonly InkButton zh,en,mini,exit,primary;
    readonly CampaignSwitch fortune,reserveFinish;
    ExistingGame game;
    LiveSession session;
    LiveSession.PendingTurn pending;
    LiveState info=new LiveState {Phase="idle"};
    bool english,closing,stopping;
    long startAt,nextSearch;
    int countdown;
    int D(int value) { return (int)Math.Round(value*scale); }
    Rectangle Box(int x,int y,int w,int h) { return new Rectangle(D(x),D(y),D(w),D(h)); }
    string T(string cn,string other) { return english?other:cn; }

    internal LiveDesktop(string settings)
    {
        this.settings=settings;
        try {
            if(File.Exists(settings)) using(var file=File.OpenText(settings)) english=file.ReadLine()=="en";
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
            scale=Math.Min(g.DpiX/96f,Math.Min(area.Width/576f,area.Height/470f));
        ClientSize=new Size(D(576),D(470));
        const string face="Microsoft YaHei UI";
        body=new Font(face,D(17),GraphicsUnit.Pixel);
        small=new Font(face,D(15),GraphicsUnit.Pixel);
        heading=new Font(face,D(24),FontStyle.Bold,GraphicsUnit.Pixel);
        action=new Font(face,D(18),FontStyle.Bold,GraphicsUnit.Pixel);
        title=new Font("Segoe UI Semibold",D(22),GraphicsUnit.Pixel);
        zh=Button("zh",Kind.Language,352,6,50,44,small,()=>Switch(false));
        en=Button("en",Kind.Language,403,6,44,44,small,()=>Switch(true));
        mini=Button("minimize",Kind.Minimize,466,6,44,44,body,()=>WindowState=FormWindowState.Minimized);
        exit=Button("exit",Kind.Close,513,6,44,44,body,Close);
        fortune=new CampaignSwitch {Name="fortune",Bounds=Box(26,272,211,50),Font=body,TabIndex=Controls.Count};
        fortune.CheckedChanged+=(s,e)=>{ startAt=0; UpdateView(); };
        Controls.Add(fortune);
        reserveFinish=new CampaignSwitch {Name="reserveFinish",Bounds=Box(26,324,211,50),Font=body,TabIndex=Controls.Count};
        reserveFinish.CheckedChanged+=(s,e)=>{ startAt=0; UpdateView(); };
        Controls.Add(reserveFinish);
        primary=Button("primary",Kind.Primary,361,397,189,49,action,ActivateSession);
        zh.Text="中文"; en.Text="EN";
        zh.AccessibleName="简体中文"; en.AccessibleName="English";
        Shown+=(s,e)=>{
            game=ExistingGame.Find();
            if(game.Problem==null) startAt=clock.ElapsedMilliseconds+3000;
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
               next.Timeouts!=info.Timeouts || next.Mismatches!=info.Mismatches) {
                info=next;
                UpdateView();
            }
        } else if(startAt!=0) {
            if(clock.ElapsedMilliseconds>=startAt) {
                startAt=0;
                if(game.Alive() && WindowState!=FormWindowState.Minimized) ActivateSession();
                else UpdateView();
            } else if(countdown!=Remaining()) UpdateView();
        } else if(clock.ElapsedMilliseconds>=nextSearch) {
            nextSearch=clock.ElapsedMilliseconds+1200;
            var found=ExistingGame.Find();
            if(found.Id!=game.Id || found.Problem!=game.Problem) {
                game=found;
                info=new LiveState {Phase="idle"};
                UpdateView();
            }
        }
    }

    int Remaining() { return (int)Math.Max(0,(startAt-clock.ElapsedMilliseconds+999)/1000); }

    async void ActivateSession()
    {
        if(startAt!=0) { startAt=0; UpdateView(); return; }
        if(session!=null) { StopSession(); return; }
        game=ExistingGame.Find();
        if(game.Problem!=null) { UpdateView(); return; }
        session=new LiveSession(game,fortune.Checked,reserveFinish.Checked) {Pending=pending};
        info=session.Snapshot();
        UpdateView();
        await Task.Run(()=>session.Run());
        info=session.Snapshot();
        pending=session.Pending;
        session=null;
        stopping=false;
        fortune.Checked=false;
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
        if(startAt!=0) return T(countdown+" 秒后接管当前方","Taking over in "+countdown+" s");
        if(game==null || game.Problem=="missing") return T("等待游戏窗口","Waiting for Wesnoth");
        if(game.Problem=="multiple") return T("找到多个游戏窗口","Multiple game windows");
        switch(info.Phase) {
            case "idle": return T("已找到游戏窗口","Game detected");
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
        if(game==null || game.Problem=="missing") return T("先打开 Wesnoth，进入本地对局。","Open a local match in Wesnoth.");
        if(game.Problem=="multiple") return T("请只保留要接管的游戏窗口。","Leave only the target Wesnoth window open.");
        switch(info.Phase) {
            case "connecting": return T("连接时请让游戏保持在前台。","Keep the game in front while connecting.");
            case "queued": return T("轮到原阵营时自动接管。若已读档，请取消后再接管。","Loaded a save? Cancel and reconnect on your turn.");
            case "expired": return T("轮到你时，请在地图上重新接管。","On your turn, reconnect from the map.");
            case "busy": return T("另一个 Solver 已接管本局，请在原窗口操作。","This match is already controlled by another Solver.");
            case "focus": return T("请显示游戏窗口，点击接管后不要切换窗口。","Show the game and keep it focused during setup.");
            case "prompt": return T("请关闭弹窗和输入框，确认冒号能打开命令栏。","Close dialogs and ensure the colon key opens commands.");
            case "log": return T("找不到本局日志，请使用启用日志的 1.18 版。","Wesnoth 1.18 file logging is required.");
            case "timeout": return T("没有收到回传，请确认本局允许调试命令。","No reply. Check that debug commands are available.");
            case "network": case "human": return T("仅支持本地对局中当前可操作的人类方。","Use this on your local human turn.");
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
            case "objective": return T("请推进剧情或移动到目标处，再重新接管。","Advance the story or reach the objective, then reconnect.");
            case "released": return T("游戏保持打开，可继续手动操作。","Your game is still open. Continue playing manually.");
            case "late": return T("累计超时 10 次或单次用时达到时限的 10 倍。","10 timeouts or one decision at 10× its budget.");
            default: return T("轮到你时，关闭游戏弹窗并停留在地图上。","On your turn, dismiss dialogs and leave the map open.");
        }
    }

    void UpdateView()
    {
        countdown=Remaining();
        zh.Selected=!english; en.Selected=english;
        mini.AccessibleName=T("最小化","Minimize");
        exit.AccessibleName=T("关闭","Close");
        reserveFinish.Enabled=fortune.Enabled=session==null;
        reserveFinish.Text=T("保留最后一步","Finish manually");
        reserveFinish.AccessibleName=reserveFinish.Text;
        reserveFinish.AccessibleDescription=T("在可能斩杀目标、抵达出口或结束坚守前交还控制。","Pause before a potential finishing blow, exit move or final survival turn end.");
        fortune.Text=T("战役作弊","Campaign cheat");
        fortune.AccessibleName=fortune.Text;
        fortune.AccessibleDescription=T("仅限单人战役，调整投点使我方命中、敌方落空。请先另存。","Solo campaigns only. Favor our hits and enemy misses. Save separately first.");
        primary.Enabled=!stopping && game!=null && (session!=null || game.Problem==null);
        primary.Text=startAt!=0 || info.Phase=="queued"?T("取消接管","Cancel"):
            session!=null?T("停止接管","Release control"):T("接管当前方","Take control");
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
        Theme.Label(g,Text,title,Theme.Gold,Box(65,0,274,55));
        using(var p=new Pen(Theme.Brass)) {
            g.DrawLine(p,0,D(56),Width,D(56));
            g.DrawLine(p,D(26),D(271),D(550),D(271));
            g.DrawLine(p,D(26),D(323),D(550),D(323));
            g.DrawLine(p,D(26),D(375),D(550),D(375));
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
            Theme.Label(g,released?T("在游戏内输入 :nodebug 可关闭调试模式。","Use :nodebug in the game to leave debug mode."):
                T("通过游戏调试命令读取棋盘，只操作接管时的当前方。","Uses debug commands to play only the current local side."),
                small,Theme.Muted,Box(26,192,524,33));
            Theme.Label(g,released?T("已提交 "+info.Steps+" 次决策","Decisions sent  "+info.Steps):
                T("停止接管会保留游戏窗口。","Releasing control keeps your game open."),
                small,Theme.Muted,Box(26,222,524,30));
        }
        string hint=fortune.Checked
            ? (session==null?T("请先另存，可能影响回放","Save separately. Replays may differ.")
                :!info.Fortune?T("接管成功后启用","Activates after connection")
                :T("已启用 · 我方命中，敌方落空","On · Favor hits and dodges"))
            : T("仅限单人 · 我方命中，敌方落空","Solo only · Favor hits and dodges");
        Theme.Label(g,hint,small,fortune.Checked?Theme.Gold:Theme.Muted,Box(240,272,310,50),TextFormatFlags.Right);
        Theme.Label(g,T("斩杀、抵达或坚守到期前交还","Pause before a kill, exit or final turn"),
            small,reserveFinish.Checked?Theme.Gold:Theme.Muted,Box(240,324,310,50),TextFormatFlags.Right);
        bool found=game!=null && game.Id!=0;
        using(var b=new SolidBrush(live?Theme.Green:found?Theme.Gold:Theme.Border))
            g.FillEllipse(b,Box(26,417,10,10));
        var status=live?T("已决策 "+info.Steps+" 步","Decisions  "+info.Steps):
            found?"Wesnoth    ·    PID "+game.Id:T("尚未连接","Disconnected");
        if(info.Timeouts>0 || info.Mismatches>0)
            status=T("超时 ","Timeouts ")+info.Timeouts+"/10  ·  "+T("投点不符 ","Roll errors ")+info.Mismatches+"/5";
        Theme.Label(g,status,small,Theme.Muted,Box(49,397,290,49));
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
            body.Dispose(); small.Dispose(); heading.Dispose(); action.Dispose(); title.Dispose();
        }
        base.Dispose(disposing);
    }
}
