using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

// Compiled only by replay-tune.ps1. Fit the cheap beam ranking to deeper
// simulated returns. Every member of one CMA generation shares its deals.
static partial class Planner
{
    sealed partial class Turn
    {
        sealed class Example
        {
            public Turn Solver;
            public Order[][] Paths;
            public double[][] Features;

            public double[] Outcomes(int index)
            {
                var board=Solver.map;
                var deal=board.Draw(unchecked((uint)(index*2654435761L)));
                board.AssignZones(deal);
                var y=new double[Paths.Length];
                double initial=board.Evaluate(deal,CampaignWeights);
                for(int j=0;j<Paths.Length;j++) {
                    var child=Solver.Execute(deal,Paths[j],index%43,43);
                    double scout=board.Reveal(child);
                    for(int k=0;k<3;k++) {
                        int side=k%2==0?-1:1;
                        double end;
                        if(board.Terminal(child,out end) || (side==board.First && child.Phase+1>=board.Remaining)) break;
                        board.Begin(child,side);
                        board.Play(child,side,(index+k)%3,(index+11*k)%43,43,false);
                        board.Reveal(child);
                    }
                    y[j]=Math.Min(100,Math.Max(-100,scout+board.Evaluate(child,CampaignWeights)-initial));
                }
                return y;
            }

            public double Utility(double[] w,double[] y)
            {
                // A smooth choice distribution is less brittle at near ties.
                double high=double.NegativeInfinity;
                var scores=new double[Paths.Length];
                for(int j=0;j<scores.Length;j++) {
                    var f=Features[j];
                    double score=f[0];
                    for(int i=0;i<6;i++) score+=(w[i]-DuelWeights[i])*f[i+1];
                    scores[j]=score;
                    high=Math.Max(high,score);
                }
                double norm=0,weighted=0;
                for(int i=0;i<scores.Length;i++) {
                    double p=Math.Exp((scores[i]-high)/2.8);
                    weighted+=y[i]*p; norm+=p;
                }
                return weighted/norm;
            }
        }

        static Example ReadFrame(string line) {
            int split=line.IndexOf('#'),end=line.IndexOf('@');
            if(split<0 || end<0 || !line.Contains("~")) return null;
            string raw=line.Substring(6,split-6),context=line.Substring(split+1,end-split-1),body=line.Substring(end+1);
            // A stopped clock makes offline feature extraction reproducible.
            var model=new Turn(body,context,raw,new Stopwatch(),DuelWeights);
            if(model.moves.Count<2 || model.map==null) return null;
            var plans=model.BeamTurn(0);
            plans.Sort((a,b)=>b.Score.CompareTo(a.Score));
            if(plans.Count==0) return null;
            var choices=model.Alternatives(plans,plans[0],6);
            if(choices.Count<2) return null;
            var paths=choices.ConvertAll(p=>Sequence(p)).ToArray();
            var features=new double[choices.Count][];
            for(int j=0;j<choices.Count;j++) {
                features[j]=new double[7];
                features[j][0]=choices[j].Score;
            }
            // Local sensitivities include changes in the worst target.
            for(int i=0;i<6;i++) {
                var w=(double[])DuelWeights.Clone();
                w[i]+=.08;
                var probe=new Turn(body,context,raw,new Stopwatch(),w);
                for(int j=0;j<choices.Count;j++) {
                    var pos=new Position();
                    foreach(var move in paths[j]) pos=probe.Apply(pos,move);
                    features[j][i+1]=(probe.Evaluate(pos).Score-choices[j].Score)/.08;
                }
            }
            return new Example{Solver=model,Paths=paths,Features=features};
        }

        static double[] Vector(double[] x) {
            var w=new double[6];
            for(int i=0;i<6;i++) w[i]=Math.Max(.4,Math.Min(2.4,DuelWeights[i]*x[i]));
            return w;
        }

        public static void Optimize(string[] args) {
            var examples=new List<Example>();
            foreach(var file in Directory.GetFiles(args[0],"*.frames").OrderBy(x=>x)) {
                foreach(string s in File.ReadLines(file)) {
                    var e=ReadFrame(s);
                    if(e!=null) examples.Add(e);
                }
            }
            int generations=int.Parse(args[2]),pop=int.Parse(args[3]),seed=int.Parse(args[4]);
            if(examples.Count<16) throw new Exception("Insufficient distinct alternatives");
            var cma=new Cma(6,pop,seed);
            var random=new Random(seed);
            int deals=0,simulated=0;
            using(var report=new StreamWriter(Path.Combine(args[1],"centers.csv"))) {
                report.WriteLine("Generation,Examples,Deals,PlanRollouts,BestFitness,Center");
                for(int g=1;g<=generations;g++) {
                    var w=cma.Sample().Select(Vector).ToArray();
                    var fitness=new double[pop];
                    for(int j=0;j<32;j++) {
                        var e=examples[random.Next(examples.Count)];
                        var y=e.Outcomes(random.Next(1000000));
                        double prior=e.Utility(DuelWeights,y);
                        deals++; simulated+=y.Length;
                        for(int i=0;i<pop;i++) fitness[i]+=(e.Utility(w[i],y)-prior)/32;
                    }
                    for(int i=0;i<pop;i++) for(int j=0;j<6;j++)
                        fitness[i]-=.18*Math.Pow(Math.Log(w[i][j]/DuelWeights[j]),2);
                    cma.Update(fitness);
                    string center=string.Join(",",Vector(cma.Center()).Select(v=>v.ToString("F5")));
                    report.WriteLine("{0},{1},{2},{3},{4:F6},\"{5}\"",g,examples.Count,deals,simulated,fitness.Max(),center);
                    if(g==generations) File.WriteAllText(Path.Combine(args[1],"weights.txt"),center+Environment.NewLine);
                }
            }
        }
    }
    internal static void Fit(string[] args) { Turn.Optimize(args); }
}
static class Trainer
{
    public static int Main(string[] args) {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        try { Planner.Fit(args); return 0; }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
