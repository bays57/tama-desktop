using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace NagiDesk
{
    internal sealed partial class Chat : Window
    {
        const string Ink="#292F4B", Muted="#5B627D", Accent="#444E7D", Pale="#ECEAF3", Page="#FDFBF9", Gold="#F1CC96";
        internal static readonly FontFamily Face=new FontFamily("Yu Gothic UI, Meiryo UI, Segoe UI");
        internal static SolidColorBrush B(string value)
        {
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));b.Freeze();return b;
        }
        internal static TextBlock Label(string text,double sz,string color,bool bold=false)
        {
            return new TextBlock{Text=text,FontSize=sz,FontFamily=Face,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        }
        internal static Button Btn(string text,Action act,string bg=Pale,string fg=Accent,int size=13)
        {
            var border=new FrameworkElementFactory(typeof(Border));border.Name="surface";
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
            var cp=new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            border.AppendChild(cp);
            var template=new ControlTemplate(typeof(Button)){VisualTree=border};
            var hover=new Trigger{Property=Button.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(UIElement.OpacityProperty,.78,"surface"));template.Triggers.Add(hover);
            var press=new Trigger{Property=Button.IsPressedProperty,Value=true};
            press.Setters.Add(new Setter(UIElement.OpacityProperty,.60,"surface"));template.Triggers.Add(press);
            var disabled=new Trigger{Property=Button.IsEnabledProperty,Value=false};
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.43,"surface"));template.Triggers.Add(disabled);
            var b=new Button{Content=text,FontFamily=Face,FontWeight=FontWeights.SemiBold,FontSize=size,Foreground=B(fg),Background=B(bg),
                Cursor=Cursors.Hand,Padding=new Thickness(10,5,10,5),MinHeight=30,Template=template};
            b.Click+=delegate{act();};return b;
        }

        // Only static, application-owned markup is parsed. Keep native ComboBox keyboard behaviour.
        static readonly Style SelectorStyle=(Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'>
  <Setter Property='Background' Value='#FFFEFA'/>
  <Setter Property='Foreground' Value='#292F4B'/>
  <Setter Property='BorderBrush' Value='#D5D0DF'/>
  <Setter Property='ItemContainerStyle'>
    <Setter.Value>
      <Style TargetType='ComboBoxItem'>
        <Setter Property='Foreground' Value='#292F4B'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ComboBoxItem'>
              <Border x:Name='item' Padding='9,7' Background='Transparent' CornerRadius='5'>
                <ContentPresenter/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='IsSelected' Value='True'>
                  <Setter TargetName='item' Property='Background' Value='#ECEAF3'/>
                </Trigger>
                <Trigger Property='IsHighlighted' Value='True'>
                  <Setter TargetName='item' Property='Background' Value='#E4E6F7'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Style>
    </Setter.Value>
  </Setter>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ComboBox'>
        <Grid>
          <Border x:Name='frame' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                  BorderThickness='1' CornerRadius='8'>
            <DockPanel Margin='10,0'>
              <Path DockPanel.Dock='Right' VerticalAlignment='Center' Margin='8,0,0,0'
                    Stroke='{TemplateBinding Foreground}' StrokeThickness='1.3' Data='M0,0 L4,4 L8,0'/>
              <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' VerticalAlignment='Center'/>
            </DockPanel>
          </Border>
          <ToggleButton Focusable='False' Cursor='Hand' ClickMode='Press'
             IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
            <ToggleButton.Template>
              <ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'/></ControlTemplate>
            </ToggleButton.Template>
          </ToggleButton>
          <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False'
                 IsOpen='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
            <Border Margin='0,2' Padding='3' MinWidth='{TemplateBinding ActualWidth}'
                    Background='#FFFEFA' CornerRadius='8' BorderThickness='1' BorderBrush='#C1B7C9'>
              <ScrollViewer VerticalScrollBarVisibility='Auto' MaxHeight='185'><ItemsPresenter/></ScrollViewer>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='frame' Property='BorderBrush' Value='#BB9450'/>
          </Trigger>
          <Trigger Property='IsKeyboardFocusWithin' Value='True'>
            <Setter TargetName='frame' Property='BorderBrush' Value='#BB9450'/>
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.62'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>");

        static void Place(DockPanel host,UIElement c,Dock side)
        {
            DockPanel.SetDock(c,side);host.Children.Add(c);
        }
        static void Pad(FrameworkElement item,double l,double t,double r,double b){item.Margin=new Thickness(l,t,r,b);}
        static void Pick(Button btn,bool selected)
        {
            btn.Background=B(selected?Accent:Pale);btn.Foreground=B(selected?Page:Ink);
        }
        readonly List<string>[] threads=new List<string>[12];
        readonly PasswordBox key=new PasswordBox();
        readonly StackPanel lines=new StackPanel();
        readonly ScrollViewer scroll=new ScrollViewer();
        readonly TextBox entry=new TextBox();
        readonly CheckBox sound=new CheckBox{Content="読み上げ",VerticalAlignment=VerticalAlignment.Center,FontSize=12,Foreground=B(Muted)};
        readonly ComboBox provider=new ComboBox();
        readonly TextBlock placeholder;
        readonly ProgressBar meter=new ProgressBar{Minimum=0,Maximum=1,Height=4,Margin=new Thickness(2,0,2,6),
            Foreground=B("#656CB3"),Background=B("#E3E0ED"),BorderThickness=new Thickness(0),Visibility=Visibility.Collapsed};
        readonly TextBlock status=Label("",12,Muted),info=Label("",12,Muted);
        readonly Button chatMode,gameMode,attach,send,mike,chip;
        readonly DockPanel apiRow=new DockPanel();
        readonly IVoice voice;
        VoiceStyle chosenStyle;
        double previewMouth=-1;
        public double Mouth {get{return previewMouth>=0?previewMouth:direct!=null?direct.Mouth:realtime==null?voice.Mouth:realtime.Mouth;}}
        readonly Button note,hands,keep,logOpen,logAgain,personalityButton;
        readonly DockPanel gameRow=new DockPanel();
        readonly string[] drafts=new string[12];
        int draftIndex=-1;
        string logPath;
        bool handsFree,savedKey;
        int voiceTurns;
        readonly Action<string> move;
        Attachment attachment;
        int mode;
        bool listening,playing,closing,initializing=true;
        CancellationTokenSource pending;
        public event Action RequestHide,RequestQuit;
        bool DemoMode{get{return provider.SelectedIndex==0;}}
        string Mode{get{return mode==0?"日常":"ゲーム制作";}}
        int Slot{get{return provider.SelectedIndex*2+mode;}}
        List<string> History{get{return threads[Slot];}}
        bool DirectMode{get{return provider.SelectedIndex==5;}}
        bool LiveMode{get{return provider.SelectedIndex==4||DirectMode;}}
        bool WithKey{get{return provider.SelectedIndex==1||provider.SelectedIndex==2||provider.SelectedIndex==4;}}
        bool UseCodex{get{return provider.SelectedIndex==3;}}
        string ProviderName {get{return DemoMode?"オフライン":UseCodex?"Codex":provider.SelectedIndex!=2?"OpenAI":"Anthropic";}}
        public Chat(Action<string> motion):this(motion,null){}
        internal Chat(Action<string> motion,IVoice audio,string lookKey=LookKey)
        {
            appearanceKey=lookKey;
            chosenStyle=lookKey==LookKey?VoiceStyle.Load():VoiceStyle.Plain;
            roamKey=lookKey==LookKey?RoamKey:lookKey+"-roam";
            WalkMode=ReadRoam(roamKey);
            for(int i=0;i<threads.Length;i++)threads[i]=new List<string>();
            move=motion;voice=audio??new Voice(Dispatcher);
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("NagiPersona"),Encoding.UTF8))originalPersona=reader.ReadToEnd();
            personalityKey=lookKey==LookKey?"personality-v1":lookKey+"-personality";
            profile=Personality.Load(personalityKey,out personalityUnreadable);
            SetAppearance(ReadAppearance());
            Title="たまと話す";Width=466;Height=Math.Min(626,SystemParameters.WorkArea.Height-8);
            WindowStyle=WindowStyle.None;WindowStartupLocation=WindowStartupLocation.Manual;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=true;Topmost=true;
            FontFamily=Face;FontSize=13;UseLayoutRounding=true;
            var frame=new Border{Background=B(Page),CornerRadius=new CornerRadius(18),
                BorderThickness=new Thickness(1),BorderBrush=B("#CAC0CA"),Margin=new Thickness(10),
                Effect=new DropShadowEffect{Color=Color.FromRgb(20,42,52),Opacity=.17,BlurRadius=17,ShadowDepth=2,Direction=270}};
            Content=frame;
            var layout=new DockPanel();frame.Child=layout;
            var title=new DockPanel();
            var header=new Border{Child=title,Background=B(Ink),CornerRadius=new CornerRadius(17,17,0,0),
                BorderThickness=new Thickness(0,0,0,1),BorderBrush=B(Gold),Padding=new Thickness(17,12,12,12)};
            Place(layout,header,Dock.Top);
            var dock=new DockPanel();Pad(dock,16,14,16,14);layout.Children.Add(dock);
            portrait.Width=portrait.Height=37;portrait.Stretch=Stretch.Uniform;
            RenderOptions.SetBitmapScalingMode(portrait,BitmapScalingMode.HighQuality);
            Pad(portrait,0,0,8,0);Place(title,portrait,Dock.Left);
            portrait.Cursor=Cursors.Hand;portrait.ToolTip="姿の設定";
            portrait.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){e.Handled=true;OpenLooks();};
            var name=Label("たま",21,Page,true);name.FontFamily=new FontFamily("Yu Mincho, Yu Gothic UI");Pad(name,0,0,10,0);Place(title,name,Dock.Left);
            var close=Btn("×",delegate{RequestHide();},Ink,Page,18);close.ToolTip="会話を閉じる（共有や通話も終了）";Pad(close,4,0,0,0);Place(title,close,Dock.Right);
            var more=Btn("•••",ShowOptions,Ink,Gold,12);more.ToolTip="設定・履歴の保存・リセット・終了";Place(title,more,Dock.Right);
            note=Btn("メモ",EditNote,Ink,Page);note.ToolTip="この会話で覚えておくこと";Place(title,note,Dock.Right);
            personalityButton=Btn("人格設定",()=>OpenPersonality(),Ink,Gold);
            personalityButton.ToolTip="たまの性格・プロフィール・話し方・共通の記憶";
            note.Padding=personalityButton.Padding=more.Padding=new Thickness(6,5,6,5);
            Place(title,personalityButton,Dock.Right);
            hands=Btn("声で話す",ToggleConversation,"#485379",Page);Pad(hands,3,0,3,0);Place(title,hands,Dock.Right);
            title.Children.Add(epithet);
            var line=new DockPanel();Place(dock,line,Dock.Top);
            chatMode=Btn("日常",delegate{if(mode!=0)SetMode(0);else FocusEntry();});
            gameMode=Btn("ゲーム制作",delegate{if(mode!=1)SetMode(1);else FocusEntry();});
            Pad(gameMode,5,0,10,0);Place(line,chatMode,Dock.Left);Place(line,gameMode,Dock.Left);
            provider.Style=SelectorStyle;
            provider.ItemsSource=new[]{"オフラインデモ","GPT-6.3 Astra  ·  API","Claude Opus 5.5  ·  API","GPT-6.3 Astra  ·  Codex","GPT-Live 1.2  ·  API 通話","Codex  ·  直接通話（試験版）"};
            provider.SelectedIndex=CodexChat.Available?3:0;provider.Height=31;provider.VerticalContentAlignment=VerticalAlignment.Center;
            provider.ToolTip="会話に使用するAI"; line.Children.Add(provider);
            provider.PreviewMouseWheel+=KeepSelection;
            provider.SelectionChanged+=delegate{
                if(initializing||provider.SelectedIndex<0)return;
                string retained=(draftIndex/2==1&&provider.SelectedIndex==4||draftIndex/2==4&&provider.SelectedIndex==1)?key.Password:"";
                key.Clear();logPath=null;logAgain.ToolTip=null;SetMode(mode);
                if(WithKey){LoadKey();if(retained!="")key.Password=retained;if(IsActive&&key.Password.Length==0)key.Focus();}
            };
            Pad(apiRow,0,9,0,0);Place(dock,apiRow,Dock.Top);
            var label=Label("API キー",12,Ink,true);Pad(label,0,0,9,0);Place(apiRow,label,Dock.Left);
            key.FontSize=14;key.Padding=new Thickness(6,4,6,4);key.MaxLength=512;key.BorderBrush=B("#C4BDCF");key.VerticalContentAlignment=VerticalAlignment.Center;
            key.ToolTip="「保存」を押した場合だけ、この Windows ユーザー用に暗号化して保存します。";
            keep=Btn("保存",ChangeKey,Pale,Ink,12);Pad(keep,7,0,0,0);Place(apiRow,keep,Dock.Right);
            key.PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;FocusEntry();}};
            apiRow.Children.Add(key);
            Pad(info,2,8,0,10);Place(dock,info,Dock.Top);
            BuildSyncRow(dock);
            Pad(gameRow,0,0,0,8);Place(dock,gameRow,Dock.Top);
            BuildGameBar();
            logOpen=Btn("ログを選ぶ",ChooseLog,Pale,Ink,12);Place(gameRow,logOpen,Dock.Left);
            logAgain=Btn("最新の80行を添付",ReloadLog,Pale,Ink,12);Pad(logAgain,6,0,8,0);Place(gameRow,logAgain,Dock.Left);
            gameRow.Children.Add(sharing);
            var actions=new DockPanel{LastChildFill=false};Pad(actions,0,9,0,0);Place(dock,actions,Dock.Bottom);
            send=Btn("送信",SendOrStop,Accent,"#FFFFFF",14);send.MinWidth=74;send.MinHeight=35;Place(actions,send,Dock.Right);
            attach=Btn("＋ 添付",ChooseFile,Pale,Ink);attach.ToolTip="コード・メモ・ログ、AI接続時はPNGとJPEGも対応";Place(actions,attach,Dock.Left);
            mike=Btn("音声入力",ToggleListen,Pale,Ink);Pad(mike,6,0,12,0);Place(actions,mike,Dock.Left);
            sound.Unchecked+=delegate{if(playing)StopAudio();ReleaseSpeech();};Place(actions,sound,Dock.Left);
            var inputBox=new Border{Padding=new Thickness(10,7,9,7),Background=Brushes.White,BorderThickness=new Thickness(1),BorderBrush=B("#CEC9DA"),CornerRadius=new CornerRadius(10)};
            Place(dock,inputBox,Dock.Bottom);entry.MaxLength=6000;entry.FontSize=14;entry.Foreground=B(Ink);entry.AcceptsReturn=true;
            entry.BorderThickness=new Thickness(0);entry.TextWrapping=TextWrapping.Wrap;entry.Height=47;entry.Background=Brushes.Transparent;
            entry.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            var inputGrid=new Grid();inputBox.Child=inputGrid;inputGrid.Children.Add(entry);
            placeholder=Label("たまと話す…",14,"#737994");placeholder.IsHitTestVisible=false;placeholder.VerticalAlignment=VerticalAlignment.Top;Pad(placeholder,3,1,0,0);
            inputGrid.Children.Add(placeholder);
            entry.TextChanged+=delegate{
                placeholder.Visibility=entry.Text.Length==0?Visibility.Visible:Visibility.Hidden;
                if(watch==null)return;
                askGame.IsEnabled=entry.Text.Length==0&&pending==null&&!handsFree&&!listening;
                if(entry.Text.Length>0)CancelSuggestion();
            };
            entry.PreviewKeyDown+=delegate(object s,KeyEventArgs e){
                if(e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control&&CanAttach&&PastePicture()){e.Handled=true;return;}
                if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;if(pending==null&&!listening&&!handsFree)Submit();}};
            chip=Btn("",InspectAttachment,"#EFE5CE",Ink,12);chip.HorizontalAlignment=HorizontalAlignment.Left;
            chip.Visibility=Visibility.Collapsed;Pad(chip,0,2,0,6);Place(dock,chip,Dock.Bottom);
            Place(dock,meter,Dock.Bottom);
            Pad(status,2,6,0,7);status.MaxHeight=58;Place(dock,status,Dock.Bottom);
            scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;scroll.Content=lines;
            var surface=new Border{Child=scroll,Padding=new Thickness(12,14,10,8),CornerRadius=new CornerRadius(12),Background=B("#F3F1F7")};
            dock.Children.Add(surface);
            PreviewKeyDown+=delegate(object o,KeyEventArgs e){
                if(e.Key==Key.Escape&&!provider.IsDropDownOpen){e.Handled=true;if(watch!=null||handsFree||listening||playing||pending!=null)Pause();else RequestHide();}};
            Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){
                if(!closing){e.Cancel=true;Dispatcher.BeginInvoke(new Action(delegate{if(!closing)RequestHide();}));}
            };
            AllowDrop=true;
            PreviewDragOver+=delegate(object o,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=CanAttach?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;}};
            PreviewDrop+=DropFiles;
            StateChanged+=delegate{if(WindowState==WindowState.Minimized&&(watch!=null||listening||handsFree||playing))Pause();};
            IsVisibleChanged+=delegate{if(!IsVisible&&watch!=null)Pause();};
            initializing=false;SetMode(0);
            if(personalityUnreadable)SetStatus("人格設定を読み込めなかったため、初期設定で話します。",true);
        }
        static void KeepSelection(object sender,MouseWheelEventArgs e)
        {
            if(!((ComboBox)sender).IsDropDownOpen)e.Handled=true;
        }
        void SetMode(int next)
        {
            Pause();
            if(draftIndex>=0)drafts[draftIndex]=entry.Text;
            mode=next;draftIndex=Slot;
            entry.IsUndoEnabled=false;entry.Text=drafts[draftIndex]??"";entry.CaretIndex=entry.Text.Length;entry.IsUndoEnabled=true;RemoveAttachment();
            placeholder.Text=LiveMode?"通話中の字幕がここに表示されます":"たまと話す…";
            Pick(chatMode,next==0);Pick(gameMode,next==1);
            apiRow.Visibility=WithKey?Visibility.Visible:Visibility.Collapsed;
            gameRow.Visibility=mode==1&&!LiveMode?Visibility.Visible:Visibility.Collapsed;
            logAgain.IsEnabled=logPath!=null;
            string news=OpenTalk();
            UpdateInfo();RenderHistory();SetStatus(news);Controls();FocusEntry();
        }
        void Message(string text,bool user)
        {
            var content=new TextBox {Text=text,IsReadOnly=true,IsReadOnlyCaretVisible=false,BorderThickness=new Thickness(0),
                TabIndex=30,IsTabStop=false,Padding=new Thickness(0),FontSize=14,Background=Brushes.Transparent,
                Foreground=B(user?"#FFFFFF":Ink),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var bubble=new Border{Child=content,CornerRadius=user?new CornerRadius(12,12,3,12):new CornerRadius(3,12,12,12),
                Background=B(user?Accent:"#FFFEFA"),Padding=new Thickness(12,9,12,10),MaxWidth=293,Margin=new Thickness(1,0,2,10),
                HorizontalAlignment=user?HorizontalAlignment.Right:HorizontalAlignment.Left};
            lines.Children.Add(bubble);
        }
        void RenderHistory()
        {
            lines.Children.Clear();
            if(History.Count==0&&LiveMode){LiveIntro();}
            else if(History.Count==0){
                string greet=mode==1?"今日はどこを一緒に遊んでみようか。":DragonLook?"おかえり。しっぽ、どけとくね。ここ座る？":"おかえり。雲の上、ひとり分あけといたよ。";
                Message(greet,false);
                if(DemoMode){
                    var prompt=Label(mode==0?"しぐさを試す":"こんな話から",12,Muted,true);
                    Pad(prompt,3,8,0,6);lines.Children.Add(prompt);
                    var tips=new UniformGrid{Columns=mode==0?3:2};
                    string[] examples=mode==0?(DragonLook?new[]{"嬉しい顔","考える顔","おやすみ","うなずいて","一回転","飛んで"}:
                        new[]{"嬉しい顔","考える顔","おやすみ","うなずいて","一回転","飛んで","手を振って","のびをして","ぴょんと跳ねて"}):
                        new[]{"坂で宝箱が転がる","ジャンプ","アイデア","バグが出た"};
                    foreach(string sample in examples){
                        string value=sample;
                        var tip=Btn(value,delegate{
                            if(!DemoMode||pending!=null||listening||handsFree)return;
                            if(entry.Text.Length>0||attachment!=null){
                                SetStatus("入力中の文や添付を送るか、外してから試せます。");FocusEntry();return;
                            }
                            entry.Text=value;Submit();
                        },"#E2E4F3",Ink,12);
                        Pad(tip,2,2,3,4);tips.Children.Add(tip);
                    }
                    lines.Children.Add(tips);
                }
                else RenderStarters();
            } else for(int j=0;j<History.Count;j++){
                if(j%2==0&&History[j].StartsWith(GameShot.Marker,StringComparison.Ordinal)){
                    var caption=Label(History[j],12,"#216258",true);Pad(caption,2,2,0,4);lines.Children.Add(caption);
                }else Message(History[j],j%2==0);
            }
            if(held[Slot])Aside("保存した会話を読み込めません。元のデータは残してあり、この会話は自動保存していません。アプリを開き直しても同じときは、「•••」の「この会話をリセット」で消すと自動保存を再開します。",true);
            scroll.ScrollToEnd();
        }
        void SetStatus(string s=null,bool error=false)
        {
            status.Text=s??(LiveMode?"音声通話専用　·　開始前にマイクは動きません":LocalMic.Available?"日本語認識  ·  Kotoba-Whisper     /     Enter で送信":"Enter で送信    ·    Shift ＋ Enter で改行");
            status.ToolTip=status.Text;status.Foreground=B(error?"#AD4434":Muted);
        }
        public void FocusEntry(){if(IsVisible&&IsActive)entry.Focus();}
        void ShowOptions()
        {
            var menu=new ContextMenu{FontFamily=Face,FontSize=13};
            if(handsFree||listening||playing)Pause();
            var gestures=new MenuItem{Header="しぐさ・表情",IsEnabled=pending==null&&!listening};
            string[] poses=DragonLook?new[]{"happy","thinkpose","nod","fly","spin","sleep"}:
                new[]{"happy","thinkpose","nod","fly","spin","snack","wave","stretch","bounce","sleep"};
            string[] titles=DragonLook?new[]{"嬉しい顔","考える顔","うなずく","羽ばたく","一回転","おやすみ"}:
                new[]{"嬉しい顔","考える顔","うなずく","羽ばたく","一回転","おやつをあげる","手を振る","のびをする","ぴょんと跳ねる","おやすみ"};
            for(int j=0;j<poses.Length;j++){
                string pose=poses[j];var item=new MenuItem{Header=titles[j]};item.Click+=delegate{StopAudio();move(pose);};gestures.Items.Add(item);
            }
            if(!DragonLook){
                var still=new MenuItem{Header="待機中のしぐさ"};
                for(int i=0;i<Familiar.IdleActs.Length;i++){
                    string act=Familiar.IdleActs[i];
                    var item=new MenuItem{Header=Familiar.IdleNames[i]};
                    item.Click+=delegate{StopAudio();move(act);};
                    still.Items.Add(item);
                }
                gestures.Items.Add(still);
            }
            menu.Items.Add(gestures);
            var character=new MenuItem{Header="人格設定…",IsEnabled=CanEditPersonality};
            character.Click+=delegate{OpenPersonality();};menu.Items.Add(character);
            var looks=new MenuItem{Header="姿の設定…"};
            looks.Click+=delegate{OpenLooks();};menu.Items.Add(looks);
            var travel=new MenuItem{Header="お散歩の設定…",IsEnabled=ReadyToMove};
            travel.Click+=delegate{OpenRoam();};menu.Items.Add(travel);
            var voices=new MenuItem{Header="声の設定…",IsEnabled=CanLink&&!inCall};
            voices.Click+=delegate{OpenVoiceSettings();};menu.Items.Add(voices);
            var save=new MenuItem{Header="会話をテキストで保存…",IsEnabled=History.Count>0};
            save.Click+=delegate{
                var dlg=new Microsoft.Win32.SaveFileDialog{Filter="テキスト|*.txt",FileName="Tama-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".txt",OverwritePrompt=true};
                if(dlg.ShowDialog(this)!=true)return;
                try{
                    var sb=new StringBuilder();
                    for(int i=0;i<History.Count;i++)sb.AppendLine((i%2!=0?"たま　":History[i].StartsWith(GameShot.Marker,StringComparison.Ordinal)?"":"自分　")+History[i]);
                    File.WriteAllText(dlg.FileName,sb.ToString(),new UTF8Encoding(true));SetStatus("この会話を保存しました。");
                }catch{SetStatus("保存できませんでした。保存先を確認してください。",true);}
            };menu.Items.Add(save);
            var clear=new MenuItem{Header="この会話をリセット",IsEnabled=History.Count>0||held[Slot]};
            clear.Click+=delegate{
                string question="今の会話をリセットしますか？"+(talks==null||DemoMode?"":"\n自動保存した分も消えます。");
                if(MessageBox.Show(this,question,"たま",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)ResetTalk();
            };
            menu.Items.Add(clear);
            var exit=new MenuItem{Header="たまを終了"};exit.Click+=delegate{RequestQuit();};menu.Items.Add(exit);menu.IsOpen=true;
        }
        internal static string Gesture(string s,bool dragon=false)
        {
            // Match direct requests only. A description such as 「敵が飛んでくる」 is not a command.
            if(String.IsNullOrWhiteSpace(s)||s.Length>80)return null;
            string text=Regex.Replace(s,@"[\s、。,.！？!?〜～♪]+","").Trim();
            text=Regex.Replace(text,@"^(?:ねえ|ねぇ)?(?:(?:タマ|たま|玉|多摩|(?i:tama))ー?)?(?:ちゃん|くん|君|さん)?(?:ちょっと|もう一度|もう一回)?","");
            // Only an offer, before stripping the ending of 「おやつだよ」.
            if(!dragon&&Regex.IsMatch(text,@"^(?:はい|ほら|に)?(?:おやつ|オヤツ|(?:星(?:の|形の|型の))?クッキー)(?:だよ|を?(?:[あ上]げる|あげます|どうぞ|[食た]べて)(?:ね|よ)?)$"))
                return "snack";
            text=Regex.Replace(text,@"(?:みて|みせて|見せて)?(?:ほしい|欲しい|ください|くれる|お願い|ね|よ|くれないかな)$","");
            if(Regex.IsMatch(text,@"^(うなずいて|頷いて|うなづいて)(みて|みせて|見せて)?$"))return "nod";
            if(text=="笑って"||text=="笑ってみて")return "happy";
            if(text=="考え込んで"||text=="考え込んでみて")return "thinkpose";
            if(Regex.IsMatch(text,@"^(嬉しい顔|うれしい顔|嬉しそうな顔|うれしそうな顔|笑顔)(を|に)?(して|みせて|見せて)?(みて)?$"))return "happy";
            if(Regex.IsMatch(text,@"^(考える顔|考え中の顔|考えてる顔)(を|に)?(して|みせて|見せて)?(みて)?$"))return "thinkpose";
            if(Regex.IsMatch(text,@"^(飛んで|とんで)(みて|みせて|見せて)?$"))return "fly";
            if(!dragon){
                if(Regex.IsMatch(text,@"^星を?追いかけて(?:みて)?$"))return "stargaze";
                if(Regex.IsMatch(text,@"^(?:あくび|欠伸)を?して(?:みて)?$"))return "yawn";
                if(Regex.IsMatch(text,@"^くしゃみを?して(?:みて)?$"))return "sneeze";
                if(Regex.IsMatch(text,@"^(?:手|おてて)(?:を)?(?:振って|ふって)(?:みて|みせて|見せて)?$"))return "wave";
                if(Regex.IsMatch(text,@"^(?:のび|伸び|背伸び)(?:を)?して(?:みて)?$"))return "stretch";
                if(Regex.IsMatch(text,@"^(?:ぴょんと|ぴょんって)?(?:跳ねて|はねて|ジャンプして)(?:みて)?$"))return "bounce";
            }
            if(Regex.IsMatch(text,@"^(?:[一1１]回転(?:して)?|(?:くるっと)?回って)(みて|みせて|見せて)?$"))return "spin";
            if(Regex.IsMatch(text,@"^おやすみ(?:なさい)?(?:(?:タマ|たま|玉|多摩|(?i:tama))ー?)?$"))return "sleep";
            if(Regex.IsMatch(text,@"^(?:今日も|いつも|どうも|本当に|ほんとに|すごく|とても|めっちゃ|やっぱり)*(?:ありがとう(?:ございます|ございました)?|感謝(?:してる|します)?|助かった|かわいい|可愛い)(?:なあ|な|ね|よ|です|だね|タマ|たま)?$"))return "happy";
            return null;
        }
        public void Finish(){
            closing=true;Sync.Dispose();Pause();
            if(judging!=null)judging.Cancel();
            if(talks!=null)talks.Flush(3000);
            if(localMic!=null)localMic.Dispose();voice.Dispose();key.Clear();Close();
        }
    }
}
