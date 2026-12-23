using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace NagiDesk
{
    internal static class GameWindowTests
    {
        static void Check(bool ok,string label){if(!ok)throw new Exception("Failed: "+label);}
        static void Reject(GameWindow target,string label,bool blank=false)
        {
            try{using(target.Capture()){}}
            catch(InvalidOperationException e){
                Check(e.InnerException==null&&!e.Message.Contains(target.Title),"safe error");
                Check((e is GameWindow.BlankFrameException)==blank,"recognize blank frame only");
                return;
            }
            throw new Exception("Expected rejection: "+label);
        }

        // Never capture the desktop or an existing user's window. A child of
        // this test owns the only capture target, with a fresh random title.
        sealed class Sample : Form
        {
            public bool DrawScene;
            protected override bool ShowWithoutActivation{get{return true;}}
            public Sample(string title)
            {
                Text=title;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
                StartPosition=FormStartPosition.Manual;
                // Windows can clip surfaces outside the desktop to black.
                var bounds=Screen.PrimaryScreen.WorkingArea;
                Bounds=new Rectangle(bounds.Right-180,bounds.Bottom-95,160,90);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                if(!DrawScene)return;
                e.Graphics.Clear(Color.Blue);
                e.Graphics.FillRectangle(Brushes.Red,0,0,Width/2,Height);
            }
        }
        static void Fixture(string title)
        {
            using(var game=new Sample(title){DrawScene=true,BackColor=Color.Black})
            using(var cover=new Sample(title+" overlay"){BackColor=Color.DarkSlateGray}){
                game.Shown+=delegate{
                    cover.Show();game.Refresh();cover.Refresh();
                    var reader=new Thread(new ThreadStart(delegate{
                        while(true){
                            Console.WriteLine("ready");
                            string cmd=Console.ReadLine();
                            if(cmd==null||cmd=="stop"){game.BeginInvoke(new Action(game.Close));return;}
                            game.Invoke(new Action(delegate{
                                if(cmd=="rename")game.Text=title+" changed";
                                if(cmd=="edit")game.Text="(*) "+title+"*";
                                if(cmd=="restore")game.Text=title;
                                if(cmd=="black"){game.DrawScene=false;game.Refresh();}
                                if(cmd=="minimize")game.WindowState=FormWindowState.Minimized;
                            }));
                        }
                    })){IsBackground=true};
                    reader.Start();
                };
                Application.Run(game);
            }
        }
        static void Command(Process child,string cmd)
        {
            if(cmd!=null)child.StandardInput.WriteLine(cmd);
            var response=child.StandardOutput.ReadLineAsync();
            Check(response.Wait(4000)&&response.Result=="ready","fixture "+cmd);
            Thread.Sleep(100);
        }
        [STAThread] static void Main(string[] args)
        {
            if(args.Length==2&&args[0]=="--fixture"){Fixture(args[1]);return;}
            var title="TamaFixture-"+Guid.NewGuid().ToString("N");
            var options=new ProcessStartInfo(typeof(GameWindowTests).Assembly.Location,"--fixture "+title){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true
            };
            GameWindow game;
            using(var child=Process.Start(options)){
                try{
                    Command(child,null);
                    Command(child,""); // In a UTF-8 console .NET puts a byte order mark in front of the first line.
                    game=GameWindow.List().Single(w=>w.Title==title);
                    Check(game.IsValid&&game.ToString().Contains(title)&&game.AppName.Length>0,"selected window");
                    using(var frame=System.Threading.Tasks.Task.Run(()=>game.Capture()).GetAwaiter().GetResult()){
                        Check(frame.PixelFormat==PixelFormat.Format32bppRgb,"opaque");
                        var left=frame.GetPixel(frame.Width/4,frame.Height/2);
                        var right=frame.GetPixel(3*frame.Width/4,frame.Height/2);
                        Check(left.R>200&&left.G<30&&right.B>200&&right.G<30,"only selected scene");
                    }
                    Command(child,"edit");
                    Check(game.IsValid,"unsaved work in an editor");
                    Command(child,"rename");
                    Check(!game.IsValid,"title switch");Reject(game,"renamed");
                    Command(child,"restore");
                    Command(child,"black");
                    Check(game.IsValid,"title restored");Reject(game,"blank game",true);
                    Command(child,"minimize");
                    Check(game.IsValid&&!game.IsForeground,"minimized identity");Reject(game,"minimized");
                }finally{
                    if(!child.HasExited){
                        child.StandardInput.Close();
                        if(!child.WaitForExit(3000)){child.Kill();child.WaitForExit();}
                    }
                }
            }
            Check(!game.IsValid,"closed");Reject(game,"closed");
            Console.WriteLine("PASS: synthetic window-only capture, title, blank, minimized and closed guards.");
        }
    }
}
