using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace NagiDesk
{
    // Optional local benchmark. Use a non-activating transparent window, no tray,
    // no account access and a fresh settings namespace. Count actual mesh updates,
    // not the number of clock callbacks, timer ticks or frames in the example film.
    internal static class FrameProbe
    {
        [STAThread] public static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var key="test-frames-"+Guid.NewGuid().ToString("N");
            Chat host=null;
            try{
                host=new Chat(delegate{},null,key);
                host.ApplyRoam(RoamMode.Free,false);
                var w=new Desktop(host);
                w.Closed+=delegate{app.Shutdown();};
                app.Run(w);
                return w.Report();
            }finally{
                if(host!=null)host.Finish();
                Notebook.SavePrivate(key,"");Notebook.SavePrivate(key+"-roam","");
            }
        }
    }
    internal sealed partial class Familiar
    {
        internal void TrackFrames(EventHandler changed){front.Changed+=changed;}
    }
    internal sealed partial class Desktop
    {
        readonly List<double> moving=new List<double>(),gesture=new List<double>();
        double measureStart,firstLeft,lastLeft;
        internal Desktop(Chat host){
            chat=host;actor=new Familiar(false);hint=new Border{Visibility=Visibility.Hidden};
            WindowStyle=WindowStyle.None;AllowsTransparency=true;ShowInTaskbar=false;
            ShowActivated=false;IsHitTestVisible=false;ResizeMode=ResizeMode.NoResize;
            Opacity=.005;Background=Brushes.Transparent;WindowStartupLocation=WindowStartupLocation.Manual;
            Width=StandardSize;Height=Width+HintHeight;
            var area=SystemParameters.WorkArea;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--secondary")>=0){
                foreach(var screen in System.Windows.Forms.Screen.AllScreens)
                    if(!screen.Primary){area=WorkArea(screen);break;}
            }
            var cursor=MousePoint();
            Left=cursor.X>area.Left+area.Width/2?area.Left+28:area.Right-Width-28;
            Top=cursor.Y>area.Top+area.Height/2?area.Top+25:area.Bottom-Height-25;
            planner=new RoamPlanner(2);
            actor.IsHitTestVisible=false;
            pet.Margin=new Thickness(0,HintHeight,0,0);pet.Children.Add(actor);Content=pet;
            timer.Tick+=OnTick;
            actor.TrackFrames(delegate{
                double s=clock.Elapsed.TotalSeconds-measureStart;
                if(s>=.5&&s<2.5&&planner.Flying){
                    if(moving.Count==0)firstLeft=Left;
                    lastLeft=Left;moving.Add(s);
                }
                if(s>=3&&s<5&&mood=="wave")gesture.Add(s);
            });
            var watchdog=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(55)};
            bool wave=false;
            watchdog.Tick+=delegate{
                double s=clock.Elapsed.TotalSeconds-measureStart;
                if(s>2.72&&!wave){Motion("wave");wave=true;}
                if(s>5.1){watchdog.Stop();timer.Stop();Close();}
            };
            Loaded+=delegate{
                measureStart=last=clock.Elapsed.TotalSeconds;
                Console.WriteLine("Primary display: "+PetScreen().Primary);
                watchdog.Start();StartFrames();
            };
        }
        static bool Stats(string mode,List<double> times){
            if(times.Count<3){Console.WriteLine("Insufficient frames for "+mode);return false;}
            var dt=new List<double>();for(int i=1;i<times.Count;i++)dt.Add((times[i]-times[i-1])*1000);
            dt.Sort();double duration=times[times.Count-1]-times[0];
            Console.WriteLine("{0}: {1} updates / {2:F3}s, {3:F1} FPS, median {4:F1}ms, p95 {5:F1}ms",
                mode,times.Count,duration,(times.Count-1)/duration,dt[dt.Count/2],dt[(int)(.95*dt.Count)]);
            return duration>1.7;
        }
        internal int Report(){
            Console.WriteLine("WPF tier {0}, travel {1:F0} DIP",RenderCapability.Tier>>16,Math.Abs(lastLeft-firstLeft));
            bool valid=Stats("Travel",moving)&Stats("Wave",gesture);
            return valid&&Math.Abs(lastLeft-firstLeft)>15?0:1;
        }
    }
}
