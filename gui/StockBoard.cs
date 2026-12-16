using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

// A short-lived, filtered view of a normal 1.18 save. Never load replay commands,
// variables, scripts, future events, random state or the other players' economies.
internal sealed class StockBoard
{
    internal sealed class Unit
    {
        internal int Pos,Side,Hp,Moves,Attacks,Max,Xp,Speed,Need,Cost;
        internal string Id,Name,Extra;
        internal bool Fixed,Hero,Statue,Resilient,Intelligent,Dextrous,Fearless;
        internal string Type;
        internal bool Leader,Slow,Quick,Strong,Poisoned;
        internal StockRules.Kind Kind;
    }

    internal sealed class Cell
    {
        internal int Key,Owner,Start;
        internal bool Castle,Keep,Village,Visible;
        internal string Ground,Base;
        internal readonly List<int> Near=new List<int>(6);
    }
    internal readonly Dictionary<int,Cell> Map=new Dictionary<int,Cell>();
    internal readonly Dictionary<int,Unit> Units=new Dictionary<int,Unit>();
    internal readonly List<Unit> Ours=new List<Unit>(), Enemy=new List<Unit>();
    internal int Width,Height,Side,Turn,Gold,Light,Turns;
    internal string Scenario,Name,Faction,Color;
    internal string[] Recruits;
    internal bool Campaign,CanEnd,Fog,Shroud,SplitRound;
    internal int Experience,Income,VillageGold,VillageSupport;
    internal string Objectives;
    internal int[] Cycle;
    internal readonly HashSet<int> Allies=new HashSet<int>();
    internal Unit Leader { get { return Ours.Find(u=>u.Leader); } }
    internal int Villages { get { return Map.Values.Count(c=>c.Owner==Side); } }

    internal static int X(int k) { return k/1000; }
    internal static int Y(int k) { return k%1000; }
    internal static int Hex(int x,int y) { return x*1000+y; }
    internal static int Distance(int a,int b) { return Battlefield.Distance(a,b); }

    internal void Connect()
    {
        foreach(var c in Map.Values) {
            int d=X(c.Key)%2==1?-1:1;
            foreach(int delta in new[]{-1,1,1000,-1000,1000+d,-1000+d})
                if(Map.ContainsKey(c.Key+delta)) c.Near.Add(c.Key+delta);
        }
    }

    sealed class Fields : Dictionary<string,string>
    {
        internal string Get(string key) { string v; return TryGetValue(key,out v)?v:""; }
        internal bool Yes(string key) { string v=Get(key); return v=="yes" || v=="true" || v=="1"; }
        internal int Num(string key) { int n; return int.TryParse(Get(key),out n)?n:0; }
        internal int Pos { get { return Hex(Num("x"),Num("y")); } }
    }

    // Only direct children of snapshot, side, and unit are data. In particular
    // [event][unit] templates and recalled units have no place in this board.
    sealed class SideData
    {
        internal readonly Fields Team=new Fields();
        internal readonly List<Fields> Units=new List<Fields>();
        internal readonly List<int> Villages=new List<int>();
    }
    static string Value(string value,TextReader input)
    {
        value=value.Trim();
        if(value.StartsWith("_",StringComparison.Ordinal)) value=value.Substring(1).TrimStart();
        if(!value.StartsWith("\"",StringComparison.Ordinal)) return value;
        var result=new StringBuilder();
        int i=1;
        for(;;) {
            for(;i<value.Length;i++) {
                if(value[i]=='"') {
                    if(i+1>=value.Length || value[i+1]!='"') return result.ToString();
                    i++;
                }
                result.Append(value[i]);
            }
            if(result.Length>2000000 || (value=input.ReadLine())==null) throw new InvalidDataException();
            result.Append('\n');
            i=0;
        }
    }

    static bool Open(string[] mask,int x,int y)
    {
        return mask==null || (x<mask.Length && mask[x].Length>y+1 && mask[x][0]=='|' && mask[x][y+1]=='1');
    }

