using System;
using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace NagiDesk
{
    internal sealed partial class Desktop
    {
        readonly RoamPlanner planner=new RoamPlanner(Environment.TickCount);
        bool menuOpen;
        internal void ShowRoam(){
            if(!chat.ReadyToMove)return;
            OpenChat();chat.OpenRoam();
        }
        void SetRoam(RoamMode mode,bool startNow,bool home){
            planner.Reset(.4);planner.Standing=false;
            if(home){
                if(!IsVisible){Show();StartFrames();}
                PlacePet(false);
                if(mood=="idle")Motion("nod");
            }else if(startNow){
                CloseChat();Motion("idle");
                hint.Visibility=Visibility.Hidden;
            }
        }
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);

        // Move the layered window on both axes in one compositor transaction.
        // WPF receives WM_MOVE and keeps Left/Top in device-independent units.
        void MoveAlongPath(Point origin,Point dest){
            if(dest==origin)return;
            var source=PresentationSource.FromVisual(this) as HwndSource;
            if(source!=null&&!source.IsDisposed&&source.CompositionTarget!=null){
                var matrix=source.CompositionTarget.TransformToDevice;
                var a=matrix.Transform(origin);
                var b=matrix.Transform(dest);
                int px=(int)Math.Round(b.X),py=(int)Math.Round(b.Y);
                if(px==(int)Math.Round(a.X)&&py==(int)Math.Round(a.Y))return;
                const uint noResize=1,noZOrder=4,noActivate=16;
                if(SetWindowPos(source.Handle,IntPtr.Zero,px,py,0,0,noResize|noZOrder|noActivate))return;
            }
            if(dest.X!=origin.X)Left=dest.X;
            if(dest.Y!=origin.Y)Top=dest.Y;
        }
        void AdvanceRoam(Point pointer,double now){
            bool allowed=!Eating&&chat.ReadyToMove&&chat.WalkMode!=RoamMode.Stay&&mood=="idle"&&
                !chat.DragonLook&&!actor.InIdleGesture&&!held&&!dragging&&!menuOpen&&!ChatOpen&&IsEnabled;
            var origin=new Point(Left,Top);
            var size=new Size(Width,Height);
            bool blocked=!allowed||pet.IsMouseOver||RoamPlanner.Near(pointer,origin,size);
            planner.OnFoot=chat.Body==Look.Reo;
            if(blocked){
                planner.Pause();
                if(dragging)planner.Standing=false;
            }else{
                var dest=planner.Step(chat.WalkMode,WorkArea(PetScreen()),size,origin,now-last,false);
                MoveAlongPath(origin,dest);
                // The window moves by whole pixels. The feet have to go by what it really did.
                if(planner.Paced!=0)planner.Paced=(Left-origin.X)/Width;
            }
            actor.Travel(planner,now-last);
        }
    }
}
