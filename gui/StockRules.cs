using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Read data from the same Wesnoth installation as the visible game. This is
// a deliberately small reader for ordinary mainline definitions, not a WML
// preprocessor. Do not run macros, scripts or add-on content from a save.
internal sealed class StockRules
{
    internal sealed class Weapon
    {
        internal string DamageType="blade";
        internal int Damage,Blows;
        internal bool Ranged,Magic,Marksman,Slow,Poison,Drain,First,Charge,Backstab,Berserk,Swarm;
    }
    internal sealed class Kind
    {
        internal string Id,Name,MoveType="smallfoot",Alignment,Race;
        internal int Hp=34,Speed=5,Cost=15,Level=1,Xp=150;
        internal bool Skirmisher,Heals,Regen;
        internal readonly List<Weapon> Weapons=new List<Weapon>();
        internal readonly Dictionary<string,int> Stats=new Dictionary<string,int>();
        internal Kind Parent;
        internal int Get(string group,string key,int fallback)
        {
            int n;
            if(Stats.TryGetValue(group+"/"+key,out n)) return n;
            return Parent==null?fallback:Parent.Get(group,key,fallback);
        }
        int FordCost(bool worst)
        {
            int land=Get("movement_costs","flat",1),water=Get("movement_costs","shallow_water",99);
            return worst?Math.Max(land,water):Math.Min(land,water);
        }
        internal int CostTo(StockBoard.Cell c)
        {
            if(c.Ground=="impassable") return 99;
            if(c.Ground=="ford") return FordCost(false);
            int n=Get("movement_costs",c.Ground,99);
            if(c.Ground=="forest" && c.Base!="flat") n=Math.Min(n,Get("movement_costs",c.Base,99));
            // ^Tf and ^Tfi use mvt_alias=-,_bas,Tt (worst component).
            if(c.Ground=="fungus" && c.Base!="fungus")
                n=Math.Max(n,c.Base=="ford"?FordCost(true):Get("movement_costs",c.Base,99));
            return n<=0?99:n;
        }
        int Defense(string terrain,int fallback=60)
        {
            if(terrain=="ford") return Math.Min(Get("defense","flat",60),Get("defense","shallow_water",60));
            return Get("defense",terrain,fallback);
        }
        internal int Hit(StockBoard.Cell c)
        {
            int p=Defense(c.Ground);
            if(c.Ground=="forest") p=Math.Min(Math.Abs(p),Math.Abs(Defense(c.Base)));
            // Compare signed values first so a negative defense cap wins.
            if(c.Ground=="fungus" && c.Base!="fungus") p=Math.Min(p,Defense(c.Base,100));
            return Math.Min(100,Math.Max(10,Math.Abs(p)));
        }
    }
    readonly Dictionary<string,Kind> types=new Dictionary<string,Kind>();
    readonly Dictionary<string,Kind> moves=new Dictionary<string,Kind>();
    readonly Dictionary<string,string> translations=new Dictionary<string,string>();
    internal StockRules(string game,string language)
    {
        string core=Path.Combine(game,"data","core");
        Parse(Path.Combine(core,"units.cfg"),true);
        foreach(string file in Directory.GetFiles(Path.Combine(core,"units"),"*.cfg",SearchOption.AllDirectories))
            Parse(file,false);
        foreach(var kind in types.Values) {
            Kind move;
            if(!moves.TryGetValue(kind.MoveType,out move)) moves.TryGetValue("smallfoot",out move);
            kind.Parent=move;
        }
        if(language=="zh_CN") ReadMo(Path.Combine(game,"translations","zh_CN","LC_MESSAGES","wesnoth-units.mo"));
    }
    static string Word(string s) { return s.Trim().TrimStart('_').Trim().Trim('"'); }
    // Several mainline movement types share tables in core/macros/movetypes.cfg.
    // Read only these data blocks, in place, so later per-type overrides win.
    // No recursive expansion, includes, or save/add-on input.
    static IEnumerable<string> MovementLines(string file)
    {
        string path=Path.Combine(Path.GetDirectoryName(file),"macros","movetypes.cfg");
        var tables=new Dictionary<string,List<string>>();
        if(File.Exists(path)) {
            List<string> rows=null;
            foreach(string line in File.ReadLines(path)) {
                string s=line.Trim();
                if(s.StartsWith("#define ")) {
                    string name=s.Substring(8).TrimStart().Split(' ')[0];
                    rows=null;
                    if(name=="FLY_MOVE" || name=="FLY_DEFENSE" || name=="DRAKEFLY_MOVE" ||
                        name=="MOUNTAIN_MOVE" || name=="MOUNTAIN_DEFENSE")
                        tables[name]=rows=new List<string>();
                } else if(s=="#enddef") rows=null;
                else if(rows!=null) rows.Add(line);
            }
        }
        foreach(string line in File.ReadLines(file)) {
            string s=line.Trim();
            if(s.Length>2 && s[0]=='{' && s[s.Length-1]=='}') {
                string[] args=s.Substring(1,s.Length-2).Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
                List<string> rows;
                if(args.Length>0 && tables.TryGetValue(args[0],out rows)) {
                    foreach(string row in rows) yield return args.Length==2?row.Replace("{DEFENSE_NUMBER}",args[1]):row;
                    continue;
                }
            }
            yield return line;
        }
    }
    void Parse(string file,bool movement)
    {
        string start=movement?"[movetype]":"[unit_type]";
        Kind t=null;
        Weapon w=null;
        string group="";
        bool variation=false;
        foreach(string line in movement?MovementLines(file):File.ReadLines(file)) {
            string s=line.Trim();
            if(s==start) { t=new Kind(); w=null; group=""; variation=false; continue; }
            if(t==null || s.Length<2 || s[0]=='#') continue;
            // A variant can override terrain costs without changing the base type.
            if(s=="[variation]") { variation=true; continue; }
            if(s=="[/variation]") { variation=false; continue; }
            if(variation) continue;
            if(s.StartsWith("{UNIT_BODY_WALKING_CORPSE_STATS ") || s.StartsWith("{UNIT_BODY_SOULLESS_STATS ")) {
                string[] args=s.TrimEnd('}').Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
                int speed,hp;
                if(args.Length==4 && int.TryParse(args[2],out speed) && int.TryParse(args[3],out hp)) {
                    t.MoveType=args[1]; t.Speed=speed; t.Hp=hp;
                }
                continue;
            }
            if(s=="[/unit_type]" || s=="[/movetype]") {
                if(movement && !String.IsNullOrEmpty(t.Name)) moves[t.Name]=t;
                if(!movement && !String.IsNullOrEmpty(t.Id)) types[t.Id]=t;
                t=null; continue;
            }
            if(s=="[attack]") { w=new Weapon(); group="attack"; continue; }
            if(s=="[/attack]") {
                if(w!=null && w.Blows>0 && w.Damage>0) t.Weapons.Add(w);
                w=null; group=""; continue;
            }
            if(w!=null) {
                if(s.Contains("WEAPON_SPECIAL_SLOW")) w.Slow=true;
                if(s.Contains("WEAPON_SPECIAL_POISON")) w.Poison=true;
                if(s.Contains("WEAPON_SPECIAL_DRAINS")) w.Drain=true;
                if(s.Contains("WEAPON_SPECIAL_FIRSTSTRIKE")) w.First=true;
                if(s.Contains("WEAPON_SPECIAL_CHARGE")) w.Charge=true;
                if(s.Contains("WEAPON_SPECIAL_BACKSTAB")) w.Backstab=true;
                if(s.Contains("WEAPON_SPECIAL_BERSERK")) w.Berserk=true;
                if(s.Contains("WEAPON_SPECIAL_SWARM")) w.Swarm=true;
                if(s.Contains("WEAPON_SPECIAL_MAGICAL")) w.Magic=true;
                if(s.Contains("WEAPON_SPECIAL_MARKSMAN")) w.Marksman=true;
            }
            if(s.Contains("ABILITY_REGENERATES")) t.Regen=true;
            if(s.Contains("ABILITY_SKIRMISHER")) t.Skirmisher=true;
            if(s.Contains("ABILITY_HEALS") || s.Contains("ABILITY_CURES")) t.Heals=true;
            if(s[0]=='[') {
                group=s[1]=='/'?"":s.Trim('[',']');
                continue;
            }
            int eq=s.IndexOf('=');
            if(eq<1 || s.Length>260) continue;
            string key=s.Substring(0,eq).Trim(),v=Word(s.Substring(eq+1));
            int n;
            int.TryParse(v,out n);
            if(w!=null) {
                if(key=="damage") w.Damage=n;
                if(key=="number") w.Blows=n;
                if(key=="type") w.DamageType=v;
                if(key=="range") w.Ranged=v=="ranged";
            } else if(group=="resistance" || group=="defense" || group=="movement_costs") {
                if(n!=0) t.Stats[group+"/"+key]=n;
            } else if(group=="" && (movement || line.Length-s.Length<=4)) {
                switch(key) {
                    case "name": if(t.Name==null) t.Name=v; break;
                    case "id": if(t.Id==null) t.Id=v; break;
                    case "hitpoints": if(n>0) t.Hp=n; break;
                    case "experience": if(n>0) t.Xp=n; break;
                    case "level": t.Level=n; break;
                    case "movement": if(n>0) t.Speed=n; break;
                    case "movement_type": t.MoveType=v; break;
                    case "alignment": t.Alignment=v; break;
                    case "race": t.Race=v; break;
                    case "cost": if(n>0) t.Cost=n; break;
                }
            }
        }
    }
    internal Kind Find(string name)
    {
        Kind k;
        return types.TryGetValue(name,out k)?k:null;
    }
    internal void Resolve(StockBoard b)
    {
        foreach(var u in b.Units.Values) {
            u.Kind=Find(u.Type);
            if(u.Kind==null || u.Kind.Parent==null) throw new InvalidOperationException("stock_units");
            int hp=u.Kind.Hp+(u.Resilient?4+u.Kind.Level:0)+(u.Strong?1:0);
            if(u.Quick) hp=(hp*95+50)/100;
            u.Max=Math.Max(u.Hp,hp);
            u.Speed=u.Kind.Speed+(u.Quick?1:0);
            int xp=(u.Kind.Xp*b.Experience+50)/100;
            u.Need=(u.Intelligent?(xp*80+50)/100:xp)-u.Xp;
            if(u.Cost<=0) u.Cost=u.Kind.Cost;
        }
    }
    // The recruitment filter matches the displayed translation, not unit IDs.
    void ReadMo(string file)
    {
        if(!File.Exists(file)) return;
        byte[] bytes=File.ReadAllBytes(file);
        if(bytes.Length<28 || BitConverter.ToUInt32(bytes,0)!=0x950412deU) return;
        int n=BitConverter.ToInt32(bytes,8),a=BitConverter.ToInt32(bytes,12),b=BitConverter.ToInt32(bytes,16);
        if(n<0 || n>100000 || a<0 || b<0 || Math.Max(a,b)>bytes.Length-n*8) return;
        for(int i=0;i<n;i++) {
            int len=BitConverter.ToInt32(bytes,a+8*i);
            if(len==0 || len>100) continue;
            string id=Encoding.UTF8.GetString(bytes,BitConverter.ToInt32(bytes,a+8*i+4),len);
            len=BitConverter.ToInt32(bytes,b+8*i);
            if(len>0 && len<150) translations[id]=Encoding.UTF8.GetString(bytes,BitConverter.ToInt32(bytes,b+8*i+4),len);
        }
    }
    internal string Label(Kind t)
    {
        string v,n=t.Name??t.Id;
        if(translations.TryGetValue(n,out v)) n=v;
        return n.Substring(n.LastIndexOf('^')+1);
    }
}
