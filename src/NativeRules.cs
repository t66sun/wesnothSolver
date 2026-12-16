using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

// B starts a decision. Q asks for a batch of legalities, native routes or
// combat distributions. R contains results in the same order. No scripts,
// file paths or executable Lua are accepted in either direction.
internal sealed class NativeRules : IGameRules
{
    readonly Position b;
    readonly Dictionary<string,string> answers=new Dictionary<string,string>();
    readonly List<string> queries=new List<string>();
    readonly HashSet<string> requested=new HashSet<string>();
    int round;
    internal NativeRules(Position board) { b=board; }
    static int Num(string s) { return int.Parse(s,CultureInfo.InvariantCulture); }
    static double Real(string s) { return double.Parse(s,CultureInfo.InvariantCulture); }
    static int[] Vector(string s) { return s.Length==0?new int[0]:Array.ConvertAll(s.Split('|'),Num); }
    static string Decode(string s) {
        var bytes=new byte[s.Length/2];
        for(int i=0;i<bytes.Length;i++) bytes[i]=Convert.ToByte(s.Substring(2*i,2),16);
        return Encoding.UTF8.GetString(bytes);
    }
    internal static Position Read(string text) {
        var b=new Position();
        foreach(string record in text.Split(';')) {
            if(record.Length==0) continue;
            var f=record.Split(',');
            switch(f[0]) {
                case "B":
                    b.Width=Num(f[1]); b.Height=Num(f[2]); b.Side=Num(f[3]); b.Turn=Num(f[4]);
                    b.Gold=Num(f[5]); b.Last=Num(f[6]); b.Tod=Num(f[7]); b.NextTod=Num(f[8]);
                    int mode=Num(f[9]);
                    b.Campaign=(mode&1)!=0; b.ReserveFinish=(mode&2)!=0; b.Fog=(mode&4)!=0;
                    b.Shroud=(mode&8)!=0; b.Baseline=(mode&16)!=0; b.Rollout=(mode&32)!=0; b.SplitRound=(mode&64)!=0;
                    b.Limit=Num(f[10]); b.Elapsed=Num(f[11]); b.Spawn=Num(f[12]);
                    b.BaseIncome=Num(f[13]); b.VillageGold=Num(f[14]); b.Support=Num(f[15]);
                    b.Cycle=Vector(f[16]); b.Signpost=Num(f[17]); b.Objectives=Decode(f[18]); b.Scenario=Decode(f[19]);
                    break;
                case "T":
                    int[] layout=Vector(f[1]);
                    if(layout.Length!=b.Width*b.Height) throw new InvalidDataException("Incomplete board");
                    for(int i=0;i<layout.Length;i++) {
                        int t=layout[i];
                        if(t>=0) b.Add((i/b.Height+1)*1000+i%b.Height+1,t/8,(t&4)!=0,(t&2)!=0,(t&1)!=0,false);
                    }
                    b.Connect();
                    break;
                case "Z": foreach(int k in Vector(f[1])) b.Map[k].Hidden=true; break;
                case "V": b.Map[Num(f[1])].Owner=Num(f[2]); break;
                case "U":
                    int flags=Num(f[3]);
                    var a=new Piece{At=b.Map[Num(f[1])],Side=Num(f[2]),Leader=(flags&1)!=0,
                        Hero=(flags&2)!=0,Poison=(flags&4)!=0,Slow=(flags&8)!=0,Heals=(flags&16)!=0,
                        Skirmish=(flags&32)!=0,Regen=(flags&64)!=0,Statue=(flags&128)!=0,Fixed=(flags&256)!=0,
                        AfterWrap=(flags&512)!=0,
                        Hp=Num(f[4]),Max=Num(f[5]),Moves=Num(f[6]),Speed=Num(f[7]),Attacks=Num(f[8]),
                        Level=Num(f[9]),Cost=Num(f[10]),Xp=Num(f[11]),Need=Num(f[12]),Align=Num(f[13]),
                        Type=Decode(f[14]),Id=Decode(f[15]),Name=Decode(f[16]),ObservationOrder=Num(f[17]),
                        Res=Vector(f[18]),Move=Vector(f[19]),Defense=Vector(f[20])};
                    foreach(var encoded in f[21].Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries)) {
                        var w=encoded.Split(':');
                        a.Weapons.Add(new Arm{Damage=Num(w[0]),Count=Num(w[1]),Kind=Num(w[2]),
                            Ranged=w[3]=="1",Accuracy=Num(w[4])});
                    }
                    if(a.Own) a.Reach.Add(a.At);
                    foreach(int k in Vector(f[22])) a.Reach.Add(b.Map[k]);
                    b.Place(a);
                    break;
                case "H":
                    b.Roster.Add(new Hire{Index=b.Roster.Count+1,Type=Decode(f[1]),Cost=Num(f[2]),Hp=Num(f[3]),
                        Level=Num(f[4]),Id=Decode(f[5]),Xp=Num(f[6]),MaxXp=Num(f[7]),Recall=Num(f[8])});
                    break;
                default: throw new InvalidDataException("Unknown observation");
            }
        }
        b.Units.Sort((a,c)=>a.ObservationOrder.CompareTo(c.ObservationOrder));
        return b;
    }

    public bool Pending { get { return queries.Count!=0; } }
    string Get(string key) {
        string answer;
        if(answers.TryGetValue(key,out answer)) return answer;
        if(requested.Add(key)) queries.Add(key);
        return null;
    }
    internal string Queries() {
        if(++round>8) throw new InvalidDataException("Too many rule query batches");
        return "Q "+string.Join(";",queries);
    }
    internal void Accept(string response) {
        if(!response.StartsWith("R ",StringComparison.Ordinal)) throw new InvalidDataException("Expected rule results");
        var rows=response.Substring(2).Split(';');
        if(rows.Length!=queries.Count) throw new InvalidDataException("Incomplete rule batch");
        for(int i=0;i<rows.Length;i++) answers.Add(queries[i],rows[i]);
        queries.Clear();
    }
    public bool Legal(Hire hire,Cell h) { return Get("L,"+hire.Index+","+h.Key)=="1"; }
    public Route Path(Piece a,Cell goal,int[] costs) {
        string question=(costs==null?"P,":"W,")+a.At.Key+","+goal.Key;
        if(costs!=null) question+=","+string.Join("|",costs);
        string row=Get(question);
        if(row==null || row=="-") return null;
        var f=row.Split(',');
        return new Route{Cost=Real(f[0]),Steps=Vector(f[1]).TakeWhile(k=>b.Map.ContainsKey(k)).Select(k=>b.Map[k]).ToArray()};
    }
    static Effects Outcome(string row) {
        var fields=row.Split('|');
        var result=new Effects{Average=Real(fields[0]),Slowed=Real(fields[1]),Poisoned=Real(fields[2])};
        for(int i=3;i<fields.Length;i++) {
            var pair=fields[i].Split(':');
            result.Hp[Num(pair[0])]=Real(pair[1]);
        }
        return result;
    }
    public Combat Simulate(Piece a,Cell h,Piece e,int weapon) {
        string row=Get("C,"+a.At.Key+","+h.Key+","+e.At.Key+","+weapon);
        if(row==null) return null;
        var halves=row.Split(',');
        return new Combat{Attacker=Outcome(halves[0]),Defender=Outcome(halves[1])};
    }
}
