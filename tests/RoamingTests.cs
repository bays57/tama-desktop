using System;
using System.Windows;
using System.Windows.Controls;

namespace NagiDesk
{
    internal static class RoamingTests
    {
        internal static void Check(bool ok,string message){
            if(!ok)throw new Exception(message);
        }

        static void Route(RoamMode mode,Rect work,Size size,Point position,int seed){
            var plan=new RoamPlanner(seed);
            var bounds=RoamPlanner.Bounds(work,size);
            int landed=0;
            bool departure=false,arrival=false;
            Point start=position;
            for(int i=0;i<5000&&landed<4;i++){
                bool moving=plan.Flying;
                Point previous=position;
                position=plan.Step(mode,work,size,previous,.04,false);
                Check(work.Contains(new Rect(position,size)),"window or hint outside work area: "+position);
                Check((position-previous).Length<25,"discontinuous route");
                Check(plan.Speed>=0&&plan.Speed<=1&&Math.Abs(plan.Side)<=1&&Math.Abs(plan.Climb)<=1,"motion limits");
                Check(plan.Departure>=0&&plan.Departure<=1&&plan.Arrival>=0&&plan.Arrival<=1,"takeoff ramp");
                if(plan.Flying&&Math.Abs(position.X-previous.X)>.1)
                    Check(Math.Sign(plan.Side)==Math.Sign(position.X-previous.X),"velocity does not match direction");
                departure|=plan.Departure>.5;
                arrival|=plan.Arrival>.5;
                if(!moving||plan.Flying)continue;
                Check(departure&&arrival&&plan.Speed==0,"departure and landing");
                Check(Math.Abs(position.X-start.X)>2,"horizontal travel");
                if(mode==RoamMode.Edge)
                    Check(Math.Abs(position.Y-bounds.Bottom)<.001,"edge landing");
                else
                    Check(Math.Abs(position.Y-start.Y)>30&&position.Y<bounds.Bottom,"free flight changes altitude");
                start=position;
                departure=arrival=false;
                landed++;
            }
            Check(landed==4,"did not resume after resting");
        }

        static void Timing(){
            var plan=new RoamPlanner(23);
            var work=new Rect(-1680,-320,1660,990);
            var size=new Size(276,310);
            var p=new Point(-1180,180);
            Check(RoamPlanner.Near(p+new Vector(138,155),p,size)&&!RoamPlanner.Near(work.TopLeft,p,size),"cursor proximity");
            plan.Reset(.45);
            for(int i=0;i<8;i++)
                Check(plan.Step(RoamMode.Free,work,size,p,.05,false)==p&&!plan.Flying,"start delay");
            for(int i=0;i<20;i++)p=plan.Step(RoamMode.Free,work,size,p,.05,false);
            Check(plan.Flying&&plan.Speed>0,"did not take off");
            foreach(double dt in new[]{0,-.1,Double.NaN,Double.PositiveInfinity,.5,3600})
                Check(plan.Step(RoamMode.Free,work,size,p,dt,false)==p&&plan.Flying,"jump after stalled frame");
            var next=plan.Step(RoamMode.Free,work,size,p,.04,false);
            Check(next!=p&&(next-p).Length<25,"bad frame recovery");
            p=next;
            for(int i=0;i<90;i++)
                Check(plan.Step(RoamMode.Free,work,size,p,.05,true)==p&&!plan.Flying,"blocked");
            Check(plan.Speed==0&&plan.Side==0&&plan.Climb==0&&plan.Departure==0&&plan.Arrival==0,"stale travel pose");
            for(int i=0;i<14;i++)
                Check(plan.Step(RoamMode.Free,work,size,p,.05,false)==p,"resume grace period");
            for(int i=0;i<12;i++)p=plan.Step(RoamMode.Free,work,size,p,.05,false);
            Check(plan.Flying,"blocked indefinitely");
            for(int i=0;i<160;i++)
                Check(plan.Step(RoamMode.Stay,work,size,p,.05,false)==p&&!plan.Flying&&plan.Speed==0,"stay moved");

            p=plan.Step(RoamMode.Edge,work,size,p,.04,false);
            var dragged=new Point(-1320,-42);
            Check(plan.Flying&&plan.Step(RoamMode.Edge,work,size,dragged,.04,false)==dragged&&!plan.Flying,"drag snapback");
            plan.Reset(0);
            p=plan.Step(RoamMode.Edge,work,size,dragged,.04,false);
            work.Height-=80;
            Check(plan.Flying&&plan.Step(RoamMode.Edge,work,size,p,.04,false)==p&&!plan.Flying,"stale monitor bounds");
            plan.Reset(0);
            var tight=new Rect(dragged,size);
            Check(plan.Step(RoamMode.Free,tight,size,dragged,.04,false)==dragged&&!plan.Flying,"no space to move");
        }

