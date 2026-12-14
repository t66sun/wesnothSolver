using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

internal sealed partial class LiveSession
{
    readonly Dictionary<string,int> terrain=new Dictionary<string,int>();
    int stockSerial,zoomSteps;
    string stockSlot;
    StockRules stockRules;
    readonly HashSet<int> spent=new HashSet<int>();
    readonly HashSet<int> skip=new HashSet<int>();

    bool Cancelled() { return stopping; }
    void CheckInput()
    {
        if(stopping) throw new OperationCanceledException();
        if(!target.StockFocused || !target.StockPointerInside()) throw new InvalidOperationException("focus");
    }

    // A new random basename for every ordinary :w command. Never open an
    // existing player save for writing or delete autosaves by pattern.
    string SavePosition()
    {
        CheckInput();
        string id=token+(++stockSerial).ToString("x");
        string path=Path.Combine(target.Root,"saves",id);
        string[] choices={path+".gz",path,path+".bz2"};
        if(choices.Any(File.Exists)) throw new IOException("Save name collision");
        target.StockSave(id,Cancelled);
        var clock=Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds<2500) {
            foreach(var candidate in choices) if(File.Exists(candidate)) {
                try {
                    using(var f=File.Open(candidate,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                        if(f.Length<40) continue;
                        if(f.Length>32000000) throw new InvalidOperationException("stock_save");
                    }
                    stockSlot=candidate;
                    if(candidate.EndsWith(".bz2")) throw new InvalidOperationException("stock_save");
                    return candidate;
                } catch(IOException) { }
            }
            Thread.Sleep(18);
        }
        throw new InvalidOperationException("stock_save");
    }

    void ReleaseSnapshot()
    {
        if(stockSlot==null) return;
        for(int i=0;i<4;i++) {
            try { File.Delete(stockSlot); stockSlot=null; return; }
            catch(IOException) { Thread.Sleep(25); }
        }
        throw new InvalidOperationException("stock_save");
    }

    StockBoard ReadBoard(bool first)
    {
        try {
            string file=SavePosition();
            if(first) {
                var size=StockBoard.Load(file,(p,c)=>false);
                while(true) {
                    CheckInput();
                    using(var f=target.Capture()) {
                        if(!f.Hud || !f.Active || f.Modal) throw new InvalidOperationException("stock_dialog");
                        if(f.W-182<size.Width*12+24 || f.H-27<size.Height*16+32)
                            throw new InvalidOperationException("stock_size");
                        if(f.Locate() && f.Width==size.Width && f.Height==size.Height) break;
                    }
                    if(zoomSteps>=8) throw new InvalidOperationException("stock_layout");
                    target.StockKey(189,12);
                    zoomSteps++;
                    Thread.Sleep(112);
                }
            }
            for(int retry=0;retry<5;retry++) {
                CheckInput();
                using(var f=target.Capture()) {
                    if(f.Modal) throw new InvalidOperationException("stock_dialog");
                    if(f.Active && f.Locate()) {
                        var b=StockBoard.Load(file,f.Marker);
                        if(f.Match(b)) { stockRules.Resolve(b); return b; }
                    }
                }
                Thread.Sleep(100);
            }
            throw new InvalidOperationException("stock_layout");
        } finally { ReleaseSnapshot(); }
    }

    bool CheckDialog(bool row,int castle=0)
    {
        bool recruit=castle!=0;
        for(int n=0;n<14;n++) {
            CheckInput();
            Thread.Sleep(n==0?95:55);
            using(var f=target.Capture()) {
                if(f.Dialog(recruit,row)) {
                    // The hover can change between checking the map and
                    // opening Ctrl+R. The sidebar remains visible behind
                    // the dialog. Cancel only a known recruit prompt.
                    if(!recruit || f.PositionIs(castle)) return true;
                    CheckInput();
                    target.StockKey(27,1);
                    return false;
                }
                if(!recruit && n==13 && f.Active && f.Locate()) return false;
            }
        }
        throw new InvalidOperationException("stock_dialog");
    }
    // Let animations and the end of the opponent's turn pass without issuing
    // commands. Confirm only the highlighted default in a stable unit
    // advancement dialog, never a story, defeat or other unknown prompt.
    void WaitForMap(StockBoard before,StockCommand order)
    {
        bool turn=order.Name=="end";
        bool move=order.Actor!=null && order.Actor.Pos!=order.To;
        int modal=0,advanceFrames=0;
        bool acknowledged=false;
        var clock=Stopwatch.StartNew();
        while(!stopping) {
            if(!target.Alive()) throw new InvalidOperationException("closed");
            if(target.StockFocused) {
                using(var f=target.Capture()) {
                    if(f.Active && f.Locate()) {
                        // During a long animation the mover is temporarily
                        // missing even from a freshly written save. Wait for
                        // its actual arrival or an interrupted movement.
                        if(!move || f.Marker(order.To,before.Color) || clock.ElapsedMilliseconds>=3200)
                            return;
                    }
                    if(!acknowledged && (turn || order.Name=="attack") && f.Advancement()) {
                        modal=0;
                        if(++advanceFrames>=2) {
                            CheckInput();
                            target.StockKey(13,28);
                            acknowledged=true;
                        }
                    } else {
                        advanceFrames=0;
                        if(!f.Modal) acknowledged=false;
                        modal=f.Modal?modal+1:0;
                    }
                    if(modal>=5) throw new InvalidOperationException("stock_dialog");
                }
            } else if(!turn) throw new InvalidOperationException("focus");
            if(!turn && clock.Elapsed.TotalSeconds>20) throw new InvalidOperationException("stock_dialog");
            Thread.Sleep(turn?350:115);
        }
        throw new OperationCanceledException();
    }

