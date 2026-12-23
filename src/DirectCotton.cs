using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace NagiDesk
{
    // Direct WebRTC and ordinary read-aloud are intentionally independent.
    internal static class DirectCotton
    {
        const string Key="direct-cotton-v1";
        internal static bool Enabled {get{
            try{return CottonSettings.Available&&Notebook.LoadPrivate(Key)=="K";}
            catch{return false;}
        }}
        internal static void SetEnabled(bool on){
            if(on&&!CottonSettings.Available)throw new InvalidOperationException("わたあめの音声エンジンが必要です。");
            Notebook.SavePrivate(Key,on?"K":"native");
        }
    }

    // Implementation lives on the dispatcher. A stream of accepted assistant
    // deltas becomes a bounded serial queue of phrases. Never feed cumulative
    // display captions (or microphone transcripts) to the synthesizer.
    internal sealed class DirectSpeech : IDisposable
    {
        readonly ICottonWorker worker;
        readonly Func<Action,Action,Action<string>,ICottonPlayer> make;
        readonly Action<string> fail;
        readonly StringBuilder tail=new StringBuilder();
        readonly Queue<string> phrases=new Queue<string>();
        static readonly Regex Words=new Regex(@"[\p{L}\p{N}]");
        internal static bool HasWords(string text){return !String.IsNullOrEmpty(text)&&Words.IsMatch(text);}
        static readonly Regex Ack=new Regex(@"^(うん|うんうん|へえ|ほう|はい|ええ|なるほど|そうそう|ああ|ふん)[。!！?？、,\s]*$");
        static readonly Regex MaybeAck=new Regex(@"^(う|うんう|へ|ほ|は|え|な|なる|なるほ|そ|そう|そうそ|あ|ふ)$");
        // If a caption stalls after a particle or just before a likely question
        // mark, give it one extra beat. Never infer a question from the words.
        static readonly Regex PendingEnding=new Regex(
            @"(?:(?<!こんにち)(?<!こんばん)は|[がをのにでとやもへ、，,]|けど|たら|から|ので|って|ながら|どう思う|どうする|大丈夫|どっち|かな|だっけ|みない|しようか|いいの)\s*$");
        ICottonPlayer player;
        long lastText,lastInput=-10000,pauseUntil,ignoreUntil;
        int generation,job,sink,earlyCut;
        bool paused,making,ending,closed;
        string ack="";
        internal DirectSpeech(ICottonWorker worker,Func<Action,Action,Action<string>,ICottonPlayer> make,Action<string> fail){
            this.worker=worker;this.make=make;this.fail=fail;
        }
        internal double Mouth{get{return paused||player==null?0:Math.Max(0,player.Mouth);}}
        internal bool Active{get{return !closed&&(making||player!=null||phrases.Count>0||tail.Length!=0);}}
        internal void PauseForVoice(long now){
            if(!Active||paused)return;
            paused=true;pauseUntil=now+850;
            if(player!=null)player.Pause();
        }
        void Resume(){
            if(!paused)return;
            paused=false;
            if(player!=null)player.Resume();
            Pump();
        }
        internal void Push(bool mine,string delta,long now){
            if(closed||String.IsNullOrEmpty(delta))return;
            if(mine){
                // A late stop, comma or whitespace token from the previous input
                // is not another speaker onset, even when ack still contains words.
                if(!HasWords(delta))return;
                if(now-lastInput>600)ack="";
                lastInput=now;
                ack=(ack+delta).Trim();
                if(ack.Length>24)ack="続き";
                if(!Active)return;
                if(Ack.IsMatch(ack)||MaybeAck.IsMatch(ack)){
                    PauseForVoice(now);pauseUntil=now+365;
                }else{
                    Interrupt();
                    ignoreUntil=now+220;
                }
                return;
            }
            if(now<ignoreUntil)return;
            lastText=now;
            tail.Append(delta);
            if(tail.Length>2000||phrases.Count>12){Error("返事が長すぎるため、わたあめの通話を終了しました。");return;}
            // Give K the whole available sentence. A comma at the live edge
            // may start playback early, but never cut a short sentence in
            // half when the ending is already here or the player is busy.
            int cut=0,depth=0,comma=-1;
            for(int i=0;i<tail.Length;i++){
                char c=tail[i];
                if("「『（".IndexOf(c)>=0)depth++;
                if("」』）".IndexOf(c)>=0&&depth>0)depth--;
                if(depth>0&&c!='\n')continue;
                if("。！？!?\n".IndexOf(c)>=0){
                    while(i+1<tail.Length&&"。！？!?」』）".IndexOf(tail[i+1])>=0)i++;
                    Queue(tail.ToString(cut,i+1-cut));if(closed)return;
                    cut=i+1;comma=-1;depth=0;
                }else if(i-cut>=5&&"、，,；".IndexOf(c)>=0){
                    if((c==','||c=='，')&&Char.IsDigit(tail[i-1]))continue;
                    comma=i;
                }
            }
            // Coalesce small adjacent deltas until the existing 120 ms tick.
            // The next token cannot extend this deadline.
            earlyCut=0;
            if(comma>=cut&&(comma-cut>=24||(player==null&&phrases.Count==0&&tail.Length-cut>=18))){
                Queue(tail.ToString(cut,comma+1-cut));if(closed)return;
                cut=comma+1;
            }else if(comma>=cut&&player==null&&phrases.Count==0){
                earlyCut=comma+1-cut;
            }
            if(cut>0)tail.Remove(0,cut);
            Pump();
        }
        internal void FinishText(){
            if(closed||tail.Length==0)return;
            var text=tail.ToString();tail.Clear();earlyCut=0;Queue(text);Pump();
        }
        internal void Tick(long now){
            if(closed)return;
            if(paused&&now>=pauseUntil)Resume();
            if(tail.Length>0&&now-lastText>=360&&
               (now-lastText>=480||!PendingEnding.IsMatch(tail.ToString()))){
                FinishText();
            }else if(earlyCut>0&&!paused&&player==null){
                var prefix=tail.ToString(0,earlyCut);tail.Remove(0,earlyCut);earlyCut=0;
                Queue(prefix);Pump();
            }
        }
        void Queue(string text){
            string clean=text.Trim();
            if(!Words.IsMatch(clean)||closed)return;
            if(Brain.LooksLikeApiKey(clean)){Error("認証情報らしき文字列があるため、読み上げを中止しました。");return;}
            if(phrases.Count>=12){Error("返事が長すぎるため、わたあめの通話を終了しました。");return;}
            phrases.Enqueue(clean);
        }
        void Pump(){
            if(closed||paused||making||ending)return;
            if(phrases.Count==0){
                if(player!=null){ending=true;player.End();}
                return;
            }
            int epoch=generation;
            try{
                if(player==null){
                    int device=++sink;
                    player=make(delegate{},delegate{
                        if(closed||generation!=epoch||device!=sink)return;
                        ++sink;
                        var old=player;player=null;ending=false;
                        if(old!=null)old.Dispose();
                        Pump();
                    },message=>{if(epoch==generation&&device==sink)Error(message);});
                }
                string phrase=phrases.Dequeue();
                int ticket=++job;
                making=true;
                worker.Speak(phrase,bytes=>{
                    if(closed||epoch!=generation||ticket!=job||!making)return;
                    player.Push(bytes);
                },delegate{
                    if(closed||epoch!=generation||ticket!=job||!making)return;
                    making=false;Pump();
                },message=>{if(!closed&&epoch==generation&&ticket==job&&making)Error(message);});
            }catch{Error("わたあめの音声を再生できません。音声設定を確認してください。");}
        }
        void Interrupt(){
            ++generation;++job;
            bool cancel=making;making=ending=paused=false;
            phrases.Clear();tail.Clear();earlyCut=0;
            var old=player;player=null;
            if(cancel)worker.Cancel();
            if(old!=null)old.Dispose();
        }
        void Error(string message){
            if(closed)return;
            Dispose();fail(message);
        }
        public void Dispose(){
            if(closed)return;
            closed=true;Interrupt();worker.Dispose();
        }
    }
}
