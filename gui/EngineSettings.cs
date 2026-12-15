using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed class EnginePreferences
{
    internal string Id="classic",Model="";
    internal bool Fallback=true;
    internal string Label { get { return Id+(Model==""?"":" · "+Model); } }
    internal static EnginePreferences Read(string path) {
        try {
            string file=path+".engine";
            if(File.Exists(file)) {
                var lines=File.ReadAllLines(file);
                if(lines.Length==3 && lines[0].Length>0)
                    return new EnginePreferences{Id=lines[0],Model=lines[1],Fallback=lines[2]=="1"};
            }
        } catch(IOException) { } catch(UnauthorizedAccessException) { }
        return new EnginePreferences();
    }
    internal void Save(string path) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllLines(path+".engine",new[]{Id,Model,Fallback?"1":"0"});
    }
}

// The same modal is used by both windows. Editing or refreshing never starts
// an engine, and the running session never consults this file again.
internal sealed class EngineSettings : Form
{
    readonly bool english;
    readonly float scale;
    readonly Font body,small,heading;
    readonly string path;
    readonly Choice engine,model;
    readonly CampaignSwitch fallback;
    EngineCatalog catalog;
    bool loading;
    string notice;
    int D(int n) { return (int)Math.Round(scale*n); }
    Rectangle Box(int x,int y,int w,int h) { return new Rectangle(D(x),D(y),D(w),D(h)); }
    string T(string cn,string en) { return english?en:cn; }
    EngineInfo Selected { get { return catalog.Items[engine.Index]; } }
    string Model { get { return model.Index==0?"":Selected.Models[model.Index-1]; } }
    internal static void Edit(Form owner,string path,bool english,float scale) {
        using(var dialog=new EngineSettings(path,english,scale)) dialog.ShowDialog(owner);
    }
    EngineSettings(string settings,bool en,float zoom) {
        path=settings; english=en; scale=zoom;
        AutoScaleMode=AutoScaleMode.None;
        Name="engineSettings";
        Text=T("算法设置","Engine settings");
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.CenterParent;
        ShowInTaskbar=false;
        DoubleBuffered=true;
        BackColor=Theme.Night;
        ClientSize=new Size(D(504),D(434));
        body=new Font("Microsoft YaHei UI",D(17),GraphicsUnit.Pixel);
        small=new Font("Microsoft YaHei UI",D(14),GraphicsUnit.Pixel);
        heading=new Font("Microsoft YaHei UI",D(21),FontStyle.Bold,GraphicsUnit.Pixel);
        var close=Button("cancel",Kind.Close,Box(446,6,44,44),"",Close);
        close.AccessibleName=T("关闭且不保存","Close without saving");
        CancelButton=close;
        engine=new Choice{Name="engine",Bounds=Box(26,99,452,46),Font=body};
        model=new Choice{Name="model",Bounds=Box(26,219,452,46),Font=body};
        Controls.Add(engine);Controls.Add(model);
        fallback=new CampaignSwitch{Name="fallback",Bounds=Box(26,274,452,50),Font=body,
            Text=T("引擎异常时切换到 Classic","Switch to Classic if the engine fails")};
        fallback.AccessibleName=fallback.Text;
        Controls.Add(fallback);
        Button("folder",Kind.Secondary,Box(26,365,172,44),T("打开引擎目录","Open folder"),OpenFolder);
        Button("refresh",Kind.Secondary,Box(210,365,104,44),T("刷新","Refresh"),()=>Reload(Selected.Id,Model));
        AcceptButton=Button("done",Kind.Primary,Box(348,365,130,44),T("完成","Done"),Apply);
        var prefs=EnginePreferences.Read(path);
        fallback.Checked=prefs.Fallback;
        engine.Changed+=()=>{if(!loading){notice=null;Models("");}};
        Reload(prefs.Id,prefs.Model);
        ActiveControl=engine;
    }
    InkButton Button(string name,Kind kind,Rectangle box,string label,Action click) {
        var c=new InkButton(kind){Name=name,Bounds=box,Text=label,Font=body,TabIndex=Controls.Count};
        c.Click+=(s,e)=>click();
        Controls.Add(c);
        return c;
    }
    void Reload(string id,string selectedModel) {
        loading=true;
        catalog=new EngineCatalog();
        var item=catalog.Find(id);
        notice=item==null?T("原引擎已移除，请重新选择。","Previous engine missing. Select another."):null;
        engine.Populate(T("决策引擎","Decision engine"),catalog.Items.Select(e=>e.Name).ToArray());
        engine.Index=item==null?0:catalog.Items.IndexOf(item);
        Models(selectedModel);
        loading=false;
    }
    void Models(string name) {
        var options=new[]{T("默认","Default")}.Concat(Selected.Models).ToArray();
        model.Populate(T("模型文件","Model file"),options);
        int index=Array.IndexOf(Selected.Models,name);
        model.Index=index+1;
        if(name!="" && index<0 && notice==null)
            notice=T("原模型已移除，请重新选择。","Previous model missing. Select another.");
        model.Enabled=options.Length>1;
        fallback.Enabled=!Selected.BuiltIn;
        Invalidate();
    }
    void OpenFolder() {
        try {
            Directory.CreateDirectory(EngineCatalog.Folder);
            Process.Start(new ProcessStartInfo(EngineCatalog.Folder){UseShellExecute=true});
        } catch(Exception) { notice=T("无法打开引擎目录。","Cannot open engine folder."); Invalidate(); }
    }
    void Apply() {
        try {
            new EnginePreferences{Id=Selected.Id,Model=Model,Fallback=fallback.Checked}.Save(path);
            DialogResult=DialogResult.OK;
        } catch(Exception) { notice=T("无法保存设置，请检查文件权限。","Cannot save settings. Check folder permissions."); Invalidate(); }
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        var g=e.Graphics;
        using(var p=new Pen(Theme.Brass)) {
            g.DrawRectangle(p,0,0,Width-1,Height-1);
            g.DrawLine(p,1,D(56),Width-2,D(56));
        }
        Theme.Crest(g,Box(22,11,34,34));
        Theme.Label(g,Text,heading,Theme.Gold,Box(68,0,350,56));
        Theme.Label(g,T("决策引擎","Decision engine"),small,Theme.Muted,Box(26,66,270,32));
        var item=Selected;
        Theme.Label(g,item.BuiltIn?T("内置","Built-in"):T("外部程序","External"),small,
            item.BuiltIn?Theme.Green:Theme.Gold,Box(310,66,168,32),TextFormatFlags.Right);
        string desc=item.Id=="classic"?T("全回合搜索与 UCT，默认算法","Full-turn search and UCT. Default engine."):
            item.Id=="rollout"?T("单步蒙特卡洛抽样","Single-step Monte Carlo sampling"):
            item.Id=="baseline"?T("基础局面评分","Basic position scoring"):
            string.Join("  ·  ",new[]{item.Id,item.Version,item.Author}.Where(v=>!string.IsNullOrEmpty(v)));
        Theme.Label(g,desc,small,Theme.Muted,Box(26,149,452,30));
        Theme.Label(g,T("模型文件","Model file"),small,Theme.Muted,Box(26,186,452,32));
        string hint=notice;
        if(hint==null && catalog.Errors.Count!=0)
            hint=T("已跳过无效引擎包  ","Ignored package  ")+catalog.Errors[0];
        Theme.Label(g,hint??T("仅选择可信的外部程序。设置将在下次接管或对局时生效。",
            "Choose trusted programs only. Applies to the next session."),
            small,hint==null?Theme.Muted:Theme.Error,Box(26,318,452,34));
    }
    protected override void Dispose(bool disposing) {
        if(disposing && !IsDisposed) { body.Dispose(); small.Dispose(); heading.Dispose(); }
        base.Dispose(disposing);
    }
}
