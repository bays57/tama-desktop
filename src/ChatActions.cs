using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        // The header shows only the name of the connection. What it sends is one pointer move away.
        void UpdateInfo()
        {
            string sent=(LiveMode?"音声":"入力・添付")+"と直近6往復"+(NoteMark()==""?"":"、メモ")+
                (String.IsNullOrWhiteSpace(profile.Memories)?"":"、共通の記憶");
            // A tooltip on the box itself would also cover its open list.
            provider.Tag=DemoMode?"ネットにつながず、定型の返事だけで試します。":
                sent+"を "+(UseCodex?"OpenAI":ProviderName)+" に送ります。"+
                (UsePlan?"Claude Code で契約枠を使います。API に自動で切り替えません。":UseCodex||DirectMode?"Codex の利用枠を使います。":ProviderId==4?"1 分 0.05 米ドルです。":ProviderId==6?"連携した月間 API クレジットを優先し、残高に応じて従量課金になります。":"使った分だけ料金がかかります。")+
                (talks==null?"":"\n会話はこの PC に暗号化して自動保存します。");
        }
        // Beside the note in the settings menu.
        string NoteMark()
        {
            try{return appearanceKey==LookKey&&Notebook.Read(ProviderId,mode).Length>0?"　（あり）":"";}
            catch(InvalidOperationException){return "　（読み込めません）";}
        }
        void EditNote()
        {
            if(pending!=null||handsFree)return;
            StopAudio();
            int n=History.Count;
            string last=n>=2?Transcript(n-2)+"\n"+Transcript(n-1):"";
            if(Notebook.Edit(this,ProviderId,mode,last)){
                UpdateInfo(); SetStatus("メモを更新しました。");
            }
            FocusEntry();
        }
        // One key opens every connection of the same service.
        static string KeyFor(int connection){return "api-"+(connection==4?1:connection==6?2:connection);}
        string KeyId{get{return KeyFor(ProviderId);}}
        void LoadKey()
        {
            try{
                key.Password=Notebook.LoadPrivate(KeyId);
                savedKey=key.Password.Length>0;
            }catch(InvalidOperationException ex){savedKey=true;SetStatus(ex.Message,true);}
            typedKey=false;ShowKey();
        }
        // The key is asked for once. After it is saved, the row returns only from the settings menu.
        void ShowKey()
        {
            apiRow.Visibility=WithKey&&(!savedKey||editKey||key.Password.Length==0)?Visibility.Visible:Visibility.Collapsed;
            KeyCaption();
        }
        // Typing replaces the stored key. An untouched one can only be deleted.
        void KeyCaption()
        {
            bool erase=savedKey&&!typedKey;
            keep.Content=erase?"保存解除":"保存";
            keep.ToolTip=erase?"この端末から保存したキーを削除して入力欄も空にします。":"この Windows ユーザー用に暗号化して保存します。";
        }
        void ReplaceKey(){editKey=true;ShowKey();key.SelectAll();key.Focus();}
        void ChangeKey()
        {
            if(!WithKey||handsFree||pending!=null)return;
            string val=key.Password.Trim();
            bool erase=savedKey&&!typedKey;
            if(!erase&&(val.Length<12||val.Contains(" ")||val.Contains("\t")||
                val.StartsWith(UseClaude?"sk-proj-":"sk-ant-"))){
                SetStatus("選択したサービスの API キーを入力してください。",true);key.Focus();return;
            }
            try{
                Notebook.SavePrivate(KeyId,erase?"":val);
                if(erase)key.Clear();
                savedKey=!erase;typedKey=editKey=false;ShowKey();
                SetStatus(savedKey?"API キーを暗号化して保存しました。変更は「設定」からできます。":"保存したキーを削除しました。");
                if(savedKey)FocusEntry();
            }catch(InvalidOperationException ex){SetStatus(ex.Message,true);}
        }
        bool aloud;
        string AloudKey{get{return appearanceKey==LookKey?"read-aloud-v1":appearanceKey+"-aloud";}}
        static bool LoadAloud(string id)
        {
            try{return Notebook.LoadPrivate(id)=="on";}
            catch(InvalidOperationException){return false;}
        }
        void ReadAloud(bool on)
        {
            aloud=on;
            // Turning it off also returns the memory of the voice engine.
            if(!on){if(playing&&!handsFree)StopAudio();ReleaseSpeech();}
            try{
                Notebook.SavePrivate(AloudKey,on?"on":"");
                SetStatus(on?"次の返事から読み上げます。":"返事の読み上げをやめました。");
            }catch(InvalidOperationException ex){SetStatus(ex.Message,true);}
        }
        void RenderStarters()
        {
            string[] captions=mode==0?new[]{"ちょっと聞いて","たまの近況","息抜きしよう"}:
                         new[]{"遊びを考える","操作感を磨く","テストの相談"};
            string[] prompts=mode==0?new[]{"ちょっと聞いてほしいことがあるんだ。","たま、さっきから何を考えてたの？","少し息抜きしよう。何か面白い話ある？"}:
                new[]{"今あるものだけで、意外な遊び方を一つ考えたい。今のルールは、","操作したときに、もう少し気持ちよさが欲しい。気になるのは、","テスト中に気になった場面を一緒に見てほしい。"};
            if(Body==Look.Reo){captions=ReoVoice.Captions[mode];prompts=ReoVoice.Prompts[mode];}
            var tips=Tips(3);
            for(int i=0;i<3;i++){
                string value=prompts[i];
                var button=Btn(captions[i],delegate{
                    if(pending!=null||listening||handsFree)return;
                    if(entry.Text.Length==0){entry.Text=value;entry.CaretIndex=value.Length;}
                    else SetStatus("入力中の文を残しています。");
                    FocusEntry();
                },"#E2E4F3",Ink,12);
                button.ToolTip="入力欄に入れる　"+value;
                AddTip(tips,button);
            }
            lines.Children.Add(tips);
        }

        bool CanAttach {get{return watch==null&&!LiveMode&&!handsFree&&pending==null&&!listening&&!closing;}}
        void DropFiles(object sender,DragEventArgs e)
        {
            if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            e.Handled=true;
            if(!CanAttach)return;
            string[] paths=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(paths==null||paths.Length!=1){SetStatus("添付は一度に 1 件だけ選んでください。",true);return;}
            StopAudio();Stage(paths[0],false);
        }
        void RemoveAttachment()
        {
            attachment=null;chip.Content=null;chip.ToolTip=null;chip.Visibility=Visibility.Collapsed;
            AccessControls(pending==null&&!listening&&!handsFree);
        }
        void ChooseAttachment()
        {
            if(mode==0)ChooseFile();else OpenMenu(AttachMenu(),attach,System.Windows.Controls.Primitives.PlacementMode.Top);
        }
        ContextMenu AttachMenu()
        {
            var menu=Menus.Create();
            menu.Items.Add(Menus.Item("ファイル・画像を選ぶ…",ChooseFile));
            menu.Items.Add(Menus.Item("ゲームのログの最後の80行を添付…",ChooseLog));
            if(logPath!=null)menu.Items.Add(Menus.Item("「"+Short(Path.GetFileName(logPath))+"」の最後の80行をもう一度",ReloadLog));
            return menu;
        }
        static string Short(string name){return name.Length>25?name.Substring(0,22)+"…":name;}
        void ChooseFile(){Choose(false);}
        void ChooseLog(){Choose(true);}
        void Choose(bool log)
        {
            if(!CanAttach)return;
            StopAudio();
            var dlg=new Microsoft.Win32.OpenFileDialog{
                Title=log?"プレイテストのログを選ぶ":Body.Who+"と読む資料を選ぶ",
                Filter=log?"テキストログ|*.log;*.txt":Attachment.Filter,CheckFileExists=true
            };
            if(dlg.ShowDialog(this)==true)Stage(dlg.FileName,log);
        }
        void ReloadLog(){if(CanAttach&&logPath!=null){StopAudio();Stage(logPath,true);}}
        // Consult the clipboard only when the user pastes into the message editor.
        bool PastePicture()
        {
            try{
                if(Clipboard.ContainsText()||!Clipboard.ContainsImage())return false;
                if(DemoMode){SetStatus("オフラインデモでは画像を読めません。",true);return true;}
                var original=Clipboard.GetImage();if(original==null)return false;
                double factor=Math.Min(1,1800.0/Math.Max(original.PixelWidth,original.PixelHeight));
                BitmapSource preview=original;
                if(factor<1)preview=new TransformedBitmap(original,new ScaleTransform(factor,factor));
                // Screenshots are flattened to BGR; some clipboard DIBs have zero alpha.
                var opaque=new FormatConvertedBitmap(preview,PixelFormats.Bgr24,null,0);
                var enc=new JpegBitmapEncoder{QualityLevel=90};
                enc.Frames.Add(BitmapFrame.Create(opaque));
                using(var buffer=new MemoryStream()){
                    enc.Save(buffer);
                    if(buffer.Length>2097152){SetStatus("画像が 2 MiB を超えました。範囲を小さくしてください。",true);return true;}
                    StageItem(new Attachment{Name="貼り付けた画像.jpg",Data=Convert.ToBase64String(buffer.ToArray())},false);
                }
                return true;
            }catch{SetStatus("画像を貼り付けられません。左下の「＋」から選べます。",true);return true;}
        }
        void Stage(string path,bool log)
        {
            try{
                var a=log?Attachment.LogTail(path):Attachment.Load(path,DemoMode);
                if(log)logPath=path;
                StageItem(a,log);
            }catch(InvalidOperationException ex){RemoveAttachment();SetStatus(ex.Message,true);}
            FocusEntry();
        }
        void StageItem(Attachment a,bool log)
        {
            attachment=a;
            AccessControls(pending==null&&!listening&&!handsFree);
            chip.Content=(log?"末尾　":"")+Short(a.Name)+"　確認・解除";
            chip.ToolTip=a.Name+"　クリックで送る内容を確認";chip.Visibility=Visibility.Visible;
            SetStatus(DemoMode?"デモでは行数やエラーの語句を調べます。":"次に送信する 1 回だけ、この資料を添付します。");
        }
        void InspectAttachment()
        {
            if(!CanAttach||attachment==null)return;
            var a=attachment;
            var dialog=new Window{Owner=this,Title="添付の確認",Icon=Icon,FontFamily=Face,Background=B(Page),
                Width=Math.Min(540,SystemParameters.WorkArea.Width),Height=Math.Min(420,SystemParameters.WorkArea.Height),
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
            var area=new DockPanel{Margin=new Thickness(16)};
            var caption=Label(a.Name,14,Ink,true);Pad(caption,0,0,0,12);Place(area,caption,Dock.Top);
            var footer=new DockPanel();Pad(footer,0,12,0,0);Place(area,footer,Dock.Bottom);
            Place(footer,Btn("添付を外す",delegate{RemoveAttachment();SetStatus();dialog.Close();}),Dock.Left);
            Place(footer,Btn("戻る",dialog.Close,Accent,Page),Dock.Right);
            if(Brain.IsImage(a.Name)){
                try{
                    var src=new BitmapImage();
                    using(var stream=new MemoryStream(Convert.FromBase64String(a.Data))){
                        src.BeginInit();src.DecodePixelWidth=960;src.CacheOption=BitmapCacheOption.OnLoad;src.StreamSource=stream;src.EndInit();
                    }
                    area.Children.Add(new Image{Source=src,Stretch=Stretch.Uniform});
                }catch{area.Children.Add(Label("画像を読み込めませんでした。",14,Muted));}
            }else{
                area.Children.Add(new TextBox{Text=a.Data,TextWrapping=TextWrapping.Wrap,IsReadOnly=true,
                    Padding=new Thickness(9),FontSize=13,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            }
            dialog.Content=area;
            dialog.PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape)dialog.Close();};
            dialog.ShowDialog();
        }
    }
}
