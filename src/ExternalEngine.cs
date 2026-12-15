using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Message=System.Collections.Generic.Dictionary<string,object>;

// The plugin sees the complete side observation before Classic generates
// candidates. It never receives references to live game or UI objects.
internal sealed class ExternalEngine : IDecisionEngine
{
    readonly EngineProcess process;
    readonly string model;
    public string Id { get; private set; }
    Decision active;
    Message pending;
    int batches;
    public void Dispose() { process.Dispose(); }
    internal ExternalEngine(EngineInfo info,string model) {
        Id=info.Id;
        this.model=model;
        process=new EngineProcess(info);
    }

    Message Observe(Position b) {
        return new Message {
            {"type","decide"},{"sequence",b.Sequence},{"model",model},
            {"width",b.Width},{"height",b.Height},{"side",b.Side},{"turn",b.Turn},{"lastTurn",b.Last},
            {"scenario",b.Scenario},{"campaign",b.Campaign},{"objectives",b.Objectives},
            {"fog",b.Fog},{"shroud",b.Shroud},{"reserveFinish",b.ReserveFinish},
            {"gold",b.Gold},{"income",b.BaseIncome},{"villageGold",b.VillageGold},{"support",b.Support},
            {"tod",b.Tod},{"nextTod",b.NextTod},{"cycle",b.Cycle},{"spawn",b.Spawn},{"signpost",b.Signpost},
            {"tiles",b.Tiles.Select(h=>new[]{h.Key,h.Terrain,h.Hidden?0:h.Owner,
                (h.Keep?4:0)|(h.Castle?2:0)|(h.Village?1:0)|(h.Hidden?8:0)}).ToArray()},
            {"units",b.Units.Select(u=>new{
                at=u.At.Key,side=u.Side,id=u.Id,name=u.Name,type=u.Type,leader=u.Leader,hero=u.Hero,
                hp=u.Hp,maxHp=u.Max,moves=u.Moves,speed=u.Speed,attacks=u.Attacks,level=u.Level,
                cost=u.Cost,xp=u.Xp,needed=u.Need,alignment=u.Align,poison=u.Poison,slow=u.Slow,
                heals=u.Heals,regenerates=u.Regen,skirmisher=u.Skirmish,statue=u.Statue,fixedName=u.Fixed,
                resistance=u.Res,moveCost=u.Move,defense=u.Defense,reach=u.Reach.Select(h=>h.Key).ToArray(),
                weapons=u.Weapons.Select(w=>new{damage=w.Damage,count=w.Count,kind=w.Kind,
                    ranged=w.Ranged,accuracy=w.Accuracy}).ToArray()
            }).ToArray()},
            {"roster",b.Roster.Select(h=>new{index=h.Index,type=h.Type,id=h.Id,cost=h.Cost,
                hp=h.Hp,level=h.Level,xp=h.Xp,maxXp=h.MaxXp,recall=h.Recall}).ToArray()}
        };
    }