    // Wesnoth acts on the last highlighted hex. Mouse motion can be
    // coalesced while the renderer scrolls, so wait for the game's position
    // field before sending any irreversible input to the board.
    void PointAt(StockSight map,int pos)
    {
        var p=map.Center(pos);
        for(int n=0;n<6;n++) {
            CheckInput();
            // After combat the last hex can stay cached even when its
            // sidebar has been cleared. Moving within that hex won't
            // refresh it. Leave the board without clicking, then return.
            if(n>0) {
                target.StockHover(map.MarginPoint);
                CheckInput();
            }
            target.StockHover(p);
            using(var f=target.Capture()) {
                if(!f.Active || f.Modal) throw new InvalidOperationException("stock_dialog");
                if(!f.Locate() || f.Scale!=map.Scale || f.Left!=map.Left || f.Top!=map.Top)
                    throw new InvalidOperationException("stock_layout");
                if(f.PositionIs(pos)) return;
            }
        }
        throw new InvalidOperationException("stock_selection");
    }
    // Hover alone paints a reach overlay. Off the board the sidebar
    // instead reports the selected unit, or an empty position if none.
    void ClearSelection(StockSight map)
    {
        CheckInput();
        target.StockHover(map.MarginPoint);
        for(int i=0;i<5;i++) {
            CheckInput();
            using(var f=target.Capture()) {
                if(!f.Active || !f.Locate()) throw new InvalidOperationException("stock_layout");
                if(f.PositionIs(0)) return;
                if(i==0) target.StockPress(map.MarginPoint,Cancelled,true);
            }
            Thread.Sleep(70);
        }
        throw new InvalidOperationException("stock_selection");
    }
    bool ConfirmSelection(StockSight map,StockBoard board,StockCommand order,bool attack)
    {
        Thread.Sleep(65);
        CheckInput();
        target.StockHover(map.MarginPoint);
        for(int i=0;i<4;i++) {
            if(i>0) Thread.Sleep(65);
            CheckInput();
            using(var selected=target.Capture()) {
                if(selected.Modal) throw new InvalidOperationException("stock_dialog");
                if(!selected.Match(board)) continue;
                if(selected.Scale!=map.Scale || selected.Left!=map.Left || selected.Top!=map.Top)
                    throw new InvalidOperationException("stock_layout");
                if(!selected.PositionIs(order.Actor.Pos)) continue;
                return attack || !selected.Selected || map.Selected || !selected.Darker(map,order.To);
            }
        }
        return false;
    }
    bool resetSelection=true;
    bool Execute(StockBoard board,StockCommand order)
    {
        CheckInput();
        using(var map=target.Capture()) {
            if(!map.Match(board)) throw new InvalidOperationException("stock_layout");
            if(resetSelection) { ClearSelection(map); resetSelection=false; }
            switch(order.Name) {
            case "end":
                if(!board.CanEnd) throw new InvalidOperationException("stock_dialog");
                target.StockKey(32,57,true);
                Set("waiting");
                Thread.Sleep(520);
                return true;
            case "recruit":
                // Ctrl+R uses the last hex recognized by the game. An
                // invalid location lets the game pick another castle.
                StockBoard.Cell castle;
                if(!board.Map.TryGetValue(order.To,out castle) || !castle.Castle ||
                    board.Units.ContainsKey(order.To)) return false;
                for(int attempt=0;;attempt++) {
                    PointAt(map,order.To);
                    CheckInput();
                    target.StockKey(82,19,true);
                    if(CheckDialog(false,order.To)) {
                        CheckInput();
                        target.StockText(order.Recruit);
                        Thread.Sleep(80);
                        if(CheckDialog(true,order.To)) {
                            CheckInput();
                            target.StockKey(13,28);
                            break;
                        }
                    }
                    WaitForMap(board,order);
                    if(attempt>=1) return false;
                }
                break;
            default:
                if(!map.Marker(order.Actor.Pos,board.Color)) throw new InvalidOperationException("stock_layout");
                bool attack=order.To==order.Actor.Pos && order.Target!=null;
                for(int attempt=0;;attempt++) {
                    PointAt(map,order.Actor.Pos);
                    target.StockPress(map.Center(order.Actor.Pos),Cancelled,false);
                    if(ConfirmSelection(map,board,order,attack)) break;
                    ClearSelection(map);
                    if(attempt>=1) return false;
                }
                int destination=attack?order.Target.Pos:order.To;
                PointAt(map,destination);
                CheckInput();
                target.StockPress(map.Center(destination),Cancelled,false);
                if(attack) {
                    if(!CheckDialog(true)) break;
                    CheckInput();
                    if(order.Actor.Kind.Weapons.Count>1) SelectWeapon(order);
                    target.StockKey(13,28);
                }
                break;
            }
        }
        Thread.Sleep(230);
        return true;
    }

