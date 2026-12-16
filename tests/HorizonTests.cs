using System;

static class HorizonTests
{
    static void Check(bool ok,string label) {
        if(!ok) { Console.Error.WriteLine("FAIL "+label); Environment.Exit(1); }
        Console.WriteLine("PASS "+label);
    }

    // Known one-terrain 7 by 4 map. A keep, a free castle and two villages.
    static string Fixture() {
        return "7,4,1,12,0,2,2,6,0|25|0|-25|0|-25;"+
            "1,1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1|1;"+
            "2,1002,3,0;2,2002,2,0;2,3002,1,1;2,6002,1,-1;"+
            "3,1002,1,30,36,20,2,4,1,3,0,6,3,0,0,0,0,0,1,40;"+
            "3,3002,1,8,26,12,1,4,0,0,0,6,2,0,0,0,0,0,1,40;"+
            "3,6002,-1,9,28,14,1,3,-1,0,0,6,2,0,0,0,0,0,1,40;";
    }

    public static int Main() {
        var shortlist=Planner.Finalists(new double[]{3,12,2,12,17},3);
        Check(string.Join(",",shortlist)=="4,1,3","deepening keeps the best completed lines with stable ties");
        var map=new Battlefield(Fixture());
        var root=map.Start;
        double verdict;
        var escape=new Battlefield(Fixture()+"5,1002,7002,1;");
        var mission=escape.Start.Copy();
        mission.Units[2].Flags|=Battlefield.Leader;
        mission.Units[2].Hp=0;
        Check(!escape.Terminal(mission,out verdict),"eliminating all leaders does not end an escape");
        escape.Move(mission,1,7002);
        Check(!escape.Terminal(mission,out verdict),"an escort cannot finish for the courier");
        escape.Move(mission,1,3002);
        escape.Move(mission,0,7002);
        Check(escape.Terminal(mission,out verdict) && verdict==500,"the designated courier wins on arrival");
        mission.Units[0].Hp=0;
        Check(escape.Terminal(mission,out verdict) && verdict<0,"a dead courier cannot win");
        Check(map.Hash(root,true)!=escape.Hash(escape.Start,true),"mission and duel history cannot collide");
        var late=escape.Start.Copy();
        late.TurnsUsed=6;
        Check(escape.Terminal(late,out verdict) && verdict==-500,"missing the deadline loses");
        escape.Move(late,0,7002);
        Check(escape.Terminal(late,out verdict) && verdict==500,"arrival on the final move still wins");
        var rough=new Battlefield((Fixture()+"5,1002,7002,1;").Replace(",1,40;",",2,40;"));
        Check(rough.Travel(1002)==12 && rough.Travel(7002)==0,"courier ETA charges actual terrain");
        var free=new Battlefield(Fixture()+"5,1002,7002,0;");
        late=free.Start.Copy(); late.TurnsUsed=22;
        Check(!free.Terminal(late,out verdict),"unlimited scenarios have no synthetic deadline");
        var sprint=new Battlefield(Fixture()+"5,1002,4002,1;");
        var lastTurn=sprint.Start.Copy();
        lastTurn.TurnsUsed=sprint.Remaining-1;
        lastTurn.Units[1].At=7002;
        lastTurn.Units[2].At=7004;
        sprint.AssignZones(lastTurn);
        sprint.Play(lastTurn,1,0,0,1,false);
        Check(lastTurn.TurnsUsed==sprint.Remaining && lastTurn.Units[0].At==4002 &&
            sprint.Terminal(lastTurn,out verdict) && verdict==500,
            "a simulated leader leaves its keep to reach the exit on the last turn");
        var b=root.Copy();
        map.Begin(b,-1);
        Check(b.Units[2].Hp==17 && b.Units[1].Hp==8,"enemy turn heals only its own village occupant");
        Check(b.Gold[1]==4 && b.Phase==0,"income and side order before the round flips");
        map.Begin(b,1);
        Check(b.Phase==1 && map.Bonus(b,b.Units[0])==25 && map.Bonus(b,b.Units[2])==-25,"advance day/night once per round");
        Check(b.Gold[0]==16 && b.Units[1].Hp==16,"village support and upkeep");
        Check(map.Recruit(b,1)==1 && b.Count==4 && b.Gold[0]==4 && b.Units[3].At==2002,"recruit on connected castle and pay once");
        Check(root.Count==3 && root.Units[1].Hp==8 && root.Gold[0]==12,"branches leave their parent unchanged");
        map.Move(b,1,6001);
        map.Move(b,2,5002);
        map.Move(b,1,6002);
        Check(b.Owner[1]==1 && root.Owner[1]==-1,"capture affects only this branch");
        var poisoned=root.Copy();
        poisoned.Units[1].Flags|=Battlefield.Poison;
        poisoned.Units[0].Flags|=Battlefield.Poison;
        poisoned.Units[0].Hp=6;
        map.Begin(poisoned,1);
        Check(poisoned.Units[1].Hp==8 && (poisoned.Units[1].Flags&Battlefield.Poison)==0,
            "village cures poison before granting healing");
        Check(poisoned.Units[0].Hp==1,"poison cannot kill a wounded unit");
        var second=new Battlefield(Fixture().Replace("7,4,1,12","7,4,-1,12"));
        var night=second.Start.Copy();
        second.Begin(night,-1);
        Check(night.Phase==1 && second.Bonus(night,night.Units[2])==-25,
            "when playing second the enemy reply already uses the next time of day");
        // The middle seat fights the third player at dawn and the first by day.
        // Two isolated pairs guarantee both attacks and both counterattacks.
        var split=new Battlefield("4,1,1,0,0,2,2,6,0|25|25|0|-25|-25;1,1|1|1|1;"+
            "3,1001,-1,80,80,12,1,0,1,0,0,12,1,0,0,0,0,0,1,0;"+
            "3,2001,1,80,80,12,1,0,-1,0,0,8,1,0,0,0,0,0,1,0;"+
            "3,3001,1,80,80,12,1,0,-1,0,0,8,1,0,0,0,0,0,1,0;"+
            "3,4001,-1,80,80,12,1,0,1,256,0,16,1,0,0,0,0,0,1,0;");
        var multi=split.Start.Copy();
        split.AssignZones(multi);
        split.Begin(multi,-1);
        split.Play(multi,-1,0,0,2,false);
        Check(multi.Units[1].Hp==68 && multi.Units[0].Hp==72 &&
            multi.Units[2].Hp==60 && multi.Units[3].Hp==74,
            "mixed enemy turns use the attacker's light for both strikes");
        split.Begin(multi,1);
        Check(multi.Phase==1,"next own move advances exactly once across a split reply");
        var blocked=new Battlefield(Fixture().Replace("2,2002,2,0","2,7004,2,0"));
        Check(blocked.Recruit(blocked.Start.Copy(),1)==0,"a detached castle is unavailable for recruiting");
        var fight=map.Start.Copy();
        var wing=fight.Units[2]; wing.At=7004;
        fight.Units[fight.Count++]=wing;
        map.AssignZones(fight);
        map.Begin(fight,-1);
        var actions=map.Play(fight,-1,0,0,2,false);
        Check(actions==2 && fight.Units[2].At!=fight.Units[3].At,"both enemies take legal distinct turns");
        var zones=new Battlefield(Fixture().Replace(",4,1,3,",",1,1,3,").Replace(",4,0,0,",",1,0,0,").Replace(",3,-1,0,",",1,-1,0,"));
        var far=zones.Start.Copy(); far.Units[1].At=1001; far.Units[2].At=7004;
        Check(zones.AssignZones(far)==2,"independent fronts are separate components");
        var message="1800;1200;#0,6;1,8,26,12,0,0,0,0,0,0,0,0,,;2,8,26,12,0,0,0,0,0,0,0,0,,;"+
            "@450,0,0,4,0,0;1,1,3002,4002,0,0,0;1,2,3002,2003,0,0,0;~"+Fixture();
        // JIT compilation can consume the quiet position's 18 ms lookahead.
        // Exercise the cold path on another turn so its plan cannot be reused.
        int cold=Planner.Choose(message.Replace("@450,0,0,4,", "@450,0,0,3,"));
        Check(cold==1 || cold==2,"cold search returns a supplied legal order");
        int pick=Planner.Choose(message);
        Console.WriteLine(Planner.LastSearch);
        Check((pick==1 || pick==2) && Planner.LastSearch!=null &&
            System.Text.RegularExpressions.Regex.IsMatch(Planner.LastSearch,@"\bplies=[2-9]\b"),
            "planner evaluates a complete opponent turn");
        Check(Math.Abs(Planner.CriticalTail(new double[]{.94,.04,.02},.05)-.55)<1e-8,
            "worst five percent includes only the required fraction of the cutoff bin");
        var edge=map.Start.Copy();
        Check(map.Unstable(edge,-1),"nearby wounded target extends a volatile leaf");
        edge.Units[2].Hp=0;
        Check(!map.Unstable(edge,-1),"peaceful leaf terminates immediately");
        var belief=new Battlefield(Fixture()+"4,0,-1,9,28,14,1,3,-1,0,0,6,2,0,0,0,0,0,1,40,1,6002064|7004064;");
        var scout=message+"4,0,-1,9,28,14,1,3,-1,0,0,6,2,0,0,0,0,0,1,40,1,6002064|7004064;";
        int observed=Planner.Choose(scout);
        Check((observed==1 || observed==2) && Planner.LastSearch.Contains("ismcts=") &&
            !Planner.LastSearch.Contains("ismcts=0 "),"fog sampling can only return a supplied legal order");
        var example=belief.Draw(89);
        Check(example.Count==4 && example.Units[3].At==7004 && belief.Start.Count==3,
            "determinization respects occupied cells and leaves the public board unchanged");
        Check(belief.Observation(example,1)==belief.Observation(belief.Start,1),
            "unrevealed coordinates do not split our information set");
        Check(belief.Observation(example,-1)!=belief.Observation(belief.Start,-1),
            "opponent knows its own troops");
        example.Units[1].At=6004;
        Check(belief.Reveal(example)>0 && belief.Reveal(example)==0,"a scout earns information once");
        var same=map.Start.Copy();
        Check(map.Hash(same)==map.Hash(map.Start),"equivalent states share one transposition key");
        same.Units[1].Hp--;
        Check(map.Hash(same)!=map.Hash(map.Start),"a changed health total invalidates a cached evaluation");
        same=map.Start.Copy(); same.Gold[1]++;
        Check(map.Hash(same)!=map.Hash(map.Start),"treasury differences cannot reuse a score");
        same=map.Start.Copy(); same.Phase++;
        Check(map.Hash(same)!=map.Hash(map.Start),"day/night and time horizon affect cache keys");
        Check(message.Contains("~") && Planner.LastSearch.Contains("hits="),"turn search reports transposition statistics");
        var terminal=root.Copy();
        terminal.Units[0].Hp=0;
        terminal.Units[2].Flags|=Battlefield.Leader;
        terminal.Units[2].Hp=0;

        Check(map.Terminal(terminal,out verdict) && verdict<0,"losing a protected character overrides a simultaneous kill");
        return 0;
    }
}
