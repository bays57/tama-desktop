using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Draw=System.Drawing;

namespace NagiDesk
{
    // Temporary: pictures of this build on a real Windows PC, for a look at it before it replaces an older one.
    // Not part of the app. pc-look.ps1 builds it from a copy that keeps its saved data next to that copy.
    // No microphone, no Codex. The windows stay outside the screen and do not take the focus.
    internal static class PcLook
    {
        static int failures;
        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding=new UTF8Encoding(false);
            string folder=args.Length>0?args[0]:Environment.GetEnvironmentVariable("TAMA_LOOK");
            var limit=new Thread(delegate(){Thread.Sleep(90000);Console.WriteLine("FAILED  it did not end in 90 seconds");Environment.Exit(3);});
            limit.IsBackground=true;limit.Start();
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.DispatcherUnhandledException+=delegate(object o,DispatcherUnhandledExceptionEventArgs e){Failed("in the background",e.Exception);e.Handled=true;};
            Step("faces",delegate{Faces(Path.Combine(folder,"1-faces.png"));});
            Step("windows",delegate{Chat.LookShots(folder+"\\");});
            Step("icon",delegate{Icon(Path.Combine(folder,"7-icon.png"));});
            Step("a real start",delegate{new Desktop().LookRun(folder+"\\");});
            Console.WriteLine(failures==0?"PASS":"FAILED "+failures);
            return failures==0?0:1;
        }
        static void Failed(string name,Exception e){failures++;Console.WriteLine("FAILED  "+name+"\n"+e);}
        static void Step(string name,Action work)
        {
            try{work();Console.WriteLine("ok      "+name);}catch(Exception e){Failed(name,e);}
        }
        internal static void Expect(bool good,string what)
        {
            Console.WriteLine((good?"ok      ":"FAILED  ")+what);if(!good)failures++;
        }
        internal static void Wait(double seconds)
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(seconds)};
            timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);
        }
        // What a window shows, at the 150 % of this display, on a plain desk.
        internal static void Shot(FrameworkElement view,double width,double height,string path)
        {
            var image=new RenderTargetBitmap((int)Math.Ceiling(width*1.5),(int)Math.Ceiling(height*1.5),144,144,PixelFormats.Pbgra32);
            var desk=new DrawingVisual();
            using(var g=desk.RenderOpen())g.DrawRectangle(Chat.B("#6F86A6"),null,new Rect(0,0,width,height));
            image.Render(desk);image.Render(view);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var file=File.Create(path))png.Save(file);
        }
        static void Faces(string path)
        {
            string[] moods={"idle","happy","thinkpose","sleep","speak","voicing","listen","wave"};
            double[] ages={1.2,1.37,1.08,1.08,.5,1.2,1,1.3};
            double[] mouths={-1,-1,-1,-1,.45,.95,-1,-1};
            const int cell=330;
            var board=new Canvas{Width=cell*4,Height=cell*4};
            for(int i=0;i<16;i++){
                int k=i%8;var look=i<8?Look.Reo:Look.Cloud;
                var pet=new Familiar(look){Width=cell-14,Height=cell-14};
                // Fractions of a second before, so that springs are in place.
                for(double t=ages[k]-.2;t<ages[k];t+=.05)pet.Animate(t+.3,.05,0,moods[k],t,mouths[k]);
                pet.Animate(ages[k]+.3,.05,0,moods[k],ages[k],mouths[k]);
                var tile=new Grid{Width=cell,Height=cell,ClipToBounds=true,Background=Chat.B(i%2==0?"#28324A":"#F4F2EC")};
                tile.Children.Add(pet);Canvas.SetLeft(tile,k%4*cell);Canvas.SetTop(tile,i/4*cell);board.Children.Add(tile);
            }
            Preview.Render(board,cell*4,cell*4,path,1);
        }
        // What Windows draws for the tray, the taskbar and a large icon, four times enlarged on a dark and a light bar.
        static void Icon(string path)
        {
            int tray=System.Windows.Forms.SystemInformation.SmallIconSize.Width;
            Console.WriteLine("        tray icon "+tray+" px, display scale "+(tray*100/16)+" %");
            using(var sheet=new Draw.Bitmap(960,440))
            using(var g=Draw.Graphics.FromImage(sheet)){
                g.InterpolationMode=Draw.Drawing2D.InterpolationMode.NearestNeighbor;g.PixelOffsetMode=Draw.Drawing2D.PixelOffsetMode.Half;
                var dark=Draw.Color.FromArgb(32,32,32);var light=Draw.Color.FromArgb(238,241,247);
                g.Clear(dark);using(var fill=new Draw.SolidBrush(light))g.FillRectangle(fill,0,220,960,220);
                int x=20;
                foreach(int size in new[]{tray,tray*3/2,48,0}){
                    // 0: the one that Explorer finds in the program file.
                    using(var icon=size==0?Draw.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location):Frame(size)){
                        Console.WriteLine("        "+(size==0?"program file":"asked for "+size+" px")+", got "+icon.Width+" px");
                        for(int row=0;row<2;row++)using(var picture=new Draw.Bitmap(icon.Width,icon.Height)){
                            using(var h=Draw.Graphics.FromImage(picture)){h.Clear(row==0?dark:light);h.DrawIcon(icon,new Draw.Rectangle(0,0,icon.Width,icon.Height));}
                            g.DrawImage(picture,x,14+220*row,icon.Width*4,icon.Height*4);
                        }
                        x+=icon.Width*4+40;
                    }
                }
                sheet.Save(path,Draw.Imaging.ImageFormat.Png);
            }
        }
        static Draw.Icon Frame(int size)
        {
            using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("Tama.ico"))return new Draw.Icon(file,size,size);
        }
    }
    internal sealed partial class Chat
    {
        static Chat LookAs(Look look,int connection)
        {
            var chat=new Chat(delegate{},null,"look-"+Guid.NewGuid().ToString("N"));
            chat.ProviderId=connection;chat.ApplyLook(look);return chat;
        }
        void LookSnap(string path)
        {
            Controls();RenderHistory();
            var root=(FrameworkElement)Content;Content=null;
            var desk=new Grid{Background=B("#CBD3E2")};TextElement.SetFontFamily(desk,Face);TextElement.SetFontSize(desk,13);desk.Children.Add(root);
            Preview.Render(desk,(int)Width,(int)Height,path,1.5);Finish();
        }
        internal static void LookShots(string p)
        {
            var c=LookAs(Look.Reo,0);
            c.History.Add("敵を10倍に増やしたら面白くなるよね？");c.History.Add(Look.Reo.Sign("ならねえよ。まず敵の種類を増やせ。"));
            c.LookSnap(p+"3-chat-reo.png");
            c=LookAs(Look.Cloud,6);PcLook.Expect(c.ProviderId==6,"Claude Opus 5.6 is chosen: "+((Connection)c.provider.SelectedItem).Name);
            c.LookSnap(p+"4-chat-opus.png");
            c=LookAs(Look.Reo,0);c.OpenLooks(p+"2-looks.png");c.Finish();
        }
        internal void LookCall(bool on,bool shared)
        {
            if(on){++session;inCall=handsFree=listening=micReady=true;}
            watch=shared?new GameWatch("Sample",false,60,()=>true,()=>true,()=>null,null):null;Controls();
        }
        internal string LookNames(){return "name "+Body.Who+", entry "+placeholder.Text;}
    }
    internal sealed partial class Desktop
    {
        void LookShot(string path){PcLook.Shot((FrameworkElement)Content,ActualWidth,ActualHeight,path);}
        void LookTexts(string when)
        {
            var line=new StringBuilder("        "+when+": "+chat.LookNames()+"\n          right click");
            foreach(object item in PetMenu().Items){var entry=item as MenuItem;if(entry!=null)line.Append(" / "+entry.Header);}
            line.Append("\n          tray");
            // As if it was opened, which brings its texts up to date.
            typeof(System.Windows.Forms.ToolStripDropDown).GetMethod("OnOpening",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(tray.ContextMenuStrip,new object[]{new System.ComponentModel.CancelEventArgs()});
            foreach(System.Windows.Forms.ToolStripItem item in tray.ContextMenuStrip.Items)if(item.Text.Length>0&&item.Available)line.Append(" / "+item.Text);
            menuOpen=false;
            line.Append("\n          tray hint "+tray.Text+"\n          label "+(hint.Visibility==Visibility.Visible?((TextBlock)hint.Child).Text:"(hidden)"));
            Console.WriteLine(line);
        }
        internal void LookRun(string p)
        {
            Show();Left=-6000;PcLook.Wait(1.5);
            PcLook.Expect(IsVisible,"the pet is there");LookShot(p+"5-pet.png");LookTexts("Tama");
            PcLook.Expect(chat.ApplyLook(Look.Reo),"changes to Reo");PcLook.Wait(1.2);LookShot(p+"5-pet-reo.png");LookTexts("Reo");
            // The chat window as a real one, closed again during a call that is only pretended: no microphone.
            chat.ShowActivated=false;chat.WindowStartupLocation=WindowStartupLocation.Manual;chat.Left=-6000;chat.Top=100;chat.Show();PcLook.Wait(.8);
            PcLook.Expect(ChatOpen,"the chat window is open");
            chat.LookCall(true,false);PcLook.Wait(.4);
            CloseChat();PcLook.Wait(.6);
            PcLook.Expect(chat.OnCall&&!chat.IsVisible,"the call goes on with the window closed");LookShot(p+"6-pet-call.png");LookTexts("in a call");
            chat.LookCall(true,true);PcLook.Wait(.4);LookShot(p+"6-pet-call-shared.png");LookTexts("in a call, shared");
            chat.LookCall(true,false);chat.EndCall("");PcLook.Wait(.4);
            PcLook.Expect(!chat.OnCall,"the call ends from the menu");
            PcLook.Expect(chat.ApplyLook(Look.Cloud),"changes back");PcLook.Wait(.6);LookTexts("Tama again");
            Quit();
        }
    }
}