    void MakeMap(string data,Fields local)
    {
        string[] fog=local.Yes("fog")?local.Get("fog_data").Split('\n'):null;
        string[] shroud=local.Yes("shroud")?local.Get("shroud_data").Split('\n'):null;
        var rows=data.Trim().Split('\n');
        Height=rows.Length-2;
        Width=rows[0].Split(',').Length-2;
        if(Width<2 || Height<2 || Width>200 || Height>200) throw new InvalidDataException("map");
        for(int y=1;y<=Height;y++) {
            var cells=rows[y].Split(',');
            if(cells.Length!=Width+2) throw new InvalidDataException("map");
            for(int x=1;x<=Width;x++) {
                if(!Open(shroud,x,y)) continue;
                string t=cells[x].Trim();
                int space=t.IndexOf(' '),start=0;
                if(space>0) { int.TryParse(t.Substring(0,space),out start); t=t.Substring(space+1); }
                if(t.Length==0) continue;
                var c=Terrain(t,Hex(x,y));
                c.Visible=Open(fog,x,y);
                c.Start=start;
                Map.Add(c.Key,c);
            }
        }
        Connect();
    }

    internal static Cell Terrain(string code,int key)
    {
        string[] parts=code.Split('^');
        string t=parts[0],o=parts.Length>1?parts[1]:"";
        var c=new Cell { Key=key, Keep=t.StartsWith("K"), Village=o.StartsWith("V"), Visible=true };
        c.Castle=c.Keep || t.StartsWith("C");
        string g="flat";
        if(t.StartsWith("Wo")) g="deep_water";
        else if(t.StartsWith("Wwr")) g="reef";
        else if(t.StartsWith("W")) g="shallow_water";
        else if(t.StartsWith("S")) g="swamp_water";
        else if(t.StartsWith("M")) g="mountains";
        else if(t.StartsWith("H")) g="hills";
        else if(t.StartsWith("D")) g="sand";
        else if(t.StartsWith("A")) g="frozen";
        else if(t=="Tb" || t=="Tt") g="fungus";
        else if(t.StartsWith("U")) g="cave";
        else if(t.StartsWith("Q")) g="unwalkable";
        else if(t.StartsWith("X") || o.StartsWith("X")) g="impassable";
        if(o.StartsWith("B")) g="flat";
        // Legacy groves replace the base. Modern ones combine it with Tt.
        if(o=="Uf" || o=="Ufi") c.Base=c.Ground="fungus";
        else if(o=="Tf" || o=="Tfi") {
            c.Base=c.Castle?"castle":t=="Wwf"?"ford":g;
            c.Ground="fungus";
        } else {
            c.Base=g;
            c.Ground=c.Castle?"castle":c.Village?"village":o.StartsWith("F")?"forest":t=="Wwf"?"ford":g;
        }
        return c;
    }

