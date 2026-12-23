using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace NagiDesk
{
    internal sealed partial class Chat
    {
        const int MaxTurns=10;
        string ExpressionHint{get{
            string extra=Body==Look.Reo?"、[reoProud]（胸を張る）、[reoHero]（ヒーロー飛び）、[reoCross]（腕組み）、[reoRoar]（小さな雄叫び）":"";
            return "\n返事の気分を表情で示したいときだけ、先頭に [happy]（喜ぶ）、[think]（考え込む）、[nod]（うなずく）"+extra+"のどれか一つを付けて。毎回は不要。その後は発言だけを書いて。";
        }}
        const string SpokenHint="\n今は音声で会話している。読み上げやすい短い日本語で、まずは一息で言える長さのひとことを返して。";
        int session;
        void Controls()
        {
            bool busy=pending!=null,editable=!busy&&!handsFree&&!listening;
            chatMode.IsEnabled=gameMode.IsEnabled=provider.IsEnabled=key.IsEnabled=keep.IsEnabled=editable;
            chip.IsEnabled=editable;attach.IsEnabled=editable&&!LiveMode;
            entry.IsReadOnly=busy||handsFree||LiveMode;
            placeholder.Text=handsFree||LiveMode?"通話中の字幕がここに出ます":watch!=null?"今の場面について聞く…":Body.Who+"と話す…";
            mike.IsEnabled=!LiveMode&&!handsFree&&!busy;
            if(playing||listening)Mark(mike,StopIcon,listening?"聞き取りを止める":"読み上げを止める");
            else Mark(mike,MikeIcon,"声で入力する");
            // Calls start at the top and end at the bottom, where the captions are.
            hands.Visibility=handsFree||LiveMode?Visibility.Collapsed:Visibility.Visible;
            hands.IsEnabled=!busy&&!listening;
            attach.Visibility=mike.Visibility=hands.Visibility;
            typing.Visibility=LiveMode&&!handsFree?Visibility.Visible:Visibility.Collapsed;
            send.IsEnabled=!listening||handsFree;
            send.Content=handsFree?"通話終了":LiveMode?"通話開始":busy?"中止":"送信";
            send.Background=B(handsFree?"#9A4145":Accent);
            send.ToolTip=handsFree?"Esc でも終了できます。":LiveMode||busy?null:"Enter でも送信できます。改行は Shift ＋ Enter です。";
            shut.ToolTip="会話画面を閉じる"+(handsFree?"（通話は続きます）":watch!=null?"（画面の共有は止まります）":"");
            SharingControls(editable);
            AccessControls(editable);
            RefreshLink();
        }
        public void Pause()
        {
            developing=false;
            StopWatching();
            var op=pending;pending=null;if(op!=null)op.Cancel();
            StopAudio();
            ReleaseSpeech();
        }
        void ReleaseSpeech()
        {
            var local=voice as Voice;
            if(local!=null)local.ReleaseCotton();
        }
        void StopAudio()
        {
            if(handsFree&&!OnScreen)webAllowed=false;
            ++session;EndDuplex();voice.Stop();handsFree=listening=playing=false;
            Controls();move("idle");SetStatus();
        }
        // Mute when the voice itself is what failed.
        void VoiceError(string err,bool mute=false)
        {
            bool call=handsFree;
            StopWatching();StopAudio();
            // A stored key that may have been refused has to be within reach again.
            if(WithKey&&Regex.IsMatch(err,"API ?キー.*確認")){editKey=true;ShowKey();}
            SetStatus(err,true);
            if(call)CallEnded(mute?null:Body.Dropped);
            else if(!OnScreen&&News==null)News="返事に失敗しました";
        }
        Action<string> ErrorFor(int id,bool mute=false)
        {
            return delegate(string error){if(!closing&&id==session)VoiceError(error,mute);};
        }
        void ToggleListen()
        {
            if(listening||playing){StopAudio();return;}
            if(handsFree||pending!=null)return;
            CancelSuggestion();StopLink();
            if(voice is Voice&&LocalMic.Available){BeginDictation();return;}
            int id=++session;
            listening=true;Controls();move("listen");
            SetStatus("聞いています…　認識した文を確認してから送信できます。");
            voice.Listen(delegate(string s){
                if(id!=session||closing)return;
                StopAudio();entry.AppendText(s);entry.CaretIndex=entry.Text.Length;FocusEntry();
                SetStatus("聞き取りました。文を確認して送信してください。");
            },ErrorFor(id));
        }
        bool Ready()
        {
            if(UsePlan&&!ClaudePlan.Available){
                SetStatus("Claude Code をインストールし、Claude プランでログインしてください。API には切り替えません。",true);return false;
            }
            if(DirectMode&&!CodexRtc.Available){
                SetStatus("Codex と音声エンジンが必要です。voice フォルダーの install-rtc.ps1 を確認してください。",true);return false;
            }
            if(WithKey&&String.IsNullOrWhiteSpace(key.Password)){
                SetStatus("選択したサービスの API キーを入力してください。",true);key.Focus();return false;
            }
            if(UseCodex&&!CodexChat.Available){SetStatus("Codex を検出できません。API またはデモを選んでください。",true);return false;}
            return true;
        }
        void ToggleConversation()
        {
            if(handsFree){Pause();return;}
            if(pending!=null||listening)return;
            CancelSuggestion();StopAudio();
            if(attachment!=null||entry.Text.Length>0){
                SetStatus("入力中の文と添付を送信するか、外してから始めてください。");return;
            }
            CallOptions();
        }
        void StartConversation()
        {
            StopLink();
            ++session;voiceTurns=0;handsFree=true;
            PrepareSpeech();
            HearTurn();
        }
        void PrepareSpeech()
        {
            var local=voice as Voice;
            if(local!=null)local.PrepareCotton();
        }
        void SpeakReply(string text,Action started,Action finished,Action<string> error)
        {
            var local=voice as Voice;
            if(local!=null){
                local.Speak(text,started,finished,error);
                return;
            }
            started();
            voice.Speak(text,finished,error);
        }
        void HearTurn()
        {
            if(!handsFree||closing)return;
            listening=true;playing=false;Controls();move("listen");
            SetStatus("聞いています　"+(voiceTurns+1)+" / "+MaxTurns+"　·　「ストップ」または Esc で終了");
            int id=session;
            voice.ListenAuto(delegate(string input){
                if(session!=id||!handsFree||closing||!listening)return;
                listening=false;
                string s=(input??"").Trim();
                if(Regex.IsMatch(s,"^("+Look.Called+@"[、, ]*)?(ストップ|停止|会話(を)?終了|終わり|おしまい|ここまで|おやすみ(なさい)?)[。！!、\s]*$")){
                    Pause();SetStatus("音声会話を終了しました。");if(s.Contains("おやすみ"))move("sleep");return;
                }
                if(s.Length==0||s.Length>entry.MaxLength){VoiceError("聞き取った文の長さを確認してください。");return;}
                entry.Text=s;voiceTurns++;Submit();
            },ErrorFor(id));
        }
        async void AfterSpeech(string action,int id)
        {
            if(closing||session!=id||!playing)return;
            playing=false;move(action??"idle");
            if(!handsFree||voiceTurns>=MaxTurns||action=="sleep"){
                bool finished=handsFree;
                if(finished)StopWatching();
                handsFree=false;Controls();SetStatus(finished?"音声会話を終了しました。":null);
                if(finished&&action!="sleep")CallEnded(Body.TimesUp);
                return;
            }
            SetStatus("次のひとことを待っています…");
            await Task.Delay(480);
            if(!closing&&session==id&&handsFree)HearTurn();
        }
        void SendOrStop(){if(handsFree||pending!=null)Pause();else if(LiveMode)ToggleConversation();else Submit();}
        string TakeExpression(ref string text)
        {
            var match=Regex.Match(text,@"^\s*\[(happy|think|nod|reoProud|reoHero|reoCross|reoRoar)\]\s*",RegexOptions.IgnoreCase);
            if(!match.Success)return null;
            string value=match.Groups[1].Value.ToLowerInvariant();
            if(value.StartsWith("reo",StringComparison.Ordinal)){
                if(Body!=Look.Reo)return null;
                value=Array.Find(Familiar.ReoActs,key=>String.Equals(key,value,StringComparison.OrdinalIgnoreCase));
            }
            text=text.Substring(match.Length).Trim();
            return value=="think"?"thinkpose":value;
        }
        async void Submit()
        {
            if(pending!=null||listening||closing||LiveMode||inCall)return;
            string msg=entry.Text.Trim();
            if(watch!=null&&msg.Length==0)msg="今の場面、どこをどう変えたらよさそう？";
            if(msg.Length==0&&attachment==null){FocusEntry();return;}
            if(msg.Length==0)msg="この資料で気になったところを教えて。";
            if(Brain.LooksLikeApiKey(msg)){VoiceError("本文に API キーらしき文字列があります。送信を止めました。");return;}
            if(!Ready()){if(handsFree)StopAudio();return;}
            CancelSuggestion();
            if(!handsFree)StopAudio();
            var op=new CancellationTokenSource();pending=op;
            Controls();SetStatus(Body.Who+(CanSearch(attachment)?"が考えています…　Web 検索を許可中　·　Esc で中止":"が考えています…　·　Esc で中止"));move("think");
            try{
                // Start eating when offered, even if the answer takes longer.
                // Its own clock lets us release the thinking/speaking state normally.
                string request=Gesture(msg,Body);
                if(request=="snack")move(request);
                if(!handsFree&&aloud)PrepareSpeech();
                var a=attachment;
                var hist=Body.Recall(History);string result;
                if(DemoMode){await Task.Delay(260,op.Token);result=Demo.Reply(Mode,hist,msg,a==null?null:a.Name,a==null?null:a.Data,Body);}
                else if(watch!=null)result=await ConsultGame(msg,hist,op.Token);
                else result=await AttachedReply(Role+ExpressionHint+(handsFree?SpokenHint:""),hist,msg,a,op.Token);
                if(pending!=op||closing)return;
                string feeling=TakeExpression(ref result);
                if(String.IsNullOrWhiteSpace(result))throw new InvalidOperationException("返事を受け取れませんでした。もう一度お試しください。");
                History.Add(msg+(watch!=null?"\n［ゲーム画面］":a==null?"":"\n添付　"+a.Name));History.Add(Body.Sign(result));
                if(History.Count>TalkLog.Lines)History.RemoveRange(0,2);
                SaveTalk();RemoveAttachment();entry.Clear();RenderHistory();SetStatus();
                if(!OnScreen&&!handsFree)News="返事が届きました";
                ListenForOrder(hist.Length>0?hist[hist.Length-1]:"",msg);
                var action=request=="snack"?"idle":request??feeling;
                if(action==null&&DemoMode&&a==null&&Regex.IsMatch(msg,@"^(?:ほっぺ|マシュマロ|もちもち|しっぽ|肉球)[！!。？?]*$"))action="happy";
                if(handsFree||aloud)ReadReply(result,action);
                else move(action??"chat");
            }catch(GameWindow.BlankFrameException){
                if(pending!=op||closing)return;
                if(handsFree){entry.Clear();HearTurn();}
                else move("idle");
                SetStatus("画面が暗転中か単色のため送信しませんでした。映像が戻ったらもう一度お願いします。",true);
            }catch(OperationCanceledException){}
            catch(Exception ex){
                if(pending==op&&!closing)VoiceError(ex is InvalidOperationException?ex.Message:"送信できませんでした。");
            }finally{
                if(pending==op){pending=null;Controls();if(!handsFree)FocusEntry();}op.Dispose();
            }
        }
        void ReadReply(string result,string action)
        {
            StopLink();
            playing=true;int id=session;Controls();
            SetStatus("読み上げを準備中…　·　Esc で停止");
            SpeakReply(result,delegate{
                if(closing||id!=session||!playing)return;
                move("speak");SetStatus("読み上げ中　·　Esc で停止");
            },delegate{AfterSpeech(action,id);},ErrorFor(id,true));
        }
    }
}
