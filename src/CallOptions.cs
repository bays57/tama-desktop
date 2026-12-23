using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        bool speakerMode,masculine,reoMasculine;
        void LiveIntro()
        {
            Message(Body.OnPhone,false);
            var note=Label(DirectMode?"「通話開始」を押すと、Codex と直接話せます。履歴とメモは、文字の会話とは別です。":
                "「通話開始」を押すと、GPT-Live と直接話せます。履歴とメモは、文字の会話とは別です。",12,Muted);
            Pad(note,3,0,4,8);lines.Children.Add(note);
        }

        // One dialog for every kind of call. A way is the number of a voice-only connection,
        // or zero for the connection already used for typing.
        string WayKey{get{return appearanceKey==LookKey?"call-way-v1":appearanceKey+"-call";}}
        int CallWay()
        {
            if(watch!=null||UsePlan||webAllowed)return 0;
            if(LiveMode)return ProviderId;
            try{
                string way=Notebook.LoadPrivate(WayKey);
                return way=="gpt-live"?4:way=="codex"&&CodexRtc.Available?5:0;
            }catch(InvalidOperationException){return 0;}
        }
        internal void CallOptions(string preview=null,int way=-1)
        {
            const int Start=1,Link=2,Voices=3;
            int result=0;if(way<0)way=CallWay();
            var win=new Window{Title="声で話す",ShowInTaskbar=false,Owner=preview==null?this:null,FontFamily=Face,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(434,SystemParameters.WorkArea.Width),
                SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,UseLayoutRounding=true};
            KeepOnScreen(win);
            var view=new StackPanel();
            win.Content=new Border{CornerRadius=new CornerRadius(16),Background=B(Page),BorderBrush=B("#B8B5C9"),BorderThickness=new Thickness(1),
                Child=new ScrollViewer{Content=view,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}};
            var heading=new DockPanel();
            var cancel=Btn("×",win.Close,Ink,Page,17);cancel.IsCancel=true;Place(heading,cancel,Dock.Right);
            var icon=new Image{Source=Familiar.Portrait(Body),Width=44,Height=44,Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);Pad(icon,0,0,11,0);Place(heading,icon,Dock.Left);
            heading.Children.Add(Label("声で話す　·　"+Mode,16,Page,true));
            var top=new Border{Background=B(Ink),Padding=new Thickness(16,10,12,10),CornerRadius=new CornerRadius(15,15,0,0),Child=heading};
            top.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)win.DragMove();};
            view.Children.Add(top);
            var panel=new StackPanel{Margin=new Thickness(21,17,21,14)};
            view.Children.Add(panel);

            var settings=new StackPanel();
            var policy=Label("",12,Muted);
            var start=Btn("",delegate{result=Start;win.Close();},Accent,Page,14);
            Action show=delegate{
                settings.Children.Clear();
                if(way==4){
                    var low=new CheckBox{Content="低めの声で話す（Shida）",FontSize=13,Foreground=B(Ink),IsChecked=Body==Look.Reo?reoMasculine:masculine};
                    low.Click+=delegate{if(Body==Look.Reo)reoMasculine=low.IsChecked==true;else masculine=low.IsChecked==true;};settings.Children.Add(low);
                }else{
                    settings.Children.Add(ReplyVoicePanel(win.Width-44,true,way==5));
                    if(way==5){
                        var listen=Btn("声を試聴して選ぶ…",delegate{result=Voices;win.Close();},Pale,Ink,12);
                        listen.HorizontalAlignment=HorizontalAlignment.Left;Pad(listen,0,8,0,0);settings.Children.Add(listen);
                    }else if(LocalCalls){
                        var speaker=new CheckBox{Content="スピーカーで聞く（読み上げ中の割り込みを切る）",FontSize=13,Foreground=B(Ink),IsChecked=speakerMode};
                        speaker.Click+=delegate{speakerMode=speaker.IsChecked==true;};
                        Pad(speaker,1,11,0,0);settings.Children.Add(speaker);
                    }
                }
                policy.Text=CallPolicy(way);
                start.Content=way==4&&!HasLiveKey()?"OpenAI の API キーを入力する":"マイクをオンにして通話開始";
            };
            if(watch==null){
                var choices=new StackPanel{Margin=new Thickness(0,0,0,7)};panel.Children.Add(choices);
                Action<int,string,string,bool> add=delegate(int number,string name,string note,bool available){
                    var option=WayCard(name,note);option.IsEnabled=available;option.IsChecked=way==number;
                    option.Checked+=delegate{way=number;show();};choices.Children.Add(option);
                };
                add(0,"いつもの通話",written==0?"オフラインデモの定型文で返事をします。":"文字の会話の続きを話します。画面を見せながらでも使えます。",true);
                add(5,"Codex と直接通話（試験版）",CodexRtc.Available?"声をそのまま送ります。Codex の利用枠を使います。":
                    "使うには、voice フォルダーの install-rtc.ps1 で準備してください。",CodexRtc.Available);
                add(4,"GPT-Live 1.2","声をそのまま送ります。1 分 0.05 米ドル、API キーが必要です。",true);
            }
            show();
            panel.Children.Add(settings);
            Pad(policy,1,13,1,14);panel.Children.Add(policy);
            start.MinHeight=40;panel.Children.Add(start);
            if(watch==null){
                var link=Btn("Codex 音声連携（公式アプリの声に合わせて動く）…",delegate{result=Link;win.Close();},Page,Accent,12);
                Pad(link,0,6,0,0);panel.Children.Add(link);
            }
            if(preview!=null){
                var viewRoot=(FrameworkElement)win.Content;win.Content=null;
                viewRoot.Measure(new Size(win.Width,Double.PositiveInfinity));
                var grid=new Grid();int height=(int)Math.Ceiling(viewRoot.DesiredSize.Height);
                grid.Children.Add(viewRoot);Preview.Render(grid,(int)win.Width,height,preview,1.4);win.Close();return;
            }
            win.ShowDialog();
            if(!IsVisible||closing||result==0)return;
            if(result==Link){SyncOptions();return;}
            if(result==Voices){OpenVoiceSettings(direct:true);if(!closing&&IsVisible)Dispatcher.BeginInvoke(new Action(()=>CallOptions(null,way)));return;}
            StartCall(way);
        }
        bool LocalCalls{get{return voice is Voice&&LocalMic.Available;}}
        void StartCall(int way)
        {
            if(watch==null)
                try{Notebook.SavePrivate(WayKey,way==4?"gpt-live":way==5?"codex":"");}catch(InvalidOperationException){}
            // Changing the connection ends sharing, so leave the current one alone.
            int target=way==0?written:way;
            if(ProviderId!=target)ProviderId=target;
            if(!Ready())return;
            if(LiveMode||LocalCalls)BeginDuplex();else StartConversation();
        }
        bool HasLiveKey()
        {
            if((ProviderId==1||ProviderId==4)&&key.Password.Length>0)return true;
            try{return Notebook.LoadPrivate("api-1").Length>0;}
            catch(InvalidOperationException){return false;}
        }
        string CallPolicy(int way)
        {
            string end="\n会話画面を閉じても続きます。「ストップ」と話すか、会話画面の Esc で終わります。\n";
            if(way==4)return "マイクの音声と、通話用のメモ・直近6往復を OpenAI に送ります。30 分で 1.50 米ドルです。イヤホンをおすすめします。"+end+CallLimit;
            if(way==5)return "マイクの音声と、"+Body.Who+"の設定、通話用のメモ・直近6往復を OpenAI に送ります。"+end+CallLimit;
            string text=(LocalCalls?"声はこの PC で文字にします。":"一言ずつ聞き取って文字にします。")+
                (written==0?"外部には送りません。":"その文とメモ・直近6往復を "+(written==3?"OpenAI に送り、Codex の利用枠を使います。":
                    written==7?"Anthropic に送り、Claude の契約枠を使います。":
                    (written==1?"OpenAI":"Anthropic")+" に送り、送信ごとに API 料金がかかります。"));
            if(webAllowed)text+="\nWeb 検索を許可中です。画面共有中は検索しません。";
            if(watch!=null)text+="共有中の画面も質問ごとに送"+(LocalCalls?"ります。共有だけ止めることも、始め直すこともできます。":"り、")+"通話を終えると共有も止まります。";
            return text+end+(LocalCalls?watch!=null?"開始から 30 分で自動で終わります。":
                "開始から 30 分たつか、会話画面が手前のまま無言が 90 秒続くと、自動で終わります。":
                "無言が続いたときと、"+MaxTurns+" 往復で自動で終わります。");
        }
        const string CallLimit="無言が 90 秒続いたときと、開始から 30 分で自動で終わります。";
        static RadioButton WayCard(string name,string note)
        {
            var text=new StackPanel();
            text.Children.Add(Label(name,14,Ink,true));
            var detail=Label(note,12,Muted);Pad(detail,0,2,0,0);text.Children.Add(detail);
            var card=new Border{Child=text,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1.5),Padding=new Thickness(13,7,12,9)};
            var option=new RadioButton{Content=card,Cursor=Cursors.Hand,Margin=new Thickness(0,0,0,7),
                Template=new ControlTemplate(typeof(RadioButton)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))}};
            AutomationProperties.SetName(option,name);AutomationProperties.SetHelpText(option,note);
            Action paint=delegate{
                bool on=option.IsChecked==true;
                card.Opacity=option.IsEnabled?1:.5;
                card.BorderBrush=B(on?Accent:option.IsMouseOver?"#B69F83":"#DAD9E5");card.Background=B(on?"#EEEDF8":"#FFFFFF");
            };
            option.Checked+=delegate{paint();};option.Unchecked+=delegate{paint();};option.IsEnabledChanged+=delegate{paint();};
            option.MouseEnter+=delegate{paint();};option.MouseLeave+=delegate{paint();};
            option.KeyDown+=delegate(object sender,KeyEventArgs e){
                int step=e.Key==Key.Down?1:e.Key==Key.Up?-1:0;
                var all=((Panel)option.Parent).Children;
                for(int i=all.IndexOf(option)+step;step!=0&&i>=0&&i<all.Count;i+=step){
                    var next=(RadioButton)all[i];
                    if(next.IsEnabled){next.IsChecked=true;next.Focus();e.Handled=true;return;}
                }
            };
            paint();return option;
        }
    }
}
