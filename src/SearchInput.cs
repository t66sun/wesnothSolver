using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

internal sealed partial class Decision
{
    // Keep the existing Planner format so archived captures, parameter
    // evaluations and the executable's live search exercise the same code.
    static int Tenths(double n) { return Floor(n*10+.5); }
    static string Row(params object[] fields) { return string.Join(",",fields)+";"; }
    string Describe(List<Order> list) {
        var prior=new StringBuilder();
        foreach(var p in list) {
            prior.Append(Floor(p.Score*100));
            var e=p.Target;
            if(e!=null) {
                prior.Append(",").Append(string.Join(",",p.Actor.At.Key,p.To.Key,e.At.Key,e.Hp,
                    e.Leader && objective==null?1:0,Floor(p.Damage*100),Floor(p.Kill*1000),Floor(p.Isolated*100)));
                if(b.Campaign && p.Odds!=null) prior.Append(",").Append(p.Odds);
            }
            prior.Append(';');
        }
        if(list.Count<2 || b.Baseline || b.Used>=b.Limit-280 || list.Any(p=>p.Actor==null)) return prior.ToString();
        double own=b.Ours.Sum(u=>u.Worth)+b.Gold+4*b.Count;
        double enemy=b.Enemies.Sum(u=>u.Worth)+reserve+4*b.Villages.Count(h=>h.Owner==-1);
        int left=b.Last>0?Math.Max(1,b.Last-b.Turn+1):5;
        var extra=new StringBuilder("#"+Row(Floor(100*(own-enemy)/Math.Max(1,own+enemy)),left));
        int length=prior.Length+32;
        int i=0;
        foreach(var p in list) {
            var h=p.To;
            var a=p.Actor;
            var e=p.Target;
            int income=h.Village?(h.Owner==0?1:h.Owner==-1?2:0):0;
            int progress=0;
            if(courier!=null) {
                var goal=a==courier?objective:courier.At;
                progress=(Dist(a.At,goal)-Dist(h,goal))*(a==courier?3:1);
            }
            string row=Row(++i,a.Hp,a.Max,a.Cost,e==null?0:e.Max,e==null?0:e.Cost,Tenths(Risk(a,a.At)),
                Tenths(e!=null?p.Other:Risk(a,h)),Tenths(e!=null?p.Full:Risk(a,h)),income,progress,
                a.Critical?1:0,b.Campaign?null:p.Odds,p.LossOdds);
            if((length+=row.Length)>122880) return prior.ToString();
            extra.Append(row);
        }
        string result=prior.Append(extra).ToString();
        return Search?TurnInput(list,result):result;
    }

