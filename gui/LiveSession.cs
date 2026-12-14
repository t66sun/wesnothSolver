using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

internal sealed class LiveState
{
    internal string Phase="connecting",Faction,FactionName,Scenario,MapName,Last,Details;
    internal int Side,Turn,Gold,Units,Enemies,Villages,Steps,Millis,Limit,Completed,Width,Height,Timeouts,Mismatches;
    internal LiveState Copy() { return (LiveState)MemberwiseClone(); }
}

internal sealed class LiveSession
{
    static readonly string[] Files={"attach.lua","bot.lua","board.lua","campaign.lua","mission.lua","movement.lua","recruit.lua","tactics.lua","turn.lua","forecast.lua","fortune.lua"};
    readonly ExistingGame target;
    readonly bool fortune,reserveFinish;
    readonly string token="WS"+Guid.NewGuid().ToString("N").Substring(0,16);
    readonly LiveState state=new LiveState();
    readonly object gate=new object();
    volatile bool stopping;
    string folder,reply,flag;
    int requested;
    readonly Stopwatch settlement=new Stopwatch();
    internal LiveSession(ExistingGame game,bool fortune=false):this(game,fortune,false) { }
    internal LiveSession(ExistingGame game,bool fortune,bool reserveFinish)
    {
        target=game;
        this.fortune=fortune;
        this.reserveFinish=reserveFinish;
    }
    internal LiveState Snapshot() { lock(state) return state.Copy(); }
    void Set(string phase,string details=null) { lock(state) { state.Phase=phase; state.Details=details; } }

