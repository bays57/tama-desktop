using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal static class AppearanceTests
    {
        internal static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
        [STAThread]
        static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string id="test-appearance-"+Guid.NewGuid().ToString("N");
            Chat host=null;
            try{
                host=new Chat(delegate{},null,id);
                Check(!host.DragonLook,"new user");
                host.TestAppearance(true);host.Finish();
                host=new Chat(delegate{},null,id);
                Check(host.DragonLook,"restored dragon");
                host.TestAppearance(false);host.Finish();
                host=new Chat(delegate{},null,id);
                Check(!host.DragonLook,"restored original");
                using(var tray=AppIcon.Tray())Check(tray.Width>=16&&tray.Width==tray.Height,"tray icon");
                var pet=new Familiar(true);
                pet.CheckDragonRig();
                Console.WriteLine("PASS: switch, cancel, restore, persona, draft/history/voice isolation, app icon, mirror and dragon rig.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{Notebook.SavePrivate(id,"");if(host!=null)host.Finish();app.Shutdown();}
        }
    }
    internal sealed partial class Chat
    {
        internal void TestAppearance(bool dragon){
            Action<bool,string> check=AppearanceTests.Check;
            provider.SelectedIndex=3;
            var voiceBefore=chosenStyle;
            string previous=persona,lookBefore=LookName;
            entry.Text="今の案をメモする";
            History.Add("質問");History.Add("答え");
            int callbacks=0;
            LookChanged+=value=>{check(value==dragon,"callback");callbacks++;};
            var cancel=new LookDialog(this,true);
            cancel.Choose(dragon,false);
            check(callbacks==0&&DragonLook!=dragon&&LookName==lookBefore&&persona==previous,"cancel");
            var apply=new LookDialog(this,true);
            apply.Choose(dragon,true);
            check(DragonLook==dragon&&callbacks==1&&LookName!=lookBefore,"apply");
            check(appIcon.Source==AppIcon.Picture,"the app icon is not a look");
            check(persona.Contains("青晶の竜")==dragon&&persona.Contains("星雲の子")!=dragon,"new appearance");
            check(persona.Contains("「僕」")&&persona.Contains("ゲーム")&&persona.Contains("真顔で冗談"),"same character");
            check(History.Count==2&&History[0]=="質問"&&entry.Text=="今の案をメモする"&&voiceBefore==chosenStyle,"keep current conversation");
            check(ApplyLook(dragon)&&callbacks==1,"idempotent");
        }
        sealed partial class LookDialog
        {
            internal void Choose(bool dragon,bool commit){
                options[dragon?1:0].IsChecked=true;
                if(commit)apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));else Close();
            }
        }
    }
    internal sealed partial class Familiar
    {
        internal void CheckDragonRig(){
            Action<bool,string> check=AppearanceTests.Check;
            check(dragon&&bones.Length>5000&&front.TriangleIndices.Count>10000&&back.TriangleIndices.Count>10000,"3D volume");
            check(!root.Children.Contains(head),"no implicit stray triangles");
            check(Artwork("",true)!=Artwork("",false),"unique textures");
            int index=Array.FindIndex(bones,b=>b.lip>.65);
            check(index>=0,"jaw binding");
            Animate(.15,.1,.1,"speak",.2,.9);
            var jaw=frame[index];
            Animate(.15,.1,.1,"speak",.2,.1);
            check(jaw.Y<frame[index].Y-9,"jaw follows amplitude");
            Mirror();check(mirror,"mirror");
            var timer=Stopwatch.StartNew();
            foreach(string mood in new[]{"idle","happy","voicing","speak","sleep","thinkpose","listen","nod","fly","spin"}){
                for(int i=1;i<=8;i++)Animate(i*.27,-.5,.5,mood,i*.19,mood=="voicing"?i*.1:-1);
                foreach(var p in frame)check(!Double.IsNaN(p.X+p.Y+p.Z)&&Math.Abs(p.X)<1600&&Math.Abs(p.Y)<1600,"finite pose");
            }
            Console.WriteLine("80 poses + coordinate validation in "+timer.ElapsedMilliseconds+" ms.");
        }
    }
}
