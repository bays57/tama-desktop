using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        bool speakerMode,masculine;
        void LiveIntro()
        {
            if(DirectMode){
                Message("僕が話してる途中でも、思いついたらそのまま話しかけてね。",false);
                var sub=Label("Codex で直接話す　·　試験版",14,Ink,true);
                Pad(sub,4,9,4,7);lines.Children.Add(sub);
                var copy=Label("テキストと同じ「たま」が、今の姿と話題で話します。通話用のメモと履歴はテキストと別です。\n\nAPI キーは不要です。公式アプリで進行中の通話とは別の会話になります。",13,Muted);
                Pad(copy,4,0,4,8);lines.Children.Add(copy);return;
            }
            Message("もしもし。僕がしゃべってる途中でも、遠慮なく話しかけてね。",false);
            var heading=Label("声のまま、同時に話して聞く",14,Ink,true);
            Pad(heading,4,9,4,7);lines.Children.Add(heading);
            var text=Label("OpenAI の API キーを入力し、「通話開始」を押してください。マイクの音声を直接送ります。\n\n音声のみで 1 分あたり 0.05 米ドル。声の回り込みを防ぐため、イヤホンをおすすめします。",13,Muted);
            Pad(text,4,0,4,8);lines.Children.Add(text);
        }
        internal void CallOptions(string preview=null)
        {
            int result=0;
            var win=new Window{Title="たまと話す",ShowInTaskbar=false,Owner=preview==null?this:null,FontFamily=Face,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(434,SystemParameters.WorkArea.Width),
                SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,UseLayoutRounding=true};
            var view=new StackPanel();
            win.Content=new Border{CornerRadius=new CornerRadius(16),Background=B(Page),BorderBrush=B("#B8B5C9"),BorderThickness=new Thickness(1),
                Child=new ScrollViewer{Content=view,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}};
            var heading=new DockPanel();
            var cancel=Btn("×",win.Close,Ink,Page,17);cancel.IsCancel=true;Place(heading,cancel,Dock.Right);
            var icon=new Image{Source=Familiar.Portrait(DragonLook),Width=44,Height=44,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);Pad(icon,0,0,11,0);Place(heading,icon,Dock.Left);
            heading.Children.Add(Label(DirectMode?"たまと直接通話　·　"+Mode:LiveMode?"GPT-Live 1.2  ·  API 通話":"たまと話す　·　"+Mode,16,Page,true));
            var top=new Border{Background=B(Ink),Padding=new Thickness(16,10,12,10),CornerRadius=new CornerRadius(15,15,0,0),Child=heading};
            top.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)win.DragMove();};
            view.Children.Add(top);
            var panel=new StackPanel{Margin=new Thickness(21,19,21,17)};
            view.Children.Add(panel);
            string label=DirectMode?"たま　·　"+epithet.Text+"　｜　Codex 利用枠":LiveMode?"話しながら聞く音声通話":"日本語認識  ·  "+(string)provider.SelectedItem;
            panel.Children.Add(Label(label,15,Ink,true));
            string desc=DirectMode?"テキストと同じ「たま」の性格で話します。会話履歴とメモは直接通話専用です。\n\nCodex の個人用 Plus・Pro 利用枠を使います。マイク音声、たまの設定、通話用のメモと直近 6 往復までを OpenAI に送ります。":
                LiveMode?"マイクの音声と、この通話用のメモ・直近6往復を OpenAI に送ります。相づちや言い直しも聞き取れる音声専用のモデルです。\n\n接続中は 1 分 0.05 米ドル、30 分で 1.50 米ドル。通話中はイヤホンを推奨します。":
                "Kotoba-Whisper がこの PC で音声を文字にします。"+
                (DemoMode?"定型文で返事をします。外部には送信しません。":"認識した文とメモ・直近6往復を "+(UseCodex?"OpenAI に自動送信し、Codex の利用枠を使います。":ProviderName+" に自動送信します。API 利用料がかかります。"));
            if(watch!=null)desc+="\n\n共有中のゲーム画面も質問ごとに送ります。"+(watch.Automatic?"自動提案も続きます。":"")+"共有だけを途中で止めたり、始め直したりもできます。通話を終了すると共有も止まります。";
            var policy=Label(desc,13,Muted);Pad(policy,0,7,0,11);panel.Children.Add(policy);
            if(!LiveMode){
                var replyVoice=ReplyVoicePanel(win.Width-44,true);
                Pad(replyVoice,0,0,0,12);panel.Children.Add(replyVoice);
            }
            var setting=new CheckBox{Content=LiveMode?"低めの声で話す（Shida）":"スピーカー使用時は読み上げ中の割り込みを切る",
                FontSize=13,Foreground=B(Ink),IsChecked=LiveMode?masculine:speakerMode};
            if(!DirectMode)panel.Children.Add(setting);
            else{
                var soundChoice=Btn("",delegate{result=5;win.Close();},Pale,Ink,13);
                Action<bool> update=useK=>soundChoice.Content=useK?"K わたあめを試聴する　›":"標準の声を選ぶ　·　"+chosenStyle.Name+"　›";
                update(DirectCotton.Enabled);
                var playback=ReplyVoicePanel(win.Width-44,true,true,update);
                Pad(playback,0,0,0,8);panel.Children.Add(playback);
                Pad(soundChoice,0,0,0,6);panel.Children.Add(soundChoice);
            }
            var hint=Label(DirectMode?"声の選択はこの PC に保存されます。有料 API への自動切り替えはありません。":LiveMode?"標準の声は Harema です。":"割り込んで話すときはイヤホンを使うと、たまが自分の声に反応するのを防げます。",12,Muted);
            Pad(hint,0,5,0,13);panel.Children.Add(hint);
            var stop=Label("通話中はマイクが有効です。終了は「ストップ」か Esc。無言が90秒続いたとき"+
                (LiveMode?"":"（画面の共有中を除く）")+"と、開始から30分で自動終了します。",12,Muted);
            Pad(stop,0,0,0,13);panel.Children.Add(stop);
            var start=Btn("マイクをオンにして通話開始",delegate{result=1;win.Close();},Accent,Page,14);
            start.MinHeight=40;panel.Children.Add(start);
            if(!LiveMode&&watch==null){
                var directBtn=Btn("たまと直接通話　·　Codex 利用枠（試験版）",delegate{result=4;win.Close();},"#DBEBE6","#204D48",13);
                Pad(directBtn,0,15,0,0);directBtn.MinHeight=35;panel.Children.Add(directBtn);
                var sync=Btn("Codex 音声連携　·　公式アプリの声に合わせる",delegate{result=3;win.Close();},Pale,Ink,13);
                Pad(sync,0,7,0,0);sync.MinHeight=35;panel.Children.Add(sync);
                var next=Btn("GPT-Live 1.2 を選ぶ　·　音声同士で直接通話",delegate{result=2;win.Close();},Pale,Ink,13);
                Pad(next,0,7,0,5);next.MinHeight=35;panel.Children.Add(next);
                var extra=Label("別途 OpenAI API キーが必要です。選択だけでは通話は始まりません。",12,Muted);
                panel.Children.Add(extra);
            }
            if(preview!=null){
                var viewRoot=(FrameworkElement)win.Content;win.Content=null;
                viewRoot.Measure(new Size(win.Width,Double.PositiveInfinity));
                var grid=new Grid();int height=(int)Math.Ceiling(viewRoot.DesiredSize.Height);
                grid.Children.Add(viewRoot);Preview.Render(grid,(int)win.Width,height,preview,1.4);win.Close();return;
            }
            win.ShowDialog();
            if(!IsVisible||closing)return;
            if(result==2){provider.SelectedIndex=4;return;}
            if(result==3){SyncOptions();return;}
            if(result==4){OpenDirect();return;}
            if(result==5){OpenVoiceSettings(direct:true);if(!closing&&IsVisible)Dispatcher.BeginInvoke(new Action(()=>CallOptions()));return;}
            if(result!=1)return;
            if(!DirectMode){if(LiveMode)masculine=setting.IsChecked==true;else speakerMode=setting.IsChecked==true;}
            BeginDuplex();
        }
    }
}
