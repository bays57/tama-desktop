using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        Button access;
        bool webAllowed,developing;
        bool SearchAvailable {get{return UsePlan||UseCodex;}}
        bool CanSearch(Attachment item){return webAllowed&&SearchAvailable&&watch==null&&item==null;}
        void AllowWeb(bool allow)
        {
            webAllowed=allow&&SearchAvailable;
            AccessControls(pending==null&&!handsFree&&!listening);
        }
        void AccessControls(bool editable)
        {
            if(access==null)return;
            access.Visibility=LiveMode||handsFree?Visibility.Collapsed:Visibility.Visible;
            access.IsEnabled=editable;
            access.Content=webAllowed?(watch!=null||attachment!=null?"Web 休止中":"Web 許可中"):"権限・開発";
            access.Background=B(webAllowed?"#DBEBE6":Pale);
            access.ToolTip="Web 検索の許可・解除、プロジェクトを選んで開発を依頼";
        }
        static Window TaskWindow(Chat owner,string title,int width,StackPanel panel,FrameworkElement footer)
        {
            var window=new Window{Title=title,ShowInTaskbar=false,Owner=owner,FontFamily=Face,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(width,SystemParameters.WorkArea.Width),
                SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height,
                WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
                Background=Brushes.Transparent,UseLayoutRounding=true};
            KeepOnScreen(window);
            var dock=new DockPanel();
            window.Content=new Border{Background=B(Page),BorderThickness=new Thickness(1),BorderBrush=B("#B8B5C9"),CornerRadius=new CornerRadius(16),Child=dock};
            var head=new DockPanel();
            var close=Btn("×",window.Close,Ink,Page,17);close.IsCancel=true;Place(head,close,Dock.Right);
            head.Children.Add(Label(title,16,Page,true));
            var bar=new Border{Child=head,Padding=new Thickness(20,10,12,10),Background=B(Ink),CornerRadius=new CornerRadius(15,15,0,0)};
            bar.MouseLeftButtonDown+=delegate{if(Mouse.LeftButton==MouseButtonState.Pressed)window.DragMove();};
            Place(dock,bar,Dock.Top);
            Pad(footer,20,10,20,16);Place(dock,footer,Dock.Bottom);
            Pad(panel,20,16,20,4);
            dock.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            return window;
        }
        static TextBox ProjectBox(string text,int height,bool read)
        {
            return new TextBox{Text=text,IsReadOnly=read,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,8,0,8),
                Height=height,Background=B("#FFFFFF"),BorderBrush=B("#D0CDDD"),Foreground=B(Ink),FontFamily=Face,FontSize=13};
        }
        string AccessCost {get{return UsePlan?"Claude Code で Claude の契約枠を使用":UseCodex?"Codex の利用枠を使用":
            DemoMode?"オフラインデモ":ProviderId==6?"連携した API クレジットを優先、残高によって従量課金":"API 料金がかかります";}}
        internal void PreviewAccess(string target){ProviderId=7;OpenAccess(target);}
        void OpenAccess(string preview=null)
        {
            if(closing||pending!=null||handsFree||LiveMode||listening)return;
            if(playing)StopAudio();
            CancelSuggestion();
            var body=new StackPanel();var foot=new DockPanel();
            var win=TaskWindow(preview==null?this:null,"権限・開発",498,body,foot);
            var connection=Label(provider.SelectedItem.ToString(),15,Ink,true);body.Children.Add(connection);
            var cost=Label(AccessCost,12,Muted);Pad(cost,0,3,0,12);body.Children.Add(cost);
            bool change=false;
            if(!UsePlan){
                var select=Btn("Opus 5.6 の契約枠を選ぶ",delegate{change=true;win.Close();},"#DBEBE6","#204D48",13);
                select.IsEnabled=watch==null;Pad(select,0,0,0,12);body.Children.Add(select);
            }
            if(UsePlan||ProviderId==6){
                var billing=Label(UsePlan?"Claude Code のログインを使います。API キーは不要です。追加使用の設定は Claude 側でご確認ください。":
                    "Max の月間 API クレジットを使う場合は、プランと連携した Console 組織のキーを入力してください。残高が尽きると購入分も使われます。",12,Muted);
                body.Children.Add(billing);
                var learn=Btn("契約枠と月間 API クレジットの違い ↗",delegate{
                    try{Process.Start(new ProcessStartInfo("https://support.claude.com/en/articles/17154008-monthly-api-credits-for-max-ultra-and-team-plans"){UseShellExecute=true});}
                    catch{cost.Text="ブラウザーを開けませんでした。";}
                },Page,Accent,12);
                learn.HorizontalAlignment=HorizontalAlignment.Left;learn.Padding=new Thickness(0,4,8,4);Pad(learn,0,0,0,6);body.Children.Add(learn);
            }
            var web=new CheckBox{Content="この会話で Web 検索を許可",IsEnabled=SearchAvailable,IsChecked=webAllowed,
                Foreground=B(Ink),FontSize=14,FontWeight=FontWeights.SemiBold,VerticalContentAlignment=VerticalAlignment.Center};
            web.Click+=delegate{AllowWeb(web.IsChecked==true);};
            var feature=new StackPanel();feature.Children.Add(web);
            var details=Label(SearchAvailable?"天気、ニュース、技術情報などを質問したときに、検索語を外部に送ります。通常の通話でも使えます。画面共有・添付・開発の依頼では検索しません。":
                "Web 検索には「Opus 5.6 · 契約枠」か「Astra · Codex」を選んでください。",12,Muted);
            Pad(details,0,6,0,0);feature.Children.Add(details);
            var surface=new Border{Background=B("#ECEFF7"),Padding=new Thickness(13),CornerRadius=new CornerRadius(10),Child=feature};
            Pad(surface,0,0,0,15);body.Children.Add(surface);
            body.Children.Add(Label("プロジェクトの開発を頼む",14,Ink,true));
            var guide=Label("今回だけ、選んだフォルダーの作業用コピーを使います。対象ファイルを送信前に確認できます。",12,Muted);
            Pad(guide,0,4,0,8);body.Children.Add(guide);
            string selected=null;
            var row=new DockPanel();var path=Label("未選択",12,Muted);
            path.TextTrimming=TextTrimming.CharacterEllipsis;path.TextWrapping=TextWrapping.NoWrap;
            var choose=Btn("フォルダーを選ぶ",delegate{
                using(var dlg=new Forms.FolderBrowserDialog{Description="この依頼で使うプロジェクトだけを選びます",ShowNewFolderButton=false}){
                    if(dlg.ShowDialog(new FolderOwner(win))!=Forms.DialogResult.OK)return;
                    selected=dlg.SelectedPath;path.Text=selected;path.ToolTip=selected;
                }
            });
            Pad(choose,0,0,9,0);Place(row,choose,Dock.Left);row.Children.Add(path);body.Children.Add(row);
            var request=ProjectBox(entry.Text,79,false);request.MaxLength=6000;
            request.ToolTip="例　ジャンプ後に空中でもう一度だけ跳べるようにして";body.Children.Add(request);
            var edit=new CheckBox{Content="変更案の作成も許可する（反映前に確認）",Foreground=B(Ink),FontSize=13,VerticalContentAlignment=VerticalAlignment.Center};
            body.Children.Add(edit);
            var warning=Label(watch!=null?"開発の依頼は画面共有を止めてから行えます。":DemoMode?"開発の依頼には AI を選んでください。":
                "オフのときは読み取り専用。会話の履歴・メモ・添付は渡しません。",12,Muted);
            Pad(warning,0,6,0,0);body.Children.Add(warning);
            var done=Btn("閉じる",win.Close);Pad(done,0,0,8,0);Place(foot,done,Dock.Left);
            var proceed=Btn("共有するファイルを確認",delegate{
                if(selected==null||String.IsNullOrWhiteSpace(request.Text)){
                    warning.Text="フォルダーを選び、依頼内容を入力してください。";warning.Foreground=B("#AD4434");return;
                }
                win.DialogResult=true;
            },Accent,Page,14);
            proceed.MinHeight=36;foot.Children.Add(proceed);
            request.IsEnabled=choose.IsEnabled=edit.IsEnabled=proceed.IsEnabled=watch==null&&!DemoMode;
            if(preview!=null){
                var view=(FrameworkElement)win.Content;win.Content=null;view.Measure(new Size(win.Width,win.MaxHeight));
                var grid=new Grid();grid.Children.Add(view);
                Preview.Render(grid,(int)win.Width,(int)Math.Ceiling(view.DesiredSize.Height),preview,1.35);
                win.Close();return;
            }
            bool start=win.ShowDialog()==true;
            if(!OnScreen||closing)return;
            if(change){ProviderId=7;OpenAccess();return;}
            if(start&&watch==null&&!DemoMode&&Ready())Develop(selected,request.Text.Trim(),edit.IsChecked==true);
        }

        sealed class FolderOwner : Forms.IWin32Window
        {
            public IntPtr Handle {get;private set;}
            internal FolderOwner(Window owner){Handle=new System.Windows.Interop.WindowInteropHelper(owner).Handle;}
        }

        bool InspectProject(string title,string notice,string content,string accept,string report=null,bool manifest=false)
        {
            var body=new StackPanel();var footer=new DockPanel();
            var win=TaskWindow(this,title,728,body,footer);
            body.Children.Add(Label(notice,13,Ink,true));
            if(report!=null){
                body.Children.Add(ProjectBox(report,88,true));
                body.Children.Add(Label(manifest?"共有するファイル":"作業用コピーと元のファイルの差分",13,Ink,true));
            }
            var files=ProjectBox(content,(int)Math.Min(390,SystemParameters.WorkArea.Height*.38),true);
            files.FontFamily=new FontFamily("Cascadia Mono, Consolas, Yu Gothic UI");
            body.Children.Add(files);
            var close=Btn(accept==null?"閉じる":"キャンセル",win.Close);Pad(close,0,0,10,0);Place(footer,close,Dock.Left);
            if(accept!=null){
                var go=Btn(accept,delegate{win.DialogResult=true;},Accent,Page,14);go.MinHeight=36;footer.Children.Add(go);
            }
            return win.ShowDialog()==true;
        }

        async void Develop(string folder,string task,bool edit)
        {
            if(pending!=null||closing||watch!=null||handsFree||listening||LiveMode||DemoMode||!OnScreen)return;
            if(Attachment.ContainsCredentials(task)){SetStatus("依頼文に認証情報が含まれていないか確認してください。",true);return;}
            StopAudio();StopLink();
            var op=new CancellationTokenSource();pending=op;developing=true;Controls();
            var token=op.Token;
            SetStatus("この PC で共有候補を確認中…　Esc で中止");
            try{
                using(var project=await Task.Run(()=>ProjectStage.Create(folder,token),token)){
                    token.ThrowIfCancellationRequested();
                    string detail=folder+"\n"+project.Summary+"\n"+AccessCost+"。依頼文と下のファイル名・必要な内容を "+
                        (UseCodex?"OpenAI":ProviderName)+" に送ります。機密情報がないことをご確認ください。";
                    if(!InspectProject("開発の依頼を確認",detail,project.Manifest,edit?"変更案を依頼する":"読み取りのみで依頼する",task,true)){
                        SetStatus("依頼を取り消しました。");return;
                    }
                    token.ThrowIfCancellationRequested();
                    SetStatus(Body.Who+"が作業用コピーを調べています…　Esc で中止");move("think");
                    string answer;
                    if(UsePlan)answer=await Development.Plan(project,task,edit,token);
                    else{
                        bool codex=UseCodex;string model=ModelFor(ProviderId),secret=key.Password;
                        answer=await Development.Propose(project,task,edit,(rules,input,ct)=>codex?
                            CodexChat.RunAsync(rules+"\n"+input,null,null,ct):Brain.AskAsync(model,secret,rules,input,ct),token);
                    }
                    token.ThrowIfCancellationRequested();
                    string changes=edit?await Task.Run(()=>project.Review(token),token):"";
                    token.ThrowIfCancellationRequested();move("idle");
                    if(changes.Length==0){
                        InspectProject("開発の回答",edit?"反映する変更はありません。":"読み取り専用の回答",answer,null);
                        SetStatus("回答を確認しました。元のファイルは変更していません。");return;
                    }
                    if(!InspectProject("変更案を確認",folder+"\n反映すると、表示したファイルの内容が変わります。",changes,"元のファイルに反映",answer)){
                        SetStatus("変更案を破棄しました。");return;
                    }
                    token.ThrowIfCancellationRequested();
                    await Task.Run(()=>project.Apply(token),token);
                    if(pending==op)SetStatus("確認した変更を反映しました。テストは実行していません。");
                }
            }catch(OperationCanceledException){}
            catch(Exception ex){
                if(pending==op&&!closing)SetStatus(ex is InvalidOperationException?ex.Message:"開発の依頼を完了できませんでした。",true);
            }finally{
                if(pending==op){pending=null;developing=false;move("idle");Controls();FocusEntry();}
                op.Dispose();
            }
        }
    }
}
