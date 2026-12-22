using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace NagiDesk
{
    // The only channel to the local recognizer is a pair of private pipes.
    // One worker stays warm briefly between dictations, with its microphone closed.
    internal sealed class LocalMic : IDisposable
    {
        static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NagiDesk","VoiceEngine");
        static readonly string Python=Path.Combine(Root,@"venv\Scripts\python.exe");
        static readonly string Worker=Path.Combine(Root,"worker.py");
        public static bool Available{get{return File.Exists(Python)&&File.Exists(Worker);}}
        readonly Dispatcher ui;
        readonly DispatcherTimer watchdog=new DispatcherTimer();
        readonly JavaScriptSerializer codec=new JavaScriptSerializer();
        Process child;
        StreamWriter commands;
        int turn;
        bool ready;
        public Action<double> Level;
        public string Device {get;private set;}
        public string Microphone {get;private set;}
        Action<string,string> update;
        public LocalMic(Dispatcher dispatcher){
            ui=dispatcher;
            watchdog.Tick+=delegate{
                if(update==null)Dispose();
                else Fail("音声認識が応答しません。もう一度開始してください。");
            };
        }
        void Timeout(int seconds){
            watchdog.Stop();watchdog.Interval=TimeSpan.FromSeconds(seconds);watchdog.Start();
        }
        void Fail(string reason){
            var old=update;Dispose();
            if(old!=null)old("error",reason);
        }
        void Write(object message){
            try{commands.WriteLine(codec.Serialize(message));}
            catch{Fail("日本語認識エンジンとの接続が切れました。");}
        }
        public void Start(Action<string,string> events){
            ui.VerifyAccess();
            if(update!=null)Stop();
            turn++;update=events;Timeout(90);
            if(ready&&child!=null){Activate();return;}
            if(child!=null)return;
            try{
                var start=new ProcessStartInfo(Python,"-I -u \""+Worker+"\""){
                    WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
                };
                foreach(string k in new[]{"OPENAI_API_KEY","ANTHROPIC_API_KEY","CODEX_API_KEY"})start.EnvironmentVariables.Remove(k);
                var proc=new Process{StartInfo=start};
                child=proc;
                proc.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e){
                    string row=e.Data;
                    if(!ui.HasShutdownStarted)ui.BeginInvoke(new Action(delegate{if(child==proc)Read(row);}));
                };
                proc.Start();commands=new StreamWriter(proc.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true};
                proc.BeginErrorReadLine();proc.BeginOutputReadLine();
            }catch{Fail("日本語認識を起動できません。voice フォルダーの install.ps1 を確認してください。");}
        }
        void Activate(){Timeout(15);Write(new {cmd="start",id=turn});}
        void Read(string row){
            if(row==null){Fail("認識エンジンが終了しました。空きメモリと音声設定を確認してください。");return;}
            Dictionary<string,object> evt;
            try{evt=codec.Deserialize<Dictionary<string,object>>(row);}catch{return;}
            object val;
            if(evt==null||!evt.TryGetValue("type",out val))return;
            string kind=val as string;
            if(kind=="ready"){Device=evt.TryGetValue("device",out val)?Convert.ToString(val):"Kotoba-Whisper";ready=true;if(update!=null)Activate();return;}
            if(evt.TryGetValue("id",out val)&&Convert.ToString(val)!=turn.ToString())return;
            if(kind=="error"){Fail(evt.TryGetValue("message",out val)?Convert.ToString(val):"音声入力に失敗しました。");return;}
            if(update==null)return;
            if(kind=="listening"){
                Microphone=evt.TryGetValue("microphone",out val)?Convert.ToString(val):"";
                watchdog.Stop();
            }
            if(kind=="level"){
                if(Level!=null&&evt.TryGetValue("value",out val)){
                    double x=Convert.ToDouble(val);
                    if(x>=0&&x<=1)Level(x);
                }
                return;
            }
            update(kind,evt.TryGetValue("text",out val)?Convert.ToString(val):"");
        }
        public void Playback(bool active,bool block=false){if(update!=null&&ready)Write(new{cmd="playback",active=active,block=block,id=turn});}
        public void Stop(){
            ui.VerifyAccess();
            if(update==null)return;
            int previous=turn++;update=null;
            if(ready)Write(new{cmd="stop",id=previous});
            if(child!=null)Timeout(60);
        }
        public void Dispose(){
            watchdog.Stop();turn++;ready=false;update=null;
            Process old=child;child=null;
            if(old==null)return;
            try{commands.WriteLine("{\"cmd\":\"quit\"}");commands.Close();}catch{}
            commands=null;
            Task.Run(delegate{
                try{if(!old.WaitForExit(1400))old.Kill();}catch{}
                try{old.Dispose();}catch{}
            });
        }
    }
}
