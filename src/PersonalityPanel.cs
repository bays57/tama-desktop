using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        PersonalityDialog personalityDialog;
        internal bool CanEditPersonality {get{return CanLink&&!inCall&&judging==null;}}
        internal void OpenPersonality(string preview=null){
            if(personalityDialog!=null){personalityDialog.Activate();return;}
            if(preview==null&&!CanEditPersonality)return;
            personalityDialog=new PersonalityDialog(this,preview!=null);
            try{
                if(preview!=null)personalityDialog.RenderPreview(preview);
                else if(personalityDialog.ShowDialog()==true){
                    UpdateInfo();
                    SetStatus(DemoMode?"人格を保存しました。AI を選ぶと反映されます。":"人格を保存しました。次の会話や通話から反映します。");
                }
            }finally{personalityDialog=null;FocusEntry();}
        }

        sealed partial class PersonalityDialog : Window
        {
            readonly Chat host;
            readonly Button[] tabs=new Button[4];
            readonly StackPanel[] pages=new StackPanel[4];
            readonly ScrollViewer body=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
            readonly Slider[] sliders=new Slider[3];
            readonly TextBlock[] replies=new TextBlock[3];
            readonly TextBlock notice=Label("",12,Muted);
            readonly TextBox bond,likes,feelings,speech,examples,memories,orders,extra;
            readonly Button reset,save;
            const string Notice="この PC に暗号化して保存し、会話のたびに選んだ AI に送ります。";
            const string Warning="前の設定を読めませんでした。保存すると上書きします。";

            // A horizontal, discrete slider retaining WPF's keyboard and accessibility behavior.
            static readonly ControlTemplate Scale=(ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
  <Grid Background='Transparent'>
    <Border Height='5' CornerRadius='2.5' Background='#DFDDEB' Margin='7,0'/>
    <Track x:Name='PART_Track'>
      <Track.DecreaseRepeatButton>
        <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
          <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>
            <Grid Background='Transparent'><Border Height='5' CornerRadius='2.5' Margin='7,0,-9,0' Background='#746BA4'/></Grid>
          </ControlTemplate></RepeatButton.Template>
        </RepeatButton>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb Width='20' Height='24'>
          <Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Grid Background='Transparent'>
              <Ellipse Height='18' Width='18' Fill='#FFFEFB' Stroke='#554F85' StrokeThickness='2'/>
              <Ellipse Height='8' Width='8' Fill='#746BA4'/>
            </Grid>
          </ControlTemplate></Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
          <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
        </RepeatButton>
      </Track.IncreaseRepeatButton>
    </Track>
    <Border x:Name='focus' CornerRadius='6' BorderThickness='1' IsHitTestVisible='False'/>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='focus' Property='BorderBrush' Value='#B6A9D6'/></Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

            internal PersonalityDialog(Chat owner,bool preview){
                host=owner;
                if(!preview&&owner.IsVisible)Owner=owner;
                Title=owner.Body.Who+"の人格設定";ShowInTaskbar=false;Topmost=true;FontFamily=Face;
                WindowStartupLocation=Owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner;
                Width=preview?534:Math.Min(534,SystemParameters.WorkArea.Width);
                Height=preview?632:Math.Min(632,SystemParameters.WorkArea.Height);
                WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
                AllowsTransparency=true;Background=Brushes.Transparent;UseLayoutRounding=true;
                var layout=new DockPanel();
                Content=new Border{Child=layout,CornerRadius=new CornerRadius(17),Background=B(Page),
                    BorderBrush=B("#BBB6CE"),BorderThickness=new Thickness(1)};
                Place(layout,MakeHeader(),Dock.Top);

                var strip=new UniformGrid{Columns=4,Margin=new Thickness(17,14,17,3)};
                Place(layout,strip,Dock.Top);
                string[] names={"性格","プロフィール","話し方","記憶・その他"};
                for(int i=0;i<tabs.Length;i++){
                    int index=i;
                    var tab=tabs[i]=Btn(names[i],()=>SelectPage(index),Page,Muted,13);
                    tab.MinHeight=35;tab.Padding=new Thickness(2,5,2,5);Pad(tab,2,0,2,0);
                    strip.Children.Add(tab);
                    pages[i]=new StackPanel{Margin=new Thickness(24,0,24,8)};
                }
                var footer=new StackPanel{Margin=new Thickness(21,9,21,17)};
                Place(layout,footer,Dock.Bottom);
                Pad(notice,0,0,0,10);footer.Children.Add(notice);
                var actions=new DockPanel();
                reset=Btn("初期設定に戻す",ResetDraft,Page,Accent,13);
                reset.ToolTip="共通の記憶は残し、ほかの欄を初期値に戻します。保存するまで反映されません。";
                Place(actions,reset,Dock.Left);
                save=Btn("保存して反映",SaveDraft,Accent,Page,14);save.MinWidth=138;
                Place(actions,save,Dock.Right);
                var cancel=Btn("キャンセル",Close,Pale,Ink,13);
                cancel.MinWidth=98;cancel.IsCancel=true;Pad(cancel,0,0,10,0);
                save.MinHeight=cancel.MinHeight=reset.MinHeight=39;
                Place(actions,cancel,Dock.Right);
                actions.Children.Add(new Grid());footer.Children.Add(actions);
                layout.Children.Add(body);

                bool blunt=owner.Body==Look.Reo;
                AddTrait(0,"かわいらしさ","控えめ","甘えん坊",owner.Body.Who+"、かわいいね");
                AddTrait(1,"寄り添い方","さっぱり","寄り添う","今日は疲れたよ");
                AddTrait(2,"意見の伝え方",blunt?"言葉を選ぶ":"控えめ",blunt?"忖度なし":"はっきり","演出、長くする？");
                var hint=Label("返事は各スライダーに合わせた見本です。オフラインデモは定型文です。",12,Muted);
                Pad(hint,0,9,0,0);pages[0].Children.Add(hint);

                bond=Field(1,"私との関係・呼び方",Personality.BondLimit,73);
                likes=Field(1,"好きなもの・苦手なもの",Personality.LikesLimit,104);
                feelings=Field(1,"喜び方・照れ方・落ち込んだとき",Personality.FeelingsLimit,104);
                speech=Field(2,"口調・口癖・返事の長さ",Personality.SpeechLimit,103);
                examples=Field(2,"会話のお手本",Personality.ExamplesLimit,177);
                Tip(2,"「私」と「"+owner.Body.Who+"」のやり取りを書いてください。お手本は話し方の参考に使い、思い出とは区別します。");
                memories=Field(3,"共通の記憶",Personality.MemoryLimit,111);
                Tip(3,"ここに書いた内容は、日常・ゲーム制作・通話で共通で、「たま」と「れお」の両方が使います。すべての接続先に送ってよい内容だけを書いてください。接続先ごとに残す内容は、会話画面の「設定」にある「この会話のメモ」へ。");
                orders=Field(3,"話し方の注文",Personality.OrdersLimit,92);
                Tip(3,"会話で「もっと短く話して」のように頼むと、ここに自動で加わり、次からずっと守ります。1行に1つずつ、直したり消したりできます。");
                extra=Field(3,"その他のこだわり",Personality.ExtraLimit,112);
                Tip(3,"例　うまくいった日は、一緒に小さなお祝いを考えてほしい。");
                Fill(host.profile);SelectPage(0);
                Inform(host.personalityUnreadable?Warning:Notice,host.personalityUnreadable);
            }
            Border MakeHeader(){
                var bar=new DockPanel();
                var close=Btn("×",Close,"#444C70",Page,18);
                close.ToolTip="閉じる（Esc）";AutomationProperties.SetName(close,"閉じる");
                close.VerticalAlignment=VerticalAlignment.Center;Place(bar,close,Dock.Right);
                var avatar=new Image{Source=Familiar.Portrait(host.Body,true),Width=68,Height=68,Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(avatar,BitmapScalingMode.HighQuality);
                Pad(avatar,0,0,12,0);Place(bar,avatar,Dock.Left);
                var heading=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                heading.Children.Add(Label(Title,21,Page,true));
                var sub=Label(host.Body==Look.Reo?"れおだけの設定です（共通の記憶は、たまと同じもの）":"星雲の子と青晶の竜、どちらの姿でも共通です",12,Gold);
                Pad(sub,0,3,0,0);heading.Children.Add(sub);bar.Children.Add(heading);
                var header=new Border{Child=bar,Padding=new Thickness(14,5,14,5),CornerRadius=new CornerRadius(16,16,0,0),
                    Background=new LinearGradientBrush(B(Ink).Color,B("#41486F").Color,8)};
                header.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)DragMove();};
                return header;
            }
            void AddTrait(int i,string title,string low,string high,string question){
                var panel=pages[0];
                var row=new DockPanel{Margin=new Thickness(0,15,0,3)};
                var state=Label("",13,"#5D528E",true);
                Place(row,state,Dock.Right);row.Children.Add(Label(title,15,Ink,true));
                panel.Children.Add(row);
                var scale=new DockPanel();
                var left=Label(low,12,Muted);var right=Label(high,12,Muted);
                Pad(left,0,0,10,0);Pad(right,10,0,0,0);
                Place(scale,left,Dock.Left);Place(scale,right,Dock.Right);
                var slider=sliders[i]=new Slider{Minimum=1,Maximum=5,SmallChange=1,LargeChange=1,TickFrequency=1,
                    IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Height=30,Cursor=Cursors.Hand,Template=Scale};
                AutomationProperties.SetName(slider,title);
                scale.Children.Add(slider);panel.Children.Add(scale);
                var chat=new DockPanel();
                var cue=Label(question,12,Muted);cue.Width=112;Pad(cue,0,0,10,0);
                Place(chat,cue,Dock.Left);
                var reply=replies[i]=Label("",13,Ink,true);chat.Children.Add(reply);
                panel.Children.Add(new Border{Child=chat,Padding=new Thickness(12,6,12,6),MinHeight=49,
                    Background=B("#F0EFF7"),CornerRadius=new CornerRadius(9),Margin=new Thickness(0,4,0,0)});
                Action display=delegate{
                    int n=(int)slider.Value;
                    var level=host.Body.Traits[i][n-1];
                    state.Text=level.Name+"   "+n+" / 5";
                    reply.Text=level.Example;
                    slider.ToolTip=level.Direction;
                    AutomationProperties.SetHelpText(slider,level.Name);
                };
                slider.ValueChanged+=delegate{display();};display();
            }

            TextBox Field(int index,string title,int limit,int height){
                var panel=pages[index];
                var label=new DockPanel{Margin=new Thickness(0,17,0,7)};
                var count=Label("",12,Muted);Place(label,count,Dock.Right);
                label.Children.Add(Label(title,14,Ink,true));panel.Children.Add(label);
                var input=new TextBox{Height=height,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
                    Foreground=B(Ink),FontSize=14,BorderThickness=new Thickness(0),Background=Brushes.Transparent,
                    Padding=new Thickness(8,6,8,6),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxLength=limit};
                AutomationProperties.SetName(input,title);
                var frame=new Border{Background=Brushes.White,CornerRadius=new CornerRadius(9),
                    BorderThickness=new Thickness(1),BorderBrush=B("#D5D0E1"),Child=input};
                input.IsKeyboardFocusWithinChanged+=delegate{frame.BorderBrush=B(input.IsKeyboardFocusWithin?"#746BA4":"#D5D0E1");};
                input.TextChanged+=delegate{count.Text=input.Text.Length+" / "+limit;};
                count.Text="0 / "+limit;
                panel.Children.Add(frame);return input;
            }
            void Tip(int index,string text){
                var tip=Label(text,12,Muted);Pad(tip,0,8,0,0);pages[index].Children.Add(tip);
            }
            void SelectPage(int index){
                for(int i=0;i<tabs.Length;i++){
                    tabs[i].Background=B(i==index?Accent:Pale);
                    tabs[i].Foreground=B(i==index?Page:Muted);
                    AutomationProperties.SetItemStatus(tabs[i],i==index?"選択中":"");
                }
                body.Content=pages[index];body.ScrollToTop();
            }
            void Fill(Personality p){
                sliders[0].Value=p.Cute;sliders[1].Value=p.Empathy;sliders[2].Value=p.Candor;
                bond.Text=p.Bond;likes.Text=p.Likes;feelings.Text=p.Feelings;
                speech.Text=p.Speech;examples.Text=p.Examples;memories.Text=p.Memories;
                orders.Text=p.Orders;extra.Text=p.Extra;
            }
            void Inform(string text,bool error=false){
                notice.Foreground=B(error?"#943C30":Muted);notice.Text=text;
            }
            void ResetDraft(){
                var first=host.Body.Settings();first.Memories=memories.Text;Fill(first);
                Inform("共通の記憶を残して初期設定に戻しました。保存すると反映します。");
            }
            void SaveDraft(){
                if(host.personalityUnreadable&&MessageBox.Show(this,Warning+"\n保存しますか？",Title,
                    MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                var draft=new Personality{
                    Cute=(int)sliders[0].Value,Empathy=(int)sliders[1].Value,Candor=(int)sliders[2].Value,
                    Bond=bond.Text,Likes=likes.Text,Feelings=feelings.Text,Speech=speech.Text,
                    Examples=examples.Text,Memories=memories.Text,Orders=orders.Text,Extra=extra.Text
                };
                string error;
                if(!host.TrySavePersonality(draft,out error)){Inform(error,true);return;}
                DialogResult=true;
            }
            internal void RenderPreview(string path){
                var root=(FrameworkElement)Content;Content=null;
                var grid=new Grid();grid.Children.Add(root);
                Preview.Render(grid,(int)Width,(int)Height,path,1.5);Close();
            }
        }
    }
}
