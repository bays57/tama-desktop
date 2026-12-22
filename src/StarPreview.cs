using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NagiDesk
{
    internal static class StarPreview
    {
        static Canvas Sky(double w,double h,bool reserveCaption=true){
            var sky=new Canvas{Width=w,Height=h,ClipToBounds=true};
            var brush=new LinearGradientBrush(Chat.B("#172541").Color,Chat.B("#736998").Color,84);
            brush.GradientStops.Add(new GradientStop(Chat.B("#383F69").Color,.49));
            sky.Background=brush;
            var random=new Random(57);
            for(int i=0;i<92;i++){
                double x=random.NextDouble()*w,y=random.NextDouble()*h*.83;
                if(reserveCaption&&x<254&&y<74)continue;
                double r=i%11==0?5+random.NextDouble()*6:1+random.NextDouble()*2.4;
                var star=new System.Windows.Shapes.Path{
                    Data=Geometry.Parse("M0,5 Q4.5,4.5 5,0 Q5.5,4.5 10,5 Q5.5,5.5 5,10 Q4.5,5.5 0,5 Z"),
                    Width=r,Height=r,Stretch=Stretch.Fill,Opacity=.34+.62*random.NextDouble(),
                    Fill=Chat.B(i%3==0?"#FFE0A9":"#EBEFFF")};
                Canvas.SetLeft(star,x);Canvas.SetTop(star,y);sky.Children.Add(star);
            }
            for(int s=0;s<3;s++){
                var hill=new Polygon{Fill=Chat.B(new[]{"#504E7D","#3D416A","#292E52"}[s])};
                for(int i=0;i<=100;i++)hill.Points.Add(new Point(w*i/100,h*(.831+s*.069+.025*Math.Sin(i*.165+s)+.029*Math.Cos(i*.083+3*s))));
                hill.Points.Add(new Point(w,h));hill.Points.Add(new Point(0,h));sky.Children.Add(hill);
            }
            return sky;
        }
        internal static void Snack(string folder){
            Directory.CreateDirectory(folder);
            const int W=848,H=600,S=550,fps=30;
            var stage=Sky(W,H,false);
            var actor=new Familiar{Width=S,Height=S};
            Canvas.SetLeft(actor,(W-S)/2);Canvas.SetTop(actor,(H-S)/2);
            stage.Children.Add(actor);
            for(int i=0;i<fps*6;i++){
                double t=i/(double)fps,age=t-.55;
                bool feeding=age>=0&&age<Familiar.SnackDuration;
                actor.Animate(t,0,0,feeding?"snack":"idle",feeding?age:0);
                Preview.Render(stage,W,H,System.IO.Path.Combine(folder,"f"+i.ToString("000")+".png"),1.5);
            }
        }
        // Real WPF geometry is evaluated at 24 fps without touching the desktop.
        internal static void Film(string folder){
            Directory.CreateDirectory(folder);
            const int W=864,H=486,S=264,fps=24;
            var canvas=Sky(W,H);
            var title=Chat.Label("",24,"#FFF4DF",true);
            Canvas.SetLeft(title,34);Canvas.SetTop(title,24);canvas.Children.Add(title);
            var actor=new Familiar{Width=S,Height=S};
            canvas.Children.Add(actor);
            var work=new Rect(14,50,W-28,H-60);
            var size=new Size(S,S);
            var p=new Point(W-S-24,H-S-19);
            var route=new RoamPlanner(541);
            double switchAt=-1;
            for(int i=0;i<fps*19;i++){
                double t=i/(double)fps;
                string mood="idle",caption="画面の下をお散歩";double age=t;
                var mode=RoamMode.Edge;
                if(t>=5&&t<7.55){caption="手を振る";mood="wave";age=t-5;}
                else if(t>=7.55&&t<9.7){caption="ぴょんと跳ねる";mood="bounce";age=t-7.55;}
                else if(t>=9.7&&t<13.15){caption="のびをする";mood="stretch";age=t-9.7;}
                else if(t>=13.15){
                    if(switchAt<0){route.Reset(0);switchAt=t;}
                    caption="自由に飛び回る";mode=RoamMode.Free;
                }
                if(mood=="idle")p=route.Step(mode,work,size,p,1.0/fps,false);
                else route.Reset(0);
                title.Text=caption;
                actor.Travel(route,1.0/fps);actor.Animate(t,.12*Math.Sin(t*1.7),.08*Math.Cos(.8*t),mood,age);
                Canvas.SetLeft(actor,p.X);Canvas.SetTop(actor,p.Y);
                Preview.Render(canvas,W,H,System.IO.Path.Combine(folder,"f"+i.ToString("000")+".png"),1);
            }
        }
        // A single uncaptioned take. Use the desktop planner's own velocity,
        // banking and feather follow-through rather than interpolating images.
        internal static void Film(string folder,int fps){
            if(fps<1||fps>240)throw new ArgumentOutOfRangeException("fps");
            Directory.CreateDirectory(folder);
            const int W=1024,H=576,S=388;
            const double waveAt=3.5;
            var frame=new Grid{ClipToBounds=true};
            var stage=Sky(W,H,false);
            frame.Children.Add(stage);
            var camera=new MatrixTransform();
            stage.RenderTransform=camera;
            var travel=new TranslateTransform();
            var holder=new Grid{Width=S,Height=S,RenderTransform=travel};
            var actor=new Familiar(false){Width=S,Height=S};
            holder.Children.Add(actor);stage.Children.Add(holder);
            var route=new RoamPlanner(541);
            var work=new Rect(173,6,W-185,H-12);
            var size=new Size(S,S);
            var p=new Point(604,177);
            double previous=0;
            for(int i=0;i<6*fps;i++){
                double t=i/(double)fps;
                // Keep subpixel positioning and use the same short integration
                // steps even when rendering a lower-rate proof of the shot.
                while(previous<t){
                    double next=Math.Min(t,previous+1.0/60);
                    if(previous<waveAt){
                        next=Math.Min(next,waveAt);
                        p=route.Step(RoamMode.Free,work,size,p,next-previous,false);
                    }else route.Reset(0);
                    actor.Travel(route,next-previous);
                    previous=next;
                }
                double u=Math.Min(1,Math.Max(0,(t-2.45)/2.2));
                double push=u*u*u*(10+u*(-15+6*u));
                double zoom=1+.285*push;
                camera.Matrix=new Matrix(zoom,0,0,zoom,-17*push,-92*push);
                travel.X=p.X;travel.Y=p.Y;
                double look=.14*Math.Sin(1.7*t)-.26*route.Speed;
                actor.Animate(t,look,.08*Math.Cos(.8*t),t<waveAt?"idle":"wave",t<waveAt?t:t-waveAt);
                Preview.Render(frame,W,H,System.IO.Path.Combine(folder,"f"+i.ToString("000")+".png"),1.25);
            }
        }
        // One continuous shot, using the same geometry, planner and timed
        // performances as the desktop. No capture of the user's screen.
        internal static void Tour(string folder){
            const int W=896,H=504,S=330,fps=30;
            Directory.CreateDirectory(folder);
            var stage=Sky(W,H,false);
            var actor=new Familiar{Width=S,Height=S};
            var position=new TranslateTransform();
            var holder=new Grid{Width=S,Height=S,RenderTransform=position};
            holder.Children.Add(actor);stage.Children.Add(holder);
            var route=new RoamPlanner(541);
            var size=new Size(S,S);
            var work=new Rect(44,10,W-88,H-30);
            var p=new Point(490,149);
            int frame=0;
            foreach(string act in new[]{"stargaze","travel","wave","travel","sneeze","yawn"}){
                bool flying=act=="travel";
                route.Reset(0);
                for(int j=0;j<fps*9;j++){
                    double age=j/(double)fps;
                    for(int n=0;n<2;n++){
                        if(flying)p=route.Step(RoamMode.Free,work,size,p,1.0/60,false);
                        actor.Travel(route,1.0/60);
                    }
                    position.X=p.X;position.Y=p.Y;
                    actor.Animate(frame/(double)fps,0,0,flying?"idle":act,age);
                    Preview.Render(stage,W,H,System.IO.Path.Combine(folder,"f"+frame.ToString("0000")+".png"),1);
                    frame++;
                    if(flying?!route.Flying:age>=(act=="wave"?2.5:Familiar.ActDuration(act))+.26)break;
                }
            }
        }

        internal static void Poses(string path){
            var canvas=Sky(1056,592);
            string[] moods={"stargaze","wave","yawn","idle","idle","sneeze"};
            string[] names={"星を追いかける","手を振る","あくびをする","左へ滑空","右へ上昇","小さなくしゃみ"};
            double[] ages={1.35,1.56,1.9,2.03,2.02,1.52};
            for(int i=0;i<6;i++){
                double x=352*(i%3),y=296*(i/3);
                var pet=new Familiar{Width=248,Height=248};
                if(i==3)pet.TravelPreview(.98,-1,-.47);
                if(i==4)pet.TravelPreview(.98,.87,.94);
                pet.Animate(ages[i],.03,0,moods[i],ages[i]);
                canvas.Children.Add(pet);Canvas.SetLeft(pet,x+50);Canvas.SetTop(pet,y+8);
                var tag=Chat.Label(names[i],15,"#FFF4DF",true);
                tag.Width=352;tag.TextAlignment=TextAlignment.Center;
                canvas.Children.Add(tag);Canvas.SetLeft(tag,x);Canvas.SetTop(tag,y+258);
            }
            Preview.Render(canvas,1056,592,path,1);
        }
    }
}
