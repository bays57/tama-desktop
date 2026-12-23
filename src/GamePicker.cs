using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        void PickGame()
        {
            int source=ProviderId;
            var picker=new GamePicker(this,false);
            if(picker.ShowDialog()!=true||closing||!IsVisible||WindowState==WindowState.Minimized||
               source!=ProviderId||!CanShare||DemoMode||attachment!=null||
               Sync.Active||!Ready())return;
            if(!picker.Target.IsValid){
                SetStatus("選んだゲームの状態が変わりました。もう一度選び直してください。",true);return;
            }
            // Changing the topic would end a call.
            if(mode!=1&&!inCall)SetMode(1);
            BeginWatching(picker.Target,picker.Coach,picker.Seconds);
        }

        internal void PreviewGamePicker(string path)
        {
            // Render only the empty picker. Never enumerate or capture windows for previews.
            var picker=new GamePicker(this,true);
            var content=(FrameworkElement)picker.Content;picker.Content=null;
            content.Measure(new Size(picker.Width,picker.MaxHeight));
            var grid=new Grid();grid.Children.Add(content);
            Preview.Render(grid,(int)picker.Width,(int)Math.Ceiling(content.DesiredSize.Height),path,1.4);
            picker.Close();
        }

        sealed class GamePicker : Window
        {
            static readonly int[] Intervals={30,60,120,0};
            readonly ComboBox choices=Selector("共有するウィンドウ"),goal=Selector("一緒に考えること"),
                interval=Selector("自動提案の間隔");
            readonly Button start,refresh,retry;
            readonly Image image=new Image{Stretch=Stretch.Uniform};
            readonly TextBlock empty=Label("ウィンドウを選ぶ",13,Muted);
            readonly TextBlock message=Label("",13,Muted),automatic=Label("",12,Muted),policy=Label("",12,Muted);
            readonly bool codex;
            GameWindow[] windows;
            int revision;
            bool closed;
            internal GameWindow Target {get;private set;}
            internal bool Coach {get{return goal.SelectedIndex==1;}}
            internal int Seconds {get{return Intervals[interval.SelectedIndex];}}

            static ComboBox Selector(string name)
            {
                var box=new ComboBox{Style=SelectorStyle,Height=34,VerticalContentAlignment=VerticalAlignment.Center,
                    IsSynchronizedWithCurrentItem=false,Foreground=B(Ink)};
                AutomationProperties.SetName(box,name);box.PreviewMouseWheel+=KeepSelection;
                return box;
            }

            internal GamePicker(Chat chat,bool preview)
            {
                codex=preview||chat.UseCodex;
                if(!preview)Owner=chat;
                Title="ゲーム画面を一緒に見る";FontFamily=Face;FontSize=13;ShowInTaskbar=false;
                WindowStartupLocation=WindowStartupLocation.CenterOwner;WindowStyle=WindowStyle.None;
                ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
                SizeToContent=SizeToContent.Height;UseLayoutRounding=true;
                Width=Math.Min(468,SystemParameters.WorkArea.Width);MaxHeight=SystemParameters.WorkArea.Height;
                var layout=new DockPanel();
                Content=new Border{CornerRadius=new CornerRadius(16),Background=B(Page),Child=layout,
                    BorderBrush=B("#B8B5C9"),BorderThickness=new Thickness(1)};
                var top=new DockPanel();
                var header=new Border{Background=B(Ink),CornerRadius=new CornerRadius(15,15,0,0),
                    Padding=new Thickness(16,10,12,10),Child=top};
                header.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)DragMove();};
                Place(layout,header,Dock.Top);
                var close=Btn("×",Close,Ink,Page,18);close.IsCancel=true;
                AutomationProperties.SetName(close,"閉じる");Place(top,close,Dock.Right);
                var icon=new Image{Source=Familiar.Portrait(chat.Body),Width=43,Height=43};
                RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
                Pad(icon,0,0,10,0);Place(top,icon,Dock.Left);
                var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                title.Children.Add(Label(Title,17,Page,true));
                title.Children.Add(Label("選んだウィンドウだけ  ·  最長 30 分",12,Gold));top.Children.Add(title);

                var footer=new DockPanel{Margin=new Thickness(20,10,20,16)};
                Place(layout,footer,Dock.Bottom);
                var cancel=Btn("キャンセル",Close,Pale,Ink);Pad(cancel,0,0,8,0);Place(footer,cancel,Dock.Left);
                start=Btn("この画面の共有を始める",Confirm,Accent,Page,14);
                start.MinHeight=39;start.IsEnabled=false;footer.Children.Add(start);
                var panel=new StackPanel{Margin=new Thickness(20,15,20,4)};
                layout.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
                var label=new DockPanel();panel.Children.Add(label);
                Place(label,Label("ゲームのウィンドウ",14,Ink,true),Dock.Left);
                var local=Label("プレビューは送信しません",12,Muted);
                local.HorizontalAlignment=HorizontalAlignment.Right;label.Children.Add(local);
                var row=new DockPanel();Pad(row,0,6,0,8);panel.Children.Add(row);
                refresh=Btn("一覧を更新",LoadWindows,Pale,Ink,12);Pad(refresh,7,0,0,0);Place(row,refresh,Dock.Right);
                var picker=new Grid();picker.Children.Add(choices);Pad(empty,11,0,25,0);
                empty.IsHitTestVisible=false;picker.Children.Add(empty);row.Children.Add(picker);
                var frame=new Grid{Height=Math.Max(96,Math.Min(164,MaxHeight*.23))};
                panel.Children.Add(new Border{Background=B("#EFEDF5"),CornerRadius=new CornerRadius(10),Child=frame});
                RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);frame.Children.Add(image);
                var notice=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,12,0)};
                message.TextAlignment=TextAlignment.Center;notice.Children.Add(message);
                retry=Btn("もう一度確認",ShowPreview,"#FFFFFF",Accent,12);
                retry.HorizontalAlignment=HorizontalAlignment.Center;Pad(retry,0,7,0,0);notice.Children.Add(retry);
                frame.Children.Add(notice);
                ResetPreview("ウィンドウを選ぶと、ここで画面を確認できます。");

                var settings=new UniformGrid{Columns=2};Pad(settings,0,13,0,11);panel.Children.Add(settings);
                goal.ItemsSource=new[]{"ゲームの改善","プレイの改善"};goal.SelectedIndex=0;
                interval.ItemsSource=new[]{"30 秒","60 秒","120 秒","相談時だけ"};interval.SelectedIndex=1;
                var focus=new StackPanel();Pad(focus,0,0,5,0);settings.Children.Add(focus);
                focus.Children.Add(Label("一緒に考えること",13,Ink,true));Pad(goal,0,5,0,0);focus.Children.Add(goal);
                var pace=new StackPanel();Pad(pace,5,0,0,0);settings.Children.Add(pace);
                pace.Children.Add(Label("自動提案の間隔",13,Ink,true));Pad(interval,0,5,0,0);pace.Children.Add(interval);
                var details=new StackPanel();
                panel.Children.Add(new Border{Background=B("#F4F1EA"),CornerRadius=new CornerRadius(10),
                    Padding=new Thickness(13,10,13,10),Child=details});
                details.Children.Add(Label(codex?"OpenAI に送信  ·  Codex の利用枠を使用":
                    chat.UsePlan?"Anthropic に送信  ·  Claude の契約枠を使用":
                    chat.ProviderName+" に送信  ·  送信ごとに API 料金が発生",13,Ink,true));
                Pad(policy,0,5,0,0);details.Children.Add(policy);
                var manual=Label("文字や「声で話す」で相談すると、ゲームが背面でも最新の画面を送ります。",12,Muted);
                Pad(manual,0,5,0,0);details.Children.Add(manual);
                Pad(automatic,0,5,0,0);details.Children.Add(automatic);
                var reminder=Label("個人情報や他の人のチャットが映っていないか確認してください。",12,"#804C26",true);
                Pad(reminder,2,8,2,0);panel.Children.Add(reminder);
                interval.SelectionChanged+=delegate{UpdatePolicy();};UpdatePolicy();
                choices.SelectionChanged+=delegate{ShowPreview();};
                Closed+=delegate{closed=true;++revision;image.Source=null;};
                if(!preview)Loaded+=delegate{LoadWindows();};
            }

            void UpdatePolicy()
            {
                policy.Text="静止画 "+(Seconds==0?"1 枚":"1〜2 枚")+"と発言・メモ・直近 6 往復を送ります。"+
                    (codex?"文字で相談したときは、画像を一時ファイルにします。":"");
                automatic.Text=Seconds==0?"文字で相談したときと、声で話しかけたときだけ撮影します。自動提案はありません。":
                    "ゲームが手前のとき、約 4 秒ごとにこの PC で画面を確認します。最初の場面と、その後大きく変わった場面を "+
                    Seconds+" 秒以上の間隔で最大 "+GameWatch.AutoLimit+" 回、自動送信します。";
            }

            void ResetPreview(string text,bool error=false)
            {
                ++revision;Target=null;start.IsEnabled=false;image.Source=null;
                empty.Visibility=choices.SelectedIndex<0?Visibility.Visible:Visibility.Collapsed;
                message.Foreground=B(error?"#AD4434":Muted);message.Text=text;
                retry.Visibility=error&&choices.SelectedIndex>=0?Visibility.Visible:Visibility.Collapsed;
            }

            async void LoadWindows()
            {
                windows=null;choices.ItemsSource=null;refresh.IsEnabled=choices.IsEnabled=false;
                ResetPreview("ウィンドウを探しています…");
                int id=revision;
                try{
                    var list=await Task.Run(()=>GameWindow.List());
                    if(closed||revision!=id)return;
                    windows=list;choices.ItemsSource=list;
                    ResetPreview(list.Length==0?"ゲームを開いて「一覧を更新」を押してください。":
                        "ウィンドウを選ぶと、ここで画面を確認できます。");
                }catch{
                    if(!closed&&revision==id)ResetPreview("一覧を取得できませんでした。「一覧を更新」を押してください。",true);
                }finally{
                    refresh.IsEnabled=true;choices.IsEnabled=windows!=null&&windows.Length!=0;
                }
            }

            async void ShowPreview()
            {
                ResetPreview("画面を確認しています…");
                if(windows==null||choices.SelectedIndex<0)return;
                int id=revision;
                var target=windows[choices.SelectedIndex];
                try{
                    var bytes=await Task.Run(delegate{
                        using(var bitmap=target.Capture())return GameFrame.FromBitmap(bitmap,DateTime.UtcNow).Jpeg;
                    });
                    if(closed||revision!=id)return;
                    if(!target.IsValid){ResetPreview("ゲームを開き直した場合は「一覧を更新」を押してください。",true);return;}
                    var picture=new BitmapImage();
                    using(var stream=new MemoryStream(bytes,false)){
                        picture.BeginInit();picture.CacheOption=BitmapCacheOption.OnLoad;
                        picture.StreamSource=stream;picture.EndInit();picture.Freeze();
                    }
                    image.Source=picture;message.Text="";Target=target;start.IsEnabled=true;
                }catch(Exception e){
                    if(!closed&&revision==id)ResetPreview(e is InvalidOperationException?e.Message:
                        "画面を確認できません。ゲームをウィンドウ表示にしてお試しください。",true);
                }
            }

            void Confirm()
            {
                if(Target==null||!Target.IsValid){ResetPreview("ゲームが変わりました。もう一度確認してください。",true);return;}
                DialogResult=true;
            }
        }
    }
}
