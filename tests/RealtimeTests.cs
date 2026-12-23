using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace NagiDesk
{
    // The wire and devices are both fakes. No network or hardware access.
    internal static class RealtimeTests
    {
        sealed class Link : ILiveLink
        {
            internal readonly ConcurrentQueue<string> Sent=new ConcurrentQueue<string>();
            readonly ConcurrentQueue<string> responses=new ConcurrentQueue<string>();
            readonly SemaphoreSlim signal=new SemaphoreSlim(0);
            internal volatile bool Connected,Closed;
            public Task Connect(string key,CancellationToken token)
            {
                Connected=true;return Task.FromResult(0);
            }
            public Task Send(string text,CancellationToken token)
            {
                Sent.Enqueue(text);
                if(text.Contains("\"session.close\""))Receive("{\"type\":\"session.closed\"}");
                return Task.FromResult(0);
            }
            internal void Receive(string message){responses.Enqueue(message);signal.Release();}
            public async Task<Dictionary<string,object>> Read(CancellationToken token)
            {
                await signal.WaitAsync(token);
                string e;responses.TryDequeue(out e);
                return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(e);
            }
            public void Dispose(){Closed=true;}
        }
        sealed class Media : ILiveMedia
        {
            internal Action<byte[]> Mic;
            internal volatile bool Started,Disposed;
            internal volatile byte[] Played;
            public void Start(){Started=true;}
            public void Play(byte[] data){Played=data;}
            public double Mouth{get{return Played==null?0:.56;}}
            public void Dispose(){Disposed=true;}
        }
        static void Check(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException(name);
        }
        static void Wait(Func<bool> done,string name)
        {
            var target=Dispatcher.CurrentDispatcher;
            var clock=Stopwatch.StartNew();
            while(!done()){
                var frame=new DispatcherFrame();
                target.BeginInvoke(DispatcherPriority.Background,new Action(()=>frame.Continue=false));
                Dispatcher.PushFrame(frame);
                if(clock.ElapsedMilliseconds>3500)throw new TimeoutException(name);
                Thread.Sleep(5);
            }
        }
        static void CheckProtocol()
        {
            string request=Realtime.Session("たま","日常",
                new[]{"OLD-QUESTION","OLD-ANSWER","u1","a1","u2","a2","u3","a3","u4","a4","u5","a5","u6","a6"},"日本語",true);
            Check(request.Contains("\"session.start\"")&&request.Contains("\"gpt-live-1.2\"")&&
                request.Contains("\"store\":false")&&request.Contains("\"type\":\"client\"")&&
                request.Contains("shida")&&request.Contains("24000")&&request.Contains("日本語"),"protocol/session");
            Check(!request.Contains("OLD-")&&request.Contains("u1")&&request.Contains("a6"),"history limit");
            var line=new List<string>();
            var transcript=new LiveCaptions((k,v)=>line.Add(k+"="+v));
            transcript.Push(true,"空",10,200,32);
            transcript.Push(true," を",201,333,40);
            transcript.Push(true,"飛ぶ",377,509,77);
            transcript.Push(false,"いいね",590,900,91);
            Check(line.Contains("user=空 を飛ぶ"),"speaker break with spaces preserved");
            transcript.Tick(1150);
            Check(line.Contains("assistant=いいね"),"finalize solo caption");
            Check(transcript.Tick(89999)==null&&transcript.Tick(90078)!=null,"idle timer");
            transcript.Push(true,"ストップウォッチ",1300,1891,1200);
            Check(transcript.Tick(2200)==null,"ordinary phrase");
            transcript.Push(true,"たま、",2700,2780,2300);
            transcript.Push(true,"ストップ。",2780,2950,2520);
            Check(transcript.Tick(3100)!=null,"spoken stop");
            var other=new LiveCaptions((k,v)=>{});
            other.Push(true,"れお、ストップ。",2700,2950,2520);
            Check(other.Tick(3100)!=null,"spoken stop to Reo");
            var total=new LiveCaptions((k,v)=>{});
            total.Push(true,"a",0,1,1799000);
            Check(total.Tick(1800000)!=null,"time limit");
        }
        static Realtime Make(Link wire,Media sound,List<string> events)
        {
            return new Realtime(Dispatcher.CurrentDispatcher,(k,v)=>events.Add(k+"="+v),()=>wire,
                (capture,error)=>{sound.Mic=capture;return sound;});
        }
        static void CheckCall()
        {
            var wire=new Link();var sound=new Media();var events=new List<string>();
            var call=Make(wire,sound,events);
            call.Start("openai-test-key","たま","ゲーム制作",null,null);
            Wait(()=>wire.Sent.Count==1,"first command");
            Check(!sound.Started&&wire.Sent.ToArray()[0].Contains("session.start"),"microphone stays shut until ready");
            wire.Receive("{\"type\":\"session.started\"}");
            Wait(()=>sound.Started,"device startup");
            wire.Receive("{\"type\":\"session.input_transcript.delta\",\"delta\":\"こんにちは\",\"start_ms\":0,\"end_ms\":200}");
            wire.Receive("{\"type\":\"session.output_audio.delta\",\"delta\":\"AQIDBA==\"}");
            wire.Receive("{\"type\":\"session.output_transcript.delta\",\"delta\":\"おかえり\",\"start_ms\":232,\"end_ms\":550}");
            Wait(()=>events.Contains("motion=speak")&&events.Contains("user=こんにちは"),"user and mouth");
            Check(sound.Played.Length==4&&sound.Played[3]==4&&call.Mouth>.5,"PCM and viseme");
            sound.Mic(new byte[]{1,2,3,4});
            Wait(()=>wire.Sent.Count==2,"duplex input");
            Check(wire.Sent.ToArray()[1].Contains("AQIDBA=="),"input while speaking");
            wire.Receive("{\"type\":\"session.input_transcript.delta\",\"delta\":\"通話終了\",\"start_ms\":550,\"end_ms\":700}");
            Wait(()=>events.Exists(e=>e.StartsWith("end="))&&wire.Closed,"closed session");
            Check(events.Contains("assistant=おかえり")&&wire.Sent.Count==3&&sound.Disposed,"captions and close");
            Check(wire.Sent.ToArray()[2].Contains("\"session.close\""),"close command");
            call.Dispose();call.Dispose();sound.Mic(new byte[8]);
            Check(wire.Sent.Count==3,"no late input");
        }
        static void CheckFailures()
        {
            var wire=new Link();var sound=new Media();var events=new List<string>();
            using(var call=Make(wire,sound,events)){
                call.Start("test-key-xxxxxx","たま","日常",null,"test-key-xxxxxx");
                Wait(()=>events.Exists(e=>e.StartsWith("error=")),"reject credential");
                Check(!wire.Connected&&!sound.Started,"credential rejected before network");
            }
            events.Clear();
            using(var call=Make(wire,sound,events)){
                call.Start("test-key-xxxxxx","たま","日常",null,null);
                wire.Receive("{\"type\":\"error\",\"error\":{\"code\":\"invalid_api_key\",\"message\":\"secret details\"}}");
                Wait(()=>events.Exists(e=>e.StartsWith("error=")),"wire error");
                Check(!events.Exists(e=>e.Contains("secret"))&&!sound.Started,"sanitize rejection");
            }
            wire=new Link();
            using(var call=Make(wire,sound,events)){
                call.Start("test-key-xxxxxx","たま","日常",null,null);
                Wait(()=>wire.Sent.Count==1,"pending handshake");
            }
            Wait(()=>wire.Closed,"abort before microphone");
            Check(!sound.Started,"no capture after cancel");
            wire=new Link();
            using(var call=Make(wire,sound,events)){
                call.Start("test-key-xxxxxx","たま","日常",null,null);
                wire.Receive("{\"type\":\"session.started\"}");
                Wait(()=>sound.Started,"device startup");
            }
            Wait(()=>wire.Closed,"hangup");
            Check(sound.Disposed&&wire.Sent.Count==2&&wire.Sent.ToArray()[1].Contains("\"session.close\""),"manual hangup");
        }
        [STAThread] static int Main()
        {
            try{
                CheckProtocol();CheckCall();CheckFailures();
                Console.WriteLine("PASS: GPT-Live simulated duplex audio, captions, stop, timeouts, cancellation and error privacy.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
