using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

internal sealed class LiveState
{
    internal string Phase="connecting",Faction,FactionName,Scenario,MapName,Last,Details;
    internal bool Fortune,Campaign,FellBack;
    internal int Side,Turn,Gold,Units,Enemies,Villages,Steps,Millis,Limit,Completed,Width,Height,Timeouts,Mismatches;
    internal LiveState Copy() { return (LiveState)MemberwiseClone(); }
}

internal sealed partial class LiveSession
{
    // Only a release while waiting can leave a one-shot refresh callback.
    // Remember its log cursor in this window, never in a saved game.
    internal sealed class PendingTurn
    {
        internal int GameId;
        internal DateTime Started;
        internal string Log,Token;
        internal long Position;
    }
    internal PendingTurn Pending;
    internal string MultiplayerRoot;
    internal bool InitializeOnly;
    internal bool Stock;
    string ControlName { get { return "WSLocal"+target.Id; } }
    string request;
    int wakeAttempts;
    readonly Stopwatch wake=new Stopwatch();
    static readonly string[] Bootstrap={"initialize.lua","attach.lua"};
    static readonly string[] Files={"bot.lua","board.lua","fortune.lua"};
    readonly ExistingGame target;
    readonly bool fortune,reserveFinish;
    readonly string token="WS"+Guid.NewGuid().ToString("N").Substring(0,16);
    readonly LiveState state=new LiveState();
    readonly object gate=new object();
    volatile bool stopping;
    string folder,reply,flag,resume;
    long waitPosition;
    int requested,round;
    SolverSession engine=new SolverSession();
    internal EnginePreferences Preferences;
    readonly Stopwatch settlement=new Stopwatch();
    internal LiveSession(ExistingGame game,bool fortune=false):this(game,fortune,false) { }
    internal LiveSession(ExistingGame game,bool fortune,bool reserveFinish)
    {
        target=game;
        this.fortune=fortune;
        this.reserveFinish=reserveFinish;
    }
    internal LiveState Snapshot() {
        lock(state) {
            var copy=state.Copy();
            copy.FellBack=engine.Failure!=null && engine.EngineId=="classic";
            return copy;
        }
    }
    void Set(string phase,string details=null) { lock(state) { state.Phase=phase; state.Details=details; } }

