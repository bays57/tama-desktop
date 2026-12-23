using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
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

        // Line icons on an 18 unit square. Icon fonts differ between Windows versions.
        internal const string PlusIcon="M9,3 V15 M3,9 H15",StopIcon="M5,5 H13 V13 H5 Z",
            MikeIcon="M9,2 A2.5,2.5 0 0 0 6.5,4.5 V8 A2.5,2.5 0 0 0 11.5,8 V4.5 A2.5,2.5 0 0 0 9,2 Z M4,8 A5,5 0 0 0 14,8 M9,13 V16 M6.5,16 H11.5";
        static Button IconBtn(string shape,string name,Action act)
        {
            var b=Btn("",act,Pale,Ink);b.Width=b.Height=36;b.Padding=new Thickness(0);
            Mark(b,shape,name);return b;
        }
        static void Mark(Button b,string shape,string name)
        {
            b.Content=new System.Windows.Shapes.Path{Data=Geometry.Parse(shape),Width=18,Height=18,Stroke=B(Ink),StrokeThickness=1.6,
                Fill=shape==StopIcon?B(Ink):null,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            b.ToolTip=name;AutomationProperties.SetName(b,name);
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
        // The connection under the name in the header. Its list explains each choice, so the window does not have to.
        static readonly Style ConnectionStyle=Connections();
        static Style Connections()
        {
            var style=(Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'>
  <Setter Property='Foreground' Value='#CDD0E6'/>
  <Setter Property='ItemTemplate'>
    <Setter.Value>
      <DataTemplate>
        <StackPanel>
          <TextBlock Text='{Binding Name}' FontSize='13'/>
          <TextBlock Text='{Binding Note}' FontSize='12' Foreground='#5B627D' Margin='0,1,0,0'/>
        </StackPanel>
      </DataTemplate>
    </Setter.Value>
  </Setter>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ComboBox'>
        <Grid>
          <Border x:Name='frame' CornerRadius='6' Padding='8,4' Background='Transparent'>
            <DockPanel>
              <Path DockPanel.Dock='Right' VerticalAlignment='Center' Margin='8,0,0,0'
                    Stroke='{TemplateBinding Foreground}' StrokeThickness='1.3' Data='M0,0 L4,4 L8,0'/>
              <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' VerticalAlignment='Center'/>
            </DockPanel>
          </Border>
          <ToggleButton Focusable='False' Cursor='Hand' ClickMode='Press' ToolTip='{TemplateBinding Tag}'
             IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
            <ToggleButton.Template>
              <ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'/></ControlTemplate>
            </ToggleButton.Template>
          </ToggleButton>
          <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False'
                 IsOpen='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
            <Border Margin='0,3' Padding='4' Width='290' Background='#FFFEFA' CornerRadius='9' BorderThickness='1' BorderBrush='#C1B7C9'>
              <DockPanel>
                <TextBlock DockPanel.Dock='Bottom' Margin='9,7,9,6' TextWrapping='Wrap' FontSize='12' Foreground='#5B627D'
                           Text='話した内容とメモ、直近6往復、添付を、選んだ AI に送ります。'/>
                <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' MaxHeight='456'><ItemsPresenter/></ScrollViewer>
              </DockPanel>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='frame' Property='Background' Value='#3B4263'/></Trigger>
          <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='frame' Property='Background' Value='#3B4263'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.62'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>");
            style.BasedOn=SelectorStyle;return style;
        }
        // Binding needs public properties. The closed list shows only the name.
        sealed class Connection
        {
            // Conversations, notes and keys are stored under this number, so it must never change.
            // The order of the list is free.
            internal readonly int Number;
            public string Name {get;private set;}
            public string Note {get;private set;}
            internal Connection(int number,string name,string note){Number=number;Name=name;Note=note;}
            public override string ToString(){return Name;}
        }

        static void Place(DockPanel host,UIElement c,Dock side)
        {
            DockPanel.SetDock(c,side);host.Children.Add(c);
        }
        static void Pad(FrameworkElement item,double l,double t,double r,double b){item.Margin=new Thickness(l,t,r,b);}
        static void Pick(Button btn,bool selected)
        {
            btn.Background=B(selected?Accent:Pale);btn.Foreground=B(selected?Page:Ink);
        }
        static void Topic(Button btn,bool selected)
        {
            btn.Background=B(selected?"#FFFFFF":Pale);btn.Foreground=B(selected?Ink:Muted);
            AutomationProperties.SetItemStatus(btn,selected?"選択中":"");
        }
        // Two topics per connection, including the subscription's independent history.
        const int Slots=16;
        readonly List<string>[] threads=new List<string>[Slots];
        readonly PasswordBox key=new PasswordBox();
        readonly StackPanel lines=new StackPanel();
        readonly ScrollViewer scroll=new ScrollViewer();
        readonly TextBox entry=new TextBox();
        readonly ComboBox provider=new ComboBox();
        readonly Image appIcon=new Image{Source=AppIcon.Picture,Width=44,Height=44,Stretch=Stretch.Uniform};
        readonly TextBlock placeholder,nameplate=Label("",18,Page,true);
        readonly ProgressBar meter=new ProgressBar{Minimum=0,Maximum=1,Height=4,Margin=new Thickness(20,0,20,8),
            Foreground=B("#656CB3"),Background=B("#E3E0ED"),BorderThickness=new Thickness(0),Visibility=Visibility.Collapsed};
        readonly TextBlock status=Label("",12,Muted);
        readonly Button chatMode,gameMode,attach,send,mike,chip,typing;
        readonly DockPanel apiRow=new DockPanel();
        readonly IVoice voice;
        VoiceStyle chosenStyle;
        double previewMouth=-1;
        public double Mouth {get{return previewMouth>=0?previewMouth:direct!=null?direct.Mouth:realtime==null?voice.Mouth:realtime.Mouth;}}
        readonly Button options,hands,keep,shut;
        readonly string[] drafts=new string[Slots];
        int draftIndex=-1;
        string logPath;
        bool handsFree,savedKey,typedKey,editKey;
        int voiceTurns;
        readonly Action<string> move;
        Attachment attachment;
        int mode;
        bool listening,playing,closing,initializing=true;
        CancellationTokenSource pending;
        public event Action RequestHide,RequestQuit;
        // Not SelectedValue: in the .NET 4.0 behavior that this build gets, it changes only after SelectionChanged.
        int ProviderId
        {
            get{return ((Connection)provider.SelectedItem).Number;}
            set{foreach(Connection item in provider.Items)if(item.Number==value){provider.SelectedItem=item;break;}}
        }
        bool DemoMode{get{return ProviderId==0;}}
        string Mode{get{return mode==0?"日常":"ゲーム制作";}}
        int Slot{get{return ProviderId*2+mode;}}
        List<string> History{get{return threads[Slot];}}
        bool DirectMode{get{return ProviderId==5;}}
        bool LiveMode{get{return ProviderId==4||DirectMode;}}
        bool UseClaude{get{return ProviderId==2||ProviderId==6;}}
        bool UsePlan{get{return ProviderId==7;}}
        bool WithKey{get{return ProviderId==1||ProviderId==4||UseClaude;}}
        bool UseCodex{get{return ProviderId==3;}}
        string ProviderName {get{return DemoMode?"オフライン":UseCodex?"Codex":UseClaude||UsePlan?"Anthropic":"OpenAI";}}
        // The model behind a connection that uses an API key.
        static string ModelFor(int connection){return connection==6||connection==7?Brain.Opus56:connection==2?Brain.Opus55:Brain.Astra;}
        public Chat(Action<string> motion):this(motion,null){}
        internal Chat(Action<string> motion,IVoice audio,string lookKey=LookKey)
        {
            appearanceKey=lookKey;
            chosenStyle=lookKey==LookKey?VoiceStyle.Load():VoiceStyle.Plain;
            roamKey=lookKey==LookKey?RoamKey:lookKey+"-roam";
            WalkMode=ReadRoam(roamKey);
            for(int i=0;i<threads.Length;i++)threads[i]=new List<string>();
            move=motion;voice=audio??new Voice(Dispatcher);aloud=LoadAloud(AloudKey);
            originalPersona=Text("NagiPersona");
            personalityKey=lookKey==LookKey?"personality-v1":lookKey+"-personality";
            SetAppearance(ReadAppearance());
            Width=466;Height=Math.Min(626,SystemParameters.WorkArea.Height-8);
            WindowStyle=WindowStyle.None;WindowStartupLocation=WindowStartupLocation.Manual;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=true;Topmost=true;
            FontFamily=Face;FontSize=13;UseLayoutRounding=true;
            var frame=new Border{Background=B(Page),CornerRadius=new CornerRadius(18),
                BorderThickness=new Thickness(1),BorderBrush=B("#CAC0CA"),Margin=new Thickness(10),
                Effect=new DropShadowEffect{Color=Color.FromRgb(20,42,52),Opacity=.17,BlurRadius=17,ShadowDepth=2,Direction=270}};
            Content=frame;
            // Sizes and gaps in this window are multiples of 4, a border included. They stay whole pixels at 125, 150 and 175 %.
            // With others, rounding leaves a button less room than it needs, and its edge is cut.
            var layout=new DockPanel();frame.Child=layout;
            var title=new DockPanel();
            var header=new Border{Child=title,Background=B(Ink),CornerRadius=new CornerRadius(17,17,0,0),Padding=new Thickness(16,8,12,8)};
            Place(layout,header,Dock.Top);
            Pad(appIcon,0,0,4,0);Place(title,appIcon,Dock.Left);
            appIcon.Cursor=Cursors.Hand;appIcon.ToolTip="姿の設定";
            appIcon.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){e.Handled=true;OpenLooks();};
            shut=Btn("×",delegate{RequestHide();},Ink,Page,18);Place(title,shut,Dock.Right);
            options=Btn("設定",ShowOptions,Ink,Page);options.ToolTip="人格や姿の設定、この会話のメモ・保存・リセット";Place(title,options,Dock.Right);
            hands=Btn("声で話す",ToggleConversation,"#485379",Page);hands.VerticalAlignment=VerticalAlignment.Center;Pad(hands,8,0,4,0);Place(title,hands,Dock.Right);
            shut.Padding=options.Padding=new Thickness(8,4,8,4);hands.Padding=new Thickness(12,4,12,4);hands.MinHeight=32;
            var who=new StackPanel{VerticalAlignment=VerticalAlignment.Center};title.Children.Add(who);
            nameplate.FontFamily=new FontFamily("Yu Mincho, Yu Gothic UI");Pad(nameplate,8,0,0,0);who.Children.Add(nameplate);
            provider.Style=ConnectionStyle;provider.FontSize=12;provider.HorizontalAlignment=HorizontalAlignment.Left;
            AutomationProperties.SetName(provider,"会話に使う AI");
            provider.ItemsSource=new[]{
                new Connection(0,"オフラインデモ","ネットにつながず、定型の返事としぐさを試す"),
                new Connection(1,"GPT-6.3 Astra  ·  API","OpenAI  ·  使った分だけ料金がかかる"),
                new Connection(7,"Opus 5.6  ·  契約枠","Claude Code  ·  Claude プランで使う"),
                new Connection(6,"Claude Opus 5.6  ·  API","連携した月間 API クレジットまたは従量課金"),
                new Connection(2,"Claude Opus 5.5  ·  API","Anthropic  ·  使った分だけ料金がかかる"),
                new Connection(3,"GPT-6.3 Astra  ·  Codex","OpenAI  ·  Codex の利用枠を使う"),
                new Connection(4,"GPT-Live 1.2  ·  API 通話","通話専用  ·  1分 0.05 米ドル"),
                new Connection(5,"Codex  ·  直接通話（試験版）","通話専用  ·  Codex の利用枠を使う")};
            ProviderId=CodexChat.Available?3:0;who.Children.Add(provider);
            provider.PreviewMouseWheel+=KeepSelection;
            provider.SelectionChanged+=delegate{
                if(initializing||provider.SelectedIndex<0)return;
                string retained=KeyFor(draftIndex/2)==KeyId?key.Password:"";
                key.Clear();logPath=null;savedKey=editKey=false;SetMode(mode);
                if(WithKey){LoadKey();if(retained!=""&&retained!=key.Password)key.Password=retained;if(IsActive&&key.Password.Length==0)key.Focus();}
            };

            var line=new DockPanel{LastChildFill=false};Pad(line,16,12,16,12);Place(layout,line,Dock.Top);
            chatMode=Btn("日常",delegate{if(mode!=0)SetMode(0);else FocusEntry();});
            gameMode=Btn("ゲーム制作",delegate{if(mode!=1)SetMode(1);else FocusEntry();});
            chatMode.Padding=gameMode.Padding=new Thickness(12,0,12,0);chatMode.MinHeight=gameMode.MinHeight=24;
            var topics=new StackPanel{Orientation=Orientation.Horizontal};topics.Children.Add(chatMode);topics.Children.Add(gameMode);
            Place(line,new Border{Child=topics,Background=B(Pale),CornerRadius=new CornerRadius(10),Padding=new Thickness(4)},Dock.Left);
            BuildSharing(line,layout);
            Pad(apiRow,16,0,16,12);Place(layout,apiRow,Dock.Top);
            var label=Label("API キー",12,Ink,true);Pad(label,0,0,8,0);Place(apiRow,label,Dock.Left);
            key.FontSize=14;key.Padding=new Thickness(6,4,6,4);key.MaxLength=512;key.BorderBrush=B("#C4BDCF");key.VerticalContentAlignment=VerticalAlignment.Center;
            key.ToolTip="「保存」を押した場合だけ、この Windows ユーザー用に暗号化して保存します。";
            keep=Btn("保存",ChangeKey,Pale,Ink,12);keep.Padding=new Thickness(12,4,12,4);keep.MinHeight=32;Pad(keep,8,0,0,0);Place(apiRow,keep,Dock.Right);
            key.PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;FocusEntry();}};
            key.PasswordChanged+=delegate{typedKey=true;KeyCaption();};
            apiRow.Children.Add(key);
            BuildSyncRow(layout);

            var input=new StackPanel();
            var inputBox=new Border{Child=input,Margin=new Thickness(16,12,16,16),Padding=new Thickness(11,7,7,7),Background=Brushes.White,
                BorderThickness=new Thickness(1),BorderBrush=B("#CEC9DA"),CornerRadius=new CornerRadius(12)};
            Place(layout,inputBox,Dock.Bottom);
            chip=Btn("",InspectAttachment,"#EFE5CE",Ink,12);chip.HorizontalAlignment=HorizontalAlignment.Left;
            chip.Padding=new Thickness(12,4,12,4);chip.MinHeight=32;chip.Visibility=Visibility.Collapsed;Pad(chip,0,0,0,8);input.Children.Add(chip);
            entry.MaxLength=6000;entry.FontSize=14;entry.Foreground=B(Ink);entry.AcceptsReturn=true;
            entry.BorderThickness=new Thickness(0);entry.TextWrapping=TextWrapping.Wrap;entry.Height=48;entry.Background=Brushes.Transparent;
            entry.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            var inputGrid=new Grid();input.Children.Add(inputGrid);inputGrid.Children.Add(entry);
            placeholder=Label("",14,"#737994");placeholder.IsHitTestVisible=false;placeholder.VerticalAlignment=VerticalAlignment.Top;Pad(placeholder,3,1,0,0);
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
            var actions=new DockPanel{LastChildFill=false};Pad(actions,0,4,0,0);input.Children.Add(actions);
            send=Btn("送信",SendOrStop,Accent,"#FFFFFF",14);send.MinWidth=76;send.MinHeight=36;send.Padding=new Thickness(12,4,12,4);Place(actions,send,Dock.Right);
            attach=IconBtn(PlusIcon,"資料を添付する",ChooseAttachment);
            attach.ToolTip="コード・メモ・ログ・画像を添付する\nファイルのドロップと、画像の Ctrl ＋ V でも添付できます。";Place(actions,attach,Dock.Left);
            mike=IconBtn(MikeIcon,"声で入力する",ToggleListen);Pad(mike,8,0,0,0);Place(actions,mike,Dock.Left);
            access=Btn("権限・開発",()=>OpenAccess(),Pale,Ink,12);
            Pad(access,8,0,0,0);Place(actions,access,Dock.Left);
            typing=Btn("文字の会話に戻る",LeaveLive,Pale,Ink);typing.Padding=new Thickness(12,4,12,4);Place(actions,typing,Dock.Left);

            var talk=new DockPanel{Background=B("#F3F1F7")};layout.Children.Add(talk);
            Pad(status,20,4,20,8);status.MaxHeight=60;Place(talk,status,Dock.Bottom);
            Place(talk,meter,Dock.Bottom);
            scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;Pad(lines,16,16,16,0);
            scroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;scroll.Content=lines;
            talk.Children.Add(scroll);
            PreviewKeyDown+=delegate(object o,KeyEventArgs e){
                if(e.Key==Key.Escape&&!provider.IsDropDownOpen){e.Handled=true;if(watch!=null||handsFree||listening||playing||pending!=null)Pause();else RequestHide();}};
            Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){
                if(!closing){e.Cancel=true;Dispatcher.BeginInvoke(new Action(delegate{if(!closing)RequestHide();}));}
            };
            AllowDrop=true;
            PreviewDragOver+=delegate(object o,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=CanAttach?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;}};
            PreviewDrop+=DropFiles;
            StateChanged+=delegate{ScreenChanged();};
            IsVisibleChanged+=delegate{ScreenChanged();};
            Activated+=delegate{lastSound=clock.ElapsedMilliseconds;}; // Silence counts from here. See TimeUp.
            Introduce();
            initializing=false;SetMode(0);
            if(personalityUnreadable)SetStatus(UnreadableNotice,true);
        }
        // The name in this window. The placeholder below has it too, but also depends on what is going on.
        void Introduce(){Title=Body.Who+"と話す";nameplate.Text=Body.Who;if(!initializing)Controls();}
        internal bool OnScreen{get{return IsVisible&&WindowState!=WindowState.Minimized;}}
        bool InFront{get{return OnScreen&&IsActive;}}
        // What happened while this window was closed. The pet shows it until the window is opened.
        internal string News{get;private set;}
        // Closed, minimized or shown again. A call goes on without this window, together with a shared screen,
        // and so does a reply on its way. Dictation, reading aloud and sharing without a call need the window.
        void ScreenChanged()
        {
            if(closing)return;
            if(!OnScreen&&!handsFree)AllowWeb(false);
            if(OnScreen){News=null;scroll.ScrollToEnd();}
            else if(!handsFree&&(pending==null||watch!=null||developing))Pause();
        }
        static void KeepSelection(object sender,MouseWheelEventArgs e)
        {
            if(!((ComboBox)sender).IsDropDownOpen)e.Handled=true;
        }
        void SetMode(int next)
        {
            webAllowed=false;
            Pause();
            if(draftIndex>=0)drafts[draftIndex]=entry.Text;
            mode=next;draftIndex=Slot;
            if(!LiveMode)written=ProviderId;
            entry.IsUndoEnabled=false;entry.Text=drafts[draftIndex]??"";entry.CaretIndex=entry.Text.Length;entry.IsUndoEnabled=true;RemoveAttachment();
            Topic(chatMode,next==0);Topic(gameMode,next==1);ShowKey();
            string news=OpenTalk();
            UpdateInfo();RenderHistory();SetStatus(news);Controls();FocusEntry();
        }
        // The last connection for typing, to return to after a voice-only one.
        int written;
        void LeaveLive(){if(LiveMode&&!handsFree)ProviderId=written;}
        void Message(string text,bool user,string who=null)
        {
            var content=new TextBox {Text=text,IsReadOnly=true,IsReadOnlyCaretVisible=false,BorderThickness=new Thickness(0),
                TabIndex=30,IsTabStop=false,Padding=new Thickness(0),FontSize=14,Background=Brushes.Transparent,
                Foreground=B(user?"#FFFFFF":Ink),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var bubble=new Border{Child=content,CornerRadius=user?new CornerRadius(12,12,3,12):new CornerRadius(3,12,12,12),
                Background=B(user?Accent:(who??Body.Who)==Look.Reo.Who?"#FFF0EA":"#FFFEFA"),Padding=new Thickness(12,8,12,8),MaxWidth=332,Margin=new Thickness(0,0,0,12),
                HorizontalAlignment=user?HorizontalAlignment.Right:HorizontalAlignment.Left};
            lines.Children.Add(bubble);
        }
        // Rows of short suggestions, as wide as the conversation.
        static UniformGrid Tips(int columns)
        {
            return new UniformGrid{Columns=columns,Margin=new Thickness(-4,0,-4,0)};
        }
        static void AddTip(UniformGrid tips,Button tip)
        {
            tip.Padding=new Thickness(4);tip.MinHeight=32;Pad(tip,4,0,4,8);tips.Children.Add(tip);
        }
        void RenderHistory()
        {
            lines.Children.Clear();
            if(History.Count==0&&LiveMode){LiveIntro();}
            else if(History.Count==0){
                Message(mode==1?Body.AtWork:Body.Greeting,false);
                if(DemoMode){
                    var prompt=Label(mode==0?"しぐさを試す":"こんな話から",12,Muted,true);
                    Pad(prompt,0,4,0,8);lines.Children.Add(prompt);
                    var tips=Tips(mode==0?3:2);
                    string[] examples=mode==0?(DragonLook?new[]{"嬉しい顔","考える顔","おやすみ","うなずいて","一回転","飛んで"}:
                        new[]{"嬉しい顔","考える顔","おやすみ","うなずいて","一回転","飛んで","手を振って","のびをして","ぴょんと跳ねて"}):
                        new[]{"坂で宝箱が転がる","ジャンプ","アイデア","バグが出た"};
                    Action<UniformGrid,string> example=delegate(UniformGrid group,string value){
                        var tip=Btn(value,delegate{
                            if(!DemoMode||pending!=null||listening||handsFree)return;
                            if(entry.Text.Length>0||attachment!=null){
                                SetStatus("入力中の文や添付を送るか、外してから試せます。");FocusEntry();return;
                            }
                            entry.Text=value;Submit();
                        },"#E2E4F3",Ink,12);
                        AddTip(group,tip);
                    };
                    foreach(string sample in examples)example(tips,sample);
                    lines.Children.Add(tips);
                    if(mode==0&&Body==Look.Reo){
                        var extra=Tips(2);
                        foreach(string sample in ReoExamples)example(extra,sample);
                        lines.Children.Add(extra);
                    }
                }
                else RenderStarters();
            } else{
                string last=Body.Who;
                Action<string,string> caption=delegate(string text,string color){
                    var line=Label(text,12,color,true);Pad(line,2,2,0,4);lines.Children.Add(line);
                };
                for(int j=0;j<History.Count;j++){
                    string who=Look.Speaker(History,j),said=Look.Words(History,j);
                    if(who==""){caption(said,"#216258");last=Look.Speaker(History,j+1);continue;}
                    // The name appears only where the other one takes over.
                    if(j%2!=0&&who!=last){caption(who,Muted);last=who;}
                    Message(said,j%2==0,who);
                }
            }
            if(held[Slot])Aside("保存した会話を読み込めません。元のデータは残してあり、この会話は自動保存していません。アプリを開き直しても同じときは、「設定」の「この会話をリセット」で消すと自動保存を再開します。",true);
            scroll.ScrollToEnd();
        }
        void SetStatus(string s=null,bool error=false)
        {
            status.Text=s??"";
            status.ToolTip=s;status.Foreground=B(error?"#AD4434":Muted);
        }
        public void FocusEntry(){if(IsVisible&&IsActive)entry.Focus();}
        void ShowOptions()
        {
            if(!handsFree&&(listening||playing))StopAudio();
            OpenMenu(Options(),options,PlacementMode.Bottom);
        }
        static void OpenMenu(ContextMenu menu,UIElement from,PlacementMode side)
        {
            menu.PlacementTarget=from;menu.Placement=side;menu.IsOpen=true;
        }
        ContextMenu Options()
        {
            var menu=Menus.Create();
            bool idle=pending==null&&!handsFree&&!listening;
            Action<string,Action,bool> add=(name,act,enabled)=>menu.Items.Add(Menus.Item(name,act,enabled));
            add("人格設定…",()=>OpenPersonality(),CanEditPersonality);
            add("姿の設定…",()=>OpenLooks(),true);
            add("声の設定…",()=>OpenVoiceSettings(direct:DirectMode),CanLink&&!inCall);
            add("お散歩の設定…",()=>OpenRoam(),ReadyToMove);
            if(WithKey&&savedKey)add("API キーを変更…",ReplaceKey,idle&&watch==null);
            menu.Items.Add(Menus.Toggle("返事を読み上げる",()=>ReadAloud(!aloud),aloud,!handsFree&&!LiveMode));
            menu.Items.Add(Menus.Line());
            add("この会話のメモ…"+NoteMark(),EditNote,idle);
            add("この会話をテキストで保存…",ExportTalk,History.Count>0);
            add("この会話をリセット…",delegate{
                string question="今の会話をリセットしますか？"+(talks==null||DemoMode?"":"\n自動保存した分も消えます。");
                if(MessageBox.Show(this,question,"たま",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)ResetTalk();
            },!handsFree&&(History.Count>0||held[Slot]));
            menu.Items.Add(Menus.Line());
            add("アプリを終了",delegate{RequestQuit();},true);
            return menu;
        }
        void ExportTalk()
        {
            var dlg=new Microsoft.Win32.SaveFileDialog{Filter="テキスト|*.txt",FileName="Tama-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".txt",OverwritePrompt=true};
            if(dlg.ShowDialog(this)!=true)return;
            try{
                var sb=new StringBuilder();
                for(int i=0;i<History.Count;i++)sb.AppendLine(Transcript(i));
                File.WriteAllText(dlg.FileName,sb.ToString(),new UTF8Encoding(true));SetStatus("この会話を保存しました。");
            }catch{SetStatus("保存できませんでした。保存先を確認してください。",true);}
        }
        // A line of the conversation as plain text, with its speaker.
        string Transcript(int i)
        {
            string who=Look.Speaker(History,i);
            return (who==""?"":who+"　")+Look.Words(History,i);
        }
        internal static string Gesture(string s,bool dragon=false)
        {
            return Gesture(s,dragon?Look.Dragon:Look.Cloud);
        }
        internal static string Gesture(string s,Look look)
        {
            // Match direct requests only. A description such as 「敵が飛んでくる」 is not a command.
            if(String.IsNullOrWhiteSpace(s)||s.Length>80)return null;
            bool dragon=look==Look.Dragon;
            string text=Regex.Replace(s,@"[\s、。,.！？!?〜～♪]+","").Trim();
            text=Regex.Replace(text,@"^(?:ねえ|ねぇ)?"+Look.Called+@"?(?:ちゃん|くん|君|さん)?(?:ちょっと|もう一度|もう一回)?","");
            // Only an offer, before stripping the ending of 「おやつだよ」.
            if(!dragon&&Regex.IsMatch(text,@"^(?:はい|ほら|に)?(?:おやつ|オヤツ|(?:星(?:の|形の|型の))?クッキー)(?:だよ|を?(?:[あ上]げる|あげます|どうぞ|[食た]べて)(?:ね|よ)?)$"))
                return "snack";
            text=Regex.Replace(text,@"(?:みて|みせて|見せて)?(?:ほしい|欲しい|ください|くれる|お願い|ね|よ|くれないかな)$","");
            if(look==Look.Reo){
                string act=ReoGesture(text);
                if(act!=null)return act;
            }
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
            if(Regex.IsMatch(text,"^おやすみ(?:なさい)?"+Look.Called+"?$"))return "sleep";
            if(Regex.IsMatch(text,@"^(?:今日も|いつも|どうも|本当に|ほんとに|すごく|とても|めっちゃ|やっぱり)*(?:ありがとう(?:ございます|ございました)?|感謝(?:してる|します)?|助かった|かわいい|可愛い|かっこいい|格好いい)(?:なあ|な|ね|よ|です|だね|"+Look.Called+")?$"))return "happy";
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
