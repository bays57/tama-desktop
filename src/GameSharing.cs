using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        GameWatch watch;
        DispatcherTimer watchTimer;
        CancellationTokenSource suggesting;
        Button shareGame,askGame;
        Border shareRow;
        readonly TextBlock sharing=Label("",12,"#216258",true);
        bool micReady,viewLost;
        const string TogetherHint="\n今は同じ画面を見ながら声で話している。実況や雑談には、改善の話にせずそのまま反応して。";

        // The button is always in the same place. The strip below it appears only while sharing.
        void BuildSharing(DockPanel line,DockPanel dock)
        {
            shareGame=Btn("画面を一緒に見る",ToggleSharing,"#DBEBE6","#204D48");
            shareGame.Padding=new Thickness(12,4,12,4);shareGame.MinHeight=32;Place(line,shareGame,Dock.Right);
            var inner=new DockPanel();
            shareRow=new Border{CornerRadius=new CornerRadius(10),Padding=new Thickness(12,4,4,4),Background=B("#E3F1EC"),Child=inner};
            Pad(shareRow,16,0,16,12);Place(dock,shareRow,Dock.Top);
            askGame=Btn("今の場面は？",Submit,"#FFFFFF",Ink,12);
            askGame.Padding=new Thickness(12,4,12,4);askGame.MinHeight=32;askGame.ToolTip="いまの画面を送って、気づいたことを聞く";Place(inner,askGame,Dock.Right);
            sharing.TextWrapping=TextWrapping.NoWrap;sharing.TextTrimming=TextTrimming.CharacterEllipsis;
            Pad(sharing,0,8,8,8);inner.Children.Add(sharing);
        }

        void SharingControls(bool editable)
        {
            bool on=watch!=null;
            shareGame.Content=on?"共有停止":"画面を一緒に見る";
            shareGame.Background=B(on?"#9A4145":"#DBEBE6");shareGame.Foreground=B(on?Page:"#204D48");
            shareGame.ToolTip=on?inCall?"画面共有だけを止めます。通話は続きます。":"画面共有と進行中の送信を止めます（Esc）":
                "ゲームを選び、いまの画面を見ながら相談・自動提案。通話中でも始められます。";
            shareGame.IsEnabled=on||CanShare;
            shareGame.Visibility=LiveMode?Visibility.Collapsed:Visibility.Visible;
            shareRow.Visibility=on?Visibility.Visible:Visibility.Collapsed;
            askGame.Visibility=handsFree?Visibility.Collapsed:Visibility.Visible;
            askGame.IsEnabled=editable&&entry.Text.Length==0;
            if(on){
                attach.IsEnabled=key.IsEnabled=keep.IsEnabled=false;
                RefreshSharing();
            }
        }

        void RefreshSharing()
        {
            if(watch==null)return;
            string state=suggesting!=null?"考え中":!watch.Automatic?"相談のみ":
                !watch.Foreground()?"ゲーム待ち":handsFree&&!inCall?"音声相談中":"自動提案 "+watch.Sent+"/"+GameWatch.AutoLimit;
            sharing.Text="● "+state+" · "+watch.AppName;
            sharing.ToolTip="共有中　"+watch.AppName+"　·　"+(watch.Coach?"プレイの改善":"ゲームの改善")+
                (watch.Seconds==0?"　·　相談のみ":"　·　自動送信 "+watch.Sent+" / "+GameWatch.AutoLimit+"（最短 "+watch.Seconds+" 秒間隔）")+
                "\n文字・声での質問にも画像を添えます。";
        }

        // A call on the local microphone can gain or lose the picture at any time, whatever its topic.
        bool CanShare{get{return watch==null&&!closing&&!LiveMode&&(inCall||pending==null&&!handsFree&&!listening);}}

        void ToggleSharing()
        {
            if(watch!=null){EndSharing("画面共有を終了しました。");return;}
            if(!CanShare)return;
            if(DemoMode){SetStatus("画面を見るには、上の「"+Body.Who+"」の下で契約枠、Codex、API のいずれかを選んでください。");return;}
            if(attachment!=null){SetStatus("添付を送るか外してから、ゲームを選んでください。");return;}
            if(!Ready())return;
            if(!inCall){StopAudio();StopLink();}
            PickGame();
        }

        void EndSharing(string notice,bool warn=false)
        {
            if(!inCall){Pause();SetStatus(notice,warn);return;}
            StopWatching();viewLost=true;
            lastSound=clock.ElapsedMilliseconds; // Long silences only counted as normal while sharing.
            // An answer about the picture stops with it. The same question is asked again without one.
            bool again=current!=null&&!current.Completed;
            if(again)CancelAnswer(true);
            if(again&&!talking)Waiting();
            Controls();SetStatus(notice+"通話は続いています。",warn);
            if(again&&!talking&&History.Count%2==1)StartAnswer();
        }

        // Not the caller's doing. They are looking at the game, so a line in this window is not enough.
        void LoseSharing(string notice,bool warn=false)
        {
            EndSharing(notice,warn);
            if(!inCall||talking)return;
            if(current==null){Interject(Body.Unshared,null);return;}
            current.Queue.Enqueue(Body.Unshared);SpeakNext(current);
        }

        void BeginWatching(GameWindow window,bool coach,int seconds)
        {
            if(!IsVisible||!CanShare||!inCall&&mode!=1||DemoMode||attachment!=null||!window.IsValid||!Ready())return;
            StartWatching(new GameWatch(window.AppName,coach,seconds,()=>window.IsValid,()=>window.IsForeground,
                ()=>GameWatch.Read(window),ReplyToGame));
        }

        void StartWatching(GameWatch selected)
        {
            watch=selected;viewLost=false;
            if(watchTimer==null){
                watchTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
                watchTimer.Tick+=async delegate{await WatchTick();};
            }
            watchTimer.Start();
            Controls();
            SetStatus(inCall?"画面を見ながら話しています。そのまま話しかけてください。":
                selected.Automatic?"ゲームに戻ると、変化を見て提案します。声での相談は「声で話す」から。":
                "相談するときだけ画面を送ります。「声で話す」でも相談できます。");
            FocusEntry();
        }

        void StopWatching()
        {
            if(watch==null)return;
            watchTimer.Stop();watch.Stop();watch=null;
            CancelSuggestion();
        }

        void CancelSuggestion()
        {
            var op=suggesting;
            if(op!=null){suggesting=null;op.Cancel();RefreshSharing();}
        }

        // Without a call, sharing stops when this window goes away.
        bool KeepSharing{get{return handsFree||OnScreen;}}

        bool CanSuggest()
        {
            return watch!=null&&KeepSharing&&IsEnabled&&!closing&&!LiveMode&&!DemoMode&&
                pending==null&&!playing&&!talking&&current==null&&entry.Text.Length==0&&attachment==null&&
                History.Count%2==0&&(inCall?micReady:!handsFree&&!listening);
        }

        async Task WatchTick()
        {
            var active=watch;
            if(active==null)return;
            try{
                if(!active.Active||!KeepSharing){
                    LoseSharing("共有を終了しました。続けるにはゲームを選び直してください。");return;
                }
                RefreshSharing();
                if(!active.Foreground()||!IsEnabled||!active.SampleDue||suggesting!=null)return;
                var frame=await active.Sample();
                if(active!=watch||!CanSuggest()||!active.Foreground()||!active.SuggestionDue)return;
                using(var op=new CancellationTokenSource()){
                    suggesting=op;
                    try{
                        string result=await active.Ask(frame,"この場面で、新しく試せる工夫があれば一つだけ。",Body.Recall(History),
                            true,CanSuggest,op.Token);
                        if(active!=watch||suggesting!=op||!CanSuggest()||String.IsNullOrWhiteSpace(result))return;
                        if(!active.Foreground()&&!IsActive)return;
                        result=result.Trim();
                        string action=TakeExpression(ref result);
                        if(result.Length==0||result.StartsWith(GameShot.Skip,StringComparison.OrdinalIgnoreCase))return;
                        int count=History.Count;
                        result=Body.Sign(result);
                        if(count>=2&&History[count-1]==result)return;
                        History.Add(GameShot.Marker+" "+frame.Utc.ToLocalTime().ToString("HH:mm:ss"));
                        History.Add(result);
                        if(History.Count>TalkLog.Lines)History.RemoveRange(0,2);
                        SaveTalk();RenderHistory();
                        string said=Look.Words(History,History.Count-1);
                        if(inCall)Interject(said,action);
                        else if(aloud)ReadReply(said,action);
                        else move(action??"chat");
                    }catch(Exception){
                        if(!op.IsCancellationRequested)throw;
                    }finally{
                        if(suggesting==op){suggesting=null;RefreshSharing();}
                    }
                }
            }catch(GameWindow.BlankFrameException){
                // Fades and loading screens should not interrupt a conversation.
                if(active==watch)sharing.Text="● 映像待ち · "+active.AppName;
            }catch(OperationCanceledException){}
            catch(Exception e){
                if(watch!=active)return;
                LoseSharing("共有を終了しました。"+(e is InvalidOperationException?e.Message:"画面を確認できませんでした。"),true);
            }
        }

        async Task<string> ConsultGame(string message,string[] history,CancellationToken token,Action<string> delta=null)
        {
            CancelSuggestion();
            var active=watch;
            GameFrame frame=null;
            // A black or minimized game must not leave a caller without an answer.
            try{frame=await active.Latest();}catch{if(delta==null)throw;}
            return await active.Ask(frame,message,history,false,()=>active==watch&&KeepSharing&&!closing,token,delta);
        }

        Task<string> ReplyToGame(GameShot shot,CancellationToken token)
        {
            string hint=shot.Hint.Replace(GameShot.Marker,Body.Heading);
            if(!inCall)return AttachedReply(Role+hint+ExpressionHint+(handsFree?SpokenHint:""),
                shot.History,shot.Message,shot.Picture,token);
            return SpokenReply(Role+hint+(shot.Delta!=null&&shot.Picture!=null?TogetherHint:"")+SpeechStyle,
                shot.History,shot.Message,shot.Picture,shot.Delta??delegate{},token);
        }

        // One connection stays open through the call, and the voice can start before the reply is complete.
        Task<string> SpokenReply(string role,string[] history,string message,Attachment item,
            Action<string> delta,CancellationToken token)
        {
            string name=item==null?null:item.Name;
            string memo=ConversationMemo(Notebook.Read(ProviderId,mode));
            if(UsePlan||CanSearch(item))return LocalReply(role,history,message,item,memo,token,delta);
            if(!UseCodex)return Brain.StreamAsync(ModelFor(ProviderId),key.Password,role,Mode,
                history,message,name,item==null?null:item.Data,token,memo,delta);
            if(speechConnection==null||speechConnection.Closed)speechConnection=new CodexStream(Body.Who);
            return speechConnection.Reply(CodexChat.Compose(role,Mode,history,message,name,null,memo,Body.Who),item,delta,token);
        }

        Task<string> AttachedReply(string role,string[] history,string message,Attachment item,CancellationToken token)
        {
            string name=item==null?null:item.Name,data=item==null?null:item.Data;
            string memo=ConversationMemo(Notebook.Read(ProviderId,mode));
            if(UsePlan||CanSearch(item))return LocalReply(role,history,message,item,memo,token,null);
            return UseCodex?CodexChat.ReplyAsync(role,Mode,history,message,name,data,memo,token,Body.Who):
                Brain.ReplyAsync(ModelFor(ProviderId),key.Password,role,Mode,history,message,name,data,token,memo);
        }
        Task<string> LocalReply(string role,string[] history,string message,Attachment item,string memo,
            CancellationToken token,Action<string> delta)
        {
            bool web=CanSearch(item);
            string name=item==null?null:item.Name;
            string prompt=CodexChat.Compose(role,Mode,history,message,name,item==null?null:item.Data,memo,Body.Who,web,handsFree);
            if(UsePlan)return ClaudePlan.ReplyAsync(prompt,Brain.IsImage(name)?item:null,token,delta,web);
            return CodexChat.RunAsync(prompt,null,null,token,web);
        }
    }
}