    void Install()
    {
        string path=Path.Combine(target.Root,"data","add-ons",token);
        if(Directory.Exists(path)) throw new IOException("Session already exists");
        Directory.CreateDirectory(path);
        folder=path;
        foreach(var name in InitializeOnly?Bootstrap:Files) {
            if(name=="fortune.lua" && (!fortune || MultiplayerRoot!=null)) continue;
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name))) {
                var lua=reader.ReadToEnd().Replace("~add-ons/WesDuel/","~add-ons/"+token+"/").Replace("__SESSION__",token)
                    .Replace("__CONTROL__",ControlName);
                File.WriteAllText(Path.Combine(path,name),lua);
            }
        }
        if(InitializeOnly) return;
        if(reserveFinish && MultiplayerRoot==null) File.WriteAllText(Path.Combine(path,"finish.txt"),token);
        reply=Path.Combine(path,"answer.txt");
        flag=Path.Combine(path,"active.txt");
        File.WriteAllText(reply,"0 0\n");
        lock(gate) if(!stopping) File.WriteAllText(flag,token);
    }

    internal void Cancel()
    {
        stopping=true;
        engine.Dispose();
        lock(gate) if(flag!=null) TryDelete(flag);
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch(IOException) { } catch(UnauthorizedAccessException) { }
    }

    void Cleanup()
    {
        if(request!=null) TryDelete(request);
        if(resume!=null) {
            TryDelete(resume);
            RemoveEmpty(Path.GetDirectoryName(resume));
        }
        if(folder==null) return;
        foreach(string name in Bootstrap) TryDelete(Path.Combine(folder,name));
        foreach(string name in Files) TryDelete(Path.Combine(folder,name));
        TryDelete(Path.Combine(folder,"finish.txt"));
        TryDelete(Path.Combine(folder,"answer.txt"));
        TryDelete(Path.Combine(folder,"active.txt"));
        TryDelete(Path.Combine(folder,"resume.txt"));
        TryDelete(Path.Combine(folder,"request.txt"));
        RemoveEmpty(folder);
    }

    // Never recursively delete a game directory, even on a failed install.
    static void RemoveEmpty(string path)
    {
        try { Directory.Delete(path,false); } catch(IOException) { } catch(UnauthorizedAccessException) { }
    }

    // Only initialization may type into the command prompt. Try the debug-only
    // Lua command first so an enabled client can acknowledge its existing hook.
    bool Initialize(bool enableDebug)
    {
        if(stopping || !target.Focus()) { Set("focus"); return false; }
        string load="lua local p='~add-ons/"+token+"/initialize.lua' if filesystem.have_file(p) then wesnoth.dofile(p) end";
        if((enableDebug && !target.Command("debug",()=>stopping)) || !target.Command(load,()=>stopping)) {
            Set("prompt"); return false;
        }
        return true;
    }

    bool Connect()
    {
        if(stopping || !target.Focus()) { Set("focus"); return false; }
        var tmp=Path.Combine(folder,"request.txt");
        File.WriteAllText(tmp,MultiplayerRoot==null?token:token+(reserveFinish?" 1":" 0"));
        request=MultiplayerRoot==null?Path.Combine(Path.GetDirectoryName(folder),ControlName+".txt"):
            Path.Combine(MultiplayerProfile.Folder(target.Root),"request.txt");
        File.Delete(request);
        File.Move(tmp,request);
        Set("ready");
        return true;
    }

    void WakeClient()
    {
        if(stopping || wakeAttempts>=3 || (wake.IsRunning && wake.ElapsedMilliseconds<650)) return;
        if(target.Wake()) wakeAttempts++;
        wake.Restart();
    }

    bool QueueResume(FileStream log)
    {
        if(Pending==null) return false;
        if(Pending.GameId!=target.Id || Pending.Started!=target.Started ||
            Pending.Log!=target.Log || Pending.Position>log.Length) {
            Pending=null;
            return false;
        }
        // Publish atomically, then read from before the previous WAIT. Even
        // a refresh that raced with installation leaves a STOP in that range.
        string old=Path.Combine(Path.GetDirectoryName(folder),Pending.Token);
        Directory.CreateDirectory(old);
        string tmp=Path.Combine(folder,"resume.txt");
        File.WriteAllText(tmp,token);
        string destination=Path.Combine(old,"resume.txt");
        File.Move(tmp,destination);
        resume=destination;
        log.Position=Pending.Position;
        Set("queued");
        return true;
    }

    void Decide(string line)
    {
        int space=line.IndexOf(' ',4);
        string id=line.Substring(4,space-4);
        string[] parts=id.Split('.');
        int step=int.Parse(parts[0]);
        if(state.Side==0 || (parts.Length==1 ? step!=requested+1 :
            parts.Length!=2 || step!=requested || int.Parse(parts[1])!=round+1))
            throw new InvalidDataException("Unexpected decision number");
        round=parts.Length==1?0:round+1;
        requested=step;
        string choice=engine.Reply(line.Substring(space+1));
        for(int i=0;i<15 && !stopping;i++) {
            try {
                lock(gate) if(!stopping) File.WriteAllText(reply,id+" "+choice+"\n");
                return;
            } catch(IOException) { Thread.Sleep(1); }
        }
    }

    bool Receive(string line)
    {
        if(!line.StartsWith(token+" ",StringComparison.Ordinal)) return true;
        line=line.Substring(token.Length+1);
        if(InitializeOnly && line.StartsWith("INIT ",StringComparison.Ordinal)) {
            Set("initialized",line); return false;
        }
        if(line.StartsWith("WD? ")) { Decide(line); return true; }
        lock(state) {
            var f=line.Split(' ');
            if(line.StartsWith("HELLO\t")) {
                f=line.Split('\t');
                if(MultiplayerRoot!=null) {
                    if(f.Length<11 || f[9]!="normal" || f[10]!="multiplayer")
                        throw new InvalidDataException("Unexpected client");
                }
                if(request!=null) TryDelete(request);
                state.Side=int.Parse(f[1]); state.Turn=int.Parse(f[2]);
                state.Width=int.Parse(f[3]); state.Height=int.Parse(f[4]);
                state.Faction=f[5]; state.FactionName=f[6]; state.Scenario=f[7]; state.MapName=f[8];
                state.Fortune=f.Length>9 && f[9]=="fortune";
                state.Campaign=f.Length>10 && f[10]=="campaign";
                state.Phase="playing";
            } else if(f[0]=="READY" && MultiplayerRoot!=null) {
                wakeAttempts=0;
                wake.Restart();
                state.Phase="ready";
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
        bool triedDebug=false;
        using(var reader=new StreamReader(log,Encoding.UTF8,false,4096,true)) {
            while(!stopping) {
                int count=reader.Read(chars,0,chars.Length);
                if(count==0) {
                    if(!target.Alive()) { Set("closed"); return; }
                    // Drain all available events before expiring the wait.
                    if(settlement.IsRunning && settlement.ElapsedMilliseconds>=3000) { Set("objective"); return; }
                    if(Pending!=null && elapsed.Elapsed.TotalMinutes>=5) { Pending=null; Set("expired"); return; }
                    if(InitializeOnly && !triedDebug && elapsed.ElapsedMilliseconds>=900) {
                        triedDebug=true;
                        if(!Initialize(true)) return;
                        elapsed.Restart();
                    }
                    if(state.Phase=="ready") WakeClient();
                    if(Pending==null && state.Side==0 && elapsed.ElapsedMilliseconds>5500) {
                        Set(InitializeOnly?"timeout":MultiplayerRoot==null?"needs_init":"mp_timeout"); return;
                    }
                    Thread.Sleep(InitializeOnly || Pending!=null || state.Phase=="waiting" || state.Phase=="ready"?42:5);
                    continue;
                }
                for(int i=0;i<count && !stopping;i++) {
                    char c=chars[i];
                    if(c=='\n') {
                        string message=line.ToString();
                        line.Clear();
                        if(MultiplayerRoot!=null && message=="WSMP CLIENT 1") { Set("changed"); return; }
                        if(Pending!=null) {
                            string prefix=Pending.Token+" STOP ";
                            if(!message.StartsWith(prefix,StringComparison.Ordinal)) continue;
                            Pending=null;
                            Set("connecting");
                            string reason=message.Substring(prefix.Length);
                            if(reason=="released") {
                                // The human turn was already open before we queued.
                                if(!Connect()) return;
                            } else if(reason!="resume "+token) {
                                Set(reason=="finished"?"finished":"expired"); return;
                            }
                            elapsed.Restart();
                            continue;
                        }
                        if(!Receive(message)) return;
                        // Allow for both the reader buffer and the current chunk.
                        if(state.Phase=="waiting") waitPosition=Math.Max(0,log.Position-2*chars.Length);
                    } else if(c!='\r' && line.Length<4194304) line.Append(c);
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
            if(!InitializeOnly && Preferences!=null) {
                try { engine=new SolverSession(Preferences.Id,Preferences.Model,Preferences.Fallback); }
                catch(ArgumentException) { Set("engine_missing"); return; }
            }
            if(stopping) return;
            if(Stock) {
                if(InitializeOnly || fortune || MultiplayerRoot!=null) { Set("stock_game"); return; }
                PlayStock();
                return;
            }
            if(!target.LocateLog()) { Set("log"); return; }
            if(MultiplayerRoot!=null) {
                Pending=null;
                if(InitializeOnly || fortune || !String.Equals(MultiplayerRoot,target.Root,StringComparison.OrdinalIgnoreCase) ||
                   !File.Exists(Path.Combine(MultiplayerProfile.Folder(target.Root),"player.lua"))) {
                    Set("mp_profile"); return;
                }
            } else if(File.Exists(Path.Combine(MultiplayerProfile.Folder(target.Root),"cores.cfg"))) {
                Set("mp_profile"); return;
            }
            if(stopping) return;
            Install();
            using(var log=new FileStream(target.Log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                log.Seek(0,SeekOrigin.End);
                if(stopping) return;
                if(InitializeOnly) {
                    Set("initializing");
                    if(!Initialize(false)) return;
                } else if(!QueueResume(log) && !Connect()) return;
                Listen(log);
            }
        } catch(Exception e) {
            Set(e.Message=="focus"?"focus":"failure",e.Message);
        } finally {
            engine.Dispose();
            // Cancelling a queued resume also forgets the old kernel. A save
            // loaded in the same game process can then attach from scratch.
            if(stopping && state.Phase=="queued") Pending=null;
            if(stopping && state.Phase=="waiting" && state.Campaign)
                Pending=new PendingTurn {GameId=target.Id,Started=target.Started,Log=target.Log,Token=token,Position=waitPosition};
            Cleanup();
            if(stopping) Set("released");
        }
    }
}
