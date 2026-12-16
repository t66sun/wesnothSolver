using System;
using System.Linq;
using System.Collections.Generic;

public sealed class SolverSession : IDisposable
{
    IDecisionEngine engine;
    readonly bool fallback;
    public SolverSession():this("classic") { }
    public SolverSession(string engineId):this(engineId,"",true) { }
    public SolverSession(string engineId,string model,bool fallback) {
        this.fallback=fallback;
        if(engineId=="classic" || engineId=="rollout" || engineId=="baseline") {
            if(!string.IsNullOrEmpty(model)) throw new ArgumentException("Built-in engines do not take a model");
            engine=new ClassicEngine(engineId);
        } else {
            var item=new EngineCatalog().Find(engineId);
            if(item==null || item.BuiltIn) throw new ArgumentException("Unknown engine: "+engineId);
            if(!string.IsNullOrEmpty(model) && !item.Models.Contains(model)) throw new ArgumentException("Unknown model");
            engine=new ExternalEngine(item,model??"");
        }
    }
    public string Failure { get; private set; }
    public string EngineId { get { return engine.Id; } }
    public void Dispose() { engine.Dispose(); }
    internal int Home,EnemyHome,Turn,Sequence;
    internal readonly HashSet<int> Landmarks=new HashSet<int>();
    internal readonly HashSet<int> Reserved=new HashSet<int>();
    internal readonly Dictionary<string,Track> Tracks=new Dictionary<string,Track>();
    internal readonly Dictionary<int,int> Owners=new Dictionary<int,int>();
    Decision current;
    NativeRules native;
    string identity;
    public string Payload { get; private set; }
    internal int FinishAt { get; private set; }
    public bool ExpectedDamageOnly { get; set; }
    public int Unseen { get; private set; }
    public string Reply(string message) {
        if(message.StartsWith("B,",StringComparison.Ordinal)) {
            var board=NativeRules.Read(message);
            native=new NativeRules(board);
            Begin(board,native);
        } else {
            if(current==null || native==null) throw new InvalidOperationException("No board");
            native.Accept(message);
        }
        var choice=Select();
        if(native.Pending) return native.Queries();
        string answer=current.Stop!=null?"S,"+current.Stop+","+(current.Finish==null?0:current.Finish.Key):
            choice==null?"E":choice.Encode();
        native=null;
        current=null;
        return answer;
    }
    internal Order Pick(Position board,IGameRules rules,out string stop) {
        Begin(board,rules);
        var choice=Select();
        stop=current.Stop;
        FinishAt=current.Finish==null?0:current.Finish.Key;
        current=null;
        return choice;
    }
    void Begin(Position board,IGameRules rules) {
        Payload=null;
        string key=board.Scenario+"/"+board.Width+"/"+board.Height+"/"+board.Side+"/"+board.Campaign;
        if(key!=identity || Turn>board.Turn) {
            Home=EnemyHome=Turn=Sequence=0;
            Landmarks.Clear();
            Reserved.Clear();
            Tracks.Clear();
            Owners.Clear();
            identity=key;
        }
        if(Turn!=board.Turn) Reserved.Clear();
        Turn=board.Turn;
        board.Sequence=++Sequence;
        current=new Decision(this,board,rules);
        Unseen=current.Unseen;
    }
    Order Select() {
        Order order;
        try { order=engine.Choose(current); }
        catch(Exception e) {
            if(!(engine is ExternalEngine)) throw;
            Failure=engine.Id+" ("+e.GetBaseException().GetType().Name+")";
            engine.Dispose();
            if(!fallback) { current.Stop="engine_error"; return null; }
            engine=new ClassicEngine("classic");
            current.RestartScan();
            order=current.Rules.Pending?null:engine.Choose(current);
        }
        Payload=current.Payload;
        return current.Rules.Pending?null:current.Complete(order);
    }
}

internal sealed partial class Decision
{
    readonly Position b;
    readonly SolverSession session;
    readonly IGameRules rules;
    internal Position Board { get { return b; } }
    internal IGameRules Rules { get { return rules; } }
    int cutoff;
    internal void RestartScan() { cutoff=Math.Min(b.Limit-370,b.Used+(b.Campaign?3100:1150)); }
    Piece leader,king,courier,intruder;
    Cell home,enemyHome,objective,via,vanguard;
    bool siege,hold,siegeDefense,anyCourier;
    int perimeter;
    Mission mission;
    internal string Payload,Stop;
    internal Cell Finish;
    internal int Unseen;
    double reserve;
    bool Search { get { return !b.Baseline && !b.Rollout; } }
    bool Expired { get { return b.Used>=cutoff; } }
    static int Dist(Cell a,Cell c) { return Battlefield.Distance(a.Key,c.Key); }
    static int Floor(double value) { return (int)Math.Floor(value); }

