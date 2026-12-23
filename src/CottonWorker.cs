using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace NagiDesk
{
    internal static class CottonSettings
    {
        internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NagiDesk","TamaVoiceDesign");
        internal static readonly string Python=Path.Combine(Root,@"venv\Scripts\python.exe");
        internal static readonly string Script=Path.Combine(Root,"cotton.py");
        const string Setting="cotton-output-v1";
        internal static bool Available {get{
            return File.Exists(Python)&&File.Exists(Script)&&File.Exists(Path.Combine(Root,"K.wav"))
                &&File.Exists(Path.Combine(Root,@"Base-0.6B\model.safetensors"))
                &&File.Exists(Path.Combine(Root,@"fast\faster_qwen3_tts\model.py"));
        }}
        internal static bool Enabled {get{
            try{
                string value=Notebook.LoadPrivate(Setting);
                return Available && value=="K";
            }catch{return false;}
        }}
        internal static void SetEnabled(bool enabled){
            if(enabled&&!Available)throw new InvalidOperationException("わたあめ音声の準備が必要です。");
            Notebook.SavePrivate(Setting,enabled?"K":"windows");
        }
    }

    // UI-thread client. Each utterance has a unique id, including after stop/restart.
    // Only the spoken phrase is passed down a private pipe. No network or device IO here.
    internal sealed class CottonWorker : ICottonWorker
    {
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer timer=new DispatcherTimer();
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=100000};
        readonly bool reo;
        Process child;
        StreamWriter input;
        Action<byte[]> deliver;
        Action end;
        Action<string> error;
        Action directReady;
        Action<string> directFailure;
        string pending;
        int turn;
        bool ready,disposed,direct;
        string startupError;
        const string Failed="音声合成を開始できません。「声の設定」で Windows 音声に切り替えられます。";
        const string Busy="GPU が使用中か、空きメモリが不足しています。少し待つか「声の設定」で Windows 音声を選んでください。";

        internal CottonWorker(bool reo=false){
            this.reo=reo;
            timer.Tick+=delegate{
                if(error==null&&ready)CloseProcess();
                else Fail("音声合成の準備がタイムアウトしました。");
            };
        }
        void Timeout(int seconds){timer.Stop();timer.Interval=TimeSpan.FromSeconds(seconds);timer.Start();}
        void WaitForSpeech(){
            // A direct call owns this process until the call ends. No GPU work or
            // synthetic keepalive requests are needed while waiting for speech.
            if(direct)timer.Stop();
            else Timeout(45);
        }
        internal void PrepareDirect(Action ready,Action<string> failure){
            ui.VerifyAccess();
            if(disposed)throw new ObjectDisposedException("CottonWorker");
            if(ready==null||failure==null)throw new ArgumentNullException();
            if(direct||child!=null||error!=null)throw new InvalidOperationException("通話専用の音声エンジンを用意してください。");
            direct=true;directReady=ready;directFailure=failure;
            Prepare();
        }
        public void Prepare(){
            ui.VerifyAccess();
            if(disposed||child!=null)return;
            startupError=null;
            try{
                if(!CottonSettings.Available)throw new InvalidOperationException();
                byte[] program=reo?ReoSpeech.WorkerSource():null;
                string launch=reo?"-c \"import sys;__file__='cotton.py';exec(compile(sys.stdin.buffer.read("+
                    program.Length+"),__file__,'exec'))\" --reo":"\""+CottonSettings.Script+"\"";
                var start=new ProcessStartInfo(CottonSettings.Python,"-I -B -u "+launch+(direct?" --direct":"")){
                    WorkingDirectory=CottonSettings.Root,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
                };
                foreach(string k in new[]{"OPENAI_API_KEY","ANTHROPIC_API_KEY","CODEX_API_KEY","HF_TOKEN"})start.EnvironmentVariables.Remove(k);
                var proc=new Process{StartInfo=start};
                child=proc;
                proc.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){
                    string row=e.Data;
                    if(!ui.HasShutdownStarted)ui.BeginInvoke(new Action(delegate{if(child==proc)Read(row);}));
                };
                proc.Start();
                input=new StreamWriter(proc.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true};
                proc.BeginErrorReadLine();proc.BeginOutputReadLine();Timeout(65);
                if(reo){
                    // Only the fixed-size embedded program and its prerecorded
                    // synthetic reference go in before "ready". No user text.
                    var pipe=input.BaseStream;
                    Task.Run(delegate{
                        try{
                            var clip=ReoSpeech.Design.ReadSample();
                            var payload=new JavaScriptSerializer().Serialize(new{
                                pcm=Convert.ToBase64String(clip),text=ReoSpeech.Line});
                            var bytes=Encoding.UTF8.GetBytes(payload+"\n");
                            pipe.Write(program,0,program.Length);
                            pipe.Write(bytes,0,bytes.Length);pipe.Flush();
                        }catch{
                            if(!ui.HasShutdownStarted)ui.BeginInvoke(new Action(delegate{if(child==proc)Fail(Failed);}));
                        }
                    });
                }
            }catch{Fail(Failed);}
        }
        public void Speak(string text,Action<byte[]> chunk,Action done,Action<string> fail){
            ui.VerifyAccess();
            if(disposed)throw new ObjectDisposedException("CottonWorker");
            Cancel();
            ++turn;
            deliver=chunk;end=done;error=fail;pending=text;
            if(startupError!=null){string reason=startupError;startupError=null;Fail(reason);return;}
            if(child==null)Prepare();
            else if(ready)Send();
        }
        void Send(){
            if(pending==null)return;
            string text=pending;pending=null;
            if(text.Length>12000){Fail("文章が長すぎます。短く区切って読み上げてください。");return;}
            Timeout(30);
            try{input.WriteLine(json.Serialize(new{cmd="say",id=turn,text=text}));}
            catch{Fail(Failed);}
        }

        sealed class Packet {
            public string type {get;set;}
            public int id {get;set;}
            public string pcm {get;set;}
        }
        void Read(string row){
            if(row==null){Fail(Failed);return;}
            if(!row.StartsWith("{",StringComparison.Ordinal))return;
            Packet p;
            try{p=json.Deserialize<Packet>(row);}catch{Fail(Failed);return;}
            if(p==null)return;
            if(p.type=="busy"){Fail(Busy);return;}
            if(p.type=="fault"){Fail(Failed);return;}
            if(p.type=="ready"){
                ready=true;WaitForSpeech();Send();
                // Read runs on a later dispatcher turn, after PrepareDirect returns.
                var callback=directReady;directReady=null;
                if(callback!=null)callback();
                return;
            }
            if(error==null||p.id!=turn)return;
            if(p.type=="pcm"){
                byte[] data;
                try{data=Convert.FromBase64String(p.pcm);}
                catch{Fail(Failed);return;}
                if(data.Length<2||data.Length>64000||(data.Length&1)!=0){Fail(Failed);return;}
                Timeout(30);
                deliver(data);
            }else if(p.type=="end"){
                var callback=end;
                Clear();
                WaitForSpeech();
                callback();
            }else if(p.type=="error"){
                Fail("音声を合成できませんでした。短い文で試してください。");
            }
        }
        void Fail(string message){
            var callback=error;
            var notify=directFailure;
            if(direct){
                if(message==Failed)message=ready?"音声エンジンが停止しました。":"音声エンジンを開始できません。";
                else if(message==Busy)message="GPU が使用中か、空きメモリが不足しています。少し待ってから通話を開始してください。";
            }
            directReady=null;
            Clear();CloseProcess();
            if(callback!=null)callback(message);
            else if(notify!=null){
                directFailure=null;
                // Launch itself may fail synchronously. Never reenter the call's
                // startup path, and suppress late errors after explicit disposal.
                if(!ui.HasShutdownStarted)ui.BeginInvoke(new Action(delegate{if(!disposed)notify(message);}));
            }
            else startupError=message;
        }
        void Clear(){pending=null;deliver=null;end=null;error=null;}
        public void Cancel(){
            ui.VerifyAccess();
            if(error==null)return;
            int previous=turn++;
            Clear();
            if(child==null||!ready)return;
            try{input.WriteLine(json.Serialize(new{cmd="stop",id=previous}));WaitForSpeech();}
            catch{if(direct)Fail(Failed);else CloseProcess();}
        }
        void CloseProcess(){
            timer.Stop();
            var old=child;var writer=input;
            ready=false;child=null;input=null;
            if(old==null)return;
            // Never wait for Python or a CUDA kernel on the UI thread.
            Task.Run(delegate{
                try{if(writer!=null)writer.Close();}catch{}
                try{if(!old.WaitForExit(2000))old.Kill();}catch{}
                try{old.Dispose();}catch{}
            });
        }
        public void Dispose(){
            ui.VerifyAccess();disposed=true;directReady=null;directFailure=null;Clear();CloseProcess();
        }
    }
}
