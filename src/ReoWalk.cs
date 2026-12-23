using System;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        // Seen by the camera, in the units of the painting.
        const double ViewWidth=1390;

        sealed partial class SolarReo
        {
            // On foot. A paw stays where it was put down while the body moves on, until it is its turn to
            // step ahead. The near front paw takes turns with the other two.
            const double Stride=46,Swing=.42,Deep=105;
            sealed class Foot
            {
                internal double x,lift,part;
                internal bool stepping;
            }
            readonly Foot[] feet={new Foot(),new Foot(),new Foot()};
            double gait,ground,hold,walk,speed,way;
            internal double Footing(int i){return feet[i].x;}
            internal bool Stepping(int i){return feet[i].stepping;}

            // dx: how far the body has moved over the ground since the last frame, seen from the pet.
            internal void Walk(bool standing,double dx,double dt)
            {
                ground+=(1-Math.Exp(-dt*(standing?10:4)))*((standing?1:0)-ground);
                if(ground<.002)ground=0;
                // The window moves by whole pixels, so it can stand still for a frame in the middle of a walk.
                speed+=(1-Math.Exp(-dt*12))*(Math.Abs(dx)/dt-speed);
                if(dx!=0)way=Math.Sign(dx);
                bool moving=speed>12;
                if(moving&&walk<.02&&!Busy())gait=.5;
                walk+=(1-Math.Exp(-dt*9))*((moving?1:0)-walk);
                // Short steps at first and at the end.
                double reach=Stride*(.4+.6*Sat(speed/250));
                double turn=Math.Abs(dx)*(1-Swing)/(2*reach);
                gait=(gait+turn)%1;
                for(int i=0;i<3;i++){
                    var foot=feet[i];
                    if(!foot.stepping){
                        foot.x-=dx;
                        double u=(gait+(i==Near?0:.5))%1;
                        bool go=moving?u<Swing*.5:Math.Abs(foot.x)>3&&!(i==Near?feet[Far].stepping||feet[Rear].stepping:feet[Near].stepping);
                        if(!go)continue;
                        foot.stepping=true;foot.part=0;
                    }
                    // The hind foot keeps under the body, which rises behind it.
                    double goal=moving?way*reach-(i==Rear?78:0):0,left=1-Ease(foot.part);
                    foot.part=Math.Min(1,foot.part+Math.Max(turn/Swing,dt/(moving?.5:.22)));
                    foot.x=goal+(foot.x-goal)*(1-Ease(foot.part))/left;
                    foot.lift=Math.Sin(Math.PI*foot.part)*(12+.34*Math.Min(Stride,Math.Abs(foot.x)+reach));
                    if(foot.part<1)continue;
                    foot.x=goal;foot.lift=0;foot.stepping=false;
                }
                hold+=(1-Math.Exp(-dt*16))*((moving||Busy()?1:0)-hold);
                if(hold<.01)hold=0;
            }
            bool Busy()
            {
                foreach(var foot in feet)if(foot.stepping||Math.Abs(foot.x)>3)return true;
                return false;
            }

            // Come down to the shadow, and rock a little with every step.
            void Stand(Familiar f,double t)
            {
                if(ground==0)return;
                f.lift.OffsetY-=ground*(Deep+10*Math.Sin(t*2.1));
                f.lift.OffsetY+=walk*5*Math.Cos(4*Math.PI*(gait-Swing/2));
                f.roll.Angle+=walk*1.1*Math.Sin(2*Math.PI*(gait-Swing/2));
                f.shadowScale.ScaleX+=.1*ground;
            }
            // Where a walking foot is, without the movement of the body.
            void Lead(int i,double held,ref Spot p)
            {
                var foot=feet[i];
                p.x+=(Home[i].X+foot.x-p.x)*held;p.y+=(Home[i].Y-foot.lift-p.y)*held;
            }
            // Undo the movement of the body at the depth of the paw, so that a paw on the ground does not slide or sink.
            void Tie(Familiar f,int i,double held,ref Point3D at,ref Spot p)
            {
                var foot=feet[i];var m=f.root.Transform.Value;
                double x=Home[i].X-627+foot.x-m.OffsetX-m.M31*at.Z,y=627-Home[i].Y-Deep*ground+foot.lift-m.OffsetY-m.M32*at.Z;
                double area=m.M11*m.M22-m.M12*m.M21;
                at.X+=((x*m.M22-y*m.M21)/area-at.X)*held;at.Y+=((y*m.M11-x*m.M12)/area-at.Y)*held;
                double toe=foot.stepping?5*Math.Sin(2*Math.PI*foot.part):0;
                p.turn+=(f.roll.Angle+toe-p.turn)*held;
            }
        }
    }
}
