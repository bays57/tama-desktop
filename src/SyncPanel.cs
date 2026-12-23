using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        internal readonly CodexSync Sync=new CodexSync();
        readonly TextBlock linkText=Label("",12,Ink,true);
        readonly ProgressBar linkPeak=new ProgressBar{Minimum=0,Maximum=1,Height=4,Margin=new Thickness(0,4,0,0),
            Foreground=B("#267769"),Background=B("#D4E7E2"),BorderThickness=new Thickness(0)};
        Border syncRow;
        bool CanLink{get{return watch==null&&!closing&&pending==null&&!handsFree&&!listening&&!playing;}}
        // Shown only while the pet follows the official app.
        void BuildSyncRow(DockPanel dock){
            var inner=new DockPanel();
            syncRow=new Border{CornerRadius=new CornerRadius(10),Padding=new Thickness(12,4,4,4),Background=B("#E3F1EC"),Child=inner};
            Pad(syncRow,16,0,16,12);Place(dock,syncRow,Dock.Top);
            var unlink=Btn("連携を解除",StopLink,"#FFFFFF",Ink,12);unlink.Padding=new Thickness(12,4,12,4);unlink.MinHeight=32;Place(inner,unlink,Dock.Right);
            var display=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            linkText.TextWrapping=TextWrapping.NoWrap;linkText.TextTrimming=TextTrimming.CharacterEllipsis;
            linkText.ToolTip="Codex の再生音量のみ。解除しても通話は続きます。";
            display.Children.Add(linkText);display.Children.Add(linkPeak);Pad(display,0,0,8,0);inner.Children.Add(display);
        }
        void RefreshLink(){
            if(syncRow==null)return;
            syncRow.Visibility=Sync.Active?Visibility.Visible:Visibility.Collapsed;
            if(!Sync.Active)return;
            linkText.Text=Sync.Status;linkPeak.Value=Sync.Pose.Mouth;
        }
        internal void PreviewDirect(string file){
            ProviderId=5;CallOptions(file);
        }
        internal void TickLink(){
            Sync.Tick();
            if(IsVisible||!Sync.Active)RefreshLink();
        }
        internal void StopLink(){
            if(!Sync.Active)return;
            Sync.Dispose();RefreshLink();if(CanLink)SetStatus();
        }
        internal bool EnableLink(){
            if(!CanLink)return false;
            bool ok=Sync.Start();
            if(!ok)SetStatus("Codex の再生音量を取得できません。出力先を確認してください。",true);
            else {move("idle");SetStatus("口の動きを連携中。通話の開始・終了は Codex で操作します。");}
            RefreshLink();return ok;
        }
        internal void SyncOptions(string preview=null)
        {
            if(!CanLink){SetStatus(Body.Who+"の通話や読み上げが終わったら連携できます。");return;}
            var win=new Window{Title="Codex 音声連携",ShowInTaskbar=false,Owner=preview==null?this:null,
                FontFamily=Face,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(440,SystemParameters.WorkArea.Width),
                SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,UseLayoutRounding=true};
            var view=new StackPanel();
            win.Content=new Border{CornerRadius=new CornerRadius(16),Background=B(Page),BorderBrush=B("#B8B5C9"),BorderThickness=new Thickness(1),
                Child=new ScrollViewer{Content=view,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}};
            var heading=new DockPanel();
            var cancel=Btn("×",win.Close,Ink,Page,17);cancel.IsCancel=true;Place(heading,cancel,Dock.Right);
            var icon=new Image{Source=Familiar.Portrait(Body,true),Width=46,Height=46,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);Pad(icon,0,0,11,0);Place(heading,icon,Dock.Left);
            heading.Children.Add(Label("Codex 音声連携",17,Page,true));
            var top=new Border{Background=B(Ink),Padding=new Thickness(16,10,12,10),CornerRadius=new CornerRadius(15,15,0,0),Child=heading};
            top.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)win.DragMove();};
            view.Children.Add(top);
            var box=new StackPanel{Margin=new Thickness(21,17,21,17)};
            view.Children.Add(box);
            box.Children.Add(Label("Codex で話す声に、"+Body.Who+(Body==Look.Reo?"の口としっぽが動きます":"の口と翼が動きます"),15,Ink,true));
            var desc=Label(Body.Who+"は公式アプリの再生音量だけを使います。マイク、録音、API キーは使いません。通話は Codex の利用枠を使います。",13,Muted);
            Pad(desc,0,7,0,14);box.Children.Add(desc);
            var details=new StackPanel();
            details.Children.Add(Label("新しい会話で"+Body.Who+"を呼ぶ",14,Ink,true));
            var how=Label("下書きの話し方を確認して送信し、Codex で「音声チャットを開始」を押してください。",13,Muted);
            Pad(how,0,6,0,10);details.Children.Add(how);
            var open=Btn("連携して Codex に下書きを開く",delegate{
                if(!EnableLink())return;
                if(CodexSync.OpenDraft(Body)){
                    win.Close();
                    if(RequestHide!=null)RequestHide();
                }else how.Text="Codex を開けませんでした。下の「話し方をコピー」を使い、Codex に貼り付けてください。";
            },Accent,Page,14);
            open.MinHeight=38;details.Children.Add(open);
            var card=new Border{Padding=new Thickness(14),CornerRadius=new CornerRadius(12),Background=B("#EFEEF6"),Child=details};
            box.Children.Add(card);
            var current=Btn("開いている Codex の通話に合わせる",delegate{
                if(!EnableLink())return;
                win.Close();if(RequestHide!=null)RequestHide();
            },"#DBEBE6","#204D48",14);
            current.MinHeight=39;Pad(current,0,11,0,9);box.Children.Add(current);
            var actions=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
            var copy=Btn("話し方をコピー",delegate{
                try{Clipboard.SetText(CodexSync.PromptFor(Body));how.Text="コピーしました。使いたい Codex の会話に貼り付けて送信してください。";}
                catch{how.Text="コピーできませんでした。少し待ってもう一度試してください。";}
            },Pale,Ink,12);
            copy.ToolTip=CodexSync.PromptFor(Body);Pad(copy,0,0,4,0);actions.Children.Add(copy);
            var test=Btn("動きを試す  ·  無音",delegate{Sync.Preview();RefreshLink();},Pale,Ink,12);
            Pad(test,4,0,0,0);actions.Children.Add(test);box.Children.Add(actions);
            if(Sync.Enabled){
                var stop=Btn("連携を解除する",delegate{StopLink();win.Close();},"#F5E8E5","#84322D",13);
                Pad(stop,0,10,0,0);box.Children.Add(stop);
            }
            var privacy=Label("下書きとコピーには定型の紹介文を使います。人格設定の編集内容・記憶・履歴・メモは含みません。同じアプリの通知音にも反応することがあります。解除は"+Body.Who+"を右クリック。通話の終了は Codex 側で操作します。",12,Muted);
            Pad(privacy,1,13,1,0);box.Children.Add(privacy);
            if(preview!=null){
                var content=(FrameworkElement)win.Content; win.Content=null;
                content.Measure(new Size(win.Width,Double.PositiveInfinity));var grid=new Grid();
                int height=(int)Math.Ceiling(content.DesiredSize.Height);grid.Children.Add(content);
                Preview.Render(grid,(int)win.Width,height,preview,1.4);win.Close();return;
            }
            win.ShowDialog();
        }
    }
}
