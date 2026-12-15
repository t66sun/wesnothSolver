using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

internal sealed class Program
{
    internal static readonly string[] Factions = {"Undead","Loyalists","Rebels","Northerners","Drakes","Knalgan Alliance"};
    static readonly Dictionary<string,string> Maps = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        {"freelands","multiplayer_The_Freelands"}, {"ruined","multiplayer_Ruined_Passage"},
        {"basilisk","WesDuel_Basilisk"}, {"statues","multiplayer_Basilisk"},
        {"weldyn","multiplayer_Weldyn_Channel"}, {"hamlets","multiplayer_Hamlets"},
        {"sullas","multiplayer_Sullas_Ruins"}, {"den","multiplayer_Den_of_Onis"}
    };
    static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    static readonly Assembly Bundle = Assembly.GetExecutingAssembly();
    string exe = Environment.GetEnvironmentVariable("WESNOTH_EXE");
    readonly Action<string> observer;
    volatile bool cancelled;
    internal string Outcome { get; private set; }
    internal string PlayerFaction { get { return faction; } }
    internal int EndTurn { get { return endTurn; } }
    internal bool TimedOut { get { return overruns > 0; } }

    internal Program(Action<string> observer = null) { this.observer=observer; }
    string faction = "auto", enemy = "Loyalists", map = "freelands", opponent = "teacher";
    string vision="fog", policy="search";
    string engineId,model;
    bool strictEngine,policySpecified;
    internal string EngineFailure { get { return engine==null?null:engine.Failure; } }
    bool trace, quiet, baseline, visionChecked, capture;
    int framesThisTurn;
    int side = 1, turns = 60, seed = 1;
    string root, reply;
    double[] weights;
    int steps, fallbacks, overruns, winner, endTurn, requests, rollouts;
    readonly int[] maxima = new int[3];
    bool draw, error;
    long started, resultTime;
    int pending, teacherActions, skipped;
    long totalMs, peakBytes;
    bool teacherLoaded;
    volatile bool watchdogFired;
    long deadline;
    Timer watchdog;
    readonly Stopwatch elapsed = new Stopwatch();
    readonly Process child = new Process();

    static void Help()
    {
        Console.WriteLine(@"WesDuel  |  local, headless Wesnoth 1.18 duels
WesDuel.exe play [options]
WesDuel.exe engines   list available engines without starting plugins
  --engine ID        classic (default), rollout, baseline, or a trusted package
  --model FILE       optional model filename inside the engine's models folder
  --strict-engine    stop on plugin error instead of switching to Classic
  --wesnoth PATH     wesnoth.exe (also WESNOTH_EXE)
  --map NAME         freelands, ruined, basilisk (2 seats), statues (original
                     Basilisk), weldyn, hamlets, sullas, den
  --faction NAME     our faction, default auto (Drakes vs Rebels, otherwise
                     Undead)
  --enemy NAME       other faction, default Loyalists
  --opponent NAME    JonAi (bundled, alias teacher) or default (Wesnoth RCA)
  --side 1|2         our seat, default 1
  --seed N           engine seed, default 1
  --turns N          turn cap, default 60
  --weights VECTOR    override CMA-ES duel weights, six values (0.4 to 2.4)
  --policy NAME      search (default), rollout or baseline
  --vision MODE      fog (default, both sides), open (both without fog)
                     fog and open filter units using our side's visibility
  --trace            print individual decisions
  --capture          emit up to two visible-side training frames per turn
  --quiet            print the RESULT line only
Factions: Undead, Loyalists, Rebels, Northerners, Drakes, Knalgan
Only side-visible units. Engine-checked actions only. No online play.");
    }
    static string Faction(string value)
    {
        if (value.Equals("knalgan",StringComparison.OrdinalIgnoreCase)) return Factions[5];
        var result = Factions.FirstOrDefault(x=>value.Equals(x,StringComparison.OrdinalIgnoreCase));
        if (result == null) throw new ArgumentException("Unknown faction: "+value);
        return result;
    }
    static int Number(string value, int lo, int hi)
    {
        int n;
        if (!int.TryParse(value,out n) || n<lo || n>hi) throw new ArgumentException("Expected "+lo+".."+hi+", got "+value);
        return n;
    }
    internal void Parse(string[] args)
    {
        if (args[0]!="play") throw new ArgumentException("Expected play or --help");
        for (int i=1;i<args.Length;i++) {
            string key=args[i];
            if (key=="--strict-engine") { strictEngine=true; continue; }
            if (key=="--capture") { capture=true; continue; }
            if (key=="--trace") { trace=true; continue; }
            if (key=="--quiet") { quiet=true; continue; }
            if (++i>=args.Length) throw new ArgumentException("Missing value for "+key);
            var value=args[i];
            switch(key) {
                case "--engine": engineId=value; break;
                case "--model": model=value; break;
                case "--wesnoth": exe=value; break;
                case "--side": side=Number(value,1,2); break;
                case "--turns": turns=Number(value,1,500); break;
                case "--seed": seed=Number(value,0,int.MaxValue); break;
                case "--faction": faction=value=="auto" ? "auto" : Faction(value); break;
                case "--enemy": enemy=Faction(value); break;
                case "--map": if(!Maps.ContainsKey(value)) throw new ArgumentException("Unknown map: "+value); map=value; break;
                case "--vision":
                    if(value!="fog" && value!="open") throw new ArgumentException("Unknown vision mode");
                    vision=value;
                    break;
                case "--weights":
                    weights=Array.ConvertAll(value.Split(','),x=>double.Parse(x,NumberStyles.Float,CultureInfo.InvariantCulture));
                    if(weights.Length!=6 || weights.Any(x=>!(x>=.4 && x<=2.4))) throw new ArgumentException("Invalid weights");
                    break;
                case "--policy":
                    policySpecified=true;
                    if(value!="baseline" && value!="rollout" && value!="search") throw new ArgumentException("Unknown policy");
                    policy=value;
                    baseline=value=="baseline";
                    break;
                case "--opponent":
                    if(value.Equals("JonAi",StringComparison.OrdinalIgnoreCase)) value="teacher";
                    if(value!="teacher" && value!="default") throw new ArgumentException("Unknown opponent");
                    opponent=value;
                    break;
                default: throw new ArgumentException("Unknown option: "+key);
            }
        }
        if(engineId!=null && policySpecified) throw new ArgumentException("Choose --engine or --policy");
        if(engineId==null) engineId=policy=="search"?"classic":policy;
        if(engineId!="classic" && weights!=null) throw new ArgumentException("--weights requires Classic");
        if(engineId=="baseline" || engineId=="rollout") { policy=engineId; baseline=policy=="baseline"; }
        else if(engineId!="classic") policy="external";
        engine=new SolverSession(engineId,model,!strictEngine);
        if (faction=="auto") faction=enemy=="Rebels" ? "Drakes" : "Undead";
        if (String.IsNullOrEmpty(exe)) exe=FindGame();
        if (!File.Exists(exe)) throw new FileNotFoundException("Cannot find Wesnoth. Set --wesnoth PATH");
        exe=Path.GetFullPath(exe);
    }

    internal static string FindGame()
    {
        return new[] {
            Environment.GetEnvironmentVariable("WESNOTH_EXE"),
            Path.Combine(Home,"wesnoth.exe"),
            @"D:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe",
            @"C:\Program Files (x86)\Steam\steamapps\common\wesnoth\wesnoth.exe",
            @"C:\Program Files\Battle for Wesnoth 1.18\wesnoth.exe"
        }.FirstOrDefault(File.Exists);
    }

    void Install()
    {
        root=Path.Combine(Path.GetTempPath(),"WesDuel-"+Guid.NewGuid().ToString("N"));
        var addons=Path.Combine(root,"data","add-ons");
        var ai=Directory.CreateDirectory(Path.Combine(addons,"WesDuel")).FullName;
        foreach (var file in Bundle.GetManifestResourceNames()) {
            if(file=="teacher.zip") continue;
            using(var src=Bundle.GetManifestResourceStream(file))
            using(var dst=File.Create(Path.Combine(ai,file))) src.CopyTo(dst);
        }
        if (opponent=="teacher") {
            using(var zip=new ZipArchive(Bundle.GetManifestResourceStream("teacher.zip"),ZipArchiveMode.Read)) {
                foreach(var item in zip.Entries) {
                    string path=Path.GetFullPath(Path.Combine(addons,item.FullName));
                    if (!path.StartsWith(addons+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Invalid archive entry");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if(item.Name.Length==0) continue;
                    using(var src=item.Open())
                    using(var dst=File.Create(path)) src.CopyTo(dst);
                }
            }
        }
        File.WriteAllText(Path.Combine(ai,"vision.txt"),vision);
        if(policy=="rollout") File.WriteAllText(Path.Combine(ai,"rollout.txt"),"1");
        if(baseline) File.WriteAllText(Path.Combine(ai,"baseline.txt"),"1");
        if(observer!=null) File.WriteAllText(Path.Combine(ai,"stream.txt"),"1");
        reply=Path.Combine(ai,"answer.txt");
        File.WriteAllText(reply,"0 0\n");
    }
    ProcessStartInfo Command()
    {
        int other=3-side;
        string fog=vision=="fog" ? "yes" : "no";
        string args = "--wnoconsole --no-log-to-file --nogui --nodelay --nosound --exit-at-end --multiplayer --era era_default"
            +" --log-info=ai/testing,ai/config --userdata-dir \""+root+"\" --userconfig-dir \""+root+"\" --usercache-dir \""+root+"\\cache\""
            +" --scenario "+Maps[map]+" --rng-seed "+seed+" --turns "+turns
            +" --controller 1:ai --controller 2:ai --side \""+side+":"+faction+"\" --side \""+other+":"+enemy+"\""
            +" --parm 1:fog:"+fog+" --parm 2:fog:"+fog
            +" --ai-config "+side+":~add-ons/WesDuel/ai.cfg"
            +(opponent=="teacher"?" --log-debug=ai/stage/rca --ai-config "+other+":~add-ons/selected_teacher/ai.cfg":"");
        var info=new ProcessStartInfo(exe,args) {
            UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=Path.GetDirectoryName(exe),
            RedirectStandardOutput=true, RedirectStandardError=true
        };
        info.EnvironmentVariables["SDL_VIDEODRIVER"]="dummy";
        info.EnvironmentVariables["SDL_AUDIODRIVER"]="dummy";
        return info;
    }

    void Log(string line)
    {
        if(line.Contains("Successfully read AI configuration from file '~add-ons/selected_teacher/ai.cfg'"))
            teacherLoaded=true;
        if(line.Contains("debug ai/stage/rca: ")) {
            if(line.Contains("Executing best candidate action:") && line.Contains("[arena_bot]")) teacherActions++;
            return;
        }
        if(line.Contains("info ai/stage/rca: ")) return;
        if(line.Contains("info ai/config: ") && !line.Contains("Successfully read")) return;
        int k=line.IndexOf("ai/testing: ",StringComparison.Ordinal);
        if(k>=0) {
            string value=line.Substring(k+12);
            if(value.StartsWith("WINNER: ")) {resultTime=elapsed.ElapsedMilliseconds; winner=int.Parse(value.Substring(8)); Interlocked.Exchange(ref deadline,0);}
            if(value.StartsWith("DRAW:")) draw=true;
            if(value.StartsWith("GAME_END_TURN: ")) endTurn=int.Parse(value.Substring(15));
            if(trace && !quiet) Console.WriteLine(value);
        } else if(line.Contains(" error ") || line.Contains("stack traceback") || line.Contains("unknown option")
                || line.Contains("Error while") || line.Contains("Invalid scenario")) {
            error=true;
            Console.Error.WriteLine(line);
        } else if(trace && !quiet && line.Length>0) Console.Error.WriteLine(line);
    }

    SolverSession engine;
    bool failureReported;
    void Receive(string line)
    {
        if(line.StartsWith("WD@ ")) {
            if(observer!=null) observer(line);
            return;
        }
        if(line.StartsWith("WD> ")) {
            started=elapsed.ElapsedMilliseconds;
            pending=int.Parse(line.Substring(4));
            Interlocked.Exchange(ref deadline,started+pending);
            watchdog.Change(pending,Timeout.Infinite);
            return;
        }
        if(line.StartsWith("WD? ")) {
            int pos=line.IndexOf(' ',4);
            var id=line.Substring(4,pos-4);
            if(!id.Contains(".")) requests++;
            string decision;
            Planner.Tuning=weights;
            try { decision=engine.Reply(line.Substring(pos+1)); }
            finally { Planner.Tuning=null; }
            if(engine.Failure!=null && !failureReported) {
                failureReported=true;
                Console.Error.WriteLine("Engine failed: "+engine.Failure+(strictEngine?". Stopping.":". Using Classic."));
                if(strictEngine) throw new InvalidOperationException("External engine stopped");
            }
            if(decision=="S,engine_stop,0") throw new InvalidOperationException("Engine requested handoff");
            string payload=engine.Payload;
            if(payload!=null && payload.Contains("#")) rollouts++;
            if(payload!=null && capture && !quiet && framesThisTurn<2 && Planner.SearchReport!=null && payload.Contains("~")) {
                framesThisTurn++;
                Console.WriteLine("FRAME "+payload);
            }
            if(payload!=null && Planner.SearchReport!=null && trace && !quiet) Console.WriteLine("SEARCH "+Planner.SearchReport);
            // Only complete, matching lines are accepted. The Lua reader may briefly
            // hold the previous answer open, so retry within a small bounded window.
            for(int i=0;i<15;i++) {
                try { File.WriteAllText(reply,id+" "+decision+"\n"); return; }
                catch(IOException) { Thread.Sleep(1); }
            }
            return;
        }
        if(line.StartsWith("WD! ")) {
            Interlocked.Exchange(ref deadline,0);
            watchdog.Change(Timeout.Infinite,Timeout.Infinite);
            var f=line.Split(' ');
            int index=int.Parse(f[1]), ms=int.Parse(f[2]), budget=int.Parse(f[3]);
            int kind=budget==10000?0:budget==5000?1:2;
            maxima[kind]=Math.Max(maxima[kind],ms);
            totalMs+=ms;
            if(line.EndsWith(" skipped")) skipped++;
            if(ms>budget) overruns++;
            if(f[4]=="local") fallbacks++;
            if(index!=++steps || pending!=budget) error=true;
            pending=0;
            if(observer!=null) observer(line);
            if(trace && !quiet) Console.WriteLine(line);
        } else if(line.StartsWith("WD# ")) {
            if(line.StartsWith("WD# turn=")) framesThisTurn=0;
            if(line.StartsWith("WD# vision=")) {
                var flags=vision=="fog" ? "true,true" : "false,false";
                visionChecked=line=="WD# vision="+vision+" fog="+flags+" shroud=false,false";
                if(!visionChecked) { error=true; Stop(); }
            }
            try {
                child.Refresh();
                peakBytes=Math.Max(peakBytes,child.PeakWorkingSet64);
            } catch(InvalidOperationException) { /* already exited */ }
            if(!quiet) Console.WriteLine(line.Substring(4));
        } else Log(line);
    }
    // Lua has its own soft cutoff. This outer guard stops the match
    // if an engine call blocks for longer than the remaining budget.
    void CheckDeadline(object state)
    {
        long limit=Interlocked.Read(ref deadline);
        if(limit>0 && elapsed.ElapsedMilliseconds>=limit &&
           Interlocked.CompareExchange(ref deadline,0,limit)==limit) {
            watchdogFired=true;
            Stop();
        }
    }

    void Stop()
    {
        try { if(!child.HasExited) child.Kill(); }
        catch(InvalidOperationException) { /* not started or already disposed */ }
        catch(System.ComponentModel.Win32Exception) { if(!child.HasExited) throw; }
    }
    internal void Cancel()
    {
        cancelled=true;
        if(engine!=null) engine.Dispose();
        Stop();
    }

    internal int Run()
    {
        try {
            Install();
            child.StartInfo=Command();
            if(!quiet) Console.WriteLine("WesDuel {0} seed={1} side={2} {3} vs {4}/{5}",map,seed,side,faction,opponent=="teacher"?"JonAi":opponent,enemy);
            elapsed.Start();
            watchdog=new Timer(CheckDeadline,null,Timeout.Infinite,Timeout.Infinite);
            child.Start();
            if(cancelled) Stop();
            child.ErrorDataReceived+=(s,e)=>{if(e.Data!=null) Log(e.Data);};
            child.BeginErrorReadLine();
            string line;
            while((line=child.StandardOutput.ReadLine())!=null) Receive(line);
            child.WaitForExit();
            elapsed.Stop();
            // A game-ending attack can unwind the Lua call before it prints WD!.
            if(pending!=0 && winner!=0 && requests==steps+1) {
                int ms=(int)Math.Max(0,resultTime-started);
                Receive("WD! "+(steps+1)+" "+ms+" "+pending+" cli terminal");
            }
            if(watchdogFired) { overruns++; error=true; }
            if(steps!=requests || pending!=0 || overruns>0) error=true;
            if(!visionChecked) {
                Console.Error.WriteLine("Unconfirmed side visibility. Ignoring game result.");
                error=true;
            }
            if(opponent=="teacher" && (!teacherLoaded || teacherActions==0)) {
                Console.Error.WriteLine("No verified reference actions. Ignoring game result.");
                error=true;
            }
            if(child.ExitCode!=0 || endTurn==0 || steps==0 || requests==0 || (winner==0 && !draw) || (winner!=0 && draw)) error=true;
            string result=error?"error":draw?"draw":winner==side?"win":"loss";
            Outcome=cancelled?"cancelled":result;
            if(observer!=null) return cancelled || error ? 2 : 0;
            var me=Process.GetCurrentProcess();
            string external=policy=="external"?" engine="+engineId+" active="+engine.EngineId+" engine_fallback="+(engine.Failure==null?0:1):"";
            Console.WriteLine("RESULT {0} map={1} seed={2} side={3} faction={4} enemy={5} opponent={6} turn={7} steps={8} first_ms={9} turn_ms={10} step_ms={11} over={12} fallback={13} wall_s={14:F2} cli_cpu_ms={15:F0} cli_peak_mb={16:F1} game_peak_mb={17:F1} elapsed_ms={18} teacher_actions={19} rollout_inputs={21} vision={22} policy={23} weights={24}{25} skipped={20}",
                result,map,seed,side,faction.Replace(" ","_"),enemy.Replace(" ","_"),opponent,endTurn,steps,
                maxima[0],maxima[1],maxima[2],overruns,fallbacks,elapsed.Elapsed.TotalSeconds,
                me.TotalProcessorTime.TotalMilliseconds,me.PeakWorkingSet64/1048576.0,peakBytes/1048576.0,totalMs,teacherActions,skipped,rollouts,vision,policy,
                policy=="search" ? String.Join(",",(weights ?? Planner.DuelWeights).Select(x=>x.ToString("G",CultureInfo.InvariantCulture))) : "none",
                external);
            return error || overruns!=0 ? 2:0;
        } finally {
            if(engine!=null) engine.Dispose();
            Stop();
            if(watchdog!=null) watchdog.Dispose();
            child.Dispose();
            if(root!=null && Directory.Exists(root)) {
                try { Directory.Delete(root,true); } catch(IOException e) {Console.Error.WriteLine(e.Message);}
            }
        }
    }
    static int Main(string[] args)
    {
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        if(args.Length==0 || args[0]=="--help" || args[0]=="-h") { Help(); return 0; }
        try {
            if(args.Length==1 && args[0]=="engines") { EngineCatalog.List(); return 0; }
            var app=new Program();
            app.Parse(args);
            Console.CancelKeyPress+=(s,e)=>{ e.Cancel=true; app.Cancel(); };
            return app.Run();
        }
        catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 2; }
    }
}