    void SelectWeapon(StockCommand order)
    {
        bool clicked=false;
        for(int i=0;i<8;i++) {
            CheckInput();
            using(var frame=target.Capture()) {
                System.Drawing.Point location;
                int selected=frame.WeaponRow(order.Actor.Kind.Weapons.Count,order.Weapon,out location);
                if(selected==order.Weapon) return;
                if(selected>0 && !clicked) {
                    target.StockClick(location,Cancelled);
                    clicked=true;
                }
            }
            Thread.Sleep(70);
        }
        throw new InvalidOperationException("stock_dialog");
    }

    static bool Changed(StockBoard b,StockBoard next,StockCommand a)
    {
        StockBoard.Unit u;
        if(a.Name=="recruit") return !b.Units.ContainsKey(a.To) &&
            next.Ours.Count>b.Ours.Count && next.Gold<b.Gold &&
            next.Units.TryGetValue(a.To,out u) && u.Side==b.Side && u.Type==a.RecruitType;
        if(a.To!=a.Actor.Pos) {
            if(b.Ours.Any(v=>v!=a.Actor && !next.Units.ContainsKey(v.Pos)))
                throw new InvalidOperationException("stock_selection");
            if(next.Units.ContainsKey(a.Actor.Pos)) return false;
            var moved=next.Ours.Where(v=>v.Type==a.Actor.Type && v.Id==a.Actor.Id && !b.Units.ContainsKey(v.Pos)).ToArray();
            if(moved.Length!=1) return false;
            a.To=moved[0].Pos;
            return true;
        }
        return !next.Units.TryGetValue(a.Actor.Pos,out u) || u.Attacks<a.Actor.Attacks ||
               !next.Units.ContainsKey(a.Target.Pos);
    }