    static void Require(bool ok) { if(!ok) throw new InvalidDataException("engine order"); }
    static int Number(Message m,string name) {
        object n;
        Require(m.TryGetValue(name,out n) && n is int);
        return (int)n;
    }
    static Cell Tile(Position b,Message m,string name) {
        var h=b.Hex(Number(m,name));
        Require(h!=null);
        return h;
    }
    static Piece Actor(Position b,Message m) {
        var a=Tile(b,m,"from").Unit;
        Require(a!=null && a.Own);
        return a;
    }
    static Hire HireAt(Position b,Message m,Cell h) {
        int i=Number(m,"hire");
        Require(i>0 && i<=b.Roster.Count);
        if(!h.Castle || h.Hidden || h.Unit!=null) return null;
        var hire=b.Roster[i-1];
        if((hire.Recall>=0?hire.Recall:hire.Cost)>b.Gold) return null;
        // Stock rules only check the destination. Verify a connected recruiter
        // even for an engine that never asked about this castle.
        var seen=new HashSet<Cell>{h};
        var queue=new Queue<Cell>();
        queue.Enqueue(h);
        while(queue.Count!=0) {
            var c=queue.Dequeue();
            if(c.Keep && c.Unit!=null && c.Unit.Own && c.Unit.Leader) return hire;
            foreach(var n in c.Near) if(n.Castle && seen.Add(n)) queue.Enqueue(n);
        }
        return null;
    }
    static Order Movement(Position b,Message m,Cell h,bool attack) {
        var a=Actor(b,m);
        if(h!=a.At) Require(a.Moves>0 && h.Unit==null && a.Reach.Contains(h));
        else Require(attack);
        var order=new Order{Actor=a,To=h};
        if(attack) {
            var e=Tile(b,m,"target").Unit;
            int w=Number(m,"weapon");
            Require(a.Attacks>0 && e!=null && e.Enemy && h.Near.Contains(e.At) && w>=1 && w<=a.Weapons.Count);
            order.Target=e; order.Weapon=w;
        }
        return order;
    }
    static object Outcome(Effects e) {
        return new{average=e.Average,slowed=e.Slowed,poisoned=e.Poisoned,
            hp=e.Hp.Select(p=>new[]{(double)p.Key,p.Value}).ToArray()};
    }
    static object Query(Decision step,Message m) {
        Require(m!=null);
        var b=step.Board;
        var h=Tile(b,m,"to");
        switch(m["type"] as string) {
            case "path":
                var path=step.Rules.Path(Actor(b,m),h,null);
                return path==null?null:new{cost=path.Cost,steps=path.Steps.Select(x=>x.Key).ToArray()};
            case "legal":
                var hire=HireAt(b,m,h);
                return hire!=null && step.Rules.Legal(hire,h);
            case "combat":
                var a=Movement(b,m,h,true);
                var c=step.Rules.Simulate(a.Actor,h,a.Target,a.Weapon);
                return c==null?null:new{attacker=Outcome(c.Attacker),defender=Outcome(c.Defender)};
            default: throw new InvalidDataException("unknown query");
        }
    }
    Order Validate(Decision step,Message m) {
        var b=step.Board;
        string type=m["type"] as string;
        if(type=="end") return null;
        if(type=="stop") { step.Stop="engine_stop"; return null; }
        var h=Tile(b,m,"to");
        if(type=="recruit" || type=="recall") {
            var hire=HireAt(b,m,h);
            Require(hire!=null && (type=="recall")==(hire.Recall>=0));
            bool ok=step.Rules.Legal(hire,h);
            if(step.Rules.Pending) return null;
            Require(ok);
            return new Order{Hire=hire,To=h};
        }
        Require(type=="move" || type=="attack");
        var order=Movement(b,m,h,type=="attack");
        if(order.Target!=null && b.ReserveFinish) {
            var combat=step.Rules.Simulate(order.Actor,h,order.Target,order.Weapon);
            if(step.Rules.Pending) return null;
            Require(combat!=null);
            order.Kill=combat.Defender.Death;
        }
        return order;
    }
    public Order Choose(Decision step) {
        if(active!=step) {
            if(active!=null && step.Board.Sequence==1) process.Reset();
            active=step;
            batches=0;
            pending=process.Ask(step.Board,Observe(step.Board));
        }
        // A batch can suspend here until Lua supplies the missing answers.
        // Reuse the pending message and never ask the peer to decide twice.
        while((string)pending["type"]=="query") {
            var queries=pending["queries"] as object[];
            Require(batches<3 && queries!=null && queries.Length>0 && queries.Length<=32);
            var results=queries.Select(q=>Query(step,q as Message)).ToArray();
            if(step.Rules.Pending) return null;
            batches++;
            pending=process.Ask(step.Board,new Message{{"type","results"},{"results",results}});
        }
        return Validate(step,pending);
    }
}
