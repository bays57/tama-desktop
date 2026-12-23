using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        double pace,course,climb,launch,brake;
        double flight,wingPhase,wingLift;
        bool phaseReady;
        internal bool FacingRight{get{return mirror;}}
        partial void ExtraIdle(double t,string mood,double age,double show);
        double step,swish,trail,earLeft,earRight,fold,fan,reach,extend,squash,gazeX,gazeY;
        double tailSweep,tailRoll,bodyTilt,wingOuter;
        readonly AxisAngleRotation3D tip=new AxisAngleRotation3D(new Vector3D(1,0,0),0);
        readonly MeshGeometry3D sparks=new MeshGeometry3D();
        readonly Point3D[] glints=new Point3D[5*9];
        Bone[] anchors;

        // The saved orientation stays fixed. Motion drives banking,
        // wingbeats and gaze, even when the route reverses direction.
        internal void Travel(RoamPlanner route,double dt){
            if(dragon||dt<=0||Double.IsNaN(dt)||dt>.30)return;
            dt=Math.Min(.06,dt);
            if(red)solar.Walk(route.Standing,(mirror?-1:1)*route.Paced*ViewWidth,dt);
            double k=1-Math.Exp(-dt*11);
            flight+=k*((route.Flying?1:0)-flight);
            // Walking takes no wingbeats.
            pace+=k*((route.Walking?0:route.Speed)-pace);
            course+=k*(route.Side-course);
            climb+=k*(route.Climb-climb);
            launch+=k*(route.Departure-launch);
            brake+=k*(route.Arrival-brake);
            // Integrate frequency instead of multiplying absolute time. An
            // ascent takes faster, deeper strokes; a descent alternates short
            // recovery strokes and held glides.
            wingPhase=(wingPhase+dt*(8.9+3.1*climb+2.2*launch+1.2*brake))%(2*Math.PI);
            phaseReady=true;
        }
        // "paced" is how far it went to the right since the last frame, in widths of the pet.
        internal void WalkPreview(bool walking,double paced,double dt){
            if(red&&dt>0)solar.Walk(walking,(mirror?-1:1)*paced*ViewWidth,dt);
            if(red&&walking)pace=0;
        }
        internal void TravelPreview(double motion,double direction,double rising){
            pace=motion;course=direction;climb=rising;
            flight=motion;phaseReady=false;launch=brake=0;
        }
        // Compute bind weights once. Spans overlap across the soft body. The
        // feather tips follow the leading edge and the tail curls in three arcs.
        static void StarWeights(ref Bone b){
            double x=b.x,y=b.y;
            b.nearFoot=Weight(x,y,426,927,88,91);
            b.farFoot=Weight(x,y,238,884,73,77);
            b.rearFoot=Weight(x,y,698,932,76,75);
            b.earA=Weight(x,y,229,341,66,76);
            b.earB=Weight(x,y,672,389,68,73);
            b.eyes=Weight(x,y,499,599,75,67)+Weight(x,y,257,565,71,69);
            b.feather=Ease((351-y)/278);
            b.tailEnd=Ease((y-861)/283)*Ease((x-574)/191);
            b.tailBend=Ease((y-709)/251)*Ease((x-767)/237);
        }
        Point3D StarPose(ref Bone b,double x,double y,double z){
            double side=b.x>640?1:-1;
            if(b.wing>0){
                double anchor=side>0?794:347;
                double span=b.wing*(b.x-anchor+side*Math.Max(0,368-b.y)*.47);
                double flap=wings+(wingOuter-wings)*b.feather+side*(mirror?-course:course)*.046;
                double lever=Math.Abs(span);
                z+=lever*flap;
                x-=.5*span*flap*flap;
                x+=span*(b.feather*fan+fold);
                y-=lever*(flap*.33+fold*.74+wingLift*b.feather);
            }
            y+=b.tail*tail+b.tailBend*trail+b.tailEnd*tailRoll;
            x+=b.tailBend*tailSweep+b.tailEnd*swish;
            z+=b.tail*tail*.52+b.tailEnd*tailSweep*1.2;
            y-=b.breath*breath;z+=b.breath*breath*1.7;
            double ear=b.earA*earLeft+b.earB*earRight;
            y-=ear;x+=ear*(b.x>400?.52:-.52);
            y-=b.lip*joy*3+b.cheek*joy*14+b.brow*curious*5;
            if(smileMouth>0&&b.y>634)y+=b.lip*(b.y-634)*.49*smileMouth;
            if(munch>0){
                x+=b.cheek*(b.x<362?-1:1)*11*munch;
                z+=b.cheek*14*munch;
                y-=b.cheek*6*munch;
            }
            y+=b.lid*eyeSquint+b.eyes*gazeY;
            x+=b.eyes*gazeX;
            y-=b.paws*(joy*21+breath*.56);z+=b.paws*joy*12;
            x-=b.paws*joy*10;
            double frontStep=b.nearFoot-b.farFoot+.62*b.rearFoot;
            x+=(b.nearFoot+b.farFoot)*reach+step*frontStep+b.rearFoot*extend*.5;
            y+=-.41*step*frontStep+extend*(b.nearFoot+b.farFoot+.57*b.rearFoot);
            if(pawLift>0&&b.y>850)y-=PawTuck(b.x,b.y);
            z-=step*.72*frontStep;
            return new Point3D(x-627,627-y,z);
        }
        static double Pulse(double age,double seconds,double ramp){
            return Ease(Math.Min(age,seconds-age)/ramp);
        }
        // Smooth in at the start and end of a twitch. The pause between the
        // two beats is deliberately longer than the contraction.
        static double Twitch(double t,double period){
            double u=t%period;
            return Pulse(u,.76,.18)*(Math.Sin(u*14.8)+.4*Math.Sin(u*27.1));
        }
        void StarPerformance(double t,double dx,double dy,string mood,double age,double sleepy,double flying){
            bool idle=mood=="idle";
            double show=mood=="wave"?Pulse(age,2.50,.52):0;
            double relax=mood=="stretch"?Pulse(age,3.4,.92):0;
            double hop=mood=="bounce"?age:-1;
            double push=0,landing=0,arc=0;
            if(hop>=0){
                // Anticipation, ballistic flight, landing, then a smaller rebound.
                push=Pulse(hop,.38,.19);
                double u=Sat((hop-.31)/.77),v=Sat((hop-1.21)/.47);
                arc=4*u*(1-u)+1.48*v*(1-v);
                landing=.87*Pulse(hop-1.01,.28,.14)+.43*Pulse(hop-1.62,.36,.18);
            }
            double local=mirror?-course:course;
            // Positive local velocity means tail first, for either saved
            // orientation. Use 1.9's neck and bank angles only on that leg.
            // The smoothed course brings the glance back to rest on landing.
            double backing=Math.Max(0,local);
            double cruise=.5+.5*Math.Sin(t*1.23+1.3);
            double life=(1-sleepy)*(idle?1:.56);
            double steer=flight;
            double ascent=Math.Max(0,climb),descent=Math.Max(0,-climb);
            double wingDrive=Sat(pace*.8+launch*.77+brake*.57+flying+.3*arc+.28*ascent);
            double phase=phaseReady?wingPhase:t*8.85+.4*Math.Sin(t*1.7);
            double stroke=wingDrive*(1-.58*descent);
            double upstroke=Math.Sin(phase);
            double breathing=Math.Sin(1.76*t+.36*Math.Sin(.85*t));
            double gaze=1-close;
            gazeX=gaze*5.6*((mirror?-dx:dx)*.72*(1-steer)+.91*local);
            gazeY=gaze*4.1*(dy*(1-steer)-climb);
            if(idle){
                double glance=Pulse((t+2.1)%14.3,2.65,.77)*(1-steer);
                cant+=.072*glance;
                pitch-=.068*glance;
                yaw+=.049*glance;
            }
            eyeSquint+=.06*relax;
            earLeft=life*(8*Twitch(t+1.9,6.91)+2.8*breathing)+show*6-relax*10;
            earRight=life*(9*Twitch(t+2.32,8.68)-2.4*breathing)+show*8-relax*11;
            double beat=Math.Sin(phase-1);
            step=pace*11*beat;
            reach=-pace*19-36*relax-17*arc-13*brake;
            extend=relax*26+arc*10-(landing+push)*15-13*pace+19*brake;
            wings+=(stroke*.32*upstroke+.023*life*Math.Sin(t*3.8))*(1-flying);
            wingOuter=wings+stroke*.158*(Math.Sin(phase-.86)-upstroke)+.035*life*Math.Sin(2.46*t-.54);
            wingLift=stroke*(.045*Math.Sin(phase-.52)-.05);
            fan=stroke*.089*Math.Cos(phase-.36)+relax*.093+.042*descent;
            fold=relax*.054+show*.015-.096*sleepy+.015*brake;
            tail*=.59;
            tailSweep=(8+11*pace)*Math.Sin(1.95*t-.86)+climb*8;
            trail=(7+7*pace)*Math.Sin(2.03*t-.48)-19*climb;
            tailRoll=(12+12*pace)*Math.Sin(1.95*t-1.47)-29*climb+19*show*Math.Sin(7.6*age);
            swish=15*Math.Cos(1.95*t-1.66)+19*pace*Math.Sin(3*t-1.02)+16*relax;
            yaw=yaw*(1-.9*steer)+.135*backing;
            pitch=pitch*(1-.77*steer)-.104*climb+.116*relax+.065*(push+landing)-.07*arc;
            cant+=.073*show-.045*local;
            roll.Angle+=-3.1*local-1.5*backing-8.6*climb-3*brake+show*3.9+relax*2.75+arc*2.26;
            bodyTilt=-climb*5.15+relax*4.1-arc*4.5;
            tip.Angle=bodyTilt;
            spin.Angle=spin.Angle*(1-.83*steer)+7.1*backing+show*2.5;
            squash=.062*(push+landing)+.017*brake-.021*arc+.02*relax;
            turnScale.ScaleX*=1+squash*.55;
            turnScale.ScaleY*=1-squash;
            turnScale.ScaleZ*=1+squash*.43;
            lift.OffsetY+=life*(3.5*breathing+cruise*2)-stroke*17*Math.Sin(phase-.8)+arc*87-27*push-22*landing-13*relax;
            lift.OffsetY+=12*launch-7*brake;
            shadowScale.ScaleY=.85-.23*arc-.15*pace;
            if(show>.57)joy=Math.Max(joy,.61);
            close=Math.Max(close,relax*.97);
            eyeSquint+=Math.Sin(close*Math.PI)*.45;
            pendant=.044*Math.Sin(2.4*t-.84)+.031*(.45+wingDrive)*Math.Sin(phase-1.27)
                -.103*local+.057*show*Math.Sin(8*age-.62)+.05*curious;
            ExtraIdle(t,mood,age,show);
            if(!red)Shine(t);
        }
        void InitShine(){
            int[,] xy={{952,1040},{1056,966},{908,645},{1070,538},{422,474}};
            anchors=new Bone[xy.GetLength(0)];
            var indices=new Int32Collection();
            for(int i=0;i<anchors.Length;i++){
                double x=xy[i,0],y=xy[i,1];
                anchors[i]=Bind(x,y,Z(x,y));
                for(int j=0;j<8;j++){
                    indices.Add(9*i);indices.Add(9*i+1+j);indices.Add(9*i+1+(j+1)%8);
                }
            }
            indices.Freeze();sparks.TriangleIndices=indices;
            var starlight=Opaque(new SolidColorBrush(Color.FromRgb(255,248,220)));
            root.Children.Add(new GeometryModel3D(sparks,starlight){BackMaterial=starlight});
        }
        void Shine(double t){
            for(int i=0;i<anchors.Length;i++){
                double f=(t+i*1.163)%(4.06+.337*i);
                double strength=Pulse(f,1.16,.55);
                double size=(i==0?24:i==4?12:17)*strength;
                var p=Deform(anchors[i])+new Vector3D(0,0,i==4?19:33);
                int k=i*9;glints[k]=p;
                for(int j=0;j<8;j++){
                    double angle=j*Math.PI/4+.16*Math.Sin(t*1.4+i);
                    double r=(j%2==0?1:.22)*size;
                    glints[k+j+1]=p+new Vector3D(r*.81*Math.Cos(angle),r*Math.Sin(angle),0);
                }
            }
            var points=new Point3DCollection(glints);points.Freeze();sparks.Positions=points;
        }
    }
}