    void ReportBoard(StockBoard b)
    {
        lock(state) {
            state.Side=b.Side; state.Turn=b.Turn; state.Gold=b.Gold; state.Units=b.Ours.Count;
            state.Width=b.Width; state.Height=b.Height; state.Villages=b.Villages;
            state.Faction=b.Faction; state.Scenario=b.Scenario; state.MapName=b.Name;
            state.Enemies=b.Enemy.Count; state.Campaign=b.Campaign; state.Phase="playing";
        }
    }
    void PlayStock()
    {
        var watch=Stopwatch.StartNew();
        try {
            string game=target.StockPath();
            if(!target.Focus()) throw new InvalidOperationException("focus");
            using(var image=target.Capture()) {
                if(!image.Hud) throw new InvalidOperationException("stock_layout");
                if(image.Modal || !image.Active) throw new InvalidOperationException("stock_dialog");
            }
            target.BeginStockInput();
            stockRules=new StockRules(game,target.StockLanguage());
            var b=ReadBoard(true);
            int setupMs=(int)watch.ElapsedMilliseconds;
            ReportBoard(b);
            int turn=0,calls=0,errors=0;
            bool hire=true;
            StockCommand pending=null;
            while(!stopping) {
                if(turn!=b.Turn) {
                    spent.Clear(); skip.Clear(); turn=b.Turn; calls=0; hire=true; pending=null;
                }
                if(++calls>150) throw new InvalidOperationException("blocked");
                int limit=calls==1?(b.Turn==1 && state.Steps==0?10000:5000):1000;
                foreach(int key in skip) {
                    StockBoard.Unit u;
                    if(b.Units.TryGetValue(key,out u)) u.Moves=u.Attacks=0;
                }
                var order=pending;
                pending=null;
                if(order==null) {
                    var adapter=new StockAdapter(b,stockRules,spent,hire,reserveFinish,limit,(int)watch.ElapsedMilliseconds,terrain,setupMs);
                    setupMs=0;
                    order=adapter.ReadOrder(engine);
                }
                int planned=order.To;
                int ms=(int)watch.ElapsedMilliseconds;
                if(ms>limit || order.Stop=="late") {
                    lock(state) state.Timeouts++;
                    if(state.Timeouts>=10 || ms>limit*10) { Set("late"); return; }
                    watch.Restart(); calls--; continue;
                }
                if(order.Stop!=null) {
                    if(order.Stop=="objective") {
                        for(int i=0;i<30 && !stopping && target.Alive();i++) Thread.Sleep(100);
                    }
                    Set(order.Stop,"STOP "+order.Stop+(order.To==0?"":" "+StockBoard.X(order.To)+","+StockBoard.Y(order.To)));
                    return;
                }
                lock(state) {
                    state.Steps++; state.Millis=ms; state.Limit=limit;
                    state.Last=order.Name=="attack" && order.To!=order.Actor.Pos?"move":order.Name;
                    state.Details=order.Actor==null?(order.Recruit==null?null:order.Recruit+" @ "+order.To):
                        order.Actor.Type+" "+order.Actor.Pos+" > "+order.To+
                        (order.Target==null?"":" vs "+order.Target.Pos+" w"+order.Weapon);
                }
                if(!Execute(b,order)) {
                    if(order.Name=="recruit") hire=false;
                    else skip.Add(order.Actor.Pos);
                    watch.Restart();
                    continue;
                }
                StockBoard next=null;
                for(int retries=0;!stopping;retries++) {
                    bool end=order.Name=="end";
                    WaitForMap(b,order);
                    watch.Restart();
                    try { next=ReadBoard(false); }
                    catch(InvalidOperationException e) {
                        if(!end || retries>=2 || (e.Message!="human" && e.Message!="stock_layout")) throw;
                        // The new turn and the minimap can settle on different
                        // frames. Wait for the HUD and read a fresh snapshot.
                        // Never resend the end-turn shortcut or a board order.
                        Thread.Sleep(850);
                        continue;
                    }
                    if(next.Side!=b.Side || next.Scenario!=b.Scenario || next.Turn<b.Turn ||
                        next.Width!=b.Width || next.Height!=b.Height) { Set("changed"); return; }
                    if(end && next.Turn==b.Turn) {
                        if(retries>=2) throw new InvalidOperationException("stock_dialog");
                        Thread.Sleep(540); continue;
                    }
                    if(!end && next.Turn!=b.Turn) { Set("changed"); return; }
                    if(end || Changed(b,next,order)) {
                        if(!end && order.Actor!=null) {
                            resetSelection=order.To!=planned;
                            spent.Add(order.To);
                            pending=order.FollowThrough(next,planned);
                        }
                        errors=0;
                        lock(state) state.Completed++;
                    } else {
                        if(retries==0) { Thread.Sleep(420); continue; }
                        resetSelection=true;
                        if(++errors>=2) throw new InvalidOperationException("stock_selection");
                        if(order.Name=="recruit") hire=false;
                        else skip.Add(order.Actor.Pos);
                    }
                    break;
                }
                if(stopping) return;
                b=next;
                ReportBoard(b);
            }
        } catch(OperationCanceledException) {
            Set("released");
        } catch(InvalidOperationException e) {
            Set(e.Message=="focus" || e.Message=="closed" || e.Message=="human" ||
                e.Message=="prompt" || e.Message=="blocked" || e.Message=="leader_gone" ||
                e.Message.StartsWith("stock_")?e.Message:"failure",e.Message);
        } catch(InvalidDataException) {
            Set("stock_save");
        } finally {
            target.EndStockInput();
            if(zoomSteps>0 && target.CanRestoreStockZoom()) {
                try {
                    using(var f=target.Capture()) if(f.Hud && !f.Modal && f.Locate())
                        for(int n=0;n<zoomSteps;n++) { target.StockKey(187,13); Thread.Sleep(55); }
                } catch(InvalidOperationException) { }
            }
        }
    }
}
