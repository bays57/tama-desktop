using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        // All coordinates refer to the same 1254-square rest pose as the
        // texture and depth map. The eye paint never leaves the cheek mesh.
        sealed partial class SolarReo
        {
            double wave,swing,proud,hero,cross,roar,cheer,smile,tuft,curl,flutter;
            Material wink;
            internal void Wave(double up,double sway){wave=up;swing=sway;}
            internal double WaveAmount{get{return wave;}}
            internal double Opening{get;private set;}
            internal Point3D TailTip{get;private set;}
            internal Point3D Mouth(Familiar f){return f.FacePoint(402,640,5);}

            internal static Bone Bind(double x,double y,double z)
            {
                Bone b=new Bone{x=x,y=y,z=z};
                // Follow the hook round to the left, keeping its root on the hip.
                b.tail=Ease((x-656)/124)*Ease((537+.54*(x-825)-y)/134);
                b.tailBend=b.tail*Ease((643-y)/445);
                b.tailEnd=b.tail*Ease((1065-x)/258);
                b.head=(1-b.tail)*Ease((944-y)/229)*Ease((904-x)/236)*
                    (1-.36*Ease((x-538)/216)*Ease((503-y)/179));
                b.earA=Weight(x,y,235,324,103,105);
                b.earB=Weight(x,y,712,372,102,114);
                b.feather=Ease((349-y)/154)*Ease((x-291)/113)*Ease((700-x)/97);
                b.breath=Weight(x,y,544,786,519,317);
                b.cheek=Weight(x,y,170,635,123,100)+Weight(x,y,629,676,127,118);
                b.lip=Weight(x,y,403,667,64,58);
                b.brow=Weight(x,y,294,482,65,28)-Weight(x,y,550,504,69,29);
                double left=Weight(x,y,282,561,77,65),right=Weight(x,y,551,586,83,67);
                b.eyes=left+right;
                b.lid=(567-y)*left+(593-y)*right;
                b.farFoot=Weight(x,y,319,1092,80,89);
                b.nearFoot=Weight(x,y,466,1093,89,90);
                b.rearFoot=Weight(x,y,970,1063,94,88);
                b.paws=Ease((y-925)/141)*Ease((x-106)/162)*Ease((809-x)/245);
                // Outward travel is greatest under the pads. Spread the pull
                // along the whole underside so no seam opens at the ankles.
                b.wing=Ease((y-889)/176)*(2*Ease((x-352)/75)-1)*
                    Ease((x-39)/277)*Ease((883-x)/417);
                return b;
            }

            internal Point3D Deform(Familiar f,ref Bone b,double x,double y,double z)
            {
                double ear=b.earA*f.earLeft+b.earB*f.earRight;
                x+=ear*(b.x>400?.5:-.5)+b.feather*tuft;
                y-=ear+b.feather*(.27*tuft+f.breath*.42);
                x+=b.tailBend*(f.tailSweep+.46*curl)+b.tailEnd*(f.swish+flutter);
                y-=b.tail*(.6*f.tail+.45*f.trail)+b.tailBend*(curl+f.wings*65)+b.tailEnd*(f.tailRoll+flutter);
                z+=b.tailBend*(f.trail+1.15*flutter)+b.tailEnd*.96*curl;
                y-=b.breath*f.breath;
                z+=b.breath*f.breath*1.3;
                // The painted eyelid, iris, reflection and rim move together.
                // Shut eyes use an expression texture instead of a flattened iris.
                x+=b.eyes*(f.gazeX+cross*5);
                y+=b.eyes*f.gazeY+b.lid*(cross*.21+f.eyeSquint*.69);
                y+=b.brow*(f.curious*9+cross*9+proud*6);
                y-=b.cheek*(12*smile+6*f.munch);
                x+=b.cheek*(b.x<402?-1:1)*10*f.munch;
                z+=b.cheek*14*f.munch;
                if(smile>.55&&b.y>614)y+=b.lip*(b.y-614)*(.36*f.smileMouth+.22*roar-.10);
                double stride=b.nearFoot-b.farFoot+.56*b.rearFoot;
                x+=stride*f.step+b.paws*f.reach+b.wing*142*proud+b.rearFoot*(f.extend*.45+38*hero);
                y+=f.extend*(b.paws+.53*b.rearFoot)-.4*f.step*stride;
                y-=b.paws*(f.breath*.38+15*proud)+b.rearFoot*14*roar;
                z-=stride*f.step*.67;
                if(lifted&&b.y>430)Raise(ref b,ref x,ref y,ref z);
                return new Point3D(x-627,627-y,z);
            }

            internal void Pose(Familiar f,double t,string mood,double age)
            {
                double duration=ReoDuration(mood);
                double pose=duration==0?0:Pulse(age-.15,duration-.27,.54);
                double prepare=duration==0?0:Pulse(age,.47,.21);
                double settle=duration==0?0:Pulse(age-duration+.52,.53,.25);
                proud=mood=="reoProud"?pose:0;hero=mood=="reoHero"?pose:0;
                cross=mood=="reoCross"?pose:0;roar=mood=="reoRoar"?pose:0;
                double bounce=roar*Math.Sin(11*age);
                smile=Math.Max(roar,f.joy);
                cheer=Math.Max(roar,wave>0||f.snackVisible?0:f.joy);
                Opening=Math.Max(Math.Max(f.open,f.smileMouth),Math.Max(roar,Math.Max(.42*hero,.54*smile)));
                f.pitch+=.064*prepare-.093*proud-.064*cross-.049*roar;
                f.cant+=.077*cross-.075*proud+.036*hero;
                f.roll.Angle+=2*proud-8*hero+3*cross+1.7*bounce;
                f.turnScale.ScaleY*=1-.052*prepare-.025*settle+.029*proud+.015*bounce;
                f.turnScale.ScaleX*=1+.033*prepare+.013*settle;
                f.lift.OffsetY+=hero*50+roar*30+11*bounce-19*prepare-6*settle;
                f.lift.OffsetX=-18*hero;
                tuft=6*Math.Sin(t*3.3)+8*f.flight+6*bounce;
                curl=18*Math.Sin(t*2.24)+19*hero+12*proud+11*bounce;
                flutter=15*Math.Sin(t*2.24-1.22)+10*roar*Math.Sin(11*age-.8);
                Hands(f,t,age);
                TailTip=f.FacePoint(811,355,0);
            }

            internal static Material MouthPaint()
            {
                // Use the inside of the same painted smile as the happy pose.
                // The single canine is already painted on the upper lip.
                var brush=new ImageBrush(Artwork("Joy",Look.Reo)){
                    ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                    Viewbox=new Rect(386.0/1254,612.0/1254,41.0/1254,64.0/1254)
                };
                return Opaque(brush);
            }

            internal void Expression(Familiar f)
            {
                bool happy=smile>.55;
                f.head.Material=happy?f.smiling:f.close>.55?f.rest:hero>.45?wink:f.awake;
                // Joy already contains its own painted tongue and fang. During
                // speech the same flexible lip strips as Tama hug the muzzle.
                if(happy||f.head.Material==wink||Opening<.01){f.lips.Clear();return;}
                for(int i=0;i<=24;i++){
                    double u=i/24.0,h=Math.Sin(Math.PI*u),x=356+79*u;
                    double y=621.5+10.7*Math.Sin(Math.Abs(x-398)*.059);
                    double gap=Opening*(45-7*Math.Sin(Math.Abs(x-398)*.059))*Math.Pow(h,.65);
                    f.lips.Set(i,f.FacePoint(x,y+1,5),f.FacePoint(x,y+gap,6));
                }
                f.lips.Flush();
            }
        }
    }
}
