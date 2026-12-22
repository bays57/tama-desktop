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
        readonly ProgressBar linkPeak=new ProgressBar{Minimum=0,Maximum=1,Height=4,Margin=new Thickness(0,3,6,0),
            Foreground=B("#267769"),Background=B("#D4E7E2"),BorderThickness=new Thickness(0)};
        Button linkButton,unlink,talkDirect,voiceSettings,lookSettings,roamSettings;
        Border syncRow;
        string lastState;
        bool CanLink{get{return watch==null&&!closing&&pending==null&&!handsFree&&!listening&&!playing;}}
        void BuildSyncRow(DockPanel dock){
            var inner=new DockPanel();
            syncRow=new Border{CornerRadius=new CornerRadius(10),Padding=new Thickness(11,5,6,5),Child=inner};
            Pad(syncRow,0,0,0,9); Place(dock,syncRow,Dock.Top);
            unlink=Btn("解除",StopLink,"#FFFFFF",Ink,12);Pad(unlink,4,0,0,0);Place(inner,unlink,Dock.Right);
            linkButton=Btn("Codex 音声連携",()=>SyncOptions(),"#FFFFFF",Ink,12);
            linkButton.Padding=new Thickness(7,5,7,5);
            Place(inner,linkButton,Dock.Right);
            talkDirect=Btn("たまと直接通話",OpenDirect,Accent,Page,12);
            talkDirect.Padding=new Thickness(7,5,7,5);
            Pad(talkDirect,0,0,5,0);Place(inner,talkDirect,Dock.Right);
            lookSettings=Btn("姿の設定",()=>OpenLooks(),"#FFFFFF",Ink,12);
            Pad(lookSettings,0,0,5,0);Place(inner,lookSettings,Dock.Left);
            voiceSettings=Btn("声の設定",()=>OpenVoiceSettings(direct:DirectMode),"#FFFFFF",Ink,12);
            voiceSettings.ToolTip="返事の声を選ぶ、試聴する、直接通話の声を変更する";
            Pad(voiceSettings,0,0,6,0);Place(inner,voiceSettings,Dock.Left);
            roamSettings=Btn("お散歩",()=>OpenRoam(),"#FFFFFF",Ink,12);
            roamSettings.Padding=new Thickness(7,5,7,5);
            Pad(roamSettings,0,0,5,0);
            roamSettings.ToolTip="星雲の子の移動を設定する";
            Place(inner,roamSettings,Dock.Left);
            var display=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            linkText.TextWrapping=TextWrapping.NoWrap;linkText.TextTrimming=TextTrimming.CharacterEllipsis;
            display.Children.Add(linkText);display.Children.Add(linkPeak);Pad(display,0,0,6,0);inner.Children.Add(display);
        }
        void RefreshLink(){
            if(linkButton==null)return;
            personalityButton.IsEnabled=CanEditPersonality;
            bool on=Sync.Enabled,live=Sync.Active;
            bool cotton=!live&&!inCall&&!handsFree&&appearanceKey==LookKey&&DirectCotton.Enabled;
            string text=live?Sync.Status:DirectMode?(cotton?"K わたあめ":chosenStyle.Name):"";
            string token=text+"|"+on+live+CanLink+DirectMode+inCall+DragonLook+cotton;
            if(lastState!=token){
                lastState=token;
                linkText.Text=text;linkText.ToolTip=text;
                if(live)linkText.ToolTip=text+"\nCodex の再生音量のみ。解除しても通話は続きます。";
                linkButton.IsEnabled=CanLink;
                voiceSettings.IsEnabled=CanLink;
                voiceSettings.Visibility=live?Visibility.Collapsed:Visibility.Visible;
                roamSettings.Visibility=live?Visibility.Collapsed:Visibility.Visible;
                roamSettings.IsEnabled=ReadyToMove;
                talkDirect.IsEnabled=CanLink;
                talkDirect.Content=cotton?"K で直接通話":"たまと直接通話";
                talkDirect.ToolTip=cotton?"Codex の返答字幕を K わたあめの声で読み上げます。通話前に声を変更できます。":
                    "サインイン済みの Codex で話す（試験版）";
                talkDirect.Visibility=live||DirectMode?Visibility.Collapsed:Visibility.Visible;
                syncRow.Visibility=inCall||handsFree?Visibility.Collapsed:Visibility.Visible;
                linkButton.Content=on?"設定":"Codex 音声連携";
                syncRow.Background=B(live?"#E3F1EC":"#F3EEE5");
                unlink.Visibility=live?Visibility.Visible:Visibility.Collapsed;
                linkPeak.Visibility=live?Visibility.Visible:Visibility.Collapsed;
            }
            if(live)linkPeak.Value=Sync.Pose.Mouth;
        }
        internal void OpenDirect(){
            if(!CanLink)return;
            if(attachment!=null){SetStatus("添付を送信するか外してから、直接通話を選んでください。");return;}
            if(!DirectMode)provider.SelectedIndex=5;
            ToggleConversation();
        }
        internal void PreviewDirect(string file){
            provider.SelectedIndex=5;CallOptions(file);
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
            if(!CanLink){SetStatus("たまの通話や読み上げが終わったら連携できます。");return;}
            var win=new Window{Title="Codex 音声連携",ShowInTaskbar=false,Owner=preview==null?this:null,
                FontFamily=Face,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(440,SystemParameters.WorkArea.Width),
                SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,UseLayoutRounding=true};
            var view=new StackPanel();
            win.Content=new Border{CornerRadius=new CornerRadius(16),Background=B(Page),BorderBrush=B("#B8B5C9"),BorderThickness=new Thickness(1),
                Child=new ScrollViewer{Content=view,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}};
            var heading=new DockPanel();
            var cancel=Btn("×",win.Close,Ink,Page,17);cancel.IsCancel=true;Place(heading,cancel,Dock.Right);
            var icon=new Image{Source=Familiar.Portrait(DragonLook,true),Width=46,Height=46,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);Pad(icon,0,0,11,0);Place(heading,icon,Dock.Left);
            heading.Children.Add(Label("Codex 音声連携",17,Page,true));
            var top=new Border{Background=B(Ink),Padding=new Thickness(16,10,12,10),CornerRadius=new CornerRadius(15,15,0,0),Child=heading};
            top.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)win.DragMove();};
            view.Children.Add(top);
            var box=new StackPanel{Margin=new Thickness(21,17,21,17)};
            view.Children.Add(box);
            box.Children.Add(Label("Codex で話す声に、たまの口と翼が動きます",15,Ink,true));
            var desc=Label("たまは公式アプリの再生音量だけを使います。マイク、録音、API キーは使いません。通話は Codex の利用枠を使います。",13,Muted);
            Pad(desc,0,7,0,14);box.Children.Add(desc);
            var details=new StackPanel();
            details.Children.Add(Label("新しい会話でたまを呼ぶ",14,Ink,true));
            var how=Label("下書きの話し方を確認して送信し、Codex で「音声チャットを開始」を押してください。",13,Muted);
            Pad(how,0,6,0,10);details.Children.Add(how);
            var open=Btn("連携して Codex に下書きを開く",delegate{
                if(!EnableLink())return;
                if(CodexSync.OpenDraft(DragonLook)){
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
                try{Clipboard.SetText(CodexSync.PromptFor(DragonLook));how.Text="コピーしました。使いたい Codex の会話に貼り付けて送信してください。";}
                catch{how.Text="コピーできませんでした。少し待ってもう一度試してください。";}
            },Pale,Ink,12);
            copy.ToolTip=CodexSync.PromptFor(DragonLook);Pad(copy,0,0,4,0);actions.Children.Add(copy);
            var test=Btn("動きを試す  ·  無音",delegate{Sync.Preview();RefreshLink();},Pale,Ink,12);
            Pad(test,4,0,0,0);actions.Children.Add(test);box.Children.Add(actions);
            if(Sync.Enabled){
                var stop=Btn("連携を解除する",delegate{StopLink();win.Close();},"#F5E8E5","#84322D",13);
                Pad(stop,0,10,0,0);box.Children.Add(stop);
            }
            var privacy=Label("下書きとコピーには定型の紹介文を使います。人格設定の編集内容・記憶・履歴・メモは含みません。同じアプリの通知音にも反応することがあります。解除はたまを右クリック。通話の終了は Codex 側で操作します。",12,Muted);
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