    internal Decision(SolverSession memory,Position board,IGameRules gameRules) {
        session=memory; b=board; rules=gameRules;
        // Setup counts against the hard deadline. The soft scanning
        // allowance starts once the adapter is ready to supply observations.
        cutoff=Math.Min(b.Limit-370,b.SetupMs+(b.Campaign?3100:1150));
        foreach(var h in b.Villages) {
            if(h.Hidden) session.Owners.TryGetValue(h.Key,out h.Owner);
            else session.Owners[h.Key]=h.Owner;
            if(h.Owner==1) b.Count++;
            else if(h.Owner!=0) b.Theirs++;
        }
        foreach(var a in b.Ours.Where(u=>u.Leader)) {
            leader=a;
            if(session.Home==0) {
                // A takeover can begin long after the commander left the keep.
                Cell start=b.Hex(b.Spawn);
                session.Home=(!b.Campaign && b.Turn>1 && start!=null && start.Keep)?start.Key:a.At.Key;
            }
        }
        foreach(var e in b.Enemies.Where(u=>u.Leader)) {
            king=e;
            if(session.EnemyHome==0) session.EnemyHome=e.At.Key;
        }
        home=b.Hex(session.Home);
        enemyHome=b.Hex(session.EnemyHome);
        if(home!=null && enemyHome==null) {
            enemyHome=home;
            foreach(var h in b.Keeps) if(Dist(h,home)>Dist(enemyHome,home)) enemyHome=h;
        }
        if(b.Campaign) Classify();
        if(b.Fog || b.Shroud) Remember();
        siege=king!=null && b.Ours.Count>=2*b.Enemies.Count+2 && b.Count>=b.Theirs+3 && Unseen==0;
        foreach(var e in b.Enemies) {
            var seen=new HashSet<Cell>();
            e.Entries.Add(e.At);
            foreach(var h in e.Reach) {
                e.Entries.Add(h);
                if(h.Unit==null || !h.Unit.Own)
                    foreach(var n in h.Near) if(seen.Add(n)) n.Threats.Add(e);
            }
            int light=e.AfterWrap && b.Cycle.Length>1 ? b.Cycle[1] : b.NextTod;
            foreach(var w in e.Weapons) {
                double mult=(1+e.Bonus(light)/100.0)*(e.Slow?.5:1);
                w.Power=w.Damage*w.Count*mult*(e.Type=="Horseman"?1.65:1);
                w.Magical=w.Ranged && (e.Type.Contains("Mage") || e.Type=="Dark Adept" || e.Type=="Saurian Augur");
            }
        }
    }

    double Risk(Piece a,Cell h,Piece omit=null) {
        if(!h.Threat) return h.Haze;
        double hit=1-a.Def(h)*.01,high=0,sum=0;
        int count=0;
        foreach(var e in h.Threats) {
            if(e==omit) continue;
            double best=0;
            foreach(var w in e.Weapons) best=Math.Max(best,w.Power*a.Resist(w)*(w.Magical?.7:hit));
            high=Math.Max(high,best); sum+=best; count++;
        }
        if(count<2) return h.Haze+high;
        int cover=h.Near.Count(n=>n.Unit!=null && n.Unit.Own && n.Unit!=a);
        double focus=a.Critical?.83:.59;
        if(h.Village && !a.Critical) focus*=.87;
        return h.Haze+high+(sum-high)*Math.Min(1,(4.5-cover*.65)/(count-1))*(focus-.078*cover);
    }

    // A native query can suspend this method. The next pass shares the same
    // observation, deadline and memory. Only a complete pass enters Planner.
    internal Order ChooseClassic() {
        var list=new List<Order>();
        if(leader==null) { Stop="leader_gone"; return null; }
        Order opening;
        if(SouthGuardOrders(out opening) || HeirOrders(out opening)) return opening;
        if(courier!=null && courier.Moves>0 && courier.Reach.Contains(objective))
            list.Add(new Order{Actor=courier,To=objective,Goal=objective,Score=500});
        if(list.Count==0 && !Expired) {
            var hire=Recruit();
            if(rules.Pending) return null;
            if(hire!=null) list.Add(hire);
        }
        if(b.Campaign && list.Count==0 && !Expired) {
            if(objective!=null && !b.Baseline) {
                Plan();
                if(rules.Pending) return null;
            }
            var screen=Screen();
            if(mission!=null) mission.Screen=screen;
            else if(screen!=null) list.Add(screen);
            else foreach(var a in b.Ready) {
                if(!a.Protected || a.Moves<=0 || !a.At.Threat) continue;
                var retreat=Guard(a);
                if(retreat!=null) { list.Add(retreat); break; }
            }
        }
        if(b.Campaign && king==null && !b.Fog && !b.Shroud && objective==null && !hold && list.Count==0) {
            Stop="objective"; return null;
        }
        if(list.Count==0 || (!b.Campaign && leader.At.Threat)) {
            if(mission!=null) {
                list.AddRange(mission.Choices.Take(3));
                if(mission.Screen!=null) { mission.Screen.Score=35; list.Add(mission.Screen); }
            }
            if(!Expired) Tactics(list);
            if(!Expired) {
                var moves=new List<Order>();
                var top=Movement(moves);
                if(top!=null) {
                    list.Add(top);
                    if(!b.Baseline && (top.Score<70 || mission!=null))
                        list.AddRange(moves.Where(m=>m!=top && (Search || m.Score>=top.Score-4)));
                }
            }
        }
        if(rules.Pending) return null;
        if(Expired && list.Count==0) { Stop="late"; return null; }
        Payload=Describe(list);
        int picked=Planner.Choose(session.ExpectedDamageOnly?
            System.Text.RegularExpressions.Regex.Replace(Payload,@",\d+:\d+(?:\|\d+:\d+)*(?=;)",""):Payload);
        return picked==0?null:list[picked-1];
    }

    // Every engine respects the user's last-action handoff. Only a completed
    // decision may reserve a destination, never an intermediate query batch.
    internal Order Complete(Order action) {
        if(Stop!=null) return null;
        if(b.ReserveFinish) Finisher(action);
        if(Stop!=null) return null;
        if(action!=null && action.Actor!=null && action.Actor.At!=action.To && action.Goal!=null &&
           action.Goal.Village && Dist(action.To,action.Goal)<=action.Actor.Speed) session.Reserved.Add(action.Goal.Key);
        return action;
    }
}
