using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NagiDesk
{
    // Exercise the commands without a microphone, AI connection, tray icon or visible windows.
    internal static class ReoGestureTests
    {
        sealed class Silent : IVoice
        {
            public double Mouth {get{return -1;}}
            public void ListenAuto(Action<string> recognized,Action<string> error){}
            public void Listen(Action<string> recognized,Action<string> error){}
            public void Speak(string text,Action finished,Action<string> error){}
            public void Stop(){}
            public void Dispose(){}
        }

        internal static void Check(bool ok,string test)
        {
            if(!ok)throw new InvalidOperationException("Reo gestures: "+test);
        }

        static void Commands()
        {
            var keys=new[]{"reoProud","reoHero","reoCross","reoRoar"};
            var lengths=new[]{2.9,3.1,3.3,2.8};
            var spoken=new[]{"れお、胸を張って！","ねえ、レオくん、ヒーローみたいに飛んでみて",
                "玲央、腕を組んでください","LEO、小さく吠えてほしい"};
            Check(keys.SequenceEqual(Familiar.ReoActs)&&Familiar.ReoNames.Length==keys.Length,"keys");
            for(int i=0;i<keys.Length;i++){
                Check(Familiar.ReoDuration(keys[i])==lengths[i]&&Familiar.ActDuration(keys[i])==lengths[i],"duration");
                foreach(string command in new[]{spoken[i],Familiar.ReoNames[i]}){
                    Check(Chat.Gesture(command,Look.Reo)==keys[i],command);
                    Check(Chat.Gesture(command)==null&&Chat.Gesture(command,true)==null&&Chat.Gesture(command,Look.Cloud)==null,
                        "only Reo: "+command);
                }
            }
            Check(Familiar.ReoDuration("fly")==0&&Familiar.ReoDuration(null)==0,"ordinary actions");
            Check(Chat.Gesture("手を振って",Look.Reo)=="wave"&&Chat.Gesture("飛んで",Look.Reo)=="fly"&&
                Chat.Gesture("おやつどうぞ",Look.Reo)=="snack","shared moves");
            foreach(string line in new[]{"敵が胸を張っている","ヒーロー飛びを実装して","腕組みしないで","小さな雄叫びが聞こえた","吠えて逃げた"})
                Check(Chat.Gesture(line,Look.Reo)==null,"discussion: "+line);
        }

        [STAThread]static int Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Chat chat=null;
            try{
                Commands();
                string mood=null;
                chat=new Chat(value=>mood=value,new Silent(),"test-gestures-"+Guid.NewGuid().ToString("N"));
                var pet=new Desktop(chat);
                chat.CheckReoCommands(pet,()=>mood);
                new Familiar(Look.Reo).CheckIdleCycle(true);
                new Familiar(Look.Cloud).CheckIdleCycle(false);
                Console.WriteLine("PASS: Reo gesture commands, demo, call captions, menu, duration and idle cycle.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{if(chat!=null)chat.Finish();app.Shutdown();}
        }
    }

    internal sealed partial class Chat
    {
        internal void CheckReoCommands(Desktop pet,Func<string> mood)
        {
            Action<bool,string> check=ReoGestureTests.Check;
            ProviderId=0;
            foreach(var look in new[]{Look.Reo,Look.Cloud,Look.Dragon}){
                SetAppearance(look);
                SetMode(0);
                bool reo=look==Look.Reo;
                pet.CheckReoMenu(reo);
                var buttons=lines.Children.OfType<UniformGrid>().SelectMany(group=>group.Children.OfType<Button>());
                for(int i=0;i<ReoExamples.Length;i++){
                    string act=Familiar.ReoActs[i],line=ReoExamples[i];
                    check(buttons.Any(button=>line.Equals(button.Content))==reo,"starter "+line);
                    check((Gesture(line,look)==act)==reo,"request "+line);
                    string tag="["+act+"]",reply=tag+" いいぞ。";
                    check(ExpressionHint.Contains(tag)==reo,"prompt "+act);
                    check((TakeExpression(ref reply)==act)==reo&&(reply=="いいぞ。")==reo,"expression "+act);
                }
                string old="[think] そうか。";
                check(TakeExpression(ref old)=="thinkpose"&&old=="そうか。","standard expressions");
                move("listen");
                LiveEvent("input","胸を張って");
                check(mood()=="listen","partial caption");
                LiveEvent("user","胸を張って");
                check(mood()==(reo?"reoProud":"listen"),"completed request");
                History.Clear();
            }
        }
    }

    internal sealed partial class Desktop
    {
        internal Desktop(Chat host){chat=host;}
        internal void CheckReoMenu(bool reo)
        {
            var menu=ActMenu();
            for(int i=0;i<Familiar.ReoActs.Length;i++){
                var item=menu.Items.OfType<MenuItem>().SingleOrDefault(entry=>Familiar.ReoNames[i].Equals(entry.Header));
                ReoGestureTests.Check((item!=null)==reo,"menu");
                Motion("nod");
                if(reo)item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                else Motion(Familiar.ReoActs[i]);
                ReoGestureTests.Check(Mood==(reo?Familiar.ReoActs[i]:"nod"),"menu routing");
                if(reo)ReoGestureTests.Check(Math.Abs(until-since-Familiar.ReoDuration(Mood))<1e-6,"pose expiry");
            }
        }
    }

    internal sealed partial class Familiar
    {
        internal void CheckIdleCycle(bool reo)
        {
            if(reo)CheckSolarGestures();
            double t=7;
            string[] acts=reo?IdleActs.Concat(ReoActs).ToArray():IdleActs;
            foreach(string act in acts.Concat(new[]{acts[0]})){
                Animate(t,0,0,"idle",t);
                ReoGestureTests.Check(autoAct==act&&started==t,"automatic "+act);
                t+=ActDuration(act)+.03;
                Animate(t,0,0,"idle",t);
                ReoGestureTests.Check(!InIdleGesture,"finished "+act);
                t+=20;
            }
        }
        void CheckSolarGestures()
        {
            Action<bool,string> check=ReoGestureTests.Check;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            int surfaces=root.Children.Count;
            var resting=front.TextureCoordinates;
            double maxEdge=0;
            foreach(var mood in ReoActs){
                for(int frameNo=0;frameNo<60;frameNo++){
                    double age=ActDuration(mood)*frameNo/60.0;
                    Animate(1+age,.22,-.25,mood,age);
                    check(root.Children.Count==surfaces&&front.Positions==face.Positions&&
                        face.Positions==back.Positions&&front.TextureCoordinates==face.TextureCoordinates,
                        "one continuous coat throughout "+mood);
                    var box=root.Bounds;
                    check(box.SizeZ>430&&box.SizeX>930&&box.SizeY>810,"volume in "+mood);
                    foreach(var corner in new[]{box.Location,box.Location+new System.Windows.Media.Media3D.Vector3D(box.SizeX,box.SizeY,box.SizeZ)})
                        maxEdge=Math.Max(maxEdge,Math.Max(Math.Abs(corner.X),Math.Abs(corner.Y)));
                    check(maxEdge<780,"motion bounds "+mood);
                }
                Animate(1.25,0,0,mood,1.25);
                var left=solar.Palm(0);var right=solar.Palm(1);
                if(mood=="reoHero")check(left.Y>0&&right.Y<0&&left.X< -460,"launch");
                if(mood=="reoCross")check(Math.Abs(left.X-right.X)<95&&right.Z>left.Z,"folding order");
                if(mood=="reoProud")check(right.X-left.X>390&&left.Y< -330,"wide stance");
                if(mood=="reoRoar")check(left.Y> -120&&right.Y> -150&&solar.Opening>.94,"cheeks and mouth");
                Animate(1.36,0,0,"voicing",.1,.23);
                check(head.Material==awake&&front.TextureCoordinates==resting,"release face and foot paint after "+mood);
                check(solar.Opening==.23&&solar.Palm(0).Y< -210,"gesture released for lip sync");
            }
            Console.WriteLine("Reo: 240 poses in "+watch.ElapsedMilliseconds+" ms, peak edge "+maxEdge.ToString("F1"));
        }
    }
}
