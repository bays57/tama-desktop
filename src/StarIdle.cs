using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        // Both the right-click menu and quiet moments use the same poses.
        internal static readonly string[] IdleActs={"stargaze","yawn","sneeze"};
        internal static readonly string[] IdleNames={"星を追いかける","あくびをする","小さなくしゃみ"};
        static readonly double[] Lengths={4.35,4.12,2.75};
        internal static double ActDuration(string mood){
            int i=Array.IndexOf(IdleActs,mood);
            return i<0?ReoDuration(mood):Lengths[i];
        }
        int nextAct;
        double nextAt=6.5,started;
        string autoAct;
        internal bool InIdleGesture{get{return autoAct!=null;}}
        Model3DGroup motes;

        // A small double pyramid with four elongated tips, lit on both sides.
        // Share its frozen facets between the star and the two trailing glints.
        static GeometryModel3D MakeStar(){
            var mesh=new MeshGeometry3D();
            mesh.Positions.Add(new Point3D(0,0,.45));
            mesh.Positions.Add(new Point3D(0,0,-.45));
            for(int i=0;i<8;i++){
                double a=Math.PI*i/4,r=i%2==0?1:.32;
                mesh.Positions.Add(new Point3D(.8*r*Math.Cos(a),r*Math.Sin(a),0));
                int j=i+2,k=2+(i+1)%8;
                foreach(int index in new[]{0,j,k,1,k,j})mesh.TriangleIndices.Add(index);
            }
            var material=new MaterialGroup();
            material.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(255,225,143))));
            material.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(216,175,130))));
            material.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(255,251,224)),16));
            var gem=new GeometryModel3D(mesh,material);
            gem.Freeze();return gem;
        }
        void StarTrail(double u){
            if(motes==null){
                motes=new Model3DGroup();
                var gem=MakeStar();
                for(int i=0;i<3;i++){
                    var group=new Model3DGroup{Transform=new MatrixTransform3D()};
                    group.Children.Add(gem);motes.Children.Add(group);
                }
            }
            if(!root.Children.Contains(motes))root.Children.Add(motes);
            for(int i=0;i<3;i++){
                double t=u-.105*i,v=Sat(t/3.92);
                double r=(i==0?58:i==1?22:13)*Pulse(t,3.92,.40)*(.89+.11*Math.Cos(8*t));
                var m=Matrix3D.Identity;
                m.Scale(new Vector3D(r,r,r));
                m.Rotate(new Quaternion(new Vector3D(0,1,0),41*Math.Cos(t*2.9)));
                m.Rotate(new Quaternion(new Vector3D(0,0,1),10*Math.Cos(t*3.6)));
                m.Translate(new Vector3D(-607-14*Math.Sin(2*v*Math.PI)+152*v*v*v,
                    -154+500*v+195*Math.Sin(v*Math.PI*.8)+51*Math.Sin(v*Math.PI*3),492+32*Math.Sin(5*t)));
                ((MatrixTransform3D)motes.Children[i].Transform).Matrix=m;
            }
        }
        partial void ExtraIdle(double t,string mood,double age,double show){
            // Suppress spontaneous gestures in conversation and in flight.
            // This uses the normal frame clock, never a second animation loop.
            bool resting=mood=="idle"&&flight<.025&&pace<.025;
            if(!resting){
                autoAct=null;
                nextAt=Math.Max(nextAt,t+1.3);
            }else if(autoAct!=null&&t-started>=ActDuration(autoAct)){
                autoAct=null;
                nextAt=t+11.7+3.1*(1+Math.Sin(t));
            }else if(autoAct==null&&t>=nextAt&&age>1.45){
                autoAct=nextAct<IdleActs.Length?IdleActs[nextAct]:ReoActs[nextAct-IdleActs.Length];
                nextAct=(nextAct+1)%(IdleActs.Length+(red?ReoActs.Length:0));started=t;
            }
            if(autoAct!=null){mood=autoAct;age=t-started;}
            WavePaw(show,Math.Sin(8.15*age));
            if(mood=="snack"||snackVisible)SnackPose(mood=="snack"?age:-1);
            if(mood!="stargaze"&&motes!=null&&root.Children.Contains(motes))root.Children.Remove(motes);
            if(mood=="stargaze"){
                double follow=Pulse(age-.11,4.17,.52),v=Sat((age-.23)/3.94);
                double look=Math.Sin(v*Math.PI);
                yaw+=follow*(-.18+.13*v);
                pitch+=follow*(.12-.28*look-.24*v);
                cant+=follow*(.19-.29*v);
                gazeX=follow*(-8+4*v)+(1-follow)*gazeX;
                gazeY=follow*(4-9*look-7*v)+(1-follow)*gazeY;
                roll.Angle+=follow*(4-9*v);
                lift.OffsetY+=follow*(24*look+9*v);
                earLeft+=16*follow;earRight+=9*follow;
                open=Math.Max(open,.54*Pulse(age-1.22,1.34,.55));
                StarTrail(age);
            }else if(mood=="yawn"){
                double stretch=Pulse(age,4.04,1.44),exhale=Pulse(age-2.57,1.41,.62);
                close=Math.Max(close,Pulse(age-.32,3.29,.72));
                open=Math.Max(open,.95*Pulse(age-.64,2.34,1.07));
                pitch+=.21*exhale-.24*stretch;cant+=.13*stretch;
                earLeft-=17*stretch;earRight-=17*stretch;
                fan+=.13*stretch;reach-=32*stretch;
                lift.OffsetY+=29*stretch-32*exhale;
                turnScale.ScaleY*=1+.038*stretch-.05*exhale;
                tailRoll+=31*stretch;
            }else if(mood=="sneeze"){
                double inhale=Pulse(age,1.53,.61),achoo=Pulse(age-1.23,.55,.17);
                double rebound=Pulse(age-1.62,1.03,.28);
                pitch+=-.18*inhale+.32*achoo-.09*rebound;
                close=Math.Max(close,Pulse(age-1.06,.98,.22));
                open=Math.Max(open,.48*inhale+.42*achoo);
                roll.Angle+=-2*inhale+5*achoo;
                lift.OffsetY+=28*inhale-53*achoo+15*rebound;
                earLeft+=12*inhale-30*achoo;earRight+=11*inhale-26*achoo;
                wings+=.23*achoo;wingOuter+=.18*rebound;
                turnScale.ScaleY*=1+.035*inhale-.07*achoo;
                tailRoll+=52*achoo-22*rebound;
            }
        }
    }
}
