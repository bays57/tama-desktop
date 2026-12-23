using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        LocalMic localMic;
        Realtime realtime;
        CodexRtc direct;
        CodexStream speechConnection;
        DispatcherTimer callTimer;
        readonly Stopwatch clock=new Stopwatch();
        long lastSound;
        bool inCall,dictation,talking,heldSpeech,overlap,answered;
        string liveMine="",liveReply="";
        LocalAnswer current;
        static readonly Regex EndPhrase=new Regex("^(?:"+Look.Called+@"[、, ]*)?(?:ストップ|通話終了|停止|(?:通話|会話)(?:を)?(?:終了|終わり|終わって|止めて)|おしまい|ここまで|おやすみ(?:なさい)?)[。！!、\s]*$");
        static readonly Regex Backchannel=new Regex(@"^(?:うん|ええ|へえ|ほう|なるほど|そうそう|はい|ふん|ああ|うんうん)[。!！、\s]*$");
        static readonly Regex Hold=new Regex("^(?:"+Look.Called+@"[、, ]*)?(?:待って|ちょっと待って|静かに|ちょっと黙って)[。!！、\s]*$");
        const string SpeechStyle="\n短い日本語の音声会話です。気軽な一言から入って。最初の一文に気持ちか意見をひとつ、長くても二文くらい。毎回聞き返さない。見出し、話者名、ト書き、顔文字、記号の飾りは不要。聞き間違いらしい箇所は話の前後で補い、肝心な所だけ確認して。";
        void Meter(double amount,string source){
            meter.Visibility=System.Windows.Visibility.Visible;
            meter.Value=Math.Max(meter.Value*.58,amount);
            meter.ToolTip="マイク入力レベル　·　"+source;
        }
        LocalMic Mic{get{
            if(localMic==null){
                localMic=new LocalMic(Dispatcher);
                localMic.Level=delegate(double volume){
                    if(!dictation&&(!inCall||LiveMode))return;
                    Meter(Math.Sqrt(volume),localMic.Device+"　"+localMic.Microphone);
                };
            }
            return localMic;
        }}
        void WatchCall()
        {
            lastSound=0;clock.Restart();
            if(callTimer==null){
                callTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
                callTimer.Tick+=delegate{
                    long now=clock.ElapsedMilliseconds;
                    if(!TimeUp(now,InFront))return;
                    if(dictation){Pause();SetStatus("聞き取りを終了しました。");return;}
                    StopWatching();StopAudio();
                    SetStatus(now>=Longest?"開始から30分たったので、通話を終了しました。":"90秒間話しかけられなかったので、通話を終了しました。");
                    CallEnded(Body.TimesUp);
                };
            }
            callTimer.Start();
        }
        const int Longest=1800000;
        // Silence ends a call only while this window is in front. Someone who plays or works in another window,
        // with or without sharing it, can be quiet for minutes. The voice stays on this PC until it becomes words.
        bool TimeUp(long now,bool front)
        {
            long quiet=now-lastSound;
            return now>=Longest||(dictation?quiet>=35000:front&&watch==null&&quiet>=90000);
        }

        // For the pet. While this window is closed, nothing else shows that the microphone is on.
        internal bool OnCall{get{return handsFree;}}
        internal string CallLabel{get{return !handsFree?null:inCall&&!micReady?"通話の準備中…":watch!=null?"● 通話中 · 共有中":"● 通話中";}}
        // Between gestures. In a call the pet shows whose turn it is.
        internal string Pose{get{return !handsFree?"idle":playing?"speak":current!=null||pending!=null?"think":"listen";}}

        // The call ended without being asked to. For someone looking at another window, a line in this one is not enough.
        void CallEnded(string said)
        {
            if(!OnScreen)News="通話が終了しました";
            if(closing||InFront||said==null)return;
            playing=true;int id=session;Controls();
            Action done=delegate{
                if(closing||id!=session||!playing)return;
                playing=false;Controls();move("idle");
            };
            SpeakReply(said,delegate{if(!closing&&id==session&&playing)move("speak");},done,delegate{done();});
        }
        // Nobody is there to hear a notice, for example at a locked PC.
        internal void EndCall(string notice)
        {
            if(!handsFree)return;
            Pause();SetStatus(notice);CallEnded(null);
        }
        void BeginDictation()
        {
            int id=++session;listening=dictation=true;Controls();move("listen");
            SetStatus("日本語認識を準備中…　マイク開始まで少しお待ちください。");
            WatchCall();
            Mic.Start(delegate(string kind,string text){
                if(closing||id!=session||!dictation)return;
                if(kind=="error"){VoiceError(text);return;}
                if(kind=="listening"||kind=="speech"||kind=="empty"){lastSound=clock.ElapsedMilliseconds;SetStatus("聞いています…　発話後に文を確認できます。\n"+Mic.Microphone);}
                if(kind=="partial")SetStatus("認識中　"+text);
                if(kind!="text"||String.IsNullOrWhiteSpace(text))return;
                StopAudio();entry.AppendText(text);entry.CaretIndex=entry.Text.Length;FocusEntry();
                SetStatus("聞き取りました。内容を確認して送信してください。");
            });
        }
        void BeginDuplex()
        {
            StopLink();
            int id=++session;handsFree=inCall=listening=true;
            Controls();move("listen");entry.IsUndoEnabled=false;
            try{
                if(DirectMode){
                    bool useK=Body==Look.Reo?ReoSpeech.Enabled(true):DirectCotton.Enabled;
                    var style=Body==Look.Reo?VoiceStyle.Reo:chosenStyle;
                    ReleaseSpeech();
                    var directions=useK?Role+"\n最初の一文を短く自然に言い切り、続けても二文まで。質問の最後は「？」にして、息の切れ目だけに読点を打って。":style.Perform(Role);
                    var config=DirectPrompt(directions,Mode,Body.Recall(History),ConversationMemo(Notebook.Read(5,mode)),Body);
                    SetStatus("Codex 直接通話を準備中…");
                    direct=new CodexRtc(Dispatcher,delegate(string kind,string value){
                        if(!closing&&id==session&&inCall)LiveEvent(kind,value);
                    });
                    direct.Start(config,style,useK);return;
                }
                if(LiveMode){
                    var memo=ConversationMemo(Notebook.Read(4,mode));
                    SetStatus("GPT-Live に接続中…");
                    realtime=new Realtime(Dispatcher,delegate(string kind,string value){
                        if(!closing&&id==session&&inCall)LiveEvent(kind,value);
                    }){Masculine=Body==Look.Reo?reoMasculine:masculine};
                    realtime.Start(key.Password,Body==Look.Reo?VoiceStyle.Reo.Perform(Role):Role,Mode,Body.Recall(History),memo);
                    return;
                }
                SetStatus("日本語認識を準備中…　「聞いています」が合図です。");
                PrepareSpeech();
                if(UseCodex&&!webAllowed)speechConnection=new CodexStream(Body.Who);
                WatchCall();
                Mic.Start(delegate(string kind,string text){
                    if(!closing&&id==session&&inCall)LocalEvent(kind,text);
                });
            }catch(InvalidOperationException e){VoiceError(e.Message);}
        }
        internal static DirectSession DirectPrompt(string character,string topic,IList<string> history,string memo,Look look=null){
            return DirectSession.Conversation(character,topic,history,memo,look);
        }
        void EndDuplex()
        {
            if(!inCall&&!dictation)return;
            if(callTimer!=null)callTimer.Stop();
            clock.Stop();dictation=false;
            meter.Visibility=System.Windows.Visibility.Collapsed;meter.Value=0;
            if(localMic!=null)localMic.Stop();
            if(!inCall)return;
            inCall=micReady=false;
            if(realtime!=null||direct!=null){
                if(direct!=null){direct.Dispose();direct=null;}
                if(realtime!=null){realtime.Dispose();realtime=null;}
                if(liveMine.Length>0)AppendLine(true,liveMine);
                if(liveReply.Length>0)AppendLine(false,liveReply);
                liveMine=liveReply="";
            }
            CancelAnswer(false);
            if(History.Count%2==1)AppendLine(false,"（通話終了）");
            talking=heldSpeech=overlap=answered=viewLost=false;
            if(speechConnection!=null){speechConnection.Dispose();speechConnection=null;}
            entry.Clear();entry.IsUndoEnabled=true;
        }
        void AppendLine(bool user,string message)
        {
            if(String.IsNullOrWhiteSpace(message))return;
            if(Brain.LooksLikeApiKey(message))message="（認証情報を非表示）";
            int n=History.Count;
            // A character that speaks first needs a line to answer, and must not continue a reply by the other one.
            if(!user&&n%2==0&&(n==0||Look.Speaker(History,n-1)!=Body.Who)){History.Add("（通話開始）");n++;}
            string asked=null,before="";
            if(user==(n%2==0)){
                if(!user){asked=History[n-1];if(n>1)before=Body.Recall(History)[n-2];}
                History.Add(user?message:Body.Sign(message));
            }else History[n-1]+="\n"+message;
            if(History.Count>TalkLog.Lines)History.RemoveRange(0,2);
            SaveTalk();RenderHistory();
            // The first line of a reply completes the user's turn. Later lines only extend the reply.
            if(asked!=null)ListenForOrder(before,asked);
        }
        void Caption(string text){entry.Text=text;entry.CaretIndex=text.Length;entry.ScrollToEnd();}
        void LiveEvent(string kind,string value)
        {
            switch(kind){
                case "meter":
                    micReady=true;
                    if(direct!=null)Meter(direct.InputLevel,"Windows の既定の入力");
                    else if(realtime!=null)Meter(realtime.InputLevel,"Windows の既定の入力");
                    return;
                case "connected":SetStatus(value);return;
                case "motion":move(value);return;
                case "state":SetStatus(value);return;
                case "error":VoiceError(value);return;
                case "end":Pause();SetStatus(value);if(value!=LiveCaptions.Asked)CallEnded(Body.TimesUp);return;
                case "input":liveMine=value;break;
                case "output":liveReply=value;break;
                case "user":
                    liveMine="";AppendLine(true,value);
                    // Only a completed request from the caller, never partial
                    // captions or the assistant repeating the same phrase.
                    string act=Gesture(value,Body);
                    if(act=="snack"||Familiar.ReoDuration(act)>0)move(act);
                    break;
                case "assistant":liveReply="";AppendLine(false,value);break;
                default:return;
            }
            Caption((liveMine.Length>0?"自分　"+liveMine:"")+(liveMine.Length>0&&liveReply.Length>0?"\n":"")+
                (liveReply.Length>0?Body.Who+"　"+liveReply:""));
        }
        void Waiting()
        {
            Caption("");move("listen");
            SetStatus("聞いています　·　「ストップ」または Esc で終了"+
                (localMic!=null&&!String.IsNullOrEmpty(localMic.Microphone)?"\n"+localMic.Microphone:""));
        }
        void LocalEvent(string kind,string text)
        {
            if(kind=="error"){VoiceError(text);return;}
            if(kind!="level")lastSound=clock.ElapsedMilliseconds;
            if(kind=="listening"){micReady=true;Waiting();return;}
            if(kind=="speech"||kind=="partial"||kind=="text")CancelSuggestion();
            if(kind=="speech"){
                talking=true;overlap=current!=null;
                PrepareSpeech(); // The voice engine rests during a long silence.
                if(watch!=null)watch.Glance();
                if(playing&&!heldSpeech){
                    heldSpeech=voice is Voice&&((Voice)voice).SuspendPlayback();
                    if(!heldSpeech)CancelAnswer(true);
                }
                move("listen");SetStatus("聞いています…");return;
            }
            if(kind=="empty"){ContinueAnswer();return;}
            if(kind=="partial"){Caption(text);return;}
            if(kind!="text"||String.IsNullOrWhiteSpace(text))return;
            text=text.Trim();talking=false;
            if(EndPhrase.IsMatch(text)){
                Pause();if(text.Contains("おやすみ"))move("sleep");
                SetStatus("通話を終了しました。");return;
            }
            if(Hold.IsMatch(text)){if(watch!=null)watch.Defer();CancelAnswer(true);overlap=false;Waiting();return;}
            if((current!=null||overlap)&&Backchannel.IsMatch(text)){ContinueAnswer();return;}
            overlap=false;
            if(Brain.LooksLikeApiKey(text)){VoiceError("API キーらしき文字列を検出し、送信前に停止しました。");return;}
            CancelAnswer(true);
            AppendLine(true,text);Caption("");
            StartAnswer();
        }
        void ContinueAnswer()
        {
            talking=overlap=false;Caption("");
            if(current==null){Waiting();return;}
            if(heldSpeech&&voice is Voice)((Voice)voice).ResumePlayback();
            heldSpeech=false;
            if(!playing){SpeakNext(current);return;}
            ShowPhrase(current);
        }
        sealed class LocalAnswer
        {
            public readonly CancellationTokenSource Stop=new CancellationTokenSource();
            public readonly StringBuilder Buffer=new StringBuilder(),Heard=new StringBuilder();
            public readonly Queue<string> Queue=new Queue<string>();
            public bool Completed,Audible,Automatic;
            public int Received;
            public string Answer,Action,Phrase;
        }
        void CancelAnswer(bool resume)
        {
            var old=current;
            if(old==null)return;
            current=null;heldSpeech=false;
            if(!old.Completed)old.Stop.Cancel();
            voice.Stop();playing=false;
            if(!old.Automatic){
                if(old.Heard.Length!=0)AppendLine(false,old.Heard.ToString()+"…");
                else if(old.Completed&&History.Count%2==1)AppendLine(false,"（途中で中断）");
            }
            if(resume&&localMic!=null)localMic.Playback(false);
        }
        async void StartAnswer()
        {
            var reply=new LocalAnswer();current=reply;
            move("think");SetStatus("考え中　·　続けて話しても大丈夫です");
            try{
                string msg=History[History.Count-1];
                var prior=Body.Recall(History.GetRange(0,History.Count-1));
                reply.Action=Gesture(msg,Body);
                if(reply.Action=="snack"){move("snack");reply.Action=null;}
                Action<string> fragment=delegate(string part){
                    if(Dispatcher.HasShutdownStarted)return;
                    Dispatcher.BeginInvoke(new Action(delegate{
                        if(current!=reply||!inCall||reply.Completed)return;
                        reply.Received+=part.Length;reply.Buffer.Append(part);Slice(reply,false);
                    }));
                };
                string answer;
                if(DemoMode){
                    await Task.Delay(130,reply.Stop.Token);
                    answer=Demo.Reply(Mode,prior,msg,null,null,Body);
                }else if(watch!=null)answer=await ConsultGame(msg,prior,reply.Stop.Token,fragment);
                else answer=await SpokenReply(Role+(viewLost?GameShot.Ended:"")+SpeechStyle,prior,msg,null,fragment,reply.Stop.Token);
                if(current!=reply||!inCall)return;
                answered=reply.Completed=true;reply.Answer=answer.Trim();
                string missing=answer.Substring(Math.Min(reply.Received,answer.Length));
                if(missing.Length>0)reply.Buffer.Append(missing);
                Slice(reply,true);
            }catch(OperationCanceledException){}
            catch(Exception ex){
                if(current!=reply)return;
                if(!answered){VoiceError(ex is InvalidOperationException?ex.Message:"音声の返事を取得できませんでした。");return;}
                // One failure in a working call is no reason to hang up. The caller may be looking at a game, so say it.
                answered=false;CancelAnswer(true);
                Interject(Body.Lost,null);
            }finally{reply.Stop.Dispose();}
        }
        // Say something that does not answer the caller's last line.
        void Interject(string text,string action)
        {
            current=new LocalAnswer{Completed=true,Automatic=true,Answer=text,Action=action};
            current.Stop.Dispose();
            current.Buffer.Append(text);Slice(current,true);
        }
        void Slice(LocalAnswer reply,bool final)
        {
            string text=reply.Buffer.ToString();
            int cut=0;
            for(int k=0;k<text.Length;k++){
                if("。！？!?…\n".IndexOf(text[k])<0&&(text[k]!='、'||k-cut<14))continue;
                string sentence=text.Substring(cut,k-cut+1).Trim();cut=k+1;
                if(sentence.Length>0)reply.Queue.Enqueue(sentence);
            }
            if(final){
                var tail=text.Substring(cut).Trim();
                if(tail.Length>0)reply.Queue.Enqueue(tail);
                cut=text.Length;
            }
            reply.Buffer.Remove(0,cut);
            SpeakNext(reply);
        }
        void ShowPhrase(LocalAnswer reply)
        {
            if(reply==null||current!=reply||!inCall||talking)return;
            Caption(Body.Who+"　"+reply.Phrase);
            if(!reply.Audible){
                move("think");SetStatus("声を準備中…　·　続けて話せます");
                return;
            }
            move("speak");SetStatus(speakerMode?"読み上げ中　·　Esc で終了":"話しています　·　途中で話しかけられます");
        }
        void SpeakNext(LocalAnswer reply)
        {
            if(current!=reply||!inCall||playing||talking)return;
            if(reply.Queue.Count==0){
                if(!reply.Completed)return;
                current=null;if(!reply.Automatic)AppendLine(false,reply.Answer);Waiting();
                if(reply.Action!=null)move(reply.Action);
                return;
            }
            string phrase=reply.Queue.Dequeue();
            playing=true;reply.Phrase=phrase;reply.Audible=false;
            SpeakReply(phrase,delegate{
                if(current!=reply||!inCall)return;
                // Keep normal VAD sensitivity and speaker-mode input active during synthesis.
                reply.Audible=true;
                if(localMic!=null)localMic.Playback(true,speakerMode);
                ShowPhrase(reply);
            },delegate{
                if(current!=reply||!inCall)return;
                reply.Heard.Append(phrase);playing=heldSpeech=reply.Audible=false;
                if(localMic!=null)localMic.Playback(false);
                SpeakNext(reply);
            },delegate(string error){if(current==reply)VoiceError(error,true);});
            if(!reply.Audible&&playing)ShowPhrase(reply);
        }
    }
}
