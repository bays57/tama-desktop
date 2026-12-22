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
        bool inCall,dictation,talking,heldSpeech,overlap;
        string liveMine="",liveReply="";
        LocalAnswer current;
        static readonly Regex EndPhrase=new Regex(@"^(?:(?:タマ|たま|玉|多摩|(?i:tama))ー?[、, ]*)?(?:ストップ|通話終了|停止|(?:通話|会話)(?:を)?(?:終了|終わり|終わって|止めて)|おしまい|ここまで|おやすみ(?:なさい)?)[。！!、\s]*$");
        static readonly Regex Backchannel=new Regex(@"^(?:うん|ええ|へえ|ほう|なるほど|そうそう|はい|ふん|ああ|うんうん)[。!！、\s]*$");
        static readonly Regex Hold=new Regex(@"^(?:(?:タマ|たま|玉|多摩|(?i:tama))ー?[、, ]*)?(?:待って|ちょっと待って|静かに|ちょっと黙って)[。!！、\s]*$");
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
                    if(now>=1800000||now-lastSound>=(dictation?35000:90000)){
                        bool single=dictation;
                        Pause();SetStatus(single?"聞き取りを終了しました。":"通話を終了しました。");
                    }
                };
            }
            callTimer.Start();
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
                    bool useK=DirectCotton.Enabled;
                    ReleaseSpeech();
                    var directions=useK?persona+"\n最初の一文を短く自然に言い切り、続けても二文まで。質問の最後は「？」にして、息の切れ目だけに読点を打って。":chosenStyle.Perform(persona);
                    var config=DirectPrompt(directions,Mode,History,ConversationMemo(Notebook.Read(5,mode)));
                    SetStatus("Codex 直接通話を準備中…");
                    direct=new CodexRtc(Dispatcher,delegate(string kind,string value){
                        if(!closing&&id==session&&inCall)LiveEvent(kind,value);
                    });
                    direct.Start(config,chosenStyle,useK);return;
                }
                if(LiveMode){
                    var memo=ConversationMemo(Notebook.Read(4,mode));
                    SetStatus("GPT-Live に接続中…");
                    realtime=new Realtime(Dispatcher,delegate(string kind,string value){
                        if(!closing&&id==session&&inCall)LiveEvent(kind,value);
                    }){Masculine=masculine};
                    realtime.Start(key.Password,persona,Mode,History.ToArray(),memo);
                    return;
                }
                SetStatus("日本語認識を準備中…　「聞いています」が合図です。");
                PrepareSpeech();
                if(UseCodex&&watch==null)speechConnection=new CodexStream();
                WatchCall();
                Mic.Start(delegate(string kind,string text){
                    if(!closing&&id==session&&inCall)LocalEvent(kind,text);
                });
            }catch(InvalidOperationException e){VoiceError(e.Message);}
        }
        internal static DirectSession DirectPrompt(string character,string topic,List<string> history,string memo){
            return DirectSession.Conversation(character,topic,history,memo);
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
            talking=heldSpeech=overlap=false;
            if(speechConnection!=null){speechConnection.Dispose();speechConnection=null;}
            entry.Clear();entry.IsUndoEnabled=true;
        }
        void AppendLine(bool user,string message)
        {
            if(String.IsNullOrWhiteSpace(message))return;
            if(Brain.LooksLikeApiKey(message))message="（認証情報を非表示）";
            int n=History.Count;
            if(n==0&&!user){History.Add("（通話開始）");n++;}
            string asked=null,before="";
            if(user==(n%2==0)){
                if(!user){asked=History[n-1];if(n>1)before=History[n-2];}
                History.Add(message);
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
                    if(direct!=null)Meter(direct.InputLevel,"Windows の既定の入力");
                    else if(realtime!=null)Meter(realtime.InputLevel,"Windows の既定の入力");
                    return;
                case "connected":SetStatus(value);return;
                case "motion":move(value);return;
                case "state":SetStatus(value);return;
                case "error":VoiceError(value);return;
                case "end":Pause();SetStatus(value);return;
                case "input":liveMine=value;break;
                case "output":liveReply=value;break;
                case "user":
                    liveMine="";AppendLine(true,value);
                    // Only a completed offer from the caller, never partial
                    // captions or the assistant repeating the same phrase.
                    if(Gesture(value,DragonLook)=="snack")move("snack");
                    break;
                case "assistant":liveReply="";AppendLine(false,value);break;
                default:return;
            }
            Caption((liveMine.Length>0?"自分　"+liveMine:"")+(liveMine.Length>0&&liveReply.Length>0?"\n":"")+
                (liveReply.Length>0?"たま　"+liveReply:""));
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
            if(!old.Completed){
                old.Stop.Cancel();
                if(speechConnection!=null){speechConnection.Dispose();speechConnection=null;}
            }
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
                var prior=History.GetRange(0,History.Count-1).ToArray();
                reply.Action=Gesture(msg,DragonLook);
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
                    answer=Demo.Reply(Mode,prior,msg,null,null,DragonLook);
                }else if(watch!=null){
                    answer=await ConsultGame(msg,prior,reply.Stop.Token);
                }else{
                    string memo=ConversationMemo(Notebook.Read(provider.SelectedIndex,mode));
                    if(UseCodex){
                        if(speechConnection==null)speechConnection=new CodexStream();
                        string prompt=CodexChat.Compose(persona+SpeechStyle,Mode,prior,msg,null,null,memo);
                        answer=await speechConnection.Reply(prompt,fragment,reply.Stop.Token);
                    }else{
                        answer=await Brain.StreamAsync(provider.SelectedIndex==1?"openai":"anthropic",key.Password,
                            persona+SpeechStyle,Mode,prior,msg,reply.Stop.Token,memo,fragment);
                    }
                }
                if(current!=reply||!inCall)return;
                reply.Completed=true;reply.Answer=answer.Trim();
                string missing=answer.Substring(Math.Min(reply.Received,answer.Length));
                if(missing.Length>0)reply.Buffer.Append(missing);
                Slice(reply,true);
            }catch(GameWindow.BlankFrameException){
                if(current!=reply||!inCall)return;
                current=null;AppendLine(false,"（画面が暗転中か単色のため送信を見送りました）");
                Waiting();SetStatus("映像が戻ったらもう一度話しかけてください。",true);
            }catch(OperationCanceledException){}
            catch(Exception ex){if(current==reply)VoiceError(ex is InvalidOperationException?ex.Message:"音声の返事を取得できませんでした。");}
            finally{reply.Stop.Dispose();}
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
            Caption("たま　"+reply.Phrase);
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
            },delegate(string error){if(current==reply)VoiceError(error);});
            if(!reply.Audible&&playing)ShowPhrase(reply);
        }
    }
}
