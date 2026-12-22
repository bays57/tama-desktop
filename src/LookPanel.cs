using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        LookDialog lookDialog;

        internal void OpenLooks(string preview=null)
        {
            if(lookDialog!=null){if(preview==null)lookDialog.Activate();return;}
            lookDialog=new LookDialog(this,preview!=null);
            try{lookDialog.ShowLooks(preview);}
            finally{lookDialog=null;}
        }

        sealed partial class LookDialog : Window
        {
            static readonly string[] Names={"星雲の子","青晶の竜"};
            readonly Chat host;
            readonly Familiar[] actors={new Familiar(false),new Familiar(true)};
            readonly Border[] cards=new Border[2];
            readonly RadioButton[] options=new RadioButton[2];
            readonly Ellipse[] dots=new Ellipse[2];
            readonly Button apply;
            readonly TextBlock message=Label("",12,"#943C30");
            readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
            readonly Stopwatch time=new Stopwatch();

            internal LookDialog(Chat owner,bool preview)
            {
                host=owner;
                if(!preview&&owner.IsVisible)Owner=owner;
                Title="たまの姿";FontFamily=Face;ShowInTaskbar=false;Topmost=true;
                WindowStartupLocation=Owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner;
                Width=preview?462:Math.Min(462,SystemParameters.WorkArea.Width);
                MaxHeight=preview?426:Math.Min(426,SystemParameters.WorkArea.Height);
                SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.NoResize;
                WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
                UseLayoutRounding=true;

                var layout=new DockPanel();
                Content=new Border{Background=B(Page),BorderThickness=new Thickness(1),BorderBrush=B("#B8B5C9"),
                    CornerRadius=new CornerRadius(16),Child=layout};
                var top=new DockPanel();
                var close=Btn("×",Close,Ink,Page,18);
                close.IsCancel=true;close.ToolTip="閉じる（Esc）";AutomationProperties.SetName(close,"閉じる");
                Place(top,close,Dock.Right);
                var emblem=new Grid{Width=38,Height=38};
                emblem.Children.Add(Star(24,5,10,Gold));
                emblem.Children.Add(Star(10,24,3,Page));
                Pad(emblem,0,0,11,0);Place(top,emblem,Dock.Left);
                var heading=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                heading.Children.Add(Label("たまの姿",19,Page,true));
                var current=Label("現在の姿　"+Names[owner.DragonLook?1:0],12,Gold);
                Pad(current,0,2,0,0);heading.Children.Add(current);top.Children.Add(heading);
                var header=new Border{Child=top,Background=B(Ink),Padding=new Thickness(17,10,12,11),
                    CornerRadius=new CornerRadius(15,15,0,0)};
                header.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)DragMove();};
                Place(layout,header,Dock.Top);

                var footer=new StackPanel{Margin=new Thickness(18,0,18,16)};
                message.Visibility=Visibility.Collapsed;Pad(message,0,0,0,9);footer.Children.Add(message);
                var buttons=new UniformGrid{Columns=2};
                var cancel=Btn("キャンセル",Close,Pale,Ink,14);
                apply=Btn("この姿にする",Confirm,Accent,Page,14);apply.IsDefault=true;
                cancel.MinHeight=apply.MinHeight=40;
                Pad(cancel,0,0,6,0);Pad(apply,6,0,0,0);
                buttons.Children.Add(cancel);buttons.Children.Add(apply);footer.Children.Add(buttons);
                Place(layout,footer,Dock.Bottom);

                var row=new UniformGrid{Columns=2,Margin=new Thickness(12,17,12,16)};
                for(int i=0;i<2;i++)row.Children.Add(Option(i));
                layout.Children.Add(new ScrollViewer{Content=row,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
                options[owner.DragonLook?1:0].IsChecked=true;
                Pose(0);
                if(preview)return;
                timer.Interval=TimeSpan.FromMilliseconds(55);
                timer.Tick+=delegate{if(IsVisible&&WindowState!=WindowState.Minimized)Pose(time.Elapsed.TotalSeconds);};
                Loaded+=delegate{options[owner.DragonLook?1:0].Focus();time.Start();timer.Start();};
                Closed+=delegate{timer.Stop();time.Stop();};
            }

            static Path Star(double size,double x,double y,string color)
            {
                return new Path{Data=Geometry.Parse("M 5,0 Q 5.7,4.3 10,5 Q 5.7,5.7 5,10 Q 4.3,5.7 0,5 Q 4.3,4.3 5,0 Z"),
                    Fill=B(color),Stretch=Stretch.Fill,Width=size,Height=size,Margin=new Thickness(x,y,0,0),
                    HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false};
            }

            RadioButton Option(int index)
            {
                bool dragon=index==1;
                var scene=new Grid{Width=196,Height=196,IsHitTestVisible=false};
                scene.Children.Add(Star(9,17,32,dragon?"#C9F0FF":"#FFE8C7"));
                scene.Children.Add(Star(4,32,24,Page));
                scene.Children.Add(Star(6,164,47,Page));
                scene.Children.Add(Star(4,177,34,Gold));
                scene.Children.Add(actors[index]);
                var halo=new RadialGradientBrush(B(dragon?"#B9DCE1":"#AAA7CA").Color,B(dragon?"#354E67":"#484C74").Color);
                halo.RadiusX=.69;halo.RadiusY=.76;
                var portrait=new Border{Background=halo,CornerRadius=new CornerRadius(9),
                    Child=new Viewbox{Stretch=Stretch.Uniform,Child=scene}};
                var caption=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
                    Margin=new Thickness(0,10,0,8)};
                var mark=new Grid{Width=16,Height=16,Margin=new Thickness(0,1,9,0)};
                dots[index]=new Ellipse{StrokeThickness=1.5};mark.Children.Add(dots[index]);
                var dot=new Ellipse{Width=8,Height=8,Fill=B(Accent)};
                mark.Children.Add(dot);caption.Children.Add(mark);caption.Children.Add(Label(Names[index],15,Ink,true));
                var content=new StackPanel();content.Children.Add(portrait);content.Children.Add(caption);
                var card=cards[index]=new Border{CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(2),
                    Padding=new Thickness(4,4,4,0),Child=content};
                var option=options[index]=new RadioButton{Content=card,Cursor=Cursors.Hand,Margin=new Thickness(6,0,6,0),
                    Template=new ControlTemplate(typeof(RadioButton)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))}};
                AutomationProperties.SetName(option,Names[index]);
                option.Checked+=delegate{message.Visibility=Visibility.Collapsed;dot.Visibility=Visibility.Visible;Refresh();};
                option.Unchecked+=delegate{dot.Visibility=Visibility.Hidden;};
                dot.Visibility=Visibility.Hidden;
                option.MouseEnter+=delegate{Refresh();};option.MouseLeave+=delegate{Refresh();};
                option.KeyDown+=delegate(object sender,KeyEventArgs e){
                    if(e.Key!=Key.Left&&e.Key!=Key.Right)return;
                    var next=options[e.Key==Key.Left?0:1];
                    next.IsChecked=true;next.Focus();e.Handled=true;
                };
                return option;
            }

            void Refresh()
            {
                for(int i=0;i<2;i++)
                {
                    bool selected=options[i].IsChecked==true;
                    cards[i].BorderBrush=B(selected?Accent:options[i].IsMouseOver?"#B69F83":"#DAD9E5");
                    cards[i].Background=B(selected?"#F0EFF8":"#FFFFFF");
                    dots[i].Stroke=B(selected?Accent:"#9899AE");
                }
                apply.Content=(options[1].IsChecked==true)==host.DragonLook?"このまま閉じる":"この姿にする";
            }

            void Pose(double t)
            {
                actors[0].Animate(t+.64,.14,-.05,"idle",0);
                actors[1].Animate(t+1.68,-.14,-.05,"idle",0);
            }

            void Confirm()
            {
                bool dragon=options[1].IsChecked==true;
                if(dragon==host.DragonLook||host.ApplyLook(dragon)){Close();return;}
                message.Text="姿を変更できませんでした。もう一度お試しください。";
                message.Visibility=Visibility.Visible;
            }

            internal void ShowLooks(string preview)
            {
                if(preview==null){ShowDialog();return;}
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
