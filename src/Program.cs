using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Reflection;

[assembly: AssemblyTitle("たま")]
[assembly: AssemblyDescription("たまの小さなデスクトップ")]
[assembly: AssemblyVersion("1.10.10.0")]
namespace NagiDesk {
    static class Program {
        [STAThread] static int Main(string[] args) {
            try{
                if(args.Length==2&&args[0]=="--snack"){StarPreview.Snack(args[1]);return 0;}
                if(args.Length==2&&args[0]=="--star-tour"){StarPreview.Tour(args[1]);return 0;}
                if(args.Length==2&&args[0]=="--smooth-motion"){StarPreview.Film(args[1],60);return 0;}
                if(args.Length==2&&args[0]=="--star-motion"){StarPreview.Film(args[1]);return 0;}
                if(args.Length==2&&args[0]=="--star-poses"){StarPreview.Poses(args[1]);return 0;}
                if(args.Length==2 && args[0]=="--dragon-detail"){Preview.Details(args[1],Look.Dragon);return 0;}
                if(args.Length==2 && args[0]=="--dragon-sheet"){Preview.Sheet(args[1],Look.Dragon);return 0;}
                if(args.Length==2&&args[0]=="--reo-detail"){Preview.Details(args[1],Look.Reo);return 0;}
                if(args.Length==2&&args[0]=="--reo-sheet"){Preview.Sheet(args[1],Look.Reo);return 0;}
                if(args.Length==2&&args[0]=="--reo-poses"){ReoPreview.Poses(args[1]);return 0;}
                if(args.Length==2&&args[0]=="--reo-motion"){ReoPreview.Motion(args[1]);return 0;}
                if(args.Length==2&&args[0]=="--reo-portrait"){
                    var actor=new Familiar(Look.Reo);actor.Animate(.42,0,0,"idle",0);
                    Preview.Render(actor,384,384,args[1],2);return 0;
                }
                if(args.Length==2&&args[0]=="--access-panel"){
                    var tools=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    var sample=new Chat(delegate{},null,"preview-"+Guid.NewGuid().ToString("N"));
                    sample.PreviewAccess(args[1]);sample.Finish();tools.Shutdown();return 0;
                }
                if(args.Length==2&&args[0]=="--personality-panel"){
                    var example=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    // Never include a personal profile or memories in a documentation image.
                    var sample=new Chat(delegate{},null,"preview-"+Guid.NewGuid().ToString("N"));
                    sample.OpenPersonality(args[1]);sample.Finish();example.Shutdown();return 0;
                }
                if(args.Length==2 && (args[0]=="--looks-panel"||args[0]=="--roam-panel")){
                    var example=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    var looks=new Chat(delegate{});
                    if(args[0]=="--roam-panel")looks.OpenRoam(args[1]);else looks.OpenLooks(args[1]);
                    looks.Finish();example.Shutdown();return 0;
                }
                if(args.Length==2 && args[0]=="--frames"){Preview.Frames(args[1]);return 0;}
                if(args.Length==2 && args[0]=="--detail"){Preview.Details(args[1],Look.Cloud);return 0;}
                if(args.Length==2 && args[0]=="--sheet"){Preview.Sheet(args[1],Look.Cloud);return 0;}
                if(args.Length==1 && args[0]=="--icon"){AppIcon.Save("src/Tama.ico");return 0;}
                if(args.Length==2 && (args[0]=="--panel"||args[0]=="--game-panel"||args[0]=="--voice-panel"||args[0]=="--sync-panel"||args[0]=="--direct-panel"||args[0]=="--styles-panel"||args[0]=="--direct-styles-panel")){
                    var practice=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    var ui=new Chat(delegate(string a){});
                    if(args[0]=="--game-panel"){ui.PreviewGamePicker(args[1]);ui.Finish();practice.Shutdown();return 0;}
                    if(args[0]=="--styles-panel"||args[0]=="--direct-styles-panel"){ui.OpenVoiceSettings(args[1],args[0]=="--direct-styles-panel");ui.Finish();practice.Shutdown();return 0;}
                    if(args[0]=="--direct-panel"){ui.PreviewDirect(args[1]);ui.Finish();practice.Shutdown();return 0;}
                    if(args[0]=="--sync-panel"){ui.SyncOptions(args[1]);ui.Finish();practice.Shutdown();return 0;}
                    if(args[0]=="--voice-panel"){ui.CallOptions(args[1]);ui.Finish();practice.Shutdown();return 0;}
                    var root=(FrameworkElement)ui.Content;ui.Content=null;
                    var grid=new System.Windows.Controls.Grid(); grid.Children.Add(root);
                    Preview.Render(grid,(int)ui.Width,(int)ui.Height,args[1],1.25);ui.Finish();practice.Shutdown();return 0;
                }
                if(args.Length==1 && args[0]=="--audition"){
                    var audition=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    var host=new Chat(delegate{});
                    try{host.ShowAuditions();}finally{host.Finish();audition.Shutdown();}
                    return 0;
                }
                bool first;
                using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\NagiDesk.Companion.37b3d16a",out first)){
                    if(!first){signal.Set();return 0;}
                    ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    var desktop=new Desktop(Array.IndexOf(args,"--star")>=0);app.MainWindow=desktop;
                    if(Array.IndexOf(args,"--personality")>=0)desktop.Loaded+=delegate{desktop.Dispatcher.BeginInvoke(new Action(desktop.ShowPersonality));};
                    else if(Array.IndexOf(args,"--roam")>=0)desktop.Loaded+=delegate{desktop.Dispatcher.BeginInvoke(new Action(desktop.ShowRoam));};
                    else if(Array.IndexOf(args,"--looks")>=0)desktop.Loaded+=delegate{desktop.Dispatcher.BeginInvoke(new Action(desktop.ShowLooks));};
                    else if(Array.IndexOf(args,"--voices")>=0)desktop.Loaded+=delegate{desktop.Dispatcher.BeginInvoke(new Action(desktop.ShowVoiceSettings));};
                    else if(Array.IndexOf(args,"--chat")>=0)desktop.Loaded+=delegate{desktop.OpenChat();};
                    if(args.Length==1 && args[0]=="--sync")desktop.Loaded+=delegate{desktop.OpenLinked();};
                    var handler=ThreadPool.RegisterWaitForSingleObject(signal,delegate(object o,bool expired){
                        desktop.Dispatcher.BeginInvoke(new Action(desktop.RecallChat));
                    },null,-1,false);
                    try{return app.Run(desktop);}finally{handler.Unregister(null);}
                }
            }catch(Exception ex){
                if(args.Length>0){File.WriteAllText(Path.Combine(Path.GetTempPath(),"NagiDesk-render-error.txt"),ex.ToString());return 2;}
                MessageBox.Show("起動できませんでした。Windows デスクトップ環境と .NET Framework 4.8 を確認してください。\n"+ex.GetType().Name,"たま");return 1;
            }
        }
    }
}
