using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;

namespace NagiDesk
{
    internal static class DuplexTests
    {
        internal sealed class Speaker : IVoice
        {
            internal int Calls;
            internal Action Done;
            internal Action<string> Error;
            public double Mouth { get{return 0;} }
            public void Listen(Action<string> heard,Action<string> error){throw new Exception("Unexpected recognition");}
            public void ListenAuto(Action<string> heard,Action<string> error){throw new Exception("Unexpected recognition");}
            public void Speak(string text,Action done,Action<string> error)
            {
                if(Done!=null||String.IsNullOrWhiteSpace(text))throw new Exception("Invalid speech queue");
                Calls++;Done=done;Error=error;
            }
            public void Stop(){Done=null;Error=null;}
            public void Dispose(){Stop();}
            internal void FinishPhrase()
            {
                Action done=Done;
                Stop();done();
            }
        }

        [STAThread]
        static int Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Dispatcher.BeginInvoke(new Action(async delegate{
                int code=1;
                Chat chat=null;
                try{
                    var audio=new Speaker();
                    string mood=null;
                    chat=new Chat(m=>mood=m,audio,"test-duplex-"+Guid.NewGuid().ToString("N"));
                    await chat.TestDuplex(audio,()=>mood);
                    Console.WriteLine("PASS: offline duplex, speech interruption, stop/resume, pending cancellation, stale audio");
                    code=0;
                }catch(Exception e){Console.Error.WriteLine(e);}
                finally{
                    if(chat!=null)chat.Finish();
                    app.Shutdown(code);
                }
            }));
            return app.Run();
        }
    }

    internal sealed partial class Chat
    {
        static void DuplexCheck(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("Duplex test failed: "+label);
        }
        static async Task WaitDuplex(Func<bool> condition)
        {
            var watch=Stopwatch.StartNew();
            while(!condition()){
                if(watch.ElapsedMilliseconds>3500)throw new TimeoutException("No offline speech");
                await Task.Delay(15);
            }
        }
        void StartFakeCall()
        {
            // Bypass BeginDuplex entirely so no microphone, worker or WebSocket is started.
            DuplexCheck(DemoMode&&!IsVisible&&localMic==null&&realtime==null,"isolated demo");
            ++session;inCall=handsFree=listening=true;
            entry.IsUndoEnabled=false;Controls();LocalEvent("listening","");
        }
        internal async Task TestDuplex(DuplexTests.Speaker audio,Func<string> mood)
        {
            provider.SelectedIndex=0;
            StartFakeCall();
            DuplexCheck(entry.IsReadOnly&&!provider.IsEnabled&&mood()=="listen","live controls");
            LocalEvent("speech","");
            LocalEvent("partial","一回");
            DuplexCheck(entry.Text.Contains("一回")&&History.Count==0&&current==null,"partial is caption only");
            LocalEvent("text","一回転");
            await WaitDuplex(()=>audio.Done!=null);
            DuplexCheck(playing&&mood()=="speak","speech began");
            var late=audio.Done;var fail=audio.Error;
            int spoken=audio.Calls;
            LocalEvent("speech","");
            LocalEvent("text","たま、ちょっと待って。");
            DuplexCheck(inCall&&listening&&!playing&&current==null&&audio.Done==null,"hold halts output");
            LocalEvent("text","こんにちは");
            LocalEvent("text","待って");
            await Task.Delay(300);
            DuplexCheck(inCall&&current==null&&audio.Calls==spoken,"cancel before first audio");

            LocalEvent("text","嬉しい顔");
            await WaitDuplex(()=>audio.Done!=null);
            var active=audio.Done;
            late();fail("stale error");
            DuplexCheck(inCall&&playing&&audio.Done==active,"old events cannot disturb newer speech");
            for(int i=0;i<12&&audio.Done!=null;i++)audio.FinishPhrase();
            DuplexCheck(inCall&&listening&&!playing&&current==null&&entry.Text==""&&History.Count%2==0,
                "returns to listening and stores completed reply");
            int count=History.Count;
            LocalEvent("text","タマ、ストップ。");
            DuplexCheck(!inCall&&!listening&&!handsFree&&History.Count==count&&provider.IsEnabled&&
                !entry.IsReadOnly&&entry.IsUndoEnabled,"stop phrase stays local");

            StartFakeCall();
            LocalEvent("text","もう一度");
            DuplexCheck(current!=null,"second call started");
            spoken=audio.Calls;
            SendOrStop();
            await Task.Delay(300);
            DuplexCheck(!inCall&&current==null&&audio.Calls==spoken,"end while waiting prevents delayed speech");
            DuplexCheck(History.Count%2==0,"hangup preserves paired history for typed chat");
            StartFakeCall();
            LocalEvent("text","こんにちは");
            LocalEvent("speech","");
            await Task.Delay(300);
            DuplexCheck(current!=null&&audio.Calls==spoken,"speech onset holds the pending response");
            LocalEvent("empty","");
            await WaitDuplex(()=>audio.Done!=null);
            LocalEvent("speech","");
            count=History.Count;
            LocalEvent("text","うん。");
            DuplexCheck(History.Count==count&&current==null,"backchannel during speech does not start a new reply");
            LocalEvent("text","もう一度");
            await WaitDuplex(()=>audio.Done!=null);
            var finished=audio.Done;
            Pause();finished();
            DuplexCheck(!inCall&&!playing&&audio.Done==null&&current==null&&localMic==null,
                "late completion after hangup stays inert");
            StartFakeCall();
            count=History.Count;
            LocalEvent("text","sk-" + "proj-EXAMPLE0123456789");
            DuplexCheck(!inCall&&current==null&&History.Count==count,"API-key guard");
            DuplexCheck(playing&&audio.Done!=null,"a call that ended by itself is announced");
            audio.FinishPhrase();
            DuplexCheck(!playing&&mood()=="idle","after the notice");
            StartFakeCall();
            LiveEvent("end","通話開始から30分が経ったので終了しました。");
            DuplexCheck(!inCall&&playing&&status.Text.Contains("30分"),"time limit of a voice-only call");
            Pause();StartFakeCall();
            LiveEvent("end",LiveCaptions.Asked);
            DuplexCheck(!inCall&&!playing&&audio.Done==null,"no notice when the caller asked");
            StartFakeCall();
            LiveEvent("input","たま、おやつどうぞ");
            LiveEvent("output","おやつどうぞ");
            LiveEvent("assistant","おやつどうぞ");
            LiveEvent("user","おやつどうぞって言って");
            DuplexCheck(mood()=="listen","ignore previews, the assistant and quoted food");
            LiveEvent("user","たま、おやつどうぞ！");
            DuplexCheck(inCall&&mood()=="snack","only a confirmed user offer");
            Pause();StartFakeCall();
            LocalEvent("speech","");LocalEvent("text","クッキーどうぞ");
            DuplexCheck(inCall&&mood()=="snack"&&current!=null&&current.Action==null,"local feed once before speech");
            await WaitDuplex(()=>audio.Done!=null);
            for(int i=0;i<12&&audio.Done!=null;i++)audio.FinishPhrase();
            DuplexCheck(inCall&&mood()=="listen"&&current==null,"return to listening");
            Pause();
        }
    }
}
