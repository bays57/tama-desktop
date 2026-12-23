using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        internal const double SnackDuration=4.5;
        const double FirstBite=1.26,LastBite=2.38;
        bool snackVisible;
        double munch,smileMouth;
        Snack snack;

        // Small, reusable 3D props. The only things that change during a
        // performance are the transforms and which piece is left on screen.
        sealed class Snack
        {
            internal readonly Model3DGroup Scene=new Model3DGroup();
            readonly Model3DGroup biscuit=new Model3DGroup{Transform=new MatrixTransform3D()};
            readonly Model3D whole,bitten;
            readonly MatrixTransform3D heart;
            readonly MatrixTransform3D[] crumbs=new MatrixTransform3D[6];

            static Point[] StarOutline(){
                const int n=8;
                var corners=new Point[10];
                for(int i=0;i<10;i++){
                    double a=Math.PI*(.5+i*.2),r=i%2==0?1.12:.59;
                    corners[i]=new Point(r*Math.Cos(a),r*Math.Sin(a));
                }
                var points=new Point[10*n];
                for(int i=0;i<10;i++){
                    var p=corners[i];
                    for(int j=0;j<n;j++){
                        double v=j/(double)n,u=1-v;
                        points[i*n+j]=p+(corners[(i+9)%10]-p)*(.25*u*u)
                            +(corners[(i+1)%10]-p)*(.25*v*v);
                    }
                }
                return points;
            }
            static Point[] HeartOutline(){
                var points=new Point[48];
                for(int i=0;i<points.Length;i++){
                    double a=2*Math.PI*i/points.Length;
                    points[i]=new Point(-Math.Pow(Math.Sin(a),3),
                        (13*Math.Cos(a)-5*Math.Cos(2*a)-2*Math.Cos(3*a)-Math.Cos(4*a)+2)/16);
                }
                return points;
            }
            // A scalloped cut through the biscuit, including its icing.
            static double Cut(Point p){
                double near=.86*p.X+.51*p.Y;
                return near<=0?1:Math.Min(1,(.405+.044*Math.Cos(Math.Atan2(p.Y,p.X)*16))/near);
            }
            // Sweep concentric rings from the back rim to the front. A zero
            // inner radius caps the last ring. No texture or file IO at runtime.
            static void Layer(Model3DGroup dest,Point[] edge,bool bite,string color,
                double outer,double z0,double inner,double z1){
                var mesh=new MeshGeometry3D();
                int count=edge.Length;
                for(int i=0;i<count;i++){
                    var p=edge[i];
                    double cap=bite?Cut(p):1;
                    double a=Math.Min(outer,cap),b=Math.Min(inner,cap);
                    mesh.Positions.Add(new Point3D(a*p.X,a*p.Y,z0));
                    mesh.Positions.Add(new Point3D(b*p.X,b*p.Y,z1));
                    int k=2*i,l=2*((i+1)%count);
                    mesh.TriangleIndices.Add(k);mesh.TriangleIndices.Add(l);mesh.TriangleIndices.Add(k+1);
                    if(inner>0){
                        mesh.TriangleIndices.Add(l);mesh.TriangleIndices.Add(l+1);mesh.TriangleIndices.Add(k+1);
                    }
                }
                var tint=Chat.B(color).Color;
                var mat=new MaterialGroup();
                mat.Children.Add(new DiffuseMaterial(Tint(tint,.44)));
                mat.Children.Add(new EmissiveMaterial(Tint(tint,.69)));
                dest.Children.Add(new GeometryModel3D(mesh,mat){BackMaterial=mat});
            }
            static void Dot(Model3DGroup model,string color,double x,double y,double z,double w,double h){
                var edge=new Point[12];
                for(int i=0;i<edge.Length;i++){
                    double a=i*2*Math.PI/edge.Length;
                    edge[i]=new Point(w*Math.Cos(a),h*Math.Sin(a));
                }
                var dot=new Model3DGroup{Transform=new TranslateTransform3D(x,y,z)};
                Layer(dot,edge,false,color,1,0,0,.012);
                model.Children.Add(dot);
            }
            static Model3D Jam(){
                var model=new Model3DGroup();
                var edge=HeartOutline();
                Layer(model,edge,false,"#B5475E",1,0,.87,.16);
                Layer(model,edge,false,"#EE617D",.87,.16,.65,.28);
                Layer(model,edge,false,"#FF92AC",.65,.28,0,.32);
                Dot(model,"#FFF6E7",-.48,.47,.33,.16,.105);
                Dot(model,"#FFE8E0",-.67,.27,.32,.058,.054);
                model.Freeze();return model;
            }
            static Model3D Cookie(bool bite,Model3D jam){
                var model=new Model3DGroup();
                var edge=StarOutline();
                Layer(model,edge,bite,"#AA5228",1,-.12,1,.045);
                Layer(model,edge,bite,"#DD873A",1,.045,.93,.117);
                Layer(model,edge,bite,"#F9BD65",.93,.117,0,.117);
                Layer(model,edge,bite,"#FFF2CC",.795,.12,.69,.135);
                for(int i=0;i<5;i++){
                    if(bite&&i==4)continue;
                    double a=Math.PI*(.5+i*.4),x=.51*Math.Cos(a),y=.51*Math.Sin(a);
                    Dot(model,"#D98A42",x,y,.12,.045,.045);
                    Dot(model,"#FFE59E",x+.01,y-.021,.135,.029,.022);
                }
                var center=new Model3DGroup{Transform=new ScaleTransform3D(.29,.29,.29)};
                center.Children.Add(jam);
                var raised=new Model3DGroup{Transform=new TranslateTransform3D(0,0,.13)};
                raised.Children.Add(center);model.Children.Add(raised);
                model.Freeze();return model;
            }
            MatrixTransform3D Prop(Model3D model){
                var matrix=new MatrixTransform3D();
                var group=new Model3DGroup{Transform=matrix};
                group.Children.Add(model);Scene.Children.Add(group);
                return matrix;
            }
            internal Snack(){
                var jam=Jam();
                whole=Cookie(false,jam);bitten=Cookie(true,jam);
                Scene.Children.Add(biscuit);
                heart=Prop(jam);
                var spark=MakeStar();
                for(int i=0;i<crumbs.Length;i++)crumbs[i]=Prop(spark);
            }
            static void Place(MatrixTransform3D transform,Point3D p,double r,double tilt,double twist){
                var m=Matrix3D.Identity;
                m.Scale(new Vector3D(r,r,r));
                m.Rotate(new Quaternion(new Vector3D(1,0,0),tilt));
                m.Rotate(new Quaternion(new Vector3D(0,0,1),twist));
                m.Translate((Vector3D)p);
                transform.Matrix=m;
            }
            internal void Serve(double age,Point3D lip){
                bool first=age<FirstBite;
                if(age<LastBite){
                    var piece=first?whole:bitten;
                    if(biscuit.Children.Count==0)biscuit.Children.Add(piece);
                    else if(biscuit.Children[0]!=piece)biscuit.Children[0]=piece;
                    double rise=Ease(age/.57),bite=Pulse(age-.77,.94,.47);
                    double finish=Ease((age-1.89)/.49),gone=Ease((age-2.1)/.28);
                    var center=lip+new Vector3D((-143-42*(1-rise)+74*bite)*(1-finish),
                        (-189-160*(1-rise)+12*Math.Sin(9*age)+140*bite)*(1-finish),103-31*finish);
                    double size=127*Ease(age/.32)*(1-.18*Ease((age-FirstBite)/.16))*(1-gone);
                    Place((MatrixTransform3D)biscuit.Transform,center,size,12-23*bite-36*finish,
                        -33*(1-rise)+6*Math.Sin(7*age)+18*bite-15*finish);
                }else if(biscuit.Children.Count>0)biscuit.Children.Clear();

                // Two short showers of stardust. The last two glints frame
                // the jam heart as it floats up past the ear.
                double u=age-(age>=LastBite?LastBite:FirstBite);
                double v=Sat((age-3.04)/1.32);
                double pop=Pulse(age-3.04,1.32,.32);
                var above=new Point3D(-582+10*Math.Sin(6*v),239+205*v,546);
                Place(heart,above,57*pop*(1+.08*Math.Sin(10*v)),-6,12*Math.Sin(5*v));
                for(int i=0;i<crumbs.Length;i++){
                    double side=i%2==0?-1:1;
                    if(i>=4&&v>0){
                        Place(crumbs[i],above+new Vector3D(side*72,side*39,0),
                            pop*(13+side*5*Math.Sin(14*v)),0,20*side);
                        continue;
                    }
                    double t=Sat((u-.023*i)/.52);
                    Place(crumbs[i],lip+new Vector3D(side*(22+(148-14*i)*t),
                        (113-36*i)*t-198*t*t,138), (21-i)*Math.Sin(Math.PI*t),0,side*151*t);
                }
            }
        }
        void SnackPose(double age){
            if(age<0||age>=SnackDuration){
                if(snackVisible)root.Children.Remove(snack.Scene);
                snackVisible=false;munch=smileMouth=0;
                return;
            }
            if(snack==null)snack=new Snack();
            if(!snackVisible){root.Children.Add(snack.Scene);snackVisible=true;}
            double watch=Pulse(age,2.55,.42);
            double sniff=Pulse(age-.26,.68,.32);
            double bite=Pulse(age-FirstBite+.21,.42,.21)+Pulse(age-LastBite+.21,.42,.21);
            double chew=Pulse(age-FirstBite,.62,.16)+Pulse(age-LastBite,.78,.16);
            double rhythm=Math.Sin(20*(age-(age>=LastBite?LastBite:FirstBite)));
            munch=chew*(.66+.34*rhythm);
            double delight=Pulse(age-2.92,1.56,.40);
            double hop=Sat((age-3.09)/.73);
            double arc=4*hop*(1-hop);
            double bob=Pulse(age-2.85,.42,.21)+.55*Pulse(age-3.68,.36,.18);
            pitch+=.11*watch+.09*sniff+.085*bite-.05*rhythm*chew-.125*delight;
            yaw-=.10*watch;
            cant+=.073*sniff-.07*chew-.14*delight;
            gazeX=gazeX*(1-watch)-6*watch;
            gazeY=gazeY*(1-watch)+7*watch;
            close=Math.Max(close,Math.Max(Pulse(age-1.18,.48,.12),Pulse(age-2.27,.97,.17)));
            open=Math.Max(open,Math.Max(Pulse(age-.86,.44,.17),Pulse(age-1.94,.49,.16)));
            joy=delight;
            // StarJoy already has an open smile. Articulate its lower lip
            // directly instead of layering the talking mouth over it.
            smileMouth=joy>.55?open:0;
            if(joy>.55)open=0;
            earLeft+=13*watch+19*delight-17*bite;
            earRight+=9*sniff+16*delight-17*bite;
            lift.OffsetY+=66*arc-17*bob-20*bite+5*rhythm*chew;
            turnScale.ScaleY*=1-.046*bob-.023*bite+.018*arc;
            roll.Angle+=2*watch-3*delight;
            wings+=.24*delight*Math.Sin(13*age);
            wingOuter+=.26*delight*Math.Sin(13*age-.65);
            tailRoll+=delight*42*Math.Sin(9*age)+18*sniff;
            snack.Serve(age,red?solar.Mouth(this):FacePoint(362,647,0));
        }
    }
}
