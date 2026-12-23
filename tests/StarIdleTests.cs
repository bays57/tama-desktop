using System;
using System.Windows;
namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        static void Verify(bool valid,string message){
            if(!valid)throw new InvalidOperationException("Idle: "+message);
        }
        void CheckForepaw(){
            if(red){
                Animate(.7,0,0,"wave",.7);
                Verify(solar.WaveAmount>.9&&raisedPaw==null,"solar form of Reo raises its own articulated paw");
                Animate(.9,0,0,"voicing",.1);
                Verify(solar.WaveAmount==0,"interrupted wave releases the paw");
                return;
            }
            var original=front.TextureCoordinates;
            int count=root.Children.Count;
            const double end=2.50;
            foreach(double age in new[]{.06,.2,.36,.77,1.2,end-.31,end-.06}){
                Animate(age,0,0,"wave",age);
                Verify(root.Children.Count==count+1&&root.Children.Contains(raisedPaw.group),"one raised arm");
                Verify(front.TextureCoordinates!=original&&face.TextureCoordinates==original,"protect facial art");
                int checkedPads=0;
                for(int i=0;i<bones.Length;i++){
                    var b=bones[i];
                    if(b.x<381||b.x>453||b.y<924)continue;
                    checkedPads++;
                    var uv=front.TextureCoordinates[i];
                    Verify(uv.Y*1254<917,"painted toe pads still visible");
                    if(age>.7&&age<1.3)
                        Verify(627-frame[i].Y<927,"resting paw still protrudes");
                }
                Verify(checkedPads>0,"missing forepaw vertices");
            }
            Animate(end,0,0,"wave",end);
            Verify(front.TextureCoordinates==original&&root.Children.Count==count,"return to resting paw");
            Animate(.5,0,0,"wave",.5);
            Animate(.6,0,0,"voicing",.1);
            Verify(front.TextureCoordinates==original&&pawLift==0&&root.Children.Count==count,"interrupted gesture");
        }

        internal void CheckSnack(){
            var normal=root.Children.Count;
            Verify(snack==null&&!snackVisible,"lazy snack");
            Animate(.3,0,0,"snack",.3);
            var props=snack;
            var plate=(System.Windows.Media.Media3D.Model3DGroup)snack.Scene.Children[0];
            var whole=plate.Children[0];
            Verify(snackVisible&&whole.IsFrozen&&root.Children.Count==normal+1,"one cookie");
            Animate(1.1,0,0,"snack",1.1);
            Verify(open>.9&&gazeY>0,"looking down and opening mouth");
            Animate(1.5,0,0,"snack",1.5);
            Verify(plate.Children.Count==1&&plate.Children[0]!=whole&&close>.9&&munch>0,"bite and chew");
            Animate(2.65,0,0,"snack",2.65,.67);
            Verify(plate.Children.Count==0&&munch>0&&open==.67,"swallow with voice");
            Animate(3.5,0,0,"snack",3.5);
            Verify(joy>.9&&lift.OffsetY>36,"happy hop");
            double lip=red?solar.Opening:FacePoint(362,661,0).Y;
            Animate(3.5,0,0,"snack",3.5,.99);
            Verify(open==0&&(red?solar.Opening>lip+.25:FacePoint(362,661,0).Y<lip-6),"move smiling lip without a second mouth");
            Animate(5,0,0,"idle",.3);
            Verify(!snackVisible&&munch==0&&smileMouth==0&&root.Children.Count==normal,"natural cleanup");
            Animate(6,.8,-1,"snack",.7);
            Verify(snack==props&&plate.Children.Count==1&&plate.Children[0]==whole,"reuse and reset");
            Animate(6.2,0,0,"snack",1.5);
            Animate(6.3,0,0,"sleep",0);
            Verify(!snackVisible&&munch==0&&root.Children.Count==normal,"no leftover crumbs on interruption");
            Console.WriteLine("PASS: cookie, two bites, chewing, smile, lip sync, reuse and cleanup.");
        }
        internal void CheckRepertoire(){
            int count=root.Children.Count;
            Verify(Chat.Gesture("たま、星を追いかけて。")=="stargaze"&&Chat.Gesture("たま、手を振って")=="wave"
                &&Chat.Gesture("あくびして")=="yawn"&&Chat.Gesture("くしゃみして")=="sneeze","request");
            Verify(Chat.Gesture("たま、ほっぺをこすって")==null&&Chat.Gesture("頬をこすってみて")==null
                &&ActDuration("wash")==0&&Array.IndexOf(IdleNames,"ほっぺをこする")<0,"removed cheek rub");
            Verify(IdleActs.Length==3&&IdleActs.Length==IdleNames.Length&&IdleActs.Length==Lengths.Length,"idle menu");
            Verify(Chat.Gesture("あくびして",true)==null&&Chat.Gesture("仲間がくしゃみして逃げる")==null,"avoid false positives");
            CheckForepaw();
            Animate(7,0,0,"idle",7);
            Verify(InIdleGesture&&root.Children.Contains(motes),"automatic star");
            Animate(7.8,0,0,"voicing",.3,.6);
            Verify(!InIdleGesture&&root.Children.Count==count&&open==.6,"voice priority");
            TravelPreview(1,1,1);Animate(32,0,0,"idle",8);
            Verify(!InIdleGesture,"never interrupt travel");
            TravelPreview(0,0,0);
            Animate(35,0,0,"idle",11);Animate(36.7,0,0,"idle",12.7);
            Verify(autoAct=="yawn"&&root.Children.Count==count&&open>.85&&close>.9,"automatic yawn");
            Animate(39.3,0,0,"idle",15.3);
            Verify(!InIdleGesture&&root.Children.Count==count,"cleanup");
            Animate(40,0,0,"yawn",1.7);
            Verify(open>.85&&close>.9,"yawn expression");
            Animate(41,0,0,"sneeze",1.46);
            Verify(close>.9&&turnScale.ScaleY<.97,"sneeze");
            foreach(string act in IdleActs){
                for(double age=0;age<ActDuration(act);age+=.15){
                    Animate(100+age,0,0,act,age);
                    if(red)Verify(root.Bounds.SizeX>700&&root.Bounds.SizeX<1710&&root.Bounds.SizeY<1710,"Reo pose extents");
                    else foreach(var p in frame)Verify(!Double.IsNaN(p.X+p.Y+p.Z)&&Math.Abs(p.X)<850&&Math.Abs(p.Y)<850,"pose extents");
                }
                Animate(105,0,0,"listen",0);
                Verify(root.Children.Count==count,"end of "+act);
            }
        }
    }
    internal static class StarIdleTests
    {
        [STAThread]static void Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            foreach(var look in new[]{Look.Cloud,Look.Reo}){
                new Familiar(look).CheckRepertoire();
                new Familiar(look).CheckSnack();
            }
            app.Shutdown();
            Console.WriteLine("PASS: three idle gestures, wave, timed playback and cleanup, flight and voice priority.");
        }
    }
}