    static void Replies(Piece a,Cell h,StringBuilder rows) {
        foreach(var e in h.Threats) {
            var cells=h.Near.Where(n=>e.Entries.Contains(n) && (n.Unit==null || n.Unit==e || n.Unit==a)).Select(n=>n.Key).ToArray();
            if(cells.Length==0) continue;
            int best=0,hit=0,hits=0,damage=0;
            foreach(var w in e.Weapons) {
                int chance=w.Magical?70:100-a.Def(h);
                int n=Math.Max(1,Math.Min(64,w.Count));
                int d=Math.Max(1,Floor(w.Power*a.Resist(w)/n+.5));
                if(d*n*chance>best) { best=d*n*chance; hit=chance; hits=n; damage=d; }
            }
            if(damage>0) rows.Append(Row(2,a.At.Key,h.Key,e.At.Key,string.Join("|",cells),damage,hits,hit));
        }
    }
    string TurnInput(List<Order> orders,string prior) {
        var rows=new StringBuilder();
        var covered=new HashSet<long>();
        bool dangerous=false;
        Action<Piece,Cell> describe=(a,h)=>{
            if(!covered.Add(((long)a.At.Key<<32)+h.Key)) return;
            Replies(a,h,rows);
            if(a.Critical && (h.Threat || Tenths(h.Haze)>25)) dangerous=true;
        };
        foreach(var a in b.Ours) {
            rows.Append(Row(3,a.At.Key,a.Hp,a.Max,a.Cost,a.Critical?1:0,Tenths(a.At.Haze)));
            describe(a,a.At);
        }
        int attacks=0,i=0;
        foreach(var p in orders) {
            if(prior.Length+96+rows.Length>122880 || b.Used>b.Limit-310) return prior;
            if(p.Target!=null) attacks++;
            rows.Append(Row(1,++i,p.Actor.At.Key,p.To.Key,p.Target==null?0:p.Target.At.Key,
                Floor(Math.Min(60,p.Rating)*100),Tenths(p.To.Haze)));
            describe(p.Actor,p.To);
        }
        int length=prior.Length+96+rows.Length;
        if(length>122880) return prior;
        string forecast=Forecast(122800-length);
        int available=b.Limit-b.Used-290;
        int budget=attacks==0?45:Math.Min(460,90+attacks*6+orders.Count*2);
        if(Unseen>0) budget=Math.Max(budget,220);
        if(dangerous) budget=680;
        if(b.Limit>=5000 && (attacks>0 || dangerous)) budget=Math.Min(b.Limit==10000?6500:3000,budget*4);
        budget=Math.Min(available,budget);
        if(budget<12) return prior;
        return prior+"@"+Row(budget,b.Count-b.Theirs,b.NextTod,b.Turn,Unseen,b.Campaign?1:0)+rows+
            (forecast==null?"":"~"+forecast);
    }
    static string Weapon(Piece u,bool ranged) {
        var arms=u.Weapons.Where(w=>w.Ranged==ranged);
        var best=arms.OrderByDescending(w=>w.Damage*w.Count).FirstOrDefault();
        if(best==null || best.Damage*best.Count<=0) return "0,0,0";
        int accuracy=arms.Max(w=>w.Accuracy);
        return string.Join(",",best.Damage,best.Count,(best.Kind<6?best.Kind*100:0)+accuracy);
    }
    static string Profile(Piece u,int side,int at,int[] types) {
        int status=(u.Leader?1:0)+(u.Protected?2:0)+(u.Poison?4:0)+(u.Slow?8:0)+
            (u.Heals?16:0)+(u.Skirmish?32:0)+(u.Regen?64:0)+(u.AfterWrap?Battlefield.AfterWrap:0);
        return string.Join(",",at,side,u.Hp,u.Max,u.Cost,u.Level,u.Speed,u.Align,status,u.Need,
            Weapon(u,false),Weapon(u,true),string.Join("|",u.Res.Take(6)),
            string.Join("|",types.Select(t=>u.Move[t])),string.Join("|",types.Select(t=>u.Defense[t])));
    }
    string Forecast(int space) {
        if(space<300 || b.Ours.Count+b.Enemies.Count>96 || b.Width*b.Height>16000) return null;
        int left=b.Last>0?Math.Max(1,b.Last-b.Turn+1):12;
        int projected=Math.Min(22,Math.Max(0,2+b.Theirs*2-b.Enemies.Count));
        var rows=new StringBuilder(Row(b.Width,b.Height,b.Side==1 || b.SplitRound?1:-1,b.Gold,projected,b.BaseIncome,
            b.VillageGold,left,string.Join("|",b.Cycle),b.Sequence,b.Support));
        var types=b.Tiles.Select(h=>h.Terrain).Distinct().ToArray();
        var layout=new int[b.Width*b.Height];
        foreach(var h in b.Tiles) layout[(h.Key/1000-1)*b.Height+h.Key%1000-1]=1+Array.IndexOf(types,h.Terrain);
        rows.Append(Row(1,string.Join("|",layout)));
        foreach(var h in b.Tiles) if(h.Castle) rows.Append(Row(2,h.Key,h.Keep?3:2,0));
        if(courier!=null) rows.Append(Row(5,courier.At.Key,objective.Key,b.Last>0?1:0));
        foreach(var h in b.Villages) rows.Append(Row(2,h.Key,1,h.Owner==2?0:h.Owner));
        foreach(var u in b.Units) {
            if(b.Used>b.Limit-320) return null;
            rows.Append(Row(3,Profile(u,u.Statue || u.Side==2?0:u.Side,u.At.Key,types)));
        }
        foreach(var track in contacts) {
            if(types.Any(t=>t>=track.Unit.Move.Length)) return null;
            var tickets=track.Points.Select(p=>p.Key*1000+Floor(128*p.Value+.5)).OrderBy(k=>k);
            rows.Append(Row(4,Profile(track.Unit,-1,0,types),b.Turn-track.Last,string.Join("|",tickets)));
        }
        return rows.Length<=space?rows.ToString():null;
    }
}
