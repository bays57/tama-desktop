using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;


namespace NagiDesk
{
    internal sealed partial class Chat
    {
        RoamDialog roamDialog;

        internal void OpenRoam(string preview=null)
        {
            if(roamDialog!=null){if(preview==null)roamDialog.Activate();return;}
            RoamMode choice=WalkMode;
            bool failed=false;
            try{
                for(;;){
                    roamDialog=new RoamDialog(this,choice,failed,preview!=null);
                    if(preview!=null){roamDialog.RenderPreview(preview);return;}
                    roamDialog.ShowDialog();
                    // Release modal ownership before starting a walk hides the chat.
                    if(roamDialog.Home){ReturnHome();return;}
                    if(!roamDialog.Accepted)return;
                    choice=roamDialog.Selection;
                    if(DragonLook&&!ApplyLook(Look.Cloud)){failed=true;continue;}
                    if(ApplyRoam(choice,choice!=RoamMode.Stay))return;
                    failed=true;
                }
            }finally{roamDialog=null;}
        }

        sealed partial class RoamDialog : Window
        {
            static readonly RoamMode[] Modes={RoamMode.Stay,RoamMode.Edge,RoamMode.Free};
            static readonly string[] Names={"その場にいる","画面の下をお散歩","自由に飛び回る"};
            static readonly string[] Details={"今いる場所で、のんびり過ごします。","画面の下のほうを、ゆっくり行き来します。","画面の中を、ふわりと気ままに飛びます。"};
            readonly RadioButton[] options=new RadioButton[3];
            readonly Border[] cards=new Border[3];
            readonly Grid[] checks=new Grid[3];
            readonly TextBlock detail=Label("",14,Ink,true);
            readonly TextBlock error=Label("設定を保存できませんでした。もう一度お試しください。",12,"#943C30");
            readonly Button apply;
            readonly Familiar star;
            readonly TranslateTransform travel=new TranslateTransform();
            readonly Canvas route=new Canvas{Width=416,Height=150};
            readonly MotionClock timer=new MotionClock();
            readonly Stopwatch time=new Stopwatch();
            internal bool Accepted,Home;
            internal RoamMode Selection;
            readonly bool switchToCloud,onFoot;
            double shownX,shownAt;

            internal RoamDialog(Chat host,RoamMode initial,bool failed,bool preview)
            {
                switchToCloud=host.DragonLook;onFoot=host.Body==Look.Reo;
                star=new Familiar(switchToCloud?Look.Cloud:host.Body){IsHitTestVisible=false};
                if(!preview&&host.IsVisible)Owner=host;
                Title=host.Body.Who+"のお散歩";FontFamily=Face;Topmost=true;ShowInTaskbar=false;
                WindowStartupLocation=Owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner;
                Width=preview?454:Math.Min(454,SystemParameters.WorkArea.Width);
                MaxHeight=preview?506:Math.Min(506,SystemParameters.WorkArea.Height);
                SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;
                AllowsTransparency=true;Background=Brushes.Transparent;UseLayoutRounding=true;

                var layout=new DockPanel();
                Content=new Border{Background=B(Page),BorderThickness=new Thickness(1),BorderBrush=B("#B8B5C9"),
                    CornerRadius=new CornerRadius(16),Child=layout};
                var top=new DockPanel();
                var close=Btn("×",Close,Ink,Page,18);
                close.IsCancel=true;close.ToolTip="閉じる（Esc）";AutomationProperties.SetName(close,"閉じる");
                Place(top,close,Dock.Right);
                var emblem=new Canvas{Width=40,Height=36,Margin=new Thickness(0,0,10,0)};
                emblem.Children.Add(Curve("M 2,28 C 20,34 2,5 28,13",Gold,1.7));
                Spark(emblem,29,12,19,Gold);Spark(emblem,7,8,7,Page);
                Place(top,emblem,Dock.Left);
                var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                title.Children.Add(Label(Title,19,Page,true));
                var status=Label((switchToCloud?"星雲の子専用　·　":"")+"現在の設定　"+Names[Index(host.WalkMode)],12,Gold);
                Pad(status,0,2,0,0);title.Children.Add(status);top.Children.Add(title);
                var header=new Border{Child=top,Background=B(Ink),Padding=new Thickness(17,10,12,11),CornerRadius=new CornerRadius(15,15,0,0)};
                header.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)DragMove();};
                Place(layout,header,Dock.Top);

