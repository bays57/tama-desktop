using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        // The selectors share a layout, but the two playback preferences
        // and the saved audition design are independent.
        Border ReplyVoicePanel(double width,bool call,bool directCall=false,Action<bool> changed=null){
            var content=new StackPanel();
            var row=new DockPanel();
            bool reo=Body==Look.Reo;
            string voiceName=reo?ReoSpeech.Name:"わたあめ";
            string nativeName=directCall?(reo?"Codex の声":"Codex 標準"):"Windows";
            string scope=directCall?"直接通話の声":"返事の声";
            var title=Label(scope,13,Ink,true);
            var note=Label("",12,Muted);
            var choices=new UniformGrid{Columns=2};
            Action<bool> choose=null;
            var cotton=Btn(voiceName,()=>choose(true));
            var native=Btn(nativeName,()=>choose(false));
            cotton.Padding=native.Padding=new Thickness(6,3,6,3);
            Pad(cotton,0,0,3,0);Pad(native,3,0,0,0);
            choices.Children.Add(cotton);choices.Children.Add(native);
            if(width<(call?360:480)){
                Pad(title,0,0,0,6);Place(row,title,Dock.Top);row.Children.Add(choices);
            }else{
                choices.Width=reo?272:228;Place(row,choices,Dock.Right);row.Children.Add(title);
            }
            content.Children.Add(row);
            Pad(note,0,5,0,0);content.Children.Add(note);
            Func<bool> enabled=()=>reo?ReoSpeech.Enabled(directCall):directCall?DirectCotton.Enabled:CottonSettings.Enabled;
            Action refresh=delegate{
                bool available=CottonSettings.Available;
                bool useCotton=available&&enabled();
                Pick(cotton,useCotton);Pick(native,!useCotton);
                cotton.IsEnabled=available;
                cotton.Content=(useCotton?"✓  ":"")+voiceName;
                native.Content=(useCotton?"":"✓  ")+nativeName;
                AutomationProperties.SetName(cotton,scope+"　"+voiceName+(useCotton?"　選択中":""));
                AutomationProperties.SetName(native,scope+"　"+nativeName+(!useCotton?"　選択中":""));
                note.Foreground=B(Muted);
                if(reo&&!useCotton)note.Text=(available?"":"少年声の合成には音声エンジンが必要です。")+
                    (directCall?"Codex の声に少年らしい抑揚と高さを加えます。":"Windows の日本語音声の高さと速さを調整します。");
                else if(!available)note.Text="わたあめの音声エンジンが見つからないため、"+nativeName+" の声を使います。";
                else if(directCall)note.Text=useCotton?
                    "Codex の返答字幕をこの PC の GPU で読み上げます。初回の準備と音声合成に時間がかかります。イヤホンをおすすめします。":
                    "Codex の音声をそのまま受け取ります。会話の速さを優先するときにおすすめです。";
                else note.Text=voiceName+"は GPU を使い、初回の準備に時間がかかります。ゲームが重いときは Windows がおすすめです。";
            };
            choose=delegate(bool useCotton){
                if(closing)return;
                if(useCotton&&!CottonSettings.Available){refresh();return;}
                if(useCotton==enabled()){refresh();return;}
                try{
                    if(reo)ReoSpeech.SetEnabled(directCall,useCotton);
                    else if(directCall)DirectCotton.SetEnabled(useCotton);
                    else CottonSettings.SetEnabled(useCotton);
                }
                catch(Exception){
                    note.Foreground=B("#943C30");
                    note.Text=scope+"を保存できませんでした。もう一度お試しください。";
                    return;
                }
                var local=voice as Voice;
                if(!directCall&&!useCotton&&local!=null)local.ReleaseCotton();
                refresh();
                if(changed!=null)changed(useCotton);
                SetStatus(scope+"を「"+(useCotton?voiceName:nativeName)+"」にしました。");
            };
            refresh();
            return new Border{Child=content,Background=B("#F2F1F9"),BorderBrush=B("#DFDDEB"),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(11,8,11,8)};
        }

        sealed partial class VoiceDialog
        {
            readonly DockPanel galleryPage=new DockPanel();
            readonly Button[] designListens=new Button[TamaDesign.All.Length];
            readonly Border[] designCards=new Border[TamaDesign.All.Length];
            readonly TextBlock designTitle=Label("",14,Ink,true);
            readonly TextBlock designInfo=Label("",12,Muted);
            readonly TextBlock designStatus=Label("",12,Muted);
            readonly Func<TamaDesign,byte[]> designSampleFor=item=>item.ReadSample();
            readonly Action<TamaDesign> persistDesign=item=>item.Save();
            TamaDesign currentDesign,savedDesign,audibleDesign,pinnedDesign;
            Button galleryTab,codexTab,saveDesign,pinDesign,compareDesign;
            readonly bool galleryOnly;
            bool sampling;
            Action<bool> showSamples;
            bool directTab,checkedAccount;

            void BuildVoiceGallery(DockPanel layout){
                var tabs=new UniformGrid{Columns=2,Margin=new Thickness(18,10,18,0)};
                galleryTab=Btn("ふだんの返事",()=>ShowVoiceTab(false));
                codexTab=Btn("Codex 直接通話",()=>ShowVoiceTab(true));
                Pad(galleryTab,0,0,3,0);Pad(codexTab,3,0,0,0);
                tabs.Children.Add(galleryTab);tabs.Children.Add(codexTab);
                if(!galleryOnly)Place(layout,tabs,Dock.Top);
                var pages=new Grid();
                pages.Children.Add(galleryPage);pages.Children.Add(directPage);
                layout.Children.Add(pages);

                // A small work area may leave no room between the controls
                // and footer. Scroll the entire page in that case.
                bool scrollAll=MaxHeight<500||Width<450;
                var body=scrollAll?new DockPanel():galleryPage;
                var more=Btn("声の見本を聴き比べる（16 種類）",()=>showSamples(true),Pale,Ink);
                var finish=new Grid{Margin=new Thickness(18,14,18,16)};
                if(!galleryOnly){
                    var replyVoice=host.ReplyVoicePanel(Width-36,false);
                    Pad(replyVoice,18,9,18,1);Place(body,replyVoice,Dock.Top);
                    Pad(more,18,8,18,0);more.MinHeight=36;Place(body,more,Dock.Top);
                    var done=Btn("完了",Close,Accent,Page,14);done.MinHeight=38;
                    finish.Children.Add(done);Place(body,finish,Dock.Bottom);
                }
                var legend=new DockPanel{Margin=new Thickness(18,8,18,6)};
                if(Width>=565){
                    var mixes=Label("G〜P   ブレンド案",12,Accent,true);
                    mixes.ToolTip="数字は声をデザインするときにイメージした特徴の比率です。";
                    Pad(mixes,14,0,0,0);Place(legend,mixes,Dock.Right);
                    Place(legend,Label("A〜F   基本の声",12,"#216153",true),Dock.Right);
                }
                legend.Children.Add(Label("「"+TamaDesign.Sample+"」",13,Ink,true));
                Place(body,legend,Dock.Top);
                var footer=new StackPanel{Margin=new Thickness(19,7,19,13)};
                var info=new DockPanel();
                Pad(designTitle,0,0,12,0);Place(info,designTitle,Dock.Left);
                info.Children.Add(designInfo);footer.Children.Add(info);
                Pad(designStatus,0,3,0,9);footer.Children.Add(designStatus);
                var buttons=new UniformGrid{Columns=Width<450?1:3};
                pinDesign=Btn("",PinDesign);
                compareDesign=Btn("",()=>ListenDesign(pinnedDesign,true),"#DAEDE7","#216153");
                saveDesign=Btn("",SaveDesign,Accent,Page,14);
                foreach(var button in new[]{pinDesign,compareDesign,saveDesign}){
                    button.MinHeight=36;Pad(button,3,1,3,1);buttons.Children.Add(button);
                }
                footer.Children.Add(buttons);Place(body,footer,Dock.Bottom);

                var list=new UniformGrid{Columns=Width<565?1:2,Margin=new Thickness(15,0,15,0)};
                for(int i=0;i<TamaDesign.All.Length;i++)AddDesign(list,i);
                if(scrollAll)body.Children.Add(list);
                galleryPage.Children.Add(new ScrollViewer{Content=scrollAll?(Panel)body:list,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
                savedDesign=TamaDesign.Load();
                currentDesign=savedDesign??Array.Find(TamaDesign.All,item=>item.Id=="G")??TamaDesign.All[0];
                Action reveal=delegate{
                    int i=savedDesign==null||scrollAll||directTab?-1:Array.FindIndex(TamaDesign.All,item=>item.Id==savedDesign.Id);
                    if(i>=0)designCards[i].BringIntoView();
                };
                // The samples change no setting, so the settings open without them.
                showSamples=delegate(bool on){
                    sampling=on;
                    legend.Visibility=list.Visibility=footer.Visibility=on?Visibility.Visible:Visibility.Collapsed;
                    more.Visibility=finish.Visibility=on?Visibility.Collapsed:Visibility.Visible;
                    RefreshGallery();
                    if(on)Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,reveal);
                };
                showSamples(galleryOnly);
            }

            // Opening the local gallery never contacts Codex, including for account metadata.
            internal async void ShowVoiceTab(bool direct){
                if(reo||busy||closed||(direct&&galleryOnly))return;
                if(directTab!=direct)StopPreview();
                directTab=direct;
                galleryPage.Visibility=direct?Visibility.Collapsed:Visibility.Visible;
                directPage.Visibility=direct?Visibility.Visible:Visibility.Collapsed;
                Pick(galleryTab,!direct);Pick(codexTab,direct);
                if(direct&&!directK&&!checkedAccount){
                    checkedAccount=true;
                    await ReadAccount();
                }else Refresh();
            }

            void AddDesign(Panel list,int index){
                var item=TamaDesign.All[index];
                var row=new DockPanel();
                var play=Btn("▶  試聴",()=>ListenDesign(item),Pale,Accent,12);
                play.Padding=new Thickness(6,4,6,4);play.MinWidth=61;
                play.VerticalAlignment=VerticalAlignment.Center;
                designListens[index]=play;Place(row,play,Dock.Right);
                var letter=Label(item.Id,16,index<6?"#216153":Accent,true);
                letter.HorizontalAlignment=HorizontalAlignment.Center;
                var chip=new Border{Background=B(index<6?"#DEF0EA":"#E5E5F5"),CornerRadius=new CornerRadius(8),
                    Width=30,Height=30,VerticalAlignment=VerticalAlignment.Center,Child=letter};
                Pad(chip,0,0,9,0);Place(row,chip,Dock.Left);
                var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
                var heading=new DockPanel();
                if(item.Id=="G"){
                    var tag=new Border{Background=B("#F9E4C4"),CornerRadius=new CornerRadius(5),
                        Padding=new Thickness(5,0,5,1),Child=Label("おすすめ",10,"#804C25",true)};
                    Pad(tag,4,1,3,0);Place(heading,tag,Dock.Right);
                }
                var title=Label(item.Name,13,Ink,true);
                title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
                heading.Children.Add(title);text.Children.Add(heading);
                var blend=Label(index<6?item.Description:item.Blend,11.5,Muted);
                blend.TextWrapping=TextWrapping.NoWrap;blend.TextTrimming=TextTrimming.CharacterEllipsis;
                text.Children.Add(blend);row.Children.Add(text);
                var card=new Border{Child=row,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
                    Margin=new Thickness(3,2,3,2),Padding=new Thickness(8,3,7,3),Cursor=Cursors.Hand,Focusable=true,
                    ToolTip=item.Id+"   "+item.Name+"   "+item.Blend+"\n"+item.Description};
                AutomationProperties.SetName(card,item.Id+" "+item.Name+"を選ぶ");
                card.MouseLeftButtonDown+=delegate{SelectDesign(item);};
                card.KeyDown+=delegate(object sender,KeyEventArgs e){
                    if(e.OriginalSource==card&&(e.Key==Key.Enter||e.Key==Key.Space)){SelectDesign(item);e.Handled=true;}
                };
                designCards[index]=card;list.Children.Add(card);
            }
            void RefreshGallery(){
                galleryTab.IsEnabled=codexTab.IsEnabled=!busy;
                if(directTab)return;
                saved.Text=!sampling?"読み上げと「声で話す」に使う声":"Qwen3-TTS   ·   "+(savedDesign==null?"試聴用の声は未保存":"試聴用に保存済み　"+savedDesign.Id+"   "+savedDesign.Name);
                for(int i=0;i<designCards.Length;i++){
                    var item=TamaDesign.All[i];
                    bool selected=currentDesign.Id==item.Id,playing=audibleDesign!=null&&audibleDesign.Id==item.Id;
                    var card=designCards[i];
                    card.BorderBrush=B(selected?"#6674AE":playing?"#519585":"#DFDEE9");
                    card.Background=B(selected?"#EFF0FC":playing?"#EBF7F3":"#FFFFFF");
                    var button=designListens[i];
                    button.Content=playing?"■  停止":"▶  試聴";
                    button.Background=B(playing?"#21685C":selected?Accent:Pale);
                    button.Foreground=B(playing||selected?Page:Accent);
                    AutomationProperties.SetName(button,item.Id+" "+item.Name+(playing?"を停止":"を試聴"));
                }
                designTitle.Text=currentDesign.Id+"   "+currentDesign.Name;
                designInfo.Text=currentDesign.Description;
                designStatus.Text="試聴用に保存しても、読み上げ・Codex 直接通話・GPT-Live の声は変わりません。";
                designStatus.Foreground=B(Muted);
                bool pinned=pinnedDesign!=null;
                pinDesign.Content=pinned?pinnedDesign.Id+" の固定を解除":currentDesign.Id+" を比較用に固定";
                compareDesign.IsEnabled=pinned;
                compareDesign.Content=pinned?(audibleDesign==pinnedDesign?"■  "+pinnedDesign.Id+" を停止":"▶  "+pinnedDesign.Id+" と比較"):"▶  固定した声を聴く";
                compareDesign.ToolTip="選択を変えずに、固定した声を再生します。";
                bool committed=savedDesign!=null&&savedDesign.Id==currentDesign.Id;
                saveDesign.IsEnabled=!committed;
                saveDesign.Content=currentDesign.Id+(committed?" は保存済み":" を試聴用に保存");
            }
            void SelectDesign(TamaDesign item){
                if(busy||closed||directTab)return;
                if(audibleDesign!=null&&audibleDesign!=item)StopPreview();
                currentDesign=item;RefreshGallery();
            }
            void PinDesign(){
                if(busy||closed||directTab)return;
                pinnedDesign=pinnedDesign==null?currentDesign:null;
                RefreshGallery();
            }
            void ListenDesign(TamaDesign item,bool compare=false){
                if(busy||closed||directTab||item==null)return;
                bool stop=audibleDesign==item;
                StopPreview();
                if(stop)return;
                if(!compare)SelectDesign(item);
                byte[] pcm;
                try{pcm=VoicePlayer.ForComparison(designSampleFor(item));}
                catch(Exception){GalleryError(item.Id+" の試聴音声を読み込めません。音声ファイルを確認してください。");return;}
                try{
                    audibleDesign=item;host.move("speak");player.Play(pcm);RefreshGallery();
                }catch(Exception){StopPreview();GalleryError("再生できません。Windows の音声出力先を確認してください。");}
            }
            void GalleryError(string message){
                designStatus.Foreground=B("#943C30");designStatus.Text=message;
            }
            void SaveDesign(){
                if(closed||busy||directTab)return;
                try{persistDesign(currentDesign);}
                catch(Exception){GalleryError("声のデザインを保存できませんでした。");return;}
                savedDesign=currentDesign;RefreshGallery();
                host.SetStatus("「"+savedDesign.Id+"   "+savedDesign.Name+"」を試聴用に保存しました。読み上げと通話の声はそのままです。");
            }
        }
    }
}