    void Install()
    {
        string path=Path.Combine(target.Root,"data","add-ons",token);
        if(Directory.Exists(path)) throw new IOException("Session already exists");
        Directory.CreateDirectory(path);
        folder=path;
        foreach(var name in Files) {
            if(name=="fortune.lua" && !fortune) continue;
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name))) {
                var lua=reader.ReadToEnd().Replace("~add-ons/WesDuel/","~add-ons/"+token+"/").Replace("__SESSION__",token)
                    .Replace("__RESERVE_FINISH__",reserveFinish?"yes":"no");
                File.WriteAllText(Path.Combine(path,name),lua);
            }
        }
        reply=Path.Combine(path,"answer.txt");
        flag=Path.Combine(path,"active.txt");
        File.WriteAllText(reply,"0 0\n");
        lock(gate) if(!stopping) File.WriteAllText(flag,token);
    }

    internal void Cancel()
    {
        stopping=true;
        lock(gate) if(flag!=null) TryDelete(flag);
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch(IOException) { } catch(UnauthorizedAccessException) { }
    }

    void Cleanup()
    {
        if(folder==null) return;
        foreach(string name in Files) TryDelete(Path.Combine(folder,name));
        TryDelete(Path.Combine(folder,"answer.txt"));
        TryDelete(Path.Combine(folder,"active.txt"));
        // Never recursively delete a game directory, even on a failed install.
        try { Directory.Delete(folder,false); } catch(IOException) { } catch(UnauthorizedAccessException) { }
    }

    void Decide(string line)
    {
        int space=line.IndexOf(' ',4);
        int step=int.Parse(line.Substring(4,space-4));
        if(step!=requested+1 || state.Side==0) throw new InvalidDataException("Unexpected decision number");
        requested=step;
        int choice=Planner.Choose(line.Substring(space+1));
        for(int i=0;i<15 && !stopping;i++) {
            try {
                lock(gate) if(!stopping) File.WriteAllText(reply,step+" "+choice+"\n");
                return;
            } catch(IOException) { Thread.Sleep(1); }
        }
    }

    bool Receive(string line)
    {
        if(!line.StartsWith(token+" ",StringComparison.Ordinal)) return true;
        line=line.Substring(token.Length+1);
        if(line.StartsWith("WD? ")) { Decide(line); return true; }
        lock(state) {
            var f=line.Split(' ');
            if(line.StartsWith("HELLO\t")) {
                f=line.Split('\t');
                state.Side=int.Parse(f[1]); state.Turn=int.Parse(f[2]);
                state.Width=int.Parse(f[3]); state.Height=int.Parse(f[4]);
                state.Faction=f[5]; state.FactionName=f[6]; state.Scenario=f[7]; state.MapName=f[8];
                state.Phase="playing";
            } else if(f[0]=="STATE") {
                state.Turn=int.Parse(f[1]); state.Gold=int.Parse(f[2]);
                state.Villages=int.Parse(f[3]); state.Units=int.Parse(f[4]); state.Enemies=int.Parse(f[5]);
                state.Phase="playing";
            } else if(f[0]=="LATE") {
                // A scan can time out before asking the desktop to choose.
                int seq=int.Parse(f[1]);
                if(seq!=requested && seq!=requested+1) throw new InvalidDataException("Unexpected timeout number");
                requested=seq;
                state.Timeouts=int.Parse(f[2]);
            } else if(f[0]=="MISMATCH") {
                state.Mismatches=int.Parse(f[1]);
            } else if(f[0]=="SETTLE") {
                state.Phase="settling";
                settlement.Restart();
            } else if(f[0]=="PICK") {
                state.Steps++; state.Millis=int.Parse(f[2]); state.Limit=int.Parse(f[3]);
                state.Last=f[4];
            } else if(f[0]=="WD!") state.Completed=int.Parse(f[1]);
            else if(f[0]=="WAIT") state.Phase="waiting";
            else if(f[0]=="STOP") {
                state.Phase=f[1]; state.Details=line;
                return false;
            }
        }
        return true;
    }

    void Listen(FileStream log)
    {
        // stdout is a growing file. Carry any split line over to the next read.
        var line=new StringBuilder();
        var chars=new char[4096];
        var elapsed=Stopwatch.StartNew();
        using(var reader=new StreamReader(log,Encoding.UTF8,false,4096,true)) {
            while(!stopping) {
                int count=reader.Read(chars,0,chars.Length);
                if(count==0) {
                    if(!target.Alive()) { Set("closed"); return; }
                    // Drain all available events before expiring the wait.
                    if(settlement.IsRunning && settlement.ElapsedMilliseconds>=3000) { Set("objective"); return; }
                    if(state.Side==0 && elapsed.ElapsedMilliseconds>5500) { Set("timeout"); return; }
                    Thread.Sleep(state.Phase=="waiting"?42:5);
                    continue;
                }
                for(int i=0;i<count && !stopping;i++) {
                    char c=chars[i];
                    if(c=='\n') {
                        if(!Receive(line.ToString())) return;
                        line.Clear();
                    } else if(c!='\r' && line.Length<131072) line.Append(c);
                }
            }
        }
    }

    internal void Run()
    {
        // The lock is owned and released on the same worker thread. A second
        // launch during a hotseat handoff must not claim the other side.
        using(var owner=new Mutex(false,@"Local\WesnothSolver-Game-"+target.Id)) {
            try {
                if(!owner.WaitOne(0)) { Set("busy"); return; }
            } catch(AbandonedMutexException) { /* previous controller exited */ }
            try { RunExclusive(); }
            finally { owner.ReleaseMutex(); }
        }
    }

    void RunExclusive()
    {
        try {
            if(!target.LocateLog()) { Set("log"); return; }
            if(stopping) return;
            Install();
            using(var log=new FileStream(target.Log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                log.Seek(0,SeekOrigin.End);
                if(stopping || !target.Focus()) { Set("focus"); return; }
                string load="lua local p='~add-ons/"+token+"/attach.lua' if filesystem.have_file(p) then wesnoth.dofile(p) end";
                if(!target.Command("debug",()=>stopping) || !target.Command(load,()=>stopping)) {
                    Set("prompt"); return;
                }
                Listen(log);
            }
        } catch(Exception e) {
            Set(e.Message=="focus"?"focus":"failure",e.Message);
        } finally {
            Cleanup();
            if(stopping) Set("released");
        }
    }
}
