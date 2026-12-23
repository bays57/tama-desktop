using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Shapes;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        VoiceDialog voiceDialog;
        internal void OpenVoiceSettings(string preview=null,bool direct=false){
            if(voiceDialog!=null){voiceDialog.Activate();return;}
            if(!CanLink||inCall){SetStatus("通話や読み上げが終わったら声を選べます。");return;}
            voiceDialog=new VoiceDialog(this,preview!=null);
            try{
                if(direct)voiceDialog.ShowVoiceTab(true);
                voiceDialog.ShowSettings(preview);
            }
            finally{voiceDialog=null;FocusEntry();}
        }

        // Some choices make a dialog grow. Keep its footer reachable on the monitor where it was opened.
        static void KeepOnScreen(Window win)
        {
            win.SizeChanged+=delegate(object sender,SizeChangedEventArgs e){
                if(!win.IsVisible||!e.HeightChanged||Double.IsNaN(win.Top))return;
                var source=PresentationSource.FromVisual(win) as System.Windows.Interop.HwndSource;
                if(source==null||source.CompositionTarget==null)return;
                var area=System.Windows.Forms.Screen.FromHandle(source.Handle).WorkingArea;
                var scale=source.CompositionTarget.TransformFromDevice.M22;
                win.MaxHeight=area.Height*scale;
                double y=Math.Max(area.Top*scale,Math.Min(win.Top,area.Bottom*scale-e.NewSize.Height));
                if(Math.Abs(y-win.Top)>.5)win.Top=y;
            };
        }

        // The standalone gallery has no owner, desktop overlay, microphone or account controls.
        internal void ShowAuditions(){new VoiceDialog(this,false,true).ShowDialog();}

        sealed partial class VoiceDialog : Window
        {
            readonly Chat host;
            readonly VoicePlayer player;
            readonly Func<VoiceStyle,byte[]> sampleFor=s=>s.ReadSample();
            readonly Action<VoiceStyle> persist=s=>s.Save();
            readonly StackPanel entries=new StackPanel();
            readonly TextBlock saved=Label("",12,Gold);
            readonly TextBlock statusLine=Label("",12,Muted);
            readonly TextBlock change=Label("",13,Ink,true);
            readonly Button local,apply,close;
            readonly DockPanel directPage=new DockPanel();
            readonly DockPanel nativePage=new DockPanel();
            readonly ScrollViewer cottonPage=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            readonly Border directPicker;
            readonly TextBlock cottonStatus=Label("",12,Muted);
            readonly Button cottonListen;
            readonly bool reo;
            Button reoListen;
            bool directK;
            readonly Border[] cards=new Border[VoiceStyle.All.Length];
            readonly Ellipse[] dots=new Ellipse[VoiceStyle.All.Length];
            readonly Button[] listens=new Button[VoiceStyle.All.Length];
            readonly CancellationTokenSource lifetime=new CancellationTokenSource();
            VoiceStyle choice,audible;
            CodexVoices account;
            bool busy,closed,writing,reading;

            internal VoiceDialog(Chat owner,bool example,bool galleryOnly=false){
                this.galleryOnly=galleryOnly;
                host=owner;
                reo=owner.Body==Look.Reo&&!galleryOnly;
                if(!example&&!galleryOnly)Owner=owner;
                Title="声の設定";ShowInTaskbar=galleryOnly;FontFamily=Face;
                WindowStartupLocation=galleryOnly?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner;
                Width=Math.Min(reo?508:652,SystemParameters.WorkArea.Width);
                MaxHeight=SystemParameters.WorkArea.Height;
                SizeToContent=SizeToContent.Height;
                KeepOnScreen(this);
                ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;
                Topmost=!galleryOnly&&owner.Topmost;Background=Brushes.Transparent;AllowsTransparency=true;UseLayoutRounding=true;
                var layout=new DockPanel();
                Content=new Border{Background=B(Page),BorderThickness=new Thickness(1),BorderBrush=B("#B8B5C9"),
                    CornerRadius=new CornerRadius(16),Child=layout};
                var top=new DockPanel();
                close=Btn("×",Close,Ink,Page,18);close.IsCancel=true;close.ToolTip="閉じる（Esc）";Place(top,close,Dock.Right);
                var icon=new Image{Source=Familiar.Portrait(owner.Body,true),Width=54,Height=54,Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
                Pad(icon,0,0,12,0);Place(top,icon,Dock.Left);
                var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                title.Children.Add(Label(reo?"れおの声":"たまの声",19,Page,true));
                Pad(saved,0,3,0,0);title.Children.Add(saved);top.Children.Add(title);
                var header=new Border{Child=top,Background=B(Ink),Padding=new Thickness(15,7,12,7),CornerRadius=new CornerRadius(15,15,0,0)};
                header.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)DragMove();};
                Place(layout,header,Dock.Top);
                player=new VoicePlayer(level=>host.previewMouth=level,StopPreview);
                Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){if(writing)e.Cancel=true;};
                Closed+=delegate{
                    closed=true;lifetime.Cancel();StopPreview();player.Dispose();lifetime.Dispose();
                };
                if(reo){BuildReo(layout);return;}

                // Standalone auditions do not expose call settings. K uses a
                // bundled sample and needs no account lookup or write.
                if(!galleryOnly){
                    directK=DirectCotton.Enabled;
                    directPicker=owner.ReplyVoicePanel(Width-36,false,true,SetDirectView);
                    Pad(directPicker,18,9,18,1);Place(directPage,directPicker,Dock.Top);
                }
                var modes=new Grid();
                modes.Children.Add(nativePage);modes.Children.Add(cottonPage);
                directPage.Children.Add(modes);
                var cottonBody=new StackPanel{Margin=new Thickness(20,13,20,16)};
                var sampleRow=new DockPanel();
                cottonListen=Btn("▶  試聴",ListenCotton,Pale,Accent,13);
                Pad(cottonListen,10,0,0,0);Place(sampleRow,cottonListen,Dock.Right);
                sampleRow.Children.Add(Label("「"+TamaDesign.Sample+"」",14,Ink,true));
                cottonBody.Children.Add(sampleRow);
                Pad(cottonStatus,0,7,0,12);cottonBody.Children.Add(cottonStatus);
                var done=Btn("完了",Close,Accent,Page,14);done.MinHeight=38;
                cottonBody.Children.Add(done);cottonPage.Content=cottonBody;
                var footer=new StackPanel{Margin=new Thickness(20,10,20,16)};
                Place(nativePage,footer,Dock.Bottom);
                footer.Children.Add(change);Pad(statusLine,0,3,0,11);footer.Children.Add(statusLine);
                var buttons=new System.Windows.Controls.Primitives.UniformGrid{Columns=Width<415?1:2};
                local=Btn("話し方と加工だけ保存",()=>Save(false),Pale,Ink,13);Pad(local,0,0,4,0);
                local.ToolTip="今の共通音声で話し方と加工だけを適用します。試聴と声質が異なる場合があります。";
                apply=Btn("この声を使う",()=>Save(true),Accent,Page,14);Pad(apply,4,0,0,0);
                local.MinHeight=apply.MinHeight=40;
                buttons.Children.Add(local);buttons.Children.Add(apply);footer.Children.Add(buttons);
                var body=new StackPanel{Margin=new Thickness(17,12,17,1)};
                var line=Label("「"+VoiceStyle.Sample+"」",14,Ink,true);
                line.HorizontalAlignment=HorizontalAlignment.Center;Pad(line,0,4,0,13);body.Children.Add(line);
                body.Children.Add(entries);
                for(int i=0;i<VoiceStyle.All.Length;i++)AddRow(i);
                nativePage.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
                choice=owner.chosenStyle==VoiceStyle.Plain?VoiceStyle.All[0]:owner.chosenStyle;
                if(example){account=new CodexVoices{Selected="glimmer",Options=new VoiceChoice[0]};checkedAccount=true;}
                BuildVoiceGallery(layout);
                ShowVoiceTab(false);
            }
            // Reo never reads or edits the account's shared base voice.
            void BuildReo(DockPanel layout){
                saved.Text="れお専用　·　たまの声には影響しません";
                var panel=new StackPanel{Margin=new Thickness(18,15,18,16)};
                var row=new DockPanel();
                reoListen=Btn("▶  試聴",ListenReo,Pale,Accent,13);
                Pad(reoListen,9,0,0,0);Place(row,reoListen,Dock.Right);
                row.Children.Add(Label("明るくて、少し生意気な少年の声",15,Ink,true));
                panel.Children.Add(row);
                var line=Label("「"+ReoSpeech.Line+"」",13,Ink);
                Pad(line,0,7,0,0);panel.Children.Add(line);
                Pad(cottonStatus,0,5,0,4);panel.Children.Add(cottonStatus);
                foreach(var direct in new[]{false,true}){
                    var selector=host.ReplyVoicePanel(Width-36,false,direct);
                    Pad(selector,0,10,0,0);panel.Children.Add(selector);
                }
                var done=Btn("完了",Close,Accent,Page,14);done.MinHeight=38;
                Pad(done,0,16,0,0);panel.Children.Add(done);
                layout.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
                Refresh();
            }
            void ListenReo(){
                if(closed)return;
                if(audibleDesign!=null){StopPreview();return;}
                try{
                    var pcm=VoicePlayer.ForComparison(designSampleFor(ReoSpeech.Design));
                    audibleDesign=ReoSpeech.Design;host.move("speak");player.Play(pcm);Refresh();
                }catch(Exception){
                    StopPreview();cottonStatus.Foreground=B("#943C30");
                    cottonStatus.Text="見本を再生できません。音声出力先を確認してください。";
                }
            }
            void SetDirectView(bool cotton){
                if(closed||busy)return;
                StopPreview();
                directK=cotton;
                ShowVoiceTab(true);
            }
            void ListenCotton(){
                if(closed||busy||!directTab||!directK)return;
                bool stop=audibleDesign!=null;
                StopPreview();
                if(stop)return;
                try{
                    var item=Array.Find(TamaDesign.All,design=>design.Id=="K");
                    var pcm=VoicePlayer.ForComparison(designSampleFor(item));
                    audibleDesign=item;host.move("speak");
                    player.Play(pcm);Refresh();
                }catch(Exception){
                    StopPreview();
                    cottonStatus.Foreground=B("#943C30");
                    cottonStatus.Text="見本を再生できません。音声出力先を確認してください。";
                }
            }
            void AddRow(int index){
                var item=VoiceStyle.All[index];
                var row=new DockPanel();
                var listen=Btn("▶  試聴",()=>Listen(item),Pale,Accent,12);
                listen.MinWidth=73;listen.VerticalAlignment=VerticalAlignment.Center;listens[index]=listen;
                AutomationProperties.SetName(listen,item.Name+"を試聴");Place(row,listen,Dock.Right);
                var dot=new Ellipse{Width=14,Height=14,StrokeThickness=1.5,VerticalAlignment=VerticalAlignment.Center};
                Pad(dot,0,0,12,0);dots[index]=dot;Place(row,dot,Dock.Left);
                var text=new StackPanel();
                var line=new StackPanel{Orientation=Orientation.Horizontal};
                var name=Label(item.Name,15,Ink,true);line.Children.Add(name);
                var shared=Label("共通音声　"+VoiceStyle.Display(item.Base),12,Muted);Pad(shared,11,1,0,0);line.Children.Add(shared);
                text.Children.Add(line);
                var desc=Label(item.Description,12,Muted);Pad(desc,0,3,3,0);text.Children.Add(desc);row.Children.Add(text);
                var card=new Border{CornerRadius=new CornerRadius(11),BorderThickness=new Thickness(1.3),Cursor=Cursors.Hand,
                    Padding=new Thickness(12,7,9,8),Child=row,Focusable=true};
                card.ToolTip=item==VoiceStyle.Plain?"演技指示なし・音声加工なし":String.Format("高さ {0:+0.##;-0.##} 半音　",item.Pitch)+item.Acting;
                ToolTipService.SetShowDuration(card,10000);
                AutomationProperties.SetName(card,item.Name+"を選ぶ");
                Pad(card,0,0,0,6);cards[index]=card;entries.Children.Add(card);
                card.MouseLeftButtonDown+=delegate{Select(item);};
                card.KeyDown+=delegate(object s,KeyEventArgs e){
                    if(e.OriginalSource==card&&(e.Key==Key.Enter||e.Key==Key.Space)){Select(item);e.Handled=true;}
                };
            }

            string Current{
                get{
                    if(account==null)return reading?"確認中":"未確認";
                    var v=Array.Find(account.Options,x=>x.Id==account.Selected);
                    string known=VoiceStyle.Display(account.Selected);
                    return known=="現在の声"&&v!=null?v.Name:known;
                }
            }
            async Task ReadAccount(){
                reading=true;Refresh();
                try{account=await CodexVoices.ReadAsync();}
                catch(Exception){account=null;}
                reading=false;
                if(!closed)Refresh();
            }
            void Refresh(){
                if(closed)return;
                if(reo){
                    reoListen.Content=audibleDesign==null?"▶  試聴":"■  停止";
                    cottonStatus.Foreground=B(Muted);
                    cottonStatus.Text="試聴は収録済みの見本です。Windows と Codex の声は見本と異なります。";
                    return;
                }
                if(directPicker!=null)directPicker.IsEnabled=!busy;
                nativePage.Visibility=directK?Visibility.Collapsed:Visibility.Visible;
                cottonPage.Visibility=directK?Visibility.Visible:Visibility.Collapsed;
                if(directTab){
                    saved.Text=directK?"直接通話　わたあめ   ·   この PC で合成":
                        "直接通話の設定　"+host.chosenStyle.Name+"   ·   共通音声　"+Current;
                    cottonListen.Content=audibleDesign==null?"▶  試聴":"■  停止";
                    cottonStatus.Foreground=B(Muted);
                    cottonStatus.Text="試聴は収録済みの見本です。わたあめを選んでも、ChatGPT の共通音声やふだんの返事の声は変わりません。";
                }
                RefreshGallery();
                for(int i=0;i<cards.Length;i++){
                    var item=VoiceStyle.All[i];
                    bool on=choice==item,sounding=audible==item;
                    cards[i].BorderBrush=B(on?"#6874AA":"#E2DFE8");
                    cards[i].Background=B(on?"#F0F1FB":"#FFFFFF");
                    dots[i].Fill=B(on?Accent:"#FFFFFF");dots[i].Stroke=B(on?Accent:"#C3C3D5");
                    var b=listens[i];
                    b.Content=sounding?"■  停止":"▶  試聴";
                    b.Background=B(sounding?"#21685C":on?Accent:Pale);
                    b.Foreground=B(on||sounding?Page:Accent);
                }
                var target=VoiceStyle.Display(choice.Base);
                bool same=account!=null&&account.Selected==choice.Base;
                entries.IsEnabled=!busy;close.IsEnabled=!writing;
                local.IsEnabled=!busy&&!same;
                apply.IsEnabled=!busy&&!reading&&account!=null;
                change.Text="選択中　"+choice.Name+"　·　"+(same?"共通音声はそのまま":"試聴のベースは "+target);
                statusLine.Foreground=B(Muted);
                statusLine.Text=reading?"ChatGPT の共通音声を確認中…":account==null?"共通音声を取得できません。保存済みの試聴と端末内の設定は使えます。":
                    same?"「この声を使う」で次の直接通話から適用します。":
                    "「この声を使う」は確認後、ChatGPT の共通音声も変更します。";
            }
            void Select(VoiceStyle item){
                if(busy)return;
                if(audible!=null&&audible!=item)StopPreview();
                choice=item;Refresh();
            }
            void StopPreview(){
                if(audible==null&&audibleDesign==null)return;
                audible=null;audibleDesign=null;player.Stop();host.previewMouth=-1;
                if(!host.closing)host.move("idle");
                Refresh();
            }
            async void Listen(VoiceStyle item){
                if(busy||closed)return;
                bool stop=audible==item;
                StopPreview();if(stop)return;
                Select(item);
                byte[] pcm=sampleFor(item);
                if(pcm==null){
                    if(account==null||account.Selected!=item.Base){
                        Warn("この見本はまだありません。共通音声が「"+VoiceStyle.Display(item.Base)+"」のときに作れます。");
                        return;
                    }
                    if(MessageBox.Show(this,"この端末にはまだ見本がありません。Codex の利用枠を使い、定型の合成音声だけを送信して見本を作ります。マイクや会話履歴は使いません。作成しますか？",
                        "試聴の準備",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                    busy=true;Refresh();statusLine.Text="試聴用の台詞を作成中…　閉じると中止します。";
                    try{
                        if((await CodexVoices.ReadAsync()).Selected!=item.Base)throw new InvalidOperationException("共通音声が変わりました。設定を開き直してください。");
                        if(closed)return;
                        pcm=await VoiceAudition.GenerateAsync(item,lifetime.Token);
                        if(closed)return;
                        if((await CodexVoices.ReadAsync()).Selected!=item.Base)throw new InvalidOperationException("共通音声が変わりました。設定を開き直してください。");
                        if(closed)return;
                        item.CacheSample(pcm);
                    }catch(Exception e){busy=false;Refresh();Warn(e is InvalidOperationException?e.Message:"見本を作成できませんでした。");return;}
                    finally{busy=false;}
                }
                try{
                    audible=item;host.move("speak");player.Play(VoicePlayer.ForComparison(pcm));Refresh();
                }catch{StopPreview();Warn("音声を再生できません。Windows の出力先を確認してください。");}
            }
            void Warn(string text){
                if(closed)return;statusLine.Text=text;statusLine.Foreground=B("#943C30");
            }

            async void Save(bool shared){
                if(busy||closed||directK||(shared&&account==null))return;
                StopPreview();
                var item=choice;
                bool changeBase=shared&&account.Selected!=item.Base;
                if(changeBase&&MessageBox.Show(this,
                    "ChatGPT と Codex の共通音声を「"+Current+"」から「"+VoiceStyle.Display(item.Base)+"」に変更します。ほかの端末の次の通話にも反映されます。\n\n"+host.Body.Who+"の声を「"+item.Name+"」にして、共通音声も変更しますか？",
                    "共通音声の変更",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                writing=busy=true;Refresh();
                statusLine.Text="設定を保存しています…";
                bool changed=false;
                try{
                    if(shared){
                        account=await CodexVoices.ChangeAsync(account.Selected,item.Base);
                        changed=changeBase;
                    }
                    persist(item);host.chosenStyle=item;
                    host.SetStatus("直接通話の声を「"+item.Name+"」にしました。"+(shared?"":"共通音声はそのままです。"));
                }catch(Exception ex){
                    writing=busy=false;Refresh();
                    Warn((changed?"共通音声は変更済みです。":"")+(ex is InvalidOperationException?ex.Message:"声を保存できませんでした。"));
                    return;
                }
                writing=busy=false;Close();
            }
            public void ShowSettings(string preview){
                if(preview==null){ShowDialog();return;}
                var root=(FrameworkElement)Content;Content=null;
                root.Measure(new Size(Width,MaxHeight));
                int height=(int)Math.Ceiling(root.DesiredSize.Height);
                var grid=new Grid();grid.Children.Add(root);
                Preview.Render(grid,(int)Width,height,preview,1.35);Close();
            }
        }
    }
}
