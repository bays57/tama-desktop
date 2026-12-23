using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;

namespace NagiDesk
{
    // Use real Voice and Chat state machines, no account, worker process, microphone or audio device.
    internal static class CottonVoiceTests
    {
        internal sealed class Worker : ICottonWorker
        {
            internal int Requests,Prepares,Cancels,Disposals;
            internal string Text;
            internal Action<byte[]> Chunk;
            internal Action Done;
            internal Action<string> Fail;
            public void Prepare(){Prepares++;}
            public void Speak(string text,Action<byte[]> chunk,Action done,Action<string> fail){
                Requests++;Text=text;Chunk=chunk;Done=done;Fail=fail;
            }
            public void Cancel(){Cancels++;}
            public void Dispose(){Disposals++;}
        }
        internal sealed class Player : ICottonPlayer
        {
            internal readonly Action Started,Drained;
            internal bool Paused,Queued,Ended,Closed,Active;
            internal Player(Action started,Action done){Started=started;Drained=done;}
            public double Mouth{get{return Active&&!Paused ? .65 : 0;}}
            public void Push(byte[] chunk){Queued=true;Start();}
            public void End(){Ended=true;if(!Queued)Drained();}
            public void Pause(){Paused=true;}
            public void Resume(){Paused=false;Start();}
            void Start(){if(!Paused&&Queued&&!Active){Active=true;Started();}}
            public void Dispose(){Closed=true;}
        }
        internal static void Check(bool valid,string label){
            if(!valid)throw new InvalidOperationException("Cotton voice: "+label);
        }
        internal static async Task Wait(Func<bool> ready){
            var timer=Stopwatch.StartNew();
            while(!ready()){
                if(timer.ElapsedMilliseconds>3500)throw new TimeoutException("Cotton voice state");
                await Task.Delay(10);
            }
        }
        [STAThread]
        static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Dispatcher.BeginInvoke(new Action(async delegate{
                int code=1;
                Chat chat=null;
                try{
                    var worker=new Worker();Player sink=null;string mood=null;
                    var voice=new Voice(app.Dispatcher,()=>true,()=>worker,
                        (started,done,fail)=>sink=new Player(started,done));
                    chat=new Chat(value=>mood=value,voice,"test-cotton-"+Guid.NewGuid().ToString("N"));
                    await chat.ExerciseCotton(worker,()=>sink,()=>mood);
                    voice.ReleaseCotton();
                    Check(worker.Disposals==1,"idle release");
                    Console.WriteLine("PASS: K read-aloud, prefill, backchannel, output drain, cancellation and errors");
                    code=0;
                }catch(Exception error){Console.Error.WriteLine(error);}
                finally{if(chat!=null)chat.Finish();app.Shutdown(code);}
            }));
            return app.Run();
        }
    }

    internal sealed partial class Chat
    {
        internal async Task ExerciseCotton(CottonVoiceTests.Worker worker,Func<CottonVoiceTests.Player> output,Func<string> mood)
        {
            Action<bool,string> check=CottonVoiceTests.Check;
            ProviderId=0;
            check(DemoMode&&!IsVisible&&localMic==null,"isolated demo");
            var chunk=new byte[960];
            aloud=true;entry.Text="こんにちは";Submit();
            await CottonVoiceTests.Wait(()=>worker.Requests==1);
            check(worker.Prepares==1&&playing&&worker.Text==History[1]&&mood()=="think","prefill during text reply");
            worker.Chunk(chunk);worker.Done();
            check(playing&&mood()=="speak"&&Mouth>.6&&output().Ended,"wait for audio drain");
            output().Drained();await CottonVoiceTests.Wait(()=>!playing);
            check(output().Closed&&worker.Cancels==0&&worker.Disposals==0,"reuse warm worker");

            // Enter a local voice turn directly. BeginDuplex would open a real microphone.
            ++session;inCall=handsFree=listening=true;
            History.Add("もう一度");
            current=new LocalAnswer{Completed=true,Answer="一文目。二文目。"};
            current.Queue.Enqueue("一文目。");current.Queue.Enqueue("二文目。");
            SpeakNext(current);
            var first=output();
            check(playing&&!current.Audible&&mood()=="think","pending voice");
            LocalEvent("speech","");worker.Chunk(chunk);worker.Done();
            check(heldSpeech&&first.Paused&&!first.Active&&mood()=="listen","hold during prefill");
            LocalEvent("text","うん。");
            check(!heldSpeech&&!first.Paused&&current.Audible&&mood()=="speak","backchannel releases audio");
            LocalEvent("speech","");check(first.Paused&&Mouth==0,"pause while audible");
            LocalEvent("empty","");
            check(!first.Paused&&Mouth>.6,"resume after false onset");
            first.Drained();await CottonVoiceTests.Wait(()=>output()!=first);
            check(worker.Text=="二文目。"&&first.Closed&&current.Heard.ToString()=="一文目。","advance once after drain");
            var old=output();var staleChunk=worker.Chunk;var staleDone=worker.Done;var staleError=worker.Fail;
            LocalEvent("speech","");LocalEvent("text","待って");
            check(old.Closed&&worker.Cancels==1&&current==null&&!playing&&inCall,"hold cancels synthesis");
            current=new LocalAnswer{Completed=true,Answer="次。"};current.Queue.Enqueue("次。");
            SpeakNext(current);
            staleChunk(chunk);staleDone();staleError("古い失敗");old.Started();old.Drained();
            await Task.Delay(25);
            check(inCall&&playing&&!output().Queued&&!output().Ended&&!current.Audible,"stale callbacks isolated");
            worker.Fail("合成エラー");
            await CottonVoiceTests.Wait(()=>!inCall);
            check(!playing&&output().Closed&&status.Text.Contains("合成エラー")&&localMic==null,"visible error without fallback");
            int requests=worker.Requests;
            string result="";
            voice.Speak("sk-" + "proj-EXAMPLE0123456789",()=>result="unexpected",e=>result=e);
            await CottonVoiceTests.Wait(()=>result!="");
            check(result.Contains("API")&&requests==worker.Requests,"never synthesize credentials");
            result="";
            voice.Speak("…",()=>result="ok",e=>result=e);
            worker.Done();
            await CottonVoiceTests.Wait(()=>result!="");
            check(result=="ok"&&output().Closed&&!output().Active,"empty phrase finishes silently");
        }
    }
}
