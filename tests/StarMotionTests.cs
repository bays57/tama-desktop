using System;
using System.Windows;

namespace NagiDesk
{
    internal static class StarMotionTests
    {
        internal static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        [STAThread] static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string id="test-motion-"+Guid.NewGuid().ToString("N");
            Chat host=null;
            try{
                Check(Chat.Gesture("TAMAちょっと手を振って")=="wave","Windows speech alias");
                Check(Chat.Gesture("たま、手を振って！")=="wave"&&Chat.Gesture("おててふって")=="wave","wave");
                Check(Chat.Gesture("のびをして")=="stretch"&&Chat.Gesture("ぴょんと跳ねて")=="bounce","stretch and bounce");
                Check(Chat.Gesture("敵はジャンプして落ちる")==null&&Chat.Gesture("手を振って",true)==null,"only direct and only cloud");
                host=new Chat(delegate{},null,id);
                var desktop=new Desktop(host);
                desktop.CheckFrameClock();
                desktop.CheckTravel();
                desktop.CheckSnackMenu();
                desktop.CheckWheel();
                desktop.Close();
                foreach(var look in new[]{Look.Cloud,Look.Reo}){
                    new Familiar(look).CheckStar();
                    new Familiar(look).CheckFlight();
                    new Familiar(look).CheckFixedFacing();
                }
                Console.WriteLine("PASS: motion and idle clocks, hidden desktop position, hover/drag/menu/sleep/sync/dragon pauses, home, star gestures, rig and animated trim.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{
                if(host!=null)host.Finish();
                Notebook.SavePrivate(id,"");Notebook.SavePrivate(id+"-roam","");
                app.Shutdown();
            }
        }
    }
    internal sealed partial class Desktop
    {
        // Isolated layout, no tray icon or input devices.
        internal Desktop(Chat host){
            layoutPath=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"tama-wheel-"+Guid.NewGuid().ToString("N")+".txt");
            chat=host;actor=new Familiar();hint=new System.Windows.Controls.Border();
            Width=180;Height=214;Left=0;Top=0;
            var work=WorkArea(PetScreen());
            Left=work.Right-Width-13;Top=work.Bottom-Height-13;
            chat.RoamChanged+=SetRoam;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
        void SendPetWheel(int delta,Point local){
            var screen=pet.PointToScreen(local);
            int xy=(((int)Math.Round(screen.Y))<<16)|((int)Math.Round(screen.X)&65535);
            var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
            SendMessage(handle,WheelMessage,new IntPtr(delta<<16),new IntPtr(xy));
            UpdateLayout();
        }
        System.Windows.Controls.MenuItem SnackOffer(){
            foreach(var element in PetMenu().Items){
                var item=element as System.Windows.Controls.MenuItem;
                if(item!=null&&(string)item.Header=="おやつをあげる")return item;
            }
            return null;
        }
        internal void CheckSnackMenu(){
            Action<bool,string> check=StarMotionTests.Check;
            Motion("sleep");
            var offer=SnackOffer();
            check(offer!=null&&offer.IsEnabled,"star pet menu");
            offer.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            check(Eating&&mood=="idle"&&Mood=="snack"&&!SnackOffer().IsEnabled,"wake and feed");
            check(FrameInterval(20,false,false)==0,"smooth feeding");
            CheckHoverPause(new Point(-100000,-100000),"snack stops wandering");
            double first=snackAt;
            Motion("listen");Motion("think");Motion("speak");Motion("snack");
            check(Mood=="snack"&&snackAt==first,"speech and repeats keep the same snack");
            FinishSnack(first+Familiar.SnackDuration-.02);
            check(Eating,"finish the last beat");
            FinishSnack(first+Familiar.SnackDuration+.01);
            check(!Eating&&Mood=="speak"&&SnackOffer().IsEnabled,"return to live speech");
            Motion("snack");Motion("idle");
            check(Eating,"normal answer ending does not drop the snack");
            Motion("wave");
            check(!Eating&&Mood=="wave","explicit replacement");
            Motion("idle");chat.ApplyLook(Look.Dragon);Motion("snack");
            check(!Eating&&SnackOffer()==null,"no star cookie for dragon");
            chat.ApplyLook(Look.Reo);Motion("snack");
            check(Eating&&SnackOffer()!=null&&!SnackOffer().IsEnabled,"Reo eats too");
            Motion("wave");Motion("idle");
            chat.ApplyLook(Look.Cloud);
            Console.WriteLine("PASS: right-click feeding, live voice priority, no repeated start, sleep, travel and expiry.");
        }
        internal void CheckWheel(){
            Action<bool,string> check=StarMotionTests.Check;
            var area=WorkArea(PetScreen());
            preferredSize=Width=240;Height=Width+HintHeight;
            Left=area.Left+(area.Width-Width)/2;Top=area.Top+(area.Height-Height)/2;
            var point=new Point(60,180);
            double px=Left+point.X,py=Top+point.Y;
            check(ScrollPet(120,point)&&Width==260,"one notch");
            check(Math.Abs(Left+65-px)<.01&&Math.Abs(Top+195-py)<.01,"zoom anchor moved");
            check(homeX==1&&homeY==1&&saveAt>0,"resize during roaming changed home");
            ScrollPet(-240,point);check(Width==220,"multiple notches");
            for(int i=0;i<4;i++)ScrollPet(30,point);
            check(Width==240,"quarter notches");
            for(int i=0;i<120;i++)ScrollPet(-1,point);
            check(Width==220,"fine scroll");
            held=true;check(!ScrollPet(120,point),"held");held=false;
            menuOpen=true;check(!ScrollPet(120,point),"menu");menuOpen=false;
            check(!ScrollPet(120,new Point(10,-4))&&!ScrollPet(120,new Point(300,10))&&Width==220,"outside pet");
            ScrollPet(3001,point);check(Width==MaxSize,"max size");
            ScrollPet(-120,point);check(Width==MaxSize-20,"return from max");
            ScrollPet(-3001,point);check(Width==MinSize,"min size");
            ScrollPet(120,new Point(80,85));check(Width==MinSize+20,"return from min");
            // Deliver wheel messages only to a transparent, nonactivating
            // test window. The real cursor and other applications are untouched.
            WindowStyle=WindowStyle.None;AllowsTransparency=true;Opacity=0;
            ShowActivated=false;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;
            pet.Margin=new Thickness(0,HintHeight,0,0);Content=pet;
            SourceInitialized+=delegate{AttachWheel();};
            try{
                Show();UpdateLayout();
                double initial=Width;
                SendPetWheel(120,new Point(80,80));
                check(Width==initial+20&&!IsActive&&!ChatOpen,"inactive window wheel");
                SendPetWheel(-60,new Point(80,80));
                check(Width==initial+10,"native high-resolution wheel");
                SendPetWheel(120,new Point(40,-14));
                check(Width==initial+10,"wheel over hint");
                FlushLayout();preferredSize=StandardSize;ReadLayout();
                check(preferredSize==initial+10,"persisted wheel size");
                Console.WriteLine("PASS: native wheel, cursor anchor, fine and multi-notch input, bounds and persistence.");
            }finally{
                Hide();
                if(System.IO.File.Exists(layoutPath))System.IO.File.Delete(layoutPath);
            }
        }
        internal void CheckFrameClock(){
            Action<bool,string> check=StarMotionTests.Check;
            timer.Start();timer.Start();
            check(timer.Rendering&&!timer.Sleeping,"start composition clock");
            check(timer.AcceptFrame(10)&&!timer.AcceptFrame(10)&&timer.AcceptFrame(11),"one pose per frame");
            timer.SetInterval(FrameInterval(1,false,false));
            check(timer.Sleeping&&!timer.Rendering&&!timer.AcceptFrame(12),"idle releases composition callback");
            Motion("wave");
            check(!timer.Sleeping&&timer.Rendering&&FrameInterval(2,false,false)==0,"immediate gesture");
            Motion("idle");
            check(FrameInterval(2.1,false,false)==0&&FrameInterval(2.5,false,false)>0,"settle after motion");
            check(FrameInterval(4,true,false)==0&&FrameInterval(5,false,true)==0,"voice and gaze");
            Motion("sleep");
            check(FrameInterval(5.1,false,false)==155,"sleep interval");
            timer.Stop();Motion("wave");
            check(!timer.Rendering&&!timer.Sleeping,"parked clock stays off");
            timer.Start();check(timer.Rendering&&timer.AcceptFrame(10),"resume and reset timestamps");
            timer.Stop();Motion("idle");smoothUntil=0;
        }
        void CheckHoverPause(Point mouse,string label){
            var at=new Point(Left,Top);
            for(int i=0;i<110;i++){last+=.04;AdvanceRoam(mouse,last+.04);}
            StarMotionTests.Check(Left==at.X&&Top==at.Y&&!planner.Flying,label);
        }
        internal void CheckTravel(){
            Action<bool,string> check=StarMotionTests.Check;
            var far=new Point(-100000,-100000);
            var launch=new Point(Left,Top);
            for(int i=0;i<50;i++){last+=.04;AdvanceRoam(far,last+.04);}
            check(Left<launch.X-3&&planner.Flying,"desktop movement");
            check(FrameInterval(2,false,false)==0,"travel follows display cadence");
            CheckHoverPause(new Point(Left+80,Top+92),"hover");
            held=true;CheckHoverPause(far,"held");held=false;
            dragging=true;CheckHoverPause(far,"drag");dragging=false;
            menuOpen=true;CheckHoverPause(far,"menu");menuOpen=false;
            mood="sleep";CheckHoverPause(far,"sleep");mood="idle";
            chat.Sync.Preview();CheckHoverPause(far,"sync");chat.StopLink();
            chat.ApplyLook(Look.Dragon);CheckHoverPause(far,"dragon");chat.ApplyLook(Look.Cloud);
            check(saveAt==0&&homeX==1&&homeY==1,"movement wrote layout");
            chat.ApplyRoam(RoamMode.Stay,false);CheckHoverPause(far,"stop");
            check(chat.ApplyRoam(RoamMode.Free,true),"free mode");
            double oldTop=Top;
            for(int i=0;i<65;i++){last+=.04;AdvanceRoam(far,last+.04);}
            check(Top<oldTop-10,"free flight did not climb");
        }
    }
    internal sealed partial class Familiar
    {
        internal void CheckFixedFacing(){
            Action<bool,string> check=StarMotionTests.Check;
            // An old right-facing layout must be just as stable as the
            // default left-facing one, in both the panel and the live view.
            foreach(bool saved in new[]{false,true}){
                if(FacingRight!=saved)Mirror();
                foreach(double sign in new[]{1.0,-1.0,0.0,1.0}){
                    TravelPreview(Math.Abs(sign),sign,.4);
                    Animate(.3,0,0,"idle",.3);
                    check(FacingRight==saved&&viewSide.ScaleX==(saved?-1:1),"preview changed facing");
                    if((saved?-sign:sign)>0)
                        check(spin.Angle>6&&spin.Angle<8&&yaw>.12&&yaw<.15&&gazeX>4,"missing backward glance");
                    else
                        check(Math.Abs(spin.Angle)<2&&Math.Abs(yaw)<.08,"glance on forward or still pose");
                }
                TravelPreview(0,0,0);
                foreach(var mode in new[]{RoamMode.Edge,RoamMode.Free}){
                    var route=new RoamPlanner(17);
                    var size=new Size(253,253);
                    var work=new Rect(0,0,1300,900);
                    foreach(double start in new[]{12.0,1030.0}){
                        route.Reset(0);
                        var p=new Point(start,640);
                        for(int i=0;i<33;i++){
                            p=route.Step(mode,work,size,p,.04,false);
                            Travel(route,.04);
                            Animate(i*.04,0,0,"idle",i*.04);
                            check(FacingRight==saved&&viewSide.ScaleX==(saved?-1:1),"route flipped the pet");
                            double backwards=Math.Max(0,saved?-course:course);
                            check(Math.Abs(spin.Angle-7.1*backwards)<2&&Math.Abs(yaw-.135*backwards)<.08,
                                "glance did not track backward speed");
                        }
                        check(start<100?p.X>start+2:p.X<start-2,"no movement in requested direction");
                        bool retreat=(start<100)!=saved;
                        if(retreat)check(yaw>.025&&spin.Angle>1&&gazeX>0,"backing without looking");
                        else check(yaw<.01&&spin.Angle<1&&gazeX<0,"looking back during forward travel");
                        route.Pause();
                        for(int i=0;i<20;i++)Travel(route,.04);
                        check(FacingRight==saved&&flight<.01,"pause changed facing");
                        Animate(1.6,0,0,"idle",1.6);
                        check(Math.Abs(yaw)<.021&&Math.Abs(gazeX)<.01&&Math.Abs(spin.Angle)<1.61,"glance persisted at rest");
                    }
                }
            }
        }
        internal void CheckFlight(){
            Action<bool,string> check=StarMotionTests.Check;
            var route=new RoamPlanner(28);
            var work=new Rect(0,0,1300,900);
            var size=new Size(253,253);
            var p=new Point(13,640);
            bool left=false,right=false,climbing=false;
            double tipMin=1000,tipMax=-1000;
            for(int i=0;i<1300;i++){
                double t=i/30.0;
                var old=p;
                p=route.Step(RoamMode.Free,work,size,p,1.0/30,false);
                Travel(route,1.0/30);
                check(!FacingRight,"flight changed the saved orientation");
                left|=p.X<old.X-.2;right|=p.X>old.X+.2;
                if(i%4!=0)continue;
                Animate(t,1,-1,"idle",t);
                check(turnScale.ScaleX>.8,"flattened silhouette");
                if(Math.Abs(climb)>.6){
                    check(tip.Angle*climb<0&&pitch*climb<0,"nose points away from climb");
                    climbing|=climb>0;
                    double wingY=red?solar.TailTip.Y:FacePoint(992,112,0).Y;
                    tipMin=Math.Min(tipMin,wingY);tipMax=Math.Max(tipMax,wingY);
                }
                if(left&&right&&climbing&&tipMax-tipMin>37)break;
            }
            check(left&&right&&climbing&&tipMax-tipMin>37,"missing travel, climb or wingbeat");
            // A descending glide is less strenuous than a climbing stroke.
            TravelPreview(1,1,-1);Animate(1,0,0,"idle",1);
            double glide=wingLift;
            check(pitch>0&&tip.Angle>0,"nose must follow descent");
            TravelPreview(1,1,1);Animate(1,0,0,"idle",1);
            check(Math.Abs(wingLift)>Math.Abs(glide)*1.6,"wing drive does not match altitude change");
        }
        void CheckJewels()
        {
            Action<bool,string> check=StarMotionTests.Check;
            check(jewels!=null&&jewels.Length>0,"missing sculpted trim");
            Animate(.37,-.5,.2,"idle",0);
            var before=Array.ConvertAll(jewels,g=>g.Mesh.Positions);
            TravelPreview(.92,.85,.55);
            Animate(1.83,.7,-.4,"fly",1.25);
            double mostMotion=0,swing=0;
            for(int i=0;i<jewels.Length;i++){
                var g=jewels[i];
                check(root.Children.Contains(g.Model)&&g.Model.BackMaterial!=null&&
                    g.Mesh.TriangleIndices.Count>=3&&g.Mesh.Positions.Count==g.Anchors.Length,
                    "trim is not attached to the scene");
                var posed=g.Mesh.Positions;
                for(int j=0;j<g.Anchors.Length;j++){
                    var rest=g.Anchors[j];
                    var expected=Deform(Bind(rest.x,rest.y,rest.z));
                    double drift=(posed[j]-expected).LengthSquared;
                    if(IsPendant(ref rest))swing=Math.Max(swing,drift);
                    else check(drift<1e-8,"trim diverged from body deformation");
                    mostMotion=Math.Max(mostMotion,(posed[j]-before[i][j]).LengthSquared);
                }
            }
            check(swing>1&&swing<900,"pendant too stiff or detached");
            check(mostMotion>1,"trim remained rigid between idle and flight");
            TravelPreview(0,0,0);
        }
        internal void CheckStar(){
            Action<bool,string> check=StarMotionTests.Check;
            if(red){
                var before=solar.TailTip;
                Animate(1.2,0,0,"idle",1.2);
                check((before-solar.TailTip).Length>12,"moving solar tail");
            }else CheckJewels();
            int baseCount=root.Children.Count;
            Animate(.65,.1,.3,"wave",.65);
            check(red?solar.WaveAmount>.9:root.Children.Count==baseCount+1&&root.Children.Contains(raisedPaw.group),"visible paw");
            Animate(.75,0,0,"idle",.75);check(root.Children.Count==baseCount,"release paw");
            Animate(.7,0,0,"bounce",.7);check(lift.OffsetY>70,"jump apex");
            Animate(1.5,0,0,"stretch",1.5);check(close>.8&&extend>15,"stretch");
            TravelPreview(1,.92,.9);Animate(1.8,0,0,"idle",1.8);
            check(tip.Angle< -3&&spin.Angle>5&&spin.Angle<8&&!FacingRight,"backward glance and climb");
            TravelPreview(0,0,0);
            foreach(string mood in new[]{"wave","stretch","bounce","idle","happy","thinkpose","fly","voicing","sleep"}){
                for(int i=1;i<=45;i++){
                    Animate(.08*i,.4,-.2,mood,.08*i,mood=="voicing"?.55:-1);
                    if(red)check(root.Bounds.SizeX>700&&root.Bounds.SizeX<1710&&root.Bounds.SizeY<1710,"invalid solar geometry");
                    else foreach(var p in frame)
                        check(!Double.IsNaN(p.X+p.Y+p.Z)&&Math.Abs(p.X)<850&&Math.Abs(p.Y)<850,"invalid star geometry");
                }
            }
        }
    }
}
