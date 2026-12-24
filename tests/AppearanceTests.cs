using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
                Check(host.Body==Look.Cloud,"new user");
                host.TestAppearance(Look.Dragon);host.Finish();
                host=new Chat(delegate{},null,id);
                Check(host.Body==Look.Dragon&&host.DragonLook,"restored dragon");
                host.TestAppearance(Look.Cloud);host.Finish();
                host=new Chat(delegate{},null,id);
                Check(host.Body==Look.Cloud,"restored original");
                host.TestCharacter();host.Finish();
                host=new Chat(delegate{},null,id);
                Check(host.Body==Look.Reo&&host.Title=="れおと話す","restored Reo");
                foreach(var look in Look.All)using(var tray=AppIcon.For(look).Tray())Check(tray.Width>=16&&tray.Width==tray.Height,"tray icon");
                // Frames of another size or kind would get dark edges.
                var frames=((BitmapFrame)AppIcon.Reo.Window()).Decoder.Frames;
                Check(frames.Count==2&&frames[0].PixelWidth==System.Windows.Forms.SystemInformation.IconSize.Width&&
                    frames[1].PixelWidth==System.Windows.Forms.SystemInformation.SmallIconSize.Width&&
                    frames[0].Format==PixelFormats.Bgra32&&frames[1].Format==PixelFormats.Bgra32,"window icon");
                var pet=new Familiar(Look.Dragon);
                pet.CheckDragonRig();
                new Familiar(Look.Reo).CheckSolarReo();
                Console.WriteLine("PASS: switch, cancel, restore, persona, draft/history/voice isolation, app icon, mirror and dragon rig, Reo as another character.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{Notebook.SavePrivate(id,"");if(host!=null)host.Finish();app.Shutdown();}
        }
    }
    internal sealed partial class Chat
    {
        internal void TestAppearance(Look look){
            bool dragon=look==Look.Dragon;
            Action<bool,string> check=AppearanceTests.Check;
            ProviderId=3;
            var voiceBefore=chosenStyle;
            var before=Body;string previous=persona;
            entry.Text="今の案をメモする";
            History.Add("質問");History.Add("答え");
            int callbacks=0;
            LookChanged+=value=>{check(value==look,"callback");callbacks++;};
            var cancel=new LookDialog(this,true);
            cancel.Choose(look,false);
            check(callbacks==0&&Body==before&&persona==previous,"cancel");
            var apply=new LookDialog(this,true);
            apply.Choose(look,true);
            check(Body==look&&callbacks==1&&Title=="たまと話す","apply");
            check(appIcon.Source==AppIcon.Tama.Picture&&Icon==null,"one icon for both bodies");
            check(persona.Contains("青晶の竜")==dragon&&persona.Contains("星雲の子")!=dragon,"new appearance");
            check(persona.Contains("「僕」")&&persona.Contains("ゲーム")&&persona.Contains("真顔で冗談"),"same character");
            check(History.Count==2&&History[0]=="質問"&&entry.Text=="今の案をメモする"&&voiceBefore==chosenStyle,"keep current conversation");
            check(ApplyLook(look)&&callbacks==1,"idempotent");
        }
        // れお is not another body of たま but someone else.
        internal void TestCharacter(){
            Action<bool,string> check=AppearanceTests.Check;
            string tama=persona;
            int callbacks=0;
            History.Add("質問");History.Add("答え");
            entry.Text="今の案をメモする";
            LookChanged+=delegate{callbacks++;};
            check(Array.TrueForAll(Look.All,look=>Look.Find(look.Id)==look)&&Look.Find("")==Look.Cloud&&Look.Find("gone")==Look.Cloud,"stored names");

            pending=new System.Threading.CancellationTokenSource();
            var refused=new LookDialog(this,true);
            refused.Choose(Look.Reo,true);
            check(Body==Look.Cloud&&callbacks==0&&refused.Explains("返事、通話、画面の共有が終わってから"),"no change of speaker in the middle of a reply");
            check(ApplyLook(Look.Dragon)&&ApplyLook(Look.Cloud)&&callbacks==2,"Tama may change bodies at any time");
            pending.Dispose();pending=null;
            inCall=true;check(!ApplyLook(Look.Reo),"nor in a call");inCall=false;
            watch=new GameWatch("sample",false,0,()=>true,()=>true,()=>null,null);
            check(!ApplyLook(Look.Reo)&&persona==tama,"nor while a screen is shared");watch=null;

            refused.Choose(Look.Reo,true);
            check(Body==Look.Reo&&!DragonLook&&callbacks==3&&status.Text.Contains("性格"),"the same dialog works later");
            check(Title=="れおと話す"&&nameplate.Text=="れお"&&placeholder.Text=="れおと話す…","name in the window");
            check(appIcon.Source==AppIcon.Reo.Picture&&Icon!=null,"an icon of its own");
            check(persona.Contains("「れお」")&&persona.Contains("「俺」")&&persona.Contains("忖度しない")&&!persona.Contains("僕")&&
                !persona.Contains("青晶の竜"),"a persona of its own");
            check(History.Count==2&&History[1]=="答え"&&entry.Text=="今の案をメモする","one conversation");
            check(ApplyLook(Look.Dragon)&&Title=="たまと話す"&&persona.Contains("青晶の竜")&&status.Text.Contains("たまに戻りました"),"back as the other body");
            check(ApplyLook(Look.Cloud)&&persona==tama&&nameplate.Text=="たま"&&placeholder.Text=="たまと話す…"&&
                appIcon.Source==AppIcon.Tama.Picture&&Icon==null,"Tama is unchanged");
            check(ApplyLook(Look.Reo),"Reo again");
        }
        sealed partial class LookDialog
        {
            internal void Choose(Look look,bool commit){
                options[Array.IndexOf(Look.All,look)].IsChecked=true;
                if(commit)apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));else Close();
            }
            internal bool Explains(string text){return message.Visibility==Visibility.Visible&&message.Text.Contains(text);}
        }
    }
    internal sealed partial class Familiar
    {
        internal void CheckDragonRig(){
            Action<bool,string> check=AppearanceTests.Check;
            check(dragon&&bones.Length>5000&&front.TriangleIndices.Count>10000&&back.TriangleIndices.Count>10000,"3D volume");
            check(!root.Children.Contains(head),"no implicit stray triangles");
            check(Artwork("",Look.Dragon)!=Artwork("",Look.Cloud),"unique textures");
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
        // Mouth and gesture meshes can stay attached with empty positions.
        // Descend into groups too, where the old floating eyes were mounted.
        int CheckReoIdleSurfaces(Model3D model){
            var group=model as Model3DGroup;
            if(group!=null){
                int count=0;
                foreach(var child in group.Children)count+=CheckReoIdleSurfaces(child);
                return count;
            }
            var part=model as GeometryModel3D;
            if(part==null||part.Geometry==null||(part.Material==null&&part.BackMaterial==null))return 0;
            var mesh=part.Geometry as MeshGeometry3D;
            if(mesh!=null&&mesh.Positions.Count==0)return 0;
            AppearanceTests.Check(mesh==front||mesh==back||part==head,"no separate eye or other floating mesh on idle Reo");
            return 1;
        }
        internal void CheckSolarReo(){
            Action<bool,string> check=AppearanceTests.Check;
            check(red&&solar!=null&&bones!=null&&bones.Length>0&&jewels==null,"solar gestures on the shared body rig");
            check(head!=null&&head.Geometry==face&&root.Children.Contains(head)&&face.TriangleIndices.Count>0&&
                front.TriangleIndices.Count>0&&back.TriangleIndices.Count>0&&
                face.TextureCoordinates.Count==bones.Length&&face.TextureCoordinates==front.TextureCoordinates,
                "Reo's expression occupies a textured region of the body");
            check(awake!=null&&rest!=null&&smiling!=null&&awake!=rest&&awake!=smiling&&rest!=smiling,"distinct Reo expressions");
            Action<Material,string> checkFace=delegate(Material expected,string pose){
                check(front.Positions.Count==bones.Length&&face.Positions==front.Positions&&back.Positions==front.Positions,
                    "Reo shares deformed vertices during "+pose);
                check(head.Material==expected,"Reo face material during "+pose);
            };
            var icon=Portrait(Look.Reo);
            check(icon!=Portrait(Look.Cloud)&&icon!=Portrait(Look.Reo,true)&&icon.IsFrozen,"individual settings portraits");
            var pixels=new byte[icon.PixelWidth*icon.PixelHeight*4];
            icon.CopyPixels(pixels,icon.PixelWidth*4,0);
            int warm=0,midnight=0;
            for(int i=0;i<pixels.Length;i+=4){
                if(pixels[i+3]<200)continue;
                if(pixels[i+2]>210&&pixels[i]<100)warm++;
                if(pixels[i]>pixels[i+2]+40)midnight++;
            }
            check(warm>400&&midnight>500,"warm sun and starry body");
            Animate(.15,.1,.1,"idle",.2);
            checkFace(awake,"idle");
            check(CheckReoIdleSurfaces(root)==3,"idle Reo has only the front, face and back");
            check(solar.Opening<.01,"closed");
            Animate(.75,.1,.1,"sleep",1.2);
            checkFace(rest,"sleep");
            Animate(1.37,.1,.1,"happy",1.08);
            checkFace(smiling,"smile");
            Animate(1.6,.1,.1,"speak",.2,.9);
            checkFace(awake,"speech");
            check(solar.Opening>.85,"lip sync");
            Animate(1.9,.1,.1,"idle",.2);
            checkFace(awake,"return to idle");
            check(CheckReoIdleSurfaces(root)==3,"mouth meshes clear after speech");
            check(solar.Opening<.01,"closed again");
        }
    }
}