                var footer=new StackPanel{Margin=new Thickness(18,9,18,16)};
                var buttons=new UniformGrid{Columns=2};
                var home=Btn("定位置に戻す",delegate{Home=true;Close();},Pale,Ink,14);
                home.ToolTip="お散歩をやめて、ドラッグで決めた位置に戻します。";
                apply=Btn("",delegate{Accepted=true;Close();},Accent,Page,14);
                apply.IsDefault=true;
                home.MinHeight=apply.MinHeight=40;
                Pad(home,0,0,5,0);Pad(apply,5,0,0,0);buttons.Children.Add(home);buttons.Children.Add(apply);
                Pad(error,0,0,0,8);footer.Children.Add(error);footer.Children.Add(buttons);
                Place(layout,footer,Dock.Bottom);

                var body=new StackPanel{Margin=new Thickness(18,16,18,5)};
                body.Children.Add(Sky());
                var choices=new UniformGrid{Columns=3,Margin=new Thickness(-4,13,-4,12)};
                for(int i=0;i<3;i++)choices.Children.Add(Option(i));
                body.Children.Add(choices);
                body.Children.Add(detail);
                var hint=Label("会話中・通話中は停止。ドラッグで定位置を変更。",13,Muted);
                Pad(hint,0,3,0,0);body.Children.Add(hint);
                if(host.DragonLook){
                    var note=Label("決定すると、姿も「青晶の竜」から「星雲の子」に切り替わります。",13,"#86511B",true);
                    Pad(note,0,6,0,0);body.Children.Add(note);
                }
                layout.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false});
                options[Index(initial)].IsChecked=true;
                error.Visibility=failed?Visibility.Visible:Visibility.Collapsed;
                if(preview)return;
                timer.Tick+=delegate{if(IsVisible&&WindowState!=WindowState.Minimized)Pose(time.Elapsed.TotalSeconds);};
                Loaded+=delegate{options[Index(Selection)].Focus();time.Restart();timer.Start();timer.SetInterval(Selection==RoamMode.Stay?45:0);};
                StateChanged+=delegate{
                    if(WindowState==WindowState.Minimized)timer.Stop();
                    else if(IsVisible){timer.Start();timer.SetInterval(Selection==RoamMode.Stay?45:0);}
                };
                Closed+=delegate{timer.Stop();time.Stop();};
            }

            static int Index(RoamMode mode){return mode==RoamMode.Free?2:mode==RoamMode.Edge?1:0;}
            static Path Curve(string data,string color,double width)
            {
                return new Path{Data=Geometry.Parse(data),Stroke=B(color),StrokeThickness=width,
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
            }
            static void Spark(Canvas canvas,double x,double y,double size,string color)
            {
                var shape=new Path{Data=Geometry.Parse("M5,0 Q5.8,4.2 10,5 Q5.8,5.8 5,10 Q4.2,5.8 0,5 Q4.2,4.2 5,0 Z"),
                    Fill=B(color),Width=size,Height=size,Stretch=Stretch.Fill};
                Canvas.SetLeft(shape,x-size/2);Canvas.SetTop(shape,y-size/2);canvas.Children.Add(shape);
            }
            FrameworkElement Sky()
            {
                var scene=new Canvas{Width=416,Height=150,IsHitTestVisible=false};
                scene.Clip=new RectangleGeometry(new Rect(0,0,416,150),11,11);
                scene.Background=new LinearGradientBrush(B("#30395E").Color,B("#8D89AF").Color,90);
                scene.Children.Add(new Path{Fill=B("#716F9B"),Data=Geometry.Parse(
                    "M0,102 Q38,80 91,109 T205,115 Q260,79 319,100 T416,86 L416,150 L0,150 Z")});
                scene.Children.Add(new Path{Fill=B("#565A85"),Data=Geometry.Parse(
                    "M0,114 Q62,100 121,124 T255,121 Q348,91 416,119 L416,150 L0,150 Z")});
                scene.Children.Add(new Path{Fill=B("#40486F"),Data=Geometry.Parse(
                    "M0,126 Q58,119 123,137 T285,134 Q342,119 416,131 L416,150 L0,150 Z")});
                scene.Children.Add(new Path{Fill=B("#FFE4B3"),Data=Geometry.Parse(
                    "M 53,20 A 14,14 0 1 0 68,39 A 13,13 0 0 1 53,20 Z")});
                Spark(scene,78,24,5,Page);Spark(scene,118,65,9,Gold);Spark(scene,325,26,11,Page);
                Spark(scene,370,58,7,Gold);Spark(scene,30,85,5,Page);Spark(scene,279,47,5,Page);
                for(int i=0;i<22;i++)Spark(scene,10+(i*113)%390,8+(i*53)%85,i%4==0?3:2,"#E0DEF8");
                scene.Children.Add(route);
                star.RenderTransform=travel;scene.Children.Add(star);
                return new Viewbox{Child=scene,Stretch=Stretch.Uniform};
            }

            RadioButton Option(int index)
            {
                var diagram=new Canvas{Width=90,Height=52};
                var screen=new Rectangle{Width=80,Height=44,RadiusX=6,RadiusY=6,
                    Stroke=B("#9096B4"),StrokeThickness=1.3,Fill=B("#F7F7FC")};
                Canvas.SetLeft(screen,5);Canvas.SetTop(screen,4);diagram.Children.Add(screen);
                string path=index==0?"M32,37 Q45,41 58,37":index==1?"M14,37 L76,37":
                    "M15,26 C15,-7 75,59 75,26 C75,-7 15,59 15,26 Z";
                var trail=Curve(path,Accent,1.65);
                if(index!=0){trail.StrokeDashArray=new DoubleCollection{1,2.2};trail.StrokeDashCap=PenLineCap.Round;}
                diagram.Children.Add(trail);
                Spark(diagram,index==0?45:index==1?58:66,index==0?23:index==1?34:17,17,"#B2702F");
                var stack=new StackPanel();
                stack.Children.Add(new Viewbox{Child=diagram,MaxHeight=52,Stretch=Stretch.Uniform});
                var caption=Label(Names[index],13.5,Ink,true);caption.TextAlignment=TextAlignment.Center;
                Pad(caption,0,7,0,0);stack.Children.Add(caption);
                var mark=checks[index]=new Grid{Width=16,Height=16,VerticalAlignment=VerticalAlignment.Top,
                    HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,-4,0,0)};
                mark.Children.Add(new Ellipse{Fill=B(Accent)});
                mark.Children.Add(Curve("M4,8 L7,11 12,5",Page,1.7));
                var content=new Grid();content.Children.Add(stack);content.Children.Add(mark);
                cards[index]=new Border{CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),
                    Padding=new Thickness(5,10,5,10),Child=content};
                var option=options[index]=new RadioButton{Content=cards[index],Cursor=Cursors.Hand,Margin=new Thickness(4,0,4,0),
                    Template=new ControlTemplate(typeof(RadioButton)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))}};
                AutomationProperties.SetName(option,Names[index]);
                option.Checked+=delegate{Select(index);};
                option.MouseEnter+=delegate{Refresh();};option.MouseLeave+=delegate{Refresh();};
                option.KeyDown+=delegate(object sender,KeyEventArgs e){
                    int step=e.Key==Key.Right||e.Key==Key.Down?1:e.Key==Key.Left||e.Key==Key.Up?-1:0;
                    if(step==0)return;
                    var next=options[(index+3+step)%3];next.IsChecked=true;next.Focus();e.Handled=true;
                };
                return option;
            }
            void Refresh()
            {
                for(int i=0;i<3;i++){
                    bool selected=Modes[i]==Selection;
                    cards[i].BorderBrush=B(selected?Accent:options[i].IsMouseOver?"#B69F83":"#DAD9E5");
                    cards[i].Background=B(selected?"#EEEDF8":"#FFFFFF");
                    checks[i].Visibility=selected?Visibility.Visible:Visibility.Hidden;
                }
            }
            void Select(int index)
            {
                Selection=Modes[index];
                error.Visibility=Visibility.Collapsed;
                detail.Text=Details[index];
                apply.Content=switchToCloud?(Selection==RoamMode.Stay?"星雲の子に戻す":"星雲の子で始める"):
                    Selection==RoamMode.Stay?"ここで止まる":"この設定で始める";
                Refresh();
                route.Children.Clear();
                if(Selection==RoamMode.Stay){
                    var halo=new Ellipse{Width=148,Height=15,Stroke=B(Gold),StrokeThickness=1.2,Opacity=.65};
                    Canvas.SetLeft(halo,134);Canvas.SetTop(halo,129);route.Children.Add(halo);
                }else{
                    var trail=new Polyline{Stroke=B("#F8D8A9"),StrokeThickness=1.75,StrokeDashCap=PenLineCap.Round,
                        StrokeDashArray=new DoubleCollection{1.1,3.4}};
                    for(int i=0;i<=120;i++){
                        double phase=Selection==RoamMode.Edge?Math.PI*(i/120.0-.5):Math.PI*i/60;
                        // The way of a walker runs under his feet.
                        trail.Points.Add(Track(phase)+new Vector(0,onFoot&&Selection==RoamMode.Edge?43:0));
                    }
                    route.Children.Add(trail);
                }
                star.Width=star.Height=Selection==RoamMode.Stay?140:100;
                if(time.IsRunning){time.Restart();timer.SetInterval(Selection==RoamMode.Stay?45:0);}
                Pose(0);
            }
            Point Track(double phase)
            {
                if(Selection==RoamMode.Stay)return new Point(208,73);
                double x=208+145*Math.Sin(phase);
                return new Point(x,Selection==RoamMode.Free?75-24*Math.Sin(2*phase):95);
            }
            void Pose(double t)
            {
                bool walking=onFoot&&Selection==RoamMode.Edge;
                double phase=(walking?.15:.59)*t+.32;
                Point point=Track(phase);
                travel.X=point.X-star.Width/2;travel.Y=point.Y-star.Height/2;
                double rate=Selection==RoamMode.Stay?0:Math.Cos(phase);
                star.TravelPreview(Math.Abs(rate),rate,Selection==RoamMode.Free?.6*Math.Cos(phase*2):0);
                star.WalkPreview(walking,walking?(point.X-shownX)/star.Width:0,t-shownAt);
                shownX=point.X;shownAt=t;
                star.Animate(t+.64,Selection==RoamMode.Stay?.1:.52*Math.Cos(phase),
                    Selection==RoamMode.Free?-.24*Math.Cos(2*phase):-.05,"idle",t);
            }
            internal void RenderPreview(string preview)
            {
                var root=(FrameworkElement)Content;Content=null;
                root.Measure(new Size(Width,MaxHeight));
                int height=(int)Math.Ceiling(root.DesiredSize.Height);
                var frame=new Grid();frame.Children.Add(root);
                Preview.Render(frame,(int)Width,height,preview,1.5);
                Close();
            }
        }
    }
}
