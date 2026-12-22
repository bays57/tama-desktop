using System;
using System.Windows.Media;
using System.Windows.Threading;

namespace NagiDesk
{
    // During motion, sample the current pose once per WPF composition frame.
    // Release the static Rendering handler completely when resting or hidden.
    internal sealed class MotionClock
    {
        readonly DispatcherTimer rest=new DispatcherTimer(DispatcherPriority.Background);
        bool running,rendering;
        long lastStamp=-1;
        internal event EventHandler Tick;
        internal bool Rendering{get{return rendering;}}
        internal bool Sleeping{get{return rest.IsEnabled;}}

        internal MotionClock(){
            rest.Tick+=delegate{if(running&&!rendering)Raise();};
        }
        internal void Start(){
            if(running)return;
            running=true;SetInterval(0);
        }
        internal void Stop(){
            running=false;
            rest.Stop();
            Detach();
        }
        void Detach(){
            if(!rendering)return;
            CompositionTarget.Rendering-=OnRender;
            rendering=false;lastStamp=-1;
        }
        internal void SetInterval(int milliseconds){
            if(!running)return;
            if(milliseconds==0){
                if(rendering)return;
                rest.Stop();rendering=true;
                CompositionTarget.Rendering+=OnRender;
            }else{
                Detach();
                var delay=TimeSpan.FromMilliseconds(milliseconds);
                if(rest.Interval!=delay)rest.Interval=delay;
                if(!rest.IsEnabled)rest.Start();
            }
        }
        internal bool AcceptFrame(long stamp){
            if(!rendering||stamp==lastStamp)return false;
            lastStamp=stamp;return true;
        }
        void OnRender(object sender,EventArgs args){
            if(AcceptFrame(((RenderingEventArgs)args).RenderingTime.Ticks))Raise();
        }
        void Raise(){
            var callback=Tick;
            if(callback!=null)callback(this,EventArgs.Empty);
        }
    }
}
