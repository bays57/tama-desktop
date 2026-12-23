using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.IO;

// Offline geometry builder. Run without arguments for Dragon.mesh, or pass
// --solar for Solar.mesh. Both use Tama's 1254-unit projective UV coordinates,
// shared outline, reverse surface and regular depth grid for facial anchors.
internal static class BuildDragon
{
    const int N=1254,S=418;
    static bool solar;
    static byte[] source=new byte[N*N*4];
    static int Offset(double x,double y){return 4*((int)Math.Max(0,Math.Min(N-1,y))*N+(int)Math.Max(0,Math.Min(N-1,x)));}
    static bool Inside(double x,double y){
        if(solar&&(x<1||x>N-1||y<1||y>N-1))return false;
        return source[Offset(x,y)+3]>=(solar?175:129);
    }
    static double Bevel(double x,double y,double radius){
        // Round the sides towards the silhouette instead of extruding straight
        // walls along the muzzle, claws and wingtips.
        double limit=Math.Max(16,.68*radius),nearest=limit;
        for(int i=0;i<12;i++){
            double s=Math.Sin(i*Math.PI/6),c=Math.Cos(i*Math.PI/6);
            for(double d=1;d<nearest;d+=2){
                if(Inside(x+d*c,y+d*s))continue;
                nearest=d;break;
            }
        }
        double u=nearest/limit;
        return Math.Max(1.5,radius*Math.Sqrt(2*u-u*u));
    }
    static double Smooth(double value){double d=Math.Min(1,Math.Max(0,value));return d*d*(3-2*d);}
    static double Mix(double a,double b,double amount){return a+(b-a)*amount;}
    static double Dome(double x,double y,double cx,double cy,double rx,double ry){
        x=(x-cx)/rx;y=(y-cy)/ry;return Math.Exp(-1.1*(x*x+y*y));
    }
    // The muzzle, head, ear bases, paws and curled tail are all part of
    // one closed hull. Give the two sides a common rounded silhouette.
    static double SolarShape(double x,double y,out double radius){
        double tail=Smooth((x-656)/124)*Smooth((537+.54*(x-825)-y)/134);
        double skull=Dome(x,y,410,611,411,348);
        double trunk=Dome(x,y,734,790,471,339);
        double cheek=Dome(x,y,224,693,205,162)+Dome(x,y,604,724,197,150);
        double muzzle=Dome(x,y,404,606,130,120);
        double belly=Dome(x,y,415,837,360,209);
        double feet=Dome(x,y,331,1070,79,79)+Dome(x,y,469,1078,93,88);
        double ear=Dome(x,y,246,357,89,114)+Dome(x,y,694,405,92,122);
        double tuft=Dome(x,y,489,294,172,103);
        double center=34-85*Smooth((x-430)/631)+37*skull+76*feet+41*ear;
        double r=60+193*skull+158*trunk+37*cheek+28*muzzle+43*belly+34*feet+19*ear+17*tuft;
        center=Mix(center,-146+47*Math.Cos((x-818)*.009),tail);
        radius=Mix(r,85+33*Dome(x,y,1081,339,145,241),tail);
        return center+radius;
    }
    // A curved spine, barrel, thighs, forelegs, a raised muzzle and paired
    // arched wing membranes. The anterior tail curls around the planted feet.
    static double Shape(double x,double y,out double radius){
        if(solar)return SolarShape(x,y,out radius);
        double neckX=503-60*Math.Sin((y-240)/330*Math.PI);
        double torso=180*Dome(x,y,543,711,248,352)+89*Dome(x,y,720,867,127,170);
        double neck=118*Dome(x,y,neckX,358,120,282);
        double breast=70*Dome(x,y,436,606,115,210);
        double paw=91*Dome(x,y,543,808,60,215)+62*Dome(x,y,400,831,47,185)
            +110*Dome(x,y,480,1035,140,76)+59*Dome(x,y,681,1014,140,74);
        double body=torso+neck+breast;
        double z=body+paw;
        radius=24+.8*body+.31*paw;
        double skull=146*Dome(x,y,489,209,146,130)+103*Dome(x,y,382,251,82,60);
        double snout=51*Dome(x,y,408,237,105,36)+26*Dome(x,y,483,178,69,31);
        double head=Smooth((387-y)/118);
        z=Mix(z,53+skull+snout-41*Smooth((x-520)/149),head);
        radius=Mix(radius,12+.78*skull,head);
        // The far and near horns bow out from the cranium in opposite depth planes.
        double horns=Smooth((148-y)/86);
        z+=horns*(10+65*Math.Tanh((x+1.1*y-638)/55));
        double left=Smooth((Math.Min(403,405-(y-472)*.075)-x)/66)*Smooth((y-295)/118);
        double right=Smooth((x-589-Math.Max(0,y-610)*.74)/126)*Smooth((y-276)/105);
        double sail=left+right;
        double arch=66*Dome(x,y,856,693,229,301)+55*Dome(x,y,229,652,128,247);
        double finger=22*Math.Cos((x-y*.47)/52.0);
        z=Mix(z,(right>left?60:-82)+arch+finger+.082*(y-631),sail);
        radius=Mix(radius,7+11*Dome(x,y,694,496,95,174)+5*Dome(x,y,298,449,105,226),sail);
        double tail=Smooth((y-1000+Math.Max(0,Math.Min(161,x-741))*.81)/102)*Smooth((1002-x)/80);
        double center=1110-.00156*Math.Pow(Math.Max(0,x-600),2);
        double curl=47*Dome(x,y,x,center,1,39);
        z=Mix(z,178+curl-59*Smooth((x-705)/227)+16*Math.Sin((x+y)*.015),tail);
        radius=Mix(radius,14+curl*.65,tail);
        return z;
    }
    struct Node{
        internal double x,y;
        internal bool inside;
        internal Node(double a,double b){x=a;y=b;inside=Inside(x,y);}
    }
    static List<Node> points=new List<Node>();
    static List<int> faces=new List<int>();
    static Dictionary<long,int> shared=new Dictionary<long,int>();
    static Node[] grid;
    static int Index(int a,int b){
        int low=Math.Min(a,b),high=Math.Max(a,b);
        long key=((long)low<<32)|(uint)high;
        int idx;if(shared.TryGetValue(key,out idx))return idx;
        Node p=grid[a],q=grid[b];
        if(a!=b){
            if(!p.inside){p=grid[b];q=grid[a];}
            for(int i=0;i<6;i++){
                var mid=new Node((p.x+q.x)*.5,(p.y+q.y)*.5);
                if(mid.inside)p=mid;else q=mid;
            }
        }
        shared[key]=idx=points.Count;points.Add(p);return idx;
    }
    static void Clip(int a,int b,int c){
        int[] v={a,b,c};int start=-1,prev=-1;
        for(int i=0;i<3;i++){
            int p=v[i],q=v[(i+1)%3];bool on=grid[p].inside;
            if(on)Emit(Index(p,p),ref start,ref prev);
            if(grid[q].inside!=on)Emit(Index(p,q),ref start,ref prev);
        }
    }
    static void Emit(int value,ref int start,ref int prev){
        if(start==-1){start=value;return;}
        else if(prev>=0){faces.Add(start);faces.Add(prev);faces.Add(value);}
        prev=value;
    }
    // Only the main painted contour belongs to the animal. Isolated flecks
    // outside the tail should not turn into floating triangles.
    static void KeepBody(){
        int root=Array.FindIndex(grid,p=>p.inside&&p.x>350&&p.x<430&&p.y>550&&p.y<640);
        if(root<0)throw new InvalidDataException("No muzzle");
        var edges=new List<int>[points.Count];
        for(int i=0;i<edges.Length;i++)edges[i]=new List<int>();
        for(int i=0;i<faces.Count;i++){
            int a=faces[i],b=faces[i%3==2?i-2:i+1];
            edges[a].Add(b);edges[b].Add(a);
        }
        var visit=new Stack<int>();
        var body=new bool[points.Count];
        visit.Push(Index(root,root));
        while(visit.Count>0){
            int p=visit.Pop();
            if(body[p])continue;
            body[p]=true;
            foreach(int next in edges[p])visit.Push(next);
        }
        int[] map=new int[points.Count];
        var used=new List<Node>();
        for(int i=0;i<points.Count;i++)if(body[i]){map[i]=used.Count;used.Add(points[i]);}
        faces.RemoveAll(i=>!body[i]);
        for(int j=0;j<faces.Count;j++)faces[j]=map[faces[j]];
        points=used;
    }
    static List<int> Steps(int lo,int hi){
        var result=new List<int>();
        for(int i=0;i<N;i+=i>=lo&&i<=hi?4:10)result.Add(i);
        result.Add(N);return result;
    }
    static void Main(string[] args){
        solar=args.Length==1&&args[0]=="--solar";
        if(!solar&&args.Length!=0)throw new ArgumentException("Expected --solar or no arguments");
        string name=solar?"art/Solar":"art/Dragon";
        using(var image=new Bitmap(name+".png")){
            if(image.Width!=N||image.Height!=N)throw new Exception("Unexpected texture size.");
            var raw=image.LockBits(new Rectangle(0,0,N,N),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(raw.Scan0,source,0,source.Length);image.UnlockBits(raw);
        }
        var xs=solar?Steps(340,466):Steps(340,550);var ys=solar?Steps(527,687):Steps(145,307);
        int w=xs.Count,h=ys.Count;grid=new Node[w*h];
        for(int j=0;j<h;j++)for(int i=0;i<w;i++)grid[j*w+i]=new Node(xs[i],ys[j]);
        for(int j=0;j<h-1;j++)for(int i=0;i<w-1;i++){
            int k=j*w+i;Clip(k,k+w,k+1);Clip(k+1,k+w,k+w+1);
        }
        if(solar)KeepBody();
        var edge=new Dictionary<long,int>();
        for(int i=0;i<faces.Count;i++){
            int a=faces[i],b=faces[i%3==2?i-2:i+1];
            long reverse=((long)b<<32)|(uint)a;
            if(!edge.Remove(reverse))edge[((long)a<<32)|(uint)b]=0;
        }
        int n=points.Count;
        var reverseFaces=new List<int>();
        for(int i=0;i<faces.Count;i+=3){
            reverseFaces.Add(n+faces[i]);reverseFaces.Add(n+faces[i+2]);reverseFaces.Add(n+faces[i+1]);
        }
        foreach(long k in edge.Keys){
            int a=(int)(k>>32),b=(int)k;
            reverseFaces.AddRange(new[]{b,a,n+a,n+a,n+b,b});
        }
        using(var output=new BinaryWriter(File.Create(name+".mesh"))){
            output.Write(n*2);output.Write(faces.Count/3);output.Write(reverseFaces.Count/3);output.Write(S);
            for(int f=0;f<2;f++)foreach(var p in points){
                double radius,z=Shape(p.x,p.y,out radius);
                int c=Offset(p.x,p.y);
                if(solar){
                    double center=z-radius;
                    radius=Bevel(p.x,p.y,radius);
                    z=center+radius;
                }else if(f!=0)radius=Bevel(p.x,p.y,radius);
                output.Write((float)p.x);output.Write((float)p.y);output.Write((float)(z-f*2*radius));
                output.Write(source[c+2]/255f);output.Write(source[c+1]/255f);output.Write(source[c]/255f);
            }
            foreach(int value in faces)output.Write(value);
            foreach(int value in reverseFaces)output.Write(value);
            for(int j=0;j<S;j++)for(int i=0;i<S;i++){
                double radius;output.Write((float)Shape(i*N/(S-1.0),j*N/(S-1.0),out radius));
            }
        }
        Console.WriteLine("{0} vertices, {1} triangles",2*n,(faces.Count+reverseFaces.Count)/3);
    }
}