    internal static StockBoard Load(string path,Func<int,string,bool> marker)
    {
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            int first=stream.ReadByte();
            stream.Position=0;
            using(var raw=first==31 ? (Stream)new GZipStream(stream,CompressionMode.Decompress):stream)
            using(var input=new StreamReader(raw,Encoding.UTF8)) return Read(input,marker);
        }
    }

    static StockBoard Read(TextReader input,Func<int,string,bool> marker)
    {
        var root=new Fields();
        var fields=new Fields();
        var teams=new List<SideData>();
        var light=new List<int>();
        var stack=new List<string>();
        SideData side=null;
        Fields unit=null,values=root;
        bool snapped=false,complete=false;
        int length=0;
        string line;
        while((line=input.ReadLine())!=null) {
            length+=line.Length;
            if(length>16000000 || stack.Count>128) throw new InvalidDataException();
            string s=line.Trim();
            if(s.Length==0 || s[0]=='#') continue;
            if(s[0]=='[' && s.EndsWith("]")) {
                bool close=s.StartsWith("[/");
                string name=s.Substring(close?2:1,s.Length-(close?3:2));
                if(close) {
                    if(stack.Count==0 || stack[stack.Count-1]!=name) throw new InvalidDataException();
                    if(snapped) {
                        if(stack.Count==1) { complete=true; break; }
                        if(stack.Count==2 && name=="time") light.Add(values.Num("lawful_bonus"));
                        if(stack.Count==3 && side!=null && name=="village") side.Villages.Add(values.Pos);
                        if(stack.Count==3 && name=="unit") unit=null;
                        if(stack.Count==2) side=null;
                    }
                    stack.RemoveAt(stack.Count-1);
                } else {
                    stack.Add(name);
                    if(stack.Count==1 && name=="snapshot") snapped=true;
                    if(snapped && stack.Count==2 && name=="side") { side=new SideData(); teams.Add(side); }
                    if(snapped && stack.Count==3 && name=="unit" && side!=null) {
                        unit=new Fields(); side.Units.Add(unit);
                    }
                }
                int n=stack.Count;
                values=n==0?root:!snapped?null:n==1?fields:n==2 && side!=null?side.Team:
                    n==3 && unit!=null?unit:n==4 && unit!=null && stack[3]=="status"?unit:
                    !close && ((n==2 && name=="time") || (n==3 && name=="village"))?new Fields():null;
                continue;
            }
            int eq=s.IndexOf('=');
            if(eq<=0) continue;
            string key=s.Substring(0,eq);
            string content=Value(s.Substring(eq+1),input);
            if(values!=null && key!="random_seed" && key!="random_calls") values[key]=content;
            if(unit!=null && stack.Count==5 && stack[3]=="modifications" && stack[4]=="trait" && key=="id")
                unit["trait_"+content]="yes";
        }
        if(!complete || !fields.ContainsKey("playing_team") || teams.Count==0) throw new InvalidDataException();
        int active=fields.Num("playing_team");
        if(active<0 || active>=teams.Count) throw new InvalidDataException("side");
        var own=teams[active].Team;
        if(own.Get("controller")!="human" || (own.ContainsKey("is_local") && !own.Yes("is_local")) ||
           own.Num("side")!=active+1 || !fields.Yes("init_side_done"))
            throw new InvalidOperationException("human");
        var b=new StockBoard {
            Side=active+1,Turn=fields.Num("turn_at"),Turns=fields.Num("turns"),Gold=own.Num("gold"),
            Scenario=fields.Get("id"),Name=fields.Get("name"),Faction=own.Get("faction"),Color=own.Get("color"),
            Recruits=own.Get("recruit").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries),
            Objectives=own.Get("objectives"),Fog=own.Yes("fog"),Shroud=own.Yes("shroud"),
            Experience=fields.ContainsKey("experience_modifier")?fields.Num("experience_modifier"):100,
            Income=own.Num("income")+2,VillageGold=own.ContainsKey("village_gold")?own.Num("village_gold"):2,
            VillageSupport=own.ContainsKey("village_support")?own.Num("village_support"):1,
            Campaign=root.Get("campaign")!="", CanEnd=fields.Yes("can_end_turn")
        };
        if(light.Count==0) light.Add(0);
        b.Cycle=Enumerable.Range(0,7).Select(i=>light[Math.Abs((fields.Num("current_time")+i)%light.Count)]).ToArray();
        b.Light=b.Cycle[0];
        b.MakeMap(fields.Get("map_data"),own);
        foreach(var t in teams) {
            int n=t.Team.Num("side");
            bool us=n==b.Side;
            bool ally=!us && t.Team.Get("team_name").Split(',').Intersect(own.Get("team_name").Split(',')).Any(x=>x!="");
            if(ally) b.Allies.Add(n);
            if(!b.Campaign && b.Side>1 && n>b.Side && !ally && t.Team.Get("controller")!="null")
                b.SplitRound=true;
            foreach(int k in t.Villages) {
                Cell c;
                if(b.Map.TryGetValue(k,out c) && (us || c.Visible)) c.Owner=n;
            }
            foreach(var f in t.Units) {
                Cell c;
                if(!b.Map.TryGetValue(f.Pos,out c) || f.Yes("hidden")) continue;
                // A cleared hex alone cannot reveal an ambusher or a nightstalker.
                if(!us && (!c.Visible || !marker(f.Pos,t.Team.Get("color")))) continue;
                var u=new Unit {Pos=f.Pos,Side=n,Type=f.Get("type"),Hp=f.Num("hitpoints"),Leader=f.Yes("canrecruit"),
                    Moves=us?f.Num("moves"):0,Attacks=us?f.Num("attacks_left"):0,Slow=f.Yes("slowed"),
                    Id=f.Get("id"),Name=f.Get("name"),Fixed=f.Yes("unrenamable"),Hero=f.Get("ellipse").Contains("hero"),
                    Xp=f.Num("experience"),Cost=f.Num("cost"),Extra=f.Get("extra_recruit"),Statue=f.Yes("petrified"),
                    Resilient=f.Yes("trait_resilient"),Dextrous=f.Yes("trait_dextrous"),Intelligent=f.Yes("trait_intelligent"),
                    Fearless=f.Yes("trait_fearless"),Poisoned=f.Yes("poisoned"),Quick=f.Yes("trait_quick"),Strong=f.Yes("trait_strong")};
                if(u.Hp<1 || u.Hp>512 || u.Type.Length==0 || b.Units.ContainsKey(u.Pos)) continue;
                b.Units.Add(u.Pos,u);
                if(us) b.Ours.Add(u); else if(!ally) b.Enemy.Add(u);
            }
        }
        if(b.Ours.Count==0) throw new InvalidOperationException("leader_gone");
        return b;
    }
}
