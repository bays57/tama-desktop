using System;
using System.IO;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace NagiDesk
{
    // ChatGPT-authenticated Codex supplies signalling only. Media flows through
    // an isolated Opus/WebRTC peer which has no key or access to audio devices.
    internal sealed class CodexRtc : IDisposable
    {
        static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NagiDesk","CodexAudio");
        static readonly string Python=Path.Combine(Home,@"venv\Scripts\python.exe"), Script=Path.Combine(Home,"peer.py");
        public static bool Available{get{return CodexChat.Available&&File.Exists(Python)&&File.Exists(Script);}}
        readonly Dispatcher ui;
        readonly Action<string,string> update;
        readonly Func<Action<byte[]>,Action<string>,ILiveMedia> makeMedia;
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(120)};
        readonly Stopwatch time=new Stopwatch();
        readonly BlockingCollection<string> queue=new BlockingCollection<string>(24);
        readonly LiveCaptions captions;
        readonly Func<Action,Action,Action<string>,ICottonPlayer> makeVoice;
        DirectSpeech speech;
        string localVoice="わたあめ";
        bool transportReady,voiceReady;
        volatile bool cotton;
        string userSource,replySource;
        int hotFrames;
        double ambient=.03;
        long lastOnset=-1000;
        int remoteVoiceMs;
        long lastAudioReport=-1000;
        long firstRemote=-1,lastRemote=-1,lastSubtitle=-10000;
        Process peer;
        ILiveMedia media;
        NagiVoiceFx effect;
        CodexRtcAgent agent;
        volatile bool disposed;
        volatile float level;
        bool started,connected;
        string roleIn="",roleOut="",pose="";
        long lastSpeech=-1000,lastSecond=-1;
        public double InputLevel{get{return level;}}
        public double Mouth{get{if(speech!=null)return speech.Mouth;var audio=media;return audio==null?0:audio.Mouth;}}
        internal CodexRtc(Dispatcher ui,Action<string,string> update):this(ui,update,null){}
        internal CodexRtc(Dispatcher ui,Action<string,string> update,Func<Action<byte[]>,Action<string>,ILiveMedia> makeMedia,
            Func<Action,Action,Action<string>,ICottonPlayer> makeVoice=null){
            this.makeVoice=makeVoice??((start,done,fail)=>new CottonPlayer(start,done,fail));
            this.ui=ui;this.update=update;this.makeMedia=makeMedia;
            captions=new LiveCaptions(update);timer.Tick+=Tick;
        }
        void Dispatch(Action act){
            if(!disposed&&!ui.HasShutdownStarted)ui.BeginInvoke(new Action(delegate{if(!disposed)act();}));
        }
        public void Start(DirectSession instructions,VoiceStyle style=null,bool useCotton=false){
            ui.VerifyAccess();
            if(disposed||started)return;
            started=true;
            cotton=useCotton&&instructions!=null&&!instructions.IsSample;
            effect=cotton||style==null?null:style.MakeFx();
            if(!Available){Finish(true,"Codex と音声エンジンが必要です。voice フォルダーの install-rtc.ps1 を確認してください。");return;}
            if(instructions==null||!instructions.SafeToSend()){
                Finish(true,"会話の設定に API キーらしき文字列があります。");return;
            }
            time.Start();timer.Start();
            try{
                if(cotton){
                    bool reo=style==VoiceStyle.Reo;
                    if(reo)localVoice=ReoSpeech.Name;
                    var worker=new CottonWorker(reo);
                    speech=new DirectSpeech(worker,makeVoice,Fail);
                    update("state",localVoice+"と Codex を準備中…");
                    worker.PrepareDirect(delegate{voiceReady=true;TryConnect();},Fail);
                }
                var start=new ProcessStartInfo(Python,"-I -u \""+Script+"\""){
                    WorkingDirectory=Home,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.ASCII,StandardErrorEncoding=Encoding.UTF8
                };
                foreach(string k in new[]{"CODEX_API_KEY","OPENAI_API_KEY","ANTHROPIC_API_KEY","CODEX_THREAD_ID","CODEX_TURN_ID"})start.EnvironmentVariables.Remove(k);
                peer=Process.Start(start);peer.BeginErrorReadLine();
                var p=peer;
                Task.Run(()=>Write(p));
                Task.Run(()=>Read(p,instructions));
            }catch{Finish(true,"通話用の音声エンジンを開けませんでした。");}
        }
        void Write(Process p){
            try{
                using(var dest=new StreamWriter(p.StandardInput.BaseStream,Encoding.ASCII){AutoFlush=true,NewLine="\n"}){
                    foreach(string row in queue.GetConsumingEnumerable()){
                        if(disposed)break;
                        dest.WriteLine(row);
                    }
                    dest.WriteLine("Q");
                }
            }catch{Fail("音声の送信が止まりました。");}
        }
        void Read(Process p,DirectSession instructions){
            try{
                string row;
                while(!disposed&&(row=p.StandardOutput.ReadLine())!=null){
                    if(row.Length==0||row.Length>262144)throw new IOException();
                    char code=row[0];
                    byte[] data=Convert.FromBase64String(row.Substring(1));
                    if(code=='M'){
                        // With K enabled we drain the remote track without sending any of it
                        // to the output device, even while synthesis is starting or failing.
                        if(cotton){
                            if(data.Length==960&&PcmAudio.Energy(data,data.Length)>.04){
                                long stamp=time.ElapsedMilliseconds;
                                if(stamp-lastAudioReport>=90||stamp<lastAudioReport){
                                    lastAudioReport=stamp;
                                    Dispatch(delegate{ObserveRemoteAudio();});
                                }
                            }
                            continue;
                        }
                        var player=Volatile.Read(ref media);
                        if(player!=null&&data.Length==960)player.Play(effect==null?data:effect.Process(data));
                        continue;
                    }
                    string payload=Encoding.UTF8.GetString(data);
                    switch(code){
                        case 'O':Dispatch(delegate{
                            if(agent!=null)return;
                            update("state","Codex に接続中…");
                            agent=new CodexRtcAgent((kind,val)=>Dispatch(()=>AgentEvent(kind,val)));
                            try{agent.Start(payload,instructions);}
                            catch{Finish(true,"Codex との接続を開始できませんでした。");}
                        });break;
                        case 'C': Dispatch(Connected);break;
                        case 'P':Dispatch(()=>update("phase",payload));break;
                        case 'U':case 'V':Dispatch(()=>Caption("channel",code=='U',payload,false));break;
                        case 'E':Fail("通話の音声回線を開けません。通信環境を確認するか、Codex 音声連携を使ってください。");return;
                    }
                }
            }catch{}
            Fail("Codex の音声回線が切れました。");
        }
        void AgentEvent(string kind,string data){
            switch(kind){
                case "sdp":update("state","音声回線を準備中…");Enqueue("A",Encoding.UTF8.GetBytes(data));break;
                case "input":case "output":case "user":case "assistant":
                    Caption("agent",kind=="input"||kind=="user",data,kind=="user"||kind=="assistant");break;
                case "end":case "error":Finish(kind=="error",data);break;
            }
        }
        void Caption(string source,bool mine,string value,bool final){
            if(String.IsNullOrEmpty(value))return;
            // The agent and data channel may both carry the same incremental text.
            // A done event repeats the entire turn, sometimes after the other role began.
            if(mine){if(userSource==null)userSource=source;if(userSource!=source)return;}
            else{if(replySource==null)replySource=source;if(replySource!=source)return;}
            string pending=mine?roleIn:roleOut;
            string delta=value;
            if(final&&pending.Length!=0)
                delta=!mine&&value.StartsWith(pending,StringComparison.Ordinal)?value.Substring(pending.Length):"";
            string next=final?"":pending.Length<8192?pending+value:pending;
            if(mine)roleIn=next;else roleOut=next;
            long now=time.ElapsedMilliseconds;
            // Codex can deliver user punctuation after the assistant starts.
            // Don't split the response caption or stop the local voice for it.
            if(speech!=null&&mine&&!DirectSpeech.HasWords(delta)&&now-lastSubtitle<1200)return;
            if(delta.Length>0){
                if(!mine){lastSubtitle=now;firstRemote=-1;}
                captions.Push(mine,delta,now,now,now);
                if(speech!=null)speech.Push(mine,delta,now);
            }
            if(!mine&&final&&speech!=null)speech.FinishText();
        }
        void Enqueue(string type,byte[] data){
            if(disposed)return;
            try{if(!queue.TryAdd(type+Convert.ToBase64String(data)))Fail("通話の送信が追いつきません。");}
            catch(InvalidOperationException){}
        }
        void Capture(byte[] pcm){
            if(disposed)return;
            level=(float)PcmAudio.Energy(pcm,pcm.Length);
            if(cotton){
                // Cheap onset detector on the capture thread. A transcript confirms
                // real speech; unconfirmed peaks only pause K briefly.
                long now=time.ElapsedMilliseconds;
                if(level>Math.Max(.18,ambient*2.3)){
                    if(++hotFrames==3&&now-lastOnset>=700){
                        lastOnset=now;
                        Dispatch(delegate{if(speech!=null)speech.PauseForVoice(time.ElapsedMilliseconds);});
                    }
                }else{
                    hotFrames=0;ambient=.96*ambient+.04*level;
                }
            }
            Enqueue("M",pcm);
        }
        void ObserveRemoteAudio(){
            if(!connected)return;
            long now=time.ElapsedMilliseconds;
            if(now-lastRemote>700)remoteVoiceMs=0;
            lastRemote=now;remoteVoiceMs+=90;
            if(firstRemote<0&&now-lastSubtitle>1600)firstRemote=now;
        }
        void Connected(){
            transportReady=true;
            if(cotton&&!voiceReady)update("state","Codex 接続済み　·　"+localVoice+"を準備中…");
            TryConnect();
        }
        void TryConnect(){
            if(disposed||connected||!transportReady||(cotton&&!voiceReady))return;
            ILiveMedia output=null;
            try{
                output=makeMedia==null?new LiveMedia(Capture,Fail,cotton):makeMedia(Capture,Fail);
                output.Start();
                if(disposed){output.Dispose();return;}
                Volatile.Write(ref media,output);
                connected=true;time.Restart();
                update("connected",cotton?localVoice+"で接続しました。話しかけてください。":"Codex に接続しました。話しかけてください。");
            }catch{
                if(output!=null&&media!=output)try{output.Dispose();}catch{}
                Finish(true,"マイクまたはスピーカーを開けません。Windows の音声設定を確認してください。");
            }
        }
        void Tick(object sender,EventArgs e){
            if(disposed)return;
            long now=time.ElapsedMilliseconds;
            if(!connected){
                if(!transportReady&&now>30000)Finish(true,"Codex の音声接続がタイムアウトしました。");
                return;
            }
            if(speech!=null){
                speech.Tick(now);
                if(firstRemote>=0&&remoteVoiceMs>=270&&now-firstRemote>2700&&lastSubtitle<firstRemote){
                    Finish(true,"Codex の返事の字幕が届きません。再接続するか、直接通話の声を Codex に切り替えてください。");return;
                }
            }
            if(Mouth>.025)lastSpeech=now;
            string next=now-lastSpeech<220?"speak":"listen";
            if(next!=pose){pose=next;update("motion",next);}
            update("meter","");
            if(lastSecond!=now/1000){
                lastSecond=now/1000;
                update("state",String.Format(cotton?"Codex　·　"+localVoice+"　{0:00}:{1:00}　·　Esc で終了":"Codex で通話中　{0:00}:{1:00}　·　Esc で終了",lastSecond/60,lastSecond%60));
            }
            string reason=captions.Tick(now);
            if(reason!=null)Finish(false,reason);
        }
        void Fail(string error){Dispatch(()=>Finish(true,error));}
        void Finish(bool error,string message){
            if(disposed)return;
            captions.Flush();Dispose();
            update(error?"error":"end",message);
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;timer.Stop();time.Stop();
            if(speech!=null){speech.Dispose();speech=null;}
            var audio=Interlocked.Exchange(ref media,null);
            if(audio!=null)try{audio.Dispose();}catch{}
            queue.CompleteAdding();
            if(agent!=null)agent.Dispose();
            if(peer!=null){
                var p=peer;
                Task.Run(delegate{
                    try{if(!p.WaitForExit(1800))p.Kill();}catch{}
                    try{p.Dispose();}catch{}
                });
            }
        }
    }
}
