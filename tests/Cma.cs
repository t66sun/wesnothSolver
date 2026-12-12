using System;
using System.Linq;

// Offline rank-mu CMA-ES. Optimize unconstrained log multipliers, bounding
// only the phenotype sent to the solver. No optimizer state in either EXE.
public sealed class Cma
{
    readonly int n,pop,mu;
    readonly Random random;
    readonly double[] weights,mean,pc,ps;
    readonly double[,] covariance;
    readonly double eff,cs,cc,c1,cmu,damping,chi;
    double sigma=.21;
    int generation;
    double[][] steps,whitened;

    public Cma(int dimensions,int population,int seed)
    {
        n=dimensions; pop=population; mu=pop/2;
        if(n<1 || pop<4) throw new ArgumentException();
        random=new Random(seed);
        mean=new double[n]; pc=new double[n]; ps=new double[n];
        covariance=new double[n,n];
        for(int i=0;i<n;i++) covariance[i,i]=1;
        weights=Enumerable.Range(1,mu).Select(i=>Math.Log(mu+.5)-Math.Log(i)).ToArray();
        double sum=weights.Sum();
        for(int i=0;i<mu;i++) weights[i]/=sum;
        eff=1/weights.Sum(v=>v*v);
        cs=(eff+2)/(n+eff+5);
        cc=(4+eff/n)/(n+4+2*eff/n);
        c1=2/(Math.Pow(n+1.3,2)+eff);
        cmu=Math.Min(1-c1,2*(eff-2+1/eff)/(Math.Pow(n+2,2)+eff));
        damping=1+cs+2*Math.Max(0,Math.Sqrt((eff-1)/(n+1))-1);
        chi=Math.Sqrt(n)*(1-1.0/(4*n)+1.0/(21*n*n));
    }

    // Symmetric Jacobi rotations produce orthonormal axes and their variances.
    double[,] Axes(out double[] scales)
    {
        var a=(double[,])covariance.Clone();
        var b=new double[n,n];
        for(int i=0;i<n;i++) b[i,i]=1;
        for(int step=0;step<50*n*n;step++) {
            int p=0,q=0;
            double peak=1e-14;
            for(int i=0;i<n;i++) for(int j=i+1;j<n;j++)
                if(Math.Abs(a[i,j])>peak) { peak=Math.Abs(a[i,j]); p=i; q=j; }
            if(p==q) break;
            double angle=.5*Math.Atan2(2*a[p,q],a[q,q]-a[p,p]);
            double c=Math.Cos(angle),s=Math.Sin(angle);
            for(int i=0;i<n;i++) {
                double l=a[i,p],r=a[i,q];
                a[i,p]=c*l-s*r; a[i,q]=s*l+c*r;
                l=b[i,p]; r=b[i,q];
                b[i,p]=c*l-s*r; b[i,q]=s*l+c*r;
            }
            for(int i=0;i<n;i++) {
                double l=a[p,i],r=a[q,i];
                a[p,i]=c*l-s*r; a[q,i]=s*l+c*r;
            }
        }
        scales=new double[n];
        for(int i=0;i<n;i++) scales[i]=Math.Sqrt(Math.Max(1e-14,a[i,i]));
        return b;
    }

    static double Map(double x) { return Math.Max(.4,Math.Min(2.4,Math.Exp(x))); }
    public double[] Center() { return mean.Select(Map).ToArray(); }

    public double[][] Sample()
    {
        if(steps!=null) throw new InvalidOperationException("Missing fitness values");
        double[] d;
        var axes=Axes(out d);
        steps=new double[pop][];
        whitened=new double[pop][];
        var result=new double[pop][];
        for(int k=0;k<pop;k++) {
            var y=steps[k]=new double[n];
            var w=whitened[k]=new double[n];
            for(int j=0;j<n;j++) {
                double z=Math.Sqrt(-2*Math.Log(1-random.NextDouble()))*Math.Cos(2*Math.PI*random.NextDouble());
                for(int i=0;i<n;i++) {
                    y[i]+=axes[i,j]*d[j]*z;
                    w[i]+=axes[i,j]*z;
                }
            }
            result[k]=new double[n];
            for(int i=0;i<n;i++) result[k][i]=Map(mean[i]+sigma*y[i]);
        }
        return result;
    }

    public void Update(double[] fitness)
    {
        if(steps==null || fitness.Length!=pop || fitness.Any(x=>double.IsNaN(x)||double.IsInfinity(x)))
            throw new ArgumentException("One finite fitness per individual required");
        int[] rank=Enumerable.Range(0,pop).OrderByDescending(i=>fitness[i]).ToArray();
        generation++;
        var y=new double[n];
        for(int i=0;i<n;i++) {
            double w=0;
            for(int j=0;j<mu;j++) {
                y[i]+=weights[j]*steps[rank[j]][i];
                w+=weights[j]*whitened[rank[j]][i];
            }
            mean[i]+=sigma*y[i];
            ps[i]=(1-cs)*ps[i]+Math.Sqrt(cs*(2-cs)*eff)*w;
        }
        double norm=Math.Sqrt(ps.Sum(x=>x*x));
        bool h=norm/Math.Sqrt(1-Math.Pow(1-cs,2*generation)) < (1.4+2.0/(n+1))*chi;
        for(int i=0;i<n;i++) pc[i]=(1-cc)*pc[i]+(h ? 1 : 0)*Math.Sqrt(cc*(2-cc)*eff)*y[i];
        for(int i=0;i<n;i++) for(int j=0;j<n;j++) {
            double rankMu=0;
            for(int k=0;k<mu;k++) rankMu+=weights[k]*steps[rank[k]][i]*steps[rank[k]][j];
            covariance[i,j]=(1-c1-cmu+(h ? 0 : c1*cc*(2-cc)))*covariance[i,j]+c1*pc[i]*pc[j]+cmu*rankMu;
        }
        sigma*=Math.Exp(cs/damping*(norm/chi-1));
        steps=null; whitened=null;
    }
}
