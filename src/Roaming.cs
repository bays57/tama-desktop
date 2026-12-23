using System;
using System.Windows;

namespace NagiDesk
{
    internal enum RoamMode { Stay, Edge, Free }

    // Desktop coordinates are WPF device-independent pixels. Route time only
    // progresses on unblocked frames, never against wall time while suspended.
    internal sealed class RoamPlanner
    {
        readonly Random random;
        Rect region;
        RoamMode route;
        Point start,goal,last;
        double elapsed,duration,bow,ripple,delay,direction,cruise;
        bool flying,afoot;
        internal double Speed,Side,Climb,Departure,Arrival;
        internal bool Flying{get{return flying;}}
        // A pet without wings walks along the lower edge. It flies only to get there.
        internal bool OnFoot;
        internal bool Walking{get{return flying&&afoot;}}
        // Its feet are on the ground, also between two walks.
        internal bool Standing;
        // How far the last step went to the right, in widths of the pet.
        internal double Paced;
        internal RoamPlanner(int seed){random=new Random(seed);}

        internal void Reset(double wait){
            elapsed=duration=Speed=Side=Climb=Departure=Arrival=Paced=0;
            delay=wait;flying=false;
        }
        internal void Pause(){Reset(Math.Max(delay,.85));}
        static double Limit(double n,double lo,double hi){return Math.Max(lo,Math.Min(n,hi));}
        static double Ease(double n){return n*n*(3-2*n);}
        internal static bool Near(Point cursor,Point origin,Size size){
            double u=(cursor.X-origin.X-size.Width*.5)/(size.Width*.5+26);
            double v=(cursor.Y-origin.Y-size.Height*.54)/(size.Height*.51+22);
            return u*u+v*v<=1.25;
        }
        internal static Rect Bounds(Rect work,Size size){
            double dx=Math.Max(0,work.Width-size.Width),dy=Math.Max(0,work.Height-size.Height);
            double padX=Math.Min(8,dx*.08),padY=Math.Min(5,dy*.08);
            return new Rect(work.X+padX,work.Y+padY,dx-2*padX,dy-2*padY);
        }
        void Plan(RoamMode mode,Rect bounds,Point origin,Size size){
            region=bounds;route=mode;start=last=origin;
            double w=bounds.Width,h=bounds.Height;
            bool edge=mode==RoamMode.Edge;
            if(direction==0||!edge||random.NextDouble()<.2)
                direction=origin.X<bounds.Left+.5*w?1:-1;
            if(origin.X<bounds.Left+.13*w)direction=1;
            if(origin.X>bounds.Right-.13*w)direction=-1;
            double drop=bounds.Bottom-origin.Y;
            afoot=OnFoot&&edge&&drop<.4*size.Height;
            double stride=Math.Min(w,afoot?size.Width*(.9+random.NextDouble()*1.7):
                edge?300+random.NextDouble()*435:340+random.NextDouble()*650);
            if(OnFoot&&edge&&!afoot)stride=Math.Min(stride,.4*size.Width+.6*drop);
            double tx=Limit(origin.X+direction*stride,bounds.Left,bounds.Right);
            double ty=bounds.Bottom;
            if(!edge){
                double level=.07+random.NextDouble()*.86;
                if(Math.Abs(origin.Y-(bounds.Top+level*h))<h*.24)
                    level=origin.Y<bounds.Top+h*.5?.74:.21;
                ty=bounds.Top+h*level;
                ty=Limit(ty,origin.Y-650,origin.Y+650);
                ty=Limit(ty,bounds.Top,bounds.Bottom);
            }
            goal=new Point(tx,ty);
            double distance=(goal-start).Length;
            if(distance<3){delay=2;return;}
            if(afoot){
                Standing=true;cruise=.2*size.Width;
                duration=Math.Abs(tx-origin.X)/cruise+Ramp;elapsed=-.36;flying=true;
                return;
            }
            double rise=edge?Math.Min(34,distance*.075):Math.Min(154,distance*(.13+random.NextDouble()*.18));
            bow=-Math.Min(rise,Math.Max(0,Math.Min(origin.Y,ty)-bounds.Top));
            if(!edge&&-bow<.5*rise)bow=Math.Min(rise,Math.Max(0,bounds.Bottom-Math.Max(origin.Y,ty)));
            ripple=Math.Min(.22*Math.Abs(bow),edge?4:16);
            duration=Math.Max(1.25,distance/(edge?98+random.NextDouble()*24:122+random.NextDouble()*32));
            // The first wingbeat builds lift before the window moves.
            elapsed=-.36;flying=true;
        }
        internal Point Step(RoamMode mode,Rect work,Size size,Point at,double dt,bool blocked){
            if(mode==RoamMode.Stay){Reset(0);Standing=false;return at;}
            if(blocked){Pause();return at;}
            if(dt<=0||Double.IsNaN(dt)||dt>.30)return at;
            dt=Math.Min(.06,dt);
            Rect bounds=Bounds(work,size);
            if(flying&&(route!=mode||region!=bounds||(at-last).Length>2.3))Reset(.5);
            Paced=0;
            Standing=OnFoot&&mode==RoamMode.Edge&&(flying?afoot:Math.Abs(bounds.Bottom-at.Y)<1.5);
            if(delay>0){delay-=dt;return at;}
            if(!flying)Plan(mode,bounds,at,size);
            if(!flying)return at;
            elapsed=Math.Min(duration,elapsed+dt);
            if(afoot)return Walk(size.Width);
            if(elapsed<0){
                Departure=Ease((elapsed+.36)/.58);
                return at;
            }
            double u=elapsed/duration,s=Ease(u),arc=4*s*(1-s);
            var delta=goal-start;
            var p=start+delta*s;
            double wave=bow+ripple*Math.Sin(4*Math.PI*s);
            p.Y+=arc*wave;
            // Keep even the ends of a curved route off the taskbar, allowing
            // the starting point to be flush with a manually chosen edge.
            p.X=Limit(p.X,work.Left,Math.Max(work.Left,work.Right-size.Width));
            p.Y=Limit(p.Y,work.Top,Math.Max(work.Top,work.Bottom-size.Height));
            double ds=6*u*(1-u)/duration;
            double vx=delta.X*ds,vy=(delta.Y+4*(1-2*s)*wave+arc*ripple*4*Math.PI*Math.Cos(s*4*Math.PI))*ds;
            Speed=Limit(Math.Sqrt(vx*vx+vy*vy)/195,0,1);
            Side=Limit(vx/210,-1,1);Climb=Limit(-vy/145,-1,1);
            Departure=Ease(Math.Min(1,(elapsed+.36)/.58))*Ease(Limit((.76-elapsed)/.54,0,1));
            Arrival=Math.Sin(Math.PI*Math.Min(1,(duration-elapsed)/.67));
            last=p;
            if(elapsed>=duration)Reset(1.8+random.NextDouble()*(mode==RoamMode.Edge?4.2:5.6));
            return p;
        }
        // An even pace between a soft start and a soft stop, straight along the edge.
        const double Ramp=.5;
        Point Walk(double width){
            double e=elapsed,left=duration-e,far=Math.Abs(goal.X-start.X),way=Math.Sign(goal.X-start.X);
            var p=new Point(start.X,goal.Y);
            if(e<0)p.Y=start.Y+(goal.Y-start.Y)*Ease(1+e/.36);
            else{
                double gone=e<Ramp?cruise*e*e/(2*Ramp):left<Ramp?far-cruise*left*left/(2*Ramp):cruise*(e-Ramp/2);
                p.X+=way*gone;
                double v=cruise*Math.Min(1,Math.Min(e,left)/Ramp);
                Speed=Limit(v/195,0,1);Side=way*.8*v/cruise;
            }
            double paced=(p.X-last.X)/width;
            last=p;
            if(left<=0)Reset(1.8+random.NextDouble()*4.2);
            Paced=paced;
            return p;
        }
    }
    internal sealed partial class Chat
    {
        const string RoamKey="roaming-v1";
        readonly string roamKey;
        internal RoamMode WalkMode{get;private set;}
        internal event Action<RoamMode,bool,bool> RoamChanged;
        internal static RoamMode ReadRoam(string id){
            try{
                string saved=Notebook.LoadPrivate(id);
                return saved=="stay"?RoamMode.Stay:saved=="free"?RoamMode.Free:RoamMode.Edge;
            }catch(InvalidOperationException){return RoamMode.Stay;}
        }
        internal bool ApplyRoam(RoamMode mode,bool startNow){
            return ChangeRoam(mode,startNow,false);
        }
        internal void ReturnHome(){
            if(!ChangeRoam(RoamMode.Stay,false,true))SetStatus("定位置に戻せませんでした。保存先をご確認ください。",true);
        }
        internal bool ReadyToMove{get{return CanLink&&!inCall&&!Sync.Active;}}
        bool ChangeRoam(RoamMode mode,bool startNow,bool home){
            if(mode!=RoamMode.Stay&&!ReadyToMove)return false;
            try{Notebook.SavePrivate(roamKey,mode==RoamMode.Free?"free":mode==RoamMode.Stay?"stay":"edge");}
            catch(InvalidOperationException){return false;}
            WalkMode=mode;
            if(RoamChanged!=null)RoamChanged(mode,startNow,home);
            if(IsVisible&&CanLink&&!Sync.Active)SetStatus(home?"定位置に戻りました。":mode==RoamMode.Stay?"自動移動を止めました。":"会話を閉じたらお散歩します。");
            return true;
        }
    }
}