        [STAThread]
        static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string id="test-roam-"+Guid.NewGuid().ToString("N");
            Chat host=null;
            try{
                foreach(var mode in new[]{RoamMode.Edge,RoamMode.Free}){
                    Route(mode,new Rect(-1920,-206,1880,1024),new Size(276,310),new Point(-1920,-206),42);
                    Route(mode,new Rect(68,32,1280,768),new Size(480,514),new Point(868,286),77);
                }
                Timing();
                host=new Chat(delegate{},null,id);
                Check(host.WalkMode==RoamMode.Edge&&!host.DragonLook,"new user defaults");
                host.TestRoamDialog(id);
                host.Finish();host=null;
                host=new Chat(delegate{},null,id);
                Check(host.WalkMode==RoamMode.Free,"free mode not restored");
                int count=0;
                host.RoamChanged+=delegate(RoamMode mode,bool start,bool home){
                    Check(mode==RoamMode.Stay&&!start&&home,"home callback");count++;
                };
                host.ReturnHome();
                Check(count==1&&host.WalkMode==RoamMode.Stay,"return home did not stop roaming");
                host.Finish();host=null;
                host=new Chat(delegate{},null,id);
                Check(host.WalkMode==RoamMode.Stay,"stay not restored");
                Check(host.ApplyRoam(RoamMode.Edge,true)&&Notebook.LoadPrivate(id+"-roam")=="edge","edge not saved");
                Console.WriteLine("PASS: roaming bounds, timing, pause, stay, dialog, callbacks and restoration.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{
                if(host!=null)host.Finish();
                Notebook.SavePrivate(id,"");
                Notebook.SavePrivate(id+"-roam","");
                app.Shutdown();
            }
        }
    }

    internal sealed partial class Chat
    {
        internal void TestRoamDialog(string id){
            Action<bool,string> check=RoamingTests.Check;
            check(roamKey==id+"-roam"&&appearanceKey==id,"fixture keys");
            int count=0;
            RoamChanged+=delegate(RoamMode mode,bool start,bool home){
                check(mode==RoamMode.Free&&start&&!home&&WalkMode==mode,"start callback");count++;
            };
            var cancel=new RoamDialog(this,WalkMode,false,true);
            cancel.TestChoice(RoamMode.Stay,false);
            check(!cancel.Accepted&&!cancel.Home&&WalkMode==RoamMode.Edge&&count==0,"cancel changed mode");
            check(Notebook.LoadPrivate(roamKey)=="","cancel wrote settings");
            var dialog=new RoamDialog(this,WalkMode,false,true);
            dialog.TestChoice(RoamMode.Free,true);
            check(dialog.Accepted&&!dialog.Home&&count==0,"premature callback");
            // OpenRoam commits its selection after the modal window closes.
            check(ApplyRoam(dialog.Selection,dialog.Selection!=RoamMode.Stay)&&count==1,"apply selection");
            check(Notebook.LoadPrivate(roamKey)=="free"&&Notebook.LoadPrivate(id)=="","isolated save");
            Sync.Preview();
            check(!ReadyToMove&&!ApplyRoam(RoamMode.Edge,true)&&count==1&&WalkMode==RoamMode.Free,"sync must block travel");
            StopLink();
            check(ReadyToMove,"silent sync preview still blocking");
        }

        sealed partial class RoamDialog
        {
            internal void TestChoice(RoamMode mode,bool confirm){
                RoamingTests.Check(!IsVisible&&Selection==RoamMode.Edge,"initial selection");
                options[Index(mode)].IsChecked=true;
                RoamingTests.Check(Selection==mode&&!Accepted,"option event");
                if(confirm)apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else Close();
            }
        }
    }
}
